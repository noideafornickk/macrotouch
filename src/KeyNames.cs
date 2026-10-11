using System;
using System.Runtime.InteropServices;
using System.Text;

namespace MacroTouch
{
    // Keys in macros (3.4): the name a person reads, the scan code a game
    // reads (Windows) and the key code Android reads (the emulator).
    //
    // A key is kept as its virtual-key code plus its scan code, with 0x100
    // added for the extended keys (arrows, the right Ctrl and Alt, the keys
    // above the arrows): the same pair the low-level keyboard hook reports.
    public static class KeyNames
    {
        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint code, uint mapType);
        [DllImport("user32.dll")]
        private static extern uint MapVirtualKeyEx(uint code, uint mapType, IntPtr layout);
        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint threadId);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetKeyNameText(int lParam, StringBuilder name, int size);

        private const uint MAPVK_VK_TO_CHAR = 2, MAPVK_VK_TO_VSC_EX = 4;

        public const int VK_BACK = 0x08, VK_TAB = 0x09, VK_RETURN = 0x0D, VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12,
            VK_PAUSE = 0x13, VK_CAPITAL = 0x14, VK_ESCAPE = 0x1B, VK_SPACE = 0x20, VK_PRIOR = 0x21, VK_NEXT = 0x22,
            VK_END = 0x23, VK_HOME = 0x24, VK_LEFT = 0x25, VK_UP = 0x26, VK_RIGHT = 0x27, VK_DOWN = 0x28,
            VK_SNAPSHOT = 0x2C, VK_INSERT = 0x2D, VK_DELETE = 0x2E, VK_LWIN = 0x5B, VK_RWIN = 0x5C, VK_APPS = 0x5D,
            VK_NUMPAD0 = 0x60, VK_MULTIPLY = 0x6A, VK_ADD = 0x6B, VK_SEPARATOR = 0x6C, VK_SUBTRACT = 0x6D,
            VK_DECIMAL = 0x6E, VK_DIVIDE = 0x6F, VK_F1 = 0x70, VK_F4 = 0x73, VK_F24 = 0x87, VK_NUMLOCK = 0x90, VK_SCROLL = 0x91,
            VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3, VK_LMENU = 0xA4, VK_RMENU = 0xA5;

        public static bool IsShift(int vk) { return vk == VK_SHIFT || vk == VK_LSHIFT || vk == VK_RSHIFT; }
        public static bool IsControl(int vk) { return vk == VK_CONTROL || vk == VK_LCONTROL || vk == VK_RCONTROL; }
        public static bool IsAlt(int vk) { return vk == VK_MENU || vk == VK_LMENU || vk == VK_RMENU; }
        public static bool IsWindows(int vk) { return vk == VK_LWIN || vk == VK_RWIN; }
        public static bool IsModifier(int vk) { return IsShift(vk) || IsControl(vk) || IsAlt(vk) || IsWindows(vk); }

        internal static Func<int, IntPtr, int> ScanVkForTests = null;

        public static bool SamePhysicalKey(Step a, Step b)
        {
            if (a == null || b == null || !a.IsKey || !b.IsKey) return false;
            bool specialA = a.KeyVk == VK_PAUSE || a.KeyVk == VK_SNAPSHOT;
            bool specialB = b.KeyVk == VK_PAUSE || b.KeyVk == VK_SNAPSHOT;
            if (specialA || specialB)
            {
                int av = EffectiveVk(a, IntPtr.Zero, false), bv = EffectiveVk(b, IntPtr.Zero, false);
                return av != 0 && av == bv;
            }
            int left = a.KeyScan != 0 ? a.KeyScan : ScanOf(a.KeyVk);
            int right = b.KeyScan != 0 ? b.KeyScan : ScanOf(b.KeyVk);
            return left != 0 && right != 0 ? left == right : a.KeyVk == b.KeyVk && a.KeyScan == b.KeyScan;
        }

        // Resolve the identity used by the backend, not the untrusted label/VK
        // in a file. The target's layout matters for scan-code Windows input.
        // Pause/PrintScreen are sent by VK on Windows; Android uses its scan
        // conversion except for Pause. Unknown scans are refused, not guessed.
        public static int EffectiveVk(Step key, IntPtr target, bool android)
        {
            if (key == null || !key.IsKey) return 0;
            if (key.KeyVk == VK_PAUSE || (!android &&
                (key.KeyVk == VK_SNAPSHOT || (key.KeyScan & 0xFF) == 0))) return key.KeyVk;
            if (android && LinuxCode(key.KeyVk, key.KeyScan) <= 0) return 0;
            var stand = ScanVkForTests;
            if (stand != null) return stand(key.KeyScan, target);
            try
            {
                uint pid;
                uint thread = target == IntPtr.Zero ? 0 : Native.GetWindowThreadProcessId(target, out pid);
                uint scan = (uint)(key.KeyScan & 0xFF) | ((key.KeyScan & 0x100) != 0 ? 0xE000u : 0u);
                return (int)MapVirtualKeyEx(scan, 3 /* MAPVK_VSC_TO_VK_EX */, GetKeyboardLayout(thread));
            }
            catch { return 0; }
        }

        // "W", "W e D", "W, D e Espaço".
        public static string JoinWithE(System.Collections.Generic.IList<string> items)
        {
            if (items == null || items.Count == 0) return "";
            if (items.Count == 1) return items[0];
            var head = new System.Collections.Generic.List<string>(items);
            string last = head[head.Count - 1];
            head.RemoveAt(head.Count - 1);
            return string.Join(", ", head.ToArray()) + " e " + last;
        }

        // What a person calls the key, in Portuguese: "W", "Espaço", "Shift".
        public static string Name(int vk, int scan)
        {
            if (vk >= 'A' && vk <= 'Z') return ((char)vk).ToString();
            if (vk >= '0' && vk <= '9') return ((char)vk).ToString();
            if (vk >= VK_F1 && vk <= VK_F24) return "F" + (vk - VK_F1 + 1);
            if (vk >= VK_NUMPAD0 && vk <= VK_NUMPAD0 + 9) return "Num " + (vk - VK_NUMPAD0);
            switch (vk)
            {
                case VK_SPACE: return "Espaço";
                case VK_RETURN: return (scan & 0x100) != 0 ? "Enter (num)" : "Enter";
                case VK_TAB: return "Tab";
                case VK_ESCAPE: return "Esc";
                case VK_BACK: return "Backspace";
                case VK_CAPITAL: return "Caps Lock";
                case VK_SHIFT: case VK_LSHIFT: case VK_RSHIFT: return "Shift";
                case VK_CONTROL: case VK_LCONTROL: case VK_RCONTROL: return "Ctrl";
                case VK_MENU: case VK_LMENU: return "Alt";
                case VK_RMENU: return "AltGr";
                case VK_LWIN: case VK_RWIN: return "Windows";
                case VK_APPS: return "Menu";
                case VK_INSERT: return "Insert";
                case VK_DELETE: return "Delete";
                case VK_HOME: return "Home";
                case VK_END: return "End";
                case VK_PRIOR: return "Page Up";
                case VK_NEXT: return "Page Down";
                case VK_UP: return "↑";
                case VK_DOWN: return "↓";
                case VK_LEFT: return "←";
                case VK_RIGHT: return "→";
                case VK_SNAPSHOT: return "Print Screen";
                case VK_SCROLL: return "Scroll Lock";
                case VK_PAUSE: return "Pause";
                case VK_NUMLOCK: return "Num Lock";
                case VK_MULTIPLY: return "Num *";
                case VK_ADD: return "Num +";
                case VK_SUBTRACT: return "Num -";
                case VK_DIVIDE: return "Num /";
                case VK_DECIMAL: return "Num ,";
                case VK_SEPARATOR: return "Num .";
            }
            // The punctuation keys follow the keyboard layout (Ç, ´, ~ on ABNT2).
            try
            {
                uint ch = MapVirtualKey((uint)vk, MAPVK_VK_TO_CHAR) & 0x7FFFFFFF;
                if (ch > 32 && ch < 0xFFFF) return char.ToUpperInvariant((char)ch).ToString();
            }
            catch { }
            try
            {
                var sb = new StringBuilder(32);
                int lParam = ((scan & 0xFF) << 16) | ((scan & 0x100) != 0 ? 1 << 24 : 0);
                if (scan > 0 && GetKeyNameText(lParam, sb, sb.Capacity) > 0) return sb.ToString();
            }
            catch { }
            return "Tecla " + vk;
        }

        // The scan code of a key known only by its virtual-key code (the
        // editor's "Trocar"), 0x100 added for the extended ones. 0: none.
        public static int ScanOf(int vk)
        {
            try
            {
                uint r = MapVirtualKey((uint)vk, MAPVK_VK_TO_VSC_EX);
                if (r == 0) return 0;
                if ((r & 0xFF00) == 0xE000 || (r & 0xFF00) == 0xE100) return 0x100 | (int)(r & 0xFF);
                return (int)(r & 0xFF);
            }
            catch { return 0; }
        }

        // Linux input key code for Android (BlueStacks' virtual keyboard).
        // For the ordinary keys it is the scan code itself; the extended ones
        // and a few others have their own. 0: no such key in Android.
        public static int LinuxCode(int vk, int scan)
        {
            if (vk == VK_PAUSE) return 119;
            int s = scan & 0xFF;
            if ((scan & 0x100) == 0)
            {
                if (s >= 1 && s <= 88) return s;
                switch (s)
                {
                    case 0x73: return 89;    // the ABNT2 "/ ?" key (KEY_RO)
                    case 0x7E: return 121;   // the ABNT2 numpad "." (KEY_KPCOMMA)
                }
                return 0;
            }
            switch (s)
            {
                case 0x1C: return 96;    // Enter on the numpad
                case 0x1D: return 97;    // right Ctrl
                case 0x35: return 98;    // "/" on the numpad
                case 0x37: return 99;    // Print Screen
                case 0x38: return 100;   // right Alt (AltGr)
                case 0x45: return 69;    // Num Lock
                case 0x47: return 102;   // Home
                case 0x48: return 103;   // up
                case 0x49: return 104;   // Page Up
                case 0x4B: return 105;   // left
                case 0x4D: return 106;   // right
                case 0x4F: return 107;   // End
                case 0x50: return 108;   // down
                case 0x51: return 109;   // Page Down
                case 0x52: return 110;   // Insert
                case 0x53: return 111;   // Delete
                case 0x5B: return 125;   // left Windows
                case 0x5C: return 126;   // right Windows
                case 0x5D: return 127;   // Menu
            }
            return 0;
        }
    }
}
