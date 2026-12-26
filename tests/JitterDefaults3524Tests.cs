using System;
using System.IO;
using System.Reflection;
using System.Web.Script.Serialization;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterJitterDefaults3524Tests()
        {
            Run("3.5.24 variação: configuração nova e campos ausentes começam em zero", TestJitterDefaults3524);
            Run("3.5.24 variação: arquivo explícito e salvar/reabrir preservam escolha e outras preferências", TestJitterPersistence3524);
            Run("3.5.24 variação: Ao rodar permite ativar, reabrir e zerar sem impor o padrão", TestJitterPage3524);
        }

        private static void AssertZeroJitter3524(Settings settings, string context)
        {
            Equal(0, settings.JitterPx, context + ": variação de posição foi ligada");
            Equal(0, settings.JitterPercent, context + ": variação de tempo foi ligada");
        }

        private static void TestJitterDefaults3524()
        {
            AssertZeroJitter3524(new Settings(), "instalação nova");
            var serializer = new JavaScriptSerializer();
            AssertZeroJitter3524(serializer.Deserialize<Settings>("{}"), "arquivo antigo sem campos");
            var partial = serializer.Deserialize<Settings>("{\"JitterPx\":4}");
            Equal(4, partial.JitterPx, "campo explícito de posição foi descartado");
            Equal(0, partial.JitterPercent, "campo ausente de tempo ganhou variação");
            partial = serializer.Deserialize<Settings>("{\"JitterPercent\":9}");
            Equal(0, partial.JitterPx, "campo ausente de posição ganhou variação");
            Equal(9, partial.JitterPercent, "campo explícito de tempo foi descartado");
        }

        private static void TestJitterPersistence3524()
        {
            // The test executable's isolated settings file only. Restore its
            // prior fixture bytes; never reset the user's installation.
            byte[] previous = File.Exists(Settings.FilePath) ? File.ReadAllBytes(Settings.FilePath) : null;
            try
            {
                File.WriteAllText(Settings.FilePath, "{}");
                AssertZeroJitter3524(Settings.Load(), "leitura de arquivo sem campos");
                File.WriteAllText(Settings.FilePath, "{\"JitterPx\":-1,\"JitterPercent\":-1}");
                AssertZeroJitter3524(Settings.Load(), "valores negativos no arquivo");
                var explicitJson = "{\"JitterPx\":6,\"JitterPercent\":20,\"ReferenceOnRecord\":true,\"AccentHex\":\"#ABCDEF\"}";
                File.WriteAllText(Settings.FilePath, explicitJson);
                var loaded = Settings.Load();
                Equal(6, loaded.JitterPx, "a atualização apagou posição escolhida");
                Equal(20, loaded.JitterPercent, "a atualização apagou tempo escolhido");
                Equal(explicitJson, File.ReadAllText(Settings.FilePath), "carregar reescreveu as preferências antigas");
                Assert(loaded.ReferenceOnRecord, "captura inicial foi desligada");
                Equal("#ABCDEF", loaded.AccentHex, "cor foi substituída");
                Assert(loaded.Save(), "salvar a escolha falhou: " + Settings.LastSaveError);
                var saved = Settings.Load();
                Equal(6, saved.JitterPx, "posição escolhida não sobreviveu a salvar/reabrir");
                Equal(20, saved.JitterPercent, "tempo escolhido não sobreviveu a salvar/reabrir");
                Assert(saved.ReferenceOnRecord, "salvar variação alterou captura inicial");
                saved.JitterPx = saved.JitterPercent = 0;
                Assert(saved.Save(), "salvar zero falhou: " + Settings.LastSaveError);
                AssertZeroJitter3524(Settings.Load(), "zero salvo explicitamente");
            }
            finally
            {
                if (previous == null) { if (File.Exists(Settings.FilePath)) File.Delete(Settings.FilePath); }
                else File.WriteAllBytes(Settings.FilePath, previous);
                Settings.Load();
            }
        }

        private static void TestJitterPage3524()
        {
            var host = new FakePageHost();
            try
            {
                using (var page = new PlaybackPage(host))
                {
                    int saves = 0; host.SaveSettingsAction = delegate { saves++; };
                    page.EnterPage();
                    var position = (Stepper)typeof(PlaybackPage).GetField("_jitterPx", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(page);
                    var timing = (Stepper)typeof(PlaybackPage).GetField("_jitterPct", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(page);
                    Equal(0, position.Value, "UI abriu com posição variável");
                    Equal(0, timing.Value, "UI abriu com tempo variável");
                    position.Value = 6; timing.Value = 20; page.LeavePage();
                    Equal(6, host.S.JitterPx, "a pessoa não conseguiu ativar posição");
                    Equal(20, host.S.JitterPercent, "a pessoa não conseguiu ativar tempo");
                    Equal(1, saves, "a alteração não chegou à fronteira de persistência");
                    page.EnterPage();
                    Equal(6, position.Value, "reabrir aplicou o padrão por cima da escolha");
                    Equal(20, timing.Value, "reabrir descartou tempo escolhido");
                    position.Value = timing.Value = 0; page.LeavePage();
                    AssertZeroJitter3524(host.S, "escolha de voltar ao zero");
                    Equal(2, saves, "o retorno a zero não foi persistido");
                }
            }
            finally { host.W.Dispose(); }
        }
    }
}
