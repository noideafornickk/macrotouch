using System;
using System.Collections.Generic;

namespace MacroTouch
{
    // 3.5.8: a flow's run as the person follows it. The strip says where the
    // run is ("Etapa 2 · Colocar unidades"), and the Fluxos page, once it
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
        private string _actedName = "", _actedSays = "";
        private int _actedAt;
        private bool _acted;
        private readonly Dictionary<int, string> _pending = new Dictionary<int, string>();
        // What each reaction did in this run: the steps, in the order they
        // acted, and how many times each one acted.
        public readonly List<string> StepsDone = new List<string>();
        public readonly Dictionary<string, int> Counts = new Dictionary<string, int>();

        // 3.6: the places as the map numbers and names them, and the screens
        // looked for in each one (by its id: counted once).
        private readonly FlowPlaces _places;
        private readonly Flow _flow;
        private readonly Dictionary<string, int> _screens = new Dictionary<string, int>();

        // How long "Vitória apareceu" stays on the strip (the tests shorten it).
        internal static int ActedShowMs = 3000;

        public FlowRunTrack(Flow flow, string flowPath, string mainName, int maxRecoveries)
        {
            FlowPath = flowPath ?? "";
            FlowName = flow == null || string.IsNullOrEmpty(flow.Name) ? "Fluxo" : flow.Name;
            MainName = string.IsNullOrEmpty(mainName) ? "primeiro macro" : mainName;
            _places = new FlowPlaces(flow, MainName);
            _flow = flow;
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

            int c;
            Counts[id] = Counts.TryGetValue(id, out c) ? c + 1 : 1;
            int step = StepOf(id);
            if (step > 0 && !StepsDone.Contains(id)) StepsDone.Add(id);
            _acted = true;

            _actedName = r.Name ?? "";
            _actedAt = now;
            _actedSays = Says(r);
        }

        // What it did and where the flow goes, in the words of the map:
        // "clicou; vai para a etapa 2".
        private string Says(FlowRunReaction r)
        {
            string act = r.DoSay ?? "";
            if (act == "nada") act = "";
            else if (act == "clicar em 1 ponto") act = "clicou";
            else if (act.StartsWith("clicar em ", StringComparison.Ordinal)) act = "clicou em " + act.Substring(10);
            else if (act.StartsWith("rodar ", StringComparison.Ordinal)) act = "rodou " + act.Substring(6);
            string then, to = r.Then == "switch" ? _places.NumberOf(r.Next == null ? "" : r.Next.Id) : _places.NumberOf(r.BackTo == null ? "" : r.BackTo.Id);
            if (r.Then == "switch" && r.Next != null)
                then = r.Next.Watch ? "espera a próxima tela" : "vai para " + (to.Length > 0 ? "a etapa " + to : r.Next.Name);
            else if (r.Then == "back")
                then = r.BackTo != null && r.BackTo.Watch ? "volta a esperar" : "volta à etapa " + (to.Length > 0 ? to : "1");
            else if (r.Then == "restart") then = r.InWatch ? "recomeça a esperar" : "recomeça a etapa";
            else if (r.Then == "stop") then = "o fluxo termina";
            else if (r.Everywhere) then = "segue de onde estava";
            else then = r.InWatch ? "continua esperando" : "fica na etapa";
            return act.Length > 0 ? act + "; " + then : then;
        }

        // How many screens it looks for where it is, as the Controle counts them.
        private int Screens()
        {
            string key = Box + (InRecovery ? "|r" : "");
            int n;
            if (!_screens.TryGetValue(key, out n)) _screens[key] = n = FlowScope.In(_flow, Box, InRecovery).FindAll(FlowScope.Ready).Count;
            return n;
        }

        // ---- the strip's line ----

        // 3.6: where it is, as the map names it, then what it does there
        // ("Etapa 2 · Colocar unidades", "terminou; olha 4 telas"); for a
        // moment, the screen that appeared. (A countdown and a pause are the
        // same for a macro: StripWords.)
        public FlowLineText Line(int now)
        {
            string pending;
            if (Top >= 0 && _pending.TryGetValue(Top, out pending))
                return new FlowLineText("eye", pending + " apareceu", "respondendo");
            if (InRecovery)
                return new FlowLineText("redo", "Recuperando", _maxRecoveries > 0 ? "tentativa " + Recoveries + " de " + _maxRecoveries : "procura a saída que você ensinou");
            // 3.5.9: its wait on arriving, before its macro (over what acted: it is past).
            if (Top == -1 && _arriveUntil != 0 && unchecked(_arriveUntil - now) > 0)
                return new FlowLineText("clock", TitleOf(Box), "começa em " + Seconds(unchecked(_arriveUntil - now)));
            if (_acted && (Top >= 0 || unchecked(now - _actedAt) < ActedShowMs))
                return new FlowLineText("ok", _actedName + " apareceu", _actedSays);
            int n = Screens();
            string looks = n == 0 ? "" : n == 1 ? "olha 1 tela" : "olha " + n + " telas";
            if (WatchBox(Box)) return new FlowLineText("eye", "Esperando uma tela", looks);
            if (Top == -2) return new FlowLineText("eye", TitleOf(Box), "terminou" + (n > 0 ? "; " + looks : ""));
            bool once = OnceBox(Box);
            return new FlowLineText(n > 0 ? "eye" : "play", TitleOf(Box), once ? "roda uma vez" + (n > 0 ? " e " + looks : "") : n > 0 ? looks : "repete");
        }

