using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // What the independent review of 3.1 found, each at its boundary: another
    // instance's device kept, a run's instance changed by a check, `adb connect`
    // repeated on an instance listed offline, the window and the size of two
    // instances paired; the importer at a drive's root, a macro saved again, a
    // long name; Windows' shutdown held by a question; the chip, the wait for
    // BlueStacks, the info line, the import's note; the Vigia's second opinion,
    // a hung game, a black window picture, black points; a drag with the mouse
    // taken away; retries of errors that do not pass; the Windows version.
    internal static partial class RegressionTests
    {
        // --- BlueStacks -------------------------------------------------------------

        private static void TestAimPinAndConnect()
        {
            var serial = typeof(Adb).GetProperty("Serial").GetSetMethod(true);

            // From an instance aimed at to "the only one" (the other's window
            // put away, its Android still listed): the device is let go.
            var adb = UninitializedAdb();
            adb.AimAt(5556, 70002);
            serial.Invoke(adb, new object[] { "emulator-5555" });
            SetField(typeof(Adb), adb, "_serialPort", 5556);
            adb.AimAt(0, 70001);
            Equal("", adb.Serial, "de uma instância mirada para \"a única aberta\", o dispositivo da anterior ficou");

            // One window, several instances set up: aimed by its name, as with several open.
            var instances = new List<Adb.Instance>
            {
                new Adb.Instance { Name = "Pie64", Display = "BlueStacks App Player", Port = 5556 },
                new Adb.Instance { Name = "Rvc64", Display = "BlueStacks App Player 1", Port = 5558 }
            };
            var one = new List<Emulator.Player> { new Emulator.Player { Pid = 70002, Title = "BlueStacks App Player 1" } };
            int port, pid;
            var single = UninitializedAdb();
            Assert(Emulator.AimFrom(single, one, instances, out port, out pid) == null, "uma janela só disse qual instância");
            Equal(5558, single.AimPort, "uma janela só, com duas instâncias configuradas: não mirou a dela pelo nome");
            Equal(70002, single.AimPid, "a janela mirada não é a aberta");
            Equal(5558, port, "a mira devolvida não é a feita");
            Emulator.AimFrom(single, one, new List<Adb.Instance> { instances[1] }, out port, out pid);
            Equal(5558, single.AimPort, "instância única comprovada não usou a porta configurada");
            Emulator.AimFrom(single, one, new List<Adb.Instance>(), out port, out pid);
            Assert(port <= 0, "sem configuração a janela obteve uma porta de teste");
            var unknown = new List<Emulator.Player> { new Emulator.Player { Pid = 70003, Title = "Outro nome" } };
            Emulator.AimFrom(single, unknown, instances, out port, out pid);
            Equal(-1, single.AimPort, "uma janela sem vínculo aceitou o único dispositivo anunciado");
            Equal(-2, Adb.ChooseDevice(new[] { 5558 }, port), "a janela sem vínculo alcançou o Android oculto");
            Equal(70003, pid, "a ambiguidade foi confundida com ausência de janela");
            instances[0].Port = instances[1].Port;
            Emulator.AimFrom(single, one, instances, out port, out pid);
            Equal(-1, port, "duas instâncias na mesma porta foram tratadas como um alvo comprovado");

            // A run keeps its instance: aims are ignored until it ends, and the
            // run's device (and shell) is not let go by a check aiming elsewhere.
            var run = UninitializedAdb();
            run.AimAt(5556, 70001);
            run.Pin(5558, 70002);
            serial.Invoke(run, new object[] { "emulator-5557" });
            SetField(typeof(Adb), run, "_serialPort", 5558);
            run.AimAt(5556, 70001);
            run.AimAt(0, 70003);
            Equal("emulator-5557", run.Serial, "com a rodada fixada, uma checagem largou o dispositivo dela");
            Equal(5558, run.AimPort, "com a rodada fixada, uma checagem mudou a instância");
            Equal(70002, run.AimPid, "com a rodada fixada, uma checagem mudou a janela");
            run.Unpin();
            run.AimAt(5556, 70001);
            Equal(5556, run.AimPort, "solta a rodada, a mira não voltou a valer");

            // The window of the player the size was read for, not the one aimed at now.
            using (var front = new QuietForm { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                                               Bounds = new Rectangle(-3000, -3000, 300, 200), Opacity = 0, Text = "BlueStacks de teste 1" })
            using (var back = new QuietForm { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                                              Bounds = new Rectangle(-2500, -3000, 200, 400), Opacity = 0, Text = "BlueStacks de teste 2" })
            {
                front.Show();
                back.Show();
                PumpFor(30);
                Emulator.PlayersForTests = delegate
                {
                    return new List<Emulator.Player>
                    {
                        new Emulator.Player { Pid = 70001, Window = front.Handle, Title = "BlueStacks App Player" },
                        new Emulator.Player { Pid = 70002, Window = back.Handle, Title = "BlueStacks App Player 1" }
                    };
                };
                try
                {
                    var aimed = UninitializedAdb();
                    aimed.AimAt(0, 70001);
                    var s = Emulator.Locate(aimed, 720, 1280, 70002);
                    Assert(s != null && s.Pid == 70002 && s.MainHwnd == back.Handle,
                        "o tamanho lido para uma instância foi posto na janela de outra (" + (s == null ? "nenhuma" : "pid " + s.Pid) + ")");
                }
                finally { Emulator.PlayersForTests = null; }
                front.Hide();
                back.Hide();
            }

            // The one used last goes first, unless it is minimised.
            var players = new List<Emulator.Player>
            {
                new Emulator.Player { Pid = 1, Title = "por cima" }, new Emulator.Player { Pid = 2, Title = "usada" }
            };
            Emulator.UsedLastFirst(players, 2, delegate { return false; });
            Equal(2, players[0].Pid, "a instância usada por último não ficou na frente da que está sempre no topo");
            Emulator.UsedLastFirst(players, 1, delegate(Emulator.Player p) { return p.Pid == 1; });
            Equal(2, players[0].Pid, "a usada por último, minimizada, passou na frente da que está na tela");
            int keptPid = Emulator.LastActivePid;
            try
            {
                Emulator.LastActivePid = 0;
                using (var mine = Elsewhere())
                {
                    mine.Show();
                    Emulator.NoteForeground(mine.Handle);
                    Equal(0, Emulator.LastActivePid, "uma janela que não é do BlueStacks foi tomada como a usada");
                    mine.Hide();
                }
            }
            finally { Emulator.LastActivePid = keptPid; }

            // `adb connect`: only a connection just made is waited for.
            Assert(Adb.FreshConnection(true, "connected to 127.0.0.1:5565"), "uma conexão nova não foi aceita");
            Assert(!Adb.FreshConnection(true, "already connected to 127.0.0.1:5565"), "\"already connected\" foi esperado como conexão nova");
            Assert(!Adb.FreshConnection(true, "failed to connect to 127.0.0.1:5565"), "uma falha foi aceita");
            Assert(!Adb.FreshConnection(true, "cannot connect to 127.0.0.1:5565: recusado"), "uma recusa foi aceita");
            Assert(!Adb.FreshConnection(false, "connected to 127.0.0.1:5565"), "um comando que falhou foi aceito");

            // Through a stand-in ADB: the instance aimed at listed offline is not
            // connected again (it held the lock ~3 s on every check), and says why.
            string dir = NewTempDir();
            try
            {
                string exe = CompileFakeAdb(dir);
                File.WriteAllText(Path.Combine(dir, "devices.txt"),
                    "List of devices attached\n127.0.0.1:5565\toffline transport_id:3\n127.0.0.1:5555\tdevice product:p model:m transport_id:1\n");
                File.WriteAllText(Path.Combine(dir, "connect.txt"), "already connected to 127.0.0.1:5565");
                var fake = UninitializedAdb();
                typeof(Adb).GetField("<ExePath>k__BackingField", Hidden).SetValue(fake, exe);
                Adb.PlayerRunningForTests = delegate { return true; };
                try
                {
                    fake.AimAt(5565, 70002);
                    var clock = Stopwatch.StartNew();
                    bool has = fake.HasDevice();
                    clock.Stop();
                    Assert(!has, "a instância listada offline foi dada como pronta");
                    Equal(0, Calls(dir), "a instância listada offline levou um `adb connect` de novo");
                    Equal(Adb.ProblemStartingOrOff[0], fake.DeviceProblem, "o chip não disse que o Android da instância está abrindo (ou o ADB desligado)");
                    Assert(clock.ElapsedMilliseconds < 1500, "a checagem da instância offline segurou o ADB por " + clock.ElapsedMilliseconds + " ms");

                    // Not listed at all: connected once; "already connected" is not waited for.
                    File.WriteAllText(Path.Combine(dir, "devices.txt"),
                        "List of devices attached\n127.0.0.1:5555\tdevice product:p model:m transport_id:1\n");
                    SetField(typeof(Adb), fake, "_lastPortConnect", new Dictionary<int, DateTime>());
                    clock = Stopwatch.StartNew();
                    has = fake.HasDevice();
                    clock.Stop();
                    Assert(!has, "a instância que não aparece foi dada como pronta");
                    Equal(1, Calls(dir), "a instância que não aparece não levou o `adb connect`");
                    Assert(clock.ElapsedMilliseconds < 1500, "\"already connected\" foi esperado como conexão nova: " + clock.ElapsedMilliseconds + " ms");

                    // A run pinned to one instance, with another's device still in
                    // hand (a check aimed there just before the run started): that
                    // device is let go, and the pinned instance's is taken.
                    File.WriteAllText(Path.Combine(dir, "devices.txt"),
                        "List of devices attached\n127.0.0.1:5565\tdevice product:p model:m transport_id:3\n127.0.0.1:5575\tdevice product:q model:n transport_id:4\n");
                    var pinned = UninitializedAdb();
                    typeof(Adb).GetField("<ExePath>k__BackingField", Hidden).SetValue(pinned, exe);
                    pinned.AimAt(5575, 70003);
                    serial.Invoke(pinned, new object[] { "127.0.0.1:5575" });
                    SetField(typeof(Adb), pinned, "_serialPort", 5575);
                    pinned.Pin(5565, 70002);
                    Assert(pinned.HasDevice(), "a instância fixada, listada como pronta, não foi achada");
                    Equal("127.0.0.1:5565", pinned.Serial, "a rodada fixada numa instância seguiu com o dispositivo de outra");
                }
                finally { Adb.PlayerRunningForTests = null; }
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        // The Passos' map (the editor's own look at the emulator): the size read
        // last was another instance's than the one aimed at now; the window it
        // maps is that instance's, not the one aimed at (one's window with the
        // other's size scaled every drag wrong). The background look never
        // answers here, so the size stays the one read.
        private static void TestEditorMapsTheSizesInstance()
        {
            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var gate = new ManualResetEvent(false);
            MainForm.EmuProbeForTests = delegate { gate.WaitOne(8000); return null; };
            MacroLibrary.Ensure();
            string path = MacroLibrary.Save(StepsMacro("Emu mapa", "emulator"), "emu-mapa");
            MainForm form = null;
            object kept = null;
            try
            {
                using (var other = new QuietForm { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                                                   Bounds = new Rectangle(-3000, -3000, 360, 640), Opacity = 0, Text = "BlueStacks de teste 2" })
                {
                    other.Show();
                    form = new MainForm();
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    FormField<Settings>(form, "_settings").Target = "emulator";
                    var adb = UninitializedAdb();
                    adb.AimAt(0, 77001);
                    var adbField = typeof(MainForm).GetField("_adb", flags);
                    kept = adbField.GetValue(form);
                    adbField.SetValue(form, adb);
                    var window = form.Handle;
                    var second = other.Handle;
                    Emulator.PlayersForTests = delegate
                    {
                        return new List<Emulator.Player>
                        {
                            new Emulator.Player { Pid = 77001, Window = window, Title = "BlueStacks App Player" },
                            new Emulator.Player { Pid = 77002, Window = second, Title = "BlueStacks App Player 1" }
                        };
                    };
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    RenderSurface seen = null;
                    bool looked = false;
                    DriveEditor(form, delegate(EditorForm ed)
                    {
                        // The size read last: the other instance's. Set here, on the
                        // window's thread: the periodic check (which aims at the one
                        // in front) cannot answer in between.
                        typeof(MainForm).GetField("_emuSize", flags).SetValue(form, new Size(720, 1280));
                        typeof(MainForm).GetField("_emuSizePid", flags).SetValue(form, 77002);
                        Assert(adb.AimPid == 77001, "a instância mirada não é a da frente (a sonda abaixo não provaria nada)");
                        var locate = (Func<RenderSurface>)typeof(EditorForm).GetField("_locate", flags).GetValue(ed);
                        seen = locate();
                        looked = true;
                        typeof(EditorForm).GetField("_closeConfirmed", flags).SetValue(ed, true);
                        ed.Close();
                    });
                    Assert(looked, "os Passos não abriram (a sonda abaixo não provaria nada)");
                    Assert(seen != null && seen.Pid == 77002 && seen.MainHwnd == second,
                        "o mapa dos Passos pôs o tamanho de uma instância na janela de outra (" + (seen == null ? "nenhuma" : "pid " + seen.Pid) + ")");
                    form.Hide();
                    other.Hide();
                }
            }
            finally
            {
                MainForm.EmuProbeForTests = null;
                Emulator.PlayersForTests = null;
                gate.Set();
                PumpFor(100);
                if (form != null)
                {
                    typeof(MainForm).GetField("_adb", flags).SetValue(form, kept);
                    form.Dispose();
                }
                if (File.Exists(path)) File.Delete(path);
                ResetFormState();
            }
        }

        // A stand-in for HD-Adb.exe: `devices -l` prints devices.txt; `connect X`
        // notes the call in calls.txt and prints connect.txt; anything else fails.
        private static string CompileFakeAdb(string dir)
        {
            string src = Path.Combine(dir, "adbfalso.cs"), exe = Path.Combine(dir, "HD-Adb-teste.exe");
            File.WriteAllText(src,
                "using System; using System.IO;\n" +
                "static class P { static int Main(string[] a) {\n" +
                "  string d = AppDomain.CurrentDomain.BaseDirectory;\n" +
                "  string all = string.Join(\" \", a);\n" +
                "  if (all.StartsWith(\"devices\")) { Console.Out.Write(File.ReadAllText(Path.Combine(d, \"devices.txt\"))); return 0; }\n" +
                "  if (all.StartsWith(\"connect \")) { File.AppendAllText(Path.Combine(d, \"calls.txt\"), all + \"\\n\");\n" +
                "    Console.Out.Write(File.ReadAllText(Path.Combine(d, \"connect.txt\"))); return 0; }\n" +
                "  if (all.StartsWith(\"-s \") && all.EndsWith(\" get-state\")) { Console.Out.Write(\"device\"); return 0; }\n" +
                "  Console.Error.Write(\"error: device not found\"); return 1; } }\n");
            string csc = Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "csc.exe");
            var psi = new ProcessStartInfo(csc, "/nologo /target:exe \"/out:" + exe + "\" \"" + src + "\"")
                { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
            using (var p = Process.Start(psi))
            {
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit(30000);
                Assert(p.ExitCode == 0 && File.Exists(exe), "não compilou o ADB falso de teste: " + output);
            }
            return exe;
        }

        private static int Calls(string dir)
        {
            string f = Path.Combine(dir, "calls.txt");
            return File.Exists(f) ? File.ReadAllLines(f).Length : 0;
        }

        // --- the importer -----------------------------------------------------------

        private static void TestImporterRootsTwinsAndLongNames()
        {
            // A drive's root stays a root: "E:" alone is the current folder on E:.
            Equal("E:\\", Importer.Full("E:\\"), "a raiz da unidade perdeu a barra");
            Equal("E:\\Macros", Path.Combine(Importer.Full("E:\\"), "Macros"), "a pasta Macros de uma cópia na raiz virou relativa");
            Equal("C:\\MacroTouch", Importer.Full("C:\\MacroTouch\\"), "uma pasta comum não perdeu a barra do fim");

            string root = NewTempDir();
            string keptDir = Environment.CurrentDirectory;
            try
            {
                // This copy, at C:\...\copia, with the current folder in it: the
                // drive's root is looked at around it and must not lead back here.
                string mine = Path.Combine(root, "copia");
                Directory.CreateDirectory(mine);
                File.Copy(typeof(MainForm).Assembly.Location, Path.Combine(mine, "MacroTouch.exe"));
                File.WriteAllText(Path.Combine(mine, "settings.json"), "{}");
                Environment.CurrentDirectory = mine;
                string drive = Path.GetPathRoot(mine);
                var found = Importer.Sources(new[] { new KeyValuePair<string, string>(drive, null) }, mine);
                Equal(0, found.Count, "a raiz da unidade levou de volta a esta cópia, oferecida como outra (" +
                                      (found.Count > 0 ? found[0].Root : "") + ")");
                Environment.CurrentDirectory = keptDir;

                // An older copy and this one, both holding "Farm" and a long-named macro.
                string old = Path.Combine(root, "antiga"), here = Path.Combine(root, "aqui");
                Directory.CreateDirectory(Path.Combine(old, "Macros"));
                Directory.CreateDirectory(Path.Combine(here, "Macros"));
                var farm = StepsMacro("Farm", "desktop");
                farm.Save(Path.Combine(old, "Macros", "Farm.json"));
                // Here the same macro, written again (running it saves it): other bytes.
                var again = Macro.Load(Path.Combine(old, "Macros", "Farm.json"));
                again.Save(Path.Combine(here, "Macros", "Farm.json"));
                File.WriteAllText(Path.Combine(here, "Macros", "Farm.json"),
                    File.ReadAllText(Path.Combine(here, "Macros", "Farm.json")).Replace(",", ",\n  "));
                Assert(!SameBytesAs(File.ReadAllBytes(Path.Combine(old, "Macros", "Farm.json")), File.ReadAllBytes(Path.Combine(here, "Macros", "Farm.json"))),
                    "os dois Farm.json ficaram com os mesmos bytes (a sonda não provaria nada)");
                string longName = new string('L', 59);
                var longThere = StepsMacro(longName, "desktop");
                longThere.Save(Path.Combine(old, "Macros", longName + ".json"));
                var longHere = StepsMacro(longName, "desktop");
                longHere.Steps[0].X += 7;   // a different one by the same name
                longHere.Save(Path.Combine(here, "Macros", longName + ".json"));

                var from = Importer.SourceAt(old, null, false);
                var first = Importer.Copy(from, here, false, false);
                Equal(1, first.Same, "o Farm gravado de novo aqui não foi reconhecido como o mesmo");
                Equal(1, first.Renamed, "o macro de nome longo diferente não veio numerado");
                Assert(!File.Exists(Path.Combine(here, "Macros", "Farm 2.json")), "o mesmo Farm veio numerado");
                var second = Importer.Copy(from, here, false, false);
                Equal(0, second.Copied, "a segunda vez trouxe macros de novo");
                Equal(2, second.Same, "a segunda vez não reconheceu o de nome longo numerado da primeira");
                Equal(3, Directory.GetFiles(Path.Combine(here, "Macros"), "*.json").Length, "a pasta daqui não ficou com os três macros");
            }
            finally
            {
                Environment.CurrentDirectory = keptDir;
                try { Directory.Delete(root, true); } catch { }
            }
        }

        private static bool SameBytesAs(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // --- the main window --------------------------------------------------------

        private static void TestMainWindowReviewFixes()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            var none = new Type[0];
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var previousPlayers = Emulator.PlayersForTests;
            Emulator.PlayersForTests = delegate { return new List<Emulator.Player>(); };
            try
            {
                // Windows shutting down while a new take records: saved, and no
                // question (its name) holds the shutdown.
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    InvokeForm(form, "SwitchMacroMode", new[] { typeof(string) }, "desktop");
                    Equal("", SelectedPath(form), "a vaga não começou vazia");
                    InvokeForm(form, "StartRecording", none);
                    Assert(FormField<bool>(form, "_recording"), "a gravação não começou");
                    var recorder = typeof(MainForm).GetField("_recorder", flags).GetValue(form);
                    var captureType = recorder.GetType().GetNestedType("Capture", BindingFlags.NonPublic);
                    var captures = (System.Collections.IList)recorder.GetType().GetField("_captures", flags).GetValue(recorder);
                    for (int i = 0; i < 2; i++) captures.Add(NewCapture(captureType, 500 + 60 * i, 400, 500 + 60 * i, 400, 100 + 800 * i, 160 + 800 * i));
                    var shutdown = new FormClosingEventArgs(CloseReason.WindowsShutDown, false);
                    var boxes = AnswerBoxes(delegate { InvokeForm(form, "OnClosingForm", new[] { typeof(FormClosingEventArgs) }, shutdown); PumpFor(100); });
                    Equal(0, boxes.Count, "o desligamento do Windows ficou esperando uma pergunta (" + (boxes.Count > 0 ? boxes[0][0] : "") + ")");
                    Assert(!shutdown.Cancel, "o app segurou o desligamento do Windows");
                    Assert(SelectedPath(form).Length > 0 && File.Exists(SelectedPath(form)), "a gravação nova não foi salva na saída");
                    Assert(!FormField<bool>(form, "_leaving"), "o desligamento ficou marcado depois do fechamento");
                    form.Hide();
                }
                ResetFormState();

                using (var form = new MainForm())
                {
                    SupplyChipAdb(form);
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    var tips = FormField<ToolTip>(form, "_tips");
                    var chip = FormField<Control>(form, "lblEmu");

                    // The chip's tooltip keeps which instance is used.
                    FormField<Settings>(form, "_settings").Target = "emulator";
                    var status = typeof(MainForm).GetMethod("ApplyEmuStatus", flags, null,
                        new[] { typeof(bool), typeof(bool), typeof(int), typeof(int), typeof(string), typeof(string), typeof(string) }, null);
                    status.Invoke(form, new object[] { true, true, 1280, 720, null, null, "BlueStacks App Player 1" });
                    Equal("BlueStacks aberto", chip.Text, "a resposta não chegou ao chip do emulador");
                    string tip = tips.GetToolTip(chip);
                    StringContains(tip, "1280×720", "a dica do chip perdeu o tamanho");
                    StringContains(tip, "\"BlueStacks App Player 1\"", "a dica do chip não disse qual instância é usada");

                    // The screen chip takes a game's icon stored after the first
                    // look. With the game OPEN the chip has no dot, so only the
                    // icon itself tells the two looks apart (closed, the dot
                    // going away did it already). The game: this very process.
                    string realExe;
                    using (var me = Process.GetCurrentProcess()) realExe = me.MainModule.FileName;
                    string gameProcess = Path.GetFileName(realExe).ToLowerInvariant();
                    var iconCache = (System.Collections.IDictionary)typeof(MacroLibrary).GetField("IconCache", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
                    iconCache.Remove(gameProcess);
                    string storedIcon = Path.Combine(MacroLibrary.IconsDir, MacroLibrary.Sanitize(gameProcess) + ".png");
                    if (File.Exists(storedIcon)) File.Delete(storedIcon);
                    var bound = StepsMacro("Chip ícone", "desktop");
                    bound.AppProcess = gameProcess;
                    bound.AppExe = Path.Combine(NewTempDir(), gameProcess);   // not there yet: no icon
                    bound.AppName = "Teste";
                    var sel = Slot(form, 0);
                    sel.GetType().GetField("Macro").SetValue(sel, bound);
                    InvokeForm(form, "ShowScreenChip", none);
                    Assert(((ChipLabel)chip).Image == null, "o ícone já estava lá (a sonda abaixo não provaria nada)");
                    Assert(((ChipLabel)chip).DotColor == Color.Empty, "o jogo não foi dado como aberto (a sonda abaixo não provaria nada)");
                    MacroLibrary.StoreIcon(gameProcess, realExe);
                    InvokeForm(form, "ShowScreenChip", none);
                    Assert(((ChipLabel)chip).Image != null, "o ícone guardado depois não chegou ao chip do jogo aberto");
                    sel.GetType().GetField("Macro").SetValue(sel, new Macro());

                    // A Rodar waiting for BlueStacks: nothing else starts meanwhile.
                    var playProbe = FormField<int[]>(form, "_playProbe");
                    playProbe[0] = 99;
                    try
                    {
                        Assert((bool)InvokeForm(form, "DialogBlockedByRun", none), "com o Rodar esperando o BlueStacks, os Passos ou uma pergunta puderam abrir");
                        StringContains(FormField<TextLabel>(form, "lblInfo").Text, "BlueStacks responder", "a recusa não disse o que se espera");
                        Assert((bool)InvokeForm(form, "RecordingBlocked", none), "com o Rodar esperando o BlueStacks, o Gravar pôde começar");
                        GoTo(form, "ajuda");
                        Equal("controle", FormField<string>(form, "_page"), "com o Rodar esperando o BlueStacks, uma página abriu");
                    }
                    finally { playProbe[0] = 0; }

                    // A Rodar of the other slot answered with a recording under way
                    // here: it does not start, and its slot is let go.
                    var slot2 = Slot(form, 1);
                    var emuMacro = StepsMacro("Emu espera", "emulator");
                    slot2.GetType().GetField("Macro").SetValue(slot2, emuMacro);
                    MainForm.EmuProbeForTests = delegate { return new MainForm.EmuProbe { Running = true }; };
                    try
                    {
                        typeof(MainForm).GetMethod("BeginPlayProbe", flags).Invoke(form, new object[] { 1, emuMacro });
                        Equal("Conectando ao BlueStacks", (string)slot2.GetType().GetField("Status").GetValue(slot2), "a vaga não ficou esperando (a sonda abaixo não provaria nada)");
                        typeof(MainForm).GetField("_recording", flags).SetValue(form, true);
                        try { PumpFor(200); }
                        finally { typeof(MainForm).GetField("_recording", flags).SetValue(form, false); }
                        Assert(!(bool)slot2.GetType().GetField("Running").GetValue(slot2), "a rodada começou com uma gravação em andamento");
                        Equal("Pronto", (string)slot2.GetType().GetField("Status").GetValue(slot2), "a vaga ficou presa em \"Conectando ao BlueStacks\"");
                    }
                    finally
                    {
                        MainForm.EmuProbeForTests = null;
                        slot2.GetType().GetField("Macro").SetValue(slot2, new Macro());
                    }

                    // A message on the info line while the slot runs stays a moment.
                    sel = Slot(form, 0);
                    sel.GetType().GetField("Macro").SetValue(sel, StepsMacro("Rodando", "desktop"));
                    sel.GetType().GetField("Running").SetValue(sel, true);
                    try
                    {
                        var info = FormField<TextLabel>(form, "lblInfo");
                        info.Text = "Troque o item desta vaga depois de pará-la.";
                        InvokeForm(form, "ClockTick", none);
                        Equal("Troque o item desta vaga depois de pará-la.", info.Text, "o relógio da rodada apagou o aviso na hora");
                        typeof(MainForm).GetField("_infoHeldUntil", flags).SetValue(form, DateTime.UtcNow.AddSeconds(-1));
                        InvokeForm(form, "ClockTick", none);
                        StringContains(info.Text, "Primeira volta · ", "passado o momento, a linha da rodada não voltou");
                    }
                    finally
                    {
                        sel.GetType().GetField("Running").SetValue(sel, false);
                        sel.GetType().GetField("Macro").SetValue(sel, new Macro());
                    }
                    form.Hide();
                }
                ResetFormState();

                // The import's note with a settings warning on the line: in a box.
                File.WriteAllText(Settings.FilePath, "{\"Slot1Path\":\"C:\\\\fora-da-pasta\\\\x.json\"}", Encoding.UTF8);
                Importer.StartupNote = "Trazido da versão 3.0.2: 3 macros copiados. Não consegui copiar: y.json: acesso negado.";
                Importer.StartupNoteIsProblem = true;
                try
                {
                    using (var form = new MainForm())
                    {
                        form.Opacity = 0;
                        var boxes = AnswerBoxes(delegate { form.Show(); PumpFor(300); }, "OK");
                        StringContains(FormField<TextLabel>(form, "lblInfo").Text, "fora da pasta Macros", "o aviso das configurações não ficou na linha (a sonda abaixo não provaria nada)");
                        Equal(1, boxes.Count, "a nota da importação se perdeu atrás do aviso das configurações");
                        StringContains(string.Join(" | ", boxes[0]), "Não consegui copiar", "a caixa não trouxe a nota da importação");
                        form.Hide();
                    }
                }
                finally { Importer.StartupNote = null; Importer.StartupNoteIsProblem = false; }
            }
            finally
            {
                Emulator.PlayersForTests = previousPlayers;
                ResetFormState();
            }
        }

        // --- the Vigia --------------------------------------------------------------

        private static void TestVigiaReviewFixes()
        {
            var flags = BindingFlags.Static | BindingFlags.NonPublic;
            string me;
            using (var p = Process.GetCurrentProcess()) me = Path.GetFileName(p.MainModule.FileName);

            // The game's own area: a window with borders and a title has Windows'
            // invisible resize borders in its rectangle.
            using (var game = new QuietForm
            {
                FormBorderStyle = FormBorderStyle.Sizable, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(120, 120, 640, 420), Opacity = 0, Text = "jogo de teste", BackColor = Color.Black
            })
            {
                game.Show();
                PumpFor(40);
                Snapshot.ForegroundForTests = delegate { return game.Handle; };
                try
                {
                    var client = game.RectangleToScreen(game.ClientRectangle);
                    Native.RECT wr;
                    Assert(Native.GetWindowRect(game.Handle, out wr), "sem o retângulo da janela de teste");
                    var whole = Rectangle.FromLTRB(wr.Left, wr.Top, wr.Right, wr.Bottom);
                    Assert(whole.Width > client.Width && whole.Height > client.Height, "a janela de teste não tem bordas (a sonda não provaria nada)");
                    IntPtr window;
                    var area = Snapshot.GameRect(me, out window);
                    Equal(game.Handle, window, "a janela do jogo não foi a escolhida");
                    Equal(client, area, "a foto do Vigia pegou as bordas e o título, não a área do jogo");

                    // A black picture of the window: blind, and said.
                    var photograph = typeof(MainForm).GetMethod("Photograph", flags);
                    var args = new object[] { false, me, null, Rectangle.Empty, true, 0, false };
                    var fp = photograph.Invoke(null, args);
                    Assert(fp == null, "a foto preta da janela foi dada como imagem");
                    Assert((bool)args[6], "a foto preta da janela não contou como Vigia sem imagem");

                    // The game hung: photographed on the screen, where it stands
                    // still (the window's own picture gave nothing, and the Vigia
                    // looking at the window stayed blind to a hung game for good).
                    Snapshot.HungForTests = delegate(IntPtr w) { return w == game.Handle; };
                    args = new object[] { false, me, null, Rectangle.Empty, true, 0, false };
                    fp = photograph.Invoke(null, args);
                    // A picture of the screen: real, or (a plain stretch of screen
                    // under the test's see-through window) told as such. Not the
                    // silence of a window that was never asked.
                    Assert(fp != null || (bool)args[6], "com o jogo travado, o Vigia que olha a janela ficou sem foto nenhuma");
                }
                finally { Snapshot.ForegroundForTests = null; Snapshot.HungForTests = null; }
                game.Hide();
            }

            // A game that stopped answering: its picture is not asked for (the
            // worker waited with it), and on the screen it stands still.
            Form hung = null;
            IntPtr h = IntPtr.Zero;
            var ready = new ManualResetEvent(false);
            var released = new int[1];
            var ui = new Thread(delegate()
            {
                hung = new Form
                {
                    FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                    Bounds = new Rectangle(-3000, -3000, 300, 200), Opacity = 0, BackColor = Color.Black, Text = "jogo travado de teste"
                };
                // Shown, then it stops answering: its thread sleeps without
                // pumping (a wait on an STA thread pumps, and Windows then does
                // not call the window hung).
                hung.Shown += delegate
                {
                    h = hung.Handle;
                    ready.Set();
                    hung.BeginInvoke((Action)delegate
                    {
                        var until = DateTime.UtcNow.AddSeconds(15);
                        while (Volatile.Read(ref released[0]) == 0 && DateTime.UtcNow < until) Thread.Sleep(50);
                    });
                };
                Application.Run(hung);
            });
            ui.SetApartmentState(ApartmentState.STA);
            ui.IsBackground = true;
            ui.Start();
            try
            {
                Assert(ready.WaitOne(5000), "a janela travada de teste não abriu");
                var until = DateTime.UtcNow.AddSeconds(8);
                while (DateTime.UtcNow < until && !Native.IsHungAppWindow(h)) Thread.Sleep(200);
                Assert(h != IntPtr.Zero && Native.IsHungAppWindow(h), "a janela de teste não ficou travada (a sonda abaixo não provaria nada)");
                var clock = Stopwatch.StartNew();
                bool refused;
                var bmp = Snapshot.OfWindow(h, new Rectangle(-2990, -2990, 100, 100), out refused);
                clock.Stop();
                if (bmp != null) bmp.Dispose();
                Assert(clock.ElapsedMilliseconds < 1000, "a foto de um jogo travado esperou por ele " + clock.ElapsedMilliseconds + " ms");
                Assert(bmp == null && !refused, "o jogo travado deu foto, ou foi dado como captura recusada");
            }
            finally
            {
                Volatile.Write(ref released[0], 1);
                if (hung != null) try { hung.BeginInvoke((Action)delegate { hung.Close(); }); } catch { }
                ui.Join(5000);
            }

            // Black points on a screen that has a picture: black for real, not blind.
            var steps = new List<Step> { new Step { X = 10, Y = 10 }, new Step { X = 20, Y = 20 } };
            var black = new byte[64];
            var real = new byte[Snapshot.Cols * Snapshot.Rows];
            for (int i = 0; i < real.Length; i++) real[i] = (byte)(i % 200 + 20);
            var dark = new StepAnchors(steps) { Sampler = delegate { return black; }, WideSampler = delegate { return real; } };
            for (int c = 0; c < 4; c++) { dark.Look(0); dark.Look(1); dark.EndCycle(); }
            Equal(0, dark.BlindStreak, "pontos pretos de verdade, numa tela com imagem, viraram \"Vigia sem imagem\"");
            var blindOne = new StepAnchors(steps) { Sampler = delegate { return black; }, WideSampler = delegate { return new byte[Snapshot.Cols * Snapshot.Rows]; } };
            for (int c = 0; c < 4; c++) { blindOne.Look(0); blindOne.Look(1); blindOne.EndCycle(); }
            Equal(4, blindOne.BlindStreak, "a tela inteira preta deixou de contar como sem imagem");
        }

        // --- text scale ----------------------------------------------------------------

        // The app's text scale follows the window in use (ChromeForm): activated,
        // a window of another scale sets its own. In the tests the whole machine
        // is one scale (DpiHelper, simulated), so this proves the step; two
        // monitors of different scales, the case itself, this PC does not have.
        private static void TestTextScaleFollowsTheWindowInUse()
        {
            var activated = typeof(Form).GetMethod("OnActivated", BindingFlags.Instance | BindingFlags.NonPublic);
            var theme = Theme.Resolve(new Settings());
            try
            {
                AtDpi(120, delegate
                {
                    using (var box = new ChoiceForm(theme, new Settings(), "Pergunta", "Texto.", new[] { "OK" }, new[] { ButtonRole.Accent }, null, null))
                    {
                        Draw.TextScale = 1f;
                        activated.Invoke(box, new object[] { EventArgs.Empty });
                        Equal(1.25f, Draw.TextScale, "ativada, a janela de outra escala não pôs o texto na sua escala");
                    }

                    // A change of DPI: WinForms (PerMonitorV2; not in this test's
                    // DPI mode, so done here the way it does it) swaps the label's
                    // own font for a copy scaled from the DPI before. Made at
                    // another DPI than the system's, that copy was 0.8x (seen live);
                    // it is made again from the app font at the label's DPI.
                    using (var host = new QuietForm { Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                                                      Location = new Point(-3000, -3000), ClientSize = new Size(200, 60) })
                    {
                        var label = new TextLabel { Font = Fonts.Body, Text = "texto" };
                        host.Controls.Add(label);
                        host.Show();
                        var copying = typeof(ThemedControl).GetField("_dpiCopying", BindingFlags.Instance | BindingFlags.NonPublic);
                        copying.SetValue(label, true);
                        label.Font = new Font(Fonts.Body.FontFamily, Fonts.Body.SizeInPoints * 0.8f, Fonts.Body.Style);   // WinForms' copy
                        copying.SetValue(label, false);
                        label.RefontForDpi();
                        Equal(Math.Round(Fonts.Body.SizeInPoints * 120 / Draw.SystemDpi, 2), Math.Round((double)label.Font.SizeInPoints, 2),
                            "a cópia do WinForms ficou no lugar da fonte do app no DPI do rótulo");
                        Assert(!Fonts.IsOwn(label.Font), "o rótulo ficou com a fonte do app (a escala da janela ativa a mudaria)");
                        // A font of its own set later is kept as it is.
                        var mine = new Font("Arial", 12f);
                        label.Font = mine;
                        label.RefontForDpi();
                        Assert(ReferenceEquals(mine, label.Font), "uma fonte posta depois foi trocada pela do app de antes");
                        host.Hide();
                    }
                });
            }
            finally { Draw.TextScale = 1f; }
        }

        // --- smaller ones -----------------------------------------------------------

        private static void TestDragsRetriesAndVersion()
        {
            const int WM_CAPTURECHANGED = 0x0215;
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var theme = Theme.Resolve(new Settings());
            using (var host = new QuietForm { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                                              Location = new Point(-3000, -3000), ClientSize = new Size(640, 320), Opacity = 0 })
            {
                var list = new LibraryPage.MacroList { Bounds = new Rectangle(0, 0, 300, 262) };
                for (int i = 0; i < 20; i++) list.Entries.Add(new LibraryEntry { Name = "Macro " + i, Path = "item-" + i + ".json" });
                var slider = new Slider { Bounds = new Rectangle(320, 10, 200, 24), Minimum = 0, Maximum = 100 };
                var field = new TextField { Bounds = new Rectangle(320, 60, 200, 32) };
                host.Controls.Add(list);
                host.Controls.Add(slider);
                host.Controls.Add(field);
                list.ApplyTheme(theme);
                slider.ApplyTheme(theme);
                field.ApplyTheme(theme);
                host.Show();
                PumpFor(20);

                // A name being selected with the mouse: the same.
                field.Text = "um nome para selecionar";
                MouseOn(field, "OnMouseDown", MouseButtons.Left, 6, 16);
                int caret = (int)typeof(TextField).GetField("_caret", flags).GetValue(field);
                Assert((bool)typeof(TextField).GetField("_mouseSelecting", flags).GetValue(field), "a seleção pelo mouse não começou (a sonda abaixo não provaria nada)");
                SendMessage(field.Handle, WM_CAPTURECHANGED, IntPtr.Zero, host.Handle);
                MouseOn(field, "OnMouseMove", MouseButtons.None, 190, 16);
                Equal(caret, (int)typeof(TextField).GetField("_caret", flags).GetValue(field), "com o mouse tomado no meio da seleção, ela seguiu o ponteiro sem botão");

                // The library's bar: the mouse taken away mid-drag ends the drag.
                Func<int> scroll = delegate { return (int)typeof(LibraryPage.MacroList).GetField("_scroll", flags).GetValue(list); };
                var thumb = (Rectangle)typeof(LibraryPage.MacroList).GetProperty("ThumbRect", flags).GetValue(list, null);
                var track = (Rectangle)typeof(LibraryPage.MacroList).GetProperty("TrackRect", flags).GetValue(list, null);
                MouseOn(list, "OnMouseDown", MouseButtons.Left, thumb.X + 1, thumb.Y + 2);
                Assert((bool)typeof(LibraryPage.MacroList).GetField("_dragging", flags).GetValue(list), "o arrasto não começou (a sonda abaixo não provaria nada)");
                SendMessage(list.Handle, WM_CAPTURECHANGED, IntPtr.Zero, host.Handle);
                MouseOn(list, "OnMouseMove", MouseButtons.None, thumb.X + 1, track.Bottom + 40);
                Equal(0, scroll(), "com o mouse tomado no meio do arrasto, a lista seguiu o ponteiro sem botão");

                // The slider: the same.
                slider.Value = 10;
                MouseOn(slider, "OnMouseDown", MouseButtons.Left, 40, 12);
                int after = slider.Value;
                SendMessage(slider.Handle, WM_CAPTURECHANGED, IntPtr.Zero, host.Handle);
                MouseOn(slider, "OnMouseMove", MouseButtons.None, 190, 12);
                Equal(after, slider.Value, "com o mouse tomado no meio do arrasto, o valor seguiu o ponteiro sem botão");
                host.Hide();
            }

            // A long page's own bar (ScrollHost): the same.
            using (var host = new QuietForm { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                                              Location = new Point(-3000, -3000), ClientSize = new Size(300, 200), Opacity = 0 })
            {
                var scrollHost = new ScrollHost { Bounds = new Rectangle(0, 0, 300, 200) };
                host.Controls.Add(scrollHost);
                host.Show();
                PumpFor(40);
                scrollHost.ContentHeight = 1200;
                PumpFor(20);
                var bar = (Control)typeof(ScrollHost).GetField("_bar", flags).GetValue(scrollHost);
                Assert(bar != null && bar.Visible, "a barra da página longa não apareceu (a sonda abaixo não provaria nada)");
                MouseOn(bar, "OnMouseDown", MouseButtons.Left, 2, 4);
                Assert((bool)bar.GetType().GetField("_drag", flags).GetValue(bar), "o arrasto da barra não começou (a sonda abaixo não provaria nada)");
                int before = scrollHost.Offset;
                SendMessage(bar.Handle, WM_CAPTURECHANGED, IntPtr.Zero, host.Handle);
                MouseOn(bar, "OnMouseMove", MouseButtons.None, 2, 150);
                Equal(before, scrollHost.Offset, "com o mouse tomado no meio do arrasto, a página rolou sem botão");
                host.Hide();
            }

            // Tried again: only a file held, never an error that stays.
            Func<int, IOException> io = delegate(int code) { return new IOException("x", unchecked((int)0x80070000) | code); };
            Assert(FileRetry.Transient(io(32)), "arquivo compartilhado (32) não foi tentado de novo");
            Assert(FileRetry.Transient(io(33)), "arquivo travado (33) não foi tentado de novo");
            Assert(FileRetry.Transient(io(1175)), "o Replace que não trocou (1175) não foi tentado de novo");
            Assert(FileRetry.Transient(new UnauthorizedAccessException("x")), "acesso negado não foi tentado de novo");
            Assert(FileRetry.Transient(FileRetry.FromWin32(32)), "o 32 da API não foi tentado de novo");
            Assert(!FileRetry.Transient(io(362)), "arquivo da nuvem sem rede (362) foi tentado de novo, 400 ms por arquivo");
            Assert(!FileRetry.Transient(io(53)), "a rede fora (53) foi tentada de novo");
            Assert(!FileRetry.Transient(FileRetry.FromWin32(362)), "o 362 da API foi tentado de novo");
            Assert(!FileRetry.Transient(new FileNotFoundException("x")), "arquivo que não existe foi tentado de novo");

            // The Windows version comes from RtlGetVersion itself, into a
            // structure of the size Windows writes: RTL_OSVERSIONINFOEXW is 284
            // bytes. As ANSI it went at 156, and Windows (which does not refuse
            // it) wrote the whole 276 of its text version past its end.
            var versionInfo = typeof(Native).GetNestedType("OSVERSIONINFOEX", BindingFlags.NonPublic);
            Equal(284, System.Runtime.InteropServices.Marshal.SizeOf(versionInfo), "a estrutura da versão do Windows não tem o tamanho da do Windows");
            int build;
            Assert(Native.TryRtlBuild(out build), "RtlGetVersion recusou a estrutura (o tamanho dela estava errado)");
            Assert(build >= 10240, "o build do Windows lido não é de um Windows 10 ou 11: " + build);
        }
    }
}
