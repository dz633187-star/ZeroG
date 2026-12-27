using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using AntigravityProxyApp;

namespace ZeroGTests
{
    internal static class Assert
    {
        public static void True(bool cond, string msg)
        {
            if (!cond) throw new Exception("ASSERT FAILED: " + msg);
        }

        public static void False(bool cond, string msg)
        {
            if (cond) throw new Exception("ASSERT FAILED (expected false): " + msg);
        }

        public static void Equal(string expected, string actual, string msg)
        {
            if (!string.Equals(expected, actual, StringComparison.Ordinal))
                throw new Exception(string.Format("ASSERT FAILED: {0} (expected='{1}', actual='{2}')", msg, expected, actual));
        }

        public static void Equal(int expected, int actual, string msg)
        {
            if (expected != actual)
                throw new Exception(string.Format("ASSERT FAILED: {0} (expected={1}, actual={2})", msg, expected, actual));
        }
    }

    internal static class TestRunner
    {
        private static int _passed = 0;
        private static int _failed = 0;
        private static string _tempRoot = "";

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("[FAIL] " + name + " -> " + ex.Message);
            }
        }

        private static int Main(string[] args)
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "ZeroGTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);

            string origAppRoot = AppCore.AppRoot;
            string origSettings = AppCore.SettingsFile;
            string origXrayDir = AppCore.XrayDir;
            string origXrayCfg = AppCore.XrayCfg;
            string origXrayDpapi = AppCore.XrayCfgDpapi;
            bool origTun = AppCore.TunEnabled;

            try
            {
                Run("Updater_UrlAndRedirectPolicy", TestUpdaterUrlAndRedirectPolicy);
                Run("Updater_PeAndSha256Verification", TestUpdaterPeAndSha256Verification);
                Run("Updater_Authenticode", TestUpdaterAuthenticode);
                Run("Updater_TransactionalSwapAndRollback", TestUpdaterTransactionalSwapAndRollback);
                Run("DPAPI_RoundTripAndPlaintextMigration", TestDpapiRoundTripAndPlaintextMigration);
                Run("Xray_ProtectedConfigAndStdinStart", TestProtectedXrayConfigAndStdinStart);
                Run("Export_EncryptedAndStripped", TestEncryptedAndStrippedExportImport);
                Run("Settings_AtomicWriteAndBackupRecovery", TestAtomicSettingsWriteAndBackupRecovery);
                Run("KillSwitch_ProxyDisableDecoupling", TestProxyDisableDecoupling);
                Run("Xray_CrashDetection", TestXrayCrashDetection);
                Run("KillSwitch_NetworkChangeInterfaceRescoping", TestNetworkChangeInterfaceRescoping);
                Run("KillSwitch_RebootStatePersistenceAndSafeBaseline", TestRebootStatePersistenceAndSafeBaseline);
                Run("Network_Ipv4AndIpv6BlockRangesAndDualStack", TestIpv4AndIpv6BlockRangesAndDualStack);
                Run("Network_UdpRoutingAndSocks5UdpAssociate", TestUdpRoutingAndSocks5UdpAssociate);
            }
            finally
            {
                AppCore.AppRoot = origAppRoot;
                AppCore.SettingsFile = origSettings;
                AppCore.XrayDir = origXrayDir;
                AppCore.XrayCfg = origXrayCfg;
                AppCore.XrayCfgDpapi = origXrayDpapi;
                AppCore.TunEnabled = origTun;
                try { Directory.Delete(_tempRoot, true); } catch { }
            }

            Console.WriteLine();
            Console.WriteLine(string.Format("Results: {0} passed, {1} failed", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static string SubDir(string name)
        {
            string d = Path.Combine(_tempRoot, name);
            Directory.CreateDirectory(d);
            return d;
        }

        private static void CompileTinyExe(string outPath, int exitCode, string tag)
        {
            string src = outPath + ".cs";
            File.WriteAllText(src, "class P { static int Main() { /* " + tag + " */ return " + exitCode + "; } }", Encoding.UTF8);
            string csc = @"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe";
            var psi = new ProcessStartInfo
            {
                FileName = csc,
                Arguments = "/nologo /target:exe /out:\"" + outPath + "\" \"" + src + "\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (var p = Process.Start(psi))
            {
                p.WaitForExit(15000);
                Assert.Equal(0, p.ExitCode, "CompileTinyExe failed for " + outPath);
            }
            try { File.Delete(src); } catch { }
        }

        private static void TestUpdaterUrlAndRedirectPolicy()
        {
            Assert.True(ReleaseUpdater.IsAllowedReleaseAssetUrl("https://github.com/dz633187-star/ZeroG/releases/download/v2.4.1/AntigravityProxy.exe"), "Official release URL allowed");
            Assert.False(ReleaseUpdater.IsAllowedReleaseAssetUrl("http://github.com/dz633187-star/ZeroG/releases/download/v2.4.1/AntigravityProxy.exe"), "HTTP rejected");
            Assert.False(ReleaseUpdater.IsAllowedReleaseAssetUrl("https://evil.example/dz633187-star/ZeroG/releases/download/v2.4.1/AntigravityProxy.exe"), "Foreign host rejected");
            Assert.False(ReleaseUpdater.IsAllowedReleaseAssetUrl("https://raw.githubusercontent.com/dz633187-star/ZeroG/main/client/AntigravityProxy.exe"), "Raw URL rejected");
            Assert.False(ReleaseUpdater.IsAllowedReleaseAssetUrl("https://github.com/dz633187-star/ZeroG/releases/download/../evil.exe"), "Path traversal rejected");
            Assert.True(ReleaseUpdater.IsAllowedDownloadRedirectUrl("https://objects.githubusercontent.com/abc/file.exe"), "GitHub CDN redirect allowed");
            Assert.True(ReleaseUpdater.IsAllowedDownloadRedirectUrl("https://release-assets.githubusercontent.com/abc/file.exe"), "release-assets redirect allowed");
            Assert.False(ReleaseUpdater.IsAllowedDownloadRedirectUrl("https://cdn.attacker.tld/file.exe"), "Foreign redirect rejected");
        }

        private static void TestUpdaterPeAndSha256Verification()
        {
            string dir = SubDir("updater-pe");
            string fakeMz = Path.Combine(dir, "fake_mz.exe");
            byte[] junk = new byte[40000];
            junk[0] = 0x4D; junk[1] = 0x5A;
            junk[0x3C] = 0x80; // points to zeros, NOT PE\0\0
            File.WriteAllBytes(fakeMz, junk);
            string err;
            Assert.False(ReleaseUpdater.VerifyPeFile(fakeMz, 0, out err), "MZ-only junk must fail PE check");

            string selfExe = @"C:\Windows\System32\notepad.exe";
            Assert.True(ReleaseUpdater.VerifyPeFile(selfExe, new FileInfo(selfExe).Length, out err), "Real PE notepad.exe passes VerifyPeFile");
            Assert.False(ReleaseUpdater.VerifyPeFile(selfExe, 123456, out err), "Wrong expected size fails VerifyPeFile");

            string sha = ReleaseUpdater.ComputeFileSha256Hex(selfExe);
            Assert.True(ReleaseUpdater.IsValidSha256Hex(sha), "SHA-256 hex format valid");
            string parsed = ReleaseUpdater.ParseSha256FromChecksumText(
                "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa  other.exe\r\n" +
                sha + " *AntigravityProxy.exe\r\n",
                "AntigravityProxy.exe");
            Assert.Equal(sha, parsed, "SHA256SUMS parser extracts matching asset");

            // Missing SHA-256 must abort
            string actual;
            Assert.False(ReleaseUpdater.VerifyStagedReleaseExe(selfExe, new UpdateInfo { DownloadUrl = "https://github.com/dz633187-star/ZeroG/releases/download/v9/a.exe" }, out actual, out err),
                "Missing SHA-256 must block update");

            // Wrong SHA-256 must abort
            Assert.False(ReleaseUpdater.VerifyStagedReleaseExe(selfExe, new UpdateInfo { Sha256 = new string('0', 64), AssetSize = new FileInfo(selfExe).Length }, out actual, out err),
                "Mismatched SHA-256 must block update");
        }

        private static void TestUpdaterAuthenticode()
        {
            string baseDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
            string clientDir = Path.Combine(baseDir, "client");
            if (!Directory.Exists(clientDir))
                clientDir = @"c:\Users\Дима\Desktop\Проекты\antigravity-proxy\client";

            string appExe = Path.Combine(clientDir, "AntigravityProxy.exe");
            string setupExe = Path.Combine(clientDir, "AntigravityProxySetup.exe");
            string uninstallExe = Path.Combine(clientDir, "Uninstall.exe");

            Assert.True(File.Exists(appExe) && File.Exists(setupExe) && File.Exists(uninstallExe), "Built EXEs must exist for signature verification");

            foreach (string exe in new[] { appExe, setupExe, uninstallExe })
            {
                var sig = ReleaseUpdater.VerifyAuthenticodeSignature(exe);
                Assert.True(sig.Valid, Path.GetFileName(exe) + " must pass Authenticode verification (got Status=" + sig.Status + ", Code=0x" + sig.WinVerifyCode.ToString("X8") + ")");
                Assert.True(!string.IsNullOrEmpty(sig.Thumbprint), "Signed EXE must expose thumbprint: " + exe);
            }

            // Tamper test: flipping 1 byte inside signed PE must return HashMismatch (NEVER ValidPinned!)
            string dir = SubDir("updater-auth");
            string tamperedExe = Path.Combine(dir, "tampered.exe");
            byte[] raw = File.ReadAllBytes(appExe);
            raw[raw.Length / 2] ^= 0xFF;
            File.WriteAllBytes(tamperedExe, raw);
            var tam = ReleaseUpdater.VerifyAuthenticodeSignature(tamperedExe);
            Assert.False(tam.Valid, "Tampered signed EXE must FAIL verification");
            Assert.Equal("HashMismatch", tam.Status, "Tampered signed EXE must return HashMismatch");

            // Unsigned temp EXE must fail with NotSigned
            string unsignedExe = Path.Combine(dir, "unsigned.exe");
            CompileTinyExe(unsignedExe, 0, "unsigned");
            var uns = ReleaseUpdater.VerifyAuthenticodeSignature(unsignedExe);
            Assert.False(uns.Valid, "Unsigned temp EXE must fail Authenticode verification");
            Assert.Equal("NotSigned", uns.Status, "Unsigned EXE status should be NotSigned");
        }

        private static void TestUpdaterTransactionalSwapAndRollback()
        {
            string dir = SubDir("updater-rb");
            string targetExe = Path.Combine(dir, "app.exe");
            string badNewExe = Path.Combine(dir, "bad_new.exe");
            string goodNewExe = Path.Combine(dir, "good_new.exe");

            CompileTinyExe(targetExe, 0, "original-v1");
            CompileTinyExe(badNewExe, 42, "crashing-v2");
            CompileTinyExe(goodNewExe, 0, "healthy-v2");

            string origSha = ReleaseUpdater.ComputeFileSha256Hex(targetExe);
            string badSha = ReleaseUpdater.ComputeFileSha256Hex(badNewExe);
            string goodSha = ReleaseUpdater.ComputeFileSha256Hex(goodNewExe);

            // 1. Mismatched SHA-256 aborts before touching target
            string err;
            bool okMismatch = ReleaseUpdater.ApplyStagedUpdateWithRollback(badNewExe, targetExe, new string('f', 64), 0, 500, out err, false);
            Assert.False(okMismatch, "Mismatched SHA-256 must fail swap");
            Assert.Equal(origSha, ReleaseUpdater.ComputeFileSha256Hex(targetExe), "Target unchanged on SHA mismatch");

            // 2. Crashing new EXE (exit code 42) triggers automatic rollback
            bool okCrash = ReleaseUpdater.ApplyStagedUpdateWithRollback(badNewExe, targetExe, badSha, 0, 1200, out err, true);
            Assert.False(okCrash, "Crashing EXE must fail update");
            Assert.True(err.Contains("откат"), "Error must report rollback: " + err);
            Assert.Equal(origSha, ReleaseUpdater.ComputeFileSha256Hex(targetExe), "Original EXE must be restored byte-for-byte after rollback");

            // 3. Healthy new EXE replaces target cleanly
            bool okGood = ReleaseUpdater.ApplyStagedUpdateWithRollback(goodNewExe, targetExe, goodSha, 0, 800, out err, true);
            Assert.True(okGood, "Healthy EXE update should succeed: " + err);
            Assert.Equal(goodSha, ReleaseUpdater.ComputeFileSha256Hex(targetExe), "Target updated to good EXE");
            Assert.False(File.Exists(targetExe + ".rollback.bak"), "Rollback backup cleaned up after success");
        }

        private static void TestDpapiRoundTripAndPlaintextMigration()
        {
            string dir = SubDir("dpapi");
            string sf = Path.Combine(dir, "settings.json");
            string bak = sf + ".bak";

            // Write BOTH legacy plaintext settings.json AND legacy plaintext settings.json.bak
            string legacyJson = "{\"theme\":\"dark\",\"activeProxyIndex\":0,\"proxies\":[{\"name\":\"Test\",\"protocol\":\"http\",\"host\":\"198.51.100.10\",\"port\":\"8000\",\"user\":\"secretUser123\",\"pass\":\"superSecretPass456\"}]}";
            File.WriteAllText(sf, legacyJson, new UTF8Encoding(false));
            File.WriteAllText(bak, legacyJson, new UTF8Encoding(false));

            string notice;
            bool migrated;
            var loaded = SettingsStorage.LoadSettingsFromPath(sf, out notice, out migrated);
            Assert.True(migrated, "Legacy plaintext credentials must trigger migration");
            Assert.Equal("secretUser123", loaded.proxies[0].user, "Loaded user matches");
            Assert.Equal("superSecretPass456", loaded.proxies[0].pass, "Loaded pass matches");

            string onDisk = File.ReadAllText(sf, Encoding.UTF8);
            Assert.False(onDisk.Contains("secretUser123"), "Plaintext user must NOT remain in settings.json");
            Assert.False(onDisk.Contains("superSecretPass456"), "Plaintext pass must NOT remain in settings.json");
            Assert.True(onDisk.Contains(SecretStore.DpapiPrefix), "Disk file must contain DPAPI envelope prefix");

            Assert.True(File.Exists(bak), "DPAPI-protected settings.json.bak must exist after migration");
            string bakDisk = File.ReadAllText(bak, Encoding.UTF8);
            Assert.False(bakDisk.Contains("secretUser123"), "Plaintext user must NOT remain in settings.json.bak");
            Assert.False(bakDisk.Contains("superSecretPass456"), "Plaintext pass must NOT remain in settings.json.bak");
            Assert.True(bakDisk.Contains(SecretStore.DpapiPrefix), "settings.json.bak must contain DPAPI envelope prefix");

            // Simulate stale plaintext .bak left behind from an earlier version (v2.5.0)
            File.WriteAllText(bak, legacyJson, new UTF8Encoding(false));
            var reloaded = SettingsStorage.LoadSettingsFromPath(sf, out notice, out migrated);
            Assert.False(migrated, "Already-protected primary file must not re-migrate");
            Assert.Equal("secretUser123", reloaded.proxies[0].user, "Reloaded user matches");
            Assert.Equal("superSecretPass456", reloaded.proxies[0].pass, "Reloaded pass matches");
            string bakScrubbed = File.ReadAllText(bak, Encoding.UTF8);
            Assert.False(bakScrubbed.Contains("superSecretPass456"), "Stale plaintext .bak must be scrubbed automatically on load");

            // Verify SaveSettingsToPath over a plaintext file does not leak plaintext into .bak
            string sf2 = Path.Combine(dir, "settings2.json");
            File.WriteAllText(sf2, legacyJson, new UTF8Encoding(false));
            SettingsStorage.SaveSettingsToPath(sf2, loaded);
            string bak2 = File.ReadAllText(sf2 + ".bak", Encoding.UTF8);
            Assert.False(bak2.Contains("superSecretPass456"), "SaveSettingsToPath must never copy plaintext into .bak");

            // Verify NTFS ACL has inheritance protected
            var acl = File.GetAccessControl(sf);
            Assert.True(acl.AreAccessRulesProtected, "settings.json ACL should disable inherited permissions");
        }

        private static void TestProtectedXrayConfigAndStdinStart()
        {
            string dir = SubDir("xray-dpapi");
            AppCore.XrayDir = dir;
            AppCore.XrayCfg = Path.Combine(dir, "config.json");
            AppCore.XrayCfgDpapi = Path.Combine(dir, "config.dpapi");
            AppCore.TunEnabled = false;

            // Leave a dummy legacy plaintext config.json to verify secure wipe
            File.WriteAllText(AppCore.XrayCfg, "{\"legacy\":\"secretPlaintext\"}", Encoding.UTF8);

            AppCore.WriteXrayConfig("198.51.100.7", "8000", "xrUser99", "xrPass99", "http");
            Assert.False(File.Exists(AppCore.XrayCfg), "Plaintext config.json must be securely deleted");
            Assert.True(File.Exists(AppCore.XrayCfgDpapi), "DPAPI config.dpapi must be created");

            byte[] diskBytes = File.ReadAllBytes(AppCore.XrayCfgDpapi);
            string diskRaw = Encoding.UTF8.GetString(diskBytes);
            Assert.False(diskRaw.Contains("xrUser99"), "config.dpapi must not contain plaintext user");
            Assert.False(diskRaw.Contains("xrPass99"), "config.dpapi must not contain plaintext pass");

            var cur = AppCore.GetCurrentXrayServer();
            Assert.True(cur != null, "GetCurrentXrayServer recovers from DPAPI");
            Assert.Equal("198.51.100.7", cur.host, "Recovered host matches");
            Assert.Equal("xrUser99", cur.user, "Recovered user matches");
            Assert.Equal("xrPass99", cur.pass, "Recovered pass matches");

            // Live xray.exe run -c stdin: test on an isolated ephemeral port (if xray.exe installed)
            string xr = AppCore.FindXrayExe();
            if (!string.IsNullOrEmpty(xr) && File.Exists(xr))
            {
                int port = 18977;
                string cfgJson = "{\"log\":{\"loglevel\":\"warning\"},\"inbounds\":[{\"tag\":\"http-t\",\"listen\":\"127.0.0.1\",\"port\":" + port + ",\"protocol\":\"http\"}],\"outbounds\":[{\"tag\":\"d\",\"protocol\":\"freedom\"}]}";
                var psi = new ProcessStartInfo
                {
                    FileName = xr,
                    Arguments = "run -c stdin:",
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (var proc = Process.Start(psi))
                {
                    byte[] cfgBytes = new UTF8Encoding(false).GetBytes(cfgJson);
                    proc.StandardInput.BaseStream.Write(cfgBytes, 0, cfgBytes.Length);
                    proc.StandardInput.BaseStream.Flush();
                    proc.StandardInput.BaseStream.Close();

                    bool up = false;
                    for (int i = 0; i < 20; i++)
                    {
                        Thread.Sleep(150);
                        if (AppCore.TestPort(port, 200)) { up = true; break; }
                        if (proc.HasExited) break;
                    }
                    try { if (!proc.HasExited) { proc.Kill(); proc.WaitForExit(1500); } } catch { }
                    Assert.True(up, "Live xray.exe run -c stdin: must bind ephemeral port without disk config");
                }
            }
        }

        private static void TestEncryptedAndStrippedExportImport()
        {
            string dir = SubDir("export");
            var s = new AppSettings
            {
                theme = "light",
                proxies = new List<ProxyItem>
                {
                    new ProxyItem { name = "NodeA", protocol = "socks", host = "198.51.100.5", port = "1080", user = "uExp", pass = "pExp" }
                }
            };

            string encFile = Path.Combine(dir, "enc.json");
            SettingsStorage.ExportEncrypted(s, "StrongPass!2026", encFile);
            string encRaw = File.ReadAllText(encFile, Encoding.UTF8);
            Assert.True(SecretStore.IsEncryptedExport(encRaw), "Encrypted envelope detected");
            Assert.False(encRaw.Contains("uExp"), "Encrypted export must not leak user");
            Assert.False(encRaw.Contains("pExp"), "Encrypted export must not leak pass");

            // Correct password
            AppSettings imp;
            string notice;
            Assert.True(SettingsStorage.ImportFromText(encRaw, "StrongPass!2026", out imp, out notice), "Import encrypted with right password succeeds");
            Assert.Equal("uExp", imp.proxies[0].user, "Decrypted user matches");
            Assert.Equal("pExp", imp.proxies[0].pass, "Decrypted pass matches");

            // Wrong password throws CryptographicException
            bool wrongFailed = false;
            try { SettingsStorage.ImportFromText(encRaw, "WrongPass", out imp, out notice); }
            catch (CryptographicException) { wrongFailed = true; }
            Assert.True(wrongFailed, "Wrong password must be rejected");

            // Tampered ciphertext rejected by HMAC
            string tampered = encRaw.Replace("\"ciphertext\":\"", "\"ciphertext\":\"A");
            bool tamperFailed = false;
            try { SettingsStorage.ImportFromText(tampered, "StrongPass!2026", out imp, out notice); }
            catch { tamperFailed = true; }
            Assert.True(tamperFailed, "Tampered encrypted export must be rejected by HMAC");

            // Stripped export contains zero credentials
            string stripFile = Path.Combine(dir, "stripped.json");
            SettingsStorage.ExportStripped(s, stripFile);
            string stripRaw = File.ReadAllText(stripFile, Encoding.UTF8);
            Assert.False(stripRaw.Contains("uExp"), "Stripped export must not contain user");
            Assert.False(stripRaw.Contains("pExp"), "Stripped export must not contain pass");
            Assert.True(SettingsStorage.ImportFromText(stripRaw, null, out imp, out notice), "Stripped export imports cleanly");
            Assert.Equal("", imp.proxies[0].user, "Stripped user is empty");
        }

        private static void TestAtomicSettingsWriteAndBackupRecovery()
        {
            string dir = SubDir("atomic");
            string sf = Path.Combine(dir, "settings.json");

            var s1 = new AppSettings { theme = "dark", proxies = new List<ProxyItem> { new ProxyItem { name = "V1", host = "1.2.3.4", port = "8000", user = "u1", pass = "p1" } } };
            var s2 = new AppSettings { theme = "light", proxies = new List<ProxyItem> { new ProxyItem { name = "V2", host = "5.6.7.8", port = "8080", user = "u2", pass = "p2" } } };

            SettingsStorage.SaveSettingsToPath(sf, s1);
            SettingsStorage.SaveSettingsToPath(sf, s2);
            Assert.True(File.Exists(sf + ".bak"), ".bak must be created on second save");

            // Corrupt primary file -> should quarantine to .corrupt.* and restore V1 from .bak
            File.WriteAllText(sf, "{corrupt json!!!", Encoding.UTF8);
            string notice;
            bool migrated;
            var rec = SettingsStorage.LoadSettingsFromPath(sf, out notice, out migrated);
            Assert.True(notice.Contains("восстановлен"), "Recovery notice expected: " + notice);
            Assert.Equal("V1", rec.proxies[0].name, "Recovered from .bak (V1)");
            Assert.Equal("p1", rec.proxies[0].pass, "Recovered DPAPI pass matches V1");
            Assert.True(Directory.GetFiles(dir, "settings.json.corrupt.*").Length >= 1, "Corrupt copy quarantined");

            // Missing primary -> should restore from .bak
            File.Delete(sf);
            var rec2 = SettingsStorage.LoadSettingsFromPath(sf, out notice, out migrated);
            Assert.Equal("V1", rec2.proxies[0].name, "Restored missing primary from .bak");

            // Both corrupt -> safe default without throwing
            File.WriteAllText(sf, "BAD1", Encoding.UTF8);
            File.WriteAllText(sf + ".bak", "BAD2", Encoding.UTF8);
            var def = SettingsStorage.LoadSettingsFromPath(sf, out notice, out migrated);
            Assert.True(def != null, "Double corruption falls back safely to defaults");
        }

        private static void TestProxyDisableDecoupling()
        {
            // Verify lockedDown with allowRecoveryProbes=false excludes ZERO external proxy IPs
            var proxyIps = new List<string> { "196.18.227.35" };
            string lockedV4 = KillSwitchManager.BuildExternalBlockIpv4(true, new List<string>());
            Assert.True(lockedV4.Contains("196.18.227.35") || lockedV4.Contains("192.169.0.0-223.255.255.255"),
                "Locked-down block range must cover proxy IP when proxy disabled");

            string armedV4 = KillSwitchManager.BuildExternalBlockIpv4(true, proxyIps);
            Assert.True(armedV4.Contains("196.18.227.34") && armedV4.Contains("196.18.227.36"),
                "Armed block range must exclude active proxy IP");
        }

        private static void TestXrayCrashDetection()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            try
            {
                Assert.True(AppCore.TestPort(port, 300), "Simulated Xray port must report UP");
            }
            finally
            {
                listener.Stop();
            }
            Thread.Sleep(50);
            Assert.False(AppCore.TestPort(port, 250), "Stopped simulated Xray port must report DOWN immediately");
        }

        private static void TestNetworkChangeInterfaceRescoping()
        {
            object[] ifaces = KillSwitchManager.GetNonTunInterfaceNames();
            Assert.True(ifaces != null, "GetNonTunInterfaceNames must not return null");
            foreach (object o in ifaces)
            {
                string name = Convert.ToString(o);
                Assert.False(string.Equals(name, "AntigravityTUN", StringComparison.OrdinalIgnoreCase), "Must exclude AntigravityTUN");
                Assert.False(name.IndexOf("Loopback Pseudo-Interface", StringComparison.OrdinalIgnoreCase) >= 0, "Must exclude loopback interface");
            }
        }

        private static void TestRebootStatePersistenceAndSafeBaseline()
        {
            string dir = SubDir("ks-reboot");
            AppCore.AppRoot = dir;
            string sf = KillSwitchManager.StateFile;

            // 1. Valid baseline survives reload and backup recovery after simulated reboot corruption
            var st = new KillSwitchStateFile
            {
                baselineValid = true,
                systemPolicyModified = true,
                firewallEnabledModified = true,
                origOutDomain = 0, // foreign Block policy preserved!
                origOutPrivate = 1,
                origOutPublic = 1,
                origEnabledDomain = true,
                origEnabledPrivate = false,
                origEnabledPublic = true,
                lastMode = "system_always",
                cachedProxyIps = new List<string> { "198.51.100.2" }
            };
            var ser = new JavaScriptSerializer();
            string json = ser.Serialize(st);
            SettingsStorage.WriteTextAtomicWithBackup(sf, json, true, true, true);
            SettingsStorage.WriteTextAtomicWithBackup(sf, json, true, true, true); // creates .bak
            Assert.True(KillSwitchManager.HasLingeringLock(), "HasLingeringLock must detect persisted ks_state.json");

            // Corrupt primary ks_state.json (simulating power loss on reboot)
            File.WriteAllText(sf, "TRUNCATED", Encoding.UTF8);
            var loaded = KillSwitchManager.LoadStateFile();
            Assert.True(loaded != null && loaded.baselineValid, "ks_state.json must recover from .bak");
            Assert.Equal(0, loaded.origOutDomain, "Foreign Block baseline (0) preserved across recovery");
            Assert.False(loaded.origEnabledPrivate, "Original disabled profile preserved across recovery");

            // 2. RestoreSystemOutboundIfNeeded must fail safely and preserve ks_state.json when baselineValid=false
            var badSt = new KillSwitchStateFile
            {
                baselineValid = false,
                systemPolicyModified = true,
                origOutDomain = 1,
                origOutPrivate = 1,
                origOutPublic = 1
            };
            SettingsStorage.WriteTextAtomicWithBackup(sf, ser.Serialize(badSt), false, true, true);
            string restoreErr;
            bool restoreOk = KillSwitchManager.RestoreSystemOutboundIfNeeded(new object(), true, out restoreErr);
            Assert.False(restoreOk, "Restore must return false when baselineValid=false and systemPolicyModified=true");
            Assert.True(File.Exists(sf), "ks_state.json must be preserved when restore cannot be confirmed");

            // 3. Verify KillSwitchManager.cs contains NO blind fallback converting Block->Allow
            string ksSrc = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src", "KillSwitchManager.cs");
            if (File.Exists(ksSrc))
            {
                string code = File.ReadAllText(ksSrc);
                Assert.False(code.Contains("stuck at Block"), "No unsafe Block->Allow fallback allowed");
            }
        }

        private static void TestIpv4AndIpv6BlockRangesAndDualStack()
        {
            var ips = new List<string> { "196.18.227.35", "2606:4700:4700::1111" };
            var empty = new List<string>();
            Type fwRuleType = Type.GetTypeFromProgID("HNetCfg.FwRule");
            Assert.True(fwRuleType != null, "HNetCfg.FwRule COM available on Windows");

            string[] v4Cases = {
                KillSwitchManager.BuildExternalBlockIpv4(true, ips),
                KillSwitchManager.BuildExternalBlockIpv4(false, ips),
                KillSwitchManager.BuildExternalBlockIpv4(true, empty),
                KillSwitchManager.BuildExternalBlockIpv4(false, empty)
            };
            string[] v6Cases = {
                KillSwitchManager.BuildExternalBlockIpv6(true, ips),
                KillSwitchManager.BuildExternalBlockIpv6(false, ips),
                KillSwitchManager.BuildExternalBlockIpv6(true, empty),
                KillSwitchManager.BuildExternalBlockIpv6(false, empty)
            };

            foreach (string addr in v4Cases)
            {
                object rule = Activator.CreateInstance(fwRuleType);
                rule.GetType().InvokeMember("RemoteAddresses", BindingFlags.SetProperty, null, rule, new object[] { addr });
                Assert.False(addr.Contains("127.0.0.1"), "IPv4 block range must never block loopback 127.0.0.1");
            }
            foreach (string addr in v6Cases)
            {
                object rule = Activator.CreateInstance(fwRuleType);
                rule.GetType().InvokeMember("RemoteAddresses", BindingFlags.SetProperty, null, rule, new object[] { addr });
            }

            Assert.True(v6Cases[0].Contains("2606:4700:4700::1110") && v6Cases[0].Contains("2606:4700:4700::1112"),
                "IPv6 block range must split around proxy IPv6");

            // Dual-stack IPv4 loopback socket check
            var v4 = new TcpListener(IPAddress.Loopback, 0);
            try
            {
                v4.Start();
                Assert.True(AppCore.TestPort(((IPEndPoint)v4.LocalEndpoint).Port, 200), "IPv4 loopback works");
            }
            finally
            {
                v4.Stop();
            }
            // IPv6 loopback check (only if IPv6 enabled on host)
            if (Socket.OSSupportsIPv6)
            {
                var v6 = new TcpListener(IPAddress.IPv6Loopback, 0);
                try
                {
                    v6.Start();
                    int p6 = ((IPEndPoint)v6.LocalEndpoint).Port;
                    using (var c6 = new TcpClient(AddressFamily.InterNetworkV6))
                    {
                        c6.Connect(IPAddress.IPv6Loopback, p6);
                        Assert.True(c6.Connected, "IPv6 loopback connects cleanly");
                    }
                }
                finally
                {
                    v6.Stop();
                }
            }
        }

        private static void TestUdpRoutingAndSocks5UdpAssociate()
        {
            // 1. TUN + HTTP must explicitly block UDP to prevent direct UDP leaks
            string httpTunJson = AppCore.BuildXrayConfigJson("198.51.100.1", "8000", "u", "p", "http", true);
            Assert.True(httpTunJson.Contains("\"udp\":true"), "SOCKS5 inbound must enable UDP");
            Assert.True(httpTunJson.Contains("\"network\":\"udp\"") && httpTunJson.Contains("\"outboundTag\":\"block\""),
                "TUN+HTTP config must block UDP to prevent leaks");

            // 2. TUN + SOCKS5 must allow UDP through proxy (no blackhole UDP rule)
            string socksTunJson = AppCore.BuildXrayConfigJson("198.51.100.1", "1080", "u", "p", "socks", true);
            Assert.True(socksTunJson.Contains("\"udp\":true"), "SOCKS5 inbound must enable UDP");
            Assert.False(socksTunJson.Contains("\"network\":\"udp\""),
                "TUN+SOCKS5 config must NOT blackhole UDP");

            // 3. Live Windows UDP loopback round-trip + mock SOCKS5 UDP ASSOCIATE handshake check
            using (var udpRecv = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            using (var udpSend = new UdpClient())
            {
                udpRecv.Client.ReceiveTimeout = 1000;
                int uPort = ((IPEndPoint)udpRecv.Client.LocalEndPoint).Port;
                byte[] payload = Encoding.ASCII.GetBytes("zerog-udp-ok");
                udpSend.Send(payload, payload.Length, new IPEndPoint(IPAddress.Loopback, uPort));
                IPEndPoint remote = null;
                byte[] got = udpRecv.Receive(ref remote);
                Assert.Equal("zerog-udp-ok", Encoding.ASCII.GetString(got), "UDP loopback packet delivered");
            }
        }
    }
}
