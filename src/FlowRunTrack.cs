using System;
using System.Collections.Generic;
using System.Text;

namespace MacroTouch
{
    // 3.5.8: a flow's run as the person follows it. The strip says what the
    // run is doing ("Esperando o passo 2"), and the Fluxos page, once it
    // stops, where it stopped and what each reaction did. Fed with the
    // player's events on the window's thread; the steps are the flow's line
    // (Flow.Line) as it was when the run started.
    internal sealed class FlowRunTrack
    {
        public readonly string FlowPath, FlowName, MainName;
        private readonly bool _mainOnce;
        private readonly int _maxRecoveries;
        // The line: each box ("" the main) and the step that leaves it.
        private readonly List<string> _lineBoxes = new List<string>();
        private readonly List<string> _lineSteps = new List<string>();
        private readonly Dictionary<string, int> _stepOf = new Dictionary<string, int>();      // reaction id -> its step's number
        private readonly Dictionary<string, int> _boxStep = new Dictionary<string, int>();     // box id -> the number of the step leaving it
        private readonly Dictionary<string, string> _boxName = new Dictionary<string, string>();
        private readonly Dictionary<string, bool> _boxOnce = new Dictionary<string, bool>();
        private readonly Dictionary<string, bool> _boxWatch = new Dictionary<string, bool>();

        // Where it is now.
        public string Box { get; private set; }
        public int Top { get; private set; }          // -1 the box's macro runs, -2 nothing runs, >= 0 a reaction's answer
        public bool Started { get; private set; }     // past the countdown: the first stack came
        public bool InRecovery { get; private set; }
        public int Recoveries { get; private set; }
        // 3.5.9: a box arrived at waits before its macro ("espera ao chegar")
        // until this TickCount (0: it does not).
        private int _arriveUntil;
        // The last one that acted, and when (TickCount).
        private string _actedId = "", _actedName = "", _actedSays = "";
        private int _actedStep;
        private bool _actedGlobal;
        private int _actedAt;
        private bool _acted;
        private readonly Dictionary<int, string> _pending = new Dictionary<int, string>();
        // What each reaction did in this run: the steps, in the order they
        // acted, and how many times each one acted.
        public readonly List<string> StepsDone = new List<string>();
        public readonly Dictionary<string, int> Counts = new Dictionary<string, int>();
        private readonly Dictionary<string, string> _names = new Dictionary<string, string>();

        // How long "Passo 1 apareceu" stays on the strip (the tests shorten it).
        internal static int ActedShowMs = 3000;

        public FlowRunTrack(Flow flow, string flowPath, string mainName, int maxRecoveries)
        {
            FlowPath = flowPath ?? "";
            FlowName = flow == null || string.IsNullOrEmpty(flow.Name) ? "Fluxo" : flow.Name;
            MainName = string.IsNullOrEmpty(mainName) ? "principal" : mainName;
            _mainOnce = flow != null && flow.MainOnce;
            _maxRecoveries = maxRecoveries;
            Box = "";
            Top = -1;
            _boxName[""] = MainName;
            _boxOnce[""] = _mainOnce;
            _boxWatch[""] = false;
            if (flow == null) return;
            var line = flow.Line(true);
            string at = "";
            for (int i = 0; i < line.Steps.Count; i++)
            {
                var step = line.Steps[i];
                _lineBoxes.Add(at);
                _lineSteps.Add(step.Id);
                _stepOf[step.Id] = i + 1;
                if (!_boxStep.ContainsKey(at)) _boxStep[at] = i + 1;
                if (step.Then != "switch" || step.Next == null) break;
                at = step.Next.Id;
                if (!_boxName.ContainsKey(at)) Learn(step.Next);
                if (i == line.Steps.Count - 1) _lineBoxes.Add(at);   // the box the last step leads to
            }
            if (line.Steps.Count == 0) _lineBoxes.Add("");
            foreach (var node in flow.AllNodes()) if (!_boxName.ContainsKey(node.Id)) Learn(node);
        }

        private void Learn(FlowNode node)
        {
            _boxName[node.Id] = BoxWords(node);
            _boxOnce[node.Id] = node.Once;
            _boxWatch[node.Id] = node.IsWatch;
        }

        private static string BoxWords(FlowNode node)
        {
            if (node.IsWatch) return "espera";
            return string.IsNullOrEmpty(node.Macro) ? "macro a escolher" : System.IO.Path.GetFileNameWithoutExtension(node.Macro);
        }

