using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace MacroTouch
{
    // A saved flow as the lists show it.
    public class FlowEntry
    {
        public string Path;
        public string Name;
        public string Recording = "";
        public string Main;              // the main macro's file name ("" when none)
        public string MainName;          // its name as the library shows it
        public bool MainMissing;         // named, but not in the library
        public string Target = "";       // "desktop" | "emulator" from the main macro; "" unknown
        public string AppName = "";
        public string AppProcess = "";
        public string AppExe = "";
        public int Reactions;
        public int Stages;               // 3.6: the macros it goes through, the first included
        public int Checked;
        public int Bad;
        public int MissingImages;
        public bool Broken;
        public DateTime Saved;
        // 3.5.19: the macro files it uses, the main first (Flow.MacroNames).
        public List<string> Macros = new List<string>();

        public bool IsDesktop { get { return Target == "desktop"; } }
        public bool Usable { get { return !Broken && !MainMissing && !string.IsNullOrEmpty(Main); } }

        public string Summary()
        {
            if (Broken) return "arquivo ilegível";
            var sb = new StringBuilder();
            sb.Append(string.IsNullOrEmpty(Main) ? "sem o primeiro macro" : (MainMissing ? MainName + " (sumiu)" : MainName));
            sb.Append(" · ").Append(Reactions).Append(Reactions == 1 ? " reação" : " reações");
            return sb.ToString();
        }
    }

    // Where flows live: a folder of their own beside Macros, never inside it
    // (the library lists every .json there as a macro). Same rules as the
    // macro library: one flat folder, names that are also file names, a
    // Lixeira for what is removed.
    public static class FlowLibrary
    {
        public const string Extension = ".json";
        public const string BundleExtension = ".mtfluxo";

        public static string Dir { get { return Path.Combine(Settings.Dir, "Fluxos"); } }
        public static string TrashDir { get { return Path.Combine(Dir, "Lixeira"); } }

        public static string LastError { get; private set; }

        public static void Ensure()
        {
            if (!Directory.Exists(Dir)) Directory.CreateDirectory(Dir);
        }

        public static List<FlowEntry> All()
        {
            List<FlowEntry> list;
            string error;
            if (TryAll(out list, out error)) return list;
            throw new IOException(error);
        }

        public static bool TryAll(out List<FlowEntry> list, out string error)
        {
            list = new List<FlowEntry>();
            error = null;
            try
            {
                foreach (var path in MacroLibrary.LibraryFiles(Dir, Extension))
                    list.Add(Describe(path));
            }
            catch (Exception ex)
            {
                list = null;
                error = "Não consegui ler a pasta de fluxos. " + ex.Message;
                return false;
            }
            list.Sort(delegate(FlowEntry a, FlowEntry b) { return b.Saved.CompareTo(a.Saved); });
            return true;
        }

        public static FlowEntry Describe(string path)
        {
            var e = new FlowEntry { Path = path, Name = System.IO.Path.GetFileNameWithoutExtension(path) };
            if (MacroLibrary.IsRedirecting(path)) { e.Broken = true; return e; }
            try
            {
                e.Saved = File.GetLastWriteTime(path);
                var f = Flow.Load(path);
                if (f == null) { e.Broken = true; return e; }
                if (!string.IsNullOrEmpty(f.Name)) e.Name = f.Name;
                e.Main = f.Main;
                e.Recording = f.Recording;
                e.Macros = f.MacroNames();
                e.Reactions = f.AllReactions().Count;
                e.Stages = new FlowPlaces(f, "").Stages;
                e.Checked = f.CheckedCount;
                e.Bad = f.BadCount;
                e.MissingImages = f.MissingImages;
                e.MainName = string.IsNullOrEmpty(f.Main) ? "" : System.IO.Path.GetFileNameWithoutExtension(f.Main);
                var mainPath = MacroPath(f.Main);
                var m = mainPath != null && File.Exists(mainPath) ? SafeLoadMacro(mainPath) : null;
                if (!string.IsNullOrEmpty(f.Main) && m == null) e.MainMissing = true;
                if (m != null)
                {
                    if (!string.IsNullOrEmpty(m.Name)) e.MainName = m.Name;
                    e.Target = m.Target;
                    e.AppName = m.AppName;
                    e.AppProcess = m.AppProcess;
                    e.AppExe = m.AppExe;
                }
            }
            catch { e.Broken = true; }
            return e;
        }

        // The flows as the Trocar list shows them, among the macros. One whose
        // main macro is unknown (none chosen, or gone) has no mode to be
        // listed under: it is fixed on the Fluxos page.
        public static List<LibraryEntry> AsLibraryEntries() { return AsGroups().FindAll(Choosable); }

        // A flow goes in a slot once its main macro says where it plays.
        internal static bool Choosable(LibraryEntry flow) { return !string.IsNullOrEmpty(flow.Target); }

        // 3.5.19: every readable flow, for holding its macros in a list (the
        // ones not Choosable, or not chosen in that list, only hold them). One
        // with no main macro yet has macros to hold too.
        public static List<LibraryEntry> AsGroups()
        {
            string error;
            return AsGroups(out error);
        }

        public static List<LibraryEntry> AsGroups(out string error)
        {
            var list = new List<LibraryEntry>();
            List<FlowEntry> flows;
            // Grouping is optional decoration in the macro picker. The
            // actual macro list remains usable when grouping is unavailable.
            if (!TryAll(out flows, out error)) return list;
            foreach (var f in flows)
                if (!f.Broken) list.Add(AsEntry(f));
            return list;
        }

        private static LibraryEntry AsEntry(FlowEntry f)
        {
            return new LibraryEntry
            {
                Path = f.Path,
                Name = f.Name,
                IsFlow = true,
                FlowReady = f.Usable,
                FlowMain = MacroPath(f.Main) ?? "",
                FlowMacros = new List<string>(f.Macros),
                Reactions = f.Reactions,
                Target = f.Target ?? "",
                AppName = f.AppName ?? "",
                AppProcess = f.AppProcess ?? "",
                AppExe = f.AppExe ?? "",
                Saved = f.Saved
            };
        }

        // The management library also shows empty/broken flows: editing or
        // removing them does not require the stricter execution picker gate.
        internal static List<LibraryEntry> ManagementEntries(bool trash)
        {
            List<LibraryEntry> result;
            string error;
            if (TryManagementEntries(trash, out result, out error)) return result;
            throw new IOException(error);
        }

        internal static bool TryManagementEntries(bool trash, out List<LibraryEntry> result, out string error)
        {
            result = new List<LibraryEntry>();
            error = null;
            var folder = trash ? TrashDir : Dir;
            try
            {
                foreach (var path in MacroLibrary.LibraryFiles(folder, Extension))
                {
                    var f = Describe(path);
                    result.Add(new LibraryEntry
                    {
                        Path = f.Path, Name = f.Name, IsFlow = true, InTrash = trash,
                        Broken = f.Broken, FlowReady = f.Usable, FlowMain = MacroPath(f.Main) ?? "",
                        FlowMacros = new List<string>(f.Macros),
                        Reactions = f.Reactions, Stages = f.Stages, Target = f.Target ?? "", AppName = f.AppName ?? "",
                        AppProcess = f.AppProcess ?? "", AppExe = f.AppExe ?? "", Saved = f.Saved
                    });
                }
            }
            catch (Exception ex)
            {
                result = null;
                error = (trash ? "Não consegui ler a Lixeira de fluxos. " : "Não consegui ler a pasta de fluxos. ") + ex.Message;
                return false;
            }
            result.Sort(delegate(LibraryEntry a, LibraryEntry b) { return b.Saved.CompareTo(a.Saved); });
            return true;
        }

        private static string RequireTrashPath(string path)
        {
            var full = System.IO.Path.GetFullPath(path);
            if (!string.Equals(System.IO.Path.GetDirectoryName(full), System.IO.Path.GetFullPath(TrashDir), StringComparison.OrdinalIgnoreCase) ||
                Flow.CleanFileName(System.IO.Path.GetFileName(full)) != System.IO.Path.GetFileName(full) ||
                !string.Equals(System.IO.Path.GetExtension(full), Extension, StringComparison.OrdinalIgnoreCase) ||
                !Directory.Exists(TrashDir) || MacroLibrary.IsRedirecting(Dir) || MacroLibrary.IsRedirecting(TrashDir) ||
                (File.Exists(full) && MacroLibrary.IsRedirecting(full)))
                throw new InvalidDataException("O arquivo não pertence à Lixeira dos fluxos.");
            return full;
        }

        internal static string Restore(string trashPath)
        {
            LastError = null;
            try
            {
                var safe = RequireTrashPath(trashPath);
                var flow = Flow.Load(safe);
                if (flow == null) throw new InvalidDataException("O fluxo está ilegível.");
                Ensure();
                flow.Name = UniqueName(string.IsNullOrEmpty(flow.Name) ? System.IO.Path.GetFileNameWithoutExtension(safe) : flow.Name, null);
                var made = PathFor(flow.Name);
                // Unlike a new unrelated flow, restoring the original is
                // allowed to revive the classifications bearing its old name.
                flow.Save(made);
                try { FileRetry.Run(delegate { File.Delete(safe); }); } catch { }
                return made;
            }
            catch (Exception ex) { LastError = ex.Message; return null; }
        }

        internal static bool DeleteForever(string trashPath)
        {
            LastError = null;
            try { var safe = RequireTrashPath(trashPath); FileRetry.Run(delegate { File.Delete(safe); }); return true; }
            catch (Exception ex) { LastError = ex.Message; return false; }
        }

        private static Macro SafeLoadMacro(string path)
        {
            try { return Macro.Load(path); } catch { return null; }
        }

        // A flow file of this folder: a direct child, .json, no link.
        public static bool TryNormalizeFlowPath(string path, out string normalized)
        {
            normalized = null;
            if (string.IsNullOrWhiteSpace(path)) return false;
            try
            {
                var full = System.IO.Path.GetFullPath(path);
                var parent = System.IO.Path.GetDirectoryName(full);
                if (!string.Equals(parent, System.IO.Path.GetFullPath(Dir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.Equals(System.IO.Path.GetExtension(full), Extension, StringComparison.OrdinalIgnoreCase)) return false;
                if (MacroLibrary.IsRedirecting(Dir) || (File.Exists(full) && MacroLibrary.IsRedirecting(full))) return false;
                normalized = full;
                return true;
            }
            catch { return false; }
        }

        public static string PathFor(string name)
        {
            return System.IO.Path.Combine(Dir, MacroLibrary.Sanitize(name) + Extension);
        }

        public static string UniqueName(string name, string ignorePath)
        {
            var baseName = MacroLibrary.Sanitize(string.IsNullOrWhiteSpace(name) ? "Fluxo" : name);
            var candidate = baseName;
            for (int n = 2; Taken(candidate, ignorePath); n++)
            {
                if (n > 100000) throw new IOException("Não há nome de arquivo livre para este fluxo.");
                candidate = Importer.Numbered(baseName, n);
            }
            return candidate;
        }

        private static bool Taken(string name, string ignorePath)
        {
            var path = PathFor(name);
            if (!File.Exists(path)) return false;
            return string.IsNullOrEmpty(ignorePath) ||
                   !string.Equals(System.IO.Path.GetFullPath(path), System.IO.Path.GetFullPath(ignorePath), StringComparison.OrdinalIgnoreCase);
        }

        // A new file with a free name; returns its path. `f.Name` becomes it.
        public static string Save(Flow f, string name)
        {
            Ensure();
            f.Name = UniqueName(name, null);
            string path;
            if (!TryNormalizeFlowPath(PathFor(f.Name), out path)) throw new IOException("A pasta do fluxo não está disponível.");
            AutomationCatalog.ForgetFreshFlowName(path);
            f.SaveNew(path);
            return path;
        }

        public static void SaveOver(Flow f, string path)
        {
            string full;
            if (!TryNormalizeFlowPath(path, out full)) throw new InvalidDataException("O caminho do fluxo não pertence à pasta Fluxos.");
            Ensure();
            f.Save(full);
        }

        public static string Rename(string path, string newName)
        {
            LastError = null;
            try
            {
                string full;
                if (!TryNormalizeFlowPath(path, out full)) throw new InvalidDataException("O caminho do fluxo não pertence à pasta Fluxos.");
                var f = Flow.Load(full);
                if (f == null) throw new InvalidDataException("Não consegui ler o fluxo.");
                f.Name = UniqueName(newName, full);
                var to = PathFor(f.Name);
                // Renaming into a removed flow's free basename is a new
                // occupant, not restoration of that previous flow. Its old
                // origins must not suddenly hide shared/legacy macros.
                if (!string.Equals(System.IO.Path.GetFullPath(to), full, StringComparison.OrdinalIgnoreCase))
                    AutomationCatalog.ForgetFreshFlowName(to);
                f.Save(to);
                if (!string.Equals(System.IO.Path.GetFullPath(to), full, StringComparison.OrdinalIgnoreCase))
                {
                    try { AutomationCatalog.RenameFlow(full, to); }
                    catch (Exception ex)
                    {
                        throw new IOException("A cópia com o novo nome foi salva, mas não consegui atualizar a organização da Biblioteca. Os dois fluxos foram mantidos. " + ex.Message, ex);
                    }
                    try { FileRetry.Run(delegate { File.Delete(full); }); }
                    catch (Exception ex)
                    {
                        throw new IOException("O novo nome e a organização foram salvos, mas o arquivo antigo não pôde ser removido. Os dois fluxos foram mantidos. " + ex.Message, ex);
                    }
                }
                return to;
            }
            catch (Exception ex) { LastError = ex.Message; throw; }
        }

        public static bool Trash(string path)
        {
            LastError = null;
            try
            {
                string full;
                if (!TryNormalizeFlowPath(path, out full) || !File.Exists(full)) return false;
                Directory.CreateDirectory(TrashDir);
                if (MacroLibrary.IsRedirecting(TrashDir)) throw new IOException("A Lixeira dos fluxos leva para outro lugar.");
                var dest = System.IO.Path.Combine(TrashDir, System.IO.Path.GetFileName(full));
                if (File.Exists(dest))
                    dest = System.IO.Path.Combine(TrashDir, System.IO.Path.GetFileNameWithoutExtension(full) + " " +
                           DateTime.Now.ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture) + Extension);
                FileRetry.Run(delegate { File.Move(full, dest); });
                return true;
            }
            catch (Exception ex) { LastError = ex.Message; return false; }
        }

        // ---- the macros a flow uses: file names in the Macros folder ----

        // The full path of a macro a flow names, or null for a name that is
        // not a plain file of the library.
        public static string MacroPath(string macroFile)
        {
            var clean = Flow.CleanFileName(macroFile);
            if (clean.Length == 0) return null;
            var path = System.IO.Path.Combine(MacroLibrary.Dir, clean);
            string normalized;
            return MacroLibrary.TryNormalizeLibraryPath(path, out normalized) ? normalized : null;
        }

        // The file name a flow uses for a macro of the library, or null.
        public static string MacroFileOf(string macroPath)
        {
            string normalized;
            if (string.IsNullOrEmpty(macroPath) || !MacroLibrary.TryNormalizeLibraryPath(macroPath, out normalized)) return null;
            return System.IO.Path.GetFileName(normalized);
        }

        // The flows that use this macro (as main or as an answer).
        public static List<FlowEntry> UsersOf(string macroPath)
        {
            List<FlowEntry> result;
            string error;
            if (TryUsersOf(macroPath, out result, out error)) return result;
            throw new IOException(error);
        }

        // An absent dependency is still spoken for. Do not fill it with
        // someone else's commands on creation, copy, rename or import,
        // even in a restorable flow.
        internal static HashSet<string> ReferencedMacros(string flowsDir)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var folder in new[] { flowsDir, Path.Combine(flowsDir, "Lixeira") })
                foreach (var path in MacroLibrary.LibraryFiles(folder, Extension))
                {
                    var flow = MacroLibrary.IsRedirecting(path) ? null : Flow.Load(path);
                    if (flow == null)
                        throw new IOException("Não consegui conferir os macros do fluxo “" + Path.GetFileNameWithoutExtension(path) + "”.");
                    names.UnionWith(flow.MacroNames());
                }
            return names;
        }

        public static bool TryUsersOf(string macroPath, out List<FlowEntry> result, out string error)
        {
            error = null;
            result = null;
            var file = MacroFileOf(macroPath);
            if (file == null) { error = "Não consegui conferir o caminho do macro."; return false; }
            List<FlowEntry> all;
            if (!TryAll(out all, out error)) return false;
            var found = new List<FlowEntry>();
            foreach (var e in all)
            {
                if (e.Broken)
                {
                    error = "Não consegui conferir os usos do macro. O fluxo “" + e.Name + "” está ilegível.";
                    return false;
                }
                if (e.Macros.Exists(name => string.Equals(name, file, StringComparison.OrdinalIgnoreCase))) found.Add(e);
            }
            result = found;
            return true;
        }

        // The flows waiting for a macro of the Lixeira: they keep pointing at
        // it, and Restaurar brings it back under its name. None while a macro
        // of that name is in the library (they run that one).
        public static List<FlowEntry> WaitingFor(string trashPath)
        {
            List<FlowEntry> result;
            string error;
            if (TryWaitingFor(trashPath, out result, out error)) return result;
            throw new IOException(error);
        }

        public static bool TryWaitingFor(string trashPath, out List<FlowEntry> result, out string error)
        {
            error = null;
            result = null;
            string stem = null;
            try
            {
                var m = Macro.Load(trashPath);
                if (m != null && !string.IsNullOrEmpty(m.Name)) stem = m.Name;
            }
            catch (Exception ex) { error = "Não consegui ler o macro da Lixeira. " + ex.Message; return false; }
            if (stem == null) stem = System.IO.Path.GetFileNameWithoutExtension(trashPath ?? "");
            if (string.IsNullOrEmpty(stem)) { error = "Não consegui identificar o macro da Lixeira."; return false; }
            string back;
            try
            {
                back = MacroLibrary.PathFor(stem);
                if (!MacroLibrary.MatchesTrashOrigin(trashPath, stem) || System.IO.File.Exists(back))
                {
                    result = new List<FlowEntry>();
                    return true;
                }
            }
            catch (Exception ex) { error = ex.Message; return false; }
            return TryUsersOf(back, out result, out error);
        }

        private sealed class RetargetEdit
        {
            public string Path;
            public string Name;
            public byte[] Before;
            public byte[] After;
            public Flow Changed;
        }

        // Fault injection at the actual write boundary; null in production.
        internal static Action<string, bool> BeforeRetargetWriteForTests = null;

        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static byte[] ReadFlowBytes(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (fs.Length > Flow.MaxFlowFileBytes) throw new InvalidDataException("O arquivo de fluxo ultrapassa o limite de tamanho.");
                var bytes = new byte[(int)fs.Length];
                int read = 0;
                while (read < bytes.Length)
                {
                    int n = fs.Read(bytes, read, bytes.Length - read);
                    if (n == 0) throw new EndOfStreamException("O fluxo mudou durante a leitura.");
                    read += n;
                }
                return bytes;
            }
        }

        private static void RestoreFlowBytes(string path, byte[] bytes)
        {
            var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
                FileRetry.Run(delegate { File.Replace(tmp, path, null, true); });
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }

        // Both macro names must remain available until every dependent flow
        // has been updated. A failed write rolls back completed writes; an
        // incomplete rollback is reported, never hidden. The caller keeps
        // both macro files on failure, so either reference still resolves.
        public static List<string> RetargetMacro(string fromPath, string toPath)
        {
            var changed = new List<string>();
            var from = MacroFileOf(fromPath);
            if (from == null) throw new InvalidDataException("O macro original não pertence à Biblioteca.");
            var to = toPath == null ? null : MacroFileOf(toPath);
            if (toPath != null && to == null) throw new InvalidDataException("O novo nome do macro não pertence à Biblioteca.");
            var edits = new List<RetargetEdit>();
            // All() deliberately tolerates unreadable files for a list. A
            // rename cannot: an unreadable file may depend on the old name.
            foreach (var dir in new[] { Dir, TrashDir })
            {
                foreach (var path in MacroLibrary.LibraryFiles(dir, Extension))
                {
                    if (MacroLibrary.IsRedirecting(path)) throw new IOException("O fluxo leva para outro lugar: " + path);
                    byte[] before = ReadFlowBytes(path);
                    Flow f;
                    // 3.5: a damaged one says which it is, and why.
                    try { f = Flow.FromJson(new UTF8Encoding(false, true).GetString(before).TrimStart('\uFEFF')); }
                    catch (InvalidDataException ex)
                    {
                        throw new InvalidDataException("Não consegui conferir as dependências do fluxo " + System.IO.Path.GetFileName(path) + ": " + ex.Message, ex);
                    }
                    if (f == null) throw new InvalidDataException("Não consegui conferir as dependências do fluxo: " + System.IO.Path.GetFileName(path));
                    if (!f.Retarget(from, to)) continue;
                    if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
                        throw new IOException("O fluxo está somente leitura: " + System.IO.Path.GetFileName(path));
                    edits.Add(new RetargetEdit { Path = path, Name = f.Name, Before = before, Changed = f,
                                               After = Encoding.UTF8.GetBytes(f.ToJson()) });
                }
            }
            var written = new List<RetargetEdit>();
            try
            {
                foreach (var e in edits)
                {
                    if (!SameBytes(ReadFlowBytes(e.Path), e.Before))
                        throw new IOException("O fluxo mudou durante a renomeação: " + System.IO.Path.GetFileName(e.Path));
                    if (BeforeRetargetWriteForTests != null) BeforeRetargetWriteForTests(e.Path, false);
                    e.Changed.Save(e.Path);
                    written.Add(e);
                    changed.Add(e.Name);
                }
            }
            catch (Exception ex)
            {
                var failed = new List<string>();
                for (int i = written.Count - 1; i >= 0; i--)
                {
                    var e = written[i];
                    try
                    {
                        if (!SameBytes(ReadFlowBytes(e.Path), e.After))
                            throw new IOException("o fluxo mudou depois da atualização");
                        if (BeforeRetargetWriteForTests != null) BeforeRetargetWriteForTests(e.Path, true);
                        RestoreFlowBytes(e.Path, e.Before);
                    }
                    catch { failed.Add(System.IO.Path.GetFileName(e.Path)); }
                }
                throw new IOException("Não consegui atualizar todos os fluxos: " + ex.Message +
                    (failed.Count == 0 ? " As referências anteriores foram preservadas."
                     : " Não consegui restaurar: " + string.Join(", ", failed.ToArray()) + ". Eles podem usar o novo nome; mantenha os dois macros."), ex);
            }
            return changed;
        }

        // ---- export and import: one file with the flow and its macros ----

        private const int MaxBundleBytes = 96 * 1024 * 1024;

        private static JavaScriptSerializer BundleSerializer()
        {
            return new JavaScriptSerializer { MaxJsonLength = MaxBundleBytes, RecursionLimit = 100 };
        }

        // The flow and a copy of every macro it uses (their program paths
        // blanked, as a macro export does). Missing macros are left out and
        // named in `missing`.
        public static string ExportBundle(Flow flow, out List<string> missing)
        {
            string ignored;
            return ExportBundle(flow, out missing, out ignored);
        }

        public static string ExportBundle(Flow flow, out List<string> missing, out string imageSummary)
        {
            missing = new List<string>();
            var macros = new Dictionary<string, string>();
            int references = 0, crops = 0, cameras = 0;
            foreach (var file in flow.MacroNames())
            {
                var path = MacroPath(file);
                var m = path == null ? null : SafeLoadMacro(path);
                if (m == null) { missing.Add(file); continue; }
                var copy = m.Clone();
                copy.AppExe = "";
                copy.FrameRecordingId = "";
                if (copy.VisualReference != null) references++;
                if (copy.Camera != null) cameras++;
                foreach (var step in copy.Steps) if (step != null && step.HasFind) crops++;
                // As its file is written: a macro with keys keeps them out of
                // Steps, so an older version reads nothing to play, not clicks.
                macros[file] = copy.ToJson();
            }
            // The recording stays on this PC: the file carries the flow and
            // its macros, whose reactions keep their own pictures.
            var sent = flow.Clone();
            sent.Recording = "";
            sent.LastRehearsal = "";
            if (sent.MainReference != null) references++;
            foreach (var node in sent.AllNodes()) if (node.VisualReference != null) references++;
            foreach (var r in sent.AllReactions())
            {
                r.ClearCheck();
                r.SourceRecording = "";
                r.SourceMs = -1;
                if (r.VisualReference != null) references++;
                crops += r.Images.Count;
            }
            imageSummary = "Recortes para reconhecimento: " + crops + ". Fotos de referência: " + references + "." +
                (cameras == 0 ? "" : " Perfis de câmera com imagens: " + cameras + ".") +
                " As fotos da rodada e os resultados dos testes ficam neste PC.";
            var bundle = new Dictionary<string, object>
            {
                { "MacroTouchFluxo", 1 },
                { "Flow", sent.ToJson() },
                { "Macros", macros }
            };
            return BundleSerializer().Serialize(bundle);
        }

        public class ImportResult
        {
            public string FlowPath;
            public string FlowName;
            public int MacrosAdded;
            public int MacrosSame;
            public List<string> Renamed = new List<string>();   // "old → new"
            // 3.3.5: the parts whose macro did not come usable in the file,
            // as said to the person ("primeiro macro: **Farm** (não veio no
            // arquivo)"). Those parts came in empty.
            public List<string> Missing = new List<string>();
            public bool MainMissing;
            public string FirstMissingReaction;   // its id: "Resolver agora" opens its list
        }

        // Adds the bundle's flow to Fluxos and its macros to Macros. A macro
        // already here with the same content is reused; a different one with
        // the same name gets a numbered name, and the flow is pointed at it.
        // A damaged file is refused whole. A macro that did not come usable is
        // not: the flow comes in with that part empty, never pointed at a
        // macro of this PC that happens to share the name, and the part is
        // named in Missing (3.3.5; the 3.3.4 refused the whole file).
        // The reactions whose macro did not come usable get it empty, and are
        // said. The raw ones are lined up with what Sanitized kept (nulls out,
        // the main's first ones up to the limit). 3.5: a node's macro the same
        // (it stays a macro node "to choose", never "Só olhar"), and each
        // node's reactions, level by level.
        private static void EmptyMissing(Flow flow, List<Reaction> kept, List<Reaction> rawList, int limit,
                                         Dictionary<string, Macro> incoming, Dictionary<string, string> unusable, ImportResult result)
        {
            var raws = new List<Reaction>();
            if (rawList != null)
                foreach (var rr in rawList)
                {
                    if (rr == null) continue;
                    if (raws.Count >= limit) break;
                    raws.Add(rr);
                }
            for (int i = 0; i < kept.Count && i < raws.Count; i++)
            {
                var r = kept[i];
                var raw = raws[i];
                string name = flow.DisplayNameOf(r).Replace("*", "");
                string rawMacro = raw.Act == "macro" && raw.Macro != null ? raw.Macro : "";
                if (r.Act == "macro" && rawMacro.Length > 0 && !incoming.ContainsKey(rawMacro))
                {
                    r.Macro = "";
                    if (result.FirstMissingReaction == null) result.FirstMissingReaction = r.Id;
                    result.Missing.Add("reação \"" + name + "\": **" + Shown(rawMacro) + "** (" + WhyMissing(rawMacro, unusable) + ")");
                }
                if (r.Next == null || raw.Next == null) continue;
                string rawNode = raw.Next.Kind != "watch" && raw.Next.Macro != null ? raw.Next.Macro : "";
                if (r.Next.Kind == "macro" && rawNode.Length > 0 && !incoming.ContainsKey(rawNode))
                {
                    r.Next.Macro = "";
                    if (result.FirstMissingReaction == null) result.FirstMissingReaction = r.Id;
                    result.Missing.Add("para onde a reação \"" + name + "\" passa: **" + Shown(rawNode) + "** (" + WhyMissing(rawNode, unusable) + ")");
                }
                EmptyMissing(flow, r.Next.Reactions, raw.Next.Reactions, int.MaxValue, incoming, unusable, result);
            }
        }

        public static ImportResult ImportBundle(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException("O arquivo está vazio.");
            if (Encoding.UTF8.GetByteCount(text) > MaxBundleBytes) throw new InvalidDataException("O arquivo é grande demais.");
            // The parser's own words (in English) never reach the person.
            Dictionary<string, object> root;
            try { root = BundleSerializer().DeserializeObject(text) as Dictionary<string, object>; }
            catch (Exception ex) { throw new InvalidDataException("Não é um fluxo exportado pelo MacroTouch.", ex); }
            object version, flowJson, macrosObj;
            if (root == null || !root.TryGetValue("MacroTouchFluxo", out version) || !root.TryGetValue("Flow", out flowJson))
                throw new InvalidDataException("Não é um fluxo exportado pelo MacroTouch.");
            if (!(version is int) || (int)version != 1)
                throw new InvalidDataException("A versão deste pacote de fluxo não é suportada.");
            Flow flow;
            try { flow = Flow.FromJson(flowJson as string); }
            catch (Exception ex)
            {
                // 3.5: a damaged tree says what is wrong with it.
                throw new InvalidDataException(ex is InvalidDataException ? "O fluxo dentro do arquivo: " + ex.Message : "O fluxo dentro do arquivo está ilegível.", ex);
            }
            if (flow == null) throw new InvalidDataException("O fluxo dentro do arquivo está ilegível.");
            if (!string.IsNullOrEmpty(flow.ValidationWarning))
                throw new InvalidDataException("O fluxo contém dados inválidos: " + flow.ValidationWarning);
            var macros = root.TryGetValue("Macros", out macrosObj) ? macrosObj as Dictionary<string, object> : null;
            if (macros == null) throw new InvalidDataException("O pacote não contém a lista de macros.");
            // Each macro of the file: usable, or why not. Nothing is written yet.
            var incomingMacros = new Dictionary<string, Macro>(StringComparer.OrdinalIgnoreCase);
            var unusable = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var referenced = new HashSet<string>(flow.MacroNames(), StringComparer.OrdinalIgnoreCase);
            foreach (var kv in macros)
            {
                var file = Flow.CleanFileName(kv.Key);
                if (file.Length == 0 || file != kv.Key || !referenced.Contains(file)) continue;
                if (incomingMacros.ContainsKey(file) || unusable.ContainsKey(file))
                {
                    // Two by the same Windows name: which one was meant cannot be told.
                    incomingMacros.Remove(file);
                    unusable[file] = "veio repetido no arquivo";
                    continue;
                }
                string why;
                var incoming = UsableIncoming(kv.Value as string, out why);
                if (incoming == null) unusable[file] = why;
                else incomingMacros.Add(file, incoming);
            }

            // What the flow names but did not come usable becomes an empty
            // part: the main macro to choose, or a reaction's macro to choose.
            // Read from the raw names too: a malformed one, blanked by
            // sanitizing, is a part that did not come, not an empty draft.
            var result = new ImportResult();
            // The same reader as the flow's (3.5: it knows the branched key).
            var rawFlow = Flow.ReadRaw(flowJson as string);
            string rawMain = rawFlow == null || rawFlow.Main == null ? "" : rawFlow.Main;
            if (rawMain.Length > 0 && !incomingMacros.ContainsKey(rawMain))
            {
                flow.Main = "";
                result.MainMissing = true;
                result.Missing.Add("primeiro macro: **" + Shown(rawMain) + "** (" + WhyMissing(rawMain, unusable) + ")");
            }
            EmptyMissing(flow, flow.Reactions, rawFlow == null ? null : rawFlow.Reactions, Flow.MaxReactions, incomingMacros, unusable, result);
            // What a rehearsal vouched for was on the sender's computer.
            foreach (var r in flow.AllReactions()) r.ClearCheck();
            flow.LastRehearsal = "";
            // So was the recording, if its name came along.
            flow.Recording = "";
            foreach (var r in flow.AllReactions()) { r.SourceRecording = ""; r.SourceMs = -1; }

            var renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            referenced = new HashSet<string>(flow.MacroNames(), StringComparer.OrdinalIgnoreCase);
            foreach (var file in referenced)
                if (!incomingMacros.ContainsKey(file))
                    throw new InvalidDataException("Não consegui conferir todas as referências do pacote.");
            Ensure();
            MacroLibrary.Ensure();
            var reserved = referenced.Count == 0 ? null : ReferencedMacros(Dir);
            var created = new Dictionary<string, Macro>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var kv in incomingMacros)
                {
                    var file = kv.Key;
                    if (!referenced.Contains(file)) continue;
                    var incoming = kv.Value;
                    var here = MacroPath(file);
                    bool existing = here != null && File.Exists(here);
                    if (existing || reserved.Contains(file))
                    {
                        var mine = existing ? SafeLoadMacro(here) : null;
                        if (mine != null && SameContent(mine, incoming)) { result.MacrosSame++; continue; }
                        var twin = SameContentNumbered(System.IO.Path.GetFileNameWithoutExtension(file), incoming);
                        if (twin != null) { renames[file] = twin; result.MacrosSame++; continue; }
                    }
                    var saved = MacroLibrary.SaveImported(incoming, System.IO.Path.GetFileNameWithoutExtension(file), reserved);
                    created.Add(saved, incoming);
                    var savedFile = System.IO.Path.GetFileName(saved);
                    result.MacrosAdded++;
                    if (!string.Equals(savedFile, file, StringComparison.OrdinalIgnoreCase))
                    {
                        renames[file] = savedFile;
                        result.Renamed.Add(System.IO.Path.GetFileNameWithoutExtension(file) + " → " + System.IO.Path.GetFileNameWithoutExtension(savedFile));
                    }
                }
                flow.RetargetAll(renames);
                result.FlowPath = Save(flow, string.IsNullOrEmpty(flow.Name) ? "Fluxo importado" : flow.Name);
            }
            catch (Exception ex)
            {
                // Never roll back a reused file or a new file that another
                // editor/flow may have claimed since the import began.
                var kept = new List<string>();
                foreach (var newFile in created)
                {
                    try
                    {
                        if (!ReferencedMacros(Dir).Contains(Path.GetFileName(newFile.Key)) &&
                            newFile.Value.MatchesFile(newFile.Key))
                        {
                            File.Delete(newFile.Key);
                            continue;
                        }
                    }
                    catch (FileNotFoundException) { continue; }
                    catch (Exception) { }
                    kept.Add(System.IO.Path.GetFileName(newFile.Key));
                }
                if (kept.Count > 0)
                    throw new IOException("O fluxo não foi importado. Confira estes arquivos na Biblioteca: " +
                        string.Join(", ", kept.ToArray()) + ". " + ex.Message, ex);
                throw;
            }
            result.FlowName = flow.Name;
            return result;
        }

        // A macro of an exported flow as it would come in, or null and why not.
        private static Macro UsableIncoming(string json, out string why)
        {
            why = "ilegível";
            if (json == null) return null;
            Macro incoming;
            try { incoming = Macro.ParseImported(json); }
            catch { incoming = null; }
            if (incoming == null) return null;
            if (incoming.IsAutoClick) { why = "é um autoclique"; return null; }
            if (incoming.IsEmpty) { why = "está vazio"; return null; }
            // An import removes the sender's program path and friendly app
            // name: those corrections are expected. Any other one is an action
            // that would not play as it was sent (an unknown kind of step
            // turned into a click, say).
            Macro check;
            try { check = new JavaScriptSerializer { MaxJsonLength = Macro.MaxMacroFileBytes }.Deserialize<Macro>(json); }
            catch { check = null; }
            if (check == null) return null;
            check.AppExe = "";
            check.AppName = incoming.AppName;
            check.SanitizedForImport();
            if (!string.IsNullOrEmpty(check.ValidationWarning)) { why = "tem ações inválidas"; return null; }
            why = null;
            return incoming;
        }

        private static string WhyMissing(string file, Dictionary<string, string> unusable)
        {
            if (Flow.CleanFileName(file) != file) return "nome inválido no arquivo";
            string why;
            return unusable.TryGetValue(file, out why) ? why : "não veio no arquivo";
        }

        // A macro's name as said in the message: no folder, no ".json", no
        // marks of the message's own bold.
        private static string Shown(string file)
        {
            var s = Flow.Clean(file, 200);
            int cut = Math.Max(s.LastIndexOf('\\'), s.LastIndexOf('/'));
            if (cut >= 0) s = s.Substring(cut + 1);
            if (s.EndsWith(MacroLibrary.Extension, StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - MacroLibrary.Extension.Length);
            s = s.Replace("*", "").Trim();
            if (s.Length > 60) s = s.Substring(0, 60) + "…";
            return s.Length == 0 ? "sem nome" : s;
        }

        // A numbered copy here ("Nome 2", "Nome 3"...) with the same content.
        private static string SameContentNumbered(string stem, Macro incoming)
        {
            int missingInARow = 0;
            for (int n = 2; n < 60 && missingInARow < 20; n++)
            {
                var file = Importer.Numbered(stem, n) + MacroLibrary.Extension;
                var path = MacroPath(file);
                if (path == null || !File.Exists(path)) { missingInARow++; continue; }
                missingInARow = 0;
                var m = SafeLoadMacro(path);
                if (m != null && SameContent(m, incoming)) return file;
            }
            return null;
        }

        // Everything but the name, the program's path on this computer and
        // its friendly name (a received file shows the process name instead:
        // the process is the identity, and it is compared).
        internal static bool SameContent(Macro a, Macro b)
        {
            if (a == null || b == null) return false;
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var x = a.Clone();
            var y = b.Clone();
            x.Name = y.Name = "";
            x.AppExe = y.AppExe = "";
            x.FrameRecordingId = y.FrameRecordingId = "";
            x.AppName = y.AppName = "";
            return JsonCanon.Same(ser, x, y);
        }
    }
}
