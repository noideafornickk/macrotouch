using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.5.15: the Prévia, one look per box. Where the way explored is (its
    // trail: any box of it is a click back), the box now (Agora: how it runs,
    // its steps as ticks, their list on demand), the pictures it waits for as
    // tiles (the recording's photo, the cut, the click, the order the run
    // looks in, a likeness to another screen), and the chosen picture's
    // Quando → Faz → Depois with Seguir. It all fits the window: the old one
    // stacked the same in a list that scrolled, with technical lines and a
    // disclaimer in each part. Only saved data; nothing goes to the game.
    // Editing is a navigation request the page handles after this modal closes.
    public sealed class FlowPreviewForm : ChromeForm
    {
        internal readonly FlowPreviewSession Session;
        internal string EditReactionId { get; private set; }
        internal string AddReactionNodeId { get; private set; }   // "Nova reação aqui", at the end of a way
        internal Action<string, string> InspectRequested = null;
        private readonly PhotoFunc _photoOf;

        private readonly TextLabel _title = new TextLabel { Font = Fonts.Heading, Ellipsis = true };
        private readonly SimBadge _sim = new SimBadge();
        private readonly IconButton _diagnose = new IconButton { Icon = Icons.Info, Caption = "Diagnóstico", Role = ButtonRole.Ghost, CaptionFont = Fonts.Control };
        private readonly TextLabel _notice = new TextLabel { Font = Fonts.Small, Wrap = true, Secondary = true, TextAlign = ContentAlignment.TopLeft };
        private readonly TextLabel _trailCap = new TextLabel { Text = "Caminho", Font = Fonts.Eyebrow, Muted = true };
        private readonly List<TrailChip> _chips = new List<TrailChip>();

        private readonly Card _nowCard = new Card();
        private readonly TextLabel _nowCap = new TextLabel { Text = "Agora", Font = Fonts.Eyebrow, Muted = true };
        private readonly TextLabel _nowName = new TextLabel { Font = Fonts.Heading, Wrap = true, TextAlign = ContentAlignment.TopLeft };
        private readonly TextLabel _nowKind = new TextLabel { Font = Fonts.Small, Muted = true, Wrap = true, TextAlign = ContentAlignment.TopLeft };
        private readonly BadgeRow _nowBadges = new BadgeRow();
        private readonly TickStrip _ticks = new TickStrip();
        private readonly TextLabel _nowSum = new TextLabel { Font = Fonts.Small, Secondary = true, Wrap = true, TextAlign = ContentAlignment.TopLeft };
        private readonly IconButton _stepsButton = new IconButton { Icon = Icons.List, Caption = "Ver passos", Role = ButtonRole.Ghost, CaptionFont = Fonts.Control };
        private readonly Divider _nowLine = new Divider();
        private readonly TextLabel _nowSay = new TextLabel { Font = Fonts.Body, Wrap = true, TextAlign = ContentAlignment.TopLeft };
        private readonly StepsPopover _popover = new StepsPopover();

        private readonly Card _whenCard = new Card();
        private readonly TextLabel _whenTitle = new TextLabel { Text = "Quando aparecer…", Font = Fonts.Caption };
        private readonly TextLabel _whenCount = new TextLabel { Font = Fonts.Small, Muted = true, Ellipsis = true };
        private readonly ScrollHost _tilesHost = new ScrollHost();
        private readonly List<PreviewTile> _tiles = new List<PreviewTile>();
        private readonly EndView _end = new EndView();
        private readonly IconButton _addHere = new IconButton { Icon = Icons.Plus, Caption = "Nova reação aqui", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };

        private readonly Card _strip = new Card();
        private readonly DecisionView _decision = new DecisionView();
        private readonly IconButton _follow = new IconButton { Icon = Icons.Right, Caption = "Seguir", Role = ButtonRole.Accent, CaptionFont = Fonts.Control };
        private readonly IconButton _edit = new IconButton { Icon = Icons.Pencil, Caption = "Editar", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
        private readonly TextLabel _stripEmpty = new TextLabel { Font = Fonts.Body, Muted = true, TextAlign = ContentAlignment.MiddleCenter, Wrap = true };

        private readonly TextLabel _hint = new TextLabel { Font = Fonts.Small, Muted = true, Ellipsis = true };
        private readonly IconButton _close = new IconButton { Caption = "Fechar prévia", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
        private readonly ToolTip _tips = new ToolTip { InitialDelay = 300, AutoPopDelay = 20000 };

        // The recording's photos: decoded once per screen (several reactions
        // are often cut from the same photo), small copies for the tiles.
        private readonly Dictionary<string, Pixels> _photos = new Dictionary<string, Pixels>();
        private readonly Dictionary<string, Bitmap> _tileShots = new Dictionary<string, Bitmap>();
        private readonly Dictionary<string, Bitmap> _crops = new Dictionary<string, Bitmap>();
        private readonly Dictionary<string, List<ReactionLookalike>> _likes = new Dictionary<string, List<ReactionLookalike>>();
        private int _version;
        private bool _ready, _layingOut;
        // What is shown, as this window decided it (Visible answers for the parents too).
        private bool _noticeShown, _ticksShown, _stepsShown, _stepsOpen, _endShown, _addShown, _followShown;
        private readonly ScrollHost _body = new ScrollHost();

        public FlowPreviewForm(Theme theme, Flow flow) : this(theme, null, flow) { }
        public FlowPreviewForm(Theme theme, Settings settings, Flow flow) : this(theme, settings, flow, null) { }
        internal FlowPreviewForm(Theme theme, Settings settings, Flow flow, PhotoFunc photoOf)
            : this(theme, settings, new FlowPreviewSession(flow, FlowPreviewSession.ResolveLocalMacro), photoOf) { }
        internal FlowPreviewForm(Theme theme, Settings settings, FlowPreviewSession session) : this(theme, settings, session, null) { }
        internal FlowPreviewForm(Theme theme, Settings settings, FlowPreviewSession session, PhotoFunc photoOf)
        {
            Session = session;
            _photoOf = photoOf;
            Text = "Prévia do fluxo";
            Bar.Title = "MacroTouch";
            Bar.Subtitle = "Prévia do fluxo";
            Bar.ShowAppDot = true;
            Frosted = true; SmokesOwner = true; AllowMinimize = false;
            ShowInTaskbar = false; KeyPreview = true;
            foreach (Control c in new Control[] { _title, _sim, _diagnose, _notice, _trailCap, _body, _hint, _close })
                Controls.Add(c);
            foreach (Control c in new Control[] { _nowCard, _whenCard, _strip }) _body.Content.Controls.Add(c);
            foreach (Control c in new Control[] { _popover, _nowCap, _nowName, _nowKind, _nowBadges, _ticks, _nowSum, _stepsButton, _nowLine, _nowSay })
                _nowCard.Controls.Add(c);
            foreach (Control c in new Control[] { _whenTitle, _whenCount, _tilesHost, _end }) _whenCard.Controls.Add(c);
            _end.Controls.Add(_addHere);   // inside the end's dashed card, at its foot
            foreach (Control c in new Control[] { _decision, _follow, _edit, _stripEmpty }) _strip.Controls.Add(c);
            _popover.Visible = false;
            _title.Text = Session.Name;
            _diagnose.AccessibleName = "Diagnóstico da etapa e da reação escolhida";
            _follow.AccessibleName = "Seguir para a próxima etapa sem executar";
            _edit.AccessibleName = "Editar a reação escolhida";
            _close.AccessibleName = "Fechar a prévia";
            _stepsButton.AccessibleName = "Ver os passos do macro";
            _tips.SetToolTip(_sim, Session.GuidedRulesText + "\r\n" + Session.RunLimitText);
            _tips.SetToolTip(_ticks, "Um traço por passo: azul, clique; cinza, tecla; amarelo, arrastar");
            _tips.SetToolTip(_follow, "Ver a próxima etapa sem enviar comandos ao jogo");
            _tips.SetToolTip(_edit, "Fechar a prévia e editar esta reação na página");
            _close.Click += delegate { Close(); };
            _diagnose.Click += delegate { if (InspectRequested != null) InspectRequested(Session.ReactionId, Session.NodeId); };
            _stepsButton.Click += delegate { ToggleSteps(); };
            _follow.Click += delegate { Follow(); };
            _edit.Click += delegate
            {
                if (string.IsNullOrEmpty(Session.ReactionId)) return;
                EditReactionId = Session.ReactionId;
                DialogResult = DialogResult.OK;
                Close();
            };
            _addHere.Click += delegate
            {
                AddReactionNodeId = Session.NodeId;
                DialogResult = DialogResult.OK;
                Close();
            };
            ApplyChrome(theme ?? Theme.Preset("Escuro"), settings);
            _ready = true;
            var area = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(Px(880), Math.Max(1, area.Width - Px(32))),
                                  Math.Min(Px(680), Math.Max(1, area.Height - Px(32))));
            MinimumSize = new Size(Math.Min(Px(640), ClientSize.Width), Math.Min(Px(520), ClientSize.Height));
            StartPosition = FormStartPosition.CenterParent;
            DialogPlacement.Track(this);
            Shown += delegate { _diagnose.Visible = InspectRequested != null; PerformLayout(); };
            RefreshView();
        }

        private int Px(int value) { return LogicalToDeviceUnits(value); }
        internal void ReloadView() { RefreshView(); }

        // For the tests: what is on screen now.
        internal IList<PreviewTile> Tiles { get { return _tiles.AsReadOnly(); } }
        internal IList<TrailChip> TrailChips { get { return _chips.AsReadOnly(); } }
        internal IconButton FollowButton { get { return _follow; } }
        internal IconButton EditButton { get { return _edit; } }
        internal IconButton CloseButton { get { return _close; } }
        internal IconButton StepsButton { get { return _stepsButton; } }
        internal IconButton AddHereButton { get { return _addHere; } }
        internal bool StepsShown { get { return _stepsOpen; } }
        internal string StepsText { get { return _popover.Text2; } }
        internal string NowText { get { return _nowName.Text + " | " + _nowKind.Text + " | " + _nowBadges.Text2 + " | " + _nowSum.Text + " | " + _nowSay.Text; } }
        internal string DecisionText { get { return _choiceShown ? _decision.Text2 : ""; } }
        private bool _choiceShown;
        internal string EndText { get { return _endShown ? _end.Text2 : ""; } }
        internal string HintText { get { return _hint.Text; } }
        internal string SimText { get { return _sim.Words; } }
        internal string NoticeText { get { return _noticeShown ? _notice.Text : ""; } }
        internal ScrollHost BodyHost { get { return _body; } }
        internal ScrollHost TilesHost { get { return _tilesHost; } }
        // A finished measure of likeness (the tests wait for it).
        internal bool LikenessReady(string nodeId) { lock (_likes) return _likes.ContainsKey(nodeId ?? ""); }
        internal void Choose(string reactionId) { if (Session.GuidedChoose(reactionId)) ShowChoice(); }
        internal void GoBack(int index) { if (Session.BackTo(index)) { _stepsOpen = false; RefreshView(); } }

        // ---- what is shown ----

        private void RefreshView()
        {
            _version++;
            _stepsOpen = false;
            // The way's step in this box, when nothing is chosen: walking the
            // line is then Seguir, Seguir...
            if (!Session.KeepStageSelection && string.IsNullOrEmpty(Session.ReactionId)) PreselectStep();
            FillTrail();
            FillNow();
            FillTiles();
            ShowChoice();
            StartLikeness();
            PerformLayout();
            Invalidate(true);
        }

        private void PreselectStep()
        {
            foreach (var c in Session.GuidedChoices)
                if (c.Enabled && Session.ChoiceLeads(c.Id) && Session.IsLineStep(c.Id)) { Session.GuidedChoose(c.Id); return; }
        }

        private void FillTrail()
        {
            foreach (var chip in _chips) { Controls.Remove(chip); chip.Dispose(); }
            _chips.Clear();
            var trail = Session.Trail;
            for (int i = 0; i < trail.Count; i++)
            {
                int at = i;
                var chip = new TrailChip { Words = trail[i].Name, Current = i == trail.Count - 1, Lead = i > 0 };
                chip.ApplyTheme(T);
                chip.AccessibleName = (chip.Current ? "Etapa atual: " : "Voltar a ") + trail[i].Name;
                _tips.SetToolTip(chip, i == 0 ? "Começo do fluxo" : "Chegou aqui por " + trail[i].Via);
                if (!chip.Current) chip.Click += delegate { GoBack(at); };
                Controls.Add(chip);
                chip.BringToFront();
                _chips.Add(chip);
            }
        }

        private void FillNow()
        {
            _nowName.Text = Session.ContextName;
            _nowKind.Text = Session.ContextKind;
            var badges = new List<KeyValuePair<string, string>>();
            bool stopped = Session.Stage == FlowPreviewStage.Stopped || Session.Stage == FlowPreviewStage.Unavailable;
            if (!stopped)
            {
                if (Session.ContextIsWatch) badges.Add(new KeyValuePair<string, string>(Icons.Eye, "só espera"));
                else badges.Add(new KeyValuePair<string, string>(Session.ContextOnce ? "" : Icons.Repeat, Session.ContextOnce ? "1× uma vez" : "repete"));
                string wait = Session.ContextWaitText;
                if (wait.Length > 0) badges.Add(new KeyValuePair<string, string>(Icons.Clock, wait));
            }
            _nowBadges.Set(badges);
            var m = Session.GuidedMacro;
            bool steps = m != null && m.Steps.Count > 0 && !stopped;
            _ticks.Kinds = steps ? m.Kinds : "";
            _ticksShown = steps;
            _nowSum.Text = steps ? m.SummaryText : m != null && m.Unavailable.Length > 0 ? m.Unavailable : "";
            _stepsShown = steps;
            _stepsButton.Caption = "Ver passos";
            _nowSay.Text = Session.ContextSay;
            _nowSay.ForeColor = stopped ? T.Warning : T.Text;
            string notice = Session.GuidedNotice ?? "";
            _notice.Text = notice;
            _noticeShown = notice.Length > 0 && !stopped;
            _notice.Visible = _noticeShown;
        }

        private void FillTiles()
        {
            foreach (var t in _tiles) { _tips.SetToolTip(t, null); _tilesHost.Content.Controls.Remove(t); t.Dispose(); }
            _tiles.Clear();
            var choices = Session.GuidedChoices;
            bool stopped = Session.Stage == FlowPreviewStage.Stopped || Session.Stage == FlowPreviewStage.Unavailable;
            int number = 0, rescues = 0, unavailable = 0;
            foreach (var c in choices)
            {
                var r = Session.ReactionOf(c.Id);
                bool rescue = r != null && r.StallAfterMinutes > 0;
                if (!c.Enabled) unavailable++;
                else if (rescue) rescues++;
                else number++;
                var tile = new PreviewTile
                {
                    Id = c.Id, Number = c.Enabled && !rescue ? number : 0, Words = c.Name, Global = c.Global, CanAct = c.Enabled, Unavailable = c.Unavailable,
                    RecoveryMinutes = rescue ? r.StallAfterMinutes : 0,
                    ActKind = r == null ? "" : r.Act, ActText = Session.ChoiceActText(c.Id), DestText = Session.ChoiceDestText(c.Id)
                };
                tile.ApplyTheme(T);
                FillShot(tile, r);
                tile.AccessibleName = c.Name + ". " + c.Detail + ". " + tile.ActText + ", depois " + tile.DestText +
                    (tile.MarkerNote.Length > 0 ? ". " + tile.MarkerNote : "") + (c.Enabled ? "" : ". Indisponível: " + c.Unavailable);
                string id = c.Id;
                tile.Chosen += delegate { Choose(id); };
                tile.MoveFocus += delegate(int step) { MoveTile(id, step); };
                _tilesHost.Content.Controls.Add(tile);
                _tiles.Add(tile);
            }
            int k = choices.Count;
            var counts = new List<string>();
            int disabled = Session.InactiveCount;
            if (number > 0) counts.Add(FlowPreviewSession.Count(number, "ativa", "ativas"));
            if (rescues > 0) counts.Add(FlowPreviewSession.Count(rescues, "recuperação", "recuperações"));
            if (unavailable > 0) counts.Add(FlowPreviewSession.Count(unavailable, "indisponível", "indisponíveis"));
            if (disabled > 0) counts.Add(FlowPreviewSession.Count(disabled, "inativa", "inativas"));
            _whenCount.Text = stopped ? "" : string.Join(" · ", counts);
            _tips.SetToolTip(_whenCount, _whenCount.Text + (number > 1 ? "\r\nOs números indicam a ordem de observação das reações ativas." : ""));
            _endShown = stopped || k == 0;
            _addShown = false;
            if (_endShown)
            {
                if (Session.Stage == FlowPreviewStage.Unavailable) _end.Set("Prévia indisponível neste ponto", Session.GuidedUnavailable, "", true);
                else if (Session.Stage == FlowPreviewStage.Stopped) _end.Set("O fluxo para aqui", Session.GuidedNotice, "", false);
                else
                {
                    string box = Session.ContextName;
                    string body = "Em “" + box + "” " + (disabled > 0 ? "as reações estão inativas." : "não há reações para observar.")
                        + (Session.ContextIsWatch ? " A etapa fica em espera." : Session.ContextOnce
                            ? " O macro roda uma vez e fica em espera." : " O macro continua repetindo.");
                    _end.Set("Fim do caminho", body, disabled > 0
                        ? "Para seguir, ative uma reação que leve a outra etapa ou volte ao começo."
                        : "Para seguir, configure uma reação que leve a outra etapa ou volte ao começo.", true);
                    _addShown = true;
                }
            }
        }

        // The tile's picture: the recording's photo it was cut from, the cut
        // and its clicks on it; without the photo, the cut itself.
        private void FillShot(PreviewTile tile, Reaction r)
        {
            tile.AtTag = "";
            if (r == null || !r.HasImage) return;
            int index = Session.DisplayImage(r);
            var im = r.Images[index];
            var photo = index == 0 ? PhotoOf(r) : null;
            if (photo != null && photo.Width == im.RefW && photo.Height == im.RefH)
            {
                tile.Shot = TileShot(r, photo);
                tile.ShotSize = new Size(photo.Width, photo.Height);
                tile.Cut = new Rectangle(im.X, im.Y, im.W, im.H);
                tile.Clicks.Clear();
                if (r.Act == "clicks" && r.ClickRefW == photo.Width && r.ClickRefH == photo.Height)
                    foreach (var c in r.Clicks) tile.Clicks.Add(new Point(c.X, c.Y));
                tile.AtTag = MainForm.TakeClock(r.SourceMs) + " na gravação";
                tile.FromPhoto = true;
            }
            else
            {
                tile.Shot = CropOf(r);
                tile.ShotSize = tile.Shot == null ? Size.Empty : tile.Shot.Size;
                tile.Cut = Rectangle.Empty;
                if (tile.Shot != null) tile.Clicks.AddRange(FlowPreviewSession.CropPoints(r, index));
                tile.AtTag = index > 0 ? "imagem " + (index + 1) : string.IsNullOrEmpty(r.SourceRecording) ? "capturada no jogo" : "de outra gravação";
                tile.FromPhoto = false;
            }
            if (r.Act == "clicks" && r.Clicks.Count > tile.Clicks.Count)
            {
                int outside = r.Clicks.Count - tile.Clicks.Count;
                tile.MarkerNote = tile.Shot == null || im.RefW != r.ClickRefW || im.RefH != r.ClickRefH
                    ? "Sem referência compatível para os cliques"
                    : FlowPreviewSession.Count(outside, "clique fora", "cliques fora") + " do recorte";
            }
            if (r.Images.Count > 1) tile.AtTag += " · " + r.Images.Count + " imagens";
        }

        private static string PhotoKey(Reaction r) { return (r.SourceRecording ?? "") + "@" + r.SourceMs; }

        private Pixels PhotoOf(Reaction r)
        {
            if (_photoOf == null || r == null || string.IsNullOrEmpty(r.SourceRecording) || r.SourceMs < 0) return null;
            string key = PhotoKey(r);
            Pixels p;
            if (_photos.TryGetValue(key, out p)) return p;
            try { p = _photoOf(r); } catch { p = null; }
            _photos[key] = p;
            return p;
        }

        // A copy of the photo at the tiles' size (the photo itself is kept
        // for the Quando's close-up and the likeness).
        private Bitmap TileShot(Reaction r, Pixels photo)
        {
            string key = PhotoKey(r);
            Bitmap b;
            if (_tileShots.TryGetValue(key, out b)) return b;
            b = null;
            using (var full = photo.ToBitmap())
            {
                int w = Math.Min(full.Width, Px(560)), h = Math.Max(1, (int)Math.Round(full.Height * (w / (double)full.Width)));
                b = new Bitmap(Math.Max(1, w), h);
                using (var g = Graphics.FromImage(b))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(full, new Rectangle(0, 0, b.Width, b.Height));
                }
            }
            _tileShots[key] = b;
            return b;
        }

        private Bitmap CropOf(Reaction r)
        {
            Bitmap b;
            if (_crops.TryGetValue(r.Id, out b)) return b;
            b = Session.LoadChoiceImage(r.Id, Session.DisplayImage(r));
            _crops[r.Id] = b;
            return b;
        }

        private void ShowChoice()
        {
            string id = Session.ReactionId ?? "";
            foreach (var t in _tiles) t.Selected = t.Id == id && id.Length > 0;
            var r = id.Length == 0 ? null : Session.ReactionOf(id);
            bool chosen = r != null && _tiles.Exists(t => t.Id == id);
            _choiceShown = chosen;
            if (chosen)
            {
                var tile = _tiles.Find(t => t.Id == id);
                var after = Session.AfterOf(id);
                ReactionLookalike like = LikeOf(id);
                string sub = Session.ChoiceActSub(id);
                if (tile.MarkerNote.Length > 0) sub = tile.MarkerNote + " · " + sub;
                _decision.Set(Session.ReactionNameOf(id), Session.ChoiceWhereText(id), like == null ? "" : like.Long, CloseUp(r),
                              r.Act, Session.ChoiceActText(id), sub, after, !tile.CanAct ? tile.Unavailable : "");
                _tips.SetToolTip(_decision, Session.GuidedTriggerText + "\r\n" + sub + "\r\n" +
                    (tile.CanAct ? Session.GuidedDestinationText : tile.Unavailable));
                bool leads = Session.ChoiceLeads(id) && Session.GuidedCanAdvance;
                _followShown = leads;
                _follow.Enabled = leads;
                _hint.Text = !tile.CanAct ? tile.Unavailable : Session.ImageWarning(id).Length > 0 ? Session.ImageWarning(id) :
                    r.StallAfterMinutes > 0 ? "A recuperação só começa após " + r.StallAfterMinutes + " min sem progresso." :
                    leads ? "Use Seguir para avançar. Escolha uma etapa no caminho para voltar." :
                    r.Then == "stop" ? "Esta reação encerra o fluxo." : "Você continua nesta etapa. Escolha outra reação para explorar.";
                _tips.SetToolTip(_hint, _hint.Text);
            }
            else
            {
                _followShown = false;
                _stripEmpty.Text = _tiles.Count == 0
                    ? (Session.Trail.Count > 1 ? "Escolha uma etapa no caminho acima para explorar outra reação." : "Nenhuma imagem para explorar aqui.")
                    : "Escolha a imagem que apareceu no jogo para ver a ação e o destino.";
                _hint.Text = "Esc fecha a prévia.";
                _tips.SetToolTip(_hint, null);
            }
            PerformLayout();
            Invalidate(true);
        }

        // The cut, close: from the photo (where it was cut), else the cut itself.
        private Bitmap CloseUp(Reaction r)
        {
            if (r == null || !r.HasImage) return null;
            string key = "z:" + r.Id;
            Bitmap b;
            if (_crops.TryGetValue(key, out b)) return b;
            int index = Session.DisplayImage(r);
            var im = r.Images[index];
            var photo = index == 0 ? PhotoOf(r) : null;
            b = null;
            if (photo != null && photo.Width == im.RefW && photo.Height == im.RefH)
            {
                var part = photo.Crop(Rectangle.Intersect(new Rectangle(im.X, im.Y, Math.Max(1, im.W), Math.Max(1, im.H)), new Rectangle(0, 0, photo.Width, photo.Height)));
                if (part != null) b = part.ToBitmap();
            }
            if (b == null) b = Session.LoadChoiceImage(r.Id, index);
            _crops[key] = b;
            return b;
        }

        private ReactionLookalike LikeOf(string id)
        {
            List<ReactionLookalike> list;
            lock (_likes) if (!_likes.TryGetValue(Session.NodeId ?? "", out list)) return null;
            foreach (var l in list) if (l.Id == id) return l;
            return null;
        }

        // The likeness of this box's pictures, measured off the UI thread on
        // the photos already decoded; the tiles say it when it comes back.
        private void StartLikeness()
        {
            string node = Session.NodeId ?? "";
            lock (_likes) if (_likes.ContainsKey(node)) { ApplyLikeness(); return; }
            var ordered = new List<Reaction>();
            var photos = new List<Pixels>();
            var names = new List<string>();
            foreach (var c in Session.GuidedChoices)
            {
                var r = Session.ReactionOf(c.Id);
                if (r == null || !c.Enabled) continue;
                ordered.Add(r);
                var p = Session.DisplayImage(r) == 0 ? PhotoOf(r) : null;
                var im = r.HasImage ? r.Images[0] : null;
                photos.Add(p != null && im != null && p.Width == im.RefW && p.Height == im.RefH ? p : null);
                names.Add(c.Name);
            }
            var plain = new List<string>(names);
            for (int i = 0; i < names.Count; i++)
                if (plain.FindAll(x => x == plain[i]).Count > 1) names[i] = plain[i] + " (nº " + (i + 1) + ")";
            if (ordered.Count < 2) { lock (_likes) _likes[node] = new List<ReactionLookalike>(); return; }
            int version = _version;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<ReactionLookalike> found;
                try { found = ReactionLookalikes.Measure(ordered, photos, names, delegate { return IsDisposed; }); }
                catch { found = new List<ReactionLookalike>(); }
                lock (_likes) _likes[node] = found;
                try { if (!IsDisposed && IsHandleCreated) BeginInvoke((Action)delegate { if (version == _version) ApplyLikeness(); }); }
                catch (InvalidOperationException) { }
            });
        }

        private void ApplyLikeness()
        {
            foreach (var t in _tiles)
            {
                var like = LikeOf(t.Id);
                t.Warn = like == null ? "" : like.Short;
                _tips.SetToolTip(t, like == null ? t.AccessibleName : t.AccessibleName + "\r\n" + like.Long);
            }
            ShowChoice();
        }

        private void MoveTile(string id, int step)
        {
            int i = _tiles.FindIndex(t => t.Id == id);
            int j = i + step;
            if (i < 0 || j < 0 || j >= _tiles.Count) return;
            _tiles[j].Focus();
            Choose(_tiles[j].Id);
            _tilesHost.Reveal(_tiles[j]);
        }

        private void Follow()
        {
            if (!Session.GuidedCanAdvance || !Session.ChoiceLeads(Session.ReactionId)) return;
            if (Session.GuidedAdvance()) RefreshView();
        }

        private void ToggleSteps()
        {
            if (_stepsOpen) { _stepsOpen = false; _stepsButton.Caption = "Ver passos"; PerformLayout(); return; }
            var m = Session.GuidedMacro;
            if (m == null) return;
            _stepsButton.Caption = "Fechar passos";
            _stepsOpen = true;
            PerformLayout();
        }

        // ---- layout: everything in the window, nothing scrolls but a box of many pictures ----

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (!_ready || _layingOut) return;
            _layingOut = true;
            try { LayoutPreview(); } finally { _layingOut = false; }
        }

        private void LayoutPreview()
        {
            int pad = Px(18), W = ClientSize.Width, H = ClientSize.Height, inner = Math.Max(Px(200), W - pad * 2);
            int y = Bar.Bottom + Px(12);
            // The heading: the flow, the one badge of what this is, the diagnostic.
            bool diag = InspectRequested != null;
            _diagnose.Visible = diag;
            int diagW = diag ? Math.Max(Px(120), _diagnose.NaturalWidth) : 0;
            if (diag) _diagnose.Bounds = new Rectangle(W - pad - diagW + Px(6), y, diagW, Px(30));
            int simW = Math.Min(_sim.NaturalWidth, Math.Max(Px(60), inner - diagW - Px(110)));
            int titleW = Math.Min(Draw.MeasureText(_title.Text ?? "", _title.Font, 0f).Width + Px(6), Math.Max(Px(80), inner - diagW - simW - Px(24)));
            _title.Bounds = new Rectangle(pad, y, titleW, Px(30));
            _sim.Bounds = new Rectangle(_title.Right + Px(12), y + Px(4), simW, Px(22));
            y += Px(34);
            if (_noticeShown)
            {
                int nh = Draw.MeasureWrappedHeight(_notice.Text, _notice.Font, inner) + Px(2);
                _notice.Bounds = new Rectangle(pad, y, inner, nh);
                y += nh + Px(4);
            }
            // The trail: from the newest box back, as many as fit (the first ones give way).
            int capW = Draw.MeasureText(_trailCap.Text, _trailCap.Font, _trailCap.LetterSpacing).Width + Px(8);
            _trailCap.Bounds = new Rectangle(pad, y + Px(6), capW, Px(16));
            int room = inner - capW - Px(4), used = 0, first = _chips.Count;
            for (int i = _chips.Count - 1; i >= 0; i--)
            {
                int w = _chips[i].NaturalWidth;
                if (used + w > room && i < _chips.Count - 1) break;
                used += w; first = i;
            }
            int x = pad + capW + Px(4);
            for (int i = 0; i < _chips.Count; i++)
            {
                _chips[i].Visible = i >= first;
                _chips[i].Lead = i > first || (i == first && first > 0);
                if (i < first) continue;
                int w = _chips[i].NaturalWidth;
                _chips[i].Bounds = new Rectangle(x, y, Math.Min(w, pad + inner - x), Px(28));
                x += w;
            }
            y += Px(28) + Px(10);
            // The foot.
            int footH = Px(52), footY = H - footH;
            int closeW = Math.Max(Px(130), _close.NaturalWidth);
            _close.Bounds = new Rectangle(W - pad - closeW, footY + (footH - Px(32)) / 2, closeW, Px(32));
            _hint.Bounds = new Rectangle(pad, footY, Math.Max(Px(60), _close.Left - pad - Px(12)), footH);
            // The body: the box now beside its pictures, the chosen one's strip
            // under them. At its size it all fits; smaller, the body scrolls
            // (narrow: the box over its pictures, every picture whole).
            _body.Bounds = new Rectangle(0, y, W, Math.Max(Px(60), footY - Px(4) - y));
            int bw = Math.Max(Px(200), _body.ClientSize.Width - pad * 2);
            int availH = _body.ClientSize.Height, stripH = Px(146), gap = Px(12);
            bool two = bw >= Px(600);
            int nowW = two ? Math.Max(Px(220), Math.Min(Px(270), bw * 30 / 100)) : bw;
            int whenW = two ? bw - nowW - Px(14) : bw;
            _nowCard.Bounds = new Rectangle(pad, 0, nowW, Math.Max(1, _nowCard.Height));
            int nowNeed = LayoutNow(0);
            if (two)
            {
                int rowH = Math.Max(Math.Max(nowNeed, WhenLeast(whenW)), availH - gap - stripH);
                _nowCard.Bounds = new Rectangle(pad, 0, nowW, rowH);
                _whenCard.Bounds = new Rectangle(pad + nowW + Px(14), 0, whenW, rowH);
                LayoutNow(rowH);
                LayoutWhen(false);
                _strip.Bounds = new Rectangle(pad, rowH + gap, bw, stripH);
            }
            else
            {
                _nowCard.Bounds = new Rectangle(pad, 0, bw, nowNeed);
                LayoutNow(nowNeed);
                _whenCard.Bounds = new Rectangle(pad, nowNeed + gap, bw, WhenAll(bw));
                LayoutWhen(true);
                _strip.Bounds = new Rectangle(pad, _whenCard.Bottom + gap, bw, stripH);
            }
            _body.ContentHeight = _strip.Bottom;
            LayoutStrip();
        }

        private int PlaceText(TextLabel l, int x, int y, int w, int min)
        {
            int h = string.IsNullOrEmpty(l.Text) ? 0 : Math.Max(Px(min), Draw.MeasureWrappedHeight(l.Text, l.Font, w) + Px(2));
            l.Bounds = new Rectangle(x, y, Math.Max(1, w), Math.Max(1, h));
            l.Visible = h > 0;
            return y + h;
        }

        // The Agora card at its width; `height` the card's (0: as tall as it
        // needs). Returns the height it needs.
        private int LayoutNow(int height)
        {
            int pad = Px(14), w = Math.Max(Px(80), _nowCard.Width - pad * 2), y = Px(12);
            _nowCap.Bounds = new Rectangle(pad, y, w, Px(16)); y += Px(20);
            y = PlaceText(_nowName, pad, y, w, 22) + Px(1);
            y = PlaceText(_nowKind, pad, y, w, 16) + Px(8);
            int bh = _nowBadges.HeightAt(w);
            _nowBadges.Bounds = new Rectangle(pad, y, w, Math.Max(1, bh)); y += bh + (bh > 0 ? Px(8) : 0);
            _ticks.Visible = _ticksShown;
            if (_ticksShown) { _ticks.Bounds = new Rectangle(pad, y, w, Px(10)); y += Px(16); }
            y = PlaceText(_nowSum, pad, y, w, 16) + Px(4);
            _stepsButton.Visible = _stepsShown;
            if (_stepsShown) { _stepsButton.Bounds = new Rectangle(pad - Px(10), y, Math.Max(Px(120), _stepsButton.NaturalWidth), Px(30)); y += Px(34); }
            bool steps = _stepsOpen && Session.GuidedMacro != null;
            _nowLine.Visible = !steps;
            _popover.Visible = steps;
            if (steps)
            {
                // The list in the sentence's place: as many steps as fit, and how many more.
                int total = Session.GuidedMacro.Short.Count;
                int rows = height > 0 ? Math.Max(3, (height - y - Px(10) - Px(12) - Px(22) - Px(24) - Px(10)) / Px(20)) : Math.Min(8, total);
                _popover.Set("Passos de " + Session.ContextName, Session.GuidedMacro.Short, Math.Min(total, rows));
                int ph = _popover.HeightAt(w);
                _popover.Bounds = new Rectangle(pad - Px(4), y, w + Px(8), ph);
                _nowSay.Visible = false;
                return y + ph + Px(12);
            }
            _nowLine.Bounds = new Rectangle(pad, y + Px(2), w, 1); y += Px(10);
            return PlaceText(_nowSay, pad, y, w, 18) + Px(14);
        }

        // The pictures' card: its heading, then the end of the way or the tiles.
        private int WhenHead { get { return Px(42); } }

        private int TileWidth(int w, int cols) { return Math.Min(Px(300), (w - Px(12) * (cols - 1)) / cols); }

        // The least height that shows a row of tiles (two to a row, or one).
        private int WhenLeast(int width)
        {
            int w = Math.Max(Px(120), width - Px(28));
            if (_endShown) return WhenHead + _end.HeightAt(w) + (_addShown ? Px(44) : 0) + Px(12);
            int cols = w >= Px(170) * 2 + Px(12) ? 2 : 1;
            return WhenHead + PreviewTile.HeightAt(TileWidth(w - Px(4), cols), _tiles.Exists(t => t.HasLine2), this) + Px(14);
        }

        // The height that shows every tile whole (the narrow window's: the body scrolls).
        private int WhenAll(int width)
        {
            int w = Math.Max(Px(120), width - Px(28));
            if (_endShown) return WhenLeast(width);
            int n = Math.Max(1, _tiles.Count), cols = w >= Px(170) * 2 + Px(12) ? 2 : 1, rows = (n + cols - 1) / cols;
            int th = PreviewTile.HeightAt(TileWidth(w - Px(4), cols), _tiles.Exists(t => t.HasLine2), this);
            return WhenHead + rows * th + (rows - 1) * Px(12) + Px(14);
        }

        private void LayoutWhen(bool all)
        {
            int pad = Px(14), w = Math.Max(Px(120), _whenCard.Width - pad * 2), y = Px(12);
            int tw = Draw.MeasureText(_whenTitle.Text, _whenTitle.Font, 0f).Width + Px(6);
            _whenTitle.Bounds = new Rectangle(pad, y, tw, Px(22));
            _whenCount.Bounds = new Rectangle(_whenTitle.Right + Px(8), y + Px(2), Math.Max(Px(40), w - tw - Px(8)), Px(20));
            y += Px(30);
            int availH = Math.Max(Px(60), _whenCard.Height - y - Px(12));
            _end.Visible = _endShown;
            _tilesHost.Visible = !_endShown;
            _addHere.Visible = _endShown && _addShown;
            if (_endShown)
            {
                int eh = Math.Min(availH, _end.HeightAt(w) + (_addShown ? Px(44) : 0));
                _end.Bounds = new Rectangle(pad, y, w, eh);
                if (_addShown)
                {
                    int aw = Math.Min(w - Px(44), Math.Max(Px(150), _addHere.NaturalWidth));
                    _addHere.Bounds = new Rectangle(Px(22), eh - Px(44), aw, Px(32));
                }
                return;
            }
            _tilesHost.Bounds = new Rectangle(pad - Px(2), y, w + Px(4), availH);
            int gap = Px(12), n = _tiles.Count;
            bool warns = _tiles.Exists(t => t.HasLine2);
            int cols = 0, tileW = 0, tileH = 0;
            int full = Math.Max(Px(100), w);
            if (!all)
                for (int c = 1; c <= Math.Max(1, n); c++)
                {
                    int cw = TileWidth(full, c);
                    if (cw < Px(170) && c > 1) break;
                    int ch = PreviewTile.HeightAt(cw, warns, this);
                    int rows = (n + c - 1) / c;
                    if (rows * ch + (rows - 1) * gap <= availH) { cols = c; tileW = cw; tileH = ch; break; }
                }
            if (cols == 0)
            {
                // Too many to fit legibly (or the narrow window's every tile): two
                // columns (or one); the box scrolls when its card is shorter.
                cols = full >= Px(170) * 2 + gap ? 2 : 1;
                tileW = TileWidth(full, cols);
                tileH = PreviewTile.HeightAt(tileW, warns, this);
            }
            for (int i = 0; i < n; i++)
            {
                int r = i / cols, c = i % cols;
                _tiles[i].Bounds = new Rectangle(Px(2) + c * (tileW + gap), r * (tileH + gap), tileW, tileH);
            }
            int rowsAll = (n + cols - 1) / Math.Max(1, cols);
            _tilesHost.ContentHeight = Math.Max(0, rowsAll * tileH + (rowsAll - 1) * gap) + Px(2);
        }

        private void LayoutStrip()
        {
            int pad = Px(14), W = _strip.Width, H = _strip.Height;
            int aw = Math.Max(Px(112), Math.Max(_follow.NaturalWidth, _edit.NaturalWidth));
            int ax = W - pad - aw;
            _follow.Visible = _choiceShown && _followShown;
            _edit.Visible = _decision.Visible = _choiceShown;
            _stripEmpty.Visible = !_choiceShown;
            if (_followShown)
            {
                _follow.Bounds = new Rectangle(ax, (H - Px(32) * 2 - Px(8)) / 2, aw, Px(32));
                _edit.Bounds = new Rectangle(ax, _follow.Bottom + Px(8), aw, Px(32));
            }
            else _edit.Bounds = new Rectangle(ax, (H - Px(32)) / 2, aw, Px(32));
            _decision.Bounds = new Rectangle(pad, Px(10), Math.Max(Px(100), ax - pad - Px(14)), H - Px(20));
            _stripEmpty.Bounds = new Rectangle(pad, 0, W - pad * 2, H);
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                if (_stepsOpen) { ToggleSteps(); return true; }
                Close();
                return true;
            }
            return base.ProcessCmdKey(ref message, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _version++;
                foreach (var b in _tileShots.Values) if (b != null) b.Dispose();
                foreach (var b in _crops.Values) if (b != null) b.Dispose();
                _tileShots.Clear(); _crops.Clear(); _photos.Clear();
                _tips.Dispose();
            }
            base.Dispose(disposing);
        }

        // ---- the parts ----

        // "Simulação · nada é enviado ao jogo": the one badge of what this is
        // (its tooltip has the rules); the old window said it in every part.
        internal sealed class SimBadge : ThemedControl
        {
            internal readonly string Words = "Simulação · nada é enviado ao jogo";
            public SimBadge() { TabStop = false; AccessibleName = "Simulação: nada é enviado ao jogo"; }
            private int S(int v) { return LogicalToDeviceUnits(v); }
            public int NaturalWidth { get { return S(10) + S(12) + S(6) + Draw.MeasureText(Words, Fonts.Small, 0f).Width + S(12); } }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var r = new Rectangle(0, 0, Width - 1, Height - 1);
                Draw.FillRounded(g, r, r.Height / 2, Theme.Blend(T.Input, T.Surface, 0.4));
                Draw.StrokeRounded(g, r, r.Height / 2, T.Border, 1f);
                int s = S(12), x = S(10), cy = Height / 2;
                using (var pen = new Pen(T.TextSecondary, Math.Max(1f, S(1) * 1.3f)))
                {
                    g.DrawEllipse(pen, x, cy - s / 2, s, s);
                    g.DrawLine(pen, x + s * 0.18f, cy + s * 0.32f, x + s * 0.82f, cy - s * 0.32f);
                }
                Draw.Text(g, Words, Fonts.Small, T.TextSecondary, new Rectangle(x + s + S(6), 0, Width - x - s - S(6), Height), ContentAlignment.MiddleLeft);
            }
        }

        // A box of the way explored; the current one outlined in the accent.
        internal sealed class TrailChip : ThemedControl
        {
            public string Words = "";
            public bool Current, Lead;
            private bool _down;
            public TrailChip() { SetStyle(ControlStyles.Selectable, true); TabStop = true; Cursor = Cursors.Hand; }
            private int S(int v) { return LogicalToDeviceUnits(v); }
            private int LeadW { get { return Lead ? S(18) : 0; } }
            public int NaturalWidth { get { return LeadW + S(10) * 2 + Draw.MeasureText(Words, Fonts.Control, 0f).Width + S(4); } }
            protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left && !Current) { _down = true; Focus(); Invalidate(); } base.OnMouseDown(e); }
            protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
            protected override void OnKeyDown(KeyEventArgs e)
            {
                if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && !Current) { if (!KeyRepeat) OnClick(EventArgs.Empty); e.Handled = true; }
                base.OnKeyDown(e);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                if (Lead) Icons.Paint(g, Icons.Right, new Rectangle(S(3), (Height - S(12)) / 2, S(12), S(12)), Theme.Blend(T.Muted, T.Background, 0.3));
                var r = new Rectangle(LeadW, S(1), Width - LeadW - 1, Height - S(2) - 1);
                var back = Current ? Theme.Blend(T.Surface, T.Accent, 0.16) : _down ? T.SurfaceHover : Hover ? Theme.Blend(T.Surface, T.SurfaceHover, 0.6) : T.Surface;
                Draw.FillRounded(g, r, S(8), back);
                Draw.StrokeRounded(g, r, S(8), Current ? T.Accent : T.Border, 1f);
                if (ShowsFocus) Draw.StrokeRounded(g, Rectangle.Inflate(r, -2, -2), S(6), Color.FromArgb(160, T.Accent), 1f);
                Draw.Text(g, Words, Fonts.Control, Current ? T.Text : T.TextSecondary, new Rectangle(r.Left + S(10), r.Top, r.Width - S(20), r.Height), ContentAlignment.MiddleCenter);
            }
        }

        // Badges of how the box runs ("1× uma vez", "6 s ao chegar").
        internal sealed class BadgeRow : ThemedControl
        {
            private readonly List<KeyValuePair<string, string>> _items = new List<KeyValuePair<string, string>>();
            public BadgeRow() { TabStop = false; }
            private int S(int v) { return LogicalToDeviceUnits(v); }
            internal string Text2 { get { var parts = new List<string>(); foreach (var it in _items) parts.Add(it.Value); return string.Join(" · ", parts.ToArray()); } }
            public void Set(List<KeyValuePair<string, string>> items) { _items.Clear(); _items.AddRange(items); AccessibleName = Text2; Invalidate(); }
            private int ItemW(KeyValuePair<string, string> it) { return S(8) + (it.Key.Length > 0 ? S(13) + S(5) : 0) + Draw.MeasureText(it.Value, Fonts.SmallBold, 0f).Width + S(8); }
            public int HeightAt(int width)
            {
                if (_items.Count == 0) return 0;
                int x = 0, rows = 1;
                foreach (var it in _items) { int w = ItemW(it); if (x > 0 && x + w > width) { rows++; x = 0; } x += w + S(6); }
                return rows * S(22) + (rows - 1) * S(6);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                int x = 0, y = 0;
                foreach (var it in _items)
                {
                    int w = ItemW(it);
                    if (x > 0 && x + w > Width) { x = 0; y += S(28); }
                    var r = new Rectangle(x, y, w, S(22));
                    Draw.FillRounded(g, r, S(6), T.SurfaceHover);
                    int tx = r.Left + S(8);
                    if (it.Key.Length > 0) { Icons.Paint(g, it.Key, new Rectangle(tx, r.Top + (r.Height - S(13)) / 2, S(13), S(13)), T.TextSecondary); tx += S(13) + S(5); }
                    Draw.Text(g, it.Value, Fonts.SmallBold, T.TextSecondary, new Rectangle(tx, r.Top, r.Right - tx, r.Height), ContentAlignment.MiddleLeft);
                    x += w + S(6);
                }
            }
        }

        // One tick a step: a click in the accent, a key in grey, a drag in yellow.
        internal sealed class TickStrip : ThemedControl
        {
            public string Kinds = "";
            public TickStrip() { TabStop = false; }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                int n = Kinds.Length;
                if (n == 0) return;
                float gap = Math.Max(1f, LogicalToDeviceUnits(2)), max = LogicalToDeviceUnits(14);
                float w = Math.Min(max, (Width - gap * (n - 1)) / n);
                if (w < 1.5f) { gap = 0.5f; w = Math.Max(1f, (Width - gap * (n - 1)) / n); }
                float x = 0;
                for (int i = 0; i < n; i++)
                {
                    char k = Kinds[i];
                    var c = k == 'c' ? T.Accent : k == 'd' ? T.Warning : Theme.Blend(T.Muted, T.Text, 0.15);
                    using (var b = new SolidBrush(c))
                    {
                        var r = new RectangleF(x, 0, w, Height);
                        if (w >= 4) using (var path = Draw.Rounded(Rectangle.Round(r), 2)) g.FillPath(b, path);
                        else g.FillRectangle(b, r);
                    }
                    x += w + gap;
                }
            }
        }

        // "Passos de inicio": the first steps, and how many more (the editor has them all).
        internal sealed class StepsPopover : ThemedControl
        {
            private string _head = "";
            private readonly List<string> _rows = new List<string>();
            private int _more;
            public StepsPopover() { TabStop = false; }
            private int S(int v) { return LogicalToDeviceUnits(v); }
            internal string Text2 { get { return _head + ": " + string.Join(", ", _rows.ToArray()) + (_more > 0 ? " (+" + _more + ")" : ""); } }
            public void Set(string head, IList<string> steps, int shown)
            {
                _head = head ?? ""; _rows.Clear();
                for (int i = 0; i < steps.Count && i < shown; i++) _rows.Add(steps[i]);
                _more = Math.Max(0, steps.Count - shown);
                AccessibleName = Text2;
                Invalidate();
            }
            public int HeightAt(int width) { return S(12) + S(20) + _rows.Count * S(20) + (_more > 0 ? S(22) : 0) + S(10); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var r = new Rectangle(0, 0, Width - 1, Height - 1);
                Draw.FillRounded(g, r, S(10), T.SurfaceHover);
                Draw.StrokeRounded(g, r, S(10), Theme.Blend(T.Border, T.Text, 0.2), 1f);
                int x = S(12), y = S(10);
                Draw.Text(g, _head, Fonts.SmallBold, T.Text, new Rectangle(x, y, Width - x * 2, S(20)), ContentAlignment.MiddleLeft);
                y += S(22);
                for (int i = 0; i < _rows.Count; i++)
                {
                    Draw.Text(g, (i + 1).ToString(), Fonts.Small, T.Muted, new Rectangle(x, y, S(18), S(20)), ContentAlignment.MiddleRight);
                    Draw.Text(g, _rows[i], Fonts.Small, T.TextSecondary, new Rectangle(x + S(26), y, Width - x * 2 - S(26), S(20)), ContentAlignment.MiddleLeft);
                    y += S(20);
                }
                if (_more > 0)
                    Draw.Text(g, "e mais " + (_more == 1 ? "1 passo" : _more + " passos") + " · a lista inteira abre no editor", Fonts.Small, T.Muted,
                              new Rectangle(x, y + S(2), Width - x * 2, S(20)), ContentAlignment.MiddleLeft);
            }
        }

        // A picture this box waits for: the recording's photo with its cut (the
        // rest dimmed), the click, the order, where in the recording; its name,
        // what it does → where it leads; a likeness or why it cannot act.
        internal sealed class PreviewTile : ThemedControl
        {
            public string Id = "", Words = "", ActKind = "", ActText = "", DestText = "", Unavailable = "", AtTag = "", Warn = "";
            public int Number, RecoveryMinutes;
            public string MarkerNote = "";
            public bool Global, CanAct = true, FromPhoto;
            public Bitmap Shot;                 // not owned (the window's caches)
            public Size ShotSize;
            public Rectangle Cut;
            public readonly List<Point> Clicks = new List<Point>();
            private bool _selected;
            public event Action Chosen;
            public event Action<int> MoveFocus;

            public PreviewTile() { SetStyle(ControlStyles.Selectable, true); TabStop = true; Cursor = Cursors.Hand; }
            public bool Selected { get { return _selected; } set { if (_selected != value) { _selected = value; Invalidate(); } } }
            public bool HasLine2 { get { return Warn.Length > 0 || !CanAct; } }
            internal string Line2 { get { return !CanAct ? Unavailable : Warn; } }
            private int S(int v) { return LogicalToDeviceUnits(v); }
            private const double Aspect = 1366.0 / 705.0;

            internal static int HeightAt(int width, bool line2, Control at)
            {
                Func<int, int> s = delegate(int v) { return at.LogicalToDeviceUnits(v); };
                int shot = (int)Math.Round((width - s(16)) / Aspect);
                return s(8) + shot + s(6) + s(20) + s(2) + s(18) + (line2 ? s(2) + s(18) : 0) + s(8);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) { Focus(); if (Chosen != null) Chosen(); }
                base.OnMouseDown(e);
            }
            protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { if (!KeyRepeat && Chosen != null) Chosen(); e.Handled = true; }
                else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Down) { if (MoveFocus != null) MoveFocus(1); e.Handled = true; }
                else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Up) { if (MoveFocus != null) MoveFocus(-1); e.Handled = true; }
                base.OnKeyDown(e);
            }
            protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
            protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var box = new Rectangle(0, 0, Width - 1, Height - 1);
                var back = _selected ? Theme.Blend(T.Input, T.Accent, 0.10) : Hover && CanAct ? Theme.Blend(T.Input, T.SurfaceHover, 0.6) : T.Input;
                Draw.FillRounded(g, box, S(10), back);
                using (var pen = new Pen(_selected ? T.Accent : T.Border, _selected ? Math.Max(1.5f, S(2)) : 1f))
                {
                    if (!CanAct) pen.DashStyle = DashStyle.Dash;
                    using (var path = Draw.Rounded(box, S(10))) g.DrawPath(pen, path);
                }
                if (ShowsFocus && !_selected) Draw.StrokeRounded(g, Rectangle.Inflate(box, -2, -2), S(8), Color.FromArgb(160, T.Accent), 1f);
                int pad = S(8);
                int shotW = Width - pad * 2, shotH = (int)Math.Round(shotW / Aspect);
                var shot = new Rectangle(pad, pad, shotW, shotH);
                PaintShot(g, shot);
                int y = shot.Bottom + S(6);
                var nameColor = CanAct ? T.Text : T.Muted;
                Draw.Text(g, Words + (Global && RecoveryMinutes == 0 ? " · em qualquer etapa" : ""), Fonts.Control, nameColor, new Rectangle(pad, y, shotW, S(20)), ContentAlignment.MiddleLeft);
                y += S(22);
                // What it does → where it leads.
                int x = pad, ic = S(13);
                string icon = ActKind == "macro" ? Icons.Play : ActKind == "none" ? Icons.Eye : Icons.Cursor;
                Icons.Paint(g, icon, new Rectangle(x, y + (S(18) - ic) / 2, ic, ic), T.TextSecondary);
                x += ic + S(5);
                int actW = Math.Min(Draw.MeasureText(ActText, Fonts.Small, 0f).Width + S(2), (shotW - ic - S(5) - S(18)) / 2);
                Draw.Text(g, ActText, Fonts.Small, T.TextSecondary, new Rectangle(x, y, Math.Max(1, actW), S(18)), ContentAlignment.MiddleLeft);
                x += actW + S(3);
                Icons.Paint(g, Icons.Right, new Rectangle(x, y + (S(18) - S(12)) / 2, S(12), S(12)), Theme.Blend(T.Muted, T.Background, 0.25));
                x += S(14);
                Draw.Text(g, DestText, Fonts.Small, T.TextSecondary, new Rectangle(x, y, Math.Max(1, pad + shotW - x), S(18)), ContentAlignment.MiddleLeft);
                y += S(20);
                if (HasLine2)
                {
                    Icons.Paint(g, Icons.Warning, new Rectangle(pad, y + (S(18) - ic) / 2, ic, ic), T.Warning);
                    Draw.Text(g, Line2, Fonts.Small, T.Warning, new Rectangle(pad + ic + S(5), y, Math.Max(1, shotW - ic - S(5)), S(18)), ContentAlignment.MiddleLeft);
                }
            }

            private void PaintShot(Graphics g, Rectangle shot)
            {
                Rectangle dest = Rectangle.Empty;
                var state = g.Save();
                using (var path = Draw.Rounded(shot, S(6)))
                {
                    g.SetClip(path, CombineMode.Intersect);
                    using (var b = new SolidBrush(Color.FromArgb(5, 7, 12))) g.FillRectangle(b, shot);
                    if (Shot != null && ShotSize.Width > 0 && ShotSize.Height > 0)
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        if (FromPhoto)
                        {
                            // Fit the full capture, including targets close to an edge.
                            double k = Math.Min(shot.Width / (double)ShotSize.Width, shot.Height / (double)ShotSize.Height);
                            int w = Math.Max(1, (int)Math.Round(ShotSize.Width * k)), h = Math.Max(1, (int)Math.Round(ShotSize.Height * k));
                            dest = new Rectangle(shot.Left + (shot.Width - w) / 2, shot.Top + (shot.Height - h) / 2, w, h);
                            g.DrawImage(Shot, dest);
                            if (!Cut.IsEmpty)
                            {
                                var c = new Rectangle(dest.Left + (int)(Cut.X * k), dest.Top + (int)(Cut.Y * k), Math.Max(S(4), (int)(Cut.Width * k)), Math.Max(S(4), (int)(Cut.Height * k)));
                                using (var around = new Region(shot))
                                {
                                    around.Exclude(c);
                                    using (var dim = new SolidBrush(Color.FromArgb(128, 6, 8, 16))) g.FillRegion(dim, around);
                                }
                                using (var pen = new Pen(T.Accent, Math.Max(1.5f, S(2)))) g.DrawRectangle(pen, c);
                            }
                        }
                        else
                        {
                            // The cut alone, whole, in the middle.
                            double k = Math.Min((shot.Width - S(16)) / (double)ShotSize.Width, (shot.Height - S(16)) / (double)ShotSize.Height);
                            k = Math.Min(k, 3.0);
                            int w = Math.Max(1, (int)Math.Round(ShotSize.Width * k)), h = Math.Max(1, (int)Math.Round(ShotSize.Height * k));
                            dest = new Rectangle(shot.Left + (shot.Width - w) / 2, shot.Top + (shot.Height - h) / 2, w, h);
                            g.DrawImage(Shot, dest);
                            using (var pen = new Pen(Color.FromArgb(160, T.Accent), 1f)) g.DrawRectangle(pen, dest);
                        }
                    }
                    else Draw.Text(g, "sem imagem", Fonts.Small, T.Muted, shot, ContentAlignment.MiddleCenter);
                }
                g.Restore(state);
                // The order the run looks in, and where the picture came from.
                string n = !CanAct ? "Indisponível" : RecoveryMinutes > 0 ? "Recuperação · " + RecoveryMinutes + " min" : Number.ToString();
                int nw = Math.Max(S(20), Draw.MeasureText(n, Fonts.SmallBold, 0f).Width + S(10));
                var nr = new Rectangle(shot.Left + S(6), shot.Top + S(6), nw, S(20));
                using (var b = new SolidBrush(Color.FromArgb(225, 11, 14, 23))) using (var p = Draw.Rounded(nr, nr.Height / 2)) g.FillPath(b, p);
                Draw.Text(g, n, Fonts.SmallBold, Color.White, nr, ContentAlignment.MiddleCenter);
                if (AtTag.Length > 0)
                {
                    int tw = Draw.MeasureText(AtTag, Fonts.Small, 0f).Width + S(12);
                    var tr = new Rectangle(shot.Right - S(6) - Math.Min(tw, shot.Width - S(12)), shot.Bottom - S(6) - S(18), Math.Min(tw, shot.Width - S(12)), S(18));
                    using (var b = new SolidBrush(Color.FromArgb(215, 11, 14, 23))) using (var p = Draw.Rounded(tr, S(5))) g.FillPath(b, p);
                    Draw.Text(g, AtTag, Fonts.Small, Color.FromArgb(220, 230, 236, 248), tr, ContentAlignment.MiddleCenter);
                }
                // Keep the actual click visible even at the edge under a badge.
                if (dest.IsEmpty || Clicks.Count == 0) return;
                int d = S(12);
                foreach (var p in Clicks)
                {
                    int x = dest.Left + (int)Math.Round(p.X * (double)dest.Width / ShotSize.Width);
                    int y = dest.Top + (int)Math.Round(p.Y * (double)dest.Height / ShotSize.Height);
                    var cr = new Rectangle(x - d / 2, y - d / 2, d, d);
                    using (var fill = new SolidBrush(T.AccentFill)) g.FillEllipse(fill, cr);
                    using (var ring = new Pen(Color.White, Math.Max(1.5f, S(2)))) g.DrawEllipse(ring, cr);
                }
            }
        }

        // Quando → Faz → Depois of the chosen picture.
        internal sealed class DecisionView : ThemedControl
        {
            private string _name = "", _where = "", _warn = "", _act = "", _actText = "", _actSub = "", _blocked = "";
            private Bitmap _close;   // not owned
            private FlowPreviewAfter _after = new FlowPreviewAfter();
            public DecisionView() { TabStop = false; }
            private int S(int v) { return LogicalToDeviceUnits(v); }
            internal string Text2
            {
                get
                {
                    return "Quando: " + _name + " (" + _where + ")" + (_warn.Length > 0 ? " ⚠ " + _warn : "") +
                           " | Faz: " + _actText + " (" + _actSub + ")" + (_blocked.Length > 0 ? " ⚠ " + _blocked : "") +
                           " | Depois: " + _after.Title + (_after.Mode.Length > 0 ? " · " + _after.Mode : "") + (_after.Wait.Length > 0 ? " · " + _after.Wait : "") +
                           (_after.Detail.Length > 0 ? " · " + _after.Detail : "");
                }
            }
            public void Set(string name, string where, string warn, Bitmap close, string act, string actText, string actSub, FlowPreviewAfter after, string blocked)
            {
                _name = name ?? ""; _where = where ?? ""; _warn = warn ?? ""; _close = close;
                _act = act ?? ""; _actText = actText ?? ""; _actSub = actSub ?? ""; _after = after ?? new FlowPreviewAfter(); _blocked = blocked ?? "";
                AccessibleName = Text2;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                int arrow = S(22), gap = S(8);
                int bw = Math.Max(S(60), (Width - arrow * 2 - gap * 4) / 3);
                int x1 = 0, x2 = bw + gap * 2 + arrow, x3 = x2 + bw + gap * 2 + arrow;
                PaintWhen(g, new Rectangle(x1, 0, bw + S(20), Height));
                PaintArrow(g, x1 + bw + gap + S(10));
                PaintDo(g, new Rectangle(x2 + S(10), 0, bw - S(10), Height));
                PaintArrow(g, x2 + bw + gap + S(4));
                PaintAfter(g, new Rectangle(x3 + S(4), 0, Width - x3 - S(4), Height));
            }

            private void PaintArrow(Graphics g, int x)
            {
                Icons.Paint(g, Icons.Right, new Rectangle(x, S(30), S(16), S(16)), Theme.Blend(T.Muted, T.Background, 0.2));
            }

            private void Eyebrow(Graphics g, string text, Rectangle r)
            {
                Draw.Text(g, text, Fonts.Eyebrow, T.Muted, new Rectangle(r.Left, 0, r.Width, S(16)), ContentAlignment.MiddleLeft);
            }

            private void PaintWhen(Graphics g, Rectangle r)
            {
                Eyebrow(g, "Quando", r);
                int y = S(20), x = r.Left;
                if (_close != null)
                {
                    double k = Math.Min(S(120) / (double)_close.Width, S(48) / (double)_close.Height);
                    k = Math.Min(k, 4.0);
                    int w = Math.Max(S(12), (int)(_close.Width * k)), h = Math.Max(S(8), (int)(_close.Height * k));
                    var z = new Rectangle(x, y + (S(48) - h) / 2, w, h);
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(_close, z);
                    using (var pen = new Pen(Theme.Blend(T.Border, T.Text, 0.25))) g.DrawRectangle(pen, z);
                    x += w + S(10);
                }
                int tw = Math.Max(S(40), r.Right - x);
                Draw.Text(g, _name, Fonts.Control, T.Text, new Rectangle(x, y + S(4), tw, S(20)), ContentAlignment.MiddleLeft);
                Draw.Text(g, _where, Fonts.Small, T.TextSecondary, new Rectangle(x, y + S(24), tw, S(36)), ContentAlignment.TopLeft, 0f, true);
                if (_warn.Length > 0)
                {
                    int wy = y + S(54), ic = S(13);
                    Icons.Paint(g, Icons.Warning, new Rectangle(r.Left, wy + S(1), ic, ic), T.Warning);
                    Draw.Text(g, _warn, Fonts.Small, T.Warning, new Rectangle(r.Left + ic + S(5), wy, r.Width - ic - S(5), Height - wy), ContentAlignment.TopLeft, 0f, true);
                }
            }

            private void PaintDo(Graphics g, Rectangle r)
            {
                Eyebrow(g, "Fazer", r);
                int y = S(22);
                string verb = _act == "macro" ? "Roda" : _act == "none" ? "Só olha" : "Clica";
                string icon = _act == "macro" ? Icons.Play : _act == "none" ? Icons.Eye : Icons.Cursor;
                int vw = S(8) + S(13) + S(5) + Draw.MeasureText(verb, Fonts.SmallBold, 0f).Width + S(8);
                var badge = new Rectangle(r.Left, y + S(6), vw, S(26));
                Draw.FillRounded(g, badge, S(6), T.SurfaceHover);
                Icons.Paint(g, icon, new Rectangle(badge.Left + S(8), badge.Top + (badge.Height - S(13)) / 2, S(13), S(13)), T.TextSecondary);
                Draw.Text(g, verb, Fonts.SmallBold, T.TextSecondary, new Rectangle(badge.Left + S(26), badge.Top, badge.Width - S(26), badge.Height), ContentAlignment.MiddleLeft);
                int x = badge.Right + S(10), tw = Math.Max(S(30), r.Right - x);
                if (_act == "none") { x = r.Left; tw = r.Width; y += S(36); }
                if (_act != "none") Draw.Text(g, _actText, Fonts.Control, T.Text, new Rectangle(x, y + S(2), tw, S(20)), ContentAlignment.MiddleLeft);
                Draw.Text(g, _actSub, Fonts.Small, T.TextSecondary, new Rectangle(x, y + S(_act == "none" ? 0 : 22), tw, S(36)), ContentAlignment.TopLeft, 0f, true);
                if (_blocked.Length > 0)
                {
                    int wy = S(76), ic = S(13);
                    Icons.Paint(g, Icons.Warning, new Rectangle(r.Left, wy + S(1), ic, ic), T.Warning);
                    Draw.Text(g, _blocked, Fonts.Small, T.Warning, new Rectangle(r.Left + ic + S(5), wy, r.Width - ic - S(5), Height - wy), ContentAlignment.TopLeft, 0f, true);
                }
            }

            private void PaintAfter(Graphics g, Rectangle r)
            {
                Eyebrow(g, "Depois", r);
                int y = S(22);
                if (_after.Kind == "go")
                {
                    int cw = Math.Min(r.Width, Draw.MeasureText(_after.Title, Fonts.Control, 0f).Width + S(22));
                    var chip = new Rectangle(r.Left, y + S(4), cw, S(28));
                    Draw.FillRounded(g, chip, S(8), Theme.Blend(T.Surface, T.Accent, 0.16));
                    Draw.StrokeRounded(g, chip, S(8), T.Accent, 1f);
                    Draw.Text(g, _after.Title, Fonts.Control, T.Text, new Rectangle(chip.Left + S(10), chip.Top, chip.Width - S(20), chip.Height), ContentAlignment.MiddleLeft);
                    int bx = r.Left, by = chip.Bottom + S(8);
                    foreach (var word in new[] { _after.Mode, _after.Wait })
                    {
                        if (string.IsNullOrEmpty(word)) continue;
                        int w = Draw.MeasureText(word, Fonts.SmallBold, 0f).Width + S(16);
                        if (bx > r.Left && bx + w > r.Right) { bx = r.Left; by += S(28); }
                        var b = new Rectangle(bx, by, Math.Min(w, r.Width), S(22));
                        Draw.FillRounded(g, b, S(6), T.SurfaceHover);
                        Draw.Text(g, word, Fonts.SmallBold, T.TextSecondary, b, ContentAlignment.MiddleCenter);
                        bx += w + S(6);
                    }
                }
                else
                {
                    var color = _after.Kind == "stop" ? T.Danger : T.Text;
                    Draw.Text(g, _after.Title, Fonts.Control, color, new Rectangle(r.Left, y + S(4), r.Width, S(22)), ContentAlignment.MiddleLeft);
                    Draw.Text(g, _after.Detail, Fonts.Small, T.TextSecondary, new Rectangle(r.Left, y + S(28), r.Width, Height - y - S(28)), ContentAlignment.TopLeft, 0f, true);
                }
            }
        }

        // The end of a way (no picture to wait for), or why the Prévia stops here.
        internal sealed class EndView : ThemedControl
        {
            private string _head = "", _body = "", _more = "";
            private bool _warn;
            public EndView() { TabStop = false; }
            private int S(int v) { return LogicalToDeviceUnits(v); }
            internal string Text2 { get { return _head + " | " + _body + (_more.Length > 0 ? " | " + _more : ""); } }
            public void Set(string head, string body, string more, bool warn)
            {
                _head = head ?? ""; _body = body ?? ""; _more = more ?? ""; _warn = warn;
                AccessibleName = Text2;
                Invalidate();
            }
            public int HeightAt(int width)
            {
                int w = Math.Max(S(60), width - S(44));
                return S(18) + S(26) + S(8) + Draw.MeasureWrappedHeight(_body, Fonts.Body, w) + (_more.Length > 0 ? S(8) + Draw.MeasureWrappedHeight(_more, Fonts.Small, w) : 0) + S(18);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var r = new Rectangle(0, 0, Width - 1, Height - 1);
                Draw.FillRounded(g, r, S(10), Theme.Blend(T.Input, T.Surface, 0.3));
                using (var pen = new Pen(Theme.Blend(T.Border, T.Text, 0.2), 1f) { DashStyle = DashStyle.Dash })
                using (var path = Draw.Rounded(r, S(10))) g.DrawPath(pen, path);
                int x = S(22), w = Math.Max(S(60), Width - S(44)), y = S(18);
                var color = _warn ? T.Warning : T.Text;
                Icons.Paint(g, Icons.Warning, new Rectangle(x, y + S(4), S(18), S(18)), color);
                Draw.Text(g, _head, Fonts.Caption, color, new Rectangle(x + S(26), y, w - S(26), S(26)), ContentAlignment.MiddleLeft);
                y += S(34);
                int bh = Draw.MeasureWrappedHeight(_body, Fonts.Body, w);
                Draw.Text(g, _body, Fonts.Body, T.TextSecondary, new Rectangle(x, y, w, bh + S(2)), ContentAlignment.TopLeft, 0f, true);
                y += bh + S(8);
                if (_more.Length > 0)
                    Draw.Text(g, _more, Fonts.Small, T.Muted, new Rectangle(x, y, w, Draw.MeasureWrappedHeight(_more, Fonts.Small, w) + S(2)), ContentAlignment.TopLeft, 0f, true);
            }
        }
    }
}
