using System;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterEditorGuideSave3525Tests()
        {
            Run("3.5.25 editor do guia: alteração externa durante os Passos não é sobrescrita", TestEditorExternalChange3525);
            Run("3.5.25 editor do guia: alteração externa durante a confirmação compartilhada não é sobrescrita", TestEditorSharedExternalChange3525);
            Run("3.5.25 editor do guia: salvar e cancelar preservam o contrato do editor existente", TestEditorOrdinarySave3525);
            Run("Editor: um fluxo ilegível não impede guardar uma cópia fora da Biblioteca", TestDraftWhenFlowUnreadable);
            Run("Editor: fechar com passos pendentes permite voltar e salvar uma cópia", TestCloseWithDraft);
        }

        private static void TestCloseWithDraft()
        {
            WithControl3517(false, delegate(MainForm form)
            {
                var draft = ClientMacro(EditorSaveStem3525(), 2);
                draft.Steps[0].X = 173;
                SetField(typeof(MainForm), form, "_stepDraft", draft);
                var closing = new FormClosingEventArgs(CloseReason.UserClosing, false);
                Action close = delegate { InvokeForm(form, "OnClosingForm", new[] { typeof(FormClosingEventArgs) }, closing); };
                Answering("Voltar", close);
                Assert(closing.Cancel && ReferenceEquals(draft, FormField<Macro>(form, "_stepDraft")),
                    "Voltar não manteve a janela e os passos pendentes");
                string copy = MacroLibrary.PathFor(MacroLibrary.UniqueName("Rascunho " + draft.Name, null));
                try
                {
                    closing = new FormClosingEventArgs(CloseReason.UserClosing, false);
                    Answering("Salvar cópia", close);
                    Assert(!closing.Cancel && FormField<Macro>(form, "_stepDraft") == null,
                        "salvar a cópia não liberou o fechamento");
                    Equal(173, Macro.Load(copy).Steps[0].X, "encerrar perdeu a edição");
                }
                finally { if (File.Exists(copy)) File.Delete(copy); }
            });
        }

        private static void TestDraftWhenFlowUnreadable()
        {
            string stem = EditorSaveStem3525(), copy = null;
            Directory.CreateDirectory(FlowLibrary.Dir);
            string blocked = Path.Combine(FlowLibrary.Dir, stem + FlowLibrary.Extension);
            try
            {
                File.WriteAllText(blocked, "{");
                var draft = ClientMacro(stem, 2);
                bool inLibrary;
                copy = MacroLibrary.SaveStepDraft(draft, out inLibrary);
                Assert(!inLibrary && Path.GetDirectoryName(copy) != MacroLibrary.Dir, "gravou no lugar de um vínculo desconhecido");
                Equal(draft.Steps[0].X, Macro.Load(copy).Steps[0].X, "cópia de rascunho não preservou os passos");
            }
            finally
            {
                if (File.Exists(blocked)) File.Delete(blocked);
                if (copy != null && File.Exists(copy)) File.Delete(copy);
            }
        }

        private static string EditorSaveStem3525() { return "editor-guide-save-3525-" + Guid.NewGuid().ToString("N"); }

        private static string SaveEditorMacro3525(string stem)
        {
            var macro = ReferenceMacroFixture();
            macro.Name = stem;
            macro.VisualReference = ReferenceFixtureForTests();
            macro.ShowGuideBeforePlay = true;
            return SaveMacro(macro, stem);
        }

        private static void EditFirstCoordinate3525(EditorForm editor, int x)
        {
            EditorField<StepList>(editor, "list").SelectedIndex = 0;
            EditorField<Stepper>(editor, "stX").Value = x;
            Equal(x, EditorField<Macro>(editor, "_macro").Steps[0].X, "campo não editou a cópia dos passos");
            Assert(editor.Changed, "a edição não marcou a cópia como alterada");
        }

        private static void SaveEditorDialog3525(EditorForm editor)
        {
            ClickControl(EditorField<IconButton>(editor, "btnClose"));
            Assert(editor.Accepted && editor.DialogResult == DialogResult.OK, "a fixture não confirmou Salvar no editor real");
        }

        private static string ExternalEditorChange3525(string path)
        {
            var external = Macro.Load(path);
            external.Steps[0].DelayAfterMs = 4321;
            MacroLibrary.SaveOver(external, path);
            return File.ReadAllText(path);
        }

        private static void AssertEditorExternalPreserved3525(MainForm form, string path, string external, int originalX)
        {
            Equal(external, File.ReadAllText(path), "Salvar substituiu a versão externa pelo snapshot do editor");
            Equal(4321, Macro.Load(path).Steps[0].DelayAfterMs, "alteração externa foi perdida");
            var slot = Slot(form, 0);
            var live = (Macro)slot.GetType().GetField("Macro").GetValue(slot);
            Equal(originalX, live.Steps[0].X, "recusar o salvamento alterou o macro em memória");
            Equal(path, SlotString(slot, "Path"), "recusa mudou a vaga para outro arquivo");
            Equal("Passos não salvos", FormField<TextLabel>(form, "lblStatus").Text, "recusa do arquivo alterado não apareceu");
            Assert(FormField<TextLabel>(form, "lblInfo").Text.IndexOf("mudou", StringComparison.OrdinalIgnoreCase) >= 0,
                "recusa não explica que o documento mudou");
            var draft = FormField<Macro>(form, "_stepDraft");
            Assert(draft != null && draft.Steps[0].X == 24, "a recusa perdeu os passos do editor");
            Answering("Voltar", delegate { InvokeForm(form, "OpenEditor", Type.EmptyTypes); });
            Assert(ReferenceEquals(draft, FormField<Macro>(form, "_stepDraft")), "voltar descartou o rascunho");
            string copy = MacroLibrary.PathFor(MacroLibrary.UniqueName("Rascunho " + draft.Name, null));
            try
            {
                Answering("Salvar cópia", delegate { InvokeForm(form, "OpenEditor", Type.EmptyTypes); });
                Assert(FormField<Macro>(form, "_stepDraft") == null, "a cópia já salva voltou a ser oferecida");
                Equal(24, Macro.Load(copy).Steps[0].X, "a cópia não recuperou a edição");
                Equal(external, File.ReadAllText(path), "recuperar rascunho substituiu o original");
                Equal(path, SlotString(slot, "Path"), "a cópia tomou o lugar do original");
            }
            finally { if (File.Exists(copy)) File.Delete(copy); }
        }

        private static void TestEditorExternalChange3525()
        {
            string path = null;
            try
            {
                path = SaveEditorMacro3525(EditorSaveStem3525());
                WithControl3517(false, delegate(MainForm form)
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    int originalX = Macro.Load(path).Steps[0].X;
                    string external = null;
                    DriveEditor(form, delegate(EditorForm editor)
                    {
                        EditFirstCoordinate3525(editor, 24);
                        external = ExternalEditorChange3525(path);
                        SaveEditorDialog3525(editor);
                    });
                    Assert(external != null, "a mudança externa não ocorreu dentro do editor");
                    AssertEditorExternalPreserved3525(form, path, external, originalX);
                });
            }
            finally { if (path != null && File.Exists(path)) File.Delete(path); ResetFormState(); }
        }

        private static void TestEditorSharedExternalChange3525()
        {
            string path = null, flowPath = null;
            try
            {
                string stem = EditorSaveStem3525();
                path = SaveEditorMacro3525(stem);
                flowPath = FlowLibrary.Save(new Flow { Name = stem, Main = Path.GetFileName(path) }, stem);
                string flowBefore = File.ReadAllText(flowPath);
                WithControl3517(false, delegate(MainForm form)
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    int originalX = Macro.Load(path).Steps[0].X;
                    string external = null, questionFailure = null;
                    bool sawSharedQuestion = false;
                    using (var watch = new System.Windows.Forms.Timer { Interval = 15 })
                    {
                        watch.Tick += delegate
                        {
                            ChoiceForm question = null;
                            foreach (Form candidate in Application.OpenForms)
                                if (candidate is ChoiceForm && candidate.Visible) { question = (ChoiceForm)candidate; break; }
                            if (question == null) return;
                            IconButton saveBoth = null;
                            foreach (Control control in Tree(question))
                            {
                                var button = control as IconButton;
                                if (button != null && button.Caption == "Salvar nos dois") { saveBoth = button; break; }
                            }
                            if (saveBoth == null) return;
                            watch.Stop(); sawSharedQuestion = true;
                            try
                            {
                                external = ExternalEditorChange3525(path);
                                ClickControl(saveBoth);
                            }
                            catch (Exception ex) { questionFailure = ex.Message; question.Close(); }
                        };
                        watch.Start();
                        try
                        {
                            DriveEditor(form, delegate(EditorForm editor)
                            {
                                EditFirstCoordinate3525(editor, 24);
                                SaveEditorDialog3525(editor);
                            });
                        }
                        finally { watch.Stop(); }
                    }
                    Assert(questionFailure == null, questionFailure);
                    Assert(sawSharedQuestion && external != null, "a alteração não ocorreu na confirmação real de macro compartilhado");
                    AssertEditorExternalPreserved3525(form, path, external, originalX);
                    Equal(flowBefore, File.ReadAllText(flowPath), "recusa de salvamento alterou o fluxo que usa o macro");
                });
            }
            finally
            {
                if (path != null && File.Exists(path)) File.Delete(path);
                if (flowPath != null && File.Exists(flowPath)) File.Delete(flowPath);
                ResetFormState();
            }
        }

        private static void TestEditorOrdinarySave3525()
        {
            string path = null;
            try
            {
                path = SaveEditorMacro3525(EditorSaveStem3525());
                WithControl3517(false, delegate(MainForm form)
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    DriveEditor(form, delegate(EditorForm editor)
                    {
                        EditFirstCoordinate3525(editor, 24);
                        SaveEditorDialog3525(editor);
                    });
                    var saved = Macro.Load(path);
                    Equal(24, saved.Steps[0].X, "salvamento normal do editor foi bloqueado");
                    Assert(saved.ShowGuideBeforePlay && saved.VisualReference != null, "editar os passos perdeu a preparação/foto do macro");
                    string beforeCancel = File.ReadAllText(path);
                    DriveEditor(form, delegate(EditorForm editor)
                    {
                        EditFirstCoordinate3525(editor, 35);
                        var question = Answering("Descartar", delegate { ClickControl(EditorField<IconButton>(editor, "btnCancel")); });
                        Assert(question != null, "Cancelar não confirmou o descarte da cópia editada");
                        Assert(!editor.Accepted && editor.DialogResult == DialogResult.Cancel, "Cancelar aceitou as edições");
                    });
                    Equal(beforeCancel, File.ReadAllText(path), "Cancelar gravou a alteração descartada");
                    Equal(24, ((Macro)Slot(form, 0).GetType().GetField("Macro").GetValue(Slot(form, 0))).Steps[0].X,
                        "Cancelar alterou o macro em memória");
                });
            }
            finally { if (path != null && File.Exists(path)) File.Delete(path); ResetFormState(); }
        }
    }
}
