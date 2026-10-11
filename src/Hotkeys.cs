using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace MacroTouch
{
    // System-wide hotkeys through RegisterHotKey: they fire no matter which
    // window has focus, and Windows delivers them as WM_HOTKEY to our handle.
    public class HotkeyManager : IDisposable
    {
        public const int IdRecord = 1;
        public const int IdPlay = 2;
        public const int IdPlay2 = 3;

        private readonly IntPtr _hwnd;
        private bool _recordOn;
        private bool _playOn;
        private bool _play2On;

        public HotkeyManager(IntPtr hwnd) { _hwnd = hwnd; }

        // Returns null on success, otherwise a message naming the keys that
        // could not be registered (typically taken by another program).
        // `play2` is bound only while a second macro exists; pass null and the
        // key stays free for the game.
        public string Register(Hotkey record, Hotkey play, Hotkey play2)
        {
            UnregisterAll();
            var failed = new List<string>();
            var repeated = new List<string>();

            if (record != null && record.IsBound)
            {
                if (Native.RegisterHotKey(_hwnd, IdRecord, record.Modifiers | Native.MOD_NOREPEAT, (uint)record.Key))
                    _recordOn = true;
                else
                    failed.Add("gravar (" + record.Display() + ")");
            }
            if (play != null && play.IsBound)
            {
                if (SameBound(play, record))
                    repeated.Add("rodar a 1ª automação repete gravar (" + play.Display() + ")");
                else if (Native.RegisterHotKey(_hwnd, IdPlay, play.Modifiers | Native.MOD_NOREPEAT, (uint)play.Key))
                    _playOn = true;
                else
                    failed.Add("rodar (" + play.Display() + ")");
            }
            if (play2 != null && play2.IsBound)
            {
                if (SameBound(play2, record) || SameBound(play2, play))
                    repeated.Add("rodar a 2ª automação repete outra ação (" + play2.Display() + ")");
                else if (Native.RegisterHotKey(_hwnd, IdPlay2, play2.Modifiers | Native.MOD_NOREPEAT, (uint)play2.Key))
                    _play2On = true;
                else
                    failed.Add("rodar a 2ª automação (" + play2.Display() + ")");
            }

            if (failed.Count == 0 && repeated.Count == 0) return null;
            var parts = new List<string>();
            if (repeated.Count > 0) parts.Add("Tecla repetida no MacroTouch: " + string.Join(", ", repeated.ToArray()));
            if (failed.Count > 0) parts.Add("Tecla em uso por outro programa: " + string.Join(", ", failed.ToArray()));
            return string.Join(". ", parts.ToArray());
        }

        private static bool SameBound(Hotkey a, Hotkey b)
        {
            return a != null && b != null && a.IsBound && b.IsBound && a.SameAs(b);
        }

        // Whether a key is really live. A key another program took must not be
        // shown next to a stop button as if pressing it would do something.
        public bool IsOn(int id)
        {
            if (id == IdRecord) return _recordOn;
            if (id == IdPlay) return _playOn;
            if (id == IdPlay2) return _play2On;
            return false;
        }

        public void UnregisterAll()
        {
            if (_recordOn) { Native.UnregisterHotKey(_hwnd, IdRecord); _recordOn = false; }
            if (_playOn) { Native.UnregisterHotKey(_hwnd, IdPlay); _playOn = false; }
            if (_play2On) { Native.UnregisterHotKey(_hwnd, IdPlay2); _play2On = false; }
        }

        public static bool TryRead(ref Message m, out int id)
        {
            id = 0;
            if (m.Msg != Native.WM_HOTKEY) return false;
            id = m.WParam.ToInt32();
            return true;
        }

        public void Dispose() { UnregisterAll(); }
    }
}
