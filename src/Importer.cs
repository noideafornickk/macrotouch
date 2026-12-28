using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace MacroTouch
{
    // Bringing the macros and the settings of an older copy of the app. The
    // app keeps everything beside its exe, so a new version extracted
    // somewhere else started empty, and the LEIA-ME asked people to copy the
    // Macros folder and settings.json by hand before the first open. Now the
    // first open of a copy that has nothing of its own looks for older copies
    // and offers to COPY their data; Ajuda does the same at any time. The
    // older copy is only read: nothing there is moved, changed or deleted.
    internal static class Importer
    {
        internal sealed class Source
        {
            public string Root = "";
            public string Version = "";      // "2.9.16"; empty when unknown
            public int Macros, Trashed;
            public bool HasSettings;
            public DateTime LastUsed;        // the newest of its settings and macros

            // "versão 2.9.16 em C:\...\MacroTouch (5 macros, 32 na Lixeira, com as configurações)"
            public string Describe()
            {
                var parts = new List<string>();
                parts.Add(Macros == 1 ? "1 macro" : Macros + " macros");
                if (Trashed > 0) parts.Add(Trashed + " na Lixeira");
                if (HasSettings) parts.Add("com as configurações");
                return (Version.Length > 0 ? "versão " + Version : "versão desconhecida") + " em " + Root +
                       " (" + string.Join(", ", parts.ToArray()) + ")";
            }
        }

        internal sealed class Result
        {
            public int Copied;       // macros brought (the renamed ones included)
            public int Renamed;      // brought under a new number: a different one had the name here
            public int Same;         // already here, identical
            public int Trash;        // brought into the Lixeira
            public int Icons;
            public int Flows;        // flows brought (3.2 on)
            public int FlowsSame;    // already here, identical
            public int Recordings;   // the flows' recordings brought with them (3.3 on)
            public bool Settings;         // settings.json written now (first open)
            public bool SettingsPending;  // written to take effect at the next start
            public readonly List<string> Failed = new List<string>();
            // 3.3.5: flows brought with a part left empty, its macro not
            // brought ("Rotação sem o principal Farm").
            public readonly List<string> Partial = new List<string>();
            // Macro file name there -> the name it got here, for the settings.
            public readonly Dictionary<string, string> RenamedTo = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // Only dependencies actually brought (or proven identical here).
            // A missing/failed source must never resolve to an unrelated local
            // macro/flow just because its file name happens to match.
            internal readonly Dictionary<string, string> AvailableMacros = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // Autoclick presets may be restored in slots, but cannot be a
            // finite macro dependency of a flow.
            internal readonly HashSet<string> AvailableFlowMacros = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            internal readonly Dictionary<string, string> AvailableFlows = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            public string Summary()
            {
                var sb = new StringBuilder();
                sb.Append(Copied == 1 ? "1 macro copiado" : Copied + " macros copiados");
                if (Renamed > 0) sb.Append(" (" + Renamed + " com número novo: aqui já havia um diferente com o mesmo nome)");
                if (Same > 0) sb.Append(", " + Same + (Same == 1 ? " já estava aqui" : " já estavam aqui"));
                if (Trash > 0) sb.Append(", " + Trash + " na Lixeira");
                if (Flows > 0) sb.Append(", " + (Flows == 1 ? "1 fluxo" : Flows + " fluxos"));
                if (FlowsSame > 0) sb.Append(" (" + FlowsSame + (FlowsSame == 1 ? " fluxo já estava aqui)" : " fluxos já estavam aqui)"));
                if (Recordings > 0) sb.Append(Recordings == 1 ? ", 1 gravação" : ", " + Recordings + " gravações");
                sb.Append('.');
                if (Settings) sb.Append(" As configurações vieram junto.");
                if (SettingsPending) sb.Append(" As configurações entram na próxima vez que o MacroTouch abrir.");
                if (Partial.Count > 0)
                    sb.Append(" Vieram com partes vazias (escolha os macros na página Fluxos): " + string.Join("; ", Partial.ToArray()) + ".");
                if (Failed.Count > 0)
                    sb.Append(" Não consegui copiar: " + string.Join("; ", Failed.ToArray()) + ".");
                return sb.ToString();
            }

            // Something to look at: what did not come, or came incomplete.
            public bool HasProblems { get { return Failed.Count > 0 || Partial.Count > 0; } }
        }

        public const string PendingName = "settings.importar.json";
        public const string BeforeImportName = "settings-antes-de-importar.json";

        // What the first screen says about an import done at start (or the
        // settings brought earlier from Ajuda coming into use). Null: nothing.
        internal static string StartupNote = null;
        internal static bool StartupNoteIsProblem = false;

        // For the tests: the copies "found on this PC" (null in the app). The
        // real search looks at this PC's shortcuts and Documents.
        internal static Func<List<Source>> FindForTests = null;

        public static List<Source> FindHere(string thisRoot, IEnumerable<string> runningExes)
        {
            return FindForTests != null ? FindForTests() : Find(thisRoot, runningExes);
        }

        // --- where older copies are ------------------------------------------------

        // The copies open at start (seen before they were closed), the
        // MacroTouch shortcuts on the Desktop and in the Start menu,
        // Documents\MacroTouch (where the 2.x installer put it), the folder
        // around this one and the folders beside it. Newest first.
        public static List<Source> Find(string thisRoot, IEnumerable<string> runningExes)
        {
            var places = new List<KeyValuePair<string, string>>();   // folder, the exe known to be there (or null)
            if (runningExes != null)
                foreach (var exe in runningExes) AddExe(places, exe);
            foreach (var lnk in ShortcutFiles()) AddExe(places, ResolveShortcut(lnk));
            try
            {
                places.Add(new KeyValuePair<string, string>(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MacroTouch"), null));
            }
            catch { }
            foreach (var d in Around(thisRoot)) places.Add(new KeyValuePair<string, string>(d, null));
            return Sources(places, thisRoot);
        }

        private static void AddExe(List<KeyValuePair<string, string>> places, string exe)
        {
            if (string.IsNullOrEmpty(exe)) return;
            try { places.Add(new KeyValuePair<string, string>(Path.GetDirectoryName(Path.GetFullPath(exe)), exe)); }
            catch { }
        }

        // The folder that holds this one (a new version extracted inside the
        // old one) and the folders beside it (both extracted in Downloads).
        private const int MaxNeighbours = 300;
        internal static List<string> Around(string thisRoot)
        {
            var list = new List<string>();
            try
            {
                var parent = Path.GetDirectoryName(Path.GetFullPath(thisRoot).TrimEnd('\\', '/'));
                if (string.IsNullOrEmpty(parent)) return list;
                list.Add(parent);
                var dirs = Directory.GetDirectories(parent);
                for (int i = 0; i < dirs.Length && i < MaxNeighbours; i++) list.Add(dirs[i]);
            }
            catch { }
            return list;
        }

        internal static List<Source> Sources(IEnumerable<KeyValuePair<string, string>> places, string thisRoot)
        {
            var list = new List<Source>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string me = Full(thisRoot);
            foreach (var place in places)
            {
                string root = Full(place.Key);
                if (root == null || (me != null && string.Equals(root, me, StringComparison.OrdinalIgnoreCase)) || !seen.Add(root)) continue;
                var s = SourceAt(root, place.Value, true);
                if (s != null) list.Add(s);
            }
            list.Sort(delegate(Source a, Source b) { return b.LastUsed.CompareTo(a.LastUsed); });
            return list;
        }

        // What an older copy's folder holds, or null when it is none. Found
        // by looking around, it must hold a MacroTouch exe, known by what the
        // file says about itself (as OtherCopies checks a running copy): the
        // known exe, or a MacroTouch*.exe there. A folder picked by hand only
        // needs the data. Either way there must be something to bring.
        internal static Source SourceAt(string root, string knownExe, bool requireExe)
        {
            try
            {
                root = Full(root);
                if (root == null || !Directory.Exists(root)) return null;
                // Picked by hand, the Macros folder itself: its app folder is the one above.
                if (!requireExe && string.Equals(Path.GetFileName(root), "Macros", StringComparison.OrdinalIgnoreCase) &&
                    !Directory.Exists(Path.Combine(root, "Macros")))
                    root = Path.GetDirectoryName(root);
                string version = "";
                bool isApp = false;
                var exes = new List<string>();
                if (!string.IsNullOrEmpty(knownExe)) exes.Add(knownExe);
                try { exes.AddRange(Directory.GetFiles(root, "MacroTouch*.exe")); } catch { }
                foreach (var exe in exes)
                {
                    try
                    {
                        if (!File.Exists(exe)) continue;
                        var info = FileVersionInfo.GetVersionInfo(exe);
                        if (!OtherCopies.IsMacroTouch(info.ProductName, info.OriginalFilename, info.CompanyName)) continue;
                        isApp = true;
                        version = OtherCopies.Short(info.FileVersion);
                        break;
                    }
                    catch { }
                }
                if (requireExe && !isApp) return null;
                var s = new Source { Root = root, Version = version };
                string settings = Path.Combine(root, "settings.json");
                s.HasSettings = File.Exists(settings);
                if (s.HasSettings) s.LastUsed = File.GetLastWriteTime(settings);
                string macros = Path.Combine(root, "Macros");
                if (Directory.Exists(macros))
                {
                    foreach (var f in Directory.GetFiles(macros, "*" + MacroLibrary.Extension))
                    {
                        s.Macros++;
                        var t = File.GetLastWriteTime(f);
                        if (t > s.LastUsed) s.LastUsed = t;
                    }
                    string trash = Path.Combine(macros, "Lixeira");
                    if (Directory.Exists(trash)) s.Trashed = Directory.GetFiles(trash, "*" + MacroLibrary.Extension).Length;
                }
                return s.HasSettings || s.Macros > 0 || s.Trashed > 0 ? s : null;
            }
            catch { return null; }
        }

        private static IEnumerable<string> ShortcutFiles()
        {
            var found = new List<string>();
            var folders = new[]
            {
                Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory,
                Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms
            };
            foreach (var sf in folders)
            {
                try
                {
                    string dir = Environment.GetFolderPath(sf);
                    if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                    found.AddRange(Directory.GetFiles(dir, "*MacroTouch*.lnk"));
                    foreach (var sub in Directory.GetDirectories(dir, "*MacroTouch*"))
                        found.AddRange(Directory.GetFiles(sub, "*.lnk"));
                }
                catch { }
            }
            return found;
        }

        // Where a shortcut points, through Windows' own shell object. Null:
        // not a shortcut, or not readable.
        internal static string ResolveShortcut(string lnk)
        {
            object shell = null, link = null;
            try
            {
                var type = Type.GetTypeFromProgID("WScript.Shell");
                if (type == null) return null;
                shell = Activator.CreateInstance(type);
                link = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                return link.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, link, null) as string;
            }
            catch { return null; }
            finally
            {
                if (link != null && Marshal.IsComObject(link)) Marshal.FinalReleaseComObject(link);
                if (shell != null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
            }
        }

        // A copy that has nothing of its own yet: no settings.json, none
        // waiting to come in, and no macro (not even in the Lixeira). Unknown
        // counts as not fresh: the question is never asked on a guess.
        public static bool IsFresh(string root)
        {
            try
            {
                if (File.Exists(Path.Combine(root, "settings.json")) || File.Exists(Path.Combine(root, PendingName))) return false;
                var macros = Path.Combine(root, "Macros");
                if (!Directory.Exists(macros)) return true;
                if (Directory.GetFiles(macros, "*" + MacroLibrary.Extension).Length > 0) return false;
                var trash = Path.Combine(macros, "Lixeira");
                return !Directory.Exists(trash) || Directory.GetFiles(trash, "*" + MacroLibrary.Extension).Length == 0;
            }
            catch { return false; }
        }

        // --- copying ---------------------------------------------------------------

        // Copies from `from` into this copy's folder `toRoot`: the macros, the
        // Lixeira, the games' icons, the one macro of the versions before the
        // library and, with `withSettings`, the settings (written at once on
        // a first open, `settingsNow`; otherwise kept for the next start,
        // since the open window saves its own when it closes). A macro already
        // here stays as it is: the same one is skipped, a different one by
        // the same name makes the one brought come in numbered.
        public static Result Copy(Source from, string toRoot, bool withSettings, bool settingsNow)
        {
            var r = new Result();
            string src = Full(from == null ? null : from.Root), dst = Full(toRoot);
            if (src == null || dst == null) { r.Failed.Add("pasta inválida"); return r; }
            if (string.Equals(src, dst, StringComparison.OrdinalIgnoreCase)) { r.Failed.Add("a pasta escolhida é a desta versão"); return r; }
            try
            {
                string srcMacros = Path.Combine(src, "Macros"), dstMacros = Path.Combine(dst, "Macros");
                if (Directory.Exists(srcMacros))
                {
                    Directory.CreateDirectory(dstMacros);
                    var reserved = FlowLibrary.ReferencedMacros(Path.Combine(dst, "Fluxos"));
                    foreach (var f in Files(srcMacros, "*" + MacroLibrary.Extension)) CopyMacro(f, dstMacros, r, false, reserved);
                    string srcTrash = Path.Combine(srcMacros, "Lixeira");
                    if (Directory.Exists(srcTrash))
                    {
                        string dstTrash = Path.Combine(dstMacros, "Lixeira");
                        Directory.CreateDirectory(dstTrash);
                        foreach (var f in Files(srcTrash, "*" + MacroLibrary.Extension)) CopyMacro(f, dstTrash, r, true);
                    }
                    string srcIcons = Path.Combine(srcMacros, ".icones");
                    if (Directory.Exists(srcIcons))
                    {
                        string dstIcons = Path.Combine(dstMacros, ".icones");
                        Directory.CreateDirectory(dstIcons);
                        foreach (var f in Files(srcIcons, "*.png"))
                        {
                            var to = Path.Combine(dstIcons, Path.GetFileName(f));
                            if (File.Exists(to)) continue;
                            try { File.Copy(f, to, false); r.Icons++; }
                            catch (Exception ex) { r.Failed.Add(Path.GetFileName(f) + ": " + ex.Message); }
                        }
                    }
                }
                // The flows (3.2 on), after the macros: one that uses a macro
                // brought numbered points at that number.
                string srcFlows = Path.Combine(src, "Fluxos");
                if (Directory.Exists(srcFlows)) CopyFlows(srcFlows, Path.Combine(dst, "Fluxos"), r);
                // The one macro of the versions before the library (up to 2.4).
                string legacy = Path.Combine(src, "macro.json"), legacyTo = Path.Combine(dst, "macro.json");
                if (File.Exists(legacy) && !File.Exists(legacyTo))
                {
                    try { CopyMacroFile(legacy, legacyTo, null); }
                    catch (Exception ex) { r.Failed.Add("macro.json: " + ex.Message); }
                }
                if (withSettings && File.Exists(Path.Combine(src, "settings.json"))) CopySettings(src, dst, settingsNow, r);
            }
            catch (Exception ex) { r.Failed.Add(ex.Message); }
            return r;
        }

        // Each flow as the app reads it, its macros renamed as they came in; a
        // flow already here stays, the same one is skipped, a different one
        // by the same name makes the one brought come in numbered.
        private static void CopyFlows(string fromFolder, string toFolder, Result r)
        {
            var files = Files(fromFolder, "*" + FlowLibrary.Extension);
            if (files.Length == 0) return;
            try { Directory.CreateDirectory(toFolder); }
            catch (Exception ex) { r.Failed.Add("Fluxos: " + ex.Message); return; }
            // Its recording comes along (the reactions keep their own
            // pictures; the recording is where they are cut again).
            Action<Flow> bring = delegate(Flow fl)
            {
                if (!RoundRecordings.IsValidId(fl.Recording)) return;
                string err;
                if (RoundRecordings.CopyRecording(Path.GetDirectoryName(fromFolder), Path.GetDirectoryName(toFolder), fl.Recording, out err)) r.Recordings++;
                else if (err != null) r.Failed.Add("gravação de " + fl.Name + ": " + err);
            };
            foreach (var file in files)
            {
                string name = Path.GetFileName(file);
                try
                {
                    var f = Flow.Load(file);
                    if (f == null) { r.Failed.Add(name + ": fluxo ilegível"); continue; }
                    // A macro that did not come (missing there, unreadable,
                    // empty, an autoclick, in the Lixeira) leaves its part
                    // empty: never bound to a macro here that shares its name.
                    // The rest of the flow comes, and the part is said.
                    var lacking = new List<string>();
                    if (!string.IsNullOrEmpty(f.Main) && !r.AvailableFlowMacros.Contains(f.Main))
                    {
                        lacking.Add("o macro da etapa 1, " + Path.GetFileNameWithoutExtension(f.Main));
                        f.Main = "";
                    }
                    foreach (var re in f.AllReactions())
                    {
                        if (re.Act == "macro" && !string.IsNullOrEmpty(re.Macro) && !r.AvailableFlowMacros.Contains(re.Macro))
                        {
                            lacking.Add(Path.GetFileNameWithoutExtension(re.Macro));
                            re.Macro = "";
                        }
                        // 3.5: a node's macro that did not come: a macro node
                        // "to choose" (the run refuses it), never "Só olhar".
                        if (re.Next != null && re.Next.Kind == "macro" && !string.IsNullOrEmpty(re.Next.Macro) && !r.AvailableFlowMacros.Contains(re.Next.Macro))
                        {
                            lacking.Add(Path.GetFileNameWithoutExtension(re.Next.Macro));
                            re.Next.Macro = "";
                        }
                    }
                    string partial = lacking.Count == 0 ? null
                        : Path.GetFileNameWithoutExtension(name) + " sem " + string.Join(", ", lacking.ToArray()) + " (não veio)";
                    f.RetargetAll(r.AvailableMacros);
                    string stem = Path.GetFileNameWithoutExtension(name);
                    string to = Path.Combine(toFolder, name);
                    if (File.Exists(to))
                    {
                        if (SameFlow(f, to))
                        {
                            r.FlowsSame++; r.AvailableFlows[name] = Path.GetFileName(to); bring(f);
                            if (partial != null) r.Partial.Add(partial);
                            continue;
                        }
                        string free = null;
                        for (int n = 2; n < 100000 && free == null; n++)
                        {
                            string c = Path.Combine(toFolder, Numbered(stem, n) + FlowLibrary.Extension);
                            if (!File.Exists(c)) free = c;
                            else if (SameFlow(f, c)) { free = ""; r.FlowsSame++; r.AvailableFlows[name] = Path.GetFileName(c); bring(f); }
                        }
                        if (free == "") { if (partial != null) r.Partial.Add(partial); continue; }
                        if (free == null) throw new IOException("não há nome livre");
                        to = free;
                        f.Name = Path.GetFileNameWithoutExtension(free);
                    }
                    f.Save(to);
                    r.Flows++;
                    r.AvailableFlows[name] = Path.GetFileName(to);
                    bring(f);
                    if (partial != null) r.Partial.Add(partial);
                }
                catch (Exception ex) { r.Failed.Add(name + ": " + ex.Message); }
            }
        }

        private static bool SameFlow(Flow f, string path)
        {
            try
            {
                var other = Flow.Load(path);
                if (other == null) return false;
                var a = f.Clone();
                a.Name = other.Name;
                var ser = Flow.NewSerializer();
                return JsonCanon.OfText(ser, a.ToJson()) == JsonCanon.OfText(ser, other.ToJson());
            }
            catch { return false; }
        }

        private static string[] Files(string folder, string pattern)
        {
            try { return Directory.GetFiles(folder, pattern); }
            catch { return new string[0]; }
        }

        private static void CopyMacro(string file, string toFolder, Result r, bool trash, HashSet<string> reserved = null)
        {
            string name = Path.GetFileName(file);
            try
            {
                string to = Path.Combine(toFolder, name);
                bool exists = File.Exists(to);
                if (exists || (reserved != null && reserved.Contains(name)))
                {
                    // The same macro, even written again here since (running it
                    // saves it: the bytes change, the macro does not). Compared
                    // by bytes only, the second import brought it numbered.
                    if (exists && (SameBytes(file, to) || SameMacro(file, to))) { r.Same++; RememberAvailableMacro(file, to, r, trash); return; }
                    // Brought before under a number (Ajuda used twice): the
                    // same one, not a third copy.
                    string twin = NumberedTwin(file, toFolder, Path.GetFileNameWithoutExtension(name));
                    if (twin != null)
                    {
                        r.Same++;
                        if (!trash) r.RenamedTo[name] = Path.GetFileName(twin);
                        RememberAvailableMacro(file, twin, r, trash);
                        return;
                    }
                    // A different one by that name here: the one brought gets
                    // the next free number, inside the file too, so the list
                    // does not show two of the same name.
                    string free = FreeName(toFolder, Path.GetFileNameWithoutExtension(name), reserved);
                    to = Path.Combine(toFolder, free + MacroLibrary.Extension);
                    CopyMacroFile(file, to, free);
                    r.Renamed++;
                    if (!trash) r.RenamedTo[name] = Path.GetFileName(to);
                }
                else CopyMacroFile(file, to, null);
                if (trash) r.Trash++; else r.Copied++;
                RememberAvailableMacro(file, to, r, trash);
            }
            catch (Exception ex) { r.Failed.Add(name + ": " + ex.Message); }
        }

        // Only flow rounds are transferred. The chosen photo belongs to
        // the macro itself, but its gallery is private to the source copy.
        private static void CopyMacroFile(string file, string to, string newName)
        {
            Macro m;
            try { m = Macro.Load(file); }
            catch (IOException) { throw; }
            catch (UnauthorizedAccessException) { throw; }
            catch { m = null; }
            if (m == null || (newName == null && string.IsNullOrEmpty(m.FrameRecordingId)))
            {
                File.Copy(file, to, false);
                return;
            }
            if (newName != null) m.Name = newName;
            m.FrameRecordingId = "";
            m.SaveNew(to);
        }

        private static void RememberAvailableMacro(string source, string target, Result r, bool trash)
        {
            if (trash) return;
            try
            {
                var from = Macro.Load(source);
                var to = Macro.Load(target);
                if (from != null && to != null && !from.IsEmpty && !to.IsEmpty &&
                    string.IsNullOrEmpty(from.ValidationWarning) && string.IsNullOrEmpty(to.ValidationWarning) && SameContent(from, to))
                {
                    r.AvailableMacros[Path.GetFileName(source)] = Path.GetFileName(target);
                    if (!from.IsAutoClick && !to.IsAutoClick) r.AvailableFlowMacros.Add(Path.GetFileName(source));
                }
            }
            catch { } // The original is still copied as data; no flow may run it.
        }

        private static bool SameBytes(string a, string b)
        {
            try
            {
                if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
                var x = File.ReadAllBytes(a);
                var y = File.ReadAllBytes(b);
                if (x.Length != y.Length) return false;
                for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
                return true;
            }
            catch { return false; }
        }

        // Two files holding the same macro, whatever their names (all else
        // equal, as the app reads them).
        private static bool SameMacro(string a, string b)
        {
            try
            {
                var x = Macro.Load(a);
                var y = Macro.Load(b);
                return x != null && y != null && SameContent(x, y);
            }
            catch { return false; }
        }

        private static bool SameContent(Macro mine, Macro other)
        {
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            string kept = mine.Name, frames = mine.FrameRecordingId;
            mine.Name = other.Name;
            mine.FrameRecordingId = other.FrameRecordingId;
            try { return JsonCanon.Same(ser, mine, other); }
            finally { mine.Name = kept; mine.FrameRecordingId = frames; }
        }

        // "Nome 2", "Nome 3"... already here holding this very macro under its
        // numbered name (all else equal). Null: none. The names are made the
        // way FreeName makes them: a long name is cut to fit its number, and
        // looked for by its full stem the numbered copy was never found (each
        // import brought one more).
        private static string NumberedTwin(string file, string folder, string stem)
        {
            Macro mine;
            try { mine = Macro.Load(file); } catch { return null; }
            if (mine == null) return null;
            int looked = 0, missing = 0;
            for (int n = 2; n < 100000 && looked < 50 && missing < 20; n++)
            {
                string c = Path.Combine(folder, Numbered(stem, n) + MacroLibrary.Extension);
                if (!File.Exists(c)) { missing++; continue; }
                missing = 0;
                looked++;
                try
                {
                    var other = Macro.Load(c);
                    if (other != null && SameContent(mine, other)) return c;
                }
                catch { }
            }
            return null;
        }

        // "Nome 2", "Nome 3"...: the first number free in `folder`, the way
        // the library numbers a repeated name.
        private static string FreeName(string folder, string stem, HashSet<string> reserved)
        {
            for (int n = 2; n < 100000; n++)
            {
                string candidate = Numbered(stem, n);
                string file = candidate + MacroLibrary.Extension;
                if ((reserved == null || !reserved.Contains(file)) && !File.Exists(Path.Combine(folder, file))) return candidate;
            }
            throw new IOException("não há nome livre para " + stem);
        }

        // The name numbered `n`, cut so that name and number fit 60 characters.
        internal static string Numbered(string stem, int n)
        {
            string baseName = MacroLibrary.Sanitize(stem);
            string suffix = " " + n;
            int room = Math.Max(1, 60 - suffix.Length);
            return (baseName.Length > room ? baseName.Substring(0, room).TrimEnd() : baseName) + suffix;
        }

        // The settings, with their paths made this copy's: a macro of the old
        // copy's folder is named as it is here (numbered, when it came in
        // numbered); a picture that lived in the old copy's folder is copied
        // along. Everything else, keys and window and looks, comes as it was.
        // The file is read as plain data, so a setting this version does not
        // know is carried and not dropped.
        private static void CopySettings(string src, string dst, bool now, Result r)
        {
            try
            {
                string json = File.ReadAllText(Path.Combine(src, "settings.json"), Encoding.UTF8);
                var ser = new JavaScriptSerializer();
                var data = ser.Deserialize<Dictionary<string, object>>(json);
                if (data == null) throw new InvalidDataException("o settings.json de lá está vazio");
                foreach (var key in new List<string>(data.Keys))
                {
                    var value = data[key] as string;
                    if (!string.IsNullOrEmpty(value)) data[key] = Rebase(key, value, src, dst, r);
                    else if ((key == "RecentMacros" || key == "RecentFlows") && data[key] is System.Collections.IEnumerable)
                        data[key] = RebaseRecent(key, (System.Collections.IEnumerable)data[key], r);
                }
                string target = Path.Combine(dst, now ? "settings.json" : PendingName);
                if (now && File.Exists(target)) { r.Failed.Add("settings.json: esta versão já tem configurações próprias"); return; }
                WriteWhole(target, ser.Serialize(data));
                if (now) r.Settings = true; else r.SettingsPending = true;
            }
            catch (Exception ex) { r.Failed.Add("settings.json: " + ex.Message); }
        }

        // 3.5.19: Trocar's order of use names what came along, as it is named
        // here; what did not come is left out, quietly (it is only an order,
        // and a file of the same name here may be another one).
        private static List<string> RebaseRecent(string key, System.Collections.IEnumerable items, Result r)
        {
            var list = new List<string>();
            foreach (var item in items)
            {
                var value = item as string;
                if (string.IsNullOrEmpty(value)) continue;
                string brought;
                try
                {
                    if (key == "RecentFlows")
                    {
                        if (r.AvailableFlows.TryGetValue(Flow.CleanFileName(value), out brought)) list.Add(brought);
                    }
                    else if (r.AvailableMacros.TryGetValue(Path.GetFileName(value.Replace('/', '\\')), out brought))
                        list.Add(Path.Combine("Macros", brought));
                }
                catch (ArgumentException) { }   // not a file name at all: left out like any other
            }
            return list;
        }

        private static readonly string[] PictureKeys = { "BackgroundImagePath", "CompactImagePath" };

        private static string Rebase(string key, string value, string src, string dst, Result r)
        {
            try
            {
                if (key == "Slot1Flow" || key == "Slot2Flow")
                {
                    string brought;
                    if (r.AvailableFlows.TryGetValue(Flow.CleanFileName(value), out brought)) return brought;
                    r.Failed.Add(key + ": fluxo não trazido; o Controle não aponta mais para ele, para não usar outro daqui");
                    return "";
                }
                string normal = value.Replace('/', '\\');
                string rel = null;
                string prefix = src.TrimEnd('\\') + "\\";
                if (Path.IsPathRooted(normal))
                {
                    string full = Path.GetFullPath(normal);
                    if (full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) rel = full.Substring(prefix.Length);
                }
                else if (normal.IndexOf('\\') >= 0 || normal.EndsWith(MacroLibrary.Extension, StringComparison.OrdinalIgnoreCase))
                    rel = normal;
                if (rel == null) return value;   // outside the old copy: stays where it points

                if (Array.IndexOf(PictureKeys, key) >= 0)
                {
                    // Stored whole: copied beside this exe, and pointed at there.
                    string from = Path.Combine(src, rel), to = Path.GetFullPath(Path.Combine(dst, rel));
                    if (!to.StartsWith(dst.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return value;
                    if (File.Exists(from) && !File.Exists(to))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        File.Copy(from, to, false);
                    }
                    return File.Exists(to) ? to : value;
                }

                // A macro of the library: named as it came in.
                string dir = Path.GetDirectoryName(rel) ?? "";
                string file = Path.GetFileName(rel);
                string renamed;
                if (string.Equals(dir, "Macros", StringComparison.OrdinalIgnoreCase))
                {
                    if (r.AvailableMacros.TryGetValue(file, out renamed)) rel = Path.Combine("Macros", renamed);
                    else
                    {
                        r.Failed.Add(key + ": macro não trazido; a referência foi removida para não usar outro daqui");
                        return "";
                    }
                }
                return rel;
            }
            catch { return value; }
        }

        // Written whole or not at all: a half-written settings file would be
        // read as broken at the next start.
        private static void WriteWhole(string target, string text)
        {
            string tmp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, text, new UTF8Encoding(false));
                if (File.Exists(target)) File.Replace(tmp, target, null);
                else File.Move(tmp, target);
                tmp = null;
            }
            finally
            {
                if (tmp != null) try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }

        // Settings brought from Ajuda take their place at the next start,
        // before anything reads them (the window saves its own when it closes
        // and would have written over them). The ones they replace are kept
        // beside them. Returns what to tell the person, or null.
        public static string ApplyPending(string root, out bool problem)
        {
            problem = false;
            string pending = Path.Combine(root, PendingName);
            if (!File.Exists(pending)) return null;
            string settings = Path.Combine(root, "settings.json");
            try
            {
                if (File.Exists(settings))
                {
                    File.Copy(settings, Path.Combine(root, BeforeImportName), true);
                    File.Replace(pending, settings, null);
                    return "As configurações trazidas da outra versão estão em uso. As que estavam aqui ficaram em " + BeforeImportName + ".";
                }
                File.Move(pending, settings);
                return "As configurações trazidas da outra versão estão em uso.";
            }
            catch (Exception ex)
            {
                problem = true;
                return "Não consegui pôr em uso as configurações trazidas da outra versão (" + ex.Message.Trim() + "). " +
                       "Elas continuam em " + PendingName + " e entram na próxima vez que o MacroTouch abrir.";
            }
        }

        // The first open of a copy with nothing of its own: when an older copy
        // is found, `ask` puts the question (true: copy). Returns the note for
        // the first screen, or null when nothing was asked or it was declined.
        public static string FirstOpen(string root, IEnumerable<string> runningExes, Func<string, bool> ask, out bool problem)
        {
            problem = false;
            if (!IsFresh(root)) return null;
            var found = FindHere(root, runningExes);
            if (found.Count == 0) return null;
            var best = found[0];
            var sb = new StringBuilder();
            sb.Append("Encontrei outra cópia do MacroTouch neste PC: ").Append(best.Describe()).Append('.');
            if (found.Count > 1) sb.Append("\n(Há mais ").Append(found.Count - 1).Append(found.Count == 2 ? " cópia" : " cópias")
                                  .Append("; a de uso mais recente é esta.)");
            sb.Append("\n\nCopiar os macros").Append(best.HasSettings ? " e as configurações (teclas, janela, aparência e o que está no Controle)" : "")
              .Append(" para esta versão? Nada é movido nem apagado: a outra cópia continua funcionando como está.")
              .Append("\n\nDá para fazer isso depois também, em Ajuda > Trazer de outra versão.");
            if (!ask(sb.ToString())) return null;
            var r = Copy(best, root, true, true);
            problem = r.HasProblems;
            return "Trazido da " + best.Describe() + ": " + r.Summary() + " A outra cópia continua como estava.";
        }

        // A drive's root keeps its backslash: "E:" alone is the current folder
        // on E: (wherever a file dialog left it), not the root. An exe at the
        // root of a pen drive wrote its Macros there, and a copy at C:\X took
        // "C:" for another copy (the current folder: this one).
        internal static string Full(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            try
            {
                string full = Path.GetFullPath(path);
                string root = Path.GetPathRoot(full);
                string trimmed = full.TrimEnd('\\', '/');
                return !string.IsNullOrEmpty(root) && trimmed.Length <= root.TrimEnd('\\', '/').Length ? root : trimmed;
            }
            catch { return null; }
        }
    }
}
