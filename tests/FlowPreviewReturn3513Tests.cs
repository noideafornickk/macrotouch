using System;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterFlowPreviewReturn3513Tests()
        {
            Run("3.5.13 retorno: editar pelo caminho usa editor existente sem salvar ao navegar", TestPreviewEditRoute3513);
            Run("revisão global: prévia no painel recolhido abre a reação da ramificação", TestPreviewCollapsedRoute);
            Run("revisão global: setas e Home sincronizam a caixa com Ctrl+P sem Enter", TestPreviewKeyboardBox);
            Run("3.5.13 retorno: salvar relê snapshot e preserva trecho; cancelar não muda arquivo", TestPreviewEditSaved3513);
            Run("3.5.13 retorno: continuar editando e conflito externo impedem voltar sem perder rascunho", TestPreviewEditRefused3513);
            Run("3.5.13 retorno: remoção externa de ramo volta ao ancestral e troca de fluxo limpa marcador", TestPreviewEditRemoved3513);
            Run("3.5.13 janela: cabe no monitor secundário menor com origem negativa", TestReadOnlyDialogFit3513);
        }
        // DoPreviewFlow intentionally catches UI failures and reports them.
        // Never let that application boundary swallow a test assertion: read
        // values in the callback, then assert only after CallHidden returns.
        private sealed class PreviewCapture3513
        {
            internal int Calls;
            internal string Node, Reaction, Trigger, Notice;
            internal bool CanPrevious, CanAdvance;
            internal Exception Error;
            internal void Read(FlowPreviewForm preview)
            {
                Calls++;
                try
                {
                    Node = preview.Session.NodeId; Reaction = preview.Session.ReactionId;
                    Trigger = preview.Session.GuidedTriggerText; Notice = preview.Session.GuidedNotice;
                    CanPrevious = preview.Session.CanPrevious; CanAdvance = preview.Session.GuidedCanAdvance;
                }
                catch (Exception ex) { Error = ex; }
            }
            internal void AssertRead(string when)
            {
                if (Error != null) throw new Exception(when + ": o callback de leitura falhou: " + Error.Message, Error);
                Equal(1, Calls, when + ": callback não foi chamado exatamente uma vez");
            }
        }
        private static string StartPreviewEdit3513(FlowsPage page, Flow flow)
        {
            string node = flow.Reactions[1].Next.Id, id = flow.Reactions[1].Next.Reactions[0].Id;
            int calls = 0;
            bool selectedBranch = false, advanced = false, selectedReaction = false;
            string reachedNode = null;
            Exception callbackError = null;
            FlowsPage.PreviewWindowForTests = delegate(FlowPreviewForm preview)
            {
                calls++;
                try
                {
                    selectedBranch = preview.Session.GuidedChoose(flow.Reactions[1].Id);
                    advanced = selectedBranch && preview.Session.GuidedAdvance();
                    reachedNode = preview.Session.NodeId;
                    selectedReaction = preview.Session.GuidedChoose(id);
                    if (!advanced || reachedNode != node || !selectedReaction) return;
                    preview.ReloadView();
                    ClickControl(PageField<IconButton>(preview, "_edit"));
                }
                catch (Exception ex) { callbackError = ex; }
            };
            CallHidden(page, "DoPreviewFlow");
            if (callbackError != null) throw new Exception("O callback de abrir o editor falhou: " + callbackError.Message, callbackError);
            Equal(1, calls, "prévia de edição não abriu exatamente uma vez");
            Assert(selectedBranch && advanced, "não entrou no ramo da prova");
            Equal(node, reachedNode, "entrou no ramo errado");
            Assert(selectedReaction, "reação do ramo não disponível");
            Assert(PageField<ReactionEditor>(page, "_editor") != null, "não abriu editor existente");
            Equal(id, PageField<string>(page, "_editorId"), "editou outra reação");
            // 3.5.15: in the words while the row has the room ("Voltar" when short), and always in its name.
            var back = PageField<IconButton>(page, "_preview");
            Equal((string)CallHidden(page, "PreviewCaption", true), back.Caption, "retorno não está visível");
            Assert(back.Caption == "" || back.Caption.StartsWith("Voltar", StringComparison.Ordinal), "retorno não está visível: " + back.Caption);
            StringContains(back.AccessibleName, "Voltar à prévia", "o nome do botão não disse o retorno");
            return id;
        }
        private static void TestPreviewKeyboardBox()
        {
            var previous = FlowsPage.PreviewWindowForTests;
            try
            {
                WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
                {
                    var map = page.MapControl;
                    var branch = flow.Reactions[1];
                    WorkspaceSelectReaction3510(page, branch.Id);
                    map.Focus();
                    Key(map, Keys.Down, false);
                    Equal("n:" + branch.Next.Id, map.KeyboardItem, "a seta não chegou à caixa do ramo");
                    Equal(branch.Next.Id, PageField<string>(page, "_selectNode"), "o painel ficou na reação anterior");
                    StringContains(map.AccessibleName, map.Rows.Find(x => x.Id == branch.Id).Next.Name, "o mapa anunciou outra caixa");
                    var capture = new PreviewCapture3513();
                    FlowsPage.PreviewWindowForTests = capture.Read;
                    Assert(FlowCommand3512(page, Keys.Control | Keys.P), "Ctrl+P perdeu o foco da caixa");
                    capture.AssertRead("seta para a caixa");
                    Assert(capture.Node == branch.Next.Id && string.IsNullOrEmpty(capture.Reaction), "abriu outra caixa ou reação");
                    Key(map, Keys.Up, false);
                    Key(map, Keys.Home, false);
                    Assert(map.MainSelected && map.AccessibleName.Contains("Início") && PageField<NodeCard>(page, "_nodeCard").ForMain,
                        "Home não sincronizou anúncio e painel");
                    capture = new PreviewCapture3513();
                    FlowsPage.PreviewWindowForTests = capture.Read;
                    Assert(FlowCommand3512(page, Keys.Control | Keys.P), "Ctrl+P não abriu pela seleção inicial");
                    capture.AssertRead("Home");
                    Assert(capture.Node == "" && string.IsNullOrEmpty(capture.Reaction), "Home abriu a reação anterior");
                    var draft = Flow.Load(path);
                    draft.Main = "";
                    FlowLibrary.SaveOver(draft, path);
                    page.Reload(path);
                    WorkspaceSelectReaction3510(page, draft.Reactions[0].Id);
                    map.Focus();
                    var picker = PageField<MacroPicker>(page, "_picker");
                    Key(map, Keys.Home, false);
                    Assert(map.KeyboardItem == "main" && !picker.Visible, "Home perdeu a caixa vazia ou abriu o seletor antes de Enter");
                    Key(map, Keys.Down, false);
                    Key(map, Keys.Up, false);
                    Equal("main", map.KeyboardItem, "a seta não alcançou o principal vazio");
                    Key(map, Keys.Enter, false);
                    Assert(picker.Visible && PageField<string>(page, "_pickerFor") == "main", "Enter no principal vazio não abriu a escolha");
                    Key(picker, Keys.Escape, false);
                });
            }
            finally { FlowsPage.PreviewWindowForTests = previous; }
        }

        private static void TestPreviewCollapsedRoute()
        {
            var previous = FlowsPage.PreviewWindowForTests;
            try
            {
                WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
                {
                    var files = new WorkspaceFiles3510();
                    var node = flow.Reactions[1].Next;
                    var reaction = node.Reactions[0];
                    ClickControl(PageField<IconButton>(page, "_detailsToggle"));
                    WorkspaceSelectReaction3510(page, reaction.Id);
                    var button = PageField<IconButton>(page, "_stagePreview");
                    Assert(button.Visible && button.Enabled, "sem acesso à prévia no mapa");
                    var capture = new PreviewCapture3513();
                    FlowsPage.PreviewWindowForTests = capture.Read;
                    ClickControl(button);
                    capture.AssertRead("abrir pela seleção");
                    Equal(node.Id, capture.Node, "prévia da ramificação abriu no início");
                    Equal(reaction.Id, capture.Reaction, "prévia abriu outra reação");
                    Assert(capture.CanPrevious && !PageField<bool>(page, "_detailsOpen"), "perdeu o caminho ou reabriu o editor");
                    files.Unchanged("prévia a partir do mapa");
                });
            }
            finally { FlowsPage.PreviewWindowForTests = previous; }
        }
        private static void TestPreviewEditRoute3513()
        {
            var previous = FlowsPage.PreviewWindowForTests;
            try
            {
                WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
                {
                    var files = new WorkspaceFiles3510(); var external = new FlowExternalFiles3512();
                    StartPreviewEdit3513(page, flow);
                    var editor = PageField<ReactionEditor>(page, "_editor");
                    Assert(ReferenceEquals(editor.Parent, PageField<Card>(page, "_pane")), "inventou segundo editor");
                    files.Unchanged("ir da prévia ao editor"); external.Unchanged("ir da prévia ao editor");
                    ClickControl(PageField<IconButton>(editor, "_cancel"));
                });
            }
            finally { FlowsPage.PreviewWindowForTests = previous; }
        }
        private static void TestPreviewEditSaved3513()
        {
            var previous = FlowsPage.PreviewWindowForTests;
            try
            {
                WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
                {
                    string id = StartPreviewEdit3513(page, flow);
                    var external = new FlowExternalFiles3512();
                    var editor = PageField<ReactionEditor>(page, "_editor");
                    DraftName3511(editor, "Nome salvo da prévia");
                    ClickControl(PageField<IconButton>(editor, "_ok"));
                    Equal("Nome salvo da prévia", Flow.Load(path).FindReaction(id).Name, "não salvou pelo editor");
                    var capture = new PreviewCapture3513();
                    FlowsPage.PreviewWindowForTests = capture.Read;
                    var saved = new WorkspaceFiles3510();
                    CallHidden(page, "DoPreviewFlow");
                    capture.AssertRead("voltar à prévia salva");
                    Equal(flow.Reactions[1].Next.Id, capture.Node, "perdeu trecho após aplicar");
                    Equal(id, capture.Reaction, "perdeu reação após aplicar");
                    StringContains(capture.Trigger, "Nome salvo da prévia", "prévia continuou no snapshot velho");
                    Assert(!capture.CanPrevious, "histórico antigo sobreviveu à mudança");
                    saved.Unchanged("voltar à prévia salva");
                    Assert(FlowHistory3512(page).CanUndo, "edição feita pelo editor não entrou no Undo");
                    id = StartPreviewEdit3513(page, flow);
                    editor = PageField<ReactionEditor>(page, "_editor");
                    DraftName3511(editor, "Nome descartado"); ClickControl(PageField<IconButton>(editor, "_cancel"));
                    capture = new PreviewCapture3513();
                    FlowsPage.PreviewWindowForTests = capture.Read;
                    CallHidden(page, "DoPreviewFlow");
                    capture.AssertRead("cancelar e voltar à prévia");
                    StringContains(capture.Trigger, "Nome salvo da prévia", "cancelar vazou rascunho");
                    saved.Unchanged("cancelar e voltar à prévia"); external.Unchanged("editar nome pela prévia");
                });
            }
            finally { FlowsPage.PreviewWindowForTests = previous; }
        }
        private static void TestPreviewEditRefused3513()
        {
            var previous = FlowsPage.PreviewWindowForTests;
            try
            {
                WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
                {
                    string id = StartPreviewEdit3513(page, flow);
                    var editor = PageField<ReactionEditor>(page, "_editor");
                    DraftName3511(editor, "Rascunho preservado");
                    int calls = 0; FlowsPage.PreviewWindowForTests = delegate { calls++; };
                    var files = new WorkspaceFiles3510();
                    Answering("Continuar editando", delegate { CallHidden(page, "DoPreviewFlow"); });
                    Assert(ReferenceEquals(editor, PageField<ReactionEditor>(page, "_editor")), "perdeu rascunho ao recusar saída");
                    Equal(0, calls, "abriu prévia apesar de continuar editando"); files.Unchanged("continuar editando na prévia");
                    var changed = Flow.Load(path); changed.FindReaction(id).Name = "Outra janela"; FlowLibrary.SaveOver(changed, path);
                    files = new WorkspaceFiles3510();
                    Answering("Aplicar", delegate { CallHidden(page, "DoPreviewFlow"); });
                    Equal(0, calls, "abriu apesar de falha de persistência");
                    Assert(editor.HasChanges, "falha descartou rascunho"); files.Unchanged("conflito ao voltar à prévia");
                    Equal("Outra janela", Flow.Load(path).FindReaction(id).Name, "sobrescreveu alteração externa");
                    Answering("Descartar rascunho", delegate { CallHidden(page, "DoPreviewFlow"); });
                    Equal(1, calls, "descartar não permitiu retorno");
                });
            }
            finally { FlowsPage.PreviewWindowForTests = previous; }
        }
        private static void TestPreviewEditRemoved3513()
        {
            var previous = FlowsPage.PreviewWindowForTests;
            try
            {
                WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
                {
                    StartPreviewEdit3513(page, flow);
                    ClickControl(PageField<IconButton>(PageField<ReactionEditor>(page, "_editor"), "_cancel"));
                    var changed = Flow.Load(path); changed.Reactions.RemoveAt(1); FlowLibrary.SaveOver(changed, path);
                    var capture = new PreviewCapture3513();
                    FlowsPage.PreviewWindowForTests = capture.Read;
                    var files = new WorkspaceFiles3510(); CallHidden(page, "DoPreviewFlow");
                    capture.AssertRead("voltar após remoção externa");
                    Equal("", capture.Node, "remoção externa manteve nó inexistente");
                    StringContains(capture.Notice, "deixou de existir", "fallback silencioso");
                    Assert(!capture.CanAdvance, "fallback autorizou ação antiga");
                    files.Unchanged("fallback de remoção");
                    // Restore the fixture, obtain a bookmark again, then select another file.
                    FlowLibrary.SaveOver(flow, path); page.Reload(path); StartPreviewEdit3513(page, flow);
                    ClickControl(PageField<IconButton>(PageField<ReactionEditor>(page, "_editor"), "_cancel"));
                    string other = FlowLibrary.Save(flow.Clone(), "Outro fluxo do retorno"); page.Reload(other);
                    var fresh = PageField<IconButton>(page, "_preview");
                    Assert(!fresh.Caption.StartsWith("Voltar", StringComparison.Ordinal) && !fresh.AccessibleName.Contains("Voltar"), "outro arquivo herdou marcador: " + fresh.Caption + " / " + fresh.AccessibleName);
                    Assert(PageField<FlowPreviewBookmark>(page, "_previewReturnBookmark") == null, "marcador foi retido em outro fluxo");
                });
            }
            finally { FlowsPage.PreviewWindowForTests = previous; }
        }
        private static void TestReadOnlyDialogFit3513()
        {
            var small = new Rectangle(-1366, 0, 1366, 728);
            var fitted = DialogPlacement.FitBounds(new Rectangle(-1300, -80, 1500, 960), small);
            Assert(small.Contains(fitted), "janela grande não coube no secundário");
            Equal(728, fitted.Height, "altura não foi reduzida");
            var lower = new Rectangle(2000, 800, 800, 560);
            Assert(lower.Contains(DialogPlacement.FitBounds(new Rectangle(100, 100, 460, 400), lower)), "janela fora do monitor não foi posicionada");
        }
    }
}
