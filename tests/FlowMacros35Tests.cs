using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.5 (28/09/2026): a flow's macros made and changed from the flow. "Gravar
    // um novo" records in the main window, as any macro, and ties the take to
    // the branch (or reaction) once saved, the slot given back as it was;
    // "Editar passos" opens the editor on the macro's own file, and a macro
    // used elsewhere asks: for everyone, or a copy only this part uses.
    internal static partial class RegressionTests
    {
        private static void RunFlowMacros35Tests()
        {
            Run("Gravação pendente preserva mudança no mesmo destino e aceita outro ramo", TestPendingRecordingBinding);
            Run("Ensaio distingue comandos novos no mesmo arquivo de mudanças auxiliares", TestRehearsedMacroContents);
            Run("3.5 gravar um novo: a vaga emprestada volta como estava; ligado ao nó; recusado de outro jogo; Voltar ao fluxo não muda nada", TestRecordForFlow35);
            Run("3.5 gravar um novo: pelo Avança (cria a etapa) e pelo Rodar macro da reação; a pergunta do nome sugere fluxo e reação", TestRecordForParts35);
            Run("3.5 gravar um novo: o tipo do outro lado recusa antes; o nome é só da gravação dela; Testar, Trocar e o X durante a espera; página que não abre", TestRecordForFlowSlots35);
            Run("3.5 gravar um novo: o fluxo renomeado ou mandado para a Lixeira durante a espera", TestRecordForFlowMoved35);
            Run("3.5 renomear: sem reler o arquivo renomeado, a vaga fica no nome novo (o autoclique com o nome do jogo)", TestRenameKeepsSlot35);
            Run("3.5 editar passos: no arquivo do macro do nó; usado noutro lugar, pergunta (cópia só para este nó, ou nos dois)", TestEditFlowMacro35);
        }

        private static void TestPendingRecordingBinding()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var host = (IPageHost)form;
                    var reaction = flow.Reactions[2];
                    var target = new FlowRecordTarget
                    {
                        FlowPath = path, FlowName = "Registro", Part = "act", ReactionId = reaction.Id,
                        What = "Recompensa", Desktop = true, Pending = new ReactionChange { Name = "Antigo" }
                    };
                    target.Expected = target.Binding(Flow.Load(path));
                    string why;
                    Assert(host.RecordForFlow(target, out why), "não iniciou a espera: " + why);
                    var changed = Flow.Load(path);
                    changed.FindReaction(reaction.Id).Name = "Revisada";
                    FlowLibrary.SaveOver(changed, path);
                    SaveTakeAsGame35(form, 2);
                    string kept = SlotString(Slot(form, 0), "Path");
                    InvokeForm(form, "FinishFlowRecord", Type.EmptyTypes);
                    var saved = Flow.Load(path);
                    Assert(saved.FindReaction(reaction.Id).Act == "none" && saved.FindReaction(reaction.Id).Name == "Revisada",
                        "a solicitação antiga trocou a resposta ou o nome");
                    Assert(File.Exists(kept), "a gravação recusada sumiu da Biblioteca");
                    Assert(!host.RecordForFlow(target, out why), "aceitou solicitação anterior à edição");
                    target.Expected = target.Binding(saved);
                    Assert(host.RecordForFlow(target, out why), "não reabriu o pedido atualizado: " + why);
                    saved.Reactions[1].Next.Once = true;
                    FlowLibrary.SaveOver(saved, path);
                    SaveTakeAsGame35(form, 3);
                    string made = SlotString(Slot(form, 0), "Path");
                    InvokeForm(form, "FinishFlowRecord", Type.EmptyTypes);
                    saved = Flow.Load(path);
                    Assert(saved.Reactions[1].Next.Once && saved.FindReaction(reaction.Id).Macro == Path.GetFileName(made),
                        "uma mudança em outro ramo impediu a gravação ou foi perdida");
                });
            }
            finally { FreshFlows(); DeleteMacros("Registro - ", "Enel-Portal", "Luta do boss"); }
        }

        private static void TestRehearsedMacroContents()
        {
            string stem = "Selo-" + Guid.NewGuid().ToString("N");
            string path = SaveMacro(ClientMacro(stem, 2), stem);
            try
            {
                var payload = Macro.Load(path);
                var file = Path.GetFileName(path);
                var response = Reaction35("Resposta", "continue");
                response.Act = "macro"; response.Macro = file;
                var branch = Reaction35("Destino", "switch");
                branch.Next = new FlowNode { Kind = "macro", Macro = file };
                string used = payload.ExecutionVersion();
                response.MarkWithSignature(true, "ok", response.SignatureFor(used, null));
                branch.MarkWithSignature(true, "ok", branch.SignatureFor(null, used));
                Assert(response.IsChecked && branch.IsChecked, "a assinatura carregada divergiu antes da edição");
                var copy = payload.Clone();
                copy.Steps[0].X++;
                MacroLibrary.Save(copy, stem + " outra");
                payload.ShowGuideBeforePlay = !payload.ShowGuideBeforePlay;
                MacroLibrary.SaveOver(payload, path);
                Assert(response.IsChecked && branch.IsChecked, "cópia ou guia invalidou os comandos originais");
                payload.Steps[0].DelayAfterMs++;
                MacroLibrary.SaveOver(payload, path);
                Assert(!response.IsChecked && !branch.IsChecked, "os passos mudaram no mesmo nome sem invalidar o selo");
                response.MarkWithSignature(true, "antiga", response.SignatureFor(used, null));
                Assert(!response.IsChecked, "salvar depois do ensaio certificou outra versão");
                response.MarkChecked(true, "nova");
                Assert(response.IsChecked, "não confirmou a nova versão");
                File.Delete(path);
                Assert(!response.IsChecked, "uma versão indisponível continuou conferida");
            }
            finally { DeleteMacros(stem); }
        }

        // The Fluxos page's host, as the main window is (for the tests).
        private static bool OnPage35(MainForm form, string page) { return FormField<string>(form, "_page") == page; }

        // A compatible take, as if recorded in the main macro's game: the slot's
        // new macro gets the steps and is saved, named as StopRecording names
        // a take for a flow (the name given to that save only).
        private static void SaveTakeAsGame35(MainForm form, int steps)
        {
            typeof(MainForm).GetField("_newName", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, form.FlowRecordName);
            var slot = Slot(form, FormField<int>(form, "_sel"));
            var m = (Macro)slot.GetType().GetField("Macro").GetValue(slot);
            var like = ClientMacro("x", steps);
            m.Steps = like.Steps;
            m.Target = "desktop";
            m.Resolution = like.Resolution;
            m.AppName = like.AppName;
            m.AppProcess = like.AppProcess;
            m.CoordinateMode = "client";
            m.WindowLeft = 0; m.WindowTop = 0; m.WindowWidth = 640; m.WindowHeight = 360;
            Assert((bool)InvokeForm(form, "AutoSave", new Type[0]), "o macro novo não foi salvo");
        }

        private static void TestRecordForFlow35()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            string outro = SaveMacro(ClientMacro("Outro", 2), "Outro");
            string luta = flow.Reactions[1].Next.Id;
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    // The slot holds a macro of the person's: it must come back.
                    GoTo(form, "controle");
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, outro);
                    Equal(outro, SlotString(Slot(form, 0), "Path"), "o macro da pessoa não entrou na vaga");
                    GoTo(form, "fluxos");
                    var map = PageField<FlowMap>(page, "_map");
                    var nodeCard = PageField<NodeCard>(page, "_nodeCard");
                    WorkspaceSelectBox3510(page, luta);
                    Assert(OwnVisibleState(nodeCard), "o cartão do nó não abriu");

                    // Gravar um novo: the Controle, saying what it is for.
                    ChooseNode3515(nodeCard, "more", "record");
                    Assert(OnPage35(form, "controle"), "Gravar um novo não levou ao Controle");
                    Assert(form.FlowRecordActive, "a gravação para o fluxo não começou");
                    Equal("Macro novo para o fluxo", FormField<TextLabel>(form, "lblStatus").Text, "o alto do Controle não disse para que é o macro");
                    StringContains(FormField<TextLabel>(form, "lblInfo").Text, "Aperte Gravar (", "a linha de informação não disse como gravar");
                    Equal("Para Farm do boss | Vai rodar na etapa 2, depois de Tela do chefão.", ForFlow352(form), "o cartão não disse para onde vai o macro novo");
                    var back = FormField<IconButton>(form, "btnBackToFlow");
                    Assert(OwnVisibleState(back), "o Controle não ofereceu Voltar ao fluxo");
                    Equal("", SlotString(Slot(form, 0), "Path"), "a vaga não ficou com um macro vazio para gravar");
                    Equal("Farm do boss - Tela do chefão", form.FlowRecordName, "o nome sugerido não é o do fluxo e da reação");
                    Assert(FormField<string>(form, "_newName") == null, "o nome do fluxo ficou solto antes da gravação (iria para a próxima que salvar)");
                    // Lent, the slot is saved as it was: the app closing now opens with it.
                    Equal(outro, FormField<Settings>(form, "_settings").Slot1Path, "a vaga emprestada foi guardada vazia (fechar o app agora perderia o macro da pessoa)");
                    CheckLayout(form, "Controle esperando o macro novo do fluxo");

                    // Voltar ao fluxo: given up, nothing changes.
                    byte[] before = File.ReadAllBytes(path);
                    ClickControl(back);
                    Assert(!form.FlowRecordActive, "Voltar ao fluxo não terminou a gravação para o fluxo");
                    Assert(OnPage35(form, "fluxos"), "Voltar ao fluxo não voltou à página Fluxos");
                    Assert(OwnVisibleState(nodeCard) && map.SelectedNode == luta, "a página não voltou no mesmo nó");
                    Assert(Equal35(before, File.ReadAllBytes(path)), "desistir mudou o fluxo");
                    Equal(outro, SlotString(Slot(form, 0), "Path"), "desistir não devolveu o macro da vaga");
                    StringContains(page.MessageText, "Nada mudou no fluxo", "a página não disse que nada mudou");

                    // A take from another program (no game's window): refused, said,
                    // the take kept in the Biblioteca, the slot back.
                    ChooseNode3515(nodeCard, "more", "record");
                    Assert(form.FlowRecordActive, "a segunda gravação para o fluxo não começou");
                    Record(form, 2);
                    Answering("Depois", delegate { InvokeForm(form, "StopRecording", new Type[0]); });   // the name: kept
                    form.Opacity = 0;   // the strip gave the window back at full opacity
                    Assert(!form.FlowRecordActive, "o macro gravado não terminou a gravação para o fluxo");
                    Assert(OnPage35(form, "fluxos"), "depois de gravado, o app não voltou à página Fluxos");
                    string made = MacroLibrary.PathFor("Farm do boss - Tela do chefão");
                    Assert(File.Exists(made), "a gravação não ficou na Biblioteca com o nome sugerido");
                    Equal("Luta do boss.json", Flow.Load(path).Reactions[1].Next.Macro, "um macro de outro jogo foi ligado ao nó");
                    StringContains(page.MessageText, "ficou na Biblioteca, mas não foi ligado ao fluxo: o Farm do boss - Tela do chefão não foi gravado neste jogo",
                                   "a página não disse por que o macro não foi ligado");
                    Equal(outro, SlotString(Slot(form, 0), "Path"), "depois da gravação, a vaga não voltou ao que tinha");
                    File.Delete(made);

                    // A new name typed in the name's question: still this take
                    // (the rename puts another macro object in the slot).
                    ChooseNode3515(nodeCard, "more", "record");
                    Record(form, 2);
                    var asked = AnsweringTyped35("Salvar nome", "Luta nova", delegate { InvokeForm(form, "StopRecording", new Type[0]); });
                    form.Opacity = 0;
                    Assert(asked != null, "a pergunta do nome não veio");
                    Assert(!form.FlowRecordActive, "com o nome trocado, a gravação para o fluxo ficou esperando");
                    Assert(OnPage35(form, "fluxos"), "com o nome trocado, o app não voltou à página Fluxos");
                    Assert(File.Exists(MacroLibrary.PathFor("Luta nova")), "o nome novo não ficou na Biblioteca");
                    StringContains(page.MessageText, "Luta nova ficou na Biblioteca, mas não foi ligado ao fluxo: o Luta nova não foi gravado neste jogo",
                                   "a página não falou do macro pelo nome novo");
                    Equal(outro, SlotString(Slot(form, 0), "Path"), "com o nome trocado, a vaga não voltou ao que tinha");
                    Equal(outro, FormField<Settings>(form, "_settings").Slot1Path, "com o nome trocado, a vaga devolvida não foi guardada");
                    File.Delete(MacroLibrary.PathFor("Luta nova"));

                    // The take's file not written: it stays in the slot, unsaved
                    // (never given back over it); the wait ends, the flow as it was.
                    string blocker = MacroLibrary.PathFor("Farm do boss - Tela do chefão");
                    Directory.CreateDirectory(blocker);
                    int attempts = FileRetry.Attempts;
                    FileRetry.Attempts = 1;   // refused at once: the strip is not on screen for the retries
                    try
                    {
                        ChooseNode3515(nodeCard, "more", "record");
                        byte[] flowBefore = File.ReadAllBytes(path);
                        Record(form, 2);
                        InvokeForm(form, "StopRecording", new Type[0]);
                        InvokeForm(form, "ExitCompact", new Type[0]);   // stays in the strip, as any take whose save failed
                        form.Opacity = 0;
                        var slot0 = Slot(form, 0);
                        Assert(!form.FlowRecordActive, "a gravação que não foi salva deixou a espera do fluxo aberta");
                        Assert((bool)slot0.GetType().GetField("Dirty").GetValue(slot0), "a gravação que não foi salva sumiu da vaga");
                        Equal(2, ((Macro)slot0.GetType().GetField("Macro").GetValue(slot0)).Steps.Count, "os passos da gravação não salva não ficaram na vaga");
                        Assert(OnPage35(form, "controle"), "a gravação não salva saiu do Controle, onde ela está");
                        StringContains(FormField<TextLabel>(form, "lblInfo").Text, "Nada mudou no fluxo: o macro novo não foi ligado a ele. Salvo, escolha-o na página Fluxos.", "o Controle não disse que o fluxo não mudou (nem que ele não será ligado depois)");
                        Assert(Equal35(flowBefore, File.ReadAllBytes(path)), "a gravação não salva mudou o fluxo");
                        Assert(!OwnVisibleState(back), "Voltar ao fluxo ficou à vista sem nada esperando");
                        Assert(FormField<string>(form, "_newName") == null, "o nome da gravação que falhou ficou para a próxima");
                    }
                    finally { FileRetry.Attempts = attempts; Directory.Delete(blocker); }
                    Assert((bool)InvokeForm(form, "EnsureSlotSaved", new[] { typeof(int) }, 0), "a gravação guardada na vaga não salvou depois");
                    string kept = SlotString(Slot(form, 0), "Path");
                    StringContains(Path.GetFileName(kept), "Tela do PC", "a gravação salva depois ganhou o nome do fluxo");
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, outro);
                    File.Delete(kept);
                    GoTo(form, "fluxos");
                    WorkspaceSelectBox3510(page, luta);

                    // Saved, the settings not written: it still goes to the flow.
                    var blocked = typeof(Settings).GetProperty("WriteBlocked").GetSetMethod(true);
                    ChooseNode3515(nodeCard, "more", "record");
                    Record(form, 2);
                    blocked.Invoke(null, new object[] { true });
                    try { Answering("Depois", delegate { InvokeForm(form, "StopRecording", new Type[0]); }); }
                    finally { blocked.Invoke(null, new object[] { false }); }
                    form.Opacity = 0;
                    Assert(!form.FlowRecordActive, "salvo o macro, sem o settings.json, a gravação para o fluxo ficou esperando");
                    Assert(OnPage35(form, "fluxos"), "salvo o macro, sem o settings.json, o app não voltou à página Fluxos");
                    StringContains(page.MessageText, "Farm do boss - Tela do chefão ficou na Biblioteca, mas não foi ligado ao fluxo",
                                   "salvo o macro, sem o settings.json, a página não disse o que houve com ele");
                    Equal(outro, SlotString(Slot(form, 0), "Path"), "salvo o macro, sem o settings.json, a vaga não voltou");
                    File.Delete(made);

                    // A new name whose file cannot be read back at once (held a
                    // moment): the slot follows the renamed file, and the flow is
                    // told of it (never of the old name, gone).
                    ChooseNode3515(nodeCard, "more", "record");
                    Record(form, 2);
                    FileStream heldFile = null;
                    int attemptsKept = FileRetry.Attempts;
                    FileRetry.Attempts = 1;
                    MainForm.AfterRenameForTests = delegate(string to) { heldFile = new FileStream(to, FileMode.Open, FileAccess.Read, FileShare.None); };
                    try { AnsweringTyped35("Salvar nome", "Luta presa", delegate { InvokeForm(form, "StopRecording", new Type[0]); }); }
                    finally { MainForm.AfterRenameForTests = null; FileRetry.Attempts = attemptsKept; if (heldFile != null) heldFile.Dispose(); }
                    form.Opacity = 0;
                    Assert(heldFile != null, "o nome novo não passou pelo arquivo preso");
                    StringContains(page.MessageText, "Luta presa ficou na Biblioteca, mas não foi ligado ao fluxo",
                                   "com o arquivo novo preso, a página falou de outro nome (o arquivo antigo, que sumiu)");
                    File.Delete(MacroLibrary.PathFor("Luta presa"));

                    // An exception right after the take is saved: the wait does
                    // not stay stuck "finishing" (Voltar ao fluxo hidden, Testar refused).
                    ChooseNode3515(nodeCard, "more", "record");
                    Record(form, 2);
                    MainForm.TakeSavedForTests = delegate { throw new InvalidOperationException("exceção de teste"); };
                    bool threw = false;
                    try { Answering("Depois", delegate { InvokeForm(form, "StopRecording", new Type[0]); }); }
                    catch (Exception) { threw = true; }
                    finally { MainForm.TakeSavedForTests = null; }
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Opacity = 0;
                    Assert(threw, "a exceção de teste não aconteceu");
                    Assert(!form.FlowRecordActive && FormField<object>(form, "_flowRecord") == null, "depois de uma exceção, a espera do macro novo ficou presa");
                    string stuck = SlotString(Slot(form, 0), "Path");
                    Equal(made, stuck, "depois de uma exceção, a gravação salva não ficou na vaga");
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, outro);
                    if (!string.IsNullOrEmpty(stuck) && File.Exists(stuck)) File.Delete(stuck);
                    GoTo(form, "fluxos");
                    WorkspaceSelectBox3510(page, luta);

                    // A take of the game: tied to the branch, said, the slot back.
                    ChooseNode3515(nodeCard, "more", "record");
                    SaveTakeAsGame35(form, 3);
                    InvokeForm(form, "FinishFlowRecord", new Type[0]);
                    var f = Flow.Load(path);
                    Equal("Farm do boss - Tela do chefão.json", f.Reactions[1].Next.Macro, "o macro novo não foi ligado ao nó");
                    Equal(2, f.Reactions[1].Next.Reactions.Count, "ligar o macro novo mexeu nas reações do nó");
                    StringContains(page.MessageText, "Farm do boss - Tela do chefão gravado e ligado a esta etapa. Ele também fica na Biblioteca.",
                                   "a página não disse que o macro novo foi ligado");
                    Assert(PageField<Control>(page, "_msg").Visible, "o aviso do macro ligado ficou escondido");
                    Equal("Farm do boss - Tela do chefão", PaneTitle3515(nodeCard), "o cartão do nó não mostrou o macro novo");
                    Equal(outro, SlotString(Slot(form, 0), "Path"), "depois de ligado, a vaga não voltou ao que tinha");
                    Equal(outro, FormField<Settings>(form, "_settings").Slot1Path, "a vaga devolvida não foi guardada");
                    CheckPage35(form, page, "Fluxos depois do macro novo ligado");
                });
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss", "Outro", "Farm do boss"); }
        }

        // Answers the question that has a field: types `typed` in it, then
        // presses the button captioned `answer`. The question's texts, or null.
        private static string[] AnsweringTyped35(string answer, string typed, Action act)
        {
            string[] seen = null;
            var watch = new System.Windows.Forms.Timer { Interval = 20 };
            watch.Tick += delegate
            {
                foreach (Form f in Application.OpenForms)
                {
                    var box = f as ChoiceForm;
                    if (box == null || !box.Visible) continue;
                    watch.Stop();
                    var field = (TextField)typeof(ChoiceForm).GetField("_field", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(box);
                    if (field != null) field.Text = typed;
                    var texts = new List<string> { box.Text };
                    IconButton pick = null;
                    foreach (var c in Tree(box))
                    {
                        var t = c as TextLabel;
                        if (t != null) texts.Add(t.Text);
                        var b = c as IconButton;
                        if (b != null && b.Caption == answer) pick = b;
                    }
                    seen = field == null ? null : texts.ToArray();
                    if (pick != null) ClickControl(pick); else box.Close();
                    return;
                }
            };
            watch.Start();
            try { act(); }
            finally { watch.Stop(); watch.Dispose(); }
            return seen;
        }

        // The wait for a flow's new macro among the rest of the window: the
        // other slot's kind (refused before anything changes), the name only
        // for its take, other borrowers of the slot, the person's own choice,
        // the X of the 2nd slot, and a page that could not open.
        private static void TestRecordForFlowSlots35()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            string outro = SaveMacro(ClientMacro("Outro", 2), "Outro");
            string outro2 = SaveMacro(ClientMacro("Outro dois", 2), "Outro dois");
            string emu = SaveMacro(StepsMacro("Emu", "emulator"), "Emu");
            string luta = flow.Reactions[1].Next.Id;
            var target = new FlowRecordTarget { FlowPath = path, FlowName = "Farm do boss", Part = "node", NodeId = luta, What = "Tela do chefão", Desktop = true };
            string suggested = MacroLibrary.PathFor("Farm do boss - Tela do chefão");
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var host = (IPageHost)form;
                    string why;
                    GoTo(form, "controle");
                    FormField<Settings>(form, "_settings").Target = "desktop";
                    InvokeForm(form, "PutBlankMacroInSlot", new[] { typeof(int), typeof(string) }, 0, "desktop");

                    // An empty slot, given up: the next ordinary take is not
                    // named after the flow.
                    Assert(host.RecordForFlow(target, out why), "a gravação para o fluxo não começou: " + why);
                    // Its mode is the flow's: Modo does not turn it to the other kind.
                    var where = FormField<Segmented>(form, "segWhere");
                    where.SelectedIndex = 0;
                    var waiting = (Macro)Slot(form, 0).GetType().GetField("Macro").GetValue(Slot(form, 0));
                    Equal("desktop", waiting.Target, "o Modo virou o macro vazio do fluxo para o emulador");
                    Assert(form.FlowRecordActive, "o Modo terminou a espera");
                    StringContains(FormField<TextLabel>(form, "lblInfo").Text, "Este fluxo já tem um modo.", "o Modo recusado não disse por quê");
                    Equal(1, where.SelectedIndex, "o Modo ficou mostrando o emulador");
                    InvokeForm(form, "BackToFlow", new Type[0]);
                    Assert(!form.FlowRecordActive, "Voltar ao fluxo não terminou a espera");
                    GoTo(form, "controle");
                    Record(form, 1);
                    Answering("Depois", delegate { InvokeForm(form, "StopRecording", new Type[0]); });
                    form.Opacity = 0;
                    string plain = SlotString(Slot(form, 0), "Path");
                    StringContains(Path.GetFileName(plain), "Tela do PC", "uma gravação comum, depois de desistir, não ganhou o nome dela");
                    Assert(!File.Exists(suggested), "o nome do fluxo foi usado por uma gravação comum");
                    File.Delete(plain);

                    // Two slots: the PC flow from the emulator's slot is refused
                    // before anything changes (the blank would turn to the emulator).
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, outro);
                    InvokeForm(form, "AddSecondSlot", new Type[0]);
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 1);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, emu);
                    Equal(emu, SlotString(Slot(form, 1), "Path"), "o macro do emulador não entrou na 2ª vaga");
                    Assert(!host.RecordForFlow(target, out why), "o fluxo do PC começou a gravar na vaga do emulador");
                    Equal("O lado 1 já usa o mouse, e este fluxo é da tela do PC. Escolha o lado 1 no Controle e tente de novo.", why, "a recusa não disse o que fazer");
                    Assert(!form.FlowRecordActive, "a recusa deixou uma espera aberta");
                    Equal(emu, SlotString(Slot(form, 1), "Path"), "a recusa mexeu na 2ª vaga");

                    // From the 1st: it waits there, of its kind; the other slot
                    // cannot take the mouse, nor turn the blank to the emulator.
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    Assert(host.RecordForFlow(target, out why), "da 1ª vaga, a gravação para o fluxo não começou: " + why);
                    var slot0 = Slot(form, 0);
                    var fresh = (Macro)slot0.GetType().GetField("Macro").GetValue(slot0);
                    Equal("desktop", fresh.Target, "o macro vazio do fluxo não é da tela do PC");
                    InvokeForm(form, "OrientEmptyOtherSlot", new[] { typeof(int), typeof(Macro) }, 1, ClientMacro("x", 1));
                    Equal("desktop", fresh.Target, "o macro vazio esperando o fluxo virou do outro tipo");
                    var use = new object[] { 1, ClientMacro("Outro dois", 2), outro2, null };
                    Assert(!(bool)InvokeForm(form, "CanUseInSlot", new[] { typeof(int), typeof(Macro), typeof(string), typeof(string).MakeByRefType() }, use),
                           "a 2ª vaga aceitou um macro do mouse com a 1ª esperando o macro do PC");
                    var mode = new object[] { 1, 1, null };
                    Assert(!(bool)InvokeForm(form, "CanSelectMode", new[] { typeof(int), typeof(int), typeof(string).MakeByRefType() }, mode),
                           "a 2ª vaga pôde passar para a tela do PC com a 1ª esperando o macro do PC");

                    // Testar and Fotografar uma rodada while it waits: refused before
                    // their question, nothing lent.
                    Assert(!host.Rehearse(path, out why), "o teste começou com um macro novo esperando a vaga");
                    Equal("Há um macro novo esperando a gravação no Controle: grave-o, ou volte ao fluxo por lá.", why, "o teste não disse por que não");
                    Assert(!host.RecordRound(path, out why), "as fotos da rodada começaram com um macro novo esperando a vaga");
                    Equal("Há um macro novo esperando a gravação no Controle: grave-o, ou volte ao fluxo por lá.", why, "as fotos da rodada não disseram por que não");
                    var lend = new object[] { path, null };
                    Assert(!(bool)InvokeForm(form, "LendSelectedSlot", new[] { typeof(string), typeof(string).MakeByRefType() }, lend), "a vaga foi emprestada com um macro novo esperando nela");
                    Assert(form.FlowRecordActive && FormField<object>(form, "_loan") == null, "as recusas mexeram na espera ou emprestaram a vaga");

                    // A page that cannot open (the other slot runs): Voltar ao
                    // fluxo says it on the Controle, and nothing stays armed.
                    SetRunning(form, 1, true);
                    try { InvokeForm(form, "BackToFlow", new Type[0]); }
                    finally { SetRunning(form, 1, false); }
                    Assert(!form.FlowRecordActive, "Voltar ao fluxo não terminou a espera");
                    Assert(OnPage35(form, "controle"), "a página abriu com a outra vaga rodando");
                    StringContains(FormField<TextLabel>(form, "lblInfo").Text, "Nada mudou no fluxo", "o Controle não disse o que houve");
                    Assert(PageField<string>(page, "_enterNote") == null && PageField<string>(page, "_selectPath") == null,
                           "a página ficou armada com o aviso para a próxima vez");
                    Equal(outro, SlotString(Slot(form, 0), "Path"), "a vaga não voltou ao que tinha");

                    // The person's own choice in the waiting slot (Trocar): it
                    // stays, also for the next opening, and the wait is over.
                    Assert(host.RecordForFlow(target, out why), "a gravação para o fluxo não começou de novo: " + why);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, outro2);
                    Assert(!form.FlowRecordActive, "Trocar na vaga esperando não terminou a espera");
                    Equal(outro2, SlotString(Slot(form, 0), "Path"), "Trocar não pôs o escolhido na vaga");
                    Equal(outro2, FormField<Settings>(form, "_settings").Slot1Path, "o escolhido não foi guardado (voltaria o de antes)");
                    Assert(!OwnVisibleState(FormField<IconButton>(form, "btnBackToFlow")), "Voltar ao fluxo ficou à vista sem espera");

                    // The X of the 2nd slot waiting for an emulator flow's macro:
                    // what it had comes back, and the slot stays.
                    var emuTarget = new FlowRecordTarget { FlowPath = path, FlowName = "Farm do boss", Part = "node", NodeId = luta, What = "Tela do chefão", Desktop = false };
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 1);
                    Assert(host.RecordForFlow(emuTarget, out why), "a gravação para o fluxo não começou na 2ª vaga: " + why);
                    Equal("", SlotString(Slot(form, 1), "Path"), "a 2ª vaga não ficou vazia para gravar");
                    InvokeForm(form, "DropSecondSlot", new Type[0]);
                    Assert(!form.FlowRecordActive, "o X da 2ª vaga não terminou a espera");
                    Assert((bool)Slot(form, 1).GetType().GetField("Used").GetValue(Slot(form, 1)), "o X tirou a 2ª vaga que tinha um macro");
                    Equal(emu, SlotString(Slot(form, 1), "Path"), "o X não devolveu o macro da 2ª vaga");
                    Equal("Nada mudou no fluxo, e o lado 2 voltou ao que tinha.", FormField<TextLabel>(form, "lblInfo").Text, "o X não disse o que houve");

                    // The other slot's empty macro turns away from the waiting
                    // one's device, and its list is of the other kind.
                    InvokeForm(form, "PutBlankMacroInSlot", new[] { typeof(int), typeof(string) }, 1, "desktop");
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, emu);
                    Equal(emu, SlotString(Slot(form, 0), "Path"), "o macro do emulador não entrou na 1ª vaga");
                    Func<Macro> blank1 = delegate { var s1 = Slot(form, 1); return (Macro)s1.GetType().GetField("Macro").GetValue(s1); };
                    Equal("desktop", blank1().Target, "a 2ª vaga vazia não ficou da tela do PC ao lado do emulador");
                    Assert(host.RecordForFlow(target, out why), "o fluxo do PC não começou a gravar na 1ª vaga: " + why);
                    Equal("emulator", blank1().Target, "a 2ª vaga vazia continuou da tela do PC, o aparelho do macro que espera");
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 1);
                    InvokeForm(form, "OpenPicker", new Type[0]);
                    var mainPicker = FormField<MacroPicker>(form, "picker");
                    Equal("Macros do emulador", (string)typeof(MacroPicker).GetField("_headline", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(mainPicker),
                          "a lista da 2ª vaga ofereceu macros do mouse com a 1ª esperando o do PC");
                    mainPicker.Close();
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    InvokeForm(form, "BackToFlow", new Type[0]);
                    Equal(emu, SlotString(Slot(form, 0), "Path"), "desistir não devolveu o emulador à 1ª vaga");

                    // The other slot took the device of what comes back, meanwhile:
                    // it does not come back (never a pair that cannot run), and it is said.
                    string emu2 = SaveMacro(StepsMacro("Emu dois", "emulator"), "Emu dois");
                    GoTo(form, "controle");
                    Assert(host.RecordForFlow(target, out why), "o fluxo do PC não começou a gravar de novo na 1ª vaga: " + why);
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 1);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, emu2);
                    Equal(emu2, SlotString(Slot(form, 1), "Path"), "o emulador não entrou na 2ª vaga ao lado do macro do PC que espera");
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    InvokeForm(form, "BackToFlow", new Type[0]);
                    Equal("", SlotString(Slot(form, 0), "Path"), "o emulador voltou à 1ª vaga ao lado de outro emulador");
                    StringContains(page.MessageText, "\"Emu\" não voltou para o Controle: Só um dos dois pode usar o emulador. O outro precisa ser da tela do PC. Ele continua na Biblioteca.",
                                   "a página não disse por que a 1ª vaga ficou vazia");
                });
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss", "Outro", "Emu", "Farm do boss"); }
        }

        // The flow renamed while its new macro waits: tied there (and a slot
        // that held that flow gets it back under the new name); sent to the
        // Lixeira: the wait ends, the slot as it was.
        private static void TestRecordForFlowMoved35()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            string outro = SaveMacro(ClientMacro("Outro", 2), "Outro");
            string luta = flow.Reactions[1].Next.Id;
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var host = (IPageHost)form;
                    string why;
                    GoTo(form, "controle");
                    // The slot holds the flow itself (Usar na vaga), then waits for its new macro.
                    var args = new object[] { path, null };
                    Assert((bool)InvokeForm(form, "LoadFlowIntoSelected", new[] { typeof(string), typeof(string).MakeByRefType() }, args), "o fluxo não entrou na vaga: " + args[1]);
                    var target = new FlowRecordTarget { FlowPath = path, FlowName = "Farm do boss", Part = "node", NodeId = luta, What = "Tela do chefão", Desktop = true };
                    Assert(host.RecordForFlow(target, out why), "a gravação para o fluxo não começou: " + why);
                    // Renamed on another page meanwhile: the Controle says the new name.
                    StringContains(ForFlow352(form), "Para Farm do boss | ", "o Controle não disse para que fluxo é o macro");
                    GoTo(form, "biblioteca");
                    string renamed = FlowLibrary.Rename(path, "Farm renomeado");
                    host.FlowMoved(path, renamed);
                    GoTo(form, "controle");
                    Assert(form.FlowRecordActive, "renomear o fluxo terminou a espera");
                    Equal("Para Farm renomeado | Vai rodar na etapa 2, depois de Tela do chefão.", ForFlow352(form), "o Controle continuou com o nome velho do fluxo");
                    SaveTakeAsGame35(form, 3);
                    InvokeForm(form, "FinishFlowRecord", new Type[0]);
                    Equal("Farm do boss - Tela do chefão.json", Flow.Load(renamed).Reactions[1].Next.Macro, "o macro novo não foi ligado ao fluxo renomeado");
                    StringContains(page.MessageText, "Farm do boss - Tela do chefão gravado e ligado a esta etapa", "a página não disse que ligou no fluxo renomeado");
                    Equal("Farm renomeado", PageField<string>(page, "_flowName"), "a página não abriu no fluxo renomeado");
                    Assert(SamePath35(renamed, SlotString(Slot(form, 0), "FlowPath")), "a vaga não voltou com o fluxo renomeado");

                    // The Biblioteca renames the macro the slot held meanwhile: it
                    // comes back under the new name.
                    GoTo(form, "controle");
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, outro);
                    target.FlowPath = renamed;
                    target.FlowName = "Farm renomeado";
                    Assert(host.RecordForFlow(target, out why), "a segunda gravação para o fluxo não começou: " + why);
                    string outroNovo = MacroLibrary.Rename(outro, "Outro novo");
                    host.LibraryMoved(outro, outroNovo);
                    InvokeForm(form, "BackToFlow", new Type[0]);
                    Equal(outroNovo, SlotString(Slot(form, 0), "Path"), "o macro renomeado na Biblioteca não voltou à vaga (pelo nome velho, que sumiu)");

                    // Sent to the Lixeira meanwhile: the wait ends, the slot as it was.
                    GoTo(form, "controle");
                    Assert(host.RecordForFlow(target, out why), "a terceira gravação para o fluxo não começou: " + why);
                    Assert(FlowLibrary.Trash(renamed), "o fluxo não foi para a Lixeira");
                    host.FlowMoved(renamed, null);
                    Assert(!form.FlowRecordActive, "com o fluxo na Lixeira, a espera continuou");
                    Equal(outroNovo, SlotString(Slot(form, 0), "Path"), "com o fluxo na Lixeira, a vaga não voltou ao que tinha");
                    Equal("O fluxo Farm renomeado foi para a Lixeira: o macro novo não será gravado para ele, e o Controle voltou ao que tinha.",
                          FormField<TextLabel>(form, "lblInfo").Text, "o Controle continuou dizendo que o macro novo espera");
                });
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss", "Outro", "Farm do boss"); }
        }

        // A file renamed and not read back at once (held a moment): the slot
        // stays on the renamed file, never on the old name (gone). The
        // auto-clicker taking the game's name, as the new macro of a flow does.
        private static void TestRenameKeepsSlot35()
        {
            ResetFormState();
            MacroLibrary.Ensure();
            var auto = new Macro { Name = "Autoclique", Kind = "autoclick", Target = "desktop", IntervalMs = 1000, AppName = "Jogo Teste", AppProcess = "jogo.exe" };
            string autoPath = SaveMacro(auto, "Autoclique");
            string renamed = MacroLibrary.PathFor("Autoclique Jogo Teste");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(120);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, autoPath);
                    Equal(autoPath, SlotString(Slot(form, 0), "Path"), "o autoclique não entrou na vaga");
                    FileStream heldFile = null;
                    int attemptsKept = FileRetry.Attempts;
                    FileRetry.Attempts = 1;
                    MainForm.AfterRenameForTests = delegate(string to) { heldFile = new FileStream(to, FileMode.Open, FileAccess.Read, FileShare.None); };
                    try { InvokeForm(form, "NameAutoAfterGame", new Type[0]); }
                    finally { MainForm.AfterRenameForTests = null; FileRetry.Attempts = attemptsKept; if (heldFile != null) heldFile.Dispose(); }
                    Assert(heldFile != null, "o nome novo não passou pelo arquivo preso");
                    Assert(!File.Exists(autoPath) && File.Exists(renamed), "o autoclique não foi renomeado");
                    Equal(renamed, SlotString(Slot(form, 0), "Path"), "sem reler o arquivo renomeado, a vaga ficou no nome velho (que sumiu)");
                    Equal(renamed, FormField<Settings>(form, "_settings").Slot1Path, "a vaga guardada ficou no nome velho");
                    SlotMacro(form, 0).CheckSource(renamed);
                    Assert(SlotMacro(form, 0).MatchesFile(renamed), "o autoclique conservou a origem do arquivo removido");
                    form.Hide();
                }
            }
            finally { DeleteMacros("Autoclique"); }
        }

        private static bool SamePath35(string a, string b)
        {
            return !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }

        private static void TestRecordForParts35()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            SaveMacro(ClientMacro("Farm PC", 4), "Farm PC");
            var flow = new Flow { Name = "Farm", Main = "Farm PC.json" };
            flow.Reactions.Add(Reaction35("Boss", "continue"));
            var run = Reaction35("Bau", "continue");
            run.Act = "macro";
            flow.Reactions.Add(run);
            string path = FlowLibrary.Save(flow, "Farm");
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var card = PageField<ReactionCard>(page, "_card");
                    var picker = PageField<MacroPicker>(page, "_picker");
                    var map = PageField<FlowMap>(page, "_map");
                    // Avança → Gravar um macro novo: the stage is made when it is saved.
                    Equal("Boss", PaneTitle3515(card), "a página não abriu na Boss");
                    ChooseThen36(card, "switch");
                    Assert(picker.Visible, "a lista de Avança não abriu");
                    Key(picker, Keys.Home, false);
                    Equal("novo", picker.KeyboardItem, "no alto da lista não está Gravar um macro novo");
                    Key(picker, Keys.Enter, false);
                    Assert(OnPage35(form, "controle") && form.FlowRecordActive, "Gravar um macro novo, na lista, não levou à gravação");
                    Equal("continue", Flow.Load(path).Reactions[0].Then, "escolher gravar mudou a reação antes de gravar");
                    SaveTakeAsGame35(form, 2);
                    InvokeForm(form, "FinishFlowRecord", new Type[0]);
                    var f = Flow.Load(path);
                    Assert(f.Reactions[0].Then == "switch" && f.Reactions[0].Next != null && f.Reactions[0].Next.Macro == "Farm - Boss.json",
                           "o macro novo não virou o nó para onde a Boss passa");
                    Assert(OnPage35(form, "fluxos"), "o app não voltou à página Fluxos");
                    Equal(f.Reactions[0].Next.Id, map.SelectedNode, "a página não abriu no nó novo");
                    StringContains(page.MessageText, "Farm - Boss gravado e ligado a esta etapa", "a página não disse que o nó novo foi feito");

                    // Rodar macro → Gravar um macro novo, on the reaction's card.
                    WorkspaceSelectReaction3510(page, f.Reactions[1].Id);
                    Equal("Bau", PaneTitle3515(page), "o clique não escolheu a Bau");
                    // 3.6: on the action's own line, the list of the macros, that one on top.
                    Equal("Falta escolher o macro", card.ActMacroCaption, "com Rodar macro, o cartão não disse o que falta");
                    Assert(!OwnVisibleState(card.ActLine.Second), "sem macro escolhido, Editar passos ficou valendo");
                    CheckPage35(form, page, "Fluxos com Rodar um macro e os botões dele");
                    ClickControl(card.ActLine.First); PumpFor(20);
                    Assert(picker.Visible, "com Rodar macro, a linha da ação não abriu a lista de macros");
                    Key(picker, Keys.Home, false);
                    Equal("novo", picker.KeyboardItem, "a lista da ação não ofereceu Gravar um macro novo no alto");
                    Key(picker, Keys.Enter, false);
                    Assert(OnPage35(form, "controle") && form.FlowRecordActive, "Gravar um novo da reação não levou à gravação");
                    Equal("Para Farm | Vai rodar quando aparecer Bau.", ForFlow352(form), "o cartão não disse que é o macro que a reação roda");
                    SaveTakeAsGame35(form, 2);
                    InvokeForm(form, "FinishFlowRecord", new Type[0]);
                    f = Flow.Load(path);
                    Assert(f.Reactions[1].Act == "macro" && f.Reactions[1].Macro == "Farm - Bau.json", "o macro novo não virou o que a Bau roda");
                    Equal("Bau", PaneTitle3515(page), "a página não voltou na Bau");
                    StringContains(page.MessageText, "Farm - Bau gravado e ligado a esta reação", "a página não disse que o macro da reação foi ligado");
                    Assert(OwnVisibleState(card.ActLine.Second) && card.ActLine.Second.Enabled, "com o macro escolhido, Editar passos continuou desligado");
                });
            }
            finally { FreshFlows(); DeleteMacros("Farm PC", "Farm - Boss", "Farm - Bau"); }
        }

        // Opens the editor with `open` and runs `script` on it inside its modal
        // loop, as DriveEditor does from the Controle.
        private static void DriveEditorFrom35(Action open, Action<EditorForm> script)
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            string failure = null;
            bool ran = false;
            var drive = new System.Windows.Forms.Timer { Interval = 15 };
            drive.Tick += delegate
            {
                EditorForm ed = null;
                foreach (Form f in Application.OpenForms) { ed = f as EditorForm; if (ed != null) break; }
                if (ed == null || !ed.Visible) return;
                var fade = (System.Windows.Forms.Timer)typeof(ChromeForm).GetField("_fade", flags).GetValue(ed);
                if (fade == null && ed.Opacity == 0) return;
                drive.Stop();
                if (fade != null) fade.Stop();
                ed.Opacity = 0;
                ran = true;
                try { script(ed); }
                catch (Exception ex)
                {
                    failure = ex.Message;
                    if (!ed.IsDisposed && ed.Visible)
                    {
                        typeof(EditorForm).GetField("_closeConfirmed", flags).SetValue(ed, true);
                        ed.Close();
                    }
                }
            };
            drive.Start();
            try { open(); }
            finally { drive.Stop(); drive.Dispose(); }
            Assert(ran, "os Passos não abriram");
            Assert(failure == null, failure);
        }

        // In the editor: the first step's pause becomes `ms`, then Salvar.
        private static void SetFirstDelayAndSave35(EditorForm ed, int ms)
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var steps = ((Macro)typeof(EditorForm).GetField("_macro", flags).GetValue(ed)).Steps;
            steps[0].DelayAfterMs = ms;
            typeof(EditorForm).GetProperty("Changed").GetSetMethod(true).Invoke(ed, new object[] { true });
            EditorCall(ed, "SaveAndClose");
        }

        private static void TestEditFlowMacro35()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            string luta = flow.Reactions[1].Next.Id;
            string lutaPath = MacroLibrary.PathFor("Luta do boss");
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    var nodeCard = PageField<NodeCard>(page, "_nodeCard");
                    WorkspaceSelectBox3510(page, luta);
                    var edit = PageField<IconButton>(nodeCard, "_edit");
                    Assert(edit.Enabled, "Editar passos não valia num nó com macro");
                    // Used only here: saved, no question.
                    string[] asked = null;
                    DriveEditorFrom35(delegate { asked = Answering("Salvar como cópia", delegate { ClickControl(edit); }); },
                                      delegate(EditorForm ed) { SetFirstDelayAndSave35(ed, 1234); });
                    Assert(asked == null, "um macro usado só por este nó perguntou antes de salvar");
                    Equal(1234, Macro.Load(lutaPath).Steps[0].DelayAfterMs, "os passos não foram salvos no arquivo do macro");
                    StringContains(page.MessageText, "Passos do Luta do boss salvos", "a página não disse que os passos foram salvos");
                    Assert(OwnVisibleState(nodeCard) && map.SelectedNode == luta, "depois do editor, a página não ficou no nó");

                    // Used by another flow too: asked; a copy moves only this node.
                    var other = new Flow { Name = "Outro fluxo", Main = "Enel-Portal.json" };
                    var runs = Reaction35("Chama a luta", "continue");
                    runs.Act = "macro";
                    runs.Macro = "Luta do boss.json";
                    other.Reactions.Add(runs);
                    string otherPath = FlowLibrary.Save(other, "Outro fluxo");
                    byte[] lutaBefore = File.ReadAllBytes(lutaPath);
                    DriveEditorFrom35(delegate { asked = Answering("Salvar como cópia", delegate { ClickControl(edit); }); },
                                      delegate(EditorForm ed) { SetFirstDelayAndSave35(ed, 2345); });
                    Assert(asked != null, "um macro usado noutro fluxo salvou sem perguntar");
                    StringContains(string.Join(" ", asked), "O Luta do boss também é usado no fluxo \"Outro fluxo\"", "a pergunta não disse onde mais ele é usado");
                    StringContains(string.Join(" ", asked), "só esta etapa passa a usá-la", "a pergunta não disse que a cópia é só deste nó");
                    Assert(Equal35(lutaBefore, File.ReadAllBytes(lutaPath)), "Salvar como cópia mexeu no macro que o outro fluxo usa");
                    var f = Flow.Load(path);
                    string copyFile = f.Reactions[1].Next.Macro;
                    Assert(copyFile != "Luta do boss.json" && File.Exists(Path.Combine(MacroLibrary.Dir, copyFile)), "o nó não passou para a cópia");
                    Equal(2345, Macro.Load(Path.Combine(MacroLibrary.Dir, copyFile)).Steps[0].DelayAfterMs, "a cópia não tem os passos novos");
                    Equal("Luta do boss.json", Flow.Load(otherPath).Reactions[0].Macro, "a cópia mexeu no outro fluxo");
                    StringContains(page.MessageText, "e só esta etapa passou a usá-la", "a página não disse que a cópia é só deste nó");

                    // A copy for a part no longer in the flow: nothing written,
                    // and said. A flow that cannot be written: the copy made is said.
                    var src = Macro.Load(lutaPath);
                    var saveTypes = new[] { typeof(string), typeof(Macro), typeof(List<Step>), typeof(string), typeof(string), typeof(string), typeof(bool).MakeByRefType(), typeof(bool).MakeByRefType() };
                    int filesBefore = Directory.GetFiles(MacroLibrary.Dir, "*.json").Length;
                    var gone = new object[] { lutaPath, src, src.Steps, path, "nao-existe", null, true, false };
                    string said = null;
                    Answering("Salvar como cópia", delegate { said = (string)InvokeForm(form, "SaveFlowMacroSteps", saveTypes, gone); });
                    Equal("Os passos não foram salvos: a etapa não está mais no fluxo.", said, "a cópia para uma parte que sumiu não disse o que houve");
                    Assert(!(bool)gone[6], "a cópia para uma parte que sumiu disse que deu certo");
                    Equal(filesBefore, Directory.GetFiles(MacroLibrary.Dir, "*.json").Length, "uma cópia órfã foi escrita na Biblioteca");
                    // The node still exists but it now uses the copy. An old
                    // editor must not overwrite that newer assignment.
                    var stale = new object[] { lutaPath, src, src.Steps, path, luta, null, true, false };
                    Answering("Salvar como cópia", delegate { said = (string)InvokeForm(form, "SaveFlowMacroSteps", saveTypes, stale); });
                    Assert(!(bool)stale[6] && !(bool)stale[7] && said.Contains("mudou"), "a troca de macro não foi percebida");
                    Equal(filesBefore, Directory.GetFiles(MacroLibrary.Dir, "*.json").Length, "o editor antigo criou uma cópia");
                    Equal(copyFile, Flow.Load(path).Reactions[1].Next.Macro, "o editor antigo trocou o nó");

                    // Keep the copy shared, this time asking from its actual file.
                    runs.Macro = copyFile;
                    FlowLibrary.SaveOver(other, otherPath);
                    string assignedPath = Path.Combine(MacroLibrary.Dir, copyFile);
                    var assigned = Macro.Load(assignedPath);
                    var stuck = new object[] { assignedPath, assigned, assigned.Steps, path, luta, null, true, false };
                    File.SetAttributes(path, FileAttributes.ReadOnly);
                    try { Answering("Salvar como cópia", delegate { said = (string)InvokeForm(form, "SaveFlowMacroSteps", saveTypes, stuck); }); }
                    finally { File.SetAttributes(path, FileAttributes.Normal); }
                    StringContains(said, "A nova versão foi salva como \"Luta do boss", "com o fluxo sem gravar, a cópia feita não foi dita");
                    StringContains(said, "na Biblioteca, mas esta etapa não passou a usá-la", "com o fluxo sem gravar, não disse que a etapa ficou como estava");
                    Assert(!(bool)stuck[6] && (bool)stuck[7], "com o fluxo sem gravar, não distinguiu a cópia salva da troca que falhou");
                    Equal(copyFile, Flow.Load(path).Reactions[1].Next.Macro, "com o fluxo sem gravar, o nó mudou");
                    var made = new List<string>(Directory.GetFiles(MacroLibrary.Dir, "*.json"));
                    Equal(filesBefore + 1, made.Count, "a cópia dita não está na Biblioteca");
                    string quoted = said.Substring(said.IndexOf('"') + 1);
                    File.Delete(MacroLibrary.PathFor(quoted.Substring(0, quoted.IndexOf('"'))));
                    runs.Macro = "Luta do boss.json";
                    FlowLibrary.SaveOver(other, otherPath);

                    // The reaction's own macro, "Salvar nos dois": the shared file.
                    var g = Flow.Load(path);
                    g.Reactions[2].Act = "macro";
                    g.Reactions[2].Macro = "Luta do boss.json";
                    FlowLibrary.SaveOver(g, path);
                    page.OpenOn(path, g.Reactions[2].Id, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    var card = PageField<ReactionCard>(page, "_card");
                    if (!PageField<bool>(page, "_detailsOpen")) ClickControl(PageField<IconButton>(page, "_detailsToggle"));
                    var editAct = card.ActLine.Second;
                    Assert(OwnVisibleState(editAct) && editAct.Enabled, "a reação que roda um macro não ofereceu Editar passos");
                    DriveEditorFrom35(delegate { asked = Answering("Salvar nos dois", delegate { ClickControl(editAct); }); },
                                      delegate(EditorForm ed) { SetFirstDelayAndSave35(ed, 3456); });
                    Assert(asked != null, "o macro da reação, usado noutro fluxo, salvou sem perguntar");
                    Equal(3456, Macro.Load(lutaPath).Steps[0].DelayAfterMs, "Salvar nos dois não gravou no macro compartilhado");
                    Equal("Luta do boss.json", Flow.Load(path).Reactions[2].Macro, "Salvar nos dois trocou o macro da reação");
                    StringContains(page.MessageText, "todos que o usam ficam com a nova versão", "a página não disse que todos ficaram com a nova versão");

                    DriveEditorFrom35(delegate { Answering("Salvar nos dois", delegate { ClickControl(editAct); }); },
                                      delegate(EditorForm ed)
                                      {
                                          ExternalEditorChange3525(lutaPath);
                                          SetFirstDelayAndSave35(ed, 5678);
                                      });
                    Equal(4321, Macro.Load(lutaPath).Steps[0].DelayAfterMs, "o editor de Fluxos sobrescreveu o arquivo externo");
                    Equal(5678, FormField<Macro>(form, "_stepDraft").Steps[0].DelayAfterMs, "Fluxos perdeu o rascunho");
                    Answering("Descartar", delegate { InvokeForm(form, "ResolveStepDraft", Type.EmptyTypes); });
                    Assert(FormField<Macro>(form, "_stepDraft") == null, "descartar manteve o rascunho de Fluxos");
                });
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss"); }
        }
    }
}
