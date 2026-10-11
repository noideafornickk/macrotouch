using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterFlowDiagnosticUi3512Tests()
        {
            Run("3.5.12 diagnóstico UI: sem execução não mostra score e rodada encerrada não é atual", TestDiagnosticUiEvidence3512);
            Run("3.5.12 diagnóstico UI: textos completos e rodapé a 100 125 150, janela curta", TestDiagnosticUiLayout3512);
        }

        private static void TestDiagnosticUiEvidence3512()
        {
            var reaction = new Reaction { Name = "Carta", Act = "none" };
            var flow = new Flow { Name = "Fluxo do ensaio", Reactions = { reaction } };
            var runtimeReaction = new FlowRunReaction { Id = reaction.Id, Name = reaction.Name };
            FlowDiagnosticSnapshot current = null;
            using (var form = new FlowDiagnosticForm(Theme.Preset("Escuro"), new Settings(), flow, reaction.Id, "", delegate { return current; }))
            {
                var detail = PageField<TextLabel>(form, "_detail");
                Assert(!detail.Text.Contains("Semelhança"), "inventou score sem execução");
                current = new FlowDiagnosticSnapshot(1, 1, true, false, DateTime.UtcNow, "watching", "ok", "", "Início", "", "Aguardando imagem", "Observação real",
                    new List<FlowReactionDiagnostic> { new FlowReactionDiagnostic(runtimeReaction, "priority", "Não comparada por prioridade.", false, true, 99) });
                form.RefreshEvidence();
                Assert(detail.Text.Contains("prioridade") && !detail.Text.Contains("Semelhança"), "reação não medida ganhou score");
                current = new FlowDiagnosticSnapshot(1, 2, true, false, DateTime.UtcNow, "watching", "ok", "", "Início", "", "Aguardando imagem", "Observação real",
                    new List<FlowReactionDiagnostic> { new FlowReactionDiagnostic(runtimeReaction, "matched", "Imagem encontrada.", true, true, 92) });
                form.RefreshEvidence();
                Assert(detail.Text.Contains("92%"), "não mostrou score realmente medido");
                current = new FlowDiagnosticSnapshot(1, 3, false, false, DateTime.UtcNow, "stopped", "ok", "", "Início", "", "Rodada antiga", "Não pode ficar na UI como atual",
                    new List<FlowReactionDiagnostic> { new FlowReactionDiagnostic(runtimeReaction, "matched", "Encontrada antes", true, true, 92) });
                form.RefreshEvidence();
                Assert(!detail.Text.Contains("92%") && !detail.Text.Contains("Rodada antiga"), "evidência encerrada continuou atual");
                Equal(false, PageField<Timer>(form, "_timer").Enabled, "a janela ainda fechada iniciou um polling escondido");
            }
        }

        private static void TestDiagnosticUiLayout3512()
        {
            foreach (double dpi in new[] { 96.0, 120.0, 144.0 }) AtDpi(dpi, delegate
            {
                var reaction = new Reaction { Name = "Carta de confirmação com nome grande", Act = "none" };
                var flow = new Flow { Name = "Um fluxo com nome comprido", Reactions = { reaction } };
                using (var form = Quiet<FlowDiagnosticForm>(delegate { return new FlowDiagnosticForm(Theme.Preset("Claro"), new Settings(), flow, reaction.Id, "", null); }))
                {
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(-20000, -20000);
                    form.Show(); PumpFor(20);
                    Draw.TextScale = (float)(dpi / 96.0);
                    form.ClientSize = new Size(form.LogicalToDeviceUnits(460), form.LogicalToDeviceUnits(340));
                    form.RefreshEvidence(); form.PerformLayout();
                    var scroll = PageField<ScrollHost>(form, "_scroll");
                    var close = PageField<IconButton>(form, "_close");
                    var notice = PageField<TextLabel>(form, "_notice");
                    Assert(form.ClientRectangle.Contains(close.Bounds), "Fechar saiu da janela curta");
                    Assert(scroll.Top > notice.Bottom && scroll.Bottom < close.Top, "conteúdo cobriu o aviso ou rodapé");
                    CheckLayout(form, "diagnóstico responsivo " + dpi);
                    string output = Environment.GetEnvironmentVariable("MT_FOTOS3512_TOOLS");
                    if (!string.IsNullOrEmpty(output))
                    {
                        Directory.CreateDirectory(output);
                        using (var image = new Bitmap(form.Width, form.Height))
                        { form.DrawToBitmap(image, form.ClientRectangle); image.Save(Path.Combine(output, "diagnostico-" + (int)dpi + ".png")); }
                        form.ClientSize = new Size(form.LogicalToDeviceUnits(660), form.LogicalToDeviceUnits(510));
                        form.PerformLayout();
                        CheckLayout(form, "foto diagnóstico normal " + dpi);
                        using (var image = new Bitmap(form.Width, form.Height))
                        { form.DrawToBitmap(image, form.ClientRectangle); image.Save(Path.Combine(output, "diagnostico-normal-" + (int)dpi + ".png")); }
                    }
                }
            });
        }
    }
}
