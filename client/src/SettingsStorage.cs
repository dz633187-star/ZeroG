using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace AntigravityProxyApp
{
    public static class SettingsStorage
    {
        private static readonly object _ioLock = new object();

        public static string GetBackupPath(string filePath)
        {
            return filePath + ".bak";
        }

        public static bool IsValidJsonObject(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            try
            {
                var ser = new JavaScriptSerializer();
                var obj = ser.DeserializeObject(text);
                return obj is Dictionary<string, object>;
            }
            catch { return false; }
        }

        private static void ReplaceWithRetry(string tmpPath, string dstPath, int retries)
        {
            for (int attempt = 0; attempt < retries; attempt++)
            {
                try
                {
                    if (File.Exists(dstPath))
                    {
                        File.Replace(tmpPath, dstPath, null, true);
                    }
                    else
                    {
                        File.Move(tmpPath, dstPath);
                    }
                    return;
                }
                catch (Exception ex)
                {
                    bool retryable = (ex is IOException) || (ex is UnauthorizedAccessException);
                    if (!retryable || attempt == retries - 1) throw;
                    Thread.Sleep(20 * (attempt + 1));
                }
            }
        }

        public static void WriteBytesAtomic(string filePath, byte[] data, bool createBackup, bool restrictAcl)
        {
            lock (_ioLock)
            {
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

                int pid = Process.GetCurrentProcess().Id;
                string rand = Guid.NewGuid().ToString("N").Substring(0, 8);
                string tmpPath = filePath + ".tmp-" + pid + "-" + rand;

                if (createBackup && File.Exists(filePath))
                {
                    try
                    {
                        byte[] prev = File.ReadAllBytes(filePath);
                        if (prev.Length > 0)
                        {
                            string bakFile = GetBackupPath(filePath);
                            string bakTmp = bakFile + ".tmp-" + pid + "-" + rand;
                            using (var bfs = new FileStream(bakTmp, FileMode.Create, FileAccess.Write, FileShare.None))
                            {
                                bfs.Write(prev, 0, prev.Length);
                                bfs.Flush(true);
                            }
                            if (restrictAcl) SecretStore.RestrictFileToCurrentUser(bakTmp);
                            ReplaceWithRetry(bakTmp, bakFile, 5);
                            if (restrictAcl) SecretStore.RestrictFileToCurrentUser(bakFile);
                        }
                    }
                    catch (Exception ex)
                    {
                        AppCore.Log("Backup update failed (" + Path.GetFileName(filePath) + "): " + ex.Message);
                    }
                }

                try
                {
                    using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        if (data != null && data.Length > 0)
                            fs.Write(data, 0, data.Length);
                        fs.Flush(true);
                    }
                    if (restrictAcl) SecretStore.RestrictFileToCurrentUser(tmpPath);
                    ReplaceWithRetry(tmpPath, filePath, 5);
                    if (restrictAcl) SecretStore.RestrictFileToCurrentUser(filePath);
                }
                catch
                {
                    try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                    throw;
                }
            }
        }

        public static void WriteTextAtomicWithBackup(string filePath, string content, bool createBackup, bool validateJsonBackup, bool restrictAcl)
        {
            lock (_ioLock)
            {
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

                int pid = Process.GetCurrentProcess().Id;
                string rand = Guid.NewGuid().ToString("N").Substring(0, 8);
                string tmpPath = filePath + ".tmp-" + pid + "-" + rand;

                if (createBackup && File.Exists(filePath))
                {
                    try
                    {
                        string prevText = File.ReadAllText(filePath, Encoding.UTF8);
                        if (!validateJsonBackup || IsValidJsonObject(prevText))
                        {
                            string bakFile = GetBackupPath(filePath);
                            string bakTmp = bakFile + ".tmp-" + pid + "-" + rand;
                            byte[] prevBytes = new UTF8Encoding(false).GetBytes(prevText);
                            using (var bfs = new FileStream(bakTmp, FileMode.Create, FileAccess.Write, FileShare.None))
                            {
                                bfs.Write(prevBytes, 0, prevBytes.Length);
                                bfs.Flush(true);
                            }
                            if (restrictAcl) SecretStore.RestrictFileToCurrentUser(bakTmp);
                            ReplaceWithRetry(bakTmp, bakFile, 5);
                            if (restrictAcl) SecretStore.RestrictFileToCurrentUser(bakFile);
                        }
                    }
                    catch (Exception ex)
                    {
                        AppCore.Log("Backup update failed (" + Path.GetFileName(filePath) + "): " + ex.Message);
                    }
                }

                byte[] bytes = new UTF8Encoding(false).GetBytes(content ?? "");
                try
                {
                    using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        fs.Write(bytes, 0, bytes.Length);
                        fs.Flush(true);
                    }
                    if (restrictAcl) SecretStore.RestrictFileToCurrentUser(tmpPath);
                    ReplaceWithRetry(tmpPath, filePath, 5);
                    if (restrictAcl) SecretStore.RestrictFileToCurrentUser(filePath);
                }
                catch
                {
                    try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                    throw;
                }
            }
        }

        public static string QuarantineCorruptFile(string filePath)
        {
            try
            {
                if (!File.Exists(filePath)) return "";
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                string rand = Guid.NewGuid().ToString("N").Substring(0, 6);
                string copy = filePath + ".corrupt." + stamp + "-" + rand;
                File.Copy(filePath, copy, true);
                return copy;
            }
            catch (Exception ex)
            {
                AppCore.Log("QuarantineCorruptFile(" + filePath + "): " + ex.Message);
                return "";
            }
        }

        public static string ReadJsonWithBackupRecovery(string filePath, out string recoveryNotice)
        {
            recoveryNotice = "";
            string bakFile = GetBackupPath(filePath);

            if (File.Exists(filePath))
            {
                try
                {
                    string raw = File.ReadAllText(filePath, Encoding.UTF8);
                    if (IsValidJsonObject(raw)) return raw;
                    throw new InvalidDataException("Файл повреждён или пуст");
                }
                catch (Exception ex)
                {
                    string q = QuarantineCorruptFile(filePath);
                    AppCore.Log("Corrupt JSON detected (" + Path.GetFileName(filePath) + "): " + ex.Message + (string.IsNullOrEmpty(q) ? "" : " -> " + Path.GetFileName(q)));
                    if (File.Exists(bakFile))
                    {
                        try
                        {
                            string bakRaw = File.ReadAllText(bakFile, Encoding.UTF8);
                            if (IsValidJsonObject(bakRaw))
                            {
                                WriteTextAtomicWithBackup(filePath, bakRaw, false, false, true);
                                recoveryNotice = "Файл " + Path.GetFileName(filePath) + " был повреждён и восстановлен из резервной копии (.bak)";
                                AppCore.Log("Recovered from backup: " + Path.GetFileName(filePath));
                                return bakRaw;
                            }
                        }
                        catch (Exception bakEx)
                        {
                            AppCore.Log("Backup recovery failed (" + Path.GetFileName(bakFile) + "): " + bakEx.Message);
                        }
                    }
                    recoveryNotice = "Файл " + Path.GetFileName(filePath) + " повреждён, резервная копия недоступна";
                    return null;
                }
            }

            if (File.Exists(bakFile))
            {
                try
                {
                    string bakRaw = File.ReadAllText(bakFile, Encoding.UTF8);
                    if (IsValidJsonObject(bakRaw))
                    {
                        WriteTextAtomicWithBackup(filePath, bakRaw, false, false, true);
                        recoveryNotice = "Файл " + Path.GetFileName(filePath) + " отсутствовал и восстановлен из резервной копии (.bak)";
                        AppCore.Log("Restored missing file from backup: " + Path.GetFileName(filePath));
                        return bakRaw;
                    }
                }
                catch (Exception bakEx)
                {
                    AppCore.Log("Backup restore failed (" + Path.GetFileName(bakFile) + "): " + bakEx.Message);
                }
            }
            return null;
        }

        private static AppSettings CloneForStorage(AppSettings src, bool protectCredentials, bool stripCredentials)
        {
            var copy = new AppSettings
            {
                theme = src.theme,
                activeProxyIndex = src.activeProxyIndex,
                proxies = new List<ProxyItem>(),
                customApps = src.customApps != null ? new List<CustomAppItem>(src.customApps) : new List<CustomAppItem>(),
                homeButtons = new List<HomeButtonItem>(),
                showPatchCard = src.showPatchCard,
                autoCheckUpdates = src.autoCheckUpdates,
                authBrowserProxy = src.authBrowserProxy,
                proxyEnabled = src.proxyEnabled,
                killSwitch = src.killSwitch != null ? src.killSwitch.Clone() : new KillSwitchSettings()
            };

            if (src.homeButtons != null)
            {
                foreach (var hb in src.homeButtons)
                {
                    if (hb != null) copy.homeButtons.Add(hb.Clone());
                }
            }

            if (src.proxies != null)
            {
                foreach (var px in src.proxies)
                {
                    if (px == null) continue;
                    var pc = px.Clone();
                    if (stripCredentials)
                    {
                        pc.user = "";
                        pc.pass = "";
                    }
                    else if (protectCredentials)
                    {
                        pc.user = SecretStore.ProtectString(pc.user);
                        pc.pass = SecretStore.ProtectString(pc.pass);
                    }
                    copy.proxies.Add(pc);
                }
            }
            return copy;
        }

        public static bool ContainsPlaintextCredentials(string rawJson)
        {
            if (string.IsNullOrWhiteSpace(rawJson)) return false;
            try
            {
                var ser = new JavaScriptSerializer();
                var loaded = ser.Deserialize<AppSettings>(rawJson);
                if (loaded == null || loaded.proxies == null) return false;
                foreach (var px in loaded.proxies)
                {
                    if (px == null) continue;
                    if (!string.IsNullOrEmpty(px.user) && !SecretStore.IsDpapiProtected(px.user)) return true;
                    if (!string.IsNullOrEmpty(px.pass) && !SecretStore.IsDpapiProtected(px.pass)) return true;
                }
            }
            catch { }
            return false;
        }

        public static void SaveSettingsToPath(string settingsPath, AppSettings s)
        {
            SaveSettingsToPath(settingsPath, s, true);
        }

        public static void SaveSettingsToPath(string settingsPath, AppSettings s, bool createBackup)
        {
            if (s == null) return;
            var protectedCopy = CloneForStorage(s, true, false);
            var ser = new JavaScriptSerializer();
            string json = ser.Serialize(protectedCopy);
            if (!IsValidJsonObject(json))
            {
                throw new InvalidDataException("Сериализованные настройки не прошли проверку JSON");
            }

            bool existingHasPlaintext = false;
            if (createBackup && File.Exists(settingsPath))
            {
                try
                {
                    string prev = File.ReadAllText(settingsPath, Encoding.UTF8);
                    existingHasPlaintext = ContainsPlaintextCredentials(prev);
                }
                catch { }
            }

            WriteTextAtomicWithBackup(settingsPath, json, createBackup && !existingHasPlaintext, true, true);

            // Never leave plaintext secrets inside .bak after writing DPAPI-protected primary file
            if (existingHasPlaintext)
            {
                string bakPath = GetBackupPath(settingsPath);
                SecretStore.SecureDeleteFile(bakPath);
                WriteTextAtomicWithBackup(bakPath, json, false, false, true);
                AppCore.Log("Replaced plaintext settings backup with DPAPI-protected snapshot");
            }
        }

        public static AppSettings LoadSettingsFromPath(string settingsPath, out string recoveryNotice, out bool migratedLegacyPlaintext)
        {
            migratedLegacyPlaintext = false;
            string raw = ReadJsonWithBackupRecovery(settingsPath, out recoveryNotice);
            var s = new AppSettings();
            if (!string.IsNullOrEmpty(raw))
            {
                try
                {
                    var ser = new JavaScriptSerializer();
                    var loaded = ser.Deserialize<AppSettings>(raw);
                    if (loaded != null) s = loaded;
                }
                catch (Exception ex)
                {
                    AppCore.Log("LoadSettingsFromPath deserialize error: " + ex.Message);
                }
            }

            if (s.proxies != null)
            {
                foreach (var px in s.proxies)
                {
                    if (px == null) continue;
                    px.protocol = px.NormalizedProtocol();
                    bool uPlain = false;
                    bool pPlain = false;
                    try
                    {
                        if (!string.IsNullOrEmpty(px.user))
                        {
                            px.user = SecretStore.UnprotectString(px.user, out uPlain);
                            if (uPlain) migratedLegacyPlaintext = true;
                        }
                    }
                    catch (Exception ex)
                    {
                        AppCore.Log("DPAPI unprotect user failed: " + ex.Message);
                        px.user = "";
                        if (string.IsNullOrEmpty(recoveryNotice))
                            recoveryNotice = "Не удалось расшифровать логин одного из прокси (DPAPI другого пользователя Windows).";
                    }
                    try
                    {
                        if (!string.IsNullOrEmpty(px.pass))
                        {
                            px.pass = SecretStore.UnprotectString(px.pass, out pPlain);
                            if (pPlain) migratedLegacyPlaintext = true;
                        }
                    }
                    catch (Exception ex)
                    {
                        AppCore.Log("DPAPI unprotect pass failed: " + ex.Message);
                        px.pass = "";
                        if (string.IsNullOrEmpty(recoveryNotice))
                            recoveryNotice = "Не удалось расшифровать пароль одного из прокси (DPAPI другого пользователя Windows).";
                    }
                }
            }

            string bakPath = GetBackupPath(settingsPath);
            bool stalePlaintextBackup = false;
            if (File.Exists(bakPath))
            {
                try
                {
                    string bakRaw = File.ReadAllText(bakPath, Encoding.UTF8);
                    stalePlaintextBackup = ContainsPlaintextCredentials(bakRaw);
                }
                catch { }
            }

            if (migratedLegacyPlaintext && File.Exists(settingsPath))
            {
                try
                {
                    SaveSettingsToPath(settingsPath, s, false);
                    var protectedCopy = CloneForStorage(s, true, false);
                    string protectedJson = new JavaScriptSerializer().Serialize(protectedCopy);
                    SecretStore.SecureDeleteFile(bakPath);
                    WriteTextAtomicWithBackup(bakPath, protectedJson, false, false, true);
                    stalePlaintextBackup = false;
                    AppCore.Log("Settings credentials migrated from plaintext to DPAPI (primary + backup scrubbed)");
                }
                catch (Exception ex)
                {
                    AppCore.Log("DPAPI migration save error: " + ex.Message);
                }
            }
            else if (stalePlaintextBackup && File.Exists(settingsPath))
            {
                try
                {
                    var protectedCopy = CloneForStorage(s, true, false);
                    string protectedJson = new JavaScriptSerializer().Serialize(protectedCopy);
                    SecretStore.SecureDeleteFile(bakPath);
                    WriteTextAtomicWithBackup(bakPath, protectedJson, false, false, true);
                    AppCore.Log("Scrubbed plaintext credentials from settings.json.bak");
                }
                catch (Exception ex)
                {
                    AppCore.Log("DPAPI backup scrub error: " + ex.Message);
                }
            }

            return s;
        }

        public static void ExportEncrypted(AppSettings s, string password, string outputPath)
        {
            var plainCopy = CloneForStorage(s, false, false);
            var ser = new JavaScriptSerializer();
            string plainJson = ser.Serialize(plainCopy);
            string envelope = SecretStore.EncryptExportJson(plainJson, password);
            WriteTextAtomicWithBackup(outputPath, envelope, false, false, true);
        }

        public static void ExportStripped(AppSettings s, string outputPath)
        {
            var stripped = CloneForStorage(s, false, true);
            var ser = new JavaScriptSerializer();
            string json = ser.Serialize(stripped);
            WriteTextAtomicWithBackup(outputPath, json, false, false, false);
        }

        public static bool ImportFromText(string rawText, string password, out AppSettings imported, out string notice)
        {
            imported = null;
            notice = "";
            if (string.IsNullOrWhiteSpace(rawText))
            {
                notice = "Файл экспорта пуст.";
                return false;
            }

            string json = rawText;
            if (SecretStore.IsEncryptedExport(rawText))
            {
                json = SecretStore.DecryptExportJson(rawText, password);
            }

            if (!IsValidJsonObject(json))
            {
                notice = "Файл не содержит корректный JSON настроек ZeroG.";
                return false;
            }

            var ser = new JavaScriptSerializer();
            var parsed = ser.Deserialize<AppSettings>(json);
            if (parsed == null)
            {
                notice = "Не удалось прочитать настройки из файла.";
                return false;
            }

            int clearedForeignSecrets = 0;
            if (parsed.proxies != null)
            {
                foreach (var px in parsed.proxies)
                {
                    if (px == null) continue;
                    px.protocol = px.NormalizedProtocol();
                    bool dummy = false;
                    if (SecretStore.IsDpapiProtected(px.user))
                    {
                        try { px.user = SecretStore.UnprotectString(px.user, out dummy); }
                        catch { px.user = ""; clearedForeignSecrets++; }
                    }
                    if (SecretStore.IsDpapiProtected(px.pass))
                    {
                        try { px.pass = SecretStore.UnprotectString(px.pass, out dummy); }
                        catch { px.pass = ""; clearedForeignSecrets++; }
                    }
                }
            }

            if (clearedForeignSecrets > 0)
            {
                notice = "Настройки импортированы, но " + clearedForeignSecrets + " секрет(ов) были защищены DPAPI другого ПК и очищены.";
            }
            imported = parsed;
            return true;
        }
    }
}
