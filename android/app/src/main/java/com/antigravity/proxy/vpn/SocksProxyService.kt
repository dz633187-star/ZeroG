package com.antigravity.proxy.vpn

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.os.Build
import android.os.IBinder
import com.antigravity.proxy.MainActivity
import com.antigravity.proxy.R
import com.antigravity.proxy.data.ProxyProtocol
import com.antigravity.proxy.data.SettingsStore
import com.antigravity.proxy.net.LocalHttpToSocksBridge
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import java.io.BufferedInputStream
import java.io.DataInputStream
import java.io.InputStream
import java.io.OutputStream
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.ServerSocket
import java.net.Socket
import java.nio.charset.StandardCharsets
import java.util.concurrent.atomic.AtomicInteger

data class SocksProxyState(
    val running: Boolean = false,
    val port: Int = SocksProxyService.DEFAULT_PORT,
    val profileName: String = "",
    val protocolLabel: String = "",
    val activeConnections: Int = 0,
    val error: String = ""
)

/**
 * Локальный SOCKS5-сервер на 127.0.0.1:10808 БЕЗ использования VPN.
 * Предназначен для подключения Telegram (tg://socks?server=127.0.0.1&port=10808)
 * или любых других приложений с поддержкой локального SOCKS5-прокси.
 */
