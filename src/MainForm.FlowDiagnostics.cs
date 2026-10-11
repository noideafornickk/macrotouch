using System;

namespace MacroTouch
{
    public partial class MainForm
    {
        // A read-only way into the live evidence from Controle. It borrows no
        // Slot/Player, does not load a different flow, and does not restore a
        // page or the game's focus when the diagnostic is closed.
        private void OpenRunningFlowDiagnostic()
        {
            if (_dialogOpen || _recording || IsDisposed) return;
            int channel = _sel;
            var slot = Sel;
            if (!slot.HasFlow || !slot.Running) return;
            var player = slot.Player;
            var initial = player.FlowDiagnostic;
            if (initial == null || !initial.Active) return;
            int generation = slot.RunId;
            long sessionId = initial.SessionId;
            string path = slot.FlowPath;
            var frozen = slot.Flow.Clone();
            string reactionId = initial.ReactionId;
            if (string.IsNullOrEmpty(reactionId))
                foreach (var row in initial.Reactions)
                    if (row.State != "out-of-scope" && row.State != "excluded") { reactionId = row.Id; break; }
            Func<FlowDiagnosticSnapshot> read = delegate
            {
                // Stop/restart, channel restoration and even a run of the same
                // file retire this reader. Never show a later session through
                // a dialog opened for the earlier one.
                if (IsDisposed || !ReferenceEquals(_slots[channel], slot) || !slot.Running ||
                    slot.RunId != generation || !ReferenceEquals(slot.Player, player) || !SamePath(slot.FlowPath, path)) return null;
                var snapshot = player.FlowDiagnostic;
                return snapshot != null && snapshot.Active && snapshot.SessionId == sessionId ? snapshot : null;
            };
            bool wasDialogOpen = _dialogOpen;
            _dialogOpen = true;
            try
            {
                using (var dialog = new FlowDiagnosticForm(_theme, _settings, frozen, reactionId, initial.NodeId, read))
                {
                    var driver = LiveDiagnosticShownForTests;
                    if (driver != null) dialog.Shown += delegate { driver(dialog); };
                    dialog.ShowDialog(this);
                }
            }
            finally { _dialogOpen = wasDialogOpen; }
        }

        // A modal driver only, null in production. It cannot manufacture the
        // run or its evidence; integration tests still click the actual tile.
        internal static Action<FlowDiagnosticForm> LiveDiagnosticShownForTests = null;
    }
}
