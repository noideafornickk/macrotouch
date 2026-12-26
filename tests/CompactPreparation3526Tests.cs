using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterCompactPreparation3526Tests()
        {
            Run("3.5.26 pílula: olho fica junto da tecla sem alterar Rodar, cabe em uma e duas linhas e em DPI", TestCompactPreparationGeometry3526);
            Run("3.5.26 pílula: olho abre preparação sem rodar e fica indisponível durante execução, gravação e diálogo", TestCompactPreparationActions3526);
            Run("3.5.26 pílula: olho da segunda linha prepara a vaga certa e desaparece no painel completo", TestCompactPreparationSecondSlot3526);
            Run("3.5.26 pílula: hover preserva a cortina do guia e retoma a opacidade depois do descarte", TestCompactPreparationHover3526);
        }

        private static void TestCompactPreparationHover3526()
        {
            WithControl3517(false, delegate(MainForm form)
            {
                var settings = FormField<Settings>(form, "_settings");
                settings.CompactOpacity = 37;
                InvokeForm(form, "EnterCompact", new Type[0]);
                var field = typeof(MainForm).GetField("_visualGuide", BindingFlags.Instance | BindingFlags.NonPublic);
                using (var guide = CombinedGuide(UiReference(), CombinedGuideSteps(), ReferenceGuideMode.Both))
                {
                    guide.Owner = form;
                    field.SetValue(form, guide);
                    form.Opacity = 0;
                    InvokeForm(form, "HoverTick", new Type[0]);
                    Equal(0.0, form.Opacity, "hover tornou a pílula visível por cima da preparação");
                    Assert(!guide.IsDisposed && !guide.Visible, "a fixture mostrou ou descartou o guia");
                    guide.Dispose();
                    double expected = form.Bounds.Contains(Cursor.Position) ? 1.0 : settings.CompactOpacity / 100.0;
                    InvokeForm(form, "HoverTick", new Type[0]);
                    Assert(Math.Abs(expected - form.Opacity) < 0.001, "hover não voltou à opacidade normal depois de fechar o guia");
                }
                field.SetValue(form, null);
                InvokeForm(form, "ExitCompact", new Type[0]);
            });
        }

        private static void TestCompactPreparationGeometry3526()
        {
            foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f }) AtReactionScale3514(scale, delegate
            {
                Func<int, int> px = delegate(int n) { return (int)Math.Round(n * scale); };
                foreach (bool two in new[] { false, true })
                foreach (bool key in new[] { false, true })
                {
                    var sample = new StripSample { Two = two };
                    for (int i = 0; i < (two ? 2 : 1); i++)
                    {
                        sample.Rows[i].Main = "Macro com nome comprido para conferir o espaço disponível";
                        sample.Rows[i].Key = key ? "Ctrl + Shift + F6" : "";
                    }
                    var before = StripScene.Of(sample, px);
                    for (int i = 0; i < (two ? 2 : 1); i++) sample.Rows[i].Preparation = true;
                    var scene = StripScene.Of(sample, px);
                    Equal(before.Size, scene.Size, "o atalho fez a pílula crescer sem necessidade");
                    for (int i = 0; i < (two ? 2 : 1); i++)
                    {
                        Equal(before.Keys[i], scene.Keys[i], "a tecla mudou de lugar");
                        Equal(before.Stops[i], scene.Stops[i], "Rodar mudou de lugar");
                        Assert(!scene.Preparations[i].IsEmpty && new Rectangle(Point.Empty, scene.Size).Contains(scene.Preparations[i]), "olho fora da pílula");
                        Assert(!scene.Preparations[i].IntersectsWith(scene.Stops[i]), "olho cobre Rodar");
                        if (key) Assert(scene.Preparations[i].Right <= scene.Keys[i].Left, "olho cobre a tecla");
                        Assert(scene.Mains[i].Right < scene.Preparations[i].Left, "nome cobre o olho");
                    }
                    sample.Rows[0].Running = true;
                    Assert(StripScene.Of(sample, px).Preparations[0].IsEmpty, "a prévia oferece preparar uma execução em andamento");
                }
            });
        }

        private static void TestCompactPreparationActions3526()
        {
            string path = null;
            try
            {
                path = SaveMacro(ReferenceMacroFixture(), "compact-guide-3526-" + Guid.NewGuid().ToString("N"));
                WithControl3517(false, delegate(MainForm form)
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    var eye = FormField<IconButton>(form, "btnCompactPrepare");
                    Assert(OwnVisibleState(eye) && eye.Enabled, "macro PC parado não oferece conferência");
                    var key = FormField<TextLabel>(form, "lblCompactKey");
                    var stop = FormField<IconButton>(form, "btnCompactStop");
                    int edge = key.Text.Length > 0 ? key.Left : stop.Left;
                    Assert(eye.Right <= edge && !eye.Bounds.IntersectsWith(stop.Bounds), "olho não respeita tecla e Rodar");
                    int presentations = 0;
                    form.PresentPreparationForTests = delegate(int index) { Equal(0, index, "olho escolheu outra vaga"); presentations++; };
                    ClickControl(eye); Equal(1, presentations, "olho não abre o mesmo caminho de preparação");
                    Assert(!(bool)Slot(form, 0).GetType().GetField("Running").GetValue(Slot(form, 0)), "olho iniciou macro");
                    SetRunning(form, 0, true);
                    Slot(form, 0).GetType().GetField("State").SetValue(Slot(form, 0), PlayerState.Paused);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    Assert(!OwnVisibleState(eye), "execução pausada permite editar sua preparação");
                    ClickControl(eye); Equal(1, presentations, "botão oculto ignora a guarda de execução");
                    SetRunning(form, 0, false);
                    var recording = typeof(MainForm).GetField("_recording", BindingFlags.Instance | BindingFlags.NonPublic);
                    var dialog = typeof(MainForm).GetField("_dialogOpen", BindingFlags.Instance | BindingFlags.NonPublic);
                    try
                    {
                        recording.SetValue(form, true); InvokeForm(form, "UpdateCompact", new Type[0]);
                        Assert(!OwnVisibleState(eye), "gravação deixou o olho ativo");
                        recording.SetValue(form, false); dialog.SetValue(form, true); InvokeForm(form, "UpdateCompact", new Type[0]);
                        Assert(!OwnVisibleState(eye), "modal deixou o olho ativo");
                        ClickControl(eye); Equal(1, presentations, "modal permite abrir outra preparação");
                    }
                    finally { recording.SetValue(form, false); dialog.SetValue(form, false); }
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    Assert(!OwnVisibleState(eye), "olho da pílula aparece no painel normal");
                });
            }
            finally { if (path != null && File.Exists(path)) File.Delete(path); ResetFormState(); }
        }

        private static void TestCompactPreparationSecondSlot3526()
        {
            string pc = null, emu = null;
            try
            {
                string stem = "compact-guide-two-3526-" + Guid.NewGuid().ToString("N");
                pc = SaveMacro(ReferenceMacroFixture(), stem + "-pc");
                emu = SaveMacro(StepsMacro(stem + "-emu", "emulator"), stem + "-emu");
                WithControl3517(false, delegate(MainForm form)
                {
                    NoAdbCheck3518(form);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, emu);
                    InvokeForm(form, "AddSecondSlot", new Type[0]);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, pc);
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    Assert(!OwnVisibleState(FormField<IconButton>(form, "btnCompactPrepare")), "emulador mostra preparação de tela PC");
                    var second = FormField<IconButton>(form, "btnCompactPrepare2");
                    Assert(OwnVisibleState(second) && second.Enabled, "vaga PC da segunda linha não tem olho");
                    int selected = -1; form.PresentPreparationForTests = delegate(int index) { selected = index; };
                    ClickControl(second);
                    Equal(1, selected, "olho da segunda linha abriu a primeira vaga");
                    Equal(1, FormField<int>(form, "_sel"), "a vaga preparada não foi selecionada");
                    Equal(pc, SlotString(Slot(form, 1), "Path"), "preparar alterou o arquivo da vaga");
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    Assert(!OwnVisibleState(second), "segunda linha deixou olho no painel normal");
                });
            }
            finally { if (pc != null && File.Exists(pc)) File.Delete(pc); if (emu != null && File.Exists(emu)) File.Delete(emu); ResetFormState(); }
        }
    }
}
