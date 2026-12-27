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
{    public partial class AppCore
    {
        public static void StartWithProxyEnv(string fileName, string arguments = "", string workingDir = null)
        {
            string bypass = "localhost,127.0.0.1,::1," + Environment.MachineName;
            string httpProxy = "http://127.0.0.1:10809";

            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments ?? "",
                UseShellExecute = false
            };

            if (!string.IsNullOrEmpty(workingDir) && Directory.Exists(workingDir))
            {
                psi.WorkingDirectory = workingDir;
            }
            else
            {
                try
                {
                    string dir = Path.GetDirectoryName(fileName);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                        psi.WorkingDirectory = dir;
                }
                catch { }
            }

            psi.EnvironmentVariables["AG_LS_PROXY"] = httpProxy;
            psi.EnvironmentVariables["HTTP_PROXY"] = httpProxy;
            psi.EnvironmentVariables["HTTPS_PROXY"] = httpProxy;
            psi.EnvironmentVariables["ALL_PROXY"] = httpProxy;
            psi.EnvironmentVariables["NO_PROXY"] = bypass;
            psi.EnvironmentVariables["http_proxy"] = httpProxy;
            psi.EnvironmentVariables["https_proxy"] = httpProxy;
            psi.EnvironmentVariables["all_proxy"] = httpProxy;
            psi.EnvironmentVariables["no_proxy"] = bypass;

            Process.Start(psi);
        }

        public static void StartDirect(string fileName, string arguments = "", string workingDir = null)
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments ?? "",
                UseShellExecute = false
            };

            if (!string.IsNullOrEmpty(workingDir) && Directory.Exists(workingDir))
            {
                psi.WorkingDirectory = workingDir;
            }
            else
            {
                try
                {
                    string dir = Path.GetDirectoryName(fileName);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                        psi.WorkingDirectory = dir;
                }
                catch { }
            }

            string[] removeKeys = {
                "AG_LS_PROXY", "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY",
                "http_proxy", "https_proxy", "all_proxy", "no_proxy"
            };
            foreach (var k in removeKeys)
            {
                try { if (psi.EnvironmentVariables.ContainsKey(k)) psi.EnvironmentVariables.Remove(k); } catch { }
            }

            Process.Start(psi);
        }

        public static string GetAntigravityLaunchArgs(string appPath)
        {
            string args = "";
            if (!string.IsNullOrEmpty(appPath))
            {
                object shell = null;
                try
                {
                    string startMenu = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                    string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                    string[] lnks = new string[]
                    {
                        Path.Combine(startMenu, "Antigravity.lnk"),
                        Path.Combine(startMenu, "Antigravity IDE.lnk"),
                        Path.Combine(desktop, "Antigravity.lnk")
                    };

                    Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                    if (shellType != null)
                    {
                        shell = Activator.CreateInstance(shellType);
                        foreach (string lnk in lnks)
                        {
                            if (string.IsNullOrEmpty(lnk) || !File.Exists(lnk)) continue;
                            object sc = null;
                            try
                            {
                                sc = shellType.InvokeMember("CreateShortcut",
                                    System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                                if (sc == null) continue;
                                Type scType = sc.GetType();
                                string target = scType.InvokeMember("TargetPath",
                                    System.Reflection.BindingFlags.GetProperty, null, sc, null) as string;
                                string scArgs = scType.InvokeMember("Arguments",
                                    System.Reflection.BindingFlags.GetProperty, null, sc, null) as string;
                                if (!string.IsNullOrEmpty(target)
                                    && string.Equals(target.Trim(), appPath.Trim(), StringComparison.OrdinalIgnoreCase)
                                    && !string.IsNullOrEmpty(scArgs))
                                {
                                    args = scArgs.Trim();
                                    break;
                                }
                            }
                            catch { }
                            finally
                            {
                                if (sc != null && Marshal.IsComObject(sc))
                                {
                                    try { Marshal.FinalReleaseComObject(sc); } catch { }
                                }
                            }
                        }
                    }
                }
                catch { }
                finally
                {
                    if (shell != null && Marshal.IsComObject(shell))
                    {
                        try { Marshal.FinalReleaseComObject(shell); } catch { }
                    }
                }
            }

            if (args.IndexOf("--remote-debugging-port", StringComparison.OrdinalIgnoreCase) < 0)
            {
                bool prismDetected = false;
                try
                {
                    string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    string userProf = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    prismDetected = Directory.Exists(Path.Combine(localApp, "obsidian-prism"))
                        || Directory.Exists(Path.Combine(userProf, @".gemini\config\plugins\obsidian-prism"));
                    if (!prismDetected)
                    {
                        var watchers = Process.GetProcessesByName("obsidian-prism-watcher");
                        prismDetected = (watchers != null && watchers.Length > 0);
                        if (watchers != null)
                        {
                            foreach (var w in watchers) { try { w.Dispose(); } catch { } }
                        }
                    }
                }
                catch { }

                if (prismDetected)
                {
                    args = string.IsNullOrEmpty(args) ? "--remote-debugging-port=0" : (args + " --remote-debugging-port=0");
                }
            }

            return args.Trim();
        }

        private static DirectInfoResult QueryDirectProxyEndpoint(string url, IWebProxy proxy, int timeoutMs)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Proxy = proxy;
            req.KeepAlive = false;
            req.Headers.Add("Cache-Control", "no-cache");
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;

            var sw = Stopwatch.StartNew();
            using (var resp = req.GetResponse())
            using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                sw.Stop();
                string text = reader.ReadToEnd();
                var ser = new JavaScriptSerializer();
                var d = ser.Deserialize<Dictionary<string, object>>(text);
                string ip = "";
                if (d != null)
                {
                    if (d.ContainsKey("ip") && d["ip"] != null) ip = d["ip"].ToString();
                    else if (d.ContainsKey("query") && d["query"] != null) ip = d["query"].ToString();

                    string country = "";
                    if (d.ContainsKey("country") && d["country"] != null) country = d["country"].ToString();
                    else if (d.ContainsKey("countryCode") && d["countryCode"] != null) country = d["countryCode"].ToString();

                    string city = "";
                    if (d.ContainsKey("city") && d["city"] != null) city = d["city"].ToString();

                    return new DirectInfoResult
                    {
                        Ok = true,
                        Ip = ip,
                        Country = country,
                        City = city,
                        PingMs = (int)sw.ElapsedMilliseconds
                    };
                }
                return new DirectInfoResult { Ok = false, Error = "Пустой ответ сервера" };
            }
        }

        public static DirectInfoResult CheckSocks5Direct(string host, string port, string user, string pass)
        {
            try
            {
                int pt = 1080;
                int.TryParse(port, out pt);
                var sw = Stopwatch.StartNew();
                using (var client = new TcpClient())
                {
                    var ar = client.BeginConnect(host, pt, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(7000) || !client.Connected)
                    {
                        return new DirectInfoResult { Ok = false, Error = "Таймаут TCP-подключения к SOCKS5" };
                    }
                    client.EndConnect(ar);
                    client.ReceiveTimeout = 7000;
                    client.SendTimeout = 7000;

                    using (var ns = client.GetStream())
                    {
                        bool hasAuth = !string.IsNullOrEmpty(user);
                        byte[] greeting = hasAuth ? new byte[] { 0x05, 0x02, 0x00, 0x02 } : new byte[] { 0x05, 0x01, 0x00 };
                        ns.Write(greeting, 0, greeting.Length);

                        byte[] resp = new byte[2];
                        int r = ns.Read(resp, 0, 2);
                        if (r < 2 || resp[0] != 0x05)
                            return new DirectInfoResult { Ok = false, Error = "Сервер не отвечает по SOCKS5" };

                        if (resp[1] == 0xFF)
                            return new DirectInfoResult { Ok = false, Error = "SOCKS5 отклонил метод авторизации" };

                        if (resp[1] == 0x02)
                        {
                            if (!hasAuth)
                                return new DirectInfoResult { Ok = false, Error = "SOCKS5 требует логин и пароль" };

                            byte[] uBytes = Encoding.UTF8.GetBytes(user);
                            byte[] pBytes = Encoding.UTF8.GetBytes(pass ?? "");
                            if (uBytes.Length > 255 || pBytes.Length > 255)
                                return new DirectInfoResult { Ok = false, Error = "Слишком длинный логин или пароль" };

                            byte[] auth = new byte[3 + uBytes.Length + pBytes.Length];
                            auth[0] = 0x01;
                            auth[1] = (byte)uBytes.Length;
                            Buffer.BlockCopy(uBytes, 0, auth, 2, uBytes.Length);
                            auth[2 + uBytes.Length] = (byte)pBytes.Length;
                            Buffer.BlockCopy(pBytes, 0, auth, 3 + uBytes.Length, pBytes.Length);
                            ns.Write(auth, 0, auth.Length);

                            byte[] authResp = new byte[2];
                            int arRead = ns.Read(authResp, 0, 2);
                            if (arRead < 2 || authResp[1] != 0x00)
                                return new DirectInfoResult { Ok = false, Error = "Неверный логин или пароль SOCKS5" };
                        }

                        sw.Stop();
                        return new DirectInfoResult
                        {
                            Ok = true,
                            Ip = host,
                            Note = "SOCKS5 рукопожатие успешно",
                            PingMs = (int)sw.ElapsedMilliseconds
                        };
                    }
                }
            }
            catch (Exception ex)
            {
                string msg = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                return new DirectInfoResult { Ok = false, Error = msg };
            }
        }

        private static bool ReadExact(NetworkStream ns, byte[] buf, int count)
        {
            int off = 0;
            while (off < count)
            {
                int n = ns.Read(buf, off, count - off);
                if (n <= 0) return false;
                off += n;
            }
            return true;
        }

        public static bool TestProxyAlive(string host, string port, string user, string pass, string protocol = "http", int timeoutMs = 7500)
        {
            if (string.IsNullOrEmpty(host)) return false;
            int pt = 8000;
            if (!int.TryParse(port, out pt) || pt <= 0 || pt > 65535) pt = 8000;
            string proto = (!string.IsNullOrEmpty(protocol) && protocol.Trim().ToLowerInvariant().StartsWith("socks")) ? "socks" : "http";

            try
            {
                using (var client = new TcpClient())
                {
                    var ar = client.BeginConnect(host.Trim(), pt, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) return false;
                    client.EndConnect(ar);
                    client.SendTimeout = timeoutMs;
                    client.ReceiveTimeout = timeoutMs;

                    using (var ns = client.GetStream())
                    {
                        if (proto == "socks")
                        {
                            bool hasAuth = !string.IsNullOrEmpty(user);
                            byte[] greet = hasAuth ? new byte[] { 0x05, 0x02, 0x00, 0x02 } : new byte[] { 0x05, 0x01, 0x00 };
                            ns.Write(greet, 0, greet.Length);

                            byte[] resp = new byte[2];
                            if (!ReadExact(ns, resp, 2) || resp[0] != 0x05 || resp[1] == 0xFF) return false;

                            if (resp[1] == 0x02)
                            {
                                if (!hasAuth) return false;
                                byte[] uBytes = Encoding.UTF8.GetBytes(user);
                                byte[] pBytes = Encoding.UTF8.GetBytes(pass ?? "");
                                if (uBytes.Length > 255 || pBytes.Length > 255) return false;
                                byte[] auth = new byte[3 + uBytes.Length + pBytes.Length];
                                auth[0] = 0x01;
                                auth[1] = (byte)uBytes.Length;
                                Buffer.BlockCopy(uBytes, 0, auth, 2, uBytes.Length);
                                auth[2 + uBytes.Length] = (byte)pBytes.Length;
                                Buffer.BlockCopy(pBytes, 0, auth, 3 + uBytes.Length, pBytes.Length);
                                ns.Write(auth, 0, auth.Length);

                                byte[] authResp = new byte[2];
                                if (!ReadExact(ns, authResp, 2) || authResp[1] != 0x00) return false;
                            }

                            // SOCKS5 CONNECT 1.1.1.1:443 to confirm upstream actually routes traffic
                            byte[] req = new byte[] { 0x05, 0x01, 0x00, 0x01, 1, 1, 1, 1, 0x01, 0xBB };
                            ns.Write(req, 0, req.Length);
                            byte[] cResp = new byte[4];
                            return ReadExact(ns, cResp, 4) && cResp[0] == 0x05 && cResp[1] == 0x00;
                        }
                        else
                        {
                            var sb = new StringBuilder();
                            sb.Append("CONNECT 1.1.1.1:443 HTTP/1.1\r\n");
                            sb.Append("Host: 1.1.1.1:443\r\n");
                            if (!string.IsNullOrEmpty(user))
                            {
                                string creds = Convert.ToBase64String(Encoding.UTF8.GetBytes(user + ":" + (pass ?? "")));
                                sb.Append("Proxy-Authorization: Basic ").Append(creds).Append("\r\n");
                            }
                            sb.Append("\r\n");
                            byte[] reqBytes = Encoding.ASCII.GetBytes(sb.ToString());
                            ns.Write(reqBytes, 0, reqBytes.Length);

                            byte[] buf = new byte[512];
                            int read = ns.Read(buf, 0, buf.Length);
                            if (read <= 0) return false;
                            string header = Encoding.ASCII.GetString(buf, 0, read);
                            int lineEnd = header.IndexOf('\n');
                            string statusLine = lineEnd > 0 ? header.Substring(0, lineEnd) : header;
                            return statusLine.Contains(" 200");
                        }
                    }
                }
            }
            catch
            {
                return false;
            }
        }

        public static DirectInfoResult CheckDirectProxyInfo(string host, string port, string user, string pass, string protocol = "http")
        {
            if (!string.IsNullOrEmpty(protocol) && protocol.Trim().ToLowerInvariant().StartsWith("socks"))
            {
                return CheckSocks5Direct(host, port, user, pass);
            }

            try
            {
                int pt = 8000;
                int.TryParse(port, out pt);
                var proxy = new WebProxy(host, pt);
                if (!string.IsNullOrEmpty(user))
                {
                    proxy.Credentials = new NetworkCredential(user, pass ?? "");
                }

                try
                {
                    return QueryDirectProxyEndpoint("https://ipinfo.io/json", proxy, 9000);
                }
                catch (Exception ex1)
                {
                    Log("DirectInfo ipinfo.io: " + ex1.Message);
                    try
                    {
                        return QueryDirectProxyEndpoint("http://ip-api.com/json", proxy, 9000);
                    }
                    catch (Exception ex2)
                    {
                        Log("DirectInfo ip-api.com: " + ex2.Message);
                        return QueryDirectProxyEndpoint("https://api.ipify.org?format=json", proxy, 9000);
                    }
                }
            }
            catch (Exception ex)
            {
                string msg = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                return new DirectInfoResult { Ok = false, Error = msg };
            }
        }

        public static SpeedResult MeasureSpeed(string host = null, string port = null, string user = null, string pass = null)
        {
            try
            {
                IWebProxy proxy = null;
                if (!string.IsNullOrEmpty(host) && !string.IsNullOrEmpty(port))
                {
                    int pt = 8000;
                    int.TryParse(port, out pt);
                    var wp = new WebProxy(host, pt);
                    if (!string.IsNullOrEmpty(user))
                    {
                        wp.Credentials = new NetworkCredential(user, pass ?? "");
                    }
                    proxy = wp;
                }
                else
                {
                    proxy = new WebProxy("127.0.0.1", 10809);
                }

                string nocache = Guid.NewGuid().ToString("N");
                string url = "https://speed.cloudflare.com/__down?bytes=1048576&nocache=" + nocache;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Proxy = proxy;
                req.KeepAlive = false;
                req.Headers.Add("Cache-Control", "no-cache, no-store");
                req.Headers.Add("Pragma", "no-cache");
                req.Timeout = 10000;
                req.ReadWriteTimeout = 10000;

                var swPing = Stopwatch.StartNew();
                using (var resp = req.GetResponse())
                {
                    swPing.Stop();
                    int ping = (int)swPing.ElapsedMilliseconds;

                    var swDl = Stopwatch.StartNew();
                    using (var stream = resp.GetResponseStream())
                    {
                        byte[] buf = new byte[32768];
                        int total = 0;
                        int read = 0;
                        while (swDl.ElapsedMilliseconds < 3500 && (read = stream.Read(buf, 0, buf.Length)) > 0)
                        {
                            total += read;
                        }
                        swDl.Stop();
                        double sec = swDl.Elapsed.TotalSeconds;
                        if (sec <= 0.01) sec = 0.01;
                        double mbps = Math.Round(((total * 8.0) / 1000000.0) / sec, 2);
                        return new SpeedResult { Ok = true, Mbps = mbps, PingMs = ping };
                    }
                }
            }
            catch (Exception ex)
            {
                string msg = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                return new SpeedResult { Ok = false, Error = msg };
            }
        }

        public static bool TestSystemProxy(out string serverOut)
        {
            serverOut = "";
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    if (key == null) return false;
                    var enable = key.GetValue("ProxyEnable");
                    var server = key.GetValue("ProxyServer") as string;
                    serverOut = server ?? "";
                    return (enable is int && (int)enable == 1) && (server != null && server.Contains("10809"));
                }
            }
            catch { return false; }
        }

        public static bool TestSystemProxy()
        {
            string dummy;
            return TestSystemProxy(out dummy);
        }

        public static bool IsAnySystemProxyEnabled(out string serverOut)
        {
            serverOut = "";
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    if (key == null) return false;
                    var enable = key.GetValue("ProxyEnable");
                    var server = key.GetValue("ProxyServer") as string;
                    serverOut = server ?? "";
                    return (enable is int && (int)enable == 1);
                }
            }
            catch { return false; }
        }

        public static void NotifyWinInet()
        {
            try
            {
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_SETTINGS_CHANGED, IntPtr.Zero, 0);
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_REFRESH, IntPtr.Zero, 0);
            }
            catch { }
        }

        public static void SetSystemProxy(bool on, bool keepAuthPac = false)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true))
                {
                    if (key == null) return;
                    if (on)
                    {
                        key.SetValue("ProxyEnable", 1, RegistryValueKind.DWord);
                        key.SetValue("ProxyServer", "127.0.0.1:10809", RegistryValueKind.String);
                        key.SetValue("ProxyOverride", "<local>;localhost;127.0.0.1;::1;" + Environment.MachineName, RegistryValueKind.String);
                    }
                    else
                    {
                        key.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
                    }
                }
                if (!on)
                {
                    ClearGlobalProxyEnvVars(true);
                }
                PacServer.SyncState(!on && keepAuthPac);
                // Мгновенно уведомляем WinINet и приложения об изменении настроек прокси
                NotifyWinInet();
            }
            catch (Exception ex) { Log("SetSystemProxy: " + ex.Message); }
        }

        private static readonly string[] GlobalProxyEnvNames = { "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "http_proxy", "https_proxy", "all_proxy" };

        public static List<string> GetGlobalProxyEnvVars()
        {
            var found = new List<string>();
            foreach (var name in GlobalProxyEnvNames)
            {
                try
                {
                    string v = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
                    if (!string.IsNullOrEmpty(v)) found.Add(name);
                }
                catch { }
            }
            return found;
        }

        public static int ClearGlobalProxyEnvVars(bool onlyLocalProxy)
        {
            int removed = 0;
            foreach (var name in GlobalProxyEnvNames)
            {
                try
                {
                    string v = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
                    if (string.IsNullOrEmpty(v)) continue;
                    if (onlyLocalProxy && !v.Contains("127.0.0.1:10809") && !v.Contains("127.0.0.1:10808") && !v.Contains("localhost:10809"))
                        continue;
                    Environment.SetEnvironmentVariable(name, null, EnvironmentVariableTarget.User);
                    removed++;
                }
                catch (Exception ex) { Log("ClearGlobalProxyEnvVars(" + name + "): " + ex.Message); }
            }
            if (removed > 0) Log("Cleared " + removed + " stale global proxy env var(s) from User environment.");
            return removed;
        }

        public static bool ParseProxyUri(string raw, out ProxyItem item, out string error)
        {
            item = null;
            error = "";
            if (string.IsNullOrWhiteSpace(raw))
            {
                error = "Вставьте ссылку на прокси.";
                return false;
            }
            string s = raw.Trim();

            try
            {
                if (s.Contains("://"))
                {
                    var uri = new Uri(s);
                    string scheme = (uri.Scheme ?? "").ToLowerInvariant();
                    string proto = scheme.StartsWith("socks") ? "socks5" : "http";
                    string host = uri.Host;
                    if (string.IsNullOrEmpty(host))
                    {
                        error = "Не удалось определить хост.";
                        return false;
                    }
                    int port = uri.Port > 0 ? uri.Port : (proto == "socks5" ? 1080 : 8000);
                    string user = "";
                    string pass = "";
                    if (!string.IsNullOrEmpty(uri.UserInfo))
                    {
                        int colon = uri.UserInfo.IndexOf(':');
                        if (colon >= 0)
                        {
                            user = Uri.UnescapeDataString(uri.UserInfo.Substring(0, colon));
                            pass = Uri.UnescapeDataString(uri.UserInfo.Substring(colon + 1));
                        }
                        else
                        {
                            user = Uri.UnescapeDataString(uri.UserInfo);
                        }
                    }
                    item = new ProxyItem
                    {
                        name = proto.ToUpperInvariant() + " " + host,
                        protocol = proto == "socks5" ? "socks" : "http",
                        host = host,
                        port = port.ToString(),
                        user = user,
                        pass = pass
                    };
                    return true;
                }

                // Fallback: host:port[:user:pass]
                string[] parts = s.Split(':');
                if (parts.Length >= 2)
                {
                    int pt;
                    if (int.TryParse(parts[1].Trim(), out pt) && pt > 0 && pt <= 65535)
                    {
                        string host = parts[0].Trim();
                        string user = parts.Length >= 3 ? parts[2].Trim() : "";
                        string pass = parts.Length >= 4 ? string.Join(":", parts, 3, parts.Length - 3).Trim() : "";
                        item = new ProxyItem
                        {
                            name = "HTTP " + host,
                            protocol = "http",
                            host = host,
                            port = pt.ToString(),
                            user = user,
                            pass = pass
                        };
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                error = "Ошибка разбора ссылки: " + ex.Message;
                return false;
            }

            error = "Неверный формат. Пример: socks5://user:pass@1.2.3.4:8000";
            return false;
        }

    }
}
