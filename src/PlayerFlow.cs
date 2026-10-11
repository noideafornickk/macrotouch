using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;

namespace MacroTouch
{
    // One picture of a reaction, ready to compare: at the size it was cut,
    // with where it was cut and the size of the game's area at that moment.
    public sealed class FlowRunImage
    {
        public Pixels Needle;
        public Rectangle Cut;
        public Size Ref;
    }

    // A reaction as a run sees it.
    public sealed class FlowRunReaction
    {
        public int Index;                        // its place in the run: 0 is looked at first
        public int Number;                       // its place on the Fluxos page (1 is the first there)
        public string Id = "";
        public string Name = "";
        // Replaced whole (never edited in place) when a picture is added
        // while the run goes on; the run reads it once per look.
        public volatile List<FlowRunImage> Images = new List<FlowRunImage>();
        public bool NearOnly = true;
        public int MinScore = ImageFind.DefaultMinScore;
        public List<Step> Response;              // null or empty: nothing to do
        public IMacroInput ResponseInput;
        public double ResponseSpeed = 1.0;
        public string Then = "continue";         // "continue" | "restart" | "stop" | "switch" | "back"
        public string DoSay = "";                // "clicar em 1 ponto", "rodar Luta do boss", "nada"
        // 3.5: where "switch" passes to, and where "back" goes back to (null:
        // the main). A reaction in FlowRun.Globals is looked for in every node.
        public FlowRunNode Next;
        public FlowRunNode BackTo;
        public string NodeName = "";             // the macro it lives under ("" the main), for what is said
        // 3.5.1: looked for in the whole flow (FlowRun.Globals), and whether it
        // lives in a "Só olhar": what is said of what comes after.
        public bool Everywhere, InWatch;
        public int ActDelayMs;                   // 3.5.3: seen, it waits this long before it acts
        public int StallAfterMinutes;             // 0: normal reaction; positive: recovery scene after no progress
        public int RecoveryMaxMinutes = 2;
        internal int Key;                        // the run's own number for it (its memory), set at the start

        // A reaction's pictures, ready to compare (the unreadable ones left out).
        public static List<FlowRunImage> ImagesOf(Reaction r)
        {
            var images = new List<FlowRunImage>();
            if (r == null || r.Images == null) return images;
            foreach (var im in r.Images)
            {
                var img = ImageOf(im);
                if (img != null) images.Add(img);
            }
            return images;
        }

        public static FlowRunImage ImageOf(ReactionImage im)
        {
            if (im == null) return null;
            var px = Pixels.FromPngBase64(im.Png, ImageFind.MaxSide);
            if (px == null) return null;
            if (px.Width != im.W || px.Height != im.H) px = px.Resize(im.W, im.H);
            return new FlowRunImage { Needle = px, Cut = new Rectangle(im.X, im.Y, im.W, im.H), Ref = new Size(im.RefW, im.RefH) };
        }

        // The looking part of a reaction alone (no answer): for "Testar agora".
        public static FlowRunReaction LookOnly(Reaction r)
        {
            return new FlowRunReaction
            {
                Id = r.Id,
                Name = r.Name,
                NearOnly = r.Where != "all",
                MinScore = r.MinScore,
                Then = r.Then,
                Images = ImagesOf(r)
            };
        }
    }

    // 3.5: a macro a reaction passes to. It repeats until a reaction takes the
    // flow away, and only its reactions (with the globals) are looked for
    // meanwhile. "Só olhar" (Watch): nothing plays there, the screen is looked at.
    public sealed class FlowRunNode
    {
        public string Id = "";
        public string Name = "";
        public bool Watch;
        public List<Step> Steps;                 // null: nothing plays (Watch, or a rehearsal where the person plays)
        public IMacroInput Input;
        public double Speed = 1.0;
        public List<FlowRunReaction> Reactions = new List<FlowRunReaction>();
        public FlowRunNode Parent;               // null: the main is the one before it
        public int ArriveMs;                     // 3.5.3: brought here by a reaction, it waits this long first
        public bool Once;                        // 3.5.5: its macro runs once, then it only looks
        public bool Recovery;                    // a user-taught, image-gated recovery branch
        public HashSet<string> SkipGlobals;      // 3.5.9: reactions of the whole flow not looked for here (null: none)
    }

    public sealed class FlowRun
    {
        public string MainName = "";
        public List<Step> Main;                  // null: nothing plays (a rehearsal where the person plays)
        public IMacroInput MainInput;
        public double MainSpeed = 1.0;
        public int MainArriveMs;                 // 3.5.3: the main's "espera ao chegar" (never at the start)
        public bool MainOnce;                    // 3.5.5: the main runs once, then it only looks
        public HashSet<string> MainSkipGlobals;  // 3.5.9: reactions of the whole flow the main does not look for
        public List<FlowRunReaction> Reactions = new List<FlowRunReaction>();   // the main's own
        // 3.5: looked for in every node, before the node's own (never inside
        // the branch one of them opened itself).
        public List<FlowRunReaction> Globals = new List<FlowRunReaction>();
        public int CheckEveryMs = 300;           // how often the screen is looked at
        public bool Guarded;                     // visual progress/recovery is opted in
        public int MaxRecoveries = 2;
        public IFlowRehearsal Rehearsal;         // null: a real run
        // 3.5.8: the reaction a refused build stopped at (its id; "": none known),
        // so the Fluxos page can show it on the map.
        public string RefusedAt = "";

        // Every reaction of the run in the page's order: the globals, the
        // main's, then each node's after the reaction that leads to it.
        public List<FlowRunReaction> AllReactions()
        {
            var all = new List<FlowRunReaction>();
            var seen = new HashSet<FlowRunNode>();
            foreach (var r in Globals) Collect(r, all, seen);
            foreach (var r in Reactions) Collect(r, all, seen);
            return all;
        }

        private static void Collect(FlowRunReaction r, List<FlowRunReaction> all, HashSet<FlowRunNode> seen)
        {
            if (r == null || all.Contains(r)) return;
            all.Add(r);
            if (r.Next == null || !seen.Add(r.Next)) return;
            foreach (var x in r.Next.Reactions) Collect(x, all, seen);
        }
    }

    // What one look at the screen found, per reaction.
    public sealed class FlowSeen
    {
        public int Index;
        public bool Watched;                     // looked for this time (the ones below a running answer wait)
        public bool Found;
        public int Score;
        public Rectangle Area;                   // where it was looked for (view pixels)
        public Rectangle Match;                  // where the best likeness was (view pixels)
        public bool Armed;                       // may fire (not waiting for its picture to go away)
        public bool Denied;                      // turned off in this rehearsal ("não é isso")
        // Diagnostic only: why this reading is not eligible to fire. Never
        // read by the matching/input rules; an observer must not infer a
        // missing picture from a reaction that was not evaluated.
        public string WaitReason = "";
    }

    public sealed class FlowLook
    {
        public Size ViewSize;
        public Point Origin;                     // the view's (0,0) on the screen (0,0 for Android)
        public FlowRunNode Node;                 // 3.5: the node the flow is in (the main or another macro)
        public int Top = -1;                     // what runs: -1 the node's macro, else the reaction's index
        public List<FlowSeen> Seen = new List<FlowSeen>();
        public Pixels Picture;                   // what was looked at (never changed after the look)
    }

    public enum FlowAnswer { Go, Deny, Stop }

    // The rehearsal's question: a reaction showed up for the first time.
    // Called on the run's thread, which waits for the answer (or for the run
    // to be stopped: `stopped` is set then).
    public interface IFlowRehearsal
    {
        FlowAnswer FirstTime(FlowRunReaction reaction, FlowSeen seen, FlowLook look, WaitHandle stopped);
    }

