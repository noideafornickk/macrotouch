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
    // 3.5.8: a flow started from its page ("Rodar fluxo"), followed on the
    // strip (the line of what it is doing), its result back on the page
    // (where it stopped, the marks on the map), and the Controle's card of
    // a slot that holds a flow.
    internal static partial class RegressionTests
    {
        private static void RunFixes358Tests()
        {
            Run("3.5.8 trilha: o que a pílula diz, estado por estado", TestTrackLine358);
            Run("3.5.8 trilha: como a rodada terminou (título, o que fez, o caminho, as marcas)", TestTrackResult358);
            Run("3.5.8 mapa: onde parou, o passo esperado, os feitos e as contagens; a frase do cabeçalho só inteira", TestMapMarks358);
            Run("3.5.8 página: Rodar, o ⋯, nada sobre os lados do Controle, as fotos da rodada no pé do mapa; a Biblioteca sem ▶", TestPageBar358);
            Run("3.5.8 pílula: a linha do fluxo, do tamanho das palavras, com um e dois lados, e depois de parar", TestStripLine358);
            Run("3.5.8 Controle: com um fluxo (Fluxo na linha embaixo do nome, Rodar fluxo, Ver no mapa, Testar); macro como antes; sem a câmera beta", TestControle358);
            Run("3.5.8 Rodar fluxo de verdade: a pílula segue o motor, o fim deixa o resumo, a janela volta na página com as marcas", TestRunFromPage358);
            Run("3.5.8 Rodar fluxo recusado: antes de sair da página, e depois (volta à página, com a reação no mapa)", TestRunRefused358);
            Run("3.5.8 Rodar fluxo no lado 2: roda no lado que o tem (não no escolhido), com a tecla dele, e a linha diz o lado", TestRunInSlot2_358);
            Run("3.5.8 Rodar fluxo: o jogo sai da frente (Pausado: por quê e o que fazer) e volta; a janela do jogo fecha (um problema, nunca \"você parou\")", TestRunPausedAndGone358);
            Run("3.5.8 Rodar fluxo sem a pílula: a reação que para, a página de volta na hora; pelo Controle não; o resultado segue o nome e sai na Lixeira", TestRunEndsOnPage358);
            Run("3.5.8 Rodar fluxo esperando o BlueStacks: a emergência (parado ou com o outro lado rodando), outro macro e Rodar de novo soltam o pedido da página; a recusa da resposta volta à página", TestPageAskWithBlueStacks358);
            Run("3.5.8 gravar depois de uma rodada: a gravação aposenta como a rodada terminou (a pílula e a volta à página)", TestRecordingRetires358);
            Run("3.5.8 a 125% (DPI simulado): a faixa da página, o mapa, a pílula e o Controle", TestAt125_358);
            Run("3.5.8 fotos: a página, o resumo, o Controle e a pílula (só com MT_FOTOS358)", TestPhotos358);
        }

        private const BindingFlags Any358 = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private static Reaction Step358(string name, string then)
        {
            var r = Reaction35(name, then);
            r.Act = "clicks";
            r.Clicks.Add(new ReactionClick { X = 300, Y = 200, DelayAfterMs = 100 });
            r.ClickRefW = 640;
            r.ClickRefH = 360;
            return r;
        }

        // The flow of the portals (as the person's): the main runs once, then
        // Passo 1 passes to "posicionamento 1" (it repeats), whose Passo 2
        // passes to "portal 2" (once), whose Passo 3 passes to "Portal 3"; a
        // "Carta" beside Passo 2 and another beside Passo 3 (extras).
        private static Flow PortalFlow358(string recordingId)
        {
            var f = new Flow { Name = "Meu fluxo 5", Main = "inicio.json", MainOnce = true, Recording = recordingId ?? "" };
            var p1 = Step358("Passo 1", "switch");
            p1.Next = new FlowNode { Kind = "macro", Macro = "posicionamento 1.json" };
            var p2 = Step358("Passo 2", "switch");
            p2.Next = new FlowNode { Kind = "macro", Macro = "portal 2.json", Once = true };
            var p3 = Step358("Passo 3", "switch");
            p3.Next = new FlowNode { Kind = "macro", Macro = "Portal 3.json", Once = true };
            p2.Next.Reactions.Add(p3);
            p2.Next.Reactions.Add(Step358("Carta", "continue"));
            p1.Next.Reactions.Add(p2);
            p1.Next.Reactions.Add(Step358("Carta", "continue"));
            f.Reactions.Add(p1);
            return f;
        }

        private static void SavePortalMacros358(string process)
        {
            foreach (var n in new[] { "inicio", "posicionamento 1", "portal 2", "Portal 3" })
                SaveMacro(process == null ? ClientMacro(n, 3) : ClientMacro(n, 3, process), n);
        }

        private static void DeletePortalMacros358() { DeleteMacros("inicio", "posicionamento 1", "portal 2", "Portal 3"); }

        // The run's reactions and boxes, as the player hands them to the track.
        private static FlowRunNode RunNode358(FlowNode n, string name)
        {
            return new FlowRunNode { Id = n.Id, Name = name, Watch = n.IsWatch, Once = n.Once, Steps = new List<Step> { new Step() } };
        }

        private static FlowRunReaction RunReaction358(Reaction r, FlowRunNode next, bool global)
        {
            return new FlowRunReaction { Id = r.Id, Name = r.Name, Then = r.Then, DoSay = "clicar em 1 ponto", Next = next, Everywhere = global };
        }

        private static void TestTrackLine358()
        {
            var flow = PortalFlow358("");
            var p1 = flow.Reactions[0];
            var pos = p1.Next;
            var p2 = pos.Reactions[0];
            var carta = pos.Reactions[1];
            var portal = p2.Next;
            var t = new FlowRunTrack(flow, "C:\\x\\Meu fluxo 5.json", "inicio", 2);
            int now = Environment.TickCount;
            int keep = FlowRunTrack.ActedShowMs;
            try
            {
                t.Stack(-1);
                Equal("Etapa 1 · inicio · roda uma vez e olha 1 tela", t.Line(now).ToString(), "o primeiro macro roda (uma vez)");
                Equal("eye", t.Line(now).Kind, "o ícone de quem olha telas");
                t.Stack(-2);
                Equal("Etapa 1 · inicio · terminou; olha 1 tela", t.Line(now).ToString(), "o primeiro macro terminou");
                Equal("eye", t.Line(now).Kind, "o ícone de esperando");
                var posRun = RunNode358(pos, "posicionamento 1");
                t.Acted(RunReaction358(p1, posRun, false), now);
                Equal("Passo 1 apareceu · clicou; vai para a etapa 2", t.Line(now).ToString(), "a reação agiu");
                Equal("ok", t.Line(now).Kind, "o ícone de uma reação que agiu");
                t.Node(posRun);
                t.Stack(-1);
                // Still within its seconds: what it did stays; past them, what runs now.
                Equal("Passo 1 apareceu · clicou; vai para a etapa 2", t.Line(now + 1000).ToString(), "a reação some antes do tempo");
                Equal("Etapa 2 · posicionamento 1 · olha 2 telas", t.Line(now + FlowRunTrack.ActedShowMs + 10).ToString(), "o macro que repete");
                int later = now + 60000;
                t.Acted(RunReaction358(carta, null, false), later);
                Equal("Carta apareceu · clicou; fica na etapa", t.Line(later).ToString(), "a reação que fica");
                var portalRun = RunNode358(portal, "portal 2");
                int later2 = later + 60000;
                t.Acted(RunReaction358(p2, portalRun, false), later2);
                t.Node(portalRun);
                t.Stack(-1);
                Equal("Etapa 3 · portal 2 · roda uma vez e olha 2 telas", t.Line(later2 + FlowRunTrack.ActedShowMs + 10).ToString(), "o macro que roda uma vez");
                t.Stack(-2);
                Equal("Etapa 3 · portal 2 · terminou; olha 2 telas", t.Line(later2 + FlowRunTrack.ActedShowMs + 10).ToString(), "esperando na etapa 3");
                // An answer that runs (a reaction's macro) keeps what acted on the line.
                t.Stack(0);
                Equal("Passo 2 apareceu · clicou; vai para a etapa 3", t.Line(later2 + 999999).ToString(), "a resposta de uma reação rodando");
                // One of any stage, and one in a wait.
                var t2 = new FlowRunTrack(flow, "f", "inicio", 2);
                t2.Stack(-2);
                t2.Acted(new FlowRunReaction { Id = "g", Name = "Desconectou", Then = "continue", DoSay = "nada", Everywhere = true }, now);
                Equal("Desconectou apareceu · segue de onde estava", t2.Line(now).ToString(), "uma de qualquer etapa");
                var watch = new FlowNode { Kind = "watch" };
                var watchRun = new FlowRunNode { Id = watch.Id, Name = "Espera a próxima reação", Watch = true };
                t2.Node(watchRun);
                Equal(-2, t2.Top, "numa espera nada roda");
                Equal("Esperando uma tela", t2.Line(now + 99999).ToString(), "numa espera");
                // Recovery (the Vigia of 3.5.7): its box says so, with the tries.
                var rec = new FlowRunNode { Id = "rec", Name = "Espera a próxima reação", Watch = true, Recovery = true };
                t2.Node(rec);
                Equal("Recuperando · tentativa 1 de 2", t2.Line(now + 99999).ToString(), "recuperando");
                Equal("redo", t2.Line(now + 99999).Kind, "o ícone de recuperando");
                // Several clicks, a macro, going back, starting over, stopping.
                var t3 = new FlowRunTrack(flow, "f", "inicio", 2);
                t3.Acted(new FlowRunReaction { Id = "a", Name = "A", Then = "back", DoSay = "clicar em 3 pontos" }, now);
                Equal("A apareceu · clicou em 3 pontos; volta à etapa 1", t3.Line(now).ToString(), "três cliques e volta");
                t3.Acted(new FlowRunReaction { Id = "b", Name = "B", Then = "stop", DoSay = "rodar Luta" }, now);
                Equal("B apareceu · rodou Luta; o fluxo termina", t3.Line(now).ToString(), "um macro e termina");
                t3.Acted(new FlowRunReaction { Id = "c", Name = "C", Then = "switch", DoSay = "nada", Next = new FlowRunNode { Id = "w", Watch = true } }, now);
                Equal("C apareceu · espera a próxima tela", t3.Line(now).ToString(), "sem clique, para uma espera");
                t3.Acted(new FlowRunReaction { Id = "d", Name = "D", Then = "restart", DoSay = "nada" }, now);
                Equal("D apareceu · recomeça a etapa", t3.Line(now).ToString(), "recomeça");
            }
            finally { FlowRunTrack.ActedShowMs = keep; }
        }

        private static void TestTrackResult358()
        {
            var flow = PortalFlow358("");
            var p1 = flow.Reactions[0];
            var pos = p1.Next;
            var p2 = pos.Reactions[0];
            var carta = pos.Reactions[1];
            var portal = p2.Next;
            var p3 = portal.Reactions[0];
            int now = Environment.TickCount;
            Func<FlowRunTrack> toPassoThree = delegate
            {
                var t = new FlowRunTrack(flow, "C:\\x\\Meu fluxo 5.json", "inicio", 2);
                t.Stack(-1);
                t.Stack(-2);
                var posRun = RunNode358(pos, "posicionamento 1");
                t.Acted(RunReaction358(p1, posRun, false), now);
                t.Node(posRun);
                t.Stack(-1);
                t.Acted(RunReaction358(carta, null, false), now);
                var portalRun = RunNode358(portal, "portal 2");
                t.Acted(RunReaction358(p2, portalRun, false), now);
                t.Node(portalRun);
                t.Stack(-2);
                return t;
            };
            var r = toPassoThree().Finish("Parado", "", new TimeSpan(0, 3, 41), true);
            Equal("Você parou em portal 2, após 3 min 41 s. Os números contam as respostas.", r.Said, "o fim de quem parou esperando");
            Equal("Você parou em portal 2 · 3 min 41 s", r.SaidBriefly, "o fim, curto");
            Equal("Você parou em portal 2", LineSaid358(r), "a pílula depois de parar");
            Assert(!r.Problem, "parado pela pessoa contou como problema");
            Equal(portal.Id, r.StopBox, "a etapa onde parou");
            Equal(p3.Id, r.NextStepId, "a reação que ele esperava");
            Equal(p1.Id + "," + p2.Id, string.Join(",", r.DoneIds.ToArray()), "as reações do caminho que agiram");
            Equal(1, r.CountOf(carta.Id), "quantas vezes a Carta agiu");
            Equal(0, r.CountOf(p3.Id), "o passo 3 não agiu");
            // A problem: said as the run said it, with where it was.
            var bad = toPassoThree().Finish("Parado: botão não encontrado", "Passo 3, passo 2: o botão sumiu.", new TimeSpan(0, 5, 0), false);
            Assert(bad.Problem, "um problema não contou como problema");
            Equal("O fluxo parou sozinho em portal 2, após 5 min. Botão não encontrado. Passo 3, passo 2: o botão sumiu.", bad.Said, "um problema");
            Equal("Botão não encontrado · parou em portal 2", LineSaid358(bad), "a pílula de um problema");
            // A reaction that ends the flow is an end, not a problem.
            var t2 = new FlowRunTrack(flow, "f", "inicio", 2);
            t2.Stack(-1);
            t2.Acted(new FlowRunReaction { Id = "fim", Name = "Fim", Then = "stop", DoSay = "nada" }, now);
            var end = t2.Finish("Fluxo parado: Fim", "", TimeSpan.FromSeconds(30), false);
            Equal("Fim terminou o fluxo, após 30 s. Os números contam as respostas.", end.Said, "o fim por uma reação");
            Equal("Fim terminou o fluxo", LineSaid358(end), "a pílula do fim por uma reação");
            Assert(!end.Problem, "o fim por uma reação contou como problema");
            // The time is over: an end too.
            var t3 = new FlowRunTrack(flow, "f", "inicio", 2);
            t3.Stack(-1);
            var time = t3.Finish("Concluído: 60 min", "", TimeSpan.FromMinutes(60), false);
            Equal("O tempo acabou em inicio, após 1 h.", time.Said, "o fim pelo tempo");
            Equal("O tempo acabou · em inicio", LineSaid358(time), "a pílula do fim pelo tempo");
            Assert(!time.Problem, "o fim pelo tempo contou como problema");
            // Stopped in the countdown: before anything.
            var t4 = new FlowRunTrack(flow, "f", "inicio", 2);
            var early = t4.Finish("Parado", "", TimeSpan.Zero, true);
            Equal("Você parou antes de começar.", early.Said, "parado na contagem");
            Equal(p1.Id, early.NextStepId, "a reação que quem não começou esperaria");
            // Stopped while the stage's macro ran.
            var t5 = new FlowRunTrack(flow, "f", "inicio", 2);
            t5.Stack(-1);
            Equal("Você parou em inicio, após 4 s.", t5.Finish("Parado", "", TimeSpan.FromSeconds(4), true).Said, "parado com o primeiro macro rodando");
            // Off the line (a box no step leads to): no next step.
            var t6 = new FlowRunTrack(flow, "f", "inicio", 2);
            t6.Stack(-1);
            t6.Node(new FlowRunNode { Id = "fora", Name = "Outro", Steps = new List<Step> { new Step() } });
            var off = t6.Finish("Parado", "", TimeSpan.FromSeconds(9), true);
            Equal("Você parou em Outro, após 9 s.", off.Said, "fora da linha");
            Equal("", off.NextStepId, "fora da linha não há reação esperada");
        }

        // What the strip's line says of a run that ended.
        private static string LineSaid358(FlowRunResult r) { return new FlowLineText("", r.LineBold, r.LineRest).ToString(); }

        private static void TestMapMarks358()
        {
            using (var host = new QuietForm { Opacity = 0, ShowInTaskbar = false, ClientSize = new Size(900, 520) })
            {
                var map = new FlowMap { Dock = DockStyle.Fill, MainName = "inicio", MainSub = "primeiro macro · 3 passos", MainLoop = "roda 1 vez e espera" };
                var node = new MapNode { Id = "n1", Name = "posicionamento 1", Sub = "macro · 3 passos", Loop = "repete até sair" };
                var r1 = new MapRow { Id = "r1", Number = 1, Name = "Passo 1", Act = "1 clique", Then = "", Node = "", Next = node, Step = 1 };
                var r2 = new MapRow { Id = "r2", Number = 1, Name = "Passo 2", Act = "1 clique", Then = "nada (segue o posicionamento 1)", Node = "n1", Step = 2 };
                var r3 = new MapRow { Id = "r3", Number = 2, Name = "Carta", Act = "1 clique", Then = "nada (segue o posicionamento 1)", Node = "n1" };
                map.Rows = new List<MapRow> { r1, r2, r3 };
                host.Controls.Add(map);
                host.Show();
                PumpFor(60);
                Func<Bitmap> paint = delegate
                {
                    var bmp = new Bitmap(map.Width, map.Height);
                    map.DrawToBitmap(bmp, new Rectangle(0, 0, map.Width, map.Height));
                    return bmp;
                };
                using (paint()) { }
                Equal(null, map.StoppedDrawn, "sem rodada, o mapa marcou onde parou");
                Equal("", map.RunMarkOf("r1"), "sem rodada, o mapa marcou o passo 1");
                r1.RunDone = true;
                r2.RunNext = true;
                r3.RunCount = 2;
                node.RunStop = true;
                using (paint()) { }
                Equal("n1", map.StoppedDrawn, "o mapa não marcou a caixa onde parou");
                Equal("done", map.RunMarkOf("r1"), "o passo feito");
                Equal("next", map.RunMarkOf("r2"), "o passo esperado");
                Equal("agiu 2×", map.RunMarkOf("r3"), "a contagem da extra");
                node.RunStop = false;
                map.MainRunStop = true;
                using (paint()) { }
                Equal("", map.StoppedDrawn, "o mapa não marcou o principal como onde parou");
                // The heading's sentence: whole past what the page reserves, or not at all.
                map.HeadReserve = 0;
                using (paint()) { }
                Assert(map.HeadSentenceDrawn, "sem nada no cabeçalho, a frase não apareceu");
                map.HeadReserve = map.LogicalToDeviceUnits(420);
                using (paint()) { }
                Assert(!map.HeadSentenceDrawn, "a frase apareceu sem caber inteira depois da gravação");
                // 3.6: the standing map keeps two of the marks: where it
                // stopped and how many times each one answered.
                map.Overview = true;
                using (paint()) { }
                Equal("", map.StoppedDrawn, "o mapa em pé não marcou a primeira etapa como onde parou");
                map.MainRunStop = false;
                node.RunStop = true;
                using (paint()) { }
                Equal("n1", map.StoppedDrawn, "o mapa em pé não marcou a etapa onde parou");
                Equal("2×", map.RunMarkOf("r3"), "o mapa em pé não contou as respostas");
                node.RunStop = false;
                r3.RunCount = 0;
                using (paint()) { }
                Equal(null, map.StoppedDrawn, "sem rodada, o mapa em pé marcou onde parou");
                Equal("", map.RunMarkOf("r3"), "sem rodada, o mapa em pé contou respostas");
            }
        }

        // ---- the page ----

        private static string PortalFlowPath358(out Flow flow, bool recording)
        {
            FreshFlows();
            FreshRecordingsDir();
            SavePortalMacros358(null);
            string recId = recording ? MakeRecordingAt(DateTime.Now.AddMinutes(-10), 358).Id : "";
            flow = PortalFlow358(recId);
            return FlowLibrary.Save(flow, "Meu fluxo 5");
        }

        // 3.5.15: whether anything visible on the page says the flow is in a
        // slot ("na vaga"; 3.6: "no lado 1"): a flow on Fluxos runs on its own.
        private static bool SaysInSlot358(Control root)
        {
            foreach (Control c in root.Controls)
            {
                if (!OwnVisibleState(c)) continue;
                string said = ((c.Text ?? "") + " " + (c.AccessibleName ?? "")).ToLowerInvariant();
                if (said.Contains("na vaga") || said.Contains("no lado") || SaysInSlot358(c)) return true;
            }
            return false;
        }

        private static void PutFlowInSlot358(MainForm form, string path)
        {
            GoTo(form, "controle");
            var args = new object[] { path, null };
            var mi = typeof(MainForm).GetMethod("LoadFlowIntoSelected", Any358);
            Assert(mi != null, "LoadFlowIntoSelected sumiu");
            Assert((bool)mi.Invoke(form, args), "o fluxo não entrou na vaga: " + args[1]);
        }

        private static void TestPageBar358()
        {
            ResetFormState();
            Flow flow;
            string path = PortalFlowPath358(out flow, true);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var run = page.RunButton;
                    Assert(OwnVisibleState(run) && run.Enabled, "Rodar fluxo não está à vista e ativo");
                    Equal("Rodar", run.Caption, "o botão de rodar");
                    Equal(ButtonRole.Accent, run.Role, "Rodar fluxo não é o botão de destaque");
                    Equal(Icons.Play, run.Icon, "o ícone de Rodar fluxo");
                    CheckRunKey3515(form, page, "Rodar fluxo");
                    Assert(!SaysInSlot358(page), "fora da vaga, a página disse que o fluxo está na vaga");
                    // Independent execution has no visible put-in-slot menu.
                    // Export/trash remain real, named icon actions.
                    // 3.5.15: Exportar and Lixeira under the flow's ⋯ (named, enabled).
                    Assert(typeof(FlowsPage).GetField("_flowOptions", Any358) == null, "o menu antigo ainda compete com o fluxo independente");
                    CallHidden(page, "OpenFlowMenu"); PumpFor(20);
                    string flowMenu = MenuText3515(page.MenuShown);
                    page.MenuShown.Close();
                    Assert(flowMenu.Contains("export=Exportar…") && flowMenu.Contains("trash=Mandar para a Lixeira…") && !flowMenu.Contains("(off)"), "Exportar/Lixeira não ficaram acessíveis no ⋯: " + flowMenu);
                    // The map's heading: this main runs once.
                    Equal("a etapa 1 roda uma vez · a primeira reação elegível tem prioridade", page.MapControl.HeadText,
                          "o alto do mapa disse que o principal de uma vez roda em ciclos");
                    using (var cycling = new FlowMap())
                        StringContains(cycling.HeadText, "a etapa 1 se repete", "o alto do mapa de um principal em ciclo");
                    // The Biblioteca's Usar no Controle runs nothing either.
                    var useMacro = PageField<IconButton>(PageOf(form, "biblioteca"), "_use");
                    Assert(useMacro.Icon != Icons.Play, "o Usar no Controle da Biblioteca continuou com o ícone de rodar");
                    var rehearse = PageField<IconButton>(page, "_rehearse");
                    Assert(run.Left > rehearse.Right && run.Top == rehearse.Top, "Rodar fluxo não ficou à direita do Testar, na mesma linha");
                    // 3.6: the round's photos: at the map's foot, beside undo and redo, clear of the zoom.
                    var map = page.MapControl;
                    var chip = PageField<Control>(page, "_recButton");
                    var tools = PageField<Control>(page, "_tools");
                    Action<bool> checkRecording = delegate(bool hasRecording)
                    {
                        // Its words give way to the zoom; the button itself never leaves.
                        var action = PageField<Control>(page, hasRecording ? "_recButton" : "_record");
                        Assert(OwnVisibleState(tools) && OwnVisibleState(action) && action.Parent == tools && tools.Parent == map, "as fotos da rodada saíram do pé do mapa");
                        Assert(action.Left >= 0 && action.Top >= 0 && action.Right <= tools.Width && action.Bottom <= tools.Height,
                               "o botão das fotos saiu do grupo dele: " + action.Bounds + " em " + tools.Size);
                        Assert(tools.Left >= 0 && tools.Bottom <= map.Height && tools.Top >= map.Height - map.LogicalToDeviceUnits(FlowMap.FootRoom),
                               "o grupo das fotos saiu do pé do mapa: " + tools.Bounds + " em " + map.Size);
                        Assert(tools.Right < map.ZoomGroup.Left, "as fotos ficaram por cima do zoom: " + tools.Bounds + " e o zoom " + map.ZoomGroup);
                        // A narrow map must not make the photos inaccessible:
                        // the flow's settings retain their full, explicit actions.
                        ShowPaneTab3515(page, 0);
                        Assert(PageField<ScrollHost>(page, "_runBody").Visible && PageField<IconButton>(page, "_paneRecord").Visible,
                               "os Ajustes perderam Fotografar uma rodada");
                        Equal(hasRecording, PageField<IconButton>(page, "_paneOpen").Visible, "os Ajustes perderam/confundiram Abrir as fotos");
                        ShowPaneTab3515(page, 1);
                    };
                    checkRecording(true);
                    CheckPage35(form, page, "página com Rodar fluxo");
                    // Legacy saved-slot compatibility is not visible execution
                    // UI anymore; it must not restore a slot badge on Fluxos.
                    PutFlowInSlot358(form, path);
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    Assert(!SaysInSlot358(page), "a compatibilidade da vaga reintroduziu o selo antigo em Fluxos");
                    var s = FormField<Settings>(form, "_settings");
                    CheckRunKey3515(form, page, "na vaga, Rodar fluxo");
                    CheckPage35(form, page, "página com o fluxo na vaga");
                    // The narrowest window: Rodar fluxo whole, the recording clear of the zoom.
                    var size = form.Size;
                    form.Size = form.MinimumSize;
                    PumpFor(60);
                    CheckPage35(form, page, "página com o fluxo na vaga, janela na largura mínima");
                    checkRecording(true);
                    Assert(OwnVisibleState(run) && run.Right <= run.Parent.ClientSize.Width && run.Left > rehearse.Right,
                           "na largura mínima, Rodar fluxo saiu da faixa ou encostou no Testar: " + run.Bounds);
                    Assert(!run.Bounds.IntersectsWith(PageField<Control>(page, "_title").Bounds), "na largura mínima, Rodar fluxo passou por cima do nome");
                    form.Size = size;
                    PumpFor(40);
                    // No photos: Fotografar uma rodada takes their place at the map's foot.
                    var noRec = PortalFlow358("");
                    noRec.Name = "Sem fotos da rodada";
                    string other = FlowLibrary.Save(noRec, "Sem fotos da rodada");
                    page.OpenOn(other, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    checkRecording(false);
                    Assert(!OwnVisibleState(chip), "sem fotos da rodada, o botão de abri-las ficou no mapa");
                    CheckPage35(form, page, "página sem gravação");
                    // No main macro yet: Rodar is there, says what is missing (and where), and runs nothing until one is chosen.
                    string noMain = FlowLibrary.Save(new Flow { Name = "Sem principal" }, "Sem principal");
                    page.OpenOn(noMain, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    Assert(OwnVisibleState(run) && run.Enabled, "sem o primeiro macro, Rodar fluxo sumiu ou não responde");
                    ClickControl(run);
                    PumpFor(40);
                    Equal("Falta o macro que roda primeiro.", page.MessageText, "sem o primeiro macro, Rodar fluxo não disse o que falta");
                    Assert(page.CulpritShown, "sem o primeiro macro, a recusa não leva ao lugar dele no mapa");
                    Equal("fluxos", FormField<string>(form, "_page"), "sem o primeiro macro, Rodar fluxo saiu da página");
                    Equal(0, (int)typeof(MainForm).GetProperty("RunningCount", Any358).GetValue(form, null), "sem o primeiro macro, Rodar fluxo rodou algo");
                });
            }
            finally { FreshFlows(); FreshRecordingsDir(); DeletePortalMacros358(); }
        }

        // ---- the strip ----

        private static FlowStripLine StripLine358(MainForm form, int i) { return FormField<FlowStripLine>(form, i == 0 ? "flowLine1" : "flowLine2"); }

        private static void SetSlot358(object slot, string field, object value)
        {
            var fi = slot.GetType().GetField(field);
            Assert(fi != null, "campo da vaga sumiu: " + field);
            fi.SetValue(slot, value);
        }

        private static void TestStripLine358()
        {
            ResetFormState();
            Flow flow;
            string path = PortalFlowPath358(out flow, false);
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(120);
                    PutFlowInSlot358(form, path);
                    var slot = Slot(form, 0);
                    var track = new FlowRunTrack(flow, path, "inicio", 2);
                    track.Stack(-1);
                    track.Stack(-2);
                    SetSlot358(slot, "Track", track);
                    SetSlot358(slot, "State", PlayerState.Running);
                    SetRunning(form, 0, true);
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    Unseen358(form);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    PumpFor(60);
                    var pnl = FormField<Control>(form, "pnlCompact");
                    var line = StripLine358(form, 0);
                    Assert(OwnVisibleState(line), "a pílula não mostrou a linha do fluxo");
                    Equal("Etapa 1 · inicio · terminou; olha 1 tela", line.Value.ToString(), "a linha da pílula");
                    Equal(0, line.SlotNumber, "com uma vaga, a linha disse o número da vaga");
                    // 3.5.9: one line, and the strip's own width while it fits.
                    Assert(line.OneLineAt(line.Width), "a linha da pílula não ficou numa linha só: " + line.Value);
                    Equal(form.LogicalToDeviceUnits(290), form.ClientSize.Width, "a pílula alargou sem a linha precisar");
                    Assert(line.Bottom <= form.ClientSize.Height, "a linha passou do fim da pílula: " + line.Bounds + " em " + form.ClientSize);
                    var main = FormField<TextLabel>(form, "lblCompactMain");
                    Equal("Meu fluxo 5", main.Text, "a pílula não disse o nome do fluxo");
                    CheckLayout(pnl, "pílula com a linha do fluxo");
                    // Before it starts (the countdown): the row says when, the line what to do.
                    var counting = new FlowRunTrack(flow, path, "inicio", 2);
                    SetSlot358(slot, "Track", counting);
                    SetSlot358(slot, "State", PlayerState.Countdown);
                    SetSlot358(slot, "Status", "Começa em 3...");
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    PumpFor(60);
                    Equal("Começa em 3 s", main.Text, "a contagem");
                    Equal("Clique no jogo e solte o mouse", line.Value.ToString(), "a linha da contagem");
                    Equal(Icons.Close, FormField<IconButton>(form, "btnCompactStop").Icon, "na contagem, o botão não cancela");
                    Assert(!OwnVisibleState(FormField<Control>(form, "btnCompactExpand")), "na contagem, a volta à janela ficou ao lado de cancelar");
                    CheckLayout(pnl, "pílula na contagem");
                    SetSlot358(slot, "Track", track);
                    SetSlot358(slot, "State", PlayerState.Running);
                    // A long name: the words wrap and the strip grows; nothing cut.
                    int before = form.ClientSize.Height;
                    var longOne = new FlowRunReaction { Id = "x", Name = "Recompensa rara que só aparece no fim da partida do chefe final", Then = "continue", DoSay = "clicar em 2 pontos" };
                    track.Acted(longOne, Environment.TickCount);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    PumpFor(60);
                    Assert(form.ClientSize.Height > before, "com o nome comprido, a pílula não cresceu: " + before + " → " + form.ClientSize.Height);
                    StringContains(line.Value.Bold, "Recompensa rara que só aparece no fim da partida do chefe final apareceu", "a linha cortou o nome");
                    CheckLayout(pnl, "pílula com um nome comprido");
                    // A plain macro's run: no line, the strip as it was.
                    SetSlot358(slot, "Track", null);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    PumpFor(60);
                    Assert(!OwnVisibleState(line), "sem fluxo, a pílula ficou com a linha");
                    Equal(form.LogicalToDeviceUnits(290), form.ClientSize.Width, "sem fluxo, a pílula não voltou à largura de sempre");
                    Equal(form.LogicalToDeviceUnits(44), form.ClientSize.Height, "sem fluxo, a pílula não voltou à altura de sempre");
                    // After it stops: the line says how it ended, the button runs it again.
                    SetSlot358(slot, "Track", track);
                    SetRunning(form, 0, false);
                    SetSlot358(slot, "State", PlayerState.Idle);
                    var res = track.Finish("Parado", "", new TimeSpan(0, 3, 41), true);
                    SetSlot358(slot, "LastResult", res);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    PumpFor(60);
                    Assert(OwnVisibleState(line), "depois de parar, a pílula não disse como terminou");
                    Equal(LineSaid358(res), line.Value.ToString(), "a linha depois de parar");
                    Equal(Icons.Play, FormField<IconButton>(form, "btnCompactStop").Icon, "depois de parar, o botão não roda de novo");
                    Equal("Meu fluxo 5", main.Text, "depois de parar, a pílula não disse o fluxo");
                    CheckLayout(pnl, "pílula depois de parar");
                    // A refused start: its line; while a recording has the strip, it waits.
                    SetSlot358(slot, "LastResult", null);
                    SetSlot358(slot, "RefusedWhy", "Fluxo de outro modo");
                    SetSlot358(slot, "RefusedDetail", "Troque em \"Modo\".");
                    SetSlot358(slot, "Status", "Fluxo de outro modo");
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    PumpFor(40);
                    Assert(OwnVisibleState(line) && line.Value.Kind == "alert", "a sonda: a pílula não mostrou a recusa: " + line.Value);
                    var recordingNow = typeof(MainForm).GetField("_recording", Any358);
                    recordingNow.SetValue(form, true);
                    try
                    {
                        InvokeForm(form, "UpdateCompact", new Type[0]);
                        PumpFor(40);
                        Assert(line.Value.Kind != "alert", "gravando, a pílula mostrou a recusa de antes debaixo da gravação: " + line.Value);
                    }
                    finally { recordingNow.SetValue(form, false); }
                    SetSlot358(slot, "RefusedWhy", "");
                    SetSlot358(slot, "LastResult", res);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    PumpFor(40);
                    // Two slots: the line says whose it is.
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    SetSlot358(Slot(form, 1), "Used", true);
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    Unseen358(form);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    PumpFor(60);
                    if ((bool)typeof(MainForm).GetProperty("TwoSlots", Any358).GetValue(form, null))
                    {
                        Equal(1, line.SlotNumber, "com duas vagas, a linha não disse que é da vaga 1");
                        Assert(line.Top >= form.LogicalToDeviceUnits(66), "com duas vagas, a linha ficou por cima da segunda vaga: " + line.Bounds);
                        CheckLayout(pnl, "pílula com duas vagas");
                    }
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    SetSlot358(slot, "Track", null);
                    SetSlot358(slot, "LastResult", null);
                    form.Hide();
                }
            }
            finally { FreshFlows(); DeletePortalMacros358(); }
        }

        // ---- the Controle ----

        private static void TestControle358()
        {
            ResetFormState();
            Flow flow;
            string path = PortalFlowPath358(out flow, false);
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(120);
                    // A macro first: as before.
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, MacroLibrary.PathFor("inicio"));
                    InvokeForm(form, "RefreshAll", new Type[0]);
                    PumpFor(40);
                    var play = FormField<IconButton>(form, "btnPlay");
                    var steps = FormField<IconButton>(form, "btnEditSteps");
                    var rec = FormField<IconButton>(form, "btnRecord");
                    var sub = FormField<SubLine>(form, "lblSub");
                    Equal("Rodar", play.Caption, "um macro: o botão de rodar");
                    Equal("Editar passos", steps.Caption, "um macro: o bloco de passos");
                    Equal("Gravar de novo", rec.Caption, "um macro: o bloco de gravar de novo");
                    Equal("Tela do PC · Jogo de teste", sub.FullText, "um macro: a linha embaixo do nome (sem Fluxo)");
                    Assert(!OwnVisibleState(FormField<Control>(form, "btnCamera")), "a câmera beta apareceu nesta versão");
                    // The flow.
                    PutFlowInSlot358(form, path);
                    InvokeForm(form, "RefreshAll", new Type[0]);
                    PumpFor(40);
                    Equal("Rodar fluxo", play.Caption, "um fluxo: o botão de rodar");
                    // 3.6: no badge: the line under the name starts with Fluxo, and the glance says where it starts.
                    Equal("Fluxo · Tela do PC · Jogo de teste · 4 etapas, 5 reações", sub.FullText, "um fluxo: a linha embaixo do nome");
                    var glance = FormField<StepsGlance>(form, "glance");
                    Equal("Começa por inicio", glance.HeadWords, "o cartão não disse por onde o fluxo começa");
                    Equal("Ele roda uma vez; depois o fluxo olha a tela e decide.", glance.BodyWords, "o Controle disse que o primeiro macro, de uma vez, roda em ciclo");
                    Equal("Ver no mapa", steps.Caption, "um fluxo: o bloco dos passos");
                    Equal(Icons.Map, steps.Icon, "o ícone de Ver no mapa");
                    Equal("Testar", rec.Caption, "um fluxo: o bloco de gravar de novo");
                    Equal(Icons.Flask, rec.Icon, "o ícone de Testar");
                    Equal(ButtonRole.Neutral, rec.Role, "Testar ficou com a cor de gravar");
                    Equal("", rec.Hint, "Testar mostrou a tecla de gravar");
                    CheckLayout(form, "Controle com um fluxo");
                    // Testar: who plays, chosen in its menu; then the sheet of this flow, on that way (answered: not now).
                    foreach (bool mainPlays in new[] { false, true })
                    {
                        string sheetAsked = null;
                        bool? sheetMain = null;
                        MainForm.SheetForTests = delegate(RoundSheet sheet) { sheetAsked = sheet.Text; sheetMain = sheet.MainChosen; return 0; };
                        try
                        {
                            using (CloseModals358(form))
                            {
                                ClickControl(rec);
                                PumpFor(40);
                                ChooseInMenu3515(FormField<ContextMenuStrip>(form, "_fullMenu"), mainPlays ? "play" : "watch", "Testar, no Controle");
                                PumpFor(40);
                            }
                        }
                        finally { MainForm.SheetForTests = null; }
                        Equal("Testar no jogo · Meu fluxo 5", sheetAsked, "Testar não abriu a folha deste fluxo");
                        Equal((bool?)mainPlays, sheetMain, "a folha do teste não abriu do jeito escolhido no menu");
                    }
                    // Ver no mapa: the page, on this flow.
                    using (CloseModals358(form)) { ClickControl(steps); PumpFor(80); }
                    Equal("fluxos", FormField<string>(form, "_page"), "Ver no mapa não abriu a página Fluxos");
                    var page = (FlowsPage)PageOf(form, "fluxos");
                    Equal(path, PageField<string>(page, "_flowPath"), "Ver no mapa abriu outro fluxo");
                    GoTo(form, "controle");
                    form.Hide();
                }
            }
            finally { FreshFlows(); DeletePortalMacros358(); }
        }

        // A modal window opened where none is expected is closed (the test then
        // fails on what it checks next) instead of waiting for the runner's limit.
        private static System.Windows.Forms.Timer CloseModals358(Form owner)
        {
            var t = new System.Windows.Forms.Timer { Interval = 300 };
            t.Tick += delegate
            {
                var open = new List<Form>();
                foreach (Form f in Application.OpenForms) open.Add(f);
                foreach (var f in open) if (f != owner && f.Modal) f.Close();
            };
            t.Start();
            return t;
        }

        private static void TestRecordingRetires358()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            Flow flow;
            string path = PortalFlowPath358(out flow, false);
            string seedPath = SaveMacro(StepsMacro("Gravar 358", "desktop"), "gravar-358");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, seedPath);
                    InvokeForm(form, "SwitchMacroMode", new[] { typeof(string) }, "desktop");
                    // How a flow's last run ended, on the strip (as after a stop there).
                    var track = new FlowRunTrack(flow, path, "inicio", 2);
                    track.Stack(-1);
                    track.Stack(-2);
                    var slot = Slot(form, 0);
                    SetSlot358(slot, "LastResult", track.Finish("Parado", "", new TimeSpan(0, 1, 0), true));
                    typeof(MainForm).GetField("_resultPending", Any358).SetValue(form, true);
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    Unseen358(form);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    PumpFor(40);
                    var line = StripLine358(form, 0);
                    Assert(OwnVisibleState(line), "a sonda: a pílula não mostrou como o fluxo terminou");
                    // A recording starts: the last run's ending retires (and its page's way back).
                    InvokeForm(form, "StartRecording", new Type[0]);
                    Unseen358(form);
                    Assert(FormField<bool>(form, "_recording"), "a gravação não começou");
                    PumpFor(40);
                    Assert(slot.GetType().GetField("LastResult").GetValue(slot) == null, "a gravação não aposentou como a rodada terminou");
                    Assert(!form.ResultPendingForTests, "gravando, a volta à janela ainda abriria a página da rodada");
                    Assert(line.Value.Bold.IndexOf("Você parou", StringComparison.Ordinal) < 0, "gravando, a pílula mostrou como a rodada de antes terminou: " + line.Value);
                    // Stopped with two clicks recorded (the name question: kept as it is).
                    var recorder = typeof(MainForm).GetField("_recorder", Hidden).GetValue(form);
                    var rt = recorder.GetType();
                    var captureType = rt.GetNestedType("Capture", BindingFlags.NonPublic);
                    var captures = (System.Collections.IList)rt.GetField("_captures", Hidden).GetValue(recorder);
                    for (int i = 0; i < 2; i++)
                        captures.Add(NewCapture(captureType, 500 + 60 * i, 400, 500 + 60 * i, 400, 100 + 800 * i, 160 + 800 * i));
                    Answering("Depois", delegate { InvokeForm(form, "StopRecording", new Type[0]); });
                    Unseen358(form);
                    PumpFor(40);
                    Assert(!FormField<bool>(form, "_recording"), "a gravação não parou");
                    Assert(!OwnVisibleState(line), "depois da gravação, a pílula voltou a dizer como a rodada de antes terminou");
                    if (FormField<bool>(form, "_compact")) InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Hide();
                }
            }
            finally { FreshFlows(); DeletePortalMacros358(); DeleteMacros("gravar-358"); ResetFormState(); }
        }

        private static void TestAt125_358()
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
                TestPageBar358();
                TestMapMarks358();
                TestStripLine358();
                TestControle358();
            }
            finally
            {
                dpi.SetValue(null, oldDpi);
                init.SetValue(null, oldInit);
            }
        }

        // ---- a real run ----

        // A step with its own picture (to be shown in the scripted game) and one click.
        private static Reaction StepImg358(string name, string then, int seed)
        {
            var r = new Reaction { Name = name, Then = then, Act = "clicks" };
            r.Images.Add(new ReactionImage { Png = Sticker(40, 30, seed).ToPngBase64(), X = 300, Y = 150, W = 40, H = 30, RefW = 640, RefH = 360 });
            r.Clicks.Add(new ReactionClick { X = 320, Y = 165, DelayAfterMs = 80 });
            r.ClickRefW = 640;
            r.ClickRefH = 360;
            return r;
        }

        private static Flow LiveFlow358(string posMacro)
        {
            var f = new Flow { Name = "Fluxo ao vivo", Main = "inicio.json", MainOnce = true };
            var p1 = StepImg358("Passo 1", "switch", 3581);
            p1.Next = new FlowNode { Kind = "macro", Macro = posMacro };
            var p2 = StepImg358("Passo 2", "switch", 3582);
            p2.Next = new FlowNode { Kind = "macro", Macro = "portal 2.json", Once = true };
            p1.Next.Reactions.Add(p2);
            p1.Next.Reactions.Add(StepImg358("Carta", "continue", 3583));
            f.Reactions.Add(p1);
            return f;
        }

        // The game stood in for (a window of this process, as the app is), the
        // input counted and never sent; `run` gets the form, the game and the view.
        private static void WithLiveGame358(bool compact, Action<MainForm, QuietForm, ScriptedView> run)
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            MacroLibrary.Ensure();
            var chord = Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT;
            var s = new Settings
            {
                RecordKey = new Hotkey(chord, Keys.F10), PlayKey = new Hotkey(chord, Keys.F11), PlayKey2 = new Hotkey(chord, Keys.F12),
                CountdownSec = 0, CompactOnPlay = compact, Target = "desktop"
            };
            Assert(s.Save(), "settings não salvou: " + Settings.LastSaveError);
            string exe;
            using (var me = Process.GetCurrentProcess()) exe = me.MainModule.FileName;
            string proc = Path.GetFileName(exe).ToLowerInvariant();
            foreach (var n in new[] { "inicio", "posicionamento 1", "portal 2" })
            {
                var m = ClientMacro(n, 3, proc);
                m.AppExe = exe;
                SaveMacro(m, n);
            }
            var view = new ScriptedView(Backdrop(640, 360, 358));
            var cursor = Point.Empty;
            IntPtr gameWindow = IntPtr.Zero, front = IntPtr.Zero;
            MainForm.GameViewForTests = delegate { return view; };
            DesktopInput.SendForTests = delegate(uint flags, int dx, int dy)
            {
                if ((flags & Native.MOUSEEVENTF_ABSOLUTE) != 0)
                {
                    var vs = SystemInformation.VirtualScreen;
                    cursor = new Point(vs.Left + (int)Math.Round(dx * (vs.Width - 1) / 65535.0), vs.Top + (int)Math.Round(dy * (vs.Height - 1) / 65535.0));
                }
                return true;
            };
            DesktopInput.CursorForTests = delegate { return cursor; };
            DesktopInput.WindowAtForTests = delegate { return gameWindow; };
            MainForm.ForegroundForTests = delegate { return front; };
            MainForm.ToFrontForTests = delegate(IntPtr w) { front = w; };
            MainForm.ShowViewerForTests = delegate(RecordingViewer v) { return null; };
            int keepShow = FlowRunTrack.ActedShowMs;
            try
            {
                using (var game = new QuietForm { ShowInTaskbar = false, Opacity = 0, Text = "Jogo de teste", ClientSize = new Size(640, 360), StartPosition = FormStartPosition.Manual })
                using (var form = new MainForm())
                {
                    var wa = Screen.PrimaryScreen.WorkingArea;
                    game.Location = new Point(wa.Left + 40, wa.Top + 20);
                    game.Show();
                    gameWindow = game.Handle;
                    front = game.Handle;
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    run(form, game, view);
                    form.Hide();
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
                MainForm.ShowViewerForTests = null;
                FlowRunTrack.ActedShowMs = keepShow;
                FreshFlows();
                FreshRecordingsDir();
                DeleteMacros("inicio", "posicionamento 1", "portal 2");
                ResetFormState();
            }
        }

        // The strip never shows in the tests: its own opacity, and the hover that sets it.
        private static void Unseen358(MainForm form)
        {
            form.Opacity = 0;
            var hover = FormField<System.Windows.Forms.Timer>(form, "_hoverTimer");
            if (hover != null) hover.Stop();
        }

        private static void TestRunFromPage358()
        {
            WithLiveGame358(true, delegate(MainForm form, QuietForm game, ScriptedView view)
            {
                var flow = LiveFlow358("posicionamento 1.json");
                string path = FlowLibrary.Save(flow, "Fluxo ao vivo");
                var host = (IPageHost)form;
                var page = (FlowsPage)PageOf(form, "fluxos");
                page.OpenOn(path, null, false);
                GoTo(form, "fluxos");
                PumpFor(60);
                // From its page, by its button.
                ClickControl(page.RunButton);
                Unseen358(form);
                var slot = Slot(form, 0);
                Func<bool> running = delegate { var active = Slot(form, 0); return (bool)active.GetType().GetField("Running").GetValue(active); };
                Assert(PumpUntil(running, 5000), "o fluxo não começou: " + FormField<TextLabel>(form, "lblStatus").Text + " · " + FormField<TextLabel>(form, "lblInfo").Text);
                Equal("controle", FormField<string>(form, "_page"), "rodando, a janela ficou numa página (a tecla de emergência fica sem efeito lá)");
                Assert(FormField<bool>(form, "_compact"), "rodando, a janela não virou a pílula");
                Equal(path, (string)slot.GetType().GetField("FlowPath").GetValue(slot), "o fluxo não foi para a vaga");
                var line = StripLine358(form, 0);
                Action toPos = delegate
                {
                Assert(PumpUntil(delegate { return OwnVisibleState(line) && line.Value.ToString() == "Etapa 1 · inicio · terminou; olha 1 tela"; }, 8000),
                       "a pílula não disse que espera o passo 1: " + line.Value);
                Equal("Fluxo ao vivo", FormField<TextLabel>(form, "lblCompactMain").Text, "a pílula não disse o fluxo");
                // Passo 1 shows up in the game: it acts, and the flow passes on.
                FlowRunTrack.ActedShowMs = 60000;
                view.Show("p1", Sticker(40, 30, 3581), new Point(300, 150));
                Assert(PumpUntil(delegate { return line.Value.Bold == "Passo 1 apareceu"; }, 8000), "a pílula não disse que o passo 1 apareceu: " + line.Value);
                Equal("clicou; vai para a etapa 2", line.Value.Rest, "o que o passo 1 fez");
                view.Hide("p1");
                FlowRunTrack.ActedShowMs = 0;
                Assert(PumpUntil(delegate { return line.Value.ToString() == "Etapa 2 · posicionamento 1 · olha 2 telas"; }, 8000),
                       "a pílula não disse que roda o posicionamento 1: " + line.Value);
                // The extra beside Passo 2.
                FlowRunTrack.ActedShowMs = 60000;
                view.Show("carta", Sticker(40, 30, 3583), new Point(300, 150));
                Assert(PumpUntil(delegate { return line.Value.Bold == "Carta apareceu"; }, 8000), "a pílula não disse a extra: " + line.Value);
                Equal("clicou; fica na etapa", line.Value.Rest, "o que a extra fez");
                view.Hide("carta");
                FlowRunTrack.ActedShowMs = 0;
                PumpFor(400);
                };
                toPos();
                // Stopped as the key stops it: the strip stays (it runs it again); its line says how it ended.
                InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 0);
                Assert(PumpUntil(delegate { return !running(); }, 6000), "o fluxo não parou");
                PumpFor(120);
                Unseen358(form);
                var first = form.FlowResultForTests;
                Assert(first != null && OwnVisibleState(line) && line.Value.ToString() == LineSaid358(first), "parado, a pílula não disse como terminou: " + line.Value);
                // A flow is independent from the Controle mode. Changing that
                // mode no longer redirects or refuses the prepared flow.
                var st = FormField<Settings>(form, "_settings");
                st.Target = "emulator";
                // Run again from the strip: its line is the new run's; its end, the new result.
                InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 0);
                Unseen358(form);
                Assert(PumpUntil(running, 5000), "a pílula não rodou o fluxo de novo");
                Equal("emulator", st.Target, "fluxo independente trocou modo do Controle");
                st.Target = "desktop";
                Assert(line.Value.Bold != first.LineBold, "rodando de novo, a pílula continuou dizendo como a outra rodada terminou: " + line.Value);
                Assert(!form.ResultPendingForTests, "rodando de novo, a página da outra rodada continuou esperando");
                Assert(form.FlowResultForTests == null, "rodando de novo, o resultado da outra rodada ficou para a página");
                toPos();
                InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 0);
                Assert(PumpUntil(delegate { return !running(); }, 6000), "o fluxo não parou (2ª vez)");
                PumpFor(120);
                Unseen358(form);
                var res = form.FlowResultForTests;
                Assert(res != null && !ReferenceEquals(res, first), "a 2ª rodada não deixou o resultado dela");
                Assert(res != null, "parado, o fluxo não deixou como terminou");
                StringContains(res.Said, "Você parou em posicionamento 1, após ", "como o fluxo terminou");
                Assert(res.DoneIds.Count == 1 && res.Counts.Count == 2, "o resultado não guardou o passo feito e a extra");
                Assert(FormField<bool>(form, "_compact"), "parado, a pílula sumiu (ela fica, para rodar de novo)");
                Assert(form.ResultPendingForTests, "a página do resultado não ficou esperando a volta à janela");
                Assert(OwnVisibleState(line), "parado, a pílula não disse como terminou");
                Equal(LineSaid358(res), line.Value.ToString(), "a pílula depois de parar");
                Equal(Icons.Play, FormField<IconButton>(form, "btnCompactStop").Icon, "parado, o botão da pílula não roda de novo");
                CheckLayout(FormField<Control>(form, "pnlCompact"), "pílula depois de parar");
                // Back to the window: the page, on that flow, with how it ended and its marks.
                // The strip's ⤢.
                ClickControl(FormField<Control>(form, "btnCompactExpand"));
                form.Opacity = 0;
                PumpFor(200);
                Equal("fluxos", FormField<string>(form, "_page"), "de volta à janela, não abriu a página do fluxo");
                Equal(path, PageField<string>(page, "_flowPath"), "de volta à janela, abriu outro fluxo");
                Assert(!form.ResultPendingForTests, "a página do resultado continuou esperando");
                var banner = page.StateLine;
                Assert(ResultShown36(page), "a página não mostrou como o fluxo terminou");
                Assert(banner.Words == res.Said || banner.Words == res.SaidBriefly, "a linha do título não disse como o fluxo terminou: " + banner.Words);
                StringContains(res.Said, "Você parou em posicionamento 1, após ", "a frase do fim da rodada");
                var pos = flow.Reactions[0].Next;
                Equal(pos.Reactions[0].Id, PageField<string>(page, "_selectReaction"), "a página não abriu no passo que ele esperava");
                var map = page.MapControl;
                PumpFor(80);
                using (var bmp = new Bitmap(map.Width, map.Height)) map.DrawToBitmap(bmp, new Rectangle(0, 0, map.Width, map.Height));
                // Near where it stopped: the stage, and beside it the extra that acted.
                Equal(80, map.ZoomPercent, "o mapa não abriu perto de onde parou");
                Equal(pos.Id, map.StoppedDrawn, "o mapa não marcou onde parou");
                Equal("1×", map.RunMarkOf(pos.Reactions[1].Id), "o mapa não contou a extra");
                // The whole flow: the step done too; the one it waited for has nothing to count.
                map.ShowAll();
                using (var bmp = new Bitmap(map.Width, map.Height)) map.DrawToBitmap(bmp, new Rectangle(0, 0, map.Width, map.Height));
                Equal("1×", map.RunMarkOf(flow.Reactions[0].Id), "o mapa não contou o passo 1 feito");
                Equal("", map.RunMarkOf(pos.Reactions[0].Id), "o mapa contou o passo que ele ainda esperava");
                Equal(pos.Id, map.StoppedDrawn, "o mapa inteiro não marcou onde parou");
                // The map of 3.5 also tells the step done from the one it waited for.
                MapComplete3515(page);
                map.Fit();
                using (var bmp = new Bitmap(map.Width, map.Height)) map.DrawToBitmap(bmp, new Rectangle(0, 0, map.Width, map.Height));
                Equal("done", map.RunMarkOf(flow.Reactions[0].Id), "o mapa antigo não marcou o passo 1 feito");
                Equal(pos.Id, map.StoppedDrawn, "o mapa antigo não marcou onde parou");
                Equal("next", map.RunMarkOf(pos.Reactions[0].Id), "o mapa antigo não marcou o passo esperado");
                Equal("agiu 1×", map.RunMarkOf(pos.Reactions[1].Id), "o mapa antigo não contou a extra");
                CallHidden(page, "ChangeMapKind");
                PumpFor(30);
                CheckPage35(form, page, "página depois de parar");
                // Renamed there (the slot let go of the result back in the window): the page keeps it.
                var choice = Slot(form, 0);
                Assert(choice.GetType().GetField("LastResult").GetValue(choice) == null, "a sonda: de volta à janela, a escolha do Controle ficou com o resultado");
                ChoosePage3515(page, "flow", "rename");
                PageField<TextField>(page, "_txtName").Text = "Fluxo ao vivo 2";
                CallHidden(page, "EndRename", true);
                PumpFor(60);
                string renamed = FlowLibrary.PathFor("Fluxo ao vivo 2");
                Assert(File.Exists(renamed), "não renomeou");
                Assert(host.FlowResultFor(renamed) == res, "renomeado na página, o fluxo perdeu como terminou");
                Assert(ResultShown36(page), "renomeado na página, o resumo sumiu");
                path = renamed;
                // Closed: the result goes, and its marks.
                ClickControl(banner.Dismiss);
                PumpFor(80);
                Assert(!ResultShown36(page), "fechar não tirou o resumo");
                Assert(host.FlowResultFor(path) == null, "fechar não esqueceu o resultado");
                using (var bmp = new Bitmap(map.Width, map.Height)) map.DrawToBitmap(bmp, new Rectangle(0, 0, map.Width, map.Height));
                Equal(null, map.StoppedDrawn, "fechado o resumo, o mapa continuou marcando onde parou");
                Equal("", map.RunMarkOf(flow.Reactions[0].Id), "fechado o resumo, o mapa continuou marcando o passo");
                GoTo(form, "controle");
            });
        }

        private static void TestRunEndsOnPage358()
        {
            WithLiveGame358(false, delegate(MainForm form, QuietForm game, ScriptedView view)
            {
                var flow = LiveFlow358("posicionamento 1.json");
                flow.Name = "Fluxo que para";
                flow.Reactions[0].Then = "stop";
                flow.Reactions[0].Next = null;
                string path = FlowLibrary.Save(flow, "Fluxo que para");
                var host = (IPageHost)form;
                var page = (FlowsPage)PageOf(form, "fluxos");
                page.OpenOn(path, null, false);
                GoTo(form, "fluxos");
                PumpFor(60);
                string why;
                Assert(host.RunFlow(path, out why), "Rodar fluxo foi recusado: " + why);
                var slot = Slot(form, 0);
                Func<bool> running = delegate { var active = Slot(form, 0); return (bool)active.GetType().GetField("Running").GetValue(active); };
                Assert(PumpUntil(running, 5000), "o fluxo não começou: " + FormField<TextLabel>(form, "lblStatus").Text + " · " + FormField<TextLabel>(form, "lblInfo").Text);
                Assert(!FormField<bool>(form, "_compact"), "sem a pílula nas configurações, a janela virou a pílula");
                Equal("controle", FormField<string>(form, "_page"), "rodando, a janela ficou numa página");
                // The step that stops the flow shows up: it acts and the flow stops; the page comes back with how.
                view.Show("p1", Sticker(40, 30, 3581), new Point(300, 150));
                Assert(PumpUntil(delegate { return !running(); }, 8000), "a reação que para não parou o fluxo");
                view.Hide("p1");
                PumpFor(150);
                Equal("fluxos", FormField<string>(form, "_page"), "rodado pela página, o fluxo parou e a página não voltou");
                Equal(path, PageField<string>(page, "_flowPath"), "a página voltou noutro fluxo");
                var res = form.FlowResultForTests;
                Assert(res != null, "parado pela reação, o fluxo não deixou como terminou");
                Equal("Passo 1 terminou o fluxo", LineSaid358(res), "como o fluxo terminou");
                Assert(!res.Problem, "a reação que para foi tomada por um problema");
                var banner = page.StateLine;
                Assert(ResultShown36(page), "a página não mostrou como o fluxo terminou");
                StringContains(banner.Words, "Passo 1 terminou o fluxo", "a linha do título não disse qual reação terminou o fluxo");
                Assert(res.DoneIds.Count == 1, "o resultado não guardou o passo feito");
                CheckPage35(form, page, "página depois da reação que para");
                // Renamed: the result follows it.
                ChoosePage3515(page, "flow", "rename");
                PageField<TextField>(page, "_txtName").Text = "Fluxo que parou";
                CallHidden(page, "EndRename", true);
                string renamed = FlowLibrary.PathFor("Fluxo que parou");
                Assert(File.Exists(renamed), "não renomeou");
                Assert(host.FlowResultFor(renamed) == res, "renomeado, o fluxo perdeu como terminou");
                Assert(host.FlowResultFor(path) == null, "renomeado, o resultado ficou no nome de antes");
                Assert(ResultShown36(page), "renomeado, a página tirou o resumo");
                // From the Controle: it stops the same way, and the window stays there.
                GoTo(form, "controle");
                // Explicit legacy attachment still works, but an independent
                // run no longer leaves its flow in Controle automatically.
                PutFlowInSlot358(form, renamed);
                slot = Slot(form, 0);
                Equal(renamed, (string)slot.GetType().GetField("FlowPath").GetValue(slot), "anexo legado não entrou no Controle");
                InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 0);
                Assert(PumpUntil(running, 5000), "pelo Controle, o fluxo não começou: " + FormField<TextLabel>(form, "lblStatus").Text + " · " + FormField<TextLabel>(form, "lblInfo").Text);
                Assert(form.FlowResultForTests == null, "rodando de novo, o resultado de antes ficou para a página");
                view.Show("p1", Sticker(40, 30, 3581), new Point(300, 150));
                Assert(PumpUntil(delegate { return !running(); }, 8000), "pelo Controle, a reação que para não parou o fluxo");
                view.Hide("p1");
                PumpFor(150);
                Equal("controle", FormField<string>(form, "_page"), "rodado pelo Controle, a página abriu sozinha no fim");
                Equal("Rodar fluxo", FormField<IconButton>(form, "btnPlay").Caption, "parado, o botão de rodar do fluxo voltou a dizer só Rodar");
                var again = form.FlowResultForTests;
                Assert(again != null && again != res, "pelo Controle, o fim não ficou para a página");
                Equal("Passo 1 terminou o fluxo", LineSaid358(again), "pelo Controle, como o fluxo terminou");
                // Opened later: the page shows it. Sent to the Lixeira: it goes.
                page.OpenOn(renamed, null, false);
                GoTo(form, "fluxos");
                PumpFor(60);
                Assert(ResultShown36(page), "aberta depois, a página não mostrou como o fluxo terminou");
                var asked = Answering("Mandar para a Lixeira", delegate { ClickFlowOptionWorkspace(page, "trash"); });
                Assert(asked != null, "Para a Lixeira não perguntou");
                Assert(!File.Exists(renamed), "o fluxo não foi para a Lixeira");
                Assert(form.FlowResultForTests == null, "o fluxo foi para a Lixeira e o resultado ficou");
                Assert(host.FlowResultFor(renamed) == null, "o fluxo foi para a Lixeira e a página ainda o daria");
                GoTo(form, "controle");
            });
        }

        // The emulator's Rodar waits for BlueStacks off the window's thread
        // (a stand-in held at a gate): every end of that wait lets the page's
        // ask go; a refusal in its answer comes back to the page.
        private static void TestPageAskWithBlueStacks358()
        {
            ResetFormState();
            FreshFlows();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var gate = new AutoResetEvent(false);
            MainForm.EmuProbe answer = null;
            MainForm.EmuProbeForTests = delegate(bool surface) { gate.WaitOne(5000); return answer; };
            MacroLibrary.Ensure();
            SaveMacro(StepsMacro("emu inicio", "emulator"), "emu inicio");
            string otherMacro = SaveMacro(StepsMacro("emu outro", "emulator"), "emu outro");
            var flow = new Flow { Name = "Fluxo do emulador", Main = "emu inicio.json" };
            flow.Reactions.Add(Step358("Passo 1", "continue"));
            string path = FlowLibrary.Save(flow, "Fluxo do emulador");
            Adb fake = null;
            MainForm form = null;
            try
            {
                form = new MainForm();
                form.Opacity = 0;
                form.Show();
                PumpFor(150);
                FormField<Settings>(form, "_settings").Target = "emulator";
                var adbField = typeof(MainForm).GetField("_adb", flags);
                var adb = (Adb)adbField.GetValue(form);
                if (adb == null) { fake = UninitializedAdb(); adbField.SetValue(form, fake); adb = fake; }
                var host = (IPageHost)form;
                var page = (FlowsPage)PageOf(form, "fluxos");
                var waiting = FormField<int[]>(form, "_playProbe");
                var asked = FormField<string[]>(form, "_askedFromPage");
                var slot = Slot(form, 0);
                Func<bool> running = delegate { var active = Slot(form, 0); return (bool)active.GetType().GetField("Running").GetValue(active); };
                Action release = delegate { gate.Set(); for (int i = 0; i < 20; i++) PumpFor(25); };
                Action fromPage = delegate
                {
                    page.OpenOn(path, null, false);
                    GoTo(form, "fluxos");
                    PumpFor(40);
                    string why;
                    Assert(host.RunFlow(path, out why), "Rodar fluxo foi recusado: " + why);
                    Assert(waiting[0] != 0, "o Rodar do fluxo não ficou esperando o BlueStacks (a sonda abaixo não provaria nada)");
                    Equal(path, asked[0], "esperando o BlueStacks, o pedido da página não ficou guardado");
                };
                // The emergency key while it waits (nothing running).
                fromPage();
                SendMessage(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdRecord, IntPtr.Zero);
                Equal(0, waiting[0], "a tecla de emergência não cancelou a espera");
                Equal(null, asked[0], "a tecla de emergência deixou o pedido da página pendurado");
                answer = new MainForm.EmuProbe { Adb = adb, Running = false };
                release();
                Assert(!running(), "o Rodar cancelado começou");
                Equal("controle", FormField<string>(form, "_page"), "a resposta do Rodar cancelado voltou à página");
                // The emergency key with the other slot running (it stops everything).
                fromPage();
                SetRunning(form, 1, true);
                try { SendMessage(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdRecord, IntPtr.Zero); }
                finally { SetRunning(form, 1, false); }
                Equal(0, waiting[0], "com a outra vaga rodando, a tecla de emergência não cancelou a espera");
                Equal(null, asked[0], "com a outra vaga rodando, a tecla de emergência deixou o pedido da página pendurado");
                release();
                Equal("controle", FormField<string>(form, "_page"), "a resposta do Rodar solto pela emergência voltou à página");
                // Rodar again while it waits.
                fromPage();
                InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 0);
                Equal(0, waiting[0], "Rodar de novo não cancelou a espera");
                Equal(null, asked[0], "Rodar de novo deixou o pedido da página pendurado");
                release();
                // Another macro in the slot while it waits.
                fromPage();
                InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, otherMacro);
                answer = new MainForm.EmuProbe { Adb = adb, Running = false };
                release();
                Equal(null, asked[0], "com outro macro na vaga, o pedido da página ficou pendurado");
                Equal("controle", FormField<string>(form, "_page"), "com outro macro na vaga, a resposta voltou à página");
                // The answer comes while a recording runs: the start neither runs nor
                // refuses, and the page's ask is let go all the same.
                fromPage();
                var recordingNow = typeof(MainForm).GetField("_recording", flags);
                recordingNow.SetValue(form, true);
                answer = new MainForm.EmuProbe { Adb = adb, Running = false };
                try { release(); }
                finally { recordingNow.SetValue(form, false); }
                Equal(null, asked[0], "a resposta não começou nem foi recusada, e o pedido da página ficou pendurado");
                // The answer refuses: back on the page, said there.
                fromPage();
                answer = new MainForm.EmuProbe { Adb = adb, Running = false };
                release();
                Assert(!running(), "rodou com o BlueStacks fechado");
                Equal(null, asked[0], "recusado na resposta, o pedido da página ficou pendurado");
                Equal("fluxos", FormField<string>(form, "_page"), "recusado na resposta do BlueStacks, a página não voltou");
                Equal(path, PageField<string>(page, "_flowPath"), "recusado, a página voltou noutro fluxo");
                StringContains(page.MessageText, "BlueStacks fechado", "a página não disse por que não rodou");
                Assert(!page.CulpritShown, "a página ofereceu uma reação para o BlueStacks fechado");
                GoTo(form, "controle");
                form.Hide();
            }
            finally
            {
                MainForm.EmuProbeForTests = null;
                gate.Set();
                if (form != null)
                {
                    if (fake != null) typeof(MainForm).GetField("_adb", flags).SetValue(form, null);
                    form.Dispose();
                }
                FreshFlows();
                DeleteMacros("emu inicio", "emu outro");
                ResetFormState();
            }
        }

        private static void TestRunPausedAndGone358()
        {
            WithLiveGame358(true, delegate(MainForm form, QuietForm game, ScriptedView view)
            {
                var flow = LiveFlow358("posicionamento 1.json");
                string path = FlowLibrary.Save(flow, "Fluxo ao vivo");
                var host = (IPageHost)form;
                var page = (FlowsPage)PageOf(form, "fluxos");
                page.OpenOn(path, null, false);
                GoTo(form, "fluxos");
                PumpFor(60);
                string why;
                Assert(host.RunFlow(path, out why), "Rodar fluxo foi recusado: " + why);
                Unseen358(form);
                var slot = Slot(form, 0);
                Func<bool> running = delegate { return (bool)slot.GetType().GetField("Running").GetValue(slot); };
                Assert(PumpUntil(running, 5000), "o fluxo não começou");
                var line = StripLine358(form, 0);
                Assert(PumpUntil(delegate { return OwnVisibleState(line) && line.Value.ToString() == "Etapa 1 · inicio · terminou; olha 1 tela"; }, 8000), "a pílula não disse que espera o passo 1: " + line.Value);
                // The game out of the front: paused, and the strip says why and what to do.
                var gameHandle = game.Handle;
                MainForm.ForegroundForTests = delegate { return IntPtr.Zero; };
                Assert(PumpUntil(delegate { return line.Value.Bold.StartsWith("Pausado", StringComparison.Ordinal); }, 8000), "com o jogo fora da frente, a pílula não disse que pausou: " + line.Value);
                Equal("Pausado: o Jogo de teste saiu da frente · volte ao jogo", line.Value.ToString(), "a pílula não disse por que pausou e o que fazer");
                Equal("Fluxo ao vivo", FormField<TextLabel>(form, "lblCompactMain").Text, "pausado, a pílula não disse o fluxo");
                Assert(System.Text.RegularExpressions.Regex.IsMatch(FormField<TextLabel>(form, "lblCompactSub").Text, "^· [0-9]+:[0-9]{2}$"), "pausado, a pílula não disse o tempo: " + FormField<TextLabel>(form, "lblCompactSub").Text);
                CheckLayout(FormField<Control>(form, "pnlCompact"), "pílula pausada");
                MainForm.ForegroundForTests = delegate { return gameHandle; };
                Assert(PumpUntil(delegate { return line.Value.ToString() == "Etapa 1 · inicio · terminou; olha 1 tela"; }, 8000), "de volta à frente, a pílula não voltou a esperar o passo 1: " + line.Value);
                // The game's window closes: the app stops the run.
                game.Dispose();
                Assert(PumpUntil(delegate { return !running(); }, 8000), "com a janela do jogo fechada, o fluxo não parou");
                PumpFor(120);
                Unseen358(form);
                var res = form.FlowResultForTests;
                Assert(res != null, "parado pelo app, o fluxo não deixou como terminou");
                Assert(res.Problem, "a janela do jogo fechada não foi tomada por um problema");
                StringContains(res.Said, "O fluxo parou sozinho em inicio, após ", "onde o fluxo parou");
                StringContains(res.Said, "Janela do jogo fechou. A janela em que o macro rodava fechou", "o resultado não disse o que aconteceu");
                Equal("Janela do jogo fechou · parou em inicio", LineSaid358(res), "o problema, na pílula");
                Equal("alert", line.Value.Kind, "a pílula não marcou o problema");
                Assert(line.Value.Warn, "a pílula não pintou o problema como aviso");
                Equal(LineSaid358(res), line.Value.ToString(), "a pílula depois do problema");
                InvokeForm(form, "ExpandFromStrip", new Type[0]);
                form.Opacity = 0;
                PumpFor(200);
                Equal("fluxos", FormField<string>(form, "_page"), "de volta à janela, não abriu a página do fluxo");
                var banner = page.StateLine;
                Assert(ResultShown36(page) && (banner.Words == res.Said || banner.Words == res.SaidBriefly), "a página não mostrou o problema: " + banner.Words);
                CheckPage35(form, page, "página depois do problema");
                GoTo(form, "controle");
            });
        }

        private static void TestRunInSlot2_358()
        {
            WithLiveGame358(true, delegate(MainForm form, QuietForm game, ScriptedView view)
            {
                var flow = LiveFlow358("posicionamento 1.json");
                string path = FlowLibrary.Save(flow, "Fluxo ao vivo");
                var page = (FlowsPage)PageOf(form, "fluxos");
                // The flow in slot 2; slot 1 chosen.
                InvokeForm(form, "AddSecondSlot", new Type[0]);
                PumpFor(60);
                Equal(1, FormField<int>(form, "_sel"), "a 2ª vaga não ficou escolhida ao ser criada");
                PutFlowInSlot358(form, path);
                Assert(SlotHasFlow(Slot(form, 1)), "o fluxo não entrou na 2ª vaga");
                InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                Equal(0, FormField<int>(form, "_sel"), "a 1ª vaga não ficou escolhida");
                page.OpenOn(path, null, false);
                GoTo(form, "fluxos");
                PumpFor(60);
                Assert(!SaysInSlot358(page), "o selo legado de vaga reapareceu no espaço independente de Fluxos");
                CheckRunKey3515(form, page, "fluxo independente");
                ClickControl(page.RunButton);
                Unseen358(form);
                var slot2 = Slot(form, 1);
                Func<bool> running = delegate { return (bool)slot2.GetType().GetField("Running").GetValue(slot2); };
                Assert(PumpUntil(running, 5000), "o fluxo não rodou na vaga 2: " + FormField<TextLabel>(form, "lblStatus").Text + " · " + FormField<TextLabel>(form, "lblInfo").Text + " · " + page.MessageText);
                var slot1 = Slot(form, 0);
                Assert(!(bool)slot1.GetType().GetField("Running").GetValue(slot1), "o fluxo rodou na vaga 1");
                Assert(!SlotHasFlow(slot1), "o fluxo foi posto na vaga escolhida (a 1)");
                Equal(1, FormField<int>(form, "_sel"), "a vaga 2 não ficou escolhida para rodar");
                var line2 = StripLine358(form, 1);
                Assert(PumpUntil(delegate { return OwnVisibleState(line2) && line2.Value.ToString() == "Etapa 1 · inicio · terminou; olha 1 tela"; }, 8000),
                       "a linha do lado 2 não disse que espera o passo 1: " + line2.Value);
                Equal(2, line2.SlotNumber, "a linha não disse que é do lado 2");
                Assert(!OwnVisibleState(StripLine358(form, 0)), "a vaga 1, vazia, ganhou uma linha");
                CheckLayout(FormField<Control>(form, "pnlCompact"), "pílula com duas vagas, o fluxo na 2");
                InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 1);
                Assert(PumpUntil(delegate { return !running(); }, 6000), "o fluxo da vaga 2 não parou");
                PumpFor(120);
                Unseen358(form);
                Equal("Você parou em inicio", LineSaid358(form.FlowResultForTests), "como o fluxo da vaga 2 terminou");
                Assert(OwnVisibleState(line2) && line2.Value.Bold == "Você parou em inicio", "parado, a linha da vaga 2 não disse como terminou: " + line2.Value);
                InvokeForm(form, "ExitCompact", new Type[0]);
                form.Opacity = 0;
            });
        }

        private static void TestRunRefused358()
        {
            WithLiveGame358(false, delegate(MainForm form, QuietForm game, ScriptedView view)
            {
                var host = (IPageHost)form;
                var page = (FlowsPage)PageOf(form, "fluxos");
                var flow = LiveFlow358("posicionamento 1.json");
                string path = FlowLibrary.Save(flow, "Fluxo ao vivo");
                string why;
                // Occupy the PC channel explicitly. An empty emulator slot
                // marked running is not the same destination and must not
                // block an independent PC session on a free channel.
                InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, MacroLibrary.PathFor("inicio"));
                page.OpenOn(path, null, false);
                GoTo(form, "fluxos");
                SetRunning(form, 0, true);
                Assert(!host.RunFlow(path, out why), "com a vaga rodando, Rodar fluxo não foi recusado");
                StringContains(why, "Pare o que está rodando antes de rodar o fluxo", "a recusa não disse o que fazer com o destino ocupado");
                Equal("fluxos", FormField<string>(form, "_page"), "recusado antes, a página fechou");
                SetRunning(form, 0, false);
                // Refused after leaving (a macro gone): back on the page, said, with the reaction on the map.
                var gone = LiveFlow358("sumiu.json");
                gone.Name = "Fluxo sem macro";
                string gonePath = FlowLibrary.Save(gone, "Fluxo sem macro");
                page.OpenOn(gonePath, null, false);
                GoTo(form, "controle");
                GoTo(form, "fluxos");
                PumpFor(60);
                Assert(host.RunFlow(gonePath, out why), "a recusa veio antes de sair da página: " + why);
                PumpFor(120);
                var slot = Slot(form, 0);
                Assert(!(bool)slot.GetType().GetField("Running").GetValue(slot), "o fluxo sem macro rodou");
                Equal("fluxos", FormField<string>(form, "_page"), "recusado, a página não voltou");
                Equal(gonePath, PageField<string>(page, "_flowPath"), "recusado, a página voltou noutro fluxo");
                StringContains(page.MessageText, "não está na Biblioteca", "a página não disse por que não rodou");
                Assert(page.CulpritShown, "a página não ofereceu a reação no mapa");
                Assert(FormField<string[]>(form, "_askedFromPage")[0] == null, "o pedido da página ficou pendurado");
                // Another reaction chosen first (the page opens on the first one: the refused one here).
                var carta = gone.Reactions[0].Next.Reactions[1];
                CallHidden(page, "ChooseReaction", carta.Id);
                Equal(carta.Id, PageField<string>(page, "_selectReaction"), "a sonda: a Carta não foi escolhida");
                ClickControl(page.StateLine.Way);
                PumpFor(60);
                Equal(gone.Reactions[0].Id, PageField<string>(page, "_selectReaction"), "Mostrar no mapa não escolheu a reação");
                CheckPage35(form, page, "página com a recusa");
                // A new notice is about something else: no reaction to show.
                page.Notice("Outra coisa aconteceu.", false);
                Assert(!page.CulpritShown, "um aviso novo deixou o Mostrar no mapa da recusa de antes");
                // Refused deeper in the flow (Passo 2's macro gone): Passo 2 is shown, not the step before it.
                var deep = LiveFlow358("posicionamento 1.json");
                deep.Name = "Fluxo sem macro no passo 2";
                deep.Reactions[0].Next.Reactions[0].Next.Macro = "sumiu.json";
                string deepPath = FlowLibrary.Save(deep, "Fluxo sem macro no passo 2");
                page.OpenOn(deepPath, null, false);
                GoTo(form, "controle");
                GoTo(form, "fluxos");
                PumpFor(60);
                Assert(host.RunFlow(deepPath, out why), "a recusa do passo 2 veio antes de sair da página: " + why);
                PumpFor(120);
                Equal("fluxos", FormField<string>(form, "_page"), "recusado no passo 2, a página não voltou");
                Assert(page.CulpritShown, "recusado no passo 2, a página não ofereceu a reação no mapa");
                ClickControl(page.StateLine.Way);
                PumpFor(60);
                Equal(deep.Reactions[0].Next.Reactions[0].Id, PageField<string>(page, "_selectReaction"), "Mostrar no mapa não escolheu o passo 2 (o de dentro)");
                // A refusal of the game itself (closed): said, no reaction to show.
                game.Hide();
                var closedMain = ClientMacro("inicio", 3, "naoexiste.exe");
                SaveMacro(closedMain, "inicio");
                page.OpenOn(path, null, false);
                GoTo(form, "controle");
                GoTo(form, "fluxos");
                PumpFor(60);
                Assert(host.RunFlow(path, out why), "a recusa do jogo fechado veio antes de sair da página: " + why);
                PumpFor(120);
                Equal("fluxos", FormField<string>(form, "_page"), "com o jogo fechado, a página não voltou");
                Assert(page.MessageText.Length > 0, "com o jogo fechado, a página não disse por que não rodou");
                Assert(!page.CulpritShown, "com o jogo fechado, a página ofereceu uma reação no mapa");
                Assert(FormField<string[]>(form, "_askedFromPage")[0] == null, "o pedido da página ficou pendurado (jogo fechado)");
                // A later run from the Controle is not taken as one from the page.
                Equal(null, FormField<string[]>(form, "_startedFromPage")[0], "uma vaga ficou marcada como rodada pela página");
                // Neither started nor refused nor waiting (a recording runs): nothing pending from the page.
                var recordingNow = typeof(MainForm).GetField("_recording", BindingFlags.Instance | BindingFlags.NonPublic);
                page.OpenOn(path, null, false);
                GoTo(form, "fluxos");
                PumpFor(40);
                recordingNow.SetValue(form, true);
                try
                {
                    Assert(!host.RunFlow(path, out why), "com uma gravação, Rodar fluxo iniciou outra sessão");
                    StringContains(why, "Termine a gravação", "a recusa não explicou a gravação ativa");
                    Assert(FormField<object>(form, "_flowSession") == null, "a recusa deixou uma sessão fantasma");
                }
                finally { recordingNow.SetValue(form, false); }
                Equal(null, FormField<string[]>(form, "_askedFromPage")[0], "sem começar nem ser recusado, o pedido da página ficou pendurado");
                GoTo(form, "controle");
            });
        }

        // ---- pictures ----

        private static void TestPhotos358()
        {
            string dir = Environment.GetEnvironmentVariable("MT_FOTOS358");
            if (string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);
            ResetFormState();
            Flow flow;
            string path = PortalFlowPath358(out flow, true);
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    Action<string> shot = delegate(string name)
                    {
                        PumpFor(80);
                        using (var b = new Bitmap(form.Width, form.Height))
                        {
                            form.DrawToBitmap(b, new Rectangle(0, 0, form.Width, form.Height));
                            b.Save(Path.Combine(dir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                        }
                    };
                    PutFlowInSlot358(form, path);
                    InvokeForm(form, "RefreshAll", new Type[0]);
                    shot("1-controle-com-fluxo");
                    var page = (FlowsPage)PageOf(form, "fluxos");
                    page.OpenOn(path, null, false);
                    GoTo(form, "fluxos");
                    shot("2-pagina-fluxos");
                    // A run that stopped waiting for Passo 3.
                    var p1 = flow.Reactions[0];
                    var pos = p1.Next;
                    var p2 = pos.Reactions[0];
                    var portal = p2.Next;
                    var t = new FlowRunTrack(flow, path, "inicio", 2);
                    int now = Environment.TickCount;
                    t.Stack(-1);
                    var posRun = RunNode358(pos, "posicionamento 1");
                    t.Acted(RunReaction358(p1, posRun, false), now);
                    t.Node(posRun);
                    t.Acted(RunReaction358(pos.Reactions[1], null, false), now);
                    var portalRun = RunNode358(portal, "portal 2");
                    t.Acted(RunReaction358(p2, portalRun, false), now);
                    t.Node(portalRun);
                    t.Stack(-2);
                    var res = t.Finish("Parado", "", new TimeSpan(0, 3, 41), true);
                    typeof(MainForm).GetField("_flowResult", Any358).SetValue(form, res);
                    GoTo(form, "controle");
                    page.OpenOn(path, portal.Reactions[0].Id, false);
                    GoTo(form, "fluxos");
                    var map = page.MapControl;
                    map.ZoomAt(map.CenterOfNode(portal.Id), 1.0);
                    shot("3-pagina-depois-de-parar");
                    page.Refused("Reação com problema", "A reação \"Passo 1\" passa para o posicionamento 1, que não está na Biblioteca.", p1.Id);
                    shot("4-pagina-com-recusa");
                    GoTo(form, "controle");
                    // The strip, running and after it stopped.
                    var slot = Slot(form, 0);
                    var t2 = new FlowRunTrack(flow, path, "inicio", 2);
                    t2.Stack(-1);
                    t2.Acted(RunReaction358(p1, posRun, false), now - 99999);
                    t2.Node(posRun);
                    t2.Stack(-1);
                    SetSlot358(slot, "Track", t2);
                    SetSlot358(slot, "State", PlayerState.Running);
                    SetSlot358(slot, "Elapsed", new TimeSpan(0, 0, 24));
                    SetRunning(form, 0, true);
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    Unseen358(form);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    shot("5-pilula-rodando");
                    t2.Acted(RunReaction358(pos.Reactions[1], null, false), Environment.TickCount);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    shot("6-pilula-extra");
                    SetRunning(form, 0, false);
                    SetSlot358(slot, "State", PlayerState.Idle);
                    SetSlot358(slot, "LastResult", res);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    shot("7-pilula-parou");
                    // Refused from the strip: the line says it whole.
                    SetSlot358(slot, "LastResult", null);
                    SetSlot358(slot, "RefusedWhy", "Fluxo de outro modo");
                    SetSlot358(slot, "RefusedDetail", "O primeiro macro deste fluxo é do Tela do PC. Troque em \"Modo\".");
                    SetSlot358(slot, "Status", "Fluxo de outro modo");
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    shot("8-pilula-recusa");
                    SetSlot358(slot, "RefusedWhy", "");
                    // Paused, then a problem.
                    SetRunning(form, 0, true);
                    SetSlot358(slot, "State", PlayerState.Paused);
                    SetSlot358(slot, "Status", "Pausado: Jogo de teste saiu da frente");
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    shot("9-pilula-pausada");
                    SetRunning(form, 0, false);
                    SetSlot358(slot, "State", PlayerState.Idle);
                    var t3 = new FlowRunTrack(flow, path, "inicio", 2);
                    t3.Stack(-1);
                    t3.Acted(RunReaction358(p1, posRun, false), now - 99999);
                    t3.Node(posRun);
                    t3.Stack(-2);
                    SetSlot358(slot, "LastResult", t3.Finish(MainForm.TargetGoneReason, MainForm.TargetGoneInfo, new TimeSpan(0, 1, 12), false));
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    shot("10-pilula-problema");
                    // Two slots: the flow running in 1, a macro in 2.
                    SetSlot358(slot, "LastResult", null);
                    SetSlot358(Slot(form, 1), "Used", true);
                    SetSlot358(slot, "State", PlayerState.Running);
                    SetRunning(form, 0, true);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    shot("11-pilula-duas-vagas");
                    SetRunning(form, 0, false);
                    SetSlot358(slot, "State", PlayerState.Idle);
                    SetSlot358(Slot(form, 1), "Used", false);
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Opacity = 0;
                    SetSlot358(slot, "Track", null);
                    GoTo(form, "biblioteca");
                    shot("12-biblioteca");
                    // The narrowest window, on the page.
                    var before = form.Size;
                    form.Size = form.MinimumSize;
                    GoTo(form, "fluxos");
                    shot("13-pagina-largura-minima");
                    form.Size = before;
                    GoTo(form, "controle");
                    SetSlot358(slot, "Track", null);
                    SetSlot358(slot, "LastResult", null);
                    form.Hide();
                }
            }
            finally { FreshFlows(); FreshRecordingsDir(); DeletePortalMacros358(); }
        }
    }
}
