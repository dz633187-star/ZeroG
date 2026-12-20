#define WIN32_LEAN_AND_MEAN
#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>
#include <tlhelp32.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdarg.h>

#define SOCKS_PORT 10808
#define MAX_SOCKS 1024
#define MAX_LOG_SIZE (256 * 1024)

typedef int (WSAAPI *fn_bind)(SOCKET, const struct sockaddr*, int);
typedef int (WSAAPI *fn_getsockname)(SOCKET, struct sockaddr*, int*);
typedef int (WSAAPI *fn_connect)(SOCKET, const struct sockaddr*, int);
typedef int (WSAAPI *fn_WSAConnect)(SOCKET, const struct sockaddr*, int, LPWSABUF, LPWSABUF, LPQOS, LPQOS);
typedef int (WSAAPI *fn_getpeername)(SOCKET, struct sockaddr*, int*);
typedef int (WSAAPI *fn_closesocket)(SOCKET);
typedef int (WSAAPI *fn_sendto)(SOCKET, const char*, int, int, const struct sockaddr*, int);
typedef int (WSAAPI *fn_WSASendTo)(SOCKET, LPWSABUF, DWORD, LPDWORD, DWORD, const struct sockaddr*, int, LPWSAOVERLAPPED, LPWSAOVERLAPPED_COMPLETION_ROUTINE);
typedef int (WSAAPI *fn_recvfrom)(SOCKET, char*, int, int, struct sockaddr*, int*);

static HMODULE g_hSelf = NULL;
static volatile LONG g_initialized = 0;
static CRITICAL_SECTION g_logLock;
static CRITICAL_SECTION g_sockLock;
static CRITICAL_SECTION g_cfgLock;

static fn_bind        real_bind        = NULL;
static fn_getsockname real_getsockname = NULL;
static fn_connect     real_connect     = NULL;
static fn_WSAConnect  real_WSAConnect  = NULL;
static fn_getpeername real_getpeername = NULL;
static fn_closesocket real_closesocket = NULL;
static fn_sendto      real_sendto      = NULL;
static fn_WSASendTo   real_WSASendTo   = NULL;
static fn_recvfrom    real_recvfrom    = NULL;

static ULONGLONG g_cfgLastCheck = 0;
static BOOL g_cfgSocksUdp = FALSE;

typedef struct SockEntry {
    SOCKET sock;
    BOOL inUse;
    BOOL hasPeer;
    struct sockaddr_storage realPeer;
    int realPeerLen;
    BOOL hasBind;
    struct sockaddr_storage origBind;
    int origBindLen;
    BOOL hasUdpAssoc;
    SOCKET udpCtrlSock;
    struct sockaddr_in udpRelayAddr;
} SockEntry;

static SockEntry g_socks[MAX_SOCKS];

