using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace MacroTouch
{
    // Another MacroTouch already running: which version, from which folder,
    // and closing it on request. Only one copy may run (the global keys, the
    // library), and with two versions on a machine the old one kept being the
    // one in use: the new one said "O MacroTouch já está aberto" and quit,
    // without saying which copy that was or where it lived.
    internal static class OtherCopies
    {
        internal sealed class Copy
        {
            public int Pid;
            public string Exe = "";       // full path
            public string Version = "";   // "2.9.4"; empty when unknown
            public DateTime Started;      // with the id, which Windows reuses, tells the process apart
        }

        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        private const int SW_RESTORE = 9;

        // This program's version as people read it: 2.9.6.
        public static string MyVersion
        {
            get { return Short(Assembly.GetExecutingAssembly().GetName().Version); }
        }

        internal static string Short(Version v)
        {
            return v == null ? "" : v.Major + "." + v.Minor + "." + Math.Max(0, v.Build);
        }

        internal static string Short(string fileVersion)
        {
            Version v;
            return Version.TryParse((fileVersion ?? "").Trim(), out v) ? Short(v) : "";
        }

        // Every other running copy in this Windows session is identified by
        // its product/company metadata, not by its current file name. Thus a
        // renamed copy ("Farmador.exe") still counts, while an unrelated
        // "MacroTouch-notas.exe" does not. A process Windows will not let us
        // read (for example an elevated one) is skipped; the single-instance
        // lock still reports that something is open, but we never offer to
        // close an unidentifiable process. A copy of another signed-in user
        // is theirs (their keys, their files) and never blocks this one, as
        // the session's single-instance lock never did.
        public static List<Copy> Find()
        {
            var list = new List<Copy>();
            int me, session;
            using (var self = Process.GetCurrentProcess()) { me = self.Id; session = self.SessionId; }
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == me || p.SessionId != session) continue;
                    string exe = p.MainModule.FileName;   // throws when Windows will not tell: skipped
                    var info = FileVersionInfo.GetVersionInfo(exe);
                    // Do not use the process file name as an identity gate. A
                    // real copy may have been renamed (for example to
                    // Farmador.exe), while an unrelated program can be named
                    // MacroTouch*. The product metadata is the safer gate.
                    if (!IsMacroTouch(info.ProductName, info.OriginalFilename, info.CompanyName)) continue;
                    list.Add(new Copy { Pid = p.Id, Exe = exe, Version = Short(info.FileVersion), Started = p.StartTime });
                }
                catch { }
                finally { p.Dispose(); }
            }
            return list;
        }

        // What a file says about itself. Since 2.7 MacroTouch carries both a
        // product and company name. A product-less executable whose original
        // name happens to be MacroTouch.exe is deliberately *not* trusted:
        // that metadata is trivial for another program to share, and treating
        // it as a legacy copy could close or move the wrong application.
        internal static bool IsMacroTouch(string product, string originalFileName, string company)
        {
            return string.Equals(product, "MacroTouch", StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(company, "Adriner", StringComparison.OrdinalIgnoreCase);
        }

        // The process of a copy found earlier, if it is still that copy.
        // Windows reuses process ids: while the question was on screen the
        // copy could have closed and its id gone to another program, which
        // must not be asked to close. Null: that copy is gone.
        private static Process Reopen(Copy c)
        {
            Process p = null;
            try
            {
                p = Process.GetProcessById(c.Pid);
                // Hold the process before checking it. Without this, every
                // read and the action after it look the process up again by
                // its id; with the handle open, Windows cannot give that id to
                // another program until the caller disposes of it.
                var held = p.Handle;
                if (p.StartTime == c.Started && c.Exe.Length > 0 &&
                    string.Equals(p.MainModule.FileName, c.Exe, StringComparison.OrdinalIgnoreCase))
                    return p;
            }
            catch { }
            if (p != null) p.Dispose();
            return null;
        }

        public static string Describe(Copy c)
        {
            string version = c.Version.Length > 0 ? "versão " + c.Version : "versão desconhecida";
            string folder = c.Exe.Length > 0 ? Path.GetDirectoryName(c.Exe) : "pasta desconhecida";
            return version + ", na pasta " + folder;
        }

        // Opened from inside the zip, Windows runs the exe from a temporary
        // folder (Temp1_MacroTouch.zip, 7zO..., Rar$EX...) and everything
        // recorded there is lost when that folder is cleaned. No copy of
        // the app has a reason to live under the temporary folder.
        internal static bool RunningFromTemp(string exePath, string tempPath)
        {
            return RunningFromTemp(exePath, tempPath,
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        }

        // Without TMP and TEMP, Windows hands out the profile folder, or the
        // Windows folder, as the temporary one; a TEMP set to C:\ or C:\Users
        // is no better. Such a folder holds the Desktop and Documents, and
        // every copy there would be "inside the zip" and refuse to open. Only
        // a folder that holds neither the profile nor Windows counts.
        internal static bool RunningFromTemp(string exePath, string tempPath, string profile, string windows)
        {
            try
            {
                string exe = Path.GetFullPath(exePath);
                string temp = Path.GetFullPath(tempPath).TrimEnd('\\') + "\\";
                foreach (var kept in new[] { profile, windows })
                    if (!string.IsNullOrEmpty(kept) &&
                        (Path.GetFullPath(kept).TrimEnd('\\') + "\\").StartsWith(temp, StringComparison.OrdinalIgnoreCase)) return false;
                return exe.StartsWith(temp, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        internal const string FromTempMessage =
            "O MacroTouch foi aberto de dentro do zip, numa pasta temporária do Windows. O que você gravar " +
            "ali se perde quando o Windows limpar essa pasta.\n\n" +
            "Feche esta mensagem, extraia o zip (botão direito no zip > Extrair tudo...) e abra o MacroTouch.exe " +
            "da pasta extraída.";

        // The single-instance lock. When a copy running as administrator holds
        // it, Windows refuses this one access to it: that is "already open",
        // not a reason for the error box of an unhandled exception.
        internal static Mutex TakeLock(string name, out bool created, out bool refused)
        {
            refused = false;
            try { return new Mutex(true, name, out created); }
            catch (UnauthorizedAccessException)
            {
                created = false;
                refused = true;
                return null;
            }
        }

        // The copies that keep this one from starting. Holding the lock, this
        // copy is the one that stays: an identical copy started by the same
        // double click (same file, same version) finds the lock taken, says
        // "O MacroTouch já está aberto", brings this one forward and quits.
        // Counting it as "another copy open" made both quit.
        internal static List<Copy> ThatMatter(bool holdsLock, IList<Copy> others, string myExe, string myVersion)
        {
            var list = new List<Copy>();
            foreach (var c in others)
                if (!(holdsLock && SameAsMe(c, myExe, myVersion))) list.Add(c);
            return list;
        }

        public static bool SameAsMe(Copy c, string myExe, string myVersion)
        {
            if (c.Exe.Length == 0 || string.IsNullOrEmpty(myExe)) return false;
            try
            {
                return string.Equals(Path.GetFullPath(c.Exe), Path.GetFullPath(myExe), StringComparison.OrdinalIgnoreCase) &&
                       c.Version == myVersion;
            }
            catch { return false; }
        }

        // What to ask when other copies are open.
        public static string Question(IList<Copy> others, string myExe, string myVersion)
        {
            var sb = new StringBuilder();
            sb.Append(others.Count == 1 ? "Já tem outro MacroTouch aberto:" : "Já tem outros MacroTouch abertos:");
            foreach (var c in others) sb.Append("\n• ").Append(Describe(c));
            var me = new Copy { Exe = myExe ?? "", Version = myVersion ?? "" };
            sb.Append("\n\nEste é a ").Append(Describe(me)).Append('.');
            sb.Append("\n\nFechar ").Append(others.Count == 1 ? "o outro" : "os outros").Append(" e abrir este?");
            sb.Append("\n(Só um MacroTouch pode ficar aberto por vez.)");
            return sb.ToString();
        }

        // Asks each copy to close, as the X of its window would (it stops its
        // macros and saves), and waits. False: someone is still running.
        public static bool CloseAll(IList<Copy> copies, int waitMs)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(waitMs);
            foreach (var c in copies)
            {
                using (var p = Reopen(c))
                {
                    if (p == null) continue;   // already gone
                    try { p.CloseMainWindow(); }
                    catch { }
                }
            }
            foreach (var c in copies)
            {
                using (var p = Reopen(c))
                {
                    if (p == null) continue;   // gone
                    int left = (int)Math.Max(0, (deadline - DateTime.UtcNow).TotalMilliseconds);
                    try { if (!p.WaitForExit(left)) return false; }
                    catch { return false; }
                }
            }
            return true;
        }

        // At startup, before the main window: when another copy is open, say
        // which and offer to close it. False: this copy must not start.
        public static bool MakeRoom(IList<Copy> others)
        {
            string myExe = Application.ExecutablePath;
            string mine = MyVersion;
            if (others.Count == 0)
            {
                // The single-instance lock is held by a copy Windows will not show.
                MessageBox.Show("O MacroTouch já está aberto.", "MacroTouch", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            if (others.Count == 1 && SameAsMe(others[0], myExe, mine))
            {
                MessageBox.Show("O MacroTouch já está aberto.", "MacroTouch", MessageBoxButtons.OK, MessageBoxIcon.Information);
                BringToFront(others[0]);
                return false;
            }
            var answer = MessageBox.Show(Question(others, myExe, mine), "MacroTouch",
                                         MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
            if (answer != DialogResult.Yes) return false;
            if (!CloseAll(others, 10000))
            {
                MessageBox.Show("O outro MacroTouch não fechou (ele pode estar pedindo alguma confirmação). " +
                                "Feche-o e abra este de novo.", "MacroTouch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            return true;
        }

        private static void BringToFront(Copy c)
        {
            try
            {
                using (var p = Reopen(c))
                {
                    if (p == null) return;
                    IntPtr h = p.MainWindowHandle;
                    if (h == IntPtr.Zero) return;
                    if (Native.IsIconic(h)) ShowWindow(h, SW_RESTORE);
                    SetForegroundWindow(h);
                }
            }
            catch { }
        }
    }
}
