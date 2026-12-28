using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunFlowEditHistoryTests()
        {
            Run("histórico do fluxo: todos os campos e imagens são snapshots profundos; evidências e ids não se perdem", TestFlowHistoryDeepSnapshots);
            Run("histórico do fluxo: remover ramificação restaura conexões, volta e exclusões globais", TestFlowHistoryTree);
            Run("histórico do fluxo: desfazer/refazer, no-op preserva refazer e edição nova o invalida", TestFlowHistoryTimeline);
            Run("histórico do fluxo: salvamento recusado ou lançado não consome pilha nem muda documento", TestFlowHistoryFailedWrite);
            Run("histórico do fluxo: mudança externa, arquivo ausente e dependência ausente recusam sem escrever", TestFlowHistoryConflicts);
            Run("histórico do fluxo: profundidade e orçamento incluem ambas as pilhas; edição grande não oferece undo antigo", TestFlowHistoryLimits);
            Run("histórico do fluxo: troca/renomeação limpa; documento divergente inicia nova sequência", TestFlowHistoryReset);
            Run("histórico do fluxo: gravação e macros externos não são tocados por desfazer/refazer", TestFlowHistoryReferencesOnly);
        }

        private static Flow HistoryCopy(Flow f)
        { var s = Flow.NewSerializer(); return s.Deserialize<Flow>(s.Serialize(f)); }

        private static string HistoryJson(Flow f)
        {
            var serializer = Flow.NewSerializer();
            // GetProperties/JavaScriptSerializer do not promise object-key
            // order, and their reflection cache can differ after restoring a
            // snapshot. Compare ALL fields and ordered lists, not that order.
            // This independent test normalizer does not use the production
            // snapshot/hash, so stripping fields in production still fails.
            return serializer.Serialize(HistoryOrderedValue(serializer.DeserializeObject(serializer.Serialize(f))));
        }

        private static object HistoryOrderedValue(object value)
        {
            var map = value as IDictionary<string, object>;
            if (map != null)
            {
                var sorted = new SortedDictionary<string, object>(StringComparer.Ordinal);
                foreach (var pair in map) sorted.Add(pair.Key, HistoryOrderedValue(pair.Value));
                return sorted;
            }
            var list = value as IList;
            if (list != null)
            {
                var items = new object[list.Count];
                for (int i = 0; i < list.Count; i++) items[i] = HistoryOrderedValue(list[i]);
                return items;
            }
            return value;
        }

        private static Flow HistoryFullFixture()
        {
            var global = new Reaction {
                Id = "global", Name = "Carta", Where = "all", MinScore = 87,
                Act = "clicks", ClickRefW = 800, ClickRefH = 600, Macro = "Extra.json",
                Then = "continue", BackTo = "", Everywhere = true, Off = true,
                Checked = "bad", CheckedSig = "ABC123", CheckedNote = "nota de ensaio", BadImage = "evidencia-png",
                SourceRecording = "20261007-120000", SourceMs = 1201, ActDelayMs = 250,
                StallAfterMinutes = 0, RecoveryMaxMinutes = 3,
                Images = new List<ReactionImage> { new ReactionImage { Png = "png-salvo", X = 15, Y = 27, W = 24, H = 31, RefW = 800, RefH = 600 } },
                Clicks = new List<ReactionClick> { new ReactionClick { X = 50, Y = 70, DelayAfterMs = 123 } }
            };
            global.VisualReference = ReferenceFixtureForTests();
            var back = new Reaction { Id = "back", Name = "Voltar", Act = "none", Then = "back", BackTo = "",
                Images = new List<ReactionImage> { new ReactionImage { Png = "volta-png", W = 20, H = 20, RefW = 800, RefH = 600 } } };
            var next = new FlowNode { Id = "node", Kind = "macro", Macro = "Unidades.json", ArriveMs = 1000,
                Once = true, SkipGlobals = new List<string> { "global" }, Reactions = new List<Reaction> { back }, VisualReference = ReferenceFixtureForTests() };
            var branch = new Reaction { Id = "branch", Name = "Inimigo", Act = "none", Then = "switch", Next = next };
            return new Flow { Name = "Histórico", Main = "Inicio.json", LoopMode = "time", MaxMinutes = 17,
                LastRehearsal = "07/10 12:00", Recording = "20261007-120000", MainArriveMs = 500, MainOnce = true,
                MaxRecoveries = 4, MainSkipGlobals = new List<string> { "global" }, Reactions = new List<Reaction> { global, branch }, MainReference = ReferenceFixtureForTests() };
        }

        // New persistent fields cannot be silently omitted from the fixture:
        // this fails until their round-trip preservation is also exercised.
        private static void HistoryCheckFields(Type type, string names)
        {
            var known = new HashSet<string>(names.Split(','));
            foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                if (p.CanWrite && p.GetSetMethod() != null)
                    Assert(known.Remove(p.Name), "novo campo sem prova de preservação: " + type.Name + "." + p.Name);
            Equal(0, known.Count, "o teste lista campo que não existe em " + type.Name);
        }

        private static void TestFlowHistoryDeepSnapshots()
        {
            HistoryCheckFields(typeof(Flow), "Name,Main,LoopMode,MaxMinutes,Reactions,LastRehearsal,Recording,MainArriveMs,MainOnce,MaxRecoveries,MainSkipGlobals,MainReference");
            HistoryCheckFields(typeof(Reaction), "Id,Name,Images,Where,MinScore,Act,Clicks,ClickRefW,ClickRefH,Macro,Then,Next,BackTo,Everywhere,Off,Checked,CheckedSig,CheckedNote,BadImage,SourceRecording,SourceMs,ActDelayMs,StallAfterMinutes,RecoveryMaxMinutes,VisualReference");
            HistoryCheckFields(typeof(FlowNode), "Id,Kind,Macro,Reactions,ArriveMs,Once,SkipGlobals,VisualReference");
            HistoryCheckFields(typeof(ReactionImage), "Png,X,Y,W,H,RefW,RefH");
            HistoryCheckFields(typeof(ReactionClick), "X,Y,DelayAfterMs");
            HistoryCheckFields(typeof(VisualReference), "Version,Label,ImageJpeg,Width,Height,AppProcess,Points");
            HistoryCheckFields(typeof(VisualReferencePoint), "Id,Name,X,Y");
            var before = HistoryFullFixture();
            var after = HistoryCopy(before); after.MainArriveMs = 4000;
            string beforeJson = HistoryJson(before), afterJson = HistoryJson(after);
            var evidenceChanged = HistoryCopy(before); evidenceChanged.Reactions[0].CheckedNote = "nota diferente";
            Assert(beforeJson != HistoryJson(evidenceChanged), "comparador perdeu evidência");
            var pixelsChanged = HistoryCopy(before); pixelsChanged.Reactions[1].Next.Reactions[0].Images[0].Png = "outros pixels";
            Assert(beforeJson != HistoryJson(pixelsChanged), "comparador perdeu bytes da imagem aninhada");
            var orderChanged = HistoryCopy(before); orderChanged.Reactions.Reverse();
            Assert(beforeJson != HistoryJson(orderChanged), "comparador perdeu ordem/prioridade de reações");
            Equal(FlowEditHistory.Signature(before), FlowEditHistory.Signature(HistoryCopy(before)), "assinatura não é estável após releitura");
            Assert(FlowEditHistory.Signature(before) != FlowEditHistory.Signature(after), "assinatura perdeu espera do início");
            Assert(FlowEditHistory.Signature(null) == null, "arquivo ausente tem assinatura");
            var current = HistoryCopy(after);
            var h = new FlowEditHistory();
            Assert(h.Record(before, after), "não guardou a edição");
            before.Reactions[0].Images[0].Png = "origem alterada";
            before.MainSkipGlobals.Clear(); before.Reactions[1].Next.Reactions.Clear();
            after.Reactions[0].Clicks[0].X = 999; after.Reactions.Clear();
            Flow restored; string why;
            Assert(h.TryUndo(current, delegate(Flow candidate) { Equal(beforeJson, HistoryJson(candidate), "candidato perdeu campos"); return true; }, out restored, out why), why);
            Equal(beforeJson, HistoryJson(restored), "undo não é cópia completa do antes");
            restored.Reactions[0].Images[0].Png = "resultado alterado";
            Assert(h.TryRedo(Flow.NewSerializer().Deserialize<Flow>(beforeJson), delegate { return true; }, out restored, out why), why);
            Equal(afterJson, HistoryJson(restored), "resultado alterou a pilha ou redo perdeu campos");
            Equal(afterJson, HistoryJson(current), "undo mudou o documento recebido");
        }

        private static void TestFlowHistoryTree()
        {
            var before = HistoryFullFixture(); var after = HistoryCopy(before);
            after.Reactions.RemoveAt(1); after.MainSkipGlobals.Clear();
            var h = new FlowEditHistory(); h.Record(before, after);
            Flow restored; string why;
            Assert(h.TryUndo(after, delegate { return true; }, out restored, out why), why);
            Equal("node", restored.Reactions[1].Next.Id, "id do nó perdido");
            Equal("back", restored.Reactions[1].Next.Reactions[0].Id, "reação de volta perdida");
            Equal("back", restored.Reactions[1].Next.Reactions[0].Then, "destino da volta mudou");
            Equal("global", restored.Reactions[1].Next.SkipGlobals[0], "exclusão do nó perdida");
            Equal("global", restored.MainSkipGlobals[0], "exclusão do início perdida");
            Assert(h.TryRedo(restored, delegate { return true; }, out restored, out why), why);
            Equal(1, restored.Reactions.Count, "refazer não removeu a ramificação");
        }

        private static void TestFlowHistoryTimeline()
        {
            var a = HistoryFullFixture(); var b = HistoryCopy(a); b.MaxMinutes = 18;
            var c = HistoryCopy(b); c.MaxMinutes = 19;
            var h = new FlowEditHistory(); h.Record(a, b); h.Record(b, c);
            Flow restored; string why;
            Assert(h.TryUndo(c, delegate { return true; }, out restored, out why), why);
            Equal(18, restored.MaxMinutes, "primeiro undo");
            Assert(!h.Record(restored, HistoryCopy(restored)), "no-op criou edição");
            Assert(h.CanRedo && h.UndoCount == 1 && h.RedoCount == 1, "no-op apagou redo");
            Assert(h.TryUndo(restored, delegate { return true; }, out restored, out why), why);
            Equal(17, restored.MaxMinutes, "segundo undo");
            Assert(h.TryRedo(restored, delegate { return true; }, out restored, out why), why);
            Equal(18, restored.MaxMinutes, "primeiro redo");
            var next = HistoryCopy(restored); next.MaxMinutes = 23;
            Assert(h.Record(restored, next), "edição nova recusada");
            Assert(!h.CanRedo, "edição nova manteve redo antigo");
            Assert(h.TryUndo(next, delegate { return true; }, out restored, out why), why);
            Equal(18, restored.MaxMinutes, "undo da edição nova");
        }

        private static void TestFlowHistoryFailedWrite()
        {
            var a = HistoryFullFixture(); var b = HistoryCopy(a); b.MainOnce = false;
            var h = new FlowEditHistory(); h.Record(a, b);
            long bytes = h.RetainedBytes; string current = HistoryJson(b);
            Flow restored; string why;
            Assert(!h.TryUndo(b, delegate(Flow candidate) { candidate.Reactions.Clear(); return false; }, out restored, out why), "write recusado passou");
            Assert(restored == null && h.CanUndo && !h.CanRedo && why != null, "falha consumiu estado");
            Assert(!h.TryUndo(b, delegate { throw new IOException("disco indisponível"); }, out restored, out why), "exceção passou");
            Equal(current, HistoryJson(b), "tentativa falha alterou documento");
            Equal(bytes, h.RetainedBytes, "falha alterou orçamento");
            Assert(h.TryUndo(b, delegate { return true; }, out restored, out why), why);
            var undone = restored;
            Assert(!h.TryRedo(undone, delegate { return false; }, out restored, out why), "redo falho passou");
            Assert(!h.CanUndo && h.CanRedo, "redo falho consumiu pilha");
            Assert(h.TryRedo(undone, delegate { return true; }, out restored, out why), why);
            Equal(current, HistoryJson(restored), "retry de redo perdeu dados");
            Assert(h.TryUndo(restored, delegate(Flow candidate)
            {
                string nestedWhy; Flow nestedResult;
                Assert(!h.Record(a, b, out nestedWhy), "salvamento reentrante registrou edição");
                Assert(!h.TryUndo(b, delegate { throw new Exception("não deve chegar aqui"); }, out nestedResult, out nestedWhy), "salvamento reentrante consumiu edição");
                return true;
            }, out restored, out why), why);
            Assert(!h.CanUndo && h.CanRedo, "reentrância mudou pilhas");
        }

        private static void TestFlowHistoryConflicts()
        {
            var a = HistoryFullFixture(); var b = HistoryCopy(a); b.MaxRecoveries = 5;
            var h = new FlowEditHistory(); h.Record(a, b);
            int writes = 0; Func<Flow, bool> persist = delegate { writes++; return true; };
            var external = HistoryCopy(b); external.Reactions[0].CheckedNote = "outro editor marcou";
            Flow restored; string why;
            Assert(!h.TryUndo(external, persist, out restored, out why), "evidência externa foi sobrescrita");
            external = HistoryCopy(b); external.Reactions[0].Images[0].Png = "outro PNG";
            Assert(!h.TryUndo(external, persist, out restored, out why), "imagem externa foi sobrescrita");
            external = HistoryCopy(b); external.Reactions.Reverse();
            Assert(!h.TryUndo(external, persist, out restored, out why), "prioridade externa foi sobrescrita");
            Assert(!h.TryUndo(null, persist, out restored, out why), "arquivo ausente passou");
            Assert(!h.TryUndo(b, null, out restored, out why), "persistência ausente passou");
            Equal(0, writes, "conflito chamou persistência");
            Assert(h.CanUndo && !h.CanRedo, "conflito consumiu histórico");
            Assert(h.TryUndo(b, persist, out restored, out why), why);
            external = HistoryCopy(restored); external.MainSkipGlobals.Clear();
            Assert(!h.TryRedo(external, persist, out restored, out why), "redo sobrescreveu exclusão externa");
            Equal(1, writes, "redo divergente escreveu");
            Assert(h.CanRedo && !h.CanUndo, "redo divergente consumiu histórico");
        }

        private static void TestFlowHistoryLimits()
        {
            var h = new FlowEditHistory(2, 1024 * 1024);
            var a = HistoryFullFixture(); var b = HistoryCopy(a); b.MaxMinutes++;
            var c = HistoryCopy(b); c.MaxMinutes++; var d = HistoryCopy(c); d.MaxMinutes++;
            h.Record(a, b); h.Record(b, c); h.Record(c, d);
            Equal(2, h.UndoCount, "limite de entradas não aplicado");
            Flow restored; string why;
            Assert(h.TryUndo(d, delegate { return true; }, out restored, out why), why);
            long bytes = h.RetainedBytes;
            Assert(h.TryUndo(restored, delegate { return true; }, out restored, out why), why);
            Equal(18, restored.MaxMinutes, "cap removeu estado errado");
            Assert(!h.CanUndo && h.RedoCount == 2, "cap ou ordem de pilhas errados");
            Equal(bytes, h.RetainedBytes, "redo não entra no orçamento");

            var sample = new FlowEditHistory(); sample.Record(a, b); long one = sample.RetainedBytes;
            var budget = new FlowEditHistory(40, one + 30);
            budget.Record(a, b); budget.Record(b, c);
            Equal(1, budget.UndoCount, "orçamento não removeu a entrada antiga");
            Assert(budget.RetainedBytes <= one + 30, "orçamento excedido");
            var enormous = HistoryCopy(c); enormous.Reactions[0].Images[0].Png = new string('x', (int)one);
            var check = budget.Prepare(c, enormous);
            Assert(!budget.Fits(check) && check.MatchesBefore(c) && !check.MatchesBefore(b), "a confirmação não corresponde à edição");
            Equal(1, budget.UndoCount, "só calcular o tamanho já removeu o histórico");
            Assert(!budget.Record(c, enormous, out why), "entrada gigante foi guardada");
            Assert(!budget.CanUndo && !budget.CanRedo && budget.RetainedBytes == 0 && why != null, "gigante deixou undo antigo perigoso");
            h.Clear(); Assert(!h.CanUndo && !h.CanRedo && h.RetainedBytes == 0, "Clear vazou pilhas");
        }

        private static void TestFlowHistoryReset()
        {
            var a = HistoryFullFixture(); var b = HistoryCopy(a); b.MaxMinutes++;
            var h = new FlowEditHistory(); h.Record(a, b);
            var renamed = HistoryCopy(b); renamed.Name = "Outro nome";
            string why; Assert(!h.Record(b, renamed, out why), "rename entrou no histórico antigo");
            Assert(!h.CanUndo && !h.CanRedo, "rename não limpou");
            h.Record(a, b);
            var external = HistoryCopy(b); external.MaxMinutes = 100;
            var edited = HistoryCopy(external); edited.MaxMinutes = 101;
            Assert(h.Record(external, edited), "edição após mudança externa não foi guardada");
            Equal(1, h.UndoCount, "histórico anterior à divergência não foi limpo");
            Flow restored;
            Assert(h.TryUndo(edited, delegate { return true; }, out restored, out why), why);
            Equal(100, restored.MaxMinutes, "undo atravessou edição externa");
        }

        private static void TestFlowHistoryReferencesOnly()
        {
            string folder = Path.Combine(Path.GetTempPath(), "mt-history-references-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string macroPath = Path.Combine(folder, "Inicio.json"), recordingPath = Path.Combine(folder, "fotografia.bin");
            File.WriteAllText(macroPath, "macro externo intocado"); File.WriteAllText(recordingPath, "rodada externa intacta");
            try
            {
                var a = HistoryFullFixture(); var b = HistoryCopy(a); b.Main = "Novo.json"; b.Recording = "";
                var h = new FlowEditHistory(); h.Record(a, b); Flow restored; string why;
                Assert(h.TryUndo(b, delegate { return true; }, out restored, out why), why);
                Equal("Inicio.json", restored.Main, "referência de macro perdida");
                Equal("20261007-120000", restored.Recording, "referência de rodada perdida");
                Assert(h.TryRedo(restored, delegate { return true; }, out restored, out why), why);
                Equal("macro externo intocado", File.ReadAllText(macroPath), "history alterou arquivo de macro");
                Equal("rodada externa intacta", File.ReadAllText(recordingPath), "history alterou gravação");
                Equal(2, Directory.GetFiles(folder).Length, "history criou arquivo de dados");
            }
            finally { File.Delete(macroPath); File.Delete(recordingPath); Directory.Delete(folder); }
        }
    }
}
