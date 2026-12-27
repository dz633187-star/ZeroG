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
        public static List<HomeButtonItem> GetDefaultHomeButtons()
        {
            return new List<HomeButtonItem>
            {
                new HomeButtonItem { id = "antigravity", label = "Запустить Antigravity", visible = true, primary = true },
                new HomeButtonItem { id = "aistudio", label = "AI Studio (Web)", visible = true, primary = false },
                new HomeButtonItem { id = "chatgpt", label = "ChatGPT (Web)", visible = true, primary = false },
                new HomeButtonItem { id = "codex", label = "Codex (Desktop)", visible = true, primary = false },
                new HomeButtonItem { id = "skydive", label = "Skydive (ChatGPT)", visible = true, primary = false },
                new HomeButtonItem { id = "telegram", label = "Telegram (SOCKS5)", visible = true, primary = false },
                new HomeButtonItem { id = "opencode_gui", label = "OpenCode GUI", visible = true, primary = false },
                new HomeButtonItem { id = "opencode_cli", label = "OpenCode CLI", visible = true, primary = false }
            };
        }

        public static string DetectPatchOption(string appPath)
        {
            if (string.IsNullOrEmpty(appPath)) return "2";
            string dir = Path.GetDirectoryName(appPath) ?? "";
            string lower = appPath.ToLowerInvariant();

            // Если есть resources\bin\language_server.exe — это Antigravity 2.0 (опция 2)
            string lsBin = Path.Combine(dir, @"resources\bin\language_server.exe");
            if (File.Exists(lsBin)) return "2";

            // Если путь Antigravity IDE или есть resources\app\out\main.js — это Antigravity IDE (опция 1)
            string mainJs = Path.Combine(dir, @"resources\app\out\main.js");
            if (File.Exists(mainJs) || lower.Contains("antigravity ide")) return "1";

            // По умолчанию для Antigravity 2.0 — опция 2
            return "2";
        }

        public static string FindBypassScript()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates = {
                Path.Combine(baseDir, "bypass", "ag-region-bypass.ps1"),
                Path.Combine(baseDir, "ag-region-bypass.ps1"),
                Path.GetFullPath(Path.Combine(baseDir, "..", "bypass", "ag-region-bypass.ps1")),
                Path.Combine(AppRoot, "bypass", "ag-region-bypass.ps1")
            };
            foreach (var c in candidates)
            {
                if (File.Exists(c)) return c;
            }

            // Извлекаем встроенный скрипт (для портативного AntigravityProxy.exe)
            try
            {
                var asm = System.Reflection.Assembly.GetExecutingAssembly();
                using (var stream = asm.GetManifestResourceStream("ag-region-bypass.ps1"))
                {
                    if (stream != null)
                    {
                        string dir = Path.Combine(AppRoot, "bypass");
                        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                        string dst = Path.Combine(dir, "ag-region-bypass.ps1");
                        using (var fs = File.Create(dst))
                        {
                            stream.CopyTo(fs);
                        }
                        using (var cmdStream = asm.GetManifestResourceStream("ag-region-bypass.cmd"))
                        {
                            if (cmdStream != null)
                            {
                                using (var cfs = File.Create(Path.Combine(dir, "ag-region-bypass.cmd")))
                                {
                                    cmdStream.CopyTo(cfs);
                                }
                            }
                        }
                        return dst;
                    }
                }
            }
            catch (Exception ex)
            {
                Log("FindBypassScript extract error: " + ex.Message);
            }
            return "";
        }

        public static bool RunCustomBypass(string bypassScript, string action, string targetPath, out int exitCode, out string jsonOut, out string errOut)
        {
            exitCode = 1;
            jsonOut = "";
            errOut = "";
            if (string.IsNullOrEmpty(bypassScript) || !File.Exists(bypassScript))
            {
                errOut = "Скрипт bypass/ag-region-bypass.ps1 не найден";
                return false;
            }

            string targetDir = (!string.IsNullOrEmpty(targetPath) && File.Exists(targetPath))
                ? Path.GetDirectoryName(targetPath)
                : targetPath;

            var argsSb = new StringBuilder();
            argsSb.Append("-NoProfile -ExecutionPolicy Bypass -File \"").Append(bypassScript).Append("\"");
            argsSb.Append(" --").Append(action);
            if (!string.IsNullOrEmpty(targetDir))
                argsSb.Append(" --path \"").Append(targetDir).Append("\"");
            argsSb.Append(" --json");

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = argsSb.ToString(),
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                using (var p = Process.Start(psi))
                {
                    if (p == null)
                    {
                        errOut = "Не удалось запустить powershell.exe";
                        return false;
                    }
                    var outTask = p.StandardOutput.ReadToEndAsync();
                    var errTask = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(120000))
                    {
                        try { p.Kill(); } catch { }
                        errOut = "Таймаут выполнения ag-region-bypass.ps1";
                        return false;
                    }
                    jsonOut = outTask.Wait(2000) ? (outTask.Result ?? "").Trim() : "";
                    errOut = errTask.Wait(1000) ? (errTask.Result ?? "").Trim() : "";
                    exitCode = p.ExitCode;
                    return exitCode == 0;
                }
            }
            catch (Exception ex)
            {
                errOut = ex.Message;
                Log("RunCustomBypass: " + ex.Message);
                return false;
            }
        }

        public static bool RunAutoPatch(string patcherPath, string appPath, string optionDigit, out string outputLog)
        {
            outputLog = "";
            string dir = !string.IsNullOrEmpty(appPath) ? Path.GetDirectoryName(appPath) : "";
            string id = Guid.NewGuid().ToString("N").Substring(0, 8);
            string scriptPath = Path.Combine(Path.GetTempPath(), "ag_autopatch_" + id + ".ps1");
            string logPath = Path.Combine(Path.GetTempPath(), "ag_autopatch_" + id + ".log");

            try
            {
                string escPatcher = patcherPath.Replace("'", "''");
                string escDir = (dir ?? "").Replace("'", "''");
                string escLog = logPath.Replace("'", "''");
                string escOpt = (optionDigit ?? "2").Replace("'", "''");

                var ps = new StringBuilder();
                ps.AppendLine("$ErrorActionPreference = 'Continue'");
                ps.AppendLine("$env:SKIP_ELEVATION = '1'");
                ps.AppendLine("$env:PYTHONIOENCODING = 'utf-8'");
                ps.AppendLine("$psi = New-Object System.Diagnostics.ProcessStartInfo");
                ps.AppendLine("$psi.FileName = '" + escPatcher + "'");
                if (!string.IsNullOrEmpty(dir))
                    ps.AppendLine("$psi.Arguments = '\"' + '" + escDir + "' + '\"'");
                ps.AppendLine("$psi.UseShellExecute = $false");
                ps.AppendLine("$psi.RedirectStandardInput = $true");
                ps.AppendLine("$psi.RedirectStandardOutput = $true");
                ps.AppendLine("$psi.RedirectStandardError = $true");
                ps.AppendLine("$psi.CreateNoWindow = $true");
                ps.AppendLine("$psi.StandardOutputEncoding = [System.Text.Encoding]::UTF8");
                ps.AppendLine("$psi.StandardErrorEncoding = [System.Text.Encoding]::UTF8");
                ps.AppendLine("$p = [System.Diagnostics.Process]::Start($psi)");
                ps.AppendLine("$outTask = $p.StandardOutput.ReadToEndAsync()");
                ps.AppendLine("$errTask = $p.StandardError.ReadToEndAsync()");
                ps.AppendLine("Start-Sleep -Milliseconds 900");
                ps.AppendLine("try {");
                ps.AppendLine("    $p.StandardInput.WriteLine('" + escOpt + "')");
                ps.AppendLine("    $p.StandardInput.Flush()");
                ps.AppendLine("    Start-Sleep -Milliseconds 2500");
                ps.AppendLine("    $p.StandardInput.WriteLine('')");
                ps.AppendLine("    $p.StandardInput.WriteLine('0')");
                ps.AppendLine("    $p.StandardInput.Flush()");
                ps.AppendLine("    $p.StandardInput.Close()");
                ps.AppendLine("} catch {}");
                ps.AppendLine("if (-not $p.WaitForExit(18000)) { try { $p.Kill() } catch {} }");
                ps.AppendLine("$text = ''");
                ps.AppendLine("try { if ($outTask.Wait(2000)) { $text += $outTask.Result } } catch {}");
                ps.AppendLine("try { if ($errTask.Wait(1000) -and $errTask.Result) { $text += \"`r`n[STDERR]`r`n\" + $errTask.Result } } catch {}");
                ps.AppendLine("[System.IO.File]::WriteAllText('" + escLog + "', $text, (New-Object System.Text.UTF8Encoding($false)))");

                // PowerShell 5.1 требует UTF-8 с BOM
                File.WriteAllText(scriptPath, ps.ToString(), new UTF8Encoding(true));

                var runPsi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + scriptPath + "\"",
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                var proc = Process.Start(runPsi);
                if (proc != null) proc.WaitForExit(30000);

                if (File.Exists(logPath))
                {
                    outputLog = File.ReadAllText(logPath, Encoding.UTF8);
                }
                return true;
            }
            catch (Exception ex)
            {
                outputLog = ex.Message;
                Log("RunAutoPatch: " + ex.Message);
                return false;
            }
            finally
            {
                try { if (File.Exists(scriptPath)) File.Delete(scriptPath); } catch { }
                try { if (File.Exists(logPath)) File.Delete(logPath); } catch { }
            }
        }

        public static bool StopAgUnlocker()
        {
            try
            {
                string psCmd = "Disable-ScheduledTask -TaskName 'AG Unlocker Watchdog','AG Unlocker DNS' -ErrorAction SilentlyContinue | Out-Null; " +
                               "Stop-ScheduledTask -TaskName 'AG Unlocker Watchdog','AG Unlocker DNS' -ErrorAction SilentlyContinue; " +
                               "Stop-Process -Name ag_dns -Force -ErrorAction SilentlyContinue";
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command \"" + psCmd + "\"",
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                var p = Process.Start(psi);
                if (p != null) p.WaitForExit(8000);
                return true;
            }
            catch (Exception ex)
            {
                Log("StopAgUnlocker: " + ex.Message);
                return false;
            }
        }

        public static ServiceSnapshot CollectServices()
        {
            var snap = new ServiceSnapshot();
            snap.XrayInstalled = !string.IsNullOrEmpty(FindXrayExe());

            var tHttp = Task.Run(() => TestPort(10809, 250));
            var tSocks = Task.Run(() => TestPort(10808, 250));
            Task.WhenAll(tHttp, tSocks).GetAwaiter().GetResult();
            snap.XrayHttpUp = tHttp.Result;
            snap.XraySocksUp = tSocks.Result;

            snap.PacRunning = PacServer.IsRunning;
            snap.PacPort = PacServer.Port;
            snap.AutoConfigUrl = PacServer.GetRegistryAutoConfig();
            snap.TunActive = TestTunActive();
            snap.GlobalProxyEnvVars = GetGlobalProxyEnvVars();

            Process[] allProcs = null;
            try
            {
                allProcs = Process.GetProcesses();
                foreach (var p in allProcs)
                {
                    try
                    {
                        string pn = p.ProcessName;
                        if (string.IsNullOrEmpty(pn)) continue;
                        if (string.Equals(pn, "xray", StringComparison.OrdinalIgnoreCase))
                        {
                            if (snap.XrayPid == 0) snap.XrayPid = p.Id;
                        }
                        else if (string.Equals(pn, "Antigravity", StringComparison.OrdinalIgnoreCase))
                        {
                            snap.AntigravityRunning = true;
                        }
                        else if (string.Equals(pn, "language_server", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(pn, "language_server_windows_x64", StringComparison.OrdinalIgnoreCase))
                        {
                            snap.LanguageServerRunning = true;
                        }
                        else if (string.Equals(pn, "Telegram", StringComparison.OrdinalIgnoreCase))
                        {
                            snap.TelegramRunning = true;
                        }
                        else if (string.Equals(pn, "OpenCode", StringComparison.OrdinalIgnoreCase))
                        {
                            snap.OpenCodeRunning = true;
                        }
                        else if (string.Equals(pn, "ChatGPT", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(pn, "codex", StringComparison.OrdinalIgnoreCase))
                        {
                            snap.CodexRunning = true;
                        }
                        else if (string.Equals(pn, "Skydive", StringComparison.OrdinalIgnoreCase))
                        {
                            snap.SkydiveRunning = true;
                        }
                        else if (string.Equals(pn, "ag_dns", StringComparison.OrdinalIgnoreCase))
                        {
                            snap.AgUnlockerConflict = true;
                        }
                    }
                    catch { }
                }
            }
            catch { }
            finally
            {
                if (allProcs != null)
                {
                    foreach (var p in allProcs)
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
            }

            string srv;
            snap.SysProxyOn = IsAnySystemProxyEnabled(out srv);
            snap.SysProxyServer = srv;

            snap.AntigravityPath = FindAntigravityApp();
            if (!string.IsNullOrEmpty(snap.AntigravityPath))
            {
                snap.PatchApplied = TestAntigravityPatched(snap.AntigravityPath);
            }

            return snap;
        }

        public static List<string> FindAllAntigravityApps()
        {
            var found = new List<string>();
            Action<string> addUnique = p =>
            {
                if (string.IsNullOrEmpty(p) || !File.Exists(p)) return;
                foreach (var ex in found)
                    if (string.Equals(ex, p, StringComparison.OrdinalIgnoreCase)) return;
                found.Add(p);
            };

            // 1. Запущенный процесс Antigravity (приоритет)
            try
            {
                foreach (var p in Process.GetProcessesByName("Antigravity"))
                {
                    try { addUnique(p.MainModule.FileName); } catch { }
                }
            }
            catch { }

            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string prog = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string prog86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

            string[] candidates = {
                Path.Combine(local, @"Programs\antigravity\Antigravity.exe"),
                Path.Combine(local, @"Programs\Antigravity\Antigravity.exe"),
                Path.Combine(local, @"Programs\Antigravity 2.0\Antigravity.exe"),
                Path.Combine(local, @"Programs\Antigravity IDE\Antigravity IDE.exe"),
                Path.Combine(local, @"Programs\Antigravity IDE\Antigravity.exe"),
                Path.Combine(prog, @"Antigravity\Antigravity.exe"),
                Path.Combine(prog, @"Antigravity IDE\Antigravity IDE.exe"),
                Path.Combine(prog86, @"Antigravity\Antigravity.exe")
            };
            foreach (var c in candidates) addUnique(c);

            return found;
        }

        public static string FindAntigravityApp()
        {
            var all = FindAllAntigravityApps();
            if (all.Count == 0) return "";
            // Предпочитаем установку, у которой реально есть language_server*.exe
            foreach (var a in all)
            {
                if (FindLanguageServers(a).Count > 0) return a;
            }
            return all[0];
        }

        public static List<string> FindLanguageServers(string appPath)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(appPath)) return result;
            string dir = Path.GetDirectoryName(appPath);
            string resDir = Path.Combine(dir, "resources");
            if (Directory.Exists(resDir))
            {
                try
                {
                    var files = Directory.GetFiles(resDir, "language_server*.exe", SearchOption.AllDirectories);
                    foreach (var f in files)
                    {
                        if (!f.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
                            result.Add(f);
                    }
                }
                catch { }
            }
            return result;
        }

        public static string FindLanguageServer(string appPath)
        {
            var list = FindLanguageServers(appPath);
            return list.Count > 0 ? list[0] : "";
        }

        private static bool ContainsBytes(byte[] buffer, int count, byte[] pattern)
        {
            int limit = count - pattern.Length;
            byte first = pattern[0];
            for (int i = 0; i <= limit; i++)
            {
                if (buffer[i] != first) continue;
                bool match = true;
                for (int j = 1; j < pattern.Length; j++)
                {
                    if (buffer[i + j] != pattern[j]) { match = false; break; }
                }
                if (match) return true;
            }
            return false;
        }

        private class PatchCacheEntry
        {
            public long Length;
            public DateTime LastWriteUtc;
            public bool? Result;
        }

        private static readonly Dictionary<string, PatchCacheEntry> _patchCache = new Dictionary<string, PatchCacheEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly object _patchCacheLock = new object();

        public static bool? TestPatched(string lsPath)
        {
            if (string.IsNullOrEmpty(lsPath) || !File.Exists(lsPath)) return null;
            try
            {
                var fi = new FileInfo(lsPath);
                long len = fi.Length;
                DateTime mtime = fi.LastWriteTimeUtc;
                lock (_patchCacheLock)
                {
                    PatchCacheEntry cached;
                    if (_patchCache.TryGetValue(lsPath, out cached) && cached.Length == len && cached.LastWriteUtc == mtime)
                    {
                        return cached.Result;
                    }
                }

                byte[] needlePatched = Encoding.ASCII.GetBytes("inexigible");
                byte[] needleUnpatched = Encoding.ASCII.GetBytes("ineligible");
                byte[] needleProxyEnv = Encoding.ASCII.GetBytes("AG_LS_PROXY");
                int overlap = 16;
                const int chunkSize = 4 * 1024 * 1024;
                byte[] buf = new byte[chunkSize + overlap];

                bool foundIneligible = false;
                bool foundProxyEnv = false;
                bool? finalRes = null;

                using (var fs = new FileStream(lsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    int carry = 0;
                    int read;
                    while ((read = fs.Read(buf, carry, chunkSize)) > 0)
                    {
                        int total = carry + read;
                        if (ContainsBytes(buf, total, needlePatched))
                        {
                            finalRes = true;
                            break;
                        }
                        if (!foundIneligible && ContainsBytes(buf, total, needleUnpatched)) foundIneligible = true;
                        if (!foundProxyEnv && ContainsBytes(buf, total, needleProxyEnv)) foundProxyEnv = true;

                        if (total >= overlap)
                        {
                            Buffer.BlockCopy(buf, total - overlap, buf, 0, overlap);
                            carry = overlap;
                        }
                        else
                        {
                            carry = total;
                        }
                    }
                }
                // Если строка ineligible полностью убрана, а AG_LS_PROXY присутствует — бинарник пропатчен
                if (finalRes == null)
                {
                    if (!foundIneligible && foundProxyEnv) finalRes = true;
                    else if (foundIneligible) finalRes = false;
                }

                lock (_patchCacheLock)
                {
                    _patchCache[lsPath] = new PatchCacheEntry
                    {
                        Length = len,
                        LastWriteUtc = mtime,
                        Result = finalRes
                    };
                }
                return finalRes;
            }
            catch (Exception ex)
            {
                Log("TestPatched (" + lsPath + "): " + ex.Message);
                return null;
            }
        }

        public static bool? TestAntigravityPatched(string appPath)
        {
            if (string.IsNullOrEmpty(appPath)) return null;

            // 1. Встроенный патчер (bypass/) и старые бэкапы создают *.orig / *.agybak рядом с бинарником
            try
            {
                string dir = Path.GetDirectoryName(appPath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    if (Directory.GetFiles(dir, "*.agybak", SearchOption.AllDirectories).Length > 0)
                        return true;
                }
            }
            catch { }

            var servers = FindLanguageServers(appPath);
            if (servers.Count == 0) return null;

            bool anyChecked = false;
            foreach (var ls in servers)
            {
                if (File.Exists(ls + ".agybak") || File.Exists(ls + ".bak") || File.Exists(ls + ".orig"))
                    return true;

                var res = TestPatched(ls);
                if (res == true) return true;
                if (res == false) anyChecked = true;
            }
            return anyChecked ? (bool?)false : null;
        }

        public static List<KeyValuePair<string, string>> FindInstalledBrowsers()
        {
            var result = new List<KeyValuePair<string, string>>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            var candidates = new[]
            {
                new KeyValuePair<string, string>("Google Chrome", Path.Combine(pf, @"Google\Chrome\Application\chrome.exe")),
                new KeyValuePair<string, string>("Google Chrome", Path.Combine(pf86, @"Google\Chrome\Application\chrome.exe")),
                new KeyValuePair<string, string>("Google Chrome", Path.Combine(local, @"Google\Chrome\Application\chrome.exe")),
                new KeyValuePair<string, string>("Microsoft Edge", Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe")),
                new KeyValuePair<string, string>("Microsoft Edge", Path.Combine(pf, @"Microsoft\Edge\Application\msedge.exe")),
                new KeyValuePair<string, string>("Brave", Path.Combine(pf, @"BraveSoftware\Brave-Browser\Application\brave.exe")),
                new KeyValuePair<string, string>("Brave", Path.Combine(local, @"BraveSoftware\Brave-Browser\Application\brave.exe")),
                new KeyValuePair<string, string>("Яндекс Браузер", Path.Combine(local, @"Yandex\YandexBrowser\Application\browser.exe")),
                new KeyValuePair<string, string>("Яндекс Браузер", Path.Combine(pf86, @"Yandex\YandexBrowser\Application\browser.exe")),
                new KeyValuePair<string, string>("Opera", Path.Combine(local, @"Programs\Opera\launcher.exe")),
                new KeyValuePair<string, string>("Opera", Path.Combine(local, @"Programs\Opera\opera.exe")),
                new KeyValuePair<string, string>("Opera GX", Path.Combine(local, @"Programs\Opera GX\launcher.exe")),
                new KeyValuePair<string, string>("Opera GX", Path.Combine(local, @"Programs\Opera GX\opera.exe")),
                new KeyValuePair<string, string>("Vivaldi", Path.Combine(local, @"Vivaldi\Application\vivaldi.exe")),
                new KeyValuePair<string, string>("Vivaldi", Path.Combine(pf, @"Vivaldi\Application\vivaldi.exe")),
                new KeyValuePair<string, string>("Chromium", Path.Combine(local, @"Chromium\Application\chrome.exe")),
                new KeyValuePair<string, string>("Mozilla Firefox", Path.Combine(pf, @"Mozilla Firefox\firefox.exe")),
                new KeyValuePair<string, string>("Mozilla Firefox", Path.Combine(pf86, @"Mozilla Firefox\firefox.exe"))
            };

            foreach (var c in candidates)
            {
                if (!string.IsNullOrEmpty(c.Value) && File.Exists(c.Value) && seen.Add(c.Value))
                {
                    // Avoid duplicate labels if somehow both exist
                    string label = c.Key;
                    if (result.Exists(r => r.Key == label)) label = c.Key + " (" + Path.GetFileName(c.Value) + ")";
                    result.Add(new KeyValuePair<string, string>(label, c.Value));
                }
            }
            return result;
        }

        public static List<KeyValuePair<string, string>> ScanInstalledPrograms()
        {
            var result = new List<KeyValuePair<string, string>>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string selfExe = "";
            string xrayExe = "";
            try { selfExe = Path.GetFullPath(Application.ExecutablePath); } catch { }
            try { string xr = FindXrayExe(); if (!string.IsNullOrEmpty(xr)) xrayExe = Path.GetFullPath(xr); } catch { }

            Action<string, string> addApp = (display, target) =>
            {
                if (string.IsNullOrEmpty(display) || string.IsNullOrEmpty(target)) return;
                try
                {
                    string clean = Path.GetFullPath(target.Trim().Trim('"'));
                    if (!clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return;
                    if (!File.Exists(clean)) return;
                    if (!string.IsNullOrEmpty(selfExe) && string.Equals(clean, selfExe, StringComparison.OrdinalIgnoreCase)) return;
                    if (!string.IsNullOrEmpty(xrayExe) && string.Equals(clean, xrayExe, StringComparison.OrdinalIgnoreCase)) return;

                    string fn = Path.GetFileName(clean).ToLowerInvariant();
                    if (fn.Contains("unins") || fn == "msiexec.exe" || fn == "cmd.exe" || fn == "powershell.exe" ||
                        fn == "pwsh.exe" || fn.StartsWith("setup") || fn == "updater.exe" || fn == "update.exe")
                        return;

                    if (seen.Add(clean))
                        result.Add(new KeyValuePair<string, string>(display.Trim(), clean));
                }
                catch { }
            };

            // 1. Built-in / well-known apps
            try
            {
                foreach (var ag in FindAllAntigravityApps()) addApp("Antigravity IDE", ag);
                string codex = FindCodexApp();
                if (!string.IsNullOrEmpty(codex)) addApp("Codex (Desktop)", codex);
                string skydive = FindSkydiveApp();
                if (!string.IsNullOrEmpty(skydive)) addApp("Skydive (ChatGPT)", skydive);
                string codexRoot = FindCodexPackageRoot();
                if (!string.IsNullOrEmpty(codexRoot))
                {
                    string realSkydive = Path.Combine(codexRoot, @"app\resources\skydive\Skydive.exe");
                    if (File.Exists(realSkydive)) addApp("Skydive (ChatGPT)", realSkydive);
                }
                string oc = FindOpenCodeGui();
                if (!string.IsNullOrEmpty(oc)) addApp("OpenCode", oc);
                string tg = FindTelegramApp();
                if (!string.IsNullOrEmpty(tg)) addApp("Telegram Desktop", tg);
                foreach (var br in FindInstalledBrowsers()) addApp(br.Key, br.Value);
            }
            catch { }

            // 2. Start Menu + Desktop .lnk shortcuts
            string[] roots = {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Start Menu\Programs"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\Start Menu\Programs"),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            };

            object shell = null;
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t != null) shell = Activator.CreateInstance(t);
            }
            catch { }

            foreach (var root in roots)
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                string[] lnks;
                try { lnks = Directory.GetFiles(root, "*.lnk", SearchOption.AllDirectories); }
                catch { continue; }

                foreach (var lnk in lnks)
                {
                    try
                    {
                        string display = Path.GetFileNameWithoutExtension(lnk);
                        string dl = display.ToLowerInvariant();
                        if (dl.Contains("uninstall") || dl.Contains("удалить") || dl.Contains("деинсталл") ||
                            dl.Contains("update") || dl.Contains("обновл") || dl.Contains("readme") ||
                            dl.Contains("help") || dl.Contains("справка") || dl.Contains("license") ||
                            dl.Contains("zerog") || dl.Contains("antigravity proxy"))
                            continue;

                        string target = "";
                        if (shell != null)
                        {
                            object shortcut = shell.GetType().InvokeMember("CreateShortcut",
                                System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                            if (shortcut != null)
                            {
                                object tp = shortcut.GetType().InvokeMember("TargetPath",
                                    System.Reflection.BindingFlags.GetProperty, null, shortcut, null);
                                target = (tp as string) ?? "";
                            }
                        }

                        addApp(display, target);
                    }
                    catch { }
                }
            }

            // 3. Installed Programs from Windows Uninstall Registry keys
            string[] regPaths = {
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall",
                @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
            };
            RegistryKey[] hives = { Registry.CurrentUser, Registry.LocalMachine };
            foreach (var hive in hives)
            {
                foreach (var rp in regPaths)
                {
                    try
                    {
                        using (var rk = hive.OpenSubKey(rp))
                        {
                            if (rk == null) continue;
                            foreach (var subName in rk.GetSubKeyNames())
                            {
                                try
                                {
                                    using (var sk = rk.OpenSubKey(subName))
                                    {
                                        if (sk == null) continue;
                                        string dName = (sk.GetValue("DisplayName") as string) ?? "";
                                        string icon = (sk.GetValue("DisplayIcon") as string) ?? "";
                                        if (string.IsNullOrEmpty(dName) || string.IsNullOrEmpty(icon)) continue;
                                        string dl = dName.ToLowerInvariant();
                                        if (dl.Contains("redistributable") || dl.Contains("runtime") || dl.Contains("sdk") ||
                                            dl.Contains("driver") || dl.Contains("zerog") || dl.Contains("antigravity proxy"))
                                            continue;

                                        int comma = icon.IndexOf(',');
                                        if (comma > 0) icon = icon.Substring(0, comma);
                                        icon = icon.Trim().Trim('"');
                                        if (icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                                        {
                                            addApp(dName, icon);
                                        }
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }
            }

            result.Sort((a, b) => string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase));
            return result;
        }

        public static bool IsChromiumBrowser(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return false;
            string name = Path.GetFileName(exePath).ToLowerInvariant();
            return name != "firefox.exe";
        }

        public static string FindBrowser()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] c = {
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
                Path.Combine(local, @"Google\Chrome\Application\chrome.exe"),
                @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
            };
            foreach (var b in c) { if (File.Exists(b)) return b; }
            return "";
        }

        public static void EnsureCodexProxyEnv()
        {
            try
            {
                string userDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string codexDir = Path.Combine(userDir, ".codex");
                if (!Directory.Exists(codexDir)) Directory.CreateDirectory(codexDir);
                string envPath = Path.Combine(codexDir, ".env");

                var keepLines = new List<string>();
                if (File.Exists(envPath))
                {
                    foreach (var raw in File.ReadAllLines(envPath))
                    {
                        string t = raw.TrimStart();
                        if (t.StartsWith("HTTP_PROXY=", StringComparison.OrdinalIgnoreCase) ||
                            t.StartsWith("HTTPS_PROXY=", StringComparison.OrdinalIgnoreCase) ||
                            t.StartsWith("ALL_PROXY=", StringComparison.OrdinalIgnoreCase) ||
                            t.StartsWith("NO_PROXY=", StringComparison.OrdinalIgnoreCase))
                            continue;
                        keepLines.Add(raw);
                    }
                }

                keepLines.Add("HTTP_PROXY=http://127.0.0.1:10809");
                keepLines.Add("HTTPS_PROXY=http://127.0.0.1:10809");
                keepLines.Add("ALL_PROXY=http://127.0.0.1:10809");
                keepLines.Add("NO_PROXY=localhost,127.0.0.1,::1," + Environment.MachineName);

                File.WriteAllText(envPath, string.Join("\r\n", keepLines.ToArray()) + "\r\n", new UTF8Encoding(false));
                Log("EnsureCodexProxyEnv: updated " + envPath);
            }
            catch (Exception ex)
            {
                Log("EnsureCodexProxyEnv: " + ex.Message);
            }
        }

        public static void ClearCodexProxyEnv()
        {
            try
            {
                string userDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string envPath = Path.Combine(Path.Combine(userDir, ".codex"), ".env");
                if (!File.Exists(envPath)) return;

                var keepLines = new List<string>();
                bool changed = false;
                foreach (var raw in File.ReadAllLines(envPath))
                {
                    string t = raw.TrimStart();
                    if (t.StartsWith("HTTP_PROXY=", StringComparison.OrdinalIgnoreCase) ||
                        t.StartsWith("HTTPS_PROXY=", StringComparison.OrdinalIgnoreCase) ||
                        t.StartsWith("ALL_PROXY=", StringComparison.OrdinalIgnoreCase) ||
                        t.StartsWith("NO_PROXY=", StringComparison.OrdinalIgnoreCase))
                    {
                        changed = true;
                        continue;
                    }
                    keepLines.Add(raw);
                }

                if (!changed) return;

                bool hasAny = false;
                foreach (var l in keepLines)
                {
                    if (!string.IsNullOrWhiteSpace(l)) { hasAny = true; break; }
                }
                if (!hasAny)
                {
                    File.Delete(envPath);
                }
                else
                {
                    File.WriteAllText(envPath, string.Join("\r\n", keepLines.ToArray()) + "\r\n", new UTF8Encoding(false));
                }
                Log("ClearCodexProxyEnv: cleaned " + envPath);
            }
            catch (Exception ex)
            {
                Log("ClearCodexProxyEnv: " + ex.Message);
            }
        }

        public static string FindCodexPackageRoot()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"))
                {
                    if (key != null)
                    {
                        foreach (var name in key.GetSubKeyNames())
                        {
                            if (!name.StartsWith("OpenAI.Codex_", StringComparison.OrdinalIgnoreCase)) continue;
                            try
                            {
                                using (var sub = key.OpenSubKey(name))
                                {
                                    if (sub == null) continue;
                                    string root = sub.GetValue("PackageRootFolder") as string;
                                    if (!string.IsNullOrEmpty(root) && Directory.Exists(root))
                                    {
                                        if (File.Exists(Path.Combine(root, @"app\resources\skydive\Skydive.exe")) ||
                                            File.Exists(Path.Combine(root, @"app\ChatGPT.exe")))
                                            return root;
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -Command \"(Get-AppxPackage OpenAI.Codex | Select-Object -First 1).InstallLocation\"",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                };
                using (var proc = Process.Start(psi))
                {
                    if (proc != null)
                    {
                        string loc = proc.StandardOutput.ReadToEnd().Trim();
                        proc.WaitForExit(3000);
                        if (!string.IsNullOrEmpty(loc) && Directory.Exists(loc))
                            return loc;
                    }
                }
            }
            catch { }
            return "";
        }

        public static string FindCodexApp()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] candidates = {
                Path.Combine(local, @"Microsoft\WindowsApps\chatgpt-desktop.exe"),
                Path.Combine(local, @"Microsoft\WindowsApps\OpenAI.Codex_2p2nqsd0c76g0\chatgpt-desktop.exe"),
                Path.Combine(local, @"Programs\Codex\Codex.exe"),
                Path.Combine(local, @"Programs\OpenAI Codex\Codex.exe")
            };
            foreach (var p in candidates) { if (File.Exists(p)) return p; }

            string loc = FindCodexPackageRoot();
            if (!string.IsNullOrEmpty(loc))
            {
                string exe = Path.Combine(loc, @"app\ChatGPT.exe");
                if (File.Exists(exe)) return exe;
            }
            return "";
        }

        public static string FindSkydiveApp()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] candidates = {
                Path.Combine(local, @"Microsoft\WindowsApps\openai-skydive-taskbar.exe"),
                Path.Combine(local, @"Microsoft\WindowsApps\OpenAI.Codex_2p2nqsd0c76g0\openai-skydive-taskbar.exe")
            };
            foreach (var p in candidates) { if (File.Exists(p)) return p; }

            string loc = FindCodexPackageRoot();
            if (!string.IsNullOrEmpty(loc))
            {
                string exe = Path.Combine(loc, @"app\resources\skydive\Skydive.exe");
                if (File.Exists(exe)) return exe;
            }
            return "";
        }

        public static List<string> FindAllCodexAndSkydiveExes()
        {
            var found = new List<string>();
            Action<string> addUnique = p =>
            {
                if (string.IsNullOrEmpty(p) || !File.Exists(p)) return;
                foreach (var ex in found)
                    if (string.Equals(ex, p, StringComparison.OrdinalIgnoreCase)) return;
                found.Add(p);
            };

            addUnique(FindCodexApp());
            addUnique(FindSkydiveApp());
            string pkgRoot = FindCodexPackageRoot();
            if (!string.IsNullOrEmpty(pkgRoot))
            {
                addUnique(Path.Combine(pkgRoot, @"app\ChatGPT.exe"));
                addUnique(Path.Combine(pkgRoot, @"app\Codex.exe"));
                addUnique(Path.Combine(pkgRoot, @"app\resources\codex.exe"));
                addUnique(Path.Combine(pkgRoot, @"app\resources\skydive\Skydive.exe"));
                addUnique(Path.Combine(pkgRoot, @"app\resources\cua_node\bin\node_modules\@oai\sky\bin\windows\swift\x64\codex-computer-use-swift.exe"));
                addUnique(Path.Combine(pkgRoot, @"app\resources\cua_node\bin\node_modules\@oai\cua\bin\windows\codex-computer-use.exe"));
            }
            return found;
        }

        public static string SkydiveProxyDllPath
        {
            get { return Path.Combine(AppRoot, "skydive_proxy.dll"); }
        }

        public static string SkydiveHookLogPath
        {
            get { return Path.Combine(Path.GetTempPath(), "zerog-skydive-hook.log"); }
        }

        public static void SyncSkydiveHookConfig(string proto)
        {
            try
            {
                string norm = (proto ?? "http").Trim().ToLowerInvariant();
                if (norm == "socks5") norm = "socks";
                string cfgPath = Path.Combine(Path.GetTempPath(), "zerog-skydive-proxy.cfg");
                File.WriteAllText(cfgPath, "proto=" + norm + "\r\n", Encoding.ASCII);
            }
            catch { }
        }

        public static string EnsureSkydiveProxyDll()
        {
            string dst = SkydiveProxyDllPath;
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using (var stream = asm.GetManifestResourceStream("skydive_proxy.dll"))
                {
                    if (stream != null)
                    {
                        byte[] resBytes;
                        using (var ms = new MemoryStream())
                        {
                            stream.CopyTo(ms);
                            resBytes = ms.ToArray();
                        }
                        if (!Directory.Exists(AppRoot)) Directory.CreateDirectory(AppRoot);
                        bool needWrite = !File.Exists(dst);
                        if (!needWrite)
                        {
                            try
                            {
                                byte[] existing = File.ReadAllBytes(dst);
                                if (existing.Length != resBytes.Length)
                                {
                                    needWrite = true;
                                }
                                else
                                {
                                    for (int i = 0; i < existing.Length; i++)
                                    {
                                        if (existing[i] != resBytes[i]) { needWrite = true; break; }
                                    }
                                }
                            }
                            catch { needWrite = false; }
                        }
                        if (needWrite)
                        {
                            try
                            {
                                File.WriteAllBytes(dst, resBytes);
                            }
                            catch (IOException)
                            {
                                // Loaded by running Skydive.exe; keep using existing copy
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log("EnsureSkydiveProxyDll: " + ex.Message);
            }

            if (File.Exists(dst)) return dst;
            string alongside = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "skydive_proxy.dll");
            if (File.Exists(alongside)) return alongside;
            return "";
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr VirtualAllocEx(IntPtr hProcess, IntPtr lpAddress, UIntPtr dwSize, uint flAllocationType, uint flProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, UIntPtr nSize, out UIntPtr lpNumberOfBytesWritten);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateRemoteThread(IntPtr hProcess, IntPtr lpThreadAttributes, UIntPtr dwStackSize, IntPtr lpStartAddress, IntPtr lpParameter, uint dwCreationFlags, IntPtr lpThreadId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool VirtualFreeEx(IntPtr hProcess, IntPtr lpAddress, UIntPtr dwSize, uint dwFreeType);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        public static bool InjectSkydiveProxy(int pid)
        {
            string dllPath = EnsureSkydiveProxyDll();
            if (string.IsNullOrEmpty(dllPath) || !File.Exists(dllPath))
            {
                Log("InjectSkydiveProxy: skydive_proxy.dll not found");
                return false;
            }

            try
            {
                var cur = GetCurrentXrayServer();
                if (cur != null) SyncSkydiveHookConfig(cur.NormalizedProtocol());
            }
            catch { }

            IntPtr hProc = IntPtr.Zero;
            IntPtr remoteMem = IntPtr.Zero;
            IntPtr hThread = IntPtr.Zero;
            try
            {
                hProc = OpenProcess(0x043A, false, pid);
                if (hProc == IntPtr.Zero)
                {
                    Log("InjectSkydiveProxy: OpenProcess PID=" + pid + " failed, err=" + Marshal.GetLastWin32Error());
                    return false;
                }

                byte[] pathBytes = Encoding.Unicode.GetBytes(dllPath + "\0");
                remoteMem = VirtualAllocEx(hProc, IntPtr.Zero, (UIntPtr)pathBytes.Length, 0x3000, 0x04);
                if (remoteMem == IntPtr.Zero)
                {
                    Log("InjectSkydiveProxy: VirtualAllocEx PID=" + pid + " failed, err=" + Marshal.GetLastWin32Error());
                    return false;
                }

                UIntPtr written;
                if (!WriteProcessMemory(hProc, remoteMem, pathBytes, (UIntPtr)pathBytes.Length, out written))
                {
                    Log("InjectSkydiveProxy: WriteProcessMemory PID=" + pid + " failed, err=" + Marshal.GetLastWin32Error());
                    return false;
                }

                IntPtr hKernel = GetModuleHandle("kernel32.dll");
                IntPtr loadLib = GetProcAddress(hKernel, "LoadLibraryW");
                if (loadLib == IntPtr.Zero)
                {
                    Log("InjectSkydiveProxy: LoadLibraryW not resolved");
                    return false;
                }

                hThread = CreateRemoteThread(hProc, IntPtr.Zero, UIntPtr.Zero, loadLib, remoteMem, 0, IntPtr.Zero);
                if (hThread == IntPtr.Zero)
                {
                    Log("InjectSkydiveProxy: CreateRemoteThread PID=" + pid + " failed, err=" + Marshal.GetLastWin32Error());
                    return false;
                }

                uint waitRes = WaitForSingleObject(hThread, 3000);
                Log("InjectSkydiveProxy: PID=" + pid + " OK (wait=" + waitRes + ")");
                return true;
            }
            catch (Exception ex)
            {
                Log("InjectSkydiveProxy: PID=" + pid + " exception: " + ex.Message);
                return false;
            }
            finally
            {
                if (hThread != IntPtr.Zero) CloseHandle(hThread);
                if (remoteMem != IntPtr.Zero && hProc != IntPtr.Zero) VirtualFreeEx(hProc, remoteMem, UIntPtr.Zero, 0x8000);
                if (hProc != IntPtr.Zero) CloseHandle(hProc);
            }
        }

        public static bool IsCodexRunningWithProxy()
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -Command \"Get-CimInstance Win32_Process -Filter \\\"Name='ChatGPT.exe'\\\" | ForEach-Object { $_.CommandLine }\"",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                };
                using (var proc = Process.Start(psi))
                {
                    if (proc != null)
                    {
                        string output = proc.StandardOutput.ReadToEnd();
                        proc.WaitForExit(3000);
                        return !string.IsNullOrEmpty(output) &&
                               output.IndexOf("--proxy-server=http://127.0.0.1:10809", StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                }
            }
            catch { }
            return false;
        }

        public static string FindOpenCodeGui()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] c = {
                Path.Combine(local, @"Programs\@opencode-aidesktop\OpenCode.exe"),
                Path.Combine(local, @"Programs\OpenCode\OpenCode.exe")
            };
            foreach (var b in c) { if (File.Exists(b)) return b; }
            return "";
        }

        public static string FindOpenCodeCli()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] c = {
                Path.Combine(local, @"Programs\@opencode-aidesktop\resources\opencode-cli.exe"),
                Path.Combine(local, @"Programs\@opencode-aidesktop\resources\opencode.exe"),
                Path.Combine(local, @"Programs\opencode\opencode.exe")
            };
            foreach (var b in c) { if (File.Exists(b)) return b; }
            return "";
        }

        public static string FindTelegramApp()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\tg\shell\open\command"))
                {
                    if (key != null)
                    {
                        string cmd = key.GetValue("") as string;
                        if (!string.IsNullOrEmpty(cmd))
                        {
                            var m = Regex.Match(cmd, @"\""([^\""]+Telegram\.exe)\""");
                            if (m.Success && File.Exists(m.Groups[1].Value))
                                return m.Groups[1].Value;
                        }
                    }
                }
            }
            catch { }

            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] candidates = {
                Path.Combine(appData, @"Telegram Desktop\Telegram.exe"),
                Path.Combine(localData, @"Telegram Desktop\Telegram.exe"),
                @"C:\Program Files\Telegram Desktop\Telegram.exe",
                @"C:\Program Files (x86)\Telegram Desktop\Telegram.exe"
            };

            foreach (var p in candidates)
            {
                if (File.Exists(p)) return p;
            }

            try
            {
                string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "Telegram.lnk");
                if (File.Exists(desktopLnk))
                {
                    Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                    if (shellType != null)
                    {
                        dynamic shell = Activator.CreateInstance(shellType);
                        dynamic shortcut = shell.CreateShortcut(desktopLnk);
                        string target = shortcut.TargetPath;
                        if (File.Exists(target)) return target;
                    }
                }
            }
            catch { }

            return null;
        }

        public static string FindPatcher()
        {
            string u = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string[] dirs = { Path.Combine(u, "Downloads"), AppDomain.CurrentDomain.BaseDirectory };
            foreach (var d in dirs)
            {
                if (!Directory.Exists(d)) continue;
                try
                {
                    var files = Directory.GetFiles(d, "Open_AG_Patcher*.exe");
                    if (files.Length > 0)
                    {
                        Array.Sort(files, (a, b) => File.GetLastWriteTime(b).CompareTo(File.GetLastWriteTime(a)));
                        return files[0];
                    }
                }
                catch { }
            }
            return "";
        }

        public static string BuildDiagnosticsReport(AppSettings settings)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== Antigravity Proxy Diagnostics ===");
            sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"));
            sb.AppendLine("App Version: v" + AppVersion);
            try { sb.AppendLine("App Exe: " + Process.GetCurrentProcess().MainModule.FileName); } catch { }
            sb.AppendLine("OS: " + Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? " (x64)" : " (x86)"));
            sb.AppendLine("Runtime: .NET " + Environment.Version);
            sb.AppendLine();

            // 1. Xray
            sb.AppendLine("--- Xray-core ---");
            sb.AppendLine("Proxy Mode: " + ((settings == null || settings.proxyEnabled != false) ? "ENABLED" : "DISABLED (Direct mode)"));
            string xrayPath = FindXrayExe();
            sb.AppendLine("xray.exe: " + (string.IsNullOrEmpty(xrayPath) ? "NOT FOUND" : xrayPath));
            if (!string.IsNullOrEmpty(xrayPath) && File.Exists(xrayPath))
            {
                try
                {
                    var fi = new FileInfo(xrayPath);
                    sb.AppendLine(string.Format("xray.exe info: {0:N0} bytes, modified {1:yyyy-MM-dd HH:mm:ss}", fi.Length, fi.LastWriteTime));
                }
                catch { }
            }
            sb.AppendLine("Xray config: " + (File.Exists(XrayCfgDpapi) ? (XrayCfgDpapi + " (DPAPI-protected, stdin pipe)") : (File.Exists(XrayCfg) ? (XrayCfg + " (legacy plaintext)") : "NOT FOUND")));
            var curXray = GetCurrentXrayServer();
            if (curXray != null)
            {
                sb.AppendLine(string.Format("config upstream: {0}://{1}:{2} (auth={3})",
                    curXray.NormalizedProtocol(), curXray.host, curXray.port, !string.IsNullOrEmpty(curXray.user)));
            }
            else
            {
                sb.AppendLine("config upstream: <none / parse failed>");
            }
            bool p10809 = TestPort(10809, 300);
            bool p10808 = TestPort(10808, 300);
            sb.AppendLine("Port 127.0.0.1:10809 (HTTP): " + (p10809 ? "LISTENING" : "CLOSED"));
            sb.AppendLine("Port 127.0.0.1:10808 (SOCKS5): " + (p10808 ? "LISTENING" : "CLOSED"));
            try
            {
                var xp = Process.GetProcessesByName("xray");
                sb.AppendLine("xray processes: " + (xp.Length > 0 ? string.Join(", ", Array.ConvertAll(xp, p => "PID " + p.Id)) : "none"));
            }
            catch { }
            if (!string.IsNullOrEmpty(LastXrayError))
                sb.AppendLine("LastXrayError: " + LastXrayError);

            if (p10809)
            {
                var ext = CheckDirectProxyInfo("127.0.0.1", "10809", "", "", "http");
                if (ext.Ok)
                    sb.AppendLine(string.Format("Proxy exit check: OK -> {0} ({1}, {2}) {3} ms", ext.Ip, ext.Country, ext.City, ext.PingMs));
                else
                    sb.AppendLine("Proxy exit check: FAIL -> " + ext.Error);
            }
            sb.AppendLine();

            // 2. Settings (passwords masked)
            sb.AppendLine("--- Profiles (passwords masked) ---");
            if (settings != null && settings.proxies != null)
            {
                for (int i = 0; i < settings.proxies.Count; i++)
                {
                    var px = settings.proxies[i];
                    string mark = (i == settings.activeProxyIndex) ? "*" : " ";
                    sb.AppendLine(string.Format("[{0}] {1}: {2}://{3}:{4} (user={5}, pass={6})",
                        mark, px.name, px.NormalizedProtocol(), px.host, px.port,
                        string.IsNullOrEmpty(px.user) ? "<none>" : "<set>",
                        string.IsNullOrEmpty(px.pass) ? "<none>" : "***"));
                }
            }
            sb.AppendLine();

            // 3. System Proxy, DNS, Env
            sb.AppendLine("--- System Proxy / DNS / Env ---");
            string sysSrv;
            bool sysOn = IsAnySystemProxyEnabled(out sysSrv);
            sb.AppendLine("Windows System Proxy: " + (sysOn ? ("ENABLED -> " + sysSrv) : "DISABLED"));
            string pacUrl = PacServer.GetRegistryAutoConfig();
            sb.AppendLine("Browser Auth PAC: " + (PacServer.IsRunning ? ("RUNNING :" + PacServer.Port) : "STOPPED") + (string.IsNullOrEmpty(pacUrl) ? "" : (" | AutoConfigURL=" + pacUrl)));
            try
            {
                var agd = Process.GetProcessesByName("ag_dns");
                sb.AppendLine("AGUnlocker ag_dns: " + (agd.Length > 0 ? "RUNNING (CONFLICT!)" : "not running"));
            }
            catch { }

            string[] envKeys = { "AG_LS_PROXY", "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY" };
            foreach (var k in envKeys)
            {
                string uv = Environment.GetEnvironmentVariable(k, EnvironmentVariableTarget.User);
                string mv = Environment.GetEnvironmentVariable(k, EnvironmentVariableTarget.Machine);
                if (!string.IsNullOrEmpty(uv) || !string.IsNullOrEmpty(mv))
                    sb.AppendLine(string.Format("Env {0}: User='{1}', Machine='{2}'", k, uv ?? "", mv ?? ""));
            }
            sb.AppendLine();

            // 4. Antigravity & Patch details
            sb.AppendLine("--- Antigravity & Patch ---");
            var apps = FindAllAntigravityApps();
            if (apps.Count == 0)
            {
                sb.AppendLine("Antigravity installations: NONE FOUND");
            }
            else
            {
                foreach (var app in apps)
                {
                    sb.AppendLine("Install: " + app);
                    string dir = Path.GetDirectoryName(app);
                    try
                    {
                        var agybaks = Directory.GetFiles(dir, "*.agybak", SearchOption.AllDirectories);
                        sb.AppendLine("  *.agybak backups: " + (agybaks.Length > 0 ? string.Join("; ", agybaks) : "none"));
                    }
                    catch (Exception ex) { sb.AppendLine("  *.agybak scan error: " + ex.Message); }

                    var servers = FindLanguageServers(app);
                    if (servers.Count == 0)
                    {
                        sb.AppendLine("  language_server*.exe: NONE FOUND");
                    }
                    else
                    {
                        foreach (var ls in servers)
                        {
                            try
                            {
                                var fi = new FileInfo(ls);
                                sb.AppendLine(string.Format("  LS: {0} ({1:N0} bytes, {2:yyyy-MM-dd HH:mm})", ls, fi.Length, fi.LastWriteTime));
                                bool hasBak = File.Exists(ls + ".agybak") || File.Exists(ls + ".bak") || File.Exists(ls + ".orig");
                                sb.AppendLine("    backup alongside: " + hasBak);
                                sb.AppendLine("    TestPatched(): " + (TestPatched(ls).HasValue ? TestPatched(ls).Value.ToString() : "null"));
                            }
                            catch (Exception ex) { sb.AppendLine("    inspect error: " + ex.Message); }
                        }
                    }
                    var overall = TestAntigravityPatched(app);
                    sb.AppendLine("  Overall Patch Status: " + (overall.HasValue ? overall.Value.ToString() : "null"));
                }
            }
            string bypassScript = FindBypassScript();
            sb.AppendLine("Bypass script: " + (string.IsNullOrEmpty(bypassScript) ? "not found" : bypassScript));
            string codexExe = FindCodexApp();
            string skydiveExe = FindSkydiveApp();
            sb.AppendLine("Codex: " + (string.IsNullOrEmpty(codexExe) ? "not found" : codexExe));
            sb.AppendLine("Skydive: " + (string.IsNullOrEmpty(skydiveExe) ? "not found" : skydiveExe));
            string hookDll = SkydiveProxyDllPath;
            sb.AppendLine("Skydive Hook DLL: " + hookDll + " (exists=" + File.Exists(hookDll) + ")");
            try
            {
                if (File.Exists(SkydiveHookLogPath))
                {
                    var hlines = File.ReadAllLines(SkydiveHookLogPath, Encoding.UTF8);
                    int hs = Math.Max(0, hlines.Length - 10);
                    sb.AppendLine("Skydive Hook Log (last " + (hlines.Length - hs) + " lines):");
                    for (int i = hs; i < hlines.Length; i++) sb.AppendLine("  " + hlines[i]);
                }
            }
            catch { }
            sb.AppendLine();

            // 5. Running processes
            sb.AppendLine("--- Active Processes ---");
            string[] watchProcs = { "Antigravity", "language_server", "language_server_windows_x64", "xray", "Telegram", "OpenCode", "opencode", "ChatGPT", "codex", "Skydive", "codex-computer-use-swift", "ag_dns" };
            foreach (var pn in watchProcs)
            {
                try
                {
                    var ps = Process.GetProcessesByName(pn);
                    if (ps.Length > 0)
                        sb.AppendLine(string.Format("  {0}: {1} proc(s) [{2}]", pn, ps.Length, string.Join(", ", Array.ConvertAll(ps, x => x.Id.ToString()))));
                }
                catch { }
            }
            sb.AppendLine();

            sb.AppendLine("--- Kill Switch (Fail-Closed) ---");
            try
            {
                var ks = (settings != null && settings.killSwitch != null) ? settings.killSwitch : new KillSwitchSettings();
                sb.AppendLine(string.Format("Enabled: {0} | Mode: {1} | State: {2}", ks.enabled, ks.NormalizedMode(), KillSwitchManager.CurrentState));
                sb.AppendLine(string.Format("Admin: {0} | AllowLAN: {1} | AutoFailover: {2} | StrictExit: {3} | Interval: {4}s",
                    IsRunAsAdmin(), ks.allowLan, ks.autoFailover, ks.strictKeepOnExit, ks.checkIntervalSec));
                sb.AppendLine(string.Format("Active Rules: {0} | Protected Apps: {1} | Lingering Lock: {2}",
                    KillSwitchManager.CountActiveRules(), KillSwitchManager.ResolveProtectedApps(settings).Count, KillSwitchManager.HasLingeringLock()));
                if (!string.IsNullOrEmpty(KillSwitchManager.LastError))
                    sb.AppendLine("LastError: " + KillSwitchManager.LastError);
            }
            catch (Exception ex) { sb.AppendLine("Kill Switch check error: " + ex.Message); }
            sb.AppendLine();

            // 6. Recent log lines
            sb.AppendLine("--- Recent Log (" + LogFile + ") ---");
            try
            {
                if (File.Exists(LogFile))
                {
                    var lines = File.ReadAllLines(LogFile, Encoding.UTF8);
                    int start = Math.Max(0, lines.Length - 25);
                    for (int i = start; i < lines.Length; i++) sb.AppendLine("  " + lines[i]);
                }
                else
                {
                    sb.AppendLine("  <log file is empty>");
                }
            }
            catch (Exception ex) { sb.AppendLine("  log read error: " + ex.Message); }

            return sb.ToString();
        }
    }

}
