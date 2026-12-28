using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.6: the Fluxos page: its first page, the map seen near and from afar,
    // the panel with nothing chosen, Mais opções as a draft and Recuperar se
    // travar. The real page, out of sight; no flow runs here.
    internal static partial class RegressionTests
    {
        private static void RegisterFlows36Tests()
        {
            RegisterFlowDraft36Tests();
            Run("3.6 Fluxos: sem nenhum fluxo, o que é, por onde começar e o exemplo, inteiros em cada tamanho", TestNoFlowYet36);
            Run("3.6 Fluxos: com nada escolhido, o painel é o do fluxo inteiro, e cada ajuste é salvo", TestFlowSettingsPane36);
            Run("3.6 Fluxos: o título do painel diz o que está escolhido e onde", TestPaneHeading36);
            Run("3.6 Fluxos: a lista da etapa diz a ordem, o que fica de fora e leva ao mapa", TestStageList36);
            Run("3.6 Mais opções: nada vai ao arquivo antes de Aplicar; Cancelar volta ao que estava", TestOptionsDraft36);
            Run("3.6 Mais opções: valer em qualquer etapa muda o que vem depois, dito antes de aplicar", TestOptionsAnywhere36);
            Run("3.6 Recuperar se travar: ligar, mudar os minutos, desligar e ligar de novo", TestTaughtRecovery36);
            Run("3.6 Recuperar se travar: o que falta mostrar e a reação que faz outra coisa", TestRecoveryLacks36);
            Run("3.6 Testar foto: achou, não achou e sem imagem do jogo; a resposta não passa a outra reação", TestPhotoTried36);
            Run("3.6 mapa: perto e longe trocam uma vez só, e o que está sob o mouse não sai de lá", TestMapLevels36);
            Run("3.6 mapa: estreito, uma coluna só, com tudo ao alcance", TestMapNarrow36);
            Run("3.6 mapa: Ver tudo, aproximar, afastar e as setas de acima e abaixo", TestMapButtons36);
            Run("3.6 mapa: cada convite responde no lugar em que é desenhado", TestMapInvites36);
        }

        // ---- helpers ----

        private static void WithFlow36(Flow flow, bool wide, Action<MainForm, FlowsPage, string> check)
        {
            ResetFormState();
            Macros3515();
            string path = FlowLibrary.Save(flow, flow.Name);
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    page.SetWide(wide);
                    page.Reload(path);
                    PumpFor(60);
                    check(form, page, path);
                });
            }
            finally { Cleanup3515(); }
        }

        private static Reaction Saved36(string path, string id) { return Flow.Load(path).FindReaction(id); }

        // The page's map by itself, at a size of the test's.
        private static FlowMap AloneMap36(FlowMap from, Size size)
        {
            return new FlowMap
            {
                Overview = true, Size = size, Rows = from.Rows, MainName = from.MainName, MainSub = from.MainSub, MainLoop = from.MainLoop,
                MainNumber = from.MainNumber, MainLine = from.MainLine, MainSpeech = from.MainSpeech, AddText = from.AddText
            };
        }

        private static Point Middle36(RectangleF r) { return new Point((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2)); }
        private static Point Middle36(Rectangle r) { return new Point(r.X + r.Width / 2, r.Y + r.Height / 2); }

        // ---- the first page ----

        private static void TestNoFlowYet36()
        {
            using (var host = new QuietForm { ClientSize = new Size(1400, 900) })
            using (var w = new FlowWelcome())
            {
                host.Controls.Add(w);
                foreach (var room in new[] { new Size(1334, 660), new Size(1100, 620), new Size(764, 560), new Size(640, 480) })
                {
                    string at = " (" + room.Width + "×" + room.Height + ")";
                    w.Set(true, null);
                    w.Arrange(new Rectangle(16, 16, room.Width, room.Height));
                    Equal("Um fluxo olha a tela e decide sozinho", w.Head.Text, "o que é um fluxo" + at);
                    Equal("Escolher o primeiro macro|Gravar um macro", w.First.Caption + "|" + w.Record.Caption, "por onde começar, com macros" + at);
                    Assert(OwnVisibleState(w.Record) && OwnVisibleState(w.Import), "faltou um caminho" + at);
                    CheckLayout(w, "primeira página dos Fluxos" + at);
                    w.Set(false, null);
                    w.Arrange(new Rectangle(16, 16, room.Width, room.Height));
                    Equal("Gravar o primeiro macro", w.First.Caption, "por onde começar, sem nenhum macro" + at);
                    Assert(!OwnVisibleState(w.Record), "gravar foi oferecido duas vezes" + at);
                    CheckLayout(w, "primeira página dos Fluxos, sem macros" + at);
                    w.Set(false, "A pasta dos fluxos está em uso por outro programa. Feche-o e tente de novo.");
                    w.Arrange(new Rectangle(16, 16, room.Width, room.Height));
                    Equal("Não consegui abrir seus fluxos|Tentar novamente", w.Head.Text + "|" + w.First.Caption, "a pasta que não abriu" + at);
                    StringContains(w.Body.Text, "em uso por outro programa", "o motivo" + at);
                    Assert(!OwnVisibleState(w.Import) && !OwnVisibleState(w.Record), "sem ler a pasta, ofereceu criar" + at);
                    CheckLayout(w, "fluxos ilegíveis" + at);
                }
            }
            // In the page: the first macro is asked over it, and nothing is made before.
            ResetFormState();
            Macros3515();
            try
            {
                foreach (bool wide in new[] { false, true })
                    WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                    {
                        page.SetWide(wide);
                        PumpFor(60);
                        var welcome = PageField<FlowWelcome>(page, "_welcome");
                        Assert(OwnVisibleState(welcome) && !OwnVisibleState(page.MapControl) && !OwnVisibleState(PageField<Card>(page, "_pane")), "sem fluxo, a página não abriu no começo");
                        CheckLayout(form, "Fluxos sem nenhum fluxo" + (wide ? ", grande" : ", pequena"));
                        ClickControl(welcome.First); PumpFor(40);
                        var picker = PageField<MacroPicker>(page, "_picker");
                        Assert(OwnVisibleState(picker), "Escolher o primeiro macro não abriu a lista");
                        Assert(picker.Top >= 0 && picker.Bottom <= page.ClientSize.Height, "a lista saiu da página");
                        picker.Close();
                        PumpFor(20);
                        Equal(0, FlowLibrary.All().Count, "um fluxo nasceu sem ninguém escolher o macro");
                    });
            }
            finally { Cleanup3515(); }
        }

        // ---- the panel ----

        private static void TestFlowSettingsPane36()
        {
            foreach (bool wide in new[] { true, false })
                WithFlow36(BossFlow35(), wide, delegate(MainForm form, FlowsPage page, string path)
                {
                    string at = wide ? " (grande)" : " (pequena)";
                    CallHidden(page, "ShowSettings"); PumpFor(30);
                    Assert(SettingsShown36(page), "com nada escolhido, o painel não é o do fluxo" + at);
                    Equal("Farm do boss|Ajustes do fluxo inteiro", PageField<TextLabel>(page, "_paneTitle").Text + "|" + PageField<TextLabel>(page, "_paneSubtitle").Text, "o título do painel" + at);
                    Assert(!OwnVisibleState(PageField<IconButton>(page, "_paneMore")), "o ⋯ de um item apareceu sem item" + at);
                    CheckPage35(form, page, "ajustes do fluxo" + at);
                    // Until when.
                    var loop = PageField<Segmented>(page, "_loop");
                    var minutes = PageField<Stepper>(page, "_minutes");
                    int own = Flow.Load(path).MaxMinutes;
                    Assert(!OwnVisibleState(PageField<SettingLine>(page, "_minutesLine")), "os minutos apareceram sem valer" + at);
                    loop.SelectedIndex = 1; PumpFor(30);
                    Equal("time/" + own, Flow.Load(path).LoopMode + "/" + Flow.Load(path).MaxMinutes, "Por um tempo trocou os minutos do fluxo" + at);
                    Assert(OwnVisibleState(PageField<SettingLine>(page, "_minutesLine")), "os minutos não apareceram" + at);
                    minutes.Value = 45; PumpFor(30);
                    Equal(45, Flow.Load(path).MaxMinutes, "os minutos não foram salvos" + at);
                    StringContains(string.Join(" · ", PageField<string[]>(page, "_stateParts")), "termina depois de 45 min", "a linha sob o título" + at);
                    CheckPage35(form, page, "ajustes por um tempo" + at);
                    loop.SelectedIndex = 0; PumpFor(30);
                    Equal("infinite/45", Flow.Load(path).LoopMode + "/" + Flow.Load(path).MaxMinutes, "voltar a Até eu parar perdeu os minutos" + at);
                    // Nothing recorded and no recovery: neither row has anything to say.
                    Assert(!OwnVisibleState(PageField<SettingLine>(page, "_recoveriesLine")) && !OwnVisibleState(PageField<NoteBox>(page, "_noMain")), "uma linha sem sentido apareceu" + at);
                    Assert(!OwnVisibleState(PageField<IconButton>(page, "_paneOpen")) && !OwnVisibleState(PageField<ThumbStrip>(page, "_photosStrip")), "ofereceu abrir fotos que não existem" + at);
                    Equal("Fotografar uma rodada", PageField<IconButton>(page, "_paneRecord").Caption, "o convite das fotos" + at);
                    // It stays so when the flow is read again; choosing something ends it.
                    page.Reload(path); PumpFor(30);
                    Assert(SettingsShown36(page), "ler o fluxo de novo escolheu uma reação sozinho" + at);
                    CallHidden(page, "ChooseMain"); PumpFor(30);
                    Assert(!SettingsShown36(page), "a etapa 1 escolhida, e o painel ainda é o do fluxo" + at);
                });
            // Its first macro gone from the Library: said, with the way to another.
            var lost = BossFlow35();
            lost.Main = "Sumiu.json";
            WithFlow36(lost, true, delegate(MainForm form, FlowsPage page, string path)
            {
                CallHidden(page, "ShowSettings"); PumpFor(30);
                var note = PageField<NoteBox>(page, "_noMain");
                Assert(OwnVisibleState(note) && note.Text.Contains("não está mais na Biblioteca"), "o macro que sumiu não foi dito: " + note.Text);
                Equal("Escolher outro", note.Way, "a saída");
                CheckPage35(form, page, "ajustes, macro sumido");
            });
            Reaction trigger, back;
            var recovers = RecoveryFlow36(out trigger, out back);
            recovers.Main = "Enel-Portal.json";
            WithFlow36(recovers, true, delegate(MainForm form, FlowsPage page, string path)
            {
                CallHidden(page, "ShowSettings"); PumpFor(30);
                Assert(OwnVisibleState(PageField<SettingLine>(page, "_recoveriesLine")), "com uma recuperação, faltou o limite delas");
                PageField<Stepper>(page, "_recoveries").Value = 1; PumpFor(30);
                Equal(1, Flow.Load(path).MaxRecoveries, "o limite de recuperações não foi salvo");
                Equal(" vez", PageField<Stepper>(page, "_recoveries").Suffix, "uma só, no singular");
                CheckPage35(form, page, "ajustes com recuperação");
            });
        }

        private static void TestPaneHeading36()
        {
            var flow = BossFlow35();
            Reaction gone = flow.Reactions[0], boss = flow.Reactions[1], prize = flow.Reactions[2];
            WithFlow36(flow, true, delegate(MainForm form, FlowsPage page, string path)
            {
                Func<string> heading = delegate { PumpFor(20); return PageField<TextLabel>(page, "_paneTitle").Text + "|" + PageField<TextLabel>(page, "_paneSubtitle").Text; };
                CallHidden(page, "ChooseMain");
                Equal("Enel-Portal|Etapa 1 · o fluxo começa aqui", heading(), "a primeira etapa");
                CallHidden(page, "ChooseNode", boss.Next.Id);
                Equal("Luta do boss|Etapa 2 · depois de Tela do chefão", heading(), "a segunda");
                CallHidden(page, "ChooseNode", gone.Next.Id);
                StringContains(heading(), "Depois de Desconectou", "uma espera");
                CallHidden(page, "ChooseReaction", gone.Id);
                Equal("Desconectou|Vale em qualquer etapa", heading(), "a de qualquer etapa");
                CallHidden(page, "ChooseReaction", prize.Id);
                Equal("Recompensa|Etapa 1 · Enel-Portal", heading(), "uma da etapa 1");
                CallHidden(page, "ChooseReaction", boss.Next.Reactions[0].Id);
                Equal("Boss derrotado|Etapa 2 · Luta do boss", heading(), "uma da etapa 2");
                CallHidden(page, "DoEditReaction");
                Equal("Boss derrotado|Mais opções", heading(), "Mais opções");
                var back = PageField<IconButton>(page, "_paneBack");
                Assert(OwnVisibleState(back), "Mais opções sem o caminho de volta");
                OptionsNow36(page).Recovery = true;
                Equal("Recuperar se travar|Boss derrotado", heading(), "a segunda página");
                ClickControl(back);
                Equal("Boss derrotado|Mais opções", heading(), "a volta foi direto à reação");
                ClickControl(back);
                Equal("Boss derrotado|Etapa 2 · Luta do boss", heading(), "a volta à reação");
                Assert(!OwnVisibleState(back) && OptionsNow36(page) == null, "a volta ficou sem para onde ir");
            });
        }

        private static void TestStageList36()
        {
            var flow = BossFlow35();
            Reaction gone = flow.Reactions[0], boss = flow.Reactions[1], prize = flow.Reactions[2];
            WithFlow36(flow, true, delegate(MainForm form, FlowsPage page, string path)
            {
                var card = PageField<NodeCard>(page, "_nodeCard");
                CallHidden(page, "ChooseMain"); PumpFor(30);
                Equal("Desconectou: Em qualquer etapa | Tela do chefão: Passa para a etapa 2 | Recompensa: Olha e fica na etapa", card.LooksText, "o que a etapa 1 olha, na ordem");
                Assert(!card.LookFor(boss.Id).Look.CanRise && card.LookFor(prize.Id).Look.CanRise, "a primeira do grupo pode subir, ou a segunda não");
                CallHidden(page, "ChooseNode", boss.Next.Id); PumpFor(30);
                // The one of any stage, left out of this one.
                card.GlobalToggleFor(gone.Id).Checked = false; PumpFor(30);
                Assert(Flow.Load(path).FindNode(boss.Next.Id).SkipGlobals.Contains(gone.Id), "a etapa continuou olhando a reação deixada de fora");
                StringContains(card.LooksText, "Desconectou: Não olha nesta etapa", "a lista não disse que ela ficou de fora");
                Equal(0, Flow.Load(path).MainSkipGlobals.Count, "deixar de fora aqui valeu para a etapa 1");
                card.GlobalToggleFor(gone.Id).Checked = true; PumpFor(30);
                Assert(!Flow.Load(path).FindNode(boss.Next.Id).SkipGlobals.Contains(gone.Id), "a reação não voltou à etapa");
                CheckPage35(form, page, "a lista da etapa 2");
                // One of the list, chosen: the map goes to it when it is out of sight.
                var map = page.MapControl;
                CallHidden(page, "ChooseMain"); PumpFor(30);
                int at = map.Rows.FindIndex(x => x.Id == prize.Id);
                var screen = new Rectangle(Point.Empty, map.ClientSize);
                CallHidden(map, "Own", 1.6, -5000.0, -5000.0, false);
                Assert(!screen.Contains(map.CenterOfRow(at)), "a reação não saiu do mapa (a prova não valeria)");
                ClickAt36(card.LookFor(prize.Id), new Point(20, 10)); PumpFor(30);
                Equal(prize.Id, PageField<string>(page, "_selectReaction"), "a lista não escolheu a reação");
                Assert(screen.Contains(map.CenterOfRow(at)), "a reação escolhida na lista ficou fora do mapa: " + map.CenterOfRow(at));
                Equal(160, map.ZoomPercent, "ir até ela mudou o zoom");
            });
        }

        // ---- Mais opções ----

        private static void TestOptionsDraft36()
        {
            var flow = BossFlow35();
            string id = flow.Reactions[2].Id;
            foreach (bool wide in new[] { true, false })
                WithFlow36(flow, wide, delegate(MainForm form, FlowsPage page, string path)
                {
                    string at = wide ? " (grande)" : " (pequena)";
                    CallHidden(page, "ChooseReaction", id);
                    var o = Options36(page);
                    Assert(!o.HasChanges && !OwnVisibleState(o.ApplyButton.Parent), "nada mudou, e já havia o que aplicar" + at);
                    CheckPage35(form, page, "Mais opções" + at);
                    var files = new WorkspaceFiles3510();
                    OptionName36(o, "Baú aberto");
                    o.WaitControl.Value = 1500;
                    o.WhereControl.SelectedIndex = 1;
                    o.OnControl.Checked = false;
                    PumpFor(20);
                    Assert(o.HasChanges && OwnVisibleState(o.ApplyButton.Parent), "a mudança não ofereceu Aplicar" + at);
                    Equal("Baú aberto/1500/all/True", o.Working.Name + "/" + o.Working.ActDelayMs + "/" + o.Working.Where + "/" + o.Working.Off, "o rascunho" + at);
                    files.Unchanged("mudar sem aplicar" + at);
                    CheckPage35(form, page, "Mais opções mudadas" + at);
                    // The key that runs the flow waits for the draft.
                    Equal("Atalho pausado durante a edição", page.ShortcutBlock, "a tecla rodaria o fluxo sem o que está escrito" + at);
                    ClickControl(o.CancelButton); PumpFor(20);
                    Assert(!o.HasChanges && o.NameField.Text == "Recompensa" && o.WaitControl.Value == 0 && o.OnControl.Checked, "Cancelar não voltou ao que estava" + at);
                    files.Unchanged("cancelar" + at);
                    Assert(string.IsNullOrEmpty(page.ShortcutBlock), "cancelado o rascunho, a tecla continuou parada: " + page.ShortcutBlock + at);
                    // Applied, at once and as one change.
                    OptionName36(o, "Baú aberto");
                    o.WaitControl.Value = 1500;
                    ClickControl(o.ApplyButton); PumpFor(40);
                    var saved = Saved36(path, id);
                    Equal("Baú aberto/1500/near/False", saved.Name + "/" + saved.ActDelayMs + "/" + saved.Where + "/" + saved.Off, "o que foi aplicado" + at);
                    o = OptionsNow36(page);
                    Assert(o != null && !o.HasChanges, "aplicado, o rascunho continuou" + at);
                    // Leaving with something typed asks; staying keeps it.
                    OptionName36(o, "Outro nome");
                    Answering("Continuar editando", delegate { CallHidden(page, "ChooseMain"); });
                    Assert(OptionsNow36(page) != null && OptionsNow36(page).HasChanges && PageField<string>(page, "_selectReaction") == id, "continuar editando perdeu o rascunho" + at);
                    Answering("Aplicar", delegate { CallHidden(page, "ChooseMain"); });
                    PumpFor(20);
                    Equal("Outro nome", Saved36(path, id).Name, "aplicar ao sair não salvou" + at);
                    Assert(OptionsNow36(page) == null && PageField<bool>(page, "_selectMain"), "aplicado, não foi para onde a pessoa quis ir" + at);
                });
        }

        private static void TestOptionsAnywhere36()
        {
            var flow = BossFlow35();
            string lost = flow.Reactions[1].Next.Reactions[1].Id;
            WithFlow36(flow, true, delegate(MainForm form, FlowsPage page, string path)
            {
                CallHidden(page, "ChooseReaction", lost);
                var o = Options36(page);
                Equal("", o.NoteText, "um aviso sem mudança");
                Equal("Desligado", o.RecoverRow.State, "a recuperação desligada");
                o.AnywhereControl.Checked = true; PumpFor(20);
                StringContains(o.NoteText, "Depois passa a ser Fica", "o que muda ao valer em qualquer etapa");
                Equal("Só numa etapa", o.RecoverRow.State, "a recuperação, numa de qualquer etapa");
                CheckPage35(form, page, "valendo em qualquer etapa");
                string said = null;
                o.Told += delegate(string s) { said = s; };
                ClickControl(o.RecoverRow); PumpFor(20);
                Assert(!o.Recovery && said != null && said.Contains("vale para uma etapa"), "abriu uma recuperação que não pode existir: " + said);
                ClickControl(o.ApplyButton); PumpFor(40);
                var now = Flow.Load(path);
                var saved = now.FindReaction(lost);
                Equal("True/continue/", saved.Everywhere + "/" + saved.Then + "/" + now.NodeOf(lost), "o que foi salvo");
                Equal("Derrota|Mais opções", PageField<TextLabel>(page, "_paneTitle").Text + "|" + PageField<TextLabel>(page, "_paneSubtitle").Text, "aplicar tirou a pessoa de onde estava");
            });
        }

        // ---- Recuperar se travar ----

        private static void TestTaughtRecovery36()
        {
            Reaction trigger, back;
            var flow = RecoveryFlow36(out trigger, out back);
            flow.Main = "Enel-Portal.json";
            string id = trigger.Id;
            foreach (bool wide in new[] { true, false })
                WithFlow36(flow, wide, delegate(MainForm form, FlowsPage page, string path)
                {
                    string at = wide ? " (grande)" : " (pequena)";
                    CallHidden(page, "ChooseReaction", id);
                    var o = Options36(page);
                    Equal("Após 5 min", o.RecoverRow.State, "a linha de Recuperar" + at);
                    ClickControl(o.RecoverRow); PumpFor(30);
                    Assert(o.Recovery, "Recuperar se travar não abriu" + at);
                    CheckPage35(form, page, "Recuperar se travar, ligada" + at);
                    Equal("", o.LacksText, "uma recuperação inteira diz que falta algo" + at);
                    Equal("Desligar|Aplicar", o.CancelButton.Caption + "|" + o.ApplyButton.Caption, "os botões, ligada" + at);
                    Assert(!o.ApplyButton.Enabled, "nada mudou, e Aplicar responde" + at);
                    o.MinutesControl.Value = 8; PumpFor(20);
                    Assert(o.HasChanges && o.ApplyButton.Enabled, "mudar os minutos não pediu para aplicar" + at);
                    Equal(5, Saved36(path, id).StallAfterMinutes, "os minutos foram salvos antes de Aplicar" + at);
                    ClickControl(o.ApplyButton); PumpFor(40);
                    Equal(8, Saved36(path, id).StallAfterMinutes, "os minutos novos" + at);
                    // Off: what was taught stays, and its minutes too, for the next time.
                    o = OptionsNow36(page);
                    ClickControl(o.CancelButton); PumpFor(40);
                    var saved = Saved36(path, id);
                    Equal("-1/True/1", saved.StallAfterMinutes + "/" + saved.Off + "/" + saved.Next.Reactions.Count, "desligar" + at);
                    o = OptionsNow36(page);
                    Assert(o != null && o.Recovery, "desligar fechou a página" + at);
                    Equal("Ligar", o.ApplyButton.Caption, "a volta" + at);
                    Equal(8, o.MinutesControl.Value, "desligar esqueceu os minutos" + at);
                    CheckPage35(form, page, "Recuperar se travar, desligada" + at);
                    ClickControl(o.ApplyButton); PumpFor(40);
                    saved = Saved36(path, id);
                    Equal("8/False", saved.StallAfterMinutes + "/" + saved.Off, "ligar de novo" + at);
                });
        }

        private static void TestRecoveryLacks36()
        {
            Reaction trigger, back;
            var flow = RecoveryFlow36(out trigger, out back);
            flow.Main = "Enel-Portal.json";
            trigger.StallAfterMinutes = 0;
            trigger.Next.Reactions.Clear();
            var click = Reaction35("Baú", "continue");
            click.Act = "clicks";
            click.Clicks.Add(new ReactionClick { X = 20, Y = 20, DelayAfterMs = 100 });
            flow.Reactions.Add(click);
            WithFlow36(flow, true, delegate(MainForm form, FlowsPage page, string path)
            {
                CallHidden(page, "ChooseReaction", trigger.Id);
                var o = Options36(page);
                o.Recovery = true; PumpFor(30);
                StringContains(o.StartText, "Falta mostrar", "a tela do começo que falta");
                Assert(OwnVisibleState(o.StartButton) && o.StartButton.Caption == "Mostrar", "não ofereceu mostrar a tela do começo");
                StringContains(o.LacksText.ToLowerInvariant(), "falta mostrar a tela do começo", "o que falta para ligar");
                Assert(!o.ApplyButton.Enabled, "ligaria uma recuperação que nunca volta");
                CheckPage35(form, page, "Recuperar se travar, incompleta");
                Equal(0, Saved36(path, trigger.Id).StallAfterMinutes, "a recuperação incompleta foi ligada");
                // One that clicks does something else: only on the person's word
                // it changes to what a recovery asks for.
                CallHidden(page, "ChooseReaction", click.Id);
                o = Options36(page);
                o.Recovery = true; PumpFor(30);
                Assert(OwnVisibleState(o.SuitButton) && !OwnVisibleState(o.StartButton.Parent), "a que clica foi tratada como pronta para recuperar");
                CheckPage35(form, page, "Recuperar se travar, reação que clica");
                Equal("clicks", Saved36(path, click.Id).Act, "abrir a página já mudou a reação");
                ClickControl(o.SuitButton); PumpFor(40);
                var draft = o.Working;
                Equal("none/switch/True", draft.Act + "/" + draft.Then + "/" + (draft.Next != null && draft.Next.IsWatch), "a mudança pedida");
                Equal("clicks", Saved36(path, click.Id).Act, "a mudança saiu do rascunho antes de Ligar");
                o = OptionsNow36(page);
                Assert(o != null && o.Recovery && !OwnVisibleState(o.SuitButton) && OwnVisibleState(o.StartButton.Parent), "mudada, a página não passou às telas");
                ClickControl(o.CancelButton);
                Assert(!o.HasChanges && o.Working.Act == "clicks" && o.Working.Next == null, "cancelar não voltou ao clique");
                Equal("clicks", Saved36(path, click.Id).Act, "cancelar gravou uma espera vazia");
            });
        }

        // ---- Testar foto ----

        private static void TestPhotoTried36()
        {
            var flow = BossFlow35();
            Reaction prize = flow.Reactions[2], boss = flow.Reactions[1];
            WithFlow36(flow, true, delegate(MainForm form, FlowsPage page, string path)
            {
                var card = PageField<ReactionCard>(page, "_card");
                CallHidden(page, "ChooseReaction", prize.Id); PumpFor(20);
                string plain = card.MarkText;
                var game = Backdrop(640, 360, 36);
                CallHidden(page, "ShowTested", prize, game); PumpFor(20);
                StringContains(card.MarkText, "Não achou: chegou a ", "o jogo sem a foto na tela");
                Paste(game, Pixels.FromPngBase64(prize.Images[0].Png, ImageFind.MaxSide), new Point(prize.Images[0].X, prize.Images[0].Y));
                CallHidden(page, "ShowTested", prize, game); PumpFor(20);
                StringContains(card.MarkText, "Achou agora, ", "o jogo com a foto na tela");
                CheckPage35(form, page, "Testar foto, achou");
                // The answer is of this reaction, as it was then.
                CallHidden(page, "ChooseReaction", boss.Id); PumpFor(20);
                Assert(!card.MarkText.Contains("Achou"), "a resposta passou para outra reação: " + card.MarkText);
                CallHidden(page, "ShowTested", prize, game); PumpFor(20);
                Assert(!card.MarkText.Contains("Achou"), "a resposta de uma chegou na outra: " + card.MarkText);
                CallHidden(page, "ChooseReaction", prize.Id); PumpFor(20);
                CallHidden(page, "ShowTested", prize, null); PumpFor(20);
                Equal(plain, card.MarkText, "sem imagem do jogo, ficou a resposta de antes");
                StringContains(page.MessageText, "Não consegui a imagem do jogo agora", "sem imagem do jogo, ficou mudo");
            });
        }

        // ---- the map ----

        private static void WithMap36(Size size, Action<FlowMap, Flow> check)
        {
            var flow = BossFlow35();
            WithFlow36(flow, true, delegate(MainForm form, FlowsPage page, string path)
            {
                Assert(page.MapControl.Overview, "a página não abriu no mapa em pé");
                using (var host = new QuietForm { ClientSize = size })
                using (var map = AloneMap36(page.MapControl, size))
                {
                    host.Controls.Add(map);
                    map.CreateControl();
                    check(map, flow);
                }
            });
        }

        private static void TestMapLevels36()
        {
            WithMap36(new Size(1200, 900), delegate(FlowMap map, Flow flow)
            {
                string luta = flow.Reactions[1].Next.Id;
                Assert(!map.SeenFromFar && !map.OneColumn, "com lugar de sobra, abriu de longe ou numa coluna só");
                var mouse = map.CenterOfNode(luta);
                Equal("n:" + luta, map.ItemAt(mouse), "o mouse não está sobre a etapa 2 (a prova não valeria)");
                bool far = false;
                int changes = 0;
                Action<double> step = delegate(double by)
                {
                    map.ZoomAt(mouse, by);
                    Equal("n:" + luta, map.ItemAt(mouse), "a etapa saiu de baixo do mouse a " + map.ZoomPercent + "%");
                    if (map.SeenFromFar == far) return;
                    far = map.SeenFromFar;
                    changes++;
                    Assert(far ? map.ZoomPercent < 78 : map.ZoomPercent > 84, "o desenho trocou a " + map.ZoomPercent + "%");
                };
                for (int i = 0; i < 40; i++) step(1 / 1.05);
                Equal("True/36/1", map.SeenFromFar + "/" + map.ZoomPercent + "/" + changes, "afastar até o fim");
                for (int i = 0; i < 40; i++) step(1.05);
                Equal("False/160/2", map.SeenFromFar + "/" + map.ZoomPercent + "/" + changes, "aproximar até o fim");
                // Back and forth where it changed: it does not flicker.
                while (!map.SeenFromFar) map.ZoomAt(mouse, 1 / 1.02);
                for (int i = 0; i < 6; i++)
                {
                    map.ZoomAt(mouse, i % 2 == 0 ? 1.04 : 1 / 1.04);
                    Assert(map.SeenFromFar, "perto do limite, o desenho pisca a " + map.ZoomPercent + "%");
                }
            });
        }

        private static void TestMapNarrow36()
        {
            WithMap36(new Size(540, 520), delegate(FlowMap map, Flow flow)
            {
                Assert(map.OneColumn, "a 540 px, ainda há duas colunas");
                for (int i = 0; i < map.Rows.Count; i++)
                {
                    var c = map.CenterOfRow(i);
                    Assert(c.X > 0 && c.X < map.Width, map.Rows[i].Name + " ficou fora da largura do mapa: " + c);
                }
                // The way down keeps the order it is read in.
                int main = map.CenterOfMain.Y, boss = map.CenterOfRow(map.Rows.FindIndex(r => r.Id == flow.Reactions[1].Id)).Y, luta = map.CenterOfNode(flow.Reactions[1].Next.Id).Y;
                Assert(main < boss && boss < luta, "a ordem de cima para baixo mudou: " + main + ", " + boss + ", " + luta);
                map.Width = 720;
                Assert(!map.OneColumn, "a 720 px, continuou numa coluna só");
            });
        }

        private static void TestMapButtons36()
        {
            WithMap36(new Size(640, 420), delegate(FlowMap map, Flow flow)
            {
                Func<int> outside = delegate
                {
                    int n = 0;
                    var view = new Rectangle(Point.Empty, map.ClientSize);
                    for (int i = 0; i < map.Rows.Count; i++) if (!view.Contains(map.CenterOfRow(i))) n++;
                    foreach (var r in map.Rows) if (r.Next != null && !view.Contains(map.CenterOfNode(r.Next.Id))) n++;
                    return n;
                };
                ClickMap(map, Middle36(map.StandButtonForTests("fit")));
                Equal(0, outside(), "Ver tudo deixou algo de fora, a " + map.ZoomPercent + "%");
                int before = map.ZoomPercent;
                ClickMap(map, Middle36(map.StandButtonForTests("plus")));
                Assert(map.ZoomPercent > before, "Aproximar não aproximou");
                for (int i = 0; i < 12; i++) ClickMap(map, Middle36(map.StandButtonForTests("plus")));
                Equal(160, map.ZoomPercent, "aproximar até o fim");
                Assert(outside() > 0, "de tão perto, tudo ainda cabe (a prova não valeria)");
                // The flow's start at the top: the rest is under it.
                CallHidden(map, "Own", 1.6, 0.0, 20.0, false);
                int near = map.ZoomPercent, y = map.CenterOfMain.Y;
                ClickMap(map, Middle36(map.StandButtonForTests("down")));
                Assert(map.CenterOfMain.Y < y, "a seta de baixo não mostrou o que está abaixo");
                int low = map.CenterOfMain.Y;
                ClickMap(map, Middle36(map.StandButtonForTests("up")));
                Assert(map.CenterOfMain.Y > low, "a seta de cima não voltou");
                Equal(near, map.ZoomPercent, "as setas mudaram o zoom");
                ClickMap(map, Middle36(map.StandButtonForTests("minus")));
                Assert(map.ZoomPercent < near, "Afastar não afastou");
            });
        }

        private static void TestMapInvites36()
        {
            foreach (bool far in new[] { false, true })
                WithMap36(new Size(1200, 900), delegate(FlowMap map, Flow flow)
                {
                    string at = far ? " (de longe)" : " (de perto)", luta = flow.Reactions[1].Next.Id, heard = "";
                    if (far) while (!map.SeenFromFar) map.ZoomAt(new Point(600, 300), 1 / 1.05);
                    map.GlobalAddClicked += delegate { heard += "qualquer;"; };
                    map.NextStageClicked += delegate(string id) { heard += "etapa " + (id == luta ? "2" : id.Length == 0 ? "1" : "?") + ";"; };
                    map.AddClicked += delegate { heard += "reação 1;"; };
                    map.NodeAddClicked += delegate(string id) { heard += "reação " + (id == luta ? "2" : "?") + ";"; };
                    map.EmptyClicked += delegate { heard += "nada;"; };
                    Func<Point, string> click = delegate(Point p) { heard = ""; ClickMap(map, p); return heard; };
                    Assert(!map.AnyInviteOnScreen.IsEmpty, "sem o convite de qualquer etapa" + at);
                    Equal("qualquer;", click(Middle36(map.AnyInviteOnScreen)), "o convite de qualquer etapa" + at);
                    Assert(!map.StageInviteOnScreen(luta).IsEmpty, "a última etapa não convida à próxima" + at);
                    Equal("etapa 2;", click(Middle36(map.StageInviteOnScreen(luta))), "a próxima etapa depois da 2" + at);
                    Equal("reação 1;", click(map.CenterOfAdd), "uma reação na etapa 1" + at);
                    Equal("nada;", click(new Point(4, 4)), "o vazio do mapa" + at);
                    // Walking through it (the preview), nothing can be added.
                    map.Walk = new MapWalk { At = "" };
                    map.Invalidate();
                    Assert(map.AnyInviteOnScreen.IsEmpty && map.StageInviteOnScreen(luta).IsEmpty, "na prévia, o mapa ainda convida a criar" + at);
                    map.Walk = null;
                });
        }
    }
}
