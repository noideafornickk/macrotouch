using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: the preview, on the page's own map. The place the flow is in is
    // marked there, the panel lists the screens it looks for, and a click on
    // one of them, in either, is that screen appearing: the flow goes on. Only
    // saved data: nothing runs, nothing goes to the game, and while it is on
    // the keys that start something wait (FlowTakesPlayKey).
    internal partial class FlowsPage
    {
        private FlowPreviewSession _walk;          // null: not in it
        private bool _walkSteps;                   // the macro's steps in place of the screens
        private bool _walkFolded;                  // the panel was folded before it
        private FlowMap.Viewport _walkView;        // the map lying down, as it was before it
        // Where it stopped to change something ("Voltar à prévia"): the screens
        // followed until there, or only the place when they are too many.
        private List<string> _walkWay;
        private string _walkWayAt, _walkWayPath;

        private readonly ScrollHost _walkBody = new ScrollHost();
        private readonly WalkCard _walkCard = new WalkCard();
        private readonly LinesView _walkLines = new LinesView { AccessibleName = "Passos do macro" };
        private readonly Divider _walkLine = new Divider();
        private readonly IconButton _walkBack = new IconButton { Icon = Icons.Left, Caption = "Voltar uma tela", Role = ButtonRole.Neutral, CaptionFont = Fonts.SmallBold, Inset = 9, Middle = true };
        private readonly IconButton _walkStart = new IconButton { Caption = "Do começo", Role = ButtonRole.Neutral, CaptionFont = Fonts.SmallBold, Inset = 9, Middle = true, AccessibleName = "Prévia do começo" };
        private readonly IconButton _walkLeave = new IconButton { Icon = Icons.Close, Caption = "Sair da prévia", Hint = "Esc", HintBox = true, Role = ButtonRole.Accent, CaptionFont = Fonts.Control, Inset = 13, AccessibleName = "Sair da prévia" };

        internal bool Previewing { get { return _walk != null; } }
        // For the tests.
        internal FlowPreviewSession PreviewSession { get { return _walk; } }
        internal WalkCard PreviewCard { get { return _walkCard; } }

        private bool ReturningToPreview { get { return _walkWayPath != null && Same(_walkWayPath, _flowPath); } }

        private void InitializePreview()
        {
            Content.Controls.Add(_walkLeave);
            _walkBody.Content.Controls.Add(_walkCard);
            foreach (Control c in new Control[] { _walkBody, _walkLines, _walkLine, _walkBack, _walkStart }) { c.Visible = false; _pane.Controls.Add(c); }
            _walkLeave.Visible = false;
            _walkCard.PictureOf = id => _map.Rows.Find(x => x.Id == id);
            _walkCard.Picked += FollowScreen;
            _walkCard.Refused += FollowScreen;
            _walkBack.Click += delegate { StepBack(); };
            _walkStart.Click += delegate { if (_walk != null && _walk.CanPrevious) { _walk.Restart(); Walked(); } };
            _walkLeave.Click += delegate { ClearPreviewReturn(); EndPreview(true); };
        }

        // ---- in and out ----

        private void DoPreviewFlow() { ShowPreview(false); }
        // Asked from the Biblioteca: never from where an old one stopped.
        internal void PreviewFromStart() { ClearPreviewReturn(); ShowPreview(false); }
        private void PreviewSelection() { ShowPreview(true); }

        // From the start, from where it stopped to change something, or
        // (`selection`) from what is chosen on the map.
        private void ShowPreview(bool selection)
        {
            if (_flow == null || _walk != null || Host.FlowIsRunning(_flowPath) || !ResolveDraft()) return;
            if (Host.FlowIsRunning(_flowPath)) return;
            try
            {
                string path = _flowPath;
                var fresh = Flow.Load(path);
                if (fresh == null) throw new InvalidDataException("O fluxo não pôde ser lido.");
                // Changed outside: the map first shows what the file has now.
                if (FlowEditHistory.Signature(fresh) != FlowEditHistory.Signature(_flow))
                {
                    Refresh(_selectReaction);
                    if (_flow == null || !Same(path, _flowPath)) return;
                }
                if (PreviewFlowForTests != null) { PreviewFlowForTests(fresh); return; }
                if (_renaming) EndRename(true);
                string reaction = selection && CurrentReaction != null ? CurrentReaction.Id : null;
                string place = _selectNode ?? (reaction == null ? "" : _flow.NodeOf(reaction) ?? "");
                var walk = new FlowPreviewSession(fresh, FlowPreviewSession.ResolveLocalMacro);
                string note = "";
                if (selection)
                {
                    walk.OpenSelection(place, reaction);
                    if (walk.NodeId != place) note = FarNote(walk, place, reaction);
                }
                else if (ReturningToPreview)
                {
                    bool whole = _walkWay != null && walk.Replay(_walkWay);
                    if (_walkWay == null) { walk.OpenSelection(_walkWayAt, null); whole = walk.NodeId == _walkWayAt; }
                    if (!whole) note = "O caminho de antes mudou. A prévia voltou para a etapa mais próxima.";
                }
                if (note.Length == 0) note = walk.StartWarning;
                ClearPreviewReturn();
                _picker.Close();
                DropOptions();         // (what it had to apply was asked about)
                bool lying = !_map.Overview;
                _walkView = lying ? _map.CaptureViewport() : null;
                _walkFolded = !_detailsOpen;
                _walk = walk;
                _walkSteps = false;
                _detailsOpen = true;
                // Preview rows (also used by the panel) show the picture
                // the game could use, not necessarily the editor's first.
                FillMap();
                if (lying) _map.Fit();
                Walked();
                if (_map.CanFocus) _map.Focus();
                if (note.Length > 0) Notice(note, false);
            }
            catch (Exception ex) { EndPreview(false); Tell("Não consegui abrir a prévia: " + ex.Message); }
        }

        // It could not get to what was asked for: where it stopped, and why.
        private string FarNote(FlowPreviewSession walk, string place, string reaction)
        {
            var r = reaction == null ? null : _flow.FindReaction(reaction);
            string at = _places.Title(walk.NodeId);
            if (r != null && r.Everywhere && walk.GuidedUnavailable.Length == 0)
                return _flow.DisplayNameOf(r) + " não é olhada na etapa 1. A prévia começou onde ela vale: " + at + ".";
            return "A prévia chegou só até " + at + ". " + walk.GuidedUnavailable;
        }

        // Out of it, on the place it was at (`choose`), or where the page is going.
        private void EndPreview(bool choose)
        {
            if (_walk == null) return;
            string at = _walk.NodeId;
            bool inside = _pane.ContainsFocus || _walkLeave.Focused || _map.ContainsFocus;
            _walk = null;
            _walkSteps = false;
            _map.Walk = null;
            Say(null);
            if (_walkFolded) _detailsOpen = _walkFolded = false;
            if (_flow == null) return;
            FillMap();
            if (_walkView != null) { _map.Fit(); _map.RestoreViewport(_walkView); _walkView = null; }
            if (choose)
            {
                if (at.Length > 0 && _flow.FindNode(at) != null) ChooseNode(at);
                else if (!string.IsNullOrEmpty(_flow.Main)) ChooseMain();
                else ChooseNothing();
            }
            ShowParts();
            Relayout();
            if (choose && inside && _map.CanFocus) _map.Focus();
        }

        // To change something and come back to the same point.
        private string LeavePreviewToEdit()
        {
            string at = _walk.NodeId;
            _walkWay = _walk.Way;
            _walkWayAt = at;
            _walkWayPath = _flowPath;
            _walkFolded = false;       // what is changed is in the panel
            EndPreview(true);
            return at;
        }

        private void ClearPreviewReturn()
        {
            _walkWay = null;
            _walkWayAt = _walkWayPath = null;
        }

        // ---- walking ----

        private FlowPreviewChoice ScreenOf(string id)
        {
            foreach (var c in _walk.GuidedChoices) if (c.Id == id) return c;
            return null;
        }

        // That screen appeared (clicked in the panel or on the map).
        private void FollowScreen(string id)
        {
            if (_walk == null) return;
            var c = ScreenOf(id);
            if (c == null) { Notice(_walk.Stage == FlowPreviewStage.Stopped ? "O fluxo terminou aqui. Volte uma tela ou recomece." : "Essa tela não é olhada nesta etapa.", false); return; }
            if (!c.Enabled) { Notice(c.Name + ": " + WhyNotFollow(c), false); return; }
            if (_walk.GuidedChoose(id) && _walk.GuidedAdvance()) Walked();
        }

        // A place clicked on the map: back to it, to the last time it was there.
        private void BackToPlace(string id)
        {
            if (_walk == null || (id == _walk.NodeId && _walk.Stage != FlowPreviewStage.Stopped)) return;
            var trail = _walk.Trail;
            for (int i = trail.Count - 2; i >= 0; i--)
                if (trail[i].NodeId == id) { if (_walk.BackTo(i)) Walked(); return; }
            Notice("A prévia ainda não chegou aqui. Escolha uma tela que leve até esta etapa.", false);
        }

        private void StepBack() { if (_walk != null && _walk.Previous()) Walked(); }

        // The preview is somewhere else: the map's marks, the panel, the view.
        private void Walked()
        {
            Say(null);
            _walkSteps = false;
            _walkBody.Offset = 0;
            FillMap();              // (the map lying down has no preview: this one takes its place)
            FillWalk();
            ShowParts();
            Relayout();
            _map.RevealWalk();
        }

        private void FillWalk()
        {
            if (_walk == null || _flow == null) return;
            bool ended = _walk.Stage == FlowPreviewStage.Stopped, stuck = _walk.Stage == FlowPreviewStage.Unavailable;
            string at = _walk.NodeId;
            var choices = _walk.GuidedChoices;
            var marks = new MapWalk { At = ended ? null : at };
            var here = new HashSet<string>();
            foreach (var c in choices) { here.Add(c.Id); if (c.Enabled) marks.Can.Add(c.Id); }
            var trail = _walk.Trail;
            foreach (var stop in trail) { marks.Boxes.Add(stop.NodeId); if (stop.ViaId.Length > 0) marks.Rows.Add(stop.ViaId); }
            _map.Walk = marks;
            _map.Invalidate();

            // What just appeared.
            var last = trail.Count > 1 ? trail[trail.Count - 1] : null;
            var came = last == null ? null : _flow.FindReaction(last.ViaId);
            _walkCard.SetSaid(came == null ? "" : _flow.DisplayNameOf(came), came == null ? "" : FlowWords.Does(came) + ". " + FlowWords.After(came, trail[trail.Count - 2].NodeId, _places));

            // Where it is.
            var place = _places.Of(at);
            var node = _flow.FindNode(at);
            bool waits = node != null && node.IsWatch, once = node == null ? _flow.MainOnce : node.Once;
            int wait = node == null ? _flow.MainArriveMs : node.ArriveMs;
            string line = ended ? "Nada mais roda até você apertar Rodar."
                        : stuck ? (string.IsNullOrEmpty(node == null ? _flow.Main : node.Macro) ? "Falta escolher o macro desta etapa." : _walk.GuidedUnavailable)
                        : waits ? "Nada roda até uma delas aparecer."
                        : (wait > 0 && _walk.ContextArrived ? "Espera " + WaitWords(wait) + ". " : "") + (once ? "Roda uma vez e espera." : "Fica repetindo e olhando.");
            _walkCard.SetHere(ended || place == null || place.Watch ? "" : place.Number, waits && !ended, ended ? "O fluxo terminou" : waits ? "Esperando uma tela" : _places.NameOf(at), line, stuck);

            // What may appear there, in the order it looks.
            var screens = new List<WalkScreen>();
            foreach (var c in choices)
            {
                var r = _flow.FindReaction(c.Id);
                if (r == null) continue;
                string twin = _twins.Of(c.Id);
                var other = twin != null && here.Contains(twin) ? _flow.FindReaction(twin) : null;
                screens.Add(new WalkScreen
                {
                    Id = c.Id,
                    Name = _flow.DisplayNameOf(r),
                    Words = (r.StallAfterMinutes > 0 ? "Só depois de " + r.StallAfterMinutes + " min sem nada novo. " : FlowWords.Does(r) + ". ") + FlowWords.After(r, at, _places),
                    Warn = !c.Enabled ? "" : other != null ? "A foto também reconhece " + _flow.DisplayNameOf(other) + "." : _walk.ImageWarning(c.Id),
                    Lacks = c.Enabled ? "" : WhyNotFollow(c)
                });
            }
            var apart = new List<string>();
            foreach (var r in _flow.Reactions) if (r.Everywhere && !FlowWords.IsOff(r) && !here.Contains(r.Id)) apart.Add(_flow.DisplayNameOf(r));
            string foot = ended ? "" : stuck ? "O fluxo não passa daqui sem ele."
                        : screens.Count == 0 ? "Nenhuma tela para olhar aqui."
                        : waits ? "Se nada aparecer, ele continua esperando." : once ? "Se nada aparecer, ele termina o macro e espera." : "Se nada aparecer, ele repete o macro.";
            if (!ended && !stuck && apart.Count > 0) foot += " Não olha aqui: " + JoinE(apart) + ".";
            _walkCard.SetScreens(screens, foot);
            _walkBack.Enabled = _walkStart.Enabled = _walk.CanPrevious;
        }

        private string WhyNotFollow(FlowPreviewChoice c)
        {
            var r = _flow.FindReaction(c.Id);
            string lacks = r == null ? "" : FlowWords.Lacks(r);
            return (lacks.Length > 0 ? lacks + "." : c.Unavailable) + " Edite antes de seguir por ela.";
        }

        // ---- its part of the panel ----

        private void FillPreviewHeader()
        {
            int came = _walk.Trail.Count - 1;
            var macro = _walkSteps ? _walk.GuidedMacro : null;
            bool pick = false;
            foreach (var c in _walk.GuidedChoices) pick |= c.Enabled;
            _detailName = macro != null ? "Passos de " + macro.Name : "Prévia do fluxo";
            _detailSummary = macro != null ? macro.SummaryText : pick ? "Clique na tela que aparecer" : came > 0 ? (came == 1 ? "1 tela até aqui" : came + " telas até aqui") : "Do começo";
            _paneTitle.Text = _detailName;
            _paneSubtitle.Text = _detailSummary;
            _tips.SetToolTip(_paneTitle, _detailName);
            _tips.SetToolTip(_paneSubtitle, _detailSummary);
            _paneBack.Visible = macro != null;
            _paneBack.AccessibleName = "Voltar para a prévia";
            _paneMore.Visible = macro == null;
            _paneMore.AccessibleName = "Mais ações da prévia";
            _detailsToggle.AccessibleName = _detailsOpen ? "Recolher o painel" : "Mostrar o painel da prévia";
            _tips.SetToolTip(_detailsToggle, _detailsOpen ? "Recolher o painel (o mapa fica com a largura toda)" : "Mostrar o painel da prévia");
            _setup.On = false;
        }

        private void ArrangePreviewPane(int y, int w, int h)
        {
            int pad = P(16), bh = P(30), foot = P(54);
            _walkBody.Bounds = new Rectangle(P(1), y, w - P(2), Math.Max(P(40), h - y - foot));
            _walkCard.Bounds = new Rectangle(0, 0, _walkBody.Width, _walkCard.HeightAt(_walkBody.Width));
            _walkCard.Relayout();
            _walkBody.ContentHeight = _walkCard.Height;
            _walkLines.Bounds = new Rectangle(P(1), y, w - P(2), Math.Max(P(40), h - y - P(8)));
            _walkLine.Bounds = new Rectangle(P(1), h - foot + P(1), w - P(2), 1);
            int half = (w - pad * 2 - P(8)) / 2, by = h - pad - bh + P(4);
            _walkBack.Bounds = new Rectangle(pad, by, half, bh);
            _walkStart.Bounds = new Rectangle(pad + half + P(8), by, w - pad * 2 - half - P(8), bh);
        }

        private void OpenPreviewMenu()
        {
            if (_walk == null) return;
            if (_moreMenu != null) _moreMenu.Dispose();
            var menu = _moreMenu = AppMenu.Create(Host.Theme);
            var macro = _walk.GuidedMacro;
            var node = _flow.FindNode(_walk.NodeId);
            bool waits = node != null && node.IsWatch;
            AppMenu.Add(menu, "Ver os passos do macro", Icons.List, delegate { ShowPreviewSteps(true); }, macro != null && macro.Steps.Count > 0).Name = "steps";
            AppMenu.Add(menu, waits ? "Editar esta espera" : "Editar esta etapa", Icons.Pencil, delegate { LeavePreviewToEdit(); }).Name = "edit";
            AppMenu.Add(menu, "Nova reação aqui", Icons.Plus, delegate { DoAddReaction(LeavePreviewToEdit()); }).Name = "add";
            AppMenu.Add(menu, waits ? "Diagnóstico desta espera" : "Diagnóstico desta etapa", Icons.Info, delegate { DiagnosePreview(); }).Name = "diagnose";
            ShowUnder(menu, _paneMore);
        }

        // The steps of the macro that runs there, to read.
        private void ShowPreviewSteps(bool show)
        {
            if (_walk == null) return;
            var macro = _walk.GuidedMacro;
            _walkSteps = show && macro != null;
            if (_walkSteps) _walkLines.Show(macro.Steps);
            ShowParts();
            Relayout();
            if (_walkSteps) { if (_walkLines.CanFocus) _walkLines.Focus(); }
            else if (_map.CanFocus) _map.Focus();
        }

        private void DiagnosePreview()
        {
            try
            {
                string path = _flowPath;
                using (var form = new FlowDiagnosticForm(Host.Theme, Host.Settings, _flow.Clone(), null, _walk.NodeId, delegate { return Host.FlowDiagnosticFor(path); }))
                    form.ShowDialog(Host.Window);
            }
            catch (Exception ex) { Tell("Não consegui abrir o diagnóstico: " + ex.Message); }
        }

        // The keys of the preview; true: taken.
        private bool PreviewKey(Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                if (_walkSteps) ShowPreviewSteps(false);
                else { ClearPreviewReturn(); EndPreview(true); }
                return true;
            }
            if (keyData == Keys.Back) { if (_walkSteps) ShowPreviewSteps(false); else StepBack(); return true; }
            // What changes the flow waits until it is over.
            return keyData == (Keys.Control | Keys.L) || keyData == (Keys.Control | Keys.P) || keyData == (Keys.Control | Keys.Z) ||
                   keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z);
        }

        // For the app: a key that starts something, pressed in the game.
        internal string PreviewKeyWords(string key)
        {
            return (string.IsNullOrEmpty(key) ? "Essa tecla" : "A tecla " + key) + " fica suspensa durante a prévia. Saia dela para rodar.";
        }
    }
}
