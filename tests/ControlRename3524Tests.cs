using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterControlRename3524Tests()
        {
            Run("3.5.24 renomear no Controle: Renomear atualiza arquivo, referências do fluxo, vaga e recentes", TestControlRenameSuccess3524);
            Run("3.5.24 renomear no Controle: lápis da segunda vaga renomeia apenas seu macro", TestControlRenameOtherSlot3524);
            Run("3.5.24 renomear no Controle: cancelar e nome vazio preservam arquivo e vaga", TestControlRenameCancel3524);
            Run("3.5.24 renomear no Controle: vazio, fluxo, gravação, execução e diálogo não permitem renomear", TestControlRenameGuards3524);
            Run("3.5.24 renomear no Controle: arquivo original bloqueado mantém nome e explica a falha", TestControlRenameReadFailure3524);
            Run("3.5.24 renomear no Controle: arquivo novo preso após mover não devolve a vaga ao nome removido", TestControlRenameReloadFailure3524);
            Run("Controle oferece cópia do backup sem recriar o original e abre Passos na cópia", TestControlRecovery3524);
        }

        private static string RenameStem3524() { return "control-rename-3524-" + Guid.NewGuid().ToString("N"); }

        // 3.6: with one macro there are no lines (and no pencil): Renomear is in the card's ⋯.
        private static void ClickRename3524(MainForm form, int index)
        {
            if (!OwnVisibleState(FormField<Control>(form, "cardSlots")))
            {
                ClickControl(FormField<IconButton>(form, "btnSlotMore"));
                ChooseInMenu3515(FormField<ContextMenuStrip>(form, "_fullMenu"), "rename", "o ⋯ do cartão");
                return;
            }
            var row = FormField<SlotRow>(form, index == 0 ? "slotRow0" : "slotRow1");
            IconButton pencil = null;
            foreach (Control child in Tree(row))
            {
                var button = child as IconButton;
                if (button != null && button.AccessibleName == "Renomear macro") { pencil = button; break; }
            }
            Assert(pencil != null && OwnVisibleState(pencil) && pencil.Enabled, "lápis não está disponível na vaga " + index);
            ClickControl(pencil);
        }

        private static void DeleteRenameFiles3524(params string[] paths)
        { foreach (string path in paths) if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); }

        private static void LoadRenameMacro3524(MainForm form, string path)
        { InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path); }

        private static void TestControlRenameSuccess3524()
        {
            string stem = RenameStem3524(), renamed = MacroLibrary.PathFor(stem + "-novo");
            string original = null, flowPath = null;
            try
            {
                var macro = ReferenceMacroFixture(); macro.Name = stem; macro.VisualReference = ReferenceFixtureForTests();
                original = SaveMacro(macro, stem);
                flowPath = FlowLibrary.Save(ReferenceFlowFixture(Path.GetFileName(original)), stem);
                var content = Macro.Load(original); content.Name = stem + "-novo";
                WithControl3517(false, delegate(MainForm form)
                {
                    LoadRenameMacro3524(form, original);
                    var settings = FormField<Settings>(form, "_settings");
                    settings.RecentMacros = new List<string> { original };
                    var slot = Slot(form, 0);
                    slot.GetType().GetField("Before").SetValue(slot, original);
                    slot.GetType().GetField("LastPc").SetValue(slot, original);
                    var seen = AnsweringTyped35("Renomear", stem + "-novo", delegate { ClickRename3524(form, 0); });
                    Assert(seen != null, "Renomear não abriu a pergunta com campo de nome");
                    Assert(!File.Exists(original) && File.Exists(renamed), "a renomeação não moveu o arquivo");
                    Equal(JsonCanon.OfText(ReferenceMacroSerializer(), content.ToJson()), JsonCanon.OfText(ReferenceMacroSerializer(), Macro.Load(renamed).ToJson()),
                        "renomear mudou passos, foto ou outra configuração do macro");
                    Equal(renamed, SlotString(slot, "Path"), "vaga ficou no caminho antigo");
                    Equal(stem + "-novo", ((Macro)slot.GetType().GetField("Macro").GetValue(slot)).Name, "nome em memória ficou antigo");
                    Equal(renamed, SlotString(slot, "Before"), "memória do modo ficou no caminho antigo");
                    Equal(renamed, SlotString(slot, "LastPc"), "último macro PC não seguiu a alteração");
                    Equal(renamed, settings.Slot1Path, "configuração da vaga ficou no nome antigo");
                    Assert(settings.RecentMacros.Count > 0 && settings.RecentMacros[0] == renamed, "recentes perderam o item renomeado");
                    Equal(renamed, Settings.Load().Slot1Path, "reabrir as configurações voltaria ao arquivo removido");
                    var flow = Flow.Load(flowPath);
                    Equal(Path.GetFileName(renamed), flow.Main, "início do fluxo não seguiu o macro");
                    Equal(Path.GetFileName(renamed), flow.FindReaction("reaction").Macro, "ação da reação não seguiu o macro");
                    Equal(Path.GetFileName(renamed), flow.FindNode("next").Macro, "nó do fluxo não seguiu o macro");
                    Equal("Macro renomeado", FormField<TextLabel>(form, "lblStatus").Text, "sucesso não apareceu");
                });
            }
            finally { DeleteRenameFiles3524(original, renamed, flowPath); ResetFormState(); }
        }

        private static void TestControlRenameOtherSlot3524()
        {
            string stem = RenameStem3524(), pc = null, emulator = null;
            string renamed = MacroLibrary.PathFor(stem + "-segundo-novo");
            try
            {
                var first = StepsMacro(stem + "-pc", "desktop");
                pc = SaveMacro(first, stem + "-pc");
                emulator = SaveMacro(StepsMacro(stem + "-emu", "emulator"), stem + "-emu");
                string firstBytes = File.ReadAllText(pc);
                WithControl3517(false, delegate(MainForm form)
                {
                    NoAdbCheck3518(form);
                    LoadRenameMacro3524(form, pc);
                    InvokeForm(form, "AddSecondSlot", new Type[0]);
                    LoadRenameMacro3524(form, emulator);
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    Equal(0, FormField<int>(form, "_sel"), "o ensaio não deixou a primeira vaga selecionada");
                    AnsweringTyped35("Renomear", stem + "-segundo-novo", delegate { ClickRename3524(form, 1); });
                    Equal(pc, SlotString(Slot(form, 0), "Path"), "lápis da segunda vaga renomeou a primeira");
                    Equal(firstBytes, File.ReadAllText(pc), "arquivo da primeira vaga foi alterado");
                    Equal(renamed, SlotString(Slot(form, 1), "Path"), "segunda vaga ficou no nome removido");
                    Equal(renamed, FormField<Settings>(form, "_settings").Slot2Path, "segunda vaga não foi persistida");
                    Equal(1, FormField<int>(form, "_sel"), "a renomeação não selecionou a vaga do lápis");
                });
            }
            finally { DeleteRenameFiles3524(pc, emulator, renamed); ResetFormState(); }
        }

        private static void TestControlRenameCancel3524()
        {
            string stem = RenameStem3524(), original = null;
            string unwanted = MacroLibrary.PathFor(stem + "-ignorado");
            try
            {
                original = SaveMacro(StepsMacro(stem, "desktop"), stem);
                string bytes = File.ReadAllText(original); DateTime write = File.GetLastWriteTimeUtc(original);
                WithControl3517(false, delegate(MainForm form)
                {
                    LoadRenameMacro3524(form, original);
                    foreach (var choice in new[] { new[] { "Cancelar", stem + "-ignorado" }, new[] { "Renomear", "" }, new[] { "Renomear", "   " } })
                    {
                        AnsweringTyped35(choice[0], choice[1], delegate { ClickRename3524(form, 0); });
                        Equal(original, SlotString(Slot(form, 0), "Path"), "cancelar/vazio mudou a vaga");
                        Equal(bytes, File.ReadAllText(original), "cancelar/vazio alterou o arquivo");
                        Equal(write, File.GetLastWriteTimeUtc(original), "cancelar/vazio regravou o arquivo");
                        Assert(!File.Exists(unwanted), "Cancelar criou um macro com o texto descartado");
                    }
                });
            }
            finally { DeleteRenameFiles3524(original, unwanted); ResetFormState(); }
        }

        private static void TestControlRenameGuards3524()
        {
            string stem = RenameStem3524(), original = null;
            try
            {
                original = SaveMacro(StepsMacro(stem, "desktop"), stem);
                WithControl3517(false, delegate(MainForm form)
                {
                    Assert(!form.CanRenameControlSlot(-1) && !form.CanRenameControlSlot(2), "índice inválido liberado");
                    Assert(!form.CanRenameControlSlot(0) && !form.CanRenameControlSlot(1), "vaga vazia/ausente liberada");
                    LoadRenameMacro3524(form, original);
                    Assert(form.CanRenameControlSlot(0), "macro parado e salvo recusado");
                    var slot = Slot(form, 0); var type = slot.GetType();
                    string bytes = File.ReadAllText(original);
                    var recording = typeof(MainForm).GetField("_recording", BindingFlags.Instance | BindingFlags.NonPublic);
                    var dialog = typeof(MainForm).GetField("_dialogOpen", BindingFlags.Instance | BindingFlags.NonPublic);
                    try
                    {
                        recording.SetValue(form, true);
                        Assert(!form.CanRenameControlSlot(0), "gravação liberou renomeação");
                        InvokeForm(form, "RenameControlSlot", new[] { typeof(int) }, 0);
                        recording.SetValue(form, false);
                        type.GetField("Running").SetValue(slot, true);
                        Assert(!form.CanRenameControlSlot(0), "execução liberou renomeação");
                        InvokeForm(form, "RenameControlSlot", new[] { typeof(int) }, 0);
                        type.GetField("Running").SetValue(slot, false);
                        dialog.SetValue(form, true);
                        Assert(!form.CanRenameControlSlot(0), "diálogo já aberto liberou outra renomeação");
                        InvokeForm(form, "RenameControlSlot", new[] { typeof(int) }, 0);
                        dialog.SetValue(form, false);
                        type.GetField("Flow").SetValue(slot, new Flow { Main = Path.GetFileName(original) });
                        type.GetField("FlowMainPath").SetValue(slot, original);
                        Assert(!form.CanRenameControlSlot(0), "fluxo foi tratado como macro simples");
                        InvokeForm(form, "RenameControlSlot", new[] { typeof(int) }, 0);
                    }
                    finally
                    {
                        recording.SetValue(form, false); dialog.SetValue(form, false);
                        type.GetField("Running").SetValue(slot, false);
                        type.GetField("Flow").SetValue(slot, null); type.GetField("FlowMainPath").SetValue(slot, "");
                    }
                    Equal(bytes, File.ReadAllText(original), "uma recusa alterou o macro");
                    Equal(original, SlotString(slot, "Path"), "uma recusa mudou o caminho da vaga");
                });
            }
            finally { DeleteRenameFiles3524(original); ResetFormState(); }
        }

        private static void TestControlRenameReadFailure3524()
        {
            string stem = RenameStem3524(), original = null, renamed = MacroLibrary.PathFor(stem + "-novo");
            int attempts = FileRetry.Attempts;
            try
            {
                original = SaveMacro(StepsMacro(stem, "desktop"), stem);
                string before = File.ReadAllText(original);
                WithControl3517(false, delegate(MainForm form)
                {
                    LoadRenameMacro3524(form, original); FileRetry.Attempts = 1;
                    using (var held = new FileStream(original, FileMode.Open, FileAccess.Read, FileShare.None))
                        AnsweringTyped35("Renomear", stem + "-novo", delegate { ClickRename3524(form, 0); });
                    Equal(original, SlotString(Slot(form, 0), "Path"), "falha de leitura mudou a vaga");
                    Equal(before, File.ReadAllText(original), "falha alterou o conteúdo original");
                    Assert(!File.Exists(renamed), "falha de leitura publicou outro arquivo");
                    Equal("Não consegui renomear", FormField<TextLabel>(form, "lblStatus").Text, "falha foi apresentada como sucesso");
                    Assert(!string.IsNullOrEmpty(FormField<TextLabel>(form, "lblInfo").Text), "falha não explicou motivo");
                });
            }
            finally { FileRetry.Attempts = attempts; DeleteRenameFiles3524(original, renamed); ResetFormState(); }
        }

        private static void TestControlRenameReloadFailure3524()
        {
            string stem = RenameStem3524(), original = null, renamed = MacroLibrary.PathFor(stem + "-novo");
            int attempts = FileRetry.Attempts; FileStream held = null;
            try
            {
                original = SaveMacro(StepsMacro(stem, "desktop"), stem);
                WithControl3517(false, delegate(MainForm form)
                {
                    LoadRenameMacro3524(form, original); FileRetry.Attempts = 1;
                    MainForm.AfterRenameForTests = delegate(string path) { held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None); };
                    try { AnsweringTyped35("Renomear", stem + "-novo", delegate { ClickRename3524(form, 0); }); }
                    finally { MainForm.AfterRenameForTests = null; if (held != null) { held.Dispose(); held = null; } }
                    Assert(!File.Exists(original) && File.Exists(renamed), "o rename não chegou à fronteira de releitura");
                    Equal(renamed, SlotString(Slot(form, 0), "Path"), "arquivo novo preso devolveu vaga ao caminho removido");
                    Equal(stem + "-novo", ((Macro)Slot(form, 0).GetType().GetField("Macro").GetValue(Slot(form, 0))).Name, "arquivo novo preso manteve nome velho em memória");
                    Equal(renamed, FormField<Settings>(form, "_settings").Slot1Path, "configuração guardou caminho removido");
                    SlotMacro(form, 0).CheckSource(renamed);
                    Assert(SlotMacro(form, 0).MatchesFile(renamed), "a vaga não recebeu a versão gravada");
                    DriveEditor(form, delegate(EditorForm editor) { editor.Close(); });
                    var external = Macro.Load(renamed);
                    external.Steps[0].X++;
                    external.Save(renamed);
                    Assert(!SlotMacro(form, 0).MatchesFile(renamed), "renomear deixou de perceber mudanças posteriores");
                });
            }
            finally { MainForm.AfterRenameForTests = null; if (held != null) held.Dispose(); FileRetry.Attempts = attempts; DeleteRenameFiles3524(original, renamed); ResetFormState(); }
        }

        private static void TestControlRecovery3524()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            string stem = RenameStem3524(), original = MacroLibrary.PathFor(stem), copy = null;
            string backup = original + "." + Guid.NewGuid().ToString("N") + ".recovery.bak";
            try
            {
                StepsMacro(stem, "desktop").Save(backup);
                byte[] before = File.ReadAllBytes(backup);
                Macro recovered = Macro.Load(original);
                Assert(recovered != null && recovered.IsRecovered && recovered.MatchesFile(backup), "a leitura perdeu a origem do backup");
                Assert(!File.Exists(original), "Load recriou o original sem confirmação");
                bool refused = false;
                try { recovered.Save(backup); } catch (InvalidDataException) { refused = true; }
                Assert(refused, "a gravação direta sobre o único backup foi permitida");
                var settings = new Settings { Migrated25 = true, Slot1Path = original, Target = "desktop", AlwaysOnTop = false, OpenMode = "last" };
                Assert(settings.Save(), "não consegui preparar a vaga recuperada");
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show(); PumpFor(100);
                    Assert(SlotMacro(form, 0).IsRecovered, "o Controle não reconheceu a recuperação");
                    Equal("Macro recuperado", FormField<TextLabel>(form, "lblStatus").Text, "faltou indicar o backup na abertura");
                    Assert(AnsweringTyped35("Cancelar", stem, delegate { InvokeForm(form, "OpenEditor", new Type[0]); }) != null,
                           "Passos não ofereceu uma cópia segura");
                    Assert(AnsweringTyped35("Cancelar", stem, delegate { InvokeForm(form, "BeginRecordFlow", new Type[0]); }) != null,
                           "Gravar de novo tentou ocupar o caminho original sem oferecer uma cópia");
                    Assert(!File.Exists(original) && SlotMacro(form, 0).IsRecovered, "cancelar alterou a vaga ou criou o original");
                    AnsweringTyped35("Duplicar", stem, delegate { InvokeForm(form, "SaveCopy", new Type[0]); });
                    copy = SelectedPath(form);
                    Assert(!SamePath35(copy, original) && !File.Exists(original), "a cópia ocupou o caminho do arquivo ausente");
                    Assert(!SlotMacro(form, 0).IsRecovered && SlotMacro(form, 0).MatchesFile(copy), "a vaga continuou vinculada ao backup");
                    Equal(copy, Settings.Load().Slot1Path, "a cópia não foi mantida para a próxima sessão");
                    Equal(recovered.Steps.Count, Macro.Load(copy).Steps.Count, "a cópia perdeu passos");
                    DriveEditor(form, delegate(EditorForm editor) { editor.Close(); });
                    Assert(BytesEqual(before, File.ReadAllBytes(backup)), "o backup foi substituído");
                    form.Hide();
                }
            }
            finally { DeleteRenameFiles3524(original, backup, copy); ResetFormState(); }
        }
    }
}
