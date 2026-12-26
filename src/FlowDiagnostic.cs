using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;

namespace MacroTouch
{
    // Idle explanation from configuration alone. Does not load a macro,
    // decode/capture a picture, send input or change an ensaio's checked mark.
    internal static class FlowDiagnostics
    {
        internal static string Describe(Flow flow, string reactionId, string nodeId)
        {
            if (flow == null) return "Nenhum fluxo selecionado.";
            var reaction = flow.FindReaction(reactionId);
            nodeId = nodeId ?? "";
            var node = flow.FindNode(nodeId);
            if (nodeId.Length > 0 && node == null) return "A caixa selecionada não existe neste fluxo. Nenhuma imagem foi avaliada.";
            if (reaction == null)
            {
                if (!string.IsNullOrEmpty(reactionId)) return "Esta reação já não existe no fluxo. Selecione outra no mapa.";
                string blocked = FlowScope.BlockedPath(flow, nodeId);
                if (blocked != null) return blocked;
                string runs = node != null && node.IsWatch ? "Aguarda uma reação sem executar comandos." :
                    (node == null ? flow.MainOnce : node.Once)
                    ? "Executa uma vez. As reações podem agir durante o macro e continuam ativas depois."
                    : "Repete o macro enquanto observa as reações desta etapa.";
                return runs + " Nenhuma imagem foi avaliada neste diagnóstico.";
            }
            string owner = flow.NodeOf(reaction.Id);
            if (reaction.Off) return "Esta reação está desligada. Não será observada enquanto permanecer assim.";
            if (reaction.StallAfterMinutes < 0) return "Esta recuperação está desativada; suas imagens não podem disparar a reação.";
            string scope;
            if (reaction.Everywhere)
            {
                if (FlowScope.InRecovery(flow, nodeId)) return "As reações gerais ficam suspensas durante a recuperação.";
                var skip = node == null ? flow.MainSkipGlobals : node.SkipGlobals;
                if (skip != null && skip.Contains(reaction.Id)) return "Esta reação do fluxo todo foi desligada na caixa selecionada (Também olha).";
                bool ownBranch = reaction.Next != null && (reaction.Next.Id == nodeId || flow.NodesBefore(nodeId).Contains(reaction.Next.Id));
                if (ownBranch) return "Esta reação geral não é observada dentro da ramificação que ela mesma abriu.";
                scope = "Vale na caixa selecionada, como reação do fluxo todo, antes das reações dela.";
            }
            else
            {
                if ((owner ?? "") != nodeId) return "Esta reação é de outra caixa; não é olhada na caixa selecionada.";
                scope = "Vale nesta caixa, na ordem do mapa (a de cima é olhada primeiro).";
            }
            string pathProblem = FlowScope.BlockedPath(flow, nodeId);
            if (pathProblem != null) return pathProblem;
            if (!reaction.HasImage) return "Falta uma imagem para reconhecer esta reação. O motor não a observa enquanto a configuração estiver incompleta.";
            if (!reaction.IsReady) return "A ação está incompleta. O motor não observa esta reação até terminar a configuração.";
            if (reaction.Then == "switch" && (reaction.Next == null || (!reaction.Next.IsWatch && string.IsNullOrEmpty(reaction.Next.Macro))))
                return "Falta escolher o destino da reação. O fluxo não poderá iniciar com esta etapa incompleta.";
            if (reaction.StallAfterMinutes > 0)
            {
                string problem = Flow.RecoveryBranchProblem(reaction);
                if (problem != null) return problem;
                scope += " A recuperação exige " + reaction.StallAfterMinutes + " min ativos sem progresso e a imagem ensinada reconhecida.";
            }
            else if (FlowScope.InRecovery(flow, nodeId))
            {
                string problem = Flow.RecoveryRule(reaction);
                if (problem != null) return problem;
            }
            return scope + " Somente uma execução ou ensaio real pode informar o reconhecimento da imagem; esta explicação não testa cliques nem tempos.";
        }
    }

    // Observation, not an authorization to click. These values are copied
    // from the worker's last look; no picture/input/state of the run is held.
    public sealed class FlowReactionDiagnostic
    {
        public readonly string Id, Name, State, Detail;
        public readonly int Priority, Score;
        public readonly bool Everywhere, Measured, Found;

        internal FlowReactionDiagnostic(FlowRunReaction reaction, string state, string detail, bool measured, bool found, int score)
        {
            Id = reaction.Id ?? "";
            Name = reaction.Name ?? "";
            Priority = reaction.Number;
            Everywhere = reaction.Everywhere;
            State = state;
            Detail = detail;
            Measured = measured;
            Found = measured && found;
            Score = measured ? score : 0;
        }
    }

