using System;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunFixes357UiTests()
        {
            Run("3.5.7 fluxo sem o primeiro macro: Modo troca o macro vazio e o destino da gravação; Autoclique não entra", TestEmptyFlowMode357);
            Run("3.5.7 Depois: Fica mantém a etapa, só esperar a próxima tela sai dela; sem clique e sem saída avisa", TestReactionWords357);
            Run("3.5.7 faixa menor: cabe a tecla e as notas em 100, 125 e 150 por cento", TestCompactTakeBar357);
        }

        private static void TestEmptyFlowMode357()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            flow.Main = "";
            FlowLibrary.SaveOver(flow, path);
            string otherPc = SaveMacro(ClientMacro("Conflito PC 357", 1), "Conflito PC 357");
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    GoTo(form, "controle");
                    FormField<Settings>(form, "_settings").Target = "emulator";
                    InvokeForm(form, "PutBlankMacroInSlot", new[] { typeof(int), typeof(string) }, 0, "emulator");
                    var target = new FlowRecordTarget
                    {
                        FlowPath = path, FlowName = "Sem principal", Part = "main",
                        What = "principal", KindFromSlot = true
                    };
                    string why;
                    Assert(((IPageHost)form).RecordForFlow(target, out why), "a espera pelo macro novo não abriu: " + why);
                    Equal("emulator", ((Macro)Slot(form, 0).GetType().GetField("Macro").GetValue(Slot(form, 0))).Target,
                          "o macro vazio não começou no modo da vaga");
                    var mode = FormField<Segmented>(form, "segWhere");
                    mode.SelectedIndex = 1;
                    var fresh = (Macro)Slot(form, 0).GetType().GetField("Macro").GetValue(Slot(form, 0));
                    Assert(form.FlowRecordActive && target.Desktop && fresh.Target == "desktop" && mode.SelectedIndex == 1,
                           "a escolha de Tela do PC não chegou à gravação e à vaga");
                    mode.SelectedIndex = 2;
                    Assert(form.FlowRecordActive && target.Desktop && fresh.Target == "desktop" && mode.SelectedIndex == 1,
                           "Autoclique entrou no fluxo ou mudou o modo mostrado");
                    StringContains(FormField<TextLabel>(form, "lblInfo").Text, "Autoclique não é um macro do fluxo",
                                   "a recusa do Autoclique não explicou o motivo");
                    InvokeForm(form, "BackToFlow", new Type[0]);
                    Assert(!form.FlowRecordActive, "Voltar ao fluxo não liberou a vaga depois da troca");
                });
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    GoTo(form, "controle");
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, otherPc);
                    InvokeForm(form, "AddSecondSlot", new Type[0]);
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 1);
                    InvokeForm(form, "PutBlankMacroInSlot", new[] { typeof(int), typeof(string) }, 1, "emulator");
                    FormField<Settings>(form, "_settings").Target = "emulator";
                    var target = new FlowRecordTarget
                    {
                        FlowPath = path, FlowName = "Sem principal", Part = "main",
                        What = "principal", KindFromSlot = true
                    };
                    string why;
                    Assert(((IPageHost)form).RecordForFlow(target, out why), "a 2ª vaga não pôde emprestar o emulador: " + why);
                    var mode = FormField<Segmented>(form, "segWhere");
                    mode.SelectedIndex = 1;
                    var fresh = (Macro)Slot(form, 1).GetType().GetField("Macro").GetValue(Slot(form, 1));
                    Assert(form.FlowRecordActive && !target.Desktop && fresh.Target == "emulator" && mode.SelectedIndex == 0,
                           "a troca incompatível roubou o mouse da outra vaga");
                    StringContains(FormField<TextLabel>(form, "lblInfo").Text, "O outro lado já usa o mouse. Aqui, escolha Emulador.",
                                   "a recusa da troca não explicou o conflito");
                    InvokeForm(form, "BackToFlow", new Type[0]);
                });
            }
            finally { FreshFlows(); DeleteMacros("Conflito PC 357"); ResetFormState(); }
        }

        private static void TestReactionWords357()
        {
            var r = new Reaction { Act = "clicks", Then = "continue" };
            var place = new ReactionPlace { Here = "Portal 2" };
            int selected;
            var choices = ReactionCard.ThenOptions(r, place, out selected);
            Equal("continue", choices[0].Key, "a escolha Fica mudou a semântica do arquivo");
            Equal("Fica · o macro segue de onde parou", choices[0].Value, "Fica não diz que a etapa continua");
            Equal("Avança · só esperar a próxima tela", choices.Find(x => x.Key == "watch").Value,
                  "a espera nova ainda parece continuar na etapa atual");
            Equal("fica · o macro segue de onde parou", ReactionCard.ThenShort(r, place), "a linha do cartão não acompanha o Depois");

            var noAction = Reaction35("Sem ação", "continue");
            StringContains(ReactionCard.SayFor(noAction, place, false), "nada muda: ela não clica nem troca de etapa.",
                           "sem ação e sem mudança de etapa não avisou");
            var emptyWatch = Reaction35("Espera vazia", "switch");
            emptyWatch.Next = new FlowNode { Kind = "watch" };
            place.NextWatch = true;
            place.NextReactions = 0;
            StringContains(ReactionCard.SayFor(emptyWatch, place, false), "Espera a próxima tela, que ainda falta mostrar.",
                           "a espera sem reação não avisou que prende o fluxo");
        }

        private static void TestCompactTakeBar357()
        {
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            Action<string> check = delegate(string at)
            {
                using (var bar = new TakeBar(theme, settings, "Fluxo dos portais", "Ctrl + Shift + Alt + Print Screen"))
                {
                    bar.SetState("Gravando · 12:34", "240 fotos · 37 MB · você joga",
                                 "A faixa cobre parte do jogo: arraste-a para outro lugar antes de começar.", true, true, true);
                    bar.SetCountdown(0, "Ctrl + Shift + Alt + Print Screen");
                    bar.SetProgress(0.5);
                    bar.Show();
                    PumpFor(30);
                    Assert(bar.ClientSize.Width <= bar.LogicalToDeviceUnits(450), "a faixa não ficou mais compacta a " + at);
                    float points;
                    bool lines;
                    Assert(bar.KeyShownWhole(out points, out lines), "a tecla longa foi cortada a " + at);
                    bool progressShown = false;
                    foreach (Control c in Tree(bar))
                        if (c.GetType().Name == "LimitBar" && c.Visible) progressShown = true;
                    Assert(progressShown, "o limite da gravação sumiu na faixa menor a " + at);
                    CheckLayout(bar, "faixa menor a " + at);
                    bar.SetCountdown(0);   // the long stop hint takes room beside the heading
                    CheckLayout(bar, "faixa menor rodando a " + at);
                }
            };
            check("100%");
            foreach (var scale in new[] { 1.25f, 1.5f })
                AtDpi(96.0 * scale, delegate
                {
                    try { Draw.TextScale = scale; check((int)(scale * 100) + "%"); }
                    finally { Draw.TextScale = 1f; }
                });
        }
    }
}
