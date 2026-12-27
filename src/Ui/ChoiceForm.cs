using System;
using System.Drawing;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // 3.3.3: a question, as the redesign asks it: where it is asked, the
    // question itself, what it is about (apart from the text), what happens
    // (with **marked** words), and the buttons (left to right, the action
    // last). Icon: "" picks it from the buttons (a red one that deletes: the
    // bin; another red one: the warning; else a question, or a note when
    // there is one button only).
    public sealed class ChoiceSpec
    {
        public string Context = "";
        public string Title = "";
        public string ObjectName = "";
        public string ObjectIcon = "";
        // 3.5.2: what it is about, drawn by the one asking (a reaction with its
        // picture), in place of the icon and the name; its height at 100%.
        public Control ObjectView;
        public int ObjectViewHeight = 64;
        public string Message = "";
        public string[] Buttons = new string[0];
        public ButtonRole[] Roles;
        public string[] ButtonIcons;
        public string TextValue;
        public string Placeholder;
        public string Icon = "";
        // What Esc does, said under the question (null: said only when it is
        // sure: "Esc cancela" with a Cancelar, "Esc fecha" with one button).
        public string EscHint;
    }

    // A small question in the app's own chrome: a line of text, up to three
    // buttons and, when asked, a name to type. Used where a wrong click would
    // cost a recording, so the wording carries the consequence.
    public class ChoiceForm : ChromeForm
    {
        public int Choice = -1;          // index of the button pressed, -1 = dismissed
        public string Value = "";        // what was typed, when there is a field
        private TextField _field;

        public ChoiceForm(Theme theme, Settings settings, string title, string message,
                          string[] buttons, ButtonRole[] roles, string textValue, string placeholder)
            : this(theme, settings, new ChoiceSpec { Title = title, Message = message, Buttons = buttons, Roles = roles, TextValue = textValue, Placeholder = placeholder })
        {
        }

        public ChoiceForm(Theme theme, Settings settings, ChoiceSpec spec)
        {
            Frosted = true;       // 3.4.4: a calm surface under its text
            SmokesOwner = true;   // and the window behind goes dim meanwhile
            var buttons = spec.Buttons ?? new string[0];
            var roles = spec.Roles;
            Text = spec.Title ?? "";
            Bar.Title = "MacroTouch";
            Bar.Subtitle = spec.Context ?? "";
            Bar.ShowMinimize = false;
            Bar.ShowAppDot = true;
            ShowInTaskbar = false;
            TopMost = !QuietForTests;    // it can be raised by a hotkey with a game in front
            KeyPreview = true;

            // Pixels at 100% go through Px(); what is measured (the button
            // captions, the wrapped question) already comes in the screen's
            // pixels. At 125% or 150% the text grew and the boxes did not.
            int pad = Px(18);
            int primary = buttons.Length - 1;   // the rightmost button is the "yes"
            bool danger = false;
            string deleting = null;
            for (int i = 0; i < buttons.Length; i++)
            {
                var role = roles != null && i < roles.Length ? roles[i] : ButtonRole.Neutral;
                if (role != ButtonRole.Danger && role != ButtonRole.DangerOutline) continue;
                danger = true;
                if (deleting == null && Deletes(buttons[i])) deleting = buttons[i];
            }
            string icon = !string.IsNullOrEmpty(spec.Icon) ? spec.Icon
                        : danger ? (deleting != null ? Icons.Trash : Icons.Warning)
                        : buttons.Length <= 1 ? Icons.Info : Icons.Help;
            // Wide enough for its buttons: IconButton keeps room for an icon
            // and a hint either way, so each needs more than its text.
            var widths = new int[buttons.Length];
            int total = Px(8) * Math.Max(0, buttons.Length - 1);
            for (int i = 0; i < buttons.Length; i++)
            {
                bool hasIcon = spec.ButtonIcons != null && i < spec.ButtonIcons.Length && !string.IsNullOrEmpty(spec.ButtonIcons[i]);
                widths[i] = Math.Max(Px(96), Draw.MeasureText(buttons[i], Fonts.Control, 0f).Width + Px(62) + (hasIcon ? Px(20) : 0));
                total += widths[i];
            }
            // Esc answers -1: a question with no Cancelar leaves it to its caller
            // (one picks a side with it), so nothing is promised there.
            bool hasCancel = Array.Exists(buttons, delegate(string b) { return b == "Cancelar"; });
            string esc = spec.EscHint ?? (hasCancel ? "Esc cancela" : buttons.Length == 1 ? "Esc fecha" : "");
            int escW = esc.Length == 0 ? 0 : Draw.MeasureText(esc, Fonts.Small, 0f).Width + Px(16);
            int W = Math.Max(Px(460), total + pad * 2 + escW);
            int iconS = Px(40), textX = pad + iconS + Px(14), textW = W - textX - pad;
            int y = Bar.Height + Px(16);

            var badge = new IconBadge { Icon = icon, Danger = danger, Bounds = new Rectangle(pad, y, iconS, iconS) };
            Controls.Add(badge);
            // The question, as the title.
            int headH = Math.Max(Px(22), Draw.MeasureWrappedHeight(spec.Title ?? "", Fonts.Heading, textW) + Px(2));
            var head = Kit.Text(this, spec.Title ?? "", Fonts.Heading, textX, y, textW, headH, ContentAlignment.TopLeft);
            head.Wrap = true;
            y += headH + Px(6);
            // What it is about, apart.
            if (spec.ObjectView != null)
            {
                Controls.Add(spec.ObjectView);
                spec.ObjectView.Bounds = new Rectangle(textX, y, textW, Px(spec.ObjectViewHeight));
                y += spec.ObjectView.Height + Px(10);
            }
            else if (!string.IsNullOrEmpty(spec.ObjectName))
            {
                var chip = new ObjectChip { Icon = spec.ObjectIcon ?? "", Text = spec.ObjectName };
                Controls.Add(chip);
                int chipH = chip.HeightFor(textW);
                chip.Wrap = chipH > Px(30);   // a long name in two lines (it was cut with "…")
                chip.Bounds = new Rectangle(textX, y, Math.Min(textW, chip.NeedWidth), chipH);
                y += chipH + Px(10);
            }
            // What happens, and how to undo it. The question gets the height it
            // needs: a fixed one cut the text and left people reading half a
            // sentence before deciding.
            if (!string.IsNullOrEmpty(spec.Message))
            {
                var body = new RichLabel { Font = Fonts.Body, Secondary = true };
                Controls.Add(body);
                body.SetMarkup(spec.Message);
                int bodyH = body.HeightFor(textW);
                body.Bounds = new Rectangle(textX, y, textW, bodyH);
                y += bodyH + Px(4);
            }
            if (!string.IsNullOrEmpty(spec.TextValue))
            {
                y += Px(8);
                _field = new TextField { Location = new Point(textX, y), Size = new Size(textW, Px(32)), Placeholder = spec.Placeholder ?? "" };
                _field.Text = spec.TextValue;
                Controls.Add(_field);
                _field.Accepted += delegate { Pick(primary); };
                _field.Cancelled += delegate { Pick(-1); };
                y += Px(32);
            }
            y = Math.Max(y, badge.Bottom) + Px(20);
            if (esc.Length > 0) Kit.Muted(this, esc, Fonts.Small, pad, y, escW, Px(34), ContentAlignment.MiddleLeft);
            // Left to right, as they are read and as Tab goes (they were made
            // right to left, so Tab walked the row backwards). Same places:
            // the row still ends at the right margin.
            int x = W - pad - total;
            IconButton safe = null;
            for (int i = 0; i < buttons.Length; i++)
            {
                int idx = i;
                var role = roles != null && i < roles.Length ? roles[i] : ButtonRole.Neutral;
                var b = new IconButton
                {
                    Caption = buttons[i],
                    Role = role,
                    Icon = spec.ButtonIcons != null && i < spec.ButtonIcons.Length ? spec.ButtonIcons[i] ?? "" : "",
                    CaptionFont = Fonts.Control,
                    Middle = true,
                    Location = new Point(x, y),
                    Size = new Size(widths[i], Px(34))
                };
                b.Click += delegate { Pick(idx); };
                Controls.Add(b);
                if (safe == null && role != ButtonRole.Danger && role != ButtonRole.DangerOutline) safe = b;
                x += widths[i] + Px(8);
            }
            // With no name to type, the box opens on the first button that is
            // no danger: Cancelar, Voltar, Trocar a tecla. It opened on the
            // rightmost, and an Enter or a Space confirmed "Regravar por cima",
            // "Ajustar e rodar" or "Usar mesmo assim" unread.
            if (_field == null && safe != null) ActiveControl = safe;
            ClientSize = new Size(W, y + Px(34) + pad);
            ApplyChrome(theme, settings);
            FadeInOnShow();
            Shown += delegate { if (_field != null) _field.SelectAllAndFocus(); };
        }

        // A button that deletes or sends away (its question gets the bin).
        private static bool Deletes(string caption)
        {
            if (string.IsNullOrEmpty(caption)) return false;
            string c = caption.ToLowerInvariant();
            return c.Contains("lixeira") || c.Contains("remover") || c.Contains("apagar") || c.Contains("esvaziar");
        }

        private int Px(int v) { return LogicalToDeviceUnits(v); }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // A test's question is answered by the test: it never shows.
            if (QuietForTests) Native.TrySetCloaked(Handle, true);
        }

        private void Pick(int i)
        {
            Choice = i;
            Value = _field != null ? _field.Text : "";
            DialogResult = i >= 0 ? DialogResult.OK : DialogResult.Cancel;
            Close();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Pick(-1); e.Handled = true; }
            base.OnKeyDown(e);
        }

        // Centred over another window, kept on screen.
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
