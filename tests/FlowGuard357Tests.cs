using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunFlowGuard357Tests()
        {
            Run("3.5.7 vigia de fluxo para sem imagem de recuperação", TestFlowGuardUnknownScene);
            Run("3.5.7 vigia de fluxo recupera só por imagens ensinadas", TestFlowGuardTaughtRecovery);
            Run("3.5.7 vigia de fluxo não aceita carta velha na etapa nova", TestFlowGuardOldCard);
            Run("3.5.7 vigia de fluxo falha fechado sem captura", TestFlowGuardCaptureFailure);
            Run("3.5.7 vigia de fluxo usa formato recusado por leitor antigo", TestFlowGuardFileKey);
            Run("3.5.7 vigia de fluxo não usa prazo de outra recuperação", TestFlowGuardSeparateDeadlines);
            Run("3.5.7 vigia de fluxo não conta pausa por foco", TestFlowGuardFocusPause);
            Run("3.5.7 recuperação revê a imagem antes do clique", TestFlowGuardPreclick);
            Run("3.5.7 recuperação limita retries da tela ensinada", TestFlowGuardRetryLimit);
            Run("3.5.7 desligar recuperação preserva ramo sem ativá-lo", TestFlowGuardDisableEditor);
            Run("3.5.7 recuperação recusa espera antes do clique", TestFlowGuardDelayRefusal);
            Run("3.5.7 recuperação atualiza a marca ao mudar limite", TestFlowGuardMarkLimit);
            Run("3.5.7 eu jogo sai da recuperação e libera globais", TestFlowGuardHumanRehearsal);
            Run("3.5.7 segunda recuperação exige novas duas imagens", TestFlowGuardSecondRecovery);
            Run("3.5.7 recuperação ignora jitter30 sem mudar o macro normal", TestFlowGuardExactClick);
            Run("3.5.7 foco perdido durante clique de recuperação encerra sem replay", TestFlowGuardInterruptedClick);
            Run("3.5.7 cena muda durante pergunta: não confirma retorno antigo", TestFlowGuardQuestionChangedScene);
            Run("3.5.7 captura pré-clique lenta não ultrapassa prazo da recuperação", TestFlowGuardSlowPreclick);
            Run("3.5.7 recuperação recusa imagem de clique fora do lugar ensinado", TestFlowGuardDisplacedClick);
            Run("3.5.7 recuperação: editor, Ajustes e painel cabem em 100, 125 e 150 por cento", TestFlowGuardLayout);
        }

        private static FlowRun GuardRun(FlowTraceInput input, Pixels stuck, FlowRunNode recovery)
        {
            var r = ReactionOn(0, "Travou", stuck, new Point(100, 100), new Size(320, 240), null, null, "switch");
            r.StallAfterMinutes = 1;
            r.RecoveryMaxMinutes = 4;
            r.Next = recovery;
            return new FlowRun { Main = Taps(1), MainInput = input, MainName = "principal", CheckEveryMs = 20,
                Guarded = true, MaxRecoveries = 1, Reactions = { r } };
        }

        private static void TestFlowGuardUnknownScene()
        {
            int old = Player.GuardMinuteMs;
            Player.GuardMinuteMs = 250;
            var input = new FlowTraceInput { PathEnabled = false };
            var player = new Player { View = new ScriptedView(Backdrop(320, 240, 701)) };
            var recovery = new FlowRunNode { Watch = true };
            var run = GuardRun(input, Sticker(30, 20, 702), recovery);
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 3000), "sem tela conhecida o fluxo continuou clicando");
                Assert((player.LastDetail ?? "").Contains("nenhuma imagem de recuperação"), "a parada não disse por que não recuperou");
                int count = input.TapCount;
                Thread.Sleep(100);
                Equal(count, input.TapCount, "houve clique depois de parar por falta de progresso");
            }
            finally { player.StopAndWait(3000); Player.GuardMinuteMs = old; }
        }

        private static void TestFlowGuardTaughtRecovery()
        {
            int old = Player.GuardMinuteMs;
            Player.GuardMinuteMs = 250;
            var stuck = Sticker(30, 20, 711);
            var lobby = Sticker(30, 20, 712);
            var view = new ScriptedView(Backdrop(320, 240, 713));
            view.Show("stuck", stuck, new Point(100, 100));
            var input = new FlowTraceInput { PathEnabled = false };
            var player = new Player { View = view };
            int returned = 0;
            int clickAfterReturn = 0;
            input.OnTap = delegate(int x)
            {
                if (x == 70) { view.Hide("stuck"); view.Show("lobby", lobby, new Point(200, 100)); }
                if (x == 1 && Interlocked.CompareExchange(ref returned, 0, 0) == 1)
                { Interlocked.Exchange(ref clickAfterReturn, 1); player.Stop(); }
            };
            var recovery = new FlowRunNode { Watch = true, Recovery = true };
            recovery.Reactions.Add(ReactionOn(1, "Fechar", stuck, new Point(100, 100), new Size(320, 240), Taps(70), input, "continue"));
            recovery.Reactions.Add(ReactionOn(2, "Lobby confirmado", lobby, new Point(200, 100), new Size(320, 240), null, null, "back"));
            var run = GuardRun(input, stuck, recovery);
            player.FlowNodeChanged += delegate(FlowRunNode n) { if (n != recovery) Interlocked.Exchange(ref returned, 1); };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 4000), "a recuperação ensinada não voltou ao principal");
                Equal(1, CountX(input.Events, "C70"), "a tela ensinada não recebeu exatamente um clique");
                Equal(1, Interlocked.CompareExchange(ref returned, 0, 0), "voltou antes de confirmar o lobby");
                Equal(1, Interlocked.CompareExchange(ref clickAfterReturn, 0, 0), "o principal não clicou depois de confirmar o lobby");
            }
            finally { player.StopAndWait(3000); Player.GuardMinuteMs = old; }
        }

        private static int CountX(string[] events, string what)
        {
            int count = 0;
            foreach (var e in events) if (e == what) count++;
            return count;
        }

        private static void TestFlowGuardOldCard()
        {
            int old = Player.RearmMs;
            Player.RearmMs = 50;
            var card = Sticker(30, 20, 721);
            var view = new ScriptedView(Backdrop(320, 240, 722));
            view.Show("card", card, new Point(100, 100));
            var input = new FlowTraceInput { PathEnabled = false };
            var player = new Player { View = view };
            var next = new FlowRunNode { Watch = true };
            next.Reactions.Add(ReactionOn(1, "Carta da próxima etapa", card, new Point(100, 100), new Size(320, 240), Taps(80), input, "stop"));
            var first = ReactionOn(0, "Carta atual", card, new Point(100, 100), new Size(320, 240), null, null, "switch");
            first.Next = next;
            var run = new FlowRun { Main = Taps(1), MainInput = input, CheckEveryMs = 20, Guarded = true, Reactions = { first } };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return view.Grabs >= 5; }, 2000), "não observou a carta antiga na próxima etapa");
                Thread.Sleep(120);
                Equal(0, CountX(input.Events, "C80"), "carta ainda visível disparou a etapa seguinte por relógio");
                view.Hide("card");
                int before = view.Grabs;
                Assert(WaitUntil(delegate { return view.Grabs >= before + 3; }, 2000), "não confirmou a ausência da carta");
                view.Show("card", card, new Point(100, 100));
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 2000), "a carta reaparecida não disparou a próxima etapa");
                Equal(1, CountX(input.Events, "C80"), "a carta nova deveria clicar só uma vez");
            }
            finally { player.StopAndWait(3000); Player.RearmMs = old; }
        }

        private static void TestFlowGuardCaptureFailure()
        {
            var view = new ScriptedView(Backdrop(320, 240, 731));
            view.Refuse = true;
            var input = new FlowTraceInput { PathEnabled = false };
            var player = new Player { View = view };
            var run = new FlowRun { Main = Taps(1), MainInput = input, CheckEveryMs = 20, Guarded = true };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 2000), "sem captura o fluxo continuou");
                Equal(0, input.TapCount, "clicou sem uma imagem válida");
            }
            finally { player.StopAndWait(3000); }
        }

        private static void TestFlowGuardFileKey()
        {
            var flow = new Flow { Name = "proteção", Main = "principal.json" };
            var trigger = new Reaction { Name = "Travou", Act = "none", Then = "switch", StallAfterMinutes = 10,
                Next = new FlowNode { Kind = "watch" } };
            flow.Reactions.Add(trigger);
            string json = flow.ToJson();
            var root = Flow.NewSerializer().DeserializeObject(json) as Dictionary<string, object>;
            Assert(root != null && root.ContainsKey(Flow.GuardedKey) && !root.ContainsKey("Reactions"),
                "um leitor antigo poderia executar o fluxo sem proteção");
            var round = Flow.FromJson(json);
            Equal(10, round.Reactions[0].StallAfterMinutes, "o prazo não sobreviveu ao arquivo");
        }

        private static void TestFlowGuardSeparateDeadlines()
        {
            int old = Player.GuardMinuteMs;
            Player.GuardMinuteMs = 100;
            var early = Sticker(30, 20, 741);
            var late = Sticker(30, 20, 742);
            var view = new ScriptedView(Backdrop(320, 240, 743));
            view.Show("late", late, new Point(180, 100));
            var input = new FlowTraceInput { PathEnabled = false };
            var player = new Player { View = view };
            var a = ReactionOn(0, "A em 1 min", early, new Point(50, 100), new Size(320, 240), null, null, "switch");
            a.StallAfterMinutes = 1; a.RecoveryMaxMinutes = 3; a.Next = new FlowRunNode { Watch = true };
            var b = ReactionOn(1, "B em 4 min", late, new Point(180, 100), new Size(320, 240), null, null, "switch");
            b.StallAfterMinutes = 4; b.RecoveryMaxMinutes = 3; b.Next = new FlowRunNode { Watch = true };
            int entered = 0;
            player.FlowNodeChanged += delegate { Interlocked.Increment(ref entered); };
            var run = new FlowRun { Main = Taps(1), MainInput = input, CheckEveryMs = 20, Guarded = true, Reactions = { a, b } };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 3000), "não aplicou o primeiro prazo da etapa");
                Equal(0, Interlocked.CompareExchange(ref entered, 0, 0), "a recuperação B usou o prazo da A");
                Assert((player.LastDetail ?? "").Contains("nenhuma imagem de recuperação"), "a ausência de A não parou sem clicar");
            }
            finally { player.StopAndWait(3000); Player.GuardMinuteMs = old; }
        }

        private static void TestFlowGuardFocusPause()
        {
            int old = Player.GuardMinuteMs;
            Player.GuardMinuteMs = 250;
            var input = new FlowTraceInput { PathEnabled = false };
            var player = new Player { View = new ScriptedView(Backdrop(320, 240, 751)) };
            var run = GuardRun(input, Sticker(30, 20, 752), new FlowRunNode { Watch = true });
            int healthy = 0;
            using (var paused = new ManualResetEvent(false))
            {
                player.StateChanged += delegate(PlayerState state, string message) { if (state == PlayerState.Paused) paused.Set(); };
                try
                {
                    player.StartFlow(run, FlowFixSettings(true), delegate { return Interlocked.CompareExchange(ref healthy, 0, 0) == 1; }, null, "sem foco", 0);
                    Assert(paused.WaitOne(1500), "o fluxo não pausou ao perder foco");
                    Thread.Sleep(450); // longer than the complete active-time budget
                    Equal(0, input.TapCount, "clicou enquanto sem foco");
                    Interlocked.Exchange(ref healthy, 1);
                    Assert(WaitUntil(delegate { return input.TapCount >= 1; }, 1800), "a pausa entrou no prazo: parou antes do primeiro clique ao voltar");
                    Thread.Sleep(60);
                    Assert(player.IsRunning, "consumiu o prazo sem progresso durante a pausa por foco");
                    Assert(WaitUntil(delegate { return !player.IsRunning; }, 2500), "o prazo ativo não voltou a correr depois do foco");
                }
                finally { player.StopAndWait(3000); Player.GuardMinuteMs = old; }
            }
        }

        private static void TestFlowGuardPreclick()
        {
            int old = Player.GuardMinuteMs;
            Player.GuardMinuteMs = 150;
            var stuck = Sticker(30, 20, 761);
            var view = new ScriptedView(Backdrop(320, 240, 762));
            view.Show("stuck", stuck, new Point(100, 100));
            var input = new FlowTraceInput { PathEnabled = false };
            var player = new Player { View = view };
            var recovery = new FlowRunNode { Watch = true };
            recovery.Reactions.Add(ReactionOn(1, "Fechar", stuck, new Point(100, 100), new Size(320, 240), Taps(70), input, "continue"));
            int inRecovery = 0, grabsThere = 0;
            player.FlowNodeChanged += delegate(FlowRunNode n) { if (n == recovery) Interlocked.Exchange(ref inRecovery, 1); };
            view.BeforeGrab = delegate
            {
                if (Interlocked.CompareExchange(ref inRecovery, 0, 0) == 1 && Interlocked.Increment(ref grabsThere) == 3)
                    view.Hide("stuck");
            };
            var run = GuardRun(input, stuck, recovery);
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 3000), "não parou quando a cena mudou antes do clique");
                Equal(0, CountX(input.Events, "C70"), "clicou na interface por trás do popup desaparecido");
                Assert((player.LastDetail ?? "").Contains("desapareceu antes do clique"), "não informou a barreira pré-clique");
            }
            finally { player.StopAndWait(3000); Player.GuardMinuteMs = old; }
        }

        private static void TestFlowGuardRetryLimit()
        {
            int oldMinute = Player.GuardMinuteMs, oldRearm = Player.RearmMs;
            Player.GuardMinuteMs = 100;
            Player.RearmMs = 50;
            var stuck = Sticker(30, 20, 771);
            var view = new ScriptedView(Backdrop(320, 240, 772));
            view.Show("stuck", stuck, new Point(100, 100));
            var input = new FlowTraceInput { PathEnabled = false };
            var player = new Player { View = view };
            var recovery = new FlowRunNode { Watch = true };
            recovery.Reactions.Add(ReactionOn(1, "Fechar", stuck, new Point(100, 100), new Size(320, 240), Taps(70), input, "continue"));
            var run = GuardRun(input, stuck, recovery);
            run.Reactions[0].RecoveryMaxMinutes = 10;
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 3000), "a mesma cena deixou a recuperação clicar sem limite");
                Equal(2, CountX(input.Events, "C70"), "a recuperação deve tentar no máximo duas vezes a tela ensinada");
                Assert((player.LastDetail ?? "").Contains("terceiro clique"), "não disse por que parou antes da terceira tentativa");
            }
            finally { player.StopAndWait(3000); Player.GuardMinuteMs = oldMinute; Player.RearmMs = oldRearm; }
        }

        private static Reaction GuardModelTrigger(int seed)
        {
            var trigger = new Reaction { Name = "Travou", Act = "none", Then = "switch", StallAfterMinutes = 10,
                Next = new FlowNode { Kind = "watch" } };
            trigger.Images.Add(ImageOfSticker(Sticker(30, 20, seed), new Point(100, 100), new Size(320, 240)));
            var back = new Reaction { Name = "Lobby", Act = "none", Then = "back", BackTo = "" };
            back.Images.Add(ImageOfSticker(Sticker(30, 20, seed + 1), new Point(200, 100), new Size(320, 240)));
            trigger.Next.Reactions.Add(back);
            return trigger;
        }

        private static void TestFlowGuardDisableEditor()
        {
            var r = GuardModelTrigger(781);
            var settings = new Settings();
            using (var form = Quiet<ReactionForm>(delegate { return new ReactionForm(Theme.Resolve(settings), settings, 1, r,
                new List<LibraryEntry>(), null, null, new ReactionFormExtras { MainKind = "desktop" }); }))
            {
                PageField<Stepper>(form, "_stall").Value = 0;
                CallHidden(form, "Accept");
                var disabled = form.Result;
                Assert(disabled != null && disabled.Off && disabled.StallAfterMinutes == -1,
                    "0 não desligou a recuperação mantendo o ramo para edição");
                var flow = new Flow { Name = "desligado", Main = "principal.json" };
                flow.Reactions.Add(disabled);
                flow = Flow.FromJson(flow.ToJson());
                Assert(flow.GuardedUsed && !flow.ActiveGuardUsed, "o arquivo perdeu o marcador seguro da recuperação desligada");
                flow.Reactions[0].Off = false; // even a later Ligada must not turn it into an immediate reaction
                var run = new FlowRun();
                int left, behind; string refusal;
                Assert(MainForm.BuildRunTree(run, flow, new Macro(), true, new Rectangle(0, 0, 320, 240), new DesktopInput(), null,
                    Size.Empty, new List<WindowMappedInput>(), out left, out behind, out refusal), "recuperação desligada impediu o fluxo: " + refusal);
                Equal(0, run.AllReactions().Count, "Ligada converteu a recuperação desligada em ramificação imediata");
            }
        }

        private static void TestFlowGuardDelayRefusal()
        {
            var r = GuardModelTrigger(791);
            var flow = new Flow { Name = "espera insegura", Main = "principal.json" };
            flow.Reactions.Add(r);
            int left, behind; string refusal;
            r.ActDelayMs = 500;
            Assert(!MainForm.BuildRunTree(new FlowRun(), flow, new Macro(), true, new Rectangle(0, 0, 320, 240), new DesktopInput(), null,
                Size.Empty, new List<WindowMappedInput>(), out left, out behind, out refusal), "aceitou espera entre imagem e entrada na recuperação");
            r.ActDelayMs = 0;
            var click = new Reaction { Name = "Fechar", Act = "clicks", Then = "continue", ClickRefW = 320, ClickRefH = 240, ActDelayMs = 500 };
            click.Images.Add(ImageOfSticker(Sticker(30, 20, 793), new Point(100, 100), new Size(320, 240)));
            click.Clicks.Add(new ReactionClick { X = 110, Y = 110 });
            r.Next.Reactions.Insert(0, click);
            Assert(!MainForm.BuildRunTree(new FlowRun(), flow, new Macro(), true, new Rectangle(0, 0, 320, 240), new DesktopInput(), null,
                Size.Empty, new List<WindowMappedInput>(), out left, out behind, out refusal), "aceitou clique de recuperação com imagem vencida durante a espera");
        }

        private static void TestFlowGuardMarkLimit()
        {
            var r = GuardModelTrigger(801);
            r.MarkChecked(true, "");
            var settings = new Settings();
            using (var form = Quiet<ReactionForm>(delegate { return new ReactionForm(Theme.Resolve(settings), settings, 1, r,
                new List<LibraryEntry>(), null, null, new ReactionFormExtras { MainKind = "desktop" }); }))
            {
                var mark = PageField<TextLabel>(form, "_mark");
                Assert(mark.Text.Contains("conferida"), "o ensaio inicial não apareceu");
                PageField<Stepper>(form, "_recoverLimit").Value = 3;
                Assert(mark.Text.Contains("mudou desde o teste"), "alterar o limite deixou a marca antiga visível");
            }
        }

        private static void TestFlowGuardHumanRehearsal()
        {
            int old = Player.GuardMinuteMs;
            Player.GuardMinuteMs = 250;
            var stuck = Sticker(30, 20, 811);
            var lobby = Sticker(30, 20, 812);
            var globalImage = Sticker(30, 20, 813);
            var view = new ScriptedView(Backdrop(320, 240, 814));
            view.Show("stuck", stuck, new Point(100, 100));
            var player = new Player { View = view };
            var recovery = new FlowRunNode { Watch = true };
            recovery.Reactions.Add(ReactionOn(1, "Voltou", lobby, new Point(200, 100), new Size(320, 240), null, null, "back"));
            var trigger = ReactionOn(0, "Travou", stuck, new Point(100, 100), new Size(320, 240), null, null, "switch");
            trigger.StallAfterMinutes = 3; trigger.RecoveryMaxMinutes = 1; trigger.Next = recovery;
            var global = ReactionOn(2, "Global", globalImage, new Point(40, 40), new Size(320, 240), null, null, "continue");
            global.Everywhere = true;
            var run = new FlowRun { Main = null, CheckEveryMs = 20, Guarded = true, Reactions = { trigger }, Globals = { global } };
            int returned = 0, globalSeen = 0;
            player.FlowNodeChanged += delegate(FlowRunNode n)
            {
                if (n == recovery) { view.Hide("stuck"); view.Show("lobby", lobby, new Point(200, 100)); }
                else { Interlocked.Exchange(ref returned, 1); view.Hide("lobby"); view.Show("global", globalImage, new Point(40, 40)); }
            };
            player.FlowActed += delegate(FlowRunReaction r, string what) { if (r == global && what == "viu") Interlocked.Exchange(ref globalSeen, 1); };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return Interlocked.CompareExchange(ref returned, 0, 0) == 1; }, 2500), "Eu jogo não confirmou o retorno");
                Assert(WaitUntil(delegate { return Interlocked.CompareExchange(ref globalSeen, 0, 0) == 1; }, 1000), "global permaneceu bloqueada após o retorno");
                Thread.Sleep(320); // longer than the expired recovery limit, shorter than the new stage limit
                Assert(player.IsRunning, "o prazo da recuperação antiga parou Eu jogo após o retorno");
            }
            finally { player.StopAndWait(3000); Player.GuardMinuteMs = old; }
        }

        private static void TestFlowGuardSecondRecovery()
        {
            int old = Player.GuardMinuteMs, oldRearm = Player.RearmMs;
            Player.GuardMinuteMs = 180;
            Player.RearmMs = 50;
            var stuck = Sticker(30, 20, 821);
            var card = Sticker(30, 20, 822);
            var lobby = Sticker(30, 20, 823);
            var view = new ScriptedView(Backdrop(320, 240, 824));
            view.Show("stuck", stuck, new Point(100, 100));
            var input = new FlowTraceInput { PathEnabled = false };
            var player = new Player { View = view };
            var recovery = new FlowRunNode { Watch = true };
            recovery.Reactions.Add(ReactionOn(1, "Lobby", lobby, new Point(200, 100), new Size(320, 240), null, null, "back"));
            recovery.Reactions.Add(ReactionOn(2, "Fechar", card, new Point(40, 40), new Size(320, 240), Taps(70), input, "continue"));
            var run = GuardRun(input, stuck, recovery);
            run.MaxRecoveries = 2;
            run.Reactions[0].RecoveryMaxMinutes = 10;
            int entries = 0, secondGrabs = 0;
            player.FlowNodeChanged += delegate(FlowRunNode n)
            {
                if (n == recovery)
                {
                    int which = Interlocked.Increment(ref entries);
                    view.Hide("stuck");
                    view.Show("card", card, new Point(40, 40));
                    if (which == 1) view.Show("lobby", lobby, new Point(200, 100));
                    else view.Hide("lobby");
                }
                else if (Interlocked.CompareExchange(ref entries, 0, 0) == 1)
                {
                    view.Hide("lobby"); view.Hide("card");
                    view.Show("stuck", stuck, new Point(100, 100));
                }
            };
            view.BeforeGrab = delegate
            {
                if (Interlocked.CompareExchange(ref entries, 0, 0) == 2 && Interlocked.Increment(ref secondGrabs) == 2)
                    view.Hide("card");
            };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return Interlocked.CompareExchange(ref secondGrabs, 0, 0) >= 3; }, 3000),
                    "a segunda recuperação parou antes de três capturas limpas; entradas=" + entries + ", capturas=" + secondGrabs +
                    ", detalhe=" + player.LastDetail + ", cliques=" + string.Join(",", input.Events));
                Assert(player.IsRunning, "a primeira captura nova foi tratada como segunda, com ação vencida");
                Equal(0, CountX(input.Events, "C70"), "clicou após uma só captura da segunda recuperação");
            }
            finally { player.StopAndWait(3000); Player.GuardMinuteMs = old; Player.RearmMs = oldRearm; }
        }

        // Production settings allow 30 px of jitter. The safety action must
        // still use the taught point; the ordinary macro keeps its setting.
        private static void TestFlowGuardExactClick()
        {
            int old = Player.GuardMinuteMs;
            Player.GuardMinuteMs = 180;
            var stuck = Sticker(30, 20, 831);
            var view = new ScriptedView(Backdrop(320, 240, 832));
            view.Show("stuck", stuck, new Point(100, 100));
            var main = new FlowTraceInput { PathEnabled = false };
            var answer = new Guard357Input();
            var player = new Player { View = view };
            // A deterministic nonzero draw: this test never passes by luck
            // because Random happened to choose (0, 0).
            typeof(Player).GetField("_rng", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(player, new Guard357MaximumRandom());
            answer.OnTap = delegate(int x, int y, Func<bool> cancelled) { player.Stop(); return true; };
            var recovery = new FlowRunNode { Watch = true, Recovery = true };
            recovery.Reactions.Add(ReactionOn(1, "Fechar", stuck, new Point(100, 100), new Size(320, 240), Taps(70), answer, "continue"));
            var run = GuardRun(main, stuck, recovery);
            var settings = FlowFixSettings(false);
            settings.JitterPx = 30;
            try
            {
                player.StartFlow(run, settings, null, null, "", 0);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 3000), "a ação exata de recuperação não terminou");
                Equal(1, answer.Taps.Count, "não enviou exatamente um clique de recuperação");
                Equal(new Point(70, 70), answer.Taps[0], "o jitter desviou o clique do ponto ensinado");
                Assert(CountX(main.Events, "C31") > 0, "o controle positivo não aplicou jitter30 no macro normal");
            }
            finally { player.StopAndWait(3000); Player.GuardMinuteMs = old; }
        }

        // Simulate a press already started when the target loses focus. The
        // cancellation callback observes that loss inside Tap, not before it.
        private static void TestFlowGuardInterruptedClick()
        {
            int old = Player.GuardMinuteMs;
            Player.GuardMinuteMs = 180;
            var stuck = Sticker(30, 20, 841);
            var view = new ScriptedView(Backdrop(320, 240, 842));
            view.Show("stuck", stuck, new Point(100, 100));
            var main = new FlowTraceInput { PathEnabled = false };
            var answer = new Guard357Input();
            var player = new Player { View = view };
            int healthy = 1, cancelledInside = 0;
            answer.OnTap = delegate(int x, int y, Func<bool> cancelled)
            {
                Interlocked.Exchange(ref healthy, 0);
                if (cancelled != null && cancelled()) Interlocked.Exchange(ref cancelledInside, 1);
                return false;
            };
            var recovery = new FlowRunNode { Watch = true, Recovery = true };
            recovery.Reactions.Add(ReactionOn(1, "Fechar", stuck, new Point(100, 100), new Size(320, 240), Taps(70), answer, "continue"));
            var run = GuardRun(main, stuck, recovery);
            run.Reactions[0].RecoveryMaxMinutes = 30;
            try
            {
                player.StartFlow(run, FlowFixSettings(true), delegate { return Interlocked.CompareExchange(ref healthy, 0, 0) == 1; }, null, "sem foco", 0);
                Assert(WaitUntil(delegate { return answer.Taps.Count > 0; }, 2000), "não chegou ao clique de recuperação");
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 1200), "uma ação parcialmente enviada ficou esperando foco para ser repetida");
                Equal(1, Interlocked.CompareExchange(ref cancelledInside, 0, 0), "o fake não perdeu foco dentro da ação");
                Interlocked.Exchange(ref healthy, 1);
                Thread.Sleep(100);
                Equal(1, answer.Taps.Count, "repetiu o clique incerto ao recuperar foco");
                Assert(!player.IsRunning, "retomou uma recuperação encerrada por clique incerto");
            }
            finally { player.StopAndWait(3000); Player.GuardMinuteMs = old; }
        }

        // An action-free Back is safety-sensitive too: there is no click's
        // later recheck to catch a lobby that vanished during the question.
        private static void TestFlowGuardQuestionChangedScene()
        {
            int old = Player.GuardMinuteMs;
            Player.GuardMinuteMs = 180;
            var stuck = Sticker(30, 20, 851);
            var lobby = Sticker(30, 20, 852);
            var view = new ScriptedView(Backdrop(320, 240, 853));
            view.Show("stuck", stuck, new Point(100, 100));
            var input = new FlowTraceInput { PathEnabled = false };
            var player = new Player { View = view };
            var recovery = new FlowRunNode { Watch = true, Recovery = true };
            var back = ReactionOn(1, "Lobby", lobby, new Point(200, 100), new Size(320, 240), null, null, "back");
            recovery.Reactions.Add(back);
            var run = GuardRun(input, stuck, recovery);
            int entered = 0, returned = 0, asked = 0;
            player.FlowNodeChanged += delegate(FlowRunNode n)
            {
                if (n == recovery)
                {
                    Interlocked.Exchange(ref entered, 1);
                    view.Hide("stuck"); view.Show("lobby", lobby, new Point(200, 100));
                }
                else if (Interlocked.CompareExchange(ref entered, 0, 0) == 1) Interlocked.Increment(ref returned);
            };
            input.OnTap = delegate { if (Interlocked.CompareExchange(ref returned, 0, 0) != 0) player.Stop(); };
            run.Rehearsal = new ScriptedRehearsal { Answer = delegate(FlowRunReaction r)
            {
                if (r == back) { Interlocked.Increment(ref asked); view.Hide("lobby"); }
                return FlowAnswer.Go;
            } };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 3000), "a cena vencida do ensaio não encerrou a recuperação");
                Equal(1, Interlocked.CompareExchange(ref asked, 0, 0), "não exercitou a pergunta do lobby");
                Equal(0, Interlocked.CompareExchange(ref returned, 0, 0), "confirmou o retorno com a imagem anterior à pergunta");
            }
            finally { player.StopAndWait(3000); Player.GuardMinuteMs = old; }
        }

        private static void TestFlowGuardSlowPreclick()
        {
            int old = Player.GuardMinuteMs;
            Player.GuardMinuteMs = 250;
            var stuck = Sticker(30, 20, 861);
            var view = new ScriptedView(Backdrop(320, 240, 862));
            view.Show("stuck", stuck, new Point(100, 100));
            var main = new FlowTraceInput { PathEnabled = false };
            var answer = new Guard357Input();
            var player = new Player { View = view };
            var recovery = new FlowRunNode { Watch = true, Recovery = true };
            recovery.Reactions.Add(ReactionOn(1, "Fechar", stuck, new Point(100, 100), new Size(320, 240), Taps(70), answer, "continue"));
            var run = GuardRun(main, stuck, recovery);
            run.Reactions[0].RecoveryMaxMinutes = 1;
            int entered = 0, grabs = 0, delayed = 0;
            player.FlowNodeChanged += delegate(FlowRunNode n) { if (n == recovery) Interlocked.Exchange(ref entered, 1); };
            view.BeforeGrab = delegate
            {
                if (Interlocked.CompareExchange(ref entered, 0, 0) == 1 && Interlocked.Increment(ref grabs) == 3)
                {
                    // First two captures recognise the card. The third is
                    // the extra check immediately before sending its click.
                    Interlocked.Exchange(ref delayed, 1);
                    Thread.Sleep(400);
                }
            };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 3000), "a captura lenta não encerrou a recuperação");
                Equal(1, Interlocked.CompareExchange(ref delayed, 0, 0), "não chegou à recaptura lenta na fronteira pré-clique");
                Equal(0, answer.Taps.Count, "enviou um clique depois do prazo gasto pela própria recaptura");
            }
            finally { player.StopAndWait(3000); Player.GuardMinuteMs = old; }
        }

        private static void TestFlowGuardDisplacedClick()
        {
            // Builder: an unrestricted match and alternate click images must
            // never claim a single taught, position-bound recovery action.
            var model = GuardModelTrigger(871);
            var click = new Reaction { Name = "Fechar", Act = "clicks", Then = "continue", Where = "all", ClickRefW = 320, ClickRefH = 240 };
            click.Images.Add(ImageOfSticker(Sticker(30, 20, 873), new Point(40, 40), new Size(320, 240)));
            click.Clicks.Add(new ReactionClick { X = 50, Y = 50 });
            model.Next.Reactions.Insert(0, click);
            var flow = new Flow { Name = "posição ensinada", Main = "principal.json", Reactions = { model } };
            int left, behind; string refusal;
            Assert(!MainForm.BuildRunTree(new FlowRun(), flow, new Macro(), true, new Rectangle(0, 0, 320, 240), new DesktopInput(), null,
                Size.Empty, new List<WindowMappedInput>(), out left, out behind, out refusal), "aceitou busca na tela toda para um clique de recuperação fixo");
            click.Where = "near";
            click.Images.Add(ImageOfSticker(Sticker(30, 20, 874), new Point(180, 100), new Size(320, 240)));
            Assert(!MainForm.BuildRunTree(new FlowRun(), flow, new Macro(), true, new Rectangle(0, 0, 320, 240), new DesktopInput(), null,
                Size.Empty, new List<WindowMappedInput>(), out left, out behind, out refusal), "aceitou duas imagens de lugares diferentes para o mesmo clique de recuperação");
            click.Images.RemoveAt(1);
            Assert(MainForm.BuildRunTree(new FlowRun(), flow, new Macro(), true, new Rectangle(0, 0, 320, 240), new DesktopInput(), null,
                Size.Empty, new List<WindowMappedInput>(), out left, out behind, out refusal), "recusou o controle positivo com imagem única e perto: " + refusal);

            // Runtime: even NearOnly has search tolerance. A moved popup may
            // still match, but its old absolute point must not receive a click.
            int old = Player.GuardMinuteMs;
            Player.GuardMinuteMs = 180;
            var stuck = Sticker(30, 20, 875);
            var card = Sticker(30, 20, 876);
            var view = new ScriptedView(Backdrop(320, 240, 877));
            view.Show("stuck", stuck, new Point(100, 100));
            var main = new FlowTraceInput { PathEnabled = false };
            var answer = new Guard357Input();
            var player = new Player { View = view };
            var recovery = new FlowRunNode { Watch = true, Recovery = true };
            var action = ReactionOn(1, "Fechar", card, new Point(40, 40), new Size(320, 240), Taps(50), answer, "continue");
            recovery.Reactions.Add(action);
            int entered = 0;
            player.FlowNodeChanged += delegate(FlowRunNode n)
            {
                if (n == recovery)
                {
                    Interlocked.Exchange(ref entered, 1);
                    view.Hide("stuck"); view.Show("card", card, new Point(48, 40));
                }
            };
            // Prove the displaced pixels are recognisable by the ordinary
            // matcher, so "zero clicks" does not pass for the wrong reason.
            var moved = CopyOf(Backdrop(320, 240, 877));
            Paste(moved, card, new Point(48, 40));
            Assert(Player.LookFor(action, moved, null).Found, "a imagem deslocada não atingiu a fronteira do teste");
            var run = GuardRun(main, stuck, recovery);
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 3000), "a imagem deslocada não encerrou a recuperação");
                Equal(1, Interlocked.CompareExchange(ref entered, 0, 0), "não entrou na recuperação com popup deslocado");
                Equal(0, answer.Taps.Count, "a imagem deslocada autorizou clique no lugar antigo");
            }
            finally { player.StopAndWait(3000); Player.GuardMinuteMs = old; }
        }

        private static void TestFlowGuardLayout()
        {
            // FakePageHost has no hotkeys, player, capture or native input.
            // Quiet/cloaked forms exercise layout without showing the app.
            const string macroName = "Guard357 Layout";
            FreshFlows();
            SaveMacro(ClientMacro(macroName, 1), macroName);
            var reaction = GuardModelTrigger(881);
            reaction.StallAfterMinutes = 120;
            reaction.RecoveryMaxMinutes = 30;
            var flow = new Flow { Name = "Recuperação ensinada", Main = macroName + ".json", LoopMode = "time", MaxMinutes = 120, MaxRecoveries = 5 };
            flow.Reactions.Add(reaction);
            FlowLibrary.Save(flow, flow.Name);
            try
            {
                foreach (float scale in new[] { 1f, 1.25f, 1.5f })
                {
                    AtDpi(96.0 * scale, delegate
                    {
                        float previousScale = Draw.TextScale;
                        Draw.TextScale = scale;
                        string at = ((int)(scale * 100)) + "%";
                        var settings = new Settings();
                        var theme = Theme.Resolve(settings);
                        try
                        {
                            using (var form = Quiet<ReactionForm>(delegate { return new ReactionForm(theme, settings, 1, reaction,
                                new List<LibraryEntry>(), null, null, new ReactionFormExtras { MainKind = "desktop", MainName = macroName }); }))
                            {
                                form.Show();
                                PumpFor(30);
                                var stall = PageField<Stepper>(form, "_stall");
                                var limit = PageField<Stepper>(form, "_recoverLimit");
                                var hint = PageField<TextLabel>(form, "_recoverHint");
                                Assert(stall.Visible && limit.Visible && hint.Visible, "a prova não abriu todos os campos de recuperação a " + at);
                                Equal("120 min", stall.ShownText, "não exibiu o prazo máximo a " + at);
                                Equal("30 min", limit.ShownText, "não exibiu o limite máximo a " + at);
                                CheckLayout(form, "recuperação com prazos máximos a " + at);
                                Assert(form.Height <= Screen.FromControl(form).WorkingArea.Height, "o editor ultrapassa a altura útil a " + at);
                                var ok = PageField<IconButton>(form, "_ok");
                                var okOnEditor = form.Editor.RectangleToClient(ok.RectangleToScreen(ok.ClientRectangle));
                                var okOnForm = form.RectangleToClient(ok.RectangleToScreen(ok.ClientRectangle));
                                Assert(ok.Visible && ReferenceEquals(ok.Parent, form.Editor) && !form.Body.Contains(ok)
                                       && form.Editor.ClientRectangle.Contains(okOnEditor) && form.ClientRectangle.Contains(okOnForm),
                                    "OK não permaneceu acessível fora da rolagem a " + at);
                                form.Body.Offset = form.Body.MaxOffset;
                                PumpFor(10);
                                Equal(okOnEditor, form.Editor.RectangleToClient(ok.RectangleToScreen(ok.ClientRectangle)),
                                    "OK acompanhou a rolagem do editor a " + at);
                                Equal(okOnForm, form.RectangleToClient(ok.RectangleToScreen(ok.ClientRectangle)),
                                    "OK saiu do rodapé fixo da janela ao rolar a " + at);
                                var onBody = form.Body.RectangleToClient(limit.RectangleToScreen(limit.ClientRectangle));
                                Assert(onBody.Top >= 0 && onBody.Bottom <= form.Body.ClientSize.Height,
                                    "rolar até o fim não alcançou o limite da recuperação a " + at);
                                form.Close();
                            }

                            var host = new FakePageHost();
                            using (host.W)
                            using (var page = new FlowsPage(host))
                            {
                                host.W.Opacity = 0;
                                host.W.ShowInTaskbar = false;
                                host.W.ClientSize = new Size(900, 640);
                                page.Dock = DockStyle.Fill;
                                host.W.Controls.Add(page);
                                Kit.Retint(page, host.Theme);
                                host.W.Show();
                                page.EnterPage();
                                PumpFor(30);
                                Assert(PageField<Flow>(page, "_flow").ActiveGuardUsed, "a página não abriu o fluxo protegido a " + at);
                                var body = OpenFlowRunPane3511(page); // Ajustes, by the page itself
                                var recoveries = PageField<Stepper>(page, "_recoveries");
                                var line = PageField<SettingLine>(page, "_recoveriesLine");   // 3.6: its title and its field
                                var minutes = PageField<Stepper>(page, "_minutes");
                                var pane = PageField<Card>(page, "_pane");
                                Assert(recoveries.Visible && line.Visible && minutes.Visible,
                                    "a prova não abriu o tempo e a recuperação dos Ajustes a " + at);
                                Equal("5 vezes", recoveries.ShownText, "não exibiu o orçamento máximo a " + at);
                                CheckLayout(pane, "Ajustes com recuperação e tempo a " + at);
                                Assert(line.Caption.Length > 0 && ReferenceEquals(line, recoveries.Parent) && line.ClientRectangle.Contains(recoveries.Bounds),
                                    "o orçamento se separou do título dele a " + at);
                                Assert(body.Content.ClientRectangle.Contains(line.Bounds),
                                    "o orçamento ficou fora do conteúdo rolável dos Ajustes a " + at);
                                RevealFlowControl3511(minutes);
                                RevealFlowControl3511(recoveries);
                                RevealFlowControl3511(line);
                                var onBody = body.RectangleToClient(recoveries.RectangleToScreen(recoveries.ClientRectangle));
                                Assert(body.ClientRectangle.Contains(onBody), "o campo do orçamento não acompanha o título visível a " + at);
                                // At 150% on a short host the approved workspace
                                // may scroll externally. Require its final action
                                // to be reachable as well, not the entire pane
                                // simultaneously visible above the fold.
                                FlowRunControl3511<IconButton>(page, "_paneRecord");
                                // 3.6: the same limits where the app sets them now,
                                // the recovery's page in the reaction's panel.
                                ShowPaneTab3515(page, 1);
                                CallHidden(page, "OpenOptions", true);
                                PumpFor(20);
                                var options = OptionsNow36(page);
                                Assert(options != null && options.Visible && options.Recovery, "Recuperar se travar não abriu no painel a " + at);
                                Equal("120 min, 30 min, 5 vezes", options.MinutesControl.ShownText + ", " + options.LimitControl.ShownText + ", " + options.TimesControl.ShownText,
                                    "o painel não exibiu os limites máximos a " + at);
                                CheckLayout(options, "Recuperar se travar com limites máximos a " + at);
                                RevealFlowControl3511(options.MinutesControl);
                                RevealFlowControl3511(options.TimesControl);
                                page.LeavePage();
                                host.W.Hide();
                            }
                        }
                        finally { Draw.TextScale = previousScale; }
                    });
                }
            }
            finally { FreshFlows(); DeleteMacros(macroName); }
        }
    }
}
