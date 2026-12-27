using System;
using System.Drawing;
using System.IO;
using MacroTouch.Ui;

namespace MacroTouch
{
    internal partial class FlowsPage
    {
        // The guide of what is chosen on the map (null: none, or nothing chosen).
        private VisualReference ReferenceNow
        {
            get
            {
                if (_flow == null) return null;
                if (MainShown) return _flow.MainReference;
                if (CurrentNode != null) return CurrentNode.VisualReference;
                return CurrentReaction == null ? null : CurrentReaction.VisualReference;
            }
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
                var target = VisualReferenceTarget(before, main, nodeId, reactionId);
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
            catch (Exception ex) { Tell("Não consegui abrir ou salvar a foto: " + ex.Message); }
        }

        // The guide must describe the selected occurrence's actions. The main
        // macro supplies the window only for watch/click-only occurrences.
        internal static Macro VisualReferenceTarget(Flow flow, bool main, string nodeId, string reactionId)
        {
            if (flow == null) return null;
            if (main) return LoadMacroFile(flow.Main);
            var node = nodeId == null ? null : flow.FindNode(nodeId);
            if (node != null && !node.IsWatch) return LoadMacroFile(node.Macro);
            var reaction = reactionId == null ? null : flow.FindReaction(reactionId);
            if (reaction != null && reaction.Act == "macro") return LoadMacroFile(reaction.Macro);
            var target = LoadMacroFile(flow.Main);
            if (target == null) return null;
            target.Steps.Clear();
            target.VisualReference = null;
            if (reaction != null && reaction.Act == "clicks")
                foreach (var click in reaction.Clicks)
                {
                    Point mapped;
                    if (!WindowGeometry.TryMapPoint(new Rectangle(0, 0, reaction.ClickRefW, reaction.ClickRefH),
                        new Rectangle(target.WindowLeft, target.WindowTop, target.WindowWidth, target.WindowHeight),
                        new Point(click.X, click.Y), out mapped))
                        throw new InvalidOperationException("Os cliques desta reação foram marcados com outra forma de janela. Capture-os novamente.");
                    target.Steps.Add(new Step { X = mapped.X, Y = mapped.Y, X2 = mapped.X, Y2 = mapped.Y,
                        DelayAfterMs = click.DelayAfterMs > 0 ? click.DelayAfterMs : 500 });
                }
            return target;
        }
    }
}
