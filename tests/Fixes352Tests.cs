using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.5.2 (28/09/2026): what the test of 3.5.1 asked for. "Gravar um macro
    // novo" in every list of a flow's macros (a reaction changes only once its
    // macro exists); the main's own card; the
    // Ação selector as wide as its list; the photo only chosen before the cut;
    // the key's window and the step list without overlaps; the reaction shown
    // when it is removed; each of a reaction's pictures seen, changed, removed.
    internal static partial class RegressionTests
    {
        private static void RunFixes352Tests()
        {
            Run("3.5.2 Gravar um macro novo: no alto do Rodar um macro do cartão e na captura; a reação só muda quando o macro existe (desistir não muda nada)", TestRecordNewAct352);
            Run("3.5.2 janela da gravação: Gravar um macro novo no passo Ação (a reação nova entra sem macro; a que existe só muda com ele)", TestViewerRecordNew352);
            Run("3.5.2 principal: cartão próprio (sem Só olhar nem Remover); Gravar um novo liga como principal; trocar por um de outro jogo pergunta; sem principal, a lista com Gravar", TestMainCard352);
            Run("3.5.2 passo Ação: o seletor tem a largura da lista, na gravação e na captura, a 100%, 125% e 150%", TestActWidth352);
            Run("3.5.2 gravação: a primeira tela só escolhe a foto; o recorte começa em Criar reação com esta tela", TestBrowseNoCut352);
            Run("3.5.2 editor: nada sobre o Cancelar de Trocar a tecla; os números longe das barras das teclas, a 100%, 125% e 150%", TestEditorFixes352);
            Run("3.5.2 remover a reação: a pergunta mostra a imagem, o nome e onde ela fica", TestRemoveShowsReaction352);
            Run("3.5.2 mais uma imagem: o cartão mostra a nova e o 1 de 2, com aviso; no Avançado, ver, trocar e remover cada uma", TestImages352);
            Run("3.5.2 trocar uma de várias imagens: Escolher na gravação e Capturar no jogo, no cartão e no Avançado, trocam só a que está à mostra; a foto da gravação é a da primeira", TestReplaceShown352);
            Run("3.5.2 nome depois de gravar: digitado com as teclas, Salvar nome e Enter trocam o nome (o relato de 28/09)", TestNameAfterTake352);
        }

        private const BindingFlags Hidden352 = BindingFlags.Instance | BindingFlags.NonPublic;

        // ---------------- Gravar um macro novo ----------------

        // 3.6: where the new macro goes is on the Controle's card (under it, the key).
        private static string ForFlow352(MainForm form)
        {
            var glance = FormField<StepsGlance>(form, "glance");
            Assert(OwnVisibleState(glance), "o cartão do Controle não mostrou para onde vai o macro novo");
            return glance.HeadWords + " | " + glance.BodyWords;
        }

        private static void TestRecordNewAct352()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            SaveMacro(ClientMacro("Farm PC", 4), "Farm PC");
            var flow = new Flow { Name = "Farm", Main = "Farm PC.json" };
            var aviso = Reaction35("Aviso", "continue");
            aviso.Act = "clicks";
            aviso.Clicks.Add(new ReactionClick { X = 20, Y = 20, DelayAfterMs = 800 });
            aviso.ClickRefW = 640;
            aviso.ClickRefH = 360;
            flow.Reactions.Add(aviso);
            string path = FlowLibrary.Save(flow, "Farm");
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var card = PageField<ReactionCard>(page, "_card");
                    var picker = PageField<MacroPicker>(page, "_picker");
                    byte[] before = File.ReadAllBytes(path);
                    // Rodar um macro, on the card: "Gravar um macro novo" on top of its list.
                    card.ActControl.SelectedIndex = 1;
                    PumpFor(30);
                    Assert(picker.Visible, "a lista do Rodar um macro não abriu");
                    Key(picker, Keys.Home, false);
                    Equal("novo", picker.KeyboardItem, "no alto da lista do Rodar um macro não está Gravar um macro novo");
                    Key(picker, Keys.Enter, false);
                    Assert(OnPage35(form, "controle") && form.FlowRecordActive, "Gravar um macro novo, no Rodar um macro, não levou à gravação");
                    Equal("Para Farm | Vai rodar quando aparecer Aviso.", ForFlow352(form), "o cartão não disse que é o macro que a reação roda");
                    Assert(Equal35(before, File.ReadAllBytes(path)), "escolher Gravar um macro novo mudou a reação antes de gravar");
                    ClickControl(FormField<IconButton>(form, "btnBackToFlow"));
                    Assert(!form.FlowRecordActive && OnPage35(form, "fluxos"), "Voltar ao fluxo não terminou a espera");
                    Assert(Equal35(before, File.ReadAllBytes(path)), "desistir de gravar mudou a reação");

                    // The capture from the card: its Ação offers "Gravar um macro novo";
                    // the new picture waits for the macro.
                    CaptureRequest asked = null;
                    FlowsPage.CaptureForTests = delegate(CaptureRequest q)
                    {
                        asked = q;
                        return new CaptureResult { Frame = Backdrop(640, 360, 41), Cut = new Rectangle(120, 80, 60, 30), Act = "macro", RecordNew = true };
                    };
                    CallHidden(page, "DoCaptureLive", false);
                    Assert(asked != null && asked.ChooseAct && asked.OfferRecordNew, "a captura pelo cartão não ofereceu Gravar um macro novo");
                    Assert(OnPage35(form, "controle") && form.FlowRecordActive, "Gravar um macro novo, na captura, não levou à gravação");
                    Assert(Equal35(before, File.ReadAllBytes(path)), "a imagem nova entrou na reação antes do macro");
                    ClickControl(FormField<IconButton>(form, "btnBackToFlow"));
                    Assert(Equal35(before, File.ReadAllBytes(path)), "desistir do macro deixou a imagem nova na reação, sem o macro");
                    StringContains(page.MessageText, "Nada mudou na reação \"Aviso\"", "a página não disse que a reação ficou como estava");
                    // Once more, recorded: the picture and the macro arrive together.
                    CallHidden(page, "DoCaptureLive", false);
                    Assert(form.FlowRecordActive, "a segunda captura não levou à gravação");
                    SaveTakeAsGame35(form, 2);
                    InvokeForm(form, "FinishFlowRecord", new Type[0]);
                    var x = Flow.Load(path).Reactions[0];
                    Equal("macro", x.Act, "a reação não ficou rodando o macro novo");
                    Equal("Farm - Aviso.json", x.Macro, "o macro novo não foi ligado à reação");
                    Assert(x.Images.Count == 1 && x.Images[0].X == 120 && x.Images[0].W == 60, "a imagem nova não veio com o macro");
                    Equal(0, x.Clicks.Count, "os cliques da imagem antiga ficaram");
                    Equal("", x.SourceRecording ?? "", "a imagem do jogo ficou dizendo que veio da gravação");
                    StringContains(page.MessageText, "Farm - Aviso gravado e ligado a esta reação", "a página não disse que ligou o macro");
                });
            }
            finally { FlowsPage.CaptureForTests = null; FreshFlows(); DeleteMacros("Farm PC", "Farm - Aviso"); }
        }

        // The recording's window of a flow with one reaction ("Antiga").
        private static string ViewerFlow352(out RoundRecording rec, out Reaction old)
        {
            FreshFlows();
            FreshRecordingsDir();
            MacroLibrary.Ensure();
            SaveMacro(ClientMacro("Principal PC", 3), "Principal PC");
            SaveMacro(ClientMacro("Luta PC", 2), "Luta PC");
            var still = Backdrop(480, 270, 95);
            var sign = Sticker(90, 40, 41);
            rec = StillRound(12, delegate(int t) { var p = CopyOf(still); if (t >= 4 && t <= 6) Paste(p, sign, new Point(160, 60)); return p; }, DateTime.Now);
            old = Reaction35("Antiga", "continue");
            var f = new Flow { Name = "Fluxo da gravação", Main = "Principal PC.json", Recording = rec.Id };
            f.Reactions.Add(old);
            return FlowLibrary.Save(f, "Fluxo da gravação");
        }

        // 3.6: only a reaction that clicks goes on from the photo to what it
        // does (for the others the photo alone changes, and it is saved there).
        private static void Clicking352(string flowPath, string reactionId)
        {
            var f = Flow.Load(flowPath);
            var r = f.FindReaction(reactionId);
            r.Act = "clicks";
            r.Macro = "";
            r.Clicks = new List<ReactionClick> { new ReactionClick { X = 20, Y = 20, DelayAfterMs = 800 } };
            r.ClickRefW = 640;
            r.ClickRefH = 360;
            FlowLibrary.SaveOver(f, flowPath);
        }

        // From the photo to the Ação step, with the cut around the sign.
        private static void ToAct352(RecordingViewer v, RoundRecording rec, bool start)
        {
            v.GoTo(rec.ShotAt(5000));
            if (start) v.StartCut();
            v.MarksForTests.Set(new Rectangle(160, 60, 90, 40), null);
            v.Recount();
            WaitCount(v, "recorte");
            Assert(v.CanNext, "o recorte não deixou seguir: " + v.VerdictText);
            v.Next();
            PumpFor(30);
        }

        private static void TestViewerRecordNew352()
        {
            ResetFormState();
            RoundRecording rec;
            Reaction old;
            string flowPath = ViewerFlow352(out rec, out old);
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(120);
                    var page = FormField<FlowsPage>(form, "pageFlows");
                    // A new reaction: "Gravar um macro novo", second in the list.
                    DriveViewer(form, flowPath, null, delegate(RecordingViewer v)
                    {
                        ToAct352(v, rec, true);
                        v.ActControl.SelectedIndex = 1;
                        PumpFor(20);
                        Equal(FlowsPage.RecordNewItem, v.ActMacroControl.Items[1], "o segundo da lista não é Gravar um macro novo");
                        Assert(!v.CanSave, "sem macro nem Gravar um macro novo, Salvar ficou ativo");
                        v.ActMacroControl.SelectedIndex = 1;
                        PumpFor(20);
                        Assert(v.ActRecordNew && v.CanSave, "com Gravar um macro novo, Salvar não ficou ativo");
                        Equal("Salvar e gravar o macro", v.SaveCaption, "o botão não disse que o macro é gravado a seguir");
                        StringContains(v.VerdictText, "Se você desistir, ela fica sem macro", "o passo não disse o que fica se desistir");
                        CheckLayout(v, "passo Ação com Gravar um macro novo");
                        var err = v.Save();
                        Assert(err == null, "salvar com Gravar um macro novo falhou: " + err);
                        return v.SavedReactionId;
                    });
                    Assert(OnPage35(form, "controle") && form.FlowRecordActive, "depois de salvar, o app não foi gravar o macro da reação nova");
                    var made = Flow.Load(flowPath).Reactions.Find(r => r.Id != old.Id);
                    Assert(made != null && made.Act == "macro" && string.IsNullOrEmpty(made.Macro), "a reação nova não entrou no fluxo, esperando o macro");
                    Equal("Para Fluxo da gravação | Vai rodar quando aparecer " + made.Name + ".", ForFlow352(form), "o cartão não disse de que reação é o macro");
                    // Given up: it stays, without a macro, and it is said.
                    ClickControl(FormField<IconButton>(form, "btnBackToFlow"));
                    StringContains(page.MessageText, "ficou salva, ainda sem macro", "a página não disse que a reação nova ficou sem macro");
                    var kept = Flow.Load(flowPath).FindReaction(made.Id);
                    Assert(kept != null && kept.Act == "macro" && string.IsNullOrEmpty(kept.Macro), "desistir apagou a reação nova (ou deu a ela um macro)");

                    // One already in the flow: nothing of it changes until its macro exists.
                    Clicking352(flowPath, old.Id);
                    byte[] before = File.ReadAllBytes(flowPath);
                    Func<RecordingViewer, string> recut = delegate(RecordingViewer v)
                    {
                        Equal("Cut", v.ModeName, "Escolher na gravação não abriu no recorte");
                        ToAct352(v, rec, false);
                        v.ActControl.SelectedIndex = 1;
                        PumpFor(20);
                        v.ActMacroControl.SelectedIndex = 1;
                        PumpFor(20);
                        StringContains(v.VerdictText, "A reação só muda quando ele estiver gravado", "o passo não disse que a reação só muda com o macro");
                        var err = v.Save();
                        Assert(err == null, "salvar a reação que existe com Gravar um macro novo falhou: " + err);
                        return null;
                    };
                    DriveViewer(form, flowPath, old.Id, recut);
                    Assert(form.FlowRecordActive, "a reação que existe não foi gravar o macro dela");
                    Assert(Equal35(before, File.ReadAllBytes(flowPath)), "a reação que existe mudou antes do macro");
                    ClickControl(FormField<IconButton>(form, "btnBackToFlow"));
                    Assert(Equal35(before, File.ReadAllBytes(flowPath)), "desistir mudou a reação que existe");
                    StringContains(page.MessageText, "Nada mudou na reação \"Antiga\"", "a página não disse que a reação ficou como estava");
                    // Recorded: the new picture, where it came from and the macro, together.
                    DriveViewer(form, flowPath, old.Id, recut);
                    SaveTakeAsGame35(form, 2);
                    InvokeForm(form, "FinishFlowRecord", new Type[0]);
                    var y = Flow.Load(flowPath).FindReaction(old.Id);
                    Equal("macro", y.Act, "a reação que existe não ficou rodando o macro novo");
                    Equal("Fluxo da gravação - Antiga.json", y.Macro, "o macro novo não foi ligado à reação que existe");
                    Assert(y.Images.Count == 1 && y.Images[0].W == 90 && y.Images[0].H == 40, "a imagem nova não veio com o macro");
                    Equal(rec.Id, y.SourceRecording, "a reação não guardou de que gravação veio a imagem nova");
                }
            }
            finally { FreshFlows(); DeleteMacros("Principal PC", "Luta PC", "Fluxo da gravação - Antiga", "Fluxo da gravação - Reação 2"); }
        }

        // ---------------- the main's card ----------------

        private static void TestMainCard352()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            string other = SaveMacro(ClientMacro("De outro jogo", 2, "outro.exe"), "De outro jogo");
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    var nodeCard = PageField<NodeCard>(page, "_nodeCard");
                    var picker = PageField<MacroPicker>(page, "_picker");
                    ClickMap(map, map.CenterOfMain);
                    Assert(OwnVisibleState(nodeCard) && nodeCard.ForMain, "o clique no principal não abriu o cartão dele");
                    Assert(map.MainSelected, "o mapa não marcou o principal");
                    Assert(!nodeCard.WatchShown && !nodeCard.RemoveShown, "o cartão do principal ofereceu Só olhar ou Remover a ramificação");
                    Assert(!NodeMenuHas3515(nodeCard, "more", "watch") && !NodeMenuHas3515(nodeCard, "more", "remove"),
                           "Só olhar ou Remover a ramificação ficaram à vista no cartão do principal");
                    Equal("Enel-Portal", PaneTitle3515(nodeCard), "o cartão do principal não disse o nome dele");
                    StringContains(nodeCard.KindText, "primeiro macro · 3 passos", "o cartão não disse o que é o principal");
                    // Its name says whose it is.
                    Equal("Nova reação", nodeCard.AddCaption, "o cartão do principal não ofereceu uma reação dele");
                    Equal("Nova reação nesta etapa", PageField<IconButton>(nodeCard, "_add").AccessibleName, "o nome do Nova reação não disse de quem é");
                    CheckPage35(form, page, "Fluxos com o cartão do principal");
                    // Trocar o macro: its list, "Gravar um macro novo" on top.
                    ClickControl(nodeCard.MacroButton);
                    Assert(picker.Visible, "Trocar o macro, no principal, não abriu a lista");
                    Key(picker, Keys.Home, false);
                    Equal("novo", picker.KeyboardItem, "no alto da lista do principal não está Gravar um macro novo");
                    Key(picker, Keys.Escape, false);
                    // One of another game: asked first; Cancelar keeps the main.
                    var entry = MacroLibrary.All().Find(e => string.Equals(Path.GetFullPath(e.Path), Path.GetFullPath(other), StringComparison.OrdinalIgnoreCase));
                    Assert(entry != null, "o macro de outro jogo não está na Biblioteca (a prova não valeria)");
                    typeof(FlowsPage).GetField("_pickerFor", Hidden352).SetValue(page, "main");
                    var said = Answering("Cancelar", delegate { CallHidden(page, "Picked", entry); });
                    Assert(said != null && Array.Exists(said, t => t != null && t.Contains("Trocar o macro da etapa 1?")), "trocar por um de outro jogo não perguntou");
                    Assert(Array.Exists(said, t => t != null && t.Contains("Luta do boss (etapa)")), "a pergunta não disse qual parte não roda: " + string.Join(" | ", said));
                    Equal("Enel-Portal.json", Flow.Load(path).Main, "Cancelar trocou o principal");
                    typeof(FlowsPage).GetField("_pickerFor", Hidden352).SetValue(page, "main");
                    Answering("Trocar mesmo assim", delegate { CallHidden(page, "Picked", entry); });
                    Equal("De outro jogo.json", Flow.Load(path).Main, "Trocar mesmo assim não trocou o principal");
                    // Back to one of the same game: nothing asked.
                    var enel = MacroLibrary.All().Find(e => Path.GetFileNameWithoutExtension(e.Path) == "Enel-Portal");
                    typeof(FlowsPage).GetField("_pickerFor", Hidden352).SetValue(page, "main");
                    var asked = Answering("Cancelar", delegate { CallHidden(page, "Picked", enel); });
                    Assert(asked == null, "voltar a um principal do mesmo jogo perguntou");
                    Equal("Enel-Portal.json", Flow.Load(path).Main, "o principal não voltou");

                    // Gravar um novo: recorded in the flow's game and tied as the main
                    // (its selection remains open; only Recolher detalhes folds it).
                    if (!(OwnVisibleState(nodeCard) && nodeCard.ForMain)) ClickMap(map, map.CenterOfMain);
                    Assert(OwnVisibleState(nodeCard) && nodeCard.ForMain, "o cartão do principal não está aberto para Gravar um novo");
                    ChooseNode3515(nodeCard, "more", "record");
                    Assert(OnPage35(form, "controle") && form.FlowRecordActive, "Gravar um novo, no principal, não levou à gravação");
                    Equal("Para Farm do boss | Vai ser o macro da etapa 1, o que roda primeiro.", ForFlow352(form), "o cartão não disse que é o principal");
                    SaveTakeAsGame35(form, 4);
                    InvokeForm(form, "FinishFlowRecord", new Type[0]);
                    Equal("Farm do boss - etapa 1.json", Flow.Load(path).Main, "o macro novo não virou o principal");
                    Assert(OnPage35(form, "fluxos") && OwnVisibleState(nodeCard) && nodeCard.ForMain, "a página não voltou no cartão do principal");
                    Equal("Farm do boss - etapa 1", PaneTitle3515(nodeCard), "o cartão não mostrou o principal novo");
                    StringContains(page.MessageText, "Farm do boss - etapa 1 gravado e ligado ao fluxo, na etapa 1", "a página não disse que o principal novo foi ligado");
                    // Editar passos: the editor on the main's own file.
                    DriveEditorFrom35(delegate { ClickControl(PageField<IconButton>(nodeCard, "_edit")); },
                                      delegate(EditorForm ed) { SetFirstDelayAndSave35(ed, 1234); });
                    Equal(1234, Macro.Load(MacroLibrary.PathFor("Farm do boss - etapa 1")).Steps[0].DelayAfterMs, "os passos do principal não foram salvos no arquivo dele");
                    Equal("Farm do boss - etapa 1.json", Flow.Load(path).Main, "editar os passos trocou o principal");

                    // A flow without a main: the click opens the list, Gravar um macro novo on top.
                    var g = Flow.Load(path);
                    g.Main = "";
                    FlowLibrary.SaveOver(g, path);
                    page.ShowAgain(path, null);
                    PumpFor(30);
                    ClickMap(map, map.CenterOfMain);
                    Assert(picker.Visible && !OwnVisibleState(nodeCard), "sem principal, o clique não abriu a lista");
                    Key(picker, Keys.Home, false);
                    Equal("novo", picker.KeyboardItem, "sem principal, o alto da lista não é Gravar um macro novo");
                    Key(picker, Keys.Enter, false);
                    Assert(OnPage35(form, "controle") && form.FlowRecordActive, "sem principal, Gravar um macro novo não levou à gravação");
                    SaveTakeAsGame35(form, 2);
                    InvokeForm(form, "FinishFlowRecord", new Type[0]);
                    StringContains(Flow.Load(path).Main, "Farm do boss - etapa 1", "o macro gravado não virou o principal do fluxo sem o primeiro macro");

                    // A flow with a main and no reaction: the main's card takes the
                    // invitation's place (never both, one over the map).
                    var h = Flow.Load(path);
                    h.Reactions.Clear();
                    FlowLibrary.SaveOver(h, path);
                    page.ShowAgain(path, null);
                    PumpFor(30);
                    Assert(OwnVisibleState(nodeCard) && nodeCard.ForMain, "o cartão do principal não ficou aberto depois de ler o fluxo de novo");
                    // Re-selecting never folds the editor. The explicit detail
                    // toggle folds it without losing the main or inviting a
                    // second selection over the compact summary.
                    ClickMap(map, map.CenterOfMain);
                    Assert(nodeCard.Visible && nodeCard.ForMain && map.MainSelected && PageField<bool>(page, "_detailsOpen"), "o segundo clique no principal perdeu a seleção ou recolheu os detalhes sem pedido");
                    var detailsToggle = PageField<IconButton>(page, "_detailsToggle");
                    ClickControl(detailsToggle);
                    Assert(!nodeCard.Visible && map.MainSelected && !PageField<bool>(page, "_detailsOpen"), "Recolher detalhes não recolheu ou perdeu a seleção do principal");
                    // 3.5.15: folded, Detalhes waits in the map's heading (no bar of its own).
                    Assert(detailsToggle.Visible && detailsToggle.Parent == map && map.MainSelected, "sem reações, recolher os detalhes perdeu o caminho de volta");
                    ClickMap(map, map.CenterOfMain);
                    Assert(!nodeCard.Visible && map.MainSelected && !PageField<bool>(page, "_detailsOpen"), "selecionar o principal recolhido reabriu os detalhes sem pedido");
                    ClickControl(detailsToggle);
                    Assert(nodeCard.Visible && nodeCard.ForMain && map.MainSelected, "sem reações, mostrar detalhes não voltou ao principal");
                    CheckPage35(form, page, "Fluxos sem reações, com o cartão do principal");
                });
            }
            finally
            {
                FreshFlows();
                DeleteMacros("Enel-Portal", "Luta do boss", "De outro jogo", "Farm do boss - etapa 1", "Farm do boss - etapa 1 2");
            }
        }

        // ---------------- the Ação selector ----------------

        private static void TestActWidth352()
        {
            ResetFormState();
            RoundRecording rec;
            Reaction old;
            string flowPath = ViewerFlow352(out rec, out old);
            var problems = new List<string>();
            try
            {
                var settings = new Settings();
                var theme = Theme.Resolve(settings);
                var frame = Backdrop(640, 360, 31);
                Paste(frame, Sticker(70, 34, 5), new Point(200, 120));
                var list = FlowsPage.ActMacros("Principal PC.json");
                Action<string> check = delegate(string at)
                {
                    // The recording's window.
                    using (var v = new RecordingViewer(theme, settings, rec, flowPath, null, 0))
                    {
                        v.Show();
                        PumpFor(100);
                        ToAct352(v, rec, true);
                        v.ActControl.SelectedIndex = 1;
                        PumpFor(30);
                        if (v.ActControl.Left != v.ActMacroControl.Left || v.ActControl.Width != v.ActMacroControl.Width)
                            problems.Add("a " + at + ", na gravação, o seletor " + v.ActControl.Bounds + " e a lista " + v.ActMacroControl.Bounds + " não têm a mesma largura");
                        if (v.ActControl.Width - v.ActControl.OptionsRight > v.ActControl.LogicalToDeviceUnits(6))
                            problems.Add("a " + at + ", na gravação, as opções da Ação terminam em " + v.ActControl.OptionsRight + " num seletor de " + v.ActControl.Width);
                        string cut = ((ICutCheck)v.ActControl).CutReport();
                        if (cut != null) problems.Add("a " + at + ", na gravação: " + cut);
                        v.ActMacroControl.SelectedIndex = 1;
                        PumpFor(20);
                        CheckLayout(v, "passo Ação da gravação, com Gravar um macro novo, a " + at);
                        v.Close();
                    }
                    // The capture from the card.
                    var req = new CaptureRequest { Title = "Capturar no jogo · Reação 1", What = "a tela", WantClicks = true, ChooseAct = true, OfferRecordNew = true,
                                                   Act = "macro", Macros = list, MaxClicks = 20, Frozen = frame };
                    var res = RunCapture333(req, new ScriptedView(frame), delegate(CaptureBar bar, FreezeView fz)
                    {
                        if (fz == null) return false;
                        fz.Set(new Rectangle(200, 120, 70, 34), new List<Point>());
                        bar.Next();
                        PumpFor(20);
                        if (bar.ActControl.Left != bar.ActMacroControl.Left || bar.ActControl.Width != bar.ActMacroControl.Width)
                            problems.Add("a " + at + ", na captura, o seletor " + bar.ActControl.Bounds + " e a lista " + bar.ActMacroControl.Bounds + " não têm a mesma largura");
                        if (bar.ActControl.Width - bar.ActControl.OptionsRight > bar.ActControl.LogicalToDeviceUnits(6))
                            problems.Add("a " + at + ", na captura, as opções da Ação terminam em " + bar.ActControl.OptionsRight + " num seletor de " + bar.ActControl.Width);
                        Equal(FlowsPage.RecordNewItem, bar.ActMacroControl.Items[1], "na captura, o segundo da lista não é Gravar um macro novo");
                        bar.ActMacroControl.SelectedIndex = 1;
                        PumpFor(20);
                        if (!bar.ActRecordNew || !bar.CanSave || bar.SaveCaption != "Salvar e gravar o macro")
                            problems.Add("a " + at + ", na captura, Gravar um macro novo não deixou salvar dizendo que grava a seguir (" + bar.SaveCaption + ")");
                        CheckLayout(bar, "barra da captura no passo Ação, com Gravar um macro novo, a " + at);
                        CallHidden(bar, "Save");
                        return true;
                    });
                    if (res == null || !res.RecordNew || res.Act != "macro" || res.Macro != "")
                        problems.Add("a " + at + ", a captura não devolveu Gravar um macro novo (" + (res == null ? "nada" : res.Act + "/" + res.Macro + "/" + res.RecordNew) + ")");
                };
                check("100%");
                foreach (var at in new[] { new { Dpi = 120.0, Scale = 1.25f }, new { Dpi = 144.0, Scale = 1.5f } })
                    AtDpi(at.Dpi, delegate
                    {
                        try
                        {
                            Draw.TextScale = at.Scale;
                            check((int)(at.Scale * 100) + "%");
                        }
                        finally { Draw.TextScale = 1f; }
                    });
                Assert(problems.Count == 0, string.Join(" | ", problems.ToArray()));
            }
            finally { FreshFlows(); DeleteMacros("Principal PC", "Luta PC"); }
        }

        // ---------------- the photo, then the cut ----------------

        private static void DragPhoto352(RecordingViewer v, Point from, Point to)
        {
            var frame = ViewerField<Control>(v, "_frame");
            var a = v.MarksForTests.ToView(from);
            var b = v.MarksForTests.ToView(to);
            IntPtr la = (IntPtr)((a.Y << 16) | (a.X & 0xFFFF)), lb = (IntPtr)((b.Y << 16) | (b.X & 0xFFFF));
            SendMessage(frame.Handle, 0x0201, (IntPtr)1, la);
            SendMessage(frame.Handle, 0x0200, (IntPtr)1, lb);
            SendMessage(frame.Handle, 0x0202, IntPtr.Zero, lb);
            PumpFor(40);
        }

        private static void TestBrowseNoCut352()
        {
            ResetFormState();
            RoundRecording rec;
            Reaction old;
            string flowPath = ViewerFlow352(out rec, out old);
            try
            {
                var settings = new Settings();
                var theme = Theme.Resolve(settings);
                using (var v = new RecordingViewer(theme, settings, rec, flowPath, null, 0))
                {
                    v.Show();
                    PumpFor(100);
                    v.GoTo(rec.ShotAt(5000));
                    Equal("Browse", v.ModeName, "a janela não abriu na escolha da foto");
                    Assert(!v.MarksForTests.AllowCut, "na escolha da foto, a foto aceitava recorte");
                    DragPhoto352(v, new Point(160, 60), new Point(250, 100));
                    Assert(v.MarksForTests.Cut.IsEmpty, "arrastar na escolha da foto desenhou um recorte (que Criar reação apagava)");
                    StringContains(ViewerField<TextLabel>(v, "_say").Text, "o recorte vem depois", "a escolha da foto não disse a ordem");
                    // With room for it, the hint is on the side (it only goes when the side is short).
                    Assert(!v.SayDropped && OwnVisibleState(ViewerField<TextLabel>(v, "_say")), "com espaço, a janela escondeu a frase da escolha da foto");
                    // The cut starts in "Criar reação com esta tela": the same drag cuts.
                    v.StartCut();
                    Assert(v.MarksForTests.AllowCut, "Criar reação com esta tela não ligou o recorte");
                    DragPhoto352(v, new Point(160, 60), new Point(250, 100));
                    Assert(!v.MarksForTests.Cut.IsEmpty, "no recorte, o mesmo arrasto não recortou (a prova acima não valeria)");
                    // Back to the photo: no cut again.
                    v.Back();
                    Equal("Browse", v.ModeName, "Voltar não voltou à escolha da foto");
                    Assert(!v.MarksForTests.AllowCut, "de volta à escolha da foto, a foto continuou aceitando recorte");
                    v.Close();
                }
            }
            finally { FreshFlows(); DeleteMacros("Principal PC", "Luta PC"); }
        }

        // ---------------- the steps' editor ----------------

        private static Step Key352(int vk, int scan, string name, StepKind kind)
        {
            return new Step { KeyVk = vk, KeyScan = scan, KeyName = name, Kind = (int)kind, DelayAfterMs = 60 };
        }

        private static void TestEditorFixes352()
        {
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            Action<string> check = delegate(string at)
            {
                foreach (bool change in new[] { true, false })
                {
                    bool swap = change;
                    using (var f = Quiet<KeyPickForm>(delegate { return new KeyPickForm(theme, settings, swap ? "Trocar a tecla" : "Tecla", swap ? "do passo 25" : "", swap, delegate(int m, uint k) { return null; }); }))
                    {
                        f.Show();
                        PumpFor(40);
                        CheckLayout(f, (swap ? "Trocar a tecla" : "Tecla nova") + " a " + at);
                    }
                }
                // Three keys held one inside another (Shift, W, D): the numbers
                // start past their bars.
                using (var host = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                                             Bounds = new Rectangle(-3000, -3000, 720, 460), Opacity = 0 })
                {
                    var list = new StepList { Bounds = new Rectangle(0, 0, 700, 440) };
                    list.Steps.Add(Key352(160, 42, "Shift", StepKind.Down));
                    list.Steps.Add(Key352(87, 17, "W", StepKind.Down));
                    list.Steps.Add(Key352(68, 32, "D", StepKind.Down));
                    list.Steps.Add(Key352(68, 32, "D", StepKind.Up));
                    list.Steps.Add(Key352(87, 17, "W", StepKind.Up));
                    list.Steps.Add(Key352(160, 42, "Shift", StepKind.Up));
                    host.Controls.Add(list);
                    host.Show();
                    PumpFor(30);
                    list.Refresh();
                    PumpFor(20);
                    Assert(list.BracketsRight > list.LogicalToDeviceUnits(12), "a " + at + ", as barras não passariam da margem de antes (a prova não valeria)");
                    int gap = list.NumberLeft - list.BracketsRight;
                    Assert(gap >= list.LogicalToDeviceUnits(7), "a " + at + ", os números ficaram a " + gap + " px das barras das teclas");
                    host.Close();
                }
            };
            check("100%");
            foreach (var at in new[] { new { Dpi = 120.0, Scale = 1.25f }, new { Dpi = 144.0, Scale = 1.5f } })
                AtDpi(at.Dpi, delegate
                {
                    try
                    {
                        Draw.TextScale = at.Scale;
                        check((int)(at.Scale * 100) + "%");
                    }
                    finally { Draw.TextScale = 1f; }
                });
        }

        // ---------------- removing a reaction ----------------

        private static void TestRemoveShowsReaction352()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    var card = PageField<ReactionCard>(page, "_card");
                    ClickMap(map, map.CenterOfRow(map.Rows.FindIndex(r => r.Name == "Recompensa")));
                    Equal("Recompensa", PaneTitle3515(card), "o clique não escolheu a Recompensa");
                    string seen = null;
                    var watch = new System.Windows.Forms.Timer { Interval = 20 };
                    watch.Tick += delegate
                    {
                        foreach (Form f in Application.OpenForms)
                        {
                            var box = f as ChoiceForm;
                            if (box == null || !box.Visible) continue;
                            watch.Stop();
                            ReactionSummary sum = null;
                            foreach (var c in Tree(box)) { var s = c as ReactionSummary; if (s != null) sum = s; }
                            seen = sum == null ? "sem a reação" : (sum.HasPicture ? "com a imagem" : "sem a imagem") + " | " + sum.NameText + " | " + sum.WhereText;
                            try { CheckLayout(box, "pergunta de remover a reação"); }
                            catch (Exception ex) { seen += " | " + ex.Message; }
                            foreach (var c in Tree(box))
                            {
                                var b = c as IconButton;
                                if (b != null && b.Caption == "Cancelar") { ClickControl(b); return; }
                            }
                            box.Close();
                            return;
                        }
                    };
                    watch.Start();
                    try { ChooseCard3515(card, "more", "remove"); }
                    finally { watch.Stop(); watch.Dispose(); }
                    Equal("com a imagem | Recompensa | Etapa 1 · Enel-Portal", seen, "a pergunta de remover não mostrou a reação");
                    Assert(Flow.Load(path).Reactions.Exists(r => r.Name == "Recompensa"), "Cancelar removeu a reação");
                });
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss"); }
        }

        // ---------------- a reaction's pictures ----------------

        private static void TestImages352()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            SaveMacro(ClientMacro("Farm PC", 4), "Farm PC");
            var flow = new Flow { Name = "Farm", Main = "Farm PC.json" };
            flow.Reactions.Add(Reaction35("Aviso", "continue"));
            string path = FlowLibrary.Save(flow, "Farm");
            try
            {
                // The card: one more picture is shown, counted and said.
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var card = PageField<ReactionCard>(page, "_card");
                    Equal(1, card.PreviewCount, "a reação não começou com uma imagem");
                    FlowsPage.CaptureForTests = delegate(CaptureRequest q) { return new CaptureResult { Frame = Backdrop(640, 360, 43), Cut = new Rectangle(300, 200, 50, 30) }; };
                    CallHidden(page, "DoCaptureLive", true);
                    Equal(2, Flow.Load(path).Reactions[0].Images.Count, "Mais uma imagem não somou a imagem");
                    Equal(2, card.PreviewCount, "o cartão não contou as duas imagens");
                    Equal(1, card.PreviewShown, "o cartão não mostrou a imagem nova");
                    // 3.6: which one is in the numbers over the picture.
                    var which = PageField<NumberPills>(card, "_which");
                    Assert(OwnVisibleState(which), "com duas imagens, o cartão não mostrou os números delas");
                    Equal("Foto 2 de 2", which.AccessibleName, "o cartão não disse qual imagem é");
                    Assert(Math.Abs(card.PreviewAspect - 50 / 30.0) < 0.05, "a foto do cartão não desenhou a imagem nova (forma " + card.PreviewAspect + ")");
                    StringContains(page.MessageText, "Aviso agora tem 2 fotos: ela age quando qualquer uma aparecer", "a página não disse o que Mais uma imagem fez");
                    ClickControl(card.PreviewControl);
                    Equal(0, card.PreviewShown, "o clique na foto não mostrou a outra imagem");
                    Assert(Math.Abs(card.PreviewAspect - 40 / 30.0) < 0.05, "o clique não desenhou a primeira imagem (forma " + card.PreviewAspect + ")");
                    Equal("Foto 1 de 2", which.AccessibleName, "a primeira imagem não disse que é a 1 de 2");
                    CheckPage35(form, page, "Fluxos com duas imagens na reação");
                });
                // The reaction's window: each seen, the one shown changed or removed.
                var settings = new Settings();
                var theme = Theme.Resolve(settings);
                var r = Flow.Load(path).Reactions[0];
                r.Images.Add(new ReactionImage { Png = Sticker(40, 30, 77).ToPngBase64(), X = 70, Y = 70, W = 40, H = 30, RefW = 640, RefH = 360 });
                int asked = 0;
                CaptureFunc capture = delegate(CaptureRequest q, out string why)
                {
                    why = null;
                    asked++;
                    Assert(!q.WantClicks, "trocar uma de várias imagens pediu cliques");
                    return new CaptureResult { Frame = Backdrop(640, 360, 44), Cut = new Rectangle(400, 40, 44, 22) };
                };
                using (var f = new ReactionForm(theme, settings, 1, r, new List<LibraryEntry>(), capture, null))
                {
                    f.Show();
                    PumpFor(60);
                    Equal("Imagem 1 de 3", f.ImageAtText, "o Avançado não disse qual imagem mostra");
                    Equal("Trocar esta, no jogo", f.GrabCaption, "com várias imagens, Capturar no jogo não virou Trocar esta");
                    CheckLayout(f, "Avançado com três imagens");
                    ClickControl(PageField<IconButton>(f, "_imgNext"));
                    ClickControl(PageField<IconButton>(f, "_imgNext"));
                    Equal(2, f.ShownImage, "as setas não andaram pelas imagens");
                    Equal("Imagem 3 de 3", f.ImageAtText, "o Avançado não disse a imagem 3");
                    var firstPng = f.Working.Images[0].Png;
                    var secondPng = f.Working.Images[1].Png;
                    ClickControl(PageField<IconButton>(f, "_grab"));
                    Equal(1, asked, "Trocar esta não abriu a captura");
                    Assert(f.Working.Images.Count == 3 && f.Working.Images[2].X == 400 && f.Working.Images[2].W == 44, "Trocar esta não trocou a imagem 3");
                    Assert(f.Working.Images[0].Png == firstPng && f.Working.Images[1].Png == secondPng, "Trocar esta mexeu nas outras imagens");
                    ClickControl(PageField<IconButton>(f, "_imgPrev"));
                    Equal(1, f.ShownImage, "a seta de voltar não voltou");
                    ClickControl(PageField<IconButton>(f, "_onlyFirst"));
                    Assert(f.Working.Images.Count == 2 && f.Working.Images[0].Png == firstPng && f.Working.Images[1].X == 400, "Remover esta não tirou a imagem 2 (ou tirou outra)");
                    Equal("Imagem 2 de 2", f.ImageAtText, "depois de remover, o Avançado não mostrou a que ficou no lugar");
                    ClickControl(PageField<IconButton>(f, "_onlyFirst"));
                    Equal(1, f.Working.Images.Count, "Remover esta não deixou uma só");
                    Equal("Capturar no jogo", f.GrabCaption, "com uma imagem, o botão não voltou a Capturar no jogo");
                    Assert(!OwnVisibleState(PageField<IconButton>(f, "_imgNext")) && !OwnVisibleState(PageField<IconButton>(f, "_onlyFirst")), "com uma imagem, as setas ou Remover esta ficaram à vista");
                    f.Close();
                }
            }
            finally { FlowsPage.CaptureForTests = null; FreshFlows(); DeleteMacros("Farm PC"); }
        }

        // ---------------- one of several pictures replaced ----------------

        private static void TestReplaceShown352()
        {
            ResetFormState();
            RoundRecording rec;
            Reaction old;
            string flowPath = ViewerFlow352(out rec, out old);
            // "Antiga" with three pictures, the first cut from the recording at 0:01.
            var g = Flow.Load(flowPath);
            var a = g.Reactions[0];
            a.Images.Add(new ReactionImage { Png = Sticker(40, 30, 81).ToPngBase64(), X = 70, Y = 70, W = 40, H = 30, RefW = 640, RefH = 360 });
            a.Images.Add(new ReactionImage { Png = Sticker(40, 30, 82).ToPngBase64(), X = 200, Y = 120, W = 40, H = 30, RefW = 640, RefH = 360 });
            a.SourceRecording = rec.Id;
            a.SourceMs = 1000;
            FlowLibrary.SaveOver(g, flowPath);
            string png0 = a.Images[0].Png, png2 = a.Images[2].Png;
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var card = PageField<ReactionCard>(page, "_card");
                    Equal(3, card.PreviewCount, "a reação não começou com três imagens (a prova não valeria)");
                    // Escolher na gravação, the 2nd on show: the recording starts on its
                    // cut, and only it is replaced; the photo stays the first's.
                    card.ShowPicture(1);
                    Equal(1, card.PreviewShown, "o cartão não mostrou a imagem 2");
                    string mode = null;
                    Rectangle startCut = Rectangle.Empty;
                    Exception inside = null;
                    MainForm.ShowViewerForTests = delegate(RecordingViewer v)
                    {
                        try
                        {
                            v.Show();
                            PumpFor(150);
                            mode = v.ModeName;
                            startCut = v.MarksForTests.Cut;
                            // 3.6: it does not click: Usar esta foto saves it, and what it does stays.
                            ToAct352(v, rec, false);
                            Equal(old.Id, v.SavedReactionId, "Usar esta foto não salvou a imagem 2");
                            return v.SavedReactionId;
                        }
                        catch (Exception ex) { inside = ex; return null; }
                        finally { if (!v.IsDisposed) v.Close(); }
                    };
                    CallHidden(page, "DoPick", false);
                    MainForm.ShowViewerForTests = delegate(RecordingViewer v) { return null; };
                    if (inside != null) throw new Exception(inside.Message, inside);
                    Equal("Cut", mode, "Escolher na gravação não abriu no recorte");
                    Equal((int)Math.Round(70 * (480 / 640.0)), startCut.X, "o recorte começou numa imagem que não a 2, que estava à mostra");
                    var y = Flow.Load(flowPath).Reactions[0];
                    Equal(3, y.Images.Count, "Escolher na gravação, com a imagem 2 à mostra, não deixou as três imagens");
                    Assert(y.Images[0].Png == png0 && y.Images[2].Png == png2, "Escolher na gravação mexeu nas outras imagens");
                    Assert(y.Images[1].W == 90 && y.Images[1].H == 40, "a imagem 2 não foi trocada pelo recorte novo");
                    Assert(y.SourceRecording == rec.Id && y.SourceMs == 1000, "trocar a imagem 2 mudou a foto de onde veio a primeira (" + y.SourceMs + ")");
                    Equal("none", y.Act, "trocar a imagem 2 mudou o que a reação faz");
                    StringContains(page.MessageText, "A foto 2 da reação foi trocada pela da rodada. As outras continuam.", "a página não disse que só a imagem 2 mudou");
                    Equal(1, card.PreviewShown, "o cartão não continuou na imagem trocada");

                    // Capturar no jogo, the 3rd on show: only it; the photo stays.
                    card.ShowPicture(2);
                    CaptureRequest asked = null;
                    FlowsPage.CaptureForTests = delegate(CaptureRequest q) { asked = q; return new CaptureResult { Frame = Backdrop(640, 360, 45), Cut = new Rectangle(300, 200, 50, 30), Act = "none" }; };
                    CallHidden(page, "DoCaptureLive", false);
                    Assert(asked != null && asked.Title.StartsWith("Trocar a foto 3"), "a captura não disse que troca a imagem 3: " + (asked == null ? "nada" : asked.Title));
                    y = Flow.Load(flowPath).Reactions[0];
                    Equal(3, y.Images.Count, "Capturar no jogo, com a imagem 3 à mostra, não deixou as três imagens");
                    Assert(y.Images[2].X == 300 && y.Images[2].W == 50, "a imagem 3 não foi trocada pela do jogo");
                    Assert(y.Images[0].Png == png0 && y.Images[1].W == 90, "Capturar no jogo mexeu nas outras imagens");
                    Assert(y.SourceRecording == rec.Id && y.SourceMs == 1000, "trocar a imagem 3 apagou a foto de onde veio a primeira");
                    StringContains(page.MessageText, "A foto 3 de Antiga foi trocada por uma do jogo, agora. As outras continuam.", "a página não disse que só a imagem 3 mudou");

                    // The first, from the game: its photo from the recording goes with it.
                    card.ShowPicture(0);
                    FlowsPage.CaptureForTests = delegate(CaptureRequest q) { return new CaptureResult { Frame = Backdrop(640, 360, 46), Cut = new Rectangle(20, 20, 60, 20), Act = "none" }; };
                    CallHidden(page, "DoCaptureLive", false);
                    y = Flow.Load(flowPath).Reactions[0];
                    Assert(y.Images.Count == 3 && y.Images[0].W == 60 && y.Images[0].H == 20, "a imagem 1 não foi trocada pela do jogo");
                    Assert(y.Images[1].W == 90 && y.Images[2].W == 50, "trocar a imagem 1 mexeu nas outras");
                    Equal("", y.SourceRecording ?? "", "a imagem 1 trocada pela do jogo ficou com a foto da gravação da de antes");

                    // Gravar um macro novo from the capture, the 2nd on show: it waits
                    // for the macro, and then only the 2nd changes.
                    card.ShowPicture(1);
                    byte[] before = File.ReadAllBytes(flowPath);
                    FlowsPage.CaptureForTests = delegate(CaptureRequest q) { return new CaptureResult { Frame = Backdrop(640, 360, 47), Cut = new Rectangle(100, 100, 70, 35), Act = "macro", RecordNew = true }; };
                    CallHidden(page, "DoCaptureLive", false);
                    Assert(OnPage35(form, "controle") && form.FlowRecordActive, "Gravar um macro novo, na captura da imagem 2, não levou à gravação");
                    Assert(Equal35(before, File.ReadAllBytes(flowPath)), "a imagem 2 mudou antes do macro");
                    SaveTakeAsGame35(form, 2);
                    InvokeForm(form, "FinishFlowRecord", new Type[0]);
                    y = Flow.Load(flowPath).Reactions[0];
                    Equal("macro", y.Act, "a reação não ficou rodando o macro novo");
                    Assert(y.Images.Count == 3 && y.Images[1].W == 70 && y.Images[1].H == 35, "com o macro gravado, a imagem 2 não foi trocada (ou as outras sumiram): " + y.Images.Count);
                    Assert(y.Images[0].W == 60 && y.Images[2].W == 50, "com o macro gravado, as outras imagens mudaram");

                    // The same from the recording's Ação step, the 3rd on show.
                    Clicking352(flowPath, old.Id);
                    page.ShowAgain(flowPath, old.Id);
                    card.ShowPicture(2);
                    before = File.ReadAllBytes(flowPath);
                    inside = null;
                    MainForm.ShowViewerForTests = delegate(RecordingViewer v)
                    {
                        try
                        {
                            v.Show();
                            PumpFor(150);
                            ToAct352(v, rec, false);
                            v.ActControl.SelectedIndex = 1;
                            PumpFor(20);
                            v.ActMacroControl.SelectedIndex = 1;
                            PumpFor(20);
                            Assert(v.ActRecordNew, "o passo Ação não ficou em Gravar um macro novo");
                            var err = v.Save();
                            Assert(err == null, "salvar com Gravar um macro novo falhou: " + err);
                            return null;
                        }
                        catch (Exception ex) { inside = ex; return null; }
                        finally { if (!v.IsDisposed) v.Close(); }
                    };
                    CallHidden(page, "DoPick", false);
                    MainForm.ShowViewerForTests = delegate(RecordingViewer v) { return null; };
                    if (inside != null) throw new Exception(inside.Message, inside);
                    Assert(OnPage35(form, "controle") && form.FlowRecordActive, "Gravar um macro novo, na gravação da imagem 3, não levou à gravação");
                    Assert(Equal35(before, File.ReadAllBytes(flowPath)), "a imagem 3 mudou antes do macro");
                    SaveTakeAsGame35(form, 2);
                    InvokeForm(form, "FinishFlowRecord", new Type[0]);
                    y = Flow.Load(flowPath).Reactions[0];
                    Assert(y.Images.Count == 3 && y.Images[2].W == 90 && y.Images[2].H == 40, "com o macro gravado, a imagem 3 não foi trocada (ou as outras sumiram): " + y.Images.Count);
                    Assert(y.Images[0].W == 60 && y.Images[1].W == 70, "com o macro gravado, as outras imagens mudaram");
                    Equal("", y.SourceRecording ?? "", "trocar a imagem 3 deu à primeira a foto da gravação");
                });

                // The Avançado: "Trocar esta, da gravação" sends only the one on show
                // and puts back only it; the photo changes only with the first.
                var settings = new Settings();
                var theme = Theme.Resolve(settings);
                var r = Flow.Load(flowPath).Reactions[0];
                r.SourceRecording = rec.Id;
                r.SourceMs = 1000;
                string[] pngs = r.Images.ConvertAll(i => i.Png).ToArray();
                Reaction sent = null;
                var extras = new ReactionFormExtras
                {
                    HasRecording = true,
                    Pick = delegate(Reaction working, IWin32Window owner, out string why)
                    {
                        why = null;
                        sent = working;
                        return new ReactionPick { Image = new ReactionImage { Png = Sticker(33, 22, 90).ToPngBase64(), X = 5, Y = 6, W = 33, H = 22, RefW = 480, RefH = 270 },
                                                  SourceRecording = rec.Id, SourceMs = 7000, Act = working.Act, Macro = working.Macro ?? "" };
                    }
                };
                var problems = new List<string>();
                Action<string> layout = delegate(string at)
                {
                    using (var f = new ReactionForm(theme, settings, 1, r, new List<LibraryEntry>(), null, null, extras))
                    {
                        f.Show();
                        PumpFor(60);
                        if (f.PickCaption != "Trocar esta, da gravação") problems.Add("a " + at + ", com várias imagens, Escolher na gravação não virou Trocar esta: " + f.PickCaption);
                        var pick = PageField<IconButton>(f, "_pick");
                        if (pick.Width < pick.MinimumWidthForCaption) problems.Add("a " + at + ", Trocar esta, da gravação não cabe no botão (" + pick.Width + " < " + pick.MinimumWidthForCaption + ")");
                        // The whole window at each scale (3.5.3: at 150% its middle
                        // scrolls; it was taller than this screen, see
                        // tests/evidence/3.5.2/sonda-avancado-351-resultado.txt).
                        try { CheckLayout(f, "Avançado com três imagens a " + at); }
                        catch (Exception ex) { problems.Add(ex.Message); }
                        f.Close();
                    }
                };
                layout("100%");
                foreach (var at in new[] { new { Dpi = 120.0, Scale = 1.25f }, new { Dpi = 144.0, Scale = 1.5f } })
                    AtDpi(at.Dpi, delegate
                    {
                        try { Draw.TextScale = at.Scale; layout((int)(at.Scale * 100) + "%"); }
                        finally { Draw.TextScale = 1f; }
                    });
                Assert(problems.Count == 0, string.Join(" | ", problems.ToArray()));
                using (var f = new ReactionForm(theme, settings, 1, r, new List<LibraryEntry>(), null, null, extras))
                {
                    f.Show();
                    PumpFor(60);
                    ClickControl(PageField<IconButton>(f, "_imgNext"));
                    ClickControl(PageField<IconButton>(f, "_imgNext"));
                    Equal(2, f.ShownImage, "as setas não chegaram à imagem 3");
                    ClickControl(PageField<IconButton>(f, "_pick"));
                    Assert(sent != null && sent.Images.Count == 1 && sent.Images[0].Png == pngs[2], "a gravação não recebeu só a imagem à mostra");
                    Assert(f.Working.Images.Count == 3 && f.Working.Images[2].W == 33, "Trocar esta, da gravação não trocou a imagem 3");
                    Assert(f.Working.Images[0].Png == pngs[0] && f.Working.Images[1].Png == pngs[1], "Trocar esta, da gravação mexeu nas outras");
                    Assert(f.Working.SourceRecording == rec.Id && f.Working.SourceMs == 1000, "trocar a imagem 3 mudou a foto de onde veio a primeira (" + f.Working.SourceMs + ")");
                    // The first: the photo comes with it.
                    ClickControl(PageField<IconButton>(f, "_imgNext"));
                    Equal(0, f.ShownImage, "a seta não voltou à imagem 1");
                    ClickControl(PageField<IconButton>(f, "_pick"));
                    Assert(f.Working.Images.Count == 3 && f.Working.Images[0].W == 33 && f.Working.Images[2].W == 33 && f.Working.Images[1].Png == pngs[1], "Trocar esta, da gravação, na imagem 1, não trocou só ela");
                    Equal(7000, f.Working.SourceMs, "a imagem 1 trocada pela da gravação não trouxe a foto dela");
                    f.Close();
                }
            }
            finally { FlowsPage.CaptureForTests = null; MainForm.ShowViewerForTests = null; FreshFlows(); DeleteMacros("Principal PC", "Luta PC", "Fluxo da gravação - Antiga"); }
        }

        // ---------------- the name after a take ----------------

        private static void TestNameAfterTake352()
        {
            ResetFormState();
            try
            {
                using (var form = new ConcealedMainForm3521())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    GoTo(form, "controle");
                    FormField<Settings>(form, "_settings").Target = "desktop";   // as his: the PC's screen
                    // Typed as a person types (the window's own key messages; never
                    // SendKeys, which would type in the person's window), then
                    // "Salvar nome" clicked, or Enter.
                    foreach (var way in new[] { "Salvar nome", "Enter" })
                    {
                        string name = way == "Enter" ? "Macro do Enter" : "Macro do Adriner";
                        InvokeForm(form, "NewMacro", new Type[0]);
                        Record(form, 2);
                        string typed = null;
                        var watch = new System.Windows.Forms.Timer { Interval = 20 };
                        watch.Tick += delegate
                        {
                            foreach (Form f in Application.OpenForms)
                            {
                                var box = f as ChoiceForm;
                                if (box == null || !box.Visible) continue;
                                watch.Stop();
                                var field = (TextField)typeof(ChoiceForm).GetField("_field", Hidden352).GetValue(box);
                                if (field == null) { box.Close(); return; }
                                foreach (char ch in name) SendMessage(field.Handle, 0x0102, (IntPtr)ch, IntPtr.Zero);
                                typed = field.Text;
                                if (way == "Enter") { SendMessage(field.Handle, 0x0100, (IntPtr)0x0D, IntPtr.Zero); return; }
                                foreach (var c in Tree(box))
                                {
                                    var b = c as IconButton;
                                    if (b != null && b.Caption == "Salvar nome") { ClickControl(b); return; }
                                }
                                box.Close();
                                return;
                            }
                        };
                        watch.Start();
                        try { InvokeForm(form, "StopRecording", new Type[0]); }
                        finally { watch.Stop(); watch.Dispose(); }
                        InvokeForm(form, "ExitCompact", new Type[0]);
                        form.Opacity = 0;
                        Equal(name, typed, "o que foi digitado não ficou no campo do nome (" + way + ")");
                        Assert(File.Exists(MacroLibrary.PathFor(name)), "com o nome digitado e " + way + ", o macro não ficou com o nome novo");
                        Equal(MacroLibrary.PathFor(name), SlotString(Slot(form, 0), "Path"), "a vaga não ficou com o macro de nome novo (" + way + ")");
                    }
                }
            }
            finally { DeleteMacros("Macro do Adriner", "Macro do Enter"); ResetFormState(); }
        }
    }
}