        private string NameOfBox(string id) { string n; return _boxName.TryGetValue(id ?? "", out n) ? n : ""; }
        private bool OnceBox(string id) { bool b; return _boxOnce.TryGetValue(id ?? "", out b) && b; }
        private bool WatchBox(string id) { bool b; return _boxWatch.TryGetValue(id ?? "", out b) && b; }
        // The step that leaves this box (0: none, off the line).
        public int StepOfBox(string id) { int n; return _boxStep.TryGetValue(id ?? "", out n) ? n : 0; }
        public int StepOf(string reactionId) { int n; return _stepOf.TryGetValue(reactionId ?? "", out n) ? n : 0; }

        // ---- the player's events ----

        // The flow is in this box now (the main: Id "", no parent).
        public void Node(FlowRunNode n) { Node(n, Environment.TickCount); }

        public void Node(FlowRunNode n, int now)
        {
            if (n == null) return;
            string id = n.Id ?? "";
            if (!_boxName.ContainsKey(id))
            {
                _boxName[id] = n.Watch ? "espera" : n.Name;
                _boxOnce[id] = n.Once;
                _boxWatch[id] = n.Watch;
            }
            bool was = InRecovery;
            InRecovery = n.Recovery;
            _pending.Clear();
            if (InRecovery && !was) Recoveries++;
            Box = id;
            // Its macro starts (a box that only looks has none).
            Top = n.Watch || n.Steps == null || n.Steps.Count == 0 ? -2 : -1;
            // 3.5.9: brought here by a reaction (never at the start), it waits first.
            _arriveUntil = Started && Top == -1 && n.ArriveMs > 0 ? unchecked(now + n.ArriveMs) : 0;
        }

        // What runs now: -1 the box's macro, -2 nothing, >= 0 a reaction's answer.
        public void Stack(int top)
        {
            Started = true;
            Top = top;
        }

        public void Detected(FlowRunReaction r)
        {
            if (r == null) return;
            _pending[r.Index] = r.Name;
        }

        // Only completed answers count. A detected reaction can still be
        // interrupted while waiting or giving its answer.
        public void Acted(FlowRunReaction r, int now)
        {
            if (r == null) return;
            _pending.Remove(r.Index);
            Started = true;
            string id = r.Id ?? "";
            _names[id] = r.Name ?? "";
            int c;
            Counts[id] = Counts.TryGetValue(id, out c) ? c + 1 : 1;
            int step = StepOf(id);
            if (step > 0 && !StepsDone.Contains(id)) StepsDone.Add(id);
            _acted = true;
            _actedId = id;
            _actedName = r.Name ?? "";
            _actedStep = step;
            _actedGlobal = r.Everywhere;
            _actedAt = now;
            _actedSays = Says(r);
        }

        // What it did and what came after, in the words of the strip:
        // "1 clique, passa para o posicionamento 1".
        private string Says(FlowRunReaction r)
        {
            string act = r.DoSay ?? "";
            if (act == "nada") act = "";
            else if (act == "clicar em 1 ponto") act = "1 clique";
            else if (act.StartsWith("clicar em ", StringComparison.Ordinal) && act.EndsWith(" pontos", StringComparison.Ordinal))
                act = act.Substring(10, act.Length - 17) + " cliques";
            else if (act.StartsWith("rodar ", StringComparison.Ordinal)) act = "roda o " + act.Substring(6);
            string then;
            if (r.Then == "switch" && r.Next != null) then = r.Next.Watch ? "passa para uma espera" : "passa para o " + r.Next.Name;
            else if (r.Then == "back") then = "volta ao " + (r.BackTo != null ? (r.BackTo.Watch ? "espera" : r.BackTo.Name) : MainName);
            else if (r.Then == "restart") then = "recomeça o " + NameOfBox(Box);
            else if (r.Then == "stop") then = "o fluxo para";
            else if (r.Everywhere) then = "o que rodava segue";
            else if (r.InWatch) then = "continua esperando";
            else then = "o " + NameOfBox(Box) + " segue";
            return act.Length > 0 ? act + ", " + then : then;
        }

        // ---- the strip's line ----

        // Where it is, in a few words ("esperando o passo 3", "no portal 2").
        private string Where()
        {
            int step = StepOfBox(Box);
            if (Top == -2) return step > 0 ? "esperando o passo " + step : "esperando uma reação";
            return "no " + NameOfBox(Box);
        }

