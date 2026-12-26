using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.4.2: the findings of the 3.4.1 review (revisao-3.4.1). No window
    // beyond the editor's quiet one, no hook, no ADB process and no real
    // input: the emulator is the in-memory fake of KeysRuntime341Tests.
    internal static partial class RegressionTests
    {
        private static void RunFixes342Tests()
        {
            Run("3.4.2 A1: Testar repete a tecla no mesmo AdbInput, também depois de testar um clique; o Cancel da rodada segue definitivo", TestFix342RetestSameInput);
            Run("3.4.2 A1: editor do emulador testa a mesma tecla duas vezes", TestFix342EditorRetest);
            Run("3.4.2 A2: busca no emulador pergunta a saúde só no intervalo e continua olhando a tela", TestFix342FindHonorsInterval);
            Run("3.4.2 A2: busca longa no emulador ainda pausa quando a saúde falha, dentro do intervalo", TestFix342FindStillChecks);
            Run("3.4.2 A3: tecla segurada no emulador pergunta a saúde só no intervalo", TestFix342HeldHonorsInterval);
            Run("3.4.2 A3: tecla segurada longa ainda solta e pausa no intervalo, e o Parar é imediato", TestFix342HeldStillChecks);
            Run("3.4.2 A5: soltura recusada: título e detalhe dizem a falha e o que a limpeza fez", TestFix342ReleaseReport);
        }

        // The emulator's health interval, as MainForm runs an emulator macro:
        // each check starts `adb get-state` and scans the processes.
        private const int Fix342EmulatorIntervalMs = 10000;

        private static bool Fix342TestOnce(IMacroInput input, Step step)
        {
            bool result = false;
            using (var done = new ManualResetEvent(false))
            {
                var run = Player.TestStep(step, input, delegate(bool ok) { result = ok; done.Set(); });
                Assert(done.WaitOne(3000), "o teste não terminou");
                run.Dispose();
            }
            return result;
        }

        private static void TestFix342RetestSameInput()
        {
            var adb = Keys341Adb();
            var sent = new List<string>();
            adb.KeyWriteForTests = delegate(int code, bool down) { lock (sent) sent.Add((down ? "+" : "-") + code); return true; };
            // One input for every test, as MainForm.OpenEditor gives the editor.
            var input = new AdbInput(adb);
            var key = KeyStep('W', 0x11, StepKind.Tap, 0);
            Assert(Fix342TestOnce(input, key), "o 1º Testar da tecla falhou");
            Assert(Fix342TestOnce(input, key), "o 2º Testar da mesma tecla falhou: " + (input.KeyProblem ?? "sem motivo"));
            // A click tested first. Its point is off every screen, so it is
            // refused before any ADB command; its test still cancels.
            var offScreen = new Step { X = Macro.MaxCoordinate + 1, Y = 10, X2 = Macro.MaxCoordinate + 1, Y2 = 10 };
            Assert(!Fix342TestOnce(input, offScreen), "o clique fora de qualquer tela passou");
            Assert(Fix342TestOnce(input, key), "a tecla depois do teste de um clique falhou: " + (input.KeyProblem ?? "sem motivo"));
            string events;
            lock (sent) events = string.Join(",", sent.ToArray());
            Equal("+17,-17,+17,-17,+17,-17", events, "cada teste da tecla não chegou inteiro ao Android falso");
            // A run's own Cancel stays for good: a stopped run presses nothing more.
            var run = new AdbInput(adb);
            run.Cancel();
            Assert(!run.KeyDown(key), "depois do Cancel de uma rodada, a mesma entrada ainda apertou uma tecla");
            lock (sent) Equal(6, sent.Count, "o Cancel da rodada deixou passar um evento");
        }

        private static void TestFix342EditorRetest()
        {
            ResetFormState();
            var adb = Keys341Adb();
            int sent = 0;
            adb.KeyWriteForTests = delegate { Interlocked.Increment(ref sent); return true; };
            var input = new AdbInput(adb);
            var settings = new Settings();
            var m = new Macro { Target = "emulator", Resolution = "1280x720" };
            m.Steps.Add(KeyStep('W', 0x11, StepKind.Tap, 500));
            using (var overlay = new OverlayForm())
            {
                var editor = Quiet<EditorForm>(delegate
                {
                    return new EditorForm(m, input, overlay, Theme.Resolve(settings), settings, delegate { return (RenderSurface)null; }, null);
                });
                using (editor)
                {
                    // This isolated fixture has no MainForm or live BlueStacks.
                    editor.PrepareEmulatorTest = delegate(Step step, Func<bool> current, Action<string, Action> done)
                    { if (current()) done(null, null); };
                    editor.ShowInTaskbar = false;
                    editor.Opacity = 0;
                    editor.Show();
                    Application.DoEvents();
                    var list = typeof(EditorForm).GetField("list", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(editor);
                    list.GetType().GetProperty("SelectedIndex").SetValue(list, 0, null);
                    EditorCall(editor, "FillFields");
                    var hint = EditorField<TextLabel>(editor, "lblHint");
                    for (int attempt = 1; attempt <= 2; attempt++)
                    {
                        hint.Text = "";
                        EditorCall(editor, "TestSelected");
                        var clock = Stopwatch.StartNew();
                        while (clock.ElapsedMilliseconds < 3000 &&
                               !(hint.Text.StartsWith("Tecla enviada", StringComparison.Ordinal) || hint.Text.StartsWith("Falhou", StringComparison.Ordinal)))
                        {
                            Application.DoEvents();
                            Thread.Sleep(10);
                        }
                        StringContains(hint.Text, "Tecla enviada", "o " + attempt + "º Testar da mesma tecla, no mesmo editor");
                    }
                    Equal(4, Volatile.Read(ref sent), "as duas descidas e subidas não chegaram ao Android falso");
                    editor.Hide();
                }
            }
        }

        private static void TestFix342FindHonorsInterval()
        {
            // A cheap and a slow health check (50 ms, like an adb.exe waited for).
            foreach (bool slow in new[] { false, true })
            {
                var view = new ScriptedView(Backdrop(320, 240, slow ? 931 : 921));
                var button = Sticker(30, 20, slow ? 932 : 922);
                var input = new Keys341Input();
                var p = new Player { View = view };
                int asked = 0;
                var m = Keys341Macro(MissingFlowButton(button, 2000));
                try
                {
                    p.Start(m, Keys341Settings(false), input,
                        delegate { Interlocked.Increment(ref asked); if (slow) Thread.Sleep(50); return true; },
                        null, "sem emulador", Fix342EmulatorIntervalMs);
                    Assert(WaitUntil(delegate { return !p.IsRunning; }, 10000), "não terminou");
                    Assert(Volatile.Read(ref asked) <= 2, "a saúde do emulador foi perguntada " + Volatile.Read(ref asked) +
                        " vezes numa busca de 2 s, com intervalo de 10 s" + (slow ? " (saúde lenta)" : ""));
                    Assert(view.Grabs >= 7, "a busca olhou a tela só " + view.Grabs + " vezes em 2 s" + (slow ? " (saúde lenta)" : ""));
                    Equal(1, input.Count("C99"), "o 'não achei' não clicou onde foi gravado");
                }
                finally { p.StopAndWait(1000); }
            }
        }

        private static void TestFix342FindStillChecks()
        {
            var view = new ScriptedView(Backdrop(320, 240, 941));
            var button = Sticker(30, 20, 942);
            var input = new Keys341Input();
            var p = new Player { View = view };
            int healthy = 1;
            long flippedAt = -1, pausedAt = -1;
            var clock = Stopwatch.StartNew();
            p.StateChanged += delegate(PlayerState state, string text)
            {
                if (state == PlayerState.Paused) Interlocked.CompareExchange(ref pausedAt, clock.ElapsedMilliseconds, -1);
            };
            var m = Keys341Macro(MissingFlowButton(button, 4000));
            try
            {
                p.Start(m, Keys341Settings(false), input, delegate { return Volatile.Read(ref healthy) == 1; }, null, "sem emulador", 400);
                Thread.Sleep(700);
                Interlocked.Exchange(ref flippedAt, clock.ElapsedMilliseconds);
                Interlocked.Exchange(ref healthy, 0);
                Assert(WaitUntil(delegate { return Interlocked.Read(ref pausedAt) >= 0; }, 1500),
                    "a busca longa não perguntou a saúde (intervalo de 400 ms)");
                long late = Interlocked.Read(ref pausedAt) - Interlocked.Read(ref flippedAt);
                Assert(late <= 400 + 350, "a pausa veio " + late + " ms depois da falha (intervalo de 400 ms)");
                Thread.Sleep(300);
                Equal(0, input.Count("C99"), "clicou o 'não achei' durante a pausa");
            }
            finally { p.StopAndWait(1500); }
        }

        private static void TestFix342HeldHonorsInterval()
        {
            var input = new Keys341Input();
            var p = new Player();
            int asked = 0;
            var m = Keys341Macro(KeyStep('W', 0x11, StepKind.Down, 2000), KeyStep('W', 0x11, StepKind.Up, 0));
            try
            {
                p.Start(m, Keys341Settings(false), input, delegate { Interlocked.Increment(ref asked); return true; },
                        null, "sem emulador", Fix342EmulatorIntervalMs);
                Assert(WaitUntil(delegate { return !p.IsRunning; }, 6000), "não terminou");
                Equal("+W,-W", input.Joined, "W não foi segurado e solto uma vez");
                Assert(Volatile.Read(ref asked) <= 2, "a saúde do emulador foi perguntada " + Volatile.Read(ref asked) +
                    " vezes em 2 s de W segurado, com intervalo de 10 s");
            }
            finally { p.StopAndWait(1000); }
        }

        private static void TestFix342HeldStillChecks()
        {
            // A health loss in the middle of a long hold is seen within the interval.
            {
                var input = new Keys341Input();
                var p = new Player();
                int healthy = 1;
                long flippedAt = -1, releasedAt = -1;
                var clock = Stopwatch.StartNew();
                input.OnEvent = delegate(string e)
                {
                    if (e == "-W") Interlocked.CompareExchange(ref releasedAt, clock.ElapsedMilliseconds, -1);
                };
                bool paused = false;
                p.StateChanged += delegate(PlayerState state, string text) { if (state == PlayerState.Paused) paused = true; };
                var m = Keys341Macro(KeyStep('W', 0x11, StepKind.Down, 3000), KeyStep('W', 0x11, StepKind.Up, 0));
                try
                {
                    p.Start(m, Keys341Settings(false), input, delegate { return Volatile.Read(ref healthy) == 1; }, null, "sem emulador", 400);
                    Assert(WaitUntil(delegate { return input.Count("+W") == 1; }, 1000), "W não desceu");
                    Thread.Sleep(700);
                    Interlocked.Exchange(ref flippedAt, clock.ElapsedMilliseconds);
                    Interlocked.Exchange(ref healthy, 0);
                    Assert(WaitUntil(delegate { return paused && Interlocked.Read(ref releasedAt) >= 0; }, 1500),
                        "a tecla longa não perguntou a saúde no intervalo (não soltou nem pausou)");
                    long late = Interlocked.Read(ref releasedAt) - Interlocked.Read(ref flippedAt);
                    Assert(late <= 400 + 150, "W só foi solto " + late + " ms depois da falha (intervalo de 400 ms)");
                    Interlocked.Exchange(ref healthy, 1);
                    Assert(WaitUntil(delegate { return !p.IsRunning; }, 6000), "não retomou nem terminou");
                    Equal("+W,-W,+W,-W", input.Joined, "não soltou na pausa e reapertou na volta");
                }
                finally { p.StopAndWait(1000); }
            }
            // Stop during a long hold with the emulator's interval: at once, W released.
            {
                var input = new Keys341Input();
                var p = new Player();
                var m = Keys341Macro(KeyStep('W', 0x11, StepKind.Down, 10000), KeyStep('W', 0x11, StepKind.Up, 0));
                try
                {
                    p.Start(m, Keys341Settings(false), input, delegate { return true; }, null, "sem emulador", Fix342EmulatorIntervalMs);
                    Assert(WaitUntil(delegate { return input.Count("+W") == 1; }, 1000), "W não desceu");
                    Thread.Sleep(200);
                    var clock = Stopwatch.StartNew();
                    Assert(p.StopAndWait(1000), "o Parar não terminou a rodada");
                    Assert(clock.ElapsedMilliseconds < 300, "o Parar levou " + clock.ElapsedMilliseconds + " ms numa tecla longa");
                    Assert(!input.HasPendingKeys, "o Parar deixou W apertado");
                }
                finally { p.StopAndWait(1000); }
            }
        }

        private static void TestFix342ReleaseReport()
        {
            var steps = new Func<Macro>(delegate
            {
                return Keys341Macro(KeyStep('W', 0x11, StepKind.Down, 0), KeyStep('W', 0x11, StepKind.Up, 0), new Step { X = 33 });
            });
            // The up is refused once; the cleanup's new try releases it.
            {
                int ups = 0;
                var input = new Keys341Input { UpResult = delegate { return ++ups > 1; } };
                var p = new Player();
                string ended = "";
                p.Finished += delegate(string text) { ended = text; };
                try
                {
                    p.Start(steps(), Keys341Settings(false), input, delegate { return true; }, null, "", 0);
                    Assert(WaitUntil(delegate { return !p.IsRunning && ended.Length > 0; }, 3000), "não terminou");
                    Equal("Parado: falha ao soltar tecla", ended, "título da soltura recusada");
                    StringContains(p.LastDetail ?? "", "Não confirmei a soltura de W", "o detalhe perdeu a falha inicial");
                    StringContains(p.LastDetail ?? "", "Na nova tentativa, W foi solta.", "o detalhe não disse que a limpeza soltou");
                    Equal(0, input.Count("C33"), "clicou depois da soltura recusada");
                    Assert(!input.HasPendingKeys, "W ficou pendente");
                    // The same player, a next run stopped in its countdown: the
                    // last run's outcome is not said again.
                    var countdown = Keys341Settings(false);
                    countdown.CountdownSec = 2;
                    ended = "";
                    p.Start(steps(), countdown, new Keys341Input(), delegate { return true; }, null, "", 0);
                    Thread.Sleep(200);
                    Assert(p.StopAndWait(2000), "a rodada da contagem não parou");
                    Assert(WaitUntil(delegate { return ended.Length > 0; }, 1000), "a rodada da contagem não disse que parou");
                    Equal("Parado", ended, "título da rodada parada na contagem");
                    Assert((p.LastDetail ?? "").IndexOf("foi solta", StringComparison.Ordinal) < 0,
                        "a rodada seguinte repetiu a soltura da anterior: " + p.LastDetail);
                }
                finally { p.StopAndWait(1000); }
            }
            // The up is always refused: it stays pending and is said so.
            {
                var input = new Keys341Input { UpResult = delegate { return false; } };
                var p = new Player();
                string ended = "";
                p.Finished += delegate(string text) { ended = text; };
                try
                {
                    p.Start(steps(), Keys341Settings(false), input, delegate { return true; }, null, "", 0);
                    Assert(WaitUntil(delegate { return !p.IsRunning && ended.Length > 0; }, 3000), "não terminou");
                    Equal("Parado: soltura de tecla não confirmada", ended, "título da soltura que nunca veio");
                    StringContains(p.LastDetail ?? "", "Não confirmei a soltura de W", "o detalhe perdeu a falha inicial");
                    StringContains(p.LastDetail ?? "", "sem confirmar", "o detalhe não disse que a limpeza falhou");
                    Assert((p.LastDetail ?? "").IndexOf("foi solta", StringComparison.Ordinal) < 0, "disse que soltou uma tecla pendente: " + p.LastDetail);
                    Equal(0, input.Count("C33"), "clicou depois da soltura recusada");
                    Assert(input.HasPendingKeys, "a pendência sumiu sem soltura");
                }
                finally { p.StopAndWait(1000); }
            }
            // The key is refused on the way back from a pause: a key headline.
            {
                int downs = 0, healthy = 1;
                var input = new Keys341Input { DownResult = delegate { return Interlocked.Increment(ref downs) == 1; } };
                var p = new Player();
                string ended = "";
                p.Finished += delegate(string text) { ended = text; };
                var m = Keys341Macro(KeyStep('W', 0x11, StepKind.Down, 1200), new Step { X = 33 }, KeyStep('W', 0x11, StepKind.Up, 0));
                try
                {
                    p.Start(m, Keys341Settings(false), input, delegate { return Volatile.Read(ref healthy) == 1; }, null, "sem foco", 0);
                    Assert(WaitUntil(delegate { return input.Count("+W") > 0; }, 1000), "W não desceu");
                    Interlocked.Exchange(ref healthy, 0);
                    Assert(WaitUntil(delegate { return input.Count("-W") > 0; }, 500), "a pausa não soltou W");
                    Interlocked.Exchange(ref healthy, 1);
                    Assert(WaitUntil(delegate { return !p.IsRunning && ended.Length > 0; }, 3500), "o reaperto recusado não encerrou");
                    Equal("Parado: tecla não apertou", ended, "título do reaperto recusado");
                    StringContains(p.LastDetail ?? "", "reapertar", "o detalhe não disse o reaperto");
                    Equal(0, input.Count("C33"), "clicou depois do reaperto recusado");
                }
                finally { p.StopAndWait(1000); }
            }
        }
    }
}
