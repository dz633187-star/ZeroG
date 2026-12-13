package com.antigravity.proxy.vpn

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.net.VpnService
import android.os.Build
import android.os.ParcelFileDescriptor
import com.antigravity.proxy.MainActivity
import com.antigravity.proxy.R
import com.antigravity.proxy.data.ProxyProfile
import com.antigravity.proxy.data.ProxyProtocol
import com.antigravity.proxy.data.SettingsStore
import com.antigravity.proxy.net.LocalHttpToSocksBridge
import hev.htproxy.TProxyService
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import java.io.File

enum class VpnStatus {
    DISCONNECTED,
    CONNECTING,
    CONNECTED,
    ERROR
}

data class VpnState(
    val status: VpnStatus = VpnStatus.DISCONNECTED,
    val profileName: String = "",
    val appCount: Int = 0,
    val allApps: Boolean = false,
    val rxBytes: Long = 0L,
    val txBytes: Long = 0L,
    val error: String = ""
)

class ProxyVpnService : VpnService() {

    companion object {
        const val ACTION_START = "com.antigravity.proxy.START_VPN"
        const val ACTION_STOP = "com.antigravity.proxy.STOP_VPN"
        private const val CHANNEL_ID = "antigravity_proxy_vpn"
        private const val NOTIF_ID = 1001

        private val _state = MutableStateFlow(VpnState())
        val state: StateFlow<VpnState> = _state.asStateFlow()

        fun start(context: Context) {
            val intent = Intent(context, ProxyVpnService::class.java).apply { action = ACTION_START }
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                context.startForegroundService(intent)
            } else {
                context.startService(intent)
            }
        }

