using System;
using System.Runtime.InteropServices;
using System.Text;

namespace MacroTouch
{
    // Win32 surface used by the app. Kept in one place so the rest of the
    // code reads as plain C#.
    public static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        public const int WH_MOUSE_LL = 14;
        public const int WM_MOUSEMOVE = 0x0200;
        public const int WM_LBUTTONDOWN = 0x0201;
        public const int WM_LBUTTONUP = 0x0202;
        public const int WM_HOTKEY = 0x0312;
        // Sent to an app's windows when the foreground passes to another
        // program (wParam 0) or back to this one (wParam 1); not when it moves
        // between the app's own windows (a question, a file dialog).
        public const int WM_ACTIVATEAPP = 0x001C;
        public const int WM_NCLBUTTONDOWN = 0x00A1;
        public const int HT_CAPTION = 0x0002;

        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_COMPOSITED = 0x02000000;

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
        public const int WS_EX_NOACTIVATE = 0x08000000;

        // Restoring a maximized window before resizing it: a maximized window
        // ignores a new size and snaps back to the whole work area.
        public const int SW_RESTORE = 9;

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool IsZoomed(IntPtr hWnd);

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;
        public const uint MOD_NOREPEAT = 0x4000;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT p);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);
        public const uint RDW_VALIDATE = 0x0008;
        public const uint RDW_ALLCHILDREN = 0x0080;

        // GetWindowRect includes the non-client frame. Desktop macros must be
        // tied to the drawable client area instead: title bars and invisible
        // resize borders vary between Windows 10/11 and with display scaling.
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        // False while a modal box or dialog owned by the window is up.
        [DllImport("user32.dll")]
        public static extern bool IsWindowEnabled(IntPtr hWnd);

        // A window's picture as the compositor has it (Windows 8.1 and later
        // with PW_RENDERFULLCONTENT), also for windows the screen capture misses.
        public const uint PW_RENDERFULLCONTENT = 2;
        [DllImport("user32.dll")]
        public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);

        // Leaves a window out of every screen capture, this app's own included
        // (Windows 10 2004 and later): the bars and outlines drawn over a game
        // must never become part of the picture the app compares.
        public const uint WDA_NONE = 0x0, WDA_EXCLUDEFROMCAPTURE = 0x11;
        [DllImport("user32.dll")]
        private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);
        [DllImport("user32.dll")]
        public static extern bool GetWindowDisplayAffinity(IntPtr hWnd, out uint dwAffinity);

        public static bool TryExcludeFromCapture(IntPtr hwnd) { return TrySetExcludedFromCapture(hwnd, true); }

        // Only for the process's own top-level windows; false on a Windows
        // without it (before 10 2004) or when Windows refuses.
        public static bool TrySetExcludedFromCapture(IntPtr hwnd, bool exclude)
        {
            if (hwnd == IntPtr.Zero) return false;
            try { return SetWindowDisplayAffinity(hwnd, exclude ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE); }
            catch (EntryPointNotFoundException) { return false; }
        }

        // 3.2, the rehearsal: a bar that a click never takes the game's place
        // in front, and outlines drawn with real transparency over the game.
        public const int WM_MOUSEACTIVATE = 0x0021, MA_NOACTIVATE = 3;
        public const int WS_EX_TOPMOST = 0x00000008;

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        // Waits for the compositor's next frame: a window just hidden is then
        // gone from what a screen capture reads.
        [DllImport("dwmapi.dll")]
        private static extern int DwmFlush();

        public static void TryDwmFlush()
        {
            try { DwmFlush(); } catch { }
        }

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        // SendInput: the real mouse, for the desktop mode.
        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public MOUSEINPUT mi;
        }

        public const uint INPUT_MOUSE = 0;
        public const uint MOUSEEVENTF_MOVE = 0x0001;
        public const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        public const uint MOUSEEVENTF_LEFTUP = 0x0004;
        public const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        public const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        public const uint MOUSEEVENTF_VIRTUALDESK = 0x4000;
        public const uint MOUSEEVENTF_ABSOLUTE = 0x8000;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        // SendInput for keys (3.4). The union must be as large as its largest
        // member (the mouse's) at the alignment of the process, 32 or 64 bits,
        // or Windows refuses the whole call: hence mouse and keyboard overlaid.
        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYINPUT
        {
            public uint type;
            public InputUnion u;
        }

        public const uint INPUT_KEYBOARD = 1;
        public const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        public const uint KEYEVENTF_KEYUP = 0x0002;
        public const uint KEYEVENTF_SCANCODE = 0x0008;

        [DllImport("user32.dll", SetLastError = true, EntryPoint = "SendInput")]
        public static extern uint SendKeyInput(uint nInputs, KEYINPUT[] pInputs, int cbSize);

        // The low-level keyboard hook (recording keys, 3.4).
        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        public const int WH_KEYBOARD_LL = 13;
        public const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
        public const int WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205;
        public const uint LLKHF_EXTENDED = 0x01, LLKHF_INJECTED = 0x10;
        public const uint LLMHF_INJECTED = 0x01;

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        // Keeps the computer awake while a macro runs (3.4); the screen may
        // still turn off.
        public const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 0x00000001;
        [DllImport("kernel32.dll")]
        public static extern uint SetThreadExecutionState(uint flags);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        // Told each time another window comes to the front (out of context:
        // through this thread's message loop).
        public delegate void WinEventProc(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
        public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        public const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        public const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

        [DllImport("user32.dll")]
        public static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);

        [DllImport("user32.dll")]
        public static extern bool UnhookWinEvent(IntPtr hook);

        // A window that stopped answering its messages (Windows' "Não está
        // respondendo", after 5 s): asking it to paint (PrintWindow) waits for it.
        [DllImport("user32.dll")]
        public static extern bool IsHungAppWindow(IntPtr hWnd);

        [DllImport("user32.dll", EntryPoint = "GetDpiForWindow")]
        private static extern uint GetDpiForWindowNative(IntPtr hWnd);

        // The DPI Windows has for this window (the screen it is on); 0 when
        // this Windows cannot say (before 10 1607).
        public static int DpiForWindow(IntPtr hWnd)
        {
            try { return (int)GetDpiForWindowNative(hWnd); }
            catch (EntryPointNotFoundException) { return 0; }
        }

        public const int WM_DPICHANGED = 0x02E0;

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromRect(ref RECT rect, uint flags);
        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

        // The DPI of the screen a rectangle is on (the nearest one); 96 when
        // this Windows cannot say (before 8.1).
        public static int DpiForRect(System.Drawing.Rectangle r)
        {
            try
            {
                var rect = new RECT { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };
                var monitor = MonitorFromRect(ref rect, 2 /* MONITOR_DEFAULTTONEAREST */);
                uint x, y;
                if (monitor != IntPtr.Zero && GetDpiForMonitor(monitor, 0 /* MDT_EFFECTIVE_DPI */, out x, out y) == 0 && x > 0) return (int)x;
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            return 96;
        }


        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWA_BORDER_COLOR = 34;
        public const int DWMWCP_DONOTROUND = 1;
        public const int DWMWCP_ROUND = 2;
        public const int DWMWCP_ROUNDSMALL = 3;
        public const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);
        public const int CS_DROPSHADOW = 0x00020000;
        public const int WS_MINIMIZEBOX = 0x00020000;
        public const int WS_SYSMENU = 0x00080000;

        // Windows 11 rounds borderless windows on request; older Windows
        // ignores the call, which is fine.
        public static void TryRoundCorners(IntPtr hwnd)
        {
            TrySetCorners(hwnd, DWMWCP_ROUND);
        }

        public static bool TrySetCorners(IntPtr hwnd, int preference)
        {
            return TrySetDwm(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, preference);
        }

        // The 1 px border Windows 11 draws around a window, in `color`
        // (Color.Empty: none). Its own grey drew over the app's border.
        public static bool TrySetBorderColor(IntPtr hwnd, System.Drawing.Color color)
        {
            return TrySetDwm(hwnd, DWMWA_BORDER_COLOR, color.IsEmpty ? DWMWA_COLOR_NONE : color.R | (color.G << 8) | (color.B << 16));
        }

        // For the tests: stands in for DWM (this PC is Windows 10, where these
        // attributes are refused). Null in the app.
        internal static Func<IntPtr, int, int, bool> DwmSetForTests = null;

        private static bool TrySetDwm(IntPtr hwnd, int attribute, int value)
        {
            if (DwmSetForTests != null) return DwmSetForTests(hwnd, attribute, value);
            try
            {
                int v = value;
                return DwmSetWindowAttribute(hwnd, attribute, ref v, sizeof(int)) == 0;
            }
            catch { return false; }
        }

        // The text field is UTF-16, as the W structure has it: marshalled as
        // ANSI the structure went at 156 bytes instead of 284.
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OSVERSIONINFOEX
        {
            public int dwOSVersionInfoSize, dwMajorVersion, dwMinorVersion, dwBuildNumber, dwPlatformId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szCSDVersion;
            public ushort wServicePackMajor, wServicePackMinor, wSuiteMask;
            public byte wProductType, wReserved;
        }

        [DllImport("ntdll.dll", CharSet = CharSet.Unicode)]
        private static extern int RtlGetVersion(ref OSVERSIONINFOEX info);

        // The build as RtlGetVersion gives it; false when it refused.
        internal static bool TryRtlBuild(out int build)
        {
            build = 0;
            try
            {
                var info = new OSVERSIONINFOEX { dwOSVersionInfoSize = Marshal.SizeOf(typeof(OSVERSIONINFOEX)) };
                if (RtlGetVersion(ref info) != 0) return false;
                build = info.dwBuildNumber;
                return true;
            }
            catch { return false; }
        }

        // The real build, whatever the manifest says (Environment.OSVersion
        // answers 6.2 to a program that does not declare Windows 10).
        public static int WindowsBuild
        {
            get
            {
                int build;
                return TryRtlBuild(out build) ? build : Environment.OSVersion.Version.Build;
            }
        }

        // For the tests: stands in for the Windows version (null in the app).
        internal static Func<bool> Windows11ForTests = null;
        private static readonly bool Build11 = WindowsBuild >= 22000;
        public static bool IsWindows11 { get { return Windows11ForTests != null ? Windows11ForTests() : Build11; } }

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);

        public const int DWMWA_CLOAK = 13;
        public const int DWMWA_CLOAKED = 14;

        // Takes a window out of view while it stays shown as far as Windows
        // is concerned: it keeps its picture, the mouse goes through it to
        // whatever is below, and it comes back instantly. False where the
        // system cannot do it (Windows 7); the caller then hides the window.
        public static bool TrySetCloaked(IntPtr hwnd, bool cloaked)
        {
            try
            {
                int v = cloaked ? 1 : 0;
                return DwmSetWindowAttribute(hwnd, DWMWA_CLOAK, ref v, sizeof(int)) == 0;
            }
            catch { return false; }
        }

        public static bool IsCloaked(IntPtr hwnd)
        {
            try
            {
                int v;
                return DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out v, sizeof(int)) == 0 && v != 0;
            }
            catch { return false; }
        }

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hwnd, int index, IntPtr value);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr hwnd, int index, int value);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);

        private const int GWLP_HWNDPARENT = -8;
        public const uint GW_OWNER = 4;

        // Which window owns `window`: an owned window stays above its owner,
        // and a cloaked owner takes the windows it owns into hiding with it.
        public static void SetOwnerWindow(IntPtr window, IntPtr owner)
        {
            if (IntPtr.Size == 8) SetWindowLongPtr64(window, GWLP_HWNDPARENT, owner);
            else SetWindowLong32(window, GWLP_HWNDPARENT, owner.ToInt32());
        }


        // EnumChildWindows walks the whole descendant tree; the emulator's
        // render surface sits one level below the main window, where
        // FindWindowEx (direct children only) never sees it.
        public static IntPtr FindDescendant(IntPtr root, string className)
        {
            IntPtr found = IntPtr.Zero;
            EnumWindowsProc cb = delegate(IntPtr h, IntPtr l)
            {
                var sb = new StringBuilder(256);
                GetClassName(h, sb, sb.Capacity);
                if (sb.ToString() == className) { found = h; return false; }
                return true;
            };
            EnumChildWindows(root, cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return found;
        }

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);
        public const uint GA_ROOT = 2;

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder exe, ref int size);
        [DllImport("kernel32.dll")]
        public static extern bool CloseHandle(IntPtr h);
        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        // Full path of a process's executable. The limited-information query
        // works even on games that block the usual module listing.
        [DllImport("iphlpapi.dll", SetLastError = true)]
        private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sorted, int family,
                                                       int tableClass, uint reserved);

        private const int AF_INET = 2;
        private const int TCP_TABLE_OWNER_PID_LISTENER = 3;

        // The process listening on an IPv4 TCP port of this machine. False
        // when nobody listens there or the table cannot be read.
        public static bool TryTcpListenerPid(int port, out uint pid)
        {
            pid = 0;
            int size = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_LISTENER, 0);
            for (int attempt = 0; attempt < 3 && size > 0; attempt++)
            {
                IntPtr buffer = Marshal.AllocHGlobal(size);
                try
                {
                    uint result = GetExtendedTcpTable(buffer, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_LISTENER, 0);
                    if (result == 122) continue;   // ERROR_INSUFFICIENT_BUFFER: the table grew, size is updated
                    if (result != 0) return false;
                    int rows = Marshal.ReadInt32(buffer);
                    // MIB_TCPROW_OWNER_PID: state, local address, local port,
                    // remote address, remote port, owning pid (six DWORDs).
                    for (int i = 0; i < rows; i++)
                    {
                        IntPtr row = IntPtr.Add(buffer, 4 + i * 24);
                        int raw = Marshal.ReadInt32(row, 8);
                        int local = ((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF);   // network byte order
                        if (local != port) continue;
                        pid = (uint)Marshal.ReadInt32(row, 20);
                        return true;
                    }
                    return false;
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
            return false;
        }

        public static string ExePathOfProcess(uint pid)
        {
            var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return "";
            try
            {
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : "";
            }
            finally { CloseHandle(h); }
        }

        public static string TitleOfWindow(IntPtr hWnd)
        {
            var sb = new StringBuilder(256);
            GetWindowText(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }

        public static uint ProcessIdOfWindow(IntPtr hWnd)
        {
            uint pid;
            GetWindowThreadProcessId(hWnd, out pid);
            return pid;
        }

        // Lets a borderless window be dragged by any of its surface.
        // For the tests: told of a drag instead of it (the real one waits
        // for the mouse button to come up).
        internal static Action<IntPtr> WindowDragForTests = null;

        public static void BeginWindowDrag(IntPtr hWnd)
        {
            if (WindowDragForTests != null) { WindowDragForTests(hWnd); return; }
            ReleaseCapture();
            SendMessage(hWnd, WM_NCLBUTTONDOWN, (IntPtr)HT_CAPTION, IntPtr.Zero);
        }
    }
}
