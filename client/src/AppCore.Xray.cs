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
        public const string AppVersion = "2.4.1";
        private const string RepoOwner = "dz633187-star";
        private const string RepoName = "ZeroG";

        [DllImport("wininet.dll", SetLastError = true)]
        private static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);

        private const int INTERNET_OPTION_SETTINGS_CHANGED = 39;
        private const int INTERNET_OPTION_REFRESH = 37;

        public static string AppRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AntigravityProxy");
        public static string XrayDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XrayNL");
        public static string XrayCfg = Path.Combine(XrayDir, "config.json");
        public static string XrayCfgDpapi = Path.Combine(XrayDir, "config.dpapi");
        public static string XrayExe = Path.Combine(XrayDir, "xray.exe");
        public static string SettingsFile = Path.Combine(AppRoot, "settings.json");
        public static string BrowserProfile = Path.Combine(AppRoot, "BrowserProfile");
        public static string LogFile = Path.Combine(Path.GetTempPath(), "antigravity-proxy.log");
        public static string LastXrayError = "";
        public static string LastSettingsNotice = "";
        public static volatile bool TunEnabled = false;
        private static string _runtimeXrayConfigProtected = null;

        public static bool IsRunAsAdmin()
        {
            try
            {
                using (var id = WindowsIdentity.GetCurrent())
                {
                    var principal = new WindowsPrincipal(id);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }

        private const string AutostartRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AutostartValueName = "AntigravityProxy";

        public static bool GetAutostartEnabled()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(AutostartRegKey))
                {
                    return k != null && !string.IsNullOrEmpty(k.GetValue(AutostartValueName) as string);
                }
            }
            catch { return false; }
        }

        public static void SetAutostartEnabled(bool enable)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(AutostartRegKey, true))
                {
                    if (k == null) return;
                    if (enable)
                    {
                        string exe = Application.ExecutablePath;
                        k.SetValue(AutostartValueName, "\"" + exe + "\" --minimized", RegistryValueKind.String);
                    }
                    else
                    {
                        k.DeleteValue(AutostartValueName, false);
                    }
                }
            }
            catch (Exception ex) { Log("SetAutostartEnabled: " + ex.Message); }
        }

        public static int CountProxyConnections()
        {
            try
            {
                int count = 0;
                var conns = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections();
                foreach (var c in conns)
                {
                    if (c.State == TcpState.Established &&
                        (c.RemoteEndPoint.Port == 10809 || c.RemoteEndPoint.Port == 10808) &&
                        IPAddress.IsLoopback(c.RemoteEndPoint.Address))
                    {
                        count++;
                    }
                }
                return count;
            }
            catch { return 0; }
        }

        public static bool TestTunActive()
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus == OperationalStatus.Up &&
                        string.Equals(ni.Name, "AntigravityTUN", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static void StopProxyServices()
        {
            try
            {
                TunEnabled = false;
                // 1. Останавливаем PAC-сервер и убираем AutoConfigURL из реестра
                PacServer.StopAndCleanup();

                // 2. Выключаем наш системный прокси (если он указывает на 127.0.0.1:10809)
                if (TestSystemProxy())
                {
                    SetSystemProxy(false, false);
                }

                // 3. Очищаем глобальные переменные окружения прокси и ~/.codex/.env
                ClearGlobalProxyEnvVars(true);
                ClearCodexProxyEnv();

                // 4. Завершаем все процессы xray (это также снимает AntigravityTUN и маршруты)
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    var xrays = Process.GetProcessesByName("xray");
                    if (xrays.Length == 0) break;
                    foreach (var p in xrays)
                    {
                        try
                        {
                            if (!p.HasExited)
                            {
                                p.Kill();
                                p.WaitForExit(1500);
                            }
                        }
                        catch { }
                    }
                    if (attempt == 0 && Process.GetProcessesByName("xray").Length > 0)
                        System.Threading.Thread.Sleep(250);
                }

                Log("StopProxyServices: stopped xray, PAC, sysproxy, env, codex .env");
            }
            catch (Exception ex)
            {
                Log("StopProxyServices: " + ex.Message);
            }
        }

        private static volatile bool _shutdownDone = false;

        public static void ShutdownAll()
        {
            ShutdownAll(false);
        }

        public static void ShutdownAll(bool keepStrictKillSwitch)
        {
            if (_shutdownDone) return;
            _shutdownDone = true;
            try
            {
                bool wasTunActive = TunEnabled || TestTunActive();
                StopProxyServices();

                // 5. Kill Switch: в строгом режиме оставляем блокировку, иначе чисто снимаем
                var s = LoadSettings();
                if (keepStrictKillSwitch && s != null && s.killSwitch != null && s.killSwitch.enabled && s.killSwitch.strictKeepOnExit)
                {
                    KillSwitchManager.EnterStrictExitLock(s, wasTunActive);
                }
                else
                {
                    if (AppCore.IsRunAsAdmin()) KillSwitchManager.Disarm();
                }

                Log("ShutdownAll: cleanup complete (keepStrictKs=" + keepStrictKillSwitch + ")");
            }
            catch (Exception ex)
            {
                Log("ShutdownAll: " + ex.Message);
            }
        }

        public static void DisableTunOnExit(ProxyItem activeProxy)
        {
            ShutdownAll();
        }

        public static string FindXrayExe()
        {
            string[] candidates = {
                XrayExe,
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "xray.exe"),
                Path.Combine(AppRoot, "xray.exe")
            };
            foreach (var c in candidates)
            {
                if (!string.IsNullOrEmpty(c) && File.Exists(c)) return c;
            }
            try
            {
                string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach (var dir in pathEnv.Split(';'))
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    string p = Path.Combine(dir.Trim(), "xray.exe");
                    if (File.Exists(p)) return p;
                }
            }
            catch { }
            return "";
        }

        public static bool DownloadXray(ProxyItem fallbackProxy, Action<string> onProgress)
        {
            const string url = "https://github.com/XTLS/Xray-core/releases/latest/download/Xray-windows-64.zip";
            string zipPath = Path.Combine(Path.GetTempPath(), "xray-windows-64-" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                if (!Directory.Exists(XrayDir)) Directory.CreateDirectory(XrayDir);
                if (onProgress != null) onProgress("Скачиваю Xray-core с GitHub…");

                bool downloaded = false;
                string lastErr = "";

                // 1. Попытка напрямую
                try
                {
                    DownloadFile(url, zipPath, null);
                    downloaded = true;
                }
                catch (Exception ex1)
                {
                    lastErr = ex1.Message;
                    Log("DownloadXray direct failed: " + ex1.Message);
                }

                // 2. Попытка через настроенный HTTP-прокси, если GitHub недоступен напрямую
                if (!downloaded && fallbackProxy != null && !string.IsNullOrEmpty(fallbackProxy.host) && fallbackProxy.NormalizedProtocol() == "http")
                {
                    try
                    {
                        if (onProgress != null) onProgress("Прямая загрузка не удалась, пробую через прокси…");
                        int pt = 8000;
                        int.TryParse(fallbackProxy.port, out pt);
                        var wp = new WebProxy(fallbackProxy.host, pt);
                        if (!string.IsNullOrEmpty(fallbackProxy.user))
                            wp.Credentials = new NetworkCredential(fallbackProxy.user, fallbackProxy.pass ?? "");
                        DownloadFile(url, zipPath, wp);
                        downloaded = true;
                    }
                    catch (Exception ex2)
                    {
                        lastErr = ex2.Message;
                        Log("DownloadXray proxy failed: " + ex2.Message);
                    }
                }

                if (!downloaded)
                {
                    LastXrayError = "Не удалось скачать Xray-core: " + lastErr;
                    return false;
                }

                if (onProgress != null) onProgress("Распаковываю xray.exe…");
                bool extracted = false;
                using (var archive = ZipFile.OpenRead(zipPath))
                {
                    foreach (var entry in archive.Entries)
                    {
                        if (entry.Name.Equals("xray.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            string dst = XrayExe;
                            entry.ExtractToFile(dst, true);
                            extracted = true;
                            break;
                        }
                    }
                }

                if (!extracted || !File.Exists(XrayExe))
                {
                    LastXrayError = "В архиве не найден xray.exe";
                    return false;
                }

                LastXrayError = "";
                return true;
            }
            catch (Exception ex)
            {
                LastXrayError = "Ошибка установки Xray-core: " + ex.Message;
                Log("DownloadXray: " + ex.ToString());
                return false;
            }
            finally
            {
                try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
            }
        }

        private static void DownloadFile(string url, string destinationPath, IWebProxy proxy)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "AntigravityProxy/1.3";
            req.AllowAutoRedirect = true;
            req.Timeout = 30000;
            req.ReadWriteTimeout = 30000;
            if (proxy != null) req.Proxy = proxy;

            using (var resp = req.GetResponse())
            using (var src = resp.GetResponseStream())
            using (var dst = File.Create(destinationPath))
            {
                src.CopyTo(dst);
            }
        }

        private static string FetchText(string url, IWebProxy proxy, int timeoutMs)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "AntigravityProxy/" + AppVersion;
            req.Accept = "application/vnd.github+json, application/json";
            req.AllowAutoRedirect = true;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            if (proxy != null) req.Proxy = proxy;

            using (var resp = req.GetResponse())
            using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        internal static string FetchTextWithFallback(string url, int timeoutMs = 8000)
        {
            try
            {
                return FetchText(url, null, timeoutMs);
            }
            catch (Exception ex1)
            {
                Log("FetchText direct (" + url + "): " + ex1.Message);
                if (TestPort(10809, 250))
                {
                    return FetchText(url, new WebProxy("127.0.0.1", 10809), timeoutMs);
                }
                throw;
            }
        }

        public static UpdateInfo CheckForUpdates()
        {
            return ReleaseUpdater.CheckForUpdates(AppVersion);
        }

        public static bool DownloadAndApplyUpdate(UpdateInfo info, out string error)
        {
            return ReleaseUpdater.DownloadAndApplyUpdate(info, out error);
        }

        public static void Log(string msg)
        {
            try
            {
                File.AppendAllText(LogFile, string.Format("{0:HH:mm:ss} {1}\r\n", DateTime.Now, msg), Encoding.UTF8);
            }
            catch { }
        }

        public static AppSettings LoadSettings()
        {
            string notice;
            bool migrated;
            var s = SettingsStorage.LoadSettingsFromPath(SettingsFile, out notice, out migrated);
            LastSettingsNotice = notice ?? "";
            if (!string.IsNullOrEmpty(notice)) Log("LoadSettings notice: " + notice);

            if (s.proxies == null || s.proxies.Count == 0)
            {
                var cur = GetCurrentXrayServer();
                if (cur != null && !string.IsNullOrEmpty(cur.host))
                {
                    s.proxies = new List<ProxyItem> { cur };
                }
                else
                {
                    s.proxies = new List<ProxyItem>
                    {
                        new ProxyItem { name = "Мой прокси", protocol = "http", host = "", port = "8000", user = "", pass = "" }
                    };
                }
            }

            foreach (var px in s.proxies)
            {
                if (px != null) px.protocol = px.NormalizedProtocol();
            }

            if (s.customApps == null) s.customApps = new List<CustomAppItem>();
            if (s.homeButtons == null || s.homeButtons.Count == 0)
            {
                s.homeButtons = GetDefaultHomeButtons();
            }
            else
            {
                if (!s.homeButtons.Exists(b => b != null && string.Equals(b.id, "chatgpt", StringComparison.OrdinalIgnoreCase)))
                {
                    var cg = new HomeButtonItem { id = "chatgpt", label = "ChatGPT (Web)", visible = true, primary = false };
                    int aiIdx = s.homeButtons.FindIndex(b => b != null && string.Equals(b.id, "aistudio", StringComparison.OrdinalIgnoreCase));
                    if (aiIdx >= 0) s.homeButtons.Insert(aiIdx + 1, cg);
                    else s.homeButtons.Add(cg);
                }
                if (!s.homeButtons.Exists(b => b != null && string.Equals(b.id, "codex", StringComparison.OrdinalIgnoreCase)))
                {
                    var cx = new HomeButtonItem { id = "codex", label = "Codex (Desktop)", visible = true, primary = false };
                    int cgIdx = s.homeButtons.FindIndex(b => b != null && string.Equals(b.id, "chatgpt", StringComparison.OrdinalIgnoreCase));
                    if (cgIdx >= 0) s.homeButtons.Insert(cgIdx + 1, cx);
                    else s.homeButtons.Add(cx);
                }
                if (!s.homeButtons.Exists(b => b != null && string.Equals(b.id, "skydive", StringComparison.OrdinalIgnoreCase)))
                {
                    var sd = new HomeButtonItem { id = "skydive", label = "Skydive (ChatGPT)", visible = true, primary = false };
                    int cxIdx = s.homeButtons.FindIndex(b => b != null && string.Equals(b.id, "codex", StringComparison.OrdinalIgnoreCase));
                    if (cxIdx >= 0) s.homeButtons.Insert(cxIdx + 1, sd);
                    else s.homeButtons.Add(sd);
                }
            }
            if (!s.showPatchCard.HasValue) s.showPatchCard = true;
            if (!s.authBrowserProxy.HasValue) s.authBrowserProxy = true;
            if (!s.proxyEnabled.HasValue) s.proxyEnabled = true;
            if (s.killSwitch == null) s.killSwitch = new KillSwitchSettings();
            s.killSwitch.mode = s.killSwitch.NormalizedMode();
            if (s.killSwitch.checkIntervalSec < 5) s.killSwitch.checkIntervalSec = 5;
            if (s.killSwitch.checkIntervalSec > 60) s.killSwitch.checkIntervalSec = 60;
            if (s.killSwitch.extraApps == null) s.killSwitch.extraApps = new List<string>();

            if (s.activeProxyIndex < 0 || s.activeProxyIndex >= s.proxies.Count)
            {
                s.activeProxyIndex = 0;
            }

            if (string.IsNullOrEmpty(s.theme)) s.theme = "dark";
            return s;
        }

        public static void SaveSettings(AppSettings s)
        {
            try
            {
                SettingsStorage.SaveSettingsToPath(SettingsFile, s);
            }
            catch (Exception ex) { Log("SaveSettings: " + ex.Message); }
        }

        private static string LoadRuntimeXrayConfigJson()
        {
            if (!string.IsNullOrEmpty(_runtimeXrayConfigProtected))
            {
                try
                {
                    bool dummy;
                    string j = SecretStore.UnprotectString(_runtimeXrayConfigProtected, out dummy);
                    if (!string.IsNullOrEmpty(j)) return j;
                }
                catch { }
            }

            if (File.Exists(XrayCfgDpapi))
            {
                try
                {
                    byte[] enc = File.ReadAllBytes(XrayCfgDpapi);
                    byte[] raw = SecretStore.UnprotectBytes(enc);
                    string j = Encoding.UTF8.GetString(raw);
                    if (!string.IsNullOrEmpty(j))
                    {
                        _runtimeXrayConfigProtected = SecretStore.ProtectString(j);
                        return j;
                    }
                }
                catch (Exception ex) { Log("LoadRuntimeXrayConfigJson(dpapi): " + ex.Message); }
            }

            if (File.Exists(XrayCfg))
            {
                try
                {
                    string j = File.ReadAllText(XrayCfg, Encoding.UTF8);
                    if (!string.IsNullOrEmpty(j))
                    {
                        // Migrate legacy plaintext config.json to DPAPI and securely wipe it
                        byte[] enc = SecretStore.ProtectBytes(Encoding.UTF8.GetBytes(j));
                        SettingsStorage.WriteBytesAtomic(XrayCfgDpapi, enc, true, true);
                        _runtimeXrayConfigProtected = SecretStore.ProtectString(j);
                        SecretStore.SecureDeleteFile(XrayCfg);
                        Log("Migrated legacy Xray config.json to DPAPI-protected config.dpapi");
                        return j;
                    }
                }
                catch (Exception ex) { Log("LoadRuntimeXrayConfigJson(legacy): " + ex.Message); }
            }
            return null;
        }

        public static ProxyItem GetCurrentXrayServer()
        {
            try
            {
                string json = LoadRuntimeXrayConfigJson();
                if (string.IsNullOrEmpty(json)) return null;
                var ser = new JavaScriptSerializer();
                var dict = ser.Deserialize<Dictionary<string, object>>(json);
                if (dict == null || !dict.ContainsKey("outbounds")) return null;
                var outbounds = dict["outbounds"] as IEnumerable;
                if (outbounds == null) return null;
                foreach (object obObj in outbounds)
                {
                    var ob = obObj as Dictionary<string, object>;
                    if (ob == null || !ob.ContainsKey("protocol") || !ob.ContainsKey("settings")) continue;
                    string proto = (ob["protocol"] ?? "").ToString().ToLowerInvariant();
                    if (proto != "http" && proto != "socks") continue;

                    var settings = ob["settings"] as Dictionary<string, object>;
                    if (settings != null && settings.ContainsKey("servers"))
                    {
                        var servers = settings["servers"] as IEnumerable;
                        if (servers != null)
                        {
                            Dictionary<string, object> srv = null;
                            foreach (object sObj in servers) { srv = sObj as Dictionary<string, object>; break; }
                            if (srv != null)
                            {
                                string u = "", p = "";
                                if (srv.ContainsKey("users"))
                                {
                                    var users = srv["users"] as IEnumerable;
                                    if (users != null)
                                    {
                                        foreach (object uObj in users)
                                        {
                                            var usr = uObj as Dictionary<string, object>;
                                            if (usr != null)
                                            {
                                                if (usr.ContainsKey("user") && usr["user"] != null) u = usr["user"].ToString();
                                                if (usr.ContainsKey("pass") && usr["pass"] != null) p = usr["pass"].ToString();
                                            }
                                            break;
                                        }
                                    }
                                }
                                return new ProxyItem
                                {
                                    name = "Основной",
                                    protocol = proto,
                                    host = (srv.ContainsKey("address") && srv["address"] != null) ? srv["address"].ToString() : "",
                                    port = (srv.ContainsKey("port") && srv["port"] != null) ? srv["port"].ToString() : "8000",
                                    user = u,
                                    pass = p
                                };
                            }
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        public static string BuildXrayConfigJson(string host, string port, string user, string pass, string protocol = "http")
        {
            return BuildXrayConfigJson(host, port, user, pass, protocol, TunEnabled);
        }

        public static string BuildXrayConfigJson(string host, string port, string user, string pass, string protocol, bool tunEnabled)
        {
            int pt = 8000;
            int.TryParse(port, out pt);
            string proto = (!string.IsNullOrEmpty(protocol) && protocol.Trim().ToLowerInvariant().StartsWith("socks")) ? "socks" : "http";

            var server = new Dictionary<string, object>
            {
                { "address", host },
                { "port", pt }
            };

            if (!string.IsNullOrEmpty(user))
            {
                server["users"] = new object[]
                {
                    new Dictionary<string, object> { { "user", user }, { "pass", pass ?? "" } }
                };
            }

            var outbounds = new List<object>
            {
                new Dictionary<string, object>
                {
                    { "tag", "proxy" },
                    { "protocol", proto },
                    { "settings", new Dictionary<string, object> { { "servers", new object[] { server } } } }
                },
                new Dictionary<string, object>
                {
                    { "tag", "direct" },
                    { "protocol", "freedom" }
                }
            };

            var inbounds = new List<object>();

            if (tunEnabled)
            {
                inbounds.Add(new Dictionary<string, object>
                {
                    { "tag", "tun-in" },
                    { "protocol", "tun" },
                    { "settings", new Dictionary<string, object>
                        {
                            { "name", "AntigravityTUN" },
                            { "desc", "Antigravity Proxy Tunnel" },
                            { "mtu", 1500 },
                            { "gateway", new object[] { "172.19.0.1/30" } },
                            { "dns", new object[] { "1.1.1.1", "8.8.8.8" } },
                            { "autoSystemRoutingTable", new object[] { "0.0.0.0/0" } },
                            { "autoOutboundsInterface", "auto" }
                        }
                    },
                    { "sniffing", new Dictionary<string, object>
                        {
                            { "enabled", true },
                            { "destOverride", new object[] { "http", "tls", "quic" } }
                        }
                    }
                });
                outbounds.Add(new Dictionary<string, object> { { "tag", "block" }, { "protocol", "blackhole" } });
                outbounds.Add(new Dictionary<string, object> { { "tag", "dns-out" }, { "protocol", "dns" } });
            }

            inbounds.Add(new Dictionary<string, object>
            {
                { "tag", "socks" },
                { "listen", "127.0.0.1" },
                { "port", 10808 },
                { "protocol", "socks" },
                { "settings", new Dictionary<string, object> { { "udp", true } } }
            });
            inbounds.Add(new Dictionary<string, object>
            {
                { "tag", "http" },
                { "listen", "127.0.0.1" },
                { "port", 10809 },
                { "protocol", "http" }
            });

            var root = new Dictionary<string, object>
            {
                { "log", new Dictionary<string, object> { { "loglevel", "warning" } } },
                { "inbounds", inbounds },
                { "outbounds", outbounds }
            };

            if (tunEnabled)
            {
                root["dns"] = new Dictionary<string, object>
                {
                    { "servers", new object[] { "tcp://1.1.1.1", "tcp://8.8.8.8" } }
                };

                var directIps = new List<string>
                {
                    "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16",
                    "127.0.0.0/8", "169.254.0.0/16", "224.0.0.0/4", "255.255.255.255/32"
                };
                try
                {
                    IPAddress parsed;
                    if (IPAddress.TryParse(host, out parsed) && parsed.AddressFamily == AddressFamily.InterNetwork)
                    {
                        directIps.Add(parsed.ToString());
                    }
                    else if (!string.IsNullOrEmpty(host))
                    {
                        foreach (var a in Dns.GetHostAddresses(host))
                        {
                            if (a.AddressFamily == AddressFamily.InterNetwork)
                                directIps.Add(a.ToString());
                        }
                    }
                }
                catch { }

                var rules = new List<object>
                {
                    new Dictionary<string, object>
                    {
                        { "type", "field" },
                        { "inboundTag", new object[] { "tun-in" } },
                        { "port", "53" },
                        { "outboundTag", "dns-out" }
                    },
                    new Dictionary<string, object>
                    {
                        { "type", "field" },
                        { "ip", directIps.ToArray() },
                        { "outboundTag", "direct" }
                    }
                };
                if (proto == "http")
                {
                    rules.Add(new Dictionary<string, object>
                    {
                        { "type", "field" },
                        { "inboundTag", new object[] { "tun-in" } },
                        { "network", "udp" },
                        { "outboundTag", "block" }
                    });
                }
                rules.Add(new Dictionary<string, object>
                {
                    { "type", "field" },
                    { "inboundTag", new object[] { "tun-in", "socks", "http" } },
                    { "outboundTag", "proxy" }
                });

                root["routing"] = new Dictionary<string, object>
                {
                    { "domainStrategy", "AsIs" },
                    { "rules", rules }
                };
            }

            var ser = new JavaScriptSerializer();
            return ser.Serialize(root);
        }

        public static void WriteXrayConfig(string host, string port, string user, string pass, string protocol = "http")
        {
            string proto = (!string.IsNullOrEmpty(protocol) && protocol.Trim().ToLowerInvariant().StartsWith("socks")) ? "socks" : "http";
            string json = BuildXrayConfigJson(host, port, user, pass, proto, TunEnabled);
            try
            {
                if (!Directory.Exists(XrayDir)) Directory.CreateDirectory(XrayDir);
                byte[] enc = SecretStore.ProtectBytes(Encoding.UTF8.GetBytes(json));
                SettingsStorage.WriteBytesAtomic(XrayCfgDpapi, enc, true, true);
                _runtimeXrayConfigProtected = SecretStore.ProtectString(json);
                SecretStore.SecureDeleteFile(XrayCfg);
                SyncSkydiveHookConfig(proto);
            }
            catch (Exception ex)
            {
                Log("WriteXrayConfig error: " + ex.Message);
                throw;
            }
        }

        public static bool TestPort(int port = 10809, int timeoutMs = 400)
        {
            try
            {
                using (var client = new TcpClient())
                {
                    var ar = client.BeginConnect("127.0.0.1", port, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(timeoutMs);
                    bool conn = ok && client.Connected;
                    return conn;
                }
            }
            catch { return false; }
        }

        public static bool RestartXray()
        {
            LastXrayError = "";
            try
            {
                string exe = FindXrayExe();
                if (string.IsNullOrEmpty(exe))
                {
                    LastXrayError = "Не найден xray.exe (нажмите «Скачать Xray»)";
                    Log("RestartXray: xray.exe not found");
                    return false;
                }

                foreach (var p in Process.GetProcessesByName("xray"))
                {
                    try { p.Kill(); p.WaitForExit(1500); } catch { }
                }
                System.Threading.Thread.Sleep(350);

                string runtimeJson = LoadRuntimeXrayConfigJson();
                if (string.IsNullOrEmpty(runtimeJson))
                {
                    LastXrayError = "Не создан конфиг Xray (укажите прокси в Настройках)";
                    return false;
                }

                if (TunEnabled)
                {
                    string wintunPath = Path.Combine(Path.GetDirectoryName(exe), "wintun.dll");
                    if (!File.Exists(wintunPath))
                    {
                        LastXrayError = "Не найден wintun.dll рядом с xray.exe";
                        return false;
                    }
                }

                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = "run -c stdin:",
                    WorkingDirectory = Path.GetDirectoryName(exe),
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardError = true
                };
                var errBuf = new StringBuilder();
                var errLock = new object();
                var proc = new Process { StartInfo = psi };
                proc.ErrorDataReceived += (s, ev) =>
                {
                    if (ev.Data == null) return;
                    lock (errLock)
                    {
                        if (errBuf.Length < 2048)
                        {
                            if (errBuf.Length > 0) errBuf.Append(' ');
                            errBuf.Append(ev.Data);
                        }
                    }
                };
                proc.Start();
                proc.BeginErrorReadLine();
                byte[] cfgBytes = new UTF8Encoding(false).GetBytes(runtimeJson);
                proc.StandardInput.BaseStream.Write(cfgBytes, 0, cfgBytes.Length);
                proc.StandardInput.BaseStream.Flush();
                proc.StandardInput.BaseStream.Close();

                for (int i = 0; i < 20; i++)
                {
                    System.Threading.Thread.Sleep(250);
                    if (TestPort(10809))
                    {
                        if (TunEnabled)
                        {
                            for (int t = 0; t < 10; t++)
                            {
                                if (TestTunActive()) return true;
                                if (proc.HasExited) break;
                                System.Threading.Thread.Sleep(250);
                            }
                            if (proc.HasExited)
                            {
                                try { proc.WaitForExit(300); } catch { }
                                string errText = "";
                                lock (errLock) { errText = errBuf.ToString().Trim(); }
                                if (errText.Length > 180) errText = errText.Substring(0, 180);
                                LastXrayError = string.IsNullOrEmpty(errText) ? "Не удалось поднять TUN (нужны права администратора)" : errText;
                                return false;
                            }
                        }
                        return true;
                    }
                    if (proc.HasExited)
                    {
                        try { proc.WaitForExit(300); } catch { }
                        string errText = "";
                        lock (errLock) { errText = errBuf.ToString().Trim(); }
                        if (errText.Length > 180) errText = errText.Substring(0, 180);
                        LastXrayError = string.IsNullOrEmpty(errText)
                            ? ("Xray завершился с кодом " + proc.ExitCode)
                            : errText;
                        Log("RestartXray exited early: " + LastXrayError);
                        return false;
                    }
                }
                LastXrayError = "Xray запущен, но порт 10809 не открылся";
            }
            catch (Exception ex)
            {
                LastXrayError = ex.Message;
                Log("RestartXray: " + ex.Message);
            }
            return false;
        }

    }
}
