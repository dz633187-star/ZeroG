package com.antigravity.proxy.net

import android.util.Base64
import android.util.Log
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch
import java.io.BufferedInputStream
import java.io.ByteArrayOutputStream
import java.io.DataInputStream
import java.io.InputStream
import java.io.OutputStream
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.ServerSocket
import java.net.Socket
import java.nio.charset.StandardCharsets
import javax.net.ssl.SSLSocket
import javax.net.ssl.SSLSocketFactory

/**
 * Локальный SOCKS5-мост (127.0.0.1:port) поверх внешнего HTTP-прокси.
 * - TCP CONNECT -> HTTP CONNECT host:port (с Basic auth при необходимости)
 * - UDP ASSOCIATE (порт 53 / DNS) -> DoH через внешний HTTP-прокси
 */
class LocalHttpToSocksBridge(
    private val upstreamHost: String,
    private val upstreamPort: Int,
    private val upstreamUser: String,
    private val upstreamPass: String
) {
    private var serverSocket: ServerSocket? = null
    private var udpSocket: DatagramSocket? = null
    private var scope: CoroutineScope? = null
    @Volatile
    var localPort: Int = 0
        private set

    private val proxyAuthHeader: String = if (upstreamUser.isNotEmpty()) {
        val cred = "$upstreamUser:$upstreamPass"
        "Proxy-Authorization: Basic " +
            Base64.encodeToString(cred.toByteArray(StandardCharsets.UTF_8), Base64.NO_WRAP) + "\r\n"
    } else ""

    private class DnsCacheEntry(val response: ByteArray, val expiresAtMs: Long)

    private val dnsCacheLock = Any()
    private val dnsCache = object : LinkedHashMap<String, DnsCacheEntry>(64, 0.75f, true) {
        override fun removeEldestEntry(eldest: MutableMap.MutableEntry<String, DnsCacheEntry>?): Boolean {
            return size > 256
        }
    }

    fun start(preferredPort: Int = 0): Int {
        stop()
        val sc = CoroutineScope(SupervisorJob() + Dispatchers.IO)
        scope = sc

        val udp = DatagramSocket(0, InetAddress.getByName("127.0.0.1"))
        udpSocket = udp

        val srv = ServerSocket(preferredPort, 64, InetAddress.getByName("127.0.0.1"))
        serverSocket = srv
        localPort = srv.localPort

        sc.launch {
            runUdpLoop(udp, sc)
        }

        sc.launch {
            while (!srv.isClosed) {
                try {
                    val client = srv.accept()
                    sc.launch { handleSocksClient(client, udp.localPort, sc) }
                } catch (_: Exception) {
                    if (srv.isClosed) break
                }
            }
        }
        return localPort
    }

    fun stop() {
        try { serverSocket?.close() } catch (_: Exception) {}
        try { udpSocket?.close() } catch (_: Exception) {}
        try { scope?.cancel() } catch (_: Exception) {}
        synchronized(dnsCacheLock) { dnsCache.clear() }
        serverSocket = null
        udpSocket = null
        scope = null
        localPort = 0
    }

    private fun handleSocksClient(client: Socket, udpPort: Int, sc: CoroutineScope) {
        try {
            client.tcpNoDelay = true
            client.soTimeout = 30000
            val ins = DataInputStream(BufferedInputStream(client.getInputStream()))
            val out = client.getOutputStream()

            val ver = ins.readUnsignedByte()
            if (ver != 5) {
                client.close()
                return
            }
            val nMethods = ins.readUnsignedByte()
            val methods = ByteArray(nMethods)
            ins.readFully(methods)
            // 0x00 = NO AUTH
            out.write(byteArrayOf(0x05, 0x00))
            out.flush()

            val reqVer = ins.readUnsignedByte()
            val cmd = ins.readUnsignedByte()
            ins.readUnsignedByte() // RSV
            val atyp = ins.readUnsignedByte()
            if (reqVer != 5) {
                client.close()
                return
            }

            val targetHost = when (atyp) {
                1 -> {
                    val b = ByteArray(4)
                    ins.readFully(b)
                    InetAddress.getByAddress(b).hostAddress ?: ""
                }
                3 -> {
                    val len = ins.readUnsignedByte()
                    val b = ByteArray(len)
                    ins.readFully(b)
                    String(b, StandardCharsets.UTF_8)
                }
                4 -> {
                    val b = ByteArray(16)
                    ins.readFully(b)
                    InetAddress.getByAddress(b).hostAddress ?: ""
                }
                else -> {
                    sendSocksReply(out, 0x08)
                    client.close()
                    return
                }
            }
            val targetPort = ins.readUnsignedShort()

            if (cmd == 3) {
                // UDP ASSOCIATE: возвращаем наш локальный UDP-порт
                val portHi = ((udpPort shr 8) and 0xFF).toByte()
                val portLo = (udpPort and 0xFF).toByte()
                out.write(byteArrayOf(0x05, 0x00, 0x00, 0x01, 127, 0, 0, 1, portHi, portLo))
                out.flush()
                // Держим TCP-соединение открытым пока клиент не закроет UDP-сессию
                client.soTimeout = 0
                try {
                    val tmp = ByteArray(64)
                    while (ins.read(tmp) != -1) {
                        // noop
                    }
                } catch (_: Exception) {
                } finally {
                    try { client.close() } catch (_: Exception) {}
                }
                return
            }

            if (cmd != 1) {
                sendSocksReply(out, 0x07)
                client.close()
                return
            }

            // TCP CONNECT через внешний HTTP-прокси
            val remote = Socket()
            remote.tcpNoDelay = true
            remote.connect(InetSocketAddress(upstreamHost, upstreamPort), 12000)
            remote.soTimeout = 0
            client.soTimeout = 0

            val rOut = remote.getOutputStream()
            val rIn = remote.getInputStream()

            val connectReq = buildString {
                append("CONNECT ").append(targetHost).append(":").append(targetPort).append(" HTTP/1.1\r\n")
                append("Host: ").append(targetHost).append(":").append(targetPort).append("\r\n")
                if (proxyAuthHeader.isNotEmpty()) {
                    append(proxyAuthHeader)
                }
                append("Proxy-Connection: keep-alive\r\n\r\n")
            }
            rOut.write(connectReq.toByteArray(StandardCharsets.US_ASCII))
            rOut.flush()

            val statusLine = readHttpResponseHeader(rIn)
            if (statusLine == null || !statusLine.contains(" 200")) {
                Log.e(TAG, "TCP CONNECT $targetHost:$targetPort failed: $statusLine")
                sendSocksReply(out, 0x05)
                remote.close()
                client.close()
                return
            }
            Log.d(TAG, "TCP CONNECT $targetHost:$targetPort -> 200")

            sendSocksReply(out, 0x00)

            // Двунаправленный пайпинг
            val upJob = sc.launch(Dispatchers.IO) {
                pipe(ins, rOut)
                try { remote.shutdownOutput() } catch (_: Exception) {}
            }
            try {
                pipe(rIn, out)
            } finally {
                upJob.cancel()
                try { remote.close() } catch (_: Exception) {}
                try { client.close() } catch (_: Exception) {}
            }
        } catch (e: Exception) {
            Log.e(TAG, "handleSocksClient error: ${e.message}", e)
            try { client.close() } catch (_: Exception) {}
        }
    }

    private fun runUdpLoop(udp: DatagramSocket, sc: CoroutineScope) {
        val buf = ByteArray(4096)
        while (!udp.isClosed) {
            try {
                val pkt = DatagramPacket(buf, buf.size)
                udp.receive(pkt)
                val data = pkt.data.copyOf(pkt.length)
                val senderAddr = pkt.address
                val senderPort = pkt.port
                sc.launch {
                    handleUdpPacket(udp, senderAddr, senderPort, data)
                }
            } catch (_: Exception) {
                if (udp.isClosed) break
            }
        }
    }

    private fun handleUdpPacket(
        udp: DatagramSocket,
        clientAddr: InetAddress,
        clientPort: Int,
        packet: ByteArray
    ) {
        if (packet.size < 10) return
        val frag = packet[2].toInt() and 0xFF
        if (frag != 0) return

        val atyp = packet[3].toInt() and 0xFF
        var off = 4
        val addrLen = when (atyp) {
            1 -> 4
            3 -> {
                if (off >= packet.size) return
                val l = packet[off].toInt() and 0xFF
                off += 1
                l
            }
            4 -> 16
            else -> return
        }
        if (off + addrLen + 2 > packet.size) return
        val headerLen = off + addrLen + 2
        val dstPort = ((packet[off + addrLen].toInt() and 0xFF) shl 8) or
            (packet[off + addrLen + 1].toInt() and 0xFF)

        if (dstPort != 53) {
            return
        }

        val dnsQuery = packet.copyOfRange(headerLen, packet.size)
        val cacheKey = extractDnsQuestionKey(dnsQuery)
        if (cacheKey != null) {
            val now = System.currentTimeMillis()
            val cachedResp = synchronized(dnsCacheLock) {
                val entry = dnsCache[cacheKey]
                if (entry != null && entry.expiresAtMs > now) {
                    entry.response.copyOf()
                } else {
                    if (entry != null) dnsCache.remove(cacheKey)
                    null
                }
            }
            if (cachedResp != null && cachedResp.size >= 2 && dnsQuery.size >= 2) {
                cachedResp[0] = dnsQuery[0]
                cachedResp[1] = dnsQuery[1]
                val out = ByteArray(headerLen + cachedResp.size)
                System.arraycopy(packet, 0, out, 0, headerLen)
                System.arraycopy(cachedResp, 0, out, headerLen, cachedResp.size)
                try {
                    udp.send(DatagramPacket(out, out.size, clientAddr, clientPort))
                    return
                } catch (_: Exception) {
                }
            }
        }

        val dnsResp = resolveDohOverHttpProxy(dnsQuery)
        if (dnsResp == null) {
            Log.e(TAG, "DoH resolution failed for query len=${dnsQuery.size}")
            return
        }

        if (cacheKey != null && isCacheableDnsResponse(dnsResp)) {
            val ttlSec = extractMinTtlSeconds(dnsResp)
            val exp = System.currentTimeMillis() + ttlSec * 1000L
            synchronized(dnsCacheLock) {
                dnsCache[cacheKey] = DnsCacheEntry(dnsResp.copyOf(), exp)
            }
        }

        val out = ByteArray(headerLen + dnsResp.size)
        System.arraycopy(packet, 0, out, 0, headerLen)
        System.arraycopy(dnsResp, 0, out, headerLen, dnsResp.size)
        val respPkt = DatagramPacket(out, out.size, clientAddr, clientPort)
        try {
            udp.send(respPkt)
            Log.d(TAG, "UDP DNS reply sent len=${dnsResp.size} to $clientAddr:$clientPort")
        } catch (e: Exception) {
            Log.e(TAG, "UDP send failed: ${e.message}")
        }
    }

    private fun extractDnsQuestionKey(query: ByteArray): String? {
        if (query.size < 17) return null
        val qdCount = ((query[4].toInt() and 0xFF) shl 8) or (query[5].toInt() and 0xFF)
        if (qdCount != 1) return null
        var off = skipDnsName(query, 12)
        if (off < 0 || off + 4 > query.size) return null
        off += 4 // QTYPE + QCLASS
        return Base64.encodeToString(query, 12, off - 12, Base64.NO_WRAP)
    }

    private fun isCacheableDnsResponse(resp: ByteArray): Boolean {
        if (resp.size < 12) return false
        val rcode = resp[3].toInt() and 0x0F
        return rcode == 0
    }

    private fun extractMinTtlSeconds(resp: ByteArray): Int {
        if (resp.size < 12) return 60
        val qdCount = ((resp[4].toInt() and 0xFF) shl 8) or (resp[5].toInt() and 0xFF)
        val anCount = ((resp[6].toInt() and 0xFF) shl 8) or (resp[7].toInt() and 0xFF)
        if (anCount <= 0) return 60

        var off = 12
        for (i in 0 until qdCount) {
            off = skipDnsName(resp, off)
            if (off < 0 || off + 4 > resp.size) return 60
            off += 4
        }

        var minTtl = 300L
        var found = false
        for (i in 0 until anCount) {
            off = skipDnsName(resp, off)
            if (off < 0 || off + 10 > resp.size) break
            val ttl = ((resp[off + 4].toLong() and 0xFFL) shl 24) or
                ((resp[off + 5].toLong() and 0xFFL) shl 16) or
                ((resp[off + 6].toLong() and 0xFFL) shl 8) or
                (resp[off + 7].toLong() and 0xFFL)
            val rdLen = ((resp[off + 8].toInt() and 0xFF) shl 8) or (resp[off + 9].toInt() and 0xFF)
            off += 10 + rdLen
            if (!found || ttl < minTtl) {
                minTtl = ttl
                found = true
            }
            if (off > resp.size) break
        }
        return if (found) minTtl.coerceIn(30L, 600L).toInt() else 120
    }

    private fun skipDnsName(buf: ByteArray, start: Int): Int {
        var off = start
        var steps = 0
        while (off < buf.size && steps < 128) {
            val len = buf[off].toInt() and 0xFF
            if (len == 0) return off + 1
            if ((len and 0xC0) == 0xC0) {
                return if (off + 1 < buf.size) off + 2 else -1
            }
            off += 1 + len
            steps++
        }
        return -1
    }

    private fun resolveDohOverHttpProxy(dnsQuery: ByteArray): ByteArray? {
        val dohHosts = listOf("1.1.1.1", "8.8.8.8")
        val authLine = proxyAuthHeader

        for (dohHost in dohHosts) {
            var rawSocket: Socket? = null
            var sslSocket: SSLSocket? = null
            try {
                rawSocket = Socket()
                rawSocket.tcpNoDelay = true
                rawSocket.connect(InetSocketAddress(upstreamHost, upstreamPort), 6000)
                rawSocket.soTimeout = 6000

                val rOut = rawSocket.getOutputStream()
                val rIn = rawSocket.getInputStream()
                val connectReq = "CONNECT $dohHost:443 HTTP/1.1\r\n" +
                    "Host: $dohHost:443\r\n" +
                    authLine +
                    "Proxy-Connection: keep-alive\r\n\r\n"
                rOut.write(connectReq.toByteArray(StandardCharsets.US_ASCII))
                rOut.flush()

                val statusLine = readHttpResponseHeader(rIn)
                if (statusLine == null || !statusLine.contains(" 200")) {
                    Log.e(TAG, "DoH CONNECT $dohHost:443 failed: $statusLine")
                    continue
                }

                val factory = SSLSocketFactory.getDefault() as SSLSocketFactory
                sslSocket = factory.createSocket(rawSocket, dohHost, 443, true) as SSLSocket
                sslSocket.soTimeout = 6000
                sslSocket.startHandshake()

                val sOut = sslSocket.getOutputStream()
                val sIn = sslSocket.getInputStream()
                val httpReq = "POST /dns-query HTTP/1.1\r\n" +
                    "Host: $dohHost\r\n" +
                    "Content-Type: application/dns-message\r\n" +
                    "Accept: application/dns-message\r\n" +
                    "Content-Length: ${dnsQuery.size}\r\n" +
                    "Connection: close\r\n\r\n"
                sOut.write(httpReq.toByteArray(StandardCharsets.US_ASCII))
                sOut.write(dnsQuery)
                sOut.flush()

                val respBody = readHttpBody(sIn)
                if (respBody != null && respBody.isNotEmpty()) {
                    return respBody
                }
            } catch (e: Exception) {
                Log.e(TAG, "DoH via $dohHost error: ${e.message}")
            } finally {
                try { sslSocket?.close() } catch (_: Exception) {}
                try { rawSocket?.close() } catch (_: Exception) {}
            }
        }
        return null
    }

    private fun readHttpBody(ins: InputStream): ByteArray? {
        val headerBuf = ByteArrayOutputStream()
        var state = 0
        while (headerBuf.size() < 16384) {
            val b = ins.read()
            if (b == -1) return null
            headerBuf.write(b)
            state = when {
                (state == 0 || state == 2) && b == '\r'.code -> state + 1
                state == 1 && b == '\n'.code -> 2
                state == 3 && b == '\n'.code -> 4
                else -> 0
            }
            if (state == 4) break
        }
        val headers = String(headerBuf.toByteArray(), StandardCharsets.US_ASCII)
        val firstLine = headers.lineSequence().firstOrNull() ?: return null
        if (!firstLine.contains(" 200")) {
            Log.e(TAG, "DoH HTTP status: $firstLine")
            return null
        }

        var contentLength = -1
        var isChunked = false
        for (line in headers.lineSequence()) {
            val lower = line.lowercase()
            if (lower.startsWith("content-length:")) {
                contentLength = lower.substringAfter(":").trim().toIntOrNull() ?: -1
            } else if (lower.startsWith("transfer-encoding:") && lower.contains("chunked")) {
                isChunked = true
            }
        }

        if (contentLength > 0) {
            val body = ByteArray(contentLength)
            var off = 0
            while (off < contentLength) {
                val n = ins.read(body, off, contentLength - off)
                if (n <= 0) break
                off += n
            }
            return if (off == contentLength) body else body.copyOf(off)
        }

        val all = ins.readBytes()
        if (!isChunked) return all

        // Декодируем chunked
        val out = ByteArrayOutputStream()
        var idx = 0
        while (idx < all.size) {
            var lineEnd = idx
            while (lineEnd + 1 < all.size && !(all[lineEnd] == '\r'.code.toByte() && all[lineEnd + 1] == '\n'.code.toByte())) {
                lineEnd++
            }
            if (lineEnd + 1 >= all.size) break
            val sizeStr = String(all, idx, lineEnd - idx, StandardCharsets.US_ASCII).trim().substringBefore(";")
            val chunkSize = sizeStr.toIntOrNull(16) ?: break
            idx = lineEnd + 2
            if (chunkSize == 0) break
            val copyLen = minOf(chunkSize, all.size - idx)
            out.write(all, idx, copyLen)
            idx += copyLen + 2
        }
        return out.toByteArray()
    }

    private fun readHttpResponseHeader(ins: InputStream): String? {
        val baos = ByteArrayOutputStream()
        var state = 0
        while (baos.size() < 8192) {
            val b = ins.read()
            if (b == -1) return null
            baos.write(b)
            state = when {
                (state == 0 || state == 2) && b == '\r'.code -> state + 1
                state == 1 && b == '\n'.code -> 2
                state == 3 && b == '\n'.code -> 4
                else -> 0
            }
            if (state == 4) break
        }
        val text = String(baos.toByteArray(), StandardCharsets.US_ASCII)
        return text.lineSequence().firstOrNull()
    }

    private fun sendSocksReply(out: OutputStream, rep: Int) {
        out.write(byteArrayOf(0x05, rep.toByte(), 0x00, 0x01, 0, 0, 0, 0, 0, 0))
        out.flush()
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

    companion object {
        private const val TAG = "LocalHttpToSocks"
    }
}
