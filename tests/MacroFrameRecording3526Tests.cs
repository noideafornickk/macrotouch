using System;
using System.Drawing;
using System.IO;
using System.Threading;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterMacroFrameRecording3526Tests()
        {
            RegisterMacroFrameClockTests();
            RegisterMacroFrameExtraWriteTests();
            Run("Imagens do macro: separa sinais antes, durante e depois da leitura", TestMacroFramePending);
            Run("Imagens do macro: cada ação tem uma consequência mesmo se parar em seguida", TestMacroFrameAfter);
            Run("Imagens do macro: renovação após espera preserva o quadro anterior", TestMacroFrameIdle);
            Run("Imagens do macro: guarda a transição entre tecla e clique e o relógio original", TestMacroFrameTransition);
            Run("Imagens do macro: pausa, captura em voo, custo e resolução limitam os extras", TestMacroFrameBounds);
            Run("Imagens do macro: escritor ocupado preserva a vaga da foto normal", TestMacroFramePriority);
            Run("Imagens do macro: pouco espaço encerra só as fotos extras", TestMacroFrameDisk);
            Run("Imagens do macro: o tempo físico independe das pausas de reprodução", TestMacroActionTimes);
            Run("Imagens do macro: reuso de pixels respeita a área e a distância entre linhas", TestMacroFramePixels);
            Run("3.5.26 imagens do macro: gravação reutiliza limites, copia pixels, deduplica e guarda contexto", TestMacroFrameSequence3526);
            Run("3.5.26 imagens do macro: cache exige identificação local, aplicativo, dimensões e término", TestMacroFrameContext3526);
            Run("3.5.26 imagens do macro: seleção recusa JPEG inválido, grande ou de outro tamanho e índice alterado", TestMacroFrameSelection3526);
            Run("3.5.26 imagens do macro: foto incorporada sobrevive à limpeza e importação remove apenas cache local", TestMacroFramePortable3526);
            Run("3.5.26 imagens do macro: captura vazia e cancelada liberam o escritor sem guardar cache", TestMacroFrameEmpty3526);
        }

        private static Macro MacroFrameMacro3526(string id)
        {
            var macro = ReferenceMacroFixture();
            macro.FrameRecordingId = id;
            return macro;
        }

        private static MacroFrameRecording StartMacroFrames3526()
        {
            string why;
            var capture = MacroFrameRecording.Start("Fotos do macro " + Guid.NewGuid().ToString("N"), "game.exe", new Size(64, 40), DateTime.Now, out why);
            Assert(capture != null, "não iniciou captura local: " + why);
            return capture;
        }

        private static string ReadyMacroFrames3526()
        {
            using (var capture = StartMacroFrames3526())
            {
                Assert(capture.Feed(Backdrop(64, 40, 15), 0), "primeira foto recusada");
                Assert(WaitUntil(delegate { return capture.Status.Shots > 0; }, 3000), "escritor não gravou a foto");
                string id = capture.Finish("fim", DateTime.Now);
                Assert(RoundRecordings.IsValidId(id), "captura terminada não retornou ID");
                return id;
            }
        }

        private static void RejectFrameReference3526(Macro macro, RoundRecording rec, int shot, string why)
        {
            bool refused = false;
            try { MacroFrameRecording.CreateReference(macro, rec, shot); }
            catch (Exception ex) { refused = ex is InvalidOperationException || ex is InvalidDataException || ex is IOException; }
            Assert(refused, why);
        }

        private static void TestMacroFrameSequence3526()
        {
            var previousHook = RoundRecorder.BeforeWriteForTests;
            string id = null;
            using (var entered = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            using (var capture = StartMacroFrames3526())
            {
                id = capture.Id;
                try
                {
                    var original = Backdrop(64, 40, 77);
                    var input = CopyOf(original);
                    RoundRecorder.BeforeWriteForTests = delegate { entered.Set(); if (!release.WaitOne(3000)) throw new Exception("fixture não liberou escritor"); };
                    Assert(!capture.Feed(Backdrop(65, 40, 77), 0) && !capture.Feed(input, -1), "foto incompatível entrou na fila");
                    Assert(capture.Feed(input, 0) && entered.WaitOne(3000), "primeira foto não entrou no escritor");
                    Array.Clear(input.Bgr, 0, input.Bgr.Length);
                    release.Set();
                    Assert(WaitUntil(delegate { return capture.Status.Shots == 1; }, 3000), "primeira foto não terminou");
                    RoundRecorder.BeforeWriteForTests = previousHook;
                    Assert(!capture.Feed(original, 500), "gravou mais de uma foto no segundo");
                    Assert(capture.Feed(original, 1000), "segundo seguinte recusado");
                    string finished = capture.Finish("fim", DateTime.Now);
                    Equal(id, finished, "ID mudou ao terminar");
                    Equal(id, capture.Finish("de novo", DateTime.Now), "terminar duas vezes não foi idempotente");
                    Assert(!capture.Feed(original, 2000), "captura encerrada continuou aceitando fotos");
                    var macro = MacroFrameMacro3526(id); var recording = MacroFrameRecording.Open(macro);
                    Assert(recording != null && recording.Finished, "cache não foi reaberto com contexto");
                    Equal(2, recording.Shots.Count, "momentos gravados incorretos");
                    Equal(1, recording.Photos, "pixels foram compartilhados ou deduplicação foi perdida");
                    Equal("game.exe", recording.AppProcess, "índice perdeu aplicativo");
                    Equal(64, recording.ReferenceWidth, "índice perdeu largura");
                    var reference = MacroFrameRecording.CreateReference(macro, recording, 0);
                    using (var decoded = reference.Decode())
                        Assert(MeanGap(original, Pixels.FromBitmap(decoded)) < 18, "escritor guardou buffer alterado pelo chamador");
                    int count; long bytes;
                    Assert(RoundRecordings.Summary(out count, out bytes).Contains("(macro)"), "configurações dizem que cache do macro está sem fluxo");
                }
                finally
                {
                    release.Set(); RoundRecorder.BeforeWriteForTests = previousHook;
                    capture.Dispose(); if (id != null) RoundRecordings.Delete(id);
                }
            }
        }

        private static void TestMacroFrameContext3526()
        {
            string id = ReadyMacroFrames3526();
            try
            {
                var macro = MacroFrameMacro3526(id);
                Assert(MacroFrameRecording.Open(macro) != null, "contexto válido recusado");
                Assert(MacroFrameRecording.Open(null) == null, "macro ausente aceito");
                macro.FrameRecordingId = "..\\fora"; Assert(MacroFrameRecording.Open(macro) == null, "ID com caminho aceito");
                macro.FrameRecordingId = RoundRecordings.NewId(DateTime.Now.AddDays(-1));
                Assert(MacroFrameRecording.Open(macro) == null, "cache ausente aceito");
                macro.FrameRecordingId = id; macro.AppProcess = "other.exe";
                Assert(MacroFrameRecording.Open(macro) == null, "cache de outro aplicativo aceito");
                macro.AppProcess = "game.exe"; macro.WindowWidth++;
                Assert(MacroFrameRecording.Open(macro) == null, "cache de outro tamanho aceito");
                macro.WindowWidth--; var rec = RoundRecordings.Open(id);
                rec.Ended = ""; rec.Save(); Assert(MacroFrameRecording.Open(macro) == null, "escritor ainda aberto foi tratado como cache pronto");
                rec.Ended = RoundRecording.TimeText(DateTime.Now); rec.Purpose = ""; rec.Save();
                Assert(MacroFrameRecording.Open(macro) == null, "rodada de fluxo foi adotada como fotos do macro");
                string why;
                Assert(MacroFrameRecording.Start("Ruim", "..\\game.exe", new Size(64, 40), DateTime.Now, out why) == null && why != null,
                    "aplicativo com caminho iniciou captura");
                Assert(MacroFrameRecording.Start("Ruim", "game.exe", new Size(10000, 40), DateTime.Now, out why) == null,
                    "dimensão fora dos limites iniciou captura");
            }
            finally { RoundRecordings.Delete(id); }
        }

        private static void TestMacroFrameSelection3526()
        {
            string id = ReadyMacroFrames3526();
            try
            {
                var macro = MacroFrameMacro3526(id); var rec = MacroFrameRecording.Open(macro);
                string path = rec.PhotoPath(0); byte[] bytes = File.ReadAllBytes(path);
                RejectFrameReference3526(macro, rec, -1, "índice negativo aceito");
                RejectFrameReference3526(macro, rec, 100, "índice inexistente aceito");
                File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
                RejectFrameReference3526(macro, rec, 0, "JPEG corrompido aceito");
                File.WriteAllBytes(path, new byte[VisualReference.MaxImageBytes + 1]);
                RejectFrameReference3526(macro, rec, 0, "arquivo grande foi carregado como referência");
                using (var wrong = new Bitmap(32, 40)) wrong.Save(path, System.Drawing.Imaging.ImageFormat.Jpeg);
                RejectFrameReference3526(macro, rec, 0, "dimensões reais diferentes do índice foram aceitas");
                File.WriteAllBytes(path, bytes);
                var current = RoundRecordings.Open(id); current.Shots[0].T = 1000; current.Save();
                RejectFrameReference3526(macro, rec, 0, "índice trocado desde a escolha foi aceito");
                current = RoundRecordings.Open(id);
                Assert(MacroFrameRecording.CreateReference(macro, current, 0).Label.Contains("00:01"), "foto não indica instante escolhido");
            }
            finally { RoundRecordings.Delete(id); }
        }

        private static void TestMacroFramePortable3526()
        {
            string id = ReadyMacroFrames3526();
            try
            {
                var macro = MacroFrameMacro3526(id); var rec = MacroFrameRecording.Open(macro);
                macro.VisualReference = MacroFrameRecording.CreateReference(macro, rec, 0);
                Equal(id, macro.Clone().FrameRecordingId, "clone perdeu cache local");
                var imported = Macro.ParseImported(macro.ToJson());
                Equal("", imported.FrameRecordingId, "importação manteve ligação de cache de outra máquina");
                Assert(imported.VisualReference != null && imported.VisualReference.InvalidReason() == null,
                    "importação descartou a foto incorporada escolhida");
                RoundRecordings.Delete(id);
                Assert(MacroFrameRecording.Open(macro) == null, "cache apagado ainda abre");
                Assert(macro.VisualReference.InvalidReason() == null, "limpeza do cache quebrou foto escolhida");
                using (var picture = macro.VisualReference.Decode()) Equal(new Size(64, 40), picture.Size, "foto mudou após limpeza");
                macro.FrameRecordingId = "fora.json";
                Equal("", macro.Clone().FrameRecordingId, "ID inválido sobreviveu à sanitização local");
            }
            finally { RoundRecordings.Delete(id); }
        }

        private static void TestMacroFrameEmpty3526()
        {
            string id;
            using (var empty = StartMacroFrames3526())
            {
                id = empty.Id;
                Assert(empty.Finish("sem fotos", DateTime.Now) == null, "cache vazio retornou ID pronto");
            }
            Assert(!RoundRecordings.Exists(id), "cache vazio continuou disponível");
            using (var cancelled = StartMacroFrames3526())
            {
                id = cancelled.Id;
                cancelled.Abandon();
                Assert(!cancelled.Accepting && !cancelled.Feed(Backdrop(64, 40, 1), 0), "captura cancelada aceita fotos");
                Assert(cancelled.Finish("fim", DateTime.Now) == null, "captura cancelada virou cache pronto");
            }
            Assert(!RoundRecordings.Exists(id), "captura cancelada ficou guardada");
        }
    }
}
