using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.5 (28/09/2026): the page of a flow with branches. The map as a tree
    // (a column per level, a branch's macro in the middle of its own fan), the
    // card of a branch's macro, Depois as a box with the macros' names (chosen
    // with the mouse, the lesson of 3.4.5), the globals first, and the
    // reaction's window with Passa para and Vale no fluxo todo.
    internal static partial class RegressionTests
    {
        private static void RunBranches35UiTests()
        {
            Run("3.5 mapa: uma coluna por nível, o nó no meio das reações dele, nada se cruza; sem ramificação, cada lugar como antes", TestMapTree35);
            Run("3.5 mapa: o teclado anda na ordem da tela passando pelos nós; clique e Enter no nó e no + dele", TestMapKeysTree35);
            Run("3.5 página: globais primeiro, título com o caminho, Depois com os nomes, ↑↓ só no próprio grupo", TestPageTree35);
            Run("3.5 página: Passa para outro macro, escolhido com o mouse, abre a lista (só do mesmo tipo) e cria o nó; Esc não muda nada", TestPageSwitchMouse35);
            Run("3.5 página: cartão do nó (Trocar, Só olhar, reação nova nele, o máximo, remover perguntando); Depois que tira a ramificação pergunta", TestPageNodeCard35);
            Run("3.5 Avançado: o mesmo Depois, Passa para com Só olhar, Vale no fluxo todo move a reação e é recusado além de 12", TestReactionAdvanced35);
            Run("3.5 fotos: a página com ramificações, o cartão do nó, o Depois aberto e o Avançado (só com MT_FOTOS35)", TestPhotos35);
            Run("3.5 arquivo: fluxo danificado diz o motivo ao rodar, na página, ao importar e ao renomear um macro", TestDamagedSays35);
            Run("3.5 página: um nó que vira Só olhar troca o Recomeça das reações dele; um Recomeça de antes aparece como é", TestWatchOnly35);
            Run("3.5 página: limites ditos como limites (20 níveis antes da lista; 200 reações); mapa grande começa do principal; saída incompleta não conta; nó sem macro", TestLimitsSaid35);
            Run("3.5 desempenho: a página com 200 reações com foto, preencher e desenhar (só com MT_PERF35)", TestPerf35);
        }

        // Measured, not asserted: how long the page takes to fill the map of
        // 200 reactions (each with its picture and the recording's photo) and
        // to draw it at a few zooms. Written to the file MT_PERF35 names.
        private static void TestPerf35()
        {
            string outFile = Environment.GetEnvironmentVariable("MT_PERF35");
            if (string.IsNullOrEmpty(outFile)) return;
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            SaveMacro(ClientMacro("Enel-Portal", 3), "Enel-Portal");
            SaveMacro(ClientMacro("Luta do boss", 400), "Luta do boss");   // a macro of a real size
            var still = Backdrop(480, 270, 95);
            var rec = StillRound(30, delegate(int t) { return CopyOf(still); }, DateTime.Now.AddMinutes(-3));
            var flow = Full200();
            flow.Recording = rec.Id;
            int k = 0;
            foreach (var r in flow.AllReactions()) { r.SourceRecording = rec.Id; r.SourceMs = 1000 * (k++ % 29); }
            FlowLibrary.Save(flow, "Cheio");
            var lines = new List<string>();
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    lines.Add("mapa " + map.Width + "×" + map.Height + ", " + map.Rows.Count + " linhas");
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 0; i < 5; i++) CallHidden(page, "FillMap");
                    lines.Add("preencher o mapa (cada mudança), média de 5: " + sw.ElapsedMilliseconds / 5 + " ms");
                    // A whole change as ↑/↓ or Depois makes it: the flow read again,
                    // the recording, the macros, the map, the card.
                    string some = map.Rows[3].Id;
                    sw.Restart();
                    for (int i = 0; i < 5; i++) CallHidden(page, "Refresh", some);
                    lines.Add("uma mudança inteira (Refresh, 16 ramificações Só olhar), média de 5: " + sw.ElapsedMilliseconds / 5 + " ms");
                    // The same with the 16 branches running a macro each (read from its file).
                    var g2 = Flow.Load(FlowLibrary.PathFor("Cheio"));
                    foreach (var n in g2.AllNodes()) { n.Kind = "macro"; n.Macro = "Luta do boss.json"; }
                    FlowLibrary.SaveOver(g2, FlowLibrary.PathFor("Cheio"));
                    CallHidden(page, "Refresh", some);
                    sw.Restart();
                    for (int i = 0; i < 5; i++) CallHidden(page, "Refresh", some);
                    lines.Add("uma mudança inteira (Refresh, 16 ramificações de macro), média de 5: " + sw.ElapsedMilliseconds / 5 + " ms");
                    using (var bmp = new Bitmap(map.Width, map.Height))
                    {
                        Action<string> paint = delegate(string what)
                        {
                            map.DrawToBitmap(bmp, new Rectangle(0, 0, map.Width, map.Height));
                            sw.Restart();
                            for (int i = 0; i < 5; i++) map.DrawToBitmap(bmp, new Rectangle(0, 0, map.Width, map.Height));
                            lines.Add("desenhar " + what + " (" + map.ZoomPercent + "%), média de 5: " + sw.ElapsedMilliseconds / 5 + " ms");
                        };
                        map.Fit();
                        paint("ajustado");
                        var mid = new Point(map.Width / 2, map.Height / 2);
                        map.ZoomAt(mid, 0.4 / (map.ZoomPercent / 100.0));
                        paint("a 40%");
                        map.ZoomAt(mid, 1.0 / (map.ZoomPercent / 100.0));
                        paint("a 100%");
                    }
                });
            }
            finally
            {
                File.WriteAllLines(outFile, lines.ToArray());
                FreshFlows();
                FreshRecordingsDir();
                DeleteMacros("Enel-Portal", "Luta do boss");
            }
        }

        // 200 reactions (the most a flow holds), in 16 "Só olhar" branches,
        // with room left by the 12 at once: 11 on the main, 9 in R0.4's branch.
        private static Flow Full200()
        {
            var f = new Flow { Name = "Cheio", Main = "Enel-Portal.json" };
            for (int i = 0; i < 11; i++)
            {
                var r = Reaction35("R" + i, "switch");
                r.Next = new FlowNode { Kind = "watch" };
                for (int k = 0; k < 12; k++) r.Next.Reactions.Add(Reaction35("R" + i + "." + k, "continue"));
                f.Reactions.Add(r);
            }
            for (int k = 0; k < 5; k++)
            {
                var x = f.Reactions[0].Next.Reactions[k];
                x.Then = "switch";
                x.Next = new FlowNode { Kind = "watch" };
                for (int j = 0; j < (k < 4 ? 12 : 9); j++) x.Next.Reactions.Add(Reaction35("S" + k + "." + j, "continue"));
            }
            return f;
        }

        private static void TestLimitsSaid35()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            SaveMacro(ClientMacro("Enel-Portal", 3), "Enel-Portal");
            SaveMacro(ClientMacro("Luta do boss", 2), "Luta do boss");
            string deepPath = FlowLibrary.Save(DeepFlow35(20), "Fundo");
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    var card = PageField<ReactionCard>(page, "_card");
                    var picker = PageField<MacroPicker>(page, "_picker");
                    MapComplete3515(page);   // 3.5.15: the complete map's 21 levels
                    // Too big even at 20%: the map starts from the main macro (a
                    // centred one cut it off on the left).
                    Assert(map.CanvasWidth * 0.2 * map.DeviceDpi / 96.0 > map.Width, "o mapa de 21 níveis coube inteiro: a prova não é a do mapa grande");
                    Assert(map.MainOnScreen.Left >= 0 && map.MainOnScreen.Right <= map.Width, "o mapa grande demais cortou o principal: " + map.MainOnScreen + " num mapa de " + map.Width);
                    // At the 20th level, Passa para is refused before its list, in words.
                    ClickMap(map, map.CenterOfRow(map.Rows.FindIndex(x => x.Name == "Nível 20")));
                    Equal("Nível 20", map.Rows.Find(x => x.Id == map.Selected).Name, "o clique não escolheu o último nível");
                    byte[] before = File.ReadAllBytes(deepPath);
                    ChooseInBox35(card.ThenControl, card.ThenValues.IndexOf("switch"));
                    Assert(!picker.Visible, "a lista do Passa para abriu no 20º nível");
                    Equal("Não dá: o fluxo passaria a ter mais de 20 níveis.", PageField<TextLabel>(page, "_msg").Text, "a página não disse o limite");
                    Equal("back:", card.ThenValues[card.ThenControl.SelectedIndex], "o Depois não voltou ao que era");
                    Assert(Equal35(before, File.ReadAllBytes(deepPath)), "a recusa mudou o fluxo");
                    // Any change past a limit: said as the limit, never as a damaged flow.
                    var change = typeof(FlowsPage).GetMethod("Change", BindingFlags.Instance | BindingFlags.NonPublic, null,
                                                             new[] { typeof(Func<Flow, string>), typeof(string).MakeByRefType() }, null);
                    Func<Flow, string> deeper = delegate(Flow f)
                    {
                        var last = f.AllReactions().Find(x => x.Name == "Nível 20");
                        last.Then = "switch";
                        last.BackTo = "";
                        last.Next = new FlowNode { Kind = "watch" };
                        return null;
                    };
                    var args = new object[] { deeper, null };
                    Assert(!(bool)change.Invoke(page, args), "uma mudança que passa de 20 níveis foi salva");
                    Equal("Não dá: o fluxo passaria a ter mais de 20 níveis.", (string)args[1], "a mudança recusada não disse o limite");
                    Assert(Equal35(before, File.ReadAllBytes(deepPath)), "a mudança recusada mexeu no fluxo");
                    // A change that returns nothing (Action), past a limit: said too.
                    var changeAction = typeof(FlowsPage).GetMethod("Change", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(Action<Flow>) }, null);
                    PageField<TextLabel>(page, "_msg").Text = "";
                    Assert(!(bool)changeAction.Invoke(page, new object[] { (Action<Flow>)delegate(Flow f) { deeper(f); } }), "uma mudança sem retorno que passa de 20 níveis foi salva");
                    Equal("Não dá: o fluxo passaria a ter mais de 20 níveis.", PageField<TextLabel>(page, "_msg").Text, "a mudança sem retorno recusada não disse o limite");
                    Assert(Equal35(before, File.ReadAllBytes(deepPath)), "a mudança sem retorno recusada mexeu no fluxo");
                    // The keyboard brings its item into the view that does not fit,
                    // from the automatic view (Ajustar; the person's own already moves):
                    // End (the main's +), then up through the branches' + to the 20th
                    // level's, far to the right. Every step in view.
                    map.Fit();
                    map.Focus();
                    Key(map, Keys.End, false);
                    var visited = new List<string>();
                    for (int i = 0; i <= 20; i++)
                    {
                        var ring = map.KeyboardOnScreen;
                        visited.Add(map.KeyboardItem);
                        Assert(!ring.IsEmpty && ring.Left >= 0 && ring.Right <= map.Width && ring.Top >= 0 && ring.Bottom <= map.Height,
                               "no passo " + i + " (" + map.KeyboardItem + "), o teclado foi a um item fora da vista: " + ring + " num mapa de " + map.Width + "x" + map.Height);
                        Key(map, Keys.Up, false);
                    }
                    var deepest = map.Rows.Find(x => x.Name == "Nível 19").Next;
                    Assert(visited.Contains("a:" + deepest.Id), "o teclado não chegou ao + do 20º nível: " + string.Join(",", visited.ToArray()));
                });

                // 200 in the whole flow: "+" off on the map, said when asked.
                FreshFlows();
                string fullPath = FlowLibrary.Save(Full200(), "Cheio");
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    Assert(!map.AddEnabled, "com 200 reações (e 11 no principal), o + do principal continuou valendo");
                    Equal("Máximo de 200 reações no fluxo", map.AddText, "o + do principal não disse o máximo do fluxo");
                    Equal(200, Flow.Load(fullPath).AllReactions().Count, "o fluxo cheio não tem 200 reações");
                    var node = map.Rows.Find(x => x.Next != null && x.Name == "R0.4").Next;   // 9 of its own: room there
                    Assert(!node.AddEnabled, "com 200 reações, o + de uma ramificação com lugar nela continuou valendo");
                    Equal("Máximo de 200 reações no fluxo", node.AddText, "o + da ramificação não disse o máximo do fluxo");
                    byte[] before = File.ReadAllBytes(fullPath);
                    CallHidden(page, "DoAddReaction", "");
                    Equal("O fluxo já tem 200 reações, o máximo de um fluxo.", PageField<TextLabel>(page, "_msg").Text, "a página não disse o máximo do fluxo");
                    Assert(Equal35(before, File.ReadAllBytes(fullPath)), "pedir mais uma mudou o fluxo");
                });

                // "Gravar um novo" tying a new branch past 60 (made meanwhile on
                // the page): said as the limit, the flow untouched.
                FreshFlows();
                var sixty = new Flow { Name = "Sessenta", Main = "Enel-Portal.json" };
                for (int i = 0; i < 12; i++)
                {
                    var r = Reaction35("R" + i, "switch");
                    r.Next = new FlowNode { Kind = "watch" };
                    var at = r;
                    for (int k = 1; k < 5; k++)
                    {
                        var x = Reaction35("R" + i + "." + k, "switch");
                        x.Next = new FlowNode { Kind = "watch" };
                        at.Next.Reactions.Add(x);
                        at = x;
                    }
                    at.Next.Reactions.Add(Reaction35("Folha " + i, "continue"));
                    sixty.Reactions.Add(r);
                }
                string sixtyPath = FlowLibrary.Save(sixty, "Sessenta");
                var leaf = sixty.AllReactions().Find(x => x.Name == "Folha 0");
                var tie = typeof(MainForm).GetMethod("TieToFlow", BindingFlags.Static | BindingFlags.NonPublic);
                var tieArgs = new object[] { new FlowRecordTarget { FlowPath = sixtyPath, FlowName = "Sessenta", Part = "switch", ReactionId = leaf.Id, What = "Folha 0", Desktop = true },
                                             "Luta do boss.json", ClientMacro("Luta do boss", 2), null };
                byte[] sixtyBefore = File.ReadAllBytes(sixtyPath);
                Equal("Não dá: o fluxo passaria a ter mais de 60 ramificações.", (string)tie.Invoke(null, tieArgs), "ligar a 61ª ramificação não disse o limite");
                Assert(Equal35(sixtyBefore, File.ReadAllBytes(sixtyPath)), "a recusa mexeu no fluxo");
                // Through the whole way (Gravar um novo, the take saved): said as the limit, once.
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    string whyNot;
                    Assert(((IPageHost)form).RecordForFlow((FlowRecordTarget)tieArgs[0], out whyNot), "a gravação para a 61ª ramificação não começou: " + whyNot);
                    SaveTakeAsGame35(form, 2);
                    InvokeForm(form, "FinishFlowRecord", new Type[0]);
                    string note = PageField<TextLabel>(page, "_msg").Text;
                    StringContains(note, "ficou na Biblioteca, mas não foi ligado ao fluxo: o fluxo passaria a ter mais de 60 ramificações.", "o aviso do limite ao ligar o macro novo");
                    Assert(!note.Contains("Não dá"), "o aviso ao ligar repetiu o Não dá: " + note);
                    Assert(Equal35(sixtyBefore, File.ReadAllBytes(sixtyPath)), "a recusa ao ligar mexeu no fluxo");
                });
                DeleteMacros("Sessenta");

                // A branch whose only way out is incomplete keeps the flow there
                // (the run leaves that reaction out): said. A branch with no
                // macro chosen yet is "o macro daqui" in its reactions' words.
                FreshFlows();
                var stay = new Flow { Name = "Fica", Main = "Enel-Portal.json" };
                var into = Reaction35("Entra", "switch");
                into.Next = new FlowNode { Kind = "macro", Macro = "Luta do boss.json" };
                var end = Reaction35("Fim", "back");
                end.Images.Clear();
                into.Next.Reactions.Add(end);
                into.Next.Reactions.Add(Reaction35("Fica", "continue"));
                var other = Reaction35("Outra", "switch");
                other.Next = new FlowNode { Kind = "macro", Macro = "" };
                other.Next.Reactions.Add(Reaction35("Dentro", "continue"));
                stay.Reactions.Add(into);
                stay.Reactions.Add(other);
                FlowLibrary.Save(stay, "Fica");
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    var nodeCard = PageField<NodeCard>(page, "_nodeCard");
                    var card = PageField<ReactionCard>(page, "_card");
                    ClickMap(map, map.CenterOfNode(into.Next.Id));
                    StringContains(nodeCard.SayText, "Nenhuma reação completa tira o fluxo daqui: ele fica no Luta do boss até parar.",
                                   "a saída incompleta (que a rodada deixa de fora) contou como saída");
                    ClickMap(map, map.CenterOfRow(map.Rows.FindIndex(x => x.Name == "Dentro")));
                    Equal("Continuar com o macro daqui", card.ThenControl.Items[0], "o Nada de um nó sem macro");
                    Equal("Recomeça o macro daqui", card.ThenControl.Items[1], "o Recomeça de um nó sem macro");
                });
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss"); }
        }

        // The reason a damaged flow is refused reaches the person wherever it
        // is read: the run, the page, an import, a macro's rename.
        private static void TestDamagedSays35()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                // Damaged by hand (the app never writes it): a global that restarts.
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = Flow.MaxFlowFileBytes, RecursionLimit = 100 };
                var broken = flow.Clone();
                broken.Reactions[0].Then = "restart";
                broken.Reactions[0].Next = null;
                var root = (Dictionary<string, object>)ser.DeserializeObject(File.ReadAllText(path));
                root[Flow.BranchedKey] = ((Dictionary<string, object>)ser.DeserializeObject(ser.Serialize(broken)))["Reactions"];
                string damaged = ser.Serialize(root);
                const string why = "Fluxo danificado: reação \"Desconectou\" vale no fluxo todo e recomeça.";

                // An import says it (not just "ilegível").
                List<string> missing;
                var bundle = (Dictionary<string, object>)ser.DeserializeObject(FlowLibrary.ExportBundle(flow, out missing));
                bundle["Flow"] = damaged;
                string said = null;
                try { FlowLibrary.ImportBundle(ser.Serialize(bundle)); } catch (Exception ex) { said = ex.Message; }
                StringContains(said ?? "importou", why, "a importação não disse o motivo");

                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    GoTo(form, "controle");
                    var args = new object[] { path, null };
                    Assert((bool)InvokeForm(form, "LoadFlowIntoSelected", new[] { typeof(string), typeof(string).MakeByRefType() }, args), "o fluxo não entrou na vaga: " + args[1]);
                    File.WriteAllText(path, damaged, new System.Text.UTF8Encoding(false));
                    // The run: refused, with why.
                    InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 0);
                    Equal(why, FormField<TextLabel>(form, "lblInfo").Text, "a rodada não disse o motivo");
                    // The recording's window, opened or asked to choose: with why.
                    var host = (IPageHost)form;
                    host.OpenRecording(path, null, "");
                    Equal("Não consegui ler o fluxo. " + why, FormField<TextLabel>(form, "lblInfo").Text, "abrir a gravação não disse o motivo");
                    string pickWhy;
                    Assert(host.PickInRecording(path, Reaction35("x", "continue"), form, out pickWhy) == null, "escolher na gravação de um fluxo danificado abriu");
                    Equal("Não consegui ler o fluxo. " + why, pickWhy, "escolher na gravação não disse o motivo");
                    // A rename of a macro it may use: which flow, and why.
                    said = null;
                    try { FlowLibrary.RetargetMacro(FlowLibrary.MacroPath("Luta do boss.json"), FlowLibrary.MacroPath("Luta 2.json")); }
                    catch (Exception ex) { said = ex.Message; }
                    StringContains(said ?? "renomeou", Path.GetFileName(path) + ": " + why, "renomear o macro não disse qual fluxo e por quê");
                    // The page: the reason, beside "Arquivo ilegível".
                    GoTo(form, "fluxos");
                    var msg = PageField<TextLabel>(page, "_msg");
                    StringContains(msg.Text, why, "a página não disse o motivo");
                    Assert(OwnVisibleState(msg), "o motivo não ficou à vista na página");
                });
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss"); }
        }

        // Pictures for the person and the report, only when MT_FOTOS35 names a folder.
        private static void TestPhotos35()
        {
            string dir = Environment.GetEnvironmentVariable("MT_FOTOS35");
            if (string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    form.Size = new Size(form.LogicalToDeviceUnits(1180), form.LogicalToDeviceUnits(820));
                    page.Relayout();
                    PumpFor(120);
                    var map = PageField<FlowMap>(page, "_map");
                    var card = PageField<ReactionCard>(page, "_card");
                    Action<string> shot = delegate(string name)
                    {
                        PumpFor(60);
                        using (var b = new Bitmap(form.Width, form.Height))
                        {
                            form.DrawToBitmap(b, new Rectangle(0, 0, form.Width, form.Height));
                            b.Save(Path.Combine(dir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                        }
                    };
                    shot("1-fluxo-com-ramificacoes");
                    ClickMap(map, map.CenterOfRow(3));
                    shot("2-reacao-da-luta");
                    ClickMap(map, map.CenterOfNode(flow.Reactions[1].Next.Id));
                    shot("3-cartao-do-no");
                    ClickMap(map, map.CenterOfRow(2));
                    // Every reaction now uses the same full editor above the map.
                    var drop = card.ThenControl;
                    drop.Focus();
                    ClickControl(drop);
                    PumpFor(60);
                    var menu = (ContextMenuStrip)typeof(Dropdown).GetField("_menu", Hidden345).GetValue(drop);
                    try
                    {
                        menu.Items[2].Select();
                        PumpFor(40);
                        var all = Rectangle.Union(form.Bounds, menu.Bounds);
                        using (var b = new Bitmap(all.Width, all.Height))
                        using (var fb = new Bitmap(form.Width, form.Height))
                        using (var mb = new Bitmap(menu.Width, menu.Height))
                        {
                            form.DrawToBitmap(fb, new Rectangle(0, 0, form.Width, form.Height));
                            menu.DrawToBitmap(mb, new Rectangle(0, 0, menu.Width, menu.Height));
                            using (var g = Graphics.FromImage(b))
                            {
                                g.Clear(Color.FromArgb(38, 42, 48));
                                g.DrawImageUnscaled(fb, form.Left - all.Left, form.Top - all.Top);
                                g.DrawImageUnscaled(mb, menu.Left - all.Left, menu.Top - all.Top);
                            }
                            b.Save(Path.Combine(dir, "4-depois-aberto.png"), System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                    finally { menu.Close(); PumpFor(20); }
                    map.ZoomAt(map.CenterOfNode(flow.Reactions[1].Next.Id), 1.8);
                    shot("5-zoom-na-luta");
                    // The global up close, with details deliberately collapsed.
                    if (PageField<bool>(page, "_detailsOpen")) ClickControl(PageField<IconButton>(page, "_detailsToggle"));
                    map.Focus();
                    Key(map, Keys.End, false);
                    Key(map, Keys.Up, false);
                    map.Fit();
                    PumpFor(30);
                    map.ZoomAt(map.CenterOfRow(0), 3.2);
                    shot("7-global-de-perto");
                });
                var settings = new Settings();
                var theme = Theme.Resolve(settings);
                var place = new ReactionPlace { Here = "Luta do boss", Path = "Enel-Portal › Luta do boss", Number = 1, Count = 2 };
                place.Backs.Add(new KeyValuePair<string, string>("", "Enel-Portal"));
                var macros = new List<LibraryEntry>();
                foreach (var m in MacroLibrary.All()) if (!m.IsAutoClick && !m.Broken && m.Usable) macros.Add(m);
                var r = flow.Reactions[1].Next.Reactions[0];
                using (var f = Quiet<ReactionForm>(delegate { return new ReactionForm(theme, settings, 1, r, macros, null, null,
                                                       new ReactionFormExtras { FlowName = "Farm do boss", MainName = "Enel-Portal", Place = place, MainKind = "desktop" }); }))
                {
                    f.Show();
                    PumpFor(120);
                    using (var b = new Bitmap(f.Width, f.Height))
                    {
                        f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height));
                        b.Save(Path.Combine(dir, "6-avancado-da-reacao.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss"); }
        }

        // ---------------- the map alone ----------------

        // The main's fan (a global first), a branch at level 1 with two
        // reactions, one of which passes to a "Só olhar" at level 2.
        private static FlowMap TreeMap35(Size size)
        {
            var map = new FlowMap { Size = size, MainName = "Enel-Portal", MainSub = "macro principal · 3 passos", MainLoop = "repete até parar" };
            var luta = new MapNode { Id = "n1", Name = "Luta do boss", Sub = "macro · 2 passos", Loop = "repete até sair" };
            var olhar = new MapNode { Id = "n2", Name = "Só olhar", Sub = "nenhum macro roda aqui", Loop = "só olha, nada roda", Watch = true };
            map.Rows.Add(new MapRow { Id = "g", Number = 1, Name = "Desconectou", Global = true, Act = "nada", Then = "continua", Mark = RowMark.Ok });
            map.Rows.Add(new MapRow { Id = "a", Number = 1, Name = "Tela do chefão", Act = "1 clique", Next = luta, Mark = RowMark.Warn });
            map.Rows.Add(new MapRow { Id = "c", Number = 1, Name = "Boss derrotado", Act = "nada", Then = "↩ Enel-Portal", Node = "n1" });
            map.Rows.Add(new MapRow { Id = "d", Number = 2, Name = "Derrota", Act = "nada", Node = "n1", Next = olhar });
            map.Rows.Add(new MapRow { Id = "e", Number = 1, Name = "Tela inicial", Act = "nada", Then = "↩ Enel-Portal", Node = "n2" });
            map.Rows.Add(new MapRow { Id = "b", Number = 2, Name = "Recompensa", Act = "1 clique", Then = "continua" });
            return map;
        }

        private static void TestMapTree35()
        {
            // The cut of a text that does not fit, found by halves: where the
            // old one, character by character, cut it.
            var fit = typeof(FlowMap).GetMethod("FitText", BindingFlags.Static | BindingFlags.NonPublic);
            using (var probe = new Bitmap(10, 10))
            using (var g = Graphics.FromImage(probe))
            using (var font = new Font("Segoe UI", 9f))
                foreach (var text in new[] { "Rodar o Luta do boss com um nome bem longo", "a b c d e f g", "Clica em 3 pontos marcados", "x", "ab  " })
                    for (float w = 2; w < 280; w += 5)
                    {
                        string old = text;
                        if (g.MeasureString(text, font).Width > w)
                        {
                            old = text.Substring(0, 1) + "…";
                            for (int n = text.Length - 1; n > 1; n--)
                            {
                                string cut = text.Substring(0, n).TrimEnd() + "…";
                                if (g.MeasureString(cut, font).Width <= w) { old = cut; break; }
                            }
                        }
                        Equal(old, (string)fit.Invoke(null, new object[] { g, text, font, w }), "o corte por metades não é o de antes (\"" + text + "\", " + w + ")");
                    }
            using (var map = TreeMap35(new Size(900, 520)))
            {
                int band = FlowMap.CanvasW;
                Equal(3 * band, map.CanvasWidth, "o mapa não ficou com uma coluna por nível");
                var n1 = map.NodeOnCanvas("n1");
                var n2 = map.NodeOnCanvas("n2");
                Equal(14f + band, n1.X, "o nó da Luta não abriu a segunda coluna");
                Equal(14f + 2 * band, n2.X, "o Só olhar não abriu a terceira coluna");
                foreach (int i in new[] { 0, 1, 5 }) Equal(240f, map.RowOnCanvas(i).X, "a reação " + map.Rows[i].Name + " saiu da coluna do principal");
                foreach (int i in new[] { 2, 3 }) Equal(240f + band, map.RowOnCanvas(i).X, "a reação " + map.Rows[i].Name + " saiu da coluna da Luta");
                Equal(240f + 2 * band, map.RowOnCanvas(4).X, "a Tela inicial saiu da coluna do Só olhar");
                // The row that passes on and the macro in front of it, on one line.
                Func<RectangleF, float> mid = delegate(RectangleF r) { return r.Top + r.Height / 2; };
                Assert(Math.Abs(mid(map.RowOnCanvas(1)) - mid(n1)) < 0.6f, "a Tela do chefão e a Luta não ficaram na mesma altura (" + mid(map.RowOnCanvas(1)) + " e " + mid(n1) + ")");
                Assert(Math.Abs(mid(map.RowOnCanvas(3)) - mid(n2)) < 0.6f, "a Derrota e o Só olhar não ficaram na mesma altura");
                // A macro in the middle of its own fan: from its first row's
                // band to the end of its "new" row's.
                float m = (map.RowH - map.PillH) / 2f;
                float addMargin = (map.AddRowH - map.AddPillH) / 2f;
                float top = map.RowOnCanvas(2).Top - m, bottom = map.NodeAddOnCanvas("n1").Top - addMargin + map.AddRowH;
                Assert(Math.Abs(mid(n1) - (top + bottom) / 2) < 0.6f, "a Luta não ficou no meio das reações dela (" + mid(n1) + ", faixa de " + top + " a " + bottom + ")");
                // Nothing crosses anything, and all of it is inside the canvas.
                var boxes = new List<KeyValuePair<string, RectangleF>>
                {
                    new KeyValuePair<string, RectangleF>("principal", map.MainOnCanvas),
                    new KeyValuePair<string, RectangleF>("Luta", n1),
                    new KeyValuePair<string, RectangleF>("Só olhar", n2),
                    new KeyValuePair<string, RectangleF>("+ da Luta", map.NodeAddOnCanvas("n1")),
                    new KeyValuePair<string, RectangleF>("+ do Só olhar", map.NodeAddOnCanvas("n2"))
                };
                for (int i = 0; i < map.Rows.Count; i++) boxes.Add(new KeyValuePair<string, RectangleF>(map.Rows[i].Name, map.RowOnCanvas(i)));
                var canvas = new RectangleF(0, 0, map.CanvasWidth, map.CanvasH);
                for (int i = 0; i < boxes.Count; i++)
                {
                    Assert(canvas.Contains(boxes[i].Value), boxes[i].Key + " saiu do mapa: " + boxes[i].Value + " em " + canvas);
                    for (int j = i + 1; j < boxes.Count; j++)
                        Assert(!boxes[i].Value.IntersectsWith(boxes[j].Value), boxes[i].Key + " cruza " + boxes[j].Key + ": " + boxes[i].Value + " e " + boxes[j].Value);
                }
                // Drawn: the one that passes on has its line to the macro instead
                // of what comes after; each row ends inside its own column.
                using (var bmp = new Bitmap(map.Width, map.Height)) map.DrawToBitmap(bmp, new Rectangle(0, 0, map.Width, map.Height));
                StringContains(map.RowParts(1), "next", "a Tela do chefão não desenhou a linha até a Luta");
                Assert(!map.RowParts(1).Contains("then"), "a Tela do chefão desenhou um Depois além da linha: " + map.RowParts(1));
                StringContains(map.RowParts(1), "mark", "a Tela do chefão perdeu a marca do ensaio");
                StringContains(map.RowParts(2), "then", "o Boss derrotado não disse que volta");
                for (int i = 0; i < map.Rows.Count; i++)
                {
                    int level = i == 4 ? 2 : i == 2 || i == 3 ? 1 : 0;
                    float end = map.Rows[i].Next != null ? 14 + (level + 1) * band - 24 : (level + 1) * band;
                    Assert(map.RowRight(i) > level * band + 240 && map.RowRight(i) <= end,
                           "a linha " + map.Rows[i].Name + " acaba em " + map.RowRight(i) + ", fora da coluna dela (até " + end + ")");
                }
                Assert(map.ZoomPercent >= 20, "o mapa inteiro coube abaixo de 20%: " + map.ZoomPercent + "%");
                // Ajustar frames the three levels: all of it on the map.
                map.ZoomAt(new Point(400, 300), 2);
                map.Fit();
                var client = new RectangleF(0, 0, map.Width, map.Height);
                foreach (var seen in new[] { map.MainOnScreen, map.NodeOnScreen("n2"), map.RowOnScreen(4), map.RowOnScreen(5), map.NodeAddOnScreen("n2") })
                    Assert(client.Contains(seen), "Ajustar não enquadrou os três níveis: " + seen + " num mapa de " + map.Size);
            }
            // With no branch every place is the 3.4's: the rows one under the
            // other, the main macro in the middle, one column.
            foreach (int n in new[] { 0, 3, Flow.MaxReactions })
            {
                using (var map = new FlowMap { Size = new Size(900, 520), Dense = n > 5, MainName = "Principal" })
                {
                    for (int i = 0; i < n; i++) map.Rows.Add(new MapRow { Id = "r" + i, Number = i + 1, Name = "R" + i, Act = "nada", Then = "continua" });
                    int rowH = map.RowH, pillH = map.PillH;
                    Equal(n == 0 ? 240 + 232 + 14 : FlowMap.CanvasW, map.CanvasWidth, "sem ramificação, o mapa reservou uma coluna invisível (" + n + " reações)");
                    Equal(14 * 2 + Math.Max(64, n * rowH + map.AddRowH), map.CanvasH, "sem ramificação, a altura não corresponde às reações e à criação compacta (" + n + " reações)");
                    for (int i = 0; i < n; i++)
                        Equal(new RectangleF(240, 14 + i * rowH + (rowH - pillH) / 2f, 232, pillH), map.RowOnCanvas(i), "sem ramificação, a reação " + (i + 1) + " mudou de lugar");
                    Equal(new RectangleF(14, (float)(14 + Math.Max(0, (n * rowH + map.AddRowH - 64) / 2.0)), 184, 64), map.MainOnCanvas, "sem ramificação, o principal não ficou centrado nas reações e criação compacta (" + n + " reações)");
                }
            }
        }

        private static void TestMapKeysTree35()
        {
            ResetFormState();
            using (var form = new QuietForm { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual,
                                              Location = new Point(40, 40), ClientSize = new Size(900, 520) })
            {
                var map = TreeMap35(new Size(900, 520));
                var said = new List<string>();
                // As the page does: the keyboard on a reaction chooses it.
                map.RowSelected += delegate(string id) { map.Selected = id; map.SelectedNode = null; };
                map.RowClicked += delegate(string id) { said.Add("reação " + id); };
                map.NodeClicked += delegate(string id) { said.Add("nó " + id); };
                map.NodeAddClicked += delegate(string id) { said.Add("nova em " + id); };
                map.AddClicked += delegate { said.Add("nova no principal"); };
                map.MainClicked += delegate { said.Add("principal"); };
                form.Controls.Add(map);
                form.Show();
                PumpFor(80);
                map.Focus();
                PumpFor(20);
                Key(map, Keys.Home, false);
                Equal("main", map.KeyboardItem, "Home não foi para o principal");
                var walked = new List<string>();
                for (int i = 0; i < 12; i++)
                {
                    Key(map, Keys.Down, false);
                    walked.Add(map.KeyboardItem);
                }
                Equal("r:0,r:1,n:n1,r:2,r:3,n:n2,r:4,a:n2,a:n1,r:5,add,add", string.Join(",", walked.ToArray()),
                      "↓ não andou na ordem da tela (cada nó depois da reação que passa para ele, com as reações dele e o + dele)");
                Equal("b", map.Selected, "o teclado numa reação não a escolheu");
                // Enter on a branch's macro and on its "new" row.
                Key(map, Keys.Up, false);
                Key(map, Keys.Up, false);
                Equal("a:n1", map.KeyboardItem, "↑ não voltou para o + da Luta");
                Key(map, Keys.Enter, false);
                Key(map, Keys.Home, false);
                Key(map, Keys.Down, false);
                Key(map, Keys.Down, false);
                Key(map, Keys.Down, false);
                Equal("n:n1", map.KeyboardItem, "↓ não chegou à Luta");
                Key(map, Keys.Enter, false);
                Equal("nova em n1|nó n1", string.Join("|", said.ToArray()), "Enter no + e no nó não fizeram o que um clique faz");
                // The mouse: the node, its + and a reaction of the second column.
                said.Clear();
                ClickMap(map, map.CenterOfNode("n1"));
                ClickMap(map, map.CenterOfNodeAdd("n2"));
                ClickMap(map, map.CenterOfRow(2));
                Equal("nó n1|nova em n2|reação c", string.Join("|", said.ToArray()), "o clique no nó, no + dele ou numa reação da segunda coluna não chegou");
                // A branch that is full: its + does nothing, and the keyboard skips it.
                map.Rows[1].Next.AddEnabled = false;
                map.Invalidate();
                said.Clear();
                ClickMap(map, map.CenterOfNodeAdd("n1"));
                Equal(0, said.Count, "o + de uma ramificação cheia respondeu ao clique");
                Key(map, Keys.End, false);
                var back = new List<string>();
                for (int i = 0; i < 11; i++) { Key(map, Keys.Up, false); back.Add(map.KeyboardItem); }
                Assert(!back.Contains("a:n1"), "o teclado parou no + de uma ramificação cheia: " + string.Join(",", back.ToArray()));
                // Zoomed in, the keyboard brings a macro far to the right into view.
                map.ZoomAt(new Point(20, 60), 5);   // 3.5.1: the wider band fits smaller
                Assert(map.ZoomPercent >= 150, "o zoom não aproximou (" + map.ZoomPercent + "%): a prova não valeria");
                Assert(!map.ClientRectangle.Contains(Point.Round(map.NodeOnScreen("n2").Location)), "o Só olhar já estava à vista: a prova não valeria");
                Key(map, Keys.Home, false);
                for (int i = 0; i < 6; i++) Key(map, Keys.Down, false);
                Equal("n:n2", map.KeyboardItem, "↓ não chegou ao Só olhar");
                var seen = map.NodeOnScreen("n2");
                Assert(seen.Left >= 0 && seen.Right <= map.Width && seen.Top >= 0 && seen.Bottom <= map.Height,
                       "o teclado no Só olhar não o trouxe para a vista: " + seen + " num mapa de " + map.Size);
                form.Hide();
            }
        }

        // ---------------- the page ----------------

        private static string BossFlowPath35(out Flow flow)
        {
            FreshFlows();
            FreshRecordingsDir();
            SaveMacro(ClientMacro("Enel-Portal", 3), "Enel-Portal");
            SaveMacro(ClientMacro("Luta do boss", 2), "Luta do boss");
            flow = BossFlow35();
            return FlowLibrary.Save(flow, "Farm do boss");
        }

        private static List<string> Names35(FlowMap map)
        {
            var list = new List<string>();
            foreach (var r in map.Rows) list.Add(r.Name);
            return list;
        }

        // A form's page, shown, with this flow (the only one).
        private static void WithFlowsPage35(Action<MainForm, FlowsPage> test)
        {
            MainForm.ShowViewerForTests = delegate(RecordingViewer v) { return null; };
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    GoTo(form, "fluxos");
                    test(form, (FlowsPage)PageOf(form, "fluxos"));
                    GoTo(form, "controle");
                    form.Hide();
                }
            }
            finally
            {
                MainForm.ShowViewerForTests = null;
                FlowsPage.EditReactionForTests = null;
                FlowsPage.CaptureForTests = null;
            }
        }

        private static void CheckPage35(MainForm form, FlowsPage page, string label)
        {
            PumpFor(30);
            CheckLayout(form, label);
            CheckPageMargins(page, label);
            Equal(0, page.MaxOffset, "a página Fluxos rola (" + label + ")");
            var c = PageField<ReactionCard>(page, "_card");
            if (c.Visible)
                Assert(c.ThenControl.Width > 0 && ((ICutCheck)c.ThenControl).CutReport() == null,
                       "o Depois ficou cortado (" + label + "): " + ((ICutCheck)c.ThenControl).CutReport());
        }

        private static void TestPageTree35()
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
                    // The globals first (looked for first), each branch's
                    // reactions after the one that passes to it.
                    Equal("Desconectou,Tela inicial,Tela do chefão,Boss derrotado,Derrota,Recompensa", string.Join(",", Names35(map).ToArray()),
                          "o mapa não mostrou a árvore na ordem da tela");
                    Assert(map.Rows[0].Global && !map.Rows[2].Global, "a global não veio marcada (ou outra veio)");
                    Equal("1,1,1,1,2,2", string.Join(",", map.Rows.ConvertAll(x => x.Number.ToString()).ToArray()),
                          "os números não são os de cada lista (as globais, o principal, cada nó)");
                    StringContains(PageField<TextLabel>(page, "_titleSub").Text, "6 reações", "o alto da página não contou as reações de todos os nós");
                    Equal("volta ao Enel-Portal ↩", map.Rows[3].Then, "o Boss derrotado não disse que volta ao principal");   // 3.5.1: the card's words
                    Assert(map.Rows[2].Next != null && map.Rows[2].Next.Name == "Luta do boss" && map.Rows[0].Next != null && map.Rows[0].Next.Watch,
                           "as ramificações não vieram para o mapa");
                    Equal("repete até sair", map.Rows[2].Next.Loop, "o nó da Luta não disse que repete");
                    Equal("espera, nada roda", map.Rows[0].Next.Loop, "o nó Só olhar não disse que só olha");
                    // 3.5.9: on the line (after the Tela do chefão, step 1), it says the step it comes after.
                    Equal("Após etapa 1 · 2 comandos", map.Rows[2].Next.Sub, "o nó da Luta não disse o que é (depois de qual passo, quantos passos)");
                    // Chosen first: the first on the map (the global).
                    Equal("Desconectou", PaneTitle3515(card), "o painel não é o da global Desconectou"); StringContains(PaneSub3515(card), "No fluxo todo", "o topo do painel da global não disse que ela vale no fluxo todo");
                    Equal("continue,watch,switch,back:,stop", string.Join(",", card.ThenValues.ToArray()), "o Depois da global não tem as escolhas dela (sem Recomeça)");
                    Equal("Passa para uma espera ▶", card.ThenControl.Items[card.ThenControl.SelectedIndex], "o Depois da global não disse para onde ela passa");
                    Equal("Volta ao Enel-Portal ↩", card.ThenControl.Items[card.ThenValues.IndexOf("back:")], "a volta da global não disse o nome do principal");
                    StringContains(card.SayText, "passa para uma espera", "a frase da global não disse o Só olhar");
                    CheckPage35(form, page, "Fluxos com ramificações, a global escolhida");

                    // The globals' group is named on the map, and its heading says
                    // they are looked at first.
                    var caption = map.GlobalsCaptionOnCanvas;
                    Assert(!caption.IsEmpty && caption.Top >= 0 && caption.Bottom <= map.RowOnCanvas(0).Top,
                           "o grupo Em todo o fluxo não ficou em cima da primeira global: " + caption + " / " + map.RowOnCanvas(0));
                    Equal("prioridade entre reações elegíveis · gerais antes das locais, de cima para baixo", map.HeadText, "o alto do mapa não disse a ordem com as globais");

                    // ↑/↓ on the closed Depois open its list: no step acts by itself
                    // (a step to Passa para opened the list of macros, one on a
                    // branch asked to take it out).
                    byte[] beforeArrows = File.ReadAllBytes(path);
                    int was = card.ThenControl.SelectedIndex;
                    card.ThenControl.Focus();
                    Key(card.ThenControl, Keys.Down, false);
                    Assert(card.ThenControl.MenuOpen, "↓ na caixa fechada do Depois não abriu a lista");
                    Equal(was, card.ThenControl.SelectedIndex, "↓ na caixa fechada mudou o Depois");
                    Assert(Equal35(beforeArrows, File.ReadAllBytes(path)), "↓ na caixa fechada salvou o fluxo");
                    ((ContextMenuStrip)typeof(Dropdown).GetField("_menu", Hidden345).GetValue(card.ThenControl)).Close();
                    PumpFor(30);
                    // The same on Faz: ←/→ move a cursor and Enter chooses (a step
                    // onto "Rodar um macro" opened its list, Esc put the choice
                    // back, and the arrows never got to "Nada").
                    var act = card.ActControl;
                    var picker = PageField<MacroPicker>(page, "_picker");
                    Equal(2, act.SelectedIndex, "a global não começou em Nada");
                    act.Focus();
                    Key(act, Keys.Left, false);
                    Assert(!picker.Visible, "← no Faz, passando por Rodar um macro, abriu a lista");
                    Equal(1, act.KeyboardCursor, "← não levou o cursor a Rodar um macro");
                    Key(act, Keys.Left, false);
                    Equal(2, act.SelectedIndex, "as setas mudaram o Faz sem Enter");
                    Assert(Equal35(beforeArrows, File.ReadAllBytes(path)), "as setas no Faz salvaram o fluxo");
                    Key(act, Keys.Enter, false);
                    Equal("clicks", Flow.Load(path).Reactions[0].Act, "Enter no Clicar não escolheu");
                    Key(card.ActControl, Keys.End, false);
                    Key(card.ActControl, Keys.Enter, false);
                    Assert(!picker.Visible, "a volta a Nada pelas setas abriu a lista");
                    Equal("none", Flow.Load(path).Reactions[0].Act, "End e Enter não voltaram a Nada");

                    // A reaction of the global's "Só olhar": the path hangs from
                    // "Em todo o fluxo"; nothing to continue or start again there.
                    ClickMap(map, map.CenterOfRow(1));
                    Equal("Tela inicial", PaneTitle3515(card), "o painel não é o da Tela inicial"); StringContains(PaneSub3515(card), "espera", "o caminho da ramificação da global não saiu de Em todo o fluxo");
                    Equal("continue,watch,switch,back:,stop", string.Join(",", card.ThenValues.ToArray()), "o Depois de uma reação do Só olhar ofereceu Recomeça");
                    Equal("Continuar esperando", card.ThenControl.Items[0], "o Nada do Só olhar falou de um macro");
                    ClickMap(map, map.CenterOfNode(flow.Reactions[0].Next.Id));
                    Equal("Nova reação para esperar aqui", PageField<IconButton>(PageField<NodeCard>(page, "_nodeCard"), "_add").AccessibleName, "o cartão do Só olhar chamou-o de macro");   // 3.5.15: the caption is Nova reação ▾
                    StringContains(ReactionCard.SayFor(Reaction35("x", "continue"), new ReactionPlace { Here = "Só olhar", HereWatch = true }, false),
                                   "não clica nem muda de caminho, e o fluxo continua como estava.", "a frase de uma reação do Só olhar falou de um macro que segue");   // 3.5.15 (I4)
                    Assert(!ReactionCard.SayFor(Reaction35("x", "continue"), new ReactionPlace { Here = "Só olhar", HereWatch = true }, false).Contains("segue"), "a frase de uma reação do Só olhar disse que um macro segue");
                    ClickMap(map, map.CenterOfRow(0));

                    // A branch's reaction: the way to it in the title, its Depois with the names.
                    ClickMap(map, map.CenterOfRow(3));
                    Equal("Boss derrotado", PaneTitle3515(card), "o painel não é o da Boss derrotado"); StringContains(PaneSub3515(card), "Luta do boss", "o topo do painel não disse a caixa da reação");
                    Equal("continue,restart,watch,switch,back:,stop", string.Join(",", card.ThenValues.ToArray()), "o Depois de uma reação da Luta");
                    Equal("Continuar com o Luta do boss", card.ThenControl.Items[0], "o Nada não disse o macro do nó");
                    Equal("Recomeça o Luta do boss", card.ThenControl.Items[1], "o Recomeça não disse o macro do nó");
                    Equal("Volta ao Enel-Portal ↩", card.ThenControl.Items[card.ThenControl.SelectedIndex], "a volta escolhida não é a do arquivo");
                    StringContains(card.SayText, "volta ao Enel-Portal, do primeiro passo", "a frase não disse a volta");
                    Equal("prioridade 1 de 2", OrderText3515(card), "a ordem não é a da lista da Luta");
                    CheckPage35(form, page, "Fluxos com uma reação da Luta escolhida");
                    // ↓ in its own list.
                    ClickControl(OrderButton3515(card, false));
                    var f = Flow.Load(path);
                    Equal("Derrota,Boss derrotado", f.Reactions[1].Next.Reactions[0].Name + "," + f.Reactions[1].Next.Reactions[1].Name, "↓ não desceu a reação dentro da Luta");
                    Equal("Boss derrotado", map.Rows[4].Name, "o mapa não seguiu a ordem nova da Luta");

                    // The main's own: Recompensa goes up past Tela do chefão, never past the global.
                    ClickMap(map, map.CenterOfRow(5));
                    Equal("Recompensa", PaneTitle3515(card), "o cartão de uma reação do principal ganhou um caminho");
                    Equal("prioridade 2 de 2", OrderText3515(card), "a ordem contou a global junto com as do principal");
                    Equal("continue,restart,watch,switch,stop", string.Join(",", card.ThenValues.ToArray()), "o Depois de uma reação do principal (sem volta)");
                    ClickControl(OrderButton3515(card, true));
                    f = Flow.Load(path);
                    Equal("Desconectou,Recompensa,Tela do chefão", string.Join(",", f.Reactions.ConvertAll(x => x.Name).ToArray()), "↑ não subiu a Recompensa só entre as do principal");
                    Assert(!OrderButton3515(card, true).Enabled, "a primeira do principal ainda podia subir (passaria da global)");
                    Equal("prioridade 1 de 2", OrderText3515(card), "a ordem não seguiu o ↑");
                    CallHidden(page, "DoMoveReaction", -1);
                    Equal("Desconectou,Recompensa,Tela do chefão", string.Join(",", Flow.Load(path).Reactions.ConvertAll(x => x.Name).ToArray()), "↑ passou a reação para o grupo das globais");

                    // The pictures kept from one filling to the next: one per
                    // picture in use, and every one still drawable.
                    CallHidden(page, "FillMap");
                    CallHidden(page, "FillMap");
                    var images = PageField<object>(page, "_images");
                    int kept = (int)images.GetType().GetProperty("Count", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(images, null);
                    var pngs = new HashSet<string>();
                    foreach (var x in Flow.Load(path).AllReactions()) if (x.HasImage) pngs.Add(x.Images[0].Png);
                    Equal(pngs.Count, kept, "o mapa guardou imagens que não usa (ou perdeu as que usa)");
                    using (var bmp = new Bitmap(map.Width, map.Height)) map.DrawToBitmap(bmp, new Rectangle(0, 0, map.Width, map.Height));
                });
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss"); }
        }

        // A row of a box's menu, with the mouse as Windows delivers it, never
        // by its index. The box opens on its click, which WinForms raises on
        // the way up only over the window Windows finds under the point (a
        // see-through test window is not found): raised as WinForms does. The
        // row is clicked in the menu's own window, as the mouse clicks it.
        private static void ChooseInBox35(Dropdown drop, int row)
        {
            drop.Focus();
            ClickControl(drop);
            PumpFor(40);
            var menu = (ContextMenuStrip)typeof(Dropdown).GetField("_menu", Hidden345).GetValue(drop);
            Assert(menu != null && menu.Visible, "o clique na caixa não abriu o menu");
            var r = menu.Items[row].Bounds;
            var lp = (IntPtr)(((r.Top + r.Height / 2) << 16) | ((r.Left + r.Width / 2) & 0xFFFF));
            PostMessage(menu.Handle, 0x0200 /* WM_MOUSEMOVE */, IntPtr.Zero, lp);
            PumpFor(20);
            PostMessage(menu.Handle, 0x0201 /* WM_LBUTTONDOWN */, (IntPtr)1, lp);
            PostMessage(menu.Handle, 0x0202 /* WM_LBUTTONUP */, IntPtr.Zero, lp);
            PumpFor(100);
        }

        private static void TestPageSwitchMouse35()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            SaveMacro(ClientMacro("Farm PC", 4), "Farm PC");
            SaveMacro(ClientMacro("Luta PC", 2), "Luta PC");
            SaveMacro(StepsMacro("Emu", "emulator"), "Emu");
            var flow = new Flow { Name = "Farm", Main = "Farm PC.json" };
            flow.Reactions.Add(Reaction35("Boss", "continue"));
            flow.Reactions.Add(Reaction35("Queda", "continue"));
            string path = FlowLibrary.Save(flow, "Farm");
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    var card = PageField<ReactionCard>(page, "_card");
                    var picker = PageField<MacroPicker>(page, "_picker");
                    Equal("Boss", PaneTitle3515(card), "a página não abriu na primeira reação");
                    int toSwitch = card.ThenValues.IndexOf("switch");
                    Assert(toSwitch > 0, "o Depois não oferece Passa para outro macro");
                    Equal("Passa para outro macro ▶", card.ThenControl.Items[toSwitch], "a escolha não diz Passa para outro macro");
                    // With the mouse, as a person does it.
                    ChooseInBox35(card.ThenControl, toSwitch);
                    Assert(picker.Visible && PageField<string>(page, "_pickerFor") == "switch" && picker.ContainsFocus,
                           "Passa para outro macro, com o mouse, não deixou a lista dos macros aberta (aberta: " + picker.Visible + ", com o foco: " + picker.ContainsFocus + ")");
                    Equal("continue", Flow.Load(path).Reactions[0].Then, "escolher Passa para mudou a reação antes de escolher o macro");
                    CheckPage35(form, page, "Fluxos com a lista de Passa para aberta");
                    // Only the main's kind, with a new recording and "Só olhar" on top (the plan: "no alto").
                    Equal("Gravar um macro novo", picker.NewLabel, "a lista não ofereceu gravar um macro novo");
                    Equal("Esperar a próxima reação (nenhum macro)", picker.AutoLabel, "a lista não ofereceu Só olhar");
                    var items = new List<string>();
                    // To its foot (the Biblioteca of the tests has many macros).
                    for (int i = 0; i < 200 && picker.KeyboardItem != "biblioteca"; i++)
                    {
                        Key(picker, Keys.Down, false);
                        if (!items.Contains(picker.KeyboardItem)) items.Add(picker.KeyboardItem);
                    }
                    string seen = string.Join(",", items.ToArray());
                    Assert(items.Contains("Luta PC") && items.Contains("novo") && items.Contains("autoclique"), "a lista não tem o Luta PC, Gravar um novo e Só olhar: " + seen);
                    Assert(!items.Contains("Emu"), "a lista ofereceu um macro do emulador para um fluxo do PC: " + seen);
                    // Esc: nothing changes, and the box shows what the file has.
                    Key(picker, Keys.Escape, false);
                    Assert(!picker.Visible, "Esc não fechou a lista");
                    Equal("continue", Flow.Load(path).Reactions[0].Then, "fechar a lista sem escolha mudou a reação");
                    Equal("continue", card.ThenValues[card.ThenControl.SelectedIndex], "fechada a lista sem escolha, a caixa ficou em Passa para");
                    // Again, with a macro chosen: the node at once, on the map.
                    ChooseInBox35(card.ThenControl, toSwitch);
                    Assert(picker.Visible && picker.ContainsFocus, "a segunda vez, a lista não ficou aberta");
                    PickWithKeys(picker, "Luta PC");
                    var f = Flow.Load(path);
                    Equal("switch", f.Reactions[0].Then, "Passa para não foi salvo");
                    Assert(f.Reactions[0].Next != null && f.Reactions[0].Next.Kind == "macro" && f.Reactions[0].Next.Macro == "Luta PC.json", "o nó não veio com o Luta PC");
                    var node = map.NodeOnScreen(f.Reactions[0].Next.Id);
                    Assert(!node.IsEmpty && node.IntersectsWith(map.ClientRectangle), "o nó não apareceu no mapa na hora: " + node);
                    Equal("Passa para o Luta PC ▶", card.ThenControl.Items[card.ThenControl.SelectedIndex], "a caixa não disse para onde a reação passa");
                    StringContains(card.SayText, "passa para o Luta PC, que repete até uma reação dele tirar o fluxo de lá", "a frase não disse o que acontece");
                    CheckPage35(form, page, "Fluxos com uma ramificação nova");
                    // "Só olhar" from the foot of the list, for the other one.
                    ClickMap(map, map.CenterOfRow(1));
                    Equal("Queda", PaneTitle3515(card), "o clique no mapa não escolheu a Queda");
                    ChooseInBox35(card.ThenControl, card.ThenValues.IndexOf("switch"));
                    Assert(picker.Visible, "a lista não abriu para a Queda");
                    Key(picker, Keys.Home, false);
                    Equal("novo", picker.KeyboardItem, "no alto da lista não está Gravar um macro novo");
                    Key(picker, Keys.Down, false);
                    Equal("autoclique", picker.KeyboardItem, "logo abaixo de Gravar um macro novo não está o Só olhar");
                    Key(picker, Keys.Enter, false);
                    f = Flow.Load(path);
                    Assert(f.Reactions[1].Then == "switch" && f.Reactions[1].Next != null && f.Reactions[1].Next.Kind == "watch" && f.Reactions[1].Next.Macro == "",
                           "Só olhar não criou um nó que só olha");
                    Equal("Passa para uma espera ▶", card.ThenControl.Items[card.ThenControl.SelectedIndex], "a caixa não disse Só olhar");
                    Equal(2, map.Rows.Count, "o mapa inventou reações");
                    CheckPage35(form, page, "Fluxos com duas ramificações");
                });
            }
            finally { FreshFlows(); DeleteMacros("Farm PC", "Luta PC", "Emu"); }
        }

        private static void TestPageNodeCard35()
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
                    var nodeCard = PageField<NodeCard>(page, "_nodeCard");
                    var picker = PageField<MacroPicker>(page, "_picker");
                    string luta = flow.Reactions[1].Next.Id, olhar = flow.Reactions[0].Next.Id;
                    // A click on the branch's macro: its card, in place of the reaction's.
                    ClickMap(map, map.CenterOfNode(luta));
                    Assert(OwnVisibleState(nodeCard) && !OwnVisibleState(card), "o clique no nó não trocou o cartão da reação pelo do nó");
                    Equal(luta, map.SelectedNode, "o mapa não marcou o nó escolhido");
                    Equal("Enel-Portal › Luta do boss", PaneTitle3515(nodeCard), "o cartão do nó não mostrou o caminho");
                    Equal("macro · 2 comandos · Jogo de teste", nodeCard.KindText, "o cartão do nó não disse o que ele é");
                    StringContains(nodeCard.SayText, "Repete até uma reação tirar o fluxo daqui.", "o cartão do nó não disse que ele repete");
                    StringContains(nodeCard.SayText, "Reações nesta etapa · 1 geral · 2 locais", "o cartão perdeu a contagem das reações");
                    CheckPage35(form, page, "Fluxos com o cartão do nó");
                    // Só olhar, then Trocar back to the macro.
                    ChooseNode3515(nodeCard, "more", "watch");
                    var f = Flow.Load(path);
                    Assert(f.Reactions[1].Next.Kind == "watch" && f.Reactions[1].Next.Macro == "", "Só olhar não foi salvo");
                    Equal(2, f.Reactions[1].Next.Reactions.Count, "Só olhar tirou as reações do nó");
                    // "Recomeça o Luta do boss" named a macro that no longer runs there.
                    Equal("continue", f.Reactions[1].Next.Reactions.Find(x => x.Name == "Derrota").Then, "a Derrota ficou com Recomeça num Só olhar");
                    StringContains(nodeCard.SayText, "Nada roda aqui: o fluxo espera", "o cartão não disse que o nó só olha");
                    Assert(!NodeMenuHas3515(nodeCard, "more", "watch"), "um nó que já só olha ainda ofereceu Só olhar");
                    Assert(map.Rows[2].Next.Watch, "o mapa não desenhou o nó como Só olhar");
                    ClickControl(nodeCard.MacroButton);
                    Assert(picker.Visible && PageField<string>(page, "_pickerFor") == "node", "Trocar o macro não abriu a lista");
                    PickWithKeys(picker, "Luta do boss");
                    f = Flow.Load(path);
                    Assert(f.Reactions[1].Next.Kind == "macro" && f.Reactions[1].Next.Macro == "Luta do boss.json", "Trocar não pôs o macro de volta");
                    Equal(luta, f.Reactions[1].Next.Id, "Trocar criou outro nó");
                    // No reaction that leaves: said. The global that passes on
                    // counts in the node (switched off, it does not).
                    foreach (var x in f.Reactions[1].Next.Reactions) x.Then = "continue";
                    FlowLibrary.SaveOver(f, path);
                    page.OpenOnNode(path, luta, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    Assert(!nodeCard.SayText.Contains("Nenhuma reação"), "o cartão disse que nada tira o fluxo do nó, com a global que passa para o Só olhar valendo nele");
                    f = Flow.Load(path);
                    f.Reactions[0].Off = true;
                    FlowLibrary.SaveOver(f, path);
                    page.OpenOnNode(path, luta, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    StringContains(nodeCard.SayText, "Nenhuma reação tira o fluxo daqui: ele fica no Luta do boss até parar.", "o cartão não avisou que o fluxo não sai do nó");
                    f = Flow.Load(path);
                    f.Reactions[0].Off = false;
                    FlowLibrary.SaveOver(f, path);
                    page.OpenOnNode(path, luta, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    // A new reaction, with the node's card open, goes to the node.
                    int made = 0;
                    FlowsPage.EditReactionForTests = delegate(Reaction r)
                    {
                        made++;
                        r.Name = "N" + made;
                        r.Act = "none";
                        r.Images = new List<ReactionImage> { ImageOfSticker(Sticker(60, 30, 700 + made), new Point(10, 10), new Size(640, 360)) };
                        return r;
                    };
                    NewLive3515(page);   // 3.5.15: the box card's Nova reação › Capturar no jogo
                    f = Flow.Load(path);
                    Equal(3, f.Reactions[1].Next.Reactions.Count, "a reação nova não foi para o nó escolhido");
                    Equal(3, f.Reactions.Count, "a reação nova foi também para o principal");
                    Equal("N1", f.Reactions[1].Next.Reactions[2].Name, "a reação nova não é a que foi feita");
                    // Up to 12 at once: the node's 11 and the global.
                    while (Flow.Load(path).Reactions[1].Next.Reactions.Count < Flow.MaxReactions - 1) NewLive3515(page);
                    Equal(Flow.MaxReactions - 1, Flow.Load(path).Reactions[1].Next.Reactions.Count, "as reações até o máximo não foram salvas no nó");
                    Assert(OwnVisibleState(card) && PaneTitle3515(card).StartsWith("N") && PaneSub3515(card).Contains("Luta do boss"),
                           "a reação nova não ficou escolhida, com a caixa: " + PaneTitle3515(card) + " | " + PaneSub3515(card));
                    ClickMap(map, map.CenterOfNode(luta));
                    Assert(OwnVisibleState(nodeCard) && !nodeCard.CanAdd && NodeMenuHas3515(nodeCard, "add", "full"), "com 11 no nó e 1 global, ainda dava para adicionar outra ao nó");
                    var nodeRow = map.Rows.Find(x => x.Next != null && x.Next.Id == luta);
                    Assert(!nodeRow.Next.AddEnabled, "o + do nó cheio continuou valendo");
                    StringContains(nodeRow.Next.AddText, "Máximo de " + Flow.MaxReactions, "o + do nó cheio não disse por quê");
                    Assert(!nodeCard.CanAdd, "o cartão do nó cheio ainda oferecia uma reação nova");
                    CheckPage35(form, page, "Fluxos com um nó cheio");
                    // Remover a ramificação asks first.
                    var asked = Answering("Cancelar", delegate { ChooseNode3515(nodeCard, "more", "remove"); });
                    Assert(asked != null, "Remover a ramificação não perguntou antes");
                    StringContains(string.Join(" ", asked), "O Luta do boss e as " + (Flow.MaxReactions - 1) + " reações dele saem deste fluxo.", "a pergunta não disse o que sai");
                    Equal("switch", Flow.Load(path).Reactions[1].Then, "Cancelar tirou a ramificação");
                    Answering("Tirar do fluxo", delegate { ChooseNode3515(nodeCard, "more", "remove"); });
                    f = Flow.Load(path);
                    Assert(f.Reactions[1].Then == "continue" && f.Reactions[1].Next == null, "Remover a ramificação não a tirou");
                    Assert(!OwnVisibleState(nodeCard) && OwnVisibleState(card), "sem o nó, a página não voltou ao cartão da reação");
                    Equal("Tela do chefão", PaneTitle3515(card), "sem o nó, a página não escolheu a reação que passava para ele");
                    // Depois away from a branch asks too (the global and its Só olhar).
                    ClickMap(map, map.CenterOfRow(0));
                    Equal("Desconectou", PaneTitle3515(card), "o clique não escolheu a global"); StringContains(PaneSub3515(card), "No fluxo todo", "o topo do painel da global não disse que ela vale no fluxo todo");
                    int stop = card.ThenValues.IndexOf("stop");
                    asked = Answering("Cancelar", delegate { card.ThenControl.SelectedIndex = stop; });
                    Assert(asked != null, "tirar a ramificação pelo Depois não perguntou");
                    StringContains(string.Join(" ", asked), "A espera pela próxima reação e a reação dela saem deste fluxo.", "a pergunta do Depois não disse o que sai");
                    Equal("switch", Flow.Load(path).Reactions[0].Then, "Cancelar mudou o Depois");
                    Equal("watch", card.ThenValues[card.ThenControl.SelectedIndex], "com Cancelar, a caixa ficou em Para o fluxo");   // 3.5.4: its Espera a próxima reação
                    Answering("Tirar do fluxo", delegate { card.ThenControl.SelectedIndex = card.ThenValues.IndexOf("stop"); });
                    f = Flow.Load(path);
                    Assert(f.Reactions[0].Then == "stop" && f.Reactions[0].Next == null, "o Depois não tirou a ramificação");
                    Assert(map.Rows.TrueForAll(x => x.Next == null), "o mapa ainda desenhou uma ramificação");
                    CheckPage35(form, page, "Fluxos sem ramificações de novo");
                });
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss"); }
        }

        // A branch made "Só olhar" (the node card, SetBranch, the Avançado):
        // its reactions' "Recomeça o <macro>" become "Continua" (the macro no
        // longer runs there); one kept from before shows as it is, changeable.
        private static void TestWatchOnly35()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            string luta = flow.Reactions[1].Next.Id;
            Func<string> defeat = delegate { return Flow.Load(path).FindNode(luta).Reactions.Find(x => x.Name == "Derrota").Then; };
            Action restartAgain = delegate
            {
                var g = Flow.Load(path);
                var n = g.FindNode(luta);
                n.Kind = "macro";
                n.Macro = "Luta do boss.json";
                n.Reactions.Find(x => x.Name == "Derrota").Then = "restart";
                FlowLibrary.SaveOver(g, path);
            };
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var card = PageField<ReactionCard>(page, "_card");
                    Equal("restart", defeat(), "a Derrota não começou com Recomeça");
                    // SetBranch (a reaction's branch made Só olhar).
                    CallHidden(page, "SetBranch", flow.Reactions[1].Id, true, "");
                    Equal("watch", Flow.Load(path).FindNode(luta).Kind, "o SetBranch não fez o Só olhar");
                    Equal("continue", defeat(), "pelo SetBranch, a Derrota ficou com Recomeça num Só olhar");
                    // The Avançado of the reaction that passes there.
                    restartAgain();
                    page.ShowAgain(path, flow.Reactions[1].Id);
                    Equal("Tela do chefão", PaneTitle3515(card), "a página não voltou na Tela do chefão"); Assert(PaneSub3515(card).StartsWith("Etapa 1 ", StringComparison.Ordinal), "o topo do painel não disse que é o passo 1: " + PaneSub3515(card));
                    FlowsPage.EditReactionForTests = delegate(Reaction r) { r.Next.Kind = "watch"; r.Next.Macro = ""; return r; };
                    try { ClickControl(PageField<IconButton>(card, "_advanced")); }
                    finally { FlowsPage.EditReactionForTests = null; }
                    Equal("watch", Flow.Load(path).FindNode(luta).Kind, "o Só olhar pelo Avançado não foi salvo");
                    Equal("continue", defeat(), "pelo Avançado, a Derrota ficou com Recomeça num Só olhar");
                    // One kept from before (by hand): shown as it is, and changeable.
                    var h = Flow.Load(path);
                    var kept = h.FindNode(luta).Reactions.Find(x => x.Name == "Derrota");
                    kept.Then = "restart";
                    FlowLibrary.SaveOver(h, path);
                    page.ShowAgain(path, kept.Id);
                    Equal("Recomeça a esperar", card.ThenControl.Items[card.ThenControl.SelectedIndex], "a Recomeça guardada num Só olhar não apareceu como é");
                    card.ThenControl.SelectedIndex = card.ThenValues.IndexOf("continue");
                    Equal("continue", defeat(), "a Recomeça guardada num Só olhar não pôde ser trocada");
                });
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss"); }
        }

        private static void TestReactionAdvanced35()
        {
            ResetFormState();
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            string lutaPath = SaveMacro(ClientMacro("Luta do boss", 2), "Luta do boss");
            var macros = new List<LibraryEntry> { new LibraryEntry { Name = "Luta do boss", Path = lutaPath, Target = "desktop", Steps = 2, AppName = "Jogo" } };
            try
            {
                // A reaction of a branch: its Depois, then Passa para with Só olhar.
                var place = new ReactionPlace { Here = "Luta do boss", Path = "Enel-Portal › Luta do boss", Number = 1, Count = 2 };
                place.Backs.Add(new KeyValuePair<string, string>("", "Enel-Portal"));
                var extras = new ReactionFormExtras { FlowName = "Farm do boss", MainName = "Enel-Portal", Place = place };
                using (var f = Quiet<ReactionForm>(delegate { return new ReactionForm(theme, settings, 1, Reaction35("Derrota", "restart"), macros, null, null, extras); }))
                {
                    f.Show();
                    PumpFor(80);
                    var then = PageField<Dropdown>(f, "_then");
                    // The card's Depois: Espera a próxima reação, and Passa para
                    // outro macro (3.5.4: the list of Trocar, no longer one line per macro).
                    Equal("continue,restart,switch:watch,switch:pick,back:,stop", string.Join(",", f.ThenValues.ToArray()), "o Depois da janela não é o do cartão");
                    Equal("Recomeça o Luta do boss", then.Items[then.SelectedIndex], "a janela não abriu no Depois da reação");
                    Equal("Passa para uma espera ▶", then.Items[2], "o Depois da janela não oferece Só olhar");
                    Equal("Passa para outro macro ▶", then.Items[3], "o Depois da janela não oferece Passa para outro macro");
                    CheckLayout(f, "janela da reação de uma ramificação");
                    then.SelectedIndex = f.ThenValues.IndexOf("switch:pick");
                    Assert(f.ThenPicker.Visible, "Passa para outro macro não abriu a lista do Trocar");
                    Equal("Passa para qual macro", (string)typeof(MacroPicker).GetField("_headline", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(f.ThenPicker), "a lista não disse para que é");
                    PickWithKeys(f.ThenPicker, "Luta do boss");
                    Equal("switch:Luta do boss.json", f.ThenValues[then.SelectedIndex], "o macro escolhido na lista não ficou no Depois");
                    Equal("Passa para o Luta do boss ▶", then.Items[then.SelectedIndex], "o Depois não disse o macro escolhido");
                    StringContains(PageField<TextLabel>(f, "_say").Text, "passa para o Luta do boss, que repete", "a frase da janela não seguiu o Passa para");
                    then.SelectedIndex = f.ThenValues.IndexOf("switch:watch");
                    StringContains(PageField<TextLabel>(f, "_say").Text, "passa para uma espera", "a frase da janela não seguiu o Só olhar");
                    CheckLayout(f, "janela da reação com Passa para");
                    ClickControl(PageField<Control>(f, "_ok"));
                    Assert(f.Result != null && f.Result.Then == "switch" && f.Result.Next != null && f.Result.Next.Kind == "watch" && f.Result.Next.Macro == "",
                           "OK não guardou Passa para Só olhar");
                }
                // One of a "Só olhar": the window's Depois says it as the card does.
                var watchPlace = new ReactionPlace { Here = "Só olhar", HereWatch = true, Path = "Em todo o fluxo › Só olhar", Number = 1, Count = 1 };
                watchPlace.Backs.Add(new KeyValuePair<string, string>("", "Enel-Portal"));
                var watchExtras = new ReactionFormExtras { FlowName = "Farm do boss", MainName = "Enel-Portal", Place = watchPlace };
                using (var f = Quiet<ReactionForm>(delegate { return new ReactionForm(theme, settings, 1, Reaction35("Tela inicial", "back"), macros, null, null, watchExtras); }))
                {
                    f.Show();
                    PumpFor(60);
                    var then = PageField<Dropdown>(f, "_then");
                    Assert(!f.ThenValues.Contains("restart"), "a janela de uma reação do Só olhar ofereceu Recomeça: " + string.Join(",", f.ThenValues.ToArray()));
                    Equal("Continuar esperando", then.Items[0], "a janela de uma reação do Só olhar falou de um macro que continua");
                }
                // Vale no fluxo todo on one that recomeça: it continues instead.
                using (var f = Quiet<ReactionForm>(delegate { return new ReactionForm(theme, settings, 1, Reaction35("Derrota", "restart"), macros, null, null, extras); }))
                {
                    f.Show();
                    PumpFor(60);
                    PageField<ToggleSwitch>(f, "_everywhere").Checked = true;
                    Assert(!f.ThenValues.Contains("restart"), "valendo no fluxo todo, o Depois ainda oferece Recomeça: " + string.Join(",", f.ThenValues.ToArray()));
                    Equal("continue", f.ThenValues[PageField<Dropdown>(f, "_then").SelectedIndex], "o Recomeça de uma global não virou Continua");
                    ClickControl(PageField<Control>(f, "_ok"));
                    Assert(f.Result != null && f.Result.Then == "continue" && f.Result.Everywhere, "OK não guardou a global que continua");
                }
                // Vale no fluxo todo: one looked for everywhere never "recomeça",
                // and goes back only to the main.
                var node2 = new ReactionPlace { Here = "Luta do boss", Path = "Enel-Portal › Luta do boss › Fase 2", Number = 1, Count = 1 };
                node2.Backs.Add(new KeyValuePair<string, string>("", "Enel-Portal"));
                node2.Backs.Add(new KeyValuePair<string, string>("n1", "Luta do boss"));
                var extras2 = new ReactionFormExtras { FlowName = "Farm do boss", MainName = "Enel-Portal", Place = node2 };
                var back = Reaction35("Vitória", "back");
                back.BackTo = "n1";
                using (var f = Quiet<ReactionForm>(delegate { return new ReactionForm(theme, settings, 1, back, macros, null, null, extras2); }))
                {
                    f.Show();
                    PumpFor(80);
                    var then = PageField<Dropdown>(f, "_then");
                    var everywhere = PageField<ToggleSwitch>(f, "_everywhere");
                    Equal("Volta ao Luta do boss ↩", then.Items[then.SelectedIndex], "a janela não abriu na volta ao nó do meio");
                    everywhere.Checked = true;
                    StringContains(PageField<TextLabel>(f, "_say").Text, "é olhada em todos os macros do fluxo, antes das reações deles (menos na ramificação que ela mesma abre)",
                                   "a frase da global prometeu ser olhada em qualquer macro");
                    Equal("continue,switch:watch,switch:pick,back:,stop", string.Join(",", f.ThenValues.ToArray()), "valendo no fluxo todo, o Depois não virou o das globais");
                    Equal("back:", f.ThenValues[then.SelectedIndex], "a volta ao nó do meio não virou a volta ao principal");
                    Equal("Volta ao Enel-Portal ↩", then.Items[then.SelectedIndex], "a volta da global não disse o principal");
                    CheckLayout(f, "janela da reação que vale no fluxo todo");
                    then.SelectedIndex = f.ThenValues.IndexOf("continue");
                    Equal("Continuar com o que estava rodando", then.Items[then.SelectedIndex], "o Nada da global");
                    everywhere.Checked = false;
                    Equal("continue,restart,switch:watch,switch:pick,back:,back:n1,stop", string.Join(",", f.ThenValues.ToArray()), "desligado, o Depois não voltou ao do nó");
                    everywhere.Checked = true;
                    ClickControl(PageField<Control>(f, "_ok"));
                    Assert(f.Result != null && f.Result.Everywhere && f.Result.Then == "continue" && f.Result.BackTo == "", "OK não guardou Vale no fluxo todo");
                }
                // The page moves it: a branch's reaction turned global goes to
                // the main's list; one more global over 12 in a node is refused.
                Flow flow;
                string path = BossFlowPath35(out flow);
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    var card = PageField<ReactionCard>(page, "_card");
                    ClickMap(map, map.CenterOfRow(4));
                    Equal("Derrota", PaneTitle3515(card), "o clique não escolheu a Derrota"); StringContains(PaneSub3515(card), "Luta do boss", "o topo do painel não disse a caixa da Derrota");
                    FlowsPage.EditReactionForTests = delegate(Reaction r) { r.Everywhere = true; r.Then = "continue"; return r; };
                    ClickControl(PageField<IconButton>(card, "_advanced"));
                    var f = Flow.Load(path);
                    Equal(1, f.Reactions[1].Next.Reactions.Count, "a reação que passou a valer no fluxo todo ficou no nó");
                    var moved = f.Reactions.Find(x => x.Name == "Derrota");
                    Assert(moved != null && moved.Everywhere, "a reação não foi para as globais");
                    Equal("Desconectou,Tela inicial,Derrota,Tela do chefão,Boss derrotado,Recompensa", string.Join(",", Names35(map).ToArray()), "o mapa não pôs a global nova no alto");
                    Equal("Derrota", PaneTitle3515(card), "o painel não seguiu a reação para as globais"); StringContains(PaneSub3515(card), "No fluxo todo", "o topo do painel não disse que ela passou a valer no fluxo todo");
                    // Luta with 10 of its own and the 2 globals: 12. One global more is refused.
                    var g = Flow.Load(path);
                    while (g.Reactions[1].Next.Reactions.Count < Flow.MaxReactions - 2) g.Reactions[1].Next.Reactions.Add(Reaction35("L" + g.Reactions[1].Next.Reactions.Count, "continue"));
                    FlowLibrary.SaveOver(g, path);
                    page.OpenOn(path, g.Reactions.Find(x => x.Name == "Recompensa").Id, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    Equal("Recompensa", PaneTitle3515(card), "a página não abriu na Recompensa");
                    byte[] before = File.ReadAllBytes(path);
                    FlowsPage.EditReactionForTests = delegate(Reaction r) { r.Everywhere = true; return r; };
                    ClickControl(PageField<IconButton>(card, "_advanced"));
                    Assert(Equal35(before, File.ReadAllBytes(path)), "a global a mais foi salva com a Luta passando de 12");
                    StringContains(PageField<TextLabel>(page, "_msg").Text, "O Luta do boss passaria a ter 13 reações, contando as que valem no fluxo todo", "a página não disse por que recusou");
                    Assert(PageField<Control>(page, "_msg").Visible, "o aviso da recusa ficou escondido");
                    Assert(!PageField<TextLabel>(page, "_msg").Text.StartsWith("Salvei"), "só a parte recusada mudou, e a página disse que salvou");

                    // With more in the edit: the rest is kept, the toggle goes
                    // back, and both are said.
                    string loot = g.Reactions.Find(x => x.Name == "Recompensa").Id;
                    FlowsPage.EditReactionForTests = delegate(Reaction r) { r.Everywhere = true; r.Name = "Recompensa nova"; return r; };
                    ClickControl(PageField<IconButton>(card, "_advanced"));
                    var kept = Flow.Load(path).FindReaction(loot);
                    Assert(kept != null && kept.Name == "Recompensa nova" && !kept.Everywhere, "a recusa do Vale no fluxo todo jogou fora o resto da edição");
                    StringContains(PageField<TextLabel>(page, "_msg").Text, "Salvei a reação, mas ela não passou a valer no fluxo todo. O Luta do boss passaria a ter 13 reações",
                                   "a página não disse o que foi guardado e o que não");
                    // A Depois that cannot be: the rest kept, the Depois as it was.
                    FlowsPage.EditReactionForTests = delegate(Reaction r) { r.Name = "Recompensa 3"; r.Then = "back"; return r; };
                    ClickControl(PageField<IconButton>(card, "_advanced"));
                    kept = Flow.Load(path).FindReaction(loot);
                    Assert(kept != null && kept.Name == "Recompensa 3" && kept.Then == "continue", "o Depois impossível jogou fora o resto da edição (ou foi salvo)");
                    StringContains(PageField<TextLabel>(page, "_msg").Text, "Salvei a reação, mas o Depois dela ficou como estava. Não dá: ",
                                   "a página não disse que o Depois ficou como estava");
                    Assert(!PageField<TextLabel>(page, "_msg").Text.Contains("danificado"), "um limite foi chamado de fluxo danificado");
                    // A new one made global over 12: made as the main's own.
                    FlowsPage.EditReactionForTests = delegate(Reaction r) { r.Everywhere = true; r.Name = "Nova global"; return r; };
                    NewLive3515(page);
                    var made = Flow.Load(path).Reactions.Find(x => x.Name == "Nova global");
                    Assert(made != null && !made.Everywhere, "a recusa do Vale no fluxo todo jogou fora a reação nova");
                    StringContains(PageField<TextLabel>(page, "_msg").Text, "Salvei a reação, mas ela não passou a valer no fluxo todo.", "a página não disse o que houve com a reação nova");
                    // The Luta, full: said with the rule (every global counts), not as what it looks at.
                    CallHidden(page, "DoAddReaction", Flow.Load(path).Reactions.Find(x => x.Name == "Tela do chefão").Next.Id);
                    Equal("O Luta do boss já tem 12 reações, contando as que valem no fluxo todo: o máximo.", PageField<TextLabel>(page, "_msg").Text, "o + da Luta cheia não disse a regra");
                });
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss"); }
        }
    }
}
