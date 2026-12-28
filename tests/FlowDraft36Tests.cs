using System;
using System.Collections.Generic;
using System.Drawing;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterFlowDraft36Tests()
        {
            Run("3.6 ensino ao vivo: as duas ordens, desistência, ativação e reabertura", TestLiveRecoveryDraft36);
            Run("3.6 alcance recusado preserva o Depois e salva só o nome", TestScopeRefused36);
            Run("3.6 rascunho preserva exclusões, pede confirmação no menu e recusa edição antiga", TestDraftConflict36);
            Run("3.6 a edição que não cabe no histórico pede confirmação antes de salvar", TestHistoryConsent36);
            Run("3.6 prioridade na etapa mantém a posição da global que abriu o caminho", TestHiddenGlobal36);
        }

        private static void CheckScreens36(Reaction trigger, int ways)
        {
            Assert(!trigger.Off && trigger.StallAfterMinutes > 0, "Ligar deixou a recuperação inativa");
            Equal<string>(null, Flow.RecoveryBranchProblem(trigger), "a recuperação salva ficou sem saída");
            var screens = trigger.Next.Reactions;
            Equal(ways + 1, screens.Count, "as telas não ficaram na mesma espera");
            Equal(ways, screens.FindAll(x => x.Next == null && x.Act == "clicks" && x.Then == "continue" && x.Clicks.Count == 1).Count, "telas do caminho");
            Equal(1, screens.FindAll(x => x.Next == null && x.Act == "none" && x.Then == "back" && string.IsNullOrEmpty(x.BackTo) && x.Clicks.Count == 0).Count, "volta à primeira etapa");
        }

        private static void TestLiveRecoveryDraft36()
        {
            foreach (bool startFirst in new[] { true, false })
            {
                var f = BossFlow35();
                var trigger = f.Reactions[2];
                trigger.Off = true;
                WithFlow36(f, true, delegate(MainForm form, FlowsPage page, string path)
                {
                    CallHidden(page, "ChooseReaction", trigger.Id);
                    var o = Options36(page);
                    ClickControl(o.RecoverRow);
                    ClickControl(o.SuitButton);
                    o.MinutesControl.Value = 7;
                    int captures = 0;
                    foreach (bool start in new[] { startFirst, !startFirst })
                    {
                        CaptureRequest request = null;
                        FlowsPage.CaptureForTests = delegate(CaptureRequest q)
                        {
                            request = q;
                            captures++;
                            return new CaptureResult
                            {
                                Frame = Backdrop(640, 360, 50 + captures), Cut = new Rectangle(190, 110, 90, 54),
                                Clicks = start ? new List<Point>() : new List<Point> { new Point(230, 145) }
                            };
                        };
                        Answering("Tirar uma foto só", delegate { ClickControl(start ? o.StartButton : o.WayButton); });
                        Assert(request != null && !request.ChooseAct && request.WantClicks == !start && request.NeedClicks == !start, "a captura pediu a ação errada");
                        Equal(captures, o.Working.Next.Reactions.Count, "a captura não ficou na espera do rascunho");
                        Assert(Saved36(path, trigger.Id).Next == null, "ensinar uma tela alterou o arquivo");
                    }
                    Answering("Revisar", delegate { ClickControl(PageField<IconButton>(page, "_setup")); });
                    Assert(o.Recovery && o.NeedsActivation && Saved36(path, trigger.Id).Next == null, "revisar ligou ou descartou o rascunho");
                    Assert(o.ApplyButton.Enabled && o.ApplyButton.Caption == "Ligar", "faltou a confirmação de Ligar");
                    ClickControl(o.ApplyButton);
                    var saved = Saved36(path, trigger.Id);
                    CheckScreens36(saved, 1);
                    Equal(7, saved.StallAfterMinutes, "tempo do rascunho");
                    Equal(1, PageField<FlowEditHistory>(page, "_editHistory").UndoCount, "o ensino não foi uma só edição");
                    page.Reload(path);
                    Assert(!OptionsNow36(page).HasChanges, "a recuperação salva voltou como rascunho");
                });
            }
        }

        private static void TestScopeRefused36()
        {
            var flow = BossFlow35();
            var busy = flow.Reactions[1].Next.Reactions;
            while (busy.Count < Flow.MaxReactions - 1) busy.Add(Reaction35("Extra " + busy.Count, "continue"));
            var local = flow.Reactions[2];
            local.Then = "restart";
            WithFlow36(flow, true, delegate(MainForm form, FlowsPage page, string path)
            {
                CallHidden(page, "ChooseReaction", local.Id);
                var options = Options36(page);
                OptionName36(options, "Novo nome");
                options.AnywhereControl.Checked = true;
                ClickControl(options.ApplyButton);
                var saved = Saved36(path, local.Id);
                Equal("Novo nome/False/restart", saved.Name + "/" + saved.Everywhere + "/" + saved.Then, "o limite mudou o destino");
                StringContains(page.MessageText, "o Depois dela ficou como estava", "não explicou o que foi recusado");
            });
        }

        private static void TestDraftConflict36()
        {
            var flow = BossFlow35();
            string global = flow.Reactions[0].Id;
            var boss = flow.Reactions[1];
            boss.Next.SkipGlobals.Add(global);
            WithFlow36(flow, true, delegate(MainForm form, FlowsPage page, string path)
            {
                CallHidden(page, "ChooseReaction", boss.Id);
                var o = Options36(page);
                Assert(o.Working.Next.SkipGlobals.Contains(global), "o rascunho perdeu a exclusão");
                OptionName36(o, "Confronto");
                foreach (Action leave in new Action[] {
                    delegate { ClickControl(PageField<IconButton>(page, "_paneMore")); },
                    delegate { CallHidden(page, "DoToLineEnd"); },
                    delegate { CallHidden(page, "DoRemoveReaction"); } })
                {
                    var question = Answering("Continuar editando", leave);
                    Assert(question != null && o.HasChanges && o.Working.Name == "Confronto", "a ação perdeu o rascunho");
                }
                ClickControl(o.ApplyButton);
                var saved = Saved36(path, boss.Id);
                Assert(saved.Name == "Confronto" && saved.Next.SkipGlobals.Contains(global), "a edição perdeu a exclusão");
                o = OptionsNow36(page);
                OptionName36(o, "Meu nome");
                var other = Flow.Load(path);
                other.FindReaction(boss.Id).Next.Reactions[0].Name = "Outro editor";
                FlowLibrary.SaveOver(other, path);
                page.ShowAgain(path, null);
                ClickControl(o.ApplyButton);
                saved = Saved36(path, boss.Id);
                Equal("Confronto/Outro editor", saved.Name + "/" + saved.Next.Reactions[0].Name, "uma cópia antiga sobrescreveu a nova");
                Assert(o.HasChanges, "a recusa perdeu o rascunho");
                ClickControl(o.CancelButton);
            });
        }

        private static void TestHistoryConsent36()
        {
            WithFlow36(BossFlow35(), true, delegate(MainForm form, FlowsPage page, string path)
            {
                var history = PageField<FlowEditHistory>(page, "_editHistory");
                CallHidden(page, "Change", (Action<Flow>)delegate(Flow f) { f.MainOnce = !f.MainOnce; });
                Assert(history.CanUndo, "a primeira edição não ficou no histórico");
                // Same boundary as a very large document, with a small fixture.
                typeof(FlowEditHistory).GetField("_maxBytes", Hidden).SetValue(history, 1L);
                Action remove = delegate { CallHidden(page, "Change", (Action<Flow>)delegate(Flow f) { f.Reactions.RemoveAt(2); }); };
                var prompt = Answering("Cancelar", remove);
                Assert(prompt != null && history.CanUndo && Flow.Load(path).Reactions.Count == 3, "cancelar perdeu a reação ou o histórico");
                Answering("Salvar sem desfazer", remove);
                Assert(!history.CanUndo && Flow.Load(path).Reactions.Count == 2, "confirmação não aplicada");
            });
        }

        private static void TestHiddenGlobal36()
        {
            var flow = BossFlow35();
            var hidden = flow.Reactions[0];
            var a = Reaction35("Primeira", "continue");
            var c = Reaction35("Última", "continue");
            a.Everywhere = c.Everywhere = true;
            flow.Reactions.Insert(0, a);
            flow.Reactions.Insert(2, c);
            WithFlow36(flow, true, delegate(MainForm form, FlowsPage page, string path)
            {
                RaiseLook36(page, hidden.Next.Id, c.Id);
                var list = Flow.Load(path).Reactions;
                Assert(list[0].Id == c.Id && list[1].Id == hidden.Id && list[2].Id == a.Id, "a seta mudou a reação que não estava na lista");
            });
        }
    }
}