        fun stop(context: Context) {
            val intent = Intent(context, ProxyVpnService::class.java).apply { action = ACTION_STOP }
            context.startService(intent)
        }
    }

    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private var tunFd: ParcelFileDescriptor? = null
    private var bridge: LocalHttpToSocksBridge? = null
    private var statsJob: Job? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == ACTION_STOP) {
            stopTunnel()
            stopSelf()
            return START_NOT_STICKY
        }

        startForeground(NOTIF_ID, buildNotification("Подключение…"))
        scope.launch {
            startTunnel()
        }
        return START_STICKY
    }

    override fun onRevoke() {
        stopTunnel()
        stopSelf()
        super.onRevoke()
    }

    override fun onDestroy() {
        stopTunnel()
        super.onDestroy()
    }

    private fun startTunnel() {
        stopTunnel(resetState = false)

        val settings = SettingsStore(this).load()
        val profile = settings.profiles.firstOrNull { it.id == settings.activeProfileId }
            ?: settings.profiles.firstOrNull()

        if (profile == null || profile.host.isBlank()) {
            _state.value = VpnState(
                status = VpnStatus.ERROR,
                error = "Укажите сервер прокси во вкладке «Прокси»"
            )
            stopSelf()
            return
        }

        val routeAll = settings.routeAllApps
        val apps = settings.selectedPackages.filter { it != packageName }
        if (!routeAll && apps.isEmpty()) {
            _state.value = VpnState(
                status = VpnStatus.ERROR,
                error = "Выберите хотя бы одно приложение (например, Gemini)"
            )
            stopSelf()
            return
        }

        _state.value = VpnState(
            status = VpnStatus.CONNECTING,
            profileName = profile.name,
            appCount = if (routeAll) 0 else apps.size,
            allApps = routeAll
        )

        try {
            val socksHost: String
            val socksPort: Int
            val socksUser: String
            val socksPass: String

            if (profile.protocol == ProxyProtocol.HTTP) {
                val b = LocalHttpToSocksBridge(
                    upstreamHost = profile.host,
                    upstreamPort = profile.port,
                    upstreamUser = profile.username,
                    upstreamPass = profile.password
                )
                socksPort = b.start()
                socksHost = "127.0.0.1"
                socksUser = ""
                socksPass = ""
                bridge = b
            } else {
                socksHost = profile.host
                socksPort = profile.port
                socksUser = profile.username
                socksPass = profile.password
            }

            val builder = Builder()
                .setSession("ZeroG")
                .setMtu(8500)
                .addAddress("10.10.10.2", 30)
                .addRoute("0.0.0.0", 0)
                .addDnsServer("8.8.8.8")
                .addDnsServer("1.1.1.1")

            var addedCount = 0
            if (routeAll) {
                builder.addDisallowedApplication(packageName)
            } else {
                for (pkg in apps) {
                    try {
                        builder.addAllowedApplication(pkg)
                        addedCount++
                    } catch (_: Exception) {
                    }
                }

                if (addedCount == 0) {
                    _state.value = VpnState(
                        status = VpnStatus.ERROR,
                        error = "Ни одно из выбранных приложений не установлено"
                    )
                    stopTunnel(resetState = false)
                    stopSelf()
                    return
                }
            }

            val pfd = builder.establish()
            if (pfd == null) {
                _state.value = VpnState(
                    status = VpnStatus.ERROR,
                    error = "Система не выдала разрешение VPN"
                )
                stopTunnel(resetState = false)
                stopSelf()
                return
            }
            tunFd = pfd

            val cfgFile = writeHevConfig(socksHost, socksPort, socksUser, socksPass)
            val ok = TProxyService.TProxyStartService(cfgFile.absolutePath, pfd.fd)
            if (!ok) {
                _state.value = VpnState(
                    status = VpnStatus.ERROR,
                    error = "Не удалось запустить движок туннеля"
                )
                stopTunnel(resetState = false)
                stopSelf()
                return
            }

            updateNotification(
                if (routeAll) "${profile.name} · весь трафик" else "${profile.name} · приложений: $addedCount"
            )
            _state.value = VpnState(
                status = VpnStatus.CONNECTED,
                profileName = profile.name,
                appCount = addedCount,
                allApps = routeAll
            )
            ProxyTileService.requestTileUpdate(this)

            statsJob = scope.launch {
                while (isActive && _state.value.status == VpnStatus.CONNECTED) {
                    try {
                        val st = TProxyService.TProxyGetStats()
                        if (st != null && st.size >= 4) {
                            _state.value = _state.value.copy(
                                txBytes = st[1],
                                rxBytes = st[3]
                            )
                        }
                    } catch (_: Exception) {
                    }
                    delay(1000)
                }
            }
        } catch (e: Exception) {
            _state.value = VpnState(
                status = VpnStatus.ERROR,
                error = e.message ?: "Ошибка запуска VPN"
            )
            stopTunnel(resetState = false)
            stopSelf()
        }
    }

    private fun stopTunnel(resetState: Boolean = true) {
        try { statsJob?.cancel() } catch (_: Exception) {}
        statsJob = null
        try {
            if (TProxyService.TProxyIsRunning()) {
                TProxyService.TProxyStopService()
            }
        } catch (_: Exception) {}
        try { tunFd?.close() } catch (_: Exception) {}
        tunFd = null
        try { bridge?.stop() } catch (_: Exception) {}
        bridge = null

        if (resetState) {
            _state.value = VpnState(status = VpnStatus.DISCONNECTED)
            ProxyTileService.requestTileUpdate(this)
        }
    }

    private fun writeHevConfig(host: String, port: Int, user: String, pass: String): File {
        val sb = StringBuilder()
        sb.appendLine("tunnel:")
        sb.appendLine("  mtu: 8500")
        sb.appendLine("socks5:")
        sb.appendLine("  port: $port")
        sb.appendLine("  address: $host")
        sb.appendLine("  udp: 'udp'")
        if (user.isNotEmpty()) {
            sb.appendLine("  username: '${user.replace("'", "''")}'")
            sb.appendLine("  password: '${pass.replace("'", "''")}'")
        }
        sb.appendLine("misc:")
        sb.appendLine("  task-stack-size: 81920")

        val file = File(filesDir, "tproxy.yml")
        file.writeText(sb.toString())
        return file
    }

    private fun ensureChannel() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            val nm = getSystemService(NotificationManager::class.java)
            if (nm.getNotificationChannel(CHANNEL_ID) == null) {
                val ch = NotificationChannel(
                    CHANNEL_ID,
                    "ZeroG VPN",
                    NotificationManager.IMPORTANCE_LOW
                )
                nm.createNotificationChannel(ch)
            }
        }
    }

    private fun buildNotification(text: String): Notification {
        ensureChannel()
        val openIntent = Intent(this, MainActivity::class.java)
        val openPi = PendingIntent.getActivity(
            this, 0, openIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        val stopIntent = Intent(this, ProxyVpnService::class.java).apply { action = ACTION_STOP }
        val stopPi = PendingIntent.getService(
            this, 1, stopIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        val builder = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            Notification.Builder(this, CHANNEL_ID)
        } else {
            @Suppress("DEPRECATION")
            Notification.Builder(this)
        }

        return builder
            .setContentTitle("ZeroG")
            .setContentText(text)
            .setSmallIcon(R.drawable.ic_tile)
            .setContentIntent(openPi)
            .addAction(Notification.Action.Builder(null, "Отключить", stopPi).build())
            .setOngoing(true)
            .build()
    }

    private fun updateNotification(text: String) {
        val nm = getSystemService(NotificationManager::class.java)
        nm.notify(NOTIF_ID, buildNotification(text))
    }
}
