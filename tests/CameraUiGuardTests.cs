using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        // No handle is created and no game or operating-system hotkey is used.
        // The fake HotkeyManager's flags model RegisterHotKey failing when the
        // capture gives the emergency key back to Windows.
        private static void TestCameraHotkeysAfterCapture()
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var teach = typeof(MainForm).GetMethod("TeachCamera", flags);
            var capture = typeof(MainForm).GetMethod("RunCapture", flags, null,
                new[] { typeof(CaptureRequest), typeof(Macro), typeof(IList<Form>),
                        typeof(string).MakeByRefType() }, null);
            var keys = typeof(MainForm).GetMethod("CameraHotkeysReady", flags);
            Assert(teach != null && capture != null && keys != null,
                   "fronteira do ensino da câmera não encontrada");
            var il = teach.GetMethodBody().GetILAsByteArray();
            int captureAt = CameraCallAt(il, capture.MetadataToken, 0);
            Assert(captureAt >= 0, "Ensinar câmera não chama a captura real");
            Assert(CameraCallAt(il, keys.MetadataToken, 0) < captureAt &&
                   CameraCallAt(il, keys.MetadataToken, captureAt + 5) > captureAt,
                   "a tecla de emergência não é reconferida depois que a captura a desregistra");

            using (var form = new MainForm())
            {
                Assert(!form.IsHandleCreated, "fixture criaria uma tecla global real");
                var manager = new HotkeyManager(IntPtr.Zero);
                var managerFlags = BindingFlags.Instance | BindingFlags.NonPublic;
                var rec = typeof(HotkeyManager).GetField("_recordOn", managerFlags);
                var play = typeof(HotkeyManager).GetField("_playOn", managerFlags);
                var field = typeof(MainForm).GetField("_hotkeys", flags);
                var eligible = typeof(MainForm).GetMethod("CameraEligible", flags);
                Assert(rec != null && play != null && field != null, "fixture das teclas mudou");
                Assert(eligible != null, "portão da câmera não encontrado");
                field.SetValue(form, manager);
                try
                {
                    rec.SetValue(manager, true); play.SetValue(manager, true);
                    Assert((bool)keys.Invoke(form, new object[] { 0 }),
                           "fixture com ambas as teclas deveria estar pronta");
                    // RunCapture returned, but RegisterHotkeys lost emergency.
                    rec.SetValue(manager, false);
                    Assert(!(bool)keys.Invoke(form, new object[] { 0 }),
                           "calibração aceitaria a captura sem tecla de emergência");
                    var macro = new Macro {
                        Target = "desktop", Kind = "steps", CoordinateMode = "client",
                        AppProcess = "RobloxPlayerBeta.exe", WindowWidth = 1366,
                        WindowHeight = 705
                    };
                    macro.Steps.Add(new Step { KindValue = StepKind.Tap, X = 980, Y = 480 });
                    var eligibility = new object[] { 0, macro, true, null };
                    Assert(!(bool)eligible.Invoke(form, eligibility) &&
                           ((string)eligibility[3]).Contains("teclas"),
                           "o portão de ensino aceitou hotkey perdida após captura");
                    Assert(FormField<System.Threading.Tasks.Task>(form, "_cameraTask") == null,
                           "o portão de ensino criou trabalho sem emergência");
                    rec.SetValue(manager, true); play.SetValue(manager, false);
                    Assert(!(bool)keys.Invoke(form, new object[] { 0 }),
                           "calibração aceitaria Rodar sem tecla registrada");
                }
                finally
                {
                    rec.SetValue(manager, false); play.SetValue(manager, false);
                    field.SetValue(form, null);
                }
            }
        }

        // Private calls are `call` or `callvirt` followed by a metadata token.
        // The exact target token disambiguates them from other call sites.
        private static int CameraCallAt(byte[] il, int token, int from)
        {
            if (il == null) return -1;
            for (int i = Math.Max(0, from); i + 4 < il.Length; i++)
                if ((il[i] == 0x28 || il[i] == 0x6f) && BitConverter.ToInt32(il, i + 1) == token)
                    return i;
            return -1;
        }

        private static void TestCameraBusyUiGuards()
        {
            using (var form = new MainForm())
            {
                Assert(!form.IsHandleCreated, "fixture abriria a janela ou teclas reais");
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var busy = typeof(MainForm).GetField("_cameraBusy", flags);
                var generation = typeof(MainForm).GetField("_cameraGeneration", flags);
                var selected = typeof(MainForm).GetField("_sel", flags);
                var slots = FormField<Array>(form, "_slots");
                var first = slots.GetValue(0);
                var second = slots.GetValue(1);
                var macro = first.GetType().GetField("Macro").GetValue(first);
                var mode = FormField<Segmented>(form, "segWhere");
                int oldIndex = mode.SelectedIndex;
                int otherIndex = (oldIndex + 1) % mode.Items.Count;
                int oldGeneration = (int)generation.GetValue(form);
                busy.SetValue(form, true); // worker is waiting for the game
                try
                {
                    mode.SelectedIndex = otherIndex;
                    Equal(oldIndex, mode.SelectedIndex,
                          "Modo mudou durante um ajuste de câmera ativo");
                    Assert(ReferenceEquals(macro, first.GetType().GetField("Macro").GetValue(first)),
                           "Modo trocou o macro enquanto a câmera ainda podia girar");
                    Equal(oldGeneration, (int)generation.GetValue(form),
                          "Modo alterou a geração mas deixou o worker marcado como ativo");

                    // Programmatic callers must respect the same boundary as
                    // the visible selector (not just rely on its event).
                    InvokeForm(form, "SwitchMacroMode", new[] { typeof(string) },
                               oldIndex == 1 ? "emulator" : "desktop");
                    InvokeForm(form, "EnterAutoClickMode", new Type[0]);
                    Assert(ReferenceEquals(macro, first.GetType().GetField("Macro").GetValue(first)),
                           "uma chamada direta mudou o macro durante o giro");

                    InvokeForm(form, "AddSecondSlot", new Type[0]);
                    Assert(!(bool)second.GetType().GetField("Used").GetValue(second),
                           "a segunda vaga foi adicionada durante o giro");
                    Equal(0, (int)selected.GetValue(form),
                          "Adicionar 2ª vaga mudou a seleção durante o giro");
                    Assert(FormField<HotkeyManager>(form, "_hotkeys") == null,
                           "o teste acabou registrando teclas reais");
                }
                finally { busy.SetValue(form, false); }
            }
        }

    }
}