    public partial class Player
    {
        // After each look at the screen (worker thread).
        public event Action<FlowLook> FlowLooked;
        // A reaction was acted on: "fez" (did its answer), "viu" (seen in a
        // rehearsal where nothing plays), "negada" ("não é isso").
        public event Action<FlowRunReaction, string> FlowActed;
        // What runs now: -1 the node's macro or a reaction's index, then what
        // waits under it (top first). Empty "under" and top -2: nothing runs.
        public event Action<int, int[]> FlowStack;
        // 3.5: the flow passed to another node (or back): its macro repeats now.
        public event Action<FlowRunNode> FlowNodeChanged;

        private volatile FlowDiagnosticSession _flowDiagnosticSession;
        public FlowDiagnosticSnapshot FlowDiagnostic
        {
            get { var session = _flowDiagnosticSession; return session == null ? null : session.Snapshot; }
        }

        // A reaction that still shows 10 s after it acted may act again: the
        // click did not take, or the screen came back. (Tests shorten it.)
        internal static int RearmMs = 10000;
        // A test seam; production uses true minutes. No wall-clock DateTime is
        // involved, and a paused/unfocused run does not consume this budget.
        internal static int GuardMinuteMs = 60000;

        private volatile bool _pauseRequested;
        private readonly ManualResetEvent _resumed = new ManualResetEvent(true);

        public bool PauseRequested { get { return _pauseRequested; } }

        // Holds the run at the next safe point (between steps or in a pause);
        // the action under way finishes first. For a rehearsal's "deixou
        // passar": the mouse stops, the picture is looked at, then Resume.
        public void RequestPause() { _pauseRequested = true; _resumed.Reset(); }
        public void Resume() { _pauseRequested = false; _resumed.Set(); }

        // 3.5.1: a recording or a rehearsal starts when the person says so
        // (the record key, pressed in the game) instead of after the
        // countdown: the app took them to the game, and they choose the
        // moment. Set before StartFlow; that run reads it once.
        private volatile bool _goByKey, _waitingGo;
        private readonly ManualResetEvent _go = new ManualResetEvent(false);
        public bool GoByKey { get { return _goByKey; } set { _goByKey = value; } }
        // What the slot says meanwhile ("Aperte F5 no jogo para começar").
        public string GoPrompt { get; set; }
        // The run waits for it now: nothing played, nothing looked at yet.
        public bool WaitingForGo { get { return _waitingGo; } }
        public void Go() { _go.Set(); }

        private void ClearRunCaches()
        {
            lock (_needles) _needles.Clear();
            lock (_scaledNeedles) _scaledNeedles.Clear();
            Resume();
        }

        public void StartFlow(FlowRun run, Settings settings, Func<bool> healthy, Action recovered,
                              string pausedMessage, int healthIntervalMs)
        {
            if (IsRunning || run == null) return;
            Health = healthy;
            _stop = false;
            _stopEvent.Reset();
            bool byKey = _goByKey;
            _goByKey = false;   // this run's only: the next one asks again
            _go.Reset();
            string prompt = GoPrompt;
            _runClock = null;
            Interlocked.Exchange(ref _deadlineMs, -1);
            _activeInput = run.MainInput ?? FirstResponseInput(run);
            CyclesDone = 0;
            AvgActionMs = 0;
            ClearRunCaches();
            // A key's "Segurar" plays as "Segura" + "Solta" (RunSteps): the
            // main's steps and, 3.5, every answer and every node's macro of the
            // whole tree (the globals', the branches'). They were played raw,
            // a "Segurar" as a tap of 50 ms.
            if (run.Main != null) run.Main = RunSteps(run.Main);
            var nodes = new HashSet<FlowRunNode>();
            foreach (var r in run.AllReactions())
            {
                if (r.Response != null) r.Response = RunSteps(r.Response);
                if (r.Next != null && r.Next.Steps != null && nodes.Add(r.Next)) r.Next.Steps = RunSteps(r.Next.Steps);
            }
            var diagnostic = new FlowDiagnosticSession(run);
            _flowDiagnosticSession = diagnostic;
            _thread = new Thread(delegate() { FlowLoop(run, settings, healthy, recovered, pausedMessage, healthIntervalMs, byKey, prompt, diagnostic); });
            _thread.IsBackground = true;
            _thread.Name = "MacroTouch.Flow";
            _thread.Start();
        }

        private static IMacroInput FirstResponseInput(FlowRun run)
        {
            foreach (var r in run.Reactions) if (r.ResponseInput != null) return r.ResponseInput;
            return null;
        }

        private sealed class FlowFrame
        {
            public List<Step> Steps;
            public IMacroInput Input;
            public double Speed;
            public int Idx;
            public FlowRunReaction Of;           // null: a node's macro (Node)
            public FlowRunNode Node;             // the node whose macro this is (null: a reaction's answer)
            public int WaitLeftMs;               // what is left of the pause after its last step
            public bool Started, JitterReady;
            public int JitterX, JitterY;
            // A recovery click must land on the exact user-taught point. It
            // also must never be replayed after an uncertain partial send.
            public bool SafeRecovery;
            public List<FlowMove> Travel;
            public int TravelAt;
            public long TravelElapsedMs;
            // 3.4: the keys this frame holds. Only the frame on top has them
            // down for real (SyncHeld); the others keep them to press again.
            public List<Step> Held = new List<Step>();
            public bool Exact;                   // its current pause has a key held: recorded time
            // 3.5.3: a wait before its first step (Leading while it lasts).
            public int LeadMs;
            public bool Leading;
        }

        private FlowFrame _heldFrame;

        // What runs changed (a reaction on top, or the one below back on top):
        // the frame that leaves the top lets go of its keys, which stay its
        // own; the frame back on top presses its keys again, for what is left
        // of the pause they were in.
        private void SyncHeld(FlowFrame frame)
        {
            if (_heldFrame == frame) return;
            var old = _heldFrame;
            if (old != null && !_heldReleased)
            {
                var oldKeys = old.Input as IKeyInput;
                if (oldKeys != null) ReleaseOwned(oldKeys, old.Held, true, false);
            }
            _heldFrame = frame;
            _held = frame.Held;
            _heldInput = frame.Input;
            _heldReleased = false;
            var keys = frame.Input as IKeyInput;
            if (keys != null)
                foreach (var st in frame.Held.ToArray())
                    if (!PressKey(keys, st, frame.Held, true) || _skipped)
                        throw new KeyPlaybackException(KeyNotPressedHeadline,
                            "Não consegui reapertar " + st.KeyName + ": " + (_keyFailure ?? "a tecla agora pertence ao MacroTouch") + ". O fluxo foi interrompido.");
        }

        private struct FlowMove
        {
            public int X, Y, DueMs;
            public FlowMove(int x, int y, int due) { X = x; Y = y; DueMs = due; }
        }

        // Per reaction of the whole run (its Key), kept across the nodes.
        private sealed class FlowMemory
        {
            public bool[] Armed, Denied, Confirmed;
            public long[] ActedAt;
            public bool[] Present;
            public int[] AbsentSamples, PresentSamples;
            public int[] RecoveryAttempts;
            public long LastCheckMs;
            public int Questions;
            // 3.5.5: the reaction that brought the flow to the box it is in,
            // while its picture may still be on the screen (null: none).
            public FlowRunReaction Trigger;
            public long TriggerAt;
            public int TriggerAbsentSamples;
            public long ActiveMs, LastWallMs, LastProgressMs;
            public bool CountActive = true;
            public bool RecoveryActive;
            public long RecoveryStartedMs;
            public int RecoveryLimitMs, Recoveries;
        }

        // 3.5: where the flow is, and what it looks for there (in order).
        private sealed class FlowPlace
        {
            public FlowRunNode Root, Node;
            public List<FlowRunReaction> Watched;
        }

