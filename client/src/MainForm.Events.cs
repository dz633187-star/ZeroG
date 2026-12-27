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
{    public partial class MainForm
    {
        private void WireEvents()
        {
            btnTabHome.Click += (s, e) => SwitchTab(0);
            btnTabApps.Click += (s, e) => SwitchTab(1);
            btnTabServices.Click += (s, e) => SwitchTab(2);
            btnTabKillSwitch.Click += (s, e) => SwitchTab(6);

            btnTheme.Click += (s, e) =>
            {
                _settings.theme = (_settings.theme == "dark") ? "light" : "dark";
                AppCore.SaveSettings(_settings);
                _p = Palette.Get(_settings.theme);
                ApplyTheme();
            };

            btnSettings.Click += (s, e) =>
            {
                if (_activeTab == 3 || _activeTab == 4)
                {
                    SwitchTab(_returnTab);
                }
                else
                {
                    _returnTab = (_activeTab >= 0 && _activeTab <= 2) ? _activeTab : 0;
                    LoadSettingsPanel();
                    SwitchTab(3);
                }
            };

            cbSetList.SelectedIndexChanged += (s, e) =>
            {
                if (!_updatingSetCb && cbSetList.SelectedIndex >= 0)
                {
                    SaveSettingsFields();
                    _setCurrentIdx = cbSetList.SelectedIndex;
                    LoadSettingsFields(_setCurrentIdx);
                }
            };

            btnSetImportUri.Click += (s, e) =>
            {
                string prefill = "";
                try
                {
                    if (Clipboard.ContainsText())
                    {
                        string clip = (Clipboard.GetText() ?? "").Trim();
                        if (clip.Contains("://") || (clip.Split(':').Length >= 2 && clip.Length < 200))
                            prefill = clip;
                    }
                }
                catch { }

                using (var dlg = new Form())
                {
                    dlg.Text = "Добавить прокси из ссылки";
                    dlg.ClientSize = new Size(440, 146);
                    dlg.StartPosition = FormStartPosition.CenterParent;
                    dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                    dlg.MaximizeBox = false;
                    dlg.MinimizeBox = false;
                    dlg.BackColor = _p.bg;
                    dlg.Font = UiFonts.Regular9;
                    dlg.HandleCreated += (ds, de) => UiDraw.ApplyWindowTheme(dlg, _p, _settings.theme == "dark");

                    var lbl = new Label
                    {
                        Text = "Формат: socks5://user:pass@host:port  или  http://user:pass@host:port",
                        Location = new Point(16, 14),
                        Size = new Size(408, 18),
                        ForeColor = _p.muted,
                        BackColor = Color.Transparent,
                        Font = new Font("Segoe UI", 8.25f)
                    };
                    var inp = new UiInput { Location = new Point(16, 38), Size = new Size(408, 30) };
                    inp.Inner.Font = new Font("Consolas", 9f);
                    inp.Inner.Text = prefill;
                    inp.ApplyPalette(_p);

                    var lblErr = new Label
                    {
                        Text = "",
                        Location = new Point(16, 72),
                        Size = new Size(408, 18),
                        ForeColor = _p.err,
                        BackColor = Color.Transparent,
                        Font = new Font("Segoe UI", 8.25f)
                    };

                    var btnOk = new UiButton { Text = "Добавить", Location = new Point(242, 98), Size = new Size(92, 32), Radius = 7 };
                    var btnCancel = new UiButton { Text = "Отмена", Location = new Point(340, 98), Size = new Size(84, 32), Radius = 7 };
                    StylePrimaryButton(btnOk);
                    StyleSecondaryButton(btnCancel);

                    btnOk.Click += (os, oe) =>
                    {
                        ProxyItem parsed;
                        string err;
                        if (!AppCore.ParseProxyUri(inp.Inner.Text, out parsed, out err))
                        {
                            lblErr.Text = err;
                            return;
                        }
                        SaveSettingsFields();
                        _setProxies.Add(parsed);
                        _setCurrentIdx = _setProxies.Count - 1;
                        RefreshSettingsList(_setCurrentIdx);
                        LoadSettingsFields(_setCurrentIdx);
                        lblSetNote.Text = "Профиль добавлен из ссылки. Нажмите «Сохранить» для применения.";
                        lblSetNote.ForeColor = _p.ok;
                        dlg.DialogResult = DialogResult.OK;
                        dlg.Close();
                    };
                    btnCancel.Click += (cs, ce) => dlg.Close();
                    dlg.AcceptButton = btnOk;
                    dlg.CancelButton = btnCancel;
                    dlg.Controls.AddRange(new Control[] { lbl, inp, lblErr, btnOk, btnCancel });
                    dlg.ShowDialog(this);
                }
            };

            btnAddSite.Click += (s, e) =>
            {
                var browsers = AppCore.FindInstalledBrowsers();
                if (browsers.Count == 0)
                {
                    MessageBox.Show("На компьютере не найдено ни одного поддерживаемого браузера.", "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                using (var dlg = new Form())
                {
                    dlg.Text = "Запуск сайта через выбранный браузер";
                    dlg.ClientSize = new Size(440, 260);
                    dlg.StartPosition = FormStartPosition.CenterParent;
                    dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                    dlg.MaximizeBox = false;
                    dlg.MinimizeBox = false;
                    dlg.BackColor = _p.bg;
                    dlg.Font = UiFonts.Regular9;
                    dlg.HandleCreated += (ds, de) => UiDraw.ApplyWindowTheme(dlg, _p, _settings.theme == "dark");

                    var lblN = new Label { Text = "Название (например, Claude, YouTube)", Location = new Point(16, 12), Size = new Size(408, 16), ForeColor = _p.muted, BackColor = Color.Transparent, Font = new Font("Segoe UI", 8.25f) };
                    var inpN = new UiInput { Location = new Point(16, 30), Size = new Size(408, 28) };
                    inpN.ApplyPalette(_p);

                    var lblU = new Label { Text = "URL сайта", Location = new Point(16, 66), Size = new Size(408, 16), ForeColor = _p.muted, BackColor = Color.Transparent, Font = new Font("Segoe UI", 8.25f) };
                    var inpU = new UiInput { Location = new Point(16, 84), Size = new Size(408, 28) };
                    inpU.Inner.Font = new Font("Consolas", 9f);
                    inpU.Inner.Text = "https://";
                    inpU.ApplyPalette(_p);

                    var lblB = new Label { Text = "Браузер (найдено: " + browsers.Count + ")", Location = new Point(16, 120), Size = new Size(408, 16), ForeColor = _p.muted, BackColor = Color.Transparent, Font = new Font("Segoe UI", 8.25f) };
                    var cbB = new UiComboBox { Location = new Point(16, 138), Size = new Size(408, 28), Font = new Font("Segoe UI", 9f) };
                    cbB.BackColor = _p.elevated; cbB.ForeColor = _p.ink; cbB.ItemBackColor = _p.elevated; cbB.ItemForeColor = _p.ink;
                    cbB.SelectedItemBackColor = _p.accent; cbB.SelectedItemForeColor = Color.White; cbB.BorderColor = _p.secondaryBorder;
                    foreach (var b in browsers) cbB.Items.Add(b.Key);
                    cbB.SelectedIndex = 0;

                    var chkPin = new CheckBox { Text = "Сразу добавить кнопку на главный экран", Location = new Point(16, 176), Size = new Size(340, 22), Checked = true, ForeColor = _p.ink, BackColor = Color.Transparent };

                    var btnOk = new UiButton { Text = "Добавить", Location = new Point(242, 212), Size = new Size(92, 32), Radius = 7 };
                    var btnCancel = new UiButton { Text = "Отмена", Location = new Point(340, 212), Size = new Size(84, 32), Radius = 7 };
                    StylePrimaryButton(btnOk);
                    StyleSecondaryButton(btnCancel);

                    btnOk.Click += (os, oe) =>
                    {
                        string url = (inpU.Inner.Text ?? "").Trim();
                        if (string.IsNullOrEmpty(url) || url == "https://")
                        {
                            MessageBox.Show("Укажите URL сайта.", "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        if (!url.Contains("://")) url = "https://" + url;
                        var chosen = browsers[cbB.SelectedIndex >= 0 ? cbB.SelectedIndex : 0];
                        string title = (inpN.Inner.Text ?? "").Trim();
                        if (string.IsNullOrEmpty(title))
                        {
                            try { title = new Uri(url).Host; } catch { title = "Сайт"; }
                        }

                        var appItem = new CustomAppItem
                        {
                            name = title + " (" + chosen.Key + ")",
                            path = chosen.Value,
                            args = url,
                            chromiumFlag = AppCore.IsChromiumBrowser(chosen.Value)
                        };
                        if (_settings.customApps == null) _settings.customApps = new List<CustomAppItem>();
                        _settings.customApps.Add(appItem);

                        if (chkPin.Checked)
                        {
                            if (_settings.homeButtons == null) _settings.homeButtons = AppCore.GetDefaultHomeButtons();
                            _settings.homeButtons.Add(new HomeButtonItem
                            {
                                id = "custom:" + Guid.NewGuid().ToString("N").Substring(0, 8),
                                label = title,
                                visible = true,
                                primary = false,
                                customPath = appItem.path,
                                customArgs = appItem.args,
                                chromiumFlag = appItem.chromiumFlag
                            });
                            RebuildHomeLaunchers();
                        }

                        AppCore.SaveSettings(_settings);
                        RefreshSavedAppsList();
                        lblRunFeedback.Text = "Добавлено: " + title;
                        lblRunFeedback.ForeColor = _p.ok;
                        dlg.DialogResult = DialogResult.OK;
                        dlg.Close();
                    };
                    btnCancel.Click += (cs, ce) => dlg.Close();
                    dlg.AcceptButton = btnOk;
                    dlg.CancelButton = btnCancel;
                    dlg.Controls.AddRange(new Control[] { lblN, inpN, lblU, inpU, lblB, cbB, chkPin, btnOk, btnCancel });
                    dlg.ShowDialog(this);
                }
            };

            btnSetAdd.Click += (s, e) =>
            {
                SaveSettingsFields();
                var newItem = new ProxyItem { name = "Прокси " + (_setProxies.Count + 1), protocol = "http", host = "", port = "8000" };
                _setProxies.Add(newItem);
                _setCurrentIdx = _setProxies.Count - 1;
                RefreshSettingsList(_setCurrentIdx);
                LoadSettingsFields(_setCurrentIdx);
                tbSetName.Focus();
                tbSetName.SelectAll();
                lblSetNote.Text = "Новый профиль создан. Заполните поля и сохраните изменения.";
                lblSetNote.ForeColor = _p.muted;
            };

            btnSetDel.Click += (s, e) =>
            {
                if (_setProxies.Count <= 1)
                {
                    MessageBox.Show("Нельзя удалить единственный профиль.", "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                int rem = _setCurrentIdx;
                _setProxies.RemoveAt(rem);
                if (_setActiveIdx == rem) _setActiveIdx = 0;
                else if (_setActiveIdx > rem) _setActiveIdx--;
                if (_setCurrentIdx >= _setProxies.Count) _setCurrentIdx = _setProxies.Count - 1;
                RefreshSettingsList(_setCurrentIdx);
                LoadSettingsFields(_setCurrentIdx);
                lblSetNote.Text = "Профиль удалён.";
                lblSetNote.ForeColor = _p.muted;
            };

            btnSetActive.Click += (s, e) =>
            {
                SaveSettingsFields();
                _setActiveIdx = _setCurrentIdx;
                RefreshSettingsList(_setCurrentIdx);
                UpdateSettingsActiveButton(_setCurrentIdx);
                lblSetNote.Text = string.Format("«{0}» выбран активным. Нажмите «Сохранить изменения».", _setProxies[_setCurrentIdx].name);
                lblSetNote.ForeColor = _p.accent;
            };

            btnSetTest.Click += async (s, e) =>
            {
                SaveSettingsFields();
                var cur = _setProxies[_setCurrentIdx];
                if (string.IsNullOrEmpty(cur.host))
                {
                    lblSetNote.Text = "Укажите адрес сервера перед проверкой.";
                    lblSetNote.ForeColor = _p.err;
                    return;
                }
                btnSetTest.Enabled = false;
                btnSetTest.Text = "Проверка…";
                lblSetNote.Text = string.Format("Проверка {0} ({1}://{2}:{3})…", cur.name, cur.NormalizedProtocol(), cur.host, cur.port);
                lblSetNote.ForeColor = _p.warn;

                try
                {
                    string proto = cur.NormalizedProtocol();
                    var info = await Task.Run(() => AppCore.CheckDirectProxyInfo(cur.host, cur.port, cur.user, cur.pass, proto));
                    if (info.Ok)
                    {
                        if (proto == "socks")
                        {
                            lblSetNote.Text = string.Format("Готово: {0} ({1} мс)", info.Note, info.PingMs);
                            lblSetNote.ForeColor = _p.ok;
                        }
                        else
                        {
                            string loc = string.IsNullOrEmpty(info.Country) ? "" : string.Format(" ({0}, {1})", info.Country, info.City);
                            lblSetNote.Text = string.Format("OK: {0}{1} · {2} мс · замер скорости…", info.Ip, loc, info.PingMs);
                            lblSetNote.ForeColor = _p.ok;

                            var sp = await Task.Run(() => AppCore.MeasureSpeed(cur.host, cur.port, cur.user, cur.pass));
                            string spStr = sp.Ok ? string.Format(" · {0} Мбит/с", sp.Mbps) : "";
                            lblSetNote.Text = string.Format("OK: {0}{1} · {2} мс{3}", info.Ip, loc, info.PingMs, spStr);
                            lblSetNote.ForeColor = _p.ok;
                        }
                    }
                    else
                    {
                        lblSetNote.Text = "Ошибка: " + info.Error;
                        lblSetNote.ForeColor = _p.err;
                    }
                }
                catch (Exception ex)
                {
                    lblSetNote.Text = "Ошибка: " + ex.Message;
                    lblSetNote.ForeColor = _p.err;
                }
                finally
                {
                    btnSetTest.Enabled = true;
                    btnSetTest.Text = "Проверить соединение";
                }
            };

            btnSetSave.Click += async (s, e) =>
            {
                SaveSettingsFields();
                bool hasHost = false;
                foreach (var px in _setProxies)
                {
                    if (!string.IsNullOrEmpty(px.host)) { hasHost = true; break; }
                }
                if (!hasHost && IsProxyEnabled())
                {
                    lblSetNote.Text = "Укажите адрес сервера хотя бы для одного профиля.";
                    lblSetNote.ForeColor = _p.err;
                    SwitchSettingsSubTab(0);
                    return;
                }

                _settings.proxies = _setProxies;
                _settings.activeProxyIndex = _setActiveIdx;
                _settings.autoCheckUpdates = chkSetAutoUpdate.Checked;
                _settings.authBrowserProxy = chkSetAuthPac.Checked;
                AppCore.SaveSettings(_settings);

                _settings = AppCore.LoadSettings();
                RefreshProxyComboBox();
                SwitchTab(_returnTab);

                if (!IsProxyEnabled())
                {
                    UpdateStatusAsync();
                }
                else if (string.IsNullOrEmpty(AppCore.FindXrayExe()))
                {
                    await EnsureXrayInstalledAndStartAsync();
                }
                else
                {
                    await Task.Run(() =>
                    {
                        EnsureActiveProxySynced();
                        PacServer.SyncState(_settings.authBrowserProxy != false);
                    });
                    UpdateStatusAsync();
                }
                UpdatePatch();
                if (_activeTab == 2) RefreshServicesAsync();
            };

            btnKsApply.Click += async (s, e) =>
            {
                SaveKillSwitchFieldsIntoSettings();
                AppCore.SaveSettings(_settings);

                var ks = _settings.killSwitch;
                if (ks != null && ks.enabled && !AppCore.IsRunAsAdmin())
                {
                    var dr = MessageBox.Show(
                        "Для управления правилами Windows Firewall (Kill Switch) требуются права администратора.\r\n\r\nПерезапустить ZeroG от имени администратора и применить защиту?",
                        "ZeroG Kill Switch",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question);
                    if (dr == DialogResult.Yes)
                    {
                        ElevateAndRestart("--apply-ks");
                    }
                    return;
                }
                if ((ks == null || !ks.enabled) && KillSwitchManager.HasLingeringLock() && !AppCore.IsRunAsAdmin())
                {
                    var dr = MessageBox.Show(
                        "Для снятия остаточной блокировки Windows Firewall (Kill Switch) требуются права администратора.\r\n\r\nПерезапустить ZeroG от имени администратора и снять защиту?",
                        "ZeroG Kill Switch",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question);
                    if (dr == DialogResult.Yes)
                    {
                        ElevateAndRestart("--unlock-ks");
                    }
                    return;
                }

                btnKsApply.Enabled = false;
                btnKsApply.Text = "Применение…";
                bool ok = await Task.Run(() =>
                {
                    if (ks != null && ks.enabled)
                    {
                        bool proxyOn = IsProxyEnabled();
                        bool tunAct = proxyOn && AppCore.TunEnabled && AppCore.TestTunActive();
                        bool lockIt = !proxyOn && ks.NormalizedMode() != "system_tun";
                        return KillSwitchManager.Apply(_settings, GetActiveProxy(), tunAct, lockIt, proxyOn);
                    }
                    return KillSwitchManager.Disarm();
                });
                btnKsApply.Enabled = true;
                btnKsApply.Text = "Применить защиту";

                InitKillSwitchTimer();
                UpdateKillSwitchUI();
                UpdateStatusAsync();
                if (_activeTab == 2) RefreshServicesAsync();

                if (!ok && !string.IsNullOrEmpty(KillSwitchManager.LastError))
                {
                    MessageBox.Show("Не удалось применить Kill Switch:\r\n" + KillSwitchManager.LastError,
                        "ZeroG Kill Switch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };

            btnKsUnlock.Click += async (s, e) => await UnlockKillSwitchAction();
            btnKillSwitch.Click += async (s, e) => await ToggleKillSwitchAction();
            btnSrvToggleKs.Click += async (s, e) => await ToggleKillSwitchAction();

            chkKsBuiltIn.CheckedChanged += (s, e) =>
            {
                if (!_ksSettingLoad) RefreshKillSwitchAppsList();
            };
            cbKsMode.SelectedIndexChanged += (s, e) =>
            {
                if (!_ksSettingLoad) RefreshKillSwitchAppsList();
            };
            tbKsAppSearch.TextChanged += (s, e) =>
            {
                if (!_ksSettingLoad) RefreshKillSwitchAppsList();
            };
            btnKsScanApps.Click += async (s, e) =>
            {
                _ksInstalledApps = null;
                await EnsureKsInstalledAppsLoadedAsync();
            };
            Action toggleSelectedKsApp = () =>
            {
                int idx = lbKsExtraApps.SelectedIndex;
                if (idx < 0 || idx >= _ksListPaths.Count) return;
                if (_ksListIsAuto[idx]) return;
                string path = _ksListPaths[idx];
                int existingIdx = -1;
                for (int k = 0; k < _ksExtraApps.Count; k++)
                {
                    if (string.Equals(_ksExtraApps[k], path, StringComparison.OrdinalIgnoreCase)) { existingIdx = k; break; }
                }
                if (existingIdx >= 0) _ksExtraApps.RemoveAt(existingIdx);
                else _ksExtraApps.Add(path);

                int top = lbKsExtraApps.TopIndex;
                RefreshKillSwitchAppsList();
                if (idx < lbKsExtraApps.Items.Count) lbKsExtraApps.SelectedIndex = idx;
                lbKsExtraApps.TopIndex = Math.Min(top, Math.Max(0, lbKsExtraApps.Items.Count - 1));
            };
            lbKsExtraApps.SelectedIndexChanged += (s, e) =>
            {
                int idx = lbKsExtraApps.SelectedIndex;
                bool canUncheck = false;
                if (idx >= 0 && idx < _ksListPaths.Count && !_ksListIsAuto[idx])
                {
                    foreach (var p in _ksExtraApps)
                        if (string.Equals(p, _ksListPaths[idx], StringComparison.OrdinalIgnoreCase)) { canUncheck = true; break; }
                }
                btnKsDelApp.Enabled = canUncheck;
            };
            lbKsExtraApps.MouseClick += (s, e) =>
            {
                if (e.X <= 38) toggleSelectedKsApp();
            };
            lbKsExtraApps.DoubleClick += (s, e) => toggleSelectedKsApp();
            lbKsExtraApps.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Space) { toggleSelectedKsApp(); e.Handled = true; }
            };
            btnKsAddApp.Click += (s, e) =>
            {
                using (var ofd = new OpenFileDialog())
                {
                    ofd.Title = "Добавить .exe для защиты Kill Switch";
                    ofd.Filter = "Приложения (*.exe)|*.exe";
                    if (ofd.ShowDialog(this) == DialogResult.OK)
                    {
                        string path = ofd.FileName;
                        bool exists = false;
                        foreach (var p in _ksExtraApps)
                        {
                            if (string.Equals(p, path, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                        }
                        if (!exists) _ksExtraApps.Add(path);
                        RefreshKillSwitchAppsList();
                    }
                }
            };
            btnKsDelApp.Click += (s, e) =>
            {
                int idx = lbKsExtraApps.SelectedIndex;
                if (idx < 0 || idx >= _ksListPaths.Count || _ksListIsAuto[idx]) return;
                string rem = _ksListPaths[idx];
                _ksExtraApps.RemoveAll(x => string.Equals(x, rem, StringComparison.OrdinalIgnoreCase));
                RefreshKillSwitchAppsList();
            };

            btnSetCancel.Click += (s, e) => SwitchTab(_returnTab);

            btnSetDebug.Click += (s, e) =>
            {
                SwitchTab(4);
                LoadDebugReportAsync();
            };

            btnDbgBack.Click += (s, e) => SwitchTab(3);

            btnDbgCopy.Click += (s, e) =>
            {
                try
                {
                    if (!string.IsNullOrEmpty(tbDbgReport.Text))
                    {
                        Clipboard.SetText(tbDbgReport.Text);
                        lblDbgCopied.Text = "Скопировано";
                    }
                }
                catch { }
            };

            btnDbgRefresh.Click += (s, e) => LoadDebugReportAsync();

            btnDbgOpenLog.Click += (s, e) =>
            {
                try
                {
                    string dir = Directory.Exists(AppCore.XrayDir) ? AppCore.XrayDir : Path.GetTempPath();
                    Process.Start("explorer.exe", "\"" + dir + "\"");
                }
                catch { }
            };

            cbActiveProxy.SelectedIndexChanged += (s, e) =>
            {
                if (!_updatingProxyCb && cbActiveProxy.SelectedIndex >= 0)
                {
                    if (cbActiveProxy.SelectedIndex != _settings.activeProxyIndex)
                    {
                        SwitchActiveProxy(cbActiveProxy.SelectedIndex);
                    }
                }
            };

            btnProxyToggle.Click += async (s, e) => await ToggleProxyEnabledAction();

            btnStatus.Click += async (s, e) =>
            {
                if (!IsProxyEnabled())
                {
                    UpdateStatusAsync();
                    return;
                }
                if (string.IsNullOrEmpty(AppCore.FindXrayExe()))
                {
                    await EnsureXrayInstalledAndStartAsync();
                }
                else
                {
                    UpdateStatusAsync();
                }
            };

            btnSpeed.Click += async (s, e) =>
            {
                if (!IsProxyEnabled())
                {
                    lblStatus.Text = "Прокси отключён (прямой режим)";
                    lblStatus.ForeColor = _p.muted;
                    dotNode.DotColor = _p.muted;
                    return;
                }
                if (!AppCore.TestPort(10809))
                {
                    lblStatus.Text = "Прокси не запущен";
                    lblStatus.ForeColor = _p.err;
                    dotNode.DotColor = _p.err;
                    return;
                }
                btnSpeed.Enabled = false;
                btnSpeed.Text = "Замер…";
                lblStatus.Text = "Замер скорости…";
                lblStatus.ForeColor = _p.warn;
                dotNode.DotColor = _p.warn;

                try
                {
                    var res = await Task.Run(() => AppCore.MeasureSpeed());
                    if (res.Ok)
                    {
                        lblStatus.Text = "Прокси работает";
                        lblStatus.ForeColor = _p.ok;
                        dotNode.DotColor = _p.ok;
                        var act = GetActiveProxy();
                        string pName = (act != null && !string.IsNullOrEmpty(act.name)) ? act.name : "Прокси";
                        lblDetail.Text = string.Format("{0} Мбит/с  |  пинг {1} мс  (Cloudflare CDN)", res.Mbps, res.PingMs);
                        lblNodeMeta.Text = string.Format("Активный профиль: {0}", pName);
                    }
                    else
                    {
                        lblStatus.Text = "Ошибка замера скорости";
                        lblStatus.ForeColor = _p.warn;
                        dotNode.DotColor = _p.warn;
                        lblDetail.Text = res.Error;
                    }
                }
                catch (Exception ex)
                {
                    AppCore.Log("BtnSpeed: " + ex.ToString());
                    lblStatus.Text = "Ошибка замера";
                    lblStatus.ForeColor = _p.err;
                    dotNode.DotColor = _p.err;
                }
                finally
                {
                    btnSpeed.Enabled = true;
                    btnSpeed.Text = "Скорость";
                }
            };

            btnAutoProxy.Click += async (s, e) =>
            {
                if (_settings.proxies == null || _settings.proxies.Count == 0) return;
                btnAutoProxy.Enabled = false;
                btnAutoProxy.Text = "…";
                lblStatus.Text = "Поиск самого быстрого прокси…";
                lblStatus.ForeColor = _p.warn;

                var list = _settings.proxies;
                int bestIdx = -1;
                int bestPing = int.MaxValue;
                await Task.Run(() =>
                {
                    var tasks = new List<Task<Tuple<int, DirectInfoResult>>>();
                    for (int i = 0; i < list.Count; i++)
                    {
                        int idx = i;
                        var p = list[i];
                        if (string.IsNullOrEmpty(p.host)) continue;
                        tasks.Add(Task.Run(() =>
                        {
                            var r = AppCore.CheckDirectProxyInfo(p.host, p.port, p.user, p.pass, p.NormalizedProtocol());
                            return Tuple.Create(idx, r);
                        }));
                    }
                    Task.WaitAll(tasks.ToArray());
                    foreach (var t in tasks)
                    {
                        if (t.Result.Item2.Ok && t.Result.Item2.PingMs < bestPing)
                        {
                            bestPing = t.Result.Item2.PingMs;
                            bestIdx = t.Result.Item1;
                        }
                    }
                });

                btnAutoProxy.Enabled = true;
                btnAutoProxy.Text = "Лучший";
                if (bestIdx >= 0)
                {
                    if (bestIdx != _settings.activeProxyIndex)
                    {
                        SwitchActiveProxy(bestIdx);
                        RefreshProxyComboBox();
                    }
                    else
                    {
                        UpdateStatusAsync();
                    }
                }
                else
                {
                    lblStatus.Text = "Нет рабочих прокси";
                    lblStatus.ForeColor = _p.err;
                }
            };

            chkSetAutostart.CheckedChanged += (s, e) =>
            {
                AppCore.SetAutostartEnabled(chkSetAutostart.Checked);
            };

            btnSetExport.Click += (s, e) =>
            {
                using (var dlg = new ExportSettingsDialog(_p))
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    using (var sfd = new SaveFileDialog())
                    {
                        sfd.Title = dlg.EncryptedExport ? "Зашифрованный экспорт настроек ZeroG" : "Безопасный экспорт настроек ZeroG";
                        sfd.Filter = "JSON (*.json)|*.json";
                        sfd.FileName = dlg.EncryptedExport ? "zerog-settings.encrypted.json" : "zerog-settings.nopass.json";
                        if (sfd.ShowDialog(this) == DialogResult.OK)
                        {
                            try
                            {
                                if (dlg.EncryptedExport)
                                    SettingsStorage.ExportEncrypted(_settings, dlg.ExportPassword, sfd.FileName);
                                else
                                    SettingsStorage.ExportStripped(_settings, sfd.FileName);
                                lblSetDataNote.Text = (dlg.EncryptedExport ? "Зашифрованный экспорт сохранён: " : "Экспорт без паролей сохранён: ") + Path.GetFileName(sfd.FileName);
                                lblSetDataNote.ForeColor = _p.ok;
                            }
                            catch (Exception ex) { MessageBox.Show("Ошибка экспорта: " + ex.Message, "ZeroG"); }
                        }
                    }
                }
            };

            btnSetImport.Click += (s, e) =>
            {
                using (var ofd = new OpenFileDialog())
                {
                    ofd.Title = "Импорт настроек ZeroG";
                    ofd.Filter = "JSON (*.json)|*.json";
                    if (ofd.ShowDialog(this) == DialogResult.OK)
                    {
                        try
                        {
                            string raw = File.ReadAllText(ofd.FileName, Encoding.UTF8);
                            string pass = null;
                            if (SecretStore.IsEncryptedExport(raw))
                            {
                                using (var pdlg = new ImportPasswordDialog(_p))
                                {
                                    if (pdlg.ShowDialog(this) != DialogResult.OK) return;
                                    pass = pdlg.Password;
                                }
                            }
                            AppSettings imported;
                            string notice;
                            if (!SettingsStorage.ImportFromText(raw, pass, out imported, out notice))
                            {
                                MessageBox.Show(string.IsNullOrEmpty(notice) ? "Не удалось импортировать настройки." : notice, "ZeroG", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                return;
                            }
                            AppCore.SaveSettings(imported);
                            _settings = AppCore.LoadSettings();
                            _p = Palette.Get(_settings.theme);
                            ApplyTheme();
                            RefreshProxyComboBox();
                            RefreshSavedAppsList();
                            RebuildHomeLaunchers();
                            LoadSettingsPanel();
                            lblSetDataNote.Text = string.IsNullOrEmpty(notice) ? "Настройки импортированы и защищены DPAPI." : notice;
                            lblSetDataNote.ForeColor = string.IsNullOrEmpty(notice) ? _p.ok : _p.warn;
                        }
                        catch (Exception ex) { MessageBox.Show("Ошибка импорта: " + ex.Message, "ZeroG"); }
                    }
                }
            };

            btnCustomizeHome.Click += (s, e) =>
            {
                LoadCustomizePanel();
                SwitchTab(5);
            };

            btnPickInstalledApp.Click += async (s, e) =>
            {
                btnPickInstalledApp.Enabled = false;
                btnPickInstalledApp.Text = "Поиск…";
                var apps = await Task.Run(() => AppCore.ScanInstalledPrograms());
                btnPickInstalledApp.Enabled = true;
                btnPickInstalledApp.Text = "Список…";

                if (apps.Count == 0)
                {
                    MessageBox.Show("Не удалось найти установленные приложения в меню «Пуск».", "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                using (var dlg = new Form())
                {
                    dlg.Text = "Выбрать установленное приложение";
                    dlg.ClientSize = new Size(460, 420);
                    dlg.StartPosition = FormStartPosition.CenterParent;
                    dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                    dlg.MaximizeBox = false;
                    dlg.MinimizeBox = false;
                    dlg.BackColor = _p.bg;
                    dlg.Font = UiFonts.Regular9;
                    dlg.HandleCreated += (ds, de) => UiDraw.ApplyWindowTheme(dlg, _p, _settings.theme == "dark");

                    var inSearch = new UiInput { Location = new Point(16, 14), Size = new Size(428, 28) };
                    inSearch.ApplyPalette(_p);
                    var lb = new UiListBox { Location = new Point(16, 52), Size = new Size(428, 308) };
                    lb.BackColor = _p.inputBg; lb.ItemBackColor = _p.inputBg; lb.ItemForeColor = _p.ink;
                    lb.SubTextColor = _p.muted; lb.SelectedItemBackColor = _p.accent; lb.SelectedItemForeColor = Color.White;

                    var filtered = new List<KeyValuePair<string, string>>(apps);
                    Action refill = () =>
                    {
                        string q = (inSearch.Inner.Text ?? "").Trim().ToLowerInvariant();
                        filtered.Clear();
                        lb.Items.Clear();
                        foreach (var a in apps)
                        {
                            if (q.Length == 0 || a.Key.ToLowerInvariant().Contains(q) || a.Value.ToLowerInvariant().Contains(q))
                            {
                                filtered.Add(a);
                                lb.Items.Add(a.Key + "\n" + a.Value);
                            }
                        }
                        if (lb.Items.Count > 0) lb.SelectedIndex = 0;
                    };
                    refill();
                    inSearch.Inner.TextChanged += (ts, te) => refill();

                    var btnOk = new UiButton { Text = "Выбрать", Location = new Point(262, 372), Size = new Size(92, 32), Radius = 7 };
                    var btnCancel = new UiButton { Text = "Отмена", Location = new Point(360, 372), Size = new Size(84, 32), Radius = 7 };
                    StylePrimaryButton(btnOk); StyleSecondaryButton(btnCancel);

                    Action pick = () =>
                    {
                        int i = lb.SelectedIndex;
                        if (i >= 0 && i < filtered.Count)
                        {
                            tbAppPath.Text = filtered[i].Value;
                            chkChromiumFlag.Checked = AppCore.IsChromiumBrowser(filtered[i].Value);
                            lblRunFeedback.Text = "Выбрано: " + filtered[i].Key;
                            lblRunFeedback.ForeColor = _p.ok;
                            dlg.DialogResult = DialogResult.OK;
                            dlg.Close();
                        }
                    };
                    btnOk.Click += (os, oe) => pick();
                    lb.DoubleClick += (ds, de) => pick();
                    btnCancel.Click += (cs, ce) => dlg.Close();
                    dlg.AcceptButton = btnOk; dlg.CancelButton = btnCancel;
                    dlg.Controls.AddRange(new Control[] { inSearch, lb, btnOk, btnCancel });
                    dlg.ShowDialog(this);
                }
            };

            Action runPatcherAction = async () =>
            {
                string bypassScript = AppCore.FindBypassScript();
                if (string.IsNullOrEmpty(bypassScript))
                {
                    MessageBox.Show("Скрипт bypass\\ag-region-bypass.ps1 не найден.", "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                string app = AppCore.FindAntigravityApp();
                if (string.IsNullOrEmpty(app))
                {
                    MessageBox.Show("Antigravity не найден на этом компьютере.", "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                // Передаём патчеру точный путь к language_server.exe (или его каталог),
                // а не корень установки — иначе патчер рекурсивно перебирает весь
                // каталог Antigravity и может упираться в таймаут.
                string ls = AppCore.FindLanguageServer(app);
                if (string.IsNullOrEmpty(ls)) ls = app;

                bool wasRunning = false;
                try
                {
                    wasRunning = Process.GetProcessesByName("Antigravity").Length > 0
                        || Process.GetProcessesByName("language_server").Length > 0
                        || Process.GetProcessesByName("language_server_windows_x64").Length > 0;
                }
                catch { }

                if (wasRunning)
                {
                    var dr = MessageBox.Show(
                        "Обнаружен запущенный Antigravity.\r\n\r\nЗакрыть его, применить самописный патч (bypass) и запустить обратно через прокси?\r\n(Локальный Xray и интернет не прервутся.)",
                        "Самописный патч региона",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question);
                    if (dr != DialogResult.Yes) return;

                    foreach (var pn in new[] { "Antigravity", "language_server", "language_server_windows_x64" })
                    {
                        foreach (var pr in Process.GetProcessesByName(pn))
                        {
                            try { pr.Kill(); pr.WaitForExit(1500); } catch { }
                        }
                    }
                    await Task.Delay(800);
                }

                btnPatch.Enabled = false;
                btnSrvPatch.Enabled = false;
                lblPatch.Text = "Патч (bypass): выполняется…";
                lblPatch.ForeColor = _p.warn;
                dotPatch.DotColor = _p.warn;

                int exitCode = 1;
                string jsonOut = "";
                string errOut = "";
                bool ok = await Task.Run(() => AppCore.RunCustomBypass(bypassScript, "patch", ls, out exitCode, out jsonOut, out errOut));
                AppCore.Log("CustomBypass exit=" + exitCode + "\r\nSTDOUT: " + jsonOut + "\r\nSTDERR: " + errOut);

                btnPatch.Enabled = true;
                btnSrvPatch.Enabled = true;

                UpdatePatch();
                if (_activeTab == 2) RefreshServicesAsync();

                if (!ok)
                {
                    if (exitCode == 3)
                    {
                        lblPatch.Text = "Сигнатура не найдена (новая версия?)";
                        lblPatch.ForeColor = _p.warn;
                        dotPatch.DotColor = _p.warn;
                    }
                    else if (exitCode == 4)
                    {
                        lblPatch.Text = "Проверка не прошла (файл откачен)";
                        lblPatch.ForeColor = _p.err;
                        dotPatch.DotColor = _p.err;
                    }
                    else
                    {
                        lblPatch.Text = "Ошибка патча (см. Отладку)";
                        lblPatch.ForeColor = _p.err;
                        dotPatch.DotColor = _p.err;
                    }
                    string detail = !string.IsNullOrEmpty(errOut) ? errOut : jsonOut;
                    if (!string.IsNullOrEmpty(detail))
                    {
                        MessageBox.Show("Не удалось применить патч (код " + exitCode + "):\r\n\r\n" + detail,
                            "Antigravity Proxy — bypass", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    return;
                }

                if (wasRunning)
                {
                    try
                    {
                        string agArgs = AppCore.GetAntigravityLaunchArgs(app);
                        if (IsProxyEnabled())
                        {
                            if (!AppCore.TestPort(10809)) AppCore.RestartXray();
                            AppCore.Log("CustomBypass relaunch: " + app + (string.IsNullOrEmpty(agArgs) ? "" : (" " + agArgs)));
                            AppCore.StartWithProxyEnv(app, agArgs);
                        }
                        else
                        {
                            AppCore.Log("CustomBypass relaunch (direct): " + app + (string.IsNullOrEmpty(agArgs) ? "" : (" " + agArgs)));
                            AppCore.StartDirect(app, agArgs);
                        }
                    }
                    catch (Exception ex) { AppCore.Log("CustomBypass relaunch: " + ex.Message); }
                }
            };

            btnPatch.Click += (s, e) => runPatcherAction();
            btnSrvPatch.Click += (s, e) => runPatcherAction();

            Action toggleSysProxyAction = async () =>
            {
                bool current = AppCore.TestSystemProxy();
                if (!current && !IsProxyEnabled())
                {
                    _settings.proxyEnabled = true;
                    AppCore.SaveSettings(_settings);
                    UpdateProxyToggleButton();
                    bool ksOk = await Task.Run(() =>
                    {
                        bool ksOn = _settings.killSwitch != null && _settings.killSwitch.enabled && AppCore.IsRunAsAdmin();
                        bool okPre = true;
                        if (ksOn) okPre = KillSwitchManager.Apply(_settings, GetActiveProxy(), AppCore.TunEnabled && AppCore.TestTunActive(), false, true);
                        EnsureActiveProxySynced();
                        if (ksOn) return KillSwitchManager.Apply(_settings, GetActiveProxy(), AppCore.TunEnabled && AppCore.TestTunActive(), false, true) && okPre;
                        return okPre;
                    });
                    if (!ksOk) NotifyKillSwitchError("Не удалось обновить Kill Switch при включении системного прокси");
                    UpdateKillSwitchUI();
                }
                AppCore.SetSystemProxy(!current, _settings.authBrowserProxy != false && IsProxyEnabled());
                UpdateSysProxyButton();
                UpdateStatusAsync();
                if (_activeTab == 2) RefreshServicesAsync();
            };

            btnSysProxy.Click += (s, e) => toggleSysProxyAction();
            btnSrvToggleSys.Click += (s, e) => toggleSysProxyAction();

            Func<Task> toggleVpnModeAction = async () =>
            {
                var act = GetActiveProxy();
                if (act == null || string.IsNullOrEmpty(act.host))
                {
                    MessageBox.Show("Сначала укажите адрес прокси в «Настройках».", "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                if (!AppCore.TunEnabled)
                {
                    if (!IsProxyEnabled())
                    {
                        _settings.proxyEnabled = true;
                        AppCore.SaveSettings(_settings);
                        UpdateProxyToggleButton();
                    }
                    if (!AppCore.IsRunAsAdmin())
                    {
                        ElevateAndRestart("--enable-tun");
                        return;
                    }

                    btnVpnMode.Enabled = false;
                    btnSrvToggleTun.Enabled = false;
                    btnVpnMode.Text = "Запуск VPN…";
                    btnSrvToggleTun.Text = "Запуск…";

                    AppCore.TunEnabled = true;
                    bool ksApplyOk = true;
                    bool ok = await Task.Run(() =>
                    {
                        bool ksOn = _settings.killSwitch != null && _settings.killSwitch.enabled && AppCore.IsRunAsAdmin();
                        if (ksOn && KillSwitchManager.CurrentState == KillSwitchState.Locked)
                        {
                            ksApplyOk = KillSwitchManager.Apply(_settings, act, false, false, true);
                        }
                        AppCore.WriteXrayConfig(act.host, act.port, act.user, act.pass, act.NormalizedProtocol());
                        bool started = AppCore.RestartXray();
                        if (started && ksOn)
                        {
                            ksApplyOk = KillSwitchManager.Apply(_settings, act, AppCore.TestTunActive(), false, true) && ksApplyOk;
                        }
                        return started;
                    });
                    if (!ksApplyOk) NotifyKillSwitchError("Не удалось обновить Kill Switch при включении TUN");

                    if (!ok)
                    {
                        AppCore.TunEnabled = false;
                        bool ksRollbackOk = await Task.Run(() =>
                        {
                            AppCore.WriteXrayConfig(act.host, act.port, act.user, act.pass, act.NormalizedProtocol());
                            AppCore.RestartXray();
                            if (_settings.killSwitch != null && _settings.killSwitch.enabled)
                            {
                                return KillSwitchManager.Apply(_settings, act, false, false);
                            }
                            return true;
                        });
                        if (!ksRollbackOk) NotifyKillSwitchError("Не удалось восстановить Kill Switch после ошибки TUN");
                        MessageBox.Show("Не удалось включить VPN-режим (TUN):\n" + AppCore.LastXrayError,
                            "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    btnVpnMode.Enabled = true;
                    btnSrvToggleTun.Enabled = true;
                }
                else
                {
                    btnVpnMode.Enabled = false;
                    btnSrvToggleTun.Enabled = false;
                    btnVpnMode.Text = "Отключение…";
                    btnSrvToggleTun.Text = "Стоп…";

                    AppCore.TunEnabled = false;
                    bool ksOk = await Task.Run(() =>
                    {
                        AppCore.WriteXrayConfig(act.host, act.port, act.user, act.pass, act.NormalizedProtocol());
                        AppCore.RestartXray();
                        if (_settings.killSwitch != null && _settings.killSwitch.enabled && AppCore.IsRunAsAdmin())
                        {
                            return KillSwitchManager.Apply(_settings, act, false, false);
                        }
                        return true;
                    });
                    if (!ksOk) NotifyKillSwitchError("Не удалось обновить Kill Switch при отключении TUN");

                    btnVpnMode.Enabled = true;
                    btnSrvToggleTun.Enabled = true;
                }

                UpdateVpnModeButton();
                UpdateKillSwitchUI();
                UpdateStatusAsync();
                if (_activeTab == 2) RefreshServicesAsync();
            };
            _toggleVpnModeAction = toggleVpnModeAction;

            btnVpnMode.Click += async (s, e) => await toggleVpnModeAction();
            btnSrvToggleTun.Click += async (s, e) => await toggleVpnModeAction();

            btnSrvTogglePac.Click += (s, e) =>
            {
                bool next = !(_settings.authBrowserProxy != false);
                _settings.authBrowserProxy = next;
                AppCore.SaveSettings(_settings);
                PacServer.SyncState(next && IsProxyEnabled());
                RefreshServicesAsync();
            };

            // === TAB 1: ANY APP ===
            btnBrowseApp.Click += (s, e) =>
            {
                using (var ofd = new OpenFileDialog())
                {
                    ofd.Title = "Выберите приложение для запуска через прокси";
                    ofd.Filter = "Приложения (*.exe;*.cmd;*.bat)|*.exe;*.cmd;*.bat|Все файлы (*.*)|*.*";
                    if (ofd.ShowDialog(this) == DialogResult.OK)
                    {
                        tbAppPath.Text = ofd.FileName;
                        lblRunFeedback.Text = "";
                    }
                }
            };

            btnRunAny.Click += (s, e) =>
            {
                LaunchCustomApp(tbAppPath.Text.Trim(), tbAppArgs.Text.Trim(), chkChromiumFlag.Checked);
            };

            btnSaveApp.Click += (s, e) =>
            {
                string path = tbAppPath.Text.Trim();
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    lblRunFeedback.Text = "Сначала выберите существующий файл";
                    lblRunFeedback.ForeColor = _p.err;
                    return;
                }
                string name = Path.GetFileNameWithoutExtension(path);
                _settings.customApps.Add(new CustomAppItem
                {
                    name = name,
                    path = path,
                    args = tbAppArgs.Text.Trim(),
                    chromiumFlag = chkChromiumFlag.Checked
                });
                AppCore.SaveSettings(_settings);
                RefreshSavedAppsList();
                lblRunFeedback.Text = "Сохранено: " + name;
                lblRunFeedback.ForeColor = _p.ok;
            };

            btnRunSaved.Click += (s, e) => RunSelectedSavedApp();
            lbSavedApps.DoubleClick += (s, e) => RunSelectedSavedApp();

            btnPinToHome.Click += (s, e) =>
            {
                int idx = lbSavedApps.SelectedIndex;
                if (idx < 0 || idx >= _settings.customApps.Count)
                {
                    lblRunFeedback.Text = "Выберите приложение";
                    lblRunFeedback.ForeColor = _p.warn;
                    return;
                }
                var app = _settings.customApps[idx];
                if (_settings.homeButtons == null) _settings.homeButtons = AppCore.GetDefaultHomeButtons();
                _settings.homeButtons.Add(new HomeButtonItem
                {
                    id = "custom:" + Guid.NewGuid().ToString("N").Substring(0, 8),
                    label = app.name,
                    visible = true,
                    primary = false,
                    customPath = app.path,
                    customArgs = app.args,
                    chromiumFlag = app.chromiumFlag
                });
                AppCore.SaveSettings(_settings);
                RebuildHomeLaunchers();
                lblRunFeedback.Text = "Добавлено на главный";
                lblRunFeedback.ForeColor = _p.ok;
            };

            btnDelSaved.Click += (s, e) =>
            {
                int idx = lbSavedApps.SelectedIndex;
                if (idx < 0 || idx >= _settings.customApps.Count) return;
                _settings.customApps.RemoveAt(idx);
                AppCore.SaveSettings(_settings);
                RefreshSavedAppsList();
                lblRunFeedback.Text = "Удалено из списка";
                lblRunFeedback.ForeColor = _p.muted;
            };

            // === TAB 2: SERVICES ===
            btnSrvRefresh.Click += (s, e) => RefreshServicesAsync();
            btnClearEnv.Click += async (s, e) =>
            {
                btnClearEnv.Enabled = false;
                if (_conflictIsAgUnlocker)
                {
                    btnClearEnv.Text = "Остановка…";
                    await Task.Run(() => AppCore.StopAgUnlocker());
                }
                else
                {
                    btnClearEnv.Text = "Очистка…";
                    await Task.Run(() => AppCore.ClearGlobalProxyEnvVars(false));
                }
                btnClearEnv.Enabled = true;
                RefreshServicesAsync();
            };
            btnCheckUpdate.Click += (s, e) => CheckUpdatesAsync(false);
            btnUpdate.Click += (s, e) =>
            {
                if (_pendingUpdate != null && _pendingUpdate.Available)
                {
                    PromptAndInstallUpdateAsync(_pendingUpdate);
                }
                else
                {
                    CheckUpdatesAsync(false);
                }
            };

            btnSrvRestartXray.Click += async (s, e) =>
            {
                if (!IsProxyEnabled())
                {
                    await ToggleProxyEnabledAction(true);
                    return;
                }
                if (string.IsNullOrEmpty(AppCore.FindXrayExe()))
                {
                    await EnsureXrayInstalledAndStartAsync();
                    RefreshServicesAsync();
                    return;
                }
                btnSrvRestartXray.Enabled = false;
                btnSrvRestartXray.Text = "Запуск…";
                await Task.Run(() =>
                {
                    var act = GetActiveProxy();
                    if (act != null && !string.IsNullOrEmpty(act.host))
                    {
                        AppCore.WriteXrayConfig(act.host, act.port, act.user, act.pass, act.NormalizedProtocol());
                    }
                    AppCore.RestartXray();
                });
                btnSrvRestartXray.Enabled = true;
                btnSrvRestartXray.Text = "Перезапуск";
                RefreshServicesAsync();
                UpdateStatusAsync();
            };
        }

        private void RebuildHomeLaunchers()
        {
            foreach (var b in _homeActionButtons)
            {
                cardLaunch.Controls.Remove(b);
                b.Dispose();
            }
            _homeActionButtons.Clear();

            var list = (_settings.homeButtons != null && _settings.homeButtons.Count > 0)
                ? _settings.homeButtons
                : AppCore.GetDefaultHomeButtons();

            var visible = new List<HomeButtonItem>();
            foreach (var it in list)
            {
                if (it != null && it.visible) visible.Add(it);
            }

            int y = 38;
            int i = 0;
            while (i < visible.Count)
            {
                var item = visible[i];
                if (item.primary)
                {
                    var btn = new UiButton
                    {
                        Text = string.IsNullOrEmpty(item.label) ? item.id : item.label,
                        Location = new Point(14, y),
                        Size = new Size(476, 38),
                        Radius = 7,
                        Font = new Font("Segoe UI Semibold", 9.75f),
                        Tag = item
                    };
                    StylePrimaryButton(btn);
                    btn.Click += (s, e) => ExecuteHomeButton((HomeButtonItem)((Control)s).Tag);
                    cardLaunch.Controls.Add(btn);
                    _homeActionButtons.Add(btn);
                    y += 45;
                    i++;
                }
                else
                {
                    bool hasPair = (i + 1 < visible.Count && !visible[i + 1].primary);
                    if (hasPair)
                    {
                        var btnL = new UiButton
                        {
                            Text = string.IsNullOrEmpty(item.label) ? item.id : item.label,
                            Location = new Point(14, y),
                            Size = new Size(234, 34),
                            Radius = 7,
                            Font = new Font("Segoe UI", 9f),
                            Tag = item
                        };
                        StyleSecondaryButton(btnL);
                        btnL.Click += (s, e) => ExecuteHomeButton((HomeButtonItem)((Control)s).Tag);
                        cardLaunch.Controls.Add(btnL);
                        _homeActionButtons.Add(btnL);

                        var itemR = visible[i + 1];
                        var btnR = new UiButton
                        {
                            Text = string.IsNullOrEmpty(itemR.label) ? itemR.id : itemR.label,
                            Location = new Point(256, y),
                            Size = new Size(234, 34),
                            Radius = 7,
                            Font = new Font("Segoe UI", 9f),
                            Tag = itemR
                        };
                        StyleSecondaryButton(btnR);
                        btnR.Click += (s, e) => ExecuteHomeButton((HomeButtonItem)((Control)s).Tag);
                        cardLaunch.Controls.Add(btnR);
                        _homeActionButtons.Add(btnR);

                        y += 41;
                        i += 2;
                    }
                    else
                    {
                        var btnFull = new UiButton
                        {
                            Text = string.IsNullOrEmpty(item.label) ? item.id : item.label,
                            Location = new Point(14, y),
                            Size = new Size(476, 34),
                            Radius = 7,
                            Font = new Font("Segoe UI", 9f),
                            Tag = item
                        };
                        StyleSecondaryButton(btnFull);
                        btnFull.Click += (s, e) => ExecuteHomeButton((HomeButtonItem)((Control)s).Tag);
                        cardLaunch.Controls.Add(btnFull);
                        _homeActionButtons.Add(btnFull);

                        y += 41;
                        i++;
                    }
                }
            }

            if (visible.Count == 0) y = 48;
            cardLaunch.Size = new Size(504, y + 8);

            bool showSys = (_settings.showPatchCard != false);
            cardSys.Visible = showSys;
            int contentBottom = cardLaunch.Bottom + 14;
            if (showSys)
            {
                cardSys.Location = new Point(18, cardLaunch.Bottom + 10);
                contentBottom = cardSys.Bottom + 14;
            }
            int desiredPanelH = Math.Max(482, contentBottom);
            int maxClientH = Screen.FromControl(this).WorkingArea.Height - 60;
            int desiredClientH = Math.Min(maxClientH, 54 + desiredPanelH);
            if (ClientSize.Height != desiredClientH || ClientSize.Width != 736)
            {
                ClientSize = new Size(736, desiredClientH);
                pnlRail.Size = new Size(188, desiredClientH);
                railBorderRight.Size = new Size(1, desiredClientH);
                lblRailFooter.Location = new Point(16, desiredClientH - 28);
                pnlHome.Size = new Size(540, desiredClientH - 54);
                pnlApps.Size = new Size(540, desiredClientH - 54);
                pnlServices.Size = new Size(540, desiredClientH - 54);
                pnlSettings.Size = new Size(540, desiredClientH - 54);
                pnlDebug.Size = new Size(540, desiredClientH - 54);
                pnlCustomize.Size = new Size(540, desiredClientH - 54);
            }
            cardLaunch.Invalidate();
        }

        private async void ExecuteHomeButton(HomeButtonItem item)
        {
            if (item == null) return;
            bool useProxy = IsProxyEnabled();
            switch (item.id)
            {
                case "antigravity":
                    try
                    {
                        string app = AppCore.FindAntigravityApp();
                        if (string.IsNullOrEmpty(app))
                        {
                            MessageBox.Show("Antigravity не найден на этом компьютере.", "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return;
                        }
                        await Task.Run(() =>
                        {
                            if (useProxy && !AppCore.TestPort(10809)) AppCore.RestartXray();
                            foreach (var p in Process.GetProcessesByName("Antigravity"))
                            {
                                try { p.Kill(); } catch { }
                            }
                        });
                        await Task.Delay(700);
                        string agArgs = AppCore.GetAntigravityLaunchArgs(app);
                        if (useProxy)
                        {
                            AppCore.Log("Launch Antigravity: " + app + (string.IsNullOrEmpty(agArgs) ? "" : (" " + agArgs)));
                            AppCore.StartWithProxyEnv(app, agArgs);
                        }
                        else
                        {
                            AppCore.Log("Launch Antigravity (direct): " + app + (string.IsNullOrEmpty(agArgs) ? "" : (" " + agArgs)));
                            AppCore.StartDirect(app, agArgs);
                        }
                        UpdateStatusAsync();
                    }
                    catch (Exception ex)
                    {
                        lblStatus.Text = "Не удалось запустить: " + ex.Message;
                        lblStatus.ForeColor = _p.err;
                    }
                    break;

                case "aistudio":
                    try
                    {
                        string browser = AppCore.FindBrowser();
                        if (string.IsNullOrEmpty(browser))
                        {
                            MessageBox.Show("Chrome или Edge не найден.", "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return;
                        }
                        if (!Directory.Exists(AppCore.BrowserProfile)) Directory.CreateDirectory(AppCore.BrowserProfile);
                        if (useProxy)
                        {
                            if (!AppCore.TestPort(10809)) AppCore.RestartXray();
                            string args = string.Format("--proxy-server=http://127.0.0.1:10809 --proxy-bypass-list=\"<local>;localhost;127.0.0.1;::1;{0}\" --user-data-dir=\"{1}\" --no-first-run --no-default-browser-check https://aistudio.google.com/", Environment.MachineName, AppCore.BrowserProfile);
                            Process.Start(browser, args);
                        }
                        else
                        {
                            string args = string.Format("--user-data-dir=\"{0}\" --no-first-run --no-default-browser-check https://aistudio.google.com/", AppCore.BrowserProfile);
                            AppCore.StartDirect(browser, args);
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Не удалось открыть браузер: " + ex.Message, "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    break;

                case "chatgpt":
                    try
                    {
                        string browser = AppCore.FindBrowser();
                        if (string.IsNullOrEmpty(browser))
                        {
                            MessageBox.Show("Chrome или Edge не найден.", "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return;
                        }
                        if (!Directory.Exists(AppCore.BrowserProfile)) Directory.CreateDirectory(AppCore.BrowserProfile);
                        if (useProxy)
                        {
                            if (!AppCore.TestPort(10809)) AppCore.RestartXray();
                            string args = string.Format("--proxy-server=http://127.0.0.1:10809 --proxy-bypass-list=\"<local>;localhost;127.0.0.1;::1;{0}\" --user-data-dir=\"{1}\" --no-first-run --no-default-browser-check https://chatgpt.com/", Environment.MachineName, AppCore.BrowserProfile);
                            Process.Start(browser, args);
                        }
                        else
                        {
                            string args = string.Format("--user-data-dir=\"{0}\" --no-first-run --no-default-browser-check https://chatgpt.com/", AppCore.BrowserProfile);
                            AppCore.StartDirect(browser, args);
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Не удалось открыть браузер: " + ex.Message, "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    break;

                case "codex":
                    try
                    {
                        string codex = AppCore.FindCodexApp();
                        if (string.IsNullOrEmpty(codex))
                        {
                            MessageBox.Show("Приложение Codex (OpenAI.Codex / chatgpt-desktop.exe) не найдено.", "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return;
                        }
                        var existing = Process.GetProcessesByName("ChatGPT");
                        var existingCodex = Process.GetProcessesByName("codex");
                        var existingSkydive = Process.GetProcessesByName("Skydive");
                        var existingCua = Process.GetProcessesByName("codex-computer-use-swift");
                        if (!useProxy)
                        {
                            if (existing.Length > 0)
                            {
                                bool runningWithProxy = await Task.Run(() => AppCore.IsCodexRunningWithProxy());
                                if (runningWithProxy)
                                {
                                    var dr = MessageBox.Show(
                                        "Codex / ChatGPT сейчас запущен с параметрами прокси.\r\n\r\nЗакрыть текущие процессы и перезапустить напрямую (без прокси)?",
                                        "Запуск Codex без прокси",
                                        MessageBoxButtons.YesNo,
                                        MessageBoxIcon.Question);
                                    if (dr == DialogResult.Yes)
                                    {
                                        foreach (var pr in existingSkydive) { try { pr.Kill(); pr.WaitForExit(1500); } catch { } }
                                        foreach (var pr in existing) { try { pr.Kill(); pr.WaitForExit(1500); } catch { } }
                                        foreach (var pr in existingCodex) { try { pr.Kill(); pr.WaitForExit(1500); } catch { } }
                                        foreach (var pr in existingCua) { try { pr.Kill(); pr.WaitForExit(1500); } catch { } }
                                        System.Threading.Thread.Sleep(500);
                                    }
                                }
                            }
                            AppCore.ClearCodexProxyEnv();
                            AppCore.Log("Launch Codex (direct): " + codex);
                            AppCore.StartDirect(codex, "", Path.GetDirectoryName(codex));
                            return;
                        }
                        if (!AppCore.TestPort(10809)) AppCore.RestartXray();
                        if (existing.Length > 0 || existingCodex.Length > 0 || existingSkydive.Length > 0)
                        {
                            var dr = MessageBox.Show(
                                "Codex / ChatGPT уже запущен (если он был открыт без прокси, повторный запуск не применит настройки прокси).\r\n\r\nЗакрыть текущие процессы и перезапустить через прокси?",
                                "Перезапуск Codex через прокси",
                                MessageBoxButtons.YesNo,
                                MessageBoxIcon.Question);
                            if (dr == DialogResult.Yes)
                            {
                                foreach (var pr in existingSkydive) { try { pr.Kill(); pr.WaitForExit(1500); } catch { } }
                                foreach (var pr in existing) { try { pr.Kill(); pr.WaitForExit(1500); } catch { } }
                                foreach (var pr in existingCodex) { try { pr.Kill(); pr.WaitForExit(1500); } catch { } }
                                foreach (var pr in existingCua) { try { pr.Kill(); pr.WaitForExit(1500); } catch { } }
                                System.Threading.Thread.Sleep(500);
                            }
                        }
                        AppCore.EnsureCodexProxyEnv();
                        string args = string.Format("--proxy-server=http://127.0.0.1:10809 --proxy-bypass-list=\"<local>;localhost;127.0.0.1;::1;{0}\"", Environment.MachineName);
                        AppCore.Log("Launch Codex: " + codex + " " + args);
                        AppCore.StartWithProxyEnv(codex, args, Path.GetDirectoryName(codex));
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Не удалось запустить Codex: " + ex.Message, "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    break;

                case "skydive":
                    try
                    {
                        string codex = AppCore.FindCodexApp();
                        string skydive = AppCore.FindSkydiveApp();
                        if (string.IsNullOrEmpty(codex) && string.IsNullOrEmpty(skydive))
                        {
                            MessageBox.Show("Приложение Skydive (OpenAI.Codex / Skydive.exe) не найдено.", "ZeroG", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return;
                        }

                        if (!useProxy)
                        {
                            AppCore.ClearCodexProxyEnv();
                            bool killedHooked = false;
                            foreach (var pr in Process.GetProcessesByName("Skydive"))
                            {
                                try
                                {
                                    if (_injectedSkydivePids.Contains(pr.Id))
                                    {
                                        pr.Kill();
                                        pr.WaitForExit(1500);
                                        killedHooked = true;
                                    }
                                }
                                catch { }
                            }
                            if (killedHooked)
                            {
                                _injectedSkydivePids.Clear();
                                System.Threading.Thread.Sleep(300);
                            }
                            var chatProcs = Process.GetProcessesByName("ChatGPT");
                            if (chatProcs.Length > 0)
                            {
                                bool runningWithProxy = await Task.Run(() => AppCore.IsCodexRunningWithProxy());
                                if (runningWithProxy)
                                {
                                    var dr = MessageBox.Show(
                                        "ChatGPT / Codex сейчас запущен с параметрами прокси.\r\n\r\nЗакрыть текущие процессы (ChatGPT, Skydive, Codex) и перезапустить напрямую (без прокси)?",
                                        "Запуск Skydive без прокси",
                                        MessageBoxButtons.YesNo,
                                        MessageBoxIcon.Question);
                                    if (dr == DialogResult.Yes)
                                    {
                                        foreach (var pr in Process.GetProcessesByName("Skydive")) { try { pr.Kill(); pr.WaitForExit(1500); } catch { } }
                                        foreach (var pr in chatProcs) { try { pr.Kill(); pr.WaitForExit(1500); } catch { } }
                                        foreach (var pr in Process.GetProcessesByName("codex")) { try { pr.Kill(); pr.WaitForExit(1500); } catch { } }
                                        foreach (var pr in Process.GetProcessesByName("codex-computer-use-swift")) { try { pr.Kill(); pr.WaitForExit(1500); } catch { } }
                                        System.Threading.Thread.Sleep(500);
                                    }
                                }
                            }
                            if (!string.IsNullOrEmpty(codex))
                            {
                                AppCore.Log("Launch Skydive via Codex (direct): " + codex + " --open-skydive");
                                AppCore.StartDirect(codex, "--open-skydive", Path.GetDirectoryName(codex));
                            }
                            else
                            {
                                AppCore.Log("Launch Skydive direct (no proxy): " + skydive);
                                AppCore.StartDirect(skydive, "", Path.GetDirectoryName(skydive));
                            }
                            return;
                        }

                        if (!AppCore.TestPort(10809) || !AppCore.TestPort(10808)) AppCore.RestartXray();
                        var actP = GetActiveProxy();
                        if (actP != null) AppCore.SyncSkydiveHookConfig(actP.NormalizedProtocol());
                        AppCore.EnsureSkydiveProxyDll();

                        var existingSkydive = Process.GetProcessesByName("Skydive");
                        bool killedUnhooked = false;
                        foreach (var pr in existingSkydive)
                        {
                            try
                            {
                                if (!_injectedSkydivePids.Contains(pr.Id))
                                {
                                    pr.Kill();
                                    pr.WaitForExit(1500);
                                    killedUnhooked = true;
                                }
                            }
                            catch { }
                        }
                        if (killedUnhooked) System.Threading.Thread.Sleep(300);

                        var existingChat = Process.GetProcessesByName("ChatGPT");
                        if (existingChat.Length > 0)
                        {
                            bool alreadyProxied = await Task.Run(() => AppCore.IsCodexRunningWithProxy());
                            if (!alreadyProxied)
                            {
                                var dr = MessageBox.Show(
                                    "ChatGPT / Codex уже запущен без прокси (повторный запуск не применит настройки прокси).\r\n\r\nЗакрыть текущие процессы (ChatGPT, Skydive, Codex) и перезапустить через прокси?",
                                    "Перезапуск Skydive через прокси",
                                    MessageBoxButtons.YesNo,
                                    MessageBoxIcon.Question);
                                if (dr == DialogResult.Yes)
                                {
                                    foreach (var pr in Process.GetProcessesByName("Skydive")) { try { pr.Kill(); pr.WaitForExit(1500); } catch { } }
                                    foreach (var pr in existingChat) { try { pr.Kill(); pr.WaitForExit(1500); } catch { } }
                                    foreach (var pr in Process.GetProcessesByName("codex")) { try { pr.Kill(); pr.WaitForExit(1500); } catch { } }
                                    foreach (var pr in Process.GetProcessesByName("codex-computer-use-swift")) { try { pr.Kill(); pr.WaitForExit(1500); } catch { } }
                                    System.Threading.Thread.Sleep(500);
                                }
                            }
                        }

                        if (_skydiveTimer != null)
                        {
                            _skydiveBurstUntil = DateTime.UtcNow.AddSeconds(8);
                            _skydiveTimer.Interval = 60;
                        }

                        AppCore.EnsureCodexProxyEnv();
                        if (!string.IsNullOrEmpty(codex))
                        {
                            string args = string.Format("--open-skydive --proxy-server=http://127.0.0.1:10809 --proxy-bypass-list=\"<local>;localhost;127.0.0.1;::1;{0}\"", Environment.MachineName);
                            AppCore.Log("Launch Skydive via Codex (hook mode): " + codex + " " + args);
                            AppCore.StartWithProxyEnv(codex, args, Path.GetDirectoryName(codex));
                        }
                        else
                        {
                            AppCore.Log("Launch Skydive direct (hook mode): " + skydive);
                            AppCore.StartWithProxyEnv(skydive, "", Path.GetDirectoryName(skydive));
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Не удалось запустить Skydive: " + ex.Message, "ZeroG", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    break;

                case "telegram":
                    try
                    {
                        string tg = AppCore.FindTelegramApp();
                        if (!useProxy)
                        {
                            if (!string.IsNullOrEmpty(tg))
                                AppCore.StartDirect(tg, "", Path.GetDirectoryName(tg));
                            else
                                MessageBox.Show("Telegram Desktop не найден.", "ZeroG", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return;
                        }
                        if (!AppCore.TestPort(10809) || !AppCore.TestPort(10808)) AppCore.RestartXray();
                        string proxyUrl = "tg://socks?server=127.0.0.1&port=10808";
                        if (!string.IsNullOrEmpty(tg))
                            AppCore.StartWithProxyEnv(tg, "-- \"" + proxyUrl + "\"", Path.GetDirectoryName(tg));
                        else
                            Process.Start(new ProcessStartInfo { FileName = proxyUrl, UseShellExecute = true });
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Не удалось запустить Telegram: " + ex.Message, "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    break;

                case "opencode_gui":
                    try
                    {
                        string oc = AppCore.FindOpenCodeGui();
                        if (string.IsNullOrEmpty(oc))
                        {
                            MessageBox.Show("OpenCode GUI не найден.", "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return;
                        }
                        if (useProxy)
                        {
                            if (!AppCore.TestPort(10809)) AppCore.RestartXray();
                            AppCore.StartWithProxyEnv(oc);
                        }
                        else
                        {
                            AppCore.StartDirect(oc);
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Не удалось запустить OpenCode GUI: " + ex.Message, "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    break;

                case "opencode_cli":
                    try
                    {
                        string oc = AppCore.FindOpenCodeCli();
                        if (string.IsNullOrEmpty(oc))
                        {
                            MessageBox.Show("OpenCode CLI не найден.", "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return;
                        }
                        if (useProxy)
                        {
                            if (!AppCore.TestPort(10809)) AppCore.RestartXray();
                            AppCore.StartWithProxyEnv("powershell.exe", "-NoExit -NoProfile -Command \"& '" + oc + "'\"");
                        }
                        else
                        {
                            AppCore.StartDirect("powershell.exe", "-NoExit -NoProfile -Command \"& '" + oc + "'\"");
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Не удалось запустить OpenCode CLI: " + ex.Message, "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    break;

                default:
                    if (item.IsCustom())
                    {
                        LaunchCustomApp(item.customPath, item.customArgs, item.chromiumFlag);
                    }
                    break;
            }
        }

        private void LaunchCustomApp(string path, string args, bool chromiumFlag)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                lblRunFeedback.Text = "Файл не найден";
                lblRunFeedback.ForeColor = _p.err;
                MessageBox.Show("Укажите существующий файл программы.", "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                bool useProxy = IsProxyEnabled();
                if (useProxy && !AppCore.TestPort(10809)) AppCore.RestartXray();
                string finalArgs = args ?? "";
                if (chromiumFlag)
                {
                    string exeName = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                    string profDir = (exeName == "chrome" || exeName == "msedge")
                        ? AppCore.BrowserProfile
                        : Path.Combine(AppCore.AppRoot, "BrowserProfiles", exeName);
                    if (!Directory.Exists(profDir)) Directory.CreateDirectory(profDir);
                    string flag = useProxy
                        ? string.Format(
                            "--proxy-server=http://127.0.0.1:10809 --proxy-bypass-list=\"<local>;localhost;127.0.0.1;::1;{0}\" --user-data-dir=\"{1}\" --no-first-run --no-default-browser-check",
                            Environment.MachineName, profDir)
                        : string.Format(
                            "--user-data-dir=\"{0}\" --no-first-run --no-default-browser-check",
                            profDir);
                    finalArgs = string.IsNullOrEmpty(finalArgs) ? flag : (flag + " " + finalArgs);
                }
                else if (string.Equals(Path.GetFileName(path), "firefox.exe", StringComparison.OrdinalIgnoreCase))
                {
                    string ffProf = Path.Combine(AppCore.AppRoot, "BrowserProfiles", "firefox");
                    if (!Directory.Exists(ffProf)) Directory.CreateDirectory(ffProf);
                    string userJs = useProxy
                        ? "user_pref(\"network.proxy.type\", 1);\r\n" +
                          "user_pref(\"network.proxy.http\", \"127.0.0.1\");\r\n" +
                          "user_pref(\"network.proxy.http_port\", 10809);\r\n" +
                          "user_pref(\"network.proxy.ssl\", \"127.0.0.1\");\r\n" +
                          "user_pref(\"network.proxy.ssl_port\", 10809);\r\n" +
                          "user_pref(\"network.proxy.socks\", \"127.0.0.1\");\r\n" +
                          "user_pref(\"network.proxy.socks_port\", 10808);\r\n" +
                          "user_pref(\"network.proxy.socks_version\", 5);\r\n" +
                          "user_pref(\"network.proxy.socks_remote_dns\", true);\r\n"
                        : "user_pref(\"network.proxy.type\", 0);\r\n";
                    File.WriteAllText(Path.Combine(ffProf, "user.js"), userJs, new UTF8Encoding(false));
                    string flag = string.Format("-no-remote -profile \"{0}\"", ffProf);
                    finalArgs = string.IsNullOrEmpty(finalArgs) ? flag : (flag + " " + finalArgs);
                }
                if (useProxy)
                    AppCore.StartWithProxyEnv(path, finalArgs, Path.GetDirectoryName(path));
                else
                    AppCore.StartDirect(path, finalArgs, Path.GetDirectoryName(path));
                lblRunFeedback.Text = (useProxy ? "Запущено: " : "Запущено (без прокси): ") + Path.GetFileName(path);
                lblRunFeedback.ForeColor = _p.ok;
            }
            catch (Exception ex)
            {
                lblRunFeedback.Text = "Ошибка запуска";
                lblRunFeedback.ForeColor = _p.err;
                MessageBox.Show("Не удалось запустить приложение: " + ex.Message, "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void RunSelectedSavedApp()
        {
            int idx = lbSavedApps.SelectedIndex;
            if (idx < 0 || idx >= _settings.customApps.Count) return;
            var item = _settings.customApps[idx];
            LaunchCustomApp(item.path, item.args, item.chromiumFlag);
        }

        private void RefreshSavedAppsList()
        {
            lbSavedApps.Items.Clear();
            if (_settings.customApps == null) return;
            foreach (var app in _settings.customApps)
            {
                string extra = app.chromiumFlag ? " [Chromium]" : "";
                lbSavedApps.Items.Add(string.Format("{0}{1}\n{2}", app.name, extra, app.path));
            }
        }

        private void LoadSettingsPanel()
        {
            _setProxies = new List<ProxyItem>();
            foreach (var px in _settings.proxies) _setProxies.Add(px.Clone());
            if (_setProxies.Count == 0) _setProxies.Add(new ProxyItem());
            _setActiveIdx = _settings.activeProxyIndex;
            if (_setActiveIdx < 0 || _setActiveIdx >= _setProxies.Count) _setActiveIdx = 0;
            _setCurrentIdx = _setActiveIdx;
            chkSetAutoUpdate.Checked = (_settings.autoCheckUpdates != false);
            chkSetAuthPac.Checked = (_settings.authBrowserProxy != false);
            lblSetNote.Text = "Проверка выполняется напрямую и не затрагивает активный Xray.";
            lblSetNote.ForeColor = _p.muted;
            LoadKillSwitchPanel();
            RefreshSettingsList(_setCurrentIdx);
            LoadSettingsFields(_setCurrentIdx);
        }

        private void LoadKillSwitchPanel()
        {
            _ksSettingLoad = true;
            try
            {
                var ks = _settings.killSwitch ?? new KillSwitchSettings();
                chkKsEnabled.Checked = ks.enabled;
                string mode = ks.NormalizedMode();
                cbKsMode.SelectedIndex = (mode == "system_tun") ? 1 : ((mode == "system_always") ? 2 : 0);
                int sec = ks.checkIntervalSec;
                string secStr = sec.ToString();
                int idx = cbKsInterval.Items.IndexOf(secStr);
                cbKsInterval.SelectedIndex = (idx >= 0) ? idx : 1;
                chkKsAllowLan.Checked = ks.allowLan;
                chkKsAutoFailover.Checked = ks.autoFailover;
                chkKsStrictExit.Checked = ks.strictKeepOnExit;
                chkKsBuiltIn.Checked = ks.protectBuiltInApps;
                chkKsSavedApps.Checked = ks.protectSavedApps;
                _ksExtraApps = ks.extraApps != null ? new List<string>(ks.extraApps) : new List<string>();
                RefreshKillSwitchAppsList();
                UpdateKillSwitchUI();
            }
            finally
            {
                _ksSettingLoad = false;
            }
        }

        private void SaveKillSwitchFieldsIntoSettings()
        {
            if (_settings.killSwitch == null) _settings.killSwitch = new KillSwitchSettings();
            var ks = _settings.killSwitch;
            ks.enabled = chkKsEnabled.Checked;
            ks.mode = (cbKsMode.SelectedIndex == 1) ? "system_tun" : ((cbKsMode.SelectedIndex == 2) ? "system_always" : "apps");
            int sec = 10;
            if (cbKsInterval.SelectedItem != null) int.TryParse(cbKsInterval.SelectedItem.ToString(), out sec);
            ks.checkIntervalSec = (sec < 5) ? 5 : ((sec > 60) ? 60 : sec);
            ks.allowLan = chkKsAllowLan.Checked;
            ks.autoFailover = chkKsAutoFailover.Checked;
            ks.strictKeepOnExit = chkKsStrictExit.Checked;
            ks.protectBuiltInApps = chkKsBuiltIn.Checked;
            ks.protectSavedApps = chkKsSavedApps.Checked;
            ks.extraApps = new List<string>(_ksExtraApps);
        }

        private async Task EnsureKsInstalledAppsLoadedAsync()
        {
            if (_ksInstalledApps != null || _ksScanningApps) return;
            _ksScanningApps = true;
            if (btnKsScanApps != null) { btnKsScanApps.Enabled = false; btnKsScanApps.Text = "Поиск…"; }
            if (lblKsAppsCount != null) lblKsAppsCount.Text = "Поиск установленных программ…";
            try
            {
                var found = await Task.Run(() => AppCore.ScanInstalledPrograms());
                _ksInstalledApps = found ?? new List<KeyValuePair<string, string>>();
            }
            catch
            {
                _ksInstalledApps = new List<KeyValuePair<string, string>>();
            }
            finally
            {
                _ksScanningApps = false;
                if (btnKsScanApps != null) { btnKsScanApps.Enabled = true; btnKsScanApps.Text = "Найти"; }
                RefreshKillSwitchAppsList();
            }
        }

        private void RefreshKillSwitchAppsList()
        {
            if (lbKsExtraApps == null) return;
            var tempSettings = new AppSettings
            {
                customApps = _settings.customApps,
                killSwitch = new KillSwitchSettings
                {
                    protectBuiltInApps = chkKsBuiltIn.Checked,
                    protectSavedApps = false,
                    extraApps = new List<string>()
                }
            };
            var autoApps = KillSwitchManager.ResolveProtectedApps(tempSettings);
            var selectedSet = new HashSet<string>(_ksExtraApps, StringComparer.OrdinalIgnoreCase);

            var candidates = new List<KeyValuePair<string, string>>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var p in _ksExtraApps)
            {
                if (!string.IsNullOrEmpty(p) && seen.Add(p))
                    candidates.Add(new KeyValuePair<string, string>(Path.GetFileNameWithoutExtension(p), p));
            }
            if (_settings.customApps != null)
            {
                foreach (var ca in _settings.customApps)
                {
                    if (ca != null && !string.IsNullOrEmpty(ca.path) && ca.path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(ca.path))
                    {
                        if (seen.Add(ca.path))
                            candidates.Add(new KeyValuePair<string, string>(string.IsNullOrEmpty(ca.name) ? Path.GetFileNameWithoutExtension(ca.path) : ca.name, ca.path));
                    }
                }
            }
            if (_ksInstalledApps != null)
            {
                foreach (var ia in _ksInstalledApps)
                {
                    if (seen.Add(ia.Value))
                        candidates.Add(ia);
                }
            }

            string q = (tbKsAppSearch != null ? tbKsAppSearch.Text : "").Trim().ToLowerInvariant();
            lbKsExtraApps.BeginUpdate();
            lbKsExtraApps.Items.Clear();
            _ksListPaths.Clear();
            _ksListIsAuto.Clear();

            Func<string, string, string> formatTitle = (display, exePath) =>
            {
                string fn = Path.GetFileName(exePath ?? "").ToLowerInvariant();
                bool isBr = (fn == "chrome.exe" || fn == "msedge.exe" || fn == "firefox.exe" || fn == "brave.exe" || fn == "opera.exe" || fn == "vivaldi.exe" || fn == "browser.exe");
                return (isBr && !display.Contains("[браузер]")) ? (display + " [браузер]") : display;
            };

            // 1. Auto built-in items first (Antigravity + language_server + Codex + OpenCode)
            foreach (var a in autoApps)
            {
                string name = Path.GetFileNameWithoutExtension(a);
                if (q.Length > 0 && !name.ToLowerInvariant().Contains(q) && !a.ToLowerInvariant().Contains(q)) continue;
                lbKsExtraApps.Items.Add(string.Format("[А] {0} (авто)\n{1}", name, a));
                _ksListPaths.Add(a);
                _ksListIsAuto.Add(true);
            }

            // 2. Checked user apps next
            foreach (var c in candidates)
            {
                if (!selectedSet.Contains(c.Value)) continue;
                bool isAuto = false;
                foreach (var a in autoApps) if (string.Equals(a, c.Value, StringComparison.OrdinalIgnoreCase)) { isAuto = true; break; }
                if (isAuto) continue;
                if (q.Length > 0 && !c.Key.ToLowerInvariant().Contains(q) && !c.Value.ToLowerInvariant().Contains(q)) continue;
                lbKsExtraApps.Items.Add(string.Format("[+] {0}\n{1}", formatTitle(c.Key, c.Value), c.Value));
                _ksListPaths.Add(c.Value);
                _ksListIsAuto.Add(false);
            }

            // 3. Unchecked discovered / saved apps below
            foreach (var c in candidates)
            {
                if (selectedSet.Contains(c.Value)) continue;
                bool isAuto = false;
                foreach (var a in autoApps) if (string.Equals(a, c.Value, StringComparison.OrdinalIgnoreCase)) { isAuto = true; break; }
                if (isAuto) continue;
                if (q.Length > 0 && !c.Key.ToLowerInvariant().Contains(q) && !c.Value.ToLowerInvariant().Contains(q)) continue;
                lbKsExtraApps.Items.Add(string.Format("[ ] {0}\n{1}", formatTitle(c.Key, c.Value), c.Value));
                _ksListPaths.Add(c.Value);
                _ksListIsAuto.Add(false);
            }

            lbKsExtraApps.EndUpdate();
            btnKsDelApp.Enabled = false;

            if (lblKsAppsCount != null)
            {
                bool isAppsMode = (cbKsMode == null || cbKsMode.SelectedIndex == 0);
                lblKsAppsCount.Text = isAppsMode
                    ? string.Format("Выбрано: {0}  ·  Авто: {1}  ·  Найдено: {2}", _ksExtraApps.Count, autoApps.Count, _ksInstalledApps != null ? _ksInstalledApps.Count : 0)
                    : "В системном режиме блокируется весь трафик ПК";
            }
        }

        private void SaveSettingsFields()
        {
            if (_setCurrentIdx >= 0 && _setCurrentIdx < _setProxies.Count)
            {
                var cur = _setProxies[_setCurrentIdx];
                cur.name = tbSetName.Text.Trim();
                cur.protocol = (cbSetProto.SelectedIndex == 1) ? "socks" : "http";
                cur.host = tbSetH.Text.Trim();
                cur.port = tbSetPt.Text.Trim();
                cur.user = tbSetU.Text.Trim();
                cur.pass = tbSetPw.Text;
            }
        }

        private void LoadSettingsFields(int idx)
        {
            if (idx >= 0 && idx < _setProxies.Count)
            {
                var cur = _setProxies[idx];
                tbSetName.Text = cur.name ?? "";
                cbSetProto.SelectedIndex = (cur.NormalizedProtocol() == "socks") ? 1 : 0;
                tbSetH.Text = cur.host ?? "";
                tbSetPt.Text = cur.port ?? "";
                tbSetU.Text = cur.user ?? "";
                tbSetPw.Text = cur.pass ?? "";
                UpdateSettingsActiveButton(idx);
            }
        }

        private void UpdateSettingsActiveButton(int idx)
        {
            if (idx == _setActiveIdx)
            {
                btnSetActive.Text = "Текущий активный";
                StylePrimaryButton(btnSetActive);
                btnSetActive.DotColor = Color.White;
            }
            else
            {
                btnSetActive.Text = "Сделать активным";
                btnSetActive.DotColor = Color.Transparent;
                StyleSecondaryButton(btnSetActive);
            }
            btnSetActive.Invalidate();
        }

        private void RefreshSettingsList(int selIdx)
        {
            _updatingSetCb = true;
            try
            {
                cbSetList.Items.Clear();
                for (int i = 0; i < _setProxies.Count; i++)
                {
                    var item = _setProxies[i];
                    string mark = (i == _setActiveIdx) ? "[Активный] " : "";
                    string n = !string.IsNullOrEmpty(item.name) ? item.name : ("Прокси " + (i + 1));
                    string proto = item.NormalizedProtocol().ToUpperInvariant();
                    string h = !string.IsNullOrEmpty(item.host) ? string.Format("{0}://{1}:{2}", proto, item.host, item.port) : "не задан";
                    cbSetList.Items.Add(string.Format("{0}{1} — {2}", mark, n, h));
                }
                if (selIdx >= 0 && selIdx < _setProxies.Count)
                    cbSetList.SelectedIndex = selIdx;
                else if (_setProxies.Count > 0)
                    cbSetList.SelectedIndex = 0;
            }
            finally
            {
                _updatingSetCb = false;
            }
        }

        private async void LoadDebugReportAsync()
        {
            btnDbgRefresh.Enabled = false;
            lblDbgCopied.Text = "";
            tbDbgReport.Text = "Сбор отладочной информации (проверка портов, Xray, патча)…";
            string report = await Task.Run(() => AppCore.BuildDiagnosticsReport(_settings));
            tbDbgReport.Text = report;
            tbDbgReport.SelectionStart = 0;
            tbDbgReport.SelectionLength = 0;
            btnDbgRefresh.Enabled = true;
        }

        private void SwitchTab(int tabIndex)
        {
            _activeTab = tabIndex;
            pnlHome.Visible = (tabIndex == 0);
            pnlApps.Visible = (tabIndex == 1);
            pnlServices.Visible = (tabIndex == 2);
            pnlSettings.Visible = (tabIndex == 3);
            pnlDebug.Visible = (tabIndex == 4);
            pnlCustomize.Visible = (tabIndex == 5);
            pnlKillSwitch.Visible = (tabIndex == 6);
            StyleTabs();
            if (tabIndex == 2) RefreshServicesAsync();
            if (tabIndex == 6)
            {
                LoadKillSwitchPanel();
                var _ = EnsureKsInstalledAppsLoadedAsync();
            }
        }

        private void StyleTabs()
        {
            UiButton[] navItems = { btnTabHome, btnTabApps, btnTabServices, btnTabKillSwitch, btnSettings };
            bool[] activeMap = {
                (_activeTab == 0 || _activeTab == 5),
                (_activeTab == 1),
                (_activeTab == 2),
                (_activeTab == 6),
                (_activeTab == 3 || _activeTab == 4)
            };
            for (int i = 0; i < navItems.Length; i++)
            {
                if (navItems[i] == null) continue;
                bool active = activeMap[i];
                if (active)
                {
                    navItems[i].Fill = _p.card;
                    navItems[i].Hover = _p.card;
                    navItems[i].Pressed = _p.card;
                    navItems[i].ForeColor = _p.ink;
                    navItems[i].BorderColor = _p.border;
                    navItems[i].HoverBorderColor = _p.border;
                    navItems[i].BorderWidth = 1;
                    navItems[i].LeftBarColor = _p.accent;
                    navItems[i].Font = UiFonts.Semibold9;
                }
                else
                {
                    navItems[i].Fill = _p.rail;
                    navItems[i].Hover = _p.elevated;
                    navItems[i].Pressed = _p.secondaryPressed;
                    navItems[i].ForeColor = _p.muted;
                    navItems[i].BorderWidth = 0;
                    navItems[i].LeftBarColor = Color.Transparent;
                    navItems[i].Font = UiFonts.Regular9;
                }
                navItems[i].Invalidate();
            }
        }

        private void StyleSecondaryButton(UiButton b)
        {
            b.Fill = _p.secondaryFill;
            b.Hover = _p.secondaryHover;
            b.Pressed = _p.secondaryPressed;
            b.BorderColor = _p.secondaryBorder;
            b.HoverBorderColor = _p.secondaryHoverBorder;
            b.BorderWidth = 1;
            b.ForeColor = _p.secondaryText;
            b.DisabledFill = _p.disabledFill;
            b.DisabledText = _p.disabledText;
        }

        private void StylePrimaryButton(UiButton b)
        {
            b.Fill = _p.accent;
            b.Hover = _p.accentHover;
            b.Pressed = _p.accentPressed;
            b.BorderWidth = 0;
            b.ForeColor = Color.White;
            b.DisabledFill = _p.disabledFill;
            b.DisabledText = _p.disabledText;
        }

        private void ApplyTheme()
        {
            UiDraw.ApplyWindowTheme(this, _p, _settings.theme == "dark");
            BackColor = _p.bg;
            pnlRail.BackColor = _p.rail;
            railBorderRight.BackColor = _p.border;
            railDivider.BackColor = _p.border;
            lblRailVer.ForeColor = _p.muted;
            lblRailVer.BackColor = Color.Transparent;
            lblRailFooter.ForeColor = _p.muted;
            lblRailFooter.BackColor = Color.Transparent;
            pnlHome.BackColor = _p.bg;
            pnlApps.BackColor = _p.bg;
            pnlServices.BackColor = _p.bg;
            pnlSettings.BackColor = _p.bg;
            pnlKillSwitch.BackColor = _p.bg;
            pnlSetProxies.BackColor = _p.bg;
            pnlSetGeneral.BackColor = _p.bg;
            pnlSetData.BackColor = _p.bg;
            pnlSetSystem.BackColor = _p.bg;
            pnlDebug.BackColor = _p.bg;
            pnlCustomize.BackColor = _p.bg;

            tabBar.FillColor = _p.elevated;
            tabBar.BorderColor = _p.border;

            UiCard[] cards = { cardNode, cardLaunch, cardSys, cardRunAny, cardSavedApps, cardSrvList, cardSrvProcs, cardSetMenu, cardSetProfile, cardSetKsMain, cardSetKsApps, cardSetAppearance, cardSetOpts, cardSetData, cardSetAbout, cardCustList, cardCustEdit };
            foreach (var c in cards)
            {
                c.FillColor = _p.card;
                c.BorderColor = _p.border;
                c.BackColor = _p.card;
            }

            Label[] inkLabels = { lblTitle, lblStatus, lblLaunchTitle, lblRunTitle, lblSavedTitle, lblSrvHttp, lblSrvSocks, lblSrvSys, lblSrvPac, lblSrvPatch, lblSrvTun, lblSrvKs, lblSrvProcsTitle, lblSetTitle, lblSetOptsTitle, lblSetThemeTitle, lblSetExpTitle, lblSetImpTitle, lblSetAppTitle, lblSetDbgTitle, lblKsAppsTitle, lblDbgTitle, lblCustTitle };
            foreach (var l in inkLabels) { l.ForeColor = _p.ink; l.BackColor = Color.Transparent; }

            Label[] mutedLabels = { lblHeaderStatus, lblDetail, lblNodeMeta, lblPatch, lblApp, lblRunPath, lblRunArgs, lblRunFeedback, lblSrvHttpVal, lblSrvSocksVal, lblSrvSysVal, lblSrvPacVal, lblSrvPatchVal, lblSrvTunVal, lblSrvKsVal, lblSrvProcsVal, lblSrvConflict, lblVersion, lblSetNote, lblSetDataNote, lblSetName, lblSetProto, lblSetH, lblSetPt, lblSetU, lblSetPw, lblSetThemeDesc, lblSetPacDesc, lblSetAutostartDesc, lblSetAutoUpdateDesc, lblSetExpDesc, lblSetImpDesc, lblSetAppDesc, lblSetDbgDesc, lblKsState, lblKsMode, lblKsInterval, lblKsAppsCount, lblCustName };
            foreach (var l in mutedLabels) { l.ForeColor = _p.muted; l.BackColor = Color.Transparent; }
            lblDbgCopied.ForeColor = _p.ok;
            lblDbgCopied.BackColor = Color.Transparent;

            chkChromiumFlag.ForeColor = _p.muted;
            chkChromiumFlag.BackColor = Color.Transparent;
            chkSetAutoUpdate.ForeColor = _p.ink;
            chkSetAutoUpdate.BackColor = Color.Transparent;
            chkSetAuthPac.ForeColor = _p.ink;
            chkSetAuthPac.BackColor = Color.Transparent;
            chkSetAutostart.ForeColor = _p.ink;
            chkSetAutostart.BackColor = Color.Transparent;
            CheckBox[] ksChecks = { chkKsEnabled, chkKsAllowLan, chkKsAutoFailover, chkKsStrictExit, chkKsBuiltIn, chkKsSavedApps };
            foreach (var chk in ksChecks)
            {
                if (chk == null) continue;
                chk.ForeColor = _p.ink;
                chk.BackColor = Color.Transparent;
            }
            chkCustVisible.ForeColor = _p.ink;
            chkCustVisible.BackColor = Color.Transparent;
            chkCustPrimary.ForeColor = _p.ink;
            chkCustPrimary.BackColor = Color.Transparent;
            chkCustShowSys.ForeColor = _p.muted;
            chkCustShowSys.BackColor = Color.Transparent;

            UiInput[] inputs = { inAppPath, inAppArgs, inSetName, inSetH, inSetPt, inSetU, inSetPw, inCustLabel, inKsAppSearch };
            foreach (var inp in inputs) { if (inp != null) inp.ApplyPalette(_p); }
            tbDbgReport.BackColor = _p.inputBg;
            tbDbgReport.ForeColor = _p.ink;

            UiListBox[] listBoxes = { lbSavedApps, lbCustItems, lbKsExtraApps };
            foreach (var lb in listBoxes)
            {
                if (lb == null) continue;
                lb.BackColor = _p.inputBg;
                lb.ItemBackColor = _p.inputBg;
                lb.ItemForeColor = _p.ink;
                lb.SubTextColor = _p.muted;
                lb.SelectedItemBackColor = _p.accent;
                lb.SelectedItemForeColor = Color.White;
            }

            UiButton[] secButtons = { btnSettings, btnTheme, btnStatus, btnSpeed, btnAutoProxy, btnCustomizeHome, btnPatch, btnBrowseApp, btnPickInstalledApp, btnSaveApp, btnRunSaved, btnPinToHome, btnDelSaved, btnAddSite, btnSrvRestartXray, btnSrvToggleSys, btnSrvTogglePac, btnSrvPatch, btnSrvToggleTun, btnSrvToggleKs, btnSrvRefresh, btnCheckUpdate, btnClearEnv, btnSetAdd, btnSetDel, btnSetImportUri, btnSetExport, btnSetImport, btnSetTest, btnSetCancel, btnSetDebug, btnKsUnlock, btnKsScanApps, btnKsAddApp, btnKsDelApp, btnDbgBack, btnDbgRefresh, btnDbgOpenLog, btnCustUp, btnCustDown, btnCustAdd, btnCustDel, btnCustReset, btnCustCancel };
            foreach (var b in secButtons) StyleSecondaryButton(b);

            if (btnWinMin != null)
            {
                btnWinMin.Fill = _p.bg;
                btnWinMin.Hover = _p.elevated;
                btnWinMin.Pressed = _p.secondaryPressed;
                btnWinMin.BorderWidth = 0;
                btnWinMin.ForeColor = _p.muted;
                btnWinMin.Invalidate();
            }
            if (btnWinClose != null)
            {
                btnWinClose.Fill = _p.bg;
                btnWinClose.Hover = _p.err;
                btnWinClose.Pressed = Color.FromArgb(185, 28, 28);
                btnWinClose.BorderWidth = 0;
                btnWinClose.ForeColor = _p.muted;
                btnWinClose.Invalidate();
            }

            foreach (var hb in _homeActionButtons)
            {
                var item = hb.Tag as HomeButtonItem;
                if (item != null && item.primary) StylePrimaryButton(hb);
                else StyleSecondaryButton(hb);
            }

            StylePrimaryButton(btnRunAny);
            StylePrimaryButton(btnUpdate);
            StylePrimaryButton(btnSetSave);
            StylePrimaryButton(btnKsApply);
            StylePrimaryButton(btnDbgCopy);
            StylePrimaryButton(btnCustSave);
            UpdateSettingsActiveButton(_setCurrentIdx);

            btnTheme.Text = (_settings.theme == "dark") ? "Светлая" : "Тёмная";
            btnTheme.IconKind = (_settings.theme == "dark") ? UiIconKind.Sun : UiIconKind.Moon;
            if (_tip != null) _tip.SetToolTip(btnTheme, (_settings.theme == "dark") ? "Переключить на светлую тему" : "Переключить на тёмную тему");

            UiComboBox[] combos = { cbActiveProxy, cbSetList, cbSetProto, cbKsMode, cbKsInterval };
            foreach (var cb in combos)
            {
                if (cb == null) continue;
                cb.BackColor = _p.elevated;
                cb.ForeColor = _p.ink;
                cb.ItemBackColor = _p.elevated;
                cb.ItemForeColor = _p.ink;
                cb.SelectedItemBackColor = _p.accent;
                cb.SelectedItemForeColor = Color.White;
                cb.BorderColor = _p.secondaryBorder;
                cb.Invalidate();
            }

            StyleTabs();
            StyleSettingsSubTabs();
            UpdateProxyToggleButton();
            UpdateSysProxyButton();
            UpdateVpnModeButton();
            UpdateKillSwitchUI();
            Invalidate(true);
        }

    }
}
