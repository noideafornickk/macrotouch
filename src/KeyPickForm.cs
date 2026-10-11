using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.4: the box where the next key pressed is the key. It takes every key
    // (Tab and Enter too: games use them), each with the modifiers held down
    // before it; a modifier pressed and let go alone is the key itself. Esc
    // pressed twice cancels the window.
    internal sealed class KeyCaptureBox : ThemedControl
    {
        public int Vk, Scan;
        public readonly List<int[]> Mods = new List<int[]>();   // vk, scan of each modifier held, in the order pressed
        public bool Has { get { return Vk != 0; } }
        public bool Refused;
        public bool ModifiersToo = true;   // false: only the key (Trocar)
        public event EventHandler Captured;
        public event EventHandler CancelAsked;

        private readonly List<int[]> _held = new List<int[]>();
        private int _alone, _aloneScan;

        public KeyCaptureBox()
        {
            TabStop = true;
            Size = new Size(300, 60);
            Cursor = Cursors.Hand;
        }

        protected override bool IsInputKey(Keys keyData) { return true; }

        // Shift, Ctrl and Alt come as one key code for both sides; the scan
        // code tells which, as the keyboard hook reports it when recording.
        internal static int Sided(int vk, int scan)
        {
            switch (vk)
            {
                case KeyNames.VK_SHIFT: return scan == 0x36 || scan == 0x136 ? KeyNames.VK_RSHIFT : KeyNames.VK_LSHIFT;
                case KeyNames.VK_CONTROL: return (scan & 0x100) != 0 ? KeyNames.VK_RCONTROL : KeyNames.VK_LCONTROL;
                case KeyNames.VK_MENU: return (scan & 0x100) != 0 ? KeyNames.VK_RMENU : KeyNames.VK_LMENU;
            }
            return vk;
        }

        protected override void WndProc(ref Message m)
        {
            int msg = m.Msg;
            if (msg == 0x0100 || msg == 0x0101 || msg == 0x0104 || msg == 0x0105)
            {
                long lp = (long)m.LParam;
                int scan = (int)((lp >> 16) & 0xFF) | (((lp >> 24) & 1) != 0 ? 0x100 : 0);
                int vk = Sided((int)(long)m.WParam, scan);
                bool down = msg == 0x0100 || msg == 0x0104;
                bool repeat = (lp & 0x40000000L) != 0;
                if (down && !repeat) OnKey(vk, scan);
                else if (!down) OnKeyReleased(vk, scan);
                m.Result = IntPtr.Zero;
                return;   // every key is the box's: nothing else acts on it
            }
            base.WndProc(ref m);
        }

        internal void OnKey(int vk, int scan)
        {
            if (KeyNames.IsModifier(vk))
            {
                if (!_held.Exists(delegate(int[] k) { return k[0] == vk; })) _held.Add(new[] { vk, scan });
                _alone = vk;
                _aloneScan = scan;
                return;
            }
            _alone = 0;
            if (vk == KeyNames.VK_ESCAPE && Vk == KeyNames.VK_ESCAPE && Mods.Count == 0)
            {
                if (CancelAsked != null) CancelAsked(this, EventArgs.Empty);
                return;
            }
            Take(vk, scan, ModifiersToo ? _held : new List<int[]>());
        }

        internal void OnKeyReleased(int vk, int scan)
        {
            if (!KeyNames.IsModifier(vk)) return;
            if (_alone == vk) { _alone = 0; Take(vk, _aloneScan, new List<int[]>()); }
            _held.RemoveAll(delegate(int[] k) { return k[0] == vk; });
        }

        private void Take(int vk, int scan, List<int[]> mods)
        {
            Vk = vk;
            Scan = scan != 0 ? scan : KeyNames.ScanOf(vk);
            Mods.Clear();
            foreach (var k in mods) Mods.Add(new[] { k[0], k[1] });
            Invalidate();
            if (Captured != null) Captured(this, EventArgs.Empty);
        }

        public uint ModFlags
        {
            get
            {
                uint f = 0;
                foreach (var k in Mods)
                {
                    if (KeyNames.IsShift(k[0])) f |= Native.MOD_SHIFT;
                    else if (KeyNames.IsControl(k[0])) f |= Native.MOD_CONTROL;
                    else if (KeyNames.IsAlt(k[0])) f |= Native.MOD_ALT;
                    else if (KeyNames.IsWindows(k[0])) f |= Native.MOD_WIN;
                }
                return f;
            }
        }

        // "Shift + 6", as the keys read.
        public string Combo
        {
            get
            {
                if (!Has) return "";
                var parts = new List<string>();
                foreach (var k in Mods) parts.Add(KeyNames.Name(k[0], k[1]));
                parts.Add(KeyNames.Name(Vk, Scan));
                return string.Join(" + ", parts.ToArray());
            }
        }

        protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }
        protected override void OnLostFocus(EventArgs e) { _held.Clear(); _alone = 0; base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            float u = Dp.U(this);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Draw.FillRounded(g, r, Dp.Of(this, 8), T.Input);
            if (Refused)
                using (var p = new Pen(T.Danger, 1.2f * u) { DashStyle = DashStyle.Dash })
                using (var path = Draw.Rounded(r, Dp.Of(this, 8))) g.DrawPath(p, path);
            else Draw.StrokeRounded(g, r, Dp.Of(this, 8), Focused ? T.Accent : T.Border, 1f);
            if (!Has)
            {
                Draw.Text(g, Focused ? "Aperte a tecla agora" : "Clique aqui e aperte a tecla", Fonts.Body, T.Muted, r, ContentAlignment.MiddleCenter);
                return;
            }
            // The caps, centred, joined by "+".
            var names = new List<string>();
            foreach (var k in Mods) names.Add(KeyNames.Name(k[0], k[1]));
            names.Add(KeyNames.Name(Vk, Scan));
            int plus = Draw.MeasureText("+", Fonts.Body, 0f).Width + Dp.Of(this, 10);
            int total = 0;
            foreach (var n in names) total += KeyLook.CapWidth(n, Fonts.Control, u);
            total += plus * (names.Count - 1);
            int x = (Width - total) / 2, cy = Height / 2;
            for (int i = 0; i < names.Count; i++)
            {
                if (i > 0)
                {
                    Draw.Text(g, "+", Fonts.Body, T.Muted, new Rectangle(x, cy - Dp.Of(this, 10), plus, Dp.Of(this, 20)), ContentAlignment.MiddleCenter);
                    x += plus;
                }
                var cap = KeyLook.Cap(g, names[i], Fonts.Control, T, x, cy, u, Refused ? T.Danger : (Color?)null);
                x = cap.Right;
            }
        }
    }

    // "Adicionar tecla" and "Trocar a tecla".
    internal sealed class KeyPickForm : ChromeForm
    {
        public readonly KeyCaptureBox Box = new KeyCaptureBox();
        public bool Hold;
        public int HoldMs = 1000;
        private readonly bool _change;
        private readonly Func<int, uint, string> _appKeyRole;
        private readonly TextLabel _why;
        private readonly Segmented _mode;
        private readonly Stepper _ms;
        private readonly IconButton _ok;

        private int Px(int v) { return LogicalToDeviceUnits(v); }

        public KeyPickForm(Theme theme, Settings settings, string title, string subtitle, bool change, Func<int, uint, string> appKeyRole)
        {
            Frosted = true;       // 3.4.4: a calm surface under its text
            SmokesOwner = true;   // and the window behind goes dim meanwhile
            _change = change;
            _appKeyRole = appKeyRole;
            Text = title;
            Bar.Title = "MacroTouch";
            Bar.Subtitle = "Passos";
            Bar.ShowMinimize = false;
            Bar.ShowAppDot = true;
            ShowInTaskbar = false;
            TopMost = !QuietForTests;
            KeyPreview = true;

            int pad = Px(18), W = Px(380), inner = W - pad * 2;
            int y = Bar.Height + Px(14);
            var icon = new IconView { Icon = Icons.Keyboard, Bounds = new Rectangle(pad, y + Px(3), Px(18), Px(18)) };
            Controls.Add(icon);
            int titleW = Draw.MeasureText(title, Fonts.Heading, 0f).Width + Px(4);
            Kit.Text(this, title, Fonts.Heading, pad + Px(26), y, titleW, Px(24), ContentAlignment.MiddleLeft);
            Kit.Muted(this, subtitle ?? "", Fonts.Small, pad + Px(30) + titleW, y, Math.Max(Px(40), inner - titleW - Px(30)), Px(24), ContentAlignment.MiddleLeft);
            y += Px(34);
            Box.ModifiersToo = !change;
            Box.Bounds = new Rectangle(pad, y, inner, Px(62));
            Controls.Add(Box);
            y += Px(68);
            _why = Kit.Muted(this, change ? "Qualquer tecla, menos as do app e a tecla Windows." : "Qualquer tecla, com Shift, Ctrl ou Alt se quiser. Menos as do app e a tecla Windows.",
                             Fonts.Small, pad, y, inner, Px(34), ContentAlignment.TopLeft);
            _why.Wrap = true;
            y += Px(38);
            if (!change)
            {
                _mode = new Segmented { Bounds = new Rectangle(pad, y, inner - Px(110), Px(30)), Stretch = true };
                _mode.SetItems("Tocar", "Segurar por (ms)");
                _mode.SelectedIndex = 0;
                Controls.Add(_mode);
                _ms = new Stepper { Bounds = new Rectangle(W - pad - Px(100), y, Px(100), Px(30)), Minimum = EditorForm.MinHoldMs, Maximum = Macro.MaxStepDurationMs, Increment = 100, Value = 1000 };
                _ms.Enabled = false;
                Controls.Add(_ms);
                _mode.SelectedIndexChanged += delegate { _ms.Enabled = _mode.SelectedIndex == 1; };
                y += Px(42);
            }
            y += Px(4);
            int bw = Px(112);
            var cancel = new IconButton { Caption = "Cancelar", CaptionFont = Fonts.Control, Bounds = new Rectangle(W - pad - bw * 2 - Px(8), y, bw, Px(34)) };
            // 3.5.2: as wide as its words, and never over Cancelar (a box of
            // 150 px covered the start of the button); on two lines when the
            // room before the button is shorter than them.
            int escW = Math.Min(Draw.MeasureText("Esc duas vezes cancela", Fonts.Small, 0f).Width + Px(4), cancel.Left - Px(8) - pad);
            var esc = Kit.Muted(this, "Esc duas vezes cancela", Fonts.Small, pad, y, Math.Max(Px(20), escW), Px(34), ContentAlignment.MiddleLeft);
            esc.Wrap = true;
            _ok = new IconButton { Caption = change ? "Trocar" : "Adicionar", Icon = change ? "" : Icons.Plus, Role = ButtonRole.Accent, CaptionFont = Fonts.Control,
                                   Bounds = new Rectangle(W - pad - bw, y, bw, Px(34)), Enabled = false };
            Controls.Add(cancel);
            Controls.Add(_ok);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            _ok.Click += delegate { Accept(); };
            Box.Captured += delegate { Check(); };
            Box.CancelAsked += delegate { DialogResult = DialogResult.Cancel; Close(); };
            ClientSize = new Size(W, y + Px(34) + pad);
            ApplyChrome(theme, settings);
            FadeInOnShow();
            ActiveControl = Box;
            Shown += delegate { Box.Focus(); };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (QuietForTests) Native.TrySetCloaked(Handle, true);
        }

        // Why the key pressed cannot go into a macro (null: it can).
        internal string Refusal()
        {
            if (!Box.Has) return null;
            string combo = Box.Combo;
            uint mods = Box.ModFlags;
            if (KeyNames.IsWindows(Box.Vk) || (mods & Native.MOD_WIN) != 0) return "A tecla Windows não entra em macro.";
            string role = _appKeyRole == null ? null : _appKeyRole(Box.Vk, mods);
            if (role != null) return combo + " é " + role + " do MacroTouch: não entra em macro.";
            if (Recorder.IsSystemCombo(Box.Vk, mods)) return combo + " é do Windows: não entra em macro.";
            return null;
        }

        private void Check()
        {
            string why = Refusal();
            Box.Refused = why != null;
            Box.Invalidate();
            _why.Text = why ?? (Box.Mods.Count > 0
                ? "Entram " + (Box.Mods.Count + 1) + " passos: " + string.Join(" e ", ModNames()) + " seguram enquanto " + KeyNames.Name(Box.Vk, Box.Scan) + " é apertada."
                : KeyNames.Name(Box.Vk, Box.Scan) + (_change ? " no lugar da tecla de antes." : "."));
            _why.ForeColor = why != null ? Theme.Blend(T.Danger, T.Text, 0.15) : T.Muted;
            _ok.Enabled = Box.Has && why == null;
            // With a key that can go in, Enter confirms.
            if (_ok.Enabled) ActiveControl = _ok;
        }

        private string[] ModNames()
        {
            var list = new List<string>();
            foreach (var k in Box.Mods) list.Add(KeyNames.Name(k[0], k[1]));
            return list.ToArray();
        }

        private void Accept()
        {
            if (!Box.Has || Refusal() != null) return;
            Hold = _mode != null && _mode.SelectedIndex == 1;
            HoldMs = _ms != null ? _ms.Value : 1000;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape && !Box.Focused) { DialogResult = DialogResult.Cancel; Close(); e.Handled = true; }
            base.OnKeyDown(e);
        }

        public void PlaceOver(Form owner)
        {
            var wa = Screen.FromControl(owner).WorkingArea;
            int x = owner.Left + (owner.Width - Width) / 2, y = owner.Top + (owner.Height - Height) / 2;
            x = Math.Max(wa.Left, Math.Min(wa.Right - Width, x));
            y = Math.Max(wa.Top, Math.Min(wa.Bottom - Height, y));
            Location = new Point(x, y);
        }
    }
}