        private static void TickFlowActive(FlowMemory mem, Stopwatch clock)
        {
            long now = clock.ElapsedMilliseconds;
            if (mem.CountActive && now > mem.LastWallMs) mem.ActiveMs += now - mem.LastWallMs;
            mem.LastWallMs = now;
        }

        private static void CountFlowActive(FlowMemory mem, Stopwatch clock, bool active)
        {
            TickFlowActive(mem, clock);
            mem.CountActive = active;
        }

        private static FlowFrame NodeFrame(FlowRunNode node)
        {
            return new FlowFrame { Steps = node.Steps, Input = node.Input, Speed = node.Speed, Idx = 0, Of = null, Node = node };
        }

        // What is looked for in `node`: the globals first (each but the ones
        // whose own branch the flow is in), then the node's reactions.
        // 3.5.9: the one rule, for a run and for a rehearsal (`node` null: the main).
        internal static List<FlowRunReaction> WatchedIn(FlowRun run, FlowRunNode node)
        {
            var list = new List<FlowRunReaction>();
            var skip = node != null ? node.SkipGlobals : run.MainSkipGlobals;
            foreach (var g in run.Globals)
                if (!InBranchOf(g, node) && (skip == null || !skip.Contains(g.Id ?? ""))) list.Add(g);
            list.AddRange(node != null ? node.Reactions : run.Reactions);
            return list;
        }

        // Is `node` the node `g` leads to, or one after it? A global that
        // opened a branch is not looked for inside it: "Desconectou" with its
        // screen still up would start "Reconectando" over every 10 s.
        private static bool InBranchOf(FlowRunReaction g, FlowRunNode node)
        {
            if (g.Next == null) return false;
            for (var n = node; n != null; n = n.Parent) if (n == g.Next) return true;
            return false;
        }

