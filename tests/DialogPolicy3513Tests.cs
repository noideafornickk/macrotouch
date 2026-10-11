using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterDialogPolicy3513Tests()
        {
            Run("3.5.13 diálogo: minimizar permanece habilitado por padrão", TestDialogMinimizeDefault3513);
            Run("3.5.13 diálogo: política cobre botão, estilo e comando nativo", TestDialogMinimizeDisabled3513);
            Run("3.5.13 diálogo: trocar política após handle atualiza contrato", TestDialogMinimizeToggle3513);
        }

        private sealed class PolicyChrome3513 : ChromeForm
        {
            internal int NativeStyle { get { return CreateParams.Style; } }
            internal void SystemMinimize()
            {
                // Include the command's low bits: Windows may set them, and
                // the policy must mask them as DefWindowProc does.
                Native.SendMessage(Handle, 0x0112, (IntPtr)0xF022, IntPtr.Zero);
            }
            internal void TitleMinimize()
            {
                var handler = (EventHandler)typeof(TitleBar).GetField("MinimizeClicked", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Bar);
                if (handler != null) handler(Bar, EventArgs.Empty);
            }
        }

        private static void TestDialogMinimizeDefault3513()
        {
            using (var form = new PolicyChrome3513())
            {
                Assert(form.AllowMinimize && form.Bar.ShowMinimize && form.MinimizeBox, "mudou padrão de main/viewer");
                Assert((form.NativeStyle & Native.WS_MINIMIZEBOX) != 0, "removeu minimizar do padrão");
                form.CreateControl();
                form.TitleMinimize();
                Equal(FormWindowState.Minimized, form.WindowState, "padrão deixou de minimizar");
                form.WindowState = FormWindowState.Normal;
            }
        }

        private static void TestDialogMinimizeDisabled3513()
        {
            using (var form = new PolicyChrome3513 { AllowMinimize = false, ShowInTaskbar = false })
            {
                Assert(!form.Bar.ShowMinimize && !form.MinimizeBox, "botão/contrato nativo ainda disponível");
                Assert((form.NativeStyle & Native.WS_MINIMIZEBOX) == 0, "CreateParams ainda adiciona WS_MINIMIZEBOX");
                IntPtr handle = form.Handle;
                form.TitleMinimize();
                Equal(FormWindowState.Normal, form.WindowState, "evento da barra contornou a política");
                // Visible but off-screen, quiet: exercise Windows' actual
                // system-command boundary, not a private predicate alone.
                form.Location = new Point(-20000, -20000);
                form.Show();
                form.SystemMinimize();
                Equal(FormWindowState.Normal, form.WindowState, "SC_MINIMIZE minimizou diálogo sem taskbar");
                Assert(!Native.IsIconic(handle), "Windows manteve a janela minimizada");
                form.Hide();
            }
        }

        private static void TestDialogMinimizeToggle3513()
        {
            foreach (int scenario in new[] { 0, 1, 2 })
                using (var form = new PolicyChrome3513 { Location = new Point(-20000, -20000), ShowInTaskbar = false })
                {
                    IntPtr handle = form.Handle;
                    if (scenario != 0) form.Show();
                    form.AllowMinimize = false;
                    Assert((form.NativeStyle & Native.WS_MINIMIZEBOX) == 0 && !form.Bar.ShowMinimize, "handle existente manteve minimizar");
                    form.AllowMinimize = true;
                    Assert((form.NativeStyle & Native.WS_MINIMIZEBOX) != 0 && form.Bar.ShowMinimize, "reabilitar ficou inconsistente");
                    form.TitleMinimize();
                    Equal(FormWindowState.Minimized, form.WindowState, "reabilitar não funciona");
                    if (scenario == 2) form.Hide();
                    form.AllowMinimize = false;
                    Equal(FormWindowState.Normal, form.WindowState, "desabilitar não recuperou janela já minimizada; cenário=" + scenario);
                    Assert(!Native.IsIconic(form.Handle), "HWND continua minimizado apesar do estado gerenciado Normal");
                    Equal(scenario == 1, form.Visible, "trocar política mostrou/escondeu janela indevidamente");
                    form.Hide();
                }
        }
    }
}
