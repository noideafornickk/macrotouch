using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // The second part of the 3.0 review (3.1): the emulator off the window's
    // thread, the whole app by keyboard, the importer, the Vigia without a
    // picture, and the smaller ones.
    internal static partial class RegressionTests
    {
        // Rodar and Gravar of an emulator macro ask BlueStacks off the
        // window's thread: the press returns at once as "Conectando ao
        // BlueStacks" (a slow ADB froze the window for seconds, and the
        // emergency key of a screen macro in the other slot with it), then is
        // done again from the start with the answer. Pressed again, or the
        // emergency key: nothing starts. Another macro in the slot, another
        // mode: the answer is dropped. The editor never waits for it.
        // BlueStacks is played by a stand-in held at a gate until each check.
        private static void TestEmulatorNeverFreezesTheWindow()
        {
            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var gate = new AutoResetEvent(false);
            MainForm.EmuProbe answer = null;
            int asked = 0;
            MainForm.EmuProbeForTests = delegate(bool surface)
            {
                Interlocked.Increment(ref asked);
                gate.WaitOne(5000);
                return answer;
            };
            MacroLibrary.Ensure();
            string first = MacroLibrary.Save(StepsMacro("Emu espera", "emulator"), "emu-espera");
            var other = StepsMacro("Emu outra", "emulator");
            other.Resolution = "1600x900";
            string second = MacroLibrary.Save(other, "emu-outra");
            Adb fake = null;
            MainForm form = null;
            try
            {
                form = new MainForm();
                form.Opacity = 0;
                form.Show();
                PumpFor(150);
                FormField<Settings>(form, "_settings").Target = "emulator";
                // The window's ADB (BlueStacks' own on this PC); a stand-in
                // that is never asked anything where there is none.
                var adbField = typeof(MainForm).GetField("_adb", flags);
                var adb = (Adb)adbField.GetValue(form);
                if (adb == null)
                {
                    fake = UninitializedAdb();
                    adbField.SetValue(form, fake);
                    adb = fake;
                }
                InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, first);
                Equal(first, SelectedPath(form), "o macro do emulador não entrou na vaga");
                var slot = FormField<Array>(form, "_slots").GetValue(0);
                Func<string, object> field = delegate(string name) { return slot.GetType().GetField(name).GetValue(slot); };
                var waiting = FormField<int[]>(form, "_playProbe");
                Action play = delegate { InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 0); };
                Action release = delegate
                {
                    gate.Set();
                    for (int i = 0; i < 20; i++) PumpFor(25);
                };
                var fits = new MainForm.EmuProbe { Adb = adb, Running = true, SizeOk = true, W = 1600, H = 900 };   // "Tela mudou" for a 1280x720 macro

                // At once, waiting: the window did not wait for BlueStacks.
                var clock = Stopwatch.StartNew();
                play();
                clock.Stop();
                Assert(clock.ElapsedMilliseconds < 400, "Rodar do emulador esperou o BlueStacks na janela: " + clock.ElapsedMilliseconds + " ms");
                Assert(waiting[0] != 0, "Rodar não ficou esperando a resposta do BlueStacks");
                Equal("Conectando ao BlueStacks", (string)field("Status"), "a vaga não disse que espera o BlueStacks");

                // The emergency key while it waits: let go; its answer starts nothing.
                SendMessage(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdRecord, IntPtr.Zero);
                Equal(0, waiting[0], "a tecla de emergência não cancelou o Rodar que esperava o BlueStacks");
                answer = fits;
                release();
                Assert(!(bool)field("Running"), "o Rodar cancelado começou quando o BlueStacks respondeu");
                Equal("Cancelado", (string)field("Status"), "a resposta do Rodar cancelado ainda fez alguma coisa");

                // Rodar again while it waits: let go too.
                play();
                Assert(waiting[0] != 0, "o segundo Rodar não ficou esperando (a sonda abaixo não provaria nada)");
                play();
                Equal(0, waiting[0], "Rodar de novo durante a espera não cancelou");
                release();
                Equal("Rodar cancelado", (string)field("Status"), "a resposta do Rodar cancelado ainda fez alguma coisa");

                // Another macro in the slot while it waits: that answer is dropped.
                play();
                InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, second);
                Equal(second, SelectedPath(form), "o outro macro não entrou na vaga durante a espera");
                answer = new MainForm.EmuProbe { Adb = adb, Running = true, SizeOk = true, W = 1280, H = 720 };   // would be "Tela mudou" for the 1600x900 one
                release();
                Assert(!(bool)field("Running"), "a resposta para o macro anterior começou o novo");
                Assert((string)field("Status") != "Tela mudou", "a resposta para o macro anterior foi usada no novo");

                // The answer comes back to Rodar, checked again from the start.
                play();
                answer = new MainForm.EmuProbe { Adb = adb, Running = false };
                release();
                Equal("BlueStacks fechado", (string)field("Status"), "com o BlueStacks fechado, a resposta não voltou ao Rodar");
                play();
                answer = new MainForm.EmuProbe { Adb = adb, Running = true, SizeOk = true, W = 1280, H = 720 };
                release();
                Equal("Tela mudou", (string)field("Status"), "o Rodar não usou o tamanho que o BlueStacks respondeu");

                // Gravar (no question asked this way): the same wait; another
                // mode meanwhile, and the answer is dropped.
                var recordWaiting = typeof(MainForm).GetField("_recordProbe", flags);
                clock.Restart();
                InvokeForm(form, "StartRecording", new Type[0]);
                clock.Stop();
                Assert(clock.ElapsedMilliseconds < 400, "Gravar no emulador esperou o BlueStacks na janela: " + clock.ElapsedMilliseconds + " ms");
                Assert((int)recordWaiting.GetValue(form) != 0, "Gravar não ficou esperando a resposta do BlueStacks");
                FormField<Settings>(form, "_settings").Target = "desktop";
                answer = new MainForm.EmuProbe { Adb = adb, Running = true };
                release();
                Assert(!FormField<bool>(form, "_recording"), "a resposta do BlueStacks começou uma gravação em outro modo");
                FormField<Settings>(form, "_settings").Target = "emulator";
                InvokeForm(form, "StartRecording", new Type[0]);
                answer = new MainForm.EmuProbe { Adb = adb, Running = false };
                release();
                Assert(!FormField<bool>(form, "_recording"), "gravou com o BlueStacks fechado");
                Equal("BlueStacks fechado", FormField<TextLabel>(form, "lblStatus").Text, "com o BlueStacks fechado, a resposta não voltou ao Gravar");
                // With something else running (a screen macro in the other slot),
                // the emergency key stops everything: the wait for BlueStacks too.
                FormField<Settings>(form, "_settings").Target = "emulator";
                play();
                Assert(waiting[0] != 0, "o Rodar não ficou esperando de novo (a sonda abaixo não provaria nada)");
                SetRunning(form, 1, true);
                try { SendMessage(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdRecord, IntPtr.Zero); }
                finally { SetRunning(form, 1, false); }
                Equal(0, waiting[0], "com a outra vaga rodando, a tecla de emergência não soltou o Rodar que esperava");
                answer = fits;
                release();
                Assert(!(bool)field("Running"), "o Rodar solto pela emergência começou quando o BlueStacks respondeu");
                Assert((string)field("Status") != "Rodando", "a resposta do Rodar solto pela emergência ainda fez alguma coisa");
                Assert(asked >= 7, "a resposta do BlueStacks não foi pedida em cada toque (" + asked + ")");
                form.Hide();
            }
            finally
            {
                MainForm.EmuProbeForTests = null;
                gate.Set();
                if (form != null)
                {
                    if (fake != null) typeof(MainForm).GetField("_adb", flags).SetValue(form, null);
                    form.Dispose();
                }
                foreach (var p in new[] { first, second }) if (File.Exists(p)) File.Delete(p);
                ResetFormState();
            }
        }

        // The editor of an emulator macro opens at once and its looks at the
        // game (Mostrar, Editar na tela, Testar) never wait for ADB: they use
        // the Android size read in the background. BlueStacks is held here for
        // good, and Mostrar still answers at once.
        private static void TestEditorNeverWaitsForAdb()
        {
            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var gate = new ManualResetEvent(false);
            int asked = 0;
            MainForm.EmuProbeForTests = delegate(bool surface)
            {
                Interlocked.Increment(ref asked);
                gate.WaitOne(8000);
                return null;
            };
            MacroLibrary.Ensure();
            string path = MacroLibrary.Save(StepsMacro("Emu passos", "emulator"), "emu-passos");
            MainForm form = null;
            object kept = null;
            System.Diagnostics.Process holder = null;
            try
            {
                form = new MainForm();
                form.Opacity = 0;
                form.Show();
                PumpFor(150);
                FormField<Settings>(form, "_settings").Target = "emulator";
                // A slow BlueStacks: an ADB whose every answer takes 3 s, and a
                // player (a window of this test) for it to be asked about. A
                // look that asked ADB would wait for it.
                var slow = UninitializedAdb();
                holder = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c ping -n 40 127.0.0.1 > nul")
                                                          { CreateNoWindow = true, UseShellExecute = false });
                var lines = new System.Collections.Concurrent.BlockingCollection<string>();
                SetField(typeof(Adb), slow, "_shell", holder);
                SetField(typeof(Adb), slow, "_stdin", new StreamWriter(new SlowShell(lines, 3000)) { AutoFlush = true });
                SetField(typeof(Adb), slow, "_lines", lines);
                SetField(typeof(Adb), slow, "_errorLines", new System.Collections.Concurrent.BlockingCollection<string>(256));
                var adbField = typeof(MainForm).GetField("_adb", flags);
                kept = adbField.GetValue(form);
                adbField.SetValue(form, slow);
                var window = form.Handle;
                Emulator.PlayersForTests = delegate
                {
                    return new List<Emulator.Player> { new Emulator.Player { Pid = 77001, Window = window, Title = "BlueStacks App Player" } };
                };
                InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                var clock = Stopwatch.StartNew();
                long opened = -1, looked = -1;
                string said = null;
                DriveEditor(form, delegate(EditorForm ed)
                {
                    opened = clock.ElapsedMilliseconds;
                    var look = Stopwatch.StartNew();
                    object[] args = { null, null };
                    typeof(EditorForm).GetMethod("TryLocateSurface", flags).Invoke(ed, args);
                    look.Stop();
                    looked = look.ElapsedMilliseconds;
                    said = (string)args[1];
                    typeof(EditorForm).GetField("_closeConfirmed", flags).SetValue(ed, true);
                    ed.Close();
                });
                Assert(opened >= 0 && opened < 1500, "os Passos do emulador esperaram o BlueStacks para abrir: " + opened + " ms");
                Assert(looked >= 0 && looked < 400, "olhar o jogo nos Passos esperou o BlueStacks: " + looked + " ms");
                Equal(EditorForm.GameGoneReason(false), said, "sem a resposta do BlueStacks, os Passos não disseram por quê");
                Assert(asked >= 1, "os Passos não pediram o tamanho da tela em segundo plano");
                form.Hide();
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
                if (holder != null)
                {
                    try { if (!holder.HasExited) holder.Kill(); } catch { }
                    holder.Dispose();
                }
                if (File.Exists(path)) File.Delete(path);
                ResetFormState();
            }
        }

        // The Vigia without a picture. Some games leave the screen capture
        // black, or stuck on an old frame while they keep moving:
        //  - "Tela parada" first asks the game's window itself (a second
        //    picture); moved, the macro goes on and this run photographs the
        //    window from then on, and says so;
        //  - black pictures in a row are said on the info line instead of the
        //    guard going blind in silence;
        //  - "os pontos sumiram" ignores pure black crops (they made every
        //    trusted point miss at once) and still catches a real change.
        private static void TestVigiaWithoutAPicture()
        {
            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            Assert(new Settings { GuardWatch = true }.Save(), "settings não salvou: " + Settings.LastSaveError);
            Func<int, byte[]> frame = delegate(int seed)
            {
                var fp = new byte[Snapshot.Cols * Snapshot.Rows];
                for (int k = 0; k < fp.Length; k++) fp[k] = (byte)(30 + (k * 7 + seed * 53) % 180);
                return fp;
            };
            var still = frame(1);
            var moving = frame(2);
            var black = new byte[Snapshot.Cols * Snapshot.Rows];
            try
            {
                using (var form = new MainForm())
                {
                    var handle = form.Handle;
                    var slot = FormField<Array>(form, "_slots").GetValue(0);
                    Func<string, object> get = delegate(string name) { return slot.GetType().GetField(name).GetValue(slot); };
                    Action<string, object> set = delegate(string name, object value) { slot.GetType().GetField(name).SetValue(slot, value); };
                    var apply = typeof(MainForm).GetMethod("ApplyFreeze", flags);
                    var jobs = new List<int> { 0 };
                    set("Macro", StepsMacro("Vigia janela", "desktop"));
                    set("Running", true);
                    set("State", PlayerState.Running);
                    set("RunId", 3);
                    long now = 0;
                    var freeze = (FreezeWatch)get("Freeze");
                    freeze.ClockTicks = delegate { return now; };
                    freeze.TickFrequency = 1000;
                    int asked = 0;
                    try
                    {
                        // The screen capture stuck, the game's window moving.
                        MainForm.PhotoForTests = delegate(int s, bool byWindow) { Interlocked.Increment(ref asked); return byWindow ? moving : still; };
                        apply.Invoke(form, new object[] { jobs, new[] { 3, 0 }, new[] { still, null }, new bool[2] });
                        now = 11 * 60 * 1000;
                        apply.Invoke(form, new object[] { jobs, new[] { 3, 0 }, new[] { still, null }, new bool[2] });
                        for (int k = 0; k < 40 && asked == 0; k++) PumpFor(25);
                        PumpFor(100);
                        Equal(1, asked, "antes de parar por \"Tela parada\", o Vigia não olhou a janela do jogo");
                        Equal("", (string)get("StopReason"), "o Vigia parou um jogo que a janela mostrava andando");
                        Assert((bool)get("PhotoByWindow"), "depois da captura parada, o Vigia continuou fotografando a tela");
                        Equal(MainForm.WindowPhotoNote, (string)get("WatchNote"), "o Vigia não disse que passou a olhar a janela");

                        // Black pictures in a row: said, then taken back when a real one comes.
                        set("WatchNote", "");
                        var blindThree = new[] { true, false };
                        for (int k = 0; k < MainForm.BlindShotsToTell - 1; k++)
                            apply.Invoke(form, new object[] { jobs, new[] { 3, 0 }, new byte[2][], blindThree });
                        Equal("", (string)get("WatchNote"), "o aviso de imagem preta veio antes da hora");
                        apply.Invoke(form, new object[] { jobs, new[] { 3, 0 }, new byte[2][], blindThree });
                        Equal(MainForm.BlindNote, (string)get("WatchNote"), "três fotos pretas seguidas não viraram aviso");
                        apply.Invoke(form, new object[] { jobs, new[] { 3, 0 }, new[] { moving, null }, new bool[2] });
                        Equal("", (string)get("WatchNote"), "com a imagem de volta, o aviso de imagem preta ficou");
                    }
                    finally
                    {
                        MainForm.PhotoForTests = null;
                        set("Running", false);
                        set("State", PlayerState.Idle);
                    }
                }
            }
            finally { ResetFormState(); }

            // The anchors: learned on real crops, then all black: no miss, blind.
            var steps = new List<Step>();
            for (int k = 0; k < 3; k++) steps.Add(new Step { X = 100 + k * 50, Y = 100, X2 = 100 + k * 50, Y2 = 100 });
            byte[][] crops = { null, null, null };
            Func<int, byte, byte[]> crop = delegate(int k, byte shade)
            {
                var c = new byte[64];
                for (int p = 0; p < 64; p++) c[p] = (byte)(shade + (p * (k + 3)) % 40);
                return c;
            };
            var anchors = new StepAnchors(steps);
            anchors.Sampler = delegate(int k) { return crops[k]; };
            Action cycle = delegate { for (int k = 0; k < 3; k++) anchors.Look(k); anchors.EndCycle(); };
            for (int k = 0; k < 3; k++) crops[k] = crop(k, 60);
            for (int c = 0; c < 14; c++) cycle();
            Equal(3, anchors.CheckableCount, "os pontos de teste não viraram referência (a sonda não provaria nada)");
            for (int k = 0; k < 3; k++) crops[k] = black;
            for (int c = 0; c < 5; c++) cycle();
            Equal(0, anchors.FailStreak, "fotos pretas fizeram os pontos \"sumirem\"");
            Assert(anchors.BlindStreak >= MainForm.BlindShotsToTell, "ciclos só com fotos pretas não contaram como Vigia sem imagem");
            for (int k = 0; k < 3; k++) crops[k] = crop(k, 200);
            for (int c = 0; c < StepAnchors.FailCyclesToAct; c++) cycle();
            Assert(anchors.FailStreak >= StepAnchors.FailCyclesToAct, "com a imagem de volta, uma mudança de verdade deixou de ser percebida");
            Equal(0, anchors.BlindStreak, "com a imagem de volta, o Vigia continuou sem imagem");

            // The second opinion is a real picture of the window: a window
            // off the screen, with a colour only it has.
            using (var probe = new QuietForm { Opacity = 1, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                                               Location = new Point(-3000, -3000), ClientSize = new Size(240, 160), FormBorderStyle = FormBorderStyle.None })
            {
                probe.BackColor = Color.FromArgb(30, 160, 90);
                probe.Show();
                PumpFor(250);   // painted and composed once, as a game window long on screen is
                var area = new Rectangle(probe.Left + 20, probe.Top + 20, 120, 80);
                using (var bmp = Snapshot.OfWindow(probe.Handle, area))
                {
                    Assert(bmp != null, "a foto da janela (PrintWindow) foi recusada");
                    var c = bmp.GetPixel(60, 40);
                    Assert(Math.Abs(c.R - 30) < 8 && Math.Abs(c.G - 160) < 8 && Math.Abs(c.B - 90) < 8,
                        "a foto da janela não é a janela: " + c);
                }
                probe.Hide();
            }
        }

        // A file held for a moment (an antivirus scan, OneDrive syncing) is
        // tried again before a save, a rename, a trip to the Lixeira or a
        // restore is called failed. The same holds are first shown to fail
        // with a single try (the probe proves the file really is held).
        private static void TestHeldFilesAreTriedAgain()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            int attempts = FileRetry.Attempts;
            var made = new List<string>();
            Action<string, FileShare, int> hold = delegate(string path, FileShare share, int ms)
            {
                var held = new FileStream(path, FileMode.Open, FileAccess.Read, share);
                var release = new Thread(delegate() { Thread.Sleep(ms); held.Dispose(); });
                release.IsBackground = true;
                release.Start();
            };
            try
            {
                // With one try, the held file fails (the probe below proves nothing otherwise).
                FileRetry.Attempts = 1;
                string a = MacroLibrary.Save(StepsMacro("Preso um", "desktop"), "preso-um");
                made.Add(a);
                hold(a, FileShare.None, 300);
                Assert(!MacroLibrary.Trash(a), "com uma tentativa só, o arquivo preso foi para a Lixeira (a sonda não prova nada)");
                Thread.Sleep(400);
                FileRetry.Attempts = attempts;

                // Sent to the Lixeira while held.
                hold(a, FileShare.None, 250);
                Assert(MacroLibrary.Trash(a), "o arquivo preso por um instante não foi para a Lixeira");
                Assert(!File.Exists(a), "o arquivo mandado para a Lixeira continuou na biblioteca");

                // Restored while its Lixeira copy is held: restored, and the copy goes once free.
                // Held for reading only (an antivirus scanning it): the read goes
                // through, the delete waits, and is what is tried again.
                var trashed = MacroLibrary.Trashed().Find(delegate(LibraryEntry e) { return Path.GetFileName(e.Path).StartsWith("preso-um", StringComparison.OrdinalIgnoreCase); });
                Assert(trashed != null, "o arquivo não estava na Lixeira");
                hold(trashed.Path, FileShare.Read, 250);
                string back = MacroLibrary.Restore(trashed.Path);
                Assert(back != null && File.Exists(back), "com a cópia da Lixeira presa, a restauração disse que falhou");
                made.Add(back);
                Assert(!File.Exists(trashed.Path), "a cópia da Lixeira ficou lá depois de solta");

                // Renamed while held (the old name goes once free).
                hold(back, FileShare.None, 250);
                string renamed = MacroLibrary.Rename(back, "preso renomeado");
                made.Add(renamed);
                Assert(File.Exists(renamed) && !File.Exists(back), "o arquivo preso por um instante não foi renomeado");

                // Saved over while held (read, then held for reading only: the
                // replace is what waits).
                var m = Macro.Load(renamed);
                m.Steps[0].DelayAfterMs = 777;
                hold(renamed, FileShare.Read, 250);
                m.Save(renamed);
                Equal(777, Macro.Load(renamed).Steps[0].DelayAfterMs, "o macro preso por um instante não foi salvo");

                // settings.json held (read only allowed): saved once free.
                Assert(new Settings { ThemeName = "Claro" }.Save(), "settings não salvou: " + Settings.LastSaveError);
                hold(Settings.FilePath, FileShare.Read, 250);
                Assert(new Settings { ThemeName = "Escuro" }.Save(), "o settings.json preso por um instante não foi salvo: " + Settings.LastSaveError);
                Equal("Escuro", Settings.Load().ThemeName, "o settings.json salvo depois da espera não é o novo");
            }
            finally
            {
                FileRetry.Attempts = attempts;
                Thread.Sleep(300);
                foreach (var p in made) if (p != null && File.Exists(p)) File.Delete(p);
                foreach (var e in MacroLibrary.Trashed()) if (Path.GetFileName(e.Path).StartsWith("preso", StringComparison.OrdinalIgnoreCase)) File.Delete(e.Path);
                ResetFormState();
                Settings.Load();
            }
        }

        // Smaller ones of the main window:
        //  - a macro of fixed screen positions recorded on one monitor still
        //    plays and edits with another monitor plugged in beside it
        //    (every point still on the primary, of the recorded size);
        //  - the chip of the screen mode asks again every 6 s whether the game
        //    is open (it said "fechado" until something redrew the window);
        //  - the run's clock moves every second, and its timer only runs then;
        //  - Windows shutting down is never held up by a question.
        private static void TestSmallerOnesOfTheWindow()
        {
            var one = new Rectangle(0, 0, 1920, 1080);
            var two = new Rectangle(0, 0, 3840, 1080);
            var fixedMacro = StepsMacro("Fixo", "desktop");
            fixedMacro.Resolution = "1920x1080";
            Assert(WindowGeometry.RecordedScreenStillThere(fixedMacro, one, one), "a mesma tela foi dada como outra");
            Assert(WindowGeometry.RecordedScreenStillThere(fixedMacro, two, one),
                "com um segundo monitor ligado ao lado, o macro gravado no primeiro deixou de valer");
            Assert(!WindowGeometry.RecordedScreenStillThere(fixedMacro, two, new Rectangle(0, 0, 1366, 768)),
                "com o monitor principal de outro tamanho, o macro continuou valendo");
            var outside = StepsMacro("Fora", "desktop");
            outside.Resolution = "1920x1080";
            outside.Steps[2].X = 2500;
            Assert(!WindowGeometry.RecordedScreenStillThere(outside, two, one), "um ponto fora do monitor principal passou");
            var path = StepsMacro("Trajeto", "desktop");
            path.Resolution = "1920x1080";
            path.Steps[1].Path = new List<int> { 100, 100, 0, 2600, 100, 40 };
            Assert(!WindowGeometry.RecordedScreenStillThere(path, two, one), "um trajeto fora do monitor principal passou");
            StringContains(MainForm.ScreenChangedInfo("1920x1080", "3840x1080"), "todos os monitores",
                "a recusa não disse que a tela é a soma dos monitores");

            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var asked = new List<string>();
            MainForm.ClosingPromptForTests = delegate(string message) { asked.Add(message); return DialogResult.No; };
            MacroLibrary.Ensure();
            var bound = StepsMacro("Chip jogo", "desktop");
            bound.AppProcess = "processo-que-nao-existe-teste.exe";
            bound.AppName = "JogoTeste";
            string boundPath = MacroLibrary.Save(bound, "chip-jogo");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    FormField<Settings>(form, "_settings").Target = "desktop";
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, boundPath);
                    var chip = FormField<Control>(form, "lblEmu");
                    StringContains(chip.Text, "fechado", "com o jogo fechado, o chip não disse (a sonda abaixo não provaria nada)");
                    // The game opens (here: the macro now names this very process).
                    var live = (Macro)typeof(MainForm).GetProperty("_macro", flags).GetValue(form, null);
                    using (var me = Process.GetCurrentProcess()) live.AppProcess = me.ProcessName + ".exe";
                    var emuTimer = FormField<System.Windows.Forms.Timer>(form, "_emuTimer");
                    typeof(System.Windows.Forms.Timer).GetMethod("OnTick", flags).Invoke(emuTimer, new object[] { EventArgs.Empty });
                    Assert(chip.Text.IndexOf("fechado", StringComparison.Ordinal) < 0,
                        "o jogo abriu e o chip continuou dizendo \"fechado\": " + chip.Text);

                    // The run's clock: once a second while running, and only then.
                    var slot = FormField<Array>(form, "_slots").GetValue(0);
                    Action<string, object> set = delegate(string name, object value) { slot.GetType().GetField(name).SetValue(slot, value); };
                    var player = (Player)slot.GetType().GetField("Player").GetValue(slot);
                    var clock = FormField<System.Windows.Forms.Timer>(form, "_clockTimer");
                    typeof(Player).GetField("_runClock", flags).SetValue(player, Stopwatch.StartNew());
                    set("Running", true);
                    set("Elapsed", TimeSpan.Zero);
                    InvokeForm(form, "SyncClockTimer", new Type[0]);
                    Assert(clock.Enabled, "o relógio da rodada não ligou com algo rodando");
                    Thread.Sleep(1100);
                    typeof(System.Windows.Forms.Timer).GetMethod("OnTick", flags).Invoke(clock, new object[] { EventArgs.Empty });
                    Assert(((TimeSpan)slot.GetType().GetField("Elapsed").GetValue(slot)).TotalSeconds >= 1,
                        "o relógio da rodada não andou entre os ciclos");
                    StringContains(FormField<TextLabel>(form, "lblInfo").Text, "00:01", "a linha da rodada não mostrou o tempo andando");
                    set("Running", false);
                    typeof(Player).GetField("_runClock", flags).SetValue(player, null);
                    InvokeForm(form, "SyncClockTimer", new Type[0]);
                    Assert(!clock.Enabled, "o relógio da rodada ficou ligado sem nada rodando");

                    // Closing with a save that fails: asks; Windows shutting down: does not.
                    Assert(new Settings().Save(), "settings não salvou: " + Settings.LastSaveError);
                    using (new FileStream(Settings.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        int attempts = FileRetry.Attempts;
                        FileRetry.Attempts = 1;
                        try
                        {
                            var normal = new FormClosingEventArgs(CloseReason.UserClosing, false);
                            InvokeForm(form, "OnClosingForm", new[] { typeof(FormClosingEventArgs) }, normal);
                            Equal(1, asked.Count, "com a gravação falhando, o fechamento comum deixou de perguntar (a sonda abaixo não provaria nada)");
                            Assert(normal.Cancel, "respondido \"Não\", o fechamento comum não foi cancelado");
                            var shutdown = new FormClosingEventArgs(CloseReason.WindowsShutDown, false);
                            InvokeForm(form, "OnClosingForm", new[] { typeof(FormClosingEventArgs) }, shutdown);
                            Equal(1, asked.Count, "o desligamento do Windows ficou esperando uma pergunta");
                            Assert(!shutdown.Cancel, "o app segurou o desligamento do Windows");
                        }
                        finally { FileRetry.Attempts = attempts; }
                    }
                }
            }
            finally
            {
                MainForm.ClosingPromptForTests = null;
                if (File.Exists(boundPath)) File.Delete(boundPath);
                ResetFormState();
            }
        }

        // An ADB not found before is looked for again every 20 s by the status
        // check, on its worker: the signature checks behind it took the
        // window's thread for seconds.
        private static void TestAdbSearchOffTheWindow()
        {
            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            int ui = Thread.CurrentThread.ManagedThreadId, searchedOn = -1, searches = 0;
            MainForm form = null;
            object kept = null;
            try
            {
                form = new MainForm();
                var h = form.Handle;
                FormField<Settings>(form, "_settings").Target = "emulator";
                var adbField = typeof(MainForm).GetField("_adb", flags);
                kept = adbField.GetValue(form);
                adbField.SetValue(form, null);
                typeof(MainForm).GetField("_lastAdbSearch", flags).SetValue(form, DateTime.MinValue);
                MainForm.AdbLocateForTests = delegate
                {
                    Interlocked.Increment(ref searches);
                    searchedOn = Thread.CurrentThread.ManagedThreadId;
                    return null;
                };
                typeof(MainForm).GetField("_emuChecking", flags).SetValue(form, false);
                InvokeForm(form, "CheckEmulatorAsync", new Type[0]);
                for (int i = 0; i < 80 && Thread.VolatileRead(ref searches) == 0; i++) PumpFor(25);
                PumpFor(100);
                Equal(1, searches, "a procura do ADB não aconteceu (a sonda não provaria nada)");
                Assert(searchedOn != ui, "a procura do ADB rodou na janela");
            }
            finally
            {
                MainForm.AdbLocateForTests = null;
                if (form != null)
                {
                    typeof(MainForm).GetField("_adb", flags).SetValue(form, kept);
                    form.Dispose();
                }
                ResetFormState();
            }
        }
    }
}
