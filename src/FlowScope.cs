using System;
using System.Collections.Generic;

namespace MacroTouch
{
    // Configured candidates, in the same order as Player.WatchedIn. A pending
    // reaction is listed so an editor can explain it, never counted as ready.
    internal static class FlowScope
    {
        internal static bool Ready(Reaction reaction)
        {
            return reaction != null && !reaction.Off && reaction.StallAfterMinutes >= 0 && reaction.IsReady &&
                (reaction.Then != "switch" || (reaction.Next != null && reaction.Next.IsReady));
        }

        internal static bool Enabled(Flow flow, Reaction r)
        {
            return r != null && !r.Off && r.StallAfterMinutes >= 0 &&
                (!r.Everywhere || flow.MainSkipGlobals == null || !flow.MainSkipGlobals.Contains(r.Id) ||
                 PathToGlobal(flow, r, null) != null);
        }

        // Keep drafts in the editor, but do not describe their descendants
        // as executable. The run skips the entire subtree at such an entry.
        internal static string BlockedPath(Flow flow, string nodeId)
        {
            for (int depth = 0; !string.IsNullOrEmpty(nodeId) && depth <= Flow.MaxDepth; depth++)
            {
                var entry = flow.ReactionInto(nodeId);
                if (entry == null || entry.Then != "switch") return "Nada no fluxo leva a esta etapa.";
                if (entry.Off || entry.StallAfterMinutes < 0) return "A reação que leva a esta etapa está desligada. O fluxo não chega até aqui.";
                if (!entry.IsReady) return "A reação que leva a esta etapa está incompleta. O fluxo não chega até aqui.";
                if (entry.Next == null || !entry.Next.IsReady) return "Falta escolher o macro desta etapa. O fluxo não começa sem ele.";
                if (entry.Everywhere && flow.MainSkipGlobals != null && flow.MainSkipGlobals.Contains(entry.Id) &&
                    PathToGlobal(flow, entry, null) == null)
                    return "A reação que leva a esta etapa está desligada em todas as etapas onde poderia agir.";
                nodeId = flow.NodeOf(entry.Id);
            }
            return null;
        }

        // 3.6: why the flow never gets to a place, its own macro apart (null:
        // it does).
        internal static string Unreached(Flow flow, string nodeId)
        {
            string at = nodeId ?? "";
            for (int depth = 0; flow != null && at.Length > 0 && depth <= Flow.MaxDepth; depth++)
            {
                var via = flow.ReactionInto(at);
                if (via == null) break;
                string name = flow.DisplayNameOf(via);
                if (FlowWords.IsOff(via)) return "O fluxo não chega aqui: " + name + " está desligada.";
                if (!via.IsReady) return "O fluxo não chega aqui: " + name + " está incompleta.";
                if (at != nodeId && (via.Next == null || !via.Next.IsReady)) return "O fluxo não chega aqui: falta o macro da etapa de antes.";
                if (via.Everywhere && PathToGlobal(flow, via, null) == null) return "O fluxo não chega aqui: nenhuma etapa olha " + name + ".";
                at = flow.NodeOf(via.Id) ?? "";
            }
            return null;
        }

        // The owner of a global reaction is always the root, but its first
        // usable context may be elsewhere. Search by number of transitions.
        internal static List<string> PathToGlobal(Flow flow, Reaction wanted, Func<Reaction, bool> canEnter)
        {
            var todo = new Queue<string>();
            var paths = new Dictionary<string, List<string>>();
            todo.Enqueue("");
            paths.Add("", new List<string>());
            while (todo.Count > 0)
            {
                string node = todo.Dequeue();
                var choices = In(flow, node, false);
                if (choices.Contains(wanted)) return paths[node];
                foreach (var r in choices)
                {
                    if (r.Then != "switch" || !Ready(r) || r.StallAfterMinutes > 0 ||
                        paths.ContainsKey(r.Next.Id) || (canEnter != null && !canEnter(r))) continue;
                    paths.Add(r.Next.Id, new List<string>(paths[node]) { r.Id });
                    todo.Enqueue(r.Next.Id);
                }
            }
            return null;
        }

