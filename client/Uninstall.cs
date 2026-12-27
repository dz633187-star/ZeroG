using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AntigravityProxyUninstall
{
    public class UiButton : Button
    {
        public Color NormalColor { get; set; }
        public Color HoverColor { get; set; }
        public Color BorderColor { get; set; }

        private bool _isHovered;

        public UiButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            ForeColor = Color.White;
            NormalColor = Color.FromArgb(30, 41, 59);
            HoverColor = Color.FromArgb(51, 65, 85);
            BorderColor = Color.FromArgb(71, 85, 105);
        }

        protected override void OnMouseEnter(EventArgs e) { _isHovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _isHovered = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var brush = new SolidBrush(Enabled ? (_isHovered ? HoverColor : NormalColor) : Color.FromArgb(40, 45, 55)))
            {
                g.FillRectangle(brush, rect);
            }
            using (var pen = new Pen(BorderColor))
            {
                g.DrawRectangle(pen, rect);
            }
            TextRenderer.DrawText(g, Text, Font, rect, Enabled ? ForeColor : Color.FromArgb(120, 130, 145),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    public class UninstallForm : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private CheckBox chkSettings;
        private CheckBox chkStopXray;
        private UiButton btnUninstall;
        private UiButton btnCancel;
        private Label lblStatus;

        public UninstallForm()
        {
            Text = "Удаление Antigravity Proxy";
            HandleCreated += (s, e) =>
            {
                try
                {
                    int dark = 1;
                    DwmSetWindowAttribute(Handle, 20, ref dark, 4);
                    int cap = (42 << 16) | (23 << 8) | 15;
                    DwmSetWindowAttribute(Handle, 35, ref cap, 4);
                }
                catch { }
            };
            Size = new Size(460, 270);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Color.FromArgb(15, 23, 42);
            ForeColor = Color.FromArgb(241, 245, 249);
            Font = new Font("Segoe UI", 9.5f);

            var lblHeader = new Label
            {
                Text = "Удаление Antigravity Proxy",
                Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(24, 20),
                AutoSize = true
            };
            Controls.Add(lblHeader);

            var lblDesc = new Label
            {
                Text = "Вы действительно хотите удалить приложение Antigravity Proxy с этого компьютера?",
                Location = new Point(24, 52),
                Size = new Size(400, 38),
                ForeColor = Color.FromArgb(148, 163, 184)
            };
            Controls.Add(lblDesc);

            chkSettings = new CheckBox
            {
                Text = "Удалить сохранённые профили прокси и данные браузера",
                Location = new Point(24, 96),
                AutoSize = true,
                ForeColor = Color.FromArgb(203, 213, 225),
                Checked = false
            };
            Controls.Add(chkSettings);

            chkStopXray = new CheckBox
            {
                Text = "Остановить службу Xray (локальный прокси)",
                Location = new Point(24, 124),
                AutoSize = true,
                ForeColor = Color.FromArgb(203, 213, 225),
                Checked = true
            };
            Controls.Add(chkStopXray);

            lblStatus = new Label
            {
                Text = "",
                Location = new Point(24, 154),
                Size = new Size(400, 22),
                ForeColor = Color.FromArgb(56, 189, 248)
            };
            Controls.Add(lblStatus);

            btnUninstall = new UiButton
            {
                Text = "Удалить",
                Location = new Point(220, 184),
                Size = new Size(100, 32),
                NormalColor = Color.FromArgb(185, 28, 28),
                HoverColor = Color.FromArgb(220, 38, 38),
                BorderColor = Color.FromArgb(239, 68, 68)
            };
            btnUninstall.Click += (s, e) => PerformUninstall();
            Controls.Add(btnUninstall);

            btnCancel = new UiButton
            {
                Text = "Отмена",
                Location = new Point(330, 184),
                Size = new Size(94, 32)
            };
            btnCancel.Click += (s, e) => Close();
            Controls.Add(btnCancel);

            try
            {
                string ico = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AntigravityProxy.ico");
                if (File.Exists(ico)) Icon = new Icon(ico);
            }
            catch {}
        }

        private void PerformUninstall()
        {
            btnUninstall.Enabled = false;
            btnCancel.Enabled = false;
            lblStatus.Text = "Удаление приложения…";
            Update();

            try
            {
                // 1. Закрываем запущенный клиент
                foreach (var p in Process.GetProcessesByName("AntigravityProxy"))
                {
                    try { p.Kill(); p.WaitForExit(1000); } catch {}
                }

                // 2. Если выбрано - останавливаем xray
                if (chkStopXray.Checked)
                {
                    foreach (var p in Process.GetProcessesByName("xray"))
                    {
                        try { p.Kill(); p.WaitForExit(1000); } catch {}
                    }
                }

                // 2b. Снимаем правила Kill Switch (чтобы не оставить заблокированную сеть)
                CleanupKillSwitchFirewall();

                // 3. Удаляем ярлыки
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                foreach (var lnk in new[] { "Antigravity Proxy.lnk", "ZeroG.lnk" })
                {
                    string dp = Path.Combine(desktop, lnk);
                    if (File.Exists(dp)) File.Delete(dp);
                }

                string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                foreach (var lnk in new[] { "Antigravity Proxy.lnk", "ZeroG.lnk" })
                {
                    string sp = Path.Combine(programs, lnk);
                    if (File.Exists(sp)) File.Delete(sp);
                }

                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                foreach (var lnk in new[] { "Antigravity Proxy.lnk", "ZeroG.lnk" })
                {
                    string tp = Path.Combine(appData, @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar\" + lnk);
                    if (File.Exists(tp)) File.Delete(tp);
                }

                // 4. Удаляем запись из реестра
                try
                {
                    Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\AntigravityProxy", false);
                }
                catch {}

                // 5. Очищаем настройки при необходимости
                string appDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
                if (chkSettings.Checked)
                {
                    try
                    {
                        string settingsJson = Path.Combine(appDir, "settings.json");
                        if (File.Exists(settingsJson)) File.Delete(settingsJson);
                        string bp = Path.Combine(appDir, "BrowserProfile");
                        if (Directory.Exists(bp)) Directory.Delete(bp, true);
                    }
                    catch {}
                }

                // 6. Удаляем основные бинарники
                string[] filesToDelete = new string[]
                {
                    "AntigravityProxy.exe",
                    "AntigravityProxy.ico",
                    "AntigravityProxy.cs",
                    "AntigravityProxy.ps1",
                    "install-app.ps1",
                    "Antigravity Proxy.vbs",
                    "Antigravity Proxy.cmd",
                    "Antigravity Auto.cmd",
                    "build.cmd"
                };

                foreach (var f in filesToDelete)
                {
                    string p = Path.Combine(appDir, f);
                    try { if (File.Exists(p)) File.Delete(p); } catch {}
                }

                // 7. Скрипт самоудаления деинсталлятора и пустой папки
                string ownExe = Process.GetCurrentProcess().MainModule.FileName;
                string cmd = string.Format("/c ping 127.0.0.1 -n 2 > nul & del /f /q \"{0}\" & rmdir \"{1}\"", ownExe, appDir);
                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = cmd,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                Process.Start(psi);

                MessageBox.Show("Antigravity Proxy успешно удален с вашего компьютера.", "Удаление завершено", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка при удалении: " + ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
                btnUninstall.Enabled = true;
                btnCancel.Enabled = true;
            }
        }
        private static bool ParseJsonBool(string json, string key, out bool val)
        {
            val = false;
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
            if (!m.Success) return false;
            val = string.Equals(m.Groups[1].Value, "true", StringComparison.OrdinalIgnoreCase);
            return true;
        }

        private static bool ParseJsonInt(string json, string key, out int val)
        {
            val = 0;
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?\\d+)");
            if (!m.Success) return false;
            return int.TryParse(m.Groups[1].Value, out val);
        }

        internal static void CleanupKillSwitchFirewall()
        {
            string localApp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AntigravityProxy");
            string ksStatePath = Path.Combine(localApp, "ks_state.json");

            bool hasState = File.Exists(ksStatePath);
            bool baselineValid = false;
            bool systemPolicyModified = false;
            bool firewallEnabledModified = false;
            int origOutDom = -1, origOutPriv = -1, origOutPub = -1;
            bool origEnDom = true, origEnPriv = true, origEnPub = true;

            if (hasState)
            {
                try
                {
                    string json = File.ReadAllText(ksStatePath);
                    bool bv = false;
                    if (ParseJsonBool(json, "baselineValid", out bv) && bv)
                    {
                        bool spm = false, fem = false;
                        ParseJsonBool(json, "systemPolicyModified", out spm);
                        ParseJsonBool(json, "firewallEnabledModified", out fem);
                        bool okD = ParseJsonInt(json, "origOutDomain", out origOutDom) && (origOutDom == 0 || origOutDom == 1);
                        bool okPr = ParseJsonInt(json, "origOutPrivate", out origOutPriv) && (origOutPriv == 0 || origOutPriv == 1);
                        bool okPu = ParseJsonInt(json, "origOutPublic", out origOutPub) && (origOutPub == 0 || origOutPub == 1);
                        bool okEnD = ParseJsonBool(json, "origEnabledDomain", out origEnDom);
                        bool okEnPr = ParseJsonBool(json, "origEnabledPrivate", out origEnPriv);
                        bool okEnPu = ParseJsonBool(json, "origEnabledPublic", out origEnPub);
                        if (okD && okPr && okPu && okEnD && okEnPr && okEnPu)
                        {
                            baselineValid = true;
                            systemPolicyModified = spm;
                            firewallEnabledModified = fem;
                        }
                    }
                }
                catch { }
            }

            try
            {
                bool isAdmin = false;
                using (var id = WindowsIdentity.GetCurrent())
                {
                    isAdmin = new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
                }

                Type policyType = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
                if (policyType != null)
                {
                    object policy = Activator.CreateInstance(policyType);
                    object rules = policy.GetType().InvokeMember("Rules", BindingFlags.GetProperty, null, policy, null);
                    var names = new List<string>();
                    foreach (object r in (IEnumerable)rules)
                    {
                        try
                        {
                            string name = (r.GetType().InvokeMember("Name", BindingFlags.GetProperty, null, r, null) as string) ?? "";
                            string grp = (r.GetType().InvokeMember("Grouping", BindingFlags.GetProperty, null, r, null) as string) ?? "";
                            if (name.StartsWith("ZeroG_KS_", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(grp, "ZeroG Kill Switch", StringComparison.OrdinalIgnoreCase))
                            {
                                if (!string.IsNullOrEmpty(name)) names.Add(name);
                            }
                        }
                        catch { }
                    }

                    bool hasValidPolicyMod = baselineValid && (systemPolicyModified || firewallEnabledModified);
                    if ((names.Count > 0 || hasValidPolicyMod) && !isAdmin)
                    {
                        string ownExe = Process.GetCurrentProcess().MainModule.FileName;
                        var psi = new ProcessStartInfo
                        {
                            FileName = ownExe,
                            Arguments = "--cleanup-ks",
                            UseShellExecute = true,
                            Verb = "runas",
                            WindowStyle = ProcessWindowStyle.Hidden
                        };
                        try
                        {
                            var proc = Process.Start(psi);
                            if (proc != null) proc.WaitForExit(15000);
                        }
                        catch { }
                        return;
                    }
                    else if (isAdmin)
                    {
                        bool allRestored = true;
                        if (baselineValid && systemPolicyModified)
                        {
                            int[] profs = { 1, 2, 4 };
                            int[] targets = { origOutDom, origOutPriv, origOutPub };
                            for (int i = 0; i < profs.Length; i++)
                            {
                                try
                                {
                                    policy.GetType().InvokeMember("DefaultOutboundAction", BindingFlags.SetProperty, null, policy, new object[] { profs[i], targets[i] });
                                    int actual = Convert.ToInt32(policy.GetType().InvokeMember("DefaultOutboundAction", BindingFlags.GetProperty, null, policy, new object[] { profs[i] }));
                                    if (actual != targets[i]) allRestored = false;
                                }
                                catch { allRestored = false; }
                            }
                        }
                        if (baselineValid && (systemPolicyModified || firewallEnabledModified))
                        {
                            int[] profs = { 1, 2, 4 };
                            bool[] targets = { origEnDom, origEnPriv, origEnPub };
                            for (int i = 0; i < profs.Length; i++)
                            {
                                try
                                {
                                    policy.GetType().InvokeMember("FirewallEnabled", BindingFlags.SetProperty, null, policy, new object[] { profs[i], targets[i] });
                                    bool actual = Convert.ToBoolean(policy.GetType().InvokeMember("FirewallEnabled", BindingFlags.GetProperty, null, policy, new object[] { profs[i] }));
                                    if (actual != targets[i]) allRestored = false;
                                }
                                catch { allRestored = false; }
                            }
                        }
                        if (!baselineValid && (systemPolicyModified || firewallEnabledModified))
                        {
                            allRestored = false;
                        }

                        foreach (var n in names)
                        {
                            try { rules.GetType().InvokeMember("Remove", BindingFlags.InvokeMethod, null, rules, new object[] { n }); }
                            catch { allRestored = false; }
                        }

                        int remaining = 0;
                        foreach (object r in (IEnumerable)rules)
                        {
                            try
                            {
                                string name = (r.GetType().InvokeMember("Name", BindingFlags.GetProperty, null, r, null) as string) ?? "";
                                string grp = (r.GetType().InvokeMember("Grouping", BindingFlags.GetProperty, null, r, null) as string) ?? "";
                                if (name.StartsWith("ZeroG_KS_", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(grp, "ZeroG Kill Switch", StringComparison.OrdinalIgnoreCase))
                                {
                                    remaining++;
                                }
                            }
                            catch { allRestored = false; }
                        }
                        if (remaining > 0) allRestored = false;

                        if (!allRestored)
                        {
                            // Keep ks_state.json and .bak so user/recovery can retry later
                            return;
                        }
                    }
                    else
                    {
                        return;
                    }
                }
                else
                {
                    return;
                }
            }
            catch { return; }

            try { if (File.Exists(ksStatePath)) File.Delete(ksStatePath); } catch { }
            try { if (File.Exists(ksStatePath + ".bak")) File.Delete(ksStatePath + ".bak"); } catch { }
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            if (args != null)
            {
                foreach (var a in args)
                {
                    if (string.Equals(a, "--cleanup-ks", StringComparison.OrdinalIgnoreCase))
                    {
                        UninstallForm.CleanupKillSwitchFirewall();
                        return;
                    }
                }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new UninstallForm());
        }
    }
}
