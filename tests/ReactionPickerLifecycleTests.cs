using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static int FormPickerCount3511(Form form)
        {
            int count = 0;
            foreach (Control child in form.Controls) if (child is MacroPicker) count++;
            return count;
        }

        // 3.5.19: the list over a flow opens with that flow on top, a row that
        // only opens: the first row that is a macro (choosable).
        private static int FirstMacroRow3511(MacroPicker picker)
        {
            var shown = picker.ShownForTests;
            for (int i = 0; i < shown.Count; i++)
                if (!shown[i].Contains(" ›") && !shown[i].Contains(" ⌄") && !shown[i].EndsWith(" (cinza)")) return i;
            Assert(false, "a lista não tem macro para escolher: " + string.Join(" | ", shown.ToArray()));
            return -1;
        }

        private static MacroPicker[] OpenDraftPickers3511(MainForm form, ReactionEditor editor)
        {
            var macro = PageField<MacroField>(editor, "_macro");
            PageField<Segmented>(editor, "_do").SelectedIndex = 1;
            editor.Body.Reveal(macro); PumpFor(20);
            macro.OpenList(); PumpFor(20);
            Assert(macro.Picker.Visible && ReferenceEquals(form, macro.Picker.Parent), "Ação não abriu o picker na Form que sobrevive ao rascunho");
            macro.Picker.Close();
            CallHidden(editor, "OpenThenList"); PumpFor(20);
            Assert(editor.ThenPicker.Visible && ReferenceEquals(form, editor.ThenPicker.Parent), "Depois não abriu o picker na Form que sobrevive ao rascunho");
            Assert(!ReferenceEquals(macro.Picker, editor.ThenPicker), "Ação e Depois compartilharam um picker");
            return new[] { macro.Picker, editor.ThenPicker };
        }

        private static void AssertDraftPickersDisposed3511(MainForm form, ReactionEditor editor, MacroPicker[] pickers, int baseline, string action)
        {
            Assert(editor.IsDisposed, action + " deixou o editor antigo vivo");
            foreach (var picker in pickers)
            {
                Assert(picker.IsDisposed && picker.Parent == null && !picker.Visible, action + " deixou picker reparentado vivo/visível na Form");
                Assert(PageField<object>(picker, "_watch") == null, action + " conservou o filtro de cliques do picker");
                Assert(picker.ReturnFocus == null, action + " conservou alvo de foco descartado");
            }
            Equal(baseline, FormPickerCount3511(form), action + " aumentou a quantidade de pickers na Form");
        }

        private static void TestReactionPickerLifetime3511()
        {
            foreach (string action in new[] { "Cancelar", "Aplicar", "Trocar item" })
                WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
                {
                    int baseline = FormPickerCount3511(form);
                    var editor = InspectorEditor3511(page);
                    var pickers = OpenDraftPickers3511(form, editor);
                    Equal(baseline + 2, FormPickerCount3511(form), "os dois pickers não foram reparentados à Form");
                    // The action selector above may change the draft. Make its
                    // value unambiguous and resolve it through the actual UI.
                    DraftName3511(editor, "Picker encerrado " + action);
                    var before = new WorkspaceFiles3510();
                    if (action == "Cancelar") ClickControl(PageField<IconButton>(editor, "_cancel"));
                    else if (action == "Aplicar")
                    {
                        // Use a non-macro action so opening a list without a
                        // selection cannot make Apply fail validation.
                        PageField<Segmented>(editor, "_do").SelectedIndex = 2;
                        ClickControl(PageField<IconButton>(editor, "_ok"));
                    }
                    else Answering("Descartar rascunho", delegate { CallHidden(page, "ChooseReaction", flow.Reactions[1].Id); });
                    PumpFor(30);
                    AssertDraftPickersDisposed3511(form, editor, pickers, baseline, action);
                    Assert(!form.IsDisposed && form.IsHandleCreated, action + " fechou a Form em vez de encerrar os pickers");
                    if (action != "Aplicar") before.Unchanged(action + " com picker aberto");
                    else Equal("Picker encerrado Aplicar", Flow.Load(path).FindReaction(editor.Working.Id).Name, "Aplicar não conservou a edição");
                });
        }

        private static void TestReactionPickerCallbacks3511()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                int baseline = FormPickerCount3511(form);
                var editor = InspectorEditor3511(page);
                var macro = PageField<MacroField>(editor, "_macro");
                int closed = 0;
                macro.ListClosed += delegate { closed++; };
                PageField<Segmented>(editor, "_do").SelectedIndex = 1;
                editor.Body.Reveal(macro); PumpFor(20);
                macro.OpenList(); PumpFor(20);
                CallHidden(macro.Picker, "Choose", FirstMacroRow3511(macro.Picker)); PumpFor(20);
                Assert(macro.Chosen != null, "o picker deixou de selecionar o macro");
                Equal(Path.GetFileName(macro.Chosen.Path), editor.Working.Macro, "a escolha de Ação não chegou ao rascunho");
                Equal(1, closed, "fechar após escolher não notificou o campo uma vez");
                CallHidden(editor, "OpenThenList"); PumpFor(20);
                CallHidden(editor.ThenPicker, "Choose", FirstMacroRow3511(editor.ThenPicker)); PumpFor(20);
                Assert(editor.Working.Then == "switch" && editor.Working.Next != null && !string.IsNullOrEmpty(editor.Working.Next.Macro), "a escolha de Depois não chegou ao rascunho");
                var before = new WorkspaceFiles3510();
                var owned = new[] { macro.Picker, editor.ThenPicker };
                ClickControl(PageField<IconButton>(editor, "_cancel")); PumpFor(20);
                AssertDraftPickersDisposed3511(form, editor, owned, baseline, "Cancelar após selecionar");
                Equal(1, closed, "Dispose disparou um novo Closed para o campo descartado");
                before.Unchanged("seleções descartadas");
            });
        }

        private static void TestReactionPickerFold3511()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                int baseline = FormPickerCount3511(form);
                page.Size = new Size(page.LogicalToDeviceUnits(740), page.LogicalToDeviceUnits(570));
                page.Relayout(); PumpFor(20);
                var editor = InspectorEditor3511(page);
                var macro = PageField<MacroField>(editor, "_macro");
                var after = PageField<Dropdown>(editor, "_then");
                var tabs = PageField<TabStrip>(page, "_paneTabs");
                DraftName3511(editor, "Preservado ao esconder picker");
                PageField<Segmented>(editor, "_do").SelectedIndex = 1;
                editor.Body.Reveal(macro); PumpFor(20);
                macro.OpenList(); PumpFor(20);
                CallHidden(macro.Picker, "Choose", FirstMacroRow3511(macro.Picker)); PumpFor(20);
                Assert(macro.Chosen != null, "a fixture não selecionou o macro da Ação");
                editor.WaitControl.Value = 7300;
                var serializer = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = Flow.MaxFlowFileBytes, RecursionLimit = 100 };
                string draft = serializer.Serialize(editor.Working);
                var before = new WorkspaceFiles3510();
                foreach (string action in new[] { "Recolher", "Como rodar" })
                foreach (string pickerName in new[] { "Ação", "Depois" })
                {
                    MacroPicker picker;
                    if (pickerName == "Ação")
                    {
                        editor.Body.Reveal(macro); PumpFor(20);
                        macro.OpenList(); picker = macro.Picker;
                    }
                    else { CallHidden(editor, "OpenThenList"); picker = editor.ThenPicker; }
                    PumpFor(20);
                    Assert(picker.Visible && ReferenceEquals(form, picker.Parent), "o picker " + pickerName + " não abriu antes de " + action);
                    if (action == "Recolher") ClickControl(PageField<IconButton>(page, "_detailsToggle"));
                    else tabs.SelectedIndex = FlowsPage.TabOf(0);
                    PumpFor(20);
                    Assert(!editor.Visible && !picker.Visible, action + " deixou picker " + pickerName + " flutuando sobre o mapa/Como rodar");
                    Assert(!picker.IsDisposed && !editor.IsDisposed && ReferenceEquals(editor, PageField<ReactionEditor>(page, "_editor")), action + " descartou editor ou picker em vez de só fechar a lista");
                    if (action == "Recolher") ClickControl(PageField<IconButton>(page, "_detailsToggle"));
                    else tabs.SelectedIndex = FlowsPage.TabOf(1);
                    PumpFor(20);
                    Assert(editor.Visible && !picker.Visible, "reabrir " + action + " reabriu popup antigo ou escondeu editor");
                    Assert(ReferenceEquals(macro, PageField<MacroField>(editor, "_macro")) && ReferenceEquals(after, PageField<Dropdown>(editor, "_then")), action + " recriou controles do rascunho");
                    SameJson(draft, serializer.Serialize(editor.Working), action + " modificou dados do rascunho");
                    Assert(editor.HasChanges, action + " perdeu a indicação de rascunho");
                    before.Unchanged(action + " com picker " + pickerName + " aberto");
                }
                // 3.5.15 (D6): the Avançado opens wide; a page of 700 px makes it narrow (at
                // 600 the panel goes under the map, wide), and back.
                var where = PageField<Segmented>(editor, "_where");
                var act = PageField<Segmented>(editor, "_do");
                Assert(editor.ClientSize.Width >= editor.LogicalToDeviceUnits(480), "a fixture não está no editor largo");
                Equal("Perto do recorte", where.Items[0], "o editor largo não usa o rótulo inteiro");
                page.Size = new Size(page.LogicalToDeviceUnits(700), page.LogicalToDeviceUnits(570));
                page.Relayout(); PumpFor(20);
                Assert(editor.ClientSize.Width < editor.LogicalToDeviceUnits(480), "a fixture não está no editor estreito (" + editor.ClientSize.Width + ")");
                Equal("Perto", where.Items[0], "o editor estreito não usa rótulo compacto");
                Equal("Macro", act.Items[1], "o editor estreito não usa ação compacta");
                page.Size = new Size(page.LogicalToDeviceUnits(740), page.LogicalToDeviceUnits(570));
                page.Relayout(); PumpFor(20);
                Assert(editor.ClientSize.Width >= editor.LogicalToDeviceUnits(480), "a fixture não voltou ao editor largo");
                Equal("Perto do recorte", where.Items[0], "resize largo conservou o rótulo estreito de reconhecimento");
                Equal("Rodar macro", act.Items[1], "resize largo conservou o rótulo estreito de Ação");
                Equal("Só olhar", act.Items[2], "resize largo conservou o rótulo estreito de Ação passiva");
                Equal("Aplicar", PageField<IconButton>(editor, "_ok").Caption, "a confirmação mudou de sentido ao alargar");
                SameJson(draft, serializer.Serialize(editor.Working), "resize mudou dados do rascunho");
                before.Unchanged("resize estreito para largo");
                var owned = new[] { macro.Picker, editor.ThenPicker };
                Equal(baseline + 2, FormPickerCount3511(form), "reabrir/fold duplicou pickers");
                ClickControl(PageField<IconButton>(editor, "_cancel")); PumpFor(20);
                AssertDraftPickersDisposed3511(form, editor, owned, baseline, "Cancelar após recolher/trocar aba/resize");
            });
        }
    }
}
