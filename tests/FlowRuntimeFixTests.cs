using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunFlowRuntimeFixTests()
        {
            Run("3.3.4 F1 reação interrompe busca antes do fallback", TestFlowFindReactionBoundary);
            Run("3.3.4 F1 pausa e foco invalidam busca pendente", TestFlowFindPauseAndHealth);
            Run("3.3.4 F1 pergunta negada invalida imagem e preserva pausa", TestFlowDeniedQuestionBoundary);
            Run("3.3.4 F6 cadência real do PC e recuperação", TestFlowDesktopCaptureCadence);
            Run("3.3.4 F7 velocidade própria do arrasto da reação", TestFlowResponseDragSpeed);
            Run("3.3.4 F8 trajetos equivalentes e opção desligada", TestFlowTravelParity);
            Run("3.3.4 F8 trajeto interrompido retoma e para seguro", TestFlowTravelInterruptions);
        }

        // Every operation is synthetic. A move records a point; it never
        // calls DesktopInput, SendInput, SetCursorPos, a hook or ADB.
        private sealed class FlowTraceInput : IMacroInput, ILogicalCoordinateInput
        {
            private readonly object _gate = new object();
            private readonly List<string> _events = new List<string>();
            private readonly Dictionary<int, long> _tapTimes = new Dictionary<int, long>();
            private readonly Stopwatch _clock = Stopwatch.StartNew();
            private Point _position;
            public bool PathEnabled = true;
            public Action<int> OnTap;
            public Action<int> OnMove;
            public long PressedAt, HeldMs = -1, FirstTapMs = -1, SecondTapMs = -1;
            public int TapCount;
            public string[] Events { get { lock (_gate) return _events.ToArray(); } }
            public long TimeOfTap(int x) { lock (_gate) { long t; return _tapTimes.TryGetValue(x, out t) ? t : -1; } }
            public bool SupportsPath { get { return PathEnabled; } }
            public int LastActionMs { get { return 0; } }
            public bool TryScreenToLogical(Point point, out Point logical) { logical = point; return true; }
            public bool Move(int x, int y)
            {
                lock (_gate) { _position = new Point(x, y); _events.Add("M" + x); }
                if (OnMove != null) OnMove(x);
                return true;
            }
            public bool Tap(int x, int y, Func<bool> cancelled)
            {
                if (cancelled != null && cancelled()) return false;
                lock (_gate)
                {
                    _position = new Point(x, y); _events.Add("C" + x); TapCount++;
                    _tapTimes[x] = _clock.ElapsedMilliseconds;
                    if (FirstTapMs < 0) FirstTapMs = _clock.ElapsedMilliseconds;
                    else if (SecondTapMs < 0) SecondTapMs = _clock.ElapsedMilliseconds;
                }
                if (OnTap != null) OnTap(x);
                return true;
            }
            public bool Swipe(int a, int b, int c, int d, int ms, Func<bool> stop) { return Tap(a, b, stop); }
            public bool Hold(int a, int b, int ms, Func<bool> stop) { return Tap(a, b, stop); }
            public bool Press() { PressedAt = _clock.ElapsedMilliseconds; return true; }
            public bool Release() { HeldMs = _clock.ElapsedMilliseconds - PressedAt; return true; }
            public bool ClickHere(bool right, Func<bool> stop) { return Tap(0, 0, stop); }
            public void Cancel() { }
        }

        private static Settings FlowFixSettings(bool watchdog)
        {
            var s = PlayerSettings(watchdog);
            s.FollowPath = true;
            s.JitterPx = s.JitterPercent = 0;
            s.Speed = 1;
            return s;
        }

        private static Step MissingFlowButton(Pixels button, int wait)
        {
            return new Step { X = 99, Y = 99, X2 = 99, Y2 = 99, DelayAfterMs = 100,
                Find = new StepFind { Image = button.ToPngBase64(), X = 20, Y = 20,
                    W = button.Width, H = button.Height, RefW = 320, RefH = 240,
                    ClickX = 3, ClickY = 3, Where = "near", MinScore = 99, WaitMs = wait, Else = "click" } };
        }

        private static void TestFlowFindReactionBoundary()
        {
            foreach (bool stop in new[] { true, false })
            {
                var view = new ScriptedView(Backdrop(320, 240, 211));
                var urgent = Sticker(30, 20, 212);
                var button = Sticker(30, 20, 213);
                var input = new FlowTraceInput { PathEnabled = false };
                var player = new Player { View = view };
                view.BeforeGrab = delegate { if (view.Grabs == 2) view.Show("urgent", urgent, new Point(200, 100)); };
                input.OnTap = delegate(int x)
                {
                    if (x == 700) { view.Hide("urgent"); view.Show("button", button, new Point(20, 20)); }
                    if (x == 23) player.Stop();
                };
                var run = new FlowRun { Main = new List<Step> { MissingFlowButton(button, 400) }, MainInput = input, CheckEveryMs = 20 };
                run.Reactions.Add(ReactionOn(0, "urgente", urgent, new Point(200, 100), new Size(320, 240),
                    stop ? null : Taps(700), input, stop ? "stop" : "continue"));
                try
                {
                    player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                    Assert(WaitUntil(delegate { return !player.IsRunning; }, 4000), "a reação não interrompeu a busca");
                    var events = string.Join(",", input.Events);
                    Assert(!events.Contains("C99"), "a imagem urgente apareceu durante a busca, mas houve fallback: " + events);
                    Equal(stop ? "" : "C700,C23", events, "o passo não refez a busca depois da reação");
                }
                finally { player.StopAndWait(3000); }
            }
        }

        private static void TestFlowFindPauseAndHealth()
        {
            foreach (bool loseHealth in new[] { false, true })
            {
                var view = new ScriptedView(Backdrop(320, 240, 221));
                var button = Sticker(30, 20, 222);
                var input = new FlowTraceInput { PathEnabled = false };
                var player = new Player { View = view };
                int healthy = 1;
                using (var paused = new ManualResetEvent(false))
                {
                    player.StateChanged += delegate(PlayerState state, string message) { if (state == PlayerState.Paused) paused.Set(); };
                    view.BeforeGrab = delegate
                    {
                        if (view.Grabs != 2) return;
                        if (loseHealth) Interlocked.Exchange(ref healthy, 0);
                        else player.RequestPause();
                    };
                    input.OnTap = delegate { player.Stop(); };
                    var run = new FlowRun { Main = new List<Step> { MissingFlowButton(button, 100) }, MainInput = input, CheckEveryMs = 10000 };
                    try
                    {
                        player.StartFlow(run, FlowFixSettings(true), delegate { return Interlocked.CompareExchange(ref healthy, 0, 0) == 1; }, null, "sem foco", 0);
                        Assert(paused.WaitOne(2000), "a busca não cedeu para a pausa/perda de foco");
                        Thread.Sleep(180); // longer than the old search's timeout
                        Equal(0, input.TapCount, "um fallback escapou enquanto pausado");
                        view.Show("button", button, new Point(20, 20));
                        Interlocked.Exchange(ref healthy, 1);
                        player.Resume();
                        Assert(WaitUntil(delegate { return !player.IsRunning; }, 3000), "não retomou a busca");
                        Equal("C23", string.Join(",", input.Events), "retomou um resultado antigo em vez de buscar novamente");
                    }
                    finally { player.StopAndWait(3000); player.Resume(); }
                }
            }
        }

        private static void TestFlowDesktopCaptureCadence()
        {
            var view = new ScriptedView(Backdrop(320, 240, 231));
            var input = new FlowTraceInput { PathEnabled = false };
            var player = new Player { View = view };
            int healthy = 1;
            using (var paused = new ManualResetEvent(false))
            {
                player.StateChanged += delegate(PlayerState state, string message) { if (state == PlayerState.Paused) paused.Set(); };
                var run = new FlowRun { Main = new List<Step> { new Step { X = 1, Y = 1, DelayAfterMs = 20 } }, MainInput = input, CheckEveryMs = 10000 };
                try
                {
                    player.StartFlow(run, FlowFixSettings(true), delegate { return Interlocked.CompareExchange(ref healthy, 0, 0) == 1; }, null, "sem foco", 0);
                    Assert(WaitUntil(delegate { return input.TapCount >= 5; }, 1500), "PC saudável não avançou");
                    Equal(1, view.Grabs, "saúde positiva zerou a cadência do observador");
                    Interlocked.Exchange(ref healthy, 0);
                    Assert(paused.WaitOne(1500), "perda de foco não pausou");
                    int held = input.TapCount;
                    Thread.Sleep(100);
                    Equal(held, input.TapCount, "clicou com foco perdido");
                    Interlocked.Exchange(ref healthy, 1);
                    Assert(WaitUntil(delegate { return view.Grabs >= 2 && input.TapCount > held; }, 2000), "recuperação real não forçou nova captura");
                    Equal(2, view.Grabs, "recuperação entrou em captura contínua");
                }
                finally { player.StopAndWait(3000); }
            }
        }

        private static void TestFlowDeniedQuestionBoundary()
        {
            foreach (bool duringSearch in new[] { true, false })
            {
                var view = new ScriptedView(Backdrop(320, 240, 271));
                var urgent = Sticker(30, 20, 272);
                var button = Sticker(30, 20, 273);
                var input = new FlowTraceInput { PathEnabled = false };
                var player = new Player { View = view };
                view.BeforeGrab = delegate
                {
                    if (view.Grabs != 2) return;
                    view.Show("urgent", urgent, new Point(200, 100));
                    if (duringSearch) view.Show("button", button, new Point(20, 20));
                    Thread.Sleep(30); // the after-grab checkpoint is due
                };
                var rehearsal = new ScriptedRehearsal();
                rehearsal.Answer = delegate
                {
                    Thread.Sleep(200);
                    view.Hide("urgent"); view.Hide("button");
                    return FlowAnswer.Deny;
                };
                var find = MissingFlowButton(button, 80);
                find.Find.Else = "stop";
                var main = duringSearch ? new List<Step> { find } : new List<Step> {
                    new Step { X = 10, Y = 10, DelayAfterMs = 400 }, new Step { X = 20, Y = 20 }
                };
                input.OnTap = delegate(int x) { if (duringSearch || x == 20) player.Stop(); };
                var run = new FlowRun { Main = main, MainInput = input, CheckEveryMs = duringSearch ? 1 : 80, Rehearsal = rehearsal };
                run.Reactions.Add(ReactionOn(0, "negada", urgent, new Point(200, 100), new Size(320, 240), null, input, "continue"));
                try
                {
                    player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                    Assert(WaitUntil(delegate { return !player.IsRunning; }, 3500), "a pergunta negada não deixou o fluxo terminar");
                    Equal(1, rehearsal.Asked.Count, "o caso não passou pela pergunta negada");
                    if (duringSearch) Equal(0, input.TapCount, "clicou usando a imagem anterior à pergunta negada");
                    else Assert(input.TimeOfTap(20) - input.TimeOfTap(10) >= 560,
                        "o tempo da pergunta negada consumiu a pausa: " + (input.TimeOfTap(20) - input.TimeOfTap(10)) + "ms");
                }
                finally { player.StopAndWait(3000); }
            }
        }

        private static void TestFlowResponseDragSpeed()
        {
            foreach (double responseSpeed in new[] { 4.0, 0.5 })
            {
                var view = new ScriptedView(Backdrop(320, 240, 241));
                var image = Sticker(30, 20, 242);
                view.Show("drag", image, new Point(200, 100));
                var input = new FlowTraceInput();
                var player = new Player { View = view };
                var drag = new Step { KindValue = StepKind.Swipe, X = 10, Y = 10, X2 = 20, Y2 = 20,
                    DurationMs = 400, Drag = new List<int> { 10, 10, 0, 20, 20, 400 } };
                var reaction = ReactionOn(0, "arrasto", image, new Point(200, 100), new Size(320, 240), new List<Step> { drag }, input, "stop");
                reaction.ResponseSpeed = responseSpeed;
                var run = new FlowRun { Main = Taps(1), MainInput = input, MainSpeed = 1, Reactions = { reaction } };
                try
                {
                    player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                    Assert(WaitUntil(delegate { return !player.IsRunning; }, 3000), "o arrasto não terminou");
                    long expected = (long)(400 / responseSpeed);
                    Assert(input.HeldMs >= expected - 25 && input.HeldMs <= expected + 200,
                        "reação " + responseSpeed + "x: esperados " + expected + "ms, observados " + input.HeldMs + "ms");
                }
                finally { player.StopAndWait(3000); }
            }
        }

        private static List<Step> FlowTravelSteps()
        {
            return new List<Step> {
                new Step { X = 13, Y = 13, X2 = 13, Y2 = 13, DelayAfterMs = 180,
                    Path = new List<int> { 11, 11, 0, 12, 12, 40, 13, 13, 80 } },
                new Step { X = 23, Y = 23, X2 = 23, Y2 = 23, DelayAfterMs = 500,
                    Path = new List<int> { 21, 21, 0, 22, 22, 100, 23, 23, 200 } }
            };
        }

        private static void TestFlowTravelParity()
        {
            foreach (bool follow in new[] { true, false })
            foreach (bool flow in new[] { false, true })
            {
                var input = new FlowTraceInput();
                var player = new Player { View = new ScriptedView(Backdrop(320, 240, 251)) };
                input.OnTap = delegate(int x) { if (x == 23) player.Stop(); };
                var settings = FlowFixSettings(false);
                settings.FollowPath = follow;
                try
                {
                    if (flow) player.StartFlow(new FlowRun { Main = FlowTravelSteps(), MainInput = input }, settings, null, null, "", 0);
                    else player.Start(new Macro { Steps = FlowTravelSteps() }, settings, input, null, null, "", 0);
                    Assert(WaitUntil(delegate { return !player.IsRunning; }, 3000), "o trajeto não terminou");
                    Equal(follow ? "M11,M12,M13,C13,M21,M22,M23,C23" : "C13,C23", string.Join(",", input.Events),
                        "trajeto fora de ordem, flow=" + flow + ", follow=" + follow);
                    if (follow) Assert(input.FirstTapMs >= 60, "o primeiro trajeto não cumpriu seu tempo");
                    Assert(input.SecondTapMs - input.FirstTapMs >= 150, "a aproximação não respeitou a pausa do passo anterior");
                }
                finally { player.StopAndWait(3000); }
            }
        }

        private static void TestFlowTravelInterruptions()
        {
            foreach (int mode in new[] { 0, 1, 2 })
            {
                var view = new ScriptedView(Backdrop(320, 240, 261));
                var image = Sticker(30, 20, 262);
                var input = new FlowTraceInput();
                var player = new Player { View = view };
                int healthy = 1;
                using (var paused = new ManualResetEvent(false))
                {
                    player.StateChanged += delegate(PlayerState state, string message) { if (state == PlayerState.Paused) paused.Set(); };
                    input.OnMove = delegate(int x)
                    {
                        if (x != 21) return;
                        if (mode == 1) player.RequestPause();
                        else if (mode == 2) Interlocked.Exchange(ref healthy, 0);
                        else view.Show("urgent", image, new Point(200, 100));
                    };
                    input.OnTap = delegate(int x) { if (x == 700) view.Hide("urgent"); if (x == 23) player.Stop(); };
                    var reaction = ReactionOn(0, "urgente", image, new Point(200, 100), new Size(320, 240),
                        new List<Step> { new Step { X = 700, Y = 700, DelayAfterMs = 150 } }, input, "continue");
                    var run = new FlowRun { Main = FlowTravelSteps(), MainInput = input, CheckEveryMs = 10, Reactions = { reaction } };
                    try
                    {
                        player.StartFlow(run, FlowFixSettings(mode == 2), delegate { return Interlocked.CompareExchange(ref healthy, 0, 0) == 1; }, null, "sem foco", 0);
                        if (mode != 0)
                        {
                            Assert(paused.WaitOne(2000), "pausa não interrompeu o trajeto");
                            string held = string.Join(",", input.Events);
                            Thread.Sleep(120);
                            Equal(held, string.Join(",", input.Events), "o mouse continuou andando pausado");
                            if (mode == 1)
                            {
                                Assert(player.StopAndWait(1000), "stop no trajeto pausado não terminou");
                                Equal("M11,M12,M13,C13,M21", string.Join(",", input.Events), "stop permitiu destino/clique depois do ponto interrompido");
                            }
                            else
                            {
                                Interlocked.Exchange(ref healthy, 1);
                                Assert(WaitUntil(delegate { return !player.IsRunning; }, 3000), "não retomou o trajeto após recuperar foco");
                                Equal("M11,M12,M13,C13,M21,M22,M23,C23", string.Join(",", input.Events), "recuperação repetiu/perdeu pontos do caminho");
                            }
                        }
                        else
                        {
                            Assert(WaitUntil(delegate { return !player.IsRunning; }, 3000), "não retomou o trajeto após a reação");
                            Equal("M11,M12,M13,C13,M21,C700,M22,M23,C23", string.Join(",", input.Events), "a retomada repetiu ou perdeu pontos/cliques");
                            Assert(input.TimeOfTap(23) - input.TimeOfTap(13) >= 300, "a reação consumiu tempo do trajeto interrompido");
                        }
                    }
                    finally { player.StopAndWait(3000); player.Resume(); }
                }
            }
        }
    }
}
