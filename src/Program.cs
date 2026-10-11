using System;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("MacroTouch")]
[assembly: AssemblyProduct("MacroTouch")]
[assembly: AssemblyDescription("Macros e autoclique para BlueStacks e tela do PC")]
[assembly: AssemblyCompany("Adriner")]
[assembly: AssemblyCopyright("© 2026 Adriner")]
[assembly: AssemblyVersion("3.5.16.0")]
[assembly: AssemblyFileVersion("3.5.16.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace MacroTouch
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            // A configuração PerMonitorV2 do arquivo .config só é ativada se
            // EnableVisualStyles for a primeira chamada da classe Application.
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (OtherCopies.RunningFromTemp(Application.ExecutablePath, System.IO.Path.GetTempPath()))
            {
                MessageBox.Show(OtherCopies.FromTempMessage, "MacroTouch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            bool created, refused;
            var single = OtherCopies.TakeLock("MacroTouch.SingleInstance", out created, out refused);
            if (refused)
            {
                MessageBox.Show("O MacroTouch já está aberto como administrador. Feche aquele antes de abrir este.",
                    "MacroTouch", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (single)
            {
                // Another copy already open, maybe an older version from
                // another folder: say which and offer to close it, instead of
                // quitting and leaving the old one in use.
                var others = OtherCopies.ThatMatter(created, OtherCopies.Find(), Application.ExecutablePath, OtherCopies.MyVersion);
                if (!created || others.Count > 0)
                {
                    if (!OtherCopies.MakeRoom(others)) return;
                    if (!created)
                    {
                        try { created = single.WaitOne(10000); }
                        catch (AbandonedMutexException) { created = true; }
                        if (!created)
                        {
                            MessageBox.Show("O outro MacroTouch ainda está fechando. Abra este de novo em alguns segundos.",
                                "MacroTouch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                    }
                }

                // Before anything reads the settings: the ones brought from
                // Ajuda come into use; or, on the first open of a copy with
                // nothing of its own, an older copy's macros and settings are
                // offered (the copies just closed above are where to look first).
                bool problem;
                Importer.StartupNote = Importer.ApplyPending(Settings.Dir, out problem);
                Importer.StartupNoteIsProblem = problem;
                if (Importer.StartupNote == null)
                {
                    var closed = new System.Collections.Generic.List<string>();
                    foreach (var c in others) closed.Add(c.Exe);
                    Importer.StartupNote = Importer.FirstOpen(Settings.Dir, closed, delegate(string question)
                    {
                        return MessageBox.Show(question, "MacroTouch", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                                               MessageBoxDefaultButton.Button1) == DialogResult.Yes;
                    }, out problem);
                    Importer.StartupNoteIsProblem = problem;
                }
                Application.Run(new MainForm());
            }
        }
    }
}
