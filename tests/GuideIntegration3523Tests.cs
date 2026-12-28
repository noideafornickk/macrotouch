using System;
using System.Drawing;
using System.IO;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterGuideIntegration3523Tests()
        {
            Run("3.5.23 guia integrado: tamanho cliente gravado prevalece sobre resolução da tela e recusa tamanho inválido", TestGuide3523RecordedSize);
            Run("3.5.23 guia integrado: nó e ação usam seus próprios passos em vez do macro principal", TestGuide3523OccurrenceSteps);
            Run("3.5.23 guia integrado: clique de reação e espera não herdam passos do início", TestGuide3523ClickAndWatchSteps);
            Run("3.5.23 guia integrado: cliques e trajetos usam origem cliente sem modificar os passos salvos", TestGuide3523ClientOrigin);
        }

        private static void TestGuide3523RecordedSize()
        {
            var macro = ReferenceMacroFixture();
            macro.Resolution = "3840x2160";
            Equal(new Size(64, 40), MainForm.RecordedGuideSize(macro, null), "usou a resolução do desktop em lugar da área cliente");
            Assert(MainForm.ReferenceCaptureSizeReason(macro, new Size(64, 40)) == null, "captura na área gravada recusada");
            Assert(MainForm.ReferenceCaptureSizeReason(macro, new Size(128, 80)) != null,
                "foto redimensionada proporcionalmente pode tornar Imagem e Ambos incompatíveis com os passos");
            macro.WindowWidth = 0;
            Assert(MainForm.RecordedGuideSize(macro, ReferenceFixtureForTests()).IsEmpty,
                "foto mascarou ausência do tamanho cliente gravado");
            macro.WindowWidth = VisualReference.MaxSide + 1;
            Assert(MainForm.RecordedGuideSize(macro, null).IsEmpty, "cliente excessivo entrou no guia");
            macro = new Macro(); macro.Resolution = "inválida";
            macro.Steps.Add(new Step { X = 1, Y = 1 });
            Assert(MainForm.RecordedGuideSize(macro, null).IsEmpty, "macro sem geometria assumiu tamanho atual");
            StringContains(MainForm.ReferenceCaptureSizeReason(macro, new Size(64, 40)), "Falta o tamanho da janela neste macro. Grave de novo",
                "a captura sugeriu redimensionar o jogo para uma resolução ausente");
            Assert(MainForm.RecordedGuideSize(macro, ReferenceFixtureForTests()).IsEmpty,
                "passos sem geometria foram liberados pela foto");
        }

        private static void TestGuide3523OccurrenceSteps()
        {
            WithReferenceIntegration(delegate(ReferenceIntegrationHost host, FlowsPage page, string path, string otherPath, string mainPath)
            {
                string branchPath = null;
                try
                {
                    var branch = ReferenceMacroFixture(); branch.Steps[0].X = branch.Steps[0].X2 = 37;
                    branchPath = SaveMacro(branch, "guide-branch-" + Guid.NewGuid().ToString("N"));
                    var flow = Flow.Load(path);
                    flow.FindNode("next").Macro = Path.GetFileName(branchPath);
                    flow.FindReaction("reaction").Macro = Path.GetFileName(branchPath);
                    FlowLibrary.SaveOver(flow, path);
                    string mainBytes = File.ReadAllText(mainPath), branchBytes = File.ReadAllText(branchPath);
                    host.Accept = false;
                    foreach (int occurrence in new[] { 1, 2 })
                    {
                        page.Reload(path); SelectReferenceOccurrence(page, occurrence);
                        CallHidden(page, "EditFlowVisualReference");
                        Assert(host.Target != null && host.Target.Steps.Count == 1, "faltaram os passos da ocorrência");
                        Equal(37, host.Target.Steps[0].X, "o guia recebeu os passos do macro principal");
                        host.Target.Steps[0].X = 4;
                    }
                    Equal(mainBytes, File.ReadAllText(mainPath), "visualização escreveu no macro principal");
                    Equal(branchBytes, File.ReadAllText(branchPath), "visualização escreveu no macro da ramificação");
                    Equal(0, host.Base.RuntimeRequests, "visualizar pediu execução");
                }
                finally { if (branchPath != null && File.Exists(branchPath)) File.Delete(branchPath); }
            });
        }

        private static void TestGuide3523ClickAndWatchSteps()
        {
            WithReferenceIntegration(delegate(ReferenceIntegrationHost host, FlowsPage page, string path, string otherPath, string mainPath)
            {
                var flow = Flow.Load(path);
                var reaction = flow.FindReaction("reaction");
                reaction.Act = "clicks"; reaction.Clicks.Clear();
                reaction.ClickRefW = 128; reaction.ClickRefH = 80;
                reaction.Clicks.Add(new ReactionClick { X = 60, Y = 42, DelayAfterMs = 70 });
                var target = FlowsPage.VisualReferenceTarget(flow, false, null, reaction.Id);
                Equal(1, target.Steps.Count, "faltou clique da reação");
                Equal(30, target.Steps[0].X, "clique ganhou coordenadas do início");
                Equal(70, target.Steps[0].DelayAfterMs, "pausa do clique mudou");
                reaction.ClickRefH = 160;
                bool refused = false;
                try { FlowsPage.VisualReferenceTarget(flow, false, null, reaction.Id); }
                catch (InvalidOperationException) { refused = true; }
                Assert(refused, "proporção incompatível virou ponto aparentemente correto");
                reaction.Act = "none";
                Equal(0, FlowsPage.VisualReferenceTarget(flow, false, null, reaction.Id).Steps.Count,
                    "reação sem ação herdou passos do início");
                var node = flow.FindNode("next"); node.Kind = "watch";
                Equal(0, FlowsPage.VisualReferenceTarget(flow, false, node.Id, null).Steps.Count,
                    "só olhar herdou passos do início");
                Equal(1, Macro.Load(mainPath).Steps.Count, "montar visualização limpou o arquivo do início");
                Equal(0, host.Base.RuntimeRequests, "montar visualização pediu execução");
            });
        }

        private static void TestGuide3523ClientOrigin()
        {
            var macro = ReferenceMacroFixture(); macro.WindowLeft = -300; macro.WindowTop = 100;
            macro.Steps.Clear();
            macro.Steps.Add(new Step { KindValue = StepKind.Swipe, X = -290, Y = 110, X2 = -280, Y2 = 120,
                Path = new System.Collections.Generic.List<int> { -295, 105, 0, -290, 110, 50 },
                Drag = new System.Collections.Generic.List<int> { -290, 110, 0, -280, 120, 100 } });
            macro.Steps.Add(new Step { KeyVk = 'W', KeyName = "W", X = 0, Y = 0 });
            var original = macro.ToJson();
            var local = MainForm.GuideStepsOf(macro);
            Equal(new Point(10, 10), new Point(local[0].X, local[0].Y), "origem cliente não subtraída");
            Equal(new Point(20, 20), new Point(local[0].X2, local[0].Y2), "fim do arrasto não convertido");
            Equal(5, local[0].Path[0], "trajeto não convertido");
            Equal(10, local[0].Drag[0], "arrasto não convertido");
            Equal(0, local[1].X, "tecla recebeu coordenada espacial");
            local[0].Path[0] = 999;
            Equal(JsonCanon.OfText(ReferenceMacroSerializer(), original), JsonCanon.OfText(ReferenceMacroSerializer(), macro.ToJson()),
                "visualizador alterou passos ou listas do macro");
        }
    }
}
