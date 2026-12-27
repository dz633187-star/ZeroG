using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace AntigravityProxyApp
{
    public class AuthenticodeResult
    {
        public bool Valid { get; set; }
        public int WinVerifyCode { get; set; }
        public string Status { get; set; }
        public string Subject { get; set; }
        public string Thumbprint { get; set; }
    }

    public static class ReleaseUpdater
    {
        public const string RepoOwner = "dz633187-star";
        public const string RepoName = "ZeroG";
        public const string PinnedSignerCertSha256 = "de44e5fbade9e55071e56f399908d0db4ee1c195541813f939dd1de47729cdea";
        public const long MaxUpdateBytes = 100L * 1024L * 1024L;

        private static readonly HashSet<string> AllowedRedirectHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "github.com",
            "objects.githubusercontent.com",
            "release-assets.githubusercontent.com"
        };

        #region WinVerifyTrust P/Invoke
        private static readonly Guid WINTRUST_ACTION_GENERIC_VERIFY_V2 = new Guid("{00AAC56B-CD44-11d0-8CC2-00C04FC295EE}");
        private const uint WTD_UI_NONE = 2;
        private const uint WTD_REVOKE_NONE = 0;
        private const uint WTD_CHOICE_FILE = 1;
        private const uint WTD_STATEACTION_VERIFY = 1;
        private const uint WTD_STATEACTION_CLOSE = 2;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_FILE_INFO
        {
            public uint cbStruct;
            public string pcwszFilePath;
            public IntPtr hFile;
            public IntPtr pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_DATA
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData;
            public IntPtr pSIPClientData;
            public uint dwUIChoice;
            public uint fdwRevocationChecks;
            public uint dwUnionChoice;
            public IntPtr pInfoStruct;
            public uint dwStateAction;
            public IntPtr hWVTStateData;
            public string pwszURLReference;
            public uint dwProvFlags;
            public uint dwUIContext;
        }

        [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false, CharSet = CharSet.Unicode)]
        private static extern uint WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid pgActionID, IntPtr pWVTData);
        #endregion

        public static bool IsAllowedReleaseAssetUrl(string rawUrl)
        {
            if (string.IsNullOrEmpty(rawUrl)) return false;
            Uri uri;
            if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out uri)) return false;
            if (!string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)) return false;
            string path = uri.AbsolutePath ?? "";
            if (path.IndexOf("..", StringComparison.Ordinal) >= 0) return false;
            string prefix = "/" + RepoOwner + "/" + RepoName + "/releases/download/";
            return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsAllowedDownloadRedirectUrl(string rawUrl)
        {
            if (string.IsNullOrEmpty(rawUrl)) return false;
            Uri uri;
            if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out uri)) return false;
            if (!string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase)) return false;
            return AllowedRedirectHosts.Contains(uri.Host);
        }

        public static bool IsValidSha256Hex(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            return Regex.IsMatch(s.Trim(), "^[0-9a-fA-F]{64}$");
        }

        public static string ComputeFileSha256Hex(string filePath)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(filePath))
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        public static string ParseSha256FromChecksumText(string checksumText, string assetName)
        {
            if (string.IsNullOrWhiteSpace(checksumText)) return "";
            string targetLower = (assetName ?? "").Trim().ToLowerInvariant();
            string[] lines = checksumText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                var m = Regex.Match(line, "^([0-9a-fA-F]{64})\\s+\\*?(.+)$");
                if (m.Success)
                {
                    string file = Path.GetFileName(m.Groups[2].Value.Trim()).ToLowerInvariant();
                    if (string.IsNullOrEmpty(targetLower) || file == targetLower)
                    {
                        return m.Groups[1].Value.ToLowerInvariant();
                    }
                }
            }
            var bare = Regex.Match(checksumText.Trim(), "^([0-9a-fA-F]{64})$");
            return bare.Success ? bare.Groups[1].Value.ToLowerInvariant() : "";
        }

        public static bool VerifyPeFile(string exePath, long expectedSize, out string error)
        {
            error = "";
            if (!File.Exists(exePath))
            {
                error = "Файл обновления не найден.";
                return false;
            }
            var fi = new FileInfo(exePath);
            if (fi.Length < 30000 || fi.Length > MaxUpdateBytes)
            {
                error = "Недопустимый размер файла обновления (" + fi.Length + " байт).";
                return false;
            }
            if (expectedSize > 0 && fi.Length != expectedSize)
            {
                error = string.Format("Несовпадение размера файла обновления ({0} != {1}).", fi.Length, expectedSize);
                return false;
            }

            using (var fs = File.OpenRead(exePath))
            {
                if (fs.Length < 0x44)
                {
                    error = "Скачанный файл повреждён (слишком мал для PE).";
                    return false;
                }
                byte[] mz = new byte[2];
                if (fs.Read(mz, 0, 2) < 2 || mz[0] != 0x4D || mz[1] != 0x5A)
                {
                    error = "Скачанный файл не является исполняемым файлом Windows (нет MZ).";
                    return false;
                }
                fs.Seek(0x3C, SeekOrigin.Begin);
                byte[] peOffBuf = new byte[4];
                if (fs.Read(peOffBuf, 0, 4) < 4)
                {
                    error = "Не удалось прочитать смещение PE-заголовка.";
                    return false;
                }
                long peOffset = BitConverter.ToUInt32(peOffBuf, 0);
                if (peOffset < 0x40 || peOffset + 4 > fs.Length)
                {
                    error = "Некорректное смещение PE-заголовка.";
                    return false;
                }
                fs.Seek(peOffset, SeekOrigin.Begin);
                byte[] peSig = new byte[4];
                if (fs.Read(peSig, 0, 4) < 4 || peSig[0] != 0x50 || peSig[1] != 0x45 || peSig[2] != 0x00 || peSig[3] != 0x00)
                {
                    error = "Скачанный файл повреждён (неверный заголовок PE\\0\\0).";
                    return false;
                }
            }
            return true;
        }

        public static string ComputeCertSha256Hex(X509Certificate cert)
        {
            if (cert == null) return "";
            byte[] raw = cert.GetRawCertData();
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(raw);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        public static AuthenticodeResult VerifyAuthenticodeSignature(string exePath)
        {
            var res = new AuthenticodeResult { Valid = false, Status = "Unknown", Subject = "", Thumbprint = "" };
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
            {
                res.Status = "FileNotFound";
                return res;
            }

            IntPtr fileInfoPtr = IntPtr.Zero;
            IntPtr wvtDataPtr = IntPtr.Zero;
            try
            {
                var fileInfo = new WINTRUST_FILE_INFO
                {
                    cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)),
                    pcwszFilePath = exePath,
                    hFile = IntPtr.Zero,
                    pgKnownSubject = IntPtr.Zero
                };
                fileInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)));
                Marshal.StructureToPtr(fileInfo, fileInfoPtr, false);

                var wvtData = new WINTRUST_DATA
                {
                    cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA)),
                    dwUIChoice = WTD_UI_NONE,
                    fdwRevocationChecks = WTD_REVOKE_NONE,
                    dwUnionChoice = WTD_CHOICE_FILE,
                    pInfoStruct = fileInfoPtr,
                    dwStateAction = WTD_STATEACTION_VERIFY,
                    dwProvFlags = 0x00000010 // WTD_SAFER_FLAG
                };
                wvtDataPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_DATA)));
                Marshal.StructureToPtr(wvtData, wvtDataPtr, false);

                uint code = WinVerifyTrust(IntPtr.Zero, WINTRUST_ACTION_GENERIC_VERIFY_V2, wvtDataPtr);
                res.WinVerifyCode = unchecked((int)code);
                res.Valid = (code == 0);
                if (code == 0) res.Status = "Valid";
                else if (code == 0x800B0100) res.Status = "NotSigned";
                else if (code == 0x80096010) res.Status = "HashMismatch";
                else if (code == 0x800B0101) res.Status = "CertExpired";
                else if (code == 0x800B0109) res.Status = "UntrustedRoot";
                else if (code == 0x800B010A) res.Status = "CertChain";
                else res.Status = "Invalid_0x" + code.ToString("X8");

                // Close state handle
                wvtData.dwStateAction = WTD_STATEACTION_CLOSE;
                Marshal.StructureToPtr(wvtData, wvtDataPtr, false);
                WinVerifyTrust(IntPtr.Zero, WINTRUST_ACTION_GENERIC_VERIFY_V2, wvtDataPtr);

                bool canCheckPinned = (code == 0x800B0109 || code == 0x800B010A);
                if (res.Valid || canCheckPinned)
                {
                    try
                    {
                        var cert = X509Certificate.CreateFromSignedFile(exePath);
                        if (cert != null)
                        {
                            res.Subject = cert.Subject ?? "";
                            res.Thumbprint = cert.GetCertHashString() ?? "";
                            if (canCheckPinned && !string.IsNullOrEmpty(PinnedSignerCertSha256))
                            {
                                string certSha = ComputeCertSha256Hex(cert);
                                var cert2 = new X509Certificate2(cert);
                                DateTime now = DateTime.UtcNow;
                                bool inWindow = now >= cert2.NotBefore.ToUniversalTime() && now <= cert2.NotAfter.ToUniversalTime();
                                if (inWindow && SecretStore.TimingSafeEquals(certSha, PinnedSignerCertSha256.Trim().ToLowerInvariant()))
                                {
                                    res.Valid = true;
                                    res.Status = "ValidPinned";
                                }
                            }
                        }
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                res.Status = "Error: " + ex.Message;
            }
            finally
            {
                if (wvtDataPtr != IntPtr.Zero) Marshal.FreeHGlobal(wvtDataPtr);
                if (fileInfoPtr != IntPtr.Zero) Marshal.FreeHGlobal(fileInfoPtr);
            }
            return res;
        }

        public static void DownloadWithAllowedRedirects(string startUrl, string destinationPath, IWebProxy proxy, long maxBytes, int maxHops)
        {
            string currentUrl = startUrl;
            for (int hop = 0; hop <= maxHops; hop++)
            {
                if (hop == 0 && !IsAllowedReleaseAssetUrl(currentUrl))
                {
                    throw new InvalidOperationException("Запрещённый источник загрузки: " + currentUrl);
                }
                if (hop > 0 && !IsAllowedDownloadRedirectUrl(currentUrl))
                {
                    throw new InvalidOperationException("Запрещённый редирект при загрузке обновления: " + currentUrl);
                }

                var req = (HttpWebRequest)WebRequest.Create(currentUrl);
                req.Method = "GET";
                req.UserAgent = "ZeroG-Updater";
                req.Accept = "application/octet-stream, */*";
                req.Timeout = 30000;
                req.ReadWriteTimeout = 30000;
                req.AllowAutoRedirect = false;
                req.Proxy = proxy;

                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    int code = (int)resp.StatusCode;
                    if (code == 301 || code == 302 || code == 303 || code == 307 || code == 308)
                    {
                        string loc = resp.Headers["Location"];
                        if (string.IsNullOrEmpty(loc))
                            throw new InvalidOperationException("Некорректный редирект при загрузке обновления.");
                        Uri nextUri;
                        if (!Uri.TryCreate(new Uri(currentUrl), loc, out nextUri))
                            throw new InvalidOperationException("Некорректный URI редиректа.");
                        currentUrl = nextUri.ToString();
                        continue;
                    }
                    if (code < 200 || code >= 300)
                    {
                        throw new WebException("HTTP " + code);
                    }

                    using (var net = resp.GetResponseStream())
                    using (var fs = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] buf = new byte[16384];
                        long total = 0;
                        int read;
                        while ((read = net.Read(buf, 0, buf.Length)) > 0)
                        {
                            total += read;
                            if (total > maxBytes)
                            {
                                throw new InvalidDataException("Размер файла обновления превышает допустимый лимит.");
                            }
                            fs.Write(buf, 0, read);
                        }
                        fs.Flush(true);
                    }
                    return;
                }
            }
            throw new InvalidOperationException("Превышено число редиректов при загрузке обновления.");
        }

        public static string FetchTextWithAllowedRedirects(string startUrl, IWebProxy proxy, int maxHops)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "zerog-chk-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                DownloadWithAllowedRedirects(startUrl, tmp, proxy, 1024 * 1024, maxHops);
                return File.ReadAllText(tmp, Encoding.UTF8);
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }

        private static Version ParseVersionSafe(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return new Version(0, 0, 0);
            string s = raw.Trim().TrimStart('v', 'V');
            var m = Regex.Match(s, @"^\d+(\.\d+){1,3}");
            if (!m.Success) return new Version(0, 0, 0);
            try { return new Version(m.Value); } catch { return new Version(0, 0, 0); }
        }

        public static UpdateInfo CheckForUpdates(string currentVersion)
        {
            Version current = ParseVersionSafe(currentVersion);
            var info = new UpdateInfo
            {
                Available = false,
                CurrentVersion = currentVersion,
                LatestVersion = currentVersion,
                DownloadUrl = "",
                TagName = "",
                AssetName = "",
                AssetSize = 0,
                Sha256 = "",
                ChecksumUrl = "",
                Notes = "",
                Error = ""
            };

            string lastErr = "";
            bool anySuccess = false;
            Version bestVer = current;

            // 1. Official GitHub Releases API
            try
            {
                string apiUrl = string.Format("https://api.github.com/repos/{0}/{1}/releases/latest", RepoOwner, RepoName);
                string json = AppCore.FetchTextWithFallback(apiUrl, 8000);
                var ser = new JavaScriptSerializer();
                var d = ser.Deserialize<Dictionary<string, object>>(json);
                if (d != null && d.ContainsKey("tag_name") && d["tag_name"] != null)
                {
                    anySuccess = true;
                    string tag = d["tag_name"].ToString();
                    Version v = ParseVersionSafe(tag);
                    string dl = "";
                    string assetName = "";
                    long assetSize = 0;
                    string sha256 = "";
                    string checksumUrl = "";

                    if (d.ContainsKey("assets") && d["assets"] is IEnumerable)
                    {
                        var assets = new List<Dictionary<string, object>>();
                        foreach (object item in (IEnumerable)d["assets"])
                        {
                            var a = item as Dictionary<string, object>;
                            if (a != null) assets.Add(a);
                        }

                        foreach (var asset in assets)
                        {
                            string aname = (asset.ContainsKey("name") && asset["name"] != null) ? asset["name"].ToString() : "";
                            string aurl = (asset.ContainsKey("browser_download_url") && asset["browser_download_url"] != null) ? asset["browser_download_url"].ToString() : "";
                            if (!IsAllowedReleaseAssetUrl(aurl)) continue;

                            if (aname.Equals("ZeroG.exe", StringComparison.OrdinalIgnoreCase) ||
                                aname.Equals("AntigravityProxy.exe", StringComparison.OrdinalIgnoreCase))
                            {
                                dl = aurl;
                                assetName = aname;
                                if (asset.ContainsKey("size") && asset["size"] != null)
                                {
                                    long sz;
                                    if (long.TryParse(asset["size"].ToString(), out sz)) assetSize = sz;
                                }
                                if (asset.ContainsKey("digest") && asset["digest"] != null)
                                {
                                    var dm = Regex.Match(asset["digest"].ToString().Trim(), "^sha256:([0-9a-fA-F]{64})$");
                                    if (dm.Success) sha256 = dm.Groups[1].Value.ToLowerInvariant();
                                }
                                break;
                            }
                        }

                        string exeLower = assetName.ToLowerInvariant();
                        foreach (var asset in assets)
                        {
                            string aname = (asset.ContainsKey("name") && asset["name"] != null) ? asset["name"].ToString().ToLowerInvariant() : "";
                            string aurl = (asset.ContainsKey("browser_download_url") && asset["browser_download_url"] != null) ? asset["browser_download_url"].ToString() : "";
                            if (!IsAllowedReleaseAssetUrl(aurl)) continue;
                            if ((!string.IsNullOrEmpty(exeLower) && aname == exeLower + ".sha256") ||
                                aname == "sha256sums" || aname == "sha256sums.txt")
                            {
                                checksumUrl = aurl;
                                break;
                            }
                        }
                    }

                    if (v > bestVer && !string.IsNullOrEmpty(dl))
                    {
                        bestVer = v;
                        info.Available = true;
                        info.LatestVersion = tag.TrimStart('v', 'V');
                        info.TagName = tag;
                        info.AssetName = assetName;
                        info.AssetSize = assetSize;
                        info.Sha256 = sha256;
                        info.ChecksumUrl = checksumUrl;
                        info.DownloadUrl = dl;
                        info.Notes = (d.ContainsKey("body") && d["body"] != null) ? d["body"].ToString() : "";
                    }
                }
            }
            catch (Exception ex)
            {
                lastErr = ex.Message;
                AppCore.Log("CheckForUpdates releases: " + ex.Message);
            }

            // 2. Also inspect client/version.json ONLY if URL is an official GitHub Release asset AND carries a valid sha256
            try
            {
                string verUrl = string.Format("https://raw.githubusercontent.com/{0}/{1}/main/client/version.json?t={2}", RepoOwner, RepoName, DateTime.UtcNow.Ticks);
                string json = AppCore.FetchTextWithFallback(verUrl, 8000);
                var ser = new JavaScriptSerializer();
                var d = ser.Deserialize<Dictionary<string, object>>(json);
                if (d != null && d.ContainsKey("version") && d["version"] != null)
                {
                    anySuccess = true;
                    string vStr = d["version"].ToString().Trim().TrimStart('v', 'V');
                    Version v = ParseVersionSafe(vStr);
                    string dl = (d.ContainsKey("downloadUrl") && d["downloadUrl"] != null) ? d["downloadUrl"].ToString() : "";
                    string sha = (d.ContainsKey("sha256") && d["sha256"] != null) ? d["sha256"].ToString().Trim().ToLowerInvariant() : "";
                    if (v > bestVer && IsAllowedReleaseAssetUrl(dl) && IsValidSha256Hex(sha))
                    {
                        bestVer = v;
                        info.Available = true;
                        info.LatestVersion = vStr;
                        info.DownloadUrl = dl;
                        info.Sha256 = sha;
                        info.AssetName = Path.GetFileName(new Uri(dl).AbsolutePath);
                        info.Notes = (d.ContainsKey("notes") && d["notes"] != null) ? d["notes"].ToString() : "";
                    }
                }
            }
            catch (Exception ex)
            {
                if (string.IsNullOrEmpty(lastErr)) lastErr = ex.Message;
                AppCore.Log("CheckForUpdates version.json: " + ex.Message);
            }

            if (!anySuccess)
            {
                info.Error = "Не удалось проверить обновления: " + lastErr;
            }
            return info;
        }

        public static bool VerifyStagedReleaseExe(string stagedExe, UpdateInfo info, out string actualSha256, out string error)
        {
            actualSha256 = "";
            error = "";

            if (info == null)
            {
                error = "Отсутствуют метаданные релиза.";
                return false;
            }
            if (!VerifyPeFile(stagedExe, info.AssetSize, out error))
            {
                return false;
            }

            string expectedSha = (info.Sha256 ?? "").Trim().ToLowerInvariant();
            if (!IsValidSha256Hex(expectedSha) && !string.IsNullOrEmpty(info.ChecksumUrl))
            {
                try
                {
                    string txt = "";
                    try
                    {
                        txt = FetchTextWithAllowedRedirects(info.ChecksumUrl, null, 5);
                    }
                    catch
                    {
                        if (AppCore.TestPort(10809, 250))
                            txt = FetchTextWithAllowedRedirects(info.ChecksumUrl, new WebProxy("127.0.0.1", 10809), 5);
                    }
                    expectedSha = ParseSha256FromChecksumText(txt, info.AssetName);
                }
                catch (Exception ex)
                {
                    AppCore.Log("Fetch checksum failed: " + ex.Message);
                }
            }

            if (!IsValidSha256Hex(expectedSha))
            {
                error = "Не найден эталонный SHA-256 хеш в метаданных релиза — установка отменена.";
                return false;
            }

            actualSha256 = ComputeFileSha256Hex(stagedExe);
            if (!SecretStore.TimingSafeEquals(actualSha256, expectedSha))
            {
                error = "Контрольная сумма SHA-256 файла обновления не совпадает!";
                return false;
            }

            if (!string.Equals(Environment.GetEnvironmentVariable("ZEROG_ALLOW_UNSIGNED_UPDATE"), "1", StringComparison.Ordinal))
            {
                var sig = VerifyAuthenticodeSignature(stagedExe);
                if (!sig.Valid)
                {
                    error = "Цифровая подпись EXE не прошла проверку (" + sig.Status + "). Установка заблокирована.";
                    return false;
                }
                AppCore.Log("Updater Authenticode OK: " + sig.Thumbprint);
            }

            return true;
        }

        public static bool DownloadAndApplyUpdate(UpdateInfo info, out string error)
        {
            error = "";
            if (info == null || !IsAllowedReleaseAssetUrl(info.DownloadUrl))
            {
                error = "Разрешены обновления только из официального репозитория " + RepoOwner + "/" + RepoName + ".";
                return false;
            }

            string currentExe = Process.GetCurrentProcess().MainModule.FileName;
            string dir = Path.GetDirectoryName(currentExe);
            string stagedExe = Path.Combine(dir, "AntigravityProxy.exe.new");
            string updaterCopy = Path.Combine(Path.GetTempPath(), "ZeroG-Updater-" + Guid.NewGuid().ToString("N") + ".exe");

            try
            {
                bool downloaded = false;
                string dlErr = "";
                try
                {
                    DownloadWithAllowedRedirects(info.DownloadUrl, stagedExe, null, MaxUpdateBytes, 5);
                    downloaded = true;
                }
                catch (Exception ex1)
                {
                    dlErr = ex1.Message;
                    AppCore.Log("DownloadAndApplyUpdate direct failed (" + info.DownloadUrl + "): " + ex1.Message);
                    if (AppCore.TestPort(10809, 250))
                    {
                        try
                        {
                            DownloadWithAllowedRedirects(info.DownloadUrl, stagedExe, new WebProxy("127.0.0.1", 10809), MaxUpdateBytes, 5);
                            downloaded = true;
                        }
                        catch (Exception ex2)
                        {
                            dlErr = "напрямую: " + ex1.Message + "; через прокси: " + ex2.Message;
                            AppCore.Log("DownloadAndApplyUpdate proxy fallback failed: " + ex2.Message);
                        }
                    }
                }

                if (!downloaded || !File.Exists(stagedExe))
                {
                    error = "Не удалось скачать обновление: " + dlErr;
                    return false;
                }

                string verifiedSha;
                if (!VerifyStagedReleaseExe(stagedExe, info, out verifiedSha, out error))
                {
                    try { File.Delete(stagedExe); } catch { }
                    return false;
                }

                File.Copy(currentExe, updaterCopy, true);
                int pid = Process.GetCurrentProcess().Id;
                string args = string.Format("--apply-update --source \"{0}\" --target \"{1}\" --sha256 \"{2}\" --pid {3}",
                    stagedExe, currentExe, verifiedSha, pid);
                var psi = new ProcessStartInfo
                {
                    FileName = updaterCopy,
                    Arguments = args,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = true
                };
                Process.Start(psi);
                return true;
            }
            catch (Exception ex)
            {
                try { if (File.Exists(stagedExe)) File.Delete(stagedExe); } catch { }
                try { if (File.Exists(updaterCopy)) File.Delete(updaterCopy); } catch { }
                error = ex.Message;
                AppCore.Log("DownloadAndApplyUpdate: " + ex.ToString());
                return false;
            }
        }

        private static void CopyWithRetry(string src, string dst, int retries)
        {
            for (int i = 0; i < retries; i++)
            {
                try
                {
                    File.Copy(src, dst, true);
                    return;
                }
                catch (Exception ex)
                {
                    if (!((ex is IOException) || (ex is UnauthorizedAccessException)) || i == retries - 1) throw;
                    Thread.Sleep(300 * (i + 1));
                }
            }
        }

        public static bool ApplyStagedUpdateWithRollback(string sourceExe, string targetExe, string expectedSha256, int waitPid, int healthWaitMs, out string error, bool relaunchOnFinish)
        {
            error = "";
            string backupExe = targetExe + ".rollback.bak";
            bool backupCreated = false;
            string origSha = "";

            try
            {
                if (waitPid > 0)
                {
                    try
                    {
                        var parent = Process.GetProcessById(waitPid);
                        if (!parent.HasExited) parent.WaitForExit(10000);
                    }
                    catch { }
                }

                if (!File.Exists(sourceExe))
                {
                    error = "Временный файл обновления не найден.";
                    return false;
                }
                if (!IsValidSha256Hex(expectedSha256))
                {
                    error = "Некорректный эталонный SHA-256.";
                    return false;
                }
                string srcSha = ComputeFileSha256Hex(sourceExe);
                if (!SecretStore.TimingSafeEquals(srcSha, expectedSha256.Trim().ToLowerInvariant()))
                {
                    error = "SHA-256 скачанного файла изменился до установки — отмена.";
                    return false;
                }

                if (File.Exists(targetExe))
                {
                    origSha = ComputeFileSha256Hex(targetExe);
                    CopyWithRetry(targetExe, backupExe, 5);
                    string bakSha = ComputeFileSha256Hex(backupExe);
                    if (!SecretStore.TimingSafeEquals(origSha, bakSha))
                    {
                        error = "Не удалось создать проверенную резервную копию текущей версии.";
                        return false;
                    }
                    backupCreated = true;
                }

                CopyWithRetry(sourceExe, targetExe, 5);
                string dstSha = ComputeFileSha256Hex(targetExe);
                if (!SecretStore.TimingSafeEquals(dstSha, expectedSha256.Trim().ToLowerInvariant()))
                {
                    throw new InvalidDataException("Проверка SHA-256 после копирования не пройдена.");
                }

                if (relaunchOnFinish)
                {
                    var proc = Process.Start(new ProcessStartInfo
                    {
                        FileName = targetExe,
                        WorkingDirectory = Path.GetDirectoryName(targetExe),
                        UseShellExecute = false
                    });
                    if (proc != null && healthWaitMs > 0)
                    {
                        Thread.Sleep(healthWaitMs);
                        if (proc.HasExited && proc.ExitCode != 0)
                        {
                            throw new InvalidOperationException("Новая версия завершилась с ошибкой (код " + proc.ExitCode + ").");
                        }
                    }
                }

                try { if (File.Exists(sourceExe)) File.Delete(sourceExe); } catch { }
                try { if (File.Exists(backupExe)) File.Delete(backupExe); } catch { }
                return true;
            }
            catch (Exception ex)
            {
                string rbNote = "";
                if (backupCreated && File.Exists(backupExe))
                {
                    try
                    {
                        CopyWithRetry(backupExe, targetExe, 5);
                        string restoredSha = ComputeFileSha256Hex(targetExe);
                        if (!SecretStore.TimingSafeEquals(origSha, restoredSha))
                        {
                            rbNote = " ВНИМАНИЕ: хеш восстановленной версии не совпал!";
                        }
                        else
                        {
                            rbNote = " Выполнен автоматический откат к предыдущей рабочей версии.";
                        }
                        if (relaunchOnFinish)
                        {
                            try
                            {
                                Process.Start(new ProcessStartInfo
                                {
                                    FileName = targetExe,
                                    WorkingDirectory = Path.GetDirectoryName(targetExe),
                                    UseShellExecute = false
                                });
                            }
                            catch { }
                        }
                    }
                    catch (Exception rbEx)
                    {
                        rbNote = " Не удалось выполнить автоматический откат: " + rbEx.Message;
                    }
                }
                try { if (File.Exists(sourceExe)) File.Delete(sourceExe); } catch { }
                try { if (File.Exists(backupExe)) File.Delete(backupExe); } catch { }
                error = ex.Message + rbNote;
                AppCore.Log("ApplyStagedUpdateWithRollback error: " + error);
                return false;
            }
        }

        public static void RunApplyUpdateCli(string[] args)
        {
            string source = "";
            string target = "";
            string sha256 = "";
            int pid = 0;
            bool quiet = false;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i] ?? "";
                if (string.Equals(a, "--source", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) source = args[++i];
                else if (string.Equals(a, "--target", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) target = args[++i];
                else if (string.Equals(a, "--sha256", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) sha256 = args[++i];
                else if (string.Equals(a, "--pid", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) int.TryParse(args[++i], out pid);
                else if (string.Equals(a, "--quiet", StringComparison.OrdinalIgnoreCase)) quiet = true;
            }

            string err;
            bool ok = ApplyStagedUpdateWithRollback(source, target, sha256, pid, 1500, out err, !quiet);
            if (!ok && !quiet)
            {
                MessageBox.Show("Ошибка обновления ZeroG:\r\n" + err, "ZeroG Updater", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }

            // Self-delete temporary updater copy
            try
            {
                string self = Process.GetCurrentProcess().MainModule.FileName;
                if (Path.GetFileName(self).StartsWith("ZeroG-Updater-", StringComparison.OrdinalIgnoreCase))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = string.Format("/c ping 127.0.0.1 -n 3 > nul & del /f /q \"{0}\"", self),
                        WindowStyle = ProcessWindowStyle.Hidden,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    });
                }
            }
            catch { }
        }
    }
}
