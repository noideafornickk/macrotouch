using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: around the map: the flow's title with what is done with it, the line
    // under it (how it stands), the tools at the map's foot and what the page
    // says over the map.
    internal partial class FlowsPage
    {
        // ---- the header's row ----
        private readonly FlowTitle _title = new FlowTitle();
        private readonly IconButton _new = new IconButton { Icon = Icons.Plus, Caption = "Novo fluxo", Role = ButtonRole.Ghost, CaptionFont = Fonts.Control, AccessibleName = "Novo fluxo", Inset = 9 };
        private readonly IconButton _preview = new IconButton { Icon = Icons.Eye, Caption = "Prévia", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, AccessibleName = PreviewWords, Inset = 13 };
        private readonly IconButton _rehearse = new IconButton { Icon = Icons.Flask, Caption = "Testar", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, AccessibleName = "Testar no jogo", Inset = 13, MenuArrow = true };
        private readonly IconButton _setup = new IconButton { Icon = Icons.Sliders, Caption = "Ajustes", Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, AccessibleName = "Ajustes do fluxo", Inset = 13 };
        private readonly IconButton _run = new IconButton { Icon = Icons.Play, Caption = "Rodar", Role = ButtonRole.Accent, CaptionFont = Fonts.Control, Inset = 13, HintBox = true };
        private readonly IconButton _flowMore = new IconButton { Icon = Icons.More, Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, AccessibleName = "Mais opções do fluxo" };
        private ContextMenuStrip _moreMenu;   // the last menu of the page shown: one at a time
        private const string PreviewWords = "Prévia do fluxo, sem abrir o jogo";

        // The flow's name (what the title says), and its box while renaming.
        private string _flowName = "";
        private readonly TextField _txtName = new TextField { Placeholder = "Nome do fluxo", Visible = false, MaxLength = 60 };

        // ---- the line under it ----
        private readonly TitleLine _state = new TitleLine();
        private string _refused;               // why it did not start (null: nothing refused)
        private string _refusedCulprit = "";   // the reaction that is about ("" none)

        // ---- over the map ----
        private readonly ToolGroup _tools = new ToolGroup { AccessibleName = "Desfazer, refazer e fotos da rodada" };
        private readonly IconButton _undoFlow = new IconButton { Icon = Icons.Undo, Role = ButtonRole.Ghost, CornerRadius = 7, AccessibleName = "Desfazer edição do fluxo" };
        private readonly IconButton _redoFlow = new IconButton { Icon = Icons.Redo, Role = ButtonRole.Ghost, CornerRadius = 7, AccessibleName = "Refazer edição do fluxo" };
        // The photos of the flow's round, or a round to photograph.
        private readonly IconButton _recButton = new IconButton { Icon = Icons.Film, Role = ButtonRole.Ghost, CornerRadius = 7, CaptionFont = Fonts.SmallBold, Inset = 8 };
        private readonly IconButton _record = new IconButton { Icon = Icons.Film, Role = ButtonRole.Ghost, CornerRadius = 7, CaptionFont = Fonts.SmallBold, Inset = 8 };
        private readonly PageNotice _msg = new PageNotice { Visible = false };
        private bool _msgShown;

        private void InitializeHeader()
        {
            foreach (Control c in new Control[] { _title, _new, _preview, _rehearse, _setup, _run, _flowMore, _txtName, _state }) Content.Controls.Add(c);
            foreach (Control c in new Control[] { _undoFlow, _redoFlow, _recButton, _record }) _tools.Controls.Add(c);
            _map.Controls.Add(_tools);
            _map.Controls.Add(_msg);
            _title.Click += delegate { OpenFlowList(); };
            _new.Click += delegate { DoNew(); };
            _preview.Click += delegate { DoPreviewFlow(); };
            _rehearse.Click += delegate { OpenTestMenu(); };
            _setup.Click += delegate { ShowSettings(); };
            _run.Click += delegate { DoRunFlow(); };          // 3.5.8
            _flowMore.Click += delegate { OpenFlowMenu(); };
            _txtName.Accepted += delegate { EndRename(true); };
            _txtName.Cancelled += delegate { EndRename(false); };
            _txtName.LostFocus += delegate { if (_renaming) EndRename(true); };
            _state.Way.Click += delegate { if (_state.Now == TitleLine.Tone.Refused) ShowCulprit(); else DoDiagnoseFlow(); };
            _state.Dismiss.Click += delegate { CloseState(); };
            _undoFlow.Click += delegate { RestoreFlowEdit(false); };
            _redoFlow.Click += delegate { RestoreFlowEdit(true); };
            _recButton.Click += delegate { DoOpenRecording(null); };
            _record.Click += delegate { DoRecord(); };
            _msg.Click += delegate { Tell(null); };
            _tips.SetToolTip(_new, "Novo fluxo");
            _tips.SetToolTip(_rehearse, "Testar no jogo");
            _tips.SetToolTip(_setup, "Ajustes deste fluxo: até quando, tecla e fotos");
            _tips.SetToolTip(_flowMore, "Mais opções do fluxo");
            _tips.SetToolTip(_record, "Uma rodada inteira em fotos, para você apontar as telas que importam");
        }

        // ---- what the page says ----

        private void Say(string text)
        {
            _refused = null;        // 3.5.8: a new message is about something else
            _refusedCulprit = "";
            _msg.Good = false;
            _msg.Text = text ?? "";
            _msgShown = !string.IsNullOrEmpty(text);
            _msg.Visible = _msgShown;
            FillState();
        }

        private void Tell(string text) { Say(text); Relayout(); }

        // For the app (the recording's window opened from here): said on the
        // page, where the Controle's status line is out of sight.
        public void Notice(string text, bool good)
        {
            Say(text);
            _msg.Good = good;
            Relayout();
        }

        // 3.5.8: Rodar was refused (the app's start said no): said under the
        // title, with the way to the reaction it is about. Words that do not
        // fit there are said whole over the map.
        public void Refused(string headline, string detail, string culprit)
        {
            Say(null);
            _refused = string.IsNullOrEmpty(detail) ? headline ?? "" : detail;
            _refusedAs = string.IsNullOrEmpty(detail) || string.IsNullOrEmpty(headline) ? _refused : headline + ": " + detail;
            _refusedCulprit = culprit ?? "";
            ShowParts();
            Relayout();
            if (!_state.Cut) return;
            _msg.Text = _refusedAs;
            _msgShown = true;
            ShowParts();
            Relayout();
        }
        private string _refusedAs = "";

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

        // For the tests.
        internal string MessageText { get { return _refused != null ? _refusedAs : _msgShown ? _msg.Text : ""; } }
        internal bool CulpritShown { get { return _refused != null && _state.WayShown; } }
        internal TitleLine StateLine { get { return _state; } }
        internal IconButton RunButton { get { return _run; } }
        internal bool CanPutInSlot { get { return _flow != null && _main != null; } }
        internal FlowMap MapControl { get { return _map; } }
        internal ContextMenuStrip MenuShown { get { return _moreMenu; } }

        // ---- how the flow stands ----

        private FlowRunResult ResultNow { get { return _flow == null ? null : Host.FlowResultFor(_flowPath); } }

        private void FillState()
        {
            var result = ResultNow;
            if (_walk != null)
            {
                const string words = "Prévia: nada é enviado ao jogo.";
                _state.Set(TitleLine.Tone.Live, Icons.Eye, words + " As teclas de rodar ficam suspensas até você sair.", "", "");
                if (_state.Cut) _state.Set(TitleLine.Tone.Live, Icons.Eye, words, "", "");
                _tips.SetToolTip(_state, "");
                return;
            }
            if (_refused != null)
                _state.Set(TitleLine.Tone.Refused, Icons.Info, "Não começou. " + _refused, _refusedCulprit.Length > 0 || CanShowMain ? "Mostrar no mapa" : "", "Fechar o aviso");
            else if (result != null)
            {
                const string close = "Fechar o resultado e tirar as marcas do mapa";
                string icon = result.Problem ? Icons.Warning : Icons.Stop;
                _state.Set(TitleLine.Tone.Ended, icon, result.Said, "Diagnóstico", close);
                if (_state.Cut) _state.Set(TitleLine.Tone.Ended, icon, result.SaidBriefly, "", close);
            }
            else _state.Set(TitleLine.Tone.Plain, "", FitState(_state.Width), "", "");
            _tips.SetToolTip(_state, _refused != null ? _refusedAs : result != null ? result.Said : _stateParts == null ? "" : string.Join(" · ", _stateParts));
        }

        // Refused with no macro to start with: the map shows where it goes.
        private bool CanShowMain { get { return _flow != null && _main == null && string.IsNullOrEmpty(_refusedCulprit); } }

        // Where it plays, how much there is of it, and until when it runs.
        private string[] _stateParts;
        private string[] StateParts(Flow f)
        {
            var parts = new List<string>();
            if (_main != null) parts.Add(_main.IsDesktop && _main.AppName.Length > 0 ? "Tela do PC · " + _main.AppName : _main.TargetLabel);
            else parts.Add(string.IsNullOrEmpty(f.Main) ? "Falta o macro que começa o fluxo" : "O macro que começa o fluxo não está na Biblioteca");
            int all = f.AllReactions().Count;   // 3.5: every one, in every branch
            int stages = _places == null ? 1 : _places.Stages;
            parts.Add((stages == 1 ? "1 etapa" : stages + " etapas") + ", " + (all == 0 ? "nenhuma reação" : all == 1 ? "1 reação" : all + " reações"));
            parts.Add(f.LoopMode == "time" ? "termina depois de " + f.MaxMinutes + " min" : "roda até você parar");
            return parts.ToArray();
        }

        // Where it plays gives way first: the rest is what the map is about.
        private string FitState(int room)
        {
            if (_stateParts == null) return "";
            int from = 0;
            for (; from < _stateParts.Length - 1; from++)
                if (Draw.MeasureText(string.Join(" · ", _stateParts, from, _stateParts.Length - from), Fonts.Small, 0f).Width + P(4) <= room) break;
            if (_main == null) from = 0;
            return string.Join(" · ", _stateParts, from, _stateParts.Length - from);
        }

        private void CloseState()
        {
            if (_refused != null) { Tell(null); return; }
            CloseResult();
        }

        private void CloseResult()
        {
            if (_flowPath != null) Host.DismissFlowResult(_flowPath);
            ShowParts();
            FillMap();
            Relayout();
        }

        private void ShowCulprit()
        {
            string id = _refusedCulprit;
            if (_flow == null) return;
            if (string.IsNullOrEmpty(id))
            {
                if (CanShowMain) _map.FocusOn("", 0.9);
                return;
            }
            if (_flow.FindReaction(id) == null) return;
            ChooseReaction(id);
            if (!_detailsOpen) ToggleDetails();
            _map.FocusOnReaction(id, 0.8);
        }

        // ---- Rodar, Testar, ⋯ ----

        private void DoRunFlow()
        {
            if (_flow == null) return;
            if (Host.FlowIsRunning(_flowPath)) { Host.StopFlow(); ShowParts(); Relayout(); return; }
            if (!ResolveDraft()) return;
            if (string.IsNullOrEmpty(_flow.Main)) { Refused("", "Falta o macro que roda primeiro.", ""); return; }
            string why;
            if (!Host.RunFlow(_flowPath, out why) && why != null) Refused("", why, "");
        }

        // The two ways of testing, each with what it does to the game.
        private void OpenTestMenu()
        {
            if (_flow == null) return;
            if (_moreMenu != null) _moreMenu.Dispose();
            var menu = _moreMenu = AppMenu.Create(Host.Theme);
            AppMenu.Explained(menu, "Eu jogo, ele observa", "Mostra o que reconheceria. Nada é clicado.", Icons.Eye, delegate { DoRehearse(false); }).Name = "watch";
            AppMenu.Explained(menu, "Ele joga e pergunta", "Joga de verdade. Na primeira vez de cada reação, pergunta por cima do jogo.", Icons.Play, delegate { DoRehearse(true); }).Name = "play";
            ShowUnder(menu, _rehearse);
        }

        private void DoRehearse(bool mainPlays)
        {
            if (!ResolveDraft()) return;
            if (_flow == null) return;
            string why;
            if (!Host.Rehearse(_flowPath, out why, mainPlays) && why != null) Tell(why);
        }

        private void ShowUnder(ContextMenuStrip menu, Control by)
        {
            AppMenu.Show(menu, by, new Point(by.Width - menu.PreferredSize.Width, by.Height + P(4)), Host.Theme);
        }

        // 3.5.15: ⋯ beside Rodar: what is done with the flow itself.
        private void OpenFlowMenu()
        {
            if (_moreMenu != null) _moreMenu.Dispose();
            var menu = _moreMenu = AppMenu.Create(Host.Theme);
            bool has = _flow != null;
            AppMenu.Add(menu, "Renomear", Icons.Pencil, delegate { BeginRename(); }, has).Name = "rename";
            AppMenu.Add(menu, "Ir para uma etapa…", Icons.List, OpenStageList, has, false, false, "Ctrl+L").Name = "stages";
            AppMenu.Add(menu, "Exportar…", Icons.Export, delegate { if (ResolveDraft()) DoExport(); }, has).Name = "export";
            AppMenu.Add(menu, "Diagnóstico", Icons.Info, delegate { DoDiagnoseFlow(); }, has).Name = "diagnose";
            // The map of 3.5, lying down, until the new one has been used for a while.
            AppMenu.Add(menu, "Mapa antigo, deitado", Icons.Map, delegate { ChangeMapKind(); }, has, false, Host.Settings.FlowMapClassic).Name = "classic";
            AppMenu.Separator(menu);
            AppMenu.Add(menu, "Mandar para a Lixeira…", Icons.Trash, delegate { if (ResolveDraft()) DoTrash(); }, _flowPath != null, true).Name = "trash";
            ShowUnder(menu, _flowMore);
        }

        private void ChangeMapKind()
        {
            Host.Settings.FlowMapClassic = !Host.Settings.FlowMapClassic;
            string error;
            bool saved = Host.SaveSettings(out error);
            FillMap();
            _map.Fit();
            Relayout();
            _map.Invalidate();
            if (!saved) Notice("O mapa escolhido vale até fechar o aplicativo. " + error, false);
        }

        // ---- the key that runs it ----

        internal void RefreshFlowShortcut()
        {
            if (IsDisposed || Disposing || _flow == null) return;
            _keyLine.Key = Host.FlowPlayKeyText ?? "";
            Relayout();
        }

        internal string ShortcutBlock
        {
            get
            {
                if (_listFailed) return "Atualize a lista antes de usar o atalho.";
                if (_walk != null) return "Atalho pausado durante a prévia";
                if (_renaming || (_options != null && _options.HasChanges)) return "Atalho pausado durante a edição";
                return "";
            }
        }

        // ---- layout ----

        // How much the row gave up to fit: 0 nothing; 1 Novo fluxo, Testar and
        // Ajustes keep their icons only (their tooltips and names stay); 2 the
        // key inside Rodar; 3 Prévia its icon only.
        private int _headStep;

        private string PreviewCaption(bool returning)
        {
            return _headStep >= 3 ? "" : !returning ? "Prévia" : _headStep >= 1 ? "Voltar" : "Voltar à prévia";
        }

        // Its name says the return too (the row may leave it its icon only).
        private static string PreviewName(bool returning)
        {
            return returning ? "Voltar à prévia: retomar de onde ela parou" : PreviewWords;
        }

        private int ArrangeHeaderRow(int x0, int y, int w)
        {
            int bh = P(32), gap = P(8);
            bool returning = ReturningToPreview;
            string key = _flow != null && ShortcutBlock.Length == 0 ? Host.FlowPlayKeyText ?? "" : "";
            _tips.SetToolTip(_run, _run.Caption + (key.Length == 0 ? "" : ". No jogo, a tecla " + key + " faz o mesmo") + ". O macro do Controle não muda.");
            IconButton[] row = _walk != null ? new[] { _walkLeave } : _flow == null ? new[] { _flowMore } : new[] { _flowMore, _run, _setup, _rehearse, _preview };
            int need = 0;
            for (_headStep = 0; ; _headStep++)
            {
                _new.Caption = _headStep >= 1 ? "" : "Novo fluxo";
                _rehearse.Caption = _headStep >= 1 ? "" : "Testar";
                _setup.Caption = _headStep >= 1 ? "" : "Ajustes";
                _run.Hint = key.Length == 0 || _headStep >= 2 ? "" : "tecla " + key;
                _preview.Caption = PreviewCaption(returning);
                _preview.AccessibleName = PreviewName(returning);
                need = -gap;
                foreach (var b in row) need += HeadWidth(b) + gap;
                if (_headStep == 3 || w - need - P(12) >= TitleNeed()) break;
            }
            // Still no room for the title beside them: the actions go to a row of
            // their own under it (the title keeps the whole width).
            bool twoRows = w - need - P(12) < P(150);
            int x = x0 + w, ay = twoRows ? y + P(54) : y;
            foreach (var b in row)
            {
                int bw = HeadWidth(b);
                b.Bounds = new Rectangle(x - bw, ay, bw, bh);
                x -= bw + gap;
            }
            int nw = _new.Caption.Length == 0 ? P(30) : _new.NaturalWidth;
            int titleRoom = Math.Max(P(60), (twoRows ? x0 + w : x) - x0 - nw - P(6));
            // (The name starts P(4) inside its button.)
            _title.Quiet = _walk != null;
            _title.Bounds = new Rectangle(x0 - P(4), y, Math.Min(Math.Max(P(60), _title.NaturalWidth), titleRoom), _title.NameHeight);
            _new.Bounds = new Rectangle(_title.Right + P(4), y, nw, _title.NameHeight);
            if (_renaming) _txtName.Bounds = new Rectangle(x0, y - P(1), Math.Max(P(160), Math.Min(P(360), titleRoom)), P(30));
            // How it stands, under the title: the whole width.
            _state.Bounds = new Rectangle(x0, twoRows ? y + bh - P(2) : y + bh, w, P(17));
            FillState();
            return twoRows ? P(54) + bh : bh + P(21);
        }

        // What the title asks beside the actions: its name and "+", at most what a long name may have.
        private int TitleNeed()
        {
            return Math.Min(P(230), _title.NaturalWidth) + P(4) + (_new.Caption.Length == 0 ? P(30) : _new.NaturalWidth);
        }

        private int HeadWidth(IconButton b)
        {
            if (!string.IsNullOrEmpty(b.Caption)) return b.WidthWithHint;
            return b.MenuArrow ? P(52) : P(34);
        }

        // At the map's foot: the history and the round's photos on the left;
        // the zoom, painted by the map, on the right, with the way back to the
        // panel when it is folded. The photos' words give way first.
        private void ArrangeMapTools()
        {
            bool folded = _detailsToggle.Parent == _map;
            _map.ZoomCompact = _map.Width < P(560);
            _map.HeadTitle = true;
            _map.HeadReserve = _map.HeadRight = _map.GroupExtra = 0;
            _detailsToggle.Caption = folded ? "Detalhes" : "";
            if (folded)
            {
                int tw = _detailsToggle.NaturalWidth;
                if (_map.Overview)
                {
                    _map.GroupExtra = tw + P(7);
                    var g = _map.ZoomGroup;
                    _detailsToggle.Bounds = new Rectangle(g.Right - P(3) - tw, g.Top + P(3), tw, g.Height - P(6));
                }
                else
                {
                    _detailsToggle.Bounds = new Rectangle(_map.Width - P(6) - tw, P(2), tw, P(26));
                    _map.HeadRight = tw + P(8);
                }
            }
            int h = P(34), by = P(3), bh = h - P(6), x = by;
            _undoFlow.Bounds = new Rectangle(x, by, P(30), bh);
            _redoFlow.Bounds = new Rectangle(_undoFlow.Right, by, P(30), bh);
            _tools.Dividers.Clear();
            _tools.Dividers.Add(_redoFlow.Right + P(3));
            var lead = _rec != null ? _recButton : _record;
            int most = (_map.Overview ? _map.ZoomGroup.Left : _map.Width) - P(10) - P(8) - _redoFlow.Right - P(10);
            foreach (string words in _rec != null ? new[] { "Fotos da rodada", "Fotos", "" } : new[] { "Fotografar uma rodada", "Fotografar", "" })
            {
                lead.Caption = words;
                if (words.Length == 0 || (lead.NaturalWidth <= most && !(_map.ZoomCompact && words.Length > 10))) break;
            }
            lead.AccessibleName = _rec != null ? "Abrir as fotos da rodada" : "Fotografar uma rodada";
            lead.Bounds = new Rectangle(_redoFlow.Right + P(7), by, lead.Caption.Length == 0 ? P(30) : lead.NaturalWidth, bh);
            _tools.Bounds = new Rectangle(P(10), _map.Height - P(10) - h, lead.Right + by, h);
            _tools.Invalidate();
            _map.CoveredBelow = _map.Overview ? 0 : P(52);
            if (_walk != null) { if (folded) _detailsToggle.BringToFront(); return; }
            _tools.BringToFront();
            if (folded) _detailsToggle.BringToFront();
        }

        // What the page says, over the map's foot (or under the header, with no
        // map): in the middle, as wide as its words.
        private void ArrangeNotice(int x0, int y, int w)
        {
            if (!_msgShown) return;
            Control home = _flow != null ? (Control)_map : _flows.Count == 0 ? (Control)_welcome : Content;
            if (_msg.Parent != home) home.Controls.Add(_msg);
            int room = home == Content ? w : home.Width;
            var size = _msg.SizeFor(Math.Min(P(620), room - P(24)));
            _msg.Bounds = home != Content ? new Rectangle((room - size.Width) / 2, Math.Max(P(8), home.Height - P(home == _map ? 54 : 16) - size.Height), size.Width, size.Height)
                                          : new Rectangle(x0, y, size.Width, size.Height);
            _msg.BringToFront();
        }
    }
}