        private void FlowLoop(FlowRun run, Settings s, Func<bool> healthy, Action recovered, string pausedMessage, int healthIntervalMs,
                              bool byKey, string prompt, FlowDiagnosticSession diagnostic)
        {
            string reason = "Parado";
            LastDetail = null;
            try
            {
                if (byKey)
                {
                    // 3.5.1: the person's go, not the countdown (stopped meanwhile: nothing ran).
                    _waitingGo = true;
                    Emit(PlayerState.Countdown, string.IsNullOrEmpty(prompt) ? "Esperando a tecla para começar" : prompt);
                    WaitHandle.WaitAny(new WaitHandle[] { _stopEvent, _go });
                    _waitingGo = false;
                }
                else
                    for (int i = s.CountdownSec; i > 0 && !_stop; i--)
                    {
                        Emit(PlayerState.Countdown, "Começa em " + i + "...");
                        if (SleepUnlessStopped(1000)) break;
                    }
                if (_stop) { diagnostic.End("Parado antes do início"); Finish("Parado"); return; }

                Emit(PlayerState.Running, "Rodando");
                BeginRunClock(s);
                BeginHeld(run.MainInput);
                _heldFrame = null;
                var clock = _runClock;
                // 3.5: the main is the first node; the others hang from the
                // reactions that pass to them. Each reaction's memory is its own.
                var root = new FlowRunNode { Id = "", Name = run.MainName, Steps = run.Main, Input = run.MainInput, Speed = run.MainSpeed, Reactions = run.Reactions, ArriveMs = run.MainArriveMs, Once = run.MainOnce, SkipGlobals = run.MainSkipGlobals };
                var all = run.AllReactions();
                for (int i = 0; i < all.Count; i++) all[i].Key = i;
                int n = all.Count;
                var mem = new FlowMemory { Armed = new bool[n], Denied = new bool[n], Confirmed = new bool[n], ActedAt = new long[n],
                    Present = new bool[n], AbsentSamples = new int[n], PresentSamples = new int[n], RecoveryAttempts = new int[n],
                    LastWallMs = clock.ElapsedMilliseconds };
                for (int i = 0; i < n; i++) mem.Armed[i] = true;
                var place = new FlowPlace { Root = root, Node = root, Watched = WatchedIn(run, root) };
                diagnostic.Entered(root);
                var stack = new List<FlowFrame>();
                if (root.Steps != null && root.Steps.Count > 0) stack.Add(NodeFrame(root));
                RaiseStack(stack);

                long nextCheck = 0, lastHealth = -healthIntervalMs;
                int failures = 0;
                long actionTotal = 0;
                int actionCount = 0;
                bool fatal = false;
                string stopBy = null;
                bool healthPending = false;
                // Used by waits and searches, where no button is held down.
                // Yield first; the outer loop owns pause/recovery and the
                // stack. An interrupted search is retried from a fresh image.
                Func<bool> checkpoint = delegate
                {
                    if (CancelRequested || _pauseRequested) return true;
                    if (s.Watchdog && healthy != null && clock.ElapsedMilliseconds - lastHealth >= healthIntervalMs)
                    {
                        lastHealth = clock.ElapsedMilliseconds;
                        bool fine;
                        try { fine = healthy(); } catch { fine = false; }
                        if (!fine) { healthPending = true; nextCheck = 0; return true; }
                    }
                    if (clock.ElapsedMilliseconds >= nextCheck)
                    {
                        int questions = mem.Questions;
                        bool acted = FlowCheck(run, place, stack, mem, clock, ref stopBy);
                        nextCheck = clock.ElapsedMilliseconds + Math.Max(run.CheckEveryMs, (int)Math.Min(5000, mem.LastCheckMs * 2));
                        // Even "not this" lent the screen to a question:
                        // discard a search's old picture and exclude that
                        // human time from the interrupted movement/pause.
                        if (acted || stopBy != null || mem.Questions != questions) return true;
                    }
                    return CancelRequested || _pauseRequested;
                };

                while (!CancelRequested)
                {
                    if (_pauseRequested)
                    {
                        diagnostic.Pause("Pausa solicitada; a leitura anterior não é uma nova conferência da tela.");
                        CountFlowActive(mem, clock, false);
                        if (!WaitWhilePaused()) break;
                        DiagnosticStack(stack);
                        CountFlowActive(mem, clock, true);
                        nextCheck = 0;   // the screen may be anything now
                        continue;
                    }
                    if (s.Watchdog && healthy != null && (healthPending || clock.ElapsedMilliseconds - lastHealth >= healthIntervalMs))
                    {
                        lastHealth = clock.ElapsedMilliseconds;
                        bool wasUnhealthy = healthPending;
                        healthPending = false;
                        Func<bool> observedHealth = delegate
                        {
                            bool fine;
                            try { fine = healthy(); } catch { fine = false; }
                            if (!fine && !wasUnhealthy)
                            {
                                diagnostic.Pause(pausedMessage);
                                wasUnhealthy = true;
                                CountFlowActive(mem, clock, false);
                                ReleaseHeldForPause();
                            }
                            return fine;
                        };
                        if (wasUnhealthy) { diagnostic.Pause(pausedMessage); CountFlowActive(mem, clock, false); ReleaseHeldForPause(); }
                        if (!EnsureHealthy(observedHealth, recovered, pausedMessage)) break;
                        if (wasUnhealthy) { CountFlowActive(mem, clock, true); RepressHeldAfterPause(); DiagnosticStack(stack); }
                        // A healthy target does not invalidate the capture
                        // schedule. Only actual recovery needs a fresh look.
                        if (wasUnhealthy) nextCheck = 0;
                    }

                    if (clock.ElapsedMilliseconds >= nextCheck)
                    {
                        bool acted = FlowCheck(run, place, stack, mem, clock, ref stopBy);
                        nextCheck = clock.ElapsedMilliseconds + Math.Max(run.CheckEveryMs, (int)Math.Min(5000, mem.LastCheckMs * 2));
                        if (stopBy != null || CancelRequested) break;
                        if (acted) continue;
                    }

                    if (stack.Count == 0)
                    {
                        // Nothing plays (a rehearsal where the person plays):
                        // only look, at the pace of the looks.
                        long wait = Math.Max(20, Math.Min(200, nextCheck - clock.ElapsedMilliseconds));
                        if (SleepUnlessStopped((int)wait)) break;
                        continue;
                    }

                    var frame = stack[stack.Count - 1];
                    SyncHeld(frame);
                    if (!frame.Started)
                    {
                        frame.Started = true;
                        // 3.5.3: its wait first, when it has one (nothing moves).
                        if (frame.LeadMs > 0) { frame.Leading = true; frame.WaitLeftMs = frame.LeadMs; frame.Travel = null; }
                        else PrepareFlowTravel(frame, s, 0, true);
                    }
                    if (frame.Leading)
                    {
                        if (frame.WaitLeftMs > 0)
                        {
                            WaitLead(frame, checkpoint);
                            if (stopBy != null) break;
                            continue;
                        }
                        frame.Leading = false;
                        DiagnosticStack(stack);
                        Emit(PlayerState.Running, "Rodando");
                        PrepareFlowTravel(frame, s, 0, true);
                        continue;
                    }
                    if (frame.WaitLeftMs > 0 || (frame.Travel != null && frame.TravelAt < frame.Travel.Count))
                    {
                        WaitFlowFrame(frame, checkpoint);
                        if (stopBy != null) break;
                        continue;
                    }
                    if (frame.Idx >= frame.Steps.Count)
                    {
                        // Nothing stays pressed past the end of a cycle or of
                        // a reaction's answer.
                        ReleaseAllHeld();
                        if (frame.Of == null)
                        {
                            // A node's macro repeats; the cycles counted are the main's.
                            if (frame.Node == place.Root)
                            {
                                CyclesDone++;
                                if (Progress != null) Progress(CyclesDone, clock.Elapsed);
                            }
                            if (frame.Node != null && frame.Node.Once)
                            {
                                // 3.5.5: ran once: from here on it only looks.
                                stack.RemoveAt(stack.Count - 1);
                                RaiseStack(stack);
                                continue;
                            }
                            frame.Idx = 0;
                            continue;
                        }
                        stack.RemoveAt(stack.Count - 1);
                        ApplyThen(run, place, frame.Of, stack, mem, clock, ref stopBy);
                        RaiseStack(stack);
                        if (stopBy != null) break;
                        continue;
                    }

                    var st = frame.Steps[frame.Idx];
                    EnsureFlowJitter(frame, s);
                    string findFailure;
                    bool searchYielded;
                    if (st.HasFind) diagnostic.Search(true);
                    var runStep = ResolveFind(st, st.Source, frame.Input, out findFailure, checkpoint, out searchYielded);
                    if (st.HasFind) diagnostic.Search(false);
                    if (CancelRequested) break;
                    if (searchYielded) { if (stopBy != null) break; continue; }
                    if (findFailure != null)
                    {
                        reason = "Parado: botão não encontrado";
                        LastDetail = (frame.Of != null ? frame.Of.Name + ", " : "") + findFailure;
                        fatal = true;
                        break;
                    }
                    if (runStep != null)
                    {
                        if (mem.RecoveryActive && frame.Of != null && !RecoveryActionStillSeen(frame.Of, true))
                        {
                            reason = "Fluxo parado: cena da recuperação mudou";
                            LastDetail = "A imagem ensinada desapareceu antes do clique de recuperação. Parei sem clicar.";
                            fatal = true;
                            break;
                        }
                        // The fresh capture itself can take longer than the
                        // recovery budget. Recheck immediately before input.
                        if (mem.RecoveryActive)
                        {
                            TickFlowActive(mem, clock);
                            if (mem.ActiveMs - mem.RecoveryStartedMs >= mem.RecoveryLimitMs)
                            {
                                reason = "Fluxo parado: prazo da recuperação excedido";
                                LastDetail = "O prazo terminou durante a conferência da tela. Parei antes do clique.";
                                fatal = true;
                                break;
                            }
                        }
                        bool actionHealthLost = false;
                        Func<bool> actionCancelled = IsCancelled;
                        if (s.Watchdog && healthy != null && healthIntervalMs == 0)
                        {
                            actionCancelled = delegate
                            {
                                if (CancelRequested) return true;
                                bool fine;
                                try { fine = healthy(); }
                                catch { fine = false; }
                                if (!fine) actionHealthLost = true;
                                return !fine;
                            };
                        }
                        bool ok = Execute(runStep, s, frame.Input, frame.JitterX, frame.JitterY, actionCancelled, frame.Speed);
                        if (CancelRequested) break;
                        if (actionHealthLost)
                        {
                            if (frame.SafeRecovery)
                            {
                                reason = "Fluxo parado: clique de recuperação incerto";
                                LastDetail = "O jogo perdeu o foco durante o clique ensinado. Ele pode ter chegado; parei sem repeti-lo.";
                                fatal = true;
                                break;
                            }
                            // Replayed in full once the game is back, as in Loop.
                            diagnostic.Pause(pausedMessage);
                            CountFlowActive(mem, clock, false);
                            if (!EnsureHealthy(healthy, recovered, pausedMessage)) break;
                            DiagnosticStack(stack);
                            CountFlowActive(mem, clock, true);
                            lastHealth = clock.ElapsedMilliseconds;
                            nextCheck = 0;
                            continue;
                        }
                        if (ok)
                        {
                            failures = 0;
                            if (!st.IsKey)
                            {
                                actionTotal += frame.Input.LastActionMs;
                                actionCount++;
                                AvgActionMs = (int)(actionTotal / actionCount);
                            }
                        }
                        else if (st.IsKey)
                        {
                            // As in Loop: the game just left the front waits
                            // for it and presses again; any other refusal stops.
                            bool fine = true;
                            if (s.Watchdog && healthy != null) { try { fine = healthy(); } catch { fine = false; } }
                            if (!fine)
                            {
                                diagnostic.Pause(pausedMessage);
                                CountFlowActive(mem, clock, false);
                                if (!EnsureHealthy(healthy, recovered, pausedMessage)) break;
                                DiagnosticStack(stack);
                                CountFlowActive(mem, clock, true);
                                lastHealth = clock.ElapsedMilliseconds;
                                nextCheck = 0;
                                continue;
                            }
                            reason = KeyNotPressedHeadline;
                            LastDetail = (frame.Of != null ? frame.Of.Name + ", " : "") + "passo " + (st.Source + 1) + ": " +
                                         st.KeyName + " não foi apertada (" + (_keyFailure ?? "sem motivo") + ").";
                            fatal = true;
                            break;
                        }
                        else
                        {
                            var desktop = frame.Input as IDesktopMacroInput;
                            if (desktop != null)
                            {
                                string detail;
                                reason = DescribeDesktopFailure(desktop.TargetBlocked, st.Source + 1, out detail);
                                LastDetail = (frame.Of != null ? frame.Of.Name + ": " : "") + detail;
                                fatal = true;
                                break;
                            }
                            failures++;
                            if (failures >= 3 && healthy != null)
                            {
                                diagnostic.Pause(pausedMessage);
                                CountFlowActive(mem, clock, false);
                                ReleaseHeldForPause();
                                if (WaitUntil(healthy, pausedMessage)) break;
                                CountFlowActive(mem, clock, true);
                                failures = 0;
                                if (CancelRequested) break;
                                if (recovered != null) recovered();
                                DiagnosticStack(stack);
                                RepressHeldAfterPause();
                                Emit(PlayerState.Running, "Rodando");
                            }
                        }
                    }
                    frame.Idx++;
                    frame.JitterReady = false;
                    // Its pause comes next (at the top: it may be interrupted
                    // and resumed). With a key held it keeps its recorded time.
                    frame.Exact = frame.Held.Count > 0;
                    PrepareFlowTravel(frame, s, frame.Exact ? st.DelayAfterMs
                        : JitterDelay(ScaleDelay(st.DelayAfterMs, frame.Speed), s.JitterPercent, 0), false);
                }
                if (fatal) { }
                else if (stopBy != null) reason = "Fluxo parado: " + stopBy;
                else if (!_stop && DeadlineReached) reason = TimeReason(s);
            }
            catch (KeyPlaybackException ex)
            {
                reason = ex.Headline;
                LastDetail = ex.Message;
            }
            catch (Exception ex)
            {
                reason = "Erro inesperado";
                LastDetail = ex.Message;
            }
            diagnostic.End(reason);
            Finish(reason);
        }

