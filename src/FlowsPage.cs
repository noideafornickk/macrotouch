using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // A map-centered workspace: a single foldable inspector sits beside or
    // below the forks, never over them. Layout and selection are presentation only;
    // explicit edits still reload the file before saving (another window
    // may have changed it). Extremely short screens can scroll the page.
    internal partial class FlowsPage : PageBase
    {
        private List<FlowEntry> _flows = new List<FlowEntry>();

        // The header: which flow, and a new one.
        // 3.5.15: one row: the flow's name is the selector (FlowTitle), "+" a
        // new flow beside it; on the right the history, Prévia, Ensaiar, Rodar
        // fluxo and ⋯ (the rest). The page's own title, the selector and the
        // flow's bar under them said the same name twice in three bands.
        private readonly FlowTitle _title = new FlowTitle();
        private readonly IconButton _new = new IconButton { Icon = Icons.Plus, Role = ButtonRole.Ghost, CaptionFont = Fonts.Control, AccessibleName = "Novo fluxo" };
        private readonly IconButton _flowMore = new IconButton { Icon = Icons.More, Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, AccessibleName = "Mais opções do fluxo" };
        private ContextMenuStrip _moreMenu;   // the last menu of a ⋯ (or a chip) shown: one at a time
        private readonly MacroPicker _picker = new MacroPicker();
        // "flows" | "main" | "macro" | 3.5: "switch" (a reaction's Depois:
        // passes to which macro) | "node" (the macro of a branch).
        private string _pickerFor = "";
        private string _pickFor = "";            // the reaction or node the list chooses for

        // The flow's name (what the title says), and its box while renaming.
        private string _flowName = "";
        private readonly TextField _txtName = new TextField { Placeholder = "Nome do fluxo", Visible = false, MaxLength = 60 };
        // 3.5.15: with no recording yet, "Gravar uma rodada" (a quiet button:
        // Rodar fluxo is the page's one filled action); with one, its chip.
        private readonly IconButton _record = new IconButton { Icon = Icons.Record, Caption = "Gravar uma rodada", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
        private readonly IconButton _rehearse = new IconButton { Icon = Icons.Eye, Caption = "Ensaiar", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, AccessibleName = "Ensaiar no jogo" };
        // Runs the prepared flow on an existing execution channel without
        // replacing the persistent choice in Controle.
        private readonly IconButton _run = new IconButton { Icon = Icons.Play, Caption = "Rodar fluxo", Role = ButtonRole.Accent, CaptionFont = Fonts.Control };
        // 3.5.8: how the last run ended, and the way to a refusal's reaction on the map.
        private readonly FlowResultBanner _result = new FlowResultBanner();
        private readonly IconButton _msgMap = new IconButton { Icon = Icons.Flow, Caption = "Mostrar no mapa", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, Visible = false };
        private string _refusedCulprit = "";
        private string _focusBox;   // 3.5.8: the box the map opens on (null: as it fits)
        private string _newNodeToReveal;
        private readonly ToolTip _tips = new ToolTip();
        // 3.5.15: one surface with its cards (they were cards in a darker card).
        private readonly Card _pane = new Card();
        private readonly TabStrip _paneTabs = new TabStrip();
        private readonly TextLabel _paneTitle = new TextLabel { Font = Fonts.Caption, Ellipsis = true };
        private readonly TextLabel _paneSubtitle = new TextLabel { Font = Fonts.Small, Secondary = true, Ellipsis = true };
        // 3.5.15: what the flow is, under its title ("Tela do PC · Roblox · 12 reações").
        private readonly TextLabel _titleSub = new TextLabel { Font = Fonts.Small, Muted = true, Ellipsis = true, Halo = true };
        private readonly TextLabel _keyAction = new TextLabel { Font = Fonts.Small, Secondary = true, Ellipsis = true, Halo = true, TextAlign = ContentAlignment.MiddleRight };
        // 3.5.15: the panel says once what is selected (the band over the map,
        // the panel's title and the card's own title said it three times): its
        // kind, its name, where it is; a reaction's order beside it.
        private readonly IconView _paneIcon = new IconView { Icon = Icons.Image };
        private readonly IconButton _orderUp = new IconButton { Icon = Icons.Up, Role = ButtonRole.Ghost, CaptionFont = Fonts.Control, AccessibleName = "Subir na ordem" };
        private readonly IconButton _orderDown = new IconButton { Icon = Icons.Down, Role = ButtonRole.Ghost, CaptionFont = Fonts.Control, AccessibleName = "Descer na ordem" };
        private readonly PaneGrip _grip = new PaneGrip();
        private readonly TextLabel _paneEmpty = new TextLabel { Text = "Selecione um macro ou uma reação no mapa para ver os detalhes.", Font = Fonts.Body, Secondary = true, Wrap = true };
        private readonly ScrollHost _runBody = new ScrollHost();
        private readonly TextLabel _runTarget = new TextLabel { Font = Fonts.Body, Wrap = true };
        private readonly TextLabel _runKey = new TextLabel { Font = Fonts.Small, Wrap = true, Secondary = true };
        private readonly TextLabel _runNote = new TextLabel { Font = Fonts.Small, Wrap = true, Secondary = true };
        private int _paneTab = 1;
        // The strip's index of a pane tab (and back: the map is its own inverse).
        internal static int TabOf(int paneTab) { return 1 - paneTab; }
        private bool _paneBottom;
        private ReactionEditor _editor;
        private string _editorId, _editorFlow;
        private Reaction _editorBefore;
        private readonly IconButton _paneRecord = new IconButton { Icon = Icons.Record, Caption = "Gravar uma rodada", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
        private readonly IconButton _paneOpen = new IconButton { Icon = Icons.Film, Caption = "Abrir a gravação", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
        // Repetir, while it is being changed (in place of the buttons of the bar's second line).
        private readonly TextLabel _loopCap = new TextLabel { Text = "Repetir", Font = Fonts.Small, Muted = true, Tag = "muted" };
        private readonly Segmented _loop = new Segmented { ItemPadding = 8, Stretch = true };
        private readonly Stepper _minutes = new Stepper { Minimum = 1, Maximum = 100000 };
        private readonly TextLabel _minUnit = new TextLabel { Text = "min", Font = Fonts.Small, Secondary = true };
        private readonly TextLabel _recoverCap = new TextLabel { Text = "Recuperar no máximo", Font = Fonts.Small, Secondary = true };
        private readonly Stepper _recoveries = new Stepper { Minimum = 1, Maximum = 5, Increment = 1, Suffix = " vezes" };
        // 3.5.20: the keyboard on the screen while a flow runs (Janela's "Ao
        // rodar ou ensaiar um fluxo", the same choice).
        private readonly KeysOverlayChoice _keysChoice = new KeysOverlayChoice
        {
            Title = "Mostrar teclado e mouse ao rodar fluxos",
            Note = "Vale também no ensaio."
        };

        // The chosen reaction, the invitation when there is none, the map.
        private readonly ReactionCard _card = new ReactionCard();
        private readonly NodeCard _nodeCard = new NodeCard();   // 3.5: a branch's macro, chosen on the map
        // A single inspector beside (never over) the map. Its controls survive
        // folding; long details scroll inside it, leaving room for the forks.
        // 3.5.15: folding sits on the panel's own heading (and, folded, on the
        // map's, to open it again); ⤢ on the map's heading widens the window.
        private readonly IconButton _detailsToggle = new IconButton { Icon = Icons.PanelRight, Role = ButtonRole.Ghost, CaptionFont = Fonts.Control };
        private readonly IconButton _stagePreview = new IconButton { Icon = Icons.Film, Role = ButtonRole.Ghost, AccessibleName = "Prévia desta etapa sem cliques" };
        private readonly IconButton _mapExpand = new IconButton { Icon = Icons.Expand, Role = ButtonRole.Ghost, CaptionFont = Fonts.Control };
        private readonly ScrollHost _detailBody = new ScrollHost();
        private bool _detailsOpen = true;
        // What the panel's heading says of the selection (also its tooltip).
        private string _detailName = "", _detailSummary = "";
        // 3.5.15: the map's way of drawing (Settings.FlowMapMode), on its heading.
        private readonly Segmented _mapMode = new Segmented { ItemPadding = 9 };
        private readonly IconButton _recButton = new IconButton { Icon = Icons.Film, Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
        // What the page says under its name: the flow shown (where it plays,
        // its reactions, its last rehearsal), or what a flow is when there is none.
        private const string PageSubtitle = "Combine macros com reações ao que aparece na tela do jogo.";
        private const string FirstSteps = "1. Escolha o macro que inicia a partida. Ele pode rodar uma vez ou repetir.\r\n\r\n" +
            "2. Adicione uma reação. Capture a barra de vida do chefe no jogo ou recorte a imagem de uma rodada gravada.\r\n\r\n" +
            "3. Escolha o que acontece depois. Por exemplo, mude para Colocar unidades. Nessa etapa, clique ao ver uma carta e volte ao início ao ver a vitória.\r\n\r\n" +
            "Use a prévia para explorar os caminhos sem enviar comandos ao jogo.";
        private bool _listFailed;
        private string[] _subParts;
        private readonly FlowMap _map = new FlowMap();
        private readonly TextLabel _msg = new TextLabel { Font = Fonts.Small, Wrap = true, TextAlign = ContentAlignment.TopLeft };

        // No flow at all yet.
        private readonly TextLabel _emptyHead = new TextLabel { Text = "Nenhum fluxo ainda", Font = Fonts.Heading };
        private readonly TextLabel _emptyBody;
        private readonly IconButton _emptyNew = new IconButton { Icon = Icons.Plus, Caption = "Escolher o macro inicial", Role = ButtonRole.Accent, CaptionFont = Fonts.Control };
        private readonly IconButton _emptyImport = new IconButton { Icon = Icons.Import, Caption = "Importar um .mtfluxo", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };

        private string _flowPath;        // the chosen flow's file
        private Flow _flow;              // as last read from it
        private RoundRecording _rec;     // its recording, when there is one
        private Macro _main;             // its main macro (null: none chosen, or gone)
        private string _selectPath;
        private string _selectReaction;
        private string _selectNode;      // 3.5: its card shown in place of the reaction's (null: none)
        private bool _selectMain;        // 3.5.2: the main's card shown (it has one)
        private bool MainShown { get { return _selectMain && _flow != null && !string.IsNullOrEmpty(_flow.Main); } }
        private const int MinMapRoom = 150;
        private bool _syncing, _renaming;
        private bool _msgGood;           // the message is good news (green), not a warning
        private bool _msgShown;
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
            : base(host, "fluxos", "Fluxos", PageSubtitle, false)
        {
            _emptyBody = new TextLabel
            {
                Text = FirstSteps, Font = Fonts.Body, Wrap = true, TextAlign = ContentAlignment.TopLeft, Halo = true
            };
            _loop.SetItems("Até parar", "Por tempo");
            _loop.FitWidth();
            // 3.5.15: Detalhes first (what a click on the map opens); _paneTab keeps
            // its meaning (0 Como rodar, 1 Detalhes): TabOf maps it to the strip.
            _paneTabs.Items.Add("Detalhes"); _paneTabs.Items.Add("Como rodar"); _paneTabs.SelectedIndex = TabOf(1);
            InitializeFlowTools();
            foreach (Control c in new Control[] { _paneIcon, _paneTitle, _paneSubtitle, _orderUp, _orderDown, _detailsToggle, _paneTabs, _detailBody, _runBody, _paneEmpty })
                _pane.Controls.Add(c);
            foreach (Control c in new Control[] { _runTarget, _runKey, _runNote, _loopCap, _loop, _minutes, _minUnit, _recoverCap, _recoveries, _keysChoice }) _runBody.Content.Controls.Add(c);
            _runBody.Content.Controls.Add(_paneRecord); _runBody.Content.Controls.Add(_paneOpen);
            _keysChoice.Switch.CheckedChanged += delegate
            {
                if (_syncing || Host.Settings.KeysOverlayPlay == _keysChoice.Switch.Checked) return;
                Host.Settings.KeysOverlayPlay = _keysChoice.Switch.Checked;
                string error;
                if (!Host.SaveSettings(out error)) Notice("Não consegui salvar a escolha do teclado: " + error + ". Ela vale até fechar o app.", false);
                Host.KeysOverlayChanged();
            };
            _keysChoice.Link.Click += delegate { Host.ShowKeyboardSettings(); };
            _paneRecord.Click += delegate { DoRecord(); };
            _paneOpen.Click += delegate { DoOpenRecording(null); };
            _paneTabs.SelectedIndexChanged += delegate
            {
                int selected = TabOf(_paneTabs.SelectedIndex);
                if (_paneTab != selected) ChangeWorkspaceLayout(delegate { _paneTab = selected; });
            };
            // 3.5.15: the recording, the map's way of drawing and ⤢ sit on the
            // map's own heading (they are about the map); the zoom is the map's.
            _mapMode.SetItems("Geral", "Completo");
            _mapMode.FitWidth();
            _mapMode.AccessibleName = "Desenho do mapa";
            foreach (Control c in new Control[] { _record, _recButton, _mapMode, _mapExpand, _stagePreview }) _map.Controls.Add(c);
            _stagePreview.Click += delegate { PreviewSelection(); };
            _tips.SetToolTip(_stagePreview, "Prévia desta etapa sem cliques · Ctrl+P no mapa");
            _map.HeadTitle = false;
            _detailBody.Content.Controls.Add(_card);
            _detailBody.Content.Controls.Add(_nodeCard);
            InitializeVisualReference();
            foreach (Control c in new Control[] { _title, _titleSub, _keyAction, _new, _flowMore, _rehearse, _run, _txtName, _pane, _grip, _map, _msg, _msgMap, _result, _emptyHead, _emptyBody, _emptyNew, _emptyImport, _picker })
                Content.Controls.Add(c);
            _nodeCard.Visible = false;
            _detailsToggle.Click += delegate { ToggleDetails(); };
            _mapExpand.Click += delegate { ToggleWide(); };
            _mapMode.SelectedIndexChanged += delegate { if (!_syncing) ChangeMapMode(); };
            _recButton.Click += delegate { OpenRecordingMenu(); };
            _flowMore.Click += delegate { OpenFlowMenu(); };
            _orderUp.Click += delegate { DoMoveReaction(-1); };
            _orderDown.Click += delegate { DoMoveReaction(1); };
            _grip.Dragged += delegate(int width) { ResizePane(width, false); };
            _grip.Released += delegate { ResizePane(_pane.Width, true); };
            _tips.SetToolTip(_new, "Novo fluxo");
            _tips.SetToolTip(_flowMore, "Listar etapas, configurar, renomear, criar, importar, exportar ou descartar o fluxo");
            _tips.SetToolTip(_rehearse, "Ensaiar no jogo · escolha primeiro se o MacroTouch pode enviar comandos.");
            _tips.SetToolTip(_title, "Trocar de fluxo");
            _tips.SetToolTip(_mapMode, "Geral: as caixas e o caminho, legíveis de longe. Completo: cada reação com a foto, o que faz e para onde vai.");
            _tips.SetToolTip(_orderUp, "Aumentar a prioridade dentro deste grupo");
            _tips.SetToolTip(_orderDown, "Diminuir a prioridade dentro deste grupo");
            _orderUp.AccessibleDescription = _orderDown.AccessibleDescription = "Dentro deste grupo, a primeira reação elegível tem prioridade.";
            _tips.SetToolTip(_grip, "Arraste para mudar a largura do painel");

            _title.Click += delegate { OpenFlowList(); };
            _new.Click += delegate { DoNew(); };
            _emptyNew.Click += delegate { if (_listFailed) Reload(_flowPath); else DoNew(); };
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
            _txtName.Accepted += delegate { EndRename(true); };
            _txtName.Cancelled += delegate { EndRename(false); };
            _txtName.LostFocus += delegate { if (_renaming) EndRename(true); };
            _record.Click += delegate { DoRecord(); };
            _rehearse.Click += delegate { DoRehearse(); };
            _run.Click += delegate { DoRunFlow(); };          // 3.5.8
            _msgMap.Click += delegate { ShowCulprit(); };
            _result.CloseClicked += delegate { CloseResult(); };
            _loop.SelectedIndexChanged += delegate { if (!_syncing) ChangeLoop(); };
            _minutes.ValueChanged += delegate { if (!_syncing) ChangeLoop(); };
            _recoveries.ValueChanged += delegate { if (!_syncing && _flow != null && _flow.ActiveGuardUsed) ChangeRecoveries(); };
            _map.RowClicked += delegate(string id) { ChooseReaction(id); };
            _map.RowSelected += delegate(string id) { ChooseReaction(id); };
            _map.BoxSelected += delegate(string id)
            {
                // An empty initial box has no inspector. Leave the cursor
                // there so Enter can open the macro picker.
                if (id.Length == 0 && (_flow == null || string.IsNullOrEmpty(_flow.Main))) return;
                if (id.Length > 0) ChooseNode(id); else ChooseMain();
                // If leaving a draft was refused, follow its selection again.
                _map.AnnounceSelection(true);
            };
            _map.MainClicked += delegate { ChooseMain(); };
            _map.AddClicked += delegate { OpenMapAdd(""); };
            _map.NodeClicked += delegate(string id) { ChooseNode(id); };
            _map.NodeAddClicked += OpenMapAdd;
            _map.NextStepClicked += delegate { DoAddNextStep(); };   // 3.5.5
            _nodeCard.SwapClicked += delegate { if (MainShown) OpenMainList(); else OpenNodeList(); };
            _nodeCard.WatchClicked += delegate { SetNodeMacro(_selectNode, true, ""); };
            _nodeCard.EditClicked += delegate { if (MainShown) DoEditMainSteps(); else DoEditNodeSteps(); };
            _nodeCard.RecordClicked += delegate { if (MainShown) DoRecordForBranch("main", ""); else DoRecordForBranch("node", _selectNode); };
            _nodeCard.AddClicked += delegate { DoAddReaction(MainShown ? "" : _selectNode); };
            _nodeCard.WaitChanged += ChangeWait;   // 3.5.3
            _nodeCard.OnceChanged += ChangeOnce;   // 3.5.5
            _nodeCard.GlobalToggled += ChangeGlobalHere;   // 3.5.9
            _nodeCard.RemoveClicked += delegate { DoRemoveBranch(); };
            _nodeCard.AddLiveClicked += delegate { DoNewReaction(); };   // 3.5.15: Nova reação › Capturar no jogo
            _nodeCard.PreviewClicked += PreviewSelection;
            _card.PreviewClicked += PreviewSelection;
            foreach (var card in new[] { _card })
            {
                var c = card;
                c.PickClicked += delegate { DoPick(); };
                c.LiveClicked += delegate { DoCaptureLive(false); };
                c.MoreClicked += delegate { DoCaptureLive(true); };
                c.AdvancedClicked += delegate { DoEditReaction(); };
                c.RemoveClicked += delegate { DoRemoveReaction(); };
                c.LineEndClicked += delegate { DoToLineEnd(); };   // 3.5.5
                c.ActChosen += delegate(string act) { ChangeAct(act); };
                c.ThenChosen += delegate(string then) { ChangeThen(then); };
                c.EditMacroClicked += delegate { DoEditActSteps(); };
                c.RecordMacroClicked += delegate { if (CurrentReaction != null) DoRecordForBranch("act", CurrentReaction.Id); };
                c.MinScoreChosen += ChangeMinScore;   // 3.5.15
            }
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
            _selectPath = null;
            _editOnEnter = false;
            if (reactionId != null) { _selectReaction = reactionId; _selectNode = null; _selectMain = false; }
            Reload(flowPath);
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
                // After the page is on screen: the editor is a window over it.
                if (IsHandleCreated) BeginInvoke((Action)delegate { if (Visible && CurrentReaction != null) DoEditReaction(); });
            }
        }

        public override void LeavePage()
        {
            if (_renaming) EndRename(true);
            _picker.Close();
            if (_moreMenu != null) _moreMenu.Close();
        }

        public override bool CanLeavePage() { return ResolveDraft(); }

        public void ShowPart(string flowPath, string nodeId, string reactionId)
        {
            if (!ResolveDraft()) return;
            Select(flowPath, reactionId);
            if (_flow == null) return;
            if (!string.IsNullOrEmpty(reactionId)) ChooseReaction(reactionId);
            else if (!string.IsNullOrEmpty(nodeId)) ChooseNode(nodeId);
            else ChooseMain();
            ChangeWorkspaceLayout(delegate { _detailsOpen = true; _paneTab = 1; _paneTabs.SelectedIndex = TabOf(1); });
        }

        // 3.5: anywhere in the tree (the main's, a global, a branch's).
        private Reaction CurrentReaction
        {
            get { return _flow == null || _selectReaction == null ? null : _flow.FindReaction(_selectReaction); }
        }

        private FlowNode CurrentNode { get { return _flow == null || _selectNode == null ? null : _flow.FindNode(_selectNode); } }

        // Its place in its own list, 0 the first (the name "Reação 1" of one with none).
        private int CurrentIndex { get { var r = CurrentReaction; return r == null ? -1 : _flow.NumberOf(r) - 1; } }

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
            if (_listFailed)
            {
                if (_flows.Count > 0) Tell(error + " Abra a lista novamente para tentar de novo.");
                else
                {
                    _emptyHead.Text = "Não consegui abrir seus fluxos";
                    _emptyBody.Text = error;
                    _emptyNew.Caption = "Tentar novamente";
                    ShowParts();
                    Relayout();
                }
                return false;
            }
            _emptyHead.Text = "Seu primeiro fluxo";
            _emptyBody.Text = FirstSteps;
            _emptyNew.Caption = "Escolher o macro inicial";
            _flows = rows;
            if (retry) RefreshFlowShortcut();
            return true;
        }

        private static bool Same(string a, string b)
        {
            return !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        // Shows `path` (read again from its file) with `reactionId` chosen.
        private void Select(string path, string reactionId)
        {
            if (!Same(path, _flowPath) && !ResolveDraft()) return;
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
            if (_flow != null && (_selectReaction == null || _flow.FindReaction(_selectReaction) == null))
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
            if (_flow != null && !string.IsNullOrEmpty(_flow.Main) && _selectNode == null && _selectReaction == null) _selectMain = true;
            if (_selectMain || _selectNode != null) _selectReaction = null;
            if (other) { _detailsOpen = true; _detailBody.Offset = 0; _map.Fit(); }
            // 3.5: a damaged file says what is wrong (never repaired, never run).
            if (damaged != null) Say(damaged + " O MacroTouch não roda nem conserta um fluxo assim.");
            Fill();
            // A missing macro must never silently route the flow key to Controle.
            Host.PrepareFlow(_flowPath);
            // Reloading the same flow can close its Limits row or change the
            // inspector height. Those changes must not move the focal point.
            if (!other && _flow != null) _map.RestoreViewport(viewport);
            // Relayout preserves the chosen view, but a newly created fork
            // must not remain outside it. Reveal its destination and source
            // without changing selection or zoom after the successful save.
            if (!other && _flow != null && _newNodeToReveal != null)
                _map.RevealNode(_newNodeToReveal);
            _newNodeToReveal = null;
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
                _subParts = has ? SubParts(_flow) : _flows.Count > 0 ? new[] { "Arquivo ilegível: dá para mandar para a Lixeira" } : null;
                _title.FlowName = _flowName;
                _tips.SetToolTip(_title, "Trocar de fluxo · " + _flowName);
                _loop.SelectedIndex = has && _flow.LoopMode == "time" ? 1 : 0;
                _minutes.Value = has ? Math.Max(1, Math.Min(100000, _flow.MaxMinutes)) : 60;
                _recoveries.Value = has ? Math.Max(1, Math.Min(5, _flow.MaxRecoveries)) : 2;
                _mapMode.SelectedIndex = Host.Settings.FlowMapMode == "completo" ? 1 : 0;
                if (_rec != null) _recButton.AccessibleName = "Gravação de " + MainForm.TakeClock(_rec.DurationMs) + DayText(_rec) + ": abrir ou gravar outra";
                FillMap();
            }
            finally { _syncing = false; }
            FillCard();
            ShowParts();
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

        // Where it plays, its reactions, its last rehearsal (what is checked
        // and what saw wrong is on the map).
        private string[] SubParts(Flow f)
        {
            var parts = new List<string>();
            if (_main != null) parts.Add(_main.IsDesktop && _main.AppName.Length > 0 ? "Tela do PC · " + _main.AppName : _main.TargetLabel);
            else parts.Add(string.IsNullOrEmpty(f.Main) ? "Rascunho · sem macro principal" : "o macro principal sumiu");
            int all = f.AllReactions().Count;   // 3.5: every one, in every branch
            parts.Add(all == 1 ? "1 reação" : all + " reações");
            parts.Add(string.IsNullOrEmpty(f.LastRehearsal) ? "sem ensaio" : "ensaio de " + f.LastRehearsal);
            return parts.ToArray();
        }

        // The parts at the end give way when the header has no room for all.
        private string FitSubtitle(int room)
        {
            if (_subParts == null) return Draw.MeasureText(PageSubtitle, Fonts.Info, 0f).Width <= room ? PageSubtitle : "Macros e reações ligados por caminhos";
            for (int n = _subParts.Length; n > 0; n--)
            {
                string s = string.Join(" · ", _subParts, 0, n);
                if (Draw.MeasureText(s, Fonts.Info, 0f).Width <= room) return s;
            }
            return "";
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
            _map.Overview = Host.Settings.FlowMapMode != "completo";   // 3.5.15
            if (_flow == null) return;
            var main = MainMacro();
            _map.MainMissing = main == null;
            _map.MainName = main != null ? (string.IsNullOrEmpty(main.Name) ? Path.GetFileNameWithoutExtension(_flow.Main) : main.Name)
                          : string.IsNullOrEmpty(_flow.Main) ? "Escolher o principal" : Path.GetFileNameWithoutExtension(_flow.Main) + " (sumiu)";
            _map.MainSub = main != null ? "macro principal · " + StepsWords(main) : "escolha o macro inicial";
            _map.MainLoop = MainLoopWords(_flow);
            _map.MainOnce = _flow.MainOnce;   // 3.5.8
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
            _map.AddText = total ? "Máximo de " + Flow.MaxAllReactions + " reações no fluxo" : full ? "Máximo de " + Flow.MaxReactions + " reações" : main == null ? "Escolha o principal primeiro"
                         : "Nova reação";
            _map.AddNote = !_map.AddEnabled ? "" : _rec != null ? "no jogo ou na gravação de " + MainForm.TakeClock(_rec.DurationMs) : "capturar no jogo ou gravar";
            _map.MainNextStep = _nextStep > 0 && _line.EndAfter == null && _line.EndNode == "" ? _nextStep : 0;
            if (_map.MainNextStep > 0)
            {
                _map.AddText = FlowMap.NextStepText(_nextStep);
            }
            else if (_map.AddEnabled && StepPasses("")) ExtraRow(_map, "", "Reação extra no principal");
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
            var mapped = new MapNode
            {
                Id = node.Id,
                Name = node.IsWatch ? "Espera a próxima reação" : empty ? "Escolher o macro" : Path.GetFileNameWithoutExtension(node.Macro) + (gone ? " (sumiu)" : ""),
                Sub = node.IsWatch ? (!Leaves(node, true) ? "Sem saída ativa nesta espera" : "nenhum macro roda aqui") : empty ? "falta escolher o macro" : gone ? "não está na Biblioteca"
                    : BoxSub(afterStep, m.Steps.Count),
                Loop = blocked ? "entrada inativa" : node.IsWatch ? "espera, nada roda" : node.Once ? "roda 1 vez e espera" : "repete até sair",
                Wait = node.IsWatch || node.ArriveMs <= 0 ? "" : WaitWords(node.ArriveMs),   // 3.5.3
                Missing = empty || gone,
                Watch = node.IsWatch,
                AddEnabled = !full && _main != null,
                AddText = total ? "Máximo de " + Flow.MaxAllReactions + " reações no fluxo" : full ? "Máximo de " + Flow.MaxReactions + " reações aqui" : _main == null ? "Escolha o principal primeiro"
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
            if (AfterStep(_flow, _line) == null) return _rec == null ? "capturar no jogo ou gravar" : "no jogo ou na gravação";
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

        // The main's line on the map: how it runs.
        internal static string MainLoopWords(Flow f)
        {
            if (f.MainOnce) return "roda 1 vez e espera";   // 3.5.5
            return f.LoopMode == "time" ? "repete por " + f.MaxMinutes + " min" : "repete até parar";
        }

        // The macro of a branch, read once per filling (null: none, or gone).
        private static string CommandCount(int count) { return count == 1 ? "1 comando" : count + " comandos"; }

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
                return "Não consegui confirmar o macro principal. Confira a Biblioteca e tente novamente.";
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
            if (r.HasImage)
            {
                var im = r.Images[0];
                // Its picture, by what it is (the same picture is decoded once).
                thumb = _images.Get(im.Png ?? "", delegate
                {
                    var px = Pixels.FromPngBase64(im.Png, ImageFind.MaxSide);
                    return px == null ? null : px.ToBitmap();
                });
                // 3.3.1: the whole screen it was cut from, the cut marked on it.
                if (im.RefW > 0 && im.RefH > 0)
                {
                    aspect = im.RefW / (float)im.RefH;
                    cut = new RectangleF(im.X / (float)im.RefW, im.Y / (float)im.RefH, im.W / (float)im.RefW, im.H / (float)im.RefH);
                }
                if (_rec != null && r.SourceRecording == _rec.Id && r.SourceMs >= 0 && _rec.Shots.Count > 0)
                {
                    var rec = _rec;
                    int shot = rec.ShotAt(r.SourceMs);
                    frame = _photos.Get(rec.Id + ":" + shot, delegate
                    {
                        try { return rec.LoadThumb(shot); } catch { return null; }
                    });
                    from = "foto de " + MainForm.TakeClock(r.SourceMs);
                }
                else from = string.IsNullOrEmpty(r.SourceRecording) ? "capturada no jogo" : "de uma gravação anterior";
            }
            return new MapRow
            {
                Id = r.Id,
                Number = number,
                Name = _flow.DisplayNameOf(r),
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

        // 3.5.1: what comes after, on the map's pill, in the card's own words
        // ("continua o Enel-Portal", "volta ao Enel-Portal ↩"), in the pill's
        // lower case. Worked out as PlaceOf does, without what the pill does
        // not say (no file looked at: this runs for every row of every fill).
        private string ThenPill(Reaction r, string nodeId)
        {
            var at = new ReactionPlace { Global = r.Everywhere };
            string main = MainNameNow();
            if (nodeId.Length == 0) at.Here = main;
            else HereOf(_flow.FindNode(nodeId), at);
            if (r.Then == "back")
            {
                string mainSaid = main.Length > 0 ? main : "principal";
                if (r.Everywhere) at.Backs.Add(new KeyValuePair<string, string>("", mainSaid));
                else if (nodeId.Length > 0)
                    foreach (var id in _flow.NodesBefore(nodeId))
                        at.Backs.Add(new KeyValuePair<string, string>(id, id.Length == 0 ? mainSaid : NodeName(_flow.FindNode(id))));
            }
            if (r.Next != null)
            {
                at.NextWatch = r.Next.IsWatch;
                at.NextName = r.Next.IsWatch || string.IsNullOrEmpty(r.Next.Macro) ? "" : Path.GetFileNameWithoutExtension(r.Next.Macro);
            }
            string now = r.Then == "back" ? "back:" + (r.BackTo ?? "") : r.Then == "switch" && at.NextWatch ? "watch" : r.Then;
            int ignored;
            foreach (var o in ReactionCard.ThenOptions(r, at, out ignored))
                if (o.Key == now) return o.Value.Length > 0 ? char.ToLowerInvariant(o.Value[0]) + o.Value.Substring(1) : o.Value;
            // Not among the card's (a file made by hand): as the map said it before.
            return r.Then == "back" ? "↩ " + BackName(r) : ThenLabel(r.Then);
        }

        private static string DayText(RoundRecording r)
        {
            DateTime t;
            return RoundRecording.TryParseTime(r.Started, out t) ? " · " + t.ToString("dd/MM") : "";
        }

        private static string StartedText(RoundRecording r)
        {
            DateTime t;
            return RoundRecording.TryParseTime(r.Started, out t) ? " · " + t.ToString("dd/MM HH:mm") : "";
        }

        private void FillCard()
        {
            if (_flow == null) return;
            try
            {
                if (MainShown) { FillMainCard(); return; }
                if (CurrentNode != null) { FillNodeCard(); return; }
                var r = CurrentReaction;
                if (r == null) return;
                Pixels photo = null;
                int ms = r.SourceMs;
                if (_rec != null && r.SourceRecording == _rec.Id && ms >= 0 && _rec.Shots.Count > 0)
                    try { photo = _rec.LoadPixels(_rec.ShotAt(ms)); } catch { photo = null; }
                var at = PlaceOf(r);
                _card.ActMacroSub = r.Act == "macro" ? StepsWords(LoadMacroFile(r.Macro)) : "";
                _card.Fill(r, at, photo, ms, _rec != null, _flow.LastRehearsal, false, false);
            }
            finally
            {
                // Changing a mode or a global toggle can wrap the explanation
                // without relayout of the whole page. Keep the scroll extent
                // synchronized for every refill, including refusal paths.
                ArrangeVisualReference(_detailBody.Width - P(10), MainShown || CurrentNode != null ? _nodeCard.Height : _card.Height);
            }
        }

        // ---- 3.5: the tree -----------------------------------------------------------

        // The main's name as the page says it ("" none chosen).
        private string MainNameNow()
        {
            var m = MainMacro();
            return m == null ? "" : string.IsNullOrEmpty(m.Name) ? Path.GetFileNameWithoutExtension(_flow.Main) : m.Name;
        }

        // A branch as the page names it: its macro's, or "Só olhar".
        internal static string NodeName(FlowNode n)
        {
            if (n == null) return "";
            if (n.IsWatch) return "Espera a próxima reação";
            return string.IsNullOrEmpty(n.Macro) ? "macro a escolher" : Path.GetFileNameWithoutExtension(n.Macro);
        }

        private static bool MacroHere(string file)
        {
            var p = FlowLibrary.MacroPath(file);
            return p != null && File.Exists(p);
        }

        // Its reactions, all levels.
        internal static int CountBranch(FlowNode n)
        {
            if (n == null) return 0;
            var f = new Flow();
            f.Reactions.AddRange(n.Reactions);
            return f.AllReactions().Count;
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

        // The way from the main to a branch: "Enel-Portal › Luta do boss".
        private string PathTo(string nodeId)
        {
            string main = MainNameNow();
            var way = _flow.NodesBefore(nodeId);
            way.Add(nodeId);
            // 3.5: a branch a global opens hangs from "Em todo o fluxo".
            string top = way.Find(id => id.Length > 0);
            var into = top == null ? null : _flow.ReactionInto(top);
            var names = new List<string> { into != null && into.Everywhere ? "Em todo o fluxo" : main.Length > 0 ? main : "Principal" };
            foreach (var id in way) if (id.Length > 0) names.Add(NodeName(_flow.FindNode(id)));
            return string.Join(" › ", names.ToArray());
        }

        // 3.5: the macro it lives under, as its words say it: a "Só olhar"
        // runs nothing; a branch whose macro is not chosen yet is "o macro daqui".
        private static void HereOf(FlowNode node, ReactionPlace at)
        {
            at.HereWatch = node != null && node.IsWatch;
            at.Here = node == null ? "" : node.IsWatch ? "Espera a próxima reação" : string.IsNullOrEmpty(node.Macro) ? "macro daqui" : NodeName(node);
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

        private string BackName(Reaction r)
        {
            string to = r.BackTo ?? "";
            if (to.Length > 0) return NodeName(_flow.FindNode(to));
            string main = MainNameNow();
            return main.Length > 0 ? main : "principal";
        }

        // 3.5.2: where a reaction is, in a few words: "2ª do Enel-Portal",
        // "1ª do Luta do boss (ramificação)", "1ª das que valem no fluxo todo".
        internal static string PlaceWords(ReactionPlace at)
        {
            string nth = at.Number + "ª";
            if (at.Global) return nth + " das que valem no fluxo todo";
            if (at.HereWatch) return nth + " da espera pela próxima reação" + (at.Path.Length > 0 ? " (ramificação)" : "");   // 3.5.4
            string here = at.Here.Length > 0 ? at.Here : "principal";
            return nth + " do " + here + (at.Path.Length > 0 ? " (ramificação)" : "");
        }

        private ReactionPlace PlaceOf(Reaction r)
        {
            string nodeId = _flow.NodeOf(r.Id) ?? "";
            string main = MainNameNow();
            var group = GroupOf(_flow, r);
            var at = new ReactionPlace { Global = r.Everywhere, Number = group.IndexOf(r) + 1, Count = group.Count };
            if (nodeId.Length == 0) at.Here = main;
            else
            {
                HereOf(_flow.FindNode(nodeId), at);
                at.Path = PathTo(nodeId);
            }
            string mainSaid = main.Length > 0 ? main : "principal";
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
            if (!r.Off && r.StallAfterMinutes >= 0)
                at.RecoveryProblem = r.StallAfterMinutes > 0 ? Flow.RecoveryBranchProblem(r)
                    : FlowScope.InRecovery(_flow, nodeId) ? Flow.RecoveryRule(r) : null;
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
                return f.Reactions.Count >= Flow.MaxReactions ? "Um fluxo tem no máximo " + Flow.MaxReactions + " reações no principal (contando as que valem no fluxo todo)." : null;
            var node = f.FindNode(nodeId);
            if (node == null) return "Essa ramificação não está mais no fluxo.";
            return node.Reactions.Count + globals >= Flow.MaxReactions
                ? "O " + NodeName(node) + " já tem " + Flow.MaxReactions + " reações, contando as que valem no fluxo todo: o máximo."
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
            if (f.AllNodes().Count >= Flow.MaxNodes) return "O fluxo já tem " + Flow.MaxNodes + " ramificações, o máximo: o próximo passo precisaria de mais uma.";
            string at = f.NodeOf(line.EndAfter.Id) ?? "";
            int level = (at.Length == 0 ? 0 : f.NodesBefore(at).Count) + 1;
            if (level > Flow.MaxDepth) return "A linha já chegou a " + Flow.MaxDepth + " níveis, o máximo de um fluxo.";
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
                return "O principal já olha " + Flow.MaxReactions + " reações de cada vez (contando as que valem no fluxo todo): o máximo.";
            int globals = f.Reactions.FindAll(x => x.Everywhere).Count;
            foreach (var n in f.AllNodes())
                if (n.Reactions.Count + globals + 1 > Flow.MaxReactions)
                    return "O " + NodeName(n) + " passaria a olhar mais de " + Flow.MaxReactions + " reações de cada vez, contando as que valem no fluxo todo.";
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
                string after = last.Then == "restart" ? "recomeça" : last.Then == "stop" ? "para" : "volta";
                return "A linha fecha no passo " + line.Steps.Count + " (" + f.DisplayNameOf(last) + "): depois dele o fluxo " + after +
                       ". Para pôr outro passo depois dele, mude o Depois dele para Espera a próxima reação.";
            }
            return (line.Steps.Count == 0 ? "No principal" : "Depois do passo " + line.Steps.Count) +
                   " há mais de uma reação, sem uma só que passe para outro macro: a linha não sabe qual vem depois.";
        }

        // 3.5.5: the line's next step, from the reaction `id`: a copy of it (it
        // stays) or itself, taken from where it is (`move`; never a step: the
        // line would lose the steps after it). Null when done; `put` is the step.
        internal static string PutAtLineEnd(Flow f, string id, bool move, out Reaction put)
        {
            put = null;
            var r = f.FindReaction(id);
            if (r == null) return "Essa reação não está mais no fluxo.";
            if (!FlowScope.Ready(r)) return "Ative e complete a reação antes de usá-la como passo.";
            if (move)
            {
                int step = f.Line(true).NumberOf(r);
                if (step > 0) return "Ela já é o passo " + step + " da linha.";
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
            if (!f.AddAtLineEnd(put)) return "A linha do fluxo não tem fim.";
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
                return "O principal passaria a olhar " + f.Reactions.Count + " reações de cada vez (contando as que valem no fluxo todo); o máximo é " + Flow.MaxReactions + ".";
            foreach (var n in f.AllNodes())
                if (n.Reactions.Count + globals > Flow.MaxReactions)
                    return "O " + NodeName(n) + " passaria a ter " + (n.Reactions.Count + globals) + " reações, contando as que valem no fluxo todo; o máximo é " + Flow.MaxReactions + ".";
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
            bool leaves = Leaves(node, true);
            string blocked = FlowScope.BlockedPath(_flow, node.Id);
            string say;
            if (blocked != null) say = blocked;
            else if (gone) say = "O " + name + " não está mais na Biblioteca: escolha outro em Trocar o macro. Enquanto isso, o fluxo não começa.";
            else say = (node.IsWatch && node.Reactions.Count == 0 && !leaves ? "Sem reação: se chegar aqui, fica parado."
                        : node.IsWatch ? "Nada roda aqui: o fluxo espera até uma reação tirá-lo daqui."
                        : node.Once ? "Roda uma vez e espera uma reação tirar o fluxo daqui." : "Repete até uma reação tirar o fluxo daqui.")
                     + (leaves ? "" : " Nenhuma reação " + (Leaves(node, false) ? "completa " : "") + "tira o fluxo daqui: ele fica " + (node.IsWatch ? "esperando" : "no " + name) + " até parar.");
            string scope = blocked == null ? FlowScope.Summary(_flow, node.Id, false) : "";
            if (scope.Length > 0) say += "\nReações nesta etapa · " + scope;
            string why = CannotAddTo(_flow, node.Id);
            bool canAdd = why == null && _main != null;
            _nodeCard.MacroName = node.IsWatch || empty ? "" : name;
            _nodeCard.MacroSub = StepsWords(m);
            _nodeCard.HasRecording = _rec != null;
            _nodeCard.Fill(PathTo(node.Id), kind, empty || gone, say, blocked != null || empty || gone || !leaves, node.IsWatch, !node.IsWatch && !empty && !gone,
                           canAdd, why == null ? "Escolha o principal primeiro"
                                 : TotalFull(_flow) ? "Máximo de " + Flow.MaxAllReactions + " reações no fluxo" : "Máximo de " + Flow.MaxReactions + " reações aqui",
                           node.ArriveMs, node.Once);
            _nodeCard.ShowGlobals(GlobalsHere(_flow, node.Id));   // 3.5.9
        }

        // 3.5.2: the main's card: what it is, and Trocar o macro, Editar
        // passos, Gravar um novo and a reaction of its own ("Só olhar" and
        // removing are a branch's, never the main's).
        private void FillMainCard()
        {
            var m = _main;
            string name = Path.GetFileNameWithoutExtension(_flow.Main);
            bool gone = m == null;
            string kind = gone ? "não está na Biblioteca"
                        : "macro principal · " + StepsWords(m) + (m.IsDesktop && m.AppName.Length > 0 ? " · " + m.AppName : "");
            string say = gone ? "O " + name + " não está mais na Biblioteca: escolha outro em Trocar o macro, ou grave um novo. Enquanto isso, o fluxo não começa."
                              : (_flow.MainOnce ? "O fluxo começa por ele. Roda uma vez e espera." : "O fluxo começa por ele. Repete até mudar de etapa ou parar.");
            if (!gone)
            {
                string scope = FlowScope.Summary(_flow, "", false);
                say += scope.Length == 0 ? "\nUse Nova reação para definir o que procurar na tela e o que fazer."
                    : "\nReações nesta etapa · " + scope + "\nAs reações podem agir enquanto o macro roda.";
            }
            string why = CannotAddTo(_flow, "");
            _nodeCard.MacroName = name;
            _nodeCard.MacroSub = StepsWords(m);
            _nodeCard.HasRecording = _rec != null;
            _nodeCard.FillMain(name, kind, gone, say, gone, !gone, why == null,
                               why == null ? "" : TotalFull(_flow) ? "Máximo de " + Flow.MaxAllReactions + " reações no fluxo" : "Máximo de " + Flow.MaxReactions + " reações no principal",
                               _flow.MainArriveMs, _flow.MainOnce);
            _nodeCard.ShowGlobals(GlobalsHere(_flow, ""));   // 3.5.9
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
            bool reactions = has && _flow.Reactions.Count > 0;
            bool nodeShown = has && (CurrentNode != null || MainShown);
            bool details = has && (nodeShown || CurrentReaction != null);
            foreach (Control c in new Control[] { _emptyHead, _emptyBody, _emptyNew, _emptyImport }) c.Visible = !any;
            _emptyImport.Visible = !any && !_listFailed;
            // 3.5.15: the flow's own title takes the page's place (which shows
            // only with no flow at all, over its invitation).
            Header.Visible = !any;
            Header.Title = Title;
            _title.Visible = any && !_renaming;
            _titleSub.Visible = any;
            _keyAction.Visible = has;
            _new.Visible = _flowMore.Visible = any;
            _txtName.Visible = has && _renaming;
            _rehearse.Visible = _run.Visible = has;
            UpdateFlowToolState();
            bool running = has && Host.FlowIsRunning(_flowPath);
            _run.Hint = has ? Host.FlowPlayKeyText : "";
            _run.Caption = running ? "Parar fluxo" : "Rodar fluxo";
            _run.AccessibleName = _run.Caption;
            _run.Icon = running ? Icons.Stop : Icons.Play;
            var result = has ? Host.FlowResultFor(_flowPath) : null;
            _result.Result = result; _result.Visible = result != null;
            bool mainOk = has && _main != null;
            _run.Enabled = mainOk || running;
            _rehearse.Enabled = mainOk && reactions && !running;
            _record.Enabled = _paneRecord.Enabled = mainOk && !running;
            _recButton.Enabled = has && !running;
            _paneOpen.Enabled = has && _rec != null;
            _map.Visible = has;
            _record.Visible = has && _rec == null;
            _recButton.Visible = has && _rec != null;
            _mapMode.Visible = _mapExpand.Visible = has;
            bool paneOpen = has && _detailsOpen;
            bool editorOpen = paneOpen && _paneTab == 1;
            if (_editor != null && !editorOpen) _editor.ClosePickers();
            _pane.Visible = paneOpen;
            // Visible is effective (false while the parent page is opening).
            // Derive child state from intent, never from a hidden ancestor.
            _runBody.Visible = paneOpen && _paneTab == 0;
            _detailBody.Visible = paneOpen && _paneTab == 1 && details && _editor == null;
            if (_editor != null) _editor.Visible = editorOpen;
            _paneTabs.Visible = paneOpen;
            _paneEmpty.Visible = paneOpen && _paneTab == 1 && !details && _editor == null;
            _paneEmpty.Text = has && string.IsNullOrEmpty(_flow.Main)
                ? "Rascunho · Clique no início do mapa para escolher ou gravar o macro inicial."
                : "Selecione um macro ou uma reação no mapa para ver os detalhes.";
            // Folded, the way back is on the map's heading (the panel is gone).
            _detailsToggle.Visible = has;
            Control home = _detailsOpen ? (Control)_pane : _map;
            if (_detailsToggle.Parent != home) home.Controls.Add(_detailsToggle);
            _card.Visible = details && !nodeShown;
            _nodeCard.Visible = nodeShown;
            _loopCap.Visible = _loop.Visible = has;
            _minutes.Visible = _minUnit.Visible = has && _flow.LoopMode == "time";
            _recoverCap.Visible = _recoveries.Visible = has && _flow.ActiveGuardUsed;
            _paneRecord.Caption = _rec == null ? "Gravar uma rodada" : "Gravar outra rodada";
            _paneOpen.Visible = has && _rec != null;
            _runTarget.Text = has ? Host.FlowWindowText(_flowPath) : "";
            string key = Host.FlowPlayKeyText;
            _runKey.Text = KeyAction(key);
            _runNote.Text = "Rodar o fluxo não troca o macro do Controle. Na Tela do PC, só uma execução usa o mouse por vez.";
            _keysChoice.Visible = has;
            _keysChoice.Switch.Checked = Host.Settings.KeysOverlayPlay;   // its handler: no change, no save
            FillPaneHeader();
            if (_picker.Visible) _picker.BringToFront();
            _msg.Visible = _msgShown;
            _msgMap.Visible = _msgShown && !_msgGood && _refusedCulprit.Length > 0 && has;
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

        // Selecting an item is navigation to its own settings, not to the
        // flow-wide execution options. Only change the tab: the user's folded
        // or expanded-map state stays intact. Call after ResolveDraft succeeds.
        private void ShowSelectedItemDetails()
        {
            ChangeWorkspaceLayout(delegate { _paneTab = 1; _paneTabs.SelectedIndex = TabOf(1); });
            _map.AnnounceSelection(true);
        }

        private void ToggleDetails()
        {
            // The keyboard in the panel stays on the toggle; 3.5.15: the layout
            // moves the toggle (the panel's heading, the map's), which drops it.
            bool inside = _pane.ContainsFocus || _detailsToggle.Focused;
            if (inside) _detailsToggle.Focus();
            ChangeWorkspaceLayout(delegate { _detailsOpen = !_detailsOpen; });
            if (inside && !_detailsToggle.Focused && _detailsToggle.CanFocus) _detailsToggle.Focus();
        }

        // 3.5.15: ⤢ on the map's heading: the window takes the whole work area
        // (the choice is kept), or goes back. 3.5.16: the same as □ on the
        // title bar, for every page but Controle.
        private void ToggleWide()
        {
            if (_flow == null && !Host.FlowsWide) return;
            SetWide(!Host.FlowsWide);
        }

        // ⤢ here or □ on the bar: the map keeps its view through the change.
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

        // 3.5.15: Geral (the overview) or Completo (every reaction's card), kept.
        private void ChangeMapMode()
        {
            string mode = _mapMode.SelectedIndex == 1 ? "completo" : "geral";
            if (Host.Settings.FlowMapMode == mode) return;
            Host.Settings.FlowMapMode = mode;
            string error;
            if (!Host.SaveSettings(out error)) Notice("O modo do mapa vale até fechar o aplicativo. " + error, false);
            _map.Overview = mode != "completo";
            _map.Fit();
            Relayout();
            _map.Invalidate();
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

        // What the panel's heading says of the selection: its kind (an icon),
        // its name and where it is; a reaction's order beside it.
        private void FillPaneHeader()
        {
            if (_flow == null) return;
            var node = CurrentNode;
            var r = CurrentReaction;
            string icon;
            bool order = false;
            if (_paneTab == 0) { _detailName = _flowName; _detailSummary = "Como rodar o fluxo inteiro"; icon = Icons.Sliders; }
            else if (MainShown) { _detailName = MainNameNow().Length > 0 ? MainNameNow() : "Macro principal"; _detailSummary = MainKind(); icon = Icons.Play; }
            else if (node != null) { _detailName = PathTo(node.Id); _detailSummary = NodeKind(node); icon = node.IsWatch ? Icons.Eye : Icons.Flow; }   // where it is: "Enel-Portal › Luta do boss"
            else if (r != null) { _detailName = _flow.DisplayNameOf(r); _detailSummary = ReactionWhere(r); icon = Icons.Image; order = true; }
            else { _detailName = "Detalhes"; _detailSummary = "Selecione uma caixa ou uma reação no mapa"; icon = Icons.Info; }
            if (_editor != null && _paneTab == 1) _detailSummary = "Avançado · rascunho até aplicar";
            _paneTitle.Text = _detailName;
            _paneSubtitle.Text = _detailSummary;
            _tips.SetToolTip(_paneTitle, _detailName);
            _tips.SetToolTip(_paneSubtitle, _detailSummary);
            _paneIcon.Icon = icon;
            _paneIcon.Color = Host.Theme.Accent;
            _orderUp.Visible = _orderDown.Visible = order && _detailsOpen;
            if (order)
            {
                var at = PlaceOf(r);
                _orderUp.Enabled = at.Number > 1;
                _orderDown.Enabled = at.Number < at.Count;
                _orderUp.AccessibleName = "Subir " + _detailName + " na ordem";
                _orderDown.AccessibleName = "Descer " + _detailName + " na ordem";
            }
            _detailsToggle.Caption = _detailsOpen ? "" : "Detalhes";
            _detailsToggle.Role = _detailsOpen ? ButtonRole.Ghost : ButtonRole.Neutral;
            _detailsToggle.AccessibleName = (_detailsOpen ? "Recolher os detalhes" : "Mostrar os detalhes") + " de " + _detailName;
            _tips.SetToolTip(_detailsToggle, _detailsOpen ? "Recolher o painel (o mapa fica com a largura toda)" : "Mostrar o painel de detalhes");
            bool wide = Host.FlowsWide;
            _mapExpand.Icon = wide ? Icons.Shrink : Icons.Expand;
            _mapExpand.AccessibleName = wide ? "Voltar a janela ao tamanho normal" : "Ampliar a janela para a tela toda";
            _tips.SetToolTip(_mapExpand, wide ? "Voltar ao tamanho normal" : "Ampliar: a janela usa a tela toda (como o □ da barra; o Controle fica no tamanho dele)");
            _tips.SetToolTip(_paneTitle, _detailName);
            _tips.SetToolTip(_paneSubtitle, _detailSummary);
        }

        private string MainKind()
        {
            var m = _main;
            if (m == null) return string.IsNullOrEmpty(_flow.Main) ? "falta escolher o macro principal" : "o macro principal não está na Biblioteca";
            return "Início · " + StepsWords(m);
        }

        private string NodeKind(FlowNode node)
        {
            var into = _flow.ReactionInto(node.Id);
            string way = into == null ? "" : " · após " + _flow.DisplayNameOf(into);
            if (node.IsWatch) return "Espera" + way + " · sem macro";
            var m = NodeMacro(node, null);
            if (string.IsNullOrEmpty(node.Macro)) return "Escolha um macro" + way;
            if (m == null) return "Macro ausente na Biblioteca" + way;
            return "Etapa" + way + " · " + StepsWords(m);
        }

        private string ReactionWhere(Reaction r)
        {
            var at = PlaceOf(r);
            string origin = at.Global ? "No fluxo todo" : at.HereWatch ? "Na espera" : "Em " + (at.Here.Length > 0 ? at.Here : "Início");
            string order = at.Count > 1 ? "prioridade " + at.Number + " de " + at.Count
                : at.Global ? "única reação geral" : "única reação local";
            if (r.Off || r.StallAfterMinutes < 0) return "Desligada · " + origin;
            return (at.Step > 0 ? "Etapa " + at.Step + " · " : "") + origin + " · " + order;
        }

        // 3.5.15: ⋯ beside Rodar fluxo: what is done with the flow itself.
        private void OpenFlowMenu()
        {
            if (_moreMenu != null) _moreMenu.Dispose();
            var t = Host.Theme;
            var menu = _moreMenu = AppMenu.Create(t);
            AppMenu.Add(menu, "Listar etapas  ·  Ctrl+L", Icons.Flow, OpenStageList, _flow != null).Name = "stages";
            if (_flow != null) AppMenu.Add(menu, "Prévia desta etapa  ·  Ctrl+P", Icons.Film, PreviewSelection, _preview.Enabled).Name = "previewstep";
            AppMenu.Add(menu, "Configurar fluxo", Icons.Sliders, delegate
            {
                ChangeWorkspaceLayout(delegate { _detailsOpen = true; _paneTab = 0; _paneTabs.SelectedIndex = TabOf(0); });
            }, _flow != null).Name = "configure";
            AppMenu.Add(menu, "Renomear", Icons.Pencil, delegate { BeginRename(); }, _flow != null).Name = "rename";
            AppMenu.Add(menu, "Novo fluxo", Icons.Plus, delegate { DoNew(); }).Name = "new";
            AppMenu.Add(menu, "Importar um .mtfluxo…", Icons.Import, delegate { DoImport(); }).Name = "import";
            AppMenu.Add(menu, "Exportar…", Icons.Export, delegate { if (ResolveDraft()) DoExport(); }, _flow != null).Name = "export";
            // The way back from ⤢ also when the map (and its heading) is not there: an unreadable flow.
            if (Host.FlowsWide) AppMenu.Add(menu, "Voltar ao tamanho normal", Icons.Shrink, delegate { ToggleWide(); }).Name = "narrow";
            AppMenu.Separator(menu);
            bool draft = _flow != null && string.IsNullOrEmpty(_flow.Main);
            if (draft) AppMenu.Add(menu, "Continuar configuração", Icons.Play, delegate { if (ResolveDraft()) OpenMainList(); }).Name = "resume";
            AppMenu.Add(menu, draft ? "Descartar rascunho na Lixeira…" : "Mandar para a Lixeira…", Icons.Trash, delegate { if (ResolveDraft()) DoTrash(); }, _flowPath != null, true).Name = "trash";
            AppMenu.Show(menu, _flowMore, new Point(_flowMore.Width - menu.PreferredSize.Width, _flowMore.Height + P(4)), t);
        }

        // Native menu semantics expose individual focusable alternatives even
        // when the painted map is zoomed out. Keep its branch ordering.
        private void OpenStageList()
        {
            if (_flow == null || !ResolveDraft()) return;
            if (_moreMenu != null) _moreMenu.Dispose();
            var menu = _moreMenu = AppMenu.Create(Host.Theme);
            menu.AccessibleName = "Etapas de " + _flowName;
            AddStage(menu, "Início · " + _map.MainName, Icons.Play, "", false, MainShown);
            foreach (var row in _map.Rows)
            {
                string origin = row.Global ? "No fluxo todo" : row.Node == "" ? "No início" : NodeName(_flow.FindNode(row.Node));
                AddStage(menu, origin + " › " + FlowMap.RowLabel(row), Icons.Image, row.Id, true, _selectReaction == row.Id);
                if (row.Next != null)
                    AddStage(menu, "    ↳ " + row.Next.Name + " · " + row.Next.Loop, row.Next.Watch ? Icons.Eye : Icons.Play,
                        row.Next.Id, false, _selectNode == row.Next.Id);
            }
            AppMenu.Show(menu, _map, new Point(P(8), P(30)), Host.Theme);
        }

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
            item.AccessibleName = label;
            item.ToolTipText = label;
        }

        // 3.5.15: the recording's chip on the map's heading: open it, or record another.
        private void OpenRecordingMenu()
        {
            if (_rec == null) { DoRecord(); return; }
            if (_moreMenu != null) _moreMenu.Dispose();
            var t = Host.Theme;
            var menu = _moreMenu = AppMenu.Create(t);
            bool running = _flow != null && Host.FlowIsRunning(_flowPath);
            AppMenu.Add(menu, "Abrir a gravação", Icons.Film, delegate { DoOpenRecording(null); }).Name = "open";
            AppMenu.Add(menu, "Gravar outra rodada", Icons.Record, delegate { DoRecord(); }, _main != null && !running).Name = "record";
            AppMenu.Show(menu, _recButton, new Point(0, _recButton.Height + P(4)), t);
        }

        // For the tests: the last ⋯ (or chip) menu shown.
        internal ContextMenuStrip MenuShown { get { return _moreMenu; } }

        private void Say(string text)
        {
            _msgGood = false;
            _refusedCulprit = "";   // 3.5.8: a new message is about something else
            _msgMap.Visible = false;
            _msg.Text = text ?? "";
            _msgShown = !string.IsNullOrEmpty(text);
            _msg.Visible = _msgShown;
        }

        private void Tell(string text) { Say(text); Relayout(); }

        // 3.5.8: Rodar fluxo was refused after the page closed (the app's start
        // said no): said here, with the reaction it is about to be shown on the map.
        public void Refused(string text, string culprit)
        {
            Say(text);
            _refusedCulprit = culprit ?? "";
            ShowParts();
            Relayout();
        }

        // For the tests.
        internal string MessageText { get { return _msgShown ? _msg.Text : ""; } }
        internal bool CulpritShown { get { return _msgMap.Visible; } }
        internal FlowResultBanner ResultBanner { get { return _result; } }
        internal IconButton RunButton { get { return _run; } }
        internal bool CanPutInSlot { get { return _flow != null && _main != null; } }
        internal FlowMap MapControl { get { return _map; } }

        private void DoRunFlow()
        {
            if (_flow == null) return;
            if (Host.FlowIsRunning(_flowPath)) { Host.StopFlow(); ShowParts(); Relayout(); return; }
            if (!ResolveDraft()) return;
            string why;
            if (!Host.RunFlow(_flowPath, out why) && why != null) Tell(why);
        }

        private void ShowCulprit()
        {
            string id = _refusedCulprit;
            if (string.IsNullOrEmpty(id) || _flow == null || _flow.FindReaction(id) == null) return;
            ChooseReaction(id);
            if (!_detailsOpen) ToggleDetails();
            _map.FocusOnReaction(id, 0.8);
        }

        private void CloseResult()
        {
            if (_flowPath != null) Host.DismissFlowResult(_flowPath);
            ShowParts();
            FillMap();
            Relayout();
        }

        // For the app (the recording's window opened from here): said on the
        // page, where the Controle's status line is out of sight.
        public void Notice(string text, bool good)
        {
            Say(text);
            _msgGood = good;
            Relayout();
        }

        // While a recording asked here waits for BlueStacks: said, and nothing
        // on the page acts until it starts or is refused (3.3.1). Null: done
        // (the words go, unless something else was said over them).
        private string _waiting;
        public void Waiting(string text)
        {
            if (text != null)
            {
                _waiting = text;
                Notice(text, true);
                Enabled = false;
                return;
            }
            if (_waiting == null) return;
            bool ours = _msg.Text == _waiting;
            _waiting = null;
            Enabled = true;
            if (ours) Tell(null);
        }

        internal bool WaitingNow { get { return _waiting != null; } }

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
            _picker.ManageLabel = "Importar um .mtfluxo...";
            _picker.ManageIcon = Icons.Folder;
            _picker.ReturnFocus = _title;
            _picker.Open(entries, null, _flowPath, null, "Seus fluxos", new Point(_title.Left + _title.NamePillWidth, _title.Top + _title.NameHeight + P(4)), true, false);
            // Under the title, from its left (a short name put the list at the page's edge).
            _picker.Left = Math.Max(PadX, Math.Min(_title.Left, Content.Width - PadX - _picker.Width));
            KeepPickerInside();
        }

        private string FlowListSub(LibraryEntry e)
        {
            if (e.Broken) return "arquivo ilegível";
            string rec = " · sem gravação";
            try
            {
                var f = EntryOf(e.Path);
                var r = f == null ? null : RoundRecordings.Open(f.Recording);
                if (r != null) rec = " · gravação de " + MainForm.TakeClock(r.DurationMs);
                if (f != null && string.IsNullOrEmpty(f.Main)) rec += " · rascunho sem macro principal";
            }
            catch { rec = " · gravação indisponível"; }
            return (e.Reactions == 1 ? "1 reação" : e.Reactions + " reações") + rec;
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
            _picker.NewLabel = "Gravar um macro novo";
            _picker.NewIcon = Icons.Record;
            _picker.ActionsOnTop = true;
            _picker.EntryUnavailable = delegate(LibraryEntry e)
            {
                return e.IsDesktop && e.CoordinateMode != "client" ? "Grave na janela do jogo" : null;
            };
            _picker.ReturnFocus = creating ? (_flows.Count == 0 ? _emptyNew : _new) : MainShown ? (Control)_nodeCard : _map;
            var main = creating ? null : FlowLibrary.MacroPath(_flow.Main);
            Point anchor = creating && _flows.Count == 0 ? new Point(Content.Width - PadX, Header.Bottom) : MapTopRight();
            _picker.Open(all, "recording", main, null, creating ? "Escolha o macro inicial" : "Macro principal", anchor, true, false);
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

        // Where the lists over the map open: below its heading, on the right.
        private Point MapTopRight() { return new Point(_map.Right - P(8), _map.Top + P(32)); }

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
            { Tell("Escolha um macro com comandos disponível na Biblioteca."); return; }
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
                        Context = "Fluxos" + (!string.IsNullOrEmpty(_flow.Name) ? " · " + _flow.Name : ""),
                        Title = "Trocar o macro principal?",
                        ObjectName = Path.GetFileNameWithoutExtension(e.Path),
                        ObjectIcon = Icons.Swap,
                        Message = "Com ele como principal, " + clash + " Enquanto isso, o fluxo não começa.",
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
            _picker.NewLabel = "Gravar um macro novo";
            _picker.NewIcon = Icons.Record;
            _picker.AutoLabel = "Esperar a próxima reação (nenhum macro)";
            _picker.AutoIcon = Icons.Eye;
            _picker.ActionsOnTop = true;   // the plan: "no alto"
            _picker.ReturnFocus = returnTo;
            _picker.EntryUnavailable = delegate(LibraryEntry e) { return WrongTarget(e, main); };
            _picker.Open(all, main != null && main.IsDesktop ? "desktop" : "emulator", current, null, headline, MapTopRight(), true, forWhat != "after");
            KeepPickerInside();
        }

        // "Trocar o macro", on a branch's card.
        private void OpenNodeList()
        {
            var node = CurrentNode;
            if (node == null) return;
            OpenBranchList("node", node.Id, node.IsWatch ? null : FlowLibrary.MacroPath(node.Macro), _nodeCard, "Macro desta ramificação");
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
                FlowLibrary.SaveOver(f, _flowPath);
                _flow = f;
                RecordFlowEdit(historyBefore, f);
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
                _minutes.Visible = _minUnit.Visible = time;
                _map.MainLoop = MainLoopWords(_flow);
                _map.Invalidate();
                Relayout();
            }
            else if (_flow != null)
            {
                _syncing = true;
                try
                {
                    _loop.SelectedIndex = _flow.LoopMode == "time" ? 1 : 0;
                    _minutes.Value = Math.Max(1, Math.Min(_minutes.Maximum, _flow.MaxMinutes));
                    _minutes.Visible = _minUnit.Visible = _loop.SelectedIndex == 1;
                }
                finally { _syncing = false; }
                Relayout();
            }
        }

        private void ChangeRecoveries()
        {
            int wanted = _recoveries.Value;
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

        // 3.5.15: Precisão, from its menu on the card (the Avançado has the stepper).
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
                _picker.NewLabel = "Gravar um macro novo";
                _picker.NewIcon = Icons.Record;
                _picker.ActionsOnTop = true;
                _picker.ReturnFocus = _card.ActControl;
                _picker.EntryUnavailable = delegate(LibraryEntry e) { return WrongTarget(e, main); };
                _picker.Open(all, main != null && main.IsDesktop ? "desktop" : "emulator", FlowLibrary.MacroPath(r.Macro), null,
                             "Macro que a reação roda", MapTopRight(), true, false);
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
                               _card.ThenControl, "Passa para qual macro");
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

        // "O Luta do boss e as 2 reações dele saem deste fluxo": asked before a
        // branch leaves the flow. True: go on.
        private bool AskDropBranch(Reaction r)
        {
            var node = r.Next;
            int n = CountBranch(node);
            string mine = node.IsWatch || string.IsNullOrEmpty(node.Macro) ? "dela" : "dele";
            string what = node.IsWatch ? "A espera pela próxima reação" : string.IsNullOrEmpty(node.Macro) ? "A ramificação sem macro" : "O " + NodeName(node);
            string message = what + (n == 0 ? " sai deste fluxo." : " e " + (n == 1 ? "a reação " + mine : "as " + n + " reações " + mine) + " saem deste fluxo.")
                           + (node.IsWatch || string.IsNullOrEmpty(node.Macro) ? "" : " O macro continua na Biblioteca.") + " **Não tem volta.**";
            return Host.Ask(new ChoiceSpec
            {
                Context = "Fluxos" + (_flow != null && !string.IsNullOrEmpty(_flow.Name) ? " · " + _flow.Name : ""),
                Title = "Tirar a ramificação?",
                ObjectName = PathTo(node.Id),
                ObjectIcon = Icons.Flow,
                Message = message,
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
            if (main == null && part != "main") { Tell("Escolha o macro principal antes: ele diz em que jogo gravar."); return; }
            var target = new FlowRecordTarget
            {
                FlowPath = _flowPath,
                FlowName = _flowName,
                Part = part,
                Desktop = main != null && main.IsDesktop,
                KindFromSlot = main == null,   // a flow without a main: the Controle's kind
                Pending = pending
            };
            if (part == "main") target.What = "principal";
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
                string branch = ClashOf(n.Macro, main, NodeName(n) + " (ramificação)");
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

        // "Remover a ramificação", on its card: the reaction that passed to it
        // continues instead (asked first).
        private void DoRemoveBranch()
        {
            var node = CurrentNode;
            if (node == null) return;
            var into = _flow.ReactionInto(node.Id);
            if (into == null || !AskDropBranch(into)) return;
            var id = into.Id;
            if (Change(delegate(Flow f)
            {
                var x = f.FindReaction(id);
                if (x == null) return;
                x.Then = "continue";
                x.BackTo = "";
                x.Next = null;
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

        private void CreateNewFlow(string initialFile)
        {
            if (initialFile == null && Host.Ask(new ChoiceSpec
            {
                Context = "Novo fluxo",
                Title = "Criar um rascunho e gravar?",
                Message = "O rascunho ficará em Fluxos mesmo se você cancelar a gravação. Você pode escolher o macro inicial depois ou enviar o rascunho para a Lixeira.",
                Buttons = new[] { "Cancelar", "Criar e gravar" },
                Roles = new[] { ButtonRole.Neutral, ButtonRole.Accent }
            }) != 1) return;
            try
            {
                var path = FlowLibrary.Save(new Flow { Main = initialFile ?? "" }, "Meu fluxo");
                if (!ReadFlowList()) return;
                _paneTab = 1;
                _paneTabs.SelectedIndex = TabOf(1);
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
                    Message = "Ele sai da lista de fluxos e vai para a pasta **Fluxos\\Lixeira**: para trazer de volta, é só tirá-lo de lá. Os macros que ele usa continuam na Biblioteca.",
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

        private void DoRehearse()
        {
            if (!ResolveDraft()) return;
            if (_flow == null) return;
            string why;
            if (!Host.Rehearse(_flowPath, out why) && why != null) Tell(why);
        }

        private void DoRecord(string target = null, string expectedAfter = null)
        {
            if (!ResolveDraft()) return;
            if (_flow == null) return;
            string why;
            if (!Host.RecordRound(_flowPath, out why, target, expectedAfter) && why != null) Tell(why);
        }

        private void AddFromRecording(string nodeId, string expectedAfter)
        {
            string target = (expectedAfter != null ? RecordingViewer.StepTarget : "") + (nodeId ?? "");
            if (_rec == null) DoRecord(target, expectedAfter);
            else Host.OpenRecording(_flowPath, null, target, -1, expectedAfter);
        }

        private void DoOpenRecording(string reactionId)
        {
            if (!ResolveDraft()) return;
            if (_flow == null) return;
            // 3.5.5: a new one goes to the line's end, when it has one.
            if (reactionId == null) Host.OpenRecording(_flowPath, null, RecordingViewer.LineTarget + TargetNode());
            else Host.OpenRecording(_flowPath, reactionId);
        }

        // The map and the inspector offer the same two sources. Carry the
        // clicked branch through the menu, independently of the inspector.
        private void OpenMapAdd(string nodeId)
        {
            if (!ResolveDraft() || _flow == null) return;
            string why = CannotAddTo(_flow, nodeId);
            if (why != null) { Tell(why); return; }
            bool end = _nextStep > 0 && _line.EndAfter == null && _line.EndNode == nodeId;
            if (end && HandledAsAfterStep(_line)) return;
            ShowCaptureSources(nodeId, end);
        }

        private void ShowCaptureSources(string nodeId, bool append)
        {
            if (_moreMenu != null) _moreMenu.Dispose();
            string path = _flowPath;
            string expectedAfter = !append ? null : _line.EndAfter == null ? "" : _line.EndAfter.Id;
            var menu = _moreMenu = AppMenu.Create(Host.Theme);
            NodeCard.PopulateAddMenu(menu, _rec != null, delegate
            {
                if (_flow == null || !Same(path, _flowPath)) return;
                AddFromRecording(nodeId, expectedAfter);
            }, delegate
            {
                if (_flow != null && Same(path, _flowPath)) AddLiveAt(nodeId, append);
            });
            var at = _map.KeyboardOnScreen;
            AppMenu.Show(menu, _map, new Point(Math.Max(0, Math.Min(_map.Width, (int)at.Left)),
                Math.Max(0, Math.Min(_map.Height, (int)at.Bottom))), Host.Theme);
        }

        // "Nova reação" on the card: from the recording, or record one first.
        // 3.5: the one of a branch (its "new" row, its card) puts it there.
        private void DoAddReaction(string nodeId)
        {
            if (!ResolveDraft()) return;
            if (_flow == null) return;
            string why = CannotAddTo(_flow, nodeId);
            if (why != null) { Tell(why); return; }
            // 3.5.5: the box where the line ends makes its next step there.
            var line = _flow.Line(true);
            bool end = _nextStep > 0 && line.EndAfter == null && line.EndNode != null && line.EndNode == (nodeId ?? "");
            if (end && HandledAsAfterStep(line)) return;   // 3.5.9: by a screen, or right after the last step
            AddFromRecording(nodeId, end ? "" : null);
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
            ShowCaptureSources(near, true);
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
                Message = "**Por uma tela:** capture a imagem no jogo ou escolha na gravação. O fluxo espera a imagem e age quando ela aparece.\n" +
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
                var x = AfterStep(f, f.Line(true));
                if (x == null || x.Id != stepId) return "O caminho mudou. Confira o último passo e escolha novamente.";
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

        // "Escolher na gravação" on the card (or "Gravar uma rodada" without one).
        private void DoPick()
        {
            var r = CurrentReaction;
            if (r == null) return;
            if (_rec != null) Host.OpenRecording(_flowPath, r.Id, "", ShownImage());   // 3.5.2: of several, the one on show
            else DoRecord();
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
                    Message = imageSummary + "\r\n\r\nOs recortes, imagens de busca e fotos escolhidas podem conter informações pessoais. As gravações inteiras e fotos de ensaio rejeitadas ficam neste PC." +
                              (missing.Count == 0 ? "" : "\r\n\r\nFaltam " + missing.Count + " macros na Biblioteca. O arquivo será incompleto."),
                    Buttons = new[] { "Cancelar", "Exportar" },
                    Roles = new[] { ButtonRole.Neutral, ButtonRole.Accent }
                }) != 1) return null;
                File.WriteAllText(target, text, new UTF8Encoding(false));
                var names = new List<string>();
                foreach (var m in missing) names.Add(Path.GetFileNameWithoutExtension(m));
                return missing.Count == 0
                    ? "Exportado com os macros que ele usa (" + f.MacroNames().Count + "). Quem importar recebe tudo junto; a gravação fica neste PC."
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
                sb.Append(" Ensaie antes de deixar sozinho: as imagens vieram de outro computador.");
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

        private Reaction Edit(Reaction r, int number, ReactionPlace at)
        {
            if (EditReactionForTests != null) return EditReactionForTests(r);
            var main = _flow != null ? _flow.Main : "";
            List<LibraryEntry> macros;
            if (!EditorMacros(out macros)) return null;
            using (var f = new ReactionForm(Host.Theme, Host.Settings, number, r, macros,
                       delegate(CaptureRequest req, out string why)
                       {
                           if (string.IsNullOrEmpty(main)) { why = "Escolha o macro principal antes: ele diz em que jogo capturar."; return null; }
                           return Host.CaptureOver(main, req, out why);
                       },
                       delegate(out string why)
                       {
                           if (string.IsNullOrEmpty(main)) { why = "Escolha o macro principal antes: ele diz em que jogo olhar."; return null; }
                           return Host.GameViewOf(main, out why);
                       },
                       ExtrasFor(at)))
            {
                var owner = Host.Window;
                if (owner != null)
                {
                    var wa = Screen.FromControl(owner).WorkingArea;
                    f.StartPosition = FormStartPosition.Manual;
                    f.Location = new Point(Math.Max(wa.Left, Math.Min(wa.Right - f.Width, owner.Left + (owner.Width - f.Width) / 2)),
                                           Math.Max(wa.Top, Math.Min(wa.Bottom - f.Height, owner.Top + (owner.Height - f.Height) / 2)));
                }
                return f.ShowDialog(owner) == DialogResult.OK ? f.Result : null;
            }
        }

        // What the reaction's window gets to know about this flow (3.3.3): its
        // name, its main macro, and its recording (the photo a reaction was
        // cut from, and "Escolher na gravação", which comes back to the window).
        private ReactionFormExtras ExtrasFor(ReactionPlace at)
        {
            var main = MainMacro();
            var rec = _rec;
            string path = _flowPath;
            return new ReactionFormExtras
            {
                FlowName = _flow != null && !string.IsNullOrEmpty(_flow.Name) ? _flow.Name
                         : string.IsNullOrEmpty(path) ? "" : Path.GetFileNameWithoutExtension(path),
                MainName = main == null ? "" : main.Name,
                Place = at,
                MainKind = main == null ? "" : main.IsDesktop ? "desktop" : "emulator",
                FlowPath = path ?? "",
                HasRecording = rec != null && rec.Shots.Count > 0,
                Photo = delegate(Reaction x)
                {
                    if (rec == null || x == null || x.SourceRecording != rec.Id || x.SourceMs < 0 || rec.Shots.Count == 0) return null;
                    try { return rec.LoadPixels(rec.ShotAt(x.SourceMs)); } catch { return null; }
                },
                Pick = delegate(Reaction working, IWin32Window owner, out string why)
                {
                    if (string.IsNullOrEmpty(path)) { why = "Este fluxo ainda não foi salvo: não há gravação para escolher."; return null; }
                    return Host.PickInRecording(path, working, owner, out why);
                }
            };
        }

        // "Nova reação no jogo": the live capture, the second way (the first
        // is the recording).
        // 3.5: in the chosen branch (or the chosen reaction's), numbered there.
        private void DoNewReaction()
        {
            if (!ResolveDraft()) return;
            if (_flow == null) return;
            AddLiveAt(TargetNode(), false);
        }

        private void AddLiveAt(string target, bool append)
        {
            string full = append ? CannotAddAtLineEnd(_flow) : CannotAddTo(_flow, target);
            if (full != null) { Tell(full); return; }
            if (string.IsNullOrEmpty(_flow.Main)) { Tell("Escolha o macro principal antes: ele diz em que jogo capturar as telas."); return; }
            int number = append ? _line.Steps.Count + 1 : (target.Length == 0 ? _flow.Reactions.FindAll(x => !x.Everywhere).Count : _flow.FindNode(target).Reactions.Count) + 1;
            var r = new Reaction { Name = NewReactionName(_flow, append ? "Passo " : "Reação ", number) };
            var at = new ReactionPlace { Number = number, Count = number };
            if (target.Length == 0) at.Here = MainNameNow();
            else
            {
                HereOf(_flow.FindNode(target), at);
                at.Path = PathTo(target);
                string main = MainNameNow();
                foreach (var id in _flow.NodesBefore(target))
                    at.Backs.Add(new KeyValuePair<string, string>(id, id.Length == 0 ? (main.Length > 0 ? main : "principal") : NodeName(_flow.FindNode(id))));
            }
            if (append && _line.EndAfter != null)
            {
                at.HereWatch = true;
                at.Backs.Add(new KeyValuePair<string, string>(target, at.Here));
                at.Here = "";
            }
            var made = Edit(Clone(r), number, at);   // r stays as it was (what a refused part goes back to)
            if (made == null) return;
            if (string.IsNullOrWhiteSpace(made.Name)) made.Name = r.Name;   // 3.5.16 (S1): never saved empty
            string said;
            if (SaveEdit(made, r, delegate(Flow f, Reaction x)
            {
                var list = f.ReactionsOf(target);
                if (list == null) return "Essa ramificação não está mais no fluxo.";
                if (append && !x.Everywhere)
                {
                    if (!SameRoute(_line, f.Line(true)))
                        return "O fim do fluxo mudou. Selecione a etapa outra vez.";
                    string error = CannotAddAtLineEnd(f);
                    if (error != null) return error;
                    if (!f.AddAtLineEnd(x)) return "Não há uma próxima etapa disponível aqui.";
                    return Fits(f);
                }
                string why = CannotAddTo(f, target);
                if (why != null) return why;
                // "Vale no fluxo todo": in the main's list, with the globals.
                if (x.Everywhere) f.Reactions.Add(x);
                else f.AddBeside(target, x);   // 3.5.6: the line keeps its end
                return Fits(f);
            }, out said))
            {
                _selectNode = null;   // the new one's card, as in the main
                _selectMain = false;
                Refresh(made.Id);
            }
            if (said != null) Tell(said);
        }

        // 3.5: what the Avançado made, saved even when a part of it would pass
        // a limit: its "Vale no fluxo todo", or its Depois, goes back to what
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
            var tries = new List<KeyValuePair<string, Reaction>>();
            Func<bool, bool, Reaction> back = delegate(bool g, bool t)
            {
                var x = Clone(made);
                x.Id = made.Id;
                if (g) x.Everywhere = before.Everywhere;
                if (t) { x.Then = before.Then; x.BackTo = before.BackTo; x.Next = before.Next == null ? null : Clone(before).Next; }
                return x;
            };
            string globalWords = before.Everywhere ? "ela continua valendo no fluxo todo" : "ela não passou a valer no fluxo todo";
            if (global) tries.Add(new KeyValuePair<string, Reaction>(globalWords, back(true, false)));
            if (then) tries.Add(new KeyValuePair<string, Reaction>("o Depois dela ficou como estava", back(false, true)));
            if (global && then) tries.Add(new KeyValuePair<string, Reaction>(globalWords + " e o Depois dela ficou como estava", back(true, true)));
            foreach (var t in tries)
            {
                // Only the refused part was changed: nothing to save.
                if (Same(t.Value, before)) break;
                string again;
                if (Change(f => put(f, t.Value), out again))
                {
                    said = "Salvei a reação, mas " + t.Key + ". " + refused;
                    return true;
                }
                if (again == null) return false;
            }
            said = refused;
            return false;
        }

        private static bool Same(Reaction a, Reaction b)
        {
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = Flow.MaxFlowFileBytes, RecursionLimit = 100 };
            return JsonCanon.Same(ser, a, b);   // by value: the text can change its keys' order
        }

        // "Avançado": the reaction's whole editor (where it looks, how alike,
        // its pictures, switched off). 3.5: its Depois (a branch that leaves
        // is asked about first) and "Vale no fluxo todo" (a global lives in
        // the main's list; one no longer global stays there, the main's own).
        private void DoEditReaction()
        {
            var r = CurrentReaction;
            if (r == null) return;
            if (_editor != null && _editorId == r.Id) { ChangeWorkspaceLayout(delegate { _detailsOpen = true; _paneTab = 1; _paneTabs.SelectedIndex = TabOf(1); }); return; }
            if (!ResolveDraft()) return;
            if (EditReactionForTests != null)
            {
                var made = Edit(Clone(r), PlaceOf(r).Number, PlaceOf(r));
                string note;
                if (made != null && ApplyReactionEdit(made, r, out note)) { Refresh(r.Id); if (note != null) Tell(note); }
                return;
            }
            string main = _flow.Main;
            List<LibraryEntry> macros;
            if (!EditorMacros(out macros)) return;
            _editorId = r.Id; _editorFlow = _flowPath; _editorBefore = Clone(r);
            _editor = new ReactionEditor(Host.Theme, Host.Settings, PlaceOf(r).Number, r, macros,
                delegate(CaptureRequest req, out string why)
                {
                    if (string.IsNullOrEmpty(main)) { why = "Escolha o macro principal antes: ele diz em que jogo capturar."; return null; }
                    return Host.CaptureOver(main, req, out why);
                },
                delegate(out string why)
                {
                    if (string.IsNullOrEmpty(main)) { why = "Escolha o macro principal antes: ele diz em que jogo olhar."; return null; }
                    return Host.GameViewOf(main, out why);
                }, ExtrasFor(PlaceOf(r)));
            _pane.Controls.Add(_editor);
            _editor.Accepted += delegate(Reaction made)
            {
                if (!Same(_editorFlow, _flowPath)) { Tell("O fluxo mudou. Cancele este rascunho e abra a reação novamente."); return; }
                string id = _editorId;
                string note;
                if (!ApplyReactionEdit(made, _editorBefore, out note)) return;
                DropEditor();
                Refresh(id);
                if (note != null) Tell(note);
            };
            _editor.Cancelled += delegate { DropEditor(); ChangeWorkspaceLayout(delegate { }); };
            Host.Theme.Apply(_editor);
            ChangeWorkspaceLayout(delegate { _detailsOpen = true; _paneTab = 1; _paneTabs.SelectedIndex = TabOf(1); });
            _editor.Focus();
        }

        // Commit the same editor in a dialog or in the inspector. Re-read the
        // file at the save boundary: a long-lived draft must not overwrite an
        // edit made by another window. Existing branch-limit checks still apply.
        private bool ApplyReactionEdit(Reaction made, Reaction before, out string said)
        {
            said = null;
            string id = before.Id;
            Reaction disk;
            try { disk = Flow.Load(_flowPath).FindReaction(id); }
            catch (Exception ex) { Tell("Não consegui reler o fluxo: " + ex.Message); return false; }
            if (disk == null || !Same(disk, before))
            { Tell("Esta reação mudou ou saiu do fluxo. Cancele o rascunho e abra-a novamente; nada foi sobrescrito."); return false; }
            made.Id = id;
            // 3.5.16 (S1): an emptied name keeps the one it had (never saved empty).
            if (string.IsNullOrWhiteSpace(made.Name)) made.Name = string.IsNullOrWhiteSpace(before.Name) ? NewReactionName(_flow, "Reação ", PlaceOf(before).Number) : before.Name;
            if (disk.Next != null && (made.Next == null || made.Next.Id != disk.Next.Id) && !AskDropBranch(disk))
            {
                made.Then = disk.Then; made.BackTo = disk.BackTo; made.Next = disk.Next;
            }
            bool saved = SaveEdit(made, before, delegate(Flow f, Reaction x)
            {
                var old = f.FindReaction(id);
                if (old == null || !Same(old, before)) return "Esta reação mudou durante a edição; nada foi sobrescrito.";
                if (x.Next != null && old.Next != null && x.Next.Id == old.Next.Id) x.Next.Reactions = old.Next.Reactions;
                WatchOnly(x.Next);
                string nodeId = f.NodeOf(id);
                var list = f.ReactionsOf(nodeId);
                int i = list.IndexOf(old);
                if (x.Everywhere && nodeId.Length > 0) { list.RemoveAt(i); f.Reactions.Add(x); }
                else list[i] = x;
                return Fits(f);
            }, out said);
            if (!saved && said != null) Tell(said);
            return saved;
        }

        private void DropEditor(bool refresh = true)
        {
            if (_editor == null) return;
            var old = _editor; _editor = null;
            _editorId = _editorFlow = null; _editorBefore = null;
            _pane.Controls.Remove(old); old.Dispose();
            if (refresh && !IsDisposed && !Disposing) { ShowParts(); Relayout(); }
        }

        // Folding or changing tabs never discards this draft. Leaving its
        // item/page is explicit; a refused Apply keeps the editor and the file.
        private bool ResolveDraft()
        {
            if (_editor == null) return true;
            _editor.CommitEdits();
            if (!_editor.HasChanges) { DropEditor(); return true; }
            int answer = Host.Ask(new ChoiceSpec
            {
                Context = "Fluxos · Detalhes",
                Title = "O que fazer com o rascunho?",
                ObjectName = _editor.Working.Name,
                ObjectIcon = Icons.Flow,
                Message = "Os ajustes do Avançado ainda não foram salvos. Recolher o painel mantém o rascunho; sair deste item precisa de uma escolha.",
                Buttons = new[] { "Aplicar", "Descartar rascunho", "Continuar editando" },
                Roles = new[] { ButtonRole.Accent, ButtonRole.Neutral, ButtonRole.Neutral }
            });
            if (answer == 1) { DropEditor(); return true; }
            if (answer == 0) { _editor.Apply(); return _editor == null; }
            return false;
        }

        // "Capturar no jogo" (a new picture, and the clicks for a reaction
        // that clicks) or "Mais uma imagem" (one more picture, same answer).
        private void DoCaptureLive(bool more)
        {
            var r = CurrentReaction;
            if (r == null || _flow == null) return;
            if (string.IsNullOrEmpty(_flow.Main)) { Tell("Escolha o macro principal antes: ele diz em que jogo capturar."); return; }
            string name = _flow.DisplayNameOf(r);
            int shown = more ? -1 : ShownImage();   // 3.5.2: of several, the one on show is replaced
            List<LibraryEntry> options = null;
            if (!more && !EditorMacros(out options)) return;
            var req = new CaptureRequest
            {
                Title = (more ? "Mais uma imagem · " : shown >= 0 ? "Trocar a imagem " + (shown + 1) + " · " : "Capturar no jogo · ") + name,
                Owner = name,
                Purpose = more ? "mais uma imagem, do jogo" : shown >= 0 ? "a imagem " + (shown + 1) + " de " + r.Images.Count + ", do jogo" : "imagem nova, do jogo",
                What = "a tela de " + name,
                Looker = "a reação",
                // 3.5.1: the last step is its Ação (clicks, a macro, nothing), as
                // the card's; one more picture keeps what it does.
                WantClicks = !more,
                ChooseAct = !more,
                OfferRecordNew = !more,   // 3.5.2
                Act = r.Act,
                ActMacro = r.Macro ?? "",
                Macros = options,
                FlowPath = _flowPath ?? "",
                MaxClicks = Flow.MaxClicks
            };
            // The picture it has now: the screen to wait for.
            if (r.HasImage)
                try { req.Current = Pixels.FromPngBase64(r.Images[shown > 0 ? shown : 0].Png, ImageFind.MaxSide); } catch { req.Current = null; }
            string why = null;
            var res = CaptureForTests != null ? CaptureForTests(req) : Host.CaptureOver(_flow.Main, req, out why);
            if (res == null) { if (why != null) Tell(why); return; }
            var image = ReactionForm.ImageFrom(res.Frame, res.Cut, out why);
            if (image == null) { Tell(why); return; }
            var id = r.Id;
            // 3.5.2: "Gravar um macro novo": the new picture waits for the macro
            // (nothing of the reaction changes until it exists).
            if (!more && res.RecordNew)
            {
                DoRecordForBranch("act", id, new ReactionChange { Images = new List<ReactionImage> { image }, SourceRecording = "", SourceMs = -1, ImageIndex = shown });
                return;
            }
            if (!more && res.Act == "macro")
            {
                why = CheckNewMacro(res.Macro, r.Act == "macro" ? r.Macro : null);
                if (why != null) { Tell(why); return; }
            }
            var clicks = res.Clicks == null ? new List<Point>() : new List<Point>(res.Clicks);
            var frame = res.Frame;
            bool full = false, replacedOne = false;
            if (Change(delegate(Flow f)
            {
                var x = f.FindReaction(id);
                if (x == null) return;
                if (more)
                {
                    if (x.Images.Count >= Flow.MaxImagesPerReaction) { full = true; return; }
                    x.Images.Add(image);
                }
                else
                {
                    // 3.5.2: of several, the one on show (the others stay); the
                    // recording's photo was the first's.
                    replacedOne = PutImage(x, image, shown);
                    if (!replacedOne || shown == 0)
                    {
                        x.SourceRecording = "";
                        x.SourceMs = -1;
                    }
                    // 3.5.1: what it does, as chosen in the capture's Ação.
                    string act = res.Act == "clicks" || res.Act == "macro" || res.Act == "none" ? res.Act : x.Act;
                    if (act == "clicks")
                    {
                        if (clicks.Count > 0)
                        {
                            x.Act = "clicks";
                            x.Clicks = new List<ReactionClick>();
                            foreach (var p in clicks) x.Clicks.Add(new ReactionClick { X = p.X, Y = p.Y, DelayAfterMs = 800 });
                            x.ClickRefW = frame.Width;
                            x.ClickRefH = frame.Height;
                        }
                    }
                    else
                    {
                        x.Act = act;
                        if (act == "macro" && !string.IsNullOrEmpty(res.Macro)) x.Macro = res.Macro;
                        x.Clicks = new List<ReactionClick>();
                    }
                }
                x.ClearCheck();
            }))
            {
                Refresh(id);   // first: reading the page again clears the message
                if (full) Tell(name + " já tem " + Flow.MaxImagesPerReaction + " imagens. Troque uma em Avançado.");
                else if (more)
                {
                    // 3.5.2: said, and the new picture shown (it looked as if nothing happened).
                    var x = _flow == null ? null : _flow.FindReaction(id);
                    if (x != null && x.Images.Count > 1)
                    {
                        _card.ShowPicture(x.Images.Count - 1);
                        Notice(name + " agora tem " + x.Images.Count + " imagens: age quando qualquer uma aparecer. Clique na foto para ver cada uma; no Avançado dá para trocar ou remover uma.", true);
                    }
                }
                else if (replacedOne) Notice("A imagem " + (shown + 1) + " de " + name + " foi trocada por uma do jogo, agora. As outras continuam.", true);
            }
        }

        // ↑ and ↓: within its own list (the globals among themselves, the
        // main's own, a branch's); the order is the priority.
        private void DoMoveReaction(int by)
        {
            var r = CurrentReaction;
            if (r == null) return;
            var id = r.Id;
            if (Change(delegate(Flow f)
            {
                var x = f.FindReaction(id);
                string nodeId = x == null ? null : f.NodeOf(id);
                if (nodeId == null) return;
                var list = f.ReactionsOf(nodeId);
                // Its neighbour in its group (the globals and the main's own share a list).
                int at = list.IndexOf(x), to = -1;
                for (int i = at + by; i >= 0 && i < list.Count; i += by)
                    if (nodeId.Length > 0 || list[i].Everywhere == x.Everywhere) { to = i; break; }
                if (to < 0) return;
                list[at] = list[to];
                list[to] = x;
            }))
                Refresh(id);
        }

        private void DoRemoveReaction()
        {
            var r = CurrentReaction;
            if (r == null) return;
            int i = CurrentIndex;
            int inBranch = CountBranch(r.Next);
            string branch = r.Next == null ? ""
                          : " e com a ramificação à frente dela (" + NodeName(r.Next) + (inBranch == 0 ? "" : inBranch == 1 ? ", com 1 reação" : ", com " + inBranch + " reações") + ")";
            // 3.5.2: the reaction as its card shows it (its picture, its name and
            // where it is), not an icon of a photo.
            Pixels photo = null;
            int ms = r.SourceMs;
            if (_rec != null && r.SourceRecording == _rec.Id && ms >= 0 && _rec.Shots.Count > 0)
                try { photo = _rec.LoadPixels(_rec.ShotAt(ms)); } catch { photo = null; }
            if (Host.Ask(new ChoiceSpec
                {
                    Context = "Fluxos" + (_flow != null && !string.IsNullOrEmpty(_flow.Name) ? " · " + _flow.Name : ""),
                    Title = "Remover a reação?",
                    ObjectName = _flow.DisplayNameOf(r),
                    ObjectIcon = Icons.Photo,
                    ObjectView = new ReactionSummary(r, photo, ms, _flow.DisplayNameOf(r), PlaceWords(PlaceOf(r))),
                    Message = "Ela sai deste fluxo, com a imagem dela" + branch + ". **Não tem volta.**",
                    Buttons = new[] { "Cancelar", "Remover a reação" },
                    Roles = new[] { ButtonRole.Neutral, ButtonRole.Danger },
                    ButtonIcons = new[] { "", Icons.Trash }
                }) != 1) return;
            var id = r.Id;
            // Chosen next: its neighbour in its group, or the reaction that
            // passes to its branch, or the first on the map.
            var group = GroupOf(_flow, r);
            int k = group.IndexOf(r);
            string next = group.Count > 1 ? group[k + 1 < group.Count ? k + 1 : k - 1].Id : null;
            if (next == null)
            {
                var into = _flow.ReactionInto(_flow.NodeOf(id) ?? "");
                if (into != null) next = into.Id;
            }
            if (Change(delegate(Flow f)
            {
                var list = f.ReactionsOf(f.NodeOf(id) ?? "");
                if (list != null) list.RemoveAll(x => x.Id == id);
            }))
                Refresh(next);
        }

        // 3.5.5: "Fim da linha" on the card: a copy of the reaction as the line's
        // next step (it stays where it is), or the reaction itself taken there
        // (one that is no step). Each is tried on a copy of the flow first: the
        // question says the step it becomes, or why not.
        private void DoToLineEnd()
        {
            var r = CurrentReaction;
            if (r == null || _flow == null) return;
            string id = r.Id;
            int i = CurrentIndex;
            string copyWhy, moveWhy, copyAfter, moveAfter;
            int copyAt = TryLineEnd(id, false, out copyWhy, out copyAfter), moveAt = TryLineEnd(id, true, out moveWhy, out moveAfter);
            if (copyAt == 0 && moveAt == 0) { Tell("Não dá para pôr no fim da linha: " + Reason(copyWhy)); return; }
            // Where it goes, as the line will be (taking it from its place may make the line).
            string after = copyAt > 0 ? copyAfter : moveAfter;
            var said = new List<string> { after.Length == 0 ? "Ela vira o primeiro passo da linha." : "O fim da linha é depois do " + after + "." };
            if (copyAt > 0) said.Add("**Copiar** deixa esta onde está e põe uma cópia como passo " + copyAt + ".");
            if (moveAt > 0) said.Add("**Levar** tira esta daqui e a põe como passo " + moveAt + ".");
            else said.Add("Levar não dá: " + Reason(moveWhy));
            if (after.Length > 0) said.Add("O passo novo espera a tela do anterior sair antes de agir.");
            var buttons = new List<string> { "Cancelar" };
            var roles = new List<ButtonRole> { ButtonRole.Neutral };
            var icons = new List<string> { "" };
            if (moveAt > 0) { buttons.Add("Levar"); roles.Add(copyAt > 0 ? ButtonRole.Neutral : ButtonRole.Accent); icons.Add(Icons.Right); }
            if (copyAt > 0) { buttons.Add("Copiar"); roles.Add(ButtonRole.Accent); icons.Add(Icons.Copy); }
            Pixels photo = null;
            int ms = r.SourceMs;
            if (_rec != null && r.SourceRecording == _rec.Id && ms >= 0 && _rec.Shots.Count > 0)
                try { photo = _rec.LoadPixels(_rec.ShotAt(ms)); } catch { photo = null; }
            int c = Host.Ask(new ChoiceSpec
            {
                Context = "Fluxos" + (!string.IsNullOrEmpty(_flow.Name) ? " · " + _flow.Name : ""),
                Title = "Pôr no fim da linha?",
                ObjectName = _flow.DisplayNameOf(r),
                ObjectIcon = Icons.Photo,
                ObjectView = new ReactionSummary(r, photo, ms, _flow.DisplayNameOf(r), PlaceWords(PlaceOf(r))),
                Message = string.Join(" ", said.ToArray()),
                Buttons = buttons.ToArray(),
                Roles = roles.ToArray(),
                ButtonIcons = icons.ToArray()
            });
            if (c < 1 || c >= buttons.Count) return;
            bool move = buttons[c] == "Levar";
            string made = null;
            int number = 0;
            string refused;
            if (Change(delegate(Flow f)
            {
                Reaction put;
                string why = PutAtLineEnd(f, id, move, out put);
                if (why == null) { made = put.Id; number = f.Line(true).NumberOf(put); }
                return why;
            }, out refused))
            {
                Refresh(made);
                Notice((move ? "Levada" : "Copiada") + ": agora é o passo " + number + " da linha. Ensaie o fluxo antes de deixá-lo sozinho.", true);
            }
            else if (refused != null) Tell(refused);
        }

        // The step `id` would become at the line's end, on a copy of the flow
        // (0: it would not; `why`), and the step before it there ("passo 2
        // (Nome)"; "": it would be the first).
        private int TryLineEnd(string id, bool move, out string why, out string after)
        {
            var f = _flow.Clone();
            Reaction put;
            after = "";
            why = PutAtLineEnd(f, id, move, out put);
            if (why != null) return 0;
            var line = f.Line(true);
            int n = line.NumberOf(put);
            if (n > 1) { var before = line.Steps[n - 2]; after = "passo " + (n - 1) + " (" + f.DisplayNameOf(before) + ")"; }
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
            var f = new Flow();
            f.Reactions.Add(r);
            var copy = f.Clone();
            return copy.Reactions.Count > 0 ? copy.Reactions[0] : new Reaction();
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
            if (!r.HasImage) return "falta a imagem";
            if (r.Act == "clicks" && (r.Clicks == null || r.Clicks.Count == 0)) return "falta marcar onde clicar";
            if (r.Act == "macro" && string.IsNullOrEmpty(r.Macro)) return "falta escolher o macro";
            return "";
        }

        // The same, in the few words of the map.
        internal static string MissingShort(Reaction r)
        {
            if (!r.HasImage) return "falta a imagem";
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

        internal static string ThenLabel(string then)
        {
            return then == "restart" ? "do começo" : then == "stop" ? "para o fluxo" : "continua";
        }

        // ---- layout: the page takes exactly the room it has ------------------------

        protected override int Arrange()
        {
            int w = Inner, x0 = PadX, H = ClientSize.Height;
            if (_flows.Count == 0)
            {
                // No flow at all: the page's own title and its invitation.
                _grip.Visible = false;
                Header.Bounds = new Rectangle(x0, P(14), w, P(50));
                Header.Subtitle = FitSubtitle(w - P(8));
                Header.Invalidate();
                int ey = Header.Bottom + P(6);
                _emptyHead.Bounds = new Rectangle(x0, ey + P(8), w, P(26));
                int bh = Draw.MeasureWrappedHeight(_emptyBody.Text, _emptyBody.Font, w) + P(4);
                _emptyBody.Bounds = new Rectangle(x0, _emptyHead.Bottom + P(8), w, bh);
                int nw = Math.Max(P(150), _emptyNew.NaturalWidth), iw = Math.Max(P(170), _emptyImport.NaturalWidth);
                _emptyNew.Bounds = new Rectangle(x0, _emptyBody.Bottom + P(14), nw, P(36));
                bool stack = nw + iw + P(8) > w;
                _emptyImport.Bounds = new Rectangle(stack ? x0 : _emptyNew.Right + P(8), stack ? _emptyNew.Bottom + P(8) : _emptyNew.Top, iw, P(36));
                int bottom = _listFailed ? _emptyNew.Bottom : _emptyImport.Bottom;
                if (_msgShown)
                {
                    _msg.Bounds = new Rectangle(x0, bottom + P(10), w, Draw.MeasureWrappedHeight(_msg.Text, _msg.Font, w) + P(4));
                    _msg.ForeColor = _msgGood ? Host.Theme.Success : Host.Theme.Warning;
                    bottom = _msg.Bottom;
                }
                if (_picker.Visible) { KeepPickerInside(); _picker.BringToFront(); }
                return Math.Max(H, bottom + P(16));
            }
            int y = P(12);
            y += ArrangeHeaderRow(x0, y, w) + P(8);
            if (_msgShown)
            {
                int wayW = _msgMap.Visible ? Math.Max(P(145), _msgMap.NaturalWidth) : 0;
                int msgW = Math.Max(P(80), w - P(8) - (wayW > 0 ? wayW + P(10) : 0));
                int mh = Draw.MeasureWrappedHeight(_msg.Text, _msg.Font, msgW) + P(2);
                _msg.Bounds = new Rectangle(x0 + P(4), y, msgW, mh);
                _msg.ForeColor = _msgGood ? Host.Theme.Success : Host.Theme.Warning;
                if (wayW > 0) _msgMap.Bounds = new Rectangle(x0 + w - wayW, y, wayW, P(28));
                y = Math.Max(_msg.Bottom, wayW > 0 ? _msgMap.Bottom : 0) + P(6);
            }
            if (_flow == null) return Math.Max(H, y + P(10));
            if (_result.Visible) { _result.Bounds = new Rectangle(x0, y, w, _result.HeightFor(w)); y = _result.Bottom + P(8); }
            FillPaneHeader();
            bool open = _flow != null && _detailsOpen;
            _paneBottom = open && w < P(660);
            int workspaceH = Math.Max(P(220), H - P(10) - y);
            int paneW = PaneWidth(w);
            int mapW = w;
            if (open && !_paneBottom) mapW -= paneW + P(8);
            int mapH = _paneBottom ? Math.Max(P(MinMapRoom), workspaceH - P(258)) : workspaceH;
            _map.Bounds = new Rectangle(x0, y, mapW, mapH);
            _grip.Visible = open && !_paneBottom;
            if (_grip.Visible) { _grip.Bounds = new Rectangle(_map.Right, y, P(8), workspaceH); _grip.PaneWidth = paneW; _grip.BringToFront(); }
            if (open)
            {
                _pane.Bounds = _paneBottom ? new Rectangle(x0, _map.Bottom + P(8), w, P(250)) : new Rectangle(_map.Right + P(8), y, paneW, workspaceH);
                ArrangePane();
            }
            ArrangeMapHead();
            if (_focusBox != null && _map.Width > 0) { _map.FocusOn(_focusBox, 0.8); _focusBox = null; }
            _map.CoveredBelow = 0;
            if (_picker.Visible) { KeepPickerInside(); _picker.BringToFront(); }
            return Math.Max(H, Math.Max(_map.Bottom, open ? _pane.Bottom : 0) + P(10));
        }

        // 3.5.15: the least the map keeps beside the panel (design pixels);
        // with the Avançado open, the panel takes room from the map (D6: in
        // 340 px the editor showed 179 px of 863), down to a strip.
        internal const int MinMapWidth = 340, MinMapWhileEditing = 196, EditorPaneWidth = 500;

        // The panel's width: as dragged (Settings.FlowPaneWidth), or wide
        // enough for the editor's two columns while the Avançado is open.
        private int PaneWidth(int w)
        {
            int logical = Host.Settings.FlowPaneWidth, least = MinMapWidth;
            if (logical <= 0) logical = Settings.FlowPaneDefault;
            if (_editor != null) { logical = Math.Max(logical, EditorPaneWidth); least = MinMapWhileEditing; }
            return Math.Max(P(260), Math.Min(P(logical), w - P(8) - P(least)));
        }

        // How much the header row gave up to fit: 0 nothing; 1 the key beside
        // Rodar fluxo; 2 "Voltar à prévia" says "Voltar"; 3 Prévia and Ensaiar
        // keep their icons only (their tooltips and names stay).
        private int _headStep;

        private string PreviewCaption(bool returning)
        {
            if (_headStep >= 3) return "";
            return returning ? (_headStep >= 2 ? "Voltar" : "Voltar à prévia") : _headStep == 0 ? "Prévia sem cliques" : "Prévia";
        }

        internal void RefreshFlowShortcut()
        {
            if (IsDisposed || Disposing || _flow == null) return;
            string key = Host.FlowPlayKeyText;
            _runKey.Text = _keyAction.Text = KeyAction(key);
            _run.Hint = _run.Enabled && _headStep == 0 ? key ?? "" : "";
            Relayout();
        }

        internal string ShortcutBlock
        {
            get
            {
                if (_listFailed) return "Atualize a lista antes de usar o atalho.";
                if (_editor != null || _renaming) return "Atalho pausado durante a edição";
                return "";
            }
        }

        private string KeyAction(string key)
        {
            if (_flow == null) return "";
            if (ShortcutBlock.Length > 0) return ShortcutBlock;
            if (_main == null && !Host.FlowIsRunning(_flowPath)) return "Escolha o macro inicial para rodar";
            if (string.IsNullOrEmpty(key)) return "Atalho indisponível · confira Teclas";
            if (Host.FlowIsRunning(_flowPath)) return key + " para o fluxo em execução";
            return "No jogo, " + key + " inicia " + _flowName;
        }

        // Its name says the return too (the row may leave it its icon only).
        private static string PreviewName(bool returning)
        {
            return returning ? "Voltar à prévia: retomar a exploração com os dados salvos" : "Prévia guiada do fluxo, sem controlar o jogo";
        }

        // Rodar fluxo with its key beside the words (when it has the room).
        private int RunWidth()
        {
            string hint = _run.Hint ?? "";
            return Math.Max(P(132), _run.NaturalWidth + (hint.Length == 0 ? 0 : Draw.MeasureText(hint, Fonts.Small, 0f).Width + P(12)));
        }

        // 3.5.15: the header in one row: the flow's title (its selector) and
        // "+" on the left; the history, Prévia, Ensaiar, Rodar fluxo and ⋯ on
        // the right.
        private int ArrangeHeaderRow(int x0, int y, int w)
        {
            int bh = P(32), gap = P(8), history = P(32) * 2 + P(4) + P(14);
            bool returning = _previewReturnBookmark != null && Same(_previewReturnPath, _flowPath);
            string key = _run.Enabled && ShortcutBlock.Length == 0 ? Host.FlowPlayKeyText ?? "" : "";
            _tips.SetToolTip(_run, _run.Caption + (key.Length == 0 ? "" : " · " + key));
            for (_headStep = 0; ; _headStep++)
            {
                _run.Hint = _headStep >= 1 ? "" : key;
                _preview.Caption = PreviewCaption(returning);
                _preview.AccessibleName = PreviewName(returning);
                _rehearse.Caption = _headStep >= 3 ? "" : "Ensaiar";
                int need = P(32) + gap + RunWidth() + gap + IconOrNatural(_rehearse) + gap + IconOrNatural(_preview) + history;
                if (_headStep == 3 || w - need >= TitleNeed()) break;
            }
            // Still no room for the title beside them: the actions go to a row of
            // their own under it (the title keeps the whole width).
            int needAll = P(32) + gap + RunWidth() + gap + IconOrNatural(_rehearse) + gap + IconOrNatural(_preview) + history;
            bool twoRows = w - needAll < P(120) + P(36);
            int ay = twoRows ? y + P(50) : y;
            _flowMore.Bounds = new Rectangle(x0 + w - P(32), ay, P(32), bh);
            int runW = RunWidth();
            _run.Bounds = new Rectangle(_flowMore.Left - gap - runW, ay, runW, bh);
            int rehW = IconOrNatural(_rehearse);
            _rehearse.Bounds = new Rectangle(_run.Left - gap - rehW, ay, rehW, bh);
            int prevW = IconOrNatural(_preview);
            _preview.Bounds = new Rectangle(_rehearse.Left - gap - prevW, ay, prevW, bh);
            if (twoRows)
            {
                _undoFlow.Bounds = new Rectangle(x0, ay, P(32), bh);
                _redoFlow.Bounds = new Rectangle(_undoFlow.Right + P(4), ay, P(32), bh);
            }
            else
            {
                _redoFlow.Bounds = new Rectangle(_preview.Left - P(14) - P(32), y, P(32), bh);
                _undoFlow.Bounds = new Rectangle(_redoFlow.Left - P(4) - P(32), y, P(32), bh);
            }
            int titleEnd = twoRows ? x0 + w : _undoFlow.Left - P(12);
            int titleRoom = Math.Max(P(60), titleEnd - x0 - P(34));
            _title.Bounds = new Rectangle(x0, y - P(1), Math.Min(Math.Max(P(60), _title.NaturalWidth), titleRoom), _title.NameHeight);
            _new.Bounds = new Rectangle(_title.Right + P(4), y, P(28), P(28));
            // What the flow is, under the row: the whole width (beside the title it
            // lost its last rehearsal to the actions).
            int subY = twoRows ? _title.Bottom + P(1) : Math.Max(_title.Bottom + P(1), y + bh);
            _runKey.Text = _keyAction.Text = KeyAction(key);
            int keyWidth = Math.Min(w / 2, Draw.MeasureText(_keyAction.Text, _keyAction.Font, 0f).Width + P(8));
            _keyAction.Bounds = new Rectangle(x0 + w - keyWidth, subY, keyWidth, P(17));
            _tips.SetToolTip(_keyAction, _keyAction.Text);
            _titleSub.Text = FitSubtitle(w - keyWidth - P(16));
            _titleSub.Bounds = new Rectangle(x0 + P(4), subY, Math.Max(P(60), w - keyWidth - P(12)), P(17));
            if (_renaming) _txtName.Bounds = new Rectangle(x0, y, Math.Max(P(160), Math.Min(P(360), titleRoom)), P(30));
            return twoRows ? P(50) + bh + P(6) : P(50);
        }

        // What the title asks beside the actions: its name and "+", at most what a long name may have.
        private int TitleNeed()
        {
            return Math.Min(P(186), _title.NaturalWidth + P(4) + P(28) + P(12));
        }

        // An icon button's width: its words when it has them, else a square.
        private int IconOrNatural(IconButton b)
        {
            return string.IsNullOrEmpty(b.Caption) ? P(34) : Math.Max(P(76), b.NaturalWidth);
        }

        // 3.5.15: the panel: its heading (what is selected, its order, the
        // diagnostic, fold), the tabs, then the body.
        private void ArrangePane()
        {
            int w = _pane.ClientSize.Width, h = _pane.ClientSize.Height, pad = P(10);
            int top = P(10), right = w - P(6);
            if (_detailsToggle.Parent == _pane)
            {
                _detailsToggle.Bounds = new Rectangle(right - P(30), top, P(30), P(30));
                right = _detailsToggle.Left - P(2);
            }
            _diagnoseFlow.Bounds = new Rectangle(right - P(30), top, P(30), P(30));
            right = _diagnoseFlow.Left - P(2);
            if (_orderUp.Visible)
            {
                _orderDown.Bounds = new Rectangle(right - P(28), top + P(1), P(28), P(28));
                _orderUp.Bounds = new Rectangle(_orderDown.Left - P(2) - P(28), top + P(1), P(28), P(28));
                right = _orderUp.Left - P(6);
            }
            _paneIcon.Bounds = new Rectangle(pad + P(2), top + P(6), P(18), P(18));
            int tx = _paneIcon.Right + P(8), tw = Math.Max(P(40), right - tx);
            // A long name is never cut: its heading takes more lines (the tabs go down).
            // A box's title is its way from the main: whole, however deep (3.5.6).
            _paneTitle.Bounds = new Rectangle(tx, top - P(1), tw, HeadingHeight(_paneTitle, tw, P(20), CurrentNode != null ? 6 : 3));
            _paneSubtitle.Bounds = new Rectangle(tx, _paneTitle.Bottom, tw, HeadingHeight(_paneSubtitle, tw, P(17), 2));
            _paneTabs.Bounds = new Rectangle(pad, Math.Max(_paneSubtitle.Bottom, top + P(36)) + P(10), w - pad * 2, P(30));
            int y = _paneTabs.Bottom + P(8), bodyH = Math.Max(P(40), h - y - P(6));
            _paneEmpty.Bounds = new Rectangle(pad, y + P(4), w - pad * 2, Math.Min(bodyH, P(70)));
            if (_editor != null) _editor.Bounds = new Rectangle(P(2), y, w - P(4), bodyH);
            _detailBody.Bounds = _runBody.Bounds = new Rectangle(P(4), y, w - P(8), bodyH);
            int contentW = Math.Max(P(100), _detailBody.Width - P(10));
            if (CurrentNode != null || MainShown)
            {
                _nodeCard.Bounds = new Rectangle(0, 0, contentW, _nodeCard.HeightAt(contentW)); _nodeCard.Relayout();
                ArrangeVisualReference(contentW, _nodeCard.Height);
            }
            else
            {
                _card.Bounds = new Rectangle(0, 0, contentW, _card.FullHeightAt(contentW)); _card.Relayout();
                ArrangeVisualReference(contentW, _card.Height);
            }
            ArrangeRunBody();
        }

        // A heading's height: one line when it fits, else its lines (at most `lines`).
        private int HeadingHeight(TextLabel l, int width, int one, int lines)
        {
            bool fits = Draw.MeasureText(l.Text ?? "", l.Font, 0f).Width <= width;
            l.Wrap = !fits;
            l.TextAlign = fits ? ContentAlignment.MiddleLeft : ContentAlignment.TopLeft;
            if (fits) return one;
            return Math.Min(one * lines, Draw.MeasureWrappedHeight(l.Text, l.Font, width) + P(2));
        }

        private void ArrangeRunBody()
        {
            int w = Math.Max(P(120), _runBody.Width - P(22)), x = P(8), y = P(4), bh = P(30);
            int th = Draw.MeasureWrappedHeight(_runTarget.Text, _runTarget.Font, w) + P(4);
            _runTarget.Bounds = new Rectangle(x, y, w, th); y = _runTarget.Bottom + P(10);
            int kh = Draw.MeasureWrappedHeight(_runKey.Text, _runKey.Font, w) + P(4);
            _runKey.Bounds = new Rectangle(x, y, w, kh); y = _runKey.Bottom + P(14);
            _loopCap.Bounds = new Rectangle(x, y, w, P(18)); y = _loopCap.Bottom + P(5);
            _loop.Bounds = new Rectangle(x, y, Math.Min(w, P(228)), bh); y = _loop.Bottom + P(8);
            if (_flow != null && _flow.LoopMode == "time") { _minutes.Bounds = new Rectangle(x, y, P(120), bh); _minUnit.Bounds = new Rectangle(_minutes.Right + P(6), y, P(35), bh); y += bh + P(12); }
            if (_flow != null && _flow.ActiveGuardUsed)
            {
                _recoverCap.Bounds = new Rectangle(x, y, w, P(18)); y = _recoverCap.Bottom + P(5);
                _recoveries.Bounds = new Rectangle(x, y, Math.Min(w, P(170)), bh); y += bh + P(12);
            }
            if (_flow != null)
            {
                _keysChoice.Bounds = new Rectangle(x, y, w, _keysChoice.PreferredHeightFor(w));
                y = _keysChoice.Bottom + P(12);
            }
            int nh = Draw.MeasureWrappedHeight(_runNote.Text, _runNote.Font, w) + P(4);
            _runNote.Bounds = new Rectangle(x, y, w, nh); y = _runNote.Bottom + P(14);
            _paneRecord.Bounds = new Rectangle(x, y, w, bh); y = _paneRecord.Bottom + P(7);
            if (_rec != null) { _paneOpen.Bounds = new Rectangle(x, y, w, bh); y = _paneOpen.Bottom + P(7); }
            _runBody.ContentHeight = y + P(5);
        }

        // 3.5.15: the map's heading: the recording (its chip, or Gravar uma
        // rodada) and Geral | Completo at its start; ⤢ (and, folded, Detalhes)
        // at its end; the zoom, painted by the map, before them. A narrow map
        // keeps the recording's icon and a compact zoom; what still does not
        // fit gives way (Geral | Completo first, then the recording: both are
        // in the panel and the ⋯ too), never covering the zoom.
        private void ArrangeMapHead()
        {
            int x = P(8), y = P(2), bh = P(26);
            bool narrow = _map.Width < P(560);
            _map.ZoomCompact = narrow;
            int right = _map.Width - P(6);
            _mapExpand.Caption = "";
            _mapExpand.Bounds = new Rectangle(right - P(28), y, P(28), bh);
            right = _mapExpand.Left - P(6);
            bool showStagePreview = false;
            if (_detailsToggle.Parent == _map)
            {
                string edit = "Editar " + _detailName;
                _detailsToggle.Caption = !narrow && Draw.MeasureText(edit, _detailsToggle.CaptionFont, 0f).Width <= P(166) ? edit : "Detalhes";
                _tips.SetToolTip(_detailsToggle, edit);
                int tw = Math.Max(P(96), _detailsToggle.NaturalWidth);
                _detailsToggle.Bounds = new Rectangle(right - tw, y, tw, bh);
                right = _detailsToggle.Left - P(6);
                if (_flow != null && right >= _map.ZoomWidth + P(54))
                {
                    showStagePreview = true;
                    _stagePreview.Bounds = new Rectangle(right - P(30), y, P(30), bh);
                    right = _stagePreview.Left - P(6);
                }
            }
            _stagePreview.Visible = showStagePreview;
            _map.HeadRight = Math.Max(0, _map.Width - P(4) - right);
            int zoomLeft = right - _map.ZoomWidth - P(8);
            IconButton lead = _flow == null ? null : _rec != null ? _recButton : _record;
            if (lead != null)
            {
                string clock = _rec != null ? MainForm.TakeClock(_rec.DurationMs) : "";
                lead.Caption = narrow ? "" : _rec != null ? "Gravação " + clock : "Gravar uma rodada";
                _tips.SetToolTip(lead, _rec != null ? "Gravação de " + clock + DayText(_rec) + ": abrir, ou gravar outra rodada"
                                                    : "Gravar uma rodada: as fotos dela viram as imagens das reações");
                int lw = narrow ? P(30) : Math.Max(P(110), lead.NaturalWidth);
                lead.Bounds = new Rectangle(x, y, lw, bh);
                lead.Visible = lead.Right <= zoomLeft;
                if (lead.Visible) x = lead.Right + P(6);
            }
            _mapMode.Bounds = new Rectangle(x, y, _mapMode.Width, bh);
            _mapMode.Visible = _flow != null && _mapMode.Right <= zoomLeft;
            int startRight = _mapMode.Visible ? _mapMode.Right : x > P(8) ? x - P(6) : 0;
            int reserve = startRight > 0 ? startRight - P(8) : 0;
            if (_map.HeadReserve != reserve) _map.HeadReserve = reserve;
            foreach (Control c in new Control[] { _record, _recButton, _mapMode, _mapExpand, _detailsToggle }) c.BringToFront();
            _map.Invalidate();
        }

        // The width a button asks in its own font (WidthForIconAndCaption
        // measures a bigger one): the icon, its gap and the whole caption.
        private static int Natural(IconButton b)
        {
            return b.NaturalWidth;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { DropEditor(false); _images.Clear(); _photos.Clear(); _tips.Dispose(); if (_moreMenu != null) _moreMenu.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