        internal static bool InRecovery(Flow flow, string nodeId)
        {
            for (int depth = 0; flow != null && !string.IsNullOrEmpty(nodeId) && depth <= Flow.MaxDepth; depth++)
            {
                var into = flow.ReactionInto(nodeId);
                if (into == null) break;
                if (into.StallAfterMinutes > 0) return true;
                nodeId = flow.NodeOf(into.Id);
            }
            return false;
        }

        internal static List<Reaction> In(Flow flow, string nodeId, bool recovery)
        {
            int disabled;
            return In(flow, nodeId, recovery, out disabled);
        }

        internal static List<Reaction> In(Flow flow, string nodeId, bool recovery, out int disabled)
        {
            disabled = 0;
            var result = new List<Reaction>();
            if (flow == null) return result;
            nodeId = nodeId ?? "";
            var node = flow.FindNode(nodeId);
            if (node == null && nodeId.Length != 0) return result;
            var skip = node == null ? flow.MainSkipGlobals : node.SkipGlobals;
            foreach (var r in flow.Reactions)
            {
                if (!r.Everywhere || Flow.InBranchOf(r, nodeId)) continue;
                if (recovery || r.Off || r.StallAfterMinutes < 0 || (skip != null && skip.Contains(r.Id))) disabled++;
                else result.Add(r);
            }
            foreach (var r in node == null ? flow.Reactions : node.Reactions)
            {
                if (r.Everywhere) continue;
                if (r.Off || r.StallAfterMinutes < 0) disabled++;
                else result.Add(r);
            }
            return result;
        }

        internal static bool Leaves(Reaction r)
        {
            return r.Then == "switch" || r.Then == "back" || r.Then == "stop";
        }

        internal static string Summary(Flow flow, string nodeId, bool names)
        {
            string blocked = flow == null ? null : BlockedPath(flow, nodeId);
            if (blocked != null) return blocked;
            int disabled, pending = 0;
            bool recovery = InRecovery(flow, nodeId);
            var candidates = In(flow, nodeId, recovery, out disabled);
            var local = new List<string>();
            var general = new List<string>();
            var rescue = new List<string>();
            var exits = new List<string>();
            foreach (var r in candidates)
            {
                if (!Ready(r)) { pending++; continue; }
                string name = flow.DisplayNameOf(r);
                if (r.StallAfterMinutes > 0) rescue.Add(name + " (" + r.StallAfterMinutes + " min sem progresso)");
                else if (r.Everywhere) general.Add(name);
                else local.Add(name);
                if (Leaves(r)) exits.Add(name);
            }
            var parts = new List<string>();
            if (general.Count > 0) parts.Add(names ? "Em qualquer etapa · " + string.Join(", ", general) : general.Count + (general.Count == 1 ? " geral" : " gerais"));
            if (local.Count > 0) parts.Add(names ? "Desta etapa · " + string.Join(", ", local) : local.Count + (local.Count == 1 ? " local" : " locais"));
            if (rescue.Count > 0) parts.Add(names ? "Recuperação · " + string.Join(", ", rescue) : "Recuperação · " + rescue.Count);
            if (pending > 0) parts.Add(pending + (pending == 1 ? " incompleta" : " incompletas"));
            if (disabled > 0) parts.Add(disabled + (disabled == 1 ? " inativa" : " inativas"));
            if (recovery) parts.Add("Reações gerais suspensas durante a recuperação.");
            if (names) parts.Add(exits.Count > 0 ? "Saída desta etapa · " + string.Join(", ", exits) : "Nenhuma reação pronta leva a outra etapa ou para o fluxo.");
            return string.Join(names ? "\r\n" : " · ", parts);
        }
    }
}
