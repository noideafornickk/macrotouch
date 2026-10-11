using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MacroTouch
{
    // Teaching only: this component observes one physical right-button camera
    // gesture. It never sends mouse or keyboard input, and never starts a macro.
    public sealed class CameraGestureRequest
    {
        public IntPtr Window { get; set; }
        public uint ProcessId { get; set; }
        public Rectangle ExpectedClientBounds { get; set; }
        public Func<bool> CancelRequested { get; set; }
        // Called on the recorder's STA thread after observation and a fresh
        // before-picture are ready. It may beep, but must not touch WinForms UI.
        public Action ReadySignal { get; set; }
    }

    public sealed class CameraGestureMotion
    {
        public int AtMs { get; internal set; }
        public int Dx { get; internal set; }
        public int Dy { get; internal set; }
    }

    public sealed class CameraGestureCapture
    {
        public Pixels Before { get; internal set; }
        public Pixels AfterEarly { get; internal set; }
        public Pixels After { get; internal set; }
        public IList<CameraGestureMotion> Motions { get; internal set; }
        public int DurationMs { get; internal set; }
        public int TotalDx { get; internal set; }
        public int TotalDy { get; internal set; }
    }

    internal struct CameraRawMousePacket
    {
        public IntPtr Device;
        public ushort Flags, Buttons;
        public short Wheel;
        public int Dx, Dy;
    }

    // All input-policy decisions are independent of the desktop. The tests
    // feed this with fake RAWMOUSE packets, including failures at boundaries.
    internal sealed class CameraGesturePolicy
    {
        internal const int MaxGestureMs = 15000;
        internal const int MaxTravel = 3500;
        internal const int MaxPackets = 25000;
        private uint _beforeEndTick;
        private readonly uint _readyTick;
        private uint _previousTick, _downTick;
        private IntPtr _device;
        private int _travel;
        private int _packetCount;
        private bool _down, _up;
        private readonly List<CameraGestureMotion> _motions = new List<CameraGestureMotion>();
        internal string Problem { get; private set; }
        internal bool Pressed { get { return _down; } }
        internal bool Released { get { return _up; } }
        internal uint ReleaseTick { get; private set; }
        internal int DurationMs { get; private set; }
        internal int TotalDx { get; private set; }
        internal int TotalDy { get; private set; }
        internal long PressWallMs { get; set; }
        internal IList<CameraGestureMotion> Motions { get { return _motions.AsReadOnly(); } }

        internal CameraGesturePolicy(uint beforeEndTick, uint readyTick)
        {
            _beforeEndTick = beforeEndTick;
            _readyTick = readyTick;
            _previousTick = readyTick;
            PressWallMs = -1;
            if (!AtOrBefore(beforeEndTick, readyTick)) Problem = "before-after-signal";
        }

        internal void UpdateBefore(uint endTick)
        {
            if (Problem != null || _down || !AtOrBefore(_beforeEndTick, endTick))
            { Fail("before-picture-out-of-order"); return; }
            _beforeEndTick = endTick;
        }

        internal static bool AtOrBefore(uint a, uint b) { return unchecked((int)(a - b)) <= 0; }

        internal void Keyboard() { Fail("keyboard-input"); }

        internal void Fail(string reason)
        {
            if (Problem == null) Problem = reason;
        }

        internal void Mouse(CameraRawMousePacket p, uint tick)
        {
            if (Problem != null) return;
            if (++_packetCount > 250000) { Fail("event-limit"); return; }
            if (!AtOrBefore(_readyTick, tick) || !AtOrBefore(_previousTick, tick))
            { Fail("input-before-signal-or-reversed-time"); return; }
            _previousTick = tick;
            if (p.Flags != 0) { Fail("absolute-or-unsupported-motion"); return; }
            if ((p.Buttons & ~12) != 0 || p.Wheel != 0)
            { Fail("other-button-or-wheel"); return; }
            bool press = (p.Buttons & 4) != 0, release = (p.Buttons & 8) != 0;
            if (press && release) { Fail("simultaneous-down-up"); return; }
            if (press)
            {
                if (_down || _up) { Fail("second-gesture"); return; }
                if (!AtOrBefore(_beforeEndTick, tick) || unchecked(tick - _beforeEndTick) > 500)
                { Fail("stale-before-picture"); return; }
                _down = true;
                _downTick = tick;
                _device = p.Device;
            }
            if (!_down)
            {
                if (release) Fail("up-without-down");
                return; // passive movement while waiting for the one gesture
            }
            if (_up)
            {
                if (press || release) Fail("second-gesture");
                return; // passive movement after release does not rotate camera
            }
            if (p.Device != _device) { Fail("different-mouse-device"); return; }
            uint elapsed = unchecked(tick - _downTick);
            if (elapsed > MaxGestureMs) { Fail("gesture-time-limit"); return; }
            if (Math.Abs((long)p.Dx) > 40 || Math.Abs((long)p.Dy) > 40 ||
                _travel + Math.Abs((long)p.Dx) + Math.Abs((long)p.Dy) > MaxTravel ||
                _motions.Count >= MaxPackets)
            { Fail("movement-limit"); return; }
            _travel += Math.Abs(p.Dx) + Math.Abs(p.Dy);
            TotalDx = checked(TotalDx + p.Dx);
            TotalDy = checked(TotalDy + p.Dy);
            if (p.Dx != 0 || p.Dy != 0)
                _motions.Add(new CameraGestureMotion { AtMs = (int)elapsed, Dx = p.Dx, Dy = p.Dy });
            if (release)
            {
                _up = true;
                ReleaseTick = tick;
                DurationMs = (int)elapsed;
                if (DurationMs < 300 || _travel < 40 || _motions.Count < 6)
                    Fail("gesture-too-small-or-fast");
            }
        }

        internal bool Complete { get { return Problem == null && _down && _up; } }
    }

    public static class CameraGestureRecorder
    {
        private static int _busy;

        internal static bool SameContext(IntPtr expectedWindow, uint expectedPid, Rectangle expectedClient,
                                         IntPtr foreground, uint actualPid, Rectangle actualClient,
                                         bool visible, bool minimized, bool hung)
        {
            return expectedWindow != IntPtr.Zero && expectedPid != 0 && expectedClient.Width > 0 &&
                   expectedClient.Height > 0 && foreground == expectedWindow && actualPid == expectedPid &&
                   actualClient == expectedClient && visible && !minimized && !hung;
        }

        public static Task<CameraGestureCapture> CaptureAsync(CameraGestureRequest request)
        {
            if (request == null) throw new ArgumentNullException("request");
            if (request.Window == IntPtr.Zero || request.ProcessId == 0 ||
                request.ExpectedClientBounds.Width < 400 || request.ExpectedClientBounds.Height < 300 ||
                request.ReadySignal == null)
                throw new ArgumentException("Janela, processo, tamanho e sinal de início são obrigatórios.", "request");
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
                throw new InvalidOperationException("Já existe uma captura de giro em andamento.");
            var done = new TaskCompletionSource<CameraGestureCapture>();
            try
            {
                var thread = new Thread(delegate()
                {
                    CaptureSession session = null;
                    Exception failure = null;
                    try
                    {
                        using (session = new CaptureSession(request)) Application.Run(session);
                    }
                    catch (Exception ex) { failure = ex; }
                    finally
                    {
                        Interlocked.Exchange(ref _busy, 0);
                        if (failure == null && session != null) failure = session.Failure;
                        if (failure != null) done.TrySetException(failure);
                        else if (session != null && session.Result != null) done.TrySetResult(session.Result);
                        else done.TrySetException(new InvalidOperationException("Captura de giro incompleta."));
                    }
                });
                thread.Name = "MacroTouch.CameraGestureRecorder";
                thread.IsBackground = true;
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
            }
            catch { Interlocked.Exchange(ref _busy, 0); throw; }
            return done.Task;
        }

        // RAWINPUTHEADER is 16 bytes on x86, 24 on x64; RAWMOUSE starts
        // immediately after it. No struct-layout assumptions enter policy.
        internal static bool TryParseMousePacket(byte[] data, int headerSize, out CameraRawMousePacket packet)
        {
            packet = new CameraRawMousePacket();
            if ((headerSize != 16 && headerSize != 24) || data == null || data.Length < headerSize + 24 ||
                BitConverter.ToUInt32(data, 0) != 0 || BitConverter.ToUInt32(data, 4) != data.Length)
                return false;
            packet.Device = headerSize == 24 ? new IntPtr(BitConverter.ToInt64(data, 8)) :
                                               new IntPtr(BitConverter.ToInt32(data, 8));
            packet.Flags = BitConverter.ToUInt16(data, headerSize);
            packet.Buttons = BitConverter.ToUInt16(data, headerSize + 4);
            packet.Wheel = BitConverter.ToInt16(data, headerSize + 6);
            packet.Dx = BitConverter.ToInt32(data, headerSize + 12);
            packet.Dy = BitConverter.ToInt32(data, headerSize + 16);
            return true;
        }

        private sealed class CaptureSession : ApplicationContext
        {
            private readonly CameraGestureRequest _request;
            private readonly Stopwatch _wait = Stopwatch.StartNew();
            private readonly Stopwatch _armed = new Stopwatch();
            private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 40 };
            private RawWindow _raw;
            private Native.WinEventProc _focusProc;
            private IntPtr _focusHook;
            private CameraGesturePolicy _policy;
            private Pixels _before, _afterEarly, _after;
            private uint _beforeEndTick;
            private long _lastBeforeAt, _releaseAt, _lastAfterAt;
            private bool _finished;
            public CameraGestureCapture Result { get; private set; }
            public Exception Failure { get; private set; }

            public CaptureSession(CameraGestureRequest request)
            {
                _request = request;
                _timer.Tick += Tick;
                _timer.Start();
            }

            private bool Canceled() { return _request.CancelRequested != null && _request.CancelRequested(); }

            private bool Context()
            {
                WindowGeometrySnapshot g;
                if (Canceled() || !Native.IsWindow(_request.Window) ||
                    !WindowGeometry.TryCapture(_request.Window, out g) || !g.IsValid) return false;
                return SameContext(_request.Window, _request.ProcessId, _request.ExpectedClientBounds,
                    Native.GetForegroundWindow(), Native.ProcessIdOfWindow(_request.Window), g.ClientBounds,
                    Native.IsWindowVisible(_request.Window), Native.IsIconic(_request.Window),
                    Snapshot.IsHung(_request.Window));
            }

            private bool AnyKeyOrButtonHeld()
            {
                for (int vk = 1; vk <= 6; vk++)
                    if ((Native.GetAsyncKeyState(vk) & 0x8000) != 0) return true;
                for (int vk = 8; vk <= 254; vk++)
                    if ((Native.GetAsyncKeyState(vk) & 0x8000) != 0) return true;
                return false;
            }

            private bool CursorOnGame()
            {
                Native.POINT p;
                if (!Native.GetCursorPos(out p) || !_request.ExpectedClientBounds.Contains(p.X, p.Y)) return false;
                IntPtr at = Native.WindowFromPoint(p);
                if (at == IntPtr.Zero) return false;
                IntPtr root = Native.GetAncestor(at, Native.GA_ROOT);
                return (root == IntPtr.Zero ? at : root) == _request.Window;
            }

            private Pixels Grab(out uint endTick)
            {
                endTick = 0;
                if (!Context() || !CursorOnGame() || AnyKeyOrButtonHeld())
                    throw new InvalidOperationException("Jogo, cursor ou botões fora do contexto ensinado.");
                uint startTick = GetTickCount();
                Pixels picture;
                Point origin;
                bool okay = new DesktopGameView(delegate { return _request.Window; }).Grab(out picture, out origin);
                endTick = GetTickCount();
                if (!okay || picture == null || origin != _request.ExpectedClientBounds.Location ||
                    picture.Size != _request.ExpectedClientBounds.Size || !Context() || !CursorOnGame() ||
                    AnyKeyOrButtonHeld() ||
                    unchecked(endTick - startTick) > 150)
                    throw new InvalidOperationException("Foto do jogo indisponível, tardia ou com contexto alterado.");
                return picture;
            }

            private void Tick(object sender, EventArgs args)
            {
                try
                {
                    if (_finished) return;
                    if (Canceled()) { Stop("Captura cancelada."); return; }
                    if (_policy == null)
                    {
                        if (_wait.ElapsedMilliseconds > 20000) { Stop("Jogo não ficou pronto em 20 segundos."); return; }
                        if (Native.GetForegroundWindow() != _request.Window) return;
                        if (!Context()) { Stop("Janela ou tamanho do jogo mudou."); return; }
                        if (AnyKeyOrButtonHeld() || !CursorOnGame()) return;
                        _raw = new RawWindow(this);
                        _focusProc = delegate(IntPtr hook, uint evt, IntPtr hwnd, int obj, int child, uint thread, uint time)
                        { if (hwnd != _request.Window) Stop("O jogo perdeu o foco."); };
                        _focusHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND,
                            IntPtr.Zero, _focusProc, 0, 0, Native.WINEVENT_OUTOFCONTEXT);
                        if (_focusHook == IntPtr.Zero) throw new InvalidOperationException("Não consegui observar o foco do jogo.");
                        _before = Grab(out _beforeEndTick);
                        _armed.Start();
                        _lastBeforeAt = _armed.ElapsedMilliseconds;
                        uint readyTick = GetTickCount();
                        _policy = new CameraGesturePolicy(_beforeEndTick, readyTick);
                        _request.ReadySignal();
                        if (_policy.Problem != null) Stop(_policy.Problem);
                        return;
                    }
                    if (!Context()) { Stop("O jogo perdeu foco, mudou de processo ou de tamanho."); return; }
                    if (_policy.Problem != null) { Stop(_policy.Problem); return; }
                    if (!_policy.Pressed)
                    {
                        if (_armed.ElapsedMilliseconds > 30000) { Stop("Ninguém ensinou o giro em 30 segundos."); return; }
                        if (_armed.ElapsedMilliseconds - _lastBeforeAt >= 220)
                        {
                            _before = Grab(out _beforeEndTick);
                            _lastBeforeAt = _armed.ElapsedMilliseconds;
                            _policy.UpdateBefore(_beforeEndTick);
                        }
                    }
                    else if (!_policy.Released)
                    {
                        if (_armed.ElapsedMilliseconds - _policy.PressWallMs > CameraGesturePolicy.MaxGestureMs)
                            Stop("Giro demorou além do limite de 15 segundos.");
                    }
                    else
                    {
                        long after = _armed.ElapsedMilliseconds - _releaseAt;
                        if (_afterEarly == null && after >= 350)
                        { uint tick; _afterEarly = Grab(out tick); _lastAfterAt = _armed.ElapsedMilliseconds; }
                        else if (_afterEarly != null && _after == null && after >= 650 &&
                                 _armed.ElapsedMilliseconds - _lastAfterAt >= 200)
                        { uint tick; _after = Grab(out tick); _lastAfterAt = _armed.ElapsedMilliseconds; }
                        else if (_after != null && _armed.ElapsedMilliseconds - _lastAfterAt >= 100)
                        {
                            Result = new CameraGestureCapture {
                                Before = _before, AfterEarly = _afterEarly, After = _after,
                                Motions = _policy.Motions, DurationMs = _policy.DurationMs,
                                TotalDx = _policy.TotalDx, TotalDy = _policy.TotalDy
                            };
                            Finish();
                        }
                    }
                }
                catch (Exception ex) { Stop(ex.Message); }
            }

            internal void Mouse(CameraRawMousePacket packet, uint tick)
            {
                if (_finished || _policy == null) { Stop("Entrada antes do sinal de início."); return; }
                if (_armed.ElapsedMilliseconds > 65000) { Stop("Captura excedeu o prazo total."); return; }
                if (!Context() || !CursorOnGame()) { Stop("Cursor ou jogo saiu do contexto ensinado."); return; }
                _policy.Mouse(packet, tick);
                if (_policy.Problem != null) { Stop(_policy.Problem); return; }
                if (_policy.Pressed && _policy.PressWallMs < 0) _policy.PressWallMs = _armed.ElapsedMilliseconds;
                if (_policy.Released && _releaseAt == 0) _releaseAt = _armed.ElapsedMilliseconds;
            }

            internal void Keyboard()
            {
                if (_finished) return;
                if (_policy != null) _policy.Keyboard();
                Stop("Teclado usado durante o ensino do giro.");
            }

            internal void ReadError(string why) { Stop("Entrada não pôde ser observada: " + why); }

            private void Stop(string why)
            {
                if (_finished) return;
                Failure = new InvalidOperationException(why);
                Finish();
            }

            private void Finish()
            {
                if (_finished) return;
                _finished = true;
                _timer.Stop();
                ExitThread();
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _timer.Stop();
                    _timer.Dispose();
                    if (_focusHook != IntPtr.Zero) Native.UnhookWinEvent(_focusHook);
                    if (_raw != null) _raw.Close();
                }
                base.Dispose(disposing);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RawHeader { public uint Type, Size; public IntPtr Device, WParam; }
        [StructLayout(LayoutKind.Sequential)]
        private struct RawDevice { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterRawInputDevices(RawDevice[] devices, uint count, uint size);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetRawInputData(IntPtr raw, uint command, IntPtr data, ref uint size, uint headerSize);
        [DllImport("user32.dll")]
        private static extern int GetMessageTime();
        [DllImport("kernel32.dll")]
        private static extern uint GetTickCount();

        private sealed class RawWindow : NativeWindow
        {
            private readonly CaptureSession _session;
            internal RawWindow(CaptureSession session)
            {
                _session = session;
                CreateHandle(new CreateParams { Caption = "MacroTouch-camera-observer", Parent = new IntPtr(-3) });
                var devices = new[] {
                    new RawDevice { Page = 1, Usage = 2, Flags = 0x100, Target = Handle },
                    new RawDevice { Page = 1, Usage = 6, Flags = 0x100, Target = Handle }
                };
                if (!RegisterRawInputDevices(devices, (uint)devices.Length, (uint)Marshal.SizeOf(typeof(RawDevice))))
                { DestroyHandle(); throw new InvalidOperationException("Raw Input não pôde ser ativado."); }
            }

            protected override void WndProc(ref Message message)
            {
                if (message.Msg == 0xFF)
                {
                    try
                    {
                        uint size = 0, header = (uint)Marshal.SizeOf(typeof(RawHeader));
                        if (GetRawInputData(message.LParam, 0x10000003, IntPtr.Zero, ref size, header) != 0 ||
                            size < header + 16 || size > 4096)
                            throw new InvalidOperationException("Tamanho do pacote inválido.");
                        IntPtr buffer = Marshal.AllocHGlobal((int)size);
                        try
                        {
                            uint got = GetRawInputData(message.LParam, 0x10000003, buffer, ref size, header);
                            if (got == uint.MaxValue || got != size) throw new InvalidOperationException("Pacote bruto incompleto.");
                            var data = new byte[got];
                            Marshal.Copy(buffer, data, 0, data.Length);
                            uint type = BitConverter.ToUInt32(data, 0);
                            if (type == 0)
                            {
                                CameraRawMousePacket packet;
                                if (!TryParseMousePacket(data, (int)header, out packet))
                                    throw new InvalidOperationException("Pacote de mouse inválido.");
                                _session.Mouse(packet, unchecked((uint)GetMessageTime()));
                            }
                            else if (type == 1) _session.Keyboard();
                            else throw new InvalidOperationException("Dispositivo não previsto.");
                        }
                        finally { Marshal.FreeHGlobal(buffer); }
                    }
                    catch (Exception ex) { _session.ReadError(ex.Message); }
                }
                base.WndProc(ref message);
            }

            internal void Close()
            {
                var devices = new[] {
                    new RawDevice { Page = 1, Usage = 2, Flags = 1, Target = IntPtr.Zero },
                    new RawDevice { Page = 1, Usage = 6, Flags = 1, Target = IntPtr.Zero }
                };
                RegisterRawInputDevices(devices, (uint)devices.Length, (uint)Marshal.SizeOf(typeof(RawDevice)));
                DestroyHandle();
            }
        }
    }
}
