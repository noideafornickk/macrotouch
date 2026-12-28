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
    // leaves it). 3.6: how it shows itself is in LibraryPage.View.cs.
    internal partial class LibraryPage : PageBase
    {
        private List<LibraryEntry> _all = new List<LibraryEntry>();
        private List<LibraryEntry> _shown = new List<LibraryEntry>();
        // The flows that run each macro (its file's name), as last read.
        private readonly Dictionary<string, List<LibraryEntry>> _usedBy = new Dictionary<string, List<LibraryEntry>>(StringComparer.OrdinalIgnoreCase);
        private bool _manyPlaces;            // more than one game: the rows say which
        private int _keptCount;
        private int? _trashCount;             // null: unknown, not empty
        private bool _trashIncomplete;
        private string _readError, _retryPath;
        private bool _flowsUnread;           // what could not be read: the flows, not the macros
        private bool _inTrash, _loadedTrash;
        private string _selectPath, _beforeTrash;
        private string _listed;              // what the list last showed: which filter, or the Lixeira
        private bool _filtering;

        public LibraryPage(IPageHost host)
            : base(host, "biblioteca", "Biblioteca", "", false)
        {
            InitializeView();
        }

        // The page opens on the item of the selected slot.
        public void OpenOn(string path) { _selectPath = path; }

        public override void EnterPage()
        {
            _inTrash = false;
            Say(null, false);
            SetFilter(0);
            _listed = null;
            Reload(_selectPath);
            _selectPath = null;
        }

        // A name still being typed is saved on the way out; refused, the page
        // stays, with the reason.
        public override bool CanLeavePage()
        {
            if (_renaming) EndRename(true, true);
            return !_renaming;
        }

        // What the window changed in the library from here (steps, a copy).
        internal void ShowAgain(string path) { Reload(path); }

        private LibraryEntry Current
        {
            get { return _readError == null && _list.SelectedIndex >= 0 && _list.SelectedIndex < _shown.Count ? _shown[_list.SelectedIndex] : null; }
        }

        private void Reload(string selectPath)
        {
            List<LibraryEntry> macros, flows = null;
            string error, flowError = null;
            bool loaded = _inTrash ? MacroLibrary.TryTrashed(out macros, out error) : MacroLibrary.TryAll(out macros, out error);
            string unread = _inTrash ? MacroLibrary.LastError : AutomationCatalog.ReadError;
            _flowsUnread = (_inTrash || loaded) && !FlowLibrary.TryManagementEntries(_inTrash, out flows, out flowError);
            // Each Lixeira can be read independently. Keep the accessible
            // files available for restoration, but never empty a partial list.
            bool failed = !loaded || _flowsUnread || (_inTrash && !string.IsNullOrEmpty(unread));
            _trashIncomplete = _inTrash && failed && ((macros != null && macros.Count > 0) || (flows != null && flows.Count > 0));
            if (failed && !_trashIncomplete)
            {
                _retryPath = selectPath ?? (Current != null ? Current.Path : _retryPath);
                _readError = error ?? flowError ?? unread ?? "Verifique o acesso à pasta e tente novamente.";
                if (_loadedTrash != _inTrash)
                {
                    _shown = new List<LibraryEntry>();
                    _list.Entries = _shown;
                    _list.SetSelection(-1, true);
                }
                FillDetails();
                return;
            }
            _readError = _retryPath = null;
            _loadedTrash = _inTrash;
            _all = macros ?? new List<LibraryEntry>();
            if (flows == null) flows = new List<LibraryEntry>();
            _all.AddRange(flows);
            _usedBy.Clear();
            foreach (var flow in flows)
                if (!flow.Broken && flow.FlowMacros != null)
                    foreach (var file in flow.FlowMacros)
                    {
                        List<LibraryEntry> users;
                        if (!_usedBy.TryGetValue(file, out users)) _usedBy[file] = users = new List<LibraryEntry>();
                        if (!users.Contains(flow)) users.Add(flow);
                    }
            // In groups (not in the Lixeira), the last saved first.
            _all.Sort(delegate(LibraryEntry a, LibraryEntry b)
            {
                int by = _inTrash ? 0 : GroupRank(a).CompareTo(GroupRank(b));
                if (by == 0) by = b.Saved.CompareTo(a.Saved);
                return by != 0 ? by : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            string first = null;
            _manyPlaces = _all.Exists(delegate(LibraryEntry e)
            {
                string at = PlaceOf(e);
                if (at.Length == 0 || at == first) return false;
                if (first != null) return true;
                first = at;
                return false;
            });
            CountTrash();
            if (!_inTrash) DropTiles(false);
            // What an action just brought to the list (an autoclick restored
            // from the Lixeira with "Macros" chosen) is never left hidden by the
            // filter, with the selection on something else: back to Tudo.
            // Only here, for actions; choosing a filter goes through Refill.
            if (!_inTrash && _all.Exists(e => Same(e.Path, selectPath) && !Shows(_filter.SelectedIndex, e))) SetFilter(0);
            Refill(selectPath);
            // Something left out is said, never taken for an empty list.
            if (_trashIncomplete)
                Tell("A lista está incompleta. Você ainda pode restaurar os itens visíveis. " + (error ?? flowError ?? unread));
            else if (!string.IsNullOrEmpty(unread))
                Tell("Não consegui ler em que fluxo cada macro fica guardado: por enquanto, todos aparecem em Macros. " + unread);
        }

        private static int GroupRank(LibraryEntry e) { return e.IsFlow ? 0 : e.IsAutoClick ? 2 : 1; }

        private void CountTrash()
        {
            _trashCount = null;
            List<LibraryEntry> flows;
            string error;
            if (_inTrash || !FlowLibrary.TryManagementEntries(true, out flows, out error)) return;
            int macros = MacroLibrary.TrashCount();
            if (string.IsNullOrEmpty(MacroLibrary.LastError)) _trashCount = macros + flows.Count;
        }

        private void SetFilter(int index)
        {
            _filtering = true;
            try { _filter.SelectedIndex = index; } finally { _filtering = false; }
        }

        // Tudo, Fluxos, Macros, Autocliques.
        private static bool Shows(int filter, LibraryEntry e)
        {
            return filter == 0 || (filter == 1 && e.IsFlow) || (filter == 2 && !e.IsFlow && !e.IsAutoClick && e.VisibleInMacros) ||
                   (filter == 3 && !e.IsFlow && e.IsAutoClick);
        }

        private void Refill(string selectPath)
        {
            if (_readError != null) return;
            // The Lixeira hides the filter, so it shows everything: a filter
            // still applied there hid items nobody could bring back into
            // view, and "Esvaziar" deleted them along with the rest.
            int f = _inTrash ? 0 : _filter.SelectedIndex;
            _shown = _all.FindAll(e => Shows(f, e));
            _keptCount = f == 2 ? _all.FindAll(e => !e.IsFlow && !e.IsAutoClick && !e.VisibleInMacros).Count : 0;
            _list.Entries = _shown;
            _list.Title = _inTrash ? "Lixeira" : "Biblioteca";
            _list.EmptyHead = _inTrash ? "A Lixeira está vazia" : f == 1 ? "Nenhum fluxo ainda" : f == 3 ? "Nenhum autoclique ainda" : "Nenhum macro aqui";
            _list.EmptyText = _inTrash ? "O que você apagar, e as versões antigas de quem foi gravado de novo, ficam aqui."
                            : f == 1 ? "Um fluxo junta macros e decide o que fazer pelo que aparece na tela. Comece um em Novo."
                            : f == 3 ? "Ele repete um clique, sem gravar nada. Crie um em Novo."
                            : _keptCount > 0 ? "Os que você tem ficam guardados nos fluxos deles." : "Grave um em Novo: você joga, ele guarda cliques e teclas.";
            int at = _shown.FindIndex(e => Same(e.Path, selectPath));
            string now = _inTrash ? "trash" : f.ToString();
            _list.SetSelection(_shown.Count == 0 ? -1 : Math.Max(0, at), now != _listed);
            _listed = now;
            FillDetails();
        }

        // The Lixeira in the list's place, and back to what was chosen before it.
        private void ShowTrash(bool on)
        {
            if (on && !_inTrash) _beforeTrash = Current != null ? Current.Path : null;
            _inTrash = on;
            Say(null, false);
            Reload(on ? null : _beforeTrash);
            if (_list.CanFocus) _list.Focus();
        }

        // "Só roda no Roblox · 5 passos · volta de 3,5 s" and "Gravado em ... ·
        // segue a janela · salvo 21/09/2026 14:02".
        internal static string DetailsFor(LibraryEntry e)
        {
            var lap = e.CycleMs > 0 ? " · volta de " + StepScene.Lap(e.CycleMs) : "";
            var where = e.IsDesktop && e.AppName.Length > 0 ? "Só roda no " + e.AppName : e.TargetLabel;
            if (e.IsAutoClick)
                return where + " · " + e.ContentLabel() + "\nClica onde o mouse estiver · salvo " + e.Saved.ToString("dd/MM/yyyy HH:mm");
            string how = !e.IsDesktop ? "toques no Android" : e.FixedPositions ? "posições fixas (macro antigo)" : "segue a janela";
            return where + " · " + e.ContentLabel() + lap +
                   "\nGravado em " + (string.IsNullOrEmpty(e.Resolution) ? "?" : e.Resolution.Replace('x', '×')) + " · " + how +
                   " · salvo " + e.Saved.ToString("dd/MM/yyyy HH:mm");
        }

        // 3.3.3: Cancelar first and the action last, as everywhere (here the
        // red button came first, and on the Fluxos page last).
        private bool Confirm(string title, LibraryEntry about, string message, string yes)
        {
            return Host.Ask(new ChoiceSpec
            {
                Context = "Biblioteca",
                Title = title,
                ObjectName = about == null ? "" : about.Name,
                ObjectIcon = about == null ? "" : about.Broken ? Icons.Warning : IconOf(about),
                Message = message,
                Buttons = new[] { "Cancelar", yes },
                Roles = new[] { ButtonRole.Neutral, ButtonRole.Danger },
                ButtonIcons = new[] { "", Icons.Trash }
            }) == 1;
        }

        // --- actions ---------------------------------------------------------

        // False: refused, and the page says why.
        private bool DoRename()
        {
            var e = Current;
            if (e == null || _inTrash) return false;
            var wanted = MacroLibrary.Sanitize(_txtName.Text);
            if (wanted == e.Name) return true;
            try
            {
                Macro saved = null;
                var to = e.IsFlow ? FlowLibrary.Rename(e.Path, wanted) : MacroLibrary.Rename(e.Path, wanted, out saved);
                if (e.IsFlow) Host.FlowMoved(e.Path, to); else Host.LibraryMoved(e.Path, to, saved);
                Reload(to);
                return true;
            }
            catch (Exception ex)
            {
                // A failed dependency update may retain a protective copy.
                // Show it, keep the original selected, then display the error.
                Reload(e.Path);
                Tell("Não consegui renomear: " + ex.Message);
                return false;
            }
        }

        private void DoUse()
        {
            var e = Current;
            if (e == null || (e.IsFlow ? e.Broken : !e.Usable)) return;
            if (e.IsFlow) { Host.OpenFlowItem(e.Path, "", ""); return; }
            Host.UseFromLibrary(e.Path);
        }

        private void DoEditSteps()
        {
            var e = Current;
            if (e == null || _inTrash || e.IsFlow || e.IsAutoClick || e.Broken) return;
            Say(null, false);
            string why;
            if (!Host.EditLibraryMacro(e.Path, out why)) Tell(why);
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
                if (!Confirm("Mandar para a Lixeira?", e, "Só o fluxo sai. Os macros e as fotos dele continuam guardados. " +
                        "Na Lixeira ele não é apagado de vez: dá para restaurar.", "Mandar para a Lixeira")) return;
                if (!FlowLibrary.Trash(e.Path)) { Tell("Não consegui mandar o fluxo para a Lixeira. " + FlowLibrary.LastError); return; }
                Host.FlowMoved(e.Path, null); Reload(null); SaidTrashed(e.Name); return;
            }
            // Flows use the macro's own file: without it they cannot run. They
            // keep pointing at it, so Restaurar brings them back as they were.
            List<FlowEntry> users;
            string error;
            if (!FlowLibrary.TryUsersOf(e.Path, out users, out error)) { Tell(error); return; }
            if (users.Count > 0 && !Confirm("Mandar para a Lixeira?", e,
                    "Ele é usado " + (users.Count == 1 ? "no fluxo " : "nos fluxos ") + FlowNames(users) +
                    ". Na Lixeira ele não é apagado de vez, mas " + (users.Count == 1 ? "esse fluxo não roda" : "esses fluxos não rodam") +
                    " até ele voltar (**Restaurar**) ou você escolher outro macro na página Fluxos.", "Mandar para a Lixeira")) return;
            if (!MacroLibrary.Trash(e.Path)) { Tell("Não consegui mandar para a Lixeira. " + (MacroLibrary.LastError ?? "O arquivo pode estar aberto em outro programa.")); return; }
            Host.LibraryMoved(e.Path, null);
            Reload(null);
            SaidTrashed(e.Name);
        }

        // 3.5.16: what was always on the page ("Para a Lixeira" does not
        // delete), said when it is done: there is the way back.
        private void SaidTrashed(string name) { Say(name + " foi para a Lixeira: dá para restaurar de lá.", true); }

        private void DoRestore()
        {
            var e = Current;
            if (e == null) return;
            var made = e.IsFlow ? FlowLibrary.Restore(e.Path) : MacroLibrary.Restore(e.Path);
            if (made == null) { Tell("Não consegui restaurar " + e.Name + ". " + (e.IsFlow ? FlowLibrary.LastError : MacroLibrary.LastError)); return; }
            _inTrash = false;
            Reload(made);
            string name = Path.GetFileNameWithoutExtension(made);
            Say(e.Name + " voltou para a Biblioteca" + (name == e.Name ? "." : " como " + name + "."), true);
        }

        private void DoDeleteForever()
        {
            var e = Current;
            if (e == null) return;
            if (e.IsFlow)
            {
                if (!Confirm("Apagar de vez?", e, "O arquivo do fluxo sai do disco. **Isso não tem volta.** Os macros e as fotos dele continuam guardados.", "Apagar de vez")) return;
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
            if (!Confirm("Apagar de vez?", e, "O arquivo sai do disco. **Isso não tem volta.**" + flows, "Apagar de vez")) return;
            if (!MacroLibrary.DeleteForever(e.Path)) { Tell("Não consegui apagar este arquivo. Ele continua na Lixeira."); return; }
            Reload(null);
        }

        private void DoEmptyTrash()
        {
            if (!_inTrash || _readError != null || _trashIncomplete || _all.Count == 0) return;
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
            if (!Confirm("Esvaziar a Lixeira?", null, (_all.Count == 1 ? "O único item sai do disco." : "Os " + _all.Count + " itens saem do disco.") + " **Isso não tem volta.**" + flows, "Esvaziar")) return;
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

        // Kept with a flow, or on the Macros filter too (Tudo always has it).
        private void DoShowInMacros()
        {
            var e = Current;
            if (e == null || e.IsFlow) return;
            if (!AutomationCatalog.SetVisibleInMacros(e.Path, true)) { Tell("Não consegui mudar onde ele aparece: " + AutomationCatalog.LastError); return; }
            Reload(e.Path);
            Say(e.Name + " aparece agora também no filtro Macros.", true);
        }

        private void DoKeep(LibraryEntry flow)
        {
            var e = Current;
            if (e == null || e.IsFlow) return;
            if (!AutomationCatalog.MarkCreatedForFlow(e.Path, flow.Path)) { Tell("Não consegui mudar onde ele aparece: " + AutomationCatalog.LastError); return; }
            Reload(e.Path);
            Say(e.Name + " fica guardado no fluxo " + flow.Name + ". Ele sai do filtro Macros e continua em Tudo.", true);
        }

        private void OpenFolder(bool flows)
        {
            Say(null, false);
            if (!flows) { MacroLibrary.OpenFolder(); return; }
            try { FlowLibrary.Ensure(); System.Diagnostics.Process.Start("explorer.exe", "\"" + FlowLibrary.Dir + "\""); }
            catch (Exception ex) { Tell("Não consegui abrir a pasta. " + ex.Message); }
        }

        // The folder with this file chosen in it.
        private void ShowFile(string path)
        {
            try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\""); }
            catch (Exception ex) { Tell("Não consegui abrir a pasta. " + ex.Message); }
        }

        private void DoImport()
        {
            string file = AskImportFile(Host.Window);
            if (file != null) ImportFile(file);
        }

        // For the tests: answers the file dialog (null: cancelled) instead of showing it.
        internal static Func<string> ImportPathForTests = null;

        // Shared with the Controle. Null: cancelled.
        internal static string AskImportFile(IWin32Window owner)
        {
            if (ImportPathForTests != null) return ImportPathForTests();
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Importar um macro ou fluxo";
                dlg.Filter = "MacroTouch (*.json;*.mtfluxo)|*.json;*.mtfluxo|Todos os arquivos (*.*)|*.*";
                return dlg.ShowDialog(owner) == DialogResult.OK ? dlg.FileName : null;
            }
        }

        internal void ImportFile(string file)
        {
            string made, said;
            bool flow;
            if (!TryImport(file, out made, out flow, out said)) { Tell(said); return; }
            SetFilter(flow ? 1 : 0);
            Reload(made);
            // Changed on the way in, or with parts missing: said as a warning.
            bool whole = said.Length == 0 || (flow && said.IndexOf(ImportMissing, StringComparison.Ordinal) < 0);
            Say(said.Length > 0 ? said : Path.GetFileNameWithoutExtension(made) + " entrou na Biblioteca.", whole);
        }

        private const string ImportMissing = "Partes a completar: ";

        // The file into the library, checked. True: `made` is what it became
        // (a macro, or a flow with its macros); `said`: what there is to tell.
        internal static bool TryImport(string file, out string made, out bool flow, out string said)
        {
            made = null;
            said = "";
            flow = string.Equals(Path.GetExtension(file), FlowLibrary.BundleExtension, StringComparison.OrdinalIgnoreCase);
            try
            {
                if (flow)
                {
                    if (new FileInfo(file).Length > 96L * 1024 * 1024) throw new InvalidDataException("O arquivo é grande demais.");
                    var result = FlowLibrary.ImportBundle(File.ReadAllText(file, System.Text.Encoding.UTF8));
                    made = result.FlowPath;
                    said = ImportedText(result.MacrosAdded, result.MacrosSame) + " Teste no jogo antes de deixar sozinho." +
                        (result.Missing.Count == 0 ? "" : " " + ImportMissing + string.Join("; ", result.Missing.ToArray()));
                    return true;
                }
                // Shared JSON is untrusted input. The import loader
                // validates its steps and drops AppExe, so merely viewing
                // its icon never opens a sender-controlled filesystem path.
                var m = Macro.LoadImported(file);
                if (m == null) throw new Exception("Não é um macro do MacroTouch.");
                made = MacroLibrary.SaveImported(m, string.IsNullOrEmpty(m.Name) ? Path.GetFileNameWithoutExtension(file) : m.Name);
                // What the import changed is said, as when a slot loads it.
                if (m.HadUnsafeInput)
                    said = "Importado com ajustes: " + (string.IsNullOrEmpty(m.ValidationWarning) ? "alguns passos foram corrigidos" : m.ValidationWarning) + ".";
                return true;
            }
            catch (Exception ex) { said = "Não consegui importar: " + ex.Message; return false; }
        }

        // 3.5.15 (D3): "Fluxo importado com 1 macro novo e 2 reutilizados."
        internal static string ImportedText(int added, int same)
        {
            return "Fluxo importado com " + (added == 1 ? "1 macro novo" : added + " macros novos") + " e " + (same == 1 ? "1 reutilizado" : same + " reutilizados") + ".";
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
                    dlg.Title = "Exportar " + name;
                    dlg.Filter = "Arquivo do MacroTouch (*.json)|*.json";
                    dlg.FileName = name + MacroLibrary.Extension;
                    target = dlg.ShowDialog(owner) == DialogResult.OK ? dlg.FileName : null;
                }
            if (target == null) return null;
            try
            {
                if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Escolha uma pasta ou um nome diferente do arquivo original.");
                var m = Macro.Load(path);
                if (m == null) throw new InvalidDataException("O arquivo não pôde ser lido.");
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
            Tell(error ?? ("Proteção tirada. Este " + (e.IsAutoClick ? "autoclique" : "macro") +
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
                    Title = "Tirar a proteção da janela?",
                    ObjectName = Path.GetFileNameWithoutExtension(path),
                    ObjectIcon = autoClick ? Icons.Cursor : Icons.List,
                    Message = "Este " + kind + " deixará de exigir o programa \"" + app +
                              "\". Se outra janela estiver ativa, ele poderá clicar no programa errado. " +
                              (autoClick ? "" : "Ele também deixará de acompanhar movimentos e redimensionamentos da janela. ") +
                              flows +
                              "Só tire essa proteção se for **realmente necessário**.",
                    Buttons = new[] { "Cancelar", "Tirar a proteção" },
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
            catch (Exception ex) { return "Não consegui tirar a proteção da janela: " + ex.Message; }
        }
    }

    // --- Ajuda ------------------------------------------------------------------

    // One page with the things worth knowing. The keys shown are the ones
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
                var head = new TextLabel { Font = Fonts.Caption };
                var body = new TextLabel { Font = Fonts.Body, Secondary = true, Wrap = true, TextAlign = ContentAlignment.TopLeft };
                card.Controls.Add(head);
                card.Controls.Add(body);
                _cards.Add(card);
                _heads.Add(head);
                _bodies.Add(body);
            }
            Content.Controls.Add(_bringCard);
            _bringHead = new TextLabel { Text = "Veio de outra versão?", Font = Fonts.Caption };
            _bringBody = new TextLabel
            {
                Text = "Os macros e as configurações de uma versão antiga do MacroTouch podem ser copiados para esta. " +
                       "Nada é movido nem apagado: a versão antiga continua como está.",
                Font = Fonts.Body, Secondary = true, Wrap = true, TextAlign = ContentAlignment.TopLeft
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
            Header.Subtitle = "Suas teclas: gravar " + rec + " · rodar " + play + " · rodar o lado 2 " + play2;
            Header.Invalidate();
            var topics = Topics(rec, play, play2);
            for (int i = 0; i < topics.GetLength(0); i++)
            {
                _heads[i].Text = topics[i, 0];
                _bodies[i].Text = topics[i, 1];
            }
            Relayout();
        }

        private const int HeadRoom = 38;   // a card's title, over its words

        internal static string[,] Topics(string rec, string play, string play2)
        {
            return new[,]
            {
                { "Macro",
                  "Um macro repete o que você jogou. Aperte " + rec + ", jogue como sempre e aperte " + rec + " de novo: ele já fica na Biblioteca.\n" +
                  play + " roda; aperte de novo para parar. " + rec + " também para tudo." },
                { "Autoclique",
                  "Não grava nada: repete um clique onde o mouse estiver, no intervalo que você escolher, até você parar.\n" +
                  "Escolher uma janela é opcional. Com uma escolhida, ele só clica nela e pausa se ela sair da frente." },
                { "Emulador ou tela do PC",
                  "No emulador, o macro toca dentro do BlueStacks: a janela pode ficar coberta e o mouse fica livre.\n" +
                  "Na tela do PC, ele usa o mouse de verdade. Se o jogo sair da frente, ele pausa; se o jogo fechar, ele para." },
                { "Onde ficam os macros",
                  "Tudo o que você grava vai sozinho para a Biblioteca. Tirar do Controle não apaga nada.\n" +
                  "O que vai para a Lixeira pode ser restaurado. Gravar de novo guarda a versão de antes lá; Duplicar faz outro arquivo." },
                { "Dois ao mesmo tempo",
                  "Rodar outro junto, no Controle, abre um segundo lado. Só um dos dois pode usar o mouse: o outro precisa ser do emulador.\n" +
                  play + " roda o lado 1 e " + play2 + " roda o lado 2." },
                { "Fluxo",
                  "Um fluxo joga e também olha a tela. Você mostra uma tela do jogo, como um aviso ou a derrota, e diz o que fazer quando ela aparecer.\n" +
                  "Comece em Fluxos: escolha o macro que roda primeiro e depois a tela que ele deve reconhecer." },
                { "Reação: quando, faz e depois",
                  "Quando esta tela aparecer, a reação clica, roda um macro ou não faz nada. Depois, o fluxo continua na etapa, avança para outra, volta ou termina.\n" +
                  "As de Em qualquer etapa valem o tempo todo, como um aviso que pode surgir a qualquer hora." },
                { "Experimente antes de deixar sozinho",
                  "A Prévia percorre o caminho sem clicar em nada: você diz o que apareceu e vê para onde o fluxo vai.\n" +
                  "Testar olha a tela de verdade. Em \"Eu jogo, ele observa\", nada é clicado; em \"Ele joga e pergunta\", ele espera o seu sim na primeira vez de cada reação." },
                { "Câmera como na gravação",
                  "Com o macro parado, o olho na pílula mostra a foto do jogo por cima da tela, para você deixar a câmera e o zoom iguais.\n" +
                  "Com Preparar antes de rodar ligado, isso acontece sozinho a cada vez que você aperta Rodar." },
                { "Se o jogo travar",
                  "Vem desligado. Em Se travar, escolha como perceber: a tela parou ou os pontos sumiram.\n" +
                  "Ele para e conta o que viu, ou antes tenta uma tecla que você escolhe. Não ligue em jogo que fica parado de propósito." }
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
                int h = 0;
                int count = Math.Min(cols, _cards.Count - first);
                for (int col = 0; col < count; col++)
                {
                    int i = first + col;
                    h = Math.Max(h, P(HeadRoom) + Draw.MeasureWrappedHeight(_bodies[i].Text, _bodies[i].Font, colW - P(32)) + P(16));
                }
                for (int col = 0; col < count; col++)
                {
                    int i = first + col;
                    _cards[i].Bounds = new Rectangle(PadX + col * (colW + gap), y, colW, h);
                    _heads[i].Bounds = new Rectangle(P(16), P(13), colW - P(32), P(20));
                    _bodies[i].Bounds = new Rectangle(P(16), P(HeadRoom), colW - P(32), h - P(HeadRoom) - P(12));
                }
                y += h + gap;
            }
            // The whole width: the text on the left, the button on the right.
            int buttonW = Math.Max(P(150), _bring.WidthForIconAndCaption);
            int textW = w - P(32) - buttonW - P(16);
            int bodyH = Draw.MeasureWrappedHeight(_bringBody.Text, _bringBody.Font, textW);
            int cardH = P(HeadRoom) + bodyH + P(16);
            _bringCard.Bounds = new Rectangle(PadX, y, w, cardH);
            _bringHead.Bounds = new Rectangle(P(16), P(13), textW, P(20));
            _bringBody.Bounds = new Rectangle(P(16), P(HeadRoom), textW, bodyH + P(2));
            _bring.Bounds = new Rectangle(w - P(16) - buttonW, (cardH - P(34)) / 2, buttonW, P(34));
            y += cardH + gap;
            return y + P(4);
        }
    }
}
