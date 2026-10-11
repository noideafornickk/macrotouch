using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterBranding3513Tests()
        {
            Run("3.5.13 marca: recurso incorporado conserva transparência e identidade", TestBrandResource3513);
            Run("3.5.13 marca: repaint usa cache limitado e libera imagens", TestBrandCache3513);
            Run("3.5.13 marca: trilho e título usam marca, badges conservam significado", TestBrandSurfaces3513);
            Run("3.5.13 marca: ICO contém seis tamanhos válidos com transparência", TestBrandIco3513);
        }

        private static void TestBrandResource3513()
        {
            using (var stream = typeof(AppBrand).Assembly.GetManifestResourceStream(AppBrand.ResourceName))
            {
                Assert(stream != null, "a compilação não incorporou a marca; dependeria de Downloads");
                using (var image = new Bitmap(stream))
                {
                    Equal(1254, image.Width, "não é o PNG original da marca");
                    Equal(image.Width, image.Height, "marca deformada");
                    Assert(image.GetPixel(0, 0).A == 0 && image.GetPixel(1253, 1253).A == 0, "bordas perderam transparência");
                }
            }
            AppBrand.Release();
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                AppBrand.Paint(g, new Rectangle(0, 0, 32, 32));
                int cyan = 0;
                for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
                {
                    var c = bmp.GetPixel(x, y);
                    if (c.A > 150 && c.G > c.R + 40 && c.B > c.R + 30) cyan++;
                }
                Assert(cyan > 80, "o desenho não contém a nova marca ciano");
                Equal(0, (int)bmp.GetPixel(0, 0).A, "cache pintou fundo opaco");
            }
            AppBrand.Release();
        }

        private static void TestBrandCache3513()
        {
            AppBrand.Release();
            using (var bmp = new Bitmap(100, 100))
            using (var g = Graphics.FromImage(bmp))
            {
                AppBrand.Paint(g, new Rectangle(0, 0, 20, 20));
                var cache = (Dictionary<int, Bitmap>)typeof(AppBrand).GetField("Sizes", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
                var first = cache[20];
                for (int i = 0; i < 20; i++) AppBrand.Paint(g, new Rectangle(0, 0, 20, 20));
                Equal(1, AppBrand.CachedSizeCountForTests, "repaint refez ou não guardou a imagem");
                Assert(ReferenceEquals(first, cache[20]), "repaint alocou imagem apesar de tamanho idêntico");
                for (int side = 21; side < 65; side++) AppBrand.Paint(g, new Rectangle(0, 0, side, side));
                Assert(AppBrand.CachedSizeCountForTests <= 16, "escalas cresceram cache sem limite");
                var original = (Bitmap)typeof(AppBrand).GetField("_source", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
                AppBrand.Release();
                Equal(0, AppBrand.CachedSizeCountForTests, "liberação conservou imagens");
                bool disposed = false;
                try { original.GetPixel(0, 0); } catch (ArgumentException) { disposed = true; }
                Assert(disposed, "liberação não descartou o PNG decodificado");
                AppBrand.Paint(g, new Rectangle(0, 0, 20, 20));
                Equal(1, AppBrand.CachedSizeCountForTests, "reabrir após liberação falhou");
            }
            AppBrand.Release();
        }

        private static void TestBrandSurfaces3513()
        {
            using (var title = new TitleBar { Width = 500 })
            using (var rail = new RailBar { Size = new Size(208, 200), Mode = "pinned" })
            using (var titleImage = new Bitmap(500, title.Height))
            using (var railImage = new Bitmap(208, 200))
            {
                title.ApplyTheme(Theme.Preset("Escuro"));
                rail.ApplyTheme(Theme.Preset("Escuro"));
                AppBrand.Release();
                title.DrawToBitmap(titleImage, new Rectangle(Point.Empty, titleImage.Size));
                Assert(AppBrand.CachedSizeCountForTests > 0, "TitleBar ainda desenha o ponto antigo");
                AppBrand.Release();
                rail.DrawToBitmap(railImage, new Rectangle(Point.Empty, railImage.Size));
                Assert(AppBrand.CachedSizeCountForTests > 0, "Rail ainda desenha o disco antigo");
                AppBrand.Release();
                title.Badge = Icons.Flow;
                title.DrawToBitmap(titleImage, new Rectangle(Point.Empty, titleImage.Size));
                Equal(0, AppBrand.CachedSizeCountForTests, "marca substituiu badge contextual de fluxo");
                title.Badge = "";
                title.ShowAppDot = false;
                title.DrawToBitmap(titleImage, new Rectangle(Point.Empty, titleImage.Size));
                Equal(0, AppBrand.CachedSizeCountForTests, "marca duplicada onde o trilho já a mostra");
            }
            AppBrand.Release();
        }

        private static void TestBrandIco3513()
        {
            string root = Directory.GetParent(Directory.GetParent(AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)).FullName).FullName;
            byte[] bytes = File.ReadAllBytes(Path.Combine(root, "macrotouch.ico"));
            int[] sizes = { 16, 20, 24, 32, 48, 256 };
            using (var stream = new MemoryStream(bytes))
            using (var reader = new BinaryReader(stream))
            {
                Equal((ushort)0, reader.ReadUInt16(), "ICO reservado inválido");
                Equal((ushort)1, reader.ReadUInt16(), "arquivo não é ícone Windows");
                Equal((ushort)sizes.Length, reader.ReadUInt16(), "faltam tamanhos do ícone");
                for (int i = 0; i < sizes.Length; i++)
                {
                    stream.Position = 6 + 16 * i;
                    int w = reader.ReadByte(); if (w == 0) w = 256;
                    int h = reader.ReadByte(); if (h == 0) h = 256;
                    Equal(sizes[i], w, "largura do ICO"); Equal(w, h, "ICO deformado");
                    reader.ReadUInt16(); reader.ReadUInt16();
                    Equal((ushort)32, reader.ReadUInt16(), "ICO perdeu alpha 32-bit");
                    uint length = reader.ReadUInt32(), offset = reader.ReadUInt32();
                    Assert(offset >= 6 + 16 * sizes.Length && offset + length <= bytes.Length, "entrada fora do ICO");
                    using (var frameStream = new MemoryStream(bytes, (int)offset, (int)length))
                    using (var png = new Bitmap(frameStream))
                    {
                        Equal(w, png.Width, "conteúdo diverge do tamanho declarado");
                        Equal(0, (int)png.GetPixel(0, 0).A, "canto do ícone ficou opaco");
                    }
                }
            }
            using (var icon = new Icon(Path.Combine(root, "macrotouch.ico"), 32, 32))
                Equal(32, icon.Width, "Windows/.NET não carrega ICO novo");
        }
    }
}
