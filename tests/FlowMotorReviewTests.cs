using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterFlowMotorReviewTests()
        {
            Run("Ensaio sem vigia descarta uma carta que sumiu durante a pergunta", TestPlainFlowExpiredAnswer);
            Run("Ensaio confere novamente depois da espera anterior ao clique", TestPlainFlowExpiredDelay);
            Run("Ensaio com parada não reaperta a tecla interrompida", TestRehearsalStopHeldKey);
            Run("Fluxo distingue toque incerto de resposta concluída", TestUncertainFlowTouch);
            Run("Fluxo suspende comandos durante perda de captura e para na terceira falha", TestPlainFlowLostView);
            Run("Recuperação exige saída em cada espera alcançável", TestFlowRecoveryDeadEnd);
            Run("Ensaio distingue uma resposta pulada de uma transição sem comandos", TestSkippedRehearsalResponse);
            Run("Ensaio confere cada ocorrência até o primeiro envio e mantém a pontuação aceita", TestRepeatedRehearsalResponse);
            Run("Busca sem captura válida não dispara o clique alternativo do fluxo", TestFlowPrivateCaptureFailure);
            Run("Recuperação não usa o gatilho como imagem do lobby", TestFlowRepeatedLobbyImage);
            Run("Preparar o teclado Android não consome o tempo segurado", TestFlowAndroidKeyDuration);
            Run("Mudança na resolução lógica do Android interrompe comandos do fluxo", TestFlowAndroidScreenChanged);
            Run("Fluxos: rotação durante a espera de uma reação impede o primeiro toque", TestAndroidDelayedReaction);
            Run("Ensaio verifica a resolução do Android antes de gravar um ajuste congelado", TestRehearsalAndroidEdit);
        }

        private static void TestPlainFlowExpiredAnswer() { CheckExpiredApproval(false); }
        private static void TestPlainFlowExpiredDelay() { CheckExpiredApproval(true); }

        private static void CheckExpiredApproval(bool duringDelay)
        {
            var size = new Size(320, 240);
            var point = new Point(100, 100);
            var image = Sticker(30, 20, 631);
            var view = new ScriptedView(Backdrop(320, 240, 632));
            view.Show("card", image, point);
            var input = new RecordingInput();
            var ask = new ScriptedRehearsal();
            var r = ReactionOn(0, "Carta", image, point, size, Taps(50), input, "stop");
            r.ActDelayMs = duringDelay ? 150 : 0;
            var run = new FlowRun { Main = new List<Step>(), MainInput = input, Rehearsal = ask,
                                    CheckEveryMs = 20, Reactions = { r } };
            var player = new Player { View = view };
            int expired = 0, completed = 0;
            ask.Answer = delegate
            {
                if (!duringDelay && ask.Asked.Count == 1) view.Hide("card");
                return FlowAnswer.Go;
            };
            player.FlowDetected += delegate { if (duringDelay && ask.Asked.Count == 1) view.Hide("card"); };
            player.FlowConfirmationExpired += delegate { Interlocked.Exchange(ref expired, view.Grabs); };
            player.FlowActed += delegate { Interlocked.Increment(ref completed); };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate
                {
                    int at = Interlocked.CompareExchange(ref expired, 0, 0);
                    return at > 0 && view.Grabs > at + 2;
                }, 3000), "não voltou a observar após a aprovação vencida");
                Equal(0, input.Count, "clicou onde a carta já tinha sumido");
                Equal(0, completed, "sinalizou sucesso sem a carta");
                view.Show("card", image, point);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 3000), "não concluiu a segunda resposta");
                Equal(2, ask.Asked.Count, "reutilizou a primeira autorização");
                Equal(1, input.Count, "era esperado um único toque");
                Equal(1, completed, "só a segunda resposta concluiu");
            }
            finally { player.StopAndWait(3000); }
        }

        private static void TestRehearsalStopHeldKey()
        {
            var view = new ScriptedView(Backdrop(320, 240, 638));
            var point = new Point(100, 100);
            var image = Sticker(30, 20, 639);
            var input = new KeyLog();
            input.OnEvent = delegate(string e) { if (e == "+W") view.Show("end", image, point); };
            var stop = ReactionOn(0, "Fim", image, point, new Size(320, 240), null, null, "stop");
            var main = new List<Step> { KeyStep('W', 0x11, StepKind.Down, 1500), KeyStep('W', 0x11, StepKind.Up, 300) };
            var ask = new ScriptedRehearsal();
            var run = new FlowRun { Main = main, MainInput = input, CheckEveryMs = 20, Rehearsal = ask, Reactions = { stop } };
            var player = new Player { View = view };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 3000), "não parou na pergunta de fim");
                Equal(1, ask.Asked.Count, "não houve confirmação de encerramento");
                Equal(1, input.CountOf("+W"), "apertou W de novo ao confirmar a parada");
                Equal(1, input.CountOf("-W"), "não soltou W uma única vez");
            }
            finally { player.StopAndWait(3000); }
        }

        private static void TestUncertainFlowTouch()
        {
            var view = new ScriptedView(Backdrop(320, 240, 633));
            var sticker = Sticker(30, 20, 634);
            var point = new Point(100, 100);
            view.Show("card", sticker, point);
            var input = new Guard357Input { OnTap = delegate { return false; } };
            var r = ReactionOn(0, "Carta", sticker, point, new Size(320, 240), Taps(50), input, "switch");
            r.Next = new FlowRunNode { Name = "Não chegar", Steps = Taps(70), Input = input };
            var run = new FlowRun { Main = new List<Step>(), MainInput = input, CheckEveryMs = 20, Reactions = { r } };
            var player = new Player { View = view };
            int completed = 0, entered = 0;
            player.FlowActed += delegate { Interlocked.Increment(ref completed); };
            player.FlowNodeChanged += delegate { Interlocked.Increment(ref entered); };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 3000), "não parou com o toque incerto");
                Equal(1, input.Taps.Count, "não tentou uma única vez");
                Equal(0, completed, "sinalizou sucesso antes da resposta");
                Equal(0, entered, "avançou para a próxima caixa");
            }
            finally { player.StopAndWait(3000); }
        }

        private static void TestPlainFlowLostView()
        {
            var view = new ScriptedView(Backdrop(320, 240, 635)) { Refuse = true };
            var input = new RecordingInput();
            var stop = ReactionOn(0, "Fim", Sticker(30, 20, 636), new Point(100, 100), new Size(320, 240), null, null, "stop");
            var run = new FlowRun { Main = Taps(1), MainInput = input, CheckEveryMs = 20, Reactions = { stop } };
            var player = new Player { View = view };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 3000), "continuou sem visão");
                Equal(3, view.Grabs, "tolerância de captura incorreta no fluxo comum");
                Equal(0, input.Count, "clicou durante a perda de captura");
            }
            finally { player.StopAndWait(3000); }
        }

        private static void TestFlowRecoveryDeadEnd()
        {
            var trigger = new Reaction { StallAfterMinutes = 1, Act = "none", Then = "switch", Images = { new ReactionImage() },
                                         Next = new FlowNode { Kind = "watch" } };
            var back = new Reaction { Act = "none", Then = "back", Images = { new ReactionImage() } };
            var fork = new Reaction { Act = "none", Then = "switch", Images = { new ReactionImage() },
                                      Next = new FlowNode { Kind = "watch" } };
            var stop = new Reaction { Act = "none", Then = "stop", Images = { new ReactionImage() }, Off = true };
            trigger.Next.Reactions.Add(back);
            trigger.Next.Reactions.Add(fork);
            fork.Next.Reactions.Add(stop);
            Assert(Flow.RecoveryBranchProblem(trigger) != null, "a volta do primeiro ramo ocultou o beco sem saída");
            stop.Off = false;
            Assert(Flow.RecoveryBranchProblem(trigger) == null, "saída explícita por parada recusada");
            stop.Off = true;
            fork.Off = true;
            Assert(Flow.RecoveryBranchProblem(trigger) == null, "validou uma espera inacessível");
            var f = new Flow { Reactions = { trigger } };
            Equal(0, f.Line(true).NumberOf(fork), "ramo desligado apareceu na linha de execução");
            Equal(2, f.Line(true).NumberOf(back), "a reação ativa perdeu o número da etapa");
        }

        private static Step OptionalMissingButton()
        {
            var step = MissingFlowButton(Sticker(30, 20, 640), 0);
            step.Find.Else = "skip";
            return step;
        }

        private static void TestSkippedRehearsalResponse()
        {
            foreach (string mode in new[] { "skip", "skip-tap", "none" })
            {
                var point = new Point(100, 100);
                var card = Sticker(30, 20, 641);
                var view = new ScriptedView(Backdrop(320, 240, 642));
                view.Show("carta", card, point);
                var input = new RecordingInput();
                var steps = mode == "none" ? null : new List<Step> { OptionalMissingButton() };
                if (mode == "skip-tap") steps.AddRange(Taps(90));
                var r = ReactionOn(0, "Carta", card, point, new Size(320, 240), steps, input, "switch");
                r.ActDelayMs = 80;
                r.Next = new FlowRunNode { Watch = true };
                var run = new FlowRun { Main = new List<Step>(), MainInput = input, CheckEveryMs = 20,
                                        Rehearsal = new ScriptedRehearsal(), Reactions = { r } };
                var player = new Player { View = view };
                int expired = 0, completed = 0, entered = 0;
                player.FlowDetected += delegate { if (mode == "skip-tap") view.Hide("carta"); };
                player.FlowConfirmationExpired += delegate { Interlocked.Increment(ref expired); };
                player.FlowActed += delegate { Interlocked.Increment(ref completed); };
                player.FlowNodeChanged += delegate { Interlocked.Increment(ref entered); };
                try
                {
                    player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                    Assert(WaitUntil(delegate { return Volatile.Read(ref expired) + Volatile.Read(ref entered) > 0; }, 3000),
                        "não decidiu o destino após a espera: " + mode);
                    Equal(0, input.Count, "clicou depois da busca opcional: " + mode);
                    Equal(mode == "none" ? 1 : 0, completed, "confirmação indevida: " + mode);
                    Equal(mode == "none" ? 1 : 0, entered, "transição indevida: " + mode);
                }
                finally { player.StopAndWait(3000); }
            }
        }

        private static void TestRepeatedRehearsalResponse()
        {
            var image = Sticker(30, 20, 643);
            var point = new Point(100, 100);
            var view = new ScriptedView(Backdrop(320, 240, 644));
            view.Show("carta", image, point);
            var input = new FlowTraceInput { PathEnabled = false };
            var ask = new ScriptedRehearsal();
            var r = ReactionOn(0, "Carta", image, point, new Size(320, 240), Taps(10, 20), input, "continue");
            r.ActDelayMs = 120;
            var run = new FlowRun { Main = new List<Step>(), MainInput = input, CheckEveryMs = 20,
                                    Rehearsal = ask, Reactions = { r } };
            var player = new Player { View = view };
            int detections = 0, expired = 0, completed = 0, score = -1, hidden = 0;
            input.OnTap = delegate(int x) { if (x == 10) view.Hide("carta"); };
            player.FlowDetected += delegate { if (++detections == 2) view.Hide("carta"); };
            player.FlowLooked += delegate(FlowLook look)
            {
                if (look.Top == r.Index && !look.Seen[0].Watched) hidden++;
                if (completed == 1 && detections == 1 && look.Seen[0].Armed && !look.Seen[0].Found)
                    view.Show("carta", image, point);
            };
            player.RehearsalActed += delegate(FlowRunReaction acted, string what, FlowSeen occurrence)
            {
                if (acted == r && what == "fez" && occurrence.Images == r.Images) score = occurrence.Score;
                completed++;
            };
            player.FlowConfirmationExpired += delegate { Interlocked.Increment(ref expired); };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return Volatile.Read(ref expired) > 0 || Volatile.Read(ref completed) > 1; }, 3500),
                    "a segunda ocorrência não foi decidida");
                Equal(1, ask.Asked.Count, "perguntou de novo antes de verificar a segunda ocorrência");
                Equal("C10,C20", string.Join(",", input.Events), "interrompeu a primeira resposta ou clicou na carta antiga");
                Equal(1, completed, "confirmou uma resposta sem prova");
                Equal(1, expired, "não rejeitou a segunda ocorrência");
                Assert(hidden > 0, "não houve observação intermediária durante a resposta");
                Equal(100, score, "perdeu o percentual da ocorrência aprovada");
            }
            finally { player.StopAndWait(3000); }
        }

        private sealed class MotorReviewView : IGameView
        {
            public Func<int, Pixels> Read;
            public bool AcceptNull;
            public int Grabs;

            public bool Grab(out Pixels picture, out Point origin)
            {
                origin = Point.Empty;
                picture = Read(Interlocked.Increment(ref Grabs));
                return picture != null || AcceptNull;
            }
        }

        private static void TestFlowPrivateCaptureFailure()
        {
            var background = Backdrop(320, 240, 645);
            foreach (bool guarded in new[] { false, true })
                foreach (string mode in new[] { "false", "exception", "null", "retry", "valid" })
                {
                    var view = new MotorReviewView { AcceptNull = mode == "null" };
                    view.Read = delegate(int grab)
                    {
                        // Periodic looks work. Only the step's own reads fail.
                        if (grab % 2 == 1 || mode == "valid" || (mode == "retry" && grab > 2)) return background;
                        if (mode == "exception") throw new InvalidOperationException("captura interrompida");
                        return null;
                    };
                    var input = new FlowTraceInput { PathEnabled = false };
                    var player = new Player { View = view };
                    int sentAt = 0;
                    input.OnTap = delegate { sentAt = view.Grabs; player.Stop(); };
                    var run = new FlowRun { Guarded = guarded, MainInput = input, CheckEveryMs = 150,
                        Main = new List<Step> { MissingFlowButton(Sticker(30, 20, 646), 0) } };
                    try
                    {
                        player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                        Assert(WaitUntil(delegate { return !player.IsRunning; }, 3500), "a busca ficou sem limite: " + mode);
                        bool fallback = mode == "valid" || (mode == "retry" && !guarded);
                        Equal(fallback ? "C99" : "", string.Join(",", input.Events), "clique alternativo sem tela válida: " + mode);
                        if (fallback) Equal(mode == "valid" ? 2 : 4, sentAt, "usou a leitura da caixa como busca do passo");
                        else Equal(guarded ? 2 : 6, view.Grabs, "tolerância incorreta a capturas inválidas: " + mode);
                    }
                    finally { player.StopAndWait(3000); }
                }
        }

        private static void TestFlowRepeatedLobbyImage()
        {
            var trigger = GuardModelTrigger(647);
            var close = new Reaction { Name = "Fechar", Act = "clicks", Then = "continue", ClickRefW = 320, ClickRefH = 240 };
            close.Clicks.Add(new ReactionClick { X = 110, Y = 110 });
            close.Images.Add(trigger.Images[0]);
            trigger.Next.Reactions.Add(close);
            Assert(Flow.RecoveryBranchProblem(trigger) == null, "o clique intermediário pode usar o gatilho");
            var at = new Point(100, 100);
            var size = new Size(320, 240);
            var stuck = Sticker(30, 20, 647);
            trigger.Next.Reactions[0].Images.Add(ImageOfSticker(stuck, at, size));
            Assert(Flow.RecoveryBranchProblem(trigger) != null, "uma alternativa do lobby repete o gatilho");
            int old = Player.GuardMinuteMs;
            Player.GuardMinuteMs = 120;
            var view = new ScriptedView(Backdrop(320, 240, 649));
            view.Show("travou", stuck, at);
            var input = new FlowTraceInput { PathEnabled = false };
            var player = new Player { View = view };
            var recovery = new FlowRunNode { Watch = true, Recovery = true };
            recovery.Reactions.Add(ReactionOn(1, "Lobby", CopyOf(stuck), at, size, null, null, "back"));
            var run = GuardRun(input, stuck, recovery);
            int entered = 0, returned = 0;
            player.FlowNodeChanged += delegate(FlowRunNode node) { if (node == recovery) entered++; else returned++; };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 3500), "não encerrou a recuperação");
                Equal(1, entered, "não chegou à recuperação");
                Equal(0, returned, "reiniciou o principal sem sair da tela travada");
                StringContains(player.LastDetail ?? "", "imagem diferente", "não explicou a prova repetida");
            }
            finally { player.StopAndWait(3000); Player.GuardMinuteMs = old; }
        }

        private static void TestFlowAndroidKeyDuration()
        {
            foreach (bool cold in new[] { true, false })
                foreach (string route in new[] { "macro", "principal", "resposta" })
                {
                    var adb = Keys341Adb();
                    var input = new AdbInput(adb);
                    var timer = Stopwatch.StartNew();
                    long downAt = -1, heldMs = -1;
                    int opens = 0;
                    adb.KeyEnsureForTests = delegate
                    {
                        if (++opens == 1 && cold) Thread.Sleep(250);
                        return true;
                    };
                    adb.KeyWriteForTests = delegate(int code, bool down)
                    {
                        if (down) downAt = timer.ElapsedMilliseconds;
                        else if (downAt >= 0) heldMs = timer.ElapsedMilliseconds - downAt;
                        return true;
                    };
                    var hold = KeyStep('W', 0x11, StepKind.Hold, 0);
                    hold.DurationMs = 200;
                    var card = Sticker(30, 20, 650);
                    var point = new Point(100, 100);
                    var view = new ScriptedView(Backdrop(320, 240, 651));
                    var player = new Player { View = view };
                    var settings = Keys341Settings(false);
                    try
                    {
                        if (route == "macro")
                            player.Start(new Macro { Target = "emulator", Steps = { hold } }, settings, input, null, null, "", 0);
                        else
                        {
                            var run = new FlowRun { Main = new List<Step>(), MainInput = input, MainOnce = true, CheckEveryMs = 30 };
                            if (route == "principal")
                            {
                                run.Main.Add(hold);
                                player.Progress += delegate { player.Stop(); };
                            }
                            else
                            {
                                view.Show("carta", card, point);
                                run.Reactions.Add(ReactionOn(0, "Carta", card, point, new Size(320, 240),
                                    new List<Step> { hold }, input, "stop"));
                            }
                            player.StartFlow(run, settings, null, null, "", 0);
                        }
                        Assert(WaitUntil(delegate { return !player.IsRunning; }, 3500), "tecla não terminou: " + route);
                        Assert(opens >= 2 && heldMs >= 185, route + " segurou W por " + heldMs + " ms (canal frio: " + cold + ")");
                    }
                    finally { player.StopAndWait(3000); }
                }
        }

        private static void TestAndroidDelayedReaction()
        {
            var initial = Backdrop(320, 240, 645);
            var point = new Point(105, 90);
            var image = Sticker(30, 20, 646);
            Paste(initial, image, point);
            var rotated = new Pixels(240, 320);
            var input = new RecordingInput();
            var reaction = ReactionOn(0, "Carta", image, point, initial.Size, Taps(10), input, "stop");
            reaction.ActDelayMs = 300;
            var run = new FlowRun { Main = new List<Step>(), MainInput = input, AndroidSize = initial.Size,
                CheckEveryMs = FlowRun.AndroidCheckMs, Reactions = { reaction } };
            int detected = 0;
            var view = new MotorReviewView { Read = delegate(int n) { return Volatile.Read(ref detected) == 0 ? initial : rotated; } };
            var player = new Player { View = view };
            player.FlowDetected += delegate { Interlocked.Increment(ref detected); };
            try
            {
                player.StartFlow(run, FlowFixSettings(true), delegate { return true; }, null, "", 10000);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 3500), "não reconheceu a alteração antes da resposta");
                Equal(1, detected, "a reação não entrou em espera");
                Equal(0, input.Count, "usou as coordenadas anteriores à espera");
                StringContains(player.LastDetail ?? "", "Android", "não explicou a interrupção");
            }
            finally { player.StopAndWait(3000); }
        }

        private static void TestFlowAndroidScreenChanged()
        {
            var initial = new Pixels(1280, 720);
            foreach (var current in new[] { new Pixels(1920, 1080), new Pixels(720, 1280) })
                foreach (string route in new[] { "primeira", "busca", "intervalo", "rápido" })
                {
                    var input = new RecordingInput();
                    var view = new MotorReviewView { Read = delegate(int n) { return n == 1 && route != "primeira" ? initial : current; } };
                    var player = new Player { View = view };
                    var run = new FlowRun { Main = Taps(10, 20), MainInput = input, CheckEveryMs = 5000 };
                    int left;
                    string why;
                    Assert(MainForm.BuildRunTree(run, new Flow(), new Macro { Target = "emulator" }, true, Rectangle.Empty,
                        null, null, initial.Size, null, out left, out why), "não preparou a sessão Android: " + why);
                    Assert(run.AcceptsSize(initial.Size) && !run.AcceptsSize(current.Size), "o ajuste aceita tamanho incompatível");
                    Assert(new FlowRun().AcceptsSize(current.Size), "a checagem do Android bloqueou o redimensionamento de PC");
                    if (route == "intervalo") run.Main[0].DelayAfterMs = FlowRun.AndroidCheckMs + 80;
                    if (route == "rápido") run.Main[0].DelayAfterMs = 100;
                    if (route == "busca")
                    {
                        var button = MissingFlowButton(Sticker(30, 20, 652), 0);
                        button.Find.RefW = initial.Width;
                        button.Find.RefH = initial.Height;
                        run.Main[0] = button;
                    }
                    try
                    {
                        player.StartFlow(run, FlowFixSettings(true), delegate { return true; }, null, "", 10000);
                        Assert(WaitUntil(delegate { return !player.IsRunning; }, 3500), "a mudança de resolução foi ignorada: " + route);
                        Equal(route == "intervalo" || route == "rápido" ? 1 : 0, input.Count, "enviou coordenadas na nova resolução: " + route);
                        StringContains(player.LastDetail ?? "", "Android", "não indicou o motivo da interrupção");
                    }
                    finally { player.StopAndWait(3000); }
                }
        }
    }
}
