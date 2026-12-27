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
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AntigravityProxyApp
{
    public class ProxyItem
    {
        public string name { get; set; }
        public string protocol { get; set; }
        public string host { get; set; }
        public string port { get; set; }
        public string user { get; set; }
        public string pass { get; set; }

        public ProxyItem()
        {
            name = "Прокси";
            protocol = "http";
            host = "";
            port = "8000";
            user = "";
            pass = "";
        }

        public string NormalizedProtocol()
        {
            if (string.IsNullOrEmpty(protocol)) return "http";
            string p = protocol.Trim().ToLowerInvariant();
            return (p == "socks" || p == "socks5") ? "socks" : "http";
        }

        public ProxyItem Clone()
        {
            return new ProxyItem
            {
                name = this.name,
                protocol = this.NormalizedProtocol(),
                host = this.host,
                port = this.port,
                user = this.user,
                pass = this.pass
            };
        }
    }

    public class CustomAppItem
    {
        public string name { get; set; }
        public string path { get; set; }
        public string args { get; set; }
        public bool chromiumFlag { get; set; }

        public CustomAppItem()
        {
            name = "";
            path = "";
            args = "";
            chromiumFlag = false;
        }
    }

    public class HomeButtonItem
    {
        public string id { get; set; }
        public string label { get; set; }
        public bool visible { get; set; }
        public bool primary { get; set; }
        public string customPath { get; set; }
        public string customArgs { get; set; }
        public bool chromiumFlag { get; set; }

        public HomeButtonItem()
        {
            id = "";
            label = "";
            visible = true;
            primary = false;
            customPath = "";
            customArgs = "";
            chromiumFlag = false;
        }

        public bool IsCustom()
        {
            return !string.IsNullOrEmpty(id) && id.StartsWith("custom:");
        }

        public HomeButtonItem Clone()
        {
            return new HomeButtonItem
            {
                id = this.id,
                label = this.label,
                visible = this.visible,
                primary = this.primary,
                customPath = this.customPath,
                customArgs = this.customArgs,
                chromiumFlag = this.chromiumFlag
            };
        }
    }

    public class KillSwitchSettings
    {
        public bool enabled { get; set; }
        public string mode { get; set; } // "apps", "system_tun", "system_always"
        public bool allowLan { get; set; }
        public bool strictKeepOnExit { get; set; }
        public bool autoFailover { get; set; }
        public int checkIntervalSec { get; set; }
        public bool protectBuiltInApps { get; set; }
        public bool protectSavedApps { get; set; }
        public List<string> extraApps { get; set; }

        public KillSwitchSettings()
        {
            enabled = false;
            mode = "apps";
            allowLan = true;
            strictKeepOnExit = false;
            autoFailover = true;
            checkIntervalSec = 10;
            protectBuiltInApps = true;
            protectSavedApps = false;
            extraApps = new List<string>();
        }

        public string NormalizedMode()
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            if (m == "system_tun" || m == "system_always" || m == "apps") return m;
            return "apps";
        }

        public KillSwitchSettings Clone()
        {
            return new KillSwitchSettings
            {
                enabled = this.enabled,
                mode = this.NormalizedMode(),
                allowLan = this.allowLan,
                strictKeepOnExit = this.strictKeepOnExit,
                autoFailover = this.autoFailover,
                checkIntervalSec = this.checkIntervalSec < 5 ? 5 : (this.checkIntervalSec > 60 ? 60 : this.checkIntervalSec),
                protectBuiltInApps = this.protectBuiltInApps,
                protectSavedApps = this.protectSavedApps,
                extraApps = this.extraApps != null ? new List<string>(this.extraApps) : new List<string>()
            };
        }
    }

    public enum KillSwitchState
    {
        Disabled = 0,
        Standby = 1,
        Armed = 2,
        Failover = 3,
        Locked = 4
    }

    public class KillSwitchSnapshot
    {
        public KillSwitchState State { get; set; }
        public int ActiveRulesCount { get; set; }
        public int ProtectedAppsCount { get; set; }
        public bool HasLingeringLock { get; set; }
        public bool RequiresAdmin { get; set; }
        public string Mode { get; set; }
        public string LastError { get; set; }
    }

    public class KillSwitchStateFile
    {
        public bool baselineValid { get; set; }
        public bool systemPolicyModified { get; set; }
        public bool firewallEnabledModified { get; set; }
        public int origOutDomain { get; set; }
        public int origOutPrivate { get; set; }
        public int origOutPublic { get; set; }
        public bool origEnabledDomain { get; set; }
        public bool origEnabledPrivate { get; set; }
        public bool origEnabledPublic { get; set; }
        public List<string> cachedProxyIps { get; set; }
        public string lastMode { get; set; }

        public KillSwitchStateFile()
        {
            baselineValid = false;
            systemPolicyModified = false;
            firewallEnabledModified = false;
            origOutDomain = 1;
            origOutPrivate = 1;
            origOutPublic = 1;
            origEnabledDomain = true;
            origEnabledPrivate = true;
            origEnabledPublic = true;
            cachedProxyIps = new List<string>();
            lastMode = "apps";
        }
    }

    public class AppSettings
    {
        public string theme { get; set; }
        public int activeProxyIndex { get; set; }
        public List<ProxyItem> proxies { get; set; }
        public List<CustomAppItem> customApps { get; set; }
        public List<HomeButtonItem> homeButtons { get; set; }
        public bool? showPatchCard { get; set; }
        public bool? autoCheckUpdates { get; set; }
        public bool? authBrowserProxy { get; set; }
        public bool? proxyEnabled { get; set; }
        public KillSwitchSettings killSwitch { get; set; }

        public AppSettings()
        {
            theme = "dark";
            activeProxyIndex = 0;
            proxies = new List<ProxyItem>();
            customApps = new List<CustomAppItem>();
            homeButtons = new List<HomeButtonItem>();
            showPatchCard = true;
            autoCheckUpdates = true;
            authBrowserProxy = true;
            proxyEnabled = true;
            killSwitch = new KillSwitchSettings();
        }
    }

    public static class UiFonts
    {
        public static readonly Font Regular8 = new Font("Segoe UI", 8f);
        public static readonly Font Regular825 = new Font("Segoe UI", 8.25f);
        public static readonly Font Regular85 = new Font("Segoe UI", 8.5f);
        public static readonly Font Regular9 = new Font("Segoe UI", 9f);
        public static readonly Font Semibold9 = new Font("Segoe UI Semibold", 9f);
        public static readonly Font Semibold925 = new Font("Segoe UI Semibold", 9.25f);
        public static readonly Font Semibold95 = new Font("Segoe UI Semibold", 9.5f);
        public static readonly Font Semibold975 = new Font("Segoe UI Semibold", 9.75f);
        public static readonly Font Semibold10 = new Font("Segoe UI Semibold", 10f);
        public static readonly Font Semibold105 = new Font("Segoe UI Semibold", 10.5f);
        public static readonly Font Semibold125 = new Font("Segoe UI Semibold", 12.5f);
        public static readonly Font Mono8 = new Font("Consolas", 8f);
        public static readonly Font Mono825 = new Font("Consolas", 8.25f);
        public static readonly Font Mono85 = new Font("Consolas", 8.5f);
        public static readonly Font Mono875 = new Font("Consolas", 8.75f);
        public static readonly Font Mono95 = new Font("Consolas", 9.5f);
    }

    public class Palette
    {
        public Color bg, rail, card, elevated, ink, muted, border;
        public Color accent, accentHover, accentPressed;
        public Color tunActive, tunHover, tunPressed;
        public Color ok, warn, err;
        public Color secondaryFill, secondaryHover, secondaryPressed, secondaryBorder, secondaryHoverBorder, secondaryText;
        public Color inputBg, disabledFill, disabledText;

        public static Palette Get(string theme)
        {
            if (theme == "dark")
            {
                // Precision Rail (Dark)
                return new Palette
                {
                    bg = Color.FromArgb(11, 15, 23),              // #0B0F17
                    rail = Color.FromArgb(15, 20, 31),            // #0F141F
                    card = Color.FromArgb(20, 27, 41),            // #141B29
                    elevated = Color.FromArgb(27, 36, 54),        // #1B2436
                    ink = Color.FromArgb(241, 245, 249),          // #F1F5F9
                    muted = Color.FromArgb(148, 163, 184),        // #94A3B8
                    border = Color.FromArgb(35, 46, 68),          // #232E44
                    accent = Color.FromArgb(20, 184, 166),        // #14B8A6
                    accentHover = Color.FromArgb(45, 212, 191),   // #2DD4BF
                    accentPressed = Color.FromArgb(13, 148, 136), // #0D9488
                    tunActive = Color.FromArgb(99, 102, 241),     // #6366F1
                    tunHover = Color.FromArgb(129, 140, 248),     // #818CF8
                    tunPressed = Color.FromArgb(79, 70, 229),     // #4F46E5
                    ok = Color.FromArgb(34, 197, 94),             // #22C55E
                    warn = Color.FromArgb(245, 158, 11),          // #F59E0B
                    err = Color.FromArgb(239, 68, 68),            // #EF4444
                    secondaryFill = Color.FromArgb(27, 36, 54),   // #1B2436
                    secondaryHover = Color.FromArgb(35, 46, 68),  // #232E44
                    secondaryPressed = Color.FromArgb(20, 27, 41),// #141B29
                    secondaryBorder = Color.FromArgb(43, 56, 82),
                    secondaryHoverBorder = Color.FromArgb(71, 85, 105),
                    secondaryText = Color.FromArgb(226, 232, 240),
                    inputBg = Color.FromArgb(15, 20, 31),         // #0F141F
                    disabledFill = Color.FromArgb(20, 27, 41),
                    disabledText = Color.FromArgb(100, 116, 139)
                };
            }
            // Precision Rail (Light)
            return new Palette
            {
                bg = Color.FromArgb(244, 246, 250),               // #F4F6FA
                rail = Color.FromArgb(236, 239, 245),             // #ECEFF5
                card = Color.White,                               // #FFFFFF
                elevated = Color.FromArgb(240, 243, 248),         // #F0F3F8
                ink = Color.FromArgb(15, 23, 42),                 // #0F172A
                muted = Color.FromArgb(71, 85, 105),              // #475569
                border = Color.FromArgb(220, 226, 236),           // #DCE2EC
                accent = Color.FromArgb(13, 148, 136),            // #0D9488
                accentHover = Color.FromArgb(15, 118, 110),       // #0F766E
                accentPressed = Color.FromArgb(17, 94, 89),       // #115E59
                tunActive = Color.FromArgb(79, 70, 229),          // #4F46E5
                tunHover = Color.FromArgb(99, 102, 241),          // #6366F1
                tunPressed = Color.FromArgb(67, 56, 202),         // #4338CA
                ok = Color.FromArgb(22, 163, 74),                 // #16A34A
                warn = Color.FromArgb(217, 119, 6),               // #D97706
                err = Color.FromArgb(220, 38, 38),                // #DC2626
                secondaryFill = Color.FromArgb(248, 250, 252),
                secondaryHover = Color.FromArgb(236, 239, 245),
                secondaryPressed = Color.FromArgb(226, 232, 240),
                secondaryBorder = Color.FromArgb(203, 213, 225),
                secondaryHoverBorder = Color.FromArgb(148, 163, 184),
                secondaryText = Color.FromArgb(30, 41, 59),
                inputBg = Color.White,
                disabledFill = Color.FromArgb(241, 245, 249),
                disabledText = Color.FromArgb(148, 163, 184)
            };
        }
    }

    public enum UiIconKind
    {
        None,
        Refresh,
        Bolt,
        Gear,
        Sun,
        Moon,
        Sliders,
        Shield,
        ArrowUp,
        ArrowLeft
    }

    public enum TrayStatus
    {
        Unknown,
        Ok,
        Warn,
        Err,
        Disabled
    }

    public static class UiDraw
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;
        private const int DWMWA_BORDER_COLOR = 34;
        private const int DWMWA_CAPTION_COLOR = 35;
        private const int DWMWA_TEXT_COLOR = 36;

        private static int ToColorRef(Color c)
        {
            return (c.B << 16) | (c.G << 8) | c.R;
        }

        public static void ApplyWindowTheme(Form form, Palette p, bool isDark)
        {
            if (form == null || !form.IsHandleCreated) return;
            try
            {
                int dark = isDark ? 1 : 0;
                if (DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref dark, sizeof(int));
                }
                int captionColor = ToColorRef(p.bg);
                int textColor = ToColorRef(p.muted);
                int borderColor = ToColorRef(p.border);
                int cornerPref = DWMWCP_ROUND;
                DwmSetWindowAttribute(form.Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));
                DwmSetWindowAttribute(form.Handle, DWMWA_CAPTION_COLOR, ref captionColor, sizeof(int));
                DwmSetWindowAttribute(form.Handle, DWMWA_TEXT_COLOR, ref textColor, sizeof(int));
                DwmSetWindowAttribute(form.Handle, DWMWA_BORDER_COLOR, ref borderColor, sizeof(int));
            }
            catch { }
        }

        public static GraphicsPath RoundRectF(RectangleF rect, float r)
        {
            var path = new GraphicsPath();
            if (r <= 0.5f)
            {
                path.AddRectangle(rect);
                return path;
            }
            float d = Math.Min(r * 2f, Math.Min(rect.Width, rect.Height));
            if (d <= 0.5f)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static GraphicsPath RoundRect(Rectangle rect, int r)
        {
            return RoundRectF(new RectangleF(rect.X, rect.Y, rect.Width, rect.Height), r);
        }

        public static void DrawIcon(Graphics g, UiIconKind kind, RectangleF r, Color color)
        {
            if (kind == UiIconKind.None) return;
            using (var pen = new Pen(color, 1.45f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var brush = new SolidBrush(color))
            {
                float cx = r.X + r.Width / 2f;
                float cy = r.Y + r.Height / 2f;
                switch (kind)
                {
                    case UiIconKind.Refresh:
                        g.DrawArc(pen, r.X + 1.5f, r.Y + 1.5f, r.Width - 3f, r.Height - 3f, 35, 275);
                        g.DrawLines(pen, new[] {
                            new PointF(r.Right - 4.5f, r.Y + 2.2f),
                            new PointF(r.Right - 1.5f, r.Y + 4.5f),
                            new PointF(r.Right - 4.8f, r.Y + 5.8f)
                        });
                        break;
                    case UiIconKind.Bolt:
                        g.DrawLines(pen, new[] {
                            new PointF(cx + 1f, r.Y + 1f),
                            new PointF(cx - 3.2f, cy + 0.5f),
                            new PointF(cx + 0.5f, cy + 0.5f),
                            new PointF(cx - 1f, r.Bottom - 1f)
                        });
                        break;
                    case UiIconKind.Gear:
                        // Чёткая 8-зубцовая шестерёнка с центральным кольцом
                        var gearPts = new PointF[16];
                        float rOut = r.Width * 0.44f;
                        float rIn = r.Width * 0.30f;
                        for (int idx = 0; idx < 16; idx++)
                        {
                            double ang = (idx * 22.5 - 90.0) * Math.PI / 180.0;
                            float rad = (idx % 2 == 0) ? rOut : rIn;
                            gearPts[idx] = new PointF(cx + (float)(Math.Cos(ang) * rad), cy + (float)(Math.Sin(ang) * rad));
                        }
                        using (var gp = new GraphicsPath())
                        {
                            gp.AddClosedCurve(gearPts, 0.32f);
                            g.DrawPath(pen, gp);
                        }
                        float hole = r.Width * 0.16f;
                        g.DrawEllipse(pen, cx - hole, cy - hole, hole * 2f, hole * 2f);
                        break;
                    case UiIconKind.Sun:
                        float sunR = r.Width * 0.21f;
                        g.DrawEllipse(pen, cx - sunR, cy - sunR, sunR * 2f, sunR * 2f);
                        float ray1 = r.Width * 0.33f;
                        float ray2 = r.Width * 0.45f;
                        for (int a = 0; a < 360; a += 45)
                        {
                            double rad = a * Math.PI / 180.0;
                            float x1 = cx + (float)(Math.Cos(rad) * ray1);
                            float y1 = cy + (float)(Math.Sin(rad) * ray1);
                            float x2 = cx + (float)(Math.Cos(rad) * ray2);
                            float y2 = cy + (float)(Math.Sin(rad) * ray2);
                            g.DrawLine(pen, x1, y1, x2, y2);
                        }
                        break;
                    case UiIconKind.Moon:
                        // Чистый полумесяц через регион (разность двух окружностей)
                        float mR = r.Width * 0.40f;
                        using (var outer = new GraphicsPath())
                        using (var inner = new GraphicsPath())
                        {
                            outer.AddEllipse(cx - mR, cy - mR, mR * 2f, mR * 2f);
                            inner.AddEllipse(cx - mR * 0.35f, cy - mR * 1.25f, mR * 1.7f, mR * 1.7f);
                            using (var reg = new Region(outer))
                            {
                                reg.Exclude(inner);
                                g.FillRegion(brush, reg);
                            }
                        }
                        break;
                    case UiIconKind.Sliders:
                        g.DrawLine(pen, r.X + 1.5f, r.Y + 3.5f, r.Right - 1.5f, r.Y + 3.5f);
                        g.DrawLine(pen, r.X + 1.5f, cy, r.Right - 1.5f, cy);
                        g.DrawLine(pen, r.X + 1.5f, r.Bottom - 3.5f, r.Right - 1.5f, r.Bottom - 3.5f);
                        g.FillEllipse(brush, r.X + 3f, r.Y + 2f, 3f, 3f);
                        g.FillEllipse(brush, r.Right - 6f, cy - 1.5f, 3f, 3f);
                        g.FillEllipse(brush, cx - 1.5f, r.Bottom - 5f, 3f, 3f);
                        break;
                    case UiIconKind.Shield:
                        g.DrawPolygon(pen, new[] {
                            new PointF(cx, r.Y + 1.2f),
                            new PointF(r.Right - 2f, r.Y + 3.2f),
                            new PointF(r.Right - 2.6f, cy + 2.2f),
                            new PointF(cx, r.Bottom - 1.2f),
                            new PointF(r.X + 2.6f, cy + 2.2f),
                            new PointF(r.X + 2f, r.Y + 3.2f)
                        });
                        break;
                    case UiIconKind.ArrowUp:
                        g.DrawLine(pen, cx, r.Bottom - 2f, cx, r.Y + 2f);
                        g.DrawLines(pen, new[] {
                            new PointF(cx - 3.2f, r.Y + 5.2f),
                            new PointF(cx, r.Y + 2f),
                            new PointF(cx + 3.2f, r.Y + 5.2f)
                        });
                        break;
                    case UiIconKind.ArrowLeft:
                        g.DrawLine(pen, r.Right - 2f, cy, r.X + 2f, cy);
                        g.DrawLines(pen, new[] {
                            new PointF(r.X + 5.2f, cy - 3.2f),
                            new PointF(r.X + 2f, cy),
                            new PointF(r.X + 5.2f, cy + 3.2f)
                        });
                        break;
                }
            }
        }
    }

    public class UiCard : Panel
    {
        public int Radius { get; set; }
        public Color FillColor { get; set; }
        public Color BorderColor { get; set; }
        public int[] DividersY { get; set; }

        public UiCard()
        {
            Radius = 10;
            FillColor = Color.FromArgb(23, 26, 33);
            BorderColor = Color.FromArgb(38, 44, 56);
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color parentBg = (Parent is UiCard) ? ((UiCard)Parent).FillColor : ((Parent != null) ? Parent.BackColor : BackColor);
            g.Clear(parentBg);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Default;

            var rect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
            using (var path = UiDraw.RoundRectF(rect, Radius))
            {
                using (var fb = new SolidBrush(FillColor))
                {
                    g.FillPath(fb, path);
                }
                if (BorderColor.A > 0)
                {
                    using (var pen = new Pen(BorderColor, 1f))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }

            if (DividersY != null && DividersY.Length > 0 && BorderColor.A > 0)
            {
                using (var dpen = new Pen(Color.FromArgb(145, BorderColor), 1f))
                {
                    foreach (int y in DividersY)
                    {
                        g.DrawLine(dpen, 16, y, Width - 16, y);
                    }
                }
            }
        }
    }

    public class UiStatusDot : Control
    {
        private Color _dotColor = Color.Gray;
        public Color DotColor
        {
            get { return _dotColor; }
            set { _dotColor = value; Invalidate(); }
        }

        public UiStatusDot()
        {
            Size = new Size(14, 14);
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color bg = (Parent is UiCard) ? ((UiCard)Parent).FillColor : ((Parent != null) ? Parent.BackColor : Color.Transparent);
            g.Clear(bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int cx = Width / 2;
            int cy = Height / 2;
            using (var halo = new SolidBrush(Color.FromArgb(48, _dotColor)))
            {
                g.FillEllipse(halo, cx - 6, cy - 6, 12, 12);
            }
            using (var core = new SolidBrush(_dotColor))
            {
                g.FillEllipse(core, cx - 3.5f, cy - 3.5f, 7f, 7f);
            }
        }
    }

    public class UiButton : Button
    {
        public int Radius { get; set; }
        private Color _fill = Color.FromArgb(13, 148, 136);
        public Color Fill { get { return _fill; } set { _fill = value; Invalidate(); } }
        private Color _hover = Color.FromArgb(20, 184, 166);
        public Color Hover { get { return _hover; } set { _hover = value; Invalidate(); } }
        private Color _pressed = Color.FromArgb(15, 118, 110);
        public Color Pressed { get { return _pressed; } set { _pressed = value; Invalidate(); } }
        private Color _border = Color.FromArgb(50, 58, 74);
        public Color BorderColor { get { return _border; } set { _border = value; Invalidate(); } }
        private Color _hoverBorder = Color.FromArgb(88, 102, 126);
        public Color HoverBorderColor { get { return _hoverBorder; } set { _hoverBorder = value; Invalidate(); } }
        public Color DisabledFill { get; set; }
        public Color DisabledText { get; set; }
        public Color DotColor { get; set; }
        public Color LeftBarColor { get; set; }
        public bool LeftAlignText { get; set; }
        public Color FocusRingColor { get; set; }
        public UiIconKind IconKind { get; set; }
        public int BorderWidth { get; set; }

        private bool _isHover, _isDown;

        public UiButton()
        {
            Radius = 7;
            BorderWidth = 1;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            ForeColor = Color.White;
            DisabledFill = Color.FromArgb(27, 31, 39);
            DisabledText = Color.FromArgb(95, 104, 120);
            DotColor = Color.Transparent;
            FocusRingColor = Color.FromArgb(20, 184, 166);
            IconKind = UiIconKind.None;
            Cursor = Cursors.Hand;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnMouseEnter(EventArgs e) { _isHover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _isHover = false; _isDown = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _isDown = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _isDown = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color parentBg = (Parent is UiCard) ? ((UiCard)Parent).FillColor : ((Parent != null) ? Parent.BackColor : BackColor);
            g.Clear(parentBg);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Default;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color bg = !Enabled ? DisabledFill : (_isDown ? _pressed : (_isHover ? _hover : _fill));
            Color bc = !Enabled ? _border : (Focused && ShowFocusCues ? FocusRingColor : (_isHover ? _hoverBorder : _border));
            Color fg = !Enabled ? DisabledText : ForeColor;

            var rect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
            using (var path = UiDraw.RoundRectF(rect, Radius))
            {
                if (bg != parentBg)
                {
                    using (var brush = new SolidBrush(bg))
                    {
                        g.FillPath(brush, path);
                    }
                }
                int bw = (Focused && ShowFocusCues) ? Math.Max(1, BorderWidth) : BorderWidth;
                if (bw > 0 && bc.A > 0)
                {
                    using (var pen = new Pen(bc, bw))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }

            if (LeftBarColor.A > 0)
            {
                using (var bb = new SolidBrush(LeftBarColor))
                using (var bp = UiDraw.RoundRect(new Rectangle(0, 7, 3, Math.Max(4, Height - 14)), 2))
                {
                    g.FillPath(bb, bp);
                }
            }

            if (DotColor.A > 0)
            {
                int dotX = 12;
                int dotY = (Height - 8) / 2;
                using (var db = new SolidBrush(DotColor))
                {
                    g.FillEllipse(db, dotX, dotY, 8, 8);
                }
                var textRect = new Rectangle(24, 0, Width - 30, Height);
                TextRenderer.DrawText(g, Text, Font, textRect, fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.WordEllipsis);
            }
            else if (IconKind != UiIconKind.None)
            {
                if (string.IsNullOrEmpty(Text))
                {
                    int iconSize = 16;
                    float ix = (Width - iconSize) / 2f;
                    float iy = (Height - iconSize) / 2f;
                    UiDraw.DrawIcon(g, IconKind, new RectangleF(ix, iy, iconSize, iconSize), fg);
                }
                else
                {
                    Size textSz = TextRenderer.MeasureText(g, Text, Font, new Size(Width, Height), TextFormatFlags.SingleLine);
                    int iconSize = 13;
                    int gap = 5;
                    int totalW = iconSize + gap + textSz.Width;
                    int startX = Math.Max(8, (Width - totalW) / 2);
                    int iconY = (Height - iconSize) / 2;
                    UiDraw.DrawIcon(g, IconKind, new RectangleF(startX, iconY, iconSize, iconSize), fg);
                    var textRect = new Rectangle(startX + iconSize + gap - 2, 0, Math.Max(0, Width - (startX + iconSize + gap) - 4), Height);
                    TextRenderer.DrawText(g, Text, Font, textRect, fg,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.WordEllipsis);
                }
            }
            else
            {
                TextRenderer.DrawText(g, Text, Font, ClientRectangle, fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.WordEllipsis);
            }
        }
    }

    public class UiComboBox : ComboBox
    {
        public Color ItemBackColor { get; set; }
        public Color ItemForeColor { get; set; }
        public Color SelectedItemBackColor { get; set; }
        public Color SelectedItemForeColor { get; set; }
        public Color BorderColor { get; set; }

        public int Radius { get; set; }

        public UiComboBox()
        {
            Radius = 6;
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            ItemHeight = 22;
            ItemBackColor = Color.FromArgb(31, 36, 46);
            ItemForeColor = Color.FromArgb(243, 244, 246);
            SelectedItemBackColor = Color.FromArgb(13, 148, 136);
            SelectedItemForeColor = Color.White;
            BorderColor = Color.FromArgb(50, 58, 74);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x000F) // WM_PAINT
            {
                using (var g = Graphics.FromHwnd(Handle))
                {
                    g.SmoothingMode = SmoothingMode.None;
                    g.PixelOffsetMode = PixelOffsetMode.Default;

                    Color parentBg = (Parent != null) ? Parent.BackColor : ItemBackColor;
                    if (Parent is UiCard) parentBg = ((UiCard)Parent).FillColor;

                    // Перекрываем системную светлую рамку и кнопку стрелки со всех сторон
                    int btnW = SystemInformation.VerticalScrollBarWidth + 4;
                    using (var fill = new SolidBrush(ItemBackColor))
                    {
                        g.FillRectangle(fill, Width - btnW, 0, btnW, Height);
                        g.FillRectangle(fill, 0, 0, Width, 3);
                        g.FillRectangle(fill, 0, Height - 3, Width, 3);
                        g.FillRectangle(fill, 0, 0, 4, Height);
                    }

                    // Аккуратный векторный шеврон вниз
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    float cx = Width - btnW / 2f;
                    float cy = Height / 2f;
                    using (var pen = new Pen(ItemForeColor, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        g.DrawLines(pen, new[] {
                            new PointF(cx - 4f, cy - 1.5f),
                            new PointF(cx, cy + 2.5f),
                            new PointF(cx + 4f, cy - 1.5f)
                        });
                    }

                    var rect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
                    using (var path = UiDraw.RoundRectF(rect, Radius))
                    {
                        // Закрашиваем внешние уголки цветом фона родителя
                        g.SmoothingMode = SmoothingMode.None;
                        var prevClip = g.Clip;
                        using (var clipReg = new Region(new Rectangle(0, 0, Width, Height)))
                        {
                            clipReg.Exclude(path);
                            using (var pb = new SolidBrush(parentBg))
                            {
                                g.FillRegion(pb, clipReg);
                            }
                        }
                        g.Clip = prevClip;

                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        using (var bpen = new Pen(Focused ? SelectedItemBackColor : BorderColor, 1f))
                        {
                            g.DrawPath(bpen, path);
                        }
                    }
                }
            }
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;

            bool isSelected = (e.State & DrawItemState.Selected) != 0;
            Color bg = isSelected ? SelectedItemBackColor : ItemBackColor;
            Color fg = isSelected ? SelectedItemForeColor : ItemForeColor;

            using (var b = new SolidBrush(bg))
            {
                e.Graphics.FillRectangle(b, e.Bounds);
            }

            string text = Items[e.Index] != null ? Items[e.Index].ToString() : "";
            var rect = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 10), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, text, Font, rect, fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    public class UiInput : UiCard
    {
        public TextBox Inner { get; private set; }
        public Color NormalBorderColor { get; set; }
        public Color FocusBorderColor { get; set; }

        public UiInput()
        {
            Radius = 7;
            NormalBorderColor = Color.FromArgb(50, 58, 74);
            FocusBorderColor = Color.FromArgb(13, 148, 136);
            BorderColor = NormalBorderColor;
            FillColor = Color.FromArgb(19, 22, 29);

            Inner = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = FillColor,
                ForeColor = Color.FromArgb(243, 244, 246),
                Location = new Point(9, 6),
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top
            };
            Controls.Add(Inner);

            Inner.GotFocus += (s, e) => { BorderColor = FocusBorderColor; Invalidate(); };
            Inner.LostFocus += (s, e) => { BorderColor = NormalBorderColor; Invalidate(); };
            Click += (s, e) => Inner.Focus();
            Resize += (s, e) => LayoutInner();
        }

        private void LayoutInner()
        {
            int y = Math.Max(3, (Height - Inner.PreferredHeight) / 2);
            Inner.Location = new Point(9, y);
            Inner.Width = Math.Max(20, Width - 18);
        }

        public void ApplyPalette(Palette p)
        {
            FillColor = p.inputBg;
            BackColor = p.inputBg;
            NormalBorderColor = p.secondaryBorder;
            FocusBorderColor = p.accent;
            BorderColor = Inner.Focused ? FocusBorderColor : NormalBorderColor;
            Inner.BackColor = p.inputBg;
            Inner.ForeColor = p.ink;
            Invalidate();
        }
    }

    public class HoverWheelMessageFilter : IMessageFilter
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT pt);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x020A) return false;
            var pos = Cursor.Position;
            POINT pt;
            pt.X = pos.X;
            pt.Y = pos.Y;
            IntPtr h = WindowFromPoint(pt);
            if (h == IntPtr.Zero || h == m.HWnd) return false;

            Control c = Control.FromHandle(h);
            while (c != null && !(c is UiListBox) && !(c is TextBox) && !(c is ListBox) && !(c is ScrollableControl))
            {
                c = c.Parent;
            }
            if (c != null && c.Visible && c.IsHandleCreated)
            {
                SendMessage(c.Handle, m.Msg, m.WParam, m.LParam);
                return true;
            }
            return false;
        }
    }

    public class UiListBox : ListBox
    {
        [DllImport("user32.dll")]
        private static extern bool ShowScrollBar(IntPtr hWnd, int wBar, bool bShow);
        private const int SB_BOTH = 3;

        public Color ItemBackColor { get; set; }
        public Color ItemForeColor { get; set; }
        public Color SelectedItemBackColor { get; set; }
        public Color SelectedItemForeColor { get; set; }
        public Color SubTextColor { get; set; }

        public UiListBox()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            BorderStyle = BorderStyle.None;
            ItemHeight = 40;
            ItemBackColor = Color.FromArgb(23, 26, 33);
            ItemForeColor = Color.FromArgb(243, 244, 246);
            SelectedItemBackColor = Color.FromArgb(30, 48, 52);
            SelectedItemForeColor = Color.White;
            SubTextColor = Color.FromArgb(139, 149, 165);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x020A) // WM_MOUSEWHEEL: manual smooth scroll even with native scrollbar hidden
            {
                long wp = m.WParam.ToInt64();
                int delta = (short)((wp >> 16) & 0xFFFF);
                int step = (delta > 0) ? -2 : 2;
                int visible = Math.Max(1, ClientSize.Height / Math.Max(1, ItemHeight));
                int maxTop = Math.Max(0, Items.Count - visible);
                int nextTop = Math.Max(0, Math.Min(maxTop, TopIndex + step));
                if (nextTop != TopIndex)
                {
                    TopIndex = nextTop;
                    Invalidate();
                }
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == 0x0083) // WM_NCCALCSIZE: hide native white scrollbar
            {
                ShowScrollBar(Handle, SB_BOTH, false);
            }
            base.WndProc(ref m);
            if (m.Msg == 0x000F || m.Msg == 0x0005 || m.Msg == 0x0115 || m.Msg == 0x0114)
            {
                ShowScrollBar(Handle, SB_BOTH, false);
            }
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;

            bool isSelected = (e.State & DrawItemState.Selected) != 0;
            Color bg = isSelected ? SelectedItemBackColor : ItemBackColor;
            Color fg = isSelected ? SelectedItemForeColor : ItemForeColor;
            Color subFg = isSelected ? Color.FromArgb(210, 235, 232) : SubTextColor;

            using (var b = new SolidBrush(bg))
            {
                e.Graphics.FillRectangle(b, e.Bounds);
            }

            string raw = Items[e.Index] != null ? Items[e.Index].ToString() : "";
            string[] parts = raw.Split(new[] { '\n' }, 2);
            string title = parts[0];
            string sub = parts.Length > 1 ? parts[1] : "";

            int textLeft = e.Bounds.X + 10;
            int checkKind = 0; // 0=none, 1=checked([+]), 2=unchecked([ ]), 3=auto([А])
            if (title.StartsWith("[+] ")) { checkKind = 1; title = title.Substring(4); }
            else if (title.StartsWith("[ ] ")) { checkKind = 2; title = title.Substring(4); }
            else if (title.StartsWith("[А] ")) { checkKind = 3; title = title.Substring(4); }

            if (checkKind > 0)
            {
                var prevSmooth = e.Graphics.SmoothingMode;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                int boxSize = 14;
                int bx = e.Bounds.X + 10;
                int by = e.Bounds.Y + (e.Bounds.Height - boxSize) / 2;
                var boxRect = new RectangleF(bx, by, boxSize, boxSize);
                using (var path = UiDraw.RoundRectF(boxRect, 3.5f))
                {
                    if (checkKind == 1)
                    {
                        Color fill = isSelected ? Color.White : SelectedItemBackColor;
                        Color mark = isSelected ? SelectedItemBackColor : Color.White;
                        using (var fb = new SolidBrush(fill)) e.Graphics.FillPath(fb, path);
                        using (var cp = new Pen(mark, 1.8f))
                        {
                            cp.StartCap = LineCap.Round;
                            cp.EndCap = LineCap.Round;
                            cp.LineJoin = LineJoin.Round;
                            e.Graphics.DrawLines(cp, new PointF[] {
                                new PointF(bx + 3.2f, by + 7.2f),
                                new PointF(bx + 6.0f, by + 10.2f),
                                new PointF(bx + 10.8f, by + 4.2f)
                            });
                        }
                    }
                    else if (checkKind == 3)
                    {
                        Color fill = Color.FromArgb(isSelected ? 180 : 120, SubTextColor);
                        using (var fb = new SolidBrush(fill)) e.Graphics.FillPath(fb, path);
                        using (var cp = new Pen(Color.White, 1.6f))
                        {
                            cp.StartCap = LineCap.Round;
                            cp.EndCap = LineCap.Round;
                            e.Graphics.DrawLines(cp, new PointF[] {
                                new PointF(bx + 3.5f, by + 7.2f),
                                new PointF(bx + 6.0f, by + 9.8f),
                                new PointF(bx + 10.5f, by + 4.5f)
                            });
                        }
                    }
                    else
                    {
                        using (var bp = new Pen(isSelected ? Color.White : SubTextColor, 1.3f))
                            e.Graphics.DrawPath(bp, path);
                    }
                }
                e.Graphics.SmoothingMode = prevSmooth;
                textLeft += 22;
            }

            int visibleCount = Math.Max(1, ClientSize.Height / Math.Max(1, ItemHeight));
            int rightReserve = (Items.Count > visibleCount) ? 10 : 6;
            int textWidth = Math.Max(0, e.Bounds.Right - textLeft - rightReserve);

            var rTitle = new Rectangle(textLeft, e.Bounds.Y + 3, textWidth, 17);
            var rSub = new Rectangle(textLeft, e.Bounds.Y + 19, textWidth, 15);

            TextRenderer.DrawText(e.Graphics, title, UiFonts.Semibold9, rTitle, fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            if (!string.IsNullOrEmpty(sub))
            {
                TextRenderer.DrawText(e.Graphics, sub, UiFonts.Regular8, rSub, subFg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }

            // Draw subtle minimal scroll indicator strip on right edge when scrollable
            if (Items.Count > visibleCount)
            {
                int trackTop = 2;
                int trackH = Math.Max(10, ClientSize.Height - 4);
                int thumbH = Math.Max(16, (trackH * visibleCount) / Items.Count);
                int maxTop = Math.Max(1, Items.Count - visibleCount);
                int thumbY = trackTop + ((trackH - thumbH) * Math.Min(TopIndex, maxTop)) / maxTop;
                int interTop = Math.Max(e.Bounds.Top, thumbY);
                int interBot = Math.Min(e.Bounds.Bottom, thumbY + thumbH);
                if (interBot > interTop)
                {
                    using (var sb = new SolidBrush(Color.FromArgb(140, SubTextColor)))
                    {
                        e.Graphics.FillRectangle(sb, e.Bounds.Right - 4, interTop, 3, interBot - interTop);
                    }
                }
            }
        }
    }

    public class SpeedResult
    {
        public bool Ok { get; set; }
        public double Mbps { get; set; }
        public int PingMs { get; set; }
        public string Error { get; set; }
    }

    public class DirectInfoResult
    {
        public bool Ok { get; set; }
        public string Ip { get; set; }
        public string Country { get; set; }
        public string City { get; set; }
        public int PingMs { get; set; }
        public string Note { get; set; }
        public string Error { get; set; }
    }

    public class ServiceSnapshot
    {
        public bool XrayInstalled { get; set; }
        public bool XrayHttpUp { get; set; }
        public bool XraySocksUp { get; set; }
        public int XrayPid { get; set; }
        public bool SysProxyOn { get; set; }
        public string SysProxyServer { get; set; }
        public bool? PatchApplied { get; set; }
        public string AntigravityPath { get; set; }
        public bool AntigravityRunning { get; set; }
        public bool LanguageServerRunning { get; set; }
        public bool TelegramRunning { get; set; }
        public bool OpenCodeRunning { get; set; }
        public bool CodexRunning { get; set; }
        public bool SkydiveRunning { get; set; }
        public bool AgUnlockerConflict { get; set; }
        public bool PacRunning { get; set; }
        public int PacPort { get; set; }
        public string AutoConfigUrl { get; set; }
        public bool TunActive { get; set; }
        public List<string> GlobalProxyEnvVars { get; set; }
    }

    public static class PacServer
    {
        private static readonly object _lock = new object();
        private static TcpListener _listener;
        private static volatile bool _running = false;
        public static int Port { get; private set; }
        public static bool IsRunning { get { return _running; } }

        private const string PacMarker = "/agproxy.pac";

        public static string BuildPacScript()
        {
            if (!AppCore.TestPort(10809, 150))
            {
                return "function FindProxyForURL(url, host) { return \"DIRECT\"; }\n";
            }
            return
                "function FindProxyForURL(url, host) {\n" +
                "  if (isPlainHostName(host) || host == \"localhost\" || shExpMatch(host, \"127.*\") || shExpMatch(host, \"192.168.*\") || shExpMatch(host, \"10.*\")) {\n" +
                "    return \"DIRECT\";\n" +
                "  }\n" +
                "  var h = host.toLowerCase();\n" +
                "  if (h == \"accounts.google.com\" || h == \"accounts.youtube.com\" || h == \"myaccount.google.com\" ||\n" +
                "      h == \"oauth2.googleapis.com\" || h == \"apis.google.com\" || h == \"people.googleapis.com\" || h == \"www.googleapis.com\" ||\n" +
                "      h == \"ssl.gstatic.com\" || h == \"www.gstatic.com\" || h == \"fonts.gstatic.com\" || h == \"lh3.googleusercontent.com\" ||\n" +
                "      h == \"antigravity.google\" || dnsDomainIs(h, \".antigravity.google\") ||\n" +
                "      h == \"aistudio.google.com\" || h == \"makersuite.google.com\" || h == \"gemini.google.com\" ||\n" +
                "      h == \"cloudcode-pa.googleapis.com\" || h == \"daily-cloudcode-pa.googleapis.com\" || h == \"generativelanguage.googleapis.com\" ||\n" +
                "      h == \"chatgpt.com\" || dnsDomainIs(h, \".chatgpt.com\") ||\n" +
                "      h == \"openai.com\" || dnsDomainIs(h, \".openai.com\") ||\n" +
                "      h == \"oaistatic.com\" || dnsDomainIs(h, \".oaistatic.com\") ||\n" +
                "      h == \"oaiusercontent.com\" || dnsDomainIs(h, \".oaiusercontent.com\") ||\n" +
                "      h == \"sora.com\" || dnsDomainIs(h, \".sora.com\") ||\n" +
                "      h == \"openai.org\" || dnsDomainIs(h, \".openai.org\") ||\n" +
                "      h == \"chatgpt.site\" || dnsDomainIs(h, \".chatgpt.site\") ||\n" +
                "      h == \"chatgpt-team.site\" || dnsDomainIs(h, \".chatgpt-team.site\") ||\n" +
                "      h == \"livekit.cloud\" || dnsDomainIs(h, \".livekit.cloud\") ||\n" +
                "      h == \"cdn.auth0.com\" || h == \"challenges.cloudflare.com\" ||\n" +
                "      h == \"arkoselabs.com\" || dnsDomainIs(h, \".arkoselabs.com\") ||\n" +
                "      h == \"featuregates.org\" || dnsDomainIs(h, \".featuregates.org\") ||\n" +
                "      h == \"statsigapi.net\" || dnsDomainIs(h, \".statsigapi.net\")) {\n" +
                "    return \"PROXY 127.0.0.1:10809; DIRECT\";\n" +
                "  }\n" +
                "  return \"DIRECT\";\n" +
                "}\n";
        }

        public static bool EnsureStarted()
        {
            lock (_lock)
            {
                if (_running && _listener != null) return true;
                for (int p = 10810; p <= 10819; p++)
                {
                    try
                    {
                        var l = new TcpListener(IPAddress.Loopback, p);
                        l.Start();
                        _listener = l;
                        Port = p;
                        _running = true;
                        var th = new System.Threading.Thread(AcceptLoop) { IsBackground = true, Name = "PacServer" };
                        th.Start();
                        AppCore.Log("PacServer started on 127.0.0.1:" + p);
                        return true;
                    }
                    catch { }
                }
                return false;
            }
        }

        private static void AcceptLoop()
        {
            while (_running)
            {
                TcpListener l;
                lock (_lock) { l = _listener; }
                if (l == null) break;
                try
                {
                    var client = l.AcceptTcpClient();
                    System.Threading.ThreadPool.QueueUserWorkItem(_ => HandleClient(client));
                }
                catch
                {
                    if (!_running) break;
                    System.Threading.Thread.Sleep(50);
                }
            }
        }

        private static void HandleClient(TcpClient client)
        {
            try
            {
                using (client)
                {
                    client.ReceiveTimeout = 2000;
                    client.SendTimeout = 2000;
                    using (var ns = client.GetStream())
                    {
                        byte[] buf = new byte[1024];
                        try { ns.Read(buf, 0, buf.Length); } catch { }
                        string body = BuildPacScript();
                        byte[] bodyBytes = Encoding.UTF8.GetBytes(body);
                        string hdr =
                            "HTTP/1.1 200 OK\r\n" +
                            "Content-Type: application/x-ns-proxy-autoconfig; charset=utf-8\r\n" +
                            "Cache-Control: no-cache, no-store, must-revalidate\r\n" +
                            "Connection: close\r\n" +
                            "Content-Length: " + bodyBytes.Length + "\r\n\r\n";
                        byte[] hdrBytes = Encoding.ASCII.GetBytes(hdr);
                        ns.Write(hdrBytes, 0, hdrBytes.Length);
                        ns.Write(bodyBytes, 0, bodyBytes.Length);
                    }
                }
            }
            catch { }
        }

        public static bool IsOurAutoConfig(string url)
        {
            return !string.IsNullOrEmpty(url) && url.Contains(PacMarker);
        }

        public static string GetRegistryAutoConfig()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    if (key == null) return "";
                    return (key.GetValue("AutoConfigURL") as string) ?? "";
                }
            }
            catch { return ""; }
        }

        public static void SyncState(bool enableAuthPac)
        {
            try
            {
                bool fullSysProxy = AppCore.TestSystemProxy();
                if (enableAuthPac && !fullSysProxy)
                {
                    if (!EnsureStarted()) return;
                    string cur = GetRegistryAutoConfig();
                    if (string.IsNullOrEmpty(cur) || IsOurAutoConfig(cur))
                    {
                        string target = string.Format("http://127.0.0.1:{0}{1}?v={2}", Port, PacMarker, DateTime.UtcNow.Ticks % 1000000);
                        using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true))
                        {
                            if (key != null) key.SetValue("AutoConfigURL", target, RegistryValueKind.String);
                        }
                        AppCore.NotifyWinInet();
                    }
                }
                else
                {
                    RemoveOurAutoConfig();
                    if (!enableAuthPac) StopListenerOnly();
                }
            }
            catch (Exception ex) { AppCore.Log("PacServer.SyncState: " + ex.Message); }
        }

        public static void RemoveOurAutoConfig()
        {
            try
            {
                string cur = GetRegistryAutoConfig();
                if (IsOurAutoConfig(cur))
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true))
                    {
                        if (key != null) key.DeleteValue("AutoConfigURL", false);
                    }
                    AppCore.NotifyWinInet();
                }
            }
            catch { }
        }

        private static void StopListenerOnly()
        {
            lock (_lock)
            {
                _running = false;
                try { if (_listener != null) _listener.Stop(); } catch { }
                _listener = null;
                Port = 0;
            }
        }

        public static void StopAndCleanup()
        {
            RemoveOurAutoConfig();
            StopListenerOnly();
        }
    }

    public static class KillSwitchManager
    {
        private const string RulePrefix = "ZeroG_KS_";
        private const string RuleGroup = "ZeroG Kill Switch";
        private const int PROFILE_DOMAIN = 1;
        private const int PROFILE_PRIVATE = 2;
        private const int PROFILE_PUBLIC = 4;
        private const int DIR_OUT = 2;
        private const int ACTION_BLOCK = 0;
        private const int ACTION_ALLOW = 1;
        private const int PROTO_TCP = 6;
        private const int PROTO_UDP = 17;

        private static readonly object _ksLock = new object();
        private static long _ruleGenCounter = 0;
        public static volatile KillSwitchState CurrentState = KillSwitchState.Disabled;
        public static volatile string LastError = "";

        public static string StateFile
        {
            get { return Path.Combine(AppCore.AppRoot, "ks_state.json"); }
        }

        private static object CreateFwPolicy()
        {
            Type t = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
            if (t == null) throw new InvalidOperationException("HNetCfg.FwPolicy2 COM type unavailable");
            return Activator.CreateInstance(t);
        }

        private static object CreateFwRule()
        {
            Type t = Type.GetTypeFromProgID("HNetCfg.FwRule");
            if (t == null) throw new InvalidOperationException("HNetCfg.FwRule COM type unavailable");
            return Activator.CreateInstance(t);
        }

        private static object ComGet(object obj, string prop)
        {
            return obj.GetType().InvokeMember(prop, BindingFlags.GetProperty, null, obj, null);
        }

        private static void ComSet(object obj, string prop, object val)
        {
            obj.GetType().InvokeMember(prop, BindingFlags.SetProperty, null, obj, new object[] { val });
        }

        private static object ComGetIdx(object obj, string prop, int idx)
        {
            return obj.GetType().InvokeMember(prop, BindingFlags.GetProperty, null, obj, new object[] { idx });
        }

        private static void ComSetIdx(object obj, string prop, int idx, object val)
        {
            obj.GetType().InvokeMember(prop, BindingFlags.SetProperty, null, obj, new object[] { idx, val });
        }

        private static object ComCall(object obj, string method, params object[] args)
        {
            return obj.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, obj, args);
        }

        public static KillSwitchStateFile LoadStateFile()
        {
            try
            {
                if (File.Exists(StateFile))
                {
                    string json = File.ReadAllText(StateFile, Encoding.UTF8);
                    var ser = new JavaScriptSerializer();
                    var st = ser.Deserialize<KillSwitchStateFile>(json);
                    if (st != null)
                    {
                        if (st.cachedProxyIps == null) st.cachedProxyIps = new List<string>();
                        return st;
                    }
                }
            }
            catch (Exception ex) { AppCore.Log("KS LoadStateFile: " + ex.Message); }
            return null;
        }

        private static bool SaveStateFile(KillSwitchStateFile st)
        {
            string tmp = StateFile + ".tmp";
            try
            {
                Directory.CreateDirectory(AppCore.AppRoot);
                var ser = new JavaScriptSerializer();
                string json = ser.Serialize(st);
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(StateFile))
                {
                    try
                    {
                        File.Replace(tmp, StateFile, null);
                    }
                    catch
                    {
                        File.Copy(tmp, StateFile, true);
                        try { File.Delete(tmp); } catch { }
                    }
                }
                else
                {
                    File.Move(tmp, StateFile);
                }
                return true;
            }
            catch (Exception ex)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                AppCore.Log("KS SaveStateFile: " + ex.Message);
                return false;
            }
        }

        private static void DeleteStateFile()
        {
            try
            {
                if (File.Exists(StateFile)) File.Delete(StateFile);
            }
            catch { }
        }

        private static string NextGenerationPrefix()
        {
            long g = System.Threading.Interlocked.Increment(ref _ruleGenCounter);
            return RulePrefix + "G" + g + "_" + ((DateTime.UtcNow.Ticks & 0xFFFFF).ToString("X")) + "_";
        }

        private static int CountRulesInternal(object policy)
        {
            return CollectOurRuleNames(policy).Count;
        }

        public static int CountActiveRules()
        {
            try
            {
                object policy = CreateFwPolicy();
                return CountRulesInternal(policy);
            }
            catch { return 0; }
        }

        public static bool HasLingeringLock()
        {
            if (File.Exists(StateFile)) return true;
            return CountActiveRules() > 0;
        }

        private static List<string> CollectOurRuleNames(object policy)
        {
            object rules = ComGet(policy, "Rules");
            var names = new List<string>();
            foreach (object r in (IEnumerable)rules)
            {
                try
                {
                    string name = (ComGet(r, "Name") as string) ?? "";
                    string grp = (ComGet(r, "Grouping") as string) ?? "";
                    if (name.StartsWith(RulePrefix, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(grp, RuleGroup, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrEmpty(name)) names.Add(name);
                    }
                }
                catch { }
            }
            return names;
        }

        private static void RemoveRulesByNames(object policy, IEnumerable<string> names)
        {
            if (names == null) return;
            object rules = ComGet(policy, "Rules");
            foreach (var n in names)
            {
                if (string.IsNullOrEmpty(n)) continue;
                try { ComCall(rules, "Remove", n); } catch { }
            }
        }

        private static void RemoveAllOurRules(object policy)
        {
            RemoveRulesByNames(policy, CollectOurRuleNames(policy));
        }

        private static void AddRuleTracked(object rules, string name, int action, string appPath, string remoteAddrs, int proto, string remotePorts, string interfaceName, List<string> createdNames)
        {
            object[] ifaces = string.IsNullOrEmpty(interfaceName) ? null : new object[] { interfaceName };
            AddRuleIfacesTracked(rules, name, action, appPath, remoteAddrs, proto, remotePorts, ifaces, createdNames);
        }

        private static void AddRuleIfacesTracked(object rules, string name, int action, string appPath, string remoteAddrs, int proto, string remotePorts, object[] interfaceNames, List<string> createdNames)
        {
            object rule = CreateFwRule();
            ComSet(rule, "Name", name);
            ComSet(rule, "Grouping", RuleGroup);
            ComSet(rule, "Description", "ZeroG Fail-Closed Kill Switch rule");
            ComSet(rule, "Direction", DIR_OUT);
            ComSet(rule, "Action", action);
            ComSet(rule, "Profiles", int.MaxValue);
            ComSet(rule, "Enabled", true);
            if (!string.IsNullOrEmpty(appPath)) ComSet(rule, "ApplicationName", appPath);
            if (!string.IsNullOrEmpty(remoteAddrs)) ComSet(rule, "RemoteAddresses", remoteAddrs);
            if (proto > 0) ComSet(rule, "Protocol", proto);
            if (!string.IsNullOrEmpty(remotePorts)) ComSet(rule, "RemotePorts", remotePorts);
            if (interfaceNames != null && interfaceNames.Length > 0)
            {
                ComSet(rule, "Interfaces", interfaceNames);
            }
            ComCall(rules, "Add", rule);
            if (createdNames != null) createdNames.Add(name);
        }

        private struct Ipv4Range
        {
            public ulong Start;
            public ulong End;
            public Ipv4Range(ulong start, ulong end) { Start = start; End = end; }
        }

        private static string FormatIpv4(uint ip)
        {
            return ((ip >> 24) & 0xFF) + "." + ((ip >> 16) & 0xFF) + "." + ((ip >> 8) & 0xFF) + "." + (ip & 0xFF);
        }

        private static string BuildExternalBlockIpv4(bool allowLan, List<string> excludeIps)
        {
            var excl = new List<Ipv4Range>();
            // Always exclude IPv4 loopback
            excl.Add(new Ipv4Range(0x7F000000UL, 0x7FFFFFFFUL));
            if (allowLan)
            {
                excl.Add(new Ipv4Range(0x0A000000UL, 0x0AFFFFFFUL)); // 10.0.0.0/8
                excl.Add(new Ipv4Range(0xA9FE0000UL, 0xA9FEFFFFUL)); // 169.254.0.0/16
                excl.Add(new Ipv4Range(0xAC100000UL, 0xAC1FFFFFUL)); // 172.16.0.0/12
                excl.Add(new Ipv4Range(0xC0A80000UL, 0xC0A8FFFFUL)); // 192.168.0.0/16
                excl.Add(new Ipv4Range(0xE0000000UL, 0xFFFFFFFFUL)); // 224.0.0.0/4 + broadcast
            }
            if (excludeIps != null)
            {
                foreach (var raw in excludeIps)
                {
                    if (string.IsNullOrEmpty(raw)) continue;
                    IPAddress addr;
                    if (IPAddress.TryParse(raw.Trim(), out addr) && addr.AddressFamily == AddressFamily.InterNetwork)
                    {
                        byte[] b = addr.GetAddressBytes();
                        ulong v = ((ulong)b[0] << 24) | ((ulong)b[1] << 16) | ((ulong)b[2] << 8) | (ulong)b[3];
                        excl.Add(new Ipv4Range(v, v));
                    }
                }
            }
            excl.Sort((a, b) =>
            {
                int c = a.Start.CompareTo(b.Start);
                return c != 0 ? c : a.End.CompareTo(b.End);
            });

            var merged = new List<Ipv4Range>();
            foreach (var r in excl)
            {
                if (merged.Count == 0)
                {
                    merged.Add(r);
                }
                else
                {
                    var last = merged[merged.Count - 1];
                    if (r.Start <= last.End + 1UL)
                    {
                        if (r.End > last.End) last.End = r.End;
                        merged[merged.Count - 1] = last;
                    }
                    else
                    {
                        merged.Add(r);
                    }
                }
            }

            var parts = new List<string>();
            ulong cur = 0UL;
            const ulong MAX_V4 = 0xFFFFFFFFUL;
            foreach (var r in merged)
            {
                if (r.Start > cur)
                {
                    ulong end = r.Start - 1UL;
                    parts.Add(cur == end ? FormatIpv4((uint)cur) : FormatIpv4((uint)cur) + "-" + FormatIpv4((uint)end));
                }
                if (r.End >= MAX_V4)
                {
                    cur = MAX_V4 + 1UL;
                    break;
                }
                if (r.End + 1UL > cur) cur = r.End + 1UL;
            }
            if (cur <= MAX_V4)
            {
                parts.Add(cur == MAX_V4 ? FormatIpv4((uint)cur) : FormatIpv4((uint)cur) + "-" + FormatIpv4((uint)MAX_V4));
            }
            return string.Join(",", parts.ToArray());
        }

        private struct UInt128Val : IComparable<UInt128Val>
        {
            public ulong Hi;
            public ulong Lo;

            public UInt128Val(ulong hi, ulong lo) { Hi = hi; Lo = lo; }

            public int CompareTo(UInt128Val other)
            {
                int c = Hi.CompareTo(other.Hi);
                return c != 0 ? c : Lo.CompareTo(other.Lo);
            }

            public UInt128Val AddOne()
            {
                if (Lo == ulong.MaxValue) return new UInt128Val(Hi + 1UL, 0UL);
                return new UInt128Val(Hi, Lo + 1UL);
            }

            public UInt128Val SubOne()
            {
                if (Lo == 0UL) return new UInt128Val(Hi - 1UL, ulong.MaxValue);
                return new UInt128Val(Hi, Lo - 1UL);
            }

            public static UInt128Val FromIpv6Bytes(byte[] b)
            {
                ulong hi = 0UL;
                ulong lo = 0UL;
                for (int i = 0; i < 8; i++) hi = (hi << 8) | b[i];
                for (int i = 8; i < 16; i++) lo = (lo << 8) | b[i];
                return new UInt128Val(hi, lo);
            }

            public string ToIpv6String()
            {
                byte[] b = new byte[16];
                ulong hi = Hi;
                ulong lo = Lo;
                for (int i = 7; i >= 0; i--) { b[i] = (byte)(hi & 0xFF); hi >>= 8; }
                for (int i = 15; i >= 8; i--) { b[i] = (byte)(lo & 0xFF); lo >>= 8; }
                return new IPAddress(b).ToString();
            }
        }

        private struct Ipv6Range
        {
            public UInt128Val Start;
            public UInt128Val End;
            public Ipv6Range(UInt128Val start, UInt128Val end) { Start = start; End = end; }
        }

        private static string BuildExternalBlockIpv6(bool allowLan, List<string> excludeIps)
        {
            var exclV6 = new List<UInt128Val>();
            if (excludeIps != null)
            {
                foreach (var raw in excludeIps)
                {
                    if (string.IsNullOrEmpty(raw)) continue;
                    string s = raw.Trim();
                    int pct = s.IndexOf('%');
                    if (pct > 0) s = s.Substring(0, pct);
                    IPAddress addr;
                    if (IPAddress.TryParse(s, out addr) && addr.AddressFamily == AddressFamily.InterNetworkV6)
                    {
                        exclV6.Add(UInt128Val.FromIpv6Bytes(addr.GetAddressBytes()));
                    }
                }
            }
            if (exclV6.Count == 0)
            {
                return allowLan ? "2000::/3" : "2000::/3,fc00::/7,fe80::/10";
            }

            var ranges = new List<Ipv6Range>();
            ranges.Add(new Ipv6Range(
                new UInt128Val(0x2000000000000000UL, 0x0000000000000000UL),
                new UInt128Val(0x3FFFFFFFFFFFFFFFUL, 0xFFFFFFFFFFFFFFFFUL)));
            if (!allowLan)
            {
                ranges.Add(new Ipv6Range(
                    new UInt128Val(0xFC00000000000000UL, 0x0000000000000000UL),
                    new UInt128Val(0xFDFFFFFFFFFFFFFFUL, 0xFFFFFFFFFFFFFFFFUL)));
                ranges.Add(new Ipv6Range(
                    new UInt128Val(0xFE80000000000000UL, 0x0000000000000000UL),
                    new UInt128Val(0xFEBFFFFFFFFFFFFFUL, 0xFFFFFFFFFFFFFFFFUL)));
            }

            foreach (var ip in exclV6)
            {
                var next = new List<Ipv6Range>();
                foreach (var r in ranges)
                {
                    if (ip.CompareTo(r.Start) < 0 || ip.CompareTo(r.End) > 0)
                    {
                        next.Add(r);
                    }
                    else
                    {
                        if (ip.CompareTo(r.Start) > 0)
                            next.Add(new Ipv6Range(r.Start, ip.SubOne()));
                        if (ip.CompareTo(r.End) < 0)
                            next.Add(new Ipv6Range(ip.AddOne(), r.End));
                    }
                }
                ranges = next;
            }

            var parts = new List<string>();
            foreach (var r in ranges)
            {
                parts.Add(r.Start.CompareTo(r.End) == 0
                    ? r.Start.ToIpv6String()
                    : r.Start.ToIpv6String() + "-" + r.End.ToIpv6String());
            }
            return string.Join(",", parts.ToArray());
        }

        private static object[] GetNonTunInterfaceNames()
        {
            var list = new List<object>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (string.Equals(ni.Name, "AntigravityTUN", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.IsNullOrEmpty(ni.Name) && !list.Contains(ni.Name))
                        list.Add(ni.Name);
                }
            }
            catch { }
            return list.ToArray();
        }

        private static bool EnsureBaselineSaved(object policy, string mode, List<string> cachedIps, bool modifyingOutbound, bool modifyingFirewallEnabled)
        {
            var existing = LoadStateFile();
            if (existing != null && existing.baselineValid)
            {
                existing.systemPolicyModified = existing.systemPolicyModified || modifyingOutbound;
                existing.firewallEnabledModified = existing.firewallEnabledModified || modifyingFirewallEnabled;
                existing.lastMode = mode;
                if (cachedIps != null && cachedIps.Count > 0)
                {
                    if (existing.cachedProxyIps == null) existing.cachedProxyIps = new List<string>();
                    foreach (var cip in cachedIps)
                        if (!string.IsNullOrEmpty(cip) && !existing.cachedProxyIps.Contains(cip))
                            existing.cachedProxyIps.Add(cip);
                }
                if (!SaveStateFile(existing))
                {
                    LastError = "Не удалось обновить резервную копию политик Windows Firewall (ks_state.json)";
                    return false;
                }
                return true;
            }

            int origOutDom;
            int origOutPriv;
            int origOutPub;
            bool origEnDom;
            bool origEnPriv;
            bool origEnPub;
            try
            {
                origOutDom = Convert.ToInt32(ComGetIdx(policy, "DefaultOutboundAction", PROFILE_DOMAIN));
                origOutPriv = Convert.ToInt32(ComGetIdx(policy, "DefaultOutboundAction", PROFILE_PRIVATE));
                origOutPub = Convert.ToInt32(ComGetIdx(policy, "DefaultOutboundAction", PROFILE_PUBLIC));
                origEnDom = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_DOMAIN));
                origEnPriv = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_PRIVATE));
                origEnPub = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_PUBLIC));
                if ((origOutDom != 0 && origOutDom != 1) ||
                    (origOutPriv != 0 && origOutPriv != 1) ||
                    (origOutPub != 0 && origOutPub != 1))
                {
                    LastError = "Не удалось сохранить резервную копию политик Windows Firewall";
                    return false;
                }
            }
            catch (Exception ex)
            {
                AppCore.Log("KS EnsureBaselineSaved read error: " + ex.Message);
                LastError = "Не удалось сохранить резервную копию политик Windows Firewall";
                return false;
            }

            var st = new KillSwitchStateFile();
            st.baselineValid = true;
            st.systemPolicyModified = modifyingOutbound;
            st.firewallEnabledModified = modifyingFirewallEnabled;
            st.lastMode = mode;
            st.origOutDomain = origOutDom;
            st.origOutPrivate = origOutPriv;
            st.origOutPublic = origOutPub;
            st.origEnabledDomain = origEnDom;
            st.origEnabledPrivate = origEnPriv;
            st.origEnabledPublic = origEnPub;
            if (cachedIps != null && cachedIps.Count > 0)
            {
                st.cachedProxyIps = new List<string>(cachedIps);
            }

            if (!SaveStateFile(st))
            {
                LastError = "Не удалось записать резервную копию политик Windows Firewall (ks_state.json)";
                return false;
            }
            return true;
        }

        private static bool EnsureFirewallEnabledAndVerified(object policy, string mode, bool setOutboundBlock, List<string> cachedIps)
        {
            bool enDom;
            bool enPriv;
            bool enPub;
            try
            {
                enDom = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_DOMAIN));
                enPriv = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_PRIVATE));
                enPub = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_PUBLIC));
            }
            catch (Exception ex)
            {
                AppCore.Log("KS EnsureFirewallEnabled read error: " + ex.Message);
                LastError = "Служба Windows Firewall недоступна";
                return false;
            }

            bool anyDisabled = !enDom || !enPriv || !enPub;
            if (setOutboundBlock || anyDisabled)
            {
                if (!EnsureBaselineSaved(policy, mode, cachedIps, setOutboundBlock, anyDisabled || setOutboundBlock))
                    return false;
            }

            try
            {
                if (anyDisabled || setOutboundBlock)
                {
                    ComSetIdx(policy, "FirewallEnabled", PROFILE_DOMAIN, true);
                    ComSetIdx(policy, "FirewallEnabled", PROFILE_PRIVATE, true);
                    ComSetIdx(policy, "FirewallEnabled", PROFILE_PUBLIC, true);
                }
                if (setOutboundBlock)
                {
                    ComSetIdx(policy, "DefaultOutboundAction", PROFILE_DOMAIN, ACTION_BLOCK);
                    ComSetIdx(policy, "DefaultOutboundAction", PROFILE_PRIVATE, ACTION_BLOCK);
                    ComSetIdx(policy, "DefaultOutboundAction", PROFILE_PUBLIC, ACTION_BLOCK);
                }
            }
            catch (Exception ex)
            {
                AppCore.Log("KS EnsureFirewallEnabled write error: " + ex.Message);
                LastError = "Не удалось изменить политики Windows Firewall: " + ex.Message;
                return false;
            }

            try
            {
                bool vDom = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_DOMAIN));
                bool vPriv = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_PRIVATE));
                bool vPub = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_PUBLIC));
                if (!vDom || !vPriv || !vPub)
                {
                    LastError = "Windows Firewall отключён (возможно, групповой политикой или антивирусом) — Kill Switch не может блокировать трафик";
                    return false;
                }
                if (setOutboundBlock)
                {
                    int oDom = Convert.ToInt32(ComGetIdx(policy, "DefaultOutboundAction", PROFILE_DOMAIN));
                    int oPriv = Convert.ToInt32(ComGetIdx(policy, "DefaultOutboundAction", PROFILE_PRIVATE));
                    int oPub = Convert.ToInt32(ComGetIdx(policy, "DefaultOutboundAction", PROFILE_PUBLIC));
                    if (oDom != ACTION_BLOCK || oPriv != ACTION_BLOCK || oPub != ACTION_BLOCK)
                    {
                        LastError = "Не удалось применить политику исходящего трафика Block в Windows Firewall";
                        return false;
                    }
                }
            }
            catch (Exception ex)
            {
                AppCore.Log("KS EnsureFirewallEnabled verify error: " + ex.Message);
                LastError = "Не удалось проверить состояние Windows Firewall после применения";
                return false;
            }
            return true;
        }

        private static bool RestoreSystemOutboundIfNeeded(object policy, bool restoreFirewallEnabled)
        {
            var st = LoadStateFile();
            if (st == null || !st.baselineValid)
            {
                AppCore.Log("KS Restore: нет достоверной резервной копии (ks_state.json) — политики Windows Firewall оставлены без изменений");
                return false;
            }

            bool wasPolicyMod = st.systemPolicyModified;
            bool changed = false;
            if (wasPolicyMod)
            {
                if (st.origOutDomain == 0 || st.origOutDomain == 1)
                    try { ComSetIdx(policy, "DefaultOutboundAction", PROFILE_DOMAIN, st.origOutDomain); } catch { }
                if (st.origOutPrivate == 0 || st.origOutPrivate == 1)
                    try { ComSetIdx(policy, "DefaultOutboundAction", PROFILE_PRIVATE, st.origOutPrivate); } catch { }
                if (st.origOutPublic == 0 || st.origOutPublic == 1)
                    try { ComSetIdx(policy, "DefaultOutboundAction", PROFILE_PUBLIC, st.origOutPublic); } catch { }
                st.systemPolicyModified = false;
                changed = true;
            }

            if (restoreFirewallEnabled && (st.firewallEnabledModified || wasPolicyMod))
            {
                try { ComSetIdx(policy, "FirewallEnabled", PROFILE_DOMAIN, st.origEnabledDomain); } catch { }
                try { ComSetIdx(policy, "FirewallEnabled", PROFILE_PRIVATE, st.origEnabledPrivate); } catch { }
                try { ComSetIdx(policy, "FirewallEnabled", PROFILE_PUBLIC, st.origEnabledPublic); } catch { }
                st.firewallEnabledModified = false;
                changed = true;
            }

            if (changed) SaveStateFile(st);
            return true;
        }

        private static List<string> ResolveHostIps(string host)
        {
            var ips = new List<string>();
            if (string.IsNullOrEmpty(host)) return ips;
            string h = host.Trim();
            IPAddress parsed;
            if (IPAddress.TryParse(h, out parsed))
            {
                ips.Add(parsed.ToString());
                return ips;
            }
            try
            {
                foreach (var a in Dns.GetHostAddresses(h))
                {
                    if (a.AddressFamily == AddressFamily.InterNetwork || a.AddressFamily == AddressFamily.InterNetworkV6)
                    {
                        string s = a.ToString();
                        int pct = s.IndexOf('%');
                        if (pct > 0) s = s.Substring(0, pct);
                        if (!ips.Contains(s)) ips.Add(s);
                    }
                }
            }
            catch { }
            return ips;
        }

        public static List<string> ResolveProtectedApps(AppSettings s)
        {
            var list = new List<string>();
            var ks = (s != null && s.killSwitch != null) ? s.killSwitch : new KillSwitchSettings();
            string selfExe = "";
            string xrayExe = "";
            try { selfExe = Path.GetFullPath(Application.ExecutablePath); } catch { }
            try { string xr = AppCore.FindXrayExe(); if (!string.IsNullOrEmpty(xr)) xrayExe = Path.GetFullPath(xr); } catch { }

            Action<string> addExe = p =>
            {
                if (string.IsNullOrEmpty(p)) return;
                try
                {
                    string full = Path.GetFullPath(p.Trim().Trim('"'));
                    if (!full.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return;
                    if (!File.Exists(full)) return;
                    if (!string.IsNullOrEmpty(selfExe) && string.Equals(full, selfExe, StringComparison.OrdinalIgnoreCase)) return;
                    if (!string.IsNullOrEmpty(xrayExe) && string.Equals(full, xrayExe, StringComparison.OrdinalIgnoreCase)) return;
                    foreach (var ex in list)
                        if (string.Equals(ex, full, StringComparison.OrdinalIgnoreCase)) return;
                    list.Add(full);
                }
                catch { }
            };

            if (ks.protectBuiltInApps)
            {
                try
                {
                    foreach (var ag in AppCore.FindAllAntigravityApps())
                    {
                        addExe(ag);
                        foreach (var ls in AppCore.FindLanguageServers(ag)) addExe(ls);
                    }
                }
                catch { }
                try { foreach (var cx in AppCore.FindAllCodexAndSkydiveExes()) addExe(cx); } catch { }
                try { addExe(AppCore.FindOpenCodeGui()); } catch { }
                try { addExe(AppCore.FindOpenCodeCli()); } catch { }
            }

            if (ks.extraApps != null)
            {
                foreach (var ep in ks.extraApps) addExe(ep);
            }

            return list;
        }

        public static KillSwitchSnapshot GetSnapshot(AppSettings settings)
        {
            var ks = (settings != null && settings.killSwitch != null) ? settings.killSwitch : new KillSwitchSettings();
            int rules = CountActiveRules();
            int apps = ResolveProtectedApps(settings).Count;
            bool lingering = !ks.enabled && (File.Exists(StateFile) || rules > 0);
            return new KillSwitchSnapshot
            {
                State = CurrentState,
                ActiveRulesCount = rules,
                ProtectedAppsCount = apps,
                HasLingeringLock = lingering,
                RequiresAdmin = !AppCore.IsRunAsAdmin(),
                Mode = ks.NormalizedMode(),
                LastError = LastError
            };
        }

        public static void KillXrayProcesses()
        {
            try
            {
                foreach (var p in Process.GetProcessesByName("xray"))
                {
                    try
                    {
                        if (!p.HasExited)
                        {
                            p.Kill();
                            p.WaitForExit(1500);
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        public static bool Apply(AppSettings settings, ProxyItem activeProxy, bool tunActive, bool lockedDown)
        {
            return Apply(settings, activeProxy, tunActive, lockedDown, true);
        }

        public static bool Apply(AppSettings settings, ProxyItem activeProxy, bool tunActive, bool lockedDown, bool allowRecoveryProbes)
        {
            lock (_ksLock)
            {
                return ApplyInternal(settings, activeProxy, tunActive, lockedDown, allowRecoveryProbes);
            }
        }

        private static bool ApplyInternal(AppSettings settings, ProxyItem activeProxy, bool tunActive, bool lockedDown, bool allowRecoveryProbes)
        {
            LastError = "";
            var ks = (settings != null && settings.killSwitch != null) ? settings.killSwitch : new KillSwitchSettings();
            string mode = ks.NormalizedMode();

            if (!ks.enabled)
            {
                return DisarmInternal();
            }

            if (mode == "system_tun" && !tunActive && !lockedDown)
            {
                if (!AppCore.IsRunAsAdmin())
                {
                    CurrentState = KillSwitchState.Standby;
                    return true;
                }
                DisarmInternal();
                CurrentState = KillSwitchState.Standby;
                return true;
            }

            if (!AppCore.IsRunAsAdmin())
            {
                LastError = "Требуются права администратора";
                return false;
            }

            try
            {
                object policy = CreateFwPolicy();
                object rules = ComGet(policy, "Rules");
                string genPrefix = NextGenerationPrefix();
                var createdNames = new List<string>();

                if (mode == "apps")
                {
                    var apps = ResolveProtectedApps(settings);
                    if (apps.Count == 0)
                    {
                        LastError = "Выберите хотя бы одно приложение для защиты";
                        return false;
                    }

                    // 1. Check and enable Windows Firewall across all profiles FIRST (saving baseline if any profile was off)
                    if (!EnsureFirewallEnabledAndVerified(policy, mode, false, null))
                    {
                        return false;
                    }

                    // 2. Snapshot old rules so they stay active during rule creation (zero leak window)
                    var oldRuleNames = CollectOurRuleNames(policy);

                    string remoteBlock = ks.allowLan
                        ? "0.0.0.0-9.255.255.255,11.0.0.0-126.255.255.255,128.0.0.0-169.253.255.255,169.255.0.0-172.15.255.255,172.32.0.0-192.167.255.255,192.169.0.0-223.255.255.255,2000::/3"
                        : "0.0.0.0-126.255.255.255,128.0.0.0-255.255.255.255,2000::/3,fc00::/7,fe80::/10";

                    object[] blockIfaces = null;
                    if (tunActive && !lockedDown && AppCore.TestTunActive())
                    {
                        var nonTun = GetNonTunInterfaceNames();
                        if (nonTun.Length > 0) blockIfaces = nonTun;
                    }

                    // 3. Add ALL new generation Block rules BEFORE removing any old rule
                    try
                    {
                        for (int i = 0; i < apps.Count; i++)
                        {
                            AddRuleIfacesTracked(rules, genPrefix + "Block_App_" + i, ACTION_BLOCK, apps[i], remoteBlock, 256, null, blockIfaces, createdNames);
                        }
                    }
                    catch
                    {
                        RemoveRulesByNames(policy, createdNames);
                        throw;
                    }

                    // 4. Only after all new rules succeeded: kill xray if locked, restore system outbound if switching from system mode, remove old rules
                    if (lockedDown) KillXrayProcesses();
                    RestoreSystemOutboundIfNeeded(policy, false);
                    RemoveRulesByNames(policy, oldRuleNames);

                    var st = LoadStateFile() ?? new KillSwitchStateFile();
                    st.lastMode = mode;
                    SaveStateFile(st);

                    CurrentState = lockedDown ? KillSwitchState.Locked : KillSwitchState.Armed;
                    AppCore.Log(string.Format("KS Apply(apps): {0} rule(s), lockedDown={1}, gen={2}", apps.Count, lockedDown, genPrefix));
                    return true;
                }

                // System-wide mode ("system_always" or "system_tun")
                var prevState = LoadStateFile();
                var allProxyIps = new List<string>();
                var activeIps = new List<string>();
                if (activeProxy != null && !string.IsNullOrEmpty(activeProxy.host))
                {
                    activeIps = ResolveHostIps(activeProxy.host);
                    foreach (var ip in activeIps)
                        if (!allProxyIps.Contains(ip)) allProxyIps.Add(ip);
                }
                if (ks.autoFailover && settings != null && settings.proxies != null)
                {
                    foreach (var px in settings.proxies)
                    {
                        if (px != null && !string.IsNullOrEmpty(px.host))
                        {
                            foreach (var ip in ResolveHostIps(px.host))
                                if (!allProxyIps.Contains(ip)) allProxyIps.Add(ip);
                        }
                    }
                }
                if (prevState != null && prevState.cachedProxyIps != null)
                {
                    foreach (var cip in prevState.cachedProxyIps)
                        if (!string.IsNullOrEmpty(cip) && !allProxyIps.Contains(cip)) allProxyIps.Add(cip);
                }

                if (!lockedDown && activeIps.Count == 0)
                {
                    LastError = "Не удалось определить IP активного прокси-сервера";
                    return false;
                }

                // 1. Save verified baseline BEFORE modifying any firewall policy
                if (!EnsureBaselineSaved(policy, mode, allProxyIps, true, true))
                {
                    return false;
                }

                // 2. Snapshot old rules so existing protection stays active until new generation is ready
                var oldSysRuleNames = CollectOurRuleNames(policy);

                var excludeIps = new List<string>();
                if (!lockedDown || allowRecoveryProbes)
                {
                    excludeIps.AddRange(allProxyIps);
                }

                bool useTunScope = !lockedDown && tunActive && AppCore.TestTunActive();
                object[] sysBlockIfaces = null;
                if (useTunScope)
                {
                    var nonTun = GetNonTunInterfaceNames();
                    if (nonTun.Length > 0) sysBlockIfaces = nonTun;
                }

                try
                {
                    // Always allow local IPv4 loopback so 127.0.0.1:10808/10809 & UI probes work
                    // (Do NOT include ::1 — HNetCfg.FwRule throws E_INVALIDARG on ",::1"; IPv6 loopback is implicitly permitted)
                    AddRuleTracked(rules, genPrefix + "Allow_Loopback", ACTION_ALLOW, null, "127.0.0.0/8", 256, null, null, createdNames);

                    if (ks.allowLan)
                    {
                        AddRuleTracked(rules, genPrefix + "Allow_LAN", ACTION_ALLOW, null,
                            "10.0.0.0/8,172.16.0.0/12,192.168.0.0/16,169.254.0.0/16,224.0.0.0/4,255.255.255.255,fe80::/10,fc00::/7",
                            256, null, null, createdNames);
                        AddRuleTracked(rules, genPrefix + "Allow_DHCP", ACTION_ALLOW, null, null, PROTO_UDP, "67-68", null, createdNames);
                    }

                    if ((!lockedDown || allowRecoveryProbes) && allProxyIps.Count > 0)
                    {
                        string selfExe = Path.GetFullPath(Application.ExecutablePath);
                        AddRuleTracked(rules, genPrefix + "Allow_Self_Probes", ACTION_ALLOW, selfExe,
                            string.Join(",", allProxyIps.ToArray()), PROTO_TCP, null, null, createdNames);
                    }

                    if (!lockedDown)
                    {
                        string xrayExe = AppCore.FindXrayExe();
                        if (!string.IsNullOrEmpty(xrayExe) && File.Exists(xrayExe) && activeIps.Count > 0)
                        {
                            string xrFull = Path.GetFullPath(xrayExe);
                            string activePort = (activeProxy != null && !string.IsNullOrEmpty(activeProxy.port)) ? activeProxy.port.Trim() : null;
                            string ipList = string.Join(",", activeIps.ToArray());
                            AddRuleTracked(rules, genPrefix + "Allow_Xray_Proxy_TCP", ACTION_ALLOW, xrFull, ipList, PROTO_TCP, activePort, null, createdNames);
                            if (activeProxy != null && activeProxy.NormalizedProtocol() == "socks")
                            {
                                AddRuleTracked(rules, genPrefix + "Allow_Xray_Proxy_UDP", ACTION_ALLOW, xrFull, ipList, PROTO_UDP, activePort, null, createdNames);
                            }
                        }

                        if (useTunScope)
                        {
                            try
                            {
                                AddRuleTracked(rules, genPrefix + "Allow_TUN", ACTION_ALLOW, null, null, 256, null, "AntigravityTUN", createdNames);
                            }
                            catch (Exception tunEx)
                            {
                                AppCore.Log("KS Allow_TUN skipped: " + tunEx.Message);
                            }
                        }
                    }

                    // Explicit outbound BLOCK rules override third-party Windows Firewall Allow rules!
                    string blockV4 = BuildExternalBlockIpv4(ks.allowLan, excludeIps);
                    if (!string.IsNullOrEmpty(blockV4))
                    {
                        AddRuleIfacesTracked(rules, genPrefix + "Block_External_V4", ACTION_BLOCK, null, blockV4, 256, null, sysBlockIfaces, createdNames);
                    }
                    string blockV6 = BuildExternalBlockIpv6(ks.allowLan, excludeIps);
                    if (!string.IsNullOrEmpty(blockV6))
                    {
                        AddRuleIfacesTracked(rules, genPrefix + "Block_External_V6", ACTION_BLOCK, null, blockV6, 256, null, sysBlockIfaces, createdNames);
                    }

                    // Flip system outbound policy to BLOCK + FirewallEnabled=true across all 3 profiles and verify via read-back
                    if (!EnsureFirewallEnabledAndVerified(policy, mode, true, allProxyIps))
                    {
                        RemoveRulesByNames(policy, createdNames);
                        return false;
                    }
                }
                catch
                {
                    RemoveRulesByNames(policy, createdNames);
                    throw;
                }

                // 3. Only after new rules + verified Block policy are active: remove old generation rules
                RemoveRulesByNames(policy, oldSysRuleNames);
                if (lockedDown) KillXrayProcesses();

                CurrentState = lockedDown ? KillSwitchState.Locked : KillSwitchState.Armed;
                AppCore.Log(string.Format("KS Apply({0}): armed, lockedDown={1}, allowProbes={2}, proxyIps={3}, gen={4}",
                    mode, lockedDown, allowRecoveryProbes, activeIps.Count, genPrefix));
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                AppCore.Log("KS Apply error: " + ex.ToString());
                return false;
            }
        }

        public static bool EnterStrictExitLock(AppSettings settings, bool wasTunActive)
        {
            lock (_ksLock)
            {
                if (!AppCore.IsRunAsAdmin()) return false;
                try
                {
                    var ks = (settings != null && settings.killSwitch != null) ? settings.killSwitch : new KillSwitchSettings();
                    string mode = ks.NormalizedMode();
                    if (mode == "system_tun" && !wasTunActive)
                    {
                        return DisarmInternal();
                    }

                    bool ok = ApplyInternal(settings, null, false, true, false);
                    if (!ok) KillXrayProcesses();
                    AppCore.Log("KS EnterStrictExitLock(" + mode + "): ok=" + ok);
                    return ok;
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    AppCore.Log("KS EnterStrictExitLock error: " + ex.Message);
                    return false;
                }
            }
        }

        public static bool Disarm()
        {
            lock (_ksLock)
            {
                return DisarmInternal();
            }
        }

        private static bool DisarmInternal()
        {
            LastError = "";
            if (!AppCore.IsRunAsAdmin())
            {
                if (HasLingeringLock())
                {
                    LastError = "Требуются права администратора для снятия блокировки";
                    return false;
                }
                CurrentState = KillSwitchState.Disabled;
                return true;
            }
            try
            {
                object policy = CreateFwPolicy();
                RestoreSystemOutboundIfNeeded(policy, true);
                RemoveAllOurRules(policy);
                DeleteStateFile();
                CurrentState = KillSwitchState.Disabled;
                AppCore.Log("KS Disarm: rules removed and baseline restored (if valid)");
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                AppCore.Log("KS Disarm error: " + ex.Message);
                return false;
            }
        }
    }

    public class UpdateInfo
    {
        public bool Available { get; set; }
        public string CurrentVersion { get; set; }
        public string LatestVersion { get; set; }
        public string DownloadUrl { get; set; }
        public string Notes { get; set; }
        public string Error { get; set; }
    }

    public class AppCore
    {
        public const string AppVersion = "2.4.1";
        private const string RepoOwner = "dz633187-star";
        private const string RepoName = "ZeroG";

        [DllImport("wininet.dll", SetLastError = true)]
        private static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);

        private const int INTERNET_OPTION_SETTINGS_CHANGED = 39;
        private const int INTERNET_OPTION_REFRESH = 37;

        public static string AppRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AntigravityProxy");
        public static string XrayDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XrayNL");
        public static string XrayCfg = Path.Combine(XrayDir, "config.json");
        public static string XrayExe = Path.Combine(XrayDir, "xray.exe");
        public static string SettingsFile = Path.Combine(AppRoot, "settings.json");
        public static string BrowserProfile = Path.Combine(AppRoot, "BrowserProfile");
        public static string LogFile = Path.Combine(Path.GetTempPath(), "antigravity-proxy.log");
        public static string LastXrayError = "";
        public static volatile bool TunEnabled = false;

        public static bool IsRunAsAdmin()
        {
            try
            {
                using (var id = WindowsIdentity.GetCurrent())
                {
                    var principal = new WindowsPrincipal(id);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }

        private const string AutostartRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AutostartValueName = "AntigravityProxy";

        public static bool GetAutostartEnabled()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(AutostartRegKey))
                {
                    return k != null && !string.IsNullOrEmpty(k.GetValue(AutostartValueName) as string);
                }
            }
            catch { return false; }
        }

        public static void SetAutostartEnabled(bool enable)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(AutostartRegKey, true))
                {
                    if (k == null) return;
                    if (enable)
                    {
                        string exe = Application.ExecutablePath;
                        k.SetValue(AutostartValueName, "\"" + exe + "\" --minimized", RegistryValueKind.String);
                    }
                    else
                    {
                        k.DeleteValue(AutostartValueName, false);
                    }
                }
            }
            catch (Exception ex) { Log("SetAutostartEnabled: " + ex.Message); }
        }

        public static int CountProxyConnections()
        {
            try
            {
                int count = 0;
                var conns = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections();
                foreach (var c in conns)
                {
                    if (c.State == TcpState.Established &&
                        (c.RemoteEndPoint.Port == 10809 || c.RemoteEndPoint.Port == 10808) &&
                        IPAddress.IsLoopback(c.RemoteEndPoint.Address))
                    {
                        count++;
                    }
                }
                return count;
            }
            catch { return 0; }
        }

        public static bool TestTunActive()
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus == OperationalStatus.Up &&
                        string.Equals(ni.Name, "AntigravityTUN", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static void StopProxyServices()
        {
            try
            {
                TunEnabled = false;
                // 1. Останавливаем PAC-сервер и убираем AutoConfigURL из реестра
                PacServer.StopAndCleanup();

                // 2. Выключаем наш системный прокси (если он указывает на 127.0.0.1:10809)
                if (TestSystemProxy())
                {
                    SetSystemProxy(false, false);
                }

                // 3. Очищаем глобальные переменные окружения прокси и ~/.codex/.env
                ClearGlobalProxyEnvVars(true);
                ClearCodexProxyEnv();

                // 4. Завершаем все процессы xray (это также снимает AntigravityTUN и маршруты)
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    var xrays = Process.GetProcessesByName("xray");
                    if (xrays.Length == 0) break;
                    foreach (var p in xrays)
                    {
                        try
                        {
                            if (!p.HasExited)
                            {
                                p.Kill();
                                p.WaitForExit(1500);
                            }
                        }
                        catch { }
                    }
                    if (attempt == 0 && Process.GetProcessesByName("xray").Length > 0)
                        System.Threading.Thread.Sleep(250);
                }

                Log("StopProxyServices: stopped xray, PAC, sysproxy, env, codex .env");
            }
            catch (Exception ex)
            {
                Log("StopProxyServices: " + ex.Message);
            }
        }

        private static volatile bool _shutdownDone = false;

        public static void ShutdownAll()
        {
            ShutdownAll(false);
        }

        public static void ShutdownAll(bool keepStrictKillSwitch)
        {
            if (_shutdownDone) return;
            _shutdownDone = true;
            try
            {
                bool wasTunActive = TunEnabled || TestTunActive();
                StopProxyServices();

                // 5. Kill Switch: в строгом режиме оставляем блокировку, иначе чисто снимаем
                var s = LoadSettings();
                if (keepStrictKillSwitch && s != null && s.killSwitch != null && s.killSwitch.enabled && s.killSwitch.strictKeepOnExit)
                {
                    KillSwitchManager.EnterStrictExitLock(s, wasTunActive);
                }
                else
                {
                    if (AppCore.IsRunAsAdmin()) KillSwitchManager.Disarm();
                }

                Log("ShutdownAll: cleanup complete (keepStrictKs=" + keepStrictKillSwitch + ")");
            }
            catch (Exception ex)
            {
                Log("ShutdownAll: " + ex.Message);
            }
        }

        public static void DisableTunOnExit(ProxyItem activeProxy)
        {
            ShutdownAll();
        }

        public static string FindXrayExe()
        {
            string[] candidates = {
                XrayExe,
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "xray.exe"),
                Path.Combine(AppRoot, "xray.exe")
            };
            foreach (var c in candidates)
            {
                if (!string.IsNullOrEmpty(c) && File.Exists(c)) return c;
            }
            try
            {
                string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach (var dir in pathEnv.Split(';'))
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    string p = Path.Combine(dir.Trim(), "xray.exe");
                    if (File.Exists(p)) return p;
                }
            }
            catch { }
            return "";
        }

        public static bool DownloadXray(ProxyItem fallbackProxy, Action<string> onProgress)
        {
            const string url = "https://github.com/XTLS/Xray-core/releases/latest/download/Xray-windows-64.zip";
            string zipPath = Path.Combine(Path.GetTempPath(), "xray-windows-64-" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                if (!Directory.Exists(XrayDir)) Directory.CreateDirectory(XrayDir);
                if (onProgress != null) onProgress("Скачиваю Xray-core с GitHub…");

                bool downloaded = false;
                string lastErr = "";

                // 1. Попытка напрямую
                try
                {
                    DownloadFile(url, zipPath, null);
                    downloaded = true;
                }
                catch (Exception ex1)
                {
                    lastErr = ex1.Message;
                    Log("DownloadXray direct failed: " + ex1.Message);
                }

                // 2. Попытка через настроенный HTTP-прокси, если GitHub недоступен напрямую
                if (!downloaded && fallbackProxy != null && !string.IsNullOrEmpty(fallbackProxy.host) && fallbackProxy.NormalizedProtocol() == "http")
                {
                    try
                    {
                        if (onProgress != null) onProgress("Прямая загрузка не удалась, пробую через прокси…");
                        int pt = 8000;
                        int.TryParse(fallbackProxy.port, out pt);
                        var wp = new WebProxy(fallbackProxy.host, pt);
                        if (!string.IsNullOrEmpty(fallbackProxy.user))
                            wp.Credentials = new NetworkCredential(fallbackProxy.user, fallbackProxy.pass ?? "");
                        DownloadFile(url, zipPath, wp);
                        downloaded = true;
                    }
                    catch (Exception ex2)
                    {
                        lastErr = ex2.Message;
                        Log("DownloadXray proxy failed: " + ex2.Message);
                    }
                }

                if (!downloaded)
                {
                    LastXrayError = "Не удалось скачать Xray-core: " + lastErr;
                    return false;
                }

                if (onProgress != null) onProgress("Распаковываю xray.exe…");
                bool extracted = false;
                using (var archive = ZipFile.OpenRead(zipPath))
                {
                    foreach (var entry in archive.Entries)
                    {
                        if (entry.Name.Equals("xray.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            string dst = XrayExe;
                            entry.ExtractToFile(dst, true);
                            extracted = true;
                            break;
                        }
                    }
                }

                if (!extracted || !File.Exists(XrayExe))
                {
                    LastXrayError = "В архиве не найден xray.exe";
                    return false;
                }

                LastXrayError = "";
                return true;
            }
            catch (Exception ex)
            {
                LastXrayError = "Ошибка установки Xray-core: " + ex.Message;
                Log("DownloadXray: " + ex.ToString());
                return false;
            }
            finally
            {
                try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
            }
        }

        private static void DownloadFile(string url, string destinationPath, IWebProxy proxy)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "AntigravityProxy/1.3";
            req.AllowAutoRedirect = true;
            req.Timeout = 30000;
            req.ReadWriteTimeout = 30000;
            if (proxy != null) req.Proxy = proxy;

            using (var resp = req.GetResponse())
            using (var src = resp.GetResponseStream())
            using (var dst = File.Create(destinationPath))
            {
                src.CopyTo(dst);
            }
        }

        private static string FetchText(string url, IWebProxy proxy, int timeoutMs)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "AntigravityProxy/" + AppVersion;
            req.Accept = "application/vnd.github+json, application/json";
            req.AllowAutoRedirect = true;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            if (proxy != null) req.Proxy = proxy;

            using (var resp = req.GetResponse())
            using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        private static string FetchTextWithFallback(string url, int timeoutMs = 8000)
        {
            try
            {
                return FetchText(url, null, timeoutMs);
            }
            catch (Exception ex1)
            {
                Log("FetchText direct (" + url + "): " + ex1.Message);
                if (TestPort(10809, 250))
                {
                    return FetchText(url, new WebProxy("127.0.0.1", 10809), timeoutMs);
                }
                throw;
            }
        }

        private static Version ParseVersionSafe(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return new Version(0, 0, 0);
            string clean = raw.Trim().TrimStart('v', 'V');
            int dash = clean.IndexOf('-');
            if (dash > 0) clean = clean.Substring(0, dash);
            Version v;
            if (Version.TryParse(clean, out v)) return v;
            var m = Regex.Match(clean, @"(\d+)\.(\d+)(?:\.(\d+))?");
            if (m.Success)
            {
                int maj = int.Parse(m.Groups[1].Value);
                int min = int.Parse(m.Groups[2].Value);
                int bld = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
                return new Version(maj, min, bld);
            }
            return new Version(0, 0, 0);
        }

        public static UpdateInfo CheckForUpdates()
        {
            var current = ParseVersionSafe(AppVersion);
            var info = new UpdateInfo
            {
                Available = false,
                CurrentVersion = AppVersion,
                LatestVersion = AppVersion,
                DownloadUrl = "",
                Notes = ""
            };

            string bestVerStr = AppVersion;
            Version bestVer = current;
            string bestUrl = "";
            string bestNotes = "";
            string lastErr = "";
            bool anySuccess = false;

            // 1. Проверяем GitHub Releases API
            try
            {
                string apiUrl = string.Format("https://api.github.com/repos/{0}/{1}/releases/latest", RepoOwner, RepoName);
                string json = FetchTextWithFallback(apiUrl, 8000);
                var ser = new JavaScriptSerializer();
                var d = ser.Deserialize<Dictionary<string, object>>(json);
                if (d != null && d.ContainsKey("tag_name") && d["tag_name"] != null)
                {
                    anySuccess = true;
                    string tag = d["tag_name"].ToString();
                    Version v = ParseVersionSafe(tag);
                    string dl = "";
                    if (d.ContainsKey("assets") && d["assets"] is IEnumerable)
                    {
                        foreach (object item in (IEnumerable)d["assets"])
                        {
                            var asset = item as Dictionary<string, object>;
                            if (asset == null) continue;
                            string aname = (asset.ContainsKey("name") && asset["name"] != null) ? asset["name"].ToString() : "";
                            if (aname.Equals("ZeroG.exe", StringComparison.OrdinalIgnoreCase) ||
                                aname.Equals("AntigravityProxy.exe", StringComparison.OrdinalIgnoreCase))
                            {
                                dl = (asset.ContainsKey("browser_download_url") && asset["browser_download_url"] != null) ? asset["browser_download_url"].ToString() : "";
                                break;
                            }
                        }
                    }
                    if (string.IsNullOrEmpty(dl) && !string.IsNullOrEmpty(tag))
                    {
                        dl = string.Format("https://github.com/{0}/{1}/releases/download/{2}/AntigravityProxy.exe", RepoOwner, RepoName, tag);
                    }
                    if (v > bestVer && !string.IsNullOrEmpty(dl))
                    {
                        bestVer = v;
                        bestVerStr = tag.TrimStart('v', 'V');
                        bestUrl = dl;
                        bestNotes = (d.ContainsKey("body") && d["body"] != null) ? d["body"].ToString() : "";
                    }
                }
            }
            catch (Exception ex)
            {
                lastErr = ex.Message;
                Log("CheckForUpdates releases: " + ex.Message);
            }

            // 2. Проверяем client/version.json в ветке main (подхватывает обновления даже без нового тега)
            try
            {
                string verUrl = string.Format("https://raw.githubusercontent.com/{0}/{1}/main/client/version.json?t={2}", RepoOwner, RepoName, DateTime.UtcNow.Ticks);
                string json = FetchTextWithFallback(verUrl, 8000);
                var ser = new JavaScriptSerializer();
                var d = ser.Deserialize<Dictionary<string, object>>(json);
                if (d != null && d.ContainsKey("version") && d["version"] != null)
                {
                    anySuccess = true;
                    string vStr = d["version"].ToString().Trim().TrimStart('v', 'V');
                    Version v = ParseVersionSafe(vStr);
                    string dl = (d.ContainsKey("downloadUrl") && d["downloadUrl"] != null)
                        ? d["downloadUrl"].ToString()
                        : string.Format("https://raw.githubusercontent.com/{0}/{1}/main/client/AntigravityProxy.exe", RepoOwner, RepoName);
                    if (v > bestVer)
                    {
                        bestVer = v;
                        bestVerStr = vStr;
                        bestUrl = dl;
                        bestNotes = (d.ContainsKey("notes") && d["notes"] != null) ? d["notes"].ToString() : "";
                    }
                }
            }
            catch (Exception ex)
            {
                if (string.IsNullOrEmpty(lastErr)) lastErr = ex.Message;
                Log("CheckForUpdates version.json: " + ex.Message);
            }

            if (!anySuccess)
            {
                info.Error = "Не удалось проверить обновления: " + lastErr;
                return info;
            }

            info.LatestVersion = bestVerStr;
            if (bestVer > current && !string.IsNullOrEmpty(bestUrl))
            {
                info.Available = true;
                info.DownloadUrl = bestUrl;
                info.Notes = bestNotes;
            }
            return info;
        }

        public static bool DownloadAndApplyUpdate(string downloadUrl, out string error)
        {
            error = "";
            string currentExe = Process.GetCurrentProcess().MainModule.FileName;
            string dir = Path.GetDirectoryName(currentExe);
            string stagedExe = Path.Combine(dir, "AntigravityProxy.exe.new");

            try
            {
                bool downloaded = false;
                string dlErr = "";
                try
                {
                    DownloadFile(downloadUrl, stagedExe, null);
                    downloaded = true;
                }
                catch (Exception ex1)
                {
                    dlErr = ex1.Message;
                    if (TestPort(10809, 250))
                    {
                        DownloadFile(downloadUrl, stagedExe, new WebProxy("127.0.0.1", 10809));
                        downloaded = true;
                    }
                }

                if (!downloaded || !File.Exists(stagedExe))
                {
                    error = "Не удалось скачать обновление: " + dlErr;
                    return false;
                }

                // Проверяем валидность PE-файла (MZ + минимальный размер)
                var fi = new FileInfo(stagedExe);
                if (fi.Length < 30000)
                {
                    try { File.Delete(stagedExe); } catch { }
                    error = "Скачанный файл повреждён (слишком малый размер).";
                    return false;
                }
                byte[] header = new byte[2];
                using (var fs = File.OpenRead(stagedExe))
                {
                    if (fs.Read(header, 0, 2) < 2 || header[0] != 0x4D || header[1] != 0x5A)
                    {
                        error = "Скачанный файл не является исполняемым файлом Windows.";
                        return false;
                    }
                }

                // Запускаем скрытый скрипт замены exe. Xray при этом продолжает работать без обрыва интернета!
                string cmdArgs = string.Format(
                    "/c ping 127.0.0.1 -n 3 > nul & move /y \"{0}\" \"{1}\" & start \"\" \"{1}\"",
                    stagedExe, currentExe);

                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = cmdArgs,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                Process.Start(psi);
                return true;
            }
            catch (Exception ex)
            {
                try { if (File.Exists(stagedExe)) File.Delete(stagedExe); } catch { }
                error = ex.Message;
                Log("DownloadAndApplyUpdate: " + ex.ToString());
                return false;
            }
        }

        public static void Log(string msg)
        {
            try
            {
                File.AppendAllText(LogFile, string.Format("{0:HH:mm:ss} {1}\r\n", DateTime.Now, msg), Encoding.UTF8);
            }
            catch { }
        }

        public static AppSettings LoadSettings()
        {
            var s = new AppSettings();
            if (File.Exists(SettingsFile))
            {
                try
                {
                    string json = File.ReadAllText(SettingsFile, Encoding.UTF8);
                    var ser = new JavaScriptSerializer();
                    var loaded = ser.Deserialize<AppSettings>(json);
                    if (loaded != null) s = loaded;
                }
                catch (Exception ex) { Log("LoadSettings: " + ex.Message); }
            }

            if (s.proxies == null || s.proxies.Count == 0)
            {
                var cur = GetCurrentXrayServer();
                if (cur != null && !string.IsNullOrEmpty(cur.host))
                {
                    s.proxies = new List<ProxyItem> { cur };
                }
                else
                {
                    s.proxies = new List<ProxyItem>
                    {
                        new ProxyItem { name = "Мой прокси", protocol = "http", host = "", port = "8000", user = "", pass = "" }
                    };
                }
            }

            foreach (var px in s.proxies)
            {
                if (px != null) px.protocol = px.NormalizedProtocol();
            }

            if (s.customApps == null) s.customApps = new List<CustomAppItem>();
            if (s.homeButtons == null || s.homeButtons.Count == 0)
            {
                s.homeButtons = GetDefaultHomeButtons();
            }
            else
            {
                if (!s.homeButtons.Exists(b => b != null && string.Equals(b.id, "chatgpt", StringComparison.OrdinalIgnoreCase)))
                {
                    var cg = new HomeButtonItem { id = "chatgpt", label = "ChatGPT (Web)", visible = true, primary = false };
                    int aiIdx = s.homeButtons.FindIndex(b => b != null && string.Equals(b.id, "aistudio", StringComparison.OrdinalIgnoreCase));
                    if (aiIdx >= 0) s.homeButtons.Insert(aiIdx + 1, cg);
                    else s.homeButtons.Add(cg);
                }
                if (!s.homeButtons.Exists(b => b != null && string.Equals(b.id, "codex", StringComparison.OrdinalIgnoreCase)))
                {
                    var cx = new HomeButtonItem { id = "codex", label = "Codex (Desktop)", visible = true, primary = false };
                    int cgIdx = s.homeButtons.FindIndex(b => b != null && string.Equals(b.id, "chatgpt", StringComparison.OrdinalIgnoreCase));
                    if (cgIdx >= 0) s.homeButtons.Insert(cgIdx + 1, cx);
                    else s.homeButtons.Add(cx);
                }
                if (!s.homeButtons.Exists(b => b != null && string.Equals(b.id, "skydive", StringComparison.OrdinalIgnoreCase)))
                {
                    var sd = new HomeButtonItem { id = "skydive", label = "Skydive (ChatGPT)", visible = true, primary = false };
                    int cxIdx = s.homeButtons.FindIndex(b => b != null && string.Equals(b.id, "codex", StringComparison.OrdinalIgnoreCase));
                    if (cxIdx >= 0) s.homeButtons.Insert(cxIdx + 1, sd);
                    else s.homeButtons.Add(sd);
                }
            }
            if (!s.showPatchCard.HasValue) s.showPatchCard = true;
            if (!s.authBrowserProxy.HasValue) s.authBrowserProxy = true;
            if (!s.proxyEnabled.HasValue) s.proxyEnabled = true;
            if (s.killSwitch == null) s.killSwitch = new KillSwitchSettings();
            s.killSwitch.mode = s.killSwitch.NormalizedMode();
            if (s.killSwitch.checkIntervalSec < 5) s.killSwitch.checkIntervalSec = 5;
            if (s.killSwitch.checkIntervalSec > 60) s.killSwitch.checkIntervalSec = 60;
            if (s.killSwitch.extraApps == null) s.killSwitch.extraApps = new List<string>();

            if (s.activeProxyIndex < 0 || s.activeProxyIndex >= s.proxies.Count)
            {
                s.activeProxyIndex = 0;
            }

            if (string.IsNullOrEmpty(s.theme)) s.theme = "dark";
            return s;
        }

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

        public static void SaveSettings(AppSettings s)
        {
            try
            {
                if (!Directory.Exists(AppRoot)) Directory.CreateDirectory(AppRoot);
                var ser = new JavaScriptSerializer();
                string json = ser.Serialize(s);
                File.WriteAllText(SettingsFile, json, new UTF8Encoding(false));
            }
            catch (Exception ex) { Log("SaveSettings: " + ex.Message); }
        }

        public static ProxyItem GetCurrentXrayServer()
        {
            if (!File.Exists(XrayCfg)) return null;
            try
            {
                string json = File.ReadAllText(XrayCfg, Encoding.UTF8);
                var ser = new JavaScriptSerializer();
                var dict = ser.Deserialize<Dictionary<string, object>>(json);
                if (dict == null || !dict.ContainsKey("outbounds")) return null;
                var outbounds = dict["outbounds"] as IEnumerable;
                if (outbounds == null) return null;
                foreach (object obObj in outbounds)
                {
                    var ob = obObj as Dictionary<string, object>;
                    if (ob == null || !ob.ContainsKey("protocol") || !ob.ContainsKey("settings")) continue;
                    string proto = (ob["protocol"] ?? "").ToString().ToLowerInvariant();
                    if (proto != "http" && proto != "socks") continue;

                    var settings = ob["settings"] as Dictionary<string, object>;
                    if (settings != null && settings.ContainsKey("servers"))
                    {
                        var servers = settings["servers"] as IEnumerable;
                        if (servers != null)
                        {
                            Dictionary<string, object> srv = null;
                            foreach (object sObj in servers) { srv = sObj as Dictionary<string, object>; break; }
                            if (srv != null)
                            {
                                string u = "", p = "";
                                if (srv.ContainsKey("users"))
                                {
                                    var users = srv["users"] as IEnumerable;
                                    if (users != null)
                                    {
                                        foreach (object uObj in users)
                                        {
                                            var usr = uObj as Dictionary<string, object>;
                                            if (usr != null)
                                            {
                                                if (usr.ContainsKey("user") && usr["user"] != null) u = usr["user"].ToString();
                                                if (usr.ContainsKey("pass") && usr["pass"] != null) p = usr["pass"].ToString();
                                            }
                                            break;
                                        }
                                    }
                                }
                                return new ProxyItem
                                {
                                    name = "Основной",
                                    protocol = proto,
                                    host = (srv.ContainsKey("address") && srv["address"] != null) ? srv["address"].ToString() : "",
                                    port = (srv.ContainsKey("port") && srv["port"] != null) ? srv["port"].ToString() : "8000",
                                    user = u,
                                    pass = p
                                };
                            }
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        public static void WriteXrayConfig(string host, string port, string user, string pass, string protocol = "http")
        {
            int pt = 8000;
            int.TryParse(port, out pt);
            string proto = (!string.IsNullOrEmpty(protocol) && protocol.Trim().ToLowerInvariant().StartsWith("socks")) ? "socks" : "http";

            var server = new Dictionary<string, object>
            {
                { "address", host },
                { "port", pt }
            };

            if (!string.IsNullOrEmpty(user))
            {
                server["users"] = new object[]
                {
                    new Dictionary<string, object> { { "user", user }, { "pass", pass ?? "" } }
                };
            }

            var outbounds = new List<object>
            {
                new Dictionary<string, object>
                {
                    { "tag", "proxy" },
                    { "protocol", proto },
                    { "settings", new Dictionary<string, object> { { "servers", new object[] { server } } } }
                },
                new Dictionary<string, object>
                {
                    { "tag", "direct" },
                    { "protocol", "freedom" }
                }
            };

            var inbounds = new List<object>();

            if (TunEnabled)
            {
                inbounds.Add(new Dictionary<string, object>
                {
                    { "tag", "tun-in" },
                    { "protocol", "tun" },
                    { "settings", new Dictionary<string, object>
                        {
                            { "name", "AntigravityTUN" },
                            { "desc", "Antigravity Proxy Tunnel" },
                            { "mtu", 1500 },
                            { "gateway", new object[] { "172.19.0.1/30" } },
                            { "dns", new object[] { "1.1.1.1", "8.8.8.8" } },
                            { "autoSystemRoutingTable", new object[] { "0.0.0.0/0" } },
                            { "autoOutboundsInterface", "auto" }
                        }
                    },
                    { "sniffing", new Dictionary<string, object>
                        {
                            { "enabled", true },
                            { "destOverride", new object[] { "http", "tls", "quic" } }
                        }
                    }
                });
                outbounds.Add(new Dictionary<string, object> { { "tag", "block" }, { "protocol", "blackhole" } });
                outbounds.Add(new Dictionary<string, object> { { "tag", "dns-out" }, { "protocol", "dns" } });
            }

            inbounds.Add(new Dictionary<string, object>
            {
                { "tag", "socks" },
                { "listen", "127.0.0.1" },
                { "port", 10808 },
                { "protocol", "socks" },
                { "settings", new Dictionary<string, object> { { "udp", true } } }
            });
            inbounds.Add(new Dictionary<string, object>
            {
                { "tag", "http" },
                { "listen", "127.0.0.1" },
                { "port", 10809 },
                { "protocol", "http" }
            });

            var root = new Dictionary<string, object>
            {
                { "log", new Dictionary<string, object> { { "loglevel", "warning" } } },
                { "inbounds", inbounds },
                { "outbounds", outbounds }
            };

            if (TunEnabled)
            {
                root["dns"] = new Dictionary<string, object>
                {
                    { "servers", new object[] { "tcp://1.1.1.1", "tcp://8.8.8.8" } }
                };

                var directIps = new List<string>
                {
                    "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16",
                    "127.0.0.0/8", "169.254.0.0/16", "224.0.0.0/4", "255.255.255.255/32"
                };
                try
                {
                    IPAddress parsed;
                    if (IPAddress.TryParse(host, out parsed) && parsed.AddressFamily == AddressFamily.InterNetwork)
                    {
                        directIps.Add(parsed.ToString());
                    }
                    else if (!string.IsNullOrEmpty(host))
                    {
                        foreach (var a in Dns.GetHostAddresses(host))
                        {
                            if (a.AddressFamily == AddressFamily.InterNetwork)
                                directIps.Add(a.ToString());
                        }
                    }
                }
                catch { }

                var rules = new List<object>
                {
                    new Dictionary<string, object>
                    {
                        { "type", "field" },
                        { "inboundTag", new object[] { "tun-in" } },
                        { "port", "53" },
                        { "outboundTag", "dns-out" }
                    },
                    new Dictionary<string, object>
                    {
                        { "type", "field" },
                        { "ip", directIps.ToArray() },
                        { "outboundTag", "direct" }
                    }
                };
                if (proto == "http")
                {
                    rules.Add(new Dictionary<string, object>
                    {
                        { "type", "field" },
                        { "inboundTag", new object[] { "tun-in" } },
                        { "network", "udp" },
                        { "outboundTag", "block" }
                    });
                }
                rules.Add(new Dictionary<string, object>
                {
                    { "type", "field" },
                    { "inboundTag", new object[] { "tun-in", "socks", "http" } },
                    { "outboundTag", "proxy" }
                });

                root["routing"] = new Dictionary<string, object>
                {
                    { "domainStrategy", "AsIs" },
                    { "rules", rules }
                };
            }

            var ser = new JavaScriptSerializer();
            string json = ser.Serialize(root);
            try
            {
                if (!Directory.Exists(XrayDir)) Directory.CreateDirectory(XrayDir);
                if (File.Exists(XrayCfg))
                {
                    try
                    {
                        var fi = new FileInfo(XrayCfg);
                        if (fi.IsReadOnly) fi.IsReadOnly = false;
                        fi.Attributes = FileAttributes.Normal;
                    }
                    catch { }
                }
                File.WriteAllText(XrayCfg, json, new UTF8Encoding(false));
                SyncSkydiveHookConfig(proto);
            }
            catch (Exception ex)
            {
                Log("WriteXrayConfig primary write failed: " + ex.Message);
                try
                {
                    string tmp = XrayCfg + ".tmp";
                    File.WriteAllText(tmp, json, new UTF8Encoding(false));
                    File.Copy(tmp, XrayCfg, true);
                    File.Delete(tmp);
                    SyncSkydiveHookConfig(proto);
                }
                catch (Exception ex2)
                {
                    Log("WriteXrayConfig fallback failed: " + ex2.Message);
                    throw;
                }
            }
        }

        public static bool TestPort(int port = 10809, int timeoutMs = 400)
        {
            try
            {
                using (var client = new TcpClient())
                {
                    var ar = client.BeginConnect("127.0.0.1", port, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(timeoutMs);
                    bool conn = ok && client.Connected;
                    return conn;
                }
            }
            catch { return false; }
        }

        public static bool RestartXray()
        {
            LastXrayError = "";
            try
            {
                string exe = FindXrayExe();
                if (string.IsNullOrEmpty(exe))
                {
                    LastXrayError = "Не найден xray.exe (нажмите «Скачать Xray»)";
                    Log("RestartXray: xray.exe not found");
                    return false;
                }

                foreach (var p in Process.GetProcessesByName("xray"))
                {
                    try { p.Kill(); p.WaitForExit(1500); } catch { }
                }
                System.Threading.Thread.Sleep(350);

                if (!File.Exists(XrayCfg))
                {
                    LastXrayError = "Не создан конфиг Xray (укажите прокси в Настройках)";
                    return false;
                }

                if (TunEnabled)
                {
                    string wintunPath = Path.Combine(Path.GetDirectoryName(exe), "wintun.dll");
                    if (!File.Exists(wintunPath))
                    {
                        LastXrayError = "Не найден wintun.dll рядом с xray.exe";
                        return false;
                    }
                }

                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = "run -c \"" + XrayCfg + "\"",
                    WorkingDirectory = Path.GetDirectoryName(exe),
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardError = true
                };
                var errBuf = new StringBuilder();
                var errLock = new object();
                var proc = new Process { StartInfo = psi };
                proc.ErrorDataReceived += (s, ev) =>
                {
                    if (ev.Data == null) return;
                    lock (errLock)
                    {
                        if (errBuf.Length < 2048)
                        {
                            if (errBuf.Length > 0) errBuf.Append(' ');
                            errBuf.Append(ev.Data);
                        }
                    }
                };
                proc.Start();
                proc.BeginErrorReadLine();

                for (int i = 0; i < 20; i++)
                {
                    System.Threading.Thread.Sleep(250);
                    if (TestPort(10809))
                    {
                        if (TunEnabled)
                        {
                            for (int t = 0; t < 10; t++)
                            {
                                if (TestTunActive()) return true;
                                if (proc.HasExited) break;
                                System.Threading.Thread.Sleep(250);
                            }
                            if (proc.HasExited)
                            {
                                try { proc.WaitForExit(300); } catch { }
                                string errText = "";
                                lock (errLock) { errText = errBuf.ToString().Trim(); }
                                if (errText.Length > 180) errText = errText.Substring(0, 180);
                                LastXrayError = string.IsNullOrEmpty(errText) ? "Не удалось поднять TUN (нужны права администратора)" : errText;
                                return false;
                            }
                        }
                        return true;
                    }
                    if (proc.HasExited)
                    {
                        try { proc.WaitForExit(300); } catch { }
                        string errText = "";
                        lock (errLock) { errText = errBuf.ToString().Trim(); }
                        if (errText.Length > 180) errText = errText.Substring(0, 180);
                        LastXrayError = string.IsNullOrEmpty(errText)
                            ? ("Xray завершился с кодом " + proc.ExitCode)
                            : errText;
                        Log("RestartXray exited early: " + LastXrayError);
                        return false;
                    }
                }
                LastXrayError = "Xray запущен, но порт 10809 не открылся";
            }
            catch (Exception ex)
            {
                LastXrayError = ex.Message;
                Log("RestartXray: " + ex.Message);
            }
            return false;
        }

        public static void StartWithProxyEnv(string fileName, string arguments = "", string workingDir = null)
        {
            string bypass = "localhost,127.0.0.1,::1," + Environment.MachineName;
            string httpProxy = "http://127.0.0.1:10809";

            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments ?? "",
                UseShellExecute = false
            };

            if (!string.IsNullOrEmpty(workingDir) && Directory.Exists(workingDir))
            {
                psi.WorkingDirectory = workingDir;
            }
            else
            {
                try
                {
                    string dir = Path.GetDirectoryName(fileName);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                        psi.WorkingDirectory = dir;
                }
                catch { }
            }

            psi.EnvironmentVariables["AG_LS_PROXY"] = httpProxy;
            psi.EnvironmentVariables["HTTP_PROXY"] = httpProxy;
            psi.EnvironmentVariables["HTTPS_PROXY"] = httpProxy;
            psi.EnvironmentVariables["ALL_PROXY"] = httpProxy;
            psi.EnvironmentVariables["NO_PROXY"] = bypass;
            psi.EnvironmentVariables["http_proxy"] = httpProxy;
            psi.EnvironmentVariables["https_proxy"] = httpProxy;
            psi.EnvironmentVariables["all_proxy"] = httpProxy;
            psi.EnvironmentVariables["no_proxy"] = bypass;

            Process.Start(psi);
        }

        public static void StartDirect(string fileName, string arguments = "", string workingDir = null)
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments ?? "",
                UseShellExecute = false
            };

            if (!string.IsNullOrEmpty(workingDir) && Directory.Exists(workingDir))
            {
                psi.WorkingDirectory = workingDir;
            }
            else
            {
                try
                {
                    string dir = Path.GetDirectoryName(fileName);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                        psi.WorkingDirectory = dir;
                }
                catch { }
            }

            string[] removeKeys = {
                "AG_LS_PROXY", "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY",
                "http_proxy", "https_proxy", "all_proxy", "no_proxy"
            };
            foreach (var k in removeKeys)
            {
                try { if (psi.EnvironmentVariables.ContainsKey(k)) psi.EnvironmentVariables.Remove(k); } catch { }
            }

            Process.Start(psi);
        }

        public static string GetAntigravityLaunchArgs(string appPath)
        {
            string args = "";
            if (!string.IsNullOrEmpty(appPath))
            {
                object shell = null;
                try
                {
                    string startMenu = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                    string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                    string[] lnks = new string[]
                    {
                        Path.Combine(startMenu, "Antigravity.lnk"),
                        Path.Combine(startMenu, "Antigravity IDE.lnk"),
                        Path.Combine(desktop, "Antigravity.lnk")
                    };

                    Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                    if (shellType != null)
                    {
                        shell = Activator.CreateInstance(shellType);
                        foreach (string lnk in lnks)
                        {
                            if (string.IsNullOrEmpty(lnk) || !File.Exists(lnk)) continue;
                            object sc = null;
                            try
                            {
                                sc = shellType.InvokeMember("CreateShortcut",
                                    System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                                if (sc == null) continue;
                                Type scType = sc.GetType();
                                string target = scType.InvokeMember("TargetPath",
                                    System.Reflection.BindingFlags.GetProperty, null, sc, null) as string;
                                string scArgs = scType.InvokeMember("Arguments",
                                    System.Reflection.BindingFlags.GetProperty, null, sc, null) as string;
                                if (!string.IsNullOrEmpty(target)
                                    && string.Equals(target.Trim(), appPath.Trim(), StringComparison.OrdinalIgnoreCase)
                                    && !string.IsNullOrEmpty(scArgs))
                                {
                                    args = scArgs.Trim();
                                    break;
                                }
                            }
                            catch { }
                            finally
                            {
                                if (sc != null && Marshal.IsComObject(sc))
                                {
                                    try { Marshal.FinalReleaseComObject(sc); } catch { }
                                }
                            }
                        }
                    }
                }
                catch { }
                finally
                {
                    if (shell != null && Marshal.IsComObject(shell))
                    {
                        try { Marshal.FinalReleaseComObject(shell); } catch { }
                    }
                }
            }

            if (args.IndexOf("--remote-debugging-port", StringComparison.OrdinalIgnoreCase) < 0)
            {
                bool prismDetected = false;
                try
                {
                    string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    string userProf = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    prismDetected = Directory.Exists(Path.Combine(localApp, "obsidian-prism"))
                        || Directory.Exists(Path.Combine(userProf, @".gemini\config\plugins\obsidian-prism"));
                    if (!prismDetected)
                    {
                        var watchers = Process.GetProcessesByName("obsidian-prism-watcher");
                        prismDetected = (watchers != null && watchers.Length > 0);
                        if (watchers != null)
                        {
                            foreach (var w in watchers) { try { w.Dispose(); } catch { } }
                        }
                    }
                }
                catch { }

                if (prismDetected)
                {
                    args = string.IsNullOrEmpty(args) ? "--remote-debugging-port=0" : (args + " --remote-debugging-port=0");
                }
            }

            return args.Trim();
        }

        private static DirectInfoResult QueryDirectProxyEndpoint(string url, IWebProxy proxy, int timeoutMs)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Proxy = proxy;
            req.KeepAlive = false;
            req.Headers.Add("Cache-Control", "no-cache");
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;

            var sw = Stopwatch.StartNew();
            using (var resp = req.GetResponse())
            using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                sw.Stop();
                string text = reader.ReadToEnd();
                var ser = new JavaScriptSerializer();
                var d = ser.Deserialize<Dictionary<string, object>>(text);
                string ip = "";
                if (d != null)
                {
                    if (d.ContainsKey("ip") && d["ip"] != null) ip = d["ip"].ToString();
                    else if (d.ContainsKey("query") && d["query"] != null) ip = d["query"].ToString();

                    string country = "";
                    if (d.ContainsKey("country") && d["country"] != null) country = d["country"].ToString();
                    else if (d.ContainsKey("countryCode") && d["countryCode"] != null) country = d["countryCode"].ToString();

                    string city = "";
                    if (d.ContainsKey("city") && d["city"] != null) city = d["city"].ToString();

                    return new DirectInfoResult
                    {
                        Ok = true,
                        Ip = ip,
                        Country = country,
                        City = city,
                        PingMs = (int)sw.ElapsedMilliseconds
                    };
                }
                return new DirectInfoResult { Ok = false, Error = "Пустой ответ сервера" };
            }
        }

        public static DirectInfoResult CheckSocks5Direct(string host, string port, string user, string pass)
        {
            try
            {
                int pt = 1080;
                int.TryParse(port, out pt);
                var sw = Stopwatch.StartNew();
                using (var client = new TcpClient())
                {
                    var ar = client.BeginConnect(host, pt, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(7000) || !client.Connected)
                    {
                        return new DirectInfoResult { Ok = false, Error = "Таймаут TCP-подключения к SOCKS5" };
                    }
                    client.EndConnect(ar);
                    client.ReceiveTimeout = 7000;
                    client.SendTimeout = 7000;

                    using (var ns = client.GetStream())
                    {
                        bool hasAuth = !string.IsNullOrEmpty(user);
                        byte[] greeting = hasAuth ? new byte[] { 0x05, 0x02, 0x00, 0x02 } : new byte[] { 0x05, 0x01, 0x00 };
                        ns.Write(greeting, 0, greeting.Length);

                        byte[] resp = new byte[2];
                        int r = ns.Read(resp, 0, 2);
                        if (r < 2 || resp[0] != 0x05)
                            return new DirectInfoResult { Ok = false, Error = "Сервер не отвечает по SOCKS5" };

                        if (resp[1] == 0xFF)
                            return new DirectInfoResult { Ok = false, Error = "SOCKS5 отклонил метод авторизации" };

                        if (resp[1] == 0x02)
                        {
                            if (!hasAuth)
                                return new DirectInfoResult { Ok = false, Error = "SOCKS5 требует логин и пароль" };

                            byte[] uBytes = Encoding.UTF8.GetBytes(user);
                            byte[] pBytes = Encoding.UTF8.GetBytes(pass ?? "");
                            if (uBytes.Length > 255 || pBytes.Length > 255)
                                return new DirectInfoResult { Ok = false, Error = "Слишком длинный логин или пароль" };

                            byte[] auth = new byte[3 + uBytes.Length + pBytes.Length];
                            auth[0] = 0x01;
                            auth[1] = (byte)uBytes.Length;
                            Buffer.BlockCopy(uBytes, 0, auth, 2, uBytes.Length);
                            auth[2 + uBytes.Length] = (byte)pBytes.Length;
                            Buffer.BlockCopy(pBytes, 0, auth, 3 + uBytes.Length, pBytes.Length);
                            ns.Write(auth, 0, auth.Length);

                            byte[] authResp = new byte[2];
                            int arRead = ns.Read(authResp, 0, 2);
                            if (arRead < 2 || authResp[1] != 0x00)
                                return new DirectInfoResult { Ok = false, Error = "Неверный логин или пароль SOCKS5" };
                        }

                        sw.Stop();
                        return new DirectInfoResult
                        {
                            Ok = true,
                            Ip = host,
                            Note = "SOCKS5 рукопожатие успешно",
                            PingMs = (int)sw.ElapsedMilliseconds
                        };
                    }
                }
            }
            catch (Exception ex)
            {
                string msg = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                return new DirectInfoResult { Ok = false, Error = msg };
            }
        }

        private static bool ReadExact(NetworkStream ns, byte[] buf, int count)
        {
            int off = 0;
            while (off < count)
            {
                int n = ns.Read(buf, off, count - off);
                if (n <= 0) return false;
                off += n;
            }
            return true;
        }

        public static bool TestProxyAlive(string host, string port, string user, string pass, string protocol = "http", int timeoutMs = 7500)
        {
            if (string.IsNullOrEmpty(host)) return false;
            int pt = 8000;
            if (!int.TryParse(port, out pt) || pt <= 0 || pt > 65535) pt = 8000;
            string proto = (!string.IsNullOrEmpty(protocol) && protocol.Trim().ToLowerInvariant().StartsWith("socks")) ? "socks" : "http";

            try
            {
                using (var client = new TcpClient())
                {
                    var ar = client.BeginConnect(host.Trim(), pt, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) return false;
                    client.EndConnect(ar);
                    client.SendTimeout = timeoutMs;
                    client.ReceiveTimeout = timeoutMs;

                    using (var ns = client.GetStream())
                    {
                        if (proto == "socks")
                        {
                            bool hasAuth = !string.IsNullOrEmpty(user);
                            byte[] greet = hasAuth ? new byte[] { 0x05, 0x02, 0x00, 0x02 } : new byte[] { 0x05, 0x01, 0x00 };
                            ns.Write(greet, 0, greet.Length);

                            byte[] resp = new byte[2];
                            if (!ReadExact(ns, resp, 2) || resp[0] != 0x05 || resp[1] == 0xFF) return false;

                            if (resp[1] == 0x02)
                            {
                                if (!hasAuth) return false;
                                byte[] uBytes = Encoding.UTF8.GetBytes(user);
                                byte[] pBytes = Encoding.UTF8.GetBytes(pass ?? "");
                                if (uBytes.Length > 255 || pBytes.Length > 255) return false;
                                byte[] auth = new byte[3 + uBytes.Length + pBytes.Length];
                                auth[0] = 0x01;
                                auth[1] = (byte)uBytes.Length;
                                Buffer.BlockCopy(uBytes, 0, auth, 2, uBytes.Length);
                                auth[2 + uBytes.Length] = (byte)pBytes.Length;
                                Buffer.BlockCopy(pBytes, 0, auth, 3 + uBytes.Length, pBytes.Length);
                                ns.Write(auth, 0, auth.Length);

                                byte[] authResp = new byte[2];
                                if (!ReadExact(ns, authResp, 2) || authResp[1] != 0x00) return false;
                            }

                            // SOCKS5 CONNECT 1.1.1.1:443 to confirm upstream actually routes traffic
                            byte[] req = new byte[] { 0x05, 0x01, 0x00, 0x01, 1, 1, 1, 1, 0x01, 0xBB };
                            ns.Write(req, 0, req.Length);
                            byte[] cResp = new byte[4];
                            return ReadExact(ns, cResp, 4) && cResp[0] == 0x05 && cResp[1] == 0x00;
                        }
                        else
                        {
                            var sb = new StringBuilder();
                            sb.Append("CONNECT 1.1.1.1:443 HTTP/1.1\r\n");
                            sb.Append("Host: 1.1.1.1:443\r\n");
                            if (!string.IsNullOrEmpty(user))
                            {
                                string creds = Convert.ToBase64String(Encoding.UTF8.GetBytes(user + ":" + (pass ?? "")));
                                sb.Append("Proxy-Authorization: Basic ").Append(creds).Append("\r\n");
                            }
                            sb.Append("\r\n");
                            byte[] reqBytes = Encoding.ASCII.GetBytes(sb.ToString());
                            ns.Write(reqBytes, 0, reqBytes.Length);

                            byte[] buf = new byte[512];
                            int read = ns.Read(buf, 0, buf.Length);
                            if (read <= 0) return false;
                            string header = Encoding.ASCII.GetString(buf, 0, read);
                            int lineEnd = header.IndexOf('\n');
                            string statusLine = lineEnd > 0 ? header.Substring(0, lineEnd) : header;
                            return statusLine.Contains(" 200");
                        }
                    }
                }
            }
            catch
            {
                return false;
            }
        }

        public static DirectInfoResult CheckDirectProxyInfo(string host, string port, string user, string pass, string protocol = "http")
        {
            if (!string.IsNullOrEmpty(protocol) && protocol.Trim().ToLowerInvariant().StartsWith("socks"))
            {
                return CheckSocks5Direct(host, port, user, pass);
            }

            try
            {
                int pt = 8000;
                int.TryParse(port, out pt);
                var proxy = new WebProxy(host, pt);
                if (!string.IsNullOrEmpty(user))
                {
                    proxy.Credentials = new NetworkCredential(user, pass ?? "");
                }

                try
                {
                    return QueryDirectProxyEndpoint("https://ipinfo.io/json", proxy, 9000);
                }
                catch (Exception ex1)
                {
                    Log("DirectInfo ipinfo.io: " + ex1.Message);
                    try
                    {
                        return QueryDirectProxyEndpoint("http://ip-api.com/json", proxy, 9000);
                    }
                    catch (Exception ex2)
                    {
                        Log("DirectInfo ip-api.com: " + ex2.Message);
                        return QueryDirectProxyEndpoint("https://api.ipify.org?format=json", proxy, 9000);
                    }
                }
            }
            catch (Exception ex)
            {
                string msg = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                return new DirectInfoResult { Ok = false, Error = msg };
            }
        }

        public static SpeedResult MeasureSpeed(string host = null, string port = null, string user = null, string pass = null)
        {
            try
            {
                IWebProxy proxy = null;
                if (!string.IsNullOrEmpty(host) && !string.IsNullOrEmpty(port))
                {
                    int pt = 8000;
                    int.TryParse(port, out pt);
                    var wp = new WebProxy(host, pt);
                    if (!string.IsNullOrEmpty(user))
                    {
                        wp.Credentials = new NetworkCredential(user, pass ?? "");
                    }
                    proxy = wp;
                }
                else
                {
                    proxy = new WebProxy("127.0.0.1", 10809);
                }

                string nocache = Guid.NewGuid().ToString("N");
                string url = "https://speed.cloudflare.com/__down?bytes=1048576&nocache=" + nocache;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Proxy = proxy;
                req.KeepAlive = false;
                req.Headers.Add("Cache-Control", "no-cache, no-store");
                req.Headers.Add("Pragma", "no-cache");
                req.Timeout = 10000;
                req.ReadWriteTimeout = 10000;

                var swPing = Stopwatch.StartNew();
                using (var resp = req.GetResponse())
                {
                    swPing.Stop();
                    int ping = (int)swPing.ElapsedMilliseconds;

                    var swDl = Stopwatch.StartNew();
                    using (var stream = resp.GetResponseStream())
                    {
                        byte[] buf = new byte[32768];
                        int total = 0;
                        int read = 0;
                        while (swDl.ElapsedMilliseconds < 3500 && (read = stream.Read(buf, 0, buf.Length)) > 0)
                        {
                            total += read;
                        }
                        swDl.Stop();
                        double sec = swDl.Elapsed.TotalSeconds;
                        if (sec <= 0.01) sec = 0.01;
                        double mbps = Math.Round(((total * 8.0) / 1000000.0) / sec, 2);
                        return new SpeedResult { Ok = true, Mbps = mbps, PingMs = ping };
                    }
                }
            }
            catch (Exception ex)
            {
                string msg = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                return new SpeedResult { Ok = false, Error = msg };
            }
        }

        public static bool TestSystemProxy(out string serverOut)
        {
            serverOut = "";
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    if (key == null) return false;
                    var enable = key.GetValue("ProxyEnable");
                    var server = key.GetValue("ProxyServer") as string;
                    serverOut = server ?? "";
                    return (enable is int && (int)enable == 1) && (server != null && server.Contains("10809"));
                }
            }
            catch { return false; }
        }

        public static bool TestSystemProxy()
        {
            string dummy;
            return TestSystemProxy(out dummy);
        }

        public static bool IsAnySystemProxyEnabled(out string serverOut)
        {
            serverOut = "";
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    if (key == null) return false;
                    var enable = key.GetValue("ProxyEnable");
                    var server = key.GetValue("ProxyServer") as string;
                    serverOut = server ?? "";
                    return (enable is int && (int)enable == 1);
                }
            }
            catch { return false; }
        }

        public static void NotifyWinInet()
        {
            try
            {
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_SETTINGS_CHANGED, IntPtr.Zero, 0);
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_REFRESH, IntPtr.Zero, 0);
            }
            catch { }
        }

        public static void SetSystemProxy(bool on, bool keepAuthPac = false)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true))
                {
                    if (key == null) return;
                    if (on)
                    {
                        key.SetValue("ProxyEnable", 1, RegistryValueKind.DWord);
                        key.SetValue("ProxyServer", "127.0.0.1:10809", RegistryValueKind.String);
                        key.SetValue("ProxyOverride", "<local>;localhost;127.0.0.1;::1;" + Environment.MachineName, RegistryValueKind.String);
                    }
                    else
                    {
                        key.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
                    }
                }
                if (!on)
                {
                    ClearGlobalProxyEnvVars(true);
                }
                PacServer.SyncState(!on && keepAuthPac);
                // Мгновенно уведомляем WinINet и приложения об изменении настроек прокси
                NotifyWinInet();
            }
            catch (Exception ex) { Log("SetSystemProxy: " + ex.Message); }
        }

        private static readonly string[] GlobalProxyEnvNames = { "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "http_proxy", "https_proxy", "all_proxy" };

        public static List<string> GetGlobalProxyEnvVars()
        {
            var found = new List<string>();
            foreach (var name in GlobalProxyEnvNames)
            {
                try
                {
                    string v = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
                    if (!string.IsNullOrEmpty(v)) found.Add(name);
                }
                catch { }
            }
            return found;
        }

        public static int ClearGlobalProxyEnvVars(bool onlyLocalProxy)
        {
            int removed = 0;
            foreach (var name in GlobalProxyEnvNames)
            {
                try
                {
                    string v = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
                    if (string.IsNullOrEmpty(v)) continue;
                    if (onlyLocalProxy && !v.Contains("127.0.0.1:10809") && !v.Contains("127.0.0.1:10808") && !v.Contains("localhost:10809"))
                        continue;
                    Environment.SetEnvironmentVariable(name, null, EnvironmentVariableTarget.User);
                    removed++;
                }
                catch (Exception ex) { Log("ClearGlobalProxyEnvVars(" + name + "): " + ex.Message); }
            }
            if (removed > 0) Log("Cleared " + removed + " stale global proxy env var(s) from User environment.");
            return removed;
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

        public static bool ParseProxyUri(string raw, out ProxyItem item, out string error)
        {
            item = null;
            error = "";
            if (string.IsNullOrWhiteSpace(raw))
            {
                error = "Вставьте ссылку на прокси.";
                return false;
            }
            string s = raw.Trim();

            try
            {
                if (s.Contains("://"))
                {
                    var uri = new Uri(s);
                    string scheme = (uri.Scheme ?? "").ToLowerInvariant();
                    string proto = scheme.StartsWith("socks") ? "socks5" : "http";
                    string host = uri.Host;
                    if (string.IsNullOrEmpty(host))
                    {
                        error = "Не удалось определить хост.";
                        return false;
                    }
                    int port = uri.Port > 0 ? uri.Port : (proto == "socks5" ? 1080 : 8000);
                    string user = "";
                    string pass = "";
                    if (!string.IsNullOrEmpty(uri.UserInfo))
                    {
                        int colon = uri.UserInfo.IndexOf(':');
                        if (colon >= 0)
                        {
                            user = Uri.UnescapeDataString(uri.UserInfo.Substring(0, colon));
                            pass = Uri.UnescapeDataString(uri.UserInfo.Substring(colon + 1));
                        }
                        else
                        {
                            user = Uri.UnescapeDataString(uri.UserInfo);
                        }
                    }
                    item = new ProxyItem
                    {
                        name = proto.ToUpperInvariant() + " " + host,
                        protocol = proto == "socks5" ? "socks" : "http",
                        host = host,
                        port = port.ToString(),
                        user = user,
                        pass = pass
                    };
                    return true;
                }

                // Fallback: host:port[:user:pass]
                string[] parts = s.Split(':');
                if (parts.Length >= 2)
                {
                    int pt;
                    if (int.TryParse(parts[1].Trim(), out pt) && pt > 0 && pt <= 65535)
                    {
                        string host = parts[0].Trim();
                        string user = parts.Length >= 3 ? parts[2].Trim() : "";
                        string pass = parts.Length >= 4 ? string.Join(":", parts, 3, parts.Length - 3).Trim() : "";
                        item = new ProxyItem
                        {
                            name = "HTTP " + host,
                            protocol = "http",
                            host = host,
                            port = pt.ToString(),
                            user = user,
                            pass = pass
                        };
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                error = "Ошибка разбора ссылки: " + ex.Message;
                return false;
            }

            error = "Неверный формат. Пример: socks5://user:pass@1.2.3.4:8000";
            return false;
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
            sb.AppendLine("config.json: " + (File.Exists(XrayCfg) ? XrayCfg : "NOT FOUND"));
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

    public class DiagnosticsDialog : Form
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

    public class MainForm : Form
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
                    await Task.Run(() =>
                    {
                        AppCore.StopProxyServices();
                        if (_settings.killSwitch != null && _settings.killSwitch.enabled && AppCore.IsRunAsAdmin())
                        {
                            bool lockIt = _settings.killSwitch.NormalizedMode() != "system_tun";
                            KillSwitchManager.Apply(_settings, GetActiveProxy(), false, lockIt, false);
                        }
                    });
                }
                else if (!IsProxyEnabled())
                {
                    await Task.Run(() =>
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
                                KillSwitchManager.Apply(_settings, GetActiveProxy(), false, lockIt, false);
                            }
                        }
                    });
                }
                else
                {
                    await Task.Run(() =>
                    {
                        bool ksWanted = !_unlockKsOnStart && (_applyKsOnStart || (_settings.killSwitch != null && _settings.killSwitch.enabled));
                        if (ksWanted && _settings.killSwitch != null && !_settings.killSwitch.enabled && _applyKsOnStart)
                        {
                            _settings.killSwitch.enabled = true;
                            AppCore.SaveSettings(_settings);
                        }
                        if (ksWanted && AppCore.IsRunAsAdmin())
                        {
                            // Apply BEFORE starting Xray in case previous session left Locked rules without Allow_Xray
                            KillSwitchManager.Apply(_settings, GetActiveProxy(), AppCore.TunEnabled && AppCore.TestTunActive(), false, true);
                        }
                        if (!AppCore.TestSystemProxy()) AppCore.ClearGlobalProxyEnvVars(true);
                        EnsureActiveProxySynced();
                        PacServer.SyncState(_settings.authBrowserProxy != false);

                        if (ksWanted && AppCore.IsRunAsAdmin())
                        {
                            KillSwitchManager.Apply(_settings, GetActiveProxy(), AppCore.TunEnabled && AppCore.TestTunActive(), false, true);
                        }
                    });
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
                using (var sfd = new SaveFileDialog())
                {
                    sfd.Title = "Экспорт настроек ZeroG";
                    sfd.Filter = "JSON (*.json)|*.json";
                    sfd.FileName = "zerog-settings.json";
                    if (sfd.ShowDialog(this) == DialogResult.OK)
                    {
                        try
                        {
                            if (File.Exists(AppCore.SettingsFile))
                                File.Copy(AppCore.SettingsFile, sfd.FileName, true);
                            else
                                AppCore.SaveSettings(_settings);
                            lblSetDataNote.Text = "Настройки экспортированы: " + Path.GetFileName(sfd.FileName);
                            lblSetDataNote.ForeColor = _p.ok;
                        }
                        catch (Exception ex) { MessageBox.Show("Ошибка экспорта: " + ex.Message, "ZeroG"); }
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
                            File.Copy(ofd.FileName, AppCore.SettingsFile, true);
                            _settings = AppCore.LoadSettings();
                            _p = Palette.Get(_settings.theme);
                            ApplyTheme();
                            RefreshProxyComboBox();
                            RefreshSavedAppsList();
                            RebuildHomeLaunchers();
                            LoadSettingsPanel();
                            lblSetDataNote.Text = "Настройки импортированы и применены.";
                            lblSetDataNote.ForeColor = _p.ok;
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
                    await Task.Run(() =>
                    {
                        bool ksOn = _settings.killSwitch != null && _settings.killSwitch.enabled && AppCore.IsRunAsAdmin();
                        if (ksOn) KillSwitchManager.Apply(_settings, GetActiveProxy(), AppCore.TunEnabled && AppCore.TestTunActive(), false, true);
                        EnsureActiveProxySynced();
                        if (ksOn) KillSwitchManager.Apply(_settings, GetActiveProxy(), AppCore.TunEnabled && AppCore.TestTunActive(), false, true);
                    });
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
                    bool ok = await Task.Run(() =>
                    {
                        bool ksOn = _settings.killSwitch != null && _settings.killSwitch.enabled && AppCore.IsRunAsAdmin();
                        if (ksOn && KillSwitchManager.CurrentState == KillSwitchState.Locked)
                        {
                            KillSwitchManager.Apply(_settings, act, false, false, true);
                        }
                        AppCore.WriteXrayConfig(act.host, act.port, act.user, act.pass, act.NormalizedProtocol());
                        bool started = AppCore.RestartXray();
                        if (started && ksOn)
                        {
                            KillSwitchManager.Apply(_settings, act, AppCore.TestTunActive(), false, true);
                        }
                        return started;
                    });

                    if (!ok)
                    {
                        AppCore.TunEnabled = false;
                        await Task.Run(() =>
                        {
                            AppCore.WriteXrayConfig(act.host, act.port, act.user, act.pass, act.NormalizedProtocol());
                            AppCore.RestartXray();
                            if (_settings.killSwitch != null && _settings.killSwitch.enabled)
                            {
                                KillSwitchManager.Apply(_settings, act, false, false);
                            }
                        });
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
                    await Task.Run(() =>
                    {
                        AppCore.WriteXrayConfig(act.host, act.port, act.user, act.pass, act.NormalizedProtocol());
                        AppCore.RestartXray();
                        if (_settings.killSwitch != null && _settings.killSwitch.enabled && AppCore.IsRunAsAdmin())
                        {
                            KillSwitchManager.Apply(_settings, act, false, false);
                        }
                    });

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

        private void InitKillSwitchTimer()
        {
            if (_ksTimer == null)
            {
                _ksTimer = new System.Windows.Forms.Timer();
                _ksTimer.Tick += async (s, e) => await RunKillSwitchWatchdogTickAsync();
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

            await Task.Run(() =>
            {
                if (next)
                {
                    if (IsProxyEnabled())
                    {
                        EnsureActiveProxySynced();
                        KillSwitchManager.Apply(_settings, GetActiveProxy(), AppCore.TunEnabled && AppCore.TestTunActive(), false, true);
                    }
                    else
                    {
                        bool lockIt = ks.NormalizedMode() != "system_tun";
                        KillSwitchManager.Apply(_settings, GetActiveProxy(), false, lockIt, false);
                    }
                }
                else
                {
                    KillSwitchManager.Disarm();
                }
            });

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

            await Task.Run(() => KillSwitchManager.Disarm());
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
                            KillSwitchManager.Apply(_settings, act, AppCore.TunEnabled && AppCore.TestTunActive(), false);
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

                            await Task.Run(() =>
                            {
                                AppCore.WriteXrayConfig(bp.host, bp.port, bp.user, bp.pass, bp.NormalizedProtocol());
                                KillSwitchManager.Apply(_settings, bp, AppCore.TunEnabled && AppCore.TestTunActive(), false);
                                AppCore.RestartXray();
                                KillSwitchManager.Apply(_settings, bp, AppCore.TunEnabled && AppCore.TestTunActive(), false);
                            });

                            _ksFailCount = 0;
                            UpdateKillSwitchUI();
                            UpdateStatusAsync();
                            try
                            {
                                notifyIcon.ShowBalloonTip(3500, "ZeroG Kill Switch",
                                    "Основной прокси недоступен. Переключено на резервный: " + bp.name, ToolTipIcon.Info);
                            }
                            catch { }
                            return;
                        }
                    }

                    // Fail-Closed Lockout
                    await Task.Run(() => KillSwitchManager.Apply(_settings, act, AppCore.TunEnabled && AppCore.TestTunActive(), true));
                    UpdateKillSwitchUI();
                    UpdateStatusAsync();
                    try
                    {
                        notifyIcon.ShowBalloonTip(4500, "ZeroG Kill Switch — БЛОКИРОВКА",
                            "Прокси перестал отвечать. Весь целевой трафик заблокирован (Fail-Closed).", ToolTipIcon.Warning);
                    }
                    catch { }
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

                        await Task.Run(() =>
                        {
                            AppCore.WriteXrayConfig(rp.host, rp.port, rp.user, rp.pass, rp.NormalizedProtocol());
                            KillSwitchManager.Apply(_settings, rp, AppCore.TunEnabled && AppCore.TestTunActive(), false);
                            AppCore.RestartXray();
                            KillSwitchManager.Apply(_settings, rp, AppCore.TunEnabled && AppCore.TestTunActive(), false);
                        });

                        _ksFailCount = 0;
                        UpdateKillSwitchUI();
                        UpdateStatusAsync();
                        try
                        {
                            notifyIcon.ShowBalloonTip(3500, "ZeroG Kill Switch — Восстановлено",
                                "Связь с прокси восстановлена (" + rp.name + "). Блокировка снята.", ToolTipIcon.Info);
                        }
                        catch { }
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

                await Task.Run(() =>
                {
                    AppCore.StopProxyServices();
                    if (ksEnabled && AppCore.IsRunAsAdmin())
                    {
                        bool lockIt = _settings.killSwitch.NormalizedMode() != "system_tun";
                        KillSwitchManager.Apply(_settings, GetActiveProxy(), false, lockIt, false);
                    }
                });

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

                await Task.Run(() =>
                {
                    if (ksEnabled && AppCore.IsRunAsAdmin())
                    {
                        KillSwitchManager.Apply(_settings, GetActiveProxy(), AppCore.TunEnabled && AppCore.TestTunActive(), false, true);
                    }
                    EnsureActiveProxySynced();
                    PacServer.SyncState(_settings.authBrowserProxy != false);
                    if (ksEnabled && AppCore.IsRunAsAdmin())
                    {
                        KillSwitchManager.Apply(_settings, GetActiveProxy(), AppCore.TunEnabled && AppCore.TestTunActive(), false, true);
                    }
                });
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

                await Task.Run(() =>
                {
                    AppCore.WriteXrayConfig(p.host, p.port, p.user, p.pass, p.NormalizedProtocol());
                    if (_settings.killSwitch != null && _settings.killSwitch.enabled && AppCore.IsRunAsAdmin())
                    {
                        KillSwitchManager.Apply(_settings, p, AppCore.TunEnabled && AppCore.TestTunActive(), false);
                    }
                    AppCore.RestartXray();
                    if (_settings.killSwitch != null && _settings.killSwitch.enabled && AppCore.IsRunAsAdmin())
                    {
                        KillSwitchManager.Apply(_settings, p, AppCore.TunEnabled && AppCore.TestTunActive(), false);
                    }
                });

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
                await Task.Run(() =>
                {
                    if (act != null && !string.IsNullOrEmpty(act.host))
                    {
                        bool ksOn = _settings.killSwitch != null && _settings.killSwitch.enabled && AppCore.IsRunAsAdmin();
                        if (ksOn) KillSwitchManager.Apply(_settings, act, AppCore.TunEnabled && AppCore.TestTunActive(), false, true);
                        AppCore.WriteXrayConfig(act.host, act.port, act.user, act.pass, act.NormalizedProtocol());
                        AppCore.RestartXray();
                        if (ksOn) KillSwitchManager.Apply(_settings, act, AppCore.TunEnabled && AppCore.TestTunActive(), false, true);
                    }
                });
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

            if (KillSwitchManager.CurrentState == KillSwitchState.Locked)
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
            bool ok = await Task.Run(() => AppCore.DownloadAndApplyUpdate(info.DownloadUrl, out err));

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
