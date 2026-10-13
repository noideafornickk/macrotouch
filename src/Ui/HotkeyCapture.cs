using System;
using System.Drawing;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // Click it, press the key (with any modifiers), done. Backspace clears,
    // Escape keeps the current value. Owner-drawn like the rest of the kit,
    // so it never shows a Windows text box inside a themed card.
    public class HotkeyCapture : ThemedControl, ICutCheck
    {
        private Hotkey _value = new Hotkey();
        private bool _capturing;
        private bool _stay;          // a handler refused the key: no hand-over to the next field
        private OutsideClick _watch;

        // Called from ValueChanged when the key was refused (and put back):
        // the focus stays here instead of moving on to the next field.
        public void Stay() { _stay = true; }

        public event EventHandler ValueChanged;
        public bool EscapeCancels { get; set; }
        public bool DeleteClears { get; set; }
        public bool TabMovesFocus { get; set; }

        public HotkeyCapture()
        {
            SetStyle(ControlStyles.Selectable, true);
            Size = new Size(160, 32);
            Cursor = Cursors.Hand;
            TabStop = true;
            EscapeCancels = true;
            DeleteClears = true;
            TabMovesFocus = true;
        }

        public Hotkey Value
        {
            get { return _value; }
            set { _value = value ?? new Hotkey(); Invalidate(); }
        }

        // Focus alone must not arm the field. It used to, and with two fields
        // in a card the hand-off after a key landed on the other one, which
        // armed itself, captured, handed back, and looped forever.
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { StopCapture(); base.OnLostFocus(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) { base.OnMouseDown(e); return; }
            Focus();
            StartCapture();
            base.OnMouseDown(e);
        }

        // Reachable from the keyboard as well: Tab here, then Space or Enter.
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (!_capturing && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                if (!KeyRepeat) StartCapture();
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        public void StartCapture()
        {
            if (_capturing) return;
            _capturing = true;
            if (_watch == null) _watch = new OutsideClick(this);
            Application.AddMessageFilter(_watch);
            Invalidate();
        }

        private void StopCapture()
        {
            if (!_capturing) return;
            _capturing = false;
            if (_watch != null) Application.RemoveMessageFilter(_watch);
            Invalidate();
        }

        // A click anywhere else ends capture, so no field stays armed while
        // the user is working elsewhere in the dialog.
        private class OutsideClick : IMessageFilter
        {
            private readonly HotkeyCapture _owner;
            public OutsideClick(HotkeyCapture owner) { _owner = owner; }

            public bool PreFilterMessage(ref Message m)
            {
                const int WM_LBUTTONDOWN = 0x0201, WM_RBUTTONDOWN = 0x0204,
                          WM_MBUTTONDOWN = 0x0207, WM_NCLBUTTONDOWN = 0x00A1;
                if (m.Msg != WM_LBUTTONDOWN && m.Msg != WM_RBUTTONDOWN &&
                    m.Msg != WM_MBUTTONDOWN && m.Msg != WM_NCLBUTTONDOWN) return false;
                if (_owner.IsHandleCreated && !_owner.RectangleToScreen(_owner.ClientRectangle).Contains(MousePosition))
                    _owner.StopCapture();
                return false;   // only watching, never swallowing the click
            }
        }

        // Everything but Tab and Shift+Tab (when they move the focus) is a
        // candidate hotkey, including keys a dialog would otherwise eat
        // (Escape, Enter, arrows).
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            var code = keyData & Keys.KeyCode;
            var mods = keyData & Keys.Modifiers;
            if (!_capturing) return base.ProcessCmdKey(ref msg, keyData);
            // Tab and Shift+Tab move on, as everywhere: Shift+Tab, the way back,
            // became the key "Shift + Tab" and a question about a typing key.
            if (code == Keys.Tab && (mods == Keys.None || mods == Keys.Shift) && TabMovesFocus) return base.ProcessCmdKey(ref msg, keyData);
            // A repeat is a key that was already down before listening began
            // (Enter or Space held after arming the field): the new key is
            // one pressed now.
            if (!IsRepeat(ref msg)) CaptureKey(code, (mods & Keys.Control) != 0, (mods & Keys.Shift) != 0, (mods & Keys.Alt) != 0);
            return true;
        }

        // Print Screen never produces a key-down message; it only shows up on
        // the way back up.
        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (_capturing && e.KeyCode == Keys.Snapshot)
                CaptureKey(Keys.Snapshot, e.Control, e.Shift, e.Alt);
            base.OnKeyUp(e);
        }

        private void CaptureKey(Keys code, bool ctrl, bool shift, bool alt)
        {
            switch (code)
            {
                case Keys.ControlKey: case Keys.LControlKey: case Keys.RControlKey:
                case Keys.ShiftKey: case Keys.LShiftKey: case Keys.RShiftKey:
                case Keys.Menu: case Keys.LMenu: case Keys.RMenu:
                case Keys.LWin: case Keys.RWin:
                    return;   // wait for the real key
            }

            bool plain = !ctrl && !shift && !alt;
            if (plain && code == Keys.Escape && EscapeCancels) { StopCapture(); return; }

            if (plain && (code == Keys.Back || (code == Keys.Delete && DeleteClears)))
            {
                _value = new Hotkey();
                StopCapture();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
                return;
            }
            uint mods = 0;
            if (ctrl) mods |= Native.MOD_CONTROL;
            if (shift) mods |= Native.MOD_SHIFT;
            if (alt) mods |= Native.MOD_ALT;
            _value = new Hotkey(mods, code);

            StopCapture();
            _stay = false;
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            if (_stay) { _stay = false; return; }

            // Hand over to the next field so two keys can be set in a row.
            // It stops at the last one instead of wrapping, which is what
            // turned the hand-off into a loop.
            var next = NextCapture();
            if (next != null) { next.Focus(); next.StartCapture(); }
        }

        private HotkeyCapture NextCapture()
        {
            var parent = Parent;
            if (parent == null) return null;
            Control c = this;
            while ((c = parent.GetNextControl(c, true)) != null)
            {
                var hk = c as HotkeyCapture;
                if (hk != null) return hk;
            }
            return null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) StopCapture();
            base.Dispose(disposing);
        }

        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        public string CutReport()
        {
            string text = _capturing ? "Pressione a tecla..." : _value.Display();
            int need = Draw.MeasureText(text, _capturing ? Fonts.Body : Fonts.Control, 0f).Width, room = Width - Dp.Of(this, 12);
            return need > room ? "\"" + text + "\" precisa de " + need + " px, tem " + room : null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, r, 8, _capturing ? Theme.Blend(T.Input, T.Accent, 0.08) : T.Input);
            // Reached with Tab and not listening yet, it had no mark.
            Draw.StrokeRounded(g, r, 8, _capturing ? T.Accent
                                        : ShowsFocus ? Color.FromArgb(160, T.Accent)
                                        : (Hover ? Theme.Blend(T.Border, T.Text, 0.2) : T.Border), 1f);
            if (_capturing)
                Draw.Text(g, "Pressione a tecla...", Fonts.Body, T.Muted, r, ContentAlignment.MiddleCenter);
            else
            {
                // A field that takes no keys must not look like one that does.
                var tone = !Enabled ? Theme.Blend(T.Muted, T.Background, 0.45)
                                    : _value.IsBound ? T.Text : T.Muted;
                Draw.Text(g, _value.Display(), Fonts.Control, tone, r, ContentAlignment.MiddleCenter);
            }
            base.OnPaint(e);
        }
    }
}
