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
            RunReferenceDesktop("3.5.23 visualizador desktop real: modos passivos, marcadores opacos e exclusão das camadas", TestCombinedReferenceDesktop3523);
            RunReferenceDesktop("3.5.23 visualizador desktop real: clique nativo nos botões mantém o foco e realiza a ação", TestGuideNativeButtons3523);
            RunReferenceDesktop("3.5.25 guia desktop real: foto inteira 1366x705 desde a abertura em Imagem e Ambos", TestGuideFullPhoto3525);
            RunReferenceDesktop("3.5.25 guia desktop real: passos nos quatro cantos e centro, seleção e opacidade", TestGuideFullMarkers3525);
            RunReferenceDesktop("3.5.25 preparação desktop real: host abre guia, cancela, recusa arquivo alterado e aceita Passos sem foto utilizável", TestPreparationHostDesktop3525);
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
                (form.GetType() == typeof(ReferenceDesktopTestForm) || form.GetType() == typeof(VisualReferenceOverlay) || form.GetType() == typeof(ReferenceGuideBar) ||
                 (form.GetType() == typeof(OverlayForm) && form.Owner is VisualReferenceOverlay &&
                  _referenceDesktopForms.Contains(form.Owner) && ReferenceEquals(((VisualReferenceOverlay)form.Owner).MarkersForTests, form)));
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
        { return OpenReferenceDesktopGuide(owner, target, false); }

        private static VisualReferenceOverlay OpenReferenceDesktopGuide(Form owner, Form target, bool combined)
        {
            var guide = combined ? VisualReferenceOverlay.ShowGuide(owner, ReferenceDesktopPicture(target),
                new System.Collections.Generic.List<Step> { new Step { X = 80, Y = 60, X2 = 80, Y2 = 60 } },
                target.Handle, target.ClientSize, Theme.Preset("Escuro"), ReferenceGuideMode.Both)
                : VisualReferenceOverlay.ShowGuide(owner, ReferenceDesktopPicture(target), target.Handle);
            TrackReferenceDesktop(guide);
            var bar = (Form)typeof(VisualReferenceOverlay).GetField("_bar", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(guide);
            TrackReferenceDesktop(bar);
            TrackReferenceDesktop(guide.MarkersForTests);
            guide.SetOpacity(70);
            PumpFor(60); Native.TryDwmFlush();
            Assert(!guide.IsDisposed && guide.Visible && guide.TimerEnabledForTests, "guia não ficou realmente visível e monitorando");
            Assert(!Native.IsCloaked(guide.Handle), "fixture ocultou pixels do guia e invalidou o ensaio");
            Equal(target.Handle, Native.GetForegroundWindow(), "mostrar guia roubou foreground");
            return guide;
        }

        private static VisualReferenceOverlay OpenPreparationHostGuide3525(MainForm form, Form target)
        {
            RequireReferenceForeground(target);
            Assert(form.PresentPreparationForTests == null, "a prova está interceptando a apresentação do host");
            InvokeForm(form, "OpenSelectedPreparationGuide", new Type[0]);
            var guide = FormField<VisualReferenceOverlay>(form, "_visualGuide");
            if (guide != null)
            {
                TrackReferenceDesktop(guide); TrackReferenceDesktop(guide.BarForTests); TrackReferenceDesktop(guide.MarkersForTests);
            }
            Assert(guide != null && !guide.IsDisposed && guide.Visible,
                "o host real não abriu o guia: " + FormField<TextLabel>(form, "lblInfo").Text);
            Assert(FormField<ManualPreparationTicket>(form, "_preparation") != null, "o host abriu sem sessão de confirmação");
            Equal(0, PreparationRunningCount3525(form), "o host iniciou um Player ao apresentar o guia");
            Assert(!FormField<bool>(form, "_recording"), "o host iniciou uma gravação ao preparar");
            Assert(!form.Visible, "a janela principal não mostrada foi aberta pelo guia");
            Equal(target.Handle, Native.GetForegroundWindow(), "a preparação real roubou o foco do alvo próprio");
            return guide;
        }

        private static void ClickPreparationHostButton3525(VisualReferenceOverlay guide, string field)
        {
            var button = (IconButton)typeof(ReferenceGuideBar).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(guide.BarForTests);
            Assert(button.Visible && button.Enabled, "a ação real não está disponível: " + field);
            IntPtr handle = button.Handle;
            Native.SendMessage(handle, 0x0201, (IntPtr)1, (IntPtr)(4 | (4 << 16)));
            Native.SendMessage(handle, 0x0202, IntPtr.Zero, (IntPtr)(4 | (4 << 16)));
        }

        private static void AssertPreparationHostClosed3525(MainForm form, Form target, VisualReferenceOverlay guide, double opacity)
        {
            AssertReferenceGuideReleased(guide, "preparação do host encerrada");
            Assert(FormField<VisualReferenceOverlay>(form, "_visualGuide") == null &&
                FormField<ManualPreparationTicket>(form, "_preparation") == null &&
                FormField<ManualPreparationTicket>(form, "_preparationPermit") == null, "fechar deixou guia ou autorização pendente no host");
            Equal(opacity, target.Opacity, "fechar o host deixou a janela própria transparente");
            Equal(0, PreparationRunningCount3525(form), "fechar ou recusar iniciou um Player");
            Assert(!FormField<bool>(form, "_recording"), "fechar ou recusar iniciou gravação");
            foreach (Form current in Application.OpenForms)
                Assert(!(current is VisualReferenceForm), "fechar preparação abriu o editor da foto por trás");
            Assert(!form.Visible, "encerrar guia mostrou a janela principal que não foi aberta no ensaio");
        }

        private static void TestPreparationHostDesktop3525()
        {
            WithReferenceDesktop(delegate(Form owner, Form target)
            {
                string path = null;
                bool quiet = ChromeForm.QuietForTests;
                var foreground = MainForm.ForegroundForTests;
                ResetFormState();
                try
                {
                    MainForm.ForegroundForTests = null;
                    WindowGeometrySnapshot geometry;
                    Assert(WindowGeometry.TryCapture(target.Handle, out geometry), "alvo próprio sem geometria para macro do host");
                    string executable = Native.ExePathOfProcess(Native.ProcessIdOfWindow(target.Handle));
                    var macro = new Macro {
                        Name = "host-guide-3525-" + Guid.NewGuid().ToString("N"), Target = "desktop", Kind = "steps",
                        AppName = "Janela própria do ensaio", AppProcess = Path.GetFileName(executable), AppExe = executable,
                        CoordinateMode = "client", Resolution = geometry.ClientBounds.Width + "x" + geometry.ClientBounds.Height,
                        WindowLeft = geometry.ClientBounds.Left, WindowTop = geometry.ClientBounds.Top,
                        WindowWidth = geometry.ClientBounds.Width, WindowHeight = geometry.ClientBounds.Height,
                        ShowGuideBeforePlay = true, VisualReference = ReferenceDesktopPicture(target)
                    };
                    macro.Steps.Add(new Step { X = geometry.ClientBounds.Left + 80, Y = geometry.ClientBounds.Top + 60,
                        X2 = geometry.ClientBounds.Left + 80, Y2 = geometry.ClientBounds.Top + 60, DelayAfterMs = 100 });
                    path = SaveMacro(macro, macro.Name);
                    ChromeForm.QuietForTests = true;
                    using (var form = new MainForm { Opacity = 0 })
                    {
                        // Materialize only this unshown main HWND before guide
                        // windows use ordinary visibility. Never show MainForm.
                        IntPtr ownHandle = form.Handle;
                        Assert(!form.Visible, "a criação do host mostrou a janela principal");
                        InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                        ChromeForm.QuietForTests = false;
                        double opacity = target.Opacity;
                        string original = File.ReadAllText(path);
                        var guide = OpenPreparationHostGuide3525(form, target);
                        Equal(ReferenceGuideMode.Both, guide.Mode, "foto válida do host não oferece Ambos");
                        Equal(0.0, target.Opacity, "a prova não atravessou a cortina real de preparação");
                        ClickPreparationHostButton3525(guide, "_close");
                        AssertPreparationHostClosed3525(form, target, guide, opacity);
                        Equal(original, File.ReadAllText(path), "cancelar preparação regravou o macro");

                        // An additional fixture brake guarantees no SendInput
                        // even if the document guard regresses: StartPlaying
                        // must refuse missing emergency registration before a
                        // Player starts. The exact cancellation status below
                        // prevents this brake from masking a broken guard.
                        var hotkeys = FormField<HotkeyManager>(form, "_hotkeys");
                        if (hotkeys != null) hotkeys.UnregisterAll();
                        guide = OpenPreparationHostGuide3525(form, target);
                        var external = Macro.Load(path); external.Steps[0].DelayAfterMs = 4321;
                        MacroLibrary.SaveOver(external, path);
                        string externalBytes = File.ReadAllText(path);
                        ClickPreparationHostButton3525(guide, "_start");
                        AssertPreparationHostClosed3525(form, target, guide, opacity);
                        Equal("Preparação cancelada", FormField<TextLabel>(form, "lblStatus").Text,
                            "confirmação não foi recusada pelo arquivo alterado");
                        Equal(externalBytes, File.ReadAllText(path), "a confirmação recusada sobrescreveu o arquivo externo");

                        external.VisualReference.ImageJpeg = "JPEG inválido preservado para diagnóstico";
                        MacroLibrary.SaveOver(external, path);
                        InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                        string invalidBytes = File.ReadAllText(path);
                        guide = OpenPreparationHostGuide3525(form, target);
                        Equal(ReferenceGuideMode.Steps, guide.Mode, "foto inválida bloqueou o guia de Passos do host real");
                        Assert(!guide.CanShow(ReferenceGuideMode.Image) && !guide.CanShow(ReferenceGuideMode.Both),
                            "host real deixou selecionar a foto inválida");
                        Equal(1, guide.StepsForTests.Count, "fallback do host perdeu os passos");
                        Equal(80, guide.StepsForTests[0].X, "host não normalizou o clique no fallback");
                        ClickPreparationHostButton3525(guide, "_close");
                        AssertPreparationHostClosed3525(form, target, guide, opacity);
                        Equal(invalidBytes, File.ReadAllText(path), "visualizar fallback descartou a foto inválida do arquivo");
                    }
                }
                finally
                {
                    ChromeForm.QuietForTests = quiet;
                    MainForm.ForegroundForTests = foreground;
                    if (path != null && File.Exists(path)) File.Delete(path);
                    ResetFormState();
                }
            });
        }

        private static readonly Point[] GuidePhotoSamples3525 = {
            new Point(24, 24), new Point(1341, 24), new Point(24, 680),
            new Point(1341, 680), new Point(683, 352)
        };
        private static readonly Point[] GuideMarkerPoints3525 = {
            new Point(80, 80), new Point(1285, 80), new Point(80, 624),
            new Point(1285, 624), new Point(683, 430)
        };

        private static void PrepareLargeGuideTarget3525(Form target)
        {
            var screen = Screen.PrimaryScreen.Bounds;
            Assert(screen.Width >= 1366 && screen.Height >= 705,
                "esta prova exige uma tela física com pelo menos 1366x705; não foi verificada em uma miniatura");
            target.Bounds = new Rectangle(screen.Left + (screen.Width - 1366) / 2,
                screen.Top + Math.Min(23, screen.Height - 705), 1366, 705);
            target.Update(); RequireReferenceForeground(target);
            WindowGeometrySnapshot geometry;
            Assert(WindowGeometry.TryCapture(target.Handle, out geometry), "janela grande sem geometria");
            Equal(new Size(1366, 705), geometry.ClientBounds.Size, "a fixture não tem o tamanho real informado");
        }

        private static VisualReference LargeGuidePicture3525(Form target)
        {
            string process = Path.GetFileName(Native.ExePathOfProcess(Native.ProcessIdOfWindow(target.Handle)));
            using (var bitmap = new Bitmap(1366, 705))
            {
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.FromArgb(204, 38, 55));
                    using (var b = new SolidBrush(Color.FromArgb(235, 190, 35))) g.FillRectangle(b, 0, 0, 260, 190);
                    using (var b = new SolidBrush(Color.FromArgb(35, 220, 65))) g.FillRectangle(b, 1106, 0, 260, 190);
                    using (var b = new SolidBrush(Color.FromArgb(235, 90, 175))) g.FillRectangle(b, 0, 515, 260, 190);
                    using (var b = new SolidBrush(Color.FromArgb(30, 205, 225))) g.FillRectangle(b, 1106, 515, 260, 190);
                    using (var b = new SolidBrush(Color.FromArgb(240, 235, 190))) g.FillRectangle(b, 553, 257, 260, 190);
                }
                return VisualReference.FromBitmap(bitmap, process, "Foto inteira sintética 1366x705, sem jogo");
            }
        }

        private static List<Step> LargeGuideSteps3525()
        {
            var result = new List<Step>();
            foreach (var p in GuideMarkerPoints3525) result.Add(new Step { X = p.X, Y = p.Y, X2 = p.X, Y2 = p.Y });
            return result;
        }

        private static VisualReferenceOverlay OpenLargeGuide3525(Form owner, Form target, VisualReference reference, ReferenceGuideMode mode)
        {
            var guide = VisualReferenceOverlay.ShowGuide(owner, reference, LargeGuideSteps3525(), target.Handle,
                new Size(1366, 705), Theme.Preset("Escuro"), mode);
            TrackReferenceDesktop(guide); TrackReferenceDesktop(guide.BarForTests); TrackReferenceDesktop(guide.MarkersForTests);
            WindowGeometrySnapshot geometry;
            Assert(WindowGeometry.TryCapture(target.Handle, out geometry), "alvo grande sem geometria após abrir");
            // No PumpFor, move or second follow tick before these assertions:
            // initial Show must already cover the whole recorded client.
            Equal(geometry.ClientBounds, guide.Bounds, "primeira abertura deixou a foto pequena ou deslocada");
            Native.RECT native;
            Assert(Native.GetWindowRect(guide.Handle, out native), "camada inicial sem retângulo nativo");
            Equal(geometry.ClientBounds, Rectangle.FromLTRB(native.Left, native.Top, native.Right, native.Bottom),
                "retângulo nativo da foto difere da área inteira do jogo");
            Equal(new Size(1366, 705), guide.ClientSize, "cliente nativo da foto está recortando a imagem");
            Assert(guide.Visible && !guide.IsDisposed && !Native.IsCloaked(guide.Handle), "foto inicial não ficou realmente visível");
            Equal(target.Handle, Native.GetForegroundWindow(), "guia grande roubou foco do alvo");
            return guide;
        }

        private static Bitmap LargeGuideScreen3525(Form target, VisualReferenceOverlay guide)
        {
            // The toolbar necessarily overlaps an upper corner on a 1366x768
            // monitor. Hide only that owned test window for this synchronous
            // snapshot; no message pump runs here, and the normal next follow
            // tick displays it again. Photo and markers remain untouched.
            guide.BarForTests.Hide(); guide.Update(); guide.MarkersForTests.Update();
            Native.TryDwmFlush();
            return ReferenceDesktopScreen(target);
        }

        private static int GuideColorDistance3525(Color a, Color b)
        { return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B); }

        private static void AssertFullGuidePhoto3525(Bitmap visible, Bitmap baseline, Bitmap decoded, int percent, string context)
        {
            foreach (var point in GuidePhotoSamples3525)
            {
                var bg = baseline.GetPixel(point.X, point.Y); var photo = decoded.GetPixel(point.X, point.Y);
                var expected = Color.FromArgb((photo.R * percent + bg.R * (100 - percent)) / 100,
                    (photo.G * percent + bg.G * (100 - percent)) / 100,
                    (photo.B * percent + bg.B * (100 - percent)) / 100);
                var actual = visible.GetPixel(point.X, point.Y);
                Assert(GuideColorDistance3525(actual, expected) <= 32,
                    context + ": foto ausente/recortada no ponto " + point + "; esperado=" + expected + ", recebido=" + actual);
                Assert(GuideColorDistance3525(actual, bg) > 60,
                    context + ": controle positivo não distingue foto e fundo no ponto " + point);
            }
        }

        private static void SaveLargeGuideQa3525(Bitmap picture, string suffix)
        {
            string directory = Environment.GetEnvironmentVariable("MT_GUIDE_QA_DIR");
            if (string.IsNullOrEmpty(directory)) return;
            Directory.CreateDirectory(directory);
            picture.Save(Path.Combine(directory, "desktop-3525-" + suffix + ".png"));
        }

        private static void TestGuideFullPhoto3525()
        {
            WithReferenceDesktop(delegate(Form owner, Form target)
            {
                PrepareLargeGuideTarget3525(target);
                VisualReferenceOverlay.ExcludeForTests = delegate { return false; };
                var reference = LargeGuidePicture3525(target);
                using (var decoded = reference.Decode())
                using (var baseline = ReferenceDesktopScreen(target))
                {
                    foreach (var mode in new[] { ReferenceGuideMode.Image, ReferenceGuideMode.Both })
                    {
                        RequireReferenceForeground(target);
                        var guide = OpenLargeGuide3525(owner, target, reference, mode);
                        try
                        {
                            guide.SetOpacity(70);
                            using (var visible = LargeGuideScreen3525(target, guide))
                            {
                                AssertFullGuidePhoto3525(visible, baseline, decoded, 70, "primeira abertura " + mode);
                                SaveLargeGuideQa3525(visible, "abertura-" + mode);
                            }
                            foreach (var nextMode in new[] { ReferenceGuideMode.Steps, ReferenceGuideMode.Image, ReferenceGuideMode.Both })
                            {
                                Assert(guide.SetMode(nextMode), "modo grande recusado: " + nextMode);
                                PumpFor(120); guide.SetOpacity(70);
                                if (nextMode != ReferenceGuideMode.Steps)
                                    using (var visible = LargeGuideScreen3525(target, guide))
                                        AssertFullGuidePhoto3525(visible, baseline, decoded, 70, "alternância " + nextMode);
                                Equal(target.Handle, Native.GetForegroundWindow(), "alternância grande roubou foco");
                            }
                        }
                        finally { guide.Close(); guide.Dispose(); }
                        AssertReferenceGuideReleased(guide, "foto grande encerrada");
                    }
                }
            });
        }

        private static void AssertGuideMarker3525(Bitmap visible, Bitmap withoutMarker, int index, bool expected, string context)
        {
            var p = GuideMarkerPoints3525[index];
            int difference = GuideColorDistance3525(visible.GetPixel(p.X + 8, p.Y), withoutMarker.GetPixel(p.X + 8, p.Y));
            Assert(expected ? difference > 45 : difference <= 8,
                context + ": marcador " + (index + 1) + (expected ? " não aparece" : " continua aparecendo") + "; diferença=" + difference);
        }

        private static void TestGuideFullMarkers3525()
        {
            WithReferenceDesktop(delegate(Form owner, Form target)
            {
                PrepareLargeGuideTarget3525(target);
                VisualReferenceOverlay.ExcludeForTests = delegate { return false; };
                var guide = OpenLargeGuide3525(owner, target, LargeGuidePicture3525(target), ReferenceGuideMode.Both);
                try
                {
                    foreach (int opacity in new[] { 10, 70 })
                    {
                        guide.SetMode(ReferenceGuideMode.Image); guide.SetOpacity(opacity); PumpFor(40);
                        using (var imageOnly = LargeGuideScreen3525(target, guide))
                        {
                            guide.SetMode(ReferenceGuideMode.Both); guide.SetAllSteps(true); PumpFor(40);
                            Equal(1.0, guide.MarkersForTests.Opacity, "opacidade da foto enfraqueceu a camada dos números");
                            using (var both = LargeGuideScreen3525(target, guide))
                            {
                                for (int i = 0; i < GuideMarkerPoints3525.Length; i++) AssertGuideMarker3525(both, imageOnly, i, true, "Ambos a " + opacity + "%");
                                SaveLargeGuideQa3525(both, "Ambos-" + opacity);
                            }
                            guide.SelectStep(3); PumpFor(40);
                            using (var selected = LargeGuideScreen3525(target, guide))
                                for (int i = 0; i < GuideMarkerPoints3525.Length; i++) AssertGuideMarker3525(selected, imageOnly, i, i == 3, "somente passo inferior direito");
                        }
                    }
                    guide.SetMode(ReferenceGuideMode.Steps); guide.SetAllSteps(true); PumpFor(40);
                    using (var stepsOnly = LargeGuideScreen3525(target, guide))
                    {
                        // A passive preview must show markers over the live game,
                        // not an opaque replacement of the game with the photo.
                        foreach (var p in GuidePhotoSamples3525)
                            Assert(GuideColorDistance3525(stepsOnly.GetPixel(p.X, p.Y), target.BackColor) <= 8, "modo Passos ainda mostra a foto");
                        SaveLargeGuideQa3525(stepsOnly, "Passos");
                    }
                    PumpFor(120);
                    var button = (IconButton)typeof(ReferenceGuideBar).GetField("_both", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(guide.BarForTests);
                    int clicks = 0; EventHandler clicked = delegate { clicks++; };
                    button.Click += clicked;
                    try { Native.SendMessage(button.Handle, 0x0201, (IntPtr)1, (IntPtr)(4 | (4 << 16))); }
                    finally { Native.SendMessage(button.Handle, 0x0202, IntPtr.Zero, (IntPtr)(4 | (4 << 16))); button.Click -= clicked; }
                    PumpFor(25);
                    Equal(1, clicks, "botão nativo Ambos não respondeu");
                    Equal(ReferenceGuideMode.Both, guide.Mode, "clique nativo não mudou para Ambos");
                    Equal(target.Handle, Native.GetForegroundWindow(), "barra do guia grande roubou foco");
                    Equal((IntPtr)(-1), Native.SendMessage(guide.MarkersForTests.Handle, 0x0084, IntPtr.Zero, IntPtr.Zero), "marcadores grandes bloqueiam o jogo");
                }
                finally { guide.Close(); guide.Dispose(); }
                AssertReferenceGuideReleased(guide, "marcadores grandes encerrados");
            });
        }

        private static void TestCombinedReferenceDesktop3523()
        {
            WithReferenceDesktop(delegate(Form owner, Form target)
            {
                using (var baseline = ReferenceDesktopScreen(target))
                {
                    VisualReferenceOverlay.ExcludeForTests = delegate { return false; };
                    var guide = OpenReferenceDesktopGuide(owner, target, true);
                    foreach (var mode in new[] { ReferenceGuideMode.Image, ReferenceGuideMode.Both, ReferenceGuideMode.Steps })
                    {
                        Assert(guide.SetMode(mode), "modo recusado na janela real: " + mode);
                        PumpFor(60); Native.TryDwmFlush();
                        Equal(target.Handle, Native.GetForegroundWindow(), "trocar modo roubou foco");
                        var modeButton = (IconButton)typeof(ReferenceGuideBar).GetField("_steps", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(guide.BarForTests);
                        typeof(IconButton).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(modeButton,
                            new object[] { new MouseEventArgs(MouseButtons.Left, 1, 4, 4, 0) });
                        typeof(IconButton).GetMethod("OnMouseUp", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(modeButton,
                            new object[] { new MouseEventArgs(MouseButtons.Left, 1, 4, 4, 0) });
                        PumpFor(25);
                        Equal(target.Handle, Native.GetForegroundWindow(), "pressionar botão da barra roubou foco");
                        if (mode != ReferenceGuideMode.Image)
                        {
                            var markers = guide.MarkersForTests;
                            Assert(markers.Visible && !markers.Editing && !Native.IsCloaked(markers.Handle), "marcadores não estão realmente visíveis/passivos");
                            Equal((IntPtr)(-1), Native.SendMessage(markers.Handle, 0x0084, IntPtr.Zero, IntPtr.Zero), "marcadores interceptam cliques");
                            Equal((IntPtr)Native.MA_NOACTIVATE, Native.SendMessage(markers.Handle, Native.WM_MOUSEACTIVATE, IntPtr.Zero, IntPtr.Zero), "marcadores ativam sua janela");
                            guide.SetOpacity(10); Equal(1.0, markers.Opacity, "opacidade da foto enfraqueceu números");
                        }
                        using (var visible = ReferenceDesktopScreen(target))
                        {
                            if (mode == ReferenceGuideMode.Steps)
                            {
                                var a = baseline.GetPixel(90, 60); var b = visible.GetPixel(90, 60);
                                Assert(Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) > 40,
                                    "controle positivo não enxergou marcador da camada Passos");
                            }
                            string qa = Environment.GetEnvironmentVariable("MT_GUIDE_QA_DIR");
                            if (!string.IsNullOrEmpty(qa)) { Directory.CreateDirectory(qa); visible.Save(Path.Combine(qa, "desktop-" + mode + ".png")); }
                        }
                    }
                    guide.Close(); guide.Dispose(); AssertReferenceGuideReleased(guide, "modos encerrados");
                    VisualReferenceOverlay.ExcludeForTests = null; RequireReferenceForeground(target);
                    var excluded = OpenReferenceDesktopGuide(owner, target, true);
                    Assert(excluded.ExcludedFromCapture, "exclusão de uma das camadas foi recusada");
                    foreach (var mode in new[] { ReferenceGuideMode.Both, ReferenceGuideMode.Steps })
                    {
                        excluded.SetMode(mode); PumpFor(60); Native.TryDwmFlush();
                        using (var clean = ReferenceDesktopScreen(target))
                            Assert(ReferenceDesktopPixelDifference(baseline, clean) <= 6, "camadas do visualizador contaminaram a captura: " + mode);
                    }
                    excluded.Close(); excluded.Dispose(); AssertReferenceGuideReleased(excluded, "camadas excluídas encerradas");
                }
            });
        }

        private static void TestGuideNativeButtons3523()
        {
            WithReferenceDesktop(delegate(Form owner, Form target)
            {
                var guide = OpenReferenceDesktopGuide(owner, target, true);
                foreach (string name in new[] { "_image", "_steps", "_both", "_less", "_more", "_scope" })
                {
                    var button = (IconButton)typeof(ReferenceGuideBar).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(guide.BarForTests);
                    Assert(button.Visible && button.Enabled, "controle indisponível no ensaio: " + name);
                    int clicks = 0; EventHandler clicked = delegate { clicks++; };
                    button.Click += clicked;
                    try
                    {
                        Native.SendMessage(button.Handle, 0x0201, (IntPtr)1, (IntPtr)(4 | (4 << 16)));
                    }
                    finally { Native.SendMessage(button.Handle, 0x0202, IntPtr.Zero, (IntPtr)(4 | (4 << 16))); button.Click -= clicked; }
                    PumpFor(25);
                    Equal(target.Handle, Native.GetForegroundWindow(), "clique nativo tirou foco do alvo: " + name);
                    Equal(1, clicks, "botão passivo deixou de disparar Click: " + name);
                    Assert(!guide.IsDisposed, "clique na barra encerrou o guia: " + name);
                }
                guide.Close(); guide.Dispose(); AssertReferenceGuideReleased(guide, "cliques nativos encerrados");
            });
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
