using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // Two smaller ones of 3.1 that had no group of their own.
    internal static partial class RegressionTests
    {
        private static void MouseOn(Control c, string handler, MouseButtons button, int x, int y)
        {
            var m = typeof(Control).GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic);
            m.Invoke(c, new object[] { new MouseEventArgs(button, button == MouseButtons.None ? 0 : 1, x, y, 0) });
        }

        // The Biblioteca's scroll bar is dragged like any scroll bar (it was
        // drawn only: dragging it selected the row under the pointer), and a
        // click on its track moves a page; PgUp/PgDn move the choice a page.
        private static void TestLibraryScrollBarDrags()
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var theme = Theme.Resolve(new Settings());
            using (var host = new QuietForm { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                                              Location = new Point(-3000, -3000), ClientSize = new Size(320, 280), Opacity = 0 })
            {
                var list = new LibraryPage.MacroList { Bounds = new Rectangle(0, 0, 300, 262) };
                for (int i = 0; i < 20; i++) list.Entries.Add(new LibraryEntry { Name = "Macro " + i, Path = "item-" + i + ".json" });
                host.Controls.Add(list);
                list.ApplyTheme(theme);
                host.Show();
                PumpFor(20);
                Func<int> scroll = delegate { return (int)typeof(LibraryPage.MacroList).GetField("_scroll", flags).GetValue(list); };
                Func<string, Rectangle> rect = delegate(string name) { return (Rectangle)typeof(LibraryPage.MacroList).GetProperty(name, flags).GetValue(list, null); };
                int page = (int)typeof(LibraryPage.MacroList).GetProperty("PageSize", flags).GetValue(list, null);
                Assert(page < list.Entries.Count, "a lista não rola (a sonda não provaria nada)");

                var track = rect("TrackRect");
                var thumb = rect("ThumbRect");
                int max = list.Entries.Count - page;
                Assert(max > page * 2, "a lista não é longa o bastante para distinguir arrasto de página (" + max + ")");
                // Dragged all the way down: the end of the list (a page, what a
                // click on the track gives, is far from it).
                MouseOn(list, "OnMouseDown", MouseButtons.Left, thumb.X + 1, thumb.Y + 2);
                MouseOn(list, "OnMouseMove", MouseButtons.Left, thumb.X + 1, track.Bottom + 40);
                int end = scroll();
                MouseOn(list, "OnMouseUp", MouseButtons.Left, thumb.X + 1, track.Bottom + 40);
                Equal(max, end, "arrastar a barra até embaixo não rolou até o fim");
                Equal(-1, list.SelectedIndex, "arrastar a barra escolheu a linha que estava embaixo");
                // And back to the top, then halfway.
                thumb = rect("ThumbRect");
                MouseOn(list, "OnMouseDown", MouseButtons.Left, thumb.X + 1, thumb.Y + 2);
                MouseOn(list, "OnMouseMove", MouseButtons.Left, thumb.X + 1, track.Top - 40);
                MouseOn(list, "OnMouseUp", MouseButtons.Left, thumb.X + 1, track.Top - 40);
                Equal(0, scroll(), "arrastar a barra até em cima não voltou ao começo");

                // A click on the track below the thumb: a page down.
                MouseOn(list, "OnMouseDown", MouseButtons.Left, track.X + 1, track.Bottom - 1);
                MouseOn(list, "OnMouseUp", MouseButtons.Left, track.X + 1, track.Bottom - 1);
                Equal(page, scroll(), "o clique no trilho não desceu uma página");
                Equal(-1, list.SelectedIndex, "o clique no trilho escolheu uma linha");

                // PgDn / PgUp: the choice moves a page, and stays in sight.
                list.SelectedIndex = 0;
                var key = typeof(Control).GetMethod("OnKeyDown", flags);
                key.Invoke(list, new object[] { new KeyEventArgs(Keys.PageDown) });
                Equal(page, list.SelectedIndex, "PgDn não desceu a escolha uma página");
                Assert(list.SelectedIndex >= scroll() && list.SelectedIndex < scroll() + page, "a escolha saiu da parte visível");
                key.Invoke(list, new object[] { new KeyEventArgs(Keys.PageUp) });
                Equal(0, list.SelectedIndex, "PgUp não subiu a escolha uma página");
                host.Hide();
            }
        }

        // Shrinking to the strip (a run started by its key in the game) never
        // takes the front: from a minimised window it restored it activated
        // ("WindowState = Normal"), and the TopMost setter activated it too,
        // pulling the keyboard away from the game ("saiu da frente").
        private static void TestPillNeverTakesTheFront()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                using (var game = Elsewhere())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(100);
                    game.Show();

                    // From a normal window.
                    game.Controls[0].Focus();
                    PumpFor(30);
                    Equal(game.Handle, GetActiveWindow(), "o jogo de teste não ficou ativo (a sonda abaixo não provaria nada)");
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    PumpFor(30);
                    Equal(game.Handle, GetActiveWindow(), "encolher para a pílula tirou a frente do jogo");
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Opacity = 0;   // back to full opacity, it would show on the screen
                    PumpFor(30);

                    // From a minimised one.
                    form.WindowState = FormWindowState.Minimized;
                    PumpFor(50);
                    game.Controls[0].Focus();
                    PumpFor(30);
                    Equal(game.Handle, GetActiveWindow(), "o jogo de teste não ficou ativo de novo");
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    PumpFor(30);
                    Equal(game.Handle, GetActiveWindow(), "a pílula saindo da janela minimizada tirou a frente do jogo");
                    Assert(FormField<bool>(form, "_compact") && form.WindowState == FormWindowState.Normal,
                        "a janela minimizada não virou a pílula na tela");
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Opacity = 0;   // back to full opacity, it would show on the screen
                    game.Hide();
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }
    }
}
