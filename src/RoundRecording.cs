using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace MacroTouch
{
    // 3.3: a recorded round. While a flow's main macro plays (or the person
    // plays), the game is photographed once a second; the reactions are then
    // built on the photos, calmly, instead of on the live game. The photos
    // stay on this PC, in a folder of their own beside Macros and Fluxos.

    // One sample. Manual macro recordings can include sub-second samples.
    public sealed class RecordingShot
    {
        public int T { get; set; }     // ms since the recording started
        public int F { get; set; }     // its photo file (1, 2...): a screen that did not change points at the earlier one
        public int W { get; set; }     // the game's area then
        public int H { get; set; }
        public bool BreakBefore { get; set; } // observed focus gap since the previous sample; absent in older indexes
    }

    // Where the screen changed abruptly (a warning, a reward, a defeat): only
    // that it changed, never what it means.
    public sealed class RecordingMoment
    {
        public int T { get; set; }
        public int Shot { get; set; }  // its place in Shots
    }

    // A recording as its folder keeps it: index.json with the seconds, the
    // photos (fNNNNNN.jpg) and their small copies (tNNNNNN.jpg).
    public sealed class RoundRecording
    {
        public const int FormatVersion = 1;
        public const string IndexName = "index.json";
        // 20 minutes are 1200 seconds: a hand-edited index cannot ask for more.
        internal const int MaxShots = 4000;
        internal const int MaxIndexBytes = 8 * 1024 * 1024;
        private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

        public int Version { get; set; }
        public string Id { get; set; }
        public string FlowName { get; set; }
        public string MainName { get; set; }
        public string WhoPlays { get; set; }      // "main": the main macro played | "person": the person played
        public string Target { get; set; }        // "desktop" | "emulator"
        public string AppName { get; set; }
        // Optional local macro-photo context. Empty on existing flow rounds.
        public string Purpose { get; set; }
        public string AppProcess { get; set; }
        public int ReferenceWidth { get; set; }
        public int ReferenceHeight { get; set; }
        // Optional local evidence, never part of a playable/exported macro.
        public MacroFrameTiming ActionTiming { get; set; }
        public string Started { get; set; }       // local time, "2026-09-25 10:32:15"
        public string Ended { get; set; }         // "" while it records (or when the app closed during it)
        public string LastUsed { get; set; }      // recorded or opened: what "sem uso há N dias" counts from
        public int DurationMs { get; set; }
        public string EndReason { get; set; }     // said as is on the screens
        public int Photos { get; set; }           // photo files (a screen that did not change is not saved again)
        public long Bytes { get; set; }           // the photos and their small copies
        public int Skipped { get; set; }          // seconds the disk could not keep up with
        public List<RecordingShot> Shots { get; set; }
        public List<RecordingMoment> Moments { get; set; }

        public RoundRecording()
        {
            Version = FormatVersion;
            Id = "";
            FlowName = "";
            MainName = "";
            WhoPlays = "main";
            Target = "";
            AppName = "";
            Purpose = "";
            AppProcess = "";
            Started = "";
            Ended = "";
            LastUsed = "";
            EndReason = "";
            Shots = new List<RecordingShot>();
            Moments = new List<RecordingMoment>();
        }

        [ScriptIgnore]
        public string Folder { get; internal set; }
        // Ended normally, or by one of its limits. Not: the app closed while
        // it recorded (what was written until then is still there).
        [ScriptIgnore]
        public bool Finished { get { return !string.IsNullOrEmpty(Ended); } }

        internal static string PhotoName(int file) { return "f" + file.ToString("D6", CultureInfo.InvariantCulture) + ".jpg"; }
        internal static string ThumbName(int file) { return "t" + file.ToString("D6", CultureInfo.InvariantCulture) + ".jpg"; }

        public string PhotoPath(int shot) { return Path.Combine(Folder, PhotoName(Shots[shot].F)); }
        public string ThumbPath(int shot) { return Path.Combine(Folder, ThumbName(Shots[shot].F)); }

        // The second shown at `ms`: the last one taken at or before it (the
        // first one before it starts). -1 with no seconds at all.
        public int ShotAt(int ms)
        {
            if (Shots.Count == 0) return -1;
            if (ms <= Shots[0].T) return 0;
            int lo = 0, hi = Shots.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (Shots[mid].T <= ms) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        // A photo as a picture detached from its file (the file can be
        // deleted while it is shown). Null when it cannot be read.
        public Bitmap LoadPhoto(int shot) { return LoadJpeg(PhotoPath(shot)); }
        public Bitmap LoadThumb(int shot) { return LoadJpeg(ThumbPath(shot)); }

        public Pixels LoadPixels(int shot)
        {
            using (var bmp = LoadPhoto(shot)) return bmp == null ? null : Pixels.FromBitmap(bmp);
        }

        internal static Bitmap LoadJpeg(string path)
        {
            try
            {
                byte[] bytes = null;
                FileRetry.Run(delegate { bytes = File.ReadAllBytes(path); });
                using (var ms = new MemoryStream(bytes))
                using (var raw = new Bitmap(ms))
                    return new Bitmap(raw);
            }
            catch { return null; }
        }

        internal static string TimeText(DateTime t) { return t.ToString(TimeFormat, CultureInfo.InvariantCulture); }

        internal static bool TryParseTime(string text, out DateTime t)
        {
            return DateTime.TryParseExact(text ?? "", TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
        }

        // Since when it has not been used: opened, or else recorded.
        internal DateTime LastUsedTime()
        {
            DateTime t;
            if (TryParseTime(LastUsed, out t) || TryParseTime(Ended, out t) || TryParseTime(Started, out t)) return t;
            return RoundRecordings.TryParseIdTime(Id, out t) ? t : DateTime.MinValue;
        }

        public static RoundRecording Load(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return null;
            var path = Path.Combine(folder, IndexName);
            if (!File.Exists(path)) return null;
            string json = null;
            FileRetry.Run(delegate
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (fs.Length > MaxIndexBytes) throw new InvalidDataException("O índice da gravação é grande demais.");
                    using (var r = new StreamReader(fs, new UTF8Encoding(false, true), true)) json = r.ReadToEnd();
                }
            });
            if (string.IsNullOrWhiteSpace(json)) return null;
            var rec = NewSerializer().Deserialize<RoundRecording>(json);
            if (rec == null) return null;
            rec.Folder = folder;
            return rec.Sanitized(Path.GetFileName(folder.TrimEnd('\\', '/')));
        }

        // Every field inside its range; the seconds in order, each pointing at
        // a photo the index knows. The folder's name is the id.
        internal RoundRecording Sanitized(string id)
        {
            Id = id ?? "";
            FlowName = Flow.Clean(FlowName, 120);
            MainName = Flow.Clean(MainName, 120);
            if (WhoPlays != "person") WhoPlays = "main";
            if (Target != "desktop" && Target != "emulator") Target = "";
            AppName = Flow.Clean(AppName, 120);
            Purpose = Purpose == MacroFrameRecording.Purpose ? Purpose : "";
            if (ActionTiming != null && (Purpose.Length == 0 || !ActionTiming.Valid())) ActionTiming = null;
            AppProcess = Flow.Clean(AppProcess, 128);
            if (ReferenceWidth < 0) ReferenceWidth = 0;
            if (ReferenceHeight < 0) ReferenceHeight = 0;
            DateTime t;
            if (!TryParseTime(Started, out t)) Started = "";
            if (!TryParseTime(Ended, out t)) Ended = "";
            if (!TryParseTime(LastUsed, out t)) LastUsed = "";
            EndReason = Flow.Clean(EndReason, 160);
            if (Photos < 0) Photos = 0;
            if (Bytes < 0) Bytes = 0;
            if (Skipped < 0) Skipped = 0;
            var shots = new List<RecordingShot>();
            var placeOf = new Dictionary<int, int>();   // a second's place in the file → its place now
            var sizes = new Dictionary<int, Size>();
            int lastT = -1;
            bool breakBefore = false;
            if (Shots != null)
                for (int i = 0; i < Shots.Count && shots.Count < MaxShots; i++)
                {
                    var s = Shots[i];
                    if (s == null) continue;
                    // Keep an observed boundary even if its first shot is invalid.
                    breakBefore |= s.BreakBefore;
                    if (s.T < lastT || s.F < 1 || s.F > Photos) continue;
                    if (s.W < ImageFind.MinSide || s.H < ImageFind.MinSide || s.W > Macro.MaxCoordinate || s.H > Macro.MaxCoordinate) continue;
                    // A second pointing at a file of another size is not that file.
                    Size known;
                    if (sizes.TryGetValue(s.F, out known) && (known.Width != s.W || known.Height != s.H)) continue;
                    sizes[s.F] = new Size(s.W, s.H);
                    placeOf[i] = shots.Count;
                    s.BreakBefore = breakBefore;
                    breakBefore = false;
                    shots.Add(s);
                    lastT = s.T;
                }
            Shots = shots;
            // The photos are the files the seconds point at: a bigger count
            // (an index changed by hand) is not believed.
            int maxFile = 0;
            foreach (var s in Shots) if (s.F > maxFile) maxFile = s.F;
            Photos = maxFile;
            var moments = new List<RecordingMoment>();
            int lastShot = -1;
            if (Moments != null)
                foreach (var m in Moments)
                {
                    int at;
                    if (m == null || !placeOf.TryGetValue(m.Shot, out at) || at <= lastShot) continue;
                    m.Shot = at;
                    m.T = Shots[at].T;
                    moments.Add(m);
                    lastShot = at;
                }
            Moments = moments;
            if (DurationMs < 0) DurationMs = 0;
            if (Shots.Count > 0 && DurationMs < Shots[Shots.Count - 1].T) DurationMs = Shots[Shots.Count - 1].T;
            return this;
        }

        internal void Save() { WriteIndex(Folder, ToJson()); }

        internal string ToJson() { return NewSerializer().Serialize(this); }

        // Written whole to a temporary file and swapped in: a closed app
        // leaves the previous index, never half of one.
        internal static void WriteIndex(string folder, string json)
        {
            var path = Path.Combine(folder, IndexName);
            var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                using (var w = new StreamWriter(fs, new UTF8Encoding(false)))
                {
                    w.Write(json);
                    w.Flush();
                    fs.Flush(true);
                }
                if (!File.Exists(path)) FileRetry.Run(delegate { File.Move(tmp, path); });
                else FileRetry.Run(delegate { File.Replace(tmp, path, null, true); });
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }

        internal static JavaScriptSerializer NewSerializer()
        {
            return new JavaScriptSerializer { MaxJsonLength = MaxIndexBytes, RecursionLimit = 20 };
        }
    }

    // Where recordings live: Gravações, beside Macros and Fluxos, one folder
    // each, named by when it started ("20260925-103215-7f3a"). A flow keeps
    // only that name; its reactions keep their own pictures, so deleting a
    // recording never breaks a flow.
    public static class RoundRecordings
    {
        public const string FolderName = "Gravações";
        public static string Dir { get { return Path.Combine(Settings.Dir, FolderName); } }

        // For the tests: opens the folder instead of Windows' Explorer (null in the app).
        internal static Action<string> OpenFolderForTests = null;

        public static void OpenFolder()
        {
            try { Directory.CreateDirectory(Dir); } catch { }
            if (OpenFolderForTests != null) { OpenFolderForTests(Dir); return; }
            try { System.Diagnostics.Process.Start("explorer.exe", "\"" + Dir + "\""); }
            catch { }
        }

        private static string[] RecordingFolders()
        {
            try
            {
                if ((File.GetAttributes(Dir) & FileAttributes.Directory) == 0 || MacroLibrary.IsRedirecting(Dir))
                    throw new IOException("Não consegui acessar a pasta de gravações.");
            }
            catch (FileNotFoundException) { return new string[0]; }
            catch (DirectoryNotFoundException) { return new string[0]; }
            return Directory.GetDirectories(Dir);
        }

        // Account for a cache with a missing/unreadable index too. The user
        // must still be able to retry deletion even with retention set to Never.
        public static string Summary(out int count, out long bytes)
        {
            var all = new List<RoundRecording>();
            bytes = 0;
            count = 0;
            try
            {
                foreach (var folder in RecordingFolders())
                {
                    var id = Path.GetFileName(folder);
                    if (!IsValidId(id) || MacroLibrary.IsRedirecting(folder)) continue;
                    bool own = false;
                    foreach (var file in Directory.GetFiles(folder))
                    {
                        if (!IsOwnFile(Path.GetFileName(file))) continue;
                        own = true;
                        if (bytes >= 0)
                        {
                            try { bytes += new FileInfo(file).Length; }
                            catch { bytes = -1; }
                        }
                    }
                    if (!own) continue;
                    count++;
                    var r = Open(id);
                    if (r != null) all.Add(r);
                }
            }
            catch (Exception ex)
            {
                count = -1;
                bytes = -1;
                return "Não consegui conferir as gravações. " + ex.Message;
            }
            if (count == 0) return "Nenhuma gravação guardada.";
            all.Sort(delegate(RoundRecording a, RoundRecording b) { return string.CompareOrdinal(b.Id, a.Id); });
            var owner = new Dictionary<string, string>();
            List<FlowEntry> flows;
            string error;
            bool known = FlowLibrary.TryAll(out flows, out error);
            if (known)
            {
                foreach (var e in flows)
                {
                    if (e.Broken) { known = false; continue; }
                    if (IsValidId(e.Recording) && !owner.ContainsKey(e.Recording)) owner[e.Recording] = e.Name;
                }
            }
            try
            {
                foreach (var path in MacroLibrary.LibraryFiles(FlowLibrary.TrashDir, FlowLibrary.Extension))
                    if (!AddOwner(owner, path, " (na Lixeira)")) known = false;
            }
            catch { known = false; }
            var names = new List<string>();
            if (count > all.Count) names.Add((count - all.Count) + " sem índice legível");
            foreach (var r in all)
            {
                string name;
                names.Add(r.Purpose == MacroFrameRecording.Purpose ? (r.MainName.Length > 0 ? r.MainName : "gravação") + " (macro)" :
                    owner.TryGetValue(r.Id, out name) ? name : (r.FlowName.Length > 0 ? r.FlowName : "gravação") +
                    (known ? " (sem fluxo)" : " (vínculo não verificado)"));
            }
            string list = names.Count == 1 ? names[0]
                        : names.Count <= 4 ? string.Join(", ", names.GetRange(0, names.Count - 1).ToArray()) + " e " + names[names.Count - 1]
                        : string.Join(", ", names.GetRange(0, 3).ToArray()) + " e mais " + (names.Count - 3);
            return (count == 1 ? "1 gravação: " : count + " gravações: ") + list + ".";
        }

        private static bool AddOwner(Dictionary<string, string> owner, string flowPath, string where)
        {
            try
            {
                if (MacroLibrary.IsRedirecting(flowPath)) return false;
                var f = Flow.Load(flowPath);
                if (f != null && IsValidId(f.Recording) && !owner.ContainsKey(f.Recording))
                    owner[f.Recording] = (f.Name.Length > 0 ? f.Name : Path.GetFileNameWithoutExtension(flowPath)) + where;
                return f != null;
            }
            catch { return false; }
        }

        // Brings a recording from another copy of the app (Trazer de outra
        // versão): its own files, into a folder of the same name here. One
        // already here stays as it is. False when nothing was brought, with
        // `error` when something went wrong.
        internal static bool CopyRecording(string fromRoot, string toRoot, string id, out string error)
        {
            error = null;
            if (!IsValidId(id)) return false;
            string from = Path.Combine(Path.Combine(fromRoot, FolderName), id);
            string toDir = Path.Combine(toRoot, FolderName), to = Path.Combine(toDir, id);
            // Copied beside, under another name, and renamed whole at the end: a
            // copy that stopped half way is never taken for the recording, and
            // the next time it is made again.
            string part = to + PartialSuffix;
            try
            {
                if (!Directory.Exists(from) || MacroLibrary.IsRedirecting(Path.Combine(fromRoot, FolderName)) || MacroLibrary.IsRedirecting(from)) return false;
                if (!File.Exists(Path.Combine(from, RoundRecording.IndexName)) || Directory.Exists(to)) return false;
                Directory.CreateDirectory(toDir);
                if (MacroLibrary.IsRedirecting(toDir)) { error = "a pasta Gravações daqui leva para outro lugar"; return false; }
                if (Directory.Exists(part) && !ClearPartial(part)) { error = "sobrou uma cópia pela metade que não consegui apagar"; return false; }
                Directory.CreateDirectory(part);
                foreach (var file in Directory.GetFiles(from))
                {
                    var name = Path.GetFileName(file);
                    if (!IsOwnFile(name) || name == MacroFrameRecording.PendingFile || name.EndsWith(".tmp", StringComparison.Ordinal)) continue;
                    if (CopyFileForTests != null) CopyFileForTests(name);
                    File.Copy(file, Path.Combine(part, name), false);
                }
                Directory.Move(part, to);
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        internal const string PartialSuffix = ".parcial";

        // For the tests: called before each file of a copy (one that fails half way).
        internal static Action<string> CopyFileForTests = null;

        // What a copy that stopped half way left: its own files, then the
        // folder (never through a link, never anything else).
        private static bool ClearPartial(string part)
        {
            if (MacroLibrary.IsRedirecting(part)) return false;
            foreach (var file in Directory.GetFiles(part))
                if (!IsOwnFile(Path.GetFileName(file))) return false;
            if (Directory.GetDirectories(part).Length > 0) return false;
            foreach (var file in Directory.GetFiles(part)) File.Delete(file);
            Directory.Delete(part, false);
            return true;
        }

        // Whether a flow other than `except` holds this recording (a flow file
        // copied by hand, a copy brought twice): then replacing it in one flow
        // must not delete it.
        internal static bool UsedByAnotherFlow(string id, string except)
        {
            List<FlowEntry> flows;
            string error;
            if (!FlowLibrary.TryAll(out flows, out error)) return true;
            foreach (var e in flows)
            {
                if (string.Equals(e.Path, except, StringComparison.OrdinalIgnoreCase)) continue;
                if (e.Broken || e.Recording == id) return true;
            }
            try
            {
                var owners = new Dictionary<string, string>();
                foreach (var path in MacroLibrary.LibraryFiles(FlowLibrary.TrashDir, FlowLibrary.Extension))
                    if (!AddOwner(owners, path, "") || owners.ContainsKey(id)) return true;
            }
            catch { return true; }
            return false;
        }

        public static string LastError { get; private set; }

        // "20260925-103215-7f3a": digits, a dash, digits, a dash, 4 hex.
        public static bool IsValidId(string id)
        {
            if (id == null || id.Length != 20) return false;
            for (int i = 0; i < id.Length; i++)
            {
                char c = id[i];
                if (i == 8 || i == 15) { if (c != '-') return false; }
                else if (i < 15) { if (c < '0' || c > '9') return false; }
                else if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            }
            DateTime t;
            return TryParseIdTime(id, out t);
        }

        internal static bool TryParseIdTime(string id, out DateTime t)
        {
            t = DateTime.MinValue;
            if (id == null || id.Length < 15) return false;
            return DateTime.TryParseExact(id.Substring(0, 15), "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
        }

        internal static string NewId(DateTime now)
        {
            return now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
        }

        // The folder of a valid id (it may not exist); null for anything else.
        public static string FolderOf(string id)
        {
            return IsValidId(id) ? Path.Combine(Dir, id) : null;
        }

        // A recording that can be opened; null when it is gone or unreadable.
        public static RoundRecording Open(string id)
        {
            var folder = FolderOf(id);
            if (folder == null || !Directory.Exists(folder)) return null;
            if (MacroLibrary.IsRedirecting(Dir) || MacroLibrary.IsRedirecting(folder)) return null;
            try { return RoundRecording.Load(folder); }
            catch { return null; }
        }

        public static bool Exists(string id) { return Open(id) != null; }

        // Every recording that can be read, newest first.
        public static List<RoundRecording> All()
        {
            var list = new List<RoundRecording>();
            try
            {
                if (!Directory.Exists(Dir) || MacroLibrary.IsRedirecting(Dir)) return list;
                foreach (var folder in Directory.GetDirectories(Dir))
                {
                    var id = Path.GetFileName(folder);
                    if (!IsValidId(id)) continue;
                    var r = Open(id);
                    if (r != null) list.Add(r);
                }
            }
            catch { }
            list.Sort(delegate(RoundRecording a, RoundRecording b) { return string.CompareOrdinal(b.Id, a.Id); });
            return list;
        }

        // What the recordings' files take on the disk now (the folders the
        // app made, and only its own files in them).
        public static long TotalBytes()
        {
            long total = 0;
            try
            {
                if (!Directory.Exists(Dir) || MacroLibrary.IsRedirecting(Dir)) return 0;
                foreach (var folder in Directory.GetDirectories(Dir))
                {
                    if (!IsValidId(Path.GetFileName(folder)) || MacroLibrary.IsRedirecting(folder)) continue;
                    foreach (var file in Directory.GetFiles(folder))
                    {
                        if (!IsOwnFile(Path.GetFileName(file))) continue;
                        try { total += new FileInfo(file).Length; } catch { }
                    }
                }
            }
            catch { }
            return total;
        }

        // The recording's own files: its index (and one being swapped in),
        // its photos and their small copies. Anything else in the folder was
        // put there by someone else and is never deleted here.
        internal static bool IsOwnFile(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (name == RoundRecording.IndexName || name == MacroFrameRecording.PendingFile) return true;
            if (name.StartsWith(RoundRecording.IndexName + ".", StringComparison.Ordinal) && name.EndsWith(".tmp", StringComparison.Ordinal))
            {
                var mid = name.Substring(RoundRecording.IndexName.Length + 1, name.Length - RoundRecording.IndexName.Length - 5);
                return mid.Length == 32 && IsHex(mid);
            }
            if (name.Length == 11 && (name[0] == 'f' || name[0] == 't') && name.EndsWith(".jpg", StringComparison.Ordinal))
            {
                for (int i = 1; i < 7; i++) if (name[i] < '0' || name[i] > '9') return false;
                return true;
            }
            return false;
        }

        private static bool IsHex(string s)
        {
            foreach (char c in s) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            return true;
        }

        // Deletes the recording's own files and, when nothing else is left in
        // it, its folder. A folder that leads elsewhere (a link, a junction)
        // is never entered. True when the recording is gone.
        public static bool Delete(string id)
        {
            LastError = null;
            var folder = FolderOf(id);
            if (folder == null) { LastError = "Nome de gravação inválido."; return false; }
            try
            {
                try { File.GetAttributes(folder); }
                catch (DirectoryNotFoundException) { return true; }
                catch (FileNotFoundException) { return true; }
                if (MacroLibrary.IsRedirecting(Dir) || MacroLibrary.IsRedirecting(folder))
                {
                    LastError = "A pasta da gravação leva para outro lugar; o MacroTouch não apaga nada nela.";
                    return false;
                }
                // The index goes last. If even one photo is held open, keep
                // the index so this recording remains visible and retryable.
                foreach (var file in Directory.GetFiles(folder))
                {
                    var name = Path.GetFileName(file);
                    if (!IsOwnFile(name) || name == RoundRecording.IndexName || name == MacroFrameRecording.PendingFile) continue;
                    FileRetry.Run(delegate { File.Delete(file); });
                }
                var index = Path.Combine(folder, RoundRecording.IndexName);
                FileRetry.Run(delegate { File.Delete(index); });
                FileRetry.Run(delegate { File.Delete(Path.Combine(folder, MacroFrameRecording.PendingFile)); });
                var remaining = Directory.GetFiles(folder);
                foreach (var file in remaining)
                    if (IsOwnFile(Path.GetFileName(file))) throw new IOException("Restam imagens na pasta da gravação.");
                if (remaining.Length > 0 || Directory.GetDirectories(folder).Length > 0)
                {
                    LastError = "Ficaram na pasta da gravação arquivos que não são dela.";
                    return true;
                }
                FileRetry.Run(delegate { Directory.Delete(folder, false); });
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return false;
            }
        }

        // "Apagar todas", except the ones in `keep` (the one recording now).
        // Returns how many were deleted.
        public static int DeleteAll(ICollection<string> keep)
        {
            int n = 0;
            string problem = null;
            try
            {
                foreach (var folder in RecordingFolders())
                {
                    var id = Path.GetFileName(folder);
                    if (!IsValidId(id) || (keep != null && keep.Contains(id)) || MacroLibrary.IsRedirecting(folder)) continue;
                    try
                    {
                        if (!Array.Exists(Directory.GetFiles(folder), file => IsOwnFile(Path.GetFileName(file)))) continue;
                        if (Delete(id)) n++;
                        else problem = LastError;
                    }
                    catch (Exception ex) { problem = ex.Message; }
                }
            }
            catch (Exception ex) { problem = ex.Message; }
            LastError = problem;
            return n;
        }

        // Opened now: "sem uso" counts from here.
        public static bool Touch(string id, DateTime now)
        {
            var r = Open(id);
            if (r == null || !r.Finished) return false;
            r.LastUsed = RoundRecording.TimeText(now);
            try { r.Save(); return true; }
            catch { return false; }
        }

        // Deletes the recordings unused for `keepDays` days (0: never). A
        // folder without an index (the app closed within its first seconds)
        // holds nothing that can be opened: it goes after a day. `keep`:
        // never deleted here (the one recording now, the one open).
        public static List<string> Cleanup(int keepDays, DateTime now, ICollection<string> keep)
        {
            var gone = new List<string>();
            try
            {
                if (!Directory.Exists(Dir) || MacroLibrary.IsRedirecting(Dir)) return gone;
                foreach (var folder in Directory.GetDirectories(Dir))
                {
                    var id = Path.GetFileName(folder);
                    if (!IsValidId(id) || (keep != null && keep.Contains(id))) continue;
                    if (MacroLibrary.IsRedirecting(folder)) continue;
                    RoundRecording r = null;
                    try { r = RoundRecording.Load(folder); } catch { r = null; }
                    DateTime last;
                    if (r == null)
                    {
                        if (File.Exists(Path.Combine(folder, RoundRecording.IndexName))) continue;   // unreadable now, not proven garbage
                        if (!TryParseIdTime(id, out last) || now - last < TimeSpan.FromDays(1)) continue;
                    }
                    else if (!MacroFrameRecording.PendingWithoutOwner(r))
                    {
                        if (keepDays <= 0) continue;
                        last = r.LastUsedTime();
                        if (now - last < TimeSpan.FromDays(keepDays)) continue;
                    }
                    if (Delete(id)) gone.Add(id);
                }
            }
            catch { }
            return gone;
        }
    }

    // Takes the photos of a recording. The flow's thread hands it every look
    // at the game (Feed); one a second is kept and written by a thread of its
    // own, so the flow never waits for the disk. A screen exactly like the
    // last photo is not saved again: that second points at the earlier file.
    public sealed class RoundRecorder
    {
        public const int EveryMs = 1000;
        public const int MaxMinutes = 20;
        // The same limit in ms (the tests shorten it; the words still say the minutes).
        internal static long LimitMs = MaxMinutes * 60000L;
        public const int PhotoQuality = 90;
        public const int ThumbQuality = 80;
        public const int ThumbFactor = 4;
        public const long MinFreeToStart = 500L * 1024 * 1024;
        public const long MinFreeToGoOn = 200L * 1024 * 1024;
        // What one recording may take; far above 20 minutes of a common game
        // window (about 180 MB), reached only by huge or noisy pictures.
        internal static long MaxBytes = 1024L * 1024 * 1024;
        internal const int QueueLimit = 3;
        // The index is rewritten at least this often (recording time): an app
        // closed in the middle loses at most these last seconds.
        internal const int IndexEveryMs = 10000;
        // Two photos are the same screen when no colour of no point moved by
        // more than this (a real change, even a small icon, moves far more).
        internal const int SameTolerance = 8;
        // A moment: a part of the screen changed abruptly since the second
        // before (where warnings, rewards and defeats show up). A cell of a
        // 64×36 grid counts as changed when its brightness moved more than
        // CellTolerance; a moment needs at least MomentMinShare of the cells,
        // and clearly more than the screen usually changes: MomentOverUsual
        // times the usual share, or MomentJump of the screen above it (a game
        // that always moves has fewer moments); at least MomentGapMs after the
        // previous one. The change into the second photo is only the baseline.
        internal const int CellTolerance = 24;
        internal const double MomentMinShare = 0.005;
        internal const double MomentOverUsual = 3.0;
        internal const double MomentJump = 0.30;
        internal const int MomentGapMs = 3000;
        private const int UsualOf = 8;
        private const int GridCols = 64, GridRows = 36;

        // For the tests: free bytes on the recordings' disk (null in the app).
        internal static Func<string, long> FreeSpaceForTests = null;
        // For the tests: runs on the writer as each picture starts (null in the app).
        internal static Action BeforeWriteForTests = null;

        private sealed class Item
        {
            public Pixels Picture;
            public int T;
            public bool Extra;
            public int Segment;
            public bool Retry;
        }

        public sealed class Status
        {
            public int Shots;
            public int Photos;
            public long Bytes;
            public int LastMs;
            public string Limit;
            public int Skipped;       // seconds with no photo (the disk behind)
        }

        private readonly RoundRecording _rec;
        private readonly object _gate = new object();
        private readonly Queue<Item> _queue = new Queue<Item>();
        private Thread _writer;
        private volatile bool _accepting = true;
        private bool _closing;              // under _gate: the writer drains the queue and ends
        private string _limit;              // under _gate: why it stopped by itself (once)
        private Pixels _latest;             // under _gate: the small copy of the last photo written
        private int _latestVersion;         // under _gate: counts the photos written
        private RoundRecording _finished;   // what Finish returned
        private bool _finishCalled;
        internal string FinishError { get; private set; }
        internal bool WriteFailed { get; private set; }
        // Single producer. Extra samples never move the regular deadline.
        private long _nextDue;
        private long _lastQueued = -1;
        private int _extras;
        internal const int MaxMacroExtras = 300;
        internal const long ExtraBudget = 64L * 1024 * 1024;
        private volatile bool _crowded, _extrasDisabled;
        internal bool CanSampleExtra
        {
            get { return _accepting && !_crowded && !_extrasDisabled && _extras < MaxMacroExtras && _rec.Purpose == MacroFrameRecording.Purpose; }
        }
        // The producer stamps queued pictures. The writer compares only
        // published ones: a discarded extra cannot consume a focus boundary.
        private int _segment;
        internal void BreakContinuity() { _segment++; }
        // Under _gate. A full queue may recover before the second ends.
        private long _refusedSecond = -1;
        private int _retriesInFlight;
        // The writer only.
        private int _writtenSegment;
        private Pixels _lastSaved;
        private long _extraBytes;
        private int _lastFile;
        private byte[] _lastGrid;
        private readonly List<double> _usual = new List<double>();
        private int _lastMomentT = int.MinValue / 2;
        private int _lastIndexT;

        // A limit stopped it (20 minutes, the disk, an error): the words. On
        // the thread that met it; it happens once.
        public event Action<string> Stopped;
        // A second was written (the writer's thread).
        public event Action Progress;

        private RoundRecorder(RoundRecording rec) { _rec = rec; }

        public string Id { get { return _rec.Id; } }
        public string Folder { get { return _rec.Folder; } }
        public bool Accepting { get { return _accepting; } }

        // A new recording in its own folder. Null with `refusal` (the words)
        // when it cannot start: too little disk, a folder that cannot be made.
        public static RoundRecorder Start(string flowName, string mainName, bool personPlays, string target, string appName,
                                          DateTime now, out string refusal)
        { return StartCore(flowName, mainName, personPlays, target, appName, now, "", "", Size.Empty, out refusal); }

        internal static RoundRecorder StartMacroReference(string macroName, string process, Size size, DateTime now, out string refusal)
        { return StartCore(macroName, macroName, true, "desktop", Path.GetFileNameWithoutExtension(process), now,
            MacroFrameRecording.Purpose, process, size, out refusal); }

        private static RoundRecorder StartCore(string flowName, string mainName, bool personPlays, string target, string appName,
                                               DateTime now, string purpose, string process, Size referenceSize, out string refusal)
        {
            refusal = null;
            try
            {
                var dir = RoundRecordings.Dir;
                Directory.CreateDirectory(dir);
                if (MacroLibrary.IsRedirecting(dir))
                {
                    refusal = "A pasta Gravações leva para outro lugar (um atalho); o MacroTouch não grava nela.";
                    return null;
                }
                long free = FreeSpace(dir);
                if (free >= 0 && free < MinFreeToStart)
                {
                    refusal = "Há só " + Megabytes(free) + " livres no disco. Para gravar, libere pelo menos " + Megabytes(MinFreeToStart) + ".";
                    return null;
                }
                string id = null, folder = null;
                for (int i = 0; i < 20 && folder == null; i++)
                {
                    id = RoundRecordings.NewId(now);
                    var candidate = Path.Combine(dir, id);
                    if (Directory.Exists(candidate)) continue;
                    Directory.CreateDirectory(candidate);
                    folder = candidate;
                }
                if (folder == null) { refusal = "Não consegui criar a pasta da gravação."; return null; }
                var rec = new RoundRecording
                {
                    Id = id,
                    FlowName = Flow.Clean(flowName, 120),
                    MainName = Flow.Clean(mainName, 120),
                    WhoPlays = personPlays ? "person" : "main",
                    Target = target == "desktop" || target == "emulator" ? target : "",
                    AppName = Flow.Clean(appName, 120),
                    Purpose = purpose, AppProcess = process,
                    ReferenceWidth = referenceSize.Width, ReferenceHeight = referenceSize.Height,
                    Started = RoundRecording.TimeText(now),
                    LastUsed = RoundRecording.TimeText(now)
                };
                rec.Folder = folder;
                // An index from the first second: the folder says what it is.
                rec.Save();
                var r = new RoundRecorder(rec);
                r._writer = new Thread(r.WriteLoop) { IsBackground = true, Name = "MacroTouch.Recording" };
                r._writer.Start();
                return r;
            }
            catch (Exception ex)
            {
                refusal = "Não consegui criar a pasta da gravação (" + ex.Message.Trim() + ").";
                return null;
            }
        }

        // Rounded down: "499 MB livres" is never said of 499,9.
        internal static string Megabytes(long bytes)
        {
            double mb = bytes / (1024.0 * 1024.0);
            if (mb >= 1024) return (Math.Floor(mb / 1024.0 * 10) / 10).ToString("0.0", CultureInfo.GetCultureInfo("pt-BR")) + " GB";
            return Math.Floor(mb).ToString("0", CultureInfo.InvariantCulture) + " MB";
        }

        // What a recording takes, for the screens: "0,4 MB", "37 MB", "1,2 GB".
        public static string SizeText(long bytes)
        {
            double mb = Math.Max(0, bytes) / (1024.0 * 1024.0);
            var pt = CultureInfo.GetCultureInfo("pt-BR");
            if (mb >= 1024) return (mb / 1024.0).ToString("0.0", pt) + " GB";
            if (mb >= 10) return Math.Round(mb).ToString("0", pt) + " MB";
            return mb.ToString("0.0", pt) + " MB";
        }

        // One look at the game, `atMs` after the recording started (the
        // flow's thread). The first look of each second is kept; true when
        // this one was.
        public bool Feed(Pixels picture, long atMs)
        {
            return Enqueue(picture, atMs, false);
        }

        internal bool FeedMacroExtra(Pixels picture, long atMs)
        {
            if (!CanSampleExtra || atMs <= _lastQueued || atMs >= _nextDue ||
                picture == null || picture.Width != _rec.ReferenceWidth || picture.Height != _rec.ReferenceHeight) return false;
            return Enqueue(picture, atMs, true);
        }

        private bool Enqueue(Pixels picture, long atMs, bool extra)
        {
            if (picture == null || !_accepting || atMs < 0) return false;
            if (atMs >= LimitMs) { StopBy(TimeReason()); return false; }
            if (!extra && atMs < _nextDue) return false;
            if (!Monitor.TryEnter(_gate, extra ? 0 : Timeout.Infinite)) return false;
            try
            {
                if (_closing || !_accepting) return false;
                // Leave a slot for the next regular picture. Optional misses
                // are not skipped seconds and never delay the producer.
                if (extra && _queue.Count >= QueueLimit - 1) return false;
                bool retry = false;
                if (!extra)
                {
                    long second = atMs / EveryMs;
                    if (second < _refusedSecond) return false;
                    if (second > _refusedSecond) ConfirmMiss();
                    if (_queue.Count >= QueueLimit)
                    {
                        _refusedSecond = second;
                        return false;
                    }
                    if (_refusedSecond == second)
                    {
                        retry = true;
                        _retriesInFlight++;
                        _refusedSecond = -1;
                    }
                }
                _queue.Enqueue(new Item { Picture = picture, T = (int)atMs, Extra = extra, Segment = _segment, Retry = retry });
                _crowded = _queue.Count >= QueueLimit - 1;
                Monitor.PulseAll(_gate);
            }
            finally { Monitor.Exit(_gate); }
            _lastQueued = atMs;
            if (extra) _extras++;
            else _nextDue = (atMs / EveryMs + 1) * EveryMs;
            return true;
        }

        // Under _gate, once no further offer can recover this second.
        private void ConfirmMiss()
        {
            if (_refusedSecond < 0) return;
            _rec.Skipped++;
            _refusedSecond = -1;
        }

        // The clock of whoever shows the recording: at 20 minutes it stops,
        // even with no look coming (the game out of the front, say).
        public void CheckClock(long atMs)
        {
            if (_accepting && atMs >= LimitMs) StopBy(TimeReason());
        }

        internal static string TimeReason() { return "chegou a " + MaxMinutes + " minutos"; }

        // The small copy of the last photo written (the bar shows it: the proof
        // that the game is being photographed), and how many were written.
        // `version` moves only with a new photo: a same screen is not one.
        public Pixels Latest(out int version)
        {
            lock (_gate)
            {
                version = _latestVersion;
                return _latest;
            }
        }

        public Status Now()
        {
            lock (_gate)
                return new Status
                {
                    Shots = _rec.Shots.Count,
                    Photos = _rec.Photos,
                    Bytes = _rec.Bytes,
                    LastMs = _rec.Shots.Count == 0 ? 0 : _rec.Shots[_rec.Shots.Count - 1].T,
                    Limit = _limit,
                    Skipped = _rec.Skipped
                };
        }

        private void StopBy(string reason, bool writeFailed = false)
        {
            lock (_gate)
            {
                // Draining the queue can fail after Stop or after a normal
                // time/size limit. Keep that failure for the final decision.
                bool notify = _limit == null && !_closing;
                if (!notify && !writeFailed) return;
                if (writeFailed) WriteFailed = true;
                _limit = reason;
                _accepting = false;
                ConfirmMiss();
                if (!notify) return;
            }
            var e = Stopped;
            if (e != null) try { e(reason); } catch { }
        }

        private void WriteLoop()
        {
            while (true)
            {
                Item item;
                lock (_gate)
                {
                    while (_queue.Count == 0 && !_closing) Monitor.Wait(_gate);
                    if (_queue.Count == 0) break;
                    item = _queue.Dequeue();
                    _crowded = _queue.Count >= QueueLimit - 1;
                }
                try { Write(item); }
                catch (Exception ex)
                {
                    StopBy("não consegui salvar a foto (" + ex.Message.Trim() + ")", true);
                    lock (_gate) _queue.Clear();
                }
            }
        }

        private void Write(Item item)
        {
            if (item.Extra && _extrasDisabled) return;
            var p = item.Picture;
            bool same = _lastSaved != null && SameScreen(_lastSaved, p);
            int file = _lastFile;
            long added = 0;
            Pixels small = null;
            string photo = null, thumb = null;
            try
            {
                var before = BeforeWriteForTests;
                if (before != null) before();
                if (!same)
                {
                    long free = FreeSpace(_rec.Folder);
                    // Leave the remaining space for normal recording. The
                    // extra budget counts complete JPEG + thumbnail pairs.
                    if (item.Extra && free >= 0 && free < MinFreeToStart)
                    {
                        _extrasDisabled = true;
                        return;
                    }
                    if (free >= 0 && free < MinFreeToGoOn)
                    {
                        StopBy("o disco ficou quase cheio (" + Megabytes(free) + " livres)", true);
                        lock (_gate) _queue.Clear();
                        return;
                    }
                    long used;
                    lock (_gate) used = _rec.Bytes;
                    if (used >= MaxBytes)
                    {
                        StopBy("chegou a " + Megabytes(MaxBytes));
                        lock (_gate) _queue.Clear();
                        return;
                    }
                    file++;
                    added = SaveJpeg(p, Path.Combine(_rec.Folder, RoundRecording.PhotoName(file)), PhotoQuality, out photo);
                    small = p.Resize(Math.Max(1, p.Width / ThumbFactor), Math.Max(1, p.Height / ThumbFactor));
                    added += SaveJpeg(small, Path.Combine(_rec.Folder, RoundRecording.ThumbName(file)), ThumbQuality, out thumb);
                }
            }
            catch (Exception ex)
            {
                // Only an unpublished optional pair can be rolled back. A
                // failed CreateNew never gives us ownership of an existing file.
                if (!item.Extra || !(ex is IOException || ex is UnauthorizedAccessException ||
                    ex is ExternalException || ex is System.Security.SecurityException)) throw;
                if (photo != null)
                {
                    if (MacroLibrary.IsRedirecting(RoundRecordings.Dir) || MacroLibrary.IsRedirecting(_rec.Folder)) throw;
                    if (thumb != null) FileRetry.Run(delegate { File.Delete(thumb); });
                    FileRetry.Run(delegate { File.Delete(photo); });
                }
                _extrasDisabled = true;
                // The index requires consecutive pairs. A pre-existing file
                // would also break the next regular write at this number.
                // Stop just the gallery, preserving the last complete index
                // even if Finish is already draining the queue.
                if (file > _lastFile && (Occupied(RoundRecording.PhotoName(file)) ||
                    Occupied(RoundRecording.ThumbName(file))))
                {
                    lock (_gate)
                    {
                        _accepting = false;
                        ConfirmMiss();
                        _queue.Clear();
                        _limit = "o arquivo da próxima foto já existe";
                    }
                }
                return;
            }
            // A rollback, regular write or shared index failure must still
            // reach WriteLoop. Publish deduplication state only for whole pairs.
            if (!same)
            {
                if (item.Extra)
                {
                    _extraBytes += added;
                    if (_extraBytes >= ExtraBudget) _extrasDisabled = true;
                }
                _lastSaved = p;
                _lastFile = file;
                lock (_gate) { _latest = small; _latestVersion++; }
            }
            bool breakBefore = item.Segment != _writtenSegment;
            if (breakBefore)
            {
                _lastGrid = null;
                _usual.Clear();
                _lastMomentT = int.MinValue / 2;
            }
            var grid = Grid(p);
            double share = _lastGrid == null ? 0 : GridShare(_lastGrid, grid);
            bool moment = _lastGrid != null && IsMoment(share, item.T);
            _lastGrid = grid;
            string index = null;
            lock (_gate)
            {
                _rec.Shots.Add(new RecordingShot { T = item.T, F = file, W = p.Width, H = p.Height, BreakBefore = breakBefore });
                _writtenSegment = item.Segment;
                if (item.Retry) _retriesInFlight--;
                if (!same) { _rec.Photos = file; _rec.Bytes += added; }
                if (_rec.DurationMs < item.T) _rec.DurationMs = item.T;
                if (moment) _rec.Moments.Add(new RecordingMoment { T = item.T, Shot = _rec.Shots.Count - 1 });
                if (_rec.Shots.Count == 1 || item.T - _lastIndexT >= IndexEveryMs)
                {
                    _lastIndexT = item.T;
                    index = _rec.ToJson();
                }
            }
            // Written outside the lock: the flow's thread never waits for the disk.
            if (index != null) RoundRecording.WriteIndex(_rec.Folder, index);
            var e = Progress;
            if (e != null) try { e(); } catch { }
        }

        // Only the change of the second before counts, against the usual
        // change of the last seconds (taken before this one joins them).
        private bool IsMoment(double share, int t)
        {
            bool known = _usual.Count > 0;
            double usual = Median(_usual);
            _usual.Add(share);
            if (_usual.Count > UsualOf) _usual.RemoveAt(0);
            if (!known || share < MomentMinShare) return false;
            if (share < usual * MomentOverUsual && share - usual < MomentJump) return false;
            if (t - _lastMomentT < MomentGapMs) return false;
            _lastMomentT = t;
            return true;
        }

        private static double Median(List<double> values)
        {
            if (values.Count == 0) return 0;
            var sorted = new List<double>(values);
            sorted.Sort();
            int n = sorted.Count;
            return n % 2 == 1 ? sorted[n / 2] : (sorted[n / 2 - 1] + sorted[n / 2]) / 2.0;
        }

        // Stops taking photos, writes what is queued and the final index.
        // Null when nothing was recorded (its folder is deleted then), or
        // when the last index could not be committed and read back whole.
        public RoundRecording Finish(string reason, DateTime now)
        {
            return Finish(reason, now, null);
        }

        internal RoundRecording Finish(string reason, DateTime now, MacroFrameTiming timing)
        {
            lock (_gate)
            {
                if (_finishCalled) return _finished;
                _finishCalled = true;
                _accepting = false;
                ConfirmMiss();
                _closing = true;
                Monitor.PulseAll(_gate);
            }
            if (!WaitForWriter())
            {
                FinishError = "a gravação ainda estava guardando fotos";
                return null;
            }
            bool any;
            lock (_gate)
            {
                // A limit or write failure can drop a queued recovery.
                _rec.Skipped += _retriesInFlight;
                any = _rec.Shots.Count > 0;
                if (any)
                {
                    if (_rec.Purpose == MacroFrameRecording.Purpose && timing != null && timing.Valid())
                        _rec.ActionTiming = timing;
                    _rec.Ended = RoundRecording.TimeText(now);
                    _rec.LastUsed = _rec.Ended;
                    _rec.EndReason = _limit ?? Flow.Clean(reason, 160);
                }
            }
            if (!any)
            {
                RoundRecordings.Delete(_rec.Id);
                return null;
            }
            try
            {
                _rec.Save();
                var saved = RoundRecording.Load(_rec.Folder);
                if (saved == null || !saved.Finished || saved.Ended != _rec.Ended ||
                    saved.Shots.Count != _rec.Shots.Count || saved.Photos != _rec.Photos)
                    throw new InvalidDataException("o índice final da gravação está incompleto");
                lock (_gate) _finished = saved;
                return saved;
            }
            catch (Exception ex)
            {
                FinishError = ex.Message;
                return null;
            }
        }

        // Cancelled: nothing is kept.
        public void Abandon()
        {
            lock (_gate)
            {
                _accepting = false;
                _closing = true;
                _finishCalled = true;
                _finished = null;
                _queue.Clear();
                Monitor.PulseAll(_gate);
            }
            if (WaitForWriter()) RoundRecordings.Delete(_rec.Id);
        }

        // The writer ends once the queue is written. Asked from the writer
        // itself (a Stopped handler), it cannot wait for itself: the photo
        // being written is the last one either way.
        private bool WaitForWriter()
        {
            var w = _writer;
            return w == null || (w != Thread.CurrentThread && w.Join(15000));
        }

        // ---- the pictures ----

        // Same size, and no colour of no point moved by more than SameTolerance.
        internal static bool SameScreen(Pixels a, Pixels b)
        {
            if (a == null || b == null || a.Width != b.Width || a.Height != b.Height) return false;
            var x = a.Bgr;
            var y = b.Bgr;
            for (int i = 0; i < x.Length; i++)
            {
                int d = x[i] - y[i];
                if (d > SameTolerance || d < -SameTolerance) return false;
            }
            return true;
        }

        // The picture in a 64×36 grid: the average colour of each cell (blue,
        // green, red). By colour, not brightness: a red banner as bright as
        // the game behind it changed the screen all the same.
        internal static byte[] Grid(Pixels p)
        {
            var sum = new long[GridCols * GridRows * 3];
            var count = new int[GridCols * GridRows];
            var colOf = new int[p.Width];
            for (int x = 0; x < p.Width; x++) colOf[x] = x * GridCols / p.Width;
            var b = p.Bgr;
            for (int y = 0; y < p.Height; y++)
            {
                int row = (y * GridRows / p.Height) * GridCols;
                int o = y * p.Width * 3;
                for (int x = 0; x < p.Width; x++, o += 3)
                {
                    int i = row + colOf[x];
                    sum[i * 3] += b[o];
                    sum[i * 3 + 1] += b[o + 1];
                    sum[i * 3 + 2] += b[o + 2];
                    count[i]++;
                }
            }
            var g = new byte[sum.Length];
            for (int i = 0; i < g.Length; i++) g[i] = count[i / 3] == 0 ? (byte)0 : (byte)(sum[i] / count[i / 3]);
            return g;
        }

        // The share of the grid's cells (0..1) where a colour moved more than
        // CellTolerance. Pictures of different sizes: all of it.
        internal static double GridShare(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length || a.Length == 0) return 1.0;
            int moved = 0, cells = a.Length / 3;
            for (int c = 0; c < cells; c++)
            {
                int i = c * 3;
                if (Math.Abs(a[i] - b[i]) > CellTolerance || Math.Abs(a[i + 1] - b[i + 1]) > CellTolerance || Math.Abs(a[i + 2] - b[i + 2]) > CellTolerance) moved++;
            }
            return moved / (double)Math.Max(1, cells);
        }

        private static ImageCodecInfo _jpeg;

        private static ImageCodecInfo JpegCodec
        {
            get
            {
                if (_jpeg == null)
                    foreach (var c in ImageCodecInfo.GetImageEncoders())
                        if (c.FormatID == ImageFormat.Jpeg.Guid) { _jpeg = c; break; }
                return _jpeg;
            }
        }

        // The file's size in bytes. Remember ownership even on a later
        // encoding, flush or close failure.
        private static long SaveJpeg(Pixels p, string path, int quality, out string created)
        {
            using (var bmp = p.ToBitmap())
            using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = path;
                using (var ep = new EncoderParameters(1))
                {
                    ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)quality);
                    bmp.Save(fs, JpegCodec, ep);
                }
                fs.Flush();
                return fs.Length;
            }
        }

        private bool Occupied(string name)
        {
            string path = Path.Combine(_rec.Folder, name);
            return File.Exists(path) || Directory.Exists(path);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetDiskFreeSpaceEx(string directory, out ulong freeToCaller, out ulong total, out ulong totalFree);

        // Free bytes where the folder is; -1 when Windows does not say (then
        // it is no reason to refuse or to stop).
        internal static long FreeSpace(string folder)
        {
            var f = FreeSpaceForTests;
            if (f != null) return f(folder);
            try
            {
                ulong free, total, totalFree;
                if (!GetDiskFreeSpaceEx(folder, out free, out total, out totalFree)) return -1;
                return free > long.MaxValue ? long.MaxValue : (long)free;
            }
            catch { return -1; }
        }
    }
}
