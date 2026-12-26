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
        private static void RegisterSlotRename3524Tests()
        {
            Run("3.5.24 Controle renomear: lápis dispara só renomeação e funciona por teclado", TestSlotRename3524Action);
            Run("3.5.24 Controle renomear: vazio, indisponível e pai desativado não permitem renomear", TestSlotRename3524Availability);
            Run("3.5.24 Controle renomear: nome, lápis, estado, tecla e ação não se sobrepõem em 100 a 200%", TestSlotRename3524Geometry);
            Run("3.5.24 Controle renomear: lápis acompanha troca de nome e formato sem recriar controle", TestSlotRename3524Transition);
        }

        private static SlotRow RenameRow3524(bool card, int dpi)
        {
            var row = new SlotRow { CardStyle = card, MacroName = "Coleta", Where = "Roblox", WherePrefix = "Tela do PC · ",
                State = "parado", KeyText = "F6", ReserveRight = card ? 80 * dpi / 96 : 0,
                Selected = true, Size = new Size(520 * dpi / 96, (card ? 74 : 46) * dpi / 96) };
            row.ApplyTheme(Theme.Preset("Escuro")); row.CanRename = true;
            return row;
        }

        private static void WithRenameRow3524(bool card, int dpi, Action<SlotRow> action)
        {
            AtDpi(dpi, delegate
            {
                using (var host = new QuietForm { Opacity = 0, ShowInTaskbar = false,
                    StartPosition = FormStartPosition.Manual, Location = new Point(-12000, -12000) })
                using (var row = RenameRow3524(card, dpi))
                {
                    host.ClientSize = new Size(row.Width + 10, row.Height + 10); host.Controls.Add(row);
                    host.Show(); PumpFor(5); row.PerformLayout();
                    try { action(row); }
                    finally { host.Hide(); }
                }
            });
        }

        private static void TestSlotRename3524Action()
        {
            foreach (bool card in new[] { false, true }) WithRenameRow3524(card, 96, delegate(SlotRow row)
            {
                int renames = 0, selections = 0;
                row.RenameRequested += delegate { renames++; };
                row.Click += delegate { selections++; };
                var button = row.RenameButtonForTests;
                Assert(button.Visible && button.Enabled, "lápis não está disponível no macro parado");
                ClickControl(button);
                Equal(1, renames, "clique não chegou à renomeação");
                Equal(0, selections, "clicar no lápis também acionou a linha");
                typeof(IconButton).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(button,
                    new object[] { new KeyEventArgs(Keys.Enter) });
                Equal(2, renames, "Enter não renomeia pelo controle acessível");
                Equal(0, selections, "Enter no lápis selecionou a linha");
                Assert(button.TabStop && button.AccessibleRole == AccessibleRole.PushButton && button.AccessibleName == "Renomear macro",
                    "lápis perdeu nome, papel ou navegação por teclado");
                ClickControl(row);
                Equal(1, selections, "a linha deixou de selecionar a vaga");
                Equal(2, renames, "selecionar a linha renomeou o macro");
            });
        }

        private static void TestSlotRename3524Availability()
        {
            WithRenameRow3524(true, 96, delegate(SlotRow row)
            {
                int renames = 0; row.RenameRequested += delegate { renames++; };
                var button = row.RenameButtonForTests;
                row.CanRename = false;
                Assert(!button.Visible && !button.Enabled, "macro indisponível mantém um lápis ativo");
                ClickControl(button); Equal(0, renames, "callback ignorou indisponibilidade");
                row.Empty = true; row.CanRename = true;
                Assert(!button.Visible && !button.Enabled, "vaga vazia ganhou renomeação");
                ClickControl(button); Equal(0, renames, "vaga vazia acionou renomeação");
                row.Empty = false; row.CanRename = true; row.Enabled = false;
                Assert(!button.Enabled, "desativar o pai preservou a ação");
                ClickControl(button); Equal(0, renames, "pai desativado acionou renomeação");
                row.Enabled = true;
                Assert(button.Enabled && button.Visible, "ação não voltou depois de habilitar");
                ClickControl(button); Equal(1, renames, "a ação não voltou a funcionar");
            });
        }

        private static void TestSlotRename3524Geometry()
        {
            foreach (int dpi in new[] { 96, 120, 144, 192 })
                foreach (bool card in new[] { false, true }) WithRenameRow3524(card, dpi, delegate(SlotRow row)
                {
                    foreach (int width in new[] { 360, 520, 740 })
                        foreach (string name in new[] { "Coleta", "Macro de posicionamento com um nome muito comprido para o cartão" })
                        {
                            row.Size = new Size(width * dpi / 96, (card ? 74 : 46) * dpi / 96);
                            row.MacroName = name; row.CanRename = true;
                            var button = row.RenameButtonForTests;
                            Assert(button.Visible && row.ClientRectangle.Contains(button.Bounds),
                                "lápis saiu do cartão: " + dpi + "/" + card + "/" + width);
                            var title = row.RenameNameBoundsForTests;
                            Assert(title.Width > 0 && title.Right <= button.Left && button.Left - title.Right <= 4 * dpi / 96,
                                "lápis não está junto do nome");
                            bool cut; var state = row.CapsuleBounds(out cut);
                            Assert(!button.Bounds.IntersectsWith(state), "lápis cobre o estado");
                            Assert(button.Right <= (card ? row.Width - row.ReserveRight : row.Width), "lápis invade a ação externa");
                            if (card)
                            {
                                var keyWidth = (int)typeof(SlotRow).GetProperty("KeyBoxWidth", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(row, null);
                                if (keyWidth > 0)
                                {
                                    int right = row.Width - 16 * dpi / 96 - row.ReserveRight;
                                    var key = new Rectangle(right - keyWidth, (row.Height - 22 * dpi / 96) / 2, keyWidth, 22 * dpi / 96);
                                    Assert(!key.IntersectsWith(button.Bounds), "lápis cobre o atalho");
                                }
                            }
                            else if (name == "Coleta")
                            {
                                int measured = Draw.MeasureText(name, Fonts.SlotName, 0f).Width;
                                Assert(button.Left <= 44 * dpi / 96 + measured + 9 * dpi / 96,
                                    "nome curto deixou o lápis distante");
                            }
                        }
                    row.Size = new Size(520 * dpi / 96, (card ? 74 : 46) * dpi / 96); row.MacroName = "Tela do PC 08-11 19h46"; row.CanRename = true;
                    SaveSlotRename3524Picture(row, dpi, card);
                });
        }

        private static void SaveSlotRename3524Picture(SlotRow row, int dpi, bool card)
        {
            using (var image = new Bitmap(row.Width, row.Height))
            {
                row.DrawToBitmap(image, row.ClientRectangle);
                var colors = new HashSet<int>(); int light = 0;
                for (int y = 0; y < image.Height; y += 2)
                    for (int x = 0; x < image.Width; x += 2)
                    {
                        var c = image.GetPixel(x, y); colors.Add((c.R >> 4) << 8 | (c.G >> 4) << 4 | (c.B >> 4));
                        if (c.R > 100 && c.G > 100 && c.B > 100) light++;
                    }
                Assert(colors.Count >= 8 && light > 15, "renderização do cartão está vazia");
                string qa = Environment.GetEnvironmentVariable("MT_SLOT_RENAME_QA_DIR");
                if (!string.IsNullOrWhiteSpace(qa))
                {
                    Assert(Path.IsPathRooted(qa), "destino QA precisa ser absoluto"); Directory.CreateDirectory(qa);
                    image.Save(Path.Combine(qa, (card ? "cartao-" : "linha-") + dpi + ".png"), ImageFormat.Png);
                }
            }
        }

        private static void TestSlotRename3524Transition()
        {
            WithRenameRow3524(true, 96, delegate(SlotRow row)
            {
                var button = row.RenameButtonForTests;
                row.MacroName = "A"; row.CanRename = true; int shortX = button.Left;
                row.MacroName = "Posicionamento"; row.CanRename = true;
                Assert(button.Left > shortX, "lápis não acompanhou o novo nome");
                row.CardStyle = false; row.Height = 46; row.CanRename = true;
                Assert(button.Visible && row.ClientRectangle.Contains(button.Bounds), "alternar o formato perdeu o lápis");
                Assert(ReferenceEquals(button, row.RenameButtonForTests), "trocar o formato recriou a ação");
                row.CanRename = false; row.MacroName = "Outro"; row.CanRename = true;
                Assert(button.Visible && row.ClientRectangle.Contains(button.Bounds), "trocar para outra vaga não restaurou a ação");
            });
        }
    }
}
