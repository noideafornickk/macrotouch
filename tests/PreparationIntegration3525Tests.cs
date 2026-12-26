using System;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterPreparationIntegration3525Tests()
        {
            Run("3.5.25 preparação integrada: primeiro Rodar só apresenta guia e desligado mantém execução normal", TestPreparationFirstPlay3525);
            Run("3.5.25 preparação integrada: confirmação recusa troca de macro, arquivo, vaga, processo, foco ou tamanho", TestPreparationConfirmation3525);
            Run("3.5.25 preparação integrada: emergência limpa sessão e permissão sem iniciar gravação ou macro", TestPreparationEmergency3525);
            Run("3.5.25 preparação integrada: foto inválida ou incompatível permite Passos e preserva a referência original", TestPreparationPhotoFallback3525);
        }

        private static void TestPreparationPhotoFallback3525()
        {
            Assert(MainForm.UsablePreparationPhoto(null) == null, "macro ausente ganhou uma foto");
            var good = ReferenceMacroFixture(); good.ShowGuideBeforePlay = true;
            good.VisualReference = ReferenceFixtureForTests();
            var usable = MainForm.UsablePreparationPhoto(good);
            Assert(usable != null && !ReferenceEquals(usable, good.VisualReference), "foto válida não ficou disponível como cópia independente");
            Assert(VisualReferenceForm.Equivalent(good.VisualReference, usable), "selecionar foto válida alterou seu conteúdo");
            usable.Points[0].Name = "Mudança apenas na cópia";
            Equal("Unidade 1", good.VisualReference.Points[0].Name, "guia divide os pontos mutáveis da foto original");

            string[] scenarios = { "sem foto", "JPEG corrompido", "versão desconhecida", "outro aplicativo", "tamanho diferente" };
            Action<Macro>[] damage = {
                delegate(Macro m) { m.VisualReference = null; },
                delegate(Macro m) { m.VisualReference.ImageJpeg = "corrompido"; },
                delegate(Macro m) { m.VisualReference.Version = VisualReference.CurrentVersion + 1; },
                delegate(Macro m) { m.VisualReference.AppProcess = "outro-aplicativo.exe"; },
                delegate(Macro m) { m.WindowWidth = 128; m.WindowHeight = 80; }
            };
            for (int i = 0; i < scenarios.Length; i++)
            {
                var macro = ReferenceMacroFixture(); macro.ShowGuideBeforePlay = true;
                macro.VisualReference = ReferenceFixtureForTests(); damage[i](macro);
                string before = JsonCanon.OfText(ReferenceMacroSerializer(), macro.ToJson());
                var picture = MainForm.UsablePreparationPhoto(macro);
                Assert(picture == null, scenarios[i] + ": referência inutilizável foi enviada à camada de imagem");
                using (var guide = new VisualReferenceOverlay(picture, MainForm.GuideStepsOf(macro), (IntPtr)42, 7,
                    MainForm.RecordedGuideSize(macro, picture), Theme.Preset("Escuro"), ReferenceGuideMode.Steps))
                {
                    Equal(ReferenceGuideMode.Steps, guide.Mode, scenarios[i] + ": fallback não abriu Passos");
                    Equal(1, guide.StepsForTests.Count, scenarios[i] + ": fallback perdeu ações do macro");
                    Equal(12, guide.StepsForTests[0].X, scenarios[i] + ": fallback reposicionou o clique");
                    Assert(!guide.CanShow(ReferenceGuideMode.Image) && !guide.CanShow(ReferenceGuideMode.Both),
                        scenarios[i] + ": foto incompatível continua selecionável");
                    Assert(!guide.TimerEnabledForTests && !guide.MarkersForTests.Editing,
                        scenarios[i] + ": construir o fallback iniciou acompanhamento ou edição por conta própria");
                }
                Equal(before, JsonCanon.OfText(ReferenceMacroSerializer(), macro.ToJson()),
                    scenarios[i] + ": escolher fallback descartou ou reparou silenciosamente a referência original");
            }
        }

        private static ManualPreparationTicket PreparationTicket3525()
        {
            return new ManualPreparationTicket { Index = 0, Path = "macro.json", Fingerprint = "memory", DiskFingerprint = "disk",
                Window = (IntPtr)42, Pid = 7, Size = new Size(1366, 705) };
        }

        private static int PreparationRunningCount3525(MainForm form)
        { return (int)typeof(MainForm).GetProperty("RunningCount", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form, null); }

        private static ReferenceGuideWindowState PreparationState3525()
        {
            return new ReferenceGuideWindowState { Exists = true, Visible = true, Foreground = true, ProcessId = 7,
                Client = new Rectangle(0, 23, 1366, 705) };
        }

        private static bool PreparationMatch3525(ManualPreparationTicket ticket, ReferenceGuideWindowState state)
        { return MainForm.PreparationMatches(ticket, 0, "macro.json", "memory", "disk", false, state); }

        private static void TestPreparationConfirmation3525()
        {
            var ticket = PreparationTicket3525(); var state = PreparationState3525();
            Assert(PreparationMatch3525(ticket, state), "confirmação válida foi recusada");
            state.Client = new Rectangle(-700, 60, 1366, 705);
            Assert(PreparationMatch3525(ticket, state), "guia que acompanha janela movida foi invalidado sem mudança de tamanho");
            Assert(!PreparationMatch3525(null, state), "sessão ausente foi aceita");
            Assert(!PreparationMatch3525(ticket, null), "janela ausente foi aceita");
            Assert(!MainForm.PreparationMatches(ticket, 1, "macro.json", "memory", "disk", false, state), "outra vaga usa confirmação anterior");
            Assert(!MainForm.PreparationMatches(ticket, 0, "outro.json", "memory", "disk", false, state), "outro macro usa confirmação anterior");
            Assert(!MainForm.PreparationMatches(ticket, 0, "macro.json", "changed", "disk", false, state), "passos/foto/opções alterados em memória foram aceitos");
            Assert(!MainForm.PreparationMatches(ticket, 0, "macro.json", "memory", "changed", false, state), "arquivo externo alterado foi aceito");
            Assert(!MainForm.PreparationMatches(ticket, 0, "macro.json", "memory", "disk", true, state), "gravação, execução ou fluxo liberou confirmação");
            state.Exists = false; Assert(!PreparationMatch3525(ticket, state), "janela fechada aceita"); state.Exists = true;
            state.Visible = false; Assert(!PreparationMatch3525(ticket, state), "janela invisível aceita"); state.Visible = true;
            state.Minimized = true; Assert(!PreparationMatch3525(ticket, state), "janela minimizada aceita"); state.Minimized = false;
            state.Foreground = false; Assert(!PreparationMatch3525(ticket, state), "foco de outra janela aceito"); state.Foreground = true;
            state.ProcessId++; Assert(!PreparationMatch3525(ticket, state), "HWND reutilizado por outro processo aceito"); state.ProcessId--;
            state.Client = new Rectangle(0, 23, 1367, 705); Assert(!PreparationMatch3525(ticket, state), "tamanho alterado aceito");
            state = PreparationState3525(); ticket.Pid = 0; state.ProcessId = 0;
            Assert(!PreparationMatch3525(ticket, state), "identidade não confirmada aceita");
        }

        private static void TestPreparationFirstPlay3525()
        {
            string path = null;
            try
            {
                var macro = ReferenceMacroFixture(); macro.ShowGuideBeforePlay = true;
                path = SaveMacro(macro, "guide-start-3525-" + Guid.NewGuid().ToString("N"));
                WithControl3517(false, delegate(MainForm form)
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                    int presentations = 0, selected = -1;
                    form.PresentPreparationForTests = delegate(int index) { presentations++; selected = index; };
                    InvokeForm(form, "StartPlaying", new[] { typeof(int) }, 0);
                    Equal(1, presentations, "Rodar não passou pelo guia antes de procurar canal de entrada");
                    Equal(0, selected, "guia abriu na vaga errada");
                    Equal(0, PreparationRunningCount3525(form), "abrir preparação iniciou Player");
                    Assert(Macro.Load(path).ShowGuideBeforePlay, "abrir guia alterou a escolha no arquivo");
                    var loaded = (Macro)Slot(form, 0).GetType().GetField("Macro").GetValue(Slot(form, 0));
                    loaded.ShowGuideBeforePlay = false;
                    var gate = typeof(MainForm).GetMethod("ManualGuideBeforePlay", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert((bool)gate.Invoke(form, new object[] { 0, loaded }), "macro desligado foi impedido de seguir checks normais");
                    Equal(1, presentations, "macro desligado abriu preparação");
                    loaded.ShowGuideBeforePlay = true;
                    Assert(!(bool)gate.Invoke(form, new object[] { 0, loaded }), "macro ligado recebeu permissão sem confirmação");
                    Equal(2, presentations, "ligar não abriu a preparação novamente");
                });
            }
            finally { if (path != null && File.Exists(path)) File.Delete(path); ResetFormState(); }
        }

        private static void TestPreparationEmergency3525()
        {
            WithControl3517(false, delegate(MainForm form)
            {
                var field = typeof(MainForm).GetField("_preparation", BindingFlags.Instance | BindingFlags.NonPublic);
                var permit = typeof(MainForm).GetField("_preparationPermit", BindingFlags.Instance | BindingFlags.NonPublic);
                var ready = typeof(MainForm).GetField("_cameraReady", BindingFlags.Instance | BindingFlags.NonPublic);
                var aligned = PreparationTicket3525();
                aligned.AfterAlignment = true;
                field.SetValue(form, aligned);
                ready.SetValue(form, Activator.CreateInstance(ready.FieldType, true));
                InvokeForm(form, "CloseVisualGuide", Type.EmptyTypes);
                Assert(ready.GetValue(form) == null && field.GetValue(form) == null, "fechar o guia deixou o ajuste beta autorizado");
                field.SetValue(form, PreparationTicket3525()); permit.SetValue(form, PreparationTicket3525());
                InvokeForm(form, "ToggleRecord", new Type[0]);
                Assert(field.GetValue(form) == null && permit.GetValue(form) == null, "emergência deixou guia/permissão pendente");
                Equal(0, PreparationRunningCount3525(form), "cancelar iniciou macro");
                Assert(!FormField<bool>(form, "_recording"), "cancelar guia iniciou nova gravação");
                field.SetValue(form, PreparationTicket3525()); permit.SetValue(form, PreparationTicket3525());
                InvokeForm(form, "StopAll", new Type[0]);
                Assert(field.GetValue(form) == null && permit.GetValue(form) == null, "Parar tudo deixou confirmação pendente");
            });
        }
    }
}
