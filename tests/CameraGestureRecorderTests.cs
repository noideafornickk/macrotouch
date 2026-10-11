using System;
using System.Drawing;

namespace MacroTouch.Tests
{
    // Pure policy/parser checks only. No raw-input registration, screenshot,
    // Windows hook, Roblox interaction, or mouse injection occurs here.
    public static class CameraGestureRecorderTests
    {
        private static int _checks;

        public static int Main()
        {
            try
            {
                RunChecks();
                Console.WriteLine("PASS: camera gesture recorder " + _checks + " checks (offline)");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        public static void RunChecks()
        {
            Parser();
            CompleteGesture();
            InputRefusals();
            TimingAndBounds();
            ContextBoundaries();
            PublicBoundary();
        }

        private static void Check(bool condition, string why)
        {
            _checks++;
            if (!condition) throw new Exception(why);
        }

        private static CameraRawMousePacket P(int dx, int dy, ushort buttons, ushort flags = 0,
                                               short wheel = 0, int device = 7)
        {
            return new CameraRawMousePacket {
                Device = new IntPtr(device), Dx = dx, Dy = dy, Buttons = buttons, Flags = flags, Wheel = wheel
            };
        }

        private static CameraGesturePolicy Start(uint before = 1000, uint ready = 1050)
        { return new CameraGesturePolicy(before, ready); }

        private static void Fill(CameraGesturePolicy p, uint down = 1100)
        {
            p.Mouse(P(0, 0, 4), down);
            for (int i = 1; i <= 6; i++) p.Mouse(P(10, 2, 0), down + (uint)(i * 50));
        }

        private static void Parser()
        {
            foreach (int header in new[] { 16, 24 })
            {
                var data = new byte[header + 24];
                Array.Copy(BitConverter.GetBytes((uint)data.Length), 0, data, 4, 4);
                Array.Copy(BitConverter.GetBytes(header == 16 ? 7 : 9), 0, data, 8, 4);
                Array.Copy(BitConverter.GetBytes((ushort)4), 0, data, header + 4, 2);
                Array.Copy(BitConverter.GetBytes(-13), 0, data, header + 12, 4);
                Array.Copy(BitConverter.GetBytes(17), 0, data, header + 16, 4);
                CameraRawMousePacket packet;
                Check(CameraGestureRecorder.TryParseMousePacket(data, header, out packet) &&
                      packet.Device == new IntPtr(header == 16 ? 7 : 9) &&
                      packet.Buttons == 4 && packet.Dx == -13 && packet.Dy == 17,
                      "valid x86/x64 RAWMOUSE rejected");
                data[0] = 1;
                Check(!CameraGestureRecorder.TryParseMousePacket(data, header, out packet), "keyboard packet accepted as mouse");
                data[0] = 0;
                data[4]--;
                Check(!CameraGestureRecorder.TryParseMousePacket(data, header, out packet), "declared size mismatch accepted");
                data[4]++;
                Check(!CameraGestureRecorder.TryParseMousePacket(new byte[header + 23], header, out packet),
                      "truncated packet accepted");
            }
            CameraRawMousePacket unused;
            Check(!CameraGestureRecorder.TryParseMousePacket(new byte[48], 20, out unused),
                  "unknown header size accepted");
        }

        private static void CompleteGesture()
        {
            var p = Start();
            p.Mouse(P(1, 0, 0), 1070); // idle cursor movement is not a gesture
            Fill(p);
            p.Mouse(P(0, 0, 8), 1450);
            Check(p.Complete && p.Problem == null && p.DurationMs == 350 &&
                  p.TotalDx == 60 && p.TotalDy == 12 && p.Motions.Count == 6,
                  "one complete taught giro not accepted");
            Check(p.Motions[0].AtMs == 50 && p.Motions[5].AtMs == 300,
                  "relative motion time was not paired with right-down");
            p.Mouse(P(4, 1, 0), 1500);
            Check(p.Complete && p.Motions.Count == 6 && p.TotalDx == 60,
                  "post-release idle motion entered route");
        }

        private static void InputRefusals()
        {
            var p = Start(); p.Mouse(P(0, 0, 8), 1100);
            Check(p.Problem == "up-without-down" && !p.Complete, "unpaired right-up accepted");
            p = Start(); Fill(p); p.Mouse(P(0, 0, 4), 1450);
            Check(p.Problem == "second-gesture", "second right-down accepted");
            p = Start(); Fill(p); p.Keyboard();
            Check(p.Problem == "keyboard-input" && !p.Complete, "keyboard during held gesture accepted");
            p = Start(); Fill(p); p.Mouse(P(0, 0, 1), 1450);
            Check(p.Problem == "other-button-or-wheel", "left click during gesture accepted");
            p = Start(); Fill(p); p.Mouse(P(0, 0, 0x400), 1450);
            Check(p.Problem == "other-button-or-wheel", "wheel during gesture accepted");
            p = Start(); Fill(p); p.Mouse(P(0, 0, 0, 0, 120), 1450);
            Check(p.Problem == "other-button-or-wheel", "wheel data without flag accepted");
            p = Start(); Fill(p); p.Mouse(P(0, 0, 0, 1), 1450);
            Check(p.Problem == "absolute-or-unsupported-motion", "absolute movement accepted");
            p = Start(); Fill(p); p.Mouse(P(0, 0, 0, 0, 0, 8), 1450);
            Check(p.Problem == "different-mouse-device", "second mouse mixed into gesture");
            p = Start(); p.Mouse(P(0, 0, 12), 1100);
            Check(p.Problem == "simultaneous-down-up", "simultaneous RMB edges accepted");
            p = Start(); Fill(p); p.Mouse(P(0, 0, 8), 1450); p.Mouse(P(0, 0, 8), 1500);
            Check(p.Problem == "second-gesture" && !p.Complete, "second right-up accepted after completion");
            p = Start(); Fill(p); p.Mouse(P(0, 0, 8), 1450); p.Keyboard();
            Check(p.Problem == "keyboard-input" && !p.Complete, "keyboard during settling accepted");
        }

        private static void TimingAndBounds()
        {
            var p = Start(); p.Mouse(P(0, 0, 4), 1049);
            Check(p.Problem == "input-before-signal-or-reversed-time", "pre-cue right-down accepted");
            p = Start(); p.Mouse(P(0, 0, 4), 1501);
            Check(p.Problem == "stale-before-picture", "stale initial photo accepted");
            p = Start(); p.Mouse(P(0, 0, 4), 1100); p.Mouse(P(0, 0, 0), 1099);
            Check(p.Problem == "input-before-signal-or-reversed-time", "reversed mouse time accepted");
            p = Start(); p.Mouse(P(0, 0, 4), 1100); p.Mouse(P(41, 0, 0), 1101);
            Check(p.Problem == "movement-limit", "oversized packet accepted");
            p = Start(); p.Mouse(P(0, 0, 4), 1100); p.Mouse(P(1, 0, 0), 16101);
            Check(p.Problem == "gesture-time-limit", "unbounded gesture accepted");
            p = Start(); p.Mouse(P(0, 0, 4), 1100); p.Mouse(P(0, 0, 8), 1200);
            Check(p.Problem == "gesture-too-small-or-fast", "empty/short gesture accepted");
            p = Start(); p.UpdateBefore(1200); p.Mouse(P(0, 0, 4), 1600);
            Check(p.Pressed && p.Problem == null, "refreshed photo not used");
            p = Start(); p.UpdateBefore(999);
            Check(p.Problem == "before-picture-out-of-order", "older photo replaced fresh photo");
            p = new CameraGesturePolicy(uint.MaxValue - 60, uint.MaxValue - 30);
            p.Mouse(P(0, 0, 4), 20); for (int i = 1; i <= 6; i++) p.Mouse(P(10, 0, 0), (uint)(20 + i * 50));
            p.Mouse(P(0, 0, 8), 370);
            Check(p.Complete && p.DurationMs == 350, "GetMessageTime wrap made valid gesture invalid");
            p = Start(); Fill(p);
            Check(!p.Complete, "held RMB without release accepted");
        }

        private static void PublicBoundary()
        {
            bool refused = false;
            try { CameraGestureRecorder.CaptureAsync(new CameraGestureRequest()); }
            catch (ArgumentException) { refused = true; }
            Check(refused, "capture started without window/PID/ready signal");
            refused = false;
            try { CameraGestureRecorder.CaptureAsync(new CameraGestureRequest {
                Window = new IntPtr(1), ProcessId = 1, ExpectedClientBounds = new Rectangle(0, 0, 300, 700),
                ReadySignal = delegate { }
            }); }
            catch (ArgumentException) { refused = true; }
            Check(refused, "capture started with unsupported tiny client");
        }

        private static void ContextBoundaries()
        {
            var game = new IntPtr(11);
            var client = new Rectangle(0, 23, 1366, 705);
            Check(CameraGestureRecorder.SameContext(game, 100, client, game, 100, client, true, false, false),
                  "unchanged game context refused");
            Check(!CameraGestureRecorder.SameContext(game, 100, client, new IntPtr(12), 100, client, true, false, false),
                  "focus loss accepted");
            Check(!CameraGestureRecorder.SameContext(game, 100, client, game, 101, client, true, false, false),
                  "PID change accepted");
            Check(!CameraGestureRecorder.SameContext(game, 100, client, game, 100,
                new Rectangle(1, 23, 1366, 705), true, false, false), "window move accepted");
            Check(!CameraGestureRecorder.SameContext(game, 100, client, game, 100,
                new Rectangle(0, 23, 1367, 705), true, false, false), "client resize accepted");
            Check(!CameraGestureRecorder.SameContext(game, 100, client, game, 100, client, false, false, false),
                  "hidden game accepted");
            Check(!CameraGestureRecorder.SameContext(game, 100, client, game, 100, client, true, true, false),
                  "minimized game accepted");
            Check(!CameraGestureRecorder.SameContext(game, 100, client, game, 100, client, true, false, true),
                  "hung game accepted");
        }
    }
}