        private void EnsureFlowJitter(FlowFrame frame, Settings s)
        {
            if (frame.JitterReady) return;
            if (frame.SafeRecovery) { frame.JitterX = frame.JitterY = 0; }
            else RollJitter(s, out frame.JitterX, out frame.JitterY);
            frame.JitterReady = true;
        }

        // The pause after a click is the approach to the NEXT step, just as
        // in ordinary playback. Keep its timeline on its own frame so a
        // reaction can borrow the mouse and the interrupted approach resumes
        // with its remaining time and points (no duplicate clicked step).
        private void PrepareFlowTravel(FlowFrame frame, Settings s, int delay, bool first)
        {
            frame.WaitLeftMs = delay;
            frame.Travel = null;
            frame.TravelAt = 0;
            frame.TravelElapsedMs = 0;
            if (frame.SafeRecovery || frame.Steps == null || frame.Steps.Count == 0 || !s.FollowPath ||
                !frame.Input.SupportsPath || !AnyPath(frame.Steps)) return;
            bool wrap = frame.Idx >= frame.Steps.Count;
            if (wrap && frame.Of != null) return; // a response runs once, not a new cycle
            var next = frame.Steps[wrap ? 0 : frame.Idx];
            // A found button has a fresh destination; its old recorded path
            // cannot be used as an approach to that destination. A key has
            // no place for the mouse to go.
            if (next.IsKey || next.HasFind || (first && !next.HasPath)) return;
            EnsureFlowJitter(frame, s);
            var points = new List<FlowMove>();
            if (!wrap && next.HasPath)
            {
                var path = next.Path;
                int n = path.Count / 3;
                int total = Math.Max(1, path[(n - 1) * 3 + 2]);
                double scale = 1.0 / Math.Max(0.1, frame.Exact ? 1.0 : frame.Speed);
                if (!first && total * scale > delay) scale = delay / (double)total;
                int tailFrom = (int)(total * 0.7);
                for (int i = 0; i < n; i++)
                {
                    int t = path[i * 3 + 2];
                    double f = t <= tailFrom || total == tailFrom ? 0 : (t - tailFrom) / (double)(total - tailFrom);
                    var p = Jit(frame.Input, path[i * 3], path[i * 3 + 1],
                        (int)Math.Round(frame.JitterX * f), (int)Math.Round(frame.JitterY * f));
                    points.Add(new FlowMove(p.X, p.Y, ClampWait((long)Math.Round(t * scale))));
                }
                if (first) frame.WaitLeftMs = points[points.Count - 1].DueMs;
            }
            else
            {
                var target = Jit(frame.Input, next.X, next.Y, frame.JitterX, frame.JitterY);
                var from = System.Windows.Forms.Cursor.Position;
                var mapped = frame.Input as ILogicalCoordinateInput;
                if (mapped != null)
                {
                    Point logical;
                    from = mapped.TryScreenToLogical(from, out logical) ? logical : target;
                }
                double dx = (long)target.X - from.X, dy = (long)target.Y - from.Y;
                double distance = Math.Sqrt(dx * dx + dy * dy);
                int duration = (int)Math.Min(Math.Max(0, delay), Math.Max(120, distance * 0.6));
                if (distance >= 2)
                {
                    int count = Math.Max(4, duration / 8);
                    for (int i = 1; i <= count; i++)
                    {
                        double u = i / (double)count;
                        double ease = u < 0.5 ? 2 * u * u : 1 - Math.Pow(-2 * u + 2, 2) / 2;
                        points.Add(new FlowMove(from.X + (int)Math.Round(dx * ease), from.Y + (int)Math.Round(dy * ease),
                            (int)Math.Round(duration * u)));
                    }
                }
            }
            frame.Travel = points;
        }

        // 3.5.3: a frame's wait before its first step, said on the slot's line
        // second by second. The screen is looked at meanwhile (checkpoint): a
        // reaction that acts takes over, and what is left of the wait goes on
        // after it; a pause freezes it.
        private void WaitLead(FlowFrame frame, Func<bool> checkpoint)
        {
            var clock = Stopwatch.StartNew();
            long accounted = 0;
            int said = -1;
            while (!CancelRequested && frame.WaitLeftMs > 0)
            {
                long now = clock.ElapsedMilliseconds;
                frame.WaitLeftMs = (int)Math.Max(0, frame.WaitLeftMs - (now - accounted));
                accounted = now;
                int secs = (frame.WaitLeftMs + 999) / 1000;
                if (secs != said && frame.WaitLeftMs > 0)
                {
                    said = secs;
                    var diagnostic = _flowDiagnosticSession;
                    if (diagnostic != null) diagnostic.Delay(LeadText(frame, secs));
                    Emit(PlayerState.Running, LeadText(frame, secs));
                }
                if (checkpoint())
                {
                    if (!CancelRequested && !_pauseRequested) Emit(PlayerState.Running, "Rodando");
                    return;
                }
                if (frame.WaitLeftMs <= 0) return;
                if (SleepUnlessStopped((int)Math.Min(25, frame.WaitLeftMs))) return;
            }
        }

        // "Esperando 5 s para começar o Luta do boss", "Esperando 2 s para agir: Aviso".
        internal static string LeadText(FlowRunNode node, FlowRunReaction of, int secs)
        {
            if (of != null) return "Esperando " + secs + " s para agir: " + of.Name;
            return "Esperando " + secs + " s para começar o " + (node != null && node.Name.Length > 0 ? node.Name : "macro");
        }

        private static string LeadText(FlowFrame frame, int secs) { return LeadText(frame.Node, frame.Of, secs); }

        private void WaitFlowFrame(FlowFrame frame, Func<bool> checkpoint)
        {
            var clock = Stopwatch.StartNew();
            long accounted = 0;
            while (!CancelRequested)
            {
                long now = clock.ElapsedMilliseconds;
                long elapsed = now - accounted;
                accounted = now;
                frame.TravelElapsedMs += elapsed;
                frame.WaitLeftMs = (int)Math.Max(0, frame.WaitLeftMs - elapsed);
                // Account time before asking: a rehearsal question or a
                // reaction's time does not consume the interrupted pause.
                if (checkpoint()) return;
                var points = frame.Travel;
                while (points != null && frame.TravelAt < points.Count &&
                       points[frame.TravelAt].DueMs <= frame.TravelElapsedMs)
                {
                    if (checkpoint()) return;
                    var p = points[frame.TravelAt];
                    if (!frame.Input.Move(p.X, p.Y)) { frame.TravelAt = points.Count; break; }
                    frame.TravelAt++;
                }
                bool pending = points != null && frame.TravelAt < points.Count;
                if (frame.WaitLeftMs <= 0 && !pending) return;
                long wait = Math.Min(25, Math.Max(1, frame.WaitLeftMs));
                if (pending) wait = Math.Min(wait, Math.Max(1, points[frame.TravelAt].DueMs - frame.TravelElapsedMs));
                if (SleepUnlessStopped((int)wait)) return;
            }
        }

