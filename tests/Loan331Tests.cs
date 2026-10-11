using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.3.1, after the independent reviews: the page waits while BlueStacks
    // is asked, the keys go back to the page after a late refusal, the slot
    // lent is saved as it was and comes back with its own speed, the
    // rehearsal's result acts on the slot rehearsed, a close given up keeps
    // the loan until the run ends, and the bar and the end banner fit at
    // 100%, 125% and 150%.
    internal static partial class RegressionTests
    {
        // A recording asked on the Fluxos page for an emulator waits for
        // BlueStacks: the page says so and takes no clicks ("Usar na vaga",
        // renaming, the Lixeira undid or kept the loan meanwhile); refused
        // after the answer, the page is back, says why, and the keys are the
        // page's again (a capital S typed in a name started a recording).
        private static void TestPageWaitsForEmulator()
        {
            var rig = new TakeRig("Fluxo do emulador", 0, false);
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    Application.DoEvents();
                    var page = (FlowsPage)PageOf(form, "fluxos");
                    page.OpenOn(rig.FlowPath, null, false);
                    GoTo(form, "fluxos");
                    rig.Front = form.Handle;   // the app in front
                    var keys = FormField<HotkeyManager>(form, "_hotkeys");
                    var takes = typeof(MainForm).GetField("_pendingTake", Hidden);
                    var probes = FormField<int[]>(form, "_playProbe");

                    // Asked, and BlueStacks not answered yet (as RecordRound leaves it).
                    InvokeForm(form, "RegisterHotkeys", new Type[0]);
                    Assert(keys.IsOn(HotkeyManager.IdPlay), "as teclas não foram registradas para a gravação (a prova não valeria)");
                    takes.SetValue(form, NewTake(form, 0, rig.FlowPath, true));
                    probes[0] = 7;
                    InvokeForm(form, "SyncPageWait", new Type[0]);
                    Assert(page.WaitingNow, "a página não esperou o BlueStacks");
                    Assert(!page.Enabled, "esperando o BlueStacks, a página continuou aceitando cliques");
                    StringContains(PageField<TextLabel>(page, "_msg").Text, "Esperando o BlueStacks", "a página não disse que espera o BlueStacks");

                    // Refused after the answer: the page is back and says why; the keys go.
                    probes[0] = 0;
                    InvokeForm(form, "DropPendingRehearsal", new[] { typeof(int) }, 0);
                    InvokeForm(form, "RefusePlay", new[] { Slot(form, 0).GetType(), typeof(bool), typeof(string), typeof(string) },
                               Slot(form, 0), true, "BlueStacks fechado", "Abra o BlueStacks e tente de novo.");
                    Assert(!page.WaitingNow && page.Enabled, "recusada a gravação, a página continuou esperando");
                    StringContains(PageField<TextLabel>(page, "_msg").Text, "BlueStacks fechado", "a recusa não foi dita na página");
                    Assert(!keys.IsOn(HotkeyManager.IdPlay) && !keys.IsOn(HotkeyManager.IdRecord),
                           "recusada depois da resposta do BlueStacks, as teclas continuaram presas na página");

                    // Cancelled by the emergency key while waiting: the page is back too.
                    takes.SetValue(form, NewTake(form, 0, rig.FlowPath, true));
                    probes[0] = 8;
                    InvokeForm(form, "SyncPageWait", new Type[0]);
                    Assert(!page.Enabled, "a segunda espera não travou a página (a prova não valeria)");
                    InvokeForm(form, "StopAll", new Type[0]);
                    Assert(!page.WaitingNow && page.Enabled, "a tecla de emergência deixou a página esperando");
                    form.Hide();
                }
            }
            finally { rig.Dispose(); }
        }

        // The slot lent to a recording or a rehearsal: settings.json keeps what
        // it had (the app dying meanwhile opened with the flow in it for good,
        // and the memory of each mode changed); an empty slot comes back with
        // its own speed and repeat, not the flow's.
        private static void TestLoanSavedAsBefore()
        {
            var rig = new TakeRig("Fluxo emprestado", 0, false);
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    Application.DoEvents();
                    var lend = typeof(MainForm).GetMethod("LendSelectedSlot", Hidden);
                    Func<bool> lendIt = delegate
                    {
                        var args = new object[] { rig.FlowPath, null };
                        bool ok = (bool)lend.Invoke(form, args);
                        Assert(ok, "a vaga não foi emprestada: " + args[1]);
                        return ok;
                    };

                    // A macro in the slot: while lent, the file says the macro.
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, rig.SlotPath);
                    var before = SavedSettings();
                    lendIt();
                    Assert(SlotHasFlow(Slot(form, 0)), "o fluxo não entrou na vaga emprestada (a prova não valeria)");
                    InvokeForm(form, "PersistSlots", new Type[0]);
                    var during = SavedSettings();
                    Equal("", during.Slot1Flow, "emprestada, a vaga foi guardada com o fluxo");
                    Equal(before.Slot1Path, during.Slot1Path, "emprestada, a vaga foi guardada com outro macro");
                    Assert(Path.GetFileName(during.Slot1Path) == Path.GetFileName(rig.SlotPath), "antes do empréstimo a vaga já não tinha o macro (a prova não valeria): " + during.Slot1Path);
                    Equal(before.Slot1Pc, during.Slot1Pc, "emprestada, a memória do modo PC foi trocada no arquivo");
                    Equal(before.Slot1Emu, during.Slot1Emu, "emprestada, a memória do modo emulador foi trocada no arquivo");
                    InvokeForm(form, "ReturnLoan", new[] { typeof(bool) }, false);
                    SlotHolds(form, rig.SlotPath, "vaga emprestada de volta");

                    // "Usar na vaga" while lent: the person's choice stays (the loan ends there).
                    lendIt();
                    string why;
                    Assert(((IPageHost)form).UseFlow(rig.FlowPath, out why), "Usar na vaga foi recusado: " + why);
                    InvokeForm(form, "ReturnLoan", new[] { typeof(bool) }, false);
                    Assert(SlotHasFlow(Slot(form, 0)), "Usar na vaga durante o empréstimo foi desfeito pela devolução");
                    Equal(Path.GetFileName(rig.FlowPath), SavedSettings().Slot1Flow, "Usar na vaga durante o empréstimo não ficou nas configurações");

                    // An empty slot of its own speed and repeat: back with them.
                    InvokeForm(form, "PutBlankMacroInSlot", new[] { typeof(int), typeof(string) }, 0, "desktop");
                    var blank = (Macro)Slot(form, 0).GetType().GetField("Macro").GetValue(Slot(form, 0));
                    blank.Speed = 3;
                    blank.LoopMode = "time";
                    blank.MaxMinutes = 7;
                    InvokeForm(form, "PersistSlots", new Type[0]);
                    lendIt();
                    var lent = (Macro)Slot(form, 0).GetType().GetField("Macro").GetValue(Slot(form, 0));
                    Assert(!ReferenceEquals(lent, blank), "o fluxo não entrou na vaga vazia (a prova não valeria)");
                    Assert(Math.Abs(lent.Speed - 3) > 0.001 && lent.MaxMinutes != 7, "o principal do fluxo tem a velocidade e o tempo da vaga vazia (a prova não valeria)");
                    InvokeForm(form, "PersistSlots", new Type[0]);
                    Equal("", SavedSettings().Slot1Path, "emprestada, a vaga vazia foi guardada com o macro do fluxo");
                    InvokeForm(form, "ReturnLoan", new[] { typeof(bool) }, false);
                    var back = (Macro)Slot(form, 0).GetType().GetField("Macro").GetValue(Slot(form, 0));
                    Assert(!SlotHasFlow(Slot(form, 0)), "a vaga vazia não foi devolvida");
                    Assert(back.IsEmpty, "a vaga vazia voltou com um macro");
                    Assert(Math.Abs(back.Speed - 3) < 0.001, "a vaga vazia voltou com a velocidade do fluxo (" + back.Speed + ")");
                    Equal("time", back.LoopMode, "a vaga vazia voltou com a repetição do fluxo");
                    Equal(7, back.MaxMinutes, "a vaga vazia voltou com o tempo do fluxo");
                    form.Hide();
                }
            }
            finally { rig.Dispose(); }
        }

        // The result uses the existing PC execution channel even when the
        // other Controle slot was selected meanwhile. Neither choice is
        // replaced by the independently executed flow.
        private static void TestRehearsalResultOnItsSlot()
        {
            var rig = new TakeRig("Fluxo ensaiado", 30, false);
            try
            {
                rig.S.TwoSlots = true;
                Assert(rig.S.Save(), "settings não salvou: " + Settings.LastSaveError);
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    Application.DoEvents();
                    Assert((bool)typeof(MainForm).GetProperty("TwoSlots", Hidden).GetValue(form, null), "as duas vagas não ligaram (a prova não valeria)");
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, rig.SlotPath);
                    var original0 = Slot(form, 0);
                    var original1 = Slot(form, 1);
                    var player0 = original0.GetType().GetField("Player").GetValue(original0);
                    var host = (IPageHost)form;
                    string path0 = host.SlotPath(0), path1 = host.SlotPath(1);
                    string flow0 = host.SlotFlowPath(0), flow1 = host.SlotFlowPath(1);
                    var before = SavedSettings();
                    byte[] macroBefore = File.ReadAllBytes(rig.SlotPath);
                    var rehType = typeof(MainForm).GetNestedType("Rehearsal", BindingFlags.NonPublic);
                    var done = Activator.CreateInstance(rehType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                                                        new object[] { form, 0, rig.FlowPath, true }, null);
                    // The other slot chosen during the rehearsal.
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 1);
                    Equal(1, FormField<int>(form, "_sel"), "a outra vaga não foi escolhida (a prova não valeria)");
                    rehType.GetMethod("ActOn", Hidden).Invoke(done, new object[] { "run" });
                    Assert(PumpUntil(delegate { return host.FlowIsRunning(rig.FlowPath); }, 3000),
                           "Rodar de verdade não iniciou o fluxo: " + FormField<TextLabel>(form, "lblStatus").Text + " · " + FormField<TextLabel>(form, "lblInfo").Text);
                    Equal(0, FormField<int>(form, "_flowSessionIndex"), "Rodar de verdade iniciou no canal não ensaiado");
                    Assert(SlotHasFlow(Slot(form, 0)) && ReferenceEquals(player0, Slot(form, 0).GetType().GetField("Player").GetValue(Slot(form, 0))),
                           "Rodar de verdade não reutilizou o Player do canal PC ensaiado");
                    Assert(!SlotHasFlow(Slot(form, 1)), "Rodar de verdade pôs o fluxo na outra vaga");
                    Assert(ReferenceEquals(original1, Slot(form, 1)), "Rodar de verdade substituiu a outra vaga");
                    Equal(path0, host.SlotPath(0), "Rodar de verdade substituiu a escolha PC do Controle");
                    Equal(path1, host.SlotPath(1), "Rodar de verdade substituiu a escolha da outra vaga");
                    Equal(flow0, host.SlotFlowPath(0), "Rodar de verdade associou o fluxo ao Controle");
                    Equal(flow1, host.SlotFlowPath(1), "Rodar de verdade alterou o fluxo da outra vaga");
                    Assert(PumpUntil(delegate { return (bool)Slot(form, 0).GetType().GetField("Running").GetValue(Slot(form, 0)); }, 3000),
                           "Rodar de verdade não rodou a vaga ensaiada");
                    InvokeForm(form, "StopAll", new Type[0]);
                    Assert(PumpUntil(delegate { return !(bool)Slot(form, 0).GetType().GetField("Running").GetValue(Slot(form, 0)); }, 5000),
                           "a vaga ensaiada não parou");
                    Assert(PumpUntil(delegate { return ReferenceEquals(original0, Slot(form, 0)); }, 3000), "parado, o canal PC não devolveu a referência original do Controle");
                    Assert(ReferenceEquals(original1, Slot(form, 1)), "parado, a outra vaga perdeu sua referência");
                    Equal(1, FormField<int>(form, "_sel"), "parado, o Controle não voltou à vaga selecionada antes do resultado");
                    Equal(before.Slot1Path, SavedSettings().Slot1Path, "o resultado gravou por cima da escolha PC persistida");
                    Equal(before.Slot1Flow, SavedSettings().Slot1Flow, "o resultado associou o fluxo à escolha PC persistida");
                    Equal(before.Slot2Path, SavedSettings().Slot2Path, "o resultado gravou por cima da outra escolha persistida");
                    Equal(before.Slot2Flow, SavedSettings().Slot2Flow, "o resultado alterou o fluxo persistido da outra vaga");
                    Assert(SameBytes(macroBefore, File.ReadAllBytes(rig.SlotPath)), "o resultado modificou os passos do macro original");
                    form.Hide();
                }
            }
            finally { rig.Dispose(); }
        }

        // Closing the app while the slot is lent and giving up ("Não": a
        // player that did not stop in time, a slow input) keeps the slot lent
        // until that run ends; it was given back before the question, with the
        // player still running. The run that will not stop is a stand-in thread.
        private static void TestCloseGivenUpKeepsLoan()
        {
            var rig = new TakeRig("Fluxo do fechar", 0, false);
            bool asked = false;
            MainForm.ClosingPromptForTests = delegate(string message) { asked = true; return DialogResult.No; };
            var stuck = new Thread(delegate() { Thread.Sleep(4500); }) { IsBackground = true };
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    Application.DoEvents();
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, rig.SlotPath);
                    var lend = typeof(MainForm).GetMethod("LendSelectedSlot", Hidden);
                    var args = new object[] { rig.FlowPath, null };
                    Assert((bool)lend.Invoke(form, args), "a vaga não foi emprestada: " + args[1]);
                    var slot = Slot(form, 0);
                    var player = (Player)slot.GetType().GetField("Player").GetValue(slot);
                    var runThread = typeof(Player).GetField("_thread", Hidden);
                    stuck.Start();
                    runThread.SetValue(player, stuck);
                    SetRunning(form, 0, true);
                    form.Close();
                    Assert(asked, "fechar com o jogador preso não perguntou (a prova não valeria)");
                    Assert(!form.IsDisposed, "o app fechou mesmo com Não");
                    Assert(SlotHasFlow(slot), "desistir de fechar devolveu a vaga com o fluxo ainda terminando");
                    Assert(FormField<object>(form, "_loan") != null, "desistir de fechar esqueceu o empréstimo");
                    // That run ends: the slot comes back as it was.
                    stuck.Join();
                    runThread.SetValue(player, null);
                    SetRunning(form, 0, false);
                    InvokeForm(form, "ReturnLoan", new[] { typeof(bool) }, false);
                    SlotHolds(form, rig.SlotPath, "fechar e desistir");
                    MainForm.ClosingPromptForTests = null;
                    form.Hide();
                }
            }
            finally
            {
                MainForm.ClosingPromptForTests = null;
                rig.Dispose();
            }
        }

        // The main window as the app has it (Opacity 100%: not layered), hidden
        // by a recording. Windows answers 0 for such a window while it is off
        // the screen and keeps it out of the prints all the same (a layered
        // window, the tests' usual one at Opacity 0, is answered the truth: it
        // hid this). Back on the screen, it must be back in the prints: 3.3.1
        // as delivered left it out (black in the person's print). Cloaked here
        // (nothing shows on the screen).
        private static void TestPrintsBackOnPlainWindow()
        {
            var rig = new TakeRig("Fluxo do print", 0, false);
            MainForm.ShowViewerForTests = delegate(RecordingViewer v) { return null; };
            var asked = new List<bool>();
            var trace = new List<string>();
            MainForm.SetExclusionForTests = delegate(IntPtr h, bool want)
            {
                asked.Add(want);
                bool shown = Native.IsWindowVisible(h);
                bool took = Native.TrySetExcludedFromCapture(h, want);
                uint after;
                bool read = Native.GetWindowDisplayAffinity(h, out after);
                trace.Add((want ? "liga" : "desliga") + (shown ? " visível" : " fora da tela") + (took ? " aceito" : " RECUSADO") + " → " + (read ? "0x" + after.ToString("X") : "?"));
                return took;
            };
            try
            {
                using (var form = new MainForm())
                {
                    var made = form.Handle;
                    Assert(Native.TrySetCloaked(form.Handle, true), "não consegui encobrir a janela de teste (ela apareceria na tela)");
                    form.Opacity = 1.0;
                    form.Show();
                    Assert(PumpUntil(delegate { return (GetWindowLong(form.Handle, -20) & 0x80000) == 0 && form.Opacity >= 1.0; }, 3000),
                           "a janela de teste ficou em camadas (a prova não valeria)");
                    Assert(Native.IsCloaked(form.Handle), "a janela de teste deixou de estar encoberta");
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, rig.SlotPath);
                    var page = (FlowsPage)PageOf(form, "fluxos");
                    page.OpenOn(rig.FlowPath, null, false);
                    GoTo(form, "fluxos");
                    ClickControl(FlowRunControl3511<IconButton>(page, "_paneRecord"));
                    var take = ActiveTake(form);
                    Assert(take != null, "a gravação não começou: " + PageField<TextLabel>(page, "_msg").Text);
                    Assert(!form.Visible && !Native.IsWindowVisible(form.Handle), "a janela ficou à vista durante a gravação (a prova não valeria)");
                    Assert(asked.Contains(true), "a gravação não tirou a janela dos prints (a prova não valeria)");
                    var rec = TakeRecorder(take);
                    Assert(PumpUntil(delegate { return rec.Now().Shots >= 2; }, 8000), "a gravação não tirou fotos");
                    CallHidden(take, "Stop");
                    Assert(PumpUntil(delegate { return ActiveTake(form) == null && form.Visible; }, 10000), "a gravação não terminou");
                    Assert(Native.IsWindowVisible(form.Handle) && Native.IsCloaked(form.Handle), "a janela não voltou (ou deixou de estar encoberta)");
                    PumpFor(60);
                    Assert(!form.ExcludedFromCaptureNow, "depois da gravação, a janela (sem camadas, como no app) ficou fora dos prints; pedidos: " + string.Join(" | ", trace.ToArray()));
                    Assert(!trace.Exists(t => t.Contains("fora da tela")), "o app pediu ao Windows com a janela fora da tela: " + string.Join(" | ", trace.ToArray()));
                    // Shown again with the app not activated (the game stays in front): the
                    // window asks as it comes back (nothing else would).
                    Assert(Native.TrySetExcludedFromCapture(form.Handle, true) && form.ExcludedFromCaptureNow, "não consegui deixar a janela fora dos prints (a prova não valeria)");
                    form.Hide();
                    PumpFor(20);
                    form.Show();
                    PumpFor(40);
                    Assert(Native.IsWindowVisible(form.Handle), "a janela não reapareceu");
                    Assert(!form.ExcludedFromCaptureNow, "a janela reaparecida (sem o app ser ativado) não voltou aos prints");
                    // Left out by something that could not ask (a run ended minimized):
                    // the app activated asks again.
                    Assert(Native.TrySetExcludedFromCapture(form.Handle, true) && form.ExcludedFromCaptureNow, "não consegui deixar a janela fora dos prints (a prova não valeria)");
                    CallHidden(form, "WndProc", Message.Create(form.Handle, Native.WM_ACTIVATEAPP, (IntPtr)1, IntPtr.Zero));
                    Assert(!form.ExcludedFromCaptureNow, "o app ativado não voltou aos prints");
                    form.Hide();
                }
            }
            finally
            {
                MainForm.SetExclusionForTests = null;
                rig.Dispose();
            }
        }

        // The recording's bar and the banner of one that stopped by itself,
        // with long words, at 100%, 125% and 150% (boxes and text): nothing
        // cut, nothing over another (they never went through the check).
        private static void TestTakeBarAndBannerLayout()
        {
            const string name = "Fluxo da faixa com um nome comprido para a barra de cima";
            var rig = new TakeRig(name, 0, false);
            try
            {
                var theme = Theme.Resolve(rig.S);
                var rec = MakeRecordingAt(DateTime.Now.AddMinutes(-2), 24);
                var wide = new Hotkey(Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT, Keys.F10).Display();
                Action<string> check = delegate(string at)
                {
                    using (var bar = new TakeBar(theme, rig.S, name, wide))
                    {
                        bar.SetState("Gravando · 12:34", "240 fotos · 37 MB · o Principal com um nome comprido joga; você só olha",
                                     "A faixa cobre 3 cliques do Principal: arraste-a pela barra de cima para fora do jogo (um clique nela para a gravação).",
                                     true, true, true);
                        bar.SetProgress(0.6);
                        bar.Show();
                        PumpFor(60);
                        CheckLayout(bar, "faixa a " + at);
                        foreach (var c in Tree(bar))
                            if (c.GetType().Name == "ShotBox" || c.GetType().Name == "LimitBar") Assert(!c.TabStop, "Tab para em " + c.GetType().Name + ", que só mostra");
                        // A name longer than the bar ends before the buttons: their corner is
                        // as it is with a one-letter name.
                        using (var small = new TakeBar(theme, rig.S, "F", wide))
                        {
                            small.Show();
                            small.Size = bar.Size;
                            PumpFor(40);
                            bar.Bar.Title = new string('W', 40) + " " + name;
                            bar.Bar.Invalidate();
                            PumpFor(20);
                            Equal(bar.Bar.Size, small.Bar.Size, "as barras de cima não têm o mesmo tamanho (a prova não valeria)");
                            using (var a = new Bitmap(bar.Bar.Width, bar.Bar.Height))
                            using (var b = new Bitmap(small.Bar.Width, small.Bar.Height))
                            {
                                bar.Bar.DrawToBitmap(a, new Rectangle(0, 0, a.Width, a.Height));
                                small.Bar.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                                int from = a.Width - bar.Bar.LogicalToDeviceUnits(118), differs = 0, titleInk = 0;
                                for (int x = 0; x < a.Width; x++)
                                    for (int y = 1; y < a.Height - 2; y++)
                                    {
                                        bool same = a.GetPixel(x, y).ToArgb() == b.GetPixel(x, y).ToArgb();
                                        if (x >= from && !same) differs++;
                                        if (x < from && !same) titleInk++;
                                    }
                                Assert(titleInk > 0, "o nome longo não foi desenhado (a prova não valeria)");
                                Equal(0, differs, "o nome longo passou por baixo dos botões da barra de cima");
                            }
                        }
                    }
                    using (var v = new RecordingViewer(theme, rig.S, rec, rig.FlowPath, null, 0))
                    {
                        v.End = new MainForm.TakeEnd
                        {
                            Reason = "Parado: alvo mudou",
                            Detail = "Passo 1: um clique não chegou ao jogo; outra janela estava na frente do ponto.",
                            Problem = true,
                            Pending = true,
                            BeforeText = "4:00, de 25/09 06:10"
                        };
                        v.KeepPending = delegate { return null; };
                        v.Show();
                        PumpFor(100);
                        Assert(v.BannerText.Length > 0 && v.KeepShown, "a janela não mostrou o aviso de que parou sozinha (a prova não valeria)");
                        foreach (var c in Tree(v))
                            if (c.GetType().Name == "EndBanner") Assert(!c.TabStop, "Tab para no aviso, que só mostra (os botões dele pegam o foco)");
                        // 3.5.2: at 150% the side is short with the banner: the hint goes,
                        // the note and the moments stay whole (the proof reaches that path).
                        if (at == "150%") Assert(v.SayDropped, "a 150% com o aviso, a frase da escolha da foto não saiu (a prova não valeria)");
                        CheckLayout(v, "janela da gravação com o aviso a " + at);
                        v.Close();
                    }
                };
                check("100%");
                foreach (var at in new[] { new { Dpi = 120.0, Scale = 1.25f }, new { Dpi = 144.0, Scale = 1.5f } })
                    AtDpi(at.Dpi, delegate
                    {
                        try
                        {
                            Draw.TextScale = at.Scale;
                            check((int)(at.Scale * 100) + "%");
                        }
                        finally { Draw.TextScale = 1f; }
                    });
            }
            finally { rig.Dispose(); }
        }
    }
}
