using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterTrashIcons3514Tests()
        {
            Run("3.5.14 lixeira: glyph segue Danger em temas, DPI e estados sem mudar texto", TestTrashInk3514);
            Run("3.5.14 lixeira: trocar para pasta retira vermelho sem deixar estado antigo", TestTrashSwap3514);
            Run("3.5.14 lixeira: tema trocado e Danger preenchido conservam contraste", TestTrashTheme3514);
        }

        // Paint directly on a local bitmap: no desktop capture, visible form,
        // input injection or focus change is needed for these colour checks.
        private sealed class TrashPaint3514 : IconButton
        {
            internal void State(bool hover, bool down)
            {
                Hover = hover;
                typeof(IconButton).GetField("_down", Hidden).SetValue(this, down);
            }

            internal Bitmap Picture(Theme theme)
            {
                ApplyTheme(theme);
                var result = new Bitmap(Width, Height);
                using (var g = Graphics.FromImage(result))
                {
                    g.Clear(theme.Background);
                    OnPaint(new PaintEventArgs(g, ClientRectangle));
                }
                return result;
            }
        }

        private static Rectangle TrashArea3514(IconButton button)
        {
            return new Rectangle(string.IsNullOrEmpty(button.Caption)
                ? (button.Width - 16) / 2 : IconButton.SidePadding, (button.Height - 16) / 2, 16, 16);
        }

        private static void AssertTrashInk3514(TrashPaint3514 button, Theme theme, Bitmap actual, string context)
        {
            var area = TrashArea3514(button);
            Color expectedInk = button.Role == ButtonRole.Danger ? Color.White : theme.Danger;
            if (!button.Enabled) expectedInk = Theme.Blend(expectedInk, theme.Background, 0.5);
            // The icon is inside a flat button surface. Its top-left pixel is
            // outside all Trash strokes, so the reference uses that exact
            // surface in every role/hover/disabled state.
            using (var expected = new Bitmap(area.Width, area.Height))
            using (var g = Graphics.FromImage(expected))
            {
                g.Clear(actual.GetPixel(area.X, area.Y));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Icons.Paint(g, Icons.Trash, new Rectangle(Point.Empty, area.Size), expectedInk);
                int strokes = 0;
                for (int y = 0; y < area.Height; y++) for (int x = 0; x < area.Width; x++)
                {
                    var wanted = expected.GetPixel(x, y);
                    if (wanted.ToArgb() != actual.GetPixel(area.X + x, area.Y + y).ToArgb())
                        Assert(false, context + ": cor de glyph divergente em " + x + "," + y);
                    if (wanted.ToArgb() != actual.GetPixel(area.X, area.Y).ToArgb()) strokes++;
                }
                Assert(strokes > 20, context + ": referência não desenhou a lixeira");
            }
        }

        private static void SameOutsideTrash3514(Bitmap a, Bitmap b, Rectangle area, string context)
        {
            Equal(a.Size, b.Size, context + ": tamanho mudou");
            for (int y = 0; y < a.Height; y++) for (int x = 0; x < a.Width; x++)
                if (!area.Contains(x, y) && a.GetPixel(x, y).ToArgb() != b.GetPixel(x, y).ToArgb())
                    Assert(false, context + ": texto, hint, fundo ou borda mudou junto do glyph");
        }

        private static void TestTrashInk3514()
        {
            foreach (string name in Theme.PresetNames)
            foreach (int dpi in new[] { 96, 120, 144 })
                AtDpi(dpi, delegate
                {
                    var theme = Theme.Preset(name);
                    foreach (ButtonRole role in Enum.GetValues(typeof(ButtonRole)))
                    foreach (bool enabled in new[] { true, false })
                    foreach (bool hover in new[] { false, true })
                    foreach (bool down in new[] { false, true })
                    using (var button = new TrashPaint3514
                    {
                        Icon = Icons.Trash, Caption = "Remover", Hint = "Del", Role = role,
                        CaptionFont = Fonts.Control, Size = new Size(220 * dpi / 96, 36 * dpi / 96),
                        Enabled = enabled, AccessibleName = "Mandar para a Lixeira"
                    })
                    {
                        button.State(hover, down);
                        string context = name + "/" + dpi + "/" + role + "/" + enabled + "/" + hover + "/" + down;
                        using (var actual = button.Picture(theme))
                        {
                            AssertTrashInk3514(button, theme, actual, context);
                            // A non-destructive glyph keeps the same role and
                            // typography. Only the pixels of the icon differ.
                            button.Icon = Icons.Folder;
                            using (var normal = button.Picture(theme))
                                SameOutsideTrash3514(actual, normal, TrashArea3514(button), context);
                        }
                        Equal(role, button.Role, context + ": pintura alterou o papel do botão");
                        Equal(enabled, button.Enabled, context + ": pintura alterou disponibilidade");
                        Equal("Mandar para a Lixeira", button.AccessibleName, context + ": nome acessível mudou");
                        Assert(button.TabStop, context + ": botão saiu da navegação por teclado");
                    }
                });
        }

        private static void TestTrashSwap3514()
        {
            var theme = Theme.Preset("Meia-noite");
            foreach (bool captioned in new[] { true, false })
            foreach (bool enabled in new[] { true, false })
            using (var button = new TrashPaint3514
            {
                Icon = Icons.Folder, Caption = captioned ? "Lixeira" : "", Role = ButtonRole.Ghost,
                CaptionFont = Fonts.Control, Enabled = enabled, Size = new Size(captioned ? 180 : 36, 36)
            })
            {
                button.State(true, false);
                using (var folderBefore = button.Picture(theme))
                {
                    button.Icon = Icons.Trash;
                    using (var trash = button.Picture(theme))
                    {
                        AssertTrashInk3514(button, theme, trash, "Folder -> Trash");
                        SameOutsideTrash3514(folderBefore, trash, TrashArea3514(button), "Folder -> Trash");
                        Assert(!SamePixels(folderBefore, trash), "a troca não desenhou outro glyph");
                    }
                    button.Icon = Icons.Folder;
                    using (var folderAfter = button.Picture(theme))
                        Assert(SamePixels(folderBefore, folderAfter), "Folder reteve a tinta vermelha da Lixeira");
                }
            }
        }

        private static void TestTrashTheme3514()
        {
            using (var button = new TrashPaint3514 { Icon = Icons.Trash, Size = new Size(36, 36) })
            {
                var dark = Theme.Preset("Escuro");
                var custom = Theme.Resolve(new Settings { ThemeName = "Claro", BackgroundHex = "#F2F0E8" });
                custom.Danger = Theme.Darken(custom.Danger, 0.18);
                foreach (var theme in new[] { dark, custom, dark })
                {
                    button.Role = ButtonRole.Neutral;
                    using (var image = button.Picture(theme)) AssertTrashInk3514(button, theme, image, "tema trocado");
                    button.Role = ButtonRole.Danger;
                    using (var image = button.Picture(theme)) AssertTrashInk3514(button, theme, image, "vermelho preenchido precisa glyph branco");
                    button.Enabled = false;
                    using (var image = button.Picture(theme)) AssertTrashInk3514(button, theme, image, "Danger desativado atenua branco");
                    button.Enabled = true;
                }
            }
        }
    }
}
