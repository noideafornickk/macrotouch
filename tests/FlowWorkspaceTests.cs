using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // The map remains the editor's navigation surface. These groups exercise
    // the real page, not a separate preview or a second model of the flow.
    internal static partial class RegressionTests
    {
        private static void RegisterFlowWorkspaceTests()
        {
            Run("3.5.10 workspace: recolher mantém seleção, editor e arquivos; clicar não reabre", TestWorkspaceDetails3510);
            Run("3.5.10/3.5.16 workspace: □ amplia a janela e volta sem mudar o painel nem executar", TestWorkspaceExpanded3510);
            Run("3.5.10 workspace: layout preserva vista exibida automática e manual", TestWorkspaceViewport3510);
            Run("3.5.10 workspace: edição existente, controles e foco seguem preservados", TestWorkspaceEditor3510);
            Run("3.5.10 workspace: controles além do recorte chegam à vista pelo teclado", TestWorkspaceScroll3510);
            Run("3.5.10 workspace: mesmo fluxo conserva contexto, outro não herda o painel recolhido", TestWorkspaceNavigation3510);
            Run("3.5.10/3.5.15 workspace: fluxo ilegível não prende o usuário na janela ampliada", TestWorkspaceBroken3510);
            Run("3.5.10 workspace: Mostrar no mapa encontra a reação mesmo longe da vista", TestWorkspaceCulprit3510);
            Run("3.5.10/3.5.15 workspace: Ajustes, Exportar e Lixeira são explícitos sem rodar ao abrir", TestWorkspaceOptions3510);
            Run("3.5.10 workspace: detalhes rolam sem esconder mapa a 100%, 125% e 150%", TestWorkspaceLayout3510);
            Run("3.5.10 workspace: fotos dos estados reais, só com MT_FOTOS3510", TestWorkspacePhotos3510);
        }

        // Export/trash follow the real visible UI. "put" exists only for old
        // persisted-slot compatibility tests; it is deliberately not an action
        // exposed by the independent flow workspace anymore.
        private static void ClickFlowOptionWorkspace(FlowsPage page, string name)
        {
            if (name == "put")
            {
                Assert(typeof(FlowsPage).GetField("_flowOptions", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) == null, "a compatibilidade voltou ao menu visível");
                CallHidden(page, "DoUse");
            }
            else
            {
                Assert(name == "export" || name == "trash", "ação desconhecida do workspace: " + name);
                Assert(OwnVisibleState(PageField<IconButton>(page, "_flowMore")), "o ⋯ do fluxo sumiu");
                CallHidden(page, "OpenFlowMenu"); PumpFor(20);
                ChooseInMenu3515(page.MenuShown, name, "o ⋯ do fluxo");
            }
            PumpFor(20);
        }

        private sealed class WorkspaceFiles3510
        {
            private readonly Dictionary<string, string> _bytes = new Dictionary<string, string>();
            private readonly Dictionary<string, DateTime> _writes = new Dictionary<string, DateTime>();
            public WorkspaceFiles3510()
            {
                foreach (var folder in new[] { FlowLibrary.Dir, MacroLibrary.Dir })
                {
                    if (!Directory.Exists(folder)) continue;
                    foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                    {
                        _bytes[file] = Convert.ToBase64String(File.ReadAllBytes(file));
                        _writes[file] = File.GetLastWriteTimeUtc(file);
                    }
                }
            }
            public void Unchanged(string why)
            {
                var after = new WorkspaceFiles3510();
                Equal(_bytes.Count, after._bytes.Count, why + ": criou ou removeu arquivo da biblioteca");
                foreach (var file in _bytes.Keys)
                {
                    Assert(after._bytes.ContainsKey(file), why + ": removeu " + file);
                    Equal(_bytes[file], after._bytes[file], why + ": alterou os dados de " + file);
                    Equal(_writes[file], after._writes[file], why + ": gravou de novo " + file);
                }
            }
        }

        private static void WithWorkspace3510(Action<MainForm, FlowsPage, Flow, string> check)
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try { WithFlowsPage35(delegate(MainForm form, FlowsPage page) { check(form, page, flow, path); }); }
            finally
            {
                FreshFlows(); FreshRecordingsDir(); DeleteMacros("Enel-Portal", "Luta do boss"); ResetFormState();
            }
        }

        private static void WorkspaceSelectReaction3510(FlowsPage page, string id)
        {
            var map = page.MapControl;
            map.Fit(); map.Refresh();
            int index = map.Rows.FindIndex(r => r.Id == id);
            Assert(index >= 0, "a reação do ensaio não está no mapa");
            // (3.6: a narrow map is one column, longer than its view.)
            if (!map.ClientRectangle.Contains(map.CenterOfRow(index))) map.FocusOnReaction(id, 1.0);
            Assert(map.ClientRectangle.Contains(map.CenterOfRow(index)), "a reação a clicar está fora da vista do mapa");
            ClickMap(map, map.CenterOfRow(index)); PumpFor(20);
            Equal(id, PageField<string>(page, "_selectReaction"), "o mapa não selecionou a reação clicada");
        }

        // The same for a stage ("" the first one).
        private static void WorkspaceSelectBox3510(FlowsPage page, string nodeId)
        {
            var map = page.MapControl;
            map.Fit(); map.Refresh();
            Func<Point> at = delegate { return nodeId.Length == 0 ? map.CenterOfMain : map.CenterOfNode(nodeId); };
            if (!map.ClientRectangle.Contains(at())) map.FocusOn(nodeId, 1.0);
            Assert(map.ClientRectangle.Contains(at()), "a etapa a clicar está fora da vista do mapa");
            ClickMap(map, at()); PumpFor(20);
            Assert(nodeId.Length == 0 ? map.MainSelected : map.SelectedNode == nodeId, "o mapa não selecionou a etapa clicada");
        }

        private static void TestWorkspaceDetails3510()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var map = page.MapControl;
                var card = PageField<ReactionCard>(page, "_card");
                var body = PageField<ScrollHost>(page, "_detailBody");
                var toggle = PageField<IconButton>(page, "_detailsToggle");
                Assert(PageField<bool>(page, "_detailsOpen") && body.Visible && card.Visible,
                       "o fluxo não abriu com detalhes disponíveis: aberto=" + PageField<bool>(page, "_detailsOpen") +
                       ", ajustes=" + SettingsShown36(page) + ", corpo=" + body.Visible + ", reação=" + card.Visible +
                       ", nó=" + PageField<NodeCard>(page, "_nodeCard").Visible + ", escolhido=" + PageField<string>(page, "_selectReaction") +
                       ", painel=" + PageField<Card>(page, "_pane").Visible + ", painelOwn=" + OwnVisibleState(PageField<Card>(page, "_pane")) +
                       ", corpoOwn=" + OwnVisibleState(body) + ", cartaoOwn=" + OwnVisibleState(card) + ", página=" + page.Visible);
                var before = new WorkspaceFiles3510();
                string selected = PageField<string>(page, "_selectReaction");
                ClickControl(toggle); PumpFor(20);
                Assert(!PageField<bool>(page, "_detailsOpen") && !body.Visible && !card.Visible, "recolher deixou os detalhes na frente do mapa");
                Assert(toggle.Visible && toggle.Parent == map && toggle.Caption == "Detalhes", "recolher não deixou acesso à edição no mapa");
                StringContains(toggle.AccessibleName, flow.FindReaction(selected).Name, "o Detalhes recolhido não diz o que ele mostra");
                Equal(selected, PageField<string>(page, "_selectReaction"), "recolher perdeu a seleção");
                Equal(0, map.CoveredBelow, "o mapa ainda reservava uma gaveta sobreposta");
                WorkspaceSelectReaction3510(page, flow.Reactions[1].Id);
                Assert(!PageField<bool>(page, "_detailsOpen") && !body.Visible, "clicar reabriu os detalhes que o usuário recolheu");
                StringContains(toggle.AccessibleName, flow.Reactions[1].Name, "o Detalhes recolhido não seguiu a seleção");
                Assert(!string.IsNullOrEmpty(PageField<string>(page, "_detailSummary")), "o painel recolhido perdeu o contexto do item");
                ClickControl(toggle); PumpFor(20);
                Assert(body.Visible && card.Visible, "Mostrar detalhes não abriu o editor único completo");
                Assert(ReferenceEquals(card, PageField<ReactionCard>(page, "_card")), "recolher refez o editor da reação");
                StringContains(PaneTitle3515(card), flow.Reactions[1].Name, "o editor reaberto é de outra reação");
                before.Unchanged("recolher, selecionar e mostrar detalhes");
            });
        }

        private static void TestWorkspaceExpanded3510()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var host = (IPageHost)form;
                var expand = Maximize3517(form);   // 3.6: □ on the title bar (the map lost its own ⤢)
                var toggle = PageField<IconButton>(page, "_detailsToggle");
                var body = PageField<ScrollHost>(page, "_detailBody");
                var before = new WorkspaceFiles3510();
                var area = Screen.FromControl(form).WorkingArea;
                try
                {
                    foreach (bool open in new[] { true, false })
                    {
                        if (PageField<bool>(page, "_detailsOpen") != open) ClickControl(toggle);
                        int normalWidth = page.MapControl.Width;
                        ClickControl(expand); PumpFor(40);
                        Assert(host.FlowsWide && form.Bounds == area, "□ não ampliou a janela à área de trabalho: " + form.Bounds);
                        Equal("Restaurar o tamanho", expand.AccessibleName, "□ não deixou explícita a volta");
                        Equal(open, PageField<bool>(page, "_detailsOpen"), "ampliar a janela mudou o painel");
                        Assert(page.MapControl.Width > normalWidth, "ampliar a janela não deu mais espaço ao mapa");
                        WorkspaceSelectReaction3510(page, flow.Reactions[1].Id);
                        Assert(host.FlowsWide && PageField<bool>(page, "_detailsOpen") == open, "selecionar no mapa saiu da janela ampliada (ou mudou o painel)");
                        ClickControl(expand); PumpFor(40);
                        Assert(!host.FlowsWide && form.Width < area.Width, "voltar não devolveu o tamanho da janela");
                        Equal("Maximizar", expand.AccessibleName, "de volta, □ não voltou a oferecer ampliar");
                        Equal(open, PageField<bool>(page, "_detailsOpen"), "voltar mudou o painel");
                        Equal(open, body.Visible, "voltar não manteve a presença dos detalhes");
                        Equal(flow.Reactions[1].Id, PageField<string>(page, "_selectReaction"), "voltar perdeu a seleção feita na janela ampliada");
                    }
                }
                finally { if (host.FlowsWide) host.SetFlowsWide(false); }
                before.Unchanged("ampliar, selecionar e voltar");
                var slot = Slot(form, 0);
                Assert(!(bool)slot.GetType().GetField("Running").GetValue(slot), "uma mudança de layout executou o fluxo");
                Assert(!SlotHasFlow(slot), "uma mudança de layout colocou o fluxo na vaga");
            });
        }
        private static void TestWorkspaceViewport3510()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var map = page.MapControl;
                var toggle = PageField<IconButton>(page, "_detailsToggle");
                var expand = Maximize3517(form);
                try
                {
                    // 3.6: a narrow map is another drawing, one column: a point of
                    // one is nowhere in the other, which opens on its own view.
                    Assert(map.Overview && map.OneColumn && PageField<bool>(page, "_detailsOpen"), "a prova precisa começar no mapa estreito, ao lado do painel");
                    SetMapView353(map, 0.73, -215.5, 86.25);
                    ClickControl(toggle); PumpFor(20);
                    Assert(!map.OneColumn && !map.OwnView, "o mapa largo herdou um ponto do desenho de uma coluna");
                    ClickControl(toggle); PumpFor(20);
                    Assert(map.OneColumn && !map.OwnView, "o mapa estreito herdou um ponto do desenho largo");
                    // In the same drawing the view stays: here, with the window enlarged
                    // or the panel folded.
                    ClickControl(expand); PumpFor(40);
                    Assert(((IPageHost)form).FlowsWide && !map.OneColumn, "a prova não ampliou o mapa");
                    foreach (bool manual in new[] { false, true })
                    {
                        map.Fit(); map.Refresh();
                        if (manual) SetMapView353(map, 0.73, -215.5, 86.25);
                        var before = DisplayedMapViewport3510(map);
                        string chosen = PageField<string>(page, "_selectReaction"), kind = manual ? " (manual)" : " (Ajustar)";
                        for (int i = 0; i < 4; i++)
                        {
                            ClickControl(toggle); PumpFor(20);
                            SameMapViewport3510(before, map, "recolher detalhes na janela ampliada" + kind);
                            ClickControl(expand); PumpFor(20);
                            SameMapViewport3510(before, map, "voltar a janela com o painel recolhido" + kind);
                            ClickControl(expand); PumpFor(20);
                            SameMapViewport3510(before, map, "ampliar a janela com o painel recolhido" + kind);
                            ClickControl(toggle); PumpFor(20);
                            SameMapViewport3510(before, map, "mostrar detalhes na janela ampliada" + kind);
                        }
                        Equal(chosen, PageField<string>(page, "_selectReaction"), "o layout trocou a reação");
                    }
                    ClickControl(expand); PumpFor(40);
                    // The map of before, lying down, is one drawing at any width.
                    MapComplete3515(page);
                    foreach (bool manual in new[] { false, true })
                    {
                        map.Fit(); map.Refresh();
                        if (manual) SetMapView353(map, 0.73, -215.5, 86.25);
                        var before = DisplayedMapViewport3510(map);
                        string chosen = PageField<string>(page, "_selectReaction");
                        for (int i = 0; i < 4; i++)
                        {
                            ClickControl(toggle); PumpFor(20);
                            SameMapViewport3510(before, map, "alternar detalhes no mapa antigo (" + (manual ? "manual" : "Ajustar") + ")");
                            ClickControl(expand); PumpFor(20);
                            SameMapViewport3510(before, map, "ampliar no mapa antigo");
                            ClickControl(expand); PumpFor(20);
                            SameMapViewport3510(before, map, "voltar no mapa antigo");
                        }
                        Equal(chosen, PageField<string>(page, "_selectReaction"), "o layout trocou a reação");
                    }
                }
                finally { ((IPageHost)form).SetFlowsWide(false); }
            });
        }

        private static void TestWorkspaceEditor3510()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                WorkspaceSelectBox3510(page, "");
                var card = PageField<NodeCard>(page, "_nodeCard");
                Assert(card.Visible && card.ForMain, "a etapa 1 não abriu no editor");
                var wait = card.WaitControl;
                wait.Value = 2600; PumpFor(20);
                Equal(2600, Flow.Load(path).MainArriveMs, "a edição da espera deixou de salvar como antes");
                var before = new WorkspaceFiles3510();
                var toggle = PageField<IconButton>(page, "_detailsToggle");
                ClickControl(toggle); ClickControl(toggle); PumpFor(20);
                Assert(ReferenceEquals(card, PageField<NodeCard>(page, "_nodeCard")) && ReferenceEquals(wait, card.WaitControl), "recolher recriou o cartão ou o campo editado");
                Equal(2600, wait.Value, "reabrir perdeu o valor editado");
                before.Unchanged("recolher depois de editar o principal");
                // Normal blur keeps a valid value. Collapsing must not refill
                // an old snapshot over that commit, or address another macro.
                wait.Focus(); Key(wait, Keys.F2, false);
                var edit = PageField<TextBox>(wait, "_edit");
                Assert(edit.Visible, "F2 não começou a edição do campo existente");
                edit.Text = "3,7";
                ClickControl(toggle); PumpFor(30);
                Equal(3700, Flow.Load(path).MainArriveMs, "recolher perdeu o número digitado antes do foco sair");
                ClickControl(toggle); PumpFor(20);
                Equal(3700, wait.Value, "Mostrar detalhes sobrescreveu a edição confirmada ao recolher");
                StringContains(card.WaitHint, "Conta quando o fluxo volta para cá", "a espera perdeu o contexto de quando se aplica");
            });
        }

        private static void TestWorkspaceNavigation3510()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var before = new WorkspaceFiles3510();
                WorkspaceSelectReaction3510(page, flow.Reactions[1].Id);
                ClickControl(PageField<IconButton>(page, "_detailsToggle"));
                var selected = PageField<string>(page, "_selectReaction");
                var view = DisplayedMapViewport3510(page.MapControl);
                GoTo(form, "controle"); GoTo(form, "fluxos"); PumpFor(20);
                Assert(!PageField<bool>(page, "_detailsOpen"), "voltar ao mesmo fluxo reabriu os detalhes");
                Equal(selected, PageField<string>(page, "_selectReaction"), "voltar ao mesmo fluxo perdeu o item selecionado");
                SameMapViewport3510(view, page.MapControl, "voltar à página do mesmo fluxo");
                before.Unchanged("sair e voltar ao mesmo fluxo");
                ClickControl(Maximize3517(form)); PumpFor(30);
                GoTo(form, "controle"); GoTo(form, "fluxos"); PumpFor(30);
                Assert(((IPageHost)form).FlowsWide && form.Bounds == Screen.FromControl(form).WorkingArea, "voltar ao mesmo fluxo perdeu a janela ampliada");
                ClickControl(Maximize3517(form)); PumpFor(30);
                // The recovery limit belongs to the flow's settings. Showing them
                // and returning to this flow must preserve the map view, what the
                // panel shows and the existing limit, without rewriting it.
                var guarded = Flow.Load(path);
                guarded.Reactions.Add(new Reaction { Name = "Limite do ensaio", Act = "none", Then = "switch",
                    StallAfterMinutes = 10, Next = new FlowNode { Kind = "watch" } });
                FlowLibrary.SaveOver(guarded, path);
                page.ShowAgain(path, null); PumpFor(20);
                Assert(PageField<Flow>(page, "_flow").ActiveGuardUsed, "a prova precisa do limite de recuperação ativo");
                if (!PageField<bool>(page, "_detailsOpen")) ClickControl(PageField<IconButton>(page, "_detailsToggle"));
                ShowPaneTab3515(page, 0);
                Assert(SettingsShown36(page) && PageField<ScrollHost>(page, "_runBody").Visible,
                       "os Ajustes do fluxo não abriram");
                Assert(PageField<Control>(page, "_recoveries").Visible, "os Ajustes perderam o limite de recuperação ativo");
                view = DisplayedMapViewport3510(page.MapControl);
                var guardedBefore = new WorkspaceFiles3510();
                GoTo(form, "controle"); GoTo(form, "fluxos"); PumpFor(20);
                Assert(SettingsShown36(page) && PageField<ScrollHost>(page, "_runBody").Visible,
                       "voltar perdeu os Ajustes do fluxo");
                SameMapViewport3510(view, page.MapControl, "voltar com os Ajustes abertos");
                guardedBefore.Unchanged("sair e voltar com os Ajustes abertos");
                ClickControl(PageField<IconButton>(page, "_detailsToggle"));
                string other = FlowLibrary.Save(BossFlow35(), "Outro fluxo do ensaio");
                page.OpenOn(other, null, false);
                GoTo(form, "controle"); GoTo(form, "fluxos"); PumpFor(20);
                Equal(other, PageField<string>(page, "_flowPath"), "não entrou no outro fluxo");
                Assert(PageField<bool>(page, "_detailsOpen"), "outro fluxo herdou o painel recolhido do anterior");
                Assert(!page.MapControl.OwnView, "outro fluxo herdou o zoom e a posição do anterior");
            });
        }

        private static void TestWorkspaceScroll3510()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                page.Height = Math.Min(page.LogicalToDeviceUnits(400), page.Parent.ClientSize.Height);
                WorkspaceSelectReaction3510(page, flow.Reactions[1].Id); page.Relayout();
                var body = PageField<ScrollHost>(page, "_detailBody");
                var card = PageField<ReactionCard>(page, "_card");
                Assert(body.MaxOffset > 0, "a prova precisa de detalhes mais altos que a janela disponível");
                var before = new WorkspaceFiles3510();
                foreach (Control button in new Control[] { card.AdvancedButton, card.ToControl })
                {
                    string field = button.AccessibleName;
                    body.Offset = 0;
                    Assert(button.Visible && button.Enabled, "o editor não oferece " + field);
                    Assert(body.Content.Top + card.Top + button.Bottom > body.Height, "a prova precisa de um botão fora da vista: " + field);
                    Assert(button.Focus(), "o teclado não conseguiu alcançar " + field);
                    PumpFor(20);
                    int top = body.Content.Top + card.Top + button.Top;
                    Assert(top >= 0 && top + button.Height <= body.Height, "o teclado ficou num botão cortado pelo painel: " + field);
                    Assert(body.Offset > 0, "focar um botão fora da vista não rolou os detalhes");
                }
                // 3.6: the reaction's ⋯ is in the panel's heading: scrolled or not, it is there.
                var more = PageField<IconButton>(page, "_paneMore");
                Assert(more.Visible && more.Enabled && more.Bottom <= body.Top && PageField<Card>(page, "_pane").ClientRectangle.Contains(more.Bounds),
                       "o ⋯ da reação rolou com os detalhes");
                int offsetBefore = body.Offset;
                ClickControl(PageField<IconButton>(page, "_detailsToggle")); PumpFor(20);
                Assert(FocusedNow() == PageField<IconButton>(page, "_detailsToggle"), "recolher deixou o teclado preso no editor escondido");
                ClickControl(PageField<IconButton>(page, "_detailsToggle")); PumpFor(20);
                Equal(offsetBefore, body.Offset, "reabrir o mesmo item perdeu a posição dos detalhes");
                WorkspaceSelectReaction3510(page, flow.Reactions[2].Id);
                Equal(0, body.Offset, "outra reação abriu no meio dos detalhes herdados do item anterior");
                WorkspaceSelectBox3510(page, "");
                Equal(0, body.Offset, "a etapa 1 herdou a posição de rolagem da reação");
                before.Unchanged("rolar os detalhes e recolher pelo teclado");
            });
        }

        private static void TestWorkspaceBroken3510()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var host = (IPageHost)form;
                try
                {
                    ClickControl(Maximize3517(form)); PumpFor(30);
                    Assert(host.FlowsWide, "a prova precisa partir da janela ampliada");
                    File.WriteAllText(path, "{ isto nao e um fluxo json valido }");
                    var before = new WorkspaceFiles3510();
                    GoTo(form, "controle"); GoTo(form, "fluxos"); PumpFor(30);
                    Assert(OwnVisibleState(PageField<Control>(page, "_title")) && OwnVisibleState(PageField<Control>(page, "_new")) && OwnVisibleState(PageField<Control>(page, "_flowMore")),
                           "um fluxo ilegível escondeu o seletor, o novo ou o ⋯");
                    Assert(!page.RunButton.Enabled && !page.MapControl.Visible, "um fluxo ilegível ficou pronto para rodar");
                    CallHidden(page, "OpenFlowMenu"); PumpFor(20);
                    string menu = MenuText3515(page.MenuShown);
                    Assert(menu.Contains("export=Exportar…(off)") && menu.Contains("trash=Mandar para a Lixeira…") && !menu.Contains("trash=Mandar para a Lixeira…(off)"),
                           "um fluxo ilegível ofereceu exportação ou perdeu a saída segura: " + menu);
                    page.MenuShown.Close();
                    // 3.6: the way back is the title bar's, whatever the page shows.
                    Assert(OwnVisibleState(Maximize3517(form)) && Maximize3517(form).AccessibleName == "Restaurar o tamanho", "um fluxo ilegível escondeu a volta da janela");
                    ClickControl(Maximize3517(form)); PumpFor(30);
                    Assert(!host.FlowsWide && form.Width < Screen.FromControl(form).WorkingArea.Width, "um fluxo ilegível prendeu a janela ampliada");
                    Answering("Cancelar", delegate { ClickFlowOptionWorkspace(page, "trash"); });
                    before.Unchanged("abrir um fluxo ilegível e cancelar a Lixeira");
                }
                finally { if (host.FlowsWide) host.SetFlowsWide(false); }
            });
        }
        private static void TestWorkspaceCulprit3510()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var map = page.MapControl;
                string target = flow.Reactions[1].Next.Reactions[0].Id;
                page.Refused("Reação com problema", "A reação não está pronta para rodar.", target);
                ClickControl(PageField<IconButton>(page, "_detailsToggle"));
                ClickControl(Maximize3517(form)); PumpFor(30);
                SetMapView353(map, 1.0, -10000, -8000);
                int index = map.Rows.FindIndex(r => r.Id == target);
                Assert(index >= 0 && !map.ClientRectangle.IntersectsWith(Rectangle.Round(map.RowOnScreen(index))), "a sonda precisa de uma reação fora da vista");
                var before = new WorkspaceFiles3510();
                Assert(page.CulpritShown, "a recusa não ofereceu Mostrar no mapa");
                ClickControl(page.StateLine.Way); PumpFor(20);
                Assert(PageField<bool>(page, "_detailsOpen"), "Mostrar no mapa não abriu o editor da reação recusada");
                Equal(target, PageField<string>(page, "_selectReaction"), "Mostrar no mapa selecionou outra reação");
                var seen = map.RowOnScreen(index);
                // (Clear of the buttons at the map's foot too.)
                Assert(seen.Left >= 0 && seen.Right <= map.Width && seen.Top >= 0 && seen.Bottom <= map.Height - map.LogicalToDeviceUnits(FlowMap.FootRoom), "Mostrar no mapa não trouxe a reação recusada para a vista: " + seen);
                Assert(PageField<ReactionCard>(page, "_card").Visible, "Mostrar no mapa perdeu o editor da reação");
                before.Unchanged("encontrar no mapa a reação de uma recusa");
                ((IPageHost)form).SetFlowsWide(false);
            });
        }

        private static void TestWorkspaceOptions3510()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var before = new WorkspaceFiles3510();
                CallHidden(page, "OpenFlowMenu"); PumpFor(20);
                string menu = MenuText3515(page.MenuShown);
                Assert(menu.Contains("export=Exportar…") && menu.Contains("trash=Mandar para a Lixeira…") && !menu.Contains("(off)"), "o ⋯ bloqueou ações de um fluxo válido: " + menu);
                ToolStripItem trashItem = page.MenuShown.Items["trash"];
                Assert(trashItem != null && ((AppMenu.Look)trashItem.Tag).Danger, "a Lixeira não ficou marcada como destrutiva");
                page.MenuShown.Close();
                ShowPaneTab3515(page, 0);
                Assert(SettingsShown36(page) && PageField<ScrollHost>(page, "_runBody").Visible,
                       "os Ajustes não mostraram a configuração do fluxo");
                bool exportOpened = false;
                FlowsPage.ExportPathForTests = delegate { exportOpened = true; return null; };
                try { ClickFlowOptionWorkspace(page, "export"); }
                finally { FlowsPage.ExportPathForTests = null; }
                Assert(exportOpened, "Exportar no ⋯ não acionou a exportação real");
                Answering("Cancelar", delegate { ClickFlowOptionWorkspace(page, "trash"); });
                before.Unchanged("Ajustes e cancelar Exportar/Lixeira");
                Assert(!SlotHasFlow(Slot(form, 0)), "abrir os Ajustes ou cancelar uma ação usou o fluxo na vaga");
                // Keep the old persisted-slot route covered, without exposing
                // it as a visible workspace option.
                ClickFlowOptionWorkspace(page, "put");
                var slot = Slot(form, 0);
                Assert(SlotHasFlow(slot), "Só pôr na vaga não colocou o fluxo na vaga");
                Assert(!(bool)slot.GetType().GetField("Running").GetValue(slot), "Só pôr na vaga executou o fluxo");
                Equal(path, (string)slot.GetType().GetField("FlowPath").GetValue(slot), "Só pôr na vaga colocou outro fluxo");
            });
        }
        private static void TestWorkspaceLayout3510()
        {
            foreach (var scale in new[] { 1f, 1.25f, 1.5f })
                AtDpi(96.0 * scale, delegate
                {
                    Draw.TextScale = scale;
                    try
                    {
                        WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
                        {
                            // The short view must remain inside the actual
                            // shell: Windows may cap a 150% window's height.
                            Draw.TextScale = scale;
                            page.Height = Math.Min(page.LogicalToDeviceUnits(510), page.Parent.ClientSize.Height);
                            CallHidden(page, "Tell", "Uma mensagem comprida que precisa continuar visível quando os detalhes estão abertos, sem empurrar o mapa para fora da página.");
                            foreach (var selection in new[] { "reaction", "main", "node" })
                            {
                                if (selection == "reaction") WorkspaceSelectReaction3510(page, flow.Reactions[1].Id);
                                else WorkspaceSelectBox3510(page, selection == "main" ? "" : flow.Reactions[1].Next.Id);
                                page.Relayout();
                                var body = PageField<ScrollHost>(page, "_detailBody");
                                Assert(page.MapControl.Height >= page.LogicalToDeviceUnits(150), "a " + scale * 100 + "%, o editor espremia o mapa");
                                var pane = PageField<Card>(page, "_pane");
                                Assert(pane.Visible && body.Parent == pane && pane.ClientRectangle.Contains(body.Bounds), "os detalhes saíram do painel");
                                Assert(!pane.Bounds.IntersectsWith(page.MapControl.Bounds), "o painel de detalhes cobriu o mapa");
                                if (PageField<bool>(page, "_paneBottom"))
                                    Assert(pane.Top >= page.MapControl.Bottom, "na tela estreita, o painel não ficou abaixo do mapa");
                                else Assert(pane.Left >= page.MapControl.Right, "na tela larga, o painel não ficou ao lado do mapa");
                                Equal(0, page.MaxOffset, "a página do mapa ganhou rolagem externa");
                                CheckPage35(form, page, "workspace " + selection + " a " + scale * 100 + "%");
                                long mapOpenArea = (long)page.MapControl.Width * page.MapControl.Height;
                                ClickControl(PageField<IconButton>(page, "_detailsToggle")); PumpFor(20);
                                Assert((long)page.MapControl.Width * page.MapControl.Height > mapOpenArea, "recolher não abriu espaço para o mapa");
                                CheckPage35(form, page, "workspace recolhido a " + scale * 100 + "%");
                                ClickControl(PageField<IconButton>(page, "_detailsToggle"));
                            }
                        });
                    }
                    finally { Draw.TextScale = 1f; }
                });
        }

        private static void TestWorkspacePhotos3510()
        {
            string output = Environment.GetEnvironmentVariable("MT_FOTOS3510");
            if (string.IsNullOrEmpty(output)) return;
            Directory.CreateDirectory(output);
            foreach (var scale in new[] { 1f, 1.25f, 1.5f })
                AtDpi(96.0 * scale, delegate
                {
                    Draw.TextScale = scale;
                    try
                    {
                        ResetFormState();
                        Flow flow;
                        string path = PortalFlowPath358(out flow, true);
                        try { WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                        {
                            Equal(path, PageField<string>(page, "_flowPath"), "a foto não abriu o fluxo com portais do ensaio");
                            Draw.TextScale = scale;
                            Action<string> shot = delegate(string name)
                            {
                                page.Relayout(); PumpFor(30);
                                using (var bitmap = new Bitmap(form.Width, form.Height))
                                {
                                    form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
                                    bitmap.Save(Path.Combine(output, ((int)(scale * 100)) + "-" + name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                                }
                            };
                            shot("reacao-aberta");
                            var details = PageField<ScrollHost>(page, "_detailBody");
                            details.Offset = details.MaxOffset; shot("reacao-rodape"); details.Offset = 0;
                            ClickControl(PageField<IconButton>(page, "_detailsToggle")); shot("detalhes-recolhidos");
                            ClickControl(Maximize3517(form)); shot("janela-ampliada");
                            ClickControl(Maximize3517(form));
                            ClickControl(PageField<IconButton>(page, "_detailsToggle"));
                            WorkspaceSelectBox3510(page, ""); shot("etapa-1-aberta");
                            WorkspaceSelectBox3510(page, flow.Reactions[0].Next.Id); shot("ramificacao-aberta");
                            ShowPaneTab3515(page, 0); shot("ajustes");
                        }); }
                        finally { FreshFlows(); FreshRecordingsDir(); DeletePortalMacros358(); ResetFormState(); }
                    }
                    finally { Draw.TextScale = 1f; }
                });
        }
    }
}
