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
{    public static class UiFonts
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

}
