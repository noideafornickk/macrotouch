using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace MacroTouch
{
    // Where the Android picture is drawn on the Windows desktop, plus the
    // Android resolution behind it. Everything recording needs to turn a
    // mouse position into an Android coordinate, and everything the overlay
    // needs to do the reverse.
    public class RenderSurface
    {
        public int Pid;
        public IntPtr MainHwnd;
        public IntPtr SurfaceHwnd;
        public bool Minimized;

        // Origin and scale of the drawn picture, in screen pixels.
        public double Left;
        public double Top;
        public double Scale;

        public int AndroidW;
        public int AndroidH;

        public Rectangle ScreenRect
        {
            get
            {
                return new Rectangle(
                    (int)Math.Round(Left), (int)Math.Round(Top),
                    (int)Math.Round(AndroidW * Scale), (int)Math.Round(AndroidH * Scale));
            }
        }

        public string ResolutionLabel { get { return AndroidW + "x" + AndroidH; } }

        // The whole virtual desktop, for the real-mouse mode: screen pixels
        // map 1:1, so the overlay and the editor work unchanged.
        public static RenderSurface Desktop()
        {
            var vs = SystemInformation.VirtualScreen;
            return Desktop(vs);
        }

        // A window-relative recording is edited against the exact game
        // rectangle it will use, not against the whole virtual desktop.
        public static RenderSurface Desktop(Rectangle bounds)
        {
            return new RenderSurface
            {
                Pid = 0,
                Left = bounds.Left,
                Top = bounds.Top,
                Scale = 1.0,
                AndroidW = Math.Max(1, bounds.Width),
                AndroidH = Math.Max(1, bounds.Height)
            };
        }
    }

    public static class Emulator
    {
        public const string ProcessName = "HD-Player";
        public const string SurfaceClass = "BlueStacksApp";

        // The emulator's player sits beside its adb; its icon marks the
        // emulator macros in the lists.
        public static string PlayerExePath(Adb adb)
        {
            try
            {
                if (adb == null || string.IsNullOrEmpty(adb.ExePath)) return "";
                return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(adb.ExePath), ProcessName + ".exe");
            }
            catch { return ""; }
        }

        public static Process FindProcess()
        {
            return FindProcess("");
        }

        private static Process FindProcess(string expectedExe)
        {
            var all = Process.GetProcessesByName(ProcessName);
            Process keep = null;
            foreach (var p in all)
            {
                bool eligible = false;
                try
                {
                    var actual = Native.ExePathOfProcess((uint)p.Id);
                    eligible = p.MainWindowHandle != IntPtr.Zero && Adb.IsTrustedBlueStacksPlayer(actual);
                    if (eligible && !string.IsNullOrEmpty(expectedExe))
                        eligible = string.Equals(Path.GetFullPath(actual), Path.GetFullPath(expectedExe),
                                                 StringComparison.OrdinalIgnoreCase);
                }
                catch { eligible = false; }
                if (keep == null && eligible) keep = p;
                else p.Dispose();
            }
            return keep;
        }

        public static bool IsRunning()
        {
            if (PlayersForTests != null) return PlayersForTests().Count > 0;
            var p = FindProcess();
            if (p == null) return false;
            p.Dispose();
            return true;
        }

        // For the tests: the players "running", frontmost first (null in the
        // app). Their windows are the test's own; nothing reaches BlueStacks.
        internal static Func<List<Player>> PlayersForTests = null;

        // A running player: its process, its window and the window's title
        // (BlueStacks names it after the instance: "BlueStacks App Player 1").
        internal sealed class Player
        {
            public int Pid;
            public IntPtr Window;
            public string Title = "";
        }

        // The players of this installation, the one in front first (the
        // order Windows keeps its windows in: the last one used is on top).
        internal static List<Player> Players(string expectedExe)
        {
            if (PlayersForTests != null) return PlayersForTests();
            var found = new List<Player>();
            foreach (var p in Process.GetProcessesByName(ProcessName))
            {
                try
                {
                    var actual = Native.ExePathOfProcess((uint)p.Id);
                    if (p.MainWindowHandle == IntPtr.Zero || !Adb.IsTrustedBlueStacksPlayer(actual)) continue;
                    if (!string.IsNullOrEmpty(expectedExe) &&
                        !string.Equals(Path.GetFullPath(actual), Path.GetFullPath(expectedExe), StringComparison.OrdinalIgnoreCase)) continue;
                    found.Add(new Player { Pid = p.Id, Window = p.MainWindowHandle, Title = Native.TitleOfWindow(p.MainWindowHandle).Trim() });
                }
                catch { }
                finally { p.Dispose(); }
            }
            if (found.Count < 2) return found;
            var z = new Dictionary<IntPtr, int>();
            int rank = 0;
            Native.EnumWindows(delegate(IntPtr h, IntPtr l) { if (!z.ContainsKey(h)) z[h] = rank++; return true; }, IntPtr.Zero);
            found.Sort(delegate(Player a, Player b)
            {
                int ra, rb;
                if (!z.TryGetValue(a.Window, out ra)) ra = int.MaxValue;
                if (!z.TryGetValue(b.Window, out rb)) rb = int.MaxValue;
                return ra.CompareTo(rb);
            });
            UsedLastFirst(found, LastActivePid, delegate(Player p) { return Native.IsIconic(p.Window); });
            return found;
        }

        // The player the person brought to the front last (MainForm hears it
        // from Windows each time the front window changes). A player pinned
        // "always on top" came first in the windows' order even right after
        // the person had gone to the other one, and the run went there.
        internal static volatile int LastActivePid;

        // The front window changed: kept when it is a BlueStacks player.
        internal static void NoteForeground(IntPtr window)
        {
            try
            {
                if (window == IntPtr.Zero) return;
                uint pid = Native.ProcessIdOfWindow(window);
                var exe = Native.ExePathOfProcess(pid);
                if (!string.IsNullOrEmpty(exe) &&
                    string.Equals(Path.GetFileNameWithoutExtension(exe), ProcessName, StringComparison.OrdinalIgnoreCase))
                    LastActivePid = (int)pid;
            }
            catch { }
        }

        // The one used last goes first, unless it is minimised (put away:
        // the next one in the windows' order is the one in front).
        internal static void UsedLastFirst(List<Player> players, int lastPid, Func<Player, bool> minimized)
        {
            if (players == null || lastPid <= 0) return;
            int at = players.FindIndex(delegate(Player p) { return p.Pid == lastPid; });
            if (at <= 0) return;
            var used = players[at];
            if (minimized != null && minimized(used)) return;
            players.RemoveAt(at);
            players.Insert(0, used);
        }

        // Which instance the next run or recording goes to, window and ADB
        // alike. One open: that one, as always. Several: the one in front,
        // paired with its ADB port through the name its window carries
        // (bluestacks.conf's display_name). A name that matches no instance,
        // or more than one, cannot be told apart: refused (ProblemMany).
        // Returns the title of the one chosen when several are open, else
        // null; `port` and `pid`: what was aimed at.
        internal static string Aim(Adb adb)
        {
            int port, pid;
            return Aim(adb, out port, out pid);
        }

        internal static string Aim(Adb adb, out int port, out int pid)
        {
            port = 0; pid = 0;
            if (adb == null) return null;
            var players = Players(PlayerExePath(adb));
            var instances = players.Count > 0 ? Adb.ReadInstances(adb.ExePath) : new List<Adb.Instance>();
            return AimFrom(adb, players, instances, out port, out pid);
        }

        internal static string AimFrom(Adb adb, IList<Player> players, IList<Adb.Instance> instances, out int port, out int pid)
        {
            port = 0; pid = 0;
            if (adb == null) return null;
            if (players == null || players.Count == 0) { adb.AimAt(0, 0); return null; }
            var front = players[0];
            pid = front.Pid;
            if (players.Count == 1)
            {
                // One window, more than one instance set up: its own device, by
                // its name, as with several open. Another instance's Android can
                // still be listed with its window put away, and "the only one"
                // then kept that one's device. Not told apart, or a single
                // instance: the only one, as always.
                int own = instances != null && instances.Count > 1 ? PortFor(front.Title, instances) : -1;
                port = own > 0 ? own : 0;
                adb.AimAt(port, pid);
                return null;
            }
            port = PortFor(front.Title, instances);
            adb.AimAt(port, pid);
            return front.Title;
        }

        // The ADB port of the instance whose window has this title; -1 when
        // none or several have it.
        internal static int PortFor(string title, IList<Adb.Instance> instances)
        {
            int port = -1, matches = 0;
            if (string.IsNullOrEmpty(title) || instances == null) return -1;
            foreach (var it in instances)
            {
                if (!string.Equals(it.Display, title.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                matches++;
                port = it.Port;
            }
            return matches == 1 && port > 0 ? port : -1;
        }

        // Null when BlueStacks is not running or the Android size cannot be
        // read. Minimized windows report a bogus rectangle, so that state is
        // flagged rather than silently producing garbage coordinates. Asks
        // ADB for the size: never on the window's thread (it can wait for
        // command timeouts); there, Locate with a size already read.
        public static RenderSurface Locate(Adb adb)
        {
            return Locate(adb, delegate(out int w, out int h, out int pid)
            {
                w = 0; h = 0; pid = 0;
                return adb != null && adb.TryGetScreenSizeOf(out w, out h, out pid);
            }, 0);
        }

        // The same, with the Android size known (read off the window's
        // thread): only Windows is asked, which answers at once.
        public static RenderSurface Locate(Adb adb, int androidW, int androidH)
        {
            return Locate(adb, androidW, androidH, 0);
        }

        // With the size read for the player `sizePid`: that player's window,
        // not the one aimed at now (a check may have aimed elsewhere since the
        // size was read, and one instance's window got another's size).
        public static RenderSurface Locate(Adb adb, int androidW, int androidH, int sizePid)
        {
            return Locate(adb, delegate(out int w, out int h, out int pid)
            {
                w = androidW; h = androidH; pid = sizePid;
                return w > 0 && h > 0;
            }, sizePid);
        }

        // The size, and the player it was read for (0: not known).
        private delegate bool SizeReader(out int w, out int h, out int pid);

        // Among the players open, the instance the ADB commands go to: the one
        // aimed at, or, with none aimed at (a single one open), the first. It
        // took any one of them (the first the process list gave), whatever the
        // device used was. Null: none.
        internal static Player Pick(IList<Player> players, int aimed)
        {
            if (players == null) return null;
            foreach (var p in players)
                if (aimed <= 0 || p.Pid == aimed) return p;
            return null;
        }

        private static bool FindPlayer(Adb adb, int forPid, out int pid, out IntPtr window)
        {
            var chosen = Pick(Players(PlayerExePath(adb)), forPid > 0 ? forPid : adb != null ? adb.AimPid : 0);
            pid = chosen != null ? chosen.Pid : 0;
            window = chosen != null ? chosen.Window : IntPtr.Zero;
            return chosen != null;
        }

        private static RenderSurface Locate(Adb adb, SizeReader size, int forPid)
        {
            int pid;
            IntPtr window;
            if (!FindPlayer(adb, forPid, out pid, out window)) return null;

            var s = new RenderSurface();
            s.Pid = pid;
            s.MainHwnd = window;
            s.Minimized = Native.IsIconic(s.MainHwnd);

            s.SurfaceHwnd = Native.FindDescendant(s.MainHwnd, SurfaceClass);
            if (s.SurfaceHwnd == IntPtr.Zero) s.SurfaceHwnd = s.MainHwnd;

            // A minimised window has no real rectangle to map, but it is
            // still found: callers say "restore the window" (every one of
            // them checks Minimized) instead of "BlueStacks not found".
            if (s.Minimized) return s;

            Native.RECT r;
            if (!Native.GetWindowRect(s.SurfaceHwnd, out r)) return null;

            int w, h, sizePid;
            if (adb == null || !size(out w, out h, out sizePid)) return null;
            // Read for another player (aimed elsewhere in between): not this window's size.
            if (sizePid > 0 && sizePid != s.Pid) return null;
            s.AndroidW = w;
            s.AndroidH = h;

            var cw = r.Right - r.Left;
            var ch = r.Bottom - r.Top;
            if (cw <= 0 || ch <= 0 || w <= 0 || h <= 0) return null;

            // The emulator keeps the Android aspect ratio and centres the
            // picture, so derive the drawn rectangle instead of assuming
            // it fills the window.
            s.Scale = Math.Min((double)cw / w, (double)ch / h);
            s.Left = r.Left + (cw - w * s.Scale) / 2.0;
            s.Top = r.Top + (ch - h * s.Scale) / 2.0;
            return s;
        }

        public static bool ToAndroid(RenderSurface s, int px, int py, out int ax, out int ay)
        {
            ax = (int)Math.Round((px - s.Left) / s.Scale);
            ay = (int)Math.Round((py - s.Top) / s.Scale);
            return ax >= 0 && ay >= 0 && ax < s.AndroidW && ay < s.AndroidH;
        }

        public static Point ToScreen(RenderSurface s, int ax, int ay)
        {
            return new Point(
                (int)Math.Round(s.Left + ax * s.Scale),
                (int)Math.Round(s.Top + ay * s.Scale));
        }

        // True when the window under the point belongs to the emulator, which
        // also rejects clicks landing on this app's own windows sitting on top.
        public static bool IsPointOverEmulator(RenderSurface s, Native.POINT pt)
        {
            var h = Native.WindowFromPoint(pt);
            if (h == IntPtr.Zero) return false;
            return Native.ProcessIdOfWindow(h) == (uint)s.Pid;
        }
    }
}
