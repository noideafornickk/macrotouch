using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace MacroTouch
{
    // A flow: a main macro that repeats, and reactions to what shows up on
    // the screen while it runs ("quando aparecer isto, faça aquilo"). The
    // macros are the library's own files, referenced by name, never copied:
    // fixing a macro fixes every flow that uses it.
    public class Flow
    {
        public const int MaxReactions = 12;       // looked for at once: the main's, or a node's with the globals
        public const int MaxImagesPerReaction = 4;
        public const int MaxClicks = 20;
        public const int MaxFlowFileBytes = 24 * 1024 * 1024;
        // 3.5: a ceiling only a damaged or hand-made file reaches.
        public const int MaxDepth = 20, MaxNodes = 60, MaxAllReactions = 200;
        // A flow with branches keeps the main's reactions under this key: a
        // 3.4, which requires "Reactions", says "fluxo ilegível" instead of
        // running it as a plain flow (it would drop the branches silently).
        internal const string BranchedKey = "MainReactions";
        // 3.5.3: a flow with a wait (WaitsUsed) keeps them under this key
        // instead: a 3.5.0 to 3.5.2 reads neither and says the file is not a
        // flow, instead of running it with no wait.
        internal const string WaitedKey = "MainReactions2";
        // 3.5.5: a flow with a macro that runs once (OnceUsed) under this one:
        // up to 3.5.4 none reads it, instead of repeating that macro.
        internal const string OnceKey = "MainReactions3";
        // A flow whose behaviour depends on the progress/recovery guard must
        // be refused by 3.5.6 and earlier, not run with that guard omitted.
        internal const string GuardedKey = "MainReactions4";
        // 3.5.9: a flow where a box does not look for a reaction of the whole
        // flow ("não olhar neste passo"): 3.5.8 and earlier would look for it
        // there, so they must refuse the file instead.
        internal const string SkippedKey = "MainReactions5";
        // 3.5.3: the longest wait (a macro arrived at, a reaction before it acts).
        public const int MaxWaitMs = 60000;

        public string Name { get; set; }
        public string Main { get; set; }          // the main macro's file name in Macros ("Enel-Portal.json")
        public string LoopMode { get; set; }      // "infinite" | "time"
        public int MaxMinutes { get; set; }
        public List<Reaction> Reactions { get; set; }
        public string LastRehearsal { get; set; } // when the last rehearsal ended, for the page ("24/09 14:32")
        // 3.3: its recorded round (a folder of Gravações, by name; "" none).
        // The reactions keep their own pictures: without it they still run.
        public string Recording { get; set; }
        // 3.5.3: the main's "espera ao chegar": when a reaction brings the flow
        // back to it (volta, recomeça), before its first step. Not at the
        // flow's start (the countdown of Ao rodar is that) nor between its
        // own cycles.
        public int MainArriveMs { get; set; }
        // 3.5.5: the main runs once and then only waits for its reactions
        // ("1×"; false: it repeats until a reaction takes the flow away).
        public bool MainOnce { get; set; }
        // A flow can recover at most this many times in one run (0 in an old
        // file means the conservative default). A timed reaction is opt-in.
        public int MaxRecoveries { get; set; }
        // 3.5.9: the reactions of the whole flow the main does not look for
        // (their ids; "não olhar neste passo" on the main's card).
        public List<string> MainSkipGlobals { get; set; }

        // Advisory scene of this occurrence, independent of the shared macro.
        public VisualReference MainReference { get; set; }

        public Flow()
        {
            Name = "";
            Main = "";
            LoopMode = "infinite";
            MaxMinutes = 60;
            Reactions = new List<Reaction>();
            LastRehearsal = "";
            Recording = "";
            MaxRecoveries = 2;
            MainSkipGlobals = new List<string>();
        }

        [ScriptIgnore]
        public string ValidationWarning { get; private set; }

        // Kept separate: ValidationWarning rejects unsafe execution/import.
        // An unavailable advisory picture must not change ordinary actions.
        [ScriptIgnore]
        public string VisualReferenceWarning { get; private set; }

        private void Warn(string w) { if (string.IsNullOrEmpty(ValidationWarning)) ValidationWarning = w; }

        // Every field inside its range; a received or hand-edited file cannot
        // put the app in a state its screens cannot show.
        public Flow Sanitized()
        {
            VisualReferenceWarning = null;
            WarnReference(MainReference);
            Name = Clean(Name, 120);
            Main = CleanFileName(Main);
            if (LoopMode != "time") LoopMode = "infinite";
            if (MaxMinutes < 1) MaxMinutes = 60;
            if (MaxMinutes > 525600) MaxMinutes = 525600;
            if (Reactions == null) Reactions = new List<Reaction>();
            var clean = new List<Reaction>();
            var ids = new HashSet<string>();
            foreach (var r in Reactions)
            {
                if (r == null) continue;
                if (clean.Count >= MaxReactions) { Warn("reações além de " + MaxReactions + " removidas"); break; }
                string warn;
                r.Sanitize(out warn);
                if (warn != null) Warn(warn);
                WarnReference(r.VisualReference);
                while (string.IsNullOrEmpty(r.Id) || ids.Contains(r.Id)) r.Id = Reaction.NewId();
                ids.Add(r.Id);
                clean.Add(r);
            }
            Reactions = clean;
            // 3.5: the nodes' reactions, each field in its range like the
            // main's (ids unique in the whole tree). Their structure is not
            // repaired here: Damage() says what is wrong, and a flow with it
            // is refused.
            foreach (var r in clean) SanitizeBranch(r, ids, 0);
            // 3.5.9: what a box leaves out of the whole flow: globals there are, once each.
            var globals = new HashSet<string>();
            foreach (var r in clean) if (r.Everywhere) globals.Add(r.Id);
            MainSkipGlobals = CleanSkips(MainSkipGlobals, globals);
            foreach (var n in AllNodes()) n.SkipGlobals = CleanSkips(n.SkipGlobals, globals);
            LastRehearsal = Clean(LastRehearsal, 40);
            // Only a name of that folder: never a path.
            if (!RoundRecordings.IsValidId(Recording)) Recording = "";
            MainArriveMs = ClampWait(MainArriveMs);
            return this;
        }

        private void WarnReference(VisualReference reference)
        {
            if (reference != null && VisualReferenceWarning == null)
                VisualReferenceWarning = reference.InvalidReason();
        }

        private static List<string> CleanSkips(List<string> list, HashSet<string> globals)
        {
            var clean = new List<string>();
            if (list == null) return clean;
            foreach (var id in list)
                if (!string.IsNullOrEmpty(id) && globals.Contains(id) && !clean.Contains(id)) clean.Add(id);
            return clean;
        }

        // 3.5.9: the box `nodeId` is the one the global `g` passes to, or one
        // after it: the run does not look for `g` there (PlayerFlow.InBranchOf).
        public static bool InBranchOf(Reaction g, string nodeId)
        {
            if (g == null || g.Then != "switch" || g.Next == null || string.IsNullOrEmpty(nodeId)) return false;
            return BranchHas(g.Next, nodeId, 0);
        }

        private static bool BranchHas(FlowNode node, string nodeId, int depth)
        {
            if (node == null || depth > MaxDepth) return false;
            if (node.Id == nodeId) return true;
            if (node.Reactions != null)
                foreach (var x in node.Reactions)
                    if (x != null && x.Then == "switch" && x.Next != null && BranchHas(x.Next, nodeId, depth + 1)) return true;
            return false;
        }

        private void SanitizeBranch(Reaction r, HashSet<string> ids, int depth)
        {
            var node = r.Next;
            if (node == null || depth > MaxDepth) return;
            WarnReference(node.VisualReference);
            node.Id = Clean(node.Id, 40);
            node.Macro = CleanFileName(node.Macro);
            node.ArriveMs = node.IsWatch ? 0 : ClampWait(node.ArriveMs);
            if (node.IsWatch) node.Once = false;   // 3.5.5: nothing plays there
            if (node.Reactions == null) node.Reactions = new List<Reaction>();
            node.Reactions.RemoveAll(x => x == null);
            foreach (var x in node.Reactions)
            {
                string warn;
                x.Sanitize(out warn);
                if (warn != null) Warn(warn);
                WarnReference(x.VisualReference);
                while (string.IsNullOrEmpty(x.Id) || ids.Contains(x.Id)) x.Id = Reaction.NewId();
                ids.Add(x.Id);
                SanitizeBranch(x, ids, depth + 1);
            }
        }

        // ---- 3.5: the tree (the main and the nodes the reactions pass to) ----

        // 3.5.16: a reaction as the screens name it: its name, or (an old file
        // with an empty one) "Reação sem nome N", N its place in the whole
        // flow, so that two of them never read alike. One of another reading
        // of this flow (the file loaded again) is found by its id.
        public string DisplayNameOf(Reaction r)
        {
            if (r == null) return "Reação";
            if (!string.IsNullOrEmpty(r.Name)) return r.Name;
            var all = AllReactions();
            int i = all.IndexOf(r);
            if (i < 0 && !string.IsNullOrEmpty(r.Id)) i = all.FindIndex(x => x.Id == r.Id);
            return i < 0 ? "Reação sem nome" : "Reação sem nome " + (i + 1);
        }

        // Every reaction in the page's order: the main's, each followed by the
        // reactions of the node it passes to.
        public List<Reaction> AllReactions()
        {
            var all = new List<Reaction>();
            if (Reactions != null) foreach (var r in Reactions) AddBranch(r, all, 0);
            return all;
        }

        private static void AddBranch(Reaction r, List<Reaction> all, int depth)
        {
            if (r == null) return;
            all.Add(r);
            if (r.Next == null || r.Next.Reactions == null || depth > MaxDepth) return;
            foreach (var x in r.Next.Reactions) AddBranch(x, all, depth + 1);
        }

        // Every node, in the page's order.
        public List<FlowNode> AllNodes()
        {
            var nodes = new List<FlowNode>();
            foreach (var r in AllReactions()) if (r.Next != null) nodes.Add(r.Next);
            return nodes;
        }

        // The reactions of a node ("" the main).
        public List<Reaction> ReactionsOf(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId)) return Reactions;
            var node = FindNode(nodeId);
            return node == null ? null : node.Reactions;
        }

        public FlowNode FindNode(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId)) return null;
            foreach (var n in AllNodes()) if (n.Id == nodeId) return n;
            return null;
        }

        public Reaction FindReaction(string reactionId)
        {
            if (string.IsNullOrEmpty(reactionId)) return null;
            foreach (var r in AllReactions()) if (r.Id == reactionId) return r;
            return null;
        }

        // Its place in its own list, as the page numbers it (1 is the first):
        // the globals among themselves, the main's own, each node's.
        public int NumberOf(Reaction r)
        {
            if (r == null) return 0;
            if (Reactions != null && Reactions.Contains(r))
            {
                int n = 0;
                foreach (var x in Reactions)
                {
                    if (x.Everywhere == r.Everywhere) n++;
                    if (x == r) return n;
                }
            }
            foreach (var node in AllNodes())
            {
                int i = node.Reactions.IndexOf(r);
                if (i >= 0) return i + 1;
            }
            return 0;
        }

        // The node a reaction lives in ("" the main; null: not in this flow).
        public string NodeOf(string reactionId)
        {
            if (Reactions != null && Reactions.Exists(x => x.Id == reactionId)) return "";
            foreach (var n in AllNodes()) if (n.Reactions.Exists(x => x.Id == reactionId)) return n.Id;
            return null;
        }

        // The reaction that passes to a node (null for the main or none).
        public Reaction ReactionInto(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId)) return null;
            foreach (var r in AllReactions()) if (r.Next != null && r.Next.Id == nodeId) return r;
            return null;
        }

        // The nodes before `nodeId`, the main's side first ("" the main, then
        // each node down to the one before it). Where a "back" may go.
        public List<string> NodesBefore(string nodeId)
        {
            var chain = new List<string>();
            var at = nodeId;
            for (int guard = 0; !string.IsNullOrEmpty(at) && guard <= MaxDepth + 1; guard++)
            {
                var into = ReactionInto(at);
                if (into == null) return new List<string>();
                at = NodeOf(into.Id);
                if (at == null) return new List<string>();
                chain.Insert(0, at);
            }
            return chain;
        }

        // A branch, a back or a global anywhere: written under BranchedKey.
        [ScriptIgnore]
        public bool HasBranches
        {
            get
            {
                foreach (var r in AllReactions())
                    if (r.Then == "switch" || r.Then == "back" || r.Everywhere) return true;
                return false;
            }
        }

        // What makes the tree unusable, or null. The app never writes any of
        // it: it comes from a damaged or hand-made file, which is refused as
        // it is, never "fixed" by dropping branches or moving where they go.
        public string Damage()
        {
            if (GuardedUsed && (MaxRecoveries < 1 || MaxRecoveries > 5))
                return "limite de recuperações inválido";
            int nodes = 0, reactions = 0;
            var nodeIds = new HashSet<string>();
            int globals = 0;
            if (Reactions != null) foreach (var r in Reactions) if (r != null && r.Everywhere) globals++;
            string why = null;
            if (Reactions != null)
                foreach (var r in Reactions)
                {
                    why = DamageIn(r, true, new List<string> { "" }, 0, globals, nodeIds, ref nodes, ref reactions);
                    if (why != null) return why;
                }
            if (nodes > MaxNodes) return "mais de " + MaxNodes + " etapas";
            if (reactions > MaxAllReactions) return "mais de " + MaxAllReactions + " reações";
            return null;
        }

        // 3.5.16 (S1): an instance one, to say an unnamed reaction as the screens do.
        private string DamageIn(Reaction r, bool inMain, List<string> path, int depth, int globals,
                                       HashSet<string> nodeIds, ref int nodes, ref int reactions)
        {
            if (r == null) return null;
            reactions++;
            if (r.Everywhere && !inMain) return "reação \"" + DisplayNameOf(r) + "\" vale em qualquer etapa, mas está fora da etapa 1";
            // One looked for everywhere has no "Recomeça": which macro would it restart?
            if (r.Everywhere && r.Then == "restart") return "reação \"" + DisplayNameOf(r) + "\" vale em qualquer etapa e recomeça";
            if (r.StallAfterMinutes < -1 || r.StallAfterMinutes > 120 ||
                (r.StallAfterMinutes > 0 && (r.RecoveryMaxMinutes < 1 || r.RecoveryMaxMinutes > 30)))
                return "prazo de recuperação inválido na reação \"" + DisplayNameOf(r) + "\"";
            if (r.StallAfterMinutes != 0 && r.Everywhere)
                return "recuperação \"" + DisplayNameOf(r) + "\" deve ser de uma etapa só";
            if (r.StallAfterMinutes != 0 && (r.Act != "none" || r.Then != "switch" || r.Next == null || !r.Next.IsWatch))
                return "recuperação \"" + DisplayNameOf(r) + "\" precisa apenas observar e passar para uma espera";
            bool switches = r.Then == "switch";
            if (switches != (r.Next != null)) return switches ? "reação \"" + DisplayNameOf(r) + "\" avança para um macro que não está no arquivo" : "reação \"" + DisplayNameOf(r) + "\" traz uma etapa sem avançar para ela";
            if (r.Then == "back")
            {
                // Back to a node before this one: the main, or one on the way.
                string to = r.BackTo ?? "";
                bool own = path.Count > 1 || r.Everywhere;
                if (!own || !path.Contains(to) || (to.Length > 0 && to == path[path.Count - 1]))
                    return "reação \"" + DisplayNameOf(r) + "\" volta para um macro fora do caminho";
            }
            else if (!string.IsNullOrEmpty(r.BackTo)) return "reação \"" + DisplayNameOf(r) + "\" tem uma volta sem voltar";
            if (r.Next == null) return null;
            var node = r.Next;
            nodes++;
            if (depth + 1 > MaxDepth) return "mais de " + MaxDepth + " etapas em seguida";
            if (string.IsNullOrEmpty(node.Id) || !nodeIds.Add(node.Id)) return "etapa sem nome próprio (id repetido ou vazio)";
            if (node.Kind != "macro" && node.Kind != "watch") return "etapa de tipo desconhecido";
            if (node.Kind == "watch" && !string.IsNullOrEmpty(node.Macro)) return "espera com um macro";
            var list = node.Reactions ?? new List<Reaction>();
            if (list.Count + globals > MaxReactions) return "etapa com mais de " + MaxReactions + " reações olhadas de uma vez";
            var inner = new List<string>(path);
            inner.Add(node.Id);
            foreach (var x in list)
            {
                var why = DamageIn(x, false, inner, depth + 1, globals, nodeIds, ref nodes, ref reactions);
                if (why != null) return why;
            }
            return null;
        }

        public Flow Clone()
        {
            var ser = NewSerializer();
            return ser.Deserialize<Flow>(ser.Serialize(this)).Sanitized();
        }

        // Every macro the flow uses, main first, each once: the reactions'
        // and (3.5) the nodes' they pass to.
        public List<string> MacroNames()
        {
            var list = new List<string>();
            Action<string> add = delegate(string file)
            {
                if (!string.IsNullOrEmpty(file) && !list.Exists(x => string.Equals(x, file, StringComparison.OrdinalIgnoreCase))) list.Add(file);
            };
            add(Main);
            foreach (var r in AllReactions())
            {
                if (r.Act == "macro") add(r.Macro);
                if (r.Next != null && r.Next.Kind == "macro") add(r.Next.Macro);
            }
            return list;
        }

        public bool Uses(string macroFile)
        {
            if (string.IsNullOrEmpty(macroFile)) return false;
            foreach (var n in MacroNames())
                if (string.Equals(n, macroFile, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // A macro renamed in the library: every reference follows. True when
        // something changed.
        public bool Retarget(string fromFile, string toFile)
        {
            bool changed = false;
            if (string.Equals(Main, fromFile, StringComparison.OrdinalIgnoreCase)) { Main = toFile ?? ""; changed = true; }
            foreach (var r in AllReactions())
            {
                if (r.Act == "macro" && string.Equals(r.Macro, fromFile, StringComparison.OrdinalIgnoreCase))
                {
                    r.Macro = toFile ?? "";
                    if (string.IsNullOrEmpty(r.Macro)) r.Act = "none";
                    changed = true;
                }
                // 3.5: a node keeps being a macro's: gone, it is one "to choose"
                // (the run refuses it), never "Só olhar".
                if (r.Next != null && r.Next.Kind == "macro" && string.Equals(r.Next.Macro, fromFile, StringComparison.OrdinalIgnoreCase))
                {
                    r.Next.Macro = toFile ?? "";
                    changed = true;
                }
            }
            return changed;
        }

        // Several renames at once (an import): each reference is looked up in
        // `map` once. One after the other, "Farm → Farm 2" then "Farm 2 →
        // Farm 2 2" carried the main macro to the wrong file.
        public void RetargetAll(IDictionary<string, string> map)
        {
            if (map == null || map.Count == 0) return;
            string to;
            if (!string.IsNullOrEmpty(Main) && TryMap(map, Main, out to)) Main = to;
            foreach (var r in AllReactions())
            {
                if (r.Act == "macro" && !string.IsNullOrEmpty(r.Macro) && TryMap(map, r.Macro, out to)) r.Macro = to;
                if (r.Next != null && r.Next.Kind == "macro" && !string.IsNullOrEmpty(r.Next.Macro) && TryMap(map, r.Next.Macro, out to)) r.Next.Macro = to;
            }
        }

        private static bool TryMap(IDictionary<string, string> map, string key, out string to)
        {
            foreach (var kv in map)
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) { to = kv.Value; return true; }
            to = null;
            return false;
        }

        [ScriptIgnore]
        public int CheckedCount { get { int n = 0; foreach (var r in AllReactions()) if (r.IsChecked) n++; return n; } }
        [ScriptIgnore]
        public int BadCount { get { int n = 0; foreach (var r in AllReactions()) if (r.IsBad) n++; return n; } }
        [ScriptIgnore]
        public int MissingImages { get { int n = 0; foreach (var r in AllReactions()) if (!r.HasImage) n++; return n; } }

        // 3.5.3: any wait in the flow (then written under WaitedKey).
        [ScriptIgnore]
        public bool WaitsUsed
        {
            get
            {
                if (MainArriveMs > 0) return true;
                foreach (var r in AllReactions()) if (r.ActDelayMs > 0) return true;
                foreach (var n in AllNodes()) if (n.ArriveMs > 0) return true;
                return false;
            }
        }

        // 3.5.5: a macro that runs once (then written under OnceKey).
        [ScriptIgnore]
        public bool OnceUsed
        {
            get
            {
                if (MainOnce) return true;
                foreach (var n in AllNodes()) if (n.Once) return true;
                return false;
            }
        }

        // 3.5.9: a box (or the main) leaves out a reaction of the whole flow
        // (then written under SkippedKey).
        [ScriptIgnore]
        public bool SkipsUsed
        {
            get
            {
                if (MainSkipGlobals != null && MainSkipGlobals.Count > 0) return true;
                foreach (var n in AllNodes()) if (n.SkipGlobals != null && n.SkipGlobals.Count > 0) return true;
                return false;
            }
        }

        // Any safety-dependent field requires a key that old readers reject.
        [ScriptIgnore]
        public bool GuardedUsed
        {
            get
            {
                foreach (var r in AllReactions()) if (r.StallAfterMinutes != 0) return true;
                return false;
            }
        }

        // The file may retain a disabled recovery (-1) so its taught branch
        // can be enabled again. It still uses GuardedKey for old readers, but
        // there is no progress guard to execute until a positive limit exists.
        [ScriptIgnore]
        public bool ActiveGuardUsed
        {
            get { foreach (var r in EnabledReactions()) if (r.StallAfterMinutes > 0) return true; return false; }
        }

        // Only branches actually reachable in this run. A disabled parent
        // cannot activate a guarded descendant or demand its configuration.
        internal List<Reaction> EnabledReactions()
        {
            var list = new List<Reaction>();
            AddEnabled(Reactions, list, 0);
            return list;
        }

        private void AddEnabled(List<Reaction> source, List<Reaction> result, int depth)
        {
            if (source == null || depth > MaxDepth) return;
            foreach (var r in source)
            {
                if (!FlowScope.Enabled(this, r)) continue;
                result.Add(r);
                if (r.Then == "switch" && FlowScope.Ready(r)) AddEnabled(r.Next.Reactions, result, depth + 1);
            }
        }

        // The editor may keep a draft. A rehearsal, the preview and a real
        // run must agree on the actions that a recovery can actually use.
        internal static string RecoveryRule(Reaction r)
        {
            if (r == null || !r.IsReady || r.StallAfterMinutes != 0 || r.Everywhere || r.Where == "all" ||
                r.Act == "macro" || r.ActDelayMs != 0 || r.Then == "restart")
                return "A recuperação só observa perto do recorte, sem macro, atraso ou reinício.";
            if (r.Act == "clicks" && (r.Clicks == null || r.Clicks.Count != 1 || r.Images == null || r.Images.Count != 1))
                return "Use uma imagem e um único clique na recuperação. Para outra posição, crie outra reação.";
            if (r.Then == "back" && (r.Act != "none" || !string.IsNullOrEmpty(r.BackTo)))
                return "Para confirmar a volta, reconheça o lobby sem clicar e volte à etapa 1.";
            if (r.Then == "switch" && (r.Next == null || !r.Next.IsWatch))
                return "A recuperação só pode passar para outra espera visual.";
            return null;
        }

        internal static bool SameCut(ReactionImage a, ReactionImage b)
        {
            return a != null && b != null && !string.IsNullOrEmpty(a.Png) && a.X == b.X && a.Y == b.Y && a.W == b.W && a.H == b.H &&
                a.RefW == b.RefW && a.RefH == b.RefH && a.Png == b.Png;
        }

        internal static string RecoveryBranchProblem(Reaction trigger)
        {
            if (trigger == null || trigger.Off || !trigger.IsReady || trigger.Act != "none" ||
                trigger.Then != "switch" || trigger.Next == null || !trigger.Next.IsWatch || trigger.ActDelayMs != 0)
                return "A recuperação precisa estar ligada, reconhecer uma imagem e passar para uma espera sem clicar nem aguardar.";
            bool returns = false;
            var pending = new Stack<FlowNode>();
            pending.Push(trigger.Next);
            int remaining = MaxNodes;
            while (pending.Count > 0)
            {
                var node = pending.Pop();
                if (--remaining < 0) return "Há etapas demais na recuperação.";
                bool hasExit = false;
                if (node.Reactions != null)
                    foreach (var r in node.Reactions)
                    {
                        if (r == null || r.Off) continue;
                        var problem = RecoveryRule(r);
                        if (problem != null) return problem;
                        if (r.Then == "back")
                        {
                            // An intermediate click may use the trigger itself.
                            // None of the alternatives proving a return may do so.
                            foreach (var scene in trigger.Images)
                                foreach (var lobby in r.Images)
                                    if (SameCut(scene, lobby))
                                        return "Use uma imagem do lobby diferente da que inicia a recuperação.";
                            returns = true;
                        }
                        if (r.Then == "switch") pending.Push(r.Next);
                        if (r.Then == "back" || r.Then == "switch" || r.Then == "stop") hasExit = true;
                    }
                // The structure is a tree. Requiring an exit in every reachable
                // watch box also rules out a dead leaf hidden by a valid sibling.
                if (!hasExit) return "Uma espera da recuperação não tem saída. Ligue uma reação que avance, volte à etapa 1 ou termine o fluxo.";
            }
            return returns ? null : "A recuperação precisa reconhecer o lobby e voltar à etapa 1 sem clicar.";
        }

        // ---- 3.5.5: the line of steps ("uma linha reta") ----

        // From the main: the one reaction of each list (the globals left
        // out) or, of several, the only one that passes on; each followed by
        // the list of the box it passes to. Where it ends is where the next
        // step goes (FlowLine).
        public FlowLine Line() { return Line(false); }

        public FlowLine Line(bool activeOnly)
        {
            var line = new FlowLine();
            var list = Reactions == null ? new List<Reaction>() : Reactions.FindAll(x => x != null && !x.Everywhere);
            string at = "";
            for (int guard = 0; guard <= MaxDepth + 1; guard++)
            {
                if (activeOnly) list = list.FindAll(FlowScope.Ready);
                Reaction step = null;
                if (list.Count == 1) step = list[0];
                else
                {
                    var on = list.FindAll(x => x.Then == "switch" && x.Next != null);
                    if (on.Count == 1) step = on[0];
                }
                if (step == null)
                {
                    // An empty box is where the next one goes; several ways on, none.
                    if (list.Count == 0) line.EndNode = at;
                    return line;
                }
                line.Steps.Add(step);
                if (step.Then == "switch" && step.Next != null)
                {
                    at = step.Next.Id;
                    list = step.Next.Reactions ?? new List<Reaction>();
                    continue;
                }
                // It continues: the next step makes it wait for that one. It
                // goes back, starts over or stops: the line is closed.
                if (step.Then == "continue") line.EndAfter = step;
                else line.ClosedBy = step;
                return line;
            }
            return line;
        }

        // `r` as the line's next step: into the box the line ends in, or into
        // a new "Espera a próxima reação" in front of the last step when that
        // one continues. False: the line has no end (closed, or several ways
        // on). The limits are the caller's to check (FlowsPage.Fits).
        public bool AddAtLineEnd(Reaction r)
        {
            if (r == null) return false;
            var line = Line(true);
            r.Everywhere = false;
            if (line.EndAfter != null)
            {
                var node = new FlowNode { Kind = "watch" };
                line.EndAfter.Then = "switch";
                line.EndAfter.BackTo = "";
                line.EndAfter.Next = node;
                node.Reactions.Add(r);
                return true;
            }
            if (line.EndNode == null) return false;
            var list = ReactionsOf(line.EndNode);
            if (list == null) return false;
            list.Add(r);
            return true;
        }

        // 3.5.6: `r` beside what is in the box `nodeId` ("" the main): a reaction
        // extra there, not a step. In an "Espera a próxima reação" whose last
        // step continues, that step first waits for the next one in a box of
        // its own (both continuing, the line would not know which one the next
        // step comes after); in the main or a macro's box nothing changes (it
        // would stop that macro from going on after the step). Nor at a limit.
        // 3.6: nor on the way a stall opens: every wait there needs a way out,
        // and the box this made had none.
        public bool AddBeside(string nodeId, Reaction r)
        {
            var list = ReactionsOf(nodeId ?? "");
            if (list == null || r == null) return false;
            var line = Line(true);
            var last = line.EndAfter;
            var box = string.IsNullOrEmpty(nodeId) ? null : FindNode(nodeId);
            bool passes = r.Then == "switch" && r.Next != null;
            if (last != null && box != null && box.IsWatch && !r.Everywhere && !passes && (NodeOf(last.Id) ?? "") == nodeId &&
                AllNodes().Count < MaxNodes && LevelOf(nodeId) + 1 <= MaxDepth && !FlowScope.InRecovery(this, nodeId))
            {
                last.Then = "switch";
                last.BackTo = "";
                last.Next = new FlowNode { Kind = "watch" };
            }
            list.Add(r);
            return true;
        }

        // 3.6: a branch that changed place: the ones in it that went back to a
        // box no longer on their way go back to the first stage; one of the
        // first stage itself starts it over. How many changed.
        internal int MendBacks()
        {
            int n = 0;
            foreach (var r in AllReactions())
            {
                if (r.Then != "back") continue;
                string node = NodeOf(r.Id) ?? "";
                if (r.Everywhere ? string.IsNullOrEmpty(r.BackTo) : NodesBefore(node).Contains(r.BackTo ?? "")) continue;
                r.BackTo = "";
                if (node.Length == 0 && !r.Everywhere) r.Then = "restart";
                n++;
            }
            return n;
        }

        // How deep a box is: 0 the main, 1 a box a reaction of the main passes to...
        public int LevelOf(string nodeId)
        {
            return string.IsNullOrEmpty(nodeId) ? 0 : NodesBefore(nodeId).Count;
        }

        // A wait in its range: 0 (none) to MaxWaitMs, in tenths of a second.
        internal static int ClampWait(int ms)
        {
            if (ms <= 0) return 0;
            return Math.Min(MaxWaitMs, (ms + 50) / 100 * 100);
        }

        // ---- files: written like a macro (temporary file swapped in) ----

        public void Save(string path)
        {
            SaveCore(path, false);
        }

        internal void SaveNew(string path)
        {
            SaveCore(path, true);
        }

        private void SaveCore(string path, bool createOnly)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Caminho de fluxo vazio.", "path");
            var json = ToJson();
            if (Encoding.UTF8.GetByteCount(json) > MaxFlowFileBytes)
                throw new InvalidDataException("O fluxo ultrapassa o limite de tamanho (imagens demais?).");
            path = Path.GetFullPath(path);
            var dir = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                throw new DirectoryNotFoundException("A pasta do fluxo não existe.");
            var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                using (var w = new StreamWriter(fs, new UTF8Encoding(false)))
                {
                    w.Write(json);
                    w.Flush();
                    fs.Flush(true);
                }
                if (createOnly || !File.Exists(path)) FileRetry.Run(delegate { File.Move(tmp, path); });
                else FileRetry.Run(delegate { File.Replace(tmp, path, null, true); });
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }

        public static Flow Load(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            string json = null;
            FileRetry.Run(delegate
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (fs.Length > MaxFlowFileBytes) throw new InvalidDataException("O arquivo de fluxo ultrapassa o limite de tamanho.");
                    using (var r = new StreamReader(fs, new UTF8Encoding(false, true), true)) json = r.ReadToEnd();
                }
            });
            return FromJson(json);
        }

        // THE reader: every path that reads a flow from text comes here (the
        // file, a package, another version). Null: not a flow. A tree that is
        // damaged throws, with what is wrong: it is never "fixed".
        public static Flow FromJson(string json)
        {
            var f = ReadRaw(json);
            if (f == null) return null;
            // 3.5: more than 12 on the main of a flow with a branch or a
            // global: refused (the old cut would drop the extra ones and every
            // branch they lead to).
            if (f.Reactions != null && f.Reactions.Count > MaxReactions && f.HasBranches)
                throw new InvalidDataException("Fluxo danificado: mais de " + MaxReactions + " reações na etapa 1.");
            f.Sanitized();
            var damage = f.Damage();
            if (damage != null) throw new InvalidDataException("Fluxo danificado: " + damage + ".");
            return f;
        }

        // As the text has it, before any sanitizing (a package's import lines
        // up what came with what the sanitized flow kept). Null: not a flow.
        internal static Flow ReadRaw(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            var ser = NewSerializer();
            var root = ser.DeserializeObject(json) as Dictionary<string, object>;
            if (root == null) return null;
            bool plain = root.ContainsKey("Reactions"), branched = root.ContainsKey(BranchedKey), waited = root.ContainsKey(WaitedKey),
                 ran = root.ContainsKey(OnceKey), guarded = root.ContainsKey(GuardedKey), skipped = root.ContainsKey(SkippedKey);
            if ((plain ? 1 : 0) + (branched ? 1 : 0) + (waited ? 1 : 0) + (ran ? 1 : 0) + (guarded ? 1 : 0) + (skipped ? 1 : 0) > 1) throw new InvalidDataException("Fluxo danificado: reações em dois lugares.");
            if (!plain && !branched && !waited && !ran && !guarded && !skipped) return null;
            string key = skipped ? SkippedKey : guarded ? GuardedKey : branched ? BranchedKey : waited ? WaitedKey : ran ? OnceKey : null;
            if (key != null)
            {
                root["Reactions"] = root[key];
                root.Remove(key);
            }
            return ser.ConvertToType<Flow>(root);
        }

        // THE writer: the file, a package, a rewrite after a macro's rename.
        // A flow with branches (or a global) keeps the main's reactions under
        // BranchedKey, which a 3.4 does not read (see BranchedKey); 3.5.3, one
        // with a wait under WaitedKey, which no older version reads.
        public string ToJson()
        {
            Sanitized();
            var damage = Damage();
            if (damage != null) throw new InvalidDataException("Fluxo danificado: " + damage + ".");
            var ser = NewSerializer();
            string json = ser.Serialize(this);
            bool waited = WaitsUsed, ran = OnceUsed, guarded = GuardedUsed, skipped = SkipsUsed;
            if (!HasBranches && !waited && !ran && !guarded && !skipped) return json;
            var root = (Dictionary<string, object>)ser.DeserializeObject(json);
            root[skipped ? SkippedKey : guarded ? GuardedKey : ran ? OnceKey : waited ? WaitedKey : BranchedKey] = root["Reactions"];
            root.Remove("Reactions");
            return ser.Serialize(root);
        }

        internal static JavaScriptSerializer NewSerializer()
        {
            return new JavaScriptSerializer { MaxJsonLength = MaxFlowFileBytes, RecursionLimit = 100 };
        }

        internal static string Clean(string value, int max)
        {
            if (string.IsNullOrEmpty(value)) return "";
            var sb = new StringBuilder(Math.Min(value.Length, max));
            foreach (char c in value)
            {
                var cat = CharUnicodeInfo.GetUnicodeCategory(c);
                if (char.IsControl(c) || cat == UnicodeCategory.Format) continue;
                sb.Append(c);
                if (sb.Length >= max) break;
            }
            return sb.ToString().Trim();
        }

        // A macro reference is a bare file name in the Macros folder, never a
        // path: a received flow cannot point outside the library.
        internal static string CleanFileName(string value)
        {
            var v = Clean(value, 200);
            if (v.Length == 0) return "";
            // A path is refused, not cut down to its name: that name could be
            // another macro that happens to be called the same.
            if (v.IndexOfAny(new[] { '\\', '/', ':' }) >= 0) return "";
            if (!v.EndsWith(MacroLibrary.Extension, StringComparison.OrdinalIgnoreCase)) return "";
            var stem = Path.GetFileNameWithoutExtension(v);
            if (MacroLibrary.Sanitize(stem) != stem) return "";
            return v;
        }
    }

    // One reaction: when one of its pictures shows up, do something (click
    // points, run a macro once, or nothing) and then continue, start the main
    // macro over, or stop the flow. The order in the flow is its priority.
    public class Reaction
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public List<ReactionImage> Images { get; set; }
        public string Where { get; set; }          // "near": around where it was cut | "all": the whole screen
        public int MinScore { get; set; }
        public string Act { get; set; }            // "none" | "clicks" | "macro"
        public List<ReactionClick> Clicks { get; set; }
        public int ClickRefW { get; set; }         // the picture the clicks were marked on
        public int ClickRefH { get; set; }
        public string Macro { get; set; }          // Act = "macro": its file name in Macros
        // The reaction action's own guide; not a requirement to execute it.
        public VisualReference VisualReference { get; set; }
        public string Then { get; set; }           // "continue" | "restart" | "stop" | "switch" | "back"
        // 3.5: Then = "switch": the node it passes to (its own, drawn in front
        // of it). Then = "back": the node before it that it goes back to, from
        // the first step ("" the main). Everywhere (the main's only): looked
        // for in every node, before the node's own.
        public FlowNode Next { get; set; }
        public string BackTo { get; set; }
        public bool Everywhere { get; set; }
        public bool Off { get; set; }              // switched off: not watched
        // Rehearsal: "ok" (confirmed) or "bad" (seen where it should not);
        // valid only while the reaction is what was rehearsed (CheckedSig).
        public string Checked { get; set; }
        public string CheckedSig { get; set; }
        public string CheckedNote { get; set; }
        public string BadImage { get; set; }       // what it was confused with (PNG base64), for the page
        // 3.3: where its picture was cut: the flow's recording and the moment
        // in it ("Escolher na gravação" opens there). "" and -1: not from one.
        public string SourceRecording { get; set; }
        public int SourceMs { get; set; }
        // 3.5.3: seen, it waits this long before it acts (0: at once). What
        // was running stops when it is seen, as always.
        public int ActDelayMs { get; set; }
        // 0: ordinary visual reaction; -1: disabled recovery kept for editing.
        // Positive: this picture may start its
        // recovery branch only after that many active minutes without a new
        // visual milestone. Its branch is a watch-only, user-taught sequence.
        public int StallAfterMinutes { get; set; }
        public int RecoveryMaxMinutes { get; set; }

        public Reaction()
        {
            Id = NewId();
            Name = "";
            Images = new List<ReactionImage>();
            Where = "near";
            MinScore = ImageFind.DefaultMinScore;
            Act = "clicks";
            Clicks = new List<ReactionClick>();
            Macro = "";
            Then = "continue";
            BackTo = "";
            Checked = "";
            CheckedSig = "";
            CheckedNote = "";
            BadImage = "";
            SourceRecording = "";
            SourceMs = -1;
            RecoveryMaxMinutes = 2;
        }

        public static string NewId() { return Guid.NewGuid().ToString("N").Substring(0, 12); }

        [ScriptIgnore]
        public bool HasImage { get { return Images != null && Images.Count > 0; } }
        [ScriptIgnore]
        public bool IsChecked { get { return Checked == "ok" && EvidenceMatches; } }
        [ScriptIgnore]
        public bool IsBad { get { return Checked == "bad" && EvidenceMatches; } }
        internal bool EvidenceMatches
        {
            get
            {
                if (string.IsNullOrEmpty(CheckedSig)) return false;
                if (Checked == "bad" && CheckedSig.StartsWith("image:", StringComparison.Ordinal))
                    return CheckedSig == ImageSignature();
                return CheckedSig == Signature();
            }
        }
        // Has everything it needs to be watched and to act.
        [ScriptIgnore]
        public bool IsReady
        {
            get
            {
                if (!HasImage) return false;
                if (Act == "clicks") return Clicks != null && Clicks.Count > 0;
                if (Act == "macro") return !string.IsNullOrEmpty(Macro);
                return true;
            }
        }

        // What a rehearsal vouched for: the pictures, where they are looked
        // for, and what is done. Changing any of it asks for a new rehearsal.
        public string Signature()
        {
            return SignatureFor(Act == "macro" ? MacroTouch.Macro.StoredExecutionVersion(Macro) : null,
                Then == "switch" && Next != null && !Next.IsWatch ? MacroTouch.Macro.StoredExecutionVersion(Next.Macro) : null);
        }

        internal string SignatureFor(string responseVersion, string destinationVersion)
        {
            var sb = new StringBuilder();
            // Old signatures conflated continue, restart and stop. Keep the
            // evidence in the file, but require a new check for ambiguous marks.
            sb.Append("v2|").Append(Then).Append('|').Append(Where).Append('|').Append(MinScore).Append('|').Append(Act).Append('|').Append(Macro ?? "").Append('|');
            if (Images != null) foreach (var i in Images) sb.Append(i.X).Append(',').Append(i.Y).Append(',').Append(i.W).Append(',').Append(i.H).Append(',').Append(i.RefW).Append(',').Append(i.RefH).Append(',').Append(i.Png ?? "").Append(';');
            sb.Append('|');
            if (Act == "clicks") sb.Append(ClickRefW).Append('x').Append(ClickRefH).Append('|');
            if (Clicks != null) foreach (var c in Clicks) sb.Append(c.X).Append(',').Append(c.Y).Append(',').Append(c.DelayAfterMs).Append(';');
            if (Then == "switch" && Next != null) sb.Append("|next=").Append(Next.Id).Append(',').Append(Next.Kind).Append(',').Append(Next.Macro ?? "").Append(',').Append(Next.Once).Append(',').Append(Next.ArriveMs);
            else if (Then == "back") sb.Append("|back=").Append(BackTo ?? "");
            if (Everywhere) sb.Append("|everywhere");
            if (ActDelayMs > 0) sb.Append("|wait=").Append(ActDelayMs);   // 3.5.3
            if (StallAfterMinutes > 0) sb.Append("|stall=").Append(StallAfterMinutes).Append(',').Append(RecoveryMaxMinutes);
            if (Act == "macro")
            {
                if (responseVersion == null) return null;
                sb.Append("|response=").Append(responseVersion);
            }
            if (Then == "switch" && Next != null && !Next.IsWatch)
            {
                if (destinationVersion == null) return null;
                sb.Append("|destination=").Append(destinationVersion);
            }
            using (var sha = SHA1.Create())
            {
                var h = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
                return BitConverter.ToString(h, 0, 8).Replace("-", "");
            }
        }

        // A rejected match only judges detection. No response was executed.
        private string ImageSignature()
        {
            var detection = new Reaction { Where = Where, MinScore = MinScore, Images = Images, Act = "none" };
            return "image:" + detection.SignatureFor(null, null);
        }

        public void MarkChecked(bool ok, string note)
        {
            MarkWithSignature(ok, note, ok ? Signature() : null);
        }

        internal void MarkWithSignature(bool ok, string note, string signature)
        {
            Checked = ok ? "ok" : "bad";
            CheckedSig = ok ? (signature ?? "") : ImageSignature();
            CheckedNote = Flow.Clean(note, 240);
            if (ok) BadImage = "";
        }

        public void ClearCheck() { Checked = ""; CheckedSig = ""; CheckedNote = ""; BadImage = ""; }

        internal void Sanitize(out string warn)
        {
            warn = null;
            Id = Flow.Clean(Id, 40);
            Name = Flow.Clean(Name, 60);
            if (Images == null) Images = new List<ReactionImage>();
            var imgs = new List<ReactionImage>();
            foreach (var i in Images)
            {
                if (i == null) continue;
                if (imgs.Count >= Flow.MaxImagesPerReaction) { warn = "imagens além de " + Flow.MaxImagesPerReaction + " removidas"; break; }
                if (!i.Valid()) { warn = "imagem inválida removida"; continue; }
                imgs.Add(i);
            }
            Images = imgs;
            if (Where != "all") Where = "near";
            int score = MinScore <= 0 ? ImageFind.DefaultMinScore : MinScore;
            MinScore = Math.Max(StepFind.MinMinScore, Math.Min(99, score));
            if (Act != "none" && Act != "macro") Act = "clicks";
            if (Clicks == null) Clicks = new List<ReactionClick>();
            if (Clicks.Count > Flow.MaxClicks) { Clicks.RemoveRange(Flow.MaxClicks, Clicks.Count - Flow.MaxClicks); warn = warn ?? "cliques além de " + Flow.MaxClicks + " removidos"; }
            Clicks.RemoveAll(c => c == null);
            if (Clicks.Count > 0)
            {
                if (ClickRefW < ImageFind.MinSide || ClickRefH < ImageFind.MinSide || ClickRefW > Macro_.MaxCoordinate || ClickRefH > Macro_.MaxCoordinate)
                { Clicks.Clear(); warn = warn ?? "cliques sem tela de referência removidos"; }
                else
                    foreach (var c in Clicks)
                    {
                        c.X = Math.Max(0, Math.Min(ClickRefW - 1, c.X));
                        c.Y = Math.Max(0, Math.Min(ClickRefH - 1, c.Y));
                        c.DelayAfterMs = Math.Max(0, Math.Min(60000, c.DelayAfterMs));
                    }
            }
            Macro = Flow.CleanFileName(Macro);
            if (Then != "restart" && Then != "stop" && Then != "switch" && Then != "back") Then = "continue";
            BackTo = Flow.Clean(BackTo, 40);
            if (Checked != "ok" && Checked != "bad") Checked = "";
            CheckedSig = Flow.Clean(CheckedSig, 40);
            CheckedNote = Flow.Clean(CheckedNote, 240);
            if (BadImage == null || BadImage.Length > ImageFind.MaxImageBase64) BadImage = "";
            if (!RoundRecordings.IsValidId(SourceRecording)) { SourceRecording = ""; SourceMs = -1; }
            if (SourceMs < -1 || SourceMs > 24 * 60 * 60 * 1000) SourceMs = -1;
            ActDelayMs = Flow.ClampWait(ActDelayMs);
            // The range of safety fields is checked by Flow.Damage(). A
            // received file must never silently lose a timeout or guard.
        }
    }

    // 3.5: the macro a reaction passes to: it repeats until one of its
    // reactions takes the flow away (the main's side is the one before it).
    // Kind "watch" ("Só olhar"; 3.5.4: shown as "Espera a próxima reação"):
    // nothing plays, only its reactions are looked for. A "macro" node whose
    // macro is "" is one still to choose (or whose macro is gone): never "Só
    // olhar".
    public class FlowNode
    {
        public string Id { get; set; }
        public string Kind { get; set; }           // "macro" | "watch"
        public string Macro { get; set; }          // Kind = "macro": its file name in Macros
        public List<Reaction> Reactions { get; set; }
        // 3.5.3: its "espera ao chegar": when a reaction passes (or goes back,
        // or starts it over) to it, before its first step. Never between its
        // own cycles; "Só olhar" has none (nothing plays there).
        public int ArriveMs { get; set; }
        // 3.5.5: its macro runs once, then it only waits for its reactions
        // ("1×"; false: it repeats until one of them takes the flow away).
        public bool Once { get; set; }
        // 3.5.9: the reactions of the whole flow this box does not look for
        // (their ids; "não olhar neste passo").
        public List<string> SkipGlobals { get; set; }

        public VisualReference VisualReference { get; set; }

        public FlowNode()
        {
            Id = NewId();
            Kind = "macro";
            Macro = "";
            Reactions = new List<Reaction>();
            SkipGlobals = new List<string>();
        }

        public static string NewId() { return "n" + Guid.NewGuid().ToString("N").Substring(0, 11); }

        [ScriptIgnore]
        public bool IsWatch { get { return Kind == "watch"; } }
        // A macro node without its macro cannot run (the flow refuses to start).
        [ScriptIgnore]
        public bool IsReady { get { return Kind == "watch" || !string.IsNullOrEmpty(Macro); } }
    }

    // 3.5.5: the flow's line of steps (Flow.Line). `EndNode`: the box the next
    // step goes into ("" the main; null: none there). `EndAfter`: the last
    // step when it continues (the next one makes it wait for it first).
    public sealed class FlowLine
    {
        public List<Reaction> Steps = new List<Reaction>();
        public string EndNode;
        public Reaction EndAfter;
        // The last step, when it closes the line (it goes back, starts over or stops).
        public Reaction ClosedBy;

        // Where the next step can go.
        public bool Open { get { return EndAfter != null || EndNode != null; } }

        // Its number in the line (1 the first; 0: not a step).
        public int NumberOf(Reaction r) { int i = Steps.IndexOf(r); return i < 0 ? 0 : i + 1; }
    }

    // A picture of the thing a reaction waits for, cut out of the game's
    // drawable area as it was then (RefW × RefH).
    public class ReactionImage
    {
        public string Png { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int W { get; set; }
        public int H { get; set; }
        public int RefW { get; set; }
        public int RefH { get; set; }

        public ReactionImage() { Png = ""; }

        internal bool Valid()
        {
            if (string.IsNullOrEmpty(Png) || Png.Length > ImageFind.MaxImageBase64) return false;
            if (RefW < ImageFind.MinSide || RefH < ImageFind.MinSide || RefW > Macro_.MaxCoordinate || RefH > Macro_.MaxCoordinate) return false;
            if (W < ImageFind.MinSide || H < ImageFind.MinSide || W > ImageFind.MaxSide || H > ImageFind.MaxSide || W > RefW || H > RefH) return false;
            X = Math.Max(0, Math.Min(RefW - W, X));
            Y = Math.Max(0, Math.Min(RefH - H, Y));
            return true;
        }
    }

    public class ReactionClick
    {
        public int X { get; set; }
        public int Y { get; set; }
        public int DelayAfterMs { get; set; }
    }

    // Macro's limits, under a name that does not clash with Reaction.Macro.
    internal static class Macro_
    {
        public const int MaxCoordinate = MacroTouch.Macro.MaxCoordinate;
    }
}
