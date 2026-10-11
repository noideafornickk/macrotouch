using System;
using System.IO;

namespace MacroTouch
{
    public partial class MainForm
    {
        // A flow owns an execution channel, not a Controle choice. Its
        // descriptor uses the channel's existing Player; the choice object
        // stays intact throughout the run, even if the app saves settings.
        private Slot _flowSession, _flowControlChoice, _lastFlowSession;
        private int _flowSessionIndex = -1, _lastFlowSessionIndex = -1, _selectionBeforeFlow;
        private bool _flowStartContext;
        private RoundRecorder _flowStartingRecorder;
        private string _flowStartFailure;

        private Slot ControlChoice(int index)
        {
            return _flowSession != null && index == _flowSessionIndex ? _flowControlChoice : _slots[index];
        }

        private bool IsFlowSession(Slot slot) { return slot != null && ReferenceEquals(slot, _flowSession); }

        private int FlowChannelFor(Macro main)
        {
            for (int i = 0; i < 2; i++)
                if ((i == 0 || ControlChoice(1).Used) && UsesMouse(ControlChoice(i).Macro) == UsesMouse(main) &&
                    (ControlChoice(i).Macro.HasContent || !string.IsNullOrEmpty(ControlChoice(i).Path))) return i;
            for (int i = 0; i < 2; i++)
                if ((i == 0 || ControlChoice(1).Used) && UsesMouse(ControlChoice(i).Macro) == UsesMouse(main)) return i;
            // Both Players already exist. An unused second channel is useful
            // when an emulator is running and the independent PC flow starts.
            return !_slots[0].Running ? 0 : !ControlChoice(1).Used ? 1 : -1;
        }

        private bool PrepareFlowSession(string flowPath, out int index, out string why)
        {
            index = -1;
            why = null;
            if (_flowSession != null) { why = "Pare o fluxo atual antes de iniciar outro."; return false; }
            if (_recording || _flowRecord != null) { why = "Termine a gravação antes de iniciar o fluxo."; return false; }
            if (Probing) { why = "Espere o BlueStacks responder antes de iniciar o fluxo."; return false; }
            var probe = new Slot();
            why = LoadFlowInto(probe, flowPath);
            if (why != null) return false;
            index = FlowChannelFor(probe.Macro);
            if (index < 0 || _slots[index].Running)
            {
                why = "Pare a automação que usa este destino antes de rodar o fluxo.";
                return false;
            }
            if (!CanUseInSlot(index, probe.Macro, probe.Path, out why)) return false;
            if (!EnsureAllSlotsSaved()) { why = "Há alterações do Controle ainda não salvas."; return false; }
            var session = new Slot(_slots[index].Player);
            why = LoadFlowInto(session, flowPath);
            if (why != null) return false;
            _selectionBeforeFlow = _sel;
            _flowSessionIndex = index;
            _flowControlChoice = _slots[index];
            _flowSession = session;
            session.Used = true;
            // A capture job belongs to a channel generation, not merely to
            // its current descriptor. MarkRunStarted advances this inherited
            // value, so an old Controle photo cannot match the new flow.
            session.RunId = _flowControlChoice.RunId;
            _slots[index] = session;
            _sel = index;
            _lastFlowSession = null;
            _lastFlowSessionIndex = -1;
            _flowStartFailure = null;
            return true;
        }

        // Starting owns windows, hotkeys, the awake request and (for a take)
        // a new recorder before Player's thread exists. If any step throws,
        // undo that ownership here rather than waiting for a Finished event
        // that a thread which never started cannot send.
        private bool TryStartFlowAction(int index, Action start, out string why)
        {
            why = null;
            try { start(); }
            catch (Exception ex)
            {
                if (_flowSession == null || index != _flowSessionIndex) throw;
                AbortFlowStart(index, ex);
            }
            why = _flowStartFailure;
            return why == null;
        }

        private void AbortFlowStart(int index, Exception error)
        {
            var session = _flowSession;
            if (session == null || index != _flowSessionIndex) return;
            _flowStartFailure = "O fluxo não começou: " + error.Message;
            // Never put a choice back under an input thread that might still
            // be alive. In that exceptional case keep its stop controls armed.
            if (!session.Player.StopAndWait(3000))
            {
                session.StopReason = "O início do fluxo falhou";
                session.StopInfo = _flowStartFailure + ". Aguarde a parada antes de tentar novamente.";
                SetStatus(session.StopReason, _theme.Warning);
                lblInfo.Text = session.StopInfo;
                return;
            }
            _playProbe[index] = 0;
            _playProbeMacro[index] = null;
            LetGoOfPageAsk(index);
            _startedFromPage[index] = null;
            var take = _activeTake != null && _activeTake.SlotIndex == index ? _activeTake : null;
            var rehearsal = _activeRehearsal != null && _activeRehearsal.SlotIndex == index ? _activeRehearsal : null;
            if (take != null) _activeTake = null;
            if (rehearsal != null) _activeRehearsal = null;
            DropPendingRehearsal(index);
            if (rehearsal != null) rehearsal.AbortStart();
            if (take != null) take.AbortStart();
            var recorder = _flowStartingRecorder;
            _flowStartingRecorder = null;
            if (recorder != null && (take == null || !ReferenceEquals(recorder, take.Recorder))) recorder.Abandon();
            if (session.Pinned != null) { session.Pinned.Unpin(); session.Pinned = null; }
            session.Running = false;
            session.State = PlayerState.Idle;
            session.RunId++;
            session.Track = null;
            session.Player.Anchors = null;
            session.Freeze.Reset();
            _resultPending = false;
            string path = session.FlowPath;
            ReturnFlowSession(false);
            SyncClockTimer();
            SyncCaptureExclusion();
            SyncKeysOverlay();
            SyncKeepAwake();
            SyncPageWait();
            SetStatus("O fluxo não começou", _theme.Warning);
            lblInfo.Text = error.Message;
            BackToFlowPage(path, _flowStartFailure, "");
        }

