using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // A map-centered workspace: the map, what is chosen on it in a single
    // foldable panel beside or below it (never over it), and the flow's own
    // actions above. This file: the flow read, shown and changed; the header
    // is in FlowsPage.Header.cs, the panel in FlowsPage.Panel.cs. Layout and
    // selection are presentation only; explicit edits still reload the file
    // before saving (another window may have changed it). Extremely short
    // screens can scroll the page.
    internal partial class FlowsPage : PageBase
    {
        private List<FlowEntry> _flows = new List<FlowEntry>();

        private readonly MacroPicker _picker = new MacroPicker();
        // "flows" | "main" | "macro" | 3.5: "switch" (a reaction's Depois:
        // passes to which macro) | "node" (the macro of a stage) | "new" |
        // "after" (a macro right after a reaction).
        private string _pickerFor = "";
        private string _pickFor = "";            // the reaction or node the list chooses for
        private string _focusBox;   // 3.5.8: the box the map opens on (null: as it fits)
        private string _newNodeToReveal;
        private readonly ToolTip _tips = new ToolTip();
        private bool _listFailed;
        private readonly FlowMap _map = new FlowMap();

        // No flow at all yet.
        private readonly FlowWelcome _welcome = new FlowWelcome();
        private readonly IconButton _emptyNew, _emptyImport;   // two of its buttons

        private string _flowPath;        // the chosen flow's file
        private Flow _flow;              // as last read from it
        private RoundRecording _rec;     // its recording, when there is one
        private Macro _main;             // its main macro (null: none chosen, or gone)
        private string _selectPath;
        private string _selectReaction;
        private string _selectNode;      // 3.5: its card shown in place of the reaction's (null: none)
        private bool _selectMain;        // 3.5.2: the main's card shown (it has one)
        private bool MainShown { get { return _selectMain && _flow != null && !string.IsNullOrEmpty(_flow.Main); } }
        private bool _none;              // 3.6: nothing chosen, and it stays so when the flow is read again
        private const int MinMapRoom = 150;
        private bool _syncing, _renaming;
        private readonly FlowTwins _twins = new FlowTwins();   // 3.6
        // 3.5: the map's pictures (a reaction's, and the recording's photo it
        // was cut from), kept from one filling to the next while the same: a
        // change decoded every picture and read every photo again (measured:
        // about 80 ms per change with 200 reactions with photos).
        private readonly PicCache _images = new PicCache(), _photos = new PicCache();

        private sealed class PicCache
        {
            private Dictionary<string, Bitmap> _kept = new Dictionary<string, Bitmap>();
            private Dictionary<string, Bitmap> _used = new Dictionary<string, Bitmap>();

            public Bitmap Get(string key, Func<Bitmap> make)
            {
                Bitmap b;
                if (_used.TryGetValue(key, out b)) return b;
                if (!_kept.TryGetValue(key, out b)) b = make();
                if (b != null) _used[key] = b;
                return b;
            }

            // A filling is over: what it did not use goes.
            public void Settle()
            {
                foreach (var kv in _kept)
                {
                    Bitmap now;
                    if (!_used.TryGetValue(kv.Key, out now) || !ReferenceEquals(now, kv.Value)) kv.Value.Dispose();
                }
                _kept = _used;
                _used = new Dictionary<string, Bitmap>();
            }

            public void Clear()
            {
                foreach (var b in _kept.Values) b.Dispose();
                foreach (var b in _used.Values) b.Dispose();
                _kept.Clear();
                _used.Clear();
            }

            internal int Count { get { return _kept.Count; } }   // for the tests
        }

        // For the tests: stand-ins for the dialogs (null in the app).
        internal static Func<Reaction, Reaction> EditReactionForTests = null;     // the reaction in, the edited one out (null: Cancelar)
        internal static Func<string, string> ExportPathForTests = null;
        internal static Func<string> ImportPathForTests = null;
        internal static Func<CaptureRequest, CaptureResult> CaptureForTests = null;   // the live capture

        public FlowsPage(IPageHost host)
            : base(host, "fluxos", "Fluxos", "", false)
        {
            _emptyNew = _welcome.First;
            _emptyImport = _welcome.Import;
            _minutesLine = new SettingLine(_minutes, 104, 30, "Termina sozinho depois de", "");
            _keysLine = new SettingLine(_keysOn, 40, 20, "Mostrar teclas e cliques sobre o jogo", "Ao rodar e ao testar.");
            _recoveriesLine = new SettingLine(_recoveries, 104, 30, "Recuperar no máximo", "Por rodada, quando ele travar.");
            InitializeHeader();
            InitializePanel();
            InitializePreview();
            foreach (Control c in new Control[] { _pane, _grip, _map, _welcome, _picker })
                Content.Controls.Add(c);
            _tips.SetToolTip(_title, "Trocar de fluxo");

            _emptyNew.Click += delegate { if (_listFailed) Reload(_flowPath); else if (_firstHasMacros) DoNew(); else CreateNewFlow(null); };
            _welcome.Record.Click += delegate { CreateNewFlow(null); };
            _emptyImport.Click += delegate { DoImport(); };
            _picker.Picked += delegate(object s, LibraryEntry e) { Picked(e); };
            _picker.NewMacroRequested += delegate
            {
                string forWhat = _pickerFor;
                _pickerFor = "";
                if (forWhat == "macro" || forWhat == "switch") FillCard();
                if (forWhat == "flows") DoNew();
                else if (forWhat == "new") CreateNewFlow(null);
                else if (forWhat == "switch" || forWhat == "node" || forWhat == "after") DoRecordForBranch(forWhat, _pickFor);
                else if (forWhat == "macro") DoRecordForBranch("act", _pickFor);   // 3.5.2
                else if (forWhat == "main") DoRecordForBranch("main", "");         // 3.5.2
            };
            // 3.5: in the list of a branch's macro, the second line is "Só olhar".
            _picker.AutoClickRequested += delegate
            {
                string forWhat = _pickerFor;
                _pickerFor = "";
                if (forWhat == "switch") SetBranch(_pickFor, true, "");
                else if (forWhat == "node") SetNodeMacro(_pickFor, true, "");
            };
            _picker.ManageRequested += delegate { if (_pickerFor == "flows") DoImport(); else Host.GoTo("biblioteca"); };
            _picker.Closed += delegate { if (_pickerFor == "macro" || _pickerFor == "switch") FillCard(); };
            _map.RowClicked += delegate(string id) { if (_walk != null) FollowScreen(id); else ChooseReaction(id); };
            _map.RowSelected += delegate(string id) { if (_walk == null) ChooseReaction(id); };
            _map.BoxSelected += delegate(string id)
            {
                if (_walk != null) return;
                // An empty initial box has no inspector. Leave the cursor
                // there so Enter can open the macro picker.
                if (id.Length == 0 && (_flow == null || string.IsNullOrEmpty(_flow.Main))) return;
                if (id.Length > 0) ChooseNode(id); else ChooseMain();
                // If leaving a draft was refused, follow its selection again.
                _map.AnnounceSelection(true);
            };
            _map.MainClicked += delegate { if (_walk != null) BackToPlace(""); else ChooseMain(); };
            _map.AddClicked += delegate { DoAddReaction(""); };
            _map.NodeClicked += delegate(string id) { if (_walk != null) BackToPlace(id); else ChooseNode(id); };
            _map.NodeAddClicked += DoAddReaction;
            _map.NextStepClicked += delegate(string id) { DoNextStage(null, id); };   // 3.5.5
            _map.NextStageClicked += delegate(string id) { DoNextStage(id, null); };   // 3.6
            _map.GlobalAddClicked += delegate { DoAddAnywhere(); };
            _map.EmptyClicked += delegate { if (_walk == null) ChooseNothing(); };
        }

        // The page opens on this flow (a rehearsal's "Voltar ao fluxo", a
        // reaction saved in the recording), with that reaction chosen and, for
        // "Ajustar", its editor open.
        private bool _editOnEnter;
        // 3.5.5: the flow's line of steps as the map shows it, and the number
        // its next step gets (0: none fits, or the line has no end).
        private FlowLine _line = new FlowLine();
        private int _nextStep;

        public void OpenOn(string flowPath, string reactionId, bool edit)
        {
            _selectPath = flowPath;
            _selectReaction = reactionId;
            if (reactionId != null || !Same(flowPath, _flowPath)) { _selectNode = null; _selectMain = false; }
            _editOnEnter = edit && reactionId != null;
        }

        // 3.5: the page opens on this flow with that branch's card (back from
        // recording or editing its macro), saying `note`.
        public void OpenOnNode(string flowPath, string nodeId, string note, bool good)
        {
            _selectPath = flowPath;
            _selectReaction = null;
            _selectNode = nodeId;
            _selectMain = false;
            _editOnEnter = false;
            _enterNote = note;
            _enterNoteGood = good;
        }

        // 3.5.2: the page opens on this flow with the main's card (back from
        // recording a main for it), saying `note`.
        public void OpenOnMain(string flowPath, string note, bool good)
        {
            _selectPath = flowPath;
            _selectReaction = null;
            _selectNode = null;
            _selectMain = true;
            _editOnEnter = false;
            _enterNote = note;
            _enterNoteGood = good;
        }

        private string _enterNote;
        private bool _enterNoteGood;

        // 3.5: the page was not opened (the other slot runs): nothing it was
        // armed with (the flow, the editor, the note) waits for later.
        public void ForgetOpen()
        {
            _selectPath = null;
            _editOnEnter = false;
            _enterNote = null;
        }

        // 3.5: said once the page opens next (OpenOn set where).
        public void NoteOnEnter(string note, bool good)
        {
            _enterNote = note;
            _enterNoteGood = good;
        }

        // Back from the recording's window opened from this page: the flow read
        // again (what was saved there shows at once), the view kept as it was.
        public void ShowAgain(string flowPath, string reactionId)
        {
            _selectPath = flowPath;
            _editOnEnter = false;
            if (reactionId != null) { _selectReaction = reactionId; _selectNode = null; _selectMain = false; }
            try { Reload(flowPath); }
            finally { _selectPath = null; }
        }

        public override void EnterPage()
        {
            _renaming = false;
            string prepared = string.IsNullOrEmpty(Host.Settings.PreparedFlow) ? null : Path.Combine(FlowLibrary.Dir, Host.Settings.PreparedFlow);
            Reload(_selectPath ?? _flowPath ?? prepared);
            // 3.5.8: opened on a run that stopped: the map on the box where it
            // stopped, near enough to read its marks (once laid out).
            var stopped = _flowPath == null ? null : Host.FlowResultFor(_flowPath);
            _focusBox = stopped != null ? stopped.StopBox : null;
            _selectPath = null;
            if (_enterNote != null)
            {
                Notice(_enterNote, _enterNoteGood);
                _enterNote = null;
            }
            if (_editOnEnter)
            {
                _editOnEnter = false;
                // After the page is on screen: its panel is laid out by then.
                if (IsHandleCreated) BeginInvoke((Action)delegate { if (Visible && CurrentReaction != null) DoEditReaction(); });
            }
        }

        public override void LeavePage()
        {
            EndPreview(false);
            if (_renaming) EndRename(true);
            _picker.Close();
            if (_moreMenu != null) _moreMenu.Close();
            DropOptions();   // (what it had to apply was asked about by then)
        }

        public override bool CanLeavePage() { return ResolveDraft(); }

        internal bool IsShowing(string path)
        {
            return !_listFailed && _flow != null && Same(_flowPath, path);
        }

        public void ShowPart(string flowPath, string nodeId, string reactionId)
        {
            if (!IsShowing(flowPath) || !ResolveDraft()) return;
            if (!string.IsNullOrEmpty(reactionId)) ChooseReaction(reactionId);
            else if (!string.IsNullOrEmpty(nodeId)) ChooseNode(nodeId);
            else ChooseMain();
            ChangeWorkspaceLayout(delegate { _detailsOpen = true; });
        }

        // 3.5: anywhere in the tree (the main's, a global, a branch's).
        private Reaction CurrentReaction
        {
            get { return _flow == null || _selectReaction == null ? null : _flow.FindReaction(_selectReaction); }
        }

        private FlowNode CurrentNode { get { return _flow == null || _selectNode == null ? null : _flow.FindNode(_selectNode); } }

        // ---- filling -------------------------------------------------------------

        internal void Reload(string selectPath)
        {
            if (!ReadFlowList())
            {
                // OpenOn may have queued another flow's selection before the list failed.
                // Keep the visible panel attached to the item that is actually on screen.
                _selectReaction = _map.Selected;
                _selectNode = _map.SelectedNode;
                _selectMain = _map.MainSelected;
                ForgetOpen();
                return;
            }
            string path = null;
            foreach (var e in _flows) if (Same(e.Path, selectPath)) path = e.Path;
            if (path == null && _flows.Count > 0) path = _flows[0].Path;
            Select(path, _selectReaction);
        }

        private bool ReadFlowList()
        {
            string error;
            List<FlowEntry> rows;
            bool retry = _listFailed;
            _listFailed = !FlowLibrary.TryAll(out rows, out error);
            // An explicit handoff (e.g. Preview in Biblioteca) is for this
            // file only. It can disappear even after the caller checked it.
            if (!_listFailed && !string.IsNullOrEmpty(_selectPath) && !rows.Exists(e => Same(e.Path, _selectPath)))
            {
                _listFailed = true;
                error = "O fluxo escolhido não está mais disponível.";
            }
            if (_listFailed)
            {
                if (_flows.Count > 0) Tell(error + " Abra a lista novamente para tentar de novo.");
                else
                {
                    _welcome.Set(false, error);
                    ShowParts();
                    Relayout();
                }
                return false;
            }
            _flows = rows;
            if (_flows.Count == 0) _welcome.Set(_firstHasMacros = HasMacroToStart(), null);
            if (retry) RefreshFlowShortcut();
            return true;
        }

        // Whether the Library has a macro a flow can start with (read once,
        // when the page has no flow to show). Unread: the list says why.
        private bool _firstHasMacros = true;
        private static bool HasMacroToStart()
        {
            List<LibraryEntry> all;
            string error;
            return !MacroLibrary.TryAll(out all, out error) || all.Exists(e => !e.IsFlow && !e.IsAutoClick && e.Usable);
        }

        private static bool Same(string a, string b)
        {
            return !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        // Shows `path` (read again from its file) with `reactionId` chosen.
        private void Select(string path, string reactionId)
        {
            if (!Same(path, _flowPath) && !ResolveDraft()) return;
            EndPreview(false);
            // Cleared first: a rename that fails, below, says so and it stays said.
            Say(null);
            if (_renaming)
            {
                // A name typed and not confirmed ends first: the flow may be
                // under its new name after it.
                bool same = Same(path, _flowPath);
                EndRename(true);
                if (same) path = _flowPath;
            }
            // Nothing chosen stays so, while the flow is the same one.
            bool none = _none && Same(path, _flowPath) && reactionId == null && _selectNode == null && !_selectMain;
            var viewport = _map.CaptureViewport();
            bool other = !Same(path, _flowPath);
            _flowPath = path;
            _flow = null;
            string damaged = null;
            if (!string.IsNullOrEmpty(path))
                try { _flow = Flow.Load(path); }
                catch (InvalidDataException ex) { _flow = null; damaged = ex.Message; }
                catch { _flow = null; }
            ObserveHistoryFlow(_flow);
            _rec = _flow == null ? null : RoundRecordings.Open(_flow.Recording);
            _main = LoadMain(_flow);
            _selectReaction = reactionId;
            if (_flow != null && !none && (_selectReaction == null || _flow.FindReaction(_selectReaction) == null))
            {
                // The first on the map: the globals are drawn first.
                var first = MapOrder(_flow);
                _selectReaction = first.Count > 0 ? first[0].Id : null;
            }
            // A handoff from recording may target a different flow. Keep its
            // explicit selection, never an unrelated card from the old map.
            bool unrelated = other && !Same(path, _selectPath);
            if (unrelated || _flow == null || (_selectNode != null && _flow.FindNode(_selectNode) == null)) _selectNode = null;
            if (unrelated || _flow == null || string.IsNullOrEmpty(_flow.Main)) _selectMain = false;
            if (_flow != null && !none && !string.IsNullOrEmpty(_flow.Main) && _selectNode == null && _selectReaction == null) _selectMain = true;
            _none = none;
            if (_selectMain || _selectNode != null) _selectReaction = null;
            if (other) { _detailsOpen = true; _detailBody.Offset = 0; _map.Fit(); }
            // 3.5: a damaged file says what is wrong (never repaired, never run).
            if (damaged != null) Say(damaged + " O MacroTouch não roda nem conserta um fluxo assim.");
            Fill();
            // A missing macro must never silently route the flow key to Controle.
            if (_flow == null && !string.IsNullOrEmpty(_selectPath))
            {
                _listFailed = true;
                ForgetOpen();
                if (damaged == null) Tell("Não consegui abrir o fluxo escolhido. Atualize a lista e tente novamente.");
            }
            else Host.PrepareFlow(_flowPath);
            // Reloading the same flow can close its Limits row or change the
            // inspector height. Those changes must not move the focal point.
            if (!other && _flow != null) _map.RestoreViewport(viewport);
            // Relayout preserves the chosen view, but a newly created fork
            // must not remain outside it. Reveal its destination and source
            // without changing selection or zoom after the successful save.
            if (!other && _flow != null && _newNodeToReveal != null)
                _map.RevealNode(_newNodeToReveal);
            _newNodeToReveal = null;
            FollowStage();
        }

        private FlowEntry EntryOf(string path)
        {
            foreach (var e in _flows) if (Same(e.Path, path)) return e;
            return null;
        }

        private void Fill()
        {
            _syncing = true;
            try
            {
                var entry = EntryOf(_flowPath);
                bool has = _flow != null;
                _flowName = has ? (_flow.Name.Length > 0 ? _flow.Name : Path.GetFileNameWithoutExtension(_flowPath)) : entry != null ? entry.Name : "";
                _title.FlowName = _flowName;
                _tips.SetToolTip(_title, "Trocar de fluxo · " + _flowName);
                _loop.SelectedIndex = has && _flow.LoopMode == "time" ? 1 : 0;
                _minutes.Value = has ? Math.Max(1, Math.Min(100000, _flow.MaxMinutes)) : 60;
                _recoveries.Value = has ? Math.Max(1, Math.Min(5, _flow.MaxRecoveries)) : 2;
                _twins.Watch(_flow, _rec, this, SayTwins);   // 3.6
                FillMap();
                _stateParts = has ? StateParts(_flow) : _flows.Count > 0 ? new[] { "Arquivo ilegível: dá para mandar para a Lixeira" } : null;
            }
            finally { _syncing = false; }
            FillCard();
            ShowParts();
            Relayout();
        }

        // 3.6: the round's photos said that a picture also knows another
        // screen: the map marks it, and its card says which.
        private void SayTwins()
        {
            if (_flow == null) return;
            FillMap();
            if (_walk != null) { FillWalk(); Relayout(); return; }
            if (CurrentReaction == null || _twins.Of(_selectReaction) == null) return;
            FillCard();
            Relayout();
        }

        private Macro MainMacro() { return _main; }

        // Read once per flow shown: every part of the page sees the same macro.
        private static Macro LoadMain(Flow f)
        {
            if (f == null) return null;
            var p = FlowLibrary.MacroPath(f.Main);
            try { return p != null && File.Exists(p) ? Macro.Load(p) : null; } catch { return null; }
        }

        private void FillMap()
        {
            try { FillMapRows(); }
            finally
            {
                // The pictures this filling did not use go (the map's rows now
                // hold only the ones it did).
                _images.Settle();
                _photos.Settle();
            }
        }

        private void FillMapRows()
        {
            _map.Rows = new List<MapRow>();
            _map.Overview = _walk != null || !Host.Settings.FlowMapClassic;   // 3.6
            _places = new FlowPlaces(_flow, _flow == null ? "" : MainNameNow());
            if (_flow == null) return;
            var main = MainMacro();
            _map.MainMissing = main == null;
            _map.MainName = main != null ? (string.IsNullOrEmpty(main.Name) ? Path.GetFileNameWithoutExtension(_flow.Main) : main.Name)
                          : string.IsNullOrEmpty(_flow.Main) ? "Escolher o macro" : Path.GetFileNameWithoutExtension(_flow.Main);
            _map.MainSub = main != null ? "primeiro macro · " + StepsWords(main) : "escolha o macro inicial";
            _map.MainLoop = MainLoopWords(_flow);
            _map.MainOnce = _flow.MainOnce;   // 3.5.8
            _map.MainNumber = _places.NumberOf("");
            _map.MainLine = main != null ? StageLine(main, _flow.MainArriveMs, _flow.MainOnce) : string.IsNullOrEmpty(_flow.Main) ? "O fluxo não começa sem ele" : "não está mais na Biblioteca";
            _map.MainSpeech = StageSpeech("", main == null);
            // 3.5.9: what the main also looks for of the whole flow.
            _map.MainGlobalsOn = new List<string>();
            _map.MainGlobalsOff = new List<string>();
            foreach (var g in GlobalsHere(_flow, "")) (g.On ? _map.MainGlobalsOn : _map.MainGlobalsOff).Add(g.Name);
            _map.MainWait = _flow.MainArriveMs > 0 ? WaitWords(_flow.MainArriveMs) : "";   // 3.5.3
            _map.Dense = _flow.AllReactions().Count > 5;
            // 3.5: the tree, as it is drawn: the globals first (looked for
            // first), then the main's own; after a reaction that passes on,
            // the reactions of the macro it passes to.
            // 3.5.5: the line first: its steps are numbered on the map, and where
            // it ends is where "+ Próximo passo" is.
            _line = _flow.Line(true);
            _nextStep = main != null && CannotAddAtLineEnd(_flow) == null ? _line.Steps.Count + 1 : 0;
            // 3.5.6: the step in each box ("" the main), for its "new" row.
            _stepIn = new Dictionary<string, int>();
            for (int i = 0; i < _line.Steps.Count; i++) _stepIn[_flow.NodeOf(_line.Steps[i].Id) ?? ""] = i + 1;
            var macros = new Dictionary<string, Macro>(StringComparer.OrdinalIgnoreCase);
            int globals = _flow.Reactions.FindAll(x => x.Everywhere).Count;
            AddRows(_flow.Reactions.FindAll(x => x.Everywhere), "", globals, macros, 0);
            AddRows(_flow.Reactions.FindAll(x => !x.Everywhere), "", globals, macros, 0);
            MarkLastRun();   // 3.5.8
            _map.Selected = _selectNode == null && !MainShown ? _selectReaction : null;
            _map.SelectedNode = _selectNode;
            _map.MainSelected = MainShown;
            bool total = TotalFull(_flow);
            bool full = total || _flow.Reactions.Count >= Flow.MaxReactions;
            _map.AddEnabled = !full && main != null;
            _map.AddText = total ? "Máximo de " + Flow.MaxAllReactions + " reações no fluxo" : full ? "Máximo de " + Flow.MaxReactions + " reações" : main == null ? "Escolha antes o macro da etapa 1"
                         : "Nova reação";
            _map.AddNote = !_map.AddEnabled ? "" : _rec != null ? "no jogo ou nas fotos da rodada, de " + MainForm.TakeClock(_rec.DurationMs) : "uma foto do jogo agora ou de uma rodada";
            _map.MainNextStep = _nextStep > 0 && _line.EndAfter == null && _line.EndNode == "" ? _nextStep : 0;
            if (_map.MainNextStep > 0)
            {
                _map.AddText = FlowMap.NextStepText(_nextStep);
            }
            else if (_map.AddEnabled && StepPasses("")) ExtraRow(_map, "", "Reação extra na etapa 1");
            _map.Invalidate();
        }

        // 3.5.8: how the last run of this flow ended, on its map (until the
        // page's result is closed): the steps that acted, the times the
        // others did, the box it stopped in and the step it waited for there.
        private void MarkLastRun()
        {
            var res = _flowPath == null ? null : Host.FlowResultFor(_flowPath);
            _map.MainRunStop = res != null && res.StopBox == "";
            foreach (var row in _map.Rows)
            {
                row.RunDone = res != null && res.DoneIds.Contains(row.Id);
                row.RunCount = res == null ? 0 : res.CountOf(row.Id);
                row.RunNext = res != null && res.NextStepId.Length > 0 && row.Id == res.NextStepId;
                if (row.Next != null) row.Next.RunStop = res != null && row.Next.Id == res.StopBox;
            }
        }

        // The flow was read again after editing. Never append to a different
        // route just because it is the current line now.
        internal static bool SameRoute(FlowLine before, FlowLine now)
        {
            if (before.EndNode != now.EndNode || (before.EndAfter == null) != (now.EndAfter == null) || before.Steps.Count != now.Steps.Count) return false;
            for (int i = 0; i < before.Steps.Count; i++) if (before.Steps[i].Id != now.Steps[i].Id) return false;
            return true;
        }

        // 3.5.6: the step in each box of the line ("" the main).
        private Dictionary<string, int> _stepIn = new Dictionary<string, int>();

        // Whether the step in that box passes on (a reaction beside it keeps the
        // line: the one that passes on is still the step). In an "Espera a
        // próxima reação" that does not matter (Flow.AddBeside); in the main or a
        // macro's box, one beside a step that continues would leave the line with
        // no end: that row stays "Nova reação".
        private bool StepPasses(string nodeId)
        {
            int k;
            if (!_stepIn.TryGetValue(nodeId, out k)) return false;
            var st = _line.Steps[k - 1];
            return st.Then == "switch" && st.Next != null;
        }

        // A box that holds a step: its "new" row makes a reaction extra there,
        // looked for with that step (it said "Nova reação", and nothing of what
        // it made). Not the box where the line ends: that one makes the next step.
        private void ExtraRow(FlowMap map, string nodeId, string words)
        {
            int k;
            if (!_stepIn.TryGetValue(nodeId, out k)) return;
            map.AddText = words;
            map.AddNote = "só no começo, com o passo " + k;
        }

        private void ExtraRow(MapNode node, string words)
        {
            int k;
            if (!_stepIn.TryGetValue(node.Id, out k)) return;
            node.AddText = words;
            node.AddNote = "só aqui, com o passo " + k;
        }

        // 3.6: the flow's places, as numbered on the map and everywhere else.
        private FlowPlaces _places = new FlowPlaces(null, "");

        // What runs in a stage, under its name: "espera 2 s · 9 passos · uma vez".
        internal static string StageLine(Macro m, int waitMs, bool once)
        {
            return (waitMs > 0 ? "espera " + WaitWords(waitMs) + " · " : "") + StepsWords(m) + " · " + (once ? "uma vez" : "repete");
        }

        // A place, for a screen reader: "Etapa 2, Colocar unidades. Roda uma
        // vez e espera. Olha 3 telas."
        private string StageSpeech(string nodeId, bool missing)
        {
            var place = _places.Of(nodeId);
            if (place == null) return "";
            int looks = FlowScope.In(_flow, nodeId, FlowScope.InRecovery(_flow, nodeId)).Count;
            string screens = "Olha " + (looks == 0 ? "nenhuma tela" : looks == 1 ? "1 tela" : looks + " telas") + ".";
            if (place.Watch) return "Espera, depois de " + _places.ViaName(place) + ". " + screens;
            bool once = place.Node == null ? _flow.MainOnce : place.Node.Once;
            return "Etapa " + place.Number + ", " + _places.NameOf(nodeId) + ". " + (missing ? "Falta escolher o macro. " : once ? "Roda uma vez e espera. " : "Fica repetindo. ") + screens;
        }

        // Whether the flow never gets to a place: what leads there is off or
        // incomplete, or so is what leads to that (its own macro does not count).
        internal static bool Unreachable(Flow f, string nodeId)
        {
            var via = string.IsNullOrEmpty(nodeId) ? null : f.ReactionInto(nodeId);
            if (via == null) return false;
            if (FlowWords.IsOff(via) || !via.IsReady) return true;
            string from = f.NodeOf(via.Id) ?? "";
            if (from.Length > 0 && FlowScope.BlockedPath(f, from) != null) return true;
            return via.Everywhere && FlowScope.PathToGlobal(f, via, null) == null;
        }

        private void AddRows(List<Reaction> list, string nodeId, int globals, Dictionary<string, Macro> macros, int depth)
        {
            foreach (var r in list)
            {
                var row = RowOf(r, nodeId);
                row.Step = _line.NumberOf(r);
                row.NextStep = _nextStep > 0 && _line.EndAfter == r ? _nextStep : 0;
                _map.Rows.Add(row);
                if (r.Then != "switch" || r.Next == null || depth >= Flow.MaxDepth) continue;
                row.Next = MapNodeOf(r.Next, globals, macros, row.Step);
                AddRows(r.Next.Reactions, r.Next.Id, globals, macros, depth + 1);
            }
        }

        // A branch's macro on the map, drawn as the main one.
        // `afterStep`: the step of the line it comes right after (0: none).
        private MapNode MapNodeOf(FlowNode node, int globals, Dictionary<string, Macro> macros, int afterStep)
        {
            var m = node.IsWatch ? null : NodeMacro(node, macros);
            bool empty = !node.IsWatch && string.IsNullOrEmpty(node.Macro);
            bool gone = !node.IsWatch && !empty && m == null;
            bool blocked = FlowScope.BlockedPath(_flow, node.Id) != null;
            bool total = TotalFull(_flow);
            bool full = total || node.Reactions.Count + globals >= Flow.MaxReactions;
            var into = _flow.ReactionInto(node.Id);
            var mapped = new MapNode
            {
                Id = node.Id,
                Number = _places.NumberOf(node.Id),
                Line = m != null ? StageLine(m, node.ArriveMs, node.Once) : gone ? "não está mais na Biblioteca" : "O fluxo não começa sem ele",
                Words = into != null && into.StallAfterMinutes > 0 ? "Procura a saída" : node.Reactions.Count > 0 ? "Espera uma destas telas" : "Espera uma tela",
                Speech = StageSpeech(node.Id, empty || gone),
                Rescue = FlowScope.InRecovery(_flow, node.Id),
                Blocked = Unreachable(_flow, node.Id),
                Name = node.IsWatch ? "Espera a próxima tela" : empty ? "Escolher o macro" : Path.GetFileNameWithoutExtension(node.Macro),
                Sub = node.IsWatch ? (!Leaves(node, true) ? "Sem saída ativa nesta espera" : "nenhum macro roda aqui") : empty ? "falta escolher o macro" : gone ? "não está na Biblioteca"
                    : BoxSub(afterStep, m.Steps.Count),
                Loop = blocked ? "entrada inativa" : node.IsWatch ? "espera, nada roda" : node.Once ? "roda 1 vez e espera" : "repete até sair",
                Wait = node.IsWatch || node.ArriveMs <= 0 ? "" : WaitWords(node.ArriveMs),   // 3.5.3
                Missing = empty || gone,
                Watch = node.IsWatch,
                AddEnabled = !full && _main != null,
                AddText = total ? "Máximo de " + Flow.MaxAllReactions + " reações no fluxo" : full ? "Máximo de " + Flow.MaxReactions + " reações aqui" : _main == null ? "Escolha antes o macro da etapa 1"
                        : "Nova reação"
            };
            // 3.5.9: what it also looks for of the whole flow, and what not.
            foreach (var g in GlobalsHere(_flow, node.Id)) (g.On ? mapped.GlobalsOn : mapped.GlobalsOff).Add(g.Name);
            // 3.5.5: the line ends here: its "new" row makes the next step.
            if (_nextStep > 0 && _line.EndAfter == null && _line.EndNode == node.Id)
            {
                mapped.NextStep = _nextStep;
                mapped.AddText = FlowMap.NextStepText(_nextStep);
                mapped.AddNote = NextStepNote();   // 3.5.9: by a screen, or right after the last step
            }
            else if (mapped.AddEnabled && (node.IsWatch || StepPasses(node.Id))) ExtraRow(mapped, node.IsWatch ? "Reação extra nesta espera" : "Reação extra neste macro");
            return mapped;
        }

        // Distinguish the stage of the flow from the commands inside its macro.
        internal string BoxSub(int afterStep, int steps)
        {
            string count = CommandCount(steps);
            if (afterStep <= 0) return "macro · " + count;
            string full = "Após etapa " + afterStep + " · " + count;
            // (Measured at the window's scale, as the box's room in its pixels.)
            return Draw.MeasureText(full, Fonts.Small, 0f).Width <= P(FlowMap.BoxTextRoom) ? full : "Após etapa " + afterStep;
        }

        // 3.5.9: the note of "+ Próximo passo": by a screen, or right after the last step.
        private string NextStepNote()
        {
            int k = _line.Steps.Count;
            if (AfterStep(_flow, _line) == null) return _rec == null ? "uma foto do jogo agora ou de uma rodada" : "no jogo ou nas fotos da rodada";
            return "por uma tela, ou logo depois do passo " + k;
        }

        // 3.5.9: the step a "logo depois" box follows: the line's last step when
        // the next one would go right after it (it continues, or it passes to an
        // empty "Espera"). Null: none (no step yet; or the line ends in a macro's
        // box, whose macro already runs right after that step).
        internal static Reaction AfterStep(Flow f, FlowLine line)
        {
            if (f == null || line == null || line.Steps.Count == 0) return null;
            if (line.EndAfter != null) return line.EndAfter;
            if (string.IsNullOrEmpty(line.EndNode)) return null;
            var node = f.FindNode(line.EndNode);
            if (node == null || !node.IsWatch || node.Reactions.Count > 0) return null;
            var last = line.Steps[line.Steps.Count - 1];
            return last.Then == "switch" && last.Next != null && last.Next.Id == node.Id ? last : null;
        }

        // 3.6: nothing comes after it yet: it stays, or waits for a screen that
        // was not shown.
        internal static bool OpenEnded(Reaction r)
        {
            return r != null && !r.Everywhere && (r.Then == "continue" || (r.Then == "switch" && r.Next != null && r.Next.IsWatch && r.Next.Reactions.Count == 0));
        }

        // 3.6: why no other screen fits right after it (null: one does).
        internal static string CannotFollow(Flow f, string afterId)
        {
            var r = f == null ? null : f.FindReaction(afterId);
            if (!OpenEnded(r)) return "O caminho mudou. Confira o que vem depois e escolha outra vez.";
            if (r.Next != null) return CannotAddTo(f, r.Next.Id);
            if (TotalFull(f)) return "O fluxo já tem " + Flow.MaxAllReactions + " reações, o máximo de um fluxo.";
            if (f.AllNodes().Count >= Flow.MaxNodes) return "O fluxo já tem " + Flow.MaxNodes + " etapas e esperas, o máximo.";
            return f.LevelOf(f.NodeOf(afterId)) + 1 > Flow.MaxDepth ? "O caminho já tem " + Flow.MaxDepth + " etapas e esperas em seguida, o máximo." : null;
        }

        // 3.6: `made` right after the reaction `afterId`, in the wait it leads
        // to (made now if there was none). Null when done.
        internal static string PutAfter(Flow f, string afterId, Reaction made)
        {
            string why = CannotFollow(f, afterId);
            if (why != null) return why;
            var r = f.FindReaction(afterId);
            if (r.Next == null || r.Then != "switch")
            {
                r.Then = "switch";
                r.BackTo = "";
                r.Next = new FlowNode { Kind = "watch" };
            }
            r.Next.Reactions.Add(made);
            return null;
        }

        // The main's line on the map: how it runs.
        internal static string MainLoopWords(Flow f)
        {
            if (f.MainOnce) return "roda 1 vez e espera";   // 3.5.5
            return f.LoopMode == "time" ? "repete por " + f.MaxMinutes + " min" : "repete até parar";
        }

        // The macro of a branch, read once per filling (null: none, or gone).
        private static string CommandCount(int count) { return count == 1 ? "1 passo" : count + " passos"; }

        internal static string StepsWords(Macro m)
        {
            return m == null ? "" : CommandCount(m.Steps.Count);
        }

        private static Macro LoadMacroFile(string file)
        {
            if (string.IsNullOrEmpty(file)) return null;
            var p = FlowLibrary.MacroPath(file);
            try { return p != null && File.Exists(p) ? Macro.Load(p) : null; } catch { return null; }
        }

        private string CheckNewMacro(string file, string previous)
        {
            if (string.IsNullOrEmpty(file) || Same(file, previous)) return null;
            return CheckActMacro(_flow.Main, file);
        }

        internal static string CheckActMacro(string mainFile, string file)
        {
            return CheckActMacro(mainFile, LoadMacroFile(file), Path.GetFileNameWithoutExtension(file));
        }

        private static string CheckActMacro(string mainFile, Macro chosen, string label)
        {
            if (chosen == null) return "Não consegui abrir o macro selecionado. Confira a Biblioteca e escolha novamente.";
            if (chosen.IsDesktop && (!chosen.IsBound || chosen.CoordinateMode != "client"))
                return "Escolha um macro gravado na janela do jogo.";
            // A draft with no main has no game to compare against yet. An
            // unreadable main, however, cannot establish compatibility.
            Macro main = string.IsNullOrEmpty(mainFile) ? chosen : LoadMacroFile(mainFile);
            if (main == null || main.IsEmpty || main.IsAutoClick)
                return "Não consegui ler o primeiro macro do fluxo. Confira a Biblioteca e tente de novo.";
            string reason = MainForm.FlowMacroRefusal(main, chosen, label);
            return reason == null ? null : "Escolha outro macro. " + reason;
        }

        private static Macro NodeMacro(FlowNode node, Dictionary<string, Macro> macros)
        {
            if (node == null || node.IsWatch || string.IsNullOrEmpty(node.Macro)) return null;
            Macro m;
            if (macros != null && macros.TryGetValue(node.Macro, out m)) return m;
            var p = FlowLibrary.MacroPath(node.Macro);
            try { m = p != null && File.Exists(p) ? Macro.Load(p) : null; } catch { m = null; }
            if (macros != null) macros[node.Macro] = m;
            return m;
        }

        private MapRow RowOf(Reaction r, string nodeId)
        {
            int number = _flow.NumberOf(r);
            Bitmap thumb = null, frame = null;
            var cut = new RectangleF(0, 0, 1, 1);
            float aspect = 16f / 9f;
            string from = "";
            int picture = _walk == null || !r.HasImage ? 0 : _walk.FirstUsableImage(r);
            if (r.HasImage && picture >= 0)
            {
                var im = r.Images[picture];
                // Its picture, by what it is (the same picture is decoded once).
                thumb = _images.Get(im.Png ?? "", delegate { return ReactionPhoto.PieceOf(r, picture); });
                // 3.3.1: the whole screen it was cut from, the cut marked on it.
                if (im.RefW > 0 && im.RefH > 0)
                {
                    aspect = im.RefW / (float)im.RefH;
                    cut = ReactionPhoto.CutOf(im);
                }
                // The recording and time belong exclusively to the first cut.
                if (picture == 0 && _rec != null && r.SourceRecording == _rec.Id && r.SourceMs >= 0 && _rec.Shots.Count > 0)
                {
                    var rec = _rec;
                    int shot = rec.ShotAt(r.SourceMs);
                    frame = _photos.Get(rec.Id + ":" + shot, delegate
                    {
                        try { return rec.LoadThumb(shot); } catch { return null; }
                    });
                    from = "foto de " + MainForm.TakeClock(r.SourceMs);
                }
                else from = picture > 0 ? "foto " + (picture + 1) : string.IsNullOrEmpty(r.SourceRecording) ? "capturada no jogo" : "de uma rodada anterior";
            }
            var here = string.IsNullOrEmpty(nodeId) ? null : _flow.FindNode(nodeId);
            bool waits = here != null && here.IsWatch;
            string named = _flow.DisplayNameOf(r);
            return new MapRow
            {
                Id = r.Id,
                Number = number,
                Name = named,
                Line = FlowWords.Line(r, waits, _places),
                Brief = FlowWords.Brief(r, _places),
                Glyph = FlowWords.Glyph(r, false),
                Speech = FlowWords.Speech(r, named, nodeId, _places),
                Alert = r.IsBad ? "Viu errado no último teste" : FlowWords.IsOff(r) || _twins.Of(r.Id) == null ? "" : "Também reconhece " + NameById(_twins.Of(r.Id)),
                Clicks = ReactionPhoto.ClicksOf(r),
                BackTo = r.Then == "back" ? r.BackTo ?? "" : null,
                Stays = r.Then == "continue",
                Unreached = Unreachable(_flow, nodeId),
                Thumb = thumb,
                Frame = frame,
                Cut = cut,
                Aspect = aspect,
                From = from,
                Act = DoLabel(r),
                Then = ThenPill(r, nodeId ?? ""),
                Stops = r.Then == "stop",
                Mark = r.IsChecked ? RowMark.Ok : r.IsBad ? RowMark.Warn : RowMark.None,
                Off = r.Off || r.StallAfterMinutes < 0,
                Missing = r.Off ? "" : MissingShort(r),
                Node = nodeId,
                Global = r.Everywhere
            };
        }

        private string NameById(string id) { return _flow.DisplayNameOf(_flow.FindReaction(id)); }

        // What comes after, on the pill of the map of 3.5: the page's words
        // ("volta à etapa 1").
        private string ThenPill(Reaction r, string nodeId)
        {
            var here = nodeId.Length == 0 ? null : _flow.FindNode(nodeId);
            return FlowWords.Goes(r, here != null && here.IsWatch, _places);
        }

        private void FillCard()
        {
            if (_flow == null) { DropOptions(); return; }
            _card.PreviewEnabled = _nodeCard.PreviewEnabled = _preview.Enabled;
            _card.PrepareSees = _nodeCard.PrepareSees = !MainForm.SupportsVisualReference(_main);
            _card.PrepareShown = _nodeCard.PrepareShown = !_card.PrepareSees || ReferenceNow != null;
            _card.PrepareEnabled = _nodeCard.PrepareEnabled = Host is IVisualReferenceHost && !Host.FlowIsRunning(_flowPath);
            // The draft is of one reaction, as it is saved now.
            var r = CurrentReaction;
            if (_options != null && (r == null || r.Id != _options.ReactionId || !Same(_optionsFlow, _flowPath))) DropOptions();
            if (_options != null) _options.Reset(r, PlaceOf(r), _flow.MaxRecoveries);
            try
            {
                if (MainShown) { FillMainCard(); return; }
                if (CurrentNode != null) { FillNodeCard(); return; }
                if (r == null) return;
                Pixels photo = null;
                int ms = r.SourceMs;
                if (_rec != null && r.SourceRecording == _rec.Id && ms >= 0 && _rec.Shots.Count > 0)
                    try { photo = _rec.LoadPixels(_rec.ShotAt(ms)); } catch { photo = null; }
                _card.ActMacroSub = r.Act == "macro" ? MacroWords(LoadMacroFile(r.Macro)) : "";
                _card.Fill(r, PlaceOf(r), photo, ms, _rec != null, _flow.LastRehearsal, false, false);
            }
            finally { FitDetail(); }
        }

        // ---- 3.5: the tree -----------------------------------------------------------

        // The main's name as the page says it ("" none chosen).
        private string MainNameNow()
        {
            var m = MainMacro();
            return m == null ? "" : string.IsNullOrEmpty(m.Name) ? Path.GetFileNameWithoutExtension(_flow.Main) : m.Name;
        }

        // A place as the page names it: its macro's name, or what it is without one.
        internal static string NodeName(FlowNode n)
        {
            if (n == null) return "";
            if (n.IsWatch) return "Espera";
            return string.IsNullOrEmpty(n.Macro) ? "etapa sem macro" : Path.GetFileNameWithoutExtension(n.Macro);
        }

        // The same, as who does something: "O Colocar unidades já tem…".
        internal static string NodeSaid(FlowNode n)
        {
            return n == null || n.IsWatch ? "A espera" : string.IsNullOrEmpty(n.Macro) ? "A etapa sem macro" : "O " + NodeName(n);
        }

        private static bool MacroHere(string file)
        {
            var p = FlowLibrary.MacroPath(file);
            return p != null && File.Exists(p);
        }

        // The reactions as the map draws them: the globals, then the main's
        // own, each followed by those of the branch it passes to.
        internal static List<Reaction> MapOrder(Flow f)
        {
            var list = new List<Reaction>();
            var g = new Flow();
            g.Reactions.AddRange(f.Reactions.FindAll(x => x.Everywhere));
            g.Reactions.AddRange(f.Reactions.FindAll(x => !x.Everywhere));
            list.AddRange(g.AllReactions());
            return list;
        }

        // The way from the first stage to another: "Etapa 1 › Etapa 2".
        private string PathTo(string nodeId)
        {
            var way = _flow.NodesBefore(nodeId);
            way.Add(nodeId);
            // 3.5: a way a general reaction opens hangs from every stage.
            string top = way.Find(id => id.Length > 0);
            var into = top == null ? null : _flow.ReactionInto(top);
            var names = new List<string> { into != null && into.Everywhere ? "Em qualquer etapa" : _places.NameOf("") };
            foreach (var id in way) if (id.Length > 0) names.Add(NodeName(_flow.FindNode(id)));
            return string.Join(" › ", names.ToArray());
        }

        // 3.5: the macro it lives under, as its words say it: a wait runs
        // nothing; a stage whose macro is not chosen yet is "macro daqui".
        private static void HereOf(FlowNode node, ReactionPlace at)
        {
            at.HereWatch = node != null && node.IsWatch;
            at.Here = node == null || node.IsWatch ? "" : string.IsNullOrEmpty(node.Macro) ? "macro daqui" : NodeName(node);
        }

        // The list it moves in with ↑ and ↓: the globals among themselves, the
        // main's own, a branch's.
        private static List<Reaction> GroupOf(Flow f, Reaction r)
        {
            string nodeId = f.NodeOf(r.Id);
            if (nodeId == null) return new List<Reaction> { r };
            if (nodeId.Length > 0) return f.FindNode(nodeId).Reactions;
            return f.Reactions.FindAll(x => x.Everywhere == r.Everywhere);
        }

        // Where a reaction is, in a few words: "Etapa 2 · Colocar unidades",
        // "Vale em qualquer etapa".
        internal static string PlaceWords(ReactionPlace at)
        {
            return at.Global ? "Vale em qualquer etapa" : at.PlacesNow.Title(at.NodeId);
        }

        private ReactionPlace PlaceOf(Reaction r)
        {
            string nodeId = _flow.NodeOf(r.Id) ?? "";
            string main = MainNameNow();
            var group = GroupOf(_flow, r);
            var at = new ReactionPlace
            {
                Global = r.Everywhere, Number = group.IndexOf(r) + 1, Count = group.Count,
                Places = _places, NodeId = nodeId, Name = _flow.DisplayNameOf(r)
            };
            if (nodeId.Length == 0) at.Here = main;
            else
            {
                HereOf(_flow.FindNode(nodeId), at);
                at.Path = PathTo(nodeId);
                at.Recovery = FlowScope.InRecovery(_flow, nodeId);
            }
            string mainSaid = main.Length > 0 ? main : _places.NameOf("");
            if (r.Everywhere) at.Backs.Add(new KeyValuePair<string, string>("", mainSaid));
            else if (nodeId.Length > 0)
                foreach (var id in _flow.NodesBefore(nodeId))
                    at.Backs.Add(new KeyValuePair<string, string>(id, id.Length == 0 ? mainSaid : NodeName(_flow.FindNode(id))));
            if (r.Next != null)
            {
                at.NextWatch = r.Next.IsWatch;
                at.NextName = r.Next.IsWatch || string.IsNullOrEmpty(r.Next.Macro) ? "" : Path.GetFileNameWithoutExtension(r.Next.Macro);
                at.NextMissing = at.NextName.Length > 0 && !MacroHere(r.Next.Macro);
                at.NextOnce = !r.Next.IsWatch && r.Next.Once;   // 3.5.15 (D1)
                at.NextReactions = FlowScope.In(_flow, r.Next.Id, FlowScope.InRecovery(_flow, r.Next.Id)).FindAll(FlowScope.Ready).Count;
            }
            at.Step = _flow.Line(true).NumberOf(r);
            if (!FlowWords.IsOff(r))
            {
                at.RecoveryProblem = r.StallAfterMinutes > 0 ? Flow.RecoveryBranchProblem(r) : at.Recovery ? Flow.RecoveryRule(r) : null;
                at.Blocked = FlowScope.Unreached(_flow, nodeId) ??
                             (r.Everywhere && FlowScope.PathToGlobal(_flow, r, null) == null ? "Nenhuma etapa olha esta reação. Ligue-a numa delas, na lista do que a etapa olha." : null);
                string twin = _twins.Of(r.Id);
                at.Twin = twin == null ? "" : NameById(twin);
            }
            return at;
        }

        // Where a new reaction goes: the chosen branch, or the one of the
        // chosen reaction ("" the main; one that is looked for everywhere is
        // the main's).
        private string TargetNode()
        {
            if (_flow == null) return "";
            if (MainShown) return "";
            if (CurrentNode != null) return CurrentNode.Id;
            var r = CurrentReaction;
            if (r == null || r.Everywhere) return "";
            return _flow.NodeOf(r.Id) ?? "";
        }

        // Why no other reaction fits there (null: one does). 12 are looked
        // for at once: the main's list holds the globals too; a branch's has
        // the globals with its own.
        private static string CannotAddTo(Flow f, string nodeId)
        {
            if (f == null) return "";
            if (TotalFull(f)) return "O fluxo já tem " + Flow.MaxAllReactions + " reações, o máximo de um fluxo.";
            int globals = f.Reactions.FindAll(x => x.Everywhere).Count;
            if (string.IsNullOrEmpty(nodeId))
                return f.Reactions.Count >= Flow.MaxReactions ? "Um fluxo tem no máximo " + Flow.MaxReactions + " reações na etapa 1 (contando as que valem em qualquer etapa)." : null;
            var node = f.FindNode(nodeId);
            if (node == null) return "Essa etapa não está mais no fluxo.";
            return node.Reactions.Count + globals >= Flow.MaxReactions
                ? NodeSaid(node) + " já tem " + Flow.MaxReactions + " reações, contando as que valem em qualquer etapa: o máximo."
                : null;
        }

        // 3.5.5: why the line's next step does not fit there (null: it does).
        // After a step that continues, the next one makes a new "Espera a
        // próxima reação" (one more box, one more level).
        internal static string CannotAddAtLineEnd(Flow f)
        {
            if (f == null) return "";
            var line = f.Line(true);
            if (!line.Open) return LineClosedWords(f, line);
            if (line.EndAfter == null) return CannotAddTo(f, line.EndNode);
            if (TotalFull(f)) return "O fluxo já tem " + Flow.MaxAllReactions + " reações, o máximo de um fluxo.";
            if (f.AllNodes().Count >= Flow.MaxNodes) return "O fluxo já tem " + Flow.MaxNodes + " etapas depois da primeira, o máximo.";
            string at = f.NodeOf(line.EndAfter.Id) ?? "";
            int level = (at.Length == 0 ? 0 : f.NodesBefore(at).Count) + 1;
            if (level > Flow.MaxDepth) return "O caminho já tem " + Flow.MaxDepth + " etapas em seguida, o máximo de um fluxo.";
            // (The globals always fit there: with 12 the main is full, and no line starts.)
            return null;
        }

        // 3.5.6: why a reaction extra, looked for in the whole flow, does not fit
        // (null: it does). It counts in the main's list and in every box's.
        internal static string CannotAddGlobal(Flow f)
        {
            if (f == null) return "";
            if (TotalFull(f)) return "O fluxo já tem " + Flow.MaxAllReactions + " reações, o máximo de um fluxo.";
            if (f.Reactions.Count >= Flow.MaxReactions)
                return "A etapa 1 já olha " + Flow.MaxReactions + " reações de cada vez (contando as que valem em qualquer etapa): o máximo.";
            int globals = f.Reactions.FindAll(x => x.Everywhere).Count;
            foreach (var n in f.AllNodes())
                if (n.Reactions.Count + globals + 1 > Flow.MaxReactions)
                    return NodeSaid(n) + " passaria a olhar mais de " + Flow.MaxReactions + " reações de cada vez, contando as que valem em qualquer etapa.";
            return null;
        }

        // 3.5.6: the line's next step would stop a macro: its last step
        // continues the main (or a macro's box), and would wait for the new
        // one instead. Only asked for, never by itself (a flow with its main
        // and one reaction that continues it is not a line).
        internal static bool LineEndStopsMacro(Flow f, FlowLine line)
        {
            if (f == null || line == null || line.EndAfter == null) return false;
            string at = f.NodeOf(line.EndAfter.Id) ?? "";
            if (at.Length == 0) return true;
            var box = f.FindNode(at);
            return box != null && !box.IsWatch;
        }

        // Why the line has no end, and what opens it.
        internal static string LineClosedWords(Flow f, FlowLine line)
        {
            var last = line.ClosedBy;
            if (last != null)
            {
                string after = last.Then == "restart" ? "recomeça" : last.Then == "stop" ? "termina" : "volta";
                return "O caminho acaba em " + f.DisplayNameOf(last) + ": depois dela o fluxo " + after + ". Para seguir daí, mude o Depois dela para Avança.";
            }
            return (line.Steps.Count == 0 ? "Na etapa 1" : "Depois de " + f.DisplayNameOf(line.Steps[line.Steps.Count - 1])) +
                   " há mais de uma reação, e nenhuma é a única que avança: não dá para saber qual vem depois.";
        }

        // 3.5.5: the line's next step, from the reaction `id`: a copy of it (it
        // stays) or itself, taken from where it is (`move`; never a step: the
        // line would lose the steps after it). Null when done; `put` is the step.
        internal static string PutAtLineEnd(Flow f, string id, bool move, out Reaction put)
        {
            put = null;
            var r = f.FindReaction(id);
            if (r == null) return "Essa reação não está mais no fluxo.";
            if (!FlowScope.Ready(r)) return "Ligue e complete a reação antes.";
            if (move)
            {
                int step = f.Line(true).NumberOf(r);
                if (step > 0) return "Ela já está no caminho.";
                var list = f.ReactionsOf(f.NodeOf(id) ?? "");
                if (list == null || !list.Remove(r)) return "Essa reação não está mais no fluxo.";
                put = r;
            }
            else
            {
                // A copy, with no branch of its own: after it, the flow goes on.
                put = Clone(r);
                put.Id = Reaction.NewId();
                put.Next = null;
                put.BackTo = "";
                if (put.Then == "switch" || put.Then == "back") put.Then = "continue";
            }
            put.ClearCheck();   // not rehearsed where it goes
            string why = CannotAddAtLineEnd(f);
            if (why != null) return why;
            if (!f.AddAtLineEnd(put)) return "O caminho do fluxo não tem um fim só.";
            return Fits(f);
        }

        // 3.5: a flow holds at most 200 reactions, in all its branches.
        internal static bool TotalFull(Flow f)
        {
            return f != null && f.AllReactions().Count >= Flow.MaxAllReactions;
        }

        // Whether a flow the page is about to save is one the app writes:
        // none of its macros looks for more than 12 at once, and every way
        // back is on its way. Null, or why not, in words.
        internal static string Fits(Flow f)
        {
            int globals = f.Reactions.FindAll(x => x.Everywhere).Count;
            if (f.Reactions.Count > Flow.MaxReactions)
                return "A etapa 1 passaria a olhar " + f.Reactions.Count + " reações de cada vez (contando as que valem em qualquer etapa); o máximo é " + Flow.MaxReactions + ".";
            foreach (var n in f.AllNodes())
                if (n.Reactions.Count + globals > Flow.MaxReactions)
                    return NodeSaid(n) + " passaria a ter " + (n.Reactions.Count + globals) + " reações, contando as que valem em qualquer etapa; o máximo é " + Flow.MaxReactions + ".";
            var damage = f.Damage();
            if (damage == null) return null;
            // A limit: what the flow would reach; the rest: what would be wrong.
            return damage.StartsWith("mais de ") ? "Não dá: o fluxo passaria a ter " + damage + "." : "Não dá: " + damage + ".";
        }

        // Whether the flow leaves this branch: one of its reactions (or a
        // global that counts there) passes on, goes back or stops. `ready`:
        // only one the run keeps (complete; an incomplete one is left out).
        private bool Leaves(FlowNode node, bool ready)
        {
            return FlowScope.In(_flow, node.Id, FlowScope.InRecovery(_flow, node.Id))
                .Exists(x => (!ready || FlowScope.Ready(x)) && FlowScope.Leaves(x));
        }

        private void FillNodeCard()
        {
            var node = CurrentNode;
            if (node == null) return;
            var m = NodeMacro(node, null);
            bool empty = !node.IsWatch && string.IsNullOrEmpty(node.Macro);
            bool gone = !node.IsWatch && !empty && m == null;
            string name = NodeName(node);
            string kind = node.IsWatch ? "nenhum macro roda aqui" : empty ? "falta escolher o macro" : gone ? "não está na Biblioteca"
                        : "macro · " + StepsWords(m) + (m.IsDesktop && m.AppName.Length > 0 ? " · " + m.AppName : "");
            string blocked = FlowScope.Unreached(_flow, node.Id);
            string say = gone ? "O macro " + name + " não está mais na Biblioteca. Enquanto isso, o fluxo não começa."
                       : empty ? "Sem o macro, o fluxo não começa." : blocked ?? "";
            bool warn = say.Length > 0;
            if (!warn) say = StaysWords(node);
            string why = CannotAddTo(_flow, node.Id);
            var place = _places.Of(node.Id);
            _nodeCard.MacroName = node.IsWatch || empty ? "" : name;
            _nodeCard.MacroSub = MacroWords(m);
            _nodeCard.ViaName = _places.ViaName(place);
            _nodeCard.Recovery = FlowScope.InRecovery(_flow, node.Id);
            _nodeCard.Fill(PathTo(node.Id), kind, empty || gone, say, warn, node.IsWatch, !node.IsWatch && !empty && !gone,
                           why == null && _main != null, why ?? "Escolha antes o macro que começa o fluxo: ele diz em que jogo olhar.",
                           node.ArriveMs, node.Once);
            _nodeCard.ShowLooks(LooksOf(node.Id));
        }

        // With screens to look for and none that takes the flow from here:
        // it is worth knowing (it may be what is wanted).
        private string StaysWords(FlowNode node)
        {
            string id = node == null ? "" : node.Id;
            var looks = FlowScope.In(_flow, id, FlowScope.InRecovery(_flow, id));
            if (looks.Count == 0) return node != null && node.IsWatch ? "Sem nenhuma, ele fica parado aqui." : "";
            if (looks.Exists(x => FlowScope.Ready(x) && FlowScope.Leaves(x))) return "";
            return "Nenhuma delas tira o fluxo daqui: ele fica até você parar.";
        }

        // 3.5.2: the first stage's card: it has no wait on entering, cannot
        // only wait, and never leaves the flow.
        private void FillMainCard()
        {
            var m = _main;
            string name = Path.GetFileNameWithoutExtension(_flow.Main);
            bool gone = m == null;
            string kind = gone ? "não está na Biblioteca"
                        : "primeiro macro · " + StepsWords(m) + (m.IsDesktop && m.AppName.Length > 0 ? " · " + m.AppName : "");
            string say = gone ? "O macro " + name + " não está mais na Biblioteca. Enquanto isso, o fluxo não começa." : StaysWords(null);
            string why = CannotAddTo(_flow, "");
            _nodeCard.MacroName = name;
            _nodeCard.MacroSub = MacroWords(m);
            _nodeCard.ViaName = "";
            _nodeCard.Recovery = false;
            _nodeCard.FillMain(name, kind, gone, say, gone, !gone, why == null && !gone, why ?? "Escolha antes o macro que começa o fluxo: ele diz em que jogo olhar.",
                               _flow.MainArriveMs, _flow.MainOnce);
            _nodeCard.ShowLooks(LooksOf(""));
        }

        // What a macro is, under its name: "9 passos · 7 s".
        internal static string MacroWords(Macro m)
        {
            if (m == null) return "";
            int s = (int)Math.Round(m.CycleMs(m.Speed) / 1000.0);
            return StepsWords(m) + (s <= 0 ? "" : " · " + FlowRunTrack.Spent(TimeSpan.FromSeconds(s)));
        }

        // 3.5.2: a click on the main, on the map: its card (a flow without
        // one: the list to choose it, with Gravar um macro novo on top). A
        // Selecting a box never changes the inspector's folded state.
        private void ChooseMain()
        {
            if (!MainShown && !ResolveDraft()) return;
            if (_flow == null) return;
            if (string.IsNullOrEmpty(_flow.Main)) { OpenMainList(); return; }
            var viewport = _map.CaptureViewport();
            if (!MainShown) _detailBody.Offset = 0;
            _none = false;
            _selectMain = true;
            _selectReaction = null;
            _selectNode = null;
            _map.MainSelected = true;
            _map.SelectedNode = null;
            _map.Selected = null;
            _map.Invalidate();
            FillCard();
            ShowSelectedItemDetails();
            _map.RestoreViewport(viewport);
        }

        // 3.5.3: the "espera ao chegar" of the macro whose card is open, saved
        // at once (as all of this page); the map shows it by its macro.
        private void ChangeWait(int ms)
        {
            if (_flow == null) return;
            bool main = MainShown;
            string nodeId = main ? null : _selectNode;
            if (!main && string.IsNullOrEmpty(nodeId)) return;
            int v = Flow.ClampWait(ms);
            if (Change(delegate(Flow f)
            {
                if (main) { f.MainArriveMs = v; return; }
                var n = f.FindNode(nodeId);
                if (n != null && !n.IsWatch) n.ArriveMs = v;
            }))
                FillMapRows();
            else FillCard();
        }

        // 3.5.9: a reaction of the whole flow looked for in this box (the main's
        // card: the main) or not ("não olhar neste passo").
        private void ChangeGlobalHere(string globalId, bool here)
        {
            if (_flow == null || string.IsNullOrEmpty(globalId)) return;
            bool main = MainShown;
            string nodeId = main ? null : _selectNode;
            if (!main && string.IsNullOrEmpty(nodeId)) return;
            if (Change(delegate(Flow f)
            {
                List<string> skips;
                if (main) skips = f.MainSkipGlobals ?? (f.MainSkipGlobals = new List<string>());
                else
                {
                    var n = f.FindNode(nodeId);
                    if (n == null) return;
                    skips = n.SkipGlobals ?? (n.SkipGlobals = new List<string>());
                }
                skips.Remove(globalId);
                if (!here) skips.Add(globalId);
            }))
            {
                FillMapRows();
            }
            FillCard();
        }

        // 3.5.9: the reactions of the whole flow the box `nodeId` ("" the main)
        // can look for: the ones a run takes (on and ready, as MakeRun leaves
        // out the others), not inside the branch one opens (the run does not
        // look for it there); and whether it does.
        internal static List<GlobalHere> GlobalsHere(Flow f, string nodeId)
        {
            var list = new List<GlobalHere>();
            if (f == null || f.Reactions == null || FlowScope.InRecovery(f, nodeId)) return list;
            nodeId = nodeId ?? "";
            var node = nodeId.Length == 0 ? null : f.FindNode(nodeId);
            if (nodeId.Length > 0 && node == null) return list;
            var skips = node == null ? f.MainSkipGlobals : node.SkipGlobals;
            foreach (var g in f.Reactions)
            {
                if (!FlowScope.Ready(g) || !g.Everywhere) continue;
                if (nodeId.Length > 0 && Flow.InBranchOf(g, nodeId)) continue;
                list.Add(new GlobalHere { Id = g.Id, Name = f.DisplayNameOf(g), On = skips == null || !skips.Contains(g.Id) });
            }
            return list;
        }

        internal sealed class GlobalHere
        {
            public string Id = "", Name = "";
            public bool On = true;
        }

        // 3.5.5: the macro here runs once and then waits for its reactions, or
        // repeats until one takes the flow away.
        private void ChangeOnce(bool ranOnce)
        {
            if (_flow == null) return;
            bool main = MainShown;
            string nodeId = main ? null : _selectNode;
            if (!main && string.IsNullOrEmpty(nodeId)) return;
            if (Change(delegate(Flow f)
            {
                if (main) { f.MainOnce = ranOnce; return; }
                var n = f.FindNode(nodeId);
                if (n != null && !n.IsWatch) n.Once = ranOnce;
            }))
            {
                FillMapRows();
            }
            FillCard();
        }

        // 3.5.3: a wait in the page's words: "5 s", "2,5 s".
        internal static string WaitWords(int ms)
        {
            var br = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
            decimal v = ms / 1000m;
            return (v == decimal.Truncate(v) ? v.ToString("N0", br) : v.ToString("0.#", br)) + " s";
        }

        // A click on a branch's macro, on the map: its card.
        private void ChooseNode(string id)
        {
            if ((_selectNode != id || MainShown) && !ResolveDraft()) return;
            if (_flow == null || _flow.FindNode(id) == null) return;
            var viewport = _map.CaptureViewport();
            if (_selectNode != id || MainShown) _detailBody.Offset = 0;
            _none = false;
            _selectNode = id;
            _selectMain = false;
            _selectReaction = null;
            _map.SelectedNode = id;
            _map.MainSelected = false;
            _map.Selected = null;
            _map.Invalidate();
            FillCard();
            ShowSelectedItemDetails();
            _map.RestoreViewport(viewport);
        }

        // After a change: the flow read again, with that branch's card.
        private void RefreshNode(string nodeId)
        {
            _selectNode = nodeId;
            _selectMain = false;
            Refresh(null);
        }

        private void ShowParts()
        {
            bool any = _flows.Count > 0, has = _flow != null;
            _welcome.Visible = !any;
            // 3.5.15: the flow's own title takes the page's place (3.6: and the
            // invitation, with no flow at all).
            Header.Visible = false;
            _title.Visible = any && !_renaming;
            _state.Visible = any;
            bool walk = has && _walk != null;
            _new.Visible = any && !_renaming && !walk;
            _flowMore.Visible = any && !walk;
            _txtName.Visible = has && _renaming;
            _rehearse.Visible = _run.Visible = _setup.Visible = has && !walk;
            _walkLeave.Visible = walk;
            UpdateFlowToolState();
            bool running = has && Host.FlowIsRunning(_flowPath), mainOk = has && _main != null;
            _run.Caption = running ? "Parar" : "Rodar";
            _run.AccessibleName = running ? "Parar o fluxo" : "Rodar o fluxo";
            _run.Icon = running ? Icons.Stop : Icons.Play;
            // (With its macro missing it still answers: it says what is missing, and where.)
            _run.Enabled = has;
            _rehearse.Enabled = mainOk && _flow.Reactions.Count > 0 && !running;
            _record.Enabled = _paneRecord.Enabled = mainOk && !running;
            _recButton.Enabled = has && !running;
            _paneOpen.Enabled = _photosStrip.Enabled = has && _rec != null && !running;
            _map.Visible = has;
            _tools.Visible = has && !walk;
            _record.Visible = has && _rec == null;
            _recButton.Visible = has && _rec != null;
            if (_rec != null) _tips.SetToolTip(_recButton, "Abrir as fotos da rodada: " + MainForm.ShortRecording(_rec));
            bool paneOpen = has && _detailsOpen, nothing = NothingChosen, stage = has && (CurrentNode != null || MainShown);
            _pane.Visible = paneOpen;
            // Visible is effective (false while the parent page is opening).
            // Derive child state from intent, never from a hidden ancestor.
            _runBody.Visible = paneOpen && nothing && !walk;
            _detailBody.Visible = paneOpen && !nothing && _options == null && !walk;
            if (_options != null) _options.Visible = paneOpen && !walk;
            _walkLines.Visible = paneOpen && walk && _walkSteps;
            _walkBody.Visible = _walkLine.Visible = _walkBack.Visible = _walkStart.Visible = paneOpen && walk && !_walkSteps;
            _card.Visible = has && !nothing && !stage;
            _nodeCard.Visible = stage;
            // Folded, the way back is at the map's foot (the panel is gone).
            _detailsToggle.Visible = has;
            Control home = _detailsOpen ? (Control)_pane : _map;
            if (_detailsToggle.Parent != home) home.Controls.Add(_detailsToggle);
            if (has)
            {
                bool syncing = _syncing;
                _syncing = true;
                try { FillSettings(); } finally { _syncing = syncing; }
                FillPaneHeader();
            }
            if (_picker.Visible) _picker.BringToFront();
            _msg.Visible = _msgShown;
        }

        // Workspace commands change only presentation. Do not reload the file
        // or refill fields: that would discard a field being edited or a photo
        // chosen in the inspector. Freeze the displayed, not just manual, view.
        private void ChangeWorkspaceLayout(Action change)
        {
            var viewport = _map.CaptureViewport();
            change();
            ShowParts();
            Relayout();
            _map.RestoreViewport(viewport);
        }

        // What is chosen on the map shows in the panel; a folded panel stays
        // folded. Call after ResolveDraft succeeds.
        private void ShowSelectedItemDetails()
        {
            ChangeWorkspaceLayout(delegate { });
            _map.AnnounceSelection(true);
        }

        private void ToggleDetails()
        {
            // The keyboard in the panel stays on the toggle; 3.5.15: the layout
            // moves the toggle (the panel's heading, the map's), which drops it.
            bool inside = _pane.ContainsFocus || _detailsToggle.Focused;
            if (inside) _detailsToggle.Focus();
            _walkFolded = false;   // (in the preview: from here on it is the person's choice)
            ChangeWorkspaceLayout(delegate { _detailsOpen = !_detailsOpen; });
            if (inside && !_detailsToggle.Focused && _detailsToggle.CanFocus) _detailsToggle.Focus();
        }

        // □ on the title bar: the map keeps its view through the change.
        internal void SetWide(bool wide)
        {
            if (Host.FlowsWide == wide) return;
            if (_renaming) EndRename(true);
            _picker.Close();
            var viewport = _map.CaptureViewport();
            Host.SetFlowsWide(wide);
            _map.RestoreViewport(viewport);
            FillPaneHeader();
        }

        // 3.5.15: the panel's width, dragged at its edge (kept once let go).
        private void ResizePane(int width, bool keep)
        {
            int logical = (int)Math.Round(width * 96.0 / Math.Max(1, DeviceDpi));
            logical = Math.Max(Settings.FlowPaneMin, Math.Min(Settings.FlowPaneMax, logical));
            if (logical == Host.Settings.FlowPaneWidth && !keep) return;
            Host.Settings.FlowPaneWidth = logical;
            if (keep) { string error; if (!Host.SaveSettings(out error)) Notice("Esta largura vale até fechar o aplicativo. " + error, false); }
            var viewport = _map.CaptureViewport();
            Relayout();
            _map.RestoreViewport(viewport);
        }

        // Native menu semantics expose individual focusable alternatives even
        // when the painted map is zoomed out. In the map's order: each place,
        // then what it looks for.
        private void OpenStageList()
        {
            if (_flow == null || !ResolveDraft()) return;
            if (_moreMenu != null) _moreMenu.Dispose();
            var menu = _moreMenu = AppMenu.Create(Host.Theme);
            menu.AccessibleName = "Etapas de " + _flowName;
            var globals = _flow.Reactions.FindAll(x => x.Everywhere);
            foreach (var g in globals) AddStage(menu, "Em qualquer etapa › " + ReactionLine(g, false), Icons.Image, g.Id, true, _selectReaction == g.Id);
            if (globals.Count > 0) AppMenu.Separator(menu);
            foreach (var place in _places.All)
            {
                AddStage(menu, _places.Title(place.Id), place.Watch ? Icons.Clock : Icons.Play, place.Id, false,
                         place.Id.Length == 0 ? MainShown : _selectNode == place.Id);
                foreach (var r in place.Node == null ? _flow.Reactions.FindAll(x => !x.Everywhere) : place.Node.Reactions)
                    AddStage(menu, "      " + ReactionLine(r, place.Watch), "", r.Id, true, _selectReaction == r.Id);
            }
            AppMenu.Show(menu, _map, new Point(P(8), P(8)), Host.Theme);
        }

        private string ReactionLine(Reaction r, bool waits) { return _flow.DisplayNameOf(r) + "  ·  " + FlowWords.Line(r, waits, _places); }

        private void AddStage(ContextMenuStrip menu, string label, string icon, string id, bool reaction, bool current)
        {
            string shortLabel = label.Length <= 84 ? label : label.Substring(0, 81) + "…";
            var item = AppMenu.Add(menu, shortLabel.Replace("&", "&&"), icon, delegate
            {
                if (reaction) ChooseReaction(id);
                else if (id.Length == 0) ChooseMain();
                else ChooseNode(id);
                if (reaction) _map.FocusOnReaction(id, .85);
                else _map.FocusOn(id, .85);
                _map.Focus();
            }, true, false, current);
            item.AccessibleName = label.Trim();
            item.ToolTipText = label.Trim();
        }

        // ---- the header's lists: the flows, the main macro, a macro to run ----

        private void OpenFlowList()
        {
            if (_picker.Visible && _pickerFor == "flows") { _picker.Close(); return; }
            if (!ReadFlowList()) return;
            _pickerFor = "flows";
            _picker.EntryUnavailable = null;
            _picker.GroupFlows = null;
            var entries = new List<LibraryEntry>();
            foreach (var f in _flows)
                entries.Add(new LibraryEntry
                {
                    Path = f.Path, Name = f.Name, IsFlow = true, FlowReady = f.Usable, Reactions = f.Reactions,
                    Target = f.Target ?? "", AppName = f.AppName ?? "", AppProcess = f.AppProcess ?? "", AppExe = f.AppExe ?? "",
                    Saved = f.Saved, Broken = f.Broken
                });
            _picker.EveryRowUsable = true;
            _picker.SubOf = FlowListSub;
            _picker.ActionsOnTop = false;
            _picker.NewLabel = "Novo fluxo";
            _picker.NewIcon = Icons.Plus;
            _picker.ManageLabel = "Importar um fluxo…";
            _picker.ManageIcon = Icons.Import;
            _picker.ReturnFocus = _title;
            _picker.Open(entries, null, _flowPath, null, "Seus fluxos", new Point(_title.Left + _title.NamePillWidth, _title.Top + _title.NameHeight + P(4)), true, false);
            // Under the title, from its left (a short name put the list at the page's edge).
            _picker.Left = Math.Max(PadX, Math.Min(_title.Left, Content.Width - PadX - _picker.Width));
            KeepPickerInside();
        }

        private string FlowListSub(LibraryEntry e)
        {
            if (e.Broken) return "Arquivo ilegível";
            var f = EntryOf(e.Path);
            string rec = "";
            try
            {
                var r = f == null ? null : RoundRecordings.Open(f.Recording);
                if (r != null) rec = " · fotos de uma rodada";
            }
            catch { rec = " · fotos da rodada ilegíveis"; }
            string app = f != null && string.IsNullOrEmpty(f.Main) ? "Falta o macro que começa" : e.AppName.Length > 0 ? e.AppName : e.IsDesktop ? "Tela do PC" : "BlueStacks";
            return app + " · " + (e.Reactions == 0 ? "nenhuma reação" : e.Reactions == 1 ? "1 reação" : e.Reactions + " reações") + rec;
        }

        private void OpenMainList()
        {
            if (_flow == null) return;
            PickInitial(false);
        }

        private void PickInitial(bool creating)
        {
            List<LibraryEntry> all;
            if (!ReadMacros(out all)) return;
            _pickerFor = creating ? "new" : "main";
            ResetPickerLabels();
            // 3.5.2: a new one recorded from here, on top (as a branch's list).
            _picker.NewLabel = "Gravar um macro novo…";
            _picker.NewIcon = Icons.Record;
            _picker.ActionsOnTop = true;
            _picker.EntryUnavailable = delegate(LibraryEntry e)
            {
                return e.IsDesktop && e.CoordinateMode != "client" ? "Grave na janela do jogo" : null;
            };
            _picker.ReturnFocus = creating ? (_flows.Count == 0 ? _emptyNew : _new) : MainShown ? (Control)_nodeCard : _map;
            var main = creating ? null : FlowLibrary.MacroPath(_flow.Main);
            // 3.6: for a new flow, under the button that asks for it.
            var by = !creating ? null : _flows.Count == 0 ? _emptyNew : _new;
            var from = by == null || by.Parent == Content ? Point.Empty : by.Parent.Location;
            _picker.Open(all, "recording", main, null, "Qual macro começa o fluxo?", by == null ? MapTopRight() : new Point(from.X + by.Right, from.Y + by.Bottom + P(4)), true, false);
            if (by != null) _picker.Left = Math.Max(PadX, Math.Min(from.X + by.Left, Content.Width - PadX - _picker.Width));
            KeepPickerInside();
        }

        // A list opened over the page ends inside it: where it would pass the
        // foot (a card above the map), it opens higher.
        private void KeepPickerInside()
        {
            // Content may be taller than the visible page. Keep the entire
            // popup, including its actions, in viewport coordinates instead.
            _picker.FitHeight(ClientSize.Height - P(12));
            int ceiling = P(6) - Content.Top;
            int foot = ClientSize.Height - P(6) - Content.Top;
            _picker.Top = Math.Max(ceiling, Math.Min(_picker.Top, foot - _picker.Height));
            _picker.Room = new Rectangle(0, ceiling, Content.Width, Math.Max(1, foot - ceiling));   // 3.5.19: a flow opened in it
        }

        // Where the lists over the map open: at its top, on the right.
        private Point MapTopRight() { return new Point(_map.Right - P(8), _map.Top + P(8)); }

        private void ResetPickerLabels()
        {
            _picker.EveryRowUsable = false;
            _picker.EntryUnavailable = null;
            _picker.SubOf = null;
            // 3.5.19: a macro list here groups the macros under their flows,
            // this one open and on top.
            MacroField.GroupUnder(_picker, _flowPath);
            _picker.NewLabel = MacroPicker.DefaultNewLabel;
            _picker.NewIcon = Icons.Record;
            _picker.AutoLabel = MacroPicker.DefaultAutoLabel;
            _picker.AutoIcon = Icons.Plus;
            _picker.ManageLabel = MacroPicker.DefaultManageLabel;
            _picker.ManageIcon = Icons.Folder;
            _picker.ActionsOnTop = false;
        }

        private void Picked(LibraryEntry e)
        {
            string forWhat = _pickerFor;
            _pickerFor = "";
            // The picker can be dismissed by an invalid or now missing file,
            // not only by Escape. Restore the saved choice before validating.
            if (forWhat == "macro" || forWhat == "switch") FillCard();
            if (e == null) return;
            if (forWhat == "flows") { Select(e.Path, null); return; }
            var file = FlowLibrary.MacroFileOf(e.Path);
            if (file == null) return;
            Macro chosen;
            try { chosen = Macro.Load(e.Path); }
            catch { chosen = null; }
            if (chosen == null || chosen.IsEmpty || chosen.IsAutoClick)
            { Tell("Escolha na Biblioteca um macro que tenha passos."); return; }
            if (chosen.IsDesktop && (!chosen.IsBound || chosen.CoordinateMode != "client"))
            { Tell("Escolha um macro gravado na janela do jogo. Gravações antigas com posições da tela não servem para fluxos."); return; }
            string mainFile = forWhat == "new" || forWhat == "main" || _flow == null ? "" : _flow.Main;
            string reason = CheckActMacro(mainFile, chosen, e.Name);
            if (reason != null) { Tell(reason); FillCard(); return; }
            if (forWhat == "new") { CreateNewFlow(file); return; }
            if (forWhat == "after") { CommitAfterStep(_pickFor, file); return; }
            if (forWhat == "main")
            {
                // 3.5.2: a main the flow's other macros do not run with is said first.
                string clash = MainClash(_flow, chosen);
                if (clash != null && Host.Ask(new ChoiceSpec
                    {
                        Context = AskContext,
                        Title = "Trocar o macro da etapa 1?",
                        ObjectName = Path.GetFileNameWithoutExtension(e.Path),
                        ObjectIcon = Icons.Swap,
                        Message = "Com ele na etapa 1, " + clash + " Enquanto isso, o fluxo não começa.",
                        Buttons = new[] { "Cancelar", "Trocar mesmo assim" },
                        Roles = new[] { ButtonRole.Neutral, ButtonRole.Accent }
                    }) != 1) return;
                if (Change(delegate(Flow f) { f.Main = file; })) { Say(null); Refresh(_selectReaction); }
                return;
            }
            if (forWhat == "macro")
            {
                ChangeCardReaction(_pickFor, delegate(Reaction r)
                {
                    r.Act = "macro";
                    r.Macro = file;
                });
                return;
            }
            if (forWhat == "switch") { SetBranch(_pickFor, false, file); return; }
            if (forWhat == "node") SetNodeMacro(_pickFor, false, file);
        }

        // 3.5: a reaction's Depois becomes "passa para" `file` (or "Só olhar"):
        // its branch appears on the map at once. One that passed on already
        // keeps its branch's reactions.
        private void SetBranch(string reactionId, bool watch, string file)
        {
            ChangeCardReaction(reactionId, delegate(Reaction x)
            {
                var node = x.Next ?? new FlowNode();
                node.Kind = watch ? "watch" : "macro";
                node.Macro = watch ? "" : file;
                if (watch) WatchOnly(node);
                x.Then = "switch";
                x.BackTo = "";
                x.Next = node;
            });
        }

        // 3.5: a branch that becomes "Só olhar": its reactions' "Recomeça o
        // <macro>" named a macro that no longer runs there: they continue
        // (only looking), which is what "Só olhar" offers.
        internal static void WatchOnly(FlowNode node)
        {
            if (node == null || !node.IsWatch) return;
            foreach (var y in node.Reactions) if (y.Then == "restart") y.Then = "continue";
        }

        // 3.5: the macro of a branch (Trocar o macro, Só olhar).
        private void SetNodeMacro(string nodeId, bool watch, string file)
        {
            if (string.IsNullOrEmpty(nodeId)) return;
            if (Change(delegate(Flow f)
            {
                var n = f.FindNode(nodeId);
                if (n == null) return;
                n.Kind = watch ? "watch" : "macro";
                n.Macro = watch ? "" : file;
                if (watch) WatchOnly(n);
            })) RefreshNode(nodeId);
        }

        // The list of a branch's macros: the same as Rodar um macro's (the
        // main's kind only), with a new recording and "Só olhar" on top.
        private void OpenBranchList(string forWhat, string forId, string current, Control returnTo, string headline)
        {
            var main = MainMacro();
            List<LibraryEntry> all;
            if (!ReadMacros(out all)) { FillCard(); return; }
            _pickerFor = forWhat;
            _pickFor = forId;
            ResetPickerLabels();
            _picker.NewLabel = "Gravar um macro novo…";
            _picker.NewIcon = Icons.Record;
            _picker.AutoLabel = "Nenhum, só esperar a próxima tela";
            _picker.AutoIcon = Icons.Clock;
            _picker.ActionsOnTop = true;   // the plan: "no alto"
            _picker.ReturnFocus = returnTo;
            _picker.EntryUnavailable = delegate(LibraryEntry e) { return WrongTarget(e, main); };
            _picker.Open(all, main != null && main.IsDesktop ? "desktop" : "emulator", current, null, headline, MapTopRight(), true, forWhat != "after");
            KeepPickerInside();
        }

        // The macro's field, on a stage's card (none runs on the way a stall opens).
        private void OpenNodeList()
        {
            var node = CurrentNode;
            if (node == null) return;
            if (FlowScope.InRecovery(_flow, node.Id)) { Tell("Durante a recuperação ele só olha e clica. Nenhum macro roda."); return; }
            OpenBranchList("node", node.Id, node.IsWatch ? null : FlowLibrary.MacroPath(node.Macro), _nodeCard, "Qual macro roda nesta etapa?");
        }

        // ---- changes: read the file again, change, save --------------------------

        // Applies `change` to the flow as it is on disk and saves it; false
        // with the reason said when that failed (nothing changed then).
        private bool Change(Action<Flow> change)
        {
            string refused;
            bool changed = Change(delegate(Flow f) { change(f); return null; }, out refused);
            if (!changed && refused != null) Tell(refused);   // 3.5: a limit, said
            return changed;
        }

        // 3.5: a change that may be refused as it is made (a branch over 12
        // at once): `refused` says why, and nothing is saved.
        private bool Change(Func<Flow, string> change, out string refused)
        {
            refused = null;
            // A name typed and not confirmed ends first (a click on the card
            // changes the flow before the name box loses the keyboard): the
            // change goes to the flow under its new name.
            if (_renaming) EndRename(true);
            if (string.IsNullOrEmpty(_flowPath)) return false;
            try
            {
                var f = Flow.Load(_flowPath);
                if (f == null) throw new InvalidDataException("O arquivo do fluxo não pôde ser lido.");
                ObserveHistoryFlow(f);
                var historyBefore = f.Clone();
                var beforeNodes = new HashSet<string>();
                foreach (var n in f.AllNodes()) beforeNodes.Add(n.Id);
                refused = change(f);
                if (refused != null) return false;
                // 3.5: a limit the change would pass is said as a limit (the
                // writer would call it a damaged flow).
                refused = Fits(f);
                if (refused != null) return false;
                // Check the exact snapshots before saving. Cancel leaves both
                // the existing undo stack and the file untouched.
                var edit = _editHistory.Prepare(historyBefore, f.Sanitized());
                if (!_editHistory.Fits(edit))
                {
                    if (!ConfirmWithoutHistory()) return false;
                    if (!edit.MatchesBefore(Flow.Load(_flowPath)))
                    {
                        Tell("O fluxo mudou durante a confirmação. Abra-o outra vez antes de editar.");
                        return false;
                    }
                }
                FlowLibrary.SaveOver(f, _flowPath);
                _flow = f;
                RecordFlowEdit(edit, f);
                foreach (var n in f.AllNodes())
                    if (!beforeNodes.Contains(n.Id)) { _newNodeToReveal = n.Id; break; }
                return true;
            }
            catch (Exception ex)
            {
                Tell("Não consegui salvar o fluxo: " + ex.Message);
                return false;
            }
        }

        // After a change: the list and the flow, read again, with that reaction chosen.
        private void Refresh(string reactionId)
        {
            _selectReaction = reactionId;
            Select(_flowPath, reactionId);
        }

        private void ChangeLoop()
        {
            bool time = _loop.SelectedIndex == 1;
            int minutes = _minutes.Value;
            if (Change(delegate(Flow f) { f.LoopMode = time ? "time" : "infinite"; if (time) f.MaxMinutes = minutes; }))
            {
                _map.MainLoop = MainLoopWords(_flow);
                _map.Invalidate();
                _stateParts = StateParts(_flow);
            }
            else if (_flow != null)
            {
                _syncing = true;
                try
                {
                    _loop.SelectedIndex = _flow.LoopMode == "time" ? 1 : 0;
                    _minutes.Value = Math.Max(1, Math.Min(_minutes.Maximum, _flow.MaxMinutes));
                }
                finally { _syncing = false; }
            }
            ShowParts();
            Relayout();
        }

        private void ChangeRecoveries()
        {
            int wanted = _recoveries.Value;
            _recoveries.Suffix = wanted == 1 ? " vez" : " vezes";
            if (Change(delegate(Flow f) { f.MaxRecoveries = wanted; })) return;
            _syncing = true;
            try { _recoveries.Value = _flow == null ? 2 : _flow.MaxRecoveries; }
            finally { _syncing = false; }
        }

        // Mouse and keyboard select alike: a folded inspector stays folded.
        private void ChooseReaction(string id)
        {
            if ((_selectReaction != id || _selectNode != null || MainShown) && !ResolveDraft()) return;
            if (_flow == null || _flow.FindReaction(id) == null) return;
            var viewport = _map.CaptureViewport();
            if (_selectReaction != id || _selectNode != null || MainShown) _detailBody.Offset = 0;
            _none = false;
            _selectReaction = id;
            _selectNode = null;
            _selectMain = false;
            _map.Selected = id;
            _map.SelectedNode = null;
            _map.MainSelected = false;
            _map.Invalidate();
            FillCard();
            ShowSelectedItemDetails();
            _map.RestoreViewport(viewport);
        }

        // A choice on the card is provisional until the write succeeds.
        // FillCard restores the controls without clearing a refusal notice.
        private void ChangeCardReaction(string id, Action<Reaction> edit)
        {
            string reason;
            if (Change(delegate(Flow f)
            {
                var r = f.FindReaction(id);
                if (r == null) return "Essa reação não está mais no fluxo.";
                edit(r);
                return null;
            }, out reason)) Refresh(id);
            else
            {
                FillCard();
                if (reason != null) Tell(reason);
            }
        }

        // 3.5.15: how alike it has to be, from its menu on the card.
        private void ChangeMinScore(int score)
        {
            var r = CurrentReaction;
            if (r == null || !ResolveDraft()) return;
            int v = Math.Max(StepFind.MinMinScore, Math.Min(99, score));
            ChangeCardReaction(r.Id, delegate(Reaction x) { x.MinScore = v; });
        }

        private void ChangeAct(string act)
        {
            var r = CurrentReaction;
            if (r == null) return;
            if (act == "macro")
            {
                // Which macro: the same list as Trocar's, the main's kind only.
                var main = MainMacro();
                List<LibraryEntry> all;
                if (!ReadMacros(out all)) { FillCard(); return; }
                _pickerFor = "macro";
                _pickFor = r.Id;
                ResetPickerLabels();
                // 3.5.2: a macro recorded for it, on top (the reaction changes only when it exists).
                _picker.NewLabel = "Gravar um macro novo…";
                _picker.NewIcon = Icons.Record;
                _picker.ActionsOnTop = true;
                _picker.ReturnFocus = _card.ActControl;
                _picker.EntryUnavailable = delegate(LibraryEntry e) { return WrongTarget(e, main); };
                _picker.Open(all, main != null && main.IsDesktop ? "desktop" : "emulator", FlowLibrary.MacroPath(r.Macro), null,
                             "Qual macro ela roda?", MapTopRight(), true, false);
                KeepPickerInside();
                return;
            }
            ChangeCardReaction(r.Id, delegate(Reaction x) { x.Act = act; });
        }

        // `then`: "continue", "restart", "stop", "switch" (which macro: its
        // list opens, and nothing changes until one is chosen) or "back:<node>".
        // Leaving a branch asks first: its macro and reactions leave the flow.
        private void ChangeThen(string then)
        {
            var r = CurrentReaction;
            if (r == null) return;
            var id = r.Id;
            if (then == "watch")
            {
                // 3.5.4: straight to a branch that waits for the next reaction
                // (one that passed to a macro keeps its reactions there).
                string full = r.Next == null ? CannotBranch(id) : null;
                if (full != null) { Tell(full); FillCard(); return; }
                SetBranch(id, true, "");
                return;
            }
            if (then == "switch")
            {
                string limit = r.Next == null ? CannotBranch(id) : null;
                if (limit != null) { Tell(limit); FillCard(); return; }
                OpenBranchList("switch", id, r.Next != null && !r.Next.IsWatch ? FlowLibrary.MacroPath(r.Next.Macro) : null,
                               _card.VerbControl, "Avançar para qual macro?");
                return;
            }
            string backTo = "";
            if (then.StartsWith("back:")) { backTo = then.Substring(5); then = "back"; }
            if (r.Next != null && !AskDropBranch(r)) { FillCard(); return; }
            ChangeCardReaction(id, delegate(Reaction x)
            {
                x.Then = then;
                x.BackTo = then == "back" ? backTo : "";
                x.Next = null;
            });
        }

        // 3.5: a new branch from this reaction would pass a limit (20 levels,
        // 60 branches): why, or null.
        private string CannotBranch(string reactionId)
        {
            if (_flow == null) return null;
            var f = _flow.Clone();
            var r = f.FindReaction(reactionId);
            if (r == null || r.Next != null) return null;
            r.Then = "switch";
            r.BackTo = "";
            r.Next = new FlowNode { Kind = "watch" };
            return Fits(f);
        }

        // What leaves the flow with a place: "com as 2 reações dela: Carta e Vitória."
        private string WithIts(FlowNode node)
        {
            var names = BranchNames(node, false);
            return names.Count == 0 ? "." : " com " + (names.Count == 1 ? "a reação dela" : "as " + names.Count + " reações dela") + ": " + JoinE(names) + ".";
        }

        // The reactions of a place and of all after it (and, asked, the
        // places' macros too, first).
        private List<string> BranchNames(FlowNode node, bool places)
        {
            var names = new List<string>();
            if (node == null) return names;
            var f = new Flow();
            f.Reactions.AddRange(node.Reactions);
            if (places)
            {
                if (!node.IsWatch) names.Add(NodeName(node));
                foreach (var n in f.AllNodes()) if (!n.IsWatch) names.Add(NodeName(n));
            }
            foreach (var r in f.AllReactions()) names.Add(_flow.DisplayNameOf(r));
            return names;
        }

        // "Carta, Vitória e Derrota"; many: the first ones and how many more.
        private static string JoinE(List<string> names)
        {
            const int most = 5;
            var said = names.Count <= most + 1 ? names : new List<string>(names.GetRange(0, most)) { "mais " + (names.Count - most) };
            return said.Count == 1 ? said[0] : string.Join(", ", said.GetRange(0, said.Count - 1).ToArray()) + " e " + said[said.Count - 1];
        }

        private const string UndoBrings = " Se a edição não couber no histórico, você será avisado antes de salvar.";

        // Asked before what comes after a reaction leaves the flow with its
        // new Depois. True: go on.
        private bool AskDropBranch(Reaction r)
        {
            var node = r.Next;
            bool wait = node.IsWatch;
            string name = _flow.DisplayNameOf(r);
            return Host.Ask(new ChoiceSpec
            {
                Context = AskContext,
                Title = wait ? "Tirar esta espera do fluxo?" : "Tirar esta etapa do fluxo?",
                ObjectName = _places.Title(node.Id),
                ObjectIcon = wait ? Icons.Clock : Icons.Play,
                Message = name + " deixa de avançar, então " + (wait ? "a espera" : "a etapa " + _places.NumberOf(node.Id)) + " sai" + WithIts(node) +
                          (wait || string.IsNullOrEmpty(node.Macro) ? "" : " O macro continua na Biblioteca.") + UndoBrings,
                Buttons = new[] { "Cancelar", "Tirar do fluxo" },
                Roles = new[] { ButtonRole.Neutral, ButtonRole.Danger },
                ButtonIcons = new[] { "", Icons.Trash }
            }) == 1;
        }

        // 3.5: "Gravar um novo": recorded in the main window, as any macro of
        // the library, and tied here once saved: the macro of a branch
        // ("node"), where a reaction passes to ("switch"), or what a reaction
        // runs ("act").
        // 3.5.2: `part` "main" (a new main); `pending`: what else changes in the
        // reaction, only once its macro exists.
        private void DoRecordForBranch(string part, string id, ReactionChange pending = null)
        {
            if (_flow == null || (part != "main" && string.IsNullOrEmpty(id))) return;
            var main = MainMacro();
            if (main == null && part != "main") { Tell("Escolha antes o macro da etapa 1: ele diz em que jogo gravar."); return; }
            var target = new FlowRecordTarget
            {
                FlowPath = _flowPath,
                FlowName = _flowName,
                Part = part,
                Desktop = main != null && main.IsDesktop,
                KindFromSlot = main == null,   // a flow without a main: the Controle's kind
                Pending = pending
            };
            if (part == "main") target.What = "etapa 1";
            else if (part == "node")
            {
                var node = _flow.FindNode(id);
                if (node == null) return;
                target.NodeId = node.Id;
                var into = _flow.ReactionInto(node.Id);
                target.What = into != null ? _flow.DisplayNameOf(into) : NodeName(node);
            }
            else
            {
                var r = _flow.FindReaction(id);
                if (r == null) return;
                target.ReactionId = r.Id;
                target.What = _flow.DisplayNameOf(r);
            }
            string why;
            target.Expected = target.Binding(_flow);
            if (!Host.RecordForFlow(target, out why) && why != null) Tell(why);
        }

        // 3.5: "Editar passos": the step editor on the macro's own file (a
        // branch's, or what a reaction runs), not on a slot.
        private void DoEditNodeSteps()
        {
            var node = CurrentNode;
            if (node == null || node.IsWatch || string.IsNullOrEmpty(node.Macro)) return;
            string why;
            if (!Host.EditMacroFile(node.Macro, _flowPath, node.Id, null, out why) && why != null) Tell(why);
        }

        // 3.5.2: "Editar passos" of the main, on its card.
        private void DoEditMainSteps()
        {
            if (_flow == null || string.IsNullOrEmpty(_flow.Main) || _main == null) return;
            string why;
            if (!Host.EditMacroFile(_flow.Main, _flowPath, null, null, out why) && why != null) Tell(why);
        }

        // 3.5.2: the flow's macros that would not run with `main` as its main
        // (the run's own check), in a line; null when all of them do. One
        // gone from the library is not a clash (its own card says so).
        internal static string MainClash(Flow f, Macro main)
        {
            if (f == null || main == null) return null;
            string refusal = MainForm.FlowMacroRefusal(main, main, "macro inicial");
            if (refusal != null) return refusal;
            if (f.ActiveGuardUsed && !main.IsDesktop)
                return "a recuperação por progresso deste fluxo está disponível só para Tela do PC; desligue-a antes de trocar para Emulador";
            var said = new List<string>();
            int count = 0;
            // BuildRunTree skips both the answer and the destination of an
            // incomplete reaction. Do not let an inactive branch veto a new main.
            foreach (var r in f.EnabledReactions())
            {
                string problem = MainForm.SavedReactionProblem(r, main);
                if (problem != null) return "confira a reação “" + f.DisplayNameOf(r) + "”. " + problem;
                if (!r.IsReady) continue;
                if (r.Act == "macro")
                {
                    string why = ClashOf(r.Macro, main, Path.GetFileNameWithoutExtension(r.Macro) + " (que a reação " + f.DisplayNameOf(r) + " roda)");
                    if (why != null) { count++; if (said.Count < 2) said.Add(why); }
                }
                var n = r.Next;
                if (r.Then != "switch" || n == null || n.IsWatch || string.IsNullOrEmpty(n.Macro)) continue;
                string branch = ClashOf(n.Macro, main, NodeName(n) + " (etapa)");
                if (branch != null) { count++; if (said.Count < 2) said.Add(branch); }
            }
            if (count == 0) return null;
            for (int i = 1; i < said.Count; i++) said[i] = char.ToUpperInvariant(said[i][0]) + said[i].Substring(1);   // a sentence each
            return (count == 1 ? "uma parte do fluxo não roda: " : count + " partes do fluxo não rodam: ") + string.Join(" ", said.ToArray()) +
                   (count > said.Count ? " (e mais " + (count - said.Count) + ")" : "");
        }

        private static string ClashOf(string file, Macro main, string label)
        {
            var path = FlowLibrary.MacroPath(file);
            Macro m = null;
            try { if (path != null && File.Exists(path)) m = Macro.Load(path); } catch { m = null; }
            return m == null ? null : MainForm.FlowMacroRefusal(main, m, label);
        }

        private void DoEditActSteps()
        {
            var r = CurrentReaction;
            if (r == null || r.Act != "macro" || string.IsNullOrEmpty(r.Macro)) return;
            string why;
            if (!Host.EditMacroFile(r.Macro, _flowPath, null, r.Id, out why) && why != null) Tell(why);
        }

        // "Tirar esta etapa", on its card: the reaction that led to it stays,
        // and goes nowhere. One with reactions may lose only its macro: it
        // becomes a wait, and keeps them.
        private void DoRemoveBranch()
        {
            var node = CurrentNode;
            var into = node == null ? null : _flow.ReactionInto(node.Id);
            if (into == null) return;
            bool wait = node.IsWatch, keeps = !wait && node.Reactions.Count > 0;
            string id = into.Id, nodeId = node.Id;
            var buttons = new List<string> { "Cancelar" };
            if (keeps) buttons.Add("Tirar só o macro");
            buttons.Add(wait ? "Tirar a espera" : "Tirar a etapa");
            int answer = Host.Ask(new ChoiceSpec
            {
                Context = AskContext,
                Title = wait ? "Tirar esta espera?" : "Tirar esta etapa?",
                ObjectName = _places.Title(nodeId),
                ObjectIcon = wait ? Icons.Clock : Icons.Play,
                Message = "Sai do fluxo" + WithIts(node) + (wait || string.IsNullOrEmpty(node.Macro) ? "" : " O macro continua na Biblioteca.") + "\n" +
                          _flow.DisplayNameOf(into) + " continua, mas deixa de avançar." +
                          (keeps ? " Para guardar as reações daqui, tire só o macro: ele passa a esperar por elas." : "") + UndoBrings,
                Buttons = buttons.ToArray(),
                Roles = keeps ? new[] { ButtonRole.Neutral, ButtonRole.Neutral, ButtonRole.Danger } : new[] { ButtonRole.Neutral, ButtonRole.Danger },
                ButtonIcons = keeps ? new[] { "", Icons.Clock, Icons.Trash } : new[] { "", Icons.Trash }
            });
            if (keeps && answer == 1)
            {
                SetNodeMacro(nodeId, true, "");
                if (CurrentNode != null && CurrentNode.IsWatch) Notice("Agora ele só espera ali. As reações continuam.", true);
                return;
            }
            if (answer != buttons.Count - 1) return;
            if (Change(delegate(Flow f)
            {
                var x = f.FindReaction(id);
                if (x == null) return;
                x.Then = "continue";
                x.BackTo = "";
                x.Next = null;
                x.StallAfterMinutes = 0;   // with nowhere to go, it recovers nothing
            }))
            {
                _selectNode = null;
                _selectMain = false;
                Refresh(id);
            }
        }

        private void BeginRename()
        {
            if (!ResolveDraft()) return;
            if (_flow == null) return;
            _renaming = true;
            _txtName.Text = _flowName;
            ShowParts();
            Relayout();
            _txtName.SelectAllAndFocus();
        }

        private void EndRename(bool keep)
        {
            if (!_renaming) return;
            _renaming = false;
            string wanted = MacroLibrary.Sanitize(_txtName.Text ?? "");
            if (keep && _flow != null && wanted.Length > 0 && wanted != _flowName)
            {
                try
                {
                    var from = _flowPath;
                    var to = FlowLibrary.Rename(from, wanted);
                    Host.FlowMoved(from, to);
                    _flowPath = to;
                    Refresh(_selectReaction);
                    return;
                }
                catch (Exception ex) { Say("Não consegui renomear: " + ex.Message); }
            }
            ShowParts();
            Relayout();
        }

        // ---- flows -----------------------------------------------------------------

        private void DoNew()
        {
            if (!ResolveDraft()) return;
            PickInitial(true);
        }

        // 3.6: asked from the Biblioteca.
        internal void StartNew() { DoNew(); }

        private void CreateNewFlow(string initialFile)
        {
            if (initialFile == null && Host.Ask(new ChoiceSpec
            {
                Context = "Novo fluxo",
                Title = "Criar o fluxo e gravar?",
                Message = "O fluxo fica criado mesmo se você cancelar a gravação. Dá para escolher o primeiro macro depois, ou mandar o fluxo para a Lixeira.",
                Buttons = new[] { "Cancelar", "Criar e gravar" },
                Roles = new[] { ButtonRole.Neutral, ButtonRole.Accent }
            }) != 1) return;
            try
            {
                var path = FlowLibrary.Save(new Flow { Main = initialFile ?? "" }, _flows.Count == 0 ? "Meu primeiro fluxo" : "Meu fluxo");
                if (!ReadFlowList()) return;
                Select(path, null);
                if (initialFile == null && Same(path, _flowPath)) DoRecordForBranch("main", "");
            }
            catch (Exception ex) { Tell("Não consegui criar o fluxo: " + ex.Message); }
        }

        private void DoTrash()
        {
            if (!ResolveDraft()) return;
            var path = _flowPath;
            if (string.IsNullOrEmpty(path)) return;
            var name = _flow != null ? _flowName : Path.GetFileNameWithoutExtension(path);
            if (Host.Ask(new ChoiceSpec
                {
                    Context = "Fluxos",
                    Title = "Mandar para a Lixeira?",
                    ObjectName = name,
                    ObjectIcon = Icons.Flow,
                    Message = "Só o fluxo sai. Os macros e as fotos dele continuam guardados. Na Lixeira ele não é apagado de vez: dá para restaurar, em Biblioteca.",
                    Buttons = new[] { "Cancelar", "Mandar para a Lixeira" },
                    Roles = new[] { ButtonRole.Neutral, ButtonRole.Danger },
                    ButtonIcons = new[] { "", Icons.Trash }
                }) != 1) return;
            if (!FlowLibrary.Trash(path)) { Tell("Não consegui mandar para a Lixeira" + (FlowLibrary.LastError != null ? ": " + FlowLibrary.LastError : ".")); return; }
            Host.FlowMoved(path, null);
            _flowPath = null;
            _selectReaction = null;
            Reload(null);
        }

        private void DoUse()
        {
            if (_flow == null) return;
            string why;
            if (!Host.UseFlow(_flowPath, out why)) Tell(why);
        }

        private void DoRecord(string target = null, string expectedAfter = null)
        {
            if (!ResolveDraft()) return;
            if (_flow == null) return;
            string why;
            if (!Host.RecordRound(_flowPath, out why, target, expectedAfter) && why != null) Tell(why);
        }

        // What a screen taught to a recovery is, among the ones asked for.
        private static bool Teaches(string teach) { return teach == "way" || teach == "start"; }

        // The photos of the round (a round photographed first when there are
        // none), opened on what is asked for; "Tirar uma foto agora" there
        // comes back to the game's screen for the same place.
        private void AddFromRecording(string nodeId, string expectedAfter, string afterId = null, bool everywhere = false, string teach = "")
        {
            string target = (teach == "stage" ? RecordingViewer.StageTarget : RecordingViewer.NewTarget) +
                            (afterId != null ? RecordingViewer.AfterTarget + afterId : everywhere ? RecordingViewer.GlobalPlace
                          : Teaches(teach) ? (teach == "start" ? RecordingViewer.StartTarget : RecordingViewer.WayTarget) + nodeId
                          : (expectedAfter != null ? RecordingViewer.StepTarget : "") + (nodeId ?? ""));
            string path = _flowPath;
            _liveInstead = delegate
            {
                if (!IsDisposed && _flow != null && Same(path, _flowPath)) AddLiveAt(nodeId, expectedAfter != null, afterId, everywhere, teach);
            };
            if (_rec == null && Teaches(teach))
            {
                // This is still the same edit. Photographing a round does not
                // leave the page or require applying an unfinished recovery.
                string why;
                if (!Host.RecordRound(_flowPath, out why, target, expectedAfter) && why != null) Tell(why);
                return;
            }
            if (_rec == null) { DoRecord(target, expectedAfter); return; }
            Host.OpenRecording(_flowPath, null, target, -1, expectedAfter);
        }

        // 3.6: what "Tirar uma foto agora" does, once the photos' window is gone.
        private Action _liveInstead;
        internal void CaptureInstead()
        {
            var live = _liveInstead;
            _liveInstead = null;
            if (live == null) return;
            if (IsHandleCreated) BeginInvoke(live); else live();
        }

        private void DoOpenRecording(string reactionId)
        {
            if (!ResolveDraft()) return;
            if (_flow == null) return;
            _stageHad = null;
            // 3.5.5: a new one goes to the line's end, when it has one.
            if (reactionId == null) Host.OpenRecording(_flowPath, null, RecordingViewer.LineTarget + TargetNode());
            else Host.OpenRecording(_flowPath, reactionId);
        }

        // Its macro says which game to look at: nothing comes before it.
        private bool NeedsMain()
        {
            if (!string.IsNullOrEmpty(_flow.Main)) return false;
            Tell("Escolha primeiro o macro que começa o fluxo: ele diz em que jogo olhar.");
            return true;
        }

        // 3.6: "Próxima etapa", under a stage with nothing after it yet, or
        // after a reaction that stays there.
        private void DoNextStage(string nodeId, string afterId)
        {
            if (!_map.Overview) { if (afterId != null) DoAddNextStep(); else DoAddReaction(nodeId); return; }
            if (!ResolveDraft() || _flow == null || NeedsMain()) return;
            _stageHad = null;
            var node = afterId != null ? null : _flow.FindNode(nodeId);
            // A wait with nothing to look for: what it comes after decides.
            var after = afterId != null ? _flow.FindReaction(afterId) : node != null && node.IsWatch && node.Reactions.Count == 0 ? _flow.ReactionInto(node.Id) : null;
            string place = after != null ? _flow.NodeOf(after.Id) ?? "" : nodeId ?? "";
            if (FlowScope.InRecovery(_flow, after != null && after.Next != null ? after.Next.Id : place))
            { Tell("Durante a recuperação nenhum macro roda: use Nova reação."); return; }
            string why = after != null ? CannotFollow(_flow, after.Id) : CannotAddTo(_flow, place) ?? CannotStage(place);
            if (why != null) { Tell(why); return; }
            if (after != null)
            {
                int c = AskWhatFollows(after);
                if (c == 2) { OpenBranchList("after", after.Id, null, _map, "Qual macro roda em seguida?"); return; }
                if (c != 1) return;
            }
            _stagePath = _flowPath;
            _stageHad = new HashSet<string>();
            foreach (var r in _flow.AllReactions()) _stageHad.Add(r.Id);
            AddFromPhoto(place, false, after == null ? null : after.Id, false, "stage");
        }

        // Another stage after this place would pass a limit (null: it fits).
        private string CannotStage(string nodeId)
        {
            if (_flow.AllNodes().Count >= Flow.MaxNodes) return "O fluxo já tem " + Flow.MaxNodes + " etapas e esperas, o máximo.";
            return _flow.LevelOf(nodeId) + 1 > Flow.MaxDepth ? "O caminho já tem " + Flow.MaxDepth + " etapas e esperas em seguida, o máximo." : null;
        }

        // 1 another screen, 2 a macro right away, anything else nothing.
        private int AskWhatFollows(Reaction after)
        {
            return Host.Ask(new ChoiceSpec
            {
                Context = "Fluxos" + (!string.IsNullOrEmpty(_flow.Name) ? " · " + _flow.Name : ""),
                Title = "O que vem depois?",
                ObjectName = "Depois de " + _flow.DisplayNameOf(after),
                ObjectIcon = Icons.Next,
                Message = "**Outra tela:** ele espera ela aparecer e só então roda o próximo macro.\n" +
                          "**Um macro, logo em seguida:** roda uma vez, " + WaitWords(AfterStepWaitMs) + " depois, sem esperar outra tela.",
                Buttons = new[] { "Cancelar", "Outra tela", "Um macro, logo em seguida" },
                Roles = new[] { ButtonRole.Neutral, ButtonRole.Neutral, ButtonRole.Accent },
                ButtonIcons = new[] { "", Icons.Photo, Icons.Play }
            });
        }

        // "Próxima etapa" asks for the screen first. Its reaction made (here,
        // or back from the recording's window), the macro that runs after it
        // is asked for. Closing the list leaves the reaction as it is.
        private string _stagePath;
        private HashSet<string> _stageHad;   // the reactions there were (null: nothing asked)

        private void FollowStage()
        {
            if (_stageHad == null || _flow == null) return;
            if (!Same(_stagePath, _flowPath)) { _stageHad = null; return; }
            var made = _flow.AllReactions().FindAll(r => !_stageHad.Contains(r.Id));
            if (made.Count == 0) return;   // the recording may still come
            _stageHad = null;
            if (made.Count > 1 || made[0].Then != "continue" || made[0].Everywhere || CannotBranch(made[0].Id) != null) return;
            string id = made[0].Id;
            Action ask = delegate
            {
                if (IsDisposed || _flow == null || _flow.FindReaction(id) == null) return;
                ChooseReaction(id);
                if (_selectReaction == id) OpenBranchList("switch", id, null, _map, "Qual macro roda depois?");
            };
            // The page may still be opening: once it is laid out.
            if (IsHandleCreated) BeginInvoke(ask); else ask();
        }

        // 3.6: the "+" of the ones that count in any stage.
        private void DoAddAnywhere()
        {
            if (!ResolveDraft() || _flow == null || NeedsMain()) return;
            _stageHad = null;
            string why = CannotAddGlobal(_flow);
            if (why != null) { Tell(why); return; }
            AddFromPhoto("", false, null, true);
        }

        // 3.6: a click on the map itself: nothing chosen, the panel shows the
        // flow's own settings.
        private void ChooseNothing()
        {
            if (_flow == null || (_selectReaction == null && _selectNode == null && !_selectMain) || !ResolveDraft()) return;
            var viewport = _map.CaptureViewport();
            _none = true;
            _selectReaction = null;
            _selectNode = null;
            _selectMain = false;
            _map.Selected = _map.SelectedNode = null;
            _map.MainSelected = false;
            _map.Invalidate();
            FillCard();
            ShowParts();
            Relayout();
            _map.RestoreViewport(viewport);
        }

        // 3.6: a new one starts from a photo of the game: with photos of a
        // round, straight on them (one taken now is a button away there);
        // without, which of the two ways to have one. `teach`: a screen of a
        // recovery ("way": one to close, "start": the one that says it is
        // back), or "stage": the one the next stage waits for.
        private void AddFromPhoto(string nodeId, bool append, string afterId = null, bool everywhere = false, string teach = "")
        {
            string expectedAfter = !append ? null : _line.EndAfter == null ? "" : _line.EndAfter.Id;
            int from = _rec != null ? 2 : Host.Ask(new ChoiceSpec
            {
                Context = "Fluxos" + (!string.IsNullOrEmpty(_flow.Name) ? " · " + _flow.Name : ""),
                Title = "De onde vem a foto do jogo?",
                Message = "Ele compara essa foto com a tela do jogo.\n\n" +
                          "**Fotografar uma rodada:** uma rodada inteira em fotos. Depois é só apontar as telas que importam.\n" +
                          "**Tirar uma foto só:** deixe a tela certa aparecer no jogo e congele.",
                Buttons = new[] { "Cancelar", "Tirar uma foto só", "Fotografar uma rodada" },
                Roles = new[] { ButtonRole.Neutral, ButtonRole.Neutral, ButtonRole.Accent },
                ButtonIcons = new[] { "", Icons.Photo, Icons.Film }
            });
            if (from == 1) AddLiveAt(nodeId, append, afterId, everywhere, teach);
            else if (from == 2) AddFromRecording(nodeId, expectedAfter, afterId, everywhere, teach);
        }

        // Nova reação: beside a stage (or a wait) on the map, and in its panel.
        private void DoAddReaction(string nodeId)
        {
            if (!ResolveDraft()) return;
            if (_flow == null || NeedsMain()) return;
            _stageHad = null;
            string why = CannotAddTo(_flow, nodeId);
            if (why != null) { Tell(why); return; }
            // 3.5.5: the box where the line ends makes its next step there.
            bool end = _nextStep > 0 && _line.EndAfter == null && _line.EndNode != null && _line.EndNode == (nodeId ?? "");
            // (3.6: what may come right after a reaction is under "Próxima etapa".)
            if (end && !_map.Overview && HandledAsAfterStep(_line)) return;   // 3.5.9: by a screen, or right after the last step
            AddFromPhoto(nodeId, end);
        }

        // 3.5.5: "+ Próximo passo" on the map, in front of the last step: the
        // recording, on the line's end (or a round recorded first).
        private void DoAddNextStep()
        {
            if (!ResolveDraft()) return;
            if (_flow == null) return;
            string why = CannotAddAtLineEnd(_flow);
            if (why != null) { Tell(why); return; }
            var line = _flow.Line(true);
            if (HandledAsAfterStep(line)) return;   // 3.5.9: by a screen, or right after the last step
            string near = line.EndNode ?? (line.EndAfter != null ? _flow.NodeOf(line.EndAfter.Id) ?? "" : "");
            AddFromPhoto(near, true);
        }

        // 3.5.9: where the next step can come right after the last one, asks how
        // it starts: by a screen (false: the caller goes on, as before) or right
        // after the last step (its box made here). True: done (or Cancelar).
        private bool HandledAsAfterStep(FlowLine line)
        {
            var after = AfterStep(_flow, line);
            if (after == null) return false;
            int n = line.Steps.Count;
            int c = Host.Ask(new ChoiceSpec
            {
                Context = "Fluxos" + (!string.IsNullOrEmpty(_flow.Name) ? " · " + _flow.Name : ""),
                Title = "Como o passo " + (n + 1) + " começa?",
                ObjectName = FlowMap.NextStepText(n + 1),
                ObjectIcon = Icons.Plus,
                Message = "**Por uma tela:** tire a foto do jogo ou escolha nas fotos da rodada. O fluxo espera a imagem e age quando ela aparece.\n" +
                          "**Logo depois do passo " + n + ":** um macro roda sozinho depois do passo " + n + ", sem olhar a tela. Antes, ele espera " +
                          WaitWords(AfterStepWaitMs) + " (você muda no cartão dele).",
                Buttons = new[] { "Cancelar", "Por uma tela", "Logo depois" },
                Roles = new[] { ButtonRole.Neutral, ButtonRole.Neutral, ButtonRole.Accent },
                ButtonIcons = new[] { "", Icons.Photo, Icons.Play }
            });
            if (c == 2) { DoAddAfterStep(after.Id, n); return true; }
            return c != 1;
        }

        // 3.5.9: "Logo depois do passo N": the last step passes to a box of its
        // own (an empty "Espera" becomes it), whose macro runs once, a while
        // after the step; its card opens, with the list to choose or record it.
        internal const int AfterStepWaitMs = 3000;

        private void DoAddAfterStep(string stepId, int n)
        {
            var r = _flow == null ? null : _flow.FindReaction(stepId);
            if (r == null) return;
            string full = r.Then == "switch" && r.Next != null ? null : CannotBranch(stepId);
            if (full != null) { Tell(full); return; }
            OpenBranchList("after", stepId, null, _map, "Macro logo depois do passo " + n);
        }

        // The picker can be dismissed with Esc or a click outside. It has no
        // file, selection or history side effects until a macro is confirmed.
        private void CommitAfterStep(string stepId, string file)
        {
            string nodeId = null, reason;
            if (!Change(delegate(Flow f)
            {
                var x = f.FindReaction(stepId);
                if (!OpenEnded(x)) return "O caminho mudou. Confira o que vem depois e escolha outra vez.";
                var node = x.Then == "switch" && x.Next != null ? x.Next : new FlowNode();
                node.Kind = "macro";
                node.Macro = file;
                node.Once = true;
                node.ArriveMs = AfterStepWaitMs;
                x.Then = "switch";
                x.BackTo = "";
                x.Next = node;
                nodeId = node.Id;
                return null;
            }, out reason))
            {
                if (reason != null) Tell(reason);
                return;
            }
            RefreshNode(nodeId);
            ShowSelectedItemDetails();
        }

        // "Escolher nas fotos da rodada" on the card (or "Fotografar uma
        // rodada" without them). 3.6: `points`: where it clicks, not its photo.
        private void DoPick(bool points)
        {
            var r = CurrentReaction;
            if (r == null) return;
            if (_rec != null) Host.OpenRecording(_flowPath, r.Id, points ? RecordingViewer.PointsTarget : "", ShownImage());   // 3.5.2: of several, the one on show
            else DoRecord();
        }

        // One more photo: from the round's when there are some.
        private void DoAddPhoto()
        {
            var r = CurrentReaction;
            if (r == null) return;
            if (_rec == null) { DoCaptureLive(true); return; }
            string id = r.Id, path = _flowPath;
            var before = _flow;
            _liveInstead = delegate
            {
                if (IsDisposed || !Same(path, _flowPath) || CurrentReaction == null || CurrentReaction.Id != id) return;
                if (!ReactionPhoto.SameEdit(before, _flow, id)) { Tell(ReactionPhoto.Changed); return; }
                DoCaptureLive(true);
            };
            Host.OpenRecording(_flowPath, id, RecordingViewer.MoreTarget);
        }

        internal bool PhotoCurrent(string path, string id, RecordingViewer viewer)
        {
            return !Same(path, _flowPath) || CurrentReaction == null || CurrentReaction.Id != id || viewer.MatchesPhoto(_flow);
        }

        // 3.5.2: said, and the new picture shown (it looked as if nothing happened).
        internal void SayPhotoAdded(string id)
        {
            var x = _flow == null ? null : _flow.FindReaction(id);
            if (x == null || x.Images.Count < 2) return;
            _card.ShowPicture(x.Images.Count - 1);
            Notice(_flow.DisplayNameOf(x) + " agora tem " + x.Images.Count + " fotos: ela age quando qualquer uma aparecer.", true);
        }

        private void DoExport()
        {
            if (_flow == null) return;
            bool failed;
            var said = ExportDialog(Host.Window, _flowPath, _flowName, out failed);
            if (said != null) Tell(said);
        }

        // One file with the flow and a copy of every macro it uses. Shared
        // with the drawer's Exportar for a slot that holds a flow. Null when
        // cancelled; otherwise what happened.
        internal static string ExportDialog(IWin32Window owner, string flowPath, string name, out bool failed)
        {
            failed = false;
            string target;
            var suggested = MacroLibrary.Sanitize(name) + FlowLibrary.BundleExtension;
            if (ExportPathForTests != null) target = ExportPathForTests(suggested);
            else
                using (var dlg = new SaveFileDialog())
                {
                    dlg.Title = "Exportar fluxo";
                    dlg.Filter = "Fluxo do MacroTouch (*" + FlowLibrary.BundleExtension + ")|*" + FlowLibrary.BundleExtension;
                    dlg.FileName = suggested;
                    target = dlg.ShowDialog(owner) == DialogResult.OK ? dlg.FileName : null;
                }
            if (target == null) return null;
            try
            {
                var f = Flow.Load(flowPath);
                if (f == null) throw new InvalidDataException("O arquivo do fluxo não pôde ser lido.");
                List<string> missing;
                string imageSummary;
                var text = FlowLibrary.ExportBundle(f, out missing, out imageSummary);
                var host = owner as IPageHost;
                if (host != null && host.Ask(new ChoiceSpec
                {
                    Context = "Fluxos · Exportar",
                    Title = "Revisou as imagens que vai compartilhar?",
                    ObjectName = name, ObjectIcon = Icons.Export,
                    Message = imageSummary + "\r\n\r\nOs recortes, imagens de busca e fotos escolhidas podem conter informações pessoais. As fotos da rodada e as dos testes ficam neste PC." +
                              (missing.Count == 0 ? "" : "\r\n\r\n" + (missing.Count == 1 ? "Falta 1 macro" : "Faltam " + missing.Count + " macros") + " na Biblioteca. O arquivo será incompleto."),
                    Buttons = new[] { "Cancelar", "Exportar" },
                    Roles = new[] { ButtonRole.Neutral, ButtonRole.Accent }
                }) != 1) return null;
                File.WriteAllText(target, text, new UTF8Encoding(false));
                var names = new List<string>();
                foreach (var m in missing) names.Add(Path.GetFileNameWithoutExtension(m));
                return missing.Count == 0
                    ? "Exportado com os macros que ele usa (" + f.MacroNames().Count + "). Quem importar recebe tudo junto; as fotos da rodada ficam neste PC."
                    : "Exportado sem " + string.Join(", ", names.ToArray()) + " (não está na Biblioteca). Quem importar recebe o resto do fluxo e o aviso do que faltou.";
            }
            catch (Exception ex) { failed = true; return "Não consegui exportar: " + ex.Message; }
        }

        private void DoImport()
        {
            if (!ResolveDraft()) return;
            string file;
            if (ImportPathForTests != null) file = ImportPathForTests();
            else
                using (var dlg = new OpenFileDialog())
                {
                    dlg.Title = "Importar fluxo";
                    dlg.Filter = "Fluxo do MacroTouch (*" + FlowLibrary.BundleExtension + ")|*" + FlowLibrary.BundleExtension + "|Todos os arquivos (*.*)|*.*";
                    file = dlg.ShowDialog(Host.Window) == DialogResult.OK ? dlg.FileName : null;
                }
            if (string.IsNullOrEmpty(file)) return;
            try
            {
                var info = new FileInfo(file);
                if (info.Length > 96L * 1024 * 1024) throw new InvalidDataException("O arquivo é grande demais.");
                var result = FlowLibrary.ImportBundle(File.ReadAllText(file, Encoding.UTF8));
                if (!ReadFlowList()) return;
                Select(result.FlowPath, null);
                var sb = new StringBuilder("Importado: \"" + result.FlowName + "\".");
                if (result.MacrosAdded > 0) sb.Append(" ").Append(result.MacrosAdded).Append(result.MacrosAdded == 1 ? " macro novo na Biblioteca." : " macros novos na Biblioteca.");
                if (result.MacrosSame > 0) sb.Append(" ").Append(result.MacrosSame).Append(result.MacrosSame == 1 ? " já estava aqui." : " já estavam aqui.");
                if (result.Renamed.Count > 0) sb.Append(" Com outro nome (já havia um diferente): ").Append(string.Join(", ", result.Renamed.ToArray())).Append(".");
                sb.Append(" Teste no jogo antes de deixar sozinho: as imagens vieram de outro computador.");
                Tell(sb.ToString());
                if (result.Missing.Count > 0 && Host.Ask(new ChoiceSpec
                    {
                        Context = "Fluxos",
                        Title = "Importado, mas faltaram partes",
                        ObjectName = result.FlowName,
                        ObjectIcon = Icons.Flow,
                        Message = "Faltou no arquivo:\n• " + string.Join("\n• ", result.Missing.ToArray()) +
                                  "\n\nO resto veio. Essas partes ficaram vazias: escolha um macro daqui para cada uma, ou peça a quem mandou o que faltou.",
                        Buttons = new[] { "Depois", "Resolver agora" },
                        Roles = new[] { ButtonRole.Neutral, ButtonRole.Accent }
                    }) == 1)
                    ResolveMissing(result);
            }
            catch (Exception ex) { Tell("Não consegui importar: " + ex.Message); }
        }

        // "Resolver agora", after a flow came in without some of its macros:
        // the list of the first part that is missing opens, as a click on it
        // would open it (the main macro's first; it says in which game).
        private void ResolveMissing(FlowLibrary.ImportResult result)
        {
            if (_flow == null) return;
            if (result.MainMissing && string.IsNullOrEmpty(_flow.Main)) { OpenMainList(); return; }
            var r = result.FirstMissingReaction == null ? null : _flow.FindReaction(result.FirstMissingReaction);
            if (r == null) return;
            if (r.Act == "macro" && string.IsNullOrEmpty(r.Macro))
            {
                ChooseReaction(r.Id);
                ChangeAct("macro");
                return;
            }
            // 3.5: the macro of the branch it passes to.
            if (r.Next != null && !r.Next.IsWatch && string.IsNullOrEmpty(r.Next.Macro))
            {
                ChooseNode(r.Next.Id);
                OpenNodeList();
            }
        }

        // ---- reactions ---------------------------------------------------------------

        // 3.5.1: the macros a reaction may run, as its card's list offers them:
        // of the main's kind (either kind when the main is not found), usable,
        // never an auto-clicker nor a flow. The capture's Ação lists these.
        internal static List<LibraryEntry> ActMacros(string mainFile)
        {
            var main = LoadMacroFile(mainFile);
            return MacroLibrary.All().FindAll(e => !e.IsFlow && !e.IsAutoClick && e.Usable && WrongTarget(e, main) == null);
        }

        // Cheap metadata filter. Full validation still takes place on selection,
        // including window geometry, since a file may change while the list is open.
        internal static string WrongTarget(LibraryEntry e, Macro main)
        {
            if (e.IsDesktop && e.CoordinateMode != "client") return "Grave na janela do jogo";
            if (main == null) return null;
            if (e.IsDesktop != main.IsDesktop) return "Outro modo de execução";
            if (main.IsDesktop)
            {
                if (!string.Equals(e.AppProcess, main.AppProcess, StringComparison.OrdinalIgnoreCase)) return "Outro aplicativo · use " + main.AppName;
            }
            else if (!string.IsNullOrEmpty(main.Resolution) && !string.IsNullOrEmpty(e.Resolution) && main.Resolution != e.Resolution)
                return "Outra resolução · use " + main.Resolution;
            return null;
        }

        private bool ReadMacros(out List<LibraryEntry> all)
        {
            string error;
            if (MacroLibrary.TryAll(out all, out error)) return true;
            Tell(error);
            return false;
        }

        private bool EditorMacros(out List<LibraryEntry> all)
        {
            if (!ReadMacros(out all)) return false;
            all.RemoveAll(e => e.IsFlow || e.IsAutoClick || !e.Usable || WrongTarget(e, _main) != null);
            return true;
        }

        // 3.5.2: a new picture for a reaction. With several, it takes the place
        // of the one at `index` (the one on show) and the others stay; with one
        // (or `index` -1), it is the only one. True when one of several went.
        internal static bool PutImage(Reaction r, ReactionImage image, int index)
        {
            if (index >= 0 && r.Images != null && r.Images.Count > 1 && index < r.Images.Count) { r.Images[index] = image; return true; }
            r.Images = new List<ReactionImage> { image };
            return false;
        }

        // 3.5.2: of a reaction with several pictures, the one on show in its
        // card (the drawer's, when open); -1 with one.
        private int ShownImage()
        {
            var c = _card;
            return c.PreviewCount > 1 ? c.PreviewShown : -1;
        }

        // 3.5.2: "Gravar um macro novo", second in the list of a reaction's macro
        // (chosen by its place, never by its words). 3.5.4: the list is the
        // MacroField's (the names no longer cut to the box here).
        internal const string RecordNewItem = MacroField.RecordItem;

        // A new one from the game's screen now: the second way (the first is
        // the photos of the round). 3.6: `afterId`: right after that reaction,
        // in the wait it leads to; `everywhere`: it counts in any stage.
        private void AddLiveAt(string target, bool append, string afterId = null, bool everywhere = false, string teach = "")
        {
            var source = Teaches(teach) ? TeachingFlow(target) : _flow;
            if (source == null) { Tell("O caminho mudou. Abra a reação outra vez."); return; }
            string full = afterId != null ? CannotFollow(source, afterId) : everywhere ? CannotAddGlobal(source) : append ? CannotAddAtLineEnd(source) : CannotAddTo(source, target);
            if (full != null) { Tell(full); return; }
            if (NeedsMain()) return;
            int number = afterId != null ? 1 : everywhere ? _flow.Reactions.FindAll(x => x.Everywhere).Count + 1
                       : append ? _line.Steps.Count + 1 : (target.Length == 0 ? source.Reactions.FindAll(x => !x.Everywhere).Count : source.FindNode(target).Reactions.Count) + 1;
            var r = new Reaction { Name = NewReactionName(source, "Reação ", number), Everywhere = everywhere };
            string place = afterId != null ? "depois de " + _flow.DisplayNameOf(_flow.FindReaction(afterId)) : everywhere ? "vale em qualquer etapa"
                         : teach == "start" ? "a tela do começo" : teach == "way" ? "uma tela para fechar" : "na " + _places.Short(target);
            bool recordNew = false;
            var made = EditReactionForTests != null ? EditReactionForTests(Clone(r)) : CaptureNew(r, place, teach, FlowScope.InRecovery(_flow, target), out recordNew);
            if (made == null) return;
            if (string.IsNullOrWhiteSpace(made.Name)) made.Name = r.Name;   // 3.5.16 (S1): never saved empty
            if (Teaches(teach))
            {
                string why = KeepScreen(target, made);
                if (why != null) Tell(why);
                return;
            }
            string said;
            if (SaveEdit(made, r, delegate(Flow f, Reaction x)
            {
                var list = f.ReactionsOf(target);
                if (list == null) return "Essa etapa não está mais no fluxo.";
                if (afterId != null && !x.Everywhere) return PutAfter(f, afterId, x) ?? Fits(f);
                if (append && !x.Everywhere)
                {
                    if (!SameRoute(_line, f.Line(true)))
                        return "O fim do fluxo mudou. Selecione a etapa outra vez.";
                    string error = CannotAddAtLineEnd(f);
                    if (error != null) return error;
                    if (!f.AddAtLineEnd(x)) return "Não há uma próxima etapa disponível aqui.";
                    return Fits(f);
                }
                string why = everywhere && x.Everywhere ? CannotAddGlobal(f) : CannotAddTo(f, target);
                if (why != null) return why;
                // One of any stage: in the main's list, with the others like it.
                if (x.Everywhere) f.Reactions.Add(x);
                else f.AddBeside(target, x);   // 3.5.6: the line keeps its end
                return Fits(f);
            }, out said))
            {
                _selectNode = null;   // the new one's card, as in the main
                _selectMain = false;
                Refresh(made.Id);
                if (recordNew && _flow != null && _flow.FindReaction(made.Id) != null) DoRecordForBranch("act", made.Id);
            }
            if (said != null) Tell(said);
        }

        // A reaction's screen taken from the game now: its cut, then what to do
        // when it appears. The rest is on its card. `recordNew`: its macro is
        // recorded next. Null: cancelled, or refused (and said).
        private Reaction CaptureNew(Reaction r, string place, string teach, bool recovery, out bool recordNew)
        {
            recordNew = false;
            bool looks = teach == "start" || teach == "stage";   // only looked at
            bool choose = teach.Length == 0 && !recovery;
            List<LibraryEntry> options = null;
            if (choose && !EditorMacros(out options)) return null;
            var req = new CaptureRequest
            {
                Title = "Nova reação · " + place,
                Owner = "Nova reação",
                Purpose = place,
                What = teach == "start" ? "a tela do começo" : "a tela que ela deve reconhecer",
                Looker = "a reação",
                WantClicks = !looks,
                NeedClicks = !looks && !choose,
                ChooseAct = choose,
                OfferRecordNew = choose,
                Act = "clicks",
                Macros = options,
                FlowPath = _flowPath ?? "",
                MaxClicks = choose ? Flow.MaxClicks : 1
            };
            string why = null;
            var res = CaptureForTests != null ? CaptureForTests(req) : Host.CaptureOver(_flow.Main, req, out why);
            if (res == null) { if (why != null) Tell(why); return null; }
            var image = ReactionForm.ImageFrom(res.Frame, res.Cut, out why);
            if (image == null) { Tell(why); return null; }
            var made = Clone(r);
            made.Id = r.Id;
            made.Images = new List<ReactionImage> { image };
            made.Act = looks ? "none" : res.Act == "macro" || res.Act == "none" ? res.Act : "clicks";
            made.Macro = made.Act == "macro" ? res.Macro ?? "" : "";
            if (res.RecordNew) { made.Act = "macro"; made.Macro = ""; recordNew = true; }
            made.Clicks = new List<ReactionClick>();
            if (made.Act == "clicks" && res.Clicks != null)
            {
                foreach (var p in res.Clicks) made.Clicks.Add(new ReactionClick { X = p.X, Y = p.Y, DelayAfterMs = 800 });
                made.ClickRefW = res.Frame.Width;
                made.ClickRefH = res.Frame.Height;
            }
            // The start's screen is only looked at: the flow is back at its first stage.
            if (teach == "start") { made.Then = "back"; made.BackTo = ""; }
            return made;
        }

        // 3.5: what Mais opções made, saved even when a part of it would pass
        // a limit: its "Vale em qualquer etapa", or its Depois, goes back to what
        // it was (and that is said), never the whole edit. `put` places the
        // reaction in the flow read again; `before`, as it was. `said`: what
        // to tell (null: nothing).
        private bool SaveEdit(Reaction made, Reaction before, Func<Flow, Reaction, string> put, out string said)
        {
            said = made.Act == "macro" ? CheckNewMacro(made.Macro, before.Act == "macro" ? before.Macro : null) : null;
            if (said == null && made.Next != null && !made.Next.IsWatch)
                said = CheckNewMacro(made.Next.Macro, before.Next == null || before.Next.IsWatch ? null : before.Next.Macro);
            if (said != null) return false;
            string refused;
            if (Change(f => put(f, made), out refused)) return true;
            if (refused == null) return false;
            bool global = made.Everywhere != before.Everywhere;
            bool then = made.Then != before.Then || (made.BackTo ?? "") != (before.BackTo ?? "") ||
                        (made.Next == null ? "" : made.Next.Id) != (before.Next == null ? "" : before.Next.Id);
            // Teaching a recovery is atomic. A partial fallback here could
            // leave its trigger with no exit or replace its previous behavior.
            if ((global || then) && made.StallAfterMinutes == 0 && before.StallAfterMinutes == 0)
            {
                var rest = Clone(made);
                rest.Everywhere = before.Everywhere;
                // Settle can change the destination as a consequence of scope.
                // Restore the two together, even when also saving a new name.
                if (then)
                {
                    rest.Then = before.Then;
                    rest.BackTo = before.BackTo;
                    rest.Next = before.Next == null ? null : Clone(before).Next;
                }
                if (!Same(rest, before))
                {
                    string again;
                    if (Change(f => put(f, rest), out again))
                    {
                        string scope = before.Everywhere ? "ela continua valendo em qualquer etapa" : "ela não passou a valer em qualquer etapa";
                        string detail = (global ? scope : "") + (global && then ? " e " : "") + (then ? "o Depois dela ficou como estava" : "");
                        said = "Salvei a reação, mas " + detail + ". " + refused;
                        return true;
                    }
                    if (again == null) return false;
                }
            }
            said = refused;
            return false;
        }

        private static bool Same(Reaction a, Reaction b)
        {
            return JsonCanon.Same(Flow.NewSerializer(), a, b);   // by value: the text can change its keys' order
        }

        // Commit the same editor in a dialog or in the inspector. Re-read the
        // file at the save boundary: a long-lived draft must not overwrite an
        // edit made by another window. Existing branch-limit checks still apply.
        // `most`: the flow's limit of recoveries, changed with it (0: as it was).
        private bool ApplyReactionEdit(Reaction made, Reaction before, int most, out string said)
        {
            said = null;
            string id = before.Id;
            Reaction disk;
            try { disk = Flow.Load(_flowPath).FindReaction(id); }
            catch (Exception ex) { Tell("Não consegui reler o fluxo: " + ex.Message); return false; }
            if (disk == null || !Same(disk, before))
            { Tell("Esta reação mudou ou saiu do fluxo. Cancele o rascunho e abra-a outra vez; nada foi sobrescrito."); return false; }
            made.Id = id;
            // 3.5.16 (S1): an emptied name keeps the one it had (never saved empty).
            if (string.IsNullOrWhiteSpace(made.Name)) made.Name = string.IsNullOrWhiteSpace(before.Name) ? NewReactionName(_flow, "Reação ", PlaceOf(before).Number) : before.Name;
            if (disk.Next != null && (made.Next == null || made.Next.Id != disk.Next.Id) && !AskDropBranch(disk))
            {
                made.Then = disk.Then; made.BackTo = disk.BackTo; made.Next = disk.Next;
            }
            int mended = 0;
            bool saved = SaveEdit(made, before, delegate(Flow f, Reaction x)
            {
                var old = f.FindReaction(id);
                if (old == null || !Same(old, before)) return "Esta reação mudou durante a edição; nada foi sobrescrito.";
                // The whole subtree matched the original. Keep the taught
                // screens in the draft, including when reusing an existing wait.
                if (most > 0 && _options != null && f.MaxRecoveries != _options.OriginalMax)
                    return "O limite de tentativas mudou. Revise a recuperação antes de aplicar.";
                WatchOnly(x.Next);
                string nodeId = f.NodeOf(id);
                var list = f.ReactionsOf(nodeId);
                int i = list.IndexOf(old);
                if (x.Everywhere && nodeId.Length > 0) { list.RemoveAt(i); f.Reactions.Add(x); }
                else list[i] = x;
                // What is after it went back to places no longer on its way.
                mended = x.Everywhere != before.Everywhere ? f.MendBacks() : 0;
                if (most > 0) f.MaxRecoveries = most;
                return Fits(f);
            }, out said);
            if (!saved && said != null) Tell(said);
            if (saved && mended > 0)
                said = (said == null ? "" : said + " ") + (mended == 1 ? "Uma reação passou" : mended + " reações passaram") +
                       " a voltar para a etapa 1: o destino de antes ficou fora do caminho.";
            return saved;
        }

        // A new picture, taken from the game now (and the clicks, for a reaction
        // that clicks), or one more picture for the same answer.
        private void DoCaptureLive(bool more) { DoCaptureLive(more, false); }

        private void DoCaptureLive(bool more, bool pointsOnly)
        {
            var r = CurrentReaction;
            if (r == null || _flow == null) return;
            if (string.IsNullOrEmpty(_flow.Main)) { Tell("Escolha antes o macro da etapa 1: ele diz em que jogo fotografar."); return; }
            var before = _flow;
            string path = _flowPath;
            pointsOnly = pointsOnly && r.HasImage;
            string name = _flow.DisplayNameOf(r);
            int shown = more ? -1 : ShownImage();   // 3.5.2: of several, the one on show is replaced
            List<LibraryEntry> options = null;
            if (!more && !pointsOnly && !EditorMacros(out options)) return;
            var req = new CaptureRequest
            {
                Title = (pointsOnly ? "Marcar o clique · " : more ? "Mais uma foto · " : shown >= 0 ? "Trocar a foto " + (shown + 1) + " · " : "Trocar a foto · ") + name,
                Owner = name,
                Purpose = pointsOnly ? "ajustar o clique" : more ? "mais uma foto, do jogo" : shown >= 0 ? "a foto " + (shown + 1) + " de " + r.Images.Count + ", do jogo" : "foto nova, do jogo",
                What = "a tela de " + name,
                Looker = "a reação",
                // 3.5.1: the last step is its Ação (clicks, a macro, nothing), as
                // the card's; one more picture keeps what it does.
                WantClicks = !more,
                ClicksOnly = pointsOnly,
                NeedClicks = pointsOnly,
                ChooseAct = !more && !pointsOnly,
                OfferRecordNew = !more && !pointsOnly,
                Act = r.Act,
                ActMacro = r.Macro ?? "",
                Macros = options,
                FlowPath = _flowPath ?? "",
                MaxClicks = FlowScope.InRecovery(_flow, _flow.NodeOf(r.Id)) ? 1 : Flow.MaxClicks
            };
            // The picture it has now: the screen to wait for.
            if (r.HasImage)
            {
                var im = r.Images[Math.Max(0, shown)];
                try { req.Current = Pixels.FromPngBase64(im.Png, ImageFind.MaxSide); } catch { req.Current = null; }
                if (pointsOnly)
                {
                    req.StartCut = new Rectangle(im.X, im.Y, im.W, im.H);
                    req.StartRef = new Size(im.RefW, im.RefH);
                    req.StartClicks = ReactionPhoto.PointsOn(r, req.StartRef);
                }
            }
            string why = null;
            var res = CaptureForTests != null ? CaptureForTests(req) : Host.CaptureOver(_flow.Main, req, out why);
            if (res == null) { if (why != null) Tell(why); return; }
            var id = r.Id;
            if (!Same(path, _flowPath) || (_flow != before && !ReactionPhoto.SameEdit(before, _flow, id))) { Tell(ReactionPhoto.Changed); return; }
            ReactionImage image = null;
            if (!pointsOnly)
            {
                image = ReactionForm.ImageFrom(res.Frame, res.Cut, out why);
                if (image == null) { Tell(why); return; }
            }
            else if (res.Frame == null || res.Clicks == null || res.Clicks.Count == 0 || res.Clicks.Count > req.MaxClicks)
            { Tell("Confira os pontos do clique e tente de novo."); return; }
            // 3.5.2: "Gravar um macro novo": the new picture waits for the macro
            // (nothing of the reaction changes until it exists).
            if (!more && !pointsOnly && res.RecordNew)
            {
                DoRecordForBranch("act", id, new ReactionChange { Images = new List<ReactionImage> { image }, SourceRecording = "", SourceMs = -1, ImageIndex = shown });
                return;
            }
            if (!more && !pointsOnly && res.Act == "macro")
            {
                why = CheckNewMacro(res.Macro, r.Act == "macro" ? r.Macro : null);
                if (why != null) { Tell(why); return; }
            }
            var clicks = res.Clicks == null ? new List<Point>() : new List<Point>(res.Clicks);
            var frame = res.Frame;
            bool replacedOne = false;
            if (ChangePhoto(before, id, delegate(Reaction x)
            {
                if (more)
                {
                    if (x.Images.Count >= Flow.MaxImagesPerReaction) return name + " já tem " + Flow.MaxImagesPerReaction + " fotos, o máximo. Troque ou tire uma delas.";
                    x.Images.Add(image);
                }
                else
                {
                    // 3.5.2: of several, the one on show (the others stay); the
                    // recording's photo was the first's.
                    if (!pointsOnly) replacedOne = PutImage(x, image, shown);
                    if (!pointsOnly && (!replacedOne || shown == 0))
                    {
                        x.SourceRecording = "";
                        x.SourceMs = -1;
                    }
                    // 3.5.1: what it does, as chosen in the capture's Ação.
                    string act = pointsOnly ? "clicks" : res.Act == "clicks" || res.Act == "macro" || res.Act == "none" ? res.Act : x.Act;
                    if (act == "clicks")
                    {
                        if (clicks.Count > 0)
                        {
                            x.Clicks = ReactionPhoto.ClicksAt(x, clicks);
                            x.Act = "clicks";
                            x.ClickRefW = frame.Width;
                            x.ClickRefH = frame.Height;
                            if (pointsOnly) return ReactionPhoto.PointsProblem(x, shown, LoadMain(before));
                        }
                    }
                    else
                    {
                        x.Act = act;
                        if (act == "macro" && !string.IsNullOrEmpty(res.Macro)) x.Macro = res.Macro;
                        x.Clicks = new List<ReactionClick>();
                    }
                }
                return null;
            }))
            {
                if (more) SayPhotoAdded(id);
                else if (replacedOne) Notice("A foto " + (shown + 1) + " de " + name + " foi trocada por uma do jogo, agora. As outras continuam.", true);
            }
        }

        private bool ChangePhoto(Flow before, string id, Func<Reaction, string> edit)
        {
            string why;
            if (!Change(delegate(Flow f)
            {
                if (!ReactionPhoto.SameEdit(before, f, id)) return ReactionPhoto.Changed;
                var x = f.FindReaction(id);
                string error = edit(x);
                if (error == null) x.ClearCheck();
                return error;
            }, out why))
            {
                if (why != null) Tell(why);
                return false;
            }
            Refresh(id);
            return true;
        }

        // 3.6: one of several pictures leaves: the one on show.
        private void DoDropImage()
        {
            var r = CurrentReaction;
            int at = _card.PreviewShown;
            if (r == null || r.Images.Count < 2 || at < 0 || at >= r.Images.Count) return;
            string name = _flow.DisplayNameOf(r);
            if (!ChangePhoto(_flow, r.Id, delegate(Reaction x)
            {
                x.Images.RemoveAt(at);
                if (at == 0) { x.SourceRecording = ""; x.SourceMs = -1; }   // the round's photo was the first one's
                return null;
            })) return;
            var now = _flow == null ? null : _flow.FindReaction(r.Id);
            if (now != null && now.Images.Count < r.Images.Count)
                Notice("A foto saiu de " + name + ". " + (now.Images.Count == 1 ? "Agora ela procura só uma." : "As outras continuam."), true);
        }

        // Within its own list (the globals among themselves, the first stage's
        // own, another place's); the order is the priority. `by`: the places it
        // moves (int.MinValue: to the front); `chosen`: the reaction to show
        // then (null: the stage on show stays).
        private void MoveReaction(string id, int by, string chosen)
        {
            if (Change(delegate(Flow f)
            {
                var x = f.FindReaction(id);
                string nodeId = x == null ? null : f.NodeOf(id);
                if (nodeId == null) return;
                var list = f.ReactionsOf(nodeId);
                // Its neighbour in its group (the globals and the first stage's own share a list).
                int step = by < 0 ? -1 : 1;
                do
                {
                    int at = list.IndexOf(x), to = -1;
                    for (int i = at + step; i >= 0 && i < list.Count; i += step)
                    {
                        if (list[i].Everywhere != x.Everywhere) continue;
                        // A stage hides the global that led to it. Swap only
                        // the visible pair, leaving other positions untouched.
                        if (chosen == null && x.Everywhere && Flow.InBranchOf(list[i], _selectNode)) continue;
                        to = i;
                        break;
                    }
                    if (to < 0) return;
                    list[at] = list[to];
                    list[to] = x;
                } while (by == int.MinValue);
            }))
                Refresh(chosen);
        }

        private void DoRemoveReaction()
        {
            if (!ResolveDraft()) return;
            var r = CurrentReaction;
            if (r == null) return;
            string id = r.Id, name = _flow.DisplayNameOf(r), nodeId = _flow.NodeOf(id) ?? "";
            var after = BranchNames(r.Next, true);
            if (Host.Ask(new ChoiceSpec
                {
                    Context = AskContext,
                    Title = "Tirar " + name + "?",
                    ObjectName = name,
                    ObjectIcon = Icons.Photo,
                    ObjectView = ViewOf(r),
                    Message = (after.Count == 0 ? "Só ela sai. O resto do fluxo fica igual."
                             : "Vai junto o que vem depois dela: " + JoinE(after) + ". Os macros continuam na Biblioteca.") + UndoBrings,
                    Buttons = new[] { "Cancelar", "Tirar a reação" },
                    Roles = new[] { ButtonRole.Neutral, ButtonRole.Danger },
                    ButtonIcons = new[] { "", Icons.Trash }
                }) != 1) return;
            // Chosen next: its neighbour in its group, or the stage it was in.
            var group = GroupOf(_flow, r);
            int k = group.IndexOf(r);
            string next = group.Count > 1 ? group[k + 1 < group.Count ? k + 1 : k - 1].Id : null;
            if (Change(delegate(Flow f)
            {
                var list = f.ReactionsOf(f.NodeOf(id) ?? "");
                if (list != null) list.RemoveAll(x => x.Id == id);
            }))
            {
                if (next == null && !r.Everywhere)
                {
                    if (nodeId.Length > 0) _selectNode = nodeId; else _selectMain = true;
                    _selectReaction = null;
                }
                Refresh(next);
            }
        }

        // The reaction as its card shows it (its photo, its name and where it
        // is), for a question about it.
        private Control ViewOf(Reaction r)
        {
            Pixels photo = null;
            int ms = r.SourceMs;
            if (_rec != null && r.SourceRecording == _rec.Id && ms >= 0 && _rec.Shots.Count > 0)
                try { photo = _rec.LoadPixels(_rec.ShotAt(ms)); } catch { photo = null; }
            return new ReactionSummary(r, photo, ms, _flow.DisplayNameOf(r), PlaceWords(PlaceOf(r)));
        }

        // 3.5.5: "Pôr no fim da linha", in the card's ⋯: a copy of the reaction
        // as the line's next step (it stays where it is), or the reaction itself
        // taken there (one that opens no way). Each is tried on a copy of the
        // flow first: the question says what it comes after, or why not.
        private void DoToLineEnd()
        {
            if (!ResolveDraft()) return;
            var r = CurrentReaction;
            if (r == null || _flow == null) return;
            string id = r.Id, name = _flow.DisplayNameOf(r);
            string copyWhy, moveWhy, copyAfter, moveAfter;
            int copyAt = TryLineEnd(id, false, out copyWhy, out copyAfter), moveAt = TryLineEnd(id, true, out moveWhy, out moveAfter);
            if (copyAt == 0 && moveAt == 0) { Tell("Não dá para usar no fim do caminho: " + Reason(copyWhy)); return; }
            // Where it goes, as the line will be (taking it from its place may make the line).
            string after = copyAt > 0 ? copyAfter : moveAfter;
            string said = (after.Length == 0 ? "Ela vira a primeira reação do caminho." : "Ela passa a vir depois de " + after + ": o fluxo espera por ela antes de seguir.") + "\n" +
                          (copyAt == 0 ? "**Levar** tira esta daqui." : moveAt > 0 ? "**Copiar** deixa esta onde está. **Levar** tira daqui."
                                       : "**Copiar** deixa esta onde está. Levar não dá: " + Reason(moveWhy));
            var buttons = new List<string> { "Cancelar" };
            var roles = new List<ButtonRole> { ButtonRole.Neutral };
            var icons = new List<string> { "" };
            if (moveAt > 0) { buttons.Add("Levar"); roles.Add(copyAt > 0 ? ButtonRole.Neutral : ButtonRole.Accent); icons.Add(Icons.Right); }
            if (copyAt > 0) { buttons.Add("Copiar"); roles.Add(ButtonRole.Accent); icons.Add(Icons.Copy); }
            int c = Host.Ask(new ChoiceSpec
            {
                Context = AskContext,
                Title = "Usar " + name + " no fim do caminho?",
                ObjectName = name,
                ObjectIcon = Icons.Photo,
                ObjectView = ViewOf(r),
                Message = said,
                Buttons = buttons.ToArray(),
                Roles = roles.ToArray(),
                ButtonIcons = icons.ToArray()
            });
            if (c < 1 || c >= buttons.Count) return;
            bool move = buttons[c] == "Levar";
            string made = null, refused;
            if (Change(delegate(Flow f)
            {
                Reaction put;
                string why = PutAtLineEnd(f, id, move, out put);
                if (why == null) made = put.Id;
                return why;
            }, out refused))
            {
                Refresh(made);
                Notice((move ? "Levada" : "Copiada") + " para o fim do caminho. Teste o fluxo antes de deixá-lo sozinho.", true);
            }
            else if (refused != null) Tell(refused);
        }

        // The step `id` would become at the line's end, on a copy of the flow
        // (0: it would not; `why`), and the name of the one before it there
        // ("": it would be the first).
        private int TryLineEnd(string id, bool move, out string why, out string after)
        {
            var f = _flow.Clone();
            Reaction put;
            after = "";
            why = PutAtLineEnd(f, id, move, out put);
            if (why != null) return 0;
            var line = f.Line(true);
            int n = line.NumberOf(put);
            if (n > 1) after = f.DisplayNameOf(line.Steps[n - 2]);
            return n;
        }

        // Why not, to follow "Levar não dá: " (a limit of the file says "Não dá:" itself).
        private static string Reason(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.StartsWith("Não dá: ", StringComparison.Ordinal)) s = s.Substring(8);
            return char.ToLowerInvariant(s[0]) + s.Substring(1);
        }

        internal static Reaction Clone(Reaction r)
        {
            // A subtree does not contain the other globals to which its
            // SkipGlobals refer. Sanitize only the complete flow at save time.
            if (r == null) return new Reaction();
            var ser = Flow.NewSerializer();
            return ser.Deserialize<Reaction>(ser.Serialize(r));
        }

        // 3.5.15 (S1): a new reaction's name, unique in the whole flow: its
        // place's number first, as before ("Reação 4" for a list's fourth),
        // the next one free when another reaction has it. Numbered only in its
        // own list, five boxes of one flow each had a "Reação 2", and the
        // Prévia and the Diagnóstico could not say which one they meant.
        internal static string NewReactionName(Flow f, string prefix, int start)
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (f != null)
                foreach (var x in f.AllReactions())
                {
                    string name = (x.Name ?? "").Trim();
                    if (name.Length > 0) taken.Add(name);
                }
            int n = Math.Max(1, start);
            while (taken.Contains(prefix + n)) n++;
            return prefix + n;
        }

        // What a reaction still lacks to be watched ("" when nothing).
        internal static string Missing(Reaction r)
        {
            if (!r.HasImage) return "falta a foto";
            if (r.Act == "clicks" && (r.Clicks == null || r.Clicks.Count == 0)) return "falta marcar onde clicar";
            if (r.Act == "macro" && string.IsNullOrEmpty(r.Macro)) return "falta escolher o macro";
            return "";
        }

        // The same, in the few words of the map.
        internal static string MissingShort(Reaction r)
        {
            if (!r.HasImage) return "falta a foto";
            if (r.Act == "clicks" && (r.Clicks == null || r.Clicks.Count == 0)) return "falta o clique";
            if (r.Act == "macro" && string.IsNullOrEmpty(r.Macro)) return "falta o macro";
            if (r.Then == "switch" && (r.Next == null || !r.Next.IsReady)) return "falta o destino";
            return "";
        }

        internal static string DoLabel(Reaction r)
        {
            if (r.Act == "none") return "sem clique";
            if (r.Act == "macro") return string.IsNullOrEmpty(r.Macro) ? "rodar ?" : "rodar " + Path.GetFileNameWithoutExtension(r.Macro);
            int n = r.Clicks == null ? 0 : r.Clicks.Count;
            return n == 1 ? "1 clique" : n + " cliques";
        }

        // ---- layout: the page takes exactly the room it has ------------------------

        protected override int Arrange()
        {
            int w = Inner, x0 = PadX, H = ClientSize.Height;
            if (_flows.Count == 0)
            {
                // No flow at all: the invitation takes the page.
                _grip.Visible = false;
                _welcome.Arrange(new Rectangle(x0, P(16), w, Math.Max(P(200), H - P(32))));
                ArrangeNotice(x0, P(16), w);
                if (_picker.Visible) { KeepPickerInside(); _picker.BringToFront(); }
                return Math.Max(H, _welcome.Bottom + P(16));
            }
            int y = P(14);
            y += ArrangeHeaderRow(x0, y, w) + P(8);
            if (_flow == null)
            {
                _grip.Visible = false;
                ArrangeNotice(x0, y, w);
                if (_picker.Visible) { KeepPickerInside(); _picker.BringToFront(); }
                return Math.Max(H, (_msgShown ? _msg.Bottom : y) + P(10));
            }
            bool open = _detailsOpen;
            _paneBottom = open && w < P(660);
            int gap = P(10), workspaceH = Math.Max(P(220), H - P(13) - y), paneW = PaneWidth(w);
            int mapH = _paneBottom ? Math.Max(P(MinMapRoom), workspaceH - P(260)) : workspaceH;
            _map.Bounds = new Rectangle(x0, y, open && !_paneBottom ? w - paneW - gap : w, mapH);
            _grip.Visible = open && !_paneBottom;
            if (_grip.Visible) { _grip.Bounds = new Rectangle(_map.Right, y, gap, workspaceH); _grip.PaneWidth = paneW; _grip.BringToFront(); }
            if (open)
            {
                _pane.Bounds = _paneBottom ? new Rectangle(x0, _map.Bottom + gap, w, P(250)) : new Rectangle(_map.Right + gap, y, paneW, workspaceH);
                ArrangePane();
            }
            ArrangeMapTools();
            ArrangeNotice(x0, y, w);
            if (_focusBox != null && _map.Width > 0) { _map.FocusOn(_focusBox, 0.8); _focusBox = null; }
            if (_picker.Visible) { KeepPickerInside(); _picker.BringToFront(); }
            return Math.Max(H, Math.Max(_map.Bottom, open ? _pane.Bottom : 0) + P(13));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { DropOptions(); _twins.Dispose(); _images.Clear(); _photos.Clear(); _tips.Dispose(); if (_moreMenu != null) _moreMenu.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
