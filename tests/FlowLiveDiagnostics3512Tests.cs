using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunFlowLiveDiagnostics3512Tests()
        {
            Run("3.5.12 diagnóstico vivo: pílula amplia e tile abre somente leitura da execução correta sem entrada captura ou edição", TestLiveDiagnosticEntry3512);
            Run("3.5.12 diagnóstico vivo: perda de foco é explicada e emergência continua na janela modal", TestLiveDiagnosticEmergency3512);
            Run("3.5.12 diagnóstico vivo: Play para a sessão e leitor rejeita canal geração caminho e rodada posterior", TestLiveDiagnosticLifetime3512);
            Run("3.5.12 diagnóstico vivo: tile Diagnóstico e Ver no mapa cabem a 100 125 150 sem novos botões na pílula", TestLiveDiagnosticLayout3512);
        }

        private static Player LiveDiagnosticPlayer3512(MainForm form)
        {
            var slot = Slot(form, FormField<int>(form, "_sel"));
            return (Player)slot.GetType().GetField("Player").GetValue(slot);
        }

        private static void StartDiagnosticFlow3512(MainForm form, string path)
        {
            string why;
            Assert(((IPageHost)form).RunFlow(path, out why), "fluxo não iniciou: " + why);
            Unseen358(form);
            Assert(PumpUntil(delegate
            {
                var snapshot = ((IPageHost)form).FlowDiagnosticFor(path);
                return snapshot != null && snapshot.Active && snapshot.CaptureState == "ok";
            }, 3000), "motor não publicou leitura de execução");
        }

        private static void PauseDiagnosticFlow3512(MainForm form)
        {
            var player = LiveDiagnosticPlayer3512(form);
            player.RequestPause();
            Assert(PumpUntil(delegate { var d = player.FlowDiagnostic; return d != null && d.Phase == "paused"; }, 3000), "fluxo não chegou à pausa segura");
        }

        private static void TestLiveDiagnosticEntry3512()
        {
            WithLiveGame358(true, delegate(MainForm form, QuietForm game, ScriptedView view)
            {
                string path = FlowLibrary.Save(LiveFlow358("posicionamento 1.json"), "Diagnóstico ao vivo");
                StartDiagnosticFlow3512(form, path);
                Assert(FormField<bool>(form, "_compact"), "teste não passou pela pílula");
                ClickControl(FormField<Control>(form, "btnCompactExpand"));
                Unseen358(form); PumpFor(50);
                Equal("controle", FormField<string>(form, "_page"), "ampliar uma execução levou ao editor do mapa");
                var button = FormField<IconButton>(form, "btnEditSteps");
                string ancestors = "";
                for (Control ancestor = button; ancestor != null; ancestor = ancestor.Parent)
                    ancestors += ancestor.GetType().Name + "(Enabled=" + ancestor.Enabled + ", OwnVisible=" + OwnVisibleState(ancestor) + ") ";
                Assert(button.Enabled, "diagnóstico não ficou habilitado após a troca da escolha vazia para a sessão independente: " + ancestors);
                Assert(OwnVisibleState(button), "diagnóstico não ficou visível no Controle: " + ancestors);
                Equal("Diagnóstico", button.Caption, "tile ativo continuou Ver no mapa");
                Equal(Icons.Info, button.Icon, "tile diagnóstico não teve ícone de informação");
                PauseDiagnosticFlow3512(form);
                long session = LiveDiagnosticPlayer3512(form).FlowDiagnostic.SessionId;
                int grabs = view.Grabs, sends = 0, opened = 0;
                var oldSend = DesktopInput.SendForTests;
                DesktopInput.SendForTests = delegate(uint flags, int x, int y) { sends++; return oldSend(flags, x, y); };
                var files = new WorkspaceFiles3510();
                try
                {
                    MainForm.LiveDiagnosticShownForTests = delegate(FlowDiagnosticForm diagnostic)
                    {
                        opened++;
                        diagnostic.Opacity = 0;
                        try
                        {
                            var read = PageField<Func<FlowDiagnosticSnapshot>>(diagnostic, "_read");
                            Assert(read != null && read() != null && read().SessionId == session, "janela não leu a sessão que abriu");
                            Assert(FormField<EditorForm>(form, "_editorDialog") == null, "tile abriu editor em vez de diagnóstico");
                            foreach (Form window in Application.OpenForms) Assert(!(window is EditorForm), "abriu editor por trás do diagnóstico");
                            diagnostic.RefreshEvidence();
                            Assert(PageField<TextLabel>(diagnostic, "_notice").Text.Contains("pode pausar"), "painel não explicou consequência de sair do foco");
                            Equal("controle", FormField<string>(form, "_page"), "painel navegou para Fluxos");
                            Equal(grabs, view.Grabs, "painel fez captura própria durante pausa");
                            Equal(0, sends, "painel enviou ação ao jogo");
                            files.Unchanged("abrir diagnóstico vivo");
                        }
                        finally { diagnostic.Close(); }
                    };
                    ClickControl(button);
                    Equal(1, opened, "clique real do tile não abriu o painel");
                    Assert(!FormField<bool>(form, "_dialogOpen"), "fechar diagnóstico prendeu a guarda de diálogos");
                    Assert(((IPageHost)form).FlowIsRunning(path), "abrir diagnóstico encerrou a execução");
                    Equal(0, sends, "fechar diagnóstico executou ação ou restaurou o foco com entrada");
                    files.Unchanged("fechar diagnóstico vivo");
                }
                finally
                {
                    MainForm.LiveDiagnosticShownForTests = null;
                    DesktopInput.SendForTests = oldSend;
                    ((IPageHost)form).StopFlow();
                    Assert(PumpUntil(delegate { return !((IPageHost)form).FlowIsRunning(path); }, 3000), "fluxo do ensaio não terminou");
                }
            });
        }

        private static void TestLiveDiagnosticEmergency3512()
        {
            WithLiveGame358(false, delegate(MainForm form, QuietForm game, ScriptedView view)
            {
                string path = FlowLibrary.Save(LiveFlow358("posicionamento 1.json"), "Diagnóstico emergência");
                StartDiagnosticFlow3512(form, path);
                // No real foreground change: only the same stand-in used by
                // the production health guard. Opening a PC panel is not a
                // promise that playback can continue behind it.
                MainForm.ForegroundForTests = delegate { return form.Handle; };
                Assert(PumpUntil(delegate { return LiveDiagnosticPlayer3512(form).FlowDiagnostic.Phase == "paused"; }, 3000), "perda de foco não ficou pausada no diagnóstico");
                int opened = 0;
                try
                {
                    MainForm.LiveDiagnosticShownForTests = delegate(FlowDiagnosticForm diagnostic)
                    {
                        opened++;
                        diagnostic.Opacity = 0;
                        try
                        {
                            var read = PageField<Func<FlowDiagnosticSnapshot>>(diagnostic, "_read");
                            Assert(read() != null && read().Phase == "paused", "janela apresentou foco perdido como execução normal");
                            Assert(FormField<bool>(form, "_dialogOpen"), "teste não exercitou a fronteira modal");
                            SendMessage(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdRecord, IntPtr.Zero);
                            Assert(PumpUntil(delegate { return !((IPageHost)form).FlowIsRunning(path); }, 4000), "modal bloqueou tecla de emergência");
                            Assert(read() == null, "leitor manteve evidência ativa depois da emergência");
                            diagnostic.RefreshEvidence();
                            Assert(PageField<TextLabel>(diagnostic, "_status").Text.Contains("Sem observação ativa"), "janela continuou afirmando observação após parar");
                        }
                        finally { diagnostic.Close(); }
                    };
                    ClickControl(FormField<Control>(form, "btnEditSteps"));
                    Equal(1, opened, "tile pausado não abriu diagnóstico");
                }
                finally { MainForm.LiveDiagnosticShownForTests = null; ((IPageHost)form).StopFlow(); }
            });
        }

        private static void TestLiveDiagnosticLifetime3512()
        {
            WithLiveGame358(false, delegate(MainForm form, QuietForm game, ScriptedView view)
            {
                string path = FlowLibrary.Save(LiveFlow358("posicionamento 1.json"), "Diagnóstico identidade");
                StartDiagnosticFlow3512(form, path);
                PauseDiagnosticFlow3512(form);
                int channel = FormField<int>(form, "_sel");
                var oldSlot = Slot(form, channel);
                int generation = (int)oldSlot.GetType().GetField("RunId").GetValue(oldSlot);
                Func<FlowDiagnosticSnapshot> retained = null;
                long oldSession = LiveDiagnosticPlayer3512(form).FlowDiagnostic.SessionId;
                try
                {
                    MainForm.LiveDiagnosticShownForTests = delegate(FlowDiagnosticForm diagnostic)
                    {
                        diagnostic.Opacity = 0;
                        try
                        {
                            retained = PageField<Func<FlowDiagnosticSnapshot>>(diagnostic, "_read");
                            Assert(retained() != null, "leitor começou sem evidência");
                            SetSlot358(oldSlot, "RunId", generation + 1);
                            Assert(retained() == null, "geração diferente continuou atual");
                            SetSlot358(oldSlot, "RunId", generation);
                            SetSlot358(oldSlot, "FlowPath", path + ".outro");
                            Assert(retained() == null, "arquivo de outro fluxo foi mostrado");
                            SetSlot358(oldSlot, "FlowPath", path);
                            var channels = (Array)typeof(MainForm).GetField("_slots", Any358).GetValue(form);
                            var other = channels.GetValue(1 - channel);
                            try { channels.SetValue(other, channel); Assert(retained() == null, "slot restaurado continuou passando pelo leitor antigo"); }
                            finally { channels.SetValue(oldSlot, channel); }
                            SendMessage(form.Handle, Native.WM_HOTKEY, (IntPtr)HotkeyManager.IdPlay, IntPtr.Zero);
                            Assert(PumpUntil(delegate { return !((IPageHost)form).FlowIsRunning(path); }, 4000), "Play da sessão independente foi bloqueado pelo modal");
                            Assert(retained() == null, "parada por Play deixou captura antiga acessível");
                        }
                        finally { diagnostic.Close(); }
                    };
                    ClickControl(FormField<Control>(form, "btnEditSteps"));
                    Assert(retained != null, "tile não abriu o painel");
                    StartDiagnosticFlow3512(form, path);
                    PauseDiagnosticFlow3512(form);
                    var nextSlot = Slot(form, channel);
                    var nextPlayer = LiveDiagnosticPlayer3512(form);
                    Assert(nextPlayer.FlowDiagnostic.SessionId != oldSession, "a execução nova herdou SessionId");
                    Assert(retained() == null, "janela da rodada anterior mostrou a rodada nova do mesmo arquivo");
                    // The session id is a separate boundary: even an aliased
                    // old descriptor with the same channel/path/generation may
                    // not reveal the newer worker's snapshot.
                    var channelsAgain = (Array)typeof(MainForm).GetField("_slots", Any358).GetValue(form);
                    try
                    {
                        SetSlot358(oldSlot, "Running", true);
                        SetSlot358(oldSlot, "RunId", generation);
                        channelsAgain.SetValue(oldSlot, channel);
                        Assert(retained() == null, "mesmo Player com SessionId novo passou pelo leitor antigo");
                    }
                    finally { channelsAgain.SetValue(nextSlot, channel); SetSlot358(oldSlot, "Running", false); }
                }
                finally
                {
                    MainForm.LiveDiagnosticShownForTests = null;
                    ((IPageHost)form).StopFlow();
                    PumpUntil(delegate { return !((IPageHost)form).FlowIsRunning(path); }, 3000);
                }
            });
        }

        private static void TestLiveDiagnosticLayout3512()
        {
            foreach (float scale in new[] { 1f, 1.25f, 1.5f }) AtDpi(96.0 * scale, delegate
            {
                WithLiveGame358(false, delegate(MainForm form, QuietForm game, ScriptedView view)
                {
                    string path = FlowLibrary.Save(LiveFlow358("posicionamento 1.json"), "Diagnóstico layout");
                    PutFlowInSlot358(form, path);
                    float oldTextScale = Draw.TextScale;
                    try
                    {
                        Draw.TextScale = scale;
                        SetSlot358(Slot(form, 0), "Running", true);
                        InvokeForm(form, "UpdateRunControls", new Type[0]);
                        var button = FormField<TileButton>(form, "btnEditSteps");
                        Equal("Diagnóstico", button.Caption, "caption ativo não acompanha a execução");
                        CheckLayout(button, "tile diagnóstico " + scale);
                        Assert(button.Parent.ClientRectangle.Contains(button.Bounds), "tile saiu do cartão");
                        Assert(!button.Bounds.IntersectsWith(FormField<Control>(form, "btnRecord").Bounds), "tile diagnóstico cobriu Ensaiar");
                        SetSlot358(Slot(form, 0), "Running", false);
                        InvokeForm(form, "UpdateRunControls", new Type[0]);
                        Equal("Ver no mapa", button.Caption, "caption parado não voltou ao mapa");
                        Equal(Icons.Map, button.Icon, "ícone parado não voltou ao mapa");
                        CheckLayout(button, "tile mapa " + scale);
                    }
                    finally { SetSlot358(Slot(form, 0), "Running", false); Draw.TextScale = oldTextScale; }
                });
            });
        }
    }
}
