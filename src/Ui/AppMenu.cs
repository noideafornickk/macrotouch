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
            public string Sub = "";      // 3.6: what it means, under its words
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
        // `keys`: its shortcut, at the end of the row.
        public static ToolStripMenuItem Add(ContextMenuStrip menu, string text, string icon, Action act, bool enabled = true, bool danger = false, bool chosen = false, string keys = "")
        {
            var item = new ToolStripMenuItem(text)
            {
                Enabled = enabled,
                Tag = new Look { Icon = icon ?? "", Danger = danger },
                Padding = new Padding(2, 4, 2, 4),
                AccessibleName = text
            };
            if (chosen) { item.Checked = true; item.Font = Fonts.Control; }
            if (keys.Length > 0) { item.ShortcutKeyDisplayString = keys; item.ShowShortcutKeys = true; }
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

        // 3.6: a row that says what it means, in a second line.
        public static ToolStripMenuItem Explained(ContextMenuStrip menu, string text, string sub, string icon, Action act, bool enabled = true)
        {
            var item = Add(menu, text, icon, act, enabled);
            ((Look)item.Tag).Sub = sub ?? "";
            item.AccessibleDescription = sub;
            Size a = Draw.MeasureText(text, Fonts.Control, 0f), b = Draw.MeasureText(sub, Fonts.Small, 0f);
            int w = Math.Max(a.Width, b.Width) + 34 + 26;
            item.AutoSize = false;
            item.Size = new Size(w, a.Height + b.Height + 15);
            // Windows makes the menu as wide as the first line only.
            menu.MinimumSize = new Size(Math.Max(menu.MinimumSize.Width, w + menu.Padding.Horizontal + 2), 0);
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
            r.Y = (e.Item.Height - r.Height) / 2;   // on the words' line (Windows sets it lower)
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
            if (look != null && look.Sub.Length > 0)
            {
                var g = e.Graphics;
                int x = e.TextRectangle.X, w = e.Item.Width - x - 6, h = Draw.MeasureText(e.Item.Text, Fonts.Control, 0f).Height;
                var ink = e.Item.Enabled ? _t.Text : Theme.Blend(_t.Muted, _t.Surface, 0.3);
                Draw.Text(g, e.Item.Text, Fonts.Control, ink, new Rectangle(x, 6, w, h + 2), ContentAlignment.TopLeft);
                Draw.Text(g, look.Sub, Fonts.Small, e.Item.Enabled ? _t.Muted : ink, new Rectangle(x, 7 + h, w, e.Item.Height - 8 - h), ContentAlignment.TopLeft);
                return;
            }
            // The shortcut comes in its own call, with its own words.
            var mi = e.Item as ToolStripMenuItem;
            bool keys = mi != null && !string.IsNullOrEmpty(mi.ShortcutKeyDisplayString) && e.Text == mi.ShortcutKeyDisplayString;
            var tone = !e.Item.Enabled ? Theme.Blend(_t.Muted, _t.Surface, 0.3) : keys ? _t.Muted
                     : look != null && look.Danger ? _t.DangerInk : _t.Text;
            // 3.6: the app's own lettering, as in the rest of the window.
            var at = e.TextRectangle;
            Draw.Text(e.Graphics, e.Text.Replace("&&", "&"), e.TextFont, tone,
                      keys ? new Rectangle(at.X - 8, 0, at.Width + 8, e.Item.Height) : new Rectangle(at.X, 0, at.Width + 10, e.Item.Height),
                      keys ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft);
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
