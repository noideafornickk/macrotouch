using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;

namespace MacroTouch
{
    // The game's icon in 256 px, for the large faded picture behind the
    // selected automation's card. The library keeps a 32 px copy for the
    // lists; enlarged 7 times, that one would be a blur. This one is taken
    // from the executable once and kept beside it (".icones\<processo>.256.png"),
    // so the picture stays after the game updates or moves.
    //
    // Games such as Roblox install every update in a new versioned folder
    // and delete the old one, so the path saved with a macro goes stale
    // within a week. The executable is looked for, in order: where it was
    // recorded, in the running game, and beside the recorded folder (a newer
    // "version-..." sibling with the same file name).
    public static class AppIcons
    {
        public const int Size = 256;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint PrivateExtractIcons(string file, int index, int cx, int cy,
                                                       IntPtr[] icons, uint[] ids, uint count, uint flags);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr icon);

        private static readonly Dictionary<string, Image> Cache = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DateTime> Missing = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private static string CachePath(string process)
        {
            return Path.Combine(MacroLibrary.IconsDir, MacroLibrary.Sanitize(process) + ".256.png");
        }

        // The large icon of `process`, or null. A miss is asked again at most
        // every 20 s (the game may open later), never on every repaint.
        public static Image For(string process, string recordedExe)
        {
            if (string.IsNullOrEmpty(process)) return null;
            Image img;
            if (Cache.TryGetValue(process, out img)) return img;
            DateTime missedAt;
            if (Missing.TryGetValue(process, out missedAt) && (DateTime.UtcNow - missedAt).TotalSeconds < 20) return null;

            img = LoadCached(process);
            if (img == null)
            {
                foreach (var exe in Candidates(process, recordedExe))
                {
                    using (var bmp = Extract(exe, Size))
                    {
                        if (bmp == null) continue;
                        try
                        {
                            MacroLibrary.Ensure();
                            if (!Directory.Exists(MacroLibrary.IconsDir)) Directory.CreateDirectory(MacroLibrary.IconsDir);
                            bmp.Save(CachePath(process), System.Drawing.Imaging.ImageFormat.Png);
                        }
                        catch { }
                        img = new Bitmap(bmp);
                        break;
                    }
                }
            }
            if (img == null) { Missing[process] = DateTime.UtcNow; return null; }
            Missing.Remove(process);
            Cache[process] = img;
            return img;
        }

        private static Image LoadCached(string process)
        {
            try
            {
                var path = CachePath(process);
                if (!File.Exists(path)) return null;
                return Image.FromStream(new MemoryStream(File.ReadAllBytes(path)));
            }
            catch { return null; }
        }

        internal static IEnumerable<string> Candidates(string process, string recordedExe)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string safe;
            if (Macro.TryNormalizeLocalExecutablePath(recordedExe, out safe) && safe.Length > 0 && File.Exists(safe) && seen.Add(safe))
                yield return safe;

            // The running game, found by its process name.
            var running = new List<string>();
            try
            {
                foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(process)))
                {
                    try
                    {
                        var path = Native.ExePathOfProcess((uint)p.Id);
                        if (!string.IsNullOrEmpty(path)) running.Add(path);
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
            foreach (var path in running)
                if (Macro.TryNormalizeLocalExecutablePath(path, out safe) && safe.Length > 0 && File.Exists(safe) && seen.Add(safe))
                    yield return safe;

            // A newer versioned folder beside the recorded one.
            if (!string.IsNullOrEmpty(safe = SiblingVersion(recordedExe)) && seen.Add(safe)) yield return safe;
        }

        // "version-7e0f4a4b…" (Roblox), "app-1.0.9215" (Discord and the other
        // Squirrel installs), "1.2.3": a folder named after a version, and
        // which kind. Null for anything else: every RPG Maker game is
        // Game.exe, and the folder beside one is another game.
        internal static string VersionKind(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return null;
            var m = System.Text.RegularExpressions.Regex.Match(folder,
                @"^(?:(version-|app-)[0-9a-z]+(?:[.\-_][0-9a-z]+)*|(\d+(?:\.\d+)+))$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            return m.Groups[1].Success ? m.Groups[1].Value.ToLowerInvariant() : "numeric";
        }

        private static string SiblingVersion(string recordedExe)
        {
            try
            {
                string safe;
                if (!Macro.TryNormalizeLocalExecutablePath(recordedExe, out safe) || safe.Length == 0) return null;
                var dir = Path.GetDirectoryName(safe);
                var parent = dir == null ? null : Path.GetDirectoryName(dir);
                if (parent == null || !Directory.Exists(parent)) return null;
                string name = Path.GetFileName(safe);
                string kind = VersionKind(Path.GetFileName(dir));
                if (kind == null) return null;   // not a versioned install: a sibling is another program
                string best = null;
                DateTime bestTime = DateTime.MinValue;
                foreach (var sub in Directory.GetDirectories(parent))
                {
                    if (VersionKind(Path.GetFileName(sub)) != kind) continue;
                    var candidate = Path.Combine(sub, name);
                    if (!File.Exists(candidate)) continue;
                    var t = File.GetLastWriteTimeUtc(candidate);
                    if (t > bestTime) { best = candidate; bestTime = t; }
                }
                return best;
            }
            catch { return null; }
        }

        // The executable's first icon at `size`, keeping its transparency.
        internal static Bitmap Extract(string exe, int size)
        {
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return null;
            var handles = new IntPtr[1];
            var ids = new uint[1];
            uint got;
            try { got = PrivateExtractIcons(exe, 0, size, size, handles, ids, 1, 0); }
            catch { return null; }
            if (got == 0 || got == 0xFFFFFFFF || handles[0] == IntPtr.Zero) return null;
            try
            {
                // Windows hands back the largest frame the file has, scaled to
                // `size` when there is no frame that big.
                using (var icon = Icon.FromHandle(handles[0]))
                using (var bmp = icon.ToBitmap())
                    return new Bitmap(bmp);
            }
            catch { return null; }
            finally { DestroyIcon(handles[0]); }
        }
    }
}
