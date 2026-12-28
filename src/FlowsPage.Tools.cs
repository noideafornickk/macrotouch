using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    internal partial class FlowsPage
    {
        private readonly FlowEditHistory _editHistory = new FlowEditHistory();
        private string _editHistoryPath, _editHistorySignature, _editHistoryNote;
        internal static Action<Flow> PreviewFlowForTests = null;
        internal static Func<Flow, bool> PersistHistoryForTests = null;

        private void ObserveHistoryFlow(Flow fresh)
        {
            if (_walkWayPath != null && !ReturningToPreview) ClearPreviewReturn();
            string signature = FlowEditHistory.Signature(fresh);
            if (!Same(_editHistoryPath, _flowPath) || signature != _editHistorySignature)
            {
                bool external = Same(_editHistoryPath, _flowPath) && _editHistorySignature != null;
                _editHistory.Clear();
                _editHistoryNote = external ? "O arquivo mudou fora deste histórico. As edições anteriores não serão sobrescritas." : null;
            }
            _editHistoryPath = _flowPath;
            _editHistorySignature = signature;
        }

        private bool ConfirmWithoutHistory()
        {
            return Host.Ask(new ChoiceSpec
            {
                Context = AskContext,
                Title = "Salvar sem poder desfazer?",
                Message = "Esta mudança não cabe no histórico. Se salvar, as edições anteriores desta sessão também não poderão ser desfeitas.",
                Buttons = new[] { "Cancelar", "Salvar sem desfazer" },
                Roles = new[] { ButtonRole.Neutral, ButtonRole.Danger }
            }) == 1;
        }

        private void RecordFlowEdit(FlowEditHistory.Entry edit, Flow after)
        {
            // Saving the flow succeeded. A history failure must never turn it
            // into a claimed save failure or keep an undo for an older file.
            try
            {
                string why;
                _editHistory.RecordSaved(edit, out why);
                _editHistoryNote = why;
                _editHistorySignature = FlowEditHistory.Signature(after);
            }
            catch
            {
                _editHistory.Clear();
                _editHistoryNote = "Edição salva, mas não coube no histórico desta sessão.";
                _editHistorySignature = null;
            }
            _editHistoryPath = _flowPath;
            UpdateFlowToolState();
        }

        private void UpdateFlowToolState()
        {
            bool has = _flow != null;
            bool busy = has && Host.FlowIsRunning(_flowPath);
            _preview.Visible = has && _walk == null;
            _preview.Enabled = has && !busy;
            bool returning = ReturningToPreview;
            _preview.On = returning;
            _nodeCard.PreviewEnabled = _card.PreviewEnabled = _preview.Enabled;
            // Its words as the header row fits them; new words, a new fit.
            string words = PreviewCaption(returning);
            if (_preview.Caption != words) { _preview.Caption = words; if (IsHandleCreated && _flow != null) Relayout(); }
            _preview.AccessibleName = PreviewName(returning);
            _tips.SetToolTip(_preview, returning ? "Voltar à prévia de onde ela parou, com o que você salvou" : PreviewWords);
            _undoFlow.Enabled = has && !busy && _editHistory.CanUndo;
            _redoFlow.Enabled = has && !busy && _editHistory.CanRedo;
            string unavailable = busy ? "Pare o fluxo antes de restaurar edições." : _editHistoryNote ?? "Ainda não há uma edição para restaurar nesta sessão.";
            _tips.SetToolTip(_undoFlow, _undoFlow.Enabled ? "Desfazer edição do fluxo · Ctrl+Z no mapa. Não altera os arquivos dos macros." : unavailable);
            _tips.SetToolTip(_redoFlow, _redoFlow.Enabled ? "Refazer edição do fluxo · Ctrl+Y no mapa." : unavailable);
        }

        private void RestoreFlowEdit(bool redo)
        {
            if (_flow == null || Host.FlowIsRunning(_flowPath) || !ResolveDraft()) return;
            if (_renaming) EndRename(true);
            if (Host.FlowIsRunning(_flowPath)) return;
            try
            {
                string path = _flowPath;
                var fresh = Flow.Load(path);
                if (fresh == null) throw new InvalidDataException("O fluxo não pôde ser lido.");
                string expected = FlowEditHistory.Signature(fresh);
                if (!Same(path, _editHistoryPath) || expected != _editHistorySignature)
                {
                    ObserveHistoryFlow(fresh);
                    UpdateFlowToolState();
                    Tell("O arquivo mudou fora deste histórico. Não restaurei nem sobrescrevi nada; confira o fluxo atualizado.");
                    Refresh(_selectReaction);
                    Tell("Histórico reiniciado: o arquivo mudou fora desta sessão de edição.");
                    return;
                }
                Func<Flow, bool> persist = delegate(Flow candidate)
                {
                    if (Host.FlowIsRunning(path)) return false;
                    if (FlowEditHistory.Signature(Flow.Load(path)) != expected) return false;
                    if (PersistHistoryForTests != null) return PersistHistoryForTests(candidate);
                    FlowLibrary.SaveOver(candidate, path);
                    return true;
                };
                Flow restored;
                string why;
                bool saved = redo ? _editHistory.TryRedo(fresh, persist, out restored, out why) : _editHistory.TryUndo(fresh, persist, out restored, out why);
                if (!saved) { UpdateFlowToolState(); if (why != null) Tell(why); return; }
                _flow = restored;
                _editHistorySignature = FlowEditHistory.Signature(restored);
                _editHistoryNote = null;
                Refresh(_selectReaction);
                Notice((redo ? "Edição refeita." : "Edição desfeita.") + " Os arquivos dos macros não foram alterados.", true);
            }
            catch (Exception ex) { Tell("Não consegui restaurar a edição: " + ex.Message); }
        }

        private void DoDiagnoseFlow()
        {
            if (_flow == null || !ResolveDraft()) return;
            try
            {
                string path = _flowPath;
                var fresh = Flow.Load(path);
                if (fresh == null) return;
                string reaction = MainShown || CurrentNode != null ? null : _selectReaction;
                string node = _selectNode ?? (string.IsNullOrEmpty(reaction) ? "" : fresh.NodeOf(reaction));
                using (var form = new FlowDiagnosticForm(Host.Theme, Host.Settings, fresh, reaction, node,
                    delegate { return Host.FlowDiagnosticFor(path); })) form.ShowDialog(Host.Window);
            }
            catch (Exception ex) { Tell("Não consegui abrir o diagnóstico: " + ex.Message); }
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (_walk != null && PreviewKey(keyData)) return true;
            // 3.6: what the page says over the map goes with Esc (a list or a name being typed takes it first).
            if (keyData == Keys.Escape && _msgShown && !_renaming && !_picker.Visible && !(_txtName.ContainsFocus)) { Tell(null); return true; }
            // Text fields keep their own editing shortcuts. These commands
            // operate only when the map or its history toolbar has the focus.
            if (Visible && (_map.ContainsFocus || _undoFlow.Focused || _redoFlow.Focused))
            {
                if (keyData == (Keys.Control | Keys.L)) { OpenStageList(); return true; }
                if (keyData == (Keys.Control | Keys.P)) { PreviewSelection(); return true; }
                if (keyData == (Keys.Control | Keys.Z)) { RestoreFlowEdit(false); return true; }
                if (keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z)) { RestoreFlowEdit(true); return true; }
            }
            return base.ProcessCmdKey(ref message, keyData);
        }
    }
}
