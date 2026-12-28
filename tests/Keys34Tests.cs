using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.4: keys recorded with the clicks, the right button, the keyboard on
    // the screen, and the computer kept awake while a macro runs.
    internal static partial class RegressionTests
    {
        private static void RunKeys34Tests()
        {
            Run("3.4: arquivo: tecla e botão direito vão em Actions; uma versão antiga não vê passo nenhum", TestKeysFileFormat);
            Run("3.4: arquivo: Segura sem Solta ganha Solta no fim; Solta sem Segura sai", TestKeysPairsRepaired);
            Run("3.4: gravador: o clique que escolhe o jogo não entra; tecla só com o jogo na frente; saiu da frente solta e pausa", TestRecorderKeysAndFocus);
            Run("3.4: gravador: tecla do app, tecla Windows e Alt+Tab não entram; repetição do teclado não é tecla nova", TestRecorderLeavesOutKeys);
            Run("3.4: gravador: botão direito clica e segura como o esquerdo; arrastar com o direito não entra; no emulador não entra", TestRecorderRightButton);
            Run("3.4: gravador no emulador: o clique que traz o BlueStacks para a frente não entra", TestRecorderEmulatorFront);
            Run("3.4: motor: com tecla segurada a pausa fica no tempo gravado; fora dela a velocidade encurta", TestPlayerHeldKeyExactPauses);
            Run("3.4: motor: jogo sai da frente com tecla segurada: solta, espera e segura só o que faltava", TestPlayerKeyReleasedOnPause);
            Run("3.4: motor: tecla do app num macro é pulada e dita; parar solta as teclas", TestPlayerSkipsAppKeyAndReleasesOnStop);
            Run("3.4: tela do PC: tecla só vai com o jogo na frente, por scan code", TestDesktopKeyNeedsTheGame);
            Run("3.4: emulador: código Linux da tecla, evento de 24 e 16 bytes, teclado do Android", TestAndroidKeyEncoding);
            Run("3.4: teclado na tela: acende, apaga, tempo em cima; fora das fotos, sem foco nem clique; lugar e tamanho", TestKeysOverlay);
            Run("3.4: ao gravar, a janela e a faixa dizem o que fazer: escolher o jogo, jogar (a janela com as teclas do app), pausado com o que soltou", TestRecordingStrip);
            Run("3.4: editor: linha do tempo só com tecla; Segura por move só o Solta; par sai junto e não inverte", TestEditorKeyPairs);
            Run("3.4: editor: + Tecla recusa tecla do app e a Windows; aceita com Shift; Trocar troca o par", TestEditorAddAndSwapKey);
            Run("3.4: página Janela: teclado na tela liga, desliga, tamanho e lugar salvos", TestWindowPageKeysOverlay);
            Run("3.4: PC acordado só enquanto roda (sem segurar a tela)", TestKeepAwakeWhileRunning);
            Run("3.4/3.5.20: teclado na tela ao rodar um macro: só com Ao rodar um macro ligada, desde o começo, também só de cliques", TestKeysOverlayWhenPlaying);
            Run("3.4: fluxo: o cartão da reação diz o macro que ela roda, sem as teclas dele (3.5.3)", TestReactionCardNamesKeys);
            Run("3.4: janela descartada no meio da gravação leva junto o relógio da faixa e o teclado na tela", TestDisposedWhileRecording);
            Run("3.4: fluxo: reação no meio de uma tecla segurada solta, reage e segura só o que faltava", TestFlowReactionDuringHeldKey);
            Run("3.4: prévia da página Janela acende com a tecla e o clique dados nela", TestKeysPreviewLights);
        }

        // ------------------------------------------------------------------
        // The file

        private sealed class OldStep { public int Kind { get; set; } public int X { get; set; } public int Y { get; set; } }
        private sealed class OldMacro { public List<OldStep> Steps { get; set; } }

        private static Step KeyStep(int vk, int scan, StepKind kind, int delay)
        {
            return new Step { KeyVk = vk, KeyScan = scan, KeyName = KeyNames.Name(vk, scan), KindValue = kind, DelayAfterMs = delay };
        }

        private static void TestKeysFileFormat()
        {
            var m = new Macro { Target = "desktop" };
            m.Steps.Add(KeyStep('W', 0x11, StepKind.Down, 0));
            m.Steps.Add(new Step { X = 10, Y = 20, X2 = 10, Y2 = 20, DelayAfterMs = 300 });
            m.Steps.Add(KeyStep('W', 0x11, StepKind.Up, 100));
            m.Steps.Add(new Step { KeyVk = 'D', KeyScan = 0x20, KeyName = "D", KindValue = StepKind.Hold, DurationMs = 2000, DelayAfterMs = 50 });
            m.Steps.Add(new Step { X = 30, Y = 40, X2 = 30, Y2 = 40, Button = "right", DelayAfterMs = 500 });
            string json = m.ToJson();
            // An older version reads only Steps, and its unknown kinds become clicks.
            var old = new JavaScriptSerializer().Deserialize<OldMacro>(json);
            Assert(old.Steps != null, "o arquivo não tem a lista Steps que as versões antigas leem");
            Equal(0, old.Steps.Count, "uma versão antiga veria passos (teclas viram cliques nela)");
            Assert(json.Contains("\"Actions\""), "os passos novos não foram para Actions");
            // The steps as they were, in this version.
            string path = Path.Combine(Path.GetTempPath(), "mt34-arquivo-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(path, json);
                var back = Macro.Load(path);
                Equal(5, back.Steps.Count, "passos lidos de volta");
                Equal(StepKind.Down, back.Steps[0].KindValue, "Segura W");
                Equal('W', back.Steps[0].KeyVk, "tecla do Segura");
                Equal(StepKind.Up, back.Steps[2].KindValue, "Solta W");
                Equal(2000, back.Steps[3].DurationMs, "Segurar D");
                Assert(back.Steps[4].IsRight, "o clique direito voltou como esquerdo");
                Assert(back.Actions == null, "Actions ficou preenchido depois de ler");
                // A macro of left clicks only keeps the format every version reads.
                var plain = new Macro { Target = "desktop" };
                plain.Steps.Add(new Step { X = 1, Y = 1, X2 = 1, Y2 = 1, DelayAfterMs = 100 });
                var plainOld = new JavaScriptSerializer().Deserialize<OldMacro>(plain.ToJson());
                Equal(1, plainOld.Steps.Count, "macro só de cliques deixou de ser lido pelas versões antigas");
                Assert(!plain.ToJson().Contains("\"Actions\":["), "macro só de cliques foi para Actions");
            }
            finally { try { File.Delete(path); } catch { } }
        }

        private static void TestKeysPairsRepaired()
        {
            var m = new Macro { Target = "desktop" };
            m.Steps.Add(KeyStep('A', 0x1E, StepKind.Up, 10));            // a Solta with no Segura
            m.Steps.Add(KeyStep('W', 0x11, StepKind.Down, 10));
            m.Steps.Add(KeyStep('W', 0x11, StepKind.Down, 10));          // pressed twice
            m.Steps.Add(new Step { X = 5, Y = 5, X2 = 5, Y2 = 5, DelayAfterMs = 100 });
            string path = Path.Combine(Path.GetTempPath(), "mt34-pares-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(path, m.ToJson());
                var back = Macro.Load(path);
                var kinds = new List<string>();
                foreach (var s in back.Steps) kinds.Add(s.IsKey ? KeyNames.Name(s.KeyVk, s.KeyScan) + ":" + s.KindValue : "clique");
                Equal("W:Down|clique|W:Up", string.Join("|", kinds.ToArray()), "pares consertados");
            }
            finally { try { File.Delete(path); } catch { } }
        }

        // ------------------------------------------------------------------
        // The recorder

        private static readonly IntPtr FakeGame = new IntPtr(0x7001), FakeOther = new IntPtr(0x7002), FakeEmu = new IntPtr(0x7003);

        private sealed class RecorderStage : IDisposable
        {
            public long Now;
            public IntPtr Front;
            public readonly HashSet<int> Down = new HashSet<int>();
            public RecorderStage()
            {
                Front = FakeOther;
                Recorder.ClockForTests = delegate { return Now; };
                Recorder.ForegroundForTests = delegate { return Front; };
                Recorder.PidForTests = delegate(IntPtr h) { return h == FakeGame ? 111u : h == FakeEmu ? 333u : 222u; };
                Recorder.WindowAtForTests = delegate(Native.POINT p) { return p.X >= 5000 ? FakeOther : p.X >= 3000 ? FakeEmu : FakeGame; };
                Recorder.KeyIsDownForTests = delegate(int vk) { return Down.Contains(vk); };
            }
            public void Dispose()
            {
                Recorder.ClockForTests = null;
                Recorder.ForegroundForTests = null;
                Recorder.PidForTests = null;
                Recorder.WindowAtForTests = null;
                Recorder.KeyIsDownForTests = delegate { return false; };
            }
            public void Key(Recorder r, int vk, int scan, bool down)
            {
                if (down) { Down.Add(vk); r.KeyDown(vk, scan); }
                else { Down.Remove(vk); r.KeyUp(vk); }
            }
        }

        private static void Click(Recorder r, int msg, int x, int y)
        {
            r.Click(msg, new Native.POINT { X = x, Y = y });
        }

        private static string Describe(List<Step> steps)
        {
            var parts = new List<string>();
            foreach (var s in steps)
            {
                string what = s.IsKey ? KeyNames.Name(s.KeyVk, s.KeyScan) + ":" + s.KindValue + (s.KindValue == StepKind.Hold ? "(" + s.DurationMs + ")" : "")
                                      : (s.IsRight ? "direito:" : "clique:") + s.KindValue + "@" + s.X + "," + s.Y + (s.KindValue == StepKind.Hold ? "(" + s.DurationMs + ")" : "");
                parts.Add(what + "+" + s.DelayAfterMs);
            }
            return string.Join(" | ", parts.ToArray());
        }

        private static void TestRecorderKeysAndFocus()
        {
            using (var stage = new RecorderStage())
            using (var r = new Recorder())
            {
                Assert(r.StartDesktop(IntPtr.Zero, true), "o gravador não ligou");
                Assert(!r.GameChosen, "o jogo foi escolhido antes de um clique");
                // Before the game: nothing counts.
                stage.Now = 100; stage.Key(r, 'W', 0x11, true);
                stage.Now = 200; stage.Key(r, 'W', 0x11, false);
                // The first click chooses the game and is not a step.
                stage.Now = 300; Click(r, Native.WM_LBUTTONDOWN, 100, 100);
                stage.Now = 340; Click(r, Native.WM_LBUTTONUP, 100, 100);
                Assert(r.GameChosen, "o clique não escolheu o jogo");
                Equal(0, r.Count, "o clique que escolhe o jogo entrou");
                stage.Front = FakeGame;
                stage.Now = 400; r.CheckFront();
                Assert(r.GameInFront, "com o jogo na frente a gravação não começou");
                // The recording's clock starts here (400 raw = 0).
                stage.Now = 1400; stage.Key(r, 'W', 0x11, true);                 // 1000
                stage.Now = 1500; Click(r, Native.WM_LBUTTONDOWN, 200, 200);      // 1100
                stage.Now = 1550; Click(r, Native.WM_LBUTTONUP, 200, 200);        // 1150
                stage.Now = 4400; stage.Key(r, 'W', 0x11, false);                 // 4000
                stage.Now = 4500; stage.Key(r, '1', 0x02, true);                  // 4100
                stage.Now = 4580; stage.Key(r, '1', 0x02, false);                 // 4180: a tap
                stage.Now = 5400; stage.Key(r, 'D', 0x20, true);                  // 5000
                stage.Now = 7400; stage.Key(r, 'D', 0x20, false);                 // 7000: nothing inside
                stage.Now = 7500; Click(r, Native.WM_LBUTTONDOWN, 6000, 10);     // on another window: nothing
                stage.Now = 7550; Click(r, Native.WM_LBUTTONUP, 6000, 10);
                stage.Now = 8400; stage.Key(r, 'E', 0x12, true);                  // 8000
                // The game leaves the front with E held: E ends there, the clock stops.
                stage.Front = FakeOther;
                // A key pressed in the other window before the 50 ms check: not the game's.
                stage.Now = 9300; stage.Key(r, 'Q', 0x10, true);
                stage.Now = 9400; r.CheckFront();                                  // 9000
                Assert(!r.GameInFront, "a saída do jogo não pausou");
                Equal("E", string.Join(",", r.ReleasedAtPause.ToArray()), "o que foi solto na saída");
                stage.Now = 9900; stage.Key(r, 'A', 0x1E, true);                  // away: not recorded
                stage.Now = 10000; Click(r, Native.WM_LBUTTONDOWN, 100, 100);    // brings the game back: not a step
                stage.Now = 10040; Click(r, Native.WM_LBUTTONUP, 100, 100);
                stage.Front = FakeGame;
                stage.Now = 12400; r.CheckFront();                                 // 3000 away, not counted
                stage.Now = 12900; Click(r, Native.WM_LBUTTONDOWN, 300, 300);    // 9500
                stage.Now = 12950; Click(r, Native.WM_LBUTTONUP, 300, 300);
                stage.Key(r, 'A', 0x1E, false);                                    // held since away: nothing
                stage.Key(r, 'Q', 0x10, false);
                var steps = r.Stop();
                Equal("W:Down+100 | clique:Tap@200,200+2900 | W:Up+100 | 1:Tap+820 | D:Hold(2000)+1000 | E:Hold(1000)+500 | clique:Tap@300,300+" + steps[steps.Count - 1].DelayAfterMs,
                      Describe(steps), "o que a gravação virou");
                // Stop happened at the final release: no quiet time follows it.
                Equal(0, steps[steps.Count - 1].DelayAfterMs, "pausa do fim do ciclo inventou um intervalo");
            }
        }

        private static void TestRecorderLeavesOutKeys()
        {
            using (var stage = new RecorderStage())
            using (var r = new Recorder())
            {
                var notes = new List<string>();
                r.Noted += delegate(string t) { notes.Add(t); };
                r.AppKeyFilter = delegate(int vk, uint mods) { return vk == '6' && mods == Native.MOD_SHIFT; };
                stage.Front = FakeGame;
                // Started by the record key with the game in front: Shift and 6
                // are down already, and their repeats are no press.
                stage.Down.Add(KeyNames.VK_LSHIFT); stage.Down.Add('6');
                Assert(r.StartDesktop(FakeGame, true), "o gravador não ligou");
                Assert(r.GameChosen && r.GameInFront, "começar pela tecla com o jogo na frente não escolheu o jogo");
                stage.Now = 50; r.KeyDown('6', 0x07);                              // a repeat of the start
                stage.Now = 60; r.KeyDown(KeyNames.VK_LSHIFT, 0x2A);               // a repeat too
                stage.Now = 80; stage.Key(r, '6', 0x07, false);
                stage.Now = 90; stage.Key(r, KeyNames.VK_LSHIFT, 0x2A, false);
                Equal(0, r.Count, "a repetição das teclas que começaram a gravação entrou");
                // Shift + S is an app key here too? No: only Shift + 6.
                stage.Now = 1000; stage.Key(r, KeyNames.VK_LSHIFT, 0x2A, true);
                stage.Now = 1100; stage.Key(r, '6', 0x07, true);                   // the app's: Shift leaves too
                stage.Now = 1150; stage.Key(r, '6', 0x07, false);
                stage.Now = 1200; stage.Key(r, KeyNames.VK_LSHIFT, 0x2A, false);
                stage.Now = 1900; stage.Key(r, KeyNames.VK_LSHIFT, 0x2A, true);    // Shift + Windows + S
                stage.Now = 2000; stage.Key(r, KeyNames.VK_LWIN, 0x15B, true);     // Windows
                stage.Now = 2100; stage.Key(r, 'D', 0x20, true);                   // Win + D
                stage.Now = 2150; stage.Key(r, 'D', 0x20, false);
                stage.Now = 2200; stage.Key(r, KeyNames.VK_LWIN, 0x15B, false);
                stage.Now = 2250; stage.Key(r, KeyNames.VK_LSHIFT, 0x2A, false);
                stage.Now = 3000; stage.Key(r, KeyNames.VK_LMENU, 0x38, true);     // Alt + Tab
                stage.Now = 3050; stage.Key(r, KeyNames.VK_TAB, 0x0F, true);
                stage.Now = 3100; stage.Key(r, KeyNames.VK_TAB, 0x0F, false);
                stage.Now = 3150; stage.Key(r, KeyNames.VK_LMENU, 0x38, false);
                stage.Now = 4000; stage.Key(r, 'S', 0x1F, true);                   // an ordinary key
                stage.Now = 4050; r.KeyDown('S', 0x1F);                            // its repeat
                stage.Now = 4600; stage.Key(r, 'S', 0x1F, false);
                var steps = r.Stop();
                Equal("S:Hold(600)+" + steps[0].DelayAfterMs, Describe(steps), "só a tecla comum entrou");
                string said = string.Join(" / ", notes.ToArray());
                StringContains(said, "Shift + 6 é uma tecla do MacroTouch", "a tecla do app não foi dita");
                StringContains(said, "tecla Windows", "a tecla Windows não foi dita");
                StringContains(said, "Alt + Tab é do Windows", "o Alt+Tab não foi dito");
            }
        }

        private static void TestRecorderRightButton()
        {
            using (var stage = new RecorderStage())
            using (var r = new Recorder())
            {
                var notes = new List<string>();
                r.Noted += delegate(string t) { notes.Add(t); };
                var lights = new List<string>();
                r.ButtonLight += delegate(bool right, bool down) { lights.Add((right ? "R" : "L") + (down ? "+" : "-")); };
                stage.Front = FakeGame;
                Assert(r.StartDesktop(FakeGame, true), "o gravador não ligou");
                stage.Now = 1000; Click(r, Native.WM_RBUTTONDOWN, 100, 100);
                stage.Now = 1080; Click(r, Native.WM_RBUTTONUP, 100, 100);         // a right click
                stage.Now = 2000; Click(r, Native.WM_RBUTTONDOWN, 150, 150);
                stage.Now = 2800; Click(r, Native.WM_RBUTTONUP, 150, 150);         // a right hold
                stage.Now = 3000; Click(r, Native.WM_RBUTTONDOWN, 200, 200);
                stage.Now = 3300; Click(r, Native.WM_RBUTTONUP, 400, 200);         // a right drag: the camera
                stage.Now = 4000; Click(r, Native.WM_LBUTTONDOWN, 250, 250);
                stage.Now = 4050; Click(r, Native.WM_LBUTTONUP, 250, 250);
                var steps = r.Stop();
                Equal("direito:Tap@100,100+920 | direito:Hold@150,150(800)+1200 | clique:Tap@250,250+" + steps[2].DelayAfterMs,
                      Describe(steps), "botão direito gravado");
                StringContains(string.Join(" / ", notes.ToArray()), "Arrastar com o botão direito", "o arrasto com o direito não foi dito");
                Equal("R+,R-,R+,R-,R+,R-,L+,L-", string.Join(",", lights.ToArray()), "o mouse na tela não acendeu os dois botões");
            }
            // Before 3.4 (the auto-clicker's pick): the right button is nothing.
            using (var stage = new RecorderStage())
            using (var r = new Recorder())
            {
                Assert(r.StartDesktop(), "o gravador antigo não ligou");
                stage.Now = 100; Click(r, Native.WM_RBUTTONDOWN, 100, 100);
                stage.Now = 150; Click(r, Native.WM_RBUTTONUP, 100, 100);
                Equal(0, r.Stop().Count, "a escolha da janela gravou o botão direito");
            }
        }

        private static RenderSurface FakeSurface()
        {
            return new RenderSurface { Pid = 333, MainHwnd = FakeEmu, SurfaceHwnd = FakeEmu, Left = 3000, Top = 0, Scale = 1, AndroidW = 1000, AndroidH = 1000 };
        }

        private static void TestRecorderEmulatorFront()
        {
            using (var stage = new RecorderStage())
            using (var r = new Recorder())
            {
                var notes = new List<string>();
                r.Noted += delegate(string t) { notes.Add(t); };
                stage.Front = FakeOther;   // Gravar pressed in MacroTouch
                Assert(r.Start(FakeSurface(), true), "o gravador do emulador não ligou");
                Assert(r.GameChosen && !r.HasStarted, "o emulador devia estar escolhido e ainda não começado");
                stage.Now = 100; Click(r, Native.WM_LBUTTONDOWN, 3100, 100);     // brings BlueStacks forward
                stage.Now = 150; Click(r, Native.WM_LBUTTONUP, 3100, 100);
                Equal(0, r.Count, "o clique que trouxe o BlueStacks entrou");
                stage.Front = FakeEmu;
                stage.Now = 200; r.CheckFront();
                Assert(r.HasStarted && r.GameInFront, "com o BlueStacks na frente a gravação não começou");
                stage.Now = 1000; Click(r, Native.WM_LBUTTONDOWN, 3200, 300);
                stage.Now = 1050; Click(r, Native.WM_LBUTTONUP, 3200, 300);
                stage.Now = 1500; Click(r, Native.WM_RBUTTONDOWN, 3200, 300);
                stage.Now = 1550; Click(r, Native.WM_RBUTTONUP, 3200, 300);
                stage.Now = 2000; stage.Key(r, 'W', 0x11, true);
                stage.Now = 2100; stage.Key(r, 'W', 0x11, false);
                var steps = r.Stop();
                Equal("clique:Tap@200,300+950 | W:Tap+" + steps[1].DelayAfterMs, Describe(steps), "o que entrou no emulador");
                StringContains(string.Join(" / ", notes.ToArray()), "No emulador o botão direito não entra", "o direito no emulador não foi dito");
            }
        }

        // ------------------------------------------------------------------
        // The player

        private sealed class KeyLog : IMacroInput, IKeyInput
        {
            private readonly Stopwatch _clock = Stopwatch.StartNew();
            private readonly List<string> _events = new List<string>();
            private readonly List<long> _times = new List<long>();
            public int LastActionMs { get { return 0; } }
            public bool SupportsPath { get { return false; } }
            public string KeyProblem { get { return null; } }
            public Action<string> OnEvent;
            private void Log(string e)
            {
                lock (_events) { _events.Add(e); _times.Add(_clock.ElapsedMilliseconds); }
                var on = OnEvent;
                if (on != null) on(e);
            }
            public bool Tap(int x, int y, Func<bool> c) { Log("tap" + x); return c == null || !c(); }
            public bool Swipe(int x1, int y1, int x2, int y2, int ms, Func<bool> c) { return Tap(x1, y1, c); }
            public bool Hold(int x, int y, int ms, Func<bool> c) { return Tap(x, y, c); }
            public bool Move(int x, int y) { return true; }
            public bool Press() { return true; }
            public bool Release() { return true; }
            public bool ClickHere(bool right, Func<bool> c) { return Tap(0, 0, c); }
            public void Cancel() { }
            public bool KeyDown(Step key) { Log("+" + KeyNames.Name(key.KeyVk, key.KeyScan)); return true; }
            public bool KeyUp(Step key) { Log("-" + KeyNames.Name(key.KeyVk, key.KeyScan)); return true; }
            public void ReleaseKeys() { Log("soltar-tudo"); }
            public List<KeyValuePair<string, long>> Events()
            {
                lock (_events)
                {
                    var list = new List<KeyValuePair<string, long>>();
                    for (int i = 0; i < _events.Count; i++) list.Add(new KeyValuePair<string, long>(_events[i], _times[i]));
                    return list;
                }
            }
            public long At(string e, int nth)
            {
                int seen = 0;
                foreach (var kv in Events()) if (kv.Key == e && seen++ == nth) return kv.Value;
                return -1;
            }
            public int CountOf(string e) { int n = 0; foreach (var kv in Events()) if (kv.Key == e) n++; return n; }
            public string Joined() { var l = new List<string>(); foreach (var kv in Events()) l.Add(kv.Key); return string.Join(",", l.ToArray()); }
        }

        private static void TestPlayerHeldKeyExactPauses()
        {
            var m = new Macro { Target = "emulator" };
            m.Steps.Add(KeyStep('W', 0x11, StepKind.Down, 400));
            m.Steps.Add(new Step { X = 10, Y = 10, X2 = 10, Y2 = 10, DelayAfterMs = 400 });
            m.Steps.Add(KeyStep('W', 0x11, StepKind.Up, 400));
            m.Steps.Add(new Step { X = 20, Y = 20, X2 = 20, Y2 = 20, DelayAfterMs = 400 });
            // What the keyboard on the screen is told a Segura holds: 400 + the click + 400.
            var clones = new List<Step>();
            foreach (var k in m.Steps) clones.Add(k.Clone());
            Equal(800, Player.RunSteps(clones)[0].PlannedHoldMs, "tempo planejado do Segura W");
            var hold = new List<Step> { new Step { KeyVk = 'D', KeyScan = 0x20, KeyName = "D", KindValue = StepKind.Hold, DurationMs = 2000, DelayAfterMs = 30 } };
            Equal(2000, Player.RunSteps(hold)[0].PlannedHoldMs, "tempo planejado do Segurar D");
            var input = new KeyLog();
            var player = new Player();
            var s = PlayerSettings(false);
            s.Speed = 5;
            player.Start(m, s, input, null, null, "", 0);
            try
            {
                Assert(WaitUntil(delegate { return input.CountOf("+W") >= 2; }, 5000), "o segundo ciclo não começou: " + input.Joined());
            }
            finally { Assert(player.StopAndWait(2000), "o player não parou"); }
            long down = input.At("+W", 0), click = input.At("tap10", 0), up = input.At("-W", 0), after = input.At("tap20", 0), again = input.At("+W", 1);
            Assert(click - down >= 380 && click - down <= 600, "pausa com W segurada encurtou ou esticou: " + (click - down) + " ms (gravada 400)");
            Assert(up - click >= 380 && up - click <= 600, "pausa com W segurada antes do Solta: " + (up - click) + " ms (gravada 400)");
            Assert(after - up <= 250, "fora da tecla a velocidade 5x não encurtou a pausa: " + (after - up) + " ms (gravada 400)");
            Assert(again - after <= 250, "a pausa do fim do ciclo não encurtou: " + (again - after) + " ms");
        }

        private static void TestPlayerKeyReleasedOnPause()
        {
            var m = new Macro { Target = "emulator" };
            m.Steps.Add(new Step { KeyVk = 'W', KeyScan = 0x11, KeyName = "W", KindValue = StepKind.Hold, DurationMs = 1500, DelayAfterMs = 100 });
            var input = new KeyLog();
            var player = new Player();
            var s = PlayerSettings(true);
            s.LoopMode = "count";
            s.LoopCount = 1;
            int healthy = 1;
            var keys = new List<string>();
            player.KeyChanged += delegate(Step k, bool down, bool pause) { lock (keys) keys.Add((down ? "+" : "-") + k.KeyName + (pause ? "(pausa)" : "")); };
            player.Start(m, s, input, delegate { return Interlocked.CompareExchange(ref healthy, 0, 0) != 0; }, null, "pausado", 0);
            try
            {
                Assert(WaitUntil(delegate { return input.CountOf("+W") >= 1; }, 2000), "W não foi apertada");
                Thread.Sleep(400);
                Interlocked.Exchange(ref healthy, 0);
                Assert(WaitUntil(delegate { return input.CountOf("-W") >= 1; }, 1000), "o jogo saiu da frente e W ficou apertada: " + input.Joined());
                Thread.Sleep(700);
                Equal(1, input.CountOf("+W"), "W voltou a ser apertada com o jogo fora da frente");
                Interlocked.Exchange(ref healthy, 1);
                Assert(WaitUntil(delegate { return input.CountOf("-W") >= 2; }, 3000), "W não foi apertada de novo e solta: " + input.Joined());
            }
            finally { Assert(player.StopAndWait(2000), "o player não parou"); }
            long held = (input.At("-W", 0) - input.At("+W", 0)) + (input.At("-W", 1) - input.At("+W", 1));
            Assert(held >= 1350 && held <= 1800, "W ficou apertada " + held + " ms no total (o gravado são 1500)");
            string said;
            lock (keys) said = string.Join(",", keys.ToArray());
            Equal("+W,-W(pausa),+W(pausa),-W", said, "o teclado na tela não soube da pausa");
        }

        private static void TestPlayerSkipsAppKeyAndReleasesOnStop()
        {
            var m = new Macro { Target = "emulator" };
            m.Steps.Add(KeyStep(KeyNames.VK_LSHIFT, 0x2A, StepKind.Down, 0));
            m.Steps.Add(KeyStep('6', 0x07, StepKind.Tap, 0));
            m.Steps.Add(KeyStep(KeyNames.VK_LSHIFT, 0x2A, StepKind.Up, 100));
            m.Steps.Add(KeyStep('7', 0x08, StepKind.Down, 0));                 // an app key held: skipped
            m.Steps.Add(KeyStep('7', 0x08, StepKind.Up, 0));                   // and its Solta: nothing sent
            m.Steps.Add(KeyStep('D', 0x20, StepKind.Down, 5000));
            m.Steps.Add(KeyStep('D', 0x20, StepKind.Up, 100));
            var input = new KeyLog();
            var player = new Player();
            player.AppKeyFilter = delegate(int vk, uint mods) { return (vk == '6' && mods == Native.MOD_SHIFT) || (vk == '7' && mods == 0); };
            var said = new List<string>();
            player.Notice += delegate(string t) { lock (said) said.Add(t); };
            player.Start(m, PlayerSettings(false), input, null, null, "", 0);
            Assert(WaitUntil(delegate { return input.CountOf("+D") >= 1; }, 3000), "o macro não chegou ao D: " + input.Joined());
            Assert(player.StopAndWait(2000), "o player não parou");
            Equal(0, input.CountOf("+6"), "a tecla do app foi apertada pelo macro");
            Equal(0, input.CountOf("-6"), "a tecla do app pulada foi solta mesmo assim");
            Equal(0, input.CountOf("+7") + input.CountOf("-7"), "o Segura/Solta de uma tecla do app mandou algo: " + input.Joined());
            Equal(1, input.CountOf("+Shift"), "o Shift em volta dela sumiu");
            Assert(input.CountOf("-D") >= 1, "parar no meio do Segura D deixou D apertada: " + input.Joined());
            string all;
            lock (said) all = string.Join(" / ", said.ToArray());
            StringContains(all, "é uma tecla do MacroTouch; pulei", "o pulo não foi dito");
        }

        private static void TestDesktopKeyNeedsTheGame()
        {
            var sent = new List<string>();
            IntPtr front = FakeOther;
            DesktopInput.SendKeyForTests = delegate(Step k, bool up) { lock (sent) sent.Add((up ? "-" : "+") + k.KeyScan.ToString("X")); return true; };
            DesktopInput.ForegroundForTests = delegate { return front; };
            try
            {
                var input = new DesktopInput();
                input.SetTargetWindow(FakeGame);
                var w = KeyStep('W', 0x11, StepKind.Down, 0);
                Assert(!input.KeyDown(w), "a tecla foi com outra janela na frente");
                StringContains(input.KeyProblem ?? "", "o jogo não está na frente", "o motivo da recusa");
                front = FakeGame;
                Assert(input.KeyDown(w), "a tecla não foi com o jogo na frente");
                var up = KeyStep(KeyNames.VK_UP, 0x148, StepKind.Down, 0);
                Assert(input.KeyDown(up), "a seta não foi");
                input.ReleaseKeys();
                Equal("+11,+148,-148,-11", string.Join(",", sent.ToArray()), "o que foi para o Windows");
            }
            finally
            {
                DesktopInput.SendKeyForTests = null;
                DesktopInput.ForegroundForTests = null;
            }
        }

        private static void TestAndroidKeyEncoding()
        {
            Equal(17, KeyNames.LinuxCode('W', 0x11), "W");
            Equal(28, KeyNames.LinuxCode(KeyNames.VK_RETURN, 0x1C), "Enter");
            Equal(96, KeyNames.LinuxCode(KeyNames.VK_RETURN, 0x11C), "Enter do teclado numérico");
            Equal(103, KeyNames.LinuxCode(KeyNames.VK_UP, 0x148), "seta para cima");
            Equal(105, KeyNames.LinuxCode(KeyNames.VK_LEFT, 0x14B), "seta para a esquerda");
            Equal(97, KeyNames.LinuxCode(KeyNames.VK_RCONTROL, 0x11D), "Ctrl da direita");
            Equal(100, KeyNames.LinuxCode(KeyNames.VK_RMENU, 0x138), "AltGr");
            Equal(119, KeyNames.LinuxCode(KeyNames.VK_PAUSE, 0x45), "Pause");
            Equal(57, KeyNames.LinuxCode(KeyNames.VK_SPACE, 0x39), "Espaço");
            string head = "", ev;
            for (int i = 0; i < 16; i++) head += "\\0000";
            ev = Adb.EventOctal(24, 1, 17, 1);
            Equal(head + "\\0001\\0000\\0021\\0000\\0001\\0000\\0000\\0000", ev, "evento de 24 bytes (Android 64 bits)");
            Equal(16 * 5, Adb.EventOctal(16, 0, 0, 0).Length, "evento de 16 bytes (32 bits)");
            string listing = "add device 1: /dev/input/event4\n  name:     \"BlueStacks Virtual Touch\"\n  events:\n    ABS (0003): ABS_MT_POSITION_X\n" +
                             "add device 2: /dev/input/event2\n  name:     \"Gamepad\"\n  events:\n    KEY (0001): KEY_W BTN_A\n" +
                             "add device 3: /dev/input/event3\n  name:     \"BlueStacks Virtual Keyboard\"\n  events:\n    KEY (0001): KEY_ESC KEY_W KEY_E\n";
            Equal("/dev/input/event3", Adb.KeyboardDevice(listing), "o teclado do Android");
            Equal("/dev/input/event2", Adb.KeyboardDevice(listing.Replace("Virtual Keyboard", "Virtual Thing")), "sem nome de teclado, o primeiro com W");
            Equal(null, Adb.KeyboardDevice("add device 1: /dev/input/event4\n  name: \"touch\"\n"), "sem tecla W nenhuma");
        }

        // ------------------------------------------------------------------
        // The keyboard on the screen

        private static void TestKeysOverlay()
        {
            long now = 0;
            KeysArt.ClockForTests = delegate { return now; };
            try
            {
                // Where the keys land on the drawing.
                Equal("W", KeysArt.Caps[KeysArt.CapOf('W', 0x11)].Label, "W");
                Equal("", KeysArt.Caps[KeysArt.CapOf(KeyNames.VK_SPACE, 0x39)].Label, "Espaço");
                Equal("↑", KeysArt.Caps[KeysArt.CapOf(KeyNames.VK_UP, 0x148)].Label, "seta");
                Equal("8", KeysArt.Caps[KeysArt.CapOf(KeyNames.VK_UP, 0x48)].Label, "o 8 do teclado numérico (sem Num Lock)");
                Equal("AltGr", KeysArt.Caps[KeysArt.CapOf(KeyNames.VK_RMENU, 0x138)].Label, "AltGr");
                Equal("Pause", KeysArt.Caps[KeysArt.CapOf(KeyNames.VK_PAUSE, 0x45)].Label, "Pause");
                Equal("Num", KeysArt.Caps[KeysArt.CapOf(KeyNames.VK_NUMLOCK, 0x45)].Label, "Num Lock");
                Equal("Enter", KeysArt.Caps[KeysArt.CapOf(KeyNames.VK_RETURN, 0x1C)].Label, "Enter");

                var art = new KeysArt { Recording = true };
                int w = KeysArt.CapOf('W', 0x11);
                art.KeyDown('W', 0x11, "W", 0, false);
                Assert(art.IsLit(w), "W não acendeu");
                now = 100;
                Equal(0, art.Chips().Count, "um toque ganhou o tempo em cima");
                now = 3200;
                Equal("W|3,2 s", string.Join("|", art.Chips()[0], 0, 2), "tempo em cima da tecla ao gravar");
                art.KeyUp('W', 0x11, false);
                Assert(!art.IsLit(w) && art.Animating, "W solta não apagou devagar");
                // 3.5.20: after the white, the green border goes too (Keys3520Tests).
                now = 3200 + KeysArt.TrailMs + 1;
                Assert(!art.Animating, "a tecla continuou apagando");
                // Playing: of how long, and the pause's wording.
                var play = new KeysArt();
                now = 10000;
                play.KeyDown('W', 0x11, "W", 10000, false);
                now = 17400;
                Equal("W|7,4| de 10,0 s", string.Join("|", play.Chips()[0], 0, 3), "tempo ao rodar");
                play.KeyUp('W', 0x11, true);
                Equal("W|solta| · faltam 2,6 s|off", string.Join("|", play.Chips()[0]), "pausa soltou W");
                now = 30000;
                play.KeyDown('W', 0x11, "W", 10000, true);
                now = 31000;
                Equal("W|8,4| de 10,0 s", string.Join("|", play.Chips()[0], 0, 3), "de volta, o tempo continua");
                play.Button(true, true);
                Assert(play.RightLit && !play.LeftLit, "o botão direito não acendeu sozinho");
                // 3.5.20: no key has a border it was not pressed for (up to
                // 3.5.19 the macro's keys were green the whole run).
                Equal(KeysArt.PlainEdge, play.CapOutline(KeysArt.CapOf('D', 0x20)).Color, "uma tecla nunca apertada ganhou borda");

                // The places, and the strip.
                var screen = new Rectangle(0, 0, 1920, 1040);
                var size = new Size(438, 136);
                Equal(new Point(16, 1040 - 16 - 136), KeysArt.PlaceOn(screen, size, "bl", Rectangle.Empty, 1f).Location, "inferior esquerdo");
                Equal(new Point((1920 - 438) / 2, 16), KeysArt.PlaceOn(screen, size, "tc", Rectangle.Empty, 1f).Location, "superior central");
                Equal(new Point(1920 - 16 - 438, 16), KeysArt.PlaceOn(screen, size, "tr", Rectangle.Empty, 1f).Location, "superior direito");
                var strip = new Rectangle(1920 - 12 - 384, 12, 384, 84);
                Equal(strip.Bottom + 8, KeysArt.PlaceOn(screen, size, "tr", strip, 1f).Top, "no canto da faixa, embaixo dela");
                var stripLow = new Rectangle(1920 - 12 - 384, 1040 - 12 - 84, 384, 84);
                Equal(stripLow.Top - 8 - 136, KeysArt.PlaceOn(screen, size, "br", stripLow, 1f).Top, "no canto de baixo da faixa, em cima dela");
                Equal(new Point(16, 16), KeysArt.PlaceOn(screen, size, "tl", strip, 1f).Location, "a faixa no outro canto não muda nada");
                var big = new KeysArt { Size = 1.6f };
                var small = new KeysArt { Size = 0.6f };
                Assert(big.Measure().Width > small.Measure().Width * 2.4, "o tamanho não mudou o teclado");

                // The window: out of the pictures, no focus, no click.
                using (var o = new KeysOverlay())
                {
                    o.Place(new Rectangle(-3000, -3000, 438, 136));
                    uint aff;
                    Assert(Native.GetWindowDisplayAffinity(o.Handle, out aff) && aff == Native.WDA_EXCLUDEFROMCAPTURE, "o teclado na tela sai nas fotos (afinidade " + aff + ")");
                    Assert(o.Excluded, "o teclado não sabe que está fora das fotos");
                    int ex = GetWindowLong(o.Handle, -20 /* GWL_EXSTYLE */);
                    Assert((ex & Native.WS_EX_TRANSPARENT) != 0, "o clique não atravessa o teclado");
                    Assert((ex & Native.WS_EX_NOACTIVATE) != 0, "o teclado pode pegar o foco");
                    var hit = SendMessage(o.Handle, 0x0084, IntPtr.Zero, IntPtr.Zero);
                    Equal(new IntPtr(-1), hit, "o teclado responde ao clique");
                    o.HideOverlay();
                }
            }
            finally { KeysArt.ClockForTests = null; }
        }

        // ------------------------------------------------------------------
        // The strip while recording

        private static void TestRecordingStrip()
        {
            ResetFormState();
            try
            {
                MacroLibrary.Ensure();
                var seedPath = MacroLibrary.Save(StepsMacro("Faixa 3.4", "desktop"), "faixa-34");
                using (var stage = new RecorderStage())
                using (var form = new MainForm())
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, seedPath);
                    InvokeForm(form, "SwitchMacroMode", new[] { typeof(string) }, "desktop");
                    var settings = FormField<Settings>(form, "_settings");
                    var fixtureKeys = RecordingFixtureKeys341();
                    settings.RecordKey = fixtureKeys[0];
                    settings.PlayKey = fixtureKeys[1];
                    settings.PlayKey2 = fixtureKeys[2];
                    typeof(MainForm).GetField("_hotkeys", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, null);
                    const uint CS = Native.MOD_CONTROL | Native.MOD_SHIFT;
                    Assert((bool)InvokeForm(form, "IsAppKey", new[] { typeof(int), typeof(uint) }, 0x78, CS), "Ctrl + Shift + F9 não é tecla do app");
                    Assert(!(bool)InvokeForm(form, "IsAppKey", new[] { typeof(int), typeof(uint) }, 0x78, 0u), "F9 sozinho virou tecla do app");
                    Assert(!(bool)InvokeForm(form, "IsAppKey", new[] { typeof(int), typeof(uint) }, 0x7A, CS), "a tecla da 2ª vaga contou sem a 2ª vaga");
                    Func<string[]> texts = delegate
                    {
                        var args = new object[4];
                        typeof(MainForm).GetMethod("RecordingTexts", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, args);
                        return new[] { (string)args[0], (string)args[1], (string)args[2], ((bool)args[3]) ? "aviso" : "" };
                    };
                    // 3.6: the strip has words of its own under the row; the ones above are the window's.
                    Func<string> line = delegate { return InvokeForm(form, "RecordingLine", new Type[0]).ToString(); };
                    var sizeOf = typeof(MainForm).GetProperty("CompactSize", BindingFlags.Instance | BindingFlags.NonPublic);
                    int narrow = ((Size)sizeOf.GetValue(form, null)).Width;
                    InvokeForm(form, "StartRecording", new Type[0]);
                    Assert(FormField<bool>(form, "_recording"), "a gravação não começou");
                    var recorder = FormField<Recorder>(form, "_recorder");
                    var t = texts();
                    Equal("Clique no jogo", t[0], "antes do jogo");
                    StringContains(t[2], "Esse clique só escolhe o jogo e não entra no macro.", "a linha antes do jogo");
                    Equal("Esse clique só escolhe o jogo", line(), "a linha da faixa antes do jogo");
                    Assert(((Size)sizeOf.GetValue(form, null)).Width > narrow, "a faixa não alargou para gravar");
                    Equal("rec", FormField<string>(form, "_keysOverlayMode"), "o teclado na tela não apareceu ao gravar");
                    stage.Now = 100; Click(recorder, Native.WM_LBUTTONDOWN, 100, 100);
                    stage.Now = 150; Click(recorder, Native.WM_LBUTTONUP, 100, 100);
                    stage.Front = FakeGame;
                    stage.Now = 200; recorder.CheckFront();
                    stage.Now = 8200; stage.Key(recorder, 'W', 0x11, true);
                    // The record key, pressed in the game: the window told the recorder it is its own.
                    stage.Now = 8205; stage.Key(recorder, KeyNames.VK_LCONTROL, 0x1D, true);
                    stage.Now = 8210; stage.Key(recorder, KeyNames.VK_LSHIFT, 0x2A, true);
                    stage.Now = 8220; stage.Key(recorder, 0x78, 0x43, true);
                    stage.Now = 8230; stage.Key(recorder, 0x78, 0x43, false);
                    stage.Now = 8240; stage.Key(recorder, KeyNames.VK_LSHIFT, 0x2A, false);
                    stage.Now = 8245; stage.Key(recorder, KeyNames.VK_LCONTROL, 0x1D, false);
                    Equal(1, recorder.Count, "a tecla de gravar entrou na gravação pela janela principal");
                    // Said on the line for a few seconds, then the line of the app's keys again.
                    Equal("Ctrl + Shift + F9 é uma tecla do MacroTouch: não entrou.", texts()[2], "a tecla do app apertada não foi dita na janela");
                    Equal("Ctrl + Shift + F9 é uma tecla do MacroTouch: não entrou", line(), "a tecla do app apertada não foi dita na faixa");
                    typeof(MainForm).GetField("_recordNoteUntil", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, Environment.TickCount - 1);
                    var player0 = (Player)FormField<Array>(form, "_slots").GetValue(0).GetType().GetField("Player").GetValue(FormField<Array>(form, "_slots").GetValue(0));
                    Assert(player0.AppKeyFilter != null && player0.AppKeyFilter(0x78, CS) && !player0.AppKeyFilter('W', 0),
                           "o motor não recebeu da janela as teclas do app");
                    t = texts();
                    Equal("Gravando", t[0], "gravando");
                    StringContains(t[1], "· 0:08 · 1 ação", "o tempo e as ações");
                    Equal("Não entram: Ctrl + Shift + F9 e Ctrl + Shift + F10 (teclas do app), a tecla Windows e o Alt+Tab.", t[2], "a linha das teclas do app (a do lado 2 só com dois lados)");
                    Equal("Jogue como sempre · o botão vermelho termina", line(), "a linha da faixa gravando (sem tecla de gravar no ar)");
                    stage.Front = FakeOther;
                    stage.Now = 9000; recorder.CheckFront();
                    t = texts();
                    Equal("Pausado", t[0], "pausado");
                    StringContains(t[1], "saiu da frente", "o porquê da pausa");
                    Equal("Soltei W. A gravação espera o jogo voltar.", t[2], "o que foi solto");
                    Equal("aviso", t[3], "a linha da pausa não ficou em aviso");
                    StringContains(line(), " saiu da frente · soltei W; volte ao jogo", "a linha da faixa na pausa");
                    InvokeForm(form, "StopRecording", new Type[0]);
                    Assert(!FormField<bool>(form, "_recording"), "a gravação não parou");
                    Equal(narrow, ((Size)sizeOf.GetValue(form, null)).Width, "a faixa não voltou ao tamanho");
                    Equal("", FormField<string>(form, "_keysOverlayMode"), "o teclado na tela ficou depois de gravar");
                }
            }
            finally { ResetFormState(); }
        }

        // ------------------------------------------------------------------
        // The editor

        private static T EditorField<T>(EditorForm f, string name)
        {
            return (T)typeof(EditorForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(f);
        }

        private static object EditorCall(EditorForm f, string name, params object[] args)
        {
            return typeof(EditorForm).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(f, args);
        }

        private static Macro WalkMacro()
        {
            var m = new Macro { Target = "desktop", Resolution = "1920x1080" };
            m.Steps.Add(KeyStep('W', 0x11, StepKind.Down, 3000));                                  // 1 Segura W
            m.Steps.Add(KeyStep('1', 0x02, StepKind.Tap, 3000));                                   // 2 Tecla 1
            m.Steps.Add(new Step { X = 812, Y = 470, X2 = 812, Y2 = 470, DelayAfterMs = 2000 });  // 3 Clique
            m.Steps.Add(new Step { KeyVk = 'D', KeyScan = 0x20, KeyName = "D", KindValue = StepKind.Hold, DurationMs = 2000, DelayAfterMs = 30 }); // 4
            m.Steps.Add(KeyStep('W', 0x11, StepKind.Up, 270));                                    // 5 Solta W
            m.Steps.Add(KeyStep('E', 0x12, StepKind.Tap, 1000));                                   // 6
            return m;
        }

        private static void TestEditorKeyPairs()
        {
            ResetFormState();
            var plain = new Macro { Target = "desktop", Resolution = "1920x1080" };
            plain.Steps.Add(new Step { X = 10, Y = 10, X2 = 10, Y2 = 10, DelayAfterMs = 100 });
            int plainHeight;
            using (var overlay = new OverlayForm())
            using (var editor = NewEditor(plain, overlay, delegate { return (RenderSurface)null; }))
            {
                // Shown (transparent): Visible answers for the whole window.
                editor.Opacity = 0;
                editor.Show();
                Application.DoEvents();
                Assert(!EditorField<StepTimeline>(editor, "timeline").Visible, "linha do tempo num macro sem tecla");
                plainHeight = editor.ClientSize.Height;
            }
            var m = WalkMacro();
            using (var overlay = new OverlayForm())
            using (var editor = NewEditor(m, overlay, delegate { return (RenderSurface)null; }))
            {
                editor.Opacity = 0;
                editor.Show();
                Application.DoEvents();
                var list = EditorField<StepList>(editor, "list");
                var timeline = EditorField<StepTimeline>(editor, "timeline");
                Assert(timeline.Visible, "sem linha do tempo num macro com tecla");
                Equal(Math.Min(plainHeight + Dp.Of(editor, 142), Screen.FromControl(editor).WorkingArea.Height),
                      editor.ClientSize.Height, "o editor não cresceu até o limite da área de trabalho");
                list.SelectedIndex = 0;
                var dur = EditorField<Stepper>(editor, "stDur");
                // 3000 + 50 + 3000 + 0 + 2000 + 2000 + 30 = 10080 from Segura to Solta.
                Equal(10080, dur.Value, "Segura por do W");
                Assert(EditorField<Card>(editor, "keyCard").Visible, "o cartão da tecla não apareceu");
                StringContains(EditorField<TextLabel>(editor, "lblKeyNote").Text, "Com W apertada: passos 2 a 4", "a nota do par");
                // "Segura por" moves only the Solta: the pause before it takes the change.
                long total0;
                var before = Macro.StartTimes(m.Steps, out total0);
                dur.Value = 11080;
                Equal(1030, m.Steps[3].DelayAfterMs, "a pausa antes do Solta não levou o segundo a mais");
                long total1;
                var after = Macro.StartTimes(m.Steps, out total1);
                for (int i = 0; i <= 3; i++) Equal(before[i], after[i], "o passo " + (i + 1) + " mudou de hora");
                Equal(before[4] + 1000, after[4], "o Solta não andou");
                // Shorter than what happens with W down: held to that minimum.
                dur.Value = 100;
                Equal(0, m.Steps[3].DelayAfterMs, "a pausa ficou negativa");
                StringContains(EditorField<TextLabel>(editor, "lblHint").Text, "no mínimo", "o mínimo não foi dito");
                // The Solta never goes above its Segura.
                list.SelectedIndex = 4;
                EditorCall(editor, "MoveStep", -1); EditorCall(editor, "MoveStep", -1); EditorCall(editor, "MoveStep", -1);
                Equal(1, m.Steps.FindIndex(delegate(Step s) { return s.IsKey && s.KindValue == StepKind.Up; }), "o Solta subiu para antes do Segura");
                EditorCall(editor, "MoveStep", -1);
                Equal(1, m.Steps.FindIndex(delegate(Step s) { return s.IsKey && s.KindValue == StepKind.Up; }), "o Solta passou para antes do Segura");
                StringContains(EditorField<TextLabel>(editor, "lblHint").Text, "não pode vir antes", "a recusa não foi dita");
                // Removing one removes both.
                list.SelectedIndex = 0;
                EditorCall(editor, "DeleteSelected");
                Assert(!m.Steps.Exists(delegate(Step s) { return s.IsKey && s.KeyVk == 'W'; }), "sobrou metade do par do W");
                Equal(4, m.Steps.Count, "o par não saiu inteiro");
                // Tocar on a Segurar, and back.
                list.SelectedIndex = m.Steps.FindIndex(delegate(Step s) { return s.KeyVk == 'D'; });
                EditorField<Segmented>(editor, "segKind").SelectedIndex = 0;
                Equal(StepKind.Tap, m.Steps[list.SelectedIndex].KindValue, "Tocar não virou toque");
            }
        }

        private static void TestEditorAddAndSwapKey()
        {
            ResetFormState();
            var m = WalkMacro();
            using (var overlay = new OverlayForm())
            using (var editor = NewEditor(m, overlay, delegate { return (RenderSurface)null; }))
            {
                var list = EditorField<StepList>(editor, "list");
                editor.AppKeyRole = delegate(int vk, uint mods) { return vk == '6' && mods == Native.MOD_SHIFT ? "a tecla de gravar" : null; };
                int freed = 0, taken = 0;
                editor.FreeHotkeys = delegate(bool free) { if (free) freed++; else taken++; };
                string refusal = null;
                Action<Action<KeyCaptureBox>> press = null;
                // The key window, answered here: what is pressed in it, and the answer.
                press = delegate(Action<KeyCaptureBox> keys)
                {
                    EditorForm.PickKeyForTests = delegate(KeyPickForm f)
                    {
                        keys(f.Box);
                        refusal = f.Refusal();
                        return DialogResult.OK;
                    };
                };
                try
                {
                    int before = m.Steps.Count;
                    list.SelectedIndex = 4; // After W Up: inserting W inside held W is invalid.
                    press(delegate(KeyCaptureBox b) { b.OnKey(KeyNames.VK_LSHIFT, 0x2A); b.OnKey('6', 0x07); });
                    EditorCall(editor, "AddKey");
                    StringContains(refusal ?? "", "Shift + 6 é a tecla de gravar do MacroTouch", "a tecla do app não foi recusada");
                    Equal(before, m.Steps.Count, "a tecla do app entrou");
                    press(delegate(KeyCaptureBox b) { b.OnKey(KeyNames.VK_LWIN, 0x15B); b.OnKeyReleased(KeyNames.VK_LWIN, 0x15B); });
                    EditorCall(editor, "AddKey");
                    StringContains(refusal ?? "", "tecla Windows", "a tecla Windows não foi recusada");
                    Equal(before, m.Steps.Count, "a tecla Windows entrou");
                    press(delegate(KeyCaptureBox b) { b.OnKey(KeyNames.VK_LSHIFT, 0x2A); b.OnKey('W', 0x11); });
                    EditorCall(editor, "AddKey");
                    Equal(null, refusal, "Shift + W foi recusado");
                    Equal(before + 3, m.Steps.Count, "Shift + W não entrou como Segura Shift, W e Solta Shift");
                    Equal("Shift:Down|W:Tap|Shift:Up", KeyNames.Name(m.Steps[5].KeyVk, 0x2A) + ":" + m.Steps[5].KindValue + "|" +
                          KeyNames.Name(m.Steps[6].KeyVk, 0x11) + ":" + m.Steps[6].KindValue + "|" +
                          KeyNames.Name(m.Steps[7].KeyVk, 0x2A) + ":" + m.Steps[7].KindValue, "o que entrou depois do passo 5");
                    Equal(6, list.SelectedIndex, "a tecla nova não ficou escolhida");
                    Assert(freed == 3 && taken == 3, "as teclas do app não foram soltas e retomadas a cada janela (" + freed + "/" + taken + ")");
                    // Trocar: the pair changes together.
                    list.SelectedIndex = 0;
                    press(delegate(KeyCaptureBox b) { b.OnKey('A', 0x1E); });
                    EditorCall(editor, "SwapKey");
                    var pair = Macro.Pairs(m.Steps);
                    Equal('A', m.Steps[0].KeyVk, "o Segura não trocou");
                    Assert(pair[0] >= 0, "o Segura A ficou sem Solta: o Solta do par não trocou");
                    Equal('A', m.Steps[pair[0]].KeyVk, "o Solta do par não trocou");
                }
                finally { EditorForm.PickKeyForTests = null; }
            }
        }

        // ------------------------------------------------------------------
        // The Janela page and the awake request

        private static void TestWindowPageKeysOverlay()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(100);
                    InvokeForm(form, "GoToPage", new[] { typeof(string) }, "janela");
                    PumpFor(100);
                    var pages = FormField<Dictionary<string, PageBase>>(form, "_pages");
                    var page = (WindowPage)pages["janela"];
                    var settings = FormField<Settings>(form, "_settings");
                    Func<string, object> field = delegate(string n) { return typeof(WindowPage).GetField(n, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(page); };
                    Assert(((ToggleSwitch)field("_keysRecord")).Checked && ((ToggleSwitch)field("_keysPlay")).Checked, "o teclado na tela não veio ligado");
                    // 3.5.20: "Ao rodar um macro" comes off.
                    Assert(!((ToggleSwitch)field("_keysMacro")).Checked && !settings.KeysOverlayMacro, "Ao rodar um macro veio ligada");
                    ((ToggleSwitch)field("_keysPlay")).Checked = false;
                    Assert(!settings.KeysOverlayPlay, "desligar ao rodar não mudou a configuração");
                    ((SliderBox)field("_keysSize")).Slider.Value = 14;
                    Equal(140, settings.KeysOverlaySize, "tamanho");
                    ((Dropdown)field("_keysPos")).SelectedIndex = 2;
                    Equal("tr", settings.KeysOverlayPos, "lugar");
                    page.LeavePage();
                    var saved = Settings.Load();
                    Assert(saved != null && !saved.KeysOverlayPlay && saved.KeysOverlaySize == 140 && saved.KeysOverlayPos == "tr", "o que mudou não foi salvo");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // 3.5.20: a macro shows the keyboard only with "Ao rodar um macro" on
        // (off unless asked for), from the start of its run, a macro of
        // clicks only too; with it off, nothing (a key pressed does not bring
        // it either). Flows, the second slot and the auto-clicker: Keys3520Tests.
        private static void TestKeysOverlayWhenPlaying()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    var slot = FormField<Array>(form, "_slots").GetValue(0);
                    var st = slot.GetType();
                    var settings = FormField<Settings>(form, "_settings");
                    Func<string> mode = delegate { return FormField<string>(form, "_keysOverlayMode"); };
                    var keys = new Macro { Target = "desktop" };
                    keys.Steps.Add(KeyStep('W', 0x11, StepKind.Down, 100));
                    keys.Steps.Add(KeyStep('W', 0x11, StepKind.Up, 100));
                    var clicks = new Macro { Target = "desktop" };
                    clicks.Steps.Add(new Step { X = 1, Y = 1, X2 = 1, Y2 = 1, DelayAfterMs = 100 });
                    var press = new[] { typeof(int), typeof(Step), typeof(bool), typeof(bool) };
                    Assert(!settings.KeysOverlayMacro, "Ao rodar um macro veio ligada");
                    st.GetField("Running").SetValue(slot, true);

                    st.GetField("Macro").SetValue(slot, keys);
                    InvokeForm(form, "SyncKeysOverlay", new Type[0]);
                    Equal("", mode(), "macro com tecla mostrou o teclado com Ao rodar um macro desligada");
                    InvokeForm(form, "OnPlayKey", press, 0, KeyStep('E', 0x12, StepKind.Tap, 0), true, false);
                    Equal("", mode(), "desligada, uma tecla apertada trouxe o teclado");

                    settings.KeysOverlayMacro = true;
                    InvokeForm(form, "SyncKeysOverlay", new Type[0]);
                    Equal("play", mode(), "Ao rodar um macro ligada, o macro com tecla rodando ficou sem o teclado");
                    InvokeForm(form, "SyncKeysOverlay", new Type[0]);   // unchanged: stays
                    Equal("play", mode(), "o teclado sumiu sem motivo");
                    st.GetField("Running").SetValue(slot, false);
                    InvokeForm(form, "SyncKeysOverlay", new Type[0]);
                    Equal("", mode(), "o teclado ficou depois de parar");

                    st.GetField("Macro").SetValue(slot, clicks);
                    st.GetField("Running").SetValue(slot, true);
                    InvokeForm(form, "SyncKeysOverlay", new Type[0]);
                    Equal("play", mode(), "macro só de cliques não mostrou o teclado (o mouse acende)");
                    st.GetField("Running").SetValue(slot, false);
                    InvokeForm(form, "SyncKeysOverlay", new Type[0]);
                    Equal("", mode(), "o teclado ficou depois do macro de cliques parar");
                }
            }
            finally { ResetFormState(); }
        }

        private static void TestFlowReactionDuringHeldKey()
        {
            var view = new ScriptedView(Backdrop(320, 240, 341));
            var image = Sticker(30, 20, 342);
            var input = new KeyLog();
            var player = new Player { View = view };
            var main = new List<Step> { KeyStep('W', 0x11, StepKind.Down, 1500), KeyStep('W', 0x11, StepKind.Up, 300) };
            var reaction = ReactionOn(0, "urgente", image, new Point(200, 100), new Size(320, 240),
                new List<Step> { new Step { X = 700, Y = 700, X2 = 700, Y2 = 700, DelayAfterMs = 150 } }, input, "continue");
            var keys = new List<string>();
            player.KeyChanged += delegate(Step k, bool down, bool pause) { lock (keys) keys.Add((down ? "+" : "-") + k.KeyName + (pause ? "(pausa)" : "")); };
            int ups = 0, shown = 0;
            input.OnEvent = delegate(string e)
            {
                // 400 ms into the walk, the screen the reaction waits for shows up.
                if (e == "+W" && Interlocked.Exchange(ref shown, 1) == 0)
                    new Thread(delegate() { Thread.Sleep(400); view.Show("urgente", image, new Point(200, 100)); }) { IsBackground = true }.Start();
                if (e == "tap700") view.Hide("urgente");
                if (e == "-W" && Interlocked.Increment(ref ups) == 2) player.Stop();
            };
            var run = new FlowRun { Main = main, MainInput = input, CheckEveryMs = 20, Reactions = { reaction } };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 6000), "o fluxo não terminou: " + input.Joined());
            }
            finally { player.StopAndWait(3000); }
            var ev = input.Events();
            var first = new List<string>();
            foreach (var kv in ev) if (first.Count < 5) first.Add(kv.Key);
            Equal("+W,-W,tap700,+W,-W", string.Join(",", first.ToArray()), "a reação no meio da caminhada");
            long held = (input.At("-W", 0) - input.At("+W", 0)) + (input.At("-W", 1) - input.At("+W", 1));
            Assert(held >= 1300 && held <= 1800, "W ficou apertada " + held + " ms no total (o gravado são 1500)");
            string said;
            lock (keys) said = string.Join(",", keys.ToArray());
            StringContains(said, "+W,-W(pausa),+W(pausa),-W", "o teclado na tela não soube que a reação soltou W");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessage")]
        private static extern IntPtr SendKeyMessage(IntPtr window, int msg, IntPtr wParam, IntPtr lParam);

        private static void TestKeysPreviewLights()
        {
            using (var host = new QuietForm { ShowInTaskbar = false, Opacity = 0 })
            {
                var preview = new KeysPreview();
                host.Controls.Add(preview);
                host.Show();
                Application.DoEvents();
                int w = KeysArt.CapOf('W', 0x11);
                SendKeyMessage(preview.Handle, 0x0100 /* WM_KEYDOWN */, (IntPtr)'W', (IntPtr)((0x11 << 16) | 1));
                Assert(preview.Art.IsLit(w), "a tecla dada na prévia não acendeu");
                SendKeyMessage(preview.Handle, 0x0101 /* WM_KEYUP */, (IntPtr)'W', (IntPtr)(unchecked((int)0xC0000001) | (0x11 << 16)));
                Assert(!preview.Art.IsLit(w), "a tecla solta continuou acesa na prévia");
                // A right Shift, told apart by its scan code.
                int rshift = KeysArt.CapOf(KeyNames.VK_RSHIFT, 0x36);
                SendKeyMessage(preview.Handle, 0x0100, (IntPtr)KeyNames.VK_SHIFT, (IntPtr)((0x36 << 16) | 1));
                Assert(preview.Art.IsLit(rshift), "o Shift da direita não acendeu no lugar dele");
                SendKeyMessage(preview.Handle, 0x0101, (IntPtr)KeyNames.VK_SHIFT, (IntPtr)(unchecked((int)0xC0000001) | (0x36 << 16)));
                SendKeyMessage(preview.Handle, 0x0204 /* WM_RBUTTONDOWN */, IntPtr.Zero, (IntPtr)((20 << 16) | 20));
                Assert(preview.Art.RightLit, "o clique direito na prévia não acendeu o mouse");
                SendKeyMessage(preview.Handle, 0x0205 /* WM_RBUTTONUP */, IntPtr.Zero, (IntPtr)((20 << 16) | 20));
                Assert(!preview.Art.RightLit, "o botão direito ficou aceso");
                host.Hide();
            }
        }

        private static void TestDisposedWhileRecording()
        {
            ResetFormState();
            try
            {
                System.Windows.Forms.Timer clock;
                KeysOverlay overlay;
                using (var stage = new RecorderStage())
                {
                    using (var form = new MainForm())
                    {
                        var handle = form.Handle;
                        InvokeForm(form, "SwitchMacroMode", new[] { typeof(string) }, "desktop");
                        InvokeForm(form, "StartRecording", new Type[0]);
                        Assert(FormField<bool>(form, "_recording"), "a gravação não começou");
                        clock = FormField<System.Windows.Forms.Timer>(form, "_recordClock");
                        overlay = FormField<KeysOverlay>(form, "_keysOverlay");
                        Assert(clock != null && clock.Enabled, "o relógio da faixa não andava: o caso não exerce nada");
                        Assert(overlay != null && !overlay.IsDisposed, "o teclado na tela não apareceu: o caso não exerce nada");
                    }
                }
                Assert(!clock.Enabled, "o relógio da faixa seguiu andando na janela descartada");
                Assert(overlay.IsDisposed, "o teclado na tela ficou aberto depois da janela");
                PumpFor(600);   // a tick on the disposed window would throw here (the guard reports it)
            }
            finally { ResetFormState(); }
        }

        private static void TestReactionCardNamesKeys()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            var walk = new Macro { Target = "desktop" };
            walk.Steps.Add(KeyStep('W', 0x11, StepKind.Down, 100));
            walk.Steps.Add(KeyStep('D', 0x20, StepKind.Tap, 100));
            walk.Steps.Add(KeyStep('W', 0x11, StepKind.Up, 100));
            var clicks = new Macro { Target = "desktop" };
            clicks.Steps.Add(new Step { X = 1, Y = 1, X2 = 1, Y2 = 1, DelayAfterMs = 100 });
            var walkFile = FlowLibrary.MacroFileOf(MacroLibrary.Save(walk, "andar 34"));
            var clickFile = FlowLibrary.MacroFileOf(MacroLibrary.Save(clicks, "clicar 34"));
            var r = new Reaction { Act = "macro", Macro = walkFile, Then = "continue" };
            r.Images.Add(new ReactionImage { Png = "x", W = 10, H = 10, RefW = 100, RefH = 100 });
            // 3.5.3: the macro by its name only (the keys were too much there).
            Assert(Macro.Load(FlowLibrary.MacroPath(walkFile)).HasKeys, "o andar 34 não aperta teclas (a prova não valeria)");
            string said = ReactionCard.SayFor(r, "Principal");
            StringContains(said, "roda andar 34 uma vez", "o cartão não disse o macro que a reação roda");
            Assert(said.IndexOf("tecla", StringComparison.Ordinal) < 0, "o cartão ainda diz as teclas do macro: " + said);
            r.Macro = clickFile;
            said = ReactionCard.SayFor(r, "Principal");
            Assert(said.IndexOf("tecla", StringComparison.Ordinal) < 0, "macro sem tecla ganhou teclas no cartão: " + said);
        }

        private static void TestKeepAwakeWhileRunning()
        {
            ResetFormState();
            var asked = new List<uint>();
            MainForm.SetExecutionStateForTests = delegate(uint f) { lock (asked) asked.Add(f); return 1; };
            try
            {
                using (var form = new MainForm())
                {
                    var handle = form.Handle;   // the end of a run comes back through the window
                    var slot = FormField<Array>(form, "_slots").GetValue(0);
                    var st = slot.GetType();
                    // A run starts the way the app starts one.
                    typeof(MainForm).GetMethod("MarkRunStarted", BindingFlags.Instance | BindingFlags.NonPublic, null,
                        new[] { st, typeof(bool), typeof(string), typeof(bool) }, null).Invoke(form, new object[] { slot, true, "", false });
                    Equal(1, asked.Count, "começar a rodar não pediu nada ao Windows");
                    // ...and ends the way a player ends: its Finished.
                    var player = (Player)st.GetField("Player").GetValue(slot);
                    var m = new Macro { Target = "emulator" };
                    m.Steps.Add(new Step { X = 1, Y = 1, X2 = 1, Y2 = 1, DelayAfterMs = 10 });
                    var once = PlayerSettings(false);
                    once.LoopMode = "count";
                    once.LoopCount = 1;
                    player.Start(m, once, new CountingInput(), null, null, "", 0);
                    Assert(PumpUntil(delegate { lock (asked) return asked.Count >= 2; }, 4000), "o fim da rodada não devolveu o pedido");
                    InvokeForm(form, "SyncKeepAwake", new Type[0]);
                }
                Equal(2, asked.Count, "o pedido ao Windows não foi um ao começar e um ao parar");
                Equal(Native.ES_CONTINUOUS | Native.ES_SYSTEM_REQUIRED, asked[0], "ao rodar");
                Equal(Native.ES_CONTINUOUS, asked[1], "ao parar");
                Assert((asked[0] & 0x2 /* ES_DISPLAY_REQUIRED */) == 0, "a tela foi segura acesa");
            }
            finally { MainForm.SetExecutionStateForTests = null; ResetFormState(); }
        }
    }
}
