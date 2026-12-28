using System;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.6: a reaction's macros are chosen on its card, from the page's only
    // list (its draft, Mais opções, opens none).
    internal static partial class RegressionTests
    {
        // Every list of macros alive in the window, wherever it is.
        private static int FormPickerCount3511(Control root)
        {
            int count = 0;
            foreach (var c in Tree(root)) if (c is MacroPicker) count++;
            return count;
        }

        // The list, from the chosen reaction's card: "Rodar macro", or "Avança".
        private static MacroPicker OpenCardPicker3511(FlowsPage page, bool next)
        {
            var card = PageField<ReactionCard>(page, "_card");
            var by = next ? card.VerbControl : card.ActControl;
            string what = next ? "Avança" : "Rodar macro";
            Assert(card.Visible && by.Focus(), "o teclado não chegou a " + what);
            by.SelectedIndex = 1; PumpFor(20);
            var picker = PageField<MacroPicker>(page, "_picker");
            Assert(picker.Visible && ReferenceEquals(page.Content, picker.Parent), what + " não abriu a lista da página");
            Equal(next ? "Avançar para qual macro?" : "Qual macro ela roda?", PageField<string>(picker, "_headline"), what + " abriu a lista de outra escolha");
            Equal(1, ClickFilters3511(picker), what + " não vigia o clique fora da lista, ou vigia mais de uma vez");
            return picker;
        }

        private static int ClickFilters3511(MacroPicker picker) { return MessageFilterCount(PageField<IMessageFilter>(picker, "_watch")); }

        private static void AssertPickerClosed3511(FlowsPage page, MacroPicker picker, string action)
        {
            Assert(!picker.Visible, action + " deixou a lista aberta sobre o mapa");
            Equal(0, ClickFilters3511(picker), action + " conservou o filtro de cliques da lista");
            Assert(!picker.IsDisposed && ReferenceEquals(picker, PageField<MacroPicker>(page, "_picker")), action + " descartou ou trocou a lista da página");
        }

        // The card says what is saved, not what was about to be chosen.
        private static void AssertCardSaved3511(FlowsPage page, Reaction saved, string action)
        {
            var card = PageField<ReactionCard>(page, "_card");
            Equal(saved.Act == "macro" ? 1 : saved.Act == "none" ? 2 : 0, card.ActControl.SelectedIndex, action + " deixou no cartão uma ação que não foi salva");
            Equal(saved.Then == "switch" ? 1 : saved.Then == "back" ? 2 : saved.Then == "stop" ? 3 : 0, card.VerbControl.SelectedIndex, action + " deixou no cartão um Depois que não foi salvo");
        }

        private static void TestReactionPickerLifetime3511()
        {
            foreach (string action in new[] { "Esc", "Trocar item", "Sair da página" })
                WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
                {
                    int baseline = FormPickerCount3511(form);
                    var reaction = flow.Reactions[2];
                    var before = new WorkspaceFiles3510();
                    foreach (bool next in new[] { false, true })
                    {
                        WorkspaceSelectReaction3510(page, reaction.Id);
                        var card = PageField<ReactionCard>(page, "_card");
                        var picker = OpenCardPicker3511(page, next);
                        Equal(baseline, FormPickerCount3511(form), "a reação criou uma lista só dela");
                        if (action == "Esc")
                        {
                            Key(picker, Keys.Escape, false);
                            Assert(ReferenceEquals(next ? card.VerbControl : card.ActControl, FocusedNow()), "Esc não devolveu o teclado a quem abriu a lista: " + FocusName());
                        }
                        else if (action == "Trocar item") WorkspaceSelectReaction3510(page, flow.Reactions[0].Id);
                        else GoTo(form, "controle");
                        PumpFor(30);
                        AssertPickerClosed3511(page, picker, action);
                        Assert(!form.IsDisposed && form.IsHandleCreated, action + " fechou a janela em vez da lista");
                        if (action == "Sair da página") { GoTo(form, "fluxos"); PumpFor(30); }
                        else if (action == "Trocar item") AssertCardSaved3511(page, flow.Reactions[0], action);
                        WorkspaceSelectReaction3510(page, reaction.Id);
                        AssertPickerClosed3511(page, picker, action + " e voltar");
                        AssertCardSaved3511(page, reaction, action);
                        Equal(baseline, FormPickerCount3511(form), action + " aumentou a quantidade de listas na janela");
                        before.Unchanged(action + " com a lista aberta");
                    }
                });
        }

        private static void TestReactionPickerCallbacks3511()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                int baseline = FormPickerCount3511(form), closed = 0, picked = 0;
                var list = PageField<MacroPicker>(page, "_picker");
                list.Closed += delegate { closed++; };
                list.Picked += delegate { picked++; };
                string id = flow.Reactions[2].Id;
                WorkspaceSelectReaction3510(page, id);
                PickWithKeys(OpenCardPicker3511(page, false), "Luta do boss"); PumpFor(20);
                var saved = Flow.Load(path).FindReaction(id);
                Equal("macro", saved.Act, "a escolha de Fazer não chegou à reação");
                Equal("Luta do boss.json", saved.Macro, "Fazer gravou outro macro");
                Equal("continue", saved.Then, "a escolha de Fazer mexeu no Depois");
                Equal("1/1", closed + "/" + picked, "escolher para Fazer não avisou uma vez só (fechou/escolheu)");
                AssertCardSaved3511(page, saved, "Escolher para Fazer");
                PickWithKeys(OpenCardPicker3511(page, true), "Enel-Portal"); PumpFor(20);
                saved = Flow.Load(path).FindReaction(id);
                Assert(saved.Then == "switch" && saved.Next != null && !saved.Next.IsWatch, "a escolha de Avança não chegou à reação");
                Equal("Enel-Portal.json", saved.Next.Macro, "Avança gravou outro macro");
                Equal("macro/Luta do boss.json", saved.Act + "/" + saved.Macro, "a escolha de Avança mexeu no macro que a reação roda");
                Equal("2/2", closed + "/" + picked, "escolher para Avança não avisou uma vez só (fechou/escolheu)");
                AssertCardSaved3511(page, saved, "Escolher para Avança");
                AssertPickerClosed3511(page, list, "Escolher");
                // Already closed, it answers nothing more.
                var before = new WorkspaceFiles3510();
                list.Close();
                GoTo(form, "controle"); PumpFor(20);
                Equal("2/2", closed + "/" + picked, "a lista já fechada avisou de novo");
                Equal(baseline, FormPickerCount3511(form), "escolher aumentou a quantidade de listas na janela");
                before.Unchanged("fechar outra vez e sair da página");
            });
        }

        private static void TestReactionPickerFold3511()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                int baseline = FormPickerCount3511(form);
                page.Size = new Size(page.LogicalToDeviceUnits(740), page.LogicalToDeviceUnits(570));
                page.Relayout(); PumpFor(20);
                var toggle = PageField<IconButton>(page, "_detailsToggle");
                var card = PageField<ReactionCard>(page, "_card");
                var before = new WorkspaceFiles3510();
                WorkspaceSelectReaction3510(page, flow.Reactions[2].Id);
                foreach (string action in new[] { "Recolher", "Ajustes" })
                foreach (bool next in new[] { false, true })
                {
                    var open = OpenCardPicker3511(page, next);
                    // The keyboard on its way there, as the mouse's click would.
                    Assert(action == "Recolher" ? toggle.Focus() : page.MapControl.Focus(), "o teclado não saiu da lista"); PumpFor(40);
                    AssertPickerClosed3511(page, open, action);
                    if (action == "Recolher") ClickControl(toggle); else ShowPaneTab3515(page, 0);
                    PumpFor(20);
                    Assert(!card.Visible && !open.Visible, action + " deixou o cartão ou a lista sobre o mapa");
                    if (action == "Recolher") ClickControl(toggle); else ShowPaneTab3515(page, 1);
                    PumpFor(20);
                    Assert(card.Visible && !open.Visible, "voltar de " + action + " reabriu a lista ou escondeu o cartão");
                    Equal(flow.Reactions[2].Id, PageField<string>(page, "_selectReaction"), action + " trocou a reação");
                    AssertCardSaved3511(page, flow.Reactions[2], action);
                    before.Unchanged(action + " com a lista aberta");
                }

                // With a draft in the panel, the list is the flows', from the title.
                var editor = InspectorEditor3511(page);
                DraftName3511(editor, "Preservado ao fechar a lista");
                editor.WaitControl.Value = 7300;
                var serializer = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = Flow.MaxFlowFileBytes, RecursionLimit = 100 };
                string draft = serializer.Serialize(editor.Working);
                Action<string> kept = delegate(string action)
                {
                    Assert(!editor.IsDisposed && ReferenceEquals(editor, OptionsNow36(page)), action + " descartou o rascunho");
                    SameJson(draft, serializer.Serialize(editor.Working), action + " modificou dados do rascunho");
                    Equal("Preservado ao fechar a lista", editor.NameField.Text, action + " perdeu o que estava no campo");
                    Assert(editor.HasChanges, action + " perdeu a indicação de rascunho");
                    before.Unchanged(action + " com rascunho pendente");
                };
                foreach (string action in new[] { "Recolher", "Esc", "O título outra vez" })
                {
                    CallHidden(page, "OpenFlowList"); PumpFor(20);
                    var list = PageField<MacroPicker>(page, "_picker");
                    Assert(list.Visible, "a lista de fluxos não abriu antes de " + action);
                    if (action == "Recolher") { Assert(toggle.Focus(), "o teclado não saiu da lista"); PumpFor(40); }
                    else if (action == "Esc") Key(list, Keys.Escape, false);
                    else { CallHidden(page, "OpenFlowList"); PumpFor(20); }
                    AssertPickerClosed3511(page, list, action);
                    if (action == "Recolher")
                    {
                        ClickControl(toggle); PumpFor(20);
                        Assert(!editor.Visible && !list.Visible, "recolher deixou o rascunho ou a lista sobre o mapa");
                        kept("recolher");
                        ClickControl(toggle); PumpFor(20);
                    }
                    Assert(editor.Visible && !list.Visible, "depois de " + action + ", a lista reabriu ou o rascunho sumiu do painel");
                    kept(action);
                }

                // Beside the map, under it and beside it again.
                foreach (int width in new[] { 600, 740 })
                {
                    page.Size = new Size(page.LogicalToDeviceUnits(width), page.LogicalToDeviceUnits(570));
                    page.Relayout(); PumpFor(20);
                    Equal(width == 600, PageField<bool>(page, "_paneBottom"), "a prova não mudou o painel de lugar a " + width + " px");
                    Assert(editor.Visible, "o rascunho sumiu do painel a " + width + " px");
                    CheckLayout(editor, "Mais opções a " + width + " px");
                    kept("resize a " + width + " px");
                }
                Equal("Aplicar", editor.ApplyButton.Caption, "a confirmação mudou de sentido ao alargar");
                ClickControl(editor.CancelButton); PumpFor(20);
                CallHidden(page, "LeaveOptions"); PumpFor(20);
                Assert(card.Visible && OptionsNow36(page) == null, "voltar de Mais opções não mostrou o cartão");

                // A card too narrow for "Rodar macro" shortens it; whole again with the room.
                Equal("Rodar macro", card.ActControl.Items[1], "o painel não usa o rótulo inteiro da ação");
                while (card.ActControl.Items[1] != "Macro" && card.Width > card.LogicalToDeviceUnits(192)) card.Width -= card.LogicalToDeviceUnits(4);
                Equal("Macro", card.ActControl.Items[1], "o cartão estreito não usa ação compacta");
                Assert(card.ActControl.OptionsRight <= card.ActControl.Width, "a ação compacta passou da borda do cartão estreito");
                page.Relayout(); PumpFor(20);
                Equal("Rodar macro", card.ActControl.Items[1], "alargar conservou o rótulo estreito da ação");
                Equal("Só olhar", card.ActControl.Items[2], "alargar mudou o rótulo da ação passiva");
                Equal(baseline, FormPickerCount3511(form), "reabrir, recolher ou alargar duplicou listas");
                before.Unchanged("recolher, Ajustes e resize");
            });
        }
    }
}