        // Waits out a requested pause. False: stopped meanwhile.
        private bool WaitWhilePaused()
        {
            ReleaseHeldForPause();
            Emit(PlayerState.Paused, "Pausado");
            var handles = new WaitHandle[] { _resumed, _stopEvent };
            while (_pauseRequested && !CancelRequested)
                WaitHandle.WaitAny(handles, 200);
            if (CancelRequested) return false;
            RepressHeldAfterPause();
            Emit(PlayerState.Running, "Rodando");
            return true;
        }

        // Reactions above the one running may interrupt it; with the node's
        // macro running (or nothing), all of them. "Above" is the order they
        // are looked for in here: the globals, then the node's.
        private static int TopLimit(FlowPlace place, List<FlowFrame> stack)
        {
            if (stack.Count == 0) return place.Watched.Count;
            var top = stack[stack.Count - 1];
            if (top.Of == null) return place.Watched.Count;
            int at = place.Watched.IndexOf(top.Of);
            return at < 0 ? place.Watched.Count : at;
        }

        // Looks at the screen once. True when a reaction acted (the stack
        // changed, or the flow was told to stop through `stopBy`).
        private bool FlowCheck(FlowRun run, FlowPlace place, List<FlowFrame> stack, FlowMemory mem, Stopwatch clock, ref string stopBy)
        {
            TickFlowActive(mem, clock);
            var view = View;
            if (view == null)
            {
                var diagnostic = _flowDiagnosticSession;
                if (diagnostic != null) diagnostic.CaptureFailed(true);
                if (run.Guarded) stopBy = "sem imagem para conferir a caixa";
                return false;
            }
            var started = Stopwatch.StartNew();
            Pixels picture;
            Point origin;
            bool grabbed;
            try { grabbed = view.Grab(out picture, out origin); }
            catch { grabbed = false; picture = null; origin = Point.Empty; }
            TickFlowActive(mem, clock);
            if (!grabbed || picture == null)
            {
                var diagnostic = _flowDiagnosticSession;
                if (diagnostic != null) diagnostic.CaptureFailed(false);
                mem.LastCheckMs = started.ElapsedMilliseconds;
                if (run.Guarded) stopBy = "captura da caixa falhou; parei antes de outro clique";
                return false;
            }

            int stageLimitMs = 0;
            if (run.Guarded && !mem.RecoveryActive)
                foreach (var r in place.Watched)
                    if (r.StallAfterMinutes > 0 && !r.Everywhere)
                    {
                        int ms = checked(r.StallAfterMinutes * GuardMinuteMs);
                        if (stageLimitMs == 0 || ms < stageLimitMs) stageLimitMs = ms;
                    }
            bool stalled = stageLimitMs > 0 && mem.ActiveMs - mem.LastProgressMs >= stageLimitMs;
            if (mem.RecoveryActive && mem.ActiveMs - mem.RecoveryStartedMs >= mem.RecoveryLimitMs)
            {
                stopBy = "recuperação não confirmou o retorno em tempo";
                LastDetail = "A recuperação não chegou à imagem de retorno ensinada. Nenhum outro clique foi enviado.";
                return false;
            }

            int limit = TopLimit(place, stack);
            var top = stack.Count == 0 ? null : stack[stack.Count - 1];
            var look = new FlowLook { ViewSize = picture.Size, Origin = origin, Node = place.Node, Top = top == null ? -2 : top.Of == null ? -1 : top.Of.Index, Picture = picture };
            FlowRunReaction winner = null;
            FlowSeen winnerSeen = null;
            int winnerAt = -1;
            bool winnerFresh = false;
            FlowRunReaction rescue = null;
            FlowSeen rescueSeen = null;
            int rescueAt = -1;
            bool triggerUp = TriggerStillUp(mem, picture, clock, run.Guarded);
            for (int i = 0; i < place.Watched.Count; i++)
            {
                var r = place.Watched[i];
                int k = r.Key;
                var seen = new FlowSeen { Index = r.Index, Denied = mem.Denied[k] };
                seen.Watched = i < limit && !mem.Denied[k] && r.StallAfterMinutes >= 0 && (!mem.RecoveryActive || !r.Everywhere);
                if (mem.Denied[k]) seen.WaitReason = "denied";
                else if (r.StallAfterMinutes < 0) seen.WaitReason = "disabled";
                else if (mem.RecoveryActive && r.Everywhere) seen.WaitReason = "recovery-global";
                else if (i >= limit) seen.WaitReason = top != null && top.Of == r ? "executing" : "priority";
                var hit = LookFor(r, picture, ScaledNeedle);
                seen.Area = hit.Area;
                if (seen.Watched)
                {
                    seen.Found = hit.Found;
                    seen.Score = hit.Score;
                    seen.Match = hit.Match;
                    bool fresh = hit.Found && !mem.Present[k];
                    if (hit.Found)
                    {
                        mem.Present[k] = true;
                        mem.AbsentSamples[k] = 0;
                        if (mem.PresentSamples[k] < 3) mem.PresentSamples[k]++;
                    }
                    else
                    {
                        mem.PresentSamples[k] = 0;
                        if (++mem.AbsentSamples[k] >= 2) mem.Present[k] = false;
                    }
                    if (!mem.Armed[k])
                    {
                        // Quiet until its picture goes away (or stays 10 s).
                        if (!hit.Found || clock.ElapsedMilliseconds - mem.ActedAt[k] >= RearmMs) mem.Armed[k] = true;
                    }
                    seen.Armed = mem.Armed[k];
                    seen.WaitReason = !hit.Found ? (r.Images == null || r.Images.Count == 0 ? "no-image" : "not-found") : seen.Armed ? "matched" : "rearm";
                    // 3.5.5: the box's own reactions wait for the screen that
                    // brought the flow here to go. Guarded flows also prevent
                    // an identical global image from acting as a new stage.
                    if (triggerUp && r != mem.Trigger && (!r.Everywhere ||
                        (run.Guarded && SameImage(r, mem.Trigger)))) { seen.Armed = false; seen.WaitReason = "trigger-clear"; }
                    if (mem.RecoveryActive && mem.PresentSamples[k] < 2) { seen.Armed = false; seen.WaitReason = "recovery-stability"; }
                    if (hit.Found && seen.Armed)
                    {
                        if (r.StallAfterMinutes > 0)
                        {
                            if (!stalled || mem.ActiveMs - mem.LastProgressMs < checked(r.StallAfterMinutes * GuardMinuteMs)) seen.WaitReason = "recovery-time";
                            if (stalled && mem.ActiveMs - mem.LastProgressMs >= checked(r.StallAfterMinutes * GuardMinuteMs) && rescue == null)
                            { rescue = r; rescueSeen = seen; rescueAt = k; }
                        }
                        else if (winner == null)
                        {
                            winner = r; winnerSeen = seen; winnerAt = k; winnerFresh = fresh;
                        }
                    }
                }
                look.Seen.Add(seen);
            }
            mem.LastCheckMs = started.ElapsedMilliseconds;
            var observedDiagnostic = _flowDiagnosticSession;
            if (observedDiagnostic != null) observedDiagnostic.Observe(look);
            var looked = FlowLooked;
            if (looked != null) try { looked(look); } catch { }
            if (stalled && (winner == null || !winnerFresh))
            {
                if (mem.Recoveries >= run.MaxRecoveries)
                {
                    stopBy = "limite de recuperações atingido";
                    LastDetail = "Não houve novo marco visual nesta caixa. Parei antes de repetir uma recuperação.";
                    return false;
                }
                if (rescue == null)
                {
                    stopBy = "sem progresso e sem tela de recuperação reconhecida";
                    LastDetail = "A caixa excedeu o prazo configurado, mas nenhuma imagem de recuperação ensinada apareceu. Parei sem clicar.";
                    return false;
                }
                winner = rescue;
                winnerSeen = rescueSeen;
                winnerAt = rescueAt;
            }
            if (winner == null) return false;

            if (mem.RecoveryActive && winner.Response != null && winner.Response.Count > 0 &&
                ++mem.RecoveryAttempts[winnerAt] > 2)
            {
                stopBy = "recuperação não avançou após duas tentativas";
                LastDetail = "A mesma tela de recuperação continuou aparecendo. Parei antes de um terceiro clique.";
                return false;
            }

            mem.Armed[winnerAt] = false;
            mem.ActedAt[winnerAt] = clock.ElapsedMilliseconds;
            if (run.Rehearsal != null && !mem.Confirmed[winnerAt])
            {
                mem.Questions++;
                FlowAnswer answer;
                // No key stays down while the person reads the question.
                ReleaseHeldForPause();
                CountFlowActive(mem, clock, false);
                var confirmingDiagnostic = _flowDiagnosticSession;
                if (confirmingDiagnostic != null) confirmingDiagnostic.Pause("Aguardando a confirmação do ensaio; a imagem mostrada é da leitura anterior à pergunta.");
                try { answer = run.Rehearsal.FirstTime(winner, winnerSeen, look, _stopEvent); }
                catch { answer = FlowAnswer.Deny; }
                CountFlowActive(mem, clock, true);
                if (CancelRequested) return false;
                if (answer == FlowAnswer.Stop) { _stop = true; _stopEvent.Set(); return false; }
                if (answer == FlowAnswer.Deny)
                {
                    DiagnosticStack(stack);
                    RepressHeldAfterPause();
                    mem.Denied[winnerAt] = true;
                    Acted(winner, "negada");
                    return false;
                }
                mem.Confirmed[winnerAt] = true;
                // The time spent answering does not count against the rearm.
                mem.ActedAt[winnerAt] = clock.ElapsedMilliseconds;
                // The question may have stayed open while the game changed.
                // Never use its pre-question image to authorize an action or
                // a return from recovery to the main macro.
                if (run.Guarded && !RecoveryActionStillSeen(winner, mem.RecoveryActive))
                {
                    stopBy = "cena mudou durante a confirmação";
                    LastDetail = "A imagem ensinada não estava mais presente após a pergunta do ensaio. Parei sem agir.";
                    return false;
                }
                if (mem.RecoveryActive)
                {
                    TickFlowActive(mem, clock);
                    if (mem.ActiveMs - mem.RecoveryStartedMs >= mem.RecoveryLimitMs)
                    {
                        stopBy = "prazo da recuperação excedido durante o ensaio";
                        LastDetail = "O prazo terminou durante a confirmação. Parei sem agir.";
                        return false;
                    }
                }
                RepressHeldAfterPause();
                DiagnosticStack(stack);
            }
            if (!mem.RecoveryActive && winner.StallAfterMinutes == 0 && winnerFresh)
                mem.LastProgressMs = mem.ActiveMs;
            if (mem.RecoveryActive && winner.Then == "back")
            {
                // Returning resumes the main macro, so it needs the same
                // fresh, position-stable proof as a taught recovery click.
                if (!RecoveryActionStillSeen(winner, true))
                {
                    stopBy = "lobby da recuperação não confirmado";
                    LastDetail = "A imagem de retorno mudou antes de reiniciar o principal. Parei sem clicar.";
                    return false;
                }
                TickFlowActive(mem, clock);
                if (mem.ActiveMs - mem.RecoveryStartedMs >= mem.RecoveryLimitMs)
                {
                    stopBy = "prazo da recuperação excedido antes do retorno";
                    LastDetail = "A confirmação do lobby chegou tarde demais. Parei sem reiniciar o principal.";
                    return false;
                }
            }
            if (run.Main == null)
            {
                // Rehearsal where the person plays: nothing is ever done, not
                // in any node. The flow still follows where the reaction leads
                // (3.5), so what it looks for next is the new node's.
                Acted(winner, "viu");
                if (winner.Then == "switch" && winner.Next != null) { BeginFlowTransition(run, winner, mem, clock); EnterNode(run, place, winner.Next, true, stack, mem, clock); RaiseStack(stack); return true; }
                if (winner.Then == "back")
                {
                    if (mem.RecoveryActive)
                    {
                        if (winner.BackTo != null && winner.BackTo != place.Root)
                        { stopBy = "recuperação não voltou ao principal"; return false; }
                        mem.RecoveryActive = false;
                        mem.LastProgressMs = mem.ActiveMs;
                    }
                    Triggered(mem, winner, clock);
                    EnterNode(run, place, winner.BackTo ?? place.Root, true, stack, mem, clock);
                    RaiseStack(stack);
                    return true;
                }
                return false;
            }
            Acted(winner, "fez");
            if (winner.Response != null && winner.Response.Count > 0 && winner.ResponseInput != null)
            {
                stack.Add(new FlowFrame { Steps = winner.Response, Input = winner.ResponseInput, Speed = winner.ResponseSpeed, Idx = 0, Of = winner, LeadMs = winner.ActDelayMs, SafeRecovery = mem.RecoveryActive });
                RaiseStack(stack);
                return true;
            }
            if (winner.ActDelayMs > 0)
            {
                // 3.5.3: nothing to do but its wait, then what comes after.
                stack.Add(new FlowFrame { Steps = new List<Step>(), Input = winner.ResponseInput, Speed = 1.0, Idx = 0, Of = winner, LeadMs = winner.ActDelayMs, SafeRecovery = mem.RecoveryActive });
                RaiseStack(stack);
                return true;
            }
            ApplyThen(run, place, winner, stack, mem, clock, ref stopBy);
            RaiseStack(stack);
            return true;
        }

