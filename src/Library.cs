using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;

namespace MacroTouch
{
    // One line of the macro list: what the app knows about a saved recording
    // without opening it again.
    public class LibraryEntry
    {
        public string Path = "";
        public string Name = "";
        public string Target = "emulator";
        public int Steps;
        public string Resolution = "";
        public int CycleMs;
        public DateTime Saved;
        public bool Broken;
        public string AppName = "";
        public string AppProcess = "";
        public string AppExe = "";
        public bool IsAutoClick;
        public int IntervalMs;
        public bool InTrash;
        public string CoordinateMode = "";
        // 3.2: a flow shown among the macros (Trocar). Path is the flow's
        // file; Target, AppName and the icon come from its main macro.
        public bool IsFlow;
        public bool FlowReady;
        public string FlowMain = "";          // the main macro's path
        // 3.5.19: the macro files a flow uses, the main first; Trocar lists
        // them under the flow. Null for a macro.
        public List<string> FlowMacros;
        public int Reactions;
        public int Stages;
        // Optional, local-only organization metadata; legacy files stay visible.
        public string OriginFlowPath = "";
        public bool VisibleInMacros = true;

        // An old recording on screen pixels: it only hits with the window
        // where it was when recorded.
        public bool FixedPositions
        {
            get { return IsDesktop && !IsAutoClick && Steps > 0 && CoordinateMode != "window" && CoordinateMode != "client"; }
        }

        // Playable: a recording with steps, or an auto-clicker.
        public bool Usable { get { return !Broken && (IsFlow ? FlowReady : (Steps > 0 || IsAutoClick)); } }
        public bool IsDesktop { get { return Target == "desktop"; } }
        public string TargetLabel { get { return IsDesktop ? "Tela do PC" : "Emulador"; } }
        public string WhereLabel { get { return IsFlow && string.IsNullOrEmpty(Target) ? "Fluxo a configurar" : IsDesktop && AppName.Length > 0 ? AppName : TargetLabel; } }
        public Image Icon { get { return MacroLibrary.IconFor(IsDesktop ? AppProcess : "", AppExe); } }

        // "Roblox · 5 passos · ontem", the line under the name.
        public string Summary()
        {
            if (Broken) return "arquivo ilegível";
            return WhereLabel + " · " + ContentLabel() + " · " + WhenLabel();
        }

        public string ContentLabel()
        {
            if (IsFlow) return "fluxo · " + (Reactions == 1 ? "1 reação" : Reactions + " reações");
            if (IsAutoClick)
                return "autoclique a cada " + (IntervalMs >= 1000
                    ? (IntervalMs / 1000.0).ToString("0.#").Replace('.', ',') + " s" : IntervalMs + " ms");
            return Steps + (Steps == 1 ? " passo" : " passos");
        }

        public string WhenLabel()
        {
            var today = DateTime.Now.Date;
            var day = Saved.Date;
            if (day == today) return "hoje";
            if (day == today.AddDays(-1)) return "ontem";
            if ((today - day).TotalDays < 7) return (int)(today - day).TotalDays + " dias";
            return Saved.ToString("dd/MM");
        }
    }

    // Every recording lives in one folder the app owns, named by the user.
    // No sub-folders on purpose: folders are what made recordings go missing
    // in the tool this replaces. Removing a macro moves it to Lixeira instead
    // of deleting it.
    // A file held for a moment (an antivirus scanning it, OneDrive syncing,
    // the Explorer's preview) is tried again a few times before a move, a
    // replace or a delete is called failed. Saving, renaming, sending to the
    // Lixeira and restoring used to fail at the first refusal.
    internal static class FileRetry
    {
        internal static int Attempts = 5;
        internal static int DelayMs = 100;

        public static void Run(Action act)
        {
            for (int attempt = 1; ; attempt++)
            {
                try { act(); return; }
                catch (Exception ex)
                {
                    if (attempt >= Attempts || !Transient(ex)) throw;
                }
                System.Threading.Thread.Sleep(DelayMs);
            }
        }

