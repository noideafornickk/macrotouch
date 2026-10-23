using System;
using System.Drawing;
using System.IO;
using MacroTouch.Ui;

namespace MacroTouch
{
    internal partial class FlowsPage
    {
        private readonly IconButton _visualReference = new IconButton {
            Icon = Icons.Photo, Caption = "Enquadramento...", CaptionFont = Fonts.Control,
            AccessibleName = "Referência visual desta parte do fluxo, sem executar o jogo" };
        private readonly TextLabel _visualReferenceNote = new TextLabel {
            Text = "Guia visual desta parte do fluxo. Não ajusta a câmera nem altera os passos.",
            Font = Fonts.Small, Secondary = true, Wrap = true, TextAlign = ContentAlignment.TopLeft };

        private void InitializeVisualReference()
        {
            _detailBody.Content.Controls.Add(_visualReference);
            _detailBody.Content.Controls.Add(_visualReferenceNote);
            _visualReference.Click += delegate { EditFlowVisualReference(); };
        }

        private void ArrangeVisualReference(int width, int top)
        {
            bool selected = _flow != null && (MainShown || CurrentNode != null || CurrentReaction != null);
            var reference = !selected ? null : MainShown ? _flow.MainReference : CurrentNode != null ? CurrentNode.VisualReference : CurrentReaction.VisualReference;
            bool supported = selected && (MainForm.SupportsVisualReference(_main) || reference != null);
            _visualReference.Visible = _visualReferenceNote.Visible = supported;
            _visualReference.Enabled = supported && Host is IVisualReferenceHost && !Host.FlowIsRunning(_flowPath);
            if (!supported) { _detailBody.ContentHeight = top; return; }
            _visualReference.Caption = reference == null ? "Guardar enquadramento..." : "Ver enquadramento...";
            int pad = P(12), inner = Math.Max(P(40), width - pad * 2);
            _visualReference.Bounds = new Rectangle(pad, top + P(10), inner, P(34));
            _visualReferenceNote.Bounds = new Rectangle(pad, _visualReference.Bottom + P(6), inner,
                Draw.MeasureWrappedHeight(_visualReferenceNote.Text, _visualReferenceNote.Font, inner) + P(4));
            _detailBody.ContentHeight = _visualReferenceNote.Bottom + P(12);
        }

        private void EditFlowVisualReference()
        {
            var service = Host as IVisualReferenceHost;
            if (service == null || _flow == null || Host.FlowIsRunning(_flowPath) || !ResolveDraft()) return;
            if (_renaming) EndRename(true);
            string path = _flowPath;
            bool main = MainShown;
            string nodeId = main ? null : _selectNode;
            string reactionId = main || nodeId != null ? null : _selectReaction;
            if (!main && nodeId == null && reactionId == null) return;
            try
            {
                var before = Flow.Load(path);
                if (before == null) throw new IOException("O fluxo não pôde ser lido.");
                string expected = FlowEditHistory.Signature(before);
                var node = nodeId == null ? null : before.FindNode(nodeId);
                var reaction = reactionId == null ? null : before.FindReaction(reactionId);
                if ((!main && nodeId != null && node == null) || (reactionId != null && reaction == null))
                    throw new IOException("Esse item não está mais no fluxo.");
                var initial = main ? before.MainReference : node != null ? node.VisualReference : reaction.VisualReference;
                var target = LoadMacroFile(before.Main);
                string context = main ? "Início · " + before.Name : node != null ? NodeName(node) : before.DisplayNameOf(reaction);
                VisualReference made;
                string why;
                if (!service.EditVisualReference(target, initial, context, out made, out why))
                { if (why != null) Tell(why); return; }
                if (!Same(path, _flowPath)) { Tell("O fluxo selecionado mudou. Nada foi sobrescrito."); return; }
                string refused;
                bool changed = Change(delegate(Flow candidate)
                {
                    if (Host.FlowIsRunning(path)) return "Pare o fluxo antes de salvar a referência.";
                    if (FlowEditHistory.Signature(candidate) != expected)
                        return "O fluxo mudou enquanto a referência estava aberta. Nada foi sobrescrito.";
                    if (main) candidate.MainReference = made == null ? null : made.Clone();
                    else if (nodeId != null) candidate.FindNode(nodeId).VisualReference = made == null ? null : made.Clone();
                    else candidate.FindReaction(reactionId).VisualReference = made == null ? null : made.Clone();
                    return null;
                }, out refused);
                if (!changed) { if (refused != null) Tell(refused); return; }
                Refresh(reactionId);
                if (main) ChooseMain();
                else if (nodeId != null) ChooseNode(nodeId);
                Notice("Referência salva só aqui. Os passos e os outros fluxos continuam iguais.", true);
            }
            catch (Exception ex) { Tell("Não consegui salvar o enquadramento: " + ex.Message); }
        }
    }
}
