using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunFlowStorageFixTests()
        {
            Run("3.3.5: importar sem um macro: a parte vem vazia e avisada, nunca o homônimo daqui", TestFlowImportMissingComesEmpty);
            Run("3.3.5: macro vazio, ilegível, autoclique, com ação inválida ou repetido não entra; a parte vem vazia com o motivo", TestFlowImportUnusableMacrosComeEmpty);
            Run("3.3.5: arquivo danificado continua recusado sem escrever nada", TestFlowImportDamagedRefused);
            Run("3.3.4: pacote válido preserva conteúdo e reutiliza cópias", TestFlowImportCompleteAndRepeat);
            Run("3.3.4: rename recusa fluxo protegido ou ilegível", TestFlowRenameProtectedDependency);
            Run("3.3.4: rename restaura fluxo anterior após falha parcial", TestFlowRenamePartialRollback);
            Run("3.3.4: rollback incompleto mantém ambos os macros", TestFlowRenameFailedRollbackKeepsBoth);
            Run("3.3.4: falha ao remover original mantém dependências válidas", TestFlowRenameOriginalDeleteFails);
            Run("3.3.4: rename atualiza todos os fluxos e lixeira", TestFlowRenameAllDependencies);
        }

        private const string StorageMain = "Storage334 Principal";
        private const string StorageAnswer = "Storage334 Resposta";
        private const string StorageNew = "Storage334 Renomeado";

        private static void StorageReset()
        {
            FlowLibrary.BeforeRetargetWriteForTests = null;
            if (Directory.Exists(FlowLibrary.Dir))
                foreach (var p in Directory.GetFiles(FlowLibrary.Dir, "*", SearchOption.AllDirectories))
                    File.SetAttributes(p, FileAttributes.Normal);
            FreshFlows();
            DeleteMacros("Storage334");
        }

        private static string StorageJson(Macro m)
        {
            return new JavaScriptSerializer { MaxJsonLength = Macro.MaxMacroFileBytes }.Serialize(m);
        }

        private static string StorageBundle(Flow f, Dictionary<string, string> macros, object version)
        {
            return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(new Dictionary<string, object>
            {
                { "MacroTouchFluxo", version }, { "Flow", f.ToJson() }, { "Macros", macros }
            });
        }

        private static Flow StorageFlow()
        {
            var f = new Flow { Name = "Storage334 Fluxo", Main = StorageMain + ".json" };
            f.Reactions.Add(new Reaction { Name = "Resposta", Act = "macro", Macro = StorageAnswer + ".json" });
            return f;
        }

        private static Dictionary<string, string> StorageMacros()
        {
            return new Dictionary<string, string>
            {
                { StorageMain + ".json", StorageJson(ClientMacro(StorageMain, 3)) },
                { StorageAnswer + ".json", StorageJson(ClientMacro(StorageAnswer, 2)) }
            };
        }

        private static Dictionary<string, string> StorageDisk()
        {
            var before = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var dir in new[] { MacroLibrary.Dir, FlowLibrary.Dir })
                if (Directory.Exists(dir))
                    foreach (var file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                        before[file] = Convert.ToBase64String(File.ReadAllBytes(file));
            return before;
        }

        private static void AssertStorageUnchanged(Dictionary<string, string> before)
        {
            var after = StorageDisk();
            Equal(before.Count, after.Count, "a importação recusada criou arquivos");
            foreach (var kv in before)
                Assert(after.ContainsKey(kv.Key) && after[kv.Key] == kv.Value, "a importação recusada alterou " + kv.Key);
        }

        private static void RefuseStorageBundle(string text, string message)
        {
            var before = StorageDisk();
            bool refused = false;
            try { FlowLibrary.ImportBundle(text); }
            catch (InvalidDataException) { refused = true; }
            Assert(refused, message);
            AssertStorageUnchanged(before);
        }

        // The macros here by the flow's names, different from the file's
        // (a first step at x = 654 and 321): the ones the import must never use.
        private static string[] StorageLocalNamesakes()
        {
            var main = ClientMacro(StorageMain, 5);
            main.Steps[0].X = 654;
            var answer = ClientMacro(StorageAnswer, 4);
            answer.Steps[0].X = 321;
            return new[] { SaveMacro(main, StorageMain), SaveMacro(answer, StorageAnswer) };
        }

        // 3.3.5: a macro the file does not bring leaves its part empty and
        // said; the macro here by the same name is never used for it (the
        // 3.3.4 refused the whole file; the 3.3.3 used the one here).
        private static void TestFlowImportMissingComesEmpty()
        {
            foreach (bool mainMissing in new[] { false, true })
            {
                StorageReset();
                try
                {
                    var locals = StorageLocalNamesakes();
                    var before = new[] { File.ReadAllBytes(locals[0]), File.ReadAllBytes(locals[1]) };
                    var macros = StorageMacros();
                    string gone = mainMissing ? StorageMain : StorageAnswer;
                    macros.Remove(gone + ".json");
                    var res = FlowLibrary.ImportBundle(StorageBundle(StorageFlow(), macros, 1));
                    var got = Flow.Load(res.FlowPath);
                    Assert(got != null, "o fluxo sem um macro não entrou");
                    Equal(1, res.Missing.Count, "o aviso não listou só o que faltou: " + string.Join(" | ", res.Missing.ToArray()));
                    StringContains(res.Missing[0], "**" + gone + "**", "o aviso não disse qual macro faltou");
                    StringContains(res.Missing[0], "não veio no arquivo", "o aviso não disse por que faltou");
                    Equal(mainMissing, res.MainMissing, "o principal faltando não foi apontado");
                    if (mainMissing)
                    {
                        Equal("", got.Main, "o principal que faltou apontou para um macro daqui");
                        StringContains(res.Missing[0], "primeiro macro: ", "o aviso não disse que era o principal");
                        Equal(2, Macro.Load(FlowLibrary.MacroPath(got.Reactions[0].Macro)).Steps.Count, "a resposta que veio não entrou");
                    }
                    else
                    {
                        Equal("", got.Reactions[0].Macro, "a resposta que faltou apontou para um macro daqui");
                        Equal("macro", got.Reactions[0].Act, "a reação que faltou mudou de ação");
                        Equal(got.Reactions[0].Id, res.FirstMissingReaction, "a reação que faltou não foi apontada para o Resolver agora");
                        StringContains(res.Missing[0], "reação \"Resposta\"", "o aviso não disse qual reação ficou sem macro");
                        Equal(3, Macro.Load(FlowLibrary.MacroPath(got.Main)).Steps.Count, "o principal que veio não entrou");
                    }
                    Assert(SameBytes(before[0], File.ReadAllBytes(locals[0])) && SameBytes(before[1], File.ReadAllBytes(locals[1])),
                           "um homônimo daqui foi alterado");
                    Assert(!FlowReady(got) || !mainMissing, "sem principal, o fluxo ficou pronto para rodar");
                }
                finally { StorageReset(); }
            }
        }

        private static bool FlowReady(Flow f) { return f != null && !string.IsNullOrEmpty(f.Main); }

        // Every way a macro of the file can be unusable: it does not come into
        // the Library, its part comes empty, and the reason is said.
        private static void TestFlowImportUnusableMacrosComeEmpty()
        {
            var empty = ClientMacro(StorageAnswer, 1);
            empty.Steps.Clear();
            var auto = Macro.NewAutoClick();
            auto.Name = StorageAnswer;
            var invalidAction = ClientMacro(StorageAnswer, 2);
            invalidAction.Steps[0].Kind = 999;
            var cases = new[]
            {
                new[] { "{}", "ilegível" },
                new[] { "{broken", "ilegível" },
                new[] { StorageJson(empty), "está vazio" },
                new[] { StorageJson(auto), "é um autoclique" },
                new[] { StorageJson(invalidAction), "tem ações inválidas" },
                new[] { "repetido", "veio repetido no arquivo" },
            };
            foreach (var c in cases)
            {
                StorageReset();
                try
                {
                    var macros = StorageMacros();
                    if (c[0] == "repetido") macros.Add((StorageAnswer + ".json").ToUpperInvariant(), StorageJson(ClientMacro(StorageAnswer, 7)));
                    else macros[StorageAnswer + ".json"] = c[0];
                    var res = FlowLibrary.ImportBundle(StorageBundle(StorageFlow(), macros, 1));
                    var got = Flow.Load(res.FlowPath);
                    Equal("", got.Reactions[0].Macro, "com o macro " + c[1] + ", a reação apontou para ele");
                    Equal(1, res.Missing.Count, "com o macro " + c[1] + ", o aviso não listou a parte");
                    StringContains(res.Missing[0], c[1], "o aviso não deu o motivo \"" + c[1] + "\"");
                    Equal(0, Directory.GetFiles(MacroLibrary.Dir, StorageAnswer + "*.json").Length,
                          "o macro " + c[1] + " entrou na Biblioteca");
                    Equal(3, Macro.Load(FlowLibrary.MacroPath(got.Main)).Steps.Count, "o principal que veio bem não entrou");
                }
                finally { StorageReset(); }
            }
            // A reference with a folder in it: the part comes empty, said as such.
            StorageReset();
            try
            {
                var raw = new JavaScriptSerializer().Serialize(new Dictionary<string, object>
                {
                    { "MacroTouchFluxo", 1 },
                    { "Flow", "{\"Name\":\"Storage334 Caminho\",\"Main\":\"..\\\\" + StorageMain + ".json\",\"Reactions\":[]}" },
                    { "Macros", StorageMacros() }
                });
                var res = FlowLibrary.ImportBundle(raw);
                Equal("", Flow.Load(res.FlowPath).Main, "uma referência com pasta virou um principal");
                Assert(res.MainMissing, "a referência com pasta não foi dada como faltando");
                StringContains(res.Missing[0], "nome inválido no arquivo", "a referência com pasta não foi dita");
            }
            finally { StorageReset(); }
        }

        // A file that is not a flow as the app writes it: refused, nothing written.
        private static void TestFlowImportDamagedRefused()
        {
            StorageReset();
            try
            {
                RefuseStorageBundle(StorageBundle(StorageFlow(), StorageMacros(), 2), "uma versão desconhecida foi aceita");
                RefuseStorageBundle(StorageBundle(StorageFlow(), StorageMacros(), "1"), "uma versão sem tipo válido foi aceita");
                var ser = new JavaScriptSerializer();
                RefuseStorageBundle(ser.Serialize(new Dictionary<string, object>
                {
                    { "MacroTouchFluxo", 1 }, { "Flow", StorageFlow().ToJson() }
                }), "pacote sem lista de macros foi aceito");
                RefuseStorageBundle(ser.Serialize(new Dictionary<string, object>
                {
                    { "MacroTouchFluxo", 1 }, { "Flow", "{broken" }, { "Macros", StorageMacros() }
                }), "fluxo ilegível foi aceito");
                var hurt = StorageFlow();
                hurt.Reactions[0].Images.Add(new ReactionImage { Png = "x", X = 0, Y = 0, W = 1, H = 1, RefW = 1, RefH = 1 });
                var hurtJson = ser.Serialize(hurt);   // as written by hand: not sanitized
                RefuseStorageBundle(ser.Serialize(new Dictionary<string, object>
                {
                    { "MacroTouchFluxo", 1 }, { "Flow", hurtJson }, { "Macros", StorageMacros() }
                }), "fluxo com imagem inválida foi aceito");
            }
            finally { StorageReset(); }
        }

        private static void TestFlowImportCompleteAndRepeat()
        {
            StorageReset();
            try
            {
                var local = ClientMacro(StorageAnswer, 4);
                local.Steps[0].X = 321;
                var localPath = SaveMacro(local, StorageAnswer);
                var untouched = File.ReadAllBytes(localPath);
                var bundle = StorageBundle(StorageFlow(), StorageMacros(), 1);
                var imported = FlowLibrary.ImportBundle(bundle);
                var got = Flow.Load(imported.FlowPath);
                Equal(2, imported.MacrosAdded, "o pacote completo não importou os dois macros");
                Equal(3, Macro.Load(FlowLibrary.MacroPath(got.Main)).Steps.Count, "principal incorreto");
                Equal(2, Macro.Load(FlowLibrary.MacroPath(got.Reactions[0].Macro)).Steps.Count, "resposta não veio do pacote");
                Assert(SameBytes(untouched, File.ReadAllBytes(localPath)), "o homônimo local foi alterado");
                var again = FlowLibrary.ImportBundle(bundle);
                Equal(0, again.MacrosAdded, "importar de novo duplicou macros idênticos");
                Equal(2, again.MacrosSame, "importar de novo não reutilizou os dois macros");
            }
            finally { StorageReset(); }
        }

        private static List<string> StorageDependents(string macroPath)
        {
            var a = new Flow { Main = Path.GetFileName(macroPath) };
            var b = new Flow();
            b.Reactions.Add(new Reaction { Act = "macro", Macro = Path.GetFileName(macroPath) });
            return new List<string> { FlowLibrary.Save(a, "Storage334 A"), FlowLibrary.Save(b, "Storage334 B") };
        }

        private static string RefuseStorageRename(string original)
        {
            try { MacroLibrary.Rename(original, StorageNew); }
            catch (IOException ex) { return ex.Message; }
            throw new Exception("a renomeação com dependência indisponível terminou como sucesso");
        }

        private static void TestFlowRenameProtectedDependency()
        {
            StorageReset();
            try
            {
                var original = SaveMacro(ClientMacro(StorageMain, 3), StorageMain);
                var flows = StorageDependents(original);
                var bytes = File.ReadAllBytes(flows[0]);
                File.SetAttributes(flows[0], FileAttributes.ReadOnly);
                var message = RefuseStorageRename(original);
                Assert(File.Exists(original), "renomear apagou o original de um fluxo protegido");
                Assert(SameBytes(bytes, File.ReadAllBytes(flows[0])), "o fluxo protegido mudou");
                StringContains(message, "mantidos", "o erro não explica a cópia preservada");
                File.SetAttributes(flows[0], FileAttributes.Normal);
                using (var locked = new FileStream(flows[1], FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    RefuseStorageRename(original);
                Assert(File.Exists(original), "fluxo ilegível permitiu remover a dependência original");
                Equal(Path.GetFileName(original), Flow.Load(flows[0]).Main, "a recusa mudou outro fluxo");
            }
            finally { StorageReset(); }
        }

        private static void TestFlowRenamePartialRollback()
        {
            StorageReset();
            try
            {
                var original = SaveMacro(ClientMacro(StorageMain, 3), StorageMain);
                var flows = StorageDependents(original);
                var before = new Dictionary<string, byte[]>();
                foreach (var p in flows) before[p] = File.ReadAllBytes(p);
                int writes = 0, restores = 0;
                FlowLibrary.BeforeRetargetWriteForTests = delegate(string path, bool restore)
                {
                    if (restore) { restores++; return; }
                    if (++writes == 2) File.SetAttributes(path, FileAttributes.ReadOnly);
                };
                var message = RefuseStorageRename(original);
                Equal(2, writes, "a fronteira não falhou depois do primeiro fluxo salvo");
                Equal(1, restores, "o primeiro fluxo não passou pelo rollback");
                foreach (var kv in before) Assert(SameBytes(kv.Value, File.ReadAllBytes(kv.Key)), "rollback não restaurou os bytes de " + kv.Key);
                Assert(File.Exists(original) && File.Exists(MacroLibrary.PathFor(StorageNew)), "falha parcial apagou um dos nomes usados");
                StringContains(message, "referências anteriores", "rollback não explicou o resultado");
            }
            finally { StorageReset(); }
        }

        private static void TestFlowRenameFailedRollbackKeepsBoth()
        {
            StorageReset();
            try
            {
                var original = SaveMacro(ClientMacro(StorageMain, 3), StorageMain);
                var flows = StorageDependents(original);
                int writes = 0;
                FlowLibrary.BeforeRetargetWriteForTests = delegate(string path, bool restore)
                {
                    if (restore || ++writes == 2) File.SetAttributes(path, FileAttributes.ReadOnly);
                };
                var message = RefuseStorageRename(original);
                Assert(File.Exists(original) && File.Exists(MacroLibrary.PathFor(StorageNew)), "rollback incompleto deixou dependência sem arquivo");
                int old = 0, updated = 0;
                foreach (var path in flows)
                    foreach (var file in Flow.Load(path).MacroNames())
                    {
                        Assert(File.Exists(FlowLibrary.MacroPath(file)), "referência quebrada depois do rollback incompleto: " + file);
                        if (file == Path.GetFileName(original)) old++; else updated++;
                    }
                Equal(1, old, "a prova não deixou referência antiga");
                Equal(1, updated, "a prova não deixou referência atualizada");
                StringContains(message, "Não consegui restaurar", "rollback incompleto foi ocultado");
                StringContains(message, "mantenha os dois", "o erro não explicou como preservar dependências");
            }
            finally { StorageReset(); }
        }

        private static void TestFlowRenameAllDependencies()
        {
            StorageReset();
            try
            {
                var original = SaveMacro(ClientMacro(StorageMain, 3), StorageMain);
                var flows = StorageDependents(original);
                var trashed = FlowLibrary.Save(new Flow { Main = Path.GetFileName(original) }, "Storage334 Lixeira");
                Assert(FlowLibrary.Trash(trashed), "não preparou a dependência na lixeira");
                flows.Add(Path.Combine(FlowLibrary.TrashDir, Path.GetFileName(trashed)));
                var renamed = MacroLibrary.Rename(original, StorageNew);
                Assert(!File.Exists(original) && File.Exists(renamed), "rename válido não concluiu");
                foreach (var path in flows)
                    foreach (var file in Flow.Load(path).MacroNames())
                        Equal(Path.GetFileName(renamed), file, "uma dependência ficou com o nome antigo");
            }
            finally { StorageReset(); }
        }

        private static void TestFlowRenameOriginalDeleteFails()
        {
            StorageReset();
            string original = null;
            try
            {
                original = SaveMacro(ClientMacro(StorageMain, 3), StorageMain);
                var flows = StorageDependents(original);
                File.SetAttributes(original, FileAttributes.ReadOnly);
                var message = RefuseStorageRename(original);
                Assert(File.Exists(original) && File.Exists(MacroLibrary.PathFor(StorageNew)), "falha ao apagar original perdeu um dos macros");
                foreach (var path in flows)
                    foreach (var file in Flow.Load(path).MacroNames())
                    {
                        Equal(StorageNew + ".json", file, "as dependências não foram atualizadas antes de remover o original");
                        Assert(File.Exists(FlowLibrary.MacroPath(file)), "a dependência atualizada não existe");
                    }
                StringContains(message, "fluxos a acompanham", "o erro não explica que os fluxos já usam o novo nome");
            }
            finally
            {
                if (original != null && File.Exists(original)) File.SetAttributes(original, FileAttributes.Normal);
                StorageReset();
            }
        }
    }
}
