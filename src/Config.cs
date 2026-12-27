using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace MacroTouch
{
    // A global hotkey: modifier flags as RegisterHotKey wants them, plus a
    // virtual-key code. Key == 0 means "not bound".
    public class Hotkey
    {
        public uint Modifiers { get; set; }
        public int Key { get; set; }

        public Hotkey() { }
        public Hotkey(uint modifiers, Keys key) { Modifiers = modifiers; Key = (int)key; }

        [ScriptIgnore]
        public bool IsBound { get { return Key != 0; } }

        public string Display()
        {
            if (!IsBound) return "nenhuma";
            var sb = new StringBuilder();
            if ((Modifiers & Native.MOD_CONTROL) != 0) sb.Append("Ctrl + ");
            if ((Modifiers & Native.MOD_SHIFT) != 0) sb.Append("Shift + ");
            if ((Modifiers & Native.MOD_ALT) != 0) sb.Append("Alt + ");
            if ((Modifiers & Native.MOD_WIN) != 0) sb.Append("Win + ");
            sb.Append(KeyName((Keys)Key));
            return sb.ToString();
        }

        public static string KeyName(Keys k)
        {
            switch (k)
            {
                case Keys.Scroll: return "Scroll Lock";
                case Keys.Pause: return "Pause";
                case Keys.Snapshot: return "Print Screen";
                case Keys.Insert: return "Insert";
                case Keys.Delete: return "Delete";
                case Keys.Home: return "Home";
                case Keys.End: return "End";
                case Keys.PageUp: return "Page Up";
                case Keys.PageDown: return "Page Down";
                case Keys.Space: return "Espaço";
                case Keys.Oemtilde: return "`";
                case Keys.NumLock: return "Num Lock";
            }
            if (k >= Keys.D0 && k <= Keys.D9) return ((char)('0' + (k - Keys.D0))).ToString();
            if (k >= Keys.NumPad0 && k <= Keys.NumPad9) return "Num " + (k - Keys.NumPad0);
            return k.ToString();
        }

        // The same key as something SendKeys can type into another window. Null
        // when there is no way to send it, so the caller can stay quiet.
        public static string ToSendKeys(Hotkey h)
        {
            if (h == null || !h.IsBound) return null;
            var key = (Keys)h.Key;
            string k = null;
            if (key >= Keys.F1 && key <= Keys.F12) k = "{F" + (key - Keys.F1 + 1) + "}";
            else if (key >= Keys.A && key <= Keys.Z) k = ((char)('a' + (key - Keys.A))).ToString();
            else if (key >= Keys.D0 && key <= Keys.D9) k = ((char)('0' + (key - Keys.D0))).ToString();
            else switch (key)
            {
                case Keys.Escape: k = "{ESC}"; break;
                case Keys.Tab: k = "{TAB}"; break;
                case Keys.Enter: k = "{ENTER}"; break;
                case Keys.Space: k = " "; break;
                case Keys.Back: k = "{BACKSPACE}"; break;
                case Keys.Delete: k = "{DEL}"; break;
                case Keys.Insert: k = "{INSERT}"; break;
                case Keys.Home: k = "{HOME}"; break;
                case Keys.End: k = "{END}"; break;
                case Keys.PageUp: k = "{PGUP}"; break;
                case Keys.PageDown: k = "{PGDN}"; break;
                case Keys.Up: k = "{UP}"; break;
                case Keys.Down: k = "{DOWN}"; break;
                case Keys.Left: k = "{LEFT}"; break;
                case Keys.Right: k = "{RIGHT}"; break;
            }
            if (k == null) return null;
            var pre = "";
            if ((h.Modifiers & Native.MOD_CONTROL) != 0) pre += "^";
            if ((h.Modifiers & Native.MOD_SHIFT) != 0) pre += "+";
            if ((h.Modifiers & Native.MOD_ALT) != 0) pre += "%";
            return pre + k;
        }

        public bool SameAs(Hotkey o)
        {
            return o != null && o.Modifiers == Modifiers && o.Key == Key;
        }

        // A global key is taken from every program while the app is open: a
        // plain letter can no longer be typed anywhere (the game's chat
        // included) and a plain Space or arrow stops working in the game.
        // Without Ctrl, Alt or Win only keys nobody types or plays with are
        // free of that: F1–F24, Pause, Scroll Lock, Insert, Home, End, Page
        // Up/Down, Print Screen and the media keys.
        public static bool TakesTypingKey(Hotkey h)
        {
            if (h == null || !h.IsBound) return false;
            if ((h.Modifiers & (Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_WIN)) != 0) return false;
            var k = (Keys)h.Key;
            if (k >= Keys.F1 && k <= Keys.F24) return false;
            if (k >= Keys.BrowserBack && k <= Keys.LaunchApplication2) return false;
            switch (k)
            {
                case Keys.Pause: case Keys.Scroll: case Keys.Insert: case Keys.Snapshot:
                case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown:
                    return false;
            }
            return true;
        }

        // What a combination with Ctrl, Alt or Win already does in Windows or
        // in most programs, as a sentence; null when nothing known. Taken as a
        // global key it stops doing that everywhere while the app is open:
        // Ctrl+C stops copying, and Ctrl+Alt is AltGr on many keyboards
        // (AltGr+Q types "/" on the ABNT2). RegisterHotKey accepts them all.
        public static string SystemUse(Hotkey h)
        {
            if (h == null || !h.IsBound) return null;
            bool ctrl = (h.Modifiers & Native.MOD_CONTROL) != 0, alt = (h.Modifiers & Native.MOD_ALT) != 0;
            bool shift = (h.Modifiers & Native.MOD_SHIFT) != 0, win = (h.Modifiers & Native.MOD_WIN) != 0;
            var k = (Keys)h.Key;
            string d = h.Display();
            if (win) return d + " é um atalho do próprio Windows.";
            bool letter = k >= Keys.A && k <= Keys.Z;
            bool types = letter || (k >= Keys.D0 && k <= Keys.D9) || (k >= Keys.Oem1 && k <= Keys.Oem102);
            if (ctrl && alt)
                return types ? d + " é o AltGr de muitos teclados: no ABNT2, AltGr com letras e números digita / ? ° ª º ¹ ² ³." : null;
            if (alt)
            {
                switch (k)
                {
                    case Keys.Space: return d + " abre o menu da janela em todos os programas.";
                    case Keys.Enter: return d + " põe muitos jogos e programas em tela cheia.";
                    case Keys.F4: return d + " fecha a janela da frente.";
                    case Keys.Tab: case Keys.Escape: return d + " troca de janela.";
                }
                return letter && !shift ? d + " abre os menus de muitos programas." : null;
            }
            if (ctrl && !shift)
            {
                string what = null;
                switch (k)
                {
                    case Keys.A: what = "o selecionar tudo"; break;
                    case Keys.C: what = "o copiar"; break;
                    case Keys.V: what = "o colar"; break;
                    case Keys.X: what = "o recortar"; break;
                    case Keys.Z: what = "o desfazer"; break;
                    case Keys.Y: what = "o refazer"; break;
                    case Keys.S: what = "o salvar"; break;
                    case Keys.P: what = "o imprimir"; break;
                    case Keys.F: what = "o procurar"; break;
                    case Keys.N: what = "o \"novo\""; break;
                    case Keys.O: what = "o abrir arquivo"; break;
                    case Keys.W: what = "o fechar aba"; break;
                    case Keys.T: what = "o abrir aba"; break;
                    case Keys.R: what = "o recarregar"; break;
                    case Keys.Tab: what = "o trocar de aba"; break;
                    case Keys.Escape: return d + " abre o menu Iniciar.";
                }
                return what == null ? null : d + " é " + what + " de quase todos os programas.";
            }
            return null;
        }
    }

    public class Settings
    {
        public Hotkey RecordKey { get; set; }
        public Hotkey PlayKey { get; set; }
        public Hotkey PlayKey2 { get; set; }      // runs the second macro; only bound when there is one

        public double Speed { get; set; }
        public string LoopMode { get; set; }      // "infinite" | "count" | "time"
        public int LoopCount { get; set; }
        public int MaxMinutes { get; set; }
        public int CountdownSec { get; set; }
        public int JitterPx { get; set; }
        public int JitterPercent { get; set; }

        public bool AlwaysOnTop { get; set; }
        public int Opacity { get; set; }          // 30..100
        public bool CompactOnPlay { get; set; }
        public int CompactOpacity { get; set; }   // 30..100
        public string Corner { get; set; }        // "stay" | "tl" | "tr" | "bl" | "br"
        public int WindowX { get; set; }
        public int WindowY { get; set; }

        public string ThemeName { get; set; }
        public string AccentHex { get; set; }     // "" = theme default
        public string BackgroundHex { get; set; } // "" = theme default

        public bool Watchdog { get; set; }
        public bool FollowPath { get; set; }            // replay the recorded mouse travel (screen macros)
        // Minutes a screen may stand completely still before the macro is
        // stopped; 0 turns the check off. No model, no network: two pictures.
        public int FrozenMinutes { get; set; }
        // The two ways of noticing a stuck macro, and the one thing to do
        // about it. Kept apart on purpose: "how it notices" and "what it does"
        // are different questions, and mixing them made the settings unreadable.
        public bool GuardWatch { get; set; }           // the master switch over both watchers
        public bool AnchorWatch { get; set; }          // check what each step lands on (screen macros)
        public int GuardAction { get; set; }           // 0 = stop, 1 = try the key first, then stop
        // Named apart from the old string setting on purpose: a property whose
        // TYPE changes makes the whole file fail to parse, and the old name is
        // simply ignored now instead of taking every other setting down with it.
        public Hotkey RecoverHotkey { get; set; }      // sent INTO the game, not listened for
        public string LastMacroPath { get; set; }
        public string Target { get; set; }              // "emulator" | "desktop": where clicks go

        public string BackgroundMode { get; set; }      // "color" | "gradient" | "image"
        public string GradientHex2 { get; set; }        // second colour of the gradient
        public string BackgroundImagePath { get; set; }
        public int BackgroundDim { get; set; }          // 0..100, darkening over gradient/image
        public string CompactImagePath { get; set; }    // banner shown while the window is shrunk ("" = same as the window)

        // The two slots. Each holds the path of a macro in the library; the
        // second is empty until the user asks for it. One per target: the app
        // never lets both point at macros of the same kind, because a second
        // macro on the real mouse would fight the first for the one cursor.
        public string Slot1Path { get; set; }
        public string Slot2Path { get; set; }
        // Per slot: the macro that was there before "Onde" was switched to
        // Autoclique, and the auto-clicker last used, so switching back and
        // forth returns to what was there instead of creating files.
        public string Slot1Before { get; set; }
        public string Slot2Before { get; set; }
        public string Slot1Auto { get; set; }
        public string Slot2Auto { get; set; }
        // Per slot and per mode, the last macro it held: the three modes act
        // like tabs. New fields only (never a changed type): an older file
        // simply lacks them.
        public string Slot1Emu { get; set; }
        public string Slot1Pc { get; set; }
        public string Slot2Emu { get; set; }
        public string Slot2Pc { get; set; }
        public bool TwoSlots { get; set; }
        // 3.2: the flow a slot holds (its file name in Fluxos; "" none). The
        // slot's path is then the flow's main macro.
        public string Slot1Flow { get; set; }
        public string Slot2Flow { get; set; }
        // The independent selection on Fluxos; no slot is replaced by it.
        public string PreparedFlow { get; set; }
        // 3.5.19: what was put in a slot, newest first: Trocar lists it in
        // that order, not by the date of the file (a macro re-recorded for a
        // flow used to push the one in daily use down). Macros by their path
        // in Macros, flows by their file name in Fluxos. An older file lacks
        // them (null): they start from what the slots remember.
        public List<string> RecentMacros { get; set; }
        public List<string> RecentFlows { get; set; }
        internal const int RecentMax = 30;
        public int SelectedSlot { get; set; }           // 0 or 1
        public bool Migrated25 { get; set; }            // speed/repeat moved into the macro file

        // The 3.0 window. The rail on the left opens over the content when the
        // mouse rests on it ("hover"), stays open ("pinned") or never opens
        // ("icons", names in tooltips). What the window shows when it opens,
        // and the drawer beside the controls. New fields only: an older
        // settings.json simply lacks them and gets the defaults.
        public string RailMode { get; set; }            // "hover" | "pinned" | "icons"
        public string OpenMode { get; set; }            // "last" | "compact" | "full"
        public bool DrawerOpen { get; set; }
        public string DrawerTab { get; set; }           // "run" | "details"
        // 3.3: recordings of flows unused (not opened) for this many days are
        // deleted when the app opens: 7 (the default), 30, or 0 for never.
        public int RecordingKeepDays { get; set; }
        // 3.4: the keyboard and mouse drawn on the screen, lit as keys and
        // buttons go down. One size for both, in one of six places. Record:
        // while recording (and while the person plays a round). Play: while a
        // flow runs or is rehearsed (up to 3.5.19 it covered macros too).
        // Macro (3.5.20): while a macro of the Controle runs; off unless asked.
        public bool KeysOverlayRecord { get; set; }
        // Optional initial picture of a PC take; old settings keep it off.
        public bool ReferenceOnRecord { get; set; }
        public bool KeysOverlayPlay { get; set; }
        public bool KeysOverlayMacro { get; set; }
        // 3.6: what "Preparar antes de rodar" shows over the game: "photo" | "steps" | "both".
        public string GuideShows { get; set; }
        public int KeysOverlaySize { get; set; }        // 60..160 (%)
        public string KeysOverlayPos { get; set; }      // six presets, or "stay" (manual placement)
        public int KeysOverlayX { get; set; }           // 0..10000 of free horizontal work area
        public int KeysOverlayY { get; set; }           // 0..10000 of free vertical work area
        public int KeysOverlayOpacity { get; set; }     // 30..100 (%), default is the old 86%
        // 3.5.15: the Fluxos page. The window may take the whole work area
        // while that page is open (the map's ⤢; 3.5.17: every page, including
        // Controle, with □ on the title bar too); the map shows its overview
        // ("geral": the boxes and the way, legible from afar) or every
        // reaction's card ("completo"); the details panel's width, as dragged
        // (design pixels).
        public bool FlowsWide { get; set; }
        public string FlowMapMode { get; set; }         // "geral" | "completo" (3.5's; kept as it was)
        public bool FlowMapClassic { get; set; }        // 3.6: the flow's map lying down, as in 3.5
        public int FlowPaneWidth { get; set; }          // 300..560
        internal const int FlowPaneMin = 300, FlowPaneMax = 560, FlowPaneDefault = 340;


        public static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory;
        public static readonly string FilePath = Path.Combine(Dir, "settings.json");
        public static readonly string DefaultMacroPath = Path.Combine(Dir, "macro.json");

        // Save is intentionally observable even though older call sites ignore
        // its return value. New UI can report LastSaveError instead of claiming
        // success after a full disk, read-only folder or antivirus denial.
        public static string LastSaveError { get; private set; }

        private const uint MoveFileReplaceExisting = 0x1;
        private const uint MoveFileWriteThrough = 0x8;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileEx(string existingFile, string newFile, uint flags);

        public Settings()
        {
            // Scroll Lock and Pause: keys nothing else has used in twenty
            // years, so they cannot collide with a game.
            RecordKey = new Hotkey(0, Keys.Scroll);
            PlayKey = new Hotkey(0, Keys.Pause);
            PlayKey2 = new Hotkey(0, Keys.F8);
            Speed = 1.0;
            LoopMode = "infinite";
            LoopCount = 10;
            MaxMinutes = 60;
            CountdownSec = 0;
            // Precision is the default. Variation is an explicit choice in
            // Ao rodar; saved choices continue to override these defaults.
            JitterPx = 0;
            JitterPercent = 0;
            AlwaysOnTop = false;
            Opacity = 100;
            CompactOnPlay = true;
            CompactOpacity = 70;
            Corner = "tr";
            WindowX = -1;
            WindowY = -1;
            ThemeName = "Escuro";
            // 3.0: a fresh install starts on the brighter green of the
            // redesign. Choosing a style tile goes back to that style's own.
            AccentHex = "#3DDC97";
            BackgroundHex = "";
            Watchdog = true;
            FollowPath = true;
            FrozenMinutes = 10;   // conservative: a heuristic that stops a macro should err on waiting
            // Stopping is the answer that is never wrong; typing into someone's
            // game is an action of its own and stays opt-in.
            AnchorWatch = true;
            GuardAction = 0;
            // Off out of the box: a fresh install must never stop someone's
            // macro on a guess. Whoever wants the watching turns it on and
            // tunes it to their game.
            GuardWatch = false;
            RecoverHotkey = new Hotkey(0, Keys.Escape);
            LastMacroPath = "";
            Target = "emulator";
            BackgroundMode = "color";
            GradientHex2 = "";
            BackgroundImagePath = "";
            BackgroundDim = 60;
            CompactImagePath = "";
            Slot1Path = "";
            Slot2Path = "";
            Slot1Before = ""; Slot2Before = ""; Slot1Auto = ""; Slot2Auto = "";
            TwoSlots = false;
            SelectedSlot = 0;
            Migrated25 = false;
            RailMode = "hover";
            OpenMode = "last";
            DrawerOpen = false;
            DrawerTab = "run";
            RecordingKeepDays = 7;
            KeysOverlayRecord = true;
            ReferenceOnRecord = false;
            KeysOverlayPlay = true;
            KeysOverlayMacro = false;
            GuideShows = "both";
            KeysOverlaySize = 100;
            KeysOverlayPos = "bl";
            KeysOverlayX = 0;
            KeysOverlayY = 10000;
            KeysOverlayOpacity = 86;
            FlowsWide = false;
            FlowMapMode = "geral";
            FlowPaneWidth = FlowPaneDefault;
        }

        public static readonly double[] Speeds = { 0.5, 1, 2, 5, 10 };
        public static readonly string[] KeysOverlayPositions = { "tl", "tc", "tr", "bl", "bc", "br" };

        public static double SnapSpeed(double v)
        {
            double best = 1;
            foreach (var s in Speeds) if (Math.Abs(s - v) < Math.Abs(best - v)) best = s;
            return best;
        }

        // What a failed read cost before: everything. A file this app could not
        // parse used to be replaced by defaults in silence, taking the user's
        // keys, window, theme and loaded macros with it. Now the file is kept
        // aside instead, so nothing is lost without a trace.
        public static string LoadWarning;
        // True only when the file could not be used at all and defaults were
        // loaded; a dropped path is a warning, not a reset.
        public static bool LoadWasReset;

        // True when the defaults in use this session are not the person's:
        // settings.json exists but could not be read (held by an antivirus or
        // OneDrive, no permission), or it was unusable and no copy of it could
        // be kept. Nothing is written over the file then; the next start reads
        // it again.
        public static bool WriteBlocked { get; private set; }

        // A file held for a moment (an antivirus scan, OneDrive syncing) reads
        // on a later try; only what stays unreadable counts as a failure.
        internal static int ReadAttempts = 5;
        internal static int ReadRetryMs = 200;
        // For the tests: reads the file instead of File.ReadAllText (null in the app).
        internal static Func<string, string> ReadForTests = null;

        public static Settings Load()
        {
            LoadWarning = null;
            LoadWasReset = false;
            WriteBlocked = false;
            if (!File.Exists(FilePath)) return new Settings();
            string json = null;
            Exception readError = null, unusable = null;
            for (int attempt = 0; attempt < ReadAttempts; attempt++)
            {
                try
                {
                    json = ReadForTests != null ? ReadForTests(FilePath) : File.ReadAllText(FilePath, Encoding.UTF8);
                    readError = null;
                    break;
                }
                catch (IOException ex) { readError = ex; }
                catch (UnauthorizedAccessException ex) { readError = ex; }
                // Anything else (no memory for a huge file, a path Windows will
                // not take) passes on no later try and says nothing about a
                // lock: the file is treated as unusable, below, as before this
                // loop existed. It used to escape and stop the app from opening.
                catch (Exception ex) { readError = null; unusable = ex; break; }
                if (attempt < ReadAttempts - 1) System.Threading.Thread.Sleep(ReadRetryMs);
            }
            if (readError != null)
            {
                // The file could not be opened, which says nothing about what
                // is in it. It used to be treated as broken: set aside (or not,
                // when that failed too) and replaced by the defaults at the
                // first save, taking every preference with it.
                WriteBlocked = true;
                LoadWasReset = true;
                LoadWarning = "Não consegui abrir o settings.json (" + readError.Message.Trim() + "). Nada foi apagado: " +
                              "esta sessão usa o padrão e não grava por cima. Feche e abra o MacroTouch de novo.";
                return new Settings();
            }
            if (unusable != null) LoadWarning = unusable.Message;
            else try
            {
                var s = new JavaScriptSerializer().Deserialize<Settings>(json);
                if (s != null)
                {
                    s.ResolveStoredPaths();
                    return s.Sanitized();
                }
                LoadWarning = "O settings.json estava vazio.";
            }
            catch (Exception ex)
            {
                LoadWarning = ex.Message;
            }
            // The content itself is unusable. A copy is kept before anything
            // may be saved over it; without one, nothing is.
            try
            {
                var kept = Path.Combine(Dir, "settings-com-erro.json");
                if (File.Exists(kept))
                    kept = Path.Combine(Dir, "settings-com-erro " + DateTime.Now.ToString("yyyyMMdd-HHmmssfff") + " " +
                                             Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
                File.Copy(FilePath, kept, false);
                LoadWarning = "Não consegui ler as configurações; guardei o arquivo como " + Path.GetFileName(kept) + ".";
            }
            catch (Exception ex)
            {
                // Reopening does not help here: the copy fails again. What
                // does: a folder of your own, where the app can create files.
                WriteBlocked = true;
                LoadWarning = "Não consegui ler as configurações nem guardar uma cópia delas (" + ex.Message.Trim() + "). " +
                              "Esta sessão usa o padrão e não grava por cima do settings.json. Reabrir não resolve: se a " +
                              "pasta do MacroTouch não deixa criar arquivos (em Arquivos de Programas, por exemplo), mova-a " +
                              "para uma pasta sua, como C:\\MacroTouch.";
            }
            LoadWasReset = true;
            return new Settings();
        }

        public bool Save()
        {
            string tmp = null;
            LastSaveError = null;
            if (WriteBlocked)
            {
                LastSaveError = "O settings.json não pôde ser lido nesta sessão; para não perder as suas configurações, nada é gravado por cima dele. Feche e abra o MacroTouch de novo.";
                return false;
            }
            try
            {
                var ser = new JavaScriptSerializer();
                var stored = ser.Deserialize<Settings>(ser.Serialize(this));
                stored.MakeStoredPathsPortable();
                var json = ser.Serialize(stored);

                tmp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                var bytes = new UTF8Encoding(false).GetBytes(json);
                using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }

                // Same-directory rename is the commit point: the old complete
                // JSON remains in place until the new complete JSON replaces it.
                // Held for a moment (an antivirus, OneDrive): tried again before
                // the save is called failed; the old file stays whole meanwhile.
                var from = tmp;
                if (File.Exists(FilePath))
                    FileRetry.Run(delegate
                    {
                        if (!MoveFileEx(from, FilePath, MoveFileReplaceExisting | MoveFileWriteThrough))
                            throw FileRetry.FromWin32(Marshal.GetLastWin32Error());
                    });
                else FileRetry.Run(delegate { File.Move(from, FilePath); });
                tmp = null;
                return true;
            }
            catch (Exception ex)
            {
                LastSaveError = ex.Message;
                return false;
            }
            finally
            {
                if (!string.IsNullOrEmpty(tmp))
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }

        private void MakeStoredPathsPortable()
        {
            LastMacroPath = ToStoredPath(LastMacroPath);
            Slot1Path = ToStoredLibraryPath(Slot1Path); Slot2Path = ToStoredLibraryPath(Slot2Path);
            Slot1Before = ToStoredLibraryPath(Slot1Before); Slot2Before = ToStoredLibraryPath(Slot2Before);
            Slot1Auto = ToStoredLibraryPath(Slot1Auto); Slot2Auto = ToStoredLibraryPath(Slot2Auto);
            Slot1Emu = ToStoredLibraryPath(Slot1Emu); Slot2Emu = ToStoredLibraryPath(Slot2Emu);
            Slot1Pc = ToStoredLibraryPath(Slot1Pc); Slot2Pc = ToStoredLibraryPath(Slot2Pc);
            if (RecentMacros != null) RecentMacros = RecentList(RecentMacros, ToStoredLibraryPath);
        }

        private void ResolveStoredPaths()
        {
            LastMacroPath = FromStoredLegacyPath(LastMacroPath, "macro antigo");
            Slot1Path = FromStoredLibraryPath(Slot1Path, "lado 1 do Controle");
            Slot2Path = FromStoredLibraryPath(Slot2Path, "lado 2 do Controle");
            Slot1Before = FromStoredLibraryPath(Slot1Before, "macro anterior do lado 1");
            Slot2Before = FromStoredLibraryPath(Slot2Before, "macro anterior do lado 2");
            Slot1Auto = FromStoredLibraryPath(Slot1Auto, "autoclique do lado 1");
            Slot2Auto = FromStoredLibraryPath(Slot2Auto, "autoclique do lado 2");
            Slot1Emu = FromStoredLibraryPath(Slot1Emu, "macro do emulador do lado 1");
            Slot2Emu = FromStoredLibraryPath(Slot2Emu, "macro do emulador do lado 2");
            Slot1Pc = FromStoredLibraryPath(Slot1Pc, "macro da tela do lado 1");
            Slot2Pc = FromStoredLibraryPath(Slot2Pc, "macro da tela do lado 2");
            // Only an order for Trocar, never a file that is opened: one
            // outside Macros is dropped without a warning.
            if (RecentMacros != null)
                RecentMacros = RecentList(RecentMacros, delegate(string p)
                {
                    string safe;
                    return !string.IsNullOrWhiteSpace(p) && MacroLibrary.TryNormalizeLibraryPath(FromStoredPath(p), out safe) ? safe : "";
                });
        }

        // 3.5.19: each item through `map` ("" drops it), once, at most RecentMax.
        private static List<string> RecentList(IEnumerable<string> items, Func<string, string> map)
        {
            var list = new List<string>();
            foreach (var item in items)
            {
                var v = item == null ? "" : map(item) ?? "";
                if (v.Length == 0 || list.Exists(x => string.Equals(x, v, StringComparison.OrdinalIgnoreCase))) continue;
                list.Add(v);
                if (list.Count == RecentMax) break;
            }
            return list;
        }

        // A slot just got it (Trocar, the Biblioteca, a recording kept, a
        // mode's memory): it goes first.
        internal void NoteMacroUse(string path) { RecentMacros = Front(RecentMacros, path); }
        internal void NoteFlowUse(string file) { RecentFlows = Front(RecentFlows, CleanFlowFile(file)); }

        private static List<string> Front(List<string> list, string item)
        {
            var all = new List<string>();
            if (!string.IsNullOrEmpty(item)) all.Add(item);
            if (list != null) all.AddRange(list);
            return RecentList(all, delegate(string x) { return x; });
        }

        // Renamed in the library or on Fluxos (to == null: sent to the
        // Lixeira, where it keeps its place for Restaurar): the same place
        // under the new name.
        internal void RecentMacroMoved(string from, string to)
        {
            if (RecentMacros == null || string.IsNullOrEmpty(to)) return;
            RecentMacros = RecentList(RecentMacros, delegate(string x)
            {
                return string.Equals(x, from, StringComparison.OrdinalIgnoreCase) ? to : x;
            });
        }

        internal void RecentFlowMoved(string fromFile, string toFile)
        {
            if (RecentFlows == null || string.IsNullOrEmpty(toFile)) return;
            RecentFlows = RecentList(RecentFlows, delegate(string x)
            {
                return string.Equals(x, fromFile, StringComparison.OrdinalIgnoreCase) ? CleanFlowFile(toFile) : x;
            });
        }

        private static string ToStoredLibraryPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            string safe;
            return MacroLibrary.TryNormalizeLibraryPath(path, out safe) ? ToStoredPath(safe) : "";
        }

        private static string FromStoredLibraryPath(string path, string label)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            var resolved = FromStoredPath(path);
            string safe;
            if (MacroLibrary.TryNormalizeLibraryPath(resolved, out safe)) return safe;
            AddLoadWarning("Ignorei um caminho fora da pasta Macros (" + label + ").");
            return "";
        }

        // Only the one-time pre-2.5 migration may read a macro outside the
        // library. Keep that compatibility local-drive-only; it is copied
        // into Macros before becoming an active slot.
        private static string FromStoredLegacyPath(string path, string label)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            var resolved = FromStoredPath(path);
            string library;
            if (MacroLibrary.TryNormalizeLibraryPath(resolved, out library)) return library;
            try
            {
                if (resolved.Length >= 3 && char.IsLetter(resolved[0]) && resolved[1] == ':' &&
                    (resolved[2] == '\\' || resolved[2] == '/') && resolved.IndexOf(':', 2) < 0 &&
                    string.Equals(Path.GetExtension(resolved), ".json", StringComparison.OrdinalIgnoreCase))
                    return Path.GetFullPath(resolved);
            }
            catch { }
            AddLoadWarning("Ignorei um caminho externo inseguro (" + label + ").");
            return "";
        }

        private static void AddLoadWarning(string warning)
        {
            LoadWarning = string.IsNullOrEmpty(LoadWarning) ? warning : LoadWarning + " " + warning;
        }

        private static string ToStoredPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            try
            {
                var full = Path.GetFullPath(path);
                var root = Path.GetFullPath(Dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                           + Path.DirectorySeparatorChar;
                if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    return full.Substring(root.Length);
            }
            catch { }
            return path;
        }

        private static string FromStoredPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            try
            {
                if (!Path.IsPathRooted(path)) return Path.GetFullPath(Path.Combine(Dir, path));
                var fullPath = Path.GetFullPath(path);

                // Upgrade an older absolute setting after the whole portable
                // folder was moved: everything from its Macros segment onward
                // still identifies the file inside the new app directory.
                var normal = path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
                var marker = Path.DirectorySeparatorChar + "Macros" + Path.DirectorySeparatorChar;
                int at = normal.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (at >= 0)
                {
                    var candidate = Path.GetFullPath(Path.Combine(Dir, normal.Substring(at + 1)));
                    var root = Path.GetFullPath(Dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                               + Path.DirectorySeparatorChar;
                    if (candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(candidate)) return candidate;
                }
                return fullPath;
            }
            catch { return path; }
        }

        // Which of the app's global keys `key` is, as the Teclas page names
        // it; null for none. The Vigia's key goes to the game as a key press,
        // and a press of one of these works the app instead: the Gravar key
        // stopped every macro when the Vigia meant to unstick one.
        // The second slot's key is taken from Windows only while there is a
        // second slot (as the app registers it), so only then does it count.
        public string GlobalKeyOf(Hotkey key, bool twoSlots)
        {
            if (key == null || !key.IsBound) return null;
            if (RecordKey != null && RecordKey.IsBound && RecordKey.SameAs(key)) return "gravar (a parada de emergência)";
            if (PlayKey != null && PlayKey.IsBound && PlayKey.SameAs(key)) return "rodar";
            if (twoSlots && PlayKey2 != null && PlayKey2.IsBound && PlayKey2.SameAs(key)) return "rodar o segundo macro";
            return null;
        }

        // A flow is kept by its bare file name in Fluxos: never a path.
        private static string CleanFlowFile(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            var v = value.Trim();
            if (v.IndexOfAny(new[] { '\\', '/', ':' }) >= 0 || !v.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return "";
            var stem = Path.GetFileNameWithoutExtension(v);
            return MacroLibrary.Sanitize(stem) == stem ? v : "";
        }

        // A hand-edited or half-written file must not put the app in a state
        // the UI cannot represent.
        private Settings Sanitized()
        {
            if (RecordKey == null) RecordKey = new Hotkey(0, Keys.Scroll);
            if (PlayKey == null) PlayKey = new Hotkey(0, Keys.Pause);
            if (PlayKey2 == null) PlayKey2 = new Hotkey(0, Keys.F8);
            if (Slot1Path == null) Slot1Path = "";
            if (Slot2Path == null) Slot2Path = "";
            if (Slot1Before == null) Slot1Before = ""; if (Slot2Before == null) Slot2Before = "";
            if (Slot1Auto == null) Slot1Auto = ""; if (Slot2Auto == null) Slot2Auto = "";
            Slot1Flow = CleanFlowFile(Slot1Flow);
            Slot2Flow = CleanFlowFile(Slot2Flow);
            PreparedFlow = CleanFlowFile(PreparedFlow);
            if (SelectedSlot != 1) SelectedSlot = 0;
            if (!TwoSlots) SelectedSlot = 0;
            if (FrozenMinutes < 0) FrozenMinutes = 0;
            if (FrozenMinutes > 120) FrozenMinutes = 120;
            if (GuardAction < 0 || GuardAction > 1) GuardAction = 0;
            // An explicit Backspace/clear is meaningful. Only an absent value
            // from an older settings file receives the historical default.
            if (RecoverHotkey == null) RecoverHotkey = new Hotkey(0, Keys.Escape);
            if (Speed < 0.5) Speed = 0.5;
            if (Speed > 10) Speed = 10;
            if (LoopMode == "count") LoopMode = "time";          // cycle counting was retired; time covers it
            if (LoopMode != "time") LoopMode = "infinite";
            if (LoopCount < 1) LoopCount = 1;
            if (MaxMinutes < 1) MaxMinutes = 1;
            if (CountdownSec < 0) CountdownSec = 0;
            if (JitterPx < 0) JitterPx = 0;
            if (JitterPercent < 0) JitterPercent = 0;
            if (Opacity < 30) Opacity = 30;
            if (Opacity > 100) Opacity = 100;
            if (CompactOpacity < 30) CompactOpacity = 30;
            if (CompactOpacity > 100) CompactOpacity = 100;
            if (Corner != "stay" && Corner != "tl" && Corner != "tr" && Corner != "bl" && Corner != "br") Corner = "tr";
            if (string.IsNullOrEmpty(ThemeName)) ThemeName = "Escuro";
            if (AccentHex == null) AccentHex = "";
            if (BackgroundHex == null) BackgroundHex = "";
            if (LastMacroPath == null) LastMacroPath = "";
            if (Target != "desktop") Target = "emulator";
            if (BackgroundMode != "gradient" && BackgroundMode != "image") BackgroundMode = "color";
            if (GradientHex2 == null) GradientHex2 = "";
            if (BackgroundImagePath == null) BackgroundImagePath = "";
            if (BackgroundDim < 0) BackgroundDim = 0;
            if (BackgroundDim > 100) BackgroundDim = 100;
            if (CompactImagePath == null) CompactImagePath = "";
            if (RailMode != "pinned" && RailMode != "icons") RailMode = "hover";
            if (OpenMode != "compact" && OpenMode != "full") OpenMode = "last";
            if (DrawerTab != "details") DrawerTab = "run";
            if (GuideShows != "photo" && GuideShows != "steps") GuideShows = "both";
            if (RecordingKeepDays != 30 && RecordingKeepDays != 0) RecordingKeepDays = 7;
            KeysOverlaySize = Math.Max(60, Math.Min(160, (int)Math.Round(KeysOverlaySize / 10.0) * 10));
            if (KeysOverlayPos != "stay" && Array.IndexOf(KeysOverlayPositions, KeysOverlayPos) < 0) KeysOverlayPos = "bl";
            KeysOverlayX = Math.Max(0, Math.Min(10000, KeysOverlayX));
            KeysOverlayY = Math.Max(0, Math.Min(10000, KeysOverlayY));
            // Old settings files do not contain this field: zero means use
            // the historical opacity, while the UI never saves zero.
            if (KeysOverlayOpacity == 0) KeysOverlayOpacity = 86;
            KeysOverlayOpacity = Math.Max(30, Math.Min(100, KeysOverlayOpacity));
            // 3.5.15: an older file lacks them (null, 0): the defaults.
            if (FlowMapMode != "completo") FlowMapMode = "geral";
            FlowPaneWidth = FlowPaneWidth == 0 ? FlowPaneDefault : Math.Max(FlowPaneMin, Math.Min(FlowPaneMax, FlowPaneWidth));
            // 3.5.19: an older file has no order of use. It starts from what
            // the slots hold (the chosen one first) and remember per mode.
            bool second = SelectedSlot == 1;
            if (RecentMacros == null)
                RecentMacros = RecentList(new[] { second ? Slot2Path : Slot1Path, second ? Slot1Path : Slot2Path,
                                                  Slot1Pc, Slot1Emu, Slot1Auto, Slot2Pc, Slot2Emu, Slot2Auto, LastMacroPath },
                                          delegate(string p) { string safe; return MacroLibrary.TryNormalizeLibraryPath(p, out safe) ? safe : ""; });
            RecentFlows = RecentList(RecentFlows ?? new List<string> { second ? Slot2Flow : Slot1Flow, second ? Slot1Flow : Slot2Flow, PreparedFlow },
                                     CleanFlowFile);
            Speed = SnapSpeed(Speed);
            return this;
        }
    }
}
