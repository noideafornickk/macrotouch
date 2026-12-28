using System;
using System.Drawing;
using System.Threading;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void TestMacroFrameTransition()
        {
            using (var capture = StartMacroFrames3526())
            {
                try
                {
                    var sampler = new MacroFrameSampler(capture, new Size(64, 40));
                    var original = Backdrop(64, 40, 30);
                    Assert(capture.Feed(original, 0), "faltou a imagem inicial");
                    Assert(WaitUntil(delegate { return capture.Status.Shots == 1; }, 3000), "inicial pendente");
                    var discarded = Backdrop(64, 40, 50);
                    sampler.Complete(discarded, 140, 160);
                    sampler.Complete(Backdrop(64, 40, 70), 580, 600);
                    Assert(ReferenceEquals(discarded, sampler.TakeBuffer()), "não reaproveitou foto não publicada");
                    sampler.Press(715);
                    sampler.FlushBefore();
                    Assert(WaitUntil(delegate { return capture.Status.Shots == 2; }, 3000), "faltou o quadro antes da tecla");
                    sampler.Complete(Backdrop(64, 40, 80), 740, 760);
                    var green = Backdrop(64, 40, 120);
                    sampler.Complete(green, 900, 920);
                    sampler.Press(985);
                    sampler.FlushBefore();
                    Assert(WaitUntil(delegate { return capture.Status.Shots == 3; }, 3000), "perdeu a janela de compra");
                    Assert(!ReferenceEquals(green, sampler.TakeBuffer()), "devolveu pixels publicados para reuso");
                    sampler.Complete(Backdrop(64, 40, 160), 1060, 1080);
                    Assert(WaitUntil(delegate { return capture.Status.Shots == 4; }, 3000), "foto extra atrasou a regular");
                    sampler.Press(1250);
                    sampler.Complete(Backdrop(64, 40, 180), 1380, 1400);
                    Assert(WaitUntil(delegate { return capture.Status.Shots == 5; }, 3000), "faltou o quadro posterior");
                    Assert(!capture.Offer(original, 1399, true) && !capture.Offer(original, 1400, true) &&
                        !capture.Offer(original, 2000, true), "aceitou horários repetidos, reversos ou reservados");
                    var macro = MacroFrameMacro3526(capture.Id);
                    macro.Steps.Insert(0, new Step { KeyVk = '1', KeyScan = 2, DelayAfterMs = 240 });
                    macro.Steps[1].DelayAfterMs = 240;
                    macro.Steps.Add(new Step { X = 25, X2 = 25, Y = 10, Y2 = 10, DelayAfterMs = 270 });
                    var timing = MacroFrameTiming.Begin(3, 1550);
                    timing.Add(715, 745);
                    timing.Add(985, 1010);
                    timing.Add(1250, 1280);
                    Assert(timing.Bind(macro.Steps), "horários inválidos");
                    capture.Timing = timing;
                    Equal(capture.Id, capture.Finish("fim", DateTime.Now), "não salvou a sequência");
                    var rec = MacroFrameRecording.Open(macro);
                    Equal("0,600,920,1080,1400", Joined(rec.Shots.ConvertAll(s => s.T)), "ordem no índice reaberto");
                    Equal("715,985,1250", Joined(rec.ActionTiming.Starts), "perdeu a hora física");
                    Equal(timing.StepsId, rec.ActionTiming.StepsId, "perdeu o vínculo do relógio");
                    var reference = MacroFrameRecording.CreateReference(macro, rec, 2);
                    Equal("Gravação · 00:00,920", reference.Label, "a foto perdeu precisão ao ser escolhida");
                    Equal("00:00,600", MacroPhotoPicker.TimeLabel(rec.Shots[1].T), "não diferenciou a foto anterior");
                    Equal("00:00,920", MacroPhotoPicker.TimeLabel(rec.Shots[2].T), "rótulo diferente da referência");
                    using (var bmp = reference.Decode())
                        Assert(MeanGap(green, Pixels.FromBitmap(bmp)) < 18, "a imagem anterior mudou na galeria");
                    rec.ActionTiming.Ends.Clear();
                    Assert(rec.Sanitized(rec.Id).ActionTiming == null, "aceitou relógio parcial");
                }
                finally { capture.Discard(); }
            }
        }

        private static void TestMacroFrameBounds()
        {
            Equal(160, MacroFrameSampler.IntervalFor(new Size(1366, 705)), "cadência da janela pequena");
            Equal(250, MacroFrameSampler.IntervalFor(new Size(1920, 1080)), "cadência em 1080p");
            Equal(1000, MacroFrameSampler.IntervalFor(new Size(2560, 1440)), "acelerou captura grande");
            using (var capture = StartMacroFrames3526())
            {
                var sampler = new MacroFrameSampler(capture, new Size(64, 40));
                Assert(capture.Feed(Backdrop(64, 40, 80), 0), "faltou a inicial");
                Assert(WaitUntil(delegate { return capture.Status.Shots == 1; }, 3000), "inicial pendente");
                var large = new MacroFrameSampler(capture, new Size(2560, 1440));
                Assert(!large.ShouldCapture(750) && large.ShouldCapture(1000), "ritmo da tela grande");
                large.Press(1010);
                large.Complete(Backdrop(64, 40, 100), 1000, 1030);
                Assert(large.ShouldCapture(1250), "não repôs a foto cruzada");
                large.Press(1260);
                large.Complete(Backdrop(64, 40, 110), 1250, 1280);
                Assert(!large.ShouldCapture(1500) && !large.ShouldCapture(1750) && large.ShouldCapture(2000),
                    "mais de uma reposição no mesmo segundo");
                sampler.Complete(Backdrop(64, 40, 100), 150, 170);
                sampler.Pause();
                sampler.Press(185);
                sampler.Complete(Backdrop(64, 40, 110), 178, 195);
                sampler.Press(240);
                sampler.FlushBefore();
                sampler.Complete(Backdrop(64, 40, 120), 250, 255);
                sampler.Press(820);
                sampler.FlushBefore();
                Assert(sampler.ShouldCapture(1000), "faltou o segundo regular");
                sampler.Failed(1000);
                Assert(!sampler.ShouldCapture(1160) && sampler.ShouldCapture(2000), "falha não reduziu o custo");
                Assert(sampler.ShouldCapture(13000) && !sampler.ShouldCapture(13160) && sampler.ShouldCapture(13480),
                    "ritmo de uma espera longa");
                Assert(!sampler.ShouldCapture(13640) && sampler.ShouldCapture(13960), "lacuna antes da virada do segundo");
                sampler.Press(14000);
                Assert(sampler.ShouldCapture(14010) && sampler.ShouldCapture(14170), "ação não reativou o ritmo rápido");
                sampler.Complete(Backdrop(64, 40, 140), 14170, 14320);
                Assert(!sampler.ShouldCapture(14480), "captura lenta não reduziu o custo");
                capture.CheckClock(RoundRecorder.LimitMs);
                Assert(!capture.Accepting, "não encerrou sem novas fotos");
                try
                {
                    Equal(capture.Id, capture.Finish("fim", DateTime.Now), "não recuperou a gravação");
                    var rec = RoundRecordings.Open(capture.Id);
                    Equal("0,14320", Joined(rec.Shots.ConvertAll(s => s.T)),
                        "gravou foto antiga, de outra janela ou que cruzou o clique");
                    Assert(!rec.Shots.Exists(s => s.BreakBefore), "falha de captura virou perda de foco");
                }
                finally { capture.Discard(); }
            }
        }

        private static void TestMacroFramePending()
        {
            var previous = RoundRecorder.BeforeWriteForTests;
            using (var entered = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            using (var capture = StartMacroFrames3526())
            {
                try
                {
                    var sampler = new MacroFrameSampler(capture, new Size(64, 40));
                    // Hold the writer outside its lock. Exactly two optional
                    // slots remain, so accepting any ambiguous frame is visible.
                    RoundRecorder.BeforeWriteForTests = delegate { entered.Set(); release.WaitOne(5000); };
                    Assert(capture.Feed(Backdrop(64, 40, 10), 0) && entered.WaitOne(3000), "inicial pendente");
                    // UI receives both actions before the grab returns. The
                    // picture is too early for the key's 60 ms consequence.
                    sampler.Press(325);
                    sampler.Press(390);
                    sampler.Complete(Backdrop(64, 40, 50), 355, 375);
                    sampler.Press(500);
                    sampler.Press(545);
                    sampler.Press(580);
                    sampler.Complete(Backdrop(64, 40, 80), 535, 555);
                    sampler.Press(620);
                    sampler.Complete(Backdrop(64, 40, 100), 610, 620);
                    sampler.Press(660);
                    sampler.Complete(Backdrop(64, 40, 120), 660, 680);
                    // Saturation fails closed even when an omitted mark
                    // would be the only one inside the read.
                    for (int i = 0; i < 40; i++) sampler.Press(750 + i);
                    sampler.Complete(Backdrop(64, 40, 150), 784, 787);
                    sampler.Complete(Backdrop(64, 40, 180), 880, 897);
                    release.Set();
                    Equal(capture.Id, capture.Finish("fim", DateTime.Now), "faltou a galeria");
                    Equal("0,375,897", Joined(RoundRecordings.Open(capture.Id).Shots.ConvertAll(s => s.T)),
                        "aceitou leitura ambígua ou não se recuperou");
                }
                finally
                {
                    release.Set();
                    capture.Discard();
                    RoundRecorder.BeforeWriteForTests = previous;
                }
            }
        }

        private static void TestMacroFrameAfter()
        {
            using (var capture = StartMacroFrames3526())
            {
                try
                {
                    var sampler = new MacroFrameSampler(capture, new Size(64, 40));
                    Assert(capture.Feed(Backdrop(64, 40, 10), 0), "faltou a foto inicial");
                    Assert(WaitUntil(delegate { return capture.Status.Shots == 1; }, 3000), "inicial pendente");
                    sampler.Press(50);
                    sampler.Complete(Backdrop(64, 40, 40), 150, 170);
                    Assert(WaitUntil(delegate { return capture.Status.Shots == 2; }, 3000), "perdeu o resultado da tecla");
                    sampler.Press(210);
                    sampler.FlushBefore();
                    sampler.Complete(Backdrop(64, 40, 60), 310, 330);
                    Assert(WaitUntil(delegate { return capture.Status.Shots == 3; }, 3000), "limitou o resultado do clique pela tecla");
                    sampler.Complete(Backdrop(64, 40, 80), 470, 490);
                    sampler.Pause();
                    sampler.Press(850);
                    sampler.FlushBefore();
                    sampler.Complete(Backdrop(64, 40, 130), 960, 980);
                    // Same sequence as StopFrameSampling, without another tick.
                    sampler.FlushBefore();
                    sampler.Pause();
                    Equal(capture.Id, capture.Finish("fim", DateTime.Now), "faltou a galeria");
                    Equal("0,170,330,980", Joined(RoundRecordings.Open(capture.Id).Shots.ConvertAll(s => s.T)),
                        "perdeu a consequência final ou publicou imagem da pausa");
                }
                finally { capture.Discard(); }
            }
        }

        private static void TestMacroFrameIdle()
        {
            using (var capture = StartMacroFrames3526())
            {
                try
                {
                    var sampler = new MacroFrameSampler(capture, new Size(64, 40));
                    Assert(capture.Feed(Backdrop(64, 40, 10), 0), "faltou a foto inicial");
                    Assert(WaitUntil(delegate { return capture.Status.Shots == 1; }, 3000), "inicial pendente");
                    var reads = new System.Collections.Generic.List<int>();
                    for (int at = 12000; at < 13070; at += sampler.Interval)
                    {
                        if (!sampler.ShouldCapture(at)) continue;
                        reads.Add(at);
                        sampler.FlushBefore();
                        sampler.Complete(Backdrop(64, 40, 110), at, at + 10);
                    }
                    Equal("12000,12480,12960", Joined(reads), "cadência ociosa de 160 ms");
                    Assert(WaitUntil(delegate { return capture.Status.Shots == 2; }, 3000), "regular pendente");
                    sampler.Press(13070);
                    sampler.FlushBefore();
                    Assert(sampler.ShouldCapture(13120), "perdeu a próxima foto regular");
                    sampler.Complete(Backdrop(64, 40, 180), 13120, 13130);
                    Equal(capture.Id, capture.Finish("fim", DateTime.Now), "faltou a galeria");
                    Equal("0,12010,12970,13130", Joined(RoundRecordings.Open(capture.Id).Shots.ConvertAll(s => s.T)),
                        "perdeu o quadro anterior após espera prolongada");
                }
                finally { capture.Discard(); }
            }
        }

        private static void TestMacroFramePriority()
        {
            var previous = RoundRecorder.BeforeWriteForTests;
            using (var entered = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            using (var capture = StartMacroFrames3526())
            {
                try
                {
                    RoundRecorder.BeforeWriteForTests = delegate { entered.Set(); release.WaitOne(3000); };
                    Assert(capture.Feed(Backdrop(64, 40, 10), 0) && entered.WaitOne(3000), "escritor não entrou");
                    Assert(capture.Offer(Backdrop(64, 40, 40), 250, true) &&
                        capture.Offer(Backdrop(64, 40, 70), 500, true), "fila recusou extras com espaço");
                    Assert(!capture.CanSampleExtra && !capture.Offer(Backdrop(64, 40, 90), 750, true), "gastou a última vaga");
                    Assert(capture.Feed(Backdrop(64, 40, 110), 1000), "sem espaço para a foto regular");
                    Equal(0, capture.Status.Skipped, "extra descartada contou como segundo perdido");
                    var still = Backdrop(64, 40, 110);
                    capture.BreakContinuity();
                    var sampler = new MacroFrameSampler(capture, new Size(64, 40));
                    sampler.Failed(1100); // slow mode: no incidental extra grabs to recover the frame
                    Assert(sampler.ShouldCapture(2000), "não tentou a foto regular");
                    sampler.Complete(still, 2000, 2010);
                    Assert(!capture.Feed(still, 2150), "a fila cheia aceitou uma foto");
                    Equal(0, capture.Status.Skipped, "recusa ainda recuperável contou como perda");
                    release.Set();
                    Assert(WaitUntil(delegate { return capture.Status.Shots == 4; }, 5000), "escritor não avançou");
                    Assert(sampler.ShouldCapture(2290), "não repetiu a tentativa no mesmo segundo");
                    sampler.Complete(still, 2290, 2300);
                    Assert(!sampler.ShouldCapture(2500), "mais de uma reposição no ritmo lento");
                    Equal(capture.Id, capture.Finish("fim", DateTime.Now), "não salvou a recuperação");
                    var rec = RoundRecordings.Open(capture.Id);
                    Equal("0,250,500,1000,2300", Joined(rec.Shots.ConvertAll(s => s.T)), "foto recuperada ausente");
                    Equal(0, rec.Skipped, "o segundo recuperado invalidou a gravação");
                    Equal(1, rec.Shots.FindAll(s => s.BreakBefore).Count, "a fila deslocou a marca de foco");
                    Assert(rec.Shots[4].BreakBefore, "a recusa consumiu a interrupção");
                }
                finally
                {
                    release.Set();
                    RoundRecorder.BeforeWriteForTests = previous;
                    capture.Discard();
                }
            }
            var flow = StartRecording("Cadência de Fluxos", DateTime.Now);
            try
            {
                var picture = Backdrop(64, 40, 55);
                Assert(flow.Feed(picture, 0) && !flow.FeedMacroExtra(picture, 300) &&
                    !flow.Feed(picture, 800) && flow.Feed(picture, 1000), "mudou a cadência de Fluxos");
            }
            finally { flow.Abandon(); }
        }

        private static void TestMacroFrameDisk()
        {
            var previous = RoundRecorder.FreeSpaceForTests;
            using (var capture = StartMacroFrames3526())
            {
                try
                {
                    Assert(capture.Feed(Backdrop(64, 40, 50), 0), "faltou a foto inicial");
                    Assert(WaitUntil(delegate { return capture.Status.Shots == 1; }, 3000), "inicial pendente");
                    RoundRecorder.FreeSpaceForTests = delegate { return RoundRecorder.MinFreeToStart - 1; };
                    var sampler = new MacroFrameSampler(capture, new Size(64, 40));
                    sampler.Complete(Backdrop(64, 40, 120), 420, 440);
                    sampler.Press(480);
                    sampler.FlushBefore();
                    Assert(WaitUntil(delegate { return !capture.CanSampleExtra; }, 3000), "não detectou disco baixo");
                    Assert(capture.Accepting && capture.Feed(Backdrop(64, 40, 80), 1000), "perdeu a foto regular");
                    Equal(capture.Id, capture.Finish("fim", DateTime.Now), "não salvou a galeria");
                    Equal("0,1000", Joined(RoundRecordings.Open(capture.Id).Shots.ConvertAll(s => s.T)),
                        "gravou extras usando a reserva");
                }
                finally
                {
                    RoundRecorder.FreeSpaceForTests = previous;
                    capture.Discard();
                }
            }
        }

        private static void TestMacroActionTimes()
        {
            using (var stage = new RecorderStage())
            using (var recorder = new Recorder())
            {
                stage.Front = FakeGame;
                var marks = new System.Collections.Generic.List<long>();
                recorder.FrameAction += marks.Add;
                Assert(recorder.StartDesktop(FakeGame, true), "gravador não iniciou");
                stage.Now = 250; stage.Key(recorder, '1', 2, true);
                stage.Now = 255; recorder.KeyDown('1', 2);
                stage.Now = 282; stage.Key(recorder, '1', 2, false);
                stage.Now = 480; Click(recorder, Native.WM_LBUTTONDOWN, 100, 100);
                stage.Now = 523; Click(recorder, Native.WM_LBUTTONUP, 100, 100);
                stage.Now = 530; Click(recorder, Native.WM_LBUTTONDOWN, 200, 120);
                stage.Now = 583; Click(recorder, Native.WM_LBUTTONUP, 200, 120);
                stage.Now = 1650;
                var steps = recorder.Stop();
                Equal(3, steps.Count, "a coleta mudou os passos");
                Equal(50, steps[1].DelayAfterMs, "mudou o piso de reprodução");
                // The second click moved forward 43 ms to honor the 50 ms
                // floor, consuming the same time from the playback tail.
                Equal(1024, steps[2].DelayAfterMs, "mudou a espera final");
                Equal("250,480,530", Joined(recorder.FrameTiming.Starts), "usou tempos de reprodução");
                Equal("282,523,583", Joined(recorder.FrameTiming.Ends), "perdeu horário de soltar");
                Equal(1650, recorder.FrameTiming.StopMs, "perdeu instante de parada");
                Equal("250", Joined(marks), "repetição de tecla ou janela sem área válida sugeriu foto");
            }
        }

        private static void TestMacroFramePixels()
        {
            var source = Backdrop(65, 40, 60);
            using (var bmp = source.ToBitmap())
            {
                var reusable = new Pixels(65, 40);
                var copied = Pixels.ReadBitmap(bmp, new Rectangle(Point.Empty, bmp.Size), reusable);
                Assert(ReferenceEquals(reusable, copied) && BytesEqual(source.Bgr, copied.Bgr), "linhas com preenchimento");
                var small = Pixels.ReadBitmap(bmp, new Rectangle(1, 2, 32, 18), reusable);
                Assert(!ReferenceEquals(reusable, small) && small.Size == new Size(32, 18), "reuso com tamanho errado");
            }
        }
    }
}
