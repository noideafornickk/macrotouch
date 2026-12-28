using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // Integration boundaries of the real page. These use the suite's own
    // isolated library and quiet windows, never a player's game or input.
    internal static partial class RegressionTests
    {
        private static void RegisterFlowTools3512Tests()
        {
            Run("3.5.12 ferramentas: mudança salva desfaz/refaz pela página sem escrever macros ou gravações", TestFlowToolsHistory3512);
            Run("3.5.12 ferramentas: falha de persistência conserva arquivo, UI e histórico para tentar novamente", TestFlowToolsFailedPersist3512);
            Run("3.5.12 ferramentas: evidência externa e troca de fluxo reiniciam histórico sem sobrescrever", TestFlowToolsExternal3512);
            Run("3.5.12 ferramentas: continuar rascunho cancela restaurar e prévia sem perder edição", TestFlowToolsDraft3512);
            Run("3.5.12 ferramentas: atalhos operam só no mapa, não roubam edição de texto", TestFlowToolsShortcuts3512);
            Run("3.5.12 ferramentas: prévia sem jogo usa documento separado sem rodar nem salvar", TestFlowToolsPreview3512);
            Run("3.5.12 ferramentas: prévia e ícones cabem a 100 125 150 e 460 600 740 988", TestFlowToolsLayout3512);
        }

        private sealed class FlowExternalFiles3512
        {
            private readonly Dictionary<string, string> _bytes = new Dictionary<string, string>();
            private readonly Dictionary<string, DateTime> _writes = new Dictionary<string, DateTime>();
            internal FlowExternalFiles3512()
            {
                foreach (string dir in new[] { MacroLibrary.Dir, RoundRecordings.Dir })
                    if (Directory.Exists(dir))
                        foreach (string file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                        { _bytes[file] = Convert.ToBase64String(File.ReadAllBytes(file)); _writes[file] = File.GetLastWriteTimeUtc(file); }
            }
            internal void Unchanged(string when)
            {
                var after = new FlowExternalFiles3512();
                Equal(_bytes.Count, after._bytes.Count, when + ": mudou quantidade de arquivos externos");
                foreach (string file in _bytes.Keys)
                {
                    Assert(after._bytes.ContainsKey(file), when + ": removeu " + file);
                    Equal(_bytes[file], after._bytes[file], when + ": mudou conteúdo de " + file);
                    Equal(_writes[file], after._writes[file], when + ": reescreveu " + file);
                }
            }
        }

        private static FlowEditHistory FlowHistory3512(FlowsPage page)
        { return PageField<FlowEditHistory>(page, "_editHistory"); }

        // A host with no game. Reaching any execution/capture boundary is a
        // failure even if the page catches the exception and reports it.
        private sealed class OfflineFlowHost3512 : IPageHost
        {
            internal readonly Settings S = new Settings();
            internal readonly Form W = new QuietForm();
            internal int RuntimeRequests, GameViewRequests;
            private Exception NoRuntime() { RuntimeRequests++; return new Exception("A prévia pediu uma execução ou captura real."); }
            public Settings Settings { get { return S; } }
            public Theme Theme { get { return Theme.Resolve(S); } }
            public Form Window { get { return W; } }
            public bool TwoSlots { get { return false; } }
            public bool SaveSettings(out string why) { why = null; return true; }
            public void ApplyTheme() { }
            public void ApplyWindow() { }
            public void ApplyRail() { }
            public bool CanRegister(Hotkey key) { return true; }
            public int Ask(string title, string message, string[] buttons, ButtonRole[] roles) { throw new Exception("Prévia offline fez pergunta inesperada."); }
            public int Ask(ChoiceSpec spec) { throw new Exception("Prévia offline fez pergunta inesperada."); }
            public void GoTo(string page) { }
            public string SlotPath(int index) { return ""; }
            public string SlotFlowPath(int index) { return ""; }
            public void UseFromLibrary(string path) { throw NoRuntime(); }
            public void LibraryMoved(string from, string to, Macro saved = null) { }
            public void MakeNew(string what) { throw NoRuntime(); }
            public void ChangePace(string path) { throw NoRuntime(); }
            public bool EditLibraryMacro(string path, out string why) { throw NoRuntime(); }
            public void PreviewFlow(string flowPath) { }
            public void BringFromOtherVersion() { throw NoRuntime(); }
            public CaptureResult CaptureOver(string macroFile, CaptureRequest request, out string why) { throw NoRuntime(); }
            public IGameView GameViewOf(string macroFile, out string why) { GameViewRequests++; why = "Jogo não está aberto"; return null; }
            public bool UseFlow(string path, out string why) { throw NoRuntime(); }
            public bool Rehearse(string path, out string why, bool? how = null) { throw NoRuntime(); }
            public bool RecordRound(string path, out string why, string target = null, string expectedAfter = null) { throw NoRuntime(); }
            public void OpenRecording(string path, string reactionId, string nodeId, int image, string expectedAfter) { throw NoRuntime(); }
            public bool RecordForFlow(FlowRecordTarget target, out string why) { throw NoRuntime(); }
            public bool EditMacroFile(string macroFile, string flowPath, string nodeId, string reactionId, out string why) { throw NoRuntime(); }
            public ReactionPick PickInRecording(string path, Reaction working, IWin32Window owner, out string why) { throw NoRuntime(); }
            public void FlowMoved(string from, string to) { }
            public bool RunFlow(string path, out string why) { throw NoRuntime(); }
            public FlowRunResult FlowResultFor(string path) { return null; }
            public void DismissFlowResult(string path) { }
            public int SlotOfFlow(string path) { return -1; }
            public string PlayKeyText(int index) { return ""; }
            public void PrepareFlow(string path) { S.PreparedFlow = string.IsNullOrEmpty(path) ? "" : Path.GetFileName(path); }
            public string FlowPlayKeyText { get { return ""; } }
            public bool FlowIsRunning(string path) { return false; }
            public FlowDiagnosticSnapshot FlowDiagnosticFor(string path) { return null; }
            public void StopFlow() { throw NoRuntime(); }
            public string FlowWindowText(string path) { return "Jogo não está aberto"; }
            public void OpenFlowItem(string path, string nodeId, string reactionId) { }
            public bool FlowsWide { get { return S.FlowsWide; } }
            public void SetFlowsWide(bool wide) { S.FlowsWide = wide; }
            public void KeysOverlayChanged() { }
            public void ShowKeyboardSettings() { }
            public StripSample StripSample() { return null; }
        }

        private static void FlowChangeWait3512(FlowsPage page, int milliseconds)
        {
            Assert((bool)CallHidden(page, "Change", (Action<Flow>)delegate(Flow f) { f.MainArriveMs = milliseconds; }), "a mudança do ensaio não foi salva");
            CallHidden(page, "Refresh", PageField<string>(page, "_selectReaction"));
            PumpFor(20);
        }

        private static void TestFlowToolsHistory3512()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                // A real recorded round plus both shared macro files exist.
                var still = Backdrop(480, 270, 95);
                var rec = StillRound(3, delegate(int t) { return CopyOf(still); }, DateTime.Now.AddMinutes(-3));
                var withRecording = Flow.Load(path); withRecording.Recording = rec.Id; FlowLibrary.SaveOver(withRecording, path);
                page.Reload(path); PumpFor(20);
                string original = FlowEditHistory.Signature(Flow.Load(path));
                var external = new FlowExternalFiles3512();
                FlowChangeWait3512(page, 1700);
                string edited = FlowEditHistory.Signature(Flow.Load(path));
                Assert(edited != original && FlowHistory3512(page).CanUndo, "mudança não entrou no histórico");
                var undo = PageField<IconButton>(page, "_undoFlow"); var redo = PageField<IconButton>(page, "_redoFlow");
                Assert(undo.Visible && undo.Enabled && !redo.Enabled, "estado inicial dos botões não segue histórico");
                ClickControl(undo); PumpFor(20);
                Equal(original, FlowEditHistory.Signature(Flow.Load(path)), "Desfazer não restaurou documento salvo");
                Equal(original, FlowEditHistory.Signature(PageField<Flow>(page, "_flow")), "Desfazer não atualizou UI");
                Assert(!undo.Enabled && redo.Enabled, "Desfazer não atualizou botões");
                ClickControl(redo); PumpFor(20);
                Equal(edited, FlowEditHistory.Signature(Flow.Load(path)), "Refazer não restaurou edição");
                Equal(edited, FlowEditHistory.Signature(PageField<Flow>(page, "_flow")), "Refazer não atualizou UI");
                Assert(undo.Enabled && !redo.Enabled, "Refazer não atualizou botões");
                external.Unchanged("editar/desfazer/refazer na página");
                Assert(!((bool)Slot(form, 0).GetType().GetField("Running").GetValue(Slot(form, 0))), "restaurar edição iniciou execução");
            });
        }

        private static void TestFlowToolsFailedPersist3512()
        {
            var previous = FlowsPage.PersistHistoryForTests;
            try
            {
                WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
                {
                    FlowChangeWait3512(page, 1900);
                    int undoCount = FlowHistory3512(page).UndoCount; long retained = FlowHistory3512(page).RetainedBytes;
                    string ui = FlowEditHistory.Signature(PageField<Flow>(page, "_flow"));
                    var files = new WorkspaceFiles3510(); var external = new FlowExternalFiles3512();
                    int attempts = 0;
                    FlowsPage.PersistHistoryForTests = delegate(Flow candidate) { attempts++; candidate.Reactions.Clear(); return false; };
                    ClickControl(PageField<IconButton>(page, "_undoFlow")); PumpFor(20);
                    Equal(1, attempts, "a falha não chegou à fronteira de persistência");
                    files.Unchanged("persistência recusada"); external.Unchanged("persistência recusada");
                    Equal(ui, FlowEditHistory.Signature(PageField<Flow>(page, "_flow")), "falha alterou documento da UI");
                    Equal(undoCount, FlowHistory3512(page).UndoCount, "falha consumiu desfazer");
                    Equal(retained, FlowHistory3512(page).RetainedBytes, "falha alterou orçamento");
                    Assert(PageField<IconButton>(page, "_undoFlow").Enabled && !PageField<IconButton>(page, "_redoFlow").Enabled, "falha deixou botões errados");
                    StringContains(page.MessageText, "histórico foi mantido", "falha não informou conservação");
                    FlowsPage.PersistHistoryForTests = delegate { throw new IOException("ensaio de disco indisponível"); };
                    ClickControl(PageField<IconButton>(page, "_undoFlow")); PumpFor(20);
                    files.Unchanged("persistência lançou");
                    Equal(undoCount, FlowHistory3512(page).UndoCount, "exceção consumiu desfazer");
                    FlowsPage.PersistHistoryForTests = null;
                    ClickControl(PageField<IconButton>(page, "_undoFlow")); PumpFor(20);
                    Assert(FlowHistory3512(page).CanRedo, "retry não permitiu refazer");
                    var undoneFiles = new WorkspaceFiles3510(); string undone = FlowEditHistory.Signature(PageField<Flow>(page, "_flow"));
                    FlowsPage.PersistHistoryForTests = delegate { return false; };
                    ClickControl(PageField<IconButton>(page, "_redoFlow")); PumpFor(20);
                    undoneFiles.Unchanged("refazer com falha");
                    Equal(undone, FlowEditHistory.Signature(PageField<Flow>(page, "_flow")), "refazer com falha mudou UI");
                    Assert(FlowHistory3512(page).CanRedo && PageField<IconButton>(page, "_redoFlow").Enabled, "refazer com falha consumiu retry");
                    external.Unchanged("falhas e retry");
                });
            }
            finally { FlowsPage.PersistHistoryForTests = previous; }
        }

        private static void TestFlowToolsExternal3512()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                FlowChangeWait3512(page, 1300);
                var changed = Flow.Load(path); changed.Reactions[0].MarkChecked(true, "Conferido noutro editor");
                FlowLibrary.SaveOver(changed, path);
                var files = new WorkspaceFiles3510();
                ClickControl(PageField<IconButton>(page, "_undoFlow")); PumpFor(20);
                files.Unchanged("evidência externa recusada");
                Equal("Conferido noutro editor", Flow.Load(path).Reactions[0].CheckedNote, "Desfazer apagou evidência externa");
                Assert(!FlowHistory3512(page).CanUndo && !FlowHistory3512(page).CanRedo, "mudança externa não reiniciou histórico");
                Assert(!PageField<IconButton>(page, "_undoFlow").Enabled && !PageField<IconButton>(page, "_redoFlow").Enabled, "mudança externa deixou botões ativos");
                StringContains(page.MessageText, "mudou", "recusa externa não explicou motivo");

                FlowChangeWait3512(page, 2300);
                Assert(FlowHistory3512(page).CanUndo, "edição posterior à divergência não entrou no histórico");
                var second = Flow.Load(path); string secondPath = FlowLibrary.Save(second, "Segundo fluxo do ensaio");
                page.Reload(secondPath); PumpFor(20);
                Assert(!FlowHistory3512(page).CanUndo && !FlowHistory3512(page).CanRedo, "outro fluxo herdou histórico");
                page.Reload(path); PumpFor(20);
                Assert(!FlowHistory3512(page).CanUndo && !FlowHistory3512(page).CanRedo, "voltar ao primeiro ressuscitou histórico da seleção anterior");
                var settled = new WorkspaceFiles3510();
                CallHidden(page, "RestoreFlowEdit", false);
                settled.Unchanged("restaurar sem histórico após troca");
            });
        }

        private static void TestFlowToolsDraft3512()
        {
            var previous = FlowsPage.PreviewFlowForTests;
            try
            {
                WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
                {
                    FlowChangeWait3512(page, 1400);
                    var editor = InspectorEditor3511(page); DraftName3511(editor, "Continuo no rascunho");
                    string original = FlowEditHistory.Signature(Flow.Load(path));
                    int undo = FlowHistory3512(page).UndoCount; int previews = 0;
                    FlowsPage.PreviewFlowForTests = delegate { previews++; };
                    var files = new WorkspaceFiles3510();
                    Answering("Continuar editando", delegate { ClickControl(PageField<IconButton>(page, "_undoFlow")); });
                    Answering("Continuar editando", delegate { ClickControl(PageField<IconButton>(page, "_preview")); });
                    files.Unchanged("cancelar restauração e prévia por rascunho");
                    Equal(original, FlowEditHistory.Signature(Flow.Load(path)), "rascunho recusado mudou arquivo");
                    Equal(undo, FlowHistory3512(page).UndoCount, "rascunho recusado consumiu histórico");
                    Equal(0, previews, "prévia abriu apesar de continuar editando");
                    Assert(ReferenceEquals(editor, OptionsNow36(page)) && editor.HasChanges, "cancelar ação perdeu editor/rascunho");
                    Equal("Continuo no rascunho", editor.Working.Name, "cancelar ação perdeu texto do rascunho");
                    ClickControl(editor.CancelButton);
                    ClickControl(PageField<IconButton>(page, "_preview"));
                    Equal(1, previews, "prévia não abriu depois de resolver rascunho");
                });
            }
            finally { FlowsPage.PreviewFlowForTests = previous; }
        }

        private static bool FlowCommand3512(FlowsPage page, Keys key)
        { return (bool)CallHidden(page, "ProcessCmdKey", Message.Create(page.Handle, 0x100, IntPtr.Zero, IntPtr.Zero), key); }

        private static void TestFlowToolsShortcuts3512()
        {
            WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
            {
                FlowChangeWait3512(page, 2500);
                var editor = InspectorEditor3511(page); DraftName3511(editor, "Texto em edição");
                var field = editor.NameField; field.SelectAllAndFocus(); PumpFor(20);
                Assert(field.Focused && !page.MapControl.ContainsFocus, "a prova não colocou o foco no texto");
                var files = new WorkspaceFiles3510(); int undo = FlowHistory3512(page).UndoCount;
                Assert(!FlowCommand3512(page, Keys.Control | Keys.Z), "Ctrl+Z de texto foi consumido pelo histórico do mapa");
                Assert(!FlowCommand3512(page, Keys.Control | Keys.Y), "Ctrl+Y de texto foi consumido pelo histórico do mapa");
                files.Unchanged("atalhos com campo de texto em foco");
                Equal(undo, FlowHistory3512(page).UndoCount, "atalhos de texto consumiram histórico");
                ClickControl(editor.CancelButton);
                page.MapControl.Focus(); PumpFor(20);
                Assert(page.MapControl.ContainsFocus, "a prova não colocou foco no mapa");
                Assert(FlowCommand3512(page, Keys.Control | Keys.Z), "Ctrl+Z no mapa não tratado");
                Equal(flow.MainArriveMs, Flow.Load(path).MainArriveMs, "Ctrl+Z no mapa não desfez");
                page.MapControl.Focus();
                Assert(FlowCommand3512(page, Keys.Control | Keys.Y), "Ctrl+Y no mapa não tratado");
                Equal(2500, Flow.Load(path).MainArriveMs, "Ctrl+Y não refez");
                page.MapControl.Focus(); FlowCommand3512(page, Keys.Control | Keys.Z); page.MapControl.Focus();
                Assert(FlowCommand3512(page, Keys.Control | Keys.Shift | Keys.Z), "Ctrl+Shift+Z no mapa não tratado");
                Equal(2500, Flow.Load(path).MainArriveMs, "Ctrl+Shift+Z não refez");
            });
        }

        private static void TestFlowToolsPreview3512()
        {
            var previous = FlowsPage.PreviewFlowForTests;
            try
            {
                WithWorkspace3510(delegate(MainForm ignored, FlowsPage ignoredPage, Flow flow, string path)
                {
                    var host = new OfflineFlowHost3512();
                    try
                    {
                        using (var page = new FlowsPage(host))
                        {
                            host.W.Controls.Add(page); page.Size = new Size(740, 570); page.EnterPage(); page.Reload(path);
                            string why; Assert(host.GameViewOf(flow.Main, out why) == null, "a prova não deixou o jogo ausente");
                            var files = new WorkspaceFiles3510(); var external = new FlowExternalFiles3512();
                            string expected = FlowEditHistory.Signature(Flow.Load(path));
                            string chosen = PageField<string>(page, "_selectReaction"); int calls = 0;
                            FlowsPage.PreviewFlowForTests = delegate(Flow captured)
                            {
                                calls++;
                                Equal(expected, FlowEditHistory.Signature(captured), "prévia não leu a configuração atual");
                                Assert(!ReferenceEquals(captured, PageField<Flow>(page, "_flow")), "prévia recebeu objeto vivo da página");
                                captured.Reactions.Clear(); captured.Main = "Alteração só da prévia.json";
                            };
                            CallHidden(page, "DoPreviewFlow");
                            Equal(1, calls, "prévia precisou do jogo para abrir");
                            Equal(0, host.RuntimeRequests, "prévia pediu execução/captura pelo host");
                            Equal(1, host.GameViewRequests, "prévia tentou obter uma janela do jogo (além da sonda do teste)");
                            Equal(expected, FlowEditHistory.Signature(PageField<Flow>(page, "_flow")), "prévia alterou fluxo em memória");
                            Equal(chosen, PageField<string>(page, "_selectReaction"), "prévia mudou seleção");
                            Assert(!FlowHistory3512(page).CanUndo, "apenas abrir prévia criou edição");
                            files.Unchanged("prévia com jogo ausente"); external.Unchanged("prévia com jogo ausente");
                        }
                    }
                    finally { host.W.Dispose(); }
                });
            }
            finally { FlowsPage.PreviewFlowForTests = previous; }
        }

        private static void FlowToolsContained3512(Control parent, string when)
        {
            var visible = new List<Control>();
            foreach (Control c in parent.Controls)
            {
                if (!OwnVisibleState(c)) continue;
                Assert(c.Width > 0 && c.Height > 0 && parent.ClientRectangle.Contains(c.Bounds), when + ": controle fora do cabeçalho: " + c.GetType().Name + " " + c.Bounds);
                foreach (Control old in visible)
                    Assert(!old.Bounds.IntersectsWith(c.Bounds), when + ": controles sobrepostos: " + old.GetType().Name + " " + old.Bounds + " / " + c.GetType().Name + " " + c.Bounds);
                visible.Add(c);
            }
            CheckLayout(parent, when);
        }

        private static void TestFlowToolsLayout3512()
        {
            foreach (float scale in new[] { 1f, 1.25f, 1.5f })
                AtDpi(96.0 * scale, delegate
                {
                    float oldTextScale = Draw.TextScale;
                    try
                    {
                        WithWorkspace3510(delegate(MainForm form, FlowsPage page, Flow flow, string path)
                        {
                            Draw.TextScale = scale;
                            ((IPageHost)form).Settings.PlayKey = new Hotkey(Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_ALT, Keys.PrintScreen);
                            var files = new WorkspaceFiles3510();
                            foreach (int width in new[] { 460, 600, 740, 988 })
                            {
                                page.Size = new Size(page.LogicalToDeviceUnits(width), page.LogicalToDeviceUnits(570));
                                CallHidden(page, "ShowParts"); page.Relayout(); PumpFor(20);
                                string when = "ferramentas " + width + "/" + scale;
                                // 3.6: the header row is the page's; the history is at the map's foot.
                                FlowToolsContained3512(page.Content, when + " cabeçalho"); FlowToolsContained3512(PageField<Card>(page, "_pane"), when + " painel");
                                FlowToolsContained3512(PageField<ToolGroup>(page, "_tools"), when + " pé do mapa");
                                foreach (string name in new[] { "_preview", "_undoFlow", "_redoFlow" })
                                {
                                    var button = PageField<IconButton>(page, name);
                                    Assert(button.Visible && !string.IsNullOrEmpty(button.AccessibleName), when + ": ferramenta escondida ou sem nome: " + name);
                                }
                                // The diagnosis closes the flow's settings (and is in its ⋯).
                                var diagnose = FlowRunControl3511<MoreRow>(page, "_diagnoseFlow");
                                Assert(diagnose.Visible && !string.IsNullOrEmpty(diagnose.AccessibleName), when + ": ferramenta escondida ou sem nome: _diagnoseFlow");
                                FlowToolsContained3512(PageField<Card>(page, "_pane"), when + " painel com os Ajustes");
                                ShowPaneTab3515(page, 1);
                                Assert(page.MapControl.Visible && page.MapControl.Height >= page.LogicalToDeviceUnits(120), when + ": ferramentas tiraram o mapa");
                                string output = Environment.GetEnvironmentVariable("MT_FOTOS3512_TOOLS");
                                if (!string.IsNullOrEmpty(output))
                                {
                                    Directory.CreateDirectory(output);
                                    using (var image = new Bitmap(page.Width, page.Height))
                                    { page.DrawToBitmap(image, page.ClientRectangle); image.Save(Path.Combine(output, "ferramentas-" + width + "-" + (int)(scale * 100) + ".png"), System.Drawing.Imaging.ImageFormat.Png); }
                                }
                            }
                            CallHidden(page, "OpenFlowMenu"); PumpFor(20);
                            string menu = MenuText3515(page.MenuShown);
                            page.MenuShown.Close();
                            Assert(menu.Contains("diagnose=Diagnóstico") && !menu.Contains("diagnose=Diagnóstico(off)"), "o ⋯ do fluxo perdeu o diagnóstico: " + menu);
                            files.Unchanged("layout das ferramentas");
                        });
                    }
                    finally { Draw.TextScale = oldTextScale; }
                });
        }
    }
}
