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
        private static void RegisterFlowDiagnostic3513Tests()
        {
            Run("3.5.13 diagnóstico: diálogo sem minimizar, cards opacos e fecho explícito", TestDiagnosticPolicy3513);
            Run("3.5.13 diagnóstico: configuração congelada, resposta e destino distintos, recorte seguro", TestDiagnosticFrozen3513);
            Run("3.5.13 diagnóstico: rodada encerrada e ensaio antigo separados da execução atual", TestDiagnosticHistory3513);
            Run("3.5.13 diagnóstico: falha de leitura não conserva semelhança anterior", TestDiagnosticReadFailure3513);
            Run("3.5.13 diagnóstico: cards recolhíveis, rodapé e fotos a 100 125 150", TestDiagnosticLayout3513);
            Run("3.5.13 diagnóstico: botão e Esc fecham, relógio e imagem são descartados", TestDiagnosticClose3513);
        }

        private static Flow DiagnosticFlow3513(out Reaction reaction)
        {
            var flow = PreviewFlow();
            reaction = PreviewReaction("Barra do boss");
            reaction.Act = "macro";
            reaction.Macro = "Colocar OFC.json";
            reaction.Then = "switch";
            reaction.Next = PreviewNode("Posi 1 OFC");
            flow.Reactions.Add(reaction);
            return flow;
        }
        private static FlowDiagnosticSnapshot DiagnosticSnapshot3513(Reaction reaction, bool active, bool measured)
        {
            return new FlowDiagnosticSnapshot(17, 3, active, false, DateTime.UtcNow, active ? "watching" : "stopped", "ok", "", "Início", "",
                active ? "Aguardando a próxima reação" : "Rodada encerrada no teste", "Observação fornecida pelo ensaio",
                new List<FlowReactionDiagnostic> { new FlowReactionDiagnostic(new FlowRunReaction { Id = reaction.Id, Name = reaction.Name }, "matched", "Imagem observada nessa rodada.", measured, true, 93) });
        }
        private static FlowDiagnosticForm DiagnosticForm3513(Flow flow, Reaction reaction, Func<FlowDiagnosticSnapshot> read)
        {
            return Quiet<FlowDiagnosticForm>(delegate { return new FlowDiagnosticForm(Theme.Preset("Escuro"), new Settings(), flow, reaction.Id, "", read); });
        }
        private static void ShowDiagnostic3513(FlowDiagnosticForm form)
        {
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-20000, -20000);
            form.Show(); PumpFor(15);
        }
        private static void TestDiagnosticPolicy3513()
        {
            Reaction reaction; var flow = DiagnosticFlow3513(out reaction);
            using (var form = DiagnosticForm3513(flow, reaction, null))
            {
                Assert(form.FrostedForTests && !form.ShowInTaskbar && !form.AllowMinimize && !form.Bar.ShowMinimize,
                    "diagnóstico não adotou política de diálogo");
                var smokes = typeof(ChromeForm).GetField("SmokesOwner", BindingFlags.Instance | BindingFlags.NonPublic);
                Equal(true, (bool)smokes.GetValue(form), "faltou ofuscar o proprietário");
                foreach (string theme in new[] { "Escuro", "Claro" })
                {
                    form.ApplyChrome(Theme.Preset(theme), new Settings { BackgroundMode = "image", BackgroundImagePath = "foto-nao-existente.jpg" });
                    foreach (string field in new[] { "_configCard", "_runtimeCard", "_historyCard" })
                    {
                        var card = PageField<Card>(form, field);
                        Assert(card.InputStyle && card.Alpha == 255, "card herdou transparência da arte: " + field);
                    }
                }
                var close = PageField<IconButton>(form, "_close");
                Assert(close.Caption.StartsWith("Fechar") && close.AccessibleName.Contains("voltar ao fluxo"), "saída não é explícita");
                Equal(500, PageField<Timer>(form, "_timer").Interval, "polling foi acelerado");
                Equal(false, PageField<Timer>(form, "_timer").Enabled, "timer iniciou antes de abrir a janela");
            }
        }
        private static void TestDiagnosticFrozen3513()
        {
            Reaction reaction; var flow = DiagnosticFlow3513(out reaction);
            string before = HistoryJson(flow);
            using (var form = DiagnosticForm3513(flow, reaction, null))
            {
                Equal(before, HistoryJson(flow), "abrir diagnóstico alterou dados do fluxo");
                string summary = PageField<TextLabel>(form, "_summary").Text;
                Assert(summary.Contains("Colocar OFC") && summary.Contains("Posi 1 OFC") && summary.Contains("Depois"), "macro de resposta foi confundido com destino");
                var picture = PageField<PictureBox>(form, "_picture");
                Assert(picture.Image != null && PageField<TextLabel>(form, "_pictureNote").Text.Contains("Não é a tela atual"), "recorte ausente ou apresentado como captura");
                reaction.Name = "mutação externa"; reaction.Macro = "substituido.json"; reaction.Images[0].Png = "invalida";
                form.RefreshEvidence();
                Equal(summary, PageField<TextLabel>(form, "_summary").Text, "configuração se alterou depois de abrir");
                Assert(picture.Image != null, "imagem dependia do objeto de origem");
            }
            using (var form = DiagnosticForm3513(flow, reaction, null))
            {
                Assert(PageField<PictureBox>(form, "_picture").Image == null, "PNG ilegível foi aceito");
                Assert(PageField<TextLabel>(form, "_pictureNote").Text.Contains("não pôde ser aberto"), "falha de imagem sem explicação");
            }
        }
        private static void TestDiagnosticHistory3513()
        {
            Reaction reaction; var flow = DiagnosticFlow3513(out reaction);
            reaction.MarkChecked(true, "Confirmado ontem");
            reaction.MinScore++; // old signature must not be treated as current validation
            FlowDiagnosticSnapshot current = DiagnosticSnapshot3513(reaction, false, true);
            using (var form = DiagnosticForm3513(flow, reaction, delegate { return current; }))
            {
                ShowDiagnostic3513(form);
                var detail = PageField<TextLabel>(form, "_detail");
                var history = PageField<TextLabel>(form, "_history");
                Assert(!detail.Text.Contains("93%") && !detail.Text.Contains("Rodada encerrada"), "histórico contaminou a execução atual");
                Assert(history.Text.Contains("93%") && history.Text.Contains("não representam uma leitura atual") && history.Text.Contains("Ela mudou desde aquele teste"), "histórico não recebeu limites explícitos");
                Assert(!history.Visible && PageField<Card>(form, "_historyCard").Visible, "registros não começaram recolhidos");
                ClickControl(PageField<IconButton>(form, "_historyToggle"));
                Assert(history.Visible, "não expandiu registro anterior");
                current = DiagnosticSnapshot3513(reaction, true, false);
                form.RefreshEvidence();
                Assert(!detail.Text.Contains("93%") && !history.Text.Contains("Última rodada encerrada"), "nova rodada manteve score/rodada antiga como dado presente");
                current = DiagnosticSnapshot3513(reaction, true, true); form.RefreshEvidence();
                Assert(detail.Text.Contains("93%"), "medição real não apareceu no card atual");
                Assert(PageField<TextLabel>(form, "_evidence").Text.Contains("cópia ao abrir"), "faltou separar configuração frozen e da execução");
            }
        }
        private static void TestDiagnosticReadFailure3513()
        {
            Reaction reaction; var flow = DiagnosticFlow3513(out reaction);
            bool fail = false;
            using (var form = DiagnosticForm3513(flow, reaction, delegate { if (fail) throw new IOException("Leitura negada"); return DiagnosticSnapshot3513(reaction, true, true); }))
            {
                Assert(PageField<TextLabel>(form, "_detail").Text.Contains("93%"), "amostra inicial ausente");
                fail = true; form.RefreshEvidence();
                Assert(!PageField<TextLabel>(form, "_detail").Text.Contains("93%") && PageField<TextLabel>(form, "_status").Text.Contains("indisponível"), "falha preservou reconhecimento velho");
            }
        }
        private static void TestDiagnosticLayout3513()
        {
            foreach (double dpi in new[] { 96.0, 120.0, 144.0 }) AtDpi(dpi, delegate
            {
                Reaction reaction; var flow = DiagnosticFlow3513(out reaction);
                reaction.Name = "Uma reação com um nome suficientemente longo para testar o cabeçalho";
                reaction.MarkChecked(false, "Registro histórico com uma explicação suficientemente extensa para conferir a rolagem dos detalhes quando a janela estiver curta.");
                using (var form = DiagnosticForm3513(flow, reaction, delegate { return DiagnosticSnapshot3513(reaction, true, true); }))
                {
                    ShowDiagnostic3513(form);
                    Draw.TextScale = (float)(dpi / 96.0);
                    foreach (string field in new[] { "_configToggle", "_evidenceToggle", "_historyToggle" }) ClickControl(PageField<IconButton>(form, field));
                    foreach (string theme in new[] { "Escuro", "Claro" })
                    foreach (Size logical in new[] { new Size(460, 340), new Size(680, 610) })
                    {
                        form.ApplyChrome(Theme.Preset(theme), new Settings());
                        form.ClientSize = new Size(form.LogicalToDeviceUnits(logical.Width), form.LogicalToDeviceUnits(logical.Height));
                        form.PerformLayout(); form.RefreshEvidence();
                        var scroll = PageField<ScrollHost>(form, "_scroll");
                        var close = PageField<IconButton>(form, "_close");
                        Assert(form.ClientRectangle.Contains(close.Bounds) && scroll.Bottom < close.Top, "rodapé fora da janela ou coberto");
                        Assert(scroll.Height > form.LogicalToDeviceUnits(80), "janela curta ficou sem corpo útil");
                        CheckLayout(form, "diagnóstico cards " + dpi + " " + theme + " " + logical);
                        string output = Environment.GetEnvironmentVariable("MT_FOTOS3513_TOOLS");
                        if (!string.IsNullOrEmpty(output))
                        {
                            Directory.CreateDirectory(output);
                            using (var image = new Bitmap(form.Width, form.Height))
                            { form.DrawToBitmap(image, form.ClientRectangle); image.Save(Path.Combine(output, "diagnostico-" + (int)dpi + "-" + theme + "-" + logical.Width + ".png")); }
                        }
                    }
                    var host = PageField<ScrollHost>(form, "_scroll");
                    int expanded = host.ContentHeight;
                    ClickControl(PageField<IconButton>(form, "_configToggle"));
                    Assert(host.ContentHeight < expanded && !PageField<TextLabel>(form, "_config").Visible, "recolher não removeu detalhes do layout");
                }
            });
        }
        private static void TestDiagnosticClose3513()
        {
            foreach (bool escape in new[] { false, true })
            {
                Reaction reaction; var flow = DiagnosticFlow3513(out reaction);
                using (var form = DiagnosticForm3513(flow, reaction, null))
                {
                    var timer = PageField<Timer>(form, "_timer");
                    var picture = PageField<PictureBox>(form, "_picture");
                    bool disposed = false; timer.Disposed += delegate { disposed = true; };
                    ShowDiagnostic3513(form); Assert(timer.Enabled, "timer não iniciou ao abrir");
                    if (escape)
                    {
                        var process = typeof(FlowDiagnosticForm).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic);
                        object[] args = { new Message(), Keys.Escape };
                        Equal(true, (bool)process.Invoke(form, args), "Esc não foi tratado");
                    }
                    else ClickControl(PageField<IconButton>(form, "_close"));
                    Assert(form.IsDisposed && disposed && !timer.Enabled && picture.Image == null, "fechar deixou janela, timer ou recorte vivos");
                }
            }
        }
    }
}
