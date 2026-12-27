using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: the panel beside the map. It shows what is chosen there, a stage or
    // a reaction, and, with nothing chosen, the flow's own settings: no tabs,
    // since the map already says which of the two it is.
    internal partial class FlowsPage
    {
        private readonly Card _pane = new Card();
        private readonly TextLabel _paneTitle = new TextLabel { Font = Fonts.Heading, Ellipsis = true };
        private readonly TextLabel _paneSubtitle = new TextLabel { Font = Fonts.Small, Muted = true, Tag = "muted", Ellipsis = true };
        // Back from the reaction's second page; what is done with the item; and
        // folding, which sits at the map's foot while folded.
        private readonly IconButton _paneBack = new IconButton { Icon = Icons.Left, Role = ButtonRole.Ghost, AccessibleName = "Voltar" };
        private readonly IconButton _paneMore = new IconButton { Icon = Icons.More, Role = ButtonRole.Ghost, AccessibleName = "Mais ações" };
        private readonly IconButton _detailsToggle = new IconButton { Icon = Icons.PanelRight, Role = ButtonRole.Ghost, CaptionFont = Fonts.SmallBold, Inset = 8, CornerRadius = 7 };
        private readonly PaneGrip _grip = new PaneGrip();
        private readonly ScrollHost _detailBody = new ScrollHost();
        private readonly ReactionCard _card = new ReactionCard();
        private readonly NodeCard _nodeCard = new NodeCard();   // 3.5: a stage's macro, chosen on the map
        private bool _detailsOpen = true, _paneBottom;
        // What the panel's heading says of the selection (also its tooltip).
        private string _detailName = "", _detailSummary = "";

        // The flow's own settings.
        private readonly ScrollHost _runBody = new ScrollHost();
        private readonly NoteBox _noMain = new NoteBox { Warn = true, Text = "Falta o macro que começa o fluxo.", Way = "Escolher" };
        private readonly TextLabel _loopCap = PaneCap("Até quando");
        private readonly Segmented _loop = new Segmented { Fill = true, ArrowsMove = true };
        private readonly Stepper _minutes = new Stepper { Minimum = 1, Maximum = 100000, Suffix = " min" };
        private readonly SettingLine _minutesLine;
        private readonly KeyLine _keyLine = new KeyLine();
        // 3.5.20: the keys and clicks on the screen while a flow runs (Janela's
        // "Ao rodar ou testar um fluxo", the same choice).
        private readonly ToggleSwitch _keysOn = new ToggleSwitch();
        private readonly SettingLine _keysLine;
        private readonly Stepper _recoveries = new Stepper { Minimum = 1, Maximum = 5, Increment = 1, Suffix = " vezes" };
        private readonly SettingLine _recoveriesLine;
        private readonly Divider _runLine1 = new Divider(), _runLine2 = new Divider();
        private readonly TextLabel _photosCap = PaneCap("Fotos da rodada");
        private readonly TextLabel _photosNote = new TextLabel { Font = Fonts.Small, Muted = true, Tag = "muted", TextAlign = ContentAlignment.MiddleRight };
        private readonly ThumbStrip _photosStrip = new ThumbStrip { AccessibleName = "Abrir as fotos da rodada" };
        private string _stripOf = "";                          // the round its photos are of
        private readonly IconButton _paneOpen = new IconButton { Icon = Icons.Film, Caption = "Abrir", Role = ButtonRole.Neutral, CaptionFont = Fonts.SmallBold, Middle = true, AccessibleName = "Abrir as fotos da rodada" };
        private readonly IconButton _paneRecord = new IconButton { Role = ButtonRole.Neutral, CaptionFont = Fonts.SmallBold, Middle = true };
        private readonly MoreRow _diagnoseFlow = new MoreRow { Icon = Icons.Info, Caption = "Diagnóstico", Hint = "o que ele olha e o que já viu" };

        private static TextLabel PaneCap(string text) { return new TextLabel { Text = text, Font = Fonts.Eyebrow, Muted = true, Tag = "muted" }; }

        private void InitializePanel()
        {
            foreach (Control c in new Control[] { _paneBack, _paneTitle, _paneSubtitle, _paneMore, _detailsToggle, _detailBody, _runBody }) _pane.Controls.Add(c);
            foreach (Control c in new Control[] { _noMain, _loopCap, _loop, _minutesLine, _runLine1, _keyLine, _keysLine, _recoveriesLine, _runLine2, _photosCap, _photosNote, _photosStrip, _paneOpen, _paneRecord, _diagnoseFlow })
                _runBody.Content.Controls.Add(c);
            _card.Bare = _nodeCard.Bare = true;   // the panel is their paper
            _detailBody.Content.Controls.Add(_card);
            _detailBody.Content.Controls.Add(_nodeCard);
            _nodeCard.Visible = false;
            _loop.SetItems("Até eu parar", "Por um tempo");
            _loop.AccessibleName = "Até quando o fluxo roda";
            _tips.SetToolTip(_grip, "Arraste para mudar a largura do painel");
            _tips.SetToolTip(_paneMore, "Mais ações");
            _tips.SetToolTip(_paneBack, "Voltar");
            _paneBack.Click += delegate { if (_walk != null) ShowPreviewSteps(false); else LeaveOptions(); };
            _paneMore.Click += delegate
            {
                if (_walk != null) { OpenPreviewMenu(); return; }
                if (!ResolveDraft()) return;
                if (CurrentReaction != null) _card.OpenMoreMenu();
                else _nodeCard.OpenMoreMenu();
            };
            _detailsToggle.Click += delegate { ToggleDetails(); };
            _grip.Dragged += delegate(int width) { ResizePane(width, false); };
            _grip.Released += delegate { ResizePane(_pane.Width, true); };

            // The flow's settings.
            _noMain.Click += delegate { OpenMainList(); };
            _loop.SelectedIndexChanged += delegate { if (!_syncing) ChangeLoop(); };
            _minutes.ValueChanged += delegate { if (!_syncing) ChangeLoop(); };
            _recoveries.ValueChanged += delegate { if (!_syncing && _flow != null && _flow.ActiveGuardUsed) ChangeRecoveries(); };
            _keyLine.Change.Click += delegate { Host.GoTo("teclas"); };
            _keysLine.SetWay("Tamanho e lugar", "Tamanho e lugar das teclas e cliques na tela");
            _keysLine.Way.Click += delegate { Host.ShowKeyboardSettings(); };
            _keysOn.CheckedChanged += delegate { if (!_syncing) ChangeKeysOverlay(); };
            _photosStrip.Click += delegate { DoOpenRecording(null); };
            _paneOpen.Click += delegate { DoOpenRecording(null); };
            _paneRecord.Click += delegate { DoRecord(); };
            _diagnoseFlow.Click += delegate { DoDiagnoseFlow(); };

            // A stage.
            _nodeCard.MoreAnchor = _paneMore;
            _nodeCard.PictureOf = id => _map.Rows.Find(x => x.Id == id);
            _nodeCard.SwapClicked += delegate { if (MainShown) OpenMainList(); else OpenNodeList(); };
            _nodeCard.WatchClicked += delegate { SetNodeMacro(_selectNode, true, ""); };
            _nodeCard.EditClicked += delegate { if (MainShown) DoEditMainSteps(); else DoEditNodeSteps(); };
            _nodeCard.RecordClicked += delegate { if (MainShown) DoRecordForBranch("main", ""); else DoRecordForBranch("node", _selectNode); };
            _nodeCard.AddClicked += delegate { DoAddReaction(MainShown ? "" : _selectNode); };

            _nodeCard.NextStageClicked += delegate { if (_flow != null) DoNextStage(MainShown ? "" : _selectNode, null); };
            _nodeCard.WaitChanged += ChangeWait;               // 3.5.3
            _nodeCard.OnceChanged += ChangeOnce;               // 3.5.5
            _nodeCard.GlobalToggled += ChangeGlobalHere;       // 3.5.9
            _nodeCard.LookClicked += delegate(string id) { ChooseReaction(id); _map.RevealChosen(); };
            _nodeCard.LookRaised += delegate(string id) { MoveReaction(id, -1, null); };
            _nodeCard.RemoveClicked += delegate { DoRemoveBranch(); };
            _nodeCard.PreviewClicked += PreviewSelection;
            _nodeCard.PrepareClicked += EditFlowVisualReference;
            _nodeCard.Told += Tell;

            // A reaction.
            _card.MoreAnchor = _paneMore;
            _card.PickClicked += delegate { DoPick(false); };
            _card.PointsClicked += delegate { DoPick(true); };
            _card.LiveClicked += delegate { DoCaptureLive(false); };
            _card.LivePointsClicked += delegate { DoCaptureLive(false, true); };
            _card.MoreClicked += delegate { DoAddPhoto(); };
            _card.DropImageClicked += delegate { DoDropImage(); };
            _card.TestClicked += delegate { DoTestPicture(); };
            _card.MinScoreChosen += ChangeMinScore;            // 3.5.15
            _card.ActChosen += delegate(string act) { ChangeAct(act); };
            _card.ThenChosen += delegate(string then) { ChangeThen(then); };
            _card.EditMacroClicked += delegate { DoEditActSteps(); };
            _card.FirstClicked += delegate { if (CurrentReaction != null) MoveReaction(CurrentReaction.Id, int.MinValue, CurrentReaction.Id); };
            _card.ToggleClicked += delegate { if (CurrentReaction != null) ChangeCardReaction(CurrentReaction.Id, x => x.Off = !x.Off); };
            _card.LineEndClicked += delegate { DoToLineEnd(); };   // 3.5.5
            _card.RemoveClicked += delegate { DoRemoveReaction(); };
            _card.AdvancedClicked += delegate { OpenOptions(false); };
            _card.RecoveryClicked += delegate { OpenOptions(true); };
            _card.PreviewClicked += PreviewSelection;
            _card.PrepareClicked += EditFlowVisualReference;
            _card.Told += Tell;
        }

        // ---- its heading ----

        // Nothing chosen on the map: the panel is the flow's own settings.
        private bool NothingChosen { get { return _flow != null && !MainShown && CurrentNode == null && CurrentReaction == null; } }

        // What is chosen, said once: its name and where it is.
        private void FillPaneHeader()
        {
            if (_flow == null) return;
            if (_walk != null) { FillPreviewHeader(); return; }
            var node = CurrentNode;
            var r = CurrentReaction;
            bool options = _options != null, item = true;
            if (MainShown || node != null)
            {
                string id = node == null ? "" : node.Id;
                var place = _places.Of(id);
                bool empty = node != null && !node.IsWatch && string.IsNullOrEmpty(node.Macro);
                string via = place == null ? "" : _places.ViaName(place);
                _detailName = empty ? "Falta o macro" : _places.NameOf(id);
                _detailSummary = node == null ? "Etapa 1 · o fluxo começa aqui"
                               : node.IsWatch ? "Depois de " + via : "Etapa " + _places.NumberOf(id) + " · depois de " + via;
            }
            else if (r != null)
            {
                string name = _flow.DisplayNameOf(r);
                bool deep = options && _options.Recovery;
                _detailName = deep ? "Recuperar se travar" : name;
                _detailSummary = deep ? name : options ? "Mais opções" : r.Everywhere ? "Vale em qualquer etapa" : _places.Title(_flow.NodeOf(r.Id) ?? "");
            }
            else { _detailName = _flowName; _detailSummary = "Ajustes do fluxo inteiro"; item = false; }
            _paneTitle.Text = _detailName;
            _paneSubtitle.Text = _detailSummary;
            _tips.SetToolTip(_paneTitle, _detailName);
            _tips.SetToolTip(_paneSubtitle, _detailSummary);
            _paneBack.Visible = options;
            _paneBack.AccessibleName = options && _options.Recovery ? "Voltar para Mais opções" : "Voltar para a reação";
            _paneMore.Visible = item;
            _paneMore.AccessibleName = "Mais ações de " + _detailName;
            _detailsToggle.AccessibleName = _detailsOpen ? "Recolher o painel" : "Mostrar o painel: " + _detailName;
            _tips.SetToolTip(_detailsToggle, _detailsOpen ? "Recolher o painel (o mapa fica com a largura toda)" : "Mostrar o painel: " + _detailName);
            _setup.On = _detailsOpen && !item;
        }

        // ---- the flow's own settings ----

        // "Ajustes": what the panel shows with nothing chosen on the map.
        private void ShowSettings()
        {
            if (_flow == null) return;
            if (!NothingChosen) ChooseNothing();       // asks about a draft first
            if (NothingChosen && !_detailsOpen) ChangeWorkspaceLayout(delegate { _detailsOpen = true; });
        }

        private void FillSettings()
        {
            bool time = _flow.LoopMode == "time";
            _noMain.Visible = _main == null;
            _noMain.Text = string.IsNullOrEmpty(_flow.Main) ? "Falta o macro que começa o fluxo." : "O macro que começa o fluxo não está mais na Biblioteca.";
            _noMain.Way = string.IsNullOrEmpty(_flow.Main) ? "Escolher" : "Escolher outro";
            _minutesLine.Visible = time;
            _recoveriesLine.Visible = _flow.ActiveGuardUsed;
            _keyLine.Key = Host.FlowPlayKeyText ?? "";
            _keysOn.Checked = Host.Settings.KeysOverlayPlay;   // its handler: no change, no save
            bool photos = _rec != null && _rec.Shots.Count > 0;
            _photosNote.Text = !photos ? "" : (_rec.Shots.Count == 1 ? "1 foto" : _rec.Shots.Count + " fotos") + DayWords(_rec);
            _photosNote.Visible = _photosStrip.Visible = photos;
            _paneOpen.Visible = _rec != null;
            _paneRecord.Icon = _rec == null ? Icons.Film : "";
            _paneRecord.Caption = _rec == null ? "Fotografar uma rodada" : "Fotografar outra";
            _paneRecord.AccessibleName = _rec == null ? "Fotografar uma rodada" : "Fotografar outra rodada";
            FillStrip(photos);
        }

        // Five of the round's photos, from its start to its end (read again
        // only when the round is another).
        private void FillStrip(bool photos)
        {
            string of = photos ? _rec.Id + "|" + _rec.Shots.Count : "";
            if (_stripOf == of) return;
            _stripOf = of;
            var pics = new List<Bitmap>();
            int n = photos ? Math.Min(ThumbStrip.Most, _rec.Shots.Count) : 0;
            for (int i = 0; i < n; i++)
                try { pics.Add(_rec.LoadThumb(n == 1 ? 0 : (int)Math.Round(i * (_rec.Shots.Count - 1) / (double)(n - 1)))); } catch { }
            _photosStrip.Show(pics);
        }

        // " · hoje", " · ontem", " · 12/12".
        private static string DayWords(RoundRecording r)
        {
            DateTime t;
            if (!RoundRecording.TryParseTime(r.Started, out t)) return "";
            int days = (DateTime.Today - t.Date).Days;
            return " · " + (days == 0 ? "hoje" : days == 1 ? "ontem" : t.ToString(t.Year == DateTime.Today.Year ? "dd/MM" : "dd/MM/yyyy"));
        }

        private void ChangeKeysOverlay()
        {
            if (Host.Settings.KeysOverlayPlay == _keysOn.Checked) return;
            Host.Settings.KeysOverlayPlay = _keysOn.Checked;
            string error;
            if (!Host.SaveSettings(out error)) Notice("Não consegui salvar esta escolha: " + error.TrimEnd('.') + ". Ela vale até fechar o aplicativo.", false);
            Host.KeysOverlayChanged();
        }

        private void ArrangeSettings()
        {
            int pad = P(16), w = Math.Max(P(160), _runBody.Width - pad * 2), y = 0, gap = P(13);
            Action<SettingLine> row = delegate(SettingLine l) { int h = l.HeightAt(w); l.Bounds = new Rectangle(pad, y, w, h); y += h + gap; };
            if (_noMain.Visible) { int h = _noMain.HeightFor(w); _noMain.Bounds = new Rectangle(pad, y, w, h); y += h + gap; }
            _loopCap.Bounds = new Rectangle(pad, y, w, P(16));
            _loop.Bounds = new Rectangle(pad, y + P(22), w, P(34));
            y += P(22) + P(34);
            if (_minutesLine.Visible) { y += P(7); int h = _minutesLine.HeightAt(w); _minutesLine.Bounds = new Rectangle(pad, y, w, h); y += h; }
            y += gap;
            _runLine1.Bounds = new Rectangle(pad, y, w, 1);
            y += 1 + gap;
            int kh = _keyLine.HeightAt(w);
            _keyLine.Bounds = new Rectangle(pad, y, w, kh);
            y += kh + P(8);
            row(_keysLine);
            if (_recoveriesLine.Visible) row(_recoveriesLine);
            _runLine2.Bounds = new Rectangle(pad, y, w, 1);
            y += 1 + gap;
            _photosCap.Bounds = new Rectangle(pad, y, w / 2, P(16));
            _photosNote.Bounds = new Rectangle(pad + w / 2, y, w - w / 2, P(16));
            y += P(24);
            if (_photosStrip.Visible) { _photosStrip.Bounds = new Rectangle(pad, y, w, P(32)); y += P(32) + P(8); }
            int half = (w - P(6)) / 2, bh = P(30);
            if (_paneOpen.Visible) { _paneOpen.Bounds = new Rectangle(pad, y, half, bh); _paneRecord.Bounds = new Rectangle(pad + w - half, y, half, bh); }
            else _paneRecord.Bounds = new Rectangle(pad, y, w, bh);
            y += bh + gap;
            // At the panel's foot, or after the rest when there is no room.
            int o = P(MoreRow.Outset), dh = _diagnoseFlow.HeightNow;
            _diagnoseFlow.Bounds = new Rectangle(pad - o, Math.Max(y, _runBody.Height - dh - P(2)), w + o * 2, dh);
            _runBody.ContentHeight = y + dh + P(2);
        }

        // ---- what a stage looks for ----

        // In the order it does: the ones that count in any stage, then its own.
        private List<StageLook> LooksOf(string nodeId)
        {
            var list = new List<StageLook>();
            var node = string.IsNullOrEmpty(nodeId) ? null : _flow.FindNode(nodeId);
            bool recovery = FlowScope.InRecovery(_flow, nodeId), waits = node != null && node.IsWatch, before = false;
            var skips = node == null ? _flow.MainSkipGlobals : node.SkipGlobals;
            foreach (var g in _flow.Reactions)
            {
                // Not inside the way one of them opens: the run does not look for it there.
                if (!g.Everywhere || Flow.InBranchOf(g, nodeId ?? "")) continue;
                bool off = FlowWords.IsOff(g), here = skips == null || !skips.Contains(g.Id);
                string left = off ? "" : FlowWords.LeftOut(g);
                list.Add(new StageLook
                {
                    Id = g.Id, Name = _flow.DisplayNameOf(g), Global = true, On = here && !off && !recovery, CanRise = before,
                    Line = recovery ? "Suspensa na recuperação" : off ? "Desligada" : !here ? "Não olha nesta etapa" : left.Length > 0 ? left : "Em qualquer etapa",
                    Alert = !recovery && here && left.Length > 0,
                    Locked = recovery ? "Durante a recuperação, as reações gerais ficam suspensas." : off ? "Ela está desligada em todas as etapas." : ""
                });
                before = true;
            }
            before = false;
            foreach (var r in node == null ? _flow.Reactions : node.Reactions)
            {
                if (r.Everywhere) continue;
                string left = FlowWords.IsOff(r) ? "" : FlowWords.LeftOut(r);
                bool on = left.Length == 0 && !FlowWords.IsOff(r) && r.StallAfterMinutes == 0 && FlowPlaces.Opens(r) && !r.Next.IsWatch;
                list.Add(new StageLook
                {
                    Id = r.Id, Name = _flow.DisplayNameOf(r), CanRise = before, Alert = left.Length > 0,
                    Line = on ? "Passa para a etapa " + _places.NumberOf(r.Next.Id) : FlowWords.Line(r, waits, _places)
                });
                before = true;
            }
            return list;
        }

        // ---- Mais opções: what a reaction has besides its card, as a draft ----

        private ReactionOptions _options;
        private string _optionsFlow;

        private void DoEditReaction() { OpenOptions(false); }

        private void OpenOptions(bool recovery)
        {
            var r = CurrentReaction;
            if (r == null) return;
            if (_options == null && EditReactionForTests != null)
            {
                var made = EditReactionForTests(Clone(r));
                string note;
                if (made != null && ApplyReactionEdit(made, r, 0, out note)) { Refresh(r.Id); if (note != null) Tell(note); }
                return;
            }
            if (_options != null && _options.ReactionId != r.Id) { if (!ResolveDraft()) return; DropOptions(); }
            if (_options == null)
            {
                _optionsFlow = _flowPath;
                _options = new ReactionOptions(r, PlaceOf(r), _flow.MaxRecoveries, _main == null || _main.IsDesktop,
                                               x => _flow == null ? x.Name ?? "" : _flow.DisplayNameOf(x), id => _map.Rows.Find(x => x.Id == id));
                _options.Accepted += ApplyOptions;
                _options.Told += Tell;
                // (The key that runs the flow waits while there is something to apply.)
                _options.Changed += RefreshFlowShortcut;
                _options.PageChanged += delegate { ShowParts(); Relayout(); };
                _options.SuitClicked += SuitRecovery;
                _options.OffClicked += TurnRecoveryOff;
                _options.WayClicked += delegate { TeachRecovery(false); };
                _options.StartClicked += delegate { TeachRecovery(true); };
                _pane.Controls.Add(_options);
                Host.Theme.Apply(_options);
            }
            _options.Recovery = recovery;
            ChangeWorkspaceLayout(delegate { _detailsOpen = true; });
            _options.Focus();
        }

        // ‹: from Recuperar to Mais opções, and from there to the reaction.
        private void LeaveOptions()
        {
            if (_options == null) return;
            if (_options.Recovery) { _options.Recovery = false; return; }
            if (!ResolveDraft()) return;
            DropOptions();
            ChangeWorkspaceLayout(delegate { });
        }

        private void DropOptions()
        {
            if (_options == null) return;
            var old = _options;
            _options = null;
            _optionsFlow = null;
            _pane.Controls.Remove(old);
            old.Dispose();
        }

        private void ApplyOptions(Reaction made, int most)
        {
            if (_options == null) return;
            if (!Same(_optionsFlow, _flowPath)) { Tell("O fluxo mudou. Cancele e abra Mais opções outra vez."); return; }
            string id = _options.ReactionId, note;
            if (!ApplyReactionEdit(made, _options.Before, most, out note)) return;
            Refresh(id);
            if (note != null) Tell(note);
        }

        // Folding the panel never discards the draft. Leaving its item or the
        // page is explicit; a refused Aplicar keeps the draft and the file.
        private bool ResolveDraft()
        {
            if (_options == null) return true;
            _options.CommitEdits();
            if (!_options.HasChanges) return true;
            bool pending = _options.NeedsActivation;
            int answer = Host.Ask(new ChoiceSpec
            {
                Context = AskContext,
                Title = pending ? "Revisar a recuperação antes de sair?" : "Aplicar o que você mudou?",
                ObjectName = string.IsNullOrEmpty(_options.Working.Name) ? "Reação" : _options.Working.Name,
                ObjectIcon = Icons.Pencil,
                Message = pending ? "A recuperação ainda é um rascunho. Para usá-la, confira as telas e clique em Ligar."
                                  : "Você mudou algo em Mais opções e ainda não aplicou. Sair daqui sem aplicar descarta a mudança.",
                Buttons = new[] { "Continuar editando", "Descartar", pending ? "Revisar" : "Aplicar" },
                Roles = new[] { ButtonRole.Neutral, ButtonRole.Neutral, ButtonRole.Accent }
            });
            if (answer == 2 && !pending) { _options.Apply(); return _options == null || !_options.HasChanges; }
            if (answer == 1) { _options.Discard(); return true; }
            if (answer == 2) _options.Recovery = true;
            if (!_detailsOpen) ChangeWorkspaceLayout(delegate { _detailsOpen = true; });
            return false;
        }

        private string AskContext { get { return "Fluxos" + (_flow != null && !string.IsNullOrEmpty(_flow.Name) ? " · " + _flow.Name : ""); } }

        // ---- Recuperar se travar: shown as screens, one at a time ----

        // It does something else now: it only looks, and waits for the next
        // screen. What came after it stays, in that wait.
        private void SuitRecovery()
        {
            var r = _options == null ? null : _options.Working;
            if (r == null) return;
            string full = r.Next == null ? CannotBranch(r.Id) : null;
            if (full != null) { Tell(full); return; }
            _options.PrepareRecovery();
        }

        private void TurnRecoveryOff()
        {
            var r = CurrentReaction;
            if (r == null || r.StallAfterMinutes <= 0) return;
            string id = r.Id;
            ChangeCardReaction(id, delegate(Reaction x) { x.StallAfterMinutes = -1; x.Off = true; });
            var now = _flow == null ? null : _flow.FindReaction(id);
            if (now != null && now.StallAfterMinutes < 0) Notice("Recuperação desligada. As telas ensinadas continuam no fluxo.", true);
        }

        // One more screen of the recovery: one to close on the way (a click),
        // or the one that says it is back (looked at, never clicked).
        private void TeachRecovery(bool start)
        {
            var r = _options == null ? null : _options.Working;
            if (r == null || r.Next == null || !r.Next.IsWatch || NeedsMain()) return;
            var draft = TeachingFlow(r.Next.Id);
            if (draft == null) { Tell("O caminho mudou. Abra a recuperação outra vez."); return; }
            string why = CannotAddTo(draft, r.Next.Id);
            if (why != null) { Tell(why); return; }
            _stageHad = null;
            AddFromPhoto(r.Next.Id, false, null, false, start ? "start" : "way");
        }

        // A new wait can exist only in the panel. Give both sources a private
        // view including that wait, never a temporary change to the live flow.
        private Flow TeachingFlow(string nodeId)
        {
            if (_flow == null || _options == null || !_options.Recovery || !Same(_optionsFlow, _flowPath)) return null;
            var r = _options.Working;
            if (r.Next == null || !r.Next.IsWatch || r.Next.Id != nodeId) return null;
            var copy = _flow.Clone();
            var list = copy.ReactionsOf(copy.NodeOf(r.Id));
            int index = list == null ? -1 : list.FindIndex(x => x.Id == r.Id);
            if (index < 0 || !Same(list[index], _options.Before)) return null;
            list[index] = Clone(r);
            return copy;
        }

        private string KeepScreen(string nodeId, Reaction screen)
        {
            var draft = TeachingFlow(nodeId);
            if (draft == null) return "O caminho mudou. Abra a recuperação outra vez.";
            string why = CannotAddTo(draft, nodeId) ?? Flow.RecoveryRule(screen);
            if (why != null) return why;
            var r = draft.ReactionInto(nodeId);
            if (screen.Then == "back")
                foreach (var a in r.Images) foreach (var b in screen.Images)
                    if (Flow.SameCut(a, b)) return "Escolha uma tela do começo diferente da tela em que o jogo trava.";
            // Every taught screen belongs to the same wait, in either order.
            r.Next.Reactions.Add(screen);
            why = Fits(draft);
            if (why != null) return why;
            _options.AddScreen(screen);
            return null;
        }

        internal void BindTeaching(RecordingViewer viewer, string path, string target)
        {
            var options = _options;
            if (options == null || !Same(path, _flowPath) || options.Working.Next == null) return;
            string nodeId = options.Working.Next.Id;
            if (target != RecordingViewer.NewTarget + RecordingViewer.WayTarget + nodeId &&
                target != RecordingViewer.NewTarget + RecordingViewer.StartTarget + nodeId) return;
            var draft = TeachingFlow(nodeId);
            if (draft == null) return;
            viewer.UseTeachingDraft(draft, delegate(Reaction screen)
            {
                if (_options != options || !Same(path, _flowPath)) return "A edição da recuperação terminou.";
                return KeepScreen(nodeId, screen);
            });
        }

        // ---- Testar foto: looks for it in the game now, without a click ----

        private bool _testing;

        private void DoTestPicture()
        {
            var r = CurrentReaction;
            if (r == null || !r.HasImage || _testing || NeedsMain()) return;
            string why;
            var view = Host.GameViewOf(_flow.Main, out why);
            if (view == null) { if (why != null) Tell(why); return; }
            var tested = Clone(r);
            tested.Id = r.Id;
            var testedFlow = _flow;
            Pixels pic;
            Point origin;
            if (view is DesktopGameView)
            {
                bool grabbed = CleanGrab.Grab(view, out pic, out origin);
                if (_flow == testedFlow) ShowTested(tested, grabbed ? pic : null);
                return;
            }
            // The emulator's picture comes over ADB (a few seconds at times):
            // off the window's thread, the window keeps answering.
            _testing = true;
            _card.TestEnabled = false;
            _card.ShowTried(r, "olhando o jogo…", ReactionCard.Tone.Quiet);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                Pixels p = null;
                Point o;
                bool got;
                try { got = view.Grab(out p, out o); } catch { got = false; }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        _testing = false;
                        if (IsDisposed) return;
                        _card.TestEnabled = true;
                        if (_flow != testedFlow)
                        {
                            _card.ShowTried(tested, "", ReactionCard.Tone.Quiet);
                            return;
                        }
                        ShowTested(tested, got ? p : null);
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        private void ShowTested(Reaction r, Pixels pic)
        {
            var now = CurrentReaction;
            if (now == null || now.Id != r.Id || now.SignatureFor("", "") != r.SignatureFor("", "")) return;
            var look = pic == null ? default(LookResult) : Player.LookFor(FlowRunReaction.LookOnly(r), pic, null);
            if (pic == null || look.Unusable)
            {
                _card.ShowTried(now, "", ReactionCard.Tone.Quiet);
                Tell(pic == null ? "Não consegui a imagem do jogo agora. Deixe-o aberto e visível."
                                 : "Não dá para comparar nesta janela: ela está em outro formato. Tire a foto de novo.");
                return;
            }
            _card.ShowTried(now, look.Found ? "Achou agora, " + look.Score + "% parecido" : "Não achou: chegou a " + look.Score + "%",
                            look.Found ? ReactionCard.Tone.Good : ReactionCard.Tone.Warn);
            if (look.Partial) Tell("Algumas fotos dela não puderam ser comparadas nesta janela.");
        }

        // ---- layout ----

        // The least the map keeps beside the panel (design pixels).
        internal const int MinMapWidth = 388;

        // The panel's width: as dragged (Settings.FlowPaneWidth).
        private int PaneWidth(int w)
        {
            int logical = Host.Settings.FlowPaneWidth;
            if (logical <= 0) logical = Settings.FlowPaneDefault;
            return Math.Max(P(260), Math.Min(P(logical), w - P(10) - P(MinMapWidth)));
        }

        // Its heading, then what is chosen: a card that grows with it, the
        // reaction's draft (with a foot of its own) or the flow's settings.
        private void ArrangePane()
        {
            int w = _pane.ClientSize.Width, h = _pane.ClientSize.Height, pad = P(16), top = P(14), side = P(28), right = w - P(14);
            if (_detailsToggle.Parent == _pane)
            {
                _detailsToggle.Caption = "";
                _detailsToggle.Bounds = new Rectangle(right - side, top - P(1), side, side);
                right = _detailsToggle.Left - P(4);
            }
            if (_paneMore.Visible) { _paneMore.Bounds = new Rectangle(right - side, top - P(1), side, side); right = _paneMore.Left - P(4); }
            int x = pad;
            if (_paneBack.Visible) { _paneBack.Bounds = new Rectangle(pad - P(8), top - P(1), side, side); x = _paneBack.Right + P(4); }
            int tw = Math.Max(P(40), right - x);
            _paneTitle.Bounds = new Rectangle(x, top, tw, P(22));
            _paneSubtitle.Bounds = new Rectangle(x, top + P(22), tw, P(17));
            int y = top + P(22) + P(17) + P(8), bodyH = Math.Max(P(40), h - y - P(4));
            _detailBody.Bounds = _runBody.Bounds = new Rectangle(P(1), y, w - P(2), bodyH);
            if (_walk != null) { ArrangePreviewPane(y, w, h); return; }
            if (_options != null) _options.Bounds = new Rectangle(P(1), y, w - P(2), Math.Max(P(40), h - y - P(1)));
            if (CurrentNode != null || MainShown)
            {
                _nodeCard.Bounds = new Rectangle(0, 0, _detailBody.Width, _nodeCard.HeightAt(_detailBody.Width));
                _nodeCard.Relayout();
            }
            else if (CurrentReaction != null)
            {
                _card.Small = SmallPage;
                _card.Room = bodyH;
                _card.Bounds = new Rectangle(0, 0, _detailBody.Width, _card.FullHeightAt(_detailBody.Width));
                _card.Relayout();
            }
            else ArrangeSettings();
            FitDetail();
        }

        // Changing a mode or a switch can wrap a sentence without a layout of
        // the whole page: the panel scrolls as far as its card goes.
        private void FitDetail() { _detailBody.ContentHeight = MainShown || CurrentNode != null ? _nodeCard.Height : _card.Height; }

        // A page the height of the 3.0 window: the panel keeps to what fits it.
        private bool SmallPage { get { return _paneBottom || ClientSize.Height < P(640); } }
    }
}
