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
        private void ElevateAndRestart(string extraArg)
        {
            try
            {
                AppCore.SaveSettings(_settings);
                var psi = new ProcessStartInfo
                {
                    FileName = Application.ExecutablePath,
                    Arguments = extraArg,
                    UseShellExecute = true,
                    Verb = "runas"
                };
                Process.Start(psi);
                PacServer.StopAndCleanup();
                if (_trayTimer != null) _trayTimer.Stop();
                if (_ksTimer != null) _ksTimer.Stop();
                if (_skydiveTimer != null) _skydiveTimer.Stop();
                _skipShutdownOnExit = true;
                _isExiting = true;
                if (notifyIcon != null)
                {
                    notifyIcon.Visible = false;
                    notifyIcon.Dispose();
                }
                Application.Exit();
            }
            catch (Exception ex)
            {
                AppCore.Log("ElevateAndRestart(" + extraArg + "): " + ex.Message);
            }
        }

        private void NotifyKillSwitchError(string context)
        {
            string err = string.IsNullOrEmpty(KillSwitchManager.LastError) ? "Неизвестная ошибка Windows Firewall" : KillSwitchManager.LastError;
            AppCore.Log("KS UI Error (" + context + "): " + err);
            try
            {
                if (notifyIcon != null)
                {
                    notifyIcon.ShowBalloonTip(4500, "ZeroG Kill Switch — ОШИБКА", context + ": " + err, ToolTipIcon.Error);
                }
            }
            catch { }
        }

        private void OnNetworkAddressChanged(object sender, EventArgs e)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (IsDisposed) return;
                    if (_netChangeDebounceTimer == null)
                    {
                        _netChangeDebounceTimer = new System.Windows.Forms.Timer { Interval = 2500 };
                        _netChangeDebounceTimer.Tick += async (ts, te) =>
                        {
                            _netChangeDebounceTimer.Stop();
                            var ks = _settings != null ? _settings.killSwitch : null;
                            if (ks == null || !ks.enabled || !AppCore.IsRunAsAdmin()) return;
                            if (KillSwitchManager.CurrentState == KillSwitchState.Disabled || KillSwitchManager.CurrentState == KillSwitchState.Standby) return;
                            bool proxyOn = IsProxyEnabled();
                            bool tunAct = proxyOn && AppCore.TunEnabled && AppCore.TestTunActive();
                            bool lockIt = !proxyOn && ks.NormalizedMode() != "system_tun";
                            AppCore.Log("NetworkChange: re-applying Kill Switch rules for updated interfaces");
                            bool ksOk = await Task.Run(() => KillSwitchManager.Apply(_settings, GetActiveProxy(), tunAct, lockIt, proxyOn));
                            if (!ksOk) NotifyKillSwitchError("Ошибка обновления правил после смены сети");
                            UpdateKillSwitchUI();
                        };
                    }
                    _netChangeDebounceTimer.Stop();
                    _netChangeDebounceTimer.Start();
                }));
            }
            catch { }
        }

        private void InitKillSwitchTimer()
        {
            if (_ksTimer == null)
            {
                _ksTimer = new System.Windows.Forms.Timer();
                _ksTimer.Tick += async (s, e) => await RunKillSwitchWatchdogTickAsync();
                try { NetworkChange.NetworkAddressChanged += OnNetworkAddressChanged; } catch { }
            }
            var ks = _settings.killSwitch ?? new KillSwitchSettings();
            int sec = ks.checkIntervalSec < 5 ? 5 : (ks.checkIntervalSec > 60 ? 60 : ks.checkIntervalSec);
            _ksTimer.Interval = sec * 1000;
            if (ks.enabled && AppCore.IsRunAsAdmin())
            {
                _ksTimer.Start();
            }
            else
            {
                _ksTimer.Stop();
            }
        }

        private async Task ToggleKillSwitchAction()
        {
            var ks = _settings.killSwitch ?? (_settings.killSwitch = new KillSwitchSettings());
            if (KillSwitchManager.CurrentState == KillSwitchState.Locked || (!ks.enabled && KillSwitchManager.HasLingeringLock()))
            {
                await UnlockKillSwitchAction();
                return;
            }

            bool next = !ks.enabled;
            if (next && !AppCore.IsRunAsAdmin())
            {
                ks.enabled = true;
                AppCore.SaveSettings(_settings);
                ElevateAndRestart("--apply-ks");
                return;
            }
            if (!next && KillSwitchManager.HasLingeringLock() && !AppCore.IsRunAsAdmin())
            {
                ElevateAndRestart("--unlock-ks");
                return;
            }

            ks.enabled = next;
            _ksFailCount = 0;
            AppCore.SaveSettings(_settings);
            if (chkKsEnabled != null) chkKsEnabled.Checked = next;

            bool ok = await Task.Run(() =>
            {
                if (next)
                {
                    if (IsProxyEnabled())
                    {
                        EnsureActiveProxySynced();
                        return KillSwitchManager.Apply(_settings, GetActiveProxy(), AppCore.TunEnabled && AppCore.TestTunActive(), false, true);
                    }
                    else
                    {
                        bool lockIt = ks.NormalizedMode() != "system_tun";
                        return KillSwitchManager.Apply(_settings, GetActiveProxy(), false, lockIt, false);
                    }
                }
                else
                {
                    return KillSwitchManager.Disarm();
                }
            });

            if (!ok)
            {
                MessageBox.Show(
                    (next ? "Не удалось применить Kill Switch:\r\n" : "Не удалось полностью отключить Kill Switch:\r\n") + KillSwitchManager.LastError,
                    "ZeroG Kill Switch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            InitKillSwitchTimer();
            UpdateKillSwitchUI();
            UpdateStatusAsync();
            if (_activeTab == 2) RefreshServicesAsync();
        }

        private async Task UnlockKillSwitchAction()
        {
            if (!AppCore.IsRunAsAdmin())
            {
                ElevateAndRestart("--unlock-ks");
                return;
            }
            if (_settings.killSwitch == null) _settings.killSwitch = new KillSwitchSettings();
            _settings.killSwitch.enabled = false;
            _ksFailCount = 0;
            AppCore.SaveSettings(_settings);
            if (chkKsEnabled != null) chkKsEnabled.Checked = false;

            bool ok = await Task.Run(() => KillSwitchManager.Disarm());
            if (!ok)
            {
                MessageBox.Show(
                    "Не удалось полностью восстановить Windows Firewall (файл состояния сохранён для повторной попытки):\r\n" + KillSwitchManager.LastError,
                    "ZeroG Kill Switch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            InitKillSwitchTimer();
            UpdateKillSwitchUI();
            UpdateStatusAsync();
            if (_activeTab == 2) RefreshServicesAsync();
        }

        private async Task RunKillSwitchWatchdogTickAsync()
        {
            if (_ksChecking) return;
            var ks = _settings.killSwitch;
            if (ks == null || !ks.enabled || !AppCore.IsRunAsAdmin()) return;
            if (!IsProxyEnabled()) return;
            if (KillSwitchManager.CurrentState == KillSwitchState.Disabled || KillSwitchManager.CurrentState == KillSwitchState.Standby)
                return;

            _ksChecking = true;
            try
            {
                var act = GetActiveProxy();
                if (act == null || string.IsNullOrEmpty(act.host)) return;

                if (KillSwitchManager.CurrentState == KillSwitchState.Armed)
                {
                    bool healthy = await Task.Run(() =>
                    {
                        bool pOk = AppCore.TestPort(10809, 500);
                        bool tOk = !AppCore.TunEnabled || AppCore.TestTunActive();
                        if (!pOk || !tOk)
                        {
                            AppCore.RestartXray();
                            bool applied = KillSwitchManager.Apply(_settings, act, AppCore.TunEnabled && AppCore.TestTunActive(), false);
                            if (!applied) AppCore.Log("KS Watchdog re-apply failed: " + KillSwitchManager.LastError);
                            pOk = AppCore.TestPort(10809, 500);
                            tOk = !AppCore.TunEnabled || AppCore.TestTunActive();
                        }
                        if (!pOk || !tOk) return false;
                        return AppCore.TestProxyAlive(act.host, act.port, act.user, act.pass, act.NormalizedProtocol(), 7500);
                    });

                    if (healthy)
                    {
                        _ksFailCount = 0;
                        return;
                    }

                    // First confirmation check after 2 seconds
                    await Task.Delay(2000);
                    bool confirm1 = await Task.Run(() =>
                        AppCore.TestPort(10809, 500) &&
                        (!AppCore.TunEnabled || AppCore.TestTunActive()) &&
                        AppCore.TestProxyAlive(act.host, act.port, act.user, act.pass, act.NormalizedProtocol(), 7500));
                    if (confirm1)
                    {
                        _ksFailCount = 0;
                        return;
                    }

                    // Second confirmation check after 3 seconds before firing failover/lockout
                    await Task.Delay(3000);
                    bool confirm2 = await Task.Run(() =>
                        AppCore.TestPort(10809, 500) &&
                        (!AppCore.TunEnabled || AppCore.TestTunActive()) &&
                        AppCore.TestProxyAlive(act.host, act.port, act.user, act.pass, act.NormalizedProtocol(), 7500));
                    if (confirm2)
                    {
                        _ksFailCount = 0;
                        return;
                    }

                    _ksFailCount++;
                    if (ks.autoFailover && _settings.proxies != null && _settings.proxies.Count > 1)
                    {
                        KillSwitchManager.CurrentState = KillSwitchState.Failover;
                        UpdateKillSwitchUI();

                        int backupIdx = await Task.Run(() =>
                        {
                            for (int i = 0; i < _settings.proxies.Count; i++)
                            {
                                if (i == _settings.activeProxyIndex) continue;
                                var cand = _settings.proxies[i];
                                if (cand == null || string.IsNullOrEmpty(cand.host)) continue;
                                if (AppCore.TestProxyAlive(cand.host, cand.port, cand.user, cand.pass, cand.NormalizedProtocol(), 7500))
                                    return i;
                            }
                            return -1;
                        });

                        if (backupIdx >= 0)
                        {
                            var bp = _settings.proxies[backupIdx];
                            _settings.activeProxyIndex = backupIdx;
                            AppCore.SaveSettings(_settings);
                            RefreshProxyComboBox();

                            bool ksOk = await Task.Run(() =>
                            {
                                AppCore.WriteXrayConfig(bp.host, bp.port, bp.user, bp.pass, bp.NormalizedProtocol());
                                bool ok1 = KillSwitchManager.Apply(_settings, bp, AppCore.TunEnabled && AppCore.TestTunActive(), false);
                                AppCore.RestartXray();
                                bool ok2 = KillSwitchManager.Apply(_settings, bp, AppCore.TunEnabled && AppCore.TestTunActive(), false);
                                return ok1 && ok2;
                            });

                            _ksFailCount = 0;
                            UpdateKillSwitchUI();
                            UpdateStatusAsync();
                            if (!ksOk)
                            {
                                NotifyKillSwitchError("Failover выполнен, но правила Firewall не подтверждены");
                            }
                            else
                            {
                                try
                                {
                                    notifyIcon.ShowBalloonTip(3500, "ZeroG Kill Switch",
                                        "Основной прокси недоступен. Переключено на резервный: " + bp.name, ToolTipIcon.Info);
                                }
                                catch { }
                            }
                            return;
                        }
                    }

                    // Fail-Closed Lockout — ONLY claim traffic is blocked after Firewall confirms!
                    bool lockedOk = await Task.Run(() => KillSwitchManager.Apply(_settings, act, AppCore.TunEnabled && AppCore.TestTunActive(), true));
                    if (!lockedOk) KillSwitchManager.KillXrayProcesses();
                    UpdateKillSwitchUI();
                    UpdateStatusAsync();
                    if (lockedOk && KillSwitchManager.CurrentState == KillSwitchState.Locked)
                    {
                        try
                        {
                            notifyIcon.ShowBalloonTip(4500, "ZeroG Kill Switch — БЛОКИРОВКА",
                                "Прокси перестал отвечать. Весь целевой трафик заблокирован (Fail-Closed).", ToolTipIcon.Warning);
                        }
                        catch { }
                    }
                    else
                    {
                        NotifyKillSwitchError("ОШИБКА БЛОКИРОВКИ (Xray остановлен, но Firewall не подтверждён)");
                    }
                }
                else if (KillSwitchManager.CurrentState == KillSwitchState.Locked)
                {
                    int recoveredIdx = await Task.Run(() =>
                    {
                        if (AppCore.TestProxyAlive(act.host, act.port, act.user, act.pass, act.NormalizedProtocol(), 7500))
                            return _settings.activeProxyIndex;
                        if (ks.autoFailover && _settings.proxies != null && _settings.proxies.Count > 1)
                        {
                            for (int i = 0; i < _settings.proxies.Count; i++)
                            {
                                if (i == _settings.activeProxyIndex) continue;
                                var cand = _settings.proxies[i];
                                if (cand == null || string.IsNullOrEmpty(cand.host)) continue;
                                if (AppCore.TestProxyAlive(cand.host, cand.port, cand.user, cand.pass, cand.NormalizedProtocol(), 7500))
                                    return i;
                            }
                        }
                        return -1;
                    });

                    if (recoveredIdx >= 0)
                    {
                        var rp = _settings.proxies[recoveredIdx];
                        if (recoveredIdx != _settings.activeProxyIndex)
                        {
                            _settings.activeProxyIndex = recoveredIdx;
                            AppCore.SaveSettings(_settings);
                            RefreshProxyComboBox();
                        }

                        bool ksOk = await Task.Run(() =>
                        {
                            AppCore.WriteXrayConfig(rp.host, rp.port, rp.user, rp.pass, rp.NormalizedProtocol());
                            bool ok1 = KillSwitchManager.Apply(_settings, rp, AppCore.TunEnabled && AppCore.TestTunActive(), false);
                            AppCore.RestartXray();
                            bool ok2 = KillSwitchManager.Apply(_settings, rp, AppCore.TunEnabled && AppCore.TestTunActive(), false);
                            return ok1 && ok2;
                        });

                        _ksFailCount = 0;
                        UpdateKillSwitchUI();
                        UpdateStatusAsync();
                        if (!ksOk)
                        {
                            NotifyKillSwitchError("Прокси восстановлен, но правила Firewall не подтверждены");
                        }
                        else
                        {
                            try
                            {
                                notifyIcon.ShowBalloonTip(3500, "ZeroG Kill Switch — Восстановлено",
                                    "Связь с прокси восстановлена (" + rp.name + "). Блокировка снята.", ToolTipIcon.Info);
                            }
                            catch { }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AppCore.Log("KS Watchdog tick error: " + ex.Message);
            }
            finally
            {
                _ksChecking = false;
            }
        }

        private void UpdateKillSwitchUI()
        {
            if (btnKillSwitch == null) return;
            var ks = _settings.killSwitch ?? new KillSwitchSettings();
            bool lingering = !ks.enabled && KillSwitchManager.HasLingeringLock();
            bool isAdmin = AppCore.IsRunAsAdmin();
            var st = KillSwitchManager.CurrentState;

            if (lingering)
            {
                btnKillSwitch.Text = "Разблок. сеть!";
                btnKillSwitch.Fill = _p.err;
                btnKillSwitch.Hover = Color.FromArgb(220, 38, 38);
                btnKillSwitch.Pressed = Color.FromArgb(185, 28, 28);
                btnKillSwitch.BorderWidth = 0;
                btnKillSwitch.ForeColor = Color.White;
                btnKillSwitch.DotColor = Color.White;
            }
            else if (!ks.enabled)
            {
                btnKillSwitch.Text = "Kill Switch: выкл";
                StyleSecondaryButton(btnKillSwitch);
                btnKillSwitch.DotColor = _p.muted;
            }
            else if (!isAdmin)
            {
                btnKillSwitch.Text = "Kill Switch: админ";
                StyleSecondaryButton(btnKillSwitch);
                btnKillSwitch.DotColor = _p.warn;
            }
            else if (ks.enabled && !string.IsNullOrEmpty(KillSwitchManager.LastError))
            {
                btnKillSwitch.Text = "Kill Switch: ОШИБКА";
                btnKillSwitch.Fill = _p.err;
                btnKillSwitch.Hover = Color.FromArgb(220, 38, 38);
                btnKillSwitch.Pressed = Color.FromArgb(185, 28, 28);
                btnKillSwitch.BorderWidth = 0;
                btnKillSwitch.ForeColor = Color.White;
                btnKillSwitch.DotColor = Color.White;
            }
            else if (st == KillSwitchState.Locked)
            {
                btnKillSwitch.Text = "Kill Switch: БЛОК";
                btnKillSwitch.Fill = _p.err;
                btnKillSwitch.Hover = Color.FromArgb(220, 38, 38);
                btnKillSwitch.Pressed = Color.FromArgb(185, 28, 28);
                btnKillSwitch.BorderWidth = 0;
                btnKillSwitch.ForeColor = Color.White;
                btnKillSwitch.DotColor = Color.White;
            }
            else if (st == KillSwitchState.Standby)
            {
                btnKillSwitch.Text = "Kill Switch: ждёт TUN";
                StyleSecondaryButton(btnKillSwitch);
                btnKillSwitch.DotColor = _p.warn;
            }
            else if (st == KillSwitchState.Failover)
            {
                btnKillSwitch.Text = "Kill Switch: поиск…";
                StyleSecondaryButton(btnKillSwitch);
                btnKillSwitch.DotColor = _p.warn;
            }
            else
            {
                btnKillSwitch.Text = "Kill Switch: вкл";
                StylePrimaryButton(btnKillSwitch);
                btnKillSwitch.DotColor = Color.White;
            }
            btnKillSwitch.Invalidate();

            if (lblKsState != null && dotKsState != null && btnKsUnlock != null)
            {
                int ruleCnt = KillSwitchManager.CountActiveRules();
                if (lingering)
                {
                    dotKsState.DotColor = _p.err;
                    lblKsState.Text = "Обнаружена блокировка прошлой сессии (" + ruleCnt + " правил)";
                    lblKsState.ForeColor = _p.err;
                    btnKsUnlock.Enabled = true;
                }
                else if (!string.IsNullOrEmpty(KillSwitchManager.LastError))
                {
                    dotKsState.DotColor = _p.err;
                    lblKsState.Text = "Ошибка: " + KillSwitchManager.LastError;
                    lblKsState.ForeColor = _p.err;
                    btnKsUnlock.Enabled = true;
                }
                else if (!ks.enabled)
                {
                    dotKsState.DotColor = _p.muted;
                    lblKsState.Text = "Отключён · трафик идёт без блокировки";
                    lblKsState.ForeColor = _p.muted;
                    btnKsUnlock.Enabled = false;
                }
                else if (!isAdmin)
                {
                    dotKsState.DotColor = _p.warn;
                    lblKsState.Text = "Требуются права администратора (нажмите «Применить защиту»)";
                    lblKsState.ForeColor = _p.warn;
                    btnKsUnlock.Enabled = true;
                }
                else if (st == KillSwitchState.Locked)
                {
                    dotKsState.DotColor = _p.err;
                    lblKsState.Text = !IsProxyEnabled()
                        ? ("БЛОКИРОВКА: прокси отключён вручную (" + ruleCnt + " правил)")
                        : ("БЛОКИРОВКА: прокси недоступен (" + ruleCnt + " правил)");
                    lblKsState.ForeColor = _p.err;
                    btnKsUnlock.Enabled = true;
                }
                else if (st == KillSwitchState.Standby)
                {
                    dotKsState.DotColor = _p.warn;
                    lblKsState.Text = "Ожидание TUN · активируется вместе с VPN на всё";
                    lblKsState.ForeColor = _p.warn;
                    btnKsUnlock.Enabled = true;
                }
                else if (st == KillSwitchState.Failover)
                {
                    dotKsState.DotColor = _p.warn;
                    lblKsState.Text = "Failover: проверка резервного прокси…";
                    lblKsState.ForeColor = _p.warn;
                    btnKsUnlock.Enabled = true;
                }
                else
                {
                    dotKsState.DotColor = _p.ok;
                    lblKsState.Text = string.Format("Активен ({0}) · правил Firewall: {1}", ks.NormalizedMode(), ruleCnt);
                    lblKsState.ForeColor = _p.ok;
                    btnKsUnlock.Enabled = true;
                }
            }
        }

        private bool IsProxyEnabled()
        {
            return _settings == null || _settings.proxyEnabled != false;
        }

        private void UpdateProxyToggleButton()
        {
            if (btnProxyToggle == null) return;
            bool on = IsProxyEnabled();
            btnProxyToggle.Text = on ? "Прокси: вкл" : "Прокси: выкл";
            if (on)
            {
                StylePrimaryButton(btnProxyToggle);
                btnProxyToggle.DotColor = Color.White;
            }
            else
            {
                StyleSecondaryButton(btnProxyToggle);
                btnProxyToggle.DotColor = _p.muted;
            }
            btnProxyToggle.Invalidate();
        }

        private async Task ToggleProxyEnabledAction(bool? forceState = null)
        {
            bool next = forceState.HasValue ? forceState.Value : !IsProxyEnabled();
            bool ksEnabled = _settings.killSwitch != null && _settings.killSwitch.enabled;
            if (!next)
            {
                if (ksEnabled && !AppCore.IsRunAsAdmin())
                {
                    _settings.proxyEnabled = false;
                    AppCore.SaveSettings(_settings);
                    ElevateAndRestart("--disable-proxy");
                    return;
                }

                if (btnProxyToggle != null) btnProxyToggle.Enabled = false;
                _settings.proxyEnabled = false;
                _ksFailCount = 0;
                AppCore.SaveSettings(_settings);

                bool ksOk = await Task.Run(() =>
                {
                    AppCore.StopProxyServices();
                    if (ksEnabled && AppCore.IsRunAsAdmin())
                    {
                        bool lockIt = _settings.killSwitch.NormalizedMode() != "system_tun";
                        return KillSwitchManager.Apply(_settings, GetActiveProxy(), false, lockIt, false);
                    }
                    return true;
                });
                if (!ksOk) NotifyKillSwitchError("Не удалось применить блокировку Kill Switch при выключении прокси");

                _injectedSkydivePids.Clear();
                _skydiveInjectAttempts.Clear();
                if (btnProxyToggle != null) btnProxyToggle.Enabled = true;
            }
            else
            {
                if (btnProxyToggle != null) btnProxyToggle.Enabled = false;
                _settings.proxyEnabled = true;
                AppCore.SaveSettings(_settings);

                if (ksEnabled && !AppCore.IsRunAsAdmin())
                {
                    if (btnProxyToggle != null) btnProxyToggle.Enabled = true;
                    ElevateAndRestart("--apply-ks");
                    return;
                }

                if (string.IsNullOrEmpty(AppCore.FindXrayExe()))
                {
                    if (btnProxyToggle != null) btnProxyToggle.Enabled = true;
                    UpdateProxyToggleButton();
                    await EnsureXrayInstalledAndStartAsync();
                    return;
                }

                bool ksOk = await Task.Run(() =>
                {
                    bool ok1 = true;
                    if (ksEnabled && AppCore.IsRunAsAdmin())
                    {
                        ok1 = KillSwitchManager.Apply(_settings, GetActiveProxy(), AppCore.TunEnabled && AppCore.TestTunActive(), false, true);
                    }
                    EnsureActiveProxySynced();
                    PacServer.SyncState(_settings.authBrowserProxy != false);
                    if (ksEnabled && AppCore.IsRunAsAdmin())
                    {
                        return KillSwitchManager.Apply(_settings, GetActiveProxy(), AppCore.TunEnabled && AppCore.TestTunActive(), false, true) && ok1;
                    }
                    return ok1;
                });
                if (!ksOk) NotifyKillSwitchError("Не удалось подтвердить Kill Switch при включении прокси");
                if (btnProxyToggle != null) btnProxyToggle.Enabled = true;
            }

            InitKillSwitchTimer();
            UpdateProxyToggleButton();
            UpdateSysProxyButton();
            UpdateVpnModeButton();
            UpdateKillSwitchUI();
            UpdateStatusAsync();
            if (_activeTab == 2) RefreshServicesAsync();
        }

        private void UpdateSysProxyButton()
        {
            bool on = AppCore.TestSystemProxy();
            btnSysProxy.Text = on ? "Сис. прокси: вкл" : "Сис. прокси: выкл";
            btnSysProxy.DotColor = on ? _p.ok : _p.muted;
            if (on)
            {
                StylePrimaryButton(btnSysProxy);
                btnSysProxy.DotColor = Color.White;
            }
            else
            {
                StyleSecondaryButton(btnSysProxy);
                btnSysProxy.DotColor = _p.muted;
            }
            btnSysProxy.Invalidate();
        }

        private void UpdateVpnModeButton()
        {
            bool on = AppCore.TunEnabled && AppCore.TestTunActive();
            btnVpnMode.Text = on ? "VPN TUN: вкл" : "VPN TUN: выкл";
            if (on)
            {
                btnVpnMode.Fill = _p.tunActive;
                btnVpnMode.Hover = _p.tunHover;
                btnVpnMode.Pressed = _p.tunPressed;
                btnVpnMode.BorderWidth = 0;
                btnVpnMode.ForeColor = Color.White;
                btnVpnMode.DotColor = Color.White;
            }
            else
            {
                StyleSecondaryButton(btnVpnMode);
                btnVpnMode.DotColor = _p.muted;
            }
            btnVpnMode.Invalidate();
        }

        private ProxyItem GetActiveProxy()
        {
            if (_settings.proxies == null || _settings.proxies.Count == 0) return null;
            int idx = _settings.activeProxyIndex;
            if (idx < 0 || idx >= _settings.proxies.Count) idx = 0;
            return _settings.proxies[idx];
        }

        private void RefreshProxyComboBox()
        {
            if (cbActiveProxy == null) return;
            _updatingProxyCb = true;
            try
            {
                cbActiveProxy.Items.Clear();
                for (int i = 0; i < _settings.proxies.Count; i++)
                {
                    var px = _settings.proxies[i];
                    string n = !string.IsNullOrEmpty(px.name) ? px.name : ("Прокси " + (i + 1));
                    string h = !string.IsNullOrEmpty(px.host) ? string.Format("{0}:{1}", px.host, px.port) : "не настроен";
                    cbActiveProxy.Items.Add(string.Format("{0} ({1})", n, h));
                }
                int idx = _settings.activeProxyIndex;
                if (idx >= 0 && idx < _settings.proxies.Count)
                    cbActiveProxy.SelectedIndex = idx;
                else if (_settings.proxies.Count > 0)
                    cbActiveProxy.SelectedIndex = 0;
            }
            finally
            {
                _updatingProxyCb = false;
            }
        }

        private void EnsureActiveProxySynced()
        {
            try
            {
                var active = GetActiveProxy();
                if (active == null || string.IsNullOrEmpty(active.host)) return;

                bool portOk = AppCore.TestPort(10809);
                var cur = AppCore.GetCurrentXrayServer();

                bool match = (cur != null
                    && cur.NormalizedProtocol() == active.NormalizedProtocol()
                    && (cur.host ?? "") == (active.host ?? "")
                    && (cur.port ?? "") == (active.port ?? "")
                    && (cur.user ?? "") == (active.user ?? "")
                    && (cur.pass ?? "") == (active.pass ?? ""));

                if (!portOk || !match || (AppCore.TunEnabled && !AppCore.TestTunActive()))
                {
                    AppCore.WriteXrayConfig(active.host, active.port, active.user, active.pass, active.NormalizedProtocol());
                    AppCore.RestartXray();
                }
            }
            catch (Exception ex)
            {
                AppCore.Log("EnsureActiveProxySynced: " + ex.Message);
            }
        }

        private async void SwitchActiveProxy(int newIdx)
        {
            if (newIdx < 0 || newIdx >= _settings.proxies.Count) return;
            _settings.activeProxyIndex = newIdx;
            AppCore.SaveSettings(_settings);

            if (!IsProxyEnabled())
            {
                UpdateStatusAsync();
                return;
            }

            var p = _settings.proxies[newIdx];
            if (p != null && !string.IsNullOrEmpty(p.host))
            {
                if (string.IsNullOrEmpty(AppCore.FindXrayExe()))
                {
                    await EnsureXrayInstalledAndStartAsync();
                    return;
                }
                lblStatus.Text = "Переключение узла…";
                lblStatus.ForeColor = _p.warn;
                dotNode.DotColor = _p.warn;
                dotHeader.DotColor = _p.warn;
                lblHeaderStatus.Text = "Переключение прокси…";
                Update();

                bool ksOk = await Task.Run(() =>
                {
                    AppCore.WriteXrayConfig(p.host, p.port, p.user, p.pass, p.NormalizedProtocol());
                    bool ok1 = true;
                    if (_settings.killSwitch != null && _settings.killSwitch.enabled && AppCore.IsRunAsAdmin())
                    {
                        ok1 = KillSwitchManager.Apply(_settings, p, AppCore.TunEnabled && AppCore.TestTunActive(), false);
                    }
                    AppCore.RestartXray();
                    if (_settings.killSwitch != null && _settings.killSwitch.enabled && AppCore.IsRunAsAdmin())
                    {
                        return KillSwitchManager.Apply(_settings, p, AppCore.TunEnabled && AppCore.TestTunActive(), false) && ok1;
                    }
                    return ok1;
                });
                if (!ksOk) NotifyKillSwitchError("Не удалось обновить Kill Switch при переключении прокси");

                UpdateKillSwitchUI();
                UpdateStatusAsync();
                if (_activeTab == 2) RefreshServicesAsync();
            }
        }

        private async Task EnsureXrayInstalledAndStartAsync()
        {
            btnStatus.Enabled = false;
            btnSrvRestartXray.Enabled = false;
            lblStatus.Text = "Установка Xray-core…";
            lblStatus.ForeColor = _p.warn;
            dotNode.DotColor = _p.warn;
            dotHeader.DotColor = _p.warn;
            lblHeaderStatus.Text = "Загрузка Xray-core…";
            lblDetail.Text = "Подключение к GitHub Releases…";
            lblNodeMeta.Text = "";

            var act = GetActiveProxy();
            bool ok = await Task.Run(() => AppCore.DownloadXray(act, msg =>
            {
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        lblDetail.Text = msg;
                        lblSrvHttpVal.Text = msg;
                    }));
                }
                catch { }
            }));

            if (ok)
            {
                lblStatus.Text = "Запуск Xray-core…";
                lblDetail.Text = "Применяю настройки прокси…";
                bool ksOk = await Task.Run(() =>
                {
                    if (act != null && !string.IsNullOrEmpty(act.host))
                    {
                        bool ksOn = _settings.killSwitch != null && _settings.killSwitch.enabled && AppCore.IsRunAsAdmin();
                        bool ok1 = true;
                        if (ksOn) ok1 = KillSwitchManager.Apply(_settings, act, AppCore.TunEnabled && AppCore.TestTunActive(), false, true);
                        AppCore.WriteXrayConfig(act.host, act.port, act.user, act.pass, act.NormalizedProtocol());
                        AppCore.RestartXray();
                        if (ksOn) return KillSwitchManager.Apply(_settings, act, AppCore.TunEnabled && AppCore.TestTunActive(), false, true) && ok1;
                    }
                    return true;
                });
                if (!ksOk) NotifyKillSwitchError("Не удалось подтвердить Kill Switch после установки Xray");
                UpdateKillSwitchUI();
            }
            else
            {
                lblStatus.Text = "Не удалось скачать Xray-core";
                lblStatus.ForeColor = _p.err;
                dotNode.DotColor = _p.err;
                dotHeader.DotColor = _p.err;
                lblDetail.Text = AppCore.LastXrayError;
                MessageBox.Show(AppCore.LastXrayError + "\r\n\r\nВы также можете скачать Xray-windows-64.zip вручную и положить xray.exe в:\r\n" + AppCore.XrayDir,
                    "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            btnStatus.Enabled = true;
            btnSrvRestartXray.Enabled = true;
            UpdateStatusAsync();
            if (_activeTab == 2) RefreshServicesAsync();
        }

        private async void UpdateStatusAsync()
        {
            var active = GetActiveProxy();
            string proxyName = (active != null && !string.IsNullOrEmpty(active.name)) ? active.name : "Прокси";
            string proto = (active != null) ? active.NormalizedProtocol().ToUpperInvariant() : "HTTP";
            string where = (active != null && !string.IsNullOrEmpty(active.host)) ? string.Format("{0}:{1}", active.host, active.port) : "не задан";

            if (KillSwitchManager.CurrentState == KillSwitchState.Locked && string.IsNullOrEmpty(KillSwitchManager.LastError))
            {
                if (!IsProxyEnabled())
                {
                    lblStatus.Text = "Прокси выключен · Kill Switch БЛОК";
                    lblDetail.Text = "Прокси отключён вручную, Kill Switch блокирует трафик. Включите прокси или отключите Kill Switch.";
                }
                else
                {
                    lblStatus.Text = "Kill Switch: СЕТЬ ЗАБЛОКИРОВАНА";
                    lblDetail.Text = "Ожидание восстановления прокси или нажмите «Разблокировать»";
                }
                lblStatus.ForeColor = _p.err;
                dotNode.DotColor = _p.err;
                dotHeader.DotColor = _p.err;
                lblHeaderStatus.Text = "Kill Switch: трафик заблокирован";
                lblNodeMeta.Text = string.Format("{0} ({1} · {2})", proxyName, proto, where);
                UpdateTrayIcon(TrayStatus.Err, "ZeroG — Kill Switch БЛОКИРОВКА");
                return;
            }

            if (!IsProxyEnabled())
            {
                bool ksOn = _settings.killSwitch != null && _settings.killSwitch.enabled;
                lblStatus.Text = "Прокси отключён (прямой режим)";
                lblStatus.ForeColor = _p.muted;
                dotNode.DotColor = _p.muted;
                dotHeader.DotColor = _p.muted;
                lblHeaderStatus.Text = "Прямое соединение (без прокси)";
                lblDetail.Text = ksOn
                    ? "Xray, системный прокси и PAC выключены · Kill Switch включён"
                    : "Xray, системный прокси и PAC выключены";
                lblNodeMeta.Text = "Все кнопки запуска открывают приложения напрямую";
                btnStatus.Text = "Обновить";
                StyleSecondaryButton(btnStatus);
                btnStatus.Invalidate();
                UpdateTrayIcon(TrayStatus.Disabled, "ZeroG — Прокси отключён (прямой режим)");
                return;
            }

            if (string.IsNullOrEmpty(AppCore.FindXrayExe()))
            {
                lblStatus.Text = "Не установлен Xray-core";
                lblStatus.ForeColor = _p.warn;
                dotNode.DotColor = _p.warn;
                dotHeader.DotColor = _p.warn;
                lblHeaderStatus.Text = "Требуется xray.exe";
                lblDetail.Text = "Нажмите «Скачать Xray» для автоматической установки";
                lblNodeMeta.Text = "Папка: " + AppCore.XrayDir;
                btnStatus.Text = "Скачать Xray";
                StylePrimaryButton(btnStatus);
                btnStatus.Invalidate();
                UpdateTrayIcon(TrayStatus.Warn, "Antigravity Proxy — требуется Xray");
                return;
            }
            else
            {
                btnStatus.Text = "Обновить";
                StyleSecondaryButton(btnStatus);
                btnStatus.Invalidate();
            }

            if (!AppCore.TestPort(10809))
            {
                lblStatus.Text = "Прокси не запущен";
                lblStatus.ForeColor = _p.err;
                dotNode.DotColor = _p.err;
                dotHeader.DotColor = _p.err;
                lblHeaderStatus.Text = "Xray остановлен";
                lblDetail.Text = !string.IsNullOrEmpty(AppCore.LastXrayError)
                    ? AppCore.LastXrayError
                    : "Откройте «Настройки» и сохраните параметры прокси";
                lblNodeMeta.Text = string.Format("{0} ({1} · {2})", proxyName, proto, where);
                UpdateTrayIcon(TrayStatus.Err, "Antigravity Proxy — Остановлен");
                return;
            }

            lblStatus.Text = "Проверка соединения…";
            lblStatus.ForeColor = _p.warn;
            dotNode.DotColor = _p.warn;
            dotHeader.DotColor = _p.warn;
            lblHeaderStatus.Text = "Xray :10809 · проверка…";
            UpdateTrayIcon(TrayStatus.Warn, "Antigravity Proxy — Проверка…");

            var res = await Task.Run(() => AppCore.CheckDirectProxyInfo("127.0.0.1", "10809", "", "", "http"));
            if (res.Ok)
            {
                lblStatus.Text = "Прокси работает";
                lblStatus.ForeColor = _p.ok;
                dotNode.DotColor = _p.ok;
                dotHeader.DotColor = _p.ok;
                string loc = string.IsNullOrEmpty(res.Country) ? "" : string.Format(" · {0}, {1}", res.Country, res.City);
                lblHeaderStatus.Text = string.Format("Xray активен · {0} ({1} мс)", res.Ip, res.PingMs);
                lblDetail.Text = string.Format("{0}{1}  |  {2} мс", res.Ip, loc, res.PingMs);
                lblNodeMeta.Text = string.Format("{0} ({1} · {2})", proxyName, proto, where);
                string tip = string.Format("Antigravity Proxy — Работает ({0}, {1} мс)", res.Ip, res.PingMs);
                UpdateTrayIcon(TrayStatus.Ok, tip);
            }
            else
            {
                lblStatus.Text = "Xray запущен, выход не отвечает";
                lblStatus.ForeColor = _p.warn;
                dotNode.DotColor = _p.warn;
                dotHeader.DotColor = _p.warn;
                lblHeaderStatus.Text = "Xray :10809 · нет ответа выхода";
                lblDetail.Text = string.Format("{0} ({1} · {2})", proxyName, proto, where);
                lblNodeMeta.Text = res.Error ?? "";
                UpdateTrayIcon(TrayStatus.Warn, "Antigravity Proxy — нет ответа выхода");
            }
        }

        private async void UpdatePatch()
        {
            lblPatch.Text = "Патч: проверка…";
            lblPatch.ForeColor = _p.muted;
            dotPatch.DotColor = _p.muted;

            var result = await Task.Run(() =>
            {
                string app = AppCore.FindAntigravityApp();
                bool? patched = null;
                if (!string.IsNullOrEmpty(app))
                {
                    patched = AppCore.TestAntigravityPatched(app);
                }
                return Tuple.Create(app, patched);
            });

            string foundApp = result.Item1;
            bool? isPatched = result.Item2;

            if (!string.IsNullOrEmpty(foundApp))
            {
                lblApp.Text = foundApp;
                lblApp.ForeColor = _p.muted;
                if (isPatched == true) { lblPatch.Text = "Патч применён"; lblPatch.ForeColor = _p.ok; dotPatch.DotColor = _p.ok; }
                else if (isPatched == false) { lblPatch.Text = "Патч не применён"; lblPatch.ForeColor = _p.err; dotPatch.DotColor = _p.err; }
                else { lblPatch.Text = "Патч: не удалось проверить"; lblPatch.ForeColor = _p.muted; dotPatch.DotColor = _p.muted; }
            }
            else
            {
                lblApp.Text = "Antigravity не найден в системе";
                lblApp.ForeColor = _p.err;
                lblPatch.Text = "language_server.exe не найден";
                lblPatch.ForeColor = _p.muted;
                dotPatch.DotColor = _p.muted;
            }
        }

        private async void RefreshServicesAsync()
        {
            btnSrvRefresh.Enabled = false;
            var snap = await Task.Run(() => AppCore.CollectServices());
            btnSrvRefresh.Enabled = true;

            // 1. Xray HTTP
            if (!snap.XrayInstalled)
            {
                dotSrvHttp.DotColor = _p.warn;
                lblSrvHttpVal.Text = "Не установлен xray.exe (нажмите «Скачать Xray»)";
                lblSrvHttpVal.ForeColor = _p.warn;
                btnSrvRestartXray.Text = "Скачать Xray";
            }
            else if (!IsProxyEnabled() && !snap.XrayHttpUp)
            {
                dotSrvHttp.DotColor = _p.muted;
                lblSrvHttpVal.Text = "Отключён (прямой режим)";
                lblSrvHttpVal.ForeColor = _p.muted;
                btnSrvRestartXray.Text = "Включить";
            }
            else if (snap.XrayHttpUp)
            {
                dotSrvHttp.DotColor = _p.ok;
                lblSrvHttpVal.Text = snap.XrayPid > 0
                    ? string.Format("Работает · 127.0.0.1:10809 · PID {0}", snap.XrayPid)
                    : "Работает · 127.0.0.1:10809";
                lblSrvHttpVal.ForeColor = _p.ok;
                btnSrvRestartXray.Text = "Перезапуск";
            }
            else
            {
                dotSrvHttp.DotColor = _p.err;
                lblSrvHttpVal.Text = !string.IsNullOrEmpty(AppCore.LastXrayError)
                    ? ("Остановлен · " + AppCore.LastXrayError)
                    : "Остановлен (порт 10809 не слушается)";
                lblSrvHttpVal.ForeColor = _p.err;
                btnSrvRestartXray.Text = "Перезапуск";
            }

            // 2. Xray SOCKS5
            if (snap.XraySocksUp)
            {
                dotSrvSocks.DotColor = _p.ok;
                lblSrvSocksVal.Text = "Работает · 127.0.0.1:10808 (TCP + UDP)";
                lblSrvSocksVal.ForeColor = _p.ok;
            }
            else if (!IsProxyEnabled())
            {
                dotSrvSocks.DotColor = _p.muted;
                lblSrvSocksVal.Text = "Отключён (прямой режим)";
                lblSrvSocksVal.ForeColor = _p.muted;
            }
            else
            {
                dotSrvSocks.DotColor = _p.err;
                lblSrvSocksVal.Text = "Остановлен (порт 10808 не слушается)";
                lblSrvSocksVal.ForeColor = _p.err;
            }

            // 3. System Proxy
            bool ourSys = snap.SysProxyOn && snap.SysProxyServer.Contains("10809");
            if (ourSys)
            {
                dotSrvSys.DotColor = _p.ok;
                lblSrvSysVal.Text = "Включён · " + snap.SysProxyServer;
                lblSrvSysVal.ForeColor = _p.ok;
                btnSrvToggleSys.Text = "Выключить";
            }
            else if (snap.SysProxyOn)
            {
                dotSrvSys.DotColor = _p.warn;
                lblSrvSysVal.Text = "Сторонний прокси · " + snap.SysProxyServer;
                lblSrvSysVal.ForeColor = _p.warn;
                btnSrvToggleSys.Text = "Переключить";
            }
            else
            {
                dotSrvSys.DotColor = _p.muted;
                lblSrvSysVal.Text = "Выключен (прямое соединение Windows)";
                lblSrvSysVal.ForeColor = _p.muted;
                btnSrvToggleSys.Text = "Включить";
            }

            // 3b. Browser Auth PAC
            if (ourSys)
            {
                dotSrvPac.DotColor = _p.ok;
                lblSrvPacVal.Text = "Не требуется (включён полный системный прокси)";
                lblSrvPacVal.ForeColor = _p.muted;
                btnSrvTogglePac.Text = (_settings.authBrowserProxy != false) ? "Выключить" : "Включить";
            }
            else if (snap.PacRunning && PacServer.IsOurAutoConfig(snap.AutoConfigUrl))
            {
                dotSrvPac.DotColor = _p.ok;
                lblSrvPacVal.Text = string.Format("Активен · :{0} (Google / Antigravity / ChatGPT)", snap.PacPort);
                lblSrvPacVal.ForeColor = _p.ok;
                btnSrvTogglePac.Text = "Выключить";
            }
            else if (!string.IsNullOrEmpty(snap.AutoConfigUrl) && !PacServer.IsOurAutoConfig(snap.AutoConfigUrl))
            {
                dotSrvPac.DotColor = _p.warn;
                lblSrvPacVal.Text = "Сторонний PAC: " + snap.AutoConfigUrl;
                lblSrvPacVal.ForeColor = _p.warn;
                btnSrvTogglePac.Text = "Включить";
            }
            else
            {
                dotSrvPac.DotColor = _p.muted;
                lblSrvPacVal.Text = "Выключен (браузер открывает вход напрямую)";
                lblSrvPacVal.ForeColor = _p.muted;
                btnSrvTogglePac.Text = "Включить";
            }

            // 5. Patch
            if (snap.PatchApplied == true)
            {
                dotSrvPatch.DotColor = _p.ok;
                lblSrvPatchVal.Text = "Применён (language_server.exe)";
                lblSrvPatchVal.ForeColor = _p.ok;
            }
            else if (snap.PatchApplied == false)
            {
                dotSrvPatch.DotColor = _p.err;
                lblSrvPatchVal.Text = "Не применён";
                lblSrvPatchVal.ForeColor = _p.err;
            }
            else
            {
                dotSrvPatch.DotColor = _p.muted;
                lblSrvPatchVal.Text = string.IsNullOrEmpty(snap.AntigravityPath) ? "Antigravity не найден" : "Не удалось проверить";
                lblSrvPatchVal.ForeColor = _p.muted;
            }

            // 5b. TUN VPN
            if (snap.TunActive)
            {
                dotSrvTun.DotColor = _p.ok;
                lblSrvTunVal.Text = "Активен · AntigravityTUN (весь трафик ПК)";
                lblSrvTunVal.ForeColor = _p.ok;
                btnSrvToggleTun.Text = "Выключить";
            }
            else
            {
                dotSrvTun.DotColor = _p.muted;
                lblSrvTunVal.Text = AppCore.IsRunAsAdmin() ? "Выключен" : "Выключен (потребуются права админа)";
                lblSrvTunVal.ForeColor = _p.muted;
                btnSrvToggleTun.Text = "Включить";
            }

            // 5c. Kill Switch
            var ksSnap = KillSwitchManager.GetSnapshot(_settings);
            if (ksSnap.HasLingeringLock)
            {
                dotSrvKs.DotColor = _p.err;
                lblSrvKsVal.Text = string.Format("Остаточная блокировка ({0} правил)", ksSnap.ActiveRulesCount);
                lblSrvKsVal.ForeColor = _p.err;
                btnSrvToggleKs.Text = "Разблокировать";
            }
            else if (_settings.killSwitch == null || !_settings.killSwitch.enabled)
            {
                dotSrvKs.DotColor = _p.muted;
                lblSrvKsVal.Text = "Отключён";
                lblSrvKsVal.ForeColor = _p.muted;
                btnSrvToggleKs.Text = "Включить";
            }
            else if (ksSnap.RequiresAdmin)
            {
                dotSrvKs.DotColor = _p.warn;
                lblSrvKsVal.Text = "Требуются права администратора";
                lblSrvKsVal.ForeColor = _p.warn;
                btnSrvToggleKs.Text = "Включить";
            }
            else if (_settings.killSwitch != null && _settings.killSwitch.enabled && !string.IsNullOrEmpty(ksSnap.LastError))
            {
                dotSrvKs.DotColor = _p.err;
                lblSrvKsVal.Text = "Ошибка: " + ksSnap.LastError;
                lblSrvKsVal.ForeColor = _p.err;
                btnSrvToggleKs.Text = "Разблокировать";
            }
            else if (ksSnap.State == KillSwitchState.Locked)
            {
                dotSrvKs.DotColor = _p.err;
                lblSrvKsVal.Text = !IsProxyEnabled()
                    ? string.Format("БЛОКИРОВКА (прокси выключен) · {0} ({1} правил)", ksSnap.Mode, ksSnap.ActiveRulesCount)
                    : string.Format("БЛОКИРОВКА · {0} ({1} правил)", ksSnap.Mode, ksSnap.ActiveRulesCount);
                lblSrvKsVal.ForeColor = _p.err;
                btnSrvToggleKs.Text = "Разблокировать";
            }
            else if (ksSnap.State == KillSwitchState.Standby)
            {
                dotSrvKs.DotColor = _p.warn;
                lblSrvKsVal.Text = "Ожидание TUN (активируется с VPN на всё)";
                lblSrvKsVal.ForeColor = _p.warn;
                btnSrvToggleKs.Text = "Выключить";
            }
            else
            {
                dotSrvKs.DotColor = _p.ok;
                lblSrvKsVal.Text = string.Format("Активен ({0}) · правил: {1}", ksSnap.Mode, ksSnap.ActiveRulesCount);
                lblSrvKsVal.ForeColor = _p.ok;
                btnSrvToggleKs.Text = "Выключить";
            }

            // 6. Active Processes
            var activeList = new List<string>();
            if (snap.AntigravityRunning) activeList.Add("Antigravity");
            if (snap.LanguageServerRunning) activeList.Add("language_server");
            if (snap.TelegramRunning) activeList.Add("Telegram");
            if (snap.OpenCodeRunning) activeList.Add("OpenCode");
            if (snap.CodexRunning) activeList.Add("Codex");
            if (snap.SkydiveRunning) activeList.Add("Skydive");

            if (activeList.Count > 0)
            {
                dotSrvProcs.DotColor = _p.ok;
                lblSrvProcsVal.Text = "Запущены: " + string.Join(", ", activeList.ToArray());
                lblSrvProcsVal.ForeColor = _p.ink;
            }
            else
            {
                dotSrvProcs.DotColor = _p.muted;
                lblSrvProcsVal.Text = "Клиентские приложения сейчас не запущены";
                lblSrvProcsVal.ForeColor = _p.muted;
            }

            bool hasGlobalEnv = (snap.GlobalProxyEnvVars != null && snap.GlobalProxyEnvVars.Count > 0);

            if (snap.AgUnlockerConflict)
            {
                _conflictIsAgUnlocker = true;
                btnClearEnv.Text = "Остановить";
                btnClearEnv.Visible = true;
                lblSrvConflict.Text = "Найден ag_dns (AGUnlocker) — конфликт";
                lblSrvConflict.ForeColor = _p.warn;
            }
            else if (hasGlobalEnv)
            {
                _conflictIsAgUnlocker = false;
                btnClearEnv.Text = "Очистить Env";
                btnClearEnv.Visible = true;
                lblSrvConflict.Text = "Глобальные Env: " + string.Join(", ", snap.GlobalProxyEnvVars.ToArray());
                lblSrvConflict.ForeColor = _p.warn;
            }
            else
            {
                _conflictIsAgUnlocker = false;
                btnClearEnv.Visible = false;
                lblSrvConflict.Text = "Конфликтующих служб и глобальных Env не обнаружено";
                lblSrvConflict.ForeColor = _p.muted;
            }
        }

        private async void CheckUpdatesAsync(bool silent)
        {
            if (btnCheckUpdate != null)
            {
                btnCheckUpdate.Enabled = false;
                if (!silent) btnCheckUpdate.Text = "Проверка…";
            }

            var info = await Task.Run(() => AppCore.CheckForUpdates());

            if (btnCheckUpdate != null)
            {
                btnCheckUpdate.Enabled = true;
                btnCheckUpdate.Text = "Проверить обновления";
            }

            if (info == null) return;

            if (!string.IsNullOrEmpty(info.Error))
            {
                if (!silent)
                {
                    MessageBox.Show(info.Error, "Обновления — Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return;
            }

            if (info.Available)
            {
                _pendingUpdate = info;
                btnUpdate.Text = "v" + info.LatestVersion;
                btnUpdate.Visible = true;
                btnUpdate.BringToFront();

                if (silent)
                {
                    if (!Visible && notifyIcon != null)
                    {
                        notifyIcon.ShowBalloonTip(5000, "Доступно обновление Antigravity Proxy",
                            "Новая версия v" + info.LatestVersion + " готова к установке.", ToolTipIcon.Info);
                    }
                }
                else
                {
                    PromptAndInstallUpdateAsync(info);
                }
            }
            else
            {
                _pendingUpdate = null;
                btnUpdate.Visible = false;
                if (!silent)
                {
                    MessageBox.Show("У вас установлена последняя версия Antigravity Proxy (v" + AppCore.AppVersion + ").",
                        "Обновления", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        private async void PromptAndInstallUpdateAsync(UpdateInfo info)
        {
            if (info == null || !info.Available || string.IsNullOrEmpty(info.DownloadUrl)) return;

            string notes = string.IsNullOrWhiteSpace(info.Notes) ? "" : ("\r\n\r\nЧто нового:\r\n" + info.Notes.Trim());
            if (notes.Length > 450) notes = notes.Substring(0, 450) + "…";

            string msg = string.Format(
                "Доступна новая версия Antigravity Proxy: v{0} (текущая v{1}).{2}\r\n\r\nУстановить обновление сейчас?\r\nЛокальный Xray продолжит работать — интернет не прервётся.",
                info.LatestVersion, info.CurrentVersion, notes);

            var dr = MessageBox.Show(msg, "Обновление Antigravity Proxy", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (dr != DialogResult.Yes) return;

            btnUpdate.Enabled = false;
            btnUpdate.Text = "Загрузка…";
            btnCheckUpdate.Enabled = false;

            string err = "";
            bool ok = await Task.Run(() => AppCore.DownloadAndApplyUpdate(info, out err));

            if (ok)
            {
                _isExiting = true;
                if (notifyIcon != null)
                {
                    notifyIcon.Visible = false;
                    notifyIcon.Dispose();
                }
                Application.Exit();
            }
            else
            {
                btnUpdate.Enabled = true;
                btnUpdate.Text = "v" + info.LatestVersion;
                btnCheckUpdate.Enabled = true;
                MessageBox.Show("Не удалось установить обновление:\r\n" + err,
                    "Ошибка обновления", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void UpdateTrayIcon(TrayStatus status, string tooltip)
        {
            if (notifyIcon == null) return;
            try
            {
                if (!string.IsNullOrEmpty(tooltip))
                {
                    notifyIcon.Text = tooltip.Length > 63 ? tooltip.Substring(0, 63) : tooltip;
                }

                if (_lastTrayStatus == status && _currentTrayIcon != null) return;
                _lastTrayStatus = status;

                Color dotColor = _p.muted;
                if (status == TrayStatus.Ok) dotColor = Color.FromArgb(34, 197, 94);
                else if (status == TrayStatus.Warn) dotColor = Color.FromArgb(245, 158, 11);
                else if (status == TrayStatus.Err) dotColor = Color.FromArgb(239, 68, 68);
                else if (status == TrayStatus.Disabled) dotColor = Color.FromArgb(148, 163, 184);

                using (var bmp = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.Clear(Color.Transparent);

                    // Рисуем чёткий векторный логотип Antigravity Proxy (синий скруглённый квадрат + белая стрелка)
                    using (var bgPath = UiDraw.RoundRect(new Rectangle(2, 2, 27, 27), 7))
                    using (var bgBrush = new LinearGradientBrush(new Rectangle(2, 2, 28, 28),
                        Color.FromArgb(59, 130, 246), Color.FromArgb(29, 78, 216), LinearGradientMode.ForwardDiagonal))
                    {
                        g.FillPath(bgBrush, bgPath);
                    }
                    using (var arrowPen = new Pen(Color.White, 2.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    {
                        g.DrawLine(arrowPen, 9.5f, 21.5f, 21.0f, 10.0f);
                        g.DrawLines(arrowPen, new[] {
                            new PointF(13.0f, 10.0f),
                            new PointF(21.0f, 10.0f),
                            new PointF(21.0f, 18.0f)
                        });
                    }

                    if (status != TrayStatus.Unknown)
                    {
                        // Контрастная тёмная подложка и яркий огонёк в правом нижнем углу
                        using (var rim = new SolidBrush(Color.FromArgb(245, 15, 17, 21)))
                        {
                            g.FillEllipse(rim, 17, 17, 15, 15);
                        }
                        using (var core = new SolidBrush(dotColor))
                        {
                            g.FillEllipse(core, 19, 19, 11, 11);
                        }
                        using (var sheen = new SolidBrush(Color.FromArgb(110, 255, 255, 255)))
                        {
                            g.FillEllipse(sheen, 21, 21, 3.5f, 3.5f);
                        }
                    }

                    IntPtr hIcon = bmp.GetHicon();
                    Icon newIcon = Icon.FromHandle(hIcon);
                    notifyIcon.Icon = newIcon;

                    if (_currentTrayIcon != null)
                    {
                        try { _currentTrayIcon.Dispose(); } catch { }
                    }
                    if (_currentTrayHIcon != IntPtr.Zero)
                    {
                        try { UiDraw.DestroyIcon(_currentTrayHIcon); } catch { }
                    }
                    _currentTrayIcon = newIcon;
                    _currentTrayHIcon = hIcon;
                }
            }
            catch { }
        }

        private void InitTray()
        {
            notifyIcon = new NotifyIcon
            {
                Icon = _baseTrayIcon,
                Text = "ZeroG",
                Visible = true
            };

            _trayTimer = new System.Windows.Forms.Timer { Interval = 5000 };
            _trayTimer.Tick += async (s, e) =>
            {
                if (!IsProxyEnabled())
                {
                    if (lblRailFooter != null) lblRailFooter.Text = "Прямой режим · без прокси";
                    UpdateTrayIcon(TrayStatus.Disabled, "ZeroG — Прокси отключён (прямой режим)");
                    return;
                }
                var info = await Task.Run(() =>
                {
                    bool portUp = AppCore.TestPort(10809, 250);
                    int conns = portUp ? AppCore.CountProxyConnections() : 0;
                    return Tuple.Create(portUp, conns);
                });
                bool up = info.Item1;
                int nConns = info.Item2;
                if (lblRailFooter != null)
                {
                    lblRailFooter.Text = up
                        ? (AppCore.TunEnabled && AppCore.TestTunActive()
                            ? string.Format("TUN активен · {0} подкл.", nConns)
                            : string.Format("Xray :10809 · {0} подкл.", nConns))
                        : "Xray :10809 · выкл";
                }
                if (!up && _lastTrayStatus != TrayStatus.Err)
                {
                    UpdateTrayIcon(TrayStatus.Err, "Antigravity Proxy — Остановлен");
                }
                else if (up && _lastTrayStatus == TrayStatus.Err)
                {
                    UpdateStatusAsync();
                }
            };
            _trayTimer.Start();

            _skydiveTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _skydiveTimer.Tick += async (s, e) =>
            {
                if (!IsProxyEnabled()) return;
                if (DateTime.UtcNow >= _skydiveBurstUntil && _skydiveTimer.Interval != 500)
                    _skydiveTimer.Interval = 500;
                if (_skydiveInjecting) return;

                Process[] sds = null;
                try { sds = Process.GetProcessesByName("Skydive"); } catch { }
                if (sds == null || sds.Length == 0)
                {
                    if (_injectedSkydivePids.Count > 0) _injectedSkydivePids.Clear();
                    if (_skydiveInjectAttempts.Count > 0) _skydiveInjectAttempts.Clear();
                    return;
                }

                var alive = new HashSet<int>();
                var toInject = new List<int>();
                foreach (var p in sds)
                {
                    try
                    {
                        int pid = p.Id;
                        alive.Add(pid);
                        if (_injectedSkydivePids.Contains(pid)) continue;
                        int attempts = 0;
                        _skydiveInjectAttempts.TryGetValue(pid, out attempts);
                        if (attempts < 3) toInject.Add(pid);
                    }
                    catch { }
                    finally
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
                _injectedSkydivePids.IntersectWith(alive);
                var deadKeys = new List<int>();
                foreach (var k in _skydiveInjectAttempts.Keys)
                {
                    if (!alive.Contains(k)) deadKeys.Add(k);
                }
                foreach (var k in deadKeys) _skydiveInjectAttempts.Remove(k);

                if (toInject.Count == 0) return;

                _skydiveInjecting = true;
                try
                {
                    foreach (var pid in toInject)
                    {
                        int prev = 0;
                        _skydiveInjectAttempts.TryGetValue(pid, out prev);
                        _skydiveInjectAttempts[pid] = prev + 1;
                    }
                    var succeeded = await Task.Run(() =>
                    {
                        var okList = new List<int>();
                        if (!AppCore.TestPort(10808, 120)) return okList;
                        foreach (var pid in toInject)
                        {
                            if (AppCore.InjectSkydiveProxy(pid)) okList.Add(pid);
                        }
                        return okList;
                    });
                    foreach (var pid in succeeded)
                    {
                        _injectedSkydivePids.Add(pid);
                    }
                }
                finally
                {
                    _skydiveInjecting = false;
                }
            };
            _skydiveTimer.Start();

            var trayMenu = new ContextMenuStrip();
            var miOpen = trayMenu.Items.Add("Открыть");
            var miProxyEnabled = new ToolStripMenuItem("Прокси включён");
            trayMenu.Items.Add(miProxyEnabled);
            var miProfiles = new ToolStripMenuItem("Профиль");
            trayMenu.Items.Add(miProfiles);
            var miSysProxy = new ToolStripMenuItem("Системный прокси");
            var miTun = new ToolStripMenuItem("VPN на всё (TUN)");
            var miKs = new ToolStripMenuItem("Kill Switch (Fail-Closed)");
            var miKsUnlock = new ToolStripMenuItem("Разблокировать сеть (Kill Switch)");
            trayMenu.Items.Add(miSysProxy);
            trayMenu.Items.Add(miTun);
            trayMenu.Items.Add(miKs);
            trayMenu.Items.Add(miKsUnlock);
            trayMenu.Items.Add(new ToolStripSeparator());
            var miLaunchAg = trayMenu.Items.Add("Запустить Antigravity");
            var miLaunchCodex = trayMenu.Items.Add("Запустить Codex");
            var miLaunchSkydive = trayMenu.Items.Add("Запустить Skydive");
            trayMenu.Items.Add(new ToolStripSeparator());
            var miServices = trayMenu.Items.Add("Сервисы");
            var miSettings = trayMenu.Items.Add("Настройки");
            var miUpdate = trayMenu.Items.Add("Проверить обновления");
            trayMenu.Items.Add(new ToolStripSeparator());
            var miExit = trayMenu.Items.Add("Выход");
            notifyIcon.ContextMenuStrip = trayMenu;

            trayMenu.Opening += (s, e) =>
            {
                miProfiles.DropDownItems.Clear();
                if (_settings.proxies != null)
                {
                    for (int i = 0; i < _settings.proxies.Count; i++)
                    {
                        int idx = i;
                        var p = _settings.proxies[i];
                        var item = new ToolStripMenuItem(string.Format("{0} ({1})", p.name, p.NormalizedProtocol().ToUpperInvariant()))
                        {
                            Checked = (i == _settings.activeProxyIndex)
                        };
                        item.Click += (ps, pe) => { SwitchActiveProxy(idx); RefreshProxyComboBox(); };
                        miProfiles.DropDownItems.Add(item);
                    }
                }
                miProxyEnabled.Checked = IsProxyEnabled();
                miSysProxy.Checked = AppCore.TestSystemProxy();
                miTun.Checked = AppCore.TunEnabled && AppCore.TestTunActive();
                bool ksEn = (_settings.killSwitch != null && _settings.killSwitch.enabled);
                miKs.Checked = ksEn;
                miKsUnlock.Visible = (KillSwitchManager.CurrentState == KillSwitchState.Locked) || (!ksEn && KillSwitchManager.HasLingeringLock());
            };

            miProxyEnabled.Click += async (s, e) => await ToggleProxyEnabledAction();
            miSysProxy.Click += (s, e) => { btnSysProxy.PerformClick(); };
            miTun.Click += (s, e) => { btnVpnMode.PerformClick(); };
            miKs.Click += async (s, e) => await ToggleKillSwitchAction();
            miKsUnlock.Click += async (s, e) => await UnlockKillSwitchAction();
            miLaunchAg.Click += (s, e) => { ExecuteHomeButton(new HomeButtonItem { id = "antigravity" }); };
            miLaunchCodex.Click += (s, e) => { ExecuteHomeButton(new HomeButtonItem { id = "codex" }); };
            miLaunchSkydive.Click += (s, e) => { ExecuteHomeButton(new HomeButtonItem { id = "skydive" }); };

            Action showForm = () =>
            {
                Show();
                WindowState = FormWindowState.Normal;
                Activate();
            };

            notifyIcon.DoubleClick += (s, e) => showForm();
            miOpen.Click += (s, e) => showForm();
            miServices.Click += (s, e) =>
            {
                showForm();
                SwitchTab(2);
            };
            miSettings.Click += (s, e) =>
            {
                showForm();
                _returnTab = (_activeTab >= 0 && _activeTab <= 2) ? _activeTab : 0;
                LoadSettingsPanel();
                SwitchTab(3);
            };
            miUpdate.Click += (s, e) =>
            {
                showForm();
                CheckUpdatesAsync(false);
            };
            miExit.Click += (s, e) =>
            {
                if (_trayTimer != null) _trayTimer.Stop();
                if (_ksTimer != null) _ksTimer.Stop();
                if (_skydiveTimer != null) _skydiveTimer.Stop();
                AppCore.ShutdownAll(true);
                _isExiting = true;
                notifyIcon.Visible = false;
                notifyIcon.Dispose();
                if (_currentTrayHIcon != IntPtr.Zero)
                {
                    try { UiDraw.DestroyIcon(_currentTrayHIcon); } catch { }
                }
                Application.Exit();
            };
        }

        [STAThread]
        public static void Main(string[] args)
        {
            if (args != null)
            {
                foreach (var a in args)
                {
                    if (string.Equals(a, "--apply-update", StringComparison.OrdinalIgnoreCase))
                    {
                        ReleaseUpdater.RunApplyUpdateCli(args);
                        return;
                    }
                }
            }

            bool enableTunOnStart = false;
            bool startMinimized = false;
            bool applyKsOnStart = false;
            bool unlockKsOnStart = false;
            bool launchSkydiveOnStart = false;
            bool disableProxyOnStart = false;
            if (args != null)
            {
                foreach (var a in args)
                {
                    if (string.Equals(a, "--enable-tun", StringComparison.OrdinalIgnoreCase))
                        enableTunOnStart = true;
                    if (string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase))
                        startMinimized = true;
                    if (string.Equals(a, "--apply-ks", StringComparison.OrdinalIgnoreCase))
                        applyKsOnStart = true;
                    if (string.Equals(a, "--unlock-ks", StringComparison.OrdinalIgnoreCase))
                        unlockKsOnStart = true;
                    if (string.Equals(a, "--launch-skydive", StringComparison.OrdinalIgnoreCase))
                        launchSkydiveOnStart = true;
                    if (string.Equals(a, "--disable-proxy", StringComparison.OrdinalIgnoreCase))
                        disableProxyOnStart = true;
                }
            }

            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
            }
            catch { }

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
            {
                AppCore.Log("UI ThreadException: " + e.Exception);
                MessageBox.Show("Ошибка: " + e.Exception.Message, "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                AppCore.Log("AppDomain UnhandledException: " + e.ExceptionObject);
            };

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.AddMessageFilter(new HoverWheelMessageFilter());
            Application.Run(new MainForm(enableTunOnStart, startMinimized, applyKsOnStart, unlockKsOnStart, launchSkydiveOnStart, disableProxyOnStart));
        }
    }
}
