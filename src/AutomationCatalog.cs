using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace MacroTouch
{
    // Presentation metadata only. References and recordings continue to live
    // in their existing flat folders. A legacy file is never classified from
    // its name, or merely because a flow happens to use it.
    internal static class AutomationCatalog
    {
        internal sealed class Item
        {
            public string Flow { get; set; }
            public bool ShowInMacros { get; set; }
            public Item() { Flow = ""; ShowInMacros = true; }
        }
        internal sealed class Document
        {
            public int Version { get; set; }
            public Dictionary<string, Item> Items { get; set; }
            public Document() { Version = 1; Items = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase); }
        }

        private const int MaxBytes = 1024 * 1024;
        internal static Action BeforeWriteForTests = null;
        public static string LastError { get; private set; }
        public static string ReadError { get; private set; }
        public static string FilePath { get { return Path.Combine(Settings.Dir, "automations.catalog.json"); } }

        private static bool PlainFile(string name)
        {
            return !string.IsNullOrEmpty(name) && Flow.CleanFileName(name) == name &&
                   string.Equals(Path.GetExtension(name), MacroLibrary.Extension, StringComparison.OrdinalIgnoreCase);
        }

        private static string MacroKey(string path)
        {
            string full;
            if (MacroLibrary.TryNormalizeLibraryPath(path, out full)) return Path.GetFileName(full);
            if (string.IsNullOrWhiteSpace(path)) throw new InvalidDataException("O macro não pertence à Biblioteca.");
            full = Path.GetFullPath(path);
            var folder = Path.GetFullPath(MacroLibrary.TrashDir);
            if (!string.Equals(Path.GetDirectoryName(full), folder, StringComparison.OrdinalIgnoreCase) ||
                !PlainFile(Path.GetFileName(full)) || !Directory.Exists(folder) || MacroLibrary.IsRedirecting(MacroLibrary.Dir) || MacroLibrary.IsRedirecting(folder) ||
                (File.Exists(full) && MacroLibrary.IsRedirecting(full)))
                throw new InvalidDataException("O macro não pertence à Biblioteca ou à Lixeira.");
            return "trash/" + Path.GetFileName(full);
        }

        private static string FlowFile(string path)
        {
            string full;
            if (!FlowLibrary.TryNormalizeFlowPath(path, out full))
                throw new InvalidDataException("O fluxo não pertence à Biblioteca.");
            return Path.GetFileName(full);
        }

        private static Document Read()
        {
            if (!File.Exists(FilePath)) return new Document();
            if (MacroLibrary.IsRedirecting(Settings.Dir) || MacroLibrary.IsRedirecting(FilePath))
                throw new IOException("O catálogo leva para outro lugar.");
            if (new FileInfo(FilePath).Length > MaxBytes) throw new InvalidDataException("O catálogo é grande demais.");
            var loaded = new JavaScriptSerializer { MaxJsonLength = MaxBytes, RecursionLimit = 20 }
                .Deserialize<Document>(File.ReadAllText(FilePath, new UTF8Encoding(false, true)));
            if (loaded == null || loaded.Version != 1 || loaded.Items == null)
                throw new InvalidDataException("O catálogo está ilegível ou usa uma versão desconhecida.");
            var clean = new Document();
            foreach (var pair in loaded.Items)
            {
                var name = pair.Key.StartsWith("trash/", StringComparison.Ordinal) ? pair.Key.Substring(6) : pair.Key;
                if (!PlainFile(name) || pair.Value == null || !PlainFile(pair.Value.Flow) || clean.Items.ContainsKey(pair.Key))
                    throw new InvalidDataException("O catálogo contém uma classificação inválida.");
                clean.Items.Add(pair.Key, pair.Value);
            }
            return clean;
        }

        private static void Write(Document document)
        {
            if (MacroLibrary.IsRedirecting(Settings.Dir) || (File.Exists(FilePath) && MacroLibrary.IsRedirecting(FilePath)))
                throw new IOException("O catálogo leva para outro lugar.");
            var json = new JavaScriptSerializer { MaxJsonLength = MaxBytes, RecursionLimit = 20 }.Serialize(document);
            if (Encoding.UTF8.GetByteCount(json) > MaxBytes) throw new InvalidDataException("O catálogo é grande demais.");
            string temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                if (BeforeWriteForTests != null) BeforeWriteForTests();
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    var bytes = new UTF8Encoding(false).GetBytes(json);
                    stream.Write(bytes, 0, bytes.Length); stream.Flush(true);
                }
                if (File.Exists(FilePath)) FileRetry.Run(delegate { File.Replace(temp, FilePath, null, true); });
                else FileRetry.Run(delegate { File.Move(temp, FilePath); });
            }
            finally { try { if (File.Exists(temp)) File.Delete(temp); } catch { } }
        }

        private static bool Change(Action<Document> change)
        {
            LastError = null;
            try { var document = Read(); change(document); Write(document); return true; }
            catch (Exception ex) { LastError = ex.Message; return false; }
        }

        public static bool MarkCreatedForFlow(string macroPath, string flowPath)
        {
            return Change(delegate(Document document)
            {
                string macro = MacroKey(macroPath), flow = FlowFile(flowPath);
                if (macro.StartsWith("trash/", StringComparison.Ordinal) || !File.Exists(macroPath) || !File.Exists(flowPath))
                    throw new InvalidDataException("O macro e o fluxo precisam estar salvos na Biblioteca.");
                var f = Flow.Load(flowPath);
                if (f == null || !f.Uses(macro)) throw new InvalidDataException("O fluxo ainda não usa este macro.");
                document.Items[macro] = new Item { Flow = flow, ShowInMacros = false };
            });
        }

        public static bool SetVisibleInMacros(string macroPath, bool visible)
        {
            return Change(delegate(Document document)
            {
                Item item;
                if (!document.Items.TryGetValue(MacroKey(macroPath), out item))
                    throw new InvalidDataException("Este macro não tem uma classificação de fluxo. Ele continua em Macros.");
                item.ShowInMacros = visible;
            });
        }

        // Unknown, corrupt or orphaned metadata must expose the recording,
        // never hide it. Opening a list does not repair/write the catalog.
        internal static void Annotate(IList<LibraryEntry> entries)
        {
            ReadError = null;
            Document document;
            try { document = Read(); } catch (Exception ex) { ReadError = ex.Message; return; }
            var flows = new Dictionary<string, Flow>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries)
            {
                if (entry.IsFlow || entry.IsAutoClick || entry.InTrash) continue;
                Item item;
                if (!document.Items.TryGetValue(Path.GetFileName(entry.Path), out item)) continue;
                string flowPath = Path.Combine(FlowLibrary.Dir, item.Flow);
                Flow flow;
                if (!flows.TryGetValue(item.Flow, out flow))
                {
                    try { string safe; flow = FlowLibrary.TryNormalizeFlowPath(flowPath, out safe) ? Flow.Load(safe) : null; }
                    catch { flow = null; }
                    flows[item.Flow] = flow;
                }
                entry.OriginFlowPath = flowPath;
                entry.VisibleInMacros = item.ShowInMacros || flow == null || !flow.Uses(Path.GetFileName(entry.Path));
            }
        }

        public static string OriginFlow(string path)
        {
            var entries = new List<LibraryEntry> { new LibraryEntry { Path = path } };
            Annotate(entries); return entries[0].OriginFlowPath;
        }
        public static bool IsVisibleInMacros(string path)
        {
            var entries = new List<LibraryEntry> { new LibraryEntry { Path = path } };
            Annotate(entries); return entries[0].VisibleInMacros;
        }

        // A fresh save may reuse a basename vacated by Lixeira. Clear its old
        // active classification before writing, not the separate trash entry.
        internal static void ForgetFreshName(string path)
        {
            Document document;
            try { document = Read(); } catch { return; } // unreadable metadata exposes every macro already
            if (!document.Items.Remove(MacroKey(path))) return;
            Write(document);
        }

        // Reusing a removed flow's basename must not silently adopt its old
        // macros. Restoration uses a separate path and keeps its associations.
        internal static void ForgetFreshFlowName(string flowPath)
        {
            Document document;
            try { document = Read(); } catch { return; }
            string file = FlowFile(flowPath);
            var remove = new List<string>();
            foreach (var pair in document.Items)
                if (string.Equals(pair.Value.Flow, file, StringComparison.OrdinalIgnoreCase)) remove.Add(pair.Key);
            if (remove.Count == 0) return;
            foreach (var key in remove) document.Items.Remove(key);
            Write(document);
        }

        // Copies before the original is removed. If metadata cannot be saved,
        // the caller retains both files rather than claiming a complete rename.
        internal static void CopyMacroClassification(string from, string to)
        {
            Document document;
            try { document = Read(); } catch { return; } // do not turn broken presentation metadata into a recording blocker
            Item item;
            string previous = MacroKey(from), next = MacroKey(to);
            if (!document.Items.TryGetValue(previous, out item))
            {
                // No origin is also meaningful: a legacy/new recording must
                // not inherit metadata from a previous occupant of its target
                // basename (including Lixeira entries deleted permanently).
                // Write before the caller moves/deletes either recording.
                if (document.Items.Remove(next)) Write(document);
                return;
            }
            document.Items[next] = new Item { Flow = item.Flow, ShowInMacros = item.ShowInMacros };
            Write(document);
        }

        internal static void RenameFlow(string from, string to)
        {
            Document document;
            try { document = Read(); } catch { return; }
            string previous = FlowFile(from), next = FlowFile(to); bool changed = false;
            foreach (var item in document.Items.Values)
                if (string.Equals(item.Flow, previous, StringComparison.OrdinalIgnoreCase)) { item.Flow = next; changed = true; }
            if (changed) Write(document);
        }
    }
}