        private string TitleOf(string id)
        {
            return _places.Of(id) == null ? NameOfBox(id) : _places.Title(id);
        }

        // ---- how it ended ----

        // `reason`: what the run (or the app) said when it stopped; `byUser`:
        // the person stopped it (the button or the key).
        public FlowRunResult Finish(string reason, string detail, TimeSpan elapsed, bool byUser)
        {
            var r = new FlowRunResult { FlowPath = FlowPath, FlowName = FlowName, Elapsed = elapsed, StopBox = Box };
            reason = reason ?? "";
            string stopName = reason.StartsWith("Fluxo parado: ", StringComparison.Ordinal) ? reason.Substring(14) : null;
            if (!_acted || _actedName != stopName) stopName = null;
            bool timeUp = reason.StartsWith("Concluído", StringComparison.Ordinal);
            r.Problem = stopName == null && !byUser && !timeUp;
            // The screen it waited for there, on the flow's own line.
            int at = _lineBoxes.IndexOf(Box);
            if (at >= 0 && at < _lineSteps.Count) r.NextStepId = _lineSteps[at];
            r.DoneIds.AddRange(StepsDone);
            foreach (var kv in Counts) r.Counts[kv.Key] = kv.Value;
            SayEnd(r, reason, detail, stopName, timeUp);
            return r;
        }

        // 3.6: the end in a sentence, for the line under the flow's title
        // ("Você parou em Colocar unidades, após 12 min 24 s."), the same for a
        // narrow one, and for the strip, whose row has the time already.
        private void SayEnd(FlowRunResult r, string reason, string detail, string stopName, bool timeUp)
        {
            var place = _places.Of(Box);
            string at = InRecovery ? "durante a recuperação" : place != null && place.Watch ? "na " + _places.Short(Box) : "em " + (place == null ? NameOfBox(Box) : _places.NameOf(Box));
            string spent = Spent(r.Elapsed), numbers = Counts.Count > 0 ? " Os números contam as respostas." : "";
            if (r.Problem)
            {
                string why = StripWords.Cause(reason);
                why = why.Length == 0 ? "" : char.ToUpper(why[0]) + why.Substring(1) + ".";
                string more = string.IsNullOrEmpty(detail) ? "" : " " + detail.TrimEnd('.') + ".";
                r.Said = ((Started ? "O fluxo parou sozinho " + at + ", após " + spent + "." : "O fluxo parou antes de começar.") + " " + why + more).Trim();
                r.SaidBriefly = "Parou sozinho" + (why.Length == 0 ? "." : ": " + char.ToLower(why[0]) + why.Substring(1));
                r.LineBold = why.Length == 0 ? "O fluxo parou sozinho" : why.TrimEnd('.');
                r.LineRest = Started ? "parou " + at : "antes de começar";
            }
            else if (stopName != null)
            {
                r.Said = stopName + " terminou o fluxo, após " + spent + "." + numbers;
                r.SaidBriefly = stopName + " terminou o fluxo · " + spent;
                r.LineBold = stopName + " terminou o fluxo";
            }
            else if (timeUp)
            {
                r.Said = "O tempo acabou " + at + ", após " + spent + "." + numbers;
                r.SaidBriefly = "O tempo acabou · " + spent;
                r.LineBold = "O tempo acabou";
                r.LineRest = at;
            }
            else if (!Started)
            {
                r.Said = r.SaidBriefly = "Você parou antes de começar.";
                r.LineBold = "Você parou antes de começar";
            }
            else
            {
                r.Said = "Você parou " + at + ", após " + spent + "." + numbers;
                r.SaidBriefly = "Você parou " + at + " · " + spent;
                r.LineBold = "Você parou " + at;
            }
        }

        // "24 s", "12 min 24 s", "1 h 5 min".
        internal static string Spent(TimeSpan t)
        {
            int s = Math.Max(0, (int)t.TotalSeconds), m = s / 60, h = m / 60;
            if (h > 0) return h + " h" + (m % 60 > 0 ? " " + m % 60 + " min" : "");
            return m > 0 ? m + " min" + (s % 60 > 0 ? " " + s % 60 + " s" : "") : s + " s";
        }

        // "3 s", "1,5 s" (what is left, rounded up to the half second).
        internal static string Seconds(int ms)
        {
            int halves = Math.Max(1, (ms + 499) / 500);
            return halves % 2 == 0 ? (halves / 2) + " s" : (halves / 2) + ",5 s";
        }
    }

    // What the strip's line says: an icon ("play", "eye", "ok", "clock",
    // "redo", "info", "cursor", "alert"), the words in bold and the rest.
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

    // A flow's run that stopped: said on the Fluxos page (and on the strip),
    // marked on its map until the person closes it or runs the flow again.
    internal sealed class FlowRunResult
    {
        public string FlowPath = "", FlowName = "";
        public bool Problem;
        public TimeSpan Elapsed;
        public string StopBox = "";            // the box it stopped in ("" the main)
        public string NextStepId = "";         // the step it waited for there ("": none)
        public readonly List<string> DoneIds = new List<string>();   // the steps that acted
        public readonly Dictionary<string, int> Counts = new Dictionary<string, int>();
        public string Said = "", SaidBriefly = "";   // 3.6: the end in a sentence (and a short one)
        public string LineBold = "", LineRest = "";  // and on the strip's line

        public int CountOf(string id) { int n; return Counts.TryGetValue(id ?? "", out n) ? n : 0; }
    }
}
