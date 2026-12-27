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
    // What the two reviews of the 3.0 window found: Detalhes' file actions,
    // the state left behind by the end of a take or of the other slot's run,
    // the remembered place, the pages that wait for a save, the width of the
    // segmented controls at 125%, the wheel, a held key, an inherited key and
    // the icon of another program with the same file name.
    internal static partial class RegressionTests
    {
        private static Macro BoundMacro(string name)
        {
            var m = StepsMacro(name, "desktop");
            m.AppName = "Jogo de Teste";
            m.AppProcess = "jogo-de-teste.exe";
            m.CoordinateMode = "client";
            m.WindowLeft = 100; m.WindowTop = 100; m.WindowWidth = 800; m.WindowHeight = 600;
            return m;
        }

        private static Macro SlotMacro(MainForm form, int i)
        {
            var s = Slot(form, i);
            return (Macro)s.GetType().GetField("Macro").GetValue(s);
        }

        private static void SetDirty(MainForm form, int i, bool dirty)
        {
            var s = Slot(form, i);
            s.GetType().GetField("Dirty").SetValue(s, dirty);
        }

        private static void AddStepInMemory(MainForm form, int i)
        {
            SlotMacro(form, i).Steps.Add(new Step { X = 640, Y = 300, X2 = 640, Y2 = 300, DelayAfterMs = 500 });
            SetDirty(form, i, true);
        }

        // The emulator farming in slot 1 (state only), a screen slot 2 selected.
        private static void TwoSlotsOtherFarming(MainForm form, string emuPath, string pcPath)
        {
            InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, emuPath);
            InvokeForm(form, "AddSecondSlot", new Type[0]);
            var picker = FormField<Control>(form, "picker");
            picker.GetType().GetMethod("Close").Invoke(picker, null);
            Equal(1, FormField<int>(form, "_sel"), "a 2ª vaga não ficou selecionada");
            if (pcPath != null) InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, pcPath);
        }

        // A file held open for reading only: it can be read, not replaced.
        private static FileStream HoldFile(string path)
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        }

        // --- Detalhes' file actions ---------------------------------------------

        // Tirar a proteção works on the file. A change still only in memory
        // (its save failed) is saved first, or the action waits and says so;
        // it never reloads the slot from the old file over the change.
        private static void TestUnbindSavesPendingChange()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            string path = MacroLibrary.Save(BoundMacro("Protegido pendente"), "protegido-pendente");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    AddStepInMemory(form, 0);
                    var status = FormField<TextLabel>(form, "lblStatus");

                    using (HoldFile(path))
                    {
                        var asked = Answering("Tirar a proteção", delegate { InvokeForm(form, "UnbindSelected", new Type[0]); });
                        Assert(asked == null, "com a alteração sem salvar a proteção foi oferecida: " + (asked == null ? "" : string.Join(" | ", asked)));
                        Equal("Alteração ainda não salva", status.Text, "a espera não disse por quê");
                        Equal(6, SlotMacro(form, 0).Steps.Count, "a alteração em memória se perdeu");
                    }
                    Equal("jogo-de-teste.exe", Macro.Load(path).AppProcess, "o arquivo foi mexido enquanto esperava");

                    var asked2 = Answering("Tirar a proteção", delegate { InvokeForm(form, "UnbindSelected", new Type[0]); });
                    Assert(asked2 != null, "a proteção saiu sem perguntar");
                    var disk = Macro.Load(path);
                    Equal("", disk.AppProcess, "o arquivo continuou protegido");
                    Equal(6, disk.Steps.Count, "o arquivo sem proteção perdeu o passo que estava só em memória");
                    Equal(6, SlotMacro(form, 0).Steps.Count, "a vaga voltou ao arquivo antigo");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // Exportar, from Detalhes: never with a macro running (a key would
        // start it behind the dialog), the slot saved first (the file is what
        // goes out), and while the dialog is up the window's keys are released
        // and the window counts as in a dialog; afterwards they are back.
        private static void TestDrawerExportRules()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            string pc = MacroLibrary.Save(StepsMacro("Exportado", "desktop"), "exportado");
            string emu = MacroLibrary.Save(StepsMacro("Farm do emulador", "emulator"), "farm-emulador");
            var dir = NewTempDir();
            string target = Path.Combine(dir, "exportado.json");
            int asked = 0;
            bool keysDuring = true, dialogDuring = false;
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    var keys = FormField<HotkeyManager>(form, "_hotkeys");
                    LibraryPage.ExportPathForTests = delegate(string suggested)
                    {
                        asked++;
                        keysDuring = keys.IsOn(HotkeyManager.IdPlay) || keys.IsOn(HotkeyManager.IdRecord);
                        dialogDuring = FormField<bool>(form, "_dialogOpen");
                        return target;
                    };
                    TwoSlotsOtherFarming(form, emu, pc);
                    var status = FormField<TextLabel>(form, "lblStatus");

                    SetRunning(form, 0, true);
                    try
                    {
                        InvokeForm(form, "ExportSelected", new Type[0]);
                        Equal(0, asked, "o Exportar abriu o diálogo com um macro rodando");
                        Equal("Pare os macros antes", status.Text, "a recusa do Exportar não disse por quê");
                    }
                    finally { SetRunning(form, 0, false); }

                    AddStepInMemory(form, 1);
                    InvokeForm(form, "ExportSelected", new Type[0]);
                    Equal(1, asked, "o Exportar não abriu o diálogo");
                    Assert(dialogDuring, "com o diálogo aberto a janela não se considerou em diálogo (uma tecla agiria atrás dele)");
                    Assert(!keysDuring, "com o diálogo aberto as teclas continuaram presas");
                    Assert(keys.IsOn(HotkeyManager.IdPlay) && keys.IsOn(HotkeyManager.IdRecord), "as teclas não voltaram depois do diálogo");
                    Assert(!FormField<bool>(form, "_dialogOpen"), "a janela continuou se considerando em diálogo");
                    Equal(6, Macro.Load(target).Steps.Count, "o arquivo exportado é a versão antiga, sem o que estava só na vaga");
                    form.Hide();
                }
            }
            finally
            {
                LibraryPage.ExportPathForTests = null;
                Directory.Delete(dir, true);
                ResetFormState();
            }
        }

        // Duplicar: not with a macro running (the name would be typed
        // with the other slot's keys live), and when it rescues a change the
        // original file refused, the card and the slot line name the copy.
        private static void TestSaveCopyRules()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            string pc = MacroLibrary.Save(StepsMacro("Original preso", "desktop"), "original-preso");
            string emu = MacroLibrary.Save(StepsMacro("Farm do emulador", "emulator"), "farm-emulador-2");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    TwoSlotsOtherFarming(form, emu, pc);
                    var status = FormField<TextLabel>(form, "lblStatus");

                    SetRunning(form, 0, true);
                    try
                    {
                        var asked = Answering("Duplicar", delegate { InvokeForm(form, "SaveCopy", new Type[0]); });
                        Assert(asked == null, "Duplicar pediu o nome com um macro rodando");
                        Equal("Pare os macros antes", status.Text, "a recusa do Duplicar não disse por quê");
                    }
                    finally { SetRunning(form, 0, false); }

                    AddStepInMemory(form, 1);
                    using (HoldFile(pc))
                        Answering("Duplicar", delegate { InvokeForm(form, "SaveCopy", new Type[0]); });
                    Equal("Alteração preservada", status.Text, "a cópia não resgatou a alteração");
                    Assert(!string.Equals(SelectedPath(form), pc, StringComparison.OrdinalIgnoreCase), "a vaga continuou no arquivo preso");
                    StringContains(FormField<TextLabel>(form, "lblTitle").Text, "cópia", "o cartão não mostra a cópia que está na vaga");
                    StringContains(FormField<SlotRow>(form, "slotRow1").MacroName, "cópia", "a linha da vaga não mostra a cópia");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // --- state after a transition -------------------------------------------

        // With two slots, the other slot's run does not gray out Gravar of the
        // selected one: pressing it says why it cannot record now, and it is
        // the same after that run ends through the player's own Finished.
        private static void TestRecordTileWithOtherSlot()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            string emu = MacroLibrary.Save(StepsMacro("Farm do emulador", "emulator"), "farm-emulador-3");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, emu);
                    SetRunning(form, 0, true);
                    InvokeForm(form, "AddSecondSlot", new Type[0]);
                    var picker = FormField<Control>(form, "picker");
                    picker.GetType().GetMethod("Close").Invoke(picker, null);
                    Equal(1, FormField<int>(form, "_sel"), "a 2ª vaga não ficou selecionada");
                    var record = FormField<Control>(form, "btnRecord");
                    var status = FormField<TextLabel>(form, "lblStatus");
                    Assert(record.Enabled, "Gravar da 2ª vaga ficou cinza com a 1ª rodando");
                    ClickControl(record);
                    Equal("Pare o macro antes", status.Text, "Gravar com a outra vaga rodando não disse por quê");
                    Assert(!FormField<bool>(form, "_recording"), "gravou com um macro rodando");

                    var slot0 = Slot(form, 0);
                    var player = slot0.GetType().GetField("Player").GetValue(slot0);
                    var finished = (Action<string>)player.GetType().GetField("Finished", Hidden).GetValue(player);
                    Assert(finished != null, "o fim da rodada não está ligado à janela");
                    finished("Parado");
                    PumpFor(100);
                    Assert(!(bool)slot0.GetType().GetField("Running").GetValue(slot0), "o fim da rodada não chegou à vaga");
                    Assert(record.Enabled, "Gravar da 2ª vaga ficou cinza depois de a 1ª parar");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // A take recorded into an empty slot turns on what an automation in
        // the slot allows: Duplicar and Exportar in Detalhes, and with them
        // Tirar daqui in the ⋯ of the card. They were worked out before the
        // take and stayed off.
        private static void TestTakeIntoEmptySlotRefreshes()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    InvokeForm(form, "SwitchMacroMode", new[] { typeof(string) }, "desktop");
                    Equal("", SelectedPath(form), "a vaga não começou vazia");
                    var copy = FormField<Control>(form, "btnSaveCopy");
                    var export = FormField<Control>(form, "btnExport");
                    var more = FormField<Control>(form, "btnSlotMore");
                    Assert(!copy.Enabled && !export.Enabled, "vazia, a vaga já tinha as ações de arquivo (a sonda não provaria nada)");

                    InvokeForm(form, "StartRecording", new Type[0]);
                    Assert(FormField<bool>(form, "_recording"), "a gravação não começou");
                    var recorder = typeof(MainForm).GetField("_recorder", Hidden).GetValue(form);
                    var rt = recorder.GetType();
                    var captureType = rt.GetNestedType("Capture", BindingFlags.NonPublic);
                    var captures = (IList)rt.GetField("_captures", Hidden).GetValue(recorder);
                    for (int i = 0; i < 2; i++)
                        captures.Add(NewCapture(captureType, 500 + 60 * i, 400, 500 + 60 * i, 400, 100 + 800 * i, 160 + 800 * i));
                    Answering("Depois", delegate { InvokeForm(form, "StopRecording", new Type[0]); });   // the name question: keep it
                    Assert(SelectedPath(form).Length > 0, "a gravação não entrou na vaga");
                    Assert(copy.Enabled, "Duplicar ficou desligado depois da gravação");
                    Assert(export.Enabled, "Exportar ficou desligado depois da gravação");
                    if (FormField<bool>(form, "_compact")) InvokeForm(form, "ExitCompact", new Type[0]);
                    Assert(more.Visible && more.Enabled, "o cartão ficou sem o ⋯ depois da gravação");
                    ClickControl(more);
                    var menu = FormField<ContextMenuStrip>(form, "_fullMenu");
                    string items = MenuText3515(menu) + " |";
                    menu.Close();
                    foreach (var name in new[] { "copy=Duplicar |", "export=Exportar… |", "clear=Tirar daqui |" })
                        StringContains(items, name, "depois da gravação, o ⋯ do cartão não tem ligado");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // --- pages and place --------------------------------------------------------

        // Only the library works on the files, so only it waits for a slot
        // whose change could not be saved; Teclas never touches a slot.
        private static void TestOnlyLibraryWaitsForSave()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            string path = MacroLibrary.Save(StepsMacro("Pendente", "desktop"), "pendente");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    AddStepInMemory(form, 0);
                    using (HoldFile(path))
                    {
                        GoTo(form, "teclas");
                        Equal("teclas", FormField<string>(form, "_page"), "Teclas foi recusada por uma alteração de macro que ela não toca");
                        GoTo(form, "controle");
                        GoTo(form, "biblioteca");
                        Equal("controle", FormField<string>(form, "_page"), "a Biblioteca abriu com a vaga sem salvar");
                        Equal("Alteração ainda não salva", FormField<TextLabel>(form, "lblStatus").Text, "a espera da Biblioteca não disse por quê");
                    }
                    SetDirty(form, 0, false);
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // The place is remembered by the core. Pinned near the left edge the
        // window's own corner is off the screen, and reopening dropped the
        // place for the default corner.
        private static void TestPinnedNearEdgeReopensInPlace()
        {
            ResetFormState();
            try
            {
                int coreX, coreY;
                var wa = Screen.PrimaryScreen.WorkingArea;
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    form.Location = new Point(wa.Left + 40, wa.Top + 60);
                    PumpFor(50);
                    FormField<RailBar>(form, "rail").SimulatePin();
                    PumpFor(50);
                    Equal("pinned", FormField<Settings>(form, "_settings").RailMode, "o trilho não fixou");
                    var core = FormField<Control>(form, "pnlMain");
                    coreX = core.PointToScreen(Point.Empty).X;
                    coreY = core.PointToScreen(Point.Empty).Y;
                    Assert(form.Left == wa.Left, "o cenário não encosta a janela na borda (esquerda=" + form.Left + ")");
                    form.Close();
                }
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    var core = FormField<Control>(form, "pnlMain");
                    Equal(coreX, core.PointToScreen(Point.Empty).X, "a janela não reabriu onde estava (x)");
                    Equal(coreY, core.PointToScreen(Point.Empty).Y, "a janela não reabriu onde estava (y)");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // --- 125% ---------------------------------------------------------------------

        // The whole layout test with WinForms answering 120 DPI. The fonts stay
        // at the machine's size, so it proves the geometry, not the text: a
        // width measured on the screen and scaled again shows up as a band
        // left empty past a segmented control's options.
        private static void TestLayoutAt125()
        {
            var helper = typeof(Control).Assembly.GetType("System.Windows.Forms.DpiHelper");
            var dpi = helper == null ? null : helper.GetField("deviceDpi", BindingFlags.Static | BindingFlags.NonPublic);
            var init = helper == null ? null : helper.GetField("isInitialized", BindingFlags.Static | BindingFlags.NonPublic);
            Assert(dpi != null && init != null && dpi.FieldType == typeof(double), "o WinForms desta máquina não deixa simular o DPI");
            object oldDpi = dpi.GetValue(null), oldInit = init.GetValue(null);
            init.SetValue(null, true);
            dpi.SetValue(null, 120.0);
            try
            {
                using (var probe = new Control()) Equal(120, probe.DeviceDpi, "a simulação de DPI não pegou");
                TestLayoutHasNoCuts();
            }
            finally
            {
                dpi.SetValue(null, oldDpi);
                init.SetValue(null, oldInit);
            }
        }

        // --- the wheel --------------------------------------------------------------------

        private static void WheelAt(Control c, int delta)
        {
            var p = c.PointToScreen(new Point(c.Width / 2, c.Height / 2));
            SendMessage(c.Handle, 0x020A /* WM_MOUSEWHEEL */, (IntPtr)(delta << 16), (IntPtr)((p.Y << 16) | (p.X & 0xFFFF)));
        }

        // Rolling a page over a slider or a stepper scrolls the page and
        // leaves the value alone (it changed, and was saved at once); the page
        // moves in proportion to the wheel, so the small steps of a precision
        // touchpad do not each run a whole notch.
        private static void TestWheelScrollsThePage()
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
                    var page = (ScrollHost)PageOf(form, "janela");
                    Assert(page.MaxOffset > 0, "a página Janela coube inteira: não há o que rolar");
                    var slider = ((SliderBox)PageField(page, "_opacity")).Slider;
                    page.Offset = 0;
                    int before = slider.Value;
                    WheelAt(slider, -120);
                    PumpFor(20);
                    Equal(before, slider.Value, "rolar a página por cima da transparência mudou o valor");
                    Assert(page.Offset > 0, "rolar por cima da transparência não rolou a página");

                    page.Offset = 0;
                    WheelAt(page, -30);
                    WheelAt(page, -30);
                    Equal(Dp.Of(page, 56) / 2, page.Offset, "dois passos pequenos de touchpad rolaram mais que meio entalhe");

                    GoTo(form, "setravar");
                    var guardPage = PageOf(form, "setravar");
                    ((ToggleSwitch)PageField(guardPage, "_guard")).Checked = true;
                    var frozen = (Stepper)PageField(guardPage, "_frozen");
                    int minutes = frozen.Value;
                    WheelAt(frozen, -120);
                    PumpFor(20);
                    Equal(minutes, frozen.Value, "rolar por cima de \"a tela parou\" mudou os minutos");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // --- keys ------------------------------------------------------------------------------

        // A key still held from before a button had the focus arrives as
        // repeats: Enter or Space chosen in a key field and held a moment
        // answered the question that followed ("Usar mesmo assim"), unread.
        private static void TestHeldKeyDoesNotAnswer()
        {
            using (var form = new QuietForm { ShowInTaskbar = false })
            {
                var b = new IconButton { Caption = "Usar mesmo assim" };
                int clicks = 0;
                b.Click += delegate { clicks++; };
                form.Controls.Add(b);
                var h = b.Handle;   // nothing is shown
                SendMessage(h, 0x0100 /* WM_KEYDOWN */, (IntPtr)(int)Keys.Enter, (IntPtr)0x40000001);   // already down: a repeat
                SendMessage(h, 0x0100, (IntPtr)(int)Keys.Space, (IntPtr)0x40000001);
                Equal(0, clicks, "Enter ou Espaço segurado desde antes clicou o botão");
                SendMessage(h, 0x0100, (IntPtr)(int)Keys.Enter, (IntPtr)0x00000001);                  // a new press
                Equal(1, clicks, "um Enter novo não clicou o botão");
            }
        }

        // Teclas compares the new key with the others, not every pair: F8 for
        // both slots (allowed with one slot, left so when a second opened)
        // refused a change to Gravar, naming the clash between the other two.
        private static void TestKeysOldClashDoesNotBlock()
        {
            var s = new Settings { RecordKey = new Hotkey(0, Keys.Scroll), PlayKey = new Hotkey(0, Keys.F8), PlayKey2 = new Hotkey(0, Keys.F8) };
            Func<Hotkey, bool> free = delegate { return true; };
            string record = KeysPage.Problem(s, true, 0, new Hotkey(0, Keys.F13), free);
            Assert(record == null, "trocar Gravar foi recusado por um conflito entre as outras duas: " + record);
            StringContains(KeysPage.Problem(s, true, 1, new Hotkey(0, Keys.F8), free) ?? "", "mesma tecla de rodar",
                "a tecla de rodar repetida entre as vagas passou");
            StringContains(KeysPage.Problem(s, true, 2, new Hotkey(0, Keys.Scroll), free) ?? "", "tecla de emergência",
                "a 2ª tecla igual à de gravar passou");
        }

        // Se travar: the key tried in the game is checked when it comes into
        // use. A key kept from 2.9 (checked there only on Salvar with the
        // Vigia on) that cannot reach the game became the one tried.
        private static void TestGuardChecksInheritedKey()
        {
            ResetFormState();
            try
            {
                var saved = new Settings { GuardWatch = false, GuardAction = 1, RecoverHotkey = new Hotkey(0, Keys.F13) };
                Assert(saved.Save(), "não consegui gravar o settings de teste");
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    var s = FormField<Settings>(form, "_settings");
                    Equal("F13", s.RecoverHotkey.Display(), "o settings de teste não trouxe a tecla herdada");
                    GoTo(form, "setravar");
                    var page = PageOf(form, "setravar");
                    ((ToggleSwitch)PageField(page, "_guard")).Checked = true;
                    Equal("Escape", s.RecoverHotkey.Display(), "o Vigia ligou com uma tecla que não chega ao jogo");
                    Equal("Escape", SavedSettings().RecoverHotkey.Display(), "a troca para Escape não foi gravada");
                    StringContains(((Control)PageField(page, "Notice")).Text, "F13", "o aviso não disse qual tecla saiu");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // --- small ones ---------------------------------------------------------------------------

        // The stepper's edit box is part of it: a theme change restyled it as a
        // plain text box (border, surface), and it showed so on the next edit.
        private static void TestStepperEditKeepsLook()
        {
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            using (var form = new QuietForm { ShowInTaskbar = false })
            {
                var st = new Stepper();
                form.Controls.Add(st);
                var h = st.Handle;
                var begin = typeof(Stepper).GetMethod("BeginEdit", Hidden);
                begin.Invoke(st, null);
                var edit = (TextBox)typeof(Stepper).GetField("_edit", Hidden).GetValue(st);
                edit.Visible = false;
                theme.Apply(form);
                Equal(BorderStyle.FixedSingle, edit.BorderStyle, "o tema não restilizou a caixa (a sonda não provaria nada)");
                begin.Invoke(st, null);
                Equal(BorderStyle.None, edit.BorderStyle, "a caixa de edição do stepper ganhou borda depois de trocar o tema");
            }
        }

        // Tab walks the focus down a page taller than the view: the field that
        // gets it comes into view.
        private static void TestFocusComesIntoView()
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
                    var page = (ScrollHost)PageOf(form, "janela");
                    page.Offset = 0;
                    Control low = null;
                    foreach (var c in Tree(page.Content))
                    {
                        if (!c.TabStop || !c.CanFocus) continue;
                        if (ContentTop(page, c) + c.Height > page.ClientSize.Height && (low == null || ContentTop(page, c) > ContentTop(page, low))) low = c;
                    }
                    Assert(low != null, "nenhum campo da página Janela fica abaixo da borda: o teste não rolaria");
                    Assert(low.Focus(), "o campo de baixo não recebeu o foco");
                    PumpFor(20);
                    int top = ContentTop(page, low) - page.Offset;
                    Assert(top >= 0 && top + low.Height <= page.ClientSize.Height,
                        "o campo com foco ficou fora da vista (" + Describe(low) + " em " + top + ", vista de " + page.ClientSize.Height + ")");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        private static int ContentTop(ScrollHost host, Control c)
        {
            int top = 0;
            for (var p = c; p != null && p != host.Content; p = p.Parent) top += p.Top;
            return top;
        }
    }
}
