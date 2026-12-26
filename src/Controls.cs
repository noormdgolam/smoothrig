using System;
using System.Collections;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SmoothRig
{
    static class Theme
    {
        public static readonly Color Sidebar = Color.FromArgb(38, 46, 64);
        public static readonly Color SidebarHover = Color.FromArgb(50, 60, 82);
        public static readonly Color SidebarActive = Color.FromArgb(62, 74, 100);
        public static readonly Color SidebarText = Color.FromArgb(206, 213, 227);
        public static readonly Color SidebarMuted = Color.FromArgb(128, 140, 162);
        public static readonly Color Accent = Color.FromArgb(47, 107, 242);
        public static readonly Color Bg = Color.FromArgb(244, 246, 250);
        public static readonly Color Border = Color.FromArgb(221, 226, 235);
        public static readonly Color Text = Color.FromArgb(30, 36, 48);
        public static readonly Color Muted = Color.FromArgb(104, 114, 130);
        public static readonly Color Good = Color.FromArgb(22, 128, 80);

        public static float Scale = 1f;
        public static int S(int px) { return (int)Math.Round(px * Scale); }
        public static Font Regular(float pt) { return new Font("Segoe UI", pt); }
        public static Font Semi(float pt) { return new Font("Segoe UI Semibold", pt); }
    }

    // Rounded, flat button. Primary = filled accent, otherwise white with a border.
    class FlatButton : Button
    {
        public bool Primary;
        public int Radius;
        bool hover, down;

        public FlatButton(string text, bool primary)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = Theme.Semi(9.75f);
            Text = text;
            Primary = primary;
            Radius = Theme.S(8);
            Height = Theme.S(36);
            Width = TextRenderer.MeasureText(text, Font).Width + Theme.S(36);
            Margin = new Padding(0, 0, Theme.S(8), 0);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill, text, border;
            if (Primary)
            {
                fill = Enabled ? Theme.Accent : Color.FromArgb(160, 185, 240);
                text = Color.White;
                border = fill;
            }
            else
            {
                fill = Color.White;
                text = Enabled ? Theme.Text : Theme.Muted;
                border = Theme.Border;
            }
            if (Enabled && (hover || down)) fill = Shade(fill, down ? 0.84f : 0.93f);
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Round(rect, Radius < 0 ? Height / 2 : Radius))
            using (var b = new SolidBrush(fill))
            using (var p = new Pen(border))
            {
                g.FillPath(b, path);
                g.DrawPath(p, path);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        static Color Shade(Color c, float f) { return Color.FromArgb(c.A, (int)(c.R * f), (int)(c.G * f), (int)(c.B * f)); }

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            int d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    class NavButton : Control
    {
        public bool Active;
        bool hover;
        readonly string glyph;
        static Font glyphFont;

        public NavButton(string glyph, string text)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.glyph = glyph;
            Text = text;
            Height = Theme.S(34);
            Cursor = Cursors.Hand;
            Font = Theme.Semi(9.75f);
            if (glyphFont == null) glyphFont = new Font("Segoe MDL2 Assets", 11f);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Sidebar);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(Theme.S(12), Theme.S(2), Width - Theme.S(24), Height - Theme.S(4));
            if (Active || hover)
                using (GraphicsPath path = FlatButton.Round(r, Theme.S(7)))
                using (var b = new SolidBrush(Active ? Theme.SidebarActive : Theme.SidebarHover))
                    g.FillPath(b, path);
            if (Active)
                using (var b = new SolidBrush(Theme.Accent))
                    g.FillRectangle(b, r.X, r.Y + Theme.S(7), Theme.S(3), r.Height - Theme.S(14));
            Color fg = Active ? Color.White : Theme.SidebarText;
            TextRenderer.DrawText(g, glyph, glyphFont, new Rectangle(r.X + Theme.S(10), r.Y, Theme.S(24), r.Height), fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(r.X + Theme.S(42), r.Y, r.Width - Theme.S(46), r.Height), fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
    }

    // White panel with a 1px border.
    class BorderPanel : Panel
    {
        public BorderPanel()
        {
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            BackColor = Color.White;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var p = new Pen(Theme.Border)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }

    class BufferedListView : ListView
    {
        public BufferedListView() { DoubleBuffered = true; }
    }

    // Click a column header to sort; sub-items tagged with a long sort numerically.
    class ListSorter : IComparer
    {
        public int Column;
        public bool Ascending = true;

        public int Compare(object a, object b)
        {
            var x = (ListViewItem)a;
            var y = (ListViewItem)b;
            ListViewItem.ListViewSubItem sx = Column < x.SubItems.Count ? x.SubItems[Column] : null;
            ListViewItem.ListViewSubItem sy = Column < y.SubItems.Count ? y.SubItems[Column] : null;
            int r;
            if (sx != null && sy != null && sx.Tag is long && sy.Tag is long) r = ((long)sx.Tag).CompareTo((long)sy.Tag);
            else r = string.Compare(sx == null ? "" : sx.Text, sy == null ? "" : sy.Text, StringComparison.CurrentCultureIgnoreCase);
            return Ascending ? r : -r;
        }
    }
}
