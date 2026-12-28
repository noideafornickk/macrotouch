using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.5.3: the waits of a flow (a macro arrived at by a reaction, a reaction
    // before it acts), the reaction's sentence without its macro's keys, the
    // Avançado that scrolls when the screen is short, and the map that draws
    // each part of a reaction's line and brings a clicked item into view.
    internal static partial class RegressionTests
    {
        private static void RunFixes353Tests()
        {
            Run("3.5.3 motor: espera ao chegar: vale quando uma reação volta, recomeça ou passa; nunca no começo nem entre os ciclos; olha a tela, Pausar congela, Parar para na hora", TestArriveWait353);
            Run("3.5.3 motor: espera antes de agir: o que rodava para, a reação espera e age; sem ação, espera e segue o Depois; a de cima interrompe", TestActDelay353);
            Run("3.5.3 arquivo: as esperas ficam no fluxo, numa chave que as versões antigas não leem; sem espera, como antes; de 0 a 60 s", TestWaitFile353);
            Run("3.5.3 rodada: as esperas do fluxo chegam à rodada que o app monta (principal, ramificação, reação; Só olhar sem)", TestRunWaits353);
            Run("3.5.3 cartão da etapa: espera ao voltar (etapa 1) e ao entrar (as outras; não numa espera), salva na hora, dita no mapa, a 100%, 125% e 150%", TestWaitCard353);
            Run("3.5.3 mapa: a espera ao voltar da etapa 1 aparece na linha dela, como a das outras", TestMainWaitOnMap353);
            Run("3.5.3 janela da reação: Espera antes de agir salva e dita na frase; a janela rola quando não cabe (150%) e os botões ficam à vista", TestAdvancedWait353);
            Run("3.5.3 mapa: o cartão fora da vista não apaga o que vem depois dele; o clique traz o item e de onde ele vem", TestMapParts353);
        }

        private const BindingFlags Hidden353 = BindingFlags.Instance | BindingFlags.NonPublic;

        // ---------------- the engine ----------------

        // The first time `x` came after `t` (-1: never).
        private static long FirstAfter353(TimedInput input, int x, long t)
        {
            foreach (var k in input.Taps) if (k.Key == x && k.Value > t) return k.Value;
            return -1;
        }

        private static long FirstAfterAny353(TimedInput input, int[] xs, long t)
        {
            foreach (var k in input.Taps) if (Array.IndexOf(xs, k.Key) >= 0 && k.Value > t) return k.Value;
            return -1;
        }

        private static long LastBefore353(TimedInput input, int[] xs, long t)
        {
            long last = -1;
            foreach (var k in input.Taps) if (Array.IndexOf(xs, k.Key) >= 0 && k.Value < t) last = k.Value;
            return last;
        }

        private static int CountBetween353(TimedInput input, int[] xs, long from, long to)
        {
            int n = 0;
            foreach (var k in input.Taps) if (Array.IndexOf(xs, k.Key) >= 0 && k.Value > from && k.Value < to) n++;
            return n;
        }

        private static readonly int[] Main353 = { 1, 2, 3 };

        // For a failure: every tap and its time ("1@120 2@185 ...").
        private static string Timeline353(TimedInput input)
        {
            var parts = new List<string>();
            foreach (var k in input.Taps) parts.Add(k.Key + "@" + k.Value);
            return string.Join(" ", parts.ToArray());
        }

        private static void TestArriveWait353()
        {
            var size = new Size(640, 360);
            var restartPic = Sticker(60, 40, 3532);   // "Reiniciar": recomeça o principal
            var bossPic = Sticker(60, 40, 3533);      // passa para a Luta
            var endPic = Sticker(60, 40, 3534);       // na Luta: volta ao principal
            var lootPic = Sticker(60, 40, 3535);      // continua: nenhuma espera
            var view = new ScriptedView(Backdrop(640, 360, 3531));
            var input = new TimedInput();
            var fight = new FlowRunNode { Id = "luta", Name = "Luta do boss", Steps = Taps(101, 102), Input = input, Speed = 1, ArriveMs = 800 };
            var restartR = ReactionOn(0, "Reiniciar", restartPic, new Point(100, 100), size, Taps(50), input, "restart");
            var bossR = ReactionOn(1, "Chefão", bossPic, new Point(300, 100), size, Taps(51), input, "switch");
            bossR.Next = fight;
            var lootR = ReactionOn(2, "Recompensa", lootPic, new Point(300, 250), size, Taps(60), input, "continue");
            var endR = ReactionOn(3, "Fim", endPic, new Point(450, 250), size, Taps(70), input, "back");
            fight.Reactions.Add(endR);
            var run = new FlowRun { MainName = "Enel-Portal", Main = Taps(1, 2, 3), MainInput = input, CheckEveryMs = 20, MainArriveMs = 1500, Reactions = { restartR, bossR, lootR } };
            var player = new Player { View = view };
            var said = new List<string>();
            player.StateChanged += delegate(PlayerState st, string msg) { lock (said) said.Add(msg); };
            try
            {
                player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                // The start: at once (Ao rodar's countdown is 0 here), never its wait.
                Assert(WaitUntil(delegate { return input.TimeOf(1, 0) >= 0; }, 3000), "o principal não começou");
                Assert(input.TimeOf(1, 0) < 1000, "o começo do fluxo esperou a espera ao chegar (" + input.TimeOf(1, 0) + " ms)");
                // Its own cycles: no wait between them.
                Assert(WaitUntil(delegate { return input.TimeOf(1, 2) >= 0; }, 3000), "o principal não repetiu");
                long cycleGap = input.TimeOf(1, 2) - input.TimeOf(3, 1);
                Assert(cycleGap < 600, "entre um ciclo e outro do principal houve espera (" + cycleGap + " ms)");

                // Recomeça: 1,5 s before its first step; the screen is looked at meanwhile.
                view.Show("restart", restartPic, new Point(100, 100));
                Assert(WaitUntil(delegate { return input.TimeOf(50, 0) >= 0; }, 3000), "o Reiniciar não agiu");
                view.Hide("restart");
                long restartAt = input.TimeOf(50, 0);
                Thread.Sleep(250);
                Equal(-1L, FirstAfter353(input, 1, restartAt), "o principal recomeçou antes da espera");
                lock (said)
                    Assert(said.Exists(m => m.StartsWith("Esperando ") && m.Contains(" s para começar o Enel-Portal")),
                           "a linha não disse a espera: " + string.Join(" | ", said.ToArray()));
                view.Show("loot", lootPic, new Point(300, 250));
                Assert(WaitUntil(delegate { return input.TimeOf(60, 0) >= 0; }, 3000), "durante a espera, a tela não foi olhada (a Recompensa não agiu)");
                view.Hide("loot");
                long lootAt = input.TimeOf(60, 0);
                Assert(lootAt < restartAt + 1450, "a Recompensa só agiu depois da espera (" + (lootAt - restartAt) + " ms)");
                Assert(WaitUntil(delegate { return FirstAfter353(input, 1, restartAt) >= 0; }, 6000), "o principal não recomeçou depois da espera");
                long restartGap = FirstAfter353(input, 1, restartAt) - restartAt;
                Assert(restartGap >= 1450, "o principal recomeçou antes de 1,5 s (" + restartGap + " ms)");
                Assert(restartGap < 1500 + 2500, "o principal demorou demais para recomeçar (" + restartGap + " ms)");
                lock (said) Equal("Rodando", said[said.Count - 1], "depois da espera, a linha não voltou a Rodando");

                // Passa para: the fight waits its 0,8 s (the main's is not its).
                view.Show("boss", bossPic, new Point(300, 100));
                Assert(WaitUntil(delegate { return input.TimeOf(51, 0) >= 0; }, 3000), "o Chefão não agiu");
                view.Hide("boss");
                long bossAt = input.TimeOf(51, 0);
                Assert(WaitUntil(delegate { return input.TimeOf(101, 0) >= 0; }, 4000), "a Luta não começou");
                long fightGap = input.TimeOf(101, 0) - bossAt;
                Assert(fightGap >= 780, "a Luta começou antes da espera dela (" + fightGap + " ms)");
                Assert(fightGap < 1450, "a Luta esperou a espera do principal, não a dela (" + fightGap + " ms)");
                Equal(0, CountBetween353(input, Main353, bossAt, input.TimeOf(101, 0)), "o principal rodou durante a espera da Luta");
                // Its own cycles: no wait.
                Assert(WaitUntil(delegate { return input.TimeOf(101, 1) >= 0; }, 3000), "a Luta não repetiu");
                long fightCycle = input.TimeOf(101, 1) - input.TimeOf(102, 0);
                Assert(fightCycle < 600, "entre um ciclo e outro da Luta houve espera (" + fightCycle + " ms)");

                // Volta: the main's 1,5 s again.
                view.Show("end", endPic, new Point(450, 250));
                Assert(WaitUntil(delegate { return input.TimeOf(70, 0) >= 0; }, 3000), "o Fim não agiu");
                view.Hide("end");
                long endAt = input.TimeOf(70, 0);
                Assert(WaitUntil(delegate { return FirstAfter353(input, 1, endAt) >= 0; }, 6000), "o principal não voltou");
                long backGap = FirstAfter353(input, 1, endAt) - endAt;
                Assert(backGap >= 1450, "a volta ao principal não esperou 1,5 s (" + backGap + " ms)");

                // Continua: none (it goes on where it stopped).
                view.Show("loot", lootPic, new Point(300, 250));
                Assert(WaitUntil(delegate { return input.TimeOf(60, 1) >= 0; }, 3000), "a Recompensa não agiu de novo");
                view.Hide("loot");
                long loot2 = input.TimeOf(60, 1);
                Assert(WaitUntil(delegate { return FirstAfterAny353(input, Main353, loot2) >= 0; }, 3000), "o principal não continuou");
                long goOn = FirstAfterAny353(input, Main353, loot2) - loot2;
                Assert(goOn < 700, "Continua esperou a espera ao chegar (" + goOn + " ms)");
            }
            finally { player.StopAndWait(3000); }

            // Pausar in the middle of a wait freezes it; Parar ends it at once.
            foreach (bool stop in new[] { false, true })
            {
                var view2 = new ScriptedView(Backdrop(640, 360, 3536));
                var input2 = new TimedInput();
                var restart2 = ReactionOn(0, "Reiniciar", restartPic, new Point(100, 100), size, Taps(50), input2, "restart");
                var run2 = new FlowRun { MainName = "Enel-Portal", Main = Taps(1, 2, 3), MainInput = input2, CheckEveryMs = 20,
                                         MainArriveMs = stop ? Flow.MaxWaitMs : 1200, Reactions = { restart2 } };
                var player2 = new Player { View = view2 };
                try
                {
                    player2.StartFlow(run2, PlayerSettings(false), null, null, "", 0);
                    Assert(WaitUntil(delegate { return input2.TimeOf(1, 0) >= 0; }, 3000), "o principal não começou (" + (stop ? "Parar" : "Pausar") + ")");
                    view2.Show("restart", restartPic, new Point(100, 100));
                    Assert(WaitUntil(delegate { return input2.TimeOf(50, 0) >= 0; }, 3000), "o Reiniciar não agiu (" + (stop ? "Parar" : "Pausar") + ")");
                    view2.Hide("restart");
                    long at = input2.TimeOf(50, 0);
                    Thread.Sleep(400);
                    if (stop)
                    {
                        var took = Stopwatch.StartNew();
                        player2.StopAndWait(3000);
                        Assert(took.ElapsedMilliseconds < 1500, "Parar no meio de uma espera de 60 s demorou " + took.ElapsedMilliseconds + " ms");
                        Assert(!player2.IsRunning, "Parar no meio da espera não parou o fluxo");
                        Thread.Sleep(300);
                        Equal(-1L, FirstAfter353(input2, 1, at), "depois de Parar, o principal rodou");
                        continue;
                    }
                    player2.RequestPause();
                    Thread.Sleep(1500);
                    Equal(-1L, FirstAfter353(input2, 1, at), "com Pausar no meio da espera, o principal começou");
                    player2.Resume();
                    Assert(WaitUntil(delegate { return FirstAfter353(input2, 1, at) >= 0; }, 5000), "depois de Pausar, o principal não começou");
                    long gap = FirstAfter353(input2, 1, at) - at;
                    Assert(gap >= 400 + 1500 + 700, "Pausar não congelou a espera (" + gap + " ms)");
                }
                finally { player2.StopAndWait(3000); }
            }
        }

        private static void TestActDelay353()
        {
            var size = new Size(640, 360);
            var avisoPic = Sticker(60, 40, 3542);   // espera e clica (continua)
            var topPic = Sticker(60, 40, 3543);     // a de cima: age durante a espera do Aviso
            var onlyPic = Sticker(60, 40, 3544);    // sem ação: espera e passa para a Luta
            // With no wait it acts at once (the probe that the times below are the wait's).
            foreach (int delay in new[] { 0, 1000 })
            {
                var view = new ScriptedView(Backdrop(640, 360, 3541));
                var input = new TimedInput();
                var fight = new FlowRunNode { Id = "luta", Name = "Luta", Steps = Taps(101), Input = input, Speed = 1 };
                var topR = ReactionOn(0, "De cima", topPic, new Point(450, 50), size, Taps(40), input, "continue");
                var avisoR = ReactionOn(1, "Aviso", avisoPic, new Point(100, 100), size, Taps(50), input, "continue");
                avisoR.ActDelayMs = delay;
                var onlyR = ReactionOn(2, "Só espera", onlyPic, new Point(300, 250), size, null, null, "switch");
                onlyR.ActDelayMs = 700;
                onlyR.Next = fight;
                var run = new FlowRun { MainName = "Enel-Portal", Main = Taps(1, 2, 3), MainInput = input, CheckEveryMs = 20, Reactions = { topR, avisoR, onlyR } };
                var player = new Player { View = view };
                var said = new List<string>();
                player.StateChanged += delegate(PlayerState st, string msg) { lock (said) said.Add(msg); };
                // The engine's word that the Aviso (index 1) may act again: looked
                // for, not found, armed (a reaction that acted waits for that).
                var wantRearm = new ManualResetEvent(false);
                var rearmed = new ManualResetEvent(false);
                player.FlowLooked += delegate(FlowLook look)
                {
                    if (!wantRearm.WaitOne(0)) return;
                    foreach (var sn in look.Seen) if (sn.Index == 1 && sn.Watched && sn.Armed && !sn.Found) rearmed.Set();
                };
                try
                {
                    player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                    Assert(WaitUntil(delegate { return input.TimeOf(1, 0) >= 0; }, 3000), "o principal não começou");
                    Thread.Sleep(200);
                    view.Show("aviso", avisoPic, new Point(100, 100));
                    Assert(WaitUntil(delegate { return input.TimeOf(50, 0) >= 0; }, 4000), "o Aviso não agiu (espera " + delay + ")");
                    view.Hide("aviso");
                    long clickAt = input.TimeOf(50, 0);
                    long lastMain = LastBefore353(input, Main353, clickAt);
                    if (delay == 0)
                    {
                        Assert(clickAt - lastMain < 500, "sem espera, o Aviso demorou para agir (" + (clickAt - lastMain) + " ms)");
                        continue;
                    }
                    // What ran stopped when it was seen; the wait; then its click.
                    Assert(clickAt - lastMain >= 950, "o Aviso não esperou 1 s (" + (clickAt - lastMain) + " ms desde o último passo do principal)");
                    lock (said)
                        Assert(said.Exists(m => m.StartsWith("Esperando ") && m.EndsWith(" s para agir: Aviso")), "a linha não disse a espera do Aviso: " + string.Join(" | ", said.ToArray()));
                    // In its wait, the one above acts; what is left of the wait comes after.
                    Assert(WaitUntil(delegate { return FirstAfterAny353(input, Main353, clickAt) >= 0; }, 3000), "depois do Aviso, o principal não continuou");
                    wantRearm.Set();
                    Assert(rearmed.WaitOne(3000), "o Aviso não voltou a ser olhado sem a imagem dele (a prova abaixo não valeria)");
                    view.Show("aviso", avisoPic, new Point(100, 100));
                    Thread.Sleep(350);
                    Equal(-1L, input.TimeOf(50, 1), "o Aviso agiu de novo antes da espera");
                    view.Show("top", topPic, new Point(450, 50));
                    Assert(WaitUntil(delegate { return input.TimeOf(40, 0) >= 0; }, 3000), "na espera do Aviso, a reação de cima não agiu");
                    view.Hide("top");
                    bool acted2 = WaitUntil(delegate { return input.TimeOf(50, 1) >= 0; }, 4000);
                    string why2 = "";
                    if (!acted2) lock (said) why2 = Timeline353(input) + " | " + string.Join(" / ", said.ToArray());
                    Assert(acted2, "depois da de cima, o Aviso não agiu: " + why2);
                    view.Hide("aviso");
                    Assert(input.TimeOf(40, 0) < input.TimeOf(50, 1), "o Aviso agiu antes da de cima");
                    // Nothing to do: its wait, then its Depois (passes to the fight).
                    long before = input.TimeOf(50, 1);
                    Assert(WaitUntil(delegate { return FirstAfterAny353(input, Main353, before) >= 0; }, 3000), "depois do segundo Aviso, o principal não continuou");
                    view.Show("only", onlyPic, new Point(300, 250));
                    Assert(WaitUntil(delegate { return input.TimeOf(101, 0) >= 0; }, 4000), "a reação sem ação não passou para a Luta");
                    view.Hide("only");
                    long fightAt = input.TimeOf(101, 0);
                    long lastMain2 = LastBefore353(input, Main353, fightAt);
                    Assert(fightAt - lastMain2 >= 650, "a reação sem ação passou antes da espera dela (" + (fightAt - lastMain2) + " ms)");
                }
                finally { player.StopAndWait(3000); }
            }
            // Parar in a reaction's long wait: at once.
            {
                var view = new ScriptedView(Backdrop(640, 360, 3545));
                var input = new TimedInput();
                var avisoR = ReactionOn(0, "Aviso", avisoPic, new Point(100, 100), size, Taps(50), input, "continue");
                avisoR.ActDelayMs = Flow.MaxWaitMs;
                var run = new FlowRun { MainName = "Enel-Portal", Main = Taps(1, 2, 3), MainInput = input, CheckEveryMs = 20, Reactions = { avisoR } };
                var player = new Player { View = view };
                try
                {
                    player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                    Assert(WaitUntil(delegate { return input.TimeOf(1, 0) >= 0; }, 3000), "o principal não começou (Parar)");
                    view.Show("aviso", avisoPic, new Point(100, 100));
                    Thread.Sleep(600);
                    var took = Stopwatch.StartNew();
                    player.StopAndWait(3000);
                    Assert(took.ElapsedMilliseconds < 1500, "Parar na espera de 60 s de uma reação demorou " + took.ElapsedMilliseconds + " ms");
                    Equal(-1L, input.TimeOf(50, 0), "depois de Parar, a reação agiu");
                }
                finally { player.StopAndWait(3000); }
            }
        }

        // ---------------- the run the app builds ----------------

        private static void TestRunWaits353()
        {
            FreshFlows();
            var main = ClientMacro("Enel-Portal", 3);
            SaveMacro(main, "Enel-Portal");
            string fightPath = SaveMacro(ClientMacro("Luta do boss", 2), "Luta do boss");
            try
            {
                var flow = BossFlow35();
                flow.Reactions[1].Next.Macro = FlowLibrary.MacroFileOf(fightPath);
                flow.MainArriveMs = 4000;
                flow.Reactions[1].Next.ArriveMs = 900;       // Tela do chefão -> Luta do boss
                flow.Reactions[2].ActDelayMs = 1200;         // Recompensa
                flow.Reactions[1].Next.Reactions[0].ActDelayMs = 300;   // Boss derrotado, in the fight
                var run = new FlowRun();
                int left;
                string refusal;
                Assert(MainForm.BuildRunTree(run, flow, main, true, new Rectangle(0, 0, 640, 360), new DesktopInput(), null, Size.Empty, new List<WindowMappedInput>(), out left, out refusal),
                       "a rodada não montou: " + refusal);
                Func<string, FlowRunReaction> of = delegate(string name) { return run.AllReactions().Find(x => x.Name == name); };
                Equal(4000, run.MainArriveMs, "a espera do principal não chegou à rodada");
                Equal(900, of("Tela do chefão").Next.ArriveMs, "a espera da ramificação não chegou à rodada");
                Equal(1200, of("Recompensa").ActDelayMs, "a espera antes de agir não chegou à rodada");
                Equal(300, of("Boss derrotado").ActDelayMs, "a espera de uma reação da ramificação não chegou à rodada");
                Equal(0, of("Tela do chefão").ActDelayMs, "uma reação sem espera ganhou uma");
                Assert(of("Desconectou").Next.Watch && of("Desconectou").Next.ArriveMs == 0, "o Só olhar ganhou uma espera na rodada");
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss"); }
        }

        // ---------------- the file ----------------

        private static void TestWaitFile353()
        {
            var ser = Flow.NewSerializer();
            // Without a wait: as 3.5.2 wrote it (plain, or under the branches' key).
            var plain = new Flow { Name = "Sem espera", Main = "Enel-Portal.json" };
            plain.Reactions.Add(Reaction35("Aviso", "continue"));
            var root = (Dictionary<string, object>)ser.DeserializeObject(plain.ToJson());
            Assert(root.ContainsKey("Reactions") && !root.ContainsKey(Flow.WaitedKey), "sem espera, o fluxo simples não saiu como antes");
            root = (Dictionary<string, object>)ser.DeserializeObject(BossFlow35().ToJson());
            Assert(root.ContainsKey(Flow.BranchedKey) && !root.ContainsKey(Flow.WaitedKey), "sem espera, o fluxo com ramificação não saiu como antes");
            // Each wait: the key no older version reads, and read back whole.
            foreach (string which in new[] { "main", "reaction", "node", "plain" })
            {
                Flow g = which == "plain" ? new Flow { Name = "Simples", Main = "Enel-Portal.json" } : BossFlow35();
                if (which == "plain") { g.Reactions.Add(Reaction35("Aviso", "continue")); g.Reactions[0].ActDelayMs = 1500; }
                else if (which == "main") g.MainArriveMs = 5000;
                else if (which == "reaction") g.Reactions[2].ActDelayMs = 2500;
                else g.Reactions[1].Next.ArriveMs = 800;
                string json = g.ToJson();
                var r2 = (Dictionary<string, object>)ser.DeserializeObject(json);
                Assert(r2.ContainsKey(Flow.WaitedKey) && !r2.ContainsKey("Reactions") && !r2.ContainsKey(Flow.BranchedKey),
                       "com a espera (" + which + "), o fluxo saiu numa chave que uma versão antiga lê (ela rodaria sem a espera)");
                var back = Flow.FromJson(json);
                Assert(back != null, "o fluxo com espera (" + which + ") não foi lido de volta");
                if (which == "plain") Equal(1500, back.Reactions[0].ActDelayMs, "a espera antes de agir não voltou do arquivo");
                else if (which == "main") Equal(5000, back.MainArriveMs, "a espera do principal não voltou do arquivo");
                else if (which == "reaction") Equal(2500, back.Reactions[2].ActDelayMs, "a espera da reação não voltou do arquivo");
                else Equal(800, back.Reactions[1].Next.ArriveMs, "a espera da ramificação não voltou do arquivo");
                Equal(TreeText35(g), TreeText35(back), "o fluxo com espera (" + which + ") voltou do arquivo com outra árvore");
            }
            // Two places at once: damaged.
            string twice = "{\"Name\":\"x\",\"Main\":\"a.json\",\"Reactions\":[],\"" + Flow.WaitedKey + "\":[]}";
            bool refused = false;
            try { Flow.FromJson(twice); } catch (InvalidDataException) { refused = true; }
            Assert(refused, "um arquivo com as reações em dois lugares foi aceito");
            // Ranges: up to 60 s, in tenths; never below 0; a "Só olhar" never waits.
            var h = BossFlow35();
            h.MainArriveMs = 70000;
            h.Reactions[2].ActDelayMs = 2549;
            h.Reactions[1].Next.ArriveMs = -5;
            h.Reactions[0].Next.ArriveMs = 3000;   // Desconectou passes to a "Só olhar"
            h.Sanitized();
            Equal(Flow.MaxWaitMs, h.MainArriveMs, "a espera passou de 60 s");
            Equal(2500, h.Reactions[2].ActDelayMs, "a espera não ficou em décimos de segundo");
            Equal(0, h.Reactions[1].Next.ArriveMs, "a espera negativa ficou");
            Assert(h.Reactions[0].Next.IsWatch, "a Desconectou não passa para um Só olhar (a prova não valeria)");
            Equal(0, h.Reactions[0].Next.ArriveMs, "o Só olhar ficou com uma espera (nada roda lá)");
            // The rehearsal's mark: the wait is part of what was rehearsed; with none,
            // the signature is the one of before (a reaction checked stays checked).
            var r = Reaction35("Aviso", "continue");
            string sig0 = r.Signature();
            r.MarkChecked(true, "ok");
            r.ActDelayMs = 1500;
            Assert(!r.IsChecked, "mudar a espera antes de agir manteve o ensaio");
            r.ActDelayMs = 0;
            Assert(r.IsChecked && r.Signature() == sig0, "sem espera, a assinatura do ensaio mudou");
            // The old signature cannot tell continue from restart or stop.
            // Keep this evidence in the file without claiming fresh proof.
            var old = new Reaction { Name = "Aviso", Act = "none", Then = "continue" };
            old.Images.Add(new ReactionImage { Png = "x", X = 10, Y = 10, W = 40, H = 30, RefW = 640, RefH = 360 });
            old.Checked = "ok";
            old.CheckedSig = "605BAAF5AEE8BF94";
            Assert(!old.IsChecked, "um selo ambíguo da 3.5.2 dispensou uma nova conferência");
            old.MarkChecked(true, "nova conferência");
            Assert(old.IsChecked, "a conferência atual não foi preservada");
            // The copies keep them: the Avançado's (Clone), a flow's.
            Equal(2000, FlowsPage.Clone(new Reaction { ActDelayMs = 2000 }).ActDelayMs, "a cópia do Avançado perdeu a espera antes de agir");
            var k = BossFlow35();
            k.MainArriveMs = 3000;
            k.Reactions[1].Next.ArriveMs = 1000;
            var kc = k.Clone();
            Equal(3000, kc.MainArriveMs, "a cópia do fluxo perdeu a espera do principal");
            Equal(1000, kc.Reactions[1].Next.ArriveMs, "a cópia do fluxo perdeu a espera da ramificação");
            // Words: "5 s", "2,5 s", "0,8 s".
            Equal("5 s", FlowsPage.WaitWords(5000), "a espera de 5 s em palavras");
            Equal("2,5 s", FlowsPage.WaitWords(2500), "a espera de 2,5 s em palavras");
            Equal("0,8 s", FlowsPage.WaitWords(800), "a espera de 0,8 s em palavras");
        }

        // ---------------- the macro's card ----------------

        private static void TestWaitCard353()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    var card = PageField<NodeCard>(page, "_nodeCard");
                    MapComplete3515(page);   // the lying map: a clock with each wait
                    ClickMap(map, map.CenterOfMain);
                    Assert(OwnVisibleState(card) && card.ForMain && card.WaitShown && OwnVisibleState(card.WaitControl), "o cartão do principal não ofereceu a espera ao voltar");
                    StringContains(card.WaitHint, "Conta quando o fluxo volta para cá, antes do primeiro passo.", "a espera do principal não disse quando vale");
                    StringContains(card.WaitHint, "A primeira vez começa na hora.", "a espera do principal foi confundida com a contagem antes de Rodar");
                    Equal("0 s", card.WaitControl.ShownText, "sem espera, o campo não disse 0 s");
                    map.Refresh();
                    Equal("", map.WaitDrawn("Enel-Portal"), "sem espera, o mapa desenhou uma");
                    card.WaitControl.Value = 5000;
                    Equal(5000, Flow.Load(path).MainArriveMs, "a espera do principal não foi salva na hora");
                    map.Refresh();
                    Equal("5 s", map.WaitDrawn("Enel-Portal"), "o mapa não mostrou a espera do principal");
                    // Typed: "2,5"; "2,55" kept in tenths.
                    var v = card.WaitControl.Parse("2,5");
                    Assert(v.HasValue && v.Value == 2500, "\"2,5\" não virou 2,5 s");
                    card.WaitControl.Value = v.Value;
                    Equal(2500, Flow.Load(path).MainArriveMs, "a espera digitada não foi salva");
                    Equal("2,5 s", card.WaitControl.ShownText, "o campo não disse 2,5 s");
                    map.Refresh();
                    Equal("2,5 s", map.WaitDrawn("Enel-Portal"), "o mapa não mostrou 2,5 s");
                    card.WaitControl.Value = card.WaitControl.Parse("2,45 s").Value;
                    Equal(2500, Flow.Load(path).MainArriveMs, "a espera não ficou em décimos de segundo");
                    Equal("2,5 s", card.WaitControl.ShownText, "o campo não disse o que ficou salvo");
                    card.WaitControl.Value = 2600;
                    CheckPage35(form, page, "Fluxos com a espera do principal");
                    // The branch: its own; the main's stays.
                    var saved = Flow.Load(path);
                    string fightId = saved.Reactions.Find(x => x.Name == "Tela do chefão").Next.Id;
                    string watchId = saved.Reactions.Find(x => x.Name == "Desconectou").Next.Id;
                    ClickMap(map, map.CenterOfNode(fightId));
                    Assert(OwnVisibleState(card) && !card.ForMain && card.WaitShown, "o cartão da ramificação não ofereceu a espera");
                    Equal("0 s", card.WaitControl.ShownText, "a ramificação mostrou a espera do principal");
                    card.WaitControl.Value = 800;
                    saved = Flow.Load(path);
                    Equal(800, saved.FindNode(fightId).ArriveMs, "a espera da ramificação não foi salva");
                    Equal(2600, saved.MainArriveMs, "a espera da ramificação mexeu na do principal");
                    map.Refresh();
                    Equal("0,8 s", map.WaitDrawn("Luta do boss"), "o mapa não mostrou a espera da ramificação");
                    // The standing map says it in the stage's line.
                    Equal("espera 0,8 s · 2 passos · repete", map.Rows.Find(x => x.Name == "Tela do chefão").Next.Line, "a linha da etapa no mapa não disse a espera dela");
                    CheckPage35(form, page, "Fluxos com a espera da ramificação");
                    ClickMap(map, map.CenterOfMain);
                    if (!(OwnVisibleState(card) && card.ForMain)) ClickMap(map, map.CenterOfMain);
                    Equal("2,6 s", card.WaitControl.ShownText, "aberto de novo, o cartão do principal não mostrou a espera dele");
                    ClickMap(map, map.CenterOfNode(fightId));
                    Equal("0,8 s", card.WaitControl.ShownText, "aberto de novo, o cartão da ramificação não mostrou a espera dela");
                    // One that only waits for a screen: none (nothing plays there).
                    ClickMap(map, map.CenterOfNode(watchId));
                    Assert(OwnVisibleState(card) && !card.WaitShown && !OwnVisibleState(card.WaitControl), "uma etapa que só espera uma tela ofereceu tempo de espera");
                    // Back to 0: the flow is as 3.5.2 writes it (no key a 3.5.2 refuses).
                    ClickMap(map, map.CenterOfNode(fightId));
                    card.WaitControl.Value = 0;
                    ClickMap(map, map.CenterOfMain);
                    if (!(OwnVisibleState(card) && card.ForMain)) ClickMap(map, map.CenterOfMain);
                    card.WaitControl.Value = 0;
                    var root = (Dictionary<string, object>)Flow.NewSerializer().DeserializeObject(File.ReadAllText(path));
                    Assert(!root.ContainsKey(Flow.WaitedKey), "sem nenhuma espera, o arquivo ficou na chave das esperas");
                });
                // The card alone at 100%, 125% and 150%, wide (the wait beside how
                // it runs) and narrow (beside it or under it, as it fits): nothing
                // cut, nothing over another.
                var problems = new List<string>();
                Action<string> lay = delegate(string at)
                {
                    foreach (int width in new[] { 900, 340 })
                        using (var host = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(0, 0) })
                        {
                            var c = new NodeCard();
                            host.Controls.Add(c);
                            host.ClientSize = new Size(host.LogicalToDeviceUnits(width) + 20, host.LogicalToDeviceUnits(420));
                            c.Bounds = new Rectangle(10, 10, host.LogicalToDeviceUnits(width), 100);
                            c.FillMain("Enel-Portal", "primeiro macro · 3 passos · Roblox", false, "O fluxo começa por ele e o repete até parar.", false, true, true, "", 2500);
                            host.Show();
                            PumpFor(40);
                            c.Relayout();
                            host.ClientSize = new Size(host.ClientSize.Width, c.Bottom + 10);
                            PumpFor(20);
                            try { CheckLayout(host, "cartão do principal com a espera, " + width + " de largura, a " + at); }
                            catch (Exception ex) { problems.Add(ex.Message); }
                            var box = c.WaitControl;
                            var once = c.OnceControl;
                            bool beside = box.Left > once.Right && box.Top == once.Top;
                            bool under = box.Top >= once.Bottom && box.Left == once.Left;
                            if (width == 900 && !beside) problems.Add("a " + at + ", no cartão largo a espera não ficou ao lado de Como roda (" + once.Bounds + ", espera " + box.Bounds + ")");
                            if (!beside && !under) problems.Add("a " + at + ", com " + width + " de largura, a espera não ficou nem ao lado nem embaixo de Como roda (" + once.Bounds + ", espera " + box.Bounds + ")");
                            host.Close();
                        }
                };
                lay("100%");
                foreach (var at in new[] { new { Dpi = 120.0, Scale = 1.25f }, new { Dpi = 144.0, Scale = 1.5f } })
                    AtDpi(at.Dpi, delegate
                    {
                        try { Draw.TextScale = at.Scale; lay((int)(at.Scale * 100) + "%"); }
                        finally { Draw.TextScale = 1f; }
                    });
                Assert(problems.Count == 0, string.Join(" | ", problems.ToArray()));
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss"); }
        }

        // The first stage's own wait (counted when the flow comes back to it).
        private static void TestMainWaitOnMap353()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    var card = PageField<NodeCard>(page, "_nodeCard");
                    ClickMap(map, map.CenterOfMain);
                    Assert(!map.MainLine.Contains("espera"), "sem espera, a linha da etapa 1 disse uma: " + map.MainLine);
                    card.WaitControl.Value = 5000;
                    Equal(5000, Flow.Load(path).MainArriveMs, "a espera da etapa 1 não foi salva");
                    StringContains(map.MainLine, "espera 5 s", "o mapa não mostrou a espera da etapa 1");
                });
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss"); }
        }

        // ---------------- the reaction's window ----------------

        private static void TestAdvancedWait353()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            SaveMacro(ClientMacro("Farm PC", 4), "Farm PC");
            try
            {
                var settings = new Settings();
                var theme = Theme.Resolve(settings);
                var macros = MacroLibrary.All().FindAll(e => Path.GetFileNameWithoutExtension(e.Path) == "Farm PC");
                Assert(macros.Count == 1, "o Farm PC não está na Biblioteca (a prova não valeria)");
                var r = Reaction35("Aviso", "continue");
                r.Act = "macro";
                r.Macro = "Farm PC.json";
                r.Images.Add(new ReactionImage { Png = Sticker(40, 30, 3551).ToPngBase64(), X = 70, Y = 70, W = 40, H = 30, RefW = 640, RefH = 360 });
                r.Images.Add(new ReactionImage { Png = Sticker(40, 30, 3552).ToPngBase64(), X = 200, Y = 120, W = 40, H = 30, RefW = 640, RefH = 360 });
                var extras = new ReactionFormExtras { HasRecording = true, MainName = "Enel-Portal" };
                using (var f = new ReactionForm(theme, settings, 1, r, macros, null, null, extras))
                {
                    f.Show();
                    PumpFor(60);
                    Assert(OwnVisibleState(f.WaitControl), "a janela da reação não ofereceu a espera antes de agir");
                    Equal("0 s", f.WaitControl.ShownText, "sem espera, o campo não disse 0 s");
                    Assert(f.SayText.StartsWith("Quando Aviso aparecer, roda Farm PC uma vez."), "sem espera, a frase mudou: " + f.SayText);
                    string images = PageField<TextLabel>(f, "_images").Text;
                    StringContains(images, "Tem 3 imagens: vale qualquer uma. Trocar esta (no jogo ou da gravação) e Remover esta mudam só a que está à mostra.", "a frase das imagens não disse o que as trocas fazem");
                    Assert(images.IndexOf("uma só", StringComparison.Ordinal) < 0, "a frase das imagens ainda diz que uma troca deixa uma só: " + images);
                    f.WaitControl.Value = 2000;
                    Assert(f.SayText.StartsWith("Quando Aviso aparecer, espera 2 s e roda Farm PC uma vez."), "a frase não disse a espera antes de agir: " + f.SayText);
                    ClickControl(PageField<IconButton>(f, "_ok"));
                    Assert(f.Result != null && f.Result.ActDelayMs == 2000, "OK não levou a espera antes de agir");
                }
                var waited = FlowsPage.Clone(r);
                waited.ActDelayMs = 1500;
                using (var f = new ReactionForm(theme, settings, 1, waited, macros, null, null, extras))
                {
                    f.Show();
                    PumpFor(40);
                    Equal("1,5 s", f.WaitControl.ShownText, "a reação com espera abriu a janela sem ela");
                    f.Close();
                }
                // One that does nothing: it waits, "sem clicar".
                var n = Reaction35("Só olha", "continue");
                n.ActDelayMs = 1500;
                StringContains(ReactionCard.SayFor(n, "Enel-Portal"), "espera 1,5 s e segue, sem clicar.", "a reação sem ação não disse a espera");
                // The whole window at 100%, 125% and 150%: at 150% it holds more
                // than the screen, so the middle scrolls, and the answer's line
                // (Cancelar, OK) is in the window.
                var problems = new List<string>();
                Action<string> lay = delegate(string at)
                {
                    using (var f = new ReactionForm(theme, settings, 1, r, macros, null, null, extras))
                    {
                        f.Show();
                        PumpFor(60);
                        var wa = Screen.FromControl(f).WorkingArea;
                        if (f.Height > wa.Height) problems.Add("a " + at + ", a janela (" + f.Height + ") passa da tela (" + wa.Height + ")");
                        if (at == "100%" && f.BodyScrolls) problems.Add("a 100%, o meio rolava (cabe na tela)");
                        if (at == "150%" && !f.BodyScrolls) problems.Add("a 150%, o meio não rolou (a prova não valeria: coube na tela)");
                        try { CheckLayout(f, "janela da reação com a espera e três imagens a " + at); }
                        catch (Exception ex) { problems.Add(ex.Message); }
                        var ok = PageField<IconButton>(f, "_ok");
                        var okInForm = f.RectangleToClient(ok.RectangleToScreen(ok.ClientRectangle));
                        if (ok.Parent != f.Editor || !f.ClientRectangle.Contains(okInForm)) problems.Add("a " + at + ", o OK não ficou na janela (" + okInForm + " em " + f.ClientSize + ")");
                        // Scrolled to its end, the last line of the middle shows.
                        f.Body.Offset = f.Body.MaxOffset;
                        PumpFor(20);
                        var then = PageField<Control>(f, "_then");
                        var inBody = f.Body.RectangleToClient(then.RectangleToScreen(then.ClientRectangle));
                        if (inBody.Top < 0 || inBody.Bottom > f.Body.ClientSize.Height) problems.Add("a " + at + ", rolado até o fim, o Depois não apareceu (" + inBody + " em " + f.Body.ClientSize + ")");
                        f.Close();
                    }
                };
                lay("100%");
                foreach (var at in new[] { new { Dpi = 120.0, Scale = 1.25f }, new { Dpi = 144.0, Scale = 1.5f } })
                    AtDpi(at.Dpi, delegate
                    {
                        try { Draw.TextScale = at.Scale; lay((int)(at.Scale * 100) + "%"); }
                        finally { Draw.TextScale = 1f; }
                    });
                Assert(problems.Count == 0, string.Join(" | ", problems.ToArray()));
            }
            finally { DeleteMacros("Farm PC"); ResetFormState(); }
        }

        // ---------------- the map ----------------

        // The map's own view, set as a drag and a zoom would.
        private static void SetMapView353(FlowMap map, double z, double ox, double oy)
        {
            typeof(FlowMap).GetField("_z", Hidden353).SetValue(map, z);
            typeof(FlowMap).GetField("_ox", Hidden353).SetValue(map, ox);
            typeof(FlowMap).GetField("_oy", Hidden353).SetValue(map, oy);
            typeof(FlowMap).GetField("_own", Hidden353).SetValue(map, true);
            map.Refresh();
        }

        // `oy` that puts a thing drawn at `onScreen` (in the view `v`) in the
        // middle of the map's height at zoom `z`.
        private static double MiddleY353(FlowMap map, RectangleF onScreen, double[] v, double z)
        {
            double dpi = map.DeviceDpi / 96.0;
            double centre = (onScreen.Top + onScreen.Height / 2 - v[2]) / (v[0] * dpi);
            return map.ClientSize.Height / 2.0 - centre * z * dpi;
        }

        private static double[] MapView353(FlowMap map)
        {
            var args = new object[] { 0.0, 0.0, 0.0 };
            typeof(FlowMap).GetMethod("View", Hidden353).Invoke(map, args);
            return new[] { (double)args[0], (double)args[1], (double)args[2] };
        }

        private static void TestMapParts353()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    MapComplete3515(page);   // 3.5.15: the complete map's cards and their parts
                    map.Fit();
                    map.Refresh();
                    int loot = map.Rows.FindIndex(x => x.Name == "Recompensa");
                    int boss = map.Rows.FindIndex(x => x.Name == "Tela do chefão");
                    Assert(loot >= 0 && boss >= 0, "o mapa não tem a Recompensa e a Tela do chefão");
                    double dpi = map.DeviceDpi / 96.0;
                    var auto = MapView353(map);
                    // The card past the left edge, what it does and what comes after in view.
                    var card = map.RowOnScreen(loot);
                    double cardLeft = (card.Left - auto[1]) / (auto[0] * dpi), cardRight = (card.Right - auto[1]) / (auto[0] * dpi);
                    SetMapView353(map, 1.0, -(cardRight * dpi) - 10, MiddleY353(map, card, auto, 1.0));
                    var cardNow = map.RowOnScreen(loot);
                    Assert(cardNow.Right < 0, "o cartão da Recompensa não saiu da vista (a prova não valeria): " + cardNow);
                    var thenPill = map.ThenPillAt(loot);
                    Assert(!thenPill.IsEmpty && thenPill.Right > 0 && thenPill.Left < map.ClientSize.Width,
                           "com o cartão fora da vista, o que vem depois dele não foi desenhado (" + thenPill + "; partes: " + map.RowParts(loot) + "; linha " + map.RowOnScreen(loot) + " em " + map.ClientSize + ")");
                    // A click on a macro partly in view: it and the reaction that
                    // leads to it come into view (the zoom kept).
                    string fightId = Flow.Load(path).Reactions.Find(x => x.Name == "Tela do chefão").Next.Id;
                    map.Fit();
                    map.Refresh();
                    auto = MapView353(map);
                    var node = map.NodeOnScreen(fightId);
                    var from = map.RowOnScreen(boss);
                    double w = map.ClientSize.Width;
                    double spanDesign = (node.Right - from.Left) / (auto[0] * dpi);
                    double z = Math.Min(1.0, (w - 60) / (spanDesign * dpi));
                    // The node's left 40 px in view at the right edge; its reaction far off to the left.
                    double nodeLeftDesign = (node.Left - auto[1]) / (auto[0] * dpi);
                    double ox = (w - 40) - nodeLeftDesign * z * dpi;
                    SetMapView353(map, z, ox, MiddleY353(map, node, auto, z));
                    node = map.NodeOnScreen(fightId);
                    Assert(node.Right > w, "a Luta do boss não estava cortada à direita (a prova não valeria): " + node + " em " + w);
                    ClickMap(map, new Point((int)(w - 20), (int)(node.Top + node.Height / 2)));
                    map.Refresh();
                    node = map.NodeOnScreen(fightId);
                    from = map.RowOnScreen(boss);
                    Assert(node.Left >= 0 && node.Right <= w, "o clique não trouxe a Luta do boss para a vista: " + node + " em " + w);
                    Assert(from.Left >= 0 && from.Right <= w, "o clique não trouxe a reação que leva à Luta: " + from + " em " + w);
                    Assert(Math.Abs(MapView353(map)[0] - z) < 0.001, "o clique mudou o zoom");
                    // The macro whole already, its reaction cut on the left: the click
                    // brings the reaction in (and keeps the macro whole).
                    map.Fit();
                    map.Refresh();
                    auto = MapView353(map);
                    node = map.NodeOnScreen(fightId);
                    double zMid = 0.8 * w / (spanDesign * dpi);
                    double nodeRightDesign = (node.Right - auto[1]) / (auto[0] * dpi);
                    SetMapView353(map, zMid, 0.7 * w - nodeRightDesign * zMid * dpi, MiddleY353(map, node, auto, zMid));
                    node = map.NodeOnScreen(fightId);
                    from = map.RowOnScreen(boss);
                    Assert(node.Left >= 0 && node.Right <= w && from.Left < 0, "a Luta não estava inteira com a reação cortada à esquerda (a prova não valeria): " + node + ", " + from);
                    ClickMap(map, new Point((int)(node.Left + node.Width / 2), (int)(node.Top + node.Height / 2)));
                    map.Refresh();
                    node = map.NodeOnScreen(fightId);
                    from = map.RowOnScreen(boss);
                    Assert(from.Left >= 0 && from.Right <= w, "com a Luta já à vista, o clique não trouxe a reação que leva a ela: " + from + " em " + w);
                    Assert(node.Left >= 0 && node.Right <= w, "trazendo a reação, a Luta saiu da vista: " + node + " em " + w);
                    // Zoomed in so far that the macro and its reaction do not fit
                    // together: the macro clicked is whole all the same.
                    map.Fit();
                    map.Refresh();
                    auto = MapView353(map);
                    node = map.NodeOnScreen(fightId);
                    double zBig = Math.Min(2.0, (w + 240) / (spanDesign * dpi));
                    nodeLeftDesign = (node.Left - auto[1]) / (auto[0] * dpi);
                    SetMapView353(map, zBig, (w - 40) - nodeLeftDesign * zBig * dpi, MiddleY353(map, node, auto, zBig));
                    Assert(spanDesign * zBig * dpi > w, "com esse zoom, a Luta e a reação dela cabiam juntas (a prova não valeria)");
                    node = map.NodeOnScreen(fightId);
                    Assert(node.Right > w, "a Luta do boss não estava cortada à direita (zoom grande; a prova não valeria)");
                    ClickMap(map, new Point((int)(w - 20), (int)(node.Top + node.Height / 2)));
                    map.Refresh();
                    node = map.NodeOnScreen(fightId);
                    Assert(node.Left >= 0 && node.Right <= w, "com o zoom grande, o clique não trouxe a Luta do boss inteira: " + node + " em " + w);
                    // A click on a reaction whose end is out on the right: its whole line comes in.
                    map.Fit();
                    map.Refresh();
                    auto = MapView353(map);
                    card = map.RowOnScreen(loot);
                    double endDesign = map.RowRight(loot);
                    cardLeft = (card.Left - auto[1]) / (auto[0] * dpi);
                    double zRow = Math.Min(1.4, (w - 40) / ((endDesign - cardLeft) * dpi));
                    double oyRow = MiddleY353(map, card, auto, zRow);
                    SetMapView353(map, zRow, 20 - cardLeft * zRow * dpi, oyRow);
                    double endOnScreen = MapView353(map)[1] + endDesign * zRow * dpi;
                    if (endOnScreen <= w)
                    {
                        // Push it out on the right first: the card at the right half.
                        SetMapView353(map, zRow, w / 2 - cardLeft * zRow * dpi, oyRow);
                        endOnScreen = MapView353(map)[1] + endDesign * zRow * dpi;
                    }
                    Assert(endOnScreen > w, "o fim da linha da Recompensa não saiu à direita (a prova não valeria)");
                    card = map.RowOnScreen(loot);
                    ClickMap(map, new Point((int)(card.Left + 12), (int)(card.Top + card.Height / 2)));
                    map.Refresh();
                    var viewNow = MapView353(map);
                    endOnScreen = viewNow[1] + map.RowRight(loot) * viewNow[0] * dpi;
                    card = map.RowOnScreen(loot);
                    Assert(card.Left >= 0 && endOnScreen <= w + 1, "o clique na Recompensa não trouxe a linha inteira (" + card.Left + " a " + endOnScreen + " em " + w + ")");
                });
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss"); }
        }
    }
}
