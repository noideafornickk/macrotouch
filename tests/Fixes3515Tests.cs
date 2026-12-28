using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.5.15: the Fluxos page in one header row, the panel's cards in one
    // column with their menus, the map's overview, the window on the whole
    // work area, and the Prévia redone. Helpers first (the older tests use
    // them too), then the tests of what this version fixed, each at its
    // boundary.
    internal static partial class RegressionTests
    {
        // An item of a menu the app opened, by its Name, chosen as a click would.
        private static void ChooseInMenu3515(ContextMenuStrip menu, string name, string what)
        {
            Assert(menu != null, what + ": o menu não abriu");
            ToolStripMenuItem item = null;
            foreach (ToolStripItem it in menu.Items) if (it.Name == name) item = it as ToolStripMenuItem;
            Assert(item != null, what + ": o menu não tem '" + name + "' (" + MenuText3515(menu) + ")");
            Assert(item.Enabled, what + ": '" + item.Text + "' está desligado");
            item.PerformClick();
            if (menu.Visible) menu.Close();
            PumpFor(20);
        }

        // "name=Texto | name=Texto(off)" of a menu, for the messages and the checks.
        private static string MenuText3515(ToolStrip menu)
        {
            if (menu == null) return "(sem menu)";
            var parts = new List<string>();
            foreach (ToolStripItem it in menu.Items)
                if (!(it is ToolStripSeparator)) parts.Add(it.Name + "=" + it.Text + (it.Enabled ? "" : "(off)"));
            return string.Join(" | ", parts.ToArray());
        }

        // A reaction card's menu ("image", "score" or "more"), and one of its items.
        private static void ChooseCard3515(ReactionCard card, string menu, string item)
        {
            OpenCardMenu3515(card, menu);
            ChooseInMenu3515(card.MenuShown, item, "cartão da reação, menu " + menu);
        }

        private static ContextMenuStrip OpenCardMenu3515(ReactionCard card, string menu)
        {
            if (menu == "image") card.OpenImageMenu(); else if (menu == "score") card.OpenScoreMenu(); else card.OpenMoreMenu();
            PumpFor(20);
            return card.MenuShown;
        }

        // A stage's ⋯, and one of its items.
        private static void ChooseNode3515(NodeCard card, string menu, string item)
        {
            card.OpenMoreMenu();
            PumpFor(20);
            ChooseInMenu3515(card.MenuShown, item, "cartão da caixa, menu " + menu);
        }

        // The panel's heading: "title | subtitle" (the card no longer has its own).
        private static string PaneHeading3515(FlowsPage page)
        {
            return PageField<TextLabel>(page, "_paneTitle").Text + " | " + PageField<TextLabel>(page, "_paneSubtitle").Text;
        }

        // The panel's title and subtitle, from any control inside the page (or the page).
        private static FlowsPage PageAbove3515(Control inside)
        {
            for (var c = inside; c != null; c = c.Parent) { var page = c as FlowsPage; if (page != null) return page; }
            throw new Exception("o controle não está numa página Fluxos");
        }

        private static string PaneTitle3515(Control inside) { return PageField<TextLabel>(PageAbove3515(inside), "_paneTitle").Text; }
        private static string PaneSub3515(Control inside) { return PageField<TextLabel>(PageAbove3515(inside), "_paneSubtitle").Text; }

        // Rodar's key: beside its words when the header has the room; when it
        // gave the room to the other words, its tooltip and Ajustes say it.
        private static void CheckRunKey3515(MainForm form, FlowsPage page, string what)
        {
            var run = page.RunButton;
            string key = ((IPageHost)form).FlowPlayKeyText ?? "";
            if (key.Length == 0) { Equal("", run.Hint, what + ": sem tecla, mostrou uma"); return; }
            if (run.Hint.Length > 0) { Equal("tecla " + key, run.Hint, what + ": mostrou outra tecla"); return; }
            Assert(PageField<int>(page, "_headStep") >= 2, what + ": a tecla sumiu com espaço para ela");
            StringContains(PageField<ToolTip>(page, "_tips").GetToolTip(run), key, what + ": sem espaço, a dica não disse a tecla");
            Equal(key, PageField<KeyLine>(page, "_keyLine").Key, what + ": sem espaço, Ajustes não disse a tecla");
        }

        // Whether a stage's ⋯ offers an item (the menu closed again).
        private static bool NodeMenuHas3515(NodeCard card, string menu, string item)
        {
            card.OpenMoreMenu();
            PumpFor(10);
            bool has = card.MenuShown != null && card.MenuShown.Items[item] != null;
            if (card.MenuShown != null) card.MenuShown.Close();
            return has;
        }

        // Nova reação on the panel (3.6: straight to the photos of the round;
        // without them, which way to have one is asked first).
        private static void ClickNodeAdd3515(NodeCard card)
        {
            ClickControl(card.AddButton);
            PumpFor(20);
        }

        // A new one from the game's screen now, where a new one goes.
        private static void AddLive36(FlowsPage page)
        {
            CallHidden(page, "AddLiveAt", CallHidden(page, "TargetNode"), false, null, false, "");
        }

        // The same from the panel of the box where it goes: the chosen item's
        // box chosen first, as a click on it on the map would.
        private static void NewLive3515(FlowsPage page)
        {
            var nodeCard = PageField<NodeCard>(page, "_nodeCard");
            if (!PageField<bool>(page, "_detailsOpen")) CallHidden(page, "ToggleDetails");   // the panel folded: opened, as the person would
            if (!OwnVisibleState(nodeCard))
            {
                string target = (string)CallHidden(page, "TargetNode");
                if (target.Length == 0) CallHidden(page, "ChooseMain"); else CallHidden(page, "ChooseNode", target);
                PumpFor(20);
            }
            AddLive36(page);
        }

        // One of the items of the flow's ⋯.
        private static void ChoosePage3515(FlowsPage page, string menu, string item)
        {
            CallHidden(page, "OpenFlowMenu");
            PumpFor(20);
            ChooseInMenu3515(page.MenuShown, item, "página Fluxos, menu " + menu);
        }

        // The map of 3.5, lying down (3.6: "Mapa antigo, deitado"), for the
        // tests of its own drawing: its cards, rows and tags.
        private static void MapComplete3515(FlowsPage page)
        {
            if (page.MapControl.Overview) { CallHidden(page, "ChangeMapKind"); PumpFor(30); }
            Assert(!page.MapControl.Overview, "o mapa não passou ao desenho antigo");
        }

        // The overview's parts never one over another: the boxes, the cards
        // beside them and on the lines, and the invitations (another reaction,
        // the next stage, one for any stage). From far, a box's "+" is in it.
        private static void OverviewApart3515(FlowMap map, string when)
        {
            Assert(map.Overview, when + ": a sonda: o mapa não está na visão geral");
            using (var bmp = new Bitmap(Math.Max(1, map.Width), Math.Max(1, map.Height))) map.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
            var parts = new List<KeyValuePair<string, RectangleF>>();
            Action<string, RectangleF> add = delegate(string name, RectangleF r) { if (!r.IsEmpty) parts.Add(new KeyValuePair<string, RectangleF>(name, r)); };
            bool far = map.SeenFromFar;
            Action<string, RectangleF, RectangleF> plus = delegate(string name, RectangleF r, RectangleF box)
            {
                if (!far) { add(name, r); return; }
                if (!r.IsEmpty) Assert(RectangleF.Inflate(box, 0.5f, 0.5f).Contains(r), when + ": de longe, " + name + " saiu da caixa: " + r + " / " + box);
            };
            add("a etapa 1", map.MainOnScreen);
            plus("o + da etapa 1", map.AddOnScreen, map.MainOnScreen);
            add("a próxima etapa, depois da etapa 1", map.StageInviteOnScreen(""));
            add("a nova reação em qualquer etapa", map.AnyInviteOnScreen);
            var seen = new HashSet<string>();
            for (int i = 0; i < map.Rows.Count; i++)
            {
                add("o cartão " + map.Rows[i].Name, map.RowOnScreen(i));
                add("a próxima etapa, depois de " + map.Rows[i].Name, map.NextStepOnScreen(i));
                var n = map.Rows[i].Next;
                if (n == null || !seen.Add(n.Id ?? "")) continue;
                add("a caixa " + n.Name, map.NodeOnScreen(n.Id));
                plus("o + da caixa " + n.Name, map.NodeAddOnScreen(n.Id), map.NodeOnScreen(n.Id));
                add("a próxima etapa, depois da caixa " + n.Name, map.StageInviteOnScreen(n.Id));
            }
            Assert(parts.Count >= 3, when + ": a sonda: o mapa não desenhou partes bastantes (" + parts.Count + ")");
            for (int a = 0; a < parts.Count; a++)
                for (int b = a + 1; b < parts.Count; b++)
                {
                    var ra = RectangleF.Inflate(parts[a].Value, -0.5f, -0.5f);
                    var rb = RectangleF.Inflate(parts[b].Value, -0.5f, -0.5f);
                    Assert(!ra.IntersectsWith(rb), when + ": " + parts[a].Key + " " + parts[a].Value + " por cima de " + parts[b].Key + " " + parts[b].Value);
                }
        }

        // Every place of the overview, in canvas units (what a click must not move).
        private static string OverviewPlaces3515(FlowMap map)
        {
            var parts = new List<string> { "p=" + map.MainOnCanvas };
            for (int i = 0; i < map.Rows.Count; i++)
            {
                parts.Add(i + "=" + map.RowOnCanvas(i));
                if (map.Rows[i].Next != null) parts.Add("n" + i + "=" + map.NodeOnCanvas(map.Rows[i].Next.Id));
            }
            return string.Join(" ", parts.ToArray());
        }

        // The chosen reaction's place in its list ("1 de 2"), as its card was told it.
        private static string OrderText3515(ReactionCard card)
        {
            var at = PageField<ReactionPlace>(card, "_at");
            return at.Number + " de " + at.Count;
        }

        private static int Occurrences3515(string text, string part)
        {
            int n = 0, at = 0;
            while ((at = (text ?? "").IndexOf(part, at, StringComparison.Ordinal)) >= 0) { n++; at += part.Length; }
            return n;
        }

        private static Theme ThemeOf3515(Control c)
        {
            return (Theme)typeof(ThemedControl).GetField("T", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(c);
        }

        // The macros a Prévia of these tests resolves (no library needed).
        private static Macro PreviewMacro3515(string file)
        {
            return ClientMacro(Path.GetFileNameWithoutExtension(file ?? "macro"), 3);
        }

        // A page with this flow open (and this reaction chosen, when given).
        private static void OpenFlow3515(MainForm form, FlowsPage page, string path, string reactionId)
        {
            page.OpenOn(path, reactionId, false);
            GoTo(form, "controle");
            GoTo(form, "fluxos");
            PumpFor(60);
        }

        // The two macros these flows name, in the library.
        private static void Macros3515()
        {
            FreshFlows();
            FreshRecordingsDir();
            SaveMacro(ClientMacro("Enel-Portal", 3), "Enel-Portal");
            SaveMacro(ClientMacro("Luta do boss", 2), "Luta do boss");
        }

        private static void Cleanup3515()
        {
            FreshFlows();
            DeleteMacros("Enel-Portal", "Luta do boss");
            ResetFormState();
        }

        private static void RegisterFixes3515Tests()
        {
            Run("3.5.15 D1: o cartão diz que a etapa de destino roda uma vez (ou repete), como ela está", TestOnceDestination3515);
            Run("3.5.15 D2: a Prévia diz a espera ao chegar uma vez só", TestArrivalWaitOnce3515);
            Run("3.5.15 D3: contagens no singular quando é uma (imagem, clique, passo, ciclo, macro, foto)", TestSingulars3515);
            Run("3.5.15 D4/I10/I11/I12/S4: Prévia em cartões com a foto da gravação, sem lista nativa, sem rolar com 2, um aviso só", TestPreviewTiles3515);
            Run("3.5.15 D6/D7: Mais opções abre no painel, da largura dele, sem tirar o espaço do mapa, e o pé tem o seu lugar", TestEditorRoom3515);
            Run("3.5.15 I1/I2/I5/I8: um título por nível, a faixa desfeita, Como rodar sem botão gêmeo", TestOneTitlePerLevel3515);
            Run("3.5.15 I3: nenhum botão de destaque no painel (o Aplicar do editor é a exceção)", TestPanelNoAccent3515);
            Run("3.5.15 I4: um glossário só (Quando / Fazer / Depois; Clicar, Rodar macro, Só olhar; etapa; avança)", TestGlossary3515);
            Run("3.5.15 I6/I7: Refazer com a seta curva espelhada; Exportar com ícone de exportar, no ⋯", TestHistoryIcons3515);
            Run("3.5.15 I9: o botão das fotos da rodada diz o que é, também só com o ícone, e as abre", TestRecordingChip3515);
            Run("3.5.15 I13: as dicas do painel começam com maiúscula", TestHintsCapitalized3515);
            Run("3.5.15 I14: texto cinza direto sobre a foto ganha sombra, em todas as páginas", TestPhotoText3515);
            Run("3.5.15 S1: nome padrão de reação único no fluxo", TestUniqueDefaultName3515);
            Run("3.5.15 S2: a Prévia mostra o fim do caminho e oferece uma reação ali", TestEndOfPath3515);
            Run("3.5.15 S3: imagens parecidas na mesma caixa, medidas nas fotos, só quando a de cima rouba a tela", TestLookalikes3515);
            Run("3.5.15: □ amplia a janela à área de trabalho, em todas as páginas, e lembra", TestWideWindow3515);
            Run("3.5.15: a largura do painel é arrastada, limitada e lembrada", TestPaneWidth3515);
            Run("3.5.15: Mapa antigo, deitado, no ⋯, troca o desenho do mapa e lembra", TestMapMode3515);
            Run("3.5.15: controles criados depois do tema usam o tema da janela", TestRuntimeTheme3515);
            Run("3.5.15: cabeçalho e ferramentas do mapa sem sobrepor, de 740 a 560 px", TestHeaderRow3515);
            Run("3.5.15: menus dos cartões (imagem, precisão, ⋯, nova reação) e a precisão salva", TestCardMenus3515);
            Run("3.5.15: a visão geral não se mexe ao escolher, e nada fica por cima de nada", TestOverviewStill3515);
            Run("3.5.15: no mapa, a reação que leva à etapa seguinte não cobre as que ficam ao lado", TestOverviewColumn3515);
        }

        // ---- D1 ----

        private static void TestOnceDestination3515()
        {
            // The sentence, at both sides of the boundary.
            var r = Reaction35("Barra", "switch");
            r.Next = new FlowNode { Kind = "macro", Macro = "Luta do boss.json", Once = true };
            var at = new ReactionPlace { Here = "Enel-Portal", NextName = "Luta do boss", NextOnce = true };
            string once = ReactionCard.SayFor(r, at, true);
            StringContains(once, "Roda Luta do boss uma vez.", "D1: a frase da etapa de uma vez");
            Assert(!once.Contains("repetir"), "D1: a etapa de uma vez foi dita repetindo: " + once);
            r.Next.Once = at.NextOnce = false;
            StringContains(ReactionCard.SayFor(r, at, true), "Passa a repetir Luta do boss.", "D1: a frase da etapa que repete");
            // The page tells the card (PlaceOf), from the box as the file has it.
            ResetFormState();
            Macros3515();
            var f = new Flow { Name = "Uma vez", Main = "Enel-Portal.json" };
            var bar = Reaction35("Barra", "switch");
            bar.Next = new FlowNode { Kind = "macro", Macro = "Luta do boss.json", Once = true };
            bar.Next.Reactions.Add(Reaction35("Fim da luta", "back"));
            f.Reactions.Add(bar);
            string path = FlowLibrary.Save(f, "Uma vez");
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var card = PageField<ReactionCard>(page, "_card");
                    OpenFlow3515(form, page, path, bar.Id);
                    StringContains(card.SayText, "Roda Luta do boss uma vez.", "D1: na página, a etapa de uma vez foi dita repetindo: " + card.SayText);
                    var g = Flow.Load(path);
                    g.Reactions[0].Next.Once = false;
                    FlowLibrary.SaveOver(g, path);
                    OpenFlow3515(form, page, path, bar.Id);
                    StringContains(card.SayText, "Passa a repetir Luta do boss.", "D1: na página, a etapa em Repete não foi dita repetindo: " + card.SayText);
                });
            }
            finally { Cleanup3515(); }
        }

        // ---- D2 ----

        private static void TestArrivalWaitOnce3515()
        {
            var f = new Flow { Name = "Espera", Main = "Enel-Portal.json" };
            var bar = Reaction35("Barra", "switch");
            bar.Next = new FlowNode { Kind = "macro", Macro = "Luta do boss.json", ArriveMs = 6000 };
            bar.Next.Reactions.Add(Reaction35("Fim", "back"));
            f.Reactions.Add(bar);
            var session = new FlowPreviewSession(f, PreviewMacro3515);
            Assert(session.GuidedChoose(bar.Id) && session.GuidedAdvance(), "D2: a prévia não seguiu a Barra");
            Equal("6 s ao chegar", session.ContextWaitText, "D2: a espera ao chegar não virou o selo");
            Assert(!session.GuidedNotice.Contains("6 s") && !session.GuidedNotice.Contains("Espera ao chegar"), "D2: a espera foi dita de novo no aviso: " + session.GuidedNotice);
            var settings = new Settings();
            using (var form = Quiet<FlowPreviewForm>(delegate { return new FlowPreviewForm(Theme.Resolve(settings), settings, new FlowPreviewSession(f, PreviewMacro3515)); }))
            {
                form.Show(); PumpFor(80);
                form.Choose(bar.Id); PumpFor(20);
                ClickControl(form.FollowButton); PumpFor(60);
                Equal(1, Occurrences3515(form.NowText, "6 s"), "D2: o cartão Agora não disse a espera uma vez só: " + form.NowText);
                Equal("", form.NoticeText, "D2: a prévia mostrou um aviso com a espera: " + form.NoticeText);
                form.Close();
            }
        }

        // ---- D3 ----

        private static void TestSingulars3515()
        {
            var f = new Flow { Name = "Singular", Main = "Enel-Portal.json" };
            var one = Reaction35("Carta", "continue");
            one.Act = "clicks";
            one.Clicks = new List<ReactionClick> { new ReactionClick { X = 20, Y = 20, DelayAfterMs = 500 } };
            one.ClickRefW = 640; one.ClickRefH = 360;
            f.Reactions.Add(one);
            var s = new FlowPreviewSession(f, PreviewMacro3515);
            Assert(s.GuidedChoose(one.Id), "D3: a prévia não escolheu a Carta");
            StringContains(s.GuidedTriggerText, "Reconhece a imagem ensinada", "D3: uma imagem não foi dita no singular");
            Assert(!s.GuidedTriggerText.Contains("uma das 1"), "D3: \"uma das 1 imagens\" voltou: " + s.GuidedTriggerText);
            StringContains(s.GuidedActionText, "1 clique na referência", "D3: um clique não foi dito no singular");
            Assert(!s.GuidedActionText.Contains("(s)") && !s.GuidedChoiceSummary(one.Id).Contains("(s)"), "D3: \"clique(s)\" voltou");
            Equal("1 clique", s.ChoiceActText(one.Id), "D3: o cartão da Prévia não disse 1 clique");
            one.Clicks.Add(new ReactionClick { X = 30, Y = 30, DelayAfterMs = 500 });
            Equal("2 cliques", new FlowPreviewSession(f, PreviewMacro3515).ChoiceActText(one.Id), "D3: dois cliques não foram ditos no plural");
            var m = new FlowPreviewMacro("um.json", ClientMacro("um", 1), "");
            Assert(m.SummaryText.StartsWith("1 passo · 1 clique", StringComparison.Ordinal), "D3: o resumo de um macro de um passo: " + m.SummaryText);
            Assert(m.Detail.StartsWith("1 passo ·", StringComparison.Ordinal), "D3: o detalhe de um macro de um passo: " + m.Detail);
            Equal("Concluído: 1 volta", Player.CyclesDoneText(1), "D3: o fim de uma volta");
            Equal("Concluído: 3 voltas", Player.CyclesDoneText(3), "D3: o fim de três voltas");
            Equal("Fluxo importado com 1 macro novo e 1 reutilizado.", LibraryPage.ImportedText(1, 1), "D3: a importação com um de cada");
            Equal("Fluxo importado com 2 macros novos e 0 reutilizados.", LibraryPage.ImportedText(2, 0), "D3: a importação no plural");
            StringContains(RecordingViewer.NearlyAlwaysText(1), "única foto", "D3: uma gravação de uma foto");
            StringContains(RecordingViewer.NearlyAlwaysText(5), "quase todas as 5 fotos", "D3: uma gravação de cinco fotos");
            StringContains(RecordingViewer.PassedText(1), "pela única foto", "D3: passou por uma foto");
            var summary = (string)typeof(FlowDiagnosticForm).GetMethod("ConfigurationSummary", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { f, f.Reactions[0] });
            Assert(!summary.Contains("(s)"), "D3: o Diagnóstico ainda diz clique(s): " + summary);
        }

        // ---- D4, I10, I11, I12, S4 ----

        private static Flow PreviewFlow3515(int extra, out Reaction carta, out Reaction portal)
        {
            var f = new Flow { Name = "Prévia", Main = "Enel-Portal.json" };
            carta = Reaction35("Carta", "continue");
            carta.SourceRecording = "20260925-061000-a1b2"; carta.SourceMs = 1000;
            portal = Reaction35("Portal", "switch");
            portal.Next = new FlowNode { Kind = "macro", Macro = "Luta do boss.json" };
            portal.Next.Reactions.Add(Reaction35("Volta", "back"));
            portal.SourceRecording = "20260925-061000-a1b2"; portal.SourceMs = 2000;
            f.Reactions.Add(carta);
            f.Reactions.Add(portal);
            for (int i = 0; i < extra; i++)
            {
                var r = Reaction35("Mais " + (i + 1), "continue");
                r.SourceRecording = "20260925-061000-a1b2"; r.SourceMs = 3000 + i * 1000;
                f.Reactions.Add(r);
            }
            return f;
        }

        private static void TestPreviewTiles3515()
        {
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            var photo = Backdrop(640, 360, 3515);
            PhotoFunc photos = delegate(Reaction x) { return photo; };
            Reaction carta, portal;
            var f = PreviewFlow3515(0, out carta, out portal);
            using (var form = Quiet<FlowPreviewForm>(delegate { return new FlowPreviewForm(theme, settings, new FlowPreviewSession(f, PreviewMacro3515), photos); }))
            {
                form.Show(); PumpFor(150);
                foreach (var c in Tree(form)) Assert(!(c is ListBox) && !(c is ComboBox), "I10: a prévia usa um controle nativo: " + c.GetType().Name);
                Equal(2, form.Tiles.Count, "a prévia não mostrou as duas imagens");
                Equal(0, form.TilesHost.MaxOffset, "D4: duas imagens não couberam sem rolar");
                foreach (var t in form.Tiles)
                {
                    Rectangle cut = t.Cut;
                    Assert(t.FromPhoto && !cut.IsEmpty, "S4: o cartão de " + t.Words + " não mostrou a foto da gravação com o recorte");
                    StringContains(t.AtTag, "na gravação", "S4: o cartão de " + t.Words + " não disse o ponto da gravação");
                }
                form.Choose(portal.Id); PumpFor(40);
                var follow = form.RectangleToClient(form.FollowButton.RectangleToScreen(form.FollowButton.ClientRectangle));
                Assert(form.FollowButton.Visible && form.ClientRectangle.Contains(follow), "D4: Seguir ficou fora da janela: " + follow);
                string decision = form.DecisionText;
                StringContains(decision, "Depois: Luta do boss", "a faixa não disse para onde a reação passa: " + decision);
                Assert(!decision.Contains("referência") && !decision.Contains("(10, 10)") && !decision.Contains("Executaria"), "I12: texto técnico na faixa: " + decision);
                int notes = 0;
                foreach (var c in Tree(form))
                {
                    var l = c as TextLabel;
                    if (l != null && l.Visible && (l.Text.Contains("nada é enviado") || l.Text.Contains("não detecta") || l.Text.Contains("não executa") || l.Text.Contains("não é a tela atual"))) notes++;
                }
                Equal(0, notes, "I11: avisos repetidos fora do selo");
                Equal("Simulação · nada é enviado ao jogo", form.SimText, "I11: o selo mudou");
                form.Close();
            }
            // Four pictures: legible (at least 170 px), only the box of pictures scrolls.
            f = PreviewFlow3515(2, out carta, out portal);
            using (var form = Quiet<FlowPreviewForm>(delegate { return new FlowPreviewForm(theme, settings, new FlowPreviewSession(f, PreviewMacro3515), photos); }))
            {
                form.Show(); PumpFor(150);
                Equal(4, form.Tiles.Count, "a prévia não mostrou as quatro imagens");
                for (int i = 0; i < form.Tiles.Count; i++)
                {
                    Assert(form.Tiles[i].Width >= form.LogicalToDeviceUnits(170), "D4: com quatro imagens, um cartão ficou pequeno demais: " + form.Tiles[i].Width);
                    for (int j = i + 1; j < form.Tiles.Count; j++)
                        Assert(!form.Tiles[i].Bounds.IntersectsWith(form.Tiles[j].Bounds), "D4: cartões sobrepostos");
                }
                foreach (var c in Tree(form)) Assert(!(c is ListBox) && !(c is ComboBox), "I10: com quatro, um controle nativo: " + c.GetType().Name);
                form.Close();
            }
            // Without the recording's photo: the cut itself, said so.
            f = PreviewFlow3515(0, out carta, out portal);
            using (var form = Quiet<FlowPreviewForm>(delegate { return new FlowPreviewForm(theme, settings, new FlowPreviewSession(f, PreviewMacro3515), null); }))
            {
                form.Show(); PumpFor(100);
                foreach (var t in form.Tiles)
                {
                    Assert(!t.FromPhoto, "S4: sem a foto, o cartão de " + t.Words + " disse que é da gravação");
                    Equal("de outra gravação", t.AtTag, "S4: sem a foto, o cartão não disse de onde veio o recorte");
                }
                form.Close();
            }
        }

        // ---- D5 ----

        // The overview drawn the same whatever is chosen (the chosen box's
        // "+ Reação" once widened its column: the map moved under the click).
        private static void TestOverviewStill3515()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = page.MapControl;
                    OpenFlow3515(form, page, path, null);
                    Assert(map.Overview, "a sonda: o mapa não abriu na visão geral");
                    map.Fit(); map.Refresh();
                    string places = OverviewPlaces3515(map);
                    OverviewApart3515(map, "sem nada escolhido");
                    string node = flow.Reactions.Find(x => x.Next != null).Next.Id;
                    ClickMap(map, map.CenterOfMain); PumpFor(20);
                    Assert(map.MainSelected, "a sonda: o clique não escolheu o principal");
                    Equal(places, OverviewPlaces3515(map), "escolher o principal mexeu no desenho");
                    OverviewApart3515(map, "com o principal escolhido");
                    ClickMap(map, map.CenterOfNode(node)); PumpFor(20);
                    Equal(node, map.SelectedNode, "a sonda: o clique não escolheu a caixa");
                    Equal(places, OverviewPlaces3515(map), "escolher uma caixa mexeu no desenho");
                    OverviewApart3515(map, "com uma caixa escolhida");
                    int row = map.Rows.FindIndex(x => x.Next == null);
                    ClickMap(map, map.CenterOfRow(row)); PumpFor(20);
                    Equal(map.Rows[row].Id, map.Selected, "a sonda: o clique não escolheu a reação");
                    Equal(places, OverviewPlaces3515(map), "escolher uma reação mexeu no desenho");
                    OverviewApart3515(map, "com uma reação escolhida");
                });
            }
            finally { Cleanup3515(); }
        }

        // The first stage's reactions going below its box, and the one that
        // leads to the next stage, with a long name: in one column it comes
        // under them; with room, beside them (it once sat over the last ones).
        private static void TestOverviewColumn3515()
        {
            ResetFormState();
            Macros3515();
            var f = new Flow { Name = "Coluna", Main = "Enel-Portal.json" };
            foreach (var n in new[] { "Aviso um", "Aviso dois", "Aviso três" }) f.Reactions.Add(Reaction35(n, "continue"));
            var go = Reaction35("Tela do chefão com um nome bem comprido", "switch");
            go.Next = new FlowNode { Kind = "macro", Macro = "Luta do boss.json" };
            go.Next.Reactions.Add(Reaction35("Volta", "back"));
            f.Reactions.Add(go);
            string path = FlowLibrary.Save(f, "Coluna");
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = page.MapControl;
                    OpenFlow3515(form, page, path, null);
                    Assert(map.Overview, "a sonda: o mapa não abriu na visão geral");
                    map.Fit(); map.Refresh();
                    var main = map.MainOnCanvas;
                    var pill = map.RowOnCanvas(map.Rows.FindIndex(x => x.Name == "Aviso três"));
                    var words = map.RowOnCanvas(map.Rows.FindIndex(x => x.Next != null));
                    Assert(pill.Bottom > main.Bottom + 10, "a sonda: a coluna do principal não desceu abaixo da caixa (" + pill + " / " + main + ")");
                    if (map.OneColumn) Assert(words.Top >= pill.Bottom, "E1: a que leva adiante começa antes do fim das outras (" + words + " / " + pill + ")");
                    else Assert(words.Right <= pill.Left, "E1: a que leva adiante entrou na coluna das outras (" + words + " / " + pill + ")");
                    foreach (int pct in new[] { 100, 75, 50 })
                    {
                        ZoomTo359(map, map.CenterOfMain, pct); PumpFor(20);
                        OverviewApart3515(map, "E1: coluna a " + pct + "%");
                    }
                });
            }
            finally { Cleanup3515(); }
        }

        // ---- D6, D7 ----

        private static void TestEditorRoom3515()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var target = flow.AllReactions().Find(x => x.Name == "Tela do chefão");
                    OpenFlow3515(form, page, path, target.Id);
                    var pane = PageField<Control>(page, "_pane");
                    int before = pane.Width, mapBefore = page.MapControl.Width;
                    var options = Options36(page); PumpFor(60);
                    Equal(before, pane.Width, "D6: Mais opções mudou a largura do painel");
                    Assert(options.Width >= pane.Width - options.LogicalToDeviceUnits(4), "D6: Mais opções não tem a largura do painel (" + options.Width + " de " + pane.Width + " px)");
                    Equal(mapBefore, page.MapControl.Width, "D6: Mais opções tirou espaço do mapa");
                    Assert(page.MapControl.Width >= page.LogicalToDeviceUnits(FlowsPage.MinMapWidth) - 2, "D6: o mapa sumiu com Mais opções aberta (" + page.MapControl.Width + ")");
                    // The foot comes with the first change, in its own place under the rows.
                    var foot = PageField<Control>(options, "_foot");
                    var body = PageField<Control>(options, "_body");
                    Assert(!OwnVisibleState(foot), "D7: sem mudança, o pé apareceu");
                    OptionName36(options, "Tela do chefão 2"); PumpFor(40);
                    int air = options.LogicalToDeviceUnits(8);
                    Assert(OwnVisibleState(foot) && foot.Top >= body.Bottom && foot.Bottom <= options.Height, "D7: o pé de Mais opções não tem o seu lugar (pé " + foot.Bounds + ", corpo " + body.Bounds + ")");
                    foreach (var b in new[] { options.CancelButton, options.ApplyButton })
                        Assert(OwnVisibleState(b) && b.Top >= air && b.Bottom <= foot.Height - air, "D7: " + b.Caption + " ficou colado na borda do pé (" + b.Bounds + " em " + foot.Size + ")");
                    ClickControl(options.CancelButton); PumpFor(20);
                    Assert(!options.HasChanges && !OwnVisibleState(foot), "D7: Cancelar não desfez o rascunho, ou o pé ficou");
                    CallHidden(page, "LeaveOptions"); PumpFor(40);
                    Assert(OptionsNow36(page) == null, "‹ não fechou Mais opções");
                    Equal(before, pane.Width, "fechar Mais opções não devolveu a largura do painel");
                });
            }
            finally { Cleanup3515(); }
            // The narrow editor (a dialog or a small panel): the same line.
            var settings = new Settings();
            using (var editor = new ReactionEditor(Theme.Resolve(settings), settings, 1, Reaction35("Carta", "continue"), new List<LibraryEntry>(), null, null))
            {
                editor.Size = new Size(editor.LogicalToDeviceUnits(400), editor.LogicalToDeviceUnits(420));
                PumpFor(20);
                var line = PageField<Control>(editor, "_footLine");
                var mark = PageField<Control>(editor, "_mark");
                Assert(line.Top >= editor.Body.Bottom && mark.Top >= line.Bottom + editor.LogicalToDeviceUnits(8), "D7: no editor estreito, o pé ficou colado no corpo");
            }
        }

        // ---- I1, I2, I5, I8 ----

        private static void TestOneTitlePerLevel3515()
        {
            Assert(typeof(FlowsPage).GetField("_bar", BindingFlags.Instance | BindingFlags.NonPublic) == null, "I5: a faixa do item voltou");
            Assert(typeof(FlowsPage).GetField("_configure", BindingFlags.Instance | BindingFlags.NonPublic) == null, "I8: o botão gêmeo de Como rodar voltou");
            Assert(typeof(FlowsPage).GetField("_mapExpand", BindingFlags.Instance | BindingFlags.NonPublic) == null, "I5: ⤢ voltou ao mapa (o □ da barra do título faz isso)");
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var target = flow.AllReactions().Find(x => x.Name == "Tela do chefão");
                    OpenFlow3515(form, page, path, target.Id);
                    int seen = 0, flowNames = 0;
                    foreach (var c in Tree(page))
                    {
                        if (!c.Visible) continue;
                        var l = c as TextLabel; var b = c as IconButton; var t = c as FlowTitle;
                        string text = l != null ? l.Text : b != null ? b.Caption : t != null ? t.FlowName : null;
                        if (text == "Tela do chefão") seen++;
                        if (text == flow.Name) flowNames++;
                    }
                    Equal(1, seen, "I1: o nome da reação apareceu mais de uma vez (ou nenhuma) fora do mapa");
                    Equal(1, flowNames, "I1: o nome do fluxo apareceu mais de uma vez");
                    Assert(!page.Header.Visible, "I1: o título da página voltou acima do título do fluxo");
                    var tools = PageField<Control>(page, "_tools");
                    Assert(PageField<Control>(page, "_undoFlow").Parent == tools && tools.Parent == page.MapControl && tools.Top > page.MapControl.Height / 2, "I5: desfazer saiu do pé do mapa");
                    Assert(PageField<Control>(page, "_diagnoseFlow").Parent == PageField<ScrollHost>(page, "_runBody").Content, "I5: o diagnóstico saiu dos ajustes do fluxo");

                    // I2: a box that runs once says it once (the rest is in tooltips).
                    var onceFlow = Flow.Load(path); onceFlow.MainOnce = true; FlowLibrary.SaveOver(onceFlow, path);
                    page.OpenOn(path, null, false); GoTo(form, "controle"); GoTo(form, "fluxos"); PumpFor(60);
                    ClickMap(page.MapControl, page.MapControl.CenterOfMain); PumpFor(40);
                    int once = 0;
                    foreach (var c in Tree(PageField<Control>(page, "_pane")))
                    {
                        var l = c as TextLabel;
                        if (l != null && l.Visible && l.Text.IndexOf("uma vez", StringComparison.OrdinalIgnoreCase) >= 0) once++;
                    }
                    Equal(1, once, "I2: o painel da caixa que roda uma vez disse \"uma vez\" esse número de vezes (o certo é uma)");
                });
            }
            finally { Cleanup3515(); }
        }

        // ---- I3 ----

        private static void TestPanelNoAccent3515()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var pane = PageField<Control>(page, "_pane");
                    Action<string> check = delegate(string when)
                    {
                        PumpFor(30);
                        foreach (var c in Tree(pane))
                        {
                            var b = c as IconButton;
                            if (b == null || !b.Visible) continue;
                            bool inEditor = false;
                            for (var p = b.Parent; p != null; p = p.Parent) if (p is ReactionOptions) inEditor = true;
                            if (inEditor) continue;
                            Assert(b.Role != ButtonRole.Accent, "I3: botão de destaque no painel (" + when + "): " + (b.Caption.Length > 0 ? b.Caption : b.AccessibleName));
                        }
                    };
                    var target = flow.AllReactions().Find(x => x.Name == "Tela do chefão");
                    OpenFlow3515(form, page, path, target.Id);
                    check("reação");
                    ClickMap(page.MapControl, page.MapControl.CenterOfMain);
                    check("principal");
                    ClickMap(page.MapControl, page.MapControl.CenterOfNode(target.Next.Id));
                    check("caixa");
                    ShowPaneTab3515(page, 0);
                    check("Ajustes");
                    ShowPaneTab3515(page, 1);
                });
            }
            finally { Cleanup3515(); }
        }

        // ---- I4 ----

        private static void TestGlossary3515()
        {
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            string[] forbidden = { "Rodar um macro", "Não clicar", "trecho", "entra em", "vai para", "executa", "Executa" };
            Action<string, string> clean = delegate(string what, string text)
            {
                foreach (var word in forbidden) Assert(!text.Contains(word), "I4: " + what + " usa \"" + word + "\": " + text);
            };
            using (var card = new ReactionCard { Width = 340 })
            {
                card.Fill(Reaction35("Carta", "continue"), ReactionPlace.InMain("Início", 1, 1), null, 0, false, "", false, false);
                Equal("Clicar,Rodar macro,Só olhar", string.Join(",", card.ActControl.Items.ToArray()), "I4: o cartão");
            }
            using (var editor = new ReactionEditor(theme, settings, 1, Reaction35("Carta", "continue"), new List<LibraryEntry>(), null, null))
            {
                editor.Size = new Size(editor.LogicalToDeviceUnits(600), editor.LogicalToDeviceUnits(600)); PumpFor(10);
                var act = PageField<Segmented>(editor, "_do");
                Equal("Clicar,Rodar macro,Só olhar", string.Join(",", act.Items.ToArray()), "I4: o Avançado largo");
                Equal("Faz", PageField<TextLabel>(editor, "_capDo").Text, "I4: o rótulo da ação no Avançado");
                editor.Size = new Size(editor.LogicalToDeviceUnits(400), editor.LogicalToDeviceUnits(600)); PumpFor(10);
                Equal("Clicar,Macro,Só olhar", string.Join(",", act.Items.ToArray()), "I4: o Avançado estreito");
            }
            // The recording's cut, the Prévia and the Diagnóstico.
            ResetFormState();
            Macros3515();
            var rec = MakeRecordingAt(DateTime.Now.AddMinutes(-5), 3515);
            var f = new Flow { Name = "Glossário", Main = "Enel-Portal.json", Recording = rec.Id };
            var bar = Reaction35("Barra", "switch");
            bar.Next = new FlowNode { Kind = "macro", Macro = "Luta do boss.json" };
            bar.Next.Reactions.Add(Reaction35("Fim", "back"));
            f.Reactions.Add(bar);
            string path = FlowLibrary.Save(f, "Glossário");
            try
            {
                using (var v = Quiet<RecordingViewer>(delegate { return new RecordingViewer(theme, settings, rec, path, null, 0); }))
                    Equal("Clicar,Rodar macro,Só olhar", string.Join(",", PageField<Segmented>(v, "_act").Items.ToArray()), "I4: o recorte na gravação");
                var s = new FlowPreviewSession(f, PreviewMacro3515);
                s.GuidedChoose(bar.Id);
                clean("a Prévia", s.ChoiceDestText(bar.Id) + " | " + s.ChoiceActSub(bar.Id) + " | " + s.ContextKind + " | " + s.GuidedNowText);
                var summary = (string)typeof(FlowDiagnosticForm).GetMethod("ConfigurationSummary", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { f, f.Reactions[0] });
                StringContains(summary, "Depois · avança para “Luta do boss”", "I4: o Diagnóstico não usa \"avança\"");
                StringContains(summary, "Faz · só olha", "I4: o Diagnóstico não usa \"Só olhar\"");
                clean("o Diagnóstico", summary);
                clean("o Diagnóstico da caixa", FlowDiagnostics.Describe(f, "nada", bar.Next.Id) + FlowDiagnostics.Describe(f, bar.Next.Reactions[0].Id, ""));
            }
            finally { Cleanup3515(); }
        }

        // ---- I6, I7 ----

        private static Bitmap IconPicture3515(string icon, bool mirror)
        {
            var b = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.Black);
                if (mirror) { g.TranslateTransform(32, 0); g.ScaleTransform(-1, 1); }
                Icons.Paint(g, icon, new Rectangle(0, 0, 32, 32), Color.White);
            }
            return b;
        }

        private static int IconDifference3515(Bitmap a, Bitmap b)
        {
            int diff = 0;
            for (int y = 0; y < a.Height; y++)
                for (int x = 0; x < a.Width; x++)
                    diff += Math.Abs(a.GetPixel(x, y).R - b.GetPixel(x, y).R);
            return diff;
        }

        private static void TestHistoryIcons3515()
        {
            using (var redo = IconPicture3515(Icons.Redo, false))
            using (var undoMirrored = IconPicture3515(Icons.Undo, true))
            using (var right = IconPicture3515(Icons.Right, false))
            {
                Assert(IconDifference3515(redo, undoMirrored) < IconDifference3515(redo, right) / 4, "I6: o Refazer não é o Desfazer espelhado");
            }
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    OpenFlow3515(form, page, path, null);
                    Equal(Icons.Redo, PageField<IconButton>(page, "_redoFlow").Icon, "I6: o Refazer da página");
                    CallHidden(page, "OpenFlowMenu"); PumpFor(30);
                    var menu = page.MenuShown;
                    ToolStripItem export = null;
                    foreach (ToolStripItem it in menu.Items) if (it.Name == "export") export = it;
                    Assert(export != null, "I7: o ⋯ do fluxo não tem Exportar: " + MenuText3515(menu));
                    var look = export.Tag as AppMenu.Look;
                    Assert(look != null && look.Icon == Icons.Export, "I7: Exportar não tem o ícone de exportar");
                    menu.Close();
                    // R1: every Exportar of the app with it, none with Salvar's (3.6: the Biblioteca's is in its "⋯", TestLibraryMenus36).
                    Equal(Icons.Export, FormField<IconButton>(form, "btnExport").Icon, "I7: o Exportar do Controle");
                });
            }
            finally { Cleanup3515(); }
        }

        // ---- I9 ----

        private static void TestRecordingChip3515()
        {
            ResetFormState();
            Macros3515();
            var rec = MakeRecordingAt(DateTime.Now.AddMinutes(-5), 3516);
            var f = new Flow { Name = "Com gravação", Main = "Enel-Portal.json", Recording = rec.Id };
            f.Reactions.Add(Reaction35("Carta", "continue"));
            string path = FlowLibrary.Save(f, "Com gravação");
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    OpenFlow3515(form, page, path, f.Reactions[0].Id);
                    var chip = PageField<IconButton>(page, "_recButton");
                    // Narrow (the panel open): short, or the icon alone, with what it is in its name.
                    Assert(OwnVisibleState(chip), "I9: o botão das fotos da rodada sumiu");
                    Equal("Abrir as fotos da rodada", chip.AccessibleName, "I9: só com o ícone, o botão não diz o que é");
                    Assert(chip.Caption != "Abrir", "I9: o botão virou só \"Abrir\"");
                    // Wide (the panel folded): its words.
                    CallHidden(page, "ToggleDetails"); PumpFor(40);
                    Equal("Fotos da rodada", chip.Caption, "I9: com espaço, o botão não disse o que é");
                    CallHidden(page, "ToggleDetails"); PumpFor(40);
                    // How many there are: with the flow's settings.
                    StringContains(PageField<TextLabel>(page, "_photosNote").Text, rec.Shots.Count + " fotos", "I9: os ajustes não dizem quantas fotos há");
                    // It opens them at once, with no menu between.
                    int opened = 0;
                    MainForm.ShowViewerForTests = delegate(RecordingViewer v) { opened++; return null; };
                    ClickControl(chip); PumpFor(60);
                    Equal(1, opened, "I9: o botão não abriu as fotos da rodada");
                });
            }
            finally { Cleanup3515(); }
        }

        // ---- I13 ----

        private static void TestHintsCapitalized3515()
        {
            var settings = new Settings();
            // The hints under a setting, and the small labels.
            Action<Control, string, int> check = delegate(Control root, string what, int least)
            {
                int seen = 0;
                foreach (var c in Tree(root))
                {
                    var l = c as TextLabel;
                    var line = c as SettingLine;
                    string hint = l != null && l.Font == Fonts.Small ? l.Text : line != null ? line.Hint : "";
                    if (!OwnVisibleState(c) || string.IsNullOrEmpty(hint)) continue;
                    seen++;
                    Assert(!char.IsLower(hint[0]), "I13: uma dica de " + what + " começa com minúscula: " + hint);
                }
                Assert(seen >= least, "I13: a sonda achou só " + seen + " dicas em " + what);
            };
            using (var node = new NodeCard { Width = 340 })
            {
                node.FillMain("Início", "primeiro macro", false, "Roda uma vez e espera.", false, true, true, "", 6000, true);
                Assert(char.IsUpper(node.WaitHint[0]), "I13: a dica da espera da etapa 1 começa com minúscula: " + node.WaitHint);
                node.Fill("Início › Luta", "macro", false, "Repete até sair.", false, false, true, true, "", 1500, false);
                Assert(char.IsUpper(node.WaitHint[0]), "I13: a dica da espera de uma etapa começa com minúscula: " + node.WaitHint);
            }
            var stay = Reaction35("Carta", "continue");
            using (var options = new ReactionOptions(stay, ReactionPlace.InMain("Início", 1, 1), 2, true, null, null) { Size = new Size(340, 600) })
            {
                check(options, "Mais opções", 4);   // the wait, where, any stage, on
                options.Recovery = true;
                stay = Reaction35("Espera", "switch");
                stay.Next = new FlowNode { Kind = "watch" };
                options.Reset(stay, ReactionPlace.InMain("Início", 1, 1), 2);
                check(options, "Recuperar se travar", 2);   // after how long, how many times
            }
            using (var editor = new ReactionEditor(Theme.Resolve(settings), settings, 1, Reaction35("Carta", "continue"), new List<LibraryEntry>(), null, null))
            {
                editor.Size = new Size(editor.LogicalToDeviceUnits(600), editor.LogicalToDeviceUnits(600)); PumpFor(10);
                Assert(char.IsUpper(PageField<TextLabel>(editor, "_waitHint").Text[0]), "I13: a dica da espera do Avançado começa com minúscula");
            }
        }

        // ---- I14 ----

        // R1 of I14: every grey word straight on the window's photo (no card under
        // it), on every page, gets its soft shadow; only over a photo.
        private static int DarkPixels3515(Control c)
        {
            using (var bmp = new Bitmap(Math.Max(1, c.Width), Math.Max(1, c.Height)))
            {
                c.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                int n = 0;
                for (int y = 0; y < bmp.Height; y++)
                    for (int x = 0; x < bmp.Width; x++) { var p = bmp.GetPixel(x, y); if (p.R + p.G + p.B < 150) n++; }
                return n;
            }
        }

        private static void TestPhotoText3515()
        {
            var theme = Theme.Preset("Meia-noite");
            Func<bool, bool, int> shaded = delegate(bool photo, bool halo)
            {
                using (var form = new ChromeForm { ClientSize = new Size(320, 120), ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000) })
                {
                    form.ApplyChrome(theme, new Settings { BackgroundMode = photo ? "image" : "color" });
                    var back = new Panel { BackColor = Color.Red, Bounds = new Rectangle(0, 0, 300, 100) };
                    var label = new TextLabel { Text = "Sombra sobre a foto", Font = Fonts.Body, Muted = true, Halo = halo, Bounds = new Rectangle(10, 10, 280, 40) };
                    label.ApplyTheme(theme);
                    back.Controls.Add(label);
                    form.Controls.Add(back);
                    form.Show(); PumpFor(20);   // a hidden window does not paint its children
                    int n = DarkPixels3515(back);
                    form.Hide();
                    return n;
                }
            };
            Assert(shaded(true, true) > 20, "I14: com foto, o texto marcado não ganhou sombra");
            Equal(0, shaded(true, false), "I14: a sonda: sem Halo apareceu sombra");
            Equal(0, shaded(false, true), "I14: sem foto (só a cor), apareceu sombra");
            // A ghost button (no fill of its own) straight on the photo: the same shadow.
            Func<bool, int> ghost = delegate(bool photo)
            {
                using (var form = new ChromeForm { ClientSize = new Size(320, 120), ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000) })
                {
                    form.ApplyChrome(theme, new Settings { BackgroundMode = photo ? "image" : "color" });
                    var back = new Panel { BackColor = Color.Red, Bounds = new Rectangle(0, 0, 300, 100) };
                    var button = new IconButton { Caption = "Remover proteção da janela", Role = ButtonRole.Ghost, CaptionFont = Fonts.Control, Bounds = new Rectangle(10, 10, 280, 32) };
                    button.ApplyTheme(theme);
                    back.Controls.Add(button);
                    form.Controls.Add(back);
                    form.Show(); PumpFor(20);
                    int n = DarkPixels3515(back);
                    form.Hide();
                    return n;
                }
            };
            Assert(ghost(true) > 20, "I14: o botão fantasma sobre a foto não ganhou sombra");
            Equal(0, ghost(false), "I14: sem foto, o botão fantasma ganhou sombra");
            // Under a card (or a note, or the rail) the plate is there: no shadow.
            using (var form = new ChromeForm())
            {
                form.ApplyChrome(theme, new Settings { BackgroundMode = "image" });
                var card = new Card();
                var inCard = new TextLabel();
                var bare = new TextLabel();
                card.Controls.Add(inCard);
                form.Controls.Add(card);
                form.Controls.Add(bare);
                Assert(!Draw.OnPhoto(inCard) && Draw.OnPhoto(bare), "I14: a regra do que fica sobre a foto errou (no cartão / direto)");
            }
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            new Settings { BackgroundMode = "image" }.Save();
            var offenders = new List<string>();
            int seen = 0;
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0; form.Show(); PumpFor(150);
                    var page = (FlowsPage)PageOf(form, "fluxos");
                    page.OpenOn(path, null, false);
                    foreach (var key in new[] { "controle", "biblioteca", "fluxos", "teclas", "aorodar", "setravar", "janela", "aparencia", "ajuda" })
                    {
                        GoTo(form, key); PumpFor(80);
                        foreach (var c in Tree(form))
                        {
                            var l = c as TextLabel;
                            if (l == null || !l.Visible || string.IsNullOrEmpty(l.Text)) continue;
                            if (!(l.Muted || l.Secondary || (l.Tag as string) == "muted")) continue;
                            bool covered = false;
                            for (var p = l.Parent; p != null && !(p is Form); p = p.Parent)
                                if (p is Card || p is NoteBox || p is SidePane || p is IconButton) covered = true;
                            if (covered) continue;
                            seen++;
                            if (!l.Halo) offenders.Add(key + ": " + l.Text.Substring(0, Math.Min(50, l.Text.Length)));
                        }
                    }
                    // 3.6: the Biblioteca's own title is straight on the photo.
                    Assert(PageField<TextLabel>((Control)PageOf(form, "biblioteca"), "_title").Halo, "I14: o título da Biblioteca ficou sem sombra");
                    form.Hide();
                }
            }
            finally { Cleanup3515(); }
            Assert(seen >= 8, "I14: a sonda achou poucos textos sobre a foto (" + seen + ")");
            Assert(offenders.Count == 0, "I14: texto cinza direto sobre a foto, sem sombra: " + string.Join(" | ", offenders.ToArray()));
        }

        // ---- S1 ----

        private static void TestUniqueDefaultName3515()
        {
            var f = new Flow { Name = "Nomes", Main = "Enel-Portal.json" };
            f.Reactions.Add(Reaction35("Reação 2", "continue"));
            var bar = Reaction35("Barra", "switch");
            bar.Next = new FlowNode { Kind = "macro", Macro = "Luta do boss.json" };
            bar.Next.Reactions.Add(Reaction35("Reação 1", "back"));
            f.Reactions.Add(bar);
            // The place's number first (as before), past any name the flow already has.
            Equal("Reação 3", FlowsPage.NewReactionName(f, "Reação ", 3), "S1: o nome novo não é o do lugar");
            Equal("Reação 3", FlowsPage.NewReactionName(f, "Reação ", 2), "S1: o nome novo repetiu o da principal");
            Equal("Reação 2", FlowsPage.NewReactionName(new Flow(), "Reação ", 2), "S1: sem outra com o nome, não é o do lugar");
            f.Reactions.Add(Reaction35("Reação 4", "continue"));
            Equal("Reação 5", FlowsPage.NewReactionName(f, "Reação ", 4), "S1: o nome novo repetiu um que existe");
            Equal("Reação extra 1", FlowsPage.NewReactionName(f, "Reação extra ", 1), "S1: a primeira reação extra");
            f.Reactions.Add(Reaction35("passo 2", "continue"));
            Equal("Passo 3", FlowsPage.NewReactionName(f, "Passo ", 2), "S1: um passo novo repetiu o nome de outra reação (sem olhar maiúsculas)");
            f.Reactions.RemoveAt(f.Reactions.Count - 1);
            // The page's new reaction (captured in the game) in the box with one: not "Reação 2" again.
            ResetFormState();
            Macros3515();
            f.Reactions.RemoveAt(2);
            string path = FlowLibrary.Save(f, "Nomes");
            string named = null;
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    OpenFlow3515(form, page, path, bar.Next.Reactions[0].Id);
                    FlowsPage.EditReactionForTests = delegate(Reaction r) { named = r.Name; return null; };
                    AddLive36(page); PumpFor(30);
                    Assert(named != null, "S1: a nova reação não chegou ao editor");
                    foreach (var r in Flow.Load(path).AllReactions()) Assert(r.Name != named, "S1: o nome padrão repetiu \"" + named + "\"");
                    Equal("Reação 3", named, "S1: a segunda da caixa (Reação 2 é da principal) não pulou para a seguinte livre");
                });
            }
            finally { FlowsPage.EditReactionForTests = null; Cleanup3515(); }
        }

        // ---- S2 ----

        private static void TestEndOfPath3515()
        {
            var f = new Flow { Name = "Fim", Main = "Enel-Portal.json" };
            var go = Reaction35("Ir", "switch");
            go.Next = new FlowNode { Kind = "macro", Macro = "Luta do boss.json", Once = true };
            f.Reactions.Add(go);
            var settings = new Settings();
            using (var form = Quiet<FlowPreviewForm>(delegate { return new FlowPreviewForm(Theme.Resolve(settings), settings, new FlowPreviewSession(f, PreviewMacro3515)); }))
            {
                form.Show(); PumpFor(80);
                Equal("", form.EndText, "S2: a sonda: o começo não é o fim do caminho");
                form.Choose(go.Id); PumpFor(20);
                ClickControl(form.FollowButton); PumpFor(60);
                StringContains(form.EndText, "Fim do caminho", "S2: a prévia não disse que o caminho acaba aqui");
                StringContains(form.EndText, "Luta do boss", "S2: o fim não disse a caixa");
                Assert(form.AddHereButton.Visible, "S2: o fim do caminho não ofereceu uma reação ali");
                ClickControl(form.AddHereButton); PumpFor(20);
                Equal(go.Next.Id, form.AddReactionNodeId, "S2: Nova reação aqui não pediu a reação nesta caixa");
            }
        }

        // ---- S3 ----

        private static void TestLookalikes3515()
        {
            var back1 = Backdrop(640, 360, 11);
            var back2 = Backdrop(640, 360, 12);
            var stickA = Sticker(60, 40, 21);
            var stickB = Sticker(60, 40, 22);
            Paste(back1, stickA, new Point(100, 80));
            Paste(back2, stickA, new Point(100, 80));   // B's screen shows A's picture too
            Paste(back2, stickB, new Point(300, 200));
            var a = new Reaction { Name = "Passo A", Act = "none", Then = "continue", MinScore = 80, SourceRecording = "20260925-061000-a1b2", SourceMs = 1000 };
            a.Images.Add(new ReactionImage { Png = stickA.ToPngBase64(), X = 100, Y = 80, W = 60, H = 40, RefW = 640, RefH = 360 });
            var b = new Reaction { Name = "Carta B", Act = "none", Then = "continue", MinScore = 80, SourceRecording = "20260925-061000-a1b2", SourceMs = 2000 };
            b.Images.Add(new ReactionImage { Png = stickB.ToPngBase64(), X = 300, Y = 200, W = 60, H = 40, RefW = 640, RefH = 360 });
            var above = ReactionLookalikes.Measure(new List<Reaction> { a, b }, new List<Pixels> { back1, back2 }, new List<string> { "Passo A", "Carta B" }, null);
            Equal(1, above.Count, "S3: a de cima que também reconhece a tela da outra não foi achada");
            Assert(above[0].Id == a.Id && above[0].OtherId == b.Id && above[0].Score >= 80, "S3: o achado não é o Passo A na tela da Carta B");
            var below = ReactionLookalikes.Measure(new List<Reaction> { b, a }, new List<Pixels> { back2, back1 }, new List<string> { "Carta B", "Passo A" }, null);
            Equal(0, below.Count, "S3: com o Passo A embaixo (a Carta B vence lá), houve aviso");
            b.SourceMs = 1000;
            Equal(0, ReactionLookalikes.Measure(new List<Reaction> { a, b }, new List<Pixels> { back1, back1 }, new List<string> { "Passo A", "Carta B" }, null).Count,
                  "S3: duas reações da mesma foto viraram parecidas");
            b.SourceMs = 2000;
            // On the Prévia: the tile of the one above says it; the other does not.
            var f = new Flow { Name = "Parecidas", Main = "Enel-Portal.json" };
            f.Reactions.Add(a); f.Reactions.Add(b);
            PhotoFunc photos = delegate(Reaction x) { return x.SourceMs == 1000 ? back1 : back2; };
            var settings = new Settings();
            using (var form = Quiet<FlowPreviewForm>(delegate { return new FlowPreviewForm(Theme.Resolve(settings), settings, new FlowPreviewSession(f, PreviewMacro3515), photos); }))
            {
                form.Show(); PumpFor(60);
                var until = DateTime.Now.AddSeconds(10);
                while (!form.LikenessReady("") && DateTime.Now < until) PumpFor(30);
                Assert(form.LikenessReady(""), "S3: a medida não terminou");
                PumpFor(60);
                StringContains(form.Tiles[0].Warn, "também reconhece a tela de “Carta B”", "S3: o cartão do Passo A não avisou");
                Equal("", form.Tiles[1].Warn, "S3: o cartão da Carta B avisou sem razão");
                form.Close();
            }
        }

        // ---- the window, the panel, the map, the theme, the header, the menus ----

        private static void TestWideWindow3515()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var host = (IPageHost)form;
                    OpenFlow3515(form, page, path, null);
                    var normal = form.Size;
                    var area = Screen.FromControl(form).WorkingArea;
                    Assert(normal.Width < area.Width, "a sonda: a janela normal já ocupava a área toda");
                    host.SetFlowsWide(true); PumpFor(60);
                    Equal(area, form.Bounds, "⤢ não levou a janela à área de trabalho");
                    Assert(FormField<Settings>(form, "_settings").FlowsWide && Settings.Load().FlowsWide, "⤢ não ficou lembrado");
                    GoTo(form, "controle"); PumpFor(60);
                    Equal(area, form.Bounds, "navegar de Fluxos para Controle desfez o maximizado");
                    GoTo(form, "fluxos"); PumpFor(60);
                    Equal(area, form.Bounds, "de volta a Fluxos, a janela não voltou ampliada");
                    host.SetFlowsWide(false); PumpFor(60);
                    Equal(normal, form.Size, "⤡ não devolveu o tamanho da página");
                });
            }
            finally
            {
                var s = Settings.Load(); s.FlowsWide = false; s.Save();
                Cleanup3515();
            }
        }

        private static void TestPaneWidth3515()
        {
            var odd = new Settings { FlowPaneWidth = 9999 };
            var clean = (Settings)typeof(Settings).GetMethod("Sanitized", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(odd, null);
            Equal(Settings.FlowPaneMax, clean.FlowPaneWidth, "um arquivo com largura absurda não foi limitado");
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    OpenFlow3515(form, page, path, null);
                    var settings = FormField<Settings>(form, "_settings");
                    CallHidden(page, "ResizePane", page.LogicalToDeviceUnits(900), true); PumpFor(30);
                    Equal(Settings.FlowPaneMax, settings.FlowPaneWidth, "arrastar além do limite não parou no máximo");
                    Equal(Settings.FlowPaneMax, Settings.Load().FlowPaneWidth, "a largura não ficou lembrada");
                    Assert(page.MapControl.Width >= page.LogicalToDeviceUnits(FlowsPage.MinMapWidth) - 2, "o painel largo tirou o espaço mínimo do mapa");
                    CallHidden(page, "ResizePane", page.LogicalToDeviceUnits(100), true); PumpFor(30);
                    Equal(Settings.FlowPaneMin, settings.FlowPaneWidth, "arrastar aquém do limite não parou no mínimo");
                    CallHidden(page, "ResizePane", page.LogicalToDeviceUnits(Settings.FlowPaneDefault), true); PumpFor(30);
                });
            }
            finally { Cleanup3515(); }
        }

        private static void TestMapMode3515()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    Func<bool> marked = delegate
                    {
                        CallHidden(page, "OpenFlowMenu"); PumpFor(20);
                        var item = page.MenuShown.Items["classic"] as ToolStripMenuItem;
                        bool on = item != null && item.Checked;
                        page.MenuShown.Close();
                        return on;
                    };
                    OpenFlow3515(form, page, path, null);
                    Assert(page.MapControl.Overview && !marked(), "o mapa não abriu no desenho novo");
                    ChoosePage3515(page, "flow", "classic"); PumpFor(30);
                    Assert(!page.MapControl.Overview, "Mapa antigo, deitado, não mostrou o mapa de antes");
                    Assert(Settings.Load().FlowMapClassic, "Mapa antigo, deitado, não ficou lembrado");
                    OpenFlow3515(form, page, path, null);
                    Assert(!page.MapControl.Overview && marked(), "reabrir não manteve o mapa antigo");
                    ChoosePage3515(page, "flow", "classic"); PumpFor(30);
                    Assert(page.MapControl.Overview && !marked(), "desmarcar o mapa antigo não voltou ao novo");
                    Assert(!Settings.Load().FlowMapClassic, "o mapa novo não ficou lembrado");
                });
            }
            finally { Cleanup3515(); }
        }

        private static void TestRuntimeTheme3515()
        {
            var meia = Theme.Preset("Meia-noite");
            Assert(meia.Accent != Theme.Preset("Escuro").Accent, "a sonda: os dois temas têm o mesmo destaque");
            Reaction carta, portal;
            var f = PreviewFlow3515(0, out carta, out portal);
            using (var form = Quiet<FlowPreviewForm>(delegate { return new FlowPreviewForm(meia, new Settings(), new FlowPreviewSession(f, PreviewMacro3515)); }))
            {
                form.Show(); PumpFor(80);
                form.Choose(portal.Id); ClickControl(form.FollowButton); PumpFor(60);
                Assert(form.TrailChips.Count == 2, "a sonda: o caminho não tem duas caixas");
                foreach (var chip in form.TrailChips) Equal(meia.Accent, ThemeOf3515(chip).Accent, "um passo do caminho criado depois pinta com outro tema");
                foreach (var t in form.Tiles) Equal(meia.Accent, ThemeOf3515(t).Accent, "um cartão criado depois pinta com outro tema");
                form.Close();
            }
            using (var node = new NodeCard { Width = 340 })
            {
                node.ApplyTheme(meia);
                node.ShowLooks(new List<StageLook> { new StageLook { Id = "g1", Name = "Desconectou", Line = "Em qualquer etapa", Global = true, On = true } });
                Equal(meia.Accent, ThemeOf3515(node.GlobalToggleFor("g1")).Accent, "o interruptor de \"Também olha\" criado depois pinta com outro tema");
            }
        }

        private static void TestHeaderRow3515()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    OpenFlow3515(form, page, path, null);
                    var size = page.Size;
                    // One place's buttons: all there, inside it, named, none over another.
                    Action<int, string[], int> apart = delegate(int w, string[] names, int room)
                    {
                        var shown = new List<Control>();
                        foreach (var n in names) { var c = PageField<Control>(page, n); if (c.Visible) shown.Add(c); }
                        Equal(names.Length, shown.Count, "a " + w + " px, uma ação sumiu de " + string.Join(", ", names));
                        for (int i = 0; i < shown.Count; i++)
                        {
                            Assert(shown[i].Left >= 0 && shown[i].Right <= room, "a " + w + " px, " + names[i] + " saiu do lugar: " + shown[i].Bounds + " em " + room);
                            Assert(!string.IsNullOrEmpty(shown[i].AccessibleName) || shown[i] is FlowTitle, "a " + w + " px, " + names[i] + " ficou sem nome acessível");
                            for (int j = i + 1; j < shown.Count; j++)
                                Assert(!shown[i].Bounds.IntersectsWith(shown[j].Bounds), "a " + w + " px, " + names[i] + " cobriu " + names[j]);
                        }
                    };
                    var map = page.MapControl;
                    var tools = PageField<Control>(page, "_tools");
                    foreach (int w in new[] { 740, 640, 560 })
                    {
                        page.Size = new Size(page.LogicalToDeviceUnits(w), size.Height); page.Relayout(); PumpFor(30);
                        apart(w, new[] { "_title", "_new", "_preview", "_rehearse", "_setup", "_run", "_flowMore" }, page.ClientSize.Width);
                        // At the map's foot: the history and the round's photos, clear of the zoom.
                        apart(w, new[] { "_undoFlow", "_redoFlow", "_record" }, tools.Width);
                        Assert(map.ClientRectangle.Contains(tools.Bounds) && !tools.Bounds.IntersectsWith(map.ZoomGroup), "a " + w + " px, desfazer e as fotos saíram do mapa ou cobriram o zoom: " + tools.Bounds + " / " + map.ZoomGroup);
                    }
                    page.Size = size; page.Relayout(); PumpFor(20);
                });
            }
            finally { Cleanup3515(); }
        }

        private static void TestCardMenus3515()
        {
            using (var card = new ReactionCard { Width = 340 })
            {
                var r = Reaction35("Carta", "continue");
                card.Fill(r, ReactionPlace.InMain("Início", 1, 1), null, 0, true, "", false, false);
                string image = MenuText3515(OpenCardMenu3515(card, "image")); card.MenuShown.Close();
                Assert(image.Contains("pick=Escolher nas fotos da rodada") && image.Contains("live=Tirar uma foto do jogo agora") && image.Contains("more="), "com fotos da rodada, Trocar foto: " + image);
                card.Fill(r, ReactionPlace.InMain("Início", 1, 1), null, 0, false, "", false, false);
                image = MenuText3515(OpenCardMenu3515(card, "image")); card.MenuShown.Close();
                Assert(!image.Contains("pick=") && image.Contains("record=Fotografar uma rodada para escolher"), "sem fotos da rodada, Trocar foto: " + image);
                int chosen = 0;
                card.MinScoreChosen += delegate(int v) { chosen = v; };
                var score = OpenCardMenu3515(card, "score");
                var current = score.Items["s" + r.MinScore] as ToolStripMenuItem;
                Assert(current != null && current.Checked, "Precisão não marcou o valor de agora (" + r.MinScore + ")");
                ChooseInMenu3515(score, "s70", "Precisão");
                Equal(70, chosen, "escolher 70% não pediu 70%");
                string own = MenuText3515(OpenCardMenu3515(card, "more")); card.MenuShown.Close();
                Assert(own.Contains("toggle=Desligar esta reação") && own.Contains("remove=Tirar esta reação…"), "o ⋯ da reação: " + own);
                Assert(!own.Contains("editmacro="), "o ⋯ de uma que não roda macro ofereceu editar os passos de um: " + own);
                r.Act = "macro"; r.Macro = "Luta do boss.json";
                card.Fill(r, ReactionPlace.InMain("Início", 1, 1), null, 0, false, "", false, false);
                own = MenuText3515(OpenCardMenu3515(card, "more")); card.MenuShown.Close();
                Assert(own.Contains("editmacro=Editar os passos do macro"), "o ⋯ de uma que roda macro não ofereceu editar os passos dele: " + own);
            }
            using (var node = new NodeCard { Width = 340 })
            {
                node.FillMain("Início", "primeiro macro", false, "Roda.", false, true, true, "", 0, false);
                node.OpenMoreMenu(); PumpFor(10);
                string more = MenuText3515(node.MenuShown); node.MenuShown.Close();
                Assert(!more.Contains("remove=") && !more.Contains("watch="), "o ⋯ do principal ofereceu remover ou só esperar: " + more);
                node.Fill("Início › Luta", "macro", false, "Repete.", false, false, true, false, "Máximo de 12 reações aqui", 0, false);
                node.OpenMoreMenu(); PumpFor(10);
                more = MenuText3515(node.MenuShown); node.MenuShown.Close();
                Assert(more.Contains("remove=Tirar esta etapa…") && more.Contains("watch=Só esperar, sem rodar macro"), "o ⋯ da etapa: " + more);
                string told = "";
                bool asked = false;
                node.Told += delegate(string why) { told = why; };
                node.AddClicked += delegate { asked = true; };
                ClickControl(node.AddButton);
                Assert(!asked && told == "Máximo de 12 reações aqui", "sem lugar, Nova reação não disse por quê: " + told);
            }
            // The page saves the precision chosen on the card.
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var target = flow.AllReactions().Find(x => x.Name == "Tela do chefão");
                    OpenFlow3515(form, page, path, target.Id);
                    ChooseCard3515(PageField<ReactionCard>(page, "_card"), "score", "s70");
                    Equal(70, Flow.Load(path).FindReaction(target.Id).MinScore, "a precisão escolhida no cartão não ficou salva");
                });
            }
            finally { Cleanup3515(); }
        }
    }
}
