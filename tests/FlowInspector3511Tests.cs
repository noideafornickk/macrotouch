using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterFlowInspector3511Tests()
        {
            Run("3.5.11 painel: rascunho sobrevive a recolher, abas e ampliar sem salvar", TestInspectorDraft3511);
            Run("3.5.11 painel: mudar item ou pagina exige aplicar, descartar ou continuar", TestInspectorLeave3511);
            Run("3.5.11 painel: Aplicar confirma campo digitado e Cancelar conserva original", TestInspectorCommit3511);
            Run("3.5.11 painel: recusa invalidos e alteracao externa sem perder rascunho", TestInspectorRefused3511);
            Run("3.5.11 painel: lateral ou inferior a 100 125 150, nunca cobre forks", TestInspectorLayout3511);
            Run("3.5.11 painel: atalho longo não empurra Ensaiar para fora; alargar restaura", TestInspectorLongKey3511);
            Run("3.5.11 painel: lista cabe no viewport rolável e resize preserva teclado e ações", TestInspectorPickerViewport3511);
        }

        private static ReactionEditor InspectorEditor3511(FlowsPage page)
        {
            CallHidden(page, "DoEditReaction"); PumpFor(20);
            var editor = PageField<ReactionEditor>(page, "_editor");
            Assert(editor != null && editor.Visible, "Avançado não abriu o editor compartilhado no painel");
            Assert(ReferenceEquals(editor.Parent, PageField<Card>(page, "_pane")), "Avançado ainda é uma janela separada");
            Assert(!PageField<ScrollHost>(page, "_detailBody").Visible, "dois editores disputam o mesmo item");
            return editor;
        }
        private static void DraftName3511(ReactionEditor editor, string name)
        {
            var field = PageField<TextField>(editor, "_txtName");
            field.SelectAllAndFocus();
            CallHidden(field, "InsertText", name);
        }
        private static void TestInspectorLongKey3511()
        {
            foreach (float scale in new[] { 1f, 1.25f, 1.5f })
                AtDpi(96.0 * scale, delegate
                {
                    Draw.TextScale = scale;
                    try
                    {
                        WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
                        {
                            // Creating a native Form can restore the real
                            // monitor's text scale. Simulate text after that
                            // boundary, not just the controls' geometry.
                            Draw.TextScale = scale;
                            var host = (IPageHost)form;
                            host.Settings.PlayKey = new Hotkey(Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_ALT, Keys.PrintScreen);
                            string fullKey = host.FlowPlayKeyText;
                            var before = new WorkspaceFiles3510();
                            foreach (int width in new[] { 460, 600, 740, 988 })
                            {
                                page.Size = new Size(page.LogicalToDeviceUnits(width), page.LogicalToDeviceUnits(570));
                                CallHidden(page, "ShowParts"); page.Relayout(); PumpFor(20);
                                var run = PageField<IconButton>(page, "_run");
                                var rehearsal = PageField<IconButton>(page, "_rehearse");
                                // 3.5.15: the header row is the page's (the band is gone).
                                Assert(rehearsal.Left >= 0 && run.Right <= page.ClientSize.Width && !run.Bounds.IntersectsWith(rehearsal.Bounds), "atalho longo cortou ação a " + width + "/" + scale);
                                if (width == 460 && scale == 1f) Equal("", run.Hint, "atalho secundário não cedeu espaço às ações");
                                if (width == 988) Equal(fullKey, run.Hint, "alargar não restaurou o atalho completo");
                                ShowPaneTab3515(page, 0);
                                Assert(PageField<TextLabel>(page, "_runKey").Text.Contains(fullKey), "atalho completo sumiu de Como rodar");
                                ShowPaneTab3515(page, 1);
                                CheckLayout(page, "atalho longo " + width + "/" + scale);
                            }
                            before.Unchanged("atalho longo/resize/Como rodar");
                        });
                    }
                    finally { Draw.TextScale = 1f; }
                });
        }
        private static void TestInspectorPickerViewport3511()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                for (int i = 0; i < 7; i++) FlowLibrary.Save(new Flow { Main = flow.Main }, "Lista do ensaio " + i);
                page.EnterPage();
                // 3.5.15: the header is one row now: shorter than its least height, the page scrolls.
                page.Size = new Size(page.LogicalToDeviceUnits(740), page.LogicalToDeviceUnits(250));
                page.Relayout(); PumpFor(20);
                Assert(page.MaxOffset > 0, "a prova não criou conteúdo maior que a vista real");
                var files = new WorkspaceFiles3510();
                CallHidden(page, "OpenFlowList"); PumpFor(20);
                var picker = PageField<MacroPicker>(page, "_picker");
                Action<string> contained = delegate(string when)
                {
                    Assert(picker.Visible && page.Content.Top + picker.Top >= page.LogicalToDeviceUnits(6) &&
                           page.Content.Top + picker.Bottom <= page.ClientSize.Height - page.LogicalToDeviceUnits(6),
                           when + ": a lista ficou dentro do Content, mas fora do viewport");
                    foreach (string name in new[] { "NewRect", "ManageRect" })
                    {
                        var rect = (Rectangle)typeof(MacroPicker).GetProperty(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(picker, null);
                        Assert(picker.ClientRectangle.Contains(rect), when + ": a lista cortou a ação " + name);
                    }
                };
                contained("abrir na página baixa");
                int shortHeight = picker.Height;
                Assert(PageField<int>(picker, "_rowLimit") < MacroPicker.MaxRows, "o popup cortou altura em vez de reduzir linhas");
                Key(picker, Keys.End, false); Key(picker, Keys.Up, false); Key(picker, Keys.Up, false);
                int cursor = picker.KeyboardCursor;
                Assert(cursor >= 5 && cursor >= picker.FirstVisibleRow && cursor < picker.FirstVisibleRow + PageField<int>(picker, "_rowLimit"), "teclado não revelou uma linha além do recorte curto");
                page.Size = new Size(page.LogicalToDeviceUnits(740), page.LogicalToDeviceUnits(570));
                page.Relayout(); PumpFor(20);
                contained("alargar a vista com lista aberta");
                Equal(MacroPicker.MaxRows, PageField<int>(picker, "_rowLimit"), "mais altura não restaurou as cinco linhas");
                Assert(picker.Height > shortHeight && picker.KeyboardCursor == cursor, "resize perdeu cursor ou tamanho natural");
                page.Size = new Size(page.LogicalToDeviceUnits(740), page.LogicalToDeviceUnits(250));
                page.Relayout(); PumpFor(20);
                contained("reduzir outra vez");
                Equal(cursor, picker.KeyboardCursor, "reduzir outra vez escolheu ou perdeu item");
                Assert(cursor >= picker.FirstVisibleRow && cursor < picker.FirstVisibleRow + PageField<int>(picker, "_rowLimit"), "resize escondeu o cursor do teclado");
                picker.Close();
                files.Unchanged("lista/teclado/resize sem escolher item");
            });
        }
        private static void TestInspectorDraft3511()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var files = new WorkspaceFiles3510();
                var editor = InspectorEditor3511(page);
                DraftName3511(editor, "Rascunho preservado");
                Assert(editor.HasChanges, "editar não marcou o rascunho");
                Assert((bool)InvokeForm(form, "FlowTakesPlayKey", new[] { typeof(int) }, HotkeyManager.IdPlay),
                    "a edição permitiu que a tecla de rodar chegasse ao Controle");
                StringContains(page.MessageText, "durante a edição", "faltou explicar a tecla pausada");
                var view = DisplayedMapViewport3510(page.MapControl);
                ClickControl(PageField<IconButton>(page, "_detailsToggle")); PumpFor(20);
                Assert(!editor.Visible && ReferenceEquals(editor, PageField<ReactionEditor>(page, "_editor")), "recolher descartou ou duplicou o editor");
                ClickControl(PageField<IconButton>(page, "_detailsToggle"));
                var tabs = PageField<TabStrip>(page, "_paneTabs");
                tabs.SelectedIndex = FlowsPage.TabOf(0); PumpFor(20);
                Assert(!editor.Visible && PageField<ScrollHost>(page, "_runBody").Visible, "Como rodar não separou configuração global");
                tabs.SelectedIndex = FlowsPage.TabOf(1); PumpFor(20);
                ClickControl(PageField<IconButton>(page, "_mapExpand"));
                ClickControl(PageField<IconButton>(page, "_mapExpand")); PumpFor(20);
                Equal("Rascunho preservado", editor.Working.Name, "layout perdeu o ajuste");
                SameMapViewport3510(view, page.MapControl, "rascunho e layout");
                files.Unchanged("rascunho/recolher/abas/ampliar");
                ClickControl(PageField<IconButton>(editor, "_cancel")); PumpFor(20);
                Assert(PageField<ReactionEditor>(page, "_editor") == null, "Cancelar não encerrou rascunho");
                files.Unchanged("cancelar rascunho");
            });
        }
        private static void TestInspectorLeave3511()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var editor = InspectorEditor3511(page);
                string chosen = PageField<string>(page, "_selectReaction");
                DraftName3511(editor, "Não aplicado");
                var files = new WorkspaceFiles3510();
                Answering("Continuar editando", delegate { CallHidden(page, "ChooseReaction", flow.Reactions[1].Id); });
                Equal(chosen, PageField<string>(page, "_selectReaction"), "cancelar navegação mudou seleção");
                Assert(ReferenceEquals(editor, PageField<ReactionEditor>(page, "_editor")), "cancelar navegação perdeu editor");
                Answering("Continuar editando", delegate { GoTo(form, "biblioteca"); });
                Assert(page.Visible, "a página saiu com rascunho recusado");
                files.Unchanged("continuar editando");
                Answering("Descartar rascunho", delegate { CallHidden(page, "ChooseReaction", flow.Reactions[1].Id); });
                Equal(flow.Reactions[1].Id, PageField<string>(page, "_selectReaction"), "descartar não permitiu seleção");
                files.Unchanged("descartar rascunho");
                editor = InspectorEditor3511(page);
                DraftName3511(editor, "Aplicado ao sair");
                Answering("Aplicar", delegate { GoTo(form, "biblioteca"); });
                Equal("Aplicado ao sair", Flow.Load(path).FindReaction(flow.Reactions[1].Id).Name, "Aplicar ao sair não gravou");
                Assert(!page.Visible && PageField<ReactionEditor>(page, "_editor") == null, "Aplicar não resolveu saída");
            });
        }
        private static void TestInspectorCommit3511()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                string chosen = PageField<string>(page, "_selectReaction");
                var editor = InspectorEditor3511(page);
                DraftName3511(editor, "Nome aplicado");
                var wait = editor.WaitControl;
                // Type in the real stepper edit, then click Apply. It must flush
                // focus at exactly the save boundary, not depend on Tab first.
                CallHidden(wait, "BeginEdit");
                var input = PageField<TextBox>(wait, "_edit"); input.Text = "2,7";
                ClickControl(PageField<IconButton>(editor, "_ok")); PumpFor(20);
                var disk = Flow.Load(path).FindReaction(chosen);
                Equal("Nome aplicado", disk.Name, "Aplicar perdeu nome");
                Equal(2700, disk.ActDelayMs, "Aplicar perdeu campo ainda digitado");
                Assert(PageField<ReactionEditor>(page, "_editor") == null, "Aplicar não fechou rascunho");
                var files = new WorkspaceFiles3510();
                editor = InspectorEditor3511(page);
                DraftName3511(editor, "Nome descartado");
                ClickControl(PageField<IconButton>(editor, "_cancel"));
                files.Unchanged("Cancelar depois de Apply anterior");
            });
        }
        private static void TestInspectorRefused3511()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                string chosen = PageField<string>(page, "_selectReaction");
                var editor = InspectorEditor3511(page);
                PageField<Stepper>(editor, "_stall").Value = 10; PumpFor(20);
                var files = new WorkspaceFiles3510();
                Answering("Aplicar", delegate { GoTo(form, "biblioteca"); });
                Assert(page.Visible && ReferenceEquals(editor, PageField<ReactionEditor>(page, "_editor")), "Apply inválido deixou página ou descartou");
                Assert(PageField<TextLabel>(editor, "_result").Text.Contains("Para usar Se travar"), "recuperação inválida não explicou recusa");
                files.Unchanged("Apply de recuperação inválida");
                ClickControl(PageField<IconButton>(editor, "_cancel"));
                editor = InspectorEditor3511(page);
                DraftName3511(editor, "Rascunho antigo");
                var changed = Flow.Load(path); changed.FindReaction(chosen).Name = "Editado noutra janela";
                FlowLibrary.SaveOver(changed, path);
                var after = new WorkspaceFiles3510();
                Answering("Aplicar", delegate { GoTo(form, "biblioteca"); });
                Assert(page.Visible && ReferenceEquals(editor, PageField<ReactionEditor>(page, "_editor")), "conflito descartou editor ou saiu");
                StringContains(page.MessageText, "mudou", "conflito não explicou recusa");
                after.Unchanged("Apply com arquivo alterado");
                Equal("Editado noutra janela", Flow.Load(path).FindReaction(chosen).Name, "rascunho sobrescreveu edição externa");
                ClickControl(PageField<IconButton>(editor, "_cancel"));
            });
        }

        private static void TestInspectorLayout3511()
        {
            string output = Environment.GetEnvironmentVariable("MT_FOTOS3511_ROOT");
            if (!string.IsNullOrEmpty(output)) Directory.CreateDirectory(output);
            foreach (float scale in new[] { 1f, 1.25f, 1.5f })
            AtDpi(96.0 * scale, delegate
            {
                Draw.TextScale = scale;
                try
                {
                    WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
                    {
                        Draw.TextScale = scale;
                        foreach (int width in new[] { 460, 600, 740 })
                        {
                            page.Size = new Size(page.LogicalToDeviceUnits(width), page.LogicalToDeviceUnits(570)); page.Relayout(); PumpFor(20);
                            var pane = PageField<Card>(page, "_pane");
                            var map = page.MapControl;
                            Rectangle mapRect = map.Bounds, paneRect = pane.Bounds;
                            Assert(!mapRect.IntersectsWith(paneRect), "painel cobre o mapa a " + width + "/" + scale);
                            Assert(map.Width >= page.LogicalToDeviceUnits(290) && map.Height >= page.LogicalToDeviceUnits(150), "painel espremia forks");
                            Assert(mapRect.Right <= page.Content.Width && paneRect.Right <= page.Content.Width, "painel excedeu largura");
                            CheckLayout(page, "painel " + width + "/" + scale);
                            var editor = InspectorEditor3511(page);
                            foreach (string section in new[] { "_recognitionFold", "_recoveryFold" })
                                if (PageField<Control>(editor, section).Visible) ClickControl(PageField<Control>(editor, section));
                            CheckLayout(editor, "Avançado " + width + "/" + scale);
                            Assert(editor.BodyScrolls && editor.Body.MaxOffset > 0, "editor longo não tem rolagem");
                            if (!string.IsNullOrEmpty(output))
                            {
                                using (var image = new Bitmap(page.Width, page.Height))
                                {
                                    page.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                                    image.Save(Path.Combine(output, (int)(scale * 100) + "-" + width + "-avancado.png"), System.Drawing.Imaging.ImageFormat.Png);
                                }
                            }
                            ClickControl(PageField<IconButton>(editor, "_cancel"));
                            PageField<TabStrip>(page, "_paneTabs").SelectedIndex = FlowsPage.TabOf(0); PumpFor(20);
                            CheckLayout(page, "Como rodar " + width + "/" + scale);
                            if (!string.IsNullOrEmpty(output))
                                using (var image = new Bitmap(page.Width, page.Height))
                                {
                                    page.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                                    image.Save(Path.Combine(output, (int)(scale * 100) + "-" + width + "-como-rodar.png"), System.Drawing.Imaging.ImageFormat.Png);
                                }
                            PageField<TabStrip>(page, "_paneTabs").SelectedIndex = FlowsPage.TabOf(1);
                        }
                    });
                }
                finally { Draw.TextScale = 1f; }
            });
        }
    }
}
