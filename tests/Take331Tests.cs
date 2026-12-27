using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.3.1: the recording is the flow's (the sheet, the bar, the window
    // coming back to the page, the slot given back), what stops by itself
    // leaves the one before, the keys say why they do not act with the
    // recording open, and the map on its grid.
    internal static partial class RegressionTests
    {
        // A game of this process, a bound main macro and the stand-ins of the
        // take (nothing real is clicked; the test says what is in front and
        // what is under a point).
        private sealed class TakeRig : IDisposable
        {
            public Settings S;
            public string Exe, MainPath, SlotPath, FlowPath;
            public Macro Main;
            public ScriptedView View;
            public QuietForm Game, Other;
            public IntPtr Front, Under;
            public int Presses;
            private Point _cursor;
            private readonly long _oldLimit = RoundRecorder.LimitMs;
            public readonly List<string[]> Sheets = new List<string[]>();
            public readonly List<bool> Chosen = new List<bool>();   // the card each sheet opened on
            public Func<RoundSheet, int> Answer;

            public TakeRig(string flowName, int countdown, bool compact)
            {
                ResetFormState();
                FreshFlows();
                FreshRecordingsDir();
                MacroLibrary.Ensure();
                var chord = Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT;
                S = new Settings
                {
                    RecordKey = new Hotkey(chord, Keys.F10),
                    PlayKey = new Hotkey(chord, Keys.F11),
                    PlayKey2 = new Hotkey(chord, Keys.F12),
                    CountdownSec = countdown,
                    CompactOnPlay = compact,
                    Target = "desktop"
                };
                Assert(S.Save(), "settings não salvou: " + Settings.LastSaveError);
                using (var me = Process.GetCurrentProcess()) Exe = me.MainModule.FileName;
                Main = ClientMacro("Principal 331", 3, Path.GetFileName(Exe).ToLowerInvariant());
                Main.AppExe = Exe;
                MainPath = SaveMacro(Main, "Principal 331");
                var inSlot = Main.Clone();
                inSlot.Name = "Na vaga 331";
                SlotPath = SaveMacro(inSlot, "Na vaga 331");
                FlowPath = FlowLibrary.Save(new Flow { Name = flowName, Main = "Principal 331.json" }, flowName);
                View = new ScriptedView(Backdrop(640, 360, 91));
                MainForm.GameViewForTests = delegate { return View; };
                DesktopInput.SendForTests = delegate(uint flags, int dx, int dy)
                {
                    if ((flags & Native.MOUSEEVENTF_ABSOLUTE) != 0)
                    {
                        var vs = SystemInformation.VirtualScreen;
                        _cursor = new Point(vs.Left + (int)Math.Round(dx * (vs.Width - 1) / 65535.0), vs.Top + (int)Math.Round(dy * (vs.Height - 1) / 65535.0));
                    }
                    if ((flags & Native.MOUSEEVENTF_LEFTDOWN) != 0) Interlocked.Increment(ref Presses);
                    return true;
                };
                DesktopInput.CursorForTests = delegate { return _cursor; };
                DesktopInput.WindowAtForTests = delegate { return Under; };
                MainForm.ForegroundForTests = delegate { return Front; };
                MainForm.ToFrontForTests = delegate(IntPtr w) { Front = w; };
                MainForm.SheetForTests = delegate(RoundSheet sheet)
                {
                    Chosen.Add(sheet.MainChosen);
                    // A callback may request a different choice on a repeat.
                    int index = Sheets.Count;
                    Sheets.Add(null);
                    int requested = Answer != null ? Answer(sheet) : 2;
                    string way = requested == 1 ? "Eu jogo" : requested == 2 ? "O macro joga" : "Cancelar";
                    Sheets[index] = AnswerSheet36(sheet, way);
                    return sheet.Choice;
                };
                Game = new QuietForm { ShowInTaskbar = false, Opacity = 0, Text = "Jogo de teste", ClientSize = new Size(640, 360), StartPosition = FormStartPosition.Manual };
                Other = new QuietForm { ShowInTaskbar = false, Opacity = 0, Text = "Outra janela", ClientSize = new Size(200, 100) };
                var wa = Screen.PrimaryScreen.WorkingArea;
                Game.Location = new Point(wa.Left + 40, wa.Top + 20);
                Game.Show();
                Other.Show();
                Under = Game.Handle;
                Front = Game.Handle;
            }

            public void Dispose()
            {
                DesktopInput.SendForTests = null;
                DesktopInput.CursorForTests = null;
                DesktopInput.WindowAtForTests = null;
                MainForm.ForegroundForTests = null;
                MainForm.ToFrontForTests = null;
                MainForm.GameViewForTests = null;
                MainForm.ShowViewerForTests = null;
                MainForm.SheetForTests = null;
                MainForm.SetExclusionForTests = null;
                RoundRecorder.LimitMs = _oldLimit;
                RoundRecorder.FreeSpaceForTests = null;
                if (Game != null) Game.Dispose();
                if (Other != null) Other.Dispose();
                FreshRecordingsDir();
                FreshFlows();
                DeleteMacros("Principal 331", "Na vaga 331");
                ResetFormState();
            }
        }

        private static void SlotHolds(MainForm form, string path, string when)
        {
            var s0 = Slot(form, 0);
            Assert(!SlotHasFlow(s0), when + ": a vaga ficou com o fluxo");
            Assert(string.Equals(SlotString(s0, "Path"), path, StringComparison.OrdinalIgnoreCase), when + ": a vaga não voltou ao que tinha (" + SlotString(s0, "Path") + ")");
            Equal("", FormField<Settings>(form, "_settings").Slot1Flow, when + ": o fluxo ficou na vaga guardada nas configurações");
        }

        // Follow the user-visible workspace path, not the retired invitation
        // or a map-heading button which can be hidden on a narrow window.
        // Revealing through ScrollHost is the same path used by keyboard focus;
        // it neither sends native input nor bypasses a clipped/hidden target.
        private static ScrollHost OpenFlowRunPane3511(FlowsPage page)
        {
            var body = PageField<ScrollHost>(page, "_runBody");
            if (!body.Visible)
            {
                var setup = PageField<IconButton>(page, "_setup");
                Assert(setup.Visible && setup.Enabled, "Ajustes não está disponível no cabeçalho");
                ClickControl(setup);
                PumpFor(30);
            }
            Assert(PageField<Card>(page, "_pane").Visible && body.Visible,
                "Como rodar não abriu o painel");
            Assert(SettingsShown36(page), "os Ajustes não tomaram o painel");
            return body;
        }

        private static void RevealFlowControl3511(Control control)
        {
            Assert(control.Visible && control.Enabled, "o controle não está visível/habilitado: " + Describe(control));
            for (var parent = control.Parent; parent != null; parent = parent.Parent)
            {
                var scroll = parent as ScrollHost;
                if (scroll != null) scroll.Reveal(control);
            }
            PumpFor(10);
            for (var parent = control.Parent; parent != null; parent = parent.Parent)
            {
                var scroll = parent as ScrollHost;
                if (scroll == null) continue;
                var inView = scroll.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
                Assert(scroll.ClientRectangle.Contains(inView), "a rolagem não alcançou " + Describe(control));
            }
        }

        private static T FlowRunControl3511<T>(FlowsPage page, string field) where T : Control
        {
            var body = OpenFlowRunPane3511(page);
            var control = PageField<T>(page, field);
            Assert(body.Content.Contains(control), "o alvo não pertence a Como rodar: " + field);
            RevealFlowControl3511(control);
            return control;
        }

        // From the Fluxos page: the sheet (the countdown of Ao rodar said), the
        // window hidden where it is (never through the Controle, never the
        // strip), back on the page at its size, in the prints of the screen
        // again even when Windows refused that while it was hidden, the slot
        // back; a refusal said on the page; the countdown with "Solte o mouse"
        // and Cancelar before the first click recording nothing.
        private static void TestRecordFromPage()
        {
            var rig = new TakeRig("Fluxo da página", 0, true);
            var viewed = new List<string>();
            MainForm.ShowViewerForTests = delegate(RecordingViewer v) { viewed.Add(v.Text); return null; };
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    Application.DoEvents();
                    int refusedHidden = 0;
                    // Windows says no to the prints while the window is hidden (as it did to 3.3.0).
                    MainForm.SetExclusionForTests = delegate(IntPtr h, bool want)
                    {
                        if (!want && !form.Visible) { refusedHidden++; return false; }
                        return Native.TrySetExcludedFromCapture(h, want);
                    };
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, rig.SlotPath);
                    var page = (FlowsPage)PageOf(form, "fluxos");
                    page.OpenOn(rig.FlowPath, null, false);
                    GoTo(form, "fluxos");
                    Equal("fluxos", FormField<string>(form, "_page"), "a página Fluxos não abriu");
                    // Como rodar exposes the recording command; the explanation
                    // and its limits are on the actual sheet it opens.
                    var record = FlowRunControl3511<IconButton>(page, "_paneRecord");
                    Equal("Fotografar uma rodada", record.Caption, "o painel confundiu gravar a rodada com regravar o macro");
                    var size = form.Size;
                    ClickControl(record);
                    Equal(1, rig.Sheets.Count, "Gravar uma rodada não abriu a folha");
                    string sheet = string.Join(" | ", rig.Sheets[0]);
                    // 3.6: what it asks, then what each of its two answers does.
                    string lead = rig.Sheets[0][2] + " | " + rig.Sheets[0][4] + " | " + rig.Sheets[0][6];
                    StringContains(lead, "Fluxo da página: quem joga enquanto ele tira as fotos? | Nada é clicado. Você joga com a mão e ele só fotografa. | Principal 331 roda de verdade", "a folha não disse o que a gravação faz");
                    Assert(!lead.Contains("foto por segundo") && !lead.Contains(rig.S.RecordKey.Display()), "a descrição repetiu os limites/atalho da folha: " + lead);
                    StringContains(sheet, "Fluxo da página", "a folha não disse de qual fluxo é");
                    StringContains(sheet, "começa assim que você clicar", "com a contagem em 0, a folha não disse que começa no clique");
                    var take = ActiveTake(form);
                    Assert(take != null, "a gravação não começou pela página: " + page.MessageText);
                    Equal("fluxos", FormField<string>(form, "_page"), "a gravação passou pelo Controle");
                    Assert(!form.Visible, "a janela ficou à vista durante a gravação");
                    Assert(!FormField<bool>(form, "_compact"), "a janela virou a tira durante a gravação");
                    Assert(form.ExcludedFromCaptureNow, "durante a gravação a janela não ficou fora das fotos (a prova do print não valeria)");
                    var rec = TakeRecorder(take);
                    Assert(PumpUntil(delegate { return rec.Now().Shots >= 2; }, 8000), "a gravação da página não tirou fotos");
                    CallHidden(take, "Stop");
                    Assert(PumpUntil(delegate { return ActiveTake(form) == null && viewed.Count == 1; }, 10000), "a gravação da página não terminou");
                    Assert(form.Visible, "a janela não voltou depois da gravação");
                    Equal("fluxos", FormField<string>(form, "_page"), "a janela voltou em outra página");
                    Equal(size, form.Size, "a janela voltou de outro tamanho");
                    Equal(0, refusedHidden, "o app pediu ao Windows com a janela escondida (ele recusa)");
                    Assert(!form.ExcludedFromCaptureNow, "depois da gravação a janela ficou fora dos prints da tela");
                    SlotHolds(form, rig.SlotPath, "gravação pela página");
                    string made = FlowRecording(rig.FlowPath);
                    Assert(RoundRecordings.Exists(made), "a gravação não ficou no fluxo");

                    // Refused (the disk), answered "Eu jogo": said on the page, the
                    // window stays, the slot too; the next sheet opens on that answer.
                    RoundRecorder.FreeSpaceForTests = delegate { return 100L * 1024 * 1024; };
                    rig.Answer = delegate { return 1; };
                    ClickControl(FlowRunControl3511<IconButton>(page, "_paneRecord"));
                    rig.Answer = null;
                    RoundRecorder.FreeSpaceForTests = null;
                    Assert(ActiveTake(form) == null && FormField<object>(form, "_pendingTake") == null, "com o disco quase cheio, a gravação começou");
                    StringContains(page.MessageText, "As fotos não começaram", "a recusa não foi dita na página");
                    Assert(form.Visible, "a recusa escondeu a janela");
                    SlotHolds(form, rig.SlotPath, "recusa do disco");

                    // The countdown of Ao rodar: said on the sheet; the bar counts
                    // ("Solte o mouse"), and Cancelar before the first click
                    // records nothing (the one before stays).
                    FormField<Settings>(form, "_settings").CountdownSec = 3;
                    rig.Sheets.Clear();
                    rig.Chosen.Clear();
                    ClickControl(FlowRunControl3511<IconButton>(page, "_paneRecord"));
                    Assert(rig.Chosen.Count == 1 && !rig.Chosen[0], "a folha seguinte não abriu com a escolha de antes (Eu jogo)");
                    StringContains(string.Join(" | ", rig.Sheets[0]), "3 s depois do clique", "com a contagem em 3, a folha não disse que espera");
                    take = ActiveTake(form);
                    Assert(take != null, "a gravação com contagem não começou");
                    var bar = TakeBarOf(take);
                    Assert(PumpUntil(delegate { return bar.Countdown > 0; }, 3000), "a faixa não contou antes de começar");
                    Equal("Solte o mouse", bar.Head, "a faixa não pediu para soltar o mouse");
                    Equal("Cancelar", bar.StopCaption, "na contagem, o botão da faixa não é Cancelar");
                    int pressed = rig.Presses;
                    CallHidden(take, "Stop");
                    Assert(PumpUntil(delegate { return ActiveTake(form) == null && form.Visible; }, 8000), "cancelar na contagem não terminou");
                    Equal(pressed, rig.Presses, "cancelar na contagem deixou o principal clicar");
                    Equal(made, FlowRecording(rig.FlowPath), "cancelar na contagem mexeu na gravação do fluxo");
                    // Said once the last photos are written (a moment after the take ends).
                    PumpUntil(delegate { return page.MessageText.Contains("Cancelada antes de começar"); }, 5000);
                    StringContains(page.MessageText, "Cancelada antes de começar: nenhuma foto foi guardada; as fotos de antes continuam no fluxo.", "a página não disse que nada foi gravado");
                    SlotHolds(form, rig.SlotPath, "contagem cancelada");

                    // The sheet failing to open: said on the page, nothing started, the slot as it was.
                    rig.Answer = delegate { throw new InvalidOperationException("folha quebrada (teste)"); };
                    ClickControl(FlowRunControl3511<IconButton>(page, "_paneRecord"));
                    rig.Answer = null;
                    StringContains(page.MessageText, "Não consegui abrir", "a folha que não abriu não foi dita na página");
                    Assert(ActiveTake(form) == null && FormField<object>(form, "_pendingTake") == null, "a folha que não abriu começou uma gravação");
                    SlotHolds(form, rig.SlotPath, "folha que não abriu");
                    form.Hide();
                }
            }
            finally { rig.Dispose(); }
        }

        // Stopped by itself (the first click never reached the game: another
        // window under the point): the window says why and which step, the
        // recording before stays in the flow until the person chooses;
        // closed without choosing, the new one goes; "Ficar com estas" keeps
        // it; a reaction made on it keeps it; "Fotografar outra rodada" opens the sheet
        // with the same answer; with none before, it goes with the flow at once.
        private static void TestTakeStoppedByItself()
        {
            var rig = new TakeRig("Fluxo que para", 0, false);
            RecordingViewer seen = null;
            string banner = "", newId = null;
            bool pending = false, keepShown = false;
            Func<RecordingViewer, string> act = null;
            // What fails inside the window is thrown after it (the app's catch
            // around the window turned it into "Não consegui abrir").
            Exception inWindow = null;
            bool throwOut = false;   // the window fails as the app opens it
            MainForm.ShowViewerForTests = delegate(RecordingViewer v)
            {
                v.Show();
                PumpFor(100);
                seen = v;
                pending = v.Pending;
                banner = v.BannerText;
                keepShown = v.KeepShown;
                newId = v.RecordingId;
                if (throwOut) { v.Close(); throw new InvalidOperationException("a janela quebrou (teste)"); }
                try { return act != null ? act(v) : null; }
                catch (Exception ex) { inWindow = ex; return null; }
                finally { if (!v.IsDisposed) v.Close(); }
            };
            try
            {
                var old = MakeRecordingAt(DateTime.Now.AddMinutes(-30), 71);
                var f = Flow.Load(rig.FlowPath);
                f.Recording = old.Id;
                FlowLibrary.SaveOver(f, rig.FlowPath);
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    Application.DoEvents();
                    var host = (IPageHost)form;
                    var page = (FlowsPage)PageOf(form, "fluxos");
                    page.OpenOn(rig.FlowPath, null, false);
                    GoTo(form, "fluxos");
                    // The window under the point is another: no click reaches the game.
                    rig.Under = rig.Other.Handle;
                    Func<bool> record = delegate
                    {
                        seen = null;
                        string why;
                        Assert(host.RecordRound(rig.FlowPath, out why), "a gravação não começou: " + why);
                        bool done = PumpUntil(delegate { return seen != null && ActiveTake(form) == null; }, 10000);
                        if (inWindow != null) { var ex = inWindow; inWindow = null; throw new Exception("na janela da gravação: " + ex.Message, ex); }
                        return done;
                    };
                    // The flow's day report from nothing: what this run wrote, not an
                    // older run of today (and past midnight, both days).
                    string day = DateTime.Now.ToString("yyyy-MM-dd");
                    string logPath = Path.Combine(MacroLibrary.WatchDir, "Fluxo que para " + day + ".txt");
                    if (File.Exists(logPath)) File.Delete(logPath);
                    Func<string> flowLog = delegate
                    {
                        string all = File.Exists(logPath) ? File.ReadAllText(logPath) : "";
                        string now = Path.Combine(MacroLibrary.WatchDir, "Fluxo que para " + DateTime.Now.ToString("yyyy-MM-dd") + ".txt");
                        if (now != logPath && File.Exists(now)) all += File.ReadAllText(now);
                        return all;
                    };

                    // Closed without choosing: the new one goes, the one before stays.
                    Assert(record(), "a gravação que parou sozinha não abriu a janela");
                    Assert(pending, "a gravação que parou sozinha não esperou a escolha");
                    StringContains(banner, "Parou sozinha em 0:0", "a janela não disse que parou sozinha");
                    StringContains(banner, "Passo 1", "a janela não disse em que passo parou");
                    StringContains(banner, "continuam no fluxo até você escolher", "a janela não disse que a de antes fica");
                    Assert(keepShown, "a janela não ofereceu Ficar com esta");
                    Equal(old.Id, FlowRecording(rig.FlowPath), "a que parou sozinha tomou o lugar da de antes");
                    Assert(!RoundRecordings.Exists(newId), "fechada sem escolher, a que parou sozinha ficou");
                    Assert(RoundRecordings.Exists(old.Id), "a gravação de antes sumiu");
                    StringContains(page.MessageText, "As fotos da rodada que parou sozinha foram descartadas. As de antes continuam no fluxo.", "a página não disse que a que parou sozinha foi descartada");
                    var log = flowLog();
                    StringContains(log, "fluxo parou: Parado: alvo mudou · Passo 1", "o relatório do dia não disse em que passo o fluxo parou");
                    StringContains(log, "as de antes ficam até a escolha", "o fim da gravação não foi para o relatório do fluxo");

                    // "Ficar com estas": in the flow's place; the one before goes.
                    string after = "";
                    bool keptShown = true;
                    act = delegate(RecordingViewer v) { v.Keep(); after = v.BannerText; keptShown = v.KeepShown; return null; };
                    Assert(record(), "a segunda gravação que parou sozinha não abriu a janela");
                    Equal(newId, FlowRecording(rig.FlowPath), "Ficar com esta não pôs a gravação no fluxo");
                    Assert(!RoundRecordings.Exists(old.Id), "Ficar com esta deixou a gravação de antes");
                    StringContains(after, "Você ficou com estas fotos", "a janela não disse que ficou com esta");
                    // Not "apagada": another flow may still use the one before (it is kept then).
                    StringContains(after, "as de antes saíram do fluxo", "a janela afirmou mais do que fez com a gravação de antes");
                    Assert(!keptShown, "depois de escolher, Ficar com esta continuou lá");
                    StringContains(flowLog(), "as da rodada que parou sozinha ficaram no lugar das de antes", "Ficar com esta não foi para o relatório do fluxo");
                    string keptId = newId;

                    // A reaction made on it keeps it too.
                    act = delegate(RecordingViewer v)
                    {
                        v.StartCut();
                        v.MarksForTests.Set(new Rectangle(200, 120, 120, 60), null);
                        v.Recount();
                        WaitCount(v, "recorte da que parou sozinha");
                        Assert(v.CanNext, "o recorte na que parou sozinha não deixou seguir: " + v.VerdictText);
                        v.Next();
                        v.ActControl.SelectedIndex = 2;   // 3.5.1: Nada, chosen (no click is no longer taken for it)
                        string err = v.Save();
                        Assert(err == null, "salvar a reação na que parou sozinha falhou: " + err);
                        return v.SavedReactionId;
                    };
                    Assert(record(), "a terceira gravação que parou sozinha não abriu a janela");
                    Equal(newId, FlowRecording(rig.FlowPath), "a reação feita na que parou sozinha não a pôs no fluxo");
                    Assert(!RoundRecordings.Exists(keptId), "a reação feita nela deixou a gravação de antes");
                    var saved = Flow.Load(rig.FlowPath);
                    Equal(newId, saved.Reactions[saved.Reactions.Count - 1].SourceRecording, "a reação não disse de que gravação veio");
                    keptId = newId;

                    // "Fotografar outra rodada": this one goes, and the sheet comes with the same answer.
                    bool mainChosen = false;
                    rig.Sheets.Clear();
                    rig.Answer = delegate(RoundSheet sheet)
                    {
                        if (rig.Sheets.Count == 1) return 2;
                        mainChosen = sheet.MainChosen;
                        return -1;
                    };
                    act = delegate(RecordingViewer v) { v.Rerecord(); return null; };
                    Assert(record(), "a quarta gravação que parou sozinha não abriu a janela");
                    Equal(2, rig.Sheets.Count, "Gravar outra rodada não abriu a folha");
                    Assert(mainChosen, "Gravar outra rodada não veio com a escolha de antes");
                    Assert(!RoundRecordings.Exists(newId), "Gravar outra rodada deixou a que parou sozinha");
                    Equal(keptId, FlowRecording(rig.FlowPath), "Gravar outra rodada mexeu na gravação do fluxo");
                    rig.Answer = null;

                    // The app closing with the window open: the one that stopped by
                    // itself goes (it stayed in Gravações, with no flow), the one before stays.
                    var closing = typeof(MainForm).GetField("_disposedOrClosing", Hidden);
                    act = delegate(RecordingViewer v) { closing.SetValue(form, true); return null; };
                    try { Assert(record(), "a quinta gravação que parou sozinha não abriu a janela"); }
                    finally { closing.SetValue(form, false); }
                    Assert(!RoundRecordings.Exists(newId), "fechando o app com a janela aberta, a que parou sozinha ficou em Gravações sem fluxo");
                    Equal(keptId, FlowRecording(rig.FlowPath), "fechando o app com a janela aberta, a gravação do fluxo mudou");

                    // The window failing to open: the one that stopped by itself goes, and the page says so.
                    act = null;
                    throwOut = true;
                    try { Assert(record(), "a sexta gravação que parou sozinha não chegou à janela"); }
                    finally { throwOut = false; }
                    Assert(!RoundRecordings.Exists(newId), "a janela não abriu e a que parou sozinha ficou em Gravações");
                    Equal(keptId, FlowRecording(rig.FlowPath), "a janela não abriu e a gravação do fluxo mudou");
                    StringContains(page.MessageText, "As fotos da rodada que parou sozinha foram descartadas", "a janela não abriu e a página não disse que a que parou sozinha foi descartada");

                    // With none before: it goes with the flow at once, and says why it stopped.
                    act = null;
                    f = Flow.Load(rig.FlowPath);
                    f.Recording = "";
                    FlowLibrary.SaveOver(f, rig.FlowPath);
                    Assert(record(), "a gravação sem uma de antes não abriu a janela");
                    Assert(!pending && !keepShown, "sem gravação de antes, a janela pediu uma escolha");
                    StringContains(banner, "Parou sozinha", "sem gravação de antes, a janela não disse que parou sozinha");
                    Equal(newId, FlowRecording(rig.FlowPath), "sem gravação de antes, a que parou sozinha não ficou no fluxo");
                    form.Hide();
                }
            }
            finally { rig.Dispose(); }
        }

        // The recording's window: "Fotografar outra rodada" there; the play and record
        // keys pressed with it open start nothing and say why, over the
        // photo; in the game, with it open, the keys are heard (to say so),
        // and back in it they are let go (a name can be typed).
        private static void TestViewerKeysAndAgain()
        {
            var rig = new TakeRig("Fluxo das teclas", 0, false);
            try
            {
                var rec = MakeRecordingAt(DateTime.Now.AddMinutes(-5), 81);
                var f = Flow.Load(rig.FlowPath);
                f.Recording = rec.Id;
                FlowLibrary.SaveOver(f, rig.FlowPath);
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    Application.DoEvents();
                    var page = (FlowsPage)PageOf(form, "fluxos");
                    page.OpenOn(rig.FlowPath, null, false);
                    GoTo(form, "fluxos");
                    var keys = FormField<HotkeyManager>(form, "_hotkeys");
                    // Something the play key would run, were it let through.
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, rig.SlotPath);
                    string playToast = "", recordToast = "", cutToast = "";
                    bool browseAgain = false;
                    bool again = false, heard = false, letGo = false, running = true;
                    Exception inWindow = null;
                    rig.Answer = delegate { return -1; };
                    MainForm.ShowViewerForTests = delegate(RecordingViewer v)
                    {
                        v.Show();
                        PumpFor(100);
                        try
                        {
                            var againButton = ViewerField<IconButton>(v, "_again");
                            again = v.AgainShown && againButton.Visible && againButton.Caption == "Fotografar outra rodada";
                            CallHidden(form, "WndProc", Message.Create(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdPlay, IntPtr.Zero));
                            playToast = v.ToastText;
                            running = (bool)Slot(form, 0).GetType().GetField("Running").GetValue(Slot(form, 0)) || ActiveTake(form) != null;
                            CallHidden(form, "WndProc", Message.Create(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdRecord, IntPtr.Zero));
                            recordToast = v.ToastText;
                            // In the cut, "Fotografar outra rodada" is not on the window: the words say to finish first.
                            v.StartCut();
                            CallHidden(form, "WndProc", Message.Create(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdRecord, IntPtr.Zero));
                            cutToast = v.ToastText;
                            ClickControl(ViewerField<IconButton>(v, "_cancel"));
                            browseAgain = v.ModeName == "Browse";
                            InvokeForm(form, "OnAppActivation", new[] { typeof(bool) }, false);
                            heard = keys.IsOn(HotkeyManager.IdPlay);
                            InvokeForm(form, "OnAppActivation", new[] { typeof(bool) }, true);
                            letGo = !keys.IsOn(HotkeyManager.IdPlay);
                            ClickControl(againButton);
                            return null;
                        }
                        catch (Exception ex) { inWindow = ex; return null; }
                        finally { if (!v.IsDisposed) v.Close(); }
                    };
                    ((IPageHost)form).OpenRecording(rig.FlowPath, null);
                    if (inWindow != null) throw new Exception("na janela da gravação: " + inWindow.Message, inWindow);
                    Assert(again, "a janela da gravação não tem Gravar outra rodada");
                    StringContains(playToast, "não funciona com esta janela aberta", "a tecla de rodar com a janela aberta não avisou");
                    Assert(!running, "a tecla de rodar começou algo por trás da janela da gravação");
                    StringContains(recordToast, "não fotografa com esta janela aberta", "a tecla de gravar com a janela aberta não avisou");
                    StringContains(recordToast, "use Fotografar outra rodada", "a tecla de gravar não disse onde gravar outra rodada");
                    StringContains(cutToast, "termine ou cancele o que está fazendo aqui", "no recorte, a tecla de gravar mandou para um Gravar outra rodada que não está na janela");
                    Assert(browseAgain, "Cancelar não voltou à gravação (a prova seguinte não valeria)");
                    Assert(!playToast.Contains("para rodar o fluxo"), "a tecla de rodar prometeu rodar o fluxo, que não está mais na vaga: " + playToast);
                    StringContains(playToast, "use Rodar, em Fluxos", "a tecla de rodar não indicou onde iniciar o fluxo");
                    Assert(heard, "no jogo, com a janela da gravação aberta, as teclas ficaram soltas (o aviso nunca viria)");
                    Assert(letGo, "de volta à janela da gravação, as teclas continuaram presas (um nome não poderia ser digitado)");
                    Equal(1, rig.Sheets.Count, "Gravar outra rodada da janela não abriu a folha");
                    form.Hide();
                }
            }
            finally { rig.Dispose(); }
        }

        // The sheets, whole: the recording's (the facts, the note by the
        // countdown, the one it replaces only when there is one) and the
        // rehearsal's; the cards by keyboard (the arrows choose, Enter never
        // starts); nothing cut, even with long names.
        private static void TestRoundSheet()
        {
            var rig = new TakeRig("Um fluxo com um nome bem comprido para ver a folha", 0, false);
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    Application.DoEvents();
                    var flow = Flow.Load(rig.FlowPath);
                    var main = Macro.Load(rig.MainPath);
                    var theme = Theme.Resolve(rig.S);
                    Func<RoundRecording, SheetInfo> recordInfo = delegate(RoundRecording prior)
                    {
                        return (SheetInfo)InvokeForm(form, "RecordSheet", new[] { typeof(Flow), typeof(Macro), typeof(RoundRecording) }, flow, main, prior);
                    };
                    var info = recordInfo(null);
                    Equal("Fotografar uma rodada", info.Title, "o título da folha de gravar");
                    Assert(info.Replace == null, "sem gravação no fluxo, a folha falou de trocar uma");
                    StringContains(string.Join(" | ", info.Facts.ConvertAll(x => x[1] + ": " + x[2]).ToArray()),
                                   "Até 1 foto por segundo: Só quando a tela muda, por até 20 minutos | Só a janela do Jogo de teste: Fica neste computador", "os fatos da folha de gravar");
                    Assert(!info.MainChosen, "a primeira folha de gravar não abriu em Eu jogo");   // 3.6: nothing is clicked
                    StringContains(info.MainNote, "começa assim que você clicar", "com a contagem em 0, a nota da folha");
                    FormField<Settings>(form, "_settings").CountdownSec = 4;
                    StringContains(recordInfo(null).MainNote, "4 s depois do clique", "com a contagem em 4, a nota da folha");
                    var before = MakeRecordingAt(DateTime.Now.AddMinutes(-3), 12);
                    StringContains(recordInfo(before).Replace ?? "", "Este fluxo já tem fotos, de ", "com gravação, a folha não disse que a troca");
                    var rehearsal = (SheetInfo)InvokeForm(form, "RehearsalSheet", new[] { typeof(Flow), typeof(Macro), typeof(bool?) }, flow, main, null);
                    Equal("Testar no jogo", rehearsal.Title, "o título da folha do ensaio");
                    Equal(rig.S.PlayKey.Display(), rehearsal.StopKey, "a folha do ensaio não disse a tecla que para o ensaio");
                    StringContains(string.Join(" | ", rehearsal.Facts.ConvertAll(x => x[1]).ToArray()), "Pergunta na 1ª vez", "os fatos da folha do ensaio");

                    foreach (var one in new[] { recordInfo(before), rehearsal })
                        using (var sheet = new RoundSheet(theme, rig.S, one))
                        {
                            sheet.Show();
                            PumpFor(80);
                            CheckLayout(sheet, "folha " + one.Title);
                            Assert(sheet.AskText.StartsWith(one.FlowName + ": "), "a folha não disse de qual fluxo é: " + sheet.AskText);
                            if (!string.IsNullOrEmpty(one.Replace))
                            {
                                Control replaceNote = null;
                                foreach (var c in Tree(sheet))
                                    if (c is NoteBox && c.Text == one.Replace) replaceNote = c;
                                Assert(replaceNote != null && replaceNote.Visible && replaceNote.Height >= replaceNote.LogicalToDeviceUnits(30),
                                       "a folha não mostrou que a gravação nova toma o lugar da de antes");
                            }
                            // Tab goes card, card, Cancelar, Começar: what only shows is no stop.
                            int stops = 0;
                            foreach (var c in Tree(sheet))
                            {
                                string kind = c.GetType().Name;
                                if (kind == "SheetOption" || kind == "IconButton") { if (c.TabStop) stops++; }
                                else if (kind == "SheetFact" || kind == "NoteBox" || kind == "DetailLine" || kind == "SheetFoot")
                                    Assert(!c.TabStop, "Tab para em \"" + kind + "\", que só mostra (o foco some)");
                            }
                            Assert(stops >= 4, "os cartões e os botões da folha não pegam o Tab (a prova não valeria)");
                            Equal(one.MainChosen, sheet.MainChosen, "a folha não abriu com a escolha pedida");
                            var cards = new List<Control>();
                            foreach (var c in Tree(sheet)) if (c.GetType().Name == "SheetOption") cards.Add(c);
                            Equal(2, cards.Count, "a folha não tem os dois cartões");
                            var mine = cards.Find(x => ((RoundSheet.SheetOption)x).Title == "Eu jogo");
                            CallHidden(mine, "OnKeyDown", new KeyEventArgs(Keys.Right));
                            Assert(sheet.MainChosen, "→ não escolheu O macro joga");
                            CallHidden(cards.Find(x => x != mine), "OnKeyDown", new KeyEventArgs(Keys.Left));
                            Assert(!sheet.MainChosen, "← não escolheu Eu jogo");
                            CallHidden(mine, "OnKeyDown", new KeyEventArgs(Keys.Enter));
                            Assert(!sheet.IsDisposed && sheet.Choice == -1, "Enter num cartão começou a gravação");
                            IconButton start = null;
                            foreach (var c in Tree(sheet)) { var b = c as IconButton; if (b != null && b.Caption == one.StartCaption) start = b; }
                            Assert(start != null, "a folha não tem " + one.StartCaption);
                            ClickControl(start);
                            Equal(1, sheet.Choice, "começar com Eu jogo não respondeu Eu jogo");
                        }

                    // A name as long as a flow may have, in wide letters: on two lines, whole.
                    var longName = recordInfo(before);
                    longName.FlowName = "Fluxo " + new string('W', 54);
                    using (var sheet = new RoundSheet(theme, rig.S, longName))
                    {
                        sheet.Show();
                        PumpFor(60);
                        CheckLayout(sheet, "folha com nome longo");
                    }
                    // At 125% and 150% (boxes and text), with the longest key: nothing cut.
                    var wide = new Hotkey(Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT, Keys.F10);
                    foreach (var at in new[] { new { Dpi = 120.0, Scale = 1.25f }, new { Dpi = 144.0, Scale = 1.5f } })
                        AtDpi(at.Dpi, delegate
                        {
                            try
                            {
                                Draw.TextScale = at.Scale;
                                foreach (var one in new[] { recordInfo(before), rehearsal, longName })
                                {
                                    one.StopKey = wide.Display();
                                    using (var sheet = new RoundSheet(theme, rig.S, one))
                                    {
                                        sheet.Show();
                                        PumpFor(60);
                                        CheckLayout(sheet, "folha " + one.Title + " a " + (int)(at.Scale * 100) + "%");
                                    }
                                }
                            }
                            finally { Draw.TextScale = 1f; }
                        });
                    form.Hide();
                }
            }
            finally { rig.Dispose(); }
        }

        // The map on its board: the squares go with the zoom and the view,
        // the thin lines fade when small; every card of one size, the new one
        // too, apart; the picture in the shape of the screen, the cut on it.
        private static void TestFlowMapGrid()
        {
            // Sized by the screen's scale: at 100% on any of them.
            double k0;
            using (var probe = new Control()) k0 = probe.DeviceDpi / 96.0;
            using (var cut = new Bitmap(40, 40))
            using (var map = new FlowMap { Size = new Size((int)(900 * k0), (int)(500 * k0)), MainName = "Principal" })
            {
                map.Rows.Add(new MapRow
                {
                    Id = "a", Number = 1, Name = "Reação 1", Thumb = cut, Aspect = 1366f / 705f,
                    Cut = new RectangleF(0.17f, 0.16f, 0.14f, 0.27f), From = "foto de 1:14", Act = "1 clique", Then = "continua"
                });
                map.AddText = "Nova reação da gravação";
                map.AddNote = "gravação de 4:00 · 25/09 06:10";
                Equal(100, map.ZoomPercent, "o mapa de teste não coube a 100% (a prova não valeria)");
                double k = map.DeviceDpi / 96.0;
                Equal(map.RowOnScreen(0).Width, map.AddOnScreen.Width, "a criação perdeu a largura da coluna de reações");
                Assert(map.AddOnScreen.Height < map.RowOnScreen(0).Height && map.AddOnScreen.Height >= 36 * map.DeviceDpi / 96.0, "a criação não ficou compacta com altura suficiente para as duas linhas");
                Assert(map.RowOnScreen(0).Height >= 50 * k, "o cartão da reação ficou baixo (" + map.RowOnScreen(0).Height + ")");
                Assert(map.AddOnScreen.Top - map.RowOnScreen(0).Bottom >= 8 * k, "os cartões compactos ficaram grudados (" + (map.AddOnScreen.Top - map.RowOnScreen(0).Bottom) + " px)");
                var frame = map.FrameOnScreen(0);
                Assert(Math.Abs(frame.Width / frame.Height - 1366f / 705f) < 0.1f, "a miniatura não tem a forma da tela (" + frame.Size + ")");
                Assert(Math.Abs(map.GridSquare - 20 * k) < 0.01, "a grade não tem quadrados de 20 a 100% (" + map.GridSquare + ")");
                // Painted where the squares are: a strong line at the 5th, none halfway
                // to the 6th (the board above the canvas, empty), at 100% and zoomed in.
                Action<string> painted = delegate(string when)
                {
                    using (var bmp = new Bitmap(map.Width, map.Height))
                    {
                        map.DrawToBitmap(bmp, new Rectangle(0, 0, map.Width, map.Height));
                        var o = map.GridOrigin;
                        double sq = map.GridSquare;
                        // Halfway between two horizontal lines, on the empty board above the canvas.
                        double yMid = (map.LogicalToDeviceUnits(30) + o.Y) / 2;
                        int y = (int)Math.Round(o.Y + (Math.Floor((yMid - o.Y) / sq) + 0.5) * sq);
                        // A strong line (every 5th) inside the map, the thin one after it, and halfway between.
                        int n0 = 5 * (int)Math.Ceiling(((map.LogicalToDeviceUnits(6) - o.X) / sq) / 5.0);
                        Func<double, int> at = delegate(double n) { return (int)Math.Round(o.X + n * sq); };
                        int strong = at(n0), thin = at(n0 + 1), mid1 = at(n0 + 0.5), mid2 = at(n0 + 1.5);
                        Assert(strong > 0 && mid2 < map.Width - 2 && y > map.LogicalToDeviceUnits(30) && y < o.Y, "a prova da grade saiu do mapa (" + when + ")");
                        int cs = bmp.GetPixel(strong, y).ToArgb(), ct = bmp.GetPixel(thin, y).ToArgb();
                        int c1 = bmp.GetPixel(mid1, y).ToArgb(), c2 = bmp.GetPixel(mid2, y).ToArgb();
                        Assert(c1 == c2, "entre as linhas o fundo não é o mesmo: a grade saiu do lugar (" + when + ")");
                        Assert(cs != c1, "a linha forte não foi desenhada no seu lugar (" + when + ")");
                        Assert(ct != c1, "a linha fina não foi desenhada no seu lugar (" + when + ")");
                        Assert(cs != ct, "a linha forte não se distingue da fina (" + when + ")");
                    }
                };
                painted("100%");
                var origin = map.GridOrigin;
                map.ZoomAt(new Point((int)(450 * k0), (int)(250 * k0)), 1.5);
                Assert(Math.Abs(map.GridSquare - 30 * k) < 0.5, "a grade não acompanhou o zoom (" + map.GridSquare + ")");
                Assert(map.GridOrigin != origin, "a grade não acompanhou a vista");
                painted("150%");
                map.Fit();
                Equal(0, map.GridMinor(0.3).A, "com quadrados pequenos, as linhas finas não sumiram");
                int fading = map.GridMinor(0.525).A;   // squares of 10,5 px
                Assert(fading > 0 && fading < map.GridMinor(1.0).A, "entre 7 e 14 px, as linhas finas não esmaeceram (" + fading + ")");
                Assert(map.GridMinor(1.0).A > 0 && map.GridMajorColor.A > 0, "a 100%, a grade não tem linhas");
            }
        }
    }
}
