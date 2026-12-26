using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunStorageReviewTests()
        {
            Run("Editor: valida o destino antes de um toque real", TestReviewedEditorSafety);
            Run("Biblioteca: uma edição antiga não substitui outra nem recria um arquivo apagado", TestReviewedSource);
            Run("Fluxos: pacote sem ensaio ou cache, sem macro avulso e sem duplicata", TestReviewedPackage);
            Run("Fluxos: falha no último arquivo desfaz só macros novos", TestReviewedRollback);
            Run("Fluxos: importar preserva nomes pendentes e numerados até restaurar", TestReviewedReservedImports);
            Run("Outra versão: retira só o vínculo das fotos e desvia dos nomes pendentes", TestReviewedPreviousCopy);
            Run("Gravações: índice final bloqueado preserva rodada ao parar e fechar", TestReviewedFinalIndex);
            Run("Gravações: falha na última foto aguarda escolha e tarefa atrasada preserva o vínculo recente", TestReviewedLateWrite);
            Run("Gravações: fluxos restauráveis e leitura incerta protegem fotos", TestReviewedRestorableRecording);
            Run("Gravações: foto bloqueada mantém o índice e admite nova tentativa", TestReviewedDeletion);
            Run("Fluxos: pasta inacessível não é uma lista vazia", TestReviewedListError);
        }

        private static void TestReviewedReservedImports()
        {
            foreach (bool fail in new[] { true, false })
            {
                StorageReset();
                try
                {
                    string original = SaveMacro(ClientMacro(StorageMain, 6), StorageMain);
                    string waiting = FlowLibrary.Save(new Flow { Main = Path.GetFileName(original) }, "Pendente");
                    Assert(MacroLibrary.Trash(original), "a dependência não foi para a Lixeira");
                    string trash = Path.Combine(MacroLibrary.TrashDir, Path.GetFileName(original));
                    var numbered = new Flow();
                    numbered.Reactions.Add(new Reaction { Act = "macro", Macro = (StorageMain + " 2.json").ToUpperInvariant() });
                    Assert(FlowLibrary.Trash(FlowLibrary.Save(numbered, "Restaurável")), "não reservou a variante");
                    var package = StorageBundle(StorageFlow(), StorageMacros(), 1);
                    if (fail)
                    {
                        Directory.CreateDirectory(FlowLibrary.PathFor(StorageFlow().Name));
                        var before = StorageDisk();
                        bool refused = false;
                        try { FlowLibrary.ImportBundle(package); }
                        catch (IOException) { refused = true; }
                        catch (UnauthorizedAccessException) { refused = true; }
                        Assert(refused, "o último arquivo não foi recusado");
                        AssertStorageUnchanged(before);
                    }
                    else
                    {
                        var imported = Flow.Load(FlowLibrary.ImportBundle(package).FlowPath);
                        Equal(StorageMain + " 3.json", imported.Main, "ocupou o nome original ou a variante restaurável");
                        Equal(3, Macro.Load(FlowLibrary.MacroPath(imported.Main)).Steps.Count, "o pacote perdeu o principal");
                        Equal(0, FlowLibrary.ImportBundle(package).MacrosAdded, "reimportar duplicou a variante");
                        string single = MacroLibrary.SaveImported(ClientMacro(StorageMain, 5), StorageMain);
                        Equal(StorageMain + " 4.json", Path.GetFileName(single), "o JSON avulso ocupou a pendência");
                    }
                    Assert(!File.Exists(original) && FlowLibrary.Describe(waiting).MainMissing, "a importação reativou o fluxo local");
                    Equal(1, FlowLibrary.WaitingFor(trash).Count, "a restauração perdeu o vínculo pendente");
                    Equal(original, MacroLibrary.Restore(trash), "restaurar não recuperou o nome certo");
                    Equal(6, Macro.Load(original).Steps.Count, "a restauração trocou os comandos");
                }
                finally { StorageReset(); }
            }
        }

        private static void TestReviewedPreviousCopy()
        {
            FreshBox();
            try
            {
                string old = Path.Combine(ImportBox, "antiga"), target = Path.Combine(ImportBox, "nova");
                foreach (var root in new[] { old, target })
                {
                    Directory.CreateDirectory(Path.Combine(root, "Macros", "Lixeira"));
                    Directory.CreateDirectory(Path.Combine(root, "Fluxos"));
                }
                var macro = ReferenceMacroFixture();
                macro.VisualReference = ReferenceFixtureForTests();
                macro.FrameRecordingId = RoundRecordings.NewId(DateTime.Now);
                foreach (string item in new[] { "Macros\\A.json", "Macros\\B.json", "Macros\\Lixeira\\C.json", "macro.json" })
                    macro.Save(Path.Combine(old, item));
                new Flow { Main = "A.json" }.Save(Path.Combine(old, "Fluxos", "Trazido.json"));
                var waiting = new Flow { Main = "A.json" };
                waiting.Reactions.Add(new Reaction { Act = "macro", Macro = "A 2.json" });
                waiting.Save(Path.Combine(target, "Fluxos", "Pendente.json"));
                var source = new Importer.Source { Root = old };
                var result = Importer.Copy(source, target, false, false);
                Equal("", string.Join(" | ", result.Failed.ToArray()), "a cópia falhou");
                Equal("A 3.json", Flow.Load(Path.Combine(target, "Fluxos", "Trazido.json")).Main, "não desviou dos nomes pendentes");
                Assert(!File.Exists(Path.Combine(target, "Macros", "A.json")), "o fluxo antigo recebeu outro macro");
                foreach (string item in new[] { "Macros\\A 3.json", "Macros\\B.json", "Macros\\Lixeira\\C.json", "macro.json" })
                {
                    var copied = Macro.Load(Path.Combine(target, item));
                    Equal("", copied.FrameRecordingId, "o vínculo local veio na cópia " + item);
                    Equal(macro.VisualReference.ImageJpeg, copied.VisualReference.ImageJpeg, "a foto incorporada sumiu");
                }
                Equal(macro.FrameRecordingId, Macro.Load(Path.Combine(old, "Macros", "A.json")).FrameRecordingId, "alterou o original");
                Equal(0, Importer.Copy(source, target, false, false).Copied, "sem galeria, duplicou o macro");
            }
            finally { Directory.Delete(ImportBox, true); }
        }

        private static void TestReviewedFinalIndex()
        {
            FreshRecordingsDir(); FreshFlows();
            var viewer = MainForm.ShowViewerForTests;
            int opened = 0;
            MainForm.ShowViewerForTests = delegate { opened++; return null; };
            try
            {
                WithControl3517(false, delegate(MainForm form)
                {
                    var old = MakeRecordingAt(DateTime.Now.AddHours(-2), 189);
                    string path = FlowLibrary.Save(new Flow { Recording = old.Id }, "Última rodada");
                    foreach (bool closing in new[] { false, true })
                    {
                        var rec = StartRecording("Nova", DateTime.Now);
                        Assert(rec.Feed(Backdrop(64, 48, 191), 0), "a foto não entrou na fila");
                        Assert(WaitUntil(delegate
                        {
                            var partial = RoundRecordings.Open(rec.Id);
                            return partial != null && partial.Shots.Count > 0 && !partial.Finished;
                        }, 5000), "faltou o índice parcial legível");
                        var take = NewTake(form, 0, path, false);
                        take.GetType().GetField("_rec", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(take, rec);
                        take.GetType().GetProperty("Before").SetValue(take, old.Id, null);
                        using (File.Open(Path.Combine(rec.Folder, RoundRecording.IndexName), FileMode.Open, FileAccess.Read, FileShare.Read))
                        {
                            if (closing) take.GetType().GetMethod("EndOnClose").Invoke(take, null);
                            else
                            {
                                take.GetType().GetMethod("End").Invoke(take, new object[] { "Parado", "" });
                                Assert(PumpUntil(delegate { return FormField<Control>(form, "lblInfo").Text.Contains("Não consegui guardar"); }, 5000),
                                    "não avisou sobre a falha no índice final");
                            }
                        }
                        Assert(rec.FinishError != null && !RoundRecordings.Open(rec.Id).Finished, "o índice parcial virou definitivo");
                        Equal(old.Id, Flow.Load(path).Recording, "o vínculo anterior mudou");
                        Assert(File.Exists(old.PhotoPath(0)) && RoundRecordings.Open(old.Id).Finished, "perdeu as fotos anteriores");
                        Equal(0, opened, "abriu a gravação incompleta");
                    }
                });
            }
            finally { MainForm.ShowViewerForTests = viewer; FreshFlows(); FreshRecordingsDir(); }
        }

        private static void TestReviewedLateWrite()
        {
            FreshFlows(); FreshRecordingsDir();
            var viewer = MainForm.ShowViewerForTests;
            var beforeWrite = RoundRecorder.BeforeWriteForTests;
            bool? pending = null;
            MainForm.ShowViewerForTests = delegate(RecordingViewer v) { pending = v.Pending; return null; };
            using (var entered = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            try
            {
                WithControl3517(false, delegate(MainForm form)
                {
                    var old = MakeRecordingAt(DateTime.Now.AddHours(-2), 190);
                    string path = FlowLibrary.Save(new Flow { Recording = old.Id }, "Anterior");
                    var rec = StartRecording("Pendente", DateTime.Now);
                    Assert(FeedAndWait(rec, Backdrop(64, 48, 192), 0), "faltou a primeira foto");
                    var take = NewTake(form, 0, path, false);
                    take.GetType().GetField("_rec", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(take, rec);
                    take.GetType().GetProperty("Before").SetValue(take, old.Id, null);
                    RoundRecorder.BeforeWriteForTests = delegate
                    {
                        entered.Set(); release.WaitOne(5000);
                        throw new IOException("falha na última foto");
                    };
                    Assert(rec.Feed(Backdrop(64, 48, 194), 1000) && entered.WaitOne(3000), "a última foto não começou");
                    take.GetType().GetMethod("End").Invoke(take, new object[] { "Parado", "" });
                    Assert(WaitUntil(delegate { return !rec.Accepting; }, 3000), "não iniciou o esvaziamento da fila");
                    release.Set();
                    Assert(PumpUntil(delegate { return pending.HasValue; }, 5000) && pending == true, "a falha tardia substituiu a gravação sem escolha");
                    Equal(old.Id, Flow.Load(path).Recording, "a gravação com erro substituiu a anterior");

                    RoundRecorder.BeforeWriteForTests = beforeWrite;
                    var late = NewTake(form, 0, path, false);
                    late.GetType().GetProperty("Before").SetValue(late, old.Id, null);
                    var current = MakeRecordingAt(DateTime.Now, 196);
                    var flow = Flow.Load(path); flow.Recording = current.Id; FlowLibrary.SaveOver(flow, path);
                    typeof(MainForm).GetMethod("AfterTake", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(form, new object[] { late, MakeRecordingAt(DateTime.Now, 198), null });
                    Equal(current.Id, Flow.Load(path).Recording, "o retorno tardio substituiu uma rodada mais recente");
                    string replaced;
                    var refusal = MainForm.LinkRecordingIfCurrent(path, MakeRecordingAt(DateTime.Now, 199), old.Id, out replaced);
                    Assert(!string.IsNullOrEmpty(refusal) && replaced == null && Flow.Load(path).Recording == current.Id &&
                        RoundRecordings.Exists(current.Id), "uma escolha atrasada apagou uma gravação mais recente");
                });
            }
            finally
            {
                release.Set(); RoundRecorder.BeforeWriteForTests = beforeWrite; MainForm.ShowViewerForTests = viewer;
                FreshFlows(); FreshRecordingsDir();
            }
        }

        private static void TestReviewedRestorableRecording()
        {
            FreshFlows(); FreshRecordingsDir();
            try
            {
                var old = MakeRecordingAt(DateTime.Now.AddDays(-40), 180);
                string a = FlowLibrary.Save(new Flow { Recording = old.Id }, "A");
                string b = FlowLibrary.Save(new Flow { Recording = old.Id }, "B");
                Assert(FlowLibrary.Trash(b), "B não foi para a Lixeira");
                string replaced;
                var fresh = MakeRecordingAt(DateTime.Now, 182);
                Equal(null, MainForm.LinkRecordingIfCurrent(a, fresh, old.Id, out replaced), "não trocou a rodada de A");
                RoundRecordings.Cleanup(0, DateTime.Now, null);
                string back = FlowLibrary.Restore(Path.Combine(FlowLibrary.TrashDir, Path.GetFileName(b)));
                Equal(old.Id, Flow.Load(back).Recording, "a restauração mudou a rodada");
                Assert(File.Exists(old.PhotoPath(0)) && RoundRecordings.Exists(old.Id), "restaurar B perdeu as fotos");
                File.WriteAllText(Path.Combine(FlowLibrary.TrashDir, "desconhecido.json"), "{");
                Equal(null, MainForm.LinkRecordingIfCurrent(a, MakeRecordingAt(DateTime.Now, 183), fresh.Id, out replaced), "não trocou a rodada");
                Assert(RoundRecordings.Exists(fresh.Id), "ignorou uma falha de leitura da Lixeira");
            }
            finally { FreshFlows(); FreshRecordingsDir(); }
        }

        private static void TestReviewedEditorSafety()
        {
            var step = new Step { X = 0, Y = 0 };
            Assert(EditorForm.EmulatorTestProblem(step, "640x480", 640, 480) == null, "recusou o canto válido");
            Assert(EditorForm.EmulatorTestProblem(step, "640x480", 0, 0) != null, "tamanho desconhecido foi aceito");
            Assert(EditorForm.EmulatorTestProblem(step, "640x480", 480, 640) != null, "orientação trocada foi aceita");
            step.KindValue = StepKind.Swipe;
            step.X2 = 640;
            Assert(EditorForm.EmulatorTestProblem(step, "640x480", 640, 480) != null, "arrasto terminava fora da tela");
            step.KindValue = StepKind.Tap;
            step.Find = new StepFind();
            Assert(EditorForm.EmulatorTestProblem(step, "640x480", 640, 480) != null, "busca virou toque fixo");
        }

        private static void TestReviewedSource()
        {
            StorageReset();
            try
            {
                var path = SaveMacro(ClientMacro(StorageMain, 3), StorageMain);
                var stale = Macro.Load(path).Clone();
                var fresh = Macro.Load(path);
                fresh.Steps[0].X++;
                MacroLibrary.SaveOver(fresh, path);
                fresh.Steps[0].X++;
                MacroLibrary.SaveOver(fresh, path);
                var before = File.ReadAllText(path);
                bool refused = false;
                try { MacroLibrary.SaveOver(stale, path); }
                catch (InvalidDataException) { refused = true; }
                Assert(refused && File.ReadAllText(path) == before, "perdeu as alterações mais recentes");
                File.Delete(path);
                refused = false;
                try { MacroLibrary.SaveOver(fresh, path); }
                catch (IOException) { refused = true; }
                Assert(refused && !File.Exists(path), "recriou o arquivo");
            }
            finally { StorageReset(); }
        }

        private static void TestReviewedPackage()
        {
            StorageReset();
            try
            {
                var macro = ClientMacro(StorageMain, 3);
                macro.FrameRecordingId = "20261019-111213-beef";
                SaveMacro(macro, StorageMain);
                var flow = StorageFlow();
                SaveMacro(ClientMacro(StorageAnswer, 2), StorageAnswer);
                flow.LastRehearsal = "local-check";
                var r = flow.Reactions[0];
                r.MarkChecked(false, "local-note");
                r.BadImage = "local-crop";
                List<string> missing;
                string summary;
                var package = FlowLibrary.ExportBundle(flow, out missing, out summary);
                Assert(!package.Contains("local-check") && !package.Contains("local-note") &&
                    !package.Contains("local-crop") && !package.Contains("20261019-111213-beef"), "exportou dados locais");
                Assert(r.Checked == "bad" && r.BadImage == "local-crop", "apagou o ensaio local");
                Equal(0, FlowLibrary.ImportBundle(package).MacrosAdded, "duplicou macro com cache");
                Equal(0, FlowLibrary.ImportBundle(package).MacrosAdded, "reimportou duplicatas");
                var macros = StorageMacros();
                macros.Add(StorageNew + ".json", StorageJson(ClientMacro(StorageNew, 1)));
                FlowLibrary.ImportBundle(StorageBundle(StorageFlow(), macros, 1));
                Assert(!File.Exists(MacroLibrary.PathFor(StorageNew)), "gravou um arquivo fora do fluxo");
            }
            finally { StorageReset(); }
        }

        private static void TestReviewedRollback()
        {
            StorageReset();
            try
            {
                SaveMacro(ClientMacro(StorageMain, 3), StorageMain);
                var flow = StorageFlow();
                // A same-name directory leaves no writable flow destination.
                Directory.CreateDirectory(FlowLibrary.PathFor(flow.Name));
                var before = StorageDisk();
                bool failed = false;
                try { FlowLibrary.ImportBundle(StorageBundle(flow, StorageMacros(), 1)); }
                catch (IOException) { failed = true; }
                catch (UnauthorizedAccessException) { failed = true; }
                Assert(failed, "o arquivo final não deveria ter sido criado");
                AssertStorageUnchanged(before);
            }
            finally { StorageReset(); }
        }

        private static void TestReviewedDeletion()
        {
            FreshRecordingsDir();
            try
            {
                var rec = MakeRecordingAt(DateTime.Now, 113);
                var photo = rec.PhotoPath(0);
                using (var held = new FileStream(photo, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    Assert(!RoundRecordings.Delete(rec.Id), "anunciou sucesso com foto bloqueada");
                    Assert(File.Exists(Path.Combine(rec.Folder, RoundRecording.IndexName)), "perdeu o índice");
                }
                Assert(RoundRecordings.Delete(rec.Id) && !File.Exists(photo), "a nova tentativa não apagou a foto");
            }
            finally { FreshRecordingsDir(); }
        }

        private static void TestReviewedListError()
        {
            StorageReset();
            try
            {
                FlowLibrary.Ensure();
                Directory.Delete(FlowLibrary.Dir, false);
                File.WriteAllText(FlowLibrary.Dir, "arquivo em vez de diretório");
                List<FlowEntry> rows;
                string error;
                Assert(!FlowLibrary.TryAll(out rows, out error) && rows == null &&
                    !string.IsNullOrEmpty(error), "falha de listagem virou lista vazia");
                Assert(!FlowLibrary.TryUsersOf(MacroLibrary.PathFor(StorageMain), out rows, out error),
                    "concluiu que o macro não era compartilhado");
            }
            finally
            {
                if (File.Exists(FlowLibrary.Dir)) File.Delete(FlowLibrary.Dir);
                StorageReset();
            }
        }
    }
}
