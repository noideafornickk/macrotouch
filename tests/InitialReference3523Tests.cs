using System;
using System.Drawing;
using System.Reflection;
using System.Web.Script.Serialization;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterInitialReference3523Tests()
        {
            Run("3.5.23 enquadramento inicial: opção é desligada por padrão e página salva a escolha", TestInitialReferenceSetting3523);
            Run("3.5.23 enquadramento inicial: preparação congela relógio e ignora cliques e teclas até concluir", TestInitialReferencePreparation3523);
            Run("3.5.23 enquadramento inicial: clique inicial escolhe alvo e parar impede concluir preparação atrasada", TestInitialReferenceChoiceAndStop3523);
            Run("3.5.23 enquadramento inicial: desligado mantém gravação normal sem exigir preparação", TestInitialReferenceOptOut3523);
            Run("3.5.23 enquadramento inicial: foto só acompanha macro com mesmo vínculo e tamanho e nunca divide rascunho", TestInitialReferenceCompatibility3523);
        }

        private static void TestInitialReferenceSetting3523()
        {
            Assert(!new Settings().ReferenceOnRecord, "a atualização ligou captura sem a pessoa escolher");
            var json = new JavaScriptSerializer();
            Assert(!json.Deserialize<Settings>("{}").ReferenceOnRecord, "configuração antiga ligou captura");
            var host = new FakePageHost();
            try
            {
                using (var page = new WindowPage(host))
                {
                    page.EnterPage();
                    var option = (ToggleSwitch)typeof(WindowPage).GetField("_referenceOnRecord", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(page);
                    int saves = 0; host.SaveSettingsAction = delegate { saves++; };
                    Assert(!option.Checked, "UI diverge do padrão");
                    option.Checked = true;
                    Assert(host.S.ReferenceOnRecord && saves == 1, "ligar não salvou a escolha");
                    Assert(json.Deserialize<Settings>(json.Serialize(host.S)).ReferenceOnRecord, "escolha não sobrevive ao arquivo");
                    option.Checked = false;
                    Assert(!host.S.ReferenceOnRecord && saves == 2, "desligar não salvou a escolha");
                }
            }
            finally { host.W.Dispose(); }
        }

        private static void TestInitialReferencePreparation3523()
        {
            using (var stage = new RecorderStage())
            using (var recorder = new Recorder { PrepareGameBeforeRecording = true })
            {
                stage.Front = FakeGame;
                Assert(recorder.StartDesktop(FakeGame, true), "gravador não iniciou");
                Assert(recorder.PreparingGame && !recorder.HasStarted, "entradas liberadas antes da foto");
                stage.Now = 1500; stage.Key(recorder, 'W', 0x11, true);
                Click(recorder, Native.WM_LBUTTONDOWN, 100, 100); Click(recorder, Native.WM_LBUTTONUP, 100, 100);
                recorder.CheckFront();
                Equal(0, recorder.Count, "preparação entrou como passo");
                Equal(0L, recorder.ElapsedMs, "tempo de preparação entrou na gravação");
                stage.Front = FakeOther;
                Assert(!recorder.CompleteGamePreparation(), "concluiu com outro aplicativo em foco");
                Assert(recorder.PreparingGame, "falha de foco abriu a gravação");
                stage.Front = FakeGame; stage.Now = 2500;
                Assert(recorder.CompleteGamePreparation(), "preparação válida foi recusada");
                Assert(!recorder.PreparingGame && recorder.HasStarted, "gravação não foi liberada");
                Equal(0L, recorder.ElapsedMs, "gravação começou com tempo anterior à foto");
                stage.Now = 2550; stage.Key(recorder, 'W', 0x11, true);
                Equal(0, recorder.Count, "tecla segurada antes do sinal virou uma nova pressão");
                stage.Key(recorder, 'W', 0x11, false);
                stage.Now = 2600; stage.Key(recorder, 'W', 0x11, true);
                stage.Now = 2650; stage.Key(recorder, 'W', 0x11, false);
                stage.Now = 2750;
                var steps = recorder.Stop();
                Equal(1, steps.Count, "a preparação criou ações extras");
                Equal(100, steps[0].DelayAfterMs, "pausa final incluiu preparação");
                Assert(!recorder.CompleteGamePreparation(), "conclusão tardia reabriu gravação parada");
            }
        }

        private static void TestInitialReferenceChoiceAndStop3523()
        {
            using (var stage = new RecorderStage())
            using (var recorder = new Recorder { PrepareGameBeforeRecording = true })
            {
                Assert(recorder.StartDesktop(IntPtr.Zero, true), "gravador pelo botão não iniciou");
                Assert(!recorder.PreparingGame && !recorder.GameChosen, "preparou foto sem alvo");
                stage.Now = 1000; Click(recorder, Native.WM_LBUTTONDOWN, 100, 100);
                Assert(recorder.GameChosen && recorder.PreparingGame, "clique não entrou na preparação");
                Equal(0, recorder.Count, "clique que escolhe janela entrou no macro");
                stage.Now = 7000;
                Equal(0, recorder.Stop().Count, "parar antes da foto inventou ação");
                stage.Front = FakeGame;
                Assert(!recorder.CompleteGamePreparation(), "trabalho atrasado concluiu após Stop");
                Equal(0L, recorder.ElapsedMs, "parar durante preparação guardou tempo não gravado");
            }
        }

        private static void TestInitialReferenceOptOut3523()
        {
            using (var stage = new RecorderStage())
            using (var recorder = new Recorder())
            {
                stage.Front = FakeGame;
                Assert(recorder.StartDesktop(FakeGame, true), "gravador normal não iniciou");
                Assert(!recorder.PreparingGame && recorder.HasStarted, "captura desligada exigiu preparação");
                stage.Now = 100; stage.Key(recorder, 'W', 0x11, true);
                stage.Now = 150; stage.Key(recorder, 'W', 0x11, false);
                Equal(1, recorder.Stop().Count, "gravação normal perdeu tecla");
            }
        }

        private static void TestInitialReferenceCompatibility3523()
        {
            var photo = ReferenceFixtureForTests();
            var macro = ReferenceMacroFixture();
            var result = MainForm.RecordingReferenceFor(macro, photo);
            Assert(result != null && !object.ReferenceEquals(photo, result), "foto válida não foi copiada");
            result.Label = "editado";
            Assert(photo.Label != result.Label, "resultado compartilha referência com captura");
            Assert(MainForm.RecordingReferenceFor(macro, null) == null, "foto ausente gerou referência");
            foreach (string mode in new[] { "screen", "window" })
            {
                var changed = macro.Clone(); changed.CoordinateMode = mode;
                Assert(MainForm.RecordingReferenceFor(changed, photo) == null, "foto anexada a coordenadas incompatíveis");
            }
            var other = macro.Clone(); other.AppProcess = "other.exe";
            Assert(MainForm.RecordingReferenceFor(other, photo) == null, "foto anexada a outro aplicativo");
            other = macro.Clone(); other.WindowWidth++;
            Assert(MainForm.RecordingReferenceFor(other, photo) == null, "foto anexada a outro tamanho");
            other = macro.Clone(); other.Target = "emulator";
            Assert(MainForm.RecordingReferenceFor(other, photo) == null, "foto PC anexada a emulador");
            var invalid = photo.Clone(); invalid.Width = int.MaxValue;
            Assert(MainForm.RecordingReferenceFor(macro, invalid) == null, "foto inválida foi aceita");
        }
    }
}
