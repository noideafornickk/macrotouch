using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterRecordingFramesIntegration3526Tests()
        {
            Run("3.5.26 captura integrada: foco, processo e tamanho delimitam as imagens da gravação", TestRecordingFrameBoundary3526);
            Run("Fotos auxiliares: perder o foco separa amostras sem avançar o relógio", TestRecordingFrameFocusBreak);
            Run("3.5.26 captura integrada: somente imagens compatíveis acompanham uma nova tomada", TestRecordingFrameBinding3526);
            Run("3.5.26 captura integrada: encerrar desliga timer e drena escritor fora da janela sem novas capturas", TestRecordingFrameFinish3526);
            Run("Fotos auxiliares: fechar ou descartar durante a escrita não deixa vínculo nem fotos com Nunca", TestSlowFrameClose3526);
            Run("Fotos auxiliares: índice final indisponível e edição posterior preservam o macro", TestFrameFailure3526);
            Run("Fotos auxiliares: reabrir limpa a pendência sem dono e preserva a vinculada", TestPendingFrames3526);
            Run("3.5.26 captura integrada: preparar cache não entra no tempo do macro e falha auxiliar não cancela passos", TestRecordingFramePreparation3526);
        }

        private static void TestRecordingFrameBoundary3526()
        {
            var size = new Size(64, 40);
            var state = new ReferenceGuideWindowState { Exists = true, Visible = true, Foreground = true,
                ProcessId = 42, Client = new Rectangle(50, 70, 64, 40) };
            Assert(MainForm.RecordingFrameWindowMatches(state, 42, size), "janela válida recusada");
            Assert(!MainForm.RecordingFrameWindowMatches(null, 42, size), "captura sem janela liberada");
            state.Exists = false; Assert(!MainForm.RecordingFrameWindowMatches(state, 42, size), "janela fechada fotografada"); state.Exists = true;
            state.Visible = false; Assert(!MainForm.RecordingFrameWindowMatches(state, 42, size), "janela invisível fotografada"); state.Visible = true;
            state.Minimized = true; Assert(!MainForm.RecordingFrameWindowMatches(state, 42, size), "janela minimizada fotografada"); state.Minimized = false;
            state.Foreground = false; Assert(!MainForm.RecordingFrameWindowMatches(state, 42, size), "outro aplicativo entrou nas imagens"); state.Foreground = true;
            Assert(!MainForm.RecordingFrameWindowMatches(state, 43, size), "outro processo fotografado");
            Assert(!MainForm.RecordingFrameWindowMatches(state, 0, size), "identidade ausente liberada");
            Assert(!MainForm.RecordingFrameWindowMatches(state, 42, new Size(65, 40)), "novo tamanho misturado à gravação");
            Assert(!MainForm.RecordingFrameTargetLost(state, 42), "a dimensão confundiu a identidade da janela");
            Assert(MainForm.RecordingFrameTargetLost(state, 43), "a troca de processo não interrompeu a sequência");
            state.Foreground = false;
            Assert(MainForm.RecordingFrameTargetLost(state, 42), "a captura em segundo plano não interrompeu a sequência");
            var legacy = RoundRecording.NewSerializer().Deserialize<RecordingShot>("{\"T\":0,\"F\":1,\"W\":64,\"H\":40}");
            Assert(!legacy.BreakBefore, "o índice antigo recebeu uma pausa inexistente");
            var recording = new RoundRecording { Photos = 1 };
            recording.Shots.Add(legacy);
            recording.Shots.Add(new RecordingShot { T = 100, F = 2, W = 64, H = 40, BreakBefore = true });
            recording.Shots.Add(new RecordingShot { T = 200, F = 1, W = 64, H = 40 });
            recording.Sanitized("legado");
            Assert(recording.Shots.Count == 2 && recording.Shots[1].BreakBefore,
                "a foto removida fez perder a interrupção antes da seguinte");
        }

        private static void TestRecordingFrameFocusBreak()
        {
            using (var stage = new RecorderStage())
            using (var form = new MainForm())
            using (var capture = StartMacroFrames3526())
            {
                var recorder = FormField<Recorder>(form, "_recorder");
                var sampler = new MacroFrameSampler(capture, new Size(64, 40));
                var still = Backdrop(64, 40, 20);
                stage.Front = FakeGame;
                Assert(recorder.StartDesktop(FakeGame, true), "não iniciou o relógio de ensaio");
                Action focus = delegate { InvokeForm(form, "OnFrameFocusChanged", Type.EmptyTypes); };
                try
                {
                    SetField(typeof(MainForm), form, "_macroFrames", capture);
                    SetField(typeof(MainForm), form, "_macroFrameSampler", sampler);
                    recorder.StateChanged += focus;
                    Assert(capture.Feed(still, 0) && WaitUntil(delegate { return capture.Status.Shots == 1; }, 3000),
                        "sem a foto inicial");
                    sampler.Complete(Backdrop(64, 40, 80), 145, 160);
                    sampler.Press(180);
                    int generation = FormField<int>(form, "_macroFramesGeneration");
                    stage.Now = 200; stage.Front = FakeOther; recorder.CheckFront();
                    Equal(generation + 1, FormField<int>(form, "_macroFramesGeneration"), "captura em voo não foi invalidada");
                    stage.Now = 8200; stage.Front = FakeGame; recorder.CheckFront();
                    Equal(200L, recorder.ElapsedMs, "o retorno avançou o relógio ativo");
                    sampler.FlushBefore();
                    Assert(WaitUntil(delegate { return capture.Offer(still, 260, true); }, 3000), "sem foto extra do retorno");
                    Assert(capture.Feed(still, 1000), "sem foto regular");
                    // Closing during another absence must not relabel the
                    // previous sample or manufacture a new one.
                    stage.Now = 9100; stage.Front = FakeOther; recorder.CheckFront();
                    Equal(capture.Id, capture.Finish("fim", DateTime.Now), "perdeu as fotos na pausa");
                    var rec = RoundRecordings.Open(capture.Id);
                    Equal("0,260,1000", Joined(rec.Shots.ConvertAll(s => s.T)), "foto antiga vazou na retomada");
                    Assert(!rec.Shots[0].BreakBefore && rec.Shots[1].BreakBefore && !rec.Shots[2].BreakBefore,
                        "limite de foco na amostra errada");
                    Equal(1, rec.Photos, "a pausa duplicou o JPEG");
                    Equal(0, rec.Skipped, "a pausa virou perda de disco");
                }
                finally
                {
                    recorder.StateChanged -= focus;
                    SetField(typeof(MainForm), form, "_macroFrameSampler", null);
                    SetField(typeof(MainForm), form, "_macroFrames", null);
                    recorder.Stop();
                    capture.Discard();
                }
            }
        }

        private static void TestRecordingFrameBinding3526()
        {
            var macro = ReferenceMacroFixture(); var first = ReferenceFixtureForTests();
            string id = RoundRecordings.NewId(DateTime.Now);
            Equal(id, MainForm.CompatibleMacroFrames(macro, first, id), "cache compatível não acompanha a tomada");
            Equal("", MainForm.CompatibleMacroFrames(macro, null, id), "captura desligada/herdada ligou cache");
            Equal("", MainForm.CompatibleMacroFrames(macro, first, "..\\outro"), "caminho arbitrário virou cache");
            macro.AppProcess = "outro.exe";
            Equal("", MainForm.CompatibleMacroFrames(macro, first, id), "cache de outro programa herdado");
            macro = ReferenceMacroFixture(); macro.WindowWidth++;
            Equal("", MainForm.CompatibleMacroFrames(macro, first, id), "cache de outra geometria herdado");
        }

        private static void TestRecordingFrameFinish3526()
        {
            ResetFormState(); string id = null, path = null;
            try
            {
                WithControl3517(false, delegate(MainForm form)
                {
                    var macro = ReferenceMacroFixture(); string why;
                    macro.VisualReference = ReferenceFixtureForTests();
                    path = SaveMacro(macro, "Storage3526 encerramento");
                    typeof(MainForm).GetField("_recordingReference", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, macro.VisualReference);
                    var capture = MacroFrameRecording.Start("Fixture de encerramento", macro.AppProcess,
                        new Size(macro.WindowWidth, macro.WindowHeight), DateTime.Now, out why);
                    Assert(capture != null, why); id = capture.Id;
                    using (var image = firstFrame3526(macro.WindowWidth, macro.WindowHeight)) capture.Feed(Pixels.FromBitmap(image), 0);
                    var timer = new System.Windows.Forms.Timer { Interval = 1000 }; timer.Start();
                    bool timerDisposed = false; timer.Disposed += delegate { timerDisposed = true; };
                    typeof(MainForm).GetField("_macroFrames", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, capture);
                    typeof(MainForm).GetField("_macroFramesTimer", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, timer);
                    // _recording=false: an explicitly invoked tick cannot grab
                    // the desktop merely because a cache object still exists.
                    InvokeForm(form, "CaptureMacroFrame", new Type[0]);
                    Assert(!FormField<bool>(form, "_macroFrameBusy"), "capturou tela fora de gravação");
                    InvokeForm(form, "FinishMacroFrames", new[] { typeof(Macro), typeof(string) }, macro, path);
                    Assert(timerDisposed && FormField<System.Windows.Forms.Timer>(form, "_macroFramesTimer") == null,
                        "encerrar deixou o temporizador de captura ligado");
                    Assert(FormField<MacroFrameRecording>(form, "_macroFrames") == null, "sessão continuou anexada");
                    Assert(PumpUntil(delegate { return Macro.Load(path).FrameRecordingId == id; }, 4000), "não anexou a galeria concluída");
                    Assert(MacroFrameRecording.Open(Macro.Load(path)) != null, "escritor não concluiu o índice da captura");
                    Assert(!File.Exists(Path.Combine(RoundRecordings.FolderOf(id), MacroFrameRecording.PendingFile)), "o vínculo ficou pendente");
                    InvokeForm(form, "FinishMacroFrames", new[] { typeof(Macro), typeof(string) }, macro, path);
                    Equal(0, FormField<System.Collections.ICollection>(form, "_frameSaves").Count, "finalização repetida reutilizou o cache");
                });
            }
            finally { if (id != null) RoundRecordings.Delete(id); if (path != null) File.Delete(path); ResetFormState(); }
        }

        private static void TestSlowFrameClose3526()
        {
            foreach (bool discard in new[] { true, false })
            {
                string path = null, id = null;
                var previous = RoundRecorder.BeforeWriteForTests;
                using (var entered = new ManualResetEvent(false))
                using (var release = new ManualResetEvent(false))
                try
                {
                    WithControl3517(false, delegate(MainForm form)
                    {
                        var macro = ReferenceMacroFixture();
                        macro.VisualReference = ReferenceFixtureForTests();
                        path = SaveMacro(macro, "Storage3526 lento");
                        var capture = StartMacroFrames3526(); id = capture.Id;
                        typeof(MainForm).GetField("_macroFrames", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, capture);
                        typeof(MainForm).GetField("_recordingReference", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, macro.VisualReference);
                        RoundRecorder.BeforeWriteForTests = delegate { entered.Set(); release.WaitOne(10000); };
                        Assert(capture.Feed(Backdrop(64, 40, 138), 0) && entered.WaitOne(3000), "não segurou a escrita");
                        if (discard) InvokeForm(form, "AbandonMacroFrames", new Type[0]);
                        else InvokeForm(form, "FinishMacroFrames", new[] { typeof(Macro), typeof(string) }, macro, path);
                        Equal("", Macro.Load(path).FrameRecordingId, "vínculo gravado antes da conclusão");
                        var closing = new FormClosingEventArgs(CloseReason.WindowsShutDown, false);
                        InvokeForm(form, "OnClosingForm", new[] { typeof(FormClosingEventArgs) }, closing);
                        Assert(!closing.Cancel && !release.WaitOne(0), "bloqueou o desligamento");
                        Equal("", Macro.Load(path).FrameRecordingId, "fechar anexou um índice incompleto");
                    });
                    release.Set();
                    Assert(WaitUntil(delegate { return !Directory.Exists(RoundRecordings.FolderOf(id)); }, 5000), "o descarte lento não acabou");
                    RoundRecordings.Cleanup(0, DateTime.Now, null);
                    var back = Macro.Load(path);
                    Assert(back.FrameRecordingId == "" && back.VisualReference != null && back.Steps.Count == 1, "perdeu o macro ou a foto inicial");
                }
                finally
                {
                    release.Set(); RoundRecorder.BeforeWriteForTests = previous;
                    if (path != null) File.Delete(path);
                    if (id != null) RoundRecordings.Delete(id);
                }
            }
        }

        private static void TestFrameFailure3526()
        {
            foreach (bool edited in new[] { true, false })
            {
                string path = null, id = null;
                try
                {
                    WithControl3517(false, delegate(MainForm form)
                    {
                        var macro = ReferenceMacroFixture(); macro.VisualReference = ReferenceFixtureForTests();
                        path = SaveMacro(macro, "Storage3526 falha");
                        var capture = StartMacroFrames3526(); id = capture.Id;
                        typeof(MainForm).GetField("_macroFrames", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, capture);
                        typeof(MainForm).GetField("_recordingReference", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, macro.VisualReference);
                        Assert(capture.Feed(Backdrop(64, 40, 154), 0), "não iniciou a foto");
                        Assert(WaitUntil(delegate { var r = RoundRecordings.Open(id); return r != null && r.Shots.Count > 0; }, 3000), "faltou o índice parcial");
                        using (var held = edited ? null : File.Open(Path.Combine(RoundRecordings.FolderOf(id), RoundRecording.IndexName),
                            FileMode.Open, FileAccess.Read, FileShare.Read))
                        {
                            InvokeForm(form, "FinishMacroFrames", new[] { typeof(Macro), typeof(string) }, macro, path);
                            if (edited)
                            {
                                var later = Macro.Load(path);
                                later.Steps[0].X = later.Steps[0].X2 = 37;
                                MacroLibrary.SaveOver(later, path);
                            }
                            Assert(PumpUntil(delegate { return FormField<System.Collections.ICollection>(form, "_frameSaves").Count == 0; }, 5000),
                                "o trabalho de fotos ficou pendente");
                        }
                        var back = Macro.Load(path);
                        Assert(back.FrameRecordingId == "" && back.VisualReference != null, "gravou um vínculo sem galeria válida");
                        Equal(edited ? 37 : macro.Steps[0].X, back.Steps[0].X, "sobrescreveu os passos");
                        Assert(WaitUntil(delegate
                        {
                            RoundRecordings.Cleanup(0, DateTime.Now, null);
                            return !Directory.Exists(RoundRecordings.FolderOf(id));
                        }, 5000), "sobrou a galeria sem dono");
                    });
                }
                finally { if (path != null) File.Delete(path); if (id != null) RoundRecordings.Delete(id); }
            }
        }

        private static void TestPendingFrames3526()
        {
            string orphan = ReadyMacroFrames3526(), kept = ReadyMacroFrames3526();
            string path = null;
            try
            {
                path = SaveMacro(MacroFrameMacro3526(kept), "Storage3526 pendente");
                Assert(MacroLibrary.Trash(path), "não preparou o vínculo restaurável");
                RoundRecordings.Cleanup(0, DateTime.Now, null);
                Assert(!RoundRecordings.Exists(orphan), "Nunca preservou uma pendência abandonada");
                Assert(RoundRecordings.Exists(kept), "a limpeza removeu uma galeria já gravada na Lixeira");
            }
            finally
            {
                DeleteMacros("Storage3526 pendente");
                RoundRecordings.Delete(orphan); RoundRecordings.Delete(kept);
            }
        }

        private static Bitmap firstFrame3526(int width, int height)
        { var image = new Bitmap(width, height); using (var g = Graphics.FromImage(image)) g.Clear(Color.Navy); return image; }

        private static void TestRecordingFramePreparation3526()
        {
            var saved = MainForm.RecordingFramesStartForTests;
            try
            {
                foreach (bool failure in new[] { false, true })
                using (var stage = new RecorderStage())
                using (var form = new MainForm())
                {
                    var recorder = FormField<Recorder>(form, "_recorder");
                    recorder.PrepareGameBeforeRecording = true; stage.Front = FakeGame;
                    Assert(recorder.StartDesktop(FakeGame, true), "preparação falsa não começou");
                    typeof(MainForm).GetField("_recording", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, true);
                    int calls = 0;
                    MainForm.RecordingFramesStartForTests = delegate(VisualReference first, IntPtr hwnd)
                    {
                        calls++; Equal(FakeGame, hwnd, "cache recebeu outra janela");
                        Assert(recorder.PreparingGame, "cache abriu depois de liberar as ações");
                        stage.Now = 4000;
                        Equal(0L, recorder.ElapsedMs, "preparação lenta entrou na espera inicial");
                        if (failure) throw new InvalidOperationException("disco indisponível da fixture");
                    };
                    try
                    {
                        InvokeForm(form, "CompleteInitialReference", new[] { typeof(VisualReference), typeof(IntPtr) }, ReferenceFixtureForTests(), FakeGame);
                        Equal(1, calls, "preparação do cache não ocorreu uma única vez");
                        Assert(recorder.IsRecording && !recorder.PreparingGame, "foto auxiliar impediu os passos");
                        Equal(0L, recorder.ElapsedMs, "macro começou com o tempo de criar o cache");
                        stage.Now = 4120; Equal(120L, recorder.ElapsedMs, "relógio não iniciou na fronteira correta");
                        Assert(FormField<VisualReference>(form, "_recordingReference") != null, "foto inicial foi perdida");
                        if (failure) Assert(FormField<string>(form, "_recordNote").Contains("disco indisponível"), "aviso foi trocado pelo texto genérico");
                    }
                    finally
                    {
                        typeof(MainForm).GetField("_recording", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, false);
                        recorder.Stop();
                    }
                }
            }
            finally { MainForm.RecordingFramesStartForTests = saved; ResetFormState(); }
        }
    }
}