        // `countdown`: it has not started (the player's words for it);
        // `pause`: why it is paused (null: it is not).
        public FlowLineText Line(string countdown, string pause, int now)
        {
            if (!Started && countdown != null)
                return new FlowLineText("clock", countdown.TrimEnd('.'), "pelo " + MainName);
            if (pause != null)
                return new FlowLineText("pause", "Pausado", pause.Length > 0 ? pause + " · estava " + Where() : "estava " + Where());
            string pending;
            if (Top >= 0 && _pending.TryGetValue(Top, out pending))
                return new FlowLineText("eye", "Detectei " + pending, "resposta em andamento");
            if (InRecovery)
                return new FlowLineText("redo", "Recuperando", _maxRecoveries > 0 ? "tentativa " + Recoveries + " de " + _maxRecoveries : "a espera ensinada");
            // 3.5.9: its "espera ao chegar", before its macro (over what acted: it is past).
            if (Top == -1 && _arriveUntil != 0 && unchecked(_arriveUntil - now) > 0)
                return new FlowLineText("clock", "Esperando " + Seconds(unchecked(_arriveUntil - now)), "depois roda o " + NameOfBox(Box));
            if (_acted && (Top >= 0 || unchecked(now - _actedAt) < ActedShowMs))
                return new FlowLineText(_actedStep > 0 ? "ok" : "bolt", ActedHead(), _actedSays);
            int s = StepOfBox(Box);
            string box = NameOfBox(Box);
            if (Top == -1)
            {
                bool once = OnceBox(Box);
                string rest = s > 0 ? (once ? "depois espera o passo " + s : "repete até o passo " + s)
                                    : (once ? "depois espera uma reação" : "repete até uma reação");
                return new FlowLineText("play", "Rodando o " + box, rest);
            }
            return new FlowLineText("eye", s > 0 ? "Esperando o passo " + s : "Esperando uma reação",
                                    WatchBox(Box) ? "nada roda aqui" : "o " + box + " terminou");
        }

        private string ActedHead()
        {
            if (_actedStep > 0) return "Passo " + _actedStep + " apareceu";
            return _actedName + (_actedGlobal ? " (todo o fluxo)" : " (extra)") + " apareceu";
        }

        // ---- how it ended ----

        // `reason`: what the run (or the app) said when it stopped; `byUser`:
        // the person stopped it (the button or the key).
        public FlowRunResult Finish(string reason, string detail, TimeSpan elapsed, bool byUser)
        {
            var r = new FlowRunResult { FlowPath = FlowPath, FlowName = FlowName, Elapsed = elapsed, StopBox = Box };
            reason = reason ?? "";
            string stopName = reason.StartsWith("Fluxo parado: ", StringComparison.Ordinal) ? reason.Substring(14) : null;
            bool byReaction = stopName != null && _acted && _actedName == stopName;
            bool timeUp = reason.StartsWith("Concluído", StringComparison.Ordinal);
            int s = StepOfBox(Box);
            if (byReaction)
                r.Title = "A reação " + stopName + " parou o fluxo";
            else if (byUser || timeUp)
            {
                if (timeUp) r.Title = reason;
                else if (!Started) r.Title = "Parou antes de começar";
                else if (InRecovery) r.Title = "Parou recuperando";
                else if (Top == -2) r.Title = s > 0 ? "Parou esperando o passo " + s : "Parou esperando uma reação";
                else if (Top == -1) r.Title = "Parou rodando o " + NameOfBox(Box);
                else
                {
                    string pending;
                    r.Title = "Parou enquanto a " + (_pending.TryGetValue(Top, out pending) ? pending : _actedName) + " agia";
                }
            }
            else
            {
                r.Title = reason.Length > 0 ? reason : "O fluxo parou";
                r.Problem = true;
            }
            var parts = new List<string>();
            parts.Add("Rodou " + Clock(elapsed));
            parts.Add(DoneWords());
            string extras = ExtraWords();
            if (extras.Length > 0) parts.Add(extras);
            if (byUser && !byReaction && !timeUp) parts.Add("você parou");
            else if (r.Problem)
            {
                if (Started) parts.Add("estava " + Where());
                if (!string.IsNullOrEmpty(detail)) parts.Add(detail.TrimEnd('.'));
            }
            r.Detail = string.Join(" · ", parts.ToArray());
            // The way along the line: the boxes passed, the one it stopped
            // in, and the step it waited for there.
            int at = _lineBoxes.IndexOf(Box);
            if (at >= 0 && Started)
            {
                for (int i = 0; i < at; i++)
                {
                    r.Crumbs.Add(new FlowCrumb(BoxLabel(_lineBoxes[i]), "done"));
                    r.Crumbs.Add(new FlowCrumb("Passo " + (i + 1), "done"));
                }
                r.Crumbs.Add(new FlowCrumb(BoxLabel(Box), "stop"));
                if (at < _lineSteps.Count)
                {
                    r.Crumbs.Add(new FlowCrumb("Passo " + (at + 1), "next"));
                    r.NextStepId = _lineSteps[at];
                }
            }
            else if (Started) r.Crumbs.Add(new FlowCrumb(BoxLabel(Box), "stop"));
            else
            {
                r.Crumbs.Add(new FlowCrumb(MainName, "stop"));
                if (_lineSteps.Count > 0) { r.Crumbs.Add(new FlowCrumb("Passo 1", "next")); r.NextStepId = _lineSteps[0]; }
            }
            r.DoneIds.AddRange(StepsDone);
            foreach (var kv in Counts) r.Counts[kv.Key] = kv.Value;
            r.LineBold = r.Title;
            r.LineRest = r.Problem ? (Started ? "estava " + Where() : "antes de começar") : "rodou " + Clock(elapsed);
            return r;
        }

