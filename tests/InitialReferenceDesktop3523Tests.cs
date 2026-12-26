using System;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterInitialReferenceDesktop3523Tests()
        {
            RunReferenceDesktop("3.5.23 enquadramento inicial desktop real: temporizador conclui foto controlada antes de liberar relógio", TestInitialReferenceDesktopSuccess3523);
            RunReferenceDesktop("3.5.23 enquadramento inicial desktop real: falha de captura encerra preparação e preserva macro anterior", TestInitialReferenceDesktopFailure3523);
        }

        private static void SetInitialReferenceFormField3523(MainForm form, string name, object value)
        {
            var field = typeof(MainForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(field != null, "campo da preparação não encontrado: " + name);
            field.SetValue(form, value);
        }

        private static void TestInitialReferenceDesktopSuccess3523()
        { WithInitialReferenceDesktop3523(false); }
        private static void TestInitialReferenceDesktopFailure3523()
        { WithInitialReferenceDesktop3523(true); }

        // Consumer-boundary test: the real MainForm timer and Recorder run on
        // the UI thread, with a controlled photograph/failure. It does not
        // claim a real photograph: CleanGrab hides all test-process windows,
        // including the synthetic target. No mouse/key input is sent.
        private static void WithInitialReferenceDesktop3523(bool failCapture)
        {
            var savedCapture = MainForm.RecordingReferenceCaptureForTests;
            var savedPid = Recorder.PidForTests;
            var savedForeground = Recorder.ForegroundForTests;
            var savedDown = Recorder.KeyIsDownForTests;
            var savedKeyboardHook = Recorder.KeyHookForTests;
            var savedClock = Recorder.ClockForTests;
            bool savedQuiet = ChromeForm.QuietForTests;
            ResetFormState();
            try
            {
                WithReferenceDesktop(delegate(Form owner, Form target)
                {
                    MainForm main = null;
                    Recorder recorder = null;
                    try
                    {
                        // MainForm stays unshown and transparent. Only the
                        // explicitly registered fixture target may be visible;
                        // the global visibility guard is not relaxed for it.
                        ChromeForm.QuietForTests = true;
                        main = new MainForm { Opacity = 0 };
                        ChromeForm.QuietForTests = false;
                        var settings = FormField<Settings>(main, "_settings");
                        settings.ReferenceOnRecord = true;
                        settings.KeysOverlayRecord = false;
                        settings.CompactOnPlay = false;
                        var original = ReferenceMacroFixture();
                        original.VisualReference = ReferenceFixtureForTests();
                        var slot = Slot(main, 0);
                        slot.GetType().GetField("Macro").SetValue(slot, original);
                        string originalSignature = original.ToJson();

                        long clock = 0;
                        uint syntheticPid = 4000000001u;
                        Recorder.PidForTests = delegate(IntPtr hwnd) { return hwnd == target.Handle ? syntheticPid : 0u; };
                        Recorder.ForegroundForTests = delegate { return target.Handle; };
                        Recorder.KeyIsDownForTests = delegate { return false; };
                        Recorder.KeyHookForTests = new object();
                        Recorder.ClockForTests = delegate { return clock; };
                        recorder = FormField<Recorder>(main, "_recorder");
                        recorder.PrepareGameBeforeRecording = true;
                        int calls = 0; bool insideQueue = false;
                        MainForm.RecordingReferenceCaptureForTests = delegate(IntPtr hwnd)
                        {
                            Assert(!insideQueue, "foto executada dentro da seleção/Queue em vez do temporizador");
                            Equal(target.Handle, hwnd, "consumidor capturou janela diferente da escolhida");
                            Assert(recorder.PreparingGame, "gravação foi liberada antes da foto");
                            Equal(0L, recorder.ElapsedMs, "relógio começou durante a captura");
                            calls++;
                            if (failCapture) throw new InvalidOperationException("falha de captura controlada");
                            return ReferenceFixtureForTests();
                        };
                        RequireReferenceForeground(target);
                        Assert(recorder.StartDesktop(target.Handle, true), "gravador não iniciou no alvo próprio");
                        SetInitialReferenceFormField3523(main, "_recording", true);
                        clock = 2500;
                        insideQueue = true;
                        try { InvokeForm(main, "QueueRecordingReference", new Type[0]); }
                        finally { insideQueue = false; }
                        Equal(0, calls, "Queue executou captura sincronamente");
                        var pending = FormField<Timer>(main, "_recordingReferenceTimer");
                        Assert(pending != null && pending.Enabled, "consumidor não agendou o temporizador");
                        bool pendingDisposed = false;
                        pending.Disposed += delegate { pendingDisposed = true; };
                        PumpFor(250);
                        Equal(1, calls, "captura não ocorreu exatamente uma vez");
                        Assert(pendingDisposed && FormField<Timer>(main, "_recordingReferenceTimer") == null,
                            "captura deixou temporizador pendente");
                        Assert(!FormField<bool>(main, "_recordingReferenceBusy"), "captura deixou estado ocupado");
                        if (failCapture)
                        {
                            Assert(!FormField<bool>(main, "_recording") && !recorder.IsRecording,
                                "falha deixou gravação/preparação ativa");
                            Assert(FormField<VisualReference>(main, "_recordingReference") == null, "falha guardou foto parcial");
                            Assert(object.ReferenceEquals(original, slot.GetType().GetField("Macro").GetValue(slot)), "falha trocou objeto do macro anterior");
                            Equal(originalSignature, original.ToJson(), "falha alterou conteúdo/referência do macro anterior");
                            Assert(FormField<TextLabel>(main, "lblInfo").Text.Contains("falha de captura controlada"), "falha não informou a causa");
                            Assert(!recorder.CompleteGamePreparation(), "preparação falhada aceitou conclusão atrasada");
                        }
                        else
                        {
                            Assert(FormField<bool>(main, "_recording") && recorder.IsRecording && !recorder.PreparingGame,
                                "foto pronta não liberou gravação");
                            var photo = FormField<VisualReference>(main, "_recordingReference");
                            Assert(photo != null && photo.InvalidReason() == null, "consumidor perdeu a foto concluída");
                            Equal(0L, recorder.ElapsedMs, "tempo de preparação entrou depois da foto");
                            clock = 2750;
                            Equal(250L, recorder.ElapsedMs, "relógio não avançou depois da preparação");
                            Equal(originalSignature, original.ToJson(), "preparar foto modificou macro antes do término da gravação");
                            recorder.Stop();
                            SetInitialReferenceFormField3523(main, "_recording", false);
                        }
                        PumpFor(120);
                        Equal(1, calls, "temporizador voltou a capturar após terminar");
                        Assert(!main.Visible || main.Opacity == 0, "fixture tornou MainForm visível");
                    }
                    finally
                    {
                        if (recorder != null) recorder.Stop();
                        if (main != null)
                        {
                            SetInitialReferenceFormField3523(main, "_recording", false);
                            main.Dispose();
                        }
                    }
                });
            }
            finally
            {
                MainForm.RecordingReferenceCaptureForTests = savedCapture;
                Recorder.PidForTests = savedPid;
                Recorder.ForegroundForTests = savedForeground;
                Recorder.KeyIsDownForTests = savedDown;
                Recorder.KeyHookForTests = savedKeyboardHook;
                Recorder.ClockForTests = savedClock;
                ChromeForm.QuietForTests = savedQuiet;
                ResetFormState();
            }
        }
    }
}
