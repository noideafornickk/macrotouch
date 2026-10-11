using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // BlueStacks with several instances open, and Android's slow `input` (3.1),
    // both seen live on this PC: the device and the window were chosen apart
    // (taps could go to one instance while another was the one shown), and on
    // an instance just opened the first taps took over 6 s and were skipped.
    internal static partial class RegressionTests
    {
        // The pairing, as its parts decide it: bluestacks.conf gives each
        // instance's window name and ADB port; the window in front names the
        // instance; the device used is that instance's, never another one
        // listed alone; a name that matches no instance, or two, is refused.
        private static void TestManyBlueStacksPairing()
        {
            var conf =
                "bst.instance.Pie64.adb_port=\"5555\"\n" +
                "bst.instance.Pie64.display_name=\"BlueStacks App Player\"\n" +
                "bst.instance.Pie64.status.adb_port=\"5556\"\n" +
                "bst.instance.Rvc64.adb_port=\"5555\"\n" +
                "bst.instance.Rvc64.display_name=\"BlueStacks App Player 1\"\n" +
                "bst.instance.Rvc64.status.adb_port=\"5558\"\n" +
                "bst.instance.Tiramisu64.display_name=\"BlueStacks App Player 2\"\n" +
                "bst.instance.Tiramisu64.adb_port=\"5557\"\n" +
                "bst.instance.SemNome.adb_port=\"5565\"\n" +
                "bst.enable_adb_access=\"1\"\n" +
                "linha qualquer\n";
            var list = Adb.ParseInstances(new StringReader(conf));
            Equal(4, list.Count, "instâncias lidas do bluestacks.conf");
            Equal("Pie64|BlueStacks App Player|5556", list[0].Name + "|" + list[0].Display + "|" + list[0].Port,
                "a porta em uso (status) não valeu sobre a configurada");
            Equal("Rvc64|BlueStacks App Player 1|5558", list[1].Name + "|" + list[1].Display + "|" + list[1].Port, "segunda instância");
            Equal("Tiramisu64|BlueStacks App Player 2|5557", list[2].Name + "|" + list[2].Display + "|" + list[2].Port,
                "sem porta em uso, a configurada não foi usada");
            Equal("SemNome||5565", list[3].Name + "|" + list[3].Display + "|" + list[3].Port, "instância sem nome de janela");

            Equal(5558, Emulator.PortFor("BlueStacks App Player 1", list), "a janela não levou à porta da sua instância");
            Equal(5556, Emulator.PortFor("  bluestacks app player ", list), "o nome da janela com outra caixa ou espaços não achou a instância");
            Equal(-1, Emulator.PortFor("BlueStacks App Player 3", list), "um nome que não é de nenhuma instância deu uma porta");
            Equal(-1, Emulator.PortFor("", list), "uma janela sem nome deu uma porta");
            var twice = new List<Adb.Instance>(list);
            twice.Add(new Adb.Instance { Name = "Copia", Display = "BlueStacks App Player 1", Port = 5575 });
            Equal(-1, Emulator.PortFor("BlueStacks App Player 1", twice), "duas instâncias com o mesmo nome: uma foi escolhida no chute");

            Equal(-1, Adb.ChooseDevice(new List<int> { 5555 }, 5556),
                "com a instância da frente fora da lista, o único dispositivo listado (de outra instância) foi usado");
            Equal(1, Adb.ChooseDevice(new List<int> { 5555, 5556 }, 5556), "o dispositivo da instância da frente não foi o escolhido");
            Equal(0, Adb.ChooseDevice(new List<int> { 5555 }, 0), "com uma só aberta, o único dispositivo não foi usado");
            Equal(-2, Adb.ChooseDevice(new List<int> { 5555, 5557 }, 0), "várias sem mira: não recusou");
            Equal(-2, Adb.ChooseDevice(new List<int> { 5555 }, -1), "mira impossível: não recusou");
            Equal(-1, Adb.ChooseDevice(new List<int>(), 0), "nenhum dispositivo: não esperou");

            // Aimed at another instance: the device of the one before is let go
            // (its serial and shell), the same one is kept.
            var adb = UninitializedAdb();
            var serial = typeof(Adb).GetProperty("Serial").GetSetMethod(true);
            serial.Invoke(adb, new object[] { "emulator-5554" });
            SetField(typeof(Adb), adb, "_serialPort", 5555);
            adb.AimAt(5555, 70001);
            Equal("emulator-5554", adb.Serial, "mirar a mesma instância largou o dispositivo dela");
            adb.AimAt(5556, 70002);
            Equal("", adb.Serial, "mirar outra instância manteve o dispositivo da anterior");

            // The window mapped is the aimed instance's, not the one in front.
            using (var front = new QuietForm { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                                               Bounds = new Rectangle(-3000, -3000, 300, 200), Opacity = 0, Text = "BlueStacks de teste 1" })
            using (var back = new QuietForm { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                                              Bounds = new Rectangle(-2500, -3000, 400, 300), Opacity = 0, Text = "BlueStacks de teste 2" })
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
                    aimed.AimAt(0, 70002);
                    var s = Emulator.Locate(aimed, 1280, 720);
                    Assert(s != null && s.Pid == 70002 && s.MainHwnd == back.Handle,
                        "a janela mapeada não é a da instância mirada (" + (s == null ? "nenhuma" : "pid " + s.Pid) + ")");
                    Assert(back.Bounds.Contains(s.ScreenRect), "a imagem mapeada saiu da janela da instância mirada: " + s.ScreenRect);
                    aimed.AimAt(0, 0);
                    s = Emulator.Locate(aimed, 1280, 720);
                    Assert(s != null && s.Pid == 70001, "sem mira (uma só aberta), não ficou com a primeira");
                }
                finally { Emulator.PlayersForTests = null; }
                front.Hide();
                back.Hide();
            }
        }

        // The shell of an Android stand-in: each command is answered after
        // `delayMs`, as a slow `input` would, with its end marker.
        private sealed class SlowShell : Stream
        {
            private readonly BlockingCollection<string> _lines;
            private readonly int _delayMs;
            private readonly StringBuilder _pending = new StringBuilder();
            public SlowShell(BlockingCollection<string> lines, int delayMs) { _lines = lines; _delayMs = delayMs; }
            public override void Write(byte[] buffer, int offset, int count)
            {
                _pending.Append(Encoding.UTF8.GetString(buffer, offset, count));
                var text = _pending.ToString();
                int nl = text.IndexOf('\n');
                if (nl < 0) return;
                _pending.Remove(0, nl + 1);
                var m = Regex.Match(text.Substring(0, nl), @"echo (__MT_[0-9a-f]+__):");
                if (!m.Success) return;
                string marker = m.Groups[1].Value;
                var t = new Thread(delegate()
                {
                    Thread.Sleep(_delayMs);
                    try { _lines.Add(""); _lines.Add(marker + ":0"); } catch { }
                });
                t.IsBackground = true;
                t.Start();
            }
            public override bool CanRead { get { return false; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return true; } }
            public override void Flush() { }
            public override long Length { get { throw new NotSupportedException(); } }
            public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
            public override int Read(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
            public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
            public override void SetLength(long value) { throw new NotSupportedException(); }
        }

        // A tap that Android takes 7 s to do (an instance just opened, seen
        // live: 8 and 10 s) is done, not failed: the 6 s deadline made the
        // player skip it. The shell is a stand-in; nothing reaches BlueStacks.
        private static void TestSlowInputIsNotDropped()
        {
            Process holder = null;
            try
            {
                var adb = UninitializedAdb();
                holder = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 40 127.0.0.1 > nul")
                                       { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
                var lines = new BlockingCollection<string>();
                SetField(typeof(Adb), adb, "_shell", holder);
                SetField(typeof(Adb), adb, "_stdin", new StreamWriter(new SlowShell(lines, 7000)) { AutoFlush = true });
                SetField(typeof(Adb), adb, "_lines", lines);
                SetField(typeof(Adb), adb, "_errorLines", new BlockingCollection<string>(256));
                var clock = Stopwatch.StartNew();
                bool tapped = adb.Tap(10, 20);
                clock.Stop();
                Assert(tapped, "um toque que o Android levou 7 s para fazer foi dado como falho (" + adb.LastError + ")");
                Assert(clock.ElapsedMilliseconds >= 6500, "o toque lento voltou antes da resposta (" + clock.ElapsedMilliseconds + " ms): a sonda não provaria nada");
                Assert(!holder.HasExited, "o toque lento derrubou a shell");
            }
            finally
            {
                if (holder != null)
                {
                    try { if (!holder.HasExited) holder.Kill(); } catch { }
                    holder.Dispose();
                }
            }
        }

        // With several open, the run says which one it runs in, and a run keeps
        // the instance it started on: a probe while it runs does not choose again.
        private static void TestRunSaysItsInstance()
        {
            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var aims = new List<bool>();
            MainForm.ProbeAimForTests = delegate(bool may) { lock (aims) aims.Add(may); };
            MacroLibrary.Ensure();
            string path = MacroLibrary.Save(StepsMacro("Emu instância", "emulator"), "emu-instancia");
            MainForm form = null;
            Adb fake = null;
            try
            {
                form = new MainForm();
                form.Opacity = 0;
                form.Show();
                PumpFor(150);
                FormField<Settings>(form, "_settings").Target = "emulator";
                // An ADB that is closed: every command fails at once, nothing is sent.
                fake = UninitializedAdb();
                typeof(Adb).GetField("_disposed", flags).SetValue(fake, true);
                typeof(MainForm).GetField("_adb", flags).SetValue(form, fake);
                MainForm.EmuProbeForTests = delegate(bool surface)
                {
                    return new MainForm.EmuProbe { Adb = fake, Running = true, SizeOk = true, W = 1280, H = 720, Instance = "BlueStacks App Player 1",
                                                   Aimed = true, AimPort = 5558, AimPid = 70002 };
                };
                InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 0);
                for (int i = 0; i < 40 && !(bool)Slot(form, 0).GetType().GetField("Running").GetValue(Slot(form, 0)); i++) PumpFor(25);
                Assert((bool)Slot(form, 0).GetType().GetField("Running").GetValue(Slot(form, 0)), "o macro do emulador não começou (a sonda abaixo não provaria nada)");
                lock (aims) Assert(aims.Count > 0 && aims[aims.Count - 1], "o Rodar não pôde escolher a instância da frente");
                Equal("em BlueStacks App Player 1", (string)Slot(form, 0).GetType().GetField("RunNote").GetValue(Slot(form, 0)),
                    "a rodada não disse em que instância roda");
                StringContains(FormField<TextLabel>(form, "lblInfo").Text, "em BlueStacks App Player 1", "a linha da rodada não disse a instância");
                Assert(fake.Pinned && fake.AimPort == 5558 && fake.AimPid == 70002,
                    "a rodada não ficou fixada na instância em que começou (porta " + fake.AimPort + ", pid " + fake.AimPid + ")");

                // While it runs, a look at the emulator (the editor's size) may not choose again.
                typeof(MainForm).GetMethod("RunEmuProbe", flags).Invoke(form, new object[] { false, (Action<MainForm.EmuProbe>)delegate { } });
                PumpFor(60);
                lock (aims) Assert(!aims[aims.Count - 1], "com o macro rodando, uma olhada no emulador pôde trocar a instância");
                InvokeForm(form, "StopAll", new Type[0]);
                for (int i = 0; i < 80 && (bool)Slot(form, 0).GetType().GetField("Running").GetValue(Slot(form, 0)); i++) PumpFor(25);
                Assert(!(bool)Slot(form, 0).GetType().GetField("Running").GetValue(Slot(form, 0)), "a rodada não parou (a sonda abaixo não provaria nada)");
                Assert(!fake.Pinned, "a instância continuou fixada depois da rodada");

                // The chip says which one, and how to choose, only with several open.
                var status = typeof(MainForm).GetMethod("ApplyEmuStatus", flags, null,
                    new[] { typeof(bool), typeof(bool), typeof(int), typeof(int), typeof(string), typeof(string), typeof(string) }, null);
                status.Invoke(form, new object[] { true, true, 1280, 720, null, null, "BlueStacks App Player 1" });
                StringContains(FormField<string>(form, "_emuChipTip"), "\"BlueStacks App Player 1\"", "a dica do chip não disse qual instância é usada");
                StringContains(FormField<string>(form, "_emuChipTip"), "da frente", "a dica do chip não disse como escolher");
                status.Invoke(form, new object[] { true, true, 1280, 720, null, null, null });
                Equal("", FormField<string>(form, "_emuChipTip"), "com uma só aberta, a dica falou de várias");
                form.Hide();
            }
            finally
            {
                MainForm.ProbeAimForTests = null;
                MainForm.EmuProbeForTests = null;
                if (form != null)
                {
                    if (fake != null) typeof(MainForm).GetField("_adb", flags).SetValue(form, null);
                    form.Dispose();
                }
                if (File.Exists(path)) File.Delete(path);
                ResetFormState();
            }
        }
    }
}
