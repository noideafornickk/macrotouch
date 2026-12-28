using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.5.4: the Avançado opened behind a main window that stays on top (the
    // 3.5.3 made its window in the constructor, before it had an owner).
    internal static partial class RegressionTests
    {
        private static void RunFixes354Tests()
        {
            Run("3.5.4 Avançado abre acima da janela principal que fica por cima (a janela não é feita antes de ser mostrada)", TestAdvancedAboveTopmost354);
            Run("3.5.4 toda janela que abre por cima da principal (ShowDialog) fica acima dela quando ela fica por cima", TestDialogsAboveTopmost354);
            Run("3.5.4 faixa: o topo primeiro (dentro e fora do jogo), embaixo só com os cliques em cima; sem o jogo, no topo da tela", TestBarPlacesTop354);
            Run("3.5.4 faixas da gravação e do ensaio no topo do jogo (eu jogo, mesmo com clique alto no principal)", TestBarsOnTopLive354);
            Run("3.5.4 Gravar de novo no \"Macro gravado e salvo\": a gravação vai para a Lixeira e a vaga fica como antes, pronta", TestRetake354);
            Run("3.5.4 Gravar de novo o macro novo de um fluxo: o fluxo continua esperando, nada é ligado", TestRetakeForFlow354);
            Run("3.5.4 Fotografar outra rodada: o nome nos Ajustes do fluxo e na janela das fotos, e cabe", TestAnotherRound354);
            Run("3.5.4 Depois: Só esperar a próxima tela direto (sem a lista), o mapa diz, e encadeia uma na outra", TestWaitNextPage354);
            Run("3.5.4 motor: espera a próxima reação em corrente (a de lá só age depois da que a libera; nada roda enquanto espera)", TestWaitNextChain354);
            Run("3.5.4 listas de macro: a da gravação, a da captura e a do Avançado são a do Trocar (ícone, jogo · passos · quando; Gravar no alto), dentro da janela", TestMacroLists354);
            Run("3.5.4 lista de macro dentro da janela: embaixo da caixa, em cima quando não cabe, junto da borda; com o tema da janela", TestMacroListFits354);
        }

        private static void TestMacroListFits354()
        {
            var settings = new Settings { ThemeName = "Claro" };
            var theme = Theme.Resolve(settings);
            var macros = new List<LibraryEntry>();
            for (int i = 0; i < 4; i++)
                macros.Add(new LibraryEntry { Name = "Macro " + i, Path = Path.Combine(Settings.Dir, "Macro " + i + ".json"), Target = "desktop", Steps = 3 + i, AppName = "Jogo" });
            using (var host = new QuietForm { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual, Location = new Point(40, 40), ClientSize = new Size(700, 460) })
            {
                var field = new MacroField { Size = new Size(260, 30) };
                host.Controls.Add(field);
                field.SetMacros(macros, true);
                field.ApplyTheme(theme);
                host.Show();
                PumpFor(60);
                var picker = field.Picker;
                Func<Rectangle> box = delegate { return host.RectangleToClient(field.RectangleToScreen(field.ClientRectangle)); };
                var problems = new List<string>();
                // Room under it: under it, from its left edge.
                field.Location = new Point(40, 30);
                field.OpenList();
                PumpFor(20);
                if (picker.Top < box().Bottom || picker.Left != box().Left) problems.Add("com espaço, a lista não abriu embaixo da caixa: " + picker.Bounds + " (caixa " + box() + ")");
                var tField = typeof(ThemedControl).GetField("T", Hidden);
                if (!ReferenceEquals(tField.GetValue(picker), theme)) problems.Add("a lista não ficou com o tema da janela");
                picker.Close();
                // At the foot of the window: over it.
                field.Location = new Point(40, 400);
                field.OpenList();
                PumpFor(20);
                if (picker.Bottom > box().Top || !host.ClientRectangle.Contains(picker.Bounds)) problems.Add("sem espaço embaixo, a lista não abriu em cima da caixa: " + picker.Bounds + " (caixa " + box() + ")");
                picker.Close();
                // At the right edge: it keeps inside.
                field.Location = new Point(560, 30);
                field.OpenList();
                PumpFor(20);
                if (!host.ClientRectangle.Contains(picker.Bounds)) problems.Add("na borda direita, a lista saiu da janela: " + picker.Bounds + " em " + host.ClientRectangle);
                picker.Close();
                // No room above nor under (a short window): inside it, from the top.
                host.ClientSize = new Size(700, 260);
                field.Location = new Point(40, 110);
                field.OpenList();
                PumpFor(20);
                if (picker.Top < 0 || picker.Top > Dp.Of(field, 8) + 1) problems.Add("numa janela baixa, a lista não ficou no alto dela: " + picker.Bounds + " em " + host.ClientRectangle);
                picker.Close();
                host.Hide();
                Assert(problems.Count == 0, string.Join(" | ", problems.ToArray()));
            }
        }

        // The list's stops from the top, with the keyboard ("novo", the macros'
        // names, "biblioteca").
        private static List<string> Walk354(MacroPicker picker)
        {
            var seen = new List<string>();
            Key(picker, Keys.Home, false);
            for (int i = 0; i < 60; i++)
            {
                string k = picker.KeyboardItem;
                if (seen.Contains(k)) break;   // the foot: the cursor stays
                seen.Add(k);
                Key(picker, Keys.Down, false);
            }
            return seen;
        }

        // A click on the box: the list of Trocar opens inside `host`, with
        // "Gravar um macro novo" on top only where offered, never the
        // Biblioteca, each macro with Trocar's second line; "Luta PC" chosen
        // with the keyboard.
        private static void CheckMacroList354(Form host, MacroField field, bool offersRecord, string label, List<string> problems, Func<bool> hostAsItWas)
        {
            var picker = field.Picker;
            // Esc closes the list, and only the list (the window's own Esc left
            // the step, cancelled the capture or closed the Avançado).
            ClickControl(field);
            PumpFor(40);
            if (!field.ListOpen) { problems.Add(label + ": o clique na caixa não abriu a lista"); return; }
            Key(picker, Keys.Escape, false);
            PumpFor(30);
            if (field.ListOpen) problems.Add(label + ": Esc não fechou a lista");
            if (!hostAsItWas()) { problems.Add(label + ": o Esc da lista agiu na janela (fechou, cancelou ou voltou)"); return; }
            ClickControl(field);
            PumpFor(40);
            if (!field.ListOpen) { problems.Add(label + ": o segundo clique na caixa não abriu a lista"); return; }
            if (picker.Parent != host) problems.Add(label + ": a lista não abriu na própria janela");
            if (!host.ClientRectangle.Contains(picker.Bounds)) problems.Add(label + ": a lista saiu da janela (" + picker.Bounds + " em " + host.ClientRectangle + ")");
            var rows = (System.Collections.IList)typeof(MacroPicker).GetField("_rows", Hidden).GetValue(picker);
            bool subOk = false;
            foreach (var row in rows)
            {
                var e = (LibraryEntry)row.GetType().GetField("Entry").GetValue(row);
                var sub = (string)row.GetType().GetField("Sub").GetValue(row);
                if (e.Name == "Luta PC") subOk = sub == e.Summary() && sub.Contains("passos");
            }
            if (!subOk) problems.Add(label + ": a linha do Luta PC não tem a segunda linha do Trocar (jogo · passos · quando)");
            var stops = Walk354(picker);
            string all = string.Join(",", stops.ToArray());
            if (offersRecord && (stops.Count == 0 || stops[0] != "novo")) problems.Add(label + ": Gravar um macro novo não está no alto: " + all);
            if (!offersRecord && stops.Contains("novo")) problems.Add(label + ": ofereceu gravar um macro novo onde não dá: " + all);
            if (stops.Contains("biblioteca")) problems.Add(label + ": ofereceu a Biblioteca, que daqui não se alcança: " + all);
            if (!stops.Contains("Luta PC") || stops.Contains("Farm Emu")) problems.Add(label + ": a lista não é a dos macros do jogo do principal: " + all);
            if (offersRecord)
            {
                // "Gravar um macro novo" from the list: the box says it.
                Key(picker, Keys.Home, false);
                Key(picker, Keys.Enter, false);
                if (!field.RecordChosen) problems.Add(label + ": Gravar um macro novo, escolhido na lista, não ficou na caixa");
                ClickControl(field);
                PumpFor(40);
                if (!field.ListOpen) { problems.Add(label + ": a lista não abriu de novo"); return; }
            }
            Key(picker, Keys.Home, false);
            for (int i = 0; i < 40 && picker.KeyboardItem != "Luta PC"; i++) Key(picker, Keys.Down, false);
            Key(picker, Keys.Enter, false);
            if (field.ListOpen) problems.Add(label + ": Enter não fechou a lista");
            if (field.Chosen == null || field.Chosen.Name != "Luta PC") problems.Add(label + ": o Luta PC não ficou escolhido na caixa");
        }

        private static void TestMacroLists354()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            MacroLibrary.Ensure();
            SaveMacro(ClientMacro("Principal PC", 3), "Principal PC");
            SaveMacro(ClientMacro("Luta PC", 2), "Luta PC");
            var emu = new Macro { Name = "Farm Emu", Target = "emulator", Resolution = "1280x720", Speed = 1, LoopMode = "infinite" };
            emu.Steps.Add(new Step { X = 100, Y = 100, X2 = 100, Y2 = 100, DelayAfterMs = 80 });
            SaveMacro(emu, "Farm Emu");
            var problems = new List<string>();
            try
            {
                // The recording's Ação step.
                var still = Backdrop(480, 270, 3545);
                var sign = Sticker(90, 40, 3546);
                var rec = StillRound(12, delegate(int t) { var p = CopyOf(still); if (t >= 4 && t <= 6) Paste(p, sign, new Point(160, 60)); return p; }, DateTime.Now);
                string flowPath = FlowLibrary.Save(new Flow { Name = "Fluxo das listas", Main = "Principal PC.json", Recording = rec.Id }, "Fluxo das listas");
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(120);
                    DriveViewer(form, flowPath, null, delegate(RecordingViewer v)
                    {
                        v.GoTo(rec.ShotAt(5000));
                        v.StartCut();
                        v.MarksForTests.Set(new Rectangle(160, 60, 90, 40), null);
                        v.Recount();
                        WaitCount(v, "recorte");
                        v.Next();
                        PumpFor(30);
                        v.ActControl.SelectedIndex = 1;
                        Assert(v.ActMacroControl.Visible, "Rodar um macro não mostrou a caixa do macro");
                        CheckMacroList354(v, v.ActMacroControl, true, "gravação", problems, delegate { return !v.IsDisposed && v.Visible && v.ModeName == "Clicks"; });
                        if (!v.CanSave) problems.Add("gravação: com o Luta PC escolhido na lista, Salvar não ficou ativo");
                        return null;
                    });
                    form.Hide();
                }
                // The capture's Ação step: the bar grows while the list is open.
                var frame = Backdrop(640, 360, 3547);
                Paste(frame, Sticker(70, 34, 3548), new Point(200, 120));
                var req = new CaptureRequest { Title = "Capturar no jogo · Reação 1", What = "a tela", WantClicks = true, ChooseAct = true, Act = "clicks",
                                               Macros = FlowsPage.ActMacros("Principal PC.json"), MaxClicks = 20, Frozen = frame, OfferRecordNew = true };
                RunCapture333(req, new ScriptedView(frame), delegate(CaptureBar bar, FreezeView fz)
                {
                    if (fz == null) return false;
                    fz.Set(new Rectangle(200, 120, 70, 34), new List<Point>());
                    bar.Next();
                    bar.ActControl.SelectedIndex = 1;
                    int closedH = bar.ClientSize.Height;
                    CheckMacroList354(bar, bar.ActMacroControl, true, "captura", problems, delegate { return !bar.IsDisposed && bar.Visible && bar.StageName == "Clicks"; });
                    PumpFor(30);
                    if (bar.ClientSize.Height != closedH) problems.Add("captura: fechada a lista, a barra não voltou à altura dela (" + bar.ClientSize.Height + ", era " + closedH + ")");
                    if (!bar.CanSave) problems.Add("captura: com o Luta PC escolhido na lista, Salvar não ficou ativo");
                    return true;
                });
                // The Avançado.
                var settings = new Settings();
                var theme = Theme.Resolve(settings);
                var macros = new List<LibraryEntry>();
                foreach (var m in MacroLibrary.All()) if (!m.IsAutoClick && !m.Broken && m.Usable && m.IsDesktop) macros.Add(m);
                using (var f = Quiet<ReactionForm>(delegate { return new ReactionForm(theme, settings, 1, new Reaction { Name = "Recompensa" }, macros, null, null, new ReactionFormExtras { MainKind = "desktop" }); }))
                {
                    f.Show();
                    PumpFor(80);
                    var act = PageField<Segmented>(f, "_do");
                    Press345(act, CellCenter345(act, 1));
                    PumpFor(40);
                    var field = PageField<MacroField>(f, "_macro");
                    Assert(OwnVisibleState(field), "Rodar um macro não mostrou a caixa do macro no Avançado");
                    CheckMacroList354(f, field, false, "Avançado", problems, delegate { return !f.IsDisposed && f.Visible; });
                    // Depois' Passa para outro macro: the same list; Esc closes it and
                    // only it, the Depois as it was.
                    var then = PageField<Dropdown>(f, "_then");
                    string before = f.ThenValues[then.SelectedIndex];
                    then.SelectedIndex = f.ThenValues.IndexOf("switch:pick");
                    PumpFor(30);
                    if (!f.ThenPicker.Visible) problems.Add("Avançado: Passa para outro macro não abriu a lista do Trocar");
                    else
                    {
                        if (!f.ClientRectangle.Contains(f.ThenPicker.Bounds)) problems.Add("Avançado: a lista do Passa para saiu da janela: " + f.ThenPicker.Bounds);
                        var stops = Walk354(f.ThenPicker);
                        if (!stops.Contains("Luta PC") || stops.Contains("Farm Emu") || stops.Contains("biblioteca") || stops.Contains("novo"))
                            problems.Add("Avançado: a lista do Passa para não é a dos macros do jogo: " + string.Join(",", stops.ToArray()));
                        Key(f.ThenPicker, Keys.Escape, false);
                        PumpFor(30);
                        if (f.ThenPicker.Visible) problems.Add("Avançado: Esc não fechou a lista do Passa para");
                        if (f.IsDisposed || !f.Visible) { problems.Add("Avançado: o Esc da lista do Passa para fechou a janela"); }
                        else if (f.ThenValues[then.SelectedIndex] != before) problems.Add("Avançado: fechada a lista sem escolha, o Depois mudou (" + f.ThenValues[then.SelectedIndex] + ", era " + before + ")");
                    }
                    ClickControl(PageField<IconButton>(f, "_ok"));
                    PumpFor(30);
                    if (f.Result == null || f.Result.Act != "macro" || f.Result.Macro != "Luta PC.json")
                        problems.Add("Avançado: o OK não guardou o Luta PC escolhido na lista (" + (f.Result == null ? "nada" : f.Result.Act + "/" + f.Result.Macro) + ")");
                }
                Assert(problems.Count == 0, string.Join(" | ", problems.ToArray()));
            }
            finally
            {
                FreshFlows();
                FreshRecordingsDir();
                DeleteMacros("Principal PC", "Luta PC", "Farm Emu");
                ResetFormState();
            }
        }

        private static void TestWaitNextPage354()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    var card = PageField<ReactionCard>(page, "_card");
                    var picker = PageField<MacroPicker>(page, "_picker");
                    int row = map.Rows.FindIndex(x => x.Name == "Recompensa");
                    WorkspaceSelectReaction3510(page, map.Rows[row].Id);
                    Equal("Recompensa", PaneTitle3515(card), "o clique no mapa não escolheu a Recompensa");
                    Equal("continue,restart,watch,switch,stop", string.Join(",", card.ThenValues.ToArray()), "o Depois não tem Só esperar a próxima tela antes de Rodar um macro");
                    Equal("Só esperar a próxima tela", ThenWords36(card, "watch"), "a escolha não diz que só espera");
                    Equal("Rodar um macro…", ThenWords36(card, "switch"), "a escolha de avançar para um macro mudou de nome");
                    // At once, no list.
                    ChooseThen36(card, "watch");
                    Assert(!picker.Visible, "Só esperar a próxima tela abriu a lista dos macros");
                    var f = Flow.Load(path);
                    var r = f.Reactions.Find(x => x.Name == "Recompensa");
                    Assert(r.Then == "switch" && r.Next != null && r.Next.Kind == "watch" && r.Next.Macro == "", "Só esperar a próxima tela não fez a espera: " + TreeText35(f));
                    Equal("Só esperar a próxima tela", ThenWords36(card), "a caixa não mostra a escolha");
                    // The enabled global "Desconectou" is also an exit from this wait.
                    StringContains(card.SayText, "Espera a próxima tela.", "a espera ignorou a saída global");
                    row = map.Rows.FindIndex(x => x.Name == "Recompensa");
                    Equal("Espera a próxima tela", map.Rows[row].Next.Name, "a caixa no mapa não diz Espera a próxima tela");
                    Equal("espera", map.Rows[row].Then, "a linha da reação no mapa não diz o Depois");
                    var node = map.NodeOnScreen(r.Next.Id);
                    Assert(!node.IsEmpty && node.IntersectsWith(map.ClientRectangle), "a caixa da espera não apareceu no mapa na hora: " + node);
                    CheckPage35(form, page, "Fluxos com Só esperar a próxima tela");
                    // Chosen again: nothing changes.
                    byte[] before = File.ReadAllBytes(path);
                    ChooseThen36(card, "watch");
                    Assert(Equal35(before, File.ReadAllBytes(path)), "escolher de novo Só esperar a próxima tela mudou o fluxo");
                    // A chain: the reaction it waits for waits for the next one.
                    f = Flow.Load(path);
                    r = f.Reactions.Find(x => x.Name == "Recompensa");
                    r.Next.SkipGlobals.Add(f.Reactions.Find(x => x.Name == "Desconectou").Id);
                    f.Save(path);
                    page.ShowAgain(path, r.Id);
                    PumpFor(40);
                    StringContains(card.SayText, "Espera a próxima tela, que ainda falta mostrar.", "a espera sem saída não alertou após excluir a reação geral");
                    r.Next.Reactions.Add(Reaction35("Parte 2", "continue"));
                    f.Save(path);
                    string part2 = r.Next.Reactions[0].Id;
                    page.OpenOn(path, part2, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(40);
                    Equal("Parte 2", PaneTitle3515(card), "a página não abriu na Parte 2");
                    Equal("Espera depois de Recompensa", PaneSub3515(card), "a página não abriu na Parte 2 (com o lugar dela)");
                    Equal("Continua esperando", card.ThenWords[0], "o Continua de uma reação da espera falou de um macro");
                    ChooseThen36(card, "watch");
                    f = Flow.Load(path);
                    var p2 = f.FindReaction(part2);
                    Assert(p2.Then == "switch" && p2.Next != null && p2.Next.IsWatch, "a Parte 2 não passou a esperar a próxima: " + TreeText35(f));
                    int row2 = map.Rows.FindIndex(x => x.Name == "Parte 2");
                    Equal("Espera a próxima tela", map.Rows[row2].Next.Name, "a segunda espera não apareceu no mapa");
                    Assert(map.Rows[row2].Next.Depth > map.Rows[row].Next.Depth, "a segunda espera não ficou depois da primeira no mapa");
                    // 3.6: down the map the flow goes on.
                    Assert(map.NodeOnCanvas(p2.Next.Id).Top > map.NodeOnCanvas(r.Next.Id).Top, "a segunda espera não ficou abaixo da primeira no mapa");
                    CheckPage35(form, page, "Fluxos com duas esperas em corrente");
                    // A branch with a macro: its card offers to make it wait, by the
                    // same name; from the Depois, the macro goes and its reactions stay.
                    var nodeCard = PageField<NodeCard>(page, "_nodeCard");
                    string luta = Flow.Load(path).Reactions.Find(x => x.Name == "Tela do chefão").Next.Id;
                    WorkspaceSelectBox3510(page, luta);
                    Assert(OwnVisibleState(nodeCard), "o cartão do Luta do boss não abriu");
                    // 3.5.15: under the card's ⋯, by the same name.
                    nodeCard.OpenMoreMenu(); PumpFor(10);
                    var toWait = nodeCard.MenuShown.Items["watch"];
                    Assert(toWait != null && toWait.Enabled, "o cartão de um nó com macro não ofereceu esperar a próxima tela");
                    Equal("Só esperar, sem rodar macro", toWait.Text, "o item do cartão do nó não usa o nome novo");
                    nodeCard.MenuShown.Close();
                    CheckPage35(form, page, "cartão do nó com Só esperar, sem rodar macro");
                    WorkspaceSelectReaction3510(page, map.Rows.Find(x => x.Name == "Tela do chefão").Id);
                    ChooseThen36(card, "watch");
                    var lutaNow = Flow.Load(path).FindNode(luta);
                    Assert(lutaNow != null && lutaNow.IsWatch && lutaNow.Macro == "", "do Depois, o nó do Luta do boss não passou a esperar");
                    Equal(2, lutaNow.Reactions.Count, "passando a esperar, o nó perdeu as reações dele");
                });
            }
            finally
            {
                FreshFlows();
                DeleteMacros("Enel-Portal", "Luta do boss");
                ResetFormState();
            }
        }

        // A appears: the flow waits for B (nothing runs); C, shown meanwhile,
        // does nothing (it is B's); B acts and the flow waits for C, which
        // acts and goes back to the main.
        private static void TestWaitNextChain354()
        {
            int keptRearm = Player.RearmMs;
            Player.RearmMs = 300;
            var size = new Size(640, 360);
            var view = new ScriptedView(Backdrop(640, 360, 3541));
            var a = Sticker(60, 40, 3542);
            var b = Sticker(60, 40, 3543);
            var c = Sticker(60, 40, 3544);
            var input = new RecordingInput();
            var aR = ReactionOn(0, "A", a, new Point(100, 100), size, Taps(50), input, "switch");
            var wait1 = new FlowRunNode { Id = "w1", Name = "Espera a próxima reação", Watch = true };
            aR.Next = wait1;
            var bR = ReactionOn(1, "B", b, new Point(300, 150), size, Taps(60), input, "switch");
            wait1.Reactions.Add(bR);
            var wait2 = new FlowRunNode { Id = "w2", Name = "Espera a próxima reação", Watch = true };
            bR.Next = wait2;
            wait2.Reactions.Add(ReactionOn(2, "C", c, new Point(450, 250), size, Taps(70), input, "back"));
            var run = new FlowRun { MainName = "Enel-Portal", Main = Taps(1, 2, 3), MainInput = input, CheckEveryMs = 20, Reactions = { aR } };
            var player = new Player { View = view };
            try
            {
                player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return input.Count >= 3; }, 3000), "o principal não começou");
                view.Show("a", a, new Point(100, 100));
                Assert(WaitUntil(delegate { return CountX35(input.Taps, 50) >= 1; }, 3000), "a A não agiu");
                view.Hide("a");
                // Waiting for B: nothing plays, and C (shown) is not looked for yet.
                view.Show("c", c, new Point(450, 250));
                System.Threading.Thread.Sleep(150);
                int quiet = input.Count;
                System.Threading.Thread.Sleep(1000);
                Equal(quiet, input.Count, "esperando a B, algo rodou (ou a C agiu antes da hora): " + TapsText35(input.Taps));
                Equal(0, CountX35(input.Taps, 70), "a C agiu antes da B a liberar");
                view.Show("b", b, new Point(300, 150));
                Assert(WaitUntil(delegate { return CountX35(input.Taps, 60) >= 1; }, 3000), "a B não agiu na espera: " + TapsText35(input.Taps));
                view.Hide("b");
                Assert(WaitUntil(delegate { return CountX35(input.Taps, 70) >= 1; }, 3000), "liberada pela B, a C não agiu: " + TapsText35(input.Taps));
                view.Hide("c");
                // Back in the main, from its first step.
                var taps = input.Taps;
                int at70 = IndexOfX(taps, 70, 0);
                Assert(WaitUntil(delegate { var t = input.Taps; return t.Count > at70 + 1 && t[at70 + 1].X == 1; }, 3000),
                       "depois da C, o fluxo não voltou ao principal do começo: " + TapsText35(input.Taps));
                taps = input.Taps;
                Assert(IndexOfX(taps, 50, 0) < IndexOfX(taps, 60, 0) && IndexOfX(taps, 60, 0) < at70, "a ordem não foi A, B, C: " + TapsText35(taps));
            }
            finally
            {
                player.StopAndWait(3000);
                Player.RearmMs = keptRearm;
            }
        }

        private static void TestAnotherRound354()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            var rec = MakeRecordingAt(DateTime.Now.AddMinutes(-5), 354);
            flow = Flow.Load(path);
            flow.Recording = rec.Id;
            flow.Save(path);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    page.OpenOn(path, null, false);
                    PumpFor(60);
                    var again = FlowRunControl3511<IconButton>(page, "_paneRecord");
                    // 3.6: under "Fotos da rodada" the button says only the verb; read aloud, all of it.
                    Equal("Fotografar outra", again.Caption, "o botão dos Ajustes não diz que fotografa de novo (parecia regravar o macro)");
                    Equal("Fotografar outra rodada", again.AccessibleName, "o botão dos Ajustes não diz, a quem ouve a tela, que é outra RODADA");
                    CheckPage35(form, page, "Ajustes com Fotografar outra rodada");
                    // At minimum width the pane moves below the map, and the
                    // recording command must still be reachable by scrolling.
                    var size = form.Size;
                    form.Size = form.MinimumSize;
                    PumpFor(60);
                    again = FlowRunControl3511<IconButton>(page, "_paneRecord");
                    CheckPage35(form, page, "Ajustes com Fotografar outra rodada, janela na largura mínima");
                    // Compare screen coordinates, including the optional compact
                    // recording chip only when it is actually shown on the map.
                    // 3.5.15: the name pill (Renomear went into the flow's ⋯) and the recording's chip.
                    var chip354 = PageField<Control>(page, "_recButton");
                    var pencil354 = PageField<Control>(page, "_title");
                    Assert(!again.RectangleToScreen(again.ClientRectangle).IntersectsWith(pencil354.RectangleToScreen(pencil354.ClientRectangle)),
                           "na largura mínima, Fotografar outra rodada passou por cima do nome");
                    Assert(!chip354.Visible || !chip354.RectangleToScreen(chip354.ClientRectangle).IntersectsWith(pencil354.RectangleToScreen(pencil354.ClientRectangle)),
                           "na largura mínima, as fotos da rodada passaram por cima do nome");
                    form.Size = size;
                });
                var settings = new Settings();
                using (var v = Quiet<RecordingViewer>(delegate { return new RecordingViewer(Theme.Resolve(settings), settings, rec, path, null, 0); }))
                {
                    Equal("Fotografar outra rodada", ViewerField<IconButton>(v, "_again").Caption, "a janela das fotos não diz que é outra RODADA (parecia regravar o macro)");
                    var banner = typeof(RecordingViewer).GetField("_banner", Hidden).GetValue(v);
                    Equal("Fotografar outra rodada", ((IconButton)banner.GetType().GetField("_again", Hidden).GetValue(banner)).Caption,
                          "o aviso de quando a rodada parou sozinha não diz que é outra RODADA");
                }
            }
            finally
            {
                FreshFlows();
                FreshRecordingsDir();
                DeleteMacros("Enel-Portal", "Luta do boss");
                ResetFormState();
            }
        }

        // Answers the name's question after a take with `answer`; says the
        // slot's file while it was up, the buttons in order and the texts.
        private static bool AnswerName354(MainForm form, string answer, Action act, out string made, out string buttons, out string texts)
        {
            string m = null, b = null, t = null;
            var watch = new System.Windows.Forms.Timer { Interval = 20 };
            watch.Tick += delegate
            {
                foreach (Form f in Application.OpenForms)
                {
                    var box = f as ChoiceForm;
                    if (box == null || !box.Visible) continue;
                    watch.Stop();
                    m = SlotString(Slot(form, 0), "Path");
                    var caps = new List<string>();
                    var said = new List<string> { box.Text };
                    IconButton pick = null;
                    foreach (var c in Tree(box))
                    {
                        var ib = c as IconButton;
                        if (ib != null && ib.Parent == box) { caps.Add(ib.Caption); if (ib.Caption == answer) pick = ib; }
                        var rl = c as RichLabel;
                        if (rl != null) said.Add(rl.Text);
                    }
                    b = string.Join(" · ", caps.ToArray());
                    t = string.Join(" | ", said.ToArray());
                    if (pick != null) ClickControl(pick); else box.Close();
                    return;
                }
            };
            watch.Start();
            try { act(); }
            finally { watch.Stop(); watch.Dispose(); }
            made = m; buttons = b; texts = t;
            return m != null;
        }

        private static bool InTrash354(string made)
        {
            foreach (var e in MacroLibrary.Trashed())
                if (string.Equals(Path.GetFileName(e.Path), Path.GetFileName(made), StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static void TestRetake354()
        {
            ResetFormState();
            string kept = null, old = null, madeAsNew = null;
            string trashDir = MacroLibrary.TrashDir, trashAside = MacroLibrary.TrashDir + " (de lado 354)";
            try
            {
                using (var form = new ConcealedMainForm3521())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    GoTo(form, "controle");
                    FormField<Settings>(form, "_settings").Target = "desktop";
                    // An empty slot, a take: Gravar de novo.
                    InvokeForm(form, "NewMacro", new Type[0]);
                    Record(form, 2);
                    string made, buttons, texts;
                    Assert(AnswerName354(form, "Gravar de novo", delegate { InvokeForm(form, "StopRecording", new Type[0]); }, out made, out buttons, out texts),
                           "a pergunta do nome não veio depois da gravação");
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Opacity = 0;
                    Equal("Gravar de novo · Depois · Salvar nome", buttons, "os botões da pergunta não estão na ordem pedida");
                    StringContains(texts, "Gravar de novo", "a pergunta não diz o que o Gravar de novo faz");
                    StringContains(texts, "Lixeira", "a pergunta não diz para onde vai a gravação");
                    Assert(!string.IsNullOrEmpty(made), "a gravação não estava salva quando a pergunta veio");
                    Assert(!File.Exists(made), "Gravar de novo deixou a gravação na Biblioteca: " + made);
                    Assert(InTrash354(made), "a gravação não foi para a Lixeira (sumiu sem volta?)");
                    Equal("", SlotString(Slot(form, 0), "Path"), "depois do Gravar de novo, a vaga não ficou vazia como antes");
                    Assert(!((Macro)Slot(form, 0).GetType().GetField("Macro").GetValue(Slot(form, 0))).HasContent, "depois do Gravar de novo, a vaga ficou com os passos");
                    Assert(!FormField<bool>(form, "_recording"), "Gravar de novo começou a gravar sozinho (a primeira ação no jogo iria para o macro)");
                    Equal("Gravação descartada", FormField<TextLabel>(form, "lblStatus").Text, "o alto não disse que a gravação foi descartada");
                    StringContains(FormField<TextLabel>(form, "lblInfo").Text, "A gravação foi para a Lixeira. Aperte Gravar (", "a linha não disse como gravar de novo");
                    var slot0 = Slot(form, 0);
                    Assert(!string.Equals(SlotString(slot0, "LastPc"), made, StringComparison.OrdinalIgnoreCase), "a vaga ainda lembra a gravação da Lixeira");
                    // The next take is new again: the question comes, and it stays.
                    Record(form, 3);
                    string made2;
                    Assert(AnswerName354(form, "Depois", delegate { InvokeForm(form, "StopRecording", new Type[0]); }, out made2, out buttons, out texts),
                           "depois do Gravar de novo, a próxima gravação não perguntou o nome (não era mais nova)");
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Opacity = 0;
                    kept = SlotString(Slot(form, 0), "Path");
                    Assert(File.Exists(kept), "a gravação de depois do Gravar de novo não ficou na Biblioteca");
                    Equal(3, Macro.Load(kept).Steps.Count, "a gravação de depois do Gravar de novo não tem os passos dela");

                    // A take over a macro whose copy to the Lixeira failed (saved
                    // as new): Gravar de novo gives the slot that macro back. The
                    // Lixeira here is a file: nothing goes there, and it is said.
                    old = kept;
                    kept = null;
                    if (Directory.Exists(trashDir)) Directory.Move(trashDir, trashAside);
                    File.WriteAllText(trashDir, "");
                    int attempts = FileRetry.Attempts;
                    FileRetry.Attempts = 1;
                    try
                    {
                        Record(form, 2);
                        Assert(AnswerName354(form, "Gravar de novo", delegate { InvokeForm(form, "StopRecording", new Type[0]); }, out madeAsNew, out buttons, out texts),
                               "gravada como nova (a cópia de segurança falhou), a pergunta do nome não veio");
                    }
                    finally { FileRetry.Attempts = attempts; }
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Opacity = 0;
                    Assert(!string.Equals(madeAsNew, old, StringComparison.OrdinalIgnoreCase), "a gravação não foi salva como nova (a prova seria outra)");
                    Equal(old, SlotString(Slot(form, 0), "Path"), "Gravar de novo não devolveu à vaga o macro que ela tinha");
                    Equal(3, ((Macro)Slot(form, 0).GetType().GetField("Macro").GetValue(Slot(form, 0))).Steps.Count, "a vaga voltou sem os passos do macro de antes");
                    Assert(File.Exists(madeAsNew), "sem a Lixeira, a gravação sumiu");
                    StringContains(FormField<TextLabel>(form, "lblInfo").Text, "para a Lixeira: ele continua na Biblioteca", "sem a Lixeira, a linha não disse onde a gravação ficou");
                }
            }
            finally
            {
                if (File.Exists(trashDir)) File.Delete(trashDir);
                if (Directory.Exists(trashAside)) Directory.Move(trashAside, trashDir);
                foreach (var p in new[] { kept, old, madeAsNew })
                    if (!string.IsNullOrEmpty(p) && File.Exists(p)) File.Delete(p);
                ResetFormState();
            }
        }

        private static void TestRetakeForFlow354()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            string luta = flow.Reactions[1].Next.Id;
            string made2 = null;
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    var nodeCard = PageField<NodeCard>(page, "_nodeCard");
                    WorkspaceSelectBox3510(page, luta);
                    Assert(OwnVisibleState(nodeCard), "o cartão do nó não abriu");
                    ChooseNode3515(nodeCard, "more", "record");
                    Assert(form.FlowRecordActive, "a gravação para o fluxo não começou");
                    byte[] before = File.ReadAllBytes(path);
                    Record(form, 2);
                    string made, buttons, texts;
                    Assert(AnswerName354(form, "Gravar de novo", delegate { InvokeForm(form, "StopRecording", new Type[0]); }, out made, out buttons, out texts),
                           "a pergunta do nome não veio depois da gravação para o fluxo");
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Opacity = 0;
                    Assert(form.FlowRecordActive, "Gravar de novo terminou a espera do fluxo (ele devia continuar esperando o macro novo)");
                    Assert(OnPage35(form, "controle"), "Gravar de novo saiu do Controle");
                    Assert(Equal35(before, File.ReadAllBytes(path)), "Gravar de novo ligou algo ao fluxo");
                    Assert(!File.Exists(made) && InTrash354(made), "a gravação para o fluxo não foi para a Lixeira: " + made);
                    Equal("", SlotString(Slot(form, 0), "Path"), "a vaga emprestada não ficou vazia para a próxima gravação");
                    Assert(!FormField<bool>(form, "_recording"), "Gravar de novo começou a gravar sozinho");
                    Equal("Macro novo para o fluxo", FormField<TextLabel>(form, "lblStatus").Text, "o alto não disse que o fluxo ainda espera o macro novo");
                    StringContains(FormField<TextLabel>(form, "lblInfo").Text, "A gravação foi para a Lixeira. Aperte Gravar (", "a linha não disse que a gravação saiu e como gravar outra");
                    Equal("Para Farm do boss | Vai rodar na etapa 2, depois de Tela do chefão.", ForFlow352(form), "o cartão não disse que o fluxo ainda espera o macro novo");
                    Assert(OwnVisibleState(FormField<IconButton>(form, "btnBackToFlow")), "o Voltar ao fluxo sumiu com o fluxo esperando");
                    // The next take goes on as ever: named after the flow, and the
                    // wait ends (tied or said why not).
                    Record(form, 2);
                    Assert(AnswerName354(form, "Depois", delegate { InvokeForm(form, "StopRecording", new Type[0]); }, out made2, out buttons, out texts),
                           "a segunda gravação para o fluxo não perguntou o nome");
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Opacity = 0;
                    Assert(!form.FlowRecordActive, "a gravação depois do Gravar de novo não terminou a espera do fluxo");
                    Assert(OnPage35(form, "fluxos"), "a gravação depois do Gravar de novo não voltou à página Fluxos");
                    Assert(File.Exists(MacroLibrary.PathFor("Farm do boss - Tela do chefão")), "a gravação depois do Gravar de novo não ficou na Biblioteca com o nome do fluxo");
                });
            }
            finally
            {
                string p = MacroLibrary.PathFor("Farm do boss - Tela do chefão");
                if (File.Exists(p)) File.Delete(p);
                FreshFlows();
                DeleteMacros("Enel-Portal", "Luta do boss");
                ResetFormState();
            }
        }

        private static class Z354
        {
            [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
            [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
            // Is `a` above `b` in the z-order (walking up from b)?
            public static bool Above(IntPtr a, IntPtr b)
            {
                for (IntPtr h = GetWindow(b, 3 /* GW_HWNDPREV */); h != IntPtr.Zero; h = GetWindow(h, 3))
                    if (h == a) return true;
                return false;
            }
            public static bool TopMost(IntPtr h) { return (GetWindowLong(h, -20) & 0x8) != 0; }
        }

        private static void TestAdvancedAboveTopmost354()
        {
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            var r = Reaction35("Aviso", "continue");
            // The main window as the user has it: always on top (Configurações ›
            // Janela). Transparent: the z-order is the same, and no test window
            // shows on the screen.
            using (var owner = new Form { TopMost = true, Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(0, 0), Size = new Size(900, 760) })
            {
                owner.Show();
                PumpFor(40);
                Assert(Z354.TopMost(owner.Handle), "a janela dona não ficou por cima (a prova não valeria)");
                // Before its window exists it is laid out on the screen under
                // the mouse; here a short one (as a second screen would be).
                ReactionForm.AreaBeforeShownForTests = delegate { return new Rectangle(0, 0, 1366, 400); };
                ReactionForm f;
                try { f = new ReactionForm(theme, settings, 1, r, new List<LibraryEntry>(), null, null, new ReactionFormExtras()); }
                finally { ReactionForm.AreaBeforeShownForTests = null; }
                bool madeEarly = f.IsHandleCreated;
                int bodyBefore = f.Body.Height;
                // Placed with its bottom past the screen's usable area: once its
                // window exists (OnLoad), it is laid out on its own screen, inside it.
                var wa = Screen.PrimaryScreen.WorkingArea;
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(wa.Left + 20, wa.Bottom - 40);
                string seen = null;
                Rectangle shownAt = Rectangle.Empty, area = Rectangle.Empty;
                int bodyShown = 0;
                var t = new Timer { Interval = 200 };
                t.Tick += delegate
                {
                    t.Stop();
                    try
                    {
                        seen = (Z354.Above(f.Handle, owner.Handle) ? "acima" : "ATRÁS") + " da dona; por cima: " + Z354.TopMost(f.Handle) + "; visível: " + f.Visible;
                        shownAt = f.Bounds;
                        area = Screen.FromControl(f).WorkingArea;
                        bodyShown = f.Body.Height;
                    }
                    finally { f.Close(); }
                };
                t.Start();
                f.ShowDialog(owner);
                t.Dispose();
                f.Dispose();
                Assert(seen != null && seen.StartsWith("acima"), "o Avançado abriu atrás da janela principal que fica por cima: " + (seen ?? "nada visto") +
                       (madeEarly ? " (a janela dele foi feita antes de ser mostrada, sem dona)" : ""));
                Assert(!madeEarly, "o Avançado fez a janela antes de ser mostrado (sem dona, ela fica atrás da principal que fica por cima)");
                Assert(bodyShown > bodyBefore, "mostrado, o Avançado não refez o arranjo na tela em que está (o meio ficou com " + bodyShown + " px, como na tela de 400 px: " + bodyBefore + ")");
                Assert(area.Contains(shownAt), "o Avançado posto com o pé fora da área útil da tela não voltou para dentro dela: " + shownAt + " em " + area);
            }
        }

        // Shows the window as the app does (what runs between making it and
        // ShowDialog, then ShowDialog over the main window); answers where it
        // opened, and whether its window existed before.
        private static string OpensAbove354(Form owner, Func<Form> make, Action<Form> before)
        {
            var f = make();
            try
            {
                if (before != null) before(f);
                bool madeEarly = f.IsHandleCreated;
                string seen = null;
                var t = new Timer { Interval = 150 };
                t.Tick += delegate
                {
                    t.Stop();
                    try { seen = Z354.Above(f.Handle, owner.Handle) ? "acima" : "ATRÁS"; }
                    finally { f.DialogResult = DialogResult.Cancel; f.Close(); }
                };
                t.Start();
                f.ShowDialog(owner);
                t.Dispose();
                return (seen ?? "nada visto") + (madeEarly ? " (a janela foi feita antes de ser mostrada)" : "");
            }
            finally { f.Dispose(); }
        }

        private static void TestDialogsAboveTopmost354()
        {
            FreshFlows();
            FreshRecordingsDir();
            MacroLibrary.Ensure();
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            var rec = StillRound(2, delegate(int t) { return Backdrop(320, 180, 3541 + t); }, DateTime.Now);
            string path = FlowLibrary.Save(new Flow { Name = "Acima 354", Recording = rec.Id }, "Acima 354");
            using (var owner = new Form { TopMost = true, Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(0, 0), Size = new Size(900, 760) })
            using (var overlay = new OverlayForm())
            {
                owner.Show();
                PumpFor(40);
                Assert(Z354.TopMost(owner.Handle), "a janela dona não ficou por cima (a prova não valeria)");
                // Each window, and what the app does before ShowDialog.
                Action<Form> center = delegate(Form f)
                {
                    f.StartPosition = FormStartPosition.Manual;
                    f.Location = new Point(owner.Left + (owner.Width - f.Width) / 2, owner.Top + (owner.Height - f.Height) / 2);
                };
                var cases = new List<KeyValuePair<string, KeyValuePair<Func<Form>, Action<Form>>>>();
                Action<string, Func<Form>, Action<Form>> add = delegate(string name, Func<Form> make, Action<Form> before)
                {
                    cases.Add(new KeyValuePair<string, KeyValuePair<Func<Form>, Action<Form>>>(name, new KeyValuePair<Func<Form>, Action<Form>>(make, before)));
                };
                add("pergunta (ChoiceForm)", delegate { return Quiet<ChoiceForm>(delegate { return new ChoiceForm(theme, settings, "Pergunta", "Um texto.", new[] { "Cancelar", "Seguir" }, null, null, null); }); },
                    delegate(Form f) { ((ChoiceForm)f).PlaceOver(owner); });
                add("folha da rodada (RoundSheet)", delegate { return Quiet<RoundSheet>(delegate { return new RoundSheet(theme, settings, new SheetInfo { FlowName = "F", MainTitle = "O macro joga" }); }); },
                    delegate(Form f) { ((RoundSheet)f).PlaceOver(owner); });
                add("tecla (KeyPickForm)", delegate { return Quiet<KeyPickForm>(delegate { return new KeyPickForm(theme, settings, "Tecla", "", false, delegate(int m, uint k) { return null; }); }); },
                    delegate(Form f) { ((KeyPickForm)f).PlaceOver(owner); });
                add("resultado do ensaio (RehearsalResultForm)", delegate { return Quiet<RehearsalResultForm>(delegate { return new RehearsalResultForm(theme, settings, "F", "Ensaio", new List<RehearsalRow>(), null); }); },
                    center);
                add("Avançado (ReactionForm)", delegate { return Quiet<ReactionForm>(delegate { return new ReactionForm(theme, settings, 1, new Reaction(), new List<LibraryEntry>(), null, null); }); },
                    center);
                add("procurar este botão (StepFindForm)", delegate { return Quiet<StepFindForm>(delegate { return new StepFindForm(theme, settings, 1, null, null, null); }); },
                    center);
                add("gravação (RecordingViewer)", delegate { return Quiet<RecordingViewer>(delegate { return new RecordingViewer(theme, settings, rec, path, null, 0); }); },
                    null);
                add("passos (EditorForm)", delegate { return Quiet<EditorForm>(delegate { return new EditorForm(new Macro { Target = "desktop" }, null, overlay, theme, settings, delegate { return (RenderSurface)null; }, null); }); },
                    delegate(Form f) { ((EditorForm)f).MacroLabel = "Macro"; center(f); });
                var wrong = new List<string>();
                foreach (var c in cases)
                {
                    string where = OpensAbove354(owner, c.Value.Key, c.Value.Value);
                    Console.WriteLine("    " + c.Key + ": " + where);
                    if (where != "acima") wrong.Add(c.Key + ": " + where);
                }
                Assert(wrong.Count == 0, "abriram atrás da janela principal que fica por cima (ou foram feitas antes): " + string.Join(" · ", wrong.ToArray()));
            }
        }

        private static Macro Main354(string target, int top, int height, params int[] ys)
        {
            var m = new Macro { Name = "M", Target = target, Resolution = "1280x" + height, WindowTop = top, WindowHeight = height, WindowWidth = 1280 };
            foreach (int y in ys) m.Steps.Add(new Step { X = 100, Y = y, X2 = 100, Y2 = y });
            return m;
        }

        private static void TestBarPlacesTop354()
        {
            // The edge: the bottom only when the clicks are mostly high.
            var keys = Main354("desktop", 23, 705);
            keys.Steps.Add(new Step { KeyVk = 65, KeyName = "A" });
            keys.Steps.Add(new Step { KeyVk = 87, KeyName = "W" });
            Assert(!BarPlacement.ClicksMostlyHigh(keys), "um principal só de teclas (como o do EVENTO FOGO) mandou a faixa para baixo");
            Assert(!BarPlacement.ClicksMostlyHigh(Main354("desktop", 23, 705, 650, 660, 100)), "com os cliques mais embaixo, a faixa foi para baixo");
            Assert(!BarPlacement.ClicksMostlyHigh(Main354("desktop", 23, 705, 350, 380)), "com os cliques só no meio, a faixa foi para baixo");
            Assert(!BarPlacement.ClicksMostlyHigh(Main354("desktop", 23, 705, 100, 650)), "com tantos em cima quanto embaixo, a faixa foi para baixo");
            Assert(BarPlacement.ClicksMostlyHigh(Main354("desktop", 23, 705, 60, 90, 650)), "com os cliques mais em cima, a faixa não foi para baixo");
            Assert(BarPlacement.ClicksMostlyHigh(Main354("emulator", 0, 720, 50, 70)), "no emulador, com os cliques em cima, a faixa não foi para baixo");
            Assert(!BarPlacement.ClicksMostlyHigh(Main354("emulator", 0, 720, 650, 700)), "no emulador, com os cliques embaixo, a faixa foi para baixo");

            // The user's screen: 1366x768, taskbar 40 px; the game maximized
            // (its client from y=23 to the taskbar).
            var wa = new Rectangle(0, 0, 1366, 728);
            var game = new Rectangle(0, 23, 1366, 705);
            var size = new Size(600, 120);
            const int m = 12;
            var none = new List<PointF>();
            int covered;
            // The person plays (not over the game first): no room outside, the top inside.
            var p = BarPlacement.Choose(size, game, wa, m, false, false, none, Rectangle.Empty, out covered);
            Equal(game.Top + m, p.Top, "com o jogo na tela toda e você jogando, a faixa não ficou no topo do jogo");
            Equal((1366 - 600) / 2, p.Left, "a faixa não ficou no meio");
            // Over the game (the main plays, out of the photos): the top inside.
            p = BarPlacement.Choose(size, game, wa, m, true, false, none, Rectangle.Empty, out covered);
            Equal(game.Top + m, p.Top, "sobre o jogo, a faixa não ficou no topo");
            // Clicks mostly high: the bottom inside.
            p = BarPlacement.Choose(size, game, wa, m, true, true, none, Rectangle.Empty, out covered);
            Equal(game.Bottom - 120 - m, p.Top, "com os cliques em cima, a faixa não foi para baixo");
            // A click under the top place: the bottom, covering none.
            var high = new List<PointF> { new PointF(0.5f, 0.08f) };
            p = BarPlacement.Choose(size, game, wa, m, true, false, high, Rectangle.Empty, out covered);
            Equal(game.Bottom - 120 - m, p.Top, "com um clique sob o topo, a faixa não desviou para baixo");
            Equal(0, covered, "desviada, a faixa ainda cobre um clique");
            // A window with room above and below: above it (was below).
            var win = new Rectangle(300, 250, 700, 300);
            p = BarPlacement.Choose(size, win, wa, m, false, false, none, Rectangle.Empty, out covered);
            Equal(win.Top - m - 120, p.Top, "com espaço acima do jogo, a faixa não foi para cima dele");
            // No room above: below it.
            var atTop = new Rectangle(300, 40, 700, 300);
            p = BarPlacement.Choose(size, atTop, wa, m, false, false, none, Rectangle.Empty, out covered);
            Equal(atTop.Bottom + m, p.Top, "sem espaço acima do jogo, a faixa não foi para baixo dele");
            // Clicks mostly high and room both ways: below it.
            p = BarPlacement.Choose(size, win, wa, m, false, true, none, Rectangle.Empty, out covered);
            Equal(win.Bottom + m, p.Top, "com os cliques em cima, fora do jogo a faixa não foi para baixo dele");
            // The game's place unknown: the top of the screen, in the middle.
            Equal(new Point((1366 - 600) / 2, m), BarPlacement.Unknown(size, wa, m), "sem saber onde está o jogo, a faixa não foi para o topo da tela");
        }

        // The two bars as they open: "Eu jogo" never runs the main, even if
        // its saved clicks are high (which would put an automatic run's bar at
        // the bottom). The game occupies the whole screen.
        private static void TestBarsOnTopLive354()
        {
            var rig = new TakeRig("Fluxo do topo 354", 10, false);
            MainForm.ShowViewerForTests = delegate(RecordingViewer v) { return null; };
            try
            {
                // The game on the whole screen, and the main recorded on it as
                // it is (else the app first offers to size the window back).
                rig.Game.Bounds = Screen.PrimaryScreen.WorkingArea;
                Application.DoEvents();
                WindowGeometrySnapshot geo;
                Assert(WindowGeometry.TryCapture(rig.Game.Handle, out geo), "não consegui medir o jogo de teste");
                var client = geo.ClientBounds;
                var keys = rig.Main.Clone();
                keys.Steps.Clear();
                keys.Steps.Add(new Step { KeyVk = 65, KeyName = "A", DelayAfterMs = 200 });
                keys.Steps.Add(new Step { KeyVk = 87, KeyName = "W", DelayAfterMs = 200 });
                keys.Steps.Add(new Step { X = client.Left + client.Width / 2, Y = client.Top + client.Height / 8,
                                          X2 = client.Left + client.Width / 2, Y2 = client.Top + client.Height / 8, DelayAfterMs = 200 });
                keys.WindowLeft = client.Left;
                keys.WindowTop = client.Top;
                keys.WindowWidth = client.Width;
                keys.WindowHeight = client.Height;
                keys.Resolution = client.Width + "x" + client.Height;
                Assert(BarPlacement.ClicksMostlyHigh(keys), "a prova de Eu jogo não tem o clique alto que antes mandava a faixa para baixo");
                SaveMacro(keys, "Principal 331");
                var flow = Flow.Load(rig.FlowPath);
                var r = new Reaction { Name = "Aviso", Act = "none", Then = "continue" };
                r.Images.Add(ImageOfSticker(Sticker(60, 30, 5), new Point(100, 100), new Size(640, 360)));
                flow.Reactions.Add(r);
                flow.Save(rig.FlowPath);
                rig.Answer = delegate { return 1; };   // "Eu jogo"
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    Application.DoEvents();
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, rig.SlotPath);
                    IPageHost host = form;
                    string why;

                    // The recording's bar.
                    Assert(host.RecordRound(rig.FlowPath, out why), "a gravação não começou: " + why);
                    var take = ActiveTake(form);
                    Assert(take != null, "a gravação não abriu");
                    Assert(!(bool)take.GetType().GetField("MainPlays").GetValue(take), "\"Eu jogo\" virou o principal jogando (a prova seria outra)");
                    var bar = TakeBarOf(take);
                    int margin = bar.LogicalToDeviceUnits(12);
                    Equal(client.Top + margin, bar.Top, "a faixa da gravação não abriu no topo do jogo (" + bar.Bounds + " no jogo " + client + ")");
                    // The game's place unknown: the top of the screen.
                    UnknownArea354(take, delegate
                    {
                        var wa = Screen.FromControl(bar).WorkingArea;
                        Equal(new Point(wa.Left + (wa.Width - bar.Width) / 2, wa.Top + margin), bar.Location,
                              "sem saber onde está o jogo, a faixa da gravação não foi para o topo da tela");
                    });
                    CallHidden(take, "Stop");
                    Assert(PumpUntil(delegate { return ActiveTake(form) == null; }, 10000), "a gravação não terminou");

                    // The rehearsal's bar.
                    Assert(host.Rehearse(rig.FlowPath, out why), "o teste não começou: " + why);
                    var active = FormField<object>(form, "_activeRehearsal");
                    Assert(active != null, "o ensaio não abriu");
                    var rbar = (RehearsalBar)active.GetType().GetField("_bar", Hidden).GetValue(active);
                    Assert(rbar != null && !rbar.IsDisposed, "a faixa do ensaio não abriu");
                    Equal(client.Top + margin, rbar.Top, "a faixa do ensaio não abriu no topo do jogo (" + rbar.Bounds + " no jogo " + client + ")");
                    UnknownArea354(active, delegate
                    {
                        var wa = Screen.FromControl(form).WorkingArea;
                        Equal(new Point(wa.Left + (wa.Width - rbar.Width) / 2, wa.Top + margin), rbar.Location,
                              "sem saber onde está o jogo, a faixa do ensaio não foi para o topo da tela");
                    });
                    var said = AnswerSummary("", delegate { InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 0); }, 5000);
                    Assert(PumpUntil(delegate { return FormField<object>(form, "_activeRehearsal") == null; }, 10000), "o ensaio não terminou");
                    form.Hide();
                }
            }
            finally { rig.Dispose(); }
        }

        // Runs `check` with the session not knowing where the game is (as an
        // emulator not found), placed again; then as it was.
        private static void UnknownArea354(object session, Action check)
        {
            var t = session.GetType();
            var desktop = t.GetField("_desktop", Hidden);
            var area = t.GetField("_area", Hidden);
            var areaAt = t.GetField("_areaAt", Hidden);
            object d = desktop.GetValue(session), a = area.GetValue(session), at = areaAt.GetValue(session);
            desktop.SetValue(session, false);
            area.SetValue(session, null);
            areaAt.SetValue(session, DateTime.MinValue);
            try { CallHidden(session, "Place"); check(); }
            finally
            {
                desktop.SetValue(session, d);
                area.SetValue(session, a);
                areaAt.SetValue(session, DateTime.MinValue);
                CallHidden(session, "Place");
            }
        }
    }
}
