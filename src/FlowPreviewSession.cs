using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace MacroTouch
{
    // A deliberately dry navigator. It knows only a detached configuration and
    // local library data: no player, input, capture, clock or rehearsal marks.
    internal enum FlowPreviewStage { Macro, Waiting, Trigger, Action, Destination, Stopped, Unavailable }

    internal sealed class FlowPreviewChoice
    {
        public readonly string Id, Name, Detail, Unavailable;
        public readonly bool Global;
        public bool Enabled { get { return Unavailable.Length == 0; } }
        internal FlowPreviewChoice(Reaction r, string name, string detail, string unavailable)
        { Id = r.Id; Name = name; Detail = detail; Unavailable = unavailable ?? ""; Global = r.Everywhere; }
        public override string ToString() { return Name; }
    }

    internal sealed class FlowPreviewMacro
    {
        public readonly string Name, File, Detail, Unavailable;
        public readonly ReadOnlyCollection<string> Steps;
        // 3.5.15: one letter a step for the Prévia's ticks (c a click, k a key,
        // d a drag), each step in two words ("Clique", "Tecla D"), the counts,
        // and about how long the steps take (their own times and waits).
        public readonly string Kinds;
        public readonly ReadOnlyCollection<string> Short;
        public readonly int ClickCount, KeyCount, ApproxMs;
        internal FlowPreviewMacro(string file, Macro macro, string unavailable)
        {
            File = file ?? "";
            Name = macro != null && !string.IsNullOrEmpty(macro.Name) ? macro.Name : Path.GetFileNameWithoutExtension(File);
            Unavailable = unavailable ?? "";
            var lines = new List<string>();
            var kinds = new StringBuilder();
            var shorts = new List<string>();
            int clicks = 0, keys = 0;
            double ms = 0;
            if (macro != null && macro.Steps != null)
                for (int i = 0; i < macro.Steps.Count; i++)
                {
                    var s = macro.Steps[i];
                    if (s == null) continue;
                    string key = string.IsNullOrEmpty(s.KeyName) ? "VK " + s.KeyVk : s.KeyName;
                    if (s.IsKey) { keys++; kinds.Append('k'); shorts.Add((s.KindValue == StepKind.Down ? "Segura " : s.KindValue == StepKind.Up ? "Solta " : "Tecla ") + key); }
                    else
                    {
                        clicks++;
                        kinds.Append(s.KindValue == StepKind.Swipe ? 'd' : 'c');
                        shorts.Add((s.KindValue == StepKind.Swipe ? "Arrasta" : s.KindValue == StepKind.Hold ? "Segura clique" : "Clique") + (s.IsRight ? " direito" : ""));
                    }
                    ms += Math.Max(0, s.DurationMs) + Math.Max(0, s.DelayAfterMs);
                    string action;
                    if (s.IsKey)
                        action = (s.KindValue == StepKind.Down ? "Segura " : s.KindValue == StepKind.Up ? "Solta " : "Tecla ") +
                                 (string.IsNullOrEmpty(s.KeyName) ? "VK " + s.KeyVk : s.KeyName);
                    else
                        action = (s.KindValue == StepKind.Swipe ? "Arrasta" : s.KindValue == StepKind.Hold ? "Segura clique" : "Clique") +
                                 (s.IsRight ? " direito" : "") + (s.KindValue == StepKind.Swipe ? " de (" : " em (") + s.X + ", " + s.Y + ")";
                    if (s.KindValue == StepKind.Swipe) action += " até (" + s.X2 + ", " + s.Y2 + ")";
                    if (s.DurationMs > 0) action += " · " + FlowPreviewSession.WaitText(s.DurationMs);
                    if (s.HasFind) action += " · procura a imagem deste passo";
                    if (s.DelayAfterMs > 0) action += " · espera " + FlowPreviewSession.WaitText(s.DelayAfterMs);
                    lines.Add((i + 1) + ". " + action);
                }
            Steps = lines.AsReadOnly();
            Kinds = kinds.ToString();
            Short = shorts.AsReadOnly();
            ClickCount = clicks; KeyCount = keys;
            ApproxMs = macro == null || macro.Speed <= 0 ? (int)ms : (int)(ms / macro.Speed);
            Detail = macro == null ? "Macro não disponível nesta cópia." :
                     FlowPreviewSession.Count(lines.Count, "passo", "passos") + " · " + (macro.Target == "desktop" ? "Tela do PC" : "Emulador") +
                     " · velocidade " + macro.Speed.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR")) + "×";
        }

        // "12 passos · 12 cliques · ~5 s".
        public string SummaryText
        {
            get
            {
                var parts = new List<string> { FlowPreviewSession.Count(Steps.Count, "passo", "passos") };
                if (ClickCount > 0) parts.Add(FlowPreviewSession.Count(ClickCount, "clique", "cliques"));
                if (KeyCount > 0) parts.Add(FlowPreviewSession.Count(KeyCount, "tecla", "teclas"));
                if (Steps.Count > 0) parts.Add(ApproxMs < 1000 ? "menos de 1 s" : "~" + Math.Round(ApproxMs / 1000.0) + " s");
                return string.Join(" · ", parts.ToArray());
            }
        }
    }

    // 3.5.15: a box of the way explored (the Prévia's trail), and the
    // reaction that led to it ("" for the first).
    internal sealed class FlowPreviewStop
    {
        public readonly string NodeId, Name, Via, ViaId;
        internal FlowPreviewStop(string node, string name, string via, string viaId = "") { NodeId = node ?? ""; Name = name ?? ""; Via = via ?? ""; ViaId = viaId ?? ""; }
    }

    // 3.5.15: what comes after a reaction, as the Prévia's Depois says it:
    // "go" (to a box: its name, how it runs, its wait), "stay" or "stop".
    internal sealed class FlowPreviewAfter
    {
        public string Kind = "stay", Title = "", Detail = "", Mode = "", Wait = "", NodeId = "";
        public bool Once, Watch;
    }

    // A navigation address, never a reference to a live flow or editor draft.
    internal sealed class FlowPreviewBookmark
    {
        internal readonly string NodeId, ReactionId;
        internal readonly ReadOnlyCollection<string> Ancestors;
        internal readonly bool Arrival, Completed, WaitForClear;
        internal readonly int Recoveries;
        internal FlowPreviewBookmark(string node, string reaction, List<string> ancestors, bool arrival, bool completed, int recoveries, bool waitForClear = false)
        {
            NodeId = node ?? ""; ReactionId = reaction ?? "";
            Ancestors = new List<string>(ancestors).AsReadOnly();
            Arrival = arrival; Completed = completed; Recoveries = recoveries;
            WaitForClear = waitForClear;
        }
    }

    internal sealed class FlowPreviewSession
    {
        internal const int HistoryLimit = 64;
        private readonly Flow _flow;
        private readonly Dictionary<string, FlowPreviewMacro> _macros = new Dictionary<string, FlowPreviewMacro>(StringComparer.OrdinalIgnoreCase);
        private readonly Size _recordedSize;
        private readonly Dictionary<string, int> _pictures = new Dictionary<string, int>();
        private readonly Dictionary<string, string> _skippedImages = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _targetProblems = new Dictionary<string, string>();
        private readonly string _startWarning;
        private readonly List<State> _history = new List<State>();
        private State _state;
        private readonly State _initial;
        private sealed class State
        {
            internal string Node = "", Reaction = "", Notice = "", BlockedEntry = "", BlockedReason = "";
            // 3.5.15 (D2): the arrival wait, apart: the Prévia says it once (its badge).
            internal string ArrivalNote = "";
            internal FlowPreviewStage Stage;
            internal bool Completed, Recovery, Arrival, WaitForClear, KeepStageSelection;
            internal int Recoveries;
            internal State Copy() { return (State)MemberwiseClone(); }
        }

        internal FlowPreviewSession(Flow original, Func<string, Macro> resolveMacro)
        {
            string problem = null;
            try
            {
                if (original == null) problem = "Nenhum fluxo selecionado.";
                else
                {
                    // Clone sanitizes only the copy. Do not serialize through
                    // ToJson(), which is a persistence boundary, not a snapshot.
                    _flow = original.Clone();
                    problem = _flow.Damage();
                    Macro main = null;
                    if (problem == null)
                        foreach (var file in _flow.MacroNames())
                        {
                            Macro m = null;
                            try { if (resolveMacro != null) m = resolveMacro(file); } catch { }
                            string missing = m == null ? "O macro " + FlowWords.MacroName(file) + " não está mais na Biblioteca, ou não pôde ser lido." :
                                             m.IsAutoClick ? "Um autoclique não pode ser usado em um fluxo." :
                                             m.Steps == null || m.Steps.Count == 0 ? "O macro não tem passos." : "";
                            // MacroNames yields the entry point first. The preview
                            // checks saved geometry only and never probes a live game.
                            if (string.Equals(file, _flow.Main, StringComparison.OrdinalIgnoreCase)) main = m;
                            if (missing.Length == 0 && main != null)
                            {
                                if (main.IsDesktop && !main.IsBound)
                                    missing = "O macro da primeira etapa precisa estar vinculado à janela do jogo.";
                                else missing = MainForm.FlowMacroRefusal(main, m, "macro " + m.Name) ?? "";
                            }
                            // Capture immutable text, not the resolver's object.
                            _macros[file] = new FlowPreviewMacro(file, m, missing);
                        }
                    _recordedSize = RecordedViewSize(main);
                    if (problem == null && main != null)
                        foreach (var r in _flow.EnabledReactions())
                        {
                            string why = MainForm.SavedReactionProblem(r, main);
                            if (why == null) continue;
                            _targetProblems[r.Id] = why;
                            if (_startWarning == null) _startWarning = "Confira “" + ReactionName(r) + "” antes de rodar. " + why;
                        }
                }
            }
            catch { problem = "A configuração do fluxo não pôde ser lida para a prévia."; }
            _state = new State();
            if (problem != null) { _state.Stage = FlowPreviewStage.Unavailable; _state.Notice = problem; }
            else Enter(_state, "", false);
            _initial = _state.Copy();
        }

        internal static Macro ResolveLocalMacro(string file)
        {
            if (Flow.CleanFileName(file) != file || string.IsNullOrEmpty(file)) return null;
            string path;
            if (!MacroLibrary.TryNormalizeLibraryPath(Path.Combine(MacroLibrary.Dir, file), out path) || !File.Exists(path)) return null;
            try { return Macro.Load(path); } catch { return null; }
        }

        internal string Name { get { return _flow == null ? "Fluxo" : _flow.Name; } }
        internal string RunLimitText { get { return _flow != null && _flow.LoopMode == "time" ? "Limite da rodada: " + _flow.MaxMinutes + " min (não cronometra aqui)." : "Rodada até parar; nenhum tempo real é contado aqui."; } }
        internal FlowPreviewStage Stage { get { return _state.Stage; } }
        internal string NodeId { get { return _state.Node; } }
        internal string ReactionId { get { return _state.Reaction; } }
        internal bool CanPrevious { get { return _history.Count > 0; } }
        internal int HistoryCount { get { return _history.Count; } }
        internal bool CanNext { get { return Stage != FlowPreviewStage.Waiting && Stage != FlowPreviewStage.Stopped && Stage != FlowPreviewStage.Unavailable; } }
        internal bool CanCycle { get { return Stage == FlowPreviewStage.Waiting && !IsWatch && !Once && !Recovery; } }
        internal bool Recovery { get { return _state.Recovery; } }
        private FlowNode Node { get { return _flow == null ? null : _flow.FindNode(_state.Node); } }
        private bool IsWatch { get { var n = Node; return n != null && n.IsWatch; } }
        private bool Once { get { var n = Node; return n == null ? _flow != null && _flow.MainOnce : n.Once; } }
        private string MacroFile { get { var n = Node; return n == null ? _flow == null ? "" : _flow.Main : n.Macro; } }
        private Reaction CurrentReaction { get { return _flow == null ? null : _flow.FindReaction(_state.Reaction); } }
        internal string ContextName { get { return NodeName(_state.Node); } }
        private string NodeName(string id)
        {
            if (_flow == null) return "Fluxo";
            var n = _flow.FindNode(id);
            if (n != null && n.IsWatch) return "Espera a próxima tela";
            var m = MacroOf(n == null ? _flow.Main : n.Macro);
            return m == null || m.Name.Length == 0 ? "Macro a escolher" : m.Name;
        }
        internal FlowPreviewMacro DisplayMacro
        {
            get
            {
                var r = CurrentReaction;
                if (Stage == FlowPreviewStage.Action && r != null && r.Act == "macro") return MacroOf(r.Macro);
                return Stage == FlowPreviewStage.Macro ? MacroOf(MacroFile) : null;
            }
        }
        private FlowPreviewMacro MacroOf(string file) { FlowPreviewMacro m; return _macros.TryGetValue(file ?? "", out m) ? m : null; }
        internal string Title
        {
            get
            {
                var r = CurrentReaction;
                switch (Stage)
                {
                    case FlowPreviewStage.Macro: return "Macro · " + ContextName;
                    case FlowPreviewStage.Waiting: return "O que aparece agora?";
                    case FlowPreviewStage.Trigger: return "Se aparecer · " + ReactionName(r);
                    case FlowPreviewStage.Action: return "Ação · " + ReactionName(r);
                    case FlowPreviewStage.Destination: return "Depois da reação";
                    case FlowPreviewStage.Stopped: return "Fim deste caminho";
                    default: return "Prévia indisponível neste ponto";
                }
            }
        }
        private string ReactionName(Reaction r) { return r == null || _flow == null ? "Reação" : _flow.DisplayNameOf(r); }
        internal string Detail
        {
            get
            {
                var r = CurrentReaction;
                if (Stage == FlowPreviewStage.Unavailable || Stage == FlowPreviewStage.Stopped) return _state.Notice;
                if (Stage == FlowPreviewStage.Macro)
                    return (_state.ArrivalNote.Length > 0 ? _state.ArrivalNote + "\r\n" : "") + (_state.Notice.Length > 0 ? _state.Notice + "\r\n" : "") +
                           (Once ? "Roda uma vez; depois aguarda as reações." : "Repete até uma reação mudar o caminho.") +
                           "\r\nOs passos abaixo são a configuração, não uma cena reconstruída do jogo.";
                if (Stage == FlowPreviewStage.Waiting)
                    return (IsWatch ? "Nenhum macro roda nesta etapa." : Once && _state.Completed ? "O macro terminou sua execução única." : "O macro continua repetindo enquanto observa.") +
                           "\r\nEscolha uma ocorrência isolada para explorar. Imagens simultâneas e tempos reais não são simulados." +
                           (Recovery ? "\r\nNa recuperação, as reações que valem em qualquer etapa ficam suspensas." : "");
                if (r == null) return "Reação não disponível.";
                if (Stage == FlowPreviewStage.Trigger)
                    return (r.StallAfterMinutes > 0 ? "Cenário: " + (r.StallAfterMinutes == 1 ? "passou 1 minuto ativo" : "passaram " + r.StallAfterMinutes + " minutos ativos") + " sem progresso e a imagem ensinada apareceu." : "Uma das imagens ensinadas apareceu nesta etapa.") +
                           "\r\nBusca " + (r.Where == "all" ? "na tela toda" : "perto da posição ensinada") + " · mínimo " + r.MinScore + "%" +
                           "\r\nIsto não é uma detecção nem uma aprovação de segurança.";
                if (Stage == FlowPreviewStage.Action)
                {
                    var sb = new StringBuilder();
                    if (r.ActDelayMs > 0) sb.Append("Antes da ação: espera ").Append(WaitText(r.ActDelayMs)).Append(" (abreviada aqui).\r\n");
                    if (r.Act == "none") sb.Append("Não envia clique nem tecla; apenas segue o destino configurado.");
                    else if (r.Act == "macro") sb.Append("Executa uma vez o macro de resposta, temporariamente. Isso não muda sozinho o macro atual.\r\n").Append(MacroOf(r.Macro).Detail);
                    else
                    {
                        sb.Append("Executaria ").Append(Count(r.Clicks.Count, "clique", "cliques")).Append(" na referência ").Append(r.ClickRefW).Append('×').Append(r.ClickRefH).Append(":");
                        for (int i = 0; i < r.Clicks.Count; i++)
                            sb.Append("\r\n").Append(i + 1).Append(". (").Append(r.Clicks[i].X).Append(", ").Append(r.Clicks[i].Y).Append(") · espera ")
                              .Append(WaitText(r.Clicks[i].DelayAfterMs > 0 ? r.Clicks[i].DelayAfterMs : 500));
                        sb.Append("\r\nPontos fora deste recorte não são desenhados sobre a imagem.");
                    }
                    return sb.ToString();
                }
                return DestinationText(r);
            }
        }
        private string DestinationText(Reaction r)
        {
            if (r.Then == "stop") return "Para o fluxo após a ação. Nenhum próximo macro será executado.";
            if (r.Then == "restart") return "Recomeça “" + ContextName + "” do primeiro passo — não volta automaticamente ao Início.";
            if (r.Then == "switch") return "Passa para “" + NodeName(r.Next.Id) + "”.";
            if (r.Then == "back") return "Volta para “" + NodeName(r.BackTo) + "” e começa essa etapa do primeiro passo.";
            if (IsWatch) return "Permanece nesta espera, observando as próximas reações. Nenhum macro será executado.";
            if (Once && _state.Completed) return "Permanece em “" + ContextName + "”, observando as reações. O macro já terminou sua execução única e não será repetido.";
            return "Continua “" + ContextName + "” de onde foi interrompido. Não volta ao Início.";
        }
        internal string ScopeText { get { var r = CurrentReaction; return r == null ? "" : r.Everywhere ? "Reação de qualquer etapa" : "Reação desta etapa"; } }
        internal static string WaitText(int ms) { return (ms / 1000.0).ToString("0.###", CultureInfo.GetCultureInfo("pt-BR")) + " s"; }

        internal ReadOnlyCollection<FlowPreviewChoice> Choices
        {
            get { return ChoicesAt(Stage == FlowPreviewStage.Waiting); }
        }
        private ReadOnlyCollection<FlowPreviewChoice> ChoicesAt(bool show)
        {
            var rows = new List<FlowPreviewChoice>();
            if (_flow == null || !show) return rows.AsReadOnly();
            foreach (var r in FlowScope.In(_flow, NodeId, Recovery)) AddChoice(rows, r);
            return rows.AsReadOnly();
        }

        internal int InactiveCount
        {
            get
            {
                if (_flow == null || Stage == FlowPreviewStage.Unavailable || Stage == FlowPreviewStage.Stopped) return 0;
                int disabled;
                FlowScope.In(_flow, NodeId, Recovery, out disabled);
                var shown = _state.BlockedEntry.Length == 0 ? null : _flow.FindReaction(_state.BlockedEntry);
                if (shown != null && (shown.Off || shown.StallAfterMinutes < 0 || shown.Everywhere) && disabled > 0) disabled--;
                return disabled;
            }
        }
        private void AddChoice(List<FlowPreviewChoice> rows, Reaction r)
        {
            string why = EntryConfigurationProblem(r);
            if (why.Length == 0 && r.StallAfterMinutes > 0 && _state.Recoveries >= _flow.MaxRecoveries)
                why = "O limite de recuperações desta rodada já foi usado.";
            string detail = r.Everywhere ? "Em qualquer etapa · antes das desta" : "Desta etapa";
            if (r.StallAfterMinutes > 0) detail += " · sem progresso por " + r.StallAfterMinutes + " min";
            if (why.Length == 0 && ImageWarning(r.Id).Length > 0) detail += " · " + ImageWarning(r.Id);
            rows.Add(new FlowPreviewChoice(r, ReactionName(r), detail, why));
        }
        private string DestinationProblem(Reaction r)
        {
            if (r.Then != "switch" || r.Next == null || r.Next.IsWatch) return "";
            var dest = MacroOf(r.Next.Macro);
            return dest == null ? "Falta escolher o macro da próxima etapa." : dest.Unavailable;
        }
        // Only dimensions are needed. The pixel limit for storing a guide
        // photo does not limit a game window or an Android display.
        private static Size RecordedViewSize(Macro main)
        {
            if (main == null) return Size.Empty;
            int w = main.WindowWidth, h = main.WindowHeight;
            if (!main.IsDesktop)
            {
                var parts = (main.Resolution ?? "").ToLowerInvariant().Split('x');
                if (parts.Length != 2 || !int.TryParse(parts[0], out w) || !int.TryParse(parts[1], out h)) return Size.Empty;
            }
            return w > 0 && h > 0 && w <= Macro.MaxCoordinate && h <= Macro.MaxCoordinate ? new Size(w, h) : Size.Empty;
        }

        // ImageFind only considers pictures with a compatible aspect ratio.
        // An unknown game size cannot disqualify an otherwise readable image.
        internal int FirstUsableImage(Reaction r)
        {
            int first;
            if (_pictures.TryGetValue(r.Id, out first)) return first;
            first = -1;
            var skipped = new List<string>();
            for (int i = 0; i < r.Images.Count; i++)
            {
                var im = r.Images[i];
                if (!_recordedSize.IsEmpty && im != null && im.RefW > 0 && im.RefH > 0 &&
                    !WindowGeometry.HasCompatibleAspectRatio(new Rectangle(0, 0, im.RefW, im.RefH), new Rectangle(Point.Empty, _recordedSize)))
                {
                    skipped.Add((i + 1).ToString());
                    continue;
                }
                if (first < 0)
                    using (var picture = LoadImage(r, i)) if (picture != null) first = i;
            }
            if (skipped.Count > 0)
                _skippedImages[r.Id] = (skipped.Count == 1 ? "Foto " : "Fotos ") + string.Join(", ", skipped) +
                    (skipped.Count == 1 ? " ignorada" : " ignoradas") + ": a proporção é diferente de " + _recordedSize.Width + "×" + _recordedSize.Height + ".";
            _pictures[r.Id] = first;
            return first;
        }
        internal int DisplayImage(Reaction r) { return Math.Max(0, FirstUsableImage(r)); }
        internal string ImageWarning(string id)
        {
            string warning;
            return _skippedImages.TryGetValue(id, out warning) ? warning : "";
        }
        private static Bitmap LoadImage(Reaction r, int index)
        {
            if (r == null || r.Images == null || index < 0 || index >= r.Images.Count) return null;
            var im = r.Images[index];
            var pixels = im == null ? null : Pixels.FromPngBase64(im.Png, ImageFind.MaxSide);
            return pixels == null || pixels.Width != im.W || pixels.Height != im.H ? null : pixels.ToBitmap();
        }
        internal int ImageCount { get { var r = CurrentReaction; return r == null || r.Images == null ? 0 : r.Images.Count; } }
        internal Bitmap LoadCurrentImage(int index) { return LoadImage(CurrentReaction, index); }
        internal ReadOnlyCollection<Point> ClickPointsOnCrop(int index)
        {
            return CropPoints(Stage == FlowPreviewStage.Action ? CurrentReaction : null, index);
        }

        internal bool Choose(string reactionId)
        {
            if (Stage != FlowPreviewStage.Waiting) return false;
            FlowPreviewChoice chosen = null;
            foreach (var c in Choices) if (c.Id == reactionId && c.Enabled) chosen = c;
            if (chosen == null) return false;
            var next = _state.Copy(); next.Reaction = reactionId; next.Stage = FlowPreviewStage.Trigger;
            Push(next); return true;
        }
        internal bool Next()
        {
            if (!CanNext) return false;
            var next = _state.Copy();
            if (Stage == FlowPreviewStage.Macro) { next.Completed = true; next.Stage = FlowPreviewStage.Waiting; }
            else if (Stage == FlowPreviewStage.Trigger) next.Stage = FlowPreviewStage.Action;
            else if (Stage == FlowPreviewStage.Action) next.Stage = FlowPreviewStage.Destination;
            else if (Stage == FlowPreviewStage.Destination)
            {
                var r = CurrentReaction;
                if (r.Then == "stop") { next.Stage = FlowPreviewStage.Stopped; next.Notice = "A reação “" + ReactionName(r) + "” está configurada para parar o fluxo."; }
                else if (r.Then == "switch")
                {
                    if (r.StallAfterMinutes > 0) { next.Recovery = true; next.Recoveries++; }
                    Enter(next, r.Next.Id, true, r.StallAfterMinutes == 0);
                }
                else if (r.Then == "restart") Enter(next, _state.Node, true);
                else if (r.Then == "back") { next.Recovery = false; Enter(next, r.BackTo ?? "", true, true); }
                else { next.Stage = FlowPreviewStage.Waiting; next.Reaction = ""; next.Notice = ""; }
            }
            Push(next); return true;
        }
        private void Enter(State state, string id, bool arrival, bool waitForClear = false)
        {
            state.WaitForClear = waitForClear;
            state.KeepStageSelection = false;
            state.Node = id ?? ""; state.Reaction = ""; state.Completed = false; state.Arrival = arrival;
            state.BlockedEntry = state.BlockedReason = ""; state.ArrivalNote = "";
            var n = _flow.FindNode(state.Node);
            if (n != null && n.IsWatch) { state.Stage = FlowPreviewStage.Waiting; state.Notice = ""; return; }
            var m = MacroOf(n == null ? _flow.Main : n.Macro);
            if (m == null || m.Unavailable.Length > 0)
            { state.Stage = FlowPreviewStage.Unavailable; state.Notice = m == null ? "Escolha um macro para esta etapa." : m.Unavailable; return; }
            state.Stage = FlowPreviewStage.Macro;
            int wait = n == null ? _flow.MainArriveMs : n.ArriveMs;
            state.Notice = "";
            state.ArrivalNote = arrival && wait > 0 ? "Espera ao chegar: " + WaitText(wait) + " (abreviada na prévia)." : "";
        }
        internal bool Previous()
        {
            if (_history.Count == 0) return false;
            _state = _history[_history.Count - 1]; _history.RemoveAt(_history.Count - 1); return true;
        }
        internal void Restart() { _state = _initial.Copy(); _history.Clear(); }
        internal bool AnotherCycle()
        {
            if (!CanCycle) return false;
            var next = _state.Copy(); Enter(next, _state.Node, false); Push(next); return true;
        }
        private void Push(State next)
        {
            _history.Add(_state);
            if (_history.Count > HistoryLimit) _history.RemoveAt(0);
            _state = next;
        }

        // 3.5.13: one decision per context. Selection is not a simulated
        // detection and does not complete a macro or consume navigation history.
        // The legacy staged API above remains available to its model tests.
        internal ReadOnlyCollection<FlowPreviewChoice> GuidedChoices
        {
            get
            {
                var choices = ChoicesAt(Stage != FlowPreviewStage.Unavailable && Stage != FlowPreviewStage.Stopped);
                if (_flow == null || _state.BlockedEntry.Length == 0 || Stage == FlowPreviewStage.Unavailable || Stage == FlowPreviewStage.Stopped) return choices;
                foreach (var choice in choices) if (choice.Id == _state.BlockedEntry) return choices;
                // Normally an Off reaction is hidden. A return from editing
                // exposes the blocked entrance once, disabled but selectable,
                // so the person can understand and edit that exact entrance.
                var blocked = _flow.FindReaction(_state.BlockedEntry);
                if (blocked == null) return choices;
                var rows = new List<FlowPreviewChoice>(choices);
                rows.Add(new FlowPreviewChoice(blocked, ReactionName(blocked), "Entrada indisponível", _state.BlockedReason));
                return rows.AsReadOnly();
            }
        }
        private FlowPreviewChoice GuidedSelectedChoice
        {
            get { foreach (var c in GuidedChoices) if (c.Id == ReactionId) return c; return null; }
        }
        internal bool GuidedChoose(string reactionId)
        {
            foreach (var c in GuidedChoices)
                if (c.Id == reactionId) { _state = _state.Copy(); _state.Reaction = reactionId; _state.KeepStageSelection = false; return true; }
            return false;
        }
        internal bool KeepStageSelection { get { return _state.KeepStageSelection; } }
        internal bool GuidedCanAdvance { get { var c = GuidedSelectedChoice; return c != null && c.Enabled; } }
        internal string GuidedUnavailable
        {
            get
            {
                if (Stage == FlowPreviewStage.Unavailable) return _state.Notice;
                var c = GuidedSelectedChoice; return c == null ? "" : c.Unavailable;
            }
        }
        // A reaction that needs a look before the flow runs ("" none).
        internal string StartWarning { get { return _startWarning ?? ""; } }
        internal string GuidedNotice { get { return _state.Notice.Length > 0 ? _state.Notice : _startWarning ?? ""; } }
        internal string GuidedArrivalText
        {
            get
            {
                if (_flow == null || IsWatch || Stage == FlowPreviewStage.Stopped || Stage == FlowPreviewStage.Unavailable) return "";
                var n = Node; int wait = n == null ? _flow.MainArriveMs : n.ArriveMs;
                if (wait <= 0) return "";
                return _state.Arrival ? "Ao chegar: espera " + WaitText(wait) + " antes do primeiro passo." :
                    n == null ? "Ao voltar por reação: " + WaitText(wait) + ". Não espera no começo do fluxo nem entre as voltas." :
                    "Ao entrar ou recomeçar por reação: " + WaitText(wait) + ". Não espera entre as voltas.";
            }
        }
        internal FlowPreviewMacro GuidedMacro { get { return IsWatch || Stage == FlowPreviewStage.Stopped || _flow == null ? null : MacroOf(MacroFile); } }
        internal FlowPreviewMacro GuidedResponseMacro
        { get { var r = CurrentReaction; return r != null && r.Act == "macro" ? MacroOf(r.Macro) : null; } }
        internal string GuidedNowText
        {
            get
            {
                if (Stage == FlowPreviewStage.Unavailable || Stage == FlowPreviewStage.Stopped) return _state.Notice;
                string text = IsWatch ? "Aguarda as reações desta etapa sem rodar um macro." :
                    Once ? (_state.Completed ? "Terminou sua execução única e continua aguardando as reações." :
                        "Executa uma vez e observa as reações durante o macro. Ao terminar, continua aguardando.") :
                        "Repete o macro e observa as reações. Uma delas pode mudar a etapa.";
                if (Recovery) text += "\r\nDurante a recuperação, as reações que valem em qualquer etapa ficam suspensas.";
                return text;
            }
        }
        internal string GuidedTriggerText
        {
            get
            {
                var r = CurrentReaction; if (r == null) return "Selecione uma reação para explorar esse caminho.";
                string text = r.StallAfterMinutes > 0 ?
                    "Após " + Count(r.StallAfterMinutes, "minuto ativo", "minutos ativos") + " sem progresso, reconhece " + (r.Images.Count == 1 ? "a imagem ensinada" : "uma das imagens ensinadas") + " para iniciar a recuperação." :
                    (r.Images.Count == 1 ? "Reconhece a imagem ensinada para “" : "Reconhece uma das " + r.Images.Count + " imagens ensinadas para “") + ReactionName(r) + "”.";
                text += "\r\nBusca " + (r.Where == "all" ? "na tela toda" : "perto da posição ensinada") + " · mínimo " + r.MinScore + "%.";
                if (ImageWarning(r.Id).Length > 0) text += "\r\n" + ImageWarning(r.Id);
                if (r.StallAfterMinutes > 0)
                    text += "\r\nRecuperação: até " + r.RecoveryMaxMinutes + " min; limite de " + _flow.MaxRecoveries + " por rodada. A volta precisa reconhecer a etapa 1.";
                return text;
            }
        }
        internal string GuidedActionText
        {
            get
            {
                var r = CurrentReaction; if (r == null) return "";
                var sb = new StringBuilder();
                if (r.ActDelayMs > 0) sb.Append("Espera ").Append(WaitText(r.ActDelayMs)).Append(" antes da ação.\r\n");
                if (r.Act == "none") sb.Append("Não envia clique nem tecla. Apenas segue o destino configurado.");
                else if (r.Act == "macro")
                {
                    var m = MacroOf(r.Macro);
                    sb.Append("Executa uma vez “").Append(m == null ? Path.GetFileNameWithoutExtension(r.Macro) : m.Name)
                      .Append("” como resposta. Isso não troca a etapa em que o fluxo está.");
                    if (m == null || m.Unavailable.Length > 0) sb.Append("\r\n").Append(m == null ? "Macro de resposta ausente." : m.Unavailable);
                }
                else
                {
                    sb.Append(Count(r.Clicks.Count, "clique", "cliques")).Append(" na referência ").Append(r.ClickRefW).Append('×').Append(r.ClickRefH).Append(":");
                    for (int i = 0; i < r.Clicks.Count; i++)
                        sb.Append("\r\n").Append(i + 1).Append(". (").Append(r.Clicks[i].X).Append(", ").Append(r.Clicks[i].Y).Append(") · espera ")
                          .Append(WaitText(r.Clicks[i].DelayAfterMs > 0 ? r.Clicks[i].DelayAfterMs : 500));
                    sb.Append("\r\nSomente pontos dentro deste recorte e da mesma referência aparecem na imagem.");
                }
                return sb.ToString();
            }
        }
        internal string GuidedDestinationText
        {
            get
            {
                var r = CurrentReaction; if (r == null) return "";
                if (r.Then == "continue" && Once && !_state.Completed)
                    return "Retoma “" + ContextName + "” de onde foi interrompido. Se a execução única já terminou, continua aguardando. Não reinicia o macro.";
                string text = DestinationText(r);
                if (r.Then == "switch" || r.Then == "back" || r.Then == "restart")
                {
                    string id = r.Then == "switch" ? r.Next.Id : r.Then == "back" ? r.BackTo : NodeId;
                    var n = _flow.FindNode(id); int wait = n == null ? _flow.MainArriveMs : n.ArriveMs;
                    if ((n == null || !n.IsWatch) && wait > 0) text += " Espera " + WaitText(wait) + " ao chegar, antes do primeiro passo.";
                }
                return text;
            }
        }
        internal string GuidedRulesText
        {
            get
            {
                return "Esta prévia só lê o fluxo: não olha a tela e não envia comandos. " +
                    "A escolha representa uma possibilidade, não comprova que a reação esteja liberada no jogo. " +
                    "Na execução, as reações gerais têm prioridade, respeitando exceções, o próprio ramo e a recuperação. " +
                    "Na execução existem confirmações visuais e regras de rearme; reações comuns podem ser liberadas quando a imagem desaparece ou quando vence o prazo de rearme. " +
                    "A recuperação tem regras próprias de confirmação. Tempos, prioridade entre imagens simultâneas e sucesso das ações não são simulados aqui.";
            }
        }
        internal string GuidedNextText { get { var r = CurrentReaction; return r != null && r.Then == "continue" ? "Ver a retomada" : "Seguir este caminho"; } }
        internal string GuidedChoiceSummary(string reactionId)
        {
            var r = _flow == null ? null : _flow.FindReaction(reactionId); if (r == null) return "";
            string action = r.Act == "macro" ? "Executa “" + (MacroOf(r.Macro) == null ? Path.GetFileNameWithoutExtension(r.Macro) : MacroOf(r.Macro).Name) + "”" :
                r.Act == "none" ? "Só observa" : Count(r.Clicks.Count, "clique", "cliques");
            string after = r.Then == "switch" ? "vai para “" + NodeName(r.Next.Id) + "”" :
                r.Then == "back" ? "volta a “" + NodeName(r.BackTo) + "”" :
                r.Then == "restart" ? "recomeça esta etapa" : r.Then == "stop" ? "para o fluxo" : "continua nesta etapa";
            return action + " → " + after;
        }
        internal int GuidedImageCount { get { return ImageCount; } }
        internal int ChoiceImageCount(string reactionId)
        { var r = _flow == null ? null : _flow.FindReaction(reactionId); return r == null || r.Images == null ? 0 : r.Images.Count; }
        internal Bitmap LoadChoiceImage(string reactionId, int index)
        { return LoadImage(_flow == null ? null : _flow.FindReaction(reactionId), index); }
        internal ReadOnlyCollection<Point> GuidedClickPointsOnCrop(int index)
        {
            return CropPoints(CurrentReaction, index);
        }
        internal static ReadOnlyCollection<Point> CropPoints(Reaction r, int index)
        {
            var points = new List<Point>();
            if (r == null || r.Act != "clicks" || index < 0 || index >= r.Images.Count) return points.AsReadOnly();
            var im = r.Images[index];
            if (r.ClickRefW != im.RefW || r.ClickRefH != im.RefH) return points.AsReadOnly();
            foreach (var c in r.Clicks)
                if (c.X >= im.X && c.Y >= im.Y && c.X < im.X + im.W && c.Y < im.Y + im.H)
                    points.Add(new Point(c.X - im.X, c.Y - im.Y));
            return points.AsReadOnly();
        }
        internal bool GuidedAdvance()
        {
            if (!GuidedCanAdvance) return false;
            var r = CurrentReaction; var next = _state.Copy();
            next.BlockedEntry = next.BlockedReason = "";
            if (r.Then == "stop")
            { next.Stage = FlowPreviewStage.Stopped; next.Notice = "A reação “" + ReactionName(r) + "” está configurada para parar o fluxo após a ação."; }
            else if (r.Then == "switch")
            {
                if (r.StallAfterMinutes > 0) { next.Recovery = true; next.Recoveries++; }
                Enter(next, r.Next.Id, true, r.StallAfterMinutes == 0);
            }
            else if (r.Then == "restart") Enter(next, NodeId, true);
            else if (r.Then == "back") { next.Recovery = false; Enter(next, r.BackTo, true, true); }
            else
            {
                next.Stage = IsWatch || _state.Completed ? FlowPreviewStage.Waiting : FlowPreviewStage.Macro;
                next.Reaction = ""; next.Arrival = next.WaitForClear = false;
                next.Notice = "Retomada de “" + ContextName + "”: " + GuidedDestinationText;
            }
            Push(next); return true;
        }

        // ---- 3.5.15: what the Prévia's parts say ----

        internal static string Count(int n, string one, string many) { return n == 1 ? "1 " + one : n + " " + many; }

        // The way explored: each box entered, and the reaction that led there.
        internal ReadOnlyCollection<FlowPreviewStop> Trail
        {
            get
            {
                var all = new List<State>(_history); all.Add(_state);
                var rows = new List<FlowPreviewStop>();
                for (int i = 0; i < all.Count; i++)
                {
                    var via = i == 0 || _flow == null ? null : _flow.FindReaction(all[i - 1].Reaction);
                    rows.Add(new FlowPreviewStop(all[i].Node, NodeName(all[i].Node), via == null ? "" : ReactionName(via), via == null ? "" : via.Id));
                }
                return rows.AsReadOnly();
            }
        }

        // Back to the box `index` of the trail, with the reaction that was
        // chosen there still chosen (the way taken stays visible).
        internal bool BackTo(int index)
        {
            if (index < 0 || index >= _history.Count) return false;
            _state = _history[index];
            _history.RemoveRange(index, _history.Count - index);
            return true;
        }

        // 3.6: the reactions followed from the start, in order; null when the
        // oldest ones are no longer kept.
        internal List<string> Way
        {
            get
            {
                if (_history.Count >= HistoryLimit) return null;
                var ids = new List<string>();
                foreach (var s in _history) ids.Add(s.Reaction);
                return ids;
            }
        }

        // 3.6: the same way again (the flow may have changed since), as far as
        // it still goes. True when all of it does.
        internal bool Replay(IList<string> way)
        {
            Restart();
            if (_flow == null || way == null) return false;
            foreach (var id in way)
                if (!GuidedChoose(id) || !GuidedAdvance()) return false;
            return true;
        }

        internal bool ContextIsWatch { get { return IsWatch; } }
        // It got here by a reaction (its wait on arriving counts).
        internal bool ContextArrived { get { return _state.Arrival; } }
        internal bool ContextOnce { get { return Once; } }

        // "primeiro macro", "caixa · entra pelo Passo 1", "espera · entra pelo Passo 3".
        internal string ContextKind
        {
            get
            {
                if (_flow == null) return "";
                var n = Node;
                if (n == null) return "primeiro macro";
                var into = _flow.ReactionInto(n.Id);
                return (n.IsWatch ? "espera" : "etapa") + (into == null ? "" : " · entrada por " + ReactionName(into));
            }
        }

        // "6 s ao chegar" (a box), "6 s ao voltar por reação" (the main); "" none.
        internal string ContextWaitText
        {
            get
            {
                if (_flow == null || IsWatch) return "";
                var n = Node; int wait = n == null ? _flow.MainArriveMs : n.ArriveMs;
                return wait <= 0 ? "" : WaitText(wait) + (n == null ? " ao voltar por reação" : " ao chegar");
            }
        }

        // The Agora card's sentence: how the box runs and what it waits for.
        internal string ContextSay
        {
            get
            {
                if (Stage == FlowPreviewStage.Unavailable || Stage == FlowPreviewStage.Stopped) return _state.Notice;
                bool active = false;
                foreach (var c in GuidedChoices) if (c.Enabled) { active = true; break; }
                if (!active)
                    return IsWatch ? "Não há reação disponível para sair desta espera." :
                        Once ? "Roda uma vez e fica à espera, sem reação disponível." : "O macro repete sem reação disponível.";
                string text = GuidedNowText;
                if (_state.WaitForClear)
                    text += _flow.ActiveGuardUsed
                        ? " As reações locais aguardam duas leituras sem a imagem anterior."
                        : " Se a imagem anterior continuar visível, as reações locais podem esperar até 10 s.";
                return text;
            }
        }

        // A reaction of the session's copy (for its pictures; read only).
        internal Reaction ReactionOf(string id) { return _flow == null ? null : _flow.FindReaction(id); }
        internal string ReactionNameOf(string id) { var r = ReactionOf(id); return r == null ? "" : ReactionName(r); }

        // What it does, in the tile's words: the macro's name, "1 clique", "só olha".
        internal string ChoiceActText(string id)
        {
            var r = ReactionOf(id); if (r == null) return "";
            if (r.Act == "macro") { var m = MacroOf(r.Macro); return m == null ? Path.GetFileNameWithoutExtension(r.Macro) : m.Name; }
            return r.Act == "none" ? "só olha" : Count(r.Clicks.Count, "clique", "cliques");
        }

        // And under it, in the Faz block: the macro's steps, where it clicks.
        internal string ChoiceActSub(string id)
        {
            var r = ReactionOf(id); if (r == null) return "";
            string wait = r.ActDelayMs > 0 ? "espera " + WaitText(r.ActDelayMs) + " antes · " : "";
            if (r.Act == "macro")
            {
                var m = MacroOf(r.Macro);
                return wait + (m == null ? "macro ausente" : m.Unavailable.Length > 0 ? m.Unavailable : m.SummaryText + ", uma vez");
            }
            if (r.Act == "none") return wait + "não envia nada ao jogo";
            return wait + (r.Where == "all" ? "posição fixa, mesmo se a imagem mudar de lugar" :
                r.Clicks.Count == 1 ? "no ponto gravado" : "nos pontos gravados, em ordem");
        }

        // "precisão 85% · perto do lugar".
        internal string ChoiceWhereText(string id)
        {
            var r = ReactionOf(id); if (r == null) return "";
            if (r.StallAfterMinutes > 0) return r.StallAfterMinutes + " min sem progresso · até " + r.RecoveryMaxMinutes + " min para voltar";
            return "mínimo " + r.MinScore + "% · " + (r.Where == "all" ? "tela toda" : "perto do recorte") +
                   (r.Images.Count > 1 ? " · " + r.Images.Count + " imagens" + (ImageWarning(id).Length > 0 ? "" : " (vale qualquer uma)") : "");
        }

        // Where it leads, in the tile's words: a box's name, "continua aqui"...
        internal string ChoiceDestText(string id)
        {
            var r = ReactionOf(id); if (r == null) return "";
            if (r.Then == "switch") return r.Next == null ? "outra etapa" : NodeName(r.Next.Id);
            if (r.Then == "back") return "volta a " + NodeName(r.BackTo);
            if (r.Then == "restart") return "recomeça aqui";
            if (r.Then == "stop") return "para o fluxo";
            return IsWatch ? "continua esperando" : "continua aqui";
        }

        // A step of the flow's line ("Passo 2"): the way the Prévia offers first.
        internal bool IsLineStep(string id)
        {
            var r = ReactionOf(id);
            return r != null && _flow.Line(true).NumberOf(r) > 0;
        }

        // Whether following it shows another box (Seguir).
        internal bool ChoiceLeads(string id)
        {
            var r = ReactionOf(id);
            return r != null && (r.Then == "switch" || r.Then == "back" || r.Then == "restart");
        }

        // The Depois block: where it goes, how that box runs and its wait.
        internal FlowPreviewAfter AfterOf(string id)
        {
            var a = new FlowPreviewAfter();
            var r = ReactionOf(id); if (r == null || _flow == null) return a;
            if (r.Then == "stop") { a.Kind = "stop"; a.Title = "Para o fluxo"; a.Detail = "Depois da ação, nada mais roda."; return a; }
            if (r.Then == "continue")
            {
                a.Kind = "stay"; a.Title = "Continua em " + ContextName;
                a.Detail = IsWatch ? "Continua esperando as reações daqui." : Once ? "Retoma de onde parou; se já rodou, só continua olhando." : "Retoma o macro de onde parou.";
                return a;
            }
            string target = r.Then == "switch" ? (r.Next == null ? "" : r.Next.Id) : r.Then == "back" ? r.BackTo ?? "" : NodeId;
            var n = _flow.FindNode(target);
            a.Kind = "go"; a.NodeId = target;
            a.Title = (r.Then == "back" ? "Volta a " : r.Then == "restart" ? "Recomeça " : "") + NodeName(target);
            a.Watch = n != null && n.IsWatch;
            a.Once = n == null ? _flow.MainOnce : n.Once;
            a.Mode = a.Watch ? "só espera" : a.Once ? "1× roda uma vez" : "repete";
            int wait = a.Watch ? 0 : n == null ? _flow.MainArriveMs : n.ArriveMs;
            a.Wait = wait > 0 ? WaitText(wait) + " ao chegar" : "";
            return a;
        }

        // A shortcut from the map should preserve the route back. Traverse
        // the same choices as the guided preview, stopping at a blocked edge.
        internal void OpenSelection(string nodeId, string reactionId)
        {
            Restart();
            if (_flow == null || Stage == FlowPreviewStage.Unavailable) return;
            var route = new List<string>();
            if (!FindAncestry(_flow, nodeId, route))
            {
                _state.KeepStageSelection = true;
                _state.Notice = "A etapa escolhida não existe mais. Confira o mapa.";
                return;
            }
            if (!string.IsNullOrEmpty(nodeId)) route.Add(nodeId);
            for (int i = 1; i < route.Count; i++)
            {
                var entry = _flow.ReactionInto(route[i]);
                if (entry == null || !SelectFromMap(entry.Id) || !GuidedAdvance())
                {
                    _state.KeepStageSelection = string.IsNullOrEmpty(ReactionId);
                    _state.Notice = "A prévia parou na entrada desta etapa. " + GuidedUnavailable;
                    return;
                }
            }
            if (string.IsNullOrEmpty(reactionId)) _state.KeepStageSelection = true;
            else if (!SelectFromMap(reactionId))
            {
                _state.KeepStageSelection = true;
                _state.Notice = "A reação escolhida não está mais nesta etapa.";
            }
        }

        private bool SelectFromMap(string id)
        {
            if (GuidedChoose(id)) return true;
            var r = _flow.FindReaction(id);
            if (r == null || (_flow.NodeOf(id) ?? "") != NodeId) return false;
            if (r.Everywhere && !r.Off && r.StallAfterMinutes >= 0)
            {
                // A general reaction can be suspended at the start only.
                // Walk real choices to its nearest available stage so Back
                // still follows the route and no other reaction is selected.
                var path = FlowScope.PathToGlobal(_flow, r, x => EntryConfigurationProblem(x).Length == 0);
                if (path != null)
                {
                    foreach (var step in path)
                        if (!GuidedChoose(step) || !GuidedAdvance()) return false;
                    _state.Notice = "Esta reação não é olhada na primeira etapa. A prévia abriu em “" + ContextName + "”, onde ela vale.";
                    return GuidedChoose(id);
                }
                _state.BlockedReason = "Ela não é olhada na primeira etapa, e nenhuma etapa a que se chega olha para ela.";
            }
            else _state.BlockedReason = EntryConfigurationProblem(r);
            _state.BlockedEntry = id;
            return GuidedChoose(id);
        }

        internal FlowPreviewBookmark CreateBookmark()
        {
            var ancestors = new List<string>();
            FindAncestry(_flow, NodeId, ancestors);
            return new FlowPreviewBookmark(NodeId, ReactionId, ancestors, _state.Arrival, _state.Completed, _state.Recoveries, _state.WaitForClear);
        }
        internal void RestoreBookmark(FlowPreviewBookmark bookmark)
        {
            if (bookmark == null || _flow == null || _initial.Stage == FlowPreviewStage.Unavailable) return;
            string target = bookmark.NodeId;
            bool fallback = target.Length > 0 && _flow.FindNode(target) == null;
            if (fallback)
            {
                target = "";
                for (int i = bookmark.Ancestors.Count - 1; i >= 0; i--)
                    if (bookmark.Ancestors[i].Length == 0 || _flow.FindNode(bookmark.Ancestors[i]) != null)
                    { target = bookmark.Ancestors[i]; break; }
            }
            string forcedReaction = "", entryProblem = "";
            var route = new List<string>(); FindAncestry(_flow, target, route);
            if (target.Length > 0) route.Add(target);
            for (int i = 1; i < route.Count; i++)
            {
                var r = _flow.ReactionInto(route[i]);
                entryProblem = EntryConfigurationProblem(r);
                if (entryProblem.Length > 0)
                {
                    // A still-existing node may be unreachable after editing:
                    // Off, missing/corrupt image, missing response or illegal
                    // recovery. Return BEFORE the first impossible entrance.
                    target = route[i - 1]; forcedReaction = r == null ? "" : r.Id; fallback = true; break;
                }
            }
            var fresh = new State();
            // Derive recovery ownership from the NEW tree rather than trusting
            // a stale flag if editing moved or removed a recovery branch.
            fresh.Recovery = FlowScope.InRecovery(_flow, target);
            fresh.Recoveries = Math.Max(fresh.Recovery ? 1 : 0, Math.Min(bookmark.Recoveries, 5));
            Enter(fresh, target, !fallback && bookmark.Arrival, !fallback && bookmark.WaitForClear);
            fresh.BlockedEntry = forcedReaction; fresh.BlockedReason = entryProblem;
            var targetNode = _flow.FindNode(target);
            if (!fallback && bookmark.Completed && (targetNode == null || !targetNode.IsWatch) && fresh.Stage != FlowPreviewStage.Unavailable)
            { fresh.Completed = true; fresh.Stage = FlowPreviewStage.Waiting; }
            _state = fresh; _history.Clear();
            bool selected = forcedReaction.Length > 0 ? GuidedChoose(forcedReaction) : !fallback && GuidedChoose(bookmark.ReactionId);
            if (!selected && bookmark.ReactionId.Length > 0) _state.KeepStageSelection = true;
            string message = entryProblem.Length > 0 ? "O caminho anterior não está disponível nesta configuração. Voltamos à entrada impedida: " + entryProblem :
                fallback ? "A etapa de antes deixou de existir. A prévia voltou para a mais próxima que ainda existe." :
                bookmark.ReactionId.Length > 0 && !selected ? "A reação de antes não está disponível nesta etapa. Escolha outro caminho." :
                "Prévia atualizada com a configuração salva. O histórico da exploração anterior foi reiniciado.";
            _state.Notice = message + (_state.Notice.Length > 0 ? "\r\n" + _state.Notice : "");
        }
        private string EntryConfigurationProblem(Reaction r)
        {
            if (r == null) return "A reação que trazia até aqui não existe mais.";
            if (r.Off) return "Esta reação está desligada.";
            if (r.StallAfterMinutes < 0) return "Esta recuperação está desligada.";
            string target;
            if (_targetProblems.TryGetValue(r.Id, out target)) return target;
            if (!r.HasImage) return "Falta a foto da tela.";
            if (FirstUsableImage(r) < 0)
                return ImageWarning(r.Id).Length == 0 ? "A foto não pôde ser lida. Tire outra."
                    : ImageWarning(r.Id) + " Nenhuma outra foto serve.";
            if (!r.IsReady) return r.Act == "macro" ? "Falta escolher o macro que ela roda." : "Falta marcar onde clicar.";
            if (r.Act == "macro")
            {
                var m = MacroOf(r.Macro);
                if (m == null || m.Unavailable.Length > 0) return m == null ? "O macro que ela roda não está mais na Biblioteca." : m.Unavailable;
            }
            return r.StallAfterMinutes > 0 ? Flow.RecoveryBranchProblem(r) ?? "" : DestinationProblem(r);
        }
        private static bool FindAncestry(Flow flow, string id, List<string> path)
        {
            path.Add(""); if (flow == null || string.IsNullOrEmpty(id)) return true;
            if (FindAncestryIn(flow.Reactions, id, path, 0)) return true;
            path.Clear(); path.Add(""); return false;
        }
        private static bool FindAncestryIn(List<Reaction> reactions, string id, List<string> path, int depth)
        {
            if (reactions == null || depth > Flow.MaxDepth) return false;
            foreach (var r in reactions)
            {
                if (r == null || r.Then != "switch" || r.Next == null) continue;
                if (r.Next.Id == id) return true;
                path.Add(r.Next.Id);
                if (FindAncestryIn(r.Next.Reactions, id, path, depth + 1)) return true;
                path.RemoveAt(path.Count - 1);
            }
            return false;
        }
    }
}
