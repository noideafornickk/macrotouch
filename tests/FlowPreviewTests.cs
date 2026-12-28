using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunFlowPreviewTests()
        {
            Run("revisão global: prévia separa prioridades, recorte e macros de outro jogo", TestPreviewScopeAndCrop);
            Run("revisão global: prévia da seleção preserva a volta e respeita entrada desligada", TestPreviewMapSelection);
            Run("revisão global: prévia explica divergência de resolução sem bloquear outra alternativa", TestPreviewDeviceSize);
            Run("3.6 prévia: mapa e painel mostram a alternativa compatível sem misturar o fundo da primeira", TestPreviewImages36);
            Run("prévia offline: snapshot não altera fluxo, macros nem marcas do ensaio", TestPreviewSnapshot);
            Run("prévia offline: resposta temporária e continue não mudam o trecho", TestPreviewTemporaryAction);
            Run("prévia offline: restart reinicia o nó atual; espera não aparece entre ciclos", TestPreviewRestart);
            Run("prévia offline: voltar escolhe ancestral ou principal", TestPreviewBack);
            Run("prévia offline: globais primeiro, exclusões e ramo próprio respeitados", TestPreviewGlobals);
            Run("prévia offline: espera e execução única não inventam outro ciclo", TestPreviewOnceWatch);
            Run("prévia offline: recuperação suspende globais e mantém limite ao voltar", TestPreviewRecovery);
            Run("prévia offline: desativadas, incompletas e imagens ilegíveis não disparam", TestPreviewUnready);
            Run("prévia offline: árvore inválida e macros ausentes falham honestamente", TestPreviewMissing);
            Run("prévia offline: pontos só aparecem dentro do recorte da mesma referência", TestPreviewMarkers);
            Run("prévia offline: histórico limitado e anterior não muda o fluxo", TestPreviewHistory);
            Run("prévia offline: tela, alternativas, layout e fronteira estrutural sem autoridade de input", TestPreviewUi);
        }
        private static void TestPreviewImages36()
        {
            var f = BossFlow35();
            var prize = f.Reactions[2];
            prize.Images[0].RefH = 480;
            var alternative = ImageOfSticker(Sticker(52, 31, 98), new Point(100, 40), new Size(640, 360));
            prize.Images.Add(alternative);
            prize.Act = "clicks";
            prize.ClickRefW = 640;
            prize.ClickRefH = 360;
            prize.Clicks.Add(new ReactionClick { X = 108, Y = 44 });
            var missing = Reaction35("Outra tela sem alternativa", "continue");
            missing.Images[0].RefH = 480;
            f.Reactions.Add(missing);
            WithFlow36(f, true, delegate(MainForm form, FlowsPage page, string path)
            {
                var rec = StillRound(3, delegate { return Backdrop(640, 480, 89); }, DateTime.Now);
                var disk = Flow.Load(path);
                disk.Recording = disk.FindReaction(prize.Id).SourceRecording = rec.Id;
                disk.FindReaction(prize.Id).SourceMs = 1000;
                FlowLibrary.SaveOver(disk, path);
                page.Reload(path);
                PumpFor(30);
                var map = PageField<FlowMap>(page, "_map");
                var first = map.Rows.Find(x => x.Id == prize.Id);
                Assert(first.Thumb.Width == 40 && first.Frame != null, "a foto inicial não tinha fundo da rodada");
                var card = OpenPreview36(page);
                var row = card.PictureOf(prize.Id);
                Equal(52, row.Thumb.Width, "a prévia mostrou a foto que o motor ignora");
                Assert(row.Frame == null && row.Cut == ReactionPhoto.CutOf(alternative), "a alternativa herdou fundo ou recorte da primeira foto");
                Equal(1, row.Clicks.Count, "a prévia perdeu o clique");
                bool warned = false;
                foreach (var item in card.Screens)
                    if (item.Screen.Id == prize.Id) warned = item.Screen.Warn.Contains("Foto 1 ignorada") && item.Screen.Lacks.Length == 0;
                Assert(warned, "o painel não explicou por que mostra a segunda foto");
                Assert(card.PictureOf(missing.Id).Thumb == null, "sem alternativa válida, ficou uma foto descartada");
                ClickControl(PageField<IconButton>(page, "_walkLeave"));
                PumpFor(20);
                Equal(40, map.Rows.Find(x => x.Id == prize.Id).Thumb.Width, "sair da prévia trocou a foto do editor");
            });
        }

        private static void TestPreviewDeviceSize()
        {
            var f = PreviewFlow();
            var card = PreviewReaction("Carta");
            card.Act = "clicks"; card.ClickRefW = 320; card.ClickRefH = 240;
            card.Clicks.Add(new ReactionClick { X = 25, Y = 35 });
            var ok = PreviewReaction("Outra");
            ok.Images[0].RefH = 180;
            var old = PreviewReaction("Somente 4 por 3");
            var mixed = PreviewReaction("Alternativas");
            mixed.Images.Add(ok.Images[0]);
            f.Reactions.AddRange(new[] { card, ok, old, mixed });
            var s = new FlowPreviewSession(f, delegate(string file)
            {
                return new Macro { Target = "emulator", Resolution = "1280x720", Steps = new List<Step> { new Step { X = 10, Y = 25 } } };
            });
            Assert(s.GuidedNotice.Contains("1280x720") && s.GuidedChoose(card.Id) && !s.GuidedCanAdvance, "tamanho errado sem aviso");
            Assert(s.GuidedChoose(ok.Id) && s.GuidedCanAdvance, "perdeu a alternativa compatível");
            Assert(s.GuidedChoose(old.Id) && !s.GuidedAdvance() && s.GuidedUnavailable.Contains("proporção"),
                "a prévia avançou por uma imagem que o motor descarta");
            Assert(s.GuidedChoose(mixed.Id) && s.GuidedCanAdvance && s.GuidedTriggerText.Contains("Foto 1 ignorada"),
                "o recorte incompatível bloqueou a alternativa ou ficou sem aviso");
            Equal(1, s.DisplayImage(s.ReactionOf(mixed.Id)), "o cartão ainda usa o recorte descartado");
            using (var form = new FlowPreviewForm(Theme.Preset("Escuro"), null, s))
                StringContains(form.HintText, "Foto 1 ignorada", "a alternativa descartada não ficou visível");
            var unknown = new FlowPreviewSession(f, delegate
            {
                return new Macro { Target = "emulator", Resolution = "", Steps = new List<Step> { new Step { X = 10, Y = 25 } } };
            });
            Assert(unknown.GuidedChoose(old.Id) && unknown.GuidedCanAdvance, "inferiu uma proporção sem resolução conhecida");
            var large = new FlowPreviewSession(f, delegate
            {
                var pc = PreviewMacro("Jogo");
                pc.WindowWidth = 3840;
                pc.WindowHeight = 2160;
                return pc;
            });
            Assert(large.GuidedChoose(old.Id) && !large.GuidedCanAdvance && large.GuidedUnavailable.Contains("3840×2160"),
                "a janela 4K virou dimensão desconhecida por exceder o limite de fotos");
        }
        private static void TestPreviewMapSelection()
        {
            var f = PreviewFlow();
            var entry = PreviewReaction("Barra do chefe");
            entry.Then = "switch"; entry.Next = PreviewNode("Unidades");
            var card = PreviewReaction("Carta");
            entry.Next.Reactions.Add(card);
            f.Reactions.Add(entry);
            var s = new FlowPreviewSession(f, PreviewResolver);
            s.OpenSelection(entry.Next.Id, card.Id);
            Equal(card.Id, s.ReactionId, "prévia não abriu a carta selecionada");
            Assert(s.ContextSay.Contains("imagem anterior") && s.BackTo(0), "perdeu a condição de entrada ou o caminho de volta");
            Equal(entry.Id, s.ReactionId, "a volta deveria destacar a entrada");
            var general = PreviewReaction("Geral");
            general.Everywhere = true;
            f.Reactions.Add(general);
            f.MainSkipGlobals.Add(general.Id);
            s = new FlowPreviewSession(f, PreviewResolver);
            s.OpenSelection("", general.Id);
            Assert(s.NodeId == entry.Next.Id && s.ReactionId == general.Id && s.GuidedCanAdvance,
                "a seleção da geral suspensa no começo abriu a reação local");
            Assert(s.BackTo(0) && s.ReactionId == entry.Id, "a geral perdeu o caminho real da etapa onde está ativa");
            entry.Next.SkipGlobals.Add(general.Id);
            s = new FlowPreviewSession(f, PreviewResolver);
            s.OpenSelection("", general.Id);
            using (var form = new FlowPreviewForm(Theme.Preset("Escuro"), null, s))
                Assert(s.ReactionId == general.Id && !s.GuidedCanAdvance && form.HintText.Contains("não é olhada na primeira etapa"),
                    "sem etapa disponível, a prévia trocou a reação ou ocultou a suspensão");
            f.Reactions.Remove(general);
            f.MainSkipGlobals.Clear();
            entry.Next.SkipGlobals.Clear();
            entry.Off = true;
            s = new FlowPreviewSession(f, PreviewResolver);
            s.OpenSelection(entry.Next.Id, card.Id);
            Assert(s.NodeId == "" && !s.GuidedCanAdvance && s.ReactionId == entry.Id, "avançou por uma entrada desligada");
            Equal(0, s.InactiveCount, "entrada explicada em cartão foi contada outra vez");
        }
        private static void TestPreviewScopeAndCrop()
        {
            var f = PreviewFlow();
            var other = PreviewReaction("Outro jogo");
            other.Then = "switch"; other.Next = PreviewNode("outro");
            var off = PreviewReaction("Desligada"); off.Off = true;
            var card = PreviewReaction("Carta"); card.Act = "clicks";
            card.ClickRefW = 320; card.ClickRefH = 240;
            card.Clicks.Add(new ReactionClick { X = 27, Y = 39 });
            card.Clicks.Add(new ReactionClick { X = 52, Y = 39 });
            f.Reactions.AddRange(new[] { other, off, card });
            var s = new FlowPreviewSession(f, delegate(string file)
            {
                var m = PreviewResolver(file);
                if (file == other.Next.Macro) m.AppProcess = "outro.exe";
                return m;
            });
            using (var form = new FlowPreviewForm(Theme.Preset("Escuro"), null, s))
            {
                Equal(1, s.InactiveCount, "desligada não contabilizada");
                Equal(2, form.Tiles.Count, "quantidade de opções");
                Assert(!form.Tiles[0].CanAct && form.Tiles[0].Number == 0, "destino incompatível recebeu prioridade");
                Equal(1, form.Tiles[1].Number, "primeira reação válida sem prioridade");
                Equal(1, form.Tiles[1].Clicks.Count, "cliques fora do recorte desenhados");
                Equal(new Point(7, 9), form.Tiles[1].Clicks[0], "posição relativa no recorte");
                form.Choose(card.Id);
                StringContains(form.DecisionText, "1 clique fora do recorte", "clique oculto sem explicação");
            }
        }

        private static Macro PreviewMacro(string name)
        { return new Macro { Name = name, Target = "desktop", AppProcess = "preview.exe", CoordinateMode = "client",
            WindowWidth = 320, WindowHeight = 240, Steps = new List<Step> { new Step { X = 15, Y = 25, DelayAfterMs = 1000 } } }; }
        private static Macro PreviewResolver(string file)
        { return file == "missing.json" || string.IsNullOrEmpty(file) ? null : PreviewMacro(file.Replace(".json", "")); }
        private static Reaction PreviewReaction(string name)
        {
            var r = new Reaction { Name = name, Act = "none" };
            r.Images.Add(new ReactionImage { Png = Sticker(32, 24, 971).ToPngBase64(), W = 32, H = 24, X = 20, Y = 30, RefW = 320, RefH = 240 });
            return r;
        }
        private static Flow PreviewFlow()
        { return new Flow { Name = "Ensaio offline", Main = "inicio.json" }; }
        private static FlowNode PreviewNode(string name)
        { return new FlowNode { Macro = name + ".json" }; }
        private static void PreviewWait(FlowPreviewSession s)
        { Assert(s.Stage == FlowPreviewStage.Macro && s.Next() && s.Stage == FlowPreviewStage.Waiting, "não chegou à espera"); }
        private static void PreviewTake(FlowPreviewSession s, Reaction r)
        {
            Assert(s.Choose(r.Id), "reação não pôde ser escolhida: " + r.Name);
            Assert(s.Next() && s.Next() && s.Next(), "não percorreu gatilho, ação e destino");
        }
        private static FlowPreviewChoice PreviewChoice(FlowPreviewSession s, Reaction r)
        { foreach (var c in s.Choices) if (c.Id == r.Id) return c; return null; }
        private static void TestPreviewSnapshot()
        {
            var f = PreviewFlow(); var r = PreviewReaction("Carta"); r.Checked = "ok"; r.CheckedSig = "assinatura antiga"; f.Reactions.Add(r);
            var m = PreviewMacro("original"); int reads = 0;
            var before = Flow.NewSerializer().Serialize(f);
            var session = new FlowPreviewSession(f, delegate(string file) { reads++; return m; });
            f.Name = "mudou depois"; r.Name = "mudou reação"; r.Images[0].Png = "apagada"; m.Name = "mudou macro"; m.Steps[0].X = 999;
            Equal("Ensaio offline", session.Name, "configuração não foi congelada");
            Assert(session.DisplayMacro.Name == "original" && session.DisplayMacro.Steps[0].Contains("(15, 25)"), "macro ainda é objeto mutável do resolver");
            PreviewWait(session); Assert(session.Choices[0].Name == "Carta" && session.Choices[0].Enabled, "imagem ou nome ainda vêm do original");
            PreviewTake(session, r); session.Previous(); session.Restart(); Equal(1, reads, "navegação releu macro ou salvou cópia");
            // Separate proof at constructor/navigation boundary: compare every
            // serialized field, including invalid stale rehearsal signatures.
            var untouched = PreviewFlow(); var tested = PreviewReaction("Conferida"); tested.Checked = "bad"; tested.CheckedSig = "velha"; untouched.Reactions.Add(tested);
            string raw = Flow.NewSerializer().Serialize(untouched);
            var dry = new FlowPreviewSession(untouched, PreviewResolver); PreviewWait(dry); PreviewTake(dry, tested); dry.Previous(); dry.Restart();
            SameJson(raw, Flow.NewSerializer().Serialize(untouched), "prévia modificou fluxo ou marca de ensaio");
            Assert(before.Length > 0, "amostra vazia");
        }
        private static void TestPreviewTemporaryAction()
        {
            var f = PreviewFlow(); var r = PreviewReaction("Carta"); r.Act = "macro"; r.Macro = "resposta.json"; f.Reactions.Add(r);
            var s = new FlowPreviewSession(f, PreviewResolver); PreviewWait(s);
            Assert(s.Choose(r.Id) && s.Next(), "não mostrou resposta");
            Equal("", s.NodeId, "resposta temporária virou nó"); Equal("resposta", s.DisplayMacro.Name, "não mostrou macro de resposta");
            Assert(s.Next(), "não mostrou destino"); Assert(s.Detail.Contains("de onde foi interrompido") && s.Detail.Contains("Não volta ao Início"), "continue foi explicado como retorno ao início");
            Assert(s.Next(), "continue não avançou"); Equal(FlowPreviewStage.Waiting, s.Stage, "continue repetiu principal");
            Equal("", s.NodeId, "continue trocou contexto");
            Assert(!s.Next(), "espera escolheu reação automaticamente");
        }
        private static void TestPreviewRestart()
        {
            var f = PreviewFlow(); f.MainArriveMs = 5000;
            var into = PreviewReaction("Entrar"); into.Then = "switch"; into.Next = PreviewNode("segundo"); into.Next.ArriveMs = 4000;
            var restart = PreviewReaction("Recomeçar"); restart.Then = "restart"; into.Next.Reactions.Add(restart); f.Reactions.Add(into);
            var s = new FlowPreviewSession(f, PreviewResolver);
            Assert(!s.Detail.Contains("Espera ao chegar"), "espera de chegada aplicada ao início do fluxo");
            PreviewWait(s); PreviewTake(s, into); Equal(into.Next.Id, s.NodeId, "não entrou no segundo");
            Assert(s.Detail.Contains("4 s"), "não explicou espera ao chegar");
            PreviewWait(s); PreviewTake(s, restart); Equal(into.Next.Id, s.NodeId, "restart voltou ao principal");
            Assert(s.Detail.Contains("4 s"), "restart descartou espera de chegada");
            PreviewWait(s); Assert(s.AnotherCycle(), "ciclo manual indisponível");
            Assert(!s.Detail.Contains("Espera ao chegar"), "espera entre ciclos foi inventada");
        }
        private static void TestPreviewBack()
        {
            var f = PreviewFlow(); var a = PreviewReaction("A"); a.Then = "switch"; a.Next = PreviewNode("a");
            var b = PreviewReaction("B"); b.Then = "switch"; b.Next = PreviewNode("b"); a.Next.Reactions.Add(b);
            var back = PreviewReaction("Anterior"); back.Then = "back"; back.BackTo = a.Next.Id; b.Next.Reactions.Add(back);
            var main = PreviewReaction("Principal"); main.Then = "back"; b.Next.Reactions.Add(main); f.Reactions.Add(a);
            var s = new FlowPreviewSession(f, PreviewResolver); PreviewWait(s); PreviewTake(s, a); PreviewWait(s); PreviewTake(s, b); PreviewWait(s);
            PreviewTake(s, back); Equal(a.Next.Id, s.NodeId, "back ignorou ancestral escolhido");
            PreviewWait(s); PreviewTake(s, b); PreviewWait(s); PreviewTake(s, main); Equal("", s.NodeId, "back vazio não voltou ao principal");
        }
        private static void TestPreviewGlobals()
        {
            var f = PreviewFlow(); var local = PreviewReaction("Local"); var global = PreviewReaction("Global"); global.Everywhere = true;
            var branch = PreviewReaction("Abrir ramo"); branch.Everywhere = true; branch.Then = "switch"; branch.Next = PreviewNode("ramo"); branch.Next.SkipGlobals.Add(global.Id);
            var next = PreviewReaction("Mais fundo"); next.Then = "switch"; next.Next = PreviewNode("filho"); branch.Next.Reactions.Add(next);
            f.Reactions.Add(local); f.Reactions.Add(global); f.Reactions.Add(branch);
            var s = new FlowPreviewSession(f, PreviewResolver); PreviewWait(s);
            Equal(global.Id, s.Choices[0].Id, "ordem da árvore ganhou prioridade sobre global");
            PreviewTake(s, branch); PreviewWait(s);
            Assert(PreviewChoice(s, global) == null && PreviewChoice(s, branch) == null && PreviewChoice(s, local) == null, "exclusão, ramo próprio ou contexto local errado");
            PreviewTake(s, next); PreviewWait(s);
            Assert(PreviewChoice(s, branch) == null && PreviewChoice(s, global) != null, "ramo próprio não vale nos descendentes ou exclusão vazou ao filho");
            Assert(!s.Choose(local.Id), "aceitou evento fora do contexto atual");
        }
        private static void TestPreviewOnceWatch()
        {
            var f = PreviewFlow(); f.MainOnce = true; var r = PreviewReaction("Só observar"); r.Then = "switch"; r.Next = new FlowNode { Kind = "watch" }; f.Reactions.Add(r);
            var extra = PreviewReaction("Extra após terminar"); f.Reactions.Add(extra);
            var s = new FlowPreviewSession(f, PreviewResolver); PreviewWait(s);
            Assert(!s.CanCycle && !s.AnotherCycle(), "Once ganhou repetição manual");
            Assert(s.Detail.Contains("execução única"), "Once não foi descrito");
            Assert(s.Choose(extra.Id) && s.Next() && s.Next(), "não mostrou destino do extra");
            Assert(s.Detail.Contains("não será repetido"), "continue afirmou reexecução depois de Once terminar"); s.Next();
            PreviewTake(s, r);
            Equal(FlowPreviewStage.Waiting, s.Stage, "watch executou macro"); Assert(!s.CanCycle && s.DisplayMacro == null, "watch ganhou passos");
        }
        private static void TestPreviewRecovery()
        {
            var f = PreviewFlow(); f.MaxRecoveries = 1;
            var global = PreviewReaction("Extra global"); global.Everywhere = true; f.Reactions.Add(global);
            var timed = PreviewReaction("Travou"); timed.StallAfterMinutes = 10; timed.Then = "switch"; timed.Next = new FlowNode { Kind = "watch" };
            var back = PreviewReaction("Lobby"); back.Then = "back"; timed.Next.Reactions.Add(back); f.Reactions.Add(timed);
            back.Images[0].Png = Sticker(32, 24, 972).ToPngBase64();
            var s = new FlowPreviewSession(f, PreviewResolver); PreviewWait(s); Assert(s.Choose(timed.Id), "recuperação não aparece como cenário");
            Assert(s.Detail.Contains("10 minutos ativos"), "prazo de recuperação omitido"); Assert(s.Next() && s.Next() && s.Next(), "recuperação não navegou");
            Assert(s.Recovery && PreviewChoice(s, global) == null, "global segue ativo dentro da recuperação");
            PreviewTake(s, back); PreviewWait(s); Assert(!s.Recovery && PreviewChoice(s, global) != null, "volta não liberou globais");
            Assert(!PreviewChoice(s, timed).Enabled && !s.Choose(timed.Id), "mais recuperações que o limite");
            s.Restart(); PreviewWait(s); Assert(PreviewChoice(s, timed).Enabled, "reiniciar prévia não reiniciou contador hipotético");
            back.Act = "macro"; back.Macro = "perigoso.json";
            var invalid = new FlowPreviewSession(f, PreviewResolver); PreviewWait(invalid);
            Assert(!PreviewChoice(invalid, timed).Enabled && !invalid.Choose(timed.Id), "prévia aceitou ramo de recuperação que o motor recusa");
        }
        private static void TestPreviewUnready()
        {
            var f = PreviewFlow(); var off = PreviewReaction("Off"); off.Off = true;
            var disabled = PreviewReaction("Recuperação desligada"); disabled.StallAfterMinutes = -1; disabled.Then = "switch"; disabled.Next = new FlowNode { Kind = "watch" };
            var empty = new Reaction { Name = "Sem imagem", Act = "none" };
            var corrupt = PreviewReaction("Corrompida"); corrupt.Images[0].Png = "nao-base64";
            var noClick = PreviewReaction("Clique sem referência"); noClick.Act = "clicks"; noClick.Clicks.Add(new ReactionClick { X = 20, Y = 30 });
            f.Reactions.AddRange(new[] { off, disabled, empty, corrupt, noClick });
            var s = new FlowPreviewSession(f, PreviewResolver); PreviewWait(s);
            Assert(PreviewChoice(s, off) == null && PreviewChoice(s, disabled) == null, "desativadas entram na observação");
            Assert(!PreviewChoice(s, empty).Enabled && !PreviewChoice(s, corrupt).Enabled && !PreviewChoice(s, noClick).Enabled, "dados inválidos tratados como evento válido");
            Assert(!s.Choose(off.Id) && !s.Choose(corrupt.Id) && !s.Next(), "evento inválido escolhido ou espera avançou sozinha");
        }
        private static void TestPreviewMissing()
        {
            var f = PreviewFlow(); f.Main = "missing.json";
            var s = new FlowPreviewSession(f, PreviewResolver); Equal(FlowPreviewStage.Unavailable, s.Stage, "principal ausente virou cena de jogo"); Assert(!s.Next(), "avançou macro ausente");
            f = PreviewFlow(); var r = PreviewReaction("Resposta ausente"); r.Act = "macro"; r.Macro = "missing.json"; f.Reactions.Add(r);
            s = new FlowPreviewSession(f, PreviewResolver); PreviewWait(s); Assert(!PreviewChoice(s, r).Enabled && !s.Choose(r.Id), "resposta ausente simulada como executada");
            var bad = PreviewFlow(); var invalid = PreviewReaction("Sem destino"); invalid.Then = "switch"; bad.Reactions.Add(invalid);
            s = new FlowPreviewSession(bad, PreviewResolver); Equal(FlowPreviewStage.Unavailable, s.Stage, "árvore inválida reparada silenciosamente");
            int calls = 0; bad = PreviewFlow(); bad.Main = "..\\outside.json";
            s = new FlowPreviewSession(bad, delegate(string file) { calls++; return PreviewResolver(file); });
            Equal(0, calls, "nome de macro inválido saiu do limite local");
        }
        private static void TestPreviewMarkers()
        {
            var f = PreviewFlow(); var r = PreviewReaction("Clique"); r.Act = "clicks"; r.ClickRefW = 320; r.ClickRefH = 240;
            r.Clicks.Add(new ReactionClick { X = 21, Y = 31 }); r.Clicks.Add(new ReactionClick { X = 90, Y = 80 }); f.Reactions.Add(r);
            var s = new FlowPreviewSession(f, PreviewResolver); PreviewWait(s); s.Choose(r.Id);
            Equal(0, s.ClickPointsOnCrop(0).Count, "marcou ação antes da tela de ação"); s.Next();
            Equal(1, s.ClickPointsOnCrop(0).Count, "ponto fora do recorte ganhou posição inventada"); Equal(new Point(1, 1), s.ClickPointsOnCrop(0)[0], "coordenadas não são locais ao recorte");
            using (var bmp = s.LoadCurrentImage(0)) Assert(bmp != null && bmp.Width == 32, "não carregou recorte real");
            r.ClickRefW = 640; var mismatch = new FlowPreviewSession(f, PreviewResolver); PreviewWait(mismatch); mismatch.Choose(r.Id); mismatch.Next();
            Equal(0, mismatch.ClickPointsOnCrop(0).Count, "desenhou ponto com referência diferente");
            r.Images[0].W = 31; var damaged = new FlowPreviewSession(f, PreviewResolver); PreviewWait(damaged);
            Assert(!PreviewChoice(damaged, r).Enabled, "dimensão declarada diferente do PNG foi aceita");
        }
        private static void TestPreviewHistory()
        {
            var f = PreviewFlow(); var r = PreviewReaction("Extra"); f.Reactions.Add(r);
            string before = Flow.NewSerializer().Serialize(f);
            var s = new FlowPreviewSession(f, PreviewResolver); PreviewWait(s);
            for (int i = 0; i < 100; i++) PreviewTake(s, r);
            Equal(FlowPreviewSession.HistoryLimit, s.HistoryCount, "histórico cresceu sem limite");
            int count = 0; while (s.Previous()) count++; Equal(FlowPreviewSession.HistoryLimit, count, "Anterior não cobre o histórico retido");
            SameJson(before, Flow.NewSerializer().Serialize(f), "histórico alterou o fluxo"); s.Restart();
            Assert(!s.CanPrevious && s.Stage == FlowPreviewStage.Macro, "reinício não limpa navegação");
        }
        private static void TestPreviewUi()
        {
            foreach (float scale in new[] { 1f, 1.25f, 1.5f })
                AtDpi(96.0 * scale, delegate
                {
                    float oldScale = Draw.TextScale; Draw.TextScale = scale;
                    try
                    {
                        foreach (int width in new[] { 480, 600, 800 })
                            foreach (string themeName in new[] { "Claro", "Escuro" })
                            {
                                var f = PreviewFlow(); f.Name = new string('F', 110); f.LoopMode = "time"; f.MaxMinutes = 525600;
                                var r = PreviewReaction(new string('R', 60)); r.Images.Add(r.Images[0]); f.Reactions.Add(r);
                                var missing = new Reaction { Name = "Não configurada", Act = "macro", Macro = "missing.json" }; f.Reactions.Add(missing);
                                var go = PreviewReaction("Vai ao portal"); go.Then = "switch"; go.Next = PreviewNode("portal"); f.Reactions.Add(go);
                                var session = new FlowPreviewSession(f, PreviewResolver);
                                // The suite still watches windows/exceptions.
                                // Absence of input authority is checked separately
                                // below through every owned method's IL references.
                                using (var form = new FlowPreviewForm(Theme.Preset(themeName), null, session))
                                {
                                    Assert(form.Width <= Screen.PrimaryScreen.WorkingArea.Width && form.Height <= Screen.PrimaryScreen.WorkingArea.Height,
                                           "construtor ultrapassou área útil a " + scale);
                                    Draw.TextScale = scale;
                                    form.ClientSize = new Size(form.LogicalToDeviceUnits(width), form.LogicalToDeviceUnits(500)); form.PerformLayout();
                                    string at = width + "/" + scale + "/" + themeName;
                                    CheckLayout(form, "prévia macro " + at);
                                    // 3.5.15: a tile per picture this box waits for; only the
                                    // way's step comes chosen, never another fork.
                                    Equal(3, form.Tiles.Count, "não oferece imagens enquanto o macro executa");
                                    Assert(string.IsNullOrEmpty(session.ReactionId) || session.IsLineStep(session.ReactionId), "prévia escolheu primeiro fork silenciosamente");
                                    form.Choose(missing.Id);
                                    Assert(!GuidedFollows3513(form), "reação incompleta habilitou navegação");
                                    CallHidden(form, "Follow"); Equal(FlowPreviewStage.Macro, session.Stage, "handler avançou cenário inválido");
                                    Equal(0, session.HistoryCount, "escolha inválida consumiu histórico");
                                    CheckLayout(form, "prévia reação incompleta " + at);
                                    form.Choose(r.Id);
                                    Assert(!OwnVisibleState(form.FollowButton), "continuar aqui ofereceu Seguir para outra caixa");
                                    Equal(FlowPreviewStage.Macro, session.Stage, "seleção fingiu que detectou imagem ou terminou macro");
                                    Equal(0, session.HistoryCount, "seleção criou etapa intermediária");
                                    Assert(form.DecisionText.Contains("| Faz: ") && form.DecisionText.Contains("| Depois: "), "ação e destino não aparecem juntos");
                                    CheckLayout(form, "prévia decisão " + at);
                                    form.Choose(go.Id);
                                    Assert(GuidedFollows3513(form), "a reação que leva a outra caixa não ofereceu Seguir");
                                    ClickControl(form.FollowButton);
                                    Equal(1, session.HistoryCount, "avançar não percorre uma caixa por decisão");
                                    Equal(go.Next.Id, session.NodeId, "Seguir não chegou à caixa de destino");
                                    Assert(string.IsNullOrEmpty(session.ReactionId) || session.IsLineStep(session.ReactionId), "avançar pré-selecionou outra detecção");
                                    StringContains(form.EndText, "Fim do caminho", "a caixa sem reações não disse que o caminho acaba");
                                    CheckLayout(form, "prévia retomada " + at);
                                    Equal(2, form.TrailChips.Count, "o caminho não mostrou as duas caixas");
                                    ClickControl(form.TrailChips[0]);
                                    Equal(0, session.HistoryCount, "o caminho não voltou ao começo");
                                    Equal("Prévia do fluxo", form.Text, "tela sem identificação");
                                    // Short of room the body scrolls; the foot stays.
                                    var body = form.BodyHost;
                                    if (body.MaxOffset > 0) { body.Offset = body.MaxOffset; form.PerformLayout(); CheckLayout(form, "prévia rolada " + at); }
                                    var close = form.CloseButton;
                                    Assert(close.Parent == form && form.ClientRectangle.Contains(close.Bounds) && !close.Bounds.IntersectsWith(body.Bounds), "rodapé não está acessível fora da rolagem");
                                }
                            }
                    }
                    finally { Draw.TextScale = oldScale; }
                });
            foreach (var field in typeof(FlowPreviewSession).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
            {
                Assert(!typeof(IMacroInput).IsAssignableFrom(field.FieldType) && field.FieldType != typeof(Player), "prévia recebeu autoridade de input");
            }
            AssertPreviewOwnIlReadOnly();
            CapturePreviewPictures();
        }
        // This is a structural boundary, not an interception of Windows APIs.
        // Walk every method/constructor of the preview, including compiler-made
        // closures and picture controls. References to other preview methods are
        // covered transitively because all such owned types are scanned. Shared
        // WinForms/chrome, decoding and read-only library loaders are not expanded.
        private static void AssertPreviewOwnIlReadOnly()
        {
            var codes = new Dictionary<short, OpCode>();
            foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Static | BindingFlags.Public))
                if (field.FieldType == typeof(OpCode)) { var code = (OpCode)field.GetValue(null); codes[code.Value] = code; }
            foreach (var type in typeof(FlowPreviewSession).Assembly.GetTypes())
            {
                if (type.Namespace != "MacroTouch" || !type.Name.StartsWith("FlowPreview", StringComparison.Ordinal))
                {
                    // Nested names do not themselves start with FlowPreview.
                    var top = type; while (top.DeclaringType != null) top = top.DeclaringType;
                    // 3.6: nor do the panel's parts of the preview on the map.
                    bool panel = top == typeof(WalkCard) || top == typeof(WalkScreen) || top == typeof(LinesView);
                    if (!panel && (top.Namespace != "MacroTouch" || !top.Name.StartsWith("FlowPreview", StringComparison.Ordinal))) continue;
                }
                var methods = new List<MethodBase>();
                methods.AddRange(type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
                methods.AddRange(type.GetConstructors(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
                foreach (var method in methods)
                {
                    Assert(!method.IsDefined(typeof(System.Runtime.InteropServices.DllImportAttribute), false), "P/Invoke dentro da prévia: " + method);
                    var body = method.GetMethodBody(); if (body == null) continue;
                    byte[] il = body.GetILAsByteArray(); int at = 0;
                    while (at < il.Length)
                    {
                        short value = il[at++];
                        if (value == 0xFE) value = unchecked((short)(0xFE00 | il[at++]));
                        OpCode code; Assert(codes.TryGetValue(value, out code), "opcode desconhecido na auditoria da prévia");
                        int length = 0;
                        switch (code.OperandType)
                        {
                            case OperandType.InlineNone: break;
                            case OperandType.ShortInlineBrTarget: case OperandType.ShortInlineI: case OperandType.ShortInlineVar: length = 1; break;
                            case OperandType.InlineVar: length = 2; break;
                            case OperandType.InlineI8: case OperandType.InlineR: length = 8; break;
                            case OperandType.InlineSwitch: length = 4 + checked(BitConverter.ToInt32(il, at) * 4); break;
                            default: length = 4; break;
                        }
                        if (code.OperandType == OperandType.InlineMethod || code.OperandType == OperandType.InlineField ||
                            code.OperandType == OperandType.InlineType || code.OperandType == OperandType.InlineTok)
                        {
                            var member = method.Module.ResolveMember(BitConverter.ToInt32(il, at),
                                type.IsGenericType ? type.GetGenericArguments() : null,
                                method.IsGenericMethod ? method.GetGenericArguments() : null);
                            var target = member as Type ?? member.DeclaringType;
                            Assert(!PreviewForbiddenMember(target, member.Name), "autoridade proibida na prévia: " + method.DeclaringType.Name + "." + method.Name + " → " + target + "." + member.Name);
                        }
                        at += length;
                        Assert(at <= il.Length, "operando truncado na auditoria da prévia");
                    }
                }
            }
        }
        private static bool PreviewForbiddenMember(Type target, string member)
        {
            if (target == null) return false;
            if (target == typeof(Player) || target == typeof(Native) || typeof(IMacroInput).IsAssignableFrom(target)) return true;
            string name = target.FullName ?? "", ns = target.Namespace ?? "";
            if (ns == "MacroTouch" && (target.Name.StartsWith("Capture", StringComparison.Ordinal) || target.Name.StartsWith("ScreenCapture", StringComparison.Ordinal) ||
                                      target.Name.StartsWith("CameraVision", StringComparison.Ordinal) || target.Name.StartsWith("Adb", StringComparison.Ordinal))) return true;
            if (name == "System.Diagnostics.Process" || ns.StartsWith("System.Net", StringComparison.Ordinal) || ns.StartsWith("System.Reflection", StringComparison.Ordinal)) return true;
            if (target == typeof(System.IO.FileStream)) return true;
            if (target == typeof(File) || target == typeof(Directory))
                return member.StartsWith("Write", StringComparison.Ordinal) || member.StartsWith("Append", StringComparison.Ordinal) || member.StartsWith("Create", StringComparison.Ordinal) ||
                       member.StartsWith("Set", StringComparison.Ordinal) || member == "Delete" || member == "Move" || member == "Replace" || member == "Copy";
            return false;
        }
        private static void CapturePreviewPictures()
        {
            string output = Environment.GetEnvironmentVariable("MT_FOTOS3513");
            if (string.IsNullOrEmpty(output)) output = Environment.GetEnvironmentVariable("MT_FOTOS3512_TOOLS");
            if (string.IsNullOrEmpty(output)) return;
            Directory.CreateDirectory(output);
            var f = PreviewFlow(); f.Name = "Boss Rush · exemplo";
            var card = PreviewReaction("Escolher uma carta"); card.Act = "clicks"; card.ClickRefW = 320; card.ClickRefH = 240;
            card.Clicks.Add(new ReactionClick { X = 91, Y = 99, DelayAfterMs = 800 });
            using (var crop = new Bitmap(260, 120))
            using (var g = Graphics.FromImage(crop))
            {
                g.Clear(Color.FromArgb(24, 32, 42));
                g.DrawString("ESCOLHA UMA CARTA", Fonts.SmallBold, Brushes.White, 15, 12);
                using (var brush = new SolidBrush(Color.FromArgb(45, 73, 86)))
                { g.FillRectangle(brush, 17, 39, 105, 64); g.FillRectangle(brush, 139, 39, 105, 64); }
                g.DrawString("CARTA A", Fonts.BodyBold, Brushes.White, 36, 59);
                g.DrawString("CARTA B", Fonts.BodyBold, Brushes.White, 158, 59);
                card.Images[0] = new ReactionImage { Png = Pixels.FromBitmap(crop).ToPngBase64(), X = 20, Y = 30, W = 260, H = 120, RefW = 320, RefH = 240 };
            }
            f.Reactions.Add(card);
            var enemy = PreviewReaction("Primeiro inimigo"); enemy.Act = "macro"; enemy.Macro = "posicionamento.json";
            enemy.Then = "switch"; enemy.Next = PreviewNode("portal"); f.Reactions.Add(enemy);
            Func<string, Macro> resolver = delegate(string file)
            {
                return PreviewMacro(file == "inicio.json" ? "Início" : file == "posicionamento.json" ? "Colocar unidades" : "Entrar no portal");
            };
            foreach (string themeName in new[] { "Escuro", "Claro" })
            {
                var session = new FlowPreviewSession(f, resolver);
                using (var form = Quiet<FlowPreviewForm>(delegate { return new FlowPreviewForm(Theme.Preset(themeName), null, session); }))
                {
                    form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-20000, -20000);
                    form.Show(); PumpFor(20);
                    Draw.TextScale = 1f;
                    form.ClientSize = new Size(form.LogicalToDeviceUnits(880), form.LogicalToDeviceUnits(680));
                    form.PerformLayout();
                    string theme = themeName == "Escuro" ? "escuro" : "claro";
                    PreviewPictureFile(form, output, "previa-01-agora-" + theme);
                    form.Choose(card.Id);
                    PreviewPictureFile(form, output, "previa-02-decisao-" + theme);
                    form.Choose(enemy.Id);
                    PreviewPictureFile(form, output, "previa-03-caminho-" + theme);
                    ClickControl(form.FollowButton);
                    PreviewPictureFile(form, output, "previa-04-retomada-" + theme);
                }
            }
        }
        private static void PreviewPictureFile(FlowPreviewForm form, string output, string name)
        {
            CheckLayout(form, "foto " + name);
            using (var bitmap = new Bitmap(form.Width, form.Height))
            { form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(Path.Combine(output, name + ".png"), System.Drawing.Imaging.ImageFormat.Png); }
        }
    }
}
