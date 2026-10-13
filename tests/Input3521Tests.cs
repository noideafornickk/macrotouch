using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterInput3521Tests()
        {
            Run("3.5.21 input: seletor ignora direito/meio em linhas, setas e ações; esquerdo e teclado continuam", TestPickerButtons3521);
            Run("3.5.21 input: opções e navegação ignoram direito/meio sem perder esquerdo e teclado", TestChoicesButtons3521);
            Run("3.5.21 input: barra de rolagem não pagina nem arrasta com direito/meio", TestScrollButtons3521);
            Run("3.5.21 input: campo de atalho só arma por esquerdo ou teclado e solta o observador", TestHotkeyButtons3521);
            Run("3.5.21 input: ensaio, momentos e linha do tempo só navegam por esquerdo", TestPreviewButtons3521);
            Run("3.5.21 menus: Organizar usa AppMenu, preserva ações e checks, fecha e descarta", TestOrganizationMenu3521);
        }

        private const BindingFlags InputMembers3521 = BindingFlags.Instance | BindingFlags.NonPublic;

        // Invoke the control boundary only: no SendInput, global hooks, physical
        // cursor or game window. The isolated suite supplies its own desktop.
        private static void InputMouse3521(Control control, string method, MouseButtons button, Point at)
        {
            control.GetType().GetMethod(method, InputMembers3521).Invoke(control,
                new object[] { new MouseEventArgs(button, 1, at.X, at.Y, 0) });
        }

        private static Point InputMiddle3521(Rectangle box)
        {
            Assert(box.Width > 0 && box.Height > 0, "a sonda não acertou um alvo visível");
            return new Point(box.Left + box.Width / 2, box.Top + box.Height / 2);
        }

        private static void InputPaint3521(Control control)
        {
            using (var bitmap = new Bitmap(control.Width, control.Height))
            using (var graphics = Graphics.FromImage(bitmap))
                control.GetType().GetMethod("OnPaint", InputMembers3521).Invoke(control,
                    new object[] { new PaintEventArgs(graphics, control.ClientRectangle) });
        }

        private static void TestPickerButtons3521()
        {
            using (var host = new QuietForm { ClientSize = new Size(640, 700), Opacity = 0 })
            using (var picker = new MacroPicker())
            {
                host.Controls.Add(picker); host.Show();
                var macro = new LibraryEntry { Name = "Macro 3521", Path = Path.Combine(Settings.Dir, "macro3521.json"), Target = "desktop", Steps = 1 };
                var flow = new LibraryEntry { Name = "Fluxo 3521", Path = Path.Combine(Settings.Dir, "fluxo3521.json"), Target = "desktop",
                    IsFlow = true, FlowReady = true, FlowMain = macro.Path, FlowMacros = new List<string> { Path.GetFileName(macro.Path) } };
                var entries = new List<LibraryEntry> { macro, flow };
                int picked = 0, create = 0, auto = 0, manage = 0;
                picker.Picked += delegate { picked++; };
                picker.NewMacroRequested += delegate { create++; };
                picker.AutoClickRequested += delegate { auto++; };
                picker.ManageRequested += delegate { manage++; };
                Action open = delegate { picker.Open(entries, "desktop", null, null, "Teste", new Point(0, 0), true, true); };
                open();
                foreach (var button in new[] { MouseButtons.Right, MouseButtons.Middle })
                {
                    foreach (string target in new[] { "ManageRect", "NewRect", "AutoRect" })
                    {
                        var rectangle = (Rectangle)typeof(MacroPicker).GetProperty(target, InputMembers3521).GetValue(picker, null);
                        InputMouse3521(picker, "OnMouseDown", button, InputMiddle3521(rectangle));
                        Assert(picker.Visible, button + " fechou o seletor pela ação " + target);
                    }
                    InputMouse3521(picker, "OnMouseDown", button, new Point(20, picker.RowBoundsForTests(flow.Name, false).Top + 20));
                    InputMouse3521(picker, "OnMouseDown", button, InputMiddle3521(picker.ToggleZoneForTests(flow.Name)));
                    Equal(0, picked + create + auto + manage, button + " disparou uma ação primária");
                    Assert(picker.ShownForTests.Contains(flow.Name + " ›"), button + " expandiu o grupo");
                }
                InputMouse3521(picker, "OnMouseDown", MouseButtons.Left, InputMiddle3521(picker.ToggleZoneForTests(flow.Name)));
                Assert(picker.ShownForTests.Contains(flow.Name + " ⌄"), "esquerdo deixou de expandir");
                foreach (var button in new[] { MouseButtons.Right, MouseButtons.Middle })
                    InputMouse3521(picker, "OnMouseDown", button, InputMiddle3521(picker.RowBoundsForTests(macro.Name, true)));
                Equal(0, picked, "direito/meio escolheu um filho expandido");
                InputMouse3521(picker, "OnMouseDown", MouseButtons.Left, InputMiddle3521(picker.RowBoundsForTests(macro.Name, true)));
                Equal(1, picked, "esquerdo deixou de escolher macro"); Assert(!picker.Visible, "escolha não fechou");
                open(); Key(picker, Keys.Down, false); Key(picker, Keys.Right, false); Key(picker, Keys.Down, false); Key(picker, Keys.Enter, false);
                Equal(2, picked, "teclado deixou de escolher o filho");
                foreach (string target in new[] { "ManageRect", "NewRect", "AutoRect" })
                {
                    open();
                    var rectangle = (Rectangle)typeof(MacroPicker).GetProperty(target, InputMembers3521).GetValue(picker, null);
                    InputMouse3521(picker, "OnMouseDown", MouseButtons.Left, InputMiddle3521(rectangle));
                    Assert(!picker.Visible, "esquerdo não fechou após " + target);
                }
                Equal(1, manage, "Biblioteca não abriu uma vez"); Equal(1, create, "Novo não abriu uma vez"); Equal(1, auto, "Autoclique não abriu uma vez");
                host.Hide();
            }
        }

        private static void TestChoicesButtons3521()
        {
            using (var segmented = new Segmented { Width = 250 })
            using (var nav = new NavList { Size = new Size(200, 150) })
            using (var tabs = new TabStrip())
            {
                segmented.SetItems("1x", "10x"); InputPaint3521(segmented);
                nav.Add("", "A"); nav.Add("", "B"); tabs.Items.Add("A"); tabs.Items.Add("B");
                var segmentCells = (Rectangle[])typeof(Segmented).GetField("_cells", InputMembers3521).GetValue(segmented);
                var navCell = (Rectangle)typeof(NavList).GetMethod("RectOf", InputMembers3521).Invoke(nav, new object[] { 1 });
                var tabCells = (Rectangle[])typeof(TabStrip).GetMethod("Cells", InputMembers3521).Invoke(tabs, null);
                Control[] controls = { segmented, nav, tabs };
                Point[] points = { InputMiddle3521(segmentCells[1]), InputMiddle3521(navCell), InputMiddle3521(tabCells[1]) };
                int changes = 0;
                segmented.SelectedIndexChanged += delegate { changes++; }; nav.SelectedIndexChanged += delegate { changes++; }; tabs.SelectedIndexChanged += delegate { changes++; };
                foreach (var button in new[] { MouseButtons.Right, MouseButtons.Middle })
                    for (int i = 0; i < controls.Length; i++) InputMouse3521(controls[i], "OnMouseDown", button, points[i]);
                Equal(0, changes, "direito/meio mudou uma preferência/aba");
                Equal(0, segmented.SelectedIndex, "segmento mudou"); Equal(0, nav.SelectedIndex, "navegação mudou"); Equal(0, tabs.SelectedIndex, "aba mudou");
                for (int i = 0; i < controls.Length; i++) InputMouse3521(controls[i], "OnMouseDown", MouseButtons.Left, points[i]);
                Equal(3, changes, "esquerdo não escolheu uma vez por controle");
                Key(segmented, Keys.Left, false); Key(nav, Keys.Up, false); Key(tabs, Keys.Left, false);
                Equal(6, changes, "setas do teclado deixaram de navegar");
                segmented.ArrowsMove = true;
                Key(segmented, Keys.Right, false); Equal(0, segmented.SelectedIndex, "modo de cursor salvou sem confirmar");
                Key(segmented, Keys.Enter, false); Equal(1, segmented.SelectedIndex, "Enter não confirmou cursor");
            }
        }

        private static void TestScrollButtons3521()
        {
            using (var host = new ScrollHost { Size = new Size(200, 200), ContentHeight = 1000 })
            {
                var bar = (Control)typeof(ScrollHost).GetField("_bar", InputMembers3521).GetValue(host);
                foreach (var button in new[] { MouseButtons.Right, MouseButtons.Middle })
                {
                    InputMouse3521(bar, "OnMouseDown", button, new Point(2, 160));
                    Equal(0, host.Offset, button + " paginou a barra");
                    InputMouse3521(bar, "OnMouseDown", button, new Point(2, 5));
                    Assert(!(bool)bar.GetType().GetField("_drag", InputMembers3521).GetValue(bar), button + " iniciou arraste");
                    InputMouse3521(bar, "OnMouseMove", button, new Point(2, 90));
                    Equal(0, host.Offset, button + " arrastou a barra");
                }
                InputMouse3521(bar, "OnMouseDown", MouseButtons.Left, new Point(2, 160));
                Assert(host.Offset > 0, "esquerdo não paginou"); host.Offset = 0;
                InputMouse3521(bar, "OnMouseDown", MouseButtons.Left, new Point(2, 5));
                InputMouse3521(bar, "OnMouseMove", MouseButtons.Left, new Point(2, 90));
                Assert(host.Offset > 0, "esquerdo não arrastou");
                InputMouse3521(bar, "OnMouseUp", MouseButtons.Left, new Point(2, 90));
                int released = host.Offset; InputMouse3521(bar, "OnMouseMove", MouseButtons.None, new Point(2, 10));
                Equal(released, host.Offset, "o arraste continuou após soltar");
            }
        }

        private static void TestHotkeyButtons3521()
        {
            foreach (var button in new[] { MouseButtons.Right, MouseButtons.Middle })
            using (var key = new HotkeyCapture())
            {
                InputMouse3521(key, "OnMouseDown", button, new Point(5, 5));
                Assert(!(bool)typeof(HotkeyCapture).GetField("_capturing", InputMembers3521).GetValue(key), button + " armou captura");
                Assert(typeof(HotkeyCapture).GetField("_watch", InputMembers3521).GetValue(key) == null, button + " criou observador global");
            }
            foreach (var arm in new[] { Keys.None, Keys.Enter, Keys.Space })
            {
                var key = new HotkeyCapture();
                try
                {
                    if (arm == Keys.None) InputMouse3521(key, "OnMouseDown", MouseButtons.Left, new Point(5, 5));
                    else Key(key, arm, false);
                    Assert((bool)typeof(HotkeyCapture).GetField("_capturing", InputMembers3521).GetValue(key), "entrada válida não armou: " + arm);
                }
                finally { key.Dispose(); }
                Assert(!(bool)typeof(HotkeyCapture).GetField("_capturing", InputMembers3521).GetValue(key), "descarte deixou captura ativa");
            }
        }

        private static void TestPreviewButtons3521()
        {
            using (var missed = new MissedList { Size = new Size(400, 90) })
            using (var moments = new RecordingViewer.MomentList { Size = new Size(300, 100), Rec = new RoundRecording() })
            using (var timeline = new StepTimeline())
            {
                missed.Items.Add(new MissedItem { Name = "Teste", Number = 1 });
                moments.Rec.Moments.Add(new RecordingMoment { Shot = 7 });
                timeline.Steps.Add(new Step { Kind = 0, X = 100, Y = 100, DelayAfterMs = 500 });
                InputPaint3521(timeline);
                var marks = (IList)typeof(StepTimeline).GetField("_marks", InputMembers3521).GetValue(timeline);
                Assert(marks.Count == 1, "a sonda não pintou a marca");
                var mark = (RectangleF)marks[0].GetType().GetField("Box").GetValue(marks[0]);
                var point = new Point((int)(mark.Left + mark.Width / 2), (int)(mark.Top + mark.Height / 2));
                int selected = 0, seek = 0, step = 0;
                missed.SelectionChanged += delegate { selected++; };
                moments.Seek += delegate(int shot) { Equal(7, shot, "momento errado"); seek++; };
                timeline.StepClicked += delegate(int index) { Equal(0, index, "passo errado"); step++; };
                foreach (var button in new[] { MouseButtons.Right, MouseButtons.Middle })
                {
                    InputMouse3521(missed, "OnMouseDown", button, new Point(10, 10));
                    InputMouse3521(moments, "OnMouseDown", button, new Point(10, 10));
                    InputMouse3521(timeline, "OnMouseDown", button, point);
                    Equal(0, selected + seek + step, button + " navegou no ensaio/gravação/editor");
                }
                InputMouse3521(missed, "OnMouseDown", MouseButtons.Left, new Point(10, 10));
                InputMouse3521(moments, "OnMouseDown", MouseButtons.Left, new Point(10, 10));
                InputMouse3521(timeline, "OnMouseDown", MouseButtons.Left, point);
                Equal(1, selected, "ensaio perdeu esquerdo"); Equal(1, seek, "momento perdeu esquerdo"); Equal(1, step, "linha do tempo perdeu esquerdo");
            }
        }

        private static void TestOrganizationMenu3521()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                ContextMenuStrip finalMenu = null;
                using (var form = new MainForm())
                {
                    form.Opacity = 0; form.Show(); PumpFor(80); GoTo(form, "biblioteca");
                    var page = (LibraryPage)PageOf(form, "biblioteca"); LibrarySelect(page, child);
                    Action open = delegate { ClickControl(PageField<IconButton>(page, "_organize")); };
                    open();
                    var first = PageField<ContextMenuStrip>(page, "_organizationMenu");
                    Assert(first.Visible && first.Renderer is AppMenuRenderer, "Organizar não usa o renderer canônico");
                    Equal(Fonts.Body, first.Font, "menu usa tipografia paralela");
                    var organize = (ToolStripMenuItem)first.Items["flow:" + Path.GetFileName(path)];
                    Assert(organize != null && organize.Tag is AppMenu.Look, "linha não foi criada pelo AppMenu");
                    Equal(new Padding(2, 4, 2, 4), organize.Padding, "linha perdeu margens canônicas");
                    Equal(Icons.Flow, ((AppMenu.Look)organize.Tag).Icon, "linha não identifica o fluxo");
                    Equal(organize.Text, organize.AccessibleName, "linha perdeu nome acessível");
                    first.Close(); Assert(!File.Exists(AutomationCatalog.FilePath), "cancelar organização gravou metadados");
                    open(); Assert(first.IsDisposed, "reabrir não descartou menu antigo");
                    var second = PageField<ContextMenuStrip>(page, "_organizationMenu");
                    second.Items[organize.Name].PerformClick(); second.Close();
                    Assert(!AutomationCatalog.IsVisibleInMacros(child), "organizar deixou de agir");
                    LibrarySelect(page, child); open();
                    var third = PageField<ContextMenuStrip>(page, "_organizationMenu");
                    var show = (ToolStripMenuItem)third.Items["show"];
                    Assert(show != null && !show.Checked && show.Tag is AppMenu.Look, "reversão não usa AppMenu ou check errado");
                    show.PerformClick(); third.Close();
                    Assert(AutomationCatalog.IsVisibleInMacros(child), "mostrar em Macros deixou de agir");
                    LibrarySelect(page, child); open();
                    finalMenu = PageField<ContextMenuStrip>(page, "_organizationMenu");
                    Assert(((ToolStripMenuItem)finalMenu.Items["show"]).Checked, "check não reflete configuração salva");
                    page.LeavePage(); Assert(!finalMenu.Visible, "sair da página deixou menu aberto");
                    form.Hide();
                }
                Assert(finalMenu != null && finalMenu.IsDisposed, "descarte da janela deixou menu vivo");
            });
        }
    }
}
