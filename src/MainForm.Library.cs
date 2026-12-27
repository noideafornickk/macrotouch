using System;
using System.Collections.Generic;
using System.IO;

namespace MacroTouch
{
    // 3.6: what the Biblioteca asks of the window: something new, an
    // auto-clicker's pace, the steps of a macro in no slot, a flow's preview.
    public partial class MainForm
    {
        void IPageHost.MakeNew(string what)
        {
            if (what == "flow")
            {
                GoToPage("fluxos");
                if (_page == "fluxos") pageFlows.StartNew();
                return;
            }
            GoToPage("controle");
            if (OnPage) return;
            if (what == "auto") MakeAutoClick();
            // The side is waiting for a flow's new macro: that one comes first.
            else if (_flowRecord != null) SayFlowRecordWaits(_flowRecord);
            else RecordAnother();
        }

        void IPageHost.ChangePace(string path)
        {
            ((IPageHost)this).UseFromLibrary(path);
            if (OnPage || !Sel.Macro.IsAutoClick || !SamePath(Sel.Path, path)) return;
            if (WideFull) { fullRun[TwoSlots ? _sel : 0].Interval.BeginEdit(); return; }
            SetDrawer(true);
            stpInterval.BeginEdit();
        }

        void IPageHost.PreviewFlow(string flowPath)
        {
            if (OpenLibraryFlow(flowPath, null)) pageFlows.PreviewFromStart();
        }

        private bool OpenLibraryFlow(string flowPath, string reactionId)
        {
            if (RunningCount > 0 || _recording || Probing || _dialogOpen) return false;
            string safe;
            if (!FlowLibrary.TryNormalizeFlowPath(flowPath, out safe) || !File.Exists(safe))
            {
                pageLibrary.Notice("O fluxo escolhido não está mais disponível. Abra a Biblioteca de novo para atualizar a lista.", false);
                return false;
            }
            if (_page == "fluxos") return pageFlows.IsShowing(safe);
            pageFlows.OpenOn(safe, reactionId, false);
            GoToPage("fluxos");
            if (_page != "fluxos") { pageFlows.ForgetOpen(); return false; }
            return pageFlows.IsShowing(safe);
        }

        bool IPageHost.EditLibraryMacro(string path, out string why)
        {
            why = null;
            if (_recording || Probing || RunningCount > 0)
            {
                why = "Pare os macros antes de editar passos: a tecla de emergência precisa continuar disponível.";
                return false;
            }
            if (_stepDraft != null) { ResolveStepDraft(); return true; }
            string name = Path.GetFileNameWithoutExtension(path ?? "");
            Macro m = null;
            try { if (File.Exists(path)) m = Macro.Load(path); } catch { m = null; }
            if (m == null || m.IsEmpty) { why = "Não consegui abrir os passos de " + name + "."; return false; }
            if (m.IsAutoClick) { why = name + " é um autoclique: não tem passos para editar."; return false; }
            for (int i = 0; i < 2; i++)
                if (_slots[i].Dirty && SamePath(_slots[i].Path, path))
                {
                    why = "O que mudou no " + name + ", no Controle, ainda não foi salvo. Salve lá antes.";
                    return false;
                }
            if (string.IsNullOrEmpty(m.Name)) m.Name = name;
            string said = null, made = path;
            bool good = true;
            EditSteps(m, name + " · " + ModeLabel(m),
                delegate(Macro source, List<Step> steps) { said = SaveLibrarySteps(path, source, steps, out made); },
                delegate(string headline, string text) { said = headline + ": " + text; good = false; });
            if (_page != "biblioteca" || said == null) return true;
            pageLibrary.ShowAgain(made);
            pageLibrary.Notice(said, good);
            return true;
        }

        // Into the file itself, for whoever runs it, or into a copy: asked
        // only when a flow runs it. What was done, in words; what goes wrong
        // is thrown, and the steps stay as a draft (EditSteps).
        private string SaveLibrarySteps(string path, Macro source, List<Step> steps, out string made)
        {
            made = path;
            string name = Path.GetFileNameWithoutExtension(path);
            string choice = AskSharedSave(new Slot { Path = path, Macro = source }, "Passos");
            if (choice == "cancel") return "Edição cancelada. Os passos continuam como estavam.";
            var copy = source.Clone();
            copy.Steps = steps;
            source.CheckSource(path);
            if (choice == "both")
            {
                MacroLibrary.SaveOver(copy, path);
                ReloadSlotsUsing(path);
                return "Passos de " + name + " salvos.";
            }
            made = MacroLibrary.Save(copy, name);
            return "A nova versão virou " + Path.GetFileNameWithoutExtension(made) + ". " + name + " e os fluxos continuam como estavam.";
        }
    }
}
