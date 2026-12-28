using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.3: recording a round of a flow. The main macro plays for real (or the
    // person plays) while the game is photographed once a second; the flow's
    // reactions are then built on the photos, calmly, instead of on the live
    // game. The app's window steps aside and only a small bar shows (never in
    // a photo): Parar or the record key end it, and the recording goes with
    // the flow, in the place of the one before.
    // 3.3.1: all of it is the flow's. It is asked on a sheet of the flow, the
    // window steps aside from the page it was asked on (never through the
    // Controle, never shrunk to the strip) and comes back to it, and the slot
    // it ran in is given back as it was. A recording that stopped by itself
    // leaves the one before in the flow until the person chooses.
    public partial class MainForm
    {
        private RoundTake _pendingTake;   // asked for, not started yet (the emulator is asked first)
        private RoundTake _activeTake;    // recording now
        private bool _takeMainPlays;          // the last answer: "Fotografar outra rodada" opens with it

        // Dispose need not raise FormClosing. Called after the players stop,
        // so a take cannot retain its own timer/window/writer when its owner
        // is discarded directly. Normal closing already clears _activeTake.
        private void DisposeRoundTake()
        {
            var take = _activeTake;
            _activeTake = null;
            _pendingTake = null;
            if (take != null) take.EndOnClose();
        }

        // For the tests: the picture a flow's run looks at, instead of the
        // game's window on the screen (null in the app).
        internal static Func<Macro, IGameView> GameViewForTests = null;

        // For the tests: the window in front, as a flow's run and a recording
        // see it (null in the app). A test process cannot always take the
        // front from Windows; the test says which of its windows is there.
        internal static Func<IntPtr> ForegroundForTests = null;

        // For the tests: puts a window in front (null in the app).
        internal static Action<IntPtr> ToFrontForTests = null;

        private static void ToFront(IntPtr window)
        {
            var f = ToFrontForTests;
            if (f != null) f(window); else Native.SetForegroundWindow(window);
        }

        private static IntPtr Foreground()
        {
            var f = ForegroundForTests;
            return f != null ? f() : Native.GetForegroundWindow();
        }

        // For the tests: whether opening the app deletes old recordings (true in the app).
        internal static bool CleanRecordingsAtStart = true;
        // For the tests: set when the start's cleaning is done (null in the app).
        internal static Action<List<string>> RecordingsCleanedForTests = null;

        // The recordings unused for longer than the settings say go, off the
        // window's thread (a folder of photos takes a moment to delete).
        private void CleanRecordingsLater()
        {
            if (!CleanRecordingsAtStart) return;
            int days = _settings.RecordingKeepDays;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<string> gone;
                try { gone = RoundRecordings.Cleanup(days, DateTime.Now, null); }
                catch { gone = new List<string>(); }
                var done = RecordingsCleanedForTests;
                if (done != null) done(gone);
            });
        }

        private RoundTake PendingTakeFor(int index)
        {
            return _pendingTake != null && _pendingTake.SlotIndex == index ? _pendingTake : null;
        }

        // A recording asked for or running: the keys act on it where it is,
        // and the window stays on the page it was asked on.
        private bool Taking { get { return _activeTake != null || _pendingTake != null; } }

        private void StartTake(int index, string flowPath, bool mainPlays, string target, string expectedAfter)
        {
            // One thing asked for a slot at a time: a rehearsal asked before is let go.
            if (_pendingRehearsal != null && _pendingRehearsal.SlotIndex == index) _pendingRehearsal = null;
            _pendingTake = new RoundTake(this, index, flowPath, mainPlays) { ViewerTarget = target, ExpectedAfter = expectedAfter };
            StartPlaying(index);
        }

        private void BeginTake(RoundTake t, RoundRecorder recorder, Slot slot, Flow flow, Macro main, Func<Rectangle> gameArea)
        {
            if (_activeTake != null) _activeTake.End("Parado", "");
            _activeTake = t;
            t.Begin(recorder, slot, flow, main, gameArea);
        }

        // ------------------------------------------------------------------
        // The slot a recording or a rehearsal borrows (3.3.1)

        // What the selected slot held before the flow went into it for a
        // recording or a rehearsal asked on the Fluxos page. Only a flow
        // chosen in the Controle ("Rodar de verdade" after a rehearsal too)
        // stays there: this is given back at the end.
        private sealed class SlotLoan
        {
            public int Index;
            public string FlowPath = "";
            public string Path = "";
            public string FlowBefore = "";
            public string Target = "";
            public string LastAuto = "", LastEmu = "", LastPc = "", Before = "";
            public string SettingsTarget = "";
            public Macro Blank;     // an empty slot's own macro (its speed and repeat), not the flow's
        }

        private SlotLoan _loan;

        // The flow into the selected slot, remembering what it held. False
        // with `why`: nothing changed.
        private bool LendSelectedSlot(string flowPath, out string why)
        {
            // 3.5: a flow's new macro waits for its take in a slot: that ends
            // first (recorded, or given up with Voltar ao fluxo).
            if (_flowRecord != null) { why = FlowRecordWaits; return false; }
            var s = Sel;
            var loan = new SlotLoan
            {
                Index = _sel,
                FlowPath = flowPath ?? "",
                Path = s.Path ?? "",
                FlowBefore = s.HasFlow ? s.FlowPath : "",
                Target = s.Macro != null ? s.Macro.Target : _settings.Target,
                LastAuto = s.LastAuto, LastEmu = s.LastEmu, LastPc = s.LastPc, Before = s.Before,
                SettingsTarget = _settings.Target,
                Blank = string.IsNullOrEmpty(s.Path) && !s.HasFlow ? s.Macro : null
            };
            if (!LoadFlowIntoSelected(flowPath, out why)) return false;
            // The one of a flow normalised on the way in: the path it has in the slot.
            loan.FlowPath = Sel.FlowPath;
            _loan = loan;
            return true;
        }

        // The slot back as it was, once nothing of the loan runs or waits.
        // `force`: the app closes (its players already stopped, their ends
        // not yet told). A slot changed since (the person put something else
        // in it) keeps what it has.
        private void ReturnLoan(bool force)
        {
            // The page's keys go back to it too, once nothing asked there waits
            // or runs (a refusal after BlueStacks answered left them held).
            if (!force) LetPageKeysGo();
            var loan = _loan;
            if (loan == null) return;
            var s = _slots[loan.Index];
            if (!force)
            {
                if (s.Running || PendingTakeFor(loan.Index) != null || PendingRehearsalFor(loan.Index) != null) return;
                if (_activeTake != null && _activeTake.SlotIndex == loan.Index) return;
                if (_activeRehearsal != null && _activeRehearsal.SlotIndex == loan.Index) return;
                if (_playProbe[loan.Index] != 0) return;
            }
            _loan = null;
            if (!(s.HasFlow && SamePath(s.FlowPath, loan.FlowPath))) return;
            GiveBack(loan, force);
        }

        // The slot of `loan` as it was before: its flow, its macro, or empty
        // with its own speed and repeat (3.5: also after a macro recorded for
        // a flow in it).
        // What the last GiveBack could not give back, in words (null: all of it).
        private string GiveBackClash;

        private void GiveBack(SlotLoan loan, bool force)
        {
            var s = _slots[loan.Index];
            bool back = false;
            if (loan.FlowBefore.Length > 0 && LoadFlowInto(s, loan.FlowBefore) == null) back = true;
            if (!back && loan.Path.Length > 0) back = LoadInto(s, loan.Path);
            if (!back && loan.Blank != null)
            {
                // Empty as it was, with its own speed and repeat (not the flow's).
                DropFlow(s);
                s.Macro = loan.Blank;
                s.Path = "";
                s.Dirty = false;
                back = true;
            }
            if (!back) PutBlankMacroInSlot(loan.Index, loan.Target);
            // 3.5: the other slot took this one's device meanwhile (the person's
            // later choice): what came back is let go, and said (GiveBackClash),
            // never a pair that cannot run.
            GiveBackClash = null;
            string clash;
            if (!CanUseInSlot(loan.Index, s.Macro, s.Path, out clash))
            {
                string name = s.HasFlow && s.Flow != null && !string.IsNullOrEmpty(s.Flow.Name) ? s.Flow.Name : MacroName(s);
                DropFlow(s);
                PutBlankMacroInSlot(loan.Index, UsesMouse(_slots[1 - loan.Index].Macro) ? "emulator" : "desktop");
                GiveBackClash = "\"" + name + "\" não voltou para o Controle: " + clash + " Ele continua na Biblioteca.";
                if (!force) { SetStatus("O macro não voltou", _theme.Warning); lblInfo.Text = GiveBackClash; }
            }
            s.LastAuto = loan.LastAuto;
            s.LastEmu = loan.LastEmu;
            s.LastPc = loan.LastPc;
            s.Before = loan.Before;
            ResetSlotRuntime(s);
            if (!TwoSlots && loan.SettingsTarget.Length > 0) _settings.Target = loan.SettingsTarget;
            PersistSlots();
            if (!force) RefreshAll();
        }

        // The person put a flow in this slot for good (the list of Trocar,
        // "Rodar de verdade"): nothing lent there comes back over it.
        private void KeepChoiceIn(int index)
        {
            if (_loan == null || _loan.Index != index) return;
            _loan = null;
            PersistSlots();   // saved while lent as it was before: now as it is
        }

        // On a page, with the app in front, the keys go back to the page's
        // fields once no recording is asked or running there (3.3.1).
        private void LetPageKeysGo()
        {
            if (OnPage && !Taking && _openViewer == null && _hotkeys != null && (ContainsFocus || Foreground() == Handle)) _hotkeys.UnregisterAll();
        }

        // While a recording asked on the Fluxos page waits for BlueStacks,
        // the page waits too: nothing there may change the flow or the slot
        // it borrowed (another choice, renaming or the Lixeira meanwhile
        // undid the choice or left the flow in the slot) (3.3.1).
        private void SyncPageWait()
        {
            if (pageFlows == null) return;
            pageFlows.Waiting(_pendingTake == null ? null
                              : Probing ? "Esperando o BlueStacks responder para começar a fotografar…"
                              : "Preparando a rodada das fotos…");
        }

        // ------------------------------------------------------------------
        // The sheet (3.3.1)

        // For the tests: answers the sheet instead of showing it (null in the app).
        internal static Func<RoundSheet, int> SheetForTests = null;

        private int AskSheet(SheetInfo info)
        {
            if (_leaving) return -1;
            picker.Close();
            bool wasOpen = _dialogOpen;
            _dialogOpen = true;
            try
            {
                using (var sheet = new RoundSheet(_theme, _settings, info))
                {
                    sheet.PlaceOver(this);
                    if (SheetForTests != null) return SheetForTests(sheet);
                    sheet.ShowDialog(this);
                    return sheet.Choice;
                }
            }
            catch (Exception ex)
            {
                // Said where the person is (the Fluxos page hides the status line).
                SayTake("Não consegui abrir", ex.Message, false, true);
                return -1;
            }
            finally { _dialogOpen = wasOpen; }
        }

        // "Tela do PC · Roblox" or "Emulador", as the page says it.
        private static string WhereItPlays(Macro main)
        {
            return main.IsDesktop && !string.IsNullOrEmpty(main.AppName) ? "Tela do PC · " + main.AppName : main.TargetLabel;
        }

        // 3.5.1: how a recording or a rehearsal starts when the record key
        // starts it: the app goes to the game, and the key there is the go.
        private string GoNote(Macro main, string what)
        {
            string key = _settings.RecordKey.Display();
            return "No jogo, aperte " + key + ": o " + main.Name + " começa, e " + what + " com ele." +
                   (main.IsDesktop ? " Depois, não mexa no mouse: ele é do macro." : "");
        }

        // How the run starts, by the countdown of Ao rodar (the person's own).
        private string StartNote(Macro main)
        {
            int n = Math.Max(0, _settings.CountdownSec);
            string who = "O " + main.Name;
            if (main.IsDesktop)
                return n > 0 ? "No PC, o " + main.Name + " começa " + n + " s depois do clique: é o tempo de soltar o mouse."
                             : who + " começa assim que você clicar: solte o mouse logo depois.";
            return n > 0 ? who + " começa " + n + " s depois do clique." : who + " começa assim que você clicar.";
        }

        private static int ReadyReactions(Flow f)
        {
            int ready = 0;
            foreach (var r in f.EnabledReactions())
                if (FlowScope.Ready(r)) ready++;
            return ready;
        }

        private SheetInfo RecordSheet(Flow f, Macro main, RoundRecording before)
        {
            string app = string.IsNullOrEmpty(main.AppName) ? "jogo" : main.AppName;
            int ready = ReadyReactions(f);
            string which = f.AllReactions().Count > ready ? " prontas" : " do fluxo";
            bool byKey = KeyToStart;
            string key = _settings.RecordKey.Display();
            var info = new SheetInfo
            {
                Title = "Fotografar uma rodada",
                Ask = "quem joga enquanto ele tira as fotos?",
                StartCaption = byKey ? "Ir para o jogo" : "Começar",
                FlowName = string.IsNullOrEmpty(f.Name) ? "Fluxo" : f.Name,
                MainText = main.Name + " roda de verdade, como numa rodada, e você só olha." +
                           (ready == 0 ? "" : ready == 1 ? " A reação" + which.TrimEnd('s') + " também age." : " As " + ready + " reações" + which + " também agem."),
                MeText = "Nada é clicado. Você joga com a mão e ele só fotografa.",
                MainChosen = _takeMainPlays,
                MainNote = byKey ? GoNote(main, "as fotos") : StartNote(main),
                MeNote = byKey ? "No jogo, aperte " + key + " quando for jogar: as fotos começam na hora."
                       : main.IsDesktop ? "Você joga: a primeira foto sai quando o " + app + " estiver na frente."
                                        : "Você joga: a primeira foto sai quando o emulador responder.",
                StopText = "Para parar: Parar, na faixa, ou",
                StopKey = _settings.RecordKey.Display()
            };
            info.Fact(Icons.Camera, "Até 1 foto por segundo", "Só quando a tela muda, por até " + RoundRecorder.MaxMinutes + " minutos");
            info.Fact(Icons.Window, main.IsDesktop ? "Só a janela do " + app : "Só a tela do emulador", "Fica neste computador, até uns 180 MB");
            DateTime at;
            if (before != null)
                info.Replace = "Este fluxo já tem fotos" + (RoundRecording.TryParseTime(before.Started, out at) ? ", de " + at.ToString("dd/MM HH:mm") : "") +
                               ". As novas tomam o lugar delas quando você terminar; se a rodada parar sozinha, as de antes ficam. As reações que você já montou não mudam.";
            return info;
        }

        bool IPageHost.RecordRound(string flowPath, out string why, string target, string expectedAfter)
        {
            why = null;
            Flow f = null;
            try { f = Flow.Load(flowPath); } catch (Exception ex) { why = "Não consegui ler o fluxo: " + ex.Message; return false; }
            if (f == null) { why = "Não consegui ler o fluxo."; return false; }
            for (int i = 0; i < 2; i++)
                if (_slots[i].Running)
                {
                    why = i == _sel ? "Pare o que está rodando antes de fotografar uma rodada."
                                    : "Há outro macro rodando. Pare antes de fotografar: a rodada precisa do jogo só para ela.";
                    return false;
                }
            if (Probing) { why = "Espere o BlueStacks responder antes de fotografar uma rodada."; return false; }
            if (_flowRecord != null) { why = FlowRecordWaits; return false; }
            var probe = new Slot();
            why = LoadFlowInto(probe, flowPath);
            if (why != null) return false;
            int channel = FlowChannelFor(probe.Macro);
            if (channel < 0 || !CanUseInSlot(channel, probe.Macro, probe.Path, out why)) return false;
            var before = RoundRecordings.Open(f.Recording);
            int c = AskSheet(RecordSheet(f, probe.Macro, before));
            if (c < 1) return false;
            bool mainPlays = c == 2;
            _takeMainPlays = mainPlays;
            if (!PrepareFlowSession(flowPath, out channel, out why))
            {
                SayTake("As fotos não começaram", why ?? "", false, true);
                return false;
            }
            // On a page the app's keys are let go (a name can be typed there):
            // the run needs the emergency key, and the person stops it from the game.
            if (OnPage) RegisterHotkeys();
            if (!TryStartFlowAction(channel, delegate { StartTake(channel, flowPath, mainPlays, target, expectedAfter); }, out why)) return false;
            SyncPageWait();
            // Refused at once (the game closed, the disk full): said already,
            // and the slot given back; the page in front takes its keys again.
            if (!Taking) ReturnFlowSession(false);
            return true;
        }

        // Said on the Controle's status line, and on the Fluxos page when the
        // person is there (the status line is out of sight then).
        private void SayTake(string headline, string text, bool good, bool onPage)
        {
            SetStatus(headline, good ? _theme.Success : _theme.Warning);
            lblInfo.Text = text ?? "";
            if (onPage && _page == "fluxos") pageFlows.Notice(string.IsNullOrEmpty(text) ? headline + "." : headline + ": " + text, good);
        }

        // "4:00 · 240 fotos · 37 MB, de 25/09 10:32"
        internal static string DescribeRecording(RoundRecording r)
        {
            if (r == null) return "";
            string when = "";
            DateTime t;
            if (RoundRecording.TryParseTime(r.Started, out t)) when = ", de " + t.ToString("dd/MM HH:mm");
            return TakeClock(r.DurationMs) + " · " + (r.Shots.Count == 1 ? "1 foto" : r.Shots.Count + " fotos") + " · " + RoundRecorder.SizeText(r.Bytes) + when;
        }

        // "4:00, de 25/09 06:10"
        internal static string ShortRecording(RoundRecording r)
        {
            if (r == null) return "";
            DateTime t;
            return TakeClock(r.DurationMs) + (RoundRecording.TryParseTime(r.Started, out t) ? ", de " + t.ToString("dd/MM HH:mm") : "");
        }

        internal static string TakeClock(long ms)
        {
            long s = Math.Max(0, ms) / 1000;
            return (s / 60) + ":" + (s % 60).ToString("00");
        }

        // Replace only the recording the user saw when this take started.
        // Finishing the writer and deciding to keep a partial take can both be delayed.
        internal static string LinkRecordingIfCurrent(string flowPath, RoundRecording saved, string expected, out string replaced)
        {
            replaced = null;
            try
            {
                var current = saved != null && saved.Finished ? RoundRecordings.Open(saved.Id) : null;
                if (current == null || !current.Finished || current.Ended != saved.Ended || current.Shots.Count == 0 ||
                    current.Shots.Count != saved.Shots.Count || current.Photos != saved.Photos)
                    return "o índice das fotos está incompleto";
                var f = Flow.Load(flowPath);
                if (f == null) return "o arquivo do fluxo não pôde ser lido";
                var old = f.Recording;
                if (old != (expected ?? ""))
                    return "as fotos do fluxo mudaram enquanto estas eram salvas";
                f.Recording = saved.Id;
                FlowLibrary.SaveOver(f, flowPath);
                if (!string.IsNullOrEmpty(old) && old != saved.Id)
                {
                    replaced = old;
                    if (!RoundRecordings.UsedByAnotherFlow(old, flowPath)) RoundRecordings.Delete(old);
                }
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        // How a recording ended, for its window (3.3.1).
        internal sealed class TakeEnd
        {
            public string Reason = "";      // the words saved with it
            public string Detail = "";      // what the run said of it (which step, why)
            public bool Problem;            // it stopped by itself, by a problem
            public bool Pending;            // the one before stays in the flow until the person chooses
            public string BeforeId;
            public string BeforeText = "";  // "4:00, de 25/09 06:10"
        }

        // After the recording was written (the window's thread).
        private void AfterTake(RoundTake t, RoundRecording saved, string error)
        {
            if (IsDisposed || _disposedOrClosing) return;
            // In the flow's day report, where its run was (the slot holds what
            // it had before by now).
            string log = t.LogName;
            if (saved == null || !saved.Finished || error != null)
            {
                if (saved != null && error == null) error = "o índice das fotos está incompleto";
                bool kept = RoundRecordings.Exists(t.Before);
                if (error == null && t.StoppedEarly)
                    SayTake("Cancelada antes de começar", "nenhuma foto foi guardada" + (kept ? "; as fotos de antes continuam no fluxo." : "."), false, true);
                else
                    SayTake("Nenhuma foto guardada", error != null ? "Não consegui guardar as fotos: " + error
                                                : t.EverFed ? "Nenhuma foto foi guardada."
                                                : "Parou antes da primeira foto" + (t.Desktop ? " (a foto só sai com o jogo na frente)." : ".") +
                                                  (kept ? " As fotos de antes continuam no fluxo." : ""), false, true);
                LogLine(log, "fotos da rodada: nenhuma guardada" + (t.StoppedEarly ? " · cancelada na contagem" : "") + (error != null ? " · " + error : ""));
                return;
            }
            // Stopped by a problem with a good one before: that one stays,
            // until the person keeps this one (or makes a reaction on it).
            bool pending = t.Problem && !string.IsNullOrEmpty(t.Before) && t.Before != saved.Id;
            var before = pending ? RoundRecordings.Open(t.Before) : null;
            string replaced = null, linkError = null;
            if (!pending) linkError = LinkRecordingIfCurrent(t.FlowPath, saved, t.Before, out replaced);
            LogLine(log, "fotos da rodada: " + DescribeRecording(saved) + " · " + saved.EndReason +
                          (pending ? " · as de antes ficam até a escolha" : "") + (linkError != null ? " · não entraram no fluxo: " + linkError : ""));
            if (linkError != null)
            {
                SayTake("Fotos sem fluxo", "As fotos foram guardadas, mas não consegui ligá-las ao fluxo: " + linkError + ". Elas ficam na pasta Gravações.", false, true);
                return;
            }
            string ended = saved.EndReason == RoundTake.ByYou ? "" : " · terminou: " + saved.EndReason;
            SayTake(t.Problem ? "A rodada parou sozinha" : "Fotos da rodada prontas", DescribeRecording(saved) + ended + ".", !t.Problem, false);
            var end = new TakeEnd
            {
                Reason = saved.EndReason ?? "",
                Detail = t.Detail ?? "",
                Problem = t.Problem,
                Pending = pending,
                BeforeId = t.Before,
                BeforeText = pending && before == null ? "não consegui abri-las agora" : ShortRecording(before)
            };
            // It opens by itself: the reactions are made on it (3.5.5: on the
            // line's end, when the flow's line has one).
            OpenRecordingViewer(t.FlowPath, null, saved, end, log, t.ViewerTarget ?? RecordingViewer.LineTarget, -1, t.ExpectedAfter);
        }

        // For the tests: shows the recording's window instead of the modal
        // loop and returns the reaction saved there (null in the app).
        internal static Func<RecordingViewer, string> ShowViewerForTests = null;

        void IPageHost.OpenRecording(string flowPath, string reactionId, string nodeId, int image, string expectedAfter)
        {
            OpenRecordingViewer(flowPath, reactionId, null, null, null, nodeId, image, expectedAfter);
        }

        // 3.3.3: "Escolher na gravação" from the reaction's window. The flow's
        // recording opens over that window, where the reaction was cut, with
        // the window's copy of it (not the file's: it may have changed there);
        // what is chosen goes back to the window, which saves it with its OK.
        ReactionPick IPageHost.PickInRecording(string flowPath, Reaction working, IWin32Window owner, out string why)
        {
            why = null;
            if (working == null) return null;
            Flow f = null;
            string unread = "";
            try { f = Flow.Load(flowPath); } catch (Exception ex) { f = null; unread = " " + ex.Message; }
            var rec = f == null ? null : RoundRecordings.Open(f.Recording);
            if (rec == null || rec.Shots.Count == 0)
            {
                why = f == null ? "Não consegui ler o fluxo." + unread : "Este fluxo não tem fotos de uma rodada (ou elas foram apagadas). Fotografe uma para escolher a tela nelas.";
                return null;
            }
            RoundRecordings.Touch(rec.Id, DateTime.Now);
            var before = _openViewer;
            bool wasOpen = _dialogOpen;
            _dialogOpen = true;
            try
            {
                using (var v = new RecordingViewer(_theme, _settings, rec, flowPath, working.Id, 0, working))
                {
                    _openViewer = v;
                    if (ShowViewerForTests != null) ShowViewerForTests(v);
                    else v.ShowDialog(owner ?? this);
                    return v.Picked;
                }
            }
            catch (Exception ex) { why = "Não consegui abrir as fotos: " + ex.Message; return null; }
            finally { _openViewer = before; _dialogOpen = wasOpen; }
        }

        internal void OpenRecordingViewer(string flowPath, string reactionId) { OpenRecordingViewer(flowPath, reactionId, null, null, null); }

        // The recording's window, open now (its keys say why they do not act).
        private RecordingViewer _openViewer;

        // The flow's recording in its window (or `given`, one that stopped by
        // itself and waits for the person's choice, with how it `end`ed). A
        // reaction saved there shows on the Fluxos page. `reactionId`:
        // "Escolher na gravação" of that reaction (it opens where the
        // reaction was cut, to cut again).
        // `log`: the flow's day report (null: named after the flow).
        // 3.5: `nodeId`: the branch a new reaction made there goes to ("" the main).
        private void OpenRecordingViewer(string flowPath, string reactionId, RoundRecording given, TakeEnd end, string log, string nodeId = "", int image = -1, string expectedAfter = null)
        {
            Flow f = null;
            string unread = "";
            try { f = Flow.Load(flowPath); } catch (Exception ex) { f = null; unread = " " + ex.Message; }
            var rec = given ?? (f == null ? null : RoundRecordings.Open(f.Recording));
            if (rec == null || rec.Shots.Count == 0)
            {
                string said = f == null ? "Não consegui ler o fluxo." + unread : "Este fluxo não tem fotos de uma rodada (ou elas foram apagadas). Fotografe uma para montar as reações nelas.";
                // From the Fluxos page: said there (the status line is on Controle).
                if (_page == "fluxos") { pageFlows.ShowAgain(flowPath, reactionId); pageFlows.Notice(said, false); return; }
                SetStatus("Sem fotos da rodada", _theme.Warning);
                lblInfo.Text = said;
                return;
            }
            // Opened now: "sem uso" counts from here.
            RoundRecordings.Touch(rec.Id, DateTime.Now);
            string saved = null, failed = null;
            int savedCount = 0;   // 3.5.5: the window stays open after each new one
            bool again = false, kept = end == null || !end.Pending;
            MacroForReaction macroFor = null;   // 3.5.2: Gravar um macro novo, chosen in the Ação step
            int replacedImage = -1;             // 3.5.2: of several pictures, the one replaced
            bool live = false, added = false;   // 3.6: the game's screen instead; one more photo of a reaction
            bool wasOpen = _dialogOpen;
            _dialogOpen = true;
            try
            {
                using (var v = new RecordingViewer(_theme, _settings, rec, flowPath, reactionId, 0, null, image))
                {
                    if (_page == "fluxos" && !string.IsNullOrEmpty(reactionId) && !pageFlows.PhotoCurrent(flowPath, reactionId, v))
                    {
                        pageFlows.ShowAgain(flowPath, reactionId);
                        pageFlows.Notice(ReactionPhoto.Changed, false);
                        return;
                    }
                    v.End = end;
                    if (_page == "fluxos") pageFlows.BindTeaching(v, flowPath, nodeId);
                    v.SetTarget(nodeId, expectedAfter);
                    if (end != null && end.Pending)
                        v.KeepPending = delegate
                        {
                            string replaced;
                            var err = LinkRecordingIfCurrent(flowPath, rec, end.BeforeId, out replaced);
                            if (err == null)
                            {
                                kept = true;
                                LogLine(log ?? (f != null && !string.IsNullOrEmpty(f.Name) ? f.Name : Path.GetFileNameWithoutExtension(flowPath)),
                                        "fotos da rodada: as da rodada que parou sozinha ficaram no lugar das de antes");
                            }
                            return err;
                        };
                    _openViewer = v;
                    if (ShowViewerForTests != null) saved = ShowViewerForTests(v);
                    else
                    {
                        v.ShowDialog(this);
                        saved = v.SavedReactionId;
                    }
                    savedCount = Math.Max(v.SavedCount, saved != null ? 1 : 0);
                    again = v.RerecordRequested;
                    macroFor = v.RecordMacroFor;
                    replacedImage = v.ReplacedImage;
                    live = v.LiveRequested;
                    added = v.PhotoAdded;
                }
            }
            catch (Exception ex) { failed = "Não consegui abrir as fotos: " + ex.Message; }
            finally { _openViewer = null; _dialogOpen = wasOpen; }
            // One that stopped by itself and was not kept goes: the flow keeps
            // the one it had (also when the app closes with the window open:
            // it was left in Gravações with no flow).
            bool discarded = !kept && !RoundRecordings.UsedByAnotherFlow(rec.Id, null) && RoundRecordings.Delete(rec.Id);
            if (!kept && !discarded)
                failed = (failed == null ? "" : failed + " ") + "Restaram arquivos das fotos. Feche os arquivos em uso e tente de novo em Ao rodar → Fotos de rodadas.";
            if (IsDisposed || _disposedOrClosing) return;
            // The app came back as the run left it (the strip): the page needs the window.
            if (_compact) ExitCompact();
            // Opened from the Fluxos page itself (its recording, a new reaction,
            // Escolher na gravação, the end of a recording), going to that page
            // again does nothing: it reads the flow again instead, with the
            // reaction that was chosen.
            if (_page == "fluxos") pageFlows.ShowAgain(flowPath, saved ?? reactionId);
            else
            {
                pageFlows.OpenOn(flowPath, saved ?? reactionId, false);
                GoToPage("fluxos");
                if (_page != "fluxos") { pageFlows.OpenOn(null, null, false); if (failed != null) lblInfo.Text = failed; return; }
            }
            // Said on the page, where it is seen now.
            if (failed != null) pageFlows.Notice(failed + (discarded ? " As fotos da rodada que parou sozinha foram descartadas; as de antes continuam no fluxo." : ""), false);
            else if (macroFor != null)
            {
                // 3.5.2: its macro now, as the card's Gravar um novo (the Controle).
                string why = RecordMacroForReaction(flowPath, macroFor);
                if (why != null) pageFlows.Notice(why, false);
                return;
            }
            else if (live) { pageFlows.CaptureInstead(); return; }
            else if (added) pageFlows.SayPhotoAdded(saved);
            else if (saved != null && replacedImage >= 0) pageFlows.Notice("A foto " + (replacedImage + 1) + " da reação foi trocada pela da rodada. As outras continuam. Teste o fluxo antes de deixá-lo sozinho.", true);
            else if (saved != null && savedCount > 1) pageFlows.Notice(savedCount + " reações salvas, cada uma com a foto de onde veio. Teste o fluxo antes de deixá-lo sozinho.", true);
            else if (saved != null) pageFlows.Notice("Reação salva, com a foto de onde ela veio. Teste o fluxo antes de deixá-lo sozinho.", true);
            else if (discarded) pageFlows.Notice("As fotos da rodada que parou sozinha foram descartadas. As de antes continuam no fluxo.", false);
            // "Fotografar outra rodada": the sheet again, with the answer of the last time.
            if (again && failed == null)
            {
                string why;
                if (!((IPageHost)this).RecordRound(flowPath, out why, reactionId == null ? nodeId : null, expectedAfter) && why != null) pageFlows.Notice(why, false);
            }
        }

        // A key of the app pressed with the recording's window open (in the
        // game, say): nothing starts behind that window, and it says so, in
        // front (3.3.1; the keys were mute).
        private bool KeyWithViewerOpen(int id)
        {
            var v = _openViewer;
            if (v == null || v.IsDisposed || !v.IsHandleCreated) return false;
            // From the reaction's window, Cancelar goes back to that window (it
            // has no Gravar outra rodada, and the keys do nothing while it is open).
            if (v.ForReactionWindow)
                v.SayKeyBlocked((id == HotkeyManager.IdRecord ? _settings.RecordKey.Display() + " não grava" :
                                 (id == HotkeyManager.IdPlay2 ? _settings.PlayKey2 : _settings.PlayKey).Display() + " não roda") +
                                " agora: esta janela e a da reação estão abertas. Termine ou cancele aqui e feche a janela da reação.");
            else if (id == HotkeyManager.IdRecord)
                v.SayKeyBlocked(_settings.RecordKey.Display() + " não fotografa com esta janela aberta. Para fazer outra rodada, " +
                                (v.ModeName == "Browse" ? "use Fotografar outra rodada." : "termine ou cancele o que está fazendo aqui e use Fotografar outra rodada."));
            else
            {
                var key = id == HotkeyManager.IdPlay2 ? _settings.PlayKey2 : _settings.PlayKey;
                v.SayKeyBlocked(key.Display() + " não funciona com esta janela aberta. Feche as fotos e use Rodar, em Fluxos.");
            }
            if (!ChromeForm.QuietForTests)
            {
                // Minimized, it would say it where no one sees.
                if (v.WindowState == FormWindowState.Minimized) v.WindowState = FormWindowState.Normal;
                Native.SetForegroundWindow(v.Handle);
            }
            return true;
        }

        // ------------------------------------------------------------------

        private sealed class RoundTake
        {
            internal const string ByYou = "parada por você";

            public readonly int SlotIndex;
            public readonly string FlowPath;
            public readonly bool MainPlays;
            public string ViewerTarget, ExpectedAfter;
            private readonly MainForm _f;
            private Slot _slot;
            private RoundRecorder _rec;
            private TakeBar _bar;
            private System.Windows.Forms.Timer _tick;
            private readonly Stopwatch _clock = new Stopwatch();
            private volatile bool _clockOn, _ended, _fed;
            private bool _desktop, _bottom, _hidMain, _stopping;
            private IntPtr _game;
            private Func<Rectangle> _area;
            private Rectangle _areaCache = Rectangle.Empty;
            private DateTime _areaAt = DateTime.MinValue;
            private List<PointF> _clicks = new List<PointF>();
            private string _flowName = "", _mainName = "", _appName = "", _limit, _countdown = "";
            private PlayerState _state = PlayerState.Countdown;
            private Action<FlowLook> _onLooked;
            private Action<PlayerState, string> _onState;
            private int _placedAt;
            private int _covered;            // clicks of the main macro under the bar, where it is
            private bool _overGame;          // on the game, where it did not want to be (no room outside)
            private int _photoVersion;       // the last photo the bar shows

            public RoundTake(MainForm f, int slotIndex, string flowPath, bool mainPlays)
            {
                _f = f;
                SlotIndex = slotIndex;
                FlowPath = flowPath;
                MainPlays = mainPlays;
            }

            // 3.5.1: it waits in the game for the record key (set before Begin).
            public bool ByKey;
            private string _key = "";

            public bool Desktop { get { return _desktop; } }
            // A look reached the recording (the game was in front at least once).
            public bool EverFed { get { return _fed; } }
            // The recording the flow had when this one started.
            public string Before { get; private set; }
            public RoundRecorder Recorder { get { return _rec; } }
            internal TakeBar BarForTests { get { return _bar; } }
            // How it ended: by a problem (not the person, the 20 minutes or a
            // reaction that stops the flow), and what the run said of it.
            public bool Problem { get; private set; }
            public string Detail { get; private set; }
            // Stopped by the person during the countdown, before the first click.
            public bool StoppedEarly { get; private set; }
            // The day report its run wrote to (the flow's, as the slot said it then).
            private string _logName = "";
            public string LogName { get { return _logName.Length > 0 ? _logName : Path.GetFileNameWithoutExtension(FlowPath ?? ""); } }

            public void Begin(RoundRecorder recorder, Slot slot, Flow flow, Macro main, Func<Rectangle> area)
            {
                _rec = recorder;
                _slot = slot;
                _area = area;
                _desktop = main.IsDesktop;
                _game = slot.TargetWindow;
                _flowName = string.IsNullOrEmpty(flow.Name) ? "Fluxo" : flow.Name;
                _logName = MacroName(slot);
                _mainName = string.IsNullOrEmpty(main.Name) ? "primeiro macro" : main.Name;
                _appName = string.IsNullOrEmpty(main.AppName) ? "jogo" : main.AppName;
                _key = _f._settings.RecordKey != null ? _f._settings.RecordKey.Display() : "";
                Before = flow.Recording ?? "";
                _bottom = MainPlays && BarPlacement.ClicksMostlyHigh(main);
                // When the person plays nothing of the flow clicks: the bar keeps
                // out of the whole game instead (the person's clicks could be anywhere).
                _clicks = MainPlays ? BarPlacement.ClickFractions(main, flow) : new List<PointF>();

                _onLooked = delegate(FlowLook look) { Feed(look); };
                _onState = delegate(PlayerState st, string msg)
                {
                    _f.TryPost(delegate
                    {
                        if (_ended) return;
                        _state = st;
                        if (st == PlayerState.Countdown) _countdown = msg ?? "";
                        ShowState();
                    });
                };
                slot.Player.FlowLooked += _onLooked;
                slot.Player.StateChanged += _onState;
                recorder.Stopped += delegate(string why) { _f.TryPost(delegate { LimitReached(why); }); };

                _bar = new TakeBar(_f._theme, _f._settings, _flowName, _f._settings.RecordKey.Display());
                _bar.StopClicked += delegate { Stop(); };
                _bar.HeightChanged += delegate { Place(); };
                ShowState();
                // Placed before it shows (whether Windows leaves it out of the
                // photos is known once it has a handle): it never blinks elsewhere.
                var made = _bar.Handle;
                Place();
                _bar.Show();
                _tick = new System.Windows.Forms.Timer { Interval = 250 };
                _tick.Tick += delegate { Tick(); };
                _tick.Start();
                // The app steps aside: while it records, the bar is all of it.
                // Hidden where it is (the page it was asked on, its size): it
                // comes back the same, never shrunk to the strip.
                if (_f.Visible && !_f._disposedOrClosing) { _hidMain = true; _f.Hide(); }
                // The game comes to the front: the photos are of it, and on the
                // PC the run waits while it is not in front.
                if (_desktop && _game != IntPtr.Zero) ToFront(_game);
                _f.LogLine(slot, "fotos da rodada começaram: " + (MainPlays ? "o " + _mainName + " joga" : "a pessoa joga") + " · " + recorder.Id +
                                 (_desktop && !_bar.Excluded ? " · a faixa não pôde ficar fora das fotos (Windows antigo): fica fora do jogo" : ""));
            }

            // A look of the run (the run's thread). Only the game goes in: on
            // the PC, while it is in front. (With the Vigia's watch off the
            // run also looks when it is not, and the picture would be
            // whatever covers it.)
            private void Feed(FlowLook look)
            {
                if (_ended || look == null || look.Picture == null) return;
                if (_desktop && !GameInFront()) return;
                if (!_clockOn) { _clock.Start(); _clockOn = true; }
                _fed = true;
                _rec.Feed(look.Picture, _clock.ElapsedMilliseconds);
            }

            private bool GameInFront()
            {
                if (_game == IntPtr.Zero) return false;
                var fg = Foreground();
                if (fg == IntPtr.Zero) return false;
                var root = Native.GetAncestor(fg, Native.GA_ROOT);
                return (root == IntPtr.Zero ? fg : root) == _game;
            }

            private void Tick()
            {
                if (_ended) return;
                if (_clockOn) _rec.CheckClock(_clock.ElapsedMilliseconds);
                ShowPhoto();
                ShowState();
                if (Environment.TickCount - _placedAt > 2000) Place();
            }

            // The small copy of the last photo, when there is a new one.
            private void ShowPhoto()
            {
                if (_bar == null || _bar.IsDisposed) return;
                int version;
                var latest = _rec.Latest(out version);
                if (latest == null || version == _photoVersion) return;
                _photoVersion = version;
                try { _bar.SetPhoto(latest.ToBitmap()); } catch { }
            }

            // "Começa em 3..." → 3 (0: no number in it).
            private static int SecondsIn(string text)
            {
                int n = 0;
                bool any = false;
                foreach (char c in text ?? "")
                {
                    if (c >= '0' && c <= '9') { n = n * 10 + (c - '0'); any = true; }
                    else if (any) break;
                }
                return any ? n : 0;
            }

            private void ShowState()
            {
                if (_bar == null || _bar.IsDisposed) return;
                var st = _rec.Now();
                long ms = _clockOn ? _clock.ElapsedMilliseconds : 0;
                string counts = (st.Shots == 1 ? "1 foto" : st.Shots + " fotos") + " · " + RoundRecorder.SizeText(st.Bytes) +
                                (st.Skipped > 0 ? " · " + st.Skipped + " s sem foto" : "");
                string going = MainPlays ? "o " + _mainName + " joga; você só olha" : "você joga: nada é clicado";
                string head, detail, note = null, waitKey = null;
                bool live = false, warn = false;
                int count = 0;
                double progress = -1;
                if (_stopping) { head = "Parando..."; detail = counts; note = "Guardando as últimas fotos."; }
                else if (_limit != null) { head = "Parou"; detail = counts; note = "As fotos pararam: " + _limit + "."; warn = true; }
                else if (_state == PlayerState.Countdown && ByKey)
                {
                    // 3.5.1: in the game, waiting for the person's go.
                    head = "Pronto para fotografar";
                    detail = MainPlays ? "Aperte " + _key + " no jogo para começar." : "Aperte " + _key + " quando for jogar.";
                    note = !MainPlays ? "Nenhuma foto sai até lá. Cancelar volta ao app."
                         : _desktop ? "Com o " + _key + ", o " + _mainName + " começa, e as fotos com ele. Depois, não mexa no mouse: ele é do macro."
                         : "Com o " + _key + ", o " + _mainName + " começa, e as fotos com ele.";
                    waitKey = _key;
                }
                else if (_state == PlayerState.Countdown)
                {
                    count = SecondsIn(_countdown);
                    bool release = _desktop && MainPlays;
                    head = release ? "Solte o mouse" : count > 0 ? "Começa em " + count + " s" : "Começando...";
                    detail = MainPlays
                        ? "O " + _mainName + " começa " + (count > 0 ? "em " + count + " s" : "já") + ". A primeira foto sai quando ele começar."
                        : "Você joga. A primeira foto sai quando começar.";
                }
                else if (_state == PlayerState.Paused)
                {
                    head = "Pausado · " + TakeClock(ms);
                    detail = counts;
                    string why = (_slot.PauseWhy ?? "").Replace("Pausado: ", "");
                    note = (why.Length > 0 ? char.ToUpper(why[0]) + why.Substring(1) : "O jogo não responde") + ". As fotos esperam.";
                    warn = true;
                    progress = ms / (double)RoundRecorder.LimitMs;
                }
                else if (!_clockOn)
                {
                    head = "Esperando o jogo...";
                    detail = going;
                    note = _desktop ? "A primeira foto sai quando o " + _appName + " estiver na frente." : "A primeira foto sai quando o emulador responder.";
                }
                else
                {
                    head = "Fotografando · " + TakeClock(ms);
                    detail = counts + " · " + going;
                    live = true;
                    progress = ms / (double)RoundRecorder.LimitMs;
                    long left = RoundRecorder.LimitMs - ms;
                    if (left <= 60000) { note = "Falta menos de 1 minuto: as fotos param sozinhas aos " + RoundRecorder.MaxMinutes + " minutos."; warn = true; }
                }
                var place = _stopping || _limit != null ? null : PlaceNote();
                if (place != null) { note = note == null ? place : place + " " + note; warn = true; }
                _bar.SetCountdown(_stopping || _limit != null ? 0 : count, _stopping || _limit != null ? null : waitKey);
                _bar.SetProgress(progress);
                _bar.SetState(head, detail, note, warn, live, !_stopping && _limit == null);
            }

            // Where the game is on the screen now (the emulator's window is
            // looked for at most every 2 s).
            private Rectangle GameArea()
            {
                if (_desktop)
                {
                    WindowGeometrySnapshot g;
                    return _game != IntPtr.Zero && WindowGeometry.TryCapture(_game, out g) ? g.ClientBounds : Rectangle.Empty;
                }
                if ((DateTime.Now - _areaAt).TotalMilliseconds > 2000)
                {
                    try { _areaCache = _area != null ? _area() : Rectangle.Empty; } catch { _areaCache = Rectangle.Empty; }
                    _areaAt = DateTime.Now;
                }
                return _areaCache;
            }

            // Around the game, never over a click of the flow; over it only
            // when it stays out of the photos and nobody plays by hand (the
            // person's clicks would land on the bar).
            private void Place()
            {
                _placedAt = Environment.TickCount;
                if (_bar == null || _bar.IsDisposed) return;
                var g = GameArea();
                _covered = 0;
                _overGame = false;
                if (_bar.UserPlaced)
                {
                    // Dragged by the person: it stays there, and says if it covers a click.
                    if (g.Width > 0) _covered = BarPlacement.Covered(_bar.Bounds, g, _clicks);
                    return;
                }
                var wa = g.Width > 0 ? Screen.FromRectangle(g).WorkingArea : Screen.FromControl(_bar).WorkingArea;
                int margin = _bar.LogicalToDeviceUnits(12);
                if (g.Width <= 0)
                {
                    _bar.Location = BarPlacement.Unknown(_bar.Size, wa, margin);   // 3.5.4: the top (was the foot)
                    return;
                }
                bool over = MainPlays && (_bar.Excluded || !_desktop);
                int covered;
                var best = BarPlacement.Choose(_bar.Size, g, wa, margin, over, _bottom, _clicks, Rectangle.Empty, out covered);
                _covered = covered;
                _overGame = !over && best.IntersectsWith(g);
                if (_bar.Location != best.Location) _bar.Location = best.Location;
            }

            // What the bar says of where it is, before the rest (null: nothing).
            // A click of the main macro on it would stop the round, and the
            // recording with it.
            private string PlaceNote()
            {
                if (_covered > 0)
                    return "A faixa cobre " + (_covered == 1 ? "um clique" : _covered + " cliques") + " do " + _mainName +
                           ": arraste-a pela barra de cima para fora do jogo (um clique nela para a rodada).";
                if (_overGame)
                    return MainPlays ? "A faixa ficou sobre o jogo (não coube fora) e pode sair nas fotos: arraste-a pela barra de cima."
                                     : "A faixa ficou sobre o jogo (não coube fora): arraste-a pela barra de cima se atrapalhar.";
                return null;
            }

            private void Stop()
            {
                if (_ended || _stopping) return;
                _stopping = true;
                if (_state == PlayerState.Countdown) StoppedEarly = true;
                ShowState();
                _slot.Player.Stop();
            }

            private void LimitReached(string why)
            {
                if (_ended) return;
                _limit = why;
                ShowState();
                _f.LogLine(_slot, "fotos da rodada: " + why);
                _slot.Player.Stop();
            }

            private string Words(string reason)
            {
                if (_limit != null) return _limit;
                if (string.IsNullOrEmpty(reason) || reason == "Parado") return ByYou;
                if (reason.StartsWith("Fluxo parado: ")) return "o fluxo parou: " + reason.Substring(14);   // a reaction's name, or why
                return reason;
            }

            // A problem ended it: not the person (Parar, the keys), not the
            // 20 minutes or the size (it is whole), not a reaction that stops
            // the flow or the flow's own repeat. The disk, a photo not saved,
            // a click that did not reach the game, the game gone: a problem.
            internal static bool IsProblem(string limit, string reason)
            {
                if (limit != null) return !limit.StartsWith("chegou a ");
                if (string.IsNullOrEmpty(reason) || reason == "Parado") return false;
                if (reason.StartsWith("Fluxo parado: ") || reason.StartsWith("Concluído")) return false;
                return true;
            }

            // Everything this take opened goes away, the slot it borrowed is
            // given back and (unless the app is closing) the app comes back.
            private bool Close(bool showApp)
            {
                if (_ended) return false;
                _ended = true;
                if (_slot != null)
                {
                    _slot.Player.FlowLooked -= _onLooked;
                    _slot.Player.StateChanged -= _onState;
                }
                if (_tick != null) { _tick.Stop(); _tick.Dispose(); _tick = null; }
                if (_bar != null) { _bar.CloseForGood(); _bar.Dispose(); _bar = null; }
                if (showApp)
                {
                    _f.ReturnLoan(false);
                    if (_hidMain && !_f.IsDisposed && !_f._disposedOrClosing)
                    {
                        _f.Show();
                        // Back on its page, in front: the page takes its keys again.
                        if (_f.OnPage && _f._hotkeys != null && _f.ContainsFocus) _f._hotkeys.UnregisterAll();
                    }
                }
                return true;
            }

            // The run ended (the window's thread). The last photos are written
            // off this thread; then the recording goes with the flow.
            public void End(string reason, string detail)
            {
                Problem = IsProblem(_limit, reason);
                Detail = detail ?? "";
                // Stopped by the keys too (not only the bar), still counting down.
                if (!_fed && _state == PlayerState.Countdown && Words(reason) == ByYou) StoppedEarly = true;
                if (!Close(true)) return;
                var rec = _rec;
                if (rec == null) return;
                string words = Words(reason);
                ThreadPool.QueueUserWorkItem(delegate
                {
                    RoundRecording saved = null;
                    string error = null;
                    try
                    {
                        saved = rec.Finish(words, DateTime.Now);
                        error = rec.FinishError;
                        Problem = Problem || rec.WriteFailed;
                    }
                    catch (Exception ex) { error = ex.Message; }
                    _f.TryPost(delegate { _f.AfterTake(this, saved, error); });
                });
            }

            // A start which failed must not link an empty/new recording to
            // the flow or write a result as if a round had actually run.
            public void AbortStart()
            {
                if (!Close(true)) return;
                if (_rec != null) _rec.Abandon();
            }

            // The app closes during the take (its window closed, Windows
            // shutting down): what was recorded is kept, and goes with the flow.
            // A process killed outright never gets here: its photos stay in
            // Gravações, not linked to the flow, until the cleanup by age.
            public void EndOnClose()
            {
                if (!Close(false) || _rec == null) return;
                try
                {
                    var saved = _rec.Finish("o MacroTouch fechou", DateTime.Now);
                    string replaced;
                    if (saved != null && !_rec.WriteFailed)
                        LinkRecordingIfCurrent(FlowPath, saved, Before, out replaced);
                }
                catch { }
            }
        }
    }
}
