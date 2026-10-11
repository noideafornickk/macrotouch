using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // Bringing macros and settings from an older copy (3.1). Every folder of
    // these tests lives inside the test's own folder: the "older copy" is
    // made here, with the delivered exe (only read, for what it says about
    // itself), and is checked byte for byte before and after.
    internal static partial class RegressionTests
    {
        private static string ImportBox { get { return Path.Combine(Settings.Dir, "importar-teste"); } }

        private static void FreshBox()
        {
            if (Directory.Exists(ImportBox)) Directory.Delete(ImportBox, true);
            Directory.CreateDirectory(ImportBox);
        }

        // The runner builds the real release in its own .bin folder. A manually
        // compiled legacy harness can still use the project's delivered exe.
        // Only metadata is read: no production executable is ever started.
        private static string DeliveredExe()
        {
            string releaseRoot = Environment.GetEnvironmentVariable(ReleaseFixtureOptions.Root);
            if (releaseRoot != null) return ReleaseFixtureOptions.RequireExe(releaseRoot);
            string exe = Path.GetFullPath(Path.Combine(Settings.Dir, "..", "..", "MacroTouch.exe"));
            Assert(File.Exists(exe), "o MacroTouch.exe entregue não está na pasta do projeto: " + exe);
            return exe;
        }

        // An older copy with a bit of everything: three macros, one in the
        // Lixeira, a game icon, the pre-library macro.json, a background
        // picture in its own folder, and settings pointing at all of it.
        private static string MakeOldCopy(string root)
        {
            Directory.CreateDirectory(Path.Combine(root, "Macros", "Lixeira"));
            Directory.CreateDirectory(Path.Combine(root, "Macros", ".icones"));
            File.Copy(DeliveredExe(), Path.Combine(root, "MacroTouch.exe"));
            var farm = StepsMacro("Farm", "desktop");
            farm.Save(Path.Combine(root, "Macros", "Farm.json"));
            var twice = StepsMacro("Duplicado", "emulator");
            twice.Save(Path.Combine(root, "Macros", "Duplicado.json"));
            var clash = StepsMacro("Conflito", "desktop");
            clash.Steps[0].X = 777;
            clash.Save(Path.Combine(root, "Macros", "Conflito.json"));
            StepsMacro("Velho", "desktop").Save(Path.Combine(root, "Macros", "Lixeira", "Velho.json"));
            File.WriteAllBytes(Path.Combine(root, "Macros", ".icones", "jogo.exe.png"), new byte[] { 137, 80, 78, 71, 1, 2, 3 });
            File.WriteAllText(Path.Combine(root, "macro.json"), "{\"Name\":\"antigo\",\"Steps\":[]}");
            File.WriteAllBytes(Path.Combine(root, "fundo.png"), new byte[] { 137, 80, 78, 71, 9, 9, 9 });
            var settings = new Dictionary<string, object>
            {
                { "ThemeName", "Claro" },
                { "Slot1Path", "Macros\\Conflito.json" },
                { "Slot1Pc", Path.Combine(root, "Macros", "Farm.json") },
                { "BackgroundImagePath", Path.Combine(root, "fundo.png") },
                { "CompactImagePath", @"C:\Windows\Web\Wallpaper\Windows\img0.jpg" },
                { "ChaveDoFuturo", "fica como está" },
                { "RecordKey", new Dictionary<string, object> { { "Modifiers", 0 }, { "Key", 145 } } },
                { "Speed", 2 }
            };
            File.WriteAllText(Path.Combine(root, "settings.json"), new JavaScriptSerializer().Serialize(settings));
            return root;
        }

        // Every file under `root` with its hash: what "nothing there changed" means.
        private static SortedDictionary<string, string> Fingerprint(string root)
        {
            var map = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (var sha = SHA256.Create())
                foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                    map[f.Substring(root.Length)] = Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(f))) + " " +
                                                    File.GetLastWriteTimeUtc(f).Ticks;
            return map;
        }

        private static void SameFingerprint(SortedDictionary<string, string> before, SortedDictionary<string, string> after, string what)
        {
            var diffs = new List<string>();
            foreach (var kv in before)
            {
                string now;
                if (!after.TryGetValue(kv.Key, out now)) diffs.Add("sumiu " + kv.Key);
                else if (now != kv.Value) diffs.Add("mudou " + kv.Key);
            }
            foreach (var k in after.Keys) if (!before.ContainsKey(k)) diffs.Add("apareceu " + k);
            Assert(diffs.Count == 0, what + ": " + string.Join(", ", diffs.ToArray()));
        }

        private static Dictionary<string, object> ReadJson(string path)
        {
            return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(path, Encoding.UTF8));
        }

        // Runs `act`, answering each question box that opens meanwhile with the
        // button captioned as the next answer. Returns the texts of each box.
        private static List<string[]> AnswerBoxes(Action act, params string[] answers)
        {
            var seen = new List<string[]>();
            int next = 0;
            var watch = new System.Windows.Forms.Timer { Interval = 20 };
            watch.Tick += delegate
            {
                foreach (Form f in Application.OpenForms)
                {
                    var box = f as ChoiceForm;
                    if (box == null || !box.Visible || (box.Tag as string) == "respondida") continue;
                    string want = next < answers.Length ? answers[next] : null;
                    var texts = new List<string> { box.Text };
                    IconButton pick = null;
                    foreach (var c in Tree(box))
                    {
                        var t = c as TextLabel;
                        if (t != null) texts.Add(t.Text);
                        var b = c as IconButton;
                        if (b != null && want != null && b.Caption == want) pick = b;
                    }
                    seen.Add(texts.ToArray());
                    box.Tag = "respondida";
                    next++;
                    if (pick != null) ClickControl(pick);
                    else box.Close();
                    return;
                }
            };
            watch.Start();
            try { act(); }
            finally { watch.Stop(); watch.Dispose(); }
            return seen;
        }

        // The copy: every macro, the Lixeira, the icons, the old macro.json,
        // the settings with their paths made this copy's (a macro that came
        // in numbered is named so; a picture of the old folder is copied
        // along; a setting this version does not know is kept). A macro
        // already here stays: the same is skipped, a different one makes the
        // brought one come numbered, and a second import brings no third
        // copy. The older copy is not touched, byte for byte.
        private static void TestImporterCopiesNeverMoves()
        {
            FreshBox();
            try
            {
                string oldRoot = MakeOldCopy(Path.Combine(ImportBox, "antiga", "MacroTouch"));
                string newRoot = Path.Combine(ImportBox, "nova", "MacroTouch 3.1");
                Directory.CreateDirectory(Path.Combine(newRoot, "Macros"));
                // Already here: the same Duplicado, and a different Conflito.
                File.Copy(Path.Combine(oldRoot, "Macros", "Duplicado.json"), Path.Combine(newRoot, "Macros", "Duplicado.json"));
                var mine = StepsMacro("Conflito", "desktop");
                mine.Save(Path.Combine(newRoot, "Macros", "Conflito.json"));
                byte[] mineBytes = File.ReadAllBytes(Path.Combine(newRoot, "Macros", "Conflito.json"));
                var before = Fingerprint(oldRoot);

                var src = Importer.SourceAt(oldRoot, null, true);
                Assert(src != null, "a cópia antiga não foi reconhecida");
                Equal(3, src.Macros, "macros contados na cópia antiga");
                Equal(1, src.Trashed, "itens da Lixeira contados na cópia antiga");
                Assert(src.HasSettings, "a cópia antiga não mostrou ter configurações");
                Assert(src.Version.Length > 0, "a versão da cópia antiga não foi lida do exe dela");

                var r = Importer.Copy(src, newRoot, true, true);
                Equal("", string.Join(" | ", r.Failed.ToArray()), "a cópia falhou em algo");
                Equal(2, r.Copied, "macros trazidos (Farm e o Conflito numerado)");
                Equal(1, r.Same, "o Duplicado idêntico não foi pulado");
                Equal(1, r.Renamed, "o Conflito diferente não entrou numerado");
                Equal(1, r.Trash, "o item da Lixeira não veio");
                Assert(File.ReadAllBytes(Path.Combine(newRoot, "Macros", "Farm.json")).Length > 0, "o Farm não veio");
                Assert(Convert.ToBase64String(File.ReadAllBytes(Path.Combine(newRoot, "Macros", "Conflito.json"))) == Convert.ToBase64String(mineBytes),
                    "o Conflito que já estava aqui foi trocado pelo da cópia antiga");
                var numbered = Macro.Load(Path.Combine(newRoot, "Macros", "Conflito 2.json"));
                Assert(numbered != null, "o Conflito trazido não entrou como \"Conflito 2\"");
                Equal("Conflito 2", numbered.Name, "o nome dentro do Conflito trazido não acompanhou o número");
                Equal(777, numbered.Steps[0].X, "o Conflito numerado não é o da cópia antiga");
                Assert(File.Exists(Path.Combine(newRoot, "Macros", "Lixeira", "Velho.json")), "a Lixeira não veio");
                Assert(File.Exists(Path.Combine(newRoot, "Macros", ".icones", "jogo.exe.png")), "o ícone do jogo não veio");
                Assert(File.Exists(Path.Combine(newRoot, "macro.json")), "o macro.json anterior à Biblioteca não veio");

                var s = ReadJson(Path.Combine(newRoot, "settings.json"));
                Equal("Macros\\Conflito 2.json", (string)s["Slot1Path"], "a vaga não aponta para o Conflito que veio numerado");
                Equal("Macros\\Farm.json", (string)s["Slot1Pc"], "o caminho da pasta antiga não virou desta cópia");
                Equal(Path.Combine(newRoot, "fundo.png"), (string)s["BackgroundImagePath"], "o fundo da pasta antiga não veio para esta");
                Assert(File.Exists(Path.Combine(newRoot, "fundo.png")), "a imagem de fundo não foi copiada");
                Equal(@"C:\Windows\Web\Wallpaper\Windows\img0.jpg", (string)s["CompactImagePath"], "uma imagem de fora das pastas mudou de caminho");
                Equal("Claro", (string)s["ThemeName"], "o estilo não veio");
                Equal("fica como está", (string)s["ChaveDoFuturo"], "uma configuração desconhecida desta versão foi descartada");
                Equal(145, Convert.ToInt32(((IDictionary)s["RecordKey"])["Key"]), "a tecla de gravar não veio");
                SameFingerprint(before, Fingerprint(oldRoot), "a cópia antiga mudou");

                // Again (Ajuda used twice): nothing new, no "Conflito 3", settings not over the ones here.
                var again = Importer.Copy(src, newRoot, true, true);
                Equal(0, again.Copied, "a segunda vez trouxe macros de novo");
                Equal(0, again.Trash, "a segunda vez trouxe a Lixeira de novo");
                Equal(4, again.Same, "a segunda vez não reconheceu os já trazidos (3 macros e 1 da Lixeira)");
                Assert(!File.Exists(Path.Combine(newRoot, "Macros", "Conflito 3.json")), "a segunda vez criou um \"Conflito 3\"");
                Assert(again.Failed.Count == 1 && again.Failed[0].Contains("já tem configurações"),
                    "a segunda vez não recusou escrever por cima das configurações daqui: " + string.Join(" | ", again.Failed.ToArray()));
                SameFingerprint(before, Fingerprint(oldRoot), "a segunda vez mudou a cópia antiga");

                // A picture path that climbs out of this copy's folder is not
                // followed: from the older copy it reaches a real picture
                // (ImportBox\fora.png); from this one, a place outside it.
                var climbs = ReadJson(Path.Combine(oldRoot, "settings.json"));
                string other = MakeOldCopy(Path.Combine(ImportBox, "outra", "MacroTouch"));
                climbs["BackgroundImagePath"] = "..\\..\\fora.png";
                File.WriteAllText(Path.Combine(other, "settings.json"), new JavaScriptSerializer().Serialize(climbs));
                File.WriteAllBytes(Path.Combine(ImportBox, "fora.png"), new byte[] { 1 });
                string third = Path.Combine(ImportBox, "terceira", "x", "MacroTouch");
                string escape = Path.Combine(ImportBox, "terceira", "fora.png");
                Directory.CreateDirectory(third);
                Importer.Copy(Importer.SourceAt(other, null, true), third, true, true);
                Assert(!File.Exists(escape), "um caminho de imagem saiu da pasta desta cópia e gravou em " + escape);
                Equal("..\\..\\fora.png", (string)ReadJson(Path.Combine(third, "settings.json"))["BackgroundImagePath"],
                    "o caminho que sai da pasta foi reescrito");

                // The same folder: refused.
                var self = Importer.Copy(src, oldRoot, true, true);
                Assert(self.Failed.Count == 1 && self.Copied == 0, "copiar a pasta para ela mesma não foi recusado");
                SameFingerprint(before, Fingerprint(oldRoot), "copiar para ela mesma mudou a cópia antiga");
            }
            finally
            {
                if (Directory.Exists(ImportBox)) Directory.Delete(ImportBox, true);
            }
        }

        // Where older copies are found: the exe must say it is MacroTouch (a
        // folder with data and a look-alike exe is not one), there must be
        // something to bring, this copy is never its own source, the newest
        // comes first; a shortcut is followed to its folder; a folder picked
        // by hand needs only the data, and its Macros folder means the folder
        // above.
        private static void TestImporterFindsOlderCopies()
        {
            FreshBox();
            try
            {
                string a = MakeOldCopy(Path.Combine(ImportBox, "vizinhas", "MacroTouch 2.9"));
                string b = MakeOldCopy(Path.Combine(ImportBox, "vizinhas", "MacroTouch 3.0"));
                string me = Path.Combine(ImportBox, "vizinhas", "MacroTouch 3.1");
                Directory.CreateDirectory(me);
                File.Copy(DeliveredExe(), Path.Combine(me, "MacroTouch.exe"));
                File.WriteAllText(Path.Combine(me, "settings.json"), "{}");
                string empty = Path.Combine(ImportBox, "vizinhas", "MacroTouch vazio");
                Directory.CreateDirectory(empty);
                File.Copy(DeliveredExe(), Path.Combine(empty, "MacroTouch.exe"));
                string lookAlike = Path.Combine(ImportBox, "vizinhas", "Parecido");
                Directory.CreateDirectory(Path.Combine(lookAlike, "Macros"));
                File.Copy(Path.Combine(Environment.SystemDirectory, "notepad.exe"), Path.Combine(lookAlike, "MacroTouch.exe"));
                StepsMacro("Qualquer", "desktop").Save(Path.Combine(lookAlike, "Macros", "Qualquer.json"));
                // b used more recently than a.
                foreach (var f in Directory.GetFiles(a, "*", SearchOption.AllDirectories)) File.SetLastWriteTime(f, DateTime.Now.AddDays(-10));
                foreach (var f in Directory.GetFiles(b, "*", SearchOption.AllDirectories)) File.SetLastWriteTime(f, DateTime.Now.AddDays(-1));

                var around = Importer.Around(me);
                Assert(around.Contains(Path.Combine(ImportBox, "vizinhas")), "a pasta de cima não entrou na procura");
                var places = new List<KeyValuePair<string, string>>();
                foreach (var d in around) places.Add(new KeyValuePair<string, string>(d, null));
                var found = Importer.Sources(places, me);
                var roots = new List<string>();
                foreach (var s in found) roots.Add(s.Root);
                Equal(Path.GetFullPath(b) + " | " + Path.GetFullPath(a), string.Join(" | ", roots.ToArray()),
                    "as cópias achadas não são só as duas antigas, a mais recente primeiro");

                // A shortcut, followed to its folder.
                string lnk = Path.Combine(ImportBox, "MacroTouch antigo.lnk");
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(shellType);
                object link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                link.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { Path.Combine(a, "MacroTouch.exe") });
                link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(link);
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
                Equal(Path.Combine(a, "MacroTouch.exe"), Importer.ResolveShortcut(lnk), "o atalho não levou ao exe da cópia antiga");

                // By hand: the data is enough; the Macros folder means the folder above.
                Assert(Importer.SourceAt(lookAlike, null, true) == null, "um exe que não é o MacroTouch fez a pasta passar por cópia antiga");
                var byHand = Importer.SourceAt(Path.Combine(lookAlike, "Macros"), null, false);
                Assert(byHand != null && string.Equals(byHand.Root, Path.GetFullPath(lookAlike), StringComparison.OrdinalIgnoreCase),
                    "escolhida a pasta Macros, a origem não virou a pasta de cima");
                Assert(Importer.SourceAt(empty, null, false) == null, "uma pasta sem nada para trazer foi aceita");

                // Fresh: nothing of its own yet.
                string fresh = Path.Combine(ImportBox, "fresca");
                Directory.CreateDirectory(Path.Combine(fresh, "Macros", "Lixeira"));
                Assert(Importer.IsFresh(fresh), "uma cópia sem nada não foi dada como nova");
                File.WriteAllText(Path.Combine(fresh, "Macros", "Lixeira", "x.json"), "{}");
                Assert(!Importer.IsFresh(fresh), "com um item na Lixeira, a cópia foi dada como nova");
                File.Delete(Path.Combine(fresh, "Macros", "Lixeira", "x.json"));
                File.WriteAllText(Path.Combine(fresh, Importer.PendingName), "{}");
                Assert(!Importer.IsFresh(fresh), "com configurações esperando para entrar, a cópia foi dada como nova");
            }
            finally
            {
                if (Directory.Exists(ImportBox)) Directory.Delete(ImportBox, true);
            }
        }

        // The first open asks once, only for a copy with nothing of its own:
        // "no" copies nothing; "yes" copies and says what came; a copy that
        // has anything is never asked. Settings brought from Ajuda come in at
        // the next start, the ones they replace kept beside them; held by
        // another program, they wait for the next start and it is said.
        private static void TestFirstOpenAndPendingSettings()
        {
            FreshBox();
            try
            {
                string oldRoot = MakeOldCopy(Path.Combine(ImportBox, "antiga", "MacroTouch"));
                var before = Fingerprint(oldRoot);
                string root = Path.Combine(ImportBox, "nova", "MacroTouch");
                Directory.CreateDirectory(root);
                Importer.FindForTests = delegate { return new List<Importer.Source> { Importer.SourceAt(oldRoot, null, true) }; };
                var questions = new List<string>();
                bool problem;
                string note = Importer.FirstOpen(root, null, delegate(string q) { questions.Add(q); return false; }, out problem);
                Equal(1, questions.Count, "a primeira abertura não perguntou");
                StringContains(questions[0], oldRoot, "a pergunta não disse onde está a outra cópia");
                StringContains(questions[0], "Nada é movido nem apagado", "a pergunta não disse que a outra cópia fica intacta");
                Assert(note == null && Importer.IsFresh(root), "respondido \"Não\", algo foi copiado");

                note = Importer.FirstOpen(root, null, delegate(string q) { questions.Add(q); return true; }, out problem);
                Equal(2, questions.Count, "a segunda primeira-abertura não perguntou");
                Assert(!problem, "a cópia da primeira abertura acusou problema: " + note);
                StringContains(note, "Trazido da versão", "a nota da primeira tela não disse de onde veio");
                Assert(File.Exists(Path.Combine(root, "settings.json")) && File.Exists(Path.Combine(root, "Macros", "Farm.json")),
                    "respondido \"Sim\", as configurações e os macros não vieram");
                note = Importer.FirstOpen(root, null, delegate(string q) { questions.Add(q); return true; }, out problem);
                Assert(note == null && questions.Count == 2, "uma cópia que já tem as suas coisas foi perguntada de novo");
                SameFingerprint(before, Fingerprint(oldRoot), "a primeira abertura mudou a cópia antiga");

                // Settings waiting from Ajuda.
                Assert(Importer.ApplyPending(root, out problem) == null, "sem nada esperando, algo foi aplicado");
                File.WriteAllText(Path.Combine(root, "settings.json"), "{\"ThemeName\":\"Escuro\"}");
                File.WriteAllText(Path.Combine(root, Importer.PendingName), "{\"ThemeName\":\"Claro\"}");
                using (new FileStream(Path.Combine(root, "settings.json"), FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    note = Importer.ApplyPending(root, out problem);
                    Assert(problem, "com o settings.json preso, a troca não acusou problema");
                    StringContains(note, Importer.PendingName, "a nota não disse onde as configurações ficaram esperando");
                }
                Assert(File.Exists(Path.Combine(root, Importer.PendingName)), "com a troca falhando, as configurações trazidas se perderam");
                Equal("Escuro", (string)ReadJson(Path.Combine(root, "settings.json"))["ThemeName"], "a troca falha mexeu no settings.json");
                note = Importer.ApplyPending(root, out problem);
                Assert(!problem && note != null, "as configurações trazidas não entraram: " + note);
                Equal("Claro", (string)ReadJson(Path.Combine(root, "settings.json"))["ThemeName"], "as configurações trazidas não estão em uso");
                Equal("Escuro", (string)ReadJson(Path.Combine(root, Importer.BeforeImportName))["ThemeName"], "as configurações de antes não foram guardadas");
                Assert(!File.Exists(Path.Combine(root, Importer.PendingName)), "o arquivo de espera ficou depois de aplicado");
            }
            finally
            {
                Importer.FindForTests = null;
                if (Directory.Exists(ImportBox)) Directory.Delete(ImportBox, true);
            }
        }

        // Ajuda > Trazer de outra versão, as a person goes through it: the copy
        // found, "Macros e configurações", the summary. The macros are here at
        // once; the settings wait for the next start (this window saves its own
        // when it closes). Cancelar copies nothing; a folder picked by hand that
        // has nothing is refused and said.
        private static void TestHelpBringsFromOtherVersion()
        {
            ResetFormState();
            FreshBox();
            var brought = new List<string>();
            // What was here before the test (another group's, or none): only what the import made goes.
            var kept = new List<string>();
            foreach (var p in new[] { Path.Combine(MacroLibrary.TrashDir, "Velho.json"), Path.Combine(MacroLibrary.IconsDir, "jogo.exe.png"),
                                      Path.Combine(Settings.Dir, "macro.json"), Path.Combine(Settings.Dir, "fundo.png"),
                                      Path.Combine(MacroLibrary.Dir, "Conflito 2.json") })
                if (File.Exists(p)) kept.Add(p);
            try
            {
                string oldRoot = MakeOldCopy(Path.Combine(ImportBox, "antiga", "MacroTouch"));
                var before = Fingerprint(oldRoot);
                foreach (var f in Directory.GetFiles(Path.Combine(oldRoot, "Macros"), "*.json"))
                    if (File.Exists(Path.Combine(MacroLibrary.Dir, Path.GetFileName(f))))
                        File.Delete(Path.Combine(MacroLibrary.Dir, Path.GetFileName(f)));   // leftovers of an earlier run
                Importer.FindForTests = delegate { return new List<Importer.Source> { Importer.SourceAt(oldRoot, null, true) }; };
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    GoTo(form, "ajuda");
                    var page = PageOf(form, "ajuda");
                    var button = (IconButton)PageField(page, "_bring");
                    Assert(button.Visible && button.Enabled, "o botão Trazer de outra versão não está na Ajuda");
                    CheckLayout((Control)page, "Ajuda com o botão de trazer");

                    var boxes = AnswerBoxes(delegate { ClickControl(button); }, "Cancelar");
                    Equal(1, boxes.Count, "Cancelar não encerrou na primeira pergunta");
                    Assert(!File.Exists(Path.Combine(MacroLibrary.Dir, "Farm.json")), "Cancelar copiou algo");

                    boxes = AnswerBoxes(delegate { ClickControl(button); }, "Usar esta", "Macros e configurações", "OK");
                    Equal(3, boxes.Count, "o caminho de trazer não teve as três caixas (achada, configurações, resumo)");
                    StringContains(string.Join(" ", boxes[0]), oldRoot, "a primeira caixa não disse onde está a outra cópia");
                    foreach (var f in Directory.GetFiles(Path.Combine(oldRoot, "Macros"), "*.json"))
                    {
                        string here = Path.Combine(MacroLibrary.Dir, Path.GetFileName(f));
                        brought.Add(here);
                        Assert(File.Exists(here), "o macro " + Path.GetFileName(f) + " não veio para a Biblioteca");
                    }
                    Assert(File.Exists(Path.Combine(Settings.Dir, Importer.PendingName)), "as configurações não ficaram esperando a próxima abertura");
                    StringContains(string.Join(" ", boxes[2]), "próxima vez que o MacroTouch abrir", "o resumo não disse quando as configurações entram");
                    SameFingerprint(before, Fingerprint(oldRoot), "trazer pela Ajuda mudou a cópia antiga");

                    // By hand, a folder with nothing to bring.
                    string nothing = Path.Combine(ImportBox, "nada");
                    Directory.CreateDirectory(nothing);
                    MainForm.PickFolderForTests = delegate { return nothing; };
                    boxes = AnswerBoxes(delegate { ClickControl(button); }, "Outra pasta...", "OK");
                    Equal(2, boxes.Count, "a pasta sem nada não foi recusada com uma caixa");
                    StringContains(string.Join(" ", boxes[1]), "não tem macros nem configurações", "a recusa não disse por quê");
                    GoTo(form, "controle");
                    form.Hide();
                }
            }
            finally
            {
                Importer.FindForTests = null;
                MainForm.PickFolderForTests = null;
                foreach (var p in brought) if (File.Exists(p)) File.Delete(p);
                foreach (var p in new[] { Path.Combine(MacroLibrary.TrashDir, "Velho.json"), Path.Combine(MacroLibrary.IconsDir, "jogo.exe.png"),
                                          Path.Combine(Settings.Dir, "macro.json"), Path.Combine(Settings.Dir, "fundo.png"),
                                          Path.Combine(MacroLibrary.Dir, "Conflito 2.json") })
                    if (!kept.Contains(p) && File.Exists(p)) File.Delete(p);
                foreach (var name in new[] { Importer.PendingName, Importer.BeforeImportName })
                    if (File.Exists(Path.Combine(Settings.Dir, name))) File.Delete(Path.Combine(Settings.Dir, name));
                if (Directory.Exists(ImportBox)) Directory.Delete(ImportBox, true);
                ResetFormState();
            }
        }
    }
}
