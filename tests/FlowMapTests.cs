using System;
using System.Drawing;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.3: the map of the Fluxos page on its own (drawn off the screen).
    internal static partial class RegressionTests
    {
        private static FlowMap CrowdedMap(Size size)
        {
            var map = new FlowMap { Size = size, Dense = true, MainName = "Principal" };
            for (int i = 0; i < Flow.MaxReactions; i++)
                map.Rows.Add(new MapRow
                {
                    Id = "r" + i, Number = i + 1, Name = "Reação com um nome comprido " + (i + 1),
                    Act = "rodar " + new string('W', 30) + " do boss final", Then = "para o fluxo", Stops = true,
                    Mark = RowMark.Warn, Missing = i == 3 ? "falta o clique" : ""
                });
            return map;
        }

        private static void TestFlowMapView()
        {
            // The whole map fitted in little room is under 60%: zooming out
            // there never jumps in (it once went to 60%). 3.5: by hand it goes
            // down to 20% (it stopped at 60%), and never under it.
            using (var map = CrowdedMap(new Size(708, 200)))
            {
                int fitted = map.ZoomPercent;
                Assert(fitted > 20 && fitted < 60, "o mapa de teste coube a " + fitted + "% (entre 20% e 60%, a prova valeria)");
                var middle = new Point(354, 115);
                map.ZoomAt(middle, 1 / 1.15);
                Assert(map.ZoomPercent < fitted, "afastar, abaixo de 60%, não afastou (" + fitted + "% → " + map.ZoomPercent + "%)");
                for (int i = 0; i < 30; i++) map.ZoomAt(middle, 1 / 1.15);
                Equal(20, map.ZoomPercent, "afastar à mão não parou em 20%");
                map.ZoomAt(middle, 1.15);
                Assert(map.ZoomPercent > 20, "aproximar, a 20%, não aproximou");
            }
            // Each row ends inside the map (a long macro name gives way), at
            // 100%, fitted small and at the smallest the page gives it (120
            // high), also with the text of a monitor of another scale (1,5x, where
            // the text is bigger than the map): what it does gives way first, then
            // what comes after; what it does never shows without what comes after;
            // the mark stays.
            foreach (float textScale in new[] { 1f, 1.5f })
                foreach (var size in new[] { new Size(708, 600), new Size(708, 200), new Size(708, 120) })
                {
                    float scaleBefore = Draw.TextScale;
                    Draw.TextScale = textScale;
                    try
                    {
                        using (var map = CrowdedMap(size))
                        using (var bmp = new Bitmap(map.Width, map.Height))
                        {
                            map.DrawToBitmap(bmp, new Rectangle(0, 0, map.Width, map.Height));
                            string at = map.ZoomPercent + "%" + (textScale != 1f ? ", texto x1,5" : "");
                            for (int i = 0; i < map.Rows.Count; i++)
                            {
                                Assert(map.RowRight(i) > FlowMap.CanvasW / 2, "a linha " + (i + 1) + " não foi desenhada (a prova não valeria)");
                                Assert(map.RowRight(i) <= FlowMap.CanvasW, "a " + (i + 1) + "ª linha passa do mapa a " + at + " (" + map.RowRight(i) + " de " + FlowMap.CanvasW + ")");
                                string parts = map.RowParts(i);
                                Assert(!(parts.Contains("act") && !parts.Contains("then")),
                                       "a " + (i + 1) + "ª linha mostrou o que faz sem o que vem depois a " + at + " (" + parts + ")");
                                // The mark stays while it fits (it always does: it is the smallest part).
                                Assert(map.Rows[i].Mark == RowMark.None || parts.Contains("mark"),
                                       "a " + (i + 1) + "ª linha perdeu a marca a " + at + " (" + parts + ")");
                            }
                        }
                    }
                    finally { Draw.TextScale = scaleBefore; }
                }
            // What a reaction still lacks, in the map's few words.
            Equal("falta a imagem", FlowsPage.MissingShort(new Reaction { Act = "clicks" }), "o que falta, sem imagem");
            var withImage = new Reaction { Act = "clicks" };
            withImage.Images.Add(ImageOfSticker(Sticker(30, 20, 5), new Point(0, 0), new Size(100, 100)));
            Equal("falta o clique", FlowsPage.MissingShort(withImage), "o que falta, sem clique");
            withImage.Act = "macro";
            Equal("falta o macro", FlowsPage.MissingShort(withImage), "o que falta, sem macro");
            // On a monitor of another scale than the system's (TextScale), the
            // text of the map and of the marks follows the window, as the boxes.
            float scale = Draw.TextScale;
            try
            {
                Draw.TextScale = 1.25f;
                using (var map = new FlowMap())
                using (var big = map.FontAt(Fonts.Control, 1.0))
                    Assert(Math.Abs(big.SizeInPoints - Fonts.Control.SizeInPoints * 1.25f) < 0.05f, "o texto do mapa não seguiu a escala da janela (" + big.SizeInPoints + " pt)");
                using (var s = PictureMarks.SizeFont())
                using (var n = PictureMarks.NumberFont())
                {
                    Assert(Math.Abs(s.SizeInPoints - 8.5f * 1.25f) < 0.05f, "o tamanho do recorte não seguiu a escala da janela");
                    Assert(Math.Abs(n.SizeInPoints - 9.5f * 1.25f) < 0.05f, "o número do clique não seguiu a escala da janela");
                }
            }
            finally { Draw.TextScale = scale; }
        }
    }
}
