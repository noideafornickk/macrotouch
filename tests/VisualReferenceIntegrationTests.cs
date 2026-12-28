using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterVisualReferenceIntegrationTests()
        {
            Run("enquadramento integrado: elegibilidade de captura e rótulo limitado sem cortar surrogate", TestReferenceIntegrationEligibility);
            Run("enquadramento integrado: início, nó e reação editam só a ocorrência e desfazem/refazem sem mudar macro compartilhado", TestReferenceIntegrationOccurrence);
            Run("enquadramento integrado: cancelar não escreve nem altera histórico ou foto original", TestReferenceIntegrationCancel);
            Run("enquadramento integrado: alteração externa durante o editor é preservada e salva é recusado", TestReferenceIntegrationConflict);
            Run("enquadramento integrado: execução iniciada durante edição impede salvar; execução ativa não abre editor", TestReferenceIntegrationRunning);
            Run("enquadramento integrado: referência permanece acessível para remover após perder vínculo ou macro", TestReferenceIntegrationOrphan);
        }

        private static void TestReferenceIntegrationEligibility()
        {
            var bound = ReferenceMacroFixture();
            Assert(MainForm.SupportsVisualReference(bound), "macro PC vinculado à área cliente recusado");
            Assert(!MainForm.SupportsVisualReference(null), "alvo ausente liberou captura");
            var other = bound.Clone(); other.AppProcess = "";
            Assert(!MainForm.SupportsVisualReference(other), "macro sem vínculo liberou captura");
            other = bound.Clone(); other.Target = "emulator";
            Assert(!MainForm.SupportsVisualReference(other), "emulador liberou captura de PC");
            other = bound.Clone(); other.Kind = "autoclick";
            Assert(!MainForm.SupportsVisualReference(other), "autoclique liberou enquadramento de macro");
            foreach (string mode in new[] { "screen", "window", "unknown", null })
            {
                other = bound.Clone(); other.CoordinateMode = mode;
                Assert(!MainForm.SupportsVisualReference(other), "coordenadas não cliente liberaram captura: " + mode);
            }
            Equal("Referência", MainForm.ReferenceLabel(null), "rótulo padrão");
            Equal("Spawn", MainForm.ReferenceLabel("Spawn"), "rótulo comum alterado");
            Equal(new string('a', 80), MainForm.ReferenceLabel(new string('a', 120)), "limite de rótulo não aplicado");
            string boundaryPair = new string('a', 78) + "\uD83D\uDE80";
            Equal(boundaryPair, MainForm.ReferenceLabel(boundaryPair + "extra"), "surrogate completo na fronteira foi perdido");
            string cutPair = new string('a', 79) + "\uD83D\uDE80extra";
            Equal(new string('a', 79), MainForm.ReferenceLabel(cutPair), "rótulo deixou surrogate alto órfão no corte");
        }

        private static void SelectReferenceOccurrence(FlowsPage page, int occurrence)
        {
            if (occurrence == 0) CallHidden(page, "ChooseMain");
            else if (occurrence == 1) CallHidden(page, "ChooseNode", "next");
            else CallHidden(page, "ChooseReaction", "reaction");
        }
        private static VisualReference OccurrenceReference(Flow flow, int occurrence)
        { return occurrence == 0 ? flow.MainReference : occurrence == 1 ? flow.FindNode("next").VisualReference : flow.FindReaction("reaction").VisualReference; }
        private static void SetOccurrenceReference(Flow flow, int occurrence, VisualReference reference)
        {
            if (occurrence == 0) flow.MainReference = reference;
            else if (occurrence == 1) flow.FindNode("next").VisualReference = reference;
            else flow.FindReaction("reaction").VisualReference = reference;
        }

        private static void TestReferenceIntegrationOccurrence()
        {
            foreach (int occurrence in new[] { 0, 1, 2 })
                WithReferenceIntegration(delegate(ReferenceIntegrationHost host, FlowsPage page, string path, string otherPath, string macroPath)
                {
                    var before = Flow.Load(path);
                    string macroBytes = File.ReadAllText(macroPath), otherBytes = File.ReadAllText(otherPath);
                    string beforeSignature = FlowEditHistory.Signature(before);
                    SelectReferenceOccurrence(page, occurrence);
                    host.Edited = ReferenceFixtureForTests(); host.Edited.Label = "Editado " + occurrence; host.Edited.Points[0].X = 23;
                    CallHidden(page, "EditFlowVisualReference");
                    Equal(1, host.Edits, "a ação não abriu o editor assistivo");
                    Equal(OccurrenceReference(before, occurrence).Label, host.Initial.Label, "editor recebeu a referência de outra ocorrência");
                    var expected = before.Clone(); SetOccurrenceReference(expected, occurrence, host.Edited.Clone());
                    string afterSignature = FlowEditHistory.Signature(Flow.Load(path));
                    Equal(FlowEditHistory.Signature(expected), afterSignature, "edição alterou mais do que a referência da ocorrência selecionada");
                    Equal(macroBytes, File.ReadAllText(macroPath), "edição escreveu no macro compartilhado");
                    Equal(otherBytes, File.ReadAllText(otherPath), "edição escreveu no outro fluxo");
                    Assert(FlowHistory3512(page).CanUndo, "referência não entrou no histórico da página");
                    host.Edited.Points[0].Name = "mudança posterior no retorno do host";
                    Equal("Unidade 1", OccurrenceReference(PageField<Flow>(page, "_flow"), occurrence).Points[0].Name, "página reteve objeto mutável do editor");
                    CallHidden(page, "RestoreFlowEdit", false);
                    Equal(beforeSignature, FlowEditHistory.Signature(Flow.Load(path)), "undo da página não restaurou a foto anterior");
                    Assert(FlowHistory3512(page).CanRedo, "undo da referência não ofereceu redo");
                    CallHidden(page, "RestoreFlowEdit", true);
                    Equal(afterSignature, FlowEditHistory.Signature(Flow.Load(path)), "redo da página não restaurou foto e pontos");
                    Equal(macroBytes, File.ReadAllText(macroPath), "histórico escreveu no macro compartilhado");
                    Equal(otherBytes, File.ReadAllText(otherPath), "histórico escreveu no outro fluxo");
                    Equal(0, host.Base.RuntimeRequests, "editar referência atravessou a fronteira de execução/captura");
                    Equal(0, host.Base.GameViewRequests, "editar referência pediu janela do jogo");
                });
        }

        private static void TestReferenceIntegrationCancel()
        {
            WithReferenceIntegration(delegate(ReferenceIntegrationHost host, FlowsPage page, string path, string otherPath, string macroPath)
            {
                string before = File.ReadAllText(path), macro = File.ReadAllText(macroPath), other = File.ReadAllText(otherPath);
                DateTime write = File.GetLastWriteTimeUtc(path);
                SelectReferenceOccurrence(page, 2); host.Accept = false;
                host.DuringEdit = delegate(Macro target, VisualReference initial, string context)
                { initial.Label = "rascunho cancelado"; initial.Points[0].X = 31; };
                CallHidden(page, "EditFlowVisualReference");
                Equal(1, host.Edits, "cancelamento não chegou ao editor");
                Equal(before, File.ReadAllText(path), "cancelar salvou rascunho");
                Equal(write, File.GetLastWriteTimeUtc(path), "cancelar reescreveu o mesmo documento");
                Equal(macro, File.ReadAllText(macroPath), "cancelar alterou macro");
                Equal(other, File.ReadAllText(otherPath), "cancelar alterou outro fluxo");
                Equal("Ação", PageField<Flow>(page, "_flow").FindReaction("reaction").VisualReference.Label, "rascunho cancelado vazou para a UI");
                Assert(!FlowHistory3512(page).CanUndo && !FlowHistory3512(page).CanRedo, "cancelar criou histórico");
                Equal(0, host.Base.RuntimeRequests, "cancelar pediu execução");
            });
        }

        private static void TestReferenceIntegrationConflict()
        {
            WithReferenceIntegration(delegate(ReferenceIntegrationHost host, FlowsPage page, string path, string otherPath, string macroPath)
            {
                SelectReferenceOccurrence(page, 1);
                string externalBytes = null;
                host.DuringEdit = delegate
                {
                    var external = Flow.Load(path); external.MaxMinutes += 7;
                    external.FindNode("next").VisualReference.Points[0].Name = "alterado por outro editor";
                    FlowLibrary.SaveOver(external, path); externalBytes = File.ReadAllText(path);
                };
                host.Edited = ReferenceFixtureForTests(); host.Edited.Label = "não pode sobrescrever";
                CallHidden(page, "EditFlowVisualReference");
                Equal(1, host.Edits, "conflito não chegou à fronteira entre abrir e salvar");
                Equal(externalBytes, File.ReadAllText(path), "salvamento ignorou alteração externa");
                StringContains(page.MessageText, "mudou", "recusa de conflito não explicou motivo");
                Assert(!FlowHistory3512(page).CanUndo, "edição recusada criou histórico");
                Equal(0, host.Base.RuntimeRequests, "conflito pediu execução");
            });
        }

        private static void TestReferenceIntegrationRunning()
        {
            WithReferenceIntegration(delegate(ReferenceIntegrationHost host, FlowsPage page, string path, string otherPath, string macroPath)
            {
                SelectReferenceOccurrence(page, 0);
                string before = File.ReadAllText(path);
                host.Running = true; CallHidden(page, "EditFlowVisualReference");
                Equal(0, host.Edits, "execução ativa abriu editor");
                host.Running = false;
                host.DuringEdit = delegate { host.Running = true; };
                CallHidden(page, "EditFlowVisualReference");
                Equal(1, host.Edits, "execução concorrente não passou pelo editor");
                Equal(before, File.ReadAllText(path), "referência salva depois de a execução iniciar");
                Assert(!FlowHistory3512(page).CanUndo, "salvamento recusado durante execução criou histórico");
                StringContains(page.MessageText, "Pare o fluxo", "recusa de execução não explicou motivo");
                Equal(0, host.Base.RuntimeRequests, "a própria edição tentou executar algo");
            });
        }

        private static void TestReferenceIntegrationOrphan()
        {
            foreach (bool missing in new[] { false, true })
                WithReferenceIntegration(delegate(ReferenceIntegrationHost host, FlowsPage page, string path, string otherPath, string macroPath)
                {
                    if (missing) File.Delete(macroPath);
                    else
                    {
                        var unbound = Macro.Load(macroPath); unbound.AppProcess = ""; unbound.CoordinateMode = "screen";
                        MacroLibrary.SaveOver(unbound, macroPath);
                    }
                    page.Reload(path); SelectReferenceOccurrence(page, 0);
                    // 3.6: an item of the stage's ⋯.
                    var card = PageField<NodeCard>(page, "_nodeCard");
                    Assert(OwnVisibleState(card) && OwnVisibleState(card.MoreButton), "referência órfã ficou inacessível para ver/remover");
                    host.Edited = null;
                    ChooseNode3515(card, "more", "prepare");
                    Equal(1, host.Edits, "referência órfã não chegou ao editor assistivo");
                    Assert(!MainForm.SupportsVisualReference(host.Target), "fronteira órfã voltou a permitir captura");
                    Assert(Flow.Load(path).MainReference == null, "remoção explícita da referência órfã falhou");
                    Assert(Flow.Load(path).FindNode("next").VisualReference != null, "remoção órfã apagou referência de outra ocorrência");
                    Equal(0, host.Base.RuntimeRequests, "referência órfã tentou capturar/executar");
                });
        }

        private static void WithReferenceIntegration(Action<ReferenceIntegrationHost, FlowsPage, string, string, string> action)
        {
            string stem = "reference-integration-" + Guid.NewGuid().ToString("N");
            string macroPath = null, path = null, otherPath = null;
            var host = new ReferenceIntegrationHost();
            try
            {
                var macro = ReferenceMacroFixture(); macro.VisualReference = ReferenceFixtureForTests();
                macroPath = SaveMacro(macro, stem);
                var flow = ReferenceFlowFixture(Path.GetFileName(macroPath));
                path = FlowLibrary.Save(flow, stem);
                otherPath = FlowLibrary.Save(flow.Clone(), stem + "-other");
                using (var page = new FlowsPage(host))
                {
                    host.Window.Controls.Add(page); page.Size = new Size(960, 680);
                    page.EnterPage(); page.Reload(path);
                    action(host, page, path, otherPath, macroPath);
                }
            }
            finally
            {
                host.Window.Dispose();
                if (path != null && File.Exists(path)) File.Delete(path);
                if (otherPath != null && File.Exists(otherPath)) File.Delete(otherPath);
                DeleteMacros(stem);
            }
        }

        // Compose the established no-runtime host. Only the optional visual
        // editor capability is new; all other methods retain its boundaries.
        private sealed class ReferenceIntegrationHost : IPageHost, IVisualReferenceHost
        {
            internal readonly OfflineFlowHost3512 Base = new OfflineFlowHost3512();
            internal bool Accept = true, Running;
            internal int Edits;
            internal VisualReference Edited = ReferenceFixtureForTests(), Initial;
            internal Macro Target;
            internal Action<Macro, VisualReference, string> DuringEdit;
            public bool EditVisualReference(Macro target, VisualReference initial, string context, out VisualReference result, out string why)
            {
                Edits++; Initial = initial == null ? null : initial.Clone(); Target = target;
                if (DuringEdit != null) DuringEdit(target, initial, context);
                result = Edited; why = null; return Accept;
            }
            public Settings Settings { get { return Base.Settings; } }
            public Theme Theme { get { return Base.Theme; } }
            public Form Window { get { return Base.Window; } }
            public bool TwoSlots { get { return Base.TwoSlots; } }
            public bool SaveSettings(out string why) { return Base.SaveSettings(out why); }
            public void ApplyTheme() { Base.ApplyTheme(); }
            public void ApplyWindow() { Base.ApplyWindow(); }
            public void ApplyRail() { Base.ApplyRail(); }
            public bool CanRegister(Hotkey key) { return Base.CanRegister(key); }
            public int Ask(string title, string message, string[] buttons, ButtonRole[] roles) { return Base.Ask(title, message, buttons, roles); }
            public int Ask(ChoiceSpec spec) { return Base.Ask(spec); }
            public void GoTo(string page) { Base.GoTo(page); }
            public string SlotPath(int i) { return Base.SlotPath(i); }
            public string SlotFlowPath(int i) { return Base.SlotFlowPath(i); }
            public void UseFromLibrary(string path) { Base.UseFromLibrary(path); }
            public void LibraryMoved(string from, string to, Macro saved = null) { Base.LibraryMoved(from, to, saved); }
            public void MakeNew(string what) { Base.MakeNew(what); }
            public void ChangePace(string path) { Base.ChangePace(path); }
            public bool EditLibraryMacro(string path, out string why) { return Base.EditLibraryMacro(path, out why); }
            public void PreviewFlow(string path) { Base.PreviewFlow(path); }
            public void BringFromOtherVersion() { Base.BringFromOtherVersion(); }
            public CaptureResult CaptureOver(string macro, CaptureRequest request, out string why) { return Base.CaptureOver(macro, request, out why); }
            public IGameView GameViewOf(string macro, out string why) { return Base.GameViewOf(macro, out why); }
            public bool UseFlow(string path, out string why) { return Base.UseFlow(path, out why); }
            public bool Rehearse(string path, out string why, bool? how = null) { return Base.Rehearse(path, out why, how); }
            public bool RecordRound(string path, out string why, string target = null, string expectedAfter = null) { return Base.RecordRound(path, out why, target, expectedAfter); }
            public void OpenRecording(string path, string reaction, string node, int image, string expectedAfter) { Base.OpenRecording(path, reaction, node, image, expectedAfter); }
            public bool RecordForFlow(FlowRecordTarget target, out string why) { return Base.RecordForFlow(target, out why); }
            public bool EditMacroFile(string macro, string flow, string node, string reaction, out string why) { return Base.EditMacroFile(macro, flow, node, reaction, out why); }
            public ReactionPick PickInRecording(string path, Reaction working, IWin32Window owner, out string why) { return Base.PickInRecording(path, working, owner, out why); }
            public void FlowMoved(string from, string to) { Base.FlowMoved(from, to); }
            public bool RunFlow(string path, out string why) { return Base.RunFlow(path, out why); }
            public FlowRunResult FlowResultFor(string path) { return Base.FlowResultFor(path); }
            public void DismissFlowResult(string path) { Base.DismissFlowResult(path); }
            public int SlotOfFlow(string path) { return Base.SlotOfFlow(path); }
            public string PlayKeyText(int index) { return Base.PlayKeyText(index); }
            public void PrepareFlow(string path) { Base.PrepareFlow(path); }
            public string FlowPlayKeyText { get { return Base.FlowPlayKeyText; } }
            public bool FlowIsRunning(string path) { return Running; }
            public FlowDiagnosticSnapshot FlowDiagnosticFor(string path) { return Base.FlowDiagnosticFor(path); }
            public void StopFlow() { Base.StopFlow(); }
            public string FlowWindowText(string path) { return Base.FlowWindowText(path); }
            public void OpenFlowItem(string path, string node, string reaction) { Base.OpenFlowItem(path, node, reaction); }
            public bool FlowsWide { get { return Base.FlowsWide; } }
            public void SetFlowsWide(bool wide) { Base.SetFlowsWide(wide); }
            public void KeysOverlayChanged() { Base.KeysOverlayChanged(); }
            public void ShowKeyboardSettings() { Base.ShowKeyboardSettings(); }
            public StripSample StripSample() { return Base.StripSample(); }
        }
    }
}
