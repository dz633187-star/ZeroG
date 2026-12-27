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
{    public class DiagnosticsDialog : Form
    {
        private AppSettings _settings;
        private Palette _p;
        private TextBox tbReport;
        private UiButton btnCopy, btnRefresh, btnOpenLog, btnClose;
        private Label lblCopied;

        public DiagnosticsDialog(AppSettings settings, Palette palette, Icon icon)
        {
            _settings = settings;
            _p = palette;
            if (icon != null) Icon = icon;

            Text = "Отладочная информация — Antigravity Proxy v" + AppCore.AppVersion;
            ClientSize = new Size(640, 500);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = _p.bg;
            Font = new Font("Segoe UI", 9f);
            AutoScaleMode = AutoScaleMode.None;
            HandleCreated += (s, e) => UiDraw.ApplyWindowTheme(this, _p, _settings.theme == "dark");

            var lblTitle = new Label
            {
                Text = "Диагностический отчёт (пароли скрыты)",
                Location = new Point(18, 14),
                Size = new Size(420, 22),
                ForeColor = _p.ink,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI Semibold", 10.5f)
            };
            Controls.Add(lblTitle);

            tbReport = new TextBox
            {
                Location = new Point(18, 44),
                Size = new Size(604, 392),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                BackColor = _p.inputBg,
                ForeColor = _p.ink,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 8.5f),
                Text = "Сбор отладочной информации…"
            };
            Controls.Add(tbReport);

            btnCopy = new UiButton
            {
                Text = "Скопировать отчёт",
                Location = new Point(18, 448),
                Size = new Size(160, 36),
                Radius = 7,
                Fill = _p.accent,
                Hover = _p.accentHover,
                Pressed = _p.accentPressed,
                BorderWidth = 0,
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 9f)
            };
            Controls.Add(btnCopy);

            btnRefresh = new UiButton { Text = "Обновить", Location = new Point(186, 448), Size = new Size(96, 36), Radius = 7 };
            StyleSec(btnRefresh);
            Controls.Add(btnRefresh);

            btnOpenLog = new UiButton { Text = "Папка Xray", Location = new Point(290, 448), Size = new Size(106, 36), Radius = 7 };
            StyleSec(btnOpenLog);
            Controls.Add(btnOpenLog);

            lblCopied = new Label
            {
                Text = "",
                Location = new Point(404, 456),
                Size = new Size(122, 20),
                ForeColor = _p.ok,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 8.5f),
                TextAlign = ContentAlignment.MiddleRight
            };
            Controls.Add(lblCopied);

            btnClose = new UiButton { Text = "Закрыть", Location = new Point(532, 448), Size = new Size(90, 36), Radius = 7 };
            StyleSec(btnClose);
            Controls.Add(btnClose);

            btnCopy.Click += (s, e) =>
            {
                try
                {
                    if (!string.IsNullOrEmpty(tbReport.Text))
                    {
                        Clipboard.SetText(tbReport.Text);
                        lblCopied.Text = "Скопировано";
                    }
                }
                catch { }
            };

            btnRefresh.Click += (s, e) => LoadReportAsync();

            btnOpenLog.Click += (s, e) =>
            {
                try
                {
                    string dir = Directory.Exists(AppCore.XrayDir) ? AppCore.XrayDir : Path.GetTempPath();
                    Process.Start("explorer.exe", "\"" + dir + "\"");
                }
                catch { }
            };

            btnClose.Click += (s, e) => Close();
            Shown += (s, e) => LoadReportAsync();
        }

        private void StyleSec(UiButton b)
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

        private async void LoadReportAsync()
        {
            btnRefresh.Enabled = false;
            lblCopied.Text = "";
            tbReport.Text = "Сбор отладочной информации (проверка портов, Xray, патча)…";
            string report = await Task.Run(() => AppCore.BuildDiagnosticsReport(_settings));
            tbReport.Text = report;
            tbReport.SelectionStart = 0;
            tbReport.SelectionLength = 0;
            btnRefresh.Enabled = true;
        }
    }

    public class CustomizeHomeDialog : Form
    {
        private AppSettings _settings;
        private List<HomeButtonItem> _items;
        private Palette _p;
        private UiListBox lbItems;
        private TextBox tbLabel;
        private CheckBox chkVisible, chkPrimary, chkShowPatch;
        private UiButton btnUp, btnDown, btnAddExe, btnDel, btnReset, btnSave, btnCancel;
        private bool _loading = false;

        public CustomizeHomeDialog(AppSettings settings, Palette palette, Icon icon)
        {
            _settings = settings;
            _p = palette;
            if (icon != null) Icon = icon;

            _items = new List<HomeButtonItem>();
            var src = (settings.homeButtons != null && settings.homeButtons.Count > 0)
                ? settings.homeButtons
                : AppCore.GetDefaultHomeButtons();
            foreach (var it in src) _items.Add(it.Clone());

            Text = "Персонализация главного экрана";
            ClientSize = new Size(500, 504);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = _p.bg;
            Font = UiFonts.Regular9;
            AutoScaleMode = AutoScaleMode.None;
            HandleCreated += (s, e) => UiDraw.ApplyWindowTheme(this, _p, _settings.theme == "dark");

            BuildUI();
            RefreshList(0);
        }

        private void StyleSec(UiButton b, Color? hoverBorder = null)
        {
            b.Fill = _p.secondaryFill;
            b.Hover = _p.secondaryHover;
            b.Pressed = _p.secondaryPressed;
            b.BorderColor = _p.secondaryBorder;
            b.HoverBorderColor = hoverBorder ?? _p.secondaryHoverBorder;
            b.BorderWidth = 1;
            b.ForeColor = _p.secondaryText;
            b.DisabledFill = _p.disabledFill;
            b.DisabledText = _p.disabledText;
        }

        private void BuildUI()
        {
            var lblTitle = new Label
            {
                Text = "Кнопки быстрого запуска",
                Location = new Point(18, 14),
                Size = new Size(300, 22),
                ForeColor = _p.ink,
                BackColor = Color.Transparent,
                Font = UiFonts.Semibold105
            };
            Controls.Add(lblTitle);

            var cardList = new UiCard
            {
                Location = new Point(18, 44),
                Size = new Size(464, 214),
                FillColor = _p.card,
                BorderColor = _p.border,
                Radius = 10
            };
            Controls.Add(cardList);

            lbItems = new UiListBox
            {
                Location = new Point(12, 12),
                Size = new Size(340, 190),
                BackColor = _p.inputBg,
                ItemBackColor = _p.inputBg,
                ItemForeColor = _p.ink,
                SubTextColor = _p.muted,
                SelectedItemBackColor = _p.accent,
                SelectedItemForeColor = Color.White
            };
            cardList.Controls.Add(lbItems);

            btnUp = new UiButton { Text = "↑ Вверх", Location = new Point(362, 12), Size = new Size(90, 30), Radius = 6 };
            btnDown = new UiButton { Text = "↓ Вниз", Location = new Point(362, 48), Size = new Size(90, 30), Radius = 6 };
            btnAddExe = new UiButton { Text = "+ Программа", Location = new Point(362, 92), Size = new Size(90, 30), Radius = 6 };
            btnDel = new UiButton { Text = "Удалить", Location = new Point(362, 128), Size = new Size(90, 30), Radius = 6 };
            btnReset = new UiButton { Text = "Сбросить", Location = new Point(362, 172), Size = new Size(90, 30), Radius = 6 };

            StyleSec(btnUp);
            StyleSec(btnDown);
            StyleSec(btnAddExe, _p.accent);
            StyleSec(btnDel, _p.err);
            StyleSec(btnReset);

            cardList.Controls.Add(btnUp);
            cardList.Controls.Add(btnDown);
            cardList.Controls.Add(btnAddExe);
            cardList.Controls.Add(btnDel);
            cardList.Controls.Add(btnReset);

            var cardProps = new UiCard
            {
                Location = new Point(18, 268),
                Size = new Size(464, 124),
                FillColor = _p.card,
                BorderColor = _p.border,
                Radius = 10
            };
            Controls.Add(cardProps);

            cardProps.Controls.Add(new Label
            {
                Text = "Название выбранной кнопки",
                Location = new Point(14, 12),
                Size = new Size(260, 16),
                ForeColor = _p.muted,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 8.25f)
            });

            tbLabel = new TextBox
            {
                Location = new Point(14, 32),
                Size = new Size(436, 24),
                BackColor = _p.inputBg,
                ForeColor = _p.ink,
                BorderStyle = BorderStyle.FixedSingle
            };
            cardProps.Controls.Add(tbLabel);

            chkVisible = new CheckBox
            {
                Text = "Показывать кнопку на главном экране",
                Location = new Point(14, 66),
                Size = new Size(436, 20),
                ForeColor = _p.ink,
                BackColor = Color.Transparent
            };
            chkPrimary = new CheckBox
            {
                Text = "Сделать широкой акцентной кнопкой (во всю ширину)",
                Location = new Point(14, 92),
                Size = new Size(436, 20),
                ForeColor = _p.muted,
                BackColor = Color.Transparent
            };
            cardProps.Controls.Add(chkVisible);
            cardProps.Controls.Add(chkPrimary);

            chkShowPatch = new CheckBox
            {
                Text = "Показывать блок системного прокси и VPN на главном экране",
                Location = new Point(22, 404),
                Size = new Size(456, 22),
                ForeColor = _p.ink,
                BackColor = Color.Transparent,
                Checked = (_settings.showPatchCard != false)
            };
            Controls.Add(chkShowPatch);

            btnSave = new UiButton
            {
                Text = "Применить",
                Location = new Point(18, 444),
                Size = new Size(156, 38),
                Radius = 7,
                Fill = _p.accent,
                Hover = _p.accentHover,
                Pressed = _p.accentPressed,
                BorderWidth = 0,
                ForeColor = Color.White,
                Font = UiFonts.Semibold95
            };
            btnCancel = new UiButton { Text = "Отмена", Location = new Point(184, 444), Size = new Size(106, 38), Radius = 7 };
            StyleSec(btnCancel);
            Controls.Add(btnSave);
            Controls.Add(btnCancel);

            lbItems.SelectedIndexChanged += (s, e) => LoadSelected();

            tbLabel.TextChanged += (s, e) =>
            {
                if (_loading) return;
                int idx = lbItems.SelectedIndex;
                if (idx >= 0 && idx < _items.Count)
                {
                    _items[idx].label = tbLabel.Text;
                    UpdateListItemText(idx);
                }
            };

            chkVisible.CheckedChanged += (s, e) =>
            {
                if (_loading) return;
                int idx = lbItems.SelectedIndex;
                if (idx >= 0 && idx < _items.Count)
                {
                    _items[idx].visible = chkVisible.Checked;
                    UpdateListItemText(idx);
                }
            };

            chkPrimary.CheckedChanged += (s, e) =>
            {
                if (_loading) return;
                int idx = lbItems.SelectedIndex;
                if (idx >= 0 && idx < _items.Count)
                {
                    _items[idx].primary = chkPrimary.Checked;
                    UpdateListItemText(idx);
                }
            };

            btnUp.Click += (s, e) =>
            {
                int idx = lbItems.SelectedIndex;
                if (idx <= 0 || idx >= _items.Count) return;
                var tmp = _items[idx - 1];
                _items[idx - 1] = _items[idx];
                _items[idx] = tmp;
                RefreshList(idx - 1);
            };

            btnDown.Click += (s, e) =>
            {
                int idx = lbItems.SelectedIndex;
                if (idx < 0 || idx >= _items.Count - 1) return;
                var tmp = _items[idx + 1];
                _items[idx + 1] = _items[idx];
                _items[idx] = tmp;
                RefreshList(idx + 1);
            };

            btnAddExe.Click += (s, e) =>
            {
                using (var ofd = new OpenFileDialog())
                {
                    ofd.Title = "Выберите программу для главного экрана";
                    ofd.Filter = "Приложения (*.exe;*.cmd;*.bat)|*.exe;*.cmd;*.bat|Все файлы (*.*)|*.*";
                    if (ofd.ShowDialog(this) == DialogResult.OK)
                    {
                        string name = Path.GetFileNameWithoutExtension(ofd.FileName);
                        _items.Add(new HomeButtonItem
                        {
                            id = "custom:" + Guid.NewGuid().ToString("N").Substring(0, 8),
                            label = name,
                            visible = true,
                            primary = false,
                            customPath = ofd.FileName,
                            customArgs = "",
                            chromiumFlag = false
                        });
                        RefreshList(_items.Count - 1);
                    }
                }
            };

            btnDel.Click += (s, e) =>
            {
                int idx = lbItems.SelectedIndex;
                if (idx < 0 || idx >= _items.Count) return;
                if (!_items[idx].IsCustom())
                {
                    MessageBox.Show("Встроенную кнопку нельзя удалить — просто снимите галочку «Показывать кнопку».", "Персонализация", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                _items.RemoveAt(idx);
                RefreshList(Math.Min(idx, _items.Count - 1));
            };

            btnReset.Click += (s, e) =>
            {
                _items = AppCore.GetDefaultHomeButtons();
                chkShowPatch.Checked = true;
                RefreshList(0);
            };

            btnSave.Click += (s, e) =>
            {
                _settings.homeButtons = _items;
                _settings.showPatchCard = chkShowPatch.Checked;
                AppCore.SaveSettings(_settings);
                DialogResult = DialogResult.OK;
                Close();
            };

            btnCancel.Click += (s, e) =>
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };
        }

        private string FormatItem(HomeButtonItem it)
        {
            string state = it.visible ? "Показана" : "Скрыта";
            string style = it.primary ? " · Широкая" : "";
            string kind = it.IsCustom() ? (" · " + Path.GetFileName(it.customPath ?? "")) : " · Встроенная";
            return string.Format("{0}\n{1}{2}{3}", string.IsNullOrEmpty(it.label) ? it.id : it.label, state, style, kind);
        }

        private void UpdateListItemText(int idx)
        {
            if (idx < 0 || idx >= lbItems.Items.Count) return;
            _loading = true;
            lbItems.Items[idx] = FormatItem(_items[idx]);
            _loading = false;
        }

        private void RefreshList(int selIdx)
        {
            _loading = true;
            lbItems.Items.Clear();
            foreach (var it in _items) lbItems.Items.Add(FormatItem(it));
            if (selIdx >= 0 && selIdx < lbItems.Items.Count)
                lbItems.SelectedIndex = selIdx;
            else if (lbItems.Items.Count > 0)
                lbItems.SelectedIndex = 0;
            _loading = false;
            LoadSelected();
        }

        private void LoadSelected()
        {
            int idx = lbItems.SelectedIndex;
            if (idx < 0 || idx >= _items.Count) return;
            _loading = true;
            var it = _items[idx];
            tbLabel.Text = it.label ?? "";
            chkVisible.Checked = it.visible;
            chkPrimary.Checked = it.primary;
            btnDel.Enabled = it.IsCustom();
            _loading = false;
        }
    }

    public class SettingsDialog : Form
    {
        private AppSettings _settings;
        private List<ProxyItem> _localProxies;
        private int _localActiveIdx;
        private int _currentIdx;
        private Palette _p;

        private UiComboBox cbList, cbProto;
        private UiButton btnAdd, btnDel, btnActive, btnTest, btnSave, btnCancel, btnDebug;
        private TextBox tbName, tbH, tbPt, tbU, tbPw;
        private RadioButton rbDark, rbLight;
        private CheckBox chkAutoUpdate, chkAuthBrowserProxy;
        private Label lblNote;
        private bool _updatingCb = false;

        public bool SettingsChanged { get; private set; }

        public SettingsDialog(AppSettings settings, Palette palette, Icon icon)
        {
            _settings = settings;
            _p = palette;
            if (icon != null) Icon = icon;

            _localProxies = new List<ProxyItem>();
            foreach (var px in settings.proxies) _localProxies.Add(px.Clone());
            if (_localProxies.Count == 0) _localProxies.Add(new ProxyItem());
            _localActiveIdx = settings.activeProxyIndex;
            if (_localActiveIdx < 0 || _localActiveIdx >= _localProxies.Count) _localActiveIdx = 0;
            _currentIdx = _localActiveIdx;

            Text = "Настройки";
            ClientSize = new Size(476, 574);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = _p.bg;
            Font = new Font("Segoe UI", 9f);
            AutoScaleMode = AutoScaleMode.None;
            HandleCreated += (s, e) => UiDraw.ApplyWindowTheme(this, _p, _settings.theme == "dark");

            BuildControls();
            RefreshList(_currentIdx);
            LoadFields(_currentIdx);
        }

        private void StyleSec(UiButton b, Color? hoverBorder = null)
        {
            b.Fill = _p.secondaryFill;
            b.Hover = _p.secondaryHover;
            b.Pressed = _p.secondaryPressed;
            b.BorderColor = _p.secondaryBorder;
            b.HoverBorderColor = hoverBorder ?? _p.secondaryHoverBorder;
            b.BorderWidth = 1;
            b.ForeColor = _p.secondaryText;
            b.DisabledFill = _p.disabledFill;
            b.DisabledText = _p.disabledText;
        }

        private void BuildControls()
        {
            var lblTitle = new Label
            {
                Text = "Профили прокси",
                Location = new Point(20, 16),
                Size = new Size(220, 24),
                ForeColor = _p.ink,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI Semibold", 11f)
            };
            Controls.Add(lblTitle);

            cbList = new UiComboBox
            {
                Location = new Point(20, 48),
                Size = new Size(248, 28),
                Font = new Font("Segoe UI", 9f),
                BackColor = _p.elevated,
                ForeColor = _p.ink,
                ItemBackColor = _p.elevated,
                ItemForeColor = _p.ink,
                SelectedItemBackColor = _p.accent,
                SelectedItemForeColor = Color.White
            };
            Controls.Add(cbList);

            btnAdd = new UiButton { Text = "+ Добавить", Location = new Point(276, 47), Size = new Size(96, 28), Radius = 6 };
            StyleSec(btnAdd, _p.accent);
            Controls.Add(btnAdd);

            btnDel = new UiButton { Text = "Удалить", Location = new Point(378, 47), Size = new Size(78, 28), Radius = 6 };
            StyleSec(btnDel, _p.err);
            Controls.Add(btnDel);

            var card = new UiCard
            {
                Location = new Point(20, 88),
                Size = new Size(436, 252),
                FillColor = _p.card,
                BorderColor = _p.border,
                Radius = 10
            };
            Controls.Add(card);

            card.Controls.Add(new Label { Text = "Имя профиля", Location = new Point(16, 14), Size = new Size(200, 16), ForeColor = _p.muted, BackColor = Color.Transparent, Font = new Font("Segoe UI", 8.5f) });
            tbName = new TextBox { Location = new Point(16, 33), Size = new Size(286, 24), BackColor = _p.inputBg, ForeColor = _p.ink, BorderStyle = BorderStyle.FixedSingle };
            card.Controls.Add(tbName);

            card.Controls.Add(new Label { Text = "Протокол", Location = new Point(312, 14), Size = new Size(100, 16), ForeColor = _p.muted, BackColor = Color.Transparent, Font = new Font("Segoe UI", 8.5f) });
            cbProto = new UiComboBox
            {
                Location = new Point(312, 32),
                Size = new Size(108, 26),
                Font = new Font("Segoe UI", 9f),
                BackColor = _p.elevated,
                ForeColor = _p.ink,
                ItemBackColor = _p.elevated,
                ItemForeColor = _p.ink,
                SelectedItemBackColor = _p.accent,
                SelectedItemForeColor = Color.White
            };
            cbProto.Items.Add("HTTP");
            cbProto.Items.Add("SOCKS5");
            card.Controls.Add(cbProto);

            card.Controls.Add(new Label { Text = "Сервер / Хост", Location = new Point(16, 68), Size = new Size(140, 16), ForeColor = _p.muted, BackColor = Color.Transparent, Font = new Font("Segoe UI", 8.5f) });
            tbH = new TextBox { Location = new Point(16, 87), Size = new Size(286, 24), BackColor = _p.inputBg, ForeColor = _p.ink, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 9.5f) };
            card.Controls.Add(tbH);

            card.Controls.Add(new Label { Text = "Порт", Location = new Point(312, 68), Size = new Size(80, 16), ForeColor = _p.muted, BackColor = Color.Transparent, Font = new Font("Segoe UI", 8.5f) });
            tbPt = new TextBox { Location = new Point(312, 87), Size = new Size(108, 24), BackColor = _p.inputBg, ForeColor = _p.ink, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 9.5f) };
            card.Controls.Add(tbPt);

            card.Controls.Add(new Label { Text = "Логин", Location = new Point(16, 122), Size = new Size(140, 16), ForeColor = _p.muted, BackColor = Color.Transparent, Font = new Font("Segoe UI", 8.5f) });
            tbU = new TextBox { Location = new Point(16, 141), Size = new Size(196, 24), BackColor = _p.inputBg, ForeColor = _p.ink, BorderStyle = BorderStyle.FixedSingle };
            card.Controls.Add(tbU);

            card.Controls.Add(new Label { Text = "Пароль", Location = new Point(224, 122), Size = new Size(100, 16), ForeColor = _p.muted, BackColor = Color.Transparent, Font = new Font("Segoe UI", 8.5f) });
            tbPw = new TextBox { Location = new Point(224, 141), Size = new Size(196, 24), UseSystemPasswordChar = true, BackColor = _p.inputBg, ForeColor = _p.ink, BorderStyle = BorderStyle.FixedSingle };
            card.Controls.Add(tbPw);

            btnActive = new UiButton { Text = "Сделать активным", Location = new Point(16, 180), Size = new Size(196, 32), Radius = 6 };
            card.Controls.Add(btnActive);

            btnTest = new UiButton { Text = "Проверить соединение", Location = new Point(224, 180), Size = new Size(196, 32), Radius = 6 };
            StyleSec(btnTest);
            card.Controls.Add(btnTest);

            lblNote = new Label
            {
                Text = "Проверка выполняется напрямую и не затрагивает активный Xray.",
                Location = new Point(16, 218),
                Size = new Size(404, 28),
                ForeColor = _p.muted,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 8.25f)
            };
            card.Controls.Add(lblNote);

            var themeCard = new UiCard
            {
                Location = new Point(20, 352),
                Size = new Size(436, 134),
                FillColor = _p.card,
                BorderColor = _p.border,
                Radius = 10
            };
            Controls.Add(themeCard);

            themeCard.Controls.Add(new Label
            {
                Text = "Оформление, обновления и браузер",
                Location = new Point(16, 12),
                Size = new Size(280, 20),
                ForeColor = _p.ink,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI Semibold", 9.5f)
            });
            rbDark = new RadioButton { Text = "Тёмная", Location = new Point(18, 38), Size = new Size(110, 22), ForeColor = _p.ink, BackColor = Color.Transparent };
            rbLight = new RadioButton { Text = "Светлая", Location = new Point(140, 38), Size = new Size(110, 22), ForeColor = _p.ink, BackColor = Color.Transparent };
            if (_settings.theme == "dark") rbDark.Checked = true; else rbLight.Checked = true;
            themeCard.Controls.Add(rbDark);
            themeCard.Controls.Add(rbLight);

            chkAutoUpdate = new CheckBox
            {
                Text = "Проверять обновления автоматически при запуске",
                Location = new Point(18, 68),
                Size = new Size(400, 22),
                ForeColor = _p.muted,
                BackColor = Color.Transparent,
                Checked = (_settings.autoCheckUpdates != false)
            };
            themeCard.Controls.Add(chkAutoUpdate);

            chkAuthBrowserProxy = new CheckBox
            {
                Text = "Проксировать вход в Google в браузере (PAC для Auth)",
                Location = new Point(18, 96),
                Size = new Size(404, 22),
                ForeColor = _p.muted,
                BackColor = Color.Transparent,
                Checked = (_settings.authBrowserProxy != false)
            };
            themeCard.Controls.Add(chkAuthBrowserProxy);

            btnSave = new UiButton
            {
                Text = "Сохранить изменения",
                Location = new Point(20, 508),
                Size = new Size(184, 40),
                Radius = 7,
                Fill = _p.accent,
                Hover = _p.accentHover,
                Pressed = _p.accentPressed,
                BorderWidth = 0,
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 9.5f)
            };
            Controls.Add(btnSave);

            btnCancel = new UiButton { Text = "Отмена", Location = new Point(214, 508), Size = new Size(104, 40), Radius = 7 };
            StyleSec(btnCancel);
            Controls.Add(btnCancel);

            btnDebug = new UiButton { Text = "Отладка", Location = new Point(328, 508), Size = new Size(128, 40), Radius = 7 };
            StyleSec(btnDebug);
            Controls.Add(btnDebug);

            btnDebug.Click += (s, e) =>
            {
                using (var dlg = new DiagnosticsDialog(_settings, _p, Icon))
                {
                    dlg.ShowDialog(this);
                }
            };

            cbList.SelectedIndexChanged += (s, e) =>
            {
                if (!_updatingCb && cbList.SelectedIndex >= 0)
                {
                    SaveFields();
                    _currentIdx = cbList.SelectedIndex;
                    LoadFields(_currentIdx);
                }
            };

            btnAdd.Click += (s, e) =>
            {
                SaveFields();
                var newItem = new ProxyItem { name = "Прокси " + (_localProxies.Count + 1), protocol = "http", host = "", port = "8000" };
                _localProxies.Add(newItem);
                _currentIdx = _localProxies.Count - 1;
                RefreshList(_currentIdx);
                LoadFields(_currentIdx);
                tbName.Focus();
                tbName.SelectAll();
                lblNote.Text = "Новый профиль создан. Заполните поля и сохраните изменения.";
                lblNote.ForeColor = _p.muted;
            };

            btnDel.Click += (s, e) =>
            {
                if (_localProxies.Count <= 1)
                {
                    MessageBox.Show("Нельзя удалить единственный профиль.", "Antigravity Proxy", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                int rem = _currentIdx;
                _localProxies.RemoveAt(rem);
                if (_localActiveIdx == rem) _localActiveIdx = 0;
                else if (_localActiveIdx > rem) _localActiveIdx--;
                if (_currentIdx >= _localProxies.Count) _currentIdx = _localProxies.Count - 1;
                RefreshList(_currentIdx);
                LoadFields(_currentIdx);
                lblNote.Text = "Профиль удалён.";
                lblNote.ForeColor = _p.muted;
            };

            btnActive.Click += (s, e) =>
            {
                SaveFields();
                _localActiveIdx = _currentIdx;
                RefreshList(_currentIdx);
                UpdateActiveButton(_currentIdx);
                lblNote.Text = string.Format("«{0}» выбран активным. Нажмите «Сохранить изменения».", _localProxies[_currentIdx].name);
                lblNote.ForeColor = _p.accent;
            };

            btnTest.Click += async (s, e) =>
            {
                SaveFields();
                var cur = _localProxies[_currentIdx];
                if (string.IsNullOrEmpty(cur.host))
                {
                    lblNote.Text = "Укажите адрес сервера перед проверкой.";
                    lblNote.ForeColor = _p.err;
                    return;
                }
                btnTest.Enabled = false;
                btnTest.Text = "Проверка…";
                lblNote.Text = string.Format("Проверка {0} ({1}://{2}:{3})…", cur.name, cur.NormalizedProtocol(), cur.host, cur.port);
                lblNote.ForeColor = _p.warn;

                try
                {
                    string proto = cur.NormalizedProtocol();
                    var info = await Task.Run(() => AppCore.CheckDirectProxyInfo(cur.host, cur.port, cur.user, cur.pass, proto));
                    if (info.Ok)
                    {
                        if (proto == "socks")
                        {
                            lblNote.Text = string.Format("Готово: {0} ({1} мс)", info.Note, info.PingMs);
                            lblNote.ForeColor = _p.ok;
                        }
                        else
                        {
                            string loc = string.IsNullOrEmpty(info.Country) ? "" : string.Format(" ({0}, {1})", info.Country, info.City);
                            lblNote.Text = string.Format("OK: {0}{1} · {2} мс · замер скорости…", info.Ip, loc, info.PingMs);
                            lblNote.ForeColor = _p.ok;

                            var sp = await Task.Run(() => AppCore.MeasureSpeed(cur.host, cur.port, cur.user, cur.pass));
                            string spStr = sp.Ok ? string.Format(" · {0} Мбит/с", sp.Mbps) : "";
                            lblNote.Text = string.Format("OK: {0}{1} · {2} мс{3}", info.Ip, loc, info.PingMs, spStr);
                            lblNote.ForeColor = _p.ok;
                        }
                    }
                    else
                    {
                        lblNote.Text = "Ошибка: " + info.Error;
                        lblNote.ForeColor = _p.err;
                    }
                }
                catch (Exception ex)
                {
                    lblNote.Text = "Ошибка: " + ex.Message;
                    lblNote.ForeColor = _p.err;
                }
                finally
                {
                    btnTest.Enabled = true;
                    btnTest.Text = "Проверить соединение";
                }
            };

            btnSave.Click += (s, e) =>
            {
                SaveFields();
                bool hasHost = false;
                foreach (var px in _localProxies)
                {
                    if (!string.IsNullOrEmpty(px.host)) { hasHost = true; break; }
                }
                if (!hasHost)
                {
                    lblNote.Text = "Укажите адрес сервера хотя бы для одного профиля.";
                    lblNote.ForeColor = _p.err;
                    return;
                }

                _settings.proxies = _localProxies;
                _settings.activeProxyIndex = _localActiveIdx;
                _settings.theme = rbDark.Checked ? "dark" : "light";
                _settings.autoCheckUpdates = chkAutoUpdate.Checked;
                _settings.authBrowserProxy = chkAuthBrowserProxy.Checked;
                AppCore.SaveSettings(_settings);

                SettingsChanged = true;
                DialogResult = DialogResult.OK;
                Close();
            };

            btnCancel.Click += (s, e) =>
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };
        }

        private void SaveFields()
        {
            if (_currentIdx >= 0 && _currentIdx < _localProxies.Count)
            {
                var cur = _localProxies[_currentIdx];
                cur.name = tbName.Text.Trim();
                cur.protocol = (cbProto.SelectedIndex == 1) ? "socks" : "http";
                cur.host = tbH.Text.Trim();
                cur.port = tbPt.Text.Trim();
                cur.user = tbU.Text.Trim();
                cur.pass = tbPw.Text;
            }
        }

        private void LoadFields(int idx)
        {
            if (idx >= 0 && idx < _localProxies.Count)
            {
                var cur = _localProxies[idx];
                tbName.Text = cur.name ?? "";
                cbProto.SelectedIndex = (cur.NormalizedProtocol() == "socks") ? 1 : 0;
                tbH.Text = cur.host ?? "";
                tbPt.Text = cur.port ?? "";
                tbU.Text = cur.user ?? "";
                tbPw.Text = cur.pass ?? "";
                UpdateActiveButton(idx);
            }
        }

        private void UpdateActiveButton(int idx)
        {
            if (idx == _localActiveIdx)
            {
                btnActive.Text = "Текущий активный";
                btnActive.Fill = _p.accent;
                btnActive.Hover = _p.accentHover;
                btnActive.Pressed = _p.accentPressed;
                btnActive.BorderWidth = 0;
                btnActive.ForeColor = Color.White;
                btnActive.DotColor = Color.White;
            }
            else
            {
                btnActive.Text = "Сделать активным";
                btnActive.DotColor = Color.Transparent;
                StyleSec(btnActive);
            }
            btnActive.Invalidate();
        }

        private void RefreshList(int selIdx)
        {
            _updatingCb = true;
            try
            {
                cbList.Items.Clear();
                for (int i = 0; i < _localProxies.Count; i++)
                {
                    var item = _localProxies[i];
                    string mark = (i == _localActiveIdx) ? "[Активный] " : "";
                    string n = !string.IsNullOrEmpty(item.name) ? item.name : ("Прокси " + (i + 1));
                    string proto = item.NormalizedProtocol().ToUpperInvariant();
                    string h = !string.IsNullOrEmpty(item.host) ? string.Format("{0}://{1}:{2}", proto, item.host, item.port) : "не задан";
                    cbList.Items.Add(string.Format("{0}{1} — {2}", mark, n, h));
                }
                if (selIdx >= 0 && selIdx < _localProxies.Count)
                    cbList.SelectedIndex = selIdx;
                else if (_localProxies.Count > 0)
                    cbList.SelectedIndex = 0;
            }
            finally
            {
                _updatingCb = false;
            }
        }
    }

    public class ExportSettingsDialog : Form
    {
        public bool EncryptedExport { get; private set; }
        public string ExportPassword { get; private set; }

        private RadioButton rbEncrypted;
        private RadioButton rbStripped;
        private TextBox tbPass1;
        private TextBox tbPass2;
        private Label lblHint;

        public ExportSettingsDialog(Palette p)
        {
            Text = "Экспорт настроек ZeroG";
            ClientSize = new Size(420, 265);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = p.bg;
            ForeColor = p.ink;
            Font = new Font("Segoe UI", 9.5f);

            var lblTitle = new Label
            {
                Text = "Выберите формат экспорта",
                Location = new Point(20, 16),
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 10.5f),
                ForeColor = p.ink
            };
            Controls.Add(lblTitle);

            rbEncrypted = new RadioButton
            {
                Text = "Зашифровать паролем (AES-256 + HMAC, с логинами)",
                Location = new Point(20, 48),
                AutoSize = true,
                Checked = true,
                ForeColor = p.ink
            };
            rbStripped = new RadioButton
            {
                Text = "Без логинов и паролей (безопасный JSON)",
                Location = new Point(20, 74),
                AutoSize = true,
                ForeColor = p.ink
            };
            Controls.Add(rbEncrypted);
            Controls.Add(rbStripped);

            var lblP1 = new Label { Text = "Пароль (мин. 6 символов):", Location = new Point(20, 108), AutoSize = true, ForeColor = p.muted };
            tbPass1 = new TextBox { Location = new Point(20, 128), Size = new Size(380, 26), UseSystemPasswordChar = true, BackColor = p.inputBg, ForeColor = p.ink, BorderStyle = BorderStyle.FixedSingle };
            var lblP2 = new Label { Text = "Повторите пароль:", Location = new Point(20, 160), AutoSize = true, ForeColor = p.muted };
            tbPass2 = new TextBox { Location = new Point(20, 180), Size = new Size(380, 26), UseSystemPasswordChar = true, BackColor = p.inputBg, ForeColor = p.ink, BorderStyle = BorderStyle.FixedSingle };
            Controls.Add(lblP1);
            Controls.Add(tbPass1);
            Controls.Add(lblP2);
            Controls.Add(tbPass2);

            lblHint = new Label { Text = "", Location = new Point(20, 210), Size = new Size(220, 24), ForeColor = p.err };
            Controls.Add(lblHint);

            var btnOk = new Button { Text = "Продолжить", Location = new Point(220, 222), Size = new Size(92, 30), FlatStyle = FlatStyle.Flat, BackColor = p.accent, ForeColor = Color.White };
            var btnCancel = new Button { Text = "Отмена", Location = new Point(318, 222), Size = new Size(82, 30), FlatStyle = FlatStyle.Flat, BackColor = p.card, ForeColor = p.ink };
            Controls.Add(btnOk);
            Controls.Add(btnCancel);

            EventHandler syncMode = (s, e) =>
            {
                bool enc = rbEncrypted.Checked;
                tbPass1.Enabled = enc;
                tbPass2.Enabled = enc;
                lblHint.Text = "";
            };
            rbEncrypted.CheckedChanged += syncMode;
            rbStripped.CheckedChanged += syncMode;

            btnOk.Click += (s, e) =>
            {
                if (rbEncrypted.Checked)
                {
                    if ((tbPass1.Text ?? "").Length < 6)
                    {
                        lblHint.Text = "Пароль короче 6 символов.";
                        return;
                    }
                    if (!string.Equals(tbPass1.Text, tbPass2.Text, StringComparison.Ordinal))
                    {
                        lblHint.Text = "Пароли не совпадают.";
                        return;
                    }
                    EncryptedExport = true;
                    ExportPassword = tbPass1.Text;
                }
                else
                {
                    EncryptedExport = false;
                    ExportPassword = "";
                }
                DialogResult = DialogResult.OK;
                Close();
            };
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            AcceptButton = btnOk;
            CancelButton = btnCancel;
        }
    }

    public class ImportPasswordDialog : Form
    {
        public string Password { get; private set; }
        private TextBox tbPass;

        public ImportPasswordDialog(Palette p)
        {
            Text = "Импорт зашифрованных настроек";
            ClientSize = new Size(380, 145);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = p.bg;
            ForeColor = p.ink;
            Font = new Font("Segoe UI", 9.5f);

            var lbl = new Label { Text = "Файл зашифрован. Введите пароль экспорта:", Location = new Point(20, 18), AutoSize = true, ForeColor = p.ink };
            tbPass = new TextBox { Location = new Point(20, 44), Size = new Size(340, 26), UseSystemPasswordChar = true, BackColor = p.inputBg, ForeColor = p.ink, BorderStyle = BorderStyle.FixedSingle };
            var btnOk = new Button { Text = "Расшифровать", Location = new Point(170, 92), Size = new Size(106, 30), FlatStyle = FlatStyle.Flat, BackColor = p.accent, ForeColor = Color.White };
            var btnCancel = new Button { Text = "Отмена", Location = new Point(282, 92), Size = new Size(78, 30), FlatStyle = FlatStyle.Flat, BackColor = p.card, ForeColor = p.ink };
            Controls.Add(lbl);
            Controls.Add(tbPass);
            Controls.Add(btnOk);
            Controls.Add(btnCancel);

            btnOk.Click += (s, e) =>
            {
                Password = tbPass.Text ?? "";
                DialogResult = DialogResult.OK;
                Close();
            };
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            AcceptButton = btnOk;
            CancelButton = btnCancel;
        }
    }

}
