using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace MacroTouch
{
    // One small, user-authorized camera gesture. The caller is responsible for
    // proving from a fresh game picture that DragPointClient is still empty,
    // safe ground and that this camera profile belongs to the current scene.
    // The pulse itself never starts or resumes a macro.
    public sealed class CameraPulseRequest
    {
        public IntPtr Window { get; set; }
        public uint ProcessId { get; set; }
        public Rectangle ExpectedClientBounds { get; set; }
        public Point DragPointClient { get; set; }
        public int Dx { get; set; }
        public int Dy { get; set; }
        public Func<bool> SafeDragPoint { get; set; }
        public Func<bool> CancelRequested { get; set; }
    }

    public sealed class CameraPulseOutcome
    {
        public bool PointerRestored { get; internal set; }
    }

    // Injectable solely so tests can prove failure boundaries without touching
    // the real desktop. A production caller uses Execute(request), never a fake.
    internal interface ICameraPulsePlatform
    {
        IntPtr ForegroundWindow { get; }
        bool IsUsableWindow(IntPtr window);
        uint ProcessIdOf(IntPtr window);
        bool TryClientBounds(IntPtr window, out Rectangle bounds);
        IntPtr RootAt(Point screenPoint);
        Rectangle VirtualScreen { get; }
        bool TryPointer(out Point point);
        bool MovePointer(Point point);
        bool LeftButtonDown { get; }
        bool RightButtonDown { get; }
        bool OtherButtonDown { get; }
        bool SendRightDown();
        bool SendRelativeMove(int dx, int dy);
        bool SendRightUp();
        void Sleep(int milliseconds);
    }

    public static class CameraPulseRuntime
    {
        // A pulse is intentionally much smaller than a full camera turn. The
        // vision controller must inspect a settled picture before each next one.
        public const int MaxAxisUnits = 12;
        private const int EdgeMargin = 64;
        private const int MaxPulseMs = 1200;
        private static int _busy;

        public static CameraPulseOutcome Execute(CameraPulseRequest request)
        {
            return Execute(request, new NativeCameraPulsePlatform());
        }

        internal static CameraPulseOutcome Execute(CameraPulseRequest request, ICameraPulsePlatform platform)
        {
            Validate(request);
            if (platform == null) throw new ArgumentNullException("platform");
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
                throw new InvalidOperationException("Outro ajuste de câmera ainda está ativo.");
            try { return Run(request, platform); }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }

        private static void Validate(CameraPulseRequest r)
        {
            if (r == null) throw new ArgumentNullException("request");
            if (r.Window == IntPtr.Zero || r.ProcessId == 0)
                throw new ArgumentException("A janela e o processo do jogo precisam estar identificados.", "request");
            var b = r.ExpectedClientBounds;
            if (b.Width <= EdgeMargin * 2 || b.Height <= EdgeMargin * 2 ||
                r.DragPointClient.X < EdgeMargin || r.DragPointClient.Y < EdgeMargin ||
                r.DragPointClient.X >= b.Width - EdgeMargin || r.DragPointClient.Y >= b.Height - EdgeMargin)
                throw new ArgumentException("O ponto ensinado deve ficar bem dentro da área do jogo.", "request");
            if (r.Dx < -MaxAxisUnits || r.Dx > MaxAxisUnits ||
                r.Dy < -MaxAxisUnits || r.Dy > MaxAxisUnits ||
                (r.Dx == 0 && r.Dy == 0) || r.Dx * r.Dx + r.Dy * r.Dy > MaxAxisUnits * MaxAxisUnits)
                throw new ArgumentOutOfRangeException("request", "O giro deve ser pequeno e diferente de zero.");
            if (r.SafeDragPoint == null)
                throw new ArgumentException("É obrigatória uma verificação visual recente do ponto de arrasto.", "request");
            // Reject overflow and a rectangle that cannot denote screen pixels.
            long x = (long)b.Left + r.DragPointClient.X, y = (long)b.Top + r.DragPointClient.Y;
            if (x < int.MinValue || x > int.MaxValue || y < int.MinValue || y > int.MaxValue)
                throw new ArgumentException("O ponto ensinado está fora das coordenadas da tela.", "request");
        }

        private static CameraPulseOutcome Run(CameraPulseRequest r, ICameraPulsePlatform p)
        {
            var outcome = new CameraPulseOutcome();
            var clock = Stopwatch.StartNew();
            var drag = new Point(checked(r.ExpectedClientBounds.Left + r.DragPointClient.X),
                                 checked(r.ExpectedClientBounds.Top + r.DragPointClient.Y));
            Point original = Point.Empty;
            bool haveOriginal = false, originalOwned = false, pointerMoved = false;
            bool downAttempted = false, released = false;
            Exception actionFailure = null;
            var releaseFailures = new List<Exception>();

            try
            {
                CheckContext(r, p, clock);
                if (!r.ExpectedClientBounds.Contains(drag) || !p.VirtualScreen.Contains(drag) || p.RootAt(drag) != r.Window)
                    throw new InvalidOperationException("O ponto ensinado não está livre dentro da janela do jogo.");
                if (p.LeftButtonDown || p.RightButtonDown || p.OtherButtonDown)
                    throw new InvalidOperationException("Já existe um botão físico do mouse pressionado.");
                if (!r.SafeDragPoint())
                    throw new InvalidOperationException("A imagem não confirma o ponto seguro para girar a câmera.");
                haveOriginal = p.TryPointer(out original);
                originalOwned = haveOriginal && r.ExpectedClientBounds.Contains(original) && p.RootAt(original) == r.Window;
                CheckContext(r, p, clock);
                if (!p.MovePointer(drag)) throw new InvalidOperationException("O mouse não alcançou o ponto ensinado.");
                pointerMoved = true;
                WaitChecked(r, p, clock, 30);
                CheckContext(r, p, clock);
                CheckPointer(r, p, drag, true);
                if (p.LeftButtonDown || p.RightButtonDown || p.OtherButtonDown)
                    throw new InvalidOperationException("Um botão do mouse foi pressionado antes do giro.");
                if (!r.SafeDragPoint())
                    throw new InvalidOperationException("O ponto seguro mudou antes do giro.");
                CheckContext(r, p, clock);

                // Down may have reached Windows even if SendInput reports a
                // failure. From this point forward, every exit tries RightUp.
                downAttempted = true;
                if (!p.SendRightDown()) throw new InvalidOperationException("Windows recusou pressionar o botão direito.");
                WaitChecked(r, p, clock, 30);
                CheckContext(r, p, clock);
                CheckPointer(r, p, drag, false);
                if (!p.SendRelativeMove(r.Dx, r.Dy))
                    throw new InvalidOperationException("Windows recusou o movimento relativo da câmera.");
                WaitChecked(r, p, clock, 45);
                CheckContext(r, p, clock);
                CheckPointer(r, p, drag, false);
            }
            catch (Exception ex) { actionFailure = ex; }
            finally
            {
                // Focus may already have changed. Releasing an attempted press
                // is the only input allowed then; never withhold it on a failed
                // context check. SendInput success is not proof the key is up.
                if (downAttempted)
                {
                    for (int attempt = 0; attempt < 3 && !released; attempt++)
                    {
                        try
                        {
                            bool sent = p.SendRightUp();
                            p.Sleep(10);
                            released = sent && !p.RightButtonDown;
                        }
                        catch (Exception ex) { releaseFailures.Add(ex); }
                    }
                }
                else released = true;
            }

            if (!released)
            {
                string message = "Não confirmei a soltura do botão direito após três tentativas.";
                if (actionFailure != null) { message += " O gesto também falhou: " + actionFailure.Message; releaseFailures.Insert(0, actionFailure); }
                Exception detail = releaseFailures.Count == 0 ? null : releaseFailures.Count == 1
                    ? releaseFailures[0] : new AggregateException(releaseFailures);
                throw new InvalidOperationException(message, detail);
            }

            // Cursor restoration is cosmetic. Never move it after a failed
            // gesture, after focus/geometry changed, or outside this game.
            if (actionFailure == null && pointerMoved && originalOwned)
            {
                try
                {
                    CheckContext(r, p, clock);
                    Point current;
                    if (p.TryPointer(out current) && r.ExpectedClientBounds.Contains(current) &&
                        p.RootAt(current) == r.Window &&
                        !p.LeftButtonDown && !p.RightButtonDown && !p.OtherButtonDown &&
                        p.MovePointer(original)) outcome.PointerRestored = true;
                }
                catch { /* restoration never hides the gesture's result */ }
            }
            if (actionFailure != null) ExceptionDispatchInfo.Capture(actionFailure).Throw();
            return outcome;
        }

        private static void CheckContext(CameraPulseRequest r, ICameraPulsePlatform p, Stopwatch clock)
        {
            if (clock.ElapsedMilliseconds > MaxPulseMs || (r.CancelRequested != null && r.CancelRequested()))
                throw new OperationCanceledException("Ajuste de câmera cancelado ou fora do prazo.");
            Rectangle current;
            if (p.ForegroundWindow != r.Window || !p.IsUsableWindow(r.Window) ||
                p.ProcessIdOf(r.Window) != r.ProcessId ||
                !p.TryClientBounds(r.Window, out current) || current != r.ExpectedClientBounds)
                throw new InvalidOperationException("A janela, o processo ou o tamanho do jogo mudou; parei o ajuste.");
        }

        private static void CheckPointer(CameraPulseRequest r, ICameraPulsePlatform p, Point drag, bool exact)
        {
            Point point;
            if (!p.TryPointer(out point) || !r.ExpectedClientBounds.Contains(point) || p.RootAt(point) != r.Window)
                throw new InvalidOperationException("O ponteiro saiu da área do jogo; parei o ajuste.");
            if (exact && (Math.Abs((long)point.X - drag.X) > 2 || Math.Abs((long)point.Y - drag.Y) > 2))
                throw new InvalidOperationException("O ponteiro não chegou ao ponto de arrasto ensinado.");
        }

        private static void WaitChecked(CameraPulseRequest r, ICameraPulsePlatform p, Stopwatch clock, int milliseconds)
        {
            for (int remaining = milliseconds; remaining > 0;)
            {
                int n = Math.Min(5, remaining);
                p.Sleep(n);
                remaining -= n;
                CheckContext(r, p, clock);
            }
        }

        private sealed class NativeCameraPulsePlatform : ICameraPulsePlatform
        {
            public IntPtr ForegroundWindow { get { return Native.GetForegroundWindow(); } }
            public bool IsUsableWindow(IntPtr w) { return Native.IsWindow(w) && Native.IsWindowVisible(w) && !Native.IsIconic(w) && Native.IsWindowEnabled(w); }
            public uint ProcessIdOf(IntPtr w) { return Native.ProcessIdOfWindow(w); }
            public bool TryClientBounds(IntPtr w, out Rectangle bounds)
            {
                bounds = Rectangle.Empty;
                WindowGeometrySnapshot snapshot;
                if (!WindowGeometry.TryCapture(w, out snapshot)) return false;
                bounds = snapshot.ClientBounds;
                return snapshot.IsValid;
            }
            public IntPtr RootAt(Point point)
            {
                IntPtr at = Native.WindowFromPoint(new Native.POINT { X = point.X, Y = point.Y });
                if (at == IntPtr.Zero) return at;
                IntPtr root = Native.GetAncestor(at, Native.GA_ROOT);
                return root == IntPtr.Zero ? at : root;
            }
            public Rectangle VirtualScreen { get { return SystemInformation.VirtualScreen; } }
            public bool TryPointer(out Point point)
            {
                Native.POINT value;
                bool okay = Native.GetCursorPos(out value);
                point = okay ? new Point(value.X, value.Y) : Point.Empty;
                return okay;
            }
            public bool MovePointer(Point point) { return DesktopInput.MoveTo(point.X, point.Y); }
            public bool LeftButtonDown { get { return (Native.GetAsyncKeyState(1) & 0x8000) != 0; } }
            public bool RightButtonDown { get { return (Native.GetAsyncKeyState(2) & 0x8000) != 0; } }
            public bool OtherButtonDown { get { return (Native.GetAsyncKeyState(4) & 0x8000) != 0 ||
                                                   (Native.GetAsyncKeyState(5) & 0x8000) != 0 ||
                                                   (Native.GetAsyncKeyState(6) & 0x8000) != 0; } }
            public bool SendRightDown() { return Send(Native.MOUSEEVENTF_RIGHTDOWN, 0, 0); }
            public bool SendRelativeMove(int dx, int dy) { return Send(Native.MOUSEEVENTF_MOVE, dx, dy); }
            public bool SendRightUp() { return Send(Native.MOUSEEVENTF_RIGHTUP, 0, 0); }
            public void Sleep(int ms) { Thread.Sleep(ms); }
            private static bool Send(uint flags, int dx, int dy)
            {
                var input = new Native.INPUT[1];
                input[0].type = Native.INPUT_MOUSE;
                input[0].mi.dx = dx;
                input[0].mi.dy = dy;
                input[0].mi.dwFlags = flags;
                return Native.SendInput(1, input, Marshal.SizeOf(typeof(Native.INPUT))) == 1;
            }
        }
    }
}