static void HookLog(const char* fmt, ...)
{
    char path[MAX_PATH];
    char msg[512];
    char line[600];
    DWORD n;
    SYSTEMTIME st;
    va_list ap;
    HANDLE hFile;
    LARGE_INTEGER sz;
    DWORD written = 0;

    if (!g_initialized) return;
    n = GetTempPathA(MAX_PATH, path);
    if (n == 0 || n >= MAX_PATH - 32) return;
    strcat_s(path, sizeof(path), "zerog-skydive-hook.log");

    GetLocalTime(&st);
    va_start(ap, fmt);
    vsnprintf_s(msg, sizeof(msg), _TRUNCATE, fmt, ap);
    va_end(ap);

    _snprintf_s(line, sizeof(line), _TRUNCATE, "%02d:%02d:%02d.%03d [PID %lu] %s\r\n",
        st.wHour, st.wMinute, st.wSecond, st.wMilliseconds,
        (unsigned long)GetCurrentProcessId(), msg);

    EnterCriticalSection(&g_logLock);
    hFile = CreateFileA(path, FILE_APPEND_DATA | GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE,
        NULL, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (hFile != INVALID_HANDLE_VALUE) {
        if (GetFileSizeEx(hFile, &sz) && sz.QuadPart > MAX_LOG_SIZE) {
            CloseHandle(hFile);
            hFile = CreateFileA(path, GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
        }
        if (hFile != INVALID_HANDLE_VALUE) {
            WriteFile(hFile, line, (DWORD)strlen(line), &written, NULL);
            CloseHandle(hFile);
        }
    }
    LeaveCriticalSection(&g_logLock);
}

static BOOL IsSocksUdpMode(void)
{
    ULONGLONG now = GetTickCount64();
    BOOL res;

    EnterCriticalSection(&g_cfgLock);
    if (g_cfgLastCheck == 0 || (now - g_cfgLastCheck) >= 2000) {
        char path[MAX_PATH];
        DWORD n = GetTempPathA(MAX_PATH, path);
        BOOL socks = FALSE;
        if (n > 0 && n < MAX_PATH - 32) {
            HANDLE h;
            strcat_s(path, sizeof(path), "zerog-skydive-proxy.cfg");
            h = CreateFileA(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE,
                NULL, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, NULL);
            if (h != INVALID_HANDLE_VALUE) {
                char buf[256];
                DWORD rd = 0;
                if (ReadFile(h, buf, sizeof(buf) - 1, &rd, NULL) && rd > 0) {
                    buf[rd] = '\0';
                    _strlwr_s(buf, sizeof(buf));
                    if (strstr(buf, "proto=socks") != NULL) {
                        socks = TRUE;
                    }
                }
                CloseHandle(h);
            }
        }
        g_cfgSocksUdp = socks;
        g_cfgLastCheck = now;
    }
    res = g_cfgSocksUdp;
    LeaveCriticalSection(&g_cfgLock);
    return res;
}

static SockEntry* SockFindLocked(SOCKET s)
{
    int i;
    for (i = 0; i < MAX_SOCKS; i++) {
        if (g_socks[i].inUse && g_socks[i].sock == s) {
            return &g_socks[i];
        }
    }
    return NULL;
}

static SockEntry* SockGetOrCreateLocked(SOCKET s)
{
    int i;
    SockEntry* e = SockFindLocked(s);
    if (e != NULL) return e;
    for (i = 0; i < MAX_SOCKS; i++) {
        if (!g_socks[i].inUse) {
            ZeroMemory(&g_socks[i], sizeof(SockEntry));
            g_socks[i].inUse = TRUE;
            g_socks[i].sock = s;
            g_socks[i].udpCtrlSock = INVALID_SOCKET;
            return &g_socks[i];
        }
    }
    return NULL;
}

static void SockSavePeer(SOCKET s, const struct sockaddr* addr, int addrLen)
{
    SockEntry* e;
    if (addr == NULL || addrLen <= 0 || addrLen > (int)sizeof(struct sockaddr_storage)) return;
    EnterCriticalSection(&g_sockLock);
    e = SockGetOrCreateLocked(s);
    if (e != NULL) {
        ZeroMemory(&e->realPeer, sizeof(e->realPeer));
        memcpy(&e->realPeer, addr, (size_t)addrLen);
        e->realPeerLen = addrLen;
        e->hasPeer = TRUE;
    }
    LeaveCriticalSection(&g_sockLock);
}

static BOOL SockGetPeer(SOCKET s, struct sockaddr* outAddr, int* outLen)
{
    BOOL ok = FALSE;
    SockEntry* e;
    if (outAddr == NULL || outLen == NULL) return FALSE;
    EnterCriticalSection(&g_sockLock);
    e = SockFindLocked(s);
    if (e != NULL && e->hasPeer) {
        if (*outLen >= e->realPeerLen) {
            memcpy(outAddr, &e->realPeer, (size_t)e->realPeerLen);
            *outLen = e->realPeerLen;
            ok = TRUE;
        }
    }
    LeaveCriticalSection(&g_sockLock);
    return ok;
}

static BOOL SockGetUdpAssoc(SOCKET s, struct sockaddr_in* outRelay)
{
    BOOL ok = FALSE;
    SockEntry* e;
    EnterCriticalSection(&g_sockLock);
    e = SockFindLocked(s);
    if (e != NULL && e->hasUdpAssoc) {
        if (outRelay != NULL) *outRelay = e->udpRelayAddr;
        ok = TRUE;
    }
    LeaveCriticalSection(&g_sockLock);
    return ok;
}

static void SockSetUdpAssoc(SOCKET s, SOCKET ctrlSock, const struct sockaddr_in* relay)
{
    SockEntry* e;
    SOCKET oldCtrl = INVALID_SOCKET;
    EnterCriticalSection(&g_sockLock);
    e = SockGetOrCreateLocked(s);
    if (e != NULL) {
        if (e->hasUdpAssoc && e->udpCtrlSock != INVALID_SOCKET && e->udpCtrlSock != ctrlSock) {
            oldCtrl = e->udpCtrlSock;
        }
        e->hasUdpAssoc = TRUE;
        e->udpCtrlSock = ctrlSock;
        e->udpRelayAddr = *relay;
    } else {
        oldCtrl = ctrlSock;
    }
    LeaveCriticalSection(&g_sockLock);
    if (oldCtrl != INVALID_SOCKET && real_closesocket != NULL) {
        real_closesocket(oldCtrl);
    }
}

static void SockSaveBind(SOCKET s, const struct sockaddr* addr, int addrLen)
{
    SockEntry* e;
    if (addr == NULL || addrLen <= 0 || addrLen > (int)sizeof(struct sockaddr_storage)) return;
    EnterCriticalSection(&g_sockLock);
    e = SockGetOrCreateLocked(s);
    if (e != NULL) {
        ZeroMemory(&e->origBind, sizeof(e->origBind));
        memcpy(&e->origBind, addr, (size_t)addrLen);
        e->origBindLen = addrLen;
        e->hasBind = TRUE;
    }
    LeaveCriticalSection(&g_sockLock);
}

static void SockApplyBindIp(SOCKET s, struct sockaddr* addr, int len)
{
    SockEntry* e;
    if (addr == NULL || len <= 0) return;
    EnterCriticalSection(&g_sockLock);
    e = SockFindLocked(s);
    if (e != NULL && e->hasBind && e->origBind.ss_family == addr->sa_family) {
        if (addr->sa_family == AF_INET && len >= (int)sizeof(struct sockaddr_in)) {
            struct sockaddr_in* dst = (struct sockaddr_in*)addr;
            const struct sockaddr_in* src = (const struct sockaddr_in*)&e->origBind;
            dst->sin_addr = src->sin_addr;
        } else if (addr->sa_family == AF_INET6 && len >= (int)sizeof(struct sockaddr_in6)) {
            struct sockaddr_in6* dst6 = (struct sockaddr_in6*)addr;
            const struct sockaddr_in6* src6 = (const struct sockaddr_in6*)&e->origBind;
            dst6->sin6_addr = src6->sin6_addr;
            dst6->sin6_scope_id = src6->sin6_scope_id;
        }
    }
    LeaveCriticalSection(&g_sockLock);
}

static void SockRemove(SOCKET s)
{
    SOCKET ctrl = INVALID_SOCKET;
    SockEntry* e;
    EnterCriticalSection(&g_sockLock);
    e = SockFindLocked(s);
    if (e != NULL) {
        if (e->hasUdpAssoc && e->udpCtrlSock != INVALID_SOCKET) {
            ctrl = e->udpCtrlSock;
        }
        e->inUse = FALSE;
        e->hasPeer = FALSE;
        e->hasBind = FALSE;
        e->hasUdpAssoc = FALSE;
        e->sock = INVALID_SOCKET;
        e->udpCtrlSock = INVALID_SOCKET;
    }
    LeaveCriticalSection(&g_sockLock);
    if (ctrl != INVALID_SOCKET && real_closesocket != NULL) {
        real_closesocket(ctrl);
    }
}

static BOOL IsLocalIpv4Bytes(const unsigned char b[4])
{
    if (b[0] == 127) return TRUE;                              /* 127.0.0.0/8 */
    if (b[0] == 10) return TRUE;                               /* 10.0.0.0/8 */
    if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return TRUE;  /* 172.16.0.0/12 */
    if (b[0] == 192 && b[1] == 168) return TRUE;               /* 192.168.0.0/16 */
    if (b[0] == 169 && b[1] == 254) return TRUE;               /* 169.254.0.0/16 */
    if (b[0] == 0) return TRUE;                                /* 0.0.0.0/8 */
    if (b[0] >= 224) return TRUE;                              /* multicast + broadcast */
    return FALSE;
}

static BOOL IsIpv4MappedV6(const unsigned char a[16])
{
    int i;
    for (i = 0; i < 10; i++) {
        if (a[i] != 0) return FALSE;
    }
    return (a[10] == 0xFF && a[11] == 0xFF);
}

static BOOL IsLocalOrPrivate(const struct sockaddr* sa, int len)
{
    if (sa == NULL || len < (int)sizeof(ADDRESS_FAMILY)) return TRUE;
    if (sa->sa_family == AF_INET) {
        const struct sockaddr_in* sin;
        const unsigned char* b;
        if (len < (int)sizeof(struct sockaddr_in)) return TRUE;
        sin = (const struct sockaddr_in*)sa;
        b = (const unsigned char*)&sin->sin_addr;
        return IsLocalIpv4Bytes(b);
    }
    if (sa->sa_family == AF_INET6) {
        const struct sockaddr_in6* sin6;
        const unsigned char* a;
        BOOL allZero = TRUE;
        int i;
        if (len < (int)sizeof(struct sockaddr_in6)) return TRUE;
        sin6 = (const struct sockaddr_in6*)sa;
        a = (const unsigned char*)&sin6->sin6_addr;
        for (i = 0; i < 15; i++) {
            if (a[i] != 0) { allZero = FALSE; break; }
        }
        if (allZero && (a[15] == 0 || a[15] == 1)) return TRUE; /* :: or ::1 */
        if (a[0] == 0xFE && (a[1] & 0xC0) == 0x80) return TRUE; /* fe80::/10 */
        if ((a[0] & 0xFE) == 0xFC) return TRUE;                 /* fc00::/7 */
        if (a[0] == 0xFF) return TRUE;                          /* ff00::/8 */
        if (IsIpv4MappedV6(a)) return IsLocalIpv4Bytes(a + 12);
        return FALSE;
    }
    return TRUE;
}

static void FormatAddr(const struct sockaddr* sa, int len, char* out, size_t outSz)
{
    char ip[64];
    int port = 0;
    ip[0] = '\0';
    if (sa != NULL && sa->sa_family == AF_INET && len >= (int)sizeof(struct sockaddr_in)) {
        const struct sockaddr_in* sin = (const struct sockaddr_in*)sa;
        inet_ntop(AF_INET, (void*)&sin->sin_addr, ip, sizeof(ip));
        port = ntohs(sin->sin_port);
    } else if (sa != NULL && sa->sa_family == AF_INET6 && len >= (int)sizeof(struct sockaddr_in6)) {
        const struct sockaddr_in6* sin6 = (const struct sockaddr_in6*)sa;
        inet_ntop(AF_INET6, (void*)&sin6->sin6_addr, ip, sizeof(ip));
        port = ntohs(sin6->sin6_port);
    } else {
        _snprintf_s(out, outSz, _TRUNCATE, "unknown");
        return;
    }
    _snprintf_s(out, outSz, _TRUNCATE, "%s:%d", ip, port);
}

static int WaitFd(SOCKET s, BOOL forWrite, int timeoutMs)
{
    fd_set fds, errFds;
    struct timeval tv;
    int r;
    FD_ZERO(&fds);
    FD_ZERO(&errFds);
    FD_SET(s, &fds);
    FD_SET(s, &errFds);
    tv.tv_sec = timeoutMs / 1000;
    tv.tv_usec = (timeoutMs % 1000) * 1000;
    r = select(0, forWrite ? NULL : &fds, forWrite ? &fds : NULL, &errFds, &tv);
    if (r <= 0) return -1;
    if (FD_ISSET(s, &errFds) && !FD_ISSET(s, &fds)) return -1;
    return 0;
}

static int SendAllNb(SOCKET s, const char* buf, int len, int timeoutMs)
{
    int sent = 0;
    ULONGLONG deadline = GetTickCount64() + (ULONGLONG)timeoutMs;
    while (sent < len) {
        int r = send(s, buf + sent, len - sent, 0);
        if (r > 0) {
            sent += r;
            continue;
        }
        if (r == SOCKET_ERROR) {
            int err = WSAGetLastError();
            if (err == WSAEWOULDBLOCK) {
                ULONGLONG now = GetTickCount64();
                int rem;
                if (now >= deadline) return -1;
                rem = (int)(deadline - now);
                if (WaitFd(s, TRUE, rem) != 0) return -1;
                continue;
            }
        }
        return -1;
    }
    return 0;
}

static int RecvAllNb(SOCKET s, char* buf, int len, int timeoutMs)
{
    int got = 0;
    ULONGLONG deadline = GetTickCount64() + (ULONGLONG)timeoutMs;
    while (got < len) {
        int r = recv(s, buf + got, len - got, 0);
        if (r > 0) {
            got += r;
            continue;
        }
        if (r == 0) return -1;
        if (r == SOCKET_ERROR) {
            int err = WSAGetLastError();
            if (err == WSAEWOULDBLOCK) {
                ULONGLONG now = GetTickCount64();
                int rem;
                if (now >= deadline) return -1;
                rem = (int)(deadline - now);
                if (WaitFd(s, FALSE, rem) != 0) return -1;
                continue;
            }
        }
        return -1;
    }
    return 0;
}

static int Socks5ConnectTcp(SOCKET s, const struct sockaddr* target, int targetLen)
{
    int r;
    int err;
    unsigned char greet[3] = { 0x05, 0x01, 0x00 };
    unsigned char greetRep[2];
    unsigned char req[22];
    int reqLen = 0;
    unsigned char repHdr[4];
    unsigned char drain[260];
    int drainLen = 0;
    char addrStr[96];

    FormatAddr(target, targetLen, addrStr, sizeof(addrStr));

    if (target->sa_family == AF_INET) {
        struct sockaddr_in proxy;
        ZeroMemory(&proxy, sizeof(proxy));
        proxy.sin_family = AF_INET;
        proxy.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
        proxy.sin_port = htons(SOCKS_PORT);
        r = real_connect(s, (struct sockaddr*)&proxy, sizeof(proxy));
    } else if (target->sa_family == AF_INET6) {
        struct sockaddr_in6 proxy6;
        DWORD v6only = 0;
        setsockopt(s, IPPROTO_IPV6, IPV6_V6ONLY, (const char*)&v6only, sizeof(v6only));
        ZeroMemory(&proxy6, sizeof(proxy6));
        proxy6.sin6_family = AF_INET6;
        proxy6.sin6_addr.u.Byte[10] = 0xFF;
        proxy6.sin6_addr.u.Byte[11] = 0xFF;
        proxy6.sin6_addr.u.Byte[12] = 127;
        proxy6.sin6_addr.u.Byte[13] = 0;
        proxy6.sin6_addr.u.Byte[14] = 0;
        proxy6.sin6_addr.u.Byte[15] = 1;
        proxy6.sin6_port = htons(SOCKS_PORT);
        r = real_connect(s, (struct sockaddr*)&proxy6, sizeof(proxy6));
    } else {
        WSASetLastError(WSAEHOSTUNREACH);
        return SOCKET_ERROR;
    }

    if (r == SOCKET_ERROR) {
        err = WSAGetLastError();
        if (err == WSAEWOULDBLOCK || err == WSAEINPROGRESS) {
            int soErr = 0;
            int soLen = sizeof(soErr);
            if (WaitFd(s, TRUE, 2500) != 0) {
                getsockopt(s, SOL_SOCKET, SO_ERROR, (char*)&soErr, &soLen);
                HookLog("TCP %s -> proxy connect fail (SO_ERROR=%d)", addrStr, soErr);
                WSASetLastError(WSAECONNREFUSED);
                return SOCKET_ERROR;
            }
            if (getsockopt(s, SOL_SOCKET, SO_ERROR, (char*)&soErr, &soLen) != 0 || soErr != 0) {
                HookLog("TCP %s -> proxy SO_ERROR=%d", addrStr, soErr);
                WSASetLastError(WSAECONNREFUSED);
                return SOCKET_ERROR;
            }
        } else if (err == WSAEAFNOSUPPORT || err == WSAEINVAL) {
            HookLog("TCP %s -> AF not supported (%d)", addrStr, err);
            WSASetLastError(WSAEHOSTUNREACH);
            return SOCKET_ERROR;
        } else {
            HookLog("TCP %s -> proxy connect err=%d", addrStr, err);
            WSASetLastError(WSAECONNREFUSED);
            return SOCKET_ERROR;
        }
    }

    if (SendAllNb(s, (const char*)greet, 3, 2000) != 0 ||
        RecvAllNb(s, (char*)greetRep, 2, 2000) != 0 ||
        greetRep[0] != 0x05 || greetRep[1] != 0x00) {
        HookLog("TCP %s -> SOCKS5 greeting failed", addrStr);
        WSASetLastError(WSAECONNREFUSED);
        return SOCKET_ERROR;
    }

    req[0] = 0x05;
    req[1] = 0x01; /* CONNECT */
    req[2] = 0x00;
    if (target->sa_family == AF_INET) {
        const struct sockaddr_in* sin = (const struct sockaddr_in*)target;
        req[3] = 0x01; /* IPv4 */
        memcpy(req + 4, &sin->sin_addr, 4);
        memcpy(req + 8, &sin->sin_port, 2);
        reqLen = 10;
    } else {
        const struct sockaddr_in6* sin6 = (const struct sockaddr_in6*)target;
        const unsigned char* a = (const unsigned char*)&sin6->sin6_addr;
        if (IsIpv4MappedV6(a)) {
            req[3] = 0x01;
            memcpy(req + 4, a + 12, 4);
            memcpy(req + 8, &sin6->sin6_port, 2);
            reqLen = 10;
        } else {
            req[3] = 0x04; /* IPv6 */
            memcpy(req + 4, a, 16);
            memcpy(req + 20, &sin6->sin6_port, 2);
            reqLen = 22;
        }
    }

    if (SendAllNb(s, (const char*)req, reqLen, 2000) != 0 ||
        RecvAllNb(s, (char*)repHdr, 4, 12000) != 0 ||
        repHdr[0] != 0x05 || repHdr[1] != 0x00) {
        HookLog("TCP %s -> SOCKS5 CONNECT failed (rep=0x%02X)", addrStr, (unsigned)repHdr[1]);
        WSASetLastError(WSAECONNREFUSED);
        return SOCKET_ERROR;
    }

    if (repHdr[3] == 0x01) {
        drainLen = 6;
    } else if (repHdr[3] == 0x04) {
        drainLen = 18;
    } else if (repHdr[3] == 0x03) {
        unsigned char dlen = 0;
        if (RecvAllNb(s, (char*)&dlen, 1, 2000) != 0) {
            WSASetLastError(WSAECONNREFUSED);
            return SOCKET_ERROR;
        }
        drainLen = (int)dlen + 2;
    }
    if (drainLen > 0 && RecvAllNb(s, (char*)drain, drainLen, 2000) != 0) {
        WSASetLastError(WSAECONNREFUSED);
        return SOCKET_ERROR;
    }

    HookLog("TCP %s -> SOCKS5 OK", addrStr);
    return 0;
}

static BOOL EnsureSocks5UdpAssoc(SOCKET s, struct sockaddr_in* outRelay)
{
    SOCKET ctrl;
    struct sockaddr_in proxy;
    DWORD tv = 1500;
    unsigned char greet[3] = { 0x05, 0x01, 0x00 };
    unsigned char greetRep[2];
    unsigned char req[10] = { 0x05, 0x03, 0x00, 0x01, 0, 0, 0, 0, 0, 0 };
    unsigned char repHdr[4];
    unsigned char addrBuf[18];
    struct sockaddr_in relay;

    if (SockGetUdpAssoc(s, outRelay)) return TRUE;

    ctrl = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
    if (ctrl == INVALID_SOCKET) return FALSE;

    setsockopt(ctrl, SOL_SOCKET, SO_RCVTIMEO, (const char*)&tv, sizeof(tv));
    setsockopt(ctrl, SOL_SOCKET, SO_SNDTIMEO, (const char*)&tv, sizeof(tv));

    ZeroMemory(&proxy, sizeof(proxy));
    proxy.sin_family = AF_INET;
    proxy.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    proxy.sin_port = htons(SOCKS_PORT);

    if (real_connect(ctrl, (struct sockaddr*)&proxy, sizeof(proxy)) == SOCKET_ERROR) {
        real_closesocket(ctrl);
        return FALSE;
    }
    if (SendAllNb(ctrl, (const char*)greet, 3, 1500) != 0 ||
        RecvAllNb(ctrl, (char*)greetRep, 2, 1500) != 0 ||
        greetRep[0] != 0x05 || greetRep[1] != 0x00) {
        real_closesocket(ctrl);
        return FALSE;
    }
    if (SendAllNb(ctrl, (const char*)req, 10, 1500) != 0 ||
        RecvAllNb(ctrl, (char*)repHdr, 4, 2000) != 0 ||
        repHdr[0] != 0x05 || repHdr[1] != 0x00) {
        real_closesocket(ctrl);
        return FALSE;
    }

    ZeroMemory(&relay, sizeof(relay));
    relay.sin_family = AF_INET;
    if (repHdr[3] == 0x01) {
        if (RecvAllNb(ctrl, (char*)addrBuf, 6, 1500) != 0) {
            real_closesocket(ctrl);
            return FALSE;
        }
        memcpy(&relay.sin_addr, addrBuf, 4);
        memcpy(&relay.sin_port, addrBuf + 4, 2);
        if (relay.sin_addr.s_addr == 0) {
            relay.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
        }
    } else if (repHdr[3] == 0x04) {
        if (RecvAllNb(ctrl, (char*)addrBuf, 18, 1500) != 0) {
            real_closesocket(ctrl);
            return FALSE;
        }
        relay.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
        memcpy(&relay.sin_port, addrBuf + 16, 2);
    } else {
        real_closesocket(ctrl);
        return FALSE;
    }

    SockSetUdpAssoc(s, ctrl, &relay);
    if (outRelay != NULL) *outRelay = relay;
    HookLog("UDP ASSOC OK -> relay 127.0.0.1:%d", (int)ntohs(relay.sin_port));
    return TRUE;
}

static int WSAAPI hook_bind(SOCKET s, const struct sockaddr* name, int namelen)
{
    if (name != NULL && name->sa_family == AF_INET && namelen >= (int)sizeof(struct sockaddr_in)) {
        const struct sockaddr_in* sin = (const struct sockaddr_in*)name;
        const unsigned char* b = (const unsigned char*)&sin->sin_addr;
        if (sin->sin_addr.s_addr != 0 && b[0] != 127) {
            struct sockaddr_in anyAddr = *sin;
            char addrStr[96];
            int r;
            SockSaveBind(s, name, namelen);
            anyAddr.sin_addr.s_addr = htonl(INADDR_ANY);
            FormatAddr(name, namelen, addrStr, sizeof(addrStr));
            r = real_bind(s, (struct sockaddr*)&anyAddr, sizeof(anyAddr));
            HookLog("BIND %s -> 0.0.0.0:%d r=%d", addrStr, (int)ntohs(sin->sin_port), r);
            return r;
        }
    } else if (name != NULL && name->sa_family == AF_INET6 && namelen >= (int)sizeof(struct sockaddr_in6)) {
        const struct sockaddr_in6* sin6 = (const struct sockaddr_in6*)name;
        const unsigned char* a = (const unsigned char*)&sin6->sin6_addr;
        BOOL allZero = TRUE;
        BOOL isLoopback = TRUE;
        int i;
        for (i = 0; i < 16; i++) {
            if (a[i] != 0) allZero = FALSE;
            if (i < 15 && a[i] != 0) isLoopback = FALSE;
        }
        if (a[15] != 1) isLoopback = FALSE;
        if (!allZero && !isLoopback) {
            struct sockaddr_in6 any6 = *sin6;
            char addrStr[96];
            int r;
            SockSaveBind(s, name, namelen);
            ZeroMemory(&any6.sin6_addr, 16);
            any6.sin6_scope_id = 0;
            FormatAddr(name, namelen, addrStr, sizeof(addrStr));
            r = real_bind(s, (struct sockaddr*)&any6, sizeof(any6));
            HookLog("BIND %s -> [::]:%d r=%d", addrStr, (int)ntohs(sin6->sin6_port), r);
            return r;
        }
    }
    return real_bind(s, name, namelen);
}

static int WSAAPI hook_getsockname(SOCKET s, struct sockaddr* name, int* namelen)
{
    int r = real_getsockname(s, name, namelen);
    if (r == 0 && name != NULL && namelen != NULL) {
        SockApplyBindIp(s, name, *namelen);
    }
    return r;
}

static int WSAAPI hook_connect(SOCKET s, const struct sockaddr* name, int namelen)
{
    int sockType = 0;
    int optLen = sizeof(sockType);
    if (name == NULL || IsLocalOrPrivate(name, namelen)) {
        return real_connect(s, name, namelen);
    }
    if (getsockopt(s, SOL_SOCKET, SO_TYPE, (char*)&sockType, &optLen) == 0 && sockType != SOCK_STREAM) {
        return real_connect(s, name, namelen);
    }
    SockSavePeer(s, name, namelen);
    return Socks5ConnectTcp(s, name, namelen);
}

static int WSAAPI hook_WSAConnect(
    SOCKET s,
    const struct sockaddr* name,
    int namelen,
    LPWSABUF lpCallerData,
    LPWSABUF lpCalleeData,
    LPQOS lpSQOS,
    LPQOS lpGQOS)
{
    int sockType = 0;
    int optLen = sizeof(sockType);
    if (name == NULL || IsLocalOrPrivate(name, namelen)) {
        return real_WSAConnect(s, name, namelen, lpCallerData, lpCalleeData, lpSQOS, lpGQOS);
    }
    if (getsockopt(s, SOL_SOCKET, SO_TYPE, (char*)&sockType, &optLen) == 0 && sockType != SOCK_STREAM) {
        return real_WSAConnect(s, name, namelen, lpCallerData, lpCalleeData, lpSQOS, lpGQOS);
    }
    SockSavePeer(s, name, namelen);
    return Socks5ConnectTcp(s, name, namelen);
}

static int WSAAPI hook_getpeername(SOCKET s, struct sockaddr* name, int* namelen)
{
    if (SockGetPeer(s, name, namelen)) {
        return 0;
    }
    return real_getpeername(s, name, namelen);
}

static int WSAAPI hook_closesocket(SOCKET s)
{
    SockRemove(s);
    return real_closesocket(s);
}

static int WSAAPI hook_sendto(
    SOCKET s,
    const char* buf,
    int len,
    int flags,
    const struct sockaddr* to,
    int tolen)
{
    struct sockaddr_in relay;
    unsigned char ip4[4];
    unsigned short portN;
    unsigned char stackPkt[1536];
    unsigned char* pkt = stackPkt;
    BOOL heapAlloc = FALSE;
    int total;
    int r;

    if (to == NULL || IsLocalOrPrivate(to, tolen)) {
        return real_sendto(s, buf, len, flags, to, tolen);
    }
    if (!IsSocksUdpMode()) {
        WSASetLastError(WSAEHOSTUNREACH);
        return SOCKET_ERROR;
    }

    if (to->sa_family == AF_INET && tolen >= (int)sizeof(struct sockaddr_in)) {
        const struct sockaddr_in* sin = (const struct sockaddr_in*)to;
        memcpy(ip4, &sin->sin_addr, 4);
        portN = sin->sin_port;
    } else if (to->sa_family == AF_INET6 && tolen >= (int)sizeof(struct sockaddr_in6)) {
        const struct sockaddr_in6* sin6 = (const struct sockaddr_in6*)to;
        const unsigned char* a = (const unsigned char*)&sin6->sin6_addr;
        if (!IsIpv4MappedV6(a)) {
            WSASetLastError(WSAEHOSTUNREACH);
            return SOCKET_ERROR;
        }
        memcpy(ip4, a + 12, 4);
        portN = sin6->sin6_port;
    } else {
        WSASetLastError(WSAEHOSTUNREACH);
        return SOCKET_ERROR;
    }

    if (!EnsureSocks5UdpAssoc(s, &relay)) {
        WSASetLastError(WSAEHOSTUNREACH);
        return SOCKET_ERROR;
    }

    if (len < 0 || len > 65500) {
        WSASetLastError(WSAEMSGSIZE);
        return SOCKET_ERROR;
    }

    total = 10 + len;
    if (total > (int)sizeof(stackPkt)) {
        pkt = (unsigned char*)malloc((size_t)total);
        if (pkt == NULL) {
            WSASetLastError(WSAENOBUFS);
            return SOCKET_ERROR;
        }
        heapAlloc = TRUE;
    }

    pkt[0] = 0x00;
    pkt[1] = 0x00;
    pkt[2] = 0x00; /* FRAG */
    pkt[3] = 0x01; /* IPv4 */
    memcpy(pkt + 4, ip4, 4);
    memcpy(pkt + 8, &portN, 2);
    if (len > 0 && buf != NULL) {
        memcpy(pkt + 10, buf, (size_t)len);
    }

    r = real_sendto(s, (const char*)pkt, total, flags, (struct sockaddr*)&relay, sizeof(relay));
    if (r == SOCKET_ERROR) {
        int err = WSAGetLastError();
        if (err == WSAEAFNOSUPPORT || err == WSAEINVAL) {
            struct sockaddr_in6 relay6;
            ZeroMemory(&relay6, sizeof(relay6));
            relay6.sin6_family = AF_INET6;
            relay6.sin6_addr.u.Byte[10] = 0xFF;
            relay6.sin6_addr.u.Byte[11] = 0xFF;
            relay6.sin6_addr.u.Byte[12] = 127;
            relay6.sin6_addr.u.Byte[15] = 1;
            relay6.sin6_port = relay.sin_port;
            r = real_sendto(s, (const char*)pkt, total, flags, (struct sockaddr*)&relay6, sizeof(relay6));
            if (r == SOCKET_ERROR) err = WSAGetLastError();
        }
        if (r == SOCKET_ERROR && err != WSAEWOULDBLOCK) {
            HookLog("UDP sendto relay err=%d", err);
        }
    }

    if (heapAlloc) free(pkt);
    if (r >= 10) return r - 10;
    return r;
}

static int WSAAPI hook_WSASendTo(
    SOCKET s,
    LPWSABUF lpBuffers,
    DWORD dwBufferCount,
    LPDWORD lpNumberOfBytesSent,
    DWORD dwFlags,
    const struct sockaddr* lpTo,
    int iToLen,
    LPWSAOVERLAPPED lpOverlapped,
    LPWSAOVERLAPPED_COMPLETION_ROUTINE lpCompletionRoutine)
{
    DWORD i;
    DWORD total = 0;
    char stackBuf[2048];
    char* flat = stackBuf;
    BOOL heapAlloc = FALSE;
    int r;

    if (lpTo == NULL || IsLocalOrPrivate(lpTo, iToLen)) {
        return real_WSASendTo(s, lpBuffers, dwBufferCount, lpNumberOfBytesSent, dwFlags,
            lpTo, iToLen, lpOverlapped, lpCompletionRoutine);
    }
    if (!IsSocksUdpMode()) {
        WSASetLastError(WSAEHOSTUNREACH);
        return SOCKET_ERROR;
    }
    if (lpBuffers == NULL || dwBufferCount == 0) {
        return real_WSASendTo(s, lpBuffers, dwBufferCount, lpNumberOfBytesSent, dwFlags,
            lpTo, iToLen, lpOverlapped, lpCompletionRoutine);
    }

    for (i = 0; i < dwBufferCount; i++) {
        if (lpBuffers[i].len > 65500 || total + lpBuffers[i].len > 65500) {
            WSASetLastError(WSAEMSGSIZE);
            return SOCKET_ERROR;
        }
        total += lpBuffers[i].len;
    }
    if (total > sizeof(stackBuf)) {
        flat = (char*)malloc((size_t)total);
        if (flat == NULL) {
            WSASetLastError(WSAENOBUFS);
            return SOCKET_ERROR;
        }
        heapAlloc = TRUE;
    }
    total = 0;
    for (i = 0; i < dwBufferCount; i++) {
        if (lpBuffers[i].len > 0 && lpBuffers[i].buf != NULL) {
            memcpy(flat + total, lpBuffers[i].buf, lpBuffers[i].len);
            total += lpBuffers[i].len;
        }
    }

    r = hook_sendto(s, flat, (int)total, (int)dwFlags, lpTo, iToLen);
    if (heapAlloc) free(flat);
    if (r == SOCKET_ERROR) return SOCKET_ERROR;
    if (lpNumberOfBytesSent != NULL) *lpNumberOfBytesSent = (DWORD)r;
    return 0;
}

static int WSAAPI hook_recvfrom(
    SOCKET s,
    char* buf,
    int len,
    int flags,
    struct sockaddr* from,
    int* fromlen)
{
    char stackTmp[2112];
    char* tmp = stackTmp;
    BOOL heapAlloc = FALSE;
    int tmpCap;
    int r;
    int hdrLen = 0;
    int payLen;

    if (!SockGetUdpAssoc(s, NULL)) {
        return real_recvfrom(s, buf, len, flags, from, fromlen);
    }
    if (len < 0) return real_recvfrom(s, buf, len, flags, from, fromlen);

    tmpCap = len + 64;
    if (tmpCap > (int)sizeof(stackTmp)) {
        tmp = (char*)malloc((size_t)tmpCap);
        if (tmp == NULL) {
            return real_recvfrom(s, buf, len, flags, from, fromlen);
        }
        heapAlloc = TRUE;
    }

    r = real_recvfrom(s, tmp, tmpCap, flags, from, fromlen);
    if (r >= 10 && tmp[0] == 0x00 && tmp[1] == 0x00 && tmp[2] == 0x00) {
        unsigned char atyp = (unsigned char)tmp[3];
        if (atyp == 0x01 && r >= 10) {
            hdrLen = 10;
            if (from != NULL && fromlen != NULL && *fromlen >= (int)sizeof(struct sockaddr_in)) {
                struct sockaddr_in* sin = (struct sockaddr_in*)from;
                ZeroMemory(sin, sizeof(*sin));
                sin->sin_family = AF_INET;
                memcpy(&sin->sin_addr, tmp + 4, 4);
                memcpy(&sin->sin_port, tmp + 8, 2);
                *fromlen = (int)sizeof(struct sockaddr_in);
            }
        } else if (atyp == 0x04 && r >= 22) {
            hdrLen = 22;
            if (from != NULL && fromlen != NULL && *fromlen >= (int)sizeof(struct sockaddr_in6)) {
                struct sockaddr_in6* sin6 = (struct sockaddr_in6*)from;
                ZeroMemory(sin6, sizeof(*sin6));
                sin6->sin6_family = AF_INET6;
                memcpy(&sin6->sin6_addr, tmp + 4, 16);
                memcpy(&sin6->sin6_port, tmp + 20, 2);
                *fromlen = (int)sizeof(struct sockaddr_in6);
            }
        }
    }

    if (hdrLen > 0) {
        payLen = r - hdrLen;
        if (payLen > len) payLen = len;
        if (payLen > 0 && buf != NULL) {
            memcpy(buf, tmp + hdrLen, (size_t)payLen);
        }
        if (heapAlloc) free(tmp);
        return payLen;
    }

    if (r > 0 && buf != NULL) {
        int cp = (r > len) ? len : r;
        memcpy(buf, tmp, (size_t)cp);
        r = cp;
    }
    if (heapAlloc) free(tmp);
    return r;
}

static BOOL ShouldSkipModule(HMODULE hMod, const char* modPath)
{
    char lower[MAX_PATH];
    if (hMod == NULL || hMod == g_hSelf) return TRUE;
    if (modPath == NULL || modPath[0] == '\0') return TRUE;
    strncpy_s(lower, sizeof(lower), modPath, _TRUNCATE);
    _strlwr_s(lower, sizeof(lower));
    if (strstr(lower, "\\windows\\system32\\") != NULL) return TRUE;
    if (strstr(lower, "\\windows\\winsxs\\") != NULL) return TRUE;
    if (strstr(lower, "\\windows\\syswow64\\") != NULL) return TRUE;
    if (strstr(lower, "ws2_32.dll") != NULL) return TRUE;
    if (strstr(lower, "skydive_proxy.dll") != NULL) return TRUE;
    return FALSE;
}

static void* MatchHookTarget(ULONG_PTR fnAddr)
{
    if (fnAddr == (ULONG_PTR)real_bind)        return (void*)hook_bind;
    if (fnAddr == (ULONG_PTR)real_getsockname) return (void*)hook_getsockname;
    if (fnAddr == (ULONG_PTR)real_connect)     return (void*)hook_connect;
    if (fnAddr == (ULONG_PTR)real_WSAConnect)  return (void*)hook_WSAConnect;
    if (fnAddr == (ULONG_PTR)real_getpeername) return (void*)hook_getpeername;
    if (fnAddr == (ULONG_PTR)real_closesocket) return (void*)hook_closesocket;
    if (fnAddr == (ULONG_PTR)real_sendto)      return (void*)hook_sendto;
    if (fnAddr == (ULONG_PTR)real_WSASendTo)   return (void*)hook_WSASendTo;
    if (fnAddr == (ULONG_PTR)real_recvfrom)    return (void*)hook_recvfrom;
    return NULL;
}

static int PatchModuleIat(HMODULE hMod, const char* modName)
{
    int patched = 0;
    BYTE* base = (BYTE*)hMod;
    IMAGE_DOS_HEADER* dos;
    IMAGE_NT_HEADERS* nt;
    IMAGE_DATA_DIRECTORY impDir;
    IMAGE_IMPORT_DESCRIPTOR* imp;

    __try {
        dos = (IMAGE_DOS_HEADER*)base;
        if (dos->e_magic != IMAGE_DOS_SIGNATURE) return 0;
        nt = (IMAGE_NT_HEADERS*)(base + dos->e_lfanew);
        if (nt->Signature != IMAGE_NT_SIGNATURE) return 0;
        impDir = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT];
        if (impDir.VirtualAddress == 0 || impDir.Size == 0) return 0;

        imp = (IMAGE_IMPORT_DESCRIPTOR*)(base + impDir.VirtualAddress);
        for (; imp->Name != 0; imp++) {
            const char* dllName = (const char*)(base + imp->Name);
            IMAGE_THUNK_DATA* thunk;
            if (_stricmp(dllName, "ws2_32.dll") != 0) continue;
            if (imp->FirstThunk == 0) continue;

            thunk = (IMAGE_THUNK_DATA*)(base + imp->FirstThunk);
            for (; thunk->u1.Function != 0; thunk++) {
                void* replacement = MatchHookTarget((ULONG_PTR)thunk->u1.Function);
                if (replacement != NULL) {
                    DWORD oldProt = 0;
                    if (VirtualProtect(&thunk->u1.Function, sizeof(ULONG_PTR), PAGE_READWRITE, &oldProt)) {
                        InterlockedExchangePointer((PVOID volatile*)&thunk->u1.Function, replacement);
                        VirtualProtect(&thunk->u1.Function, sizeof(ULONG_PTR), oldProt, &oldProt);
                        patched++;
                    }
                }
            }
        }
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return patched;
    }

    if (patched > 0) {
        HookLog("IAT patched %d slot(s) in %s", patched, modName);
    }
    return patched;
}

static int PatchAllModules(void)
{
    int total = 0;
    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE, GetCurrentProcessId());
    MODULEENTRY32 me;
    if (snap == INVALID_HANDLE_VALUE) return 0;

    ZeroMemory(&me, sizeof(me));
    me.dwSize = sizeof(me);
    if (Module32First(snap, &me)) {
        do {
            if (!ShouldSkipModule(me.hModule, me.szExePath)) {
                total += PatchModuleIat(me.hModule, me.szModule);
            }
        } while (Module32Next(snap, &me));
    }
    CloseHandle(snap);
    return total;
}

