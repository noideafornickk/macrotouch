using System;
using System.Collections.Generic;
using System.Drawing;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterFlowGuidedPreview3513Tests()
        {
            Run("3.5.13 prévia guiada: condições já no início; seleção não conclui macro nem avança", TestGuidedPreviewSelection3513);
            Run("3.5.13 prévia guiada: ação temporária e destino ficam juntos sem confundir macros", TestGuidedPreviewActionDestination3513);
            Run("3.5.13 prévia guiada: continuar preserva execução única e não cria chegada ou reinício", TestGuidedPreviewContinue3513);
            Run("3.5.13 prévia guiada: chegada apenas por reação; restart e back respeitam destino", TestGuidedPreviewArrival3513);
            Run("3.5.13 prévia guiada: espera e parada não inventam execução", TestGuidedPreviewWatchStop3513);
            Run("3.5.13 prévia guiada: globais, exceções e ramo próprio mantêm prioridade", TestGuidedPreviewGlobals3513);
            Run("3.5.13 prévia guiada: recuperação suspende globais, confirma retorno e mantém limite", TestGuidedPreviewRecovery3513);
            Run("3.5.13 prévia guiada: reações inválidas são explicadas e editáveis, nunca avançam", TestGuidedPreviewUnavailable3513);
            Run("3.5.13 prévia guiada: snapshots e navegação não alteram dados nem releem macros", TestGuidedPreviewSnapshot3513);
            Run("3.5.13 prévia guiada: miniaturas e pontos respeitam alternativa e referência", TestGuidedPreviewImages3513);
            Run("3.5.13 prévia guiada: anterior volta um trecho e histórico permanece limitado", TestGuidedPreviewHistory3513);
            Run("3.5.13 prévia guiada: edição reconstrói snapshot e restaura contexto e reação", TestGuidedPreviewEdited3513);
            Run("3.5.13 prévia guiada: remoção retorna ancestral válido sem ressuscitar caminho", TestGuidedPreviewDeleted3513);
            Run("3.5.13 prévia guiada: retorno não atravessa ancestral desligado ou incompleto", TestGuidedPreviewBlockedAncestor3513);
            Run("3.5.13 prévia guiada: editar recuperação reavalia escopo e permissões", TestGuidedPreviewRecoveryEdited3513);
        }

        private static FlowPreviewChoice GuidedChoice3513(FlowPreviewSession s, Reaction r)
        { foreach (var c in s.GuidedChoices) if (c.Id == r.Id) return c; return null; }
        private static void GuidedTake3513(FlowPreviewSession s, Reaction r)
        { Assert(s.GuidedChoose(r.Id) && s.GuidedCanAdvance && s.GuidedAdvance(), "não percorreu " + r.Name); }
        private static void TestGuidedPreviewSelection3513()
        {
            var f = PreviewFlow(); f.MainOnce = true;
            var a = PreviewReaction("Vida do boss"); var b = PreviewReaction("Carta"); f.Reactions.AddRange(new[] { a, b });
            var s = new FlowPreviewSession(f, PreviewResolver);
            Equal(2, s.GuidedChoices.Count, "reações exigiram concluir macro para aparecer");
            Equal(FlowPreviewStage.Macro, s.Stage, "começou simulando macro concluído");
            Assert(!s.GuidedCanAdvance && !s.GuidedAdvance(), "primeiro caminho foi escolhido silenciosamente");
            Assert(s.GuidedChoose(a.Id) && s.GuidedChoose(b.Id), "seleção não funcionou desde o início");
            Equal(b.Id, s.ReactionId, "seleção não mudou"); Equal(0, s.HistoryCount, "selecionar encheu histórico");
            Equal(FlowPreviewStage.Macro, s.Stage, "selecionar concluiu macro");
            StringContains(s.GuidedNowText, "Executa uma vez e observa", "não explica observação durante execução");
            Assert(!s.GuidedChoose("id desconhecido"), "id fora do contexto selecionado");
            Equal(b.Id, s.ReactionId, "seleção inválida apagou anterior");
        }
        private static void TestGuidedPreviewActionDestination3513()
        {
            var f = PreviewFlow(); var r = PreviewReaction("Passo 1");
            r.Act = "macro"; r.Macro = "Colocar OFC.json"; r.Then = "switch";
            r.Next = PreviewNode("Posi 1 OFC"); r.Next.ArriveMs = 6000; f.Reactions.Add(r);
            var s = new FlowPreviewSession(f, PreviewResolver); Assert(s.GuidedChoose(r.Id), "não selecionou");
            Equal("inicio", s.GuidedMacro.Name, "macro de resposta tomou lugar de Agora");
            Equal("Colocar OFC", s.GuidedResponseMacro.Name, "não mostra resposta distinta");
            StringContains(s.GuidedTriggerText, "a imagem ensinada", "sem condição");   // 3.5.15 (D3): one image, said as one
            StringContains(s.GuidedActionText, "Colocar OFC", "sem ação temporária");
            StringContains(s.GuidedDestinationText, "Posi 1 OFC", "sem destino");
            StringContains(s.GuidedDestinationText, "6 s", "sem chegada do destino");
            StringContains(s.GuidedChoiceSummary(r.Id), "Colocar OFC", "miniatura não resume ação");
            StringContains(s.GuidedChoiceSummary(r.Id), "Posi 1 OFC", "miniatura esconde destino");
            Assert(s.GuidedAdvance(), "não avançou uma decisão inteira"); Equal(r.Next.Id, s.NodeId, "não promoveu destino");
            Equal("Posi 1 OFC", s.GuidedMacro.Name, "não promoveu macro do destino");
            Equal(1, s.HistoryCount, "avanço criou história das antigas telas intermediárias");
        }
        private static void TestGuidedPreviewContinue3513()
        {
            var f = PreviewFlow(); f.MainOnce = true; f.MainArriveMs = 5000;
            var extra = PreviewReaction("Carta"); f.Reactions.Add(extra);
            var s = new FlowPreviewSession(f, PreviewResolver); s.GuidedChoose(extra.Id);
            StringContains(s.GuidedDestinationText, "Se a execução única já terminou", "não explicita ambiguidade temporal");
            Assert(s.GuidedAdvance(), "não avançou continue"); Equal("", s.NodeId, "continue mudou trecho");
            Equal(FlowPreviewStage.Macro, s.Stage, "continue simulou conclusão");
            Assert(!s.GuidedNotice.Contains("5 s"), "continue inventou espera de chegada");
            StringContains(s.GuidedNotice, "Não reinicia", "continue não explicou retomada");
            // Preserve the completed branch too: a guided view can reopen a
            // legacy or resumed context whose execution was already completed.
            s.Restart(); s.Next(); s.GuidedChoose(extra.Id);
            StringContains(s.GuidedDestinationText, "não será repetido", "concluído ganhou repetição");
            s.GuidedAdvance(); Equal(FlowPreviewStage.Waiting, s.Stage, "concluído voltou a macro");
        }
        private static void TestGuidedPreviewArrival3513()
        {
            var f = PreviewFlow(); f.MainArriveMs = 5000;
            var a = PreviewReaction("Entrar"); a.Then = "switch"; a.Next = PreviewNode("outro"); a.Next.ArriveMs = 4000;
            var restart = PreviewReaction("Recomeçar"); restart.Then = "restart";
            var back = PreviewReaction("Voltar"); back.Then = "back"; a.Next.Reactions.AddRange(new[] { restart, back }); f.Reactions.Add(a);
            var s = new FlowPreviewSession(f, PreviewResolver);
            Assert(!s.GuidedNotice.Contains("5 s"), "início ganhou MainArriveMs");
            StringContains(s.GuidedArrivalText, "Ao voltar por reação: 5 s", "início não contextualizou configuração de chegada");
            // 3.5.15 (D2): the arrival said once (its badge and its line), not in the notice too.
            GuidedTake3513(s, a); StringContains(s.ContextWaitText, "4 s ao chegar", "chegada do nó perdida");
            Assert(!s.GuidedNotice.Contains("4 s"), "D2: a chegada dita também no aviso: " + s.GuidedNotice);
            StringContains(s.GuidedArrivalText, "Ao chegar: espera 4 s", "chegada não aparece separada de avisos");
            GuidedTake3513(s, restart); Equal(a.Next.Id, s.NodeId, "restart voltou ao início");
            StringContains(s.GuidedArrivalText, "Ao chegar: espera 4 s", "restart perdeu chegada");
            GuidedTake3513(s, back); Equal("", s.NodeId, "back não voltou ao principal");
            StringContains(s.GuidedArrivalText, "Ao chegar: espera 5 s", "volta ao principal perdeu MainArriveMs");
            s.Restart(); Assert(!s.GuidedNotice.Contains("5 s") && !s.CanPrevious, "reinício da exploração não voltou a entrada inicial");
        }
        private static void TestGuidedPreviewWatchStop3513()
        {
            var f = PreviewFlow(); var a = PreviewReaction("Esperar"); a.Then = "switch"; a.Next = new FlowNode { Kind = "watch" };
            var extra = PreviewReaction("Observa"); var stop = PreviewReaction("Acabou"); stop.Then = "stop";
            a.Next.Reactions.AddRange(new[] { extra, stop }); f.Reactions.Add(a);
            var s = new FlowPreviewSession(f, PreviewResolver); GuidedTake3513(s, a);
            Assert(s.GuidedMacro == null, "watch mostra macro");
            Equal("", s.GuidedArrivalText, "watch inventou chegada");
            s.GuidedChoose(extra.Id); StringContains(s.GuidedDestinationText, "Permanece nesta espera", "watch virou execução");
            s.GuidedAdvance(); Equal(FlowPreviewStage.Waiting, s.Stage, "continue no watch rodou");
            GuidedTake3513(s, stop); Equal(FlowPreviewStage.Stopped, s.Stage, "não parou");
            Assert(s.GuidedMacro == null && s.GuidedChoices.Count == 0 && !s.GuidedAdvance(), "parado permite execução/avanço");
            Assert(s.Previous(), "não consegue revisar parada"); Equal(stop.Id, s.ReactionId, "anterior perdeu escolha");
        }
        private static void TestGuidedPreviewGlobals3513()
        {
            var f = PreviewFlow(); var local = PreviewReaction("Local"); var g = PreviewReaction("Global"); g.Everywhere = true;
            var branch = PreviewReaction("Ramo geral"); branch.Everywhere = true; branch.Then = "switch"; branch.Next = PreviewNode("ramo"); branch.Next.SkipGlobals.Add(g.Id);
            var nested = PreviewReaction("Filho"); nested.Then = "switch"; nested.Next = PreviewNode("filho"); branch.Next.Reactions.Add(nested);
            f.Reactions.AddRange(new[] { local, g, branch }); var s = new FlowPreviewSession(f, PreviewResolver);
            Equal(g.Id, s.GuidedChoices[0].Id, "global perdeu prioridade desde o início");
            GuidedTake3513(s, branch);
            Assert(GuidedChoice3513(s, branch) == null && GuidedChoice3513(s, g) == null && GuidedChoice3513(s, local) == null, "escopo ignorado");
            GuidedTake3513(s, nested);
            Assert(GuidedChoice3513(s, branch) == null && GuidedChoice3513(s, g) != null, "ramo próprio ou exclusão herdada incorretamente");
            Assert(!s.GuidedChoose(local.Id), "reação fora de trecho aceita");
        }
        private static Flow GuidedRecoveryFixture3513(out Reaction timed, out Reaction back, out Reaction global)
        {
            var f = PreviewFlow(); f.MaxRecoveries = 1;
            global = PreviewReaction("Global"); global.Everywhere = true;
            timed = PreviewReaction("Sem progresso"); timed.StallAfterMinutes = 10; timed.RecoveryMaxMinutes = 3;
            timed.Then = "switch"; timed.Next = new FlowNode { Kind = "watch" };
            back = PreviewReaction("Principal reconhecido"); back.Then = "back"; timed.Next.Reactions.Add(back);
            back.Images[0].Png = Sticker(32, 24, 972).ToPngBase64();
            f.Reactions.AddRange(new[] { global, timed }); return f;
        }
        private static void TestGuidedPreviewRecovery3513()
        {
            Reaction timed, back, global; var f = GuidedRecoveryFixture3513(out timed, out back, out global);
            var s = new FlowPreviewSession(f, PreviewResolver); s.GuidedChoose(timed.Id);
            StringContains(s.GuidedTriggerText, "10 minutos ativos", "prazo de estagnação omitido");
            StringContains(s.GuidedTriggerText, "até 3 min", "prazo da recuperação omitido");
            StringContains(s.GuidedTriggerText, "limite de 1", "limite omitido");
            s.GuidedAdvance(); Assert(s.Recovery && GuidedChoice3513(s, global) == null, "global ativa durante recuperação");
            GuidedTake3513(s, back); Assert(!s.Recovery && GuidedChoice3513(s, global) != null, "retorno manteve modo recuperação");
            Assert(s.GuidedChoose(timed.Id) && !s.GuidedCanAdvance && !s.GuidedAdvance(), "limite de recuperação furado");
            StringContains(s.GuidedUnavailable, "limite", "recusa sem explicação");
            s.Restart(); Assert(GuidedChoice3513(s, timed).Enabled, "reinício da exploração não limpou contador");
            back.Act = "macro"; back.Macro = "invalido.json";
            var invalid = new FlowPreviewSession(f, PreviewResolver); invalid.GuidedChoose(timed.Id);
            Assert(!invalid.GuidedCanAdvance && !invalid.GuidedAdvance(), "ramo que motor recusa ganhou prévia positiva");
        }
        private static void TestGuidedPreviewUnavailable3513()
        {
            var f = PreviewFlow(); var incomplete = new Reaction { Name = "Sem imagem", Act = "none" };
            var corrupt = PreviewReaction("Corrompida"); corrupt.Images[0].Png = "não-png";
            var missing = PreviewReaction("Macro ausente"); missing.Act = "macro"; missing.Macro = "missing.json";
            var off = PreviewReaction("Desligada"); off.Off = true;
            f.Reactions.AddRange(new[] { incomplete, corrupt, missing, off });
            var s = new FlowPreviewSession(f, PreviewResolver);
            foreach (var r in new[] { incomplete, corrupt, missing })
            {
                Assert(s.GuidedChoose(r.Id), "não pode selecionar inválida para explicar/editar");
                Assert(!s.GuidedCanAdvance && !s.GuidedAdvance(), "inválida avançou");
                Assert(s.GuidedUnavailable.Length > 0, "recusa sem mensagem");
            }
            Assert(!s.GuidedChoose(off.Id), "desligada participa do cenário");
            Equal(0, s.HistoryCount, "recusas mudaram histórico");
            f.Main = "missing.json"; s = new FlowPreviewSession(f, PreviewResolver);
            Assert(s.GuidedChoices.Count == 0 && !s.GuidedAdvance() && s.GuidedUnavailable.Length > 0, "principal ausente permitiu simulação");
            f = PreviewFlow(); var bad = PreviewReaction("Sem destino"); bad.Then = "switch"; f.Reactions.Add(bad);
            s = new FlowPreviewSession(f, PreviewResolver);
            Assert(s.Stage == FlowPreviewStage.Unavailable && !s.GuidedChoose(bad.Id), "árvore estruturalmente inválida navegável");
        }
        private static void TestGuidedPreviewSnapshot3513()
        {
            var f = PreviewFlow(); var r = PreviewReaction("Original"); f.Reactions.Add(r);
            string before = Flow.NewSerializer().Serialize(f); var macro = PreviewMacro("Original"); int reads = 0;
            var s = new FlowPreviewSession(f, delegate(string file) { reads++; return macro; });
            GuidedTake3513(s, r); s.Previous(); s.Restart(); var bookmark = s.CreateBookmark(); s.RestoreBookmark(bookmark);
            SameJson(before, Flow.NewSerializer().Serialize(f), "explorar ou bookmark alterou fluxo original");
            r.Name = "Mudou"; r.Images[0].Png = "apagou"; macro.Name = "Novo"; macro.Steps[0].X = 999;
            Equal("Original", s.GuidedChoices[0].Name, "reação não isolada"); Equal("Original", s.GuidedMacro.Name, "macro não isolado");
            StringContains(s.GuidedMacro.Steps[0], "(15, 25)", "passos não isolados");
            using (var image = s.LoadChoiceImage(r.Id, 0)) Assert(image != null, "imagem compartilha mutabilidade");
            Equal(1, reads, "navegação releu dados vivos da biblioteca");
            AssertPreviewOwnIlReadOnly();
        }
        private static void TestGuidedPreviewImages3513()
        {
            var f = PreviewFlow(); var r = PreviewReaction("Clique"); r.Act = "clicks"; r.ClickRefW = 320; r.ClickRefH = 240;
            r.Clicks.Add(new ReactionClick { X = 21, Y = 31 }); r.Clicks.Add(new ReactionClick { X = 80, Y = 80 });
            r.Images.Add(new ReactionImage { Png = Sticker(16, 16, 41).ToPngBase64(), X = 75, Y = 75, W = 16, H = 16, RefW = 640, RefH = 480 });
            f.Reactions.Add(r); var s = new FlowPreviewSession(f, PreviewResolver);
            Equal(2, s.ChoiceImageCount(r.Id), "alternativas indisponíveis na lista");
            using (var image = s.LoadChoiceImage(r.Id, 0)) Assert(image != null && image.Width == 32, "miniatura não carrega sem selecionar");
            Assert(s.LoadChoiceImage("inexistente", 0) == null && s.LoadChoiceImage(r.Id, 9) == null, "id/índice inválido carrega");
            s.GuidedChoose(r.Id); Equal(2, s.GuidedImageCount, "seleção não mostra alternativas");
            Equal(1, s.GuidedClickPointsOnCrop(0).Count, "ponto fora da imagem foi desenhado");
            Equal(new Point(1, 1), s.GuidedClickPointsOnCrop(0)[0], "ponto não relativo ao recorte");
            Equal(0, s.GuidedClickPointsOnCrop(1).Count, "referência diferente ganhou ponto");
            Equal(0, s.GuidedClickPointsOnCrop(-1).Count, "índice inválido ganhou ponto");
        }
        private static void TestGuidedPreviewHistory3513()
        {
            var f = PreviewFlow(); var a = PreviewReaction("A"); a.Then = "switch"; a.Next = PreviewNode("segundo");
            var extra = PreviewReaction("Extra"); a.Next.Reactions.Add(extra); f.Reactions.Add(a);
            var s = new FlowPreviewSession(f, PreviewResolver); GuidedTake3513(s, a); GuidedTake3513(s, extra);
            Equal(2, s.HistoryCount, "histórico não conta decisões"); s.Previous();
            Equal(a.Next.Id, s.NodeId, "anterior de continue saiu do trecho"); Equal(extra.Id, s.ReactionId, "anterior não preservou decisão");
            s.Previous(); Equal("", s.NodeId, "anterior não voltou ao trecho de origem"); Equal(a.Id, s.ReactionId, "origem perdeu escolha");
            Assert(!s.Previous(), "histórico vazio voltou além da origem");
            GuidedTake3513(s, a); for (int i = 0; i < 100; i++) GuidedTake3513(s, extra);
            Equal(FlowPreviewSession.HistoryLimit, s.HistoryCount, "histórico sem limite");
            s.Restart(); Equal("", s.ReactionId, "reinício manteve escolha"); Equal(0, s.HistoryCount, "reinício manteve histórico");
        }
        private static void TestGuidedPreviewEdited3513()
        {
            var f = PreviewFlow(); var a = PreviewReaction("A"); a.Then = "switch"; a.Next = PreviewNode("segundo"); a.Next.ArriveMs = 2000;
            var extra = PreviewReaction("Antigo"); a.Next.Reactions.Add(extra); f.Reactions.Add(a);
            var s = new FlowPreviewSession(f, PreviewResolver); GuidedTake3513(s, a); s.GuidedChoose(extra.Id);
            var bookmark = s.CreateBookmark(); Equal(a.Next.Id, bookmark.NodeId, "bookmark sem contexto"); Equal(extra.Id, bookmark.ReactionId, "bookmark sem reação");
            s.RestoreBookmark(bookmark); Assert(!s.CanPrevious, "restaurar endereço reteve histórico anterior na mesma sessão");
            extra.Name = "Novo"; extra.Then = "stop";
            var refreshed = new FlowPreviewSession(f, PreviewResolver); refreshed.RestoreBookmark(bookmark);
            Equal(a.Next.Id, refreshed.NodeId, "edição voltou ao início sem necessidade"); Equal(extra.Id, refreshed.ReactionId, "edição perdeu reação");
            StringContains(refreshed.GuidedDestinationText, "Para o fluxo", "reabriu snapshot velho");
            Equal("Novo", GuidedChoice3513(refreshed, extra).Name, "nome não atualizado");
            Assert(!refreshed.CanPrevious, "edição conservou história da topologia antiga");
            StringContains(refreshed.GuidedArrivalText, "Ao chegar: espera 2 s", "edição perdeu semântica de chegada original");
            Equal("Antigo", GuidedChoice3513(s, extra).Name, "edição alterou snapshot anterior");
        }
        private static void TestGuidedPreviewDeleted3513()
        {
            var f = PreviewFlow(); var a = PreviewReaction("A"); a.Then = "switch"; a.Next = PreviewNode("a");
            var b = PreviewReaction("B"); b.Then = "switch"; b.Next = PreviewNode("b");
            var extra = PreviewReaction("Extra"); b.Next.Reactions.Add(extra); a.Next.Reactions.Add(b); f.Reactions.Add(a);
            var s = new FlowPreviewSession(f, PreviewResolver); GuidedTake3513(s, a); GuidedTake3513(s, b); s.GuidedChoose(extra.Id);
            var bookmark = s.CreateBookmark();
            b.Next.Reactions.Remove(extra); var noReaction = new FlowPreviewSession(f, PreviewResolver); noReaction.RestoreBookmark(bookmark);
            Equal(b.Next.Id, noReaction.NodeId, "remover reação desnecessariamente removeu contexto");
            Equal("", noReaction.ReactionId, "reação apagada ressuscitada"); StringContains(noReaction.GuidedNotice, "não está disponível", "remoção silenciosa");
            a.Next.Reactions.Remove(b); var noNode = new FlowPreviewSession(f, PreviewResolver); noNode.RestoreBookmark(bookmark);
            Equal(a.Next.Id, noNode.NodeId, "não voltou ao ancestral válido mais próximo");
            Assert(!noNode.CanPrevious && noNode.ReactionId == "", "topologia removida sobrevive no histórico");
            StringContains(noNode.GuidedNotice, "caixa mais próxima que ainda existe", "fallback sem explicação");
            f.Reactions.Clear(); var onlyMain = new FlowPreviewSession(f, PreviewResolver); onlyMain.RestoreBookmark(bookmark);
            Equal("", onlyMain.NodeId, "todos ancestrais removidos não voltaram ao principal");
        }
        private static void TestGuidedPreviewRecoveryEdited3513()
        {
            Reaction timed, back, global; var f = GuidedRecoveryFixture3513(out timed, out back, out global);
            var s = new FlowPreviewSession(f, PreviewResolver); GuidedTake3513(s, timed); s.GuidedChoose(back.Id); var bookmark = s.CreateBookmark();
            var same = new FlowPreviewSession(f, PreviewResolver); same.RestoreBookmark(bookmark);
            Assert(same.Recovery && GuidedChoice3513(same, global) == null, "restaurar recuperação liberou globais");
            GuidedTake3513(same, back); Assert(same.GuidedChoose(timed.Id) && !same.GuidedCanAdvance, "reabrir prévia zerou contador já consumido");
            timed.StallAfterMinutes = 0;
            var changed = new FlowPreviewSession(f, PreviewResolver); changed.RestoreBookmark(bookmark);
            Assert(!changed.Recovery && GuidedChoice3513(changed, global) != null, "escopo antigo de recuperação sobreviveu à edição");
            timed.StallAfterMinutes = 10; back.Act = "macro"; back.Macro = "invalido.json";
            var invalid = new FlowPreviewSession(f, PreviewResolver); invalid.RestoreBookmark(bookmark);
            Equal("", invalid.NodeId, "restaurou no meio de recuperação agora inválida");
            Equal(timed.Id, invalid.ReactionId, "não indicou entrada inválida para edição");
            Assert(!invalid.GuidedCanAdvance && !invalid.GuidedAdvance(), "edição perigosa autorizou entrada de recuperação");

            f = GuidedRecoveryFixture3513(out timed, out back, out global); f.MaxRecoveries = 2;
            s = new FlowPreviewSession(f, PreviewResolver);
            GuidedTake3513(s, timed); GuidedTake3513(s, back); GuidedTake3513(s, timed); GuidedTake3513(s, back);
            bookmark = s.CreateBookmark(); f.MaxRecoveries = 1;
            var lowered = new FlowPreviewSession(f, PreviewResolver); lowered.RestoreBookmark(bookmark);
            f.MaxRecoveries = 2;
            var raisedAgain = new FlowPreviewSession(f, PreviewResolver); raisedAgain.RestoreBookmark(lowered.CreateBookmark());
            Assert(raisedAgain.GuidedChoose(timed.Id) && !raisedAgain.GuidedCanAdvance,
                "baixar e subir limite apagou uma recuperação já consumida no cenário");
        }
        private static void TestGuidedPreviewBlockedAncestor3513()
        {
            var f = PreviewFlow(); var a = PreviewReaction("A"); a.Then = "switch"; a.Next = PreviewNode("a");
            var b = PreviewReaction("B"); b.Then = "switch"; b.Next = PreviewNode("b");
            var child = PreviewReaction("Filho"); b.Next.Reactions.Add(child); a.Next.Reactions.Add(b); f.Reactions.Add(a);
            var s = new FlowPreviewSession(f, PreviewResolver); GuidedTake3513(s, a); GuidedTake3513(s, b); s.GuidedChoose(child.Id);
            var bookmark = s.CreateBookmark(); string before = Flow.NewSerializer().Serialize(f);
            foreach (string defect in new[] { "off", "incomplete", "corrupt", "missing-response" })
            {
                var changed = f.Clone(); var entry = changed.FindReaction(b.Id);
                if (defect == "off") entry.Off = true;
                if (defect == "incomplete") entry.Images.Clear();
                if (defect == "corrupt") entry.Images[0].Png = "corrompida";
                if (defect == "missing-response") { entry.Act = "macro"; entry.Macro = "missing.json"; }
                var refreshed = new FlowPreviewSession(changed, PreviewResolver); refreshed.RestoreBookmark(bookmark);
                Equal(a.Next.Id, refreshed.NodeId, defect + ": restaurou ramo inalcançável ou voltou além do necessário");
                Equal(b.Id, refreshed.ReactionId, defect + ": não selecionou entrada impedida para explicar/editar");
                Assert(GuidedChoice3513(refreshed, entry) != null && !refreshed.GuidedCanAdvance && !refreshed.GuidedAdvance(), defect + ": entrada impedida permite avançar");
                Assert(!refreshed.GuidedChoose(child.Id) && !refreshed.CanPrevious, defect + ": filho/histórico antigo continuou alcançável");
                StringContains(refreshed.GuidedNotice, "entrada impedida", defect + ": retorno não explicou bloqueio");
                refreshed.Restart(); Assert(refreshed.ReactionId == "", defect + ": reinício conservou seleção de bloqueio");
            }
            var allBlocked = f.Clone(); allBlocked.FindReaction(a.Id).Off = true; allBlocked.FindReaction(b.Id).Off = true;
            var first = new FlowPreviewSession(allBlocked, PreviewResolver); first.RestoreBookmark(bookmark);
            Equal("", first.NodeId, "não voltou antes da primeira entrada impossível");
            Equal(a.Id, first.ReactionId, "selecionou segundo bloqueio, já inalcançável");
            Assert(!first.GuidedCanAdvance, "entrada desligada foi apresentada como ativa");
            first.Restart(); Assert(GuidedChoice3513(first, a) == null, "exceção para editar entrada vazou para exploração nova");
            SameJson(before, Flow.NewSerializer().Serialize(f), "validação de ancestrais alterou fluxo da prova");

            Reaction timed, back, global; var recovery = GuidedRecoveryFixture3513(out timed, out back, out global);
            var active = new FlowPreviewSession(recovery, PreviewResolver); GuidedTake3513(active, timed); active.GuidedChoose(back.Id);
            var recovering = active.CreateBookmark(); timed.StallAfterMinutes = -1;
            var disabled = new FlowPreviewSession(recovery, PreviewResolver); disabled.RestoreBookmark(recovering);
            Equal("", disabled.NodeId, "restaurou recuperação desativada");
            Equal(timed.Id, disabled.ReactionId, "não selecionou recuperação desativada para editar");
            Assert(!disabled.GuidedCanAdvance && !disabled.Recovery, "desativada manteve modo de recuperação");
        }
    }
}
