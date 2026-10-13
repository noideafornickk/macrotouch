using System;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.5.20: the keyboard on the screen, chosen where a run is set up (the
    // Controle's Como rodar, the Fluxos page's): a switch for this kind of
    // run, what it lights, and the way to its size and place (Janela). The
    // switch is one of the Janela page's choices, not a copy: changed here,
    // it is changed there. Drawn as the blocks beside it (KvBlock).
    internal sealed class KeysOverlayChoice : Card, ICutCheck
    {
        public readonly ToggleSwitch Switch = new ToggleSwitch();
        public readonly LinkText Link = new LinkText { Text = "tamanho e lugar em Janela" };
        private string _title = "", _note = "";

        public KeysOverlayChoice()
        {
            InputStyle = true;
            Radius = 8;
            Size = new Size(316, 86);
            Controls.Add(Switch);
            Controls.Add(Link);
        }

        public string Title { get { return _title; } set { _title = value ?? ""; Switch.AccessibleName = _title; PerformLayout(); Invalidate(); } }
        public string Note { get { return _note; } set { _note = value ?? ""; PerformLayout(); Invalidate(); } }

        private int U(float v) { return (int)Math.Round(v * Dp.U(this)); }
        private int Pad { get { return U(10); } }
        private int TitleWidth(int width) { return Math.Max(U(40), width - Pad * 2 - U(40) - U(10)); }

        private int TitleHeight(int width)
        {
            return Math.Max(U(20), Draw.MeasureWrappedHeight(_title, Fonts.SemiValue, TitleWidth(width)) + U(2));
        }

        private int NoteHeight(int width)
        {
            return _note.Length == 0 ? 0 : Draw.MeasureWrappedHeight(_note, Fonts.Capsule, width - Pad * 2) + U(2);
        }

        public int PreferredHeightFor(int width)
        {
            int h = U(8) + TitleHeight(width);
            if (_note.Length > 0) h += U(2) + NoteHeight(width);
            return h + U(5) + Link.PreferredSize.Height + U(8);
        }

        public string CutReport()
        {
            int need = PreferredHeightFor(Width);
            return Height < need ? "bloco do teclado precisa de " + need + " px de altura, tem " + Height : null;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int th = TitleHeight(Width);
            Switch.Bounds = new Rectangle(Width - Pad - U(40), U(8), U(40), U(20));
            int y = U(8) + th + (_note.Length > 0 ? U(2) + NoteHeight(Width) : 0) + U(5);
            Link.Location = new Point(Pad, y);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            int th = TitleHeight(Width);
            // One line: beside the switch, on its middle; longer, from its top.
            bool one = th <= U(20);
            Draw.Text(g, _title, Fonts.SemiValue, T.Text, new Rectangle(Pad, U(8), TitleWidth(Width), th),
                      one ? ContentAlignment.MiddleLeft : ContentAlignment.TopLeft, 0f, !one);
            if (_note.Length > 0)
                Draw.Text(g, _note, Fonts.Capsule, T.Muted, new Rectangle(Pad, U(8) + th + U(2), Width - Pad * 2, NoteHeight(Width)), ContentAlignment.TopLeft, 0f, true);
        }
    }
}
