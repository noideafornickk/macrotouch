using System;
using System.Collections.Generic;
using System.IO;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: a place of a flow, as the map draws it: a stage (a box that runs a
    // macro) or a wait (nothing runs until a screen appears).
    internal sealed class FlowPlace
    {
        public string Id = "";             // "" the first stage
        public FlowNode Node;              // null: the first stage
        public Reaction Via;               // the reaction that leads here (null: the first stage)
        public string From;                // the place that reaction lives in (null: the first stage, or any stage)
        public string Number = "";         // "" a wait
        public bool Anywhere;              // on the way opened by a reaction that counts in any stage
        public bool Watch { get { return Node != null && Node.IsWatch; } }
    }

    // 3.6: the places of a flow and the name every screen gives them. The
    // number says how many stages there are up to that one; where the way
    // forks, the letter says which side it is (2A or 2B: one or the other,
    // never 2 and then 3). The program goes by the id, never by the number.
    internal sealed class FlowPlaces
    {
        public readonly List<FlowPlace> All = new List<FlowPlace>();
        private readonly Dictionary<string, FlowPlace> _by = new Dictionary<string, FlowPlace>();
        private readonly Flow _flow;
        private int _anywhere;

        public readonly string MainName;
        public int Stages { get; private set; }

        public FlowPlaces(Flow flow, string mainName)
        {
            _flow = flow;
            MainName = mainName ?? "";
            if (flow == null) return;
            Add("", null, null, null, 0, "", false, 0);
            foreach (var r in flow.Reactions)
                if (r.Everywhere && Opens(r)) Add(r.Next.Id, r.Next, r, null, 0, "", true, 1);
        }

        internal static bool Opens(Reaction r) { return r != null && r.Then == "switch" && r.Next != null; }

        // Which of a place's own reactions goes under it: the only one of a
        // wait (it is the way itself), else the first that leads on. The
        // others that lead on open a column each. -1: none.
        internal static int Down(int count, bool watch, Func<int, bool> opens)
        {
            if (watch && count == 1) return 0;
            for (int i = 0; i < count; i++) if (opens(i)) return i;
            return -1;
        }

        private static bool HasStage(FlowNode node, int depth)
        {
            if (node == null || depth > Flow.MaxDepth) return false;
            return !node.IsWatch || node.Reactions.Exists(r => Opens(r) && HasStage(r.Next, depth + 1));
        }

        private void Add(string id, FlowNode node, Reaction via, string from, int before, string letter, bool anywhere, int depth)
        {
            id = id ?? "";
            if (depth > Flow.MaxDepth + 1 || _by.ContainsKey(id)) return;
            bool watch = node != null && node.IsWatch;
            if (!watch) Stages++;
            var place = new FlowPlace
            {
                Id = id, Node = node, Via = via, From = from, Anywhere = anywhere,
                Number = watch ? "" : anywhere ? "G" + (++_anywhere) : (before + 1) + letter
            };
            All.Add(place);
            _by[id] = place;
            var own = node == null ? _flow.Reactions.FindAll(r => !r.Everywhere) : node.Reactions;
            int down = Down(own.Count, watch, i => Opens(own[i]));
            // The letters go to the one below first; the list goes as the map
            // is read: what is beside, then what is below.
            var ways = new List<Reaction>();
            if (down >= 0 && Opens(own[down])) ways.Add(own[down]);
            for (int i = 0; i < own.Count; i++) if (i != down && Opens(own[i])) ways.Add(own[i]);
            var forks = ways.FindAll(r => HasStage(r.Next, 0));
            for (int i = 1; i <= ways.Count; i++)
            {
                var r = ways[i % ways.Count];
                int k = forks.IndexOf(r);
                Add(r.Next.Id, r.Next, r, id, watch ? before : before + 1,
                    letter + (forks.Count > 1 && k >= 0 ? ((char)('A' + Math.Min(25, k))).ToString() : ""), anywhere, depth + 1);
            }
        }

        public FlowPlace Of(string id)
        {
            FlowPlace p;
            return _by.TryGetValue(id ?? "", out p) ? p : null;
        }

        public string NumberOf(string id)
        {
            var p = Of(id);
            return p == null ? "" : p.Number;
        }

        // Its macro's name, or what it is without one.
        public string NameOf(string id)
        {
            var p = Of(id);
            if (p == null || p.Node == null) return MainName.Length > 0 ? MainName : "Escolher o macro";
            return p.Node.IsWatch ? "Espera" : string.IsNullOrEmpty(p.Node.Macro) ? "Escolher o macro" : Path.GetFileNameWithoutExtension(p.Node.Macro);
        }

        public string ViaName(FlowPlace p) { return p == null || p.Via == null ? "" : _flow.DisplayNameOf(p.Via); }

        // "Etapa 2A · Colocar unidades", "Espera depois de Vitória".
        public string Title(string id)
        {
            var p = Of(id);
            if (p == null) return "";
            return p.Watch ? "Espera depois de " + ViaName(p) : "Etapa " + p.Number + " · " + NameOf(id);
        }

        // In a sentence: "etapa 2A", "espera depois de Vitória".
        public string Short(string id)
        {
            var p = Of(id);
            if (p == null) return "";
            return p.Watch ? "espera depois de " + ViaName(p) : "etapa " + p.Number;
        }
    }

    // 3.6: what a reaction does and where the flow goes after it, in the same
    // words on the map, in the panel, in the preview, in the Controle and in
    // the Biblioteca.
    internal static class FlowWords
    {
        internal static bool IsOff(Reaction r) { return r.Off || r.StallAfterMinutes < 0; }

        // "" when it has everything it needs.
        internal static string Lacks(Reaction r)
        {
            if (!r.HasImage) return "Falta a foto";
            if (r.Act == "clicks" && (r.Clicks == null || r.Clicks.Count == 0)) return "Falta marcar o clique";
            if (r.Act == "macro" && string.IsNullOrEmpty(r.Macro)) return "Falta o macro";
            if (r.Then == "switch" && (r.Next == null || !r.Next.IsReady)) return "Falta o macro seguinte";
            return "";
        }

        // An incomplete one does not stop the flow: the run leaves it out, with
        // what comes after it. Only the next stage's macro keeps it from starting.
        internal static string LeftOut(Reaction r)
        {
            string s = Lacks(r);
            return s == "Falta a foto" ? "Sem foto: fica de fora"
                 : s == "Falta marcar o clique" ? "Sem clique: fica de fora"
                 : s == "Falta o macro" ? "Sem macro: fica de fora" : s;
        }

        // "next" another macro, "wait" for the next screen, "stay", "again"
        // (from its first step), "back", "end".
        internal static string Kind(Reaction r)
        {
            if (r.Then == "switch") return r.Next != null && r.Next.IsWatch ? "wait" : "next";
            return r.Then == "restart" ? "again" : r.Then == "back" ? "back" : r.Then == "stop" ? "end" : "stay";
        }

        internal static string Glyph(Reaction r, bool far)
        {
            string kind = Kind(r);
            return kind == "next" || (far && kind == "wait") ? Icons.Next : kind == "wait" ? Icons.Clock : kind == "stay" ? Icons.Repeat
                 : kind == "again" ? Icons.Restart : kind == "back" ? Icons.Undo : Icons.Close;
        }

        internal static string Goes(Reaction r, bool waits, FlowPlaces at)
        {
            switch (Kind(r))
            {
                case "next": return "avança";
                case "wait": return "espera";
                case "stay": return waits ? "fica esperando" : "fica na etapa";
                case "again": return waits ? "recomeça a esperar" : "recomeça";
                case "back":
                    var to = at.Of(r.BackTo);
                    return to != null && to.Watch ? "volta a esperar" : "volta à etapa " + (to == null ? "1" : to.Number);
                default: return "termina";
            }
        }

        // Under its name on the map: "Clica e fica na etapa".
        internal static string Line(Reaction r, bool waits, FlowPlaces at)
        {
            if (IsOff(r)) return "Desligada";
            string left = LeftOut(r);
            if (left.Length > 0) return left;
            if (r.StallAfterMinutes > 0) return "Se travar " + r.StallAfterMinutes + " min";
            string kind = Kind(r);
            bool brief = kind == "stay" || kind == "back";
            string act = r.Act == "clicks" ? "Clica" : r.Act == "macro" ? (brief ? "Roda" : "Roda macro") : brief ? "Olha" : "Só olha";
            return act + " e " + Goes(r, waits, at);
        }

        // From far, only where it goes: "fica", "volta à 1".
        internal static string Brief(Reaction r, FlowPlaces at)
        {
            if (IsOff(r)) return "desligada";
            if (Lacks(r).Length > 0) return "incompleta";
            switch (Kind(r))
            {
                case "stay": return "fica";
                case "again": return "recomeça";
                case "back":
                    var to = at.Of(r.BackTo);
                    return to != null && to.Watch ? "volta" : "volta à " + (to == null ? "1" : to.Number);
                case "end": return "termina";
                default: return "";
            }
        }

        internal static string MacroName(string file) { return string.IsNullOrEmpty(file) ? "" : Path.GetFileNameWithoutExtension(file); }

        private static string Upper(string s) { return s.Length == 0 ? s : char.ToUpper(s[0]) + s.Substring(1); }

        // What it does, whole: "Espera 1,5 s e clica no ponto marcado".
        internal static string Does(Reaction r)
        {
            string wait = r.ActDelayMs > 0 ? "espera " + FlowsPage.WaitWords(r.ActDelayMs) + " e " : "";
            int n = r.Clicks == null ? 0 : r.Clicks.Count;
            string act = r.Act == "clicks" ? (n > 1 ? "clica em " + n + " pontos" : "clica no ponto marcado")
                       : r.Act == "macro" ? "roda " + (string.IsNullOrEmpty(r.Macro) ? "um macro" : MacroName(r.Macro)) + " uma vez"
                       : wait.Length > 0 ? "segue, sem clicar" : "não clica";
            return Upper(wait + act);
        }

        // Where the flow goes, whole: "Volta para a etapa 1, Entrar e andar."
        // `waiting`: it is asked from a wait the flow does not have yet.
        internal static string After(Reaction r, string placeId, FlowPlaces at, bool waiting = false)
        {
            var here = r.Everywhere ? null : at.Of(placeId);
            bool waits = !r.Everywhere && (waiting || (here != null && here.Watch));
            // The macro of the place ("O macro": none chosen yet).
            string runs = at.NameOf(placeId);
            if (here != null && string.IsNullOrEmpty(here.Node == null ? at.MainName : here.Node.Macro)) runs = "O macro";
            switch (Kind(r))
            {
                case "end": return "O fluxo termina.";
                case "stay":
                    return waits ? "Continua esperando." : here == null ? "O que estava rodando continua." : runs + " segue de onde parou.";
                case "again": return waits ? "Recomeça a esperar." : runs + " volta ao primeiro passo.";
                case "back":
                    var to = at.Of(r.BackTo) ?? at.Of("");
                    return to == null ? "" : to.Watch ? "Volta a esperar, depois de " + at.ViaName(to) + "." : "Volta para a etapa " + to.Number + ", " + at.NameOf(to.Id) + ".";
                case "wait": return "Espera a próxima tela.";
            }
            var n = r.Next;
            if (n == null || string.IsNullOrEmpty(n.Macro)) return "Falta escolher o macro que roda depois.";
            string wait = n.ArriveMs > 0 ? "espera " + FlowsPage.WaitWords(n.ArriveMs) + " e " : "";
            string name = MacroName(n.Macro);
            return Upper(wait + (n.Once ? "roda " + name + " uma vez" : (wait.Length > 0 ? "começa" : "passa") + " a repetir " + name)) + ".";
        }

        // What a screen reader says of it.
        internal static string Speech(Reaction r, string name, string placeId, FlowPlaces at)
        {
            var here = r.Everywhere ? null : at.Of(placeId);
            string left = LeftOut(r);
            return "Reação " + name + ", " + (r.Everywhere ? "em qualquer etapa" : here == null ? "" : here.Watch ? "de uma espera" : "da etapa " + here.Number) + ". " +
                   (left.Length > 0 ? left + "." : Does(r) + ". " + After(r, placeId, at)) + (IsOff(r) ? " Desligada." : "");
        }
    }
}
