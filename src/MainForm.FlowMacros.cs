using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.5: a flow's macros made and changed from the flow (a branch's, the one
    // a reaction passes to or runs): recorded in the main window as any macro
    // of the library, and the steps editor on a macro's own file.
    partial class MainForm
    {
        // ------------------------------------------------------------------
        // "Gravar um novo": the selected slot lends itself to the recording

        // What a macro recorded for a flow is for, what the slot held before
        // (given back when it is saved, or given up), the empty macro put
        // there for the recording, and the name it is asked with.
        private sealed class FlowRecord
        {
            public FlowRecordTarget Target;
            public SlotLoan Loan;
            public Macro Fresh;
            public string Name;
            // Its take is being saved and named: a new name puts another
            // object in the slot, and it is still this take.
            public bool Finishing;
        }

        private FlowRecord _flowRecord;
        private IconButton btnBackToFlow;

        // What another borrower of a slot hears while a flow's new macro waits.
        private const string FlowRecordWaits = "Há um macro novo esperando a gravação no Controle: grave-o, ou volte ao fluxo por lá.";

        // For the tests.
        internal bool FlowRecordActive { get { return _flowRecord != null; } }
        internal string FlowRecordName { get { return _flowRecord == null ? null : _flowRecord.Name; } }

        // The slot still holds the empty macro put there for a flow's new
        // macro: it counts as taken by that macro's kind (the other slot may
        // not take the same device, nor turn it to the other one).
        private bool HeldForFlow(int index)
        {
            var rec = _flowRecord;
            return rec != null && rec.Loan.Index == index && ReferenceEquals(_slots[index].Macro, rec.Fresh);
        }

        // A flow without a main does not have a fixed kind yet. Its empty,
        // borrowed slot is the user's choice until the first take starts.
        // Keep the record target and the slot together; otherwise recording
        // would still try the old device even though Modo shows the new one.
        private bool SwitchEmptyFlowRecordMode(int requestedMode, out string why)
        {
            why = null;
            var rec = _flowRecord;
            if (rec == null || !HeldForFlow(_sel) || !rec.Target.KindFromSlot || rec.Finishing || rec.Fresh.HasContent)
            {
                why = "Este fluxo já tem um modo. Para trocá-lo, volte ao fluxo antes de gravar.";
                return false;
            }
            if (requestedMode != 0 && requestedMode != 1)
            {
                why = "Autoclique não é um macro do fluxo. Escolha Tela do PC ou Emulador.";
                return false;
            }
            if (!CanSelectMode(_sel, requestedMode, out why)) return false;
            bool desktop = requestedMode == 1;
            rec.Target.Desktop = desktop;
            rec.Fresh.Target = desktop ? "desktop" : "emulator";
            if (!TwoSlots) _settings.Target = rec.Fresh.Target;
            PersistSlots();
            RefreshAll();
            SayFlowRecordWaits(rec);
            return true;
        }

        // Where it goes, in words: "para onde a reação "Boss" passa".
        private static string PartWords(FlowRecordTarget t)
        {
            if (t.Part == "main") return "o principal";   // 3.5.2
            return t.Part == "act" ? "que a reação \"" + t.What + "\" roda" : "para onde a reação \"" + t.What + "\" passa";
        }

        bool IPageHost.RecordForFlow(FlowRecordTarget target, out string why)
        {
            why = null;
            if (target == null) return false;
            if (_mode != Mode.Idle || _recording || Probing) { why = "Pare o que está rodando nesta vaga antes de gravar um macro novo."; return false; }
            if (_loan != null || _pendingTake != null || _activeTake != null || _activeRehearsal != null || _pendingRehearsal != null)
            {
                why = "Termine antes o ensaio ou a gravação da rodada que está em andamento.";
                return false;
            }
            if (_flowRecord != null) { why = "Já há um macro novo esperando a gravação no Controle: grave-o, ou volte ao fluxo por lá."; return false; }
            try { target.Captured = target.Binding(Flow.Load(target.FlowPath)); }
            catch (Exception ex) { why = "Não consegui ler o fluxo: " + ex.Message; return false; }
            if (target.Captured == null || (target.Expected != null && target.Expected != target.Captured))
            {
                why = "Esta parte do fluxo mudou. Abra o fluxo de novo antes de gravar.";
                return false;
            }
            // 3.5.2: a flow without a main records in the selected slot's kind.
            if (target.KindFromSlot)
                target.Desktop = (Sel.Macro != null && !Sel.Macro.IsEmpty ? Sel.Macro.Target : _settings.Target) == "desktop";
            // The other slot may not use the same device (for CanUseInSlot an
            // empty macro is only a place to record into, and saving the slots
            // would turn it to the other kind).
            string kind = target.Desktop ? "desktop" : "emulator";
            string modeWhy;
            if (!CanSelectMode(_sel, target.Desktop ? 1 : 0, out modeWhy))
            {
                int other = 2 - _sel;
                why = "A " + other + "ª vaga já " + (target.Desktop ? "controla o mouse" : "usa o emulador") +
                      ", e este fluxo é " + (target.Desktop ? "da tela do PC" : "do emulador") +
                      ". Selecione a " + other + "ª vaga no Controle e tente de novo.";
                return false;
            }
            if (!EnsureSlotSaved(_sel)) { why = "A alteração desta vaga ainda não foi salva."; return false; }
            var s = Sel;
            var loan = new SlotLoan
            {
                Index = _sel,
                Path = s.Path ?? "",
                FlowBefore = s.HasFlow ? s.FlowPath : "",
                Target = s.Macro != null ? s.Macro.Target : _settings.Target,
                LastAuto = s.LastAuto, LastEmu = s.LastEmu, LastPc = s.LastPc, Before = s.Before,
                SettingsTarget = _settings.Target,
                Blank = string.IsNullOrEmpty(s.Path) && !s.HasFlow ? s.Macro : null
            };
            PutBlankMacroInSlot(_sel, kind);
            if (!TwoSlots) _settings.Target = kind;
            // The name it will be asked with: the flow's and the reaction's
            // (given to the save of its take only).
            string name = MacroLibrary.Sanitize(target.FlowName + " - " + target.What);
            _flowRecord = new FlowRecord { Target = target, Loan = loan, Fresh = Sel.Macro, Name = name.Length == 0 ? null : name };
            PersistSlots();   // as it was before: the app closing meanwhile opens with it
            GoToPage("controle");
            RefreshAll();
            SayFlowRecordWaits(_flowRecord);
            return true;
        }

        // 3.5.2: "Gravar um macro novo" in the recording's Ação step: that
        // reaction's macro recorded as the card's "Gravar um novo" records it.
        // Null when the recording started, else why not (and what stayed).
        private string RecordMacroForReaction(string flowPath, MacroForReaction m)
        {
            Flow f;
            try { f = Flow.Load(flowPath); }
            catch (Exception ex) { return "Não consegui ler o fluxo: " + ex.Message; }
            var r = f == null || m == null ? null : f.FindReaction(m.ReactionId);
            if (r == null) return "A reação não está mais no fluxo: o macro novo não foi gravado.";
            string stayed = m.NewReaction ? " A reação ficou salva, ainda sem macro." : m.Pending != null ? " Nada mudou na reação." : "";
            Macro main;
            string mainPath;
            var why = MainMacroOf(f, out main, out mainPath);
            if (why != null) return why + stayed;
            var target = new FlowRecordTarget
            {
                FlowPath = flowPath,
                FlowName = string.IsNullOrEmpty(f.Name) ? Path.GetFileNameWithoutExtension(flowPath) : f.Name,
                Part = "act",
                ReactionId = r.Id,
                What = f.DisplayNameOf(r),
                Desktop = main.IsDesktop,
                Pending = m.Pending,
                Expected = m.Expected,
                NewReaction = m.NewReaction
            };
            string refused;
            if (((IPageHost)this).RecordForFlow(target, out refused)) return null;
            return (refused ?? "O macro novo não foi gravado.") + stayed;
        }

        // What the Controle says while a flow's new macro waits for its take.
        private void SayFlowRecordWaits(FlowRecord rec)
        {
            SetStatus("Macro novo para o fluxo", _theme.Text);
            lblInfo.Text = "Macro novo para o fluxo " + rec.Target.FlowName + ", " + PartWords(rec.Target) + ". Aperte Gravar (" + _settings.RecordKey.Display() + ").";
        }

        // "Voltar ao fluxo": given up; nothing changes in the flow.
        private void BackToFlow()
        {
            var rec = _flowRecord;
            if (rec == null || _recording || rec.Finishing) return;
            bool held = HeldForFlow(rec.Loan.Index) && !rec.Fresh.HasContent;
            EndFlowRecord(rec, GivenUpNote(rec.Target), false, rec.Target.NodeId, held);
        }

        // 3.5.2: a reaction made just before stays in the flow, without its
        // macro; one already there, as it was.
        private static string GivenUpNote(FlowRecordTarget t)
        {
            if (t.NewReaction) return "O macro novo não foi gravado: a reação \"" + t.What + "\" ficou salva, ainda sem macro. Escolha um em Rodar macro, ou grave de novo.";
            if (t.Pending != null) return "Nada mudou na reação \"" + t.What + "\": o macro novo não foi gravado.";
            return "Nada mudou no fluxo: o macro novo não foi gravado.";
        }

        // The wait for a flow's new macro in slot `index` given up (nothing
        // recorded yet): the slot back as it was. False: none waited there.
        private bool GiveUpFlowRecord(int index)
        {
            var rec = _flowRecord;
            if (rec == null || rec.Loan.Index != index || rec.Finishing) return false;
            bool held = HeldForFlow(index) && !rec.Fresh.HasContent;
            _flowRecord = null;
            if (held) GiveBack(rec.Loan, false);
            else PersistSlots();
            return true;
        }

        // A take for a flow's new macro that was not saved: it stays in the
        // slot, unsaved as any take whose save failed (giving the slot back
        // would lose it), and the flow does not change.
        private void DropFlowTake(FlowRecord rec) { DropFlowTake(rec, true); }

        private void DropFlowTake(FlowRecord rec, bool say)
        {
            if (ReferenceEquals(_flowRecord, rec)) _flowRecord = null;
            rec.Finishing = false;
            if (!say) return;
            lblInfo.Text = (lblInfo.Text + (rec.Target.NewReaction ? " A reação \"" + rec.Target.What + "\" ficou sem macro: o novo não foi ligado a ela." : " Nada mudou no fluxo: o macro novo não foi ligado a ele.") +
                            " Salvo, escolha-o na página Fluxos.").Trim();
        }

        // A take saved in the slot lent for it (and named): the new macro goes
        // to its part of the flow (checked as the run checks it), and the slot
        // and the page come back. `before`: said first (a new name refused).
        private void FinishFlowRecord() { if (_flowRecord != null) FinishFlowRecord(_flowRecord, null); }   // for the tests

        private void FinishFlowRecord(FlowRecord rec, string before)
        {
            var s = _slots[rec.Loan.Index];
            string name = Path.GetFileNameWithoutExtension(s.Path ?? "");
            string file = FlowLibrary.MacroFileOf(s.Path);
            string nodeId = rec.Target.NodeId;
            string refusal = file == null ? null : TieToFlow(rec.Target, file, s.Macro, out nodeId);
            string whose = rec.Target.Part == "main" ? "ao fluxo como o principal" : rec.Target.Part == "act" ? "a esta reação" : "a esta ramificação";
            string why = refusal != null && refusal.StartsWith("Não dá: ") ? refusal.Substring(8) : refusal;
            string note = file == null ? "O macro novo não ficou na Biblioteca; nada mudou no fluxo."
                : refusal == null ? name + " gravado e ligado " + whose + ". Ele também fica na Biblioteca."
                : name + " ficou na Biblioteca, mas não foi ligado ao fluxo: " + why;
            if (!string.IsNullOrEmpty(before)) note = before + " " + note;
            bool good = file != null && refusal == null;
            if (good && !AutomationCatalog.MarkCreatedForFlow(s.Path, rec.Target.FlowPath))
                note += " O macro foi salvo e ligado, mas sua organização na Biblioteca não foi registrada: " + (AutomationCatalog.LastError ?? "falha ao salvar o catálogo");
            // The slot holds this take, named or not: given back (one started
            // meanwhile keeps running with it).
            EndFlowRecord(rec, note, good, rec.Target.Part == "act" ? null : nodeId, !s.Running);
            LogLine(rec.Target.FlowName, good ? "macro novo " + name + ", " + PartWords(rec.Target) : "macro novo " + name + " não ligado: " + (refusal ?? "não salvo"));
        }

        // The slot as it was (`giveBack`: it still holds what the recording
        // put there), and the Fluxos page on that part of the flow, saying
        // `note`.
        private void EndFlowRecord(FlowRecord rec, string note, bool good, string nodeId, bool giveBack)
        {
            _flowRecord = null;
            rec.Finishing = false;
            if (giveBack)
            {
                GiveBack(rec.Loan, false);
                if (GiveBackClash != null) note = note + " " + GiveBackClash;
            }
            else PersistSlots();
            if (_compact) ExitCompact();
            RefreshAll();
            if (rec.Target.Part == "main") pageFlows.OpenOnMain(rec.Target.FlowPath, note, good);   // 3.5.2
            else if (!string.IsNullOrEmpty(nodeId)) pageFlows.OpenOnNode(rec.Target.FlowPath, nodeId, note, good);
            else
            {
                pageFlows.OpenOn(rec.Target.FlowPath, rec.Target.ReactionId, false);
                pageFlows.NoteOnEnter(note, good);
            }
            GoToPage("fluxos");
            if (_page != "fluxos")
            {
                // Refused (a slot runs or waits for BlueStacks, or has a change
                // not saved): nothing stays armed for later.
                pageFlows.ForgetOpen();
                SetStatus(good ? "Macro ligado ao fluxo" : "Macro não ligado", good ? _theme.Text : _theme.Warning);
                lblInfo.Text = note;
            }
        }

        // The new macro to its part of the flow: a branch's macro, where a
        // reaction passes to, or what it runs. Checked as the run checks it
        // (the main's kind; on the PC, the same game, bound to its area).
        // Null, or why not.
        private static string TieToFlow(FlowRecordTarget t, string file, Macro made, out string nodeId)
        {
            nodeId = t.NodeId;
            try
            {
                var f = Flow.Load(t.FlowPath);
                if (f == null) return "o fluxo não pôde ser lido.";
                if (t.Captured != null && t.Binding(f) != t.Captured)
                    return "esta parte do fluxo mudou durante a gravação. Confira o destino antes de escolher o novo macro.";
                if (t.Part == "main") return TieMain(f, t, file, made);   // 3.5.2
                Macro main;
                string mainPath;
                var why = MainMacroOf(f, out main, out mainPath);
                if (why != null) return why;
                why = FlowMacroRefusal(main, made, Path.GetFileNameWithoutExtension(file));
                if (why != null) return why;
                if (t.Part == "node")
                {
                    var n = f.FindNode(t.NodeId);
                    if (n == null) return "a ramificação não está mais no fluxo.";
                    n.Kind = "macro";
                    n.Macro = file;
                }
                else
                {
                    var r = f.FindReaction(t.ReactionId);
                    if (r == null) return "a reação não está mais no fluxo.";
                    if (t.Part == "act")
                    {
                        // 3.5.2: the rest of its change comes with the macro.
                        var c = t.Pending;
                        if (c != null)
                        {
                            // Of several pictures, the one it replaces (the others stay).
                            bool one = c.Images != null && c.Images.Count == 1 && FlowsPage.PutImage(r, c.Images[0], c.ImageIndex);
                            if (c.Images != null && !one) r.Images = new List<ReactionImage>(c.Images);
                            if (c.Name != null) r.Name = c.Name;
                            if (!one || c.ImageIndex == 0)   // the recording's photo is the first picture's
                            {
                                r.SourceRecording = c.SourceRecording ?? "";
                                r.SourceMs = c.SourceMs;
                            }
                            r.Clicks = new List<ReactionClick>();   // marked on the old picture
                            r.ClearCheck();
                        }
                        r.Act = "macro";
                        r.Macro = file;
                    }
                    else
                    {
                        var n = r.Then == "switch" && r.Next != null ? r.Next : new FlowNode();
                        if (t.Part == "after")
                        {
                            var last = FlowsPage.AfterStep(f, f.Line(true));
                            if (last == null || last.Id != r.Id) return "o último passo mudou. Confira o caminho antes de escolher o macro.";
                            n.Once = true;
                            n.ArriveMs = FlowsPage.AfterStepWaitMs;
                        }
                        n.Kind = "macro";
                        n.Macro = file;
                        r.Then = "switch";
                        r.BackTo = "";
                        r.Next = n;
                    }
                }
                // A limit it would pass (another branch made meanwhile): said as a limit.
                var limit = FlowsPage.Fits(f);
                if (limit != null) return limit;
                FlowLibrary.SaveOver(f, t.FlowPath);
                // The branch made for it, once it is in the file.
                if (t.Part == "switch" || t.Part == "after") { var made2 = f.FindReaction(t.ReactionId); if (made2 != null && made2.Next != null) nodeId = made2.Next.Id; }
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        // 3.5.2: a new main recorded from the flow. It is of the flow's game
        // (the main it had, bound to its area, when there was one), and every
        // other macro of the flow runs with it; else it is not tied.
        private static string TieMain(Flow f, FlowRecordTarget t, string file, Macro made)
        {
            string label = Path.GetFileNameWithoutExtension(file);
            Macro current;
            string currentPath;
            if (MainMacroOf(f, out current, out currentPath) == null)
            {
                var why = FlowMacroRefusal(current, made, label);
                if (why != null) return why;
            }
            else
            {
                var why = FlowMacroRefusal(made, made, label);
                if (why != null) return why;
            }
            var clash = FlowsPage.MainClash(f, made);
            if (clash != null) return "com o " + label + " como principal, " + clash;
            f.Main = file;
            FlowLibrary.SaveOver(f, t.FlowPath);
            return null;
        }

        // What keeps a macro out of a flow whose main macro is `main`, as the
        // run would refuse it (MainForm.FlowRun: LoadFlowMacro), or null.
        internal static string FlowMacroRefusal(Macro main, Macro m, string label)
        {
            if (m == null || m.IsEmpty) return "o " + label + " ficou sem passos.";
            if (m.IsAutoClick) return "o " + label + " é um autoclique.";
            if (m.Camera != null) return "o " + label + " usa a câmera beta, disponível apenas em macros individuais.";
            if (!m.IsDesktop && FirstStepOutsideScreen(m) >= 0) return "algum passo do " + label + " fica fora da tela do emulador.";
            if (m.Target != main.Target) return "o " + label + " é de outro modo que o macro principal.";
            if (main.IsDesktop)
            {
                if (!string.Equals(m.AppProcess, main.AppProcess, StringComparison.OrdinalIgnoreCase) || m.CoordinateMode != "client")
                    return "o " + label + " não foi gravado no mesmo jogo, preso à área dele. Grave-o no " + main.AppName + ".";
                var rec = new Rectangle(m.WindowLeft, m.WindowTop, m.WindowWidth, m.WindowHeight);
                var mainRec = new Rectangle(main.WindowLeft, main.WindowTop, main.WindowWidth, main.WindowHeight);
                if (!WindowGeometry.CanMap(WindowGeometry.Classify(rec, mainRec)))
                    return "o " + label + " foi gravado com a janela noutra forma (" + rec.Width + "×" + rec.Height + "; a do principal, " + mainRec.Width + "×" + mainRec.Height + ").";
                if (!StepsFitRectangle(m.Steps, rec)) return "algum passo do " + label + " ficou fora da área gravada.";
            }
            else if (!string.IsNullOrEmpty(m.Resolution) && !string.IsNullOrEmpty(main.Resolution) && m.Resolution != main.Resolution)
                return "o " + label + " foi gravado em " + m.Resolution + "; o principal, em " + main.Resolution + ".";
            return null;
        }

        // ------------------------------------------------------------------
        // "Editar passos" on a flow's macro file

        bool IPageHost.EditMacroFile(string macroFile, string flowPath, string nodeId, string reactionId, out string why)
        {
            why = null;
            if (_recording || Probing || RunningCount > 0)
            {
                why = "Pare os macros antes de editar passos: a tecla de emergência precisa continuar disponível.";
                return false;
            }
            if (_stepDraft != null) { ResolveStepDraft(); return true; }
            string label = Path.GetFileNameWithoutExtension(macroFile ?? "");
            var path = FlowLibrary.MacroPath(macroFile);
            Macro m = null;
            try { if (path != null && File.Exists(path)) m = Macro.Load(path); } catch { m = null; }
            if (m == null || m.IsEmpty) { why = "O " + label + " não está na Biblioteca."; return false; }
            if (m.IsAutoClick) { why = "O " + label + " é um autoclique: não tem passos para editar."; return false; }
            for (int i = 0; i < 2; i++)
                if (_slots[i].Dirty && SamePath(_slots[i].Path, path))
                {
                    why = "A " + (i + 1) + "ª vaga tem uma alteração do " + label + " ainda não salva. Salve-a antes, no Controle.";
                    return false;
                }
            if (string.IsNullOrEmpty(m.Name)) m.Name = label;
            string said = null;
            bool good = true;
            EditSteps(m, label + " · " + ModeLabel(m),
                delegate(Macro source, List<Step> steps)
                {
                    bool written;
                    said = SaveFlowMacroSteps(path, source, steps, flowPath, nodeId, reactionId, out good, out written);
                    if (!good && !written) throw new IOException(said);
                },
                delegate(string headline, string text)
                {
                    said = !good && said != null ? text : headline + ": " + text;
                    good = false;
                });
            // The page read again (a copy moves this part to it), on the same part.
            if (_page == "fluxos") pageFlows.ShowAgain(flowPath, reactionId);
            if (said != null) pageFlows.Notice(said, good);
            return true;
        }

        // How many parts of `f` run `file`: its main, what a reaction runs,
        // where a reaction passes to.
        private static int UsesIn(Flow f, string file)
        {
            if (f == null || string.IsNullOrEmpty(file)) return 0;
            int n = string.Equals(f.Main, file, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            foreach (var r in f.AllReactions())
            {
                if (r.Act == "macro" && string.Equals(r.Macro, file, StringComparison.OrdinalIgnoreCase)) n++;
                if (r.Next != null && r.Next.Kind == "macro" && string.Equals(r.Next.Macro, file, StringComparison.OrdinalIgnoreCase)) n++;
            }
            return n;
        }

        // Salvar on a flow's macro: for all that use it, or a copy that only
        // this branch (or reaction) uses. Asked only when something else uses
        // it. What happened, in words (`good`: nothing went wrong).
        private string SaveFlowMacroSteps(string path, Macro source, List<Step> steps, string flowPath, string nodeId, string reactionId, out bool good, out bool written)
        {
            good = true;
            written = false;
            string name = Path.GetFileNameWithoutExtension(path);
            string file = FlowLibrary.MacroFileOf(path);
            List<FlowEntry> others;
            string error;
            if (!FlowLibrary.TryUsersOf(path, out others, out error)) { good = false; return "Passos não salvos. " + error; }
            others.RemoveAll(u => SamePath(u.Path, flowPath));
            Flow f = null;
            try { f = Flow.Load(flowPath); } catch { f = null; }
            bool elsewhereHere = UsesIn(f, file) > 1;
            bool inSlot = false;
            for (int i = 0; i < 2; i++)
                if ((i == 0 || TwoSlots) && (SamePath(_slots[i].Path, path) || (_slots[i].HasFlow && SamePath(_slots[i].FlowPath, flowPath)))) inSlot = true;
            bool isMain = nodeId == null && reactionId == null;   // 3.5.2: the main's steps
            string part = isMain ? "o principal deste fluxo" : nodeId != null ? "esta ramificação" : "esta reação";
            string choice = others.Count == 0 && !elsewhereHere && !SamePath(_slots[0].Path, path) && !(TwoSlots && SamePath(_slots[1].Path, path))
                ? "both" : AskSharedFlowMacro(name, others, elsewhereHere, inSlot, part);
            if (choice == "cancel") return "Edição cancelada. Os passos e o fluxo continuam como estavam.";
            var copy = source.Clone();
            copy.Steps = steps;
            try
            {
                // The part must still point to the exact file that was edited.
                var g = Flow.Load(flowPath);
                if (g == null) throw new IOException("o fluxo não pôde ser lido.");
                var node = nodeId != null ? g.FindNode(nodeId) : null;
                var reaction = nodeId == null && !isMain ? g.FindReaction(reactionId) : null;
                if (nodeId != null && node == null) throw new IOException("a ramificação não está mais no fluxo.");
                if (nodeId == null && !isMain && reaction == null) throw new IOException("a reação não está mais no fluxo.");
                if (isMain && !string.Equals(g.Main, file, StringComparison.OrdinalIgnoreCase)) throw new IOException("o principal do fluxo mudou.");
                if ((node != null && (node.Kind != "macro" || !string.Equals(node.Macro, file, StringComparison.OrdinalIgnoreCase))) ||
                    (reaction != null && (reaction.Act != "macro" || !string.Equals(reaction.Macro, file, StringComparison.OrdinalIgnoreCase))))
                    throw new IOException("o macro desta parte do fluxo mudou. Abra os passos novamente.");
                source.CheckSource(path);
                if (choice == "both")
                {
                    MacroLibrary.SaveOver(copy, path);
                    written = true;
                    ReloadSlotsUsing(path);
                    return "Passos do " + name + " salvos" + (others.Count > 0 || elsewhereHere || inSlot ? ": todos que o usam ficam com a nova versão." : ".");
                }
                string copyPath = MacroLibrary.Save(copy, name);
                written = true;
                string copyName = Path.GetFileNameWithoutExtension(copyPath);
                try
                {
                    string copyFile = FlowLibrary.MacroFileOf(copyPath);
                    if (copyFile == null) throw new IOException("a cópia não ficou na pasta da Biblioteca.");
                    if (isMain) g.Main = copyFile;
                    else if (node != null) node.Macro = copyFile; else reaction.Macro = copyFile;
                    FlowLibrary.SaveOver(g, flowPath);
                }
                catch (Exception ex)
                {
                    // Written, the copy is said: never an orphan in silence.
                    good = false;
                    return "A nova versão foi salva como \"" + copyName + "\" na Biblioteca, mas " + part + " não passou a usá-la: " + ex.Message;
                }
                ReloadSlotsUsing(path);
                return "A nova versão virou \"" + copyName + "\", e só " + part + " passou a usá-la; o " + name + " continua como estava.";
            }
            catch (Exception ex)
            {
                good = false;
                return "Os passos não foram salvos: " + ex.Message;
            }
        }

        // A slot holding the macro (or a flow) shows what the file has now.
        private void ReloadSlotsUsing(string path)
        {
            for (int i = 0; i < 2; i++)
            {
                var s = _slots[i];
                if ((i == 1 && !TwoSlots) || s.Running || s.Dirty) continue;
                if (s.HasFlow) { if (LoadFlowInto(s, s.FlowPath) == null) continue; }
                else if (SamePath(s.Path, path)) LoadInto(s, path);
            }
            RefreshAll();
        }

        // Closing the question never changes a macro or its association.
        private string AskSharedFlowMacro(string name, List<FlowEntry> others, bool elsewhereHere, bool inSlot, string part)
        {
            string copyName;
            try { copyName = MacroLibrary.UniqueName(name, null); } catch { copyName = name + " 2"; }
            var where = new List<string>();
            if (others.Count > 0)
            {
                var quoted = new List<string>();
                foreach (var u in others) quoted.Add("\"" + u.Name + "\"");
                where.Add((others.Count == 1 ? "no fluxo " : "nos fluxos ") + string.Join(", ", quoted.ToArray()));
            }
            if (elsewhereHere) where.Add("noutra parte deste fluxo");
            if (inSlot) where.Add("numa vaga do Controle");
            string message = "O " + name + " também é usado " + string.Join(" e ", where.ToArray()) + ".\n\n" +
                             "Salvar nos dois: todos ficam com a nova versão.\n" +
                             "Salvar como cópia: a nova versão vira \"" + copyName + "\" e só " + part + " passa a usá-la; o resto continua com o " + name + " de antes.";
            return ChooseSharedSave("Salvar os passos · " + name, message);
        }
    }
}