        private void ReturnFlowSession(bool force)
        {
            var session = _flowSession;
            if (session == null) return;
            int index = _flowSessionIndex;
            if (!force && (session.Running || _playProbe[index] != 0 || PendingTakeFor(index) != null ||
                           PendingRehearsalFor(index) != null ||
                           (_activeTake != null && _activeTake.SlotIndex == index) ||
                           (_activeRehearsal != null && _activeRehearsal.SlotIndex == index))) return;
            // Keep the channel's generation monotonic across both descriptor
            // swaps. Invalidate jobs holding either an index or the departing
            // Slot reference before the Controle can start another run.
            int generation = Math.Max(_flowControlChoice.RunId, session.RunId) + 1;
            _flowControlChoice.RunId = generation;
            session.RunId = generation;
            _slots[index] = _flowControlChoice;
            _flowSession = null;
            _flowControlChoice = null;
            _flowSessionIndex = -1;
            _sel = _selectionBeforeFlow;
            if (session.LastResult != null)
            {
                _lastFlowSession = session;
                _lastFlowSessionIndex = index;
            }
            if (!force) { RefreshAll(); UpdateCompact(); }
        }

        private Slot StripSlot(int index)
        {
            return _compact && !_recording && _flowSession == null && _lastFlowSession != null &&
                   _flowResult != null && index == _lastFlowSessionIndex ? _lastFlowSession : _slots[index];
        }

        private void PreparedFlowMoved(string from, string to)
        {
            if (!string.IsNullOrEmpty(_settings.PreparedFlow) &&
                SamePath(Path.Combine(FlowLibrary.Dir, _settings.PreparedFlow), from))
            {
                _settings.PreparedFlow = to == null ? "" : Path.GetFileName(to);
                if (to == null) _flowStartContext = false;
            }
            if (_lastFlowSession == null || !SamePath(_lastFlowSession.FlowPath, from)) return;
            if (to == null)
            {
                _lastFlowSession = null;
                _lastFlowSessionIndex = -1;
                _resultPending = false;
            }
            else
            {
                _lastFlowSession.FlowPath = to;
                try
                {
                    var renamed = Flow.Load(to);
                    if (renamed != null) _lastFlowSession.Flow = renamed;
                }
                catch { } // history does not repair or overwrite the flow
            }
        }

        void IPageHost.PrepareFlow(string flowPath)
        {
            string file = string.IsNullOrEmpty(flowPath) ? "" : Path.GetFileName(flowPath);
            if (!string.IsNullOrEmpty(file) && !SamePath(Path.Combine(FlowLibrary.Dir, file), flowPath)) return;
            _flowStartContext = !string.IsNullOrEmpty(file);
            if (string.Equals(_settings.PreparedFlow ?? "", file, StringComparison.OrdinalIgnoreCase)) return;
            _settings.PreparedFlow = file;
            string why;
            ((IPageHost)this).SaveSettings(out why);
        }

        string IPageHost.FlowPlayKeyText
        {
            get { return _settings.PlayKey != null && _settings.PlayKey.IsBound ? _settings.PlayKey.Display() : ""; }
        }

        bool IPageHost.FlowIsRunning(string path)
        {
            return _flowSession != null && SamePath(_flowSession.FlowPath, path) &&
                   (_flowSession.Running || _playProbe[_flowSessionIndex] != 0 || Taking);
        }

        void IPageHost.StopFlow()
        {
            if (_flowSession != null) TogglePlay(_flowSessionIndex);
        }

        FlowDiagnosticSnapshot IPageHost.FlowDiagnosticFor(string path)
        {
            // Only the live channel belonging to this flow. A snapshot left
            // by a previous execution is never presented as current evidence.
            foreach (var slot in _slots)
            {
                if (!slot.Running || !SamePath(slot.FlowPath, path)) continue;
                var snapshot = slot.Player.FlowDiagnostic;
                if (snapshot == null || !snapshot.Active) continue;
                return snapshot;
            }
            return null;
        }

        string IPageHost.FlowWindowText(string path)
        {
            try
            {
                var f = Flow.Load(path);
                var main = f == null ? null : Macro.Load(Path.Combine(MacroLibrary.Dir, f.Main));
                return main == null ? "Escolha o macro inicial" : WhereItPlays(main);
            }
            catch { return "Destino indisponível"; }
        }

        void IPageHost.OpenFlowItem(string flowPath, string nodeId, string reactionId)
        {
            if (RunningCount > 0 || _recording || Probing || _dialogOpen) return;
            pageFlows.OpenOn(flowPath, reactionId, false);
            GoToPage("fluxos");
            if (_page == "fluxos") pageFlows.ShowPart(flowPath, nodeId, reactionId);
        }

        // Called before page routing. A running flow keeps its stop key even
        // if the user opened another area; preparing Fluxos never edits a slot.
        private bool FlowTakesPlayKey(int id)
        {
            if (id != HotkeyManager.IdPlay) return false;
            if (_flowSession != null) { TogglePlay(_flowSessionIndex); return true; }
            if (!_flowStartContext || string.IsNullOrEmpty(_settings.PreparedFlow)) return false;
            string why;
            ((IPageHost)this).RunFlow(Path.Combine(FlowLibrary.Dir, _settings.PreparedFlow), out why);
            if (why != null && _page == "fluxos") pageFlows.Notice(why, false);
            return true;
        }
    }
}