    // Immutable, atomically replaced. A UI may poll at its usual timer pace:
    // no notification is posted for each captured frame. A stopped session
    // remains only as historical evidence, never as current recognition.
    public sealed class FlowDiagnosticSnapshot
    {
        public readonly long SessionId, Sequence;
        public readonly bool Active, Searching;
        public readonly DateTime UpdatedAtUtc, ObservedAtUtc;
        public readonly string Phase, CaptureState, NodeId, NodeName, ReactionId, Title, Detail;
        public readonly ReadOnlyCollection<FlowReactionDiagnostic> Reactions;

        internal FlowDiagnosticSnapshot(long sessionId, long sequence, bool active, bool searching,
            DateTime observedAt, string phase, string capture, string nodeId, string nodeName,
            string reactionId, string title, string detail, IList<FlowReactionDiagnostic> rows)
        {
            SessionId = sessionId;
            Sequence = sequence;
            Active = active;
            Searching = searching;
            UpdatedAtUtc = DateTime.UtcNow;
            ObservedAtUtc = observedAt;
            Phase = phase;
            CaptureState = capture;
            NodeId = nodeId;
            NodeName = nodeName;
            ReactionId = reactionId;
            Title = title;
            Detail = detail;
            Reactions = new List<FlowReactionDiagnostic>(rows).AsReadOnly();
        }

        public FlowReactionDiagnostic ForReaction(string id)
        {
            foreach (var row in Reactions) if (row.Id == (id ?? "")) return row;
            return null;
        }
    }

    // All mutations stay on the playback worker; the lock additionally makes
    // a snapshot safe if a test or a future observer reads while it updates.
    // It is deliberately separate from FlowMemory and never writes to it.
    internal sealed class FlowDiagnosticSession
    {
        private static long _nextSession;
        private readonly object _gate = new object();
        private readonly long _id = Interlocked.Increment(ref _nextSession);
        private readonly FlowRun _run;
        private readonly List<FlowRunReaction> _all;
        private volatile FlowDiagnosticSnapshot _snapshot;
        private long _sequence;
        private bool _active = true, _searching;
        private string _phase = "countdown", _capture = "pending", _title = "Aguardando o início", _detail = "Ainda não houve leitura da tela.";
        private string _reactionId = "", _nodeId = "", _nodeName;
        private DateTime _observedAt;
        private FlowRunNode _node;
        private List<FlowReactionDiagnostic> _rows;

        internal FlowDiagnosticSession(FlowRun run)
        {
            if (run == null) throw new ArgumentNullException("run");
            _run = run;
            _all = run.AllReactions();
            _nodeName = run.MainName ?? "";
            _rows = Rows(null, "unobserved");
            Publish();
        }

        internal FlowDiagnosticSnapshot Snapshot { get { return _snapshot; } }

        private void Publish()
        {
            _snapshot = new FlowDiagnosticSnapshot(_id, ++_sequence, _active, _searching,
                _observedAt, _phase, _capture, _nodeId, _nodeName, _reactionId, _title, _detail, _rows);
        }

        private List<FlowReactionDiagnostic> Rows(FlowLook look, string unavailable)
        {
            var result = new List<FlowReactionDiagnostic>();
            var watched = Player.WatchedIn(_run, _node);
            var skip = _node == null ? _run.MainSkipGlobals : _node.SkipGlobals;
            foreach (var reaction in _all)
            {
                string state, detail;
                bool measured = false, found = false;
                int score = 0;
                if (!watched.Contains(reaction))
                {
                    state = reaction.Everywhere && skip != null && skip.Contains(reaction.Id ?? "") ? "excluded" : "out-of-scope";
                    detail = state == "excluded" ? "Desligada nesta caixa (Também olha)." :
                        reaction.Everywhere ? "Não observada dentro da ramificação que ela mesma abriu." : "É de outra caixa do fluxo.";
                }
                else
                {
                    FlowSeen seen = null;
                    if (look != null) foreach (var candidate in look.Seen) if (candidate.Index == reaction.Index) { seen = candidate; break; }
                    state = seen == null ? unavailable : seen.WaitReason;
                    if (string.IsNullOrEmpty(state)) state = seen != null && seen.Watched ? (seen.Found ? (seen.Armed ? "matched" : "rearm") : "not-found") : "unobserved";
                    measured = seen != null && seen.Watched && state != "no-image" && state != "incompatible-image";
                    found = measured && seen.Found;
                    score = measured ? seen.Score : 0;
                    detail = Words(state);
                    if (measured && seen.Partial) detail += " Alguns recortes não puderam ser comparados.";
                }
                result.Add(new FlowReactionDiagnostic(reaction, state, detail, measured, found, score));
            }
            return result;
        }

