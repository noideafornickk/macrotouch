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
    // 3.3: "Fotografar uma rodada" from the flow's page, through a real run.
    internal static partial class RegressionTests
    {
        private static object ActiveTake(MainForm form) { return FormField<object>(form, "_activeTake"); }

        private static RoundRecorder TakeRecorder(object take)
        {
            return (RoundRecorder)take.GetType().GetProperty("Recorder").GetValue(take, null);
        }

        // Windows starts to shut down (the app gets ready to go: its window
        // hidden, as a take leaves it) and then does not: the app shows again,
        // never left without a window, and says to open it again.
        private static void TestShutdownGivenUp()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    form.Hide();
                    var shutdown = new FormClosingEventArgs(CloseReason.WindowsShutDown, false);
                    InvokeForm(form, "OnClosingForm", new[] { typeof(FormClosingEventArgs) }, shutdown);
                    PumpFor(50);
                    Assert(!shutdown.Cancel, "o app segurou o desligamento do Windows");
                    Assert(!form.Visible, "a janela voltou antes de o Windows desistir (a prova não valeria)");
                    SendMessage(form.Handle, 0x0016 /* WM_ENDSESSION */, IntPtr.Zero, IntPtr.Zero);
                    PumpFor(100);
                    Assert(form.Visible, "o Windows desistiu de desligar e o app ficou sem janela nenhuma");
                    StringContains(FormField<TextLabel>(form, "lblInfo").Text, "feche e abra de novo", "o app não disse o que fazer");
                    form.Close();
                }
            }
            finally { ResetFormState(); }
        }

        private static TakeBar TakeBarOf(object take)
        {
            return (TakeBar)take.GetType().GetProperty("BarForTests", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(take, null);
        }

        private static string FlowRecording(string flowPath) { return Flow.Load(flowPath).Recording; }

        private static object NewTake(MainForm form, int slot, string flowPath, bool mainPlays)
        {
            var type = typeof(MainForm).GetNestedType("RoundTake", BindingFlags.NonPublic);
            return Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                                            new object[] { form, slot, flowPath, mainPlays }, null);
        }

        private static void TestRecordRound()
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
            string exe;
            using (var me = Process.GetCurrentProcess()) exe = me.MainModule.FileName;
            var main = ClientMacro("Principal", 3, Path.GetFileName(exe).ToLowerInvariant());
            // Three clicks low and one high, in the middle: the edge the
            // bar tries first (the top) has a click too, and it must go elsewhere.
            main.Steps.Add(new Step { X = 320, Y = 40, X2 = 320, Y2 = 40, DelayAfterMs = 80 });
            main.AppExe = exe;
            SaveMacro(main, "Principal");
            // What the slot holds before (3.3.1): it has it again after each recording.
            var before = main.Clone();
            before.Name = "Vaga antes";
            string beforePath = SaveMacro(before, "Vaga antes");
            // The flow has a recording from before: the new one takes its place.
            var old = MakeRecordingAt(DateTime.Now.AddMinutes(-30), 71);
            var flow = new Flow { Name = "Fluxo gravado", Main = "Principal.json" };
            flow.Recording = old.Id;
            string flowPath = FlowLibrary.Save(flow, "Fluxo gravado");
            var view = new ScriptedView(Backdrop(640, 360, 81));
            var sticker = Sticker(80, 40, 7);
            MainForm.GameViewForTests = delegate { return view; };
            long oldMax = RoundRecorder.MaxBytes, oldLimit = RoundRecorder.LimitMs;
            // Nothing real is sent and no window really goes in front: the test
            // stands in for the mouse, the cursor, the window under it (the
            // game, always) and the window in front (`front`).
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
            var toFront = new List<IntPtr>();
            MainForm.ToFrontForTests = delegate(IntPtr w) { lock (toFront) toFront.Add(w); front = w; };
            // The recording's window opens by itself at the end: counted, not shown.
            var viewed = new List<string>();
            string openedTarget = null;
            MainForm.ShowViewerForTests = delegate(RecordingViewer v) { openedTarget = v.TargetNode; viewed.Add(v.Text); return null; };
            try
            {
                using (var game = new QuietForm { ShowInTaskbar = false, Opacity = 0, Text = "Jogo de teste", ClientSize = new Size(640, 360), StartPosition = FormStartPosition.Manual })
                using (var other = new QuietForm { ShowInTaskbar = false, Opacity = 0, Text = "Outra janela", ClientSize = new Size(200, 100) })
                using (var form = new MainForm())
                {
                    // The game near the top of the screen: there is room below it for the bar.
                    var wa = Screen.PrimaryScreen.WorkingArea;
                    game.Location = new Point(wa.Left + 40, wa.Top + 20);
                    game.Show();
                    gameWindow = game.Handle;
                    other.Show();
                    form.Opacity = 0;
                    form.Show();
                    Application.DoEvents();
                    var host = (IPageHost)form;
                    var status = FormField<TextLabel>(form, "lblStatus");
                    var info = FormField<TextLabel>(form, "lblInfo");
                    string why;
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, beforePath);
                    Action slotIsBack = delegate
                    {
                        var s0 = Slot(form, 0);
                        Assert(!SlotHasFlow(s0), "depois da gravação a vaga ficou com o fluxo");
                        Assert(string.Equals(SlotString(s0, "Path"), beforePath, StringComparison.OrdinalIgnoreCase),
                               "depois da gravação a vaga não voltou ao que tinha (" + SlotString(s0, "Path") + ")");
                        Equal("", FormField<Settings>(form, "_settings").Slot1Flow, "o fluxo ficou na vaga guardada nas configurações");
                    };

                    // The other slot running: refused, and said.
                    SetRunning(form, 1, true);
                    Assert(!host.RecordRound(flowPath, out why), "gravar com a outra vaga rodando não foi recusado");
                    StringContains(why, "Há outro macro rodando", "a recusa não disse que a outra vaga roda");
                    SetRunning(form, 1, false);

                    // Asked who plays; the question says the old recording is
                    // replaced. The start brings the game to the front (here the
                    // game is a window of this process, as the app is: the app
                    // in front would pass for the game).
                    front = game.Handle;
                    bool started = false;
                    var question = Answering("O macro joga", delegate { started = host.RecordRound(flowPath, out why, "ramo-antigo"); });
                    Assert(question != null, "Gravar uma rodada não perguntou quem joga");
                    string asked = string.Join(" | ", question);
                    StringContains(asked, "Fluxo gravado: quem joga enquanto ele tira as fotos?", "a folha não disse o que pergunta");
                    StringContains(asked, "Fotografar uma rodada · Fluxo gravado", "a folha não disse de qual fluxo é");
                    StringContains(asked, "Até 1 foto por segundo", "a folha não disse quantas fotos tira");
                    StringContains(asked, "por até 20 minutos", "a folha não disse até quando grava");
                    StringContains(asked, "As novas tomam o lugar delas quando você terminar; se a rodada parar sozinha, as de antes ficam.", "a folha não disse que a gravação de antes é trocada");
                    Assert(started, "a gravação não começou: " + why);
                    var take = ActiveTake(form);
                    Assert(take != null, "o Rodar da vaga não abriu a gravação: " + status.Text + " · " + info.Text);
                    Assert(FormField<object>(form, "_pendingTake") == null, "a gravação ficou pendente depois de começar");
                    Assert(!form.Visible, "a janela do app ficou à vista durante a gravação");
                    Assert(toFront.Contains(game.Handle), "a gravação não pôs o jogo na frente quando começou");
                    var bar = TakeBarOf(take);
                    Assert(bar != null && !bar.IsDisposed && bar.Visible, "a faixa da gravação não abriu");
                    // Never over a click of the main macro (one there would stop the run).
                    WindowGeometrySnapshot geo;
                    Assert(WindowGeometry.TryCapture(game.Handle, out geo), "não consegui medir o jogo de teste");
                    var client = geo.ClientBounds;
                    foreach (var st in main.Steps)
                    {
                        var at = new Point(client.Left + st.X - main.WindowLeft, client.Top + st.Y - main.WindowTop);
                        Assert(!bar.Bounds.Contains(at), "a faixa da gravação ficou por cima de um clique do macro (" + at + " em " + bar.Bounds + ")");
                    }
                    var rec = TakeRecorder(take);
                    int pressedBefore = presses;
                    Assert(PumpUntil(delegate { return rec.Now().Shots >= 2; }, 8000),
                           "a gravação não tirou fotos: " + bar.Head + " · " + bar.Status + " · " + status.Text + " · " + info.Text);
                    view.Show("aviso", sticker, new Point(300, 150));
                    Assert(PumpUntil(delegate { return rec.Now().Shots >= 4; }, 8000), "a gravação parou de tirar fotos: " + bar.Head + " · " + bar.Status);
                    StringContains(bar.Head, "Fotografando · 0:0", "a faixa não disse que grava");
                    StringContains(bar.Detail, " fotos · ", "a faixa não disse quantas fotos e quanto ocupam");
                    StringContains(bar.Detail, "o Principal joga; você só olha", "a faixa não disse quem joga");
                    Equal(s.RecordKey.Display(), bar.StopHint, "o Parar da faixa não mostrou a tecla que para");
                    Assert(bar.StopEnabled, "o Parar da faixa não está ativo");
                    // 3.3.1: whose round it is, the last photo, how far to the 20 minutes.
                    Equal("Fluxo gravado", bar.Bar.Title, "a faixa não disse de qual fluxo é a gravação");
                    Equal(Icons.Flow, bar.Bar.Badge, "a faixa não tem o ícone dos fluxos");
                    Assert(PumpUntil(delegate { return bar.HasPhoto; }, 3000), "a faixa não mostrou a última foto");
                    Assert(bar.Progress > 0 && bar.Progress < 1, "a faixa não mostrou quanto falta para o limite (" + bar.Progress + ")");
                    Assert(presses > pressedBefore, "o principal não jogou enquanto gravava (nenhum clique)");
                    // Dragged over a click of the main macro: it says so (that click
                    // would land on it and stop the recording); dragged off, it does not.
                    var setPlaced = typeof(TakeBar).GetProperty("UserPlaced").GetSetMethod(true);
                    var firstClick = new Point(client.Left + main.Steps[0].X - main.WindowLeft, client.Top + main.Steps[0].Y - main.WindowTop);
                    var placedAt = bar.Location;
                    setPlaced.Invoke(bar, new object[] { true });
                    bar.Location = new Point(firstClick.X - bar.Width / 2, firstClick.Y - bar.Height / 2);
                    CallHidden(take, "Place");
                    CallHidden(take, "ShowState");
                    Assert(System.Text.RegularExpressions.Regex.IsMatch(bar.Status, "A faixa cobre (um clique|[2-9] cliques|[1-9][0-9]+ cliques) do Principal"), "arrastada sobre um clique, a faixa não avisou: " + bar.Status);
                    bar.Location = placedAt;
                    CallHidden(take, "Place");
                    CallHidden(take, "ShowState");
                    Assert(!bar.Status.Contains("A faixa cobre"), "arrastada para fora, a faixa continuou avisando: " + bar.Status);
                    // Placed by itself where no spot is free of clicks (the game on the
                    // whole screen, clicks at its top and at its foot): it says so too.
                    setPlaced.Invoke(bar, new object[] { false });
                    var clicksField = take.GetType().GetField("_clicks", BindingFlags.Instance | BindingFlags.NonPublic);
                    var areaAt = take.GetType().GetField("_areaAt", BindingFlags.Instance | BindingFlags.NonPublic);
                    var keptClicks = clicksField.GetValue(take);
                    var gameBounds = game.Bounds;
                    clicksField.SetValue(take, new List<PointF> { new PointF(0.5f, 0.03f), new PointF(0.5f, 0.97f) });
                    game.Bounds = Screen.PrimaryScreen.WorkingArea;
                    areaAt.SetValue(take, DateTime.MinValue);
                    CallHidden(take, "Place");
                    CallHidden(take, "ShowState");
                    Assert(System.Text.RegularExpressions.Regex.IsMatch(bar.Status, "A faixa cobre (um clique|[2-9] cliques|[1-9][0-9]+ cliques) do Principal"), "sem lugar livre de cliques, a faixa não avisou: " + bar.Status);
                    clicksField.SetValue(take, keptClicks);
                    game.Bounds = gameBounds;
                    areaAt.SetValue(take, DateTime.MinValue);
                    CallHidden(take, "Place");
                    CallHidden(take, "ShowState");
                    Assert(!bar.Status.Contains("A faixa cobre"), "de volta ao lugar, a faixa continuou avisando: " + bar.Status);

                    // Parar: the recording goes with the flow in the place of
                    // the old one (deleted), and the app comes back.
                    CallHidden(take, "Stop");
                    Assert(PumpUntil(delegate { return ActiveTake(form) == null && FlowRecording(flowPath) != old.Id; }, 10000),
                           "Parar não guardou a gravação no fluxo: " + status.Text + " · " + info.Text);
                    var made = RoundRecordings.Open(FlowRecording(flowPath));
                    Assert(made != null && made.Finished, "a gravação do fluxo não abre");
                    Assert(made.Shots.Count >= 4, "a gravação guardou " + made.Shots.Count + " fotos");
                    Equal("main", made.WhoPlays, "quem jogou");
                    Equal("parada por você", made.EndReason, "o motivo do fim");
                    Equal("Fluxo gravado", made.FlowName, "o fluxo da gravação");
                    Equal("desktop", made.Target, "o modo da gravação");
                    Equal(0, made.Shots[0].T, "a primeira foto não é o segundo zero da gravação");
                    Assert(!RoundRecordings.Exists(old.Id) && !Directory.Exists(old.Folder), "a gravação de antes ficou");
                    var last = made.LoadPixels(made.Shots.Count - 1);
                    Assert(ImageFind.ScoreAt(last, new Point(300, 150), sticker) >= ImageFind.DefaultMinScore, "o que apareceu no jogo não está na última foto");
                    Assert(form.Visible, "o app não voltou depois da gravação");
                    Assert(bar.IsDisposed, "a faixa ficou aberta");
                    Equal("Fotos da rodada prontas", status.Text, "a manchete depois da gravação");
                    Equal("Fotos da rodada · Fluxo gravado", Joined(viewed), "a janela da gravação não abriu sozinha no fim (ou abriu outra)");
                    Equal("ramo-antigo", openedTarget, "a rodada perdeu a caixa solicitada antes de reabrir");
                    StringContains(info.Text, " fotos · ", "a linha de baixo não disse o que foi gravado");
                    slotIsBack();

                    // "Eu jogo": the bar stays out of the game (the person's
                    // clicks would land on it). Another window goes in front
                    // while the first look is taken (the run checks the front
                    // only before it looks): that look is refused by the
                    // recording itself, then the run pauses until the game is
                    // back. Nothing of the other window goes in, and the flow
                    // keeps the recording it has.
                    var otherHandle = other.Handle;
                    int switched = 0;
                    view.BeforeGrab = delegate { if (Interlocked.Exchange(ref switched, 1) == 0) front = otherHandle; };
                    front = game.Handle;
                    question = Answering("Eu jogo", delegate { started = host.RecordRound(flowPath, out why); });
                    Assert(started, "a gravação \"Eu jogo\" não começou: " + why);
                    take = ActiveTake(form);
                    Assert(take != null, "\"Eu jogo\" não abriu a gravação: " + status.Text + " · " + info.Text);
                    Assert(!(bool)take.GetType().GetField("MainPlays").GetValue(take), "\"Eu jogo\" virou o principal jogando");
                    rec = TakeRecorder(take);
                    bar = TakeBarOf(take);
                    Assert(WindowGeometry.TryCapture(game.Handle, out geo), "não consegui medir o jogo de teste");
                    Assert(!bar.Bounds.IntersectsWith(geo.ClientBounds), "com você jogando, a faixa ficou por cima do jogo (" + bar.Bounds + " em " + geo.ClientBounds + ")");
                    Assert(PumpUntil(delegate { return switched == 1 && bar.Head.StartsWith("Pausado"); }, 8000),
                           "a olhada com a outra janela na frente não aconteceu, ou o fluxo não pausou: " + bar.Head + " · " + bar.Status);
                    PumpFor(600);
                    Equal(0, rec.Now().Shots, "com outra janela na frente, a gravação guardou fotos");
                    StringContains(bar.Status, "As fotos esperam", "a faixa não disse que a gravação espera o jogo");
                    StringContains(bar.Status, "Outra janela", "a faixa não disse por que pausou");
                    string recFolder = rec.Folder;
                    CallHidden(take, "Stop");
                    Assert(PumpUntil(delegate { return ActiveTake(form) == null && status.Text == "Nenhuma foto guardada"; }, 10000),
                           "parar sem fotos não disse que nada foi gravado: " + status.Text + " · " + info.Text);
                    StringContains(info.Text, "jogo na frente", "a linha de baixo não disse por que nada foi gravado");
                    StringContains(info.Text, "As fotos de antes continuam no fluxo", "a linha de baixo não disse que a de antes ficou");
                    Equal(made.Id, FlowRecording(flowPath), "uma gravação vazia trocou a do fluxo");
                    Assert(RoundRecordings.Exists(made.Id), "uma gravação vazia apagou a do fluxo");
                    Assert(!Directory.Exists(recFolder), "a gravação vazia deixou a pasta");
                    Equal(1, viewed.Count, "sem nada gravado, a janela da gravação abriu");
                    slotIsBack();
                    view.BeforeGrab = null;

                    // A limit (the size, here): it stops by itself, says why,
                    // and what was recorded goes with the flow. Every look sees
                    // the sticker somewhere else: every photo is a new one.
                    int grab = 0;
                    view.BeforeGrab = delegate { grab++; view.Show("pisca", sticker, new Point(40 + (grab % 20) * 10, 40)); };
                    RoundRecorder.MaxBytes = 1;
                    front = game.Handle;
                    Answering("O macro joga", delegate { started = host.RecordRound(flowPath, out why); });
                    Assert(started, "a gravação do limite não começou: " + why);
                    Assert(PumpUntil(delegate { return ActiveTake(form) == null && FlowRecording(flowPath) != made.Id; }, 10000),
                           "o limite não parou a gravação: " + status.Text + " · " + info.Text);
                    view.BeforeGrab = null;
                    RoundRecorder.MaxBytes = oldMax;
                    var limited = RoundRecordings.Open(FlowRecording(flowPath));
                    Assert(limited != null, "a gravação que parou no limite não ficou no fluxo");
                    StringContains(limited.EndReason, "chegou a", "o motivo guardado do limite");
                    StringContains(info.Text, "terminou: chegou a", "a linha de baixo não disse que o limite parou a gravação");
                    Assert(!RoundRecordings.Exists(made.Id), "a gravação de antes do limite ficou");

                    // The bar's clock: with no look coming (another window in
                    // front after the first photo, the run paused), the
                    // recording still stops at its time limit (shortened
                    // here), and what it has goes with the flow.
                    RoundRecorder.LimitMs = 1500;
                    int looks = 0;
                    view.BeforeGrab = delegate { if (Interlocked.Increment(ref looks) == 2) front = otherHandle; };
                    front = game.Handle;
                    Answering("O macro joga", delegate { started = host.RecordRound(flowPath, out why); });
                    Assert(started, "a gravação do relógio não começou: " + why);
                    Assert(PumpUntil(delegate { return ActiveTake(form) == null && FlowRecording(flowPath) != limited.Id; }, 8000),
                           "com o jogo fora da frente, o relógio da faixa não parou a gravação no limite: " + status.Text + " · " + info.Text);
                    view.BeforeGrab = null;
                    RoundRecorder.LimitMs = oldLimit;
                    var timed = RoundRecordings.Open(FlowRecording(flowPath));
                    Assert(timed != null, "a gravação que parou no relógio não ficou no fluxo");
                    Equal("chegou a 20 minutos", timed.EndReason, "o motivo guardado do relógio");
                    Equal(1, timed.Shots.Count, "a gravação do relógio guardou fotos com outra janela na frente");
                    Assert(!RoundRecordings.Exists(limited.Id), "a gravação de antes do relógio ficou");
                    limited = timed;

                    // Too little disk: it does not start, says why, and the app stays.
                    RoundRecorder.FreeSpaceForTests = delegate { return 100L * 1024 * 1024; };
                    front = game.Handle;
                    Answering("O macro joga", delegate { started = host.RecordRound(flowPath, out why); });
                    RoundRecorder.FreeSpaceForTests = null;
                    Assert(ActiveTake(form) == null && FormField<object>(form, "_pendingTake") == null, "com o disco quase cheio, a gravação começou ou ficou pendente");
                    Equal("As fotos não começaram", status.Text, "a manchete da recusa do disco");
                    StringContains(info.Text, "livres no disco", "a recusa do disco não disse o espaço");
                    Assert(form.Visible, "a recusa do disco escondeu o app");
                    Equal(limited.Id, FlowRecording(flowPath), "a recusa do disco mexeu na gravação do fluxo");
                    slotIsBack();

                    // A recording asked for another flow (the slot changed
                    // since) is not this run's: Rodar starts an ordinary run
                    // (of the flow, put in the slot as "Usar na vaga" does).
                    var useArgs = new object[] { flowPath, null };
                    Assert((bool)InvokeForm(form, "LoadFlowIntoSelected", new[] { typeof(string), typeof(string).MakeByRefType() }, useArgs),
                           "o fluxo não entrou na vaga: " + useArgs[1]);
                    // Rodar is on the Controle (on a page in front, the keys are the page's).
                    GoTo(form, "controle");
                    typeof(MainForm).GetField("_pendingTake", Hidden).SetValue(form, NewTake(form, 0, Path.Combine(FlowLibrary.Dir, "outro.json"), true));
                    front = game.Handle;
                    InvokeForm(form, "StartPlaying", new[] { typeof(int) }, 0);
                    var slot = Slot(form, 0);
                    var player = (Player)slot.GetType().GetField("Player").GetValue(slot);
                    try
                    {
                        Assert((bool)slot.GetType().GetField("Running").GetValue(slot), "o Rodar comum não começou: " + status.Text + " · " + info.Text);
                        Assert(ActiveTake(form) == null, "uma gravação pedida para outro fluxo virou a gravação desta rodada");
                        Assert(FormField<object>(form, "_pendingTake") == null, "a gravação de outro fluxo ficou pendente");
                        Assert(form.Visible, "uma rodada comum escondeu o app");
                    }
                    finally
                    {
                        player.Stop();
                        Assert(player.StopAndWait(3000), "a rodada comum não parou");
                        PumpFor(100);
                    }
                    Equal(limited.Id, FlowRecording(flowPath), "uma rodada comum mexeu na gravação do fluxo");

                    // The app closing during a take (the Task Manager, say):
                    // what was recorded is kept, with the flow.
                    front = game.Handle;
                    Answering("O macro joga", delegate { started = host.RecordRound(flowPath, out why); });
                    take = ActiveTake(form);
                    Assert(take != null, "a última gravação não começou: " + status.Text + " · " + info.Text);
                    rec = TakeRecorder(take);
                    Assert(PumpUntil(delegate { return rec.Now().Shots >= 2; }, 8000), "a última gravação não tirou fotos");
                    MainForm.ClosingPromptForTests = delegate { return DialogResult.Yes; };
                    form.Close();
                    PumpFor(50);
                    var kept = RoundRecordings.Open(FlowRecording(flowPath));
                    Assert(kept != null && kept.Id != limited.Id, "fechar o app no meio da gravação perdeu o que foi gravado");
                    Equal("o MacroTouch fechou", kept.EndReason, "o motivo de quando o app fecha");
                    Assert(kept.Shots.Count >= 2, "fechar o app guardou " + kept.Shots.Count + " fotos");
                }
            }
            finally
            {
                DesktopInput.SendForTests = null;
                DesktopInput.CursorForTests = null;
                DesktopInput.WindowAtForTests = null;
                MainForm.ForegroundForTests = null;
                MainForm.ToFrontForTests = null;
                MainForm.GameViewForTests = null;
                MainForm.ClosingPromptForTests = null;
                MainForm.ShowViewerForTests = null;
                RoundRecorder.MaxBytes = oldMax;
                RoundRecorder.LimitMs = oldLimit;
                RoundRecorder.FreeSpaceForTests = null;
                FreshRecordingsDir();
                FreshFlows();
                DeleteMacros("Principal", "Vaga antes");
                ResetFormState();
            }
        }

        // A recording asked for and let go (Rodar pressed again while the
        // emulator is asked, every wait cancelled, the emergency key) is not
        // the next run; one asked for one slot is never the other's; and a
        // slot has one thing asked for at a time (a rehearsal or a recording).
        private static void TestPendingTakeLetGo()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(120);
                    var takes = typeof(MainForm).GetField("_pendingTake", Hidden);
                    var rehearsals = typeof(MainForm).GetField("_pendingRehearsal", Hidden);
                    var rehType = typeof(MainForm).GetNestedType("Rehearsal", BindingFlags.NonPublic);
                    Func<int, object> rehearsal = delegate(int index)
                    {
                        return Activator.CreateInstance(rehType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                                                        new object[] { form, index, "x.json", true }, null);
                    };
                    var probes = FormField<int[]>(form, "_playProbe");
                    takes.SetValue(form, NewTake(form, 0, "x.json", true));
                    probes[0] = 7;
                    InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 0);
                    Assert(takes.GetValue(form) == null, "Rodar cancelado deixou a gravação pendente");
                    takes.SetValue(form, NewTake(form, 0, "x.json", true));
                    probes[0] = 8;
                    InvokeForm(form, "CancelProbes", new[] { typeof(string) }, "Cancelado");
                    Assert(takes.GetValue(form) == null, "cancelar as esperas deixou a gravação pendente");
                    takes.SetValue(form, NewTake(form, 0, "x.json", true));
                    probes[0] = 9;
                    InvokeForm(form, "StopAll", new Type[0]);
                    Assert(takes.GetValue(form) == null, "a tecla de emergência deixou a gravação pendente (o próximo Rodar viraria gravação)");
                    takes.SetValue(form, NewTake(form, 1, "x.json", true));
                    Assert(InvokeForm(form, "PendingTakeFor", new[] { typeof(int) }, 0) == null, "a gravação pedida para a 2ª vaga valeu para a 1ª");
                    InvokeForm(form, "DropPendingRehearsal", new[] { typeof(int) }, 0);
                    Assert(takes.GetValue(form) != null, "largar o que foi pedido para a 1ª vaga largou a gravação da 2ª");
                    takes.SetValue(form, null);
                    probes[0] = 0;
                    // One thing asked for a slot at a time (the slot busy: nothing starts).
                    SetRunning(form, 0, true);
                    rehearsals.SetValue(form, rehearsal(0));
                    InvokeForm(form, "StartTake", new[] { typeof(int), typeof(string), typeof(bool), typeof(string), typeof(string) }, 0, "x.json", true, null, null);
                    Assert(takes.GetValue(form) != null, "a gravação pedida não ficou pendente (a prova não valeria)");
                    Assert(rehearsals.GetValue(form) == null, "pedir a gravação deixou o ensaio pedido antes para a mesma vaga");
                    InvokeForm(form, "StartRehearsal", new[] { typeof(int), typeof(string), typeof(bool) }, 0, "x.json", true);
                    Assert(rehearsals.GetValue(form) != null, "o ensaio pedido não ficou pendente (a prova não valeria)");
                    Assert(takes.GetValue(form) == null, "pedir o ensaio deixou a gravação pedida antes para a mesma vaga");
                    rehearsals.SetValue(form, null);
                    SetRunning(form, 0, false);
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }
    }
}
