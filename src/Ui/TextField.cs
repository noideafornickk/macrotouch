using System;
using System.Drawing;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // A single-line text box drawn by hand, like the rest of the kit. The
    // stock Windows one shows its own white rectangle inside a translucent
    // card and looks broken there.
    public class TextField : ThemedControl
    {
        private string _text = "";
        private int _caret;
        private int _anchor = -1;     // other end of the selection; -1 = none
        private int _scroll;          // first visible character
        private bool _mouseSelecting;
        private readonly Timer _blink = new Timer { Interval = 530 };
        private bool _caretOn = true;

        public int MaxLength = 60;
        public string Placeholder = "";
        public event EventHandler Accepted;
        public event EventHandler Cancelled;

        public TextField()
        {
            SetStyle(ControlStyles.Selectable, true);
            Size = new Size(200, 32);
            TabStop = true;
            Cursor = Cursors.IBeam;
            _blink.Tick += delegate { _caretOn = !_caretOn; if (Focused) Invalidate(); };
        }

        public override string Text
        {
            get { return _text; }
            set
            {
                _text = value ?? "";
                if (_text.Length > MaxLength) _text = _text.Substring(0, MaxLength);
                _caret = _text.Length;
                _anchor = -1;
                _scroll = 0;
                Invalidate();
            }
        }

        public void SelectAllAndFocus()
        {
            Focus();
            _anchor = 0;
            _caret = _text.Length;
            _caretOn = true;
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e) { _caretOn = true; _blink.Start(); Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { _mouseSelecting = false; Capture = false; _blink.Stop(); Invalidate(); base.OnLostFocus(e); }

        private bool HasSelection { get { return _anchor >= 0 && _anchor != _caret; } }
        private int SelectionStart { get { return Math.Min(_anchor, _caret); } }
        private int SelectionLength { get { return HasSelection ? Math.Abs(_anchor - _caret) : 0; } }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) { base.OnMouseDown(e); return; }
            Focus();
            int at = CaretFromX(e.X);
            if ((ModifierKeys & Keys.Shift) != 0)
            {
                if (_anchor < 0) _anchor = _caret;
            }
            else _anchor = at;
            _caret = at;
            _mouseSelecting = true;
            Capture = true;
            _caretOn = true;
            Invalidate();
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_mouseSelecting)
            {
                _caret = CaretFromX(e.X);
                _caretOn = true;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _mouseSelecting = false;
                Capture = false;
                if (!HasSelection) _anchor = -1;
            }
            base.OnMouseUp(e);
        }

        // The mouse taken away mid-selection without the focus going (a
        // window that takes the mouse only): no release comes.
        protected override void OnMouseCaptureChanged(EventArgs e) { _mouseSelecting = false; base.OnMouseCaptureChanged(e); }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) SelectAllAndFocus();
            base.OnMouseDoubleClick(e);
        }

        private int CaretFromX(int x)
        {
            int left = 10;
            for (int i = _scroll; i <= _text.Length; i++)
            {
                int w = Draw.MeasureText(_text.Substring(_scroll, i - _scroll), Font, 0f).Width;
                if (left + w >= x) return i;
            }
            return _text.Length;
        }

        protected override bool IsInputKey(Keys k)
        {
            switch (k & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Home: case Keys.End:
                case Keys.Delete: case Keys.Back: case Keys.Enter: case Keys.Escape:
                    return true;
            }
            return base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Control && !e.Alt)
            {
                if (e.KeyCode == Keys.A)
                {
                    _anchor = 0; _caret = _text.Length;
                    e.Handled = e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.C)
                {
                    CopySelection();
                    e.Handled = e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.X)
                {
                    CopySelection();
                    DeleteSelection();
                    e.Handled = e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.V)
                {
                    PasteClipboard();
                    e.Handled = e.SuppressKeyPress = true;
                }
                if (e.Handled)
                {
                    _caretOn = true;
                    Invalidate();
                    return;
                }
            }

            switch (e.KeyCode)
            {
                case Keys.Left:
                    if (!e.Shift && HasSelection) MoveCaret(SelectionStart, false);
                    else MoveCaret(Math.Max(0, _caret - 1), e.Shift);
                    break;
                case Keys.Right:
                    if (!e.Shift && HasSelection) MoveCaret(SelectionStart + SelectionLength, false);
                    else MoveCaret(Math.Min(_text.Length, _caret + 1), e.Shift);
                    break;
                case Keys.Home: MoveCaret(0, e.Shift); break;
                case Keys.End: MoveCaret(_text.Length, e.Shift); break;
                // A press of the mouse still held leaves an anchor at the
                // caret: with the text shorter, that anchor pointed past its
                // end, and the next key threw (WinForms' error box).
                case Keys.Back:
                    if (!DeleteSelection() && _caret > 0) { _text = _text.Remove(_caret - 1, 1); _caret--; _anchor = -1; OnChanged(); }
                    break;
                case Keys.Delete:
                    if (!DeleteSelection() && _caret < _text.Length) { _text = _text.Remove(_caret, 1); _anchor = -1; OnChanged(); }
                    break;
                case Keys.Enter:
                    if (Accepted != null) Accepted(this, EventArgs.Empty);
                    break;
                case Keys.Escape:
                    if (Cancelled != null) Cancelled(this, EventArgs.Empty);
                    break;
                default:
                    base.OnKeyDown(e);
                    return;
            }
            e.Handled = true;
            _caretOn = true;
            Invalidate();
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (!char.IsControl(e.KeyChar)) InsertText(e.KeyChar.ToString());
            e.Handled = true;
            base.OnKeyPress(e);
        }

        private void MoveCaret(int to, bool extend)
        {
            if (extend) { if (_anchor < 0) _anchor = _caret; }
            else _anchor = -1;
            _caret = Math.Max(0, Math.Min(_text.Length, to));
            if (!HasSelection && extend) _anchor = -1;
        }

        private bool DeleteSelection()
        {
            if (!HasSelection) return false;
            int start = SelectionStart, length = SelectionLength;
            _text = _text.Remove(start, length);
            _caret = start;
            _anchor = -1;
            OnChanged();
            return true;
        }

        private void InsertText(string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            // This is a single-line field. Preserve words from a multi-line
            // clipboard without allowing line breaks into names.
            value = value.Replace("\r", "").Replace("\n", " ");
            int start = HasSelection ? SelectionStart : _caret;
            int remove = SelectionLength;
            int room = Math.Max(0, MaxLength - (_text.Length - remove));
            if (value.Length > room) value = value.Substring(0, room);
            if (remove == 0 && value.Length == 0) return;
            _text = _text.Remove(start, remove).Insert(start, value);
            _caret = start + value.Length;
            _anchor = -1;
            OnChanged();
            _caretOn = true;
            Invalidate();
        }

        private void CopySelection()
        {
            if (!HasSelection) return;
            try { Clipboard.SetText(_text.Substring(SelectionStart, SelectionLength)); }
            catch { }
        }

        private void PasteClipboard()
        {
            try { if (Clipboard.ContainsText()) InsertText(Clipboard.GetText()); }
            catch { }
        }

        private void OnChanged()
        {
            OnTextChanged(EventArgs.Empty);
        }

        // Keeps the caret in view on a name longer than the field.
        private void FitScroll()
        {
            int inner = Width - 20;
            if (_caret < _scroll) _scroll = _caret;
            while (_scroll < _caret &&
                   Draw.MeasureText(_text.Substring(_scroll, _caret - _scroll), Font, 0f).Width > inner)
                _scroll++;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            FitScroll();
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, r, 8, T.Input);
            Draw.StrokeRounded(g, r, 8, Focused ? T.Accent : (Hover ? Theme.Blend(T.Border, T.Text, 0.2) : T.Border), 1f);

            var shown = _text.Substring(Math.Min(_scroll, _text.Length));
            if (_text.Length == 0 && !Focused && Placeholder.Length > 0)
                Draw.Text(g, Placeholder, Font, T.Muted, new Rectangle(10, 0, Width - 20, Height), ContentAlignment.MiddleLeft);
            else
                Draw.Text(g, shown, Font, T.Text, new Rectangle(10, 0, Width - 20, Height), ContentAlignment.MiddleLeft);

            if (Focused && HasSelection)
            {
                int from = Math.Max(_scroll, SelectionStart);
                int to = Math.Max(from, Math.Min(_text.Length, SelectionStart + SelectionLength));
                int sx = 10 + Draw.MeasureText(_text.Substring(_scroll, from - _scroll), Font, 0f).Width;
                int ex = 10 + Draw.MeasureText(_text.Substring(_scroll, to - _scroll), Font, 0f).Width;
                var selected = Rectangle.Intersect(new Rectangle(sx, 6, Math.Max(1, ex - sx), Height - 12),
                                                   new Rectangle(10, 1, Width - 20, Height - 2));
                if (selected.Width > 0)
                {
                    using (var b = new SolidBrush(T.AccentFill)) g.FillRectangle(b, selected);
                    var state = g.Save();
                    try
                    {
                        g.SetClip(selected);
                        Draw.Text(g, shown, Font, T.AccentText, new Rectangle(10, 0, Width - 20, Height), ContentAlignment.MiddleLeft);
                    }
                    finally { g.Restore(state); }
                }
            }

            if (Focused && _caretOn)
            {
                int cx = 10 + Draw.MeasureText(_text.Substring(_scroll, Math.Max(0, _caret - _scroll)), Font, 0f).Width;
                using (var p = new Pen(T.Text)) g.DrawLine(p, cx, 8, cx, Height - 9);
            }
            base.OnPaint(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _blink.Dispose();
            base.Dispose(disposing);
        }
    }
}
