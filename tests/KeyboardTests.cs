using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // The whole window by keyboard (3.1): the rail, the Trocar list, the slot
    // lines, the focus when the page changes, the arrows on the map, and the
    // window of an auto-clicker chosen with the record key. The keys are
    // posted and go through the message loop, as a real press does.
    internal static partial class RegressionTests
    {
        private static void Key(Control target, Keys k, bool held)
        {
            PostMessage(target.Handle, 0x0100 /* WM_KEYDOWN */, (IntPtr)(int)k, (IntPtr)(held ? 0x40000001 : 0x00000001));
            PumpFor(40);
        }

        // What Windows does at the first Tab: the focus rectangles show.
        private static void ShowFocusCues(Form f)
        {
            SendMessage(f.Handle, 0x0127 /* WM_CHANGEUISTATE */, (IntPtr)((1 /* UISF_HIDEFOCUS */ << 16) | 2 /* UIS_CLEAR */), IntPtr.Zero);
            PumpFor(20);
            Assert((SendMessage(f.Handle, 0x0129 /* WM_QUERYUISTATE */, IntPtr.Zero, IntPtr.Zero).ToInt64() & 1) == 0,
                "a preparação do teste não mostrou as dicas de foco do teclado");
        }

        [DllImport("user32.dll", EntryPoint = "GetFocus")]
        private static extern IntPtr FocusWindowNow();

        private static Control FocusedNow()
        {
            var h = FocusWindowNow();
            return h == IntPtr.Zero ? null : Control.FromChildHandle(h);
        }

        private static string FocusName()
        {
            var c = FocusedNow();
            return c == null ? "(nenhum controle)" : Describe(c);
        }

        private static Bitmap Shot(Control c)
        {
            var b = new Bitmap(Math.Max(1, c.Width), Math.Max(1, c.Height));
            c.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
            return b;
        }

        // Where two pictures of the same control differ (empty: nowhere).
        private static Rectangle DiffBox(Bitmap a, Bitmap b)
        {
            int l = int.MaxValue, t = int.MaxValue, r = -1, bottom = -1;
            int w = Math.Min(a.Width, b.Width), h = Math.Min(a.Height, b.Height);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (a.GetPixel(x, y).ToArgb() != b.GetPixel(x, y).ToArgb())
                    {
                        if (x < l) l = x;
                        if (y < t) t = y;
                        if (x > r) r = x;
                        if (y > bottom) bottom = y;
                    }
            return r < 0 ? Rectangle.Empty : Rectangle.FromLTRB(l, t, r + 1, bottom + 1);
        }

        // A plain window of this test, off every screen and see-through: it
        // takes the focus away from the app's window, as another program would.
        private static QuietForm Elsewhere()
        {
            var f = new QuietForm
            {
                FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(-3000, -3000, 120, 80), Opacity = 0, Text = "outra janela de teste"
            };
            f.Controls.Add(new Button { Text = "ok", Location = new Point(10, 10) });
            return f;
        }

        // The rail is reached with Tab. The focus alone never opens it over the
        // content (the window gives the focus back to it on start and after a
        // dialog); the first arrow does. ↑/↓ walk the items and the foot,
        // skipping the separators; Enter or Space opens, once per press; the
        // focus leaving closes what the arrows opened. The cursor shows as a
        // ring only while the rail has the focus.
        private static void TestRailByKeyboard()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            string pc = MacroLibrary.Save(StepsMacro("Trilho teclado", "desktop"), "trilho-teclado");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, pc);   // Trocar is not on the first page
                    var rail = FormField<RailBar>(form, "rail");
                    var play = FormField<Control>(form, "btnSwap");
                    var settings = FormField<Settings>(form, "_settings");
                    bool inside = false;
                    rail.PointerInside = delegate { return inside; };
                    Equal("hover", rail.Mode, "o trilho não começou abrindo por cima (o teste supõe esse modo)");
                    var entries = rail.Entries;
                    Func<string, int> at = delegate(string key)
                    {
                        for (int i = 0; i < entries.Count; i++) if (!entries[i].Separator && entries[i].Key == key) return i;
                        throw new Exception("o trilho não tem " + key);
                    };
                    Func<string> page = delegate { return FormField<string>(form, "_page"); };

                    // The focus starts elsewhere: the window gives it to the first
                    // control when it opens, and the rail is the first.
                    play.Focus();
                    PumpFor(30);
                    Assert(play.Focused, "Trocar não pegou o foco (a sonda abaixo não provaria nada): " + FocusName());
                    ShowFocusCues(form);
                    Assert(rail.TabStop, "o trilho não é alcançado pelo Tab");
                    rail.Focus();
                    PumpFor(30);
                    Assert(rail.Focused, "o trilho não pegou o foco (a sonda abaixo não provaria nada): " + FocusName());
                    Assert(!rail.IsOpen, "o foco sozinho abriu o trilho por cima do conteúdo");
                    Equal(at("controle"), rail.KeyboardCursor, "o teclado não começou na página aberta");

                    // The ring: there with the focus, gone without it, only on the cursor's item.
                    var withFocus = Shot(rail);
                    play.Focus();
                    PumpFor(30);
                    var without = Shot(rail);
                    var ring = DiffBox(withFocus, without);
                    Assert(!ring.IsEmpty, "com o foco, o trilho não mostrou onde o teclado está");
                    var rects = (Rectangle[])typeof(RailBar).GetMethod("EntryRects", Hidden).Invoke(rail, null);
                    var item = rects[at("controle")];
                    item.Inflate(3, 3);
                    Assert(item.Contains(ring), "o anel do teclado saiu do item do cursor: " + ring + " fora de " + item);

                    rail.Focus();
                    PumpFor(30);
                    Key(rail, Keys.Down, false);
                    Assert(rail.IsOpen, "a seta não abriu o trilho para mostrar os nomes");
                    Equal(at("biblioteca"), rail.KeyboardCursor, "↓ não foi para Biblioteca");
                    Key(rail, Keys.Down, false);
                    Key(rail, Keys.Down, false);
                    Equal(at("teclas"), rail.KeyboardCursor, "↓ parou no separador em vez de ir para Teclas");
                    Key(rail, Keys.End, false);
                    Equal(-2, rail.KeyboardCursor, "End não foi para o botão do pé");
                    Key(rail, Keys.Up, false);
                    Equal(at("ajuda"), rail.KeyboardCursor, "↑ a partir do pé não voltou para Ajuda");

                    Key(rail, Keys.Enter, true);   // the repeat of an Enter held down
                    Equal("controle", page(), "a repetição de um Enter segurado abriu a página");
                    Key(rail, Keys.Enter, false);
                    Equal("ajuda", page(), "Enter não abriu a página do cursor");
                    Assert(!rail.IsOpen, "o trilho continuou aberto por cima da página escolhida");
                    Assert(rail.Focused, "abrir a página pelo trilho tirou o foco dele: " + FocusName());
                    Key(rail, Keys.Home, false);
                    Equal(at("controle"), rail.KeyboardCursor, "Home não foi para o primeiro item");
                    Key(rail, Keys.Space, false);
                    Equal("controle", page(), "Espaço não abriu a página do cursor");

                    // The focus leaving closes what the arrows opened.
                    Key(rail, Keys.Down, false);
                    Assert(rail.IsOpen, "a seta não abriu o trilho de novo (a sonda abaixo não provaria nada)");
                    play.Focus();
                    PumpFor(30);
                    Assert(!rail.IsOpen, "o foco saiu e o trilho continuou aberto por cima");

                    // The foot: Enter pins the rail, Enter again lets it go.
                    rail.Focus();
                    PumpFor(30);
                    Key(rail, Keys.End, false);
                    Key(rail, Keys.Enter, false);
                    Equal("pinned", settings.RailMode, "Enter no pé não fixou o trilho");
                    Key(rail, Keys.Enter, false);
                    Equal("hover", settings.RailMode, "Enter no pé não soltou o trilho");
                    form.Hide();
                }
            }
            finally
            {
                if (File.Exists(pc)) File.Delete(pc);
                ResetFormState();
            }
        }

        // Trocar opens the list with the keyboard in it. ↓/↑, Home/End and
        // PgDn/PgUp walk the rows that can go in the slot (the greyed ones
        // are skipped) and then the footer, the list scrolling to keep the
        // cursor in sight; Enter or Space chooses, once per press; the focus
        // goes back to Trocar. Tab closes the list; another window taking the
        // focus leaves it as it was.
        private static void TestPickerByKeyboard()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            var made = new List<string>();
            for (int i = 0; i < 7; i++) made.Add(MacroLibrary.Save(StepsMacro("Teclado " + i, "desktop"), "teclado-" + i));
            var emptyOne = StepsMacro("Teclado vazio", "desktop");
            emptyOne.Steps.Clear();
            made.Add(MacroLibrary.Save(emptyOne, "teclado-vazio"));
            var one = new[] { typeof(string) };
            try
            {
                using (var form = new MainForm())
                using (var other = Elsewhere())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    FormField<Settings>(form, "_settings").Target = "desktop";
                    InvokeForm(form, "LoadIntoSelected", one, made[0]);
                    Equal(made[0], SelectedPath(form), "o macro não entrou na vaga");
                    var picker = FormField<MacroPicker>(form, "picker");
                    var swap = FormField<Control>(form, "btnSwap");
                    ShowFocusCues(form);

                    swap.Focus();
                    PumpFor(30);
                    Key(swap, Keys.Enter, false);
                    Assert(picker.Visible, "Enter em Trocar não abriu a lista");
                    Assert(picker.Focused, "a lista abriu sem o teclado nela: " + FocusName());
                    Equal("", picker.KeyboardItem, "a lista abriu com um item já escolhido pelo teclado");

                    // What the keyboard should visit: the usable rows in order, then the footer.
                    var rows = (IList)typeof(MacroPicker).GetField("_rows", Hidden).GetValue(picker);
                    var expected = new List<string>();
                    int greyed = 0;
                    foreach (var r in rows)
                    {
                        bool enabled = (bool)r.GetType().GetField("Enabled").GetValue(r);
                        if (enabled) expected.Add(((LibraryEntry)r.GetType().GetField("Entry").GetValue(r)).Name);
                        else greyed++;
                    }
                    Assert(greyed > 0, "nenhuma linha acinzentada na lista (a sonda de pular não provaria nada)");
                    Assert(expected.Count > MacroPicker.MaxRows, "poucas linhas para a lista rolar (" + expected.Count + ")");
                    expected.Add("novo");
                    expected.Add("biblioteca");

                    var before = Shot(picker);
                    var walked = new List<string>();
                    for (int i = 0; i < expected.Count + 2; i++)
                    {
                        Key(picker, Keys.Down, false);
                        if (walked.Count == 0 || walked[walked.Count - 1] != picker.KeyboardItem) walked.Add(picker.KeyboardItem);
                        int cur = picker.KeyboardCursor;
                        if (cur >= 0)
                            Assert(cur >= picker.FirstVisibleRow && cur < picker.FirstVisibleRow + MacroPicker.MaxRows,
                                "o cursor do teclado ficou fora da parte visível da lista (linha " + cur + ", primeira visível " + picker.FirstVisibleRow + ")");
                        if (i == 0)
                        {
                            // The ring on the first row, nowhere else.
                            var ring = DiffBox(before, Shot(picker));
                            int head = (int)typeof(MacroPicker).GetProperty("HeaderHeight", Hidden).GetValue(picker, null);
                            int rowH = (int)typeof(MacroPicker).GetProperty("RowHeight", Hidden).GetValue(picker, null);
                            Assert(!ring.IsEmpty, "a lista não mostrou onde o teclado está");
                            Assert(ring.Top >= head - 2 && ring.Bottom <= head + rowH + 2,
                                "o anel do teclado saiu da primeira linha: " + ring + " (linha de " + head + " a " + (head + rowH) + ")");
                        }
                    }
                    Equal(string.Join(" | ", expected.ToArray()), string.Join(" | ", walked.ToArray()),
                        "↓ não percorreu as linhas usáveis e o rodapé, em ordem");
                    Key(picker, Keys.Home, false);
                    Equal(expected[0], picker.KeyboardItem, "Home não voltou para a primeira linha");
                    Equal(0, picker.FirstVisibleRow, "Home não rolou a lista de volta ao começo");
                    Key(picker, Keys.PageDown, false);
                    Equal(expected[MacroPicker.MaxRows], picker.KeyboardItem, "PgDn não desceu uma página de linhas");
                    Key(picker, Keys.PageUp, false);
                    Equal(expected[0], picker.KeyboardItem, "PgUp não subiu uma página de linhas");
                    Key(picker, Keys.End, false);
                    Equal("biblioteca", picker.KeyboardItem, "End não foi para o fim do rodapé");
                    Key(picker, Keys.Up, false);
                    Equal("novo", picker.KeyboardItem, "↑ não voltou para Novo macro");

                    // Enter chooses, once per press, and the focus goes back to Trocar.
                    Key(picker, Keys.Home, false);
                    Key(picker, Keys.Down, false);
                    string wanted = picker.KeyboardItem;
                    Key(picker, Keys.Enter, true);
                    Assert(picker.Visible && SelectedPath(form) == made[0], "a repetição de um Enter segurado escolheu um macro");
                    Key(picker, Keys.Enter, false);
                    Assert(!picker.Visible, "Enter não fechou a lista");
                    Equal(wanted, Macro.Load(SelectedPath(form)).Name, "Enter não pôs na vaga o macro do cursor");
                    Assert(swap.Focused, "fechada a lista, o foco não voltou para Trocar: " + FocusName());

                    // Tab closes the list; another window taking the focus leaves it open.
                    Key(swap, Keys.Space, false);
                    Assert(picker.Visible && picker.Focused, "Espaço em Trocar não abriu a lista com o teclado nela");
                    Key(picker, Keys.Tab, false);
                    PumpFor(40);
                    Assert(!picker.Visible, "o Tab levou o foco para outro controle e a lista continuou aberta");
                    swap.Focus();
                    PumpFor(20);
                    Key(swap, Keys.Enter, false);
                    Assert(picker.Visible && picker.Focused, "a lista não abriu de novo (a sonda abaixo não provaria nada)");
                    other.Show();
                    other.Controls[0].Focus();
                    PumpFor(60);
                    Assert(!form.ContainsFocus, "a outra janela não pegou o foco (a sonda abaixo não provaria nada)");
                    Assert(picker.Visible, "trocar de janela fechou a lista (antes ela ficava aberta)");

                    // A key pressed in the game closes the list behind the other
                    // window: that one keeps the focus, and back in the window
                    // the keyboard is on Trocar (it was on the hidden list: nowhere).
                    picker.Close();
                    PumpFor(40);
                    Assert(other.ContainsFocus && !form.ContainsFocus, "a lista fechada por trás tirou o foco da outra janela: " + FocusName());
                    form.Activate();
                    PumpFor(60);
                    Assert(swap.Focused, "de volta à janela, o teclado não estava em Trocar: " + FocusName());
                    other.Hide();

                    // Enter on the library opens the page with the keyboard in it.
                    swap.Focus();
                    PumpFor(20);
                    Key(swap, Keys.Enter, false);
                    Key(picker, Keys.End, false);
                    Key(picker, Keys.Enter, false);
                    Equal("biblioteca", FormField<string>(form, "_page"), "Enter em Biblioteca não abriu a página");
                    Assert(((Control)PageOf(form, "biblioteca")).ContainsFocus, "a Biblioteca abriu sem o teclado nela: " + FocusName());
                    GoTo(form, "controle");
                    form.Hide();
                }
            }
            finally
            {
                foreach (var p in made) if (File.Exists(p)) File.Delete(p);
                ResetFormState();
            }
        }

        // The slot lines are reached with Tab: Enter or Space does what a
        // click does (an empty slot opens the list), once per press, and the
        // line shows a ring while it has the focus.
        private static void TestSlotRowsByKeyboard()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            string pc = MacroLibrary.Save(StepsMacro("Vaga teclado", "desktop"), "vaga-teclado");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    FormField<Settings>(form, "_settings").Target = "desktop";
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, pc);
                    InvokeForm(form, "AddSecondSlot", new Type[0]);
                    PumpFor(60);
                    var row0 = FormField<SlotRow>(form, "slotRow0");
                    var row1 = FormField<SlotRow>(form, "slotRow1");
                    var picker = FormField<MacroPicker>(form, "picker");
                    Assert(row0.Visible && row1.Visible, "os dois lados não estão na tela");
                    Assert(row0.TabStop && row1.TabStop, "as linhas dos lados não são alcançadas pelo Tab");
                    picker.Close();

                    row0.Focus();
                    PumpFor(30);
                    // The first focus can initialize Windows' UI state again.
                    // Prepare the cues after that focus, as a real Tab does;
                    // the old TopMost setter happened to activate the window
                    // before this test, hiding the ordering dependency.
                    ShowFocusCues(form);
                    Assert(row0.Focused, "a linha da 1ª vaga não pegou o foco: " + FocusName());
                    int clicks = 0;
                    EventHandler count = delegate { clicks++; };
                    row0.Click += count;
                    Key(row0, Keys.Enter, false);
                    Key(row0, Keys.Enter, true);
                    Key(row0, Keys.Space, true);
                    row0.Click -= count;
                    Equal(1, clicks, "Enter segurado na linha da vaga agiu mais de uma vez");
                    Equal(0, FormField<int>(form, "_sel"), "Enter na linha da 1ª vaga não a escolheu");

                    // The ring: the same line, chosen in both pictures, with and
                    // without the focus (the choice changes its look too).
                    Assert(row0.Focused && (bool)typeof(Control).GetProperty("ShowFocusCues", Hidden).GetValue(row0, null),
                        "a sonda do anel começou sem o foco e as dicas de teclado na linha da vaga");
                    var withFocus = Shot(row0);
                    row1.Focus();
                    PumpFor(30);
                    var without = Shot(row0);
                    Equal(0, FormField<int>(form, "_sel"), "a 1ª vaga deixou de ser a escolhida (a sonda do anel não provaria nada)");
                    var ring = DiffBox(withFocus, without);
                    Assert(!ring.IsEmpty, "com o foco, a linha da vaga não mostrou o anel");
                    int edge = (int)Math.Round(4 * row0.DeviceDpi / 96.0);
                    Assert(ring.Left <= edge && ring.Top <= edge && ring.Right >= row0.Width - edge && ring.Bottom >= row0.Height - edge,
                        "a diferença não é o anel em volta da linha: " + ring);
                    Key(row1, Keys.Space, false);
                    Equal(1, FormField<int>(form, "_sel"), "Espaço na linha da 2ª vaga não a escolheu");
                    Assert(picker.Visible && picker.Focused, "a 2ª vaga, vazia, não abriu a lista com o teclado nela");
                    picker.Close();
                    form.Hide();
                }
            }
            finally
            {
                if (File.Exists(pc)) File.Delete(pc);
                ResetFormState();
            }
        }

        // The page changing under the keyboard: the focus goes to the first
        // control of what is on screen now (it went to whatever came next in
        // line, often the rail). From the rail it stays on the rail; with
        // another window in front it stays where it is.
        private static void TestFocusFollowsThePage()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            string pc = MacroLibrary.Save(StepsMacro("Foco teclado", "desktop"), "foco-teclado");
            try
            {
                using (var form = new MainForm())
                using (var other = Elsewhere())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, pc);   // Trocar is not on the first page
                    var play = FormField<Control>(form, "btnSwap");
                    var pnlMain = FormField<Control>(form, "pnlMain");
                    var rail = FormField<RailBar>(form, "rail");

                    play.Focus();
                    PumpFor(20);
                    Assert(play.Focused, "Trocar não pegou o foco (a sonda abaixo não provaria nada)");
                    GoTo(form, "teclas");
                    PumpFor(40);
                    Assert(((Control)PageOf(form, "teclas")).ContainsFocus, "a página abriu e o foco ficou fora dela: " + FocusName());

                    GoTo(form, "controle");
                    PumpFor(40);
                    Assert(pnlMain.ContainsFocus, "de volta ao Controle, o foco ficou fora dele: " + FocusName());

                    rail.Focus();
                    PumpFor(20);
                    GoTo(form, "janela");
                    PumpFor(40);
                    Assert(rail.Focused, "aberta pelo trilho, a página tirou o foco dele: " + FocusName());
                    GoTo(form, "controle");
                    PumpFor(40);
                    Assert(rail.Focused, "de volta pelo trilho, o foco saiu dele: " + FocusName());

                    // The keyboard was on a button of the core when another
                    // window took it: the window still remembers that button.
                    play.Focus();
                    PumpFor(20);
                    Assert(play.Focused, "Trocar não pegou o foco de novo (a sonda abaixo não provaria nada)");
                    other.Show();
                    other.Controls[0].Focus();
                    PumpFor(40);
                    Assert(other.ContainsFocus, "a outra janela não pegou o foco (a sonda abaixo não provaria nada)");
                    Assert(pnlMain.Contains(form.ActiveControl), "a janela não lembra o botão do Controle (a sonda abaixo não provaria nada)");
                    GoTo(form, "teclas");
                    PumpFor(40);
                    Assert(other.ContainsFocus && !form.ContainsFocus, "a página pegou o foco com outra janela na frente: " + FocusName());
                    // Back in the window, the keyboard is on the page now on
                    // screen (it was on the hidden button: nowhere).
                    form.Activate();
                    PumpFor(60);
                    Assert(((Control)PageOf(form, "teclas")).ContainsFocus, "de volta à janela, o teclado não estava na página aberta com ela atrás: " + FocusName());

                    // A key pressed in the game on a page takes the window back to
                    // Controle behind the game: back, the keyboard is on Controle.
                    other.Controls[0].Focus();
                    PumpFor(40);
                    Assert(other.ContainsFocus, "a outra janela não pegou o foco de novo (a sonda abaixo não provaria nada)");
                    GoTo(form, "controle");
                    PumpFor(40);
                    Assert(other.ContainsFocus && !form.ContainsFocus, "voltar ao Controle por trás tirou o foco da outra janela: " + FocusName());
                    form.Activate();
                    PumpFor(60);
                    Assert(pnlMain.ContainsFocus, "de volta à janela, o teclado não estava no Controle: " + FocusName());
                    other.Hide();
                    form.Hide();
                }
            }
            finally
            {
                if (File.Exists(pc)) File.Delete(pc);
                ResetFormState();
            }
        }

        // Nothing takes the keyboard away with it when it goes (3.1). A part
        // hidden under the keyboard handed it to the next control in line;
        // with nothing visible next in line (the strip, the map's palette) it
        // stayed on the hidden control; with the window behind another, it
        // came back to nothing. The number box: Enter keeps the number, Esc
        // throws it away (it was kept: the box, hidden under the keyboard,
        // lost it and committed), the keyboard staying on the box either way.
        private static void TestNothingHidesTheKeyboard()
        {
            ResetFormState();
            var edit = typeof(Stepper).GetField("_edit", Hidden);
            Func<string> where = delegate
            {
                var c = FocusedNow();
                return c == null ? "(nenhum controle)" : Describe(c) + (c.Visible ? "" : " (escondido)");
            };

            // The number box, in a window of the test.
            using (var host = new QuietForm
            {
                Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Location = new Point(-3000, -3000), ClientSize = new Size(400, 200), Text = "números de teste"
            })
            using (var other = Elsewhere())
            {
                var before = new IconButton { Caption = "Antes", Location = new Point(10, 10), Size = new Size(100, 30) };
                var stepper = new Stepper { Location = new Point(10, 60), Maximum = 1000 };
                var after = new IconButton { Caption = "Depois", Location = new Point(10, 110), Size = new Size(100, 30) };
                host.Controls.AddRange(new Control[] { before, stepper, after });
                host.Show();
                PumpFor(60);
                stepper.Value = 5;
                Func<string, TextBox> typing = delegate(string text)
                {
                    stepper.Focus();
                    PumpFor(20);
                    Key(stepper, Keys.Enter, false);
                    Assert(stepper.Editing, "Enter não abriu a digitação do número (a sonda abaixo não provaria nada)");
                    var box = (TextBox)edit.GetValue(stepper);
                    box.Text = text;
                    return box;
                };

                Key(typing("42"), Keys.Enter, false);
                Equal(42, stepper.Value, "Enter não ficou com o número digitado");
                Assert(!stepper.Editing, "Enter não fechou a digitação");
                Assert(stepper.Focused, "Enter no número levou o teclado para outro controle: " + where());

                Key(typing("77"), Keys.Escape, false);
                Equal(42, stepper.Value, "Esc ficou com o número que devia descartar");
                Assert(!stepper.Editing, "Esc não fechou a digitação");
                Assert(stepper.Focused, "Esc no número levou o teclado para outro controle: " + where());

                // Another window in the middle of the typing: the number is
                // kept, and back in the window the keyboard is on the box.
                typing("88");
                other.Show();
                other.Controls[0].Focus();
                PumpFor(60);
                Assert(other.ContainsFocus, "a outra janela não pegou o foco (a sonda abaixo não provaria nada)");
                Equal(88, stepper.Value, "trocar de janela no meio da digitação perdeu o número");
                host.Activate();
                PumpFor(60);
                Assert(stepper.Focused, "de volta à janela, o teclado não estava no número: " + where());

                // A click on another control in the middle of the typing: the
                // number is kept and the keyboard stays where the click put it.
                typing("99");
                after.Focus();   // what the click on it does
                PumpFor(60);
                Equal(99, stepper.Value, "sair da digitação para outro controle perdeu o número");
                Assert(after.Focused, "a digitação que terminou puxou o teclado de volta do controle clicado: " + where());
                other.Hide();
                host.Hide();
            }

            // The strip: the keyboard goes into it, and back to where it was.
            MacroLibrary.Ensure();
            string pc = MacroLibrary.Save(StepsMacro("Faixa teclado", "desktop"), "faixa-teclado");
            using (var form = new MainForm())
            using (var other = Elsewhere())
            {
                form.Opacity = 0;
                form.Show();
                PumpFor(150);
                InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, pc);   // Trocar is not on the first page
                var swap = FormField<Control>(form, "btnSwap");
                var strip = FormField<Control>(form, "pnlCompact");
                var none = new Type[0];
                var settings = FormField<Settings>(form, "_settings");
                settings.CompactOpacity = 0;   // the strip, and the window growing back, stay out of sight
                settings.Opacity = 0;
                try
                {
                    swap.Focus();
                    PumpFor(20);
                    Assert(swap.Focused, "Trocar não pegou o foco (a sonda abaixo não provaria nada)");
                    InvokeForm(form, "EnterCompact", none);
                    PumpFor(60);
                    var now = FocusedNow();
                    Assert(now != null && now.Visible && strip.Contains(now), "na faixa, o teclado ficou fora dela: " + where());
                    InvokeForm(form, "ExitCompact", none);
                    PumpFor(60);
                    Assert(swap.Focused, "de volta da faixa, o teclado não voltou para onde estava: " + where());

                    // The strip made behind another window (a run started by
                    // its key in the game): back in the window, the keyboard is on it.
                    other.Show();
                    other.Controls[0].Focus();
                    PumpFor(60);
                    Assert(other.ContainsFocus, "a outra janela não pegou o foco (a sonda abaixo não provaria nada)");
                    InvokeForm(form, "EnterCompact", none);
                    PumpFor(60);
                    Assert(other.ContainsFocus, "a faixa feita por trás tirou o foco da outra janela: " + where());
                    form.Activate();
                    PumpFor(60);
                    now = FocusedNow();
                    Assert(now != null && now.Visible && strip.Contains(now), "de volta à janela na faixa, o teclado não estava nela: " + where());
                }
                finally
                {
                    if (FormField<bool>(form, "_compact")) InvokeForm(form, "ExitCompact", none);
                    other.Hide();
                    form.Opacity = 0;
                    form.Hide();
                    if (File.Exists(pc)) File.Delete(pc);
                }
            }

            // The map: the keyboard goes to its palette, and back to the button that opened it.
            var macro = new Macro { Target = "desktop", Resolution = "800x600", AppProcess = "jogo.exe", AppName = "Jogo" };
            macro.Steps.Add(new Step { X = -3850, Y = -3850, X2 = -3850, Y2 = -3850, DelayAfterMs = 500 });
            var game = new Rectangle(-4000, -4000, 800, 600);
            using (var main = new QuietForm { Opacity = 0, ShowInTaskbar = false, Text = "janela principal de teste" })
            using (var overlay = new OverlayForm())
            {
                main.Show();
                using (var editor = NewEditor(macro, overlay, delegate { return RenderSurface.Desktop(game); }))
                {
                    Func<string, object> field = delegate(string name) { return typeof(EditorForm).GetField(name, Hidden).GetValue(editor); };
                    editor.Show(main);
                    PumpFor(150);
                    var showAll = (Control)field("btnShowAll");
                    var back = (Control)field("btnVisualBack");
                    showAll.Focus();
                    PumpFor(20);
                    Assert(showAll.Focused, "Editar na tela não pegou o foco (a sonda abaixo não provaria nada): " + where());
                    Key(showAll, Keys.Enter, false);
                    PumpFor(100);
                    Assert((bool)field("_visualMode"), "Enter em Editar na tela não abriu o mapa");
                    // A control of the palette, not the window itself (the focus on
                    // the form is the keyboard nowhere: it stayed there, the
                    // button that had it hidden).
                    var now = FocusedNow();
                    Assert(now != null && now != editor && now.Visible && now.FindForm() == editor, "aberto o mapa, o teclado ficou fora da paleta: " + where());
                    back.Focus();
                    PumpFor(20);
                    Key(back, Keys.Enter, false);
                    PumpFor(100);
                    Assert(!(bool)field("_visualMode"), "Enter em Voltar não fechou o mapa");
                    Assert(showAll.Focused, "de volta do mapa, o teclado não voltou para Editar na tela: " + where());
                    CloseDiscarding(editor);
                }
                main.Hide();
            }
            ResetFormState();
        }

        // On the map the arrows move the selected point 1 pixel a press
        // (Shift: 10), in the surface's pixels (the screen's; Android's on the
        // emulator), clamped to its edge. A run of presses on one point is one
        // Desfazer; the check that the game did not move runs as for a drag.
        private static void TestMapArrows()
        {
            ResetFormState();
            var cmdKey = typeof(EditorForm).GetMethod("ProcessCmdKey", Hidden, null, new[] { typeof(Message).MakeByRefType(), typeof(Keys) }, null);
            Assert(cmdKey != null, "ProcessCmdKey do editor não encontrado");

            // The screen: the game area sits off every monitor.
            var macro = new Macro { Target = "desktop", Resolution = "800x600", AppProcess = "jogo.exe", AppName = "Jogo" };
            macro.Steps.Add(new Step { X = -3850, Y = -3850, X2 = -3850, Y2 = -3850, DelayAfterMs = 500 });
            macro.Steps.Add(new Step { X = -3700, Y = -3800, X2 = -3700, Y2 = -3800, DelayAfterMs = 500 });
            var game = new Rectangle(-4000, -4000, 800, 600);
            Func<RenderSurface> locate = delegate { return RenderSurface.Desktop(game); };
            using (var main = new QuietForm { Opacity = 0, ShowInTaskbar = false, Text = "janela principal de teste" })
            using (var overlay = new OverlayForm())
            {
                main.Show();
                using (var editor = NewEditor(macro, overlay, locate))
                {
                    Func<string, object> field = delegate(string name) { return typeof(EditorForm).GetField(name, Hidden).GetValue(editor); };
                    editor.Show(main);
                    PumpFor(150);
                    ClickControl((Control)field("btnShowAll"));
                    PumpFor(100);
                    Assert((bool)field("_visualMode"), "o modo na tela não abriu");
                    var list = (StepList)field("list");
                    var undo = (ICollection)field("_undo");
                    var hint = (TextLabel)field("lblVisualHint");
                    Func<Control> target = delegate { return editor.ActiveControl ?? (Control)editor; };
                    Action<Keys> shifted = delegate(Keys k)
                    {
                        var msg = Message.Create(editor.Handle, 0x0100, (IntPtr)(int)k, (IntPtr)1);
                        Assert((bool)cmdKey.Invoke(editor, new object[] { msg, Keys.Shift | k }), "Shift + seta não foi tratado no mapa");
                        PumpFor(20);
                    };

                    list.SelectedIndex = 0;
                    PumpFor(20);
                    int undoBefore = undo.Count;
                    Key(target(), Keys.Right, false);
                    Equal(-3849, macro.Steps[0].X, "→ não moveu o ponto 1 pixel");
                    Equal(-3849, macro.Steps[0].X2, "→ moveu o clique sem levar o fim do clique junto");
                    Key(target(), Keys.Right, false);
                    Key(target(), Keys.Right, true);   // held: the repeats move too
                    Equal(-3847, macro.Steps[0].X, "as setas seguidas não andaram um pixel cada");
                    Equal(undoBefore + 1, undo.Count, "uma sequência de setas no mesmo ponto virou mais de um Desfazer");
                    StringContains(hint.Text, "Passo 1 em (-3847, -3850)", "a paleta não disse onde o ponto está");
                    shifted(Keys.Down);
                    Equal(-3840, macro.Steps[0].Y, "Shift + ↓ não moveu 10 pixels");
                    Equal(undoBefore + 1, undo.Count, "Shift + seta na mesma sequência virou outro Desfazer");
                    Assert(editor.Visible && (bool)field("_visualMode"), "a seta saiu do mapa");
                    typeof(EditorForm).GetMethod("UndoLast", Hidden).Invoke(editor, null);
                    PumpFor(20);
                    Equal(-3850, macro.Steps[0].X, "um Desfazer não voltou a sequência inteira de setas (X)");
                    Equal(-3850, macro.Steps[0].Y, "um Desfazer não voltou a sequência inteira de setas (Y)");

                    // The edge of the game stops it, and adds no Desfazer.
                    macro.Steps[0].X = game.Right - 1;
                    macro.Steps[0].X2 = game.Right - 1;
                    undoBefore = undo.Count;
                    Key(target(), Keys.Right, false);
                    Equal(game.Right - 1, macro.Steps[0].X, "a seta levou o ponto para fora do jogo");
                    Equal(undoBefore, undo.Count, "uma seta que não moveu nada virou um Desfazer");

                    // The step the palette names moves, even with the map's marker out of step.
                    list.SelectedIndex = 1;
                    PumpFor(20);
                    int x0 = macro.Steps[0].X;
                    Key(target(), Keys.Left, false);
                    Equal(-3701, macro.Steps[1].X, "a seta não moveu o passo que a paleta mostra");
                    Equal(x0, macro.Steps[0].X, "a seta moveu outro passo");
                    Equal(1, overlay.SelectedStep, "o mapa não destacou o passo movido");

                    // The game window moved: refused as a drop, the point back, the map closed.
                    game = new Rectangle(-4100, -4000, 800, 600);
                    Key(target(), Keys.Left, false);
                    PumpFor(60);
                    Equal(-3701, macro.Steps[1].X, "com a janela do jogo mudada, a seta moveu o ponto");
                    Assert(!(bool)field("_visualMode"), "com a janela do jogo mudada, o mapa continuou aberto");
                    CloseDiscarding(editor);
                }
                main.Hide();
            }

            // The emulator: Android pixels, up to the last one of the picture.
            using (var me = Process.GetCurrentProcess())
            using (var host = new QuietForm
            {
                FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(-3000, -3000, 360, 640), Opacity = 0, Text = "BlueStacks de teste"
            })
            using (var main = new QuietForm { Opacity = 0, ShowInTaskbar = false, Text = "janela principal de teste" })
            using (var overlay = new OverlayForm())
            {
                host.Show();
                main.Show();
                PumpFor(50);
                Native.RECT r;
                Assert(Native.GetWindowRect(host.Handle, out r), "sem o retângulo da janela de teste");
                int w = r.Right - r.Left, h = r.Bottom - r.Top;
                double scale = Math.Min(w / 720.0, h / 1280.0);
                var surface = new RenderSurface
                {
                    Pid = me.Id, MainHwnd = host.Handle, SurfaceHwnd = host.Handle, AndroidW = 720, AndroidH = 1280,
                    Scale = scale, Left = r.Left + (w - 720 * scale) / 2.0, Top = r.Top + (h - 1280 * scale) / 2.0
                };
                var emu = new Macro { Target = "emulator", Resolution = "720x1280" };
                emu.Steps.Add(new Step { X = 100, Y = 100, X2 = 100, Y2 = 100, DelayAfterMs = 500 });
                emu.Steps.Add(new Step { X = 719, Y = 1279, X2 = 719, Y2 = 1279, DelayAfterMs = 500 });
                using (var editor = NewEditor(emu, overlay, delegate { return surface; }))
                {
                    Func<string, object> field = delegate(string name) { return typeof(EditorForm).GetField(name, Hidden).GetValue(editor); };
                    editor.Show(main);
                    PumpFor(150);
                    ClickControl((Control)field("btnShowAll"));
                    PumpFor(100);
                    Assert((bool)field("_visualMode"), "o modo na tela não abriu no emulador");
                    var list = (StepList)field("list");
                    Func<Control> target = delegate { return editor.ActiveControl ?? (Control)editor; };
                    list.SelectedIndex = 1;
                    PumpFor(20);
                    Key(target(), Keys.Right, false);
                    Key(target(), Keys.Down, false);
                    Equal(719, emu.Steps[1].X, "a seta passou do último pixel do Android (X)");
                    Equal(1279, emu.Steps[1].Y, "a seta passou do último pixel do Android (Y)");
                    list.SelectedIndex = 0;
                    PumpFor(20);
                    var msg = Message.Create(editor.Handle, 0x0100, (IntPtr)(int)Keys.Right, (IntPtr)1);
                    cmdKey.Invoke(editor, new object[] { msg, Keys.Shift | Keys.Right });
                    PumpFor(20);
                    Equal(110, emu.Steps[0].X, "Shift + → não moveu 10 pixels do Android");
                    Assert((bool)field("_visualMode"), "a seta no emulador fechou o mapa");
                    CloseDiscarding(editor);
                }
                main.Hide();
                host.Hide();
            }
        }

        // Choosing an auto-clicker's window: the record key pressed with a
        // program in front takes that program (the keyboard's way to choose);
        // with this app in front it still only cancels. The program in front
        // is a Bloco de notas started hidden for the test.
        private static void TestPickWindowByKey()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            var none = new Type[0];
            Process notepad = null;
            IntPtr pad = IntPtr.Zero;
            string autoPath = null;
            try
            {
                notepad = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "notepad.exe"))
                                        { WindowStyle = ProcessWindowStyle.Hidden, UseShellExecute = true });
                var until = DateTime.UtcNow.AddSeconds(8);
                while (pad == IntPtr.Zero && DateTime.UtcNow < until)
                {
                    PumpFor(50);
                    int pid = notepad.Id;
                    Native.EnumWindows(delegate(IntPtr hw, IntPtr l)
                    {
                        if (Native.ProcessIdOfWindow(hw) != (uint)pid) return true;
                        var cls = new StringBuilder(64);
                        Native.GetClassName(hw, cls, cls.Capacity);
                        if (cls.ToString() != "Notepad") return true;
                        pad = hw;
                        return false;
                    }, IntPtr.Zero);
                }
                Assert(pad != IntPtr.Zero, "a janela do Bloco de notas de teste não apareceu");

                // The recorder: the window in front counts only while it records,
                // and never one of this app's own.
                using (var rec = new Recorder())
                using (var mine = Elsewhere())
                {
                    mine.Show();
                    Recorder.ForegroundForTests = delegate { return pad; };
                    Assert(!rec.TakeForeground(), "sem gravar, a janela da frente foi contada");
                    Assert(rec.StartDesktop(), "o gravador não ligou");
                    Recorder.ForegroundForTests = delegate { return mine.Handle; };
                    Assert(!rec.TakeForeground(), "uma janela do próprio app foi contada");
                    Recorder.ForegroundForTests = delegate { return pad; };
                    Assert(rec.TakeForeground(), "a janela da frente não foi contada");
                    rec.Stop();
                    var app = rec.DominantApp();
                    Assert(app != null, "a janela da frente não virou o programa escolhido");
                    Equal("notepad.exe", Path.GetFileName(app.Exe).ToLowerInvariant(), "o programa escolhido não é o da frente");
                    mine.Hide();
                }

                autoPath = MacroLibrary.Save(Macro.NewAutoClick(), "Autoclique");
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, autoPath);
                    // StartPick enters the strip and FinishPick restores the
                    // window using these settings, not just Form.Opacity.
                    // Keep both presentations invisible even when the full
                    // suite's work between those transitions exceeds 300 ms.
                    var settings = FormField<Settings>(form, "_settings");
                    settings.Opacity = 0;
                    settings.CompactOpacity = 0;
                    var live = typeof(MainForm).GetProperty("_macro", Hidden);
                    Func<Macro> macro = delegate { return (Macro)live.GetValue(form, null); };
                    Assert(macro().IsAutoClick && !macro().IsBound, "o autoclique de teste não entrou livre na vaga");

                    // This app in front: the key cancels, nothing is chosen.
                    Recorder.ForegroundForTests = delegate { return form.Handle; };
                    InvokeForm(form, "StartPick", none);
                    Assert(FormField<bool>(form, "_pickingApp"), "a escolha de janela não começou");
                    StringContains(FormField<TextLabel>(form, "lblInfo").Text, "com ela na frente", "a linha não disse que a tecla escolhe a janela da frente");
                    SendMessage(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdRecord, IntPtr.Zero);
                    PumpFor(40);
                    Assert(!FormField<bool>(form, "_pickingApp"), "a tecla não encerrou a escolha");
                    Assert(!macro().IsBound, "com o app na frente, a tecla escolheu uma janela em vez de cancelar");

                    // The program in front: the key takes it.
                    Recorder.ForegroundForTests = delegate { return pad; };
                    InvokeForm(form, "StartPick", none);
                    Assert(FormField<bool>(form, "_pickingApp"), "a escolha de janela não começou de novo");
                    SendMessage(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdRecord, IntPtr.Zero);
                    PumpFor(40);
                    Assert(!FormField<bool>(form, "_pickingApp"), "a tecla não encerrou a escolha");
                    Equal("notepad.exe", macro().AppProcess, "a tecla não escolheu o programa da frente");
                    autoPath = SelectedPath(form);   // renamed after its game
                    form.Hide();
                }
            }
            finally
            {
                Recorder.ForegroundForTests = null;
                if (pad != IntPtr.Zero) PostMessage(pad, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
                if (notepad != null)
                {
                    try { if (!notepad.WaitForExit(5000)) notepad.Kill(); } catch { }
                    notepad.Dispose();
                }
                if (autoPath != null && File.Exists(autoPath)) File.Delete(autoPath);
                ResetFormState();
            }
        }
    }
}