class SocksProxyService : Service() {

    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private var httpBridge: LocalHttpToSocksBridge? = null
    private var socksServer: ServerSocket? = null
    private val activeCount = AtomicInteger(0)

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == ACTION_STOP) {
            stopProxy()
            stopSelf()
            return START_NOT_STICKY
        }

        startForeground(NOTIF_ID, buildNotification("Запуск SOCKS5…"))
        scope.launch {
            startProxy()
        }
        return START_STICKY
    }

    override fun onDestroy() {
        stopProxy()
        scope.cancel()
        super.onDestroy()
    }

    private fun startProxy() {
        stopProxy(resetState = false)

        val settings = SettingsStore(this).load()
        val profile = settings.profiles.firstOrNull { it.id == settings.activeProfileId }
            ?: settings.profiles.firstOrNull()

        if (profile == null || profile.host.isBlank()) {
            _state.value = SocksProxyState(
                running = false,
                error = "Сначала укажите сервер во вкладке «Прокси»"
            )
            stopSelf()
            return
        }

        try {
            if (profile.protocol == ProxyProtocol.HTTP) {
                val bridge = LocalHttpToSocksBridge(
                    upstreamHost = profile.host,
                    upstreamPort = profile.port,
                    upstreamUser = profile.username,
                    upstreamPass = profile.password
                )
                val boundPort = bridge.start(DEFAULT_PORT)
                httpBridge = bridge
                updateNotification("127.0.0.1:$boundPort · ${profile.name}")
                _state.value = SocksProxyState(
                    running = true,
                    port = boundPort,
                    profileName = profile.name,
                    protocolLabel = "HTTP → SOCKS5"
                )
            } else {
                val srv = ServerSocket(DEFAULT_PORT, 64, InetAddress.getByName("127.0.0.1"))
                socksServer = srv
                updateNotification("127.0.0.1:$DEFAULT_PORT · ${profile.name}")
                _state.value = SocksProxyState(
                    running = true,
                    port = DEFAULT_PORT,
                    profileName = profile.name,
                    protocolLabel = "SOCKS5 → SOCKS5"
                )
                scope.launch {
                    while (!srv.isClosed) {
                        try {
                            val client = srv.accept()
                            scope.launch {
                                handleSocksRelay(
                                    client = client,
                                    upHost = profile.host,
                                    upPort = profile.port,
                                    upUser = profile.username,
                                    upPass = profile.password
                                )
                            }
                        } catch (_: Exception) {
                            if (srv.isClosed) break
                        }
                    }
                }
            }
        } catch (e: Exception) {
            _state.value = SocksProxyState(
                running = false,
                error = e.message ?: "Не удалось открыть порт $DEFAULT_PORT"
            )
            stopProxy(resetState = false)
            stopSelf()
        }
    }

    private fun handleSocksRelay(
        client: Socket,
        upHost: String,
        upPort: Int,
        upUser: String,
        upPass: String
    ) {
        val count = activeCount.incrementAndGet()
        _state.value = _state.value.copy(activeConnections = count)
        var upstream: Socket? = null
        try {
            client.tcpNoDelay = true
            client.soTimeout = 20000
            val cIn = DataInputStream(BufferedInputStream(client.getInputStream()))
            val cOut = client.getOutputStream()

            // Local handshake (no auth)
            val ver = cIn.readUnsignedByte()
            if (ver != 5) return
            val nMethods = cIn.readUnsignedByte()
            val methods = ByteArray(nMethods)
            cIn.readFully(methods)
            cOut.write(byteArrayOf(0x05, 0x00))
            cOut.flush()

            // Read client CONNECT request raw header
            val reqVer = cIn.readUnsignedByte()
            val cmd = cIn.readUnsignedByte()
            val rsv = cIn.readUnsignedByte()
            val atyp = cIn.readUnsignedByte()
            if (reqVer != 5 || cmd != 1) {
                cOut.write(byteArrayOf(0x05, 0x07, 0x00, 0x01, 0, 0, 0, 0, 0, 0))
                cOut.flush()
                return
            }

            val addrBytes: ByteArray = when (atyp) {
                1 -> ByteArray(4).also { cIn.readFully(it) }
                3 -> {
                    val len = cIn.readUnsignedByte()
                    val name = ByteArray(len).also { cIn.readFully(it) }
                    byteArrayOf(len.toByte()) + name
                }
                4 -> ByteArray(16).also { cIn.readFully(it) }
                else -> {
                    cOut.write(byteArrayOf(0x05, 0x08, 0x00, 0x01, 0, 0, 0, 0, 0, 0))
                    cOut.flush()
                    return
                }
            }
            val portBytes = ByteArray(2).also { cIn.readFully(it) }

            // Connect to upstream SOCKS5
            upstream = Socket()
            upstream.tcpNoDelay = true
            upstream.connect(InetSocketAddress(upHost, upPort), 10000)
            upstream.soTimeout = 10000
            val uIn = DataInputStream(BufferedInputStream(upstream.getInputStream()))
            val uOut = upstream.getOutputStream()

            val hasAuth = upUser.isNotEmpty()
            if (hasAuth) {
                uOut.write(byteArrayOf(0x05, 0x02, 0x00, 0x02))
            } else {
                uOut.write(byteArrayOf(0x05, 0x01, 0x00))
            }
            uOut.flush()

            val uVer = uIn.readUnsignedByte()
            val uMethod = uIn.readUnsignedByte()
            if (uVer != 5 || uMethod == 0xFF) {
                cOut.write(byteArrayOf(0x05, 0x01, 0x00, 0x01, 0, 0, 0, 0, 0, 0))
                cOut.flush()
                return
            }
            if (uMethod == 0x02) {
                val ub = upUser.toByteArray(StandardCharsets.UTF_8)
                val pb = upPass.toByteArray(StandardCharsets.UTF_8)
                val auth = ByteArray(3 + ub.size + pb.size)
                auth[0] = 0x01
                auth[1] = ub.size.toByte()
                System.arraycopy(ub, 0, auth, 2, ub.size)
                auth[2 + ub.size] = pb.size.toByte()
                System.arraycopy(pb, 0, auth, 3 + ub.size, pb.size)
                uOut.write(auth)
                uOut.flush()
                uIn.readUnsignedByte()
                if (uIn.readUnsignedByte() != 0x00) {
                    cOut.write(byteArrayOf(0x05, 0x01, 0x00, 0x01, 0, 0, 0, 0, 0, 0))
                    cOut.flush()
                    return
                }
            }

            // Forward CONNECT request
            uOut.write(byteArrayOf(0x05, 0x01, rsv.toByte(), atyp.toByte()))
            uOut.write(addrBytes)
            uOut.write(portBytes)
            uOut.flush()

            // Forward reply
            val rVer = uIn.readUnsignedByte()
            val rRep = uIn.readUnsignedByte()
            val rRsv = uIn.readUnsignedByte()
            val rAtyp = uIn.readUnsignedByte()
            val rAddr = when (rAtyp) {
                1 -> ByteArray(4).also { uIn.readFully(it) }
                3 -> {
                    val l = uIn.readUnsignedByte()
                    byteArrayOf(l.toByte()) + ByteArray(l).also { uIn.readFully(it) }
                }
                4 -> ByteArray(16).also { uIn.readFully(it) }
                else -> ByteArray(0)
            }
            val rPort = ByteArray(2).also { uIn.readFully(it) }

            cOut.write(byteArrayOf(rVer.toByte(), rRep.toByte(), rRsv.toByte(), rAtyp.toByte()))
            cOut.write(rAddr)
            cOut.write(rPort)
            cOut.flush()

            if (rRep != 0) return

            client.soTimeout = 0
            upstream.soTimeout = 0

            val t = Thread { pipe(cIn, uOut) }
            t.isDaemon = true
            t.start()
            pipe(uIn, cOut)
        } catch (_: Exception) {
        } finally {
            try { upstream?.close() } catch (_: Exception) {}
            try { client.close() } catch (_: Exception) {}
            val left = activeCount.decrementAndGet().coerceAtLeast(0)
            _state.value = _state.value.copy(activeConnections = left)
        }
    }

    private fun pipe(src: InputStream, dst: OutputStream) {
        val buf = ByteArray(16384)
        try {
            while (true) {
                val n = src.read(buf)
                if (n <= 0) break
                dst.write(buf, 0, n)
                dst.flush()
            }
        } catch (_: Exception) {
        }
    }

    private fun stopProxy(resetState: Boolean = true) {
        try { httpBridge?.stop() } catch (_: Exception) {}
        httpBridge = null
        try { socksServer?.close() } catch (_: Exception) {}
        socksServer = null
        activeCount.set(0)
        if (resetState) {
            _state.value = SocksProxyState(running = false)
        }
    }

    private fun ensureChannel() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            val nm = getSystemService(NotificationManager::class.java)
            if (nm.getNotificationChannel(CHANNEL_ID) == null) {
                val ch = NotificationChannel(
                    CHANNEL_ID,
                    "ZeroG SOCKS5",
                    NotificationManager.IMPORTANCE_LOW
                )
                ch.setShowBadge(false)
                nm.createNotificationChannel(ch)
            }
        }
    }

    private fun buildNotification(text: String): Notification {
        ensureChannel()
        val openIntent = PendingIntent.getActivity(
            this, 0,
            Intent(this, MainActivity::class.java),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        )
        val stopIntent = PendingIntent.getService(
            this, 1,
            Intent(this, SocksProxyService::class.java).apply { action = ACTION_STOP },
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        )
        return Notification.Builder(this, CHANNEL_ID)
            .setContentTitle("ZeroG · Telegram SOCKS5")
            .setContentText(text)
            .setSmallIcon(R.drawable.ic_tile)
            .setContentIntent(openIntent)
            .setOngoing(true)
            .addAction(Notification.Action.Builder(null, "Остановить", stopIntent).build())
            .build()
    }

    private fun updateNotification(text: String) {
        val nm = getSystemService(NotificationManager::class.java)
        nm.notify(NOTIF_ID, buildNotification(text))
    }

    companion object {
        const val DEFAULT_PORT = 10808
        const val ACTION_START = "com.antigravity.proxy.action.SOCKS_START"
        const val ACTION_STOP = "com.antigravity.proxy.action.SOCKS_STOP"
        private const val CHANNEL_ID = "zerog_socks5"
        private const val NOTIF_ID = 1002

        private val _state = MutableStateFlow(SocksProxyState())
        val state: StateFlow<SocksProxyState> = _state.asStateFlow()

        fun start(context: Context) {
            val intent = Intent(context, SocksProxyService::class.java).apply {
                action = ACTION_START
            }
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                context.startForegroundService(intent)
            } else {
                context.startService(intent)
            }
        }

        fun stop(context: Context) {
            val intent = Intent(context, SocksProxyService::class.java).apply {
                action = ACTION_STOP
            }
            context.startService(intent)
        }
    }
}
