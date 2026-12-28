using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunFlowSession3511Tests()
        {
            Run("revisão global: botão da pílula repete o fluxo exibido com um lado só", TestDisplayedFlowReplay);
            Run("revisão global: voltar do teste no jogo abre o mapa fora da pílula", TestReturnFromCompactRehearsal);
            Run("3.5.11 sessao: fluxo roda sem trocar escolha ou persistencia do Controle", TestFlowChoicePreserved3511);
            Run("3.5.11 sessao: atalho contextual inicia fluxo e para mesmo em outra pagina", TestFlowContextKey3511);
            Run("3.5.11 sessao: PC usa canal existente e deixa emulador independente", TestFlowChannels3511);
            Run("3.5.11 sessao: espera ADB cancelada devolve referencia e rejeita resposta tardia", TestFlowProbeCancel3511);
            Run("3.5.11 sessao: resposta ADB consumida sem inicio devolve Controle sem atingir outra sessao", TestFlowProbeConsumed3511);
            Run("3.5.11 sessao: teste no jogo e fotos da rodada preservam Controle", TestFlowStudies3511);
            Run("3.5.11 sessao: PreparedFlow recusa caminho externo na persistencia", TestPreparedFlowSanitized3511);
            Run("3.5.11 sessao: Biblioteca renomeia e exclui fluxo preparado sem contexto obsoleto", TestPreparedFlowMoves3511);
            Run("3.5.11 sessao: inicio interrompido limpa Rodar Testar e Fotografar rodada", TestFlowStartRollback3511);
            Run("3.5.11 sessao: capturas antigas nao atingem fluxo ou Controle devolvido", TestFlowCaptureGeneration3511);
            Run("3.5.11 shell: paginas cabem na area util a 100 125 150 sem mudar Controle", TestFlowShellWidth3511);
        }

        private static void TestReturnFromCompactRehearsal()
        {
            WithLiveGame358(true, delegate(MainForm form, QuietForm game, ScriptedView view)
            {
                string path = FlowLibrary.Save(LiveFlow358("posicionamento 1.json"), "Voltar do ensaio");
                var type = typeof(MainForm).GetNestedType("Rehearsal", System.Reflection.BindingFlags.NonPublic);
                var rehearsal = Activator.CreateInstance(type, new object[] { form, 0, path, true });
                InvokeForm(form, "EnterCompact", new Type[0]);
                CallHidden(rehearsal, "ActOn", "back");
                Assert(!FormField<bool>(form, "_compact") && FormField<string>(form, "_page") == "fluxos", "a página ficou escondida atrás da pílula");
                Equal(Path.GetFileName(path), ((IPageHost)form).Settings.PreparedFlow, "o retorno preparou outro fluxo");
            });
        }
        private static void TestDisplayedFlowReplay()
        {
            WithLiveGame358(true, delegate(MainForm form, QuietForm game, ScriptedView view)
            {
                var host = (IPageHost)form;
                string original = MacroLibrary.PathFor("portal 2");
                InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, original);
                var path = FlowLibrary.Save(LiveFlow358("posicionamento 1.json"), "Fluxo da pílula");
                string why;
                Assert(host.RunFlow(path, out why), "não iniciou o cenário: " + why);
                Unseen358(form);
                Assert(PumpUntil(delegate { return host.FlowIsRunning(path); }, 3000), "fluxo não iniciou");
                host.StopFlow();
                Assert(PumpUntil(delegate { return !host.FlowIsRunning(path) && form.ResultPendingForTests; }, 5000), "resultado não exibido");
                Equal(original, host.SlotPath(0), "a escolha do Controle foi perdida");
                ClickControl(FormField<IconButton>(form, "btnCompactStop"));
                Assert(PumpUntil(delegate { return host.FlowIsRunning(path); }, 3000), "o botão abriu o macro da vaga");
                Equal(original, host.SlotPath(0), "repetir alterou a vaga");
                SendMessage(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdPlay, IntPtr.Zero);
                Assert(PumpUntil(delegate { return !host.FlowIsRunning(path); }, 5000), "o atalho não parou o fluxo exibido");
            });
        }

        private static void TestFlowChoicePreserved3511()
        {
            WithLiveGame358(true, delegate(MainForm form, QuietForm game, ScriptedView view)
            {
                string chosen = SaveMacro(StepsMacro("emulador escolhido 3511", "emulator"), "emulador escolhido 3511");
                NoAdbCheck3518(form);
                InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, chosen);
                var original = Slot(form, 0);
                var player = original.GetType().GetField("Player").GetValue(original);
                var originalMacro = original.GetType().GetField("Macro").GetValue(original);
                string path = FlowLibrary.Save(LiveFlow358("posicionamento 1.json"), "Sessao independente");
                var host = (IPageHost)form;
                var page = (FlowsPage)PageOf(form, "fluxos");
                page.OpenOn(path, null, false);
                GoTo(form, "fluxos");
                PumpFor(60);
                var settingsBefore = Settings.Load();
                Equal("emulator", settingsBefore.Target, "o Controle de partida não era o emulador");
                ClickControl(page.RunButton);
                Unseen358(form);
                Assert(PumpUntil(delegate { return host.FlowIsRunning(path); }, 3000), "fluxo nao iniciou");
                Equal("controle", FormField<string>(form, "_page"), "rodar o fluxo não voltou ao Controle");
                Equal("emulator", host.Settings.Target, "a troca de página gravou o destino temporário do fluxo");
                var runningSession = Slot(form, 0);
                InvokeForm(form, "ReturnFlowSession", new[] { typeof(bool) }, false);
                Assert(ReferenceEquals(runningSession, Slot(form, 0)) && host.FlowIsRunning(path), "a limpeza de uma espera devolveu uma sessao ainda rodando");
                Assert(!ReferenceEquals(original, Slot(form, 0)), "execucao usou o objeto de escolha do Controle");
                Assert(ReferenceEquals(player, Slot(form, 0).GetType().GetField("Player").GetValue(Slot(form, 0))), "fluxo criou um terceiro Player");
                Equal(1, (int)typeof(MainForm).GetProperty("CurrentModeIndex", Any358).GetValue(form, null), "sessao PC apareceu como emulador do Controle");
                Equal(chosen, host.SlotPath(0), "selecao do Controle mudou durante o fluxo");
                Assert(ReferenceEquals(originalMacro, original.GetType().GetField("Macro").GetValue(original)), "objeto do macro do Controle mudou");
                Assert((bool)InvokeForm(form, "PersistSlots", new Type[0]), "persistencia durante execucao falhou");
                var persisted = Settings.Load();
                Equal(settingsBefore.Slot1Path, persisted.Slot1Path, "persistencia guardou principal do fluxo no Controle");
                Equal(settingsBefore.Slot1Flow, persisted.Slot1Flow, "persistencia prendeu fluxo na vaga");
                Equal(settingsBefore.SelectedSlot, persisted.SelectedSlot, "persistencia trocou vaga selecionada");
                Equal(settingsBefore.Target, persisted.Target, "fluxo trocou o modo do Controle");
                host.StopFlow();
                Assert(PumpUntil(delegate { return !host.FlowIsRunning(path); }, 5000), "fluxo nao parou");
                Assert(ReferenceEquals(original, Slot(form, 0)), "fim nao devolveu a referencia original do Controle");
                Equal(chosen, host.SlotPath(0), "fim perdeu escolha do Controle");
                Equal(0, (int)typeof(MainForm).GetProperty("CurrentModeIndex", Any358).GetValue(form, null), "fim nao devolveu modo visual do Controle");
                Assert(form.FlowResultForTests != null, "sessao perdeu resultado");
                DeleteMacros("emulador escolhido 3511");
            });
        }

        private static void TestFlowContextKey3511()
        {
            WithLiveGame358(true, delegate(MainForm form, QuietForm game, ScriptedView view)
            {
                string chosen = MacroLibrary.PathFor("portal 2");
                InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, chosen);
                string path = FlowLibrary.Save(LiveFlow358("posicionamento 1.json"), "Atalho independente");
                var host = (IPageHost)form;
                var page = (FlowsPage)PageOf(form, "fluxos");
                page.OpenOn(path, null, false);
                GoTo(form, "fluxos");
                host.PrepareFlow(null);
                Assert((bool)InvokeForm(form, "FlowTakesPlayKey", new[] { typeof(int) }, HotkeyManager.IdPlay),
                    "sem fluxo escolhido, o atalho não pode iniciar o macro do Controle");
                host.PrepareFlow(path);
                typeof(FlowsPage).GetField("_listFailed", Any358).SetValue(page, true);
                GoTo(form, "aparencia");
                StringContains((string)InvokeForm(form, "PageSubtitle", new Type[0]), "Atualize a lista",
                    "a outra página anunciou como disponível um atalho bloqueado");
                Assert((bool)InvokeForm(form, "FlowTakesPlayKey", new[] { typeof(int) }, HotkeyManager.IdPlay),
                    "a falha de leitura desviou o atalho para o Controle");
                Assert(!host.FlowIsRunning(path), "trocar de página rearmou um fluxo sem atualizar a lista");
                GoTo(form, "fluxos");
                Equal("", page.ShortcutBlock, "reler a lista não liberou o atalho");
                SendMessage(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdPlay, IntPtr.Zero);
                Unseen358(form);
                Assert(PumpUntil(delegate { return host.FlowIsRunning(path); }, 3000), "atalho da area Fluxos nao iniciou fluxo");
                Equal(chosen, host.SlotPath(0), "atalho substituiu macro simples");
                // The routing boundary, not a UI gesture: even if the page
                // changes beneath an active flow, its key still means stop.
                typeof(MainForm).GetField("_page", Any358).SetValue(form, "aparencia");
                SendMessage(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdPlay, IntPtr.Zero);
                Assert(PumpUntil(delegate { return !host.FlowIsRunning(path); }, 5000), "atalho desviou para outro inicio em vez de parar");
                Equal(chosen, host.SlotPath(0), "atalho de parada perdeu macro simples");
                GoTo(form, "controle");
                Assert(!(bool)typeof(MainForm).GetField("_flowStartContext", Any358).GetValue(form), "Controle ficou armado para iniciar fluxo");
            });
        }

        private static void TestFlowChannels3511()
        {
            WithLiveGame358(true, delegate(MainForm form, QuietForm game, ScriptedView view)
            {
                string emulator = SaveMacro(StepsMacro("emu independente 3511", "emulator"), "emu independente 3511");
                try
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, emulator);
                    SetSlot358(Slot(form, 1), "Used", true);
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 1);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, MacroLibrary.PathFor("portal 2"));
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    var emuChoice = Slot(form, 0);
                    var pcChoice = Slot(form, 1);
                    SetRunning(form, 0, true); // a stand-in; its Player sends nothing
                    string path = FlowLibrary.Save(LiveFlow358("posicionamento 1.json"), "PC independente");
                    var host = (IPageHost)form;
                    string why;
                    Assert(host.RunFlow(path, out why), "PC recusou com emulador: " + why);
                    Unseen358(form);
                    Assert(host.FlowIsRunning(path), "fluxo PC nao iniciou");
                    Equal(1, FormField<int>(form, "_flowSessionIndex"), "PC nao usou canal PC existente");
                    Assert(ReferenceEquals(emuChoice, Slot(form, 0)), "fluxo substituiu emulador");
                    Equal("", host.PlayKeyText(0), "duas linhas anunciam a mesma tecla");
                    Equal(host.Settings.PlayKey.Display(), host.PlayKeyText(1), "a linha do fluxo não anuncia sua tecla");
                    SendMessage(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdPlay2, IntPtr.Zero);
                    Assert(host.FlowIsRunning(path), "atalho oculto parou o fluxo");
                    SendMessage(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdPlay, IntPtr.Zero);
                    Assert(PumpUntil(delegate { return !host.FlowIsRunning(path); }, 5000), "F7 nao parou fluxo do segundo canal");
                    Assert((bool)emuChoice.GetType().GetField("Running").GetValue(emuChoice), "atalho do fluxo parou emulador independente");
                    Assert(ReferenceEquals(pcChoice, Slot(form, 1)), "fluxo perdeu escolha do canal PC");
                    Equal(0, FormField<int>(form, "_sel"), "fim nao devolveu escolha visual do Controle");
                    SetRunning(form, 0, false);
                }
                finally { SetRunning(form, 0, false); DeleteMacros("emu independente 3511"); }
            });
        }

        private static void TestFlowProbeCancel3511()
        {
            ResetFormState(); FreshFlows(); MacroLibrary.Ensure();
            string chosen = SaveMacro(StepsMacro("pc espera 3511", "desktop"), "pc espera 3511");
            SaveMacro(StepsMacro("emu espera 3511", "emulator"), "emu espera 3511");
            string path = FlowLibrary.Save(new Flow { Name = "Espera independente", Main = "emu espera 3511.json" }, "Espera independente");
            var gate = new AutoResetEvent(false);
            MainForm.EmuProbeForTests = delegate(bool surface) { gate.WaitOne(5000); return new MainForm.EmuProbe { Running = false }; };
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0; form.Show(); PumpFor(100);
                    if (FormField<Adb>(form, "_adb") == null)
                        typeof(MainForm).GetField("_adb", Any358).SetValue(form, UninitializedAdb());
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, chosen);
                    var original = Slot(form, 0);
                    var host = (IPageHost)form;
                    var page = (FlowsPage)PageOf(form, "fluxos");
                    page.OpenOn(path, null, false);
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    Equal("desktop", host.Settings.Target, "o Controle de partida não era o PC");
                    ClickControl(page.RunButton);
                    Assert(FormField<int[]>(form, "_playProbe")[0] != 0, "teste nao chegou na espera ADB");
                    Equal("desktop", host.Settings.Target, "a espera passou o Controle para o emulador");
                    Equal(chosen, host.SlotPath(0), "espera trocou escolha do Controle");
                    SendMessage(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdPlay, IntPtr.Zero);
                    Assert(ReferenceEquals(original, Slot(form, 0)), "cancelamento nao devolveu referencia");
                    gate.Set(); PumpFor(600);
                    Assert(!host.FlowIsRunning(path), "resposta tardia iniciou fluxo cancelado");
                    Equal(chosen, host.SlotPath(0), "resposta tardia trocou escolha");
                    Equal("desktop", host.Settings.Target, "a resposta tardia trocou o destino");
                    Equal("desktop", Settings.Load().Target, "a espera guardou o destino temporário no disco");
                    form.Hide();
                }
            }
            finally { MainForm.EmuProbeForTests = null; gate.Set(); gate.Dispose(); FreshFlows(); DeleteMacros("pc espera 3511", "emu espera 3511"); ResetFormState(); }
        }

        private static void TestFlowProbeConsumed3511()
        {
            ResetFormState(); FreshFlows(); MacroLibrary.Ensure();
            string chosen = SaveMacro(StepsMacro("pc consumo 3511", "desktop"), "pc consumo 3511");
            string emu = SaveMacro(StepsMacro("emu consumo 3511", "emulator"), "emu consumo 3511");
            string path = FlowLibrary.Save(new Flow { Name = "Consumo independente", Main = "emu consumo 3511.json" }, "Consumo independente");
            byte[] macroBefore = File.ReadAllBytes(chosen);
            try
            {
                for (int variant = 0; variant < 3; variant++)
                {
                    var first = new ManualResetEvent(false);
                    var second = new ManualResetEvent(false);
                    int entered = 0;
                    MainForm.EmuProbeForTests = delegate(bool surface)
                    {
                        int call = Interlocked.Increment(ref entered);
                        (call == 1 ? first : second).WaitOne(10000);
                        return new MainForm.EmuProbe { Running = false };
                    };
                    try
                    {
                        using (var form = new MainForm())
                        {
                            form.Opacity = 0; form.Show(); PumpFor(80);
                            typeof(MainForm).GetField("_adb", Any358).SetValue(form, UninitializedAdb());
                            InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, chosen);
                            InvokeForm(form, "AddSecondSlot", new Type[0]);
                            InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, emu);
                            InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                            var originalPC = Slot(form, 0);
                            var originalEmu = Slot(form, 1);
                            var host = (IPageHost)form;
                            var settingsBefore = SavedSettings();
                            SetRunning(form, 0, true); // another channel, no input thread
                            try
                            {
                                string why;
                                Assert(host.RunFlow(path, out why), "espera recusada na variante " + variant + ": " + why);
                                Assert(PumpUntil(delegate { return Volatile.Read(ref entered) == 1; }, 3000), "worker ADB nao chegou ao gate");
                                Equal(1, FormField<int>(form, "_flowSessionIndex"), "espera tomou o canal PC ocupado");
                                if (variant == 0)
                                {
                                    // A competing recording prevents StartPlaying
                                    // before it reaches StartFlow/refusal cleanup.
                                    typeof(MainForm).GetField("_recording", Any358).SetValue(form, true);
                                }
                                else if (variant == 1)
                                {
                                    // A changed descriptor at the consumed-callback
                                    // boundary, without using LoadIntoSelected's
                                    // independent cancel path (which already works).
                                    SetSlot358(Slot(form, 1), "Macro", StepsMacro("mudou durante resposta", "emulator"));
                                }
                                else
                                {
                                    host.StopFlow();
                                    Assert(ReferenceEquals(originalEmu, Slot(form, 1)), "cancelar nao devolveu o emulador original");
                                    Assert(host.RunFlow(path, out why), "nova espera recusada depois de cancelar: " + why);
                                    Assert(PumpUntil(delegate { return Volatile.Read(ref entered) == 2; }, 3000), "novo worker nao chegou ao gate");
                                    var newSession = Slot(form, 1);
                                    int newToken = FormField<int[]>(form, "_playProbe")[1];
                                    first.Set(); PumpFor(250);
                                    Assert(ReferenceEquals(newSession, Slot(form, 1)), "resposta antiga devolveu a nova sessao");
                                    Equal(newToken, FormField<int[]>(form, "_playProbe")[1], "resposta antiga consumiu o novo pedido");
                                    host.StopFlow();
                                    second.Set();
                                }
                                first.Set();
                                Assert(PumpUntil(delegate { return FormField<object>(form, "_flowSession") == null; }, 4000),
                                       "resposta consumida deixou sessao fantasma, variante " + variant);
                                Assert(ReferenceEquals(originalEmu, Slot(form, 1)), "resposta consumida perdeu a referencia do emulador");
                                Assert(ReferenceEquals(originalPC, Slot(form, 0)) && (bool)originalPC.GetType().GetField("Running").GetValue(originalPC),
                                       "resposta consumida alterou/parou o outro canal PC");
                                Equal(0, FormField<int[]>(form, "_playProbe")[1], "resposta deixou probe pendente");
                                Equal(null, FormField<string[]>(form, "_askedFromPage")[1], "resposta deixou pedido da pagina pendente");
                                Equal(chosen, host.SlotPath(0), "resposta trocou escolha PC");
                                Equal(emu, host.SlotPath(1), "resposta trocou escolha do emulador");
                                Equal(settingsBefore.Slot1Path, SavedSettings().Slot1Path, "resposta perdeu escolha PC persistida");
                                Equal(settingsBefore.Slot2Path, SavedSettings().Slot2Path, "resposta perdeu escolha emulador persistida");
                                Equal(settingsBefore.Slot2Flow, SavedSettings().Slot2Flow, "resposta associou fluxo ao Controle");
                                Assert(SameBytes(macroBefore, File.ReadAllBytes(chosen)), "resposta mudou passos do Controle");
                            }
                            finally
                            {
                                typeof(MainForm).GetField("_recording", Any358).SetValue(form, false);
                                SetRunning(form, 0, false);
                                host.StopFlow();
                                first.Set(); second.Set(); PumpFor(100);
                            }
                            form.Hide();
                        }
                    }
                    finally { first.Set(); second.Set(); MainForm.EmuProbeForTests = null; PumpFor(100); first.Dispose(); second.Dispose(); ResetFormState(); }
                }
            }
            finally { MainForm.EmuProbeForTests = null; FreshFlows(); DeleteMacros("pc consumo 3511", "emu consumo 3511"); ResetFormState(); }
        }

        private static void TestFlowStudies3511()
        {
            WithLiveGame358(false, delegate(MainForm form, QuietForm game, ScriptedView view)
            {
                string chosen = MacroLibrary.PathFor("portal 2");
                InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, chosen);
                var original = Slot(form, 0);
                string path = FlowLibrary.Save(LiveFlow358("posicionamento 1.json"), "Estudos independentes");
                var host = (IPageHost)form;
                MainForm.SheetForTests = delegate { return 1; };
                try
                {
                    string why;
                    Assert(host.Rehearse(path, out why), "ensaio recusado: " + why);
                    Equal(chosen, host.SlotPath(0), "ensaio trocou escolha");
                    host.StopFlow();
                    using (CloseModals358(form)) Assert(PumpUntil(delegate { return !host.FlowIsRunning(path); }, 5000), "ensaio nao encerrou");
                    Assert(ReferenceEquals(original, Slot(form, 0)), "ensaio nao devolveu escolha");
                    Assert(host.RecordRound(path, out why), "rodada recusada: " + why);
                    Equal(chosen, host.SlotPath(0), "rodada trocou escolha");
                    host.StopFlow();
                    Assert(PumpUntil(delegate { return !host.FlowIsRunning(path); }, 5000), "rodada nao encerrou");
                    Assert(ReferenceEquals(original, Slot(form, 0)), "rodada nao devolveu escolha");
                }
                finally { MainForm.SheetForTests = null; }
            });
        }

        private static void TestPreparedFlowSanitized3511()
        {
            ResetFormState();
            try
            {
                var s = new Settings { PreparedFlow = "..\\fora.json" };
                Assert(s.Save(), "settings nao salvou");
                Equal("", Settings.Load().PreparedFlow, "PreparedFlow reteve traversal");
                s.PreparedFlow = "exemplo.json";
                Assert(s.Save(), "settings nao salvou basename");
                Equal("exemplo.json", Settings.Load().PreparedFlow, "PreparedFlow perdeu basename valido");
            }
            finally { ResetFormState(); }
        }

        private static void TestPreparedFlowMoves3511()
        {
            WithLiveGame358(true, delegate(MainForm form, QuietForm game, ScriptedView view)
            {
                string chosen = MacroLibrary.PathFor("portal 2");
                InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, chosen);
                string path = FlowLibrary.Save(LiveFlow358("posicionamento 1.json"), "Antes de renomear 3511");
                var host = (IPageHost)form;
                host.PrepareFlow(path);
                string why;
                Assert(host.RunFlow(path, out why), "fluxo recusado: " + why);
                Unseen358(form);
                host.StopFlow();
                Assert(PumpUntil(delegate { return !host.FlowIsRunning(path); }, 5000), "fluxo nao encerrou");
                var history = FormField<object>(form, "_lastFlowSession");
                Assert(history != null, "teste nao criou historico do fluxo");
                string renamed = FlowLibrary.Rename(path, "Depois de renomear 3511");
                host.FlowMoved(path, renamed); // the Biblioteca route, no EnterPage
                Equal(Path.GetFileName(renamed), Settings.Load().PreparedFlow, "Biblioteca deixou selecao preparada no nome antigo");
                Assert(FormField<bool>(form, "_flowStartContext"), "renomear desarmou contexto preparado valido");
                Equal(renamed, (string)history.GetType().GetField("FlowPath").GetValue(history), "historico da pilula reteve caminho antigo");
                Equal("Depois de renomear 3511", ((Flow)history.GetType().GetField("Flow").GetValue(history)).Name, "historico da pilula reteve nome antigo");
                Equal(chosen, host.SlotPath(0), "renomear fluxo trocou escolha do Controle");
                Assert(FlowLibrary.Trash(renamed), "fluxo nao foi para Lixeira");
                host.FlowMoved(renamed, null);
                Equal("", Settings.Load().PreparedFlow, "Lixeira deixou basename preparado obsoleto");
                Assert(!FormField<bool>(form, "_flowStartContext"), "Lixeira deixou contexto de atalho armado para fluxo inexistente");
                Assert(FormField<object>(form, "_lastFlowSession") == null, "Lixeira reteve historico para reinicio do arquivo apagado");
                Assert(!(bool)InvokeForm(form, "FlowTakesPlayKey", new[] { typeof(int) }, HotkeyManager.IdPlay), "atalho de Controle foi engolido pelo fluxo apagado");
                Equal(chosen, host.SlotPath(0), "Lixeira do fluxo perdeu escolha do Controle");
            });
        }

        private static void TestFlowShellWidth3511()
        {
            var helper = typeof(Control).Assembly.GetType("System.Windows.Forms.DpiHelper");
            var dpi = helper.GetField("deviceDpi", Any358);
            var init = helper.GetField("isInitialized", Any358);
            object oldDpi = dpi.GetValue(null), oldInit = init.GetValue(null);
            try
            {
                foreach (double scale in new[] { 96.0, 120.0, 144.0 })
                {
                    init.SetValue(null, true); dpi.SetValue(null, scale);
                    ResetFormState(); FreshFlows();
                    var s = new Settings { RailMode = "pinned", OpenMode = "full" };
                    Assert(s.Save(), "settings nao salvou");
                    using (var form = new MainForm())
                    {
                        form.Opacity = 0; form.Show(); PumpFor(80);
                        var coreSize = form.ClientSize;
                        GoTo(form, "fluxos"); PumpFor(80);
                        var area = Screen.FromControl(form).WorkingArea;
                        Assert(form.ClientSize.Width <= area.Width, "pagina excedeu largura da area util em DPI " + scale);
                        var host = FormField<Control>(form, "pnlPages");
                        Assert(host.Right <= form.ClientSize.Width, "pagina layoutou controles fora da largura recebida em DPI " + scale);
                        Equal(host.Width, ((Control)PageOf(form, "fluxos")).Width, "pagina ignorou largura real do host");
                        GoTo(form, "controle"); PumpFor(60);
                        Equal(coreSize.Width, form.ClientSize.Width, "clamp de pagina mudou Controle em DPI " + scale);
                        form.Hide();
                    }
                }
            }
            finally { dpi.SetValue(null, oldDpi); init.SetValue(null, oldInit); FreshFlows(); ResetFormState(); }
        }

        private static void TestFlowStartRollback3511()
        {
            MainForm.SetExecutionStateForTests = delegate(uint flags) { return Native.ES_CONTINUOUS; };
            MainForm.SheetForTests = delegate { return 1; };
            try
            {
                WithLiveGame358(false, delegate(MainForm form, QuietForm game, ScriptedView view)
                {
                    string chosen = MacroLibrary.PathFor("portal 2");
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, chosen);
                    var original = Slot(form, 0);
                    var oldRecorder = StartRecording("Rodada anterior 3511", DateTime.Now);
                    Assert(FeedAndWait(oldRecorder, Backdrop(80, 60, 3511), 0), "foto da rodada anterior nao foi gravada");
                    var before = oldRecorder.Finish("anterior", DateTime.Now);
                    Assert(before != null, "rodada anterior nao salvou");
                    var f = LiveFlow358("posicionamento 1.json");
                    f.Recording = before.Id;
                    string path = FlowLibrary.Save(f, "Falha transacional 3511");
                    var host = (IPageHost)form;
                    int injected = 0;
                    Form bar = null, overlay = null;
                    string newRecording = null;
                    MainForm.BeforeFlowPlayerStartForTests = delegate
                    {
                        injected++;
                        Assert(FormField<bool>(form, "_keptAwake"), "injecao nao atingiu fronteira apos adquirir energia");
                        var rehearsal = FormField<object>(form, "_activeRehearsal");
                        var take = FormField<object>(form, "_activeTake");
                        if (rehearsal != null)
                        {
                            bar = (Form)rehearsal.GetType().GetField("_bar", Any358).GetValue(rehearsal);
                            overlay = (Form)rehearsal.GetType().GetField("_overlay", Any358).GetValue(rehearsal);
                        }
                        if (take != null)
                        {
                            bar = (Form)take.GetType().GetField("_bar", Any358).GetValue(take);
                            newRecording = ((RoundRecorder)take.GetType().GetProperty("Recorder").GetValue(take, null)).Id;
                        }
                        throw new InvalidOperationException("falha de inicio injetada 3511");
                    };
                    for (int route = 0; route < 3; route++)
                    {
                        bar = overlay = null; newRecording = null;
                        string flowBefore = File.ReadAllText(path);
                        string why;
                        bool accepted = route == 0 ? host.RunFlow(path, out why)
                                      : route == 1 ? host.Rehearse(path, out why)
                                      : host.RecordRound(path, out why);
                        Assert(!accepted && why != null && why.Contains("falha de inicio injetada"), "rota " + route + " afirmou inicio apos excecao: " + why);
                        Equal(route + 1, injected, "rota nao atingiu fronteira real de inicio");
                        Assert(FormField<object>(form, "_flowSession") == null, "rota " + route + " deixou sessao fantasma");
                        Assert(ReferenceEquals(original, Slot(form, 0)), "rota " + route + " perdeu referencia do Controle");
                        Equal(chosen, host.SlotPath(0), "rollback trocou escolha do Controle");
                        Assert(FormField<object>(form, "_activeRehearsal") == null && FormField<object>(form, "_pendingRehearsal") == null, "rollback deixou ensaio ativo/pendente");
                        Assert(FormField<object>(form, "_activeTake") == null && FormField<object>(form, "_pendingTake") == null, "rollback deixou gravacao ativa/pendente");
                        Assert(!FormField<bool>(form, "_keptAwake"), "rollback deixou pedido de energia ativo");
                        Assert(FormField<object>(form, "_flowStartingRecorder") == null, "rollback deixou escritor em preparacao");
                        Assert(bar == null || bar.IsDisposed, "rollback deixou faixa viva");
                        Assert(overlay == null || overlay.IsDisposed, "rollback deixou overlay vivo");
                        if (newRecording != null) Assert(!Directory.Exists(RoundRecordings.FolderOf(newRecording)), "rollback guardou gravacao incompleta");
                        Equal(flowBefore, File.ReadAllText(path), "rollback mudou marcas/gravacao do fluxo");
                        Equal(before.Id, Flow.Load(path).Recording, "rollback substituiu gravacao anterior");
                        Assert(RoundRecordings.Open(before.Id) != null, "rollback apagou gravacao anterior");
                        var player = (Player)original.GetType().GetField("Player").GetValue(original);
                        Assert(!player.IsRunning && !(bool)original.GetType().GetField("Running").GetValue(original), "rollback deixou canal marcado como rodando");
                        Assert(FormField<int[]>(form, "_playProbe")[0] == 0 && FormField<int[]>(form, "_playProbe")[1] == 0, "rollback deixou probe pendente");
                    }
                    MainForm.BeforeFlowPlayerStartForTests = null;
                    string restartWhy;
                    Assert(host.RunFlow(path, out restartWhy), "inicio normal apos rollback recusado: " + restartWhy);
                    host.StopFlow();
                    Assert(PumpUntil(delegate { return !host.FlowIsRunning(path); }, 5000), "inicio apos rollback nao encerrou");
                    Assert(ReferenceEquals(original, Slot(form, 0)), "reinicio perdeu escolha apos rollback");
                    Equal(chosen, Settings.Load().Slot1Path, "rollback/reinicio alterou persistencia do Controle");
                });
            }
            finally
            {
                MainForm.BeforeFlowPlayerStartForTests = null;
                MainForm.SheetForTests = null;
                MainForm.SetExecutionStateForTests = null;
            }
        }

        private static void TestFlowCaptureGeneration3511()
        {
            WithLiveGame358(false, delegate(MainForm form, QuietForm game, ScriptedView view)
            {
                string chosen = MacroLibrary.PathFor("portal 2");
                InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, chosen);
                var original = Slot(form, 0);
                // A worker photographed the first run (generation 1), then
                // that run ended (generation 2) before its answer returned.
                SetSlot358(original, "RunId", 2);
                var host = (IPageHost)form;
                host.Settings.GuardWatch = true;
                host.Settings.FrozenMinutes = 1;
                host.Settings.GuardAction = 0;
                var jobs = new System.Collections.Generic.List<int> { 0 };
                var shot = new byte[64];
                for (int k = 0; k < shot.Length; k++) shot[k] = (byte)(20 + k);
                var shots = new[] { shot, null };
                var blind = new[] { true, false };
                Action<int> delayed = delegate(int generation)
                {
                    InvokeForm(form, "ApplyFreeze", new[] { jobs.GetType(), typeof(int[]), typeof(byte[][]), typeof(bool[]) },
                               jobs, new[] { generation, 0 }, shots, blind);
                };
                Action<object> prime = delegate(object slot)
                {
                    SetSlot358(slot, "State", PlayerState.Running);
                    SetSlot358(slot, "PhotoByWindow", true); // an accepted still frame would stop immediately
                    SetSlot358(slot, "BlindShots", 0);
                    SetSlot358(slot, "StopReason", "");
                    var freeze = (FreezeWatch)slot.GetType().GetField("Freeze").GetValue(slot);
                    long now = 0;
                    freeze.Reset(); freeze.TickFrequency = 1000; freeze.ClockTicks = delegate { return now; };
                    freeze.Feed(shot); now = 2 * 60000;
                };
                Action<object, string> unchanged = delegate(object slot, string where)
                {
                    Equal(0, (int)slot.GetType().GetField("BlindShots").GetValue(slot), "foto atrasada alterou saude " + where);
                    Equal("", (string)slot.GetType().GetField("StopReason").GetValue(slot), "foto atrasada parou " + where);
                    Assert(!(bool)slot.GetType().GetField("FreezeConfirming").GetValue(slot), "foto atrasada pediu confirmacao " + where);
                };
                delayed(1); unchanged(original, "antes da troca");
                string path = FlowLibrary.Save(LiveFlow358("posicionamento 1.json"), "Geracao de capturas 3511");
                string why;
                Assert(host.RunFlow(path, out why), "fluxo nao iniciou: " + why);
                var session = Slot(form, 0);
                int flowGeneration = (int)session.GetType().GetField("RunId").GetValue(session);
                // Apply the real callback, not just a predicate over two ids.
                prime(session); delayed(1); unchanged(session, "durante o fluxo");
                Assert(flowGeneration > 2, "sessao nao herdou geracao do canal");
                host.StopFlow();
                Assert(PumpUntil(delegate { return !host.FlowIsRunning(path); }, 5000), "fluxo nao encerrou");
                Assert(ReferenceEquals(original, Slot(form, 0)), "devolucao perdeu escolha original");
                int returnedGeneration = (int)original.GetType().GetField("RunId").GetValue(original);
                // An old flow capture now answers after a new Controle run.
                GoTo(form, "controle");
                InvokeForm(form, "StartPlaying", new[] { typeof(int) }, 0);
                Assert((bool)original.GetType().GetField("Running").GetValue(original), "Controle nao iniciou antes de entregar foto atrasada");
                prime(original); delayed(flowGeneration); unchanged(original, "apos devolver e reiniciar Controle");
                Assert(returnedGeneration > flowGeneration, "devolucao reutilizou geracao do fluxo");
                Assert((int)session.GetType().GetField("RunId").GetValue(session) > flowGeneration, "devolucao deixou callback por referencia com geracao valida");
                Equal(chosen, host.SlotPath(0), "geracao trocou escolha do Controle");
                // ConfirmFreeze holds a Slot reference, unlike ApplyFreeze.
                // Delay its actual worker until that object is again running
                // after another flow, with a new confirmation in progress.
                using (var captured = new ManualResetEvent(false))
                using (var release = new ManualResetEvent(false))
                using (var answered = new ManualResetEvent(false))
                {
                    MainForm.PhotoForTests = delegate
                    {
                        captured.Set(); release.WaitOne(5000); answered.Set(); return shot;
                    };
                    try
                    {
                        int controlGeneration = (int)original.GetType().GetField("RunId").GetValue(original);
                        InvokeForm(form, "ConfirmFreeze", new[] { typeof(int), typeof(int), typeof(TimeSpan) },
                                   0, controlGeneration, TimeSpan.FromMinutes(1));
                        Assert(captured.WaitOne(1000), "confirmacao nao chegou ao trabalhador de captura");
                        InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 0);
                        Assert(PumpUntil(delegate { return !(bool)original.GetType().GetField("Running").GetValue(original); }, 5000), "Controle nao encerrou");
                        // A second independent session must also keep the
                        // sequence rather than reuse the first descriptor's id.
                        Assert(host.RunFlow(path, out why), "segundo fluxo nao iniciou: " + why);
                        var second = Slot(form, 0);
                        prime(second); delayed(flowGeneration); unchanged(second, "na segunda sessao");
                        host.StopFlow();
                        Assert(PumpUntil(delegate { return !host.FlowIsRunning(path); }, 5000), "segundo fluxo nao encerrou");
                        GoTo(form, "controle");
                        InvokeForm(form, "StartPlaying", new[] { typeof(int) }, 0);
                        Assert((bool)original.GetType().GetField("Running").GetValue(original), "Controle nao iniciou antes da confirmacao retardada");
                        prime(original);
                        SetSlot358(original, "FreezeConfirming", true);
                        release.Set();
                        Assert(PumpUntil(delegate { return answered.WaitOne(0); }, 2000), "foto retardada nao respondeu");
                        PumpFor(100); // dispatch the worker's actual UI callback
                        Assert((bool)original.GetType().GetField("FreezeConfirming").GetValue(original), "confirmacao antiga alterou indicador da nova rodada");
                        Equal(0, (int)original.GetType().GetField("BlindShots").GetValue(original), "confirmacao antiga alterou saude da nova rodada");
                        Equal("", (string)original.GetType().GetField("StopReason").GetValue(original), "confirmacao antiga parou a nova rodada");
                        SetSlot358(original, "FreezeConfirming", false);
                        InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 0);
                        Assert(PumpUntil(delegate { return !(bool)original.GetType().GetField("Running").GetValue(original); }, 5000), "ultimo Controle nao encerrou");
                    }
                    finally
                    {
                        release.Set();
                        MainForm.PhotoForTests = null;
                        answered.WaitOne(1500);
                    }
                }
            });
        }
    }
}
