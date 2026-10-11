using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // Scale and Windows 11 (3.1). Seen live on this PC with the display at
    // 125%: the app's own fonts stayed at the system's scale while the boxes
    // followed the window (a window moved to a monitor of another scale, or
    // the scale changed while the app runs). Windows 11 is not this PC: its
    // DWM is a stand-in that records what the app asks of it.
    internal static partial class RegressionTests
    {
        // A window with the pill's region, to reach what the main window does
        // when it shrinks.
        private sealed class ShapedChrome : ChromeForm
        {
            public void Pill() { CornerRadius = 22; UpdateRegion(); }
            public void Square() { CornerRadius = 8; UpdateRegion(); }
        }

        // The app's fonts are measured and drawn at Draw.TextScale, alike; a
        // control's own font (WinForms rescales it) is left alone; what was
        // sized to its text is sized again when the scale changes; the main
        // window sets the scale from its own DPI.
        private static void TestTextFollowsTheWindowScale()
        {
            float kept = Draw.TextScale;
            try
            {
                const string sample = "Emulador · Tela do PC · Autoclique";
                Draw.TextScale = 1f;
                var at100 = Draw.MeasureText(sample, Fonts.Body, 0f);
                Draw.TextScale = 1.25f;
                var at125 = Draw.MeasureText(sample, Fonts.Body, 0f);
                double ratio = at125.Width / (double)at100.Width;
                Assert(ratio > 1.18 && ratio < 1.32, "a 125%, o texto do app não cresceu com a janela (razão " + ratio.ToString("0.00") + ")");
                using (var own = new Font("Segoe UI", 9.5f))
                {
                    Draw.TextScale = 1f;
                    var a = Draw.MeasureText(sample, own, 0f);
                    Draw.TextScale = 1.25f;
                    var b = Draw.MeasureText(sample, own, 0f);
                    Equal(a.Width, b.Width, "a fonte de um controle (que o WinForms reescala) foi escalada de novo");
                }

                // Drawn as measured: the ink of a line is 1.25 times taller.
                Func<float, int> ink = delegate(float k)
                {
                    Draw.TextScale = k;
                    using (var bmp = new Bitmap(500, 90))
                    {
                        using (var g = Graphics.FromImage(bmp))
                        {
                            g.Clear(Color.Black);
                            Draw.Text(g, "MacroTouch Ágil", Fonts.Hero, Color.White, new Rectangle(0, 0, 500, 90), ContentAlignment.TopLeft);
                        }
                        int top = -1, bottom = -1;
                        for (int y = 0; y < bmp.Height; y++)
                            for (int x = 0; x < bmp.Width; x += 2)
                                if (bmp.GetPixel(x, y).G > 128) { if (top < 0) top = y; bottom = y; break; }
                        return top < 0 ? 0 : bottom - top + 1;
                    }
                };
                int h1 = ink(1f), h2 = ink(1.25f);
                ratio = h2 / (double)Math.Max(1, h1);
                Assert(h1 > 0 && ratio > 1.15 && ratio < 1.35, "o texto desenhado não acompanhou a escala medida (" + h1 + " px -> " + h2 + " px)");

                using (var seg = new Segmented())
                {
                    seg.SetItems("Ao passar o mouse", "Sempre aberta", "Só ícones");
                    Draw.TextScale = 1f;
                    seg.FitWidth();
                    int w1 = seg.Width;
                    Draw.TextScale = 1.25f;
                    seg.Refit();
                    Assert(seg.Width > w1 * 1.12, "com o texto maior, as opções não ganharam largura (" + w1 + " -> " + seg.Width + ")");
                    Assert(seg.CutReport() == null, "as opções cortaram depois de refeitas: " + seg.CutReport());
                    Draw.TextScale = 1f;
                    seg.Refit();
                    Equal(w1, seg.Width, "de volta a 100%, as opções não voltaram à largura");
                }

                ResetFormState();
                Draw.TextScale = 1f;
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(100);
                    Equal(1f, Draw.TextScale, "com a janela na escala do sistema, o texto não ficou em 1");
                    var where = FormField<Segmented>(form, "segWhere");
                    int fitted = where.Width;
                    Draw.TextScale = 2f;   // as if the window had been on a 200% monitor
                    where.Refit();
                    Assert(where.Width > fitted, "a 200%, as opções não cresceram (a sonda abaixo não provaria nada)");
                    InvokeForm(form, "SyncTextScale", new Type[0]);
                    Equal(1f, Draw.TextScale, "a janela não pôs o texto de volta na escala dela");
                    Equal(fitted, where.Width, "a volta da escala não refez a largura das opções da gaveta");

                    // The window's DPI change (it landed on a 125% monitor, or the
                    // scale changed): the text follows it. The test program is not
                    // per-monitor aware, so WinForms' own handling of WM_DPICHANGED
                    // is off here: the window's DPI is set and OnDpiChanged called
                    // with the event Windows' message would bring.
                    var bounds = form.Bounds;
                    Action<int> dpiChanged = delegate(int dpi)
                    {
                        var rect = System.Runtime.InteropServices.Marshal.AllocHGlobal(16);
                        try
                        {
                            System.Runtime.InteropServices.Marshal.WriteInt32(rect, 0, bounds.Left);
                            System.Runtime.InteropServices.Marshal.WriteInt32(rect, 4, bounds.Top);
                            System.Runtime.InteropServices.Marshal.WriteInt32(rect, 8, bounds.Left + bounds.Width * dpi / 96);
                            System.Runtime.InteropServices.Marshal.WriteInt32(rect, 12, bounds.Top + bounds.Height * dpi / 96);
                            var msg = Message.Create(form.Handle, 0x02E0 /* WM_DPICHANGED */, (IntPtr)((dpi << 16) | dpi), rect);
                            var args = (DpiChangedEventArgs)Activator.CreateInstance(typeof(DpiChangedEventArgs),
                                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { 96, msg }, null);
                            typeof(Form).GetMethod("OnDpiChanged", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, new object[] { args });
                        }
                        finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(rect); }
                        PumpFor(30);
                    };
                    AtDpi(120, delegate
                    {
                        Equal(120, form.DeviceDpi, "a janela não está a 125% (a sonda abaixo não provaria nada)");
                        dpiChanged(120);
                        Assert(Math.Abs(Draw.TextScale - 1.25f) < 0.001f, "com a janela a 125%, o texto não foi a 125% (" + Draw.TextScale + ")");
                        Assert(where.Width > fitted, "a 125%, as opções da gaveta não foram refeitas");
                        Assert(where.CutReport() == null, "a 125%, as opções da gaveta cortaram: " + where.CutReport());
                    });
                    dpiChanged(96);
                    Equal(1f, Draw.TextScale, "de volta a 100%, o texto não voltou");
                    Equal(fitted, where.Width, "de volta a 100%, as opções não voltaram à largura");
                    form.Hide();
                }
            }
            finally
            {
                Draw.TextScale = kept;
                ResetFormState();
            }
        }

        // Windows 11: rounded by DWM with its 1 px border in the theme's border
        // colour, instead of the app's square line under a grey one; the strip's
        // pill (a region) gets nothing of DWM's own; a theme change repaints
        // DWM's border; the list of a Dropdown is rounded like the system's.
        // Windows 10 is asked nothing new.
        private static void TestWindows11Frame()
        {
            var calls = new List<string>();
            Native.Windows11ForTests = delegate { return true; };
            Native.DwmSetForTests = delegate(IntPtr h, int attr, int value) { lock (calls) calls.Add(attr + "=" + value); return true; };
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            Func<Color, string> colorRef = delegate(Color c) { return (c.R | (c.G << 8) | (c.B << 16)).ToString(); };
            Func<Form, Color> leftEdge = delegate(Form f)
            {
                using (var bmp = new Bitmap(f.Width, f.Height))
                {
                    f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                    return bmp.GetPixel(0, f.Height / 2);
                }
            };
            try
            {
                using (var box = Quiet<ChoiceForm>(delegate { return new ChoiceForm(theme, settings, "Teste", "Uma pergunta.", new[] { "OK" }, null, null, null); }))
                {
                    var handle = box.Handle;
                    lock (calls)
                    {
                        Assert(calls.Contains("33=" + Native.DWMWCP_ROUND), "no Windows 11, a janela não pediu os cantos arredondados do DWM");
                        Assert(calls.Contains("34=" + colorRef(theme.Border)), "no Windows 11, a borda do DWM não ficou na cor da borda do tema: " + string.Join(", ", calls.ToArray()));
                    }
                    Assert(box.DwmDrawsBorder, "a janela não entregou a borda ao DWM");
                    Assert(box.Region == null, "no Windows 11, a janela arredondada pelo DWM ganhou região");
                    Assert(leftEdge(box).ToArgb() != theme.Border.ToArgb(), "a linha quadrada do app continuou por baixo da borda do DWM");

                    var other = Theme.Resolve(new Settings { ThemeName = "Claro" });
                    Assert(other.Border.ToArgb() != theme.Border.ToArgb(), "os dois estilos têm a mesma borda (a sonda abaixo não provaria nada)");
                    lock (calls) calls.Clear();
                    box.ApplyChrome(other, settings);
                    lock (calls) Assert(calls.Contains("34=" + colorRef(other.Border)), "trocado o estilo, a borda do DWM ficou na cor antiga");
                }

                using (var strip = Quiet<ShapedChrome>(delegate { return new ShapedChrome { Size = new Size(300, 60) }; }))
                {
                    var handle = strip.Handle;
                    lock (calls) calls.Clear();
                    strip.Pill();
                    lock (calls)
                    {
                        Assert(calls.Contains("33=" + Native.DWMWCP_DONOTROUND), "na pílula (uma região), o DWM continuou arredondando por cima");
                        Assert(calls.Contains("34=" + Native.DWMWA_COLOR_NONE), "na pílula, o DWM continuou com a borda dele por cima");
                    }
                    Assert(!strip.DwmDrawsBorder && strip.Region != null, "a pílula não ficou com a região e a borda do app");
                    lock (calls) calls.Clear();
                    strip.Square();
                    lock (calls) Assert(calls.Contains("33=" + Native.DWMWCP_ROUND) && strip.DwmDrawsBorder, "de volta ao tamanho normal, a janela não voltou aos cantos do DWM");
                }

                // The Dropdown's list.
                using (var host = new QuietForm { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                                                  Location = new Point(-3000, -3000), ClientSize = new Size(300, 200), Opacity = 0 })
                {
                    var drop = new Dropdown { Location = new Point(10, 10), Size = new Size(160, 30) };
                    drop.Items.AddRange(new[] { "Um", "Dois" });
                    host.Controls.Add(drop);
                    drop.ApplyTheme(theme);
                    host.Show();
                    lock (calls) calls.Clear();
                    ClickControl(drop);
                    PumpFor(30);
                    var menu = (ContextMenuStrip)typeof(Dropdown).GetField("_menu", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(drop);
                    lock (calls)
                        Assert(calls.Contains("33=" + Native.DWMWCP_ROUNDSMALL) && calls.Contains("34=" + colorRef(theme.Border)),
                            "no Windows 11, a lista do Dropdown não ficou arredondada com a borda do tema: " + string.Join(", ", calls.ToArray()));
                    menu.Close();
                    host.Hide();
                }

                // Windows 10: no border colour asked, and the app draws its own line.
                Native.Windows11ForTests = delegate { return false; };
                lock (calls) calls.Clear();
                using (var box = Quiet<ChoiceForm>(delegate { return new ChoiceForm(theme, settings, "Teste", "Uma pergunta.", new[] { "OK" }, null, null, null); }))
                {
                    var handle = box.Handle;
                    lock (calls) Assert(!calls.Exists(delegate(string c) { return c.StartsWith("34="); }), "no Windows 10, a borda do DWM foi pedida");
                    Assert(!box.DwmDrawsBorder, "no Windows 10, a janela deixou a borda para o DWM");
                    Assert(box.Region != null, "no Windows 10, a janela ficou sem a região arredondada");
                }
            }
            finally
            {
                Native.Windows11ForTests = null;
                Native.DwmSetForTests = null;
            }
        }

        // The map's markers at the scale of the screen they are on: 15/20 px
        // and a 10 pt font of the system's scale left them small at 150-200%.
        private static void TestMapMarkersFollowTheScreen()
        {
            var fontOf = typeof(OverlayForm).GetProperty("NumberFont", BindingFlags.Instance | BindingFlags.NonPublic);
            using (var overlay = new OverlayForm())
            {
                Equal(15, overlay.MarkerRadius(false), "marcador a 100%");
                Equal(20, overlay.MarkerRadius(true), "marcador destacado a 100%");
                var f = (Font)fontOf.GetValue(overlay, null);
                Assert(Math.Abs(f.Size - 13.333f) < 0.05f && f.Unit == GraphicsUnit.Pixel, "número a 100%: " + f.Size + " " + f.Unit);
            }
            AtDpi(144, delegate
            {
                using (var overlay = new OverlayForm())
                {
                    Equal(144, overlay.DeviceDpi, "a simulação de 150% não chegou ao mapa");
                    Equal(22, overlay.MarkerRadius(false), "marcador a 150%");
                    Equal(30, overlay.MarkerRadius(true), "marcador destacado a 150%");
                    var f = (Font)fontOf.GetValue(overlay, null);
                    Assert(Math.Abs(f.Size - 20f) < 0.05f, "o número do marcador não cresceu a 150%: " + f.Size);
                }
            });
        }
    }
}
