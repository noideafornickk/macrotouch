using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunFlowDiagnosticTests()
        {
            Run("Fluxos: trocar o principal só considera macros de reações alcançáveis", TestMainClashActiveScope);
            Run("3.5.12 diagnóstico: configuração não inventa reconhecimento e respeita escopo, exclusão e ancestral desligado", TestDiagnosticConfig);
            Run("3.5.12 diagnóstico: snapshots imutáveis, troca de trecho limpa a imagem antiga e rodada encerrada não atualiza", TestDiagnosticLifetime);
            Run("3.5.12 diagnóstico: captura derrubada limpa Found/Score e mantém parada fail-closed sem clique", TestDiagnosticCaptureBoundary);
            Run("3.5.12 diagnóstico: rearme é observado no motor, sem trocar a regra nem repetir ação", TestDiagnosticRearm);
            Run("3.5.12 diagnóstico: resposta em execução bloqueia prioridade inferior sem afirmar comparação", TestDiagnosticPriority);
            Run("3.5.12 diagnóstico: carta antiga aguarda sumir no trecho seguinte e não autoriza clique", TestDiagnosticTriggerClear);
            Run("3.5.12 diagnóstico: ensaio negado é explicado sem enviar a ação", TestDiagnosticDenied);
            Run("3.5.12 diagnóstico: pausa não finge leitura nova e segunda rodada não herda evidência", TestDiagnosticPauseAndNewRun);
        }

        private static FlowRunReaction DiagnosticReaction(int index, string id, Pixels needle, Point at, List<Step> response, IMacroInput input, string then)
        {
            var reaction = ReactionOn(index, id, needle, at, new Size(320, 240), response, input, then);
            reaction.Id = id;
            reaction.Number = index + 1;
            return reaction;
        }

        private static bool DiagnosticState(Player player, string reactionId, string state)
        {
            var snapshot = player.FlowDiagnostic;
            var row = snapshot == null ? null : snapshot.ForReaction(reactionId);
            return row != null && row.State == state;
        }

        private static void TestMainClashActiveScope()
        {
            string name = "Outro-" + Guid.NewGuid().ToString("N");
            try
            {
                var main = ClientMacro("Principal", 2);
                string file = System.IO.Path.GetFileName(SaveMacro(ClientMacro(name, 2, "outro.exe"), name));
                var entry = Reaction35("Entrada", "switch");
                var child = Reaction35("Filha", "continue");
                child.Act = "macro";
                child.Macro = file;
                entry.Next = new FlowNode { Kind = "macro", Macro = file, Reactions = { child } };
                var flow = new Flow { Reactions = { entry } };
                entry.Off = true;
                Assert(FlowsPage.MainClash(flow, main) == null, "uma ramificação desligada impediu a troca de principal");
                entry.Off = false;
                entry.Act = "clicks";
                Assert(FlowsPage.MainClash(flow, main) == null, "um gatilho sem clique fez o seletor verificar o ramo inacessível");
                entry.Act = "none";
                child.Off = true;
                StringContains(FlowsPage.MainClash(flow, main), "ramificação", "o macro incompatível de destino sumiu da checagem");
                entry.Next.Kind = "watch";
                entry.Next.Macro = "";
                Assert(FlowsPage.MainClash(flow, main) == null, "a resposta desligada ainda impediu a troca");
                child.Off = false;
                StringContains(FlowsPage.MainClash(flow, main), "Filha", "a resposta incompatível não voltou ao reativar a reação");
            }
            finally { DeleteMacros(name); }
        }

        private static void TestDiagnosticConfig()
        {
            var global = new Reaction { Name = "Geral", Act = "none", Everywhere = true, Then = "switch", Next = new FlowNode { Kind = "watch" } };
            var local = new Reaction { Name = "Local", Act = "none" };
            var branch = new Reaction { Name = "Entrada", Act = "none", Then = "switch", Next = new FlowNode { Kind = "watch" } };
            var child = new Reaction { Name = "Filha", Act = "none" };
            child.Images.Add(new ReactionImage()); // the child itself is complete; its parent is the boundary
            branch.Next.Reactions.Add(child);
            var flow = new Flow { Name = "configuração", Reactions = { global, local, branch } };
            string before = local.Signature();
            Assert(FlowDiagnostics.Describe(flow, local.Id, "").Contains("Falta uma imagem"), "sem imagem não informou a falta");
            Assert(!FlowDiagnostics.Describe(flow, local.Id, "").Contains("Vale"), "reação incompleta pareceu observável");
            Assert(FlowDiagnostics.Describe(flow, local.Id, branch.Next.Id).Contains("de outra caixa"), "reação local virou geral");   // 3.5.15 (I4): "caixa"
            Assert(FlowDiagnostics.Describe(flow, global.Id, global.Next.Id).Contains("ela mesma abriu"), "geral valeu na própria ramificação");
            branch.Next.SkipGlobals.Add(global.Id);
            int disabled;
            var scope = FlowScope.In(flow, branch.Next.Id, false, out disabled);
            Assert(disabled == 1 && scope.Count == 1 && scope[0] == child, "a etapa ignorou a suspensão da reação geral");
            Assert(!FlowScope.In(flow, global.Next.Id, false).Contains(global), "a reação geral entrou no próprio ramo");
            Assert(FlowDiagnostics.Describe(flow, null, branch.Next.Id).Contains("gatilho anterior está incompleto"),
                   "o diagnóstico descreveu uma espera que não pode ser alcançada");
            Assert(FlowDiagnostics.Describe(flow, global.Id, branch.Next.Id).Contains("desligada na caixa"), "exclusão no nó não foi respeitada");   // 3.5.15: the Também olha switch's word
            branch.Off = true;
            Assert(FlowDiagnostics.Describe(flow, null, branch.Next.Id).Contains("ramificação desativada"),
                "a etapa de entrada desligada foi anunciada como ativa");
            Assert(FlowDiagnostics.Describe(flow, child.Id, branch.Next.Id).Contains("ramificação desativada"), "filha de desligada pareceu alcançável");
            branch.Off = false;
            Assert(FlowDiagnostics.Describe(flow, child.Id, branch.Next.Id).Contains("gatilho anterior está incompleto"), "filha de pai sem imagem pareceu elegível");
            branch.Images.Add(new ReactionImage());
            branch.Act = "clicks";
            Assert(FlowDiagnostics.Describe(flow, child.Id, branch.Next.Id).Contains("gatilho anterior está incompleto"), "filha de pai sem clique pareceu elegível");
            branch.Act = "macro";
            branch.Macro = "";
            child.StallAfterMinutes = 1;
            Assert(!flow.ActiveGuardUsed, "uma recuperação atrás de uma resposta incompleta bloqueou a execução");
            branch.StallAfterMinutes = -1;
            branch.Act = "none";
            Assert(!flow.ActiveGuardUsed, "uma recuperação desativada armou sua filha");
            branch.StallAfterMinutes = 0;
            Assert(flow.ActiveGuardUsed, "a proteção não voltou ao reativar a entrada");
            branch.Act = "macro";
            child.StallAfterMinutes = 0;
            Assert(FlowDiagnostics.Describe(flow, child.Id, branch.Next.Id).Contains("gatilho anterior está incompleto"), "filha de pai sem macro pareceu elegível");
            Equal(0, flow.Line(true).NumberOf(branch), "entrada sem macro de resposta recebeu número");
            branch.Act = "none";
            Equal(1, flow.Line(true).NumberOf(branch), "completar a entrada não restaurou a etapa");
            Assert(FlowDiagnostics.Describe(flow, null, branch.Next.Id).Contains("Aguarda uma reação"),
                "o diagnóstico não reconheceu a espera após completar a entrada");
            Assert(FlowDiagnostics.Describe(flow, child.Id, branch.Next.Id).Contains("Vale nesta caixa"), "filha de pai completo continuou marcada como inalcançável");
            local.Off = true;
            Assert(FlowDiagnostics.Describe(flow, local.Id, "").Contains("desligada"), "Off não teve explicação");
            local.Off = false;
            local.Images.Add(new ReactionImage()); // no picture is decoded by Describe
            Assert(FlowDiagnostics.Describe(flow, local.Id, "").Contains("Somente uma execução"), "configuração alegou teste visual");
            local.Act = "clicks";
            Assert(FlowDiagnostics.Describe(flow, local.Id, "").Contains("não observa") && !FlowDiagnostics.Describe(flow, local.Id, "").Contains("Vale"), "ação sem cliques pareceu observável");
            local.Act = "none";
            local.Images.Clear();
            Equal(before, local.Signature(), "diagnóstico alterou a configuração");
            Assert(FlowDiagnostics.Describe(flow, local.Id, "inexistente").Contains("não existe"), "nó inválido virou principal");

            var ignored = Reaction35("Geral suspensa", "continue");
            ignored.Everywhere = true;
            ignored.Act = "macro";
            ignored.Macro = "ausente.json";
            var isolated = new Flow { Reactions = { ignored }, MainSkipGlobals = { ignored.Id } };
            int left;
            string why;
            var run = new FlowRun();
            Assert(MainForm.BuildRunTree(run, isolated, new Macro { Target = "emulator" }, true, Rectangle.Empty,
                null, null, new Size(640, 360), null, out left, out why) && run.Globals.Count == 0,
                "uma reação suspensa em todas as caixas bloqueou o início: " + why);
        }

        private static void TestDiagnosticLifetime()
        {
            var r = new FlowRunReaction { Index = 0, Number = 1, Id = "r", Name = "R" };
            var next = new FlowRunNode { Id = "n", Name = "Próximo", Watch = true };
            r.Next = next;
            var child = new FlowRunReaction { Index = 1, Id = "child", Name = "Filha" };
            next.Reactions.Add(child);
            var run = new FlowRun { MainName = "Início", Reactions = { r } };
            var session = new FlowDiagnosticSession(run);
            session.Stack(-2);
            session.Observe(new FlowLook { Seen = { new FlowSeen { Index = 0, Watched = true, WaitReason = "incompatible-image" } } });
            var incompatible = session.Snapshot.ForReaction("r");
            Assert(!incompatible.Measured && !incompatible.Found && incompatible.Detail.Contains("Não foi possível comparar"),
                   "uma imagem incompatível recebeu uma medida falsa");
            session.Observe(new FlowLook { Seen = { new FlowSeen { Index = 0, Watched = true, Armed = true, Found = true, Score = 92, WaitReason = "matched" } } });
            var pictureSnapshot = session.Snapshot;
            Assert(pictureSnapshot.ForReaction("r").Measured && pictureSnapshot.ForReaction("r").Found, "não copiou a leitura medida");
            session.Entered(next);
            var moved = session.Snapshot;
            Equal("pending", moved.CaptureState, "captura velha ficou válida no nó novo");
            Equal(DateTime.MinValue, moved.ObservedAtUtc, "nó novo herdou o instante da leitura");
            Equal("unobserved", moved.ForReaction("child").State, "filha herdou reconhecimento do principal");
            Assert(!moved.ForReaction("child").Measured, "filha sem comparação ganhou score");
            Equal("out-of-scope", moved.ForReaction("r").State, "principal foi observado no nó novo");
            Assert(pictureSnapshot.ForReaction("r").Found && pictureSnapshot.ForReaction("r").Score == 92, "snapshot já publicado foi editado");
            bool readOnly = false;
            try { ((IList<FlowReactionDiagnostic>)moved.Reactions).Clear(); } catch (NotSupportedException) { readOnly = true; }
            Assert(readOnly, "observador pôde modificar a coleção de estados");
            session.End("Parado");
            long stoppedSequence = session.Snapshot.Sequence;
            session.Observe(new FlowLook());
            session.Entered(null);
            session.Stack(-1);
            session.CaptureFailed(false);
            Equal(stoppedSequence, session.Snapshot.Sequence, "eventos tardios mudaram a sessão encerrada");
            Assert(!session.Snapshot.Active && session.Snapshot.Phase == "stopped", "sessão encerrada pareceu ativa");
            var other = new FlowDiagnosticSession(run);
            Assert(other.Snapshot.SessionId != pictureSnapshot.SessionId, "rodadas compartilharam identidade");
            Assert(!other.Snapshot.ForReaction("r").Measured, "rodada nova herdou score");
        }

        private static void TestDiagnosticCaptureBoundary()
        {
            var needle = Sticker(30, 20, 351201);
            var reaction = DiagnosticReaction(0, "captura", needle, new Point(100, 100), null, null, "continue");
            var run = new FlowRun { MainName = "Início", Reactions = { reaction } };
            var session = new FlowDiagnosticSession(run);
            session.Observe(new FlowLook { Seen = { new FlowSeen { Index = 0, Watched = true, Armed = true, Found = true, Score = 99, WaitReason = "matched" } } });
            session.CaptureFailed(false);
            var failed = session.Snapshot.ForReaction("captura");
            Equal("capture-unavailable", failed.State, "captura derrubada pareceu imagem ausente");
            Assert(!failed.Measured && !failed.Found && failed.Score == 0, "captura derrubada herdou aprovação anterior");
            session.CaptureFailed(true);
            Equal("missing-view", session.Snapshot.CaptureState, "View ausente não foi distinguida");
            var input = new Guard357Input();
            var view = new ScriptedView(Backdrop(320, 240, 351202)) { Refuse = true };
            var player = new Player { View = view };
            run.Main = Taps(1);
            run.MainInput = input;
            run.Guarded = true;
            run.CheckEveryMs = 20;
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 2500), "captura falhou mas o fluxo não parou");
                Equal(0, input.Taps.Count, "diagnóstico mudou fail-closed e permitiu clique");
                Assert(player.FlowDiagnostic != null && !player.FlowDiagnostic.Active, "fim do fluxo deixou diagnóstico ativo");
                Equal("failed", player.FlowDiagnostic.CaptureState, "motor não publicou falha da captura");
                Assert(!player.FlowDiagnostic.ForReaction("captura").Measured, "motor publicou comparação sem captura");
            }
            finally { player.StopAndWait(2500); }
        }

        private static void TestDiagnosticRearm()
        {
            var needle = Sticker(30, 20, 351211);
            var view = new ScriptedView(Backdrop(320, 240, 351212));
            view.Show("card", needle, new Point(100, 100));
            var input = new Guard357Input();
            var reaction = DiagnosticReaction(0, "carta", needle, new Point(100, 100), Taps(70), input, "continue");
            var player = new Player { View = view };
            var run = new FlowRun { Main = new List<Step>(), MainInput = input, CheckEveryMs = 20, Reactions = { reaction } };
            int old = Player.RearmMs;
            Player.RearmMs = 10000;
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return DiagnosticState(player, "carta", "rearm"); }, 2500), "motor não informou rearme depois do clique");
                var row = player.FlowDiagnostic.ForReaction("carta");
                Assert(row.Measured && row.Found, "rearme foi confundido com imagem ausente");
                Equal(1, input.Taps.Count, "rearme deixou repetir a ação");
            }
            finally { player.StopAndWait(2500); Player.RearmMs = old; }
        }

        private static void TestDiagnosticPriority()
        {
            var needle = Sticker(30, 20, 351221);
            var view = new ScriptedView(Backdrop(320, 240, 351222));
            view.Show("card", needle, new Point(100, 100));
            var input = new Guard357Input();
            var high = DiagnosticReaction(0, "primeira", needle, new Point(100, 100), Taps(70), input, "continue");
            high.ActDelayMs = 5000;
            var low = DiagnosticReaction(1, "segunda", needle, new Point(100, 100), Taps(80), input, "continue");
            var player = new Player { View = view };
            var run = new FlowRun { Main = new List<Step>(), MainInput = input, CheckEveryMs = 20, Reactions = { high, low } };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return DiagnosticState(player, "segunda", "priority"); }, 2500), "não explicou prioridade inferior");
                var snapshot = player.FlowDiagnostic;
                Assert(!snapshot.ForReaction("segunda").Measured, "reação não observada ganhou score");
                Equal("executing", snapshot.ForReaction("primeira").State, "reação em execução pareceu inferior a si própria");
                Equal(0, input.Taps.Count, "aviso de espera virou ação antes do atraso");
            }
            finally { player.StopAndWait(2500); }
        }

        private static void TestDiagnosticTriggerClear()
        {
            var needle = Sticker(30, 20, 351231);
            var view = new ScriptedView(Backdrop(320, 240, 351232));
            view.Show("card", needle, new Point(100, 100));
            var input = new Guard357Input();
            var next = new FlowRunNode { Id = "próximo", Name = "Próximo", Watch = true };
            var entry = DiagnosticReaction(0, "entrada", needle, new Point(100, 100), null, null, "switch");
            var child = DiagnosticReaction(1, "nova-carta", needle, new Point(100, 100), Taps(80), input, "stop");
            entry.Next = next;
            next.Reactions.Add(child);
            var player = new Player { View = view };
            var run = new FlowRun { Main = new List<Step>(), MainInput = input, CheckEveryMs = 20, Guarded = true, Reactions = { entry } };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return DiagnosticState(player, "nova-carta", "trigger-clear"); }, 2500), "carta antiga não teve explicação no próximo trecho");
                Equal("próximo", player.FlowDiagnostic.NodeId, "evidência foi atribuída a outro trecho");
                Equal(0, input.Taps.Count, "diagnóstico permitiu clique na carta antiga");
            }
            finally { player.StopAndWait(2500); }
        }

        private static void TestDiagnosticDenied()
        {
            var needle = Sticker(30, 20, 351241);
            var view = new ScriptedView(Backdrop(320, 240, 351242));
            view.Show("card", needle, new Point(100, 100));
            var input = new Guard357Input();
            var reaction = DiagnosticReaction(0, "negada", needle, new Point(100, 100), Taps(70), input, "continue");
            var rehearsal = new ScriptedRehearsal { Answer = delegate { return FlowAnswer.Deny; } };
            var player = new Player { View = view };
            var run = new FlowRun { Main = new List<Step>(), MainInput = input, CheckEveryMs = 20, Rehearsal = rehearsal, Reactions = { reaction } };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return DiagnosticState(player, "negada", "denied"); }, 2500), "negação no ensaio não foi observada");
                Assert(!player.FlowDiagnostic.ForReaction("negada").Measured, "reação negada ganhou score do quadro antigo");
                Equal(0, input.Taps.Count, "reação negada clicou");
            }
            finally { player.StopAndWait(2500); }
        }

        private static void TestDiagnosticPauseAndNewRun()
        {
            var needle = Sticker(30, 20, 351251);
            var view = new ScriptedView(Backdrop(320, 240, 351252));
            var reaction = DiagnosticReaction(0, "espera", needle, new Point(100, 100), null, null, "continue");
            var player = new Player { View = view };
            var run = new FlowRun { Main = new List<Step>(), CheckEveryMs = 20, Reactions = { reaction } };
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return DiagnosticState(player, "espera", "not-found"); }, 2500), "não publicou comparação real");
                long oldSession = player.FlowDiagnostic.SessionId;
                player.RequestPause();
                Assert(WaitUntil(delegate { return player.FlowDiagnostic.Phase == "paused"; }, 2500), "pausa ficou fingindo execução");
                int grabs = view.Grabs;
                DateTime observed = player.FlowDiagnostic.ObservedAtUtc;
                Thread.Sleep(90);
                Equal(grabs, view.Grabs, "capturou durante pausa solicitada");
                Equal(observed, player.FlowDiagnostic.ObservedAtUtc, "pausa inventou leitura nova");
                player.StopAndWait(2500);
                player.GoByKey = true;
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(player.FlowDiagnostic.SessionId != oldSession, "segunda rodada manteve identidade anterior");
                Equal("pending", player.FlowDiagnostic.CaptureState, "segunda rodada herdou captura");
                Assert(!player.FlowDiagnostic.ForReaction("espera").Measured, "segunda rodada herdou comparação");
            }
            finally { player.StopAndWait(2500); }
        }
    }
}
