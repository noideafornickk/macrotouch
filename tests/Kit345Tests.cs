using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.4.5 (27/09/2026): a choice that sends the focus elsewhere leaves it
    // there ("Rodar um macro" on a reaction's card closed its list of macros
    // as it opened, with the mouse only), the rows of a box's menu as wide as
    // the menu (the highlight under the mouse stopped half-way), and the name
    // "Macro" by the reaction's list of macros.
    internal static partial class RegressionTests
    {
        private static void RunKit345Tests()
        {
            Run("3.4.5 foco: clicar numa escolha que manda o foco para outro lugar deixa o foco lá (seletor, abas, lista, interruptor, número)", TestFocusStays345);
            Run("3.4.5 foco: um seletor que abre a lista de macros, clicado com o mouse, deixa a lista aberta", TestPickerStaysOpen345);
            Run("3.4.5 número: com um número digitado, o − e o + contam a partir dele", TestTypedNumber345);
            Run("3.4.5 menu: as linhas do menu de uma caixa de escolha vão até a borda, e o destaque do mouse também", TestMenuRows345);
            Run("3.4.5 reação: o título Macro ao lado da lista de macros, só quando ela aparece", TestMacroCaption345);
            Run("3.4.5 fotos: a reação com a lista de macros aberta (só com MT_FOTOS345)", TestPhotos345);
        }

        private const BindingFlags Hidden345 = BindingFlags.Instance | BindingFlags.NonPublic;

        // The mouse as Windows delivers it: pressed and let go at `at`, posted
        // and through the message loop (its filters included), as a real click.
        private static void Press345(Control c, Point at)
        {
            var lp = (IntPtr)((at.Y << 16) | (at.X & 0xFFFF));
            PostMessage(c.Handle, 0x0201 /* WM_LBUTTONDOWN */, (IntPtr)1, lp);
            PostMessage(c.Handle, 0x0202 /* WM_LBUTTONUP */, IntPtr.Zero, lp);
            PumpFor(60);
        }

        // Where option `i` of a selector is, from the cells its paint hit-tests with.
        private static Point CellCenter345(Segmented s, int i)
        {
            using (var b = new Bitmap(Math.Max(1, s.Width), Math.Max(1, s.Height))) s.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
            var cells = (Rectangle[])typeof(Segmented).GetField("_cells", Hidden345).GetValue(s);
            Assert(cells != null && cells.Length > i, "o seletor não tem a opção " + i + " desenhada");
            return Center345(cells[i]);
        }

        private static Point Center345(Rectangle r) { return new Point(r.Left + r.Width / 2, r.Top + r.Height / 2); }

        private static string FocusName345()
        {
            var f = FocusedNow();
            return f == null ? "nenhum" : f.GetType().Name;
        }

        // Each control of the kit that answers a click with a choice: when the
        // choice sends the focus elsewhere (the reaction's card opens the list
        // of macros and hands it the keyboard), the focus stays there. With
        // nothing sending it away, the control clicked takes it, as before.
        private static void TestFocusStays345()
        {
            ResetFormState();
            using (var form = new QuietForm { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual,
                                              Location = new Point(40, 40), ClientSize = new Size(640, 420) })
            {
                var start = new TextBox { Bounds = new Rectangle(420, 10, 180, 24) };
                var other = new TextBox { Bounds = new Rectangle(420, 50, 180, 24) };
                var seg = new Segmented { Location = new Point(10, 10) };
                seg.SetItems("Um", "Dois", "Três");
                seg.FitWidth();
                var tabs = new TabStrip { Bounds = new Rectangle(10, 60, 300, 30) };
                tabs.Items.AddRange(new[] { "Um", "Dois", "Três" });
                var nav = new NavList { Bounds = new Rectangle(10, 100, 200, 3 * 40) };
                nav.Add(Icons.Flow, "Um");
                nav.Add(Icons.Flow, "Dois");
                nav.Add(Icons.Flow, "Três");
                var toggle = new ToggleSwitch { Location = new Point(10, 240) };
                var stepper = new Stepper { Bounds = new Rectangle(10, 280, 120, 30), Minimum = 0, Maximum = 100, Increment = 1, Value = 10 };
                form.Controls.AddRange(new Control[] { start, other, seg, tabs, nav, toggle, stepper });
                form.Show();
                form.Activate();
                PumpFor(100);
                // The focus moves in this window at all (else nothing below would prove anything).
                other.Focus();
                PumpFor(20);
                Assert(other.Focused, "o foco não foi para a caixa de fora (a prova não valeria)");

                bool send = true;
                EventHandler away = delegate { if (send) other.Focus(); };
                seg.SelectedIndexChanged += away;
                tabs.SelectedIndexChanged += away;
                nav.SelectedIndexChanged += away;
                toggle.CheckedChanged += away;
                stepper.ValueChanged += away;

                var tabCells = (Rectangle[])typeof(TabStrip).GetMethod("Cells", Hidden345).Invoke(tabs, null);
                Func<int, Rectangle> navRow = delegate(int i) { return (Rectangle)typeof(NavList).GetMethod("RectOf", Hidden345).Invoke(nav, new object[] { i }); };
                int side = Dp.Of(stepper, 26);
                var minus = new Point(side / 2, stepper.Height / 2);
                var plus = new Point(stepper.Width - side / 2, stepper.Height / 2);

                // name, the click (the choice sent away, then the one kept), and whether each happened.
                Action<string, Action, Func<bool>, Action, Func<bool>, Control> check =
                    delegate(string name, Action clickAway, Func<bool> choseAway, Action clickKept, Func<bool> choseKept, Control control)
                    {
                        send = true;
                        start.Focus();
                        PumpFor(20);
                        clickAway();
                        Assert(choseAway(), name + ": o clique não fez a escolha");
                        Assert(other.Focused, name + ": a escolha mandou o foco para outro lugar e o clique o tomou de volta (foco em " + FocusName345() + ")");
                        send = false;
                        start.Focus();
                        PumpFor(20);
                        clickKept();
                        Assert(choseKept(), name + ": o segundo clique não fez a escolha");
                        Assert(control.Focused, name + ": com nada levando o foco, o clique não deu o foco a quem foi clicado (foco em " + FocusName345() + ")");
                    };
                check("seletor", delegate { Press345(seg, CellCenter345(seg, 1)); }, delegate { return seg.SelectedIndex == 1; },
                      delegate { Press345(seg, CellCenter345(seg, 2)); }, delegate { return seg.SelectedIndex == 2; }, seg);
                check("abas", delegate { Press345(tabs, Center345(tabCells[1])); }, delegate { return tabs.SelectedIndex == 1; },
                      delegate { Press345(tabs, Center345(tabCells[2])); }, delegate { return tabs.SelectedIndex == 2; }, tabs);
                check("lista", delegate { Press345(nav, Center345(navRow(1))); }, delegate { return nav.SelectedIndex == 1; },
                      delegate { Press345(nav, Center345(navRow(2))); }, delegate { return nav.SelectedIndex == 2; }, nav);
                // The switch chooses on the click, which WinForms raises on the way up
                // only over the window Windows finds under the point; a see-through
                // test window is not found, so the click is raised as WinForms does.
                check("interruptor", delegate { ClickControl(toggle); PumpFor(30); }, delegate { return toggle.Checked; },
                      delegate { ClickControl(toggle); PumpFor(30); }, delegate { return !toggle.Checked; }, toggle);
                check("número, +", delegate { Press345(stepper, plus); }, delegate { return stepper.Value == 11; },
                      delegate { Press345(stepper, minus); }, delegate { return stepper.Value == 10; }, stepper);
                check("número, −", delegate { Press345(stepper, minus); }, delegate { return stepper.Value == 9; },
                      delegate { Press345(stepper, plus); }, delegate { return stepper.Value == 10; }, stepper);
                form.Hide();
            }
        }

        // A number being typed counts first: 50 typed, then +, is 51. It was 50:
        // the + counted from the old number and the typing went back over it.
        private static void TestTypedNumber345()
        {
            ResetFormState();
            using (var form = new QuietForm { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual,
                                              Location = new Point(40, 40), ClientSize = new Size(300, 120) })
            {
                var stepper = new Stepper { Bounds = new Rectangle(10, 10, 120, 30), Minimum = 0, Maximum = 100, Increment = 1, Value = 10 };
                form.Controls.Add(stepper);
                form.Show();
                form.Activate();
                PumpFor(100);
                int side = Dp.Of(stepper, 26);
                var minus = new Point(side / 2, stepper.Height / 2);
                var plus = new Point(stepper.Width - side / 2, stepper.Height / 2);
                var middle = new Point(stepper.Width / 2, stepper.Height / 2);

                Press345(stepper, middle);   // the middle: a number to type
                var box = (TextBox)typeof(Stepper).GetField("_edit", Hidden345).GetValue(stepper);
                Assert(box != null && box.Visible && box.Focused, "o clique no meio do número não abriu a caixa para digitar");
                box.Text = "50";
                Press345(stepper, plus);
                Equal(51, stepper.Value, "com 50 digitado, o + não contou a partir do 50");
                Assert(!box.Visible, "a caixa de digitar ficou aberta depois do +");
                Assert(stepper.Focused, "depois do +, o foco não ficou no número (foco em " + FocusName345() + ")");
                // And −: 30 typed, then −, is 29.
                Press345(stepper, middle);
                Assert(box.Visible && box.Focused, "o segundo clique no meio do número não abriu a caixa para digitar");
                box.Text = "30";
                Press345(stepper, minus);
                Equal(29, stepper.Value, "com 30 digitado, o − não contou a partir do 30");
                Assert(!box.Visible && stepper.Focused, "depois do −, a caixa ficou aberta ou o foco saiu do número");
                // Enter still keeps the number, and Esc still throws it away.
                Press345(stepper, middle);
                box.Text = "70";
                Key(box, Keys.Enter, false);
                Equal(70, stepper.Value, "Enter não ficou com o número digitado");
                Press345(stepper, middle);
                box.Text = "5";
                Key(box, Keys.Escape, false);
                Equal(70, stepper.Value, "Esc não descartou o número digitado");
                form.Hide();
            }
        }

        // The mechanism behind "Rodar um macro": a selector whose choice opens
        // the floating list of macros, a list that closes when it loses the focus.
        private static void TestPickerStaysOpen345()
        {
            ResetFormState();
            using (var form = new QuietForm { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual,
                                              Location = new Point(40, 40), ClientSize = new Size(760, 520) })
            {
                var seg = new Segmented { Location = new Point(20, 20) };
                seg.SetItems("Clicar", "Rodar um macro", "Nada");
                seg.FitWidth();
                var picker = new MacroPicker();
                form.Controls.Add(seg);
                form.Controls.Add(picker);
                int opened = 0;
                seg.SelectedIndexChanged += delegate
                {
                    if (seg.SelectedIndex != 1) return;
                    opened++;
                    picker.Open(new List<LibraryEntry>(), "desktop", "", null, "Macro que a reação roda", new Point(740, 80), false, false);
                };
                form.Show();
                form.Activate();
                PumpFor(100);

                Press345(seg, CellCenter345(seg, 1));
                PumpFor(80);
                Equal(1, opened, "o clique em Rodar um macro não abriu a lista");
                Assert(picker.Visible && picker.ContainsFocus,
                       "a lista dos macros, aberta pelo clique do mouse, fechou na hora (aberta: " + picker.Visible + ", com o foco: " + picker.ContainsFocus + ")");
                // A click elsewhere still closes it, as a menu does.
                Press345(seg, CellCenter345(seg, 0));
                PumpFor(80);
                Assert(!picker.Visible, "um clique fora não fechou a lista dos macros");
                Equal(0, seg.SelectedIndex, "o clique fora não escolheu Clicar");
                // The keyboard, as before: → on the selector opens it, and it stays.
                seg.Focus();
                PumpFor(20);
                Key(seg, Keys.Right, false);
                PumpFor(80);
                Assert(picker.Visible && picker.ContainsFocus, "→ no seletor não deixou a lista dos macros aberta");
                Equal(2, opened, "→ no seletor não abriu a lista");
                picker.Close();
                form.Hide();
            }
        }

        // The first and last x of `color` (within 3 levels) along row y; -1: none.
        private static void Span345(Bitmap b, int y, Color color, out int left, out int right)
        {
            left = right = -1;
            for (int x = 0; x < b.Width; x++)
            {
                var c = b.GetPixel(x, y);
                if (Math.Abs(c.R - color.R) <= 3 && Math.Abs(c.G - color.G) <= 3 && Math.Abs(c.B - color.B) <= 3)
                {
                    if (left < 0) left = x;
                    right = x;
                }
            }
        }

        private static int Far345(Color a, Color b) { return Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B))); }

        // Where a row's text starts: its first pixel far from both the menu and the highlight.
        private static int TextLeft345(Bitmap b, Rectangle row, Theme t)
        {
            int left = -1;
            for (int y = Math.Max(0, row.Top); y < Math.Min(b.Height, row.Bottom); y++)
                for (int x = 2; x < b.Width - 2; x++)
                {
                    var c = b.GetPixel(x, y);
                    if (Far345(c, t.Surface) > 60 && Far345(c, t.SurfaceHover) > 60) { if (left < 0 || x < left) left = x; break; }
                }
            return left;
        }

        // The menu of a box: every row as wide as the menu, so the highlight
        // under the mouse goes to its edge, with the text where it was. A box
        // narrower than its options (the menu then as wide as they are) too.
        private static void TestMenuRows345()
        {
            ResetFormState();
            foreach (var name in new[] { "Escuro", "Claro" })
            {
                var theme = Theme.Preset(name);
                using (var host = new QuietForm { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                                                  Location = new Point(40, 40), ClientSize = new Size(520, 300), Opacity = 0 })
                {
                    var options = new[] { "(escolha o macro)", "Farm PC · Tela do PC", "Luta · BlueStacks" };
                    var narrow = new Dropdown { Location = new Point(10, 60), Size = new Size(90, 32) };
                    narrow.SetItems(options);
                    var wide = new Dropdown { Location = new Point(10, 10), Size = new Size(420, 32) };
                    wide.SetItems(options);
                    host.Controls.AddRange(new Control[] { wide, narrow });
                    wide.ApplyTheme(theme);
                    narrow.ApplyTheme(theme);
                    host.Show();
                    host.Activate();   // a box is clicked in the window in front
                    PumpFor(60);
                    int textLeftNarrow = -1;
                    foreach (var drop in new[] { narrow, wide })
                    {
                        string which = (drop == wide ? "caixa larga" : "caixa estreita") + ", tema " + name;
                        ClickControl(drop);
                        PumpFor(40);
                        var menu = (ContextMenuStrip)typeof(Dropdown).GetField("_menu", Hidden345).GetValue(drop);
                        Assert(menu != null && menu.Visible, "o menu não abriu (" + which + ")");
                        try
                        {
                            if (drop == wide) Assert(menu.Width >= drop.Width, "o menu ficou mais estreito que a caixa (" + which + ")");
                            else Assert(menu.Width > drop.Width, "o menu da caixa estreita não ficou do tamanho das opções (a prova não valeria)");
                            foreach (ToolStripItem it in menu.Items)
                                Assert(menu.Width - it.Bounds.Right <= Dp.Of(drop, 3),
                                       "a linha \"" + it.Text + "\" acaba em " + it.Bounds.Right + " num menu de " + menu.Width + " (" + which + ")");
                            // The highlight under the mouse, across the whole row.
                            menu.Items[1].Select();
                            PumpFor(10);
                            Assert(menu.Visible && menu.Items[1].Selected,
                                   "a linha 1 não ficou selecionada, e a foto não provaria nada (menu aberto: " + menu.Visible + ", selecionada: " + menu.Items[1].Selected + ", " + which + ")");
                            using (var shot = new Bitmap(menu.Width, menu.Height))
                            {
                                menu.DrawToBitmap(shot, new Rectangle(0, 0, menu.Width, menu.Height));
                                string diag = Environment.GetEnvironmentVariable("MT_TESTE_DIAG");
                                if (!string.IsNullOrEmpty(diag))
                                    shot.Save(Path.Combine(diag, "menu345-" + name + "-" + (drop == wide ? "larga" : "estreita") + ".png"), ImageFormat.Png);
                                // The app paints the selection in the theme's colour. This runner has
                                // no visual styles (the app turns them on first thing), and without
                                // them Windows paints it in its own colours, in the same place. What
                                // is checked is how far it goes.
                                var row = menu.Items[1].Bounds;
                                int midY = row.Top + row.Height / 2;
                                var hot = shot.GetPixel(Dp.Of(drop, 4), midY);
                                Assert(Far345(hot, theme.Surface) > 6, "a linha selecionada não ficou com cor de seleção: " + hot + " (" + which + ")");
                                int left, right;
                                Span345(shot, midY, hot, out left, out right);
                                Assert(left >= 0 && left <= Dp.Of(drop, 6) && right >= menu.Width - Dp.Of(drop, 6),
                                       "o destaque do mouse vai de " + left + " a " + right + " num menu de " + menu.Width + " (" + which + "; linha " + row
                                       + "; cor " + hot + "; no fim da linha " + shot.GetPixel(menu.Width - 5, midY) + ")");
                                var rest = menu.Items[2].Bounds;
                                Span345(shot, rest.Top + rest.Height / 2, hot, out left, out right);
                                Assert(left < 0, "a linha sem o mouse também ficou destacada, de " + left + " a " + right + " (" + which + ")");
                                // The text where it was: at the left, as in a menu its options size.
                                int textLeft = TextLeft345(shot, rest, theme);
                                Assert(textLeft > 0, "não achei o texto da linha (" + which + ")");
                                if (drop == narrow) textLeftNarrow = textLeft;
                                else Assert(Math.Abs(textLeft - textLeftNarrow) <= 1,
                                            "o texto saiu do lugar na linha larga: começa em " + textLeft + ", e numa linha do tamanho do texto em " + textLeftNarrow + " (" + which + ")");
                            }
                            // A row still chooses.
                            menu.Items[2].PerformClick();
                            PumpFor(20);
                            Equal(2, drop.SelectedIndex, "a linha clicada não escolheu (" + which + ")");
                        }
                        finally { menu.Close(); PumpFor(20); }
                    }
                    host.Hide();
                }
            }
        }

        // The reaction's list of macros has its name at the left, as Faz and
        // Depois have: in their column, at the list's height, whole, and only
        // while the list is there.
        private static void TestMacroCaption345()
        {
            ResetFormState();
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            var macros = new List<LibraryEntry> { new LibraryEntry { Name = "Farm PC", Path = Path.Combine(Settings.Dir, "Farm PC.json"), Target = "desktop", Steps = 3, AppName = "Jogo" } };
            using (var f = Quiet<ReactionForm>(delegate { return new ReactionForm(theme, settings, 1, new Reaction { Name = "Recompensa" }, macros, null, null); }))
            {
                f.Show();
                PumpFor(80);
                var cap = PageField<TextLabel>(f, "_capMacro");
                var list = PageField<Dropdown>(f, "_macro");
                var capDo = PageField<TextLabel>(f, "_capDo");
                var capThen = PageField<TextLabel>(f, "_capThen");
                var act = PageField<Segmented>(f, "_do");
                Assert(!OwnVisibleState(cap) && !OwnVisibleState(list), "com Faz = Clicar, o título Macro ou a lista apareceram");
                // "Rodar um macro" with the mouse, as a person chooses it.
                Press345(act, CellCenter345(act, 1));
                PumpFor(40);
                Assert(OwnVisibleState(list), "Rodar um macro, clicado com o mouse, não mostrou a lista dos macros");
                Assert(OwnVisibleState(cap), "a lista dos macros apareceu sem o título");
                Equal("Macro", cap.Text, "o título da lista não diz Macro");
                Equal(capDo.Left, cap.Left, "o título Macro não começa onde começam Faz e Depois");
                Equal(capDo.Width, cap.Width, "o título Macro não tem a largura dos outros títulos");
                Equal(capDo.Font, cap.Font, "o título Macro não tem a letra dos outros títulos");
                Equal(capDo.ForeColor, cap.ForeColor, "o título Macro não tem a cor dos outros títulos");
                Assert(Math.Abs((cap.Top + cap.Height / 2) - (list.Top + list.Height / 2)) <= 1,
                       "o título Macro não está na altura da lista (" + cap.Bounds + ", lista " + list.Bounds + ")");
                Assert(cap.Right <= list.Left, "o título Macro entra na lista (" + cap.Bounds + ", lista " + list.Bounds + ")");
                Assert(cap.Top >= act.Bottom && capThen.Top >= list.Bottom, "o título ou a lista cruzam Faz e Depois");
                Assert(Draw.MeasureText(cap.Text, cap.Font, 0f).Width <= cap.Width, "o título Macro não cabe");
                CheckLayout(f, "reação que roda um macro, com o título");
                // "Nada": the list goes, and its name with it.
                Press345(act, CellCenter345(act, 2));
                PumpFor(40);
                Assert(!OwnVisibleState(list) && !OwnVisibleState(cap), "com Faz = Nada, a lista ou o título Macro ficaram");
                f.Hide();
            }
        }

        // Pictures for the person and the report: the reaction with its list of
        // macros open and the mouse over one of them, with the picture of the
        // app behind (MT_FUNDO345), only when MT_FOTOS345 names a folder.
        private static void TestPhotos345()
        {
            string dir = Environment.GetEnvironmentVariable("MT_FOTOS345");
            if (string.IsNullOrEmpty(dir)) return;
            string img = Environment.GetEnvironmentVariable("MT_FUNDO345");
            Directory.CreateDirectory(dir);
            ResetFormState();
            bool withImage = !string.IsNullOrEmpty(img) && File.Exists(img);
            var settings = new Settings { BackgroundMode = withImage ? "image" : "gradient", BackgroundImagePath = withImage ? img : "", BackgroundDim = 11 };
            string themeName = Environment.GetEnvironmentVariable("MT_TEMA345");   // the person's theme
            if (!string.IsNullOrEmpty(themeName)) settings.ThemeName = themeName;
            var theme = Theme.Resolve(settings);
            var macros = new List<LibraryEntry>
            {
                new LibraryEntry { Name = "Farm PC", Path = Path.Combine(Settings.Dir, "Farm PC.json"), Target = "desktop", Steps = 3, AppName = "Roblox" },
                new LibraryEntry { Name = "Enel-Portal", Path = Path.Combine(Settings.Dir, "Enel-Portal.json"), Target = "desktop", Steps = 12, AppName = "Roblox" },
            };
            var r = new Reaction { Name = "Recompensa", Act = "macro" };
            using (var f = Quiet<ReactionForm>(delegate { return new ReactionForm(theme, settings, 1, r, macros, null, null); }))
            {
                f.Show();
                PumpFor(120);
                var list = PageField<Dropdown>(f, "_macro");
                ClickControl(list);
                PumpFor(60);
                var menu = (ContextMenuStrip)typeof(Dropdown).GetField("_menu", Hidden345).GetValue(list);
                try
                {
                    menu.Items[1].Select();
                    PumpFor(40);
                    var all = Rectangle.Union(f.Bounds, menu.Bounds);
                    all.Inflate(24, 24);
                    using (var shot = new Bitmap(all.Width, all.Height))
                    using (var form = new Bitmap(f.Width, f.Height))
                    using (var drop = new Bitmap(menu.Width, menu.Height))
                    {
                        f.DrawToBitmap(form, new Rectangle(0, 0, f.Width, f.Height));
                        menu.DrawToBitmap(drop, new Rectangle(0, 0, menu.Width, menu.Height));
                        using (var g = Graphics.FromImage(shot))
                        {
                            g.Clear(Color.FromArgb(38, 42, 48));
                            g.DrawImageUnscaled(form, f.Left - all.Left, f.Top - all.Top);
                            g.DrawImageUnscaled(drop, menu.Left - all.Left, menu.Top - all.Top);
                        }
                        shot.Save(Path.Combine(dir, "reacao-lista-de-macros.png"), ImageFormat.Png);
                        // The block "O que faz", up close.
                        var cap = PageField<TextLabel>(f, "_capDo");
                        var near = new Rectangle(f.Left - all.Left + cap.Left - 12, f.Top - all.Top + cap.Top - 12,
                                                 f.ClientSize.Width - cap.Left + 24, menu.Bottom - f.Top - cap.Top + 36);
                        near.Intersect(new Rectangle(0, 0, shot.Width, shot.Height));
                        using (var crop = shot.Clone(near, shot.PixelFormat)) crop.Save(Path.Combine(dir, "reacao-o-que-faz-de-perto.png"), ImageFormat.Png);
                    }
                }
                finally { menu.Close(); PumpFor(20); }
                f.Hide();
            }
        }
    }
}