        internal static string Words(string state)
        {
            switch (state)
            {
                case "incompatible-image": return "Não foi possível comparar a imagem nesta janela. Confira a proporção da tela ou capture o recorte novamente.";
                case "not-found": return "Nenhuma imagem atingiu o reconhecimento configurado na última leitura.";
                case "matched": return "Imagem reconhecida na última leitura; isso, sozinho, não confirma execução da ação.";
                case "rearm": return "Aguardando a imagem sumir ou o intervalo para reagir novamente.";
                case "trigger-clear": return "Esperando sumir a imagem que trouxe o fluxo para esta caixa.";
                case "recovery-stability": return "Aguardando confirmação da imagem em leituras consecutivas da recuperação.";
                case "recovery-time": return "Imagem reconhecida, mas o prazo sem progresso desta recuperação ainda não venceu.";
                case "priority": return "A reação em execução tem prioridade; esta espera abaixo dela.";
                case "executing": return "A ação desta reação está em execução; ela não dispara novamente sobre si mesma.";
                case "denied": return "Desativada neste ensaio pela resposta do usuário.";
                case "disabled": return "Desativada pela configuração de execução.";
                case "recovery-global": return "Reações gerais aguardam enquanto a recuperação está ativa.";
                case "no-image": return "Sem imagem legível para comparar nesta execução.";
                case "capture-unavailable": return "Não avaliada: a captura da tela está indisponível.";
                default: return "Ainda não avaliada nesta caixa.";
            }
        }

        internal void Entered(FlowRunNode node)
        {
            lock (_gate)
            {
                if (!_active) return;
                _node = node;
                _nodeId = node == null ? "" : node.Id ?? "";
                _nodeName = node == null ? _run.MainName ?? "" : node.Name ?? "";
                // A picture of the preceding node is not evidence for this one.
                _capture = "pending";
                _observedAt = DateTime.MinValue;
                _searching = false;
                _rows = Rows(null, "unobserved");
                _detail = "Ainda não houve leitura da tela nesta caixa.";
                Publish();
            }
        }

        internal void Stack(int top)
        {
            lock (_gate)
            {
                if (!_active) return;
                _searching = false;
                _reactionId = "";
                FlowRunReaction current = null;
                foreach (var reaction in _all) if (reaction.Index == top && top >= 0) { current = reaction; break; }
                if (current != null)
                {
                    _phase = "reaction";
                    _reactionId = current.Id ?? "";
                    _title = "Executando a reação " + current.Name;
                }
                else if (top == -2) { _phase = "waiting"; _title = "Esperando uma reação"; }
                else { _phase = "running"; _title = "Rodando " + _nodeName; }
                Publish();
            }
        }

        internal void Observe(FlowLook look)
        {
            if (look == null) return;
            lock (_gate)
            {
                if (!_active) return;
                _capture = "ok";
                _observedAt = DateTime.UtcNow;
                _rows = Rows(look, "unobserved");
                _detail = "Estados abaixo vêm da última leitura concluída; não são uma autorização para clicar.";
                Publish();
            }
        }

        internal void CaptureFailed(bool missingView)
        {
            lock (_gate)
            {
                if (!_active) return;
                _capture = missingView ? "missing-view" : "failed";
                _observedAt = DateTime.UtcNow;
                // Do not retain a previous Found/Score as evidence for this look.
                _rows = Rows(null, "capture-unavailable");
                _detail = missingView ? "Sem fonte de imagem para conferir as reações." : "A última tentativa de captura falhou; as reações não foram avaliadas.";
                Publish();
            }
        }

        internal void Pause(string reason)
        {
            lock (_gate)
            {
                if (!_active) return;
                _phase = "paused";
                _title = "Fluxo pausado";
                _detail = string.IsNullOrEmpty(reason) ? "Pausa solicitada; não há nova leitura enquanto o fluxo aguarda." : reason;
                Publish();
            }
        }

        internal void Delay(string text)
        {
            lock (_gate)
            {
                if (!_active) return;
                _phase = "delay";
                _title = text ?? "Aguardando antes de agir";
                Publish();
            }
        }

        internal void Search(bool searching)
        {
            lock (_gate)
            {
                if (!_active || _searching == searching) return;
                _searching = searching;
                Publish();
            }
        }

        internal void End(string reason)
        {
            lock (_gate)
            {
                if (!_active) return;
                _active = false;
                _searching = false;
                _phase = "stopped";
                _title = reason ?? "Fluxo encerrado";
                _detail = "Execução encerrada. Os estados das reações são apenas a última observação desta rodada.";
                Publish();
            }
        }
    }
}
