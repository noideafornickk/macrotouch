using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterFlowGuidedUi3513Tests()
        {
            Run("3.5.13 prévia guiada UI: agora, resposta temporária e destino juntos sem completar macro", TestGuidedUiDecision3513);
            Run("3.5.13 prévia guiada UI: miniaturas próprias, alternativas, imagem inválida e descarte", TestGuidedUiImages3513);
            Run("3.5.13 prévia guiada UI: reação inválida não avança mas solicita editor correto", TestGuidedUiInvalidEdit3513);
            Run("3.5.13 prévia guiada UI: diagnóstico recebe seleção exata sem mudar exploração", TestGuidedUiDiagnostic3513);
            Run("3.5.13 prévia guiada UI: Fechar, X e Esc restauram proprietário ofuscado", TestGuidedUiClose3513);
            Run("3.5.13 prévia guiada UI: navegação fixa permanece acessível em janela curta", TestGuidedUiShort3513);
        }

        private static ReactionImage GuidedCrop3513(Color color, int width)
        {
            using (var bitmap = new Bitmap(width, 40))
            using (var g = Graphics.FromImage(bitmap))
            {
                g.Clear(color);
                return new ReactionImage { Png = Pixels.FromBitmap(bitmap).ToPngBase64(), W = width, H = 40,
                    X = 20, Y = 30, RefW = 320, RefH = 240 };
            }
        }

        // Seguir offered and working (3.5.15: it shows only for a reaction that
        // leads to another box, and only when that one can act).
        private static bool GuidedFollows3513(FlowPreviewForm form)
        {
            return OwnVisibleState(form.FollowButton) && form.FollowButton.Enabled;
        }

        // What the decision strip says between two of its parts ("| Faz: " to "| Depois: ").
        private static string GuidedPart3513(string decision, string from, string to)
        {
            int a = decision.IndexOf(from, StringComparison.Ordinal);
            if (a < 0) return "";
            int b = to == null ? -1 : decision.IndexOf(to, a + from.Length, StringComparison.Ordinal);
            return b < 0 ? decision.Substring(a) : decision.Substring(a, b - a);
        }

        private static void TestGuidedUiDecision3513()
        {
            var f = PreviewFlow(); f.MainOnce = true; f.MainArriveMs = 6000;
            var step = PreviewReaction("Barra do boss"); step.Act = "macro"; step.Macro = "Colocar OFC.json";
            step.Then = "switch"; step.Next = PreviewNode("Posi 1 OFC"); step.Next.Once = true; step.Next.ArriveMs = 6000;
            step.Next.Reactions.Add(PreviewReaction("Carta depois do posicionamento")); f.Reactions.Add(step);
            var extra = PreviewReaction("Clique extra"); f.Reactions.Add(extra);
            string before = HistoryJson(f); int reads = 0;
            var s = new FlowPreviewSession(f, delegate(string file) { reads++; return PreviewResolver(file); });
            int initialReads = reads;
            using (var form = new FlowPreviewForm(Theme.Preset("Escuro"), null, s))
            {
                Equal(2, form.Tiles.Count, "condições só aparecem depois de concluir macro");
                // 3.5.15: only the way's step comes chosen (the line the flow
                // takes); any other choice is the person's. Choosing never
                // detects, completes the macro or moves.
                Assert(string.IsNullOrEmpty(s.ReactionId) || s.IsLineStep(s.ReactionId), "escolheu uma reação automaticamente fora do caminho");
                form.Choose(extra.Id);
                form.Choose(step.Id);
                Equal(FlowPreviewStage.Macro, s.Stage, "seleção simulou conclusão/detecção");
                Equal("", s.NodeId, "seleção entrou no destino sem avançar");
                Equal(0, s.HistoryCount, "seleção consumiu histórico");
                string d = form.DecisionText;
                StringContains(GuidedPart3513(d, "| Faz: ", "| Depois: "), "Colocar OFC", "resposta temporária não aparece");
                string after = GuidedPart3513(d, "| Depois: ", null);
                Assert(after.Contains("Posi 1 OFC") && !GuidedPart3513(d, "| Faz: ", "| Depois: ").Contains("Posi 1 OFC"), "destino confundido com macro de resposta: " + d);
                StringContains(after, "1× roda uma vez", "execução única descrita como loop");
                StringContains(after, "6 s ao chegar", "o destino não disse a espera de chegada");
                StringContains(form.NowText, "6 s ao voltar por reação", "espera de retorno aplicada ao começo");
                Assert(!form.NowText.Contains("ao chegar"), "o principal disse espera ao chegar: " + form.NowText);
                Assert(GuidedFollows3513(form), "o passo que leva a outra caixa não ofereceu Seguir");
                form.Choose(extra.Id); form.Choose(step.Id);
                Equal(0, s.HistoryCount, "comparar alternativas mudou histórico");
                ClickControl(form.FollowButton);
                Equal(step.Next.Id, s.NodeId, "um avanço não chegou ao destino");
                Equal(1, s.HistoryCount, "um avanço não corresponde a uma caixa");
                StringContains(form.NowText, "6 s ao chegar", "destino perdeu espera de chegada");
                Equal(1, form.Tiles.Count, "destino não mostra suas condições");
                Equal(2, form.TrailChips.Count, "o caminho não mostrou as duas caixas");
                // The trail's first box: back there, the decision explored still chosen.
                ClickControl(form.TrailChips[0]);
                Equal("", s.NodeId, "o caminho não voltou ao contexto");
                Equal(step.Id, s.ReactionId, "voltar pelo caminho perdeu a decisão explorada");
                Equal(0, s.HistoryCount, "voltar ao começo conservou histórico");
                Equal(1, form.TrailChips.Count, "o caminho conservou a caixa deixada");
            }
            Equal(initialReads, reads, "UI releu arquivos ao navegar");
            Equal(before, HistoryJson(f), "UI alterou fluxo pessoal");
            AssertPreviewOwnIlReadOnly();
        }

        private static void TestGuidedUiImages3513()
        {
            var f = PreviewFlow();
            var red = PreviewReaction("Vermelho"); red.Images.Clear(); red.Images.Add(GuidedCrop3513(Color.Red, 80)); red.Images.Add(GuidedCrop3513(Color.Orange, 90));
            var blue = PreviewReaction("Azul"); blue.Images.Clear(); blue.Images.Add(GuidedCrop3513(Color.Blue, 110));
            var broken = PreviewReaction("PNG danificado"); broken.Images[0].Png = "ilegivel";
            f.Reactions.AddRange(new[] { red, blue, broken });
            var s = new FlowPreviewSession(f, PreviewResolver);
            Bitmap ownedThumb, ownedClose;
            using (var form = new FlowPreviewForm(Theme.Preset("Escuro"), null, s))
            {
                var tiles = new Dictionary<string, FlowPreviewForm.PreviewTile>();
                foreach (var t in form.Tiles) tiles[t.Id] = t;
                Equal(3, tiles.Count, "faltam miniaturas por reação");
                Equal(Color.Red.ToArgb(), tiles[red.Id].Shot.GetPixel(1, 1).ToArgb(), "recorte vermelho trocado");
                Equal(Color.Blue.ToArgb(), tiles[blue.Id].Shot.GetPixel(1, 1).ToArgb(), "recorte azul reutiliza outra reação");
                // 3.5.15: without the recording's photo the tile is the cut itself, said so.
                Assert(!tiles[red.Id].FromPhoto && tiles[red.Id].AtTag.StartsWith("capturada no jogo", StringComparison.Ordinal), "sem a foto da gravação, o cartão fingiu uma: " + tiles[red.Id].AtTag);
                StringContains(tiles[red.Id].AtTag, "2 imagens", "o cartão não disse que a reação tem duas imagens");
                foreach (string cardName in new[] { "_nowCard", "_whenCard", "_strip" })
                {
                    var card = PageField<Card>(form, cardName);
                    Assert(card.InputStyle || card.Alpha >= 184, "card perde legibilidade sobre fotografia: " + cardName);
                }
                Assert(tiles[broken.Id].Shot == null && !tiles[broken.Id].CanAct, "inventou miniatura para PNG danificado");
                StringContains(tiles[broken.Id].Line2, "Nenhuma imagem pôde ser lida", "o cartão do PNG danificado não disse por quê");
                ownedThumb = tiles[red.Id].Shot;
                form.Choose(red.Id);
                StringContains(form.DecisionText, "2 imagens (vale qualquer uma)", "a decisão não disse que vale qualquer uma das imagens");
                ownedClose = PageField<Dictionary<string, Bitmap>>(form, "_crops")["z:" + red.Id];
                Assert(ownedClose != null && !ReferenceEquals(ownedThumb, ownedClose), "recorte e miniatura compartilham propriedade do bitmap");
                Equal(80, ownedClose.Width, "recorte ampliado errado");
                form.ReloadView();
                bool same = false;
                foreach (var t in form.Tiles) if (t.Id == red.Id) same = ReferenceEquals(ownedThumb, t.Shot);
                Assert(same, "atualizar fez outra miniatura (a antiga ficaria sem dono)");
                Equal(red.Id, s.ReactionId, "atualizar mesma reação perdeu a escolha");
                form.Choose(broken.Id);
                Assert(!GuidedFollows3513(form) && !s.GuidedCanAdvance, "imagem inválida virou cenário válido");
                StringContains(form.DecisionText, "Nenhuma imagem pôde ser lida", "a decisão não disse por que a reação não age");
                form.Choose(red.Id);
            }
            AssertGuidedBitmapDisposed3513(ownedThumb, "fechar prévia vazou miniatura");
            AssertGuidedBitmapDisposed3513(ownedClose, "fechar prévia vazou recorte ampliado");
        }

        private static void AssertGuidedBitmapDisposed3513(Bitmap bitmap, string message)
        {
            Assert(bitmap != null, "fixture não carregou bitmap para provar descarte");
            bool disposed = false;
            try { bitmap.GetPixel(0, 0); } catch (ArgumentException) { disposed = true; }
            Assert(disposed, message);
        }

        private static void TestGuidedUiInvalidEdit3513()
        {
            // A reaction that would lead to another box, with its macro gone.
            var f = PreviewFlow(); var r = PreviewReaction("Resposta removida"); r.Act = "macro"; r.Macro = "missing.json";
            r.Then = "switch"; r.Next = PreviewNode("Depois dela"); f.Reactions.Add(r);
            string before = HistoryJson(f);
            var s = new FlowPreviewSession(f, PreviewResolver);
            using (var form = new FlowPreviewForm(Theme.Preset("Escuro"), null, s))
            {
                form.Choose(r.Id);
                var edit = form.EditButton;
                Assert(!GuidedFollows3513(form) && edit.Enabled && OwnVisibleState(edit), "configuração inválida perdeu caminho de correção");
                StringContains(form.DecisionText, "Macro ausente ou ilegível", "não explicou impedimento");
                Assert(!form.Tiles[0].CanAct && form.Tiles[0].Line2.Length > 0, "o cartão não disse que a reação não age");
                ClickControl(form.FollowButton);
                CallHidden(form, "Follow");
                Equal(0, s.HistoryCount, "handler ignorou validação do modelo"); Equal("", s.NodeId, "reação inválida navegou");
                ClickControl(edit);
                Equal(r.Id, form.EditReactionId, "pedido de editor aponta outra reação");
                Equal(DialogResult.OK, form.DialogResult, "editor não recebeu fechamento de navegação");
            }
            Equal(before, HistoryJson(f), "pedido de editar já mudou configuração");
        }

        private static void TestGuidedUiDiagnostic3513()
        {
            var f = PreviewFlow(); var r = PreviewReaction("Selecionada"); f.Reactions.Add(r);
            var s = new FlowPreviewSession(f, PreviewResolver);
            using (var form = new FlowPreviewForm(Theme.Preset("Escuro"), null, s))
            {
                var diagnostic = PageField<IconButton>(form, "_diagnose");
                form.PerformLayout();
                Assert(!OwnVisibleState(diagnostic), "diagnóstico sem handler aparece como botão morto");
                int calls = 0;
                form.InspectRequested = delegate(string reaction, string node)
                { calls++; Equal(r.Id, reaction, "diagnóstico recebeu reação errada"); Equal("", node, "diagnóstico recebeu trecho errado"); };
                form.PerformLayout();
                form.Choose(r.Id);
                Assert(OwnVisibleState(diagnostic), "diagnóstico disponível ficou escondido");
                ClickControl(diagnostic);
                Equal(1, calls, "botão não abriu contexto");
                Equal(0, s.HistoryCount, "diagnosticar alterou caminho explorado"); Equal(r.Id, s.ReactionId, "diagnosticar perdeu seleção");
            }
        }

        private static void TestGuidedUiClose3513()
        {
            bool oldFade = ChromeForm.NoFade; ChromeForm.NoFade = true;
            try
            {
                using (var owner = new ChromeForm { ClientSize = new Size(300, 200), Location = new Point(-20000, -20000), ShowInTaskbar = false })
                {
                    owner.Show(); PumpFor(20);
                    for (int mode = 0; mode < 3; mode++)
                        using (var form = new FlowPreviewForm(Theme.Preset("Escuro"), null, new FlowPreviewSession(PreviewFlow(), PreviewResolver)))
                        {
                            form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-20000, -20000);
                            form.Show(owner); PumpFor(20);
                            Assert(form.FrostedForTests && owner.SmokedForTests, "prévia não ofuscou fundo/proprietário");
                            Assert(!form.AllowMinimize && !form.Bar.ShowMinimize && !form.ShowInTaskbar, "prévia ainda pode se perder minimizada");
                            if (mode == 0) ClickControl(PageField<IconButton>(form, "_close"));
                            else if (mode == 1)
                            {
                                var handler = (EventHandler)typeof(TitleBar).GetField("CloseClicked", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form.Bar);
                                handler(form.Bar, EventArgs.Empty);
                            }
                            else
                            {
                                var command = typeof(FlowPreviewForm).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic);
                                object[] args = { Message.Create(form.Handle, 0x0100, (IntPtr)27, IntPtr.Zero), Keys.Escape };
                                Assert((bool)command.Invoke(form, args), "Esc não foi consumido");
                            }
                            Assert(form.IsDisposed && !owner.SmokedForTests && owner.Visible, "saída deixou janela perdida ou proprietário ofuscado");
                            Assert(form.EditReactionId == null, "fechar normal solicitou editor");
                        }
                    owner.Hide();
                }
            }
            finally { ChromeForm.NoFade = oldFade; }
        }

        private static void TestGuidedUiShort3513()
        {
            foreach (float scale in new[] { 1f, 1.25f, 1.5f })
                AtDpi(96.0 * scale, delegate
                {
                    float old = Draw.TextScale;
                    try
                    {
                        var f = PreviewFlow();
                        var step = PreviewReaction("Passo do caminho"); step.Then = "switch"; step.Next = PreviewNode("Depois"); f.Reactions.Add(step);
                        for (int i = 0; i < 5; i++) f.Reactions.Add(PreviewReaction("Reação " + i));
                        using (var form = new FlowPreviewForm(Theme.Preset("Escuro"), null, new FlowPreviewSession(f, PreviewResolver)))
                        {
                            Draw.TextScale = scale;
                            // As short as it goes (the window's least size).
                            form.ClientSize = new Size(form.LogicalToDeviceUnits(460), form.LogicalToDeviceUnits(360));
                            form.Choose(step.Id);
                            form.PerformLayout();
                            var body = form.BodyHost;
                            Assert(body.MaxOffset > 0 && body.Height > form.LogicalToDeviceUnits(80), "janela curta ficou sem corpo rolável");
                            // Fixed: the title, the way (its boxes), the hint and Fechar.
                            var fixedParts = new List<Control> { form.CloseButton, PageField<Control>(form, "_hint"), PageField<Control>(form, "_title") };
                            foreach (var chip in form.TrailChips) if (OwnVisibleState(chip)) fixedParts.Add(chip);
                            foreach (var control in fixedParts)
                            {
                                string name = control.AccessibleName ?? control.GetType().Name;
                                Assert(control.Parent == form && form.ClientRectangle.Contains(control.Bounds), name + " saiu da janela curta");
                                Assert(!control.Bounds.IntersectsWith(body.Bounds), name + " sobrepôs conteúdo");
                            }
                            var close = form.CloseButton; Rectangle closeBounds = close.Bounds;
                            body.Offset = body.MaxOffset;
                            Equal(closeBounds, close.Bounds, "rolar moveu botão Fechar");
                            Assert(close.Enabled && close.TabStop && !string.IsNullOrEmpty(close.AccessibleName), "saída não acessível pelo teclado");
                            // Seguir lives in the body: the focus (Tab) brings it into view.
                            body.Offset = 0;
                            var follow = form.FollowButton;
                            Assert(GuidedFollows3513(form), "a sonda: o passo do caminho não ofereceu Seguir");
                            typeof(Control).GetMethod("OnGotFocus", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(follow, new object[] { EventArgs.Empty });
                            int top = follow.Top + follow.Parent.Top;
                            Assert(top - body.Offset >= 0 && top + follow.Height - body.Offset <= body.ClientSize.Height,
                                   "o foco em Seguir não o trouxe à vista (topo " + top + ", rolagem " + body.Offset + ", vista " + body.ClientSize.Height + ")");
                            CheckLayout(form, "prévia curta " + scale);
                        }
                    }
                    finally { Draw.TextScale = old; }
                });
        }
    }
}
