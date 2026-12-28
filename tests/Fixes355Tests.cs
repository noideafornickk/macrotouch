using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.5.5: the flow as a line of steps. Each list's one reaction (or, of
    // several, the one that passes on) is a step, numbered on the map; where
    // the line ends, "+ Próximo passo"; the recording makes the steps one
    // after the other; a step can be copied or taken to the line's end; a
    // macro can run once and wait; and the next step does not act on the
    // screen that brought the flow to it.
    internal static partial class RegressionTests
    {
        private static void RunFixes355Tests()
        {
            Run("3.5.5 linha: a reação de cada lista (ou a única que passa) é um passo; fecha no Recomeça/Volta/Para; sem fim numa bifurcação", TestLineShapes355);
            Run("3.5.5 próximo passo: entra onde a linha acaba; depois de um que continua, esse passa a esperar o novo; nos limites, recusa o que o arquivo recusaria", TestLineEnd355);
            Run("3.5.5 arquivo: \"uma vez\" em chave própria (nenhuma versão antiga a lê); sem ela, a chave de antes", TestOnceFile355);
            Run("3.5.5 motor: o macro de \"uma vez\" roda uma vez e só espera (o principal também); a volta roda de novo; interrompido, termina e para", TestOnceEngine355);
            Run("3.5.5 a rodada que o app monta leva o \"uma vez\" (o principal e a ramificação; nunca um Só olhar)", TestRunOnce355);
            Run("3.5.5 motor: o passo seguinte não age na tela que trouxe o fluxo (espera ela sair; as globais não esperam; no máximo o tempo de rearmar)", TestTriggerEngine355);
            Run("3.5.5 mapa: número do passo, + Próximo passo no fim da linha (caixa vazia ou na frente do último), teclado, e nada numa bifurcação", TestMapLine355);
            Run("3.5.5 Fim da linha no cartão: Levar a reação solta (a Reação 2 do principal), Copiar um passo, recusa numa linha sem fim", TestLineEndCard355);
            Run("3.5.5 cartão do macro: Repete até sair / Uma vez e espera, no principal e na ramificação (o mapa e o arquivo dizem)", TestOnceCard355);
            Run("3.5.5 a gravação que acaba de ser feita abre no fim da linha", TestTakeEndOnLine355);
            Run("3.5.5 gravação como roteiro: criar no fim do caminho, onde entra (e trocar), a janela fica aberta, pinos numerados, várias em seguida", TestScriptViewer355);
        }

        private static string LineNames355(FlowLine line)
        {
            var names = new List<string>();
            foreach (var r in line.Steps) names.Add(r.Name);
            return string.Join(",", names.ToArray());
        }

        private static string LineText355(FlowLine line)
        {
            return "[" + LineNames355(line) + "] fim " + (line.EndAfter != null ? "depois de " + line.EndAfter.Name : line.EndNode == null ? "nenhum" : line.EndNode == "" ? "principal" : "caixa " + line.EndNode) +
                   (line.ClosedBy != null ? " fecha em " + line.ClosedBy.Name : "");
        }

        // ---------------- the line ----------------

        private static void TestLineShapes355()
        {
            // The main with none: the first step goes there.
            var f = new Flow { Name = "Linha", Main = "Enel-Portal.json" };
            var line = f.Line();
            Assert(line.Open && line.Steps.Count == 0 && line.EndNode == "" && line.EndAfter == null, "principal vazio: " + LineText355(line));
            // One that continues: the next one makes it wait for it.
            var a = Reaction35("A", "continue");
            f.Reactions.Add(a);
            line = f.Line();
            Assert(line.Open && LineNames355(line) == "A" && line.EndAfter == a && line.EndNode == null, "uma que continua: " + LineText355(line));
            // A global is no step, whatever it does.
            var g = Reaction35("G", "switch");
            g.Everywhere = true;
            g.Next = new FlowNode { Kind = "watch" };
            f.Reactions.Insert(0, g);
            line = f.Line();
            Assert(LineNames355(line) == "A" && line.EndAfter == a, "a global entrou na linha: " + LineText355(line));
            Equal(0, line.NumberOf(g), "a global ganhou número de passo");
            // Two in the main, none passing on: no order, no end.
            var b = Reaction35("B", "continue");
            f.Reactions.Add(b);
            line = f.Line();
            Assert(!line.Open && line.Steps.Count == 0 && line.ClosedBy == null, "duas soltas no principal viraram linha: " + LineText355(line));
            // Of the two, the one that passes on is the step; the line goes into its box.
            a.Then = "switch";
            a.Next = new FlowNode { Kind = "watch" };
            line = f.Line();
            Assert(line.Open && LineNames355(line) == "A" && line.EndNode == a.Next.Id, "a que passa não virou o passo: " + LineText355(line));
            // Into its box, and on into the next one.
            var c = Reaction35("C", "switch");
            c.Next = new FlowNode { Kind = "macro", Macro = "Luta do boss.json" };
            a.Next.Reactions.Add(c);
            var d = Reaction35("D", "continue");
            c.Next.Reactions.Add(d);
            line = f.Line();
            Assert(LineNames355(line) == "A,C,D" && line.EndAfter == d, "a linha não seguiu pelas caixas: " + LineText355(line));
            Equal(3, line.NumberOf(d), "o número do terceiro passo");
            Equal(0, line.NumberOf(b), "a solta do principal ganhou número");
            // In the macro's box, D continues and E passes on: E is the step.
            var e = Reaction35("E", "switch");
            e.Next = new FlowNode { Kind = "watch" };
            c.Next.Reactions.Add(e);
            line = f.Line();
            Assert(LineNames355(line) == "A,C,E" && line.EndNode == e.Next.Id, "de duas, a que passa não foi a escolhida: " + LineText355(line));
            // Two that pass on: a fork, no end.
            var h = Reaction35("H", "switch");
            h.Next = new FlowNode { Kind = "watch" };
            c.Next.Reactions.Add(h);
            line = f.Line();
            Assert(!line.Open && LineNames355(line) == "A,C" && line.ClosedBy == null, "numa bifurcação a linha seguiu: " + LineText355(line));
            StringContains(FlowsPage.CannotAddAtLineEnd(f), "Depois de C há mais de uma reação, e nenhuma é a única que avança", "a bifurcação não foi dita");
            c.Next.Reactions.Remove(h);
            c.Next.Reactions.Remove(e);
            // Goes back, starts over, stops: the line closes there.
            foreach (var then in new[] { "restart", "stop", "back" })
            {
                d.Then = then;
                line = f.Line();
                Assert(!line.Open && line.ClosedBy == d && LineNames355(line) == "A,C,D", "com " + then + " a linha não fechou no D: " + LineText355(line));
                StringContains(FlowsPage.CannotAddAtLineEnd(f), "O caminho acaba em D: depois dela o fluxo " + (then == "restart" ? "recomeça" : then == "stop" ? "termina" : "volta") + ".",
                               "a linha fechada (" + then + ") não foi dita");
            }
            d.Then = "continue";
            // The flow of the plan: the boss's box has two, none passing on.
            var boss = BossFlow35();
            line = boss.Line();
            Assert(!line.Open && LineNames355(line) == "Tela do chefão" && line.ClosedBy == null, "o fluxo do chefão: " + LineText355(line));
        }

        // A flow whose main has one step that continues, and `extra` reactions
        // hanging (through a global) from `boxes` boxes off the line.
        private static Flow Bushy355(int extra, int boxes)
        {
            var f = new Flow { Name = "Cheio", Main = "Enel-Portal.json" };
            var g = Reaction35("G", "switch");
            g.Everywhere = true;
            g.Next = new FlowNode { Kind = "watch" };
            f.Reactions.Add(g);
            f.Reactions.Add(Reaction35("A", "continue"));
            var open = new List<FlowNode> { g.Next };
            int made = 1, nodes = 1;
            for (int i = 0; made < extra; i++)
            {
                var box = open[i];
                while (box.Reactions.Count < Flow.MaxReactions - 1 && made < extra)
                {
                    var r = Reaction35("R" + made, "continue");
                    if (nodes < boxes) { r.Then = "switch"; r.Next = new FlowNode { Kind = "watch" }; open.Add(r.Next); nodes++; }
                    box.Reactions.Add(r);
                    made++;
                }
            }
            return f;
        }

        // What the app says of the next step, and what the file says of it put there anyway.
        private static void LimitAgrees355(Flow f, bool fits, string label)
        {
            string said = FlowsPage.CannotAddAtLineEnd(f);
            var probe = f.Clone();
            Assert(probe.AddAtLineEnd(Reaction35("Novo", "continue")), "a linha não teve fim (" + label + ")");
            string file = FlowsPage.Fits(probe);
            if (fits)
            {
                Assert(said == null, "no limite, o app recusou o próximo passo (" + label + "): " + said);
                Assert(file == null, "o app aceitaria um passo que o arquivo recusa (" + label + "): " + file);
            }
            else
            {
                Assert(said != null, "além do limite, o app aceitou o próximo passo (" + label + ")");
                Assert(file != null, "o app recusou um passo que o arquivo aceitaria (" + label + "): " + said);
            }
        }

        private static void TestLineEnd355()
        {
            var f = new Flow { Name = "Linha", Main = "Enel-Portal.json" };
            var s1 = Reaction35("Passo 1", "continue");
            Assert(f.AddAtLineEnd(s1), "o primeiro passo não entrou");
            Assert(f.Reactions.Count == 1 && f.Reactions[0] == s1 && s1.Then == "continue", "o primeiro passo não entrou no principal");
            // After one that continues: that one now waits for the new one.
            var s2 = Reaction35("Passo 2", "continue");
            s2.Everywhere = true;   // taken as a step: no longer everywhere
            Assert(f.AddAtLineEnd(s2), "o segundo passo não entrou");
            Assert(s1.Then == "switch" && s1.Next != null && s1.Next.IsWatch && s1.Next.Reactions.Count == 1 && s1.Next.Reactions[0] == s2,
                   "o passo 1 não passou a esperar o passo 2: " + TreeText35(f));
            Assert(!s2.Everywhere, "o passo 2 continuou valendo no fluxo todo");
            Assert(LineNames355(f.Line()) == "Passo 1,Passo 2" && f.Line().EndAfter == s2, "a linha: " + LineText355(f.Line()));
            Assert(f.Damage() == null && FlowsPage.Fits(f) == null, "a linha feita não é um fluxo que o app grava: " + f.Damage());
            // A step that waits for the next one (an empty box): the next goes into it.
            var s3 = Reaction35("Passo 3", "switch");
            s3.Next = new FlowNode { Kind = "watch" };
            Assert(f.AddAtLineEnd(s3), "o terceiro passo não entrou");
            var s4 = Reaction35("Passo 4", "continue");
            Assert(f.AddAtLineEnd(s4), "o quarto passo não entrou");
            Assert(s3.Next.Reactions.Count == 1 && s3.Next.Reactions[0] == s4, "o passo 4 não entrou na caixa vazia do passo 3: " + TreeText35(f));
            Equal("Passo 1,Passo 2,Passo 3,Passo 4", LineNames355(f.Line()), "a linha de quatro passos");
            // Closed: nothing changes.
            s4.Then = "restart";
            string before = f.ToJson();
            Assert(!f.AddAtLineEnd(Reaction35("X", "continue")), "numa linha fechada, um passo entrou");
            Equal(before, f.ToJson(), "a linha fechada mudou");

            // The limits, at each edge: the app says no exactly where the file would.
            // 20 levels: step 21 is at level 20; step 22 would be at 21.
            var deep = new Flow { Name = "Fundo", Main = "Enel-Portal.json" };
            for (int i = 1; i <= 20; i++) Assert(deep.AddAtLineEnd(Reaction35("P" + i, "continue")), "o passo " + i + " não entrou");
            LimitAgrees355(deep, true, "passo 21, nível 20");
            deep.AddAtLineEnd(Reaction35("P21", "continue"));
            LimitAgrees355(deep, false, "passo 22, nível 21");
            StringContains(FlowsPage.CannotAddAtLineEnd(deep), Flow.MaxDepth + " etapas em seguida", "o limite de níveis não foi dito");
            // 60 boxes: with 59, the next step's box is the 60th.
            LimitAgrees355(Bushy355(80, Flow.MaxNodes - 1), true, "59 ramificações");
            var many = Bushy355(80, Flow.MaxNodes);
            Equal(Flow.MaxNodes, many.AllNodes().Count, "o fluxo de teste não tem 60 ramificações");
            LimitAgrees355(many, false, "60 ramificações");
            StringContains(FlowsPage.CannotAddAtLineEnd(many), Flow.MaxNodes + " etapas", "o limite de ramificações não foi dito");
            // 200 reactions: with 199, the next is the 200th.
            var full = Bushy355(Flow.MaxAllReactions - 2, 30);
            Equal(Flow.MaxAllReactions - 1, full.AllReactions().Count, "o fluxo de teste não tem 199 reações");
            LimitAgrees355(full, true, "199 reações");
            full = Bushy355(Flow.MaxAllReactions - 1, 30);
            LimitAgrees355(full, false, "200 reações");
            // With 12 looked for everywhere the main is full: no line starts.
            var globals = new Flow { Name = "Globais", Main = "Enel-Portal.json" };
            for (int i = 0; i < Flow.MaxReactions; i++) { var x = Reaction35("G" + i, "continue"); x.Everywhere = true; globals.Reactions.Add(x); }
            StringContains(FlowsPage.CannotAddAtLineEnd(globals), "no máximo " + Flow.MaxReactions + " reações na etapa 1", "com 12 globais, o primeiro passo não foi recusado");
        }

        // ---------------- the file ----------------

        private static void TestOnceFile355()
        {
            var ser = Flow.NewSerializer();
            // Without it: as 3.5.4 wrote it.
            var root = (Dictionary<string, object>)ser.DeserializeObject(BossFlow35().ToJson());
            Assert(root.ContainsKey(Flow.BranchedKey) && !root.ContainsKey(Flow.OnceKey), "sem \"uma vez\", o fluxo com ramificação não saiu como antes");
            var plain = new Flow { Name = "Simples", Main = "Enel-Portal.json" };
            plain.Reactions.Add(Reaction35("Aviso", "continue"));
            root = (Dictionary<string, object>)ser.DeserializeObject(plain.ToJson());
            Assert(root.ContainsKey("Reactions") && !root.ContainsKey(Flow.OnceKey), "sem \"uma vez\", o fluxo simples não saiu como antes");
            // With it (the main, a box, with a wait too, a plain flow): only the key no older version reads.
            foreach (string which in new[] { "main", "node", "waited", "plain" })
            {
                Flow g = which == "plain" ? new Flow { Name = "Simples", Main = "Enel-Portal.json" } : BossFlow35();
                if (which == "plain") { g.Reactions.Add(Reaction35("Aviso", "continue")); g.MainOnce = true; }
                else if (which == "main") g.MainOnce = true;
                else if (which == "node") g.Reactions[1].Next.Once = true;
                else { g.MainOnce = true; g.MainArriveMs = 2000; }
                string json = g.ToJson();
                var r2 = (Dictionary<string, object>)ser.DeserializeObject(json);
                Assert(r2.ContainsKey(Flow.OnceKey) && !r2.ContainsKey("Reactions") && !r2.ContainsKey(Flow.BranchedKey) && !r2.ContainsKey(Flow.WaitedKey),
                       "com \"uma vez\" (" + which + "), o fluxo saiu numa chave que uma versão antiga lê (ela repetiria o macro)");
                var back = Flow.FromJson(json);
                Assert(back != null, "o fluxo com \"uma vez\" (" + which + ") não foi lido de volta");
                if (which == "node") Assert(back.Reactions[1].Next.Once && !back.MainOnce, "o \"uma vez\" da ramificação não voltou do arquivo");
                else Assert(back.MainOnce, "o \"uma vez\" do principal não voltou do arquivo (" + which + ")");
                if (which == "waited") Equal(2000, back.MainArriveMs, "a espera não voltou junto do \"uma vez\"");
                Equal(TreeText35(g), TreeText35(back), "o fluxo com \"uma vez\" (" + which + ") voltou com outra árvore");
                SameJson(json, back.ToJson(), "ler e gravar de novo mudou o arquivo (" + which + ")");
            }
            // A "Só olhar" never runs once: nothing runs there.
            var h = BossFlow35();
            Assert(h.Reactions[0].Next.IsWatch, "a Desconectou não passa para um Só olhar (a prova não valeria)");
            h.Reactions[0].Next.Once = true;
            h.Sanitized();
            Assert(!h.Reactions[0].Next.Once, "o Só olhar ficou com \"uma vez\"");
            root = (Dictionary<string, object>)ser.DeserializeObject(h.ToJson());
            Assert(!root.ContainsKey(Flow.OnceKey), "um Só olhar com \"uma vez\" levou o fluxo para a chave nova");
            // Two places at once: damaged.
            string twice = "{\"Name\":\"x\",\"Main\":\"a.json\",\"" + Flow.BranchedKey + "\":[],\"" + Flow.OnceKey + "\":[]}";
            bool refused = false;
            try { Flow.FromJson(twice); } catch (InvalidDataException) { refused = true; }
            Assert(refused, "um arquivo com as reações em dois lugares foi aceito");
        }

        // ---------------- the run ----------------

        private static void TestOnceEngine355()
        {
            int keptRearm = Player.RearmMs;
            Player.RearmMs = 300;
            var size = new Size(640, 360);
            var a = Sticker(60, 40, 3552);
            var b = Sticker(60, 40, 3553);
            var c = Sticker(60, 40, 3554);
            try
            {
                // A box that runs once: 7, 8 and then only B is waited for.
                {
                    var view = new ScriptedView(Backdrop(640, 360, 3551));
                    var input = new RecordingInput();
                    var aR = ReactionOn(0, "A", a, new Point(100, 100), size, Taps(50), input, "switch");
                    var box = new FlowRunNode { Id = "luta", Name = "Luta", Steps = Taps(7, 8), Input = input, Once = true };
                    aR.Next = box;
                    box.Reactions.Add(ReactionOn(1, "B", b, new Point(300, 150), size, Taps(60), input, "back"));
                    var run = new FlowRun { MainName = "Enel-Portal", Main = Taps(1, 2, 3), MainInput = input, CheckEveryMs = 20, Reactions = { aR } };
                    var player = new Player { View = view };
                    try
                    {
                        player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                        Assert(WaitUntil(delegate { return input.Count >= 3; }, 3000), "o principal não começou");
                        view.Show("a", a, new Point(100, 100));
                        Assert(WaitUntil(delegate { return CountX35(input.Taps, 8) >= 1; }, 3000), "o macro da caixa não rodou: " + TapsText35(input.Taps));
                        view.Hide("a");
                        System.Threading.Thread.Sleep(1000);
                        Equal(1, CountX35(input.Taps, 7), "o macro de uma vez repetiu: " + TapsText35(input.Taps));
                        int at8 = IndexOfX(input.Taps, 8, 0);
                        Equal(at8 + 1, input.Count, "depois da única volta, algo rodou: " + TapsText35(input.Taps));
                        // B takes it back to the main, which repeats; A again: the box runs once more.
                        int ones = CountX35(input.Taps, 1);
                        view.Show("b", b, new Point(300, 150));
                        Assert(WaitUntil(delegate { return CountX35(input.Taps, 60) >= 1; }, 3000), "o B não agiu enquanto a caixa esperava");
                        view.Hide("b");
                        Assert(WaitUntil(delegate { return CountX35(input.Taps, 1) >= ones + 2; }, 3000), "de volta ao principal, ele não repetiu: " + TapsText35(input.Taps));
                        view.Show("a", a, new Point(100, 100));
                        Assert(WaitUntil(delegate { return CountX35(input.Taps, 7) >= 2; }, 3000), "trazida de novo, a caixa não rodou outra vez: " + TapsText35(input.Taps));
                        view.Hide("a");
                        System.Threading.Thread.Sleep(700);
                        Equal(2, CountX35(input.Taps, 7), "na segunda vez, a caixa repetiu: " + TapsText35(input.Taps));
                    }
                    finally { player.StopAndWait(3000); }
                }
                // The main runs once: 1, 2, 3 and then only its reactions. C
                // (continues) in the middle of it: the rest of the round, then nothing.
                {
                    var view = new ScriptedView(Backdrop(640, 360, 3555));
                    var input = new RecordingInput();
                    var main = Taps(1, 2, 3);
                    main[0].DelayAfterMs = 900;
                    var cR = ReactionOn(0, "C", c, new Point(450, 250), size, Taps(90), input, "continue");
                    var run = new FlowRun { MainName = "Enel-Portal", Main = main, MainInput = input, CheckEveryMs = 20, MainOnce = true, Reactions = { cR } };
                    var player = new Player { View = view };
                    try
                    {
                        player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                        Assert(WaitUntil(delegate { return input.Count >= 1; }, 3000), "o principal não começou");
                        view.Show("c", c, new Point(450, 250));
                        Assert(WaitUntil(delegate { return CountX35(input.Taps, 90) >= 1; }, 3000), "o C não agiu no meio do principal");
                        view.Hide("c");
                        Assert(WaitUntil(delegate { return CountX35(input.Taps, 3) >= 1; }, 3000), "interrompido, o principal não terminou a volta: " + TapsText35(input.Taps));
                        System.Threading.Thread.Sleep(1000);
                        Equal("1 90 2 3", TapsText35(input.Taps), "o principal de uma vez");
                    }
                    finally { player.StopAndWait(3000); }
                }
            }
            finally { Player.RearmMs = keptRearm; }
        }

        private static void TestTriggerEngine355()
        {
            int keptRearm = Player.RearmMs;
            Player.RearmMs = 2500;
            var size = new Size(640, 360);
            var card = Sticker(60, 40, 3561);
            var other = Sticker(60, 40, 3562);
            var global = Sticker(60, 40, 3563);
            try
            {
                // A (the card) passes to a box that waits for the card again (the
                // same card, cut again for the next portal) and for Q.
                {
                    var view = new ScriptedView(Backdrop(640, 360, 3560));
                    var input = new RecordingInput();
                    var gR = ReactionOn(0, "G", global, new Point(450, 250), size, Taps(80), input, "continue");
                    gR.Everywhere = true;
                    var aR = ReactionOn(1, "A", card, new Point(100, 100), size, Taps(50), input, "switch");
                    var wait = new FlowRunNode { Id = "w", Name = "Espera a próxima reação", Watch = true };
                    aR.Next = wait;
                    wait.Reactions.Add(ReactionOn(2, "B", card, new Point(100, 100), size, Taps(60), input, "continue"));
                    var run = new FlowRun { MainName = "Enel-Portal", Main = Taps(1, 2, 3), MainInput = input, CheckEveryMs = 20, Reactions = { aR }, Globals = { gR } };
                    var player = new Player { View = view };
                    try
                    {
                        player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                        Assert(WaitUntil(delegate { return input.Count >= 3; }, 3000), "o principal não começou");
                        view.Show("card", card, new Point(100, 100));
                        Assert(WaitUntil(delegate { return CountX35(input.Taps, 50) >= 1; }, 3000), "o A não agiu");
                        // The same screen, still up: B does not act on it...
                        System.Threading.Thread.Sleep(900);
                        Equal(0, CountX35(input.Taps, 60), "o passo seguinte agiu na mesma tela que trouxe o fluxo: " + TapsText35(input.Taps));
                        // ...a global does (it is looked for everywhere, as before)...
                        view.Show("g", global, new Point(450, 250));
                        // Well before the trigger's time is over (2,5 s from A): at once, not at the end of it.
                        Assert(WaitUntil(delegate { return CountX35(input.Taps, 80) >= 1; }, 700), "com a tela do gatilho na tela, a global ficou esperando: " + TapsText35(input.Taps));
                        view.Hide("g");
                        Equal(0, CountX35(input.Taps, 60), "o passo seguinte agiu junto da global, na tela do gatilho");
                        // ...and once it goes, the card coming back is B's.
                        view.Hide("card");
                        System.Threading.Thread.Sleep(200);
                        Equal(0, CountX35(input.Taps, 60), "sem a carta, o B agiu");
                        view.Show("card", card, new Point(100, 100));
                        Assert(WaitUntil(delegate { return CountX35(input.Taps, 60) >= 1; }, 3000), "a carta de novo, o B não agiu: " + TapsText35(input.Taps));
                        Equal(1, CountX35(input.Taps, 50), "o A agiu de novo (o fluxo saiu da espera?)");
                    }
                    finally { player.StopAndWait(3000); }
                }
                // Another screen up with the trigger's: it waits for the trigger's
                // to go; the trigger's that never goes waits the rearm's time at most.
                {
                    var view = new ScriptedView(Backdrop(640, 360, 3564));
                    var input = new RecordingInput();
                    var aR = ReactionOn(0, "A", card, new Point(100, 100), size, Taps(50), input, "switch");
                    var wait = new FlowRunNode { Id = "w", Name = "Espera a próxima reação", Watch = true };
                    aR.Next = wait;
                    wait.Reactions.Add(ReactionOn(1, "Q", other, new Point(300, 150), size, Taps(70), input, "continue"));
                    var run = new FlowRun { MainName = "Enel-Portal", Main = Taps(1, 2, 3), MainInput = input, CheckEveryMs = 20, Reactions = { aR } };
                    var player = new Player { View = view };
                    try
                    {
                        player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                        Assert(WaitUntil(delegate { return input.Count >= 3; }, 3000), "o principal não começou");
                        view.Show("card", card, new Point(100, 100));
                        Assert(WaitUntil(delegate { return CountX35(input.Taps, 50) >= 1; }, 3000), "o A não agiu");
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        view.Show("q", other, new Point(300, 150));
                        System.Threading.Thread.Sleep(1200);
                        Equal(0, CountX35(input.Taps, 70), "com a tela do gatilho ainda na tela, o passo seguinte agiu");
                        Assert(WaitUntil(delegate { return CountX35(input.Taps, 70) >= 1; }, 4000), "com a tela do gatilho parada, o passo seguinte nunca agiu");
                        long waited = clock.ElapsedMilliseconds;
                        Assert(waited >= 1800 && waited <= 3800, "o passo seguinte esperou " + waited + " ms com a tela do gatilho parada (o limite é o tempo de rearmar, " + Player.RearmMs + " ms)");
                    }
                    finally { player.StopAndWait(3000); }
                }
                // "Volta": the card takes the flow back to the main, whose own
                // reaction is the same card; it waits for that screen to go.
                {
                    var view = new ScriptedView(Backdrop(640, 360, 3565));
                    var input = new RecordingInput();
                    var aR = ReactionOn(0, "A", other, new Point(300, 150), size, Taps(50), input, "switch");
                    var wait = new FlowRunNode { Id = "w", Name = "Espera a próxima reação", Watch = true };
                    aR.Next = wait;
                    wait.Reactions.Add(ReactionOn(1, "B", card, new Point(100, 100), size, Taps(60), input, "back"));
                    var cR = ReactionOn(2, "C", card, new Point(100, 100), size, Taps(70), input, "continue");
                    var run = new FlowRun { MainName = "Enel-Portal", Main = Taps(1, 2, 3), MainInput = input, CheckEveryMs = 20, Reactions = { aR, cR } };
                    var player = new Player { View = view };
                    try
                    {
                        player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                        Assert(WaitUntil(delegate { return input.Count >= 3; }, 3000), "o principal não começou");
                        view.Show("q", other, new Point(300, 150));
                        Assert(WaitUntil(delegate { return CountX35(input.Taps, 50) >= 1; }, 3000), "o A não agiu");
                        view.Hide("q");
                        view.Show("card", card, new Point(100, 100));
                        Assert(WaitUntil(delegate { return CountX35(input.Taps, 60) >= 1; }, 3000), "o B (volta) não agiu");
                        System.Threading.Thread.Sleep(900);
                        Equal(0, CountX35(input.Taps, 70), "de volta ao principal, a reação dele agiu na tela que trouxe o fluxo: " + TapsText35(input.Taps));
                        view.Hide("card");
                        System.Threading.Thread.Sleep(200);
                        view.Show("card", card, new Point(100, 100));
                        Assert(WaitUntil(delegate { return CountX35(input.Taps, 70) >= 1; }, 3000), "a carta de novo, a do principal não agiu: " + TapsText35(input.Taps));
                    }
                    finally { player.StopAndWait(3000); }
                }
                // The person plays (the rehearsal's "Eu jogo"): nothing is done,
                // but the flow follows the reactions, and the same rule holds.
                {
                    var view = new ScriptedView(Backdrop(640, 360, 3566));
                    var input = new RecordingInput();
                    var aR = ReactionOn(0, "A", card, new Point(100, 100), size, Taps(50), input, "switch");
                    var wait = new FlowRunNode { Id = "w", Name = "Espera a próxima reação", Watch = true };
                    aR.Next = wait;
                    wait.Reactions.Add(ReactionOn(1, "B", card, new Point(100, 100), size, Taps(60), input, "back"));
                    var run = new FlowRun { MainName = "Enel-Portal", Main = null, MainInput = input, CheckEveryMs = 20, Rehearsal = new ScriptedRehearsal(), Reactions = { aR } };
                    var player = new Player { View = view };
                    var acted = new List<string>();
                    player.FlowActed += delegate(FlowRunReaction r, string what) { lock (acted) acted.Add(r.Name + ":" + what); };
                    Func<string, int> times = delegate(string e) { lock (acted) return acted.FindAll(x => x == e).Count; };
                    try
                    {
                        player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                        view.Show("card", card, new Point(100, 100));
                        Assert(WaitUntil(delegate { return times("A:viu") >= 1; }, 3000), "no Eu jogo, o A não foi visto");
                        System.Threading.Thread.Sleep(900);
                        Equal(0, times("B:viu"), "no Eu jogo, o passo seguinte foi visto na tela que trouxe o fluxo");
                        view.Hide("card");
                        System.Threading.Thread.Sleep(200);
                        view.Show("card", card, new Point(100, 100));
                        Assert(WaitUntil(delegate { return times("B:viu") >= 1; }, 3000), "no Eu jogo, a carta de novo não foi vista pelo B");
                        // B goes back to the main, whose A is the same card: it waits too.
                        System.Threading.Thread.Sleep(900);
                        Equal(1, times("A:viu"), "no Eu jogo, de volta ao principal, o A foi visto na tela que trouxe o fluxo");
                        view.Hide("card");
                        System.Threading.Thread.Sleep(200);
                        view.Show("card", card, new Point(100, 100));
                        Assert(WaitUntil(delegate { return times("A:viu") >= 2; }, 3000), "no Eu jogo, a carta de novo não foi vista pelo A");
                        Equal(0, input.Count, "no Eu jogo, algo foi enviado ao jogo");
                    }
                    finally { player.StopAndWait(3000); }
                }
                // "Eu jogo", the way back: the main's C (the same card) never
                // acted, so only the rule keeps it from the screen that brought
                // the flow back (the A above had acted: its own rearm held it).
                {
                    var view = new ScriptedView(Backdrop(640, 360, 3567));
                    var input = new RecordingInput();
                    var aR = ReactionOn(0, "A", other, new Point(300, 150), size, Taps(50), input, "switch");
                    var wait = new FlowRunNode { Id = "w", Name = "Espera a próxima reação", Watch = true };
                    aR.Next = wait;
                    wait.Reactions.Add(ReactionOn(1, "B", card, new Point(100, 100), size, Taps(60), input, "back"));
                    var cR = ReactionOn(2, "C", card, new Point(100, 100), size, Taps(70), input, "continue");
                    var run = new FlowRun { MainName = "Enel-Portal", Main = null, MainInput = input, CheckEveryMs = 20, Rehearsal = new ScriptedRehearsal(), Reactions = { aR, cR } };
                    var player = new Player { View = view };
                    var acted = new List<string>();
                    player.FlowActed += delegate(FlowRunReaction r, string what) { lock (acted) acted.Add(r.Name + ":" + what); };
                    Func<string, bool> did = delegate(string e) { lock (acted) return acted.Contains(e); };
                    try
                    {
                        player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                        view.Show("q", other, new Point(300, 150));
                        Assert(WaitUntil(delegate { return did("A:viu"); }, 3000), "no Eu jogo, o A não foi visto");
                        view.Hide("q");
                        view.Show("card", card, new Point(100, 100));
                        Assert(WaitUntil(delegate { return did("B:viu"); }, 3000), "no Eu jogo, o B (volta) não foi visto");
                        System.Threading.Thread.Sleep(900);
                        Assert(!did("C:viu"), "no Eu jogo, de volta ao principal, a reação dele foi vista na tela que trouxe o fluxo");
                        view.Hide("card");
                        System.Threading.Thread.Sleep(200);
                        view.Show("card", card, new Point(100, 100));
                        Assert(WaitUntil(delegate { return did("C:viu"); }, 3000), "no Eu jogo, a carta de novo não foi vista pela do principal");
                        Equal(0, input.Count, "no Eu jogo, algo foi enviado ao jogo");
                    }
                    finally { player.StopAndWait(3000); }
                }
            }
            finally { Player.RearmMs = keptRearm; }
        }

        // ---------------- the run the app builds ----------------

        private static void TestRunOnce355()
        {
            FreshFlows();
            var main = ClientMacro("Enel-Portal", 3);
            SaveMacro(main, "Enel-Portal");
            string fightPath = SaveMacro(ClientMacro("Luta do boss", 2), "Luta do boss");
            try
            {
                foreach (bool on in new[] { true, false })
                {
                    var flow = BossFlow35();
                    flow.Reactions[1].Next.Macro = FlowLibrary.MacroFileOf(fightPath);
                    flow.MainOnce = on;
                    flow.Reactions[1].Next.Once = on;   // Tela do chefão -> Luta do boss
                    var run = new FlowRun();
                    int left;
                    string refusal;
                    Assert(MainForm.BuildRunTree(run, flow, main, true, new Rectangle(0, 0, 640, 360), new DesktopInput(), null, Size.Empty, new List<WindowMappedInput>(), out left, out refusal),
                           "a rodada não montou: " + refusal);
                    Func<string, FlowRunReaction> of = delegate(string name) { return run.AllReactions().Find(x => x.Name == name); };
                    Equal(on, run.MainOnce, "o uma vez do principal na rodada");
                    Equal(on, of("Tela do chefão").Next.Once, "o uma vez da ramificação na rodada");
                    Assert(!of("Desconectou").Next.Once, "o Só olhar ficou de uma vez na rodada");
                }
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss"); }
        }

        // ---------------- the page ----------------

        private static string LineFlowPath355(string name, Action<Flow> build)
        {
            var f = new Flow { Name = name, Main = "Enel-Portal.json" };
            build(f);
            return FlowLibrary.Save(f, name);
        }

        private static List<string> MapStops355(FlowMap map)
        {
            return (List<string>)typeof(FlowMap).GetMethod("Stops", Hidden).Invoke(map, null);
        }

        private static void TestMapLine355()
        {
            ResetFormState();
            Flow boss;
            string bossPath = BossFlowPath35(out boss);   // the macros, and a flow with a fork
            var rec = MakeRecordingAt(DateTime.Now.AddMinutes(-5), 355);
            string onePath = LineFlowPath355("Uma que continua", delegate(Flow f) { f.Recording = rec.Id; f.Reactions.Add(Reaction35("Barra do chefe", "continue")); });
            string boxPath = LineFlowPath355("Caixa vazia", delegate(Flow f)
            {
                f.Recording = rec.Id;
                var r = Reaction35("Barra do chefe", "switch");
                r.Next = new FlowNode { Kind = "watch" };
                f.Reactions.Add(r);
            });
            string emptyPath = LineFlowPath355("Sem reação", delegate(Flow f) { });
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    string opened = null;
                    bool onLine = false;
                    MainForm.ShowViewerForTests = delegate(RecordingViewer v) { opened = v.TargetNode; onLine = v.OnLine; return null; };
                    Action<string> open = delegate(string path)
                    {
                        page.OpenOn(path, null, false);
                        GoTo(form, "controle");
                        GoTo(form, "fluxos");
                        PumpFor(60);
                    };

                    // One that continues: its number, and the card in front of it
                    // (3.6: both are drawn on the lying map).
                    MapComplete3515(page);
                    open(onePath);
                    Equal(1, map.Rows.Count, "as linhas do mapa");
                    Equal(1, map.Rows[0].Step, "a reação não ganhou o número 1 da linha");
                    Equal(2, map.Rows[0].NextStep, "na frente do último passo não há o Próximo passo (2)");
                    Equal(0, map.MainNextStep, "o principal (que não é o fim da linha) ficou com o Próximo passo");
                    var pill = map.NextStepOnScreen(0);
                    Assert(!pill.IsEmpty && map.ClientRectangle.Contains(Rectangle.Round(pill)), "o Próximo passo não está à vista no mapa: " + pill);
                    Assert(!pill.IntersectsWith(map.RowOnScreen(0)), "o Próximo passo ficou em cima da reação");
                    var stops = MapStops355(map);
                    int r0 = stops.IndexOf("r:0");
                    Assert(r0 >= 0 && r0 + 1 < stops.Count && stops[r0 + 1] == "p:0", "o teclado não passa pelo Próximo passo logo depois do último: " + string.Join(",", stops.ToArray()));
                    CheckPage35(form, page, "mapa com o Próximo passo na frente do último");
                    // 3.5.9: it asks how the step starts first (by a screen, as before);
                    // 3.6: with a round's photos, they open at once.
                    var how = Answering("Por uma tela", delegate { ClickMap(map, map.CenterOfNextStep(0)); });
                    Assert(how != null, "o Próximo passo na frente do passo não perguntou como o passo começa");
                    Assert(opened != null && onLine, "o Próximo passo não abriu a gravação no fim da linha (aberta: " + (opened ?? "nada") + ", na linha: " + onLine + ")");

                    // A box waiting for the next: its "new" row is the next step.
                    open(boxPath);
                    var f2 = Flow.Load(boxPath);
                    string w = f2.Reactions[0].Next.Id;
                    Equal(1, map.Rows[0].Step, "o passo que passa para a caixa");
                    Equal(0, map.Rows[0].NextStep, "com a caixa vazia depois, o Próximo passo foi para a frente do passo");
                    var node = map.Rows[0].Next;
                    Equal(2, node.NextStep, "a caixa vazia não é o fim da linha");
                    Equal("Próximo passo (2)", node.AddText, "a linha nova da caixa não diz o passo");
                    CheckPage35(form, page, "mapa com o Próximo passo numa caixa vazia");
                    opened = null;
                    onLine = false;
                    how = Answering("Por uma tela", delegate { ClickMap(map, map.CenterOfNodeAdd(w)); });
                    Assert(how != null, "o Próximo passo da caixa vazia não perguntou como o passo começa");
                    Assert(opened == w && onLine, "o Próximo passo da caixa não abriu a gravação nela, no fim da linha (aberta: " + (opened ?? "nada") + ")");

                    // A flow with none: the main's "new" row is the first step (no recording: record one first).
                    open(emptyPath);
                    Equal(1, map.MainNextStep, "o principal vazio não é o primeiro passo");
                    Equal("Primeiro passo", map.AddText, "a linha nova do principal vazio");
                    Equal("uma foto do jogo agora ou de uma rodada", map.AddNote, "sem fotos da rodada, a linha nova não ofereceu tirar uma do jogo agora");
                    CheckPage35(form, page, "mapa com o Primeiro passo");

                    // A fork: numbers on the way there, no next step anywhere.
                    open(bossPath);
                    int chief = map.Rows.FindIndex(x => x.Name == "Tela do chefão");
                    Equal(1, map.Rows[chief].Step, "a Tela do chefão não é o passo 1");
                    foreach (var row in map.Rows)
                    {
                        Equal(0, row.NextStep, "numa linha sem fim, houve Próximo passo (" + row.Name + ")");
                        if (row.Name != "Tela do chefão") Equal(0, row.Step, "fora da linha, a " + row.Name + " ganhou número");
                        if (row.Next != null) Equal(0, row.Next.NextStep, "numa linha sem fim, uma caixa ficou com o Próximo passo");
                    }
                    Equal(0, map.MainNextStep, "numa linha sem fim, o principal ficou com o Próximo passo");
                    Assert(!map.AddText.Contains("passo"), "numa linha sem fim, a linha nova do principal falou de passo: " + map.AddText);
                });
            }
            finally
            {
                FreshFlows();
                FreshRecordingsDir();
                DeleteMacros("Enel-Portal", "Luta do boss");
                ResetFormState();
            }
        }

        private static void TestLineEndCard355()
        {
            ResetFormState();
            Flow boss;
            string bossPath = BossFlowPath35(out boss);
            // The main walks to the portal; the boss's bar makes the flow wait
            // for the next (empty); the card ended up in the main.
            string path = LineFlowPath355("Portais", delegate(Flow f)
            {
                var bar = Reaction35("Barra do chefe", "switch");
                bar.Next = new FlowNode { Kind = "watch" };
                f.Reactions.Add(bar);
                f.Reactions.Add(Reaction35("Carta", "continue"));
                var g = Reaction35("Desconectou", "continue");
                g.Everywhere = true;
                f.Reactions.Insert(0, g);
            });
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    var card = PageField<ReactionCard>(page, "_card");
                    page.OpenOn(path, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    ClickMap(map, map.CenterOfRow(map.Rows.FindIndex(x => x.Name == "Carta")));
                    // 3.5.15: the name is the panel's heading; Usar no fim do caminho is under ⋯.
                    Equal("Carta", PageField<TextLabel>(page, "_paneTitle").Text, "o clique não escolheu a Carta");
                    Assert(OwnVisibleState(card.MoreButton), "o cartão não mostrou o ⋯: " + card.MoreButton.Bounds + " no cartão de " + card.Width + ", janela " + form.Size);
                    var offered = OpenCardMenu3515(card, "more");
                    StringContains(MenuText3515(offered), "lineend=" + ReactionCard.LineEndCaption, "o ⋯ não ofereceu Usar no fim do caminho");
                    offered.Close();
                    CheckPage35(form, page, "cartão com Fim da linha");
                    // Levar: the card leaves the main and is step 2, in the box that waited.
                    string[] said = Answering("Levar", delegate { ChooseCard3515(card, "more", "lineend"); PumpFor(40); });
                    Assert(said != null, "Fim da linha não perguntou");
                    string text = string.Join(" | ", said);
                    StringContains(text, "Ela passa a vir depois de Barra do chefe: o fluxo espera por ela antes de seguir.", "a pergunta não disse onde a linha acaba");
                    StringContains(text, "Copiar deixa esta onde está. Levar tira daqui.", "a pergunta não disse o que cada escolha faz");
                    var f = Flow.Load(path);
                    var bar = f.Reactions.Find(x => x.Name == "Barra do chefe");
                    Assert(!f.Reactions.Exists(x => x.Name == "Carta"), "Levar deixou a Carta no principal: " + TreeText35(f));
                    Assert(bar.Next.Reactions.Count == 1 && bar.Next.Reactions[0].Name == "Carta", "Levar não pôs a Carta na espera da barra: " + TreeText35(f));
                    Equal("Barra do chefe,Carta", LineNames355(f.Line()), "a linha depois de Levar");
                    int row = map.Rows.FindIndex(x => x.Name == "Carta");
                    Equal(2, map.Rows[row].Step, "no mapa, a Carta não virou o passo 2");
                    Equal("Carta | Espera depois de Barra do chefe", PaneHeading3515(page), "depois de Levar, a página não ficou na Carta (ou o topo do painel não disse onde ela está)");
                    StringContains(page.MessageText, "Levada para o fim do caminho.", "a página não disse o que aconteceu");
                    // Copiar a step: Levar is not offered (it is step 2), the copy is step 3.
                    string cardId = f.Reactions.Find(x => x.Name == "Barra do chefe").Next.Reactions[0].Id;
                    said = Answering("Copiar", delegate { ChooseCard3515(card, "more", "lineend"); PumpFor(40); });
                    Assert(said != null, "Fim da linha de um passo não perguntou");
                    text = string.Join(" | ", said);
                    StringContains(text, "Levar não dá: ela já está no caminho", "a pergunta não disse por que não dá para Levar um passo");
                    StringContains(page.MessageText, "Copiada para o fim do caminho.", "a página não disse que copiou");
                    f = Flow.Load(path);
                    var first = f.FindReaction(cardId);
                    Assert(first.Then == "switch" && first.Next != null && first.Next.IsWatch && first.Next.Reactions.Count == 1, "o passo 2 não passou a esperar a cópia: " + TreeText35(f));
                    var copy = first.Next.Reactions[0];
                    Assert(copy.Id != cardId && copy.Name == "Carta" && copy.Then == "continue" && copy.Images.Count == 1, "a cópia não é a Carta: " + TreeText35(f));
                    Equal("Barra do chefe,Carta,Carta", LineNames355(f.Line()), "a linha depois de Copiar");
                    Assert(FlowsPage.Fits(f) == null, "o fluxo depois de Copiar não é gravável: " + FlowsPage.Fits(f));
                    // A step that passes on, copied: the copy has no branch of its own (it continues).
                    ClickMap(map, map.CenterOfRow(map.Rows.FindIndex(x => x.Name == "Barra do chefe")));
                    said = Answering("Copiar", delegate { ChooseCard3515(card, "more", "lineend"); PumpFor(40); });
                    Assert(said != null, "Fim da linha do passo 1 (que passa para a espera) não perguntou");
                    f = Flow.Load(path);
                    var steps = f.Line().Steps;
                    var barCopy = steps[steps.Count - 1];
                    Assert(steps.Count == 4 && barCopy.Name == "Barra do chefe" && barCopy.Then == "continue" && barCopy.Next == null,
                           "a cópia do passo que passa não virou o passo 4 que continua: " + TreeText35(f));
                    // A global, taken there: no longer everywhere.
                    ClickMap(map, map.CenterOfRow(map.Rows.FindIndex(x => x.Name == "Desconectou")));
                    Answering("Levar", delegate { ChooseCard3515(card, "more", "lineend"); PumpFor(40); });
                    f = Flow.Load(path);
                    var dc = f.AllReactions().Find(x => x.Name == "Desconectou");
                    Assert(!dc.Everywhere && f.Line().NumberOf(dc) == 5, "a global levada não virou o passo 5 (ou continuou valendo no fluxo todo): " + TreeText35(f));

                    // Two loose in the main: Levar one of them makes the line (the other is step 1).
                    string loosePath = LineFlowPath355("Soltas", delegate(Flow g) { g.Reactions.Add(Reaction35("Aviso", "continue")); g.Reactions.Add(Reaction35("Bônus", "continue")); });
                    page.OpenOn(loosePath, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    ClickMap(map, map.CenterOfRow(map.Rows.FindIndex(x => x.Name == "Bônus")));
                    said = Answering("Levar", delegate { ChooseCard3515(card, "more", "lineend"); PumpFor(40); });
                    Assert(said != null, "com duas soltas, Fim da linha não perguntou");
                    text = string.Join(" | ", said);
                    StringContains(text, "Ela passa a vir depois de Aviso", "a pergunta não disse a linha como ela fica");
                    Assert(!text.Contains("Copiar") && !text.Contains("a primeira reação do caminho"), "a pergunta ofereceu Copiar (que não dá) ou falou da linha de antes: " + text);
                    f = Flow.Load(loosePath);
                    Equal("Aviso,Bônus", LineNames355(f.Line()), "Levar não fez a linha das duas soltas");

                    // A line with no end: said, nothing asked.
                    page.OpenOn(bossPath, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    ClickMap(map, map.CenterOfRow(map.Rows.FindIndex(x => x.Name == "Recompensa")));
                    byte[] before = File.ReadAllBytes(bossPath);
                    said = Answering("Copiar", delegate { ChooseCard3515(card, "more", "lineend"); PumpFor(40); });
                    Assert(said == null, "numa linha sem fim, Fim da linha perguntou");
                    StringContains(page.MessageText, "Não dá para usar no fim do caminho: depois de Tela do chefão há mais de uma reação", "a página não disse por que não dá");
                    Assert(Equal35(before, File.ReadAllBytes(bossPath)), "a recusa mudou o fluxo");
                });
            }
            finally
            {
                FreshFlows();
                DeleteMacros("Enel-Portal", "Luta do boss");
                ResetFormState();
            }
        }

        private static void TestOnceCard355()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            var ser = Flow.NewSerializer();
            Func<Dictionary<string, object>> root = delegate { return (Dictionary<string, object>)ser.DeserializeObject(File.ReadAllText(path)); };
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    var nodeCard = PageField<NodeCard>(page, "_nodeCard");
                    string luta = Flow.Load(path).Reactions.Find(x => x.Name == "Tela do chefão").Next.Id;
                    ClickMap(map, map.CenterOfNode(luta));
                    Assert(OwnVisibleState(nodeCard) && nodeCard.OnceShown, "o cartão do Luta do boss não mostrou como o macro roda");
                    // 3.5.15: the short words under COMO RODA; the sentence and the tooltip say the rest.
                    Equal("Repete,Uma vez", string.Join(",", nodeCard.OnceControl.Items.ToArray()), "as escolhas");
                    Equal(0, nodeCard.OnceControl.SelectedIndex, "um macro novo não começou repetindo");
                    StringContains(nodeCard.OnceHint, "de novo e de novo", "a frase do Repete até sair");
                    CheckPage35(form, page, "cartão do macro com Repete até sair");
                    // Once: the file (under its key), the map and the card say it.
                    nodeCard.OnceControl.SelectedIndex = 1;
                    PumpFor(40);
                    Assert(Flow.Load(path).FindNode(luta).Once, "Uma vez e espera não foi gravado");
                    Assert(root().ContainsKey(Flow.OnceKey), "o fluxo com Uma vez e espera ficou numa chave que uma versão antiga lê");
                    var box = map.Rows.Find(x => x.Next != null && x.Next.Id == luta).Next;
                    Equal("roda 1 vez e espera", box.Loop, "a caixa no mapa não diz que roda uma vez");
                    StringContains(nodeCard.SayText, "Roda uma vez, sempre olhando a tela, e depois espera.", "o cartão não disse que roda uma vez");
                    StringContains(nodeCard.OnceHint, "uma vez; depois só espera", "a frase do Uma vez e espera");
                    CheckPage35(form, page, "cartão do macro com Uma vez e espera");
                    // Back to repeating: as before, the key of before.
                    nodeCard.OnceControl.SelectedIndex = 0;
                    PumpFor(40);
                    Assert(!Flow.Load(path).FindNode(luta).Once, "Repete até sair não foi gravado");
                    Assert(!root().ContainsKey(Flow.OnceKey) && root().ContainsKey(Flow.BranchedKey), "de volta a repetir, o arquivo não voltou à chave de antes");
                    // The main.
                    ClickMap(map, map.CenterOfMain);
                    Assert(nodeCard.ForMain && nodeCard.OnceShown, "o cartão do principal não mostrou como ele roda");
                    nodeCard.OnceControl.SelectedIndex = 1;
                    PumpFor(40);
                    Assert(Flow.Load(path).MainOnce, "o principal de uma vez não foi gravado");
                    Equal("roda 1 vez e espera", map.MainLoop, "o principal no mapa não diz que roda uma vez");
                    StringContains(nodeCard.SayText, "Roda uma vez, sempre olhando a tela, e depois espera.", "o cartão do principal não disse que roda uma vez (ou omitiu que ele olha a tela durante o macro)");
                    CheckPage35(form, page, "cartão do principal com Uma vez e espera");
                    // A "Só olhar": nothing to run, nothing to choose.
                    string dc = Flow.Load(path).Reactions.Find(x => x.Name == "Desconectou").Next.Id;
                    ClickMap(map, map.CenterOfNode(dc));
                    Assert(OwnVisibleState(nodeCard) && !nodeCard.OnceShown, "o cartão de um Só olhar ofereceu roda uma vez");
                });
            }
            finally
            {
                FreshFlows();
                DeleteMacros("Enel-Portal", "Luta do boss");
                ResetFormState();
            }
        }

        // ---------------- the recording ----------------

        private static void TestScriptViewer355()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            SaveMacro(ClientMacro("Principal PC", 3), "Principal PC");
            var still = Backdrop(480, 270, 3570);
            var cardPic = Sticker(90, 40, 3571);
            var lobby = Sticker(80, 50, 3572);
            var extra = Sticker(70, 40, 3573);
            var rec = StillRound(12, delegate(int t)
            {
                var p = CopyOf(still);
                if (t >= 2 && t <= 3) Paste(p, cardPic, new Point(160, 60));
                if (t >= 6 && t <= 7) Paste(p, lobby, new Point(300, 150));
                if (t >= 9 && t <= 10) Paste(p, extra, new Point(40, 180));
                return p;
            }, DateTime.Now);
            var flow = new Flow { Name = "Roteiro", Main = "Principal PC.json", Recording = rec.Id };
            // 3.5.6: as in his flow, the bar waits for the next (a main with one
            // reaction that continues it is no line by itself: TestSafeDefault356).
            var barra = Reaction35("Barra", "switch");
            barra.Next = new FlowNode { Kind = "watch" };
            flow.Reactions.Add(barra);
            string path = FlowLibrary.Save(flow, "Roteiro");
            var settings = new Settings();
            // Cuts `area` at `second`, does nothing, saves.
            Func<RecordingViewer, int, Rectangle, string> make = delegate(RecordingViewer v, int second, Rectangle area)
            {
                v.GoTo(rec.ShotAt(second * 1000 + 500));
                v.StartCut();
                string name = ViewerField<TextField>(v, "_name").Text;
                v.MarksForTests.Set(area, null);
                v.Recount();
                WaitCount(v, "recorte do segundo " + second);
                Assert(v.CanNext, "o recorte do segundo " + second + " não deixou seguir: " + v.VerdictText);
                v.Next();
                PumpFor(30);
                v.ActControl.SelectedIndex = 2;
                PumpFor(20);
                string err = v.Save();
                Assert(err == null, "salvar falhou (segundo " + second + "): " + err);
                PumpFor(40);
                return name;
            };
            try
            {
                using (var v = Quiet<RecordingViewer>(delegate { return new RecordingViewer(Theme.Resolve(settings), settings, rec, path, null, 0); }))
                {
                    v.TargetNode = RecordingViewer.LineTarget;
                    v.Show();
                    PumpFor(150);
                    Assert(v.OnLine, "aberta no fim da linha, a gravação não ficou na linha");
                    Equal("Depois de Barra|Em qualquer etapa|Só na etapa 1", PlaceTitles356(v), "as escolhas de onde a reação nova entra");
                    Equal(RecordingViewer.StepTarget, v.PlacesControl.SelectedKey, "a escolha não começou na linha");
                    Equal("Criar reação com esta tela", v.CreateCaption, "o botão de criar");
                    Equal("O fluxo espera esta tela depois que a de Barra sair.", v.PlacesControl.Items[0].Detail, "o próximo passo não disse depois de qual passo ele entra");
                    Assert(OwnVisibleState(v.PlacesControl), "a escolha de onde entra não apareceu");
                    CheckLayout(v, "gravação no fim da linha");
                    // Step 2: its default name, saved, and the window stays.
                    Equal("Reação 2", make(v, 2, new Rectangle(160, 60, 90, 40)), "o nome que o passo ganhou");
                    Assert(!v.IsDisposed && v.ModeName == "Browse", "salvar o passo fechou a janela (ou não voltou à gravação)");
                    Equal(1, v.SavedCount, "os salvos");
                    Equal("Reação salva (Reação 2)", v.SavedSay, "a janela não disse o que salvou");
                    var f = Flow.Load(path);
                    var bar = f.Reactions.Find(x => x.Name == "Barra");
                    Assert(bar.Then == "switch" && bar.Next.IsWatch && bar.Next.Reactions.Count == 1 && bar.Next.Reactions[0].Name == "Reação 2",
                           "o passo 2 não entrou depois da Barra (com a Barra esperando por ele): " + TreeText35(f));
                    Equal("Reação 2", string.Join(",", PinNames355(v, f)), "os pinos depois do passo 2");
                    Equal("O fluxo espera esta tela depois que a de Reação 2 sair.", v.PlacesControl.Items[0].Detail, "o próximo passo não passou para o passo 3");
                    Equal("Depois de Reação 2", v.PlacesControl.Items[0].Title, "a escolha da linha não passou para o passo 3");
                    CheckLayout(v, "gravação depois de salvar o passo 2");
                    // Step 3, right after.
                    Equal("Reação 3", make(v, 6, new Rectangle(300, 150, 80, 50)), "o nome do passo 3");
                    Equal(2, v.SavedCount, "os salvos depois do passo 3");
                    f = Flow.Load(path);
                    Equal("Barra,Reação 2,Reação 3", LineNames355(f.Line()), "a linha depois do passo 3");
                    Equal("Reação 2,Reação 3", string.Join(",", PinNames355(v, f)), "os pinos depois do passo 3");
                    var pins = v.PinsForTests;
                    Assert(pins.Exists(x => x.Step == 2 && x.Ms == rec.Shots[rec.ShotAt(2500)].T) && pins.Exists(x => x.Step == 3),
                           "os pinos não têm os números dos passos onde eles foram cortados");
                    // Elsewhere: the main, with no order: a dot on the strip. Its number
                    // there would be 2: the next one no other reaction has.
                    ChoosePlace356(v, "");
                    Assert(!v.OnLine, "No principal não tirou da linha");
                    Equal("Reação 4", make(v, 9, new Rectangle(40, 180, 70, 40)), "o nome de uma reação no principal");
                    f = Flow.Load(path);
                    Assert(f.Reactions.Exists(x => x.Name == "Reação 4") && LineNames355(f.Line()) == "Barra,Reação 2,Reação 3",
                           "a reação no principal não entrou nele (ou mudou a linha): " + TreeText35(f));
                    Assert(v.PinsForTests.Exists(x => x.Step == 0), "a reação fora da linha não ganhou um pino sem número");
                    Equal(3, v.SavedCount, "os salvos depois da reação no principal");
                    v.Close();
                }
                // Through the app: the page says how many were saved.
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    GoTo(form, "fluxos");
                    MainForm.ShowViewerForTests = delegate(RecordingViewer v)
                    {
                        try
                        {
                            v.Show();
                            PumpFor(150);
                            Assert(v.OnLine, "aberta pela página no fim da linha, a gravação não ficou na linha");
                            make(v, 2, new Rectangle(160, 60, 90, 40));
                            make(v, 6, new Rectangle(300, 150, 80, 50));
                            return v.SavedReactionId;
                        }
                        finally { if (!v.IsDisposed) v.Close(); }
                    };
                    try { ((IPageHost)form).OpenRecording(path, null, RecordingViewer.LineTarget); }
                    finally { MainForm.ShowViewerForTests = null; }
                    var page = (FlowsPage)PageOf(form, "fluxos");
                    StringContains(page.MessageText, "2 reações salvas", "a página não disse que salvou duas");
                    Equal("Barra,Reação 2,Reação 3,Reação 5,Reação 6", LineNames355(Flow.Load(path).Line()), "a linha depois das duas pela página");
                    GoTo(form, "controle");
                    form.Hide();
                }
            }
            finally
            {
                MainForm.ShowViewerForTests = null;
                FreshFlows();
                FreshRecordingsDir();
                DeleteMacros("Principal PC");
                ResetFormState();
            }
        }

        // The end of a take opens the recording by itself: on the line's end.
        private static void TestTakeEndOnLine355()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            SaveMacro(ClientMacro("Enel-Portal", 3), "Enel-Portal");
            string path = LineFlowPath355("Recém gravado", delegate(Flow f)
            {
                var r = Reaction35("Barra do chefe", "switch");
                r.Next = new FlowNode { Kind = "watch" };
                f.Reactions.Add(r);
            });
            var rec = MakeRecordingAt(DateTime.Now.AddMinutes(-1), 3555);
            string opened = null;
            bool onLine = false;
            MainForm.ShowViewerForTests = delegate(RecordingViewer v) { opened = v.TargetNode; onLine = v.OnLine; return null; };
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    var takeType = typeof(MainForm).GetNestedType("RoundTake", Hidden);
                    var take = Activator.CreateInstance(takeType, form, 0, path, true);
                    typeof(MainForm).GetMethod("AfterTake", Hidden).Invoke(form, new object[] { take, rec, null });
                    PumpFor(60);
                    Assert(opened != null, "a gravação não abriu sozinha no fim da gravação");
                    Assert(onLine, "a gravação que acabou não abriu no fim da linha");
                    Equal(rec.Id, Flow.Load(path).Recording, "a gravação não ficou no fluxo");
                    GoTo(form, "controle");
                    form.Hide();
                }
            }
            finally
            {
                MainForm.ShowViewerForTests = null;
                FreshFlows();
                FreshRecordingsDir();
                DeleteMacros("Enel-Portal");
                ResetFormState();
            }
        }

        // The step names of the numbered pins, in their order on the strip.
        private static List<string> PinNames355(RecordingViewer v, Flow f)
        {
            var names = new List<string>();
            var line = f.Line();
            var pins = new List<RecordingViewer.StripPin>(v.PinsForTests);
            pins.Sort((x, y) => x.Ms.CompareTo(y.Ms));
            foreach (var p in pins)
                if (p.Step > 0) names.Add(line.Steps[p.Step - 1].Name);
            return names;
        }
    }
}
