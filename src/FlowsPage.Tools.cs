using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    internal partial class FlowsPage
    {
        private readonly IconButton _preview = new IconButton { Icon = Icons.Film, Caption = "Prévia", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, AccessibleName = "Prévia guiada do fluxo, sem controlar o jogo" };
        // 3.5.15: Refazer has its own arrow (Icons.Right read as "next").
        private readonly IconButton _undoFlow = new IconButton { Icon = Icons.Undo, Role = ButtonRole.Ghost, AccessibleName = "Desfazer edição do fluxo" };
        private readonly IconButton _redoFlow = new IconButton { Icon = Icons.Redo, Role = ButtonRole.Ghost, AccessibleName = "Refazer edição do fluxo" };
        private readonly IconButton _diagnoseFlow = new IconButton { Icon = Icons.Info, Role = ButtonRole.Ghost, AccessibleName = "Diagnóstico do fluxo e do item selecionado" };
        private readonly FlowEditHistory _editHistory = new FlowEditHistory();
        private string _editHistoryPath, _editHistorySignature, _editHistoryNote;
        internal static Action<Flow> PreviewFlowForTests = null;
        internal static Action<FlowPreviewForm> PreviewWindowForTests = null;
        internal static Func<Flow, bool> PersistHistoryForTests = null;
        private FlowPreviewBookmark _previewReturnBookmark;
        private string _previewReturnPath;

        private void InitializeFlowTools()
        {
            // 3.5.15: the history beside the flow's title (it undoes the flow's
            // edits), the diagnostic on the panel's heading (it explains the selection).
            foreach (Control c in new Control[] { _preview, _undoFlow, _redoFlow }) Content.Controls.Add(c);
            _pane.Controls.Add(_diagnoseFlow);
            _preview.Click += delegate { DoPreviewFlow(); };
            _undoFlow.Click += delegate { RestoreFlowEdit(false); };
            _redoFlow.Click += delegate { RestoreFlowEdit(true); };
            _diagnoseFlow.Click += delegate { DoDiagnoseFlow(); };
            _tips.SetToolTip(_preview, "Percorra imagens, ações e caminhos sem executar o jogo. Não substitui o ensaio real.");
            _tips.SetToolTip(_diagnoseFlow, "Explica a configuração selecionada e as observações disponíveis da execução.");
        }

        private void ObserveHistoryFlow(Flow fresh)
        {
            if (_previewReturnBookmark != null && !Same(_previewReturnPath, _flowPath)) ClearPreviewReturn();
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

        private void RecordFlowEdit(Flow before, Flow after)
        {
            // Saving the flow succeeded. A history failure must never turn it
            // into a claimed save failure or keep an undo for an older file.
            try
            {
                string why;
                _editHistory.Record(before, after, out why);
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
            _preview.Visible = has;
            _preview.Enabled = has && !busy;
            _stagePreview.Enabled = _nodeCard.PreviewEnabled = _card.PreviewEnabled = _preview.Enabled;
            bool returning = _previewReturnBookmark != null && Same(_previewReturnPath, _flowPath);
            // Its words as the header row fits them; new words, a new fit.
            string words = PreviewCaption(returning);
            if (_preview.Caption != words) { _preview.Caption = words; if (IsHandleCreated && _flow != null) Relayout(); }
            _preview.AccessibleName = PreviewName(returning);
            _tips.SetToolTip(_preview, returning ? "Retome a exploração com os dados salvos. Um rascunho pendente pede confirmação antes." : "Percorra imagens, ações e caminhos sem executar o jogo. Não substitui o ensaio real.");
            _undoFlow.Visible = _redoFlow.Visible = _diagnoseFlow.Visible = has;
            _undoFlow.Enabled = has && !busy && _editHistory.CanUndo;
            _redoFlow.Enabled = has && !busy && _editHistory.CanRedo;
            _diagnoseFlow.Enabled = has;
            string unavailable = busy ? "Pare o fluxo antes de restaurar edições." : _editHistoryNote ?? "Ainda não há uma edição para restaurar nesta sessão.";
            _tips.SetToolTip(_undoFlow, _undoFlow.Enabled ? "Desfazer edição do fluxo · Ctrl+Z no mapa. Não altera os arquivos dos macros." : unavailable);
            _tips.SetToolTip(_redoFlow, _redoFlow.Enabled ? "Refazer edição do fluxo · Ctrl+Y no mapa." : unavailable);
        }


        private void DoPreviewFlow()
        {
            ShowPreview(false);
        }

        private void PreviewSelection()
        {
            ShowPreview(true);
        }

        private void ShowPreview(bool selection)
        {
            if (_flow == null || Host.FlowIsRunning(_flowPath) || !ResolveDraft()) return;
            if (Host.FlowIsRunning(_flowPath)) return;
            try
            {
                string path = _flowPath;
                var fresh = Flow.Load(path);
                if (fresh == null) throw new InvalidDataException("O fluxo não pôde ser lido.");
                ObserveHistoryFlow(fresh);
                UpdateFlowToolState();
                if (PreviewFlowForTests != null) { PreviewFlowForTests(fresh); return; }
                FlowPreviewBookmark edit = null;
                string addAt = null;
                // 3.5.15: the tiles show the recording's photo each reaction was cut from.
                var rec = _rec;
                PhotoFunc photo = delegate(Reaction x)
                {
                    if (rec == null || x == null || x.SourceRecording != rec.Id || x.SourceMs < 0 || rec.Shots.Count == 0) return null;
                    try { return rec.LoadPixels(rec.ShotAt(x.SourceMs)); } catch { return null; }
                };
                using (var preview = new FlowPreviewForm(Host.Theme, Host.Settings, fresh, photo))
                {
                    if (selection)
                    {
                        string reactionId = CurrentReaction == null ? null : CurrentReaction.Id;
                        string nodeId = _selectNode ?? (reactionId == null ? "" : _flow.NodeOf(reactionId));
                        preview.Session.OpenSelection(nodeId, reactionId);
                        preview.ReloadView();
                    }
                    else if (_previewReturnBookmark != null && Same(_previewReturnPath, path))
                    {
                        preview.Session.RestoreBookmark(_previewReturnBookmark);
                        preview.ReloadView();
                    }
                    preview.InspectRequested = delegate(string reaction, string node)
                    {
                        using (var diagnostic = new FlowDiagnosticForm(Host.Theme, Host.Settings, fresh, reaction, node,
                            delegate { return Host.FlowDiagnosticFor(path); })) diagnostic.ShowDialog(preview);
                    };
                    if (PreviewWindowForTests != null) PreviewWindowForTests(preview);
                    else preview.ShowDialog(Host.Window);
                    if (!string.IsNullOrEmpty(preview.EditReactionId)) edit = preview.Session.CreateBookmark();
                    addAt = preview.AddReactionNodeId;
                }
                ClearPreviewReturn();
                // 3.5.15: "Nova reação aqui", at the end of a way: that box's new reaction.
                if (addAt != null && Same(path, _flowPath) && !Host.FlowIsRunning(path))
                {
                    Refresh(null);
                    if (_flow != null && (addAt.Length == 0 || _flow.FindNode(addAt) != null)) OpenMapAdd(addAt);
                    return;
                }
                if (edit != null && Same(path, _flowPath) && !Host.FlowIsRunning(path))
                {
                    // Reload before entering the existing editor. It retains
                    // its own conflict checks, draft resolution and undo stack.
                    Refresh(edit.ReactionId);
                    if (_flow == null || _flow.FindReaction(edit.ReactionId) == null)
                    { Tell("A reação mudou ou foi removida. Abra a prévia novamente para conferir o fluxo atualizado."); return; }
                    _previewReturnBookmark = edit; _previewReturnPath = path;
                    ChooseReaction(edit.ReactionId);
                    DoEditReaction();
                    UpdateFlowToolState();
                    Notice("Edite a reação e use Voltar à prévia para retomar com a configuração salva.", false);
                }
            }
            catch (Exception ex) { Tell("Não consegui abrir a prévia: " + ex.Message); }
        }

        private void ClearPreviewReturn()
        {
            _previewReturnBookmark = null; _previewReturnPath = null;
            _preview.Caption = PreviewCaption(false);
            _preview.AccessibleName = PreviewName(false);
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
