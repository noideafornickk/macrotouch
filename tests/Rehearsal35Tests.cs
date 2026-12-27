using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.5 (28/09/2026): the recording's window and the rehearsal with
    // branches. A new reaction made on the recording goes to the branch
    // chosen on the page; "Testar as reações" warns of two seen together only
    // when both are looked for at the same time; the rehearsal and the info
    // line say where the flow goes (passa para, volta ao), with the branch's
    // macro, and its marks reach every node.
    internal static partial class RegressionTests
    {
        private static void RunRehearsal35Tests()
        {
            Run("3.5 gravação: reação nova vai para o nó escolhido na página; o teste só acusa as olhadas juntas", TestViewerTree35);
            Run("3.5 ensaio: frases de passa para e volta ao, com o macro do nó; fichas do nó atual; marcas chegam aos nós", TestRehearsalWords35);
        }

        private static void TestViewerTree35()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            MacroLibrary.Ensure();
            SaveMacro(ClientMacro("Luta do boss", 2), "Luta do boss");
            var still = Backdrop(480, 270, 95);
            var boss = Sticker(90, 40, 41);
            var fresh = Sticker(80, 36, 42);
            Func<int, Pixels> show = delegate(int t)
            {
                var p = CopyOf(still);
                if (t >= 10 && t <= 14) Paste(p, boss, new Point(160, 60));
                if (t >= 20 && t <= 23) Paste(p, fresh, new Point(250, 150));
                return p;
            };
            var rec = StillRound(30, show, DateTime.Now.AddMinutes(-3));
            var size = new Size(480, 270);
            var flow = new Flow { Name = "Fluxo alvo", Main = "Luta do boss.json", Recording = rec.Id };
            var g = new Reaction { Name = "Global", Act = "none", Everywhere = true };
            g.Images.Add(ImageOfSticker(boss, new Point(160, 60), size));
            var a = new Reaction { Name = "Chefão", Act = "none", Then = "switch" };
            a.Images.Add(ImageOfSticker(boss, new Point(160, 60), size));
            a.Next = new FlowNode { Kind = "macro", Macro = "Luta do boss.json" };
            var b = new Reaction { Name = "Na luta", Act = "none" };
            b.Images.Add(ImageOfSticker(boss, new Point(160, 60), size));
            a.Next.Reactions.Add(b);
            var c = new Reaction { Name = "Outra", Act = "none" };
            c.Images.Add(ImageOfSticker(boss, new Point(160, 60), size));
            flow.Reactions.Add(g);
            flow.Reactions.Add(a);
            flow.Reactions.Add(c);
            string flowPath = FlowLibrary.Save(flow, "Fluxo alvo");
            string nodeId = a.Next.Id;
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(120);
                    // All seen together in the same photos: only those looked for
                    // at once are said to clash (the global with all; the main's
                    // two with each other; the branch's with the global only).
                    List<string> rows = null;
                    DriveViewer(form, flowPath, null, delegate(RecordingViewer v)
                    {
                        v.StartTest();
                        WaitCount(v, "teste");
                        rows = v.TestRows;
                        return null;
                    });
                    Equal(4, rows.Count, "linhas do teste: " + string.Join(" | ", rows.ToArray()));
                    StringContains(rows[0], "Global: agiria", "a linha da global");
                    StringContains(rows[1], "Chefão: agiria", "a linha do Chefão");
                    StringContains(rows[1], "aparece junto com Global", "o Chefão não foi acusado com a global");
                    StringContains(rows[2], "Luta do boss · Na luta: agiria", "a reação do nó não veio com o nome do nó");
                    StringContains(rows[2], "aparece junto com Global", "a reação do nó não foi acusada com a global, que vale nele");
                    Assert(!rows[2].Contains("junto com Chefão") && !rows[2].Contains("junto com Outra"),
                           "a reação do nó foi acusada com reações do principal, que não são olhadas junto com ela: " + rows[2]);
                    StringContains(rows[3], "aparece junto com Chefão", "as duas do principal não foram acusadas juntas");

                    // Who wins is who the run looks at first: a global below a
                    // reaction in another global's branch wins over it.
                    var two = new Flow { Name = "Duas globais", Main = "Luta do boss.json", Recording = rec.Id };
                    var g1 = new Reaction { Name = "G1", Act = "none", Everywhere = true, Then = "switch" };
                    g1.Images.Add(ImageOfSticker(boss, new Point(160, 60), size));
                    g1.Next = new FlowNode { Kind = "watch" };
                    var y = new Reaction { Name = "Y", Act = "none", Then = "back" };
                    y.Images.Add(ImageOfSticker(boss, new Point(160, 60), size));
                    g1.Next.Reactions.Add(y);
                    var g2 = new Reaction { Name = "G2", Act = "none", Everywhere = true };
                    g2.Images.Add(ImageOfSticker(boss, new Point(160, 60), size));
                    two.Reactions.Add(g1);
                    two.Reactions.Add(g2);
                    string twoPath = FlowLibrary.Save(two, "Duas globais");
                    DriveViewer(form, twoPath, null, delegate(RecordingViewer v)
                    {
                        v.StartTest();
                        WaitCount(v, "teste");
                        rows = v.TestRows;
                        return null;
                    });
                    Equal(3, rows.Count, "linhas do teste das duas globais: " + string.Join(" | ", rows.ToArray()));
                    StringContains(rows[1], "Espera · Y: agiria", "a reação da ramificação da G1");
                    Assert(!rows[1].Contains("junto com G1"), "a reação da ramificação da G1 foi acusada com a G1, que não é olhada lá: " + rows[1]);
                    StringContains(rows[2], "aparece junto com G1 em 5 fotos; a de cima vence", "as duas globais");
                    StringContains(rows[2], "aparece junto com Espera · Y em 5 fotos; esta vence: as que valem em qualquer etapa são olhadas antes",
                                   "a G2, olhada antes da Y na ramificação da G1, disse que a de cima vence");
                    // 200 in the whole flow: the recording makes no new one, and says why.
                    var cheio = Full200();
                    cheio.Main = "Luta do boss.json";
                    cheio.Recording = rec.Id;
                    string cheioPath = FlowLibrary.Save(cheio, "Cheio");
                    string fullNote = null;
                    bool canCreate = true;
                    DriveViewer(form, cheioPath, null, delegate(RecordingViewer v)
                    {
                        fullNote = ViewerField<TextLabel>(v, "_note").Text;
                        canCreate = ViewerField<Control>(v, "_create").Enabled;
                        return null;
                    });
                    StringContains(fullNote, "O fluxo já tem 200 reações, o máximo de um fluxo.", "a gravação não disse o máximo do fluxo");
                    Assert(!canCreate, "a gravação deixou criar a 201ª reação");
                    File.Delete(cheioPath);
                    // A branch no longer in the flow: said so (never "O  já tem 12").
                    string goneNote = null;
                    MainForm.ShowViewerForTests = delegate(RecordingViewer v) { v.Show(); PumpFor(80); goneNote = ViewerField<TextLabel>(v, "_note").Text; v.Close(); return null; };
                    try { ((IPageHost)form).OpenRecording(flowPath, null, "nao-existe"); }
                    finally { MainForm.ShowViewerForTests = null; }
                    StringContains(goneNote, "Essa etapa não está mais no fluxo.", "a gravação para uma ramificação que sumiu não disse");
                    Assert(!goneNote.Contains("Apague uma"), "a gravação para uma ramificação que sumiu mandou apagar uma reação: " + goneNote);
                    File.Delete(twoPath);   // the page below opens on the only flow
                    GoTo(form, "controle");   // the viewer's end left the page on the deleted one

                    // From the branch's card: the new reaction goes to it.
                    GoTo(form, "fluxos");
                    var page = (FlowsPage)PageOf(form, "fluxos");
                    var map = PageField<FlowMap>(page, "_map");
                    ClickMap(map, map.CenterOfNode(nodeId));
                    var nodeCard = PageField<NodeCard>(page, "_nodeCard");
                    Assert(OwnVisibleState(nodeCard), "o cartão do nó não abriu");
                    string target = null, note = null, name = null, saved = null;
                    MainForm.ShowViewerForTests = delegate(RecordingViewer v)
                    {
                        try
                        {
                            v.Show();
                            PumpFor(150);
                            target = v.TargetNode;
                            // 3.5.6: where it goes is the place chosen in the list (the note said it).
                            note = v.PlacesControl.SelectedIndex >= 0 ? v.PlacesControl.Items[v.PlacesControl.SelectedIndex].Title : "";
                            v.GoTo(rec.ShotAt(21000));
                            v.StartCut();
                            name = ViewerField<TextField>(v, "_name").Text;
                            v.MarksForTests.Set(new Rectangle(250, 150, 80, 36), null);
                            v.Recount();
                            WaitCount(v, "recorte novo");
                            v.Next();
                            v.ActControl.SelectedIndex = 2;   // 3.5.1: Nada, chosen (no click is no longer taken for it)
                            string err = v.Save();
                            Assert(err == null, "salvar a reação falhou: " + err);
                            saved = v.SavedReactionId;
                            return saved;
                        }
                        finally { if (!v.IsDisposed) v.Close(); }
                    };
                    try { ClickNodeAdd3515(nodeCard); }
                    finally { MainForm.ShowViewerForTests = null; }
                    Equal(nodeId, target, "a janela da gravação não soube para qual nó é a reação nova");
                    Equal("Só na etapa do Luta do boss", note, "a janela não disse para onde vai a reação nova");
                    Equal("Reação 2", name, "o nome sugerido não é o próximo número do nó");
                    var f = Flow.Load(flowPath);
                    Equal(3, f.Reactions.Count, "a reação nova foi para o principal");
                    Equal(2, f.Reactions[1].Next.Reactions.Count, "a reação nova não foi para o nó");
                    Equal(saved, f.Reactions[1].Next.Reactions[1].Id, "a reação do nó não é a que foi salva");
                    Equal("Reação 2", f.Reactions[1].Next.Reactions[1].Name, "o nome da reação nova");

                    // "Fotos da rodada", under the title, too: a reaction of the branch chosen,
                    // a new one made there goes to that branch; one of the main's, to the main.
                    string opened = null;
                    Action<IconButton> openPhotos = delegate(IconButton button)
                    {
                        opened = null;
                        MainForm.ShowViewerForTests = delegate(RecordingViewer v) { opened = v.TargetNode; return null; };
                        try { ClickControl(button); }
                        finally { MainForm.ShowViewerForTests = null; }
                    };
                    ClickMap(map, map.CenterOfRow(map.Rows.FindIndex(x => x.Name == "Na luta")));
                    openPhotos(PageField<IconButton>(page, "_recButton"));
                    Equal(nodeId, opened, "Fotos da rodada, com uma reação do nó escolhida, mandou a reação nova para o principal");
                    ClickMap(map, map.CenterOfRow(map.Rows.FindIndex(x => x.Name == "Outra")));
                    openPhotos(PageField<IconButton>(page, "_recButton"));
                    Equal("", opened, "Fotos da rodada, com uma reação do principal escolhida, não mandou a reação nova para o principal");
                    // 3.6: the settings show with nothing chosen: "Abrir" there means the main.
                    openPhotos(FlowRunControl3511<IconButton>(page, "_paneOpen"));
                    Equal("", opened, "Abrir, nos Ajustes, não mandou a reação nova para o principal");

                    // The run line says which macro the flow is in; nothing in the main.
                    var slot = Slot(form, 0);
                    var player = (Player)slot.GetType().GetField("Player").GetValue(slot);
                    var raise = (Action<FlowRunNode>)typeof(Player).GetField("FlowNodeChanged", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(player);
                    Assert(raise != null, "a janela não escuta a troca de nó");
                    GoTo(form, "controle");
                    SetRunning(form, 0, true);
                    try
                    {
                        raise(new FlowRunNode { Id = "n1", Name = "Luta do boss" });
                        PumpFor(60);
                        StringContains(FormField<TextLabel>(form, "lblInfo").Text, " · no Luta do boss", "a linha da rodada não disse em que macro o fluxo está");
                        raise(new FlowRunNode { Id = "n2", Name = "Só olhar", Watch = true });
                        PumpFor(60);
                        StringContains(FormField<TextLabel>(form, "lblInfo").Text, " · esperando a próxima tela", "a linha da rodada não disse que o fluxo só olha");
                        raise(new FlowRunNode());
                        PumpFor(60);
                        string line = FormField<TextLabel>(form, "lblInfo").Text;
                        Assert(!line.Contains("no Luta do boss") && !line.Contains("esperando a próxima tela"), "de volta ao principal, a linha continuou num nó: " + line);
                    }
                    finally { SetRunning(form, 0, false); }
                    form.Hide();
                }
            }
            finally
            {
                MainForm.ShowViewerForTests = null;
                FreshFlows();
                FreshRecordingsDir();
                DeleteMacros("Luta do boss");
            }
        }

        private static void TestRehearsalWords35()
        {
            // The info line and the log.
            var luta = new FlowRunNode { Id = "n1", Name = "Luta do boss" };
            var olhar = new FlowRunNode { Id = "n2", Name = "Só olhar", Watch = true };
            var toLuta = new FlowRunReaction { Name = "Chefão", Then = "switch", Next = luta };
            var toWatch = new FlowRunReaction { Name = "Caiu", Then = "switch", Next = olhar };
            var backMain = new FlowRunReaction { Name = "Vitória", Then = "back", NodeName = "Luta do boss" };
            var backLuta = new FlowRunReaction { Name = "Fase 2", Then = "back", BackTo = luta, NodeName = "Fase 2" };
            var restart = new FlowRunReaction { Name = "Derrota", Then = "restart", NodeName = "Luta do boss" };
            Equal(" · vai para Luta do boss", MainForm.ThenWords(toLuta, "Enel-Portal"), "a linha do passa para");
            Equal(" · espera a próxima tela", MainForm.ThenWords(toWatch, "Enel-Portal"), "a linha do Só olhar");
            Equal(" · volta para Enel-Portal", MainForm.ThenWords(backMain, "Enel-Portal"), "a linha da volta ao principal");
            Equal(" · volta para Luta do boss", MainForm.ThenWords(backLuta, "Enel-Portal"), "a linha da volta a um nó");
            Equal(" · Luta do boss volta ao primeiro passo", MainForm.ThenWords(restart, "Enel-Portal"), "a linha do recomeça (3.5.1: com o nome do macro)");
            Equal("Luta do boss · Derrota", MainForm.RunName(restart), "o nome da reação de um nó");
            Equal("Chefão", MainForm.RunName(toLuta), "o nome da reação do principal");

            // The rehearsal's words (its question, its bar).
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(MainForm).GetNestedType("Rehearsal", BindingFlags.NonPublic);
            Assert(type != null, "a classe do ensaio não foi encontrada");
            var global = new FlowRunReaction { Name = "Desconectou", Then = "restart" };
            var run = new FlowRun();
            run.Globals.Add(global);
            run.Reactions.Add(toLuta);
            luta.Reactions.Add(restart);
            luta.Reactions.Add(backMain);
            var dc = new FlowRunReaction { Name = "Desconectou 2", Then = "switch", Next = olhar };
            run.Globals.Add(dc);
            Func<bool, object> make = delegate(bool mainPlays)
            {
                var re = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { null, 0, "", mainPlays }, null);
                type.GetField("_run", flags).SetValue(re, run);
                type.GetField("_mainName", flags).SetValue(re, "Enel-Portal");
                return re;
            };
            Func<object, string, FlowRunReaction, string> call = delegate(object re, string name, FlowRunReaction r)
            {
                return (string)type.GetMethod(name, flags).Invoke(re, new object[] { r });
            };
            var plays = make(true);
            Equal("não clicar em nada e passar para o Luta do boss", call(plays, "WhatItDoes", toLuta), "a pergunta do passa para");
            Equal("não clicar em nada e esperar a próxima tela", call(plays, "WhatItDoes", toWatch), "a pergunta do Só olhar");
            Equal("não clicar em nada e voltar ao Enel-Portal, do primeiro passo", call(plays, "WhatItDoes", backMain), "a pergunta da volta");
            Equal("não clicar em nada e começar o Luta do boss do começo", call(plays, "WhatItDoes", restart), "o recomeça de um nó recomeça o macro do nó");
            Equal("não clicar em nada e começar o que estava rodando do começo", call(plays, "WhatItDoes", global), "o recomeça de uma global");
            var person = make(false);
            Equal("passaria para o Luta do boss", call(person, "WhatItWouldDo", toLuta), "no Eu jogo, o passa para");
            Equal("voltaria ao Luta do boss", call(person, "WhatItWouldDo", backLuta), "no Eu jogo, a volta a um nó");
            Equal("; o fluxo avança para Luta do boss", call(plays, "ThenSay", toLuta), "a faixa, depois do passa para");
            Equal("; o fluxo volta para Enel-Portal, do primeiro passo", call(plays, "ThenSay", backMain), "a faixa, depois da volta");
            Equal("; o Luta do boss continua de onde parou", call(plays, "ThenSay", new FlowRunReaction { Name = "x", NodeName = "Luta do boss" }), "a faixa, o continua de um nó");

            // What is looked for where the flow is: the globals (not inside the
            // branch one of them opened) and the node's own.
            Func<List<FlowRunReaction>> watched = delegate { return (List<FlowRunReaction>)type.GetMethod("WatchedNow", flags).Invoke(plays, null); };
            Func<List<FlowRunReaction>, string> names = delegate(List<FlowRunReaction> l) { return string.Join(",", l.ConvertAll(x => x.Name).ToArray()); };
            Equal("Desconectou,Desconectou 2,Chefão", names(watched()), "no principal, as fichas");
            type.GetField("_node", flags).SetValue(plays, luta);
            Equal("Desconectou,Desconectou 2,Derrota,Vitória", names(watched()), "na Luta, as fichas");
            type.GetField("_node", flags).SetValue(plays, olhar);
            Equal("Desconectou", names(watched()), "no Só olhar da global, ela mesma apareceu nas fichas");

            // In a "Só olhar" nothing runs: nothing to continue or start again
            // (the flow goes on looking), and it is the flow that waits.
            var home = new FlowRunReaction { Name = "Tela inicial", Then = "continue", NodeName = "Só olhar" };
            var again = new FlowRunReaction { Name = "Outra vez", Then = "restart", NodeName = "Só olhar" };
            olhar.Reactions.Add(home);
            olhar.Reactions.Add(again);
            Equal("; o fluxo continua esperando", call(plays, "ThenSay", home), "a faixa, o continua num Só olhar");
            Equal("; o fluxo continua esperando", call(plays, "ThenSay", again), "a faixa, o recomeça num Só olhar");
            Equal("não clicar em nada e continuar esperando", call(plays, "WhatItDoes", again), "a pergunta, o recomeça num Só olhar");
            Equal("continuaria esperando", call(person, "WhatItWouldDo", home), "no Eu jogo, o continua num Só olhar");
            Func<object, string> askNote = delegate(object re) { return (string)type.GetMethod("AskNote", flags).Invoke(re, null); };
            StringContains(askNote(plays), "O fluxo espera enquanto você decide.", "no Só olhar, a nota disse que um macro espera");
            type.GetField("_node", flags).SetValue(plays, luta);
            StringContains(askNote(plays), "O Luta do boss espera enquanto você decide.", "na Luta, a nota não disse que ela espera");
            Equal("não clicar em nada e começar o Luta do boss do começo", call(plays, "WhatItDoes", restart), "fora do Só olhar, o recomeça mudou");
            // A global that fires in a "Só olhar" continues what was running there: nothing.
            var queda = new FlowRunReaction { Name = "Queda", Then = "continue" };
            run.Globals.Add(queda);
            type.GetField("_node", flags).SetValue(plays, olhar);
            Equal("não clicar em nada e continuar esperando", call(plays, "WhatItDoes", queda), "uma global no Só olhar falou do que estava rodando");
            type.GetField("_node", flags).SetValue(plays, luta);
            Equal("não clicar em nada e continuar o que estava rodando de onde parou", call(plays, "WhatItDoes", queda), "uma global na Luta não falou do que estava rodando");
            run.Globals.Remove(queda);

            // The marks of a rehearsal reach a node's reaction; the summary names it.
            FreshFlows();
            SaveMacro(ClientMacro("Enel-Portal", 3), "Enel-Portal");
            SaveMacro(ClientMacro("Luta do boss", 2), "Luta do boss");
            var boss = BossFlow35();
            string path = FlowLibrary.Save(boss, "Farm do boss");
            try
            {
                var re = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { null, 0, path, true }, null);
                type.GetField("_document", flags).SetValue(re, FlowEditHistory.Signature(Flow.Load(path)));
                var tallyType = type.GetNestedType("Tally", BindingFlags.NonPublic);
                var tally = (IDictionary)type.GetField("_tally", flags).GetValue(re);
                var defeat = boss.Reactions[1].Next.Reactions[1];   // "Derrota", in the Luta
                var t = Activator.CreateInstance(tallyType, true);
                tallyType.GetField("R").SetValue(t, new FlowRunReaction { Id = defeat.Id, Name = defeat.Name, Index = 7 });
                tallyType.GetField("Seen").SetValue(t, 1);
                tallyType.GetField("Confirmed").SetValue(t, true);
                tally[7] = t;
                var args = new object[] { null };
                var rows = (IList)type.GetMethod("SaveMarks", flags).Invoke(re, args);
                Assert(args[0] == null, "as marcas não foram guardadas: " + args[0]);
                var saved = Flow.Load(path);
                Assert(saved.Reactions[1].Next.Reactions[1].IsChecked, "a marca do ensaio não chegou à reação do nó");
                Equal(1, rows.Count, "linhas do resumo");
                StringContains((string)rows[0].GetType().GetField("Name").GetValue(rows[0]), "Luta do boss · Derrota", "o resumo não disse de qual nó é a reação");
                Equal(2, (int)rows[0].GetType().GetField("Number").GetValue(rows[0]), "o número do resumo não é o da lista da Luta (o mapa e as fichas dizem 2)");
                tallyType.GetField("High").SetValue(t, 92);
                tallyType.GetMethod("RequireNewProof").Invoke(t, null);
                Assert(!(bool)tallyType.GetField("Confirmed").GetValue(t) && (bool)tallyType.GetField("Pending").GetValue(t) &&
                       (int)tallyType.GetField("Seen").GetValue(t) == 0 && (int)tallyType.GetField("High").GetValue(t) == -1,
                       "alterar os pontos preservou a aprovação ou a pontuação da configuração anterior");
            }
            finally { FreshFlows(); DeleteMacros("Enel-Portal", "Luta do boss"); }
        }
    }
}
