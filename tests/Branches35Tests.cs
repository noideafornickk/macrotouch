using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace MacroTouch.Tests
{
    // 3.5 (28/09/2026): branches in a flow. A reaction can pass to another
    // macro, which repeats with its own reactions until one of them takes the
    // flow back, elsewhere, or stops it; a global is looked for in every node.
    // The engine and the file here; the page in Branches35UiTests.
    internal static partial class RegressionTests
    {
        private static void RunBranches35Tests()
        {
            Run("3.5 motor: passa para outro macro: ele repete, só as reações dele são olhadas, e a volta recomeça o principal", TestBranchSwitch35);
            Run("3.5 motor: volta a um nó do meio: ele recomeça do primeiro passo, e só as reações dele são olhadas", TestBranchBackMiddle35);
            Run("3.5 motor: Segurar segura (não vira toque) no macro de um nó, numa reação da ramificação e numa global", TestBranchHoldKeys35);
            Run("3.5 motor: a global que volta da própria ramificação espera o tempo dela a partir da volta", TestBranchGlobalRearm35);
            Run("3.5 motor: global em todo nó e antes das do nó; nunca na própria ramificação; Só olhar não roda nada", TestBranchGlobals35);
            Run("3.5 motor: trocar de nó solta as teclas antes (Só olhar, volta, recomeça); soltura que falha para a rodada", TestBranchKeys35);
            Run("3.5 motor: a trava recomeça ao entrar no nó (volta antes e depois do tempo)", TestBranchRearm35);
            Run("3.5 motor: Eu jogo segue as trocas sem enviar nada ao jogo; Não é isso não troca", TestBranchPersonPlays35);
            Run("3.5 arquivo: a árvore vai e volta; com ramificação a 3.4 não lê; simples continua legível; selos de antes valem", TestBranchFormat35);
            Run("3.5 arquivo: estrutura quebrada é recusada, nunca consertada; profundidade exata (20 lê, 21 recusa)", TestBranchDamage35);
            Run("3.5 arquivo: renomear, apagar, importar e exportar alcançam os nós; macro que falta não vira Só olhar", TestBranchLibrary35);
            Run("3.5 rodada: a árvore montada do fluxo; nó sem macro, que sumiu ou de outro jogo recusa; incompletas ficam de fora", TestBranchBuild35);
        }

        private static void TestBranchBuild35()
        {
            FreshFlows();
            var main = ClientMacro("Enel-Portal", 3);
            SaveMacro(main, "Enel-Portal");
            string fightPath = SaveMacro(ClientMacro("Luta do boss", 2), "Luta do boss");
            string otherPath = SaveMacro(ClientMacro("De outro jogo", 2, "outro.exe"), "De outro jogo");
            var locked = new Rectangle(0, 0, 640, 360);
            Func<Flow, FlowRun, bool, string> build = delegate(Flow f, FlowRun run, bool plays)
            {
                int left;
                string refusal;
                bool ok = MainForm.BuildRunTree(run, f, main, plays, locked, new DesktopInput(), null, Size.Empty, new List<WindowMappedInput>(), out left, out refusal);
                return ok ? "ok:" + left : refusal;
            };

            var flow = BossFlow35();
            flow.Reactions[1].Next.Macro = FlowLibrary.MacroFileOf(fightPath);
            flow.Reactions[1].Next.Reactions.Add(new Reaction { Name = "Sem imagem", Act = "none" });   // incomplete: left out, counted
            var whole = new FlowRun();
            Equal("ok:1", build(flow, whole, true), "a árvore completa não montou (ou não contou a incompleta)");
            Equal(1, whole.Globals.Count, "a global não foi para as globais");
            Equal(2, whole.Reactions.Count, "as reações do principal");
            var chief = whole.Reactions[0];
            Assert(chief.Next != null && !chief.Next.Watch && chief.Next.Steps != null && chief.Next.Steps.Count == 2, "o nó da Luta não veio com o macro dela");
            Equal(2, chief.Next.Reactions.Count, "as reações da Luta (a incompleta de fora)");
            Assert(chief.Next.Reactions[0].Then == "back" && chief.Next.Reactions[0].BackTo == null, "o Boss derrotado não volta ao principal");
            var dc = whole.Globals[0];
            Assert(dc.Next != null && dc.Next.Watch && dc.Next.Steps == null, "o Só olhar da global veio com passos");
            var all = whole.AllReactions();
            var numbers = new HashSet<int>();
            foreach (var x in all) Assert(numbers.Add(x.Index) && x.Index >= 0 && x.Index < all.Count, "o Index não é um por reação: " + x.Name + " = " + x.Index);
            Equal(1, chief.Number, "a Tela do chefão é a 1ª do principal (a global conta à parte)");
            Equal(2, chief.Next.Reactions[1].Number, "a Derrota é a 2ª da Luta");
            Equal("Luta do boss", chief.Next.Name, "o nome do nó");
            Equal("Luta do boss", chief.Next.Reactions[0].NodeName, "a reação não disse o nó dela");

            // The person plays: nothing plays anywhere.
            var person = new FlowRun();
            Equal("ok:1", build(flow, person, false), "a árvore do Eu jogo não montou");
            Assert(person.Reactions[0].Next.Steps == null, "no Eu jogo, o nó veio com passos");

            // A node that cannot run refuses the run, with why.
            var noMacro = BossFlow35();
            noMacro.Reactions[1].Next.Macro = "";
            StringContains(build(noMacro, new FlowRun(), true), "passa para outro macro, e ele não foi escolhido", "um nó sem macro não recusou a rodada");
            var gone = BossFlow35();
            gone.Reactions[1].Next.Macro = "Nao existe.json";
            StringContains(build(gone, new FlowRun(), true), "passa para o Nao existe, que não está na Biblioteca", "um nó com o macro sumido não recusou a rodada");
            var other = BossFlow35();
            other.Reactions[1].Next.Macro = FlowLibrary.MacroFileOf(otherPath);
            StringContains(build(other, new FlowRun(), true), "não foi gravado neste jogo", "um nó com macro de outro jogo não recusou a rodada");
            // Switched off, its branch is not built (and does not refuse).
            var off = BossFlow35();
            off.Reactions[1].Off = true;
            off.Reactions[1].Next.Macro = "";
            Equal("ok:0", build(off, new FlowRun(), true), "uma reação desligada com a ramificação sem macro recusou a rodada");

            // An incomplete reaction takes its branch with it (nothing else
            // leads there) and the note says so, even for a branch with no
            // reactions of its own; inside a branch too.
            Func<Flow, string> cut = delegate(Flow f)
            {
                int left, behind;
                string refusal;
                if (!MainForm.BuildRunTree(new FlowRun(), f, main, true, locked, new DesktopInput(), null, Size.Empty, new List<WindowMappedInput>(), out left, out behind, out refusal))
                    return "recusou: " + refusal;
                return MainForm.LeftNote(left, behind);
            };
            var bare = BossFlow35();
            bare.Reactions[1].Next.Macro = FlowLibrary.MacroFileOf(fightPath);
            bare.Reactions[1].Next.Reactions.Clear();
            bare.Reactions[1].Images.Clear();
            Equal("1 reação incompleta ficou de fora, e a etapa seguinte dela também", cut(bare), "a ramificação (sem reações) da incompleta não foi dita");
            var deep = BossFlow35();
            deep.Reactions[1].Next.Macro = FlowLibrary.MacroFileOf(fightPath);
            var defeat = deep.Reactions[1].Next.Reactions[1];
            defeat.Then = "switch";
            defeat.Next = new FlowNode { Kind = "watch" };
            defeat.Images.Clear();
            deep.Reactions[2].Images.Clear();
            Equal("2 reações incompletas ficaram de fora, e a etapa seguinte de uma delas também", cut(deep), "a ramificação da incompleta dentro do nó não foi dita");
            deep.Reactions[2].Images.Add(Reaction35("Recompensa", "continue").Images[0]);
            Equal("1 reação incompleta ficou de fora, e a etapa seguinte dela também", cut(deep), "a incompleta do nó não levou a ramificação dela");
            defeat.Next = null;
            defeat.Then = "continue";
            Equal("1 reação incompleta ficou de fora", cut(deep), "sem ramificação, o aviso inventou uma");
        }

        private static int CountX35(List<Point> taps, int x)
        {
            int n = 0;
            foreach (var t in taps) if (t.X == x) n++;
            return n;
        }

        // ---------------- the engine ----------------

        private static void TestBranchSwitch35()
        {
            var size = new Size(640, 360);
            var view = new ScriptedView(Backdrop(640, 360, 3501));
            var boss = Sticker(60, 40, 3502);
            var end = Sticker(60, 40, 3503);
            var loot = Sticker(60, 40, 3504);
            var input = new RecordingInput();
            var fight = new FlowRunNode { Id = "luta", Name = "Luta do boss", Steps = Taps(101, 102), Input = input, Speed = 1 };
            var bossR = ReactionOn(0, "Chefão", boss, new Point(100, 100), size, Taps(50), input, "switch");
            bossR.Next = fight;
            var lootR = ReactionOn(1, "Recompensa", loot, new Point(300, 200), size, Taps(60), input, "continue");
            var endR = ReactionOn(2, "Fim", end, new Point(450, 250), size, Taps(70), input, "back");
            fight.Reactions.Add(endR);
            var run = new FlowRun { MainName = "Enel-Portal", Main = Taps(1, 2, 3), MainInput = input, CheckEveryMs = 20, Reactions = { bossR, lootR } };
            var player = new Player { View = view };
            var nodes = new List<string>();
            player.FlowNodeChanged += delegate(FlowRunNode n) { lock (nodes) nodes.Add(n.Id.Length == 0 ? "principal" : n.Id); };
            try
            {
                player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return input.Count >= 3; }, 3000), "o principal não começou");
                view.Show("boss", boss, new Point(100, 100));
                Assert(WaitUntil(delegate { return CountX35(input.Taps, 101) >= 3; }, 4000), "a Luta do boss não repetiu (3 voltas)");
                view.Hide("boss");
                int cycles = player.CyclesDone;
                // In the fight, the main's reactions are not looked for.
                view.Show("loot", loot, new Point(300, 200));
                int before = CountX35(input.Taps, 101);
                Assert(WaitUntil(delegate { return CountX35(input.Taps, 101) >= before + 3; }, 4000), "a Luta parou de repetir");
                Equal(0, CountX35(input.Taps, 60), "na Luta do boss, a Recompensa (do principal) foi olhada");
                Equal(cycles, player.CyclesDone, "voltas da Luta contaram como ciclos do principal");
                view.Hide("loot");
                view.Show("end", end, new Point(450, 250));
                Assert(WaitUntil(delegate { return CountX35(input.Taps, 70) >= 1; }, 3000), "o Fim não agiu na Luta");
                view.Hide("end");
                Assert(WaitUntil(delegate { var t = input.Taps; int i = IndexOfX(t, 70, 0); return i >= 0 && t.Count > i + 1; }, 3000), "o principal não voltou");
                var taps = input.Taps;
                int at50 = IndexOfX(taps, 50, 0), at70 = IndexOfX(taps, 70, 0);
                Equal(1, taps[at70 + 1].X, "a volta não recomeçou o principal do primeiro passo");
                // From the entry to the end, only the fight played (and its answers).
                for (int i = at50 + 1; i < at70; i++)
                    Assert(taps[i].X == 101 || taps[i].X == 102, "na Luta do boss rodou o toque " + taps[i].X + " (o principal ou outra reação)");
                // Back in the main, the loot is looked for again: the probe that it works there.
                view.Show("loot", loot, new Point(300, 200));
                Assert(WaitUntil(delegate { return CountX35(input.Taps, 60) >= 1; }, 3000), "de volta ao principal, a Recompensa não agiu");
                Assert(WaitUntil(delegate { return player.CyclesDone > cycles; }, 3000), "de volta ao principal, os ciclos não voltaram a contar");
                lock (nodes) Equal("luta,principal", string.Join(",", nodes.ToArray()), "as trocas de nó avisadas");
            }
            finally { player.StopAndWait(3000); }
        }

        // A key's "Segurar" plays held for its time wherever the step lives:
        // in a node's macro, in the answer of a branch's reaction and in a
        // global's answer (they were played raw: a tap of 50 ms).
        private static void TestBranchHoldKeys35()
        {
            var size = new Size(320, 240);
            var boss = Sticker(30, 20, 3571);
            var dc = Sticker(30, 20, 3572);
            var inner = Sticker(30, 20, 3573);
            var view = new ScriptedView(Backdrop(320, 240, 3570));
            var input = new KeyLog();
            Func<int, int, int, Step> hold = delegate(int vk, int scan, int ms)
            {
                var s = KeyStep(vk, scan, StepKind.Hold, 100);
                s.DurationMs = ms;
                return s;
            };
            var fight = new FlowRunNode { Id = "luta", Name = "Luta do boss", Input = input, Speed = 1,
                                          Steps = new List<Step> { hold('W', 0x11, 400), new Step { X = 101, Y = 5, X2 = 101, Y2 = 5, DelayAfterMs = 100 } } };
            var bossR = ReactionOn(0, "Chefão", boss, new Point(200, 100), size, null, null, "switch");
            bossR.Next = fight;
            fight.Reactions.Add(ReactionOn(2, "Na luta", inner, new Point(50, 150), size, new List<Step> { hold('E', 0x12, 300) }, input, "continue"));
            var dcR = ReactionOn(1, "Desconectou", dc, new Point(120, 40), size, new List<Step> { hold('D', 0x20, 300) }, input, "continue");
            var run = new FlowRun { MainName = "Enel-Portal", Main = Taps(1, 2, 3), MainInput = input, CheckEveryMs = 20, Reactions = { bossR } };
            run.Globals.Add(dcR);
            var player = new Player { View = view };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return input.CountOf("tap1") >= 1; }, 3000), "o principal não começou: " + input.Joined());
                view.Show("boss", boss, new Point(200, 100));
                Assert(WaitUntil(delegate { return input.CountOf("-W") >= 1; }, 3000), "o macro do nó não apertou e soltou o W: " + input.Joined());
                view.Hide("boss");
                long w = input.At("-W", 0) - input.At("+W", 0);
                Assert(w >= 350, "no macro do nó, o Segurar W de 400 ms virou um toque de " + w + " ms");
                view.Show("inner", inner, new Point(50, 150));
                Assert(WaitUntil(delegate { return input.CountOf("-E") >= 1; }, 3000), "a reação da ramificação não apertou e soltou o E: " + input.Joined());
                view.Hide("inner");
                long e = input.At("-E", 0) - input.At("+E", 0);
                Assert(e >= 250, "na reação da ramificação, o Segurar E de 300 ms virou um toque de " + e + " ms");
                view.Show("dc", dc, new Point(120, 40));
                Assert(WaitUntil(delegate { return input.CountOf("-D") >= 1; }, 3000), "a global não apertou e soltou o D: " + input.Joined());
                long d = input.At("-D", 0) - input.At("+D", 0);
                Assert(d >= 250, "na resposta da global, o Segurar D de 300 ms virou um toque de " + d + " ms");
            }
            finally { player.StopAndWait(3000); }
        }

        // A global that opened its own branch is not looked for there; back in
        // the main with its screen still up, it waits its time from the return
        // (the lock counted from its first act, and it fired at once).
        private static void TestBranchGlobalRearm35()
        {
            int keptRearm = Player.RearmMs;
            Player.RearmMs = 500;
            var size = new Size(640, 360);
            var dc = Sticker(60, 40, 3582);
            var home = Sticker(60, 40, 3583);
            try
            {
                var view = new ScriptedView(Backdrop(640, 360, 3581));
                var input = new RecordingInput();
                var waiting = new FlowRunNode { Id = "reconectando", Name = "Só olhar", Watch = true };
                var dcR = ReactionOn(0, "Desconectou", dc, new Point(100, 100), size, Taps(50), input, "switch");
                dcR.Next = waiting;
                waiting.Reactions.Add(ReactionOn(1, "Tela inicial", home, new Point(450, 250), size, Taps(70), input, "back"));
                var run = new FlowRun { MainName = "Enel-Portal", Main = Taps(1, 2, 3), MainInput = input, CheckEveryMs = 20 };
                run.Globals.Add(dcR);
                var player = new Player { View = view };
                long backAt = -1;
                var clock = Stopwatch.StartNew();
                player.FlowNodeChanged += delegate(FlowRunNode n) { if (n.Id.Length == 0) Interlocked.CompareExchange(ref backAt, clock.ElapsedMilliseconds, -1); };
                try
                {
                    player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                    Assert(WaitUntil(delegate { return input.Count >= 2; }, 3000), "o principal não começou");
                    view.Show("dc", dc, new Point(100, 100));   // up the whole time
                    Assert(WaitUntil(delegate { return CountX35(input.Taps, 50) >= 1; }, 3000), "a Desconectou não disparou");
                    Thread.Sleep(900);   // more than its time, in its own branch
                    Equal(1, CountX35(input.Taps, 50), "a Desconectou disparou de novo dentro da própria ramificação");
                    view.Show("home", home, new Point(450, 250));
                    Assert(WaitUntil(delegate { return Interlocked.Read(ref backAt) >= 0; }, 3000), "não voltou ao principal");
                    view.Hide("home");
                    long back = Interlocked.Read(ref backAt);
                    while (clock.ElapsedMilliseconds < back + 300) Thread.Sleep(10);
                    Equal(1, CountX35(input.Taps, 50), "de volta ao principal, a global disparou de novo logo na volta (a trava contava do disparo)");
                    Assert(WaitUntil(delegate { return CountX35(input.Taps, 50) >= 2; }, 2000), "com a tela ainda lá depois do tempo, a global não disparou de novo");
                }
                finally { player.StopAndWait(3000); }
            }
            finally { Player.RearmMs = keptRearm; }
        }

        // Three levels: the main, the fight and its phase 2. The phase's win
        // goes back to the fight (not to the main): the fight plays from its
        // first step and looks for its own reactions again.
        private static void TestBranchBackMiddle35()
        {
            var size = new Size(640, 360);
            var view = new ScriptedView(Backdrop(640, 360, 3561));
            var boss = Sticker(60, 40, 3562);
            var phase = Sticker(60, 40, 3563);
            var win = Sticker(60, 40, 3564);
            var input = new RecordingInput();
            var fight = new FlowRunNode { Id = "luta", Name = "Luta do boss", Steps = Taps(101, 102), Input = input, Speed = 1 };
            var phase2 = new FlowRunNode { Id = "fase2", Name = "Fase 2", Steps = Taps(201, 202), Input = input, Speed = 1, Parent = fight };
            var bossR = ReactionOn(0, "Chefão", boss, new Point(100, 100), size, Taps(50), input, "switch");
            bossR.Next = fight;
            var phaseR = ReactionOn(1, "Fase", phase, new Point(300, 200), size, Taps(60), input, "switch");
            phaseR.Next = phase2;
            fight.Reactions.Add(phaseR);
            var winR = ReactionOn(2, "Vitória", win, new Point(450, 250), size, Taps(70), input, "back");
            winR.BackTo = fight;
            phase2.Reactions.Add(winR);
            var run = new FlowRun { MainName = "Enel-Portal", Main = Taps(1, 2, 3), MainInput = input, CheckEveryMs = 20, Reactions = { bossR } };
            var player = new Player { View = view };
            var nodes = new List<string>();
            player.FlowNodeChanged += delegate(FlowRunNode n) { lock (nodes) nodes.Add(n.Id.Length == 0 ? "principal" : n.Id); };
            try
            {
                player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return input.Count >= 3; }, 3000), "o principal não começou");
                view.Show("boss", boss, new Point(100, 100));
                Assert(WaitUntil(delegate { return CountX35(input.Taps, 101) >= 1; }, 4000), "a Luta não começou");
                view.Hide("boss");
                view.Show("phase", phase, new Point(300, 200));
                Assert(WaitUntil(delegate { return CountX35(input.Taps, 201) >= 2; }, 4000), "a Fase 2 não repetiu");
                view.Hide("phase");
                view.Show("win", win, new Point(450, 250));
                Assert(WaitUntil(delegate { return CountX35(input.Taps, 70) >= 1; }, 3000), "a Vitória não agiu na Fase 2");
                view.Hide("win");
                Assert(WaitUntil(delegate { var t = input.Taps; int i = IndexOfX(t, 70, 0); return i >= 0 && t.Count > i + 2; }, 3000), "depois da volta, nada rodou");
                var taps = input.Taps;
                int at70 = IndexOfX(taps, 70, 0);
                Equal(101, taps[at70 + 1].X, "a volta à Luta não recomeçou a Luta do primeiro passo");
                for (int i = at70 + 1; i < taps.Count; i++)
                    Assert(taps[i].X == 101 || taps[i].X == 102 || taps[i].X == 60 || taps[i].X >= 201, "depois da volta à Luta rodou o toque " + taps[i].X + " (o principal?)");
                lock (nodes) Equal("luta,fase2,luta", string.Join(",", nodes.ToArray()), "as trocas de nó avisadas");
                // In the fight again: its phase is looked for again (the probe that it is the fight).
                int phases = CountX35(input.Taps, 60);
                view.Show("phase", phase, new Point(300, 200));
                Assert(WaitUntil(delegate { return CountX35(input.Taps, 60) > phases; }, Math.Max(3000, Player.RearmMs + 3000)), "de volta à Luta, a Fase (dela) não foi olhada");
            }
            finally { player.StopAndWait(3000); }
        }

        private static void TestBranchGlobals35()
        {
            int keptRearm = Player.RearmMs;
            Player.RearmMs = 300;
            var size = new Size(640, 360);
            var view = new ScriptedView(Backdrop(640, 360, 3511));
            var boss = Sticker(60, 40, 3512);
            var end = Sticker(60, 40, 3513);
            var dc = Sticker(60, 40, 3514);
            var home = Sticker(60, 40, 3515);
            var input = new RecordingInput();
            var fight = new FlowRunNode { Id = "luta", Name = "Luta do boss", Steps = Taps(101, 102), Input = input, Speed = 1 };
            var bossR = ReactionOn(1, "Chefão", boss, new Point(100, 100), size, Taps(50), input, "switch");
            bossR.Next = fight;
            fight.Reactions.Add(ReactionOn(2, "Fim", end, new Point(450, 250), size, Taps(70), input, "back"));
            var waiting = new FlowRunNode { Id = "reconectando", Name = "Só olhar", Watch = true };
            var dcR = ReactionOn(0, "Desconectou", dc, new Point(250, 40), size, Taps(80), input, "switch");
            dcR.Next = waiting;
            waiting.Reactions.Add(ReactionOn(3, "Tela inicial", home, new Point(300, 300), size, Taps(81), input, "back"));
            var run = new FlowRun { MainName = "Enel-Portal", Main = Taps(1, 2, 3), MainInput = input, CheckEveryMs = 20, Reactions = { bossR }, Globals = { dcR } };
            var player = new Player { View = view };
            try
            {
                player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return input.Count >= 3; }, 3000), "o principal não começou");
                view.Show("boss", boss, new Point(100, 100));
                Assert(WaitUntil(delegate { return CountX35(input.Taps, 101) >= 2; }, 4000), "a Luta do boss não começou");
                view.Hide("boss");
                // A global is looked for inside the fight too, and before the fight's own.
                view.Show("end", end, new Point(450, 250));
                view.Show("dc", dc, new Point(250, 40));
                Assert(WaitUntil(delegate { return CountX35(input.Taps, 80) >= 1; }, 3000), "a global não agiu dentro da Luta");
                Equal(0, CountX35(input.Taps, 70), "com a global e o Fim na tela, o Fim venceu (a global vem primeiro)");
                // "Só olhar": nothing plays, and the global is not looked for in
                // its own branch (its screen stays up for three rearm times).
                Thread.Sleep(150);
                int quiet = input.Count;
                Thread.Sleep(1000);
                Equal(quiet, input.Count, "em Reconectando (só olhar) algo rodou, ou a Desconectou agiu de novo na própria ramificação: " + TapsText35(input.Taps));
                view.Hide("end");
                view.Show("home", home, new Point(300, 300));
                Assert(WaitUntil(delegate { return CountX35(input.Taps, 81) >= 1; }, 3000), "a Tela inicial não agiu em Reconectando");
                view.Hide("home");
                // Back in the main (from its first step), the global is looked for again: its screen is still up.
                Assert(WaitUntil(delegate { return CountX35(input.Taps, 80) >= 2; }, 3000), "de volta ao principal, a Desconectou (ainda na tela) não agiu");
                var taps = input.Taps;
                int at81 = IndexOfX(taps, 81, 0);
                Assert(at81 + 1 < taps.Count && (taps[at81 + 1].X == 1 || taps[at81 + 1].X == 80), "a volta não recomeçou o principal: " + TapsText35(taps));
            }
            finally
            {
                player.StopAndWait(3000);
                Player.RearmMs = keptRearm;
            }
        }

        private static string TapsText35(List<Point> taps)
        {
            var sb = new StringBuilder();
            foreach (var t in taps) sb.Append(t.X).Append(' ');
            return sb.ToString().Trim();
        }

        // A KeyLog whose W never lets go, as a backend that refuses the up.
        private sealed class StuckKeyInput : IMacroInput, IKeyInput
        {
            public readonly List<string> Events = new List<string>();
            public int LastActionMs { get { return 0; } }
            public bool SupportsPath { get { return false; } }
            public string KeyProblem { get { return "entrada recusada"; } }
            public bool Tap(int x, int y, Func<bool> c) { lock (Events) Events.Add("tap" + x); return c == null || !c(); }
            public bool Swipe(int x1, int y1, int x2, int y2, int ms, Func<bool> c) { return Tap(x1, y1, c); }
            public bool Hold(int x, int y, int ms, Func<bool> c) { return Tap(x, y, c); }
            public bool Move(int x, int y) { return true; }
            public bool Press() { return true; }
            public bool Release() { return true; }
            public bool ClickHere(bool right, Func<bool> c) { return Tap(0, 0, c); }
            public void Cancel() { }
            public bool KeyDown(Step key) { lock (Events) Events.Add("+" + KeyNames.Name(key.KeyVk, key.KeyScan)); return true; }
            public bool KeyUp(Step key) { lock (Events) Events.Add("recusou-" + KeyNames.Name(key.KeyVk, key.KeyScan)); return false; }
            public void ReleaseKeys() { }
        }

        private static void TestBranchKeys35()
        {
            var size = new Size(320, 240);
            var boss = Sticker(30, 20, 3522);
            var end = Sticker(30, 20, 3523);
            var again = Sticker(30, 20, 3524);

            // "Só olhar": a reaction without an answer passes to it while W is held.
            {
                var view = new ScriptedView(Backdrop(320, 240, 3521));
                var input = new KeyLog();
                var main = new List<Step> { KeyStep('W', 0x11, StepKind.Down, 3000), KeyStep('W', 0x11, StepKind.Up, 200) };
                var waiting = new FlowRunNode { Id = "espera", Name = "Só olhar", Watch = true };
                var bossR = ReactionOn(0, "Chefão", boss, new Point(200, 100), size, null, null, "switch");
                bossR.Next = waiting;
                waiting.Reactions.Add(ReactionOn(1, "Fim", end, new Point(50, 150), size, null, null, "back"));
                var run = new FlowRun { Main = main, MainInput = input, CheckEveryMs = 20, Reactions = { bossR } };
                var player = new Player { View = view };
                int shown = 0;
                input.OnEvent = delegate(string e)
                {
                    if (e == "+W" && Interlocked.Exchange(ref shown, 1) == 0)
                        new Thread(delegate() { Thread.Sleep(300); view.Show("boss", boss, new Point(200, 100)); }) { IsBackground = true }.Start();
                };
                try
                {
                    player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                    Assert(WaitUntil(delegate { return input.CountOf("-W") >= 1; }, 2500), "W não foi solta ao passar para Só olhar: " + input.Joined());
                    long held = input.At("-W", 0) - input.At("+W", 0);
                    Assert(held < 1500, "W só foi solta " + held + " ms depois de apertada (a pausa gravada é de 3000): não foi a troca que soltou");
                    view.Hide("boss");
                    Thread.Sleep(300);
                    Equal(1, input.CountOf("+W"), "em Só olhar, W foi apertada de novo: " + input.Joined());
                    // Back: the main from its first step, W pressed again.
                    view.Show("end", end, new Point(50, 150));
                    Assert(WaitUntil(delegate { return input.CountOf("+W") >= 2; }, 2500), "a volta não recomeçou o principal (W de novo): " + input.Joined());
                }
                finally { player.StopAndWait(3000); }
            }

            // "Recomeça" with W held: let go, and from the first step.
            {
                var view = new ScriptedView(Backdrop(320, 240, 3525));
                var input = new KeyLog();
                var main = new List<Step> { KeyStep('W', 0x11, StepKind.Down, 3000), KeyStep('W', 0x11, StepKind.Up, 200) };
                var againR = ReactionOn(0, "Recomeçar", again, new Point(200, 100), size, null, null, "restart");
                var run = new FlowRun { Main = main, MainInput = input, CheckEveryMs = 20, Reactions = { againR } };
                var player = new Player { View = view };
                int shown = 0;
                input.OnEvent = delegate(string e)
                {
                    if (e == "+W" && Interlocked.Exchange(ref shown, 1) == 0)
                        new Thread(delegate() { Thread.Sleep(300); view.Show("again", again, new Point(200, 100)); Thread.Sleep(200); view.Hide("again"); }) { IsBackground = true }.Start();
                };
                try
                {
                    player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                    Assert(WaitUntil(delegate { return input.CountOf("+W") >= 2; }, 2500), "o recomeço não apertou W de novo: " + input.Joined());
                    Assert(input.Joined().StartsWith("+W,-W,+W"), "o recomeço não soltou W antes de recomeçar: " + input.Joined());
                }
                finally { player.StopAndWait(3000); }
            }

            // A key that does not let go at the change stops the run, with why.
            {
                var view = new ScriptedView(Backdrop(320, 240, 3526));
                var input = new StuckKeyInput();
                var main = new List<Step> { KeyStep('W', 0x11, StepKind.Down, 3000), KeyStep('W', 0x11, StepKind.Up, 200) };
                var waiting = new FlowRunNode { Id = "espera", Name = "Só olhar", Watch = true };
                var bossR = ReactionOn(0, "Chefão", boss, new Point(200, 100), size, null, null, "switch");
                bossR.Next = waiting;
                var run = new FlowRun { Main = main, MainInput = input, CheckEveryMs = 20, Reactions = { bossR } };
                var player = new Player { View = view };
                string finished = null;
                player.Finished += delegate(string why) { finished = why; };
                try
                {
                    player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                    // The boss shows up with W already down (not before the first step).
                    Assert(WaitUntil(delegate { lock (input.Events) return input.Events.Contains("+W"); }, 2000), "o principal não apertou W");
                    view.Show("boss", boss, new Point(200, 100));
                    Assert(WaitUntil(delegate { return !player.IsRunning; }, 4000), "a rodada seguiu com W presa: " + string.Join(",", input.Events.ToArray()));
                    StringContains(finished ?? "", "falha ao soltar tecla", "a rodada não disse que a tecla não soltou");
                    lock (input.Events) Assert(input.Events.Contains("recusou-W"), "a troca não tentou soltar W");
                }
                finally { player.StopAndWait(3000); }
            }
        }

        private static void TestBranchRearm35()
        {
            int keptRearm = Player.RearmMs;
            Player.RearmMs = 500;
            var size = new Size(640, 360);
            var boss = Sticker(60, 40, 3532);
            var end = Sticker(60, 40, 3533);
            try
            {
                foreach (int inFight in new[] { 900, 60 })   // after the rearm time, and before it
                {
                    var view = new ScriptedView(Backdrop(640, 360, 3531));
                    var input = new RecordingInput();
                    var fight = new FlowRunNode { Id = "luta", Name = "Luta do boss", Steps = Taps(101), Input = input, Speed = 1 };
                    var bossR = ReactionOn(0, "Chefão", boss, new Point(100, 100), size, Taps(50), input, "switch");
                    bossR.Next = fight;
                    fight.Reactions.Add(ReactionOn(1, "Fim", end, new Point(450, 250), size, Taps(70), input, "back"));
                    var run = new FlowRun { MainName = "Enel-Portal", Main = Taps(1, 2, 3), MainInput = input, CheckEveryMs = 20, Reactions = { bossR } };
                    var player = new Player { View = view };
                    long backAt = -1;
                    var clock = Stopwatch.StartNew();
                    player.FlowNodeChanged += delegate(FlowRunNode n) { if (n.Id.Length == 0) Interlocked.CompareExchange(ref backAt, clock.ElapsedMilliseconds, -1); };
                    try
                    {
                        player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                        Assert(WaitUntil(delegate { return input.Count >= 2; }, 3000), "o principal não começou");
                        // The boss's screen stays up the whole time.
                        view.Show("boss", boss, new Point(100, 100));
                        Assert(WaitUntil(delegate { return CountX35(input.Taps, 101) >= 1; }, 3000), "não entrou na Luta");
                        Thread.Sleep(inFight);
                        view.Show("end", end, new Point(450, 250));
                        Assert(WaitUntil(delegate { return Interlocked.Read(ref backAt) >= 0; }, 3000), "não voltou ao principal");
                        view.Hide("end");
                        long back = Interlocked.Read(ref backAt);
                        // Back with its picture up: it waits its time from the return.
                        while (clock.ElapsedMilliseconds < back + 300) Thread.Sleep(10);
                        Equal(1, CountX35(input.Taps, 50), "com " + inFight + " ms na Luta, a Tela do chefão disparou de novo logo na volta");
                        // Still up after its time: it acts again (the retry).
                        Assert(WaitUntil(delegate { return CountX35(input.Taps, 50) >= 2; }, 2000), "com a tela ainda lá depois do tempo, ela não disparou de novo");
                    }
                    finally { player.StopAndWait(3000); }
                }
            }
            finally { Player.RearmMs = keptRearm; }
        }

        private static void TestBranchPersonPlays35()
        {
            var size = new Size(640, 360);
            var boss = Sticker(60, 40, 3542);
            var end = Sticker(60, 40, 3543);
            var loot = Sticker(60, 40, 3544);
            foreach (bool deny in new[] { false, true })
            {
                var view = new ScriptedView(Backdrop(640, 360, 3541));
                var input = new RecordingInput();
                // Even a node built with its steps: the person plays, nothing is
                // stacked there (the run is built without them too: TestBranchBuild35).
                var fight = new FlowRunNode { Id = "luta", Name = "Luta do boss", Steps = Taps(40), Input = input, Speed = 1 };
                var bossR = ReactionOn(0, "Chefão", boss, new Point(100, 100), size, Taps(50), input, "switch");
                bossR.Next = fight;
                var lootR = ReactionOn(1, "Recompensa", loot, new Point(300, 200), size, Taps(60), input, "continue");
                fight.Reactions.Add(ReactionOn(2, "Fim", end, new Point(450, 250), size, Taps(70), input, "back"));
                var rehearsal = new ScriptedRehearsal();
                if (deny) rehearsal.Answer = delegate(FlowRunReaction r) { return r.Name == "Chefão" ? FlowAnswer.Deny : FlowAnswer.Go; };
                var run = new FlowRun { MainName = "Enel-Portal", Main = null, MainInput = input, CheckEveryMs = 20, Rehearsal = rehearsal, Reactions = { bossR, lootR } };
                var player = new Player { View = view };
                var acted = new List<string>();
                player.FlowActed += delegate(FlowRunReaction r, string what) { lock (acted) acted.Add(r.Name + ":" + what); };
                Func<string, bool> did = delegate(string e) { lock (acted) return acted.Contains(e); };
                try
                {
                    player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                    view.Show("boss", boss, new Point(100, 100));
                    Assert(WaitUntil(delegate { return did(deny ? "Chefão:negada" : "Chefão:viu"); }, 3000), "o Chefão não foi visto");
                    view.Hide("boss");
                    if (!deny)
                    {
                        // In the fight now: the main's loot is not looked for.
                        view.Show("loot", loot, new Point(300, 200));
                        Thread.Sleep(400);
                        Assert(!did("Recompensa:viu"), "no Eu jogo, a Recompensa foi olhada dentro da Luta");
                        view.Show("end", end, new Point(450, 250));
                        Assert(WaitUntil(delegate { return did("Fim:viu"); }, 3000), "no Eu jogo, o Fim (da Luta) não foi olhado depois da troca");
                        view.Hide("end");
                        // Back in the main: the loot (still up) is seen there.
                        Assert(WaitUntil(delegate { return did("Recompensa:viu"); }, 3000), "de volta ao principal, a Recompensa não foi olhada");
                    }
                    else
                    {
                        // "Não é isso": no change, the fight's end is not looked for.
                        view.Show("end", end, new Point(450, 250));
                        Thread.Sleep(400);
                        Assert(!did("Fim:viu"), "depois de Não é isso, o fluxo passou para a Luta mesmo assim");
                    }
                    Equal(0, input.Count, "no Eu jogo, algo foi enviado ao jogo: " + TapsText35(input.Taps));
                }
                finally { player.StopAndWait(3000); }
            }
        }

        // ---------------- the file ----------------

        private static Reaction Reaction35(string name, string then)
        {
            var r = new Reaction { Name = name, Then = then, Act = "none" };
            r.Images.Add(new ReactionImage { Png = Sticker(40, 30, name.Length + 3550).ToPngBase64(), X = 10, Y = 10, W = 40, H = 30, RefW = 640, RefH = 360 });
            return r;
        }

        // The flow of the plan: the boss's fight with its end and defeat, a
        // global "Desconectou" that waits ("Só olhar") for the home screen.
        private static Flow BossFlow35()
        {
            var f = new Flow { Name = "Farm do boss", Main = "Enel-Portal.json" };
            var bossR = Reaction35("Tela do chefão", "switch");
            bossR.Next = new FlowNode { Kind = "macro", Macro = "Luta do boss.json" };
            var endR = Reaction35("Boss derrotado", "back");
            bossR.Next.Reactions.Add(endR);
            bossR.Next.Reactions.Add(Reaction35("Derrota", "restart"));
            var dcR = Reaction35("Desconectou", "switch");
            dcR.Everywhere = true;
            dcR.Next = new FlowNode { Kind = "watch" };
            dcR.Next.Reactions.Add(Reaction35("Tela inicial", "back"));
            f.Reactions.Add(dcR);
            f.Reactions.Add(bossR);
            f.Reactions.Add(Reaction35("Recompensa", "continue"));
            return f;
        }

        private static string TreeText35(Flow f)
        {
            var sb = new StringBuilder();
            foreach (var r in f.AllReactions())
            {
                sb.Append(f.NodeOf(r.Id) == "" ? "" : "  ").Append(r.Name).Append(':').Append(r.Then);
                if (r.Everywhere) sb.Append("(global)");
                if (r.Next != null) sb.Append("->").Append(r.Next.Kind).Append('/').Append(r.Next.Macro);
                if (r.Then == "back") sb.Append("->").Append(r.BackTo.Length == 0 ? "principal" : r.BackTo);
                sb.Append(';');
            }
            return sb.ToString();
        }

        private static void TestBranchFormat35()
        {
            var ser = new JavaScriptSerializer { MaxJsonLength = Flow.MaxFlowFileBytes, RecursionLimit = 100 };
            var f = BossFlow35();
            string json = f.ToJson();
            var root = (Dictionary<string, object>)ser.DeserializeObject(json);
            // What a 3.4 reads: it requires "Reactions" (Flow.FromJson of 3.4.5).
            Assert(!root.ContainsKey("Reactions"), "o fluxo com ramificação saiu com a chave que a 3.4 lê (ela o rodaria sem as ramificações)");
            Assert(root.ContainsKey(Flow.BranchedKey), "o fluxo com ramificação saiu sem as reações");
            var back = Flow.FromJson(json);
            Equal(TreeText35(f), TreeText35(back), "a árvore não voltou igual");
            SameJson(json, back.ToJson(), "ler e gravar de novo mudou o arquivo");
            // Its file, the same.
            string dir = NewTempDir();
            try
            {
                string path = Path.Combine(dir, "Farm do boss.fluxo.json");
                f.Save(path);
                var loaded = Flow.Load(path);
                Equal(TreeText35(f), TreeText35(loaded), "a árvore não voltou igual do disco");
                Assert(!((Dictionary<string, object>)ser.DeserializeObject(File.ReadAllText(path))).ContainsKey("Reactions"), "o arquivo gravado tem a chave da 3.4");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }

            // A flow without branches stays as a 3.4 reads it.
            var plain = new Flow { Name = "Simples", Main = "Enel-Portal.json" };
            plain.Reactions.Add(Reaction35("Recompensa", "continue"));
            plain.Reactions.Add(Reaction35("Derrota", "restart"));
            var plainRoot = (Dictionary<string, object>)ser.DeserializeObject(plain.ToJson());
            Assert(plainRoot.ContainsKey("Reactions") && !plainRoot.ContainsKey(Flow.BranchedKey), "um fluxo sem ramificação deixou de ser legível pela 3.4");
            // A global alone is a branch too (a 3.4 would look for it in the main only).
            plain.Reactions[0].Everywhere = true;
            Assert(!((Dictionary<string, object>)ser.DeserializeObject(plain.ToJson())).ContainsKey("Reactions"), "um fluxo com uma global saiu legível pela 3.4");

            // A plain legacy document shape can still carry a current mark.
            var old = new Reaction { Name = "Recompensa", Act = "none", Then = "restart" };
            old.Images.Add(new ReactionImage { Png = Sticker(40, 30, 3560).ToPngBase64(), X = 10, Y = 10, W = 40, H = 30, RefW = 640, RefH = 360 });
            old.MarkChecked(true, "");
            var oldJson = "{\"Name\":\"Antigo\",\"Main\":\"Enel-Portal.json\",\"LoopMode\":\"infinite\",\"MaxMinutes\":60,\"Reactions\":[{\"Id\":\"" + old.Id +
                          "\",\"Name\":\"Recompensa\",\"Images\":" + ser.Serialize(old.Images) + ",\"Where\":\"near\",\"MinScore\":" + old.MinScore +
                          ",\"Act\":\"none\",\"Clicks\":[],\"ClickRefW\":0,\"ClickRefH\":0,\"Macro\":\"\",\"Then\":\"restart\",\"Off\":false,\"Checked\":\"ok\",\"CheckedSig\":\"" +
                          old.CheckedSig + "\",\"CheckedNote\":\"\",\"BadImage\":\"\",\"SourceRecording\":\"\",\"SourceMs\":-1}],\"LastRehearsal\":\"\",\"Recording\":\"\"}";
            var opened = Flow.FromJson(oldJson);
            Assert(opened != null && opened.Reactions.Count == 1, "o arquivo da 3.4.5 não abriu");
            Assert(opened.Reactions[0].IsChecked, "a leitura do formato antigo alterou a assinatura atual");

            // The destination is part of the rehearsal, including restart.
            var r = Reaction35("Chefão", "continue");
            r.MarkChecked(true, "");
            r.Then = "restart";
            Assert(!r.IsChecked, "trocar entre continua e recomeça manteve o selo");
            r.MarkChecked(true, "");
            r.Then = "switch";
            r.Next = new FlowNode { Kind = "macro", Macro = "Luta do boss.json" };
            Assert(!r.IsChecked, "passar para outro macro não apagou o selo");
            r.MarkChecked(true, "");
            r.Next.Macro = "Outra luta.json";
            Assert(!r.IsChecked, "trocar o macro para onde passa não apagou o selo");
            var g = Reaction35("Desconectou", "continue");
            g.MarkChecked(true, "");
            g.Everywhere = true;
            Assert(!g.IsChecked, "valer no fluxo todo não apagou o selo");

            // What the tree uses, found everywhere in it.
            var names = f.MacroNames();
            Assert(names.Contains("Enel-Portal.json") && names.Contains("Luta do boss.json"), "os macros do fluxo não incluíram o do nó: " + string.Join(", ", names.ToArray()));
            Assert(f.Uses("Luta do boss.json"), "o fluxo não disse que usa o macro do nó");
            Equal(6, f.AllReactions().Count, "as reações da árvore toda");
            Equal(2, f.AllNodes().Count, "os nós da árvore");
            var fightId = f.Reactions[1].Next.Id;
            Equal(fightId, f.NodeOf(f.Reactions[1].Next.Reactions[0].Id), "a reação do nó não disse o nó dela");
            Equal(1, f.NumberOf(f.Reactions[1]), "a numeração do principal contou a global");
            Equal(1, f.NumberOf(f.Reactions[0]), "a global não é a 1ª das globais");
            Equal(2, f.NumberOf(f.Reactions[1].Next.Reactions[1]), "a numeração dentro do nó");
            var before = f.NodesBefore(fightId);
            Equal("", string.Join(",", before.ToArray()), "antes da Luta está só o principal");
        }

        // A tree `depth` levels deep, a picture on the deepest reaction.
        private static Flow DeepFlow35(int depth)
        {
            var f = new Flow { Name = "Fundo", Main = "Enel-Portal.json" };
            var r = Reaction35("Nível 0", "switch");
            f.Reactions.Add(r);
            for (int i = 1; i <= depth; i++)
            {
                r.Next = new FlowNode { Kind = "macro", Macro = "Luta do boss.json" };
                var x = Reaction35("Nível " + i, i < depth ? "switch" : "back");
                r.Next.Reactions.Add(x);
                r = x;
            }
            return f;
        }

        private static void TestBranchDamage35()
        {
            // 20 levels: written and read back whole (the serializer's own limit counted).
            var deep = DeepFlow35(20);
            string json = deep.ToJson();
            var back = Flow.FromJson(json);
            Equal(21, back.AllReactions().Count, "20 níveis não voltaram inteiros");
            Equal(20, back.AllNodes().Count, "os 20 nós");
            // 21: refused, never cut.
            var deeper = DeepFlow35(21);
            bool refused = false;
            try { deeper.ToJson(); } catch (InvalidDataException) { refused = true; }
            Assert(refused, "um fluxo de 21 níveis foi gravado");

            // Each damage: refused whole, with what is wrong; the file untouched.
            var ser = new JavaScriptSerializer { MaxJsonLength = Flow.MaxFlowFileBytes, RecursionLimit = 100 };
            var cases = new List<KeyValuePair<string, Action<Flow>>>
            {
                new KeyValuePair<string, Action<Flow>>("volta para fora do caminho", delegate(Flow f) { f.Reactions[1].Next.Reactions[0].BackTo = "n-que-nao-existe"; }),
                new KeyValuePair<string, Action<Flow>>("volta para o próprio nó", delegate(Flow f) { f.Reactions[1].Next.Reactions[0].BackTo = f.Reactions[1].Next.Id; }),
                new KeyValuePair<string, Action<Flow>>("reação do principal voltando", delegate(Flow f) { f.Reactions[2].Then = "back"; }),
                new KeyValuePair<string, Action<Flow>>("id de nó repetido", delegate(Flow f) { f.Reactions[0].Next.Id = f.Reactions[1].Next.Id; }),
                new KeyValuePair<string, Action<Flow>>("tipo desconhecido", delegate(Flow f) { f.Reactions[1].Next.Kind = "outro"; }),
                new KeyValuePair<string, Action<Flow>>("Só olhar com macro", delegate(Flow f) { f.Reactions[0].Next.Macro = "Luta do boss.json"; }),
                new KeyValuePair<string, Action<Flow>>("global fora do principal", delegate(Flow f) { f.Reactions[1].Next.Reactions[1].Everywhere = true; }),
                new KeyValuePair<string, Action<Flow>>("passa sem nó", delegate(Flow f) { f.Reactions[1].Next = null; }),
                new KeyValuePair<string, Action<Flow>>("nó sem passar", delegate(Flow f) { f.Reactions[2].Next = new FlowNode(); }),
                new KeyValuePair<string, Action<Flow>>("global que recomeça", delegate(Flow f) { f.Reactions[0].Then = "restart"; f.Reactions[0].Next = null; }),
                new KeyValuePair<string, Action<Flow>>("13 no principal, com ramificação", delegate(Flow f) { while (f.Reactions.Count < Flow.MaxReactions + 1) f.Reactions.Add(Reaction35("Extra " + f.Reactions.Count, "continue")); }),
            };
            string dir = NewTempDir();
            try
            {
                foreach (var c in cases)
                {
                    var f = BossFlow35();
                    // Written as the app never would: the damage goes in by hand.
                    var root = (Dictionary<string, object>)ser.DeserializeObject(f.ToJson());
                    var broken = f.Clone();
                    c.Value(broken);
                    var raw = (Dictionary<string, object>)ser.DeserializeObject(ser.Serialize(broken));
                    root[Flow.BranchedKey] = raw["Reactions"];
                    string text = ser.Serialize(root);
                    string path = Path.Combine(dir, "quebrado.fluxo.json");
                    File.WriteAllText(path, text, new UTF8Encoding(false));
                    var bytes = File.ReadAllBytes(path);
                    string why = null;
                    try { Flow.Load(path); } catch (InvalidDataException ex) { why = ex.Message; }
                    Assert(why != null && why.StartsWith("Fluxo danificado"), "\"" + c.Key + "\" não foi recusado (" + (why ?? "abriu") + ")");
                    Assert(Equal35(bytes, File.ReadAllBytes(path)), "\"" + c.Key + "\": o arquivo recusado foi reescrito");
                }
                // More than 60 nodes (each flat under the main's reactions is still one node each).
                var many = new Flow { Name = "Muitos", Main = "Enel-Portal.json" };
                for (int i = 0; i < 12; i++)
                {
                    var r = Reaction35("R" + i, "switch");
                    r.Next = new FlowNode { Kind = "watch" };
                    var inner = r;
                    for (int k = 0; k < 5; k++)
                    {
                        var x = Reaction35("R" + i + "." + k, "switch");
                        x.Next = new FlowNode { Kind = "watch" };
                        inner.Next.Reactions.Add(x);
                        inner = x;
                    }
                    many.Reactions.Add(r);
                }
                bool tooMany = false;
                try { many.ToJson(); } catch (InvalidDataException ex) { tooMany = ex.Message.Contains("mais de " + Flow.MaxNodes + " etapas"); }
                Assert(tooMany, "um fluxo com 72 nós foi aceito");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }

            // Both keys at once: which is right cannot be told.
            bool both = false;
            try { Flow.FromJson("{\"Reactions\":[],\"" + Flow.BranchedKey + "\":[]}"); } catch (InvalidDataException) { both = true; }
            Assert(both, "um arquivo com as duas chaves foi aceito");
        }

        private static bool Equal35(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static void TestBranchLibrary35()
        {
            // A rename reaches a node's macro; a macro gone leaves a macro node
            // "to choose" (the run refuses it), never "Só olhar".
            var f = BossFlow35();
            Assert(f.Retarget("Luta do boss.json", "Luta 2.json"), "renomear não mexeu no nó");
            Equal("Luta 2.json", f.Reactions[1].Next.Macro, "o nó não seguiu o macro renomeado");
            f.Retarget("Luta 2.json", null);
            Equal("macro", f.Reactions[1].Next.Kind, "o nó cujo macro saiu virou outra coisa");
            Equal("", f.Reactions[1].Next.Macro, "o macro que saiu ficou no nó");
            Assert(!f.Reactions[1].Next.IsReady, "um nó sem macro ficou pronto para rodar");
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Enel-Portal.json", "Enel 2.json" } };
            var g = BossFlow35();
            g.RetargetAll(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Luta do boss.json", "Luta 3.json" } });
            Equal("Luta 3.json", g.Reactions[1].Next.Macro, "o nó não seguiu uma importação que renomeou o macro");
            g.RetargetAll(map);
            Equal("Enel 2.json", g.Main, "o principal não seguiu");
            // Deeper in the tree too: what a branch's reaction runs, and the
            // macro of a branch inside a branch.
            var d = BossFlow35();
            var inFight = d.Reactions[1].Next.Reactions[1];   // "Derrota", in the fight
            inFight.Act = "macro";
            inFight.Macro = "Bau.json";
            inFight.Then = "switch";
            inFight.Next = new FlowNode { Kind = "macro", Macro = "Fase 2.json" };
            Assert(d.Retarget("Bau.json", "Bau novo.json"), "renomear não alcançou o que uma reação da ramificação roda");
            Equal("Bau novo.json", inFight.Macro, "a reação da ramificação não seguiu o macro renomeado");
            Assert(d.Retarget("Fase 2.json", "Fase dois.json"), "renomear não alcançou uma ramificação dentro de outra");
            Equal("Fase dois.json", inFight.Next.Macro, "a ramificação de dentro não seguiu o macro renomeado");
            d.RetargetAll(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Fase dois.json", "Fase 3.json" }, { "Bau novo.json", "Bau 3.json" } });
            Equal("Fase 3.json", inFight.Next.Macro, "a importação não alcançou a ramificação de dentro");
            Equal("Bau 3.json", inFight.Macro, "a importação não alcançou o que a reação da ramificação roda");
            var used = d.MacroNames();
            Assert(used.Contains("Fase 3.json") && used.Contains("Bau 3.json"), "os macros usados não contaram os de dentro da árvore: " + string.Join(", ", used.ToArray()));

            // A package: the tree comes whole; a node's macro that did not come
            // arrives empty and said, a macro node still.
            FreshFlows();
            string main = SaveMacro(ClientMacro("Enel-Portal", 3), "Enel-Portal");
            string fight = SaveMacro(ClientMacro("Luta do boss", 2), "Luta do boss");
            var flow = BossFlow35();
            flow.Main = FlowLibrary.MacroFileOf(main);
            flow.Reactions[1].Next.Macro = FlowLibrary.MacroFileOf(fight);
            List<string> missing;
            string bundle = FlowLibrary.ExportBundle(flow, out missing);
            Equal(0, missing.Count, "a exportação deixou macros de fora: " + string.Join(", ", missing.ToArray()));
            StringContains(bundle, "Luta do boss", "o pacote não levou o macro do nó");
            var imported = FlowLibrary.ImportBundle(bundle);
            var landed = Flow.Load(imported.FlowPath);
            Equal(TreeText35(flow), TreeText35(landed), "a árvore não veio inteira no pacote");
            Equal(0, imported.Missing.Count, "o pacote completo disse que faltou algo");
            // Without the fight's macro in the package.
            var ser = new JavaScriptSerializer { MaxJsonLength = 96 * 1024 * 1024, RecursionLimit = 100 };
            var pack = (Dictionary<string, object>)ser.DeserializeObject(bundle);
            var macros = (Dictionary<string, object>)pack["Macros"];
            macros.Remove(FlowLibrary.MacroFileOf(fight));
            var partial = FlowLibrary.ImportBundle(ser.Serialize(pack));
            var came = Flow.Load(partial.FlowPath);
            var node = came.Reactions[1].Next;
            Equal("macro", node.Kind, "o nó cujo macro não veio virou Só olhar");
            Equal("", node.Macro, "o nó ficou apontando para um homônimo daqui");
            Assert(partial.Missing.Exists(m => m.Contains("para onde a reação \"Tela do chefão\" passa")), "a falta do macro do nó não foi dita: " + string.Join(" | ", partial.Missing.ToArray()));
            Equal(came.Reactions[1].Id, partial.FirstMissingReaction, "\"Resolver agora\" não aponta para a reação que passa ao nó sem macro");
            // Who uses the fight's macro: the flows with it in a node too.
            var users = FlowLibrary.UsersOf(fight);
            Assert(users.Exists(u => string.Equals(u.Path, imported.FlowPath, StringComparison.OrdinalIgnoreCase)), "a Biblioteca não soube que o fluxo usa o macro do nó");
        }
    }
}
