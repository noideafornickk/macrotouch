using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.6: how the Biblioteca shows itself: the header, the items in groups
    // and the panel with the one chosen. Reading and changing the files is in
    // OtherPages.cs; the list itself, in LibraryList.cs.
    internal partial class LibraryPage
    {
        // ---- the header ----
        private readonly TextLabel _title = new TextLabel { Text = "Biblioteca", Font = Fonts.Page, Halo = true };
        private readonly Segmented _filter = new Segmented { ItemPadding = 13, AccessibleName = "O que mostrar" };
        private readonly IconButton _import = Tool(Icons.Import, "Importar", "Importar um macro ou um fluxo");
        private readonly IconButton _new = Tool(Icons.Plus, "Novo", "Novo macro, autoclique ou fluxo");
        private readonly IconButton _more = Tool(Icons.More, "", "Abrir a pasta, Lixeira");
        private readonly IconButton _leave = new IconButton { Icon = Icons.Left, Role = ButtonRole.Ghost, AccessibleName = "Voltar à Biblioteca" };
        private readonly IconButton _empty = Tool(Icons.Trash, "Esvaziar…", "Esvaziar a Lixeira");
        private readonly IconButton _retryTrash = Tool("", "Tentar de novo", "Ler a Lixeira de novo");

        // ---- the list, on its card ----
        private readonly Card _listCard = new Card { Radius = 12 };
        private readonly MacroList _list = new MacroList();
        // The macros the filter leaves out because they are kept in a flow.
        private readonly IconButton _kept = new IconButton { Role = ButtonRole.Ghost, CaptionFont = Fonts.SmallBold, Inset = 10, CornerRadius = 7 };

        // ---- the panel, with what is chosen ----
        private enum Kind { None, Macro, Auto, Flow, Broken, Trash }
        private Kind _kind;
        private readonly Card _side = new Card { Radius = 12 };
        private readonly IconButton _sideBack = new IconButton { Icon = Icons.Left, Role = ButtonRole.Ghost, AccessibleName = "Voltar" };
        private readonly IconButton _sideMore = new IconButton { Icon = Icons.More, Role = ButtonRole.Ghost, AccessibleName = "Mais ações" };
        private readonly TextLabel _name = new TextLabel { Font = Fonts.Heading, Wrap = true, Ellipsis = true, TextAlign = ContentAlignment.TopLeft };
        private readonly TextLabel _details = new TextLabel { Font = Fonts.Small, Muted = true, Tag = "muted", Wrap = true, Ellipsis = true, TextAlign = ContentAlignment.TopLeft };
        private readonly TextField _txtName = new TextField { Placeholder = "Nome", Visible = false, MaxLength = 60 };
        private readonly ScrollHost _body = new ScrollHost();
        private readonly TextLabel _screensCap = new TextLabel { Text = "Telas que ele reconhece", Font = Fonts.Eyebrow, Secondary = true };
        private readonly ScreensPeek _peek = new ScreensPeek();
        private readonly StepPhoto _points = new StepPhoto { Plain = true, SaysAlways = true };
        private readonly NoteBox _note = new NoteBox { Warn = true };
        private readonly TextLabel _phrase = new TextLabel { Font = Fonts.Body, Secondary = true, Wrap = true, TextAlign = ContentAlignment.TopLeft };
        private readonly TextLabel _usesCap = new TextLabel { Font = Fonts.Eyebrow, Secondary = true };
        private readonly List<FieldButton> _uses = new List<FieldButton>();         // made as they are needed, then kept
        private readonly List<Action> _usesDo = new List<Action>();
        private readonly List<ScreenRow> _screenRows = new List<ScreenRow>();
        private readonly IconButton _use = new IconButton { Role = ButtonRole.Accent, CaptionFont = Fonts.Control, Middle = true };
        private readonly IconButton _second = new IconButton { Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, Middle = true };
        private Action _useDo, _secondDo;
        private FlowScreens _screens;            // the flow chosen's (null: something else is)
        private bool _screensOpen, _renaming;
        private readonly MacroPicture _picture = new MacroPicture();

        // ---- the whole page for one thing: nothing yet, or no way to read it ----
        private readonly Card _wholeCard = new Card { Radius = 12 };
        private readonly CenterView _whole = new CenterView { Boxed = false, Tile = true, BodyWidth = 470 };
        private readonly IconButton _first = new IconButton { Icon = Icons.Record, Caption = "Gravar o primeiro macro", Role = ButtonRole.Accent, Inset = 18 };
        private readonly IconButton _firstImport = new IconButton { Icon = Icons.Import, Caption = "Importar um arquivo" };
        private readonly IconButton _firstTrash = new IconButton { Icon = Icons.Trash, Caption = "Ver a Lixeira", Role = ButtonRole.Ghost };
        private readonly IconButton _retry = new IconButton { Caption = "Tentar de novo", Role = ButtonRole.Accent, Inset = 18 };
        private readonly IconButton _folder = new IconButton { Icon = Icons.Folder, Caption = "Abrir a pasta" };
        private readonly IconButton _retreat = new IconButton { Icon = Icons.Left, Caption = "Voltar à Biblioteca" };
        private string _wholeAs = "";

        private readonly PageNotice _msg = new PageNotice { Visible = false };
        private bool _msgShown;
        private readonly ToolTip _tips = new ToolTip();
        private ContextMenuStrip _menu;          // the last one shown: one at a time

        private static IconButton Tool(string icon, string caption, string name)
        {
            return new IconButton { Icon = icon, Caption = caption, Role = ButtonRole.Neutral, CaptionFont = Fonts.Control, Inset = 12, AccessibleName = name };
        }

        private void InitializeView()
        {
            Header.Visible = false;
            _filter.SetItems("Tudo", "Fluxos", "Macros", "Autocliques");
            _new.MenuArrow = true;
            foreach (Control c in new Control[] { _title, _leave, _filter, _import, _new, _more, _empty, _retryTrash, _listCard, _side, _wholeCard }) Content.Controls.Add(c);
            _listCard.Controls.Add(_list);
            _listCard.Controls.Add(_kept);
            foreach (Control c in new Control[] { _sideBack, _name, _txtName, _details, _sideMore, _body, _use, _second }) _side.Controls.Add(c);
            foreach (Control c in new Control[] { _screensCap, _peek, _points, _note, _phrase, _usesCap }) _body.Content.Controls.Add(c);
            _wholeCard.Controls.Add(_whole);

            _filter.SelectedIndexChanged += delegate { if (_filtering) return; Say(null, false); Refill(Current != null ? Current.Path : null); };
            _import.Click += delegate { DoImport(); };
            _new.Click += delegate { OpenNewMenu(); };
            _more.Click += delegate { OpenMoreMenu(); };
            _leave.Click += delegate { ShowTrash(false); };
            _empty.Click += delegate { DoEmptyTrash(); };
            _retryTrash.Click += delegate { Say(null, false); Reload(Current == null ? null : Current.Path); };
            _kept.Click += delegate { Say(null, false); _filter.SelectedIndex = 0; };

            _list.GroupOf = delegate(LibraryEntry e) { return _inTrash ? "O que saiu da Biblioteca" : e.IsFlow ? "Fluxos" : e.IsAutoClick ? "Autocliques" : "Macros"; };
            _list.LookOf = LookOf;
            _list.SelectionChanged += delegate { Say(null, false); FillDetails(); };
            _list.Activated += delegate { if ((_kind == Kind.Macro || _kind == Kind.Auto || _kind == Kind.Flow) && _use.Enabled) DoUse(); };
            _list.RenameAsked += delegate { BeginRename(); };
            _list.MenuAsked += delegate(Point at) { OpenItemMenu(_list, at); };

            _sideBack.Click += delegate { ShowScreens(false); };
            _sideMore.Click += delegate { OpenItemMenu(null, Point.Empty); };
            _peek.Click += delegate { ShowScreens(true); };
            _use.Click += delegate { if (_useDo != null) _useDo(); };
            _second.Click += delegate { if (_secondDo != null) _secondDo(); };
            _txtName.Accepted += delegate { EndRename(true, true); };
            _txtName.Cancelled += delegate { EndRename(false, false); };
            _txtName.LostFocus += delegate { if (_renaming) EndRename(true, false); };
            _msg.Click += delegate { Say(null, false); };

            _first.Click += delegate { Host.MakeNew("macro"); };
            _firstImport.Click += delegate { DoImport(); };
            _firstTrash.Click += delegate { ShowTrash(true); };
            _retry.Click += delegate { Say(null, false); Reload(_retryPath); if (_readError == null && !_msgShown) Say("A pasta abriu. A lista voltou.", true); };
            _folder.Click += delegate { OpenFolder(_flowsUnread); };
            _retreat.Click += delegate { ShowTrash(false); };

            _tips.SetToolTip(_import, "Um macro (.json) ou um fluxo (.mtfluxo) que alguém mandou");
            _tips.SetToolTip(_more, "Abrir a pasta, Lixeira");
            _tips.SetToolTip(_leave, "Voltar à Biblioteca");
            _tips.SetToolTip(_sideBack, "Voltar");
            _tips.SetToolTip(_sideMore, "Mais ações");
            _tips.SetToolTip(_peek, "Ver as telas");
            _tileTimer.Tick += delegate { ReadNextTiles(); };
        }

        // ---- what the page says ----

        // Until it is about something else, or a click sends it away.
        private void Say(string text, bool good)
        {
            if (!_msgShown && string.IsNullOrEmpty(text)) return;
            _msg.Good = good;
            _msg.Text = text ?? "";
            _msgShown = !string.IsNullOrEmpty(text);
            ArrangeNotice();
        }

        private void Tell(string text) { Say(text, false); }

        // For the app (a copy of steps saved from here).
        public void Notice(string text, bool good) { Say(text, good); }

        // For the tests.
        internal string MessageText { get { return _msgShown ? _msg.Text : ""; } }
        internal ContextMenuStrip MenuShown { get { return _menu; } }
        internal CenterView WholeView { get { return Whole ? _whole : null; } }
        internal FlowScreens ScreensShown { get { return _screens; } }

        // In the middle, over the foot of the list (or of the page's only card).
        private void ArrangeNotice()
        {
            _msg.Visible = _msgShown;
            if (!_msgShown) return;
            Control home = Whole ? (Control)_whole : _list;
            if (_msg.Parent != home) { home.Controls.Add(_msg); _msg.ApplyTheme(Host.Theme); }
            var size = _msg.SizeFor(Math.Min(P(620), home.Width - P(24)));
            _msg.Bounds = new Rectangle((home.Width - size.Width) / 2, Math.Max(P(8), home.Height - P(14) - size.Height), size.Width, size.Height);
            _msg.BringToFront();
        }

        // ---- an item in words ----

        private static readonly CultureInfo Portuguese = new CultureInfo("pt-BR");

        // When it was last saved: "hoje", "ontem", "há 3 dias", "18 de dezembro".
        internal static string When(DateTime at, bool hour)
        {
            if (at.Year < 1980) return "";
            var today = DateTime.Now.Date;
            int days = (int)(today - at.Date).TotalDays;
            if (days == 0) return hour ? "hoje, " + at.ToString("HH:mm", CultureInfo.InvariantCulture) : "hoje";
            if (days == 1) return "ontem";
            if (days > 1 && days < 7) return "há " + days + " dias";
            return at.ToString(at.Year == today.Year ? "d 'de' MMMM" : "d 'de' MMMM 'de' yyyy", Portuguese);
        }

        private static string IconOf(LibraryEntry e) { return e.IsFlow ? Icons.Flow : e.IsAutoClick ? Icons.Cursor : Icons.List; }

        // How much there is of it: "2 etapas, 5 reações", "14 passos, 13 s".
        internal static string FactsOf(LibraryEntry e)
        {
            if (e.Broken) return "Não deu para ler este arquivo";
            if (e.IsFlow)
                return !e.FlowReady ? "Falta o macro da etapa 1"
                     : (e.Stages == 1 ? "1 etapa" : e.Stages + " etapas") + ", " + (e.Reactions == 0 ? "nenhuma reação" : e.Reactions == 1 ? "1 reação" : e.Reactions + " reações");
            if (e.IsAutoClick) return RunPane.Pace(e.IntervalMs);
            return e.Steps == 0 ? "Sem nenhum passo" : (e.Steps == 1 ? "1 passo" : e.Steps + " passos") + ", " + StepScene.Lap(e.CycleMs);
        }

        // The game, or where it plays ("" a flow without a macro yet).
        private static string PlaceOf(LibraryEntry e) { return e.Broken || (e.IsFlow && string.IsNullOrEmpty(e.Target)) ? "" : e.WhereLabel; }

        // What a new recording took the place of: kept aside under its name.
        private static bool WasReplaced(LibraryEntry e) { return Path.GetFileNameWithoutExtension(e.Path).IndexOf(" (antes de regravar ", StringComparison.Ordinal) >= 0; }

        private static string Join(params string[] parts) { return string.Join(" · ", Array.FindAll(parts, s => !string.IsNullOrEmpty(s))); }

        // The flows that run a macro, as the list was last read.
        private List<LibraryEntry> UsersOf(LibraryEntry e)
        {
            List<LibraryEntry> users;
            return !e.IsFlow && _usedBy.TryGetValue(Path.GetFileName(e.Path), out users) ? users : new List<LibraryEntry>();
        }

        private bool InControl(LibraryEntry e)
        {
            for (int i = 0; i < 2; i++)
            {
                string flow = Host.SlotFlowPath(i), path = string.IsNullOrEmpty(flow) ? Host.SlotPath(i) : flow;
                if (Same(path, e.Path)) return true;
            }
            return false;
        }

        private static bool Same(string a, string b) { return !string.IsNullOrEmpty(a) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        private RowLook LookOf(LibraryEntry e)
        {
            var look = new RowLook { Icon = e.Broken ? Icons.Info : IconOf(e), Warn = e.Broken };
            // The game is said only where there is more than one.
            bool replaced = _inTrash && WasReplaced(e);
            look.Line = Join(replaced ? "Versão de antes da gravação nova" : _manyPlaces ? PlaceOf(e) : "", FactsOf(e));
            if (replaced) look.Brief = Join("Versão antiga", FactsOf(e));
            if (_inTrash) { string when = When(e.Saved, true); look.Aside = when.Length > 0 ? "salvo " + when : ""; return look; }
            if (InControl(e)) look.Tag = "no Controle";
            if (e.Broken) return look;
            if (e.IsFlow)
            {
                var tiles = TilesOf(e);
                if (tiles != null) { look.Pictures = tiles.Pictures; look.More = tiles.More; }
                return look;
            }
            int n = UsersOf(e).Count;
            look.Aside = !e.VisibleInMacros ? "do fluxo " + OriginName(e) : n == 0 ? "" : n == 1 ? "em 1 fluxo" : "em " + n + " fluxos";
            return look;
        }

        private string OriginName(LibraryEntry e)
        {
            var flow = _all.Find(x => x.IsFlow && Same(x.Path, e.OriginFlowPath));
            return flow != null ? flow.Name : Path.GetFileNameWithoutExtension(e.OriginFlowPath);
        }

        // ---- the flows' pictures in the list ----

        // Read a flow at a time once the list is on screen, so that the page
        // opens at once; kept while the file and the scale stay the same.
        private sealed class FlowTiles
        {
            public string Key = "";
            public readonly List<Bitmap> Pictures = new List<Bitmap>();
            public int More;
            public void Drop() { foreach (var b in Pictures) b.Dispose(); Pictures.Clear(); }
        }

        private readonly Dictionary<string, FlowTiles> _tiles = new Dictionary<string, FlowTiles>(StringComparer.OrdinalIgnoreCase);
        private readonly Timer _tileTimer = new Timer { Interval = 15 };
        private const int TilesMost = 4;

        private string TileKey(LibraryEntry e) { return e.Saved.Ticks + "|" + P(66); }

        // Null: not read yet (it is about to be).
        private FlowTiles TilesOf(LibraryEntry e)
        {
            FlowTiles t;
            if (_tiles.TryGetValue(e.Path, out t) && t.Key == TileKey(e)) return t;
            if (!_tileTimer.Enabled && !IsDisposed) _tileTimer.Start();
            return null;
        }

        private void ReadNextTiles()
        {
            var next = _inTrash || _readError != null || !Visible ? null : _shown.Find(delegate(LibraryEntry e)
            {
                FlowTiles t;
                return e.IsFlow && !e.Broken && (!_tiles.TryGetValue(e.Path, out t) || t.Key != TileKey(e));
            });
            if (next == null) { _tileTimer.Stop(); return; }
            var made = new FlowTiles { Key = TileKey(next) };
            try
            {
                using (var screens = new FlowScreens(Flow.Load(next.Path)))
                {
                    for (int i = 0; i < Math.Min(TilesMost, screens.All.Count); i++)
                    {
                        var b = new Bitmap(P(66), P(36), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                        made.Pictures.Add(b);
                        using (var g = Graphics.FromImage(b)) screens.Paint(g, Host.Theme, new Rectangle(0, 0, b.Width, b.Height), P(6), DeviceDpi / 96f, screens.All[i], true);
                    }
                    made.More = screens.All.Count - made.Pictures.Count;
                }
            }
            catch { made.More = 0; }     // its row goes without them
            FlowTiles old;
            if (_tiles.TryGetValue(next.Path, out old)) old.Drop();
            _tiles[next.Path] = made;
            _list.Invalidate();
        }

        private void DropTiles(bool all)
        {
            foreach (var path in new List<string>(_tiles.Keys))
                if (all || !_all.Exists(e => e.IsFlow && Same(e.Path, path))) { _tiles[path].Drop(); _tiles.Remove(path); }
        }

        // ---- the panel ----

        private void FillDetails()
        {
            if (_renaming) { _renaming = false; }
            _screensOpen = false;
            _peek.Show(null);
            foreach (var row in _screenRows) row.Show(null, null);
            if (_screens != null) { _screens.Dispose(); _screens = null; }
            var e = Current;
            _kind = e == null ? Kind.None : _inTrash ? Kind.Trash : e.Broken ? Kind.Broken : e.IsFlow ? Kind.Flow : e.IsAutoClick ? Kind.Auto : Kind.Macro;
            _note.Text = _phrase.Text = _usesCap.Text = "";
            _usesDo.Clear();
            _points.Sign = "";
            _name.Text = e == null ? "" : e.Name;
            _details.Text = e == null ? "" : e.Broken ? Join(e.IsFlow ? "Arquivo de fluxo" : "Arquivo de macro", When(e.Saved, false))
                          : _inTrash ? Join(WasReplaced(e) ? "Versão de antes da gravação nova" : PlaceOf(e), FactsOf(e), When(e.Saved, true).Length > 0 ? "salvo " + When(e.Saved, true) : "")
                          : Join(PlaceOf(e), FactsOf(e), When(e.Saved, false));
            _tips.SetToolTip(_details, e == null || e.Broken || e.IsFlow ? "" : DetailsFor(e));
            _use.Enabled = _second.Enabled = true;
            if (_kind == Kind.Macro) FillMacro(e);
            else if (_kind == Kind.Auto) FillAuto(e);
            else if (_kind == Kind.Flow) FillFlow(e);
            else if (_kind == Kind.Broken)
            {
                _note.Text = "O arquivo existe, mas está estragado. Nada foi apagado: dá para olhar na pasta ou mandar para a Lixeira.";
                SetWays("Abrir a pasta", delegate { ShowFile(e.Path); }, "Mandar para a Lixeira", "", true, DoRemove);
            }
            else if (_kind == Kind.Trash)
            {
                _phrase.Text = (e.Broken ? "Este arquivo está estragado: não dá para restaurar. " : "Restaurar devolve à lista. Se o nome já estiver em uso, este volta com um número. ") +
                               "Apagar de vez tira do disco e não tem volta.";
                SetWays("Restaurar", DoRestore, "Apagar de vez…", "", true, DoDeleteForever);
                _use.Enabled = !e.Broken;
            }
            Relayout();
        }

        private void SetWays(string first, Action use, string second, string icon, bool risk, Action then)
        {
            _use.Caption = _use.AccessibleName = first;
            _useDo = use;
            _second.Caption = _second.AccessibleName = second;
            _second.Icon = icon;
            _second.Role = risk ? ButtonRole.DangerOutline : ButtonRole.Neutral;
            _secondDo = then;
        }

        private void FillMacro(LibraryEntry e)
        {
            Macro m = null;
            try { m = Macro.Load(e.Path); } catch { m = null; }
            bool steps = m != null && m.Steps != null && m.Steps.Count > 0;
            if (steps)
            {
                var scene = new StepScene(m);
                int places = 0;
                for (int i = 0; i < scene.Count; i++) if (scene.HasPlace(i)) places++;
                _points.Show(scene, _picture.Of(m), places == 0 ? "Só teclas, nenhum clique"
                    : (scene.Touch ? "Onde ele toca: " : "Onde ele clica: ") + (places == 1 ? "1 ponto" : places + " pontos"));
            }
            else _note.Text = m == null ? "Não consegui abrir este arquivo agora. Ele pode estar em uso por outro programa."
                                        : "Este macro não tem nenhum passo, então não dá para rodar. Grave outro no lugar dele ou mande para a Lixeira.";
            var users = UsersOf(e);
            _phrase.Text = users.Count > 1 ? "Usado em " + users.Count + " fluxos: mudar os passos aqui muda em todos."
                         : users.Count == 1 ? "Mudar os passos aqui muda também no fluxo."
                         : _all.Exists(x => x.IsFlow && x.Broken) ? "Nenhum dos fluxos que consegui ler usa este macro." : "Ainda não é usado em nenhum fluxo.";
            if (users.Count > 0) _usesCap.Text = "Onde é usado";
            for (int i = 0; i < users.Count; i++) { string path = users[i].Path; SetUse(i, Icons.Flow, users[i].Name, delegate { Choose(path); }); }
            SetWays("Usar no Controle", DoUse, "Editar passos", "", false, DoEditSteps);
            _use.Enabled = e.Usable;
            _second.Enabled = steps;
        }

        private void FillAuto(LibraryEntry e)
        {
            _points.Show(null, null, "");
            _points.Sign = Icons.Cursor;
            _phrase.Text = "Clica sozinho onde o mouse estiver" + (e.IsDesktop && e.AppName.Length > 0 ? ", só dentro do " + e.AppName + "." : ".");
            SetWays("Usar no Controle", DoUse, "Mudar o intervalo", "", false, delegate { Host.ChangePace(e.Path); });
        }

        private void FillFlow(LibraryEntry e)
        {
            Flow flow = null;
            try { flow = Flow.Load(e.Path); } catch { flow = null; }
            _screens = new FlowScreens(flow);
            _peek.Show(_screens);
            if (flow == null) _note.Text = "Não consegui abrir este fluxo agora. Ele pode estar em uso por outro programa.";
            else if (!e.FlowReady) _note.Text = "Ele ainda não roda: falta o macro da etapa 1. Abra em Fluxos para escolher.";
            if (flow != null && _screens.All.Count == 0) _phrase.Text = "Ele ainda não reconhece nenhuma tela.";
            var files = e.FlowMacros ?? new List<string>();
            if (files.Count > 0) _usesCap.Text = files.Count == 1 ? "Macro que ele usa" : "Macros que ele usa";
            for (int i = 0; i < files.Count; i++)
            {
                string file = files[i];
                var macro = _all.Find(x => !x.IsFlow && string.Equals(Path.GetFileName(x.Path), file, StringComparison.OrdinalIgnoreCase));
                if (macro != null) { string path = macro.Path; SetUse(i, macro.Broken ? Icons.Warning : Icons.List, macro.Name, delegate { Choose(path); }); }
                else SetUse(i, Icons.Warning, FlowWords.MacroName(file) + " não está na Biblioteca", DoUse);
            }
            SetWays("Abrir em Fluxos", DoUse, "Prévia do fluxo", Icons.Eye, false, delegate { Host.PreviewFlow(e.Path); });
            // (Only just begun, there is nothing to walk through.)
            _second.Enabled = flow != null && (e.FlowReady || _screens.All.Count > 0);
        }

        // A row of the panel that leads to another item.
        private void SetUse(int i, string icon, string name, Action act)
        {
            if (i >= _uses.Count)
            {
                var made = new FieldButton { IconAccent = true, GoesOn = true, AccessibleRole = AccessibleRole.PushButton };
                int at = i;
                made.Click += delegate { if (at < _usesDo.Count) _usesDo[at](); };
                _uses.Add(made);
                _body.Content.Controls.Add(made);
                made.ApplyTheme(Host.Theme);
            }
            _uses[i].Icon = icon;
            _uses[i].Caption = _uses[i].AccessibleName = name;
            _usesDo.Add(act);
        }

        // Another item, wherever the filter is.
        private void Choose(string path)
        {
            var e = _all.Find(x => Same(x.Path, path));
            if (e == null) return;
            Say(null, false);
            if (!Shows(_filter.SelectedIndex, e)) SetFilter(0);
            Refill(path);
            if (_list.CanFocus) _list.Focus();
        }

        // All the screens of the flow, in the panel's place, and back.
        private void ShowScreens(bool open)
        {
            if (_screens == null || _screensOpen == open) return;
            var e = Current;
            if (e == null) return;
            Say(null, false);
            _screensOpen = open;
            int n = _screens.All.Count;
            if (open)
            {
                for (int i = 0; i < n; i++)
                {
                    if (i >= _screenRows.Count)
                    {
                        var row = new ScreenRow { Visible = false };
                        row.Click += delegate { OpenScreen(row.Screen); };
                        _screenRows.Add(row);
                        _body.Content.Controls.Add(row);
                        row.ApplyTheme(Host.Theme);
                    }
                    _screenRows[i].Show(_screens, _screens.All[i]);
                }
                _name.Text = "Telas de " + e.Name;
                _details.Text = n == 1 ? "1 tela. Clique para abrir o fluxo nela." : n + " telas. Clique para abrir o fluxo nela.";
            }
            else
            {
                _name.Text = e.Name;
                _details.Text = Join(PlaceOf(e), FactsOf(e), When(e.Saved, false));
            }
            _body.Offset = 0;
            Relayout();
            Control to = open ? (Control)_sideBack : _peek;
            if (to.CanFocus) to.Focus();
        }

        private void OpenScreen(FlowScreens.Screen screen)
        {
            var e = Current;
            if (e != null && screen != null) Host.OpenFlowItem(e.Path, screen.NodeId, screen.From.Id);
        }

        // ---- a new name, in the place of the old one ----

        private void BeginRename()
        {
            var e = Current;
            if (e == null || e.Broken || _inTrash || _renaming || _screensOpen) return;
            Say(null, false);
            _renaming = true;
            _txtName.Text = e.Name;
            Relayout();
            _txtName.SelectAllAndFocus();
        }

        // `again`: refused, the field stays open to be corrected (not when the
        // person has already gone somewhere else).
        private void EndRename(bool keep, bool again)
        {
            if (!_renaming) return;
            var source = Current;
            string typed = _txtName.Text ?? "";
            bool inside = _txtName.Focused;
            _renaming = false;
            bool refused = keep && typed.Trim().Length > 0 && !DoRename();
            string why = MessageText;
            Relayout();
            // A failed write reloads the list. If the old row disappeared,
            // never offer its pending name to whatever is now selected.
            if (refused && again && source != null && Current != null && !Current.Broken && Same(source.Path, Current.Path))
            {
                BeginRename();
                _txtName.Text = typed;
                _txtName.SelectAllAndFocus();
                Say(why, false);
            }
            else if (inside && _list.CanFocus) _list.Focus();
        }

        // ---- menus ----

        private ContextMenuStrip NewMenu()
        {
            Say(null, false);
            if (_menu != null) { _menu.Close(); _menu.Dispose(); }
            return _menu = AppMenu.Create(Host.Theme);
        }

        private void ShowUnder(ContextMenuStrip menu, Control by)
        {
            AppMenu.Show(menu, by, new Point(by.Width - menu.PreferredSize.Width, by.Height + P(4)), Host.Theme);
        }

        private void OpenNewMenu()
        {
            var menu = NewMenu();
            AppMenu.Explained(menu, "Gravar um macro", "Você joga, ele guarda cliques e teclas.", Icons.Record, delegate { Host.MakeNew("macro"); }).Name = "macro";
            AppMenu.Explained(menu, "Criar um autoclique", "Repete um clique, sem gravar nada.", Icons.Cursor, delegate { Host.MakeNew("auto"); }).Name = "auto";
            AppMenu.Explained(menu, "Montar um fluxo", "Junta macros e decide pelo que aparece.", Icons.Flow, delegate { Host.MakeNew("flow"); }).Name = "flow";
            ShowUnder(menu, _new);
        }

        private void OpenMoreMenu()
        {
            var menu = NewMenu();
            bool flows = Current != null && Current.IsFlow;
            AppMenu.Add(menu, flows ? "Abrir a pasta dos fluxos" : "Abrir a pasta dos macros", Icons.Folder, delegate { OpenFolder(flows); }).Name = "folder";
            AppMenu.Add(menu, "Ver a Lixeira" + (_trashCount > 0 ? " (" + _trashCount + ")" : ""), Icons.Trash, delegate { ShowTrash(true); }).Name = "trash";
            ShowUnder(menu, _more);
        }

        // What is done with the item. `by` null: under the panel's own "⋯".
        private void OpenItemMenu(Control by, Point at)
        {
            var e = Current;
            if (e == null || _inTrash || _screensOpen || _renaming) return;
            var menu = NewMenu();
            var users = UsersOf(e);
            if (!e.Broken) AppMenu.Add(menu, "Renomear", Icons.Pencil, BeginRename, true, false, false, "F2").Name = "rename";
            if (!e.IsFlow && !e.Broken) AppMenu.Add(menu, "Duplicar", Icons.Copy, DoDuplicate).Name = "copy";
            if (!e.Broken) AppMenu.Add(menu, "Exportar…", Icons.Export, DoExport).Name = "export";
            if (_kind == Kind.Macro && string.IsNullOrEmpty(AutomationCatalog.ReadError))
            {
                if (!e.VisibleInMacros) AppMenu.Explained(menu, "Mostrar também em Macros", "Hoje fica guardado no fluxo", Icons.List, DoShowInMacros).Name = "show";
                else if (users.Count == 1) AppMenu.Explained(menu, "Guardar só no fluxo", "Some do filtro Macros", Icons.Flow, delegate { DoKeep(users[0]); }).Name = "keep";
                // (Its own list opens once this one is gone.)
                else if (users.Count > 1) AppMenu.Explained(menu, "Guardar só no fluxo…", "Some do filtro Macros", Icons.Flow, delegate { BeginInvoke((Action)delegate { OpenKeepMenu(e, users); }); }).Name = "keep";
            }
            if ((_kind == Kind.Macro || _kind == Kind.Auto) && e.IsDesktop && e.AppProcess.Length > 0)
                AppMenu.Explained(menu, "Tirar a proteção da janela…", "Hoje só clica no " + (e.AppName.Length > 0 ? e.AppName : e.AppProcess), Icons.Window, DoUnbind).Name = "unbind";
            if (menu.Items.Count > 0) AppMenu.Separator(menu);
            AppMenu.Add(menu, e.IsFlow || users.Count > 0 ? "Mandar para a Lixeira…" : "Mandar para a Lixeira", Icons.Trash, DoRemove, true, true).Name = "trash";
            if (by == null) ShowUnder(menu, _sideMore); else AppMenu.Show(menu, by, at, Host.Theme);
        }

        // Used by several: in which one it is kept.
        private void OpenKeepMenu(LibraryEntry e, List<LibraryEntry> users)
        {
            if (IsDisposed || Current == null || !Same(Current.Path, e.Path)) return;
            var menu = NewMenu();
            foreach (var user in users)
            {
                var flow = user;
                AppMenu.Add(menu, "Guardar no fluxo " + flow.Name, Icons.Flow, delegate { DoKeep(flow); }).Name = "flow:" + Path.GetFileName(flow.Path);
            }
            ShowUnder(menu, _sideMore);
        }

        // ---- layout ----

        // Enlarged, the names and their pictures do not go apart for ever.
        protected override int MaxContent { get { return 1280; } }

        private bool Whole { get { return _readError != null || (!_inTrash && _all.Count == 0); } }

        private void FillWhole()
        {
            string state = _readError == null ? "first" + (_trashCount != 0 ? "+" : "") : _inTrash ? "trash" : _flowsUnread ? "flows" : "macros";
            if (state != _wholeAs)
            {
                _wholeAs = state;
                _whole.Warn = _readError != null;
                if (_readError == null) { if (_trashCount != 0) _whole.SetWays(_first, _firstImport, _firstTrash); else _whole.SetWays(_first, _firstImport); }
                else if (_inTrash) _whole.SetWays(_retry, _retreat);
                else _whole.SetWays(_retry, _folder);
            }
            if (_readError == null)
                _whole.Set(Icons.Folder, false, null, "", "Tudo que você gravar fica aqui",
                           "Macros, autocliques e fluxos, salvos sozinhos neste computador. Nada é enviado para fora.", "");
            else
                _whole.Set(_inTrash ? Icons.Trash : Icons.Folder, false, null, "",
                           _inTrash ? "Não consegui ler a Lixeira" : _flowsUnread ? "Não consegui ler a pasta dos fluxos" : "Não consegui ler a pasta dos macros",
                           "Seus arquivos não foram apagados: a lista volta quando a pasta abrir.", WhyUnread(_readError));
        }

        // The reason alone: what was not read is the headline.
        private static string WhyUnread(string error)
        {
            int at = error.StartsWith("Não consegui ler ", StringComparison.Ordinal) ? error.IndexOf(". ", StringComparison.Ordinal) : -1;
            return at < 0 ? error : error.Substring(at + 2);
        }

        protected override int Arrange()
        {
            int w = Inner, x0 = PadX, H = ClientSize.Height;
            bool whole = Whole, item = !whole && Current != null;
            _wholeCard.Visible = whole;
            _title.Visible = _listCard.Visible = !whole;
            _side.Visible = item;
            _leave.Visible = !whole && _inTrash;
            _empty.Visible = !whole && _inTrash && !_trashIncomplete && _all.Count > 0;
            _retryTrash.Visible = !whole && _inTrash && _trashIncomplete;
            _filter.Visible = _import.Visible = _new.Visible = _more.Visible = !whole && !_inTrash;
            if (whole)
            {
                FillWhole();
                int need = _whole.HeightAt(w - P(32)) + P(32);
                _wholeCard.Bounds = new Rectangle(x0, P(16), w, Math.Max(need, H - P(29)));
                _whole.Bounds = new Rectangle(P(16), P(16), w - P(32), _wholeCard.Height - P(32));
                ArrangeNotice();
                return Math.Max(H, _wholeCard.Bottom + P(13));
            }
            int y = ArrangeHeader(x0, w), gap = P(10), room = Math.Max(P(320), H - P(13) - y);
            bool under = item && w < P(560);
            int sideW = under ? w : Math.Max(P(290), Math.Min(P(340), w * 42 / 100));
            int listH = under ? P(270) : room;
            _listCard.Bounds = new Rectangle(x0, y, item && !under ? w - sideW - gap : w, listH);
            ArrangeList();
            if (item)
            {
                _side.Bounds = under ? new Rectangle(x0, _listCard.Bottom + gap, w, P(430)) : new Rectangle(_listCard.Right + gap, y, sideW, room);
                ArrangeSide();
            }
            ArrangeNotice();
            return Math.Max(H, (under ? _side.Bottom : _listCard.Bottom) + P(13));
        }

        // The title, the filter beside it and what is done with the library on
        // the right. What does not fit gives way: Importar's words, Novo's,
        // then the filter goes to a line of its own. Where the cards start.
        private int ArrangeHeader(int x0, int w)
        {
            int mid = P(38), bh = P(32), fh = P(34), gap = P(8), top = P(74);
            if (_inTrash)
            {
                _title.Text = _trashIncomplete ? "Lixeira parcial" : "Lixeira";
                _leave.Bounds = new Rectangle(x0, mid - bh / 2, bh, bh);
                var action = _trashIncomplete ? _retryTrash : _empty;
                int ew = action.NaturalWidth + P(2);
                action.Bounds = new Rectangle(x0 + w - ew, mid - bh / 2, ew, bh);
                _title.Bounds = new Rectangle(_leave.Right + gap, mid - P(14), Math.Max(P(60), action.Left - gap * 2 - _leave.Right), P(28));
                return top;
            }
            _title.Text = "Biblioteca";
            int title = Draw.MeasureText(_title.Text, _title.Font, 0f).Width + P(4), tools = 0, iw = 0, nw = 0;
            bool beside = false;
            for (int step = 0; step < 3 && !beside; step++)
            {
                _import.Caption = step >= 1 ? "" : "Importar";
                _new.Caption = step >= 2 ? "" : "Novo";
                _filter.ItemPadding = step >= 1 ? 9 : 13;
                _filter.FitWidth();
                iw = _import.Caption.Length == 0 ? P(34) : _import.NaturalWidth + P(2);
                nw = _new.Caption.Length == 0 ? P(52) : _new.NaturalWidth + P(2);
                tools = iw + gap + nw + gap + bh;
                beside = title + P(14) + _filter.Width + P(12) + tools <= w;
            }
            _title.Bounds = new Rectangle(x0, mid - P(14), Math.Min(title, Math.Max(P(60), w - tools - gap)), P(28));
            _more.Bounds = new Rectangle(x0 + w - bh, mid - bh / 2, bh, bh);
            _new.Bounds = new Rectangle(_more.Left - gap - nw, mid - bh / 2, nw, bh);
            _import.Bounds = new Rectangle(_new.Left - gap - iw, mid - bh / 2, iw, bh);
            _filter.Bounds = beside ? new Rectangle(_title.Right + P(10), mid - fh / 2, _filter.Width, fh) : new Rectangle(x0, P(62), Math.Min(w, _filter.Width), fh);
            return beside ? top : P(62) + fh + P(10);
        }

        private void ArrangeList()
        {
            int w = _listCard.Width, h = _listCard.Height, pad = P(8), kept = _keptCount == 0 ? 0 : P(30);
            _kept.Visible = kept > 0;
            if (kept > 0)
            {
                _kept.Caption = _keptCount == 1 ? "Mais 1, guardado no fluxo dele. Ver em Tudo" : "Mais " + _keptCount + ", guardados nos fluxos deles. Ver em Tudo";
                _kept.AccessibleName = _kept.Caption;
                _kept.Bounds = new Rectangle(pad, h - pad - kept, Math.Min(w - pad * 2, _kept.NaturalWidth + P(2)), kept);
            }
            _list.Bounds = new Rectangle(pad, pad, w - pad * 2, h - pad * 2 - (kept > 0 ? kept + P(6) : 0));
        }

        private int Lines(string text, Font font, int width, int most)
        {
            int line = Draw.MeasureText("Ág", font, 0f).Height, h = Draw.MeasureWrappedHeight(text, font, width);
            return Math.Min(line * most, Math.Max(line, h)) + P(1);
        }

        private void ArrangeSide()
        {
            int w = _side.Width, h = _side.Height, pad = P(16), inner = w - pad * 2, top = P(14), small = P(28), x = pad, right = w - pad;
            bool menu = _kind != Kind.Trash && _kind != Kind.Broken && !_screensOpen && !_renaming, ways = !_screensOpen;
            _sideBack.Visible = _screensOpen;
            _sideMore.Visible = menu;
            _name.Visible = !_renaming;
            _txtName.Visible = _renaming;
            _use.Visible = _second.Visible = ways;
            if (_screensOpen) { _sideBack.Bounds = new Rectangle(pad - P(8), top - P(4), small, small); x = _sideBack.Right + P(2); }
            if (menu) { _sideMore.Bounds = new Rectangle(w - P(10) - small, top - P(4), small, small); right = _sideMore.Left - P(4); }
            int nh = _renaming ? P(30) : Lines(_name.Text, _name.Font, right - x, 2);
            if (_renaming) _txtName.Bounds = new Rectangle(pad - P(1), top - P(4), inner + P(2), P(30));
            _name.Bounds = new Rectangle(x, top, Math.Max(P(40), right - x), nh);
            _tips.SetToolTip(_name, Draw.MeasureWrappedHeight(_name.Text, _name.Font, right - x) > nh ? _name.Text : "");
            int dw = w - pad - x, dh = Lines(_details.Text, _details.Font, dw, 2);
            _details.Bounds = new Rectangle(x, Math.Max(top + nh + P(1), menu ? _sideMore.Bottom : 0), dw, dh);
            int y = _details.Bottom + P(13), foot = h - pad;
            if (ways)
            {
                _second.Bounds = new Rectangle(pad, foot - P(36), inner, P(36));
                _use.Bounds = new Rectangle(pad, _second.Top - P(8) - P(40), inner, P(40));
                foot = _use.Top - P(14);
            }
            // (The bar of what does not fit goes in the panel's margin.)
            _body.Bounds = new Rectangle(pad, y, inner + P(9), Math.Max(P(40), foot - y));
            _body.ContentHeight = ArrangeBody(inner);
        }

        // What is inside the panel, one under the other; the height it takes.
        private int ArrangeBody(int inner)
        {
            int y = 0, gap = P(14);
            bool open = _screensOpen, screens = !open && _screens != null && _screens.All.Count > 0;
            bool points = !open && (_points.Sign.Length > 0 || (_kind == Kind.Macro && _note.Text.Length == 0));
            Action<Control, bool, int, int> put = delegate(Control c, bool on, int height, int after)
            {
                c.Visible = on;
                if (!on) return;
                c.Bounds = new Rectangle(0, y, inner, height);
                y += height + after;
            };
            put(_note, !open && _note.Text.Length > 0, _note.HeightFor(inner), gap);
            put(_screensCap, screens, P(16), P(6));
            put(_peek, screens, _peek.HeightNow, gap);
            put(_points, points, inner * 159 / 308, gap);
            put(_phrase, !open && _phrase.Text.Length > 0, Lines(_phrase.Text, _phrase.Font, inner, 20), gap);
            put(_usesCap, !open && _usesCap.Text.Length > 0, P(16), P(6));
            for (int i = 0; i < _uses.Count; i++) put(_uses[i], !open && i < _usesDo.Count, _uses[i].HeightAt(inner), P(6));
            for (int i = 0; i < _screenRows.Count; i++) put(_screenRows[i], open && i < _screens.All.Count, _screenRows[i].HeightAt(inner), P(6));
            return Math.Max(0, y - P(6));
        }

        public override void LeavePage()
        {
            if (_menu != null) _menu.Close();
            if (_renaming) EndRename(false, false);
            _tileTimer.Stop();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tileTimer.Dispose();
                DropTiles(true);
                if (_screens != null) { _screens.Dispose(); _screens = null; }
                _picture.Dispose();
                if (_menu != null) _menu.Dispose();
                _tips.Dispose();
                // The buttons of the page's other states are in no window now.
                foreach (var b in new[] { _first, _firstImport, _firstTrash, _retry, _folder, _retreat }) if (b.Parent == null) b.Dispose();
                if (_msg.Parent == null) _msg.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
