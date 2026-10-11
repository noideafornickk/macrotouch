using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // 3.5.15: the app's menus (a box's list, a thing's ⋯) in the app's own
    // look: taller rows, the hovered one as a rounded pill inside the menu,
    // the app's vector icons in their own column, a destructive item in the
    // danger colour and thin inset separators. Windows still runs the menu
    // (keyboard, focus, going past the window's edge): only its paint is ours.
    internal static class AppMenu
    {
        // An item's Tag: its icon's name (Icons.*); a destructive one says so.
        internal sealed class Look
        {
            public string Icon = "";
            public bool Danger;
        }

        public static ContextMenuStrip Create(Theme t)
        {
            var menu = new ContextMenuStrip
            {
                Renderer = new AppMenuRenderer(t),
                Font = Fonts.Body,
                BackColor = t.Surface,
                ForeColor = t.Text,
                ShowImageMargin = false,
                ShowCheckMargin = false,
                Padding = new Padding(4, 5, 4, 5),
                DropShadowEnabled = true
            };
            return menu;
        }

        // A row: its words, its icon ("" none), what it does. `chosen`: the
        // current one of a list (a check, and the stronger font).
        public static ToolStripMenuItem Add(ContextMenuStrip menu, string text, string icon, Action act, bool enabled = true, bool danger = false, bool chosen = false)
        {
            var item = new ToolStripMenuItem(text)
            {
                Enabled = enabled,
                Tag = new Look { Icon = icon ?? "", Danger = danger },
                Padding = new Padding(2, 4, 2, 4),
                AccessibleName = text
            };
            if (chosen) { item.Checked = true; item.Font = Fonts.Control; }
            if (!string.IsNullOrEmpty(icon) || chosen)
            {
                // Windows lays the text out after the picture: a blank one of
                // the icon's size keeps that room; the icon is painted there.
                menu.ShowImageMargin = true;
                item.Image = Blank;
            }
            if (act != null) item.Click += delegate { act(); };
            menu.Items.Add(item);
            return item;
        }

        public static void Separator(ContextMenuStrip menu) { menu.Items.Add(new ToolStripSeparator()); }

        private static readonly Bitmap Blank = new Bitmap(16, 16);

        // Shown under `owner` at `at` (its pixels). Windows 11's menus are
        // rounded, with its border: this one too, in the theme's border colour.
        public static void Show(ContextMenuStrip menu, Control owner, Point at, Theme t)
        {
            if (Native.IsWindows11)
            {
                Native.TrySetCorners(menu.Handle, Native.DWMWCP_ROUNDSMALL);
                Native.TrySetBorderColor(menu.Handle, t.Border);
            }
            menu.Show(owner, at);
        }
    }

    internal sealed class AppMenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly Theme _t;

        public AppMenuRenderer(Theme t) : base(new MenuColors(t)) { _t = t; RoundedEdges = false; }

        private static AppMenu.Look LookOf(ToolStripItem item)
        {
            return item == null ? null : item.Tag as AppMenu.Look;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var b = new SolidBrush(_t.Surface)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            using (var pen = new Pen(_t.Border)) e.Graphics.DrawRectangle(pen, r);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var item = e.Item;
            if (!item.Selected || !item.Enabled) return;
            var g = e.Graphics;
            var smooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(2, 1, item.Width - 5, item.Height - 3);
            var look = LookOf(item);
            var fill = look != null && look.Danger ? Theme.Blend(_t.Surface, _t.Danger, 0.16) : _t.SurfaceHover;
            Draw.FillRounded(g, r, 6, fill);
            g.SmoothingMode = smooth;
        }

        protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
        {
            var look = LookOf(e.Item);
            var mi = e.Item as ToolStripMenuItem;
            var r = e.ImageRectangle;
            if (r.Width <= 0) return;
            Color c = !e.Item.Enabled ? Theme.Blend(_t.Muted, _t.Surface, 0.4) : look != null && look.Danger ? _t.Danger : _t.TextSecondary;
            if (mi != null && mi.Checked && (look == null || look.Icon.Length == 0))
            {
                Icons.Paint(e.Graphics, Icons.Check, r, _t.Accent);
                return;
            }
            if (look != null && look.Icon.Length > 0) Icons.Paint(e.Graphics, look.Icon, r, mi != null && mi.Checked ? _t.Accent : c);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            var look = LookOf(e.Item);
            e.TextColor = !e.Item.Enabled ? Theme.Blend(_t.Muted, _t.Surface, 0.3)
                        : look != null && look.Danger ? Theme.Lighten(_t.Danger, _t.IsDark ? 0.12 : 0)
                        : _t.Text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (var pen = new Pen(_t.Divider)) e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            var r = e.ArrowRectangle;
            Icons.Paint(e.Graphics, Icons.Right, new Rectangle(r.X, r.Y + (r.Height - 12) / 2, 12, 12), _t.Muted);
        }
    }
}