        // Held, not wrong: a sharing, lock or access refusal (and File.Replace's
        // ways of saying the file is held). Anything else will not pass on a
        // later try: a missing file or folder, a path too long, a cloud file
        // that cannot be fetched offline, a network gone. Tried again, each of
        // those cost 400 ms more per file on the window's thread (a OneDrive
        // folder offline froze the list for seconds).
        internal static bool Transient(Exception ex)
        {
            if (ex is UnauthorizedAccessException) return true;
            if (!(ex is IOException) || ex is FileNotFoundException || ex is DirectoryNotFoundException || ex is PathTooLongException) return false;
            var w = ex.InnerException as System.ComponentModel.Win32Exception;
            int code = w != null ? w.NativeErrorCode : ex.HResult & 0xFFFF;
            return Array.IndexOf(HeldCodes, code) >= 0;
        }

        // Access denied, sharing and lock violations, a mapped section open,
        // and ReplaceFile's three "could not swap" answers.
        private static readonly int[] HeldCodes = { 5, 32, 33, 1224, 1175, 1176, 1177 };

        // A Win32 failure as the exception Run knows: sharing, lock and access
        // refusals are "held"; the rest is not.
        public static Exception FromWin32(int error)
        {
            var w = new System.ComponentModel.Win32Exception(error);
            return Array.IndexOf(HeldCodes, error) >= 0 ? (Exception)new IOException(w.Message, w) : w;
        }
    }

    public static class MacroLibrary
    {
        public const string Extension = ".json";
        public static string LastError { get; private set; }

        public static string Dir { get { return Path.Combine(Settings.Dir, "Macros"); } }
        public static string TrashDir { get { return Path.Combine(Dir, "Lixeira"); } }

        // Slot files are always direct children of this app's Macros folder.
        // Imports are copied here; arbitrary absolute/UNC/traversal paths from
        // settings must never become files the normal editor overwrites.
        public static bool TryNormalizeLibraryPath(string path, out string normalized)
        {
            normalized = "";
            if (string.IsNullOrWhiteSpace(path)) return false;
            try
            {
                var full = Path.GetFullPath(path);
                var root = Path.GetFullPath(Dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!string.Equals(Path.GetDirectoryName(full), root, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(Path.GetExtension(full), Extension, StringComparison.OrdinalIgnoreCase)) return false;
                if (Directory.Exists(root) && IsRedirecting(root)) return false;
                if (File.Exists(full) && IsRedirecting(full)) return false;
                normalized = full;
                return true;
            }
            catch { return false; }
        }

        // OneDrive and other sync clients mark every file and folder they
        // manage as a reparse point. Rejecting the attribute itself rejected
        // whole libraries kept in a synced Desktop or Documents: nothing could
        // be saved, and the unsaved slot then blocked every other action.
        // What confinement is about is REDIRECTION: symbolic links and
        // junctions are "name surrogates" (they point at another path);
        // sync placeholders are not. Unknown state is treated as redirecting.
        internal static bool IsRedirecting(string path)
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(path); }
            catch { return true; }
            if ((attributes & FileAttributes.ReparsePoint) == 0) return false;
            uint tag;
            return !TryReparseTag(path, out tag) || IsNameSurrogate(tag);
        }

