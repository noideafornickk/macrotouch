using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterRecorderTail3523Tests()
        {
            Run("3.5.23 espera final: clique único conserva um minuto e não inventa outro intervalo", TestRecorderTailMinute);
            Run("3.5.23 espera final: Stop e reconstrução conservam o instante congelado", TestRecorderTailFrozenStop);
            Run("3.5.23 espera final: toque, Segurar, par e tecla ainda apertada terminam corretamente", TestRecorderTailKeys);
            Run("3.5.23 espera final: tempo fora de foco fica excluído inclusive ao parar pausado", TestRecorderTailPausedClock);
            Run("3.5.23 espera final: filtro de janela mantém o término e o tempo das ações descartadas", TestRecorderTailWindowFilter);
            Run("3.5.23 espera final: pausas limitadas e ações remanejadas não criam tempo negativo", TestRecorderTailLimits);
            Run("3.5.23 espera final: salvar e reabrir mantém a pausa no formato existente", TestRecorderTailRoundTrip);
            Run("3.5.23 espera final: motor respeita a cauda antes do segundo ciclo sem entrada real", TestRecorderTailPlayback);
            Run("3.5.23 espera final: fluxo continua observando reações durante a pausa final", TestRecorderTailFlowReaction);
        }

        // Raw records and a controllable clock only. No Start, native hook,
        // window, screenshot, ADB or system input is created by this fixture.
        private sealed class RecorderTailClock : IDisposable
        {
            internal long Now;
            private readonly Func<long> _before = Recorder.ClockForTests;
            internal RecorderTailClock(Recorder recorder)
            {
                Recorder.ClockForTests = delegate { return Now; };
                SetField(typeof(Recorder), recorder, "_clock", new Stopwatch());
                SetField(typeof(Recorder), recorder, "_active", true);
            }
            public void Dispose() { Recorder.ClockForTests = _before; }
        }

        private static int Tail(List<Step> steps)
        {
            Assert(steps.Count > 0, "faltou o último passo");
            return steps[steps.Count - 1].DelayAfterMs;
        }

        private static void TestRecorderTailMinute()
        {
            foreach (bool desktop in new[] { false, true })
            using (var recorder = new Recorder())
            using (var clock = new RecorderTailClock(recorder))
            {
                SetField(typeof(Recorder), recorder, "_desktop", desktop);
                Recorder341Mouse(recorder, 0, 80, false);
                clock.Now = 60080;
                var steps = recorder.Stop();
                Equal(1, steps.Count, "espera virou clique ou passo artificial");
                Equal(60000, Tail(steps), "o minuto até Stop foi substituído por uma média");
                Equal(StepKind.Tap, steps[0].KindValue, "a espera mudou o tipo do clique");
            }
            using (var recorder = new Recorder())
            using (var clock = new RecorderTailClock(recorder))
            {
                Recorder341Mouse(recorder, 0, 50, false);
                clock.Now = 50;
                Equal(0, Tail(recorder.Stop()), "parar no último clique acrescentou espera");
            }
        }

        private static void TestRecorderTailFrozenStop()
        {
            using (var recorder = new Recorder())
            using (var clock = new RecorderTailClock(recorder))
            {
                Recorder341Mouse(recorder, 100, 150, false);
                Recorder341Mouse(recorder, 1150, 1200, false);
                clock.Now = 31200;
                var stopped = recorder.Stop();
                Equal(1000, stopped[0].DelayAfterMs, "intervalo entre ações foi alterado");
                Equal(30000, Tail(stopped), "cauda não usa a hora de Stop");
                clock.Now = 91200; // Saving, a name dialog, or a delayed rebuild.
                Equal(31200L, recorder.ElapsedMs, "relógio continuou após Stop");
                Equal(30000, Tail(Recorder341Build(recorder)), "reconstruir contou tempo de salvamento");
                Equal(30000, Tail(recorder.Stop()), "Stop repetido avançou o fim da gravação");
            }
        }

        private static void TestRecorderTailKeys()
        {
            foreach (int held in new[] { 80, 600, Macro.MaxStepDurationMs + 1 })
            using (var recorder = new Recorder())
            using (var clock = new RecorderTailClock(recorder))
            {
                Recorder341Key(recorder, 'W', 0x11, 100, 100 + held);
                clock.Now = 100 + held + 60000;
                var steps = recorder.Stop();
                Equal(60000, Tail(steps), "tecla de " + held + " ms perdeu a espera final");
                Equal(held < Recorder.KeyTapThresholdMs ? StepKind.Tap : held <= Macro.MaxStepDurationMs ? StepKind.Hold : StepKind.Up,
                      steps[steps.Count - 1].KindValue, "tipo final da tecla mudou");
            }
            using (var recorder = new Recorder())
            using (var clock = new RecorderTailClock(recorder))
            {
                // A key still held at Stop ends there, without a phantom gap.
                var kind = typeof(Recorder).GetNestedType("KeyCapture", BindingFlags.NonPublic);
                var held = Activator.CreateInstance(kind, true);
                SetField(kind, held, "Vk", (int)'W'); SetField(kind, held, "Scan", 0x11);
                SetField(kind, held, "Name", "W"); SetField(kind, held, "DownMs", 100L);
                var pending = (IDictionary)typeof(Recorder).GetField("_keysDown", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(recorder);
                pending.Add((int)'W', held);
                clock.Now = 2100;
                var steps = recorder.Stop();
                Equal(1, steps.Count, "Stop duplicou a tecla segurada");
                Equal(2000, steps[0].DurationMs, "Stop não encerrou a tecla na hora certa");
                Equal(0, Tail(steps), "tecla encerrada no Stop ganhou espera extra");
                clock.Now = 9900;
                Equal(1, recorder.Stop().Count, "Stop repetido duplicou a soltura");
            }
        }

        private static void TestRecorderTailPausedClock()
        {
            using (var recorder = new Recorder())
            using (var clock = new RecorderTailClock(recorder))
            {
                Recorder341Mouse(recorder, 0, 100, false);
                SetField(typeof(Recorder), recorder, "_chooseFirst", true);
                SetField(typeof(Recorder), recorder, "_pausedMs", 20000L);
                clock.Now = 80100; // 60.1 seconds in the game, 20 elsewhere.
                Equal(60000, Tail(recorder.Stop()), "tempo em outra janela entrou na pausa final");
            }
            using (var recorder = new Recorder())
            using (var clock = new RecorderTailClock(recorder))
            {
                Recorder341Mouse(recorder, 0, 100, false);
                SetField(typeof(Recorder), recorder, "_chooseFirst", true);
                SetField(typeof(Recorder), recorder, "_active", false);
                SetField(typeof(Recorder), recorder, "_pausedMs", 20000L);
                SetField(typeof(Recorder), recorder, "_pauseStartedMs", 80100L);
                clock.Now = 200100; // Still away when the user stops.
                Equal(60000, Tail(recorder.Stop()), "Stop enquanto pausado contou a ausência atual");
                Equal(60100L, recorder.ElapsedMs, "Stop não congelou o relógio ativo");
            }
        }

        private static void TestRecorderTailWindowFilter()
        {
            using (var recorder = new Recorder())
            using (var clock = new RecorderTailClock(recorder))
            {
                var kind = typeof(Recorder).GetNestedType("Capture", BindingFlags.NonPublic);
                var captures = (IList)typeof(Recorder).GetField("_captures", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(recorder);
                var tallyKind = typeof(Recorder).GetNestedType("AppTally", BindingFlags.NonPublic);
                var apps = (IDictionary)typeof(Recorder).GetField("_apps", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(recorder);
                var tally = Activator.CreateInstance(tallyKind, true);
                SetField(tallyKind, tally, "Exe", "game.exe"); apps.Add(111u, tally);
                var area = new Rectangle(0, 0, 800, 600);
                foreach (long time in new[] { 0L, 1000L, 4000L })
                {
                    var capture = NewCapture(kind, 100, 100, 100, 100, time, time + 50);
                    SetField(kind, capture, "Pid", time == 4000 ? 222u : 111u);
                    SetField(kind, capture, "Root", new IntPtr(1111));
                    SetField(kind, capture, "Client", area); SetField(kind, capture, "HasClient", true);
                    captures.Add(capture);
                }
                clock.Now = 5000;
                Equal(950, Tail(recorder.Stop()), "cauda anterior ao filtro");
                clock.Now = 50000;
                Rectangle actual; bool hasArea; int dropped;
                var filtered = recorder.KeepOnWindow("game.exe", new IntPtr(1111), out actual, out hasArea, out dropped);
                Equal(1, dropped, "filtro não retirou a última ação estranha");
                Equal(2, filtered.Count, "filtro retirou ações do jogo");
                Equal(3950, Tail(filtered), "filtro não preservou o término original ou perdeu o intervalo descartado");
                Assert(hasArea && actual == area, "filtro não recuperou a área do jogo");
                clock.Now = 90000;
                Equal(3950, Tail(recorder.KeepOnWindow("game.exe", new IntPtr(1111), out actual, out hasArea, out dropped)),
                      "segundo filtro avançou o tempo de término");
            }
        }

        private static void TestRecorderTailLimits()
        {
            using (var recorder = new Recorder())
            using (var clock = new RecorderTailClock(recorder))
            {
                Recorder341Mouse(recorder, 0, 50, false);
                clock.Now = Macro.MaxDelayAfterMs + 10000L;
                Equal(Macro.MaxDelayAfterMs, Tail(recorder.Stop()), "espera excedeu o limite do formato");
            }
            using (var recorder = new Recorder())
            using (var clock = new RecorderTailClock(recorder))
            {
                Recorder341Mouse(recorder, 0, 1000, false);
                Recorder341Mouse(recorder, 500, 600, true);
                clock.Now = 2000;
                var steps = recorder.Stop();
                Equal(850, Tail(steps), "ação deslocada não consumiu a folga final disponível");
                Assert(steps.TrueForAll(delegate(Step step) { return step.DelayAfterMs >= 0; }), "espera negativa após serializar botões sobrepostos");
            }
            using (var recorder = new Recorder())
            {
                Recorder341Mouse(recorder, 0, 80, false);
                Equal(0, Tail(Recorder341Build(recorder)), "Build sem fim conhecido inventou uma espera");
            }
            using (var recorder = new Recorder())
            using (var clock = new RecorderTailClock(recorder))
            {
                clock.Now = 60000;
                Equal(0, recorder.Stop().Count, "gravação vazia ganhou um passo de espera");
            }
        }

        private static void TestRecorderTailRoundTrip()
        {
            string path = Path.Combine(Path.GetTempPath(), "mt-tail-3523-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                using (var recorder = new Recorder())
                using (var clock = new RecorderTailClock(recorder))
                {
                    Recorder341Mouse(recorder, 0, 80, false);
                    clock.Now = 60080;
                    var macro = new Macro { Target = "desktop", Steps = recorder.Stop() };
                    File.WriteAllText(path, macro.ToJson());
                }
                var reopened = Macro.Load(path);
                Equal(1, reopened.Steps.Count, "salvar acrescentou um passo artificial");
                Equal(60000, Tail(reopened.Steps), "reabrir perdeu a espera final");
                Equal(60000, reopened.CycleMs(1), "duração do ciclo não inclui a espera final");
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        private static List<Step> RecordedShortTail(int tail)
        {
            using (var recorder = new Recorder())
            using (var clock = new RecorderTailClock(recorder))
            {
                Recorder341Mouse(recorder, 0, 50, false);
                clock.Now = 50 + tail;
                return recorder.Stop();
            }
        }

        private static void TestRecorderTailPlayback()
        {
            var input = new KeyLog();
            var player = new Player();
            var settings = PlayerSettings(false);
            settings.Speed = 1; settings.JitterPercent = 0;
            settings.LoopMode = "count"; settings.LoopCount = 2;
            player.Start(new Macro { Steps = RecordedShortTail(300) }, settings, input, null, null, "", 0);
            try
            {
                Assert(WaitUntil(delegate { return input.CountOf("tap100") >= 2; }, 2000), "segundo ciclo não começou");
                Assert(input.At("tap100", 1) - input.At("tap100", 0) >= 280, "segundo ciclo pulou a espera final gravada");
                Assert(WaitUntil(delegate { return player.CyclesDone >= 2; }, 2000), "motor não completou os dois ciclos");
            }
            finally { Assert(player.StopAndWait(2000), "motor não encerrou após a prova da cauda"); }
        }

        private static void TestRecorderTailFlowReaction()
        {
            var view = new ScriptedView(Backdrop(120, 90, 3523));
            var sticker = Sticker(20, 16, 3524);
            var at = new Point(60, 30);
            var input = new KeyLog();
            var run = new FlowRun
            {
                MainName = "Com espera final", Main = RecordedShortTail(1200), MainInput = input,
                MainOnce = true, CheckEveryMs = 25
            };
            run.Reactions.Add(ReactionOn(0, "Durante a espera", sticker, at, new Size(120, 90),
                new List<Step> { new Step { X = 900, Y = 900, X2 = 900, Y2 = 900 } }, input, "continue"));
            var player = new Player { View = view };
            var settings = PlayerSettings(false); settings.Speed = 1; settings.JitterPercent = 0;
            player.StartFlow(run, settings, null, null, "", 0);
            try
            {
                Assert(WaitUntil(delegate { return input.CountOf("tap100") >= 1; }, 2000), "macro principal não começou");
                view.Show("reaction", sticker, at);
                Assert(WaitUntil(delegate { return input.CountOf("tap900") >= 1; }, 900), "espera final impediu observar e executar reação");
                Equal(0, player.CyclesDone, "ciclo terminou antes de cumprir a cauda");
                view.Hide("reaction");
                Assert(WaitUntil(delegate { return player.CyclesDone >= 1; }, 3000), "pausa final não foi retomada após a reação");
                Equal(1, input.CountOf("tap100"), "reação reiniciou o macro em vez de retomar a espera");
            }
            finally { Assert(player.StopAndWait(2000), "fluxo não encerrou após a prova da cauda"); }
        }
    }
}
