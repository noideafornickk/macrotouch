using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.2: the rehearsal of a flow. The main macro plays for real (or the
    // person plays), and each reaction asks the first time it shows up:
    // Enter = certo, Esc = não é isso (off for the rest of the rehearsal),
    // or Ajustar o clique. The record key marks what it let pass. At the end
    // each reaction is marked on the flow (conferida, viu errado) and a
    // summary says what to do next.
    public partial class MainForm
    {
        private Rehearsal _pendingRehearsal;   // asked for, not started yet (the emulator is asked first)
        private Rehearsal _activeRehearsal;    // running now

        private Rehearsal PendingRehearsalFor(int index)
        {
            return _pendingRehearsal != null && _pendingRehearsal.SlotIndex == index ? _pendingRehearsal : null;
        }

        // The start was refused, cancelled or went ahead: nothing is pending
        // for that slot any more (a later Rodar is an ordinary run). A
        // recording asked for it (3.3) goes the same way.
        private void DropPendingRehearsal(int index)
        {
            if (_pendingRehearsal != null && _pendingRehearsal.SlotIndex == index) _pendingRehearsal = null;
            if (_pendingTake != null && _pendingTake.SlotIndex == index) _pendingTake = null;
            SyncPageWait();
        }

        private void StartRehearsal(int index, string flowPath, bool mainPlays)
        {
            if (_pendingTake != null && _pendingTake.SlotIndex == index) _pendingTake = null;
            SyncPageWait();
            _pendingRehearsal = new Rehearsal(this, index, flowPath, mainPlays);
            StartPlaying(index);
        }

        private void BeginRehearsal(Rehearsal r, Slot slot, FlowRun run, Flow flow, Macro main, Func<Rectangle> gameArea)
        {
            if (_activeRehearsal != null) _activeRehearsal.End("Parado", false);
            _activeRehearsal = r;
            r.Begin(slot, run, flow, main, gameArea);
        }

        // The record key while a rehearsal runs: the first press marks what it
        // let pass (the mouse stops, the picture is looked at); pressed again,
        // or while it asks, it is the emergency key as always.
        private bool RehearsalTakesRecordKey()
        {
            if (_activeRehearsal == null) return false;
            // Something else running (the other slot may be driving the
            // mouse): the key keeps its one meaning, stop everything. The
            // bar's "Deixou passar" button still works.
            for (int i = 0; i < 2; i++)
                if (i != _activeRehearsal.SlotIndex && _slots[i].Running) return false;
            return _activeRehearsal.OnRecordKey();
        }

        // A flow's run ended (a rehearsal's too): the log (with what the run
        // said of it: which step, why), the recording's and the rehearsal's
        // end, and the slot they borrowed given back.
        private void OnFlowRunFinished(Slot slot, string reason, bool wasFlow, string detail)
        {
            if (wasFlow) LogLine(slot, "fluxo parou: " + reason + (string.IsNullOrEmpty(detail) ? "" : " · " + detail));
            FlowRunEnded(slot, reason, detail);   // 3.5.8: a plain run's result (rehearsals and recordings have their own)
            int index = Array.IndexOf(_slots, slot);
            bool independent = IsFlowSession(slot);
            var t = _activeTake;
            if (t != null && t.SlotIndex == index) _activeTake = null;
            var r = _activeRehearsal;
            if (r != null && r.SlotIndex == index) _activeRehearsal = null;
            ReturnLoan(false);
            ReturnFlowSession(false);
            if (t != null && t.SlotIndex == index) t.End(reason, detail);
            if (r != null && r.SlotIndex == index) r.End(reason, true);
            if (independent && !_compact && slot.LastResult != null && ReferenceEquals(slot.LastResult, _flowResult) &&
                _activeTake == null && _activeRehearsal == null)
                ShowFlowResultPage();
        }

        bool IPageHost.Rehearse(string flowPath, out string why)
        {
            why = null;
            Flow f = null;
            try { f = Flow.Load(flowPath); } catch (Exception ex) { why = "Não consegui ler o fluxo: " + ex.Message; return false; }
            if (f == null) { why = "Não consegui ler o fluxo."; return false; }
            int ready = ReadyReactions(f);
            if (ready == 0)
            {
                why = f.Reactions.Count == 0
                    ? "Crie ao menos uma reação antes de ensaiar: é ela que o ensaio confere."
                    : "Nenhuma reação está completa (falta a imagem, o clique ou o macro). Complete uma antes de ensaiar.";
                return false;
            }
            if (Probing) { why = "Espere o BlueStacks responder antes de ensaiar."; return false; }
            if (_flowRecord != null) { why = FlowRecordWaits; return false; }
            var probe = new Slot();
            why = LoadFlowInto(probe, flowPath);
            if (why != null) return false;
            int channel = FlowChannelFor(probe.Macro);
            if (channel < 0 || !CanUseInSlot(channel, probe.Macro, probe.Path, out why)) return false;
            int c = AskSheet(RehearsalSheet(f, probe.Macro));
            if (c < 1) return false;
            bool mainPlays = c == 2;
            _rehearseMainPlays = mainPlays;
            return RehearseNow(flowPath, mainPlays, out why);
        }

        private bool _rehearseMainPlays = true;

        // The rehearsal's sheet: who plays, and how the rehearsal asks (3.3.1).
        private SheetInfo RehearsalSheet(Flow f, Macro main)
        {
            var playKey = _settings.PlayKey;
            bool byKey = KeyToStart;
            var info = new SheetInfo
            {
                Title = "Ensaiar no jogo",
                StartCaption = byKey ? "Ir para o jogo" : "Começar o ensaio",
                StartIcon = Icons.Eye,
                FlowName = string.IsNullOrEmpty(f.Name) ? "Fluxo" : f.Name,
                FlowSub = WhereItPlays(main) + " · principal: " + main.Name,
                Tag = "as marcas ficam neste fluxo",
                Lead = "O ensaio roda o fluxo como numa rodada, mas cada reação, na primeira vez que aparece, pausa tudo e pergunta antes de agir.",
                MainTitle = MainButton(main.Name),
                MainText = "O macro principal roda de verdade. Cada reação pergunta antes de agir, na primeira vez.",
                MeText = "Nada é clicado. Você joga com a mão, e o app mostra o que veria e o que faria.",
                MainChosen = _rehearseMainPlays,
                MainNote = byKey ? GoNote(main, "o ensaio") : StartNote(main),
                MeNote = byKey ? "No jogo, aperte " + _settings.RecordKey.Display() + " quando for jogar: o ensaio olha a tela e pergunta quando uma reação aparece."
                               : "Você joga: o ensaio olha a tela e pergunta quando uma reação aparece.",
                StopText = "Para parar: Parar, na faixa, ou",
                StopKey = playKey.Display()
            };
            info.Fact(Icons.Help, "Pergunta na 1ª vez", "Enter: certo · Esc: não é isso");
            info.Fact(Icons.Eye, _settings.RecordKey.Display() + " marca", "o que ele deixou passar");
            info.Fact(Icons.Check, "Marca no fluxo", "conferida ou viu errado");
            return info;
        }

        // The rehearsal uses an independent descriptor on an existing input
        // channel. The Controle choice stays unchanged. False with why: no start.
        private bool RehearseNow(string flowPath, bool mainPlays, out string why)
        {
            why = null;
            GoToPage("controle");
            if (OnPage) { why = "Conclua a edição antes de ensaiar o fluxo."; return false; }
            int channel;
            if (!PrepareFlowSession(flowPath, out channel, out why))
            {
                SetStatus("O ensaio não começou", _theme.Warning);
                lblInfo.Text = why ?? "";
                return false;
            }
            if (OnPage) RegisterHotkeys();
            if (!TryStartFlowAction(channel, delegate { StartRehearsal(channel, flowPath, mainPlays); }, out why)) return false;
            // Refused at once: said on the status line, and the slot given back.
            if (_activeRehearsal == null && PendingRehearsalFor(channel) == null) ReturnFlowSession(false);
            return true;
        }

        // ------------------------------------------------------------------

        private sealed class Rehearsal : IFlowRehearsal
        {
            public readonly int SlotIndex;
            public readonly string FlowPath;
            public readonly bool MainPlays;
            private readonly MainForm _f;
            private Slot _slot;
            private FlowRun _run;
            private string _flowName = "", _mainName = "";
            private bool _desktop;
            private Func<Rectangle> _area;
            private Rectangle _areaCache = Rectangle.Empty;
            private DateTime _areaAt = DateTime.MinValue;
            private RehearsalBar _bar;
            private RehearsalOverlay _overlay;
            private DateTime _began;
            private int _cycles, _top = -1;
            private bool _paused, _ended, _bottom;   // 3.5.4: the top first
            // Where the main macro and the reactions click, as fractions of the
            // game's area (PC only): the bar is placed where it covers none.
            private List<PointF> _clicks = new List<PointF>();
            private bool _coverSaid;
            private int _coveredAfterDrag;
            private FlowLook _lastLook;
            // 3.5: every reaction of the run (the globals, the main's, each
            // branch's), and the macro the flow is in now (null: the main).
            private List<FlowRunReaction> _all = new List<FlowRunReaction>();
            private FlowRunNode _node;
            private Action<FlowRunNode> _onNode;
            private readonly Dictionary<int, Tally> _tally = new Dictionary<int, Tally>();
            private readonly Dictionary<string, Size> _clickRef = new Dictionary<string, Size>();
            private Asking _ask;
            private Missed _missed;
            private Action<FlowLook> _onLooked;
            private Action<FlowRunReaction> _onExpired;
            private Action<FlowRunReaction, string, FlowSeen> _onActed;
            private bool _checkingSize;
            private string _document;
            private Action<int, int[]> _onStack;
            private Action<int, TimeSpan> _onProgress;
            private Action<PlayerState, string> _onState;

            // For the tests: runs on the window's thread right after the run is
            // let go (an answer, or the "deixou passar" closed), before anything
            // else is drawn. Null in the app.
            internal static Action RunLetGoForTests = null;

            private sealed class Tally
            {
                public FlowRunReaction R;
                public int Seen;
                public int Low = 101, High = -1;
                public bool Confirmed, Denied, Pending;
                public List<FlowRunImage> ApprovedImages;
                public string BadPng = "", BadNote = "";
                public int ImagesAdded;
                public bool ClicksAdjusted;

                public void RequireNewProof()
                {
                    ApprovedImages = null;
                    Confirmed = false;
                    Pending = true;
                    Seen = 0;
                    Low = 101;
                    High = -1;
                }
            }

            private sealed class Asking
            {
                public FlowRunReaction R;
                public FlowSeen Seen;
                public FlowLook Look;
                public FlowAnswer Answer = FlowAnswer.Stop;
                public readonly ManualResetEvent Done = new ManualResetEvent(false);
            }

            private sealed class Missed
            {
                public Pixels Picture;
                public Point Origin;
                public List<LookResult> Looks = new List<LookResult>();
                public List<MissedItem> Items = new List<MissedItem>();
                public bool Ready;
            }

            public Rehearsal(MainForm f, int slotIndex, string flowPath, bool mainPlays)
            {
                _f = f;
                SlotIndex = slotIndex;
                FlowPath = flowPath;
                MainPlays = mainPlays;
            }

            // 3.5.1: it waits in the game for the record key (set before Begin);
            // `_going`: that key came (or it never waited).
            public bool ByKey;
            private bool _going;

            // What the bar says while it runs (and, waiting for the key, before).
            private string RunningStatus
            {
                get
                {
                    return MainPlays
                        ? "Deixe rodar. Quando uma reação aparecer pela primeira vez, o ensaio pausa o " + _mainName + " e pergunta antes de agir."
                        : "Jogue normalmente. Quando uma reação aparecer, o ensaio pergunta se é aquela tela. Nada é clicado.";
                }
            }

            private string WaitingStatus
            {
                get
                {
                    return MainPlays
                        ? "Pronto. Aperte " + RecordKey + " no jogo para começar: o " + _mainName + " começa, e o ensaio com ele." +
                          (_desktop ? " Depois, não mexa no mouse: ele é do macro." : "")
                        : "Pronto. Aperte " + RecordKey + " quando for jogar: o ensaio começa na hora.";
                }
            }

            private Tally TallyOf(FlowRunReaction r)
            {
                Tally t;
                if (!_tally.TryGetValue(r.Index, out t)) { t = new Tally { R = r }; _tally[r.Index] = t; }
                return t;
            }

            private string PlayKey { get { return _f._settings.PlayKey.Display(); } }
            private string RecordKey { get { return _f._settings.RecordKey.Display(); } }

            // ---- start and end -------------------------------------------------

            public void Begin(Slot slot, FlowRun run, Flow flow, Macro main, Func<Rectangle> area)
            {
                _slot = slot;
                _run = run;
                _area = area;
                _desktop = main.IsDesktop;
                _flowName = string.IsNullOrEmpty(flow.Name) ? "Fluxo" : flow.Name;
                _mainName = string.IsNullOrEmpty(main.Name) ? "macro principal" : main.Name;
                _began = DateTime.Now;
                _all = run.AllReactions();
                _document = FlowEditHistory.Signature(flow);
                foreach (var r in _all) TallyOf(r);
                foreach (var r in flow.AllReactions())
                    if (r.Act == "clicks" && r.ClickRefW > 0 && r.ClickRefH > 0) _clickRef[r.Id] = new Size(r.ClickRefW, r.ClickRefH);
                _bottom = MainPlays && BarPlacement.ClicksMostlyHigh(main);

                _bar = new RehearsalBar(_f._theme, _f._settings, _flowName, RecordKey, PlayKey);
                _going = !ByKey;
                _bar.MissClicked += delegate
                {
                    // Before the key, nothing ran: nothing was let pass.
                    if (!_going) { _bar.SetStatus("O ensaio ainda não começou: aperte " + RecordKey + " no jogo."); return; }
                    if (_ask == null && _missed == null) OpenMissed();
                };
                _bar.StopClicked += delegate { Stop(); };
                _bar.GoClicked += delegate { Answer(FlowAnswer.Go); };
                _bar.DenyClicked += delegate { Answer(FlowAnswer.Deny); };
                _bar.AdjustClicked += delegate { AdjustClicks(); };
                _bar.AddClicked += delegate { AddToChosen(null); };
                _bar.RecaptureClicked += delegate { Recapture(); };
                _bar.MistakeClicked += delegate { CloseMissed(true, null); };
                _bar.MissedSelectionChanged += delegate { ChosenChanged(); };
                _bar.HeightChanged += delegate { Place(); };
                _overlay = new RehearsalOverlay(_f._theme);
                var made = _overlay.Handle;   // whether Windows leaves it out of captures is known from here
                _clicks = MainPlays ? BarPlacement.ClickFractions(main, flow) : new List<PointF>();

                _onLooked = delegate(FlowLook look) { _f.TryPost(delegate { Looked(look); }); };
                _onExpired = delegate(FlowRunReaction r)
                {
                    _f.TryPost(delegate
                    {
                        if (_ended) return;
                        _bar.SetStatus("Não enviei a resposta de " + r.Name + ". Vou perguntar novamente se ela voltar.");
                    });
                };
                _onActed = delegate(FlowRunReaction r, string what, FlowSeen seen) { _f.TryPost(delegate { Acted(r, what, seen); }); };
                _onStack = delegate(int top, int[] under) { _f.TryPost(delegate { if (!_ended) { _top = top; UpdateChips(); } }); };
                _onProgress = delegate(int cycles, TimeSpan t) { _f.TryPost(delegate { if (!_ended) { _cycles = cycles; UpdateChips(); } }); };
                _onState = delegate(PlayerState st, string msg)
                {
                    _f.TryPost(delegate
                    {
                        if (_ended) return;
                        _paused = st == PlayerState.Paused || st == PlayerState.Countdown;
                        // The key came: the bar says what the rehearsal does now.
                        if (st == PlayerState.Running && !_going) { _going = true; _bar.SetStatus(RunningStatus); }
                        UpdateChips();
                    });
                };
                _onNode = delegate(FlowRunNode n) { _f.TryPost(delegate { if (!_ended) { _node = n != null && n.Parent == null && n.Id.Length == 0 ? null : n; UpdateChips(); } }); };
                slot.Player.FlowNodeChanged += _onNode;
                slot.Player.FlowLooked += _onLooked;
                slot.Player.FlowConfirmationExpired += _onExpired;
                slot.Player.RehearsalActed += _onActed;
                slot.Player.FlowStack += _onStack;
                slot.Player.Progress += _onProgress;
                slot.Player.StateChanged += _onState;

                UpdateScore();
                UpdateChips();
                _bar.SetStatus(_going ? RunningStatus : WaitingStatus);
                _bar.Show();
                Place();
                _f.LogLine(slot, "ensaio: " + (MainPlays ? "o " + _mainName + " joga" : "a pessoa joga") +
                                 (_bar.Excluded ? "" : " · a faixa não pôde ficar fora das fotos da tela (Windows antigo): fica fora do jogo"));
            }

            // `talk`: show the summary (false when another rehearsal took over).
            public void End(string reason, bool talk)
            {
                End(reason, talk, true);
            }

            public void AbortStart() { End("o ensaio não começou", false, false); }

            private void End(string reason, bool talk, bool save)
            {
                if (_ended) return;
                _ended = true;
                if (_slot != null)
                {
                    _slot.Player.FlowLooked -= _onLooked;
                    _slot.Player.FlowConfirmationExpired -= _onExpired;
                    _slot.Player.RehearsalActed -= _onActed;
                    _slot.Player.FlowStack -= _onStack;
                    _slot.Player.Progress -= _onProgress;
                    _slot.Player.StateChanged -= _onState;
                    _slot.Player.FlowNodeChanged -= _onNode;
                }
                if (_ask != null) { _ask.Answer = FlowAnswer.Stop; _ask.Done.Set(); _ask = null; }
                _missed = null;
                // A capture of the rehearsal still open (the run was stopped by
                // the key meanwhile) closes with it.
                if (CaptureSession.Active != null) CaptureSession.Active.Close();
                if (_bar != null) { _bar.CloseForGood(); _bar.Dispose(); _bar = null; }
                if (_overlay != null) { _overlay.Close(); _overlay.Dispose(); _overlay = null; }
                if (_slot == null) return;
                string saveError = null;
                var rows = save ? SaveMarks(out saveError) : new List<RehearsalRow>();
                _f.LogLine(_slot, "ensaio terminou: " + reason);
                // The slot the rehearsal borrowed, back as it was before the summary.
                _f.ReturnLoan(false);
                if (!talk || _f._disposedOrClosing || _f._leaving || _f.IsDisposed) return;
                ShowResult(rows, reason, saveError);
            }

            // What this rehearsal vouched for goes into the flow's file, read
            // again first (the rehearsal may have added a picture). The rows of
            // the summary, in the flow's order.
            private List<RehearsalRow> SaveMarks(out string error)
            {
                error = null;
                var rows = new List<RehearsalRow>();
                Flow f = null;
                try
                {
                    f = Flow.Load(FlowPath);
                    if (f != null && FlowEditHistory.Signature(f) != _document)
                    {
                        error = "O fluxo mudou fora do ensaio. Mantive o arquivo atual sem aplicar as marcas desta rodada.";
                        return rows;
                    }
                }
                catch (Exception ex) { error = ex.Message; return rows; }
                if (f == null) { error = error ?? "o arquivo do fluxo não pôde ser lido"; return rows; }
                foreach (var t in _tally.Values)
                {
                    var r = f.FindReaction(t.R.Id);
                    if (r == null) continue;
                    if (!t.Denied && !t.Confirmed) continue;
                    string signature = r.SignatureFor(t.R.ResponseVersion, t.R.DestinationVersion);
                    r.MarkWithSignature(!t.Denied, t.Denied ? t.BadNote : NoteOf(t), signature);
                    if (t.Denied) r.BadImage = t.BadPng ?? "";
                }
                f.LastRehearsal = DateTime.Now.ToString("dd/MM HH:mm");
                try { FlowLibrary.SaveOver(f, FlowPath); }
                catch (Exception ex) { error = ex.Message; }
                // 3.5: in the page's order (the globals first, each branch after
                // the reaction that leads to it), named with the branch.
                var order = FlowsPage.MapOrder(f);
                for (int i = 0; i < order.Count; i++)
                {
                    var r = order[i];
                    Tally t = null;
                    foreach (var x in _tally.Values) if (x.R.Id == r.Id) t = x;
                    if (t == null) continue;   // not in this rehearsal (incomplete or switched off)
                    int number = f.NumberOf(r);
                    string node = BranchOf(f, r);
                    var row = new RehearsalRow { Id = r.Id, Number = number, Order = i, Name = (node.Length > 0 ? node + " · " : "") + f.DisplayNameOf(r) };
                    if (t.Denied) { row.Mark = RowMark.Warn; row.Detail = t.BadNote; }
                    else if (t.Confirmed && !r.IsChecked) { row.Mark = RowMark.Ring; row.Detail = "Confira de novo. O macro mudou ou está indisponível desde o ensaio."; }
                    else if (t.Confirmed) { row.Mark = RowMark.Ok; row.Detail = NoteOf(t); }
                    else if (t.Pending) { row.Mark = RowMark.Ring; row.Detail = "A reação apareceu, mas a resposta não foi concluída nesta configuração. Confira em outro ensaio."; }
                    else
                    {
                        row.Mark = RowMark.Ring;
                        row.Detail = r.IsChecked
                            ? "Não apareceu neste ensaio. Continua conferida de um ensaio anterior."
                            : "Não apareceu neste ensaio. O fluxo roda assim mesmo; ela só fica sem a marca de conferida até aparecer num ensaio.";
                    }
                    rows.Add(row);
                }
                // The problems first, then what did not show, then what is fine.
                rows.Sort(delegate(RehearsalRow a, RehearsalRow b)
                {
                    int ka = a.Mark == RowMark.Warn ? 0 : a.Mark == RowMark.Ring ? 1 : 2;
                    int kb = b.Mark == RowMark.Warn ? 0 : b.Mark == RowMark.Ring ? 1 : 2;
                    return ka != kb ? ka.CompareTo(kb) : a.Order.CompareTo(b.Order);
                });
                return rows;
            }

            // The macro of the branch a reaction lives in ("" the main).
            private static string BranchOf(Flow f, Reaction r)
            {
                string id = f.NodeOf(r.Id);
                return string.IsNullOrEmpty(id) ? "" : FlowsPage.NodeName(f.FindNode(id));
            }

            private string NoteOf(Tally t)
            {
                var sb = new System.Text.StringBuilder();
                sb.Append(t.Seen <= 1 ? "Apareceu 1 vez" : "Apareceu " + t.Seen + " vezes");
                if (t.High >= 0) sb.Append(t.Low == t.High || t.Low > 100 ? " (" + t.High + "%)" : " (" + t.Low + "% a " + t.High + "%)");
                sb.Append(MainPlays ? ". Resposta concluída no ensaio. Confira o resultado no jogo." : ". Você jogou: nada foi clicado.");
                if (t.ImagesAdded > 0) sb.Append(t.ImagesAdded == 1 ? " Ganhou mais uma imagem." : " Ganhou mais " + t.ImagesAdded + " imagens.");
                if (t.ClicksAdjusted) sb.Append(" O clique foi ajustado.");
                return sb.ToString();
            }

            private void ShowResult(List<RehearsalRow> rows, string reason, string saveError)
            {
                var span = DateTime.Now - _began;
                string length = span.TotalMinutes >= 1 ? "Ensaio de " + Math.Max(1, (int)Math.Round(span.TotalMinutes)) + " min" : "Ensaio de " + Math.Max(1, (int)span.TotalSeconds) + " s";
                string who = MainPlays ? " · o " + _mainName + " deu " + (_cycles == 1 ? "1 volta" : _cycles + " voltas") : " · você jogou";
                string ended = reason == "Parado" || string.IsNullOrEmpty(reason) ? "" : " · terminou: " + reason;
                string summary = length + who + ended;
                if (saveError != null) summary += "\nNão consegui guardar as marcas no fluxo: " + saveError;
                string warning = null;
                foreach (var r in rows)
                    if (r.Mark == RowMark.Warn) { warning = "O que viu errado pode agir na hora errada numa rodada de verdade. Ajuste antes de deixar o fluxo sozinho."; break; }
                string choice = null;
                bool wasOpen = _f._dialogOpen;
                _f._dialogOpen = true;
                try
                {
                    using (var d = new RehearsalResultForm(_f._theme, _f._settings, _flowName, summary, rows, warning))
                    {
                        _f.PlaceDialog(d);
                        d.ShowDialog(_f);
                        choice = d.Choice;
                    }
                }
                catch (Exception ex) { _f.lblInfo.Text = "Não consegui mostrar o resultado do ensaio: " + ex.Message; }
                finally { _f._dialogOpen = wasOpen; }
                if (choice == null || _f.IsDisposed) return;
                ActOn(choice);
            }

            // What the result asked for, on the slot that was rehearsed (the
            // other one could be chosen meanwhile: it went there).
            internal void ActOn(string choice)
            {
                if (choice == "again")
                {
                    // Borrowing the slot again, with the same answer.
                    string why;
                    if (!_f.RehearseNow(FlowPath, MainPlays, out why) && why != null)
                    {
                        _f.SetStatus("O ensaio não começou", _f._theme.Warning);
                        _f.lblInfo.Text = why;
                    }
                }
                else if (choice == "run")
                {
                    // A real independent run, with the Controle choice kept.
                    string why;
                    if (!((IPageHost)_f).RunFlow(FlowPath, out why))
                    {
                        _f.SetStatus("O fluxo não começou", _f._theme.Warning);
                        _f.lblInfo.Text = why ?? "";
                    }
                }
                else if (choice == "back") OpenFlowPage(null, false);
                else if (choice.StartsWith("adjust:")) OpenFlowPage(choice.Substring(7), true);
            }

            // The Fluxos page on this flow (and that reaction's editor). A page
            // refused (the other slot runs) leaves nothing armed for later.
            internal void OpenFlowPage(string reactionId, bool edit)
            {
                if (_f._compact && _f.RunningCount == 0) _f.ExitCompact();
                _f.pageFlows.OpenOn(FlowPath, reactionId, edit);
                _f.GoToPage("fluxos");
                if (_f._page != "fluxos") _f.pageFlows.OpenOn(null, null, false);
            }

            private void Stop()
            {
                if (_ended) return;
                _bar.SetStatus("Parando o ensaio...");
                _slot.Player.Stop();
            }

            // ---- what the run says ------------------------------------------------

            private void Looked(FlowLook look)
            {
                if (_ended) return;
                _lastLook = look;
                if (_ask == null && _missed == null) DrawLive(look);
            }

            private void Acted(FlowRunReaction r, string what, FlowSeen seen)
            {
                if (_ended) return;
                var t = TallyOf(r);
                if (what == "fez" || what == "viu")
                {
                    // "Deixou passar" can replace the image list while the
                    // previous answer is finishing. Do not transfer its proof.
                    if (t.ApprovedImages != r.Images || seen.Images != r.Images || seen.Index != r.Index) return;
                    t.Confirmed = true;
                    t.Pending = false;
                    t.Seen++;
                    int score = seen.Score;
                    if (score >= 0) { t.Low = Math.Min(t.Low, score); t.High = Math.Max(t.High, score); }
                    _bar.SetStatus(what == "fez"
                        ? RunName(r) + " apareceu: " + (string.IsNullOrEmpty(r.DoSay) ? "agiu" : r.DoSay) + ThenSay(r) + "."
                        : RunName(r) + " apareceu. Você joga: nada foi clicado" + (r.Then == "switch" || r.Then == "back" ? ThenSay(r) : "") + ".");
                    _f.LogLine(_slot, "ensaio: " + RunName(r) + " apareceu (" + (score >= 0 ? score + "%" : "?") + ") · " + what);
                }
                UpdateScore();
                UpdateChips();
            }

            // The macro that runs where it lives (the one that was running, for a global).
            private string HereOf(FlowRunReaction r)
            {
                if (_run.Globals.Contains(r)) return "o que estava rodando";
                return "o " + (string.IsNullOrEmpty(r.NodeName) ? _mainName : r.NodeName);
            }

            // 3.5: it lives in a "Só olhar": nothing runs there to continue or
            // start again (the flow goes on looking).
            private bool InWatch(FlowRunReaction r)
            {
                // A global continues what was running: nothing, in a "Só olhar".
                if (_run.Globals.Contains(r)) return _node != null && _node.Watch;
                var stack = new Stack<FlowRunNode>();
                foreach (var x in _run.AllReactions()) if (x.Next != null) stack.Push(x.Next);
                while (stack.Count > 0)
                {
                    var n = stack.Pop();
                    if (n.Reactions.Contains(r)) return n.Watch;
                }
                return false;
            }

            private string BackName(FlowRunReaction r) { return r.BackTo != null ? r.BackTo.Name : _mainName; }

            private string ThenSay(FlowRunReaction r)
            {
                if (r.Then == "switch" && r.Next != null) return r.Next.Watch ? "; o fluxo espera a próxima reação" : "; o fluxo passa para o " + r.Next.Name;
                if (r.Then == "back") return "; o fluxo volta ao " + BackName(r) + ", do primeiro passo";
                if (r.Then == "stop") return "; o fluxo para";
                if (InWatch(r)) return "; o fluxo continua esperando";
                return r.Then == "restart" ? "; " + HereOf(r) + " volta do começo" : "; " + HereOf(r) + " continua de onde parou";
            }

            // ---- the question ---------------------------------------------------------

            // Called on the run's thread: the main macro waits for the answer.
            public FlowAnswer FirstTime(FlowRunReaction reaction, FlowSeen seen, FlowLook look, WaitHandle stopped)
            {
                var ask = new Asking { R = reaction, Seen = seen, Look = look };
                if (!_f.TryPost(delegate { ShowAsk(ask); })) return FlowAnswer.Stop;
                int w = WaitHandle.WaitAny(new[] { ask.Done, stopped });
                if (w != 0)
                {
                    _f.TryPost(delegate { if (_ask == ask) { _ask = null; if (_bar != null) _bar.HideAsk(); } });
                    return FlowAnswer.Stop;
                }
                return ask.Answer;
            }

            private void ShowAsk(Asking ask)
            {
                if (_ended || _bar == null) { ask.Answer = FlowAnswer.Stop; ask.Done.Set(); return; }
                // A "deixou passar" opening at the same moment gives way: the
                // question is the run's own pause.
                if (_missed != null) CloseMissed(true, null);
                _ask = ask;
                _lastLook = ask.Look;
                var r = ask.R;
                string head = (string.IsNullOrEmpty(r.NodeName) ? "" : r.NodeName + " · ") + (r.Number > 0 ? r.Number + ". " : "") + r.Name + " apareceu · " + ask.Seen.Score + "% parecida";
                string text = MainPlays ? "Vou " + WhatItDoes(r) + "." : "Você joga: aqui eu " + WhatItWouldDo(r) + ". Nada vai ser clicado.";
                string note = AskNote();
                if (ask.Seen.Partial) note = "Alguns recortes não puderam ser comparados. " + note;
                bool canAdjust = _clickRef.ContainsKey(r.Id) && r.Response != null && r.Response.Count > 0 && ask.Look.Picture != null;
                _bar.ShowAsk(head, text, note, canAdjust, !MainPlays ? "Certo, é esta" : r.Then == "stop" && (r.Response == null || r.Response.Count == 0) ? "Certo, pode parar" : "Certo, pode fazer", r.RecoveryClick);
                DrawAsk(ask);
                UpdateChips();
                Place();
                _f.LogLine(_slot, "ensaio: " + RunName(r) + " apareceu pela primeira vez (" + ask.Seen.Score + "%) · perguntando");
            }

            // Under the question: who waits (in a "Só olhar", nothing runs), and what "Não é isso" does.
            private string AskNote()
            {
                return (!MainPlays ? "" : _node != null && _node.Watch ? "O fluxo espera enquanto você decide. "
                        : "O " + (_node != null ? _node.Name : _mainName) + " espera enquanto você decide. ") +
                       "Não é isso: ela fica desligada até o fim do ensaio, e esta imagem fica guardada para você ajustar.";
            }

            private string WhatItDoes(FlowRunReaction r)
            {
                bool acts = r.Response != null && r.Response.Count > 0;
                string here = HereOf(r).Substring(2);
                string then = r.Then == "switch" && r.Next != null ? (r.Next.Watch ? "esperar a próxima reação" : "passar para o " + r.Next.Name)
                            : r.Then == "back" ? "voltar ao " + BackName(r) + ", do primeiro passo"
                            : r.Then == "stop" ? "parar o fluxo" : InWatch(r) ? "continuar esperando"
                            : r.Then == "restart" ? "começar o " + here + " do começo" : "continuar o " + here + " de onde parou";
                if (!acts) return r.Then == "stop" ? "parar o fluxo. O farm termina aqui" : "não clicar em nada e " + then;
                return (r.DoSay ?? "agir") + " e depois " + then;
            }

            private string WhatItWouldDo(FlowRunReaction r)
            {
                bool acts = r.Response != null && r.Response.Count > 0;
                string here = HereOf(r).Substring(2);
                string then = r.Then == "switch" && r.Next != null ? (r.Next.Watch ? "esperaria a próxima reação" : "passaria para o " + r.Next.Name)
                            : r.Then == "back" ? "voltaria ao " + BackName(r)
                            : r.Then == "stop" ? "pararia o fluxo" : InWatch(r) ? "continuaria esperando"
                            : r.Then == "restart" ? "começaria o " + here + " do começo" : "continuaria o " + here;
                if (!acts) return then;
                string doing = (r.DoSay ?? "agir").Replace("clicar", "clicaria").Replace("rodar", "rodaria");
                return doing + " e depois " + then;
            }

            private void Answer(FlowAnswer a)
            {
                var ask = _ask;
                if (ask == null) return;
                if (_checkingSize && a != FlowAnswer.Stop) return;
                var t = TallyOf(ask.R);
                if (a == FlowAnswer.Go)
                {
                    t.Pending = true;
                    t.ApprovedImages = ask.Seen.Images;
                    _bar.SetStatus(MainPlays ? "Conferindo se " + ask.R.Name + " ainda está na tela…" : "Imagem reconhecida. Você continua jogando.");
                }
                else if (a == FlowAnswer.Deny)
                {
                    t.Denied = true;
                    var where = ask.Seen.Match.IsEmpty ? ask.Seen.Area : ask.Seen.Match;
                    t.BadPng = CropPng(ask.Look.Picture, where);
                    t.BadNote = "Confundiu com a tela das " + DateTime.Now.ToString("HH:mm") + " (" + ask.Seen.Score + "% parecida). " +
                                "Você disse que não era, e ela ficou desligada no resto do ensaio.";
                    _bar.SetStatus(ask.R.Name + " desligada até o fim do ensaio. A imagem em que ela se confundiu fica guardada no fluxo.");
                }
                _f.LogLine(_slot, "ensaio: " + ask.R.Name + " · " + (a == FlowAnswer.Go ? "certo" : a == FlowAnswer.Deny ? "não é isso" : "parar"));
                _ask = null;
                _bar.HideAsk();
                GiveGameTheFront();
                OutlinesOffBeforeRun();
                ask.Answer = a;
                ask.Done.Set();
                if (RunLetGoForTests != null) RunLetGoForTests();
                UpdateScore();
                UpdateChips();
                if (_lastLook != null) DrawLive(_lastLook);
            }

            private bool CheckPictureSize(Size size)
            {
                if (_run.AcceptsSize(size)) return true;
                _slot.StopReason = "Ensaio parado: a resolução do Android mudou";
                _slot.StopInfo = "Mantive a configuração anterior. Confira a resolução e inicie outro ensaio.";
                _bar.SetStatus(_slot.StopReason);
                _slot.Player.Stop();
                return false;
            }

            // A frozen question can stay open through an Android rotation.
            // Read the logical screen again off the UI thread before writing.
            private void CheckSizeThenSave(Func<bool> stillEditing, Action save)
            {
                if (_run.AndroidSize.IsEmpty) { save(); return; }
                if (_checkingSize) return;
                _checkingSize = true;
                _bar.SetStatus("Conferindo a resolução do Android…");
                var view = _slot.Player.View;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Pixels current = null;
                    Point origin;
                    try { if (view == null || !view.Grab(out current, out origin)) current = null; }
                    catch { current = null; }
                    _f.TryPost(delegate
                    {
                        _checkingSize = false;
                        if (_ended || !_slot.Player.IsRunning || !stillEditing()) return;
                        if (current == null) { _bar.SetStatus("Não consegui conferir a resolução. Mantive a configuração anterior."); return; }
                        if (CheckPictureSize(current.Size)) save();
                    });
                });
            }

            // "Ajustar o clique": the picture of the question, frozen, with the
            // clicks where they are; what is saved goes to the flow and to
            // this run at once, and the question stays for the answer.
            private void AdjustClicks()
            {
                var ask = _ask;
                if (ask == null || ask.Look.Picture == null || _checkingSize || !CheckPictureSize(ask.Look.Picture.Size)) return;
                Size refSize;
                if (!_clickRef.TryGetValue(ask.R.Id, out refSize)) return;
                var pic = ask.Look.Picture;
                var start = new List<Point>();
                if (ask.R.Response != null)
                    foreach (var st in ask.R.Response)
                        start.Add(new Point((int)Math.Round(st.X * (double)pic.Width / refSize.Width), (int)Math.Round(st.Y * (double)pic.Height / refSize.Height)));
                var req = new CaptureRequest
                {
                    Title = (ask.R.RecoveryClick ? "Reposicionar clique · " : "Ajustar o clique · ") + ask.R.Name,
                    Owner = ask.R.Name,
                    Purpose = "ajustar o clique, na imagem do ensaio",
                    What = "a tela de " + ask.R.Name,
                    ClicksOnly = true,
                    WantClicks = true,
                    MaxClicks = ask.R.RecoveryClick ? 1 : Flow.MaxClicks,
                    NeedClicks = true,
                    Frozen = pic,
                    StartCut = ask.Seen.Match.IsEmpty ? ask.Seen.Area : ask.Seen.Match,
                    StartClicks = start
                };
                string why;
                CaptureResult res;
                _bar.HoldKeys();
                try { res = _f.RunCapture(req, _slot.Macro, null, out why); }
                finally { if (_bar != null) _bar.ReleaseKeys(); }
                GiveGameTheFront();
                if (_ended || _ask != ask) return;
                if (res == null) { if (why != null) _bar.SetStatus(why); return; }
                var clicks = new List<Point>(res.Clicks);
                if (clicks.Count == 0 || clicks.Count > req.MaxClicks)
                {
                    _bar.SetStatus("Escolha " + (req.MaxClicks == 1 ? "um único clique" : "até " + req.MaxClicks + " cliques") + ". Mantive a configuração anterior.");
                    return;
                }
                CheckSizeThenSave(delegate { return _ask == ask; }, delegate { SaveClicks(ask, refSize, clicks); });
            }

            private void SaveClicks(Asking ask, Size refSize, List<Point> clicks)
            {
                var pic = ask.Look.Picture;
                var id = ask.R.Id;
                var delays = new List<int>();
                string error = ChangeFlow(delegate(Flow f)
                {
                    var r = f.FindReaction(id);
                    if (r == null || r.Act != "clicks") throw new InvalidDataException("Esta reação mudou. Inicie outro ensaio.");
                    var before = r.Clicks;
                    r.Clicks = new List<ReactionClick>();
                    foreach (var p in clicks)
                    {
                        int delay = delays.Count < before.Count ? before[delays.Count].DelayAfterMs : 800;
                        delays.Add(delay > 0 ? delay : 500);
                        r.Clicks.Add(new ReactionClick { X = p.X, Y = p.Y, DelayAfterMs = delay });
                    }
                    r.ClickRefW = pic.Width;
                    r.ClickRefH = pic.Height;
                    r.ClearCheck();
                });
                if (error != null) { _bar.SetStatus("Não consegui guardar o clique no fluxo: " + error); return; }
                // The run's input maps from the size the clicks had when it
                // started: the new points are put in that size.
                var steps = new List<Step>();
                foreach (var p in clicks)
                {
                    int x = (int)Math.Round(p.X * (double)refSize.Width / pic.Width), y = (int)Math.Round(p.Y * (double)refSize.Height / pic.Height);
                    x = Math.Max(0, Math.Min(refSize.Width - 1, x));
                    y = Math.Max(0, Math.Min(refSize.Height - 1, y));
                    steps.Add(new Step { X = x, Y = y, X2 = x, Y2 = y, DelayAfterMs = delays[steps.Count], Source = steps.Count });
                }
                ask.R.Response = steps;
                ask.R.DoSay = steps.Count == 1 ? "clicar em 1 ponto" : "clicar em " + steps.Count + " pontos";
                var tally = TallyOf(ask.R);
                tally.RequireNewProof();
                tally.ClicksAdjusted = true;
                UpdateScore();
                UpdateChips();
                _f.LogLine(_slot, "ensaio: " + ask.R.Name + " · clique ajustado (" + steps.Count + ")");
                ShowAsk(ask);
            }

            // ---- "deixou passar" -----------------------------------------------------

            public bool OnRecordKey()
            {
                if (_ended || _ask != null || _missed != null) return false;
                OpenMissed();
                return true;
            }

            private void OpenMissed()
            {
                if (_ended || _missed != null || _ask != null) return;
                var m = _missed = new Missed();
                _slot.Player.RequestPause();
                _bar.ShowMissedWaiting();
                _bar.SetStatus(MainPlays ? "O " + _mainName + " para no fim do passo de agora. " + RecordKey + " de novo para tudo."
                                         : RecordKey + " de novo para tudo.");
                UpdateChips();
                Place();
                var view = _slot.Player.View;
                var reactions = new List<FlowRunReaction>(_all);
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Pixels pic = null;
                    Point origin = Point.Empty;
                    try { if (view == null || !view.Grab(out pic, out origin)) pic = null; }
                    catch { pic = null; }
                    var looks = new List<LookResult>();
                    if (pic != null)
                        foreach (var r in reactions)
                        {
                            try { looks.Add(Player.LookFor(r, pic, null)); }
                            catch { looks.Add(new LookResult { Unusable = true }); }
                        }
                    _f.TryPost(delegate { ShowMissed(m, pic, origin, looks); });
                });
                _f.LogLine(_slot, "ensaio: deixou passar");
            }

            private void ShowMissed(Missed m, Pixels pic, Point origin, List<LookResult> looks)
            {
                if (_ended || _missed != m) return;
                if (pic == null)
                {
                    _bar.ShowMissed("Não consegui a imagem do jogo agora (ele precisa estar aberto e visível). \"Foi engano\" continua o ensaio; " +
                                    RecordKey + " de novo para tudo.", new List<MissedItem>(), -1, null);
                    Place();
                    return;
                }
                if (!CheckPictureSize(pic.Size)) return;
                m.Picture = pic;
                m.Origin = origin;
                m.Looks = looks;
                m.Ready = true;
                int best = -1;
                for (int i = 0; i < _all.Count && i < looks.Count; i++)
                {
                    var r = _all[i];
                    var l = looks[i];
                    m.Items.Add(new MissedItem { Index = i, Number = r.Number, Name = RunName(r), Score = l.Score, Min = r.MinScore, Found = l.Found, Unusable = l.Unusable });
                    if (!TallyOf(r).Denied && !l.Unusable && (best < 0 || l.Score > looks[best].Score)) best = i;
                }
                if (best < 0 && m.Items.Count > 0) best = 0;
                _bar.ShowMissed("O que ele deixou passar? Escolha a reação que devia ter visto esta imagem.", m.Items, best,
                                "A marca na barra é o mínimo para agir. Juntar esta imagem faz a reação valer para as duas telas.");
                ChosenChanged();
                Place();
            }

            private void ChosenChanged()
            {
                var m = _missed;
                if (m == null || !m.Ready || _bar == null) return;
                int i = _bar.MissedSelection;
                // 3.5.6: the name whole (it was cut at 22 letters).
                bool selected = i >= 0 && i < _all.Count;
                bool replace = selected && _all[i].RecoveryClick;
                bool denied = selected && TallyOf(_all[i]).Denied;
                bool unavailable = selected && (i >= m.Looks.Count || m.Looks[i].Unusable);
                bool partial = selected && !unavailable && m.Looks[i].Partial;
                _bar.SetAddCaption(replace ? "Substituir imagem" : selected ? "Esta também é " + _all[i].Name : "Esta também é ...",
                    replace, denied, unavailable, partial);
                DrawMissed(m, i);
            }

            // Where the chosen reaction's picture is in this frame: where its
            // likeness was best, or where it was cut (scaled to this size).
            private Rectangle CutFor(Missed m, int i)
            {
                if (i < m.Looks.Count && !m.Looks[i].Match.IsEmpty) return m.Looks[i].Match;
                var r = _all[i];
                var images = r.Images;
                if (images == null || images.Count == 0) return Rectangle.Empty;
                var im = images[0];
                double kx = m.Picture.Width / (double)Math.Max(1, im.Ref.Width), ky = m.Picture.Height / (double)Math.Max(1, im.Ref.Height);
                return Rectangle.FromLTRB((int)Math.Round(im.Cut.Left * kx), (int)Math.Round(im.Cut.Top * ky),
                                          (int)Math.Round(im.Cut.Right * kx), (int)Math.Round(im.Cut.Bottom * ky));
            }

            private void AddToChosen(Rectangle? cut)
            {
                var m = _missed;
                if (m == null || !m.Ready || _checkingSize || !CheckPictureSize(m.Picture.Size)) return;
                int i = _bar.MissedSelection;
                if (i < 0 || i >= _all.Count) return;
                var r = _all[i];
                if (TallyOf(r).Denied)
                {
                    _bar.SetStatus("Esta reação foi desligada neste ensaio. Ajuste a imagem na página do fluxo ou inicie outro ensaio.");
                    return;
                }
                string why;
                var image = ReactionForm.ImageFrom(m.Picture, cut ?? CutFor(m, i), out why);
                if (image == null) { _bar.SetStatus(why + " Use \"Capturar de novo\" para recortar à mão."); return; }
                var img = FlowRunReaction.ImageOf(image);
                if (img == null) { _bar.SetStatus("Não consegui ler o recorte. Mantive a imagem anterior."); return; }
                CheckSizeThenSave(delegate { return _missed == m && _bar.MissedSelection == i; }, delegate { SaveImage(r, image, img); });
            }

            private void SaveImage(FlowRunReaction r, ReactionImage image, FlowRunImage img)
            {
                bool full = false;
                var id = r.Id;
                string error = ChangeFlow(delegate(Flow f)
                {
                    var fr = f.FindReaction(id);
                    if (fr == null) throw new InvalidDataException("Esta reação mudou. Inicie outro ensaio.");
                    if (r.RecoveryClick) fr.Images.Clear();
                    if (fr.Images.Count >= Flow.MaxImagesPerReaction) { full = true; return; }
                    fr.Images.Add(image);
                    fr.ClearCheck();
                });
                if (full) { _bar.SetStatus(r.Name + " já tem " + Flow.MaxImagesPerReaction + " imagens. Troque uma na página do fluxo."); return; }
                if (error != null) { _bar.SetStatus("Não consegui guardar a imagem no fluxo: " + error); return; }
                var list = r.RecoveryClick ? new List<FlowRunImage>() : new List<FlowRunImage>(r.Images);
                list.Add(img);
                r.Images = list;   // replace atomically; the new list needs fresh proof
                var t = TallyOf(r);
                t.RequireNewProof();
                if (!r.RecoveryClick) t.ImagesAdded++;
                string change = r.RecoveryClick ? "Imagem substituída" : "Imagem adicionada";
                _f.LogLine(_slot, "ensaio: " + r.Name + " · " + change);
                CloseMissed(true, change + ". Confirme a reação quando aparecer novamente.");
            }

            private void Recapture()
            {
                var m = _missed;
                if (m == null || !m.Ready || _checkingSize) return;
                int i = _bar.MissedSelection;
                if (i < 0 || i >= _all.Count) return;
                var r = _all[i];
                var req = new CaptureRequest
                {
                    Title = "Capturar de novo · " + r.Name,
                    Owner = r.Name,
                    Purpose = "mais uma imagem, da imagem do ensaio",
                    What = "a tela de " + r.Name,
                    Frozen = m.Picture,
                    StartCut = CutFor(m, i)
                };
                string why;
                CaptureResult res;
                _bar.HoldKeys();
                try { res = _f.RunCapture(req, _slot.Macro, null, out why); }
                finally { if (_bar != null) _bar.ReleaseKeys(); }
                if (_ended || _missed != m) return;
                if (res == null) { if (why != null) _bar.SetStatus(why); Place(); return; }
                AddToChosen(res.Cut);
            }

            private void CloseMissed(bool resume, string status)
            {
                if (_missed == null) return;
                _missed = null;
                if (_bar != null)
                {
                    _bar.HideMissed();
                    _bar.SetStatus(status ?? "Foi engano: o ensaio segue.");
                }
                if (resume)
                {
                    GiveGameTheFront();
                    OutlinesOffBeforeRun();
                    _slot.Player.Resume();
                    if (RunLetGoForTests != null) RunLetGoForTests();
                }
                UpdateChips();
                // The still picture never stays over the game.
                if (_lastLook != null) DrawLive(_lastLook);
                else if (_overlay != null) _overlay.Clear();
                Place();
            }

            // ---- the flow's file -------------------------------------------------------

            // Null when saved, else why not.
            private string ChangeFlow(Action<Flow> change)
            {
                try
                {
                    var f = Flow.Load(FlowPath);
                    if (f == null) return "o arquivo do fluxo não pôde ser lido";
                    if (FlowEditHistory.Signature(f) != _document) return "o fluxo mudou fora do ensaio. Inicie outro ensaio.";
                    change(f);
                    foreach (var trigger in f.EnabledReactions())
                    {
                        if (trigger.StallAfterMinutes <= 0) continue;
                        string problem = Flow.RecoveryBranchProblem(trigger);
                        if (problem != null) return problem;
                    }
                    FlowLibrary.SaveOver(f, FlowPath);
                    _document = FlowEditHistory.Signature(f);
                    return null;
                }
                catch (Exception ex) { return ex.Message; }
            }

            // A small copy of what a reaction was confused with, for the page.
            private static string CropPng(Pixels picture, Rectangle where)
            {
                if (picture == null || where.IsEmpty) return "";
                try
                {
                    // Some of the screen around it: what it was, not just the cut.
                    var around = Rectangle.Inflate(where, Math.Max(24, where.Width / 2), Math.Max(24, where.Height / 2));
                    around.Intersect(new Rectangle(0, 0, picture.Width, picture.Height));
                    var px = picture.Crop(around);
                    if (px == null) return "";
                    if (px.Width > 360) px = px.Resize(360, Math.Max(1, px.Height * 360 / px.Width));
                    return px.ToPngBase64();
                }
                catch { return ""; }
            }

            // ---- the bar and the outlines ----------------------------------------------

            private void UpdateScore()
            {
                if (_bar == null) return;
                int ok = 0, bad = 0;
                foreach (var t in _tally.Values) { if (t.Denied) bad++; else if (t.Confirmed) ok++; }
                _bar.SetScore(ok, bad, _all.Count);
            }

            private void UpdateChips()
            {
                if (_bar == null) return;
                var chips = new List<Chip>();
                bool held = _paused || _ask != null || _missed != null;
                // 3.5: the macro the flow is in (a branch's repeats; the main
                // counts its rounds), and the reactions looked for there.
                string here = _node != null ? _node.Name : _mainName;
                string mainText = !MainPlays ? (_node != null ? "Você joga · " + here : "Você joga")
                                : _node != null && _node.Watch ? "Esperando a próxima reação"
                                : held ? here + " · pausado"
                                : _top == -1 ? (_node != null ? here + " · repetindo" : _mainName + " · volta " + (_cycles + 1))
                                : _top >= 0 ? here + " · esperando"
                                : here;
                chips.Add(new Chip { Text = mainText, Active = MainPlays && !held && _top == -1 });
                foreach (var r in WatchedNow())
                {
                    var t = TallyOf(r);
                    chips.Add(new Chip
                    {
                        Number = r.Number,
                        Text = r.Name + (t.Denied ? " · desligada" : ""),
                        Mark = t.Denied ? RowMark.Warn : t.Confirmed ? RowMark.Ok : RowMark.Ring,
                        Active = (_ask != null && _ask.R == r) || (_ask == null && _top == r.Index),
                        Dim = t.Denied
                    });
                }
                _bar.SetChips(chips);
            }

            // Where the game's picture is on the screen now.
            private Rectangle GameArea()
            {
                if (_desktop)
                {
                    WindowGeometrySnapshot g;
                    return _slot.TargetWindow != IntPtr.Zero && WindowGeometry.TryCapture(_slot.TargetWindow, out g) ? g.ClientBounds : Rectangle.Empty;
                }
                // The emulator's window is looked for at most every 2 s.
                if ((DateTime.Now - _areaAt).TotalMilliseconds > 2000)
                {
                    try { _areaCache = _area != null ? _area() : Rectangle.Empty; } catch { _areaCache = Rectangle.Empty; }
                    _areaAt = DateTime.Now;
                }
                return _areaCache;
            }

            private Rectangle ScreenOf(FlowLook look)
            {
                if (look == null) return Rectangle.Empty;
                if (_desktop) return new Rectangle(look.Origin, look.ViewSize);
                return GameArea();
            }

            private void DrawLive(FlowLook look)
            {
                if (_overlay == null || look == null) return;
                // Shown while it runs only when Windows leaves it out of the
                // pictures: otherwise it would be in what the flow compares.
                if (!_overlay.Excluded) { _overlay.Clear(); return; }
                var scene = new OverlayScene { Screen = ScreenOf(look), View = look.ViewSize };
                foreach (var s in look.Seen)
                {
                    var r = RunReaction(s.Index);
                    if (r == null) continue;
                    var t = TallyOf(r);
                    scene.Boxes.Add(new OverlayBox
                    {
                        Area = s.Area,
                        Match = s.Watched && s.Found ? s.Match : Rectangle.Empty,
                        Label = r.Number + " " + r.Name + (t.Denied ? " · desligada" : s.Watched && s.Found ? " · " + s.Score + "%" : ""),
                        Dim = !s.Watched || t.Denied
                    });
                }
                _overlay.Render(scene);
            }

            private void DrawAsk(Asking ask)
            {
                if (_overlay == null) return;
                var look = ask.Look;
                var scene = new OverlayScene { Screen = ScreenOf(look), View = look.ViewSize };
                foreach (var s in look.Seen)
                {
                    var r = RunReaction(s.Index);
                    if (r == null) continue;
                    bool hot = r == ask.R;
                    scene.Boxes.Add(new OverlayBox
                    {
                        Area = hot ? s.Area : Rectangle.Empty,
                        Match = hot ? ask.Seen.Match : Rectangle.Empty,
                        Label = hot ? r.Number + " " + r.Name + " · " + ask.Seen.Score + "%" : "",
                        Hot = hot
                    });
                }
                Size refSize;
                if (_clickRef.TryGetValue(ask.R.Id, out refSize) && ask.R.Response != null)
                    foreach (var st in ask.R.Response)
                        scene.Clicks.Add(new Point((int)Math.Round(st.X * (double)look.ViewSize.Width / refSize.Width),
                                                   (int)Math.Round(st.Y * (double)look.ViewSize.Height / refSize.Height)));
                _overlay.Render(scene);
            }

            private void DrawMissed(Missed m, int chosen)
            {
                if (_overlay == null || m.Picture == null) return;
                var screen = _desktop ? new Rectangle(m.Origin, m.Picture.Size) : GameArea();
                var scene = new OverlayScene { Screen = screen, View = m.Picture.Size, Frozen = m.Picture };
                if (chosen >= 0 && chosen < _all.Count)
                {
                    var r = _all[chosen];
                    bool has = chosen < m.Looks.Count;
                    var l = has ? m.Looks[chosen] : new LookResult();
                    scene.Boxes.Add(new OverlayBox
                    {
                        Area = has ? l.Area : Rectangle.Empty,
                        Match = CutFor(m, chosen),
                        Label = r.Number + " " + r.Name + (has && !l.Unusable ? " · " + l.Score + "%" : " · sem comparação"),
                        Hot = true
                    });
                }
                _overlay.Render(scene);
            }

            private FlowRunReaction RunReaction(int index)
            {
                foreach (var r in _all) if (r.Index == index) return r;
                return null;
            }

            // The reactions looked for where the flow is now: the globals (not
            // inside the branch one of them opened) and the node's own.
            // 3.5.9: the run's own rule (it had a copy of it here).
            private List<FlowRunReaction> WatchedNow() { return Player.WatchedIn(_run, _node); }

            // The bar at the edge of the game with fewer clicks, over the game
            // when Windows leaves it out of the pictures, else beside it.
            private void Place()
            {
                if (_bar == null || _bar.IsDisposed) return;
                var g = GameArea();
                var wa = g.Width > 0 ? Screen.FromRectangle(g).WorkingArea : Screen.FromControl(_f).WorkingArea;
                int margin = _bar.LogicalToDeviceUnits(12);
                int want = Math.Min(_bar.LogicalToDeviceUnits(760), Math.Max(_bar.LogicalToDeviceUnits(560), (g.Width > 0 ? g.Width : wa.Width) - margin * 2));
                want = Math.Min(want, wa.Width);
                if (_bar.Width != want) { _bar.Width = want; _bar.Relayout(); }
                int h = _bar.Height, w = _bar.Width;
                if (_bar.UserPlaced)
                {
                    // Dragged by the person: it stays there (only kept on the
                    // screen as it grows), and says if it still covers clicks.
                    var here = _bar.Bounds;
                    var wh = Screen.FromRectangle(here).WorkingArea;
                    var kept = new Rectangle(Math.Max(wh.Left, Math.Min(wh.Right - w, here.X)), Math.Max(wh.Top, Math.Min(wh.Bottom - h, here.Y)), w, h);
                    if (kept.Location != here.Location) _bar.Location = kept.Location;
                    int still = g.Width > 0 ? Covered(kept, g) : 0;
                    if (still > 0 && _coveredAfterDrag != still)
                    {
                        _coveredAfterDrag = still;
                        _bar.SetStatus("A faixa ainda cobre " + (still == 1 ? "um clique" : still + " cliques") + " do fluxo: um clique nela para o ensaio.");
                    }
                    return;
                }
                if (g.Width <= 0)
                {
                    _bar.Location = BarPlacement.Unknown(new Size(w, h), wa, margin);   // 3.5.4: the top (was the foot)
                    return;
                }
                Rectangle hot = Rectangle.Empty;
                if (_ask != null) hot = ToScreen(_ask.Seen.Match.IsEmpty ? _ask.Seen.Area : _ask.Seen.Match, _ask.Look);
                int bestCovered;
                var best = BarPlacement.Choose(new Size(w, h), g, wa, margin, _bar.Excluded, _bottom, _clicks, hot, out bestCovered);
                _bar.Location = best.Location;
                if (bestCovered > 0 && !_coverSaid)
                {
                    _coverSaid = true;
                    _bar.SetStatus("A faixa cobre " + (bestCovered == 1 ? "um clique" : bestCovered + " cliques") + " do fluxo (não coube em outro lugar). " +
                                   "Arraste-a pela barra de cima para fora do jogo: um clique nela para o ensaio.");
                }
            }

            private Rectangle ToScreen(Rectangle view, FlowLook look)
            {
                var screen = ScreenOf(look);
                if (screen.IsEmpty || look.ViewSize.Width <= 0 || look.ViewSize.Height <= 0) return Rectangle.Empty;
                double kx = screen.Width / (double)look.ViewSize.Width, ky = screen.Height / (double)look.ViewSize.Height;
                return Rectangle.FromLTRB(screen.Left + (int)(view.Left * kx), screen.Top + (int)(view.Top * ky),
                                          screen.Left + (int)(view.Right * kx), screen.Top + (int)(view.Bottom * ky));
            }

            // The run is about to look at the screen again: outlines that
            // Windows does not leave out of captures are gone first (and the
            // compositor has drawn a frame without them).
            private void OutlinesOffBeforeRun()
            {
                if (_overlay == null || _overlay.Excluded) return;
                _overlay.Clear();
                Native.TryDwmFlush();
            }

            private int Covered(Rectangle bar, Rectangle game) { return BarPlacement.Covered(bar, game, _clicks); }

            // After a click on the app's windows (a capture), the game goes
            // back in front: the run pauses while it is not.
            private void GiveGameTheFront()
            {
                if (!_desktop || _slot == null || _slot.TargetWindow == IntPtr.Zero) return;
                var fg = Native.GetForegroundWindow();
                var root = fg == IntPtr.Zero ? IntPtr.Zero : Native.GetAncestor(fg, Native.GA_ROOT);
                if (root == _slot.TargetWindow) return;
                Native.SetForegroundWindow(_slot.TargetWindow);
            }
        }
    }
}
