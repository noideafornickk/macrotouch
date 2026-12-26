using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // --- Biblioteca -----------------------------------------------------------

    // Where recordings are kept in order: rename, duplicate, send to Lixeira,
    // and the way in and out for a macro someone sends you. It was a dialog
    // up to 2.9; now it is a page of the rail. What changes here reaches the
    // slots at once (a renamed macro keeps its slot, one sent to Lixeira
    // leaves it).
    internal class LibraryPage : PageBase
    {
        private List<LibraryEntry> _all = new List<LibraryEntry>();
        private List<LibraryEntry> _shown = new List<LibraryEntry>();
        private bool _loadedTrash;
        private string _readError, _retryPath;
        private readonly IconButton _retry = Side(Icons.Repeat, "Tentar novamente");
        private readonly TextLabel _filterCap;
        private readonly Segmented _filter = new Segmented { ItemPadding = 9 };
        private readonly MacroList _list = new MacroList();
        private readonly TextLabel _sideCap, _name, _details;
        // 3.5.15 (I14): on a plate of its own (grey straight on the photo, it did not read);
        // the chosen one's caption, name and details on a card, as the list is.
        private readonly Card _summary = new Card();
        private readonly NoteBox _hint = new NoteBox { Icon = Icons.Info, Solid = true };
        private readonly ImageView _icon = new ImageView { Visible = false };
        private readonly TextField _txtName = new TextField { Placeholder = "Nome da automação" };
        private readonly IconButton _rename = Side(Icons.Check, "Renomear");
        // 3.5.8: it puts the macro in the slot (it runs nothing): no play icon.
        private readonly IconButton _use = new IconButton { Icon = Icons.TrayIn, Caption = "Usar este macro", Role = ButtonRole.Accent, CaptionFont = Fonts.Control };
        private readonly IconButton _dup = Side(Icons.Plus, "Duplicar");
        private readonly IconButton _remove = Side(Icons.Trash, "Para a Lixeira");
        // 3.5.16: the library's own (not the chosen one's): icons at the top of the list.
        private readonly IconButton _import = Corner(Icons.Import, "Importar automação");
        private readonly IconButton _export = Side(Icons.Export, "Exportar...");   // 3.5.15 (I7): the export's own icon, not saving
        private readonly IconButton _folder = Corner(Icons.Folder, "Abrir a pasta das automações");
        private readonly IconButton _unbind = new IconButton { Caption = "Remover proteção da janela...", Role = ButtonRole.Ghost, CornerRadius = 6, CaptionFont = Fonts.Control };
        private readonly IconButton _restore = new IconButton { Icon = Icons.Up, Caption = "Restaurar", Role = ButtonRole.Accent, CaptionFont = Fonts.Control };
        private readonly IconButton _delete = new IconButton { Icon = Icons.Trash, Caption = "Apagar de vez", Role = ButtonRole.DangerOutline, CaptionFont = Fonts.Control };
        private readonly IconButton _empty = new IconButton { Caption = "Esvaziar a lixeira", Role = ButtonRole.Ghost, CornerRadius = 6, CaptionFont = Fonts.Control };
        private readonly IconButton _trash = new IconButton { Icon = Icons.Trash, Caption = "Lixeira", Role = ButtonRole.Ghost, CornerRadius = 6, CaptionFont = Fonts.Control };
        private readonly IconButton _organize = Side(Icons.Folder, "Organizar na Biblioteca…");
        // 3.5.16: a part of the flow chosen in the list: to it on the Fluxos page.
        private readonly IconButton _openItem = new IconButton { Icon = Icons.Flow, Caption = "Abrir no fluxo", Role = ButtonRole.Accent, CaptionFont = Fonts.Control };
        private readonly List<FlowContentItem> _flowItems = new List<FlowContentItem>();
        private readonly Dictionary<string, int> _flowUseCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly ToolTip _tips = new ToolTip();
        private ContextMenuStrip _organizationMenu;
        // A part of the chosen flow: its role ("Caixa"), its name ("Luta do
        // boss"; "" none chosen yet), what it is, how deep (boxes) and where.
        private sealed class FlowContentItem
        {
            public string Role = "", Name = "", Summary = "", Icon = "";
            public int Depth;
            public bool Broken;
            public string NodeId = "", ReactionId = "";
            public string Title { get { return Name.Length == 0 ? Role + " a escolher" : Role + " · " + Name; } }
        }
        // 3.5.16: the chosen flow's parts shut by the person (chosen again).
        private bool _collapsed;
        private bool _inTrash;
        private string _selectPath;

        private static IconButton Side(string icon, string caption)
        {
            return new IconButton { Icon = icon, Caption = caption, CaptionFont = Fonts.Control };
        }

        private static IconButton Corner(string icon, string name)
        {
            // On a plate of its own: straight on the window's photo, a bare icon did not read.
            return new IconButton { Icon = icon, Role = ButtonRole.Neutral, CornerRadius = 6, AccessibleName = name };
        }

        public LibraryPage(IPageHost host)
            : base(host, "biblioteca", "Biblioteca", "Macros, autocliques e fluxos — cada um no seu lugar", false)
        {
            _filterCap = new TextLabel { Text = "Mostrar", Font = Fonts.Small, Muted = true, Tag = "muted", Halo = true };
            _filter.SetItems("Todos", "Macros", "Autocliques", "Fluxos");
            _filter.FitWidth();
            _sideCap = new TextLabel { Text = "AUTOMAÇÃO ESCOLHIDA", Font = Fonts.Eyebrow, Muted = true, LetterSpacing = 0.6f, Tag = "muted" };
            _name = new TextLabel { Font = Fonts.Heading, Ellipsis = true };
            _details = new TextLabel { Font = Fonts.Body, Muted = true, Wrap = true, Tag = "muted" };
            foreach (Control c in new Control[] { _sideCap, _icon, _name, _details }) _summary.Controls.Add(c);
            foreach (Control c in new Control[] { _filterCap, _filter, _import, _folder, _list, _summary, _txtName, _rename, _use, _dup, _remove,
                                                  _export, _hint, _unbind, _restore, _delete, _empty, _trash, _organize, _openItem })
                Content.Controls.Add(c);

            _filter.SelectedIndexChanged += delegate { if (!_filtering) Refill(Current != null ? Current.Path : null); };
            // 3.5.16: a flow chosen opens its parts under it; chosen again, they shut.
            _list.SelectionChanged += delegate { _collapsed = false; FillDetails(); };
            _list.ChildChanged += delegate { ShowDetails(false); };
            _list.ToggleClicked += delegate { _collapsed = !_collapsed; ShowParts(); ShowDetails(false); };
            _list.ChildActivated += delegate { OpenFlowContent(); };
            _list.CanExpand = delegate(LibraryEntry e) { return e.IsFlow && !e.Broken && !_inTrash; };
            _list.TagFor = delegate(LibraryEntry e)
            {
                if (_inTrash) return "";
                if (e.IsFlow) return "fluxo";
                for (int i = 0; i < 2; i++)
                {
                    var p = Host.SlotPath(i);
                    if (!string.IsNullOrEmpty(p) && string.Equals(p, e.Path, StringComparison.OrdinalIgnoreCase)) return "na vaga " + (i + 1);
                }
                return !e.VisibleInMacros ? "do fluxo" : "";
            };
            _rename.Click += delegate { DoRename(); };
            _txtName.Accepted += delegate { DoRename(); };
            _use.Click += delegate { DoUse(); };
            _dup.Click += delegate { DoDuplicate(); };
            _remove.Click += delegate { DoRemove(); };
            _import.Click += delegate { DoImport(); };
            _export.Click += delegate { DoExport(); };
            _folder.Click += delegate
            {
                if (Current == null || !Current.IsFlow) { MacroLibrary.OpenFolder(); return; }
                try { FlowLibrary.Ensure(); System.Diagnostics.Process.Start("explorer.exe", "\"" + FlowLibrary.Dir + "\""); } catch { }
            };
            _unbind.Click += delegate { DoUnbind(); };
            _restore.Click += delegate { DoRestore(); };
            _delete.Click += delegate { DoDeleteForever(); };
            _empty.Click += delegate { DoEmptyTrash(); };
            _trash.Click += delegate { _inTrash = !_inTrash; Reload(null); };
            _retry.Visible = false;
            _retry.Click += delegate { Reload(_retryPath); };
            Content.Controls.Add(_retry);
            _organize.Click += delegate { OpenOrganizationMenu(); };
            _openItem.Click += delegate { OpenFlowContent(); };
            _list.AccessibleName = "Automações salvas na Biblioteca, com as partes do fluxo escolhido";
            _openItem.AccessibleName = "Abrir esta parte na página Fluxos";
            _tips.SetToolTip(_import, "Importar um macro (.json) ou um fluxo (.mtfluxo)");
            _tips.SetToolTip(_folder, "Abrir a pasta das automações");
        }

        // The page opens on the automation of the selected slot.
        public void OpenOn(string path) { _selectPath = path; }

        public override void EnterPage()
        {
            _inTrash = false;
            _filter.SelectedIndex = 0;
            Reload(_selectPath);
            _selectPath = null;
        }

        private LibraryEntry Current
        {
            get { return _readError == null && _list.SelectedIndex >= 0 && _list.SelectedIndex < _shown.Count ? _shown[_list.SelectedIndex] : null; }
        }

        private void Reload(string selectPath)
        {
            List<LibraryEntry> macros, flows;
            string error;
            bool loaded = _inTrash ? MacroLibrary.TryTrashed(out macros, out error) : MacroLibrary.TryAll(out macros, out error);
            if (!loaded || !FlowLibrary.TryManagementEntries(_inTrash, out flows, out error))
            {
                _retryPath = selectPath ?? (Current != null ? Current.Path : _retryPath);
                _readError = error ?? "Verifique o acesso à pasta e tente novamente.";
                _list.Enabled = _filter.Enabled = false;
                _retry.Visible = true;
                if (_loadedTrash != _inTrash)
                {
                    _shown = new List<LibraryEntry>();
                    _list.Entries = _shown;
                    _list.SetSelection(-1);
                }
                _list.EmptyText = "Não foi possível ler esta lista.";
                _list.Reload();
                _trash.Caption = _inTrash ? "Voltar à biblioteca" : "Lixeira";
                _trash.Icon = _inTrash ? Icons.Folder : Icons.Trash;
                Header.Subtitle = _inTrash ? "Lixeira indisponível" : "Biblioteca indisponível";
                Header.Invalidate();
                FillDetails();
                return;
            }
            _readError = _retryPath = null;
            _loadedTrash = _inTrash;
            _list.Enabled = _filter.Enabled = true;
            _retry.Visible = false;
            _all = macros;
            _all.AddRange(flows);
            _flowUseCounts.Clear();
            foreach (var saved in flows)
                if (!saved.Broken && saved.FlowMacros != null)
                    foreach (var file in saved.FlowMacros)
                    { int count; _flowUseCounts.TryGetValue(file, out count); _flowUseCounts[file] = count + 1; }
            _all.Sort(delegate(LibraryEntry a, LibraryEntry b) { return b.Saved.CompareTo(a.Saved); });
            // What an action just brought to the list (an autoclick restored
            // from the Lixeira with "Macros" chosen) is never left hidden by the
            // filter, with the selection on something else: back to Todos.
            // Only here, for actions; choosing a filter goes through Refill.
            if (!_inTrash && _filter.SelectedIndex != 0 && !string.IsNullOrEmpty(selectPath))
                foreach (var e in _all)
                    if (string.Equals(e.Path, selectPath, StringComparison.OrdinalIgnoreCase) && !Shows(_filter.SelectedIndex, e))
                    {
                        _filtering = true;
                        try { _filter.SelectedIndex = 0; } finally { _filtering = false; }
                        break;
                    }
            Refill(selectPath);
        }

        private bool _filtering;

        private static bool Shows(int filter, LibraryEntry e)
        {
            return filter == 0 || (filter == 1 && !e.IsFlow && !e.IsAutoClick && e.VisibleInMacros) ||
                   (filter == 2 && !e.IsFlow && e.IsAutoClick) || (filter == 3 && e.IsFlow);
        }

        private void Refill(string selectPath)
        {
            if (_readError != null) return;
            // The Lixeira hides the filter, so it shows everything: a filter
            // still applied there hid automations nobody could bring back into
            // view, and "Esvaziar" deleted them along with the rest.
            var was = Current;
            string before = was != null ? was.Path : null;
            int f = _inTrash ? 0 : _filter.SelectedIndex;
            _shown = new List<LibraryEntry>();
            foreach (var e in _all)
                if (Shows(f, e)) _shown.Add(e);
            _list.Entries = _shown;
            _list.EmptyText = _inTrash ? "A Lixeira está vazia." : "Nenhuma automação salva ainda.";
            List<LibraryEntry> trashFlows;
            string error;
            int n = 0;
            if (!_inTrash && FlowLibrary.TryManagementEntries(true, out trashFlows, out error))
            {
                int macros = MacroLibrary.TrashCount();
                if (string.IsNullOrEmpty(MacroLibrary.LastError)) n = macros + trashFlows.Count;
            }
            _trash.Caption = _inTrash ? "Voltar à biblioteca" : "Lixeira" + (n > 0 ? " (" + n + ")" : "");
            _trash.Icon = _inTrash ? Icons.Folder : Icons.Trash;
            Header.Subtitle = _inTrash ? "Lixeira · macros, autocliques e fluxos removidos" : "Macros, autocliques e fluxos — cada um no seu lugar";
            Header.Invalidate();
            int idx = 0;
            for (int i = 0; i < _shown.Count; i++)
                if (!string.IsNullOrEmpty(selectPath) && string.Equals(_shown[i].Path, selectPath, StringComparison.OrdinalIgnoreCase)) idx = i;
            _list.SetSelection(_shown.Count == 0 ? -1 : idx);
            var now = Current;
            if (now == null || !string.Equals(now.Path, before, StringComparison.OrdinalIgnoreCase)) _collapsed = false;
            _list.Reload();
            FillDetails();
            Relayout();
        }

        private void FillDetails() { ShowDetails(true); }

        // `rebuild` false: only the part chosen changed, or the parts were
        // opened or shut: the flow is not read again.
        private void ShowDetails(bool rebuild)
        {
            var e = Current;
            bool has = e != null;
            bool trash = _inTrash;
            bool flow = has && e.IsFlow;
            if (rebuild) FillFlowContents(flow && !trash ? e : null);
            var part = CurrentPart;
            // 3.5.16: a part chosen shows what it is and the way to it; the
            // flow's own actions come back with the flow chosen.
            bool actions = !trash && part == null;
            _sideCap.Text = part != null ? "PARTE DO FLUXO" : flow ? "FLUXO ESCOLHIDO" : "AUTOMAÇÃO ESCOLHIDA";
            _txtName.Visible = actions; _rename.Visible = actions; _use.Visible = actions; _dup.Visible = actions;
            _remove.Visible = actions; _export.Visible = actions;
            _import.Visible = !trash; _folder.Visible = !trash;
            _openItem.Visible = part != null;
            _restore.Visible = trash; _delete.Visible = trash; _empty.Visible = trash;
            _filterCap.Visible = !trash; _filter.Visible = !trash;
            // 3.5.16: that "Para a Lixeira" does not delete is said when it is sent (DoRemove).
            _hint.Text = trash ? "Restaurar devolve a automação à lista. Apagar de vez remove o arquivo do disco e não tem volta." : "";
            _txtName.Enabled = has;
            _rename.Enabled = has;
            _use.Enabled = has && e.Usable;
            _dup.Enabled = has && !e.Broken;
            _remove.Enabled = has;
            _export.Enabled = has && !e.Broken;
            _restore.Enabled = has && !e.Broken;
            _delete.Enabled = has;
            _empty.Enabled = _readError == null && _all.Count > 0;
            _icon.Image = null;
            _unbind.Visible = false;
            _use.Caption = has && e.IsAutoClick ? "Usar este autoclique" : "Usar este macro";
            if (flow) _use.Caption = "Abrir fluxo no editor";
            _use.Icon = flow ? Icons.Flow : Icons.TrayIn;
            _use.Enabled = has && (flow ? !e.Broken && !trash : e.Usable);
            _dup.Visible = actions && !flow;
            string folder = flow ? "Abrir a pasta dos fluxos" : "Abrir a pasta das automações";
            _folder.AccessibleName = folder;
            _tips.SetToolTip(_folder, folder);
            _organize.Visible = false;
            List<FlowEntry> users = null;
            string usageError = null;
            if (actions && has && !flow && !e.Broken)
                _organize.Visible = FlowLibrary.TryUsersOf(e.Path, out users, out usageError) && !e.IsAutoClick && users.Count > 0;
            if (!trash && !string.IsNullOrEmpty(AutomationCatalog.ReadError))
                _hint.Text = "A organização não pôde ser lida. Nenhum macro foi ocultado. " + AutomationCatalog.ReadError;
            if (trash && !string.IsNullOrEmpty(MacroLibrary.LastError))
                _hint.Text = "Não consegui ler a Lixeira dos macros. Nenhum arquivo foi removido. " + MacroLibrary.LastError;

            if (!has)
            {
                _name.Text = _readError != null ? "Falha ao atualizar" : trash ? "Lixeira vazia" : "Nenhuma automação";
                _details.Text = _readError ?? (trash ? "\"Para a Lixeira\" e Regravar guardam a automação antiga aqui." : "Macros, autocliques e fluxos salvos aparecem aqui.");
                _txtName.Text = "";
                Relayout();
                return;
            }
            _txtName.Text = e.Name;
            if (part != null)
            {
                _name.Text = part.Name.Length > 0 ? part.Name : part.Title;
                _details.Text = part.Role + " · " + part.Summary + "\nNo fluxo \"" + e.Name + "\": abra no fluxo para ver ou mudar.";
                Relayout();
                return;
            }
            _name.Text = e.Name;
            if (e.Broken)
                _details.Text = "Arquivo ilegível. Dá para mandar para a Lixeira ou abrir a pasta para olhar.";
            else if (flow)
            {
                _details.Text = e.ContentLabel() + " · salvo " + e.Saved.ToString("dd/MM/yyyy HH:mm") +
                    "\n" + (e.FlowReady ? "Abra no editor para configurar ou rodar. Não substitui o macro do Controle." : "Ainda precisa de um macro principal válido. Abra no editor para completar.");
                _icon.Image = e.Icon;
            }
            else if (!e.Usable)   // only a macro with no steps (an autoclick is unusable only when unreadable, above)
                _details.Text = "Macro sem passos. Ele não pode ser usado, mas ainda pode ser removido ou exportado.";
            else
            {
                _details.Text = DetailsFor(e);
                if (usageError != null) _details.Text += "\n" + usageError;
                if (users != null && users.Count > 0)
                    _details.Text += "\nUsado " + (users.Count == 1 ? "no fluxo " : "em " + users.Count + " fluxos: ") + FlowNames(users) +
                        (users.Count > 1 ? ". Edições deste arquivo afetam esses usos." : ".");
                if (!string.IsNullOrEmpty(e.OriginFlowPath))
                    _details.Text += e.VisibleInMacros ? "\nTambém aparece em Macros." : "\nOrganizado no fluxo; continua disponível em Todos.";
                _icon.Image = e.Icon;
                _unbind.Visible = !trash && e.IsDesktop && e.AppProcess.Length > 0;
            }
            Relayout();
        }

        // "Só roda no Roblox · 5 passos · ciclo 3,5 s" and "Gravado em ... ·
        // segue a janela · salvo 21/09/2026 14:02".
        internal static string DetailsFor(LibraryEntry e)
        {
            var cycle = e.CycleMs > 0 ? " · ciclo " + FormatSeconds(e.CycleMs) : "";
            var where = e.IsDesktop && e.AppName.Length > 0 ? "Só roda no " + e.AppName : e.TargetLabel;
            if (e.IsAutoClick)
                return where + " · " + e.ContentLabel() + "\nClica onde o mouse estiver · salvo " + e.Saved.ToString("dd/MM/yyyy HH:mm");
            string how = !e.IsDesktop ? "toques no Android" : e.FixedPositions ? "posições fixas (macro antigo)" : "segue a janela";
            return where + " · " + e.ContentLabel() + cycle +
                   "\nGravado em " + (string.IsNullOrEmpty(e.Resolution) ? "?" : e.Resolution.Replace('x', '×')) + " · " + how +
                   " · salvo " + e.Saved.ToString("dd/MM/yyyy HH:mm");
        }

        private static string FormatSeconds(int ms)
        {
            double s = ms / 1000.0;
            return s < 10 ? s.ToString("0.0").Replace('.', ',') + " s" : Math.Round(s) + " s";
        }

        // 3.3.3: Cancelar first and the action last, as everywhere (here the
        // red button came first, and on the Fluxos page last).
        private bool Confirm(string title, string objectName, string message, string yes)
        {
            return Host.Ask(new ChoiceSpec
            {
                Context = "Biblioteca",
                Title = title,
                ObjectName = objectName ?? "",
                ObjectIcon = string.IsNullOrEmpty(objectName) ? "" : Icons.Play,
                Message = message,
                Buttons = new[] { "Cancelar", yes },
                Roles = new[] { ButtonRole.Neutral, ButtonRole.Danger },
                ButtonIcons = new[] { "", Icons.Trash }
            }) == 1;
        }

        private void Tell(string text) { _details.Text = _readError == null ? text : text + "\n" + _readError; Relayout(); }

        // 3.5.16: the chosen flow's parts, as its map has them: the main, each
        // reaction (and the macro it runs), the box it leads to and that
        // box's own, one level deeper per box.
        private void FillFlowContents(LibraryEntry entry)
        {
            _flowItems.Clear();
            Flow flow = null;
            if (entry != null && !entry.Broken)
                try { flow = Flow.Load(entry.Path); } catch { flow = null; }
            if (flow != null)
            {
                AddFlowMacro("Macro principal", Icons.Play, flow.Main, "", "", 0);
                AddFlowBranchContents(flow, flow.Reactions, "", 0);
            }
            ShowParts();
        }

        // The parts under the chosen flow in the list, unless the person shut them.
        private void ShowParts()
        {
            var rows = new List<ListChild>();
            foreach (var item in _flowItems)
                rows.Add(new ListChild { Text = item.Title, Summary = item.Summary, Icon = item.Icon, Depth = item.Depth, Broken = item.Broken });
            bool open = !_collapsed && rows.Count > 0 && Current != null && Current.IsFlow && !_inTrash;
            _list.ShowChildren(open ? _list.SelectedIndex : -1, open ? rows : null);
        }

        // The part chosen in the list (null: the flow itself, or none).
        private FlowContentItem CurrentPart
        {
            get
            {
                int c = _list.SelectedChild;
                var e = Current;
                return e != null && e.IsFlow && !_inTrash && _list.Expanded == _list.SelectedIndex && c >= 0 && c < _flowItems.Count ? _flowItems[c] : null;
            }
        }

        private void AddFlowMacro(string role, string icon, string macroFile, string nodeId, string reactionId, int depth)
        {
            if (string.IsNullOrEmpty(macroFile))
            {
                AddFlowRow(role, icon, "", "Abra no fluxo para escolher", nodeId, reactionId, depth, false);
                return;
            }
            var path = FlowLibrary.MacroPath(macroFile);
            var e = path == null || !File.Exists(path) ? new LibraryEntry { Name = Path.GetFileNameWithoutExtension(macroFile), Broken = true } : MacroLibrary.Describe(path);
            int count; _flowUseCounts.TryGetValue(macroFile, out count);
            string summary = e.Broken ? "Macro não encontrado ou ilegível" : e.ContentLabel() + (count > 1 ? " · compartilhado por " + count + " fluxos" : "");
            AddFlowRow(role, icon, e.Name, summary, nodeId, reactionId, depth, e.Broken);
        }

        private void AddFlowRow(string role, string icon, string name, string summary, string nodeId, string reactionId, int depth, bool broken)
        {
            _flowItems.Add(new FlowContentItem
            {
                Role = role, Icon = icon, Name = name ?? "", Summary = summary ?? "", Depth = depth, Broken = broken,
                NodeId = nodeId ?? "", ReactionId = reactionId ?? ""
            });
        }

        private void AddFlowBranchContents(Flow flow, List<Reaction> reactions, string nodeId, int depth)
        {
            if (depth > Flow.MaxDepth || reactions == null) return;
            foreach (var reaction in reactions)
            {
                // 3.5.16 (S1): an unnamed one by its name in the whole flow, as the map says it.
                AddFlowRow("Reação", Icons.Image, flow.DisplayNameOf(reaction), reaction.Off ? "Desativada · editar no fluxo" :
                    (reaction.StallAfterMinutes > 0 ? "Recuperação por falta de progresso" : "Quando aparecer a imagem") +
                    (reaction.Everywhere ? " · global" : ""), nodeId, reaction.Id, depth, false);
                if (reaction.Act == "macro") AddFlowMacro("Macro da reação", Icons.Play, reaction.Macro, nodeId, reaction.Id, depth);
                if (reaction.Next == null) continue;
                if (reaction.Next.IsWatch) AddFlowRow("Caixa", Icons.Eye, "Espera a próxima reação", "Nenhum macro roda aqui: espera uma reação", reaction.Next.Id, "", depth + 1, false);
                else AddFlowMacro("Caixa", Icons.Window, reaction.Next.Macro, reaction.Next.Id, "", depth + 1);
                AddFlowBranchContents(flow, reaction.Next.Reactions, reaction.Next.Id, depth + 1);
            }
        }

        private void OpenFlowContent()
        {
            var current = Current;
            var part = CurrentPart;
            if (current == null || part == null) return;
            Host.OpenFlowItem(current.Path, part.NodeId, part.ReactionId);
        }

        private void OpenOrganizationMenu()
        {
            var current = Current;
            if (current == null || current.IsFlow || current.IsAutoClick || _inTrash) return;
            List<FlowEntry> users;
            string error;
            if (!FlowLibrary.TryUsersOf(current.Path, out users, out error)) { Tell(error); return; }
            if (users.Count == 0) return;
            if (_organizationMenu != null) { _organizationMenu.Close(); _organizationMenu.Dispose(); }
            _organizationMenu = AppMenu.Create(Host.Theme);
            if (!string.IsNullOrEmpty(current.OriginFlowPath))
            {
                var show = AppMenu.Add(_organizationMenu, "Também mostrar em Macros", "", delegate
                {
                    if (!AutomationCatalog.SetVisibleInMacros(current.Path, true)) { Tell("Não consegui atualizar a organização: " + AutomationCatalog.LastError); return; }
                    Reload(current.Path);
                }, chosen: current.VisibleInMacros);
                show.Name = "show";
                AppMenu.Separator(_organizationMenu);
            }
            foreach (var user in users)
            {
                var flow = user;
                var group = AppMenu.Add(_organizationMenu, "Organizar no fluxo: " + flow.Name, Icons.Flow, delegate
                {
                    if (!AutomationCatalog.MarkCreatedForFlow(current.Path, flow.Path)) { Tell("Não consegui atualizar a organização: " + AutomationCatalog.LastError); return; }
                    Reload(current.Path);
                });
                group.Name = "flow:" + Path.GetFileName(flow.Path);
            }
            AppMenu.Show(_organizationMenu, _organize, new Point(0, _organize.Height), Host.Theme);
        }

        public override void LeavePage() { if (_organizationMenu != null) _organizationMenu.Close(); }
        protected override void Dispose(bool disposing)
        {
            if (disposing && _organizationMenu != null) _organizationMenu.Dispose();
            if (disposing) _tips.Dispose();
            base.Dispose(disposing);
        }

        // --- actions ---------------------------------------------------------

        private void DoRename()
        {
            var e = Current;
            if (e == null || _inTrash) return;
            var wanted = MacroLibrary.Sanitize(_txtName.Text);
            if (wanted == e.Name) return;
            try
            {
                Macro saved = null;
                var to = e.IsFlow ? FlowLibrary.Rename(e.Path, wanted) : MacroLibrary.Rename(e.Path, wanted, out saved);
                if (e.IsFlow) Host.FlowMoved(e.Path, to); else Host.LibraryMoved(e.Path, to, saved);
                Reload(to);
            }
            catch (Exception ex)
            {
                // A failed dependency update may retain a protective copy.
                // Show it, keep the original selected, then display the error
                // (Reload clears the details line).
                Reload(e.Path);
                Tell("Não consegui renomear: " + ex.Message);
                _txtName.SelectAllAndFocus();
            }
        }

        private void DoUse()
        {
            var e = Current;
            if (e == null || (e.IsFlow ? e.Broken : !e.Usable)) return;
            if (e.IsFlow) { Host.OpenFlowItem(e.Path, "", ""); return; }
            Host.UseFromLibrary(e.Path);
        }

        private void DoDuplicate()
        {
            var e = Current;
            if (e == null || e.IsFlow) return;
            string made = null;
            try { made = MacroLibrary.Duplicate(e.Path); }
            catch (Exception ex) { Tell("Não consegui duplicar: " + ex.Message); return; }
            Reload(made ?? e.Path);
        }

        private void DoRemove()
        {
            var e = Current;
            if (e == null) return;
            if (e.IsFlow)
            {
                if (!Confirm("Mandar fluxo para a Lixeira?", e.Name, "Só o fluxo será removido. Seus macros e gravações continuam guardados. " +
                        "Na Lixeira ele não é apagado de vez: dá para restaurar.", "Mandar para a Lixeira")) return;
                if (!FlowLibrary.Trash(e.Path)) { Tell("Não consegui mandar o fluxo para a Lixeira. " + FlowLibrary.LastError); return; }
                Host.FlowMoved(e.Path, null); Reload(null); SaidTrashed(e.Name); return;
            }
            // Flows use the macro's own file: without it they cannot run. They
            // keep pointing at it, so Restaurar brings them back as they were.
            List<FlowEntry> users;
            string error;
            if (!FlowLibrary.TryUsersOf(e.Path, out users, out error)) { Tell(error); return; }
            if (users.Count > 0)
            {
                var names = new List<string>();
                foreach (var u in users) names.Add("\"" + u.Name + "\"");
                if (!Confirm("Mandar para a Lixeira?", e.Name,
                        "Ele é usado " + (users.Count == 1 ? "no fluxo " : "nos fluxos ") + string.Join(", ", names.ToArray()) +
                        ". Na Lixeira ele não é apagado de vez, mas " + (users.Count == 1 ? "esse fluxo não roda" : "esses fluxos não rodam") +
                        " até ele voltar (**Restaurar**) ou você escolher outro macro na página Fluxos.", "Mandar para a Lixeira")) return;
            }
            if (!MacroLibrary.Trash(e.Path)) { Tell("Não consegui mandar para a Lixeira. " + (MacroLibrary.LastError ?? "O arquivo pode estar aberto em outro programa.")); return; }
            Host.LibraryMoved(e.Path, null);
            Reload(null);
            SaidTrashed(e.Name);
        }

        // 3.5.16: what was always on the page ("Para a Lixeira" does not
        // delete), said when it is done: there is the way back.
        private void SaidTrashed(string name)
        {
            _hint.Text = "\"" + name + "\" foi para a Lixeira: dá para restaurar de lá.";
            Relayout();
        }

        private void DoRestore()
        {
            var e = Current;
            if (e == null) return;
            var made = e.IsFlow ? FlowLibrary.Restore(e.Path) : MacroLibrary.Restore(e.Path);
            if (made == null) { Tell("Não consegui restaurar esta automação. " + (e.IsFlow ? FlowLibrary.LastError : MacroLibrary.LastError)); return; }
            _inTrash = false;
            Reload(made);
        }

        private void DoDeleteForever()
        {
            var e = Current;
            if (e == null) return;
            if (e.IsFlow)
            {
                if (!Confirm("Apagar fluxo de vez?", e.Name, "O arquivo do fluxo sai do disco. **Não tem volta.** Seus macros e gravações continuam guardados.", "Apagar de vez")) return;
                if (!FlowLibrary.DeleteForever(e.Path)) { Tell("Não consegui apagar o fluxo. " + FlowLibrary.LastError); return; }
                Reload(null); return;
            }
            // Flows still waiting for it (Restaurar would bring them back) lose it for good.
            List<FlowEntry> waiting;
            string error;
            if (!FlowLibrary.TryWaitingFor(e.Path, out waiting, out error)) { Tell(error); return; }
            string flows = "";
            if (waiting.Count > 0)
                flows = (waiting.Count == 1 ? " O fluxo " + FlowNames(waiting) + " ainda espera por ele e fica sem rodar"
                                            : " Os fluxos " + FlowNames(waiting) + " ainda esperam por ele e ficam sem rodar") +
                        " até você escolher outro macro na página Fluxos.";
            if (!Confirm("Apagar de vez?", e.Name, "Ele sai do disco. **Não tem volta.**" + flows, "Apagar de vez")) return;
            if (!MacroLibrary.DeleteForever(e.Path)) { Tell("Não consegui apagar este arquivo. Ele continua na Lixeira."); return; }
            Reload(null);
        }

        private void DoEmptyTrash()
        {
            if (!_inTrash || _readError != null || _all.Count == 0) return;
            var waiting = new List<FlowEntry>();
            foreach (var t in _all)
            {
                if (t.IsFlow) continue;
                List<FlowEntry> dependencies;
                string error;
                if (!FlowLibrary.TryWaitingFor(t.Path, out dependencies, out error)) { Tell(error); return; }
                foreach (var w in dependencies)
                    if (!waiting.Exists(x => string.Equals(x.Path, w.Path, StringComparison.OrdinalIgnoreCase))) waiting.Add(w);
            }
            string flows = "";
            if (waiting.Count > 0)
                flows = (waiting.Count == 1 ? " O fluxo " + FlowNames(waiting) + " ainda espera por um macro da Lixeira e fica sem rodar"
                                            : " Os fluxos " + FlowNames(waiting) + " ainda esperam por macros da Lixeira e ficam sem rodar") +
                        " até você escolher outro macro na página Fluxos.";
            if (!Confirm("Esvaziar a lixeira?", null, _all.Count + (_all.Count == 1 ? " automação será apagada" : " automações serão apagadas") + " do disco. **Não tem volta.**" + flows, "Esvaziar a lixeira")) return;
            int expected = _all.Count;
            // Files arriving during the question were not part of the confirmation.
            int removed = 0;
            foreach (var item in _all)
                if (item.IsFlow ? FlowLibrary.DeleteForever(item.Path) : MacroLibrary.DeleteForever(item.Path)) removed++;
            Reload(null);
            if (removed < expected) Tell("Alguns arquivos não puderam ser apagados. Eles continuam na Lixeira.");
        }

        private static string FlowNames(List<FlowEntry> flows)
        {
            var names = new List<string>();
            foreach (var f in flows) names.Add("\"" + f.Name + "\"");
            return string.Join(", ", names.ToArray());
        }

        private void DoImport()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Importar automação";
                dlg.Filter = "MacroTouch (*.json;*.mtfluxo)|*.json;*.mtfluxo|Todos os arquivos (*.*)|*.*";
                if (dlg.ShowDialog(Host.Window) != DialogResult.OK) return;
                ImportFile(dlg.FileName);
            }
        }

        internal void ImportFile(string file)
        {
            try
            {
                if (string.Equals(Path.GetExtension(file), FlowLibrary.BundleExtension, StringComparison.OrdinalIgnoreCase))
                {
                    if (new FileInfo(file).Length > 96L * 1024 * 1024) throw new InvalidDataException("O arquivo é grande demais.");
                    var result = FlowLibrary.ImportBundle(File.ReadAllText(file, System.Text.Encoding.UTF8));
                    _filter.SelectedIndex = 3;
                    Reload(result.FlowPath);
                    Tell(ImportedText(result.MacrosAdded, result.MacrosSame) + " Ensaie no jogo antes de deixar sozinho." +
                        (result.Missing.Count == 0 ? "" : " Partes a completar: " + string.Join("; ", result.Missing.ToArray())));
                    return;
                }
                // Shared JSON is untrusted input. The import loader
                // validates its steps and drops AppExe, so merely viewing
                // its icon never opens a sender-controlled filesystem path.
                var m = Macro.LoadImported(file);
                if (m == null) throw new Exception("Não é um arquivo de automação válido.");
                var name = string.IsNullOrEmpty(m.Name) ? Path.GetFileNameWithoutExtension(file) : m.Name;
                _filter.SelectedIndex = 0;
                Reload(MacroLibrary.SaveImported(m, name));
                // What the import changed is said, as when a slot loads it.
                if (m.HadUnsafeInput)
                    Tell("Importado com ajustes: " + (string.IsNullOrEmpty(m.ValidationWarning) ? "alguns passos foram corrigidos" : m.ValidationWarning) + ".");
            }
            catch (Exception ex) { Tell("Não consegui importar: " + ex.Message); }
        }

        private void DoExport()
        {
            var e = Current;
            if (e == null) return;
            string error;
            if (e.IsFlow) { bool failed; error = FlowsPage.ExportDialog(Host.Window, e.Path, e.Name, out failed); }
            else error = ExportDialog(Host.Window, e.Path, e.Name);
            if (error != null) Tell(error);
        }

        // Shared with the drawer's Detalhes. Null when it worked or was
        // cancelled; otherwise what went wrong.
        // For the tests: answers the file dialog (the suggested name in, the
        // chosen path out, null for Cancelar) instead of showing it.
        internal static Func<string, string> ExportPathForTests = null;

        internal static string ExportDialog(IWin32Window owner, string path, string name)
        {
            string target;
            if (ExportPathForTests != null) target = ExportPathForTests(name + MacroLibrary.Extension);
            else
                using (var dlg = new SaveFileDialog())
                {
                    dlg.Title = "Exportar automação";
                    dlg.Filter = "Automação do MacroTouch (*.json)|*.json";
                    dlg.FileName = name + MacroLibrary.Extension;
                    target = dlg.ShowDialog(owner) == DialogResult.OK ? dlg.FileName : null;
                }
            if (target == null) return null;
            try
            {
                if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Escolha uma pasta ou um nome diferente do arquivo original.");
                var m = Macro.Load(path);
                if (m == null) throw new InvalidDataException("O arquivo da automação não pôde ser lido.");
                // AppExe is only a local icon hint and can contain the
                // Windows username/install path. AppProcess is sufficient
                // for playback binding, so never share AppExe.
                var copy = m.Clone();
                copy.AppExe = "";
                copy.FrameRecordingId = "";
                copy.Save(target);
                return null;
            }
            catch (Exception ex) { return "Não consegui exportar: " + ex.Message; }
        }

        // Frees a screen macro from its program, for the rare case of a macro
        // shared between PCs where the game has a different executable.
        private void DoUnbind()
        {
            var e = Current;
            if (e == null) return;
            string error = Unbind(Host, e.Path, e.IsAutoClick, string.IsNullOrEmpty(e.AppName) ? e.AppProcess : e.AppName);
            if (error == "") return;   // cancelled
            Reload(e.Path);
            Tell(error ?? ("Proteção removida. Este " + (e.IsAutoClick ? "autoclique" : "macro") +
                           " agora usa as posições absolutas gravadas e não acompanha mais a janela."));
        }

        // Null: done. "": cancelled. Otherwise the reason it failed.
        internal static string Unbind(IPageHost host, string path, bool autoClick, string app)
        {
            var kind = autoClick ? "autoclique" : "macro";
            // Flows run this same file: they lose the protection with it.
            List<FlowEntry> users;
            string usageError;
            if (!FlowLibrary.TryUsersOf(path, out users, out usageError)) return usageError;
            string flows = users.Count == 0 ? ""
                : users.Count == 1 ? "O fluxo " + FlowNames(users) + " usa este " + kind + " e fica sem a proteção junto com ele. "
                : "Os fluxos " + FlowNames(users) + " usam este " + kind + " e ficam sem a proteção junto com ele. ";
            // 3.3.3: Cancelar first and the action last, as in every question.
            if (host.Ask(new ChoiceSpec
                {
                    Title = "Remover proteção da janela?",
                    ObjectName = Path.GetFileNameWithoutExtension(path),
                    ObjectIcon = Icons.Play,
                    Message = "Este " + kind + " deixará de exigir o programa \"" + app +
                              "\". Se outra janela estiver ativa, ele poderá clicar no programa errado. " +
                              (autoClick ? "" : "Ele também deixará de acompanhar movimentos e redimensionamentos da janela. ") +
                              flows +
                              "Só remova essa proteção se isso for **realmente necessário**.",
                    Buttons = new[] { "Cancelar", "Remover proteção" },
                    Roles = new[] { ButtonRole.Neutral, ButtonRole.Danger },
                    Icon = Icons.Warning
                }) != 1) return "";
            try
            {
                var m = Macro.Load(path);
                if (m == null) throw new InvalidDataException("o arquivo não pôde ser lido");
                m.AppName = ""; m.AppProcess = ""; m.AppExe = "";
                // Relative coordinates only make sense together with a
                // specific window. Once that identity is deliberately
                // removed, keep the recorded absolute points as a legacy
                // screen macro instead of leaving an unplayable/dangerously
                // ambiguous relative file behind.
                if (!m.IsAutoClick && (m.CoordinateMode == "window" || m.CoordinateMode == "client"))
                {
                    m.CoordinateMode = "screen";
                    m.WindowLeft = m.WindowTop = m.WindowWidth = m.WindowHeight = 0;
                }
                MacroLibrary.SaveOver(m, path);
                host.LibraryMoved(path, path);
                return null;
            }
            catch (Exception ex) { return "Não consegui remover a proteção da janela: " + ex.Message; }
        }

        // --- layout ------------------------------------------------------------

        // 3.5.16: enlarged, the list grows up to this, centred.
        protected override int MaxContent { get { return 1100; } }

        protected override int Arrange()
        {
            int w = Inner;
            int x0 = PadX;
            Header.Bounds = new Rectangle(x0, P(14), w, P(50));
            int y = Header.Bottom + P(6);
            int sideW = P(268);
            int sideX = x0 + w - sideW;
            int listW = w - sideW - P(14);
            bool stacked = w < P(570);
            if (stacked) { sideW = w; sideX = x0; listW = w; }
            if (!_inTrash)
            {
                int capW = Draw.MeasureText(_filterCap.Text, _filterCap.Font, 0f).Width + P(4);
                _filterCap.Bounds = new Rectangle(x0 + P(2), y, capW, P(30));
                _filter.Bounds = new Rectangle(_filterCap.Right + P(6), y, P(_filter.Width > 0 ? DesignWidth(_filter) : 240), P(30));
                // The library's own at the list's top end.
                int ib = P(30);
                _folder.Bounds = new Rectangle(x0 + listW - ib, y, ib, ib);
                _import.Bounds = new Rectangle(_folder.Left - P(4) - ib, y, ib, ib);
                y += P(30) + P(8);
            }

            int footH = P(28);
            int bottom = stacked ? y + P(260) : Math.Max(y + P(420), ClientSize.Height - P(12) - footH - P(8));
            _list.Bounds = new Rectangle(x0, y, listW, bottom - y);
            _trash.Bounds = new Rectangle(x0, bottom + P(8), Math.Max(P(190), _trash.MinimumWidthForCaption + P(26)), footH);

            int sy = stacked ? _trash.Bottom + P(18) : y;
            // The chosen one, on its card (3.5.15, I14).
            int pad = P(12), inner = Math.Max(P(60), sideW - pad * 2), cy = P(10);
            _sideCap.Bounds = new Rectangle(pad, cy + P(2), inner, P(14));
            cy += P(20);
            _name.Bounds = new Rectangle(pad, cy, inner, P(24));
            cy += P(26);
            bool icon = _icon.Image != null;
            int dx = icon ? pad + P(22) : pad;
            int dw = icon ? inner - P(22) : inner;
            int dh = Math.Max(P(36), Draw.MeasureWrappedHeight(_details.Text, _details.Font, dw) + P(2));
            _details.Bounds = new Rectangle(dx, cy, dw, dh);
            _icon.Visible = icon;
            _icon.Bounds = new Rectangle(pad, cy + P(1), P(16), P(16));
            cy += dh + P(10);
            _summary.Bounds = new Rectangle(sideX, sy, sideW, cy);
            sy += cy + P(10);
            if (_readError != null)
            {
                _retry.Bounds = new Rectangle(sideX, sy, sideW, P(34));
                sy += P(44);
            }
            var current = Current;
            bool flowSelected = current != null && current.IsFlow && !_inTrash;
            int half = (sideW - P(8)) / 2;
            if (CurrentPart != null)
            {
                // A part: the way to it, and nothing of the flow's.
                _openItem.Bounds = new Rectangle(sideX, sy, sideW, P(36));
                sy += P(44);
            }
            else if (!_inTrash)
            {
                if (flowSelected)
                {
                    _use.Bounds = new Rectangle(sideX, sy, sideW, P(36));
                    sy += P(44);
                }
                _txtName.Bounds = new Rectangle(sideX, sy, sideW, P(32));
                sy += P(40);
                _rename.Bounds = new Rectangle(sideX, sy, sideW, P(32));   // alone on its line: the whole column
                sy += P(40);
                if (!flowSelected)
                {
                    _use.Bounds = new Rectangle(sideX, sy, sideW, P(36));
                    sy += P(44);
                }
                // Duplicar and Exportar side by side (a flow: Exportar alone),
                // then Para a Lixeira on its own, last.
                bool dup = current != null && !current.IsFlow;
                if (dup)
                {
                    _dup.Bounds = new Rectangle(sideX, sy, half, P(32));
                    _export.Bounds = new Rectangle(sideX + half + P(8), sy, sideW - half - P(8), P(32));
                }
                else _export.Bounds = new Rectangle(sideX, sy, sideW, P(32));
                sy += P(40);
                _remove.Bounds = new Rectangle(sideX, sy, sideW, P(32));
                _remove.Role = ButtonRole.DangerOutline;
                sy += P(40);
            }
            else
            {
                _restore.Bounds = new Rectangle(sideX, sy, sideW, P(36));
                sy += P(44);
                _delete.Bounds = new Rectangle(sideX, sy, sideW, P(32));
                sy += P(40);
                _empty.Bounds = new Rectangle(sideX, sy, sideW, P(32));
                sy += P(40);
            }
            int hh = _hint.HeightFor(sideW);
            _hint.Visible = hh > 0;
            _hint.Bounds = new Rectangle(sideX, sy, sideW, Math.Max(1, hh));
            if (hh > 0) sy += hh + P(8);
            _unbind.Bounds = new Rectangle(sideX, sy, sideW, P(28));
            if (_unbind.Visible) sy += P(28);
            _organize.Bounds = new Rectangle(sideX, sy + P(6), sideW, P(32));
            if (_organize.Visible) sy += P(38);
            int needed = Math.Max(_trash.Bottom, sy) + P(12);
            return needed;
        }

        private static int DesignWidth(Control c) { return (int)Math.Round(c.Width * 96.0 / c.DeviceDpi); }

        // 3.5.15 (D3): "Fluxo importado com 1 macro novo e 2 reutilizados."
        internal static string ImportedText(int added, int same)
        {
            return "Fluxo importado com " + (added == 1 ? "1 macro novo" : added + " macros novos") + " e " + (same == 1 ? "1 reutilizado" : same + " reutilizados") + ".";
        }

        // --- the list ------------------------------------------------------------

        // 3.5.16: a part of the chosen flow, on its own row under it.
        internal sealed class ListChild
        {
            public string Text = "", Summary = "", Icon = "";
            public int Depth;      // boxes deep (0: the main's own)
            public bool Broken;    // its macro is missing or unreadable
        }

        internal class MacroList : ThemedControl
        {
            public IList<LibraryEntry> Entries = new List<LibraryEntry>();
            public string EmptyText = "Nenhuma automação salva ainda.";
            public Func<LibraryEntry, string> TagFor;
            // 3.5.16: the entries that open (a flow: its parts under it).
            public Func<LibraryEntry, bool> CanExpand;
            public event EventHandler SelectionChanged;
            public event EventHandler ChildChanged;      // a part chosen, or back to its entry
            public event EventHandler ToggleClicked;     // the chosen entry's parts asked open or shut
            public event EventHandler ChildActivated;    // Enter or a double click on a part

            private int _sel = -1;
            private int _hover = -1;      // a row on screen: an entry's or a part's
            private int _scroll;          // the first row shown
            private List<ListChild> _children = new List<ListChild>();
            private int _expanded = -1, _child = -1;

            private int RowHeight { get { return (int)Math.Round(52 * DeviceDpi / 96.0); } }
            // A part's row is lower than an entry's: it belongs to the one above.
            private int ChildHeight { get { return (int)Math.Round(40 * DeviceDpi / 96.0); } }
            private int S(int v) { return (int)Math.Round(v * DeviceDpi / 96.0); }

            public MacroList()
            {
                SetStyle(ControlStyles.Selectable, true);
                TabStop = true;
                AccessibleRole = AccessibleRole.List;
            }

            public int SelectedIndex
            {
                get { return _sel; }
                set
                {
                    if (_sel == value) return;
                    _sel = value;
                    // Another entry: the parts shown were the other one's.
                    _child = -1; _expanded = -1; _children = new List<ListChild>();
                    EnsureVisible();
                    Invalidate();
                    if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
                }
            }

            // 3.5.16: the part chosen (-1: the entry itself), of the entry open.
            public int SelectedChild
            {
                get { return _child; }
                set
                {
                    int c = _expanded >= 0 && _expanded == _sel && value >= 0 && value < _children.Count ? value : -1;
                    if (c == _child) return;
                    _child = c;
                    EnsureVisible();
                    Invalidate();
                    if (ChildChanged != null) ChildChanged(this, EventArgs.Empty);
                }
            }

            public int Expanded { get { return _expanded; } }
            public IList<ListChild> Children { get { return _children; } }

            // 3.5.16: the parts of entry 'index' under it (-1: none shown). The
            // part chosen stays chosen while the same entry stays open; opened,
            // the parts come into view as far as they fit, the entry first.
            public void ShowChildren(int index, List<ListChild> children)
            {
                bool same = index == _expanded;
                _expanded = index >= 0 && index < Entries.Count && children != null ? index : -1;
                _children = _expanded >= 0 ? children : new List<ListChild>();
                if (!same || _child >= _children.Count) _child = -1;
                if (_expanded >= 0 && !same && _children.Count > 0)
                {
                    EnsureVisible(RowOf(_expanded, _children.Count - 1));
                    EnsureVisible(RowOf(_expanded, -1));
                }
                EnsureVisible();
                Invalidate();
            }

            // Sets the selection without asking the page to fill again (it
            // is about to, with the whole new list).
            public void SetSelection(int index)
            {
                _sel = index;
                _child = -1; _expanded = -1; _children = new List<ListChild>();
                _scroll = 0;
                EnsureVisible();
                Invalidate();
            }

            public void Reload() { EnsureVisible(); Invalidate(); }

            private bool Expandable(int entry) { return CanExpand != null && entry >= 0 && entry < Entries.Count && CanExpand(Entries[entry]); }

            // ---- the rows: the entries, and the open one's parts under it ----

            private int ChildCount { get { return _expanded >= 0 && _expanded < Entries.Count ? _children.Count : 0; } }
            private int RowCount { get { return Entries.Count + ChildCount; } }

            // A row's entry, and its part (-1: the entry's own row).
            private void Row(int v, out int entry, out int child)
            {
                int n = ChildCount;
                if (n == 0 || v <= _expanded) { entry = v; child = -1; }
                else if (v <= _expanded + n) { entry = _expanded; child = v - _expanded - 1; }
                else { entry = v - n; child = -1; }
            }

            private int RowOf(int entry, int child)
            {
                if (entry < 0) return -1;
                int n = ChildCount;
                if (child >= 0 && n > 0 && entry == _expanded) return entry + 1 + Math.Min(child, n - 1);
                return n > 0 && entry > _expanded ? entry + n : entry;
            }

            private int HeightOf(int v) { int e, c; Row(v, out e, out c); return c >= 0 ? ChildHeight : RowHeight; }

            // How many entries a page holds (PgUp/PgDn, a click on the track).
            private int PageSize { get { return Math.Max(1, (Height - 2) / RowHeight); } }

            // The rows that fit whole from row 'from' down.
            private int FitFrom(int from)
            {
                int room = Height - 2, n = 0;
                for (int v = Math.Max(0, from); v < RowCount; v++) { room -= HeightOf(v); if (room < 0) break; n++; }
                return Math.Max(1, n);
            }

            // The furthest first row: the list's last row at its bottom.
            private int MaxScroll
            {
                get
                {
                    int room = Height - 2, n = 0;
                    for (int v = RowCount - 1; v >= 0; v--) { room -= HeightOf(v); if (room < 0) break; n++; }
                    return Math.Max(0, RowCount - Math.Max(1, n));
                }
            }

            private void EnsureVisible() { EnsureVisible(RowOf(_sel, _child)); }

            private void EnsureVisible(int v)
            {
                if (v >= 0)
                {
                    if (v < _scroll) _scroll = v;
                    else while (_scroll < v && v >= _scroll + FitFrom(_scroll)) _scroll++;
                }
                _scroll = Math.Max(0, Math.Min(MaxScroll, _scroll));
            }

            protected override void OnResize(EventArgs e) { base.OnResize(e); EnsureVisible(); }

            private int RowAt(Point p)
            {
                if (p.Y < 1 || p.Y >= Height - 1) return -1;
                int y = 1, shown = FitFrom(_scroll);
                for (int k = 0; k < shown && _scroll + k < RowCount; k++)
                {
                    int h = HeightOf(_scroll + k);
                    if (p.Y < y + h) return _scroll + k;
                    y += h;
                }
                return -1;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (_dragging)
                {
                    var track = TrackRect;
                    int span = track.Height - ThumbRect.Height;
                    if (span > 0)
                        ScrollTo((int)Math.Round((e.Y - _dragOffset - track.Top) / (double)span * MaxScroll));
                    base.OnMouseMove(e);
                    return;
                }
                int h = OnBar(e.Location) ? -1 : RowAt(e.Location);
                if (h != _hover) { _hover = h; Invalidate(); }
                base.OnMouseMove(e);
            }

            protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                Focus();
                // The bar on the right is dragged like any scroll bar, and a
                // click on its track moves a page. It was drawn only: dragging
                // it selected the row under the pointer instead.
                if (e.Button == MouseButtons.Left && OnBar(e.Location))
                {
                    var thumb = ThumbRect;
                    if (e.Y >= thumb.Top && e.Y < thumb.Bottom)
                    {
                        _dragging = true;
                        _dragOffset = e.Y - thumb.Top;
                        Capture = true;
                    }
                    else ScrollTo(_scroll + (e.Y < thumb.Top ? -PageSize : PageSize));
                    base.OnMouseDown(e);
                    return;
                }
                int v = RowAt(e.Location);
                if (v >= 0) ClickRow(v, e.Clicks, e.Button == MouseButtons.Left);
                base.OnMouseDown(e);
            }

            // 3.5.16: a part is chosen (a double click opens it); the chosen
            // flow clicked again shuts or opens its parts; from a part, the
            // flow's row goes back to the flow.
            private void ClickRow(int v, int clicks, bool left)
            {
                int entry, child;
                Row(v, out entry, out child);
                if (child >= 0)
                {
                    SelectedChild = child;
                    if (left && clicks >= 2 && ChildActivated != null) ChildActivated(this, EventArgs.Empty);
                    return;
                }
                if (entry != _sel) { SelectedIndex = entry; return; }
                if (_child >= 0) { SelectedChild = -1; return; }
                if (left && clicks == 1 && Expandable(entry) && ToggleClicked != null) ToggleClicked(this, EventArgs.Empty);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                if (_dragging) { _dragging = false; Capture = false; }
                base.OnMouseUp(e);
            }

            // The mouse taken away in the middle of a drag (Alt+Tab, another
            // window): the release never comes here, and the list kept
            // scrolling with the pointer, no button pressed, until a click.
            protected override void OnMouseCaptureChanged(EventArgs e)
            {
                _dragging = false;
                base.OnMouseCaptureChanged(e);
            }

            private bool _dragging;
            private int _dragOffset;

            private bool Scrollable { get { return MaxScroll > 0; } }
            private Rectangle TrackRect { get { return new Rectangle(Width - S(8), S(6), S(4), Height - S(12)); } }
            private Rectangle ThumbRect
            {
                get
                {
                    var track = TrackRect;
                    // The share of the rows' height a page shows.
                    long total = (long)Entries.Count * RowHeight + (long)ChildCount * ChildHeight;
                    int thumbH = Math.Max(S(24), (int)(track.Height * (long)PageSize * RowHeight / Math.Max(1L, total)));
                    int span = track.Height - thumbH;
                    int y = track.Top + (int)Math.Round(span * (_scroll / (double)Math.Max(1, MaxScroll)));
                    return new Rectangle(track.X, y, track.Width, thumbH);
                }
            }

            // The bar is thin to look at; to hit, the whole right edge counts.
            private bool OnBar(Point p) { return Scrollable && p.X >= Width - S(16) && p.X < Width; }

            private void ScrollTo(int value)
            {
                int v = Math.Max(0, Math.Min(MaxScroll, value));
                if (v == _scroll) return;
                _scroll = v;
                Invalidate();
            }

            private int _wheelRest;

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                _scroll = Math.Max(0, Math.Min(MaxScroll, _scroll - Wheel.Notches(ref _wheelRest, e.Delta)));
                Invalidate();
                var h = e as HandledMouseEventArgs;
                if (h != null) h.Handled = true;   // the page behind does not scroll too
                base.OnMouseWheel(e);
            }

            protected override bool IsInputKey(Keys k)
            {
                return k == Keys.Up || k == Keys.Down || k == Keys.Left || k == Keys.Right || (k == Keys.Enter && _child >= 0) || base.IsInputKey(k);
            }

            // Up and Down go row by row, parts too; Right opens the chosen
            // flow's parts, Left shuts them (from a part: back to its flow);
            // Enter opens a part. Home, End and the pages go by entries.
            protected override void OnKeyDown(KeyEventArgs e)
            {
                int v = RowOf(_sel, _child);
                if (e.KeyCode == Keys.Up && v > 0) { GoToRow(v - 1); e.Handled = true; }
                else if (e.KeyCode == Keys.Down && v < RowCount - 1) { GoToRow(v + 1); e.Handled = true; }
                else if (e.KeyCode == Keys.Right && _child < 0 && _sel >= 0 && _expanded != _sel && Expandable(_sel))
                { if (ToggleClicked != null) ToggleClicked(this, EventArgs.Empty); e.Handled = true; }
                else if (e.KeyCode == Keys.Left && _child >= 0) { SelectedChild = -1; e.Handled = true; }
                else if (e.KeyCode == Keys.Left && _sel >= 0 && _expanded == _sel)
                { if (ToggleClicked != null) ToggleClicked(this, EventArgs.Empty); e.Handled = true; }
                else if (e.KeyCode == Keys.Enter && _child >= 0) { if (ChildActivated != null) ChildActivated(this, EventArgs.Empty); e.Handled = true; }
                else if (e.KeyCode == Keys.Home && Entries.Count > 0 && (_sel != 0 || _child >= 0)) { GoToEntry(0); e.Handled = true; }
                else if (e.KeyCode == Keys.End && Entries.Count > 0 && (_sel != Entries.Count - 1 || _child >= 0)) { GoToEntry(Entries.Count - 1); e.Handled = true; }
                else if (e.KeyCode == Keys.PageUp && Entries.Count > 0 && _sel > 0) { GoToEntry(Math.Max(0, _sel - PageSize)); e.Handled = true; }
                else if (e.KeyCode == Keys.PageDown && Entries.Count > 0 && _sel < Entries.Count - 1)
                { GoToEntry(Math.Min(Entries.Count - 1, Math.Max(0, _sel) + PageSize)); e.Handled = true; }
                base.OnKeyDown(e);
            }

            private void GoToRow(int v)
            {
                int entry, child;
                Row(v, out entry, out child);
                if (entry != _sel) SelectedIndex = entry;
                else SelectedChild = child;
            }

            private void GoToEntry(int entry)
            {
                if (entry != _sel) SelectedIndex = entry;
                else SelectedChild = -1;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var all = new Rectangle(0, 0, Width - 1, Height - 1);
                var form = FindForm() as ChromeForm;
                using (var path = Draw.Rounded(all, S(10)))
                {
                    if (form != null && form.ArtBackground) form.PaintGlass(g, this, path);
                    using (var b = new SolidBrush(Color.FromArgb(form != null ? form.CardAlpha : 255, T.Surface))) g.FillPath(b, path);
                    // Reached with Tab, the list had no mark: its border takes the accent.
                    using (var p = new Pen(ShowsFocus ? Color.FromArgb(160, T.Accent) : T.Border)) g.DrawPath(p, path);
                }

                if (Entries.Count == 0)
                {
                    Draw.Text(g, EmptyText, Fonts.Body, T.Muted, all, ContentAlignment.MiddleCenter);
                    return;
                }

                int shown = FitFrom(_scroll), y = 1;
                for (int k = 0; k < shown && _scroll + k < RowCount; k++)
                {
                    int v = _scroll + k, entry, child;
                    Row(v, out entry, out child);
                    var r = new Rectangle(1, y, Width - 2, child >= 0 ? ChildHeight : RowHeight);
                    if (child >= 0) PaintChild(g, r, child, v);
                    else PaintEntry(g, r, entry, v);
                    // A line between entries; a flow's parts sit together under it.
                    if (k < shown - 1 && v + 1 < RowCount)
                    {
                        int ne, nc;
                        Row(v + 1, out ne, out nc);
                        if (nc < 0) using (var p = new Pen(T.Divider)) g.DrawLine(p, r.X + S(12), r.Bottom, r.Right - S(12), r.Bottom);
                    }
                    y += r.Height;
                }

                if (Scrollable)
                {
                    Draw.FillRounded(g, TrackRect, 2, Theme.Blend(T.Background, T.Surface, 0.5));
                    Draw.FillRounded(g, ThumbRect, 2, _dragging ? Theme.Blend(T.Border, T.Text, 0.35) : Theme.Blend(T.Border, T.Text, 0.15));
                }
                base.OnPaint(e);
            }

            private void PaintEntry(Graphics g, Rectangle r, int i, int v)
            {
                var entry = Entries[i];
                if (i == _sel && _child < 0)
                {
                    using (var b = new SolidBrush(Color.FromArgb(38, T.Accent))) g.FillRectangle(b, r);
                    using (var b = new SolidBrush(T.Accent)) g.FillRectangle(b, r.X, r.Y + S(8), S(3), r.Height - S(16));
                }
                else if (i == _sel)   // one of its parts is chosen: it stays marked, lighter
                    using (var b = new SolidBrush(Color.FromArgb(16, T.Accent))) g.FillRectangle(b, r);
                else if (v == _hover)
                    using (var b = new SolidBrush(Color.FromArgb(70, T.SurfaceHover))) g.FillRectangle(b, r);

                int right = r.Right - S(14);
                // 3.5.16: a flow says it opens: › shut, ⌄ open, at its end.
                if (Expandable(i))
                {
                    int c = S(14);
                    Icons.Paint(g, i == _expanded ? Icons.Down : Icons.Right, new Rectangle(right - c, r.Y + (r.Height - c) / 2, c, c), i == _sel ? T.Accent : T.Muted);
                    right -= c + S(8);
                }
                // "na vaga 1" on the right, for what a slot holds.
                string tag = TagFor != null ? TagFor(entry) ?? "" : "";
                if (tag.Length > 0)
                {
                    int tagW = Draw.MeasureText(tag, Fonts.Small, 0f).Width + S(14);
                    var tb = new Rectangle(right - tagW, r.Y + (r.Height - S(20)) / 2, tagW, S(20));
                    Draw.StrokeRounded(g, tb, tb.Height / 2, T.Border, 1f);
                    Draw.Text(g, tag, Fonts.Small, T.Muted, tb, ContentAlignment.MiddleCenter);
                    right = tb.Left - S(8);
                }

                var nameColor = entry.Broken ? T.Danger : T.Text;
                int tx = r.X + S(14);
                Draw.Text(g, entry.Name, Fonts.Control, nameColor, new Rectangle(tx, r.Y + S(8), right - tx, S(18)), ContentAlignment.MiddleLeft);
                // The game's icon opens the second line, right before its name.
                int sx = tx;
                var icon = entry.Icon;
                if (icon != null)
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(icon, new Rectangle(tx, r.Y + S(28), S(14), S(14)));
                    sx += S(18);
                }
                Draw.Text(g, entry.Summary(), Fonts.Small, T.Muted, new Rectangle(sx, r.Y + S(27), right - sx, S(16)), ContentAlignment.MiddleLeft);
            }

            // 3.5.16: a part: on a shade of its own under its flow, a thread
            // from the flow down the parts with a tick to each, deeper for each
            // box, its role's icon, its name and what it is.
            private void PaintChild(Graphics g, Rectangle r, int c, int v)
            {
                var part = _children[c];
                using (var b = new SolidBrush(Color.FromArgb(T.IsDark ? 46 : 14, 0, 0, 0))) g.FillRectangle(b, r);
                if (c == _child)
                {
                    using (var b = new SolidBrush(Color.FromArgb(38, T.Accent))) g.FillRectangle(b, r);
                    using (var b = new SolidBrush(T.Accent)) g.FillRectangle(b, r.X, r.Y + S(7), S(3), r.Height - S(14));
                }
                else if (v == _hover)
                    using (var b = new SolidBrush(Color.FromArgb(70, T.SurfaceHover))) g.FillRectangle(b, r);
                int thread = r.X + S(20), mid = r.Y + r.Height / 2;
                int ix = r.X + S(32) + Math.Min(part.Depth, 4) * S(14), isz = S(14);
                using (var p = new Pen(Theme.Blend(T.Border, T.Text, 0.15)))
                {
                    g.DrawLine(p, thread, r.Y, thread, c == _children.Count - 1 ? mid : r.Bottom);
                    g.DrawLine(p, thread, mid, ix - S(5), mid);
                }
                Icons.Paint(g, part.Icon, new Rectangle(ix, mid - isz / 2, isz, isz), part.Broken ? T.Danger : T.Accent);
                int tx = ix + isz + S(8), right = r.Right - S(14);
                Draw.Text(g, part.Text, Fonts.SmallBold, part.Broken ? T.Danger : T.Text, new Rectangle(tx, r.Y + S(4), right - tx, S(17)), ContentAlignment.MiddleLeft);
                Draw.Text(g, part.Summary, Fonts.Small, T.Muted, new Rectangle(tx, r.Y + S(20), right - tx, S(16)), ContentAlignment.MiddleLeft);
            }
        }
    }

    // --- Ajuda ------------------------------------------------------------------

    // One page, six things worth knowing. The keys shown are the ones
    // actually configured, not the defaults.
    internal class HelpPage : PageBase
    {
        // 3.5.16: enlarged, the topics keep a reading width, centred.
        protected override int MaxContent { get { return 880; } }

        private readonly List<Card> _cards = new List<Card>();
        private readonly List<TextLabel> _heads = new List<TextLabel>();
        private readonly List<TextLabel> _bodies = new List<TextLabel>();
        // Below the topics: macros and settings of an older copy, copied here.
        private readonly Card _bringCard = new Card();
        private readonly TextLabel _bringHead, _bringBody;
        private readonly IconButton _bring;

        public HelpPage(IPageHost host)
            : base(host, "ajuda", "Como usar o MacroTouch " + OtherCopies.MyVersion, "", false)
        {
            int count = Topics("", "", "").GetLength(0);
            for (int i = 0; i < count; i++)
            {
                var card = new Card();
                Content.Controls.Add(card);
                var head = new TextLabel { Font = Fonts.Eyebrow, Muted = true, LetterSpacing = 0.6f, Tag = "muted" };
                var body = new TextLabel { Font = Fonts.Small, Muted = true, Wrap = true, Tag = "muted", TextAlign = ContentAlignment.TopLeft };
                card.Controls.Add(head);
                card.Controls.Add(body);
                _cards.Add(card);
                _heads.Add(head);
                _bodies.Add(body);
            }
            Content.Controls.Add(_bringCard);
            _bringHead = new TextLabel { Text = "VEIO DE OUTRA VERSÃO?", Font = Fonts.Eyebrow, Muted = true, LetterSpacing = 0.6f, Tag = "muted" };
            _bringBody = new TextLabel
            {
                Text = "Os macros e as configurações de uma versão antiga do MacroTouch podem ser copiados para esta. " +
                       "Nada é movido nem apagado: a versão antiga continua como está.",
                Font = Fonts.Small, Muted = true, Wrap = true, Tag = "muted", TextAlign = ContentAlignment.TopLeft
            };
            _bring = new IconButton { Icon = Icons.Folder, Caption = "Trazer de outra versão...", Role = ButtonRole.Neutral, CornerRadius = 8, CaptionFont = Fonts.Control };
            _bringCard.Controls.Add(_bringHead);
            _bringCard.Controls.Add(_bringBody);
            _bringCard.Controls.Add(_bring);
            _bring.Click += delegate { Host.BringFromOtherVersion(); };
        }

        public override void EnterPage()
        {
            var s = Host.Settings;
            string rec = s.RecordKey.Display(), play = s.PlayKey.Display(), play2 = s.PlayKey2.Display();
            Header.Subtitle = "As teclas abaixo são as configuradas: " + rec + " · " + play + " · " + play2;
            Header.Invalidate();
            var topics = Topics(rec, play, play2);
            for (int i = 0; i < topics.GetLength(0); i++)
            {
                _heads[i].Text = topics[i, 0].ToUpperInvariant();
                _bodies[i].Text = topics[i, 1];
            }
            Relayout();
        }

        internal static string[,] Topics(string rec, string play, string play2)
        {
            return new[,]
            {
                { "Macro = sequência",
                  "Na gaveta Como rodar (a linha ⚙ embaixo do cartão), escolha o Modo: Emulador ou Tela do PC. Aperte " + rec +
                  ", faça os cliques no ritmo desejado e aperte " + rec + " de novo.\n" +
                  "No Controle, " + play + " inicia a primeira vaga. Durante a execução normal, aperte de novo para parar ou use " + rec + " para parar tudo." },
                { "Autoclique = modo próprio",
                  "Não grava passos: repete o botão escolhido onde o mouse estiver, no intervalo configurado, até você parar.\n" +
                  "Vincular uma janela é opcional e restringe onde ele funciona; se ela sair da frente, o autoclique pausa." },
                { "Emulador ou Tela do PC",
                  "EMULADOR envia toques para o Android: pode ficar coberto e deixa o mouse livre.\n" +
                  "TELA DO PC usa o mouse real e exige a janela certa na frente. Janela oculta ou não confirmada pausa o macro; janela fechada o faz parar." },
                { "O que fica na Biblioteca",
                  "A Biblioteca guarda macros, autocliques e fluxos. Cada modo lembra o último item da vaga. Na vaga, Remover só desassocia.\n" +
                  "Na Biblioteca, \"Para a Lixeira\" guarda o arquivo na Lixeira; Regravar guarda o anterior lá e Salvar cópia cria outro arquivo." },
                { "Dois ao mesmo tempo",
                  "\"+ 2ª vaga\", no cartão Automações, abre uma segunda automação. Vale uma no emulador e uma que usa o mouse (Macro de PC ou Autoclique). " +
                  "Dois usando o mouse não podem rodar juntos.\n" +
                  "No Controle, " + play + " controla a primeira vaga e " + play2 + " a segunda. Um fluxo usa a tecla principal. Se uma vaga estiver sem atalho, use o botão dela." },
                { "Seu primeiro fluxo",
                  "Escolha o macro inicial em Fluxos. Adicione uma reação e capture a barra do chefe no jogo ou na gravação.\n" +
                  "Em Fazer, escolha Só olhar. Em Depois, escolha Passa para outro macro e selecione Colocar unidades. Adicione a reação da carta nessa etapa." },
                { "Executar ou mudar de etapa?",
                  "Em Fazer, um macro é uma tarefa temporária. Escolha continuar para retomar a etapa atual. Em Depois, mudar de etapa ativa as reações do destino.\n" +
                  "As reações podem agir durante o macro. A próxima etapa pode aguardar a imagem anterior sumir." },
                { "Prévia, ensaio e execução",
                  "A Prévia simula as escolhas sem enviar comandos. No ensaio, O principal joga pode clicar de verdade. " +
                  "Se o ensaio estiver sozinho, " + rec + " pode marcar uma imagem que passou. Aperte de novo para parar.\n" +
                  "Em Fluxos, Rodar fluxo inicia o caminho selecionado. Confira o nome e o atalho na pílula." },
                { "Preparar a câmera",
                  "Use o olho na pílula com o macro parado. Imagem sobrepõe a referência, Passos mostra os pontos e Ambos combina os dois. " +
                  "Ajuste a câmera e o zoom manualmente. Sem foto, use os passos ou salve uma referência na preparação." },
                { "Se o macro travar",
                  "Na página Se travar, o Vigia VEM DESLIGADO. Ligando, escolha ao menos um detector: tela parada ou pontos sumidos.\n" +
                  "No padrão eles param e explicam. Se você escolher a recuperação, tentam apenas a tecla configurada antes de parar. " +
                  "Não ligue em jogo que fica parado de propósito." }
            };
        }

        protected override int Arrange()
        {
            int w = Inner;
            Header.Bounds = new Rectangle(PadX, P(14), w, P(50));
            int y = Header.Bottom + P(8);
            int gap = P(12);
            int cols = w < P(580) ? 1 : 2;
            int colW = (w - gap * (cols - 1)) / cols;
            for (int first = 0; first < _cards.Count; first += cols)
            {
                int h = P(140);
                int count = Math.Min(cols, _cards.Count - first);
                for (int col = 0; col < count; col++)
                {
                    int i = first + col;
                    int need = P(30) + Draw.MeasureWrappedHeight(_bodies[i].Text, _bodies[i].Font, colW - P(28)) + P(14);
                    h = Math.Max(h, need);
                }
                for (int col = 0; col < count; col++)
                {
                    int i = first + col;
                    _cards[i].Bounds = new Rectangle(PadX + col * (colW + gap), y, colW, h);
                    _heads[i].Bounds = new Rectangle(P(14), P(12), colW - P(28), P(14));
                    _bodies[i].Bounds = new Rectangle(P(14), P(30), colW - P(28), h - P(30) - P(10));
                }
                y += h + gap;
            }
            // The whole width: the text on the left, the button on the right.
            int buttonW = Math.Max(P(150), _bring.WidthForIconAndCaption);
            int textW = w - P(28) - buttonW - P(14);
            int bodyH = Draw.MeasureWrappedHeight(_bringBody.Text, _bringBody.Font, textW);
            int cardH = Math.Max(P(64), P(30) + bodyH + P(12));
            _bringCard.Bounds = new Rectangle(PadX, y, w, cardH);
            _bringHead.Bounds = new Rectangle(P(14), P(12), textW, P(14));
            _bringBody.Bounds = new Rectangle(P(14), P(30), textW, bodyH + P(2));
            _bring.Bounds = new Rectangle(w - P(14) - buttonW, (cardH - P(32)) / 2, buttonW, P(32));
            y += cardH + gap;
            return y + P(4);
        }
    }
}