        internal static bool IsNameSurrogate(uint reparseTag)
        {
            return (reparseTag & 0x20000000u) != 0;   // IsReparseTagNameSurrogate
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WIN32_FIND_DATA
        {
            public uint dwFileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime, ftLastAccessTime, ftLastWriteTime;
            public uint nFileSizeHigh, nFileSizeLow;
            public uint dwReserved0;   // the reparse tag when the entry is a reparse point
            public uint dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string cAlternateFileName;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindFirstFile(string fileName, out WIN32_FIND_DATA data);

        [DllImport("kernel32.dll")]
        private static extern bool FindClose(IntPtr handle);

        private static bool TryReparseTag(string path, out uint tag)
        {
            tag = 0;
            WIN32_FIND_DATA data;
            var handle = FindFirstFile(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), out data);
            if (handle == new IntPtr(-1)) return false;
            try
            {
                if ((data.dwFileAttributes & (uint)FileAttributes.ReparsePoint) == 0) return false;
                tag = data.dwReserved0;
                return true;
            }
            finally { FindClose(handle); }
        }

        private static string RequireLibraryPath(string path)
        {
            string safe;
            if (!TryNormalizeLibraryPath(path, out safe))
                throw new InvalidDataException("O caminho do macro não pertence à pasta Macros.");
            return safe;
        }

        public static void Ensure()
        {
            try { if (!Directory.Exists(Dir)) Directory.CreateDirectory(Dir); }
            catch { }
        }

        // A folder that has never been created is empty. An inaccessible
        // folder is unknown (Directory.Exists hides access failures).
        internal static string[] LibraryFiles(string folder, string extension)
        {
            try
            {
                var attributes = File.GetAttributes(folder);
                if ((attributes & FileAttributes.Directory) == 0 || IsRedirecting(folder))
                    throw new IOException("A pasta não está disponível ou leva para outro lugar.");
                if ((folder == TrashDir && IsRedirecting(Dir)) ||
                    (folder == FlowLibrary.TrashDir && IsRedirecting(FlowLibrary.Dir)))
                    throw new IOException("A pasta da Lixeira leva para outro lugar.");
            }
            catch (FileNotFoundException) { return new string[0]; }
            catch (DirectoryNotFoundException) { return new string[0]; }
            return Directory.GetFiles(folder, "*" + extension);
        }

        public static List<LibraryEntry> All()
        {
            List<LibraryEntry> list;
            string error;
            if (TryAll(out list, out error)) return list;
            throw new IOException(error);
        }

        public static bool TryAll(out List<LibraryEntry> list, out string error)
        {
            list = new List<LibraryEntry>();
            error = null;
            try
            {
                foreach (var path in LibraryFiles(Dir, Extension))
                    list.Add(Describe(path));
                list.Sort(delegate(LibraryEntry a, LibraryEntry b) { return b.Saved.CompareTo(a.Saved); });
                AutomationCatalog.Annotate(list);
                return true;
            }
            catch (Exception ex)
            {
                list = null;
                error = "Não consegui ler a pasta de macros. " + ex.Message;
                return false;
            }
        }

        public static LibraryEntry Describe(string path)
        {
            var e = new LibraryEntry { Path = path, Name = Path.GetFileNameWithoutExtension(path) };
            if (IsRedirecting(path)) { e.Broken = true; return e; }
            try { e.Saved = File.GetLastWriteTime(path); }
            catch { e.Saved = DateTime.MinValue; }
            try
            {
                var m = Macro.Load(path);
                if (m == null) { e.Broken = true; return e; }
                if (!string.IsNullOrEmpty(m.Name)) e.Name = m.Name;
                e.Target = m.Target;
                e.Steps = m.Steps.Count;
                e.Resolution = m.Resolution;
                e.CycleMs = m.CycleMs(m.Speed);
                e.AppName = m.AppName;
                e.AppProcess = m.AppProcess;
                e.AppExe = m.AppExe;
                e.IsAutoClick = m.IsAutoClick;
                e.IntervalMs = m.IntervalMs;
                e.CoordinateMode = m.CoordinateMode ?? "";
            }
            catch { e.Broken = true; }
            return e;
        }

        // --- Lixeira -------------------------------------------------------

        private static void RequireTrashFolder()
        {
            if (!Directory.Exists(TrashDir) || IsRedirecting(Settings.Dir) || IsRedirecting(Dir) || IsRedirecting(TrashDir))
                throw new InvalidDataException("A Lixeira dos macros não está disponível ou leva para outro lugar.");
        }

        private static string RequireTrashPath(string path)
        {
            RequireTrashFolder();
            var full = Path.GetFullPath(path);
            if (!string.Equals(Path.GetDirectoryName(full), Path.GetFullPath(TrashDir), StringComparison.OrdinalIgnoreCase) ||
                Flow.CleanFileName(Path.GetFileName(full)) != Path.GetFileName(full) ||
                !string.Equals(Path.GetExtension(full), Extension, StringComparison.OrdinalIgnoreCase) ||
                (File.Exists(full) && IsRedirecting(full)))
                throw new InvalidDataException("O arquivo não pertence à Lixeira dos macros ou leva para outro lugar.");
            return full;
        }

        // What the Lixeira and Gravar de novo set aside, newest first.
        public static List<LibraryEntry> Trashed()
        {
            List<LibraryEntry> list;
            string error;
            if (TryTrashed(out list, out error)) return list;
            LastError = error;
            return new List<LibraryEntry>();
        }

        public static bool TryTrashed(out List<LibraryEntry> list, out string error)
        {
            LastError = error = null;
            list = new List<LibraryEntry>();
            try
            {
                foreach (var path in LibraryFiles(TrashDir, Extension))
                {
                    try
                    {
                        var e = Describe(RequireTrashPath(path));
                        e.InTrash = true;
                        list.Add(e);
                    }
                    catch (Exception ex) { LastError = ex.Message; }
                }
            }
            catch (Exception ex)
            {
                list = null;
                LastError = error = "Não consegui ler a Lixeira de macros. " + ex.Message;
                return false;
            }
            list.Sort(delegate(LibraryEntry a, LibraryEntry b) { return b.Saved.CompareTo(a.Saved); });
            return true;
        }

        // A display name alone cannot reclaim another macro's missing path.
        // Only Trash and BackupCopy append suffixes to the original filename.
        internal static bool MatchesTrashOrigin(string path, string name)
        {
            string original = Sanitize(name);
            string file = Path.GetFileNameWithoutExtension(path);
            if (string.IsNullOrEmpty(file) || !file.StartsWith(original, StringComparison.OrdinalIgnoreCase))
                return false;
            if (file.Length == original.Length) return true;
            return System.Text.RegularExpressions.Regex.IsMatch(file.Substring(original.Length),
                @"\A (?:\d{4}-\d{2}-\d{2} \d{6}|\(antes de regravar \d{2}-\d{2} \d{2}h\d{2}m\d{2}\.\d{3}(?: [0-9a-f]{8})?\))\z");
        }

        // Back into the list under its own name, numbered if the name is
        // taken again by now. Returns the new path, or null.
        public static string Restore(string trashPath)
        {
            LastError = null;
            try
            {
                var safe = RequireTrashPath(trashPath);
                var m = Macro.Load(safe);
                if (m == null) return null;
                var stem = string.IsNullOrEmpty(m.Name) ? Path.GetFileNameWithoutExtension(safe) : m.Name;
                // Only restoring the original name can reconnect a flow to a
                // missing dependency. A numbered fallback is a fresh name.
                var made = MatchesTrashOrigin(safe, stem) && !File.Exists(PathFor(stem))
                    ? SaveAtName(m, Sanitize(stem)) : Save(m, stem);
                AutomationCatalog.CopyMacroClassification(safe, made);
                // Back in the library already: a copy the Lixeira cannot let go
                // of (held) stays there, and the restore still counts. It used
                // to say "não consegui restaurar" with the automation restored.
                try { FileRetry.Run(delegate { File.Delete(safe); }); }
                catch { }
                return made;
            }
            catch (Exception ex) { LastError = ex.Message; return null; }
        }

        // The one operation that really deletes. Only reachable from the
        // Lixeira view, behind a confirmation.
        public static bool DeleteForever(string trashPath)
        {
            LastError = null;
            try
            {
                var safe = RequireTrashPath(trashPath);
                FileRetry.Run(delegate { File.Delete(safe); });
                return true;
            }
            catch (Exception ex) { LastError = ex.Message; return false; }
        }

        public static int TrashCount()
        {
            LastError = null;
            int count = 0;
            try
            {
                foreach (var path in LibraryFiles(TrashDir, Extension))
                    try { RequireTrashPath(path); count++; }
                    catch (Exception ex) { LastError = ex.Message; }
            }
            catch (Exception ex) { LastError = ex.Message; }
            return count;
        }

        public static int EmptyTrash()
        {
            int n = 0;
            var entries = Trashed();
            string refused = LastError;
            foreach (var e in entries)
                if (DeleteForever(e.Path)) n++;
                else refused = LastError ?? refused;
            LastError = refused;
            return n;
        }

        // --- names ---------------------------------------------------------

        // A name the file system will accept. Everything it rejects becomes a
        // space, so "Peixe / noite" saves instead of failing.
        public static string Sanitize(string name)
        {
            if (name == null) name = "";
            var bad = Path.GetInvalidFileNameChars();
            var chars = name.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (Array.IndexOf(bad, chars[i]) >= 0 || chars[i] < ' ') chars[i] = ' ';
            var clean = new string(chars).Trim();
            while (clean.Contains("  ")) clean = clean.Replace("  ", " ");
            clean = clean.TrimEnd('.');
            if (clean.Length > 60) clean = clean.Substring(0, 60).Trim();
            if (clean.Length == 0) clean = "Macro";

            // Windows treats these basenames as devices even when an extension
            // follows ("CON.json" is still CON). Turn them into ordinary,
            // readable filenames instead of letting Rename/Save fail later.
            var stem = clean;
            int dot = stem.IndexOf('.');
            if (dot >= 0) stem = stem.Substring(0, dot);
            stem = stem.TrimEnd(' ', '.');
            var upper = stem.ToUpperInvariant();
            bool numberedDevice = upper.Length == 4 &&
                                  (upper.StartsWith("COM", StringComparison.Ordinal) || upper.StartsWith("LPT", StringComparison.Ordinal)) &&
                                  upper[3] >= '1' && upper[3] <= '9';
            if (upper == "CON" || upper == "PRN" || upper == "AUX" || upper == "NUL" ||
                upper == "CLOCK$" || upper == "CONIN$" || upper == "CONOUT$" || numberedDevice)
            {
                // The word goes into the part Windows reads, before the first
                // dot: added at the end, "con.2" became "con.2 macro", still CON.
                string tail = dot >= 0 ? clean.Substring(dot) : "";
                clean = stem + " macro" + tail;
                if (clean.Length > 60) clean = clean.Substring(0, 60).TrimEnd(' ', '.');
            }
            return clean;
        }

        // Never silently overwrites a different recording: a repeated name
        // gets a number, the way Windows does it.
        public static string UniqueName(string name, string ignorePath)
        {
            var reserved = FlowLibrary.ReferencedMacros(FlowLibrary.Dir);
            if (!string.IsNullOrEmpty(ignorePath)) reserved.Remove(Path.GetFileName(ignorePath));
            return UniqueName(name, ignorePath, reserved);
        }

        private static string UniqueName(string name, string ignorePath, HashSet<string> reserved)
        {
            var baseName = Sanitize(name);
            var candidate = baseName;
            long n = 2;
            while (Taken(candidate, ignorePath) || (reserved != null && reserved.Contains(Path.GetFileName(PathFor(candidate)))))
            {
                var suffix = " " + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
                // PathFor sanitizes to 60 characters too. Appending after a
                // 60-character basename used to have the number truncated,
                // so every candidate still pointed at the original and Save
                // eventually overwrote it. Reserve room for the suffix first.
                int room = Math.Max(1, 60 - suffix.Length);
                var stem = baseName.Length > room ? baseName.Substring(0, room).TrimEnd() : baseName;
                candidate = stem + suffix;
                n++;
                if (n == long.MaxValue)
                    throw new IOException("Não há nome de arquivo livre para este macro.");
            }
            return candidate;
        }

        private static bool Taken(string name, string ignorePath)
        {
            var path = PathFor(name);
            if (!File.Exists(path)) return false;
            return string.IsNullOrEmpty(ignorePath) ||
                   !string.Equals(Path.GetFullPath(path), Path.GetFullPath(ignorePath), StringComparison.OrdinalIgnoreCase);
        }

        public static string PathFor(string name)
        {
            return Path.Combine(Dir, Sanitize(name) + Extension);
        }

        // What a fresh recording is called before the user renames it. A macro
        // with no name is a macro that gets lost.
        public static string Suggest(Macro m)
        {
            if (m != null && m.IsAutoClick)
                return m.IsBound ? "Autoclique " + m.AppName : "Autoclique";
            var stem = m != null && m.IsDesktop ? "Tela do PC" : "Emulador";
            return stem + " " + DateTime.Now.ToString("dd-MM HH'h'mm");
        }

        // A snapshot under a new name; the original stays where it is.
        public static string SaveCopy(Macro m, string name)
        {
            return Save(m.Clone(), name);
        }

        internal static string SaveRecovered(Macro copy, string name, string original)
        {
            // The original can reappear. A copy must not take its place,
            // even if the user typed the exact name of the missing file.
            var reserved = FlowLibrary.ReferencedMacros(FlowLibrary.Dir);
            reserved.Add(Path.GetFileName(original));
            return Save(copy, name, reserved);
        }

        // An unreadable flow prevents us from proving that a name is free.
        // Keep a portable copy outside the folders used for name resolution.
        internal static string SaveStepDraft(Macro draft, out bool inLibrary)
        {
            var copy = draft.Clone();
            string name = "Rascunho " + draft.Name;
            copy.FrameRecordingId = "";
            try
            {
                inLibrary = true;
                return SaveImported(copy, name);
            }
            catch (Exception)
            {
                inLibrary = false;
                string dir = Path.Combine(Settings.Dir, "Rascunhos");
                Directory.CreateDirectory(dir);
                if (IsRedirecting(dir)) throw new IOException("A pasta de rascunhos está redirecionada.");
                copy.Name = Sanitize(name);
                copy.AppExe = "";
                string path = Path.Combine(dir, copy.Name + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + Extension);
                copy.SaveNew(path);
                return path;
            }
        }

        // --- writing -------------------------------------------------------

        public static string Save(Macro m, string name)
        {
            return Save(m, name, FlowLibrary.ReferencedMacros(FlowLibrary.Dir));
        }

        internal static string SaveImported(Macro m, string name, HashSet<string> reserved = null)
        {
            return reserved == null ? Save(m, name) : Save(m, name, reserved);
        }

        private static string Save(Macro m, string name, HashSet<string> reserved)
        {
            return SaveAtName(m, UniqueName(name, null, reserved));
        }

        private static string SaveAtName(Macro m, string name)
        {
            Ensure();
            m.Name = name;
            var path = RequireLibraryPath(PathFor(m.Name));
            AutomationCatalog.ForgetFreshName(path);
            m.SaveNew(path);
            return path;
        }

        // Saves over the file it came from, keeping its name.
        public static void SaveOver(Macro m, string path)
        {
            Ensure();
            if (string.IsNullOrEmpty(path)) return;
            m.SaveEdited(RequireLibraryPath(path));
        }

        public static string Rename(string path, string newName)
        {
            Macro saved;
            return Rename(path, newName, out saved);
        }

        internal static string Rename(string path, string newName, out Macro saved)
        {
            LastError = null;
            try
            {
                path = RequireLibraryPath(path);
                var m = Macro.Load(path);
                if (m == null) throw new InvalidDataException("O arquivo do macro não pôde ser lido.");
                if (m.IsRecovered) throw new InvalidDataException(Macro.RecoveryHint);
                m.Name = UniqueName(newName, path);
                var target = PathFor(m.Name);
                saved = m;
                // A free basename can still carry the classification of a
                // different macro sent to Lixeira. Clear it before creating
                // the destination; a failed catalog write leaves both files
                // and all flow references untouched.
                if (string.Equals(Path.GetFullPath(target), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                    m.SaveEdited(path);
                else
                {
                    AutomationCatalog.ForgetFreshName(target);
                    saved = m.Clone();
                    saved.SaveNew(target);
                    // Keep the old macro until all flows follow the new name.
                    // On a failed/partial rollback either reference must work.
                    try { FlowLibrary.RetargetMacro(path, target); }
                    catch (Exception ex)
                    {
                        throw new IOException("O nome não foi trocado. O macro original e a cópia \"" + m.Name +
                                              "\" foram mantidos na Biblioteca. " + ex.Message, ex);
                    }
                    try { AutomationCatalog.CopyMacroClassification(path, target); }
                    catch (Exception ex)
                    {
                        throw new IOException("O novo nome foi salvo e os fluxos o acompanham, mas a organização da Biblioteca não pôde ser atualizada. Os dois macros foram mantidos. " + ex.Message, ex);
                    }
                    try
                    {
                        m.CheckSource(path);
                        FileRetry.Run(delegate { File.Delete(path); });
                    }
                    catch (Exception ex)
                    {
                        throw new IOException("A cópia com o novo nome foi criada e os fluxos a acompanham, mas não consegui remover o arquivo antigo. Os dois macros foram mantidos.", ex);
                    }
                }
                return target;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                throw;
            }
        }

        public static string Duplicate(string path)
        {
            path = RequireLibraryPath(path);
            var m = Macro.Load(path);
            if (m == null) return null;
            return Save(m, (string.IsNullOrEmpty(m.Name) ? Path.GetFileNameWithoutExtension(path) : m.Name) + " cópia");
        }

        // Removing never deletes: the file moves to Lixeira, so a wrong click
        // costs a trip to the folder and not the recording.
        public static bool Trash(string path)
        {
            LastError = null;
            try
            {
                path = RequireLibraryPath(path);
                if (!File.Exists(path)) return false;
                if (!Directory.Exists(TrashDir)) Directory.CreateDirectory(TrashDir);
                if (IsRedirecting(TrashDir)) throw new IOException("A Lixeira leva para outro lugar.");
                var dest = Path.Combine(TrashDir, Path.GetFileName(path));
                if (File.Exists(dest))
                    dest = Path.Combine(TrashDir, Path.GetFileNameWithoutExtension(path) + " " +
                                        DateTime.Now.ToString("yyyy-MM-dd HHmmss") + Extension);
                AutomationCatalog.CopyMacroClassification(path, dest);
                FileRetry.Run(delegate { File.Move(path, dest); });
                return true;
            }
            catch (Exception ex) { LastError = ex.Message; return false; }
        }

        // Keeps the previous take before a re-record writes over it, so
        // "Gravar de novo" on the wrong macro costs a trip to Lixeira, not the
        // recording.
        public static bool BackupCopy(string path)
        {
            LastError = null;
            try
            {
                path = RequireLibraryPath(path);
                if (!File.Exists(path))
                    throw new FileNotFoundException("O macro original não foi encontrado para criar o backup.", path);
                if (!Directory.Exists(TrashDir)) Directory.CreateDirectory(TrashDir);
                var dest = Path.Combine(TrashDir, Path.GetFileNameWithoutExtension(path) +
                    " (antes de regravar " + DateTime.Now.ToString("dd-MM HH'h'mm'm'ss.fff") + ")" + Extension);
                if (File.Exists(dest))
                    dest = Path.Combine(TrashDir, Path.GetFileNameWithoutExtension(path) +
                        " (antes de regravar " + DateTime.Now.ToString("dd-MM HH'h'mm'm'ss.fff") + " " +
                        Guid.NewGuid().ToString("N").Substring(0, 8) + ")" + Extension);
                File.Copy(path, dest, false);
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return false;
            }
        }

        // --- app icons ----------------------------------------------------

        // Each program's icon is pulled from its executable once and kept as
        // a small PNG in the library, so a macro still shows its game after
        // being sent to a PC where the game lives somewhere else.
        public static string IconsDir { get { return Path.Combine(Dir, ".icones"); } }
        private static readonly Dictionary<string, Image> IconCache = new Dictionary<string, Image>();

        private static string IconPath(string process)
        {
            return Path.Combine(IconsDir, Sanitize(process) + ".png");
        }

        public static void StoreIcon(string process, string exePath)
        {
            try
            {
                string safeExe;
                if (string.IsNullOrEmpty(process) ||
                    !Macro.TryNormalizeLocalExecutablePath(exePath, out safeExe) || !File.Exists(safeExe)) return;
                if (!Directory.Exists(IconsDir)) Directory.CreateDirectory(IconsDir);
                var target = IconPath(process);
                if (File.Exists(target)) return;
                using (var ico = Icon.ExtractAssociatedIcon(safeExe))
                using (var big = new Icon(ico, 32, 32))
                using (var bmp = big.ToBitmap())
                    bmp.Save(target, System.Drawing.Imaging.ImageFormat.Png);
                IconCache.Remove(process.ToLowerInvariant());
            }
            catch { }
        }

        // The cached PNG, or the executable's own icon when the PNG is
        // missing but the program is here, or null.
        public static Image IconFor(string process, string exePath)
        {
            if (string.IsNullOrEmpty(process)) return null;
            var key = process.ToLowerInvariant();
            Image img;
            if (IconCache.TryGetValue(key, out img)) return img;
            img = null;
            try
            {
                var path = IconPath(process);
                if (File.Exists(path)) img = Image.FromStream(new MemoryStream(File.ReadAllBytes(path)));
                else
                {
                    string safeExe;
                    if (Macro.TryNormalizeLocalExecutablePath(exePath, out safeExe) && File.Exists(safeExe))
                    {
                        StoreIcon(process, safeExe);
                        if (File.Exists(path)) img = Image.FromStream(new MemoryStream(File.ReadAllBytes(path)));
                    }
                }
            }
            catch { img = null; }
            IconCache[key] = img;
            return img;
        }

        // --- observation log ------------------------------------------------

        public static string WatchDir { get { return Path.Combine(Dir, ".observacao"); } }

        // Nobody should have to clean up after the app: notes older than a week
        // go by themselves, at start-up.
        public static void SweepWatchLogs()
        {
            try
            {
                if (!Directory.Exists(WatchDir)) return;
                var cutoff = DateTime.Now.AddDays(-7);
                foreach (var path in Directory.GetFiles(WatchDir, "*.txt"))
                {
                    try { if (File.GetLastWriteTime(path) < cutoff) File.Delete(path); }
                    catch { }
                }
            }
            catch { }
        }

        public static void OpenFolder()
        {
            Ensure();
            try { System.Diagnostics.Process.Start("explorer.exe", "\"" + Dir + "\""); }
            catch { }
        }
    }
}
