using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace MacroTouch
{
    // Keys in playback (3.4).
    //
    // A "Segurar W 10 s" plays as "Segura W" with a 10 s pause and then
    // "Solta W" (RunSteps), so a long hold is a pause like any other: a flow's
    // reaction can interrupt it, and a game that leaves the front is noticed
    // within 50 ms instead of after the hold.
    //
    // While a key is held, the pauses keep their recorded time: no speed, no
    // jitter. A walk made shorter would end somewhere else, and a click made
    // earlier would land on another point of the way.
    //
    // A key held when the run pauses (the game left the front, the emulator
    // stopped answering, a rehearsal's question) is released, and pressed
    // again when the run goes on, for what was left of its pause.
    public partial class Player
    {
        // For the on-screen keyboard. Raised on the worker thread.
        // key, down, and whether it is a pause letting the key go (or the
        // key pressed again after one) rather than the macro's own step.
        public event Action<Step, bool, bool> KeyChanged;
        public event Action<bool, bool> ButtonChanged;       // right button, down

        // The app's own keys (record, run): a macro never presses one, with
        // the modifiers it holds at that moment (MOD_* flags). Set by the app.
        public Func<int, uint, bool> AppKeyFilter;

        // The keys held now by what runs (the macro, or the flow's frame on
        // top), in the order they were pressed; and whether a pause released
        // them for the moment.
        private List<Step> _held = new List<Step>();
        private IMacroInput _heldInput;
        private bool _heldReleased;
        private string _keyFailure;
        private readonly List<IKeyInput> _keyInputs = new List<IKeyInput>();
        // The key whose release was refused in this run; Finish says whether
        // its own cleanup released it afterwards.
        private string _releaseRefused;

        // A key the run cannot go on with: the headline says which kind
        // ("Parado: falha ao soltar tecla"), the message the details.
        private sealed class KeyPlaybackException : InvalidOperationException
        {
            public readonly string Headline;
            public KeyPlaybackException(string headline, string message) : base(message) { Headline = headline; }
        }

        private const string ReleaseFailedHeadline = "Parado: falha ao soltar tecla";
        private const string ReleasePendingHeadline = "Parado: soltura de tecla não confirmada";
        private const string KeyNotPressedHeadline = "Parado: tecla não apertou";

        // The steps a run plays: a key's "Segurar" becomes its "Segura", with
        // the hold as the pause after it, and its "Solta", with the pause the
        // step had. Source keeps each one's place in the macro.
        internal static List<Step> RunSteps(List<Step> steps)
        {
            var run = new List<Step>(steps == null ? 0 : steps.Count);
            if (steps == null) return run;
            for (int i = 0; i < steps.Count; i++)
            {
                var s = steps[i];
                if (s == null) continue;
                s.Source = i;
                if (s.IsKey && s.KindValue == StepKind.Hold)
                {
                    var down = s.Clone();
                    down.KindValue = StepKind.Down;
                    down.DelayAfterMs = Math.Max(0, s.DurationMs);
                    down.DurationMs = 0;
                    down.Source = i;
                    var up = s.Clone();
                    up.KindValue = StepKind.Up;
                    up.DurationMs = 0;
                    up.Source = i;
                    run.Add(down);
                    run.Add(up);
                }
                else run.Add(s);
            }
            // For the on-screen keyboard: how long each "Segura" holds.
            for (int i = 0; i < run.Count; i++)
            {
                var d = run[i];
                if (!d.IsKey || d.KindValue != StepKind.Down) continue;
                long total = Math.Max(0, d.DelayAfterMs);
                int j = i + 1;
                for (; j < run.Count; j++)
                {
                    var s = run[j];
                    if (s.IsKey && s.KindValue == StepKind.Up && s.SameKey(d)) break;
                    total += Math.Max(0, s.ActionMs()) + Math.Max(0, s.DelayAfterMs);
                }
                d.PlannedHoldMs = j < run.Count ? (int)Math.Min(int.MaxValue, total) : 0;
            }
            return run;
        }

        private void BeginHeld(IMacroInput input)
        {
            _held = new List<Step>();
            _heldInput = input;
            _heldReleased = false;
            _keyFailure = null;
            _releaseRefused = null;
            // MainForm creates a new DesktopInput for each run. Keep an old
            // input with an unconfirmed up alive, and do not let a new input
            // make that pending ownership disappear.
            foreach (var previous in _keyInputs)
            {
                var pending = previous as IKeyCleanupInput;
                if (pending != null && pending.HasPendingKeys && !pending.ReleasePendingKeys())
                    throw new KeyPlaybackException(ReleasePendingHeadline,
                        "A rodada anterior ainda tem uma soltura não confirmada. Nenhum novo passo será executado.");
            }
            _keyInputs.Clear();
            var keys = input as IKeyInput;
            var cleanup = input as IKeyCleanupInput;
            if (keys != null && cleanup != null && cleanup.HasPendingKeys)
            {
                _keyInputs.Add(keys);
                if (!cleanup.ReleasePendingKeys())
                    throw new KeyPlaybackException(ReleasePendingHeadline,
                        "Há uma soltura pendente da rodada anterior. Confira as teclas antes de rodar novamente.");
            }
        }

        private bool ExecuteKey(Step st, IMacroInput input, Func<bool> actionCancelled)
        {
            var keys = input as IKeyInput;
            if (keys == null) { _keyFailure = "este jeito de rodar não aperta teclas"; return false; }
            var held = _held;
            switch (st.KindValue)
            {
                case StepKind.Up:
                    _skipped = !held.Exists(st.SameKey);
                    if (!_skipped)
                    {
                        ReleaseKey(keys, st, false);
                        held.RemoveAll(st.SameKey);
                    }
                    return true;
                case StepKind.Down:
                    if (held.Exists(st.SameKey)) { _skipped = true; return true; }
                    if (!PressKey(keys, st, held, false)) return false;
                    if (!_skipped) held.Add(st);
                    return true;
                default:
                    // A tap: pressed long enough for a game that reads its keys
                    // once a frame, then released whatever happens.
                    // Do not let a nested tap release a key owned by an outer
                    // Segura. Such edited overlap needs an explicit Solta.
                    if (held.Exists(st.SameKey))
                        throw new KeyPlaybackException(KeyNotPressedHeadline,
                            "Passo " + (st.Source + 1) + ": a tecla " + st.KeyName + " já está segurada.");
                    if (!PressKey(keys, st, held, false)) return false;
                    if (_skipped) return true;
                    held.Add(st);
                    bool interrupted = SleepDuringAction(Step.KeyTapMs, actionCancelled);
                    ReleaseKey(keys, st, false);
                    held.RemoveAll(st.SameKey);
                    return !interrupted;
            }
        }

        // No key command went out (app key, duplicate down or unmatched up).
        private bool _skipped;

        private bool PressKey(IKeyInput keys, Step st, List<Step> held, bool again)
        {
            _skipped = false;
            if (!_keyInputs.Contains(keys)) _keyInputs.Add(keys);
            var identity = keys as IKeyIdentityInput;
            int vk = identity != null ? identity.EffectiveKeyVk(st) : KeyNames.EffectiveVk(st, IntPtr.Zero, false);
            if (vk == 0) { _keyFailure = "não consegui identificar a tecla que seria enviada"; return false; }
            var filter = AppKeyFilter;
            if (filter != null)
            {
                bool appKey;
                try { appKey = filter(vk, EffectiveModifiersOf(held, identity)); }
                catch { _keyFailure = "não consegui conferir as teclas do MacroTouch"; return false; }
                if (appKey)
                {
                    Say("Passo " + (st.Source + 1) + ": " + st.KeyName + " é uma tecla do MacroTouch; pulei.");
                    _skipped = true;
                    return true;
                }
            }
            if (!keys.KeyDown(st))
            {
                _keyFailure = keys.KeyProblem ?? "a tecla não foi aceita";
                return false;
            }
            RaiseKey(st, true, again);
            return true;
        }

        private void ReleaseKey(IKeyInput keys, Step st, bool pause)
        {
            bool released;
            try { released = keys.KeyUp(st); } catch { released = false; }
            if (!released)
            {
                _keyFailure = "Não confirmei a soltura de " + st.KeyName + ": " + (keys.KeyProblem ?? "entrada recusada") + ".";
                _releaseRefused = st.KeyName;
                throw new KeyPlaybackException(ReleaseFailedHeadline, _keyFailure);
            }
            RaiseKey(st, false, pause);
        }

        private static uint EffectiveModifiersOf(List<Step> held, IKeyIdentityInput input)
        {
            uint mods = 0;
            foreach (var h in held)
            {
                int vk = input != null ? input.EffectiveKeyVk(h) : KeyNames.EffectiveVk(h, IntPtr.Zero, false);
                if (vk == 0) throw new InvalidOperationException("Modificador desconhecido");
                if (KeyNames.IsShift(vk)) mods |= Native.MOD_SHIFT;
                else if (KeyNames.IsControl(vk)) mods |= Native.MOD_CONTROL;
                else if (KeyNames.IsAlt(vk)) mods |= Native.MOD_ALT;
                else if (KeyNames.IsWindows(vk)) mods |= Native.MOD_WIN;
            }
            return mods;
        }

        private void ReleaseOwned(IKeyInput keys, List<Step> held, bool pause, bool forget)
        {
            KeyPlaybackException failure = null;
            for (int i = held.Count - 1; i >= 0; i--)
            {
                try { ReleaseKey(keys, held[i], pause); if (forget) held.RemoveAt(i); }
                catch (KeyPlaybackException ex) { failure = ex; }
            }
            if (failure != null) throw failure;
        }

        internal static uint ModifiersOf(List<Step> held)
        {
            uint mods = 0;
            if (held == null) return 0;
            foreach (var h in held)
            {
                if (KeyNames.IsShift(h.KeyVk)) mods |= Native.MOD_SHIFT;
                else if (KeyNames.IsControl(h.KeyVk)) mods |= Native.MOD_CONTROL;
                else if (KeyNames.IsAlt(h.KeyVk)) mods |= Native.MOD_ALT;
                else if (KeyNames.IsWindows(h.KeyVk)) mods |= Native.MOD_WIN;
            }
            return mods;
        }

        private void RaiseKey(Step key, bool down, bool pause)
        {
            var e = KeyChanged;
            if (e != null) try { e(key, down, pause); } catch { }
        }

        private void RaiseButton(bool right, bool down)
        {
            var e = ButtonChanged;
            if (e != null) try { e(right, down); } catch { }
        }

        // A pause is about to wait for the game: the held keys let go.
        private void ReleaseHeldForPause()
        {
            var held = _held;
            var keys = _heldInput as IKeyInput;
            if (_heldReleased || held == null || held.Count == 0 || keys == null) return;
            ReleaseOwned(keys, held, true, false);
            _heldReleased = true;
        }

        // The run goes on: the keys it was holding are pressed again, for
        // what is left of the pause they were in.
        private void RepressHeldAfterPause()
        {
            if (!_heldReleased) return;
            _heldReleased = false;
            var held = _held;
            var keys = _heldInput as IKeyInput;
            if (held == null || keys == null) return;
            foreach (var st in held.ToArray())
                if (!PressKey(keys, st, held, true) || _skipped)
                    throw new KeyPlaybackException(KeyNotPressedHeadline,
                        "Não consegui reapertar " + st.KeyName + ": " + (_keyFailure ?? "a tecla agora pertence ao MacroTouch") + ". O macro foi interrompido.");
        }

        // Every key the run holds, released for good (the end of a cycle, a
        // reaction that ends, the run that stops).
        private void ReleaseAllHeld()
        {
            var held = _held;
            var keys = _heldInput as IKeyInput;
            if (held != null && keys != null && !_heldReleased)
                ReleaseOwned(keys, held, false, true);
            if (held != null) held.Clear();
            _heldReleased = false;
        }

        // A step's delay, with or without a key held. The target is asked as often as the caller
        // allows, on the run's clock shared with the steps (`lastHealth`): a
        // game that must stay in front every 50 ms (interval 0), so a key never
        // stays down in another window; the emulator, whose check starts an
        // adb.exe, every healthIntervalMs, still within a long hold. A stop is
        // seen within 50 ms either way. The time spent paused does not count
        // against the pause. True when the run was stopped.
        private bool SleepHeld(int ms, Func<bool> healthy, Action recovered, string pausedMessage,
                               int intervalMs, Stopwatch runClock, ref long lastHealth)
        {
            var clock = Stopwatch.StartNew();
            long pausedMs = 0;
            while (true)
            {
                if (CancelRequested) return true;
                long left = ms - (clock.ElapsedMilliseconds - pausedMs);
                if (left <= 0) return false;
                if (runClock.ElapsedMilliseconds - lastHealth >= intervalMs)
                {
                    lastHealth = runClock.ElapsedMilliseconds;
                    bool fine;
                    try { fine = healthy(); } catch { fine = false; }
                    if (!fine)
                    {
                        long at = clock.ElapsedMilliseconds;
                        if (!EnsureHealthy(healthy, recovered, pausedMessage)) return true;
                        pausedMs += clock.ElapsedMilliseconds - at;
                        lastHealth = runClock.ElapsedMilliseconds;
                        continue;
                    }
                }
                if (SleepUnlessStopped((int)Math.Min(50, left))) return true;
            }
        }
    }
}
