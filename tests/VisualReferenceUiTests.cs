using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterVisualReferenceUiTests()
        {
            Run("enquadramento UI: edicao isolada, cancelar e salvar transacional sem tocar o macro", TestVisualReferenceTransaction);
            Run("enquadramento UI: pontos limitados, nomes, referencia invalida e retirada sem alterar a origem", TestVisualReferencePointLimits);
            Run("enquadramento UI: mapa da foto rejeita margens e preserva pixels nas quatro bordas", TestVisualReferencePictureMapping);
            Run("enquadramento UI: layout recolhivel e controles acessiveis em 100/125/150/200 por cento", TestVisualReferenceLayout);
            Run("enquadramento UI: botoes anunciam seus nomes, inclusive guardar e substituir referencia", TestVisualReferenceButtonNames);
            Run("enquadramento UI: guia recusa PID e resize, fecha ao perder foco e libera bitmap/barra/timer", TestVisualReferenceGuidePolicy);
        }

        private static VisualReference UiReference()
        {
            using (var bitmap = new Bitmap(200, 120))
            {
                using (var g = Graphics.FromImage(bitmap)) g.Clear(Color.Navy);
                return VisualReference.FromBitmap(bitmap, "Game.exe", "Spawn");
            }
        }

        private static void TestVisualReferenceTransaction()
        {
            var original = UiReference();
            original.Points.Add(new VisualReferencePoint { Name = "Unidade 1", X = 30, Y = 40 });
            VisualReferenceForm cancelled = new VisualReferenceForm(original, null, null, "Etapa");
            cancelled.SelectPoint(0); cancelled.RenameSelectedPoint("Outro nome"); cancelled.AddPoint(new Point(60, 80));
            Equal("Unidade 1", original.Points[0].Name, "o rascunho alterou o ponto original");
            Equal(1, original.Points.Count, "o rascunho acrescentou ponto na origem");
            Assert(cancelled.Result == null && !cancelled.Changed, "rascunho sem Salvar foi publicado como resultado");
            cancelled.Dispose();
            Assert(cancelled.PictureDisposedForTests, "fechar o editor nao liberou sua imagem");
            using (var saved = new VisualReferenceForm(original, null, null, "Etapa"))
            {
                saved.SelectPoint(0); saved.RenameSelectedPoint("Portal");
                Assert(saved.SaveReference() && saved.Changed && saved.Result != null, "Salvar nao entregou a transacao");
                Equal("Portal", saved.Result.Points[0].Name, "o resultado nao tem a edicao");
                Equal("Unidade 1", original.Points[0].Name, "Salvar modificou o objeto do chamador");
                saved.Result.Points[0].Name = "Copia externa";
                Equal("Portal", saved.WorkingForTests.Points[0].Name, "Result divide lista mutavel com rascunho");
            }
            using (var same = new VisualReferenceForm(original, null, null, "Etapa"))
            {
                Assert(same.SaveReference() && !same.Changed, "salvar sem editar criou mudanca artificial");
            }
            using (var removed = new VisualReferenceForm(original, null, null, "Etapa"))
            {
                removed.ReplaceReference(null);
                Assert(removed.SaveReference() && removed.Changed && removed.Result == null, "remocao nao entregou null alterado");
                Equal(1, original.Points.Count, "remover referencia apagou o objeto original");
            }
        }

        private static void TestVisualReferencePointLimits()
        {
            var original = UiReference();
            using (var editor = new VisualReferenceForm(original, null, null, "Etapa"))
            {
                editor.AddPoint(new Point(-1, 20)); editor.AddPoint(new Point(200, 30)); editor.AddPoint(new Point(10, 120));
                Equal(0, editor.WorkingForTests.Points.Count, "coordenada fora da foto entrou como ponto");
                for (int i = 0; i < VisualReference.MaxPoints + 3; i++) editor.AddPoint(new Point(i, i));
                Equal(VisualReference.MaxPoints, editor.WorkingForTests.Points.Count, "limite de pontos foi ultrapassado");
                editor.SelectPoint(0); editor.RenameSelectedPoint(new string('A', 200));
                Equal(VisualReference.MaxNameLength, editor.WorkingForTests.Points[0].Name.Length, "nome ultrapassou contrato");
                editor.RemoveSelectedPoint();
                Equal(VisualReference.MaxPoints - 1, editor.WorkingForTests.Points.Count, "remover nao retirou apenas o selecionado");
                Assert(editor.WorkingForTests.InvalidReason() == null, "editor criou referencia invalida");
                Equal(0, original.Points.Count, "pontos alteraram o documento original");
            }
            var invalid = original.Clone(); invalid.Width = int.MaxValue; invalid.Points = null;
            using (var editor = new VisualReferenceForm(invalid, null, null, "Referência inválida"))
            {
                Assert(editor.PictureDisposedForTests, "foto invalida foi decodificada");
                Assert(!editor.SaveReference() && editor.Result == null, "foto invalida foi aceita no salvar");
                editor.AddPoint(new Point(10, 10));
                Assert(editor.WorkingForTests.Points == null, "UI reparou referencia invalida silenciosamente");
                editor.ReplaceReference(null);
                Assert(editor.SaveReference() && editor.Changed, "referencia invalida nao pode ser removida");
            }
        }

        private static void TestVisualReferencePictureMapping()
        {
            var area = new Rectangle(10, 20, 800, 600);
            var fit = ReferencePicture.Fit(new Size(400, 200), area);
            Equal(new Rectangle(10, 120, 800, 400), fit, "a foto foi deformada ou saiu do centro");
            Point mapped;
            Assert(!ReferencePicture.MapPoint(new Point(11, 30), fit, new Size(400, 200), out mapped), "letterbox virou ponto do jogo");
            Assert(ReferencePicture.MapPoint(fit.Location, fit, new Size(400, 200), out mapped), "primeiro pixel recusado");
            Equal(Point.Empty, mapped, "primeiro pixel mudou");
            Assert(ReferencePicture.MapPoint(new Point(fit.Right - 1, fit.Bottom - 1), fit, new Size(400, 200), out mapped), "ultimo pixel recusado");
            Equal(new Point(399, 199), mapped, "ultima coordenada saiu da foto");
            Assert(!ReferencePicture.MapPoint(new Point(fit.Right, fit.Bottom), fit, new Size(400, 200), out mapped), "borda exclusiva foi aceita");
            Assert(ReferencePicture.Fit(Size.Empty, area).IsEmpty, "imagem vazia ganhou geometria");
        }

        private static void TestVisualReferenceLayout()
        {
            foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
            AtReactionScale3514(scale, delegate
            {
                using (var editor = new VisualReferenceForm(UiReference(), null, null, "Etapa com nome bastante comprido para a janela"))
                {
                    editor.MinimumSize = Size.Empty;
                    editor.ClientSize = new Size(editor.LogicalToDeviceUnits(620), editor.LogicalToDeviceUnits(470));
                    editor.PerformLayout();
                    bool smokes = (bool)typeof(ChromeForm).GetField("SmokesOwner", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(editor);
                    Assert(!editor.AllowMinimize && !editor.ShowInTaskbar && smokes && editor.FrostedForTests, "modal perdeu comportamento de chrome");
                    Assert(editor.ClientRectangle.Contains(editor.Bar.Bounds), "barra saiu da janela");
                    var card = editor.PointCardForTests;
                    foreach (Control c in card.Controls)
                        Assert(card.ClientRectangle.Contains(c.Bounds), scale + ": controle de ponto fora do card: " + c.GetType().Name);
                    foreach (Control c in editor.Controls)
                        Assert(editor.ClientRectangle.Contains(c.Bounds), scale + ": controle fora do dialogo: " + c.GetType().Name);
                    var picture = editor.PictureForTests;
                    Assert(picture.Width > 0 && picture.Height > 0, "foto perdeu viewport");
                }
            });
        }

        private static void TestVisualReferenceButtonNames()
        {
            var reference = UiReference();
            using (var editor = new VisualReferenceForm(null, null, null, "Etapa"))
            {
                string[] fields = { "_captureButton", "_guide", "_compare", "_remove", "_add", "_removePoint", "_cancel", "_save" };
                AssertReferenceButtonNames(editor, fields);
                var capture = ReferenceField<IconButton>(editor, "_captureButton");
                Equal("Guardar referência", capture.AccessibilityObject.Name, "estado vazio anunciou acao errada");
                editor.ReplaceReference(reference);
                AssertReferenceButtonNames(editor, fields);
                Equal("Substituir referência", capture.AccessibilityObject.Name, "nova foto manteve o nome acessivel anterior");
                editor.ReplaceReference(null);
                AssertReferenceButtonNames(editor, fields);
                Equal("Guardar referência", capture.AccessibilityObject.Name, "remover foto manteve o nome de substituir");
                Equal("Cancelar", ReferenceField<IconButton>(editor, "_cancel").AccessibilityObject.Name, "editor nao anuncia cancelar");
            }
            using (var current = new Bitmap(200, 120))
            using (var compare = new ReferenceComparisonForm(reference, current))
            {
                AssertReferenceButtonNames(compare, new[] { "_measure", "_undo", "_reset", "_close" });
                Equal("Fechar", ReferenceField<IconButton>(compare, "_close").AccessibilityObject.Name, "ensaio nao anuncia fechar");
            }
        }

        private static void AssertReferenceButtonNames(Form form, string[] fields)
        {
            foreach (string field in fields)
            {
                var button = ReferenceField<IconButton>(form, field);
                Assert(!string.IsNullOrWhiteSpace(button.Caption), field + ": teste precisa de um rotulo visivel");
                Equal(button.Caption, button.AccessibleName, field + ": nome acessivel difere do rotulo visivel");
                Equal(button.Caption, button.AccessibilityObject.Name, field + ": leitor de tela nao recebe o rotulo visivel");
            }
        }

        private static void TestVisualReferenceGuidePolicy()
        {
            var size = new Size(200, 120);
            var state = new ReferenceGuideWindowState { Exists = true, Visible = true, Foreground = true, ProcessId = 42, Client = new Rectangle(-600, 80, 200, 120) };
            Equal(ReferenceGuideDisposition.Show, VisualReferenceOverlay.Classify(state, 42, size, false), "cliente valido nao pode exibir");
            state.Client = new Rectangle(-500, 90, 200, 120);
            Equal(ReferenceGuideDisposition.Show, VisualReferenceOverlay.Classify(state, 42, size, true), "mover janela foi confundido com resize");
            state.Foreground = false;
            Equal(ReferenceGuideDisposition.Hide, VisualReferenceOverlay.Classify(state, 42, size, false), "guia inicial roubou a vez de outro aplicativo");
            Equal(ReferenceGuideDisposition.Close, VisualReferenceOverlay.Classify(state, 42, size, true), "perder foco deixou editor invisivel e guia sem saida");
            state.Foreground = true; state.ProcessId = 43;
            Equal(ReferenceGuideDisposition.Close, VisualReferenceOverlay.Classify(state, 42, size, true), "HWND reutilizado aceitou outro processo");
            state.ProcessId = 42; state.Client = new Rectangle(0, 0, 400, 240);
            Equal(ReferenceGuideDisposition.Close, VisualReferenceOverlay.Classify(state, 42, size, true), "resize proporcional foi aceito como camera correta");
            state.Client = new Rectangle(0, 0, 200, 120); state.Exists = false;
            Equal(ReferenceGuideDisposition.Close, VisualReferenceOverlay.Classify(state, 42, size, true), "janela encerrada manteve guia");
            var toolbar = ReferenceGuideBar.Placement(new Rectangle(-1900, 100, 1366, 705), new Rectangle(-1920, 0, 1920, 1080), new Size(370, 38));
            Assert(toolbar.Bottom < 100 && toolbar.Left >= -1920, "barra nao preferiu espaco fora do jogo ou ignorou monitor negativo");
            var overlay = new VisualReferenceOverlay(UiReference(), (IntPtr)12, 42, Theme.Preset("Escuro"));
            int style = overlay.ExtendedStyleForTests;
            Assert((style & Native.WS_EX_TRANSPARENT) != 0 && (style & Native.WS_EX_NOACTIVATE) != 0 && (style & Native.WS_EX_TOOLWINDOW) != 0, "guia perdeu passagem de clique ou isolamento do foco");
            Assert(!overlay.TopMost, "Form.TopMost poderia ativar a janela na criacao do handle");
            Assert(!overlay.TimerEnabledForTests, "construcao iniciou monitoramento fora da sessao");
            var timer = (Timer)typeof(VisualReferenceOverlay).GetField("_follow", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(overlay);
            timer.Start();
            Assert(overlay.TimerEnabledForTests, "a sonda de descarte nao iniciou o timer");
            overlay.Dispose(); overlay.Dispose();
            Assert(overlay.ResourcesReleasedForTests && !overlay.TimerEnabledForTests, "descarte deixou bitmap, barra ou timer vivos");
        }
    }
}
