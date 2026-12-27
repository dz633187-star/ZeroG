using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AntigravityProxyApp
{    public static class PacServer
    {
        private static readonly object _lock = new object();
        private static TcpListener _listener;
        private static volatile bool _running = false;
        public static int Port { get; private set; }
        public static bool IsRunning { get { return _running; } }

        private const string PacMarker = "/agproxy.pac";

        public static string BuildPacScript()
        {
            if (!AppCore.TestPort(10809, 150))
            {
                return "function FindProxyForURL(url, host) { return \"DIRECT\"; }\n";
            }
            return
                "function FindProxyForURL(url, host) {\n" +
                "  if (isPlainHostName(host) || host == \"localhost\" || shExpMatch(host, \"127.*\") || shExpMatch(host, \"192.168.*\") || shExpMatch(host, \"10.*\")) {\n" +
                "    return \"DIRECT\";\n" +
                "  }\n" +
                "  var h = host.toLowerCase();\n" +
                "  if (h == \"accounts.google.com\" || h == \"accounts.youtube.com\" || h == \"myaccount.google.com\" ||\n" +
                "      h == \"oauth2.googleapis.com\" || h == \"apis.google.com\" || h == \"people.googleapis.com\" || h == \"www.googleapis.com\" ||\n" +
                "      h == \"ssl.gstatic.com\" || h == \"www.gstatic.com\" || h == \"fonts.gstatic.com\" || h == \"lh3.googleusercontent.com\" ||\n" +
                "      h == \"antigravity.google\" || dnsDomainIs(h, \".antigravity.google\") ||\n" +
                "      h == \"aistudio.google.com\" || h == \"makersuite.google.com\" || h == \"gemini.google.com\" ||\n" +
                "      h == \"cloudcode-pa.googleapis.com\" || h == \"daily-cloudcode-pa.googleapis.com\" || h == \"generativelanguage.googleapis.com\" ||\n" +
                "      h == \"chatgpt.com\" || dnsDomainIs(h, \".chatgpt.com\") ||\n" +
                "      h == \"openai.com\" || dnsDomainIs(h, \".openai.com\") ||\n" +
                "      h == \"oaistatic.com\" || dnsDomainIs(h, \".oaistatic.com\") ||\n" +
                "      h == \"oaiusercontent.com\" || dnsDomainIs(h, \".oaiusercontent.com\") ||\n" +
                "      h == \"sora.com\" || dnsDomainIs(h, \".sora.com\") ||\n" +
                "      h == \"openai.org\" || dnsDomainIs(h, \".openai.org\") ||\n" +
                "      h == \"chatgpt.site\" || dnsDomainIs(h, \".chatgpt.site\") ||\n" +
                "      h == \"chatgpt-team.site\" || dnsDomainIs(h, \".chatgpt-team.site\") ||\n" +
                "      h == \"livekit.cloud\" || dnsDomainIs(h, \".livekit.cloud\") ||\n" +
                "      h == \"cdn.auth0.com\" || h == \"challenges.cloudflare.com\" ||\n" +
                "      h == \"arkoselabs.com\" || dnsDomainIs(h, \".arkoselabs.com\") ||\n" +
                "      h == \"featuregates.org\" || dnsDomainIs(h, \".featuregates.org\") ||\n" +
                "      h == \"statsigapi.net\" || dnsDomainIs(h, \".statsigapi.net\")) {\n" +
                "    return \"PROXY 127.0.0.1:10809; DIRECT\";\n" +
                "  }\n" +
                "  return \"DIRECT\";\n" +
                "}\n";
        }

        public static bool EnsureStarted()
        {
            lock (_lock)
            {
                if (_running && _listener != null) return true;
                for (int p = 10810; p <= 10819; p++)
                {
                    try
                    {
                        var l = new TcpListener(IPAddress.Loopback, p);
                        l.Start();
                        _listener = l;
                        Port = p;
                        _running = true;
                        var th = new System.Threading.Thread(AcceptLoop) { IsBackground = true, Name = "PacServer" };
                        th.Start();
                        AppCore.Log("PacServer started on 127.0.0.1:" + p);
                        return true;
                    }
                    catch { }
                }
                return false;
            }
        }

        private static void AcceptLoop()
        {
            while (_running)
            {
                TcpListener l;
                lock (_lock) { l = _listener; }
                if (l == null) break;
                try
                {
                    var client = l.AcceptTcpClient();
                    System.Threading.ThreadPool.QueueUserWorkItem(_ => HandleClient(client));
                }
                catch
                {
                    if (!_running) break;
                    System.Threading.Thread.Sleep(50);
                }
            }
        }

        private static void HandleClient(TcpClient client)
        {
            try
            {
                using (client)
                {
                    client.ReceiveTimeout = 2000;
                    client.SendTimeout = 2000;
                    using (var ns = client.GetStream())
                    {
                        byte[] buf = new byte[1024];
                        try { ns.Read(buf, 0, buf.Length); } catch { }
                        string body = BuildPacScript();
                        byte[] bodyBytes = Encoding.UTF8.GetBytes(body);
                        string hdr =
                            "HTTP/1.1 200 OK\r\n" +
                            "Content-Type: application/x-ns-proxy-autoconfig; charset=utf-8\r\n" +
                            "Cache-Control: no-cache, no-store, must-revalidate\r\n" +
                            "Connection: close\r\n" +
                            "Content-Length: " + bodyBytes.Length + "\r\n\r\n";
                        byte[] hdrBytes = Encoding.ASCII.GetBytes(hdr);
                        ns.Write(hdrBytes, 0, hdrBytes.Length);
                        ns.Write(bodyBytes, 0, bodyBytes.Length);
                    }
                }
            }
            catch { }
        }

        public static bool IsOurAutoConfig(string url)
        {
            return !string.IsNullOrEmpty(url) && url.Contains(PacMarker);
        }

        public static string GetRegistryAutoConfig()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    if (key == null) return "";
                    return (key.GetValue("AutoConfigURL") as string) ?? "";
                }
            }
            catch { return ""; }
        }

        public static void SyncState(bool enableAuthPac)
        {
            try
            {
                bool fullSysProxy = AppCore.TestSystemProxy();
                if (enableAuthPac && !fullSysProxy)
                {
                    if (!EnsureStarted()) return;
                    string cur = GetRegistryAutoConfig();
                    if (string.IsNullOrEmpty(cur) || IsOurAutoConfig(cur))
                    {
                        string target = string.Format("http://127.0.0.1:{0}{1}?v={2}", Port, PacMarker, DateTime.UtcNow.Ticks % 1000000);
                        using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true))
                        {
                            if (key != null) key.SetValue("AutoConfigURL", target, RegistryValueKind.String);
                        }
                        AppCore.NotifyWinInet();
                    }
                }
                else
                {
                    RemoveOurAutoConfig();
                    if (!enableAuthPac) StopListenerOnly();
                }
            }
            catch (Exception ex) { AppCore.Log("PacServer.SyncState: " + ex.Message); }
        }

        public static void RemoveOurAutoConfig()
        {
            try
            {
                string cur = GetRegistryAutoConfig();
                if (IsOurAutoConfig(cur))
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true))
                    {
                        if (key != null) key.DeleteValue("AutoConfigURL", false);
                    }
                    AppCore.NotifyWinInet();
                }
            }
            catch { }
        }

        private static void StopListenerOnly()
        {
            lock (_lock)
            {
                _running = false;
                try { if (_listener != null) _listener.Stop(); } catch { }
                _listener = null;
                Port = 0;
            }
        }

        public static void StopAndCleanup()
        {
            RemoveOurAutoConfig();
            StopListenerOnly();
        }
    }

}