static DWORD WINAPI InitHookThread(LPVOID param)
{
    HMODULE hWs2;
    int i;
    (void)param;

    InitializeCriticalSection(&g_logLock);
    InitializeCriticalSection(&g_sockLock);
    InitializeCriticalSection(&g_cfgLock);
    ZeroMemory(g_socks, sizeof(g_socks));
    InterlockedExchange(&g_initialized, 1);

    hWs2 = GetModuleHandleA("ws2_32.dll");
    if (hWs2 == NULL) hWs2 = LoadLibraryA("ws2_32.dll");
    if (hWs2 == NULL) {
        HookLog("ERROR: ws2_32.dll not found");
        return 1;
    }

    real_bind        = (fn_bind)GetProcAddress(hWs2, "bind");
    real_getsockname = (fn_getsockname)GetProcAddress(hWs2, "getsockname");
    real_connect     = (fn_connect)GetProcAddress(hWs2, "connect");
    real_WSAConnect  = (fn_WSAConnect)GetProcAddress(hWs2, "WSAConnect");
    real_getpeername = (fn_getpeername)GetProcAddress(hWs2, "getpeername");
    real_closesocket = (fn_closesocket)GetProcAddress(hWs2, "closesocket");
    real_sendto      = (fn_sendto)GetProcAddress(hWs2, "sendto");
    real_WSASendTo   = (fn_WSASendTo)GetProcAddress(hWs2, "WSASendTo");
    real_recvfrom    = (fn_recvfrom)GetProcAddress(hWs2, "recvfrom");

    HookLog("Attached to process, proto=%s", IsSocksUdpMode() ? "socks" : "http");
    PatchAllModules();

    for (i = 0; i < 20; i++) {
        Sleep(250);
        PatchAllModules();
    }
    for (;;) {
        Sleep(3000);
        PatchAllModules();
    }
    return 0;
}

