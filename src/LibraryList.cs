using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    internal partial class LibraryPage
    {
        // 3.6: what a row says of an item, besides its name.
        internal sealed class RowLook
        {
            public string Icon = "", Line = "";
            public string Brief = "";                       // the same in fewer words, where the line does not fit
            public string Aside = "";                       // on the right ("em 3 fluxos"; in the Lixeira, when)
            public string Tag = "";                         // a pill before it ("no Controle")
            public bool Warn;                               // the file cannot be read
            public IList<Bitmap> Pictures;                  // a flow's first screens (null: none, or not read yet)
            public int More;                                // how many it has besides those
        }

        // The items in groups, one chosen. Only what is in view is drawn; it
        // scrolls by rows, and the one that does not fit whole shows its top.
        internal class MacroList : ThemedControl
        {
            public IList<LibraryEntry> Entries = new List<LibraryEntry>();
            public string EmptyHead = "", EmptyText = "Nenhum macro salvo ainda.";
            public string Title = "Biblioteca";             // for a screen reader
            public Func<LibraryEntry, RowLook> LookOf;
            public Func<LibraryEntry, string> GroupOf;      // the heading an entry goes under (null: no headings)
            public event EventHandler SelectionChanged;
            public event EventHandler Activated;            // Enter or a double click on an item
            public event EventHandler RenameAsked;          // F2
            public event Action<Point> MenuAsked;           // the right button, or the menu key: where it opens

            // A row: an entry, or (Entry < 0) the heading of the group under it.
            private struct ListRow { public int Entry; public string Head; }
            private readonly List<ListRow> _rows = new List<ListRow>();
            private IList<LibraryEntry> _rowsOf;
            private int _rowsCount = -1;
            private int _sel = -1;
            private int _hover = -1;      // a row
            private int _scroll;          // the first row shown
            private bool _seen;           // on screen since it was filled from its top

            private int S(double v) { return (int)Math.Round(v * DeviceDpi / 96.0); }
            private int RowHeight { get { return S(55); } }
            private int HeadHeight { get { return S(30); } }

            public MacroList()
            {
                SetStyle(ControlStyles.Selectable, true);
                TabStop = true;
                AccessibleRole = AccessibleRole.List;
            }

            private List<ListRow> Rows
            {
                get
                {
                    if (ReferenceEquals(_rowsOf, Entries) && _rowsCount == Entries.Count) return _rows;
                    _rows.Clear();
                    _rowsOf = Entries;
                    _rowsCount = Entries.Count;
                    string head = null;
                    for (int i = 0; i < Entries.Count; i++)
                    {
                        string own = GroupOf == null ? null : GroupOf(Entries[i]);
                        if (own != null && own != head) _rows.Add(new ListRow { Entry = -1, Head = own });
                        head = own;
                        _rows.Add(new ListRow { Entry = i });
                    }
                    return _rows;
                }
            }

            public int SelectedIndex
            {
                get { return _sel; }
                set
                {
                    if (_sel == value) return;
                    _sel = value;
                    EnsureVisible();
                    Say();
                    Invalidate();
                    if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
                }
            }

            // Sets the selection without asking the page to fill again (it
            // is about to, with the whole new list). `top`: another list, seen
            // from its first row; otherwise it stays where it was scrolled to.
            public void SetSelection(int index, bool top)
            {
                _sel = index;
                if (top) { _scroll = 0; _seen = false; }
                Reload();
            }

            public void Reload()
            {
                _rowsOf = null;
                _hover = -1;
                EnsureVisible();
                Say();
                Invalidate();
            }

            // What is chosen, for a screen reader.
            private void Say()
            {
                var e = _sel >= 0 && _sel < Entries.Count ? Entries[_sel] : null;
                var look = e == null ? null : LookFor(e);
                AccessibleName = Title + (e == null ? "" : ": " + e.Name + ", " + look.Line + (look.Aside.Length > 0 ? ", " + look.Aside : "") + ", " + (_sel + 1) + " de " + Entries.Count);
                if (IsHandleCreated && Focused) AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
            }

            private RowLook LookFor(LibraryEntry e)
            {
                return LookOf != null ? LookOf(e) : new RowLook { Icon = e.IsFlow ? Icons.Flow : e.IsAutoClick ? Icons.Cursor : Icons.List, Line = e.Summary(), Warn = e.Broken };
            }

            // ---- the rows ----

            private int RowOf(int entry) { return entry < 0 ? -1 : Rows.FindIndex(r => r.Entry == entry); }
            private int HeightOf(int v) { return Rows[v].Entry < 0 ? HeadHeight : RowHeight; }

            // How many entries a page holds (PgUp/PgDn, a click on the track).
            private int PageSize { get { return Math.Max(1, Height / RowHeight); } }

            // The rows that fit whole from row 'from' down.
            private int FitFrom(int from)
            {
                int room = Height, n = 0;
                for (int v = Math.Max(0, from); v < Rows.Count; v++) { room -= HeightOf(v); if (room < 0) break; n++; }
                return Math.Max(1, n);
            }

            // The furthest first row: the list's last row whole at its foot.
            private int MaxScroll
            {
                get
                {
                    int room = Height, n = 0;
                    for (int v = Rows.Count - 1; v >= 0; v--) { room -= HeightOf(v); if (room < 0) break; n++; }
                    return Math.Max(0, Rows.Count - Math.Max(1, n));
                }
            }

            private void EnsureVisible()
            {
                int v = RowOf(_sel);
                if (v >= 0)
                {
                    // The first of a group comes with its heading.
                    if (v <= _scroll) _scroll = v > 0 && Rows[v - 1].Entry < 0 ? v - 1 : v;
                    else while (_scroll < v && v >= _scroll + FitFrom(_scroll)) _scroll++;
                }
                _scroll = Math.Max(0, Math.Min(MaxScroll, _scroll));
            }

            // (Filled before the page has its size, it is not scrolled for a
            // window it never had.)
            protected override void OnResize(EventArgs e) { base.OnResize(e); if (!_seen) _scroll = 0; EnsureVisible(); }

            // The row at a point (-1: none, or a heading).
            private int RowAt(Point p)
            {
                if (p.Y < 0 || p.Y >= Height || p.X < 0 || p.X >= Width) return -1;
                int y = 0;
                for (int v = _scroll; v < Rows.Count && y < Height; v++)
                {
                    int h = HeightOf(v);
                    if (p.Y < y + h) return Rows[v].Entry < 0 ? -1 : v;
                    y += h;
                }
                return -1;
            }

            private int TopOf(int v)
            {
                int y = 0;
                for (int i = _scroll; i < v; i++) y += HeightOf(i);
                return y;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (_dragging)
                {
                    var track = TrackRect;
                    int span = track.Height - ThumbRect.Height;
                    if (span > 0)
                        ScrollTo((int)Math.Round((e.Y - _dragOffset - track.Top) / (double)span * MaxScroll));
                    base.OnMouseMove(e);
                    return;
                }
                int h = OnBar(e.Location) ? -1 : RowAt(e.Location);
                if (h != _hover) { _hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
                base.OnMouseMove(e);
            }

            protected override void OnMouseLeave(EventArgs e) { _hover = -1; base.OnMouseLeave(e); }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                // The one under the pointer, before the focus comes: a name
                // being typed in the panel is saved then, and the list may
                // change its order.
                bool bar = e.Button == MouseButtons.Left && OnBar(e.Location);
                int v = bar ? -1 : RowAt(e.Location);
                string path = v < 0 ? null : Entries[Rows[v].Entry].Path;
                Focus();
                // The bar on the right is dragged like any scroll bar, and a
                // click on its track moves a page.
                if (bar)
                {
                    var thumb = ThumbRect;
                    if (e.Y >= thumb.Top && e.Y < thumb.Bottom)
                    {
                        _dragging = true;
                        _dragOffset = e.Y - thumb.Top;
                        Capture = true;
                    }
                    else ScrollTo(_scroll + (e.Y < thumb.Top ? -PageSize : PageSize));
                    base.OnMouseDown(e);
                    return;
                }
                int at = path == null ? -1 : IndexOf(path);
                if (at >= 0)
                {
                    SelectedIndex = at;
                    if (e.Button == MouseButtons.Left && e.Clicks == 2 && Activated != null) Activated(this, EventArgs.Empty);
                }
                base.OnMouseDown(e);
            }

            private int IndexOf(string path)
            {
                for (int i = 0; i < Entries.Count; i++) if (string.Equals(Entries[i].Path, path, StringComparison.OrdinalIgnoreCase)) return i;
                return -1;
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                if (_dragging) { _dragging = false; Capture = false; }
                int v = e.Button == MouseButtons.Right ? RowAt(e.Location) : -1;
                if (v >= 0 && Rows[v].Entry == _sel && MenuAsked != null) MenuAsked(e.Location);
                base.OnMouseUp(e);
            }

            // The mouse taken away in the middle of a drag (Alt+Tab, another
            // window): the release never comes here, and the list kept
            // scrolling with the pointer, no button pressed, until a click.
            protected override void OnMouseCaptureChanged(EventArgs e)
            {
                _dragging = false;
                base.OnMouseCaptureChanged(e);
            }

            private bool _dragging;
            private int _dragOffset;

            private bool Scrollable { get { return MaxScroll > 0; } }
            private Rectangle TrackRect { get { return new Rectangle(Width - S(4), S(2), S(4), Math.Max(1, Height - S(4))); } }
            private Rectangle ThumbRect
            {
                get
                {
                    var track = TrackRect;
                    // The share of the rows' height a page shows.
                    long total = 0;
                    for (int v = 0; v < Rows.Count; v++) total += HeightOf(v);
                    int thumbH = Math.Min(track.Height, Math.Max(S(24), (int)(track.Height * (long)Height / Math.Max(1L, total))));
                    int y = track.Top + (int)Math.Round((track.Height - thumbH) * (_scroll / (double)Math.Max(1, MaxScroll)));
                    return new Rectangle(track.X, y, track.Width, thumbH);
                }
            }

            // The bar is thin to look at; to hit, a little more counts.
            private bool OnBar(Point p) { return Scrollable && p.X >= Width - S(12) && p.X < Width; }

            private void ScrollTo(int value)
            {
                int v = Math.Max(0, Math.Min(MaxScroll, value));
                if (v == _scroll) return;
                _scroll = v;
                Invalidate();
            }

            private int _wheelRest;

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                ScrollTo(_scroll - Wheel.Notches(ref _wheelRest, e.Delta));
                var h = e as HandledMouseEventArgs;
                if (h != null) h.Handled = true;   // the page behind does not scroll too
                base.OnMouseWheel(e);
            }

            protected override bool IsInputKey(Keys k)
            {
                return k == Keys.Up || k == Keys.Down || k == Keys.Enter || base.IsInputKey(k);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                int n = Entries.Count, to = -1;
                if (e.KeyCode == Keys.Up) to = _sel - 1;
                else if (e.KeyCode == Keys.Down) to = _sel + 1;
                else if (e.KeyCode == Keys.Home) to = 0;
                else if (e.KeyCode == Keys.End) to = n - 1;
                else if (e.KeyCode == Keys.PageUp) to = Math.Max(0, _sel - PageSize);
                else if (e.KeyCode == Keys.PageDown) to = Math.Min(n - 1, Math.Max(0, _sel) + PageSize);
                if (to >= 0 && to < n && to != _sel) { SelectedIndex = to; e.Handled = true; }
                else if (_sel >= 0 && _sel < n)
                {
                    if (e.KeyCode == Keys.Enter && Activated != null) { if (!KeyRepeat) Activated(this, EventArgs.Empty); e.Handled = true; }
                    else if (e.KeyCode == Keys.F2 && RenameAsked != null) { RenameAsked(this, EventArgs.Empty); e.Handled = true; }
                    else if ((e.KeyCode == Keys.Apps || (e.KeyCode == Keys.F10 && e.Shift)) && MenuAsked != null)
                    { MenuAsked(new Point(S(60), Math.Min(Height, TopOf(RowOf(_sel)) + RowHeight))); e.Handled = true; }
                }
                base.OnKeyDown(e);
            }

            // ---- paint ----

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                _seen = true;
                if (Entries.Count == 0)
                {
                    int w = Math.Min(Width - S(32), S(380)), hh = EmptyHead.Length == 0 ? 0 : S(21) + S(4), th = Draw.MeasureWrappedHeight(EmptyText, Fonts.Body, w) + S(2);
                    int top = (Height - hh - th) / 2, x = (Width - w) / 2;
                    if (hh > 0) Draw.Text(g, EmptyHead, Fonts.Caption, T.Text, new Rectangle(x, top, w, S(21)), ContentAlignment.MiddleCenter);
                    Draw.Text(g, EmptyText, Fonts.Body, T.TextSecondary, new Rectangle(x, top + hh, w, th), ContentAlignment.TopCenter, 0f, true);
                    return;
                }
                int y = 0, width = Width - (Scrollable ? S(12) : 0);
                for (int v = _scroll; v < Rows.Count && y < Height; v++)
                {
                    var r = new Rectangle(0, y, width, HeightOf(v));
                    if (r.IntersectsWith(e.ClipRectangle))
                    {
                        if (Rows[v].Entry < 0) Draw.Text(g, Rows[v].Head, Fonts.SmallBold, T.TextSecondary, new Rectangle(S(10), y + S(8), width - S(20), S(16)), ContentAlignment.MiddleLeft);
                        else PaintEntry(g, r, Rows[v].Entry, v == _hover);
                    }
                    y += r.Height;
                }
                if (Scrollable)
                {
                    Draw.FillRounded(g, TrackRect, S(2), Color.FromArgb(70, T.Border));
                    Draw.FillRounded(g, ThumbRect, S(2), _dragging ? Theme.Blend(T.Border, T.Text, 0.35) : Theme.Blend(T.Border, T.Text, 0.15));
                }
                base.OnPaint(e);
            }

            private const int PicW = 66, PicH = 36, RestW = 40, PicGap = 4, NameLeast = 150;

            private void PaintEntry(Graphics g, Rectangle r, int i, bool over)
            {
                var entry = Entries[i];
                var look = LookFor(entry);
                var box = new Rectangle(r.X + 1, r.Y + 1, r.Width - 3, r.Height - S(2) - 1);
                int round = S(9);
                if (i == _sel)
                {
                    Draw.FillRounded(g, box, round, T.Picked);
                    // The keyboard's mark is the same line, thicker.
                    Draw.StrokeRounded(g, box, round, T.Accent, ShowsFocus ? 2.5f : 1.5f);
                }
                else if (over) Draw.FillRounded(g, box, round, T.SurfaceHover);
                int mid = box.Y + box.Height / 2;
                var sign = new Rectangle(box.X + S(9), mid - S(18), S(36), S(36));
                Draw.FillRounded(g, sign, round, look.Warn ? Theme.Blend(T.Surface, T.Warning, 0.12) : T.Ghost);
                Icons.Paint(g, look.Icon, Rectangle.Inflate(sign, -S(9), -S(9)), look.Warn ? T.WarningInk : T.AccentInk);
                int x = sign.Right + S(13), right = box.Right - S(13);
                if (look.Pictures != null && look.Pictures.Count > 0) right = PaintPictures(g, look, x, right, mid);
                else if (look.Aside.Length > 0)
                {
                    int w = Math.Min(Math.Max(S(20), right - x - S(NameLeast)), Draw.MeasureText(look.Aside, Fonts.Small, 0f).Width + S(2));
                    Draw.Text(g, look.Aside, Fonts.Small, T.Muted, new Rectangle(right - w, box.Y, w, box.Height), ContentAlignment.MiddleRight);
                    right -= w + S(12);
                }
                if (look.Tag.Length > 0)
                {
                    int w = Draw.MeasureText(look.Tag, Fonts.SmallBold, 0f).Width + S(16);
                    if (right - w - x >= S(NameLeast) - S(30))
                    {
                        var pill = new Rectangle(right - w, mid - S(10), w, S(20));
                        Draw.FillRounded(g, pill, S(6), T.Selected);
                        Draw.Text(g, look.Tag, Fonts.SmallBold, T.Text, pill, ContentAlignment.MiddleCenter);
                        right = pill.Left - S(12);
                    }
                }
                int room = Math.Max(S(20), right - x);
                Draw.Text(g, entry.Name, Fonts.Caption, T.Text, new Rectangle(x, mid - S(18), room, S(19)), ContentAlignment.MiddleLeft);
                string line = look.Brief.Length > 0 && Draw.MeasureText(look.Line, Fonts.Small, 0f).Width > room ? look.Brief : look.Line;
                Draw.Text(g, line, Fonts.Small, look.Warn ? T.WarningInk : T.Muted, new Rectangle(x, mid + S(1), room, S(17)), ContentAlignment.MiddleLeft);
            }

            // As many as leave the name its room, then how many more. Returns
            // where the words have to end.
            private int PaintPictures(Graphics g, RowLook look, int x, int right, int mid)
            {
                int all = look.Pictures.Count + look.More, n = look.Pictures.Count, wide = 0;
                for (; n > 0; n--)
                {
                    wide = n * S(PicW) + (n - 1) * S(PicGap) + (all > n ? S(PicGap + RestW) : 0);
                    if (right - x - wide - S(12) >= S(NameLeast)) break;
                }
                if (n == 0) return right;
                int at = right - wide;
                for (int i = 0; i < n; i++)
                {
                    g.DrawImage(look.Pictures[i], new Rectangle(at, mid - S(PicH) / 2, S(PicW), S(PicH)));
                    at += S(PicW + PicGap);
                }
                if (all > n)
                {
                    var rest = new Rectangle(at, mid - S(PicH) / 2, S(RestW), S(PicH));
                    Draw.FillRounded(g, rest, S(6), T.Ghost);
                    Draw.Text(g, "+" + (all - n), Fonts.SmallBold, T.TextSecondary, rest, ContentAlignment.MiddleCenter);
                }
                return right - wide - S(12);
            }
        }
    }
}