        // The best of a reaction's pictures in `view`.
        internal static LookResult LookFor(FlowRunReaction r, Pixels view, Func<Pixels, int, int, Pixels> scaler)
        {
            var best = new LookResult();
            bool first = true;
            var images = r.Images;
            if (images == null) return best;
            foreach (var im in images)
            {
                if (im == null || im.Needle == null) continue;
                var hit = ImageFind.Look(view, im.Needle, im.Cut, im.Ref, r.NearOnly, r.MinScore, scaler);
                if (first || (hit.Found && !best.Found) || (hit.Found == best.Found && hit.Score > best.Score))
                {
                    if (first || !hit.Unusable) best = hit;
                    first = false;
                }
            }
            return best;
        }

        private void ApplyThen(FlowRun run, FlowPlace place, FlowRunReaction r, List<FlowFrame> stack, FlowMemory mem, Stopwatch clock, ref string stopBy)
        {
            if (r.Then == "stop") { stopBy = r.Name; return; }
            if (mem.RecoveryActive && r.Then == "restart")
            {
                stopBy = "recuperação inválida";
                return;
            }
            // Everything interrupted is dropped and the node's macro starts over.
            if (r.Then == "restart") EnterNode(run, place, place.Node, false, stack, mem, clock);
            // 3.5: another macro repeats from here on (or only looking), or the
            // flow goes back to one before it, from its first step.
            else if (r.Then == "switch" && r.Next != null) { BeginFlowTransition(run, r, mem, clock); EnterNode(run, place, r.Next, true, stack, mem, clock); }
            else if (r.Then == "back")
            {
                if (mem.RecoveryActive)
                {
                    // Only a recognised, stable lobby/start image may complete
                    // a recovery; the builder refuses actions on this edge.
                    if (r.BackTo != null && r.BackTo != place.Root)
                    { stopBy = "recuperação não voltou ao principal"; return; }
                    mem.RecoveryActive = false;
                    mem.LastProgressMs = mem.ActiveMs;
                }
                Triggered(mem, r, clock);
                EnterNode(run, place, r.BackTo ?? place.Root, true, stack, mem, clock);
            }
            // "continue": what was interrupted goes on where it stopped.
        }

