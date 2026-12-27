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
{    public partial class MainForm : Form
    {
        private AppSettings _settings;
        private Palette _p;
        private bool _isExiting = false;
        private bool _updatingProxyCb = false;
        private int _activeTab = 0;
        private int _returnTab = 0;
        private ToolTip _tip;

        // Header
        private Label lblTitle, lblHeaderStatus;
        private UiStatusDot dotHeader;
        private UiButton btnUpdate, btnSettings, btnTheme;
        private UpdateInfo _pendingUpdate;

        // Tab bar
        private UiCard tabBar;
        private UiButton btnTabHome, btnTabApps, btnTabServices, btnTabKillSwitch;
        private Panel pnlHome, pnlApps, pnlServices, pnlKillSwitch, pnlSettings, pnlDebug;

        // Tab 1: Any App Launcher
        private UiCard cardRunAny, cardSavedApps;
        private Label lblRunTitle, lblRunPath, lblRunArgs, lblRunFeedback, lblSavedTitle;
        private UiInput inAppPath, inAppArgs;
        private TextBox tbAppPath, tbAppArgs;
        private CheckBox chkChromiumFlag;
        private UiButton btnBrowseApp, btnPickInstalledApp, btnRunAny, btnSaveApp, btnRunSaved, btnPinToHome, btnDelSaved, btnAddSite;
        private UiListBox lbSavedApps;

        // Embedded Settings (Tab 3)
        private List<ProxyItem> _setProxies = new List<ProxyItem>();
        private int _setActiveIdx = 0;
        private int _setCurrentIdx = 0;
        private int _setSubTab = 0;
        private bool _updatingSetCb = false;
        private UiCard cardSetMenu, cardSetProfile, cardSetAppearance, cardSetOpts, cardSetData, cardSetAbout;
        private Panel pnlSetProxies, pnlSetGeneral, pnlSetData, pnlSetSystem;
        private UiButton btnSetNavProxies, btnSetNavGeneral, btnSetNavData, btnSetNavAbout;
        private UiComboBox cbSetList, cbSetProto;
        private UiButton btnSetAdd, btnSetDel, btnSetImportUri, btnSetActive, btnSetTest, btnSetSave, btnSetCancel, btnSetDebug;
        private UiInput inSetName, inSetH, inSetPt, inSetU, inSetPw;
        private TextBox tbSetName, tbSetH, tbSetPt, tbSetU, tbSetPw;

        // Tab 6: Kill Switch (Защита)
        private UiCard cardSetKsMain, cardSetKsApps;
        private CheckBox chkKsEnabled, chkKsAllowLan, chkKsAutoFailover, chkKsStrictExit, chkKsBuiltIn, chkKsSavedApps;
        private UiComboBox cbKsMode, cbKsInterval;
        private UiStatusDot dotKsState;
        private Label lblKsState, lblKsMode, lblKsInterval, lblKsAppsTitle, lblKsAppsCount;
        private UiButton btnKsUnlock, btnKsScanApps, btnKsAddApp, btnKsDelApp, btnKsApply;
        private UiInput inKsAppSearch;
        private TextBox tbKsAppSearch;
        private UiListBox lbKsExtraApps;
        private List<string> _ksExtraApps = new List<string>();
        private List<string> _ksListPaths = new List<string>();
        private List<bool> _ksListIsAuto = new List<bool>();
        private List<KeyValuePair<string, string>> _ksInstalledApps = null;
        private bool _ksScanningApps = false;

        // Embedded Settings — behavior, data & system fields
        private CheckBox chkSetAutoUpdate, chkSetAuthPac, chkSetAutostart;
        private UiButton btnSetExport, btnSetImport;
        private Label lblSetTitle, lblSetNote, lblSetName, lblSetProto, lblSetH, lblSetPt, lblSetU, lblSetPw, lblSetOptsTitle;
        private Label lblSetThemeTitle, lblSetThemeDesc, lblSetPacDesc, lblSetAutostartDesc, lblSetAutoUpdateDesc;
        private Label lblSetExpTitle, lblSetExpDesc, lblSetImpTitle, lblSetImpDesc, lblSetDataNote;
        private Label lblSetAppTitle, lblSetAppDesc, lblSetDbgTitle, lblSetDbgDesc;

        // Embedded Debug (Tab 4)
        private Label lblDbgTitle, lblDbgCopied;
        private TextBox tbDbgReport;
        private UiButton btnDbgBack, btnDbgCopy, btnDbgRefresh, btnDbgOpenLog;

        // Precision Rail Sidebar & Custom Window Controls
        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);

        private Panel pnlRail, railDivider, railBorderRight;
        private Label lblRailVer, lblRailFooter;
        private UiButton btnWinMin, btnWinClose;

        protected override CreateParams CreateParams
        {
            get
            {
                const int CS_DROPSHADOW = 0x00020000;
                var cp = base.CreateParams;
                cp.ClassStyle |= CS_DROPSHADOW;
                return cp;
            }
        }

        // Tab 0: Home
        private UiCard cardNode, cardLaunch, cardSys;
        private UiStatusDot dotNode;
        private Label lblStatus, lblDetail, lblNodeMeta, lblLaunchTitle;
        private UiButton btnStatus, btnSpeed, btnAutoProxy, btnCustomizeHome, btnProxyToggle;
        private UiComboBox cbActiveProxy;
        private List<UiButton> _homeActionButtons = new List<UiButton>();
        private UiStatusDot dotPatch;
        private Label lblPatch, lblApp;
        private UiButton btnPatch, btnSysProxy, btnVpnMode, btnKillSwitch;

        // Embedded Customize Home (Tab 5)
        private Panel pnlCustomize;
        private List<HomeButtonItem> _custItems = new List<HomeButtonItem>();
        private UiCard cardCustList, cardCustEdit;
        private Label lblCustTitle, lblCustName;
        private UiListBox lbCustItems;
        private UiButton btnCustUp, btnCustDown, btnCustAdd, btnCustDel, btnCustReset, btnCustSave, btnCustCancel;
        private UiInput inCustLabel;
        private TextBox tbCustLabel;
        private CheckBox chkCustVisible, chkCustPrimary, chkCustShowSys;
        private bool _updatingCust = false;

        // Tab 2: Services Monitor
        private UiCard cardSrvList, cardSrvProcs;
        private UiStatusDot dotSrvHttp, dotSrvSocks, dotSrvSys, dotSrvPac, dotSrvPatch, dotSrvTun, dotSrvKs, dotSrvProcs;
        private Label lblSrvHttp, lblSrvHttpVal, lblSrvSocks, lblSrvSocksVal;
        private Label lblSrvSys, lblSrvSysVal, lblSrvPac, lblSrvPacVal;
        private Label lblSrvPatch, lblSrvPatchVal, lblSrvTun, lblSrvTunVal, lblSrvKs, lblSrvKsVal;
        private Label lblSrvProcsTitle, lblSrvProcsVal, lblSrvConflict, lblVersion;
        private UiButton btnSrvRestartXray, btnSrvToggleSys, btnSrvTogglePac, btnSrvPatch, btnSrvToggleTun, btnSrvToggleKs, btnSrvRefresh, btnCheckUpdate, btnClearEnv;
        private bool _conflictIsAgUnlocker = false;

        private NotifyIcon notifyIcon;
        private Icon _baseTrayIcon;
        private Icon _currentTrayIcon;
        private IntPtr _currentTrayHIcon = IntPtr.Zero;
        private TrayStatus _lastTrayStatus = TrayStatus.Unknown;
        private System.Windows.Forms.Timer _trayTimer;
        private System.Windows.Forms.Timer _netChangeDebounceTimer;
        private System.Windows.Forms.Timer _ksTimer;
        private System.Windows.Forms.Timer _skydiveTimer;
        private readonly HashSet<int> _injectedSkydivePids = new HashSet<int>();
        private readonly Dictionary<int, int> _skydiveInjectAttempts = new Dictionary<int, int>();
        private DateTime _skydiveBurstUntil = DateTime.MinValue;
        private bool _skydiveInjecting = false;
        private volatile bool _ksChecking = false;
        private int _ksFailCount = 0;
        private bool _ksSettingLoad = false;

        private bool _startMinimized = false;
        private bool _applyKsOnStart = false;
        private bool _unlockKsOnStart = false;
        private bool _launchSkydiveOnStart = false;
        private bool _disableProxyOnStart = false;
        private Func<Task> _toggleVpnModeAction;
        private bool _skipShutdownOnExit = false;

        public MainForm(bool enableTunOnStart = false, bool startMinimized = false, bool applyKsOnStart = false, bool unlockKsOnStart = false, bool launchSkydiveOnStart = false, bool disableProxyOnStart = false)
        {
            if (enableTunOnStart) AppCore.TunEnabled = true;
            _startMinimized = startMinimized;
            _applyKsOnStart = applyKsOnStart;
            _unlockKsOnStart = unlockKsOnStart;
            _launchSkydiveOnStart = launchSkydiveOnStart;
            _disableProxyOnStart = disableProxyOnStart;
            Text = "ZeroG";
            ClientSize = new Size(736, 540);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            ShowInTaskbar = true;
            Font = UiFonts.Regular9;
            AutoScaleMode = AutoScaleMode.None;

            string icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AntigravityProxy.ico");
            if (File.Exists(icoPath))
            {
                try { Icon = new Icon(icoPath); } catch { }
            }
            if (Icon == null)
            {
                try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            }
            _baseTrayIcon = Icon ?? SystemIcons.Application;

            _settings = AppCore.LoadSettings();
            _p = Palette.Get(_settings.theme);

            BuildUI();
            ApplyTheme();
            RefreshProxyComboBox();
            RefreshSavedAppsList();
            SwitchTab(0);
            InitTray();

            HandleCreated += (s, e) => UiDraw.ApplyWindowTheme(this, _p, _settings.theme == "dark");

            Shown += async (s, e) =>
            {
                if (_startMinimized)
                {
                    Hide();
                    if (notifyIcon != null) notifyIcon.Visible = true;
                }
                else
                {
                    Activate();
                }

                if (_unlockKsOnStart)
                {
                    await Task.Run(() => KillSwitchManager.Disarm());
                    if (_settings.killSwitch == null) _settings.killSwitch = new KillSwitchSettings();
                    _settings.killSwitch.enabled = false;
                    AppCore.SaveSettings(_settings);
                }

                UpdatePatch();
                if (_disableProxyOnStart)
                {
                    _disableProxyOnStart = false;
                    _settings.proxyEnabled = false;
                    _ksFailCount = 0;
                    AppCore.SaveSettings(_settings);
                    bool ksOk = await Task.Run(() =>
                    {
                        AppCore.StopProxyServices();
                        if (_settings.killSwitch != null && _settings.killSwitch.enabled && AppCore.IsRunAsAdmin())
                        {
                            bool lockIt = _settings.killSwitch.NormalizedMode() != "system_tun";
                            return KillSwitchManager.Apply(_settings, GetActiveProxy(), false, lockIt, false);
                        }
                        return true;
                    });
                    if (!ksOk) NotifyKillSwitchError("Не удалось применить Kill Switch при отключении прокси");
                }
                else if (!IsProxyEnabled())
                {
                    bool ksOk = await Task.Run(() =>
                    {
                        AppCore.StopProxyServices();
                        if (!_unlockKsOnStart && (_applyKsOnStart || (_settings.killSwitch != null && _settings.killSwitch.enabled)))
                        {
                            if (_applyKsOnStart && _settings.killSwitch != null && !_settings.killSwitch.enabled)
                            {
                                _settings.killSwitch.enabled = true;
                                AppCore.SaveSettings(_settings);
                            }
                            if (AppCore.IsRunAsAdmin())
                            {
                                bool lockIt = _settings.killSwitch.NormalizedMode() != "system_tun";
                                return KillSwitchManager.Apply(_settings, GetActiveProxy(), false, lockIt, false);
                            }
                        }
                        return true;
                    });
                    if (!ksOk) NotifyKillSwitchError("Не удалось применить Kill Switch при запуске");
                }
                else
                {
                    bool ksOk = await Task.Run(() =>
                    {
                        bool ksWanted = !_unlockKsOnStart && (_applyKsOnStart || (_settings.killSwitch != null && _settings.killSwitch.enabled));
                        if (ksWanted && _settings.killSwitch != null && !_settings.killSwitch.enabled && _applyKsOnStart)
                        {
                            _settings.killSwitch.enabled = true;
                            AppCore.SaveSettings(_settings);
                        }
                        bool ok1 = true;
                        if (ksWanted && AppCore.IsRunAsAdmin())
                        {
                            // Apply BEFORE starting Xray in case previous session left Locked rules without Allow_Xray
                            ok1 = KillSwitchManager.Apply(_settings, GetActiveProxy(), AppCore.TunEnabled && AppCore.TestTunActive(), false, true);
                        }
                        if (!AppCore.TestSystemProxy()) AppCore.ClearGlobalProxyEnvVars(true);
                        EnsureActiveProxySynced();
                        PacServer.SyncState(_settings.authBrowserProxy != false);

                        if (ksWanted && AppCore.IsRunAsAdmin())
                        {
                            return KillSwitchManager.Apply(_settings, GetActiveProxy(), AppCore.TunEnabled && AppCore.TestTunActive(), false, true) && ok1;
                        }
                        return ok1;
                    });
                    if (!ksOk) NotifyKillSwitchError("Не удалось подтвердить защиту Kill Switch при запуске");
                }
                InitKillSwitchTimer();
                UpdateProxyToggleButton();
                UpdateVpnModeButton();
                UpdateKillSwitchUI();
                UpdateStatusAsync();
                if (_launchSkydiveOnStart)
                {
                    _launchSkydiveOnStart = false;
                    ExecuteHomeButton(new HomeButtonItem { id = "skydive" });
                }
                if (_settings.autoCheckUpdates != false)
                {
                    await Task.Delay(2500);
                    CheckUpdatesAsync(true);
                }
            };

            Resize += (s, e) =>
            {
                if (WindowState == FormWindowState.Minimized)
                {
                    Hide();
                    notifyIcon.Visible = true;
                }
            };

            FormClosing += (s, e) =>
            {
                try { NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged; } catch { }
                if (_netChangeDebounceTimer != null) _netChangeDebounceTimer.Stop();
                if (_trayTimer != null) _trayTimer.Stop();
                if (_ksTimer != null) _ksTimer.Stop();
                if (_skydiveTimer != null) _skydiveTimer.Stop();
                if (!_skipShutdownOnExit)
                {
                    AppCore.ShutdownAll(true);
                }
                if (!_isExiting)
                {
                    notifyIcon.Visible = false;
                    notifyIcon.Dispose();
                }
            };
        }

        private void BuildUI()
        {
            // === PRECISION RAIL SIDEBAR ===
            pnlRail = new Panel { Location = new Point(0, 0), Size = new Size(188, 540) };
            railBorderRight = new Panel { Location = new Point(187, 0), Size = new Size(1, 540) };
            Controls.Add(railBorderRight);
            Controls.Add(pnlRail);

            lblTitle = new Label
            {
                Text = "ZeroG",
                Location = new Point(16, 16),
                Size = new Size(160, 22),
                Font = new Font("Segoe UI Semibold", 11f)
            };
            lblRailVer = new Label
            {
                Text = "v" + AppCore.AppVersion,
                Location = new Point(17, 38),
                Size = new Size(120, 16),
                Font = new Font("Consolas", 8f)
            };
            pnlRail.Controls.Add(lblTitle);
            pnlRail.Controls.Add(lblRailVer);

            // Hidden legacy tabBar container (kept non-null for existing theme refs)
            tabBar = new UiCard { Location = new Point(-100, -100), Size = new Size(10, 10), Visible = false };
            Controls.Add(tabBar);

            btnTabHome = new UiButton { Text = "Главная", Location = new Point(10, 74), Size = new Size(168, 34), Radius = 8, BorderWidth = 0 };
            btnTabApps = new UiButton { Text = "Приложения", Location = new Point(10, 112), Size = new Size(168, 34), Radius = 8, BorderWidth = 0 };
            btnTabServices = new UiButton { Text = "Сервисы", Location = new Point(10, 150), Size = new Size(168, 34), Radius = 8, BorderWidth = 0 };
            btnTabKillSwitch = new UiButton { Text = "Защита", Location = new Point(10, 188), Size = new Size(168, 34), Radius = 8, BorderWidth = 0 };
            railDivider = new Panel { Location = new Point(16, 234), Size = new Size(156, 1) };
            btnSettings = new UiButton { Text = "Настройки", Location = new Point(10, 246), Size = new Size(168, 34), Radius = 8, BorderWidth = 0 };

            pnlRail.Controls.Add(btnTabHome);
            pnlRail.Controls.Add(btnTabApps);
            pnlRail.Controls.Add(btnTabServices);
            pnlRail.Controls.Add(btnTabKillSwitch);
            pnlRail.Controls.Add(railDivider);
            pnlRail.Controls.Add(btnSettings);

            lblRailFooter = new Label
            {
                Text = "Xray :10809 / :10808",
                Location = new Point(16, 508),
                Size = new Size(158, 18),
                Font = new Font("Consolas", 7.75f)
            };
            pnlRail.Controls.Add(lblRailFooter);

            // === RIGHT TOP HEADER ===
            dotHeader = new UiStatusDot { Location = new Point(210, 20), Size = new Size(14, 14) };
            lblHeaderStatus = new Label
            {
                Text = "Проверка состояния…",
                Location = new Point(229, 18),
                Size = new Size(340, 20),
                Font = new Font("Segoe UI Semibold", 9.25f)
            };
            Controls.Add(dotHeader);
            Controls.Add(lblHeaderStatus);

            btnUpdate = new UiButton { Text = "Обновить", Location = new Point(552, 12), Size = new Size(92, 32), Radius = 7, IconKind = UiIconKind.ArrowUp, Visible = false };
            btnTheme = new UiButton { Text = "Светлая", Location = new Point(376, 18), Size = new Size(112, 32), Radius = 7, IconKind = UiIconKind.Sun, Font = new Font("Segoe UI", 8.5f) };
            btnWinMin = new UiButton { Text = "—", Location = new Point(654, 12), Size = new Size(32, 32), Radius = 7, BorderWidth = 0 };
            btnWinClose = new UiButton { Text = "✕", Location = new Point(692, 12), Size = new Size(32, 32), Radius = 7, BorderWidth = 0 };
            Controls.Add(btnUpdate);
            Controls.Add(btnWinMin);
            Controls.Add(btnWinClose);

            MouseEventHandler dragWindow = (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    ReleaseCapture();
                    SendMessage(Handle, 0xA1, 0x2, 0);
                }
            };
            MouseDown += dragWindow;
            pnlRail.MouseDown += dragWindow;
            lblTitle.MouseDown += dragWindow;
            lblRailVer.MouseDown += dragWindow;
            lblHeaderStatus.MouseDown += dragWindow;
            dotHeader.MouseDown += dragWindow;

            btnWinMin.Click += (s, e) => { WindowState = FormWindowState.Minimized; };
            btnWinClose.Click += (s, e) => { Close(); };

            _tip = new ToolTip { InitialDelay = 300, ReshowDelay = 100 };
            _tip.SetToolTip(btnSettings, "Настройки");
            _tip.SetToolTip(btnTheme, "Переключить тему");
            _tip.SetToolTip(btnUpdate, "Установить обновление");
            _tip.SetToolTip(btnWinMin, "Свернуть в трей");
            _tip.SetToolTip(btnWinClose, "Закрыть");

            // === CONTENT CONTAINERS ===
            pnlHome = new Panel { Location = new Point(192, 54), Size = new Size(540, 482), AutoScroll = false };
            pnlApps = new Panel { Location = new Point(192, 54), Size = new Size(540, 482), Visible = false };
            pnlServices = new Panel { Location = new Point(192, 54), Size = new Size(540, 482), Visible = false };
            pnlKillSwitch = new Panel { Location = new Point(192, 54), Size = new Size(540, 482), Visible = false };
            pnlSettings = new Panel { Location = new Point(192, 54), Size = new Size(540, 482), Visible = false };
            pnlDebug = new Panel { Location = new Point(192, 54), Size = new Size(540, 482), Visible = false };
            pnlCustomize = new Panel { Location = new Point(192, 54), Size = new Size(540, 482), Visible = false };
            Controls.Add(pnlHome);
            Controls.Add(pnlApps);
            Controls.Add(pnlServices);
            Controls.Add(pnlKillSwitch);
            Controls.Add(pnlSettings);
            Controls.Add(pnlDebug);
            Controls.Add(pnlCustomize);

            BuildHomeTab();
            BuildAppsTab();
            BuildServicesTab();
            BuildKillSwitchTab();
            BuildSettingsTab();
            BuildDebugTab();
            BuildCustomizeTab();
            WireEvents();
        }

        private void BuildHomeTab()
        {
            // Card 1: Active Node
            cardNode = new UiCard { Location = new Point(18, 4), Size = new Size(504, 134), Radius = 10 };
            pnlHome.Controls.Add(cardNode);

            dotNode = new UiStatusDot { Location = new Point(16, 17), Size = new Size(14, 14) };
            lblStatus = new Label { Text = "Проверка узла…", Location = new Point(36, 14), Size = new Size(328, 22), Font = new Font("Segoe UI Semibold", 10.5f) };
            btnProxyToggle = new UiButton { Text = "Прокси: вкл", Location = new Point(372, 11), Size = new Size(116, 26), Radius = 7, Font = new Font("Segoe UI Semibold", 8.5f) };
            lblDetail = new Label { Text = "", Location = new Point(18, 42), Size = new Size(468, 20), Font = new Font("Consolas", 8.75f) };
            lblNodeMeta = new Label { Text = "", Location = new Point(18, 63), Size = new Size(468, 18), Font = new Font("Segoe UI", 8.25f) };
            cardNode.Controls.Add(dotNode);
            cardNode.Controls.Add(lblStatus);
            cardNode.Controls.Add(btnProxyToggle);
            cardNode.Controls.Add(lblDetail);
            cardNode.Controls.Add(lblNodeMeta);

            btnStatus = new UiButton { Text = "Обновить", Location = new Point(16, 92), Size = new Size(102, 28), Radius = 7, IconKind = UiIconKind.Refresh };
            btnSpeed = new UiButton { Text = "Скорость", Location = new Point(124, 92), Size = new Size(98, 28), Radius = 7, IconKind = UiIconKind.Bolt };
            btnAutoProxy = new UiButton { Text = "Лучший", Location = new Point(228, 92), Size = new Size(74, 28), Radius = 7 };
            cbActiveProxy = new UiComboBox { Location = new Point(308, 92), Size = new Size(180, 28), DropDownWidth = 300, Font = new Font("Segoe UI", 9f) };
            cardNode.Controls.Add(btnStatus);
            cardNode.Controls.Add(btnSpeed);
            cardNode.Controls.Add(btnAutoProxy);
            cardNode.Controls.Add(cbActiveProxy);

            // Card 2: Quick Launchers (dynamic / customizable)
            cardLaunch = new UiCard { Location = new Point(18, 148), Size = new Size(504, 178), Radius = 10 };
            pnlHome.Controls.Add(cardLaunch);

            lblLaunchTitle = new Label
            {
                Text = "Быстрый запуск",
                Location = new Point(16, 11),
                Size = new Size(200, 18),
                Font = new Font("Segoe UI Semibold", 9f)
            };
            btnCustomizeHome = new UiButton
            {
                Text = "Настроить",
                Location = new Point(392, 8),
                Size = new Size(98, 24),
                Radius = 6,
                IconKind = UiIconKind.Sliders,
                Font = new Font("Segoe UI", 8.25f)
            };
            cardLaunch.Controls.Add(lblLaunchTitle);
            cardLaunch.Controls.Add(btnCustomizeHome);

            // Card 3: System, VPN & Kill Switch
            cardSys = new UiCard { Location = new Point(18, 336), Size = new Size(504, 62), Radius = 10 };
            pnlHome.Controls.Add(cardSys);

            btnSysProxy = new UiButton { Text = "Сис. прокси: выкл", Location = new Point(16, 14), Size = new Size(166, 34), Radius = 7 };
            btnVpnMode = new UiButton { Text = "VPN TUN: выкл", Location = new Point(188, 14), Size = new Size(150, 34), Radius = 7 };
            btnKillSwitch = new UiButton { Text = "Kill Switch: выкл", Location = new Point(344, 14), Size = new Size(144, 34), Radius = 7 };
            cardSys.Controls.Add(btnSysProxy);
            cardSys.Controls.Add(btnVpnMode);
            cardSys.Controls.Add(btnKillSwitch);

            RebuildHomeLaunchers();
        }

        private void BuildAppsTab()
        {
            cardRunAny = new UiCard { Location = new Point(18, 4), Size = new Size(504, 214), Radius = 10 };
            pnlApps.Controls.Add(cardRunAny);

            lblRunTitle = new Label
            {
                Text = "Запуск любого приложения через прокси",
                Location = new Point(16, 14),
                Size = new Size(460, 22),
                Font = new Font("Segoe UI Semibold", 10f)
            };
            cardRunAny.Controls.Add(lblRunTitle);

            lblRunPath = new Label { Text = "Исполняемый файл (.exe, .cmd, .bat)", Location = new Point(16, 42), Size = new Size(300, 16), Font = new Font("Segoe UI", 8.25f) };
            inAppPath = new UiInput { Location = new Point(16, 60), Size = new Size(308, 28) };
            inAppPath.Inner.Font = new Font("Consolas", 8.75f);
            tbAppPath = inAppPath.Inner;
            btnPickInstalledApp = new UiButton { Text = "Список…", Location = new Point(330, 60), Size = new Size(76, 28), Radius = 6 };
            btnBrowseApp = new UiButton { Text = "Обзор…", Location = new Point(412, 60), Size = new Size(76, 28), Radius = 6 };
            cardRunAny.Controls.Add(lblRunPath);
            cardRunAny.Controls.Add(inAppPath);
            cardRunAny.Controls.Add(btnPickInstalledApp);
            cardRunAny.Controls.Add(btnBrowseApp);

            lblRunArgs = new Label { Text = "Аргументы запуска (необязательно)", Location = new Point(16, 94), Size = new Size(300, 16), Font = new Font("Segoe UI", 8.25f) };
            inAppArgs = new UiInput { Location = new Point(16, 112), Size = new Size(472, 28) };
            inAppArgs.Inner.Font = new Font("Consolas", 8.75f);
            tbAppArgs = inAppArgs.Inner;
            cardRunAny.Controls.Add(lblRunArgs);
            cardRunAny.Controls.Add(inAppArgs);

            chkChromiumFlag = new CheckBox
            {
                Text = "Добавить --proxy-server=http://127.0.0.1:10809 (для браузеров и Electron)",
                Location = new Point(16, 140),
                Size = new Size(472, 20),
                Font = new Font("Segoe UI", 8.25f)
            };
            cardRunAny.Controls.Add(chkChromiumFlag);

            btnRunAny = new UiButton { Text = "Запустить через прокси", Location = new Point(16, 168), Size = new Size(240, 34), Radius = 7, Font = new Font("Segoe UI Semibold", 9.25f) };
            btnSaveApp = new UiButton { Text = "Сохранить в список", Location = new Point(266, 168), Size = new Size(154, 34), Radius = 7 };
            cardRunAny.Controls.Add(btnRunAny);
            cardRunAny.Controls.Add(btnSaveApp);

            // Saved Apps Card
            cardSavedApps = new UiCard { Location = new Point(18, 228), Size = new Size(504, 204), Radius = 10 };
            pnlApps.Controls.Add(cardSavedApps);

            lblSavedTitle = new Label
            {
                Text = "Сохранённые приложения и сайты",
                Location = new Point(16, 12),
                Size = new Size(300, 20),
                Font = new Font("Segoe UI Semibold", 9.25f)
            };
            btnAddSite = new UiButton
            {
                Text = "+ Сайт в браузере",
                Location = new Point(332, 9),
                Size = new Size(156, 25),
                Radius = 6,
                Font = new Font("Segoe UI", 8.25f)
            };
            cardSavedApps.Controls.Add(lblSavedTitle);
            cardSavedApps.Controls.Add(btnAddSite);

            lbSavedApps = new UiListBox { Location = new Point(16, 38), Size = new Size(472, 118) };
            cardSavedApps.Controls.Add(lbSavedApps);

            btnRunSaved = new UiButton { Text = "Запустить", Location = new Point(16, 164), Size = new Size(110, 30), Radius = 6 };
            btnPinToHome = new UiButton { Text = "На главный", Location = new Point(132, 164), Size = new Size(106, 30), Radius = 6 };
            btnDelSaved = new UiButton { Text = "Удалить", Location = new Point(244, 164), Size = new Size(80, 30), Radius = 6 };
            lblRunFeedback = new Label { Text = "", Location = new Point(330, 170), Size = new Size(158, 18), Font = new Font("Segoe UI", 8.25f), TextAlign = ContentAlignment.MiddleRight };
            cardSavedApps.Controls.Add(btnRunSaved);
            cardSavedApps.Controls.Add(btnPinToHome);
            cardSavedApps.Controls.Add(btnDelSaved);
            cardSavedApps.Controls.Add(lblRunFeedback);
        }

        private void AddServiceRow(UiCard parent, int y, string title, out UiStatusDot dot, out Label lblName, out Label lblVal, UiButton actionBtn = null)
        {
            dot = new UiStatusDot { Location = new Point(16, y + 6), Size = new Size(14, 14) };
            lblName = new Label
            {
                Text = title,
                Location = new Point(36, y),
                Size = new Size(actionBtn != null ? 326 : 450, 18),
                Font = new Font("Segoe UI Semibold", 9f)
            };
            lblVal = new Label
            {
                Text = "Проверка…",
                Location = new Point(36, y + 18),
                Size = new Size(actionBtn != null ? 330 : 450, 17),
                Font = new Font("Consolas", 8.25f)
            };
            parent.Controls.Add(dot);
            parent.Controls.Add(lblName);
            parent.Controls.Add(lblVal);
            if (actionBtn != null)
            {
                actionBtn.Location = new Point(378, y + 3);
                actionBtn.Size = new Size(110, 28);
                actionBtn.Radius = 6;
                parent.Controls.Add(actionBtn);
            }
        }

        private void BuildServicesTab()
        {
            cardSrvList = new UiCard
            {
                Location = new Point(18, 4),
                Size = new Size(504, 318),
                Radius = 10,
                DividersY = new[] { 50, 94, 138, 182, 226, 270 }
            };
            pnlServices.Controls.Add(cardSrvList);

            btnSrvRestartXray = new UiButton { Text = "Перезапуск" };
            btnSrvToggleSys = new UiButton { Text = "Включить" };
            btnSrvTogglePac = new UiButton { Text = "Включить" };
            btnSrvPatch = new UiButton { Text = "Патч" };
            btnSrvToggleTun = new UiButton { Text = "Включить" };
            btnSrvToggleKs = new UiButton { Text = "Включить" };

            AddServiceRow(cardSrvList, 10, "Локальный Xray (HTTP :10809)", out dotSrvHttp, out lblSrvHttp, out lblSrvHttpVal, btnSrvRestartXray);
            AddServiceRow(cardSrvList, 54, "Локальный Xray (SOCKS5 :10808)", out dotSrvSocks, out lblSrvSocks, out lblSrvSocksVal);
            AddServiceRow(cardSrvList, 98, "Системный прокси Windows", out dotSrvSys, out lblSrvSys, out lblSrvSysVal, btnSrvToggleSys);
            AddServiceRow(cardSrvList, 142, "Браузер для входа (Google / ChatGPT)", out dotSrvPac, out lblSrvPac, out lblSrvPacVal, btnSrvTogglePac);
            AddServiceRow(cardSrvList, 186, "Патч Antigravity", out dotSrvPatch, out lblSrvPatch, out lblSrvPatchVal, btnSrvPatch);
            AddServiceRow(cardSrvList, 230, "VPN на всё (TUN)", out dotSrvTun, out lblSrvTun, out lblSrvTunVal, btnSrvToggleTun);
            AddServiceRow(cardSrvList, 274, "Kill Switch (Fail-Closed)", out dotSrvKs, out lblSrvKs, out lblSrvKsVal, btnSrvToggleKs);

            cardSrvProcs = new UiCard { Location = new Point(18, 330), Size = new Size(504, 90), Radius = 10 };
            pnlServices.Controls.Add(cardSrvProcs);

            dotSrvProcs = new UiStatusDot { Location = new Point(16, 16), Size = new Size(14, 14) };
            lblSrvProcsTitle = new Label
            {
                Text = "Активные процессы",
                Location = new Point(36, 13),
                Size = new Size(250, 20),
                Font = new Font("Segoe UI Semibold", 9.5f)
            };
            lblSrvProcsVal = new Label
            {
                Text = "Проверка…",
                Location = new Point(18, 40),
                Size = new Size(468, 22),
                Font = new Font("Consolas", 8.5f)
            };
            lblSrvConflict = new Label
            {
                Text = "",
                Location = new Point(18, 66),
                Size = new Size(350, 24),
                Font = new Font("Segoe UI", 8.25f)
            };
            btnClearEnv = new UiButton
            {
                Text = "Очистить Env",
                Location = new Point(378, 62),
                Size = new Size(110, 26),
                Radius = 6,
                Visible = false
            };
            cardSrvProcs.Controls.Add(dotSrvProcs);
            cardSrvProcs.Controls.Add(lblSrvProcsTitle);
            cardSrvProcs.Controls.Add(lblSrvProcsVal);
            cardSrvProcs.Controls.Add(lblSrvConflict);
            cardSrvProcs.Controls.Add(btnClearEnv);

            btnSrvRefresh = new UiButton { Text = "Обновить статусы", Location = new Point(18, 428), Size = new Size(164, 34), Radius = 7 };
            pnlServices.Controls.Add(btnSrvRefresh);
        }

        private void BuildKillSwitchTab()
        {
            cardSetKsMain = new UiCard
            {
                Location = new Point(18, 4),
                Size = new Size(504, 174),
                Radius = 10,
                DividersY = new[] { 56 }
            };
            pnlKillSwitch.Controls.Add(cardSetKsMain);

            chkKsEnabled = new CheckBox
            {
                Text = "Включить Fail-Closed Kill Switch",
                Location = new Point(16, 10),
                Size = new Size(320, 22),
                Font = UiFonts.Semibold925
            };
            dotKsState = new UiStatusDot { Location = new Point(18, 37), Size = new Size(10, 10) };
            lblKsState = new Label
            {
                Text = "Отключён",
                Location = new Point(34, 33),
                Size = new Size(310, 18),
                Font = new Font("Segoe UI", 8.25f)
            };
            btnKsUnlock = new UiButton
            {
                Text = "Разблокировать",
                Location = new Point(354, 13),
                Size = new Size(134, 30),
                Radius = 7
            };

            lblKsMode = new Label { Text = "Режим блокировки", Location = new Point(16, 63), Size = new Size(200, 16), Font = new Font("Segoe UI", 8.25f) };
            cbKsMode = new UiComboBox { Location = new Point(16, 81), Size = new Size(330, 28), Font = new Font("Segoe UI", 9f) };
            cbKsMode.Items.Add("Выбранные приложения");
            cbKsMode.Items.Add("Вся система (только при TUN)");
            cbKsMode.Items.Add("Вся система (всегда, строго)");

            lblKsInterval = new Label { Text = "Проверка (сек)", Location = new Point(358, 63), Size = new Size(130, 16), Font = new Font("Segoe UI", 8.25f) };
            cbKsInterval = new UiComboBox { Location = new Point(358, 81), Size = new Size(130, 28), Font = new Font("Segoe UI", 9f) };
            cbKsInterval.Items.Add("5");
            cbKsInterval.Items.Add("10");
            cbKsInterval.Items.Add("15");
            cbKsInterval.Items.Add("30");
            cbKsInterval.Items.Add("60");

            chkKsAllowLan = new CheckBox
            {
                Text = "Разрешить локальную сеть (LAN)",
                Location = new Point(16, 118),
                Size = new Size(236, 20),
                Font = UiFonts.Regular85
            };
            chkKsAutoFailover = new CheckBox
            {
                Text = "Автопереключение профиля",
                Location = new Point(256, 118),
                Size = new Size(232, 20),
                Font = UiFonts.Regular85
            };
            chkKsStrictExit = new CheckBox
            {
                Text = "Строгий режим (держать блокировку после закрытия ZeroG)",
                Location = new Point(16, 144),
                Size = new Size(472, 20),
                Font = UiFonts.Regular85
            };

            cardSetKsMain.Controls.Add(chkKsEnabled);
            cardSetKsMain.Controls.Add(dotKsState);
            cardSetKsMain.Controls.Add(lblKsState);
            cardSetKsMain.Controls.Add(btnKsUnlock);
            cardSetKsMain.Controls.Add(lblKsMode);
            cardSetKsMain.Controls.Add(cbKsMode);
            cardSetKsMain.Controls.Add(lblKsInterval);
            cardSetKsMain.Controls.Add(cbKsInterval);
            cardSetKsMain.Controls.Add(chkKsAllowLan);
            cardSetKsMain.Controls.Add(chkKsAutoFailover);
            cardSetKsMain.Controls.Add(chkKsStrictExit);

            cardSetKsApps = new UiCard { Location = new Point(18, 188), Size = new Size(504, 236), Radius = 10 };
            pnlKillSwitch.Controls.Add(cardSetKsApps);

            lblKsAppsTitle = new Label
            {
                Text = "Приложения под защитой",
                Location = new Point(16, 10),
                Size = new Size(224, 18),
                Font = UiFonts.Semibold925
            };
            btnKsScanApps = new UiButton { Text = "Найти", Location = new Point(244, 7), Size = new Size(82, 24), Radius = 7, Font = new Font("Segoe UI", 8f) };
            btnKsAddApp = new UiButton { Text = "+ Файл", Location = new Point(332, 7), Size = new Size(78, 24), Radius = 7, Font = new Font("Segoe UI", 8f) };
            btnKsDelApp = new UiButton { Text = "Снять", Location = new Point(416, 7), Size = new Size(72, 24), Radius = 7, Font = new Font("Segoe UI", 8f) };

            inKsAppSearch = new UiInput { Location = new Point(16, 36), Size = new Size(252, 26) };
            tbKsAppSearch = inKsAppSearch.Inner;
            chkKsBuiltIn = new CheckBox
            {
                Text = "Авто: Antigravity / Codex / Skydive",
                Location = new Point(278, 39),
                Size = new Size(218, 20),
                Font = UiFonts.Regular85
            };
            chkKsSavedApps = new CheckBox { Text = "", Location = new Point(-200, -200), Size = new Size(10, 10), Visible = false };

            lbKsExtraApps = new UiListBox
            {
                Location = new Point(16, 68),
                Size = new Size(472, 156),
                ItemHeight = 36
            };

            cardSetKsApps.Controls.Add(lblKsAppsTitle);
            cardSetKsApps.Controls.Add(btnKsScanApps);
            cardSetKsApps.Controls.Add(btnKsAddApp);
            cardSetKsApps.Controls.Add(btnKsDelApp);
            cardSetKsApps.Controls.Add(inKsAppSearch);
            cardSetKsApps.Controls.Add(chkKsBuiltIn);
            cardSetKsApps.Controls.Add(chkKsSavedApps);
            cardSetKsApps.Controls.Add(lbKsExtraApps);

            btnKsApply = new UiButton
            {
                Text = "Применить защиту",
                Location = new Point(18, 434),
                Size = new Size(196, 36),
                Radius = 7,
                Font = UiFonts.Semibold925
            };
            lblKsAppsCount = new Label
            {
                Text = "",
                Location = new Point(226, 442),
                Size = new Size(296, 20),
                Font = UiFonts.Regular85,
                TextAlign = ContentAlignment.MiddleRight
            };
            pnlKillSwitch.Controls.Add(btnKsApply);
            pnlKillSwitch.Controls.Add(lblKsAppsCount);
        }

        private void BuildSettingsTab()
        {
            // Sub-navigation segmented menu (4 tabs)
            cardSetMenu = new UiCard { Location = new Point(18, 4), Size = new Size(504, 38), Radius = 9 };
            pnlSettings.Controls.Add(cardSetMenu);

            btnSetNavProxies = new UiButton { Text = "Прокси", Location = new Point(4, 4), Size = new Size(121, 30), Radius = 7, Font = UiFonts.Semibold9 };
            btnSetNavGeneral = new UiButton { Text = "Общие", Location = new Point(129, 4), Size = new Size(121, 30), Radius = 7, Font = UiFonts.Semibold9 };
            btnSetNavData = new UiButton { Text = "Данные", Location = new Point(254, 4), Size = new Size(121, 30), Radius = 7, Font = UiFonts.Semibold9 };
            btnSetNavAbout = new UiButton { Text = "Система", Location = new Point(379, 4), Size = new Size(121, 30), Radius = 7, Font = UiFonts.Semibold9 };
            cardSetMenu.Controls.Add(btnSetNavProxies);
            cardSetMenu.Controls.Add(btnSetNavGeneral);
            cardSetMenu.Controls.Add(btnSetNavData);
            cardSetMenu.Controls.Add(btnSetNavAbout);

            btnSetNavProxies.Click += (s, e) => SwitchSettingsSubTab(0);
            btnSetNavGeneral.Click += (s, e) => SwitchSettingsSubTab(1);
            btnSetNavData.Click += (s, e) => SwitchSettingsSubTab(2);
            btnSetNavAbout.Click += (s, e) => SwitchSettingsSubTab(3);

            // Sub-panels
            pnlSetProxies = new Panel { Location = new Point(0, 52), Size = new Size(540, 370), Visible = true };
            pnlSetGeneral = new Panel { Location = new Point(0, 52), Size = new Size(540, 370), Visible = false };
            pnlSetData = new Panel { Location = new Point(0, 52), Size = new Size(540, 370), Visible = false };
            pnlSetSystem = new Panel { Location = new Point(0, 52), Size = new Size(540, 370), Visible = false };
            pnlSettings.Controls.Add(pnlSetProxies);
            pnlSettings.Controls.Add(pnlSetGeneral);
            pnlSettings.Controls.Add(pnlSetData);
            pnlSettings.Controls.Add(pnlSetSystem);

            // === 0. ПРОКСИ ===
            lblSetTitle = new Label
            {
                Text = "Профили прокси",
                Location = new Point(18, 2),
                Size = new Size(200, 20),
                Font = new Font("Segoe UI Semibold", 10f)
            };
            pnlSetProxies.Controls.Add(lblSetTitle);

            cbSetList = new UiComboBox
            {
                Location = new Point(18, 28),
                Size = new Size(218, 28),
                Font = new Font("Segoe UI", 9f)
            };
            btnSetImportUri = new UiButton { Text = "Из ссылки", Location = new Point(242, 28), Size = new Size(88, 28), Radius = 7 };
            btnSetAdd = new UiButton { Text = "+ Добавить", Location = new Point(336, 28), Size = new Size(96, 28), Radius = 7 };
            btnSetDel = new UiButton { Text = "Удалить", Location = new Point(438, 28), Size = new Size(84, 28), Radius = 7 };
            pnlSetProxies.Controls.Add(cbSetList);
            pnlSetProxies.Controls.Add(btnSetImportUri);
            pnlSetProxies.Controls.Add(btnSetAdd);
            pnlSetProxies.Controls.Add(btnSetDel);

            cardSetProfile = new UiCard { Location = new Point(18, 66), Size = new Size(504, 248), Radius = 10 };
            pnlSetProxies.Controls.Add(cardSetProfile);

            lblSetName = new Label { Text = "Имя профиля", Location = new Point(16, 14), Size = new Size(200, 16), Font = new Font("Segoe UI", 8.25f) };
            inSetName = new UiInput { Location = new Point(16, 32), Size = new Size(340, 28) };
            tbSetName = inSetName.Inner;
            cardSetProfile.Controls.Add(lblSetName);
            cardSetProfile.Controls.Add(inSetName);

            lblSetProto = new Label { Text = "Протокол", Location = new Point(368, 14), Size = new Size(100, 16), Font = new Font("Segoe UI", 8.25f) };
            cbSetProto = new UiComboBox { Location = new Point(368, 32), Size = new Size(120, 28), Font = new Font("Segoe UI", 9f) };
            cbSetProto.Items.Add("HTTP");
            cbSetProto.Items.Add("SOCKS5");
            cardSetProfile.Controls.Add(lblSetProto);
            cardSetProfile.Controls.Add(cbSetProto);

            lblSetH = new Label { Text = "Сервер / Хост", Location = new Point(16, 68), Size = new Size(140, 16), Font = new Font("Segoe UI", 8.25f) };
            inSetH = new UiInput { Location = new Point(16, 86), Size = new Size(340, 28) };
            inSetH.Inner.Font = new Font("Consolas", 9.5f);
            tbSetH = inSetH.Inner;
            cardSetProfile.Controls.Add(lblSetH);
            cardSetProfile.Controls.Add(inSetH);

            lblSetPt = new Label { Text = "Порт", Location = new Point(368, 68), Size = new Size(80, 16), Font = new Font("Segoe UI", 8.25f) };
            inSetPt = new UiInput { Location = new Point(368, 86), Size = new Size(120, 28) };
            inSetPt.Inner.Font = new Font("Consolas", 9.5f);
            tbSetPt = inSetPt.Inner;
            cardSetProfile.Controls.Add(lblSetPt);
            cardSetProfile.Controls.Add(inSetPt);

            lblSetU = new Label { Text = "Логин", Location = new Point(16, 122), Size = new Size(140, 16), Font = new Font("Segoe UI", 8.25f) };
            inSetU = new UiInput { Location = new Point(16, 140), Size = new Size(228, 28) };
            tbSetU = inSetU.Inner;
            cardSetProfile.Controls.Add(lblSetU);
            cardSetProfile.Controls.Add(inSetU);

            lblSetPw = new Label { Text = "Пароль", Location = new Point(256, 122), Size = new Size(100, 16), Font = new Font("Segoe UI", 8.25f) };
            inSetPw = new UiInput { Location = new Point(256, 140), Size = new Size(232, 28) };
            inSetPw.Inner.UseSystemPasswordChar = true;
            tbSetPw = inSetPw.Inner;
            cardSetProfile.Controls.Add(lblSetPw);
            cardSetProfile.Controls.Add(inSetPw);

            btnSetActive = new UiButton { Text = "Сделать активным", Location = new Point(16, 180), Size = new Size(228, 32), Radius = 7 };
            btnSetTest = new UiButton { Text = "Проверить соединение", Location = new Point(256, 180), Size = new Size(232, 32), Radius = 7 };
            cardSetProfile.Controls.Add(btnSetActive);
            cardSetProfile.Controls.Add(btnSetTest);

            lblSetNote = new Label
            {
                Text = "Проверка выполняется напрямую и не затрагивает активный Xray.",
                Location = new Point(16, 218),
                Size = new Size(472, 22),
                Font = new Font("Segoe UI", 8.25f)
            };
            cardSetProfile.Controls.Add(lblSetNote);

            // === 1. ОБЩИЕ ===
            cardSetAppearance = new UiCard { Location = new Point(18, 4), Size = new Size(504, 68), Radius = 10 };
            pnlSetGeneral.Controls.Add(cardSetAppearance);

            lblSetThemeTitle = new Label
            {
                Text = "Тема оформления",
                Location = new Point(16, 14),
                Size = new Size(340, 20),
                Font = UiFonts.Semibold925
            };
            lblSetThemeDesc = new Label
            {
                Text = "Переключение между тёмной и светлой темой интерфейса",
                Location = new Point(16, 36),
                Size = new Size(340, 18),
                Font = new Font("Segoe UI", 8.25f)
            };
            cardSetAppearance.Controls.Add(lblSetThemeTitle);
            cardSetAppearance.Controls.Add(lblSetThemeDesc);
            cardSetAppearance.Controls.Add(btnTheme);

            cardSetOpts = new UiCard
            {
                Location = new Point(18, 84),
                Size = new Size(504, 184),
                Radius = 10,
                DividersY = new[] { 62, 124 }
            };
            pnlSetGeneral.Controls.Add(cardSetOpts);

            lblSetOptsTitle = new Label { Text = "", Location = new Point(-200, -200), Size = new Size(1, 1), Visible = false };

            chkSetAuthPac = new CheckBox
            {
                Text = "Проксировать вход в Google / ChatGPT в браузере (PAC)",
                Location = new Point(16, 12),
                Size = new Size(472, 22),
                Font = new Font("Segoe UI Semibold", 9f)
            };
            lblSetPacDesc = new Label
            {
                Text = "Автоматическая маршрутизация страниц авторизации через локальный PAC",
                Location = new Point(36, 36),
                Size = new Size(452, 18),
                Font = new Font("Segoe UI", 8f)
            };

            chkSetAutostart = new CheckBox
            {
                Text = "Запускать вместе с Windows (свёрнутым в трей)",
                Location = new Point(16, 74),
                Size = new Size(472, 22),
                Font = new Font("Segoe UI Semibold", 9f),
                Checked = AppCore.GetAutostartEnabled()
            };
            lblSetAutostartDesc = new Label
            {
                Text = "Автоматически запускает ZeroG в фоне при входе в систему",
                Location = new Point(36, 98),
                Size = new Size(452, 18),
                Font = new Font("Segoe UI", 8f)
            };

            chkSetAutoUpdate = new CheckBox
            {
                Text = "Проверять обновления автоматически при запуске",
                Location = new Point(16, 136),
                Size = new Size(472, 22),
                Font = new Font("Segoe UI Semibold", 9f)
            };
            lblSetAutoUpdateDesc = new Label
            {
                Text = "Уведомляет в шапке окна при выходе новой версии на GitHub",
                Location = new Point(36, 160),
                Size = new Size(452, 18),
                Font = new Font("Segoe UI", 8f)
            };

            cardSetOpts.Controls.Add(lblSetOptsTitle);
            cardSetOpts.Controls.Add(chkSetAuthPac);
            cardSetOpts.Controls.Add(lblSetPacDesc);
            cardSetOpts.Controls.Add(chkSetAutostart);
            cardSetOpts.Controls.Add(lblSetAutostartDesc);
            cardSetOpts.Controls.Add(chkSetAutoUpdate);
            cardSetOpts.Controls.Add(lblSetAutoUpdateDesc);

            // === 2. ДАННЫЕ ===
            cardSetData = new UiCard
            {
                Location = new Point(18, 4),
                Size = new Size(504, 136),
                Radius = 10,
                DividersY = new[] { 68 }
            };
            pnlSetData.Controls.Add(cardSetData);

            lblSetExpTitle = new Label { Text = "Экспорт конфигурации", Location = new Point(16, 14), Size = new Size(330, 20), Font = UiFonts.Semibold925 };
            lblSetExpDesc = new Label { Text = "Сохранить все профили и настройки в JSON-файл", Location = new Point(16, 36), Size = new Size(330, 18), Font = new Font("Segoe UI", 8.25f) };
            btnSetExport = new UiButton { Text = "Экспорт", Location = new Point(368, 18), Size = new Size(120, 32), Radius = 7 };

            lblSetImpTitle = new Label { Text = "Импорт конфигурации", Location = new Point(16, 82), Size = new Size(330, 20), Font = UiFonts.Semibold925 };
            lblSetImpDesc = new Label { Text = "Загрузить профили и настройки из JSON-файла", Location = new Point(16, 104), Size = new Size(330, 18), Font = new Font("Segoe UI", 8.25f) };
            btnSetImport = new UiButton { Text = "Импорт", Location = new Point(368, 86), Size = new Size(120, 32), Radius = 7 };

            cardSetData.Controls.Add(lblSetExpTitle);
            cardSetData.Controls.Add(lblSetExpDesc);
            cardSetData.Controls.Add(btnSetExport);
            cardSetData.Controls.Add(lblSetImpTitle);
            cardSetData.Controls.Add(lblSetImpDesc);
            cardSetData.Controls.Add(btnSetImport);

            lblSetDataNote = new Label
            {
                Text = "Пароли сохраняются внутри экспортируемого файла — храните его в безопасном месте.",
                Location = new Point(18, 152),
                Size = new Size(504, 24),
                Font = new Font("Segoe UI", 8.25f)
            };
            pnlSetData.Controls.Add(lblSetDataNote);

            // === 3. СИСТЕМА ===
            cardSetAbout = new UiCard
            {
                Location = new Point(18, 4),
                Size = new Size(504, 206),
                Radius = 10,
                DividersY = new[] { 68, 136 }
            };
            pnlSetSystem.Controls.Add(cardSetAbout);

            lblSetAppTitle = new Label { Text = "ZeroG", Location = new Point(16, 14), Size = new Size(58, 20), Font = UiFonts.Semibold925 };
            lblVersion = new Label
            {
                Text = "v" + AppCore.AppVersion,
                Location = new Point(76, 16),
                Size = new Size(76, 18),
                Font = new Font("Consolas", 8.25f),
                TextAlign = ContentAlignment.MiddleLeft
            };
            lblSetAppDesc = new Label { Text = "Релизы и обновления: github.com/dz633187-star/ZeroG", Location = new Point(16, 36), Size = new Size(298, 18), Font = new Font("Segoe UI", 8.25f) };
            btnCheckUpdate = new UiButton { Text = "Проверить обновления", Location = new Point(324, 18), Size = new Size(164, 32), Radius = 7 };

            dotPatch = new UiStatusDot { Location = new Point(16, 85), Size = new Size(14, 14) };
            lblPatch = new Label { Text = "Патч: проверка…", Location = new Point(36, 82), Size = new Size(280, 20), Font = UiFonts.Semibold925 };
            lblApp = new Label { Text = "", Location = new Point(16, 105), Size = new Size(300, 18), Font = new Font("Consolas", 7.75f) };
            btnPatch = new UiButton { Text = "Патч", Location = new Point(324, 86), Size = new Size(164, 32), Radius = 7, IconKind = UiIconKind.Shield };

            lblSetDbgTitle = new Label { Text = "Диагностика", Location = new Point(16, 150), Size = new Size(298, 20), Font = UiFonts.Semibold925 };
            lblSetDbgDesc = new Label { Text = "Отчёт о состоянии Xray, портов, TUN и логов", Location = new Point(16, 172), Size = new Size(298, 18), Font = new Font("Segoe UI", 8.25f) };
            btnSetDebug = new UiButton { Text = "Открыть отладку", Location = new Point(324, 154), Size = new Size(164, 32), Radius = 7 };

            cardSetAbout.Controls.Add(lblSetAppTitle);
            cardSetAbout.Controls.Add(lblVersion);
            cardSetAbout.Controls.Add(lblSetAppDesc);
            cardSetAbout.Controls.Add(btnCheckUpdate);
            cardSetAbout.Controls.Add(dotPatch);
            cardSetAbout.Controls.Add(lblPatch);
            cardSetAbout.Controls.Add(lblApp);
            cardSetAbout.Controls.Add(btnPatch);
            cardSetAbout.Controls.Add(lblSetDbgTitle);
            cardSetAbout.Controls.Add(lblSetDbgDesc);
            cardSetAbout.Controls.Add(btnSetDebug);

            // Persistent save button on Прокси / Общие sub-tabs
            btnSetSave = new UiButton
            {
                Text = "Сохранить изменения",
                Location = new Point(18, 434),
                Size = new Size(196, 36),
                Radius = 7,
                Font = UiFonts.Semibold925
            };
            // Hidden legacy cancel button kept non-null for existing theme refs
            btnSetCancel = new UiButton { Text = "Назад", Location = new Point(-200, -200), Size = new Size(10, 10), Visible = false };
            pnlSettings.Controls.Add(btnSetSave);
            pnlSettings.Controls.Add(btnSetCancel);

            SwitchSettingsSubTab(0);
        }

        private void SwitchSettingsSubTab(int subTab)
        {
            _setSubTab = subTab;
            pnlSetProxies.Visible = (subTab == 0);
            pnlSetGeneral.Visible = (subTab == 1);
            pnlSetData.Visible = (subTab == 2);
            pnlSetSystem.Visible = (subTab == 3);
            if (btnSetSave != null) btnSetSave.Visible = (subTab == 0 || subTab == 1);
            StyleSettingsSubTabs();
        }

        private void StyleSettingsSubTabs()
        {
            UiButton[] nav = { btnSetNavProxies, btnSetNavGeneral, btnSetNavData, btnSetNavAbout };
            for (int i = 0; i < nav.Length; i++)
            {
                if (nav[i] == null) continue;
                bool active = (i == _setSubTab);
                if (active)
                {
                    nav[i].Fill = _p.accent;
                    nav[i].Hover = _p.accentHover;
                    nav[i].Pressed = _p.accentPressed;
                    nav[i].ForeColor = Color.White;
                    nav[i].BorderWidth = 0;
                    nav[i].Font = UiFonts.Semibold9;
                }
                else
                {
                    nav[i].Fill = _p.card;
                    nav[i].Hover = _p.elevated;
                    nav[i].Pressed = _p.secondaryPressed;
                    nav[i].ForeColor = _p.muted;
                    nav[i].BorderWidth = 0;
                    nav[i].Font = UiFonts.Regular9;
                }
                nav[i].Invalidate();
            }
        }

        private void BuildDebugTab()
        {
            btnDbgBack = new UiButton { Text = "Назад", Location = new Point(18, 4), Size = new Size(92, 28), Radius = 6, IconKind = UiIconKind.ArrowLeft };
            lblDbgTitle = new Label
            {
                Text = "Диагностический отчёт (пароли скрыты)",
                Location = new Point(120, 8),
                Size = new Size(400, 20),
                Font = new Font("Segoe UI Semibold", 10f)
            };
            pnlDebug.Controls.Add(btnDbgBack);
            pnlDebug.Controls.Add(lblDbgTitle);

            tbDbgReport = new TextBox
            {
                Location = new Point(18, 40),
                Size = new Size(504, 366),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.None,
                WordWrap = true,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 8.25f),
                Text = ""
            };
            tbDbgReport.MouseWheel += (s, e) =>
            {
                SendMessage(tbDbgReport.Handle, 0x00B6, 0, (e.Delta > 0 ? -3 : 3));
            };
            pnlDebug.Controls.Add(tbDbgReport);

            btnDbgCopy = new UiButton { Text = "Скопировать отчёт", Location = new Point(18, 418), Size = new Size(168, 36), Radius = 7, Font = new Font("Segoe UI Semibold", 9f) };
            btnDbgRefresh = new UiButton { Text = "Обновить", Location = new Point(194, 418), Size = new Size(104, 36), Radius = 7, IconKind = UiIconKind.Refresh };
            btnDbgOpenLog = new UiButton { Text = "Папка Xray", Location = new Point(306, 418), Size = new Size(104, 36), Radius = 7 };
            lblDbgCopied = new Label { Text = "", Location = new Point(416, 426), Size = new Size(106, 20), Font = new Font("Segoe UI", 8.5f), TextAlign = ContentAlignment.MiddleRight };
            pnlDebug.Controls.Add(btnDbgCopy);
            pnlDebug.Controls.Add(btnDbgRefresh);
            pnlDebug.Controls.Add(btnDbgOpenLog);
            pnlDebug.Controls.Add(lblDbgCopied);
        }

        private void BuildCustomizeTab()
        {
            lblCustTitle = new Label
            {
                Text = "Персонализация главного экрана",
                Location = new Point(18, 4),
                Size = new Size(340, 22),
                Font = new Font("Segoe UI Semibold", 10.5f)
            };
            pnlCustomize.Controls.Add(lblCustTitle);

            cardCustList = new UiCard { Location = new Point(18, 32), Size = new Size(504, 214), Radius = 10 };
            pnlCustomize.Controls.Add(cardCustList);

            lbCustItems = new UiListBox { Location = new Point(14, 14), Size = new Size(376, 186) };
            cardCustList.Controls.Add(lbCustItems);

            btnCustUp = new UiButton { Text = "↑ Вверх", Location = new Point(400, 14), Size = new Size(90, 30), Radius = 6 };
            btnCustDown = new UiButton { Text = "↓ Вниз", Location = new Point(400, 50), Size = new Size(90, 30), Radius = 6 };
            btnCustAdd = new UiButton { Text = "+ Программа", Location = new Point(400, 92), Size = new Size(90, 30), Radius = 6 };
            btnCustDel = new UiButton { Text = "Удалить", Location = new Point(400, 128), Size = new Size(90, 30), Radius = 6 };
            btnCustReset = new UiButton { Text = "Сбросить", Location = new Point(400, 168), Size = new Size(90, 30), Radius = 6 };
            cardCustList.Controls.AddRange(new Control[] { btnCustUp, btnCustDown, btnCustAdd, btnCustDel, btnCustReset });

            cardCustEdit = new UiCard { Location = new Point(18, 256), Size = new Size(504, 124), Radius = 10 };
            pnlCustomize.Controls.Add(cardCustEdit);

            lblCustName = new Label { Text = "Название выбранной кнопки", Location = new Point(16, 12), Size = new Size(260, 16), Font = new Font("Segoe UI", 8.25f) };
            inCustLabel = new UiInput { Location = new Point(16, 32), Size = new Size(472, 28) };
            tbCustLabel = inCustLabel.Inner;
            chkCustVisible = new CheckBox { Text = "Показывать кнопку на главном экране", Location = new Point(16, 68), Size = new Size(340, 22) };
            chkCustPrimary = new CheckBox { Text = "Сделать широкой акцентной кнопкой (во всю ширину)", Location = new Point(16, 92), Size = new Size(420, 22) };
            cardCustEdit.Controls.AddRange(new Control[] { lblCustName, inCustLabel, chkCustVisible, chkCustPrimary });

            chkCustShowSys = new CheckBox { Text = "Показывать блок системного прокси и VPN на главном экране", Location = new Point(22, 390), Size = new Size(490, 22) };
            pnlCustomize.Controls.Add(chkCustShowSys);

            btnCustSave = new UiButton { Text = "Применить", Location = new Point(18, 422), Size = new Size(150, 36), Radius = 7, Font = UiFonts.Semibold925 };
            btnCustCancel = new UiButton { Text = "Отмена", Location = new Point(178, 422), Size = new Size(106, 36), Radius = 7 };
            pnlCustomize.Controls.Add(btnCustSave);
            pnlCustomize.Controls.Add(btnCustCancel);

            lbCustItems.SelectedIndexChanged += (s, e) => LoadCustFields();
            tbCustLabel.TextChanged += (s, e) =>
            {
                if (_updatingCust) return;
                int i = lbCustItems.SelectedIndex;
                if (i >= 0 && i < _custItems.Count) { _custItems[i].label = tbCustLabel.Text; RefreshCustList(i); }
            };
            chkCustVisible.CheckedChanged += (s, e) =>
            {
                if (_updatingCust) return;
                int i = lbCustItems.SelectedIndex;
                if (i >= 0 && i < _custItems.Count) { _custItems[i].visible = chkCustVisible.Checked; RefreshCustList(i); }
            };
            chkCustPrimary.CheckedChanged += (s, e) =>
            {
                if (_updatingCust) return;
                int i = lbCustItems.SelectedIndex;
                if (i >= 0 && i < _custItems.Count) { _custItems[i].primary = chkCustPrimary.Checked; RefreshCustList(i); }
            };
            btnCustUp.Click += (s, e) =>
            {
                int i = lbCustItems.SelectedIndex;
                if (i <= 0 || i >= _custItems.Count) return;
                var tmp = _custItems[i]; _custItems[i] = _custItems[i - 1]; _custItems[i - 1] = tmp;
                RefreshCustList(i - 1);
            };
            btnCustDown.Click += (s, e) =>
            {
                int i = lbCustItems.SelectedIndex;
                if (i < 0 || i >= _custItems.Count - 1) return;
                var tmp = _custItems[i]; _custItems[i] = _custItems[i + 1]; _custItems[i + 1] = tmp;
                RefreshCustList(i + 1);
            };
            btnCustAdd.Click += (s, e) =>
            {
                using (var ofd = new OpenFileDialog())
                {
                    ofd.Filter = "Программы (*.exe;*.cmd;*.bat)|*.exe;*.cmd;*.bat|Все файлы (*.*)|*.*";
                    if (ofd.ShowDialog(this) == DialogResult.OK)
                    {
                        _custItems.Add(new HomeButtonItem
                        {
                            id = "custom:" + Guid.NewGuid().ToString("N").Substring(0, 8),
                            label = Path.GetFileNameWithoutExtension(ofd.FileName),
                            visible = true,
                            primary = false,
                            customPath = ofd.FileName,
                            customArgs = "",
                            chromiumFlag = AppCore.IsChromiumBrowser(ofd.FileName)
                        });
                        RefreshCustList(_custItems.Count - 1);
                    }
                }
            };
            btnCustDel.Click += (s, e) =>
            {
                int i = lbCustItems.SelectedIndex;
                if (i < 0 || i >= _custItems.Count || !_custItems[i].IsCustom()) return;
                _custItems.RemoveAt(i);
                RefreshCustList(Math.Max(0, i - 1));
            };
            btnCustReset.Click += (s, e) =>
            {
                _custItems = AppCore.GetDefaultHomeButtons();
                chkCustShowSys.Checked = true;
                RefreshCustList(0);
            };
            btnCustSave.Click += (s, e) =>
            {
                _settings.homeButtons = _custItems;
                _settings.showPatchCard = chkCustShowSys.Checked;
                AppCore.SaveSettings(_settings);
                RebuildHomeLaunchers();
                SwitchTab(0);
            };
            btnCustCancel.Click += (s, e) => SwitchTab(0);
        }

        private void LoadCustomizePanel()
        {
            _custItems = new List<HomeButtonItem>();
            var src = (_settings.homeButtons != null && _settings.homeButtons.Count > 0)
                ? _settings.homeButtons : AppCore.GetDefaultHomeButtons();
            foreach (var it in src) _custItems.Add(it.Clone());
            chkCustShowSys.Checked = (_settings.showPatchCard != false);
            RefreshCustList(0);
        }

        private void RefreshCustList(int selIdx)
        {
            _updatingCust = true;
            lbCustItems.Items.Clear();
            foreach (var it in _custItems)
            {
                string st = (it.visible ? "Показана" : "Скрыта") + (it.primary ? " · Широкая" : "") + (it.IsCustom() ? " · Своя" : " · Встроенная");
                lbCustItems.Items.Add(it.label + "\n" + st);
            }
            if (selIdx >= 0 && selIdx < lbCustItems.Items.Count) lbCustItems.SelectedIndex = selIdx;
            _updatingCust = false;
            LoadCustFields();
        }

        private void LoadCustFields()
        {
            int i = lbCustItems.SelectedIndex;
            bool ok = (i >= 0 && i < _custItems.Count);
            _updatingCust = true;
            tbCustLabel.Enabled = ok; chkCustVisible.Enabled = ok; chkCustPrimary.Enabled = ok;
            if (ok)
            {
                tbCustLabel.Text = _custItems[i].label ?? "";
                chkCustVisible.Checked = _custItems[i].visible;
                chkCustPrimary.Checked = _custItems[i].primary;
                btnCustDel.Enabled = _custItems[i].IsCustom();
            }
            else
            {
                tbCustLabel.Text = ""; chkCustVisible.Checked = false; chkCustPrimary.Checked = false; btnCustDel.Enabled = false;
            }
            _updatingCust = false;
        }

    }
}
