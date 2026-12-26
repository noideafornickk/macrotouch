using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.5.6: after his test of 3.5.5. The recording looked like a loop (only
    // "Criar o passo N" in sight after each save); where a new reaction goes
    // was a box that cut its options; "Nova reação" under each box said
    // nothing of what it made; titles and the Depois' options were cut with "…".
    internal static partial class RegressionTests
    {
        private static void RunFixes356Tests()
        {
            Run("revisão global: primeira gravação mantém o ramo e só sugere passos na linha ativa", TestRecordingBranchAndActiveLine);
            Run("3.5.6 gravação: depois de salvar, um quadro diz o que salvou, com Criar o próximo e Voltar ao fluxo; o pé diz Voltar ao fluxo", TestSavedBox356);
            Run("3.5.6 onde entra: os lugares à vista, cada um com o que faz, sem cortar (nomes compridos também), pelo mouse e pelo teclado", TestPlaces356);
            Run("3.5.6 reação extra em todo o fluxo: entra como global que continua, sem mexer na linha; no limite, diz por quê", TestGlobalExtra356);
            Run("3.5.6 o próximo passo sozinho só quando não para um macro (o principal com uma reação que continua segue igual)", TestSafeDefault356);
            Run("3.5.6 reação extra ao lado de um passo: a linha não perde o fim (espera, principal, macro, limite; gravação e captura no jogo)", TestAddBeside356);
            Run("3.5.6 mapa: a linha nova de uma caixa com passo diz Reação extra, só ali, com o passo (3.5.9); o fim segue Próximo passo", TestMapExtraRows356);
            Run("3.5.6 nada cortado: título do passo, título que quebra linha, Depois e Ação com o nome inteiro (ou outras palavras), cartão do macro, Avançado, faixa do ensaio", TestNoCuts356);
            Run("3.5.6 pinos cortados no mesmo segundo ficam lado a lado, dentro da tira", TestPinsApart356);
        }

        // ---------------- helpers ----------------

        private static string PlaceTitles356(RecordingViewer v)
        {
            return string.Join("|", v.PlacesControl.Items.ConvertAll(x => x.Title).ToArray());
        }

        // A place chosen with the mouse, as a person does it.
        private static void ChoosePlace356(RecordingViewer v, string key)
        {
            var list = v.PlacesControl;
            int i = list.Items.FindIndex(x => x.Key == key);
            Assert(i >= 0, "o lugar \"" + key + "\" não está entre as escolhas: " + PlaceTitles356(v));
            var r = list.RowRect(i);
            var lp = (IntPtr)(((r.Top + r.Height / 2) << 16) | ((r.Left + r.Width / 2) & 0xFFFF));
            SendMessage(list.Handle, 0x0201, (IntPtr)1, lp);
            SendMessage(list.Handle, 0x0202, IntPtr.Zero, lp);
            PumpFor(40);
        }

        private static RoundRecording ScriptRound356(int seed)
        {
            var still = Backdrop(480, 270, seed);
            var cardPic = Sticker(90, 40, seed + 1);
            var lobby = Sticker(80, 50, seed + 2);
            var extra = Sticker(70, 40, seed + 3);
            return StillRound(12, delegate(int t)
            {
                var p = CopyOf(still);
                if (t >= 2 && t <= 3) Paste(p, cardPic, new Point(160, 60));
                if (t >= 6 && t <= 7) Paste(p, lobby, new Point(300, 150));
                if (t >= 9 && t <= 10) Paste(p, extra, new Point(40, 180));
                return p;
            }, DateTime.Now);
        }

        private static readonly Rectangle Card356 = new Rectangle(160, 60, 90, 40), Lobby356 = new Rectangle(300, 150, 80, 50), Extra356 = new Rectangle(40, 180, 70, 40);

        // Cuts `area` at `second`, does nothing, saves; the name it had.
        private static string MakeIn356(RecordingViewer v, RoundRecording rec, int second, Rectangle area)
        {
            v.GoTo(rec.ShotAt(second * 1000 + 500));
            v.StartCut();
            string name = ViewerField<TextField>(v, "_name").Text;
            v.MarksForTests.Set(area, null);
            v.Recount();
            WaitCount(v, "recorte do segundo " + second);
            Assert(v.CanNext, "o recorte do segundo " + second + " não deixou seguir: " + v.VerdictText);
            v.Next();
            PumpFor(30);
            v.ActControl.SelectedIndex = 2;
            PumpFor(20);
            string err = v.Save();
            Assert(err == null, "salvar falhou (segundo " + second + "): " + err);
            PumpFor(40);
            return name;
        }

        // The flow of the portals as he has it: the boss's bar passes to an
        // "Espera a próxima reação" still empty.
        private static string PortalFlow356(string name, RoundRecording rec)
        {
            SaveMacro(ClientMacro("Principal PC", 3), "Principal PC");
            var f = new Flow { Name = name, Main = "Principal PC.json", Recording = rec == null ? "" : rec.Id };
            var bar = Reaction35("Barra", "switch");
            bar.Next = new FlowNode { Kind = "watch" };
            f.Reactions.Add(bar);
            return FlowLibrary.Save(f, name);
        }

        private static RecordingViewer OpenViewer356(RoundRecording rec, string path, string target, string expectedAfter = null)
        {
            var settings = new Settings();
            var v = Quiet<RecordingViewer>(delegate { return new RecordingViewer(Theme.Resolve(settings), settings, rec, path, null, 0); });
            v.SetTarget(target, expectedAfter);
            v.Show();
            PumpFor(150);
            return v;
        }

        // ---------------- the recording ----------------

        private static void TestRecordingBranchAndActiveLine()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            SaveMacro(ClientMacro("Principal PC", 3), "Principal PC");
            var rec = ScriptRound356(7623);
            var host = new FakePageHost();
            try
            {
                using (var page = new FlowsPage(host))
                {
                    host.W.Controls.Add(page);
                    page.Size = new Size(740, 570);
                    page.EnterPage();
                    foreach (bool existing in new[] { false, true })
                    {
                        var f = new Flow { Name = existing ? "Com rodada" : "Primeira rodada", Main = "Principal PC.json", Recording = existing ? rec.Id : "" };
                        var a = Reaction35("A", "switch");
                        var b = Reaction35("B", "switch");
                        a.Next = new FlowNode { Kind = "watch" };
                        b.Next = new FlowNode { Kind = "watch" };
                        f.Reactions.AddRange(new[] { a, b });
                        string path = FlowLibrary.Save(f, f.Name);
                        page.Reload(path);
                        CallHidden(page, "DoAddReaction", a.Next.Id);
                        string target = existing ? host.OpenedTarget : host.RequestedTarget;
                        Equal(a.Next.Id, target, "a página perdeu o ramo A ao pedir a gravação");
                        using (var viewer = OpenViewer356(rec, path, target))
                        {
                            Equal(a.Next.Id, viewer.Place, "a gravação abriu em outra caixa");
                            MakeIn356(viewer, rec, 2, Card356);
                            var saved = Flow.Load(path);
                            Assert(saved.Reactions.Count == 2 && saved.FindNode(b.Next.Id).Reactions.Count == 0 &&
                                saved.FindNode(a.Next.Id).Reactions[0].Id == viewer.SavedReactionId, "a reação não ficou somente no ramo A");
                        }
                    }

                    var flow = new Flow { Name = "Rascunhos", Main = "Principal PC.json", MainOnce = true };
                    var off = Reaction35("Desligada", "switch");
                    off.Off = true;
                    off.Next = new FlowNode { Kind = "watch" };
                    var draft = Reaction35("Falta um ponto", "continue");
                    draft.Act = "clicks";
                    var general = Reaction35("Geral", "continue");
                    general.Everywhere = true;
                    flow.Reactions.AddRange(new[] { off, draft, general });
                    string file = FlowLibrary.Save(flow, flow.Name);
                    page.Reload(file);
                    var map = page.MapControl;
                    Assert(map.MainNextStep == 1 && map.Rows.Find(x => x.Id == draft.Id).Step == 0 &&
                        map.Rows.Find(x => x.Id == draft.Id).Missing.Length > 0, "o mapa contou um rascunho ou omitiu seu motivo");
                    var track = new FlowRunTrack(flow, file, "principal", 2);
                    track.Stack(-2);
                    Equal("Esperando uma reação", track.Line(null, null, Environment.TickCount).Bold, "a espera anunciou um passo incompleto");
                    CallHidden(page, "DoAddReaction", "");
                    Equal(RecordingViewer.StepTarget, host.RequestedTarget, "a primeira gravação perdeu a intenção de anexar");
                    Equal("", host.ExpectedAfter, "a primeira gravação não guardou que a caixa estava vazia");
                    using (var viewer = OpenViewer356(rec, file, RecordingViewer.StepTarget + off.Next.Id))
                    {
                        Assert(!viewer.OnLine && viewer.PlacesControl.SelectedIndex < 0, "um pedido de passo antigo escolheu outra caixa");
                        viewer.StartCut();
                        Equal("Browse", viewer.ModeName, "criou uma reação sem pedir outra escolha");
                    }
                    using (var viewer = OpenViewer356(rec, file, RecordingViewer.LineTarget))
                    {
                        Equal("Passo 1", MakeIn356(viewer, rec, 2, Card356), "o gravador contou reações inativas");
                        var saved = Flow.Load(file);
                        Assert(saved.FindNode(off.Next.Id).Reactions.Count == 0 && saved.Reactions.Exists(x => x.Id == viewer.SavedReactionId),
                            "a gravação sugeriu o ramo desligado");
                    }
                    // Still the main box, now ending after a reaction rather
                    // than at its empty list. A stale request cannot change it.
                    using (var viewer = OpenViewer356(rec, file, host.RequestedTarget, host.ExpectedAfter))
                        Assert(!viewer.OnLine && viewer.PlacesControl.SelectedIndex < 0, "caixa preenchida virou passo depois da nova reação");
                    var edited = Flow.Load(file);
                    var last = edited.Line(true).EndAfter;
                    string expected = last.Id;
                    using (var viewer = OpenViewer356(rec, file, RecordingViewer.StepTarget, expected))
                        Assert(viewer.OnLine, "a etapa não mudou mas perdeu o destino pedido");
                    last.Id = Reaction.NewId();
                    FlowLibrary.SaveOver(edited, file);
                    using (var viewer = OpenViewer356(rec, file, RecordingViewer.StepTarget, expected))
                    {
                        Assert(!viewer.OnLine && viewer.PlacesControl.SelectedIndex < 0, "mudou a reação na mesma caixa e a gravação aceitou o novo fim");
                        viewer.StartCut();
                        Equal("Browse", viewer.ModeName, "o fim trocado permitiu recortar sem confirmar o novo destino");
                        ChoosePlace356(viewer, RecordingViewer.StepTarget);
                        Assert(viewer.OnLine, "não foi possível escolher explicitamente o novo fim");
                    }
                }
            }
            finally
            {
                host.W.Dispose();
                FreshFlows();
                FreshRecordingsDir();
                DeleteMacros("Principal PC");
                ResetFormState();
            }
        }

        private static void TestSavedBox356()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            var rec = ScriptRound356(3561);
            string path = PortalFlow356("Portais", rec);
            try
            {
                using (var v = OpenViewer356(rec, path, RecordingViewer.LineTarget))
                {
                    Assert(v.OnLine, "a gravação não abriu no próximo passo (a linha acaba numa espera vazia)");
                    Assert(!v.SavedShown, "o quadro de salvo apareceu antes de salvar");
                    Equal("Voltar ao fluxo", v.CloseCaption, "o botão do pé ainda diz Fechar");
                    Assert(v.CloseShown && OwnVisibleState(ViewerField<IconButton>(v, "_close")), "o Voltar ao fluxo do pé não apareceu");
                    Equal("Passo 2", MakeIn356(v, rec, 2, Card356), "o nome do passo");
                    // The box: what was saved, the next one, the way back.
                    Assert(v.SavedShown && OwnVisibleState(v.SavedControl), "depois de salvar, o quadro de salvo não apareceu");
                    StringContains(v.SavedControl.Head, "Passo 2 salvo", "o quadro não disse o que salvou");
                    StringContains(v.SavedControl.Body, "conclua", "o quadro não disse que dá para concluir");
                    Equal("Criar o passo 3", v.SavedControl.MoreButton.Caption, "o botão do próximo passo");
                    Equal("Concluir", v.SavedControl.BackButton.Caption, "o botão de concluir");
                    Assert(OwnVisibleState(v.SavedControl.MoreButton) && OwnVisibleState(v.SavedControl.BackButton), "um dos botões do quadro não apareceu");
                    Assert(v.SavedControl.BackButton.Role == ButtonRole.Success, "Concluir não está verde");
                    Assert(!OwnVisibleState(ViewerField<IconButton>(v, "_create")) && !OwnVisibleState(ViewerField<IconButton>(v, "_close")),
                           "com o quadro, o pé repetiu Criar e Voltar ao fluxo");
                    Assert(v.SavedControl.Bounds.Bottom <= v.PlacesControl.Top, "o quadro não ficou no alto do lado");
                    CheckLayout(v, "gravação com o quadro de salvo");
                    // Criar o passo 3: the cut, on the photo now on screen.
                    v.GoTo(rec.ShotAt(6500));
                    ClickControl(v.SavedControl.MoreButton);
                    PumpFor(40);
                    Equal("Cut", v.ModeName, "Criar o passo 3 não começou o recorte");
                    Equal("Passo 3", ViewerField<TextField>(v, "_name").Text, "o recorte não é do passo 3");
                    // Given up: back to the recording, the box gone, the way back in the foot.
                    v.Back();
                    PumpFor(30);
                    Equal("Browse", v.ModeName, "Cancelar não voltou à gravação");
                    Assert(!v.SavedShown && v.CloseShown && OwnVisibleState(ViewerField<IconButton>(v, "_close")), "sem o quadro, o pé não voltou com Voltar ao fluxo");
                    Equal("Concluir", v.CloseCaption, "depois de salvar, o pé parece cancelar o trabalho");
                    Assert(ViewerField<IconButton>(v, "_close").Role == ButtonRole.Success, "o Concluir do pé não está verde");
                    Assert(OwnVisibleState(ViewerField<IconButton>(v, "_create")), "sem o quadro, o Criar do pé não voltou");
                    // Another, then Voltar ao fluxo: the window closes, with both saved.
                    Equal("Passo 3", MakeIn356(v, rec, 6, Lobby356), "o nome do passo 3");
                    Assert(v.SavedShown, "o quadro não voltou depois do passo 3");
                    ClickControl(v.SavedControl.BackButton);
                    PumpFor(40);
                    Assert(v.IsDisposed || !v.Visible, "Voltar ao fluxo não fechou a janela");
                    Equal(2, v.SavedCount, "os salvos");
                }
                Equal("Barra,Passo 2,Passo 3", LineNames355(Flow.Load(path).Line()), "a linha depois dos dois passos");
                // From the reaction's window it closes back to that window: "Fechar".
                var settings = new Settings();
                var working = Flow.Load(path).Reactions[0];
                using (var v = Quiet<RecordingViewer>(delegate { return new RecordingViewer(Theme.Resolve(settings), settings, rec, path, working.Id, 0, working); }))
                    Equal("Fechar", v.CloseCaption, "aberta da janela da reação, a gravação disse Voltar ao fluxo");
            }
            finally
            {
                FreshFlows();
                FreshRecordingsDir();
                DeleteMacros("Principal PC");
                ResetFormState();
            }
        }

        private static void TestPlaces356()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            var rec = ScriptRound356(3562);
            string path = PortalFlow356("Portais", rec);
            // A branch with a long macro name, and a line with no end.
            string longName = "Um macro de luta com um nome bem comprido de propósito";
            var g = new Flow { Name = "Comprido", Main = "Principal PC.json", Recording = rec.Id };
            var tela = Reaction35("Tela", "switch");
            tela.Next = new FlowNode { Kind = "macro", Macro = longName + ".json" };
            tela.Next.Reactions.Add(Reaction35("Fim", "back"));
            g.Reactions.Add(tela);
            string longPath = FlowLibrary.Save(g, "Comprido");
            string box = Flow.Load(longPath).Reactions[0].Next.Id;
            try
            {
                using (var v = OpenViewer356(rec, path, RecordingViewer.LineTarget))
                {
                    Equal("Próximo passo (2)|Reação extra, em todo o fluxo|Reação extra no principal", PlaceTitles356(v), "os lugares de onde a reação nova entra");
                    Equal(RecordingViewer.StepTarget, v.PlacesControl.SelectedKey, "a escolha não começou no próximo passo");
                    var items = v.PlacesControl.Items;
                    StringContains(items[0].Detail, "depois do passo 1 (Barra), quando a tela dele sair", "o próximo passo não disse depois de qual ele entra");
                    StringContains(items[1].Detail, "a qualquer hora, ela age e o fluxo segue de onde estava", "a reação extra não disse o que faz");
                    StringContains(items[2].Detail, "junto do passo 1", "a do principal não disse com quem é olhada");
                    Assert(OwnVisibleState(v.PlacesControl), "os lugares não apareceram");
                    Assert(((ICutCheck)v.PlacesControl).CutReport() == null, "os lugares ficaram cortados: " + ((ICutCheck)v.PlacesControl).CutReport());
                    CheckLayout(v, "gravação com os lugares");
                    // The keyboard walks them (and chooses at once).
                    v.PlacesControl.Focus();
                    Key(v.PlacesControl, Keys.Down, false);
                    PumpFor(30);
                    Equal(RecordingViewer.GlobalPlace, v.Place, "a seta para baixo não escolheu a reação extra");
                    Equal("Criar reação com esta tela", v.CreateCaption, "fora da linha, o botão falou de passo");
                    Key(v.PlacesControl, Keys.Up, false);
                    PumpFor(30);
                    Equal(RecordingViewer.StepTarget, v.Place, "a seta para cima não voltou ao próximo passo");
                    // The mouse too.
                    ChoosePlace356(v, "");
                    Equal("", v.Place, "o clique não escolheu o principal");
                    v.Close();
                }
                using (var v = OpenViewer356(rec, longPath, box))
                {
                    // The line ends in Fim (it goes back): no next step to offer.
                    Equal("Reação extra, em todo o fluxo|Reação extra, só no " + longName, PlaceTitles356(v), "os lugares numa linha sem fim, com o macro de nome comprido");
                    Equal(box, v.Place, "a escolha não começou na caixa escolhida na página");
                    foreach (var it in v.PlacesControl.Items)
                        Assert(!it.Title.Contains("…") && !it.Detail.Contains("…"), "um lugar foi cortado: " + it.Title + " / " + it.Detail);
                    Assert(((ICutCheck)v.PlacesControl).CutReport() == null, "os lugares compridos ficaram cortados: " + ((ICutCheck)v.PlacesControl).CutReport());
                    // Each row as tall as its words, wrapped (measured here, not by the list).
                    var list = v.PlacesControl;
                    int textW = list.Width - list.LogicalToDeviceUnits(46);
                    for (int i = 0; i < list.Count; i++)
                    {
                        var it = list.Items[i];
                        // The title from 7 px down, the words 2 px under it: they end inside the row.
                        int need = list.LogicalToDeviceUnits(9) + Draw.MeasureWrappedHeight(it.Title, Fonts.Control, textW) + Draw.MeasureWrappedHeight(it.Detail, Fonts.Small, textW);
                        Assert(list.RowRect(i).Height >= need, "a linha \"" + it.Title + "\" tem " + list.RowRect(i).Height + " px, as palavras dela precisam de " + need);
                    }
                    CheckLayout(v, "gravação com um lugar de nome comprido");
                    v.Close();
                }
            }
            finally
            {
                FreshFlows();
                FreshRecordingsDir();
                DeleteMacros("Principal PC");
                ResetFormState();
            }
        }

        private static void TestGlobalExtra356()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            var rec = ScriptRound356(3563);
            string path = PortalFlow356("Portais", rec);
            try
            {
                using (var v = OpenViewer356(rec, path, RecordingViewer.LineTarget))
                {
                    ChoosePlace356(v, RecordingViewer.GlobalPlace);
                    Assert(v.IsGlobal && !v.OnLine, "a reação extra não foi escolhida");
                    Equal("Reação extra 1", MakeIn356(v, rec, 9, Extra356), "o nome da reação extra");
                    StringContains(v.SavedControl.Head, "Reação extra salva", "o quadro não disse que salvou a reação extra");
                    Equal("Criar outra", v.SavedControl.MoreButton.Caption, "o botão do quadro, fora da linha");
                    v.Close();
                }
                var f = Flow.Load(path);
                var extra = f.Reactions.Find(x => x.Name == "Reação extra 1");
                Assert(extra != null && extra.Everywhere && extra.Then == "continue", "a reação extra não entrou valendo no fluxo todo e continuando: " + TreeText35(f));
                Equal("Barra", LineNames355(f.Line()), "a reação extra mudou a linha");
                Assert(f.Line().EndNode == f.Reactions.Find(x => x.Name == "Barra").Next.Id, "a reação extra tirou o fim da linha");
                // At the limit: a box with 11 and one global; another does not fit there.
                var full = Flow.Load(path);
                var wait = full.Reactions.Find(x => x.Name == "Barra").Next;
                // 11 of its own and the global of above: 12, the most; one more global makes 13 there.
                for (int i = 0; wait.Reactions.Count < Flow.MaxReactions - 1; i++) wait.Reactions.Add(Reaction35("R" + i, "continue"));
                FlowLibrary.SaveOver(full, path);
                StringContains(FlowsPage.CannotAddGlobal(Flow.Load(path)) ?? "", "passaria a olhar mais de " + Flow.MaxReactions, "no limite, a reação extra foi aceita");
                using (var v = OpenViewer356(rec, path, RecordingViewer.LineTarget))
                {
                    ChoosePlace356(v, RecordingViewer.GlobalPlace);
                    Assert(!ViewerField<IconButton>(v, "_create").Enabled, "no limite, dava para criar a reação extra");
                    StringContains(v.NoteText, "passaria a olhar mais de " + Flow.MaxReactions, "no limite, a gravação não disse por quê");
                    v.Close();
                }
            }
            finally
            {
                FreshFlows();
                FreshRecordingsDir();
                DeleteMacros("Principal PC");
                ResetFormState();
            }
        }

        private static void TestSafeDefault356()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            var rec = ScriptRound356(3564);
            SaveMacro(ClientMacro("Principal PC", 3), "Principal PC");
            // A flow as before the line: the main repeats and a reaction continues it.
            var c = new Flow { Name = "Clássico", Main = "Principal PC.json", Recording = rec.Id };
            c.Reactions.Add(Reaction35("Aviso", "continue"));
            string classic = FlowLibrary.Save(c, "Clássico");
            string portals = PortalFlow356("Portais", rec);
            try
            {
                using (var v = OpenViewer356(rec, classic, RecordingViewer.LineTarget))
                {
                    Assert(!v.OnLine, "num fluxo com o principal e uma reação que o continua, a reação nova virou o próximo passo sozinha");
                    Equal("", v.Place, "a escolha não começou no principal");
                    var step = v.PlacesControl.Items.Find(x => x.Key == RecordingViewer.StepTarget);
                    Assert(step != null, "o próximo passo não foi oferecido");
                    StringContains(step.Detail, "o principal não continua", "o próximo passo não disse que o principal para depois do Aviso");
                    MakeIn356(v, rec, 2, Card356);
                    v.Close();
                }
                var f = Flow.Load(classic);
                Equal("continue", f.Reactions.Find(x => x.Name == "Aviso").Then, "a reação nova fez o Aviso deixar de continuar o principal");
                Equal(2, f.Reactions.Count, "a reação nova não entrou no principal");
                // Asked for ("+ Próximo passo" on the map): the next step.
                using (var v = OpenViewer356(rec, classic, RecordingViewer.StepTarget + ""))
                {
                    // Two in the main now, none passing on: no line.
                    Assert(!v.OnLine, "numa linha sem fim, o próximo passo valeu");
                    v.Close();
                }
                var one = new Flow { Name = "Um", Main = "Principal PC.json", Recording = rec.Id };
                one.Reactions.Add(Reaction35("Aviso", "continue"));
                string onePath = FlowLibrary.Save(one, "Um");
                using (var v = OpenViewer356(rec, onePath, RecordingViewer.StepTarget))
                {
                    Assert(v.OnLine, "pedido pelo + Próximo passo, a gravação não abriu no próximo passo");
                    v.Close();
                }
                // The end of a take: the line only where it stops no macro.
                Func<string, bool> afterTake = delegate(string flowPath)
                {
                    bool onLine = false, opened = false;
                    MainForm.ShowViewerForTests = delegate(RecordingViewer v) { opened = true; onLine = v.OnLine; return null; };
                    try
                    {
                        using (var form = new MainForm())
                        {
                            form.Opacity = 0;
                            form.Show();
                            PumpFor(150);
                            var takeType = typeof(MainForm).GetNestedType("RoundTake", Hidden);
                            var take = Activator.CreateInstance(takeType, form, 0, flowPath, true);
                            // Simulate the binding captured by RoundTake.Begin before the writer runs.
                            takeType.GetProperty("Before").SetValue(take, Flow.Load(flowPath).Recording, null);
                            var fresh = MakeRecordingAt(DateTime.Now.AddMinutes(-1), 3569);
                            typeof(MainForm).GetMethod("AfterTake", Hidden).Invoke(form, new object[] { take, fresh, null });
                            Equal(fresh.Id, Flow.Load(flowPath).Recording, "a rodada concluída não substituiu a anterior");
                            PumpFor(60);
                            GoTo(form, "controle");
                            form.Hide();
                        }
                    }
                    finally { MainForm.ShowViewerForTests = null; }
                    Assert(opened, "a gravação não abriu sozinha no fim da gravação");
                    return onLine;
                };
                Assert(!afterTake(onePath), "a gravação que acabou abriu no próximo passo de um fluxo com o principal e uma reação que o continua");
                Assert(afterTake(portals), "a gravação que acabou não abriu no próximo passo da linha");
            }
            finally
            {
                FreshFlows();
                FreshRecordingsDir();
                DeleteMacros("Principal PC");
                ResetFormState();
            }
        }

        private static void TestAddBeside356()
        {
            // The model.
            var f = new Flow { Name = "Linha", Main = "Enel-Portal.json" };
            var a = Reaction35("A", "switch");
            a.Next = new FlowNode { Kind = "watch" };
            var b = Reaction35("B", "continue");
            a.Next.Reactions.Add(b);
            f.Reactions.Add(a);
            Assert(f.Line().EndAfter == b, "a prova não valeria: o B não é o último passo");
            var x = Reaction35("X", "continue");
            Assert(f.AddBeside(a.Next.Id, x), "a reação extra não entrou na espera");
            Assert(a.Next.Reactions.Contains(x) && a.Next.Reactions.Contains(b), "a reação extra não ficou ao lado do B");
            Assert(b.Then == "switch" && b.Next != null && b.Next.IsWatch && b.Next.Reactions.Count == 0, "o B não passou a esperar o próximo numa caixa dele: " + TreeText35(f));
            var line = f.Line();
            Assert(line.Open && line.EndNode == b.Next.Id && LineNames355(line) == "A,B", "a linha perdeu o fim com a reação extra: " + LineText355(line));
            Assert(f.Damage() == null && FlowsPage.Fits(f) == null, "o fluxo com a reação extra não é gravável");
            // One that passes on is no extra: nothing changes (it takes the line).
            var f2 = new Flow { Name = "Linha", Main = "Enel-Portal.json" };
            var a2 = Reaction35("A", "switch");
            a2.Next = new FlowNode { Kind = "watch" };
            var b2 = Reaction35("B", "continue");
            a2.Next.Reactions.Add(b2);
            f2.Reactions.Add(a2);
            var y = Reaction35("Y", "switch");
            y.Next = new FlowNode { Kind = "watch" };
            f2.AddBeside(a2.Next.Id, y);
            Equal("continue", b2.Then, "uma que passa, ao lado, mudou o último passo");
            // The main and a macro's box: the step continues its macro; nothing changes there.
            var m = new Flow { Name = "Clássico", Main = "Enel-Portal.json" };
            var aviso = Reaction35("Aviso", "continue");
            m.Reactions.Add(aviso);
            m.AddBeside("", Reaction35("Outro", "continue"));
            Equal("continue", aviso.Then, "ao lado de uma do principal, ela deixou de continuar o principal");
            var mb = new Flow { Name = "Macro", Main = "Enel-Portal.json" };
            var tela = Reaction35("Tela", "switch");
            tela.Next = new FlowNode { Kind = "macro", Macro = "Luta do boss.json" };
            var golpe = Reaction35("Golpe", "continue");
            tela.Next.Reactions.Add(golpe);
            mb.Reactions.Add(tela);
            mb.AddBeside(tela.Next.Id, Reaction35("Outro", "continue"));
            Equal("continue", golpe.Then, "ao lado de uma do macro da caixa, ela deixou de continuar o macro");
            // At the limit of levels: nothing changes, and the flow is still one the app writes.
            var deep = new Flow { Name = "Fundo", Main = "Enel-Portal.json" };
            for (int i = 1; i <= Flow.MaxDepth + 1; i++) deep.AddAtLineEnd(Reaction35("P" + i, "continue"));
            var last = deep.Line().EndAfter;
            string lastBox = deep.NodeOf(last.Id);
            Equal(Flow.MaxDepth, deep.LevelOf(lastBox), "a prova não valeria: o último passo não está no nível 20");
            deep.AddBeside(lastBox, Reaction35("Extra", "continue"));
            Equal("continue", last.Then, "no limite de níveis, o último passo ganhou uma caixa (21 níveis)");
            Assert(FlowsPage.Fits(deep) == null, "no limite, o fluxo ficou além do que o app grava: " + FlowsPage.Fits(deep));

            // Through the recording and the live capture.
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            var rec = ScriptRound356(3565);
            string path = PortalFlow356("Portais", rec);
            try
            {
                var g = Flow.Load(path);
                g.AddAtLineEnd(Reaction35("Carta", "continue"));
                FlowLibrary.SaveOver(g, path);
                string wait = Flow.Load(path).Reactions[0].Next.Id;
                using (var v = OpenViewer356(rec, path, wait))
                {
                    Equal("Reação extra, só na espera do passo 2", v.PlacesControl.Items.Find(p => p.Key == wait).Title, "o lugar da espera não disse de qual passo");
                    Equal(wait, v.Place, "a escolha não começou na espera escolhida");
                    MakeIn356(v, rec, 9, Extra356);
                    v.Close();
                }
                g = Flow.Load(path);
                var carta = g.FindReaction(g.Line().Steps[1].Id);
                Assert(carta.Name == "Carta" && carta.Then == "switch" && carta.Next != null && carta.Next.IsWatch, "pela gravação, a Carta não passou a esperar o próximo: " + TreeText35(g));
                Assert(g.Line().Open && g.Line().EndNode == carta.Next.Id, "pela gravação, a reação extra tirou o fim da linha: " + LineText355(g.Line()));
                // The live capture ("Nova reação no jogo") into the box of the last step.
                g.AddAtLineEnd(Reaction35("Saguão", "continue"));
                FlowLibrary.SaveOver(g, path);
                string sagBox = Flow.Load(path).NodeOf(Flow.Load(path).Line().EndAfter.Id);
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    page.OpenOnNode(path, sagBox, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    FlowsPage.EditReactionForTests = delegate(Reaction r)
                    {
                        r.Name = "Ao vivo";
                        r.Act = "none";
                        r.Images = new List<ReactionImage> { ImageOfSticker(Sticker(60, 30, 3566), new Point(10, 10), new Size(640, 360)) };
                        return r;
                    };
                    NewLive3515(page);   // 3.5.15: the box card's Nova reação › Capturar no jogo
                    PumpFor(40);
                });
                g = Flow.Load(path);
                var sag = g.AllReactions().Find(r => r.Name == "Saguão");
                Assert(g.AllReactions().Exists(r => r.Name == "Ao vivo" && g.NodeOf(r.Id) == sagBox), "a captura no jogo não entrou ao lado do Saguão");
                Assert(sag.Then == "switch" && sag.Next != null && g.Line().Open && g.Line().EndNode == sag.Next.Id, "pela captura no jogo, a reação extra tirou o fim da linha: " + LineText355(g.Line()));
            }
            finally
            {
                FlowsPage.EditReactionForTests = null;
                FreshFlows();
                FreshRecordingsDir();
                DeleteMacros("Principal PC");
                ResetFormState();
            }
        }

        // ---------------- the page ----------------

        private static void TestMapExtraRows356()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            var rec = MakeRecordingAt(DateTime.Now.AddMinutes(-5), 3567);
            SaveMacro(ClientMacro("Enel-Portal", 3), "Enel-Portal");
            var f = new Flow { Name = "Três passos", Main = "Enel-Portal.json", Recording = rec.Id };
            f.AddAtLineEnd(Reaction35("Barra", "continue"));
            f.AddAtLineEnd(Reaction35("Carta", "continue"));
            f.AddAtLineEnd(Reaction35("Saguão", "continue"));
            string path = FlowLibrary.Save(f, "Três passos");
            var c = new Flow { Name = "Clássico", Main = "Enel-Portal.json", Recording = rec.Id };
            c.Reactions.Add(Reaction35("Aviso", "continue"));
            string classic = FlowLibrary.Save(c, "Clássico");
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    MapComplete3515(page);   // 3.5.15: every box's "new" row is the complete map's
                    string opened = null, place = null;
                    MainForm.ShowViewerForTests = delegate(RecordingViewer v) { opened = v.TargetNode; place = v.Place; return null; };
                    page.OpenOn(path, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    var g = Flow.Load(path);
                    var barra = g.Reactions[0];
                    var w1 = barra.Next;
                    var w2 = w1.Reactions[0].Next;
                    Equal("Reação extra no principal", map.AddText, "a linha nova do principal (com o passo 1 que passa) não disse o que faz");
                    Equal("só no começo, com o passo 1", map.AddNote, "a linha nova do principal não disse que é só ali");   // 3.5.9
                    var n1 = map.Rows.Find(x => x.Next != null && x.Next.Id == w1.Id).Next;
                    var n2 = map.Rows.Find(x => x.Next != null && x.Next.Id == w2.Id).Next;
                    Equal("Reação extra nesta espera", n1.AddText, "a linha nova da espera do passo 2");
                    Equal("só aqui, com o passo 2", n1.AddNote, "a espera do passo 2 não disse que é só ali");
                    Equal("Reação extra nesta espera", n2.AddText, "a linha nova da espera do último passo");
                    Equal("só aqui, com o passo 3", n2.AddNote, "a espera do passo 3 não disse que é só ali");
                    int sag = map.Rows.FindIndex(x => x.Name == "Saguão");
                    Equal(4, map.Rows[sag].NextStep, "o fim da linha deixou de ser o Próximo passo (4)");
                    CheckPage35(form, page, "mapa com as reações extras");
                    ClickMap(map, map.CenterOfNodeAdd(w2.Id));
                    ChooseInMenu3515(page.MenuShown, "pick", "reação extra na espera");
                    Equal(w2.Id, opened, "a linha nova da espera não abriu a gravação nela");
                    Equal(w2.Id, place, "a gravação não começou na reação extra dessa espera");
                    // A main whose reaction continues it: as before.
                    page.OpenOn(classic, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    Equal("Nova reação", map.AddText, "num fluxo com o principal e uma reação que o continua, a linha nova mudou");
                });
            }
            finally
            {
                FreshFlows();
                FreshRecordingsDir();
                DeleteMacros("Enel-Portal");
                ResetFormState();
            }
        }

        private static void TestNoCuts356()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            string mainName = "EVENTO FOGO - principal 2";
            string hugeName = "EVENTO FOGO principal com um nome muito comprido para caber";
            string wideName = "EVENTO FOGO PRINCIPAL COM UM NOME TODO EM LETRAS MAIUSCULAS";   // 60 wide letters
            string longMacro = "Um macro de luta com um nome bem comprido de propósito";
            SaveMacro(ClientMacro(mainName, 3), mainName);
            SaveMacro(ClientMacro(hugeName, 3), hugeName);
            SaveMacro(ClientMacro(longMacro, 2), longMacro);
            // His flow: the bar (step 1), the card (step 2, back to the main).
            var f = new Flow { Name = "Portais", Main = mainName + ".json" };
            f.AddAtLineEnd(Reaction35("Barra", "continue"));
            var carta = Reaction35("Carta", "back");
            f.AddAtLineEnd(carta);
            carta.BackTo = "";
            var run = Reaction35("Unidades com um nome bem comprido para ver o título quebrar", "continue");
            run.Act = "macro";
            run.Macro = longMacro + ".json";
            f.Reactions.Add(run);   // loose in the main: no step
            string path = FlowLibrary.Save(f, "Portais");
            var deep = new Flow { Name = "Fundo", Main = mainName + ".json" };
            var tela = Reaction35("Tela", "switch");
            tela.Next = new FlowNode { Kind = "macro", Macro = longMacro + ".json" };
            var golpe = Reaction35("Golpe", "switch");
            golpe.Next = new FlowNode { Kind = "watch" };
            tela.Next.Reactions.Add(golpe);
            tela.Next.Reactions.Add(Reaction35("Unidades com um nome bem comprido para ver o título quebrar", "continue"));   // beside the step: no step
            deep.Reactions.Add(tela);
            string deepPath = FlowLibrary.Save(deep, "Fundo");
            var h = new Flow { Name = "Enorme", Main = hugeName + ".json" };
            h.Reactions.Add(Reaction35("Aviso", "continue"));
            string huge = FlowLibrary.Save(h, "Enorme");
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = PageField<FlowMap>(page, "_map");
                    var card = PageField<ReactionCard>(page, "_card");
                    Func<string, ReactionCard> open = delegate(string name)
                    {
                        ClickMap(map, map.CenterOfRow(map.Rows.FindIndex(x => x.Name == name)));
                        PumpFor(30);
                        return card;
                    };
                    page.OpenOn(path, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    // A step's title.
                    open("Carta");
                    // 3.5.15: the name and the step are the panel's heading.
                    Assert(PaneHeading3515(page).StartsWith("Carta | Etapa 2 ", StringComparison.Ordinal), "o topo do painel não disse o passo: " + PaneHeading3515(page));
                    // The Depois whole: "Volta ao EVENTO FOGO - principal 2 ↩" (it said "EVENTO FOGO - princi…").
                    Assert(card.ThenControl.Items.Contains("Volta ao " + mainName + " ↩"), "o Depois não tem a volta com o nome inteiro: " + string.Join(" | ", card.ThenControl.Items.ToArray()));
                    foreach (var it in card.ThenControl.Items) Assert(!it.Contains("…"), "uma opção do Depois foi cortada: " + it);
                    CheckPage35(form, page, "cartão do passo com os nomes inteiros");
                    // A long title wraps, the mark under it; the Ação says the macro, whole or in other words.
                    open("Unidades com um nome bem comprido para ver o título quebrar");
                    var paneTitle = PageField<TextLabel>(page, "_paneTitle");
                    Equal("Unidades com um nome bem comprido para ver o título quebrar", paneTitle.Text, "o título comprido mudou");
                    Assert(Draw.MeasureWrappedHeight(paneTitle.Text, paneTitle.Font, paneTitle.Width) <= paneTitle.Height + 2, "o título comprido não coube nas linhas do topo do painel (" + paneTitle.Bounds + ")");
                    Assert(PageField<TabStrip>(page, "_paneTabs").Top >= PageField<TextLabel>(page, "_paneSubtitle").Bottom, "o título comprido empurrou o subtítulo para cima das abas");
                    Equal(longMacro, card.ActMacroCaption, "o campo do macro não disse o macro inteiro");
                    StringContains(card.SayText, longMacro, "a frase não disse o macro que ela roda");
                    CheckPage35(form, page, "cartão com título comprido");
                    // The narrowest window: other words, never "…".
                    var size = form.Size;
                    form.Size = form.MinimumSize;
                    PumpFor(60);
                    open("Carta");
                    foreach (var it in card.ThenControl.Items) Assert(!it.Contains("…"), "na largura mínima, uma opção do Depois foi cortada: " + it);
                    CheckPage35(form, page, "cartão do passo na largura mínima");
                    form.Size = size;
                    PumpFor(60);
                    // A main name too long for the box: the same choices in other words.
                    page.OpenOn(huge, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    open("Aviso");
                    Assert(card.ThenControl.Items.Contains("Continuar com o principal") || card.ThenControl.Items.Contains("Continuar com o " + hugeName),
                           "o Continua com o nome enorme: " + string.Join(" | ", card.ThenControl.Items.ToArray()));
                    foreach (var it in card.ThenControl.Items) Assert(!it.Contains("…"), "com o nome enorme, uma opção do Depois foi cortada: " + it);
                    CheckPage35(form, page, "cartão com o principal de nome enorme");
                    // The macro's card: the way to it whole.
                    var nodeCard = PageField<NodeCard>(page, "_nodeCard");
                    page.OpenOn(path, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    string wait = Flow.Load(path).Reactions[0].Next.Id;
                    ClickMap(map, map.CenterOfNode(wait));
                    PumpFor(30);
                    // 3.5.15: the title is the way to the box; the subtitle what it is.
                    Assert(PaneTitle3515(page).EndsWith(" › Espera a próxima reação", StringComparison.Ordinal) && PaneSub3515(page).StartsWith("Espera · após ", StringComparison.Ordinal), "o topo do painel da espera: " + PaneHeading3515(page));
                    CheckPage35(form, page, "cartão da espera");
                    // A long way to a box: on lines of its own, whole.
                    page.OpenOn(deepPath, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    string deepWait = Flow.Load(deepPath).Reactions[0].Next.Reactions[0].Next.Id;
                    ClickMap(map, map.CenterOfNode(deepWait));
                    PumpFor(30);
                    var deepSub = PageField<TextLabel>(page, "_paneSubtitle");
                    Assert(PaneTitle3515(page).EndsWith(" › Espera a próxima reação", StringComparison.Ordinal) && PaneSub3515(page).StartsWith("Espera · após ", StringComparison.Ordinal), "o topo do painel da espera funda: " + PaneHeading3515(page));
                    var wayTitle = PageField<TextLabel>(page, "_paneTitle");
                    Assert(Draw.MeasureWrappedHeight(wayTitle.Text, wayTitle.Font, wayTitle.Width) <= wayTitle.Height + 2, "o caminho comprido não coube no título (" + wayTitle.Bounds + ")");
                    Assert(Draw.MeasureWrappedHeight(deepSub.Text, deepSub.Font, deepSub.Width) <= deepSub.Height + 2, "o subtítulo comprido não coube (" + deepSub.Bounds + ")");
                    CheckPage35(form, page, "cartão da espera com o caminho comprido");
                    // A reaction there: its title (the way and the name) goes down a line, whole, the mark under it.
                    open("Unidades com um nome bem comprido para ver o título quebrar");
                    var deepTitle = PageField<TextLabel>(page, "_paneTitle");
                    Equal("Unidades com um nome bem comprido para ver o título quebrar", deepTitle.Text, "o título comprido mudou na ramificação");
                    StringContains(PageField<TextLabel>(page, "_paneSubtitle").Text, longMacro, "o subtítulo não disse a caixa da reação");
                    Assert(deepTitle.Wrap && Draw.MeasureWrappedHeight(deepTitle.Text, deepTitle.Font, deepTitle.Width) <= deepTitle.Height + 2, "o título comprido não desceu uma linha (ou cortou)");
                    Assert(PageField<TabStrip>(page, "_paneTabs").Top >= PageField<TextLabel>(page, "_paneSubtitle").Bottom, "o título comprido empurrou o subtítulo para cima das abas");
                    CheckPage35(form, page, "cartão com o título em mais de uma linha");
                });
                // The Avançado: the Depois whole, or in other words.
                var settings = new Settings();
                var theme = Theme.Resolve(settings);
                var place = new ReactionPlace { Here = wideName, Number = 1, Count = 1 };
                var extras = new ReactionFormExtras { FlowName = "Enorme", MainName = wideName, Place = place };
                using (var form = Quiet<ReactionForm>(delegate { return new ReactionForm(theme, settings, 1, Reaction35("Aviso", "continue"), new List<LibraryEntry>(), null, null, extras); }))
                {
                    form.Show();
                    PumpFor(80);
                    var then = PageField<Dropdown>(form, "_then");
                    foreach (var it in then.Items) Assert(!it.Contains("…"), "no Avançado, uma opção do Depois foi cortada: " + it);
                    Assert(then.Items.Contains("Continuar com o principal"), "no Avançado, o nome largo não virou outras palavras: " + string.Join(" | ", then.Items.ToArray()));
                    Assert(((ICutCheck)then).CutReport() == null, "o Depois do Avançado não coube: " + ((ICutCheck)then).CutReport());
                    CheckLayout(form, "Avançado com o principal de nome enorme");
                }
                // The picture of a reaction in a question (Remover, Fim da linha): its name whole.
                string longTitle = "Unidades com um nome bem comprido para ver o título quebrar";
                using (var host = Quiet<QuietForm>(delegate { return new QuietForm { ShowInTaskbar = false, ClientSize = new Size(420, 120) }; }))
                {
                    var summary = new ReactionSummary(Reaction35("Longa", "continue"), null, -1, longTitle, "no principal");
                    host.Controls.Add(summary);
                    summary.ApplyTheme(theme);
                    summary.Bounds = new Rectangle(10, 10, 360, 80);
                    host.Show();
                    PumpFor(30);
                    Equal(longTitle, summary.NameText, "o nome no quadro da pergunta");
                    CheckLayout(host, "quadro da reação com nome comprido");
                }
                // The rehearsal's bar: "Esta também é <reação>" whole, or in other words.
                using (var bar = Quiet<RehearsalBar>(delegate { return new RehearsalBar(theme, settings, "Portais", "F5", "F6"); }))
                {
                    bar.Show();
                    var items = new List<MissedItem> { new MissedItem { Index = 0, Number = 1, Name = "Recompensa", Score = 70, Min = 85 } };
                    bar.ShowMissed("Qual reação devia ter agido?", items, 0, "");
                    bar.SetAddCaption("Esta também é Recompensa");
                    PumpFor(40);
                    Equal("Esta também é Recompensa", bar.AddCaption, "com um nome curto, o botão não disse o nome");
                    string longReaction = "RECOMPENSA RARA QUE SO APARECE NO FIM DA PARTIDA DO CHEFE";   // 57 wide letters
                    bar.SetAddCaption("Esta também é " + longReaction);
                    PumpFor(40);
                    Equal("Esta também é " + longReaction, bar.AddCaption, "o botão não disse o nome inteiro");
                    var add = (Control)typeof(RehearsalBar).GetField("_add", Hidden).GetValue(bar);
                    var again = (Control)typeof(RehearsalBar).GetField("_recapture", Hidden).GetValue(bar);
                    Assert(again.Top > add.Top, "com o nome comprido, os botões não desceram uma linha (passariam da faixa)");
                    CheckLayout(bar, "faixa do ensaio com um nome comprido");
                }
            }
            finally
            {
                FreshFlows();
                FreshRecordingsDir();
                DeleteMacros(mainName, hugeName, longMacro);
                ResetFormState();
            }
        }

        private static void TestPinsApart356()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            var rec = ScriptRound356(3568);
            string path = PortalFlow356("Portais", rec);
            try
            {
                // Two steps cut from the same second (his 1-second recording), and one at the end.
                var f = Flow.Load(path);
                var p2 = Reaction35("Passo 2", "continue");
                p2.SourceRecording = rec.Id;
                p2.SourceMs = rec.Shots[0].T;
                f.AddAtLineEnd(p2);
                var p3 = Reaction35("Passo 3", "continue");
                p3.SourceRecording = rec.Id;
                p3.SourceMs = p2.SourceMs;
                f.AddAtLineEnd(p3);
                var p4 = Reaction35("Passo 4", "continue");
                p4.SourceRecording = rec.Id;
                p4.SourceMs = rec.Shots[rec.Shots.Count - 1].T;
                f.AddAtLineEnd(p4);
                var p5 = Reaction35("Passo 5", "continue");
                p5.SourceRecording = rec.Id;
                p5.SourceMs = p4.SourceMs;
                f.AddAtLineEnd(p5);
                FlowLibrary.SaveOver(f, path);
                using (var v = OpenViewer356(rec, path, RecordingViewer.LineTarget))
                {
                    var rects = v.StepPinRectsForTests;
                    Equal(4, rects.Count, "os pinos numerados");
                    var strip = ViewerField<Control>(v, "_strip");
                    for (int i = 0; i < rects.Count; i++)
                    {
                        Assert(rects[i].Left >= 0 && rects[i].Right <= strip.ClientSize.Width, "um pino saiu da tira: " + rects[i] + " numa tira de " + strip.ClientSize.Width);
                        for (int j = i + 1; j < rects.Count; j++)
                            Assert(!rects[i].IntersectsWith(rects[j]), "dois pinos ficaram um em cima do outro: " + rects[i] + " e " + rects[j]);
                    }
                    Assert(rects[0].Left < rects[1].Left, "os pinos do mesmo segundo não ficaram na ordem dos passos");
                    v.Close();
                }
            }
            finally
            {
                FreshFlows();
                FreshRecordingsDir();
                DeleteMacros("Principal PC");
                ResetFormState();
            }
        }
    }
}
