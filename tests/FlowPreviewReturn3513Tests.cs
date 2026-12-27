using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterFlowPreviewReturn3513Tests()
        {
            Run("3.6 prévia: anda no próprio mapa, um clique por tela, e volta", TestPreviewWalk36);
            Run("3.6 prévia: o mapa segue, volta à etapa visitada e explica o que não dá", TestPreviewMapClicks36);
            Run("3.6 prévia: nada roda nem grava pelas teclas até sair, em nenhuma vaga", TestPreviewKeys36);
            Run("3.6 prévia: Esc sai, Backspace volta, e trocar de página ou de fluxo encerra", TestPreviewLeave36);
            Run("3.6 prévia: painel recolhido abre só durante a prévia, na etapa da reação", TestPreviewCollapsedRoute);
            Run("revisão global: setas e Home sincronizam a caixa com Ctrl+P sem Enter", TestPreviewKeyboardBox);
            Run("3.5.13 retorno: editar pela prévia não salva nada e oferece a volta", TestPreviewEditRoute3513);
            Run("3.5.13 retorno: a volta relê o que foi salvo e refaz o caminho; descartar não muda", TestPreviewEditSaved3513);
            Run("3.5.13 retorno: continuar editando e conflito externo impedem voltar sem perder o rascunho", TestPreviewEditRefused3513);
            Run("3.5.13 retorno: etapa removida por fora volta à mais próxima e outro fluxo não herda a volta", TestPreviewEditRemoved3513);
            Run("3.5.13 janela: cabe no monitor secundário menor com origem negativa", TestReadOnlyDialogFit3513);
        }

        // ---- 3.6: the preview on the page's own map ----

        private static WalkCard OpenPreview36(FlowsPage page)
        {
            ClickControl(PageField<IconButton>(page, "_preview")); PumpFor(20);
            Assert(page.Previewing, "a prévia não abriu: " + page.MessageText);
            return page.PreviewCard;
        }

        // That screen appears: a click on its card in the panel.
        private static void Appears36(FlowsPage page, string id)
        {
            foreach (var row in page.PreviewCard.Screens)
                if (row.Screen.Id == id) { ClickControl(row); PumpFor(20); return; }
            throw new Exception("a tela não está entre as que a etapa olha: " + id);
        }

        private static void TestPreviewWalk36()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var files = new WorkspaceFiles3510(); var external = new FlowExternalFiles3512();
                var boss = flow.Reactions[1];
                var card = OpenPreview36(page);
                Equal("", page.PreviewSession.NodeId, "a prévia pelo cabeçalho não começou na primeira etapa");
                Equal("", card.SaidText, "disse que uma tela apareceu antes de alguma aparecer");
                StringContains(card.HereText, "Enel-Portal", "não disse onde o fluxo está");
                StringContains(card.FootText, "Desconectou", "não disse o que a primeira etapa deixa de olhar");
                Assert(!OwnVisibleState(PageField<IconButton>(page, "_run")) && !OwnVisibleState(PageField<IconButton>(page, "_rehearse")) &&
                       !OwnVisibleState(PageField<IconButton>(page, "_new")) && OwnVisibleState(PageField<IconButton>(page, "_walkLeave")),
                       "o cabeçalho da prévia ainda oferece rodar ou mudar o fluxo");
                Assert(!OwnVisibleState(PageField<ToolGroup>(page, "_tools")), "a prévia deixou os botões de edição do mapa");
                Equal(TitleLine.Tone.Live, page.StateLine.Now, "a linha do título não disse que é a prévia");
                Appears36(page, boss.Id);
                Equal(boss.Next.Id, page.PreviewSession.NodeId, "um clique na tela não levou à etapa seguinte");
                StringContains(card.SaidText, "Tela do chefão", "não disse qual tela apareceu");
                StringContains(card.HereText, "Luta do boss", "não disse a etapa a que chegou");
                Equal(boss.Next.Id, page.MapControl.Walk.At, "o mapa não marcou onde o fluxo está");
                Assert(page.MapControl.Walk.Rows.Contains(boss.Id), "o mapa não marcou o caminho andado");
                Appears36(page, boss.Next.Reactions[0].Id);
                Equal("", page.PreviewSession.NodeId, "a reação que volta não voltou à primeira etapa");
                ClickControl(PageField<IconButton>(page, "_walkBack")); PumpFor(20);
                Equal(boss.Next.Id, page.PreviewSession.NodeId, "Voltar uma tela não desfez a última");
                ClickControl(PageField<IconButton>(page, "_walkStart")); PumpFor(20);
                Assert(page.PreviewSession.NodeId == "" && !page.PreviewSession.CanPrevious, "Do começo deixou caminho andado");
                Assert(!PageField<IconButton>(page, "_walkBack").Enabled, "Voltar ficou ligado sem ter para onde");
                ClickControl(PageField<IconButton>(page, "_walkLeave")); PumpFor(20);
                Assert(!page.Previewing && page.MapControl.Walk == null, "Sair da prévia não saiu");
                Assert(OwnVisibleState(PageField<IconButton>(page, "_run")), "Rodar não voltou depois da prévia");
                files.Unchanged("andar pela prévia"); external.Unchanged("andar pela prévia");
                Assert(!FlowHistory3512(page).CanUndo, "a prévia criou uma edição");
            });
        }

        private static void TestPreviewMapClicks36()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var map = page.MapControl;
                var boss = flow.Reactions[1];
                OpenPreview36(page);
                map.Fit(); map.Refresh();
                // Not looked for in the first stage: it says so and stays.
                CallHidden(map, "Act", "r:" + map.Rows.FindIndex(r => r.Id == boss.Next.Reactions[0].Id)); PumpFor(20);
                Assert(page.PreviewSession.NodeId == "" && page.MessageText.Contains("não é olhada"), "uma tela de outra etapa andou ou ficou muda: " + page.MessageText);
                CallHidden(map, "Act", "n:" + boss.Next.Id); PumpFor(20);
                Assert(page.PreviewSession.NodeId == "" && page.MessageText.Contains("ainda não chegou"), "a prévia pulou para uma etapa sem chegar nela");
                ClickMap(map, map.CenterOfRow(map.Rows.FindIndex(r => r.Id == boss.Id)));
                Equal(boss.Next.Id, page.PreviewSession.NodeId, "o clique na reação do mapa não andou");
                Equal("", page.MessageText, "o aviso de antes ficou na tela depois de andar");
                map.Fit(); map.Refresh();
                ClickMap(map, map.CenterOfMain);
                Assert(page.PreviewSession.NodeId == "" && !page.PreviewSession.CanPrevious, "o clique na etapa visitada não voltou a ela");
                Assert(PageField<string>(page, "_selectNode") == null, "a prévia mudou o que estava escolhido no mapa");
            });
        }

        private static void TestPreviewKeys36()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                OpenPreview36(page);
                foreach (int id in new[] { HotkeyManager.IdPlay, HotkeyManager.IdPlay2, HotkeyManager.IdRecord })
                {
                    CallHidden(page, "Tell", new object[] { null });
                    Assert((bool)InvokeForm(form, "FlowTakesPlayKey", new[] { typeof(int) }, id), "uma tecla passou pela prévia: " + id);
                    StringContains(page.MessageText, "suspensa durante a prévia", "a tecla foi barrada sem dizer por quê");
                    Assert(OnPage36(form, "fluxos") && page.Previewing, "a tecla tirou o aplicativo da prévia");
                }
                StringContains(page.ShortcutBlock, "prévia", "o atalho não disse que está pausado");
                ClickControl(PageField<IconButton>(page, "_walkLeave")); PumpFor(20);
                Equal("", page.ShortcutBlock, "o atalho ficou pausado depois de sair");
            });
        }

        private static bool OnPage36(MainForm form, string page) { return FormField<string>(form, "_page") == page; }

        private static void TestPreviewLeave36()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var boss = flow.Reactions[1];
                OpenPreview36(page);
                Appears36(page, boss.Id);
                Assert(FlowCommand3512(page, Keys.Back) && page.PreviewSession.NodeId == "", "Backspace não voltou uma tela");
                Appears36(page, boss.Id);
                Assert(FlowCommand3512(page, Keys.Control | Keys.Z) && page.Previewing, "Ctrl+Z mexeu no fluxo durante a prévia");
                CallHidden(page, "ShowPreviewSteps", true); PumpFor(20);
                Assert(PageField<LinesView>(page, "_walkLines").Lines.Count == 2, "os passos do macro não apareceram para ler");
                Assert(FlowCommand3512(page, Keys.Escape) && page.Previewing, "Esc nos passos saiu da prévia inteira");
                Assert(FlowCommand3512(page, Keys.Escape) && !page.Previewing, "Esc não saiu da prévia");
                Equal(boss.Next.Id, PageField<string>(page, "_selectNode"), "sair não deixou escolhida a etapa em que a prévia estava");
                OpenPreview36(page);
                GoTo(form, "controle"); PumpFor(20);
                Assert(!page.Previewing, "a prévia continuou com a página fechada");
                GoTo(form, "fluxos"); PumpFor(20);
                OpenPreview36(page);
                page.Reload(path); PumpFor(20);
                Assert(!page.Previewing && OwnVisibleState(PageField<IconButton>(page, "_run")), "reler o fluxo deixou a prévia com dados velhos");
            });
        }

        private static void StartPreviewEdit3513(FlowsPage page, Flow flow)
        {
            var boss = flow.Reactions[1];
            OpenPreview36(page);
            Appears36(page, boss.Id);
            CallHidden(page, "LeavePreviewToEdit"); PumpFor(20);
            Assert(!page.Previewing, "editar não saiu da prévia");
            Equal(boss.Next.Id, PageField<string>(page, "_selectNode"), "editar não abriu a etapa em que a prévia estava");
            Assert(PageField<bool>(page, "_detailsOpen"), "editar deixou o painel recolhido");
            // In the words while the row has the room ("Voltar" when short), and always in its name.
            var back = PageField<IconButton>(page, "_preview");
            Equal((string)CallHidden(page, "PreviewCaption", true), back.Caption, "retorno não está visível");
            StringContains(back.AccessibleName, "Voltar à prévia", "o nome do botão não disse o retorno");
        }

        private static void TestPreviewKeyboardBox()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var map = page.MapControl;
                var branch = flow.Reactions[1];
                WorkspaceSelectReaction3510(page, branch.Id);
                map.Focus();
                Key(map, Keys.Down, false);
                Equal("n:" + branch.Next.Id, map.KeyboardItem, "a seta não chegou à etapa seguinte");
                Equal(branch.Next.Id, PageField<string>(page, "_selectNode"), "o painel ficou na reação anterior");
                Assert(FlowCommand3512(page, Keys.Control | Keys.P) && page.Previewing, "Ctrl+P perdeu o foco da etapa");
                Equal(branch.Next.Id, page.PreviewSession.NodeId, "a prévia não abriu na etapa escolhida");
                Assert(page.PreviewSession.CanPrevious, "a prévia abriu sem o caminho até a etapa");
                // The arrows go among the screens and never follow one by themselves.
                string at = page.PreviewSession.NodeId;
                Key(map, Keys.Down, false); Key(map, Keys.Right, false);
                Equal(at, page.PreviewSession.NodeId, "as setas andaram na prévia sem Enter");
                Assert(FlowCommand3512(page, Keys.Escape), "Esc não respondeu");
                map.Focus();
                Key(map, Keys.Home, false);
                Assert(FlowCommand3512(page, Keys.Control | Keys.P) && page.Previewing, "Ctrl+P não abriu pela seleção do alto do mapa");
                Assert(FlowCommand3512(page, Keys.Escape), "Esc não respondeu na segunda vez");
                var draft = Flow.Load(path);
                draft.Main = "";
                FlowLibrary.SaveOver(draft, path);
                page.Reload(path);
                WorkspaceSelectReaction3510(page, draft.Reactions[1].Id);
                map.Focus();
                var picker = PageField<MacroPicker>(page, "_picker");
                Key(map, Keys.Up, false);
                Equal("main", map.KeyboardItem, "a seta não alcançou a primeira etapa vazia");
                Assert(!picker.Visible, "a seta abriu a lista de macros antes de Enter");
                Key(map, Keys.Enter, false);
                Assert(picker.Visible && PageField<string>(page, "_pickerFor") == "main", "Enter na primeira etapa vazia não abriu a escolha");
                Key(picker, Keys.Escape, false);
            });
        }

        private static void TestPreviewCollapsedRoute()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var files = new WorkspaceFiles3510();
                var node = flow.Reactions[1].Next;
                ClickControl(PageField<IconButton>(page, "_detailsToggle"));
                WorkspaceSelectReaction3510(page, node.Reactions[0].Id);
                Assert(!PageField<bool>(page, "_detailsOpen"), "escolher no mapa abriu o painel recolhido");
                page.MapControl.Focus();
                Assert(FlowCommand3512(page, Keys.Control | Keys.P) && page.Previewing, "sem acesso à prévia com o painel recolhido");
                Equal(node.Id, page.PreviewSession.NodeId, "a prévia da reação abriu em outra etapa");
                Assert(page.PreviewSession.CanPrevious && PageField<bool>(page, "_detailsOpen"), "perdeu o caminho ou deixou as telas escondidas");
                Assert(FlowCommand3512(page, Keys.Escape) && !PageField<bool>(page, "_detailsOpen"), "sair não devolveu o painel recolhido");
                files.Unchanged("prévia a partir do mapa");
            });
        }

        private static void TestPreviewEditRoute3513()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                var files = new WorkspaceFiles3510(); var external = new FlowExternalFiles3512();
                StartPreviewEdit3513(page, flow);
                files.Unchanged("ir da prévia ao painel"); external.Unchanged("ir da prévia ao painel");
                var card = OpenPreview36(page);
                Equal(flow.Reactions[1].Next.Id, page.PreviewSession.NodeId, "a volta não retomou a etapa");
                StringContains(card.SaidText, "Tela do chefão", "a volta esqueceu a última tela");
                Assert(!PageField<IconButton>(page, "_preview").AccessibleName.Contains("Voltar"), "a volta foi oferecida duas vezes");
            });
        }

        private static void TestPreviewEditSaved3513()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                string id = flow.Reactions[1].Next.Reactions[0].Id;
                StartPreviewEdit3513(page, flow);
                CallHidden(page, "ChooseReaction", id);
                var options = Options36(page);
                OptionName36(options, "Nome salvo da prévia");
                options.Apply(); PumpFor(20);
                Equal("Nome salvo da prévia", Flow.Load(path).FindReaction(id).Name, "não salvou pelo painel");
                var saved = new WorkspaceFiles3510();
                var card = OpenPreview36(page);
                Equal(flow.Reactions[1].Next.Id, page.PreviewSession.NodeId, "perdeu a etapa depois de aplicar");
                Assert(page.PreviewSession.CanPrevious, "perdeu o caminho depois de aplicar");
                Assert(new List<WalkCard.WalkRow>(card.Screens).Exists(r => r.Screen.Name == "Nome salvo da prévia"), "a prévia continuou com o fluxo de antes");
                saved.Unchanged("voltar à prévia");
                Assert(FlowHistory3512(page).CanUndo, "a edição não entrou no Desfazer");
                CallHidden(page, "LeavePreviewToEdit");
                CallHidden(page, "ChooseReaction", id);
                options = Options36(page);
                OptionName36(options, "Nome descartado");
                Answering("Descartar", delegate { OpenPreview36(page); });
                Assert(new List<WalkCard.WalkRow>(page.PreviewCard.Screens).Exists(r => r.Screen.Name == "Nome salvo da prévia"), "descartar vazou o rascunho");
                saved.Unchanged("descartar e voltar à prévia");
            });
        }

        private static void TestPreviewEditRefused3513()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                string id = flow.Reactions[1].Next.Reactions[0].Id;
                StartPreviewEdit3513(page, flow);
                CallHidden(page, "ChooseReaction", id);
                var options = Options36(page);
                OptionName36(options, "Rascunho preservado");
                var files = new WorkspaceFiles3510();
                Answering("Continuar editando", delegate { ClickControl(PageField<IconButton>(page, "_preview")); });
                Assert(ReferenceEquals(options, PageField<ReactionOptions>(page, "_options")) && options.HasChanges, "perdeu o rascunho ao recusar a saída");
                Assert(!page.Previewing, "abriu a prévia apesar de continuar editando"); files.Unchanged("continuar editando");
                var changed = Flow.Load(path); changed.FindReaction(id).Name = "Outra janela"; FlowLibrary.SaveOver(changed, path);
                files = new WorkspaceFiles3510();
                Answering("Aplicar", delegate { ClickControl(PageField<IconButton>(page, "_preview")); });
                Assert(!page.Previewing && options.HasChanges, "um conflito com o arquivo abriu a prévia ou descartou o rascunho");
                files.Unchanged("conflito ao voltar à prévia");
                Equal("Outra janela", Flow.Load(path).FindReaction(id).Name, "sobrescreveu a mudança feita por fora");
                Answering("Descartar", delegate { ClickControl(PageField<IconButton>(page, "_preview")); });
                Assert(page.Previewing, "descartar não permitiu a volta");
            });
        }

        private static void TestPreviewEditRemoved3513()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                StartPreviewEdit3513(page, flow);
                var changed = Flow.Load(path); changed.Reactions.RemoveAt(1); FlowLibrary.SaveOver(changed, path);
                var files = new WorkspaceFiles3510();
                OpenPreview36(page);
                Equal("", page.PreviewSession.NodeId, "a etapa removida por fora continuou na prévia");
                StringContains(page.MessageText, "mudou", "voltou a outra etapa sem dizer");
                files.Unchanged("voltar depois de uma remoção por fora");
                // The flow as it was, the way back again, then another file.
                ClickControl(PageField<IconButton>(page, "_walkLeave"));
                FlowLibrary.SaveOver(flow, path); page.Reload(path); StartPreviewEdit3513(page, flow);
                string other = FlowLibrary.Save(flow.Clone(), "Outro fluxo do retorno"); page.Reload(other);
                var fresh = PageField<IconButton>(page, "_preview");
                Assert(!fresh.Caption.StartsWith("Voltar", StringComparison.Ordinal) && !fresh.AccessibleName.Contains("Voltar"), "outro arquivo herdou a volta: " + fresh.Caption + " / " + fresh.AccessibleName);
                Assert(PageField<string>(page, "_walkWayPath") == null, "a volta foi guardada em outro fluxo");
            });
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
