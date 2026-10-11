using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunRecorder341Tests()
        {
            Run("3.4.1 R6: combinacoes curtas e Ctrl+clique preservam as teclas seguradas", TestRecorder341ShortCombos);
            Run("3.4.1 R6: empates e intervalos que apenas encostam mantem pares e ordem", TestRecorder341EqualTimes);
            Run("3.4.1 R6: fronteiras 199/200/201 ms e hold longo continuam representaveis", TestRecorder341Thresholds);
            Run("3.4.1 R7: bloco dentro do mouse move inteiro e consome so a folga necessaria", TestRecorder341MovedBlock);
            Run("3.4.1 R7: sobreposicao transitiva move junta e adia o proximo clique so se preciso", TestRecorder341ConnectedBlock);
            Run("3.4.1 R7: soltura impossivel recusa montagem sem apagar os registros", TestRecorder341ImpossibleTiming);
            Run("3.4.1 R7: botoes sobrepostos serializam com o piso de pausa", TestRecorder341OverlappingButtons);
            Run("3.4.1 R7: mouses dentro do bloco cabem ou recusam sem alongar teclas", TestRecorder341MouseInsideKeys);
            Run("3.4.1 R7: arrasto direito descartado nao cria obstaculo temporal", TestRecorder341DiscardedRightDrag);
        }

        // Pure raw records -> production Build. No Start, hooks, windows, input
        // or ADB: even a failed test cannot inject anything into the desktop.
        private static void Recorder341Key(Recorder r, int vk, int scan, long down, long up)
        {
            var type = typeof(Recorder).GetNestedType("KeyCapture", BindingFlags.NonPublic);
            var key = Activator.CreateInstance(type, true);
            SetField(type, key, "Vk", vk); SetField(type, key, "Scan", scan);
            SetField(type, key, "Name", KeyNames.Name(vk, scan));
            SetField(type, key, "DownMs", down); SetField(type, key, "UpMs", up);
            ((IList)typeof(Recorder).GetField("_keys", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(r)).Add(key);
        }

        private static void Recorder341Mouse(Recorder r, long down, long up, bool right)
        {
            var type = typeof(Recorder).GetNestedType("Capture", BindingFlags.NonPublic);
            var click = NewCapture(type, 100, 100, 100, 100, down, up);
            SetField(type, click, "Right", right);
            ((IList)typeof(Recorder).GetField("_captures", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(r)).Add(click);
        }

        private static List<Step> Recorder341Build(Recorder r)
        {
            return (List<Step>)typeof(Recorder).GetMethod("Build", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(r, null);
        }

        private static long Recorder341At(List<Step> steps, int index)
        {
            long t = 0;
            for (int i = 0; i < index; i++) t += steps[i].ActionMs() + steps[i].DelayAfterMs;
            return t;
        }

        private static void Recorder341Edges(List<Step> steps, int vk, long down, long up)
        {
            int d = steps.FindIndex(delegate(Step s) { return s.KeyVk == vk && s.KindValue == StepKind.Down; });
            int u = steps.FindIndex(delegate(Step s) { return s.KeyVk == vk && s.KindValue == StepKind.Up; });
            Assert(d >= 0 && u > d, "faltou o par ordenado de " + vk + ": " + Describe(steps));
            Equal(down, Recorder341At(steps, d), "inicio da tecla " + vk);
            Equal(up, Recorder341At(steps, u), "fim da tecla " + vk);
            foreach (var s in steps) Assert(s.DelayAfterMs >= 0, "pausa negativa");
        }

        private static void TestRecorder341ShortCombos()
        {
            using (var r = new Recorder())
            {
                Recorder341Key(r, KeyNames.VK_LSHIFT, 0x2A, 0, 120);
                Recorder341Key(r, 'A', 0x1E, 40, 90);
                var steps = Recorder341Build(r);
                Equal(4, steps.Count, "Shift+A foi reduzido a toques sucessivos");
                Recorder341Edges(steps, KeyNames.VK_LSHIFT, 0, 120);
                Recorder341Edges(steps, 'A', 40, 90);
            }
            using (var r = new Recorder())
            {
                Recorder341Key(r, KeyNames.VK_LCONTROL, 0x1D, 0, 120);
                Recorder341Mouse(r, 40, 100, false);
                var steps = Recorder341Build(r);
                Recorder341Edges(steps, KeyNames.VK_LCONTROL, 0, 120);
                Equal(40L, Recorder341At(steps, 1), "Ctrl+clique perdeu a hora do clique");
                Assert(!steps[1].IsKey, "o clique sumiu");
            }
            // A tap must not eat 50 ms from the surrounding three-second W.
            using (var r = new Recorder())
            {
                Recorder341Key(r, 'W', 0x11, 0, 3000);
                Recorder341Mouse(r, 100, 150, false);
                Recorder341Edges(Recorder341Build(r), 'W', 0, 3000);
            }
        }

        private static void TestRecorder341EqualTimes()
        {
            using (var r = new Recorder())
            {
                Recorder341Key(r, 'W', 0x11, 0, 500);
                Recorder341Key(r, 'D', 0x20, 0, 500);
                Recorder341Mouse(r, 0, 40, false);
                var steps = Recorder341Build(r);
                Recorder341Edges(steps, 'W', 0, 500);
                Recorder341Edges(steps, 'D', 0, 500);
                Equal(0L, Recorder341At(steps, 2), "o clique empatado saiu do instante");
                Assert(!steps[2].IsKey, "o clique veio antes das teclas empatadas");
            }
            using (var r = new Recorder())
            {
                Recorder341Key(r, KeyNames.VK_LSHIFT, 0x2A, 0, 120);
                Recorder341Mouse(r, 0, 40, false);
                Recorder341Edges(Recorder341Build(r), KeyNames.VK_LSHIFT, 0, 120);
            }
            using (var r = new Recorder())
            {
                Recorder341Key(r, 'W', 0x11, 0, 200);
                Recorder341Key(r, 'D', 0x20, 200, 400);
                var steps = Recorder341Build(r);
                Equal(2, steps.Count, "intervalos sem sobreposicao viraram pares");
                Equal(200L, Recorder341At(steps, 1), "intervalos encostados ganharam pausa");
            }
            using (var r = new Recorder())
            {
                Recorder341Key(r, 'W', 0x11, 0, 500);
                Recorder341Key(r, 'A', 0x1E, 0, 0);
                var steps = Recorder341Build(r);
                Recorder341Edges(steps, 'A', 0, 0);
                Recorder341Edges(steps, 'W', 0, 500);
            }
        }

        private static void TestRecorder341Thresholds()
        {
            foreach (int duration in new[] { 199, 200, 201 })
            {
                using (var r = new Recorder())
                {
                    Recorder341Key(r, 'A', 0x1E, 0, duration);
                    var steps = Recorder341Build(r);
                    Equal(1, steps.Count, "tecla isolada virou par");
                    Equal(duration < 200 ? StepKind.Tap : StepKind.Hold, steps[0].KindValue, "fronteira de toque");
                    Equal(duration < 200 ? 0 : duration, steps[0].DurationMs, "duracao isolada");
                }
                using (var r = new Recorder())
                {
                    Recorder341Key(r, 'A', 0x1E, 0, duration);
                    Recorder341Key(r, 'D', 0x20, 10, 60);
                    var steps = Recorder341Build(r);
                    Recorder341Edges(steps, 'A', 0, duration);
                    Recorder341Edges(steps, 'D', 10, 60);
                }
            }
            using (var r = new Recorder())
            {
                Recorder341Key(r, 'W', 0x11, 0, Macro.MaxStepDurationMs + 1L);
                Recorder341Edges(Recorder341Build(r), 'W', 0, Macro.MaxStepDurationMs + 1L);
            }
        }

        private static void TestRecorder341MovedBlock()
        {
            using (var r = new Recorder())
            {
                Recorder341Mouse(r, 0, 1000, false);
                Recorder341Key(r, 'W', 0x11, 100, 500);
                Recorder341Key(r, 'D', 0x20, 300, 350);
                Recorder341Mouse(r, 1500, 1550, false);
                var steps = Recorder341Build(r);
                Equal(6, steps.Count, r.BuildProblem ?? "bloco incompleto");
                Recorder341Edges(steps, 'W', 1000, 1400);
                Recorder341Edges(steps, 'D', 1200, 1250);
                Equal(1500L, Recorder341At(steps, 5), "o clique seguinte perdeu a folga disponivel");
            }
        }

        private static void TestRecorder341ConnectedBlock()
        {
            using (var r = new Recorder())
            {
                Recorder341Mouse(r, 0, 1000, false);
                Recorder341Key(r, 'W', 0x11, 100, 500);
                Recorder341Key(r, 'D', 0x20, 400, 900);
                Recorder341Key(r, 'E', 0x12, 800, 1200);
                Recorder341Mouse(r, 1500, 1550, false);
                var steps = Recorder341Build(r);
                Recorder341Edges(steps, 'W', 1000, 1400);
                Recorder341Edges(steps, 'D', 1300, 1800);
                Recorder341Edges(steps, 'E', 1700, 2100);
                Equal(2100L, Recorder341At(steps, steps.Count - 1), "o clique seguinte nao teve adiamento minimo");
            }
        }

        private static void TestRecorder341ImpossibleTiming()
        {
            using (var r = new Recorder())
            {
                Recorder341Key(r, 'W', 0x11, 0, 500);
                Recorder341Mouse(r, 100, 1000, false);
                Equal(0, Recorder341Build(r).Count, "uma caminhada foi alongada para caber no clique");
                StringContains(r.BuildProblem ?? "", "tempo da tecla", "a recusa nao explicou o limite");
                Equal(2, r.Count, "a recusa apagou os registros brutos");
                Equal(0, Recorder341Build(r).Count, "reconstruir o mesmo take escondeu a recusa");
                ((IList)typeof(Recorder).GetField("_captures", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(r)).Clear();
                var recovered = Recorder341Build(r);
                Equal(1, recovered.Count, "a tecla bruta nao sobreviveu para reconstruir o take");
                Equal(500, recovered[0].DurationMs, "a recusa modificou a duracao bruta");
                Equal(null, r.BuildProblem, "a recusa antiga sobreviveu a uma montagem valida");
            }
        }

        private static void TestRecorder341OverlappingButtons()
        {
            using (var r = new Recorder())
            {
                Recorder341Mouse(r, 0, 1000, false);
                Recorder341Mouse(r, 200, 800, true);
                Recorder341Key(r, 'W', 0x11, 2000, 2400);
                var steps = Recorder341Build(r);
                Equal(3, steps.Count, r.BuildProblem ?? "eventos sobrepostos sumiram");
                Assert(steps[1].IsRight, "botao direito virou esquerdo");
                Equal(1050L, Recorder341At(steps, 1), "mouse sobreposto nao serializou com pausa minima");
                Equal(600, steps[1].DurationMs, "duracao do direito mudou");
                Equal(2000L, Recorder341At(steps, 2), "a tecla perdeu a folga depois dos mouses");
            }
        }

        private static void TestRecorder341MouseInsideKeys()
        {
            foreach (long end in new[] { 2000L, 1000L })
            using (var r = new Recorder())
            {
                Recorder341Key(r, 'W', 0x11, 0, end);
                Recorder341Mouse(r, 100, 700, false);
                Recorder341Mouse(r, 200, 800, true);
                var steps = Recorder341Build(r);
                if (end == 1000)
                {
                    Equal(0, steps.Count, "o segundo mouse alongou a tecla");
                    Assert(!string.IsNullOrEmpty(r.BuildProblem), "recusa silenciosa");
                }
                else
                {
                    Recorder341Edges(steps, 'W', 0, end);
                    Equal(750L, Recorder341At(steps, 2), "o segundo mouse nao consumiu apenas a folga interna");
                }
            }
        }

        private static void TestRecorder341DiscardedRightDrag()
        {
            using (var stage = new RecorderStage())
            using (var r = new Recorder())
            {
                // Prepare only Handle's state; do not install either hook.
                SetField(typeof(Recorder), r, "_clock", Stopwatch.StartNew());
                SetField(typeof(Recorder), r, "_desktop", true);
                SetField(typeof(Recorder), r, "_chooseFirst", true);
                SetField(typeof(Recorder), r, "_active", true);
                SetField(typeof(Recorder), r, "_gameRoot", FakeGame);
                SetField(typeof(Recorder), r, "_gamePid", 111u);
                stage.Front = FakeGame;
                stage.Now = 0; Click(r, Native.WM_RBUTTONDOWN, 100, 100);
                stage.Now = 1000; Click(r, Native.WM_RBUTTONUP, 300, 100);
                Equal(0, r.Clicks, "arrasto direito virou clique/hold");
                Recorder341Key(r, 'W', 0x11, 100, 500);
                var steps = Recorder341Build(r);
                Equal(1, steps.Count, "arrasto descartado ainda criou um bloco");
                Equal(400, steps[0].DurationMs, "arrasto descartado alterou a tecla");
                Equal(null, r.BuildProblem, "arrasto descartado causou recusa");
            }
        }
    }
}
