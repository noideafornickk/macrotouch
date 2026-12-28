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
        private static void RunFlowsVisual3511Tests()
        {
            Run("3.5.11 detalhes responsivos: coluna única a 320/340/450, sem sobreposições nem alterações implícitas", TestSingleColumnDetails3511);
            Run("3.5.11 mapa compacto: criação menor, árvore profunda sem cruzar e canvas ajustado à última caixa", TestCompactMap3511);
        }

        private static void TestSingleColumnDetails3511()
        {
            var helper = typeof(Control).Assembly.GetType("System.Windows.Forms.DpiHelper");
            var dpi = helper == null ? null : helper.GetField("deviceDpi", BindingFlags.Static | BindingFlags.NonPublic);
            var init = helper == null ? null : helper.GetField("isInitialized", BindingFlags.Static | BindingFlags.NonPublic);
            Assert(dpi != null && init != null && dpi.FieldType == typeof(double), "a simulação de escala não está disponível");
            object oldDpi = dpi.GetValue(null), oldInit = init.GetValue(null);
            float oldTextScale = Draw.TextScale;
            try
            {
                init.SetValue(null, true);
                foreach (double scale in new[] { 96.0, 120.0, 144.0 })
                {
                    dpi.SetValue(null, scale);
                    Draw.TextScale = (float)(scale / 96.0);
                    foreach (int width in new[] { 320, 340, 450, 620, 698, 988 })
                    {
                        string when = width + " px / " + scale + " DPI";
                        var reaction = new Reaction { Name = "Carta do fim da partida com um nome bem comprido", Act = "macro", Macro = "Macro de resposta com nome comprido.json", Then = "continue" };
                        using (var card = new ReactionCard())
                        {
                            card.ApplyTheme(Theme.Preset("Escuro"));
                            card.Width = card.LogicalToDeviceUnits(width);
                            int events = 0;
                            card.ActChosen += delegate { events++; };
                            card.ThenChosen += delegate { events++; };
                            card.Fill(reaction, ReactionPlace.InMain("Macro principal com um nome muito longo", 2, 3), null, 0, false, "", false, false);
                            CheckCardControls3511(card, when);
                            CheckReactionFooter3510(card, when);
                            var pic = card.PreviewControl;
                            Assert(pic.Height >= card.LogicalToDeviceUnits(80), when + ": a imagem ficou pequena demais");
                            // 3.5.15: one column at every width: Faz under the picture's row.
                            Assert(PageField<Control>(card, "_actCap").Top > Math.Max(card.ImageButton.Bottom, card.ScoreButton.Bottom), when + ": Faz continua espremido ao lado da imagem");
                            Equal(card.FullHeightAt(card.Width), card.Height, when + ": altura medida diverge do layout");
                            Assert(card.ActControl.CutReport() == null, when + ": opções de ação cortadas: " + card.ActControl.CutReport());
                            // Widening and shrinking the same controls must restore
                            // their labels and must not choose an action / destination.
                            card.Width = card.LogicalToDeviceUnits(988);
                            card.Width = card.LogicalToDeviceUnits(width);
                            CheckCardControls3511(card, when + " depois de redimensionar");
                            Equal(0, events, when + ": layout disparou mudança de dados");
                            Equal("macro", reaction.Act, when + ": layout mudou a ação");
                            Equal("continue", reaction.Then, when + ": layout mudou o destino");
                            SaveCardPhoto3511(card, "reacao", width, scale);
                        }
                        using (var node = new NodeCard())
                        {
                            node.ApplyTheme(Theme.Preset("Escuro"));
                            node.Width = node.LogicalToDeviceUnits(width);
                            int events = 0;
                            node.WaitChanged += delegate { events++; };
                            node.OnceChanged += delegate { events++; };
                            node.GlobalToggled += delegate { events++; };
                            node.Fill("Início › Posicionamento › Boss final com um nome comprido", "macro · 15 passos · Roblox", false,
                                "Repete os passos até uma reação tirar o fluxo daqui. A espera é aplicada apenas ao entrar por reação, nunca entre os ciclos.", false, false, true, true, "", 3500, false);
                            node.ShowLooks(new List<StageLook> { new StageLook { Id = "g", Name = "Desconectou do servidor com uma mensagem muito comprida", Line = "Não olha nesta etapa", Global = true, On = false } });
                            CheckCardControls3511(node, when);
                            Equal(node.HeightAt(node.Width), node.Height, when + ": altura do macro não bate");
                            Assert(node.OnceControl.CutReport() == null, when + ": modo de repetir cortado");
                            Equal(3500, node.WaitControl.Value, when + ": layout mudou espera");
                            Equal(0, events, when + ": layout do macro disparou mudança");
                            SaveCardPhoto3511(node, "macro", width, scale);
                        }
                    }
                }
            }
            finally { dpi.SetValue(null, oldDpi); init.SetValue(null, oldInit); Draw.TextScale = oldTextScale; }
        }

        private static void SaveCardPhoto3511(Control card, string name, int width, double scale)
        {
            string output = Environment.GetEnvironmentVariable("MT_FOTOS_CARDS3511");
            if (string.IsNullOrEmpty(output)) return;
            Directory.CreateDirectory(output);
            using (var bitmap = new Bitmap(card.Width, card.Height))
            {
                card.DrawToBitmap(bitmap, card.ClientRectangle);
                bitmap.Save(Path.Combine(output, name + "-" + width + "-" + (int)(scale / 96 * 100) + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        private static void CheckCardControls3511(Control card, string when)
        {
            var shown = new List<Control>();
            foreach (Control c in card.Controls)
            {
                if (!OwnVisibleState(c)) continue;
                Assert(c.Width > 0 && c.Height > 0, when + ": controle sem área: " + c.GetType().Name);
                Assert(card.ClientRectangle.Contains(c.Bounds), when + ": " + c.GetType().Name + " saiu do cartão: " + c.Bounds);
                foreach (Control old in shown)
                    Assert(!old.Bounds.IntersectsWith(c.Bounds), when + ": " + old.GetType().Name + " cobriu " + c.GetType().Name + " (" + old.Bounds + " / " + c.Bounds + ")");
                shown.Add(c);
            }
            // Bounds alone do not prove that wrapped text is readable. Use
            // the existing typography checker too, so a reverted height cap
            // cannot pass merely by clipping a label inside an otherwise
            // correctly measured card.
            CheckLayout(card, "cartão responsivo " + when);
        }

        private static void TestCompactMap3511()
        {
            foreach (bool dense in new[] { false, true })
            {
                using (var map = new FlowMap { Size = new Size(1000, 600), MainName = "Início", Dense = dense })
                {
                    MapNode last = null;
                    for (int i = 0; i < 12; i++)
                    {
                        var next = new MapNode { Id = "n" + i, Name = "Macro " + i, Sub = "macro · 15 passos", Loop = "uma vez e espera" };
                        map.Rows.Add(new MapRow { Id = "r" + i, Node = last == null ? "" : last.Id, Number = 1, Name = "Passo " + (i + 1), Act = "1 clique", Next = next });
                        last = next;
                    }
                    // The empty terminal needs its box + creation affordance,
                    // not a whole legend band that contains nothing.
                    Assert(map.CanvasWidth < 13 * FlowMap.CanvasW, "a caixa final vazia ainda reserva uma banda inteira");
                    Assert(map.AddRowH < map.RowH && map.AddPillH < map.PillH, "criação ocupa o mesmo espaço da reação de verdade");
                    Assert(map.CanvasH < 14 * 2 + 13 * (dense ? 54 : 68), "a altura antiga continua acumulando em todos os níveis");
                    var all = new List<RectangleF> { map.MainOnCanvas };
                    for (int i = 0; i < map.Rows.Count; i++)
                    {
                        var row = map.RowOnCanvas(i);
                        var node = map.NodeOnCanvas("n" + i);
                        Assert(Math.Abs(row.Top + row.Height / 2 - (node.Top + node.Height / 2)) < 0.6, "uma ligação perdeu o alinhamento com sua caixa");
                        all.Add(row);
                        all.Add(node);
                        all.Add(map.NodeAddOnCanvas("n" + i));
                    }
                    var canvas = new RectangleF(0, 0, map.CanvasWidth, map.CanvasH);
                    for (int i = 0; i < all.Count; i++)
                    {
                        Assert(canvas.Contains(all[i]), "um item saiu do bounding do mapa: " + all[i]);
                        for (int j = i + 1; j < all.Count; j++) Assert(!all[i].IntersectsWith(all[j]), "árvore compacta cruza caixas: " + all[i] + " / " + all[j]);
                    }
                    map.FocusOn("n11", 0.8);
                    var before = DisplayedMapViewport3510(map);
                    var view = map.CaptureViewport();
                    map.Size = new Size(600, 800);
                    map.RestoreViewport(view);
                    SameMapViewport3510(before, map, "mapa compacto ao abrir painel");
                    var selected = new List<string>();
                    map.NodeClicked += delegate(string id) { selected.Add(id); };
                    ClickMap(map, map.CenterOfNode("n11"));
                    Equal(1, selected.Count, "hit test não chegou à caixa final");
                    Equal("n11", selected[0], "hit test chegou à caixa errada");
                }
            }
        }
    }
}
