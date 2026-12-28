using System;
using System.Collections.Generic;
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
    // The safe batch of fixes from the 3.0 review (23/09/2026): each group
    // exercises the boundary its fix claims.
    internal static partial class RegressionTests
    {
        [DllImport("user32.dll")] private static extern IntPtr GetActiveWindow();
        [DllImport("user32.dll")] private static extern bool EnableWindow(IntPtr window, bool enable);

        private const int SW_SHOW = 5, SW_SHOWNOACTIVATE = 4;

        // What WinForms passes to ShowWindow when the window appears.
        private static int ShowParamsOf(Form f)
        {
            var p = typeof(Control).GetProperty("ShowParams", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(p != null, "WinForms não expôs ShowParams");
            return (int)p.GetValue(f, null);
        }

        // A test run must never take the foreground from what the person has
        // in front (a game with a macro on it): its windows open without
        // activating, and the app's questions stay off the screen.
        private static void TestTestWindowsDoNotActivate()
        {
            Assert(ChromeForm.QuietForTests, "a rodada de testes não ligou o modo silencioso");
            ResetFormState();
            var settings = new Settings();
            using (var plain = new QuietForm { Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) })
            using (var main = new MainForm())
            using (var box = new ChoiceForm(Theme.Resolve(settings), settings, "Pergunta de teste", "Ninguém vê esta caixa.",
                                            new[] { "Ok" }, null, null, null))
            {
                Equal(SW_SHOWNOACTIVATE, ShowParamsOf(plain), "a janela simples de teste aparece tomando a frente");
                Equal(SW_SHOWNOACTIVATE, ShowParamsOf(main), "a janela principal num teste aparece tomando a frente");
                Equal(SW_SHOWNOACTIVATE, ShowParamsOf(box), "a caixa de pergunta num teste aparece tomando a frente");
                plain.Show();
                box.Show();
                Application.DoEvents();
                var active = GetActiveWindow();
                Assert(active != plain.Handle && active != box.Handle, "uma janela de teste ficou ativa ao aparecer");
                Assert(Native.IsCloaked(box.Handle), "a caixa de pergunta de um teste apareceu na tela");
                Assert(!box.TopMost, "a caixa de pergunta de um teste ficou por cima de tudo");
                box.Close();
            }
            // The app asks with ShowDialog (Ask): a modal question of a test
            // must not become the active window either (it would take the
            // keyboard from the game whenever Windows lets this process have
            // the front). Read inside its own modal loop.
            using (var modal = new ChoiceForm(Theme.Resolve(settings), settings, "Pergunta modal de teste", "Ninguém vê esta caixa.",
                                              new[] { "Ok" }, null, null, null))
            {
                IntPtr during = IntPtr.Zero, itself = IntPtr.Zero;
                var look = new System.Windows.Forms.Timer { Interval = 30 };
                look.Tick += delegate
                {
                    if (!modal.Visible) return;
                    look.Stop();
                    itself = modal.Handle;
                    during = GetActiveWindow();
                    modal.Close();
                };
                look.Start();
                try { modal.ShowDialog(); }
                finally { look.Stop(); look.Dispose(); }
                Assert(itself != IntPtr.Zero, "a pergunta modal de teste não apareceu");
                Assert(during != itself, "a pergunta modal de um teste ficou ativa (tomaria o teclado do jogo)");
            }
            // Outside a test run the app's windows open as always.
            ChromeForm.QuietForTests = false;
            try
            {
                using (var main = new MainForm())
                    Equal(SW_SHOW, ShowParamsOf(main), "fora dos testes a janela principal deixou de aparecer ativa");
            }
            finally { ChromeForm.QuietForTests = true; }
        }

        // The Lixeira hides the "Mostrar" filter, so it shows everything:
        // with "Macros" chosen before, a trashed autoclick stayed out of view
        // and "Esvaziar" deleted it along with the rest.
        private static void TestTrashShowsEverything()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            string m = MacroLibrary.Save(StepsMacro("Lixo macro", "desktop"), "lixo-macro");
            var auto = Macro.NewAutoClick();
            auto.Name = "Lixo autoclique";
            string a = MacroLibrary.Save(auto, "lixo-autoclique");
            Assert(MacroLibrary.Trash(m) && MacroLibrary.Trash(a), "não mandou os dois para a Lixeira");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    GoTo(form, "biblioteca");
                    var page = PageOf(form, "biblioteca");
                    ((Segmented)PageField(page, "_filter")).SelectedIndex = 2;   // Macros
                    LibraryTrash36(page, true);
                    Assert((bool)PageField(page, "_inTrash"), "a Lixeira não abriu");
                    Assert(!((Control)PageField(page, "_filter")).Visible, "o filtro apareceu na Lixeira (o teste supõe que ele some)");
                    var shown = (List<LibraryEntry>)PageField(page, "_shown");
                    int trashed = MacroLibrary.Trashed().Count;
                    Equal(trashed, shown.Count, "a Lixeira escondeu automações pelo filtro que ela não mostra");
                    Assert(shown.Exists(delegate(LibraryEntry e)
                        { return e.IsAutoClick && Path.GetFileName(e.Path).StartsWith("lixo-autoclique", StringComparison.OrdinalIgnoreCase); }),
                        "o autoclique da Lixeira sumiu com o filtro Macros");
                    var box = ClickAndReadBox((Control)PageField(page, "_empty"));
                    Assert(box != null, "Esvaziar não perguntou");
                    string said = "Os " + shown.Count + " itens saem do disco";
                    Assert(Array.Exists(box, delegate(string t) { return t != null && t.StartsWith(said, StringComparison.Ordinal); }),
                        "Esvaziar não disse quantas aparecem na Lixeira (" + said + "): " + string.Join(" | ", box));
                    Equal(trashed, MacroLibrary.Trashed().Count, "fechar a pergunta de Esvaziar apagou alguma coisa");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // In "Editar na tela" the list and its hint are hidden: Salvar with a
        // step off the game did nothing visible, and Ctrl+Z said nothing.
        private static void TestPaletteSaysWhy()
        {
            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var macro = new Macro { Target = "desktop", Resolution = "800x600", AppProcess = "jogo.exe", AppName = "Jogo" };
            macro.Steps.Add(new Step { X = -3850, Y = -3850, X2 = -3850, Y2 = -3850, DelayAfterMs = 500 });
            macro.Steps.Add(new Step { X = -3700, Y = -3800, X2 = -3700, Y2 = -3800, DelayAfterMs = 500 });
            // The game area sits off the screen, so the map never covers anything real.
            var game = new Rectangle(-4000, -4000, 800, 600);
            Func<RenderSurface> locate = delegate { return RenderSurface.Desktop(game); };
            using (var main = new QuietForm { Opacity = 0, ShowInTaskbar = false, Text = "janela principal de teste" })
            using (var overlay = new OverlayForm())
            {
                main.Show();
                using (var editor = NewEditor(macro, overlay, locate))
                {
                    Func<string, object> field = delegate(string name) { return typeof(EditorForm).GetField(name, flags).GetValue(editor); };
                    editor.AllowedArea = game;
                    editor.Show(main);
                    PumpFor(150);
                    ClickControl((Control)field("btnShowAll"));
                    PumpFor(100);
                    Assert((bool)field("_visualMode"), "o modo na tela não abriu");
                    var paletteHint = (TextLabel)field("lblVisualHint");
                    // "Só este": the map shows the selected step only (step 1 now).
                    ClickControl((Control)field("btnVisualScope"));
                    PumpFor(30);
                    Equal(0, overlay.Highlight, "com \"Só este\", o mapa não mostrou o passo 1 (a sonda abaixo não provaria nada)");
                    // A step off the game (typed there before, or the window shrank).
                    macro.Steps[1].X = 5000; macro.Steps[1].X2 = 5000;
                    ClickControl((Control)field("btnVisualSave"));
                    Assert(!editor.Accepted, "o Salvar aceitou um passo fora do jogo");
                    Assert((bool)field("_visualMode"), "o Salvar saiu do modo na tela sem salvar");
                    Assert(paletteHint.Visible, "a linha de dica da paleta não está visível");
                    StringContains(paletteHint.Text, "passo 2", "a paleta não disse qual passo está fora");
                    StringContains(paletteHint.Text, "Voltar", "a paleta não disse como sair");
                    Equal(1, overlay.Highlight, "o Salvar recusado selecionou o passo 2, mas o mapa continuou mostrando o passo 1");
                    macro.Steps[1].X = -3700; macro.Steps[1].X2 = -3700;
                    // Ctrl+Z on the game says it on the palette too.
                    ClickControl((Control)field("btnVisualAdd"));
                    PumpFor(50);
                    ClickControl((Control)field("btnVisualUndo"));
                    StringContains(paletteHint.Text, "desfeita", "o Desfazer na tela não disse nada na paleta");
                    CloseDiscarding(editor);
                }
            }
        }

        // The Trocar list fills the selected slot, which must be idle. Left
        // open when a key started that slot (the other slot's key also selects
        // its slot), a pick swapped the macro under the player or the take.
        private static void TestPickerNeverFillsBusySlot()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            string a = MacroLibrary.Save(StepsMacro("Troca A", "desktop"), "troca-a");
            string b = MacroLibrary.Save(StepsMacro("Troca B", "desktop"), "troca-b");
            var one = new[] { typeof(string) };
            var none = new Type[0];
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    InvokeForm(form, "LoadIntoSelected", one, a);
                    Equal(a, SelectedPath(form), "o macro A não entrou na vaga");
                    var picker = FormField<MacroPicker>(form, "picker");
                    var status = FormField<TextLabel>(form, "lblStatus");

                    // A pick that arrives while the slot plays: refused, and said.
                    InvokeForm(form, "OpenPicker", none);
                    Assert(picker.Visible, "a lista não abriu com a vaga parada");
                    SetRunning(form, 0, true);
                    try
                    {
                        InvokeForm(form, "LoadIntoSelected", one, b);
                        Equal(a, SelectedPath(form), "a lista trocou o macro de uma vaga rodando");
                        Equal("Pare antes de trocar", status.Text, "a recusa não foi dita");
                        Assert(!picker.Visible, "a lista continuou aberta sobre a vaga rodando");

                        // Recording asked for (by key) closes the list, even refused.
                        SetRunning(form, 0, false);
                        InvokeForm(form, "OpenPicker", none);
                        Assert(picker.Visible, "a lista não abriu de novo");
                        SetRunning(form, 0, true);
                        InvokeForm(form, "StartRecording", none);
                        Assert(!picker.Visible, "a gravação pedida pela tecla deixou a lista aberta");
                    }
                    finally { SetRunning(form, 0, false); }

                    // Playing asked for (by key) closes it too, even refused.
                    InvokeForm(form, "ClearSelectedSlot", none);
                    InvokeForm(form, "OpenPicker", none);
                    Assert(picker.Visible, "a lista não abriu na vaga vazia");
                    InvokeForm(form, "StartPlaying", new[] { typeof(int) }, 0);
                    Assert(!picker.Visible, "o Rodar pedido pela tecla deixou a lista aberta");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // A settings.json that cannot be OPENED (an antivirus or OneDrive
        // holding it) is not a broken file: it is read on a later try, and
        // when it stays held nothing is written over it. Only content that is
        // really unusable is replaced, after a copy is kept.
        private static void TestSettingsSurviveAHeldFile()
        {
            ResetFormState();
            int attempts = Settings.ReadAttempts, retry = Settings.ReadRetryMs;
            string blocker = null;
            Func<string[]> kept = delegate { return Directory.GetFiles(Settings.Dir, "settings-com-erro*.json"); };
            try
            {
                Assert(kept().Length == 0, "sobrou uma cópia de erro de outro teste");
                var mine = new Settings { RecordKey = new Hotkey(0, Keys.F13), ThemeName = "Claro" };
                Assert(mine.Save(), "settings não salvou: " + Settings.LastSaveError);
                byte[] original = File.ReadAllBytes(Settings.FilePath);

                // Held for a moment: read on a later try, the person's own.
                var held = new FileStream(Settings.FilePath, FileMode.Open, FileAccess.Read, FileShare.None);
                var release = new System.Threading.Thread(delegate() { System.Threading.Thread.Sleep(300); held.Dispose(); });
                release.Start();
                var s = Settings.Load();
                release.Join();
                Assert(!Settings.LoadWasReset && !Settings.WriteBlocked, "um arquivo preso por um instante foi dado como perdido");
                Equal((int)Keys.F13, s.RecordKey.Key, "as configurações lidas depois da espera não são as da pessoa");

                // Held the whole time: defaults for the session, nothing written over the file.
                using (new FileStream(Settings.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    Settings.Load();
                    Assert(Settings.WriteBlocked && Settings.LoadWasReset, "arquivo preso não bloqueou a gravação por cima");
                    StringContains(Settings.LoadWarning, "Nada foi apagado", "o aviso não disse que nada foi apagado");
                }
                Assert(!new Settings().Save(), "com o arquivo não lido, o padrão foi gravado por cima");
                CollectionEqual(original, File.ReadAllBytes(Settings.FilePath), "o settings.json mudou depois de não ser lido");
                Assert(kept().Length == 0, "um arquivo só preso foi tratado como estragado (cópia de erro criada)");

                // The main window started on a held file: the 2.5 migration does
                // not copy the old macro into the library, and nothing it does
                // while open writes over the file. (Closing it would ask, in a
                // Windows box, whether to close without saving.)
                var legacy = new Macro { Name = "antigo", Target = "desktop", Resolution = "1366x768" };
                legacy.Steps.Add(new Step { X = 10, Y = 10, X2 = 10, Y2 = 10, DelayAfterMs = 100 });
                legacy.Save(Settings.DefaultMacroPath);
                MacroLibrary.Ensure();
                int before = MacroLibrary.All().Count;
                using (new FileStream(Settings.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
                using (var form = new MainForm())
                {
                    var handle = form.Handle;
                    Equal(before, MacroLibrary.All().Count, "com o settings.json preso, a migração copiou o macro antigo para a Biblioteca");
                    InvokeForm(form, "OnLoaded", new Type[0]);
                    Equal("Configurações não lidas", FormField<TextLabel>(form, "lblStatus").Text, "a janela não disse que as configurações não foram lidas");
                }
                CollectionEqual(original, File.ReadAllBytes(Settings.FilePath), "a janela aberta sobre o settings.json não lido gravou por cima dele");
                var back = Settings.Load();
                Assert(!Settings.WriteBlocked, "o arquivo solto continuou bloqueado");
                Equal("Claro", back.ThemeName, "as configurações da pessoa não voltaram quando o arquivo foi solto");

                // Content really unusable: a copy is kept, then the defaults may be saved.
                File.WriteAllText(Settings.FilePath, "{ isto não é json", System.Text.Encoding.UTF8);
                byte[] broken = File.ReadAllBytes(Settings.FilePath);
                Settings.Load();
                Assert(Settings.LoadWasReset && !Settings.WriteBlocked, "arquivo estragado não foi reiniciado com cópia");
                Equal(1, kept().Length, "o arquivo estragado não foi guardado");
                CollectionEqual(broken, File.ReadAllBytes(kept()[0]), "a cópia guardada não é o arquivo estragado");
                // Copied, not moved: until the defaults are saved, the file is where it was.
                Assert(File.Exists(Settings.FilePath), "o settings.json estragado sumiu ao ser guardado (foi movido, não copiado)");
                CollectionEqual(broken, File.ReadAllBytes(Settings.FilePath), "o settings.json estragado mudou antes de o padrão ser salvo");
                Assert(new Settings().Save(), "com a cópia guardada, o padrão não pôde ser salvo: " + Settings.LastSaveError);
                foreach (var f in kept()) File.Delete(f);

                // Unusable, and no copy can be kept (here a folder already has
                // the copy's name): nothing is written over it, and reopening,
                // which fails the same way, is not what the warning suggests.
                blocker = Path.Combine(Settings.Dir, "settings-com-erro.json");
                Directory.CreateDirectory(blocker);
                File.WriteAllText(Settings.FilePath, "{ também não é json", System.Text.Encoding.UTF8);
                byte[] stuck = File.ReadAllBytes(Settings.FilePath);
                Settings.Load();
                Assert(Settings.WriteBlocked && Settings.LoadWasReset, "sem poder guardar a cópia, o arquivo estragado não bloqueou a gravação por cima");
                StringContains(Settings.LoadWarning, "nem guardar uma cópia", "o aviso não disse que nem a cópia pôde ser guardada");
                StringContains(Settings.LoadWarning, "C:\\MacroTouch", "o aviso da cópia que falhou não disse o que fazer");
                Assert(!new Settings().Save(), "sem cópia guardada, o padrão foi gravado por cima do arquivo estragado");
                CollectionEqual(stuck, File.ReadAllBytes(Settings.FilePath), "sem cópia guardada, o settings.json estragado mudou");
                Directory.Delete(blocker);
                blocker = null;

                // A read that fails in a way no retry fixes (not a lock): the
                // file is treated as unusable, kept aside, and the app opens.
                File.WriteAllText(Settings.FilePath, "{\"ThemeName\":\"Claro\"}", System.Text.Encoding.UTF8);
                Settings.ReadForTests = delegate(string path) { throw new NotSupportedException("caminho que o Windows não aceita (teste)"); };
                try
                {
                    Settings.Load();
                    Assert(Settings.LoadWasReset && !Settings.WriteBlocked, "a falha de leitura que não é trava não foi tratada como arquivo inutilizável");
                    StringContains(Settings.LoadWarning, "guardei o arquivo", "a falha de leitura que não é trava não guardou o arquivo");
                    Equal(1, kept().Length, "a falha de leitura que não é trava não deixou a cópia");
                }
                finally { Settings.ReadForTests = null; }
            }
            finally
            {
                Settings.ReadAttempts = attempts; Settings.ReadRetryMs = retry;
                Settings.ReadForTests = null;
                if (blocker != null && Directory.Exists(blocker)) Directory.Delete(blocker);
                if (File.Exists(Settings.DefaultMacroPath)) File.Delete(Settings.DefaultMacroPath);
                foreach (var f in kept()) File.Delete(f);
                ResetFormState();
                Settings.Load();   // no blocked state left for the next group
            }
        }

        // The single-instance lock. Held by a copy running as administrator,
        // it refuses this one access: that is "already open", not the error
        // box of an unhandled exception. And the two copies of one double
        // click no longer both quit.
        private static void TestSingleInstanceLock()
        {
            // A lock this test owns, never the app's.
            string name = "MacroTouch.Tests.Lock." + Guid.NewGuid().ToString("N");
            var me = System.Security.Principal.WindowsIdentity.GetCurrent().User;
            var security = new System.Security.AccessControl.MutexSecurity();
            security.AddAccessRule(new System.Security.AccessControl.MutexAccessRule(me,
                System.Security.AccessControl.MutexRights.FullControl, System.Security.AccessControl.AccessControlType.Deny));
            bool first, created, refused;
            using (var holder = new Mutex(true, name, out first, security))
            {
                Assert(first, "o teste não criou a trava");
                var denied = OtherCopies.TakeLock(name, out created, out refused);
                Assert(refused && denied == null && !created, "a trava de outra conta (um administrador) não foi dada como \"já está aberto\"");
                holder.ReleaseMutex();
            }
            string free = name + ".livre";
            using (var mine = OtherCopies.TakeLock(free, out created, out refused))
            {
                Assert(mine != null && created && !refused, "a trava livre não foi tomada");
                mine.ReleaseMutex();
            }

            string exe = @"C:\Jogos\MacroTouch\MacroTouch.exe";
            var twin = new OtherCopies.Copy { Pid = 11, Exe = exe, Version = "3.0.0" };
            var old = new OtherCopies.Copy { Pid = 12, Exe = @"C:\Antigo\MacroTouch.exe", Version = "2.9.16" };
            Equal(0, OtherCopies.ThatMatter(true, new[] { twin }, exe, "3.0.0").Count,
                "com a trava na mão, a cópia gêmea do mesmo clique ainda impediu esta de abrir (as duas fechavam)");
            Equal(1, OtherCopies.ThatMatter(false, new[] { twin }, exe, "3.0.0").Count,
                "sem a trava, a cópia que está aberta deixou de contar");
            Equal(1, OtherCopies.ThatMatter(true, new[] { twin, old }, exe, "3.0.0").Count,
                "com a trava na mão, a cópia de outra versão deixou de contar");
        }

        // Backspace (or Delete) with the mouse button still held on the field
        // left the selection's anchor past the end of the shorter text; the
        // next key threw and WinForms showed its error box.
        private static void TestTextFieldShrinksSafely()
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            Action<Control, string, object> call = delegate(Control c, string name, object arg)
            {
                typeof(Control).GetMethod(name, flags, null, new[] { arg.GetType() }, null).Invoke(c, new[] { arg });
            };
            using (var host = new QuietForm { Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) })
            {
                var field = new TextField { Location = new Point(0, 0), Size = new Size(240, 32) };
                host.Controls.Add(field);
                host.Show();
                foreach (var key in new[] { Keys.Back, Keys.Delete })
                {
                    field.Text = "abc";
                    // Pressed at the end (Delete: at the start), button still held.
                    int x = key == Keys.Back ? field.Width - 2 : 1;
                    call(field, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, x, 16, 0));
                    try
                    {
                        call(field, "OnKeyDown", new KeyEventArgs(key));
                        call(field, "OnKeyPress", new KeyPressEventArgs('x'));
                    }
                    finally { call(field, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, x, 16, 0)); }
                    Equal(key == Keys.Back ? "abx" : "xbc", field.Text, "a tecla depois de " + key + " com o botão segurado foi para o lugar errado");
                }
            }
        }

        // Windows accepts Ctrl+C, Alt+Espaço or Ctrl+Alt (AltGr) as global keys,
        // and they then stop copying, opening the window menu or typing "/"
        // everywhere. The field warns like it does for a typing key, and the
        // person decides. The Vigia's key is never one of the app's own.
        private static void TestShortcutKeysAreWarned()
        {
            Func<uint, Keys, string> use = delegate(uint mods, Keys k) { return Hotkey.SystemUse(new Hotkey(mods, k)); };
            StringContains(use(Native.MOD_CONTROL, Keys.C), "o copiar", "Ctrl + C não foi visto como o copiar");
            StringContains(use(Native.MOD_CONTROL, Keys.V), "o colar", "Ctrl + V não foi visto como o colar");
            StringContains(use(Native.MOD_CONTROL | Native.MOD_ALT, Keys.Q), "AltGr", "Ctrl + Alt + Q não foi visto como AltGr");
            StringContains(use(Native.MOD_ALT, Keys.Space), "menu da janela", "Alt + Espaço não foi visto como o menu da janela");
            StringContains(use(Native.MOD_ALT, Keys.F), "menus", "Alt + F não foi visto como menu dos programas");
            StringContains(use(Native.MOD_WIN, Keys.E), "Windows", "Win + E não foi visto como atalho do Windows");
            foreach (var free in new[] { new Hotkey(0, Keys.F6), new Hotkey(Native.MOD_CONTROL, Keys.F6), new Hotkey(0, Keys.Scroll),
                                         new Hotkey(0, Keys.Pause), new Hotkey(Native.MOD_CONTROL | Native.MOD_SHIFT, Keys.F10) })
                Assert(Hotkey.SystemUse(free) == null, free.Display() + " foi vista como atalho em uso");

            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    GoTo(form, "teclas");
                    var page = PageOf(form, "teclas");
                    var play = (HotkeyCapture)PageField(page, "_play");
                    var settings = FormField<Settings>(form, "_settings");
                    string before = settings.PlayKey.Display();

                    var box = PressChord(play, Keys.C, true, false, false, "Trocar a tecla");
                    Assert(box != null, "Ctrl + C como tecla de rodar não pediu confirmação");
                    StringContains(string.Join(" | ", box), "o copiar", "a pergunta não disse o que Ctrl + C faz");
                    Equal(before, settings.PlayKey.Display(), "\"Trocar a tecla\" não manteve a tecla anterior");
                    box = PressChord(play, Keys.C, true, false, false, "Usar mesmo assim");
                    Assert(box != null, "a segunda tentativa não perguntou");
                    Equal("Ctrl + C", settings.PlayKey.Display(), "\"Usar mesmo assim\" não guardou o atalho");
                    // Back to a harmless key at once: nothing of a test ever holds Ctrl + C.
                    Assert(PressChord(play, Keys.F7, false, false, false, null) == null, "F7 pediu confirmação");
                    Equal("F7", settings.PlayKey.Display(), "a tecla de rodar não voltou para F7");

                    // The typing-key warning no longer recommends Ctrl or Alt.
                    box = PressChord(play, Keys.E, false, false, false, "Trocar a tecla");
                    Assert(box != null, "E sozinha não pediu confirmação");
                    Assert(string.Join(" | ", box).IndexOf("Ctrl ou Alt", StringComparison.Ordinal) < 0,
                        "o aviso da tecla de digitação ainda recomenda Ctrl ou Alt: " + string.Join(" | ", box));
                    StringContains(string.Join(" | ", box), "A tecla E sozinha", "a letra sem Shift deixou de ser dita sozinha");
                    // With Shift it is the capital letter that stops being typed:
                    // the warning names the combination, not the key "sozinha".
                    box = PressChord(play, Keys.S, false, true, false, "Trocar a tecla");
                    Assert(box != null, "Shift + S não pediu confirmação (tira o S maiúsculo de todos os programas)");
                    string said = string.Join(" | ", box);
                    Assert(said.IndexOf("sozinha", StringComparison.Ordinal) < 0 && said.IndexOf("A combinação Shift + S", StringComparison.Ordinal) >= 0,
                        "o aviso de Shift + S não descreve a combinação: " + said);
                    Equal("F7", settings.PlayKey.Display(), "\"Trocar a tecla\" depois de Shift + S não manteve F7");
                    form.Hide();
                }

                // The Vigia's key and the app's own keys, both ways. Scroll Lock
                // and Pause cannot be sent at all; F8, the second slot's key by
                // default, can: sent by the Vigia it started or stopped the other slot.
                var s = new Settings { RecordKey = new Hotkey(0, Keys.Scroll), PlayKey = new Hotkey(0, Keys.Pause), PlayKey2 = new Hotkey(0, Keys.F8) };
                StringContains(s.GlobalKeyOf(new Hotkey(0, Keys.Scroll), true) ?? "", "gravar", "Scroll Lock não foi vista como a tecla de gravar");
                StringContains(s.GlobalKeyOf(new Hotkey(0, Keys.F8), true) ?? "", "rodar o segundo macro", "F8 não foi vista como a tecla da 2ª vaga");
                Assert(s.GlobalKeyOf(new Hotkey(0, Keys.Escape), true) == null, "Escape foi vista como tecla do app");
                s.GuardAction = 1;
                s.RecoverHotkey = new Hotkey(0, Keys.F8);
                Assert(MainForm.RecoverKeyToSend(s, true) == null, "o Vigia mandaria ao jogo a tecla da 2ª vaga (liga ou para a outra vaga)");
                StringContains(MainForm.RecoverRefusedNote(s, true), "Não tentei a tecla F8", "a parada do Vigia não disse por que não tentou a tecla");
                // With one slot the second key is not taken from Windows: F8 is
                // an ordinary key then, and the Vigia sends it.
                Assert(s.GlobalKeyOf(new Hotkey(0, Keys.F8), false) == null, "com uma vaga, F8 (não registrada) foi vista como tecla do app");
                Equal("{F8}", MainForm.RecoverKeyToSend(s, false), "com uma vaga, o Vigia recusou F8 em silêncio");
                Equal("", MainForm.RecoverRefusedNote(s, false), "com uma vaga, a parada falou de uma tecla que foi tentada");
                s.RecoverHotkey = new Hotkey(0, Keys.Escape);
                Equal("{ESC}", MainForm.RecoverKeyToSend(s, true), "o Vigia deixou de mandar Escape");
                s.RecoverHotkey = new Hotkey(0, Keys.F9);
                Func<Hotkey, bool> free2 = delegate { return true; };
                StringContains(KeysPage.Problem(s, true, 1, new Hotkey(0, Keys.F9), free2) ?? "", "Vigia",
                    "a tecla que o Vigia envia foi aceita como tecla de rodar");

                // The Se travar page refuses one of the app's keys as the Vigia's
                // (one slot here: the first macro's F7), and takes F8, which a
                // single slot leaves free.
                s.PlayKey = new Hotkey(0, Keys.F7);
                s.Save();
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    GoTo(form, "setravar");
                    var page = PageOf(form, "setravar");
                    var recover = (HotkeyCapture)PageField(page, "_recover");
                    var settings = FormField<Settings>(form, "_settings");
                    PressChord(recover, Keys.F7, false, false, false, null);
                    Equal("F9", settings.RecoverHotkey.Display(), "a tecla da 1ª vaga virou a tecla do Vigia");
                    StringContains(((Control)PageField(page, "Notice")).Text, "rodar", "a recusa não disse de quem é a tecla");
                    PressChord(recover, Keys.F8, false, false, false, null);
                    Equal("F8", settings.RecoverHotkey.Display(), "com uma vaga, F8 (livre) foi recusada como tecla do Vigia");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // A Segurar typed shorter than 100 ms became 800 ms in the step while
        // the field kept showing the typed number.
        private static void TestHoldShowsItsRealLength()
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var macro = new Macro { Target = "desktop", Resolution = "1366x768" };
            macro.Steps.Add(new Step { KindValue = StepKind.Hold, X = 100, Y = 100, X2 = 100, Y2 = 100, DurationMs = 800, DelayAfterMs = 300 });
            macro.Steps.Add(new Step { X = 200, Y = 100, X2 = 200, Y2 = 100, DelayAfterMs = 300 });
            using (var overlay = new OverlayForm())
            using (var editor = NewEditor(macro, overlay, delegate { return (RenderSurface)null; }))
            {
                Func<string, object> field = delegate(string name) { return typeof(EditorForm).GetField(name, flags).GetValue(editor); };
                var list = (StepList)field("list");
                var dur = (Stepper)field("stDur");
                list.SelectedIndex = 0;
                Equal(800, dur.Value, "o campo não mostrou a duração do Segurar");
                dur.Value = 50;
                Equal(EditorForm.MinHoldMs, macro.Steps[0].DurationMs, "um Segurar de 50 ms não ficou com o mínimo");
                Equal(EditorForm.MinHoldMs, dur.Value, "o campo continuou mostrando o número digitado, diferente do passo");
                StringContains(((TextLabel)field("lblHint")).Text, "mínimo", "o editor não disse por que o número mudou");
                // A tap turned into Segurar starts at 800 ms, as before.
                list.SelectedIndex = 1;
                ((Segmented)field("segKind")).SelectedIndex = (int)StepKind.Hold;
                Equal(800, macro.Steps[1].DurationMs, "um toque virado Segurar não começou em 800 ms");
                Equal(800, dur.Value, "o campo não mostrou os 800 ms do Segurar novo");
            }
        }

        // Segurar lasts what was recorded or typed. Its wait counted 10 ms
        // slices that Windows sleeps 15.6 ms each: a 1 s hold lasted 1.57 s.
        // Nothing real is sent: the test stands in for SendInput and the cursor.
        private static void TestHoldLastsWhatWasAsked()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            long down = -1, up = -1;
            var at = new Point(500, 400);
            DesktopInput.SendForTests = delegate(uint flags, int dx, int dy)
            {
                if ((flags & Native.MOUSEEVENTF_LEFTDOWN) != 0) down = clock.ElapsedMilliseconds;
                if ((flags & Native.MOUSEEVENTF_LEFTUP) != 0) up = clock.ElapsedMilliseconds;
                return true;
            };
            DesktopInput.CursorForTests = delegate { return at; };
            try
            {
                var input = new DesktopInput();
                Assert(input.Hold(at.X, at.Y, 1000, delegate { return false; }), "o Segurar não terminou (alvo bloqueado: " + input.TargetBlocked + ")");
                Assert(down >= 0 && up > down, "o Segurar não apertou e soltou o botão");
                long held = up - down;
                Assert(held >= 1000 && held <= 1100, "um Segurar de 1000 ms segurou " + held + " ms");
            }
            finally { DesktopInput.SendForTests = null; DesktopInput.CursorForTests = null; }
        }

        // The emulator's screen size from what each Android version prints:
        // DisplayInfo.toString in AOSP (android-7.1.2 to android-14), cut at the
        // first "}" as the app's grep does. From Android 11 on the old reading
        // took "largest app", nearly square: every touch landed elsewhere.
        private static void TestEmulatorSizeEveryAndroid()
        {
            const string modes = ", mode 1, defaultMode 1, modes [{id=1, width=1280, height=720, fps=60.000004";
            var cases = new[]
            {
                new[] { "7.1", "mOverrideDisplayInfo=DisplayInfo{\"Built-in Screen\", uniqueId \"local:0\", app 1280 x 720, real 1280 x 720, largest app 1280 x 1280, smallest app 720 x 720" + modes, "1280x720" },
                new[] { "9", "mOverrideDisplayInfo=DisplayInfo{\"Built-in Screen\", uniqueId \"local:0\", app 1280 x 720, real 1280 x 720, largest app 1280 x 1280, smallest app 720 x 720" + modes, "1280x720" },
                new[] { "10", "mOverrideDisplayInfo=DisplayInfo{\"Built-in Screen, displayId 0\", uniqueId \"local:0\", app 1280 x 720, real 1280 x 720, largest app 1280 x 1280, smallest app 720 x 720" + modes, "1280x720" },
                new[] { "11", "mOverrideDisplayInfo=DisplayInfo{\"Built-in Screen\", displayId 0, FLAG_SECURE, FLAG_SUPPORTS_PROTECTED_BUFFERS, real 1280 x 720, largest app 1280 x 1280, smallest app 720 x 720, appVsyncOff 1000000, presDeadline 16666666" + modes, "1280x720" },
                new[] { "12", "mOverrideDisplayInfo=DisplayInfo{\"Built-in Screen\", displayId 0\", displayGroupId 0, FLAG_SECURE, FLAG_SUPPORTS_PROTECTED_BUFFERS, FLAG_TRUSTED, real 1600 x 900, largest app 1600 x 1600, smallest app 900 x 900, appVsyncOff 1000000, presDeadline 16666666" + modes, "1600x900" },
                new[] { "13", "mOverrideDisplayInfo=DisplayInfo{\"Built-in Screen\", displayId 0\", displayGroupId 0, FLAG_SECURE, FLAG_SUPPORTS_PROTECTED_BUFFERS, FLAG_TRUSTED, real 1920 x 1080, largest app 1920 x 1920, smallest app 1080 x 1080, appVsyncOff 1000000, presDeadline 16666666" + modes, "1920x1080" },
                new[] { "14", "mOverrideDisplayInfo=DisplayInfo{\"Built-in Screen\", displayId 0\", displayGroupId 0, FLAG_SECURE, FLAG_SUPPORTS_PROTECTED_BUFFERS, FLAG_TRUSTED, real 720 x 1280, largest app 1280 x 1280, smallest app 720 x 720, appVsyncOff 1000000, presDeadline 16666666" + modes, "720x1280" },
            };
            foreach (var c in cases)
            {
                int w, h;
                Assert(Adb.TryParseDisplayInfo(c[1], out w, out h), "Android " + c[0] + ": o tamanho não foi lido");
                Equal(c[2], w + "x" + h, "Android " + c[0] + ": tamanho da tela errado");
            }
            int ww, hh;
            Assert(!Adb.TryParseDisplayInfo("mOverrideDisplayInfo=DisplayInfo{\"Built-in Screen\", largest app 1280 x 1280, smallest app 720 x 720", out ww, out hh),
                "sem \"real\", o tamanho quase quadrado foi aceito (a leitura de reserva não chega a rodar)");
            Assert(Adb.TryParseWmSize("Physical size: 1280x720", out ww, out hh) && ww == 1280 && hh == 720, "wm size: tamanho físico não lido");
            Assert(Adb.TryParseWmSize("Physical size: 1280x720\r\nOverride size: 1600x900", out ww, out hh) && ww == 1600 && hh == 900,
                "wm size: o tamanho redefinido (o que a tela usa) perdeu para o físico");
        }

        // A page releases the global keys (a key field sees any key). Left open
        // while the person went to the game, it silently killed Rodar and the
        // emergency key. Now the keys come back when the app leaves the front,
        // a key pressed there takes the app back to Controle and acts, and
        // coming back to the page releases them again. With a question up
        // they stay off: nothing starts behind it.
        private static void TestKeysComeBackOutsideTheApp()
        {
            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    var keys = FormField<HotkeyManager>(form, "_hotkeys");
                    Func<bool> live = delegate { return keys.IsOn(HotkeyManager.IdRecord) && keys.IsOn(HotkeyManager.IdPlay); };
                    Assert(live(), "as teclas não estavam registradas no Controle (outro programa com as mesmas teclas?)");
                    GoTo(form, "ajuda");
                    Assert(!keys.IsOn(HotkeyManager.IdRecord) && !keys.IsOn(HotkeyManager.IdPlay), "a página não soltou as teclas");

                    SendMessage(form.Handle, Native.WM_ACTIVATEAPP, IntPtr.Zero, IntPtr.Zero);   // the game came to the front
                    Assert(live(), "fora do app, com a página aberta, as teclas não voltaram");
                    SendMessage(form.Handle, Native.WM_ACTIVATEAPP, (IntPtr)1, IntPtr.Zero);     // back to the app
                    Assert(!keys.IsOn(HotkeyManager.IdRecord), "de volta ao app, na página, as teclas não foram soltas");

                    typeof(MainForm).GetField("_dialogOpen", flags).SetValue(form, true);
                    try
                    {
                        SendMessage(form.Handle, Native.WM_ACTIVATEAPP, IntPtr.Zero, IntPtr.Zero);
                        Assert(!keys.IsOn(HotkeyManager.IdRecord), "com uma pergunta aberta, as teclas voltaram");
                    }
                    finally { typeof(MainForm).GetField("_dialogOpen", flags).SetValue(form, false); }

                    // A dialog of Windows itself (a file or a colour, opened by
                    // a page) is no question of the app, but it disables the
                    // window: nothing may start behind it either.
                    EnableWindow(form.Handle, false);
                    try
                    {
                        SendMessage(form.Handle, Native.WM_ACTIVATEAPP, IntPtr.Zero, IntPtr.Zero);
                        Assert(!keys.IsOn(HotkeyManager.IdRecord), "com um diálogo do Windows aberto (janela desativada), as teclas voltaram");
                    }
                    finally { EnableWindow(form.Handle, true); }

                    // A key pressed in the game: back to Controle, and it acts
                    // (Rodar on an empty slot says so; nothing runs).
                    SendMessage(form.Handle, Native.WM_ACTIVATEAPP, IntPtr.Zero, IntPtr.Zero);
                    SendMessage(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdPlay, IntPtr.Zero);
                    Equal("controle", FormField<string>(form, "_page"), "a tecla vinda do jogo não trouxe o app de volta ao Controle");
                    Equal("Grave algo antes", FormField<TextLabel>(form, "lblStatus").Text, "a tecla vinda do jogo não agiu");
                    Assert(live(), "de volta ao Controle, as teclas não ficaram registradas");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // Every control of `root` by its place in the tree, with its bounds.
        private static Dictionary<string, Rectangle> TreeBounds(Control root)
        {
            var map = new Dictionary<string, Rectangle>();
            Action<Control, string> walk = null;
            walk = delegate(Control c, string path)
            {
                map[path] = c.Bounds;
                for (int i = 0; i < c.Controls.Count; i++)
                    walk(c.Controls[i], path + "/" + i + ":" + c.Controls[i].GetType().Name);
            };
            walk(root, root.GetType().Name);
            return map;
        }

        // Runs `act` with WinForms believing the screen is at `dpi` (120 = 125%);
        // the fonts are still measured at the real DPI of this machine.
        private static void AtDpi(double dpi, Action act)
        {
            var helper = typeof(Control).Assembly.GetType("System.Windows.Forms.DpiHelper");
            var field = helper == null ? null : helper.GetField("deviceDpi", BindingFlags.Static | BindingFlags.NonPublic);
            var init = helper == null ? null : helper.GetField("isInitialized", BindingFlags.Static | BindingFlags.NonPublic);
            Assert(field != null && init != null && field.FieldType == typeof(double), "o WinForms desta máquina não deixa simular o DPI");
            object oldDpi = field.GetValue(null), oldInit = init.GetValue(null);
            init.SetValue(null, true);
            field.SetValue(null, dpi);
            try
            {
                using (var probe = new Control()) Equal((int)dpi, probe.DeviceDpi, "a simulação de DPI não pegou");
                act();
            }
            finally
            {
                field.SetValue(null, oldDpi);
                init.SetValue(null, oldInit);
            }
        }

        // The editor, the questions and the title bar were laid out in pixels
        // at 100%: at 125% and 150% the text grew and the boxes did not
        // ("1.000 ms", "Pausa depois (ms)" and "Arrastar" came out cut). Built
        // at a simulated 125%, every box of the editor must be 1.25 times its
        // size and place at 100%, so a number left unscaled shows up here.
        // The fonts stay measured at the real DPI, so this proves the geometry;
        // on a real 125% screen the text grows by the same factor.
        private static void TestDialogsScaleWithTheScreen()
        {
            using (var probe = new Control())
                Assert(probe.DeviceDpi == 96, "este teste compara com 100% e a tela desta máquina está a " + probe.DeviceDpi * 100 / 96 + "%");
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            var macro = new Macro { Target = "desktop", Resolution = "1366x768" };
            for (int i = 0; i < 12; i++)
                macro.Steps.Add(new Step { X = 100 + i, Y = 200, X2 = 100 + i, Y2 = 200, DelayAfterMs = 1000, DurationMs = 1000,
                                           KindValue = i % 3 == 0 ? StepKind.Hold : StepKind.Tap });
            Func<Dictionary<string, Rectangle>> editorTree = delegate
            {
                var previousArea = EditorForm.WorkingAreaForTests;
                EditorForm.WorkingAreaForTests = delegate { return new Rectangle(0, 0, 1920, 1080); };
                try
                {
                using (var overlay = new OverlayForm())
                using (var editor = NewEditor(macro, overlay, delegate { return (RenderSurface)null; }))
                {
                    editor.PerformLayout();
                    ((Control)editor.Bar).PerformLayout();
                    CheckLayout(editor, "editor a " + editor.DeviceDpi * 100 / 96 + "%");
                    return TreeBounds(editor);
                }
                }
                finally { EditorForm.WorkingAreaForTests = previousArea; }
            };
            var at100 = editorTree();
            Dictionary<string, Rectangle> at125 = null;
            AtDpi(120, delegate { at125 = editorTree(); });
            var wrong = new List<string>();
            foreach (var kv in at100)
            {
                Rectangle big;
                if (!at125.TryGetValue(kv.Key, out big)) { wrong.Add(kv.Key + ": sumiu a 125%"); continue; }
                var r = kv.Value;
                Func<int, int, bool> near = delegate(int v100, int v125) { return Math.Abs(v100 * 1.25 - v125) <= 1.5; };
                if (!near(r.X, big.X) || !near(r.Y, big.Y) || !near(r.Width, big.Width) || !near(r.Height, big.Height))
                    wrong.Add(kv.Key + ": " + r + " a 100%, " + big + " a 125%");
            }
            Assert(wrong.Count == 0, "no editor, o que não acompanhou a escala:\n  " + string.Join("\n  ", wrong.ToArray()));

            // The question: what is measured (captions, the wrapped text) keeps
            // the machine's size here; everything else is 1.25 times larger.
            AtDpi(120, delegate
            {
                using (var box = new ChoiceForm(theme, settings, "Salvar cópia", "Uma cópia desta automação fica guardada na Biblioteca.",
                                                new[] { "Cancelar", "Salvar" }, new[] { ButtonRole.Ghost, ButtonRole.Accent }, "Nome", "Nome da cópia"))
                {
                    Equal(45, box.Bar.Height, "a barra de título da pergunta não acompanhou a escala");
                    Assert(box.ClientSize.Width >= 500, "a pergunta ficou mais estreita que 400 px a 100%: " + box.ClientSize.Width);
                    foreach (Control c in box.Controls)
                    {
                        // 3.3.3: 34 px buttons, and the field in the text's column
                        // (18 px margin, 40 px icon, 14 px gap: 72 px at 100%).
                        if (c is IconButton) Assert(c.Height == 42 || c.Height == 43, "um botão da pergunta ficou com a altura de 100%: " + c.Height);
                        if (c is TextField) { Equal(40, c.Height, "o campo da pergunta ficou com a altura de 100%"); Equal(90, c.Left, "a margem da pergunta ficou a de 100%"); }
                    }
                    CheckLayout(box, "pergunta a 125%");
                }
                using (var list = new StepList())
                {
                    Equal(38, list.HeaderHeight, "o cabeçalho da lista de passos ficou com a altura de 100%");
                    Equal(45, list.RowHeight, "as linhas da lista de passos ficaram com a altura de 100%");
                }
            });
        }

        // Small costs with no reason: the strip's hover timer woke the app 7
        // times a second for the whole session; the pulses repainted the glass
        // 20 times a second while a macro ran and ignored Windows' animations
        // being off, and so did the opening fade.
        private static void TestNoWorkWithoutAReason()
        {
            ResetFormState();
            bool motion = Motion.Enabled;
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(100);
                    var hover = FormField<System.Windows.Forms.Timer>(form, "_hoverTimer");
                    Assert(!hover.Enabled, "o timer da pílula roda sem a pílula na tela");
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    Assert(hover.Enabled, "na pílula, o timer do passar do mouse não ligou");
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    Assert(!hover.Enabled, "fora da pílula, o timer continuou ligado");
                    form.Hide();
                }
                using (var dot = new PulseDot())
                using (var row = new SlotRow())
                {
                    Motion.Enabled = true;
                    dot.Pulsing = true; row.Pulsing = true;
                    Assert(dot.Breathing && row.Breathing, "com as animações ligadas, o pulso não respirou");
                    dot.Pulsing = false; row.Pulsing = false;
                    Motion.Enabled = false;
                    dot.Pulsing = true; row.Pulsing = true;
                    Assert(!dot.Breathing && !row.Breathing, "com as animações do Windows desligadas, o pulso continuou repintando");
                }
                // Outside a test run the opening fade follows the animations too.
                var settings = new Settings();
                ChromeForm.QuietForTests = false;
                try
                {
                    Motion.Enabled = false;
                    using (var box = new ChoiceForm(Theme.Resolve(settings), settings, "t", "m", new[] { "Ok" }, null, null, null))
                        Equal(1.0, box.Opacity, "com as animações desligadas, a janela ainda se preparou para o fade de abertura");
                    Motion.Enabled = true;
                    using (var box = new ChoiceForm(Theme.Resolve(settings), settings, "t", "m", new[] { "Ok" }, null, null, null))
                        Equal(0.0, box.Opacity, "com as animações ligadas, o fade de abertura sumiu");
                }
                finally { ChromeForm.QuietForTests = true; }
            }
            finally { Motion.Enabled = motion; ResetFormState(); }
        }

        // Windows reads a device name in the part before the first dot: "con.2"
        // became "con.2 macro", still CON, and saving it failed later.
        private static void TestReservedNamesWithADot()
        {
            Equal("CON macro", MacroLibrary.Sanitize("CON"), "CON sozinho mudou de tratamento");
            Equal("con macro.2", MacroLibrary.Sanitize("con.2"), "con.2 continuou lido como CON pelo Windows");
            Equal("lpt1 macro.backup.velho", MacroLibrary.Sanitize("lpt1.backup.velho"), "lpt1.x.y continuou lido como LPT1");
            Equal("console", MacroLibrary.Sanitize("console"), "um nome comum foi tratado como reservado");
            string dir = NewTempDir();
            try
            {
                foreach (var name in new[] { "con.2", "nul.teste", "com3.x", "CON", "aux" })
                {
                    string path = Path.Combine(dir, MacroLibrary.Sanitize(name) + ".json");
                    File.WriteAllText(path, "{}");
                    Assert(File.Exists(path) && new FileInfo(path).Length == 2, "o Windows não aceitou o nome feito de \"" + name + "\": " + path);
                }
            }
            finally { Directory.Delete(dir, true); }
        }

        // Texts that said something else than what happens: where a new step
        // lands, an import that was adjusted in silence, "roda em loop e para",
        // a Lixeira "of what left the slot", and "1º macro" beside "2ª automação".
        private static void TestTextsSayWhatHappens()
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var settings = new Settings();
            Func<Macro, Rectangle, string> addedHint = delegate(Macro macro, Rectangle area)
            {
                using (var overlay = new OverlayForm())
                using (var editor = new EditorForm(macro, null, overlay, Theme.Resolve(settings), settings, delegate { return (RenderSurface)null; }, null))
                {
                    editor.NewStepArea = area;
                    typeof(EditorForm).GetMethod("AddStep", flags).Invoke(editor, null);
                    return ((TextLabel)typeof(EditorForm).GetField("lblHint", flags).GetValue(editor)).Text;
                }
            };
            var bound = new Macro { Target = "desktop", Resolution = "1920x1080", AppProcess = "jogo.exe", AppName = "Jogo" };
            StringContains(addedHint(bound, new Rectangle(100, 100, 800, 600)), "no meio do jogo", "o passo novo de um macro do jogo não disse que caiu no jogo");
            StringContains(addedHint(new Macro { Target = "emulator", Resolution = "1280x720" }, Rectangle.Empty), "tela do emulador",
                "o passo novo do emulador não disse que caiu na tela do emulador");
            StringContains(addedHint(new Macro { Target = "desktop", Resolution = "1920x1080" }, Rectangle.Empty), "centro da tela",
                "o passo novo de um macro da tela não disse que caiu no centro da tela");

            StringContains(OtherPagesTopic(0), "aperte de novo para parar", "a Ajuda ainda diz que o macro roda em loop e para");
            var keys = new Settings { RecordKey = new Hotkey(0, Keys.F9), PlayKey = new Hotkey(0, Keys.F9) };
            StringContains(KeysPage.Problem(keys, false, 1, new Hotkey(0, Keys.F9), delegate { return true; }) ?? "", "Gravar e rodar ficariam com a mesma tecla",
                "a página Teclas não chama as duas ações pelos nomes que têm nela");

            ResetFormState();
            MacroLibrary.Ensure();
            string file = Path.Combine(NewTempDir(), "importado.json");
            File.WriteAllText(file, "{\"Name\":\"Importado com passo fora\",\"Resolution\":\"1280x720\",\"Target\":\"emulator\",\"Steps\":" +
                                    "[{\"Kind\":0,\"X\":-50,\"Y\":100,\"X2\":-50,\"Y2\":100,\"DurationMs\":0,\"DelayAfterMs\":500}]}");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(100);
                    GoTo(form, "biblioteca");
                    var page = (LibraryPage)PageOf(form, "biblioteca");
                    page.ImportFile(file);
                    StringContains(page.MessageText, "Importado com ajustes", "a importação que corrigiu um passo não avisou");
                    form.Hide();
                }
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(file), true);
                ResetFormState();
            }
        }

        private static string OtherPagesTopic(int i)
        {
            return HelpPage.Topics("Scroll Lock", "Pause", "F8")[i, 1];
        }

        private const int WM_UPDATEUISTATE = 0x0128, UIS_SET = 1, UIS_CLEAR = 2, UISF_HIDEFOCUS = 1;

        private static Bitmap Snap(Control c)
        {
            var b = new Bitmap(c.Width, c.Height);
            c.DrawToBitmap(b, new Rectangle(0, 0, c.Width, c.Height));
            return b;
        }

        private static bool SamePixels(Bitmap a, Bitmap b)
        {
            if (a.Size != b.Size) return false;
            for (int y = 0; y < a.Height; y++)
                for (int x = 0; x < a.Width; x++)
                    if (a.GetPixel(x, y) != b.GetPixel(x, y)) return false;
            return true;
        }

        // The keyboard, the simple part: questions open on the button that
        // changes nothing (an Enter confirmed "Regravar por cima" and "Usar
        // mesmo assim" unread) and Tab walks them left to right; the dropdowns,
        // switches, style tiles and colours answer Enter or Space; Shift+Tab
        // leaves a key field instead of becoming the key; Esc in a number being
        // typed cancels the typing, not the editor; and every control marks the
        // focus, only while the keyboard is in use.
        private static void TestKeyboardBasics()
        {
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            Func<string[], ButtonRole[], string> opensOn = delegate(string[] captions, ButtonRole[] roles)
            {
                using (var box = new ChoiceForm(theme, settings, "Pergunta", "Texto.", captions, roles, null, null))
                {
                    var buttons = new List<IconButton>();
                    foreach (Control c in box.Controls) { var b = c as IconButton; if (b != null) buttons.Add(b); }
                    for (int i = 1; i < buttons.Count; i++)
                        Assert(buttons[i].Left > buttons[i - 1].Left, "o Tab da pergunta não vai da esquerda para a direita");
                    var first = box.ActiveControl as IconButton;
                    return first == null ? null : first.Caption;
                }
            };
            Equal("Cancelar", opensOn(new[] { "Cancelar", "Regravar por cima" }, new[] { ButtonRole.Ghost, ButtonRole.Danger }),
                "Regravar abriu no botão de regravar");
            Equal("Cancelar", opensOn(new[] { "Cancelar", "Ajustar e rodar" }, new[] { ButtonRole.Ghost, ButtonRole.Accent }),
                "Ajustar a janela abriu em Ajustar e rodar");
            Equal("Trocar a tecla", opensOn(new[] { "Trocar a tecla", "Usar mesmo assim" }, new[] { ButtonRole.Accent, ButtonRole.Ghost }),
                "a tecla de digitação abriu em Usar mesmo assim");
            Equal("Cancelar", opensOn(new[] { "Apagar", "Cancelar" }, new[] { ButtonRole.Danger, ButtonRole.Neutral }),
                "Apagar de vez deixou de abrir em Cancelar");
            Equal("Voltar", opensOn(new[] { "Voltar", "Descartar", "Salvar" }, new[] { ButtonRole.Ghost, ButtonRole.DangerOutline, ButtonRole.Accent }),
                "Descartar alterações não abriu em Voltar");
            using (var box = new ChoiceForm(theme, settings, "Pergunta", "Texto.", new[] { "Cancelar", "Regravar por cima" },
                                            new[] { ButtonRole.Ghost, ButtonRole.Danger }, null, null))
            {
                ((IconButton)box.ActiveControl).GetType().GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(box.ActiveControl, new object[] { new KeyEventArgs(Keys.Enter) });
                Equal(0, box.Choice, "Enter na pergunta de Regravar não ficou com Cancelar");
            }

            using (var host = new QuietForm { Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                                               Location = new Point(-3000, -3000), ClientSize = new Size(400, 300) })
            {
                var drop = new Dropdown { Location = new Point(10, 10), Size = new Size(160, 30) };
                drop.Items.AddRange(new[] { "Um", "Dois", "Três" });
                drop.SelectedIndex = 0;
                var toggle = new ToggleSwitch { Location = new Point(10, 60) };
                var swatch = new Swatch { Location = new Point(10, 100) };
                var field = new HotkeyCapture { Location = new Point(10, 150) };
                var link = new LinkText { Text = "mudar em Teclas", Location = new Point(10, 200) };
                var accent = new IconButton { Caption = "Salvar", Role = ButtonRole.Accent, Location = new Point(200, 60), Size = new Size(120, 32) };
                var other = new IconButton { Caption = "Outro", Location = new Point(200, 110), Size = new Size(120, 32) };
                host.Controls.AddRange(new Control[] { drop, toggle, swatch, field, link, accent, other });
                foreach (Control c in host.Controls) { var th = c as IThemed; if (th != null) th.ApplyTheme(theme); }
                host.Show();
                Application.DoEvents();
                var keyDown = typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic);
                Action<Control, Keys> press = delegate(Control c, Keys k) { keyDown.Invoke(c, new object[] { new KeyEventArgs(k) }); };

                press(drop, Keys.Down);
                Equal(1, drop.SelectedIndex, "↓ no menu fechado não trocou a opção");
                press(drop, Keys.Enter);
                Assert(drop.MenuOpen, "Enter não abriu o menu");
                ((ContextMenuStrip)typeof(Dropdown).GetField("_menu", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(drop)).Close();

                press(toggle, Keys.Enter);
                Assert(toggle.Checked, "Enter não ligou o interruptor");
                // Gaining or losing the focus repaints the control itself (a ring
                // drawn late, or kept after Tab had moved on). Called directly:
                // a real focus change also repaints through other paths.
                var gotFocus = typeof(Control).GetMethod("OnGotFocus", BindingFlags.Instance | BindingFlags.NonPublic);
                var lostFocus = typeof(Control).GetMethod("OnLostFocus", BindingFlags.Instance | BindingFlags.NonPublic);
                foreach (var c in new Control[] { toggle, drop, swatch })
                {
                    int repaints = 0;
                    InvalidateEventHandler count = delegate { repaints++; };
                    c.Invalidated += count;
                    gotFocus.Invoke(c, new object[] { EventArgs.Empty });
                    Assert(repaints > 0, c.GetType().Name + " não se redesenhou ao ganhar o foco (o anel apareceria atrasado)");
                    repaints = 0;
                    lostFocus.Invoke(c, new object[] { EventArgs.Empty });
                    Assert(repaints > 0, c.GetType().Name + " não se redesenhou ao perder o foco (o anel ficaria preso)");
                    c.Invalidated -= count;
                }
                int clicks = 0;
                swatch.Click += delegate { clicks++; };
                press(swatch, Keys.Space);
                Equal(1, clicks, "Espaço não escolheu a cor");

                // Shift+Tab with the key field listening moves on; it is no key.
                var before = field.Value.Display();
                field.StartCapture();
                var msg = Message.Create(field.Handle, 0x0100, (IntPtr)Keys.Tab, IntPtr.Zero);
                typeof(HotkeyCapture).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(field, new object[] { msg, Keys.Tab | Keys.Shift });
                Equal(before, field.Value.Display(), "Shift+Tab virou a tecla do campo em vez de voltar ao anterior");
                typeof(HotkeyCapture).GetMethod("StopCapture", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(field, null);

                // The ring: with the keyboard in use every control marks the
                // focus (the filled accent button too); after a click, none.
                SendMessage(host.Handle, WM_UPDATEUISTATE, (IntPtr)(UIS_CLEAR | (UISF_HIDEFOCUS << 16)), IntPtr.Zero);
                Application.DoEvents();
                foreach (var c in new Control[] { toggle, field, link, accent, swatch, drop })
                {
                    other.Focus();
                    Application.DoEvents();
                    var plain = Snap(c);
                    Assert(c.Focus(), c.GetType().Name + " não recebeu o foco");
                    Application.DoEvents();
                    var marked = Snap(c);
                    Assert(!SamePixels(plain, marked), c.GetType().Name + ": com o teclado em uso, o foco não aparece");
                }
                SendMessage(host.Handle, WM_UPDATEUISTATE, (IntPtr)(UIS_SET | (UISF_HIDEFOCUS << 16)), IntPtr.Zero);
                other.Focus();
                Application.DoEvents();
                var noRing = Snap(toggle);
                toggle.Focus();
                Application.DoEvents();
                Assert(SamePixels(noRing, Snap(toggle)), "sem o teclado em uso, o interruptor mostrou o anel de foco");
                host.Hide();
            }

            // Esc while a number is being typed cancels the typing, not the editor.
            var macro = new Macro { Target = "desktop", Resolution = "1366x768" };
            macro.Steps.Add(new Step { X = 100, Y = 100, X2 = 100, Y2 = 100, DelayAfterMs = 300 });
            using (var overlay = new OverlayForm())
            using (var editor = NewEditor(macro, overlay, delegate { return (RenderSurface)null; }))
            {
                editor.Show();
                Application.DoEvents();
                var stepper = (Stepper)typeof(EditorForm).GetField("stDelay", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(editor);
                stepper.Focus();
                typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(stepper, new object[] { new KeyEventArgs(Keys.Enter) });
                Application.DoEvents();
                Assert(stepper.Editing, "Enter não abriu a digitação do número");
                var esc = Message.Create(editor.Handle, 0x0100, (IntPtr)Keys.Escape, IntPtr.Zero);
                bool took = (bool)typeof(EditorForm).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(editor, new object[] { esc, Keys.Escape });
                Assert(!took, "Esc no número sendo digitado foi para o editor (fecharia os Passos)");
                Assert(editor.Visible && !editor.IsDisposed, "Esc no número sendo digitado fechou o editor");
                editor.Hide();
            }
        }

        // The emulator's small ones: a HD-Adb.exe refused for its signature
        // said only "BlueStacks não encontrado"; the ADB server failing (port 5037
        // taken) left "Aguardando o BlueStacks" forever, the reason in English
        // in a tooltip; bluestacks.conf was read in a way that could make
        // BlueStacks' own write fail; ADB's output was read in the console's
        // code page.
        private static void TestEmulatorSaysWhatIsWrong()
        {
            var flags = BindingFlags.Static | BindingFlags.NonPublic;
            string root = NewTempDir();
            try
            {
                string unsigned = Path.Combine(root, "sem-assinatura"), foreign = Path.Combine(root, "outra-empresa"), none = Path.Combine(root, "vazia");
                foreach (var d in new[] { unsigned, foreign, none }) Directory.CreateDirectory(d);
                string me;
                using (var p = System.Diagnostics.Process.GetCurrentProcess()) me = p.MainModule.FileName;   // this test binary: not signed
                File.Copy(me, Path.Combine(unsigned, "HD-Adb.exe"));
                string signed = Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "csc.exe");   // Microsoft's
                File.Copy(signed, Path.Combine(foreign, "HD-Adb.exe"));

                Assert(Adb.ExplainMissing(new[] { none }) == null, "sem HD-Adb.exe, inventou um motivo");
                StringContains(Adb.ExplainMissing(new[] { none, unsigned }) ?? "", "assinatura digital", "o HD-Adb.exe sem assinatura não foi explicado");
                string why = Adb.ExplainMissing(new[] { foreign }) ?? "";
                StringContains(why, "Microsoft", "o HD-Adb.exe de outra empresa não disse quem assina");
                StringContains(why, "não conhece como BlueStacks", "o HD-Adb.exe de outra empresa não disse por que foi recusado");
            }
            finally { Directory.Delete(root, true); }

            Assert(Adb.IsPortProblem("cannot bind 'tcp:5037': Uma tentativa foi feita de acessar um soquete"), "porta 5037 ocupada não foi reconhecida");
            Assert(Adb.IsPortProblem("could not install *smartsocket* listener"), "o listener do ADB não foi reconhecido");
            Assert(!Adb.IsPortProblem("error: device offline"), "aparelho offline foi tomado por porta ocupada");

            // Read so BlueStacks can still write it.
            string conf = Path.Combine(NewTempDir(), "bluestacks.conf");
            File.WriteAllText(conf, "bst.enable_adb_access=\"1\"\n");
            try
            {
                var open = typeof(Adb).GetMethod("OpenShared", flags);
                using (var reader = (StreamReader)open.Invoke(null, new object[] { conf }))
                using (var writer = new FileStream(conf, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
                    Assert(writer.CanWrite && reader.ReadLine() != null, "com o MacroTouch lendo o bluestacks.conf, o BlueStacks não conseguiria gravar");
            }
            finally { Directory.Delete(Path.GetDirectoryName(conf), true); }

            // The reason reaches the window: with no ADB, the info line says it.
            ResetFormState();
            var reasonField = typeof(Adb).GetField("<LastLocateReason>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic);
            Assert(reasonField != null, "Adb.LastLocateReason sumiu");
            object kept = reasonField.GetValue(null);
            try
            {
                using (var form = new MainForm())
                {
                    var handle = form.Handle;
                    typeof(MainForm).GetField("_adb", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, null);
                    FormField<Settings>(form, "_settings").Target = "emulator";
                    reasonField.SetValue(null, "O HD-Adb.exe em C:\\BlueStacks é assinado por \"Outra\", que esta versão do MacroTouch não conhece.");
                    InvokeForm(form, "OnLoaded", new Type[0]);
                    StringContains(FormField<TextLabel>(form, "lblInfo").Text, "assinado por", "a janela não disse por que o ADB não foi usado");
                }
            }
            finally { reasonField.SetValue(null, kept); ResetFormState(); }

            // ADB's output is UTF-8 (the device's own bytes).
            string adbPath = Adb.Locate();
            if (adbPath != null)
            {
                var adb = new Adb(adbPath);
                try
                {
                    var info = (System.Diagnostics.ProcessStartInfo)typeof(Adb).GetMethod("CreateStartInfo", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(adb, new object[] { "version", false });
                    Assert(info.StandardOutputEncoding != null && info.StandardOutputEncoding.WebName == "utf-8", "a saída do ADB não é lida em UTF-8");
                    Assert(info.StandardErrorEncoding != null && info.StandardErrorEncoding.WebName == "utf-8", "os erros do ADB não são lidos em UTF-8");
                }
                finally { adb.Dispose(); }
            }
        }

        private static int MessageFilterCount(IMessageFilter filter)
        {
            var context = typeof(Application).GetNestedType("ThreadContext", BindingFlags.NonPublic);
            Assert(context != null, "o WinForms não expôs o ThreadContext");
            var current = context.GetMethod("FromCurrent", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).Invoke(null, null);
            var list = context.GetField("messageFilters", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(current) as System.Collections.IList;
            int n = 0;
            if (list != null) foreach (var f in list) if (ReferenceEquals(f, filter)) n++;
            return n;
        }

        // Small leftovers: the Trocar list added its click watcher again on
        // each opening (one copy stayed after Close); the editor's ↑/↓ lost the
        // second of two quick clicks (taken for a double click); the
        // placeholder cache only grew; and after the emergency key stopped the
        // other slot, "Parando tudo" stayed on screen for good.
        private static void TestSmallLeftovers()
        {
            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            MacroLibrary.Ensure();
            MacroLibrary.Save(StepsMacro("Sobra A", "desktop"), "sobra-a");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(100);
                    var picker = FormField<MacroPicker>(form, "picker");
                    InvokeForm(form, "OpenPicker", new Type[0]);
                    InvokeForm(form, "OpenPicker", new Type[0]);
                    var watch = (IMessageFilter)typeof(MacroPicker).GetField("_watch", flags).GetValue(picker);
                    Equal(1, MessageFilterCount(watch), "a lista aberta duas vezes ficou com o vigia de clique registrado duas vezes");
                    picker.Close();
                    Equal(0, MessageFilterCount(watch), "fechada a lista, sobrou um vigia de clique registrado");

                    // The emergency key stops the other slot: the headline ends.
                    SetRunning(form, 1, true);
                    try
                    {
                        InvokeForm(form, "StopAll", new Type[0]);
                        Equal("Parando tudo", FormField<TextLabel>(form, "lblStatus").Text, "a tecla de emergência não disse que está parando");
                        var player = (Player)Slot(form, 1).GetType().GetField("Player").GetValue(Slot(form, 1));
                        var finished = (Delegate)typeof(Player).GetField("Finished", flags).GetValue(player);
                        finished.DynamicInvoke("Parado");
                        PumpFor(50);
                        Equal("Tudo parado", FormField<TextLabel>(form, "lblStatus").Text, "depois que a outra vaga parou, o título continuou \"Parando tudo\"");
                    }
                    finally { SetRunning(form, 1, false); }
                    form.Hide();
                }
            }
            finally { ResetFormState(); }

            // Quick clicks on the editor's ↑/↓ all count (WinForms raises Click
            // for each one when the control has no standard double click); on
            // the rest a double click stays one. Real clicks need the pointer
            // over the window on the screen, which a test never moves.
            var getStyle = typeof(Control).GetMethod("GetStyle", flags);
            var macro = new Macro { Target = "desktop", Resolution = "1366x768" };
            using (var overlay = new OverlayForm())
            using (var editor = NewEditor(macro, overlay, delegate { return (RenderSurface)null; }))
            {
                foreach (var name in new[] { "btnUp", "btnDown" })
                {
                    var b = (IconButton)typeof(EditorForm).GetField(name, flags).GetValue(editor);
                    Assert(!(bool)getStyle.Invoke(b, new object[] { ControlStyles.StandardDoubleClick }),
                        name + ": o segundo de dois cliques rápidos ainda vira duplo clique (o passo anda uma vez só)");
                }
                var close = (IconButton)typeof(EditorForm).GetField("btnClose", flags).GetValue(editor);
                Assert((bool)getStyle.Invoke(close, new object[] { ControlStyles.StandardDoubleClick }),
                    "os outros botões também passaram a contar cada clique de um duplo clique");
            }
            using (var play = new PlayButton())
                Assert((bool)getStyle.Invoke(play, new object[] { ControlStyles.StandardDoubleClick }),
                    "o Rodar passou a contar os dois cliques de um duplo clique (começaria e pararia)");

            var cache = (System.Collections.IDictionary)typeof(Placeholder).GetField("Cache", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            for (int i = 0; i < 12; i++)
            {
                var b = Placeholder.Mesh(40 + i, 30);
                Assert(b != null && b.Width > 0, "a imagem de reserva não veio");
            }
            Assert(cache.Count <= 8, "o cache da imagem de reserva passou de 8 tamanhos: " + cache.Count);
        }

        // The 3rd round of 3.0 (the slot's keys moved to Como rodar, Detalhes
        // compacted): four of its five changes had no test. Como rodar is
        // laid out again when the slot changes; Detalhes fits without
        // scrolling; the note of Tirar a proteção stays hidden and is the
        // button's tooltip instead.
        private static void TestThirdRoundDrawer()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            var bound = StepsMacro("Protegido da gaveta", "desktop");
            bound.AppName = "Jogo de Teste";
            bound.AppProcess = "jogo-de-teste.exe";
            bound.CoordinateMode = "client";
            bound.WindowLeft = 100; bound.WindowTop = 100; bound.WindowWidth = 800; bound.WindowHeight = 600;
            string pathBound = MacroLibrary.Save(bound, "protegido-gaveta");
            var auto = Macro.NewAutoClick();
            auto.Name = "Autoclique da gaveta";
            string pathAuto = MacroLibrary.Save(auto, "autoclique-gaveta");
            string pathEmu = MacroLibrary.Save(StepsMacro("Emulador da gaveta", "emulator"), "emulador-gaveta");
            var one = new[] { typeof(string) };
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    // One slot with the mouse (an autoclick: Intervalo, Botão),
                    // one on the emulator (a macro: Velocidade, Repetir).
                    InvokeForm(form, "LoadIntoSelected", one, pathAuto);
                    InvokeForm(form, "AddSecondSlot", new Type[0]);
                    FormField<MacroPicker>(form, "picker").Close();
                    InvokeForm(form, "LoadIntoSelected", one, pathEmu);
                    Equal(pathEmu, SelectedPath(form), "o macro do emulador não entrou na 2ª vaga");
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    ClickControl(FormField<SummaryLine>(form, "btnSummary"));   // the drawer, on Como rodar
                    var tabs = FormField<TabStrip>(form, "drawerTabs");
                    tabs.SelectedIndex = 0;
                    PumpFor(50);

                    // Switching slot with Como rodar on screen: the view is laid
                    // out for the slot now shown (macro rows, then autoclick rows).
                    var keys = FormField<KvBlock>(form, "kvKeys");
                    var panel = FormField<Card>(form, "runPanel");
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 1);
                    PumpFor(30);
                    Rectangle keysAfter = keys.Bounds, panelAfter = panel.Bounds;
                    InvokeForm(form, "LayoutRunView", new Type[0]);
                    Equal(panel.Bounds, panelAfter, "trocar de vaga não refez Como rodar (o painel ficou com a altura da outra vaga)");
                    Equal(keys.Bounds, keysAfter, "trocar de vaga não refez Como rodar (as teclas ficaram no lugar da outra vaga)");

                    // Detalhes of a macro tied to a game: no scrolling, the note
                    // hidden, its text in the button's tooltip.
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    InvokeForm(form, "LoadIntoSelected", one, pathBound);
                    Equal(pathBound, SelectedPath(form), "o macro vinculado não entrou na 1ª vaga");
                    tabs.SelectedIndex = 1;
                    PumpFor(50);
                    var details = FormField<ScrollHost>(form, "drawerDetails");
                    var unbind = FormField<IconButton>(form, "btnUnbind");
                    var note = FormField<TextLabel>(form, "lblUnbindNote");
                    Assert(OwnVisibleState(unbind), "o macro vinculado não mostrou Tirar a proteção (a sonda não provaria nada)");
                    Assert(details.ContentHeight <= details.ClientSize.Height,
                        "Detalhes voltou a rolar a 100%: conteúdo " + details.ContentHeight + " px em " + details.ClientSize.Height);
                    var reference = FormField<IconButton>(form, "btnVisualReference");
                    var folder = FormField<IconButton>(form, "btnFolder");
                    Assert(OwnVisibleState(reference) && reference.Width >= reference.NaturalWidth,
                        "o enquadramento ficou oculto ou com legenda cortada no painel compacto");
                    Equal(reference.Caption, reference.AccessibleName, "enquadramento perdeu o nome acessível");
                    Assert(reference.Top == folder.Top && !reference.Bounds.IntersectsWith(folder.Bounds),
                        "enquadramento e pasta não compartilham a linha de ações sem sobreposição");
                    Equal("", folder.Caption, "pasta compacta manteve legenda em vez de mostrar o ícone ao abrir Detalhes");
                    Assert(!string.IsNullOrEmpty(folder.AccessibleName) && !string.IsNullOrEmpty(FormField<ToolTip>(form, "_tips").GetToolTip(folder)),
                        "ícone da pasta perdeu descrição acessível ou dica");
                    Assert(!OwnVisibleState(note), "a nota de Tirar a proteção voltou a aparecer em Detalhes");
                    Equal(note.Text, FormField<ToolTip>(form, "_tips").GetToolTip(unbind), "o botão Tirar a proteção perdeu a dica com a nota");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // Opened from inside the zip the exe runs from a temporary folder, and
        // what is recorded there is lost: the app says so and does not start.
        private static void TestRefusesToRunFromTheZip()
        {
            string temp = @"C:\Users\Alguem\AppData\Local\Temp\";
            Assert(OtherCopies.RunningFromTemp(temp + @"Temp1_MacroTouch-3.0.zip\MacroTouch\MacroTouch.exe", temp),
                "aberto de dentro do zip (Explorer) não foi reconhecido");
            Assert(OtherCopies.RunningFromTemp(temp.ToUpperInvariant() + @"7zO1234\MacroTouch.exe", temp.TrimEnd('\\')),
                "aberto de dentro do zip (7-Zip) não foi reconhecido");
            Assert(!OtherCopies.RunningFromTemp(@"C:\Users\Alguem\Documents\MacroTouch\MacroTouch.exe", temp),
                "uma pasta comum foi tomada por temporária");
            Assert(!OtherCopies.RunningFromTemp(@"C:\Users\Alguem\AppData\Local\TempJogos\MacroTouch.exe", temp),
                "uma pasta de nome parecido com a temporária foi tomada por ela");
            StringContains(OtherCopies.FromTempMessage, "Extrair tudo", "o aviso não diz como sair disso");

            // Without TMP and TEMP Windows gives the profile (or the Windows
            // folder) as the temporary one; a TEMP of C:\ or C:\Users is no
            // better. Copies on the Desktop, in Documents or anywhere else
            // must still open.
            string profile = @"C:\Users\Alguem", windows = @"C:\Windows";
            Assert(!OtherCopies.RunningFromTemp(profile + @"\Desktop\MacroTouch\MacroTouch.exe", profile, profile, windows),
                "com o perfil como pasta temporária, a cópia da Área de Trabalho foi tomada por \"dentro do zip\"");
            Assert(!OtherCopies.RunningFromTemp(@"C:\Jogos\MacroTouch\MacroTouch.exe", @"C:\", profile, windows),
                "com C:\\ como pasta temporária, toda cópia foi tomada por \"dentro do zip\"");
            Assert(!OtherCopies.RunningFromTemp(profile + @"\Documents\MacroTouch.exe", @"C:\Users", profile, windows),
                "com C:\\Users como pasta temporária, a cópia de Documentos foi tomada por \"dentro do zip\"");
            Assert(!OtherCopies.RunningFromTemp(windows + @"\MacroTouch\MacroTouch.exe", windows, profile, windows),
                "com a pasta do Windows como temporária, a cópia foi tomada por \"dentro do zip\"");
            Assert(OtherCopies.RunningFromTemp(profile + @"\AppData\Local\Temp\Temp1_x.zip\MacroTouch.exe", profile + @"\AppData\Local\Temp", profile, windows),
                "a pasta temporária de verdade deixou de valer (a sonda acima não provaria nada)");
            Assert(OtherCopies.RunningFromTemp(windows + @"\Temp\7zO12\MacroTouch.exe", windows + @"\Temp", profile, windows),
                "a pasta temporária do Windows (C:\\Windows\\Temp) deixou de valer");

            // The real temp folder, also by its 8.3 short name: TEMP holds
            // C:\Users\ADMINI~1\... on this PC, and the exe path keeps whatever
            // form launched it. Both forms must count as the temp folder.
            string realTemp = Path.GetTempPath();
            string zipDir = Path.Combine(realTemp, "Temp1_MacroTouch-teste-" + Guid.NewGuid().ToString("N") + ".zip");
            Directory.CreateDirectory(zipDir);
            try
            {
                string exe = Path.Combine(zipDir, "MacroTouch.exe");
                File.WriteAllBytes(exe, new byte[0]);
                string shortExe = ShortPath(exe), shortTemp = ShortPath(realTemp);
                Assert(!string.Equals(shortExe, exe, StringComparison.OrdinalIgnoreCase),
                    "sem nome curto para " + exe + " (a sonda não provaria nada)");
                Assert(OtherCopies.RunningFromTemp(shortExe, realTemp),
                    "aberto pelo nome curto da pasta temporária não foi reconhecido: " + shortExe);
                Assert(OtherCopies.RunningFromTemp(exe, shortTemp),
                    "com a pasta temporária pelo nome curto, o exe pelo nome longo não foi reconhecido: " + shortTemp);
            }
            finally { Directory.Delete(zipDir, true); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetShortPathName(string longPath, StringBuilder shortPath, uint size);

        private static string ShortPath(string path)
        {
            var sb = new StringBuilder(1024);
            uint n = GetShortPathName(path, sb, (uint)sb.Capacity);
            return n > 0 && n < sb.Capacity ? sb.ToString() : path;
        }

        // The manual tells whoever upgrades to copy Macros and settings.json
        // from the 2.9 folder as they are. Every value a 2.9.16 settings.json
        // holds must come back unchanged after 3.0.1 reads and saves it, the
        // slot paths still relative (the folder stays portable), and 2.9
        // macros must load as they were, not "adjusted".
        private static void TestFilesFrom29Work()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            var made = new List<string>();
            try
            {
                const string settings29 =
                    "{\"RecordKey\":{\"Modifiers\":0,\"Key\":116},\"PlayKey\":{\"Modifiers\":0,\"Key\":117},\"PlayKey2\":{\"Modifiers\":0,\"Key\":118}," +
                    "\"Speed\":2,\"LoopMode\":\"infinite\",\"LoopCount\":10,\"MaxMinutes\":60,\"CountdownSec\":0,\"JitterPx\":0,\"JitterPercent\":1," +
                    "\"AlwaysOnTop\":true,\"Opacity\":100,\"CompactOnPlay\":true,\"CompactOpacity\":95,\"Corner\":\"tr\",\"WindowX\":437,\"WindowY\":116," +
                    "\"ThemeName\":\"Escuro\",\"AccentHex\":\"#4CAF82\",\"BackgroundHex\":\"\",\"Watchdog\":true,\"FollowPath\":true,\"FrozenMinutes\":10," +
                    "\"GuardWatch\":false,\"AnchorWatch\":true,\"GuardAction\":0,\"RecoverHotkey\":{\"Modifiers\":0,\"Key\":27}," +
                    "\"LastMacroPath\":\"Macros\\\\teste29-pc.json\",\"Target\":\"emulator\",\"BackgroundMode\":\"image\",\"GradientHex2\":\"\"," +
                    "\"BackgroundImagePath\":\"C:\\\\Users\\\\Alguem\\\\Downloads\\\\fundo.png\",\"BackgroundDim\":60," +
                    "\"CompactImagePath\":\"C:\\\\Users\\\\Alguem\\\\Downloads\\\\pilula.png\"," +
                    "\"Slot1Path\":\"Macros\\\\teste29-pc.json\",\"Slot2Path\":\"Macros\\\\teste29-emu.json\",\"Slot1Before\":\"\",\"Slot2Before\":\"\"," +
                    "\"Slot1Auto\":\"Macros\\\\teste29-auto.json\",\"Slot2Auto\":\"\",\"Slot1Emu\":\"Macros\\\\teste29-emu.json\"," +
                    "\"Slot1Pc\":\"Macros\\\\teste29-pc.json\",\"Slot2Emu\":\"Macros\\\\teste29-emu.json\",\"Slot2Pc\":\"\"," +
                    "\"TwoSlots\":true,\"SelectedSlot\":0,\"Migrated25\":true}";
                const string noWindow = "\"CoordinateMode\":\"screen\",\"WindowLeft\":0,\"WindowTop\":0,\"WindowWidth\":0,\"WindowHeight\":0," +
                                        "\"Speed\":1,\"LoopMode\":\"infinite\",\"MaxMinutes\":60,\"AppName\":\"\",\"AppProcess\":\"\",\"AppExe\":\"\",";
                var macros29 = new[]
                {
                    new[] { "teste29-emu.json",
                            "{\"Name\":\"teste29 emu\",\"Resolution\":\"1280x720\",\"Target\":\"emulator\",\"Steps\":[" +
                            "{\"Kind\":0,\"X\":966,\"Y\":238,\"X2\":966,\"Y2\":238,\"DurationMs\":0,\"DelayAfterMs\":1103,\"Path\":null,\"Drag\":null}," +
                            "{\"Kind\":0,\"X\":900,\"Y\":288,\"X2\":900,\"Y2\":288,\"DurationMs\":0,\"DelayAfterMs\":976,\"Path\":null,\"Drag\":null}]," +
                            noWindow + "\"Kind\":\"steps\",\"IntervalMs\":100,\"Button\":\"left\"}" },
                    new[] { "teste29-pc.json",
                            "{\"Name\":\"teste29 pc\",\"Resolution\":\"1366x768\",\"Target\":\"desktop\",\"Steps\":[" +
                            "{\"Kind\":0,\"X\":675,\"Y\":542,\"X2\":675,\"Y2\":542,\"DurationMs\":0,\"DelayAfterMs\":1344," +
                            "\"Path\":[723,390,407,718,401,439,713,408,479,675,542,1233],\"Drag\":null}," +
                            "{\"Kind\":2,\"X\":337,\"Y\":594,\"X2\":337,\"Y2\":594,\"DurationMs\":800,\"DelayAfterMs\":1000,\"Path\":null,\"Drag\":null}]," +
                            "\"CoordinateMode\":\"client\",\"WindowLeft\":0,\"WindowTop\":23,\"WindowWidth\":1366,\"WindowHeight\":705," +
                            "\"Speed\":2,\"LoopMode\":\"infinite\",\"MaxMinutes\":60,\"AppName\":\"Roblox\",\"AppProcess\":\"robloxplayerbeta.exe\"," +
                            "\"AppExe\":\"C:\\\\Users\\\\Alguem\\\\AppData\\\\Local\\\\Roblox\\\\Versions\\\\version-0000\\\\RobloxPlayerBeta.exe\"," +
                            "\"Kind\":\"steps\",\"IntervalMs\":100,\"Button\":\"left\"}" },
                    new[] { "teste29-auto.json",
                            "{\"Name\":\"teste29 auto\",\"Resolution\":\"\",\"Target\":\"desktop\",\"Steps\":[]," +
                            noWindow + "\"Kind\":\"autoclick\",\"IntervalMs\":100,\"Button\":\"left\"}" },
                };
                foreach (var pair in macros29)
                {
                    string p = Path.Combine(MacroLibrary.Dir, pair[0]);
                    Assert(!File.Exists(p), "sobrou " + pair[0] + " de outro teste");
                    File.WriteAllText(p, pair[1], new UTF8Encoding(false));
                    made.Add(p);
                }
                File.WriteAllText(Settings.FilePath, settings29, new UTF8Encoding(false));

                var s = Settings.Load();
                Assert(!Settings.LoadWasReset && !Settings.WriteBlocked, "o settings.json da 2.9 não foi lido como as configurações da pessoa");
                Assert(Settings.LoadWarning == null, "o settings.json da 2.9 deu aviso ao abrir: " + Settings.LoadWarning);
                Equal(Path.Combine(MacroLibrary.Dir, "teste29-pc.json"), s.Slot1Path, "a 1ª vaga da 2.9 não aponta para o macro da pasta nova");
                Assert(s.Save(), "a 3.0.1 não salvou as configurações da 2.9: " + Settings.LastSaveError);

                var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                var before = (Dictionary<string, object>)ser.DeserializeObject(settings29);
                var after = (Dictionary<string, object>)ser.DeserializeObject(File.ReadAllText(Settings.FilePath, Encoding.UTF8));
                var changed = new List<string>();
                foreach (var kv in before)
                {
                    object v;
                    if (!after.TryGetValue(kv.Key, out v)) changed.Add(kv.Key + " sumiu");
                    else if (CanonicalJson(ser.Serialize(kv.Value)) != CanonicalJson(ser.Serialize(v))) changed.Add(kv.Key + ": " + ser.Serialize(kv.Value) + " virou " + ser.Serialize(v));
                }
                Assert(changed.Count == 0, "valores da 2.9 mudaram depois de lidos e gravados pela 3.0.1: " + string.Join("; ", changed.ToArray()));

                foreach (var p in made)
                {
                    var m = Macro.Load(p);
                    Assert(m != null, Path.GetFileName(p) + " da 2.9 não abriu");
                    Assert(!m.HadUnsafeInput, Path.GetFileName(p) + " da 2.9 foi ajustado ao abrir: " + m.ValidationWarning);
                    Assert(MacroLibrary.Describe(p).Usable, Path.GetFileName(p) + " da 2.9 não ficou usável na Biblioteca");
                }
                Equal(2, Macro.Load(made[0]).Steps.Count, "passos do macro do emulador da 2.9");
                var pc = Macro.Load(made[1]);
                Equal("client", pc.CoordinateMode, "o macro da 2.9 que segue a janela passou a usar posições fixas");
                Equal(StepKind.Hold, pc.Steps[1].KindValue, "o Segurar do macro da 2.9 mudou de tipo");
                Equal(800, pc.Steps[1].DurationMs, "o Segurar do macro da 2.9 mudou de duração");
                Assert(Macro.Load(made[2]).IsAutoClick, "o autoclique da 2.9 deixou de ser autoclique");
            }
            finally
            {
                foreach (var p in made) if (File.Exists(p)) File.Delete(p);
                ResetFormState();
                Settings.Load();
            }
        }

        private static void CollectionEqual(byte[] expected, byte[] actual, string message)
        {
            bool same = expected.Length == actual.Length;
            for (int i = 0; same && i < expected.Length; i++) same = expected[i] == actual[i];
            Assert(same, message);
        }

        // A stand-in for the main window behind a settings page: the page is
        // exercised without a MainForm, so no key is ever taken from Windows.
        private sealed class FakePageHost : IPageHost
        {
            public Settings S = new Settings();
            public bool Two;
            public readonly Form W = new QuietForm();
            public Settings Settings { get { return S; } }
            public Theme Theme { get { return Theme.Resolve(S); } }
            public bool TwoSlots { get { return Two; } }
            public Form Window { get { return W; } }
            public Action SaveSettingsAction;
            public Action RailApplyAction;
            public string SaveSettingsFailure;
            public bool SaveSettings(out string error)
            {
                if (SaveSettingsAction != null) SaveSettingsAction();
                error = SaveSettingsFailure;
                return error == null;
            }
            public void ApplyTheme() { }
            public void ApplyWindow() { }
            public void ApplyRail() { if (RailApplyAction != null) RailApplyAction(); }
            public bool CanRegister(Hotkey key) { return true; }
            public int AskAnswer;
            public string LastAsk = "";
            public int Ask(string title, string message, string[] buttons, ButtonRole[] roles) { LastAsk = title + " | " + message; return AskAnswer; }
            public ChoiceSpec LastSpec;
            public int Ask(ChoiceSpec spec) { LastSpec = spec; LastAsk = spec.Title + " | " + spec.ObjectName + " | " + spec.Message; return AskAnswer; }
            public void GoTo(string page) { }
            public string SlotPath(int index) { return ""; }
            public void UseFromLibrary(string path) { }
            public void LibraryMoved(string from, string to, Macro saved = null) { }
            public string LibraryAsked = "";      // 3.6: what the Biblioteca asked of the window
            public void MakeNew(string what) { LibraryAsked = "new " + what; }
            public void ChangePace(string path) { LibraryAsked = "pace " + Path.GetFileName(path); }
            public bool EditLibraryMacro(string path, out string why) { LibraryAsked = "steps " + Path.GetFileName(path); why = null; return true; }
            public void PreviewFlow(string flowPath) { LibraryAsked = "preview " + Path.GetFileName(flowPath); }
            public void BringFromOtherVersion() { }
            public string SlotFlowPath(int index) { return ""; }
            public CaptureResult CaptureOver(string macroFile, CaptureRequest request, out string why) { why = null; return null; }
            public IGameView GameViewOf(string macroFile, out string why) { why = null; return null; }
            public bool UseFlow(string flowPath, out string why) { why = null; return true; }
            public bool Rehearse(string flowPath, out string why, bool? how = null) { why = null; return true; }
            public string RequestedTarget, OpenedTarget, ExpectedAfter;
            public bool RecordRound(string flowPath, out string why, string target = null, string expectedAfter = null)
            { RequestedTarget = target; ExpectedAfter = expectedAfter; why = null; return true; }
            public void OpenRecording(string flowPath, string reactionId, string nodeId, int image, string expectedAfter)
            { OpenedTarget = nodeId; ExpectedAfter = expectedAfter; }
            public bool RecordForFlow(FlowRecordTarget target, out string why) { why = null; return true; }
            public bool EditMacroFile(string macroFile, string flowPath, string nodeId, string reactionId, out string why) { why = null; return true; }
            public ReactionPick PickInRecording(string flowPath, Reaction working, IWin32Window owner, out string why) { why = null; return null; }
            public void FlowMoved(string from, string to) { }
            public bool RunFlow(string flowPath, out string why) { why = null; return true; }   // 3.5.8
            public FlowRunResult FlowResultFor(string flowPath) { return null; }
            public void DismissFlowResult(string flowPath) { }
            public int SlotOfFlow(string flowPath) { return -1; }
            public string PlayKeyText(int index) { return ""; }
            public void PrepareFlow(string path) { S.PreparedFlow = string.IsNullOrEmpty(path) ? "" : Path.GetFileName(path); }
            public string FlowPlayKeyText { get { return S.PlayKey == null ? "" : S.PlayKey.Display(); } }
            public bool FlowIsRunning(string path) { return false; }
            public FlowDiagnosticSnapshot FlowDiagnosticFor(string path) { return null; }
            public void StopFlow() { }
            public string FlowWindowText(string path) { return "Tela do PC"; }
            public void OpenFlowItem(string path, string nodeId, string reactionId) { }
            public bool FlowsWide { get { return S.FlowsWide; } }
            public void SetFlowsWide(bool wide) { S.FlowsWide = wide; }
            public void KeysOverlayChanged() { }
            public void ShowKeyboardSettings() { }
            public StripSample StripSample() { return null; }
        }

        // The Vigia's key against the app's own keys, on the Se travar page
        // itself. Switched to "tentar a tecla" with one of the app's keys, it
        // falls back to Escape and says why; with Escape taken by the app too
        // (chosen with "Usar mesmo assim"), it promises nothing; opened with
        // such a key kept from before, it says the key is never sent; and the
        // second slot's key only counts with a second slot.
        private static void TestVigiaKeyEdges()
        {
            Func<FakePageHost, GuardPage> open = delegate(FakePageHost h) { var p = new GuardPage(h); p.EnterPage(); return p; };
            Func<GuardPage, string> notice = delegate(GuardPage p) { return ((Control)PageField(p, "Notice")).Text ?? ""; };
            Action<GuardPage> tryKey = delegate(GuardPage p) { ((Dropdown)PageField(p, "_action")).SelectedIndex = 1; };

            var host = new FakePageHost();
            host.S.PlayKey = new Hotkey(0, Keys.F7);
            host.S.GuardWatch = true;
            host.S.RecoverHotkey = new Hotkey(0, Keys.F7);
            using (var page = open(host))
            {
                tryKey(page);
                StringContains(notice(page), "A tecla F7 é a de rodar", "a troca para a tecla do app não disse de quem ela é");
                StringContains(notice(page), "Vou tentar Escape", "a troca para a tecla do app não disse que vai tentar Escape");
                Equal((int)Keys.Escape, host.S.RecoverHotkey.Key, "a tecla do app continuou como a tecla do Vigia");
            }

            host = new FakePageHost();
            host.S.RecordKey = new Hotkey(0, Keys.Escape);   // "Usar mesmo assim"
            host.S.PlayKey = new Hotkey(0, Keys.F7);
            host.S.GuardWatch = true;
            host.S.RecoverHotkey = new Hotkey(0, Keys.F7);
            using (var page = open(host))
            {
                tryKey(page);
                StringContains(notice(page), "Escape, que eu usaria no lugar, é a tecla de gravar", "com Escape tomado pelo app, o aviso ainda prometeu Escape");
                StringContains(notice(page), "só para o macro", "com Escape tomado pelo app, o aviso não disse o que acontece");
                Assert(notice(page).IndexOf("Vou tentar Escape", StringComparison.Ordinal) < 0, "o aviso prometeu uma tecla que nunca seria enviada");
                Equal((int)Keys.F7, host.S.RecoverHotkey.Key, "com Escape tomado pelo app, a tecla do Vigia virou Escape mesmo assim");
                Assert(MainForm.RecoverKeyToSend(host.S, false) == null, "a tecla do app seria enviada ao jogo");
            }

            host = new FakePageHost();
            host.S.PlayKey = new Hotkey(0, Keys.F7);
            host.S.GuardWatch = true;
            host.S.GuardAction = 1;
            host.S.RecoverHotkey = new Hotkey(0, Keys.F7);
            using (var page = open(host))
                StringContains(notice(page), "o Vigia não a envia", "aberta com uma tecla do app como a do Vigia, a página não disse que ela nunca é enviada");

            host = new FakePageHost();
            host.S.PlayKey2 = new Hotkey(0, Keys.F8);
            host.S.GuardWatch = true;
            host.S.GuardAction = 1;
            host.S.RecoverHotkey = new Hotkey(0, Keys.F8);
            using (var page = open(host))
                Equal("", notice(page), "com uma vaga, F8 (livre) foi dada como tecla do app ao abrir");
            host.Two = true;
            using (var page = open(host))
                StringContains(notice(page), "rodar o segundo macro", "com duas vagas, F8 como tecla do Vigia não foi apontada ao abrir");
        }

        // A key held down repeats. Enter and Space act on the press only:
        // held, a switch flipped and saved itself over and over, a menu or a
        // colour opened again, the number box opened and closed, and a key
        // field captured the very Enter that armed it. And the Stepper and the
        // Slider, which take the wheel while focused, show so after a click.
        private static void TestHeldKeysActOnce()
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            using (var host = new QuietForm { Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                                               Location = new Point(-3000, -3000), ClientSize = new Size(520, 400) })
            {
                var toggle = new ToggleSwitch { Location = new Point(10, 10) };
                var drop = new Dropdown { Location = new Point(10, 40), Size = new Size(160, 30) };
                drop.Items.AddRange(new[] { "Um", "Dois" });
                drop.SelectedIndex = 0;
                var swatch = new Swatch { Location = new Point(10, 80) };
                var tile = new ThemeTile(Theme.Preset("Escuro")) { Location = new Point(60, 80) };
                var link = new LinkText { Text = "mudar em Teclas", Location = new Point(10, 180) };
                var summary = new SummaryLine { Location = new Point(10, 210) };
                var button = new IconButton { Caption = "Ok", Location = new Point(400, 10), Size = new Size(100, 32) };
                var field = new HotkeyCapture { Location = new Point(400, 60) };
                var stepper = new Stepper { Location = new Point(400, 110) };
                var slider = new Slider { Location = new Point(300, 160) };
                var other = new IconButton { Caption = "Outro", Location = new Point(400, 300), Size = new Size(100, 32) };
                host.Controls.AddRange(new Control[] { toggle, drop, swatch, tile, link, summary, button, field, stepper, slider, other });
                foreach (Control c in host.Controls) { var th = c as IThemed; if (th != null) th.ApplyTheme(theme); }
                host.Show();
                Application.DoEvents();
                Action<Control, Keys, bool> key = delegate(Control c, Keys k, bool held)
                    { SendMessage(c.Handle, 0x0100 /* WM_KEYDOWN */, (IntPtr)k, (IntPtr)(held ? 0x40000001 : 0x00000001)); };

                int flips = 0;
                toggle.CheckedChanged += delegate { flips++; };
                key(toggle, Keys.Enter, false);
                for (int i = 0; i < 3; i++) key(toggle, Keys.Enter, true);
                key(toggle, Keys.Space, true);
                Equal(1, flips, "Enter segurado virou o interruptor a cada repetição");

                key(drop, Keys.Enter, false);
                Assert(drop.MenuOpen, "Enter não abriu o menu (a sonda abaixo não provaria nada)");
                ((ContextMenuStrip)typeof(Dropdown).GetField("_menu", flags).GetValue(drop)).Close();
                Application.DoEvents();
                key(drop, Keys.Enter, true);
                Assert(!drop.MenuOpen, "a repetição do Enter reabriu o menu");

                foreach (var c in new Control[] { swatch, tile, link, summary, button })
                {
                    int n = 0;
                    EventHandler count = delegate { n++; };
                    c.Click += count;
                    key(c, Keys.Enter, false);
                    key(c, Keys.Enter, true);
                    key(c, Keys.Space, true);
                    c.Click -= count;
                    Equal(1, n, c.GetType().Name + ": Enter segurado agiu mais de uma vez");
                }

                // The key field: Enter arms it, the repeats of that Enter reach
                // it through the message loop and are no key; a fresh F7 is.
                var capturing = typeof(HotkeyCapture).GetField("_capturing", flags);
                var cmdKey = typeof(HotkeyCapture).GetMethod("ProcessCmdKey", flags);
                string before = field.Value.Display();
                key(field, Keys.Enter, false);
                Assert((bool)capturing.GetValue(field), "Enter não ligou o campo de tecla");
                cmdKey.Invoke(field, new object[] { Message.Create(field.Handle, 0x0100, (IntPtr)Keys.Enter, (IntPtr)0x40000001), Keys.Enter });
                Equal(before, field.Value.Display(), "o Enter segurado que ligou o campo virou a tecla dele");
                cmdKey.Invoke(field, new object[] { Message.Create(field.Handle, 0x0100, (IntPtr)Keys.F7, (IntPtr)0x00000001), Keys.F7 });
                Equal("F7", field.Value.Display(), "a tecla apertada depois não foi pega (a sonda acima não provaria nada)");

                stepper.Focus();
                Application.DoEvents();
                key(stepper, Keys.Enter, true);
                Assert(!stepper.Editing, "a repetição de um Enter abriu a digitação do número");
                key(stepper, Keys.Enter, false);
                Application.DoEvents();
                Assert(stepper.Editing, "Enter não abriu a digitação do número (a sonda acima não provaria nada)");
                other.Focus();
                Application.DoEvents();

                // After a click (no keyboard cues): the two that take the wheel
                // while focused still show it; the switch does not.
                SendMessage(host.Handle, WM_UPDATEUISTATE, (IntPtr)(UIS_SET | (UISF_HIDEFOCUS << 16)), IntPtr.Zero);
                Application.DoEvents();
                foreach (var c in new Control[] { stepper, slider })
                {
                    other.Focus();
                    Application.DoEvents();
                    var plain = Snap(c);
                    Assert(c.Focus(), c.GetType().Name + " não recebeu o foco");
                    Application.DoEvents();
                    Assert(!SamePixels(plain, Snap(c)), c.GetType().Name + ": focado por clique, não mostra que a roda do mouse vai para ele");
                }
                other.Focus();
                Application.DoEvents();
                var off = Snap(toggle);
                toggle.Focus();
                Application.DoEvents();
                Assert(SamePixels(off, Snap(toggle)), "sem o teclado em uso, o interruptor mostrou o anel (a sonda acima não provaria nada)");
                host.Hide();
            }
        }

        // A session on the defaults that stand in for an unread settings.json
        // (held when the app opened) closes without a question: nothing of it
        // is ever written over the file, and asking with "Não" as the default
        // kept the app open and held up the Windows shutdown. A real failure
        // to save still asks.
        private static void TestUnreadSettingsCloseQuietly()
        {
            ResetFormState();
            var asked = new List<string>();
            MainForm.ClosingPromptForTests = delegate(string message) { asked.Add(message); return DialogResult.Yes; };
            int attempts = Settings.ReadAttempts;
            try
            {
                Assert(new Settings { ThemeName = "Claro" }.Save(), "settings não salvou: " + Settings.LastSaveError);
                byte[] original = File.ReadAllBytes(Settings.FilePath);
                Settings.ReadAttempts = 1;
                using (new FileStream(Settings.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
                using (var form = new MainForm())
                {
                    Assert(Settings.WriteBlocked, "o arquivo preso não bloqueou a gravação (a sonda não provaria nada)");
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(100);
                    form.Close();
                    PumpFor(50);
                    Assert(form.IsDisposed || !form.Visible, "a janela não fechou");
                }
                Equal(0, asked.Count, "fechar a sessão sem as configurações lidas perguntou: " + string.Join(" | ", asked.ToArray()));
                CollectionEqual(original, File.ReadAllBytes(Settings.FilePath), "fechar gravou por cima do settings.json não lido");
                Settings.ReadAttempts = attempts;

                using (var form = new MainForm())
                {
                    Assert(!Settings.WriteBlocked, "o arquivo solto continuou bloqueado");
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(100);
                    // Now the save really fails (the file cannot be replaced while held).
                    using (new FileStream(Settings.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        form.Close();
                        PumpFor(50);
                    }
                }
                Equal(1, asked.Count, "com a gravação falhando de verdade, fechar deixou de perguntar (a sonda acima não provaria nada)");
            }
            finally
            {
                Settings.ReadAttempts = attempts;
                MainForm.ClosingPromptForTests = null;
                ResetFormState();
                Settings.Load();
            }
        }

        // Restored from the Lixeira with "Macros" chosen, an autoclick came
        // back hidden by the filter, the selection on something else. Choosing
        // a filter still filters (the autoclick selected stays out of view).
        private static void TestRestoredIsShown()
        {
            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            MacroLibrary.Ensure();
            var auto = Macro.NewAutoClick();
            auto.Name = "Volta autoclique";
            string a = MacroLibrary.Save(auto, "volta-autoclique");
            string m = MacroLibrary.Save(StepsMacro("Fica macro", "desktop"), "fica-macro");
            Assert(MacroLibrary.Trash(a), "não mandou o autoclique para a Lixeira");
            Func<LibraryEntry, bool> isAuto = delegate(LibraryEntry e)
                { return e != null && e.IsAutoClick && Path.GetFileName(e.Path).StartsWith("volta-autoclique", StringComparison.OrdinalIgnoreCase); };
            string restored = null;
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    GoTo(form, "biblioteca");
                    var page = PageOf(form, "biblioteca");
                    var filter = (Segmented)PageField(page, "_filter");
                    Func<LibraryEntry> current = delegate { return (LibraryEntry)typeof(LibraryPage).GetProperty("Current", flags).GetValue(page, null); };
                    filter.SelectedIndex = 2;   // Macros
                    LibraryTrash36(page, true);
                    var shown = (List<LibraryEntry>)PageField(page, "_shown");
                    int at = shown.FindIndex(delegate(LibraryEntry e) { return isAuto(e); });
                    Assert(at >= 0, "o autoclique não estava na Lixeira");
                    var list = PageField(page, "_list");
                    list.GetType().GetMethod("SetSelection").Invoke(list, new object[] { at });
                    typeof(LibraryPage).GetMethod("FillDetails", flags).Invoke(page, null);
                    Assert(isAuto(current()), "o autoclique da Lixeira não ficou selecionado");
                    typeof(LibraryPage).GetMethod("DoRestore", flags).Invoke(page, null);
                    Assert(!(bool)PageField(page, "_inTrash"), "a restauração não voltou à biblioteca");
                    Assert(isAuto(current()), "o autoclique restaurado ficou escondido pelo filtro (a seleção foi para outro)");
                    Equal(0, filter.SelectedIndex, "o filtro não voltou para Tudo");
                    restored = current().Path;
                    // Choosing a filter still filters, the selected autoclick included.
                    filter.SelectedIndex = 2;
                    Assert(!((List<LibraryEntry>)PageField(page, "_shown")).Exists(delegate(LibraryEntry e) { return isAuto(e); }),
                        "escolher Macros deixou de esconder os autocliques (o filtro voltou sozinho para Tudo)");
                    Equal(2, filter.SelectedIndex, "escolher Macros não ficou em Macros");
                    form.Hide();
                }
            }
            finally
            {
                foreach (var p in new[] { restored, m, a }) if (p != null && File.Exists(p)) File.Delete(p);
                foreach (var e in MacroLibrary.Trashed()) if (isAuto(e)) File.Delete(e.Path);
                ResetFormState();
            }
        }

        // A macro of fixed positions tied to a game that is not open: a step
        // added by hand lands among the existing steps (there is no window to
        // centre it on), and the hint said "no meio do jogo".
        private static void TestNewStepAmongSteps()
        {
            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var macro = new Macro { Target = "desktop", Resolution = RenderSurface.Desktop().ResolutionLabel,
                                    AppProcess = "jogo-que-nao-esta-aberto-teste.exe", AppName = "Jogo fechado" };
            macro.Steps.Add(new Step { X = 200, Y = 300, X2 = 200, Y2 = 300, DelayAfterMs = 500 });
            macro.Steps.Add(new Step { X = 400, Y = 500, X2 = 400, Y2 = 500, DelayAfterMs = 500 });
            MacroLibrary.Ensure();
            string path = MacroLibrary.Save(macro, "passos-sem-jogo");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    Equal(path, SelectedPath(form), "o macro de teste não entrou na vaga");
                    DriveEditor(form, delegate(EditorForm ed)
                    {
                        var steps = ((Macro)typeof(EditorForm).GetField("_macro", flags).GetValue(ed)).Steps;
                        var hint = (TextLabel)typeof(EditorForm).GetField("lblHint", flags).GetValue(ed);
                        Assert(ed.OfflineReason != null && ed.NewStepAmongSteps, "sem o jogo aberto, o editor não soube que o passo novo cai entre os passos");
                        typeof(EditorForm).GetMethod("AddStep", flags).Invoke(ed, null);
                        StringContains(hint.Text, "junto dos passos que já existem", "o passo novo sem o jogo aberto não disse onde caiu");
                        Assert(hint.Text.IndexOf("no meio do jogo", StringComparison.Ordinal) < 0, "o passo novo sem o jogo aberto disse que caiu no meio do jogo");
                        Equal(3, steps.Count, "o passo novo não entrou");
                        Equal(new Point(300, 400), new Point(steps[1].X, steps[1].Y), "o passo novo não nasceu no meio dos passos que já existem");
                        typeof(EditorForm).GetField("_closeConfirmed", flags).SetValue(ed, true);
                        ed.Close();
                    });
                    form.Hide();
                }
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
                ResetFormState();
            }
        }

        // Why "adb devices" failed. "Porta do ADB ocupada" only on the ADB's
        // own words for it: its usual "starting now at tcp:5037" line is no
        // conflict, and a first start slower than the wait is not one either.
        // Then the whole way, through a stand-in ADB that writes its error in
        // UTF-8 and quits, as the chip and its tooltip get it.
        private static void TestAdbServerProblems()
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            string detail;
            Assert(Adb.ServerProblem("* daemon not running; starting now at tcp:5037", true, null, -1, out detail) == Adb.ProblemServer,
                "um início lento do ADB virou \"Porta do ADB ocupada\"");
            StringContains(detail, "tempo limite", "o detalhe não disse que o tempo acabou");
            Assert(Adb.ServerProblem("* daemon not running; starting now at tcp:5037\nADB server didn't ACK\n* failed to start daemon\n" +
                                     "error: cannot connect to daemon", false, null, 1, out detail) == Adb.ProblemServer,
                "\"starting now at tcp:5037\" foi tomado por porta ocupada");
            StringContains(detail, "didn't ACK", "o detalhe perdeu as palavras do ADB");
            Assert(Adb.ServerProblem("error: could not install *smartsocket* listener: cannot bind to 127.0.0.1:5037: (10048)", false, null, 1, out detail)
                   == Adb.ProblemPort, "a porta tomada por outro programa não foi reconhecida");
            Assert(Adb.IsPortProblem("cannot bind 'tcp:5037': Foi feita uma tentativa de acessar um soquete de uma maneira que é proibida " +
                                     "pelas permissões de acesso. (10013)"), "a porta reservada pelo Windows não foi reconhecida");
            Assert(!Adb.IsPortProblem("error: device offline"), "aparelho offline foi tomado por porta ocupada");
            Adb.ServerProblem("", false, "processo não iniciou", -1, out detail);
            Equal("processo não iniciou", detail, "sem palavras do ADB, o detalhe não disse por que falhou");
            Adb.ServerProblem(null, false, null, 1, out detail);
            Equal("código 1", detail, "sem palavras do ADB, o detalhe não trouxe o código");

            string dir = NewTempDir();
            try
            {
                string src = Path.Combine(dir, "adbfalso.cs"), exe = Path.Combine(dir, "adb-falso-teste.exe");
                File.WriteAllText(src,
                    "using System; using System.IO;\n" +
                    "static class P { static int Main() {\n" +
                    "  var b = File.ReadAllBytes(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, \"saida.txt\"));\n" +
                    "  using (var e = Console.OpenStandardError()) e.Write(b, 0, b.Length);\n" +
                    "  return 1; } }\n");
                string csc = Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "csc.exe");
                var psi = new System.Diagnostics.ProcessStartInfo(csc, "/nologo /target:exe \"/out:" + exe + "\" \"" + src + "\"")
                    { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
                using (var p = System.Diagnostics.Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(30000);
                    Assert(p.ExitCode == 0 && File.Exists(exe), "não compilou o ADB falso de teste: " + output);
                }
                // An Adb object without its constructor, which only accepts a
                // signed BlueStacks: what is under test is how a failed run is read.
                var adb = UninitializedAdb();
                typeof(Adb).GetField("<ExePath>k__BackingField", flags).SetValue(adb, exe);
                var enumerate = typeof(Adb).GetMethod("EnumerateEmulatorSerialsUnsafe", flags);
                string said = Path.Combine(dir, "saida.txt");

                File.WriteAllBytes(said, Encoding.UTF8.GetBytes("error: could not install *smartsocket* listener: cannot bind to 127.0.0.1:5037: " +
                                                                  "Normalmente é permitida apenas uma utilização de cada endereço de soquete. (10048)"));
                enumerate.Invoke(adb, null);
                Equal(Adb.ProblemPort[0], adb.DeviceProblem, "o erro de porta do ADB não chegou ao chip");
                StringContains(adb.ServerDetail ?? "", "utilização de cada endereço", "o detalhe do ADB não foi lido em UTF-8 (acentos trocados)");

                File.WriteAllBytes(said, Encoding.UTF8.GetBytes("* daemon not running; starting now at tcp:5037\nADB server didn't ACK\n* failed to start daemon"));
                enumerate.Invoke(adb, null);
                Equal(Adb.ProblemServer[0], adb.DeviceProblem, "o ADB que morreu por outro motivo virou porta ocupada no chip");
                StringContains(adb.ServerDetail ?? "", "didn't ACK", "o detalhe do servidor que morreu não chegou à dica do chip");
            }
            finally { Directory.Delete(dir, true); }
        }

        // Both Vigia stops ("Tela parada", "Os pontos sumiram") say why the key
        // was not tried when it is one of the app's own: the stop used to
        // look like the key had been tried and failed. Driven directly: a
        // running slot, anchors that all missed, a screen still for 11 min
        // on the watcher's own test clock. Nothing runs, nothing is pressed.
        private static void TestVigiaStopsSayWhy()
        {
            ResetFormState();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var s = new Settings { GuardWatch = true, GuardAction = 1, RecoverHotkey = new Hotkey(0, Keys.Pause) };   // Pause: rodar
            Assert(s.Save(), "settings não salvou: " + Settings.LastSaveError);
            try
            {
                using (var form = new MainForm())
                {
                    var handle = form.Handle;
                    var slot = FormField<Array>(form, "_slots").GetValue(0);
                    Func<string, object> get = delegate(string name) { return slot.GetType().GetField(name).GetValue(slot); };
                    Action<string, object> set = delegate(string name, object value) { slot.GetType().GetField(name).SetValue(slot, value); };
                    var macro = StepsMacro("Vigia teste", "desktop");
                    set("Macro", macro);
                    set("Running", true);
                    set("State", PlayerState.Running);
                    set("RunId", 7);
                    try
                    {
                        // Every point missed for three whole cycles.
                        var anchors = new StepAnchors(macro.Steps);
                        typeof(StepAnchors).GetField("_cycle", flags).SetValue(anchors, 10);
                        typeof(StepAnchors).GetField("_failStreak", flags).SetValue(anchors, StepAnchors.FailCyclesToAct);
                        set("Anchors", anchors);
                        InvokeForm(form, "AnchorTick", new Type[0]);
                        Equal("Os pontos sumiram", (string)get("StopReason"), "os pontos sumidos não pararam o macro (a sonda não provaria nada)");
                        StringContains((string)get("StopInfo"), "Não tentei a tecla Pause", "a parada \"Os pontos sumiram\" não disse por que não tentou a tecla");

                        // The screen still for 11 minutes, by the watcher's clock.
                        set("StopReason", "");
                        set("StopInfo", "");
                        set("Running", true);
                        long now = 0;
                        var freeze = (FreezeWatch)get("Freeze");
                        freeze.ClockTicks = delegate { return now; };
                        freeze.TickFrequency = 1000;
                        var shot = new byte[64];
                        for (int k = 0; k < shot.Length; k++) shot[k] = (byte)(20 + k);
                        // The second opinion (the game's window) sees the same still frame.
                        MainForm.PhotoForTests = delegate { return shot; };
                        var jobs = new List<int> { 0 };
                        var apply = typeof(MainForm).GetMethod("ApplyFreeze", flags);
                        apply.Invoke(form, new object[] { jobs, new[] { 7, 0 }, new[] { shot, null }, new bool[2] });
                        now = 11 * 60 * 1000;
                        apply.Invoke(form, new object[] { jobs, new[] { 7, 0 }, new[] { shot, null }, new bool[2] });
                        for (int k = 0; k < 40 && (string)get("StopReason") == ""; k++) PumpFor(25);
                        Equal("Tela parada", (string)get("StopReason"), "a tela parada por 11 min não parou o macro (a sonda não provaria nada)");
                        StringContains((string)get("StopInfo"), "Não tentei a tecla Pause", "a parada \"Tela parada\" não disse por que não tentou a tecla");
                    }
                    finally
                    {
                        MainForm.PhotoForTests = null;
                        set("Running", false);
                        set("State", PlayerState.Idle);
                        set("Anchors", null);
                    }
                }
            }
            finally { ResetFormState(); }
        }

        // Windows' "Mostrar animações" is read again when a setting changes:
        // turned off with the app open, the animations used to stay until a
        // restart. The real setting is the whole PC's, so "what Windows says"
        // is the test's; the change arrives the way Windows sends it, to this
        // process's own SystemEvents window.
        private static void TestMotionFollowsWindows()
        {
            var fixedField = typeof(Motion).GetField("_fixed", BindingFlags.Static | BindingFlags.NonPublic);
            object kept = fixedField.GetValue(null);
            bool says = true;
            Motion.WindowsForTests = delegate { return says; };
            try
            {
                fixedField.SetValue(null, null);   // follow Windows, as the app does
                Motion.Refresh();
                Assert(Motion.Enabled, "com o Windows animando, as animações ficaram desligadas (a sonda não provaria nada)");
                IntPtr events = SystemEventsWindow();
                Assert(events != IntPtr.Zero, "a janela do SystemEvents deste processo não foi encontrada");
                // Sent, as Windows sends it (a posted one is not taken); with a
                // time limit, since the handler may wait for this thread.
                IntPtr ignored;
                says = false;
                SendMessageTimeout(events, 0x001A /* WM_SETTINGCHANGE */, (IntPtr)0x1043 /* SPI_SETCLIENTAREAANIMATION */, IntPtr.Zero,
                                   0 /* SMTO_NORMAL */, 2000, out ignored);
                for (int i = 0; i < 40 && Motion.Enabled; i++) PumpFor(25);
                Assert(!Motion.Enabled, "as animações desligadas no Windows com o app aberto não foram percebidas");
                says = true;
                SendMessageTimeout(events, 0x001A, (IntPtr)0x1043, IntPtr.Zero, 0, 2000, out ignored);
                for (int i = 0; i < 40 && !Motion.Enabled; i++) PumpFor(25);
                Assert(Motion.Enabled, "as animações religadas no Windows não foram percebidas");
            }
            finally
            {
                Motion.WindowsForTests = null;
                fixedField.SetValue(null, kept);
                Motion.Refresh();
            }
        }

        private delegate bool EnumWindowsProc(IntPtr window, IntPtr data);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr data);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int size);
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessageTimeout(IntPtr window, int msg, IntPtr wParam, IntPtr lParam, int flags, int timeoutMs, out IntPtr result);

        private static IntPtr SystemEventsWindow()
        {
            uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            IntPtr found = IntPtr.Zero;
            EnumWindows(delegate(IntPtr w, IntPtr data)
            {
                uint pid;
                GetWindowThreadProcessId(w, out pid);
                if (pid != me) return true;
                var name = new StringBuilder(256);
                GetClassName(w, name, name.Capacity);
                if (!name.ToString().StartsWith(".NET-BroadcastEventWindow", StringComparison.Ordinal)) return true;
                found = w;
                return false;
            }, IntPtr.Zero);
            return found;
        }
    }
}
