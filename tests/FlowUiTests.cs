using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.2, the screens of flows: the Fluxos page, a reaction's window, the
    // rehearsal (bar, outlines, questions, marks, summary) and what knows
    // about flows elsewhere (Trocar, Biblioteca, Passos and Regravar, Trazer).
    internal static partial class RegressionTests
    {
        // Counts a window's messages. A paint loop (200 paints in the first
        // 2 s) is caught and stopped (the window is hidden): a window that
        // repaints itself forever starves every other message of its thread,
        // and a test waiting for anything would wait forever.
        private sealed class PaintLoopSpy : NativeWindow
        {
            public int Paints;
            public bool Looped;
            public readonly Dictionary<int, int> Seen = new Dictionary<int, int>();
            private readonly Stopwatch _clock = Stopwatch.StartNew();
            public PaintLoopSpy(Control c) { AssignHandle(c.Handle); }
            public string Report()
            {
                var parts = new List<string>();
                foreach (var kv in Seen) parts.Add("0x" + kv.Key.ToString("X4") + "=" + kv.Value);
                return string.Join(" ", parts.ToArray());
            }
            protected override void WndProc(ref Message m)
            {
                int c;
                Seen.TryGetValue(m.Msg, out c);
                Seen[m.Msg] = c + 1;
                if (m.Msg == 0x000F)
                {
                    Paints++;
                    if (!Looped && Paints > 200 && _clock.ElapsedMilliseconds < 2000)
                    {
                        Looped = true;
                        Native.ShowWindow(Handle, 0);   // SW_HIDE: stops the loop
                    }
                }
                base.WndProc(ref m);
            }
        }

        // With MT_TESTE_RASTRO=1: where the window's thread is, every few
        // seconds (to find a hang). Returns the thread to stop it with.
        private static Thread StackSpy(string label)
        {
            if (Environment.GetEnvironmentVariable("MT_TESTE_RASTRO") != "1") return null;
            var ui = Thread.CurrentThread;
            var spy = new Thread(delegate()
            {
                try
                {
                    for (int k = 0; k < 4; k++)
                    {
                        Thread.Sleep(5000);
#pragma warning disable 618
                        ui.Suspend();
                        StackTrace stack;
                        try { stack = new StackTrace(ui, false); }
                        finally { ui.Resume(); }
#pragma warning restore 618
                        Console.WriteLine("    [pilha " + label + "]" + Environment.NewLine + stack);
                        Console.Out.Flush();
                    }
                }
                catch (ThreadInterruptedException) { }
                catch (Exception ex) { Console.WriteLine("    [pilha] " + ex.Message); }
            });
            spy.IsBackground = true;
            spy.Start();
            return spy;
        }

        private static void Say(string what)
        {
            if (Environment.GetEnvironmentVariable("MT_TESTE_RASTRO") != "1") return;
            Console.WriteLine("    [rastro] " + what);
            Console.Out.Flush();
        }

        private static void FreshFlows()
        {
            if (Directory.Exists(FlowLibrary.Dir)) Directory.Delete(FlowLibrary.Dir, true);
        }

        private static string SaveMacro(Macro m, string name)
        {
            MacroLibrary.Ensure();
            var p = MacroLibrary.PathFor(name);
            if (File.Exists(p)) File.Delete(p);
            return MacroLibrary.Save(m, name);
        }

        private static void DeleteMacros(params string[] stems)
        {
            foreach (var stem in stems)
                foreach (var dir in new[] { MacroLibrary.Dir, Path.Combine(MacroLibrary.Dir, "Lixeira") })
                {
                    if (!Directory.Exists(dir)) continue;
                    foreach (var f in Directory.GetFiles(dir, stem + "*.json")) File.Delete(f);
                }
        }

        // A PC macro in the game's own pixels (640×360), bound to `process`.
        private static Macro ClientMacro(string name, int steps, string process)
        {
            var m = new Macro
            {
                Name = name, Target = "desktop", Resolution = "640x360", Speed = 1, LoopMode = "infinite", MaxMinutes = 60,
                AppName = "Jogo de teste", AppProcess = process, CoordinateMode = "client",
                WindowLeft = 0, WindowTop = 0, WindowWidth = 640, WindowHeight = 360
            };
            for (int i = 0; i < steps; i++) m.Steps.Add(new Step { X = 40 + i * 30, Y = 300, X2 = 40 + i * 30, Y2 = 300, DelayAfterMs = 80 });
            return m;
        }

        private static Macro ClientMacro(string name, int steps) { return ClientMacro(name, steps, "jogo.exe"); }

        private static ReactionImage ImageOfSticker(Pixels sticker, Point at, Size refSize)
        {
            return new ReactionImage { Png = sticker.ToPngBase64(), X = at.X, Y = at.Y, W = sticker.Width, H = sticker.Height, RefW = refSize.Width, RefH = refSize.Height };
        }

        private static object CallHidden(object target, string name, params object[] args)
        {
            for (var t = target.GetType(); t != null; t = t.BaseType)
            {
                MethodInfo found = null;
                foreach (var mi in t.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
                {
                    if (mi.Name != name) continue;
                    var parameters = mi.GetParameters();
                    if (parameters.Length != args.Length) continue;
                    bool fits = true;
                    for (int i = 0; i < parameters.Length; i++)
                    {
                        var type = parameters[i].ParameterType;
                        if (type.IsByRef) type = type.GetElementType();
                        if (args[i] == null ? type.IsValueType && Nullable.GetUnderlyingType(type) == null : !type.IsInstanceOfType(args[i])) { fits = false; break; }
                    }
                    if (!fits) continue;
                    Assert(found == null, "mais de um overload compatível do método de teste: " + name);
                    found = mi;
                }
                if (found != null) return found.Invoke(target, args);
            }
            var reactionForm = target as ReactionForm;
            if (reactionForm != null) return CallHidden(reactionForm.Editor, name, args);
            throw new Exception("método não encontrado: " + name);
        }

        private static bool SlotHasFlow(object slot) { return (bool)slot.GetType().GetProperty("HasFlow").GetValue(slot, null); }
        private static string SlotString(object slot, string field) { return (string)slot.GetType().GetField(field).GetValue(slot); }

        // Answers the rehearsal's summary with the button captioned `answer`
        // and returns what it said (labels, and the marks as "[Mark] text").
        private static List<string> AnswerSummary(string answer, Action act, int timeoutMs) { return AnswerSummary(answer, act, timeoutMs, null); }

        // `whileShown`: run as the result is on the screen, before it is answered.
        private static List<string> AnswerSummary(string answer, Action act, int timeoutMs, Action whileShown)
        {
            List<string> said = null;
            var watch = new System.Windows.Forms.Timer { Interval = 20 };
            watch.Tick += delegate
            {
                foreach (Form f in Application.OpenForms)
                {
                    var rf = f as RehearsalResultForm;
                    if (rf == null || !rf.Visible || said != null) continue;
                    said = new List<string>();
                    if (whileShown != null) whileShown();
                    IconButton pick = null;
                    foreach (var c in Tree(rf))
                    {
                        var t = c as TextLabel;
                        if (t != null) said.Add(t.Text);
                        var ml = c as MarksLabel;
                        if (ml != null) said.Add("[" + ml.Mark + "] " + ml.Text);
                        var b = c as IconButton;
                        if (b != null && !string.IsNullOrEmpty(answer) && b.Caption == answer) pick = b;
                    }
                    if (pick != null) ClickControl(pick); else rf.Close();
                    return;
                }
            };
            watch.Start();
            try
            {
                act();
                PumpUntil(delegate { return said != null; }, timeoutMs);
                PumpFor(60);
            }
            finally { watch.Stop(); watch.Dispose(); }
            return said;
        }

        // What the run's first look after `letGo` found: 1 the outlines off
        // the screen, 2 still on it, 0 no look within 3 s. The window's thread
        // waits for that look right after the rehearsal lets the run go, so
        // the look finds what was done before, not what comes after.
        private static int LookAfterLetGo(ScriptedView view, RehearsalOverlay overlay, Action letGo)
        {
            var handle = overlay.Handle;
            int found = 0;
            var looked = new ManualResetEvent(false);
            var hook = typeof(MainForm).GetNestedType("Rehearsal", BindingFlags.NonPublic)
                                       .GetField("RunLetGoForTests", BindingFlags.Static | BindingFlags.NonPublic);
            Assert(hook != null, "o gancho do ensaio para os testes mudou de nome");
            view.BeforeGrab = delegate
            {
                if (Interlocked.CompareExchange(ref found, Native.IsWindowVisible(handle) ? 2 : 1, 0) == 0) looked.Set();
            };
            hook.SetValue(null, (Action)delegate { looked.WaitOne(3000); });
            try { letGo(); }
            finally
            {
                hook.SetValue(null, null);
                view.BeforeGrab = null;
            }
            return Interlocked.CompareExchange(ref found, 0, 0);
        }

        // ---------------- the Fluxos page ----------------

        // 3.3 group, kept through the 3.5.11 workspace: normal page bounds
        // never scroll externally. The flow is chosen in the list of the
        // header and the main macro on the map, both with the list of Trocar;
        // the map has the main macro in the middle of its reactions, the
        // wheel zooms where the mouse is, a drag moves it, Ajustar centres it;
        // the chosen reaction shows in one separately scrollable inspector
        // beside/below the map. Everything saves on the spot: a new flow,
        // the main macro, Repetir, new reactions, their order, Faz and Depois,
        // an edit (the same reaction), Cancelar (nothing), Tirar (after
        // asking), the card of one that saw wrong, what is saved in the
        // photos' window, rename, export and import, the Lixeira. No cut
        // and even margins in each state.
        private static void TestFlowsPage()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            SaveMacro(ClientMacro("Farm PC", 4), "Farm PC");
            string exported = Path.Combine(Settings.Dir, "fluxo-exportado-teste" + FlowLibrary.BundleExtension);
            var opened = new List<string>();
            MainForm.ShowViewerForTests = delegate(RecordingViewer v) { opened.Add(v.Text); return null; };
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    GoTo(form, "fluxos");
                    var page = (FlowsPage)PageOf(form, "fluxos");
                    var picker = PageField<MacroPicker>(page, "_picker");
                    var map = PageField<FlowMap>(page, "_map");
                    var card = PageField<ReactionCard>(page, "_card");
                    MapComplete3515(page);   // 3.5.15: the complete map (the main in the middle of its reactions)
                    Action showRunSettings = delegate
                    {
                        // 3.6: Ajustes, what the panel shows with nothing chosen.
                        if (!PageField<bool>(page, "_detailsOpen")) CallHidden(page, "ToggleDetails");
                        ShowPaneTab3515(page, 0);
                        Assert(PageField<ScrollHost>(page, "_runBody").Visible, "os Ajustes do fluxo não abriram no painel");
                    };
                    Action showDetails = delegate
                    {
                        if (!PageField<bool>(page, "_detailsOpen")) ClickControl(PageField<IconButton>(page, "_detailsToggle"));
                        ShowPaneTab3515(page, 1);
                        PumpFor(20);
                    };
                    Action checkInspectorApart = delegate
                    {
                        var pane = PageField<Card>(page, "_pane");
                        var body = PageField<ScrollHost>(page, "_detailBody");
                        Assert(pane.Visible && body.Visible && body.Parent == pane && pane.ClientRectangle.Contains(body.Bounds),
                               "o editor saiu do painel de detalhes");
                        Assert(!pane.Bounds.IntersectsWith(map.Bounds), "o painel de detalhes cobriu o mapa");
                        if (PageField<bool>(page, "_paneBottom")) Assert(pane.Top >= map.Bottom, "o painel estreito não ficou abaixo do mapa");
                        else Assert(pane.Left >= map.Right, "o painel largo não ficou ao lado do mapa");
                    };
                    Action<string> check = delegate(string label)
                    {
                        PumpFor(30);
                        CheckLayout(form, label);
                        CheckPageMargins(page, label);
                        Equal(0, page.MaxOffset, "a página Fluxos rola (" + label + ")");
                        // Faz and Depois whole (with no width at all, the cut check says nothing).
                        if (card.Visible)
                            foreach (var s in new Control[] { card.ActControl, card.VerbControl })
                                Assert(s.Width > 0 && ((ICutCheck)s).CutReport() == null,
                                       "Faz ou Depois cortado no cartão (" + label + "): " + s.Width + " px, " + (((ICutCheck)s).CutReport() ?? "sem opções à vista"));
                        // A list open over the page ends inside it (the check of cuts leaves it out).
                        if (picker.Visible)
                        {
                            var popup = page.RectangleToClient(picker.RectangleToScreen(picker.ClientRectangle));
                            Assert(popup.Top >= 0 && popup.Bottom <= page.ClientSize.Height,
                                   "a lista aberta passa da vista da página (" + label + "): " + popup + " em " + page.ClientSize);
                        }
                    };
                    check("Fluxos vazia");

                    // A new flow: the list of the main macro opens by itself, and
                    // is used with the keyboard as in Trocar.
                    ClickControl(PageField<Control>(page, "_emptyNew"));
                    PumpFor(80);
                    Equal(0, FlowLibrary.All().Count, "a lista aberta criou um arquivo sem confirmação");
                    Assert(picker.Visible && PageField<string>(page, "_pickerFor") == "new", "o fluxo novo não abriu a lista do macro principal");
                    check("Fluxos com um fluxo novo");
                    PickWithKeys(picker, "Farm PC");
                    var all = FlowLibrary.All();
                    Equal(1, all.Count, "confirmar o macro inicial não criou o fluxo");
                    string path = all[0].Path;
                    Equal("Farm PC.json", Flow.Load(path).Main, "o macro principal não foi salvo na hora");
                    Equal("Farm PC", map.MainName, "o mapa não mostrou o macro principal");
                    Assert(!card.Visible && map.MainSelected, "sem reações, o início deve estar selecionado");
                    showRunSettings();
                    var recordInPane = PageField<IconButton>(page, "_paneRecord");
                    Assert(recordInPane.Visible && recordInPane.Enabled && recordInPane.Caption == "Fotografar uma rodada", "os Ajustes não ofereceram fotografar a primeira rodada");
                    Assert(!PageField<IconButton>(page, "_paneOpen").Visible, "sem fotos da rodada, os Ajustes ofereceram abrir as que não existem");
                    check("Fluxos sem reações");

                    // Até quando lives in Ajustes and still saves at once.
                    Assert(PageField<Segmented>(page, "_loop").Visible, "os Ajustes esconderam Até quando");
                    PageField<Segmented>(page, "_loop").SelectedIndex = 1;
                    Assert(PageField<Stepper>(page, "_minutes").Visible && PageField<Control>(page, "_minutesLine").Visible,
                           "escolher Por um tempo não mostrou os minutos nos Ajustes");
                    PageField<Stepper>(page, "_minutes").Value = 30;
                    var f = Flow.Load(path);
                    Equal("time", f.LoopMode, "Por um tempo não foi salvo");
                    Equal(30, f.MaxMinutes, "os minutos não foram salvos");
                    check("Fluxos com Por um tempo nos Ajustes");
                    showDetails();
                    StringContains(map.MainLoop, "por 30 min", "o mapa não disse o tempo");

                    // Reactions captured in the game (the second way).
                    var size = new Size(640, 360);
                    int made = 0;
                    FlowsPage.EditReactionForTests = delegate(Reaction r)
                    {
                        made++;
                        r.Name = "R" + made;
                        r.Images = new List<ReactionImage> { ImageOfSticker(Sticker(60, 30, made), new Point(40 * made, 50), size) };
                        r.Clicks = new List<ReactionClick> { new ReactionClick { X = 100, Y = 100, DelayAfterMs = 800 } };
                        r.ClickRefW = 640;
                        r.ClickRefH = 360;
                        return r;
                    };
                    for (int i = 0; i < 3; i++) NewLive3515(page);   // from the stage's panel, a photo of the game now
                    f = Flow.Load(path);
                    Equal(3, f.Reactions.Count, "as reações novas não foram salvas");
                    Equal(3, map.Rows.Count, "o mapa não mostrou as 3 reações");
                    check("Fluxos com 3 reações");
                    // The main macro in the middle of its reactions (the row of a new one included).
                    double zoom = map.GridSquare / FlowMap.GridStep;
                    double firstY = map.RowOnScreen(0).Top - (map.RowH - map.PillH) / 2.0 * zoom;
                    double addY = map.AddOnScreen.Bottom + (map.AddRowH - map.AddPillH) / 2.0 * zoom;
                    int mainY = map.CenterOfMain.Y;
                    Assert(Math.Abs(mainY - (firstY + addY) / 2) <= 2,
                           "o principal não ficou no meio das reações (principal em " + mainY + ", reações de " + firstY + " a " + addY + ")");

                    // A click on the map chooses the reaction of the card.
                    ClickMap(map, map.CenterOfRow(2));
                    Equal(f.Reactions[2].Id, PageField<string>(page, "_selectReaction"), "o clique no mapa não escolheu a reação");
                    Equal("R3", PaneTitle3515(card), "o cartão não mostrou a reação escolhida");
                    // ↑ in the stage's list: the order is the priority.
                    RaiseLook36(page, "", f.Reactions[2].Id);
                    Equal("R3", Flow.Load(path).Reactions[1].Name, "↑ não subiu a reação (a ordem é a prioridade)");
                    Equal("R3", map.Rows[1].Name, "o mapa não seguiu a ordem nova");
                    ClickMap(map, map.CenterOfRow(1));
                    // Read succeeds, but Windows cannot replace this open file.
                    // The card must recover before navigating to another stage.
                    var savedChoice = Flow.Load(path).Reactions[1];
                    int savedThen = card.VerbControl.SelectedIndex;
                    using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        card.ActControl.SelectedIndex = 2;
                        Equal(0, card.ActControl.SelectedIndex, "Só olhar ficou destacado após recusa do salvamento");
                        StringContains(page.MessageText, "Não consegui salvar", "o cartão apagou o aviso");
                        ChooseThen36(card, "restart");
                        Equal(savedThen, card.VerbControl.SelectedIndex, "Depois ficou diferente do arquivo após a recusa");
                        Equal("continue", card.ThenNow, "o destino do Depois ficou diferente do arquivo após a recusa");
                        CallHidden(page, "ChangeMinScore", savedChoice.MinScore == 90 ? 95 : 90);
                        StringContains(card.ScoreCaption, savedChoice.MinScore + "%", "precisão recusada continuou visível");
                    }
                    var unchanged = Flow.Load(path).FindReaction(savedChoice.Id);
                    Assert(unchanged.Act == "clicks" && unchanged.Then == savedChoice.Then && unchanged.MinScore == savedChoice.MinScore,
                        "o arquivo reaberto divergiu dos controles restaurados");
                    // Faz and Depois, right on the card.
                    ChooseThen36(card, "restart");
                    Equal("restart", Flow.Load(path).Reactions[1].Then, "Depois: do começo não foi salvo");
                    card.ActControl.SelectedIndex = 2;
                    Equal("none", Flow.Load(path).Reactions[1].Act, "Faz: nada não foi salvo");
                    // Rodar um macro: which one, in the list of Trocar; the list
                    // closed without a choice changes nothing.
                    card.ActControl.SelectedIndex = 1;
                    PumpFor(30);
                    Assert(picker.Visible && PageField<string>(page, "_pickerFor") == "macro", "Rodar um macro não abriu a lista dos macros");
                    check("Fluxos com a lista de Rodar um macro aberta, com o cartão inteiro em cima");
                    Key(picker, Keys.Escape, false);
                    Assert(!picker.Visible, "Esc não fechou a lista dos macros");
                    Equal(2, card.ActControl.SelectedIndex, "fechada a lista sem escolha, o cartão ficou em Rodar um macro");
                    Equal("none", Flow.Load(path).Reactions[1].Act, "fechar a lista sem escolher mudou a reação");
                    // The same with the mouse, as a person does it (3.4.5): the selector
                    // took the focus back after the choice, and the list closed as it opened.
                    Press345(card.ActControl, CellCenter345(card.ActControl, 1));
                    PumpFor(80);
                    Assert(picker.Visible && PageField<string>(page, "_pickerFor") == "macro" && picker.ContainsFocus,
                           "Rodar um macro, clicado com o mouse no cartão, não deixou a lista dos macros aberta (aberta: " + picker.Visible + ", com o foco: " + picker.ContainsFocus + ")");
                    check("Fluxos com a lista de Rodar um macro aberta pelo mouse");
                    Key(picker, Keys.Escape, false);
                    Assert(!picker.Visible, "Esc não fechou a lista aberta pelo mouse");
                    Equal(2, card.ActControl.SelectedIndex, "fechada a lista aberta pelo mouse, o cartão ficou em Rodar um macro");
                    Equal("none", Flow.Load(path).Reactions[1].Act, "a lista aberta pelo mouse e fechada sem escolha mudou a reação");
                    // On a low page (as at 125% on a screen 768 high) the list opens
                    // higher: it ends above the page's foot.
                    int tallPage = page.Height;
                    bool lowEnough = false;
                    foreach (int low in new[] { 470, 420, 380, 340, 300, 260, 240 })   // 3.5.15: one header row, the page fits lower
                    {
                        page.Height = page.LogicalToDeviceUnits(low);
                        page.Relayout();
                        PumpFor(30);
                        card.ActControl.SelectedIndex = 1;
                        PumpFor(30);
                        Assert(picker.Visible && PageField<string>(page, "_pickerFor") == "macro", "na página baixa, Rodar um macro não abriu a lista");
                        int foot = page.ClientSize.Height - page.LogicalToDeviceUnits(6);
                        // The negative boundary is a scrollable content area
                        // larger than the visible page. A focused popup may
                        // already scroll/reposition itself, so a hypothetical
                        // pre-containment top is no longer an observable value.
                        lowEnough = page.Content.Height > page.ClientSize.Height;
                        var popup = page.RectangleToClient(picker.RectangleToScreen(picker.ClientRectangle));
                        Assert(popup.Top >= 0 && popup.Bottom <= foot, "a lista de Rodar um macro passou da vista da página baixa (" + popup + " em " + page.ClientSize + ")");
                        Key(picker, Keys.Escape, false);
                        PumpFor(20);
                        if (lowEnough) break;
                    }
                    Assert(lowEnough, "nenhuma página baixa teve conteúdo maior que a vista (a prova da fronteira rolável não valeria)");
                    page.Height = tallPage;
                    page.Relayout();
                    PumpFor(30);
                    Equal("none", Flow.Load(path).Reactions[1].Act, "a lista na página baixa mudou a reação");
                    card.ActControl.SelectedIndex = 1;
                    PumpFor(30);
                    PickWithKeys(picker, "Farm PC");
                    f = Flow.Load(path);
                    Equal("macro", f.Reactions[1].Act, "Rodar um macro não foi salvo");
                    Equal("Farm PC.json", f.Reactions[1].Macro, "o macro da reação não foi salvo");
                    StringContains(card.SayText, "Farm PC", "a explicação da ação não disse qual macro ela roda");
                    Equal("Farm PC, uma vez", card.ActMacroCaption, "o cartão perdeu o nome do macro escolhido");
                    // Mais opções: the same reaction comes back, Cancelar changes nothing.
                    string id = f.Reactions[1].Id;
                    FlowsPage.EditReactionForTests = delegate(Reaction r) { r.Then = "stop"; return r; };
                    ClickControl(card.AdvancedButton);
                    f = Flow.Load(path);
                    Equal(id, f.Reactions[1].Id, "editar trocou a reação por outra");
                    Equal("stop", f.Reactions[1].Then, "Mais opções não salvou");
                    Assert(map.Rows[1].Stops, "o mapa não marcou a que para o fluxo");
                    FlowsPage.EditReactionForTests = delegate(Reaction r) { r.Then = "continue"; return null; };
                    ClickControl(card.AdvancedButton);
                    Equal("stop", Flow.Load(path).Reactions[1].Then, "Cancelar mudou a reação");
                    // Tirar esta reação asks first.
                    var asked = Answering("Tirar a reação", delegate { ChooseCard3515(card, "more", "remove"); });
                    Assert(asked != null, "Tirar não perguntou antes");
                    Equal(2, Flow.Load(path).Reactions.Count, "Tirar não tirou a reação");
                    Equal(2, map.Rows.Count, "o mapa não tirou a reação");

                    // A new name typed and, without Enter, Depois changed on the card:
                    // the name ends first, the change goes to the renamed flow, and
                    // the page shows it (it once said "Arquivo ilegível").
                    ChoosePage3515(page, "flow", "rename");
                    PageField<TextField>(page, "_txtName").Text = "Farm renomeado";
                    ChooseThen36(card, "restart");
                    string renamedEarly = FlowLibrary.PathFor("Farm renomeado");
                    Assert(File.Exists(renamedEarly) && !File.Exists(path), "o nome digitado não foi confirmado antes da mudança do cartão");
                    Equal("restart", Flow.Load(renamedEarly).Reactions[1].Then, "a mudança do cartão não foi para o fluxo renomeado");
                    Equal("Farm renomeado", PageField<string>(page, "_flowName"), "a página não mostrou o fluxo renomeado");
                    Assert(!page.StateLine.Words.Contains("ilegível"), "a página disse que o fluxo renomeado é ilegível: " + page.StateLine.Words);
                    StringContains(page.StateLine.Words, "1 etapa, 2 reações", "a página não disse o que o fluxo renomeado tem");
                    path = renamedEarly;

                    // Seen wrong in a test: the card says so, with what it was
                    // confused with and that picture; the map marks both.
                    f = Flow.Load(path);
                    f.Reactions[1].MarkChecked(false, "Confundiu com a tela das 14:32 (84% parecida). Você disse que não era, e ela ficou desligada no resto do teste.");
                    f.Reactions[1].BadImage = Sticker(80, 40, 9).ToPngBase64();
                    f.Reactions[0].MarkChecked(true, "Apareceu 2 vezes.");
                    f.LastRehearsal = "24/09 14:32";
                    FlowLibrary.SaveOver(f, path);
                    page.OpenOn(path, f.Reactions[1].Id, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    Equal("viu errado no último teste", card.MarkText, "o cartão não disse que ela viu errado");
                    StringContains(card.MarkTip, "Último teste: 24/09 14:32", "o cartão perdeu a data do último teste");
                    StringContains(card.NoteText, "Confundiu com a tela das 14:32 (84% parecida).", "o cartão não disse com o que ela se confundiu");
                    Assert(!card.NoteText.Contains("resto do teste"), "o cartão repetiu o que só valia durante o teste: " + card.NoteText);
                    Assert(PageField<Control>(card, "_badPic").Visible, "o cartão não mostrou a imagem da confusão");
                    Equal(RowMark.Warn, map.Rows[1].Mark, "o mapa não marcou a que viu errado");
                    Equal(RowMark.Ok, map.Rows[0].Mark, "o mapa não marcou a conferida");
                    StringContains(page.StateLine.Words, "Tela do PC · Jogo de teste · 1 etapa, 2 reações · termina depois de 30 min", "o alto da página não disse o que é o fluxo");
                    check("Fluxos com uma reação que viu errado");
                    // A longer sentence makes the card taller: nothing cut, and the page still does not scroll.
                    int fullHeight = card.Height;   // 3.5.15: before the longer sentence
                    f = Flow.Load(path);
                    f.Reactions[1].MarkChecked(false, "Confundiu com a tela do fim da fase, a do boss derrotado com o baú aberto no meio e a barra de energia no alto, 84% parecida");
                    FlowLibrary.SaveOver(f, path);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    Assert(card.Height > fullHeight, "a frase longa não fez o cartão crescer (" + card.Height + " px)");
                    check("Fluxos com uma frase longa no cartão");
                    // On a small screen the same full editor scrolls in its own
                    // bounded area; no overlay hides the map or the selected item.
                    CallHidden(page, "Tell", "Uma mensagem de duas linhas, para a página ficar sem espaço: o cartão inteiro e o mapa não cabem mais juntos numa tela pequena como esta.");
                    int normalH = page.Height;
                    page.Height = page.LogicalToDeviceUnits(510);
                    page.Relayout();
                    PumpFor(30);
                    var detailBody = PageField<ScrollHost>(page, "_detailBody");
                    Assert(detailBody.MaxOffset > 0, "sem espaço, o editor não ofereceu rolagem própria");
                    checkInspectorApart();
                    Assert(map.Height >= map.LogicalToDeviceUnits(120), "sem espaço, o mapa ficou com " + map.Height + " px");
                    check("Fluxos numa tela baixa, com mensagem");
                    page.Height = normalH;
                    page.Relayout();
                    PumpFor(30);

                    CallHidden(page, "Tell", (string)null);

                    // The map's view: the wheel zooms where the mouse is (that point
                    // stays put), a drag moves it, Ajustar centres it again.
                    // Selection/layout no longer silently reset the view. Start
                    // this round trip explicitly fitted at the current bounds.
                    map.Fit(); map.Refresh();
                    int before = map.ZoomPercent;
                    var at = map.CenterOfRow(0);
                    var onScreen = map.PointToScreen(at);
                    SendMessage(map.Handle, 0x020A /* WM_MOUSEWHEEL */, (IntPtr)(120 << 16), (IntPtr)((onScreen.Y << 16) | (onScreen.X & 0xFFFF)));
                    PumpFor(30);
                    Assert(map.ZoomPercent > before && map.OwnView, "a roda do mouse não deu zoom (" + before + "% → " + map.ZoomPercent + "%)");
                    var after = map.CenterOfRow(0);
                    Assert(Math.Abs(after.X - at.X) <= 1 && Math.Abs(after.Y - at.Y) <= 1, "o zoom não ficou no ponto do mouse (" + at + " → " + after + ")");
                    var empty = new Point(map.Width - 20, map.Height - 12);
                    var moved = new Point(empty.X - 40, empty.Y - 30);
                    SendMessage(map.Handle, 0x0201 /* WM_LBUTTONDOWN */, (IntPtr)1, (IntPtr)((empty.Y << 16) | (empty.X & 0xFFFF)));
                    SendMessage(map.Handle, 0x0200 /* WM_MOUSEMOVE */, (IntPtr)1, (IntPtr)((moved.Y << 16) | (moved.X & 0xFFFF)));
                    SendMessage(map.Handle, 0x0202 /* WM_LBUTTONUP */, IntPtr.Zero, (IntPtr)((moved.Y << 16) | (moved.X & 0xFFFF)));
                    PumpFor(30);
                    var dragged = map.CenterOfRow(0);
                    Assert(Math.Abs(dragged.X - (after.X - 40)) <= 1 && Math.Abs(dragged.Y - (after.Y - 30)) <= 1,
                           "arrastar não moveu o mapa (" + after + " → " + dragged + ")");
                    ClickMap(map, map.CenterOfFit);
                    Assert(!map.OwnView && map.ZoomPercent == before, "Ajustar não voltou ao mapa centralizado (" + map.ZoomPercent + "%)");
                    Assert(map.CenterOfRow(0) == at, "Ajustar não pôs o mapa de volta no lugar (" + map.CenterOfRow(0) + ", era " + at + ")");

                    // With a round's photos: the map's foot has them, and Abrir,
                    // Escolher nas fotos da rodada and the new reaction on the map
                    // open them. The reaction cut from one shows it around the cut.
                    var rec = MakeRecordingAt(DateTime.Now.AddMinutes(-5), 131);
                    var photo = new Size(rec.Shots[0].W, rec.Shots[0].H);
                    f = Flow.Load(path);
                    f.Recording = rec.Id;
                    f.Reactions[0].Images = new List<ReactionImage> { ImageOfSticker(Sticker(20, 10, 3), new Point(8, 8), photo) };
                    f.Reactions[0].SourceRecording = rec.Id;
                    f.Reactions[0].SourceMs = 1000;
                    FlowLibrary.SaveOver(f, path);
                    page.OpenOn(path, f.Reactions[0].Id, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    Assert(!PageField<Control>(page, "_record").Visible, "com gravação, o cabeçalho ofereceu gravar a primeira rodada");
                    Assert(PageField<RoundRecording>(page, "_rec") != null, "a página não carregou a gravação");
                    Assert(PageField<IconButton>(page, "_recButton").Visible, "o mapa não mostrou as fotos da rodada");
                    Equal("Abrir as fotos da rodada", PageField<IconButton>(page, "_recButton").AccessibleName, "o botão das fotos, no mapa, não disse o que abre");
                    StringContains(map.AddNote, "de " + MainForm.TakeClock(rec.DurationMs), "o mapa não disse a duração da rodada fotografada");
                    Assert(card.Preview.FromRecording, "o cartão não mostrou a foto da gravação em volta do recorte");
                    Equal(MainForm.TakeClock(1000) + " da rodada", card.Preview.Tag2, "o cartão não disse em que ponto da rodada ela foi recortada");
                    StringContains(MenuText3515(OpenCardMenu3515(card, "image")), "pick=Escolher nas fotos da rodada", "com fotos da rodada, Trocar foto não ofereceu escolher nelas");
                    card.MenuShown.Close();
                    Equal("Nova reação", map.AddText, "o mapa não ofereceu a nova reação");
                    // 3.3.1: the card on the map shows the whole screen it came from, and which photo.
                    Equal("foto de " + MainForm.TakeClock(1000), map.Rows[0].From, "o mapa não disse de que foto da gravação a reação veio");
                    Assert(map.Rows[0].Frame != null, "o mapa não mostrou a tela inteira de onde a reação veio");
                    check("Fluxos com gravação");
                    // With them, another round can be photographed (asked first: the
                    // ones here are replaced).
                    showRunSettings();
                    Assert(recordInPane.Visible && recordInPane.Enabled && recordInPane.Caption == "Fotografar outra", "com fotos, os Ajustes não ofereceram fotografar outra rodada");
                    var again = Answering("Cancelar", delegate { ClickControl(recordInPane); });
                    Assert(again != null, "Fotografar outra rodada não perguntou antes");
                    StringContains(string.Join(" ", again), "Este fluxo já tem fotos", "Fotografar outra rodada não disse que as fotos daqui são trocadas");
                    var openInPane = PageField<IconButton>(page, "_paneOpen");
                    Assert(openInPane.Visible && openInPane.Enabled, "os Ajustes não ofereceram abrir as fotos da rodada");
                    ClickControl(openInPane);
                    Equal(1, opened.Count, "Abrir não abriu as fotos da rodada");
                    Assert(SettingsShown36(page) && PageField<string>(page, "_selectReaction") == null, "fechar as fotos abertas nos Ajustes escolheu uma reação");
                    showDetails();
                    ClickControl(PageField<IconButton>(page, "_recButton"));
                    Equal(2, opened.Count, "o botão das fotos, no mapa, não abriu as fotos da rodada");
                    Equal(f.Reactions[0].Id, PageField<string>(page, "_selectReaction"), "fechar as fotos da rodada trocou a reação escolhida");
                    ChooseCard3515(card, "image", "pick");
                    Equal(3, opened.Count, "Escolher nas fotos da rodada não abriu as fotos");
                    // What is saved there shows at once, chosen, on this page.
                    bool liveOffered = false;
                    MainForm.ShowViewerForTests = delegate(RecordingViewer v)
                    {
                        opened.Add(v.Text);
                        liveOffered = v.LiveShown;
                        var g = Flow.Load(path);
                        var cut = new Reaction { Name = "Da gravação", Act = "none", SourceRecording = rec.Id, SourceMs = 0 };
                        cut.Images.Add(ImageOfSticker(Sticker(20, 10, 4), new Point(30, 20), photo));
                        g.Reactions.Add(cut);
                        FlowLibrary.SaveOver(g, path);
                        return cut.Id;
                    };
                    // (3.6: straight on the photos; one of the game now is a button there.)
                    ClickMap(map, map.CenterOfAdd);
                    Equal(4, opened.Count, "a nova reação do mapa não abriu as fotos da rodada");
                    Assert(liveOffered, "a nova reação do mapa não ofereceu tirar uma foto do jogo agora");
                    Equal(3, map.Rows.Count, "a reação salva nas fotos da rodada não apareceu no mapa");
                    Equal("Da gravação", PaneTitle3515(card), "a reação salva nas fotos da rodada não ficou escolhida");
                    Equal(MainForm.TakeClock(0) + " da rodada", card.Preview.Tag2, "o cartão da reação nova não mostrou a foto da rodada");
                    StringContains(page.MessageText, "Reação salva", "a página não disse que a reação foi salva");
                    Assert(PageField<Control>(page, "_msg").Visible, "o aviso de reação salva ficou escondido");
                    MainForm.ShowViewerForTests = delegate(RecordingViewer v) { opened.Add(v.Text); return null; };

                    // By keyboard: ↓ and ↑ choose the reaction (the card follows), Home
                    // is the main macro (Enter opens its list, Esc gives the keyboard
                    // back to the map), End is the new row (Enter opens the photos).
                    map.Focus();
                    PumpFor(30);
                    Key(map, Keys.Home, false);
                    Equal(-1, map.KeyboardCursor, "Home no mapa não foi para o macro principal");
                    Key(map, Keys.Down, false);
                    Equal(map.Rows[0].Id, PageField<string>(page, "_selectReaction"), "↓ no mapa não escolheu a primeira reação");
                    Equal(map.Rows[0].Name, PaneTitle3515(card), "o cartão não seguiu o teclado");
                    Key(map, Keys.Down, false);
                    Equal(map.Rows[1].Id, PageField<string>(page, "_selectReaction"), "↓ não andou para a segunda reação");
                    Key(map, Keys.Up, false);
                    Key(map, Keys.Up, false);
                    Equal(-1, map.KeyboardCursor, "↑ antes da primeira reação não foi para o macro principal");
                    // Enter selects the main's details (Trocar opens its list);
                    // Esc returns the keyboard to the same editor. Selecting
                    // the main again never folds details without the explicit button.
                    var mainCard = PageField<NodeCard>(page, "_nodeCard");
                    Key(map, Keys.Enter, false);
                    Assert(OwnVisibleState(mainCard) && mainCard.ForMain && !picker.Visible, "Enter no macro principal não abriu o cartão dele");
                    ClickControl(mainCard.MacroButton);   // 3.5.15: the macro's field is its Trocar
                    Assert(picker.Visible && PageField<string>(page, "_pickerFor") == "main", "Trocar o macro, no cartão do principal, não abriu a lista dele");
                    Key(picker, Keys.Escape, false);
                    Assert(!picker.Visible && mainCard.ContainsFocus, "fechada a lista, o teclado não voltou para o cartão do principal");
                    map.Focus();
                    PumpFor(30);
                    Key(map, Keys.Home, false);
                    Key(map, Keys.Enter, false);
                    Assert(mainCard.Visible && mainCard.ForMain && map.Focused && PageField<bool>(page, "_detailsOpen"),
                           "Enter no principal alterou o estado dos detalhes ou perdeu o foco do mapa");
                    Key(map, Keys.End, false);
                    Equal(-2, map.KeyboardCursor, "End no mapa não foi para a nova reação");
                    Key(map, Keys.Enter, false);
                    Equal(5, opened.Count, "Enter na nova reação não abriu as fotos da rodada");

                    // The photos gone (by hand, by the cleanup) while the page still
                    // showed them: Abrir says so on the page, and the page drops them;
                    // the reaction cut from one says where its picture came from.
                    RoundRecordings.Delete(rec.Id);
                    Assert(!RoundRecordings.Exists(rec.Id), "não consegui apagar a gravação do teste");
                    showRunSettings();
                    Assert(openInPane.Visible && openInPane.Enabled, "a prova perdeu o Abrir mostrado antes de detectar a gravação apagada");
                    ClickControl(openInPane);
                    StringContains(page.MessageText, "não tem fotos de uma rodada", "sem as fotos, Abrir não disse nada na página");
                    Assert(PageField<Control>(page, "_msg").Visible, "o aviso de que não há fotos ficou escondido");
                    Assert(!PageField<Control>(page, "_recButton").Visible, "o mapa continuou mostrando a gravação apagada");   // 3.5.15: the recording's chip
                    Assert(!openInPane.Visible, "os Ajustes continuaram oferecendo abrir as fotos apagadas");
                    Equal(5, opened.Count, "sem as fotos, alguma janela abriu");
                    showDetails();
                    int fromRecording = map.Rows.FindIndex(x => x.Name == "Da gravação");
                    ClickMap(map, map.CenterOfRow(fromRecording));
                    Equal("só o recorte ficou guardado", card.Preview.Tag2, "a reação de uma rodada que não está mais aqui disse que foi tirada do jogo");
                    Equal("de uma rodada anterior", map.Rows[fromRecording].From, "o mapa disse que a reação de uma rodada que não está mais aqui foi capturada no jogo");
                    // "Mais uma foto" on one that got the most photos meanwhile (another
                    // window): said, and still said after the page was read again.
                    FlowsPage.CaptureForTests = delegate(CaptureRequest req) { return new CaptureResult { Frame = Backdrop(640, 360, 21), Cut = new Rectangle(100, 100, 60, 30) }; };
                    var filled = Flow.Load(path);
                    var full = filled.Reactions[fromRecording];
                    while (full.Images.Count < Flow.MaxImagesPerReaction) full.Images.Add(ImageOfSticker(Sticker(60, 30, 40 + full.Images.Count), new Point(10, 10), new Size(640, 360)));
                    FlowLibrary.SaveOver(filled, path);
                    ChooseCard3515(card, "image", "more");
                    StringContains(page.MessageText, "já tem " + Flow.MaxImagesPerReaction + " fotos", "o aviso de fotos demais sumiu ao ler a página de novo");
                    Assert(PageField<Control>(page, "_msg").Visible, "o aviso de fotos demais ficou escondido");
                    FlowsPage.CaptureForTests = null;

                    // Many reactions use the same full, separately scrollable
                    // editor. Only the explicit toggle folds its details.
                    FlowsPage.EditReactionForTests = delegate(Reaction r)
                    {
                        made++;
                        r.Name = "R" + made;
                        r.Images = new List<ReactionImage> { ImageOfSticker(Sticker(60, 30, made), new Point(10 * made, 50), size) };
                        r.Act = "none";
                        return r;
                    };
                    for (int i = 0; i < 4; i++) NewLive3515(page);
                    Equal(7, Flow.Load(path).Reactions.Count, "as reações a mais não foram salvas");

                    check("Fluxos com 7 reações");
                    ClickMap(map, map.CenterOfRow(5));
                    Assert(card.Visible, "o clique no mapa não manteve o editor único no painel");
                    Equal(map.Rows[5].Name, PaneTitle3515(card), "o editor aberto não é o da reação clicada");
                    checkInspectorApart();
                    check("Fluxos com os detalhes no painel, sem cobrir o mapa");
                    ClickControl(PageField<IconButton>(page, "_detailsToggle"));
                    Assert(!card.Visible && !PageField<ScrollHost>(page, "_detailBody").Visible, "recolher não fechou os detalhes");
                    // (3.6: the old map keeps clear of the buttons at its foot, and of nothing else.)
                    int footTop = PageField<Control>(page, "_tools").Top;
                    Assert(map.Height - map.CoveredBelow <= footTop && footTop - (map.Height - map.CoveredBelow) <= page.LogicalToDeviceUnits(8),
                           "fechados os detalhes, o mapa ainda reservava uma sobreposição: " + map.CoveredBelow + " px de " + map.Height + ", com os botões em " + footTop);
                    ClickMap(map, map.CenterOfRow(1));
                    Assert(!card.Visible && !PageField<bool>(page, "_detailsOpen"), "o clique no mapa reabriu os detalhes recolhidos");
                    Equal(map.Rows[1].Id, PageField<string>(page, "_selectReaction"), "com detalhes recolhidos, o clique não selecionou a reação");
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    Assert(!card.Visible && !PageField<bool>(page, "_detailsOpen"), "voltar ao mesmo fluxo reabriu os detalhes sozinho");
                    // Up to 12: then no other can be added, and the map says why.
                    for (int i = 0; i < 5; i++) NewLive3515(page);
                    Equal(Flow.MaxReactions, Flow.Load(path).Reactions.Count, "as reações até o máximo não foram salvas");
                    CallHidden(page, "ChooseMain"); PumpFor(20);
                    Assert(!PageField<NodeCard>(page, "_nodeCard").CanAdd && !map.AddEnabled, "com " + Flow.MaxReactions + " reações, ainda dava para adicionar outra");
                    StringContains(map.AddText, "Máximo de " + Flow.MaxReactions, "o mapa não disse que chegou ao máximo");
                    check("Fluxos com " + Flow.MaxReactions + " reações");

                    // Rename.
                    ChoosePage3515(page, "flow", "rename");
                    PageField<TextField>(page, "_txtName").Text = "Farm com eventos";
                    CallHidden(page, "EndRename", true);
                    string renamed = FlowLibrary.PathFor("Farm com eventos");
                    Assert(File.Exists(renamed) && !File.Exists(path), "renomear não trocou o arquivo do fluxo");
                    Equal("Farm com eventos", Flow.Load(renamed).Name, "o nome dentro do arquivo não mudou");
                    Equal("Farm com eventos", PageField<FlowTitle>(page, "_title").FlowName, "o seletor do alto não mostrou o nome novo");   // 3.5.15: the title is the selector

                    // Export: the flow and its macros, never the recording of this PC.
                    FlowsPage.ExportPathForTests = delegate { return exported; };
                    Answering("Cancelar", delegate { ClickFlowOptionWorkspace(page, "export"); });
                    Assert(!File.Exists(exported), "cancelar a confirmação de imagens criou um arquivo");
                    Answering("Exportar", delegate { ClickFlowOptionWorkspace(page, "export"); });
                    Assert(File.Exists(exported), "Exportar não gravou o arquivo");
                    string bundle = File.ReadAllText(exported);
                    StringContains(bundle, "MacroTouchFluxo", "o arquivo exportado não é um fluxo");
                    StringContains(bundle, "Farm PC.json", "o arquivo exportado não levou o macro principal");
                    Assert(!bundle.Contains(rec.Id), "o arquivo exportado levou a gravação deste PC");
                    check("Fluxos com o aviso de exportado");

                    // Import, from the list of the header (its foot).
                    int macrosBefore = MacroLibrary.All().Count;
                    FlowsPage.ImportPathForTests = delegate { return exported; };
                    ClickControl(PageField<Control>(page, "_title"));
                    Assert(picker.Visible && PageField<string>(page, "_pickerFor") == "flows", "o seletor do alto não abriu a lista de fluxos");
                    check("Fluxos com a lista de fluxos aberta");
                    Key(picker, Keys.End, false);
                    Equal("biblioteca", picker.KeyboardItem, "End não foi para Importar, no pé da lista");
                    Key(picker, Keys.Enter, false);
                    PumpFor(30);
                    Equal(2, FlowLibrary.All().Count, "Importar não trouxe o fluxo");
                    Equal(macrosBefore, MacroLibrary.All().Count, "Importar duplicou um macro igual ao que já estava aqui");
                    var imported = Flow.Load(FlowLibrary.PathFor("Farm com eventos 2"));
                    foreach (var r in imported.Reactions) Assert(!r.IsChecked && !r.IsBad, "o fluxo importado veio com as marcas do ensaio de outro computador");
                    Equal("", imported.Recording, "o fluxo importado veio com uma gravação");
                    Equal("Farm com eventos 2", PageField<string>(page, "_flowName"), "a página não abriu o fluxo importado");
                    // The list of the header opens another flow.
                    ClickControl(PageField<Control>(page, "_title"));
                    PickWithKeys(picker, "Farm com eventos");
                    Equal("Farm com eventos", PageField<string>(page, "_flowName"), "a lista de fluxos não abriu o escolhido");

                    // Para a Lixeira asks first.
                    asked = Answering("Mandar para a Lixeira", delegate { ClickFlowOptionWorkspace(page, "trash"); });
                    Assert(asked != null, "Para a Lixeira não perguntou antes");
                    Equal(1, FlowLibrary.All().Count, "Para a Lixeira não tirou o fluxo da lista");
                    Equal(1, Directory.GetFiles(FlowLibrary.TrashDir, "*.json").Length, "o fluxo não foi para Fluxos\\Lixeira");
                    // Novo fluxo in the header: the list of the main macro opens by itself too.
                    ClickControl(PageField<Control>(page, "_new"));
                    PumpFor(80);
                    Equal(1, FlowLibrary.All().Count, "Novo fluxo, no alto, criou um arquivo antes da confirmação");
                    Assert(picker.Visible && PageField<string>(page, "_pickerFor") == "new", "Novo fluxo, no alto, não abriu a lista do macro principal");
                    Key(picker, Keys.Escape, false);
                    Assert(!picker.Visible, "Esc não fechou a lista do macro principal");
                    Equal(1, FlowLibrary.All().Count, "Esc deixou um fluxo vazio no disco");
                    Assert(!map.MainMissing, "Esc trocou o fluxo que já estava aberto");
                    check("Fluxos após cancelar um fluxo novo");
                    GoTo(form, "controle");
                    form.Hide();
                }
            }
            finally
            {
                MainForm.ShowViewerForTests = null;
                FlowsPage.CaptureForTests = null;
                FlowsPage.EditReactionForTests = null;
                FlowsPage.ExportPathForTests = null;
                FlowsPage.ImportPathForTests = null;
                FreshFlows();
                FreshRecordingsDir();
                DeleteMacros("Farm PC");
                if (File.Exists(exported)) File.Delete(exported);
                ResetFormState();
            }
        }

        // Walks the list with ↓ to the row of `name` and chooses it with Enter.
        // 3.5.19: a flow holds its macros; a shut one met on the way is
        // opened with →, as a person looking for the macro would.
        private static void PickWithKeys(MacroPicker picker, string name)
        {
            for (int i = 0; i < 80 && picker.KeyboardItem != name; i++)
            {
                int at = picker.KeyboardCursor;
                var shown = picker.ShownForTests;
                if (at >= 0 && at < shown.Count && shown[at].Contains(" ›")) Key(picker, Keys.Right, false);
                string was = picker.KeyboardItem;
                Key(picker, Keys.Down, false);
                if (picker.KeyboardItem == was) break;   // the end of the list
            }
            Equal(name, picker.KeyboardItem, "a lista não tem " + name);
            Key(picker, Keys.Enter, false);
            Assert(!picker.Visible, "Enter não fechou a lista");
        }

        // A click where the map draws something now (its own pixels).
        private static void ClickMap(FlowMap map, Point at)
        {
            var lp = (IntPtr)((at.Y << 16) | (at.X & 0xFFFF));
            SendMessage(map.Handle, 0x0201 /* WM_LBUTTONDOWN */, (IntPtr)1, lp);
            SendMessage(map.Handle, 0x0202 /* WM_LBUTTONUP */, IntPtr.Zero, lp);
            PumpFor(30);
        }

        // ---------------- a reaction's window ----------------

        // Capture asks for the clicks when it clicks, and a new capture brings
        // back the cut and the clicks there were (scaled from the size they
        // were taken on); Testar agora finds it on the screen of now; what OK
        // keeps is what was chosen. No text is cut in any state.
        private static void TestReactionWindow()
        {
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            var frame = Backdrop(640, 360, 3);
            var sticker = Sticker(70, 34, 4);
            Paste(frame, sticker, new Point(200, 120));
            var luta = SaveMacro(ClientMacro("Luta teste", 3), "Luta teste");
            try
            {
                var macros = new List<LibraryEntry> { new LibraryEntry { Name = "Luta teste", Path = luta, Target = "desktop", Steps = 3, AppName = "Jogo" } };
                int captures = 0;
                CaptureRequest asked = null;
                CaptureFunc capture = delegate(CaptureRequest req, out string why)
                {
                    why = null;
                    captures++;
                    asked = req;
                    return new CaptureResult { Frame = frame, Cut = new Rectangle(200, 120, 70, 34), Clicks = new List<Point> { new Point(230, 200), new Point(300, 210) } };
                };
                var view = new ScriptedView(frame);
                int slow = 0;
                IGameView slowView = new DelayedView(view, delegate { return slow; });
                ViewFunc viewOf = delegate(out string why) { why = null; return slowView; };
                var r = new Reaction { Name = "Recompensa com um nome comprido para caber" };
                using (var f = new ReactionForm(theme, settings, 3, r, macros, capture, viewOf))
                {
                    f.Opacity = 0;
                    f.Show();
                    Application.DoEvents();
                    CheckLayout(f, "reação sem imagem");
                    ClickControl(PageField<Control>(f, "_grab"));
                    Equal(1, captures, "Capturar no jogo não abriu a captura");
                    Assert(asked.WantClicks && asked.NeedClicks, "com Fazer = Clicar, a captura não pediu os cliques");
                    ClickControl(PageField<Control>(f, "_test"));
                    var result = PageField<TextLabel>(f, "_result");
                    Func<bool> found = delegate { return result.Text.StartsWith("Imagem encontrada", StringComparison.Ordinal) && result.Text.Contains("100%"); };
                    Assert(PumpUntil(found, 3000), "Testar agora não achou a imagem na tela de agora: " + result.Text);
                    CheckLayout(f, "reação com imagem");
                    // A slow picture (the emulator's, over ADB) never holds the window.
                    slow = 700;
                    var clock = Stopwatch.StartNew();
                    ClickControl(PageField<Control>(f, "_test"));
                    long held = clock.ElapsedMilliseconds;
                    Assert(held < 300, "Testar agora segurou a janela " + held + " ms esperando a imagem do jogo");
                    Assert(!found(), "o novo teste manteve na tela o resultado anterior");
                    Assert(PumpUntil(found, 4000), "com a imagem lenta, Testar agora não respondeu: " + result.Text);
                    slow = 0;
                    ClickControl(PageField<Control>(f, "_grab"));
                    Equal(new Rectangle(200, 120, 70, 34), asked.StartCut, "capturar de novo não trouxe o recorte de antes");
                    Equal(new Size(640, 360), asked.StartRef, "o recorte de antes não disse em que tamanho foi feito");
                    Assert(asked.StartClicks != null && asked.StartClicks.Count == 2, "capturar de novo não trouxe os cliques de antes");
                    PageField<Segmented>(f, "_do").SelectedIndex = 1;
                    CheckLayout(f, "reação que roda um macro");
                    PageField<Dropdown>(f, "_macro").SelectedIndex = 1;
                    // 3.5: Depois is a box whose choices depend on where the reaction lives.
                    PageField<Dropdown>(f, "_then").SelectedIndex = f.ThenValues.IndexOf("stop");
                    PageField<Segmented>(f, "_where").SelectedIndex = 1;
                    PageField<Stepper>(f, "_score").Value = 90;
                    ClickControl(PageField<Control>(f, "_ok"));
                    var res = f.Result;
                    Assert(res != null, "OK não devolveu a reação");
                    Equal("macro", res.Act, "o Fazer escolhido não ficou");
                    Equal("Luta teste.json", res.Macro, "o macro escolhido não ficou");
                    Equal("stop", res.Then, "o Depois escolhido não ficou");
                    Equal("all", res.Where, "o Onde procurar escolhido não ficou");
                    Equal(90, res.MinScore, "o Parecido no mínimo não ficou");
                    Equal(640, res.Images[0].RefW, "a imagem não guardou o tamanho da tela em que foi recortada");
                    Equal(2, res.Clicks.Count, "os cliques marcados não ficaram");
                    Equal(800, res.Clicks[0].DelayAfterMs, "o clique ficou sem a pausa depois dele");
                }
                // A step's "Procurar este botão": the same, with a slow picture.
                var find = new StepFind
                {
                    Image = sticker.ToPngBase64(), X = 200, Y = 120, W = 70, H = 34, RefW = 640, RefH = 360,
                    ClickX = 35, ClickY = 17, Where = "all", Else = "skip", WaitMs = 3000, MinScore = 85
                };
                using (var sf = new StepFindForm(theme, settings, 2, find, capture, viewOf))
                {
                    sf.Opacity = 0;
                    sf.Show();
                    Application.DoEvents();
                    slow = 700;
                    var said = (TextLabel)PageField(sf, "_result");
                    var clock2 = Stopwatch.StartNew();
                    ClickControl((Control)PageField(sf, "_test"));
                    long held2 = clock2.ElapsedMilliseconds;
                    Assert(held2 < 300, "o Testar agora do passo segurou a janela " + held2 + " ms esperando a imagem do jogo");
                    Assert(PumpUntil(delegate { return said.Text.Contains("Achei"); }, 4000), "o Testar agora do passo não respondeu: " + said.Text);
                    slow = 0;
                    sf.Hide();
                }
                // A long note of a rehearsal grows the window instead of being cut.
                var bad = new Reaction { Name = "Sem energia" };
                bad.Images.Add(ImageOfSticker(sticker, new Point(200, 120), new Size(640, 360)));
                bad.Act = "none";
                bad.MarkChecked(false, "Confundiu com a tela das 14:32 (84% parecida). Você disse que não era, e ela ficou desligada no resto do teste. " +
                                       "Esta nota é bem comprida de propósito, para ver se a janela cresce em vez de cortar o texto.");
                using (var f = new ReactionForm(theme, settings, 4, bad, macros, capture, viewOf))
                {
                    f.Opacity = 0;
                    f.Show();
                    Application.DoEvents();
                    CheckLayout(f, "reação que viu errado, com nota longa");
                    f.Hide();
                }
            }
            finally { DeleteMacros("Luta teste"); }
        }

        // A view whose picture takes a while (as the emulator's over ADB).
        private sealed class DelayedView : IGameView
        {
            private readonly IGameView _inner;
            private readonly Func<int> _delay;
            public DelayedView(IGameView inner, Func<int> delay) { _inner = inner; _delay = delay; }
            public bool Grab(out Pixels picture, out Point origin)
            {
                int d = _delay();
                if (d > 0) Thread.Sleep(d);
                return _inner.Grab(out picture, out origin);
            }
        }

        // ---------------- the capture over the game ----------------

        // A picture handed in (the rehearsal) freezes at once: the cut and the
        // clicks of before come back scaled from the size they were taken on,
        // and Salvar without a click says what is missing. Without one, the
        // picture is taken when asked. Neither bar repaints itself forever.
        private static void TestCaptureSessions()
        {
            var s = new Settings();
            var t = Theme.Resolve(s);
            var frame = Backdrop(640, 360, 31);
            Paste(frame, Sticker(70, 34, 5), new Point(200, 120));
            var view = new ScriptedView(frame);
            Func<Rectangle> area = delegate { return new Rectangle(0, 0, 640, 360); };

            var req = new CaptureRequest
            {
                Title = "Teste", What = "a tela", WantClicks = true, MaxClicks = 20, NeedClicks = true, Frozen = frame,
                StartCut = new Rectangle(100, 60, 35, 17), StartRef = new Size(320, 180), StartClicks = new List<Point> { new Point(115, 100) }
            };
            PaintLoopSpy spy = null;
            Rectangle startCut = Rectangle.Empty;
            List<Point> startClicks = null;
            string hintWithoutClick = null, stageAfterNext = null;
            int stage = 0;
            var clock = Stopwatch.StartNew();
            var steps = new System.Windows.Forms.Timer { Interval = 30 };
            steps.Tick += delegate
            {
                var bar = CaptureSession.Active;
                if (bar == null || !bar.IsHandleCreated) return;
                if (clock.ElapsedMilliseconds > 8000) { bar.Close(); return; }   // never waits for a person
                var freeze = (FreezeView)typeof(CaptureBar).GetField("_freeze", Hidden).GetValue(bar);
                if (freeze == null) return;
                if (spy == null) { spy = new PaintLoopSpy(bar); return; }
                if (stage == 0)
                {
                    stage = 1;
                    startCut = freeze.Cut;
                    startClicks = new List<Point>(freeze.Clicks);
                    freeze.Set(freeze.Cut, new List<Point>());
                    // 3.3.3: the cut first, then Próximo to the clicks.
                    bar.Next();
                    stageAfterNext = bar.StageName;
                    CallHidden(bar, "Save");
                    hintWithoutClick = bar.HintText;
                    return;
                }
                if (stage == 1)
                {
                    stage = 2;
                    freeze.Set(new Rectangle(200, 120, 70, 34), new List<Point> { new Point(230, 200), new Point(300, 210) });
                    CallHidden(bar, "Save");
                }
            };
            steps.Start();
            CaptureResult res;
            try { res = CaptureSession.Run(t, s, req, view, area, null); }
            finally { steps.Stop(); steps.Dispose(); }
            Assert(res != null, "a captura com a imagem entregue não devolveu nada");
            Assert(ReferenceEquals(frame, res.Frame), "a captura não devolveu a imagem entregue");
            Equal(new Rectangle(200, 120, 70, 34), startCut, "o recorte de antes não voltou na escala da imagem congelada");
            Assert(startClicks != null && startClicks.Count == 1 && startClicks[0] == new Point(230, 200), "os cliques de antes não voltaram na escala da imagem");
            Equal("Clicks", stageAfterNext, "Próximo não levou do recorte aos cliques");
            StringContains(hintWithoutClick, "Nenhum clique ainda", "Salvar sem clique não disse o que falta");
            Equal(new Rectangle(200, 120, 70, 34), res.Cut, "a captura não devolveu o recorte");
            Equal(2, res.Clicks.Count, "a captura não devolveu os cliques na ordem");
            Assert(spy != null && !spy.Looped, "a barra da captura se repintou sem parar");

            // Taken when asked (the key or Capturar agora), then cut.
            var live = new CaptureRequest { Title = "Teste", What = "o botão" };
            spy = null;
            stage = 0;
            clock = Stopwatch.StartNew();
            steps = new System.Windows.Forms.Timer { Interval = 30 };
            steps.Tick += delegate
            {
                var bar = CaptureSession.Active;
                if (bar == null || !bar.IsHandleCreated) return;
                if (clock.ElapsedMilliseconds > 8000) { bar.Close(); return; }
                if (spy == null) spy = new PaintLoopSpy(bar);
                var freeze = (FreezeView)typeof(CaptureBar).GetField("_freeze", Hidden).GetValue(bar);
                if (freeze == null) { if (stage == 0) { stage = 1; bar.Freeze(); } return; }
                if (stage == 1)
                {
                    stage = 2;
                    freeze.Set(new Rectangle(200, 120, 70, 34), null);
                    CallHidden(bar, "Save");
                }
            };
            steps.Start();
            try { res = CaptureSession.Run(t, s, live, view, area, null); }
            finally { steps.Stop(); steps.Dispose(); }
            Assert(res != null, "a captura tirada na hora não devolveu nada");
            Equal(new Size(640, 360), res.Frame.Size, "a captura tirada na hora não é a imagem do jogo");
            Equal(new Rectangle(200, 120, 70, 34), res.Cut, "a captura tirada na hora não devolveu o recorte");
            Assert(spy != null && !spy.Looped, "a barra da captura se repintou sem parar esperando a tecla");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr window, int index);

        // True when `upper` is above `lower` in the order of the windows on the screen.
        private static bool IsAbove(IntPtr upper, IntPtr lower)
        {
            for (var h = Native.GetWindow(lower, 3 /* GW_HWNDPREV */); h != IntPtr.Zero; h = Native.GetWindow(h, 3))
                if (h == upper) return true;
            return false;
        }

        // The frozen picture covers the game (a maximized one, the whole
        // screen): the bar with Cancelar and Salvar stays above it, a click on
        // the picture neither takes the keys nor raises it, and the capture
        // always has a way out that ends it whole: Esc and Alt+F4 where the
        // keys are, and the record key pressed again (it needs no window).
        private static void TestCaptureNeverTraps()
        {
            var s = new Settings();
            var t = Theme.Resolve(s);
            var frame = Backdrop(640, 360, 31);
            var view = new ScriptedView(frame);
            // The game's area is where the bar goes: the picture covers it.
            Func<Rectangle> area = delegate { return new Rectangle(0, 0, 640, 360); };
            var key = new Hotkey(Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT, Keys.F10);
            int hotkeyId = (int)typeof(CaptureBar).GetField("HotkeyId", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);

            // One capture: `act` runs once the picture is frozen; the capture
            // must then end by itself within 3 s (true), not by the test's
            // own way out (false). A live one is frozen by the record key.
            Func<bool, Action<CaptureBar, FreezeView>, bool> endsAlone = delegate(bool live, Action<CaptureBar, FreezeView> act)
            {
                var req = live ? new CaptureRequest { Title = "Teste", What = "a tela", Key = key }
                               : new CaptureRequest { Title = "Teste", What = "a tela", Frozen = frame };
                bool acted = false, forced = false, keySent = false;
                FreezeView seen = null;
                Stopwatch actedAt = null;
                var clock = Stopwatch.StartNew();
                var steps = new System.Windows.Forms.Timer { Interval = 30 };
                steps.Tick += delegate
                {
                    var bar = CaptureSession.Active;
                    if (bar == null || !bar.IsHandleCreated) return;
                    if (clock.ElapsedMilliseconds > 8000 || (actedAt != null && actedAt.ElapsedMilliseconds > 3000)) { forced = true; bar.Close(); return; }
                    var freeze = (FreezeView)typeof(CaptureBar).GetField("_freeze", Hidden).GetValue(bar);
                    if (freeze == null)
                    {
                        if (live && !keySent) { keySent = true; SendMessage(bar.Handle, Native.WM_HOTKEY, (IntPtr)hotkeyId, IntPtr.Zero); }
                        return;
                    }
                    if (acted) return;
                    acted = true;
                    seen = freeze;
                    actedAt = Stopwatch.StartNew();
                    act(bar, freeze);
                };
                steps.Start();
                CaptureResult res;
                try { res = CaptureSession.Run(t, s, req, view, area, null); }
                finally { steps.Stop(); steps.Dispose(); }
                Assert(acted, "a imagem não congelou (a prova não provaria nada)");
                Assert(res == null, "a saída da captura salvou em vez de cancelar");
                Assert(CaptureSession.Active == null && seen.IsDisposed, "a captura deixou a barra ou a imagem para trás");
                return !forced;
            };

            // Above, and a click on the picture changes nothing.
            bool covered = false, barAbove = false, noActivate = false, aboveAfterClick = false;
            int mouseActivate = -1;
            Assert(endsAlone(false, delegate(CaptureBar bar, FreezeView freeze)
            {
                covered = bar.Bounds.IntersectsWith(freeze.Bounds);
                barAbove = IsAbove(bar.Handle, freeze.Handle);
                noActivate = (GetWindowLong(freeze.Handle, -20 /* GWL_EXSTYLE */) & Native.WS_EX_NOACTIVATE) != 0;
                mouseActivate = SendMessage(freeze.Handle, Native.WM_MOUSEACTIVATE, bar.Handle, (IntPtr)((0x0201 << 16) | 1)).ToInt32();
                IntPtr at = (IntPtr)((60 << 16) | 60);
                SendMessage(freeze.Handle, 0x0201 /* WM_LBUTTONDOWN */, (IntPtr)1, at);
                SendMessage(freeze.Handle, 0x0202 /* WM_LBUTTONUP */, IntPtr.Zero, at);
                aboveAfterClick = IsAbove(bar.Handle, freeze.Handle);
                bar.Close();
            }), "fechar a barra não encerrou a captura");
            Assert(covered, "a imagem congelada não cobre a barra (a prova não provaria nada)");
            Assert(barAbove, "a imagem congelada ficou por cima da barra (Cancelar e Salvar escondidos)");
            Assert(noActivate, "a imagem congelada pode ser ativada (tiraria as teclas da barra)");
            Equal(Native.MA_NOACTIVATE, mouseActivate, "um clique na imagem congelada a ativaria");
            Assert(aboveAfterClick, "depois de um clique na imagem, a barra ficou por baixo dela");

            // Esc with the keys on the picture ends the capture.
            Assert(endsAlone(false, delegate(CaptureBar bar, FreezeView freeze)
            {
                PostMessage(freeze.Handle, 0x0100 /* WM_KEYDOWN */, (IntPtr)(int)Keys.Escape, IntPtr.Zero);
            }), "Esc na imagem congelada não encerrou a captura");

            // Alt+F4 on the picture ends the capture, not the picture alone.
            Assert(endsAlone(false, delegate(CaptureBar bar, FreezeView freeze)
            {
                SendMessage(freeze.Handle, 0x0112 /* WM_SYSCOMMAND */, (IntPtr)0xF060 /* SC_CLOSE */, IntPtr.Zero);
            }), "Alt+F4 na imagem congelada fechou só a imagem e deixou a captura esperando");

            // The record key: once it froze (the probe above), again it cancels.
            bool keyOn = false;
            string hint = null;
            Assert(endsAlone(true, delegate(CaptureBar bar, FreezeView freeze)
            {
                keyOn = (bool)typeof(CaptureBar).GetField("_hotkeyOn", Hidden).GetValue(bar);
                hint = bar.CancelHint;
                SendMessage(bar.Handle, Native.WM_HOTKEY, (IntPtr)hotkeyId, IntPtr.Zero);
            }), "a tecla de gravar apertada de novo não cancelou a captura");
            Assert(keyOn, "a barra não ficou com a tecla de gravar (a prova não provaria nada)");
            // 3.3.3: the key is shown on Cancelar while the picture is frozen.
            Equal(key.Display(), hint, "a imagem congelada não diz que a tecla de gravar cancela");
        }

        // ---------------- the rehearsal's windows ----------------

        private static void TestRehearsalWindowsLayout()
        {
            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            using (var bar = new RehearsalBar(theme, settings, "Enel-Portal com eventos de fim de semana", "F5", "F6"))
            {
                bar.Opacity = 0;
                bar.Show();
                Application.DoEvents();
                var chips = new List<Chip> { new Chip { Text = "Enel-Portal · volta 3", Active = true } };
                string[] names = { "Derrota", "Fase concluída", "Recompensa", "Sem energia", "Boss chegou" };
                for (int i = 0; i < names.Length; i++)
                    chips.Add(new Chip { Number = i + 1, Text = names[i] + (i == 3 ? " · desligada" : ""), Mark = i == 1 ? RowMark.Ok : i == 3 ? RowMark.Warn : RowMark.Ring, Dim = i == 3 });
                bar.SetChips(chips);
                bar.SetScore(1, 1, 5);
                bar.SetStatus("Deixe rodar. Quando uma reação aparecer pela primeira vez, o teste pausa o Enel-Portal e pergunta antes de agir.");
                CheckLayout(bar, "faixa do ensaio rodando");
                bar.ShowAsk("3. Recompensa apareceu · 96% parecida", "Vou clicar em 1 ponto e depois continuar o Enel-Portal de onde parou.",
                            "O Enel-Portal espera enquanto você decide. Não é isso: ela fica desligada até o fim do teste, e esta imagem fica guardada para você ajustar.",
                            true, "Certo, pode fazer");
                Assert(bar.Asking, "a faixa não ficou perguntando");
                CheckLayout(bar, "faixa do ensaio perguntando");
                bar.HideAsk();
                var items = new List<MissedItem>();
                for (int i = 0; i < 4; i++) items.Add(new MissedItem { Index = i, Number = i + 1, Name = names[i], Score = 10 + i * 20, Min = 85, Found = i == 3 });
                bar.ShowMissed("O que ele deixou passar? Escolha a reação que devia ter visto esta imagem.", items, 2,
                               "A marca na barra é o mínimo para agir. Juntar esta imagem faz a reação valer para as duas telas.");
                bar.SetAddCaption("Esta também é Recompensa");
                Assert(bar.Missing, "a faixa não abriu o \"deixou passar\"");
                CheckLayout(bar, "faixa do ensaio: deixou passar");
                bar.HideMissed();
                bar.CloseForGood();
            }
            var rows = new List<RehearsalRow>
            {
                new RehearsalRow { Id = "a1", Number = 4, Name = "Sem energia", Mark = RowMark.Warn,
                                   Detail = "Confundiu com a tela das 14:32 (84% parecida). Você disse que não era, e ela ficou desligada no resto do teste." },
                new RehearsalRow { Id = "a2", Number = 1, Name = "Derrota", Mark = RowMark.Ring,
                                   Detail = "Não apareceu neste teste. O fluxo roda assim mesmo; ela só fica sem a marca de conferida até aparecer num teste." },
                new RehearsalRow { Id = "a3", Number = 2, Name = "Fase concluída", Mark = RowMark.Ok, Detail = "Apareceu 2 vezes (95% a 97%). Você confirmou a primeira; as outras ela fez sozinha." },
                new RehearsalRow { Id = "a4", Number = 3, Name = "Recompensa", Mark = RowMark.Ok, Detail = "Apareceu 4 vezes (93% a 96%). Ganhou mais uma imagem." }
            };
            using (var res = new RehearsalResultForm(theme, settings, "Enel-Portal com eventos", "Teste de 12 min · o Enel-Portal deu 9 voltas", rows,
                                                    "O que viu errado pode agir na hora errada numa rodada de verdade. Ajuste antes de deixar o fluxo sozinho."))
            {
                res.Opacity = 0;
                res.Show();
                Application.DoEvents();
                CheckLayout(res, "resultado do ensaio");
                IconButton adjust = null;
                foreach (var c in Tree(res)) { var b = c as IconButton; if (b != null && b.Caption == "Ajustar") adjust = b; }
                Assert(adjust != null, "a reação que viu errado não tem Ajustar no resultado");
                ClickControl(adjust);
                Equal("adjust:a1", res.Choice, "Ajustar não disse qual reação ajustar");
            }
        }

        // ---------------- the rehearsal, end to end ----------------

        private static void TestRehearsalAndroidEdit()
        {
            ResetFormState();
            var settings = new Settings();
            var initial = new Size(1280, 720);
            try
            {
                using (var form = new MainForm())
                using (var bar = new RehearsalBar(Theme.Resolve(settings), settings, "Ensaio", "F5", "F6"))
                {
                    Assert(form.Handle != IntPtr.Zero, "sem destinatário para o retorno da captura");
                    var type = typeof(MainForm).GetNestedType("Rehearsal", BindingFlags.NonPublic);
                    foreach (var size in new[] { initial, new Size(1920, 1080), new Size(720, 1280) })
                    {
                        var slot = Activator.CreateInstance(typeof(MainForm).GetNestedType("Slot", BindingFlags.NonPublic));
                        var player = (Player)slot.GetType().GetField("Player").GetValue(slot);
                        var run = new FlowRun { AndroidSize = initial };
                        var rehearsal = Activator.CreateInstance(type, new object[] { form, 0, "ensaio.json", true });
                        SetField(type, rehearsal, "_slot", slot);
                        SetField(type, rehearsal, "_run", run);
                        SetField(type, rehearsal, "_bar", bar);
                        // The worker is waiting, as during an edit. Only the
                        // save callback may ask for a fresh Android picture.
                        var view = new MotorReviewView { Read = delegate { return new Pixels(size.Width, size.Height); } };
                        player.View = view;
                        player.GoByKey = true;
                        int writes = 0;
                        try
                        {
                            player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                            Assert(WaitUntil(delegate { return player.WaitingForGo; }, 2000), "ensaio não aguardou a edição");
                            CallHidden(rehearsal, "CheckSizeThenSave", (Func<bool>)delegate { return true; }, (Action)delegate { writes++; });
                            Assert(PumpUntil(delegate { return writes > 0 || !player.IsRunning; }, 2500), "a edição ficou pendente");
                            Equal(1, view.Grabs, "não conferiu a tela atual antes de salvar");
                            Equal(size == initial ? 1 : 0, writes, "gravou o ajuste na resolução errada");
                            if (size != initial) StringContains(SlotString(slot, "StopReason"), "Android", "não informou a mudança de resolução");
                        }
                        finally { player.StopAndWait(3000); }
                    }
                }
            }
            finally { ResetFormState(); }
        }

        // On a game drawn by the test: the reward shows, the rehearsal asks
        // and nothing is clicked meanwhile; Certo lets it click where marked
        // and then it acts alone; "Sem energia" is not it: off for the rest,
        // the flow does not stop; a rare reward it let pass is marked with the
        // record key (the mouse stops; pressed again it is the emergency key),
        // joined to the reward and then acted on. At the end the flow keeps
        // the marks and the summary puts what saw wrong first.
        private static void TestRehearsalEndToEnd()
        {
            ResetFormState();
            FreshFlows();
            var size = new Size(640, 360);
            SaveMacro(ClientMacro("Ensaio principal", 3), "Ensaio principal");
            var reward = Sticker(70, 34, 21);
            var rare = Sticker(70, 34, 22);
            var energy = Sticker(90, 30, 23);
            var flow = new Flow { Name = "Teste de teste", Main = "Ensaio principal.json" };
            // 3.5.6: names longer than the 22 letters "Esta também é" kept.
            var r1 = new Reaction { Name = "Recompensa do fim da partida", Act = "clicks", ClickRefW = 640, ClickRefH = 360, Then = "continue" };
            r1.Images.Add(ImageOfSticker(reward, new Point(300, 100), size));
            r1.Clicks.Add(new ReactionClick { X = 335, Y = 200, DelayAfterMs = 60 });
            var r2 = new Reaction { Name = "Sem energia no fim da partida", Act = "none", Then = "stop" };
            r2.Images.Add(ImageOfSticker(energy, new Point(100, 40), size));
            flow.Reactions.Add(r1);
            flow.Reactions.Add(r2);
            string flowPath = FlowLibrary.Save(flow, "Teste de teste");
            flow = Flow.Load(flowPath);
            int rearm = Player.RearmMs;
            Player.RearmMs = 400;
            var traceClock = Stopwatch.StartNew();
            Action<string> trace = delegate(string what)
            {
                if (Environment.GetEnvironmentVariable("MT_TESTE_RASTRO") != "1") return;
                Console.WriteLine("    [ensaio " + traceClock.ElapsedMilliseconds + " ms] " + what);
                Console.Out.Flush();
            };
            try
            {
                var view = new ScriptedView(Backdrop(640, 360, 20));
                var mainInput = new RecordingInput();
                var respInput = new RecordingInput();
                var run = new FlowRun { MainName = "Ensaio principal", Main = Taps(10, 20, 30), MainInput = mainInput, CheckEveryMs = 40 };
                for (int i = 0; i < flow.Reactions.Count; i++)
                {
                    var r = flow.Reactions[i];
                    var fr = FlowRunReaction.LookOnly(r);
                    fr.Index = i;
                    fr.Number = i + 1;
                    if (r.Act == "clicks")
                    {
                        fr.Response = new List<Step> { new Step { X = 335, Y = 200, X2 = 335, Y2 = 200, DelayAfterMs = 60 } };
                        fr.ResponseInput = respInput;
                        fr.DoSay = "clicar em 1 ponto";
                    }
                    else fr.DoSay = "nada";
                    run.Reactions.Add(fr);
                }
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    var args = new object[] { flowPath, null };
                    bool loaded = (bool)InvokeForm(form, "LoadFlowIntoSelected", new[] { typeof(string), typeof(string).MakeByRefType() }, args);
                    Assert(loaded, "o fluxo não entrou na vaga: " + args[1]);
                    var slot = Slot(form, 0);
                    var st = slot.GetType();
                    var player = (Player)st.GetField("Player").GetValue(slot);
                    var rehType = typeof(MainForm).GetNestedType("Rehearsal", BindingFlags.NonPublic);
                    var reh = Activator.CreateInstance(rehType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                                                       new object[] { form, 0, flowPath, true }, null);
                    run.Rehearsal = (IFlowRehearsal)reh;
                    player.View = view;
                    var mainMacro = (Macro)st.GetField("Macro").GetValue(slot);
                    // No game area (the outlines stay off) but where a check
                    // needs them drawn.
                    var gameRect = Rectangle.Empty;
                    Func<Rectangle> area = delegate { return gameRect; };
                    InvokeForm(form, "BeginRehearsal", new[] { rehType, st, typeof(FlowRun), typeof(Flow), typeof(Macro), typeof(Func<Rectangle>) },
                               reh, slot, run, flow, mainMacro, area);
                    st.GetField("Running").SetValue(slot, true);   // as the start of a run marks it
                    var bar = (RehearsalBar)rehType.GetField("_bar", Hidden).GetValue(reh);
                    var overlay = (RehearsalOverlay)rehType.GetField("_overlay", Hidden).GetValue(reh);
                    Assert(bar != null && overlay != null, "o ensaio não abriu a faixa e os contornos");
                    var barSpy = new PaintLoopSpy(bar);
                    trace("começou");
                    if (Environment.GetEnvironmentVariable("MT_TESTE_RASTRO") == "1")
                    {
                        // Where the window's thread is, a few seconds in (to find a hang).
                        var ui = Thread.CurrentThread;
                        var spy = new Thread(delegate()
                        {
                            for (int k = 0; k < 3; k++)
                            {
                                Thread.Sleep(4000);
                                try
                                {
#pragma warning disable 618
                                    ui.Suspend();
                                    var stack = new StackTrace(ui, false);
                                    ui.Resume();
#pragma warning restore 618
                                    Console.WriteLine("    [pilha da janela]" + Environment.NewLine + stack);
                                    Console.Out.Flush();
                                }
                                catch (Exception ex) { Console.WriteLine("    [pilha] " + ex.Message); }
                            }
                        });
                        spy.IsBackground = true;
                        spy.Start();
                    }
                    player.StartFlow(run, PlayerSettings(false), null, null, "", 0);
                    try
                    {
                        Assert(PumpUntil(delegate { return mainInput.Count >= 3; }, 3000), "o principal não jogou no ensaio");

                        trace("faixa: pinturas=" + barSpy.Paints + (barSpy.Looped ? " LACO" : "") + " · " + barSpy.Report());
                        Assert(!barSpy.Looped, "a faixa do ensaio se repintou sem parar (a janela não faria mais nada)");
                        trace("principal jogou");
                        // 1. The reward: asked first; nothing clicked while it waits.
                        view.Show("reward", reward, new Point(300, 100));
                        Assert(PumpUntil(delegate { return bar.Asking; }, 3000), "a Recompensa apareceu e o ensaio não perguntou");
                        int mainBefore = mainInput.Count;
                        PumpFor(300);
                        Assert(mainInput.Count <= mainBefore + 1, "o principal seguiu jogando enquanto a pergunta esperava");
                        Equal(0, respInput.Count, "a Recompensa clicou antes do Certo");
                        var scene = overlay.LastScene;
                        Assert(scene != null && scene.Clicks.Count == 1 && scene.Boxes.Exists(b => b.Hot && b.Label.Contains("Recompensa")),
                               "os contornos não mostraram a reação da pergunta e o ponto do clique");
                        Equal(new Point(335, 200), scene.Clicks[0], "o ponto mostrado não é o marcado");

                        // Ajustar o clique: the frozen picture of the question; while
                        // the capture is open, Enter and Esc are its own (not the
                        // bar's); the new point goes to the flow and to this run,
                        // and the question comes back.
                        Assert(bar.KeysOn, "a pergunta não pegou Enter e Esc (a prova do ajuste não provaria nada)");
                        var appKeys = FormField<HotkeyManager>(form, "_hotkeys");
                        Assert(appKeys != null && appKeys.IsOn(HotkeyManager.IdRecord), "a tecla de gravar do app não estava ativa (a prova não provaria nada)");
                        bool appKeyDuringCapture = false;
                        bool keysDuringCapture = true;
                        int adjStage = 0;
                        var adjust = new System.Windows.Forms.Timer { Interval = 30 };
                        var adjustClock = Stopwatch.StartNew();
                        adjust.Tick += delegate
                        {
                            var cb = CaptureSession.Active;
                            if (cb == null || !cb.IsHandleCreated) return;
                            if (adjustClock.ElapsedMilliseconds > 8000) { cb.Close(); return; }
                            var fz = (FreezeView)typeof(CaptureBar).GetField("_freeze", Hidden).GetValue(cb);
                            if (fz == null || adjStage > 0) return;
                            adjStage = 1;
                            keysDuringCapture = bar.KeysOn;
                            appKeyDuringCapture = appKeys.IsOn(HotkeyManager.IdRecord);
                            fz.Set(fz.Cut, new List<Point> { new Point(320, 210) });
                            CallHidden(cb, "Save");
                        };
                        adjust.Start();
                        try { CallHidden(reh, "AdjustClicks"); }
                        finally { adjust.Stop(); adjust.Dispose(); }
                        Equal(1, adjStage, "Ajustar o clique não abriu a captura com a imagem da pergunta");
                        Assert(!keysDuringCapture, "com a captura aberta, Enter e Esc continuaram presos pela faixa do ensaio");
                        Assert(appKeyDuringCapture, "com a captura do ensaio aberta, a tecla de emergência do app ficou solta");
                        Assert(bar.Asking && bar.KeysOn, "depois de ajustar, a pergunta não voltou com Enter e Esc");
                        var adjusted = Flow.Load(flowPath).Reactions[0];
                        Assert(adjusted.Clicks.Count == 1 && adjusted.Clicks[0].X == 320 && adjusted.Clicks[0].Y == 210, "o clique ajustado não foi para o fluxo");
                        Assert(run.Reactions[0].Response.Count == 1 && run.Reactions[0].Response[0].X == 320 && run.Reactions[0].Response[0].Y == 210,
                               "o clique ajustado não valeu na rodada");
                        trace("perguntou; respondendo Certo");
                        // On a Windows that does not leave the outlines out of the
                        // pictures, they are gone before the run looks again: the
                        // window's thread waits, right after letting the run go,
                        // for the run's next look, which finds what was done before.
                        var areaAt = rehType.GetField("_areaAt", Hidden);
                        gameRect = new Rectangle(200, 200, 640, 360);
                        areaAt.SetValue(reh, DateTime.MinValue);
                        CallHidden(reh, "DrawAsk", rehType.GetField("_ask", Hidden).GetValue(reh));
                        var excludedField = typeof(RehearsalOverlay).GetField("<Excluded>k__BackingField", Hidden);
                        Assert(excludedField != null, "o campo de Excluded dos contornos mudou de nome");
                        excludedField.SetValue(overlay, false);
                        Assert(overlay.Visible, "os contornos da pergunta não estavam na tela (a prova não provaria nada)");
                        int atLook = LookAfterLetGo(view, overlay, delegate { CallHidden(reh, "Answer", FlowAnswer.Go); });
                        Assert(atLook != 0, "depois do Certo o fluxo não voltou a olhar a tela em 3 s (a prova não provaria nada)");
                        Assert(atLook == 1, "com os contornos nas fotos, eles ainda estavam na tela quando o fluxo voltou a olhar depois do Certo");
                        Assert(!overlay.Visible, "com os contornos nas fotos, eles ficaram na tela depois do Certo");
                        gameRect = Rectangle.Empty;
                        areaAt.SetValue(reh, DateTime.MinValue);
                        Assert(PumpUntil(delegate { return respInput.Count >= 1; }, 3000), "Certo não deixou a Recompensa agir");
                        Equal(new Point(320, 210), respInput.Taps[0], "a Recompensa clicou fora do ponto ajustado");
                        view.Hide("reward");

                        trace("agiu");
                        // 2. Again: it acts alone.
                        PumpFor(250);
                        view.Show("reward", reward, new Point(300, 100));
                        Assert(PumpUntil(delegate { return respInput.Count >= 2; }, 3000), "conferida, a Recompensa não agiu sozinha");
                        Assert(!bar.Asking, "conferida, a Recompensa perguntou de novo");
                        view.Hide("reward");

                        trace("agiu sozinha");
                        // 3. "Sem energia": not it. Off for the rest; the flow goes on.
                        view.Show("energy", energy, new Point(100, 40));
                        Assert(PumpUntil(delegate { return bar.Asking; }, 3000), "Sem energia apareceu e o ensaio não perguntou");
                        trace("perguntou Sem energia; respondendo não é isso");
                        CallHidden(reh, "Answer", FlowAnswer.Deny);
                        int after = mainInput.Count;
                        Assert(PumpUntil(delegate { return mainInput.Count > after + 2; }, 3000), "depois de \"não é isso\" o principal não seguiu");
                        Assert(player.IsRunning, "\"não é isso\" parou o fluxo");
                        PumpFor(200);
                        Assert(!bar.Asking, "a reação desligada perguntou de novo");
                        view.Hide("energy");

                        trace("seguiu depois do não é isso");
                        // 4. The rare reward it let pass: the record key, as the window gets it.
                        view.Show("rare", rare, new Point(300, 100));
                        PumpFor(250);
                        Equal(2, respInput.Count, "a recompensa rara já fazia a Recompensa agir (a prova não provaria nada)");
                        // With a game area, the still picture of "deixou passar" is drawn.
                        gameRect = new Rectangle(200, 200, 640, 360);
                        areaAt.SetValue(reh, DateTime.MinValue);
                        var hotkey = Message.Create(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdRecord, IntPtr.Zero);
                        trace("tecla de gravar");
                        CallHidden(form, "WndProc", hotkey);
                        trace("tecla tratada");
                        Assert(player.IsRunning, "a tecla de gravar parou tudo em vez de marcar o que ele deixou passar");
                        Assert(player.PauseRequested, "o \"deixou passar\" não parou o mouse");
                        Assert(PumpUntil(delegate { return bar.Missing && bar.MissedSelection >= 0; }, 3000), "o \"deixou passar\" não mostrou as reações");
                        int paused = mainInput.Count;
                        PumpFor(250);
                        Assert(mainInput.Count <= paused + 1, "o principal seguiu com o \"deixou passar\" aberto");
                        Assert(!(bool)CallHidden(reh, "OnRecordKey"), "com o \"deixou passar\" aberto, a tecla não ficou para parar tudo");
                        var missed = (MissedList)typeof(RehearsalBar).GetField("_missed", Hidden).GetValue(bar);
                        missed.SelectedIndex = 0;
                        PumpFor(30);
                        // 3.5.6: the reaction's name whole (it was cut at 22 letters), or other words.
                        Assert(bar.AddCaption == "Esta também é Recompensa do fim da partida" || bar.AddCaption == "Esta também é Sem energia no fim da partida",
                               "o botão do deixou passar cortou o nome: " + bar.AddCaption);
                        // "Capturar de novo": while its capture is open, Enter and
                        // Esc are the capture's and the app's emergency key stays;
                        // cancelled, the panel comes back as it was.
                        bool recaptureKeys = true, recaptureAppKey = false;
                        int recaptureStage = 0;
                        var recapture = new System.Windows.Forms.Timer { Interval = 30 };
                        var recaptureClock = Stopwatch.StartNew();
                        recapture.Tick += delegate
                        {
                            var cb = CaptureSession.Active;
                            if (cb == null || !cb.IsHandleCreated) return;
                            if (recaptureStage > 0 || recaptureClock.ElapsedMilliseconds > 8000) { cb.Close(); return; }
                            recaptureStage = 1;
                            recaptureKeys = bar.KeysOn;
                            recaptureAppKey = appKeys.IsOn(HotkeyManager.IdRecord);
                            cb.Close();
                        };
                        recapture.Start();
                        try { CallHidden(reh, "Recapture"); }
                        finally { recapture.Stop(); recapture.Dispose(); }
                        Equal(1, recaptureStage, "Capturar de novo não abriu a captura (a prova não provaria nada)");
                        Assert(!recaptureKeys, "com a captura do Capturar de novo aberta, Enter e Esc continuaram presos pela faixa do ensaio");
                        Assert(recaptureAppKey, "com a captura do Capturar de novo aberta, a tecla de emergência do app ficou solta");
                        Assert(bar.Missing && bar.KeysOn, "cancelada a captura, o \"deixou passar\" não voltou com Enter e Esc");
                        CallHidden(reh, "ChosenChanged");
                        // As after an answer: the still picture is gone before the
                        // run looks again.
                        excludedField.SetValue(overlay, false);
                        Assert(overlay.Visible && overlay.LastScene != null && overlay.LastScene.Frozen != null,
                               "a imagem parada do \"deixou passar\" não estava na tela (a prova não provaria nada)");
                        trace("painel pronto; juntando a imagem");
                        int atResume = LookAfterLetGo(view, overlay, delegate { CallHidden(reh, "AddToChosen", new object[] { null }); });
                        Assert(atResume != 0, "depois do \"Esta também é\" o fluxo não voltou a olhar a tela em 3 s (a prova não provaria nada)");
                        Assert(atResume == 1, "com os contornos nas fotos, a imagem parada do \"deixou passar\" ainda estava na tela quando o fluxo voltou a olhar");
                        gameRect = Rectangle.Empty;
                        areaAt.SetValue(reh, DateTime.MinValue);
                        trace("imagem juntada");
                        Assert(PumpUntil(delegate { return !bar.Missing; }, 2000), "\"Esta também é\" não fechou o painel");
                        Assert(!player.PauseRequested, "o ensaio não seguiu depois de juntar a imagem");
                        Equal(2, Flow.Load(flowPath).Reactions[0].Images.Count, "a imagem nova não foi guardada no fluxo");
                        Equal(2, run.Reactions[0].Images.Count, "a imagem nova não valeu na rodada");
                        Assert(PumpUntil(delegate { return bar.Asking; }, 3000), "a imagem nova herdou uma aprovação anterior");
                        int beforeRare = mainInput.Count;
                        CallHidden(reh, "Answer", FlowAnswer.Go);
                        Assert(PumpUntil(delegate { return respInput.Count >= 3; }, 3000), "com a 2ª imagem, a Recompensa não agiu na rara");
                        view.Hide("rare");
                        Assert(PumpUntil(delegate { return !bar.Asking && mainInput.Count > beforeRare; }, 3000), "não concluiu a nova resposta");
                    }
                    catch
                    {
                        player.Stop();
                        player.StopAndWait(3000);
                        throw;
                    }

                    trace("parando");
                    // 5. The end: the marks go into the flow, and the summary.
                    Assert(!barSpy.Looped, "a faixa do ensaio se repintou sem parar durante o ensaio");
                    barSpy.ReleaseHandle();
                    var said = AnswerSummary("Voltar ao fluxo", delegate { player.Stop(); }, 5000);
                    trace("resultado: " + (said == null ? "nenhum" : said.Count + " textos"));
                    Assert(said != null, "o resultado do ensaio não apareceu");
                    var saved = Flow.Load(flowPath);
                    Assert(saved.Reactions[0].IsChecked, "a Recompensa não ficou conferida no fluxo");
                    StringContains(saved.Reactions[0].CheckedNote, "100%", "perdeu a pontuação durante a resposta da Recompensa");
                    Assert(said.Exists(t => t.Contains("100%")), "o resultado do ensaio não mostrou o percentual da resposta");
                    var log = Path.Combine(MacroLibrary.WatchDir, MacroLibrary.Sanitize(flow.Name) + " " + DateTime.Now.ToString("yyyy-MM-dd") + ".txt");
                    StringContains(File.ReadAllText(log), "teste: " + MainForm.RunName(run.Reactions[0]) + " apareceu (100%) · fez",
                        "o registro não usou o percentual da ocorrência aceita");
                    Assert(saved.Reactions[1].IsBad, "Sem energia não ficou marcada como viu errado");
                    Assert(saved.Reactions[1].BadImage.Length > 0, "a imagem em que ela se confundiu não foi guardada");
                    StringContains(saved.Reactions[1].CheckedNote, "%", "a nota de Sem energia não diz o quanto parecia");
                    Assert(saved.LastRehearsal.Length > 0, "o fluxo não guardou quando foi o ensaio");
                    int bad = said.FindIndex(t => t.StartsWith("[Warn]")), ok = said.FindIndex(t => t.StartsWith("[Ok]"));
                    Assert(bad >= 0 && ok >= 0 && bad < ok, "o resultado não pôs o que viu errado primeiro: " + string.Join(" | ", said.ToArray()));
                    Assert(said.Exists(t => t.StartsWith("Teste de")), "o resultado não disse quanto durou");
                    Equal("fluxos", FormField<string>(form, "_page"), "Voltar ao fluxo não abriu a página Fluxos");
                    Assert(bar.IsDisposed && overlay.IsDisposed, "a faixa ou os contornos ficaram depois do ensaio");
                    Assert(FormField<object>(form, "_activeRehearsal") == null, "o ensaio continuou ativo depois do fim");
                    GoTo(form, "controle");
                    form.Hide();
                }
            }
            finally
            {
                Player.RearmMs = rearm;
                FreshFlows();
                DeleteMacros("Ensaio principal");
                ResetFormState();
            }
        }

        // The rehearsal starts from the page's "Testar no jogo": who plays is
        // asked, the flow borrows the execution channel without changing the
        // Controle choice, and Rodar's own start opens the
        // bar (a window of this test is the game; a long countdown: nothing is
        // clicked). Stopped, it ends with the summary; with no reaction seen
        // the flow's marks do not change.
        private static void TestRehearsalStartsFromPage()
        {
            ResetFormState();
            FreshFlows();
            MacroLibrary.Ensure();
            var chord = Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT;
            var s = new Settings
            {
                RecordKey = new Hotkey(chord, Keys.F10),
                PlayKey = new Hotkey(chord, Keys.F11),
                PlayKey2 = new Hotkey(chord, Keys.F12),
                CountdownSec = 10,
                Target = "desktop"
            };
            Assert(s.Save(), "settings não salvou: " + Settings.LastSaveError);
            string exe;
            using (var me = Process.GetCurrentProcess()) exe = me.MainModule.FileName;
            var main = ClientMacro("Principal da janela", 3, Path.GetFileName(exe).ToLowerInvariant());
            main.AppExe = exe;
            SaveMacro(main, "Principal da janela");
            var flow = new Flow { Name = "Fluxo da janela", Main = "Principal da janela.json" };
            var r = new Reaction { Name = "Aviso", Act = "none", Then = "continue" };
            r.Images.Add(ImageOfSticker(Sticker(60, 30, 5), new Point(100, 100), new Size(640, 360)));
            flow.Reactions.Add(r);
            string flowPath = FlowLibrary.Save(flow, "Fluxo da janela");
            IntPtr simulatedFront = IntPtr.Zero;
            MainForm.ForegroundForTests = delegate { return simulatedFront; };
            MainForm.ToFrontForTests = delegate(IntPtr window) { simulatedFront = window; };
            try
            {
                using (var game = new QuietForm { ShowInTaskbar = false, Opacity = 0, Text = "Jogo de teste", ClientSize = new Size(640, 360) })
                using (var form = new MainForm())
                {
                    // Only the "game" is a visible window of this program (the
                    // app's window is made, not shown), and it goes in front:
                    // the start finds it as a bound run finds its game.
                    game.Show();
                    simulatedFront = game.Handle;
                    var handle = form.Handle;   // the keys: the start refuses without the emergency key
                    game.Activate();
                    Application.DoEvents();
                    var spyThread = StackSpy("página");
                    Say("janelas criadas");
                    // Refused while nothing is ready: said on the page.
                    string why;
                    var empty = new Flow { Name = "Vazio", Main = "Principal da janela.json" };
                    string emptyPath = FlowLibrary.Save(empty, "Vazio");
                    Assert(!((IPageHost)form).Rehearse(emptyPath, out why) && why != null, "ensaiar um fluxo sem reações não foi recusado");
                    var originalControl = Slot(form, 0);
                    var host = (IPageHost)form;
                    string originalPath = host.SlotPath(0), originalFlow = host.SlotFlowPath(0);
                    // Asked who plays; "Eu jogo".
                    bool started = false;
                    Say("perguntando quem joga");
                    var question = Answering("Eu jogo", delegate { started = ((IPageHost)form).Rehearse(flowPath, out why); });
                    Say("respondido: " + started + " · " + why);
                    Assert(question != null, "Ensaiar não perguntou quem joga");
                    StringContains(string.Join(" | ", question), "Testar no jogo · Fluxo da janela", "a folha do ensaio não disse o que é e de qual fluxo");
                    Assert(started, "o teste não começou: " + why);
                    var slot = Slot(form, 0);
                    Assert(SlotHasFlow(slot), "o fluxo não entrou na vaga para o ensaio");
                    Assert(!ReferenceEquals(originalControl, slot), "o ensaio alterou o descriptor persistente do Controle");
                    Equal(originalPath, host.SlotPath(0), "o ensaio mudou o macro escolhido no Controle");
                    Equal(originalFlow, host.SlotFlowPath(0), "o ensaio mudou o fluxo escolhido no Controle");
                    var active = FormField<object>(form, "_activeRehearsal");
                    Assert(active != null, "o Rodar da vaga não abriu o ensaio: " + FormField<TextLabel>(form, "lblStatus").Text + " · " + FormField<TextLabel>(form, "lblInfo").Text);
                    Assert(FormField<object>(form, "_pendingRehearsal") == null, "o ensaio ficou pendente depois de começar");
                    Assert(!(bool)active.GetType().GetField("MainPlays").GetValue(active), "\"Eu jogo\" virou o principal jogando");
                    var bar = (RehearsalBar)active.GetType().GetField("_bar", Hidden).GetValue(active);
                    Assert(bar != null && !bar.IsDisposed, "a faixa do ensaio não abriu");
                    // The main macro clicks near the bottom of the game: the bar
                    // covers none of its clicks (one there would stop the run).
                    WindowGeometrySnapshot geo;
                    Assert(WindowGeometry.TryCapture(game.Handle, out geo), "não consegui medir o jogo de teste");
                    var client = geo.ClientBounds;
                    foreach (var st in main.Steps)
                    {
                        var at = new Point(client.Left + st.X - main.WindowLeft, client.Top + st.Y - main.WindowTop);
                        Assert(!bar.Bounds.Contains(at), "a faixa do ensaio ficou por cima de um clique do macro (" + at + " em " + bar.Bounds + ")");
                    }
                    // Clicks mostly low: the bar goes to the top of the game.
                    Assert(bar.Top + bar.Height / 2 < client.Top + client.Height / 2,
                           "com os cliques embaixo, a faixa do ensaio não foi para cima (" + bar.Bounds + " no jogo " + client + ")");
                    // Both places free (the clicks low, but at the left edge, out of the
                    // bar's way): the preference decides, and it is the top.
                    var clicksField = active.GetType().GetField("_clicks", Hidden);
                    var clicksKept = clicksField.GetValue(active);
                    clicksField.SetValue(active, new List<PointF> { new PointF(0.01f, 0.95f), new PointF(0.015f, 0.97f) });
                    CallHidden(active, "Place");
                    Assert(bar.Top + bar.Height / 2 < client.Top + client.Height / 2,
                           "com as duas posições livres, a faixa do ensaio não foi para cima, longe dos cliques de baixo (" + bar.Bounds + " no jogo " + client + ")");
                    clicksField.SetValue(active, clicksKept);
                    CallHidden(active, "Place");
                    // In "Eu jogo" the macro does not click. The pass-through
                    // strip may stay where the person placed it without a
                    // false warning about the unused main macro's clicks.
                    var firstClick = new Point(client.Left + main.Steps[0].X - main.WindowLeft, client.Top + main.Steps[0].Y - main.WindowTop);
                    var dragged = new Point(firstClick.X - 20, firstClick.Y - 20);
                    bar.Location = dragged;
                    SendMessage(bar.Handle, 0x0232 /* WM_EXITSIZEMOVE */, IntPtr.Zero, IntPtr.Zero);
                    CallHidden(active, "Place");
                    Equal(dragged, bar.Location, "a faixa arrastada voltou para o lugar calculado");
                    string draggedStatus = ((TextLabel)typeof(RehearsalBar).GetField("_status", Hidden).GetValue(bar)).Text;
                    Assert(!draggedStatus.Contains("cobre"), "Eu jogo mostrou aviso de cliques que o macro não executa: " + draggedStatus);
                    StringContains(draggedStatus, "Jogue normalmente", "Eu jogo perdeu a instrução da faixa");
                    var player = (Player)slot.GetType().GetField("Player").GetValue(slot);
                    Say("parando");
                    // The result comes with the slot already back (a slot still lent
                    // then was undone later, after "Rodar de verdade").
                    bool backWhileShown = false;
                    var said = AnswerSummary("", delegate { InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 0); }, 5000,
                                             delegate { backWhileShown = ReferenceEquals(originalControl, Slot(form, 0)) && !SlotHasFlow(Slot(form, 0)) && FormField<object>(form, "_flowSession") == null; });
                    Assert(said == null || backWhileShown, "o resultado do ensaio apareceu com a vaga ainda emprestada");
                    Say("resultado: " + (said == null ? "nenhum" : string.Join(" | ", said.ToArray())));
                    if (spyThread != null) spyThread.Interrupt();
                    Assert(said != null, "parar o ensaio não mostrou o resultado");
                    Assert(said.Exists(t => t.Contains("você jogou")), "o resultado não disse que você jogou: " + string.Join(" | ", said.ToArray()));
                    Assert(player.StopAndWait(3000), "o ensaio não parou");
                    var saved = Flow.Load(flowPath);
                    Assert(!saved.Reactions[0].IsChecked && !saved.Reactions[0].IsBad, "uma reação que não apareceu ganhou marca");
                    Assert(saved.LastRehearsal.Length > 0, "o fluxo não guardou o ensaio");
                    // 3.3.1: the slot it borrowed is back as it was (empty here).
                    Assert(ReferenceEquals(originalControl, Slot(form, 0)) && !SlotHasFlow(Slot(form, 0)), "o ensaio não devolveu a escolha original do Controle");
                    Equal("", FormField<Settings>(form, "_settings").Slot1Flow, "o fluxo do ensaio ficou na vaga guardada nas configurações");

                    // "Rodar de verdade" starts another independent session,
                    // still on the same Player, with a long no-input countdown.
                    started = false;
                    LastSheetMainChosen = true;
                    Answering("Eu jogo", delegate { started = ((IPageHost)form).Rehearse(flowPath, out why); });
                    Assert(!LastSheetMainChosen, "o segundo ensaio não abriu com a escolha de antes (Eu jogo)");
                    Assert(started && FormField<object>(form, "_activeRehearsal") != null, "o segundo teste não começou: " + why);
                    var ran = AnswerSummary("Rodar de verdade", delegate { InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 0); }, 5000);
                    Assert(ran != null, "parar o segundo ensaio não mostrou o resultado");
                    Assert(PumpUntil(delegate { return host.FlowIsRunning(flowPath); }, 3000), "Rodar de verdade não rodou o fluxo");
                    slot = Slot(form, 0);
                    Assert(SlotHasFlow(slot) && string.Equals(Path.GetFullPath(SlotString(slot, "FlowPath")), Path.GetFullPath(flowPath), StringComparison.OrdinalIgnoreCase),
                           "Rodar de verdade não iniciou a sessão do fluxo no canal ensaiado");
                    Assert(ReferenceEquals(player, slot.GetType().GetField("Player").GetValue(slot)), "Rodar de verdade criou outro Player");
                    Equal(originalPath, host.SlotPath(0), "Rodar de verdade substituiu o macro do Controle");
                    Equal(originalFlow, host.SlotFlowPath(0), "Rodar de verdade substituiu o fluxo do Controle");
                    Assert(FormField<object>(form, "_activeRehearsal") == null, "Rodar de verdade virou ensaio");
                    player.Stop();
                    Assert(player.StopAndWait(3000), "a rodada do Rodar de verdade não parou");
                    PumpFor(100);
                    Assert(PumpUntil(delegate { return ReferenceEquals(originalControl, Slot(form, 0)); }, 3000), "Rodar de verdade não devolveu a referência original do Controle");
                    Assert(!SlotHasFlow(Slot(form, 0)), "Rodar de verdade deixou o fluxo associado ao Controle");
                    Equal(originalPath, SavedSettings().Slot1Path, "Rodar de verdade perdeu o macro persistido do Controle");
                    Equal(originalFlow, SavedSettings().Slot1Flow, "Rodar de verdade gravou o fluxo por cima do Controle");

                    // A rehearsal asked for another flow (the slot changed since)
                    // is not this run's: Rodar starts an ordinary run.
                    var rehType = typeof(MainForm).GetNestedType("Rehearsal", BindingFlags.NonPublic);
                    // Explicit legacy attachment is still supported; this is
                    // the negative boundary for an unrelated pending rehearsal,
                    // not an implicit consequence of the independent result.
                    GoTo(form, "controle");
                    var loadArgs = new object[] { flowPath, null };
                    Assert((bool)InvokeForm(form, "LoadFlowIntoSelected", new[] { typeof(string), typeof(string).MakeByRefType() }, loadArgs), "o fluxo legado não entrou para a prova negativa: " + loadArgs[1]);
                    slot = Slot(form, 0);
                    var stale = Activator.CreateInstance(rehType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                                                         new object[] { form, 0, Path.Combine(FlowLibrary.Dir, "outro.json"), true }, null);
                    typeof(MainForm).GetField("_pendingRehearsal", Hidden).SetValue(form, stale);
                    game.Activate();
                    Application.DoEvents();
                    InvokeForm(form, "StartPlaying", new[] { typeof(int) }, 0);
                    try
                    {
                        Assert((bool)slot.GetType().GetField("Running").GetValue(slot), "o Rodar comum não começou: " + FormField<TextLabel>(form, "lblInfo").Text);
                        Assert(FormField<object>(form, "_activeRehearsal") == null, "um ensaio pedido para outro fluxo virou o ensaio desta rodada");
                        Assert(FormField<object>(form, "_pendingRehearsal") == null, "o ensaio de outro fluxo ficou pendente");
                    }
                    finally
                    {
                        player.Stop();
                        Assert(player.StopAndWait(3000), "a rodada comum não parou");
                        PumpFor(100);
                    }
                }
            }
            finally
            {
                MainForm.ForegroundForTests = null;
                MainForm.ToFrontForTests = null;
                FreshFlows();
                DeleteMacros("Principal da janela");
                ResetFormState();
            }
        }

        // A rehearsal asked for and let go (Rodar pressed again while the
        // emulator is asked, or every wait cancelled) is not the next run: a
        // later Rodar is an ordinary run. One asked for one slot is never the
        // other's.
        private static void TestPendingRehearsalLetGo()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(120);
                    var rehType = typeof(MainForm).GetNestedType("Rehearsal", BindingFlags.NonPublic);
                    var field = typeof(MainForm).GetField("_pendingRehearsal", Hidden);
                    Func<int, object> make = delegate(int index)
                    {
                        return Activator.CreateInstance(rehType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                                                        new object[] { form, index, "x.json", true }, null);
                    };
                    var probes = FormField<int[]>(form, "_playProbe");
                    field.SetValue(form, make(0));
                    probes[0] = 7;
                    InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 0);
                    Assert(field.GetValue(form) == null, "Rodar cancelado deixou o ensaio pendente");
                    field.SetValue(form, make(0));
                    probes[0] = 8;
                    InvokeForm(form, "CancelProbes", new[] { typeof(string) }, "Cancelado");
                    Assert(field.GetValue(form) == null, "cancelar as esperas deixou o ensaio pendente");
                    field.SetValue(form, make(0));
                    probes[0] = 9;
                    InvokeForm(form, "StopAll", new Type[0]);
                    Assert(field.GetValue(form) == null, "a tecla de emergência deixou o ensaio pendente (o próximo Rodar viraria ensaio)");
                    field.SetValue(form, make(1));
                    Assert(InvokeForm(form, "PendingRehearsalFor", new[] { typeof(int) }, 0) == null, "o ensaio pedido para a 2ª vaga valeu para a 1ª");
                    InvokeForm(form, "DropPendingRehearsal", new[] { typeof(int) }, 0);
                    Assert(field.GetValue(form) != null, "largar o ensaio da 1ª vaga largou o da 2ª");
                    probes[0] = 0;
                    field.SetValue(form, null);
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // With the other slot running (it may drive the mouse), the record key
        // never goes to a rehearsal: it stops everything. The rehearsal is
        // begun as a run begins it, so alone it would take the key (the
        // probe). The summary's "Ajustar" with the pages refused leaves
        // nothing armed for later.
        private static void TestRehearsalKeyWithOtherSlot()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(120);
                    var rehType = typeof(MainForm).GetNestedType("Rehearsal", BindingFlags.NonPublic);
                    var reh = Activator.CreateInstance(rehType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                                                       new object[] { form, 0, Path.Combine(FlowLibrary.Dir, "x.json"), true }, null);
                    var active = typeof(MainForm).GetField("_activeRehearsal", Hidden);
                    var slot0 = Slot(form, 0);
                    var flow = new Flow { Name = "Fluxo da tecla", Main = "Principal.json" };
                    var warning = new Reaction { Name = "Aviso", Act = "none", Then = "continue" };
                    flow.Reactions.Add(warning);
                    var run = new FlowRun { MainName = "Principal", Main = Taps(10, 20, 30), MainInput = new RecordingInput(), CheckEveryMs = 40 };
                    var fr = FlowRunReaction.LookOnly(warning);
                    fr.Index = 0;
                    fr.Number = 1;
                    fr.DoSay = "nada";
                    run.Reactions.Add(fr);
                    Func<Rectangle> noArea = delegate { return Rectangle.Empty; };
                    InvokeForm(form, "BeginRehearsal", new[] { rehType, slot0.GetType(), typeof(FlowRun), typeof(Flow), typeof(Macro), typeof(Func<Rectangle>) },
                               reh, slot0, run, flow, ClientMacro("Principal", 3), noArea);
                    Assert(active.GetValue(form) == reh, "o ensaio não ficou ativo (a prova não provaria nada)");
                    SetRunning(form, 0, true);
                    try
                    {
                        // Alone, the key opens "deixou passar"; closed again, the
                        // rehearsal is ready to take it.
                        Assert((bool)InvokeForm(form, "RehearsalTakesRecordKey", new Type[0]), "sem outra vaga rodando, o ensaio não ficou com a tecla (a prova não provaria nada)");
                        CallHidden(reh, "CloseMissed", false, "teste");
                        SetRunning(form, 1, true);
                        Assert(!(bool)InvokeForm(form, "RehearsalTakesRecordKey", new Type[0]), "com a outra vaga rodando, o ensaio ficou com a tecla de emergência");
                        var hotkey = Message.Create(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdRecord, IntPtr.Zero);
                        CallHidden(form, "WndProc", hotkey);
                        Equal("Parando tudo", FormField<TextLabel>(form, "lblStatus").Text, "com a outra vaga rodando, a tecla de gravar não parou tudo");
                        CallHidden(reh, "OpenFlowPage", "r1", true);
                        Equal("controle", FormField<string>(form, "_page"), "a página abriu com algo rodando");
                        var page = PageOf(form, "fluxos");
                        Assert(!(bool)PageField(page, "_editOnEnter"), "o resultado deixou o editor da reação armado para abrir depois");
                    }
                    finally
                    {
                        SetRunning(form, 0, false);
                        SetRunning(form, 1, false);
                        CallHidden(reh, "End", "Parado", false);   // the bar and the outlines go; no summary
                        active.SetValue(form, null);
                    }
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }

        // A bundle whose main macro and an answer's macro both collide here
        // ("Farm" differs, "Farm 2" comes in the bundle): the renames apply at
        // once, the main macro is the bundle's main, the answer its answer.
        private static void TestImportRenamesAtOnce()
        {
            FreshFlows();
            try
            {
                SaveMacro(ClientMacro("Farm", 4), "Farm");   // here already, a different one
                var a = ClientMacro("Farm", 3);
                a.Steps[0].X = 111;
                var b = ClientMacro("Farm 2", 2);
                b.Steps[0].X = 222;
                var flow = new Flow { Name = "Importado em cadeia", Main = "Farm.json" };
                flow.Reactions.Add(new Reaction { Name = "Luta", Act = "macro", Macro = "Farm 2.json" });
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                var macros = new Dictionary<string, string> { { "Farm.json", ser.Serialize(a) }, { "Farm 2.json", ser.Serialize(b) } };
                var bundle = ser.Serialize(new Dictionary<string, object> { { "MacroTouchFluxo", 1 }, { "Flow", flow.ToJson() }, { "Macros", macros } });
                var res = FlowLibrary.ImportBundle(bundle);
                var got = Flow.Load(res.FlowPath);
                Equal(111, Macro.Load(FlowLibrary.MacroPath(got.Main)).Steps[0].X, "o macro principal importado aponta para o macro errado (" + got.Main + ")");
                Equal(222, Macro.Load(FlowLibrary.MacroPath(got.Reactions[0].Macro)).Steps[0].X, "a reação importada aponta para o macro errado (" + got.Reactions[0].Macro + ")");
                Assert(!string.Equals(got.Main, got.Reactions[0].Macro, StringComparison.OrdinalIgnoreCase), "o principal e a reação caíram no mesmo arquivo");
            }
            finally
            {
                FreshFlows();
                DeleteMacros("Farm");
            }
        }

        // ---------------- a macro that flows use ----------------

        // Passos and Regravar on a macro that flows use always ask: "Salvar
        // nos dois" writes the shared file; "Salvar como cópia" leaves it (and
        // every flow) as it was and puts the new version in a copy: the slot
        // takes it, or the flow in the slot moves to it alone. A macro no
        // flow uses is saved without a question.
        private static void TestSharedMacroSave()
        {
            ResetFormState();
            FreshFlows();
            string enel = SaveMacro(ClientMacro("Portal Enel", 3), "Portal Enel");
            string solto = SaveMacro(ClientMacro("Solto", 2), "Solto");
            SaveMacro(ClientMacro("Outro", 2), "Outro");
            var f1 = new Flow { Name = "Enel com eventos", Main = "Portal Enel.json" };
            string f1Path = FlowLibrary.Save(f1, "Enel com eventos");
            var f2 = new Flow { Name = "Boss", Main = "Outro.json" };
            f2.Reactions.Add(new Reaction { Name = "Boss", Act = "macro", Macro = "Portal Enel.json" });
            string f2Path = FlowLibrary.Save(f2, "Boss");
            try
            {
                using (var form = new MainForm())
                {
                    // This group validates save ownership, including the real
                    // recording/pill transitions. Opacity = 0 alone is not a
                    // quiet fixture: EnterCompact, ExitCompact and HoverTick
                    // restore the configured opacity, even during questions.
                    // Cloak only this instance, also after handle recreation;
                    // keep the runner's visibility guard fully enabled.
                    EventHandler cloak = delegate
                    {
                        Assert(Native.TrySetCloaked(form.Handle, true) && Native.IsCloaked(form.Handle),
                            "não foi possível manter a MainForm do ensaio de salvamento fora da tela");
                    };
                    form.HandleCreated += cloak;
                    if (form.IsHandleCreated) cloak(form, EventArgs.Empty);
                    form.Opacity = 0;
                    form.Show();
                    Assert(Native.IsCloaked(form.Handle), "a MainForm do ensaio de salvamento apareceu ao abrir");
                    PumpFor(150);
                    InvokeForm(form, "SwitchMacroMode", new[] { typeof(string) }, "desktop");
                    var askType = new[] { FormField<Array>(form, "_slots").GetType().GetElementType(), typeof(string) };
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, solto);
                    string answer = null;
                    var box = Answering("Salvar como cópia", delegate { answer = (string)InvokeForm(form, "AskSharedSave", askType, Slot(form, 0), "Salvar os passos"); });
                    Assert(box == null, "um macro que nenhum fluxo usa perguntou antes de salvar");
                    Equal("both", answer, "um macro que nenhum fluxo usa não foi salvo no próprio arquivo");

                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, enel);
                    box = Answering("Salvar como cópia", delegate { answer = (string)InvokeForm(form, "AskSharedSave", askType, Slot(form, 0), "Salvar os passos"); });
                    Assert(box != null, "um macro usado por fluxos salvou sem perguntar");
                    string text = string.Join(" ", box);
                    StringContains(text, "Enel com eventos", "a pergunta não diz qual fluxo usa o macro");
                    StringContains(text, "Boss", "a pergunta não diz todos os fluxos que usam o macro");
                    Equal("copy", answer, "Salvar como cópia não foi a resposta");
                    Answering("Salvar nos dois", delegate { answer = (string)InvokeForm(form, "AskSharedSave", askType, Slot(form, 0), "Salvar os passos"); });
                    Equal("both", answer, "Salvar nos dois não foi a resposta");
                    Answering(null, delegate { answer = (string)InvokeForm(form, "AskSharedSave", askType, Slot(form, 0), "Salvar os passos"); });
                    Equal("cancel", answer, "fechar a pergunta sem escolher autorizou uma mudança");
                    Answering("Cancelar", delegate { answer = (string)InvokeForm(form, "AskSharedSave", askType, Slot(form, 0), "Salvar os passos"); });
                    Equal("cancel", answer, "Cancelar autorizou uma mudança");

                    // Passos saved as a copy: the slot takes it; the original and the flows stay.
                    byte[] before = File.ReadAllBytes(enel);
                    var steps = new List<Step> { new Step { X = 50, Y = 60, X2 = 50, Y2 = 60, DelayAfterMs = 100 } };
                    InvokeForm(form, "SaveEditAsCopy", new[] { askType[0], typeof(List<Step>) }, Slot(form, 0), steps);
                    string copy = SlotString(Slot(form, 0), "Path");
                    Assert(!string.Equals(copy, enel, StringComparison.OrdinalIgnoreCase) && File.Exists(copy), "a cópia não entrou na vaga");
                    Equal(1, Macro.Load(copy).Steps.Count, "a cópia não tem os passos novos");
                    Assert(SameBytes(before, File.ReadAllBytes(enel)), "Salvar como cópia mexeu no macro que os fluxos usam");
                    Equal("Portal Enel.json", Flow.Load(f1Path).Main, "Salvar como cópia mexeu no fluxo");
                    Equal("Portal Enel.json", Flow.Load(f2Path).Reactions[0].Macro, "Salvar como cópia mexeu na reação do outro fluxo");

                    // A flow in the slot: its main macro, as a copy, moves only that flow.
                    var args = new object[] { f1Path, null };
                    Assert((bool)InvokeForm(form, "LoadFlowIntoSelected", new[] { typeof(string), typeof(string).MakeByRefType() }, args), "o fluxo não entrou na vaga: " + args[1]);
                    box = Answering("Salvar como cópia", delegate { answer = (string)InvokeForm(form, "AskSharedSave", askType, Slot(form, 0), "Salvar os passos"); });
                    Assert(box != null, "o macro principal de um fluxo na vaga salvou sem perguntar");
                    StringContains(string.Join(" ", box), "O Portal Enel é o primeiro macro deste fluxo", "a pergunta não diz que é o primeiro macro do fluxo");
                    InvokeForm(form, "SaveEditAsCopy", new[] { askType[0], typeof(List<Step>) }, Slot(form, 0), steps);
                    var slot = Slot(form, 0);
                    Assert(SlotHasFlow(slot), "depois da cópia, o fluxo saiu da vaga");
                    StringContains(FormField<TextLabel>(form, "lblInfo").Text, "passou a usar", "o aviso da cópia não diz que o fluxo da vaga passou para ela");
                    string moved = Flow.Load(f1Path).Main;
                    Assert(moved != "Portal Enel.json" && File.Exists(Path.Combine(MacroLibrary.Dir, moved)), "o fluxo da vaga não passou para a cópia");
                    Equal(Path.Combine(MacroLibrary.Dir, moved), SlotString(slot, "FlowMainPath"), "a vaga não seguiu o macro novo do fluxo");
                    Equal("Portal Enel.json", Flow.Load(f2Path).Reactions[0].Macro, "a cópia de um fluxo mexeu no outro fluxo");
                    Assert(SameBytes(before, File.ReadAllBytes(enel)), "a cópia do fluxo mexeu no macro original");

                    // Regravar in a flow's slot, as a copy: the take goes to a new macro only that flow uses.
                    var back = Flow.Load(f1Path);
                    back.Main = "Portal Enel.json";
                    FlowLibrary.SaveOver(back, f1Path);
                    args = new object[] { f1Path, null };
                    Assert((bool)InvokeForm(form, "LoadFlowIntoSelected", new[] { typeof(string), typeof(string).MakeByRefType() }, args), "o fluxo não voltou para a vaga: " + args[1]);
                    Record(form, 2);
                    var boxes = AnswerBoxes(delegate { InvokeForm(form, "StopRecording", new Type[0]); }, "Salvar como cópia");
                    Assert(boxes.Count >= 1, "Regravar o macro principal de um fluxo não perguntou");
                    StringContains(string.Join(" ", boxes[0]), "O Portal Enel é o primeiro macro deste fluxo", "a pergunta da gravação nova não diz que é o primeiro macro do fluxo");
                    slot = Slot(form, 0);
                    Assert(SlotHasFlow(slot), "Regravar como cópia tirou o fluxo da vaga");
                    moved = Flow.Load(f1Path).Main;
                    Assert(moved != "Portal Enel.json", "Regravar como cópia não passou o fluxo para a gravação nova");
                    Equal(2, Macro.Load(Path.Combine(MacroLibrary.Dir, moved)).Steps.Count, "a gravação nova não está no macro do fluxo");
                    Equal("Enel com eventos.json", FormField<Settings>(form, "_settings").Slot1Flow,
                          "o fluxo que passou para a gravação nova não ficou guardado na vaga (na próxima abertura ela voltaria sem ele)");
                    Assert(SameBytes(before, File.ReadAllBytes(enel)), "Regravar como cópia mexeu no macro original");
                    if (FormField<bool>(form, "_compact")) InvokeForm(form, "ExitCompact", new Type[0]);

                    // Regravar a macro alone, "Salvar nos dois": the shared file takes the take.
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, enel);
                    Record(form, 4);
                    boxes = AnswerBoxes(delegate { InvokeForm(form, "StopRecording", new Type[0]); }, "Salvar nos dois");
                    Assert(boxes.Count >= 1, "Regravar um macro usado por fluxos não perguntou");
                    Equal(4, Macro.Load(enel).Steps.Count, "Salvar nos dois não gravou no macro que os fluxos usam");
                    Equal(enel, SlotString(Slot(form, 0), "Path"), "Salvar nos dois trocou o macro da vaga");
                    Equal("Portal Enel.json", Flow.Load(f2Path).Reactions[0].Macro, "Salvar nos dois mexeu no outro fluxo");
                    if (FormField<bool>(form, "_compact")) InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Hide();
                }
            }
            finally
            {
                FreshFlows();
                DeleteMacros("Portal Enel", "Solto", "Outro");
                ResetFormState();
            }
        }

        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // A take of `taps` clicks, put in the recorder as if played by hand.
        private static void Record(MainForm form, int taps)
        {
            InvokeForm(form, "StartRecording", new Type[0]);
            Assert(FormField<bool>(form, "_recording"), "a gravação não começou");
            var recorder = typeof(MainForm).GetField("_recorder", Hidden).GetValue(form);
            var rt = recorder.GetType();
            var captureType = rt.GetNestedType("Capture", BindingFlags.NonPublic);
            var captures = (IList)rt.GetField("_captures", Hidden).GetValue(recorder);
            for (int i = 0; i < taps; i++)
                captures.Add(NewCapture(captureType, 500 + 60 * i, 400, 500 + 60 * i, 400, 100 + 800 * i, 160 + 800 * i));
        }

        // ---------------- Trocar and the Biblioteca ----------------

        // Trocar lists the flows after the macros and picking one puts it in
        // the slot (the card says "fluxo"). The Biblioteca renaming its main
        // macro takes the flow and the slot along; sending it to the Lixeira
        // first says which flows use it, and Cancelar keeps it.
        private static void TestTrocarAndLibraryKnowFlows()
        {
            ResetFormState();
            FreshFlows();
            string basePath = SaveMacro(ClientMacro("Farm Base", 3), "Farm Base");
            var f = new Flow { Name = "Farm com boss", Main = "Farm Base.json" };
            string fPath = FlowLibrary.Save(f, "Farm com boss");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    InvokeForm(form, "SwitchMacroMode", new[] { typeof(string) }, "desktop");
                    InvokeForm(form, "OpenPicker", new Type[0]);
                    var picker = FormField<MacroPicker>(form, "picker");
                    var rows = (IList)typeof(MacroPicker).GetField("_rows", Hidden).GetValue(picker);
                    int flowAt = -1, lastMacro = -1;
                    for (int i = 0; i < rows.Count; i++)
                    {
                        var e = (LibraryEntry)rows[i].GetType().GetField("Entry").GetValue(rows[i]);
                        bool enabled = (bool)rows[i].GetType().GetField("Enabled").GetValue(rows[i]);
                        if (!enabled) continue;
                        if (e.IsFlow) { if (flowAt < 0) flowAt = i; }
                        else lastMacro = i;
                    }
                    Assert(flowAt >= 0, "Trocar não listou o fluxo");
                    Assert(lastMacro < flowAt, "o fluxo não veio depois dos macros no Trocar");
                    typeof(MacroPicker).GetMethod("Choose", Hidden).Invoke(picker, new object[] { flowAt });
                    var slot = Slot(form, 0);
                    Assert(SlotHasFlow(slot), "escolher o fluxo no Trocar não o pôs na vaga");
                    // 3.6: the line under the name says it; the glance, what the flow starts by.
                    StringContains(FormField<SubLine>(form, "lblSub").FullText, "Fluxo · ", "o cartão do Controle não diz que é um fluxo");
                    var glance = FormField<StepsGlance>(form, "glance");
                    Assert(OwnVisibleState(glance), "o cartão do Controle não mostra o resumo do fluxo");
                    Equal("Começa por Farm Base", glance.HeadWords, "o cartão do Controle não diz por onde o fluxo começa");

                    // Duplicar with a flow in the slot copies the flow (the
                    // slot keeps the original).
                    int macrosBefore = MacroLibrary.All().Count;
                    var copyBox = Answering("Duplicar", delegate { InvokeForm(form, "SaveCopy", new Type[0]); });
                    Assert(copyBox != null, "Duplicar não perguntou o nome");
                    Assert(File.Exists(FlowLibrary.PathFor("Farm com boss cópia")), "Duplicar com um fluxo na vaga não copiou o fluxo");
                    Equal(macrosBefore, MacroLibrary.All().Count, "Duplicar com um fluxo na vaga fez um macro em vez do fluxo");
                    Equal(fPath, SlotString(Slot(form, 0), "FlowPath"), "Duplicar trocou o fluxo da vaga");

                    GoTo(form, "biblioteca");
                    var lib = PageOf(form, "biblioteca");
                    ((TextField)PageField(lib, "_txtName")).Text = "Farm Base Novo";
                    CallHidden(lib, "DoRename");
                    string renamed = MacroLibrary.PathFor("Farm Base Novo");
                    Assert(File.Exists(renamed), "a Biblioteca não renomeou o macro (a sonda não provaria nada)");
                    Equal("Farm Base Novo.json", Flow.Load(fPath).Main, "o fluxo não seguiu o macro renomeado");
                    GoTo(form, "controle");
                    slot = Slot(form, 0);
                    Assert(SlotHasFlow(slot), "a vaga perdeu o fluxo quando o macro principal foi renomeado");
                    Equal(renamed, SlotString(slot, "FlowMainPath"), "a vaga não seguiu o macro principal renomeado");

                    GoTo(form, "biblioteca");
                    lib = PageOf(form, "biblioteca");
                    var asked = Answering("Cancelar", delegate { CallHidden(lib, "DoRemove"); });
                    Assert(asked != null, "mandar para a Lixeira um macro usado por fluxo não avisou");
                    StringContains(string.Join(" ", asked), "Farm com boss", "o aviso não diz qual fluxo usa o macro");
                    Assert(File.Exists(renamed), "Cancelar mandou o macro para a Lixeira");
                    // "Tirar a proteção da janela" (the Biblioteca's and the
                    // drawer's) changes the file the flow runs: it says so.
                    string bound = File.ReadAllText(renamed);
                    var unbindAsked = Answering("Cancelar", delegate { LibraryPage.Unbind((IPageHost)form, renamed, false, "jogo de teste"); });
                    Assert(unbindAsked != null, "Tirar a proteção da janela não perguntou (a prova não provaria nada)");
                    StringContains(string.Join(" ", unbindAsked), "Farm com boss", "tirar a proteção de um macro usado por fluxo não disse qual fluxo o usa");
                    Equal(bound, File.ReadAllText(renamed), "Cancelar tirou a proteção do macro");

                    // "Usar na vaga" from the page; the flow renamed, then sent to
                    // its Lixeira: the slot follows, and keeps the main macro.
                    GoTo(form, "fluxos");
                    InvokeForm(form, "ClearSelectedSlot", new Type[0]);
                    string why;
                    Assert(((IPageHost)form).UseFlow(fPath, out why), "Usar na vaga recusou: " + why);
                    Equal("controle", FormField<string>(form, "_page"), "Usar na vaga não voltou ao Controle");
                    Assert(SlotHasFlow(Slot(form, 0)), "Usar na vaga não pôs o fluxo na vaga");
                    string renamedFlow = FlowLibrary.Rename(fPath, "Farm com boss novo");
                    ((IPageHost)form).FlowMoved(fPath, renamedFlow);
                    Equal(renamedFlow, SlotString(Slot(form, 0), "FlowPath"), "a vaga não seguiu o fluxo renomeado");
                    Assert(SlotHasFlow(Slot(form, 0)), "o fluxo renomeado saiu da vaga");
                    Assert(FlowLibrary.Trash(renamedFlow), "não consegui mandar o fluxo para a Lixeira");
                    ((IPageHost)form).FlowMoved(renamedFlow, null);
                    slot = Slot(form, 0);
                    Assert(!SlotHasFlow(slot), "o fluxo mandado para a Lixeira continuou na vaga");
                    Equal(renamed, SlotString(slot, "Path"), "a vaga não ficou com o macro principal quando o fluxo saiu");

                    // The macro in the Lixeira, which the copy of the flow still
                    // waits for: "Apagar de vez" and "Esvaziar a lixeira" say
                    // that flow loses it for good.
                    InvokeForm(form, "ClearSelectedSlot", new Type[0]);
                    GoTo(form, "biblioteca");
                    lib = PageOf(form, "biblioteca");
                    Assert(MacroLibrary.Trash(renamed), "não consegui mandar o macro para a Lixeira");
                    LibraryTrash36(lib, true);
                    Assert((bool)PageField(lib, "_inTrash"), "a Lixeira não abriu");
                    var inTrash = (List<LibraryEntry>)PageField(lib, "_shown");
                    int trashedAt = inTrash.FindIndex(x => x.Name == "Farm Base Novo");
                    Assert(trashedAt >= 0, "o macro não apareceu na Lixeira");
                    ((LibraryPage.MacroList)PageField(lib, "_list")).SelectedIndex = trashedAt;
                    var deleteAsked = Answering("Cancelar", delegate { CallHidden(lib, "DoDeleteForever"); });
                    Assert(deleteAsked != null, "Apagar de vez não perguntou (a prova não provaria nada)");
                    StringContains(string.Join(" ", deleteAsked), "Farm com boss cópia", "Apagar de vez não disse qual fluxo ainda espera pelo macro");
                    var emptyAsked = Answering("Cancelar", delegate { CallHidden(lib, "DoEmptyTrash"); });
                    Assert(emptyAsked != null, "Esvaziar a lixeira não perguntou (a prova não provaria nada)");
                    StringContains(string.Join(" ", emptyAsked), "Farm com boss cópia", "Esvaziar a lixeira não disse qual fluxo ainda espera por um macro dela");
                    Assert(MacroLibrary.Trashed().Exists(x => x.Name == "Farm Base Novo"), "Cancelar apagou o macro da Lixeira");
                    form.Hide();
                }
            }
            finally
            {
                FreshFlows();
                DeleteMacros("Farm Base");
                ResetFormState();
            }
        }

        // ---------------- Trazer de outra versão ----------------

        // The flows of an older copy come along, pointing at their macros as
        // they came in (a different macro here makes the one brought numbered,
        // and the flow points at the number); a second time brings nothing new.
        private static void TestBringFlowsFromOtherCopy()
        {
            FreshBox();
            FreshFlows();
            string oldRoot = Path.Combine(ImportBox, "antiga", "MacroTouch");
            try
            {
                Directory.CreateDirectory(Path.Combine(oldRoot, "Macros"));
                Directory.CreateDirectory(Path.Combine(oldRoot, "Fluxos"));
                var theirs = ClientMacro("Farm Trazido", 3);
                theirs.Steps[0].X = 333;
                theirs.Save(Path.Combine(oldRoot, "Macros", "Farm Trazido.json"));
                var old = new Flow { Name = "Fluxo trazido", Main = "Farm Trazido.json" };
                old.Save(Path.Combine(oldRoot, "Fluxos", "Fluxo trazido.json"));
                SaveMacro(ClientMacro("Farm Trazido", 5), "Farm Trazido");   // a different one here, same name
                var result = Importer.Copy(new Importer.Source { Root = oldRoot }, Settings.Dir, false, false);
                Equal(1, result.Flows, "o fluxo da outra cópia não veio: " + result.Summary());
                var brought = Flow.Load(Path.Combine(FlowLibrary.Dir, "Fluxo trazido.json"));
                Assert(brought != null, "o fluxo trazido não está na pasta Fluxos");
                Assert(brought.Main != "Farm Trazido.json" && brought.Main.StartsWith("Farm Trazido"), "o fluxo trazido não aponta para o macro que veio numerado: " + brought.Main);
                Equal(333, Macro.Load(Path.Combine(MacroLibrary.Dir, brought.Main)).Steps[0].X, "o fluxo trazido aponta para o macro errado");
                StringContains(result.Summary(), "1 fluxo", "o resumo não conta o fluxo");
                var again = Importer.Copy(new Importer.Source { Root = oldRoot }, Settings.Dir, false, false);
                Equal(0, again.Flows, "trazer de novo fez outra cópia do fluxo");
                Equal(1, again.FlowsSame, "trazer de novo não reconheceu o fluxo que já estava aqui");
            }
            finally
            {
                if (Directory.Exists(ImportBox)) Directory.Delete(ImportBox, true);
                FreshFlows();
                DeleteMacros("Farm Trazido");
            }
        }

        // ---------------- left out of the pictures ----------------

        // Live, on the screen: a plain window of a colour is in the picture
        // the flow takes (the positive probe); the same window left out of the
        // captures is not. The rehearsal's bar and outlines are left out that
        // way, and the main window only while a flow runs on the PC.
        private static void TestRehearsalLeftOutOfPictures()
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            var spot = new Rectangle(wa.Left + wa.Width / 2 - 60, wa.Top + wa.Height / 2 - 40, 120, 80);
            var probe = Color.FromArgb(7, 250, 190);
            Func<bool, bool> seenWith = delegate(bool exclude)
            {
                using (var w = new QuietForm { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, TopMost = true, StartPosition = FormStartPosition.Manual, BackColor = probe })
                {
                    w.Bounds = spot;
                    var h = w.Handle;
                    if (exclude) Assert(Native.TryExcludeFromCapture(h), "o Windows recusou deixar a janela fora das fotos");
                    w.Show();
                    w.Refresh();
                    PumpFor(90);
                    bool seen;
                    using (var shot = Snapshot.OfScreen(spot)) seen = MostlyColour(shot, probe);
                    w.Hide();
                    return seen;
                }
            };
            Assert(seenWith(false), "a sonda positiva falhou: uma janela comum não apareceu na foto da tela (algo cobre o centro da tela?)");
            Assert(!seenWith(true), "a janela deixada fora das fotos apareceu na foto da tela");

            var settings = new Settings();
            var theme = Theme.Resolve(settings);
            // The outlines themselves, drawn over that spot: in the picture
            // when not left out (the probe), absent when left out.
            var solid = new Pixels(40, 40);
            for (int i = 0; i < solid.Bgr.Length; i += 3) { solid.Bgr[i] = probe.B; solid.Bgr[i + 1] = probe.G; solid.Bgr[i + 2] = probe.R; }
            Func<bool, bool> outlinesSeen = delegate(bool keepExcluded)
            {
                using (var ov = new RehearsalOverlay(theme))
                {
                    var h = ov.Handle;
                    uint aff;
                    Assert(Native.GetWindowDisplayAffinity(h, out aff) && aff == Native.WDA_EXCLUDEFROMCAPTURE && ov.Excluded,
                           "os contornos do ensaio não ficaram fora das fotos da tela");
                    if (!keepExcluded) Native.TrySetExcludedFromCapture(h, false);
                    ov.Render(new OverlayScene { Screen = spot, View = new Size(40, 40), Frozen = solid });
                    Native.TrySetCloaked(h, false);   // the tests keep it cloaked: shown for this look only
                    ov.Refresh();
                    PumpFor(90);
                    bool seen;
                    using (var shot = Snapshot.OfScreen(Rectangle.Inflate(spot, -8, -8))) seen = MostlyColour(shot, probe);
                    ov.Clear();
                    return seen;
                }
            };
            Assert(outlinesSeen(false), "a sonda falhou: os contornos, sem ficar fora das fotos, não apareceram na foto da tela");
            Assert(!outlinesSeen(true), "os contornos do ensaio apareceram na foto que o fluxo compara");
            using (var bar = new RehearsalBar(theme, settings, "Fluxo", "F5", "F6"))
            {
                var h = bar.Handle;
                uint aff;
                Assert(Native.GetWindowDisplayAffinity(h, out aff) && aff == Native.WDA_EXCLUDEFROMCAPTURE && bar.Excluded, "a faixa do ensaio não ficou fora das fotos da tela");
            }

            ResetFormState();
            FreshFlows();
            SaveMacro(ClientMacro("Fora da foto", 2), "Fora da foto");
            var f = new Flow { Name = "Fora da foto", Main = "Fora da foto.json" };
            string fPath = FlowLibrary.Save(f, "Fora da foto");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(120);
                    var args = new object[] { fPath, null };
                    Assert((bool)InvokeForm(form, "LoadFlowIntoSelected", new[] { typeof(string), typeof(string).MakeByRefType() }, args), "o fluxo não entrou na vaga: " + args[1]);
                    uint aff;
                    Native.GetWindowDisplayAffinity(form.Handle, out aff);
                    Equal(Native.WDA_NONE, aff, "a janela ficou fora das fotos sem nada rodando");
                    SetRunning(form, 0, true);
                    InvokeForm(form, "SyncCaptureExclusion", new Type[0]);
                    Native.GetWindowDisplayAffinity(form.Handle, out aff);
                    Equal(Native.WDA_EXCLUDEFROMCAPTURE, aff, "com um fluxo rodando no PC, a janela do app ficou nas fotos que ele compara");
                    SetRunning(form, 0, false);
                    InvokeForm(form, "SyncCaptureExclusion", new Type[0]);
                    Native.GetWindowDisplayAffinity(form.Handle, out aff);
                    Equal(Native.WDA_NONE, aff, "depois do fluxo, a janela continuou fora das fotos");
                    form.Hide();
                }
            }
            finally
            {
                FreshFlows();
                DeleteMacros("Fora da foto");
                ResetFormState();
            }
        }

        // A window of another program standing in for the game: a plain white
        // Win32 window (not a form of this app, so the app leaves it alone).
        private sealed class WhiteGame : NativeWindow, IDisposable
        {
            public WhiteGame(Rectangle at)
            {
                const int WS_POPUP = unchecked((int)0x80000000), WS_VISIBLE = 0x10000000, SS_WHITERECT = 0x6;
                CreateHandle(new CreateParams
                {
                    ClassName = "STATIC", Caption = "", X = at.X, Y = at.Y, Width = at.Width, Height = at.Height,
                    Style = WS_POPUP | WS_VISIBLE | SS_WHITERECT, ExStyle = Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST | Native.WS_EX_NOACTIVATE
                });
            }
            public void Dispose() { if (Handle != IntPtr.Zero) DestroyHandle(); }
        }

        // "Testar agora" (a step's or a reaction's) looks at the game without
        // the app's own windows: one over the game is in a plain grab (the
        // probe) and not in the clean one, which shows the game; afterwards
        // the window is in the pictures again (a print shows it).
        private static void TestTestNowLeavesAppWindowsOut()
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            var at = new Rectangle(wa.Left + wa.Width / 2 - 110, wa.Top + wa.Height / 2 - 80, 220, 160);
            var probe = Color.FromArgb(7, 250, 190);
            Pixels plain = null, clean = null;
            bool plainOk, cleanOk;
            IntPtr dialogHandle;
            using (var game = new WhiteGame(at))
            using (var dialog = new QuietForm { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, TopMost = true, StartPosition = FormStartPosition.Manual, BackColor = probe })
            {
                dialog.Bounds = Rectangle.Inflate(at, -50, -40);
                dialog.Show();
                dialog.Refresh();
                PumpFor(80);
                var view = new DesktopGameView(delegate { return game.Handle; });
                Point o;
                plainOk = view.Grab(out plain, out o);
                cleanOk = CleanGrab.Grab(view, out clean, out o);
                dialogHandle = dialog.Handle;
                uint aff;
                Native.GetWindowDisplayAffinity(dialogHandle, out aff);
                dialog.Hide();
                Equal(Native.WDA_NONE, aff, "a janela do app continuou fora das fotos depois do Testar agora");
            }
            Assert(plainOk && plain != null, "não consegui a foto comum do jogo de teste");
            Assert(cleanOk && clean != null, "não consegui a foto limpa do jogo de teste");
            using (var b = plain.ToBitmap()) Assert(HasColour(b, probe), "a sonda falhou: a janela do app por cima não apareceu na foto comum");
            using (var b = clean.ToBitmap())
            {
                Assert(!HasColour(b, probe), "a janela do app apareceu na foto do Testar agora");
                Assert(MostlyColour(b, Color.White), "a foto do Testar agora não mostra o jogo");
            }
        }

        private static bool HasColour(Bitmap bmp, Color c)
        {
            for (int y = 2; y < bmp.Height - 2; y += 3)
                for (int x = 2; x < bmp.Width - 2; x += 3)
                {
                    var p = bmp.GetPixel(x, y);
                    if (Math.Abs(p.R - c.R) <= 3 && Math.Abs(p.G - c.G) <= 3 && Math.Abs(p.B - c.B) <= 3) return true;
                }
            return false;
        }

        private static bool MostlyColour(Bitmap bmp, Color c)
        {
            if (bmp == null) return false;
            int hit = 0, total = 0;
            for (int y = 4; y < bmp.Height - 4; y += 4)
                for (int x = 4; x < bmp.Width - 4; x += 4)
                {
                    var p = bmp.GetPixel(x, y);
                    total++;
                    if (Math.Abs(p.R - c.R) <= 3 && Math.Abs(p.G - c.G) <= 3 && Math.Abs(p.B - c.B) <= 3) hit++;
                }
            return total > 0 && hit * 2 > total;
        }
    }
}
