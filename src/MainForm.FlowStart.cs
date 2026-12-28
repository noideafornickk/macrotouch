using System;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.5.8: a flow started from its own page ("Rodar fluxo"), followed on the
    // strip (a line with what it is doing) and, once it stops, its result back
    // on the page: where it stopped and what each reaction did.
    public partial class MainForm
    {
        // Asked from the page, per slot: the flow, until its run starts or is
        // refused, or the wait for BlueStacks ends without either (LetGoOfPageAsk).
        private readonly string[] _askedFromPage = new string[2];
        // Each slot's flow run started from the page (null: started elsewhere).
        private readonly string[] _startedFromPage = new string[2];
        // The last flow run that stopped, as the page shows it (null: none, or closed).
        private FlowRunResult _flowResult;
        // The window, back from the strip, opens on the page of that result.
        private bool _resultPending;
        private FlowStripLine flowLine1, flowLine2;

        // For the tests.
        internal FlowRunResult FlowResultForTests { get { return _flowResult; } }
        internal bool ResultPendingForTests { get { return _resultPending; } }

        // The slot that holds this flow (-1: none).
        private int SlotHolding(string flowPath)
        {
            for (int i = 0; i < 2; i++)
            {
                if (i == 1 && !TwoSlots) continue;
                if (_slots[i].HasFlow && SamePath(_slots[i].FlowPath, flowPath)) return i;
            }
            return -1;
        }

        // From the page: the flow owns a run descriptor on an existing
        // channel, without changing the Controle's choice. The execution
        // strip arms the emergency key; a refusal comes back to Fluxos.
        bool IPageHost.RunFlow(string flowPath, out string why)
        {
            why = null;
            if (string.IsNullOrEmpty(flowPath)) return false;
            if (Probing) { why = "Espere o BlueStacks responder antes de rodar."; return false; }
            if (_flowRecord != null) { why = FlowRecordWaits; return false; }
            int at;
            if (!PrepareFlowSession(flowPath, out at, out why)) return false;
            // Reuse the existing execution strip and its emergency key;
            // this transition never replaces the Controle choice.
            GoToPage("controle");
            if (OnPage)
            {
                ReturnFlowSession(false);
                why = "Conclua a edição antes de rodar o fluxo.";
                return false;
            }
            _flowStartContext = true;
            _askedFromPage[at] = flowPath;
            if (!TryStartFlowAction(at, delegate { StartPlaying(at); }, out why)) return false;
            // Neither started nor refused, nor waiting for BlueStacks: nothing is pending from here.
            if (!_slots[at].Running && _playProbe[at] == 0) _askedFromPage[at] = null;
            ReturnFlowSession(false);
            return true;
        }

        // A Rodar refused: when the flow was started from its page, the page
        // comes back and says why there (with the reaction, on the map).
        private void RefusedFromPage(Slot slot, string headline, string detail, string culprit)
        {
            int index = Array.IndexOf(_slots, slot);
            if (index < 0) return;
            var path = _askedFromPage[index];
            _askedFromPage[index] = null;
            if (path == null || !slot.HasFlow || !SamePath(slot.FlowPath, path)) return;
            ReturnFlowSession(false);
            BackToFlowPage(path, headline, detail, culprit);
        }

        // The wait for BlueStacks ended without the run (Rodar again, the
        // emergency key, another macro in the slot) or its answer was used:
        // the page's ask goes with it, or a later Rodar would pass for it.
        private void LetGoOfPageAsk(int index) { _askedFromPage[index] = null; }

        private void BackToFlowPage(string flowPath, string headline, string detail, string culprit)
        {
            if (RunningCount > 0 || _recording) return;
            if (_compact) ExitCompact();
            pageFlows.OpenOn(flowPath, null, false);
            GoToPage("fluxos");
            if (_page == "fluxos") pageFlows.Refused(headline, detail, culprit);
        }

        // StartFlow went ahead: what this run is followed with. Any new run of
        // the flow (a rehearsal too) leaves its last result behind.
        private void FlowRunBegan(int index, Slot slot, Flow flow, Macro main, FlowRun run, bool plain)
        {
            slot.Track = plain ? new FlowRunTrack(flow, slot.FlowPath, main.Name, run.MaxRecoveries) : null;
            slot.LastResult = null;
            if (_flowResult != null && SamePath(_flowResult.FlowPath, slot.FlowPath)) _flowResult = null;
            var asked = _askedFromPage[index];
            _startedFromPage[index] = asked != null && SamePath(asked, slot.FlowPath) ? slot.FlowPath : null;
            _askedFromPage[index] = null;
            _resultPending = false;
            UpdateCompact();
        }

        // A flow's run ended (OnFlowRunFinished): its result, for the page and
        // the strip. The window stays as it is (the strip, while compact: it
        // runs it again); back to the window, it opens on the page.
        private void FlowRunEnded(Slot slot, string reason, string detail)
        {
            int index = Array.IndexOf(_slots, slot);
            string fromPage = index >= 0 ? _startedFromPage[index] : null;
            if (index >= 0) _startedFromPage[index] = null;
            var track = slot.Track;
            slot.Track = null;
            if (track == null) return;
            var result = track.Finish(reason, detail, slot.Elapsed, reason == "Parado");
            _flowResult = result;
            slot.LastResult = result;
            if (_compact)
            {
                _resultPending = true;
                ResizeCompact();
                return;
            }
            if (fromPage != null && !IsFlowSession(slot)) ShowFlowResultPage();
        }

        // The page of the last result, with it (nothing may run: pages let go of the keys).
        private void ShowFlowResultPage()
        {
            var r = _flowResult;
            _resultPending = false;
            if (r == null || RunningCount > 0 || _recording || _dialogOpen) return;
            // The step it waited for chosen (its card shows what it looks for).
            pageFlows.OpenOn(r.FlowPath, string.IsNullOrEmpty(r.NextStepId) ? null : r.NextStepId, false);
            GoToPage("fluxos");
        }

        // The strip's ⤢: back to the window, on the result's page when one waits.
        private void ExpandFromStrip()
        {
            if (_mode == Mode.Recording) return;
            bool pending = _resultPending && RunningCount == 0;
            _resultPending = false;
            ExitCompact();
            foreach (var s in _slots) if (!s.Running) s.LastResult = null;
            if (pending) ShowFlowResultPage();
        }

        FlowRunResult IPageHost.FlowResultFor(string flowPath)
        {
            var r = _flowResult;
            return r != null && SamePath(r.FlowPath, flowPath) ? r : null;
        }

        void IPageHost.DismissFlowResult(string flowPath)
        {
            if (_flowResult != null && SamePath(_flowResult.FlowPath, flowPath)) _flowResult = null;
            foreach (var s in _slots) if (s.LastResult != null && SamePath(s.LastResult.FlowPath, flowPath)) s.LastResult = null;
        }

        int IPageHost.SlotOfFlow(string flowPath) { return SlotHolding(flowPath); }

        // The key that runs that slot in the game ("" when there is none).
        string IPageHost.PlayKeyText(int index)
        {
            var k = SlotPlayKey(index);
            return k != null && k.IsBound ? k.Display() : "";
        }

        // A flow renamed or sent to the Lixeira: its result follows it.
        private void FlowResultMoved(string from, string to)
        {
            if (_flowResult != null && SamePath(_flowResult.FlowPath, from))
            {
                if (to == null) _flowResult = null;
                else _flowResult.FlowPath = to;
            }
            foreach (var s in _slots)
                if (s.LastResult != null && SamePath(s.LastResult.FlowPath, from))
                {
                    if (to == null) s.LastResult = null;
                    else s.LastResult.FlowPath = to;
                }
            for (int i = 0; i < 2; i++)
            {
                if (_startedFromPage[i] != null && SamePath(_startedFromPage[i], from)) _startedFromPage[i] = to;
                if (_askedFromPage[i] != null && SamePath(_askedFromPage[i], from)) _askedFromPage[i] = to;
            }
        }

        // ---- the strip's line ----

        // What the strip says under this row (null: its name and its time say
        // all). 3.6: a macro's row too, and the recording's.
        private FlowLineText StripLineFor(int row)
        {
            if (_recording && row == _sel) return RecordingLine();
            var slot = StripSlot(row);
            if (slot.Running)
            {
                bool mouse = slot.Macro.IsDesktop || slot.Macro.IsAutoClick;
                if (slot.State == PlayerState.Countdown) return StripWords.Starting(mouse, slot.Macro.IsAutoClick);
                if (slot.State == PlayerState.Paused) return StripWords.Paused(slot.Status, mouse ? slot.Macro.AppName : "BlueStacks");
                if (slot.Track == null) return null;
                string observation = slot.Player.FlowObservation;
                return !string.IsNullOrEmpty(observation) ? new FlowLineText("alert", observation, "", true) : slot.Track.Line(Environment.TickCount);
            }
            // A recording has the strip: what stopped waits (what runs keeps its line).
            if (_recording) return null;
            // Its start refused, or it stopped by itself: why, whole.
            if (slot.RefusedWhy.Length > 0) return new FlowLineText("alert", slot.RefusedWhy, slot.RefusedDetail.TrimEnd('.'), true);
            var r = slot.LastResult;
            if (r != null) return new FlowLineText(r.Problem ? "alert" : "info", r.LineBold, r.LineRest, r.Problem);
            if (slot.EndedBadly) return new FlowLineText("alert", StripWords.Stopped(slot.EndedStatus), slot.EndedInfo.TrimEnd('.'), true);
            return slot.Ended && !CompactTwoRows ? new FlowLineText("info", EndOf(slot), "") : null;
        }

        private void BuildFlowLines()
        {
            flowLine1 = new FlowStripLine { Visible = false };
            flowLine2 = new FlowStripLine { Visible = false };
            pnlCompact.Controls.Add(flowLine1);
            pnlCompact.Controls.Add(flowLine2);
            MouseEventHandler drag = delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) Native.BeginWindowDrag(Handle);
            };
            flowLine1.MouseDown += drag;
            flowLine2.MouseDown += drag;
        }

        // The lines under the strip's rows, in order (with two rows each says
        // its number). Width: the strip's, past its margins.
        private int FlowLinesHeight(int stripWidth)
        {
            int h = 0;
            int w = stripWidth - Px(StripLayout.LinesLeft(CompactTwoRows)) - Px(StripLayout.LinesRight);
            for (int i = 0; i < 2; i++)
            {
                if (i == 1 && !CompactTwoRows) continue;
                var t = StripLineFor(i);
                if (t == null) continue;
                var line = i == 0 ? flowLine1 : flowLine2;
                if (line == null) continue;
                line.Value = t;
                line.SlotNumber = CompactTwoRows ? i + 1 : 0;
                h += line.HeightFor(w);
            }
            return h;
        }

        // 3.5.9: what each row's words take, whole (a name's; 0: none asked).
        private readonly int[] _rowNeed = new int[2];

        // The strip's width for a row's words whole: from its left to the end of
        // its headline, what follows it (the time; with two slots, the game),
        // then the key and the buttons as they are now.
        private int RowNeed(Slot slot, TextLabel main, string headline, TextLabel sub, string app, ImageView icon, int limit)
        {
            int w = main.Left + Draw.MeasureText(headline ?? "", main.Font, 0f).Width + Px(4);
            if (app != null)
                w += Draw.MeasureText(" ·", main.Font, 0f).Width + Px(4) + (IconOf(slot.Macro) != null ? icon.Width + Px(4) : 0) + Draw.MeasureText(app, sub.Font, 0f).Width + Px(2);
            else if (!string.IsNullOrEmpty(sub.Text)) w += Px(2) + Draw.MeasureText(sub.Text, sub.Font, 0f).Width + Px(2);
            return w + (ClientSize.Width - limit);
        }

        // 3.5.9: the strip's width for every line on one line (its margins too).
        private int FlowLinesNaturalWidth()
        {
            int w = 0, margins = Px(StripLayout.LinesLeft(CompactTwoRows)) + Px(StripLayout.LinesRight);
            for (int i = 0; i < 2; i++)
            {
                if (i == 1 && !CompactTwoRows) continue;
                var t = StripLineFor(i);
                var line = i == 0 ? flowLine1 : flowLine2;
                if (t == null || line == null) continue;
                line.Value = t;
                line.SlotNumber = CompactTwoRows ? i + 1 : 0;
                w = Math.Max(w, margins + line.NaturalWidth);
            }
            return w;
        }

        private bool AnyFlowLine
        {
            get
            {
                for (int i = 0; i < 2; i++)
                    if ((i == 0 || CompactTwoRows) && StripLineFor(i) != null) return true;
                return false;
            }
        }

        // Placed under the rows.
        private void LayoutFlowLines()
        {
            if (flowLine1 == null) return;
            int x = Px(StripLayout.LinesLeft(CompactTwoRows)), w = ClientSize.Width - x - Px(StripLayout.LinesRight), y = Px(StripLayout.LinesTop(CompactTwoRows));
            for (int i = 0; i < 2; i++)
            {
                var line = i == 0 ? flowLine1 : flowLine2;
                var t = (i == 0 || CompactTwoRows) ? StripLineFor(i) : null;
                line.Visible = t != null && _compact;
                if (t == null) continue;
                line.Value = t;
                line.SlotNumber = CompactTwoRows ? i + 1 : 0;
                int h = line.HeightFor(w);
                line.Bounds = new Rectangle(x, y, w, h);
                line.BringToFront();
                y += h;
            }
        }
    }
}
