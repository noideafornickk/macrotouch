using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterFlowSelection3514Tests()
        {
            Run("3.5.14 seleção: Ajustes seguidos de reação mostram os detalhes dela", TestFlowReactionTab3514);
            Run("3.5.14 seleção: Ajustes seguidos do início ou ramificação mostram o macro", TestFlowMacroTab3514);
            Run("3.5.14 seleção: selecionar o mesmo item também sai dos Ajustes", TestFlowSameItemTab3514);
            Run("3.5.14/3.5.15 seleção: recolhido e janela ampliada permanecem assim ao selecionar", TestFlowFoldedTab3514);
            Run("3.5.14 seleção: recusar troca preserva painel e rascunho; descartar permite", TestFlowDraftTab3514);
            Run("3.5.14/3.5.15 seleção: Ajustes cabem sem cortar nem executar a 100 125 150", TestFlowConfigureLayout3514);
            Run("3.5.14 seleção: fotos do painel real, só com MT_FOTOS3514", TestFlowSelectionPhotos3514);
        }

        private static void ConfigureFlow3514(FlowsPage page)
        {
            // 3.6: Ajustes, what the panel shows with nothing chosen.
            if (!PageField<bool>(page, "_detailsOpen")) CallHidden(page, "ToggleDetails");
            ShowPaneTab3515(page, 0);
            Assert(SettingsShown36(page), "os Ajustes não apareceram");
        }

        private static void DetailsTab3514(FlowsPage page)
        {
            Assert(!SettingsShown36(page), "a seleção ficou nos Ajustes do fluxo");
        }

        private static void TestFlowReactionTab3514()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var files = new WorkspaceFiles3510();
                // 3.6: on the map of now and on the one of before, lying down.
                foreach (bool classic in new[] { false, true })
                {
                    if (classic) MapComplete3515(page);
                    ConfigureFlow3514(page);
                    page.MapControl.Fit(); page.MapControl.Refresh();
                    var view = DisplayedMapViewport3510(page.MapControl);
                    WorkspaceSelectReaction3510(page, flow.Reactions[1].Id);
                    DetailsTab3514(page);
                    var card = PageField<ReactionCard>(page, "_card");
                    Assert(card.Visible && PageField<ScrollHost>(page, "_detailBody").Visible, "a reação selecionada não apareceu");
                    StringContains(PaneTitle3515(card), flow.Reactions[1].Name, "mostrou detalhes de outra reação");
                    SameMapViewport3510(view, page.MapControl, "selecionar depois dos Ajustes" + (classic ? ", no mapa antigo" : ""));
                    Assert(!((IPageHost)form).FlowIsRunning(path), "navegação iniciou o fluxo");
                }
                files.Unchanged("Ajustes e selecionar reação");
            });
        }

        private static void TestFlowMacroTab3514()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var files = new WorkspaceFiles3510();
                var map = page.MapControl;
                ConfigureFlow3514(page); map.Fit(); map.Refresh();
                ClickMap(map, map.CenterOfMain); PumpFor(20);
                DetailsTab3514(page);
                var card = PageField<NodeCard>(page, "_nodeCard");
                Assert(card.Visible && card.ForMain, "clique no início não mostrou seu macro");
                ConfigureFlow3514(page); map.Fit(); map.Refresh();
                ClickMap(map, map.CenterOfNode(flow.Reactions[1].Next.Id)); PumpFor(20);
                DetailsTab3514(page);
                Equal(flow.Reactions[1].Next.Id, PageField<string>(page, "_selectNode"), "selecionou outra ramificação");
                Assert(card.Visible && !card.ForMain, "clique na ramificação não mostrou seu macro");
                files.Unchanged("Ajustes e selecionar os macros");
            });
        }

        private static void TestFlowSameItemTab3514()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var files = new WorkspaceFiles3510();
                WorkspaceSelectReaction3510(page, flow.Reactions[1].Id);
                ConfigureFlow3514(page);
                WorkspaceSelectReaction3510(page, flow.Reactions[1].Id);
                DetailsTab3514(page);
                ConfigureFlow3514(page);
                var map = page.MapControl; map.Fit(); map.Refresh();
                ClickMap(map, map.CenterOfMain);
                ConfigureFlow3514(page); map.Fit(); map.Refresh();
                ClickMap(map, map.CenterOfMain); DetailsTab3514(page);
                files.Unchanged("selecionar novamente o mesmo item");
            });
        }

        private static void TestFlowFoldedTab3514()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var files = new WorkspaceFiles3510();
                ConfigureFlow3514(page);
                ClickControl(PageField<IconButton>(page, "_detailsToggle"));
                WorkspaceSelectReaction3510(page, flow.Reactions[1].Id);
                DetailsTab3514(page);
                Assert(!PageField<bool>(page, "_detailsOpen") && !PageField<Card>(page, "_pane").Visible,
                       "selecionar reabriu o painel recolhido");
                ClickControl(PageField<IconButton>(page, "_detailsToggle")); PumpFor(20);
                Assert(PageField<ReactionCard>(page, "_card").Visible, "reabrir não mostrou a seleção preparada");
                // □ on the title bar widens the window (the panel stays as it was).
                ConfigureFlow3514(page);
                try
                {
                    ClickControl(Maximize3517(form)); PumpFor(40);
                    Assert(SettingsShown36(page), "ampliar a janela trocou o que o painel mostra");
                    WorkspaceSelectReaction3510(page, flow.Reactions[2].Id);
                    DetailsTab3514(page);
                    Assert(((IPageHost)form).FlowsWide && PageField<Card>(page, "_pane").Visible, "selecionar saiu da janela ampliada (ou fechou o painel)");
                    Assert(PageField<ReactionCard>(page, "_card").Visible, "a janela ampliada não mostrou o item escolhido");
                }
                finally { ((IPageHost)form).SetFlowsWide(false); PumpFor(40); }
                files.Unchanged("selecionar recolhido e ampliado");
            });
        }

        private static void TestFlowDraftTab3514()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                WorkspaceSelectReaction3510(page, flow.Reactions[1].Id);
                var editor = InspectorEditor3511(page);
                DraftName3511(editor, "Rascunho protegido 3.5.14");
                var files = new WorkspaceFiles3510();
                // 3.6: the settings take the panel's place, with nothing chosen:
                // with a draft in it, that is asked first.
                Assert(Answering("Continuar editando", delegate { CallHidden(page, "ShowSettings"); }) != null, "Ajustes passou por cima do rascunho sem perguntar");
                Equal(flow.Reactions[1].Id, PageField<string>(page, "_selectReaction"), "recusar os Ajustes alterou seleção");
                Assert(!SettingsShown36(page) && editor.Visible && ReferenceEquals(editor, OptionsNow36(page)), "recusar os Ajustes tirou o rascunho do painel");
                // Same item: the live draft stays, without applying or replacing it.
                WorkspaceSelectReaction3510(page, flow.Reactions[1].Id);
                DetailsTab3514(page);
                Assert(editor.Visible && ReferenceEquals(editor, OptionsNow36(page)) && editor.HasChanges, "o mesmo item perdeu rascunho");
                var map = page.MapControl; map.Fit(); map.Refresh();
                int row = map.Rows.FindIndex(r => r.Id == flow.Reactions[2].Id);
                Assert(map.ClientRectangle.Contains(map.CenterOfRow(row)), "a prova precisa da outra reação na vista");
                Assert(Answering("Continuar editando", delegate { ClickMap(map, map.CenterOfRow(row)); }) != null, "trocar de item passou por cima do rascunho sem perguntar");
                Equal(flow.Reactions[1].Id, PageField<string>(page, "_selectReaction"), "recusar troca alterou seleção");
                Assert(!SettingsShown36(page) && editor.Visible && ReferenceEquals(editor, OptionsNow36(page)), "recusar troca descartou editor");
                Equal("Rascunho protegido 3.5.14", editor.NameField.Text, "rascunho foi sobrescrito");
                files.Unchanged("conservar rascunho e recusar troca de item");
                Answering("Descartar", delegate { ClickMap(map, map.CenterOfRow(row)); });
                DetailsTab3514(page);
                Equal(flow.Reactions[2].Id, PageField<string>(page, "_selectReaction"), "descartar não permitiu troca");
                Assert(OptionsNow36(page) == null && PageField<ReactionCard>(page, "_card").Visible,
                       "descartar não mostrou o cartão da nova seleção");
                files.Unchanged("descartar rascunho antes da troca");
            });
        }

        private static void TestFlowConfigureLayout3514()
        {
            foreach (float scale in new[] { 1f, 1.25f, 1.5f })
                AtDpi(96.0 * scale, delegate
                {
                    try
                    {
                        WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
                        {
                            Draw.TextScale = scale;
                            var files = new WorkspaceFiles3510();
                            foreach (int width in new[] { 460, 600, 740, 988 })
                            {
                                page.Size = new Size(page.LogicalToDeviceUnits(width), page.LogicalToDeviceUnits(570));
                                page.Relayout(); PumpFor(20);
                                ConfigureFlow3514(page);
                                CheckLayout(page, "Ajustes " + width + "/" + scale);
                                ShowPaneTab3515(page, 1);
                            }
                            files.Unchanged("layout dos Ajustes");
                        });
                    }
                    finally { Draw.TextScale = 1f; }
                });
        }

        private static void TestFlowSelectionPhotos3514()
        {
            string output = Environment.GetEnvironmentVariable("MT_FOTOS3514");
            if (string.IsNullOrEmpty(output)) return;
            Directory.CreateDirectory(output);
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                Action<string> shot = delegate(string name)
                {
                    page.Relayout(); PumpFor(30);
                    using (var bitmap = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
                        bitmap.Save(Path.Combine(output, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                };
                ConfigureFlow3514(page); shot("ajustes");
                WorkspaceSelectReaction3510(page, flow.Reactions[1].Id); shot("reacao-selecionada");
                InspectorEditor3511(page); shot("reacao-mais-opcoes");
            });
        }
    }
}
