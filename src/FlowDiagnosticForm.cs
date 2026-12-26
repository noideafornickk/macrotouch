using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // Configuration is frozen at opening; runtime reads immutable snapshots.
    // No capture, Player construction, input or writes belong in this dialog.
    internal sealed class FlowDiagnosticForm : ChromeForm
    {
        private readonly TextLabel _heading = new TextLabel { Font = Fonts.Heading, Ellipsis = true };
        private readonly TextLabel _notice = Label("Somente leitura · este painel não executa ações. Na Tela do PC, sair do jogo pode pausar o fluxo; volte ao jogo ao terminar.", Fonts.Small, true);
        private readonly ScrollHost _scroll = new ScrollHost();
        // InputStyle bypasses ChromeForm's translucent-photo card policy.
        // These information surfaces stay opaque even over custom artwork.
        private readonly Card _configCard = new Card { InputStyle = true };
        private readonly Card _runtimeCard = new Card { InputStyle = true };
        private readonly Card _historyCard = new Card { InputStyle = true };
        private readonly TextLabel _configTitle = Label("Configuração selecionada", Fonts.Caption, false);
        private readonly PictureBox _picture = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, TabStop = false, BackColor = Color.Transparent };
        private readonly TextLabel _pictureNote = Label("", Fonts.Small, true);
        private readonly TextLabel _summary = Label("", Fonts.Body, false);
        private readonly TextLabel _config = Label("", Fonts.Small, true);
        private readonly IconButton _configToggle = Button("Ver detalhes da configuração");
        private readonly TextLabel _runtimeTitle = Label("Execução atual", Fonts.Caption, false);
        private readonly TextLabel _status = Label("", Fonts.Caption, false);
        private readonly TextLabel _detail = Label("", Fonts.Body, false);
        private readonly TextLabel _evidence = Label("", Fonts.Small, true);
        private readonly IconButton _evidenceToggle = Button("Ver detalhes da observação");
        private readonly TextLabel _historyTitle = Label("Registros anteriores", Fonts.Caption, false);
        private readonly TextLabel _historySummary = Label("", Fonts.Small, true);
        private readonly TextLabel _history = Label("", Fonts.Body, false);
        private readonly IconButton _historyToggle = Button("Ver registros anteriores");
        private readonly IconButton _close = new IconButton { Caption = "Fechar diagnóstico", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control };
        private readonly Timer _timer = new Timer { Interval = 500 };
        private readonly Func<FlowDiagnosticSnapshot> _read;
        private readonly string _reactionId, _description, _savedEvidence;
        private string _rendered;
        private bool _ready, _arranging, _configExpanded, _evidenceExpanded, _historyExpanded, _hasHistory, _active;

        internal FlowDiagnosticForm(Theme theme, Settings settings, Flow flow, string reactionId, string nodeId, Func<FlowDiagnosticSnapshot> read)
        {
            _read = read;
            _reactionId = reactionId ?? "";
            var frozen = flow == null ? null : flow.Clone();
            var reaction = frozen == null ? null : frozen.FindReaction(_reactionId);
            _description = FlowDiagnostics.Describe(frozen, _reactionId, nodeId);
            _savedEvidence = SavedEvidence(reaction);
            Text = "Diagnóstico do fluxo";
            Bar.Title = "MacroTouch";
            Bar.Subtitle = "Diagnóstico do fluxo";
            Bar.ShowAppDot = true;
            Frosted = true;
            SmokesOwner = true;
            ShowInTaskbar = false;
            AllowMinimize = false;
            KeyPreview = true;
            bool stage = frozen != null && reaction == null && string.IsNullOrEmpty(_reactionId);
            _heading.Text = stage ? "Etapa · " + NodeName(frozen, nodeId) :
                reaction == null ? "Fluxo" : frozen.DisplayNameOf(reaction);
            _summary.Text = stage ? FlowScope.Summary(frozen, nodeId, true) : ConfigurationSummary(frozen, reaction);
            _config.Text = "Configuração ao abrir:\r\n" + _description + (reaction == null ? "" :
                "\r\nOnde procura: " + (reaction.Where == "all" ? "na tela toda" : "perto do lugar do recorte") + " · precisão: " + reaction.MinScore + "%.");
            LoadThumbnail(reaction);
            if (stage) _pictureNote.Text = "O que pode mudar esta etapa";
            foreach (Control c in new Control[] { _heading, _notice, _scroll, _close }) Controls.Add(c);
            foreach (Control c in new Control[] { _configCard, _runtimeCard, _historyCard }) _scroll.Content.Controls.Add(c);
            foreach (Control c in new Control[] { _configTitle, _picture, _pictureNote, _summary, _configToggle, _config }) _configCard.Controls.Add(c);
            foreach (Control c in new Control[] { _runtimeTitle, _status, _detail, _evidenceToggle, _evidence }) _runtimeCard.Controls.Add(c);
            foreach (Control c in new Control[] { _historyTitle, _historySummary, _historyToggle, _history }) _historyCard.Controls.Add(c);
            _picture.AccessibleName = "Recorte salvo da reação, não é uma captura atual";
            _configCard.AccessibleName = "Configuração selecionada ao abrir";
            _runtimeCard.AccessibleName = "Execução atual";
            _historyCard.AccessibleName = "Registros anteriores, não são leitura atual";
            _close.AccessibleName = "Fechar diagnóstico e voltar ao fluxo";
            _configToggle.Click += delegate { _configExpanded = !_configExpanded; ArrangeBody(); };
            _evidenceToggle.Click += delegate { _evidenceExpanded = !_evidenceExpanded; ArrangeBody(); };
            _historyToggle.Click += delegate { _historyExpanded = !_historyExpanded; ArrangeBody(); };
            _close.Click += delegate { Close(); };
            _timer.Tick += delegate { if (!IsDisposed && !Disposing) RefreshEvidence(); };
            Shown += delegate { RefreshEvidence(); _timer.Start(); };
            FormClosed += delegate { _timer.Stop(); };
            StartPosition = FormStartPosition.CenterParent;
            var area = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(P(680), Math.Max(1, area.Width - P(32))), Math.Min(P(610), Math.Max(1, area.Height - P(32))));
            ApplyChrome(theme ?? Theme.Preset("Escuro"), settings);
            DialogPlacement.Track(this);
            _ready = true;
            RefreshEvidence();
            ArrangeBody();
        }

        private static TextLabel Label(string text, Font font, bool secondary)
        { return new TextLabel { Text = text, Font = font, Secondary = secondary, Wrap = true, TextAlign = ContentAlignment.TopLeft }; }
        private static IconButton Button(string caption)
        { return new IconButton { Caption = caption, CaptionFont = Fonts.Control, Role = ButtonRole.Ghost }; }
        private int P(int value) { return LogicalToDeviceUnits(value); }
        private static string MacroName(string file)
        { return string.IsNullOrEmpty(file) ? "macro não escolhido" : Path.GetFileNameWithoutExtension(file); }
        private static string NodeName(Flow flow, string nodeId)
        {
            if (flow == null) return "caixa não disponível";
            var node = flow.FindNode(nodeId ?? "");
            if (!string.IsNullOrEmpty(nodeId) && node == null) return "caixa não disponível";
            return node == null ? MacroName(flow.Main) : node.IsWatch ? "Espera a próxima reação" : MacroName(node.Macro);
        }
        private static string ConfigurationSummary(Flow flow, Reaction reaction)
        {
            if (reaction == null) return "Escolha uma reação no mapa para consultar a imagem, a ação e o caminho configurados.";
            string text = reaction.Everywhere ? "Onde vale · no fluxo todo, menos nas caixas em que foi desligada." : "Onde vale · na caixa " + NodeName(flow, flow.NodeOf(reaction.Id)) + ".";
            if (reaction.Off) text += " Reação desligada.";
            int clicks = reaction.Clicks == null ? 0 : reaction.Clicks.Count;
            text += "\r\nFaz · " + (reaction.Act == "macro" ? "roda “" + MacroName(reaction.Macro) + "” uma vez." :
                reaction.Act == "none" ? "só olha: não envia clique nem tecla." : clicks == 1 ? "1 clique, no ponto marcado." : clicks + " cliques, nos pontos marcados.");
            if (reaction.ActDelayMs > 0) text += " Espera " + FlowPreviewSession.WaitText(reaction.ActDelayMs) + " antes da ação.";
            string next;
            switch (reaction.Then)
            {
                case "switch": next = reaction.Next == null ? "falta escolher a caixa para onde ela passa." : "passa para “" + NodeName(flow, reaction.Next.Id) + "”."; break;
                case "back": next = "volta a “" + NodeName(flow, reaction.BackTo) + "”, do primeiro passo."; break;
                case "restart": next = "recomeça a caixa em que ela agir, do primeiro passo."; break;
                case "stop": next = "para o fluxo."; break;
                default: next = "segue a caixa de onde parou; se o macro de uma vez já rodou, continua esperando."; break;
            }
            if (reaction.Where == "all" && reaction.Act == "clicks")
                text += " Mesmo se a imagem mudar de lugar, o clique usa o ponto gravado.";
            return text + "\r\nDepois · " + next;
        }
        private static string SavedEvidence(Reaction reaction)
        {
            if (reaction == null || string.IsNullOrEmpty(reaction.Checked)) return "";
            bool matches = reaction.EvidenceMatches;
            return "Ensaio anterior salvo: " + (reaction.Checked == "ok" ? "confirmado naquela ocasião." : "marcado para revisão naquela ocasião.") +
                (!matches ? " A configuração mudou desde aquele ensaio." :
                 reaction.Checked == "bad" ? " O recorte e os critérios de imagem continuam os mesmos." :
                 " A configuração ainda corresponde à assinatura daquele ensaio.") +
                (string.IsNullOrEmpty(reaction.CheckedNote) ? "" : "\r\nNota registrada: " + reaction.CheckedNote) +
                "\r\nNão é uma observação desta execução nem uma garantia de reconhecimento.";
        }
        private void LoadThumbnail(Reaction reaction)
        {
            if (reaction == null) { _pictureNote.Text = "Nenhuma reação selecionada."; return; }
            int count = reaction.Images == null ? 0 : reaction.Images.Count;
            for (int i = 0; i < count; i++)
            {
                var source = reaction.Images[i];
                if (source == null) continue;
                try
                {
                    var pixels = Pixels.FromPngBase64(source.Png, ImageFind.MaxSide);
                    if (pixels == null || pixels.Width != source.W || pixels.Height != source.H) continue;
                    _picture.Image = pixels.ToBitmap();
                    _pictureNote.Text = "Recorte salvo · imagem " + (i + 1) + " de " + count + ". Não é a tela atual.";
                    return;
                }
                catch { }
            }
            _pictureNote.Text = count == 0 ? "Nenhuma imagem ensinada nesta reação." : "O recorte salvo não pôde ser aberto. Nenhuma imagem foi avaliada.";
        }

        internal void RefreshEvidence()
        {
            if (IsDisposed || Disposing) return;
            FlowDiagnosticSnapshot snapshot = null;
            bool failed = false;
            try { if (_read != null) snapshot = _read(); } catch { failed = true; }
            string status, detail, evidence, historical = _savedEvidence;
            _active = snapshot != null && snapshot.Active;
            if (!_active)
            {
                status = failed ? "Leitura da execução indisponível" : "Sem observação ativa deste fluxo";
                detail = failed ? "Não foi possível obter o estado da execução. Não há leitura atual para confirmar reconhecimento." :
                    "As leituras aparecem ao executar ou ensaiar este fluxo. Nenhuma imagem está sendo avaliada por este painel.";
                evidence = "A prévia offline não valida reconhecimento visual.";
                if (snapshot != null)
                {
                    historical += (historical.Length == 0 ? "" : "\r\n\r\n") + "Última rodada encerrada · " + snapshot.Title + "\r\n" + snapshot.Detail;
                    var old = snapshot.ForReaction(_reactionId);
                    if (old != null) historical += "\r\nReação selecionada naquela rodada: " + old.Detail + (old.Measured ? "\r\nSemelhança medida naquela rodada: " + old.Score + "%." : "");
                    if (snapshot.ObservedAtUtc != default(DateTime)) historical += "\r\nRegistro: " + snapshot.ObservedAtUtc.ToString("dd/MM/yyyy HH:mm:ss") + " UTC.";
                    historical += "\r\nRodada encerrada; esses valores não representam uma leitura atual.";
                }
            }
            else
            {
                status = snapshot.Title;
                detail = snapshot.Detail + "\r\nCaixa olhada agora: " + (string.IsNullOrEmpty(snapshot.NodeName) ? "o principal" : snapshot.NodeName) + ".";
                var row = snapshot.ForReaction(_reactionId);
                if (row != null)
                {
                    detail += "\r\n\r\nReação selecionada: " + row.Detail;
                    if (row.Measured)
                        detail += "\r\n" + (row.Found ? "Imagem encontrada" : "Imagem não encontrada") +
                            " · Semelhança medida: " + row.Score + "%.";
                    if (row.State == "matched")
                        detail += "\r\nO reconhecimento sozinho não confirma que a reação foi executada.";
                    else if (row.Measured && row.Found) detail += "\r\nA reação ainda aguarda outra condição.";
                }
                else if (_reactionId.Length > 0)
                    detail += "\r\n\r\nNão há observação desta reação na execução atual. A configuração pode ter mudado depois do início.";
                evidence = snapshot.ObservedAtUtc == default(DateTime) ? "Ainda sem captura observada nesta caixa." :
                    "Última tentativa de captura registrada: " + snapshot.ObservedAtUtc.ToString("dd/MM/yyyy HH:mm:ss") + " UTC. É um registro, não uma leitura contínua.";
                evidence += "\r\nA configuração deste painel é a cópia ao abrir; a execução mantém a configuração com que começou.";
            }
            string rendered = status + "\n" + detail + "\n" + evidence + "\n" + historical;
            if (_rendered == rendered) return;
            _rendered = rendered;
            _status.Text = status;
            _detail.Text = detail;
            _evidence.Text = evidence;
            _history.Text = historical;
            _hasHistory = historical.Length > 0;
            _historySummary.Text = "Evidências de outra ocasião. Não indicam o que está na tela agora.";
            ArrangeBody();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (_ready) ArrangeBody(); }
        protected override void OnDpiChanged(DpiChangedEventArgs e) { base.OnDpiChanged(e); if (_ready) ArrangeBody(); }
        private int PlaceLabel(TextLabel label, int x, int y, int width)
        {
            label.Bounds = new Rectangle(x, y, width, Draw.MeasureWrappedHeight(label.Text, label.Font, width) + P(4));
            return label.Bottom + P(8);
        }
        private int PlaceToggle(IconButton button, int x, int y, int width)
        {
            button.Bounds = new Rectangle(x, y, Math.Min(width, P(270)), P(32));
            return button.Bottom + P(6);
        }
        private void ArrangeBody()
        {
            if (!_ready || _arranging) return;
            _arranging = true;
            try
            {
                int pad = P(18), width = Math.Max(P(100), ClientSize.Width - pad * 2), y = Bar.Bottom + P(12);
                _heading.Bounds = new Rectangle(pad, y, width, P(28));
                y = _heading.Bottom + P(6);
                _notice.Bounds = new Rectangle(pad, y, width, Draw.MeasureWrappedHeight(_notice.Text, _notice.Font, width) + P(4));
                _close.Bounds = new Rectangle(ClientSize.Width - pad - P(160), ClientSize.Height - pad - P(34), P(160), P(34));
                y = _notice.Bottom + P(12);
                _scroll.Bounds = new Rectangle(pad, y, width, Math.Max(0, _close.Top - y - P(12)));
                int cardWidth = Math.Max(P(90), width - P(12)), inset = P(14), inner = Math.Max(P(60), cardWidth - inset * 2), top = 0;
                _configCard.Bounds = new Rectangle(0, top, cardWidth, P(100));
                int row = PlaceLabel(_configTitle, inset, inset, inner);
                _picture.Visible = _picture.Image != null;
                if (_picture.Image != null)
                {
                    _picture.Bounds = new Rectangle(inset, row, Math.Min(inner, P(220)), P(82));
                    row = _picture.Bottom + P(6);
                }
                row = PlaceLabel(_pictureNote, inset, row, inner);
                row = PlaceLabel(_summary, inset, row, inner);
                _configToggle.Caption = _configExpanded ? "Recolher detalhes da configuração" : "Ver detalhes da configuração";
                row = PlaceToggle(_configToggle, inset, row, inner);
                _config.Visible = _configExpanded;
                if (_configExpanded) row = PlaceLabel(_config, inset, row, inner);
                _configCard.Height = row + inset - P(6);
                top = _configCard.Bottom + P(12);
                _runtimeCard.Bounds = new Rectangle(0, top, cardWidth, P(100));
                row = PlaceLabel(_runtimeTitle, inset, inset, inner);
                row = PlaceLabel(_status, inset, row, inner);
                row = PlaceLabel(_detail, inset, row, inner);
                _evidenceToggle.Visible = _active;
                _evidenceToggle.Caption = _evidenceExpanded ? "Recolher detalhes da observação" : "Ver detalhes da observação";
                if (_active) row = PlaceToggle(_evidenceToggle, inset, row, inner);
                _evidence.Visible = _active && _evidenceExpanded;
                if (_active && _evidenceExpanded) row = PlaceLabel(_evidence, inset, row, inner);
                _runtimeCard.Height = row + inset - P(6);
                top = _runtimeCard.Bottom + P(12);
                _historyCard.Visible = _hasHistory;
                _historyCard.Bounds = new Rectangle(0, top, cardWidth, P(100));
                if (_hasHistory)
                {
                    row = PlaceLabel(_historyTitle, inset, inset, inner);
                    row = PlaceLabel(_historySummary, inset, row, inner);
                    _historyToggle.Caption = _historyExpanded ? "Recolher registros anteriores" : "Ver registros anteriores";
                    row = PlaceToggle(_historyToggle, inset, row, inner);
                    _history.Visible = _historyExpanded;
                    if (_historyExpanded) row = PlaceLabel(_history, inset, row, inner);
                    _historyCard.Height = row + inset - P(6);
                    top = _historyCard.Bottom + P(12);
                }
                _scroll.ContentHeight = top;
            }
            finally { _arranging = false; }
        }
        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref message, keyData);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Stop(); _timer.Dispose();
                var image = _picture.Image; _picture.Image = null;
                if (image != null) image.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
