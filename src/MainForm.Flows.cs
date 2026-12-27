using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.2: pictures of the game (capture, "procurar este botão") and flows.
    public partial class MainForm
    {
        // ------------------------------------------------------------------
        // The game as a picture

        // The game `macro` plays on, as a picture, and where its drawable
        // area is on the screen now. False with `why` when it cannot be seen.
        private bool TryGameViewFor(Macro macro, out IGameView view, out Func<Rectangle> area, out string why)
        {
            view = null;
            area = null;
            why = null;
            if (macro == null || macro.IsEmpty) { why = "Escolha um macro antes."; return false; }
            if (macro.IsAutoClick) { why = "Um autoclique não tem passos para procurar."; return false; }
            if (macro.IsDesktop)
            {
                if (!macro.IsBound)
                {
                    why = "Este macro não segue a janela de um jogo. Grave de novo com o jogo aberto para procurar imagens nele.";
                    return false;
                }
                IntPtr window;
                Rectangle outer;
                if (!TryResolveTargetWindow(macro, out window, out outer))
                {
                    why = AppIsRunning(macro)
                        ? "O " + macro.AppName + " está aberto, mas sem uma janela única visível. Deixe só uma, visível."
                        : "Abra o " + macro.AppName + " antes.";
                    return false;
                }
                var w = window;
                view = new DesktopGameView(delegate { return w; });
                area = delegate
                {
                    WindowGeometrySnapshot g;
                    return WindowGeometry.TryCapture(w, out g) ? g.ClientBounds : Rectangle.Empty;
                };
                return true;
            }
            if (_adb == null) { why = Adb.LastLocateReason ?? AdbMissingInfo; return false; }
            var adb = _adb;
            view = new EmulatorGameView(adb);
            area = delegate
            {
                RequestEmuSize();
                if (_emuSize.IsEmpty) return Rectangle.Empty;
                var s = Emulator.Locate(adb, _emuSize.Width, _emuSize.Height, _emuSizePid);
                return s == null || s.Minimized ? Rectangle.Empty : s.ScreenRect;
            };
            return true;
        }

        // One capture over the game of `macro`. The app's keys are let go
        // while it runs (the capture bar takes the record key for itself)
        // and come back after. Null: cancelled, or refused with `why`.
        internal CaptureResult RunCapture(CaptureRequest req, Macro macro, IList<Form> hide, out string why)
        {
            IGameView view;
            Func<Rectangle> area;
            if (!TryGameViewFor(macro, out view, out area, out why))
            {
                // A picture handed in needs no game: it is cut where it shows
                // (in the middle of the screen when the game cannot be found).
                if (req.Frozen == null) return null;
                why = null;
                view = null;
                area = null;
            }
            req.Key = _settings.RecordKey;
            bool hadKeys = _hotkeys != null && _hotkeys.IsOn(HotkeyManager.IdRecord);
            // With something running (a rehearsal's capture, the other slot
            // maybe driving the mouse), the app's keys stay: the record key is
            // the way out of every run, capture open or not. Such a capture is
            // of a picture handed in, which needs no key of its own.
            bool keepKeys = RunningCount > 0;
            if (_hotkeys != null && !keepKeys) _hotkeys.UnregisterAll();
            bool wasOpen = _dialogOpen;
            _dialogOpen = true;
            picker.Close();
            try
            {
                // Every window of the app steps aside: the game shows whole.
                var forms = new List<Form>();
                foreach (Form f in Application.OpenForms)
                    if (f.Visible && !(f is CaptureBar) && !(f is FreezeView)) forms.Add(f);
                if (hide != null) foreach (var f in hide) if (f != null && !forms.Contains(f)) forms.Add(f);
                return CaptureSession.Run(_theme, _settings, req, view, area, forms);
            }
            catch (Exception ex)
            {
                why = "Não consegui abrir a captura: " + ex.Message;
                return null;
            }
            finally
            {
                _dialogOpen = wasOpen;
                if (hadKeys && !keepKeys && !IsDisposed) RegisterHotkeys();
            }
        }

        internal IGameView GameViewFor(Macro macro, out string why)
        {
            IGameView view;
            Func<Rectangle> area;
            return TryGameViewFor(macro, out view, out area, out why) ? view : null;
        }

        // ------------------------------------------------------------------
        // A run begins (macro or flow): the slot's counters and the window

        private void MarkRunStarted(Slot slot, bool mine, string runNote) { MarkRunStarted(slot, mine, runNote, true); }

        // `compact`: the window may shrink to the strip (the setting). Not for
        // a recording (3.3.1): hidden meanwhile, the window comes back as it
        // was; shrunk and grown around a Hide/Show, it lost parts of its picture.
        private void MarkRunStarted(Slot slot, bool mine, string runNote, bool compact)
        {
            if (!IsFlowSession(slot))
            {
                _lastFlowSession = null;
                _lastFlowSessionIndex = -1;
                _resultPending = false;
            }
            slot.RunId++;
            // 3.5.8: a new run: the last one's line goes (a flow's own comes next, FlowRunBegan).
            slot.Track = null;
            slot.LastResult = null;
            slot.PauseWhy = "";
            slot.Freeze.Reset();
            slot.BlindShots = 0;
            slot.PhotoByWindow = false;
            slot.FreezeConfirming = false;
            slot.WatchNote = "";
            slot.FreezeRecoverTries = slot.AnchorRecoverTries = 0;
            slot.FreezeRecovering = slot.AnchorRecovering = false;
            slot.AnchorRecoverCycle = -1;
            slot.Running = true;
            slot.State = PlayerState.Running;
            slot.Cycles = 0;
            slot.Elapsed = TimeSpan.Zero;
            slot.Status = "Rodando";
            slot.RefusedWhy = "";   // it started: the last refusal is history
            slot.Ended = slot.EndedBadly = false;
            slot.RunNote = runNote ?? "";
            slot.NodeNote = "";
            if (mine)
            {
                btnPlay.Caption = "Parar";
                btnPlay.Icon = Icons.Stop;
                btnPlay.Role = ButtonRole.Danger;
                SetStatus("Rodando", _theme.Success);
                _infoHeldUntil = DateTime.MinValue;   // a new run starts on its own line
                ShowRunLine(slot);
            }
            RefreshSlots();
            UpdateRunControls();
            SyncClockTimer();
            if (_settings.CompactOnPlay && compact) EnterCompact();
            UpdateCompact();
            SyncCaptureExclusion();
            SyncKeysOverlay();
            SyncKeepAwake();
        }

        // While a flow, or a macro whose steps look for their button, runs on
        // the PC, this window (and its strip) stays out of the screen's
        // pictures: lying over the game it would be in the picture the run
        // compares, and a button under it would never be found.

        // For the tests: what Windows answers to a change of the window's
        // affinity (null in the app: Windows itself).
        internal static Func<IntPtr, bool, bool> SetExclusionForTests = null;

        private void SyncCaptureExclusion()
        {
            if (IsDisposed || !IsHandleCreated) return;
            bool want = false;
            for (int i = 0; i < 2; i++)
            {
                var s = _slots[i];
                if (s.Running && s.Macro != null && s.Macro.IsDesktop && (s.HasFlow || s.Macro.HasFinds)) want = true;
            }
            // Off the screen (hidden by a recording, or in OnVisibleChanged before
            // it shows) Windows refuses the change for this window and answers
            // 0 while it keeps the window out of the prints (a layered window,
            // the tests' usual one at Opacity 0, is answered the truth: it hid
            // this). Nothing is asked then: the window asks once it is back on
            // the screen (OnVisibleChanged, posted) and when the app is
            // activated. Asked hidden, the end of a recording left the window
            // out of every print, black in the person's.
            if (!Native.IsWindowVisible(Handle)) return;
            uint now;
            if (Native.GetWindowDisplayAffinity(Handle, out now) && (now == Native.WDA_EXCLUDEFROMCAPTURE) == want) return;
            var set = SetExclusionForTests;
            if (set != null) set(Handle, want);
            else Native.TrySetExcludedFromCapture(Handle, want);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            // Asked again once the window is on the screen: here it is not yet
            // (Windows would refuse and answer 0).
            if (Visible && IsHandleCreated) BeginInvoke((Action)SyncCaptureExclusion);
        }

        // For the tests: whether the window is out of the screen's pictures now, for Windows.
        internal bool ExcludedFromCaptureNow
        {
            get
            {
                uint now;
                return IsHandleCreated && Native.GetWindowDisplayAffinity(Handle, out now) && now == Native.WDA_EXCLUDEFROMCAPTURE;
            }
        }

        // One line in the day's log of this slot's macro or flow
        // (Macros\.observacao, beside the Vigia's).
        private void LogLine(Slot slot, string text) { LogLine(MacroName(slot), text); }

        // In the day report of `name` (a macro's or a flow's).
        private void LogLine(string name, string text)
        {
            try
            {
                var dir = MacroLibrary.WatchDir;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                var file = Path.Combine(dir, MacroLibrary.Sanitize(string.IsNullOrEmpty(name) ? "Sem nome" : name) + " " + DateTime.Now.ToString("yyyy-MM-dd") + ".txt");
                File.AppendAllText(file, DateTime.Now.ToString("HH:mm:ss") + "  " + text + "\n", new System.Text.UTF8Encoding(false));
            }
            catch { }
        }

        // ------------------------------------------------------------------
        // A flow in a slot

        private static void DropFlow(Slot slot)
        {
            slot.Flow = null;
            slot.FlowPath = "";
            slot.FlowMainPath = "";
        }

        // The flow a slot held when the app closed. Its main macro becomes
        // the slot's again (the flow may have changed it meanwhile).
        private static void LoadStoredFlow(Slot slot, string flowFile)
        {
            if (string.IsNullOrEmpty(flowFile)) return;
            if (LoadFlowInto(slot, Path.Combine(FlowLibrary.Dir, flowFile)) != null) DropFlow(slot);
        }

        // Puts the flow in `slot`: its main macro is the slot's macro (with
        // the flow's repeat), the flow rides along. Null, or why not; on a
        // refusal the slot is untouched.
        private static string LoadFlowInto(Slot slot, string flowPath)
        {
            string full;
            if (!FlowLibrary.TryNormalizeFlowPath(flowPath, out full) || !File.Exists(full)) return "Este fluxo não está mais na pasta Fluxos.";
            Flow f;
            try { f = Flow.Load(full); }
            catch (Exception ex) { return "Não consegui ler o fluxo: " + ex.Message; }
            if (f == null) return "Não consegui ler o fluxo.";
            Macro m;
            string mainPath;
            var why = MainMacroOf(f, out m, out mainPath);
            if (why != null) return why;
            m.LoopMode = f.LoopMode;
            m.MaxMinutes = f.MaxMinutes;
            slot.Macro = m;
            slot.Path = mainPath;
            slot.Dirty = false;
            slot.Flow = f;
            slot.FlowPath = full;
            slot.FlowMainPath = mainPath;
            return null;
        }

        private static string MainMacroOf(Flow f, out Macro m, out string mainPath)
        {
            m = null;
            mainPath = FlowLibrary.MacroPath(f.Main);
            if (string.IsNullOrEmpty(f.Main) || mainPath == null)
                return "O fluxo \"" + f.Name + "\" ainda não tem o primeiro macro. Escolha um em Fluxos.";
            try { m = Macro.Load(mainPath); } catch { m = null; }
            if (m != null && m.IsRecovered)
                return "Do primeiro macro só há um backup. Escolha uma cópia salva na Biblioteca.";
            if (m == null || m.IsEmpty)
                return "O primeiro macro do fluxo (\"" + Path.GetFileNameWithoutExtension(f.Main) + "\") não está na Biblioteca.";
            if (m.IsAutoClick) return "Um autoclique não pode ser o primeiro macro de um fluxo.";
            if (string.IsNullOrEmpty(m.Name)) m.Name = Path.GetFileNameWithoutExtension(mainPath);
            return null;
        }

        // The flow's file may have changed on the Fluxos page since it went
        // into the slot: read again (with its main macro, when that changed).
        private string RefreshSlotFlow(Slot slot)
        {
            if (!slot.HasFlow) return null;
            string full = slot.FlowPath;
            Flow f;
            // 3.5: a damaged file says what is wrong with it (it is there).
            try { f = Flow.Load(full); }
            catch (InvalidDataException ex) { return ex.Message; }
            catch { f = null; }
            if (f == null) return File.Exists(full) ? "O fluxo do Controle não pôde ser lido." : "O fluxo do Controle não está mais na pasta Fluxos.";
            Macro m;
            string mainPath;
            var why = MainMacroOf(f, out m, out mainPath);
            if (why != null) return why;
            if (!SamePath(mainPath, slot.FlowMainPath) || slot.Macro.SourceChanged(m))
            {
                if (slot.Dirty) return "O macro da etapa 1 mudou, e o do Controle tem mudanças não salvas. Duplique-o antes de abrir o fluxo de novo.";
                slot.Macro = m;
                slot.Path = mainPath;
                slot.FlowMainPath = mainPath;
                slot.Dirty = false;
            }
            if (!slot.Dirty)
            {
                slot.Macro.LoopMode = f.LoopMode;
                slot.Macro.MaxMinutes = f.MaxMinutes;
            }
            slot.Flow = f;
            return null;
        }

        // 3.6: alone in the Controle, a flow is of its first macro's kind,
        // which the Fluxos page may have changed: there is no Modo to say it.
        private void FollowFlowKind()
        {
            if (!TwoSlots && !IsFlowSession(Sel) && Sel.HasFlow && !Sel.Running) _settings.Target = Sel.Macro.Target;
        }

        // A flow slot's save: the flow's repeat goes to the flow's file, the
        // rest (speed, steps edited in Passos, a new take) to the main macro's
        // own file, which keeps its own repeat. Both read fresh first, so
        // nothing changed elsewhere is written over.
        private void SaveFlowSlot(Slot slot)
        {
            var f = Flow.Load(slot.FlowPath);
            if (f == null) throw new IOException("O fluxo do Controle não está mais na pasta Fluxos.");
            if (!SamePath(FlowLibrary.MacroPath(f.Main), slot.Path))
                throw new IOException("O primeiro macro do fluxo mudou. Abra o fluxo de novo.");
            slot.Macro.CheckSource(slot.Path);
            var disk = Macro.Load(slot.Path);
            if (disk == null) throw new IOException("O primeiro macro não está disponível.");
            f.LoopMode = slot.Macro.LoopMode;
            f.MaxMinutes = slot.Macro.MaxMinutes;
            FlowLibrary.SaveOver(f, slot.FlowPath);
            slot.Flow = f;
            var copy = slot.Macro.Clone();
            copy.LoopMode = disk.LoopMode;
            copy.MaxMinutes = disk.MaxMinutes;
            MacroLibrary.SaveOver(copy, slot.Path);
            slot.Macro.InheritSource(copy);
        }

        // ------------------------------------------------------------------
        // A macro that flows use gets new steps (Editar passos, Gravar de
        // novo): in all of them too, or as a copy? Always asked when a flow
        // uses it.

        // Dismissal is never consent to change a file or a flow association.
        private string AskSharedSave(Slot slot, string what)
        {
            if (slot == null || string.IsNullOrEmpty(slot.Path)) return "both";
            List<FlowEntry> users;
            string error;
            if (!FlowLibrary.TryUsersOf(slot.Path, out users, out error)) throw new IOException(error);
            if (slot.HasFlow) users.RemoveAll(u => SamePath(u.Path, slot.FlowPath));
            if (!slot.HasFlow && users.Count == 0) return "both";
            string name = Path.GetFileNameWithoutExtension(slot.Path);
            string copyName;
            try { copyName = MacroLibrary.UniqueName(name, null); } catch { copyName = name + " 2"; }
            var quoted = new List<string>();
            foreach (var u in users) quoted.Add("\"" + u.Name + "\"");
            string list = string.Join(", ", quoted.ToArray());
            string message;
            if (slot.HasFlow)
                message = "O " + name + " é o primeiro macro deste fluxo e também está na Biblioteca" +
                          (users.Count == 0 ? "" : (users.Count == 1 ? ", no fluxo " : ", nos fluxos ") + list) + ".\n\n" +
                          "Salvar nos dois: a Biblioteca e " + (users.Count == 0 ? "este fluxo" : "os fluxos") + " ficam com a nova versão.\n" +
                          "Salvar como cópia: a nova versão vira \"" + copyName + "\" e só este fluxo passa a usá-la; o " + name + " continua como está.";
            else
                message = "O " + name + " também é usado " + (users.Count == 1 ? "no fluxo " : "nos fluxos ") + list + ".\n\n" +
                          "Salvar nos dois: o macro e " + (users.Count == 1 ? "o fluxo ficam" : "os fluxos ficam") + " com a nova versão.\n" +
                          "Salvar como cópia: a nova versão vira \"" + copyName + "\" aqui, e " +
                          (users.Count == 1 ? "o fluxo continua" : "os fluxos continuam") + " com o " + name + " de antes.";
            if (what == "Nova gravação")
                message += "\nCancelar guarda a gravação à parte, na Biblioteca; o macro daqui e os fluxos não mudam.";
            return ChooseSharedSave(what + " · " + name, message);
        }

        private string ChooseSharedSave(string title, string message)
        {
            int c = Ask(title, message, new[] { "Cancelar", "Salvar como cópia", "Salvar nos dois" },
                new[] { ButtonRole.Ghost, ButtonRole.Neutral, ButtonRole.Accent });
            return c == 2 ? "both" : c == 1 ? "copy" : "cancel";
        }

        // Passos saved as a copy: the edited macro becomes a new file; a flow
        // in the slot moves to it, a macro slot takes it. The original file,
        // which the flows use, is not touched.
        private bool SaveEditAsCopy(Slot slot, List<Step> steps)
        {
            var copy = slot.Macro.Clone();
            copy.Steps = steps;
            // The copy keeps the file's own repeat (a flow's is its own).
            Macro disk = null;
            try { disk = Macro.Load(slot.Path); } catch { disk = null; }
            if (disk != null) { copy.LoopMode = disk.LoopMode; copy.MaxMinutes = disk.MaxMinutes; }
            // Let EditSteps retain the draft if the copy itself cannot be written.
            string copyPath = MacroLibrary.Save(copy, Path.GetFileNameWithoutExtension(slot.Path));
            if (slot.HasFlow)
            {
                if (!MoveFlowToCopy(slot, slot.FlowPath, copyPath)) return false;
            }
            else
            {
                slot.Macro = copy;
                slot.Path = copyPath;
                slot.Dirty = false;
                ResetSlotRuntime(slot);
            }
            PersistSlots();
            SetStatus("Salvo como cópia", _theme.Text);
            string copyName = Path.GetFileNameWithoutExtension(copyPath);
            lblInfo.Text = slot.HasFlow
                ? "O fluxo daqui passou a usar \"" + copyName + "\"; o macro original e os outros fluxos continuam como estavam."
                : "\"" + copyName + "\" está aqui e na Biblioteca com a nova versão; os fluxos continuam com o original.";
            RefreshAll();
            return true;
        }

        // The flow in `slot` now runs `copyPath` as its main macro.
        private bool MoveFlowToCopy(Slot slot, string flowPath, string copyPath)
        {
            try
            {
                var f = Flow.Load(flowPath);
                if (f == null) throw new IOException("O fluxo do Controle não pôde ser lido.");
                if (!SamePath(FlowLibrary.MacroPath(f.Main), slot.FlowMainPath))
                    throw new IOException("O primeiro macro do fluxo mudou. Abra o fluxo de novo.");
                var file = FlowLibrary.MacroFileOf(copyPath);
                if (file == null) throw new IOException("A cópia não ficou na Biblioteca.");
                f.Main = file;
                FlowLibrary.SaveOver(f, flowPath);
            }
            catch (Exception ex)
            {
                SetStatus("Cópia salva, fluxo não mudou", _theme.Warning);
                lblInfo.Text = "A cópia foi salva na Biblioteca, mas o fluxo não passou a usá-la: " + ex.Message;
                return false;
            }
            var why = LoadFlowInto(slot, flowPath);
            if (why != null) { SetStatus("O fluxo não voltou", _theme.Warning); lblInfo.Text = why; return false; }
            ResetSlotRuntime(slot);
            return true;
        }

        // ------------------------------------------------------------------
        // What the Fluxos page asks of the window

        string IPageHost.SlotFlowPath(int index)
        {
            if (index < 0 || index > 1 || (index == 1 && !TwoSlots)) return "";
            var choice = ControlChoice(index);
            return choice.HasFlow ? choice.FlowPath : "";
        }

        // The macro a flow names, from the library; null with why not.
        private static Macro FlowMacro(string macroFile, out string why)
        {
            why = null;
            var path = FlowLibrary.MacroPath(macroFile);
            Macro m = null;
            try { if (path != null && File.Exists(path)) m = Macro.Load(path); } catch { m = null; }
            if (m != null && m.IsRecovered) { why = "Do primeiro macro só há um backup. Escolha uma cópia salva na Biblioteca."; return null; }
            if (m == null || m.IsEmpty) why = "O primeiro macro (\"" + Path.GetFileNameWithoutExtension(macroFile ?? "") + "\") não está na Biblioteca.";
            return m == null || m.IsEmpty ? null : m;
        }

        CaptureResult IPageHost.CaptureOver(string macroFile, CaptureRequest request, out string why)
        {
            var m = FlowMacro(macroFile, out why);
            return m == null ? null : RunCapture(request, m, null, out why);
        }

        IGameView IPageHost.GameViewOf(string macroFile, out string why)
        {
            var m = FlowMacro(macroFile, out why);
            if (m != null && GameViewForTests != null) return GameViewForTests(m);
            return m == null ? null : GameViewFor(m, out why);
        }

        bool IPageHost.UseFlow(string flowPath, out string why)
        {
            // Checked while still on the page: a refusal is said there.
            var probe = new Slot();
            why = LoadFlowInto(probe, flowPath);
            if (why != null) return false;
            if (!CanUseInSlot(_sel, probe.Macro, probe.Path, out why)) return false;
            GoToPage("controle");
            if (OnPage) { why = "Não consegui voltar ao Controle."; return false; }
            string refused;
            if (!LoadFlowIntoSelected(flowPath, out refused))
            {
                SetStatus("O fluxo não entrou", _theme.Warning);
                lblInfo.Text = refused ?? "";
            }
            else KeepChoiceIn(_sel);
            return true;
        }

        // A flow renamed (to) or sent to its Lixeira (to == null) on the page.
        // A slot holding it follows the new name; one whose flow left keeps
        // the main macro, as a macro of its own.
        void IPageHost.FlowMoved(string from, string to)
        {
            FlowResultMoved(from, to);   // 3.5.8
            PreparedFlowMoved(from, to);
            _settings.RecentFlowMoved(Path.GetFileName(from), to == null ? null : Path.GetFileName(to));   // 3.5.19
            // 3.5: a flow's new macro waiting for its take follows its flow: renamed,
            // it is tied there (and a slot that held that flow gets it back under
            // the new name); sent to the Lixeira, the wait ends and the slot comes
            // back as it was.
            var rec = _flowRecord;
            if (rec != null)
            {
                if (SamePath(rec.Loan.FlowBefore, from)) rec.Loan.FlowBefore = to ?? "";
                if (SamePath(rec.Target.FlowPath, from))
                {
                    if (to == null)
                    {
                        string flowName = rec.Target.FlowName;
                        if (GiveUpFlowRecord(rec.Loan.Index))
                        {
                            SetStatus("Macro novo deixado de lado", _theme.Text);
                            lblInfo.Text = "O fluxo " + flowName + " foi para a Lixeira: o macro novo não será gravado para ele, e o Controle voltou ao que tinha.";
                        }
                    }
                    else
                    {
                        rec.Target.FlowPath = to;
                        try { var moved = Flow.Load(to); if (moved != null && !string.IsNullOrEmpty(moved.Name)) rec.Target.FlowName = moved.Name; } catch { }
                        SayFlowRecordWaits(rec);   // the new name, on the Controle
                    }
                }
            }
            for (int i = 0; i < 2; i++)
            {
                var s = _slots[i];
                if (!s.HasFlow || !SamePath(s.FlowPath, from)) continue;
                if (to != null && LoadFlowInto(s, to) == null) { ResetSlotRuntime(s); continue; }
                var main = s.Path;
                DropFlow(s);
                if (LoadInto(s, main)) ResetSlotRuntime(s);
                else { PutBlankMacroInSlot(i, s.Macro.Target); s.Before = ""; }
            }
            PersistSlots();
        }

        // The Fluxos page (or the list) puts a flow in the selected slot.
        internal bool LoadFlowIntoSelected(string flowPath, out string why)
        {
            why = null;
            if (_mode != Mode.Idle) { why = "Pare o macro antes de trocar."; return false; }
            if (!EnsureSlotSaved(_sel)) { why = "O que mudou no macro do Controle ainda não foi salvo."; return false; }
            var probe = new Slot();
            why = LoadFlowInto(probe, flowPath);
            if (why != null) return false;
            if (!CanUseInSlot(_sel, probe.Macro, probe.Path, out why)) return false;
            if (_macro.IsAutoClick && !string.IsNullOrEmpty(Sel.Path)) Sel.LastAuto = Sel.Path;
            LoadFlowInto(Sel, flowPath);
            ResetSlotRuntime(Sel);
            if (!TwoSlots) _settings.Target = Sel.Macro.Target;
            if (PersistSlots())
            {
                SetStatus("Pronto", _theme.Text);   // (the card says what it does)
                lblInfo.Text = "";
            }
            RefreshAll();
            return true;
        }
    }
}
