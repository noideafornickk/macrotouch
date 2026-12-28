using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.5.1 (28/09/2026): what the first test of 3.5.0 in the game asked for. A
    // recording and a rehearsal wait in the game for the record key; the last
    // step of making a reaction (the recording's window, the capture from the
    // card) is its Ação, as the card's; "Faz" became "Ação"; on the map what
    // comes after says the macro's name, and each fan's pills line up in columns.
    internal static partial class RegressionTests
    {
        private static void RunFixes351Tests()
        {
            Run("3.5.1 gravar uma rodada: espera a tecla no jogo (Pronto, nada gravado, a tecla começa e depois para; Cancelar antes; outra vaga rodando; sem a tecla, como antes)", TestTakeWaitsForKey351);
            Run("3.5.1 ensaiar: espera a tecla no jogo (Pronto; Deixou passar antes não abre; a tecla começa)", TestRehearsalWaitsForKey351);
            Run("3.5.1 folhas: Ir para o jogo e a tecla, só com a tecla de gravar", TestSheetsSayKey351);
            Run("3.5.1 gravação: o segundo passo é a Ação (Clicar, Rodar um macro, Nada), com os macros do tipo do principal", TestViewerAct351);
            Run("3.5.1 captura no jogo pelo cartão: o último passo é a Ação", TestCaptureAct351);
            Run("3.5.1 Ação no cartão e no Avançado, com retorno da escolha na gravação", TestActLabel351);
            Run("3.5.1 mapa: o depois de cada reação, com as palavras do painel (fica, recomeça, volta à etapa 1)", TestMapThenNames351);
            Run("3.5.1 mapa: as etiquetas de cada leque em colunas de uma largura", TestMapColumns351);
            Run("3.5.1 linhas: o depois com o nome do macro no Controle, e em poucas palavras numa linha", TestThenLines351);
            Run("3.5.1 faixa: a tecla esperada aparece inteira no lugar da foto (F5 grande; Scroll Lock, a padrão; combinações longas), a 100%, 125% e 150%", TestTakeBarKey351);
        }

        private static Message RecordKeyMessage(MainForm form)
        {
            return Message.Create(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdRecord, IntPtr.Zero);
        }

        private static int IndexOfItem(List<string> items, string part)
        {
            return items.FindIndex(x => x.Contains(part));
        }

        // ---------------- the key that starts ----------------

        private static void TestTakeWaitsForKey351()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            MacroLibrary.Ensure();
            var chord = Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT;
            var s = new Settings
            {
                RecordKey = new Hotkey(chord, Keys.F10),
                PlayKey = new Hotkey(chord, Keys.F11),
                PlayKey2 = new Hotkey(chord, Keys.F12),
                CountdownSec = 0,
                CompactOnPlay = false,
                Target = "desktop"
            };
            Assert(s.Save(), "settings não salvou: " + Settings.LastSaveError);
            string key = s.RecordKey.Display();
            string exe;
            using (var me = Process.GetCurrentProcess()) exe = me.MainModule.FileName;
            var main = ClientMacro("Principal", 3, Path.GetFileName(exe).ToLowerInvariant());
            main.AppExe = exe;
            SaveMacro(main, "Principal");
            string flowPath = FlowLibrary.Save(new Flow { Name = "Fluxo da tecla", Main = "Principal.json" }, "Fluxo da tecla");
            var view = new ScriptedView(Backdrop(640, 360, 81));
            MainForm.GameViewForTests = delegate { return view; };
            var cursor = Point.Empty;
            int presses = 0;
            IntPtr gameWindow = IntPtr.Zero, front = IntPtr.Zero;
            DesktopInput.SendForTests = delegate(uint flags, int dx, int dy)
            {
                if ((flags & Native.MOUSEEVENTF_ABSOLUTE) != 0)
                {
                    var vs = SystemInformation.VirtualScreen;
                    cursor = new Point(vs.Left + (int)Math.Round(dx * (vs.Width - 1) / 65535.0), vs.Top + (int)Math.Round(dy * (vs.Height - 1) / 65535.0));
                }
                if ((flags & Native.MOUSEEVENTF_LEFTDOWN) != 0) Interlocked.Increment(ref presses);
                return true;
            };
            DesktopInput.CursorForTests = delegate { return cursor; };
            DesktopInput.WindowAtForTests = delegate { return gameWindow; };
            MainForm.ForegroundForTests = delegate { return front; };
            MainForm.ToFrontForTests = delegate(IntPtr w) { front = w; };
            MainForm.ShowViewerForTests = delegate(RecordingViewer v) { return null; };
            MainForm.StartAtOnceForTests = false;
            try
            {
                using (var game = new QuietForm { ShowInTaskbar = false, Opacity = 0, Text = "Jogo de teste", ClientSize = new Size(640, 360), StartPosition = FormStartPosition.Manual })
                using (var form = new MainForm())
                {
                    var wa = Screen.PrimaryScreen.WorkingArea;
                    game.Location = new Point(wa.Left + 40, wa.Top + 20);
                    game.Show();
                    gameWindow = game.Handle;
                    form.Opacity = 0;
                    form.Show();
                    Application.DoEvents();
                    var host = (IPageHost)form;
                    var status = FormField<TextLabel>(form, "lblStatus");
                    var info = FormField<TextLabel>(form, "lblInfo");
                    var keys = FormField<HotkeyManager>(form, "_hotkeys");
                    Assert(keys != null && keys.IsOn(HotkeyManager.IdRecord), "a tecla de gravar do app não estava ativa (a prova não valeria)");
                    var slot = Slot(form, 0);
                    var player = (Player)slot.GetType().GetField("Player").GetValue(slot);
                    string why = null;
                    bool started = false;

                    // The sheet: "Ir para o jogo", and the key that starts it.
                    front = game.Handle;
                    var question = Answering("O macro joga", delegate { started = host.RecordRound(flowPath, out why); });
                    Assert(question != null, "Gravar uma rodada não abriu a folha");
                    string asked = string.Join(" | ", question);
                    StringContains(asked, "Ir para o jogo", "o botão da folha não virou Ir para o jogo");
                    Assert(!asked.Contains("Começar"), "a folha ainda diz Começar: " + asked);
                    StringContains(asked, "No jogo, aperte " + key + ": o Principal começa, e as fotos com ele.", "a folha não disse que a tecla começa");
                    Assert(started, "a gravação não foi para o jogo: " + why);
                    var take = ActiveTake(form);
                    Assert(take != null, "a gravação não abriu: " + status.Text + " · " + info.Text);
                    var bar = TakeBarOf(take);
                    var rec = TakeRecorder(take);

                    // In the game, waiting: said, the key drawn as a key, Cancelar
                    // with no key beside (the key starts, it does not stop),
                    // nothing played, no photo.
                    Assert(PumpUntil(delegate { return player.WaitingForGo; }, 3000), "a gravação não ficou esperando a tecla: " + bar.Head);
                    int pressedBefore = presses;
                    PumpFor(1200);
                    Assert(player.WaitingForGo, "a espera acabou sozinha, sem a tecla");
                    Assert(!form.Visible, "esperando a tecla, o app ficou à vista");
                    Equal("Pronto para fotografar", bar.Head, "a faixa não disse que está pronta");
                    Equal("Aperte " + key + " no jogo para começar.", bar.Detail, "a faixa não disse a tecla que começa");
                    StringContains(bar.Status, "não mexa no mouse", "no PC, a faixa não avisou que o mouse é do macro");
                    Equal(key, bar.WaitKey, "a faixa não mostrou a tecla no lugar da foto");
                    Equal("Cancelar", bar.StopCaption, "o botão da faixa não virou Cancelar");
                    Equal("", bar.StopHint, "o Cancelar mostrou a tecla, que começa em vez de parar");
                    Equal(0, rec.Now().Shots, "antes da tecla, a gravação tirou fotos");
                    Equal(pressedBefore, presses, "antes da tecla, o principal clicou");

                    // The key: it starts at once (no countdown), photos come, the main plays.
                    CallHidden(form, "WndProc", RecordKeyMessage(form));
                    Assert(PumpUntil(delegate { return !player.WaitingForGo; }, 2000), "a tecla não começou a gravação");
                    Assert(ActiveTake(form) != null, "a tecla parou a gravação em vez de começar");
                    Assert(PumpUntil(delegate { return rec.Now().Shots >= 2 && presses > pressedBefore; }, 8000),
                           "depois da tecla, a gravação não tirou fotos ou o principal não jogou: " + bar.Head + " · " + rec.Now().Shots + " fotos");
                    Assert(PumpUntil(delegate { return bar.Head.StartsWith("Fotografando"); }, 3000), "a faixa não disse que fotografa: " + bar.Head);
                    Equal("Parar", bar.StopCaption, "depois da tecla, o botão não voltou a Parar");
                    Equal(key, bar.StopHint, "depois da tecla, o Parar não mostrou a tecla que para");
                    Assert(bar.WaitKey == null, "depois da tecla, ela continuou no lugar da foto");
                    // Again: it stops, as always.
                    CallHidden(form, "WndProc", RecordKeyMessage(form));
                    // The recording goes with the flow once its last photos are written (off the window's thread).
                    Assert(PumpUntil(delegate { return ActiveTake(form) == null && !string.IsNullOrEmpty(FlowRecording(flowPath)); }, 10000),
                           "a tecla de novo não parou a gravação, ou ela não foi para o fluxo: " + status.Text + " · " + info.Text);
                    var made = RoundRecordings.Open(FlowRecording(flowPath));
                    Assert(made != null && made.Shots.Count >= 2, "a gravação começada pela tecla não ficou no fluxo");
                    Equal(0, made.Shots[0].T, "a espera contou no tempo da gravação (a primeira foto não é o segundo zero)");
                    Assert(PumpUntil(delegate { return form.Visible; }, 3000), "o app não voltou depois da gravação");
                    // Back on the Fluxos page (the recording opens there): a page lets the
                    // keys go (a name can be typed); the next recording takes them again.
                    Equal("fluxos", FormField<string>(form, "_page"), "depois da gravação, o app não foi à página do fluxo");

                    // Cancelar while it waits: nothing recorded, the flow keeps its recording.
                    front = game.Handle;
                    question = Answering("Eu jogo", delegate { started = host.RecordRound(flowPath, out why); });
                    StringContains(string.Join(" | ", question), "No jogo, aperte " + key + " quando for jogar: as fotos começam na hora.",
                                   "a folha do Eu jogo não disse a tecla");
                    take = ActiveTake(form);
                    Assert(take != null, "a segunda gravação não abriu: " + status.Text + " · " + info.Text);
                    bar = TakeBarOf(take);
                    Assert(PumpUntil(delegate { return player.WaitingForGo; }, 3000), "a segunda gravação não esperou a tecla");
                    Equal("Aperte " + key + " quando for jogar.", bar.Detail, "com você jogando, a faixa não disse quando apertar");
                    StringContains(bar.Status, "Nenhuma foto sai até lá", "a faixa não disse que nenhuma foto sai antes da tecla");
                    CallHidden(take, "Stop");   // the bar's Cancelar
                    Assert(PumpUntil(delegate { return ActiveTake(form) == null; }, 10000), "Cancelar na espera não encerrou a gravação");
                    Equal(made.Id, FlowRecording(flowPath), "Cancelar na espera mexeu na gravação do fluxo");
                    Assert(PumpUntil(delegate { return form.Visible; }, 3000), "Cancelar na espera não trouxe o app de volta");

                    // The other slot running (its macro may drive the mouse): the
                    // key keeps its one meaning there, stop everything.
                    front = game.Handle;
                    Answering("Eu jogo", delegate { started = host.RecordRound(flowPath, out why); });
                    take = ActiveTake(form);
                    Assert(take != null && PumpUntil(delegate { return player.WaitingForGo; }, 3000), "a terceira gravação não esperou a tecla");
                    SetRunning(form, 1, true);
                    try { CallHidden(form, "WndProc", RecordKeyMessage(form)); }
                    finally { SetRunning(form, 1, false); }
                    Assert(PumpUntil(delegate { return ActiveTake(form) == null; }, 10000), "com a outra vaga rodando, a tecla começou a gravação em vez de parar tudo");
                    Equal(made.Id, FlowRecording(flowPath), "a tecla com a outra vaga rodando mexeu na gravação do fluxo");
                    Assert(PumpUntil(delegate { return form.Visible; }, 3000), "o app não voltou depois de parar tudo");

                    // The key not heard (another program holds it): the start does
                    // not wait for it (on the PC such a run is refused, as it always
                    // was, for want of the emergency key; the emulator's goes on Ao
                    // rodar's countdown). Asked of the rule itself.
                    var startsByKey = typeof(MainForm).GetProperty("StartsByKey", BindingFlags.Instance | BindingFlags.NonPublic);
                    InvokeForm(form, "RegisterHotkeys", new Type[0]);   // as a recording asked on a page does first
                    Assert((bool)startsByKey.GetValue(form, null), "com a tecla ativa, o começo não esperaria por ela (a prova não valeria)");
                    keys.UnregisterAll();
                    Assert(!(bool)startsByKey.GetValue(form, null), "sem a tecla ativa, o começo esperaria por ela");
                    MainForm.StartAtOnceForTests = true;
                    Assert(!(bool)startsByKey.GetValue(form, null) && !(bool)typeof(MainForm).GetProperty("KeyToStart", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form, null),
                           "com os testes de antes, o começo esperaria pela tecla");
                }
            }
            finally
            {
                MainForm.StartAtOnceForTests = true;
                DesktopInput.SendForTests = null;
                DesktopInput.CursorForTests = null;
                DesktopInput.WindowAtForTests = null;
                MainForm.ForegroundForTests = null;
                MainForm.ToFrontForTests = null;
                MainForm.GameViewForTests = null;
                MainForm.ShowViewerForTests = null;
                ResetFormState();
            }
        }

        private static void TestRehearsalWaitsForKey351()
        {
            ResetFormState();
            FreshFlows();
            MacroLibrary.Ensure();
            var chord = Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT;
            var s = new Settings
            {
                RecordKey = new Hotkey(chord, Keys.F10),
                PlayKey = new Hotkey(chord, Keys.F11),
                PlayKey2 = new Hotkey(chord, Keys.F12),
                CountdownSec = 10,
                Target = "desktop"
            };
            Assert(s.Save(), "settings não salvou: " + Settings.LastSaveError);
            string key = s.RecordKey.Display();
            string exe;
            using (var me = Process.GetCurrentProcess()) exe = me.MainModule.FileName;
            var main = ClientMacro("Principal da janela", 3, Path.GetFileName(exe).ToLowerInvariant());
            main.AppExe = exe;
            SaveMacro(main, "Principal da janela");
            var flow = new Flow { Name = "Fluxo do ensaio", Main = "Principal da janela.json" };
            var r = new Reaction { Name = "Aviso", Act = "none", Then = "continue" };
            r.Images.Add(ImageOfSticker(Sticker(60, 30, 5), new Point(100, 100), new Size(640, 360)));
            flow.Reactions.Add(r);
            string flowPath = FlowLibrary.Save(flow, "Fluxo do ensaio");
            MainForm.StartAtOnceForTests = false;
            IntPtr front = IntPtr.Zero;
            MainForm.ForegroundForTests = delegate { return front; };
            MainForm.ToFrontForTests = delegate(IntPtr window) { front = window; };
            MainForm.GameViewForTests = delegate { return new ScriptedView(Backdrop(640, 360, 351)); };
            try
            {
                using (var game = new QuietForm { ShowInTaskbar = false, Opacity = 0, Text = "Jogo de teste", ClientSize = new Size(640, 360) })
                using (var form = new MainForm())
                {
                    game.Show();
                    front = game.Handle;
                    var handle = form.Handle;   // the keys: the start refuses without the emergency key
                    game.Activate();
                    Application.DoEvents();
                    string why = null;
                    bool started = false;
                    var question = Answering("Eu jogo", delegate { started = ((IPageHost)form).Rehearse(flowPath, out why); });
                    Assert(question != null, "Ensaiar não abriu a folha");
                    string asked = string.Join(" | ", question);
                    StringContains(asked, "Ir para o jogo", "o botão da folha do ensaio não virou Ir para o jogo");
                    StringContains(asked, "No jogo, aperte " + key + " quando for jogar", "a folha do ensaio não disse a tecla");
                    Assert(started, "o teste não começou: " + why);
                    var slot = Slot(form, 0);
                    var player = (Player)slot.GetType().GetField("Player").GetValue(slot);
                    var active = FormField<object>(form, "_activeRehearsal");
                    Assert(active != null, "o ensaio não abriu: " + FormField<TextLabel>(form, "lblStatus").Text + " · " + FormField<TextLabel>(form, "lblInfo").Text);
                    var bar = (RehearsalBar)active.GetType().GetField("_bar", Hidden).GetValue(active);
                    Func<string> statusOf = delegate { return ((TextLabel)typeof(RehearsalBar).GetField("_status", Hidden).GetValue(bar)).Text; };
                    Assert(PumpUntil(delegate { return player.WaitingForGo; }, 3000), "o ensaio não ficou esperando a tecla");
                    PumpFor(300);
                    Equal("Pronto. Aperte " + key + " quando for jogar: o teste começa na hora.", statusOf(), "a faixa do ensaio não disse que espera a tecla");
                    // "Deixou passar" before the key: nothing ran, nothing was let pass.
                    ClickControl((IconButton)typeof(RehearsalBar).GetField("_miss", Hidden).GetValue(bar));
                    PumpFor(100);
                    Assert(active.GetType().GetField("_missed", Hidden).GetValue(active) == null, "antes da tecla, Deixou passar abriu");
                    Equal("O teste ainda não começou: aperte " + key + " no jogo.", statusOf(), "Deixou passar antes da tecla não disse por quê");
                    Assert(player.WaitingForGo, "Deixou passar começou o ensaio");
                    // The key: it starts, and the bar says what the rehearsal does.
                    CallHidden(form, "WndProc", RecordKeyMessage(form));
                    Assert(PumpUntil(delegate { return !player.WaitingForGo; }, 2000), "a tecla não começou o ensaio");
                    Assert(FormField<object>(form, "_activeRehearsal") != null, "a tecla parou o ensaio em vez de começar");
                    Assert(PumpUntil(delegate { return statusOf().StartsWith("Jogue normalmente"); }, 3000), "depois da tecla, a faixa não disse o que o ensaio faz: " + statusOf());
                    // From now on the key is the rehearsal's own again ("deixou passar"), never a second start.
                    Assert(!(bool)CallHidden(form, "GoByKeyPressed"), "depois de começar, a tecla ainda seria um começo");
                    AnswerSummary("", delegate { InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 0); }, 5000);
                    Assert(player.StopAndWait(3000), "o ensaio não parou");
                }
            }
            finally
            {
                MainForm.StartAtOnceForTests = true;
                MainForm.ForegroundForTests = null;
                MainForm.ToFrontForTests = null;
                MainForm.GameViewForTests = null;
                ResetFormState();
            }
        }

        private static void TestSheetsSayKey351()
        {
            ResetFormState();
            FreshFlows();
            MacroLibrary.Ensure();
            var chord = Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT;
            var s = new Settings { RecordKey = new Hotkey(chord, Keys.F10), PlayKey = new Hotkey(chord, Keys.F11), PlayKey2 = new Hotkey(chord, Keys.F12), CountdownSec = 3, Target = "desktop" };
            Assert(s.Save(), "settings não salvou: " + Settings.LastSaveError);
            string key = s.RecordKey.Display();
            var main = ClientMacro("Principal", 3);
            SaveMacro(main, "Principal");
            var emu = new Macro { Name = "Farm", Target = "emulator", Resolution = "1280x720", Speed = 1, LoopMode = "infinite" };
            emu.Steps.Add(new Step { X = 100, Y = 100, X2 = 100, Y2 = 100, DelayAfterMs = 80 });
            var flow = new Flow { Name = "Fluxo das folhas", Main = "Principal.json" };
            MainForm.StartAtOnceForTests = false;
            try
            {
                using (var form = new MainForm())
                {
                    var handle = form.Handle;
                    Func<Macro, object> record = delegate(Macro m) { return InvokeForm(form, "RecordSheet", new[] { typeof(Flow), typeof(Macro), typeof(RoundRecording) }, flow, m, null); };
                    Func<Macro, object> rehearse = delegate(Macro m) { return InvokeForm(form, "RehearsalSheet", new[] { typeof(Flow), typeof(Macro), typeof(bool?) }, flow, m, null); };
                    Func<object, string, string> field = delegate(object info, string name) { return (string)info.GetType().GetField(name).GetValue(info); };
                    var rs = record(main);
                    Equal("Ir para o jogo", field(rs, "StartCaption"), "o botão da folha da gravação");
                    Equal("No jogo, aperte " + key + ": o Principal começa, e as fotos com ele. Depois, não mexa no mouse: ele é do macro.",
                          field(rs, "MainNote"), "a nota do principal na folha da gravação");
                    Equal("No jogo, aperte " + key + " quando for jogar: as fotos começam na hora.", field(rs, "MeNote"), "a nota do Eu jogo na folha da gravação");
                    var hs = rehearse(main);
                    Equal("Ir para o jogo", field(hs, "StartCaption"), "o botão da folha do ensaio");
                    Equal("No jogo, aperte " + key + ": o Principal começa, e o teste com ele. Depois, não mexa no mouse: ele é do macro.",
                          field(hs, "MainNote"), "a nota do principal na folha do ensaio");
                    // In the emulator the mouse is the person's: nothing said of it.
                    Equal("No jogo, aperte " + key + ": o Farm começa, e as fotos com ele.", field(record(emu), "MainNote"), "a nota do principal do emulador");
                    // With no record key: Ao rodar's countdown, as before.
                    FormField<Settings>(form, "_settings").RecordKey = new Hotkey(0, Keys.None);
                    rs = record(main);
                    Equal("Começar", field(rs, "StartCaption"), "sem tecla de gravar, a folha da gravação prometeu a tecla");
                    StringContains(field(rs, "MainNote"), "3 s depois do clique", "sem tecla de gravar, a folha não disse a contagem");
                    Equal("Começar", field(rehearse(main), "StartCaption"), "sem tecla de gravar, a folha do ensaio prometeu a tecla");
                }
            }
            finally
            {
                MainForm.StartAtOnceForTests = true;
                ResetFormState();
            }
        }

        // ---------------- the Ação when a reaction is made ----------------

        private static void TestViewerAct351()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            MacroLibrary.Ensure();
            SaveMacro(ClientMacro("Principal PC", 3), "Principal PC");
            SaveMacro(ClientMacro("Luta PC", 2), "Luta PC");
            var square = ClientMacro("Janela quadrada", 2);
            square.WindowHeight = 640;
            SaveMacro(square, "Janela quadrada");
            var emu = new Macro { Name = "Farm Emu", Target = "emulator", Resolution = "1280x720", Speed = 1, LoopMode = "infinite" };
            emu.Steps.Add(new Step { X = 100, Y = 100, X2 = 100, Y2 = 100, DelayAfterMs = 80 });
            SaveMacro(emu, "Farm Emu");
            SaveMacro(new Macro { Kind = "autoclick", Target = "desktop", IntervalMs = 100, Button = "left", Name = "Auto clique" }, "Auto clique");
            var still = Backdrop(480, 270, 95);
            var sign = Sticker(90, 40, 41);
            var rec = StillRound(12, delegate(int t) { var p = CopyOf(still); if (t >= 4 && t <= 6) Paste(p, sign, new Point(160, 60)); return p; }, DateTime.Now);
            string flowPath = FlowLibrary.Save(new Flow { Name = "Fluxo da ação", Main = "Principal PC.json", Recording = rec.Id }, "Fluxo da ação");
            Action<RecordingViewer> toAct = delegate(RecordingViewer v)
            {
                v.GoTo(rec.ShotAt(5000));
                v.StartCut();
                v.MarksForTests.Set(new Rectangle(160, 60, 90, 40), null);
                v.Recount();
                WaitCount(v, "recorte");
                Assert(v.CanNext, "o recorte não deixou seguir: " + v.VerdictText);
                v.Next();
                PumpFor(30);
            };
            // A click on the photo, with the mouse.
            Action<RecordingViewer, Point> clickPhoto = delegate(RecordingViewer v, Point p)
            {
                var frame = ViewerField<Control>(v, "_frame");
                var at = v.MarksForTests.ToView(p);
                IntPtr lp = (IntPtr)((at.Y << 16) | (at.X & 0xFFFF));
                SendMessage(frame.Handle, 0x0201, (IntPtr)1, lp);
                SendMessage(frame.Handle, 0x0202, IntPtr.Zero, lp);
                PumpFor(40);
            };
            string macroId = null;
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(120);
                    // A new reaction: the second step is the Ação, Clicar at first;
                    // no click, no Salvar. Rodar um macro: the card's list.
                    DriveViewer(form, flowPath, null, delegate(RecordingViewer v)
                    {
                        toAct(v);
                        Equal("Clicks", v.ModeName, "Próximo não foi ao segundo passo");
                        Equal("Escolha a foto,Marque o que importa,Dê um nome", string.Join(",", v.StepNames), "os passos de fazer a reação");
                        StringContains(v.AskText, "O que ele faz quando essa tela aparecer?", "o segundo passo não perguntou o que ele faz");
                        Assert(v.ActControl.Visible, "o segundo passo não mostrou a Ação");
                        Equal("Clicar,Rodar macro,Só olhar", string.Join(",", v.ActControl.Items.ToArray()), "as escolhas da Ação");   // 3.5.15 (I4)
                        Equal("clicks", v.ActNow, "uma reação nova não começou em Clicar");
                        Assert(!v.CanSave, "sem clique, com Clicar, Salvar ficou ativo");
                        StringContains(v.VerdictText, "Para não clicar, escolha Só olhar", "sem clique, o quadro não disse a outra saída");
                        CheckLayout(v, "janela da gravação no passo da Ação");
                        v.ActControl.SelectedIndex = 1;
                        Equal("macro", v.ActNow, "Rodar um macro não foi escolhido");
                        Assert(v.ActMacroControl.Visible, "Rodar um macro não mostrou a lista dos macros");
                        Assert(!v.MarksForTests.AllowClicks, "com Rodar um macro, a foto aceitou cliques");
                        string listed = string.Join(" | ", v.ActMacroControl.Items.ToArray());
                        StringContains(listed, "Luta PC", "a lista não tem o macro do PC");
                        Assert(!listed.Contains("Farm Emu"), "a lista ofereceu um macro do emulador num fluxo do PC: " + listed);
                        Assert(!listed.Contains("Auto clique"), "a lista ofereceu um autoclique: " + listed);
                        Assert(!v.CanSave, "Rodar um macro, sem o macro escolhido, deixou salvar");
                        StringContains(v.VerdictText, "Nenhum macro escolhido", "sem macro, o quadro não disse o que falta");
                        CheckLayout(v, "janela da gravação com a lista dos macros");
                        v.ActMacroControl.SelectedIndex = IndexOfItem(v.ActMacroControl.Items, "Janela quadrada");
                        Assert(!v.CanSave && v.VerdictText.Contains("noutra forma"), "aceitou o mesmo jogo em janela incompatível");
                        v.ActMacroControl.SelectedIndex = IndexOfItem(v.ActMacroControl.Items, "Luta PC");
                        Assert(v.CanSave, "com o macro escolhido, Salvar não ficou ativo");
                        StringContains(v.VerdictText, "Roda o Luta PC uma vez, quando ela aparecer.", "o quadro não disse o macro que roda");
                        using (var held = new FileStream(MacroLibrary.PathFor("Principal PC"), FileMode.Open, FileAccess.Read, FileShare.None))
                        {
                            Assert(v.Save() != null && !v.CanSave && v.VerdictText.Contains("primeiro macro"),
                                "a falha de leitura do principal validou o candidato contra ele mesmo");
                            Assert(Flow.Load(flowPath).Reactions.Count == 0, "o macro entrou sem validar o principal");
                            Assert(FlowsPage.CheckActMacro("", "Luta PC.json") == null, "um rascunho sem principal deixou de aceitar uma resposta");
                        }
                        v.ActMacroControl.SelectedIndex = 0;
                        v.ActMacroControl.SelectedIndex = IndexOfItem(v.ActMacroControl.Items, "Luta PC");
                        Assert(v.CanSave, "liberar o principal e escolher novamente não permitiu recuperar a edição");
                        var changed = ClientMacro("Luta PC", 2);
                        changed.WindowHeight = 640;
                        SaveMacro(changed, "Luta PC");
                        Assert(v.Save() != null && !v.CanSave && Flow.Load(flowPath).Reactions.Count == 0,
                            "gravou a resposta que mudou depois da escolha");
                        SaveMacro(ClientMacro("Luta PC", 2), "Luta PC");
                        v.ActMacroControl.SelectedIndex = 0;
                        v.ActMacroControl.SelectedIndex = IndexOfItem(v.ActMacroControl.Items, "Luta PC");
                        string err = v.Save();
                        Assert(err == null, "salvar com Rodar um macro falhou: " + err);
                        macroId = v.SavedReactionId;
                        return macroId;
                    });
                    var saved = Flow.Load(flowPath);
                    var made = saved.FindReaction(macroId);
                    Assert(made != null, "a reação que roda um macro não foi salva");
                    Equal("macro", made.Act, "a reação não ficou rodando o macro");
                    Equal("Luta PC.json", made.Macro, "o macro da reação");
                    Equal(0, made.Clicks.Count, "a reação que roda um macro ficou com cliques");

                    // Nada: the clicks marked stay (faint) for a way back, and are not saved.
                    string noneId = null;
                    DriveViewer(form, flowPath, null, delegate(RecordingViewer v)
                    {
                        toAct(v);
                        clickPhoto(v, new Point(205, 80));
                        Equal(1, v.MarksForTests.Clicks.Count, "o clique com o mouse não marcou");
                        Assert(v.CanSave, "com um clique, Salvar não ficou ativo");
                        v.ActControl.SelectedIndex = 2;
                        Assert(!v.MarksForTests.AllowClicks && v.MarksForTests.FaintClicks, "com Nada, a foto aceitou cliques (ou os marcados sumiram)");
                        clickPhoto(v, new Point(120, 200));
                        Equal(1, v.MarksForTests.Clicks.Count, "com Nada, um clique na foto marcou um ponto");
                        StringContains(v.VerdictText, "Nada é clicado. No fluxo, você escolhe o que vem depois dela", "com Só olhar, o passo não disse o que ela faz");
                        Assert(v.CanSave, "com Nada, Salvar não ficou ativo");
                        v.ActControl.SelectedIndex = 0;
                        Assert(v.MarksForTests.AllowClicks && !v.MarksForTests.FaintClicks, "de volta a Clicar, a foto não aceitou cliques");
                        Equal(1, v.MarksForTests.Clicks.Count, "de volta a Clicar, o clique marcado sumiu");
                        v.ActControl.SelectedIndex = 2;
                        string err = v.Save();
                        Assert(err == null, "salvar com Nada falhou: " + err);
                        noneId = v.SavedReactionId;
                        return noneId;
                    });
                    var none = Flow.Load(flowPath).FindReaction(noneId);
                    Equal("none", none.Act, "com Nada, a reação não ficou só olhando");
                    Equal(0, none.Clicks.Count, "com Nada, os cliques marcados foram salvos");

                    // Clicar with a click: as before.
                    string clickId = null;
                    DriveViewer(form, flowPath, null, delegate(RecordingViewer v)
                    {
                        toAct(v);
                        clickPhoto(v, new Point(205, 80));
                        string err = v.Save();
                        Assert(err == null, "salvar com Clicar falhou: " + err);
                        clickId = v.SavedReactionId;
                        return clickId;
                    });
                    var clicks = Flow.Load(flowPath).FindReaction(clickId);
                    Equal("clicks", clicks.Act, "com Clicar, a reação não ficou clicando");
                    Equal(1, clicks.Clicks.Count, "com Clicar, o clique não foi salvo");

                    // Another photo for the one that runs a macro: only the photo
                    // and its cut change, saved from that screen; what it runs stays.
                    string pictureBefore = Flow.Load(flowPath).FindReaction(macroId).Images[0].Png;
                    DriveViewer(form, flowPath, macroId, delegate(RecordingViewer v)
                    {
                        Equal("Cut", v.ModeName, "Trocar a foto não abriu no recorte");
                        StringContains(v.AskText, "Trocar a foto de ", "a janela não disse de quem é a foto");
                        StringContains(v.AskText, "Só a foto e o recorte mudam", "a janela não disse que o resto da reação fica");
                        Equal("Usar esta foto", v.NextCaption, "a foto trocada não se usa daqui");
                        v.MarksForTests.Set(new Rectangle(165, 62, 80, 36), null);
                        v.Recount();
                        WaitCount(v, "de novo");
                        Assert(v.CanNext, "o recorte novo não deixou seguir: " + v.VerdictText);
                        v.Next();
                        Assert(v.IsDisposed || !v.Visible, "Usar esta foto não salvou: ficou em " + (v.IsDisposed ? "" : v.ModeName + " · " + v.NoteText));
                        Equal(macroId, v.SavedReactionId, "a foto trocada não foi salva na reação dela");
                        return v.SavedReactionId;
                    });
                    var changedPhoto = Flow.Load(flowPath).FindReaction(macroId);
                    Equal(1, changedPhoto.Images.Count, "trocar a foto somou uma em vez de trocar");
                    Assert(changedPhoto.Images[0].Png != pictureBefore, "a foto trocada não ficou no arquivo");
                    Equal("macro", changedPhoto.Act, "trocar a foto mudou o que a reação faz");
                    Equal("Luta PC.json", changedPhoto.Macro, "trocar a foto tirou o macro da reação");
                    Equal(0, changedPhoto.Clicks.Count, "trocar a foto pôs cliques numa reação que roda um macro");
                }
            }
            finally
            {
                FreshFlows();
                DeleteMacros("Principal PC", "Luta PC", "Farm Emu", "Auto clique", "Janela quadrada");
                ResetFormState();
            }
        }

        private static void TestCaptureAct351()
        {
            ResetFormState();
            FreshFlows();
            MacroLibrary.Ensure();
            SaveMacro(ClientMacro("Principal PC", 3), "Principal PC");
            SaveMacro(ClientMacro("Luta PC", 2), "Luta PC");
            var emu = new Macro { Name = "Farm Emu", Target = "emulator", Resolution = "1280x720", Speed = 1, LoopMode = "infinite" };
            emu.Steps.Add(new Step { X = 100, Y = 100, X2 = 100, Y2 = 100, DelayAfterMs = 80 });
            SaveMacro(emu, "Farm Emu");
            try
            {
                var frame = Backdrop(640, 360, 31);
                Paste(frame, Sticker(70, 34, 5), new Point(200, 120));
                var list = FlowsPage.ActMacros("Principal PC.json");
                var problems = new List<string>();
                Action<bool, string> check = delegate(bool ok, string what) { if (!ok) problems.Add(what); };
                // The bar: Recortar › Ação; Clicar takes clicks, Rodar um macro its list, Nada nothing.
                var req = new CaptureRequest { Title = "Capturar no jogo · Reação 1", What = "a tela", WantClicks = true, ChooseAct = true, Act = "clicks", Macros = list, MaxClicks = 20, Frozen = frame };
                var res = RunCapture333(req, new ScriptedView(frame), delegate(CaptureBar bar, FreezeView fz)
                {
                    if (fz == null) return false;
                    fz.Set(new Rectangle(200, 120, 70, 34), new List<Point>());
                    bar.Next();
                    check(bar.StageName == "Clicks", "Próximo não levou ao último passo: " + bar.StageName);
                    check(string.Join(",", bar.StepsShown) == "Recortar,Ação", "os passos da captura: " + string.Join(",", bar.StepsShown));
                    check(bar.ActControl.Visible, "o último passo não mostrou a Ação");
                    check(bar.ActNow == "clicks" && fz.AllowsClicks, "em Clicar, a imagem não aceitou cliques");
                    check(!bar.CanSave, "sem clique, com Clicar, Salvar ficou ativo");
                    check(bar.HintText.Contains("Para não clicar, escolha Só olhar"), "sem clique, a barra não disse a outra saída: " + bar.HintText);
                    MouseOn333(fz, new Point(300, 210), new Point(300, 210));
                    check(fz.Clicks.Count == 1 && bar.CanSave, "com um clique, Salvar não ficou ativo");
                    bar.ActControl.SelectedIndex = 1;
                    check(!fz.AllowsClicks && fz.ClicksDimmed, "com Rodar um macro, a imagem aceitou cliques (ou o marcado sumiu)");
                    check(bar.ActMacroControl.Visible, "Rodar um macro não mostrou a lista");
                    string listed = string.Join(" | ", bar.ActMacroControl.Items.ToArray());
                    check(listed.Contains("Luta PC") && !listed.Contains("Farm Emu"), "a lista da captura: " + listed);
                    check(!bar.CanSave, "sem macro escolhido, Salvar ficou ativo");
                    bar.ActMacroControl.SelectedIndex = IndexOfItem(bar.ActMacroControl.Items, "Luta PC");
                    check(bar.CanSave, "com o macro, Salvar não ficou ativo");
                    // Tab as it is read: the Ação and its list, then the buttons below them.
                    int firstButton = int.MaxValue, buttons = 0;
                    foreach (Control c in bar.Controls)
                        if (c is IconButton && c.Visible) { firstButton = Math.Min(firstButton, c.TabIndex); buttons++; }
                    check(buttons > 0 && bar.ActControl.TabIndex < bar.ActMacroControl.TabIndex && bar.ActMacroControl.TabIndex < firstButton,
                          "o Tab não vai da Ação à lista e depois aos botões: Ação " + bar.ActControl.TabIndex + ", lista " + bar.ActMacroControl.TabIndex +
                          ", botões desde " + firstButton + " (" + buttons + ")");
                    CallHidden(bar, "Save");
                    return true;
                });
                Assert(problems.Count == 0, string.Join(" | ", problems.ToArray()));
                Assert(res != null, "a captura com a Ação não salvou");
                Equal("macro", res.Act, "a Ação devolvida pela captura");
                Equal("Luta PC.json", res.Macro, "o macro devolvido pela captura");
                Equal(0, res.Clicks.Count, "com Rodar um macro, a captura devolveu cliques");
                req = new CaptureRequest { Title = "Capturar no jogo · Reação 1", What = "a tela", WantClicks = true, ChooseAct = true, Act = "clicks", Macros = list, MaxClicks = 20, Frozen = frame };
                res = RunCapture333(req, new ScriptedView(frame), delegate(CaptureBar bar, FreezeView fz)
                {
                    if (fz == null) return false;
                    fz.Set(new Rectangle(200, 120, 70, 34), new List<Point> { new Point(300, 210) });
                    bar.Next();
                    bar.ActControl.SelectedIndex = 2;
                    check(bar.CanSave, "com Nada, Salvar não ficou ativo");
                    check(bar.HintText.Contains("A reação não clica"), "com Não clicar, a barra não disse o que ela faz: " + bar.HintText);
                    CallHidden(bar, "Save");
                    return true;
                });
                Assert(problems.Count == 0, string.Join(" | ", problems.ToArray()));
                Assert(res != null && res.Act == "none" && res.Clicks.Count == 0, "com Nada, a captura devolveu " + (res == null ? "nada" : res.Act + " e " + res.Clicks.Count + " cliques"));

                // From the card: the capture asks for the Ação (not "Mais uma
                // imagem"), with the card's list; what comes back is saved.
                var flow = new Flow { Name = "Fluxo da captura", Main = "Principal PC.json" };
                var r = Reaction35("Aviso", "continue");
                r.Act = "clicks";
                r.Clicks.Add(new ReactionClick { X = 50, Y = 50, DelayAfterMs = 800 });
                r.ClickRefW = 640;
                r.ClickRefH = 360;
                flow.Reactions.Add(r);
                string path = FlowLibrary.Save(flow, "Fluxo da captura");
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    CaptureRequest asked = null;
                    FlowsPage.CaptureForTests = delegate(CaptureRequest q)
                    {
                        asked = q;
                        return new CaptureResult { Frame = Backdrop(640, 360, 21), Cut = new Rectangle(100, 100, 60, 30), Act = "none" };
                    };
                    CallHidden(page, "DoCaptureLive", false);
                    Assert(asked != null && asked.ChooseAct && asked.WantClicks, "a captura pelo cartão não pediu a Ação");
                    Equal("clicks", asked.Act, "a captura não começou na Ação da reação");
                    string offered = string.Join(" | ", asked.Macros.ConvertAll(e => e.Name).ToArray());
                    Assert(offered.Contains("Luta PC") && !offered.Contains("Farm Emu"), "a lista da captura pelo cartão: " + offered);
                    var x = Flow.Load(path).Reactions[0];
                    Equal("none", x.Act, "a Ação escolhida na captura não foi salva");
                    Equal(0, x.Clicks.Count, "com Nada na captura, os cliques de antes ficaram");
                    // One more picture: no Ação asked, and what it does stays.
                    FlowsPage.CaptureForTests = delegate(CaptureRequest q)
                    {
                        asked = q;
                        return new CaptureResult { Frame = Backdrop(640, 360, 21), Cut = new Rectangle(120, 100, 60, 30) };
                    };
                    CallHidden(page, "DoCaptureLive", true);
                    Assert(!asked.ChooseAct && !asked.WantClicks, "Mais uma imagem pediu a Ação");
                    Equal("none", Flow.Load(path).Reactions[0].Act, "Mais uma imagem mudou o que a reação faz");
                    Equal(2, Flow.Load(path).Reactions[0].Images.Count, "Mais uma imagem não somou a imagem");
                });
            }
            finally
            {
                FlowsPage.CaptureForTests = null;
                FreshFlows();
                DeleteMacros("Principal PC", "Luta PC", "Farm Emu");
                ResetFormState();
            }
        }

        private static void TestActLabel351()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var card = PageField<ReactionCard>(page, "_card");
                    Equal("Fazer", PageField<TextLabel>(card, "_actCap").Text, "o cartão não usa Quando aparecer / Fazer / Depois");
                });
                var s = new Settings();
                var r = Reaction35("Aviso", "continue");
                r.Act = "clicks";
                r.Clicks.Add(new ReactionClick { X = 50, Y = 50, DelayAfterMs = 800 });
                r.ClickRefW = 640;
                r.ClickRefH = 360;
                // What comes back from the recording carries the Ação chosen there.
                var extras = new ReactionFormExtras
                {
                    MainKind = "desktop",
                    HasRecording = true,
                    Pick = delegate(Reaction working, IWin32Window owner, out string why)
                    {
                        why = null;
                        return new ReactionPick { Image = r.Images[0], Act = "macro", Macro = "Luta do boss.json", SourceMs = 1000, SourceRecording = "" };
                    }
                };
                using (var f = Quiet<ReactionForm>(delegate { return new ReactionForm(Theme.Resolve(s), s, 1, r, new List<LibraryEntry>(), null, null, extras); }))
                {
                    var label = PageField<TextLabel>(f, "_capDo");
                    Equal("Faz", label.Text, "o Avançado perdeu a indicação de ação");
                    CallHidden(f, "Pick");
                    var now = PageField<Reaction>(f, "_r");
                    Equal("macro", now.Act, "a Ação escolhida na gravação não voltou ao Avançado");
                    Equal("Luta do boss.json", now.Macro, "o macro escolhido na gravação não voltou ao Avançado");
                    Equal(0, now.Clicks.Count, "o Avançado ficou com os cliques de antes numa reação que roda um macro");
                }
            }
            finally
            {
                FreshFlows();
                DeleteMacros("Enel-Portal", "Luta do boss");
                ResetFormState();
            }
        }

        // ---------------- the map ----------------

        private static void TestMapThenNames351()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            SaveMacro(ClientMacro("Enel-Portal", 3), "Enel-Portal");
            SaveMacro(ClientMacro("Luta do boss", 2), "Luta do boss");
            var flow = BossFlow35();
            // A global that continues whatever runs, and a Só olhar's reaction that keeps looking.
            var aviso = Reaction35("Aviso global", "continue");
            aviso.Everywhere = true;
            flow.Reactions.Insert(1, aviso);
            flow.Reactions[0].Next.Reactions.Add(Reaction35("Ainda desconectado", "continue"));
            FlowLibrary.Save(flow, "Farm do boss");
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    MapComplete3515(page);   // 3.5.15: the complete map's cards say what comes after
                    Func<string, string> thenOf = delegate(string name) { return map.Rows.Find(x => x.Name == name).Then; };
                    Equal("fica na etapa", thenOf("Recompensa"), "o Fica da etapa 1");
                    Equal("volta à etapa 1", thenOf("Boss derrotado"), "a volta não disse para onde");
                    Equal("recomeça", thenOf("Derrota"), "o macro que volta ao primeiro passo");
                    Equal("volta à etapa 1", thenOf("Tela inicial"), "a volta de uma espera");
                    Equal("fica esperando", thenOf("Ainda desconectado"), "o Fica de uma espera falou de um macro");
                    Equal("fica na etapa", thenOf("Aviso global"), "o Fica de uma que vale em qualquer etapa");
                    // The panel says the same, whole.
                    ClickMap(map, map.CenterOfRow(map.Rows.FindIndex(x => x.Name == "Derrota")));
                    var card = PageField<ReactionCard>(page, "_card");
                    Equal("O macro volta ao primeiro passo", ThenWords36(card), "o cartão da Derrota");
                    StringContains(card.SayText, "Luta do boss volta ao primeiro passo.", "o cartão da Derrota não disse o nome do macro");
                    Equal("recomeça", thenOf("Derrota"), "o mapa e o cartão não dizem o mesmo");
                    // Drawn whole at 100% (the band has room for it beside what it does).
                    int rec = map.Rows.FindIndex(x => x.Name == "Recompensa");
                    map.ZoomAt(map.CenterOfRow(rec), 100.0 / map.ZoomPercent);
                    using (var bmp = new Bitmap(map.Width, map.Height)) map.DrawToBitmap(bmp, new Rectangle(0, 0, map.Width, map.Height));
                    Equal("fica na etapa", map.ThenDrawnAt(rec), "o que vem depois não coube no mapa");
                });
            }
            finally
            {
                FreshFlows();
                DeleteMacros("Enel-Portal", "Luta do boss");
                ResetFormState();
            }
        }

        private static void TestMapColumns351()
        {
            var luta = new MapNode { Id = "n1", Name = "Luta do boss", Sub = "macro · 2 passos", Loop = "repete até sair" };
            using (var map = new FlowMap { Size = new Size(1200, 560), MainName = "PC com emulador", MainSub = "primeiro macro · 5 passos", MainLoop = "repete até parar" })
            {
                map.Rows.Add(new MapRow { Id = "a", Number = 1, Name = "Reação 1", Act = "rodar Enel-Portal", Then = "continua o PC com emulador", Mark = RowMark.Ok });
                map.Rows.Add(new MapRow { Id = "b", Number = 2, Name = "Reação 2", Act = "1 clique", Then = "continua o PC com emulador" });
                map.Rows.Add(new MapRow { Id = "c", Number = 3, Name = "Reação 3", Act = "nada", Then = "para o fluxo", Stops = true });
                map.Rows.Add(new MapRow { Id = "d", Number = 4, Name = "Tela do chefão", Act = "nada", Next = luta });
                map.Rows.Add(new MapRow { Id = "e", Number = 1, Name = "Boss derrotado", Act = "rodar Comemoração com um nome comprido também", Then = "volta ao PC com emulador ↩", Node = "n1" });
                map.Rows.Add(new MapRow { Id = "f", Number = 2, Name = "Derrota", Act = "nada", Node = "n1",
                                          Then = "recomeça o Luta do boss com um nome tão comprido que nenhuma coluna o cabe inteiro" });
                using (var bmp = new Bitmap(map.Width, map.Height)) map.DrawToBitmap(bmp, new Rectangle(0, 0, map.Width, map.Height));
                Func<RectangleF, string> said = delegate(RectangleF r) { return "(" + r.Left + ", largura " + r.Width + ")"; };
                // The main's fan: every "what it does" of one width, from one place;
                // every "what comes after" too (the one that passes on has its line).
                var act0 = map.ActPillAt(0);
                Assert(!act0.IsEmpty, "a primeira linha não desenhou o que faz (a prova não valeria)");
                foreach (int i in new[] { 1, 2, 3 })
                {
                    var a = map.ActPillAt(i);
                    Assert(Math.Abs(a.Width - act0.Width) < 0.6f && Math.Abs(a.Left - act0.Left) < 0.6f,
                           "o que faz da linha " + (i + 1) + " não ficou na coluna da primeira: " + said(a) + " e " + said(act0));
                }
                var then0 = map.ThenPillAt(0);
                foreach (int i in new[] { 1, 2 })
                {
                    var t = map.ThenPillAt(i);
                    Assert(Math.Abs(t.Width - then0.Width) < 0.6f && Math.Abs(t.Left - then0.Left) < 0.6f,
                           "o que vem depois da linha " + (i + 1) + " não ficou na coluna da primeira: " + said(t) + " e " + said(then0));
                }
                Assert(map.ThenPillAt(3).IsEmpty, "a linha que passa para a Luta desenhou um depois além da linha");
                // The widest sets the column, whole when it fits: the short ones wear its width.
                Equal("continua o PC com emulador", map.ThenDrawnAt(0), "o nome do principal não coube na coluna");
                Equal("para o fluxo", map.ThenDrawnAt(2), "o texto curto mudou");
                // The branch's fan has columns of its own; a name that does not fit ends in "…".
                var e = map.ThenPillAt(4);
                var f = map.ThenPillAt(5);
                Assert(Math.Abs(e.Width - f.Width) < 0.6f && Math.Abs(e.Left - f.Left) < 0.6f, "os depois da Luta não ficaram numa coluna: " + said(e) + " e " + said(f));
                StringContains(map.ThenDrawnAt(5), "…", "o nome comprido não terminou em …");
                // Both long there: each column gets half of the room (neither eats the other).
                var ea = map.ActPillAt(4);
                Assert(Math.Abs(ea.Width - e.Width) < 1f, "com a ação e o depois longos, as colunas da Luta não dividiram o espaço: " + said(ea) + " e " + said(e));
                Assert(map.ThenDrawnAt(5).StartsWith("recomeça o Luta"), "o nome comprido não começou pelo começo: " + map.ThenDrawnAt(5));
                for (int i = 0; i < map.Rows.Count; i++)
                {
                    int level = i >= 4 ? 1 : 0;
                    Assert(map.RowRight(i) <= (level + 1) * FlowMap.CanvasW, "a linha " + (i + 1) + " passou da coluna do nível dela: " + map.RowRight(i));
                }
                // Zoomed far out (the text no smaller than it can be): what it does
                // goes first, never shown without what comes after, as before.
                map.ZoomAt(new Point(600, 280), 0.05);
                using (var bmp = new Bitmap(map.Width, map.Height)) map.DrawToBitmap(bmp, new Rectangle(0, 0, map.Width, map.Height));
                for (int i = 0; i < map.Rows.Count; i++)
                {
                    string parts = map.RowParts(i);
                    Assert(!(parts.Contains("act") && !parts.Contains("then") && !parts.Contains("next")),
                           "afastado, a linha " + (i + 1) + " mostrou o que faz sem o que vem depois (" + parts + ")");
                }
            }
        }

        // What comes after, in few words: the Controle's line when a reaction
        // acts in a run (with the macro's name), and one line of a list.
        private static void TestThenLines351()
        {
            FreshFlows();
            var main = ClientMacro("Enel-Portal", 3);
            SaveMacro(main, "Enel-Portal");
            string fightPath = SaveMacro(ClientMacro("Luta do boss", 2), "Luta do boss");
            try
            {
                var flow = BossFlow35();
                flow.Reactions[1].Next.Macro = FlowLibrary.MacroFileOf(fightPath);
                var aviso = Reaction35("Aviso global", "continue");
                aviso.Everywhere = true;
                flow.Reactions.Insert(1, aviso);
                flow.Reactions[0].Next.Reactions.Add(Reaction35("Ainda desconectado", "continue"));
                var run = new FlowRun();
                int left;
                string refusal;
                Assert(MainForm.BuildRunTree(run, flow, main, true, new Rectangle(0, 0, 640, 360), new DesktopInput(), null, Size.Empty, new List<WindowMappedInput>(), out left, out refusal),
                       "a árvore da rodada não montou: " + refusal);
                Func<string, FlowRunReaction> of = delegate(string name) { return run.AllReactions().Find(x => x.Name == name); };
                Assert(of("Aviso global").Everywhere && of("Desconectou").Everywhere, "a rodada não marcou as globais");
                Assert(!of("Recompensa").Everywhere, "a rodada marcou uma do principal como global");
                Assert(of("Ainda desconectado").InWatch && !of("Derrota").InWatch, "a rodada não marcou quem vive num Só olhar");
                Equal(" · Enel-Portal segue de onde parou", MainForm.ThenWords(of("Recompensa"), "Enel-Portal"), "o Controle, no Fica da etapa 1");
                Equal(" · Luta do boss volta ao primeiro passo", MainForm.ThenWords(of("Derrota"), "Enel-Portal"), "o Controle, no macro que volta ao primeiro passo");
                Equal(" · o que estava rodando segue de onde parou", MainForm.ThenWords(of("Aviso global"), "Enel-Portal"), "o Controle, no Fica de uma que vale em qualquer etapa");
                Equal(" · continua esperando", MainForm.ThenWords(of("Ainda desconectado"), "Enel-Portal"), "o Controle, no Fica de uma espera");
                Equal(" · o fluxo termina", MainForm.ThenWords(new FlowRunReaction { Then = "stop" }, "Enel-Portal"), "o Controle, no Termina");
                // One line of a list: the Depois's own words.
                var here = new ReactionPlace { Here = "Enel-Portal" };
                Equal("fica · o macro segue de onde parou", ReactionCard.ThenShort(new Reaction { Then = "continue" }, here), "numa linha, o Fica");
                Equal("fica · o macro volta ao primeiro passo", ReactionCard.ThenShort(new Reaction { Then = "restart" }, here), "numa linha, o macro que volta ao primeiro passo");
                Equal("termina", ReactionCard.ThenShort(new Reaction { Then = "stop" }, here), "numa linha, o Termina");
                Equal("fica · o que estava rodando continua", ReactionCard.ThenShort(new Reaction { Then = "continue", Everywhere = true }, new ReactionPlace { Here = "Enel-Portal", Global = true }), "numa linha, uma que vale em qualquer etapa");
                Equal("fica · continua esperando", ReactionCard.ThenShort(new Reaction { Then = "continue" }, new ReactionPlace { HereWatch = true }), "numa linha, uma espera");
            }
            finally
            {
                FreshFlows();
                DeleteMacros("Enel-Portal", "Luta do boss");
            }
        }

        // The key waited for, in place of the photo: whole whatever its name, at
        // every scale, and a short one in the largest letters. The recording's
        // bar says it too, with the key, and nothing there is cut.
        private static void TestTakeBarKey351()
        {
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            uint three = Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_ALT;
            var keys = new[]
            {
                new Hotkey(0, Keys.F5).Display(),
                new Hotkey(0, Keys.Scroll).Display(),          // the default key
                new Hotkey(Native.MOD_CONTROL, Keys.PageDown).Display(),
                new Hotkey(three, Keys.F10).Display(),
                new Hotkey(three, Keys.Snapshot).Display()     // the longest name, with every modifier one sets
            };
            Equal("Scroll Lock", keys[1], "a tecla padrão (a prova é sobre ela)");
            Equal("Scroll Lock", settings.RecordKey.Display(), "a tecla de gravar padrão mudou (a prova é sobre ela)");
            Action<string> check = delegate(string at)
            {
                using (var bar = new TakeBar(theme, settings, "Fluxo da faixa", keys[1]))
                {
                    bar.Show();
                    PumpFor(40);
                    // Drawn as before (the largest letters on one line, in the
                    // widest key there was room for), the default key is cut.
                    Assert(!Draw.FitsBox(keys[1], Fonts.Status, new Size(bar.LogicalToDeviceUnits(112 - 8), bar.LogicalToDeviceUnits(40)), false),
                           "a " + at + ", Scroll Lock coube nas letras maiores: a prova não valeria");
                    foreach (var key in keys)
                    {
                        bar.SetState("Pronto para fotografar", "Aperte " + key + " no jogo para começar.",
                                     "Com o " + key + ", o Enel-Portal começa, e as fotos com ele. Depois, não mexa no mouse: ele é do macro.",
                                     false, false, true);
                        bar.SetCountdown(0, key);
                        PumpFor(20);
                        Equal(key, bar.WaitKey, "a " + at + ", a faixa não mostrou a tecla no lugar da foto");
                        float points;
                        bool lines;
                        Assert(bar.KeyShownWhole(out points, out lines), "a " + at + ", a tecla " + key + " não apareceu inteira no lugar da foto (" + points + " pt)");
                        if (key == keys[0]) Assert(points >= 15.9f && !lines, "a " + at + ", o F5 não ficou nas letras maiores (" + points + " pt)");
                        CheckLayout(bar, "faixa esperando " + key + " a " + at);
                    }
                }
            };
            check("100%");
            foreach (var at in new[] { new { Dpi = 120.0, Scale = 1.25f }, new { Dpi = 144.0, Scale = 1.5f } })
                AtDpi(at.Dpi, delegate
                {
                    try
                    {
                        Draw.TextScale = at.Scale;
                        check((int)(at.Scale * 100) + "%");
                    }
                    finally { Draw.TextScale = 1f; }
                });
        }
    }
}
