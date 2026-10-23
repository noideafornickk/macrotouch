using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private const long ReferenceDesktopLimitMs = 15000;
        private static readonly HashSet<Form> _referenceDesktopForms = new HashSet<Form>();
        private static Stopwatch _referenceDesktopClock;

        private static void RegisterVisualReferenceDesktopTests()
        {
            Run("enquadramento desktop: cortina restaura opacidade em descarte e exceção sem mostrar janela", TestReferenceCurtainRestoration);
            Run("enquadramento desktop: exceção de visibilidade exige opt-in, instância própria e prazo limitado", TestReferenceDesktopGuard);
            RunReferenceDesktop("enquadramento desktop real: guia passivo segue janela e encerra com resize, foco perdido e alvo fechado", TestReferenceDesktopLifecycle);
            RunReferenceDesktopCapture("enquadramento desktop real: exclusão da captura confrontada com pixels da tela e controle positivo");
        }

        private static void RunReferenceDesktop(string name, Action test)
        {
            if (!MatchesFilter(name)) return;
            if (Environment.GetEnvironmentVariable("MT_REFERENCE_DESKTOP") != "1")
            {
                _skipped++;
                Report("  SKIP  " + name + ": precisa de desktop ativo e PC livre; habilite MT_REFERENCE_DESKTOP=1 (apenas janelas próprias, sem executar macros ou enviar entrada)");
                return;
            }
            Run(name, test);
        }

        private static void RunReferenceDesktopCapture(string name)
        {
            if (!MatchesFilter(name)) return;
            if (Environment.GetEnvironmentVariable("MT_REFERENCE_DESKTOP") != "1")
            { RunReferenceDesktop(name, TestReferenceDesktopCapture); return; }
            // A probe of this process's own, never shown HWND. Unsupported
            // capture exclusion is a skipped proof, never a passing one.
            bool supported;
            try
            {
                using (var probe = new ReferenceDesktopTestForm())
                    supported = Native.TryExcludeFromCapture(probe.Handle);
            }
            catch (Exception ex)
            { Run(name, delegate { throw new Exception("Não foi possível verificar suporte à exclusão da captura.", ex); }); return; }
            if (!supported)
            {
                _skipped++;
                Report("  SKIP  " + name + ": o Windows não aceitou exclusão da captura neste desktop; esta fronteira não foi verificada");
                return;
            }
            Run(name, TestReferenceDesktopCapture);
        }

        // Used only by the runner's visibility guard. It must not exempt a
        // MainForm, an arbitrary Form, or a stale session merely because the
        // environment variable happens to be set.
        private static bool ReferenceDesktopGuardExempt(Form form)
        { return ReferenceDesktopGuardPolicy(form, _referenceDesktopClock == null ? (long?)null : _referenceDesktopClock.ElapsedMilliseconds); }

        private static bool ReferenceDesktopGuardPolicy(Form form, long? elapsed)
        {
            return Environment.GetEnvironmentVariable("MT_REFERENCE_DESKTOP") == "1" && elapsed.HasValue &&
                elapsed.Value >= 0 && elapsed.Value < ReferenceDesktopLimitMs && form != null &&
                _referenceDesktopForms.Contains(form) &&
                (form.GetType() == typeof(ReferenceDesktopTestForm) || form.GetType() == typeof(VisualReferenceOverlay) || form.GetType() == typeof(ReferenceGuideBar));
        }

        private static void TestReferenceDesktopGuard()
        {
            string saved = Environment.GetEnvironmentVariable("MT_REFERENCE_DESKTOP");
            Assert(_referenceDesktopClock == null && _referenceDesktopForms.Count == 0, "sessão de desktop anterior não encerrou");
            using (var own = new ReferenceDesktopTestForm())
            using (var other = new ReferenceDesktopTestForm())
            using (var unrelated = new Form())
            {
                try
                {
                    _referenceDesktopForms.Add(own); _referenceDesktopForms.Add(unrelated);
                    Environment.SetEnvironmentVariable("MT_REFERENCE_DESKTOP", "1");
                    Assert(ReferenceDesktopGuardPolicy(own, 0), "instância própria na sessão válida não foi reconhecida");
                    Assert(ReferenceDesktopGuardPolicy(own, ReferenceDesktopLimitMs - 1), "prazo foi encurtado");
                    Assert(!ReferenceDesktopGuardPolicy(own, ReferenceDesktopLimitMs), "prazo expirado mantém exceção");
                    Assert(!ReferenceDesktopGuardPolicy(own, -1) && !ReferenceDesktopGuardPolicy(own, null), "relógio ausente/inválido concede exceção");
                    Assert(!ReferenceDesktopGuardExempt(own), "relógio de sessão ausente concede exceção");
                    Assert(!ReferenceDesktopGuardPolicy(other, 1), "outra instância do mesmo tipo ficou isenta");
                    Assert(!ReferenceDesktopGuardPolicy(unrelated, 1), "Form genérica registrada ficou isenta");
                    Environment.SetEnvironmentVariable("MT_REFERENCE_DESKTOP", null);
                    Assert(!ReferenceDesktopGuardPolicy(own, 1), "exceção não exige opt-in");
                }
                finally { _referenceDesktopForms.Clear(); Environment.SetEnvironmentVariable("MT_REFERENCE_DESKTOP", saved); }
            }
        }

        private sealed class ReferenceDesktopTestForm : Form
        {
            internal ReferenceDesktopTestForm()
            {
                FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false;
                AutoScaleMode = AutoScaleMode.None; StartPosition = FormStartPosition.Manual;
                Bounds = new Rectangle(-30000, -30000, 120, 80);
                Text = "MacroTouch: teste visual sem entrada";
            }
            protected override bool ShowWithoutActivation { get { return true; } }
        }

        private sealed class ReferenceInjectedException : Exception { }

        private static IDisposable MakeReferenceCurtain()
        {
            var type = typeof(MainForm).GetNestedType("ReferenceCurtain", BindingFlags.NonPublic);
            Assert(type != null, "a cortina de produção não foi encontrada");
            return (IDisposable)Activator.CreateInstance(type, true);
        }

        private static void TestReferenceCurtainRestoration()
        {
            using (var a = new ReferenceDesktopTestForm { Opacity = .8 })
            using (var b = new ReferenceDesktopTestForm { Opacity = .35 })
            using (var hidden = new ReferenceDesktopTestForm { Opacity = .6 })
            {
                a.Show(); b.Show();
                Assert(!SystemInformation.VirtualScreen.IntersectsWith(a.Bounds) && !SystemInformation.VirtualScreen.IntersectsWith(b.Bounds), "fixture da cortina não está fora da tela");
                double aBefore = a.Opacity, bBefore = b.Opacity, hiddenBefore = hidden.Opacity;
                var curtain = MakeReferenceCurtain();
                try
                {
                    Equal(0.0, a.Opacity, "cortina não ocultou primeira janela");
                    Equal(0.0, b.Opacity, "cortina não ocultou segunda janela");
                    Equal(hiddenBefore, hidden.Opacity, "cortina alterou janela que não estava aberta");
                }
                finally { curtain.Dispose(); }
                Equal(aBefore, a.Opacity, "descarte não restaurou opacidade original");
                Equal(bBefore, b.Opacity, "descarte homogeneizou opacidades diferentes");
                curtain.Dispose();
                Equal(aBefore, a.Opacity, "segundo descarte alterou restauração");
                bool reached = false;
                try
                {
                    using (MakeReferenceCurtain())
                    {
                        Equal(0.0, a.Opacity, "fronteira de exceção não ocultou nada");
                        b.Dispose();
                        reached = true;
                        throw new ReferenceInjectedException();
                    }
                }
                catch (ReferenceInjectedException) { }
                Assert(reached, "a exceção não ocorreu dentro da sessão");
                Equal(aBefore, a.Opacity, "exceção deixou janela transparente");
                Assert(b.IsDisposed, "restauração recriou janela descartada");
                Equal(hiddenBefore, hidden.Opacity, "exceção modificou janela não participante");
                a.Hide();
            }
        }

        private static void TrackReferenceDesktop(Form form)
        {
            Assert(_referenceDesktopClock != null && form != null, "janela fora de sessão explícita");
            _referenceDesktopForms.Add(form);
        }

        private static void WithReferenceDesktop(Action<Form, Form> test)
        {
            Assert(Environment.GetEnvironmentVariable("MT_REFERENCE_DESKTOP") == "1", "desktop real sem opt-in");
            Assert(_referenceDesktopClock == null && _referenceDesktopForms.Count == 0, "sessão anterior ainda ativa");
            IntPtr previous = Native.GetForegroundWindow();
            bool quiet = ChromeForm.QuietForTests;
            var exclude = VisualReferenceOverlay.ExcludeForTests;
            var area = Screen.PrimaryScreen.WorkingArea;
            using (var owner = new ReferenceDesktopTestForm { Opacity = 0 })
            using (var target = new ReferenceDesktopTestForm {
                BackColor = Color.FromArgb(17, 55, 129),
                Bounds = new Rectangle(area.Left + 60, area.Top + 100, Math.Min(420, area.Width - 100), Math.Min(260, area.Height - 160))
            })
            {
                _referenceDesktopClock = Stopwatch.StartNew();
                TrackReferenceDesktop(owner); TrackReferenceDesktop(target);
                try
                {
                    ChromeForm.QuietForTests = false;
                    VisualReferenceOverlay.ExcludeForTests = null;
                    owner.Show(); target.Show(); target.Update();
                    RequireReferenceForeground(target);
                    test(owner, target);
                }
                finally
                {
                    // Do not steal focus back if the user selected another
                    // application while the fixture was on screen.
                    IntPtr foreground = Native.GetForegroundWindow();
                    bool foregroundWasOurs = false;
                    foreach (var form in _referenceDesktopForms)
                        if (!form.IsDisposed && form.IsHandleCreated && form.Handle == foreground)
                            foregroundWasOurs = true;
                    foreach (var form in new List<Form>(_referenceDesktopForms))
                        if (!form.IsDisposed) { form.Close(); form.Dispose(); }
                    _referenceDesktopClock.Stop(); _referenceDesktopClock = null;
                    _referenceDesktopForms.Clear();
                    ChromeForm.QuietForTests = quiet;
                    VisualReferenceOverlay.ExcludeForTests = exclude;
                    if (foregroundWasOurs && previous != IntPtr.Zero && Native.IsWindow(previous)) Native.SetForegroundWindow(previous);
                    Native.TryDwmFlush();
                }
            }
        }

        private static void RequireReferenceForeground(Form target)
        {
            bool requested = Native.SetForegroundWindow(target.Handle);
            PumpFor(35); Native.TryDwmFlush();
            Equal(target.Handle, Native.GetForegroundWindow(), "Windows recusou foreground da janela própria de ensaio; fronteira NÃO verificada (SetForegroundWindow=" + requested + ")");
        }

        private static VisualReference ReferenceDesktopPicture(Form target)
        {
            WindowGeometrySnapshot geometry;
            Assert(WindowGeometry.TryCapture(target.Handle, out geometry), "não obteve geometria da janela própria");
            string process = Path.GetFileName(Native.ExePathOfProcess(Native.ProcessIdOfWindow(target.Handle)));
            Assert(!string.IsNullOrEmpty(process), "identidade do processo de teste ausente");
            using (var bitmap = new Bitmap(geometry.ClientBounds.Width, geometry.ClientBounds.Height))
            {
                using (var g = Graphics.FromImage(bitmap)) g.Clear(Color.FromArgb(211, 22, 30));
                return VisualReference.FromBitmap(bitmap, process, "Janela sintética, sem jogo");
            }
        }

        private static VisualReferenceOverlay OpenReferenceDesktopGuide(Form owner, Form target)
        {
            var guide = VisualReferenceOverlay.ShowGuide(owner, ReferenceDesktopPicture(target), target.Handle);
            TrackReferenceDesktop(guide);
            var bar = (Form)typeof(VisualReferenceOverlay).GetField("_bar", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(guide);
            TrackReferenceDesktop(bar);
            guide.SetOpacity(70);
            PumpFor(60); Native.TryDwmFlush();
            Assert(!guide.IsDisposed && guide.Visible && guide.TimerEnabledForTests, "guia não ficou realmente visível e monitorando");
            Assert(!Native.IsCloaked(guide.Handle), "fixture ocultou pixels do guia e invalidou o ensaio");
            Equal(target.Handle, Native.GetForegroundWindow(), "mostrar guia roubou foreground");
            return guide;
        }

        private static void AssertReferenceGuideReleased(VisualReferenceOverlay guide, string why)
        {
            Assert(guide.IsDisposed && guide.ResourcesReleasedForTests && !guide.TimerEnabledForTests, why + ": bitmap, barra ou timer permaneceram vivos");
        }

        private static void TestReferenceDesktopLifecycle()
        {
            WithReferenceDesktop(delegate(Form owner, Form target)
            {
                var wrong = ReferenceDesktopPicture(target); wrong.AppProcess = "not-the-test-process.exe";
                bool refused = false;
                try { using (var unexpected = VisualReferenceOverlay.ShowGuide(owner, wrong, target.Handle)) { } }
                catch (InvalidOperationException) { refused = true; }
                Assert(refused, "guia aceitou identidade de outro aplicativo");
                var guide = OpenReferenceDesktopGuide(owner, target);
                long style = Z354.GetWindowLong(guide.Handle, -20);
                Assert((style & Native.WS_EX_TRANSPARENT) != 0 && (style & Native.WS_EX_NOACTIVATE) != 0 && (style & Native.WS_EX_TOOLWINDOW) != 0,
                    "handle real perdeu estilos de passagem/foco");
                Point center = target.PointToScreen(new Point(target.ClientSize.Width / 2, target.ClientSize.Height / 2));
                IntPtr packedPoint = (IntPtr)((center.X & 0xffff) | ((center.Y & 0xffff) << 16));
                Equal(new IntPtr(-1), Native.SendMessage(guide.Handle, 0x0084, IntPtr.Zero, packedPoint), "WM_NCHITTEST não devolveu HTTRANSPARENT");
                Equal(new IntPtr(Native.MA_NOACTIVATE), Native.SendMessage(guide.Handle, Native.WM_MOUSEACTIVATE, target.Handle, IntPtr.Zero), "WM_MOUSEACTIVATE autorizou ativação");
                Equal(target.Handle, Native.GetForegroundWindow(), "consulta de hit-test ativou overlay");
                target.Location = new Point(target.Left + 24, target.Top + 15);
                PumpFor(150);
                WindowGeometrySnapshot moved;
                Assert(WindowGeometry.TryCapture(target.Handle, out moved), "alvo movido sem geometria");
                Equal(moved.ClientBounds, guide.Bounds, "guia não acompanhou janela movida");
                Equal(target.Handle, Native.GetForegroundWindow(), "acompanhar janela roubou foreground");
                target.ClientSize = new Size(target.ClientSize.Width + 8, target.ClientSize.Height);
                PumpFor(150);
                AssertReferenceGuideReleased(guide, "resize");

                RequireReferenceForeground(target);
                guide = OpenReferenceDesktopGuide(owner, target);
                using (var other = new ReferenceDesktopTestForm { Opacity = 0 })
                {
                    TrackReferenceDesktop(other); other.Show(); RequireReferenceForeground(other);
                    PumpFor(150);
                    AssertReferenceGuideReleased(guide, "perda de foco");
                    Equal(other.Handle, Native.GetForegroundWindow(), "guia devolveu foco sem pedido após mudança para outra janela");
                }

                RequireReferenceForeground(target);
                guide = OpenReferenceDesktopGuide(owner, target);
                target.Close(); PumpFor(150);
                AssertReferenceGuideReleased(guide, "alvo encerrado");
            });
        }

        private static Bitmap ReferenceDesktopScreen(Form target)
        {
            WindowGeometrySnapshot geometry;
            Assert(WindowGeometry.TryCapture(target.Handle, out geometry), "captura sem janela de ensaio");
            Native.TryDwmFlush();
            // This is the screen-capture path used by DesktopGameView. Do not
            // call CleanGrab here: it also hides the test target itself.
            var bitmap = Snapshot.OfScreen(geometry.ClientBounds);
            Assert(bitmap != null, "a captura de tela usada em produção falhou no desktop de ensaio");
            return bitmap;
        }

        private static double ReferenceDesktopPixelDifference(Bitmap a, Bitmap b)
        {
            Equal(a.Size, b.Size, "capturas de tamanhos diferentes");
            double sum = 0; int n = 0;
            for (int y = 20; y < a.Height - 20; y += 17)
                for (int x = 20; x < a.Width - 20; x += 17)
                {
                    var p = a.GetPixel(x, y); var q = b.GetPixel(x, y);
                    sum += Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B); n++;
                }
            Assert(n > 0, "captura sem amostras interiores");
            return sum / n;
        }

        private static void TestReferenceDesktopCapture()
        {
            WithReferenceDesktop(delegate(Form owner, Form target)
            {
                using (var baseline = ReferenceDesktopScreen(target))
                {
                    var center = baseline.GetPixel(baseline.Width / 2, baseline.Height / 2);
                    Assert(Math.Abs(center.R - target.BackColor.R) + Math.Abs(center.G - target.BackColor.G) + Math.Abs(center.B - target.BackColor.B) <= 6,
                        "foto inicial não contém a janela do ensaio; desktop indisponível ou ocluído");
                    // Positive control: the SAME real screen capture must see
                    // the contrasting overlay when affinity is disabled.
                    VisualReferenceOverlay.ExcludeForTests = delegate { return false; };
                    var visible = OpenReferenceDesktopGuide(owner, target);
                    Assert(!visible.ExcludedFromCapture, "controle positivo ainda afirma exclusão");
                    using (var contaminated = ReferenceDesktopScreen(target))
                    {
                        double difference = ReferenceDesktopPixelDifference(baseline, contaminated);
                        Assert(difference > 60, "a captura não viu o guia do controle positivo; a prova de exclusão seria vazia: " + difference);
                        Report("    controle positivo do guia: diferença RGB média=" + difference.ToString("F1"));
                    }
                    visible.Close(); visible.Dispose(); AssertReferenceGuideReleased(visible, "controle positivo fechado");
                    VisualReferenceOverlay.ExcludeForTests = null;
                    RequireReferenceForeground(target);
                    var excluded = OpenReferenceDesktopGuide(owner, target);
                    Assert(excluded.ExcludedFromCapture, "Windows não excluiu guia e barra; fronteira não verificada");
                    using (var clean = ReferenceDesktopScreen(target))
                    {
                        double difference = ReferenceDesktopPixelDifference(baseline, clean);
                        Assert(difference <= 6, "guia contaminou captura real apesar de exclusão aceita: diferença RGB média=" + difference);
                        Report("    guia excluído da captura real: diferença RGB média=" + difference.ToString("F1"));
                    }
                    excluded.Close(); excluded.Dispose(); AssertReferenceGuideReleased(excluded, "guia excluído fechado");
                }
            });
        }
    }
}
