using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterManualGuide3525Tests()
        {
            Run("3.5.25 guia: resumo mostra ação humana sem coordenadas e distingue teclas", TestManualGuideSummary3525);
            Run("3.5.25 guia: iniciar editar e trocar foto são pedidos explícitos sem executar", TestManualGuideActions3525);
            Run("3.5.25 guia: barra com ações cabe em 100 a 200 por cento", TestManualGuideLayout3525);
            Run("3.5.25 guia: foto inteira ocupa o cliente desde a preparação e não inventa cliques", TestManualGuideFullFrame3525);
        }

        private static void ClickGuideButton3525(VisualReferenceOverlay guide, string name)
        {
            var button = ReferenceField<IconButton>(guide.BarForTests, name);
            typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(button, new object[] { EventArgs.Empty });
        }

        private static void TestManualGuideSummary3525()
        {
            var steps = new List<Step> {
                new Step { KindValue = StepKind.Hold, Button = "right", X = 719, Y = 312 },
                new Step { KeyVk = 'W', KeyName = "W", KindValue = StepKind.Down },
                new Step { KindValue = StepKind.Swipe, X = 10, Y = 20, X2 = 300, Y2 = 400 }
            };
            using (var guide = new VisualReferenceOverlay(null, steps, (IntPtr)12, 42, new Size(1366, 705), Theme.Preset("Escuro"), ReferenceGuideMode.Steps))
            {
                Equal("Passo 1 de 3 · Segurar botão direito", guide.StepSummary, "resumo ainda exige interpretação de X/Y");
                guide.SelectStep(1);
                Assert(guide.StepSummary.Contains("W") && guide.StepSummary.Contains("sem ponto na tela"), "tecla inventou uma posição espacial");
                guide.SelectStep(2);
                Equal("Passo 3 de 3 · Arrastar com botão esquerdo", guide.StepSummary, "arrasto perdeu ação ou apresenta coordenadas");
                Equal("Todos os passos", ReferenceField<IconButton>(guide.BarForTests, "_scope").Caption, "escopo não explica que pode voltar a todos");
                guide.SetAllSteps(true);
                Equal("Só este passo", ReferenceField<IconButton>(guide.BarForTests, "_scope").Caption, "escopo geral não explica a seleção única");
            }
        }

        private static void TestManualGuideActions3525()
        {
            using (var guide = CombinedGuide(UiReference(), CombinedGuideSteps(), ReferenceGuideMode.Both))
            {
                int starts = 0, edits = 0, photos = 0, selected = -1;
                guide.StartRequested += delegate { starts++; };
                guide.EditStepsRequested += delegate(int index) { edits++; selected = index; };
                guide.ChangePhotoRequested += delegate { photos++; };
                ClickGuideButton3525(guide, "_start"); ClickGuideButton3525(guide, "_edit"); ClickGuideButton3525(guide, "_photo");
                Equal(0, starts + edits + photos, "ação não oferecida disparou pedido");
                guide.SetActions(true, true, true); guide.SelectStep(2);
                ClickGuideButton3525(guide, "_start"); ClickGuideButton3525(guide, "_edit"); ClickGuideButton3525(guide, "_photo");
                Equal(1, starts, "iniciar não chega ao controlador"); Equal(1, edits, "editar não chega ao controlador");
                Equal(2, selected, "editar perdeu o passo selecionado"); Equal(1, photos, "trocar foto não chega ao controlador");
                Assert(!guide.IsDisposed && !guide.TimerEnabledForTests && !guide.MarkersForTests.Editing,
                    "pedido da barra executou, encerrou ou alterou o modo por conta própria");
                Equal("Cancelar", ReferenceField<IconButton>(guide.BarForTests, "_close").Caption, "preparação não oferece cancelamento");
                guide.SetActions(false, false, false);
                Equal("Fechar", ReferenceField<IconButton>(guide.BarForTests, "_close").Caption, "visualização simples manteve confirmação de execução");
                ClickGuideButton3525(guide, "_start"); Equal(1, starts, "iniciar oculto ainda dispara");
                foreach (Control c in guide.BarForTests.Controls)
                {
                    var b = c as IconButton;
                    if (b != null) Assert(!b.FocusOnMouseDown && !b.TabStop, "nova ação rouba o foco do jogo");
                }
            }
            using (var guide = CombinedGuide(UiReference(), null, ReferenceGuideMode.Image))
            {
                int edits = 0; guide.EditStepsRequested += delegate { edits++; };
                guide.SetActions(false, true, true); ClickGuideButton3525(guide, "_edit");
                Equal(0, edits, "foto sem passos oferece editar algo inexistente");
            }
        }

        private static void TestManualGuideLayout3525()
        {
            string qa = Environment.GetEnvironmentVariable("MT_GUIDE_QA_DIR");
            foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
            AtReactionScale3514(scale, delegate
            {
                using (var guide = CombinedGuide(UiReference(), CombinedGuideSteps(), ReferenceGuideMode.Both))
                {
                    guide.SetActions(true, true, true);
                    var bar = guide.BarForTests;
                    Equal("Opacidade da imagem: 30%", ReferenceField<TextLabel>(bar, "_label").Text, "percentual sem contexto");
                    foreach (int width in new[] { 1366, 960 })
                    {
                        bar.LayoutForGuide(width, scale);
                        foreach (Control a in bar.Controls)
                        {
                            Assert(bar.ClientRectangle.Contains(a.Bounds), "controle fora da barra " + scale + "/" + width + ": " + a.AccessibleName);
                            foreach (Control b in bar.Controls)
                                if (!ReferenceEquals(a, b)) Assert(!a.Bounds.IntersectsWith(b.Bounds), "ações sobrepostas em " + scale + "/" + width);
                        }
                        Assert(ReferenceField<IconButton>(bar, "_start").Width > 0 && ReferenceField<IconButton>(bar, "_photo").Width > 0,
                            "layout depende do parent já estar visível para posicionar ações");
                    }
                    if (!string.IsNullOrWhiteSpace(qa))
                    {
                        Assert(Path.IsPathRooted(qa), "MT_GUIDE_QA_DIR precisa ser um caminho absoluto");
                        Directory.CreateDirectory(qa);
                        // The shared renderer gives the bar a real, logically
                        // visible (off-screen/cloaked) HWND and checks for text
                        // pixels before writing; blank DrawToBitmap is not QA.
                        SaveCombinedGuideBarPicture(bar, scale, Path.Combine(qa, "preparacao-barra-" + (int)(scale * 100) + ".png"));
                    }
                }
            });
        }

        private static void TestManualGuideFullFrame3525()
        {
            var size = new Size(1366, 705);
            using (var photo = new Bitmap(size.Width, size.Height))
            {
                using (var g = Graphics.FromImage(photo))
                {
                    g.Clear(Color.DarkBlue);
                    using (var b = new SolidBrush(Color.Red)) g.FillRectangle(b, 0, 0, 100, 100);
                    using (var b = new SolidBrush(Color.Lime)) g.FillRectangle(b, size.Width - 100, 0, 100, 100);
                    using (var b = new SolidBrush(Color.Yellow)) g.FillRectangle(b, 0, size.Height - 100, 100, 100);
                    using (var b = new SolidBrush(Color.Cyan)) g.FillRectangle(b, size.Width - 100, size.Height - 100, 100, 100);
                }
                var reference = VisualReference.FromBitmap(photo, "fixture.exe", "Foto inteira");
                reference.Points.Add(new VisualReferencePoint { Id = "ponto-manual", Name = "Lembrete, não clique", X = size.Width / 2, Y = size.Height / 2 });
                using (var guide = new VisualReferenceOverlay(reference, null, (IntPtr)12, 42, size, Theme.Preset("Escuro"), ReferenceGuideMode.Image))
                using (var decoded = reference.Decode())
                using (var rendered = new Bitmap(guide.ClientSize.Width, guide.ClientSize.Height))
                using (var g = Graphics.FromImage(rendered))
                {
                    Equal(size, guide.ClientSize, "formulário ainda nasce no tamanho padrão em vez da foto inteira");
                    typeof(VisualReferenceOverlay).GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(guide,
                        new object[] { new PaintEventArgs(g, guide.ClientRectangle) });
                    foreach (var point in new[] { new Point(20, 20), new Point(size.Width - 20, 20), new Point(20, size.Height - 20),
                        new Point(size.Width - 20, size.Height - 20), new Point(size.Width / 2, size.Height / 2) })
                        Equal(decoded.GetPixel(point.X, point.Y).ToArgb(), rendered.GetPixel(point.X, point.Y).ToArgb(),
                            "foto não ocupa o quadro inteiro ou lembrete manual se passa por clique em " + point);
                }
            }
        }
    }
}