        private static void BeginFlowTransition(FlowRun run, FlowRunReaction r, FlowMemory mem, Stopwatch clock)
        {
            if (run.Guarded && r.StallAfterMinutes > 0)
            {
                mem.RecoveryActive = true;
                mem.RecoveryStartedMs = mem.ActiveMs;
                mem.RecoveryLimitMs = checked(r.RecoveryMaxMinutes * GuardMinuteMs);
                mem.Recoveries++;
                ResetRecoveryLook(r.Next, mem);
                // The taught action in the new watch box may legitimately use
                // the same picture as the trigger. It must independently match
                // on two later captures before it can click.
                mem.Trigger = null;
                mem.TriggerAbsentSamples = 0;
            }
            else Triggered(mem, r, clock);
        }

        private static void ResetRecoveryLook(FlowRunNode node, FlowMemory mem)
        {
            if (node == null) return;
            var pending = new Stack<FlowRunNode>();
            pending.Push(node);
            while (pending.Count > 0)
            {
                var at = pending.Pop();
                foreach (var reaction in at.Reactions)
                {
                    int k = reaction.Key;
                    mem.Present[k] = false;
                    mem.PresentSamples[k] = mem.AbsentSamples[k] = mem.RecoveryAttempts[k] = 0;
                    if (reaction.Next != null) pending.Push(reaction.Next);
                }
            }
        }

        // What repeats starts over: the node's macro from its first step (or
        // nothing, "Só olhar"), everything interrupted dropped. Nothing stays
        // pressed: the keys held are let go FIRST and checked (a key that does
        // not let go stops the run, KeyPlaybackException). A new macro on top
        // used to let go of the old one's keys; with nothing on top ("Só
        // olhar") a key stayed down until the run ended. `entry` (another
        // node): its reactions are the ones looked for now, and each still
        // quiet since it acted counts its 10 s from here, so coming back with
        // its picture still up (the boss's screen after a whole fight) it waits.
        private void EnterNode(FlowRun run, FlowPlace place, FlowRunNode node, bool entry, List<FlowFrame> stack, FlowMemory mem, Stopwatch clock)
        {
            ReleaseAllHeld();
            _heldFrame = null;
            stack.Clear();
            if (entry)
            {
                var before = place.Watched;
                place.Node = node;
                place.Watched = WatchedIn(run, node);
                var diagnostic = _flowDiagnosticSession;
                if (diagnostic != null) diagnostic.Entered(node);
                long now = clock.ElapsedMilliseconds;
                // Every reaction that starts being looked for here waits its 10 s
                // again while it is locked: the node's own and, 3.5, a global
                // back from its own branch (a screen still up is the one it
                // acted on). One looked for all along keeps its time.
                foreach (var r in place.Watched)
                    if (!mem.Armed[r.Key] && (before == null || !before.Contains(r))) mem.ActedAt[r.Key] = now;
                var e = FlowNodeChanged;
                if (e != null) try { e(node); } catch { }
            }
            // The person plays (run.Main null): nothing is stacked, in any node,
            // whatever the node was built with.
            if (run.Main != null && node.Steps != null && node.Steps.Count > 0)
            {
                // 3.5.3: its "espera ao chegar" (only here: a reaction brought
                // the flow to it; never at the start nor between its cycles).
                var frame = NodeFrame(node);
                frame.LeadMs = node.ArriveMs;
                stack.Add(frame);
            }
        }

        // 3.5.5: `r` took the flow to another box: until its picture goes (or
        // RearmMs pass), that box's own reactions do not act.
        private static void Triggered(FlowMemory mem, FlowRunReaction r, Stopwatch clock)
        {
            mem.Trigger = r;
            mem.TriggerAt = clock.ElapsedMilliseconds;
            mem.TriggerAbsentSamples = 0;
        }

        // Is the trigger's picture still on the screen? Once it is not (or its
        // time is over), it is forgotten.
        private bool TriggerStillUp(FlowMemory mem, Pixels picture, Stopwatch clock, bool guarded)
        {
            if (mem.Trigger == null) return false;
            bool found = LookFor(mem.Trigger, picture, ScaledNeedle).Found;
            if (guarded)
            {
                if (found) { mem.TriggerAbsentSamples = 0; return true; }
                if (++mem.TriggerAbsentSamples < 2) return true;
            }
            else if (clock.ElapsedMilliseconds - mem.TriggerAt < RearmMs && found) return true;
            mem.Trigger = null;
            mem.TriggerAbsentSamples = 0;
            return false;
        }

        private static bool SameImage(FlowRunReaction a, FlowRunReaction b)
        {
            if (a == null || b == null || a.Images == null || b.Images == null) return false;
            foreach (var x in a.Images)
                foreach (var y in b.Images)
                {
                    if (x == null || y == null || x.Needle == null || y.Needle == null ||
                        x.Cut != y.Cut || x.Ref != y.Ref || x.Needle.Width != y.Needle.Width || x.Needle.Height != y.Needle.Height) continue;
                    var xb = x.Needle.Bgr; var yb = y.Needle.Bgr;
                    bool same = xb.Length == yb.Length;
                    for (int i = 0; same && i < xb.Length; i++) if (xb[i] != yb[i]) same = false;
                    if (same) return true;
                }
            return false;
        }

        private bool RecoveryActionStillSeen(FlowRunReaction reaction, bool exactLocation)
        {
            var view = View;
            if (view == null) return false;
            Pixels picture;
            Point origin;
            try
            {
                if (!view.Grab(out picture, out origin) || picture == null) return false;
                if (!exactLocation) return LookFor(reaction, picture, ScaledNeedle).Found;
                // A taught click is in fixed window coordinates. A visually
                // identical popup somewhere else cannot authorize that point.
                // The builder also requires exactly one picture for a clicked
                // recovery card; separate positions need separate cards.
                foreach (var im in reaction.Images)
                {
                    if (im == null || im.Needle == null || im.Ref.Width <= 0) continue;
                    var hit = ImageFind.Look(picture, im.Needle, im.Cut, im.Ref, true, reaction.MinScore, ScaledNeedle);
                    double scale = picture.Width / (double)im.Ref.Width;
                    int tolerance = Math.Max(2, (int)Math.Round(3 * scale));
                    int expectedX = (int)Math.Round(im.Cut.X * scale);
                    int expectedY = (int)Math.Round(im.Cut.Y * scale);
                    if (hit.Found && Math.Abs(hit.Match.X - expectedX) <= tolerance &&
                        Math.Abs(hit.Match.Y - expectedY) <= tolerance) return true;
                }
                return false;
            }
            catch { return false; }
        }

        private void Acted(FlowRunReaction r, string what)
        {
            var e = FlowActed;
            if (e != null) try { e(r, what); } catch { }
        }

        private void RaiseStack(List<FlowFrame> stack)
        {
            DiagnosticStack(stack);
            var e = FlowStack;
            if (e == null) return;
            int top = stack.Count == 0 ? -2 : (stack[stack.Count - 1].Of == null ? -1 : stack[stack.Count - 1].Of.Index);
            var under = new List<int>();
            for (int i = stack.Count - 2; i >= 0; i--) under.Add(stack[i].Of == null ? -1 : stack[i].Of.Index);
            try { e(top, under.ToArray()); } catch { }
        }

        private void DiagnosticStack(List<FlowFrame> stack)
        {
            var diagnostic = _flowDiagnosticSession;
            if (diagnostic == null) return;
            diagnostic.Stack(stack.Count == 0 ? -2 : stack[stack.Count - 1].Of == null ? -1 : stack[stack.Count - 1].Of.Index);
        }
    }
}
