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
    // The 3.0 window (the approved redesign): the rail, the pages that
    // replaced the dialogs, the drawer, the settings that are worth at once.
    // No test moves the real mouse: the rail is told where the pointer is.
    internal static partial class RegressionTests
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        private static object PageField(object page, string name)
        {
            for (var t = page.GetType(); t != null; t = t.BaseType)
            {
                var f = t.GetField(name, Hidden | BindingFlags.Public);
                if (f != null) return f.GetValue(page);
            }
            throw new Exception("campo da página não encontrado: " + name);
        }

        private static void StringContains(string text, string part, string message)
        {
            Assert(text != null && text.IndexOf(part, StringComparison.Ordinal) >= 0, message + ": \"" + text + "\"");
        }

        private static object PageOf(MainForm form, string key)
        {
            return FormField<IDictionary>(form, "_pages")[key];
        }

        private static void GoTo(MainForm form, string key)
        {
            InvokeForm(form, "GoToPage", new[] { typeof(string) }, key);
        }

        private static object Slot(MainForm form, int i) { return FormField<Array>(form, "_slots").GetValue(i); }

        private static void SetRunning(MainForm form, int i, bool running)
        {
            var s = Slot(form, i);
            s.GetType().GetField("Running").SetValue(s, running);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr window, int msg, IntPtr wParam, IntPtr lParam);

        // Presses a key (with modifiers) in a key field and answers the
        // question that may come with the button captioned `answer` (null:
        // closes it). Returns the texts of the question, or null if none came.
        internal static string[] PressChord(HotkeyCapture field, Keys key, bool ctrl, bool shift, bool alt, string answer)
        {
            var capture = typeof(HotkeyCapture).GetMethod("CaptureKey", Hidden);
            Assert(capture != null, "HotkeyCapture.CaptureKey sumiu");
            return Answering(answer, delegate { capture.Invoke(field, new object[] { key, ctrl, shift, alt }); });
        }

        // Runs `act`, which may ask a question, and answers it with the button
        // captioned `answer` (null: closes it). Returns the texts of the
        // question, or null if none came.
        // The card a sheet opened on, the last one Answering answered (3.3.1).
        private static bool LastSheetMainChosen;

        // TakeRig uses a sheet whose parent is hidden. Check each card's
        // own visibility, read the note after choosing and press its button.
        private static string[] AnswerSheet36(RoundSheet sheet, string answer)
        {
            var main = PageField<RoundSheet.SheetOption>(sheet, "_main");
            var me = PageField<RoundSheet.SheetOption>(sheet, "_me");
            var chosen = answer == main.Title ? main : answer == me.Title ? me : null;
            bool start = chosen != null && OwnVisibleState(chosen) && chosen.Enabled;
            if (start) chosen.Pick();
            var visible = sheet.TextsForTests;
            var button = PageField<IconButton>(sheet, start ? "_start" : "_cancel");
            Assert(OwnVisibleState(button) && button.Enabled, "falta o botão para responder à folha");
            ClickControl(button);
            return visible;
        }

        private static string[] Answering(string answer, Action act)
        {
            string[] seen = null;
            var watch = new System.Windows.Forms.Timer { Interval = 20 };
            watch.Tick += delegate
            {
                foreach (Form f in Application.OpenForms)
                {
                    // 3.3.1: "Fotografar uma rodada" and "Testar" ask on a sheet: a
                    // card by its title (then the start), or Cancelar.
                    var sheet = f as RoundSheet;
                    if (sheet != null && sheet.Visible)
                    {
                        watch.Stop();
                        LastSheetMainChosen = sheet.MainChosen;
                        seen = AnswerSheet36(sheet, answer);
                        return;
                    }
                    var box = f as ChoiceForm;
                    if (box == null || !box.Visible) continue;
                    watch.Stop();
                    var texts = new List<string> { box.Text };
                    IconButton pick = null;
                    foreach (var c in Tree(box))
                    {
                        var t = c as TextLabel;
                        if (t != null) texts.Add(t.Text);
                        var b = c as IconButton;
                        if (b != null && b.Caption == answer) pick = b;
                    }
                    seen = texts.ToArray();
                    if (pick != null) ClickControl(pick); else box.Close();
                    return;
                }
            };
            watch.Start();
            try { act(); }
            finally { watch.Stop(); watch.Dispose(); }
            return seen;
        }

        // --- rail ------------------------------------------------------------

        // The rail opens over the content only once the pointer RESTS on it,
        // closes when it leaves, never while a macro drives the mouse (its own
        // pointer would pass over it), never in "Só ícones", and a quick click
        // lands before the open and cancels it.
        private static void TestRailHoverRules()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            string pc = MacroLibrary.Save(StepsMacro("Trilho PC", "desktop"), "trilho-pc");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    var rail = FormField<RailBar>(form, "rail");
                    bool inside = true;
                    rail.PointerInside = delegate { return inside; };
                    int closedW = rail.Width;
                    int formW = form.Width;

                    rail.SimulateEnter();
                    Assert(!rail.IsOpen && rail.OpenPending, "o trilho abriu na chegada do mouse, sem esperar ele parar em cima");
                    rail.FireOpenTimer();
                    Assert(rail.IsOpen, "o trilho não abriu com o mouse parado em cima");
                    Assert(rail.Width > closedW, "aberto, o trilho não cresceu");
                    Equal(formW, form.Width, "abrir o trilho mudou o tamanho da janela (devia abrir por cima)");
                    Assert(rail.Right <= form.ClientSize.Width, "o trilho aberto saiu da janela (cobriria o jogo)");
                    foreach (Control other in new Control[] { FormField<Control>(form, "pnlMain"), form.Bar })
                        Assert(form.Controls.GetChildIndex(rail) < form.Controls.GetChildIndex(other), "o trilho aberto ficou por baixo de " + Describe(other));

                    inside = false;
                    rail.SimulateLeave();
                    Assert(rail.IsOpen, "o trilho fechou sem dar tempo de o mouse voltar");
                    rail.FireCloseTimer();
                    Assert(!rail.IsOpen, "o trilho não fechou quando o mouse saiu");
                    Equal(closedW, rail.Width, "fechado, o trilho não voltou à largura dos ícones");

                    // Esc closes the rail that opened over the content (posted,
                    // so it goes through the message loop like a real press).
                    inside = true;
                    rail.SimulateEnter();
                    rail.FireOpenTimer();
                    Assert(rail.IsOpen, "o trilho não abriu de novo");
                    PostMessage(form.Handle, 0x0100 /* WM_KEYDOWN */, (IntPtr)(int)Keys.Escape, IntPtr.Zero);
                    PumpFor(60);
                    Assert(!rail.IsOpen, "Esc não fechou o trilho aberto por cima");
                    Assert(!form.IsDisposed && form.Visible, "Esc fechou a janela em vez do trilho");
                    Equal(closedW, rail.Width, "fechado pelo Esc, o trilho não voltou à largura dos ícones");

                    inside = true;
                    rail.SimulateEnter();
                    rail.SimulateClick("controle");
                    Assert(!rail.OpenPending && !rail.IsOpen, "um clique rápido não cancelou a abertura pendente");
                    rail.SimulateClick("ajuda");
                    Equal("ajuda", FormField<string>(form, "_page"), "o clique num item do trilho não abriu a página");
                    Equal("ajuda", rail.Selected, "o trilho não marcou a página aberta");
                    // The page grew the window under the pointer; the small
                    // move that follows must not open the rail over the page.
                    rail.SimulateMove();
                    Assert(!rail.OpenPending && !rail.IsOpen, "depois do clique, um movimento do mouse armou o trilho por cima da página");
                    rail.SimulateLeave();
                    rail.SimulateEnter();
                    Assert(rail.OpenPending, "o trilho não voltou a abrir depois de o mouse sair e voltar");
                    rail.Collapse();
                    GoTo(form, "controle");

                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, pc);
                    SetRunning(form, 0, true);
                    try
                    {
                        rail.SimulateEnter();
                        Assert(!rail.OpenPending, "o trilho armou a abertura com um macro usando o mouse");
                        rail.FireOpenTimer();
                        Assert(!rail.IsOpen, "o trilho abriu com um macro usando o mouse");
                    }
                    finally { SetRunning(form, 0, false); }

                    FormField<Settings>(form, "_settings").RailMode = "icons";
                    InvokeForm(form, "ApplyLayout", new Type[0]);
                    rail.SimulateEnter();
                    rail.FireOpenTimer();
                    Assert(!rail.IsOpen && !rail.Expanded, "no modo Só ícones o trilho abriu");
                    rail.SimulateHover("setravar");
                    Equal("Se travar", rail.TipShown, "no modo Só ícones o nome não veio na dica");
                    rail.SimulateHover("fluxos");
                    Equal("Fluxos", rail.TipShown, "a dica de Fluxos ainda diz que vem depois");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // "Manter aberta" pins the rail: the window grows to the LEFT and the
        // core stays exactly where it was on the screen; pages grow to the
        // right from the same place; "Recolher" undoes it.
        private static void TestPinnedRailKeepsCore()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    var wa = Screen.FromControl(form).WorkingArea;
                    form.Location = new Point(wa.Left + 400, wa.Top + 40);   // room on both sides
                    PumpFor(50);
                    var core = FormField<Control>(form, "pnlMain");
                    int coreX = core.PointToScreen(Point.Empty).X;
                    int width = form.Width;
                    var rail = FormField<RailBar>(form, "rail");

                    rail.SimulatePin();
                    PumpFor(50);
                    Equal("pinned", FormField<Settings>(form, "_settings").RailMode, "Manter aberta não fixou o trilho");
                    Assert(rail.Expanded && !rail.IsOpen, "fixado, o trilho devia ficar aberto ao lado, não por cima");
                    Equal(coreX, core.PointToScreen(Point.Empty).X, "fixar o trilho tirou o miolo do lugar");
                    Assert(form.Width > width, "fixar o trilho não cresceu a janela");
                    Assert(core.Left >= rail.Right, "o miolo ficou por baixo do trilho fixado");
                    Assert(form.Bar.HideTitle, "com o trilho fixado o nome aparece duas vezes");
                    Equal("pinned", SavedSettings().RailMode, "o trilho fixado não foi gravado");

                    GoTo(form, "janela");
                    Equal(coreX, FormField<Control>(form, "pnlPages").PointToScreen(Point.Empty).X, "a página não começou onde o miolo estava");
                    GoTo(form, "controle");

                    rail.SimulatePin();
                    PumpFor(50);
                    Equal("hover", FormField<Settings>(form, "_settings").RailMode, "Recolher não voltou ao trilho que abre ao passar o mouse");
                    Equal(coreX, core.PointToScreen(Point.Empty).X, "recolher o trilho tirou o miolo do lugar");
                    Equal(width, form.Width, "recolher não voltou à largura de antes");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // --- pages -----------------------------------------------------------

        // Pages stand where the dialogs stood: they open only with nothing
        // running, the global keys are released while one is on screen (a key
        // field can see any key, and nothing starts behind a page), and
        // Controle registers them again.
        private static void TestPagesBlockAndReleaseKeys()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    var keys = FormField<HotkeyManager>(form, "_hotkeys");
                    var status = FormField<TextLabel>(form, "lblStatus");
                    Assert(keys.IsOn(HotkeyManager.IdRecord) && keys.IsOn(HotkeyManager.IdPlay), "as teclas não estavam registradas no Controle");

                    GoTo(form, "biblioteca");
                    Assert(!keys.IsOn(HotkeyManager.IdRecord) && !keys.IsOn(HotkeyManager.IdPlay), "com uma página na tela as teclas continuaram presas");
                    // A key that reaches a page (only possible with the app away
                    // from the front, since the 3.0 review) never acts behind
                    // it: the app goes back to Controle first.
                    SendMessage(form.Handle, 0x0312 /* WM_HOTKEY */, (IntPtr)HotkeyManager.IdPlay, IntPtr.Zero);
                    Application.DoEvents();
                    Equal("controle", FormField<string>(form, "_page"), "uma tecla de rodar agiu atrás de uma página");

                    GoTo(form, "controle");
                    Assert(keys.IsOn(HotkeyManager.IdRecord) && keys.IsOn(HotkeyManager.IdPlay), "voltar ao Controle não registrou as teclas de novo");
                    status.Text = "";
                    SendMessage(form.Handle, 0x0312, (IntPtr)HotkeyManager.IdPlay, IntPtr.Zero);
                    Application.DoEvents();
                    Equal("Grave algo antes", status.Text, "no Controle a tecla de rodar não chegou (a sonda não provaria nada)");

                    SetRunning(form, 0, true);
                    try
                    {
                        GoTo(form, "teclas");
                        Equal("controle", FormField<string>(form, "_page"), "uma página abriu com um macro rodando");
                        Equal("Pare os macros antes", status.Text, "a recusa da página não foi dita");
                    }
                    finally { SetRunning(form, 0, false); }
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // The drawer opens from the ⚙ line beside the core (the window grows,
        // the core stays), remembers itself and its tab, steps aside for a
        // page and comes back with Controle. "Ao abrir" decides the next start.
        private static void TestDrawerRules()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            string path = MacroLibrary.Save(StepsMacro("Gaveta", "desktop"), "gaveta-regras");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    var drawer = FormField<Control>(form, "pnlDrawer");
                    var line = FormField<SummaryLine>(form, "btnSummary");
                    var core = FormField<Control>(form, "pnlMain");
                    int width = form.Width;
                    Assert(!OwnVisibleState(drawer), "a gaveta abriu sozinha numa instalação nova");
                    // (With nothing chosen, the first page has no ⚙ line.)
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    Assert(OwnVisibleState(line), "com um macro, a linha ⚙ não apareceu");

                    ClickControl(line);
                    Assert(OwnVisibleState(drawer) && line.Open, "a linha ⚙ não abriu a gaveta");
                    Assert(form.Width > width, "a gaveta não cresceu a janela");
                    Assert(drawer.Left >= core.Right, "a gaveta ficou por cima do miolo");
                    Assert(SavedSettings().DrawerOpen, "a gaveta aberta não foi lembrada");

                    var tabs = FormField<TabStrip>(form, "drawerTabs");
                    tabs.SelectedIndex = 1;
                    Assert(OwnVisibleState(FormField<Control>(form, "drawerDetails")) && !OwnVisibleState(FormField<Control>(form, "drawerRun")),
                        "a aba Detalhes não trocou o conteúdo");
                    Equal("details", SavedSettings().DrawerTab, "a aba escolhida não foi lembrada");

                    ClickControl(FormField<Control>(form, "lnkKeys"));
                    Equal("teclas", FormField<string>(form, "_page"), "\"mudar em Teclas\" não abriu a página Teclas");
                    Assert(!OwnVisibleState(drawer), "a gaveta ficou aberta com uma página na tela");
                    GoTo(form, "controle");
                    Assert(OwnVisibleState(drawer), "a gaveta não voltou com o Controle");

                    ClickControl(FormField<Control>(form, "btnDrawerClose"));
                    Assert(!OwnVisibleState(drawer) && !line.Open, "o botão de fechar não fechou a gaveta");
                    Equal(width, form.Width, "fechada, a janela não voltou à largura de antes");
                    form.Hide();
                }

                foreach (var mode in new[] { "last", "compact", "full" })
                    foreach (bool wasOpen in new[] { false, true })
                    {
                        var s = new Settings { OpenMode = mode, DrawerOpen = wasOpen };
                        Assert(s.Save(), "não consegui gravar o settings de teste");
                        using (var form = new MainForm())
                        {
                            bool want = mode == "full" || (mode == "last" && wasOpen);
                            Equal(want, FormField<bool>(form, "_drawerOpen"),
                                "Ao abrir = " + mode + ", com a gaveta " + (wasOpen ? "aberta" : "fechada") + " ao fechar");
                        }
                    }
            }
            finally { ResetFormState(); }
        }

        // --- settings, worth at once --------------------------------------------

        // Teclas: a free key is saved the moment it is pressed; a repeated one,
        // one another program holds, or an empty emergency key is put back,
        // the previous one keeps working and the reason shows under the card.
        // Back on Controle the new key is the one registered.
        private static void TestKeysPageLive()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                using (var other = new QuietForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    GoTo(form, "teclas");
                    var page = PageOf(form, "teclas");
                    var record = (HotkeyCapture)PageField(page, "_record");
                    var play = (HotkeyCapture)PageField(page, "_play");
                    var notice = (Control)PageField(page, "Notice");
                    var settings = FormField<Settings>(form, "_settings");

                    PressChord(play, Keys.F13, false, false, false, null);
                    Equal("F13", settings.PlayKey.Display(), "a tecla livre não passou a valer");
                    Equal("F13", SavedSettings().PlayKey.Display(), "a tecla livre não foi gravada na hora");
                    Assert(!OwnVisibleState(notice), "apareceu aviso para uma tecla aceita");

                    PressChord(play, Keys.Scroll, false, false, false, null);   // the same as Gravar
                    Equal("F13", settings.PlayKey.Display(), "a tecla repetida foi aceita");
                    Equal("F13", play.Value.Display(), "o campo não voltou à tecla anterior");
                    Assert(OwnVisibleState(notice) && notice.Text.IndexOf("mesma tecla", StringComparison.Ordinal) >= 0 &&
                           notice.Text.IndexOf("F13", StringComparison.Ordinal) >= 0,
                        "o aviso da tecla repetida não apareceu ou não diz qual continua: " + notice.Text);

                    var held = new Hotkey(Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT, Keys.F9);
                    Assert(Native.RegisterHotKey(other.Handle, 0x7F78, held.Modifiers | Native.MOD_NOREPEAT, (uint)held.Key),
                        "não consegui reservar a tecla de teste");
                    try
                    {
                        PressChord(record, Keys.F9, true, true, true, null);
                        Equal("Scroll Lock", settings.RecordKey.Display(), "a tecla reservada por outro programa foi aceita");
                        Assert(notice.Text.IndexOf("reservada pelo Windows ou por outro programa", StringComparison.Ordinal) >= 0,
                            "o aviso da tecla reservada não apareceu: " + notice.Text);
                    }
                    finally { Native.UnregisterHotKey(other.Handle, 0x7F78); }

                    PressChord(record, Keys.Back, false, false, false, null);
                    Equal("Scroll Lock", settings.RecordKey.Display(), "a tecla de emergência ficou vazia");
                    Assert(notice.Text.IndexOf("não pode ficar vazia", StringComparison.Ordinal) >= 0, "o aviso da emergência vazia não apareceu: " + notice.Text);

                    GoTo(form, "controle");
                    var keys = FormField<HotkeyManager>(form, "_hotkeys");
                    Assert(keys.IsOn(HotkeyManager.IdPlay), "a tecla nova não foi registrada ao voltar ao Controle");
                    Equal("F13", FormField<IconButton>(form, "btnPlay").Hint, "Rodar não mostra a tecla nova");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // Se travar: the Vigia never stands without a detector (the check the
        // Salvar used to make, now on the field), and the key tried in the
        // game must be one that can be sent to it.
        private static void TestGuardPageRules()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    GoTo(form, "setravar");
                    var page = PageOf(form, "setravar");
                    var guard = (ToggleSwitch)PageField(page, "_guard");
                    var frozen = (Stepper)PageField(page, "_frozen");
                    var anchor = (ToggleSwitch)PageField(page, "_anchor");
                    var action = (Dropdown)PageField(page, "_action");
                    var recover = (HotkeyCapture)PageField(page, "_recover");
                    var detail = (Control)PageField(page, "_detail");
                    var notice = (Control)PageField(page, "Notice");
                    var s = FormField<Settings>(form, "_settings");

                    Assert(!s.GuardWatch && !guard.Checked, "o Vigia não veio desligado");
                    Assert(!OwnVisibleState(detail), "os detectores aparecem com o Vigia desligado");
                    guard.Checked = true;
                    Assert(s.GuardWatch && SavedSettings().GuardWatch, "ligar o Vigia não valeu na hora");
                    Assert(OwnVisibleState(detail), "os detectores não apareceram com o Vigia ligado");

                    frozen.Value = 0;   // "pontos sumiram" still on: allowed
                    Equal(0, s.FrozenMinutes, "zerar a tela parada com o outro detector ligado foi recusado");
                    anchor.Checked = false;   // it would leave the Vigia with no detector
                    Assert(anchor.Checked && s.AnchorWatch, "o último detector foi desligado com o Vigia ligado");
                    Assert(OwnVisibleState(notice) && notice.Text.IndexOf("pelo menos um detector", StringComparison.Ordinal) >= 0,
                        "a recusa do último detector não disse por quê: " + notice.Text);

                    guard.Checked = false;
                    anchor.Checked = false;   // with the Vigia off, anything goes
                    guard.Checked = true;     // back on with both off: "a tela parou" returns at 10 min
                    Equal(10, s.FrozenMinutes, "o Vigia voltou sem nenhum detector");
                    Equal(10, frozen.Value, "o campo não mostrou os 10 minutos que voltaram");
                    Assert(notice.Text.IndexOf("10 min", StringComparison.Ordinal) >= 0, "a volta dos 10 minutos não foi dita: " + notice.Text);
                    frozen.Value = 0;   // now the only detector left
                    Equal(10, s.FrozenMinutes, "a tela parada, último detector, foi zerada com o Vigia ligado");
                    Equal(10, frozen.Value, "o campo não voltou aos 10 minutos");
                    Assert(notice.Text.IndexOf("pelo menos um detector", StringComparison.Ordinal) >= 0,
                        "a recusa de zerar o último detector não disse por quê: " + notice.Text);

                    action.SelectedIndex = 1;
                    Equal(1, s.GuardAction, "a ação \"tentar a tecla\" não valeu");
                    PressChord(recover, Keys.F13, false, false, false, null);   // SendKeys has no F13
                    Equal("Escape", s.RecoverHotkey.Display(), "uma tecla que não pode ir ao jogo foi aceita");
                    Assert(notice.Text.IndexOf("não pode ser enviada", StringComparison.Ordinal) >= 0, "a recusa da tecla não disse por quê: " + notice.Text);
                    PressChord(recover, Keys.Back, false, false, false, null);
                    Equal("Escape", s.RecoverHotkey.Display(), "a tecla ficou vazia com a ação que a usa");
                    PressChord(recover, Keys.Tab, false, false, false, null);
                    Equal("Tab", s.RecoverHotkey.Display(), "uma tecla boa não passou a valer");
                    Equal("Tab", SavedSettings().RecoverHotkey.Display(), "a tecla boa não foi gravada na hora");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // Janela: the rail and the transparency change on the spot.
        private static void TestWindowPageLive()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    GoTo(form, "janela");
                    var page = PageOf(form, "janela");
                    var rail = (Segmented)PageField(page, "_rail");
                    var top = (ToggleSwitch)PageField(page, "_top");
                    var box = (SliderBox)PageField(page, "_opacity");
                    rail.SelectedIndex = 1;
                    Equal("pinned", FormField<Settings>(form, "_settings").RailMode, "Barra lateral: Sempre aberta não valeu");
                    Assert(FormField<RailBar>(form, "rail").Expanded, "o trilho não ficou aberto");
                    Equal("pinned", SavedSettings().RailMode, "a barra lateral não foi gravada na hora");
                    top.Checked = false;
                    form.Opacity = 0;   // applying the window settings brought the opacity back
                    Assert(!form.TopMost, "Ficar por cima desligado não valeu na hora");
                    box.Slider.Value = 30;
                    double applied = form.Opacity;
                    form.Opacity = 0;   // at once: a test window never shows on the screen
                    Equal(70, FormField<Settings>(form, "_settings").Opacity, "a transparência não passou para as configurações");
                    Assert(Math.Abs(applied - 0.70) < 0.02, "a janela não ficou transparente na hora (" + applied + ")");
                    PumpFor(600);   // the slider saves once it stops
                    Equal(70, SavedSettings().Opacity, "a transparência não foi gravada depois de parar");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // --- library ---------------------------------------------------------------

        // The library page opens on the slot's automation and marks it "no
        // Controle"; a rename reaches the slot (and the settings) at once, the
        // Lixeira empties it, and "Usar" goes back to Controle with the choice.
        private static void TestLibraryPageFollowsSlots()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            string a = MacroLibrary.Save(StepsMacro("Biblio A", "desktop"), "biblio-a");
            string b = MacroLibrary.Save(StepsMacro("Biblio B", "desktop"), "biblio-b");
            var one = new[] { typeof(string) };
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    InvokeForm(form, "LoadIntoSelected", one, a);
                    GoTo(form, "biblioteca");
                    var page = PageOf(form, "biblioteca");
                    var list = (LibraryPage.MacroList)PageField(page, "_list");
                    Func<List<LibraryEntry>> shown = delegate { return (List<LibraryEntry>)PageField(page, "_shown"); };
                    Equal(a, shown()[list.SelectedIndex].Path, "a Biblioteca não abriu na automação da vaga");
                    Equal("no Controle", list.LookOf(shown()[list.SelectedIndex]).Tag, "o macro do Controle não veio marcado");

                    ((TextField)PageField(page, "_txtName")).Text = "Biblio A renomeado";
                    page.GetType().GetMethod("DoRename", Hidden).Invoke(page, null);
                    string renamed = SelectedPath(form);
                    Assert(renamed.EndsWith("Biblio A renomeado.json", StringComparison.OrdinalIgnoreCase), "a vaga não acompanhou o nome novo: " + renamed);
                    Assert(File.Exists(renamed) && !File.Exists(a), "o arquivo não foi renomeado");
                    Assert(SavedSettings().Slot1Path.EndsWith("Biblio A renomeado.json", StringComparison.OrdinalIgnoreCase),
                        "o settings.json continuou com o nome antigo: " + SavedSettings().Slot1Path);

                    page.GetType().GetMethod("DoRemove", Hidden).Invoke(page, null);
                    Equal("", SelectedPath(form), "a automação foi para a Lixeira e continuou na vaga");
                    Assert(FormField<TextLabel>(form, "lblInfo").Text.IndexOf("Lixeira", StringComparison.Ordinal) >= 0, "a saída da vaga não foi dita");

                    int ib = shown().FindIndex(delegate(LibraryEntry e) { return string.Equals(e.Path, b, StringComparison.OrdinalIgnoreCase); });
                    Assert(ib >= 0, "o outro macro sumiu da lista");
                    list.SelectedIndex = ib;
                    page.GetType().GetMethod("DoUse", Hidden).Invoke(page, null);
                    Equal("controle", FormField<string>(form, "_page"), "\"Usar\" não voltou ao Controle");
                    Equal(b, SelectedPath(form), "\"Usar\" não pôs o macro na vaga");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // "Tirar a proteção", in Detalhes, rewrites the file as a plain screen
        // macro; the card, the slot line and Detalhes say so at once, not
        // only after the next thing that happens to refresh them.
        private static void TestUnbindFromDrawerRefreshes()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            var bound = StepsMacro("Protegido", "desktop");
            bound.AppName = "Jogo de Teste";
            bound.AppProcess = "jogo-de-teste.exe";
            bound.CoordinateMode = "client";
            bound.WindowLeft = 100; bound.WindowTop = 100; bound.WindowWidth = 800; bound.WindowHeight = 600;
            string path = MacroLibrary.Save(bound, "protegido");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    ClickControl(FormField<SummaryLine>(form, "btnSummary"));
                    FormField<TabStrip>(form, "drawerTabs").SelectedIndex = 1;
                    var unbind = FormField<IconButton>(form, "btnUnbind");
                    var row = FormField<SlotRow>(form, "slotRow0");
                    var sub = FormField<SubLine>(form, "lblSub");
                    var target = FormField<KvBlock>(form, "kvTarget");
                    Assert(OwnVisibleState(unbind), "Tirar a proteção não apareceu para um macro vinculado");
                    Equal("Jogo de Teste", row.Where, "a vaga não dizia o jogo antes (a sonda não provaria nada)");
                    StringContains(sub.FullText, "Jogo de Teste", "o cartão não dizia o jogo antes (a sonda não provaria nada)");

                    var asked = Answering("Tirar a proteção", delegate { ClickControl(unbind); });
                    Assert(asked != null, "a proteção saiu sem perguntar");
                    Equal("", Macro.Load(path).AppProcess, "o arquivo continuou vinculado");
                    Equal("Proteção tirada", FormField<TextLabel>(form, "lblStatus").Text, "a remoção não foi dita");
                    Equal("Tela do PC", row.Where, "a vaga continuou dizendo o jogo");
                    Assert(sub.FullText.IndexOf("Jogo de Teste", StringComparison.Ordinal) < 0, "o cartão continuou dizendo o jogo: " + sub.FullText);
                    Assert(target.Value.IndexOf("Jogo de Teste", StringComparison.Ordinal) < 0, "Detalhes continuou dizendo o jogo: " + target.Value);
                    Assert(!OwnVisibleState(unbind), "Tirar a proteção continuou na gaveta de um macro já sem vínculo");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // --- the game's icon ----------------------------------------------------------

        // The big picture behind the card comes from the executable itself at
        // 256 px (the library's 32 px copy would blur), keeps its transparency,
        // fades away toward the edges, and is found again after the game moves
        // to a new versioned folder (Roblox does it every week).
        private static void TestBigIcon()
        {
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            using (var bmp = AppIcons.Extract(exe, AppIcons.Size))
            {
                Assert(bmp != null && bmp.Width == 256 && bmp.Height == 256, "o ícone grande não veio em 256 px");
                Assert(bmp.GetPixel(0, 0).A < 20, "o canto do ícone veio opaco: a transparência se perdeu");
                int opaque = 0;
                for (int y = 96; y < 160; y += 8) for (int x = 96; x < 160; x += 8) if (bmp.GetPixel(x, y).A > 200) opaque++;
                Assert(opaque > 10, "o miolo do ícone veio transparente");
                using (var mark = HeroCard.BuildMark(bmp, 236, Color.White, 0.24))
                {
                    int peak = 0;
                    Point at = Point.Empty;
                    for (int y = 80; y < 140; y += 4)
                        for (int x = 110; x < 170; x += 4)
                            if (mark.GetPixel(x, y).A > peak) { peak = mark.GetPixel(x, y).A; at = new Point(x, y); }
                    Assert(peak > 0 && peak <= 62, "a marca não ficou esmaecida (" + peak + ")");
                    Equal(0, (int)mark.GetPixel(4, 232).A, "a marca não some na borda");
                    Equal(Color.White.ToArgb() & 0xFFFFFF, mark.GetPixel(at.X, at.Y).ToArgb() & 0xFFFFFF, "a marca não usa a cor do texto do tema");
                }
            }
            // A picture opaque everywhere shows the fade on its own (an icon's
            // corners are transparent anyway): strongest around 58% × 44%,
            // nothing left at the four corners.
            using (var solid = new Bitmap(256, 256))
            {
                using (var g = Graphics.FromImage(solid)) g.Clear(Color.White);
                using (var mark = HeroCard.BuildMark(solid, 236, Color.White, 0.24))
                {
                    int centre = mark.GetPixel((int)(236 * 0.58), (int)(236 * 0.44)).A;
                    Assert(centre > 40 && centre <= 62, "o miolo da marca não ficou no tom esperado (" + centre + ")");
                    foreach (var p in new[] { new Point(0, 0), new Point(235, 0), new Point(0, 235), new Point(235, 235) })
                        Equal(0, (int)mark.GetPixel(p.X, p.Y).A, "a marca não some no canto " + p);
                    Assert(mark.GetPixel(40, 200).A < centre / 2, "a marca não esmaece do miolo para a borda");
                }
            }
            var dir = NewTempDir();
            try
            {
                string gone = Path.Combine(dir, @"version-velha\Jogo.exe");   // the recorded folder, deleted by an update
                Directory.CreateDirectory(Path.Combine(dir, "version-nova"));
                File.Copy(exe, Path.Combine(dir, @"version-nova\Jogo.exe"));
                var found = new List<string>(AppIcons.Candidates("jogo-que-nao-esta-rodando.exe", gone));
                Assert(found.Count == 1 && found[0].EndsWith(@"version-nova\Jogo.exe", StringComparison.OrdinalIgnoreCase),
                    "a versão nova do jogo não foi achada: " + string.Join("; ", found.ToArray()));

                // Every RPG Maker game is Game.exe: the folder beside one is
                // another game, not a newer version of it.
                Directory.CreateDirectory(Path.Combine(dir, "jogo-b"));
                File.Copy(exe, Path.Combine(dir, @"jogo-b\Game.exe"));
                var other = new List<string>(AppIcons.Candidates("game-que-nao-esta-rodando.exe", Path.Combine(dir, @"jogo-a\Game.exe")));
                Assert(other.Count == 0, "o ícone de outro jogo com o mesmo nome de arquivo foi aceito: " + string.Join("; ", other.ToArray()));
                Equal("version-", AppIcons.VersionKind("version-7e0f4a4b11d74cd3"), "pasta de versão do Roblox");
                Equal("app-", AppIcons.VersionKind("app-1.0.9215"), "pasta de versão do Discord");
                Equal("numeric", AppIcons.VersionKind("1.2.3"), "pasta numerada");
                Assert(AppIcons.VersionKind("jogo-a") == null && AppIcons.VersionKind("RPG1") == null, "pasta comum tomada por versão");
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
