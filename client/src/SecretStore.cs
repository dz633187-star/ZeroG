using System;
using System.Collections.Generic;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Web.Script.Serialization;

namespace AntigravityProxyApp
{
    public static class SecretStore
    {
        public const string DpapiPrefix = "dpapi:v1:";
        public const string ExportFormat = "zerog-export-v1";
        public const int DefaultPbkdf2Iterations = 100000;
        private static readonly byte[] DpapiEntropy = Encoding.UTF8.GetBytes("ZeroG-DPAPI-Credentials-v1");

        public static bool IsDpapiProtected(string value)
        {
            return !string.IsNullOrEmpty(value) && value.StartsWith(DpapiPrefix, StringComparison.Ordinal);
        }

        public static string ProtectString(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            if (IsDpapiProtected(plain)) return plain;
            byte[] raw = Encoding.UTF8.GetBytes(plain);
            byte[] enc = ProtectedData.Protect(raw, DpapiEntropy, DataProtectionScope.CurrentUser);
            return DpapiPrefix + Convert.ToBase64String(enc);
        }

        public static string UnprotectString(string stored, out bool wasPlaintext)
        {
            wasPlaintext = false;
            if (string.IsNullOrEmpty(stored)) return "";
            if (!IsDpapiProtected(stored))
            {
                wasPlaintext = true;
                return stored;
            }
            string b64 = stored.Substring(DpapiPrefix.Length);
            byte[] enc = Convert.FromBase64String(b64);
            byte[] raw = ProtectedData.Unprotect(enc, DpapiEntropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(raw);
        }

        public static byte[] ProtectBytes(byte[] raw)
        {
            if (raw == null || raw.Length == 0) return new byte[0];
            return ProtectedData.Protect(raw, DpapiEntropy, DataProtectionScope.CurrentUser);
        }

        public static byte[] UnprotectBytes(byte[] protectedBytes)
        {
            if (protectedBytes == null || protectedBytes.Length == 0) return new byte[0];
            return ProtectedData.Unprotect(protectedBytes, DpapiEntropy, DataProtectionScope.CurrentUser);
        }

        public static void RestrictFileToCurrentUser(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;
            try
            {
                var fs = File.GetAccessControl(filePath);
                fs.SetAccessRuleProtection(true, false);
                var existing = fs.GetAccessRules(true, true, typeof(SecurityIdentifier));
                foreach (FileSystemAccessRule rule in existing)
                {
                    fs.RemoveAccessRule(rule);
                }
                var currentUser = WindowsIdentity.GetCurrent().User;
                if (currentUser != null)
                {
                    fs.AddAccessRule(new FileSystemAccessRule(currentUser, FileSystemRights.FullControl, AccessControlType.Allow));
                }
                var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
                var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
                fs.AddAccessRule(new FileSystemAccessRule(systemSid, FileSystemRights.FullControl, AccessControlType.Allow));
                fs.AddAccessRule(new FileSystemAccessRule(adminsSid, FileSystemRights.FullControl, AccessControlType.Allow));
                File.SetAccessControl(filePath, fs);
            }
            catch (Exception ex)
            {
                AppCore.Log("RestrictFileToCurrentUser skipped: " + ex.Message);
            }
        }

        public static void SecureDeleteFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;
            try
            {
                var fi = new FileInfo(filePath);
                if (fi.IsReadOnly) fi.IsReadOnly = false;
                fi.Attributes = FileAttributes.Normal;
                long len = fi.Length;
                if (len > 0)
                {
                    byte[] zeros = new byte[Math.Min(4096, len)];
                    using (var s = new FileStream(filePath, FileMode.Open, FileAccess.Write, FileShare.None))
                    {
                        long remaining = len;
                        while (remaining > 0)
                        {
                            int toWrite = (int)Math.Min(zeros.Length, remaining);
                            s.Write(zeros, 0, toWrite);
                            remaining -= toWrite;
                        }
                        s.Flush(true);
                    }
                }
                File.Delete(filePath);
            }
            catch (Exception ex)
            {
                AppCore.Log("SecureDeleteFile(" + filePath + "): " + ex.Message);
                try { if (File.Exists(filePath)) File.Delete(filePath); } catch { }
            }
        }

