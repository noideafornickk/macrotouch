using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // What Adriner asked after seeing 3.0 (23/09/2026): the same margin on both
    // sides of a page, Renomear as wide as its column, the card saying each
    // thing once, Como rodar in the mock's one-line layout, and what opens or
    // closes sliding instead of jumping.
    internal static partial class RegressionTests
    {
        // --- margins ------------------------------------------------------------------

        // Every page: its content starts and ends at the same distance from
        // the two edges. Called from the layout test, at 100% and at 125%.
        private static void CheckPageMargins(ScrollHost page, string label)
        {
            int left = int.MaxValue, right = int.MinValue;
            foreach (Control c in page.Content.Controls)
            {
                if (!OwnVisibleState(c) || c.Width <= 0) continue;
                left = Math.Min(left, c.Left);
                right = Math.Max(right, c.Right);
            }
            Assert(left != int.MaxValue, label + ": a página não tem conteúdo visível");
            int rightMargin = page.Content.ClientSize.Width - right;
            Assert(Math.Abs(left - rightMargin) <= 1,
                label + ": margem esquerda " + left + " px, direita " + rightMargin + " px");
        }

        // Renomear is alone on its line: the whole column, like Usar este macro.
        private static void TestRenameIsFullWidth()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            MacroLibrary.Save(StepsMacro("Renomeável", "desktop"), "renomeavel");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    GoTo(form, "biblioteca");
                    var page = PageOf(form, "biblioteca");
                    var rename = (Control)PageField(page, "_rename");
                    var use = (Control)PageField(page, "_use");
                    Assert(OwnVisibleState(rename) && OwnVisibleState(use), "Renomear ou Usar não apareceu");
                    Equal(use.Left, rename.Left, "Renomear não começa com a coluna");
                    Equal(use.Width, rename.Width, "Renomear não ocupa a coluna inteira");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // Aparência inside its cards, now as wide as the page: the four styles
        // share the width and the dim slider runs to the value at the edge
        // (fixed widths left a gap on the right, the same margin problem).
        private static void TestLookPageFillsCards()
        {
            ResetFormState();
            try
            {
                var s = new Settings { BackgroundMode = "gradient" };   // the dim slider shows with an art background
                Assert(s.Save(), "não consegui gravar o settings de teste");
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    GoTo(form, "aparencia");
                    var page = PageOf(form, "aparencia");
                    var styles = (Control)PageField(page, "_styles");
                    var tiles = (Array)PageField(page, "_tiles");
                    var last = (Control)tiles.GetValue(tiles.Length - 1);
                    int margin = Dp.Of(styles, 16);
                    Assert(Math.Abs(styles.Width - margin - last.Right) <= 4,
                        "os estilos deixam sobra à direita: termina em " + last.Right + " num cartão de " + styles.Width);
                    var bg = (Control)PageField(page, "_bg");
                    var value = (Control)PageField(page, "_dimVal");
                    var slider = (Control)PageField(page, "_dim");
                    Assert(OwnVisibleState(value) && OwnVisibleState(slider), "o Escurecer fundo não apareceu");
                    Equal(bg.Width - margin, value.Right, "o valor do Escurecer não fica na borda do cartão");
                    Assert(value.Left - slider.Right <= Dp.Of(bg, 16), "o controle do Escurecer não vai até o valor");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // --- the card -----------------------------------------------------------------

        // The card says each thing once. The game's icon is in the chip beside
        // the status (which says whether the game is open) and behind the card,
        // not a third time in the line under the name; the line under the
        // status does not repeat the name and the steps written right above it
        // (on opening, choosing a slot, loading a macro).
        private static void TestCardSaysEachThingOnce()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            // A game with an icon, so "no icon in the line" proves something.
            var game = BoundMacro("Nome Unico Protegido");
            game.AppExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            // Its own process name: the icons are kept by process, and other
            // groups bind "jogo-de-teste.exe" with no executable (a miss is kept).
            game.AppProcess = "jogo-com-icone.exe";
            string bound = MacroLibrary.Save(game, "nome-unico-protegido");
            string emu = MacroLibrary.Save(StepsMacro("Nome Unico Emulador", "emulator"), "nome-unico-emulador");
            try
            {
                var saved = new Settings { Slot1Path = bound, Target = "desktop" };
                Assert(saved.Save(), "não consegui gravar o settings de teste");
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    var info = FormField<TextLabel>(form, "lblInfo");
                    var sub = FormField<SubLine>(form, "lblSub");
                    var chip = FormField<Control>(form, "lblEmu");
                    Equal(bound, SelectedPath(form), "o macro do settings não abriu na vaga");
                    // What the card shows above the status: the name and the steps.
                    var title = FormField<TextLabel>(form, "lblTitle");
                    Action<string> saysOnce = delegate(string when)
                    {
                        Assert(title.Text.Length > 0, when + ": o cartão ficou sem nome (a sonda não provaria nada)");
                        Assert(info.Text.IndexOf(title.Text, StringComparison.OrdinalIgnoreCase) < 0 && info.Text.IndexOf("passos", StringComparison.Ordinal) < 0,
                            when + ", a linha do status repetiu o que o cartão já diz: " + info.Text);
                    };
                    saysOnce("ao abrir");
                    Assert(InvokeForm(form, "IconOf", new[] { typeof(Macro) }, SlotMacro(form, 0)) != null, "o jogo de teste ficou sem ícone (a sonda não provaria nada)");
                    Assert(sub.Icon == null, "a linha embaixo do nome ainda desenha o ícone do jogo");
                    StringContains(sub.FullText, "Jogo de Teste", "a linha embaixo do nome perdeu o nome do jogo");
                    StringContains(chip.Text, "Jogo de Teste", "o selo ao lado do status não diz o jogo");

                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, bound);
                    saysOnce("ao carregar");

                    InvokeForm(form, "AddSecondSlot", new Type[0]);
                    var picker = FormField<Control>(form, "picker");
                    picker.GetType().GetMethod("Close").Invoke(picker, null);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, emu);
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    saysOnce("ao escolher a vaga");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // --- Como rodar -----------------------------------------------------------------

        // The mock's layout: on each line the icon, the name and the control
        // share one height, the controls of every line start at one x (the
        // same in Autoclique), and the help sits under the control, saying what
        // the choice made means.
        private static void TestRunLinesLikeTheMock()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            string pc = MacroLibrary.Save(StepsMacro("Linhas do mock", "desktop"), "linhas-do-mock");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, pc);
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, true);
                    var icons = FormField<IDictionary>(form, "_rowIcon");
                    var caps = FormField<IDictionary>(form, "_rowCap");
                    var descs = FormField<IDictionary>(form, "_rowDesc");
                    Func<string, Control> row = delegate(string n) { return FormField<Control>(form, n); };
                    var controls = new Dictionary<string, Control>
                    {
                        { "rowMode", FormField<Control>(form, "segWhere") }, { "rowSpeed", FormField<Control>(form, "segSpeed") },
                        { "rowLoop", FormField<Control>(form, "segLoop") }, { "rowInterval", FormField<Control>(form, "stpInterval") },
                        { "rowButton", FormField<Control>(form, "segButton") }
                    };
                    int column = -1;
                    Action<string[]> check = delegate(string[] rows)
                    {
                        foreach (var name in rows)
                        {
                            var r = row(name);
                            Assert(OwnVisibleState(r), name + " não está visível");
                            var ic = (Control)icons[r];
                            var cap = (Control)caps[r];
                            var ctl = controls[name];
                            var desc = (Control)descs[r];
                            int mid = ctl.Top + ctl.Height / 2;
                            Assert(Math.Abs(ic.Top + ic.Height / 2 - mid) <= 2 && Math.Abs(cap.Top + cap.Height / 2 - mid) <= 2,
                                name + ": ícone, nome e controle não estão na mesma linha");
                            Assert(ic.Width >= Dp.Of(ic, 20), name + ": o ícone continua pequeno (" + ic.Width + " px)");
                            Assert(cap.Right <= ctl.Left, name + ": o nome invade o controle");
                            Assert(desc.Top >= ctl.Bottom && desc.Left == ctl.Left, name + ": a ajuda não está embaixo do controle");
                            Assert(desc.Text.Length > 0, name + ": a linha ficou sem ajuda");
                            if (column < 0) column = ctl.Left;
                            Equal(column, ctl.Left, name + ": os controles não começam na mesma coluna");
                        }
                    };
                    check(new[] { "rowMode", "rowSpeed", "rowLoop" });
                    StringContains(((Control)descs[row("rowMode")]).Text, "mouse de verdade", "a ajuda do Modo não fala do modo escolhido");

                    var loop = FormField<Segmented>(form, "segLoop");
                    loop.SelectedIndex = 1;   // Tempo: the minutes appear, under the choice
                    var minutes = FormField<Control>(form, "stpLoop");
                    Assert(OwnVisibleState(minutes) && minutes.Top >= loop.Bottom && minutes.Left == loop.Left, "os minutos do Tempo não ficaram embaixo da escolha");
                    StringContains(((Control)descs[row("rowLoop")]).Text, "minutos", "a ajuda do Repetir não acompanhou o Tempo");
                    Assert(((Control)descs[row("rowLoop")]).Top >= minutes.Bottom, "a ajuda do Repetir ficou por cima dos minutos");
                    loop.SelectedIndex = 0;

                    FormField<Segmented>(form, "segWhere").SelectedIndex = 2;   // Autoclique
                    check(new[] { "rowMode", "rowInterval", "rowButton" });
                    StringContains(((Control)descs[row("rowMode")]).Text, "botão", "a ajuda do Modo não acompanhou o Autoclique");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // --- motion ----------------------------------------------------------------------

        private static bool PumpUntil(Func<bool> done, int ms)
        {
            var until = DateTime.Now.AddMilliseconds(ms);
            while (DateTime.Now < until)
            {
                Application.DoEvents();
                if (done()) return true;
                System.Threading.Thread.Sleep(5);
            }
            return done();
        }

        private static Tween FormTween(MainForm form, string name) { return FormField<Tween>(form, name); }

        private static Size SlideSize(MainForm form) { return (Size)typeof(ChromeForm).GetField("_slideSize", Hidden).GetValue(form); }

        // What opens and closes slides: every movement passes through widths
        // between its start and its end and stops exactly at the end, and a
        // movement reversed halfway ends where the last click asked. The rail
        // stays in front while it closes; the name it shows lies on the title
        // bar's own. The drawer's window keeps one backdrop per size.
        private static void TestMotion()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            MacroLibrary.Save(StepsMacro("Movimento", "desktop"), "movimento");
            Motion.Enabled = true;
            try
            {
                var s = new Settings { BackgroundMode = "gradient" };   // an art background, so the backdrop is made
                Assert(s.Save(), "não consegui gravar o settings de teste");
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(200);
                    var rail = FormField<RailBar>(form, "rail");
                    var core = FormField<Control>(form, "pnlMain");
                    int closed = rail.Width, open = Dp.Of(rail, RailBar.OpenWidth);

                    // The rail, over the content.
                    var widths = new List<int>();
                    EventHandler railResize = delegate { widths.Add(rail.Width); };
                    rail.Resize += railResize;
                    rail.PointerInside = delegate { return true; };
                    rail.SimulateEnter();
                    rail.FireOpenTimer();
                    Assert(rail.IsOpen && rail.Width < open, "o trilho abriu de uma vez");
                    Assert(PumpUntil(delegate { return !FormTween(form, "_railTween").Running; }, 1500), "o trilho não terminou de abrir");
                    Equal(open, rail.Width, "o trilho não parou aberto");
                    Assert(widths.Exists(delegate(int w) { return w > closed && w < open; }), "o trilho não passou por larguras intermediárias: " + string.Join(",", widths.ConvertAll(delegate(int w) { return w.ToString(); }).ToArray()));
                    Assert(!rail.Sliding, "o trilho continuou desenhando como se deslizasse");
                    Equal(form.Bar.Left + 12, rail.TitleX, "o nome do trilho aberto não fica sobre o nome da barra de título");

                    widths.Clear();
                    rail.PointerInside = delegate { return false; };
                    rail.SimulateLeave();
                    rail.FireCloseTimer();
                    Assert(!rail.IsOpen, "o trilho não começou a fechar");
                    Assert(form.Controls.GetChildIndex(rail) < form.Controls.GetChildIndex(core), "fechando, o trilho foi para trás do conteúdo antes de chegar");
                    Assert(PumpUntil(delegate { return !FormTween(form, "_railTween").Running; }, 1500), "o trilho não terminou de fechar");
                    Equal(closed, rail.Width, "o trilho não parou fechado");
                    Assert(widths.Exists(delegate(int w) { return w > closed && w < open; }), "o trilho fechou de uma vez");
                    Assert(form.Controls.GetChildIndex(rail) > form.Controls.GetChildIndex(core), "fechado, o trilho ficou na frente do conteúdo");
                    rail.Resize -= railResize;

                    // The drawer: the window's edge slides out over it and back.
                    var drawer = FormField<Control>(form, "pnlDrawer");
                    int narrow = form.Width;
                    var sizes = new List<int>();
                    EventHandler formResize = delegate { sizes.Add(form.Width); };
                    form.Resize += formResize;
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, true);
                    Assert(OwnVisibleState(drawer), "a gaveta não estava no lugar antes de a janela abrir");
                    Assert(form.Width < narrow + Dp.Of(form, 400), "a janela abriu de uma vez");
                    Assert(PumpUntil(delegate { return !FormTween(form, "_windowTween").Running; }, 2000), "a gaveta não terminou de abrir");
                    int wide = form.Width;
                    Assert(wide > narrow, "a janela não cresceu");
                    Assert(sizes.Exists(delegate(int w) { return w > narrow && w < wide; }), "a janela não passou por larguras intermediárias");
                    Assert(drawer.Left >= core.Right, "a gaveta ficou por cima do miolo");
                    Assert(SlideSize(form).IsEmpty, "a janela continuou no modo de deslize");

                    sizes.Clear();
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, false);
                    Assert(OwnVisibleState(drawer) && form.Width > narrow, "a gaveta sumiu antes de a janela fechar sobre ela");
                    Assert(PumpUntil(delegate { return !FormTween(form, "_windowTween").Running; }, 2000), "a gaveta não terminou de fechar");
                    Equal(narrow, form.Width, "a janela não voltou à largura de antes");
                    Assert(!OwnVisibleState(drawer), "a gaveta ficou visível fechada");
                    Assert(sizes.Exists(delegate(int w) { return w > narrow && w < wide; }), "a gaveta fechou de uma vez");

                    // Reversed halfway: the last click wins, nothing left behind.
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, true);
                    PumpFor(40);
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, false);
                    Assert(PumpUntil(delegate { return !FormTween(form, "_windowTween").Running; }, 2000), "a volta no meio não terminou");
                    Equal(narrow, form.Width, "a volta no meio não parou fechada");
                    Assert(!OwnVisibleState(drawer), "a volta no meio deixou a gaveta visível");
                    Assert(SlideSize(form).IsEmpty, "a volta no meio deixou a janela no modo de deslize");

                    // One backdrop per layout, made once: the drawer does not
                    // make another at all (3.4.4: the art is laid out without
                    // it), and back from a page (a layout of its own) the core
                    // finds the same picture, not a new one.
                    var made = (IList)typeof(ChromeForm).GetField("_made", Hidden).GetValue(form);
                    Func<Size, object> plain = delegate(Size z)
                    {
                        foreach (var m in made)
                            if ((Size)m.GetType().GetField("Size").GetValue(m) == z) return m.GetType().GetField("Plain").GetValue(m);
                        return null;
                    };
                    PumpFor(50);
                    var closedPicture = plain(form.ArtCanvasForTests);
                    Assert(closedPicture != null, "o fundo do miolo não foi guardado");
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, true);
                    PumpUntil(delegate { return !FormTween(form, "_windowTween").Running; }, 2000);
                    PumpFor(50);
                    Assert(object.ReferenceEquals(closedPicture, plain(form.ArtCanvasForTests)), "abrir a gaveta fez o fundo de novo");
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, false);
                    PumpUntil(delegate { return !FormTween(form, "_windowTween").Running; }, 2000);
                    PumpFor(50);
                    Assert(object.ReferenceEquals(closedPicture, plain(form.ArtCanvasForTests)), "de volta à gaveta fechada, o fundo foi feito de novo");
                    // A page and back: two plain resizes, no slide.
                    GoTo(form, "janela");
                    PumpFor(50);
                    GoTo(form, "controle");
                    PumpFor(50);
                    Assert(object.ReferenceEquals(closedPicture, plain(form.ArtCanvasForTests)), "de volta de uma página, o fundo foi feito de novo");

                    // A page opened in the middle of a slide: the slide gives way
                    // and the window is not left in the slide's mode.
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, true);
                    GoTo(form, "teclas");
                    Assert(!FormTween(form, "_windowTween").Running && SlideSize(form).IsEmpty, "uma página aberta no meio do deslize deixou a janela deslizando");
                    GoTo(form, "controle");
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, false);
                    PumpUntil(delegate { return !FormTween(form, "_windowTween").Running; }, 2000);

                    // More sizes than the three kept: a page, the rail pinned.
                    GoTo(form, "janela");
                    PumpFor(50);
                    rail.SimulatePin();
                    PumpFor(50);
                    rail.SimulatePin();
                    GoTo(form, "controle");
                    PumpFor(50);
                    Assert(made.Count <= 3, "mais de três fundos guardados (" + made.Count + ")");
                    form.Resize -= formResize;

                    // The list of Trocar unrolls.
                    var picker = FormField<Control>(form, "picker");
                    var heights = new List<int>();
                    EventHandler pickerResize = delegate { heights.Add(picker.Height); };
                    picker.Resize += pickerResize;
                    InvokeForm(form, "OpenPicker", new[] { typeof(Control) }, FormField<Control>(form, "btnSwap"));
                    Assert(PumpUntil(delegate { return !FormTween(form, "_pickerTween").Running; }, 1500), "a lista não terminou de abrir");
                    int full = picker.Height;
                    Assert(heights.Exists(delegate(int h) { return h > 0 && h < full; }), "a lista abriu de uma vez");
                    picker.Resize -= pickerResize;
                    picker.GetType().GetMethod("Close").Invoke(picker, null);

                    // A macro that starts in the middle of a slide: what moves
                    // gets where it was going before the window turns into the strip.
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, true);
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    Assert(!FormTween(form, "_windowTween").Running && SlideSize(form).IsEmpty, "a janela encolheu com a gaveta ainda deslizando");
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Hide();
                }
            }
            finally
            {
                Motion.Enabled = false;
                ResetFormState();
            }
        }
    }
}
