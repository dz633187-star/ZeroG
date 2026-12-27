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
{    public class UiCard : Panel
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

}
