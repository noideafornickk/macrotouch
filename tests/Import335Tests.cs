using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunImport335Tests()
        {
            Run("3.3.5: página: importar incompleto diz o que faltou e Resolver agora abre a lista certa", TestImportAsksAndResolves);
            Run("3.3.5: exportar sem um macro diz o que vai acontecer, e o arquivo entra com a parte vazia", TestExportIncompleteRoundTrip);
            Run("3.3.5: busca interrompida por uma reação refaz o próprio passo, não pula para o seguinte", TestFlowSearchRedoesItsStep);
        }

        private static string BundleFile(Dictionary<string, string> macros)
        {
            string path = Path.Combine(Path.GetTempPath(), "mt335-" + Guid.NewGuid().ToString("N") + FlowLibrary.BundleExtension);
            File.WriteAllText(path, StorageBundle(StorageFlow(), macros, 1), System.Text.Encoding.UTF8);
            return path;
        }

        private static void SetPickerFor(FlowsPage page, string value)
        {
            typeof(FlowsPage).GetField("_pickerFor", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(page, value);
        }

        // The question after an incomplete import names each missing part and
        // why; "Resolver agora" opens the main macro's list when the main is
        // missing, else the list of the reaction left without its macro (that
        // reaction chosen); "Depois" opens nothing; a complete file asks nothing.
        private static void TestImportAsksAndResolves()
        {
            StorageReset();
            var files = new List<string>();
            try
            {
                var host = new FakePageHost();
                using (var page = new FlowsPage(host))
                {
                    page.EnterPage();

                    // The main macro missing: "Resolver agora" opens its list.
                    var noMain = StorageMacros();
                    noMain.Remove(StorageMain + ".json");
                    files.Add(BundleFile(noMain));
                    FlowsPage.ImportPathForTests = delegate { return files[files.Count - 1]; };
                    host.AskAnswer = 1;
                    CallHidden(page, "DoImport");
                    Assert(host.LastSpec != null, "importar sem o principal não perguntou nada");
                    Equal("Importado, mas faltaram partes", host.LastSpec.Title, "o título da pergunta");
                    StringContains(host.LastSpec.Message, "primeiro macro: **" + StorageMain + "** (não veio no arquivo)", "a pergunta não disse o que faltou e por quê");
                    Equal("Depois|Resolver agora", string.Join("|", host.LastSpec.Buttons), "os botões da pergunta");
                    Equal("main", PageField<string>(page, "_pickerFor"), "Resolver agora não abriu a lista do macro principal");

                    // A reaction's macro missing: its list, that reaction chosen.
                    SetPickerFor(page, "");
                    host.LastSpec = null;
                    var noAnswer = StorageMacros();
                    noAnswer.Remove(StorageAnswer + ".json");
                    files.Add(BundleFile(noAnswer));
                    CallHidden(page, "DoImport");
                    Assert(host.LastSpec != null, "importar sem a resposta não perguntou nada");
                    StringContains(host.LastSpec.Message, "reação \"Resposta\": **" + StorageAnswer + "**", "a pergunta não disse qual reação ficou sem macro");
                    Equal("macro", PageField<string>(page, "_pickerFor"), "Resolver agora não abriu a lista do macro da reação");
                    var flow = PageField<Flow>(page, "_flow");
                    Equal(flow.Reactions[0].Id, PageField<string>(page, "_selectReaction"), "Resolver agora não escolheu a reação que ficou sem macro");

                    // "Depois": nothing opens.
                    SetPickerFor(page, "");
                    host.AskAnswer = 0;
                    files.Add(BundleFile(noAnswer));
                    CallHidden(page, "DoImport");
                    Equal("", PageField<string>(page, "_pickerFor"), "com Depois, uma lista abriu");

                    // A complete file: no question at all.
                    host.LastSpec = null;
                    files.Add(BundleFile(StorageMacros()));
                    CallHidden(page, "DoImport");
                    Assert(host.LastSpec == null, "importar um arquivo completo perguntou: " + (host.LastSpec == null ? "" : host.LastSpec.Title));
                }
            }
            finally
            {
                FlowsPage.ImportPathForTests = null;
                foreach (var f in files) if (File.Exists(f)) File.Delete(f);
                StorageReset();
            }
        }

        // The file of a flow whose main macro is gone from the Library: the
        // export says what happens on the other side, and on the other side
        // the flow comes in with the main to choose, the answer in place.
        private static void TestExportIncompleteRoundTrip()
        {
            StorageReset();
            string exported = Path.Combine(Path.GetTempPath(), "mt335-exp-" + Guid.NewGuid().ToString("N") + FlowLibrary.BundleExtension);
            try
            {
                SaveMacro(ClientMacro(StorageAnswer, 2), StorageAnswer);
                string flowPath = FlowLibrary.Save(StorageFlow(), "Storage334 Exportado");   // its main is not in the Library
                FlowsPage.ExportPathForTests = delegate { return exported; };
                bool failed;
                string said = FlowsPage.ExportDialog(null, flowPath, "Storage334 Exportado", out failed);
                Assert(!failed && File.Exists(exported), "exportar sem o principal falhou: " + said);
                StringContains(said, "Exportado sem " + StorageMain, "o aviso de exportar não disse o que não foi");
                StringContains(said, "Quem importar recebe o resto do fluxo e o aviso do que faltou", "o aviso de exportar não disse o que acontece do outro lado");
                StorageReset();   // the other PC: nothing of this flow
                var res = FlowLibrary.ImportBundle(File.ReadAllText(exported));
                var got = Flow.Load(res.FlowPath);
                Assert(res.MainMissing && got.Main == "", "o principal que não foi exportado não veio vazio");
                Equal(2, Macro.Load(FlowLibrary.MacroPath(got.Reactions[0].Macro)).Steps.Count, "a resposta exportada não entrou");
            }
            finally
            {
                FlowsPage.ExportPathForTests = null;
                if (File.Exists(exported)) File.Delete(exported);
                StorageReset();
            }
        }

        // With one step in the main macro, "redo the step" and "skip it and
        // start the next round" look the same (the 3.3.4 test had one step).
        // Two steps tell them apart: C23 must come before C50.
        private static void TestFlowSearchRedoesItsStep()
        {
            var view = new ScriptedView(Backdrop(320, 240, 311));
            var urgent = Sticker(30, 20, 312);
            var button = Sticker(30, 20, 313);
            var input = new FlowTraceInput { PathEnabled = false };
            var player = new Player { View = view };
            view.BeforeGrab = delegate { if (view.Grabs == 2) view.Show("urgent", urgent, new Point(200, 100)); };
            input.OnTap = delegate(int x)
            {
                if (x == 700) { view.Hide("urgent"); view.Show("button", button, new Point(20, 20)); }
                if (x == 50) player.Stop();
            };
            var main = new List<Step> { MissingFlowButton(button, 400), new Step { X = 50, Y = 50, DelayAfterMs = 10 } };
            var run = new FlowRun { Main = main, MainInput = input, CheckEveryMs = 20 };
            run.Reactions.Add(ReactionOn(0, "urgente", urgent, new Point(200, 100), new Size(320, 240), Taps(700), input, "continue"));
            try
            {
                player.StartFlow(run, FlowFixSettings(false), null, null, "", 0);
                Assert(WaitUntil(delegate { return !player.IsRunning; }, 4000), "o fluxo não terminou");
                Equal("C700,C23,C50", string.Join(",", input.Events), "o passo interrompido pela reação não foi refeito");
            }
            finally { player.StopAndWait(3000); }
        }
    }
}