        public static bool TimingSafeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++)
            {
                diff |= a[i] ^ b[i];
            }
            return diff == 0;
        }

        public static bool TimingSafeEquals(string a, string b)
        {
            if (a == null || b == null) return false;
            return TimingSafeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
        }

        // Pure .NET 4.0 PBKDF2-HMAC-SHA256 (RFC 2898)
        public static byte[] DeriveKeyPbkdf2Sha256(string password, byte[] salt, int iterations, int keyBytes)
        {
            if (password == null) password = "";
            if (salt == null || salt.Length == 0) throw new ArgumentException("Salt is required");
            if (iterations < 1) throw new ArgumentException("Iterations must be >= 1");
            byte[] pwBytes = Encoding.UTF8.GetBytes(password);
            using (var hmac = new HMACSHA256(pwBytes))
            {
                int hashLen = 32;
                int blocks = (keyBytes + hashLen - 1) / hashLen;
                byte[] output = new byte[blocks * hashLen];
                byte[] blockIndex = new byte[4];

                for (int i = 1; i <= blocks; i++)
                {
                    blockIndex[0] = (byte)((i >> 24) & 0xFF);
                    blockIndex[1] = (byte)((i >> 16) & 0xFF);
                    blockIndex[2] = (byte)((i >> 8) & 0xFF);
                    blockIndex[3] = (byte)(i & 0xFF);

                    byte[] saltBlock = new byte[salt.Length + 4];
                    Buffer.BlockCopy(salt, 0, saltBlock, 0, salt.Length);
                    Buffer.BlockCopy(blockIndex, 0, saltBlock, salt.Length, 4);

                    byte[] u = hmac.ComputeHash(saltBlock);
                    byte[] t = new byte[hashLen];
                    Buffer.BlockCopy(u, 0, t, 0, hashLen);

                    for (int j = 2; j <= iterations; j++)
                    {
                        u = hmac.ComputeHash(u);
                        for (int k = 0; k < hashLen; k++) t[k] ^= u[k];
                    }
                    Buffer.BlockCopy(t, 0, output, (i - 1) * hashLen, hashLen);
                }

                byte[] result = new byte[keyBytes];
                Buffer.BlockCopy(output, 0, result, 0, keyBytes);
                return result;
            }
        }

        public static bool IsEncryptedExport(string rawJson)
        {
            if (string.IsNullOrEmpty(rawJson)) return false;
            return rawJson.IndexOf("\"" + ExportFormat + "\"", StringComparison.Ordinal) >= 0;
        }

        public static string EncryptExportJson(string plainJson, string password)
        {
            if (string.IsNullOrEmpty(password)) throw new ArgumentException("Пароль не может быть пустым");
            byte[] salt = new byte[16];
            byte[] iv = new byte[16];
            using (var rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(salt);
                rng.GetBytes(iv);
            }

            byte[] keys = DeriveKeyPbkdf2Sha256(password, salt, DefaultPbkdf2Iterations, 64);
            byte[] encKey = new byte[32];
            byte[] macKey = new byte[32];
            Buffer.BlockCopy(keys, 0, encKey, 0, 32);
            Buffer.BlockCopy(keys, 32, macKey, 0, 32);

            byte[] plainBytes = Encoding.UTF8.GetBytes(plainJson ?? "{}");
            byte[] cipherBytes;
            using (var aes = new AesManaged())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = encKey;
                aes.IV = iv;
                using (var enc = aes.CreateEncryptor())
                {
                    cipherBytes = enc.TransformFinalBlock(plainBytes, 0, plainBytes.Length);
                }
            }

            byte[] macInput = new byte[salt.Length + iv.Length + cipherBytes.Length];
            Buffer.BlockCopy(salt, 0, macInput, 0, salt.Length);
            Buffer.BlockCopy(iv, 0, macInput, salt.Length, iv.Length);
            Buffer.BlockCopy(cipherBytes, 0, macInput, salt.Length + iv.Length, cipherBytes.Length);
            byte[] mac;
            using (var hmac = new HMACSHA256(macKey))
            {
                mac = hmac.ComputeHash(macInput);
            }

            var env = new Dictionary<string, object>
            {
                { "format", ExportFormat },
                { "kdf", "pbkdf2-sha256" },
                { "iterations", DefaultPbkdf2Iterations },
                { "salt", Convert.ToBase64String(salt) },
                { "iv", Convert.ToBase64String(iv) },
                { "mac", Convert.ToBase64String(mac) },
                { "ciphertext", Convert.ToBase64String(cipherBytes) }
            };
            var ser = new JavaScriptSerializer();
            return ser.Serialize(env);
        }

        public static string DecryptExportJson(string envelopeJson, string password)
        {
            if (string.IsNullOrEmpty(password)) throw new CryptographicException("Введите пароль для расшифровки файла экспорта");
            var ser = new JavaScriptSerializer();
            var d = ser.Deserialize<Dictionary<string, object>>(envelopeJson);
            if (d == null || !d.ContainsKey("format") || !string.Equals(Convert.ToString(d["format"]), ExportFormat, StringComparison.Ordinal))
            {
                throw new CryptographicException("Неизвестный формат зашифрованного экспорта");
            }
            if (!d.ContainsKey("iterations") || !d.ContainsKey("salt") || !d.ContainsKey("iv") || !d.ContainsKey("mac") || !d.ContainsKey("ciphertext"))
            {
                throw new CryptographicException("Файл экспорта повреждён (не хватает полей)");
            }

            int iterations = Convert.ToInt32(d["iterations"]);
            if (iterations < 10000 || iterations > 1000000)
            {
                throw new CryptographicException("Недопустимое число итераций KDF в файле экспорта");
            }

            byte[] salt = Convert.FromBase64String(Convert.ToString(d["salt"]));
            byte[] iv = Convert.FromBase64String(Convert.ToString(d["iv"]));
            byte[] actualMac = Convert.FromBase64String(Convert.ToString(d["mac"]));
            byte[] cipherBytes = Convert.FromBase64String(Convert.ToString(d["ciphertext"]));

            byte[] keys = DeriveKeyPbkdf2Sha256(password, salt, iterations, 64);
            byte[] encKey = new byte[32];
            byte[] macKey = new byte[32];
            Buffer.BlockCopy(keys, 0, encKey, 0, 32);
            Buffer.BlockCopy(keys, 32, macKey, 0, 32);

            byte[] macInput = new byte[salt.Length + iv.Length + cipherBytes.Length];
            Buffer.BlockCopy(salt, 0, macInput, 0, salt.Length);
            Buffer.BlockCopy(iv, 0, macInput, salt.Length, iv.Length);
            Buffer.BlockCopy(cipherBytes, 0, macInput, salt.Length + iv.Length, cipherBytes.Length);
            byte[] expectedMac;
            using (var hmac = new HMACSHA256(macKey))
            {
                expectedMac = hmac.ComputeHash(macInput);
            }

            if (!TimingSafeEquals(actualMac, expectedMac))
            {
                throw new CryptographicException("Неверный пароль или повреждённый файл экспорта");
            }

            using (var aes = new AesManaged())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = encKey;
                aes.IV = iv;
                using (var dec = aes.CreateDecryptor())
                {
                    byte[] plainBytes = dec.TransformFinalBlock(cipherBytes, 0, cipherBytes.Length);
                    return Encoding.UTF8.GetString(plainBytes);
                }
            }
        }
    }
}
