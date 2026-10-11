using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunClosure341Tests()
        {
            Run("3.4.1: integração: tecla sem vínculo é recusada antes de adotar janela", TestUnboundKeys341);
            Run("3.4.1: integração: gravação impossível avisa e preserva macro e arquivo", TestImpossibleTake341);
            Run("3.4.1: fechamento A7: fixture ADB inicializa todos os locks e teclas", TestAdbFixture341);
            Run("3.4.1: fechamento A8: fixture recusa atalho comum antes de registrar", TestHotkeyFixture341);
            Run("3.4.1: fechamento A6: manual explicita falhas e limites sem prometer soltura infalível", TestManualLimits341);
        }

        // Validate BEFORE handing the settings to a window that can register
        // them. A mutation of the fixture cannot reserve a typing key globally.
        private static Hotkey[] RecordingFixtureKeys341()
        {
            var keys = new[] {
                new Hotkey(Native.MOD_CONTROL | Native.MOD_SHIFT, Keys.F9),
                new Hotkey(Native.MOD_CONTROL | Native.MOD_SHIFT, Keys.F10),
                new Hotkey(Native.MOD_CONTROL | Native.MOD_SHIFT, Keys.F11) };
            foreach (var key in keys) ValidateFixtureKey341(key);
            return keys;
        }

        private static void ValidateFixtureKey341(Hotkey key)
        {
            if (key.Modifiers != (Native.MOD_CONTROL | Native.MOD_SHIFT) ||
                key.Key < (int)Keys.F9 || key.Key > (int)Keys.F11)
                throw new InvalidOperationException("Atalho inseguro no fixture: " + key.Display());
        }

        private static void TestHotkeyFixture341()
        {
            var keys = RecordingFixtureKeys341();
            Equal(3, keys.Length, "faltam atalhos do fixture");
            for (int i = 0; i < keys.Length; i++)
            {
                Equal((int)Keys.F9 + i, keys[i].Key, "fixture mudou para tecla não reservada");
                Equal(Native.MOD_CONTROL | Native.MOD_SHIFT, keys[i].Modifiers, "modificadores inseguros");
            }
            bool refused = false;
            try { ValidateFixtureKey341(new Hotkey(Native.MOD_SHIFT, Keys.S)); }
            catch (InvalidOperationException) { refused = true; }
            Assert(refused, "Shift+S alcançaria o registro global");
        }

        private static void TestAdbFixture341()
        {
            var adb = UninitializedAdb();
            foreach (string name in new[] { "_gate", "_shellGate", "_keyGate", "_keyStateGate", "_keysDown", "_keysConfirmed" })
                Assert(typeof(Adb).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(adb) != null,
                       "fixture sem construtor deixou " + name + " nulo");
            adb.Dispose();
        }

        private static void TestManualLimits341()
        {
            string project = Directory.GetParent(Directory.GetParent(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')).FullName).FullName;
            string manual = File.ReadAllText(Path.Combine(project, "LEIA-ME.txt"));
            StringContains(manual, "não é garantia sobre qualquer gravador", "promessa de captura sem limite documentado");
            StringContains(manual, "Se o Windows ou Android recusarem a soltura", "falha de soltura não foi explicada");
            StringContains(manual, "Teclas no PC exigem um macro vinculado", "janela autorizada não foi explicada");
            StringContains(manual, "gravação NÃO substitui o macro anterior", "recusa do formato não foi explicada");
            StringContains(manual, "Se o Windows recusar manter o PC acordado", "falha de energia não foi explicada");
            StringContains(manual, "Uma tecla rápida e isolada", "toque isolado foi confundido com combinação curta");
            StringContains(manual, "mesmo por pouco tempo", "combinação curta não foi explicada");
            Assert(!manual.Contains("Parar o macro solta tudo na hora"), "manual ainda promete soltura infalível");
            Assert(!manual.Contains("- O PC NÃO SUSPENDE"), "manual ainda promete suspensão impossível");
        }

        private static void TestUnboundKeys341()
        {
            ResetFormState();
            try
            {
                MacroLibrary.Ensure();
                var macro = new Macro { Target = "desktop", Resolution = "1366x768" };
                macro.Steps.Add(KeyStep('W', 0x11, StepKind.Tap, 100));
                string path = MacroLibrary.Save(macro, "tecla sem janela 341");
                using (var form = new MainForm())
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    InvokeForm(form, "SwitchMacroMode", new[] { typeof(string) }, "desktop");
                    InvokeForm(form, "StartPlaying", new[] { typeof(int) }, 0);
                    StringContains(FormField<Control>(form, "lblStatus").Text, "precisam de uma janela", "tecla sem vínculo alcançou outro caminho");
                    object slot = FormField<Array>(form, "_slots").GetValue(0);
                    Assert(!(bool)slot.GetType().GetField("Running").GetValue(slot), "macro sem vínculo começou");
                    Equal(IntPtr.Zero, (IntPtr)slot.GetType().GetField("TargetWindow").GetValue(slot), "adotou janela não autorizada");
                }
            }
            finally { ResetFormState(); }
        }

        private static void TestImpossibleTake341()
        {
            ResetFormState();
            try
            {
                MacroLibrary.Ensure();
                string path = MacroLibrary.Save(StepsMacro("Preservar 341", "desktop"), "preservar 341");
                string originalFile = File.ReadAllText(path);
                using (var stage = new RecorderStage())
                using (var form = new MainForm())
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    InvokeForm(form, "SwitchMacroMode", new[] { typeof(string) }, "desktop");
                    var macroProperty = typeof(MainForm).GetProperty("_macro", BindingFlags.Instance | BindingFlags.NonPublic);
                    var original = (Macro)macroProperty.GetValue(form, null);
                    string originalSteps = Describe(original.Steps);
                    InvokeForm(form, "StartRecording", new Type[0]);
                    var recorder = FormField<Recorder>(form, "_recorder");
                    stage.Now = 100; Click(recorder, Native.WM_LBUTTONDOWN, 100, 100);
                    stage.Now = 150; Click(recorder, Native.WM_LBUTTONUP, 100, 100);
                    stage.Front = FakeGame; stage.Now = 200; recorder.CheckFront();
                    stage.Now = 300; stage.Key(recorder, 'W', 0x11, true);
                    stage.Now = 400; Click(recorder, Native.WM_LBUTTONDOWN, 200, 200);
                    stage.Now = 700; stage.Key(recorder, 'W', 0x11, false);
                    stage.Now = 1400; Click(recorder, Native.WM_LBUTTONUP, 200, 200);
                    InvokeForm(form, "StopRecording", new Type[0]);
                    StringContains(FormField<Control>(form, "lblStatus").Text, "não salva", "montagem impossível não avisou");
                    StringContains(FormField<Control>(form, "lblInfo").Text, "anterior foi preservado", "não explicou a preservação");
                    Equal(originalSteps, Describe(((Macro)macroProperty.GetValue(form, null)).Steps), "macro em memória foi substituído");
                    Equal(originalFile, File.ReadAllText(path), "arquivo anterior foi sobrescrito");
                    Assert(!string.IsNullOrEmpty(recorder.BuildProblem), "motivo sumiu na integração");
                    var info = FormField<Control>(form, "lblInfo");
                    var tips = FormField<ToolTip>(form, "_tips");
                    StringContains(tips.GetToolTip(info), "anterior foi preservado", "motivo completo não está acessível");
                    info.Text = "Nova gravação salva.";
                    Equal("", tips.GetToolTip(info), "aviso antigo permaneceu no hover depois do sucesso");
                }
            }
            finally { ResetFormState(); }
        }
    }
}
