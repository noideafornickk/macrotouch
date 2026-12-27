using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.6: the Controle in its two windows. The real MainForm, out of sight:
    // no test here runs or records a macro, or asks the emulator anything.
    internal static partial class RegressionTests
    {
        private static void RegisterControl36Tests()
        {
            Run("3.6 Controle: começo, um macro, dois lados e a volta, inteiros em três tamanhos de tela", TestWideViews36);
            Run("3.6 Controle: 'Por um tempo' usa os minutos do macro, sem gravar os que o campo mostrava", TestTimedMinutes36);
            Run("3.6 Controle: cada escolha do painel vai para o macro do lado dela", TestPaneWrites36);
            Run("3.6 Controle: os passos na foto e na linha do tempo, com mouse e teclado", TestWideSteps36);
            Run("3.6 Controle: autoclique sem gravar, e Modo devolve o macro de antes", TestAutoClick36);
            Run("3.6 Controle: modo sem macro diz o que ficou guardado e não some com o painel", TestModeWithoutMacro36);
            Run("3.6 Controle: menus com o que cada lado permite, sem corte", TestControlMenus36);
            Run("3.6 Controle: o aviso de recusa fica até um clique; o de algo feito some sozinho", TestControlNotice36);
            Run("3.6 Controle: sem o emulador, a causa e duas saídas; ele responde e o aviso sai", TestEmulatorRefusal36);
            Run("3.6 Controle: Procurar de novo no lado do emulador com o PC selecionado", TestOtherSideRetry36);
            RegisterControlRecording36Tests();
            Run("3.6 Controle: minutos de um em um até 5, depois de cinco em cinco", TestMinuteSteps36);
            Run("3.6 Controle: Como rodar cabe em toda situação, nas larguras que ele tem", TestRunPaneFits36);
            Run("3.6 Controle: o fluxo parado e rodando, com as telas, as respostas e o caminho", TestFlowNow36);
            Run("3.6 Controle: um fluxo no Controle tem Testar, Ver no mapa e a lista de telas dele", TestFlowInControl36);
            Run("3.6 Controle pequeno: primeira página, um macro com a foto, dois lados e o ⋯", TestSmallViews36);
            Run("3.6 Controle pequeno: o aviso da primeira página não cobre os atalhos", TestSmallNotice36);
            Run("3.6 Controle pequeno: um fluxo só escolhe até quando, e o app segue o modo do primeiro macro", TestFlowDrawer36);
            Run("3.6 Controle: aberto a 125% e a 150%, o começo sai inteiro", TestOpenAtScale36);
            Run("3.6 começo: as teclas de fábrica, as trocadas e nenhuma", TestWelcomeKeys36);
            Run("3.6 folha de fotografar: Eu jogo, o macro joga, só um deles e Cancelar", TestRoundSheet36);
        }

        // ---- helpers ----

        private static readonly Size[] Areas36 = { Laptop3518, new Size(1280, 680), new Size(1920, 1040) };

        private static RunPane Side36(MainForm form, int k) { return FormField<RunPane[]>(form, "fullRun")[k]; }

        private static void Load36(MainForm form, string path)
        {
            InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
            PumpFor(20);
        }

        private static void Do36(MainForm form, string method) { InvokeForm(form, method, new Type[0]); PumpFor(20); }

        private static Macro SlotMacro36(MainForm form, int k)
        {
            var slot = Slot(form, k);
            return (Macro)slot.GetType().GetField("Macro").GetValue(slot);
        }

        // Everything on show is whole and nothing stands over another (what it
        // has to say, over a card, is let go first).
        private static void Fits36(MainForm form, string what)
        {
            Do36(form, "LetNoticeGo");
            CheckLayout(form, what);
        }

        private static string MenuNow36(MainForm form)
        {
            var menu = FormField<ContextMenuStrip>(form, "_fullMenu");
            Assert(menu != null && !menu.IsDisposed, "nenhum menu abriu");
            var names = new List<string>();
            foreach (ToolStripItem it in menu.Items)
            {
                if (it is ToolStripSeparator) continue;
                names.Add(it.Name + (it.Enabled ? "" : "-"));
                Assert(it.Width >= it.GetPreferredSize(Size.Empty).Width - 1, "o item " + it.Name + " ficou cortado no menu");
            }
            menu.Close();
            return string.Join(",", names.ToArray());
        }

        // ---- the views ----

        private static void TestWideViews36()
        {
            string pc = SaveMacro(BoundMacro3518("controle36-pc"), "controle36-pc"), emu = SaveMacro(StepsMacro("controle36-emu", "emulator"), "controle36-emu");
            try
            {
                foreach (var area in Areas36)
                    WithWide3518(area, delegate(MainForm form)
                    {
                        string at = " (" + area.Width + "×" + area.Height + ")";
                        Equal(MainForm.FullView.Welcome, form.CurrentFullViewForTests, "sem nada, não abriu no começo" + at);
                        Assert(OwnVisibleState(FormField<ControlWelcome>(form, "fullWelcome")) && !OwnVisibleState(Side36(form, 0)), "o começo não tomou a página" + at);
                        Fits36(form, "começo" + at);

                        Load36(form, pc);
                        Equal(MainForm.FullView.One, form.CurrentFullViewForTests, "com um macro" + at);
                        Equal("controle36-pc", FormField<FlowTitle>(form, "fullTitle").FlowName, "o nome no alto" + at);
                        StringContains(FormField<TitleLine>(form, "fullLine").Words, "Tela do PC · Roblox · 5 passos, ", "a linha sob o nome" + at);
                        var steps = FormField<StepsView>(form, "fullSteps");
                        Assert(OwnVisibleState(steps) && !steps.Centered && steps.Scene.Count == 5, "os passos não apareceram" + at);
                        Assert(!OwnVisibleState(Side36(form, 1)), "o segundo lado apareceu sem existir" + at);
                        Fits36(form, "um macro" + at);
                        // Mais opções and back, in the same card.
                        ClickControl(Side36(form, 0).More); PumpFor(20);
                        Assert(Side36(form, 0).OnMore, "Mais opções não abriu" + at);
                        Fits36(form, "mais opções" + at);
                        ClickControl(Side36(form, 0).Back); PumpFor(20);
                        Assert(!Side36(form, 0).OnMore, "Voltar não voltou" + at);

                        ClickControl(FormField<IconButton>(form, "fullTwo")); PumpFor(20);
                        Equal(MainForm.FullView.Two, form.CurrentFullViewForTests, "com dois lados" + at);
                        var free = Side36(form, 1).Shown;
                        Assert(free.Blank && free.CanClose && free.Name == "Lado livre", "o lado novo não se disse livre" + at);
                        StringContains(free.BlankWords, "emulador", "o lado livre não disse o que entra nele" + at);
                        Fits36(form, "um lado livre" + at);
                        Load36(form, emu);
                        Assert(!Side36(form, 1).Shown.Blank && Side36(form, 1).Shown.Name == "controle36-emu", "o segundo macro não entrou no lado dele" + at);
                        Equal("controle36-pc", Side36(form, 0).Shown.Name, "o primeiro lado mudou" + at);
                        Fits36(form, "dois macros" + at);

                        // Out of its side: the macro stays in the library, and
                        // the side closes only empty.
                        InvokeForm(form, "DropSecondSlot", new Type[0]);
                        Assert(FormTwo36(form), "fechou um lado com macro" + at);
                        Do36(form, "TakeOutOfSlot");
                        Assert(File.Exists(emu) && Side36(form, 1).Shown.Blank, "tirar daqui apagou o macro ou não o tirou" + at);
                        ClickControl(Side36(form, 1).Shut); PumpFor(20);
                        Equal(MainForm.FullView.One, form.CurrentFullViewForTests, "Fechar este lado não voltou a um só" + at);
                        Equal(pc, SelectedPath(form), "o macro que ficou não é o do primeiro lado" + at);
                    });
            }
            finally { DeleteMacros("controle36-pc", "controle36-emu"); }
        }

        private static bool FormTwo36(MainForm form)
        {
            return (bool)typeof(MainForm).GetProperty("TwoSlots", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form, null);
        }

        // ---- how it runs ----

        private static void TestTimedMinutes36()
        {
            var a = StepsMacro("controle36-45", "desktop");
            a.MaxMinutes = 45;
            var b = StepsMacro("controle36-10", "desktop");
            b.LoopMode = "time";
            b.MaxMinutes = 10;
            string first = SaveMacro(a, "controle36-45"), other = SaveMacro(b, "controle36-10");
            try
            {
                foreach (bool wide in new[] { true, false })
                {
                    string at = wide ? " (janela grande)" : " (janela pequena)";
                    WithControl3517(wide, delegate(MainForm form)
                    {
                        NoAdbCheck3518(form);
                        Load36(form, other);   // the field shows 10 now
                        Load36(form, first);
                        Action<int> until = delegate(int i)
                        {
                            if (wide) Side36(form, 0).Until.SelectedIndex = i; else FormField<Segmented>(form, "segLoop").SelectedIndex = i;
                            PumpFor(20);
                        };
                        until(1);
                        Equal("time/45", SlotMacro36(form, 0).LoopMode + "/" + SlotMacro36(form, 0).MaxMinutes, "Por um tempo trocou os minutos do macro" + at);
                        var minutes = wide ? Side36(form, 0).Minutes : FormField<Stepper>(form, "stpLoop");
                        Equal(45, minutes.Value, "o campo não mostra os minutos do macro" + at);
                        minutes.Value = 50; PumpFor(20);
                        Equal(50, SlotMacro36(form, 0).MaxMinutes, "os minutos escolhidos não foram para o macro" + at);
                        until(0);
                        Equal("infinite/50", SlotMacro36(form, 0).LoopMode + "/" + SlotMacro36(form, 0).MaxMinutes, "voltar a Até eu parar perdeu os minutos" + at);
                        until(1);
                        Equal(50, SlotMacro36(form, 0).MaxMinutes, "os minutos não voltaram" + at);
                    });
                }
            }
            finally { DeleteMacros("controle36-45", "controle36-10"); }
        }

        private static void TestPaneWrites36()
        {
            string pc = SaveMacro(BoundMacro3518("controle36-pc"), "controle36-pc"), emu = SaveMacro(StepsMacro("controle36-emu", "emulator"), "controle36-emu");
            try
            {
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    Load36(form, pc);
                    Do36(form, "AddSecondSlot");
                    Load36(form, emu);
                    Equal(1, FormField<int>(form, "_sel"), "o segundo lado não ficou escolhido");
                    // The first side's own controls act on it, with the second chosen.
                    Side36(form, 0).Speed.SelectedIndex = 3; PumpFor(20);
                    Equal(5.0, SlotMacro36(form, 0).Speed, "a velocidade do lado 1");
                    Equal(1.0, SlotMacro36(form, 1).Speed, "a velocidade do lado 1 mudou a do lado 2");
                    Equal(0, FormField<int>(form, "_sel"), "mexer num lado não o escolheu");
                    Side36(form, 1).Until.SelectedIndex = 1; PumpFor(20);
                    Side36(form, 1).Minutes.Value = 25; PumpFor(20);
                    Equal("infinite/60", SlotMacro36(form, 0).LoopMode + "/" + SlotMacro36(form, 0).MaxMinutes, "os minutos do lado 2 foram para o lado 1");
                    Equal("time/25", SlotMacro36(form, 1).LoopMode + "/" + SlotMacro36(form, 1).MaxMinutes, "os minutos do lado 2");
                    // The panel shows what each macro has, whichever is chosen.
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0); PumpFor(20);
                    Equal(0, Side36(form, 0).Until.SelectedIndex, "o lado 1 mostra o Até quando do outro");
                    Equal(1, Side36(form, 1).Until.SelectedIndex, "o lado 2 perdeu o Até quando dele");
                });
            }
            finally { DeleteMacros("controle36-pc", "controle36-emu"); }
        }

        private static void TestWideSteps36()
        {
            var m = BoundMacro3518("controle36-longo");
            for (int i = 0; i < 25; i++) m.Steps.Add(new Step { X = 200 + i * 20, Y = 400, X2 = 200 + i * 20, Y2 = 400, DelayAfterMs = 300 });
            string path = SaveMacro(m, "controle36-longo"), small = SaveMacro(BoundMacro3518("controle36-curto"), "controle36-curto");
            try
            {
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    Load36(form, path);
                    var view = FormField<StepsView>(form, "fullSteps");
                    Equal(30, view.Scene.Count, "os passos lidos");
                    Equal(0, view.At, "não começou no primeiro");
                    Assert(view.Bars.Long && view.Bars.RestShown, "trinta passos cabem todos na linha do tempo");
                    ClickControl(view.Step.After); PumpFor(10);
                    Equal(1, view.At, "o próximo passo");
                    ClickControl(view.Step.Before); ClickControl(view.Step.Before); PumpFor(10);
                    Equal(29, view.At, "antes do primeiro vem o último");
                    Assert(view.Bars.From > 0 && view.Bars.To == 30, "a linha do tempo não acompanhou o passo escolhido (" + view.Bars.From + " a " + view.Bars.To + ")");
                    Assert(!view.Bars.BoxOf(29).IsEmpty && view.Bars.BoxOf(0).IsEmpty, "o passo escolhido não está à vista na linha do tempo");
                    // A click on a bar chooses it.
                    int first = view.Bars.From;
                    var bar = view.Bars.BoxOf(first);
                    ClickAt36(view.Bars, new Point(bar.Left + bar.Width / 2, bar.Top + bar.Height / 2));
                    Equal(first, view.At, "o clique na barra não escolheu o passo dela");
                    // Another change to the same macro keeps the step; another macro starts over.
                    int at = view.At;
                    Side36(form, 0).Speed.SelectedIndex = 2; PumpFor(20);
                    Equal(at, view.At, "mudar a velocidade perdeu o passo escolhido");
                    Load36(form, small);
                    Equal(0, view.At, "outro macro não começou no primeiro passo");
                    Assert(!view.Bars.Long, "cinco passos foram ditos demais para a linha do tempo");
                });
            }
            finally { DeleteMacros("controle36-longo", "controle36-curto"); }
        }

        private static void ClickAt36(Control c, Point at)
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic;
            foreach (string name in new[] { "OnMouseMove", "OnMouseDown", "OnMouseUp" })
                typeof(Control).GetMethod(name, any).Invoke(c, new object[] { new MouseEventArgs(name == "OnMouseMove" ? MouseButtons.None : MouseButtons.Left, 1, at.X, at.Y, 0) });
            PumpFor(10);
        }

        // ---- the modes ----

        private static void TestAutoClick36()
        {
            string pc = SaveMacro(BoundMacro3518("controle36-pc"), "controle36-pc");
            try
            {
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    Load36(form, pc);
                    Do36(form, "MakeAutoClick");
                    var auto = SlotMacro36(form, 0);
                    Assert(auto.IsAutoClick && auto.Steps.Count == 0, "o autoclique não nasceu sem gravar");
                    Assert(File.Exists(pc), "criar um autoclique mexeu no macro de antes");
                    var p = Side36(form, 0);
                    Assert(p.Shown.Auto && OwnVisibleState(p.Interval) && OwnVisibleState(p.Side) && !OwnVisibleState(p.Speed), "o painel não é o de um autoclique");
                    p.Interval.Value = 250; PumpFor(20);
                    Equal(250, SlotMacro36(form, 0).IntervalMs, "o intervalo não foi para o autoclique");
                    p.Unit.SelectedIndex = 1; PumpFor(20);
                    Assert(SlotMacro36(form, 0).IntervalMs % 1000 == 0 && p.Interval.Maximum == 600, "em segundos, o intervalo ficou em " + SlotMacro36(form, 0).IntervalMs + " ms");
                    p.Side.SelectedIndex = 1; PumpFor(20);
                    Assert(SlotMacro36(form, 0).RightButton, "o botão direito não foi para o autoclique");
                    var middle = FormField<StepsView>(form, "fullSteps").Center;
                    StringContains(middle.BodyWords, "Um clique direito a cada", "o meio não disse o que ele faz");
                    Fits36(form, "autoclique");
                    // Modo back to Tela do PC: the macro that was here.
                    p.Mode.SelectedIndex = 1; PumpFor(20);
                    Equal(pc, SelectedPath(form), "Modo não devolveu o macro de antes");
                });
            }
            finally { DeleteMacros("controle36-pc", "Autoclique"); }
        }

        private static void TestModeWithoutMacro36()
        {
            string pc = SaveMacro(BoundMacro3518("controle36-pc"), "controle36-pc");
            try
            {
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    Load36(form, pc);
                    var p = Side36(form, 0);
                    p.Mode.SelectedIndex = 0; PumpFor(20);
                    Equal(MainForm.FullView.One, form.CurrentFullViewForTests, "mudar o modo levou ao começo e o caminho de volta sumiu");
                    var view = FormField<StepsView>(form, "fullSteps");
                    Assert(view.Centered, "sem macro do emulador, os passos do outro ficaram na tela");
                    Equal("Nenhum macro do emulador aqui", view.Center.HeadWords, "o que falta neste modo");
                    StringContains(view.Center.BodyWords, "“controle36-pc” continua na Biblioteca.", "não disse onde o macro ficou");
                    Fits36(form, "modo sem macro");
                    Side36(form, 0).Mode.SelectedIndex = 1; PumpFor(20);
                    Equal(pc, SelectedPath(form), "voltar o modo não trouxe o macro");
                    Assert(!view.Centered, "os passos não voltaram");
                });
            }
            finally { DeleteMacros("controle36-pc"); }
        }

        // ---- the menus ----

        private static void TestControlMenus36()
        {
            string pc = SaveMacro(BoundMacro3518("controle36-pc"), "controle36-pc");
            try
            {
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    Load36(form, pc);
                    ClickControl(FormField<IconButton>(form, "fullNew")); PumpFor(20);
                    Equal("record,auto,import", MenuNow36(form), "Novo macro");
                    ClickControl(FormField<IconButton>(form, "fullMore")); PumpFor(20);
                    Equal("rename,copy,export,clear", MenuNow36(form), "o ⋯ de um macro só");
                    Do36(form, "OpenPhotoMenu");
                    Equal("frames-,take", MenuNow36(form), "a foto do jogo, sem fotos da gravação e sem foto");
                    SlotMacro36(form, 0).FrameRecordingId = Guid.NewGuid().ToString("N");
                    Do36(form, "OpenPhotoMenu");
                    var photos = FormField<ContextMenuStrip>(form, "_fullMenu").Items["frames"];
                    Assert(!photos.Enabled && photos.AccessibleDescription.Contains("abrir as fotos"),
                        "uma galeria perdida foi descrita como uma gravação sem fotos");
                    MenuNow36(form);
                    SlotMacro36(form, 0).FrameRecordingId = "";
                    Do36(form, "AddSecondSlot");
                    ClickControl(Side36(form, 0).Acts); PumpFor(20);
                    Equal("swap,rename,edit,again,copy,export,clear", MenuNow36(form), "o ⋯ de um dos dois lados");
                });
                WithControl3517(false, delegate(MainForm form)
                {
                    NoAdbCheck3518(form);
                    Load36(form, pc);
                    ClickControl(FormField<IconButton>(form, "btnSlotMore")); PumpFor(20);
                    Equal("record,auto,import,rename,copy,export,clear", MenuNow36(form), "o ⋯ na janela pequena");
                });
            }
            finally { DeleteMacros("controle36-pc"); }
        }

        // ---- what it says over the cards ----

        private static void TestControlNotice36()
        {
            string pc = SaveMacro(BoundMacro3518("controle36-pc"), "controle36-pc");
            try
            {
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    Load36(form, pc);
                    Do36(form, "LetNoticeGo");
                    var notice = FormField<PageNotice>(form, "fullNotice");
                    var timer = FormField<Timer>(form, "_fullNewsTimer");
                    var theme = FormField<Theme>(form, "_theme");
                    Assert(!OwnVisibleState(notice), "havia um aviso sem nada a dizer");
                    // Done: said, and it goes by itself.
                    SaidByForm36(form, "Cópia salva", theme.Text, "Ficou na Biblioteca.");
                    Assert(OwnVisibleState(notice) && notice.Text == "Cópia salva. Ficou na Biblioteca.", "o aviso não apareceu: " + notice.Text);
                    Assert(notice.Good && timer.Enabled, "o aviso de algo feito não vai embora sozinho");
                    // Refused: it stays until it is clicked.
                    InvokeForm(form, "SayFull", new[] { typeof(string) }, "Uma mensagem passageira.");
                    SaidByForm36(form, "Não consegui salvar", theme.Warning, "O disco está cheio.");
                    Assert(OwnVisibleState(notice) && !notice.Good && !timer.Enabled, "o aviso de recusa some sozinho");
                    StringContains(notice.Text, "O disco está cheio.", "o aviso anterior escondeu a falha");
                    Assert(notice.CutReport() == null, "o aviso ficou cortado: " + notice.CutReport());
                    ClickControl(notice); PumpFor(20);
                    Assert(!OwnVisibleState(notice), "o clique não fechou o aviso");
                    Do36(form, "RefreshAll");
                    Assert(!OwnVisibleState(notice), "o aviso fechado voltou sozinho");
                    // Neither "Pronto" nor what the panel says already is news.
                    SaidByForm36(form, "Pronto", theme.Text, "");
                    Assert(!OwnVisibleState(notice), "Pronto virou aviso");
                    // Said again later, it is news again.
                    SaidByForm36(form, "Não consegui salvar", theme.Warning, "O disco está cheio.");
                    Assert(OwnVisibleState(notice), "a mesma recusa, de novo, ficou muda");
                    ClickControl(notice);
                    InvokeForm(form, "SetStatus", new[] { typeof(string), typeof(Color) }, "Não consegui salvar", theme.Warning);
                    Assert(OwnVisibleState(notice) && !timer.Enabled, "repetir a mesma falha depende de mudar o detalhe");
                    InvokeForm(form, "SayFull", new[] { typeof(string) }, "Dica do Controle");
                    StringContains(notice.Text, "Não consegui salvar", "uma dica transitória escondeu uma falha de gravação");
                    Do36(form, "AddSecondSlot");
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    AddStepInMemory(form, 0);
                    using (HoldFile(pc))
                        Assert(!(bool)InvokeForm(form, "SaveSlot", new[] { typeof(int) }, 0), "o arquivo bloqueado foi alterado");
                    Assert(OwnVisibleState(notice) && !timer.Enabled && notice.Parent == Side36(form, 0),
                        "sem o aviso de falha no lado afetado");
                    StringContains(notice.Text, "Não consegui salvar", "a gravação no disco falhou sem aviso");
                    Assert((bool)InvokeForm(form, "SaveSlot", new[] { typeof(int) }, 0), "o arquivo liberado não foi salvo");
                });
            }
            finally { DeleteMacros("controle36-pc"); }
        }

        private static void SaidByForm36(MainForm form, string head, Color color, string info)
        {
            InvokeForm(form, "SetStatus", new[] { typeof(string), typeof(Color) }, head, color);
            FormField<TextLabel>(form, "lblInfo").Text = info;
            Do36(form, "RefreshFull");
        }

        private static void TestEmulatorRefusal36()
        {
            foreach (string head in new[] { "BlueStacks fechado", "BlueStacks minimizado", "BlueStacks não encontrado", "Emulador não responde" })
                Assert(MainForm.EmulatorTrouble(head), head + " não é dito como falta do emulador");
            foreach (var p in Adb.Problems) Assert(MainForm.EmulatorTrouble(p[0]), p[0] + " não é dito como falta do emulador");
            Assert(!MainForm.EmulatorTrouble("Pronto") && !MainForm.EmulatorTrouble("Janela do jogo fechada") && !MainForm.EmulatorTrouble(null), "outra coisa foi dita como falta do emulador");
            string emu = SaveMacro(StepsMacro("controle36-emu", "emulator"), "controle36-emu");
            try
            {
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    Load36(form, emu);
                    var slot = Slot(form, 0);
                    SetSlot358(slot, "RefusedWhy", "BlueStacks fechado");
                    SetSlot358(slot, "RefusedDetail", "Abra o BlueStacks.");
                    Do36(form, "RefreshAll");
                    var look = Side36(form, 0).Shown;
                    Equal("O BlueStacks não está aberto", look.State, "o que está no caminho");
                    Assert(look.Warns && look.Say.Contains("o macro continua aqui"), "a recusa não disse o que fazer: " + look.Say);
                    Equal("Procurar de novo|Escolher outro macro", look.First + "|" + look.Second, "as saídas");
                    Fits36(form, "sem o emulador");
                    // It answers: nothing is in the way any more.
                    InvokeForm(form, "EmulatorAnswered", new[] { typeof(bool) }, true); PumpFor(20);
                    Equal("", SlotString(slot, "RefusedWhy"), "o emulador respondeu e a recusa ficou");
                    // Another reason is not the emulator's to take back.
                    SetSlot358(slot, "RefusedWhy", "O disco está cheio");
                    InvokeForm(form, "EmulatorAnswered", new[] { typeof(bool) }, true); PumpFor(20);
                    Equal("O disco está cheio", SlotString(slot, "RefusedWhy"), "o emulador apagou uma recusa que não era dele");
                });
            }
            finally { DeleteMacros("controle36-emu"); }
        }

        private static void TestOtherSideRetry36()
        {
            string pc = SaveMacro(BoundMacro3518("controle36-pc"), "controle36-pc");
            string emu = SaveMacro(StepsMacro("controle36-emu", "emulator"), "controle36-emu");
            var before = Emulator.PlayersForTests;
            int calls = 0;
            try
            {
                Emulator.PlayersForTests = delegate
                {
                    System.Threading.Interlocked.Increment(ref calls);
                    return new List<Emulator.Player>();
                };
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    SupplyChipAdb(form);
                    Load36(form, pc);
                    Do36(form, "AddSecondSlot");
                    Load36(form, emu);
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    SetSlot358(Slot(form, 1), "RefusedWhy", "BlueStacks fechado");
                    Do36(form, "RefreshAll");
                    var pane = Side36(form, 1);
                    Equal("Procurar de novo", pane.Shown.First, "falta a ação de retomar a busca");
                    int old = calls;
                    SetField(typeof(MainForm), form, "_emuChecking", false);
                    ClickControl(pane.First);
                    Assert(PumpUntil(delegate { return calls > old && !FormField<bool>(form, "_emuChecking") && !FormField<bool>(form, "_emuAsked"); }, 4000),
                        "a busca no outro lado não completou");
                    Equal(0, FormField<int>(form, "_sel"), "a consulta trocou a seleção do Controle");
                    Equal("Procurar de novo", pane.Shown.First, "o botão ficou preso no estado de busca");
                    Equal("BlueStacks fechado", FormField<string>(form, "_emuChipText"), "a resposta do emulador se perdeu");
                });
            }
            finally { Emulator.PlayersForTests = before; DeleteMacros("controle36-pc", "controle36-emu"); }
        }

        private static void TestMinuteSteps36()
        {
            using (var pane = new RunPane())
            {
                Func<int, int, int> next = delegate(int v, int way) { return pane.Minutes.NextOf(v, way); };
                Equal("2,3,4,5,10,15", string.Join(",", new[] { next(1, 1), next(2, 1), next(3, 1), next(4, 1), next(5, 1), next(10, 1) }), "para cima");
                Equal("30", next(28, 1).ToString(), "de um número quebrado ao próximo múltiplo de 5");
                Equal("25,10,5,4,1", string.Join(",", new[] { next(28, -1), next(15, -1), next(10, -1), next(5, -1), next(2, -1) }), "para baixo");
            }
        }

        private static void TestRunPaneFits36()
        {
            var scene = new StepScene(BoundMacro3518("controle36-pc"));
            var looks = new Dictionary<string, RunLook>();
            looks["pronto"] = new RunLook { Name = "Farm", State = "Pronto para rodar", Note = "clica na janela do Roblox", Say = "Usa o mouse de verdade. Para parar, aperte a tecla Pause.", Key = "Pause", Mode = 1, Guides = true, Keys = true };
            looks["por um tempo, com foto e guia"] = new RunLook { Name = "Farm", State = "Pronto para rodar", Say = "Usa o mouse de verdade.", Key = "Ctrl+Alt+Shift+Scroll Lock", Mode = 1, Timed = true, Minutes = 100000, Guides = true, GuideOn = true, HasPhoto = true, Keys = true, Risky = true };
            looks["autoclique"] = new RunLook { Name = "Autoclique", Auto = true, Mode = 2, State = "Pronto para rodar", Say = "Repete o clique onde o ponteiro estiver.", Interval = 600000 };
            looks["rodando"] = new RunLook { Name = "Farm", Locked = true, Stops = true, Press = "Parar", State = "Rodando", Note = "312 voltas · 1 h 12 min", Mode = 1, Keys = true, Foot = "As outras páginas abrem quando ele parar. Assim a tecla Pause vale sempre.", Key = "Pause" };
            looks["recusado"] = new RunLook { Name = "Farm", State = "O BlueStacks não está aberto", Warns = true, Say = "Este macro foi gravado nele. Abra o BlueStacks e tente de novo; o macro continua aqui, sem mudança.", First = "Procurar de novo", Second = "Escolher outro macro", Keys = true };
            looks["sem macro"] = new RunLook { Name = "Macro novo", Bare = true, State = "Nada para rodar ainda", CanPress = false };
            looks["metade"] = new RunLook { Half = true, Name = "Um nome de macro bem comprido para caber aqui", About = "Tela do PC · Roblox · 5 passos, 2,5 s", Scene = scene, Missing = "Janela do Roblox, sem foto", State = "Pronto para rodar", Key = "Pause", Guides = true, Keys = true };
            looks["metade livre"] = new RunLook { Half = true, Blank = true, CanClose = true, Name = "Lado livre", About = "Emulador · tecla F8", BlankHead = "O que roda deste lado?", BlankWords = "Aqui entra algo do emulador de celular, como o BlueStacks: dois não podem usar o mouse ao mesmo tempo." };
            foreach (int width in new[] { 320, 340, 400, 560 })
                foreach (var kv in looks)
                    foreach (bool more in new[] { false, true })
                        using (var host = new QuietForm { ClientSize = new Size(700, 1400) })
                        using (var pane = new RunPane())
                        {
                            string what = kv.Key + (more ? ", mais opções" : "") + " em " + width + " px";
                            kv.Value.Game = "Roblox. Acompanha a janela dele."; kv.Value.GameWay = "Trocar";
                            kv.Value.Hotkeys = "Pause: rodar e parar. Scroll Lock: interromper tudo."; kv.Value.File = "Salvo hoje, 10:20. Janela de 1366 × 768.";
                            kv.Value.CanCopy = kv.Value.CanExport = kv.Value.CanUnbind = kv.Value.CanLook = true;
                            host.Controls.Add(pane);
                            pane.Width = width;
                            pane.Show(kv.Value);
                            if (more)
                            {
                                if (kv.Value.Blank || kv.Value.Bare || kv.Value.Locked) continue;
                                CallHidden(pane, "Flip", true);
                            }
                            pane.Height = pane.HeightAt(width);
                            string cut = pane.CutReport();
                            Assert(cut == null, what + ": " + cut);
                            CheckLayout(pane, what);
                        }
        }

        // ---- a flow in the Controle ----

        private static void TestFlowNow36()
        {
            var flow = BossFlow35();
            var luta = flow.Reactions[1].Next;
            var won = luta.Reactions[0];
            using (var tips = new ToolTip())
            using (var host = new QuietForm { ClientSize = new Size(900, 700) })
            using (var now = new FlowNow(tips))
            {
                host.Controls.Add(now);
                now.Size = new Size(620, now.LeastHeight + 40);
                now.Show(flow, "Enel-Portal", "3 passos, 0,24 s por volta", null);
                Equal("O que ele faz", now.HeadText, "parado");
                Equal("1 | Enel-Portal | O fluxo começa por este macro: 3 passos, 0,24 s por volta.", now.PlaceText, "por onde começa");
                Equal("Telas que ele reconhece", now.ScreensText, "as telas dele");
                Equal(6, now.Screens.Tiles.Count, "quantas telas");
                Equal("1 Enel-Portal › Tela do chefão › 2 Luta do boss", now.PathText, "o caminho inteiro");
                Assert(!OwnVisibleState(now.Look), "parado, ofereceu o diagnóstico da execução");
                Assert(now.CutReport() == null, "parado: " + now.CutReport());
                // Running, in the second stage: only what is looked for there.
                var at = new FlowNow.Moment { NodeId = luta.Id, Phase = "running" };
                at.Watched.Add(won.Id); at.Watched.Add(luta.Reactions[1].Id);
                at.Counts[won.Id] = 3;
                now.Show(flow, "Enel-Portal", "", at);
                Equal("Onde ele está", now.HeadText, "rodando");
                Equal("2 | Luta do boss | Fica repetindo e olha estas telas.", now.PlaceText, "a etapa de agora");
                Equal("Olhando 2 telas", now.ScreensText, "as telas de agora");
                Equal("Boss derrotado:3,Derrota:0", string.Join(",", new List<FlowNow.ScreenTile>(now.Screens.Tiles).ConvertAll(t => t.Name + ":" + t.Count).ToArray()), "as respostas de cada uma");
                Assert(OwnVisibleState(now.Look), "rodando, faltou o diagnóstico");
                // Answering, recovering, waiting, counting down.
                now.Show(flow, "Enel-Portal", "", MomentAt36(at, "reaction", won.Id));
                StringContains(now.PlaceText, "Apareceu Boss derrotado: respondendo.", "respondendo");
                Assert(now.Screens.Tiles[0].Busy && !now.Screens.Tiles[1].Busy, "a que responde não ficou marcada");
                now.Show(flow, "Enel-Portal", "", MomentAt36(at, "waiting", ""));
                StringContains(now.PlaceText, "Terminou o macro. Espera uma destas telas.", "o macro terminou");
                now.Show(flow, "Enel-Portal", "", MomentAt36(at, "countdown", ""));
                StringContains(now.PlaceText, "Vai começar por aqui.", "na contagem");
                var gone = new FlowNow.Moment { NodeId = flow.Reactions[0].Next.Id, Phase = "waiting" };
                gone.Watched.Add(flow.Reactions[0].Next.Reactions[0].Id);
                now.Show(flow, "Enel-Portal", "", gone);
                Equal("Espera | Nada roda até a tela dela aparecer.", now.PlaceText, "numa espera");
                Equal("Olhando 1 tela", now.ScreensText, "uma tela só");
                // Stopped again.
                now.Show(flow, "Enel-Portal", "", null);
                Equal("O que ele faz", now.HeadText, "parou");
                Assert(new List<FlowNow.ScreenTile>(now.Screens.Tiles).TrueForAll(t => t.Count == 0), "as respostas da execução anterior ficaram");
            }
        }

        private static FlowNow.Moment MomentAt36(FlowNow.Moment like, string phase, string reaction)
        {
            var m = new FlowNow.Moment { NodeId = like.NodeId, Phase = phase, ReactionId = reaction };
            m.Watched.AddRange(like.Watched);
            return m;
        }

        private static void TestFlowInControl36()
        {
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    PutFlowInSlot358(form, path);
                    PumpFor(40);
                    Equal(MainForm.FullView.One, form.CurrentFullViewForTests, "um fluxo é um só");
                    Equal("Farm do boss", FormField<FlowTitle>(form, "fullTitle").FlowName, "o nome do fluxo");
                    StringContains(FormField<TitleLine>(form, "fullLine").Words, "2 etapas, 6 reações", "quanto há nele");
                    foreach (string on in new[] { "fullTest", "fullMap", "fullMore" }) Assert(OwnVisibleState(FormField<Control>(form, on)), on + " não apareceu para um fluxo");
                    foreach (string off in new[] { "fullNew", "fullTwo", "fullSteps" }) Assert(!OwnVisibleState(FormField<Control>(form, off)), off + " apareceu para um fluxo");
                    Assert(OwnVisibleState(FormField<FlowNow>(form, "fullFlow")), "as telas do fluxo não apareceram");
                    Fits36(form, "um fluxo");
                    ClickControl(FormField<IconButton>(form, "fullTest")); PumpFor(20);
                    Equal("watch,play", MenuNow36(form), "Testar");
                    ClickControl(FormField<IconButton>(form, "fullMore")); PumpFor(20);
                    Equal("two,copy,export,clear", MenuNow36(form).Replace("-", ""), "o ⋯ de um fluxo");
                    ClickControl(FormField<IconButton>(form, "fullMap")); PumpFor(40);
                    Equal("fluxos", FormField<string>(form, "_page"), "Ver no mapa não abriu a página Fluxos");
                    Equal(path, PageField<string>(PageOf(form, "fluxos"), "_flowPath"), "Ver no mapa abriu outro fluxo");
                });
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss"); ResetFormState(); }
        }

        // ---- the small window ----

        private static void TestSmallViews36()
        {
            string pc = SaveMacro(BoundMacro3518("controle36-pc"), "controle36-pc"), emu = SaveMacro(StepsMacro("controle36-emu", "emulator"), "controle36-emu");
            try
            {
                WithControl3517(false, delegate(MainForm form)
                {
                    NoAdbCheck3518(form);
                    var welcome = FormField<ControlWelcome>(form, "fullWelcome");
                    var card = FormField<HeroCard>(form, "cardSel");
                    Assert(OwnVisibleState(welcome) && !OwnVisibleState(card), "sem nada, a janela pequena não abriu no começo");
                    Assert(welcome.CutReport() == null, "o começo não coube: " + welcome.CutReport());
                    Fits36(form, "começo, janela pequena");
                    Load36(form, pc);
                    Assert(!OwnVisibleState(welcome) && OwnVisibleState(card), "com um macro, o começo ficou");
                    var glance = FormField<StepsGlance>(form, "glance");
                    Assert(OwnVisibleState(glance) && glance.HeadWords.StartsWith("5 passos, ", StringComparison.Ordinal), "o resumo dos passos: " + glance.HeadWords);
                    Equal("5 cliques", glance.BodyWords, "o que ele faz");
                    Equal("controle36-pc", FormField<TextLabel>(form, "lblTitle").Text, "o nome");
                    var how = FormField<TextLabel>(form, "lblHow");
                    Assert(OwnVisibleState(how) && how.Text.Contains("mouse de verdade"), "não disse o que Rodar faz: " + how.Text);
                    Assert(OwnVisibleState(FormField<Control>(form, "btnAddSlot")) && !OwnVisibleState(FormField<Control>(form, "cardSlots")), "um macro só, com a lista de dois lados");
                    Fits36(form, "um macro, janela pequena");
                    // What it has to say takes the place of the hint, never both.
                    FormField<TextLabel>(form, "lblInfo").Text = "Uma frase da janela."; PumpFor(10);
                    Assert(!OwnVisibleState(how) && OwnVisibleState(FormField<Control>(form, "lblInfo")), "a frase da janela ficou por cima da dica");
                    FormField<TextLabel>(form, "lblInfo").Text = "";
                    Do36(form, "AddSecondSlot");
                    CallHidden(FormField<MacroPicker>(form, "picker"), "Close");
                    Load36(form, emu);
                    Assert(OwnVisibleState(FormField<Control>(form, "cardSlots")) && !OwnVisibleState(glance), "dois lados, sem a lista deles");
                    Equal("Lado 2", FormField<TextLabel>(form, "lblSelCap").Text, "qual lado é");
                    Fits36(form, "dois macros, janela pequena");
                    // No BlueStacks to play in: ready it is not, and it says why, once.
                    typeof(MainForm).GetField("_adb", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, null);
                    FormField<TextLabel>(form, "lblInfo").Text = "";
                    Do36(form, "RefreshAll"); PumpFor(20);
                    Equal("BlueStacks não encontrado", FormField<TextLabel>(form, "lblStatus").Text, "sem o BlueStacks, disse que está pronto");
                    Assert(OwnVisibleState(how) && how.Text.Contains("BlueStacks"), "sem o BlueStacks, não disse o que fazer: " + how.Text);
                    Assert(!OwnVisibleState(FormField<Control>(form, "lblEmu")), "disse duas vezes que falta o BlueStacks");
                    Fits36(form, "sem o BlueStacks, janela pequena");
                });
            }
            finally { DeleteMacros("controle36-pc", "controle36-emu"); }
        }

        private static void TestSmallNotice36()
        {
            WithControl3517(false, delegate(MainForm form)
            {
                NoAdbCheck3518(form);
                var welcome = FormField<ControlWelcome>(form, "fullWelcome");
                var notice = FormField<PageNotice>(form, "fullNotice");
                var theme = FormField<Theme>(form, "_theme");
                SaidByForm36(form, "Não consegui abrir este macro", theme.Warning, "O arquivo está estragado ou em uso por outro programa.");
                Assert(OwnVisibleState(notice) && notice.Parent == welcome, "a primeira página não mostrou o aviso");
                Assert(welcome.Foot > 0 && welcome.Keys.Bottom <= notice.Top, "o aviso cobriu o último atalho (" + welcome.Keys.Bottom + " e " + notice.Top + ")");
                foreach (var b in new[] { welcome.Record, welcome.Auto, welcome.Library, welcome.Import, welcome.Where, welcome.Keys })
                    Assert(!b.Bounds.IntersectsWith(notice.Bounds) && b.Top >= 0, b.Caption + " ficou sob o aviso");
                ClickControl(notice); PumpFor(20);
                Assert(!OwnVisibleState(notice) && welcome.Foot == 0, "fechado o aviso, a página não voltou ao lugar");
            });
        }

        // The mode and the speed are each macro's own: with a flow, the drawer
        // has neither. Its first macro became the other kind on the Fluxos
        // page: the app follows it, as there is no Modo to say it by.
        private static void TestFlowDrawer36()
        {
            Flow flow;
            string path = BossFlowPath35(out flow);
            string pc = SaveMacro(BoundMacro3518("controle36-pc"), "controle36-pc"), emu = SaveMacro(StepsMacro("controle36-emu", "emulator"), "controle36-emu");
            try
            {
                WithControl3517(false, delegate(MainForm form)
                {
                    NoAdbCheck3518(form);
                    Action<string, bool> rows = delegate(string what, bool macro)
                    {
                        foreach (string row in new[] { "rowMode", "rowSpeed" })
                            Equal(macro, OwnVisibleState(FormField<Control>(form, row)), what + ": " + row);
                        Assert(OwnVisibleState(FormField<Control>(form, "rowLoop")), what + ": sem Até quando");
                        Equal(macro ? "Tela do PC · 1x · até eu parar" : "Tela do PC · até eu parar", FormField<SummaryLine>(form, "btnSummary").Text, what + ": o resumo");
                        Fits36(form, what + ", com o painel aberto");
                    };
                    Load36(form, pc);
                    Drawer3517(form, true);
                    rows("um macro", true);
                    PutFlowInSlot358(form, path); PumpFor(20);
                    rows("um fluxo", false);
                    Load36(form, pc);
                    rows("o macro de volta", true);

                    var settings = FormField<Settings>(form, "_settings");
                    string one = FlowLibrary.Save(new Flow { Name = "controle36 um", Main = Path.GetFileName(pc) }, "controle36 um");
                    PutFlowInSlot358(form, one);
                    Equal("desktop", settings.Target, "o modo de um fluxo da tela do PC");
                    GoTo(form, "fluxos");
                    var changed = Flow.Load(one);
                    changed.Main = Path.GetFileName(emu);
                    FlowLibrary.SaveOver(changed, one);
                    GoTo(form, "controle"); PumpFor(20);
                    Equal("emulator", settings.Target, "o app não seguiu o modo do primeiro macro do fluxo");
                    StringContains(FormField<SummaryLine>(form, "btnSummary").Text, "Emulador", "o resumo ficou no modo de antes");
                });
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss", "controle36-pc", "controle36-emu"); ResetFormState(); }
        }

        // Opened on a screen of another scale, the texts grow after the first
        // arrangement: what was arranged by them is arranged again.
        private static void TestOpenAtScale36()
        {
            foreach (int dpi in new[] { 120, 144 }) AtDpi(dpi, delegate
            {
                WithControl3517(false, delegate(MainForm form)
                {
                    NoAdbCheck3518(form);
                    string scale = dpi * 100 / 96 + "%";
                    var welcome = FormField<ControlWelcome>(form, "fullWelcome");
                    foreach (var b in new[] { welcome.Record, welcome.Auto, welcome.Library, welcome.Import, welcome.Where, welcome.Keys })
                        Assert(b.Width >= b.NaturalWidth, "a " + scale + ", \"" + b.Caption + "\" abriu cortado: " + b.Width + " px, precisa de " + b.NaturalWidth);
                    // (At 150% this window is taller than a screen of 768.)
                    if (dpi == 120) Fits36(form, "começo a " + scale);
                });
            });
        }

        private static void TestWelcomeKeys36()
        {
            WithWide3518(Laptop3518, delegate(MainForm form)
            {
                var welcome = FormField<ControlWelcome>(form, "fullWelcome");
                FormField<HotkeyManager>(form, "_hotkeys").UnregisterAll();
                Do36(form, "RefreshAll");
                Equal("Trocar as teclas", welcome.Keys.Caption, "o início ofereceu teclas indisponíveis");
                StringContains(welcome.AccessibleDescription, "Aperte Gravar", "a tecla de gravar não estava registrada");
                StringContains(welcome.AccessibleDescription, "Aperte Rodar", "a tecla de rodar não estava registrada");
            });
            using (var host = new QuietForm { ClientSize = new Size(1200, 800) })
            using (var w = new ControlWelcome())
            {
                host.Controls.Add(w);
                w.Size = new Size(1100, 700);
                w.SetKeys("Scroll Lock", "Pause", true, true);
                Equal("Meu teclado não tem Scroll Lock ou Pause", w.Keys.Caption, "as teclas de fábrica");
                Equal("Meu jogo roda no emulador de celular", w.Where.Caption, "onde grava");
                StringContains(w.AccessibleDescription, "Aperte Scroll Lock, jogue e aperte de novo.", "como gravar");
                w.SetKeys("F6", "Pause", false, true);
                Equal("Trocar as teclas", w.Keys.Caption, "as teclas já trocadas");
                StringContains(w.AccessibleDescription, "Aperte F6, jogue e aperte de novo.", "com a tecla dela");
                w.SetKeys("", "", false, false);
                StringContains(w.AccessibleDescription, "Aperte Gravar, jogue no BlueStacks e pare quando acabar.", "sem tecla, no emulador");
                StringContains(w.AccessibleDescription, "Aperte Rodar para começar e para parar.", "sem tecla para rodar");
                foreach (var size in new[] { new Size(1100, 700), new Size(900, 560), new Size(700, 520), new Size(432, 471) })
                {
                    w.Size = size;
                    w.SetKeys("Ctrl+Alt+Scroll Lock", "Ctrl+Alt+Pause", false, true);
                    Assert(w.CutReport() == null, "em " + size + ": " + w.CutReport());
                    CheckLayout(w, "começo em " + size);
                }
            }
        }

        // ---- who plays while it takes the photos ----

        private static void TestRoundSheet36()
        {
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            Func<SheetInfo> info = delegate
            {
                var i = new SheetInfo { FlowName = "Farm do boss", Ask = "quem joga enquanto ele tira as fotos?", MeText = "Você joga e ele só tira as fotos.", MainText = "Enel-Portal joga por você.",
                                        MainNote = "Começa depois da contagem.", MeNote = "Começa quando você apertar Começar.", MainChosen = false, StopKey = "Pause" };
                i.Fact(Icons.Clock, "Até 20 minutos", "Você para quando quiser.");
                i.Fact(Icons.Folder, "Só neste computador", "Até uns 180 MB.");
                return i;
            };
            Func<SheetInfo, string, int> answer = delegate(SheetInfo i, string way)
            {
                using (var sheet = Quiet<RoundSheet>(delegate { return new RoundSheet(theme, settings, i); }))
                {
                    sheet.Show(); PumpFor(60);
                    CheckLayout(sheet, "folha de fotografar" + (i.Only.HasValue ? ", um cartão" : ""));
                    var visible = AnswerSheet36(sheet, way);
                    bool main = way == i.MainTitle && i.Only != false;
                    Assert(Array.IndexOf(visible, main ? i.MainNote : i.MeNote) >= 0, "faltou a nota do cartão selecionado");
                    Assert(Array.IndexOf(visible, main ? i.MeNote : i.MainNote) < 0, "a nota do outro cartão ficou visível");
                    return sheet.Choice;
                }
            };
            Equal(1, answer(info(), "Eu jogo"), "Eu jogo");
            Equal(2, answer(info(), "O macro joga"), "O macro joga");
            Equal(-1, answer(info(), "Cancelar"), "Cancelar");
            using (var sheet = Quiet<RoundSheet>(delegate { return new RoundSheet(theme, settings, info()); }))
            {
                sheet.Show(); PumpFor(60);
                Assert(!sheet.MainChosen, "a folha não abriu em Eu jogo");
                Equal("Farm do boss: quem joga enquanto ele tira as fotos?", sheet.AskText, "a pergunta");
                Equal("Começa quando você apertar Começar.", sheet.NoteText, "como começa");
            }
            // Asked before the sheet: only that card, and no question of it.
            foreach (bool only in new[] { false, true })
            {
                var i = info();
                i.Only = only;
                using (var sheet = Quiet<RoundSheet>(delegate { return new RoundSheet(theme, settings, i); }))
                {
                    sheet.Show(); PumpFor(60);
                    Equal(only, sheet.MainChosen, "quem joga foi escolhido antes");
                    Assert(OwnVisibleState(PageField<Control>(sheet, "_main")) == only && OwnVisibleState(PageField<Control>(sheet, "_me")) == !only, "o outro cartão ficou na folha");
                    AnswerSheet36(sheet, only ? "Eu jogo" : i.MainTitle);
                    Equal(-1, sheet.Choice, "a opção oculta pôde iniciar");
                }
                Equal(only ? 2 : 1, answer(i, only ? i.MainTitle : "Eu jogo"), "iniciar pelo único cartão disponível");
            }
        }
    }
}
