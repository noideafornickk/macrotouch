using System;
using System.Collections.Concurrent;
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
        private static void RunKeysRuntime341Tests()
        {
            Run("3.4.1 R1 Desktop conserva soltura recusada e não libera tecla alheia", Keys341DesktopRelease);
            Run("3.4.1 R1 macro para ao falhar soltura e informa limpeza pendente", Keys341PlayerRelease);
            Run("3.4.1 R1 Android conserva ACK incerto e limpeza parcial", Keys341AdbOwnership);
            Run("3.4.1 R2 busca com tecla cede à saúde e recaptura", Keys341FindHealth);
            Run("3.4.1 R2 caminho e sobra de glide conferem saúde com tecla", Keys341TravelHealth);
            Run("3.4.1 R3 reaperto recusado impede próximo clique na pausa e reação", Keys341RepressFailure);
            Run("3.4.1 R4 Parar não espera lock nem ACK do teclado Android", Keys341AdbCancel);
            Run("3.4.1 R5 arquivo usa identidade efetiva e modificador físico", Keys341EffectiveIdentity);
            Run("3.4.1 PC sem alvo recusa tecla e não injeta nada", Keys341NoTarget);
        }

        // All input methods only append to this log. No window, hook, cursor,
        // device or ADB process is created by these tests.
        private sealed class Keys341Input : IMacroInput, IKeyInput, IKeyCleanupInput
        {
            private readonly object _gate = new object();
            private readonly List<string> _events = new List<string>();
            private readonly List<Step> _owned = new List<Step>();
            public Func<Step, bool> DownResult, UpResult;
            public Action<string> OnEvent;
            public bool Paths;
            public string KeyProblem { get { return "recusa simulada"; } }
            public bool SupportsPath { get { return Paths; } }
            public int LastActionMs { get { return 0; } }
            private void Log(string value)
            {
                lock (_gate) _events.Add(value);
                if (OnEvent != null) OnEvent(value);
            }
            public int Count(string value) { lock (_gate) return _events.FindAll(delegate(string x) { return x == value; }).Count; }
            public string Joined { get { lock (_gate) return string.Join(",", _events.ToArray()); } }
            public bool KeyDown(Step s)
            {
                bool ok = DownResult == null || DownResult(s);
                if (ok) lock (_gate) { if (!_owned.Exists(s.SameKey)) _owned.Add(s); }
                Log((ok ? "+" : "!+") + s.KeyName);
                return ok;
            }
            public bool KeyUp(Step s)
            {
                lock (_gate) if (!_owned.Exists(s.SameKey)) return true;
                bool ok = UpResult == null || UpResult(s);
                if (ok) lock (_gate) _owned.RemoveAll(s.SameKey);
                Log((ok ? "-" : "!-") + s.KeyName);
                return ok;
            }
            public bool HasPendingKeys { get { lock (_gate) return _owned.Count > 0; } }
            public bool ReleasePendingKeys()
            {
                Step[] keys;
                lock (_gate) keys = _owned.ToArray();
                for (int i = keys.Length - 1; i >= 0; i--) KeyUp(keys[i]);
                return !HasPendingKeys;
            }
            public void ReleaseKeys() { ReleasePendingKeys(); }
            public bool Tap(int x, int y, Func<bool> c) { if (c != null && c()) return false; Log("C" + x); return true; }
            public bool Swipe(int a, int b, int c, int d, int ms, Func<bool> stop) { return Tap(a, b, stop); }
            public bool Hold(int a, int b, int ms, Func<bool> stop) { return Tap(a, b, stop); }
            public bool Move(int x, int y) { Log("M"); return true; }
            public bool Press() { Log("mouse+"); return true; }
            public bool Release() { Log("mouse-"); return true; }
            public bool ClickHere(bool right, Func<bool> stop) { return Tap(0, 0, stop); }
            public void Cancel() { }
        }

        private static Macro Keys341Macro(params Step[] steps)
        {
            var m = new Macro { Target = "desktop" };
            m.Steps.AddRange(steps);
            return m;
        }

        private static Settings Keys341Settings(bool paths)
        {
            var s = PlayerSettings(true);
            s.FollowPath = paths;
            s.JitterPx = s.JitterPercent = 0;
            s.LoopMode = "count";
            s.LoopCount = 1;
            return s;
        }

        private static void Keys341DesktopRelease()
        {
            int ups = 0, downs = 0;
            DesktopInput.ForegroundForTests = delegate { return FakeGame; };
            DesktopInput.SendKeyForTests = delegate(Step k, bool up) { if (!up) { downs++; return true; } return ++ups > 1; };
            try
            {
                var input = new DesktopInput(); input.SetTargetWindow(FakeGame);
                var w = KeyStep('W', 0x11, StepKind.Down, 0);
                Assert(input.KeyDown(w), "o down sintético falhou");
                Assert(!input.KeyUp(w), "o up recusado virou sucesso");
                Assert(input.HasPendingKeys, "a liberação recusada foi esquecida");
                Assert(input.ReleasePendingKeys(), "a tentativa limitada não recuperou");
                Equal(2, ups, "a limpeza não tentou novamente o up pendente");
                input.ReleaseKeys(); input.KeyUp(KeyStep('D', 0x20, StepKind.Up, 0));
                Equal(2, ups, "soltou uma tecla já solta/alheia"); Equal(1, downs, "down duplicado");
                DesktopInput.SendKeyForTests = delegate(Step k, bool up) { if (up) throw new IOException("falhou"); return true; };
                Assert(input.KeyDown(w), "segundo down");
                Assert(!input.ReleasePendingKeys() && input.HasPendingKeys, "exceção apagou a pendência");
            }
            finally { DesktopInput.ForegroundForTests = null; DesktopInput.SendKeyForTests = null; }
        }

        private static void Keys341PlayerRelease()
        {
            foreach (bool permanent in new[] { false, true })
            {
                int ups = 0;
                var input = new Keys341Input { UpResult = delegate { return !permanent && ++ups > 1; } };
                var p = new Player();
                string ended = "";
                p.Finished += delegate(string text) { ended = text; };
                var m = Keys341Macro(KeyStep('W', 0x11, StepKind.Down, 0), KeyStep('W', 0x11, StepKind.Up, 0), new Step { X = 33 });
                try
                {
                    p.Start(m, Keys341Settings(false), input, delegate { return true; }, null, "", 0);
                    Assert(WaitUntil(delegate { return !p.IsRunning && ended.Length > 0; }, 3000), "não terminou");
                    Equal(0, input.Count("C33"), "clicou depois do up recusado: " + input.Joined);
                    Equal(permanent, input.HasPendingKeys, "pendência final errada");
                    Assert(!string.IsNullOrEmpty(p.LastDetail), "a falha sumiu do diagnóstico");
                    if (permanent) StringContains(ended, "não confirmada", "fim afirmou liberação que falhou");
                    if (permanent)
                    {
                        var next = new Keys341Input(); ended = "";
                        p.Start(Keys341Macro(new Step { X = 77 }), Keys341Settings(false), next, delegate { return true; }, null, "", 0);
                        Assert(WaitUntil(delegate { return !p.IsRunning && ended.Length > 0; }, 3000), "nova rodada não terminou");
                        Equal(0, next.Count("C77"), "novo input apagou a pendência da rodada anterior");
                        Assert(input.HasPendingKeys, "pendência antiga desapareceu");
                    }
                }
                finally { p.StopAndWait(1000); }
            }
        }

        private static Adb Keys341Adb()
        {
            var adb = UninitializedAdb();
            SetField(typeof(Adb), adb, "_keyStateGate", new object());
            SetField(typeof(Adb), adb, "_keysConfirmed", new HashSet<int>());
            SetField(typeof(Adb), adb, "<Serial>k__BackingField", "fake-341");
            adb.KeyEnsureForTests = delegate { return true; };
            return adb;
        }

        private static void Keys341AdbOwnership()
        {
            var adb = Keys341Adb();
            var w = KeyStep('W', 0x11, StepKind.Down, 0);
            var d = KeyStep('D', 0x20, StepKind.Down, 0);
            var events = new List<string>();
            // Android received the DOWN, but the acknowledgement was lost.
            adb.KeyWriteForTests = delegate(int code, bool down) { events.Add((down ? "+" : "-") + code); return !down; };
            Assert(!adb.SendKey(w, true), "ACK perdido virou sucesso");
            Assert(adb.HasPendingKeys, "down de resultado incerto não ficou registrado");
            adb.KeyEnsureForTests = delegate { return false; };
            Assert(!adb.ReleasePendingKeys() && adb.HasPendingKeys, "shell ausente apagou a pendência");
            adb.KeyEnsureForTests = delegate { return true; };
            Assert(adb.ReleasePendingKeys(), "não limpou down incerto");
            Equal("+17,-17", string.Join(",", events.ToArray()), "cleanup de down incerto");
            adb.KeyWriteForTests = delegate { return true; };
            Assert(adb.SendKey(w, true) && adb.SendKey(d, true), "não segurou ambas");
            events.Clear();
            adb.KeyWriteForTests = delegate(int code, bool down) { events.Add((down ? "+" : "-") + code); return code == 17; };
            Assert(!adb.ReleasePendingKeys() && adb.HasPendingKeys, "limpeza parcial afirmou sucesso");
            Equal("-32,-17", string.Join(",", events.ToArray()), "falha da primeira não deve abandonar a segunda");
            events.Clear();
            SetField(typeof(Adb), adb, "<Serial>k__BackingField", "outro-android");
            Assert(!adb.ReleasePendingKeys(), "liberou no aparelho errado"); Equal(0, events.Count, "mandou up para serial diferente");
            SetField(typeof(Adb), adb, "<Serial>k__BackingField", "fake-341");
            adb.KeyWriteForTests = delegate(int code, bool down) { events.Add("-" + code); return true; };
            Assert(adb.ReleasePendingKeys(), "pendência não recuperou");
            Equal("-32", string.Join(",", events.ToArray()), "reenviou up já confirmado");
        }

        private static void Keys341FindHealth()
        {
            var view = new ScriptedView(Backdrop(320, 240, 641));
            var button = Sticker(30, 20, 642);
            var input = new Keys341Input();
            var p = new Player { View = view };
            int healthy = 1;
            using (var paused = new ManualResetEvent(false))
            {
                p.StateChanged += delegate(PlayerState state, string text) { if (state == PlayerState.Paused) paused.Set(); };
                view.BeforeGrab = delegate { if (view.Grabs == 1) Interlocked.Exchange(ref healthy, 0); };
                input.OnEvent = delegate(string e) { if (e == "C23") p.Stop(); };
                var m = Keys341Macro(KeyStep('W', 0x11, StepKind.Down, 0), MissingFlowButton(button, 3000), KeyStep('W', 0x11, StepKind.Up, 0));
                try
                {
                    p.Start(m, Keys341Settings(false), input, delegate { return Volatile.Read(ref healthy) == 1; }, null, "sem foco", 0);
                    Assert(paused.WaitOne(500), "busca bloqueou a pausa");
                    Assert(input.Count("-W") > 0, "W ficou pressionado durante a busca sem foco");
                    Thread.Sleep(260);
                    Equal(0, input.Count("C99"), "fallback clicou durante a pausa");
                    view.Show("button", button, new Point(20, 20));
                    Interlocked.Exchange(ref healthy, 1);
                    Assert(WaitUntil(delegate { return !p.IsRunning; }, 3000), "não retomou");
                    Equal(1, input.Count("C23"), "não recapturou a tela ao retomar: " + input.Joined);
                    Equal(0, input.Count("C99"), "usou fallback antigo");
                }
                finally { p.StopAndWait(1000); }
            }
        }

        private static void Keys341TravelHealth()
        {
            foreach (int kind in new[] { 0, 1, 2 }) // long gap, path remainder, glide remainder
            {
                var input = new Keys341Input { Paths = true };
                var p = new Player(); int healthy = 1;
                var click = new Step { X = 10, Y = 10, DelayAfterMs = 0 };
                if (kind < 2) click.Path = kind == 0 ? new List<int> { 10, 10, 0, 10, 10, 1200 } : new List<int> { 10, 10, 20 };
                var pathFlag = new Step { X = 20, Path = new List<int> { 20, 20, 1 } };
                var m = Keys341Macro(KeyStep('W', 0x11, StepKind.Down, 1600), click, KeyStep('W', 0x11, StepKind.Up, 0), pathFlag);
                using (var paused = new ManualResetEvent(false))
                {
                    p.StateChanged += delegate(PlayerState state, string text) { if (state == PlayerState.Paused) paused.Set(); };
                    try
                    {
                        p.Start(m, Keys341Settings(true), input, delegate { return Volatile.Read(ref healthy) == 1; }, null, "sem foco", 0);
                        Assert(WaitUntil(delegate { return input.Count("+W") == 1; }, 1000), "não segurou W");
                        Thread.Sleep(250);
                        Interlocked.Exchange(ref healthy, 0);
                        Assert(paused.WaitOne(400), "espera de trajeto ignorou saúde (tipo " + kind + ")");
                        Equal(1, input.Count("-W"), "espera manteve W fora do alvo");
                        Equal(0, input.Count("C10"), "clicou sem foco");
                    }
                    finally { p.StopAndWait(1500); }
                }
            }
        }

        private static void Keys341RepressFailure()
        {
            foreach (bool reaction in new[] { false, true })
            {
                int downs = 0, healthy = 1;
                var input = new Keys341Input { DownResult = delegate { return Interlocked.Increment(ref downs) == 1; } };
                var p = new Player(); string ended = "";
                p.Finished += delegate(string text) { ended = text; };
                var main = new List<Step> { KeyStep('W', 0x11, StepKind.Down, 1200), new Step { X = 33 }, KeyStep('W', 0x11, StepKind.Up, 0) };
                try
                {
                    if (reaction)
                    {
                        var view = new ScriptedView(Backdrop(320, 240, 651));
                        var image = Sticker(30, 20, 652); p.View = view;
                        var r = ReactionOn(0, "teste", image, new Point(200, 100), new Size(320, 240), Taps(700), input, "continue");
                        input.OnEvent = delegate(string e) { if (e == "C700") view.Hide("teste"); };
                        p.StartFlow(new FlowRun { Main = main, MainInput = input, CheckEveryMs = 20, Reactions = { r } }, Keys341Settings(false), delegate { return true; }, null, "", 0);
                        Assert(WaitUntil(delegate { return input.Count("+W") > 0; }, 1000), "W não iniciou");
                        view.Show("teste", image, new Point(200, 100));
                    }
                    else
                    {
                        var m = Keys341Macro(main.ToArray());
                        p.Start(m, Keys341Settings(false), input, delegate { return Volatile.Read(ref healthy) == 1; }, null, "sem foco", 0);
                        Assert(WaitUntil(delegate { return input.Count("+W") > 0; }, 1000), "W não iniciou");
                        Interlocked.Exchange(ref healthy, 0);
                        Assert(WaitUntil(delegate { return input.Count("-W") > 0; }, 500), "pausa não liberou");
                        Interlocked.Exchange(ref healthy, 1);
                    }
                    Assert(WaitUntil(delegate { return !p.IsRunning && ended.Length > 0; }, 3500), "reaperto falho não encerrou");
                    Equal(0, input.Count("C33"), "clicou depois de falhar reaperto: " + input.Joined);
                    Equal(1, input.Count("!+W"), "não provocou falha do reaperto");
                    StringContains(p.LastDetail ?? "", "reapertar", "não explicou a interrupção");
                }
                finally { p.StopAndWait(1000); }
            }
        }

        private sealed class Keys341BlockedPipe : Stream
        {
            public readonly ManualResetEvent Entered = new ManualResetEvent(false);
            private readonly ManualResetEvent _closed = new ManualResetEvent(false);
            public override bool CanRead { get { return false; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return true; } }
            public override long Length { get { return 0; } }
            public override long Position { get { return 0; } set { throw new NotSupportedException(); } }
            public override void Flush() { }
            public override int Read(byte[] b, int off, int count) { throw new NotSupportedException(); }
            public override long Seek(long off, SeekOrigin origin) { throw new NotSupportedException(); }
            public override void SetLength(long value) { throw new NotSupportedException(); }
            public override void Write(byte[] b, int off, int count)
            {
                Entered.Set();
                if (!_closed.WaitOne(5000)) throw new IOException("pipe não foi fechado");
                throw new ObjectDisposedException("pipe fechado pelo cancelamento");
            }
            protected override void Dispose(bool disposing) { _closed.Set(); base.Dispose(disposing); }
        }

        private static void Keys341AdbCancel()
        {
            foreach (int mode in new[] { 0, 1, 2 }) // no ACK, transport lock, blocked pipe write
            {
                bool heldLock = mode == 1;
                var adb = Keys341Adb();
                var input = new AdbInput(adb);
                var first = new Player(); var second = new Player(); var other = new Keys341Input();
                var gate = typeof(Adb).GetField("_keyGate", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(adb);
                using (var writing = new ManualResetEvent(false))
                {
                    Keys341BlockedPipe blocked = null;
                    adb.KeyWriteForTests = delegate(int code, bool down)
                    {
                        if (!down) return true;
                        Stream stream = mode == 2 ? (Stream)(blocked = new Keys341BlockedPipe()) : new MemoryStream();
                        SetField(typeof(Adb), adb, "_keyInput", new StreamWriter(stream) { AutoFlush = true });
                        SetField(typeof(Adb), adb, "_keyLines", new BlockingCollection<string>());
                        writing.Set();
                        var method = typeof(Adb).GetMethod("KeyRunLocked", BindingFlags.NonPublic | BindingFlags.Instance);
                        return method.Invoke(adb, new object[] { "nothing is sent outside memory", 8000, 0 }) != null;
                    };
                    if (heldLock) Monitor.Enter(gate);
                    try
                    {
                        first.Start(Keys341Macro(KeyStep('W', 0x11, StepKind.Down, 5000)), Keys341Settings(false), input, delegate { return true; }, null, "", 0);
                        second.Start(Keys341Macro(KeyStep('D', 0x20, StepKind.Down, 5000)), Keys341Settings(false), other, delegate { return true; }, null, "", 0);
                        if (!heldLock) Assert(writing.WaitOne(1000), "não entrou na espera por ACK");
                        if (mode == 2) Assert(blocked.Entered.WaitOne(1000), "não bloqueou a escrita da pipe");
                        Assert(WaitUntil(delegate { return other.Count("+D") > 0; }, 1000), "segundo player não iniciou");
                        var clock = Stopwatch.StartNew();
                        first.Stop(); second.Stop();
                        Assert(clock.ElapsedMilliseconds < 300, "Parar segurou a UI/segundo player: " + clock.ElapsedMilliseconds);
                        Assert(second.StopAndWait(1000), "segundo player não recebeu parada");
                    }
                    finally { if (heldLock) Monitor.Exit(gate); }
                    Assert(first.StopAndWait(2000), "worker não observou cancelamento");
                    Assert(!adb.HasPendingKeys, "cleanup após cancelamento perdeu o down incerto");
                    if (blocked != null) blocked.Dispose();
                }
            }
        }

        private static void Keys341EffectiveIdentity()
        {
            KeyNames.ScanVkForTests = delegate(int scan, IntPtr target)
            { if (scan == 0x11) return 'W'; if (scan == 0x2A) return KeyNames.VK_LSHIFT; if (scan == 0x20) return 'D'; return 0; };
            try
            {
                var m = Macro.ParseImported("{\"Name\":\"scan\",\"Target\":\"desktop\",\"Steps\":[],\"Actions\":[{\"KeyVk\":66,\"KeyScan\":17,\"KeyName\":\"B\",\"Kind\":0}]}");
                var input = new Keys341Input(); var p = new Player();
                p.AppKeyFilter = delegate(int vk, uint mods) { return vk == 'W'; };
                p.Start(m, Keys341Settings(false), input, delegate { return true; }, null, "", 0);
                Assert(WaitUntil(delegate { return !p.IsRunning; }, 2000), "não encerrou");
                Equal(0, input.Count("+B") + input.Count("-B"), "scan de W burlou filtro usando nome B");
                m = Keys341Macro(KeyStep('B', 0x2A, StepKind.Down, 0), KeyStep('D', 0x20, StepKind.Tap, 0), KeyStep('B', 0x2A, StepKind.Up, 0));
                input = new Keys341Input(); p = new Player();
                p.AppKeyFilter = delegate(int vk, uint mods) { return vk == 'D' && mods == Native.MOD_SHIFT; };
                p.Start(m, Keys341Settings(false), input, delegate { return true; }, null, "", 0);
                Assert(WaitUntil(delegate { return !p.IsRunning; }, 2000), "não encerrou modificador");
                Equal(0, input.Count("+D") + input.Count("-D"), "modificador disfarçado burlou filtro");
                Assert(KeyNames.SamePhysicalKey(KeyStep('B', 0x11, StepKind.Down, 0), KeyStep('W', 0x11, StepKind.Up, 0)), "identidade física do par depende do VK declarado");
                m = Keys341Macro(KeyStep('B', 0x77, StepKind.Tap, 0), new Step { X = 33 });
                input = new Keys341Input(); p = new Player();
                p.Start(m, Keys341Settings(false), input, delegate { return true; }, null, "", 0);
                Assert(WaitUntil(delegate { return !p.IsRunning; }, 2000), "scan desconhecido não encerrou");
                Equal(0, input.Count("+B") + input.Count("C33"), "identidade desconhecida foi adivinhada");
            }
            finally { KeyNames.ScanVkForTests = null; }
        }

        private static void Keys341NoTarget()
        {
            int sent = 0;
            DesktopInput.SendKeyForTests = delegate { sent++; return true; };
            try
            {
                var input = new DesktopInput();
                Assert(!input.KeyDown(KeyStep('W', 0x11, StepKind.Down, 0)), "tecla sem alvo autorizado passou");
                Equal(0, sent, "entrada foi enviada sem alvo");
            }
            finally { DesktopInput.SendKeyForTests = null; }
        }
    }
}
