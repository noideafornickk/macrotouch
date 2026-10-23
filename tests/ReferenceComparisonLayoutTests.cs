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
        private static void RegisterReferenceComparisonLayoutTests()
        {
            Run("enquadramento UI: comparacao recusa imagem excessiva antes de duplicar e libera copias", TestReferenceComparisonImageBounds);
            Run("enquadramento UI: comparacao e referencia cabem na tela fisica 1366x728 em 100/125/150/200", TestReferenceComparisonPhysicalLayout);
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MT_REFERENCE_QA")))
                Run("enquadramento UI: imagens QA sinteticas em janelas ocultas sem ativacao", TestReferencePictures);
        }

        private static T ReferenceField<T>(object instance, string name)
        {
            return (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(instance);
        }

        private static Bitmap ReferenceScene()
        {
            var image = new Bitmap(800, 500);
            using (var g = Graphics.FromImage(image))
            {
                g.Clear(Color.FromArgb(25, 37, 46));
                using (var pen = new Pen(Color.FromArgb(74, 102, 115), 2))
                {
                    for (int y = 75; y < 500; y += 50) g.DrawLine(pen, 0, y, 800, y);
                    for (int x = -400; x < 1000; x += 80) g.DrawLine(pen, x, 0, x + 350, 500);
                }
                using (var path = new Pen(Color.FromArgb(194, 162, 101), 12))
                { g.DrawLine(path, 50, 420, 520, 420); g.DrawLine(path, 520, 420, 520, 130); g.DrawLine(path, 520, 130, 760, 130); }
                using (var brush = new SolidBrush(Color.FromArgb(66, 146, 138)))
                { g.FillRectangle(brush, 90, 75, 80, 65); g.FillRectangle(brush, 630, 330, 90, 95); }
                using (var brush = new SolidBrush(Color.FromArgb(210, 231, 239)))
                    g.DrawString("Cenário sintético · nenhuma foto pessoal", Fonts.Body, brush, new PointF(18, 18));
            }
            return image;
        }

        private static VisualReference ComparisonReference(Bitmap image)
        {
            var reference = VisualReference.FromBitmap(image, "Game.exe", "Frente do portal");
            reference.Points.Add(new VisualReferencePoint { Name = "Unidade perto da curva", X = 450, Y = 350 });
            reference.Points.Add(new VisualReferencePoint { Name = "Unidade no caminho", X = 330, Y = 260 });
            return reference;
        }

        private static void TestReferenceComparisonImageBounds()
        {
            Assert(!ReferenceComparisonForm.CurrentImageAllowed(new Size(int.MaxValue, int.MaxValue)), "overflow deixou imagem extrema passar");
            Assert(!ReferenceComparisonForm.CurrentImageAllowed(new Size(VisualReference.MaxSide + 1, 2)), "limite por lado nao e verificado");
            Assert(!ReferenceComparisonForm.CurrentImageAllowed(new Size(3000, 3000)), "limite total de pixels nao e verificado");
            Assert(!ReferenceComparisonForm.CurrentImageAllowed(Size.Empty), "imagem vazia foi aceita");
            Assert(ReferenceComparisonForm.CurrentImageAllowed(new Size(1366, 705)), "foto comum foi recusada");
            var reference = UiReference();
            using (var tooWide = new Bitmap(VisualReference.MaxSide + 1, 2))
            {
                bool rejected = false;
                try { using (var form = new ReferenceComparisonForm(reference, tooWide)) { } }
                catch (ArgumentException ex) { rejected = ex.ParamName == "current"; }
                Assert(rejected, "construtor nao aplicou a guarda de tamanho antes da copia");
                tooWide.SetPixel(0, 0, Color.Red);
            }
            using (var picture = ReferenceScene())
            {
                var form = new ReferenceComparisonForm(ComparisonReference(picture), picture);
                var owned = ReferenceField<Bitmap>(form, "_currentImage");
                Assert(!ReferenceEquals(owned, picture), "comparacao tomou ownership da foto do chamador");
                form.Dispose(); form.Dispose();
                Assert(ReferenceField<Bitmap>(form, "_currentImage") == null && ReferenceField<Bitmap>(form, "_referenceImage") == null, "descarte nao liberou as fotos da comparacao");
                picture.SetPixel(0, 0, Color.Red);
            }
        }

        private static void TestReferenceComparisonPhysicalLayout()
        {
            foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
            AtReactionScale3514(scale, delegate
            {
                using (var picture = ReferenceScene())
                {
                    var reference = ComparisonReference(picture);
                    using (var compare = new ReferenceComparisonForm(reference, picture))
                    {
                        compare.MinimumSize = Size.Empty;
                        // Physical desktop size stays the same: increasing DPI
                        // must not silently grant a twice-as-tall test screen.
                        compare.ClientSize = new Size(1330, 692);
                        compare.PerformLayout();
                        var body = ReferenceField<ScrollHost>(compare, "_body");
                        var close = ReferenceField<IconButton>(compare, "_close");
                        var photo = ReferenceField<Control>(compare, "_left");
                        var report = ReferenceField<Card>(compare, "_reportCard");
                        Assert(body.Height >= 300, scale + ": o cabecalho tomou o viewport das fotos (" + body.Height + " px)");
                        Assert(body.Bottom < close.Top, scale + ": conteudo cobre as acoes de fechar");
                        Assert(ReferenceField<Control>(compare, "_notice").Parent == body.Content && ReferenceField<Control>(compare, "_mode").Parent == body.Content,
                               "o cabecalho detalhado deixou de rolar com as fotos");
                        foreach (Control c in compare.Controls)
                            Assert(compare.ClientRectangle.Contains(c.Bounds), scale + ": controle fora da janela " + c.GetType().Name);
                        foreach (Control c in body.Content.Controls)
                            Assert(body.Content.ClientRectangle.Contains(c.Bounds), scale + ": controle fora do conteudo rolavel " + c.GetType().Name);
                        body.Reveal(photo);
                        Assert(photo.Bottom + body.Content.Top > 0 && photo.Top + body.Content.Top < body.Height, "foto nao pode ser alcancada pela rolagem");
                        body.Reveal(report);
                        Assert(report.Top + body.Content.Top < body.Height && body.Offset <= body.MaxOffset, "relatorio nao pode ser alcancado");
                    }
                    using (var editor = new VisualReferenceForm(reference, null, null, "Frente do portal"))
                    {
                        editor.MinimumSize = Size.Empty;
                        editor.ClientSize = new Size(1330, 692); editor.PerformLayout();
                        var body = ReferenceField<ScrollHost>(editor, "_body");
                        var close = ReferenceField<IconButton>(editor, "_cancel");
                        Assert(body.Height >= 200 && body.Bottom < close.Top, scale + ": referencia perdeu viewport ou sobrepos rodape");
                        foreach (Control c in editor.Controls)
                            Assert(editor.ClientRectangle.Contains(c.Bounds), scale + ": controle de referencia saiu da tela fisica");
                    }
                }
            });
        }

        private static void TestReferencePictures()
        {
            string root = Environment.GetEnvironmentVariable("MT_REFERENCE_QA");
            Assert(Path.IsPathRooted(root), "MT_REFERENCE_QA precisa ser um caminho absoluto");
            string output = Path.Combine(Path.GetFullPath(root), "enquadramento-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(output);
            bool noFade = ChromeForm.NoFade, quiet = ChromeForm.QuietForTests;
            ChromeForm.NoFade = true; ChromeForm.QuietForTests = true;
            try
            {
                foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
                AtReactionScale3514(scale, delegate
                {
                    using (var picture = ReferenceScene())
                    {
                        var reference = ComparisonReference(picture);
                        string suffix = ((int)Math.Round(scale * 100)).ToString();
                        using (var editor = new VisualReferenceForm(reference, null, null, "Frente do portal · referência visual"))
                        {
                            editor.MinimumSize = Size.Empty; editor.ClientSize = new Size(1330, 692); editor.PerformLayout();
                            SaveReferencePicture(editor, Path.Combine(output, "referencia-" + suffix + ".png"), true);
                        }
                        using (var compare = new ReferenceComparisonForm(reference, picture))
                        {
                            compare.MinimumSize = Size.Empty; compare.ClientSize = new Size(1330, 692); compare.PerformLayout();
                            SaveReferencePicture(compare, Path.Combine(output, "comparacao-inicio-" + suffix + ".png"), false);
                            var body = ReferenceField<ScrollHost>(compare, "_body");
                            body.Reveal(ReferenceField<Control>(compare, "_left"));
                            SaveReferencePicture(compare, Path.Combine(output, "comparacao-fotos-" + suffix + ".png"), true);
                        }
                    }
                });
            }
            finally { ChromeForm.NoFade = noFade; ChromeForm.QuietForTests = quiet; }
        }

        private static void SaveReferencePicture(Form form, string path, bool requirePhoto)
        {
            // WinForms skips invisible child controls in DrawToBitmap. Show
            // with zero opacity, a cloaked/off-screen HWND and QuietForTests:
            // controls become logically visible without presenting or focusing
            // this test window on the user's desktop.
            if (!form.Visible)
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-6000, -6000);
                form.Opacity = 0;
                Native.TrySetCloaked(form.Handle, true);
                form.Show();
                PumpFor(40);
                form.MinimumSize = Size.Empty;
                form.ClientSize = new Size(1330, 692);
            }
            form.PerformLayout(); form.Update(); PumpFor(20);
            using (var image = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
            {
                form.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                AssertReferencePicture(image, requirePhoto, Path.GetFileName(path));
                image.Save(path, ImageFormat.Png);
            }
        }

        private static void AssertReferencePicture(Bitmap image, bool requirePhoto, string context)
        {
            var colors = new HashSet<int>();
            int photoSamples = 0;
            for (int y = 4; y < image.Height - 4; y += 4)
                for (int x = 4; x < image.Width - 4; x += 4)
                {
                    var c = image.GetPixel(x, y);
                    // Quantization excludes tiny antialias noise around an
                    // otherwise empty window from passing the content check.
                    colors.Add((c.R / 16 << 8) | (c.G / 16 << 4) | c.B / 16);
                    bool gold = Math.Abs(c.R - 194) < 12 && Math.Abs(c.G - 162) < 12 && Math.Abs(c.B - 101) < 12;
                    bool teal = Math.Abs(c.R - 66) < 12 && Math.Abs(c.G - 146) < 12 && Math.Abs(c.B - 138) < 12;
                    if (gold || teal) photoSamples++;
                }
            Assert(colors.Count >= 12, context + ": screenshot vazio ou sem os controles (" + colors.Count + " cores)");
            if (requirePhoto) Assert(photoSamples >= 8, context + ": foto sintetica nao apareceu no viewport; a captura nao comprova o layout");
        }
    }
}
