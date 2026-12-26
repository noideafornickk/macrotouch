using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterCombinedViewer3523Tests()
        {
            Run("3.5.23 visualizador: modos respeitam imagem ausente e passos ausentes", TestCombinedGuideModes);
            Run("3.5.23 visualizador: passos são cópias, teclas não inventam ponto e números ficam opacos", TestCombinedGuideSnapshot);
            Run("3.5.23 visualizador: editor abre passos sem imagem e mantém erros visíveis", TestCombinedGuideEntry);
            Run("3.5.23 visualizador: barra cabe em DPI 100 a 200 e monitor negativo", TestCombinedGuideLayout);
            Run("3.5.23 visualizador: foto incompatível e dimensões desconhecidas são recusadas", TestCombinedGuideDimensions);
            Run("3.5.23 visualizador: camadas e recursos são liberados mesmo sem foto", TestCombinedGuideResources);
            Run("3.5.23 visualizador: só os botões da barra dispensam pedido explícito de foco", TestCombinedGuideButtonFocus);
        }

        private static void TestCombinedGuideButtonFocus()
        {
            using (var normal = new IconButton()) Assert(normal.FocusOnMouseDown, "botões comuns perderam o foco por clique");
            using (var guide = CombinedGuide(UiReference(), CombinedGuideSteps(), ReferenceGuideMode.Both))
                foreach (Control control in guide.BarForTests.Controls)
                {
                    var button = control as IconButton;
                    if (button != null) Assert(!button.FocusOnMouseDown, "botão passivo pede foco: " + button.AccessibleName);
                }
        }

        private static List<Step> CombinedGuideSteps()
        {
            return new List<Step>
            {
                new Step { X = 40, Y = 40, X2 = 40, Y2 = 40, Path = new List<int> { 5, 10, 0, 40, 40, 20 } },
                new Step { KeyVk = 'W', KeyScan = 0x11, KeyName = "W", KindValue = StepKind.Hold, DurationMs = 1000 },
                new Step { X = 140, Y = 45, X2 = 170, Y2 = 85, KindValue = StepKind.Swipe, DurationMs = 500 }
            };
        }

        private static VisualReferenceOverlay CombinedGuide(VisualReference reference, IList<Step> steps, ReferenceGuideMode mode)
        { return new VisualReferenceOverlay(reference, steps, (IntPtr)12, 42, new Size(200, 120), Theme.Preset("Escuro"), mode); }

        private static void TestCombinedGuideModes()
        {
            using (var stepsOnly = CombinedGuide(null, CombinedGuideSteps(), ReferenceGuideMode.Both))
            {
                Equal(ReferenceGuideMode.Steps, stepsOnly.Mode, "sem foto abriu um modo de imagem vazio");
                Assert(!stepsOnly.SetMode(ReferenceGuideMode.Image) && !stepsOnly.SetMode(ReferenceGuideMode.Both), "foto inexistente foi aceita");
                Assert(!ReferenceField<IconButton>(stepsOnly.BarForTests, "_image").Enabled && !ReferenceField<IconButton>(stepsOnly.BarForTests, "_both").Enabled,
                    "modos sem foto continuam clicáveis");
                Assert(ReferenceField<IconButton>(stepsOnly.BarForTests, "_steps").Enabled, "passos foram bloqueados junto da foto ausente");
            }
            using (var imageOnly = CombinedGuide(UiReference(), null, ReferenceGuideMode.Steps))
            {
                Equal(ReferenceGuideMode.Image, imageOnly.Mode, "foto sem passos abriu modo vazio");
                Assert(!imageOnly.SetMode(ReferenceGuideMode.Steps) && !imageOnly.SetMode(ReferenceGuideMode.Both), "modo com passos inexistentes foi aceito");
            }
            using (var both = CombinedGuide(UiReference(), CombinedGuideSteps(), ReferenceGuideMode.Both))
            {
                foreach (var mode in new[] { ReferenceGuideMode.Image, ReferenceGuideMode.Steps, ReferenceGuideMode.Both })
                    Assert(both.SetMode(mode) && both.Mode == mode, "não mudou para " + mode);
                Assert(!both.SetMode((ReferenceGuideMode)99), "modo desconhecido foi aceito");
            }
        }

        private static void TestCombinedGuideSnapshot()
        {
            var source = CombinedGuideSteps(); var reference = UiReference();
            using (var guide = CombinedGuide(reference, source, ReferenceGuideMode.Both))
            {
                source[0].X = 199; source[0].Path[0] = 199; source.Clear();
                Equal(3, guide.StepsForTests.Count, "guia divide a lista mutável do macro");
                Equal(40, guide.StepsForTests[0].X, "guia divide o passo mutável do macro");
                Equal(5, guide.StepsForTests[0].Path[0], "guia divide o trajeto mutável do macro");
                guide.SelectStep(1);
                Assert(!guide.AllSteps && guide.StepSummary.Contains("W") && guide.StepSummary.Contains("sem ponto na tela"), "tecla ficou sem explicação espacial");
                guide.SelectStep(999); Equal(2, guide.SelectedStep, "navegação saiu da lista");
                guide.SelectStep(-999); Equal(0, guide.SelectedStep, "navegação passou do primeiro");
                guide.SetAllSteps(true); Assert(guide.AllSteps, "não voltou à visão geral");
                guide.SetOpacity(10); Equal(1.0, guide.MarkersForTests.Opacity, "foto fraca deixou números fracos");
                guide.SetOpacity(70); Equal(1.0, guide.MarkersForTests.Opacity, "foto forte alterou opacidade dos números");
                Assert(guide.MarkersForTests.GuidePreview && !guide.MarkersForTests.Editing, "visualizador entrou no modo de edição");
                var cp = (CreateParams)typeof(OverlayForm).GetProperty("CreateParams", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(guide.MarkersForTests, null);
                Assert((cp.ExStyle & Native.WS_EX_TRANSPARENT) != 0 && (cp.ExStyle & Native.WS_EX_NOACTIVATE) != 0, "camada de números intercepta cliques ou foco");
            }
        }

        private static void TestCombinedGuideEntry()
        {
            int calls = 0; VisualReference received = UiReference();
            using (var editor = new VisualReferenceForm(null, null, delegate(VisualReference image) { calls++; received = image; }, "Macro sem foto"))
            {
                Assert(!ReferenceField<IconButton>(editor, "_guide").Enabled, "editor sem imagem nem passos habilitou guia");
                editor.GuideSteps = CombinedGuideSteps();
                Assert(ReferenceField<IconButton>(editor, "_guide").Enabled, "macro antigo sem foto não consegue mostrar passos");
                editor.ShowGuideForCurrent();
                Equal(1, calls, "guia não abriu sem foto"); Assert(received == null, "editor inventou uma foto para o macro antigo");
                Assert(!editor.Changed && editor.Result == null, "apenas visualizar salvou o documento");
                editor.GuideSteps = null;
                Assert(!ReferenceField<IconButton>(editor, "_guide").Enabled, "lista removida deixou guia habilitado");
            }
            using (var editor = new VisualReferenceForm(UiReference(), null, delegate { throw new InvalidOperationException("janela de teste indisponível"); }, "Falha"))
            {
                editor.ShowGuideForCurrent();
                Assert(ReferenceField<TextLabel>(editor, "_status").Text.Contains("janela de teste indisponível"), "erro ao abrir sumiu sem explicação");
                Assert(!editor.Changed, "falha ao mostrar guia alterou referência");
            }
        }

        private static void TestCombinedGuideLayout()
        {
            string qa = Environment.GetEnvironmentVariable("MT_GUIDE_QA_DIR");
            foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
            AtReactionScale3514(scale, delegate
            {
                using (var bar = new ReferenceGuideBar(Theme.Preset("Escuro")))
                {
                    bar.SetState(ReferenceGuideMode.Both, true, 123, 12, true, 30, "Passo 13/123 · Clique direito · 150, 400");
                    foreach (int width in new[] { 1366, 960 })
                    {
                        bar.LayoutForGuide(width, scale);
                        foreach (Control c in bar.Controls)
                            Assert(bar.ClientRectangle.Contains(c.Bounds), scale + "/" + width + ": controle fora da barra: " + c.GetType().Name);
                        foreach (Control a in bar.Controls)
                            foreach (Control b in bar.Controls)
                                if (!ReferenceEquals(a, b)) Assert(!a.Bounds.IntersectsWith(b.Bounds), "controles sobrepostos na barra: " + scale + "/" + width);
                        var placed = ReferenceGuideBar.Placement(new Rectangle(-1300, 25, 1200, 650), new Rectangle(-1366, 0, 1366, 728), bar.Size);
                        Assert(new Rectangle(-1366, 0, 1366, 728).Contains(placed), "barra saiu do monitor negativo");
                    }
                    if (!string.IsNullOrWhiteSpace(qa))
                    {
                        Assert(Path.IsPathRooted(qa), "MT_GUIDE_QA_DIR precisa ser um caminho absoluto");
                        Directory.CreateDirectory(qa);
                        SaveCombinedGuideBarPicture(bar, scale, Path.Combine(qa, "barra-" + (int)(scale * 100) + ".png"));
                    }
                }
            });
        }

        private static void SaveCombinedGuideBarPicture(ReferenceGuideBar bar, float scale, string path)
        {
            // DrawToBitmap omits children whose parent has never been shown.
            // Give this fixture a real, logically visible HWND without putting
            // pixels or focus on the user's desktop. ShowWithoutActivation is
            // also the production toolbar's contract.
            bool quiet = ChromeForm.QuietForTests;
            ChromeForm.QuietForTests = true;
            try
            {
                bar.StartPosition = FormStartPosition.Manual;
                bar.Location = new Point(-6000, -6000); bar.Opacity = 0;
                Native.TrySetCloaked(bar.Handle, true); bar.Show(); PumpFor(40);
                bar.LayoutForGuide(1366, scale); bar.PerformLayout(); bar.Update(); PumpFor(20);
                Assert(bar.Visible, "barra de QA não ficou logicamente visível");
                var summary = ReferenceField<TextLabel>(bar, "_summary");
                Assert(summary.Visible, "resumo não está visível na renderização da barra");
                using (var image = new Bitmap(bar.ClientSize.Width, bar.ClientSize.Height))
                {
                    bar.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                    AssertReferencePicture(image, false, Path.GetFileName(path));
                    int textPixels = 0;
                    for (int y = Math.Max(0, summary.Top); y < Math.Min(image.Height, summary.Bottom); y++)
                        for (int x = Math.Max(0, summary.Left); x < Math.Min(image.Width, summary.Right); x++)
                        {
                            var pixel = image.GetPixel(x, y);
                            if (pixel.R > 100 && pixel.G > 100 && pixel.B > 100) textPixels++;
                        }
                    Assert(textPixels >= 20, "a captura da barra não contém o texto do resumo; PNG vazio não valida layout");
                    image.Save(path, ImageFormat.Png);
                }
            }
            finally { bar.Hide(); ChromeForm.QuietForTests = quiet; }
        }

        private static void TestCombinedGuideDimensions()
        {
            bool refused = false;
            try { using (var guide = new VisualReferenceOverlay(UiReference(), CombinedGuideSteps(), (IntPtr)12, 42, new Size(400, 240), null, ReferenceGuideMode.Both)) { } }
            catch (InvalidDataException) { refused = true; }
            Assert(refused, "foto foi esticada para outro tamanho dos passos");
            refused = false;
            try { using (var guide = new VisualReferenceOverlay(null, CombinedGuideSteps(), (IntPtr)12, 42, Size.Empty, null, ReferenceGuideMode.Steps)) { } }
            catch (ArgumentException) { refused = true; }
            Assert(refused, "dimensões gravadas ausentes foram aceitas");
        }

        private static void TestCombinedGuideResources()
        {
            var guide = CombinedGuide(null, CombinedGuideSteps(), ReferenceGuideMode.Steps);
            guide.Dispose(); guide.Dispose();
            Assert(guide.ResourcesReleasedForTests && !guide.TimerEnabledForTests, "fechar sem foto deixou barra/camadas/temporizador vivos");
        }
    }
}
