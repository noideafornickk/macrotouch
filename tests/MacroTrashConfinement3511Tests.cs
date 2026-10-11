using System;
using System.IO;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void WithIsolatedMacroTrash3511(Action check)
        {
            // Settings.Dir is the test executable's disposable .bin, never a
            // user's installation. Refuse to move anything in another host.
            string root = Path.GetFullPath(Settings.Dir).TrimEnd(Path.DirectorySeparatorChar);
            Assert(Path.GetFileName(root) == ".bin" && Directory.GetParent(root).Name == "tests", "o ensaio da Lixeira exige tests/.bin descartável");
            Assert(!MacroLibrary.IsRedirecting(root), "a pasta temporária dos testes leva para outro lugar");
            string expected = Path.Combine(root, "Macros");
            Equal(expected, Path.GetFullPath(MacroLibrary.Dir), "a Biblioteca do ensaio saiu da pasta temporária");
            string backup = Path.Combine(root, "macros-trash-backup-" + Guid.NewGuid().ToString("N"));
            bool isolated = false, moved = false;
            try
            {
                if (Directory.Exists(expected))
                {
                    Assert(!MacroLibrary.IsRedirecting(expected), "a Biblioteca anterior do ensaio está redirecionada");
                    Directory.Move(expected, backup); moved = true;
                }
                isolated = true;
                Directory.CreateDirectory(expected);
                check();
            }
            finally
            {
                if (isolated && Directory.Exists(expected))
                {
                    // Remove junctions themselves, never recurse through them.
                    if (MacroLibrary.IsRedirecting(expected)) Directory.Delete(expected);
                    else
                    {
                        if (Directory.Exists(MacroLibrary.TrashDir) && MacroLibrary.IsRedirecting(MacroLibrary.TrashDir))
                            Directory.Delete(MacroLibrary.TrashDir);
                        Directory.Delete(expected, true);
                    }
                }
                if (moved) Directory.Move(backup, expected);
            }
        }

        private static void AssertMacroTrashRefuses3511(string alias, string real, string outside, string scenario)
        {
            string bytes = Convert.ToBase64String(File.ReadAllBytes(real));
            DateTime write = File.GetLastWriteTimeUtc(real);
            int count = Directory.GetFiles(outside, "*", SearchOption.AllDirectories).Length;
            Equal(0, MacroLibrary.Trashed().Count, scenario + ": listou arquivos externos como Lixeira");
            Equal(0, MacroLibrary.TrashCount(), scenario + ": contou arquivos externos como Lixeira");
            Equal(0, MacroLibrary.EmptyTrash(), scenario + ": esvaziou pasta externa");
            Assert(!string.IsNullOrEmpty(MacroLibrary.LastError), scenario + ": recusa da pasta não foi informada");
            Assert(MacroLibrary.Restore(alias) == null, scenario + ": restaurou através de pasta redirecionada");
            Assert(!MacroLibrary.DeleteForever(alias), scenario + ": apagou através de pasta redirecionada");
            Assert(MacroLibrary.Restore(real) == null && !MacroLibrary.DeleteForever(real), scenario + ": aceitou caminho externo literal");
            Equal(bytes, Convert.ToBase64String(File.ReadAllBytes(real)), scenario + ": modificou ou removeu o JSON externo");
            Equal(write, File.GetLastWriteTimeUtc(real), scenario + ": regravou o JSON externo");
            Equal(count, Directory.GetFiles(outside, "*", SearchOption.AllDirectories).Length, scenario + ": criou/removeu arquivos na pasta externa");
        }

        private static void TestMacroTrashConfinement3511()
        {
            WithIsolatedMacroTrash3511(delegate
            {
                string outside = NewTempDir();
                try
                {
                    string victim = Path.Combine(outside, "victim.json");
                    StepsMacro("Sentinela externa", "desktop").Save(victim);
                    string original = Convert.ToBase64String(File.ReadAllBytes(victim));
                    MakeJunction(MacroLibrary.TrashDir, outside);
                    AssertMacroTrashRefuses3511(Path.Combine(MacroLibrary.TrashDir, "victim.json"), victim, outside, "Lixeira junction");
                    Directory.Delete(MacroLibrary.TrashDir); // junction only

                    // The same APIs must still work in an ordinary folder,
                    // including restore followed by permanent/empty removal.
                    Directory.CreateDirectory(MacroLibrary.TrashDir);
                    string source = MacroLibrary.Save(StepsMacro("normal", "desktop"), "lixeira-safe");
                    string sourceBytes = Convert.ToBase64String(File.ReadAllBytes(source));
                    Assert(MacroLibrary.Trash(source), "pasta normal recusou remover para Lixeira");
                    string trash = Path.Combine(MacroLibrary.TrashDir, Path.GetFileName(source));
                    Equal(1, MacroLibrary.Trashed().Count, "pasta normal não listou o macro removido");
                    Equal(1, MacroLibrary.TrashCount(), "pasta normal não contou o macro removido");
                    Equal(source, MacroLibrary.Restore(trash), "pasta normal não restaurou no nome livre");
                    Equal(sourceBytes, Convert.ToBase64String(File.ReadAllBytes(source)), "pasta normal mudou conteúdo na restauração");
                    Assert(!MacroLibrary.DeleteForever(source) && File.Exists(source), "Apagar de vez aceitou macro ativo");
                    Assert(MacroLibrary.Trash(source) && MacroLibrary.DeleteForever(trash), "pasta normal recusou Apagar de vez");
                    string second = MacroLibrary.Save(StepsMacro("normal 2", "desktop"), "lixeira-empty");
                    Assert(MacroLibrary.Trash(second), "não preparou Esvaziar normal");
                    Equal(1, MacroLibrary.EmptyTrash(), "pasta normal recusou Esvaziar");
                    Equal(original, Convert.ToBase64String(File.ReadAllBytes(victim)), "caminho normal tocou sentinela externa");

                    // A normal-looking Lixeira beneath a redirected Macros
                    // folder must also fail, before inspecting its contents.
                    Directory.Delete(MacroLibrary.TrashDir);
                    Directory.Delete(MacroLibrary.Dir);
                    string externalTrash = Path.Combine(outside, "Lixeira");
                    Directory.CreateDirectory(externalTrash);
                    string secondVictim = Path.Combine(externalTrash, "victim.json");
                    StepsMacro("Outra sentinela externa", "desktop").Save(secondVictim);
                    MakeJunction(MacroLibrary.Dir, outside);
                    AssertMacroTrashRefuses3511(Path.Combine(MacroLibrary.TrashDir, "victim.json"), secondVictim, outside, "Macros junction");
                    Equal(original, Convert.ToBase64String(File.ReadAllBytes(victim)), "Macros junction tocou a primeira sentinela");
                    Directory.Delete(MacroLibrary.Dir); // junction only
                    Directory.CreateDirectory(MacroLibrary.Dir);
                }
                finally
                {
                    // Detach either possible junction before cleaning only
                    // the known temporary sentinel folder.
                    if (Directory.Exists(MacroLibrary.Dir) && MacroLibrary.IsRedirecting(MacroLibrary.Dir)) Directory.Delete(MacroLibrary.Dir);
                    else if (Directory.Exists(MacroLibrary.TrashDir) && MacroLibrary.IsRedirecting(MacroLibrary.TrashDir)) Directory.Delete(MacroLibrary.TrashDir);
                    Directory.Delete(outside, true);
                }
            });
        }
    }
}