BOOL APIENTRY DllMain(HMODULE hinstDLL, DWORD fdwReason, LPVOID lpReserved)
{
    (void)lpReserved;
    if (fdwReason == DLL_PROCESS_ATTACH) {
        HANDLE hThread;
        g_hSelf = hinstDLL;
        DisableThreadLibraryCalls(hinstDLL);

        SetEnvironmentVariableA("HTTP_PROXY",  "http://127.0.0.1:10809");
        SetEnvironmentVariableA("HTTPS_PROXY", "http://127.0.0.1:10809");
        SetEnvironmentVariableA("ALL_PROXY",   "http://127.0.0.1:10809");
        SetEnvironmentVariableA("NO_PROXY",    "localhost,127.0.0.1,::1");
        SetEnvironmentVariableW(L"HTTP_PROXY",  L"http://127.0.0.1:10809");
        SetEnvironmentVariableW(L"HTTPS_PROXY", L"http://127.0.0.1:10809");
        SetEnvironmentVariableW(L"ALL_PROXY",   L"http://127.0.0.1:10809");
        SetEnvironmentVariableW(L"NO_PROXY",    L"localhost,127.0.0.1,::1");

        hThread = CreateThread(NULL, 0, InitHookThread, NULL, 0, NULL);
        if (hThread != NULL) CloseHandle(hThread);
    }
    return TRUE;
}
