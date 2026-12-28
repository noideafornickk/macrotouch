using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterMacroFrameClockTests()
        {
            Run("Imagens do macro: parar em pausa com tecla segurada preserva o relógio", TestFrameClockStopWhileAway);
            Run("Imagens do macro: marca a pressão na área do jogo e vincula só os passos mantidos", TestFrameClockWindowFilter);
        }

        private static void TestFrameClockStopWhileAway()
        {
            using (var stage = new RecorderStage())
            using (var recorder = new Recorder { PrepareGameBeforeRecording = true })
            {
                stage.Front = FakeGame;
                Assert(recorder.StartDesktop(FakeGame, true), "gravador não iniciou");
                recorder.FrameAction += delegate { };
                stage.Now = 2000;
                Assert(recorder.CompleteGamePreparation(), "não concluiu a preparação da foto");
                var clock = recorder.FrameClock();
                stage.Now = 2100; stage.Key(recorder, '1', 2, true);
                Equal(100L, clock(), "a imagem não usou o relógio da tecla");
                stage.Now = 2140; stage.Key(recorder, '1', 2, false);
                stage.Now = 2200; stage.Key(recorder, 'W', 0x11, true);
                Equal(200L, clock(), "o relógio da foto não acompanhou o tempo ativo");
                // Tick between reads. A release one millisecond past the
                // frozen clock invalidates even the preceding tap's times.
                stage.Now = 3000; stage.Front = FakeOther;
                Recorder.ClockForTests = delegate { return stage.Now++; };
                recorder.CheckFront();
                Assert(!recorder.GameInFront, "perda de foco não pausou a gravação");
                stage.Now = 7000;
                var steps = recorder.Stop();
                Equal(2, steps.Count, "perdeu ou duplicou uma tecla na pausa");
                Equal(800, steps[1].DurationMs, "a tecla passou da pausa");
                Equal(0, steps[1].DelayAfterMs, "contou o tempo fora da janela");
                var timing = recorder.FrameTiming;
                Assert(timing != null && timing.Valid(), "a pausa invalidou os horários");
                Equal("100,200", Joined(timing.Starts), "incluiu a preparação");
                Equal("140,1000", Joined(timing.Ends), "soltura fora do relógio ativo");
                Equal(1000, timing.StopMs, "parada fora do instante da pausa");
            }
        }

        private static void TestFrameClockWindowFilter()
        {
            // A real client rectangle on a hidden window. All input is
            // delivered directly to Recorder, never to the desktop.
            using (var target = new QuietForm { ClientSize = new Size(320, 200), ShowInTaskbar = false })
            using (var stage = new RecorderStage())
            using (var recorder = new Recorder())
            {
                var hwnd = target.Handle;
                WindowGeometrySnapshot snapshot;
                Assert(WindowGeometry.TryCapture(hwnd, out snapshot), "faltou a área da janela de ensaio");
                var client = snapshot.ClientBounds;
                int x = client.Left + 15, y = client.Top + 20;
                const uint pid = 4000000001u;
                stage.Front = hwnd;
                Recorder.PidForTests = delegate { return pid; };
                Recorder.WindowAtForTests = delegate(Native.POINT p)
                {
                    return p.Y == y && (p.X == x || p.X == client.Right) ? hwnd : IntPtr.Zero;
                };
                Assert(recorder.StartDesktop(hwnd, true), "gravador não iniciou");
                var tally = PageField<IDictionary>(recorder, "_apps")[pid];
                SetField(tally.GetType(), tally, "Exe", "game.exe");
                var marks = new List<long>();
                recorder.FrameAction += marks.Add;
                stage.Now = 100; stage.Key(recorder, '1', 2, true);
                stage.Now = 115; stage.Key(recorder, '1', 2, true);
                stage.Now = 145; stage.Key(recorder, '1', 2, false);
                stage.Now = 200; Click(recorder, Native.WM_LBUTTONDOWN, x, y);
                Equal("100,200", Joined(marks), "não marcou a pressão antes da soltura ou marcou repetição");
                stage.Now = 250; Click(recorder, Native.WM_LBUTTONUP, x, y);
                stage.Now = 400; Click(recorder, Native.WM_LBUTTONDOWN, client.Right, y);
                stage.Now = 455; Click(recorder, Native.WM_LBUTTONUP, client.Right, y);
                stage.Now = 600; Click(recorder, Native.WM_RBUTTONDOWN, x, y);
                stage.Now = 645; Click(recorder, Native.WM_RBUTTONUP, x, y);
                Equal("100,200", Joined(marks), "a borda, a soltura ou o botão direito sugeriram foto");
                stage.Now = 1000;
                Equal(4, recorder.Stop().Count, "faltou uma ação antes do filtro");
                Rectangle area; bool hasArea; int dropped;
                stage.Now = 4000;
                var steps = recorder.KeepOnWindow("game.exe", hwnd, out area, out hasArea, out dropped);
                Assert(hasArea && area == client && dropped == 1, "o filtro não retirou só a borda");
                Assert(steps.Count == 3 && steps[2].IsRight, "alterou o clique direito do macro");
                var timing = recorder.FrameTiming;
                Assert(timing != null && timing.Valid(), "faltou o vínculo após o filtro");
                Equal("100,200,600", Joined(timing.Starts), "manteve o horário da borda");
                Equal("145,250,645", Joined(timing.Ends), "solturas filtradas incorretamente");
                Equal(1000, timing.StopMs, "o filtro avançou o relógio");

                var macro = new Macro { Name = "Original", Target = "desktop", Steps = steps };
                var renamed = ReferenceMacroSerializer().Deserialize<Macro>(macro.ToJson()).Sanitized();
                renamed.Name = "Outro nome";
                var check = new MacroFrameTiming { Starts = timing.Starts, Ends = timing.Ends, StopMs = timing.StopMs };
                Assert(check.Bind(renamed.Steps) && check.StepsId == timing.StepsId, "renomear rompeu o vínculo");
                renamed.Steps[1].X++; renamed.Steps[1].X2++;
                Assert(check.Bind(renamed.Steps) && check.StepsId != timing.StepsId, "editar o clique manteve o vínculo");
            }
        }
    }
}