        private string BoxLabel(string id)
        {
            return WatchBox(id) ? "espera" : NameOfBox(id);
        }

        private string DoneWords()
        {
            var nums = new List<int>();
            foreach (var id in StepsDone) { int n = StepOf(id); if (n > 0 && !nums.Contains(n)) nums.Add(n); }
            nums.Sort();
            if (nums.Count == 0) return "nenhum passo feito";
            if (nums.Count == 1) return "passo " + nums[0] + " feito";
            var words = new List<string>();
            foreach (var n in nums) words.Add(n.ToString());
            return "passos " + JoinE(words) + " feitos";
        }

        private string ExtraWords()
        {
            var extras = new List<string>();
            foreach (var kv in Counts)
                if (StepOf(kv.Key) == 0)
                {
                    string name;
                    _names.TryGetValue(kv.Key, out name);
                    extras.Add("a " + (string.IsNullOrEmpty(name) ? "reação" : name) + " agiu " + (kv.Value == 1 ? "1 vez" : kv.Value + " vezes"));
                }
            if (extras.Count == 0) return "";
            if (extras.Count > 2) return extras.Count + " reações extras agiram";
            return JoinE(extras);
        }

        private static string JoinE(List<string> words)
        {
            if (words.Count == 1) return words[0];
            var sb = new StringBuilder();
            for (int i = 0; i < words.Count; i++)
            {
                if (i > 0) sb.Append(i == words.Count - 1 ? " e " : ", ");
                sb.Append(words[i]);
            }
            return sb.ToString();
        }

        // "3 s", "1,5 s" (what is left, rounded up to the half second).
        internal static string Seconds(int ms)
        {
            int halves = Math.Max(1, (ms + 499) / 500);
            return halves % 2 == 0 ? (halves / 2) + " s" : (halves / 2) + ",5 s";
        }

        internal static string Clock(TimeSpan t)
        {
            if (t.TotalHours >= 1) return string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
            return string.Format("{0:00}:{1:00}", t.Minutes, t.Seconds);
        }
    }

    // What the strip's line says: an icon ("play", "eye", "ok", "bolt",
    // "clock", "pause", "redo", "stop", "alert"), the words in bold and the rest.
    internal sealed class FlowLineText
    {
        public readonly string Kind, Bold, Rest;
        public readonly bool Warn;

        public FlowLineText(string kind, string bold, string rest) : this(kind, bold, rest, false) { }

        public FlowLineText(string kind, string bold, string rest, bool warn)
        {
            Kind = kind ?? "";
            Bold = bold ?? "";
            Rest = rest ?? "";
            Warn = warn;
        }

        public override string ToString() { return Rest.Length > 0 ? Bold + " · " + Rest : Bold; }
    }

    // A box or a step along the line, and what became of it ("done", "stop", "next").
    internal sealed class FlowCrumb
    {
        public readonly string Label, State;
        public FlowCrumb(string label, string state) { Label = label ?? ""; State = state ?? ""; }
    }

    // A flow's run that stopped: said on the Fluxos page (and on the strip),
    // marked on its map until the person closes it or runs the flow again.
    internal sealed class FlowRunResult
    {
        public string FlowPath = "", FlowName = "";
        public string Title = "", Detail = "";
        public bool Problem;
        public TimeSpan Elapsed;
        public readonly List<FlowCrumb> Crumbs = new List<FlowCrumb>();
        public string StopBox = "";            // the box it stopped in ("" the main)
        public string NextStepId = "";         // the step it waited for there ("": none)
        public readonly List<string> DoneIds = new List<string>();   // the steps that acted
        public readonly Dictionary<string, int> Counts = new Dictionary<string, int>();
        public string LineBold = "", LineRest = "";

        public int CountOf(string id) { int n; return Counts.TryGetValue(id ?? "", out n) ? n : 0; }
    }
}
