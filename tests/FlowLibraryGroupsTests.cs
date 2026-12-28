using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterFlowLibraryGroupsTests()
        {
            Run("biblioteca organizada: legado não é inferido; origem explícita é reversível", TestCatalogExplicitOrigin);
            Run("biblioteca organizada: macro e fluxo renomeados mantêm origem e referências", TestCatalogRename);
            Run("biblioteca organizada: renomear para nome desocupado não adota origem antiga", TestCatalogVacatedRename);
            Run("biblioteca organizada: falha de catálogo no nome desocupado ocorre antes de criar destino", TestCatalogVacatedRenameFailure);
            Run("biblioteca organizada: Lixeira reutilizada não transfere origem antiga ao restaurar legado", TestCatalogVacatedTrash);
            Run("biblioteca organizada: falha ao limpar origem antiga da Lixeira acontece antes de mover macro", TestCatalogVacatedTrashFailure);
            Run("biblioteca organizada: falha real de catálogo no renomear preserva ambos os macros", TestCatalogRenameFailure);
            Run("biblioteca organizada: Lixeira e restauração não apagam dependências nem classificação", TestCatalogTrashRestore);
            Run("biblioteca organizada: Lixeira de macros recusa junction e arquivos externos; caminho normal funciona", TestMacroTrashConfinement3511);
            Run("biblioteca organizada: catálogo inválido expõe macros sem sobrescrever; confinamento", TestCatalogUntrusted);
            Run("biblioteca organizada: Fluxos e pontos abrem editor sem substituir Controle", TestLibraryFlowNavigation);
            Run("biblioteca organizada: organização explícita pela interface e cancelar não salva", TestLibraryCatalogMenu);
            Run("biblioteca organizada: layout de fluxos em três escalas, lista e ações acessíveis", TestLibraryFlowLayout);
            Run("3.5.11 painel: a lista dos macros fecha com Esc, ao trocar de item e ao sair, sem mudar nada", TestReactionPickerLifetime3511);
            Run("3.5.11 painel: a lista dos macros grava a escolha uma vez, na reação certa", TestReactionPickerCallbacks3511);
            Run("3.5.11 painel: recolher e abrir os Ajustes fecham a lista sem perder o rascunho; o cartão volta com os rótulos inteiros", TestReactionPickerFold3511);
        }

        private static void WithCatalogFixture(Action<string, string, string, Flow> check)
        {
            ResetFormState(); FreshFlows();
            byte[] previous = File.Exists(AutomationCatalog.FilePath) ? File.ReadAllBytes(AutomationCatalog.FilePath) : null;
            if (File.Exists(AutomationCatalog.FilePath)) File.Delete(AutomationCatalog.FilePath);
            string main = null, child = null;
            try
            {
                main = SaveMacro(StepsMacro("Catálogo inicial", "desktop"), "cat-inicial");
                child = SaveMacro(StepsMacro("Catálogo filho", "desktop"), "cat-filho");
                var flow = new Flow { Main = Path.GetFileName(main) };
                flow.Reactions.Add(new Reaction { Name = "Imagem ensinada", Act = "macro", Macro = Path.GetFileName(child), Then = "switch",
                    Next = new FlowNode { Macro = Path.GetFileName(child) } });
                string path = FlowLibrary.Save(flow, "Catálogo fluxo");
                check(main, child, path, flow);
            }
            finally
            {
                AutomationCatalog.BeforeWriteForTests = null;
                FreshFlows(); DeleteMacros("cat-inicial", "cat-filho", "cat-renomeado", "cat-novo"); ResetFormState();
                if (previous == null) { if (File.Exists(AutomationCatalog.FilePath)) File.Delete(AutomationCatalog.FilePath); }
                else File.WriteAllBytes(AutomationCatalog.FilePath, previous);
            }
        }

        private static void TestCatalogExplicitOrigin()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                Assert(AutomationCatalog.IsVisibleInMacros(main), "o uso por um fluxo ocultou um macro legado");
                Equal("", AutomationCatalog.OriginFlow(main), "inferiu origem de um macro simples reutilizado");
                var bytes = File.ReadAllBytes(child); var saved = File.GetLastWriteTimeUtc(child);
                Assert(AutomationCatalog.MarkCreatedForFlow(child, path), "não marcou a origem explícita: " + AutomationCatalog.LastError);
                Assert(!AutomationCatalog.IsVisibleInMacros(child), "macro criado no fluxo não foi organizado nele");
                Equal(path, AutomationCatalog.OriginFlow(child), "origem não voltou como caminho local normalizado");
                Assert(AutomationCatalog.IsVisibleInMacros(main), "classificar um filho também ocultou o macro reutilizado");
                Assert(AutomationCatalog.SetVisibleInMacros(child, true) && AutomationCatalog.IsVisibleInMacros(child), "mostrar em Macros não reverteu a classificação");
                Assert(AutomationCatalog.SetVisibleInMacros(child, false) && !AutomationCatalog.IsVisibleInMacros(child), "não voltou à organização no fluxo");
                Equal(Convert.ToBase64String(bytes), Convert.ToBase64String(File.ReadAllBytes(child)), "organizar reescreveu o macro");
                Equal(saved, File.GetLastWriteTimeUtc(child), "organizar mudou a data da gravação");
                var catalog = File.ReadAllText(AutomationCatalog.FilePath);
                Assert(!catalog.Contains(Settings.Dir), "o catálogo publicou caminhos absolutos internos");
                List<string> missing;
                string exported = FlowLibrary.ExportBundle(flow, out missing);
                Assert(exported.IndexOf("OriginFlow", StringComparison.OrdinalIgnoreCase) < 0 && exported.IndexOf("catalog", StringComparison.OrdinalIgnoreCase) < 0,
                    "a exportação incluiu organização privada do computador");
                Assert(FlowLibrary.Trash(path), "não removeu o fluxo do ensaio");
                Assert(AutomationCatalog.IsVisibleInMacros(child), "um fluxo removido deixou seu macro escondido");
                var replacement = new Flow { Main = Path.GetFileName(child) };
                Equal(path, FlowLibrary.Save(replacement, "Catálogo fluxo"), "o ensaio não reutilizou o basename removido");
                Assert(AutomationCatalog.IsVisibleInMacros(child) && AutomationCatalog.OriginFlow(child) == "",
                    "um fluxo novo de mesmo nome adotou silenciosamente a organização do anterior");
            });
        }

        private static void TestCatalogRename()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                Assert(AutomationCatalog.MarkCreatedForFlow(child, path), "origem não foi salva");
                string renamed = MacroLibrary.Rename(child, "cat-renomeado");
                Assert(!File.Exists(child) && File.Exists(renamed), "rename não concluiu a movimentação");
                var updated = Flow.Load(path);
                Equal(Path.GetFileName(renamed), updated.Reactions[0].Macro, "a ação da reação ficou no nome anterior");
                Equal(Path.GetFileName(renamed), updated.Reactions[0].Next.Macro, "a etapa ficou no nome anterior");
                Assert(!AutomationCatalog.IsVisibleInMacros(renamed), "o novo nome perdeu a organização");
                string nextFlow = FlowLibrary.Rename(path, "Catálogo fluxo novo");
                Equal(nextFlow, AutomationCatalog.OriginFlow(renamed), "renomear fluxo deixou origem órfã");
                Assert(!AutomationCatalog.IsVisibleInMacros(renamed), "renomear fluxo tornou o filho um macro simples");
                var copy = MacroLibrary.Duplicate(renamed);
                Assert(AutomationCatalog.IsVisibleInMacros(copy), "duplicar herdou ocultação sem consentimento");
                Assert(MacroLibrary.Trash(copy), "não descartou a cópia do ensaio");
            });
        }

        // Moving a macro to Lixeira no longer frees a name still reserved
        // by a flow. Free it explicitly, leaving the stale metadata in place.
        private static void ReleaseCatalogChild(string path, string child)
        {
            var flow = Flow.Load(path);
            Assert(flow.Retarget(Path.GetFileName(child), null), "a fixture não usava o filho");
            FlowLibrary.SaveOver(flow, path);
        }

        private static void TestCatalogVacatedRename()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                Assert(AutomationCatalog.MarkCreatedForFlow(child, path), "não classificou o macro que deixará o basename");
                Assert(MacroLibrary.Trash(child), "não liberou o basename do macro classificado");
                ReleaseCatalogChild(path, child);
                string trash = Path.Combine(MacroLibrary.TrashDir, Path.GetFileName(child));
                string preserved = Convert.ToBase64String(File.ReadAllBytes(trash));
                Assert(AutomationCatalog.OriginFlow(main) == "", "a fixture principal não é um macro legado sem origem");
                string renamed = MacroLibrary.Rename(main, Path.GetFileNameWithoutExtension(child));
                Equal(child, renamed, "o rename não reutilizou o basename livre classificado");
                Assert(Flow.Load(path).Uses(Path.GetFileName(renamed)), "a fixture não exercitou a antiga origem que ainda usa o basename");
                Equal("", AutomationCatalog.OriginFlow(renamed), "renomear legado adotou a origem do antigo dono do basename");
                Assert(AutomationCatalog.IsVisibleInMacros(renamed), "renomear legado ocultou a gravação na categoria Macros");
                Equal(preserved, Convert.ToBase64String(File.ReadAllBytes(trash)), "renomear alterou a gravação antiga na Lixeira");
            });
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                Assert(AutomationCatalog.MarkCreatedForFlow(child, path), "não classificou o macro do fluxo antigo");
                Assert(FlowLibrary.Trash(path), "não liberou o basename do fluxo antigo");
                string trash = Path.Combine(FlowLibrary.TrashDir, Path.GetFileName(path));
                string preserved = Convert.ToBase64String(File.ReadAllBytes(trash));
                string replacement = FlowLibrary.Save(new Flow { Main = Path.GetFileName(child) }, "Catálogo substituto");
                Assert(AutomationCatalog.IsVisibleInMacros(child), "a origem órfã já estava escondendo o macro");
                string renamed = FlowLibrary.Rename(replacement, Path.GetFileNameWithoutExtension(path));
                Equal(path, renamed, "o rename não reutilizou o basename livre do fluxo");
                Assert(Flow.Load(renamed).Uses(Path.GetFileName(child)), "a fixture não reutiliza o macro da origem antiga");
                Equal("", AutomationCatalog.OriginFlow(child), "renomear fluxo adotou classificações do antigo dono do basename");
                Assert(AutomationCatalog.IsVisibleInMacros(child), "renomear fluxo ocultou um macro reutilizado sem consentimento");
                Equal(preserved, Convert.ToBase64String(File.ReadAllBytes(trash)), "renomear alterou o fluxo antigo na Lixeira");
            });
        }

        private static void TestCatalogVacatedRenameFailure()
        {
            foreach (bool renameFlow in new[] { false, true })
                WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
                {
                    Assert(AutomationCatalog.MarkCreatedForFlow(child, path), "não classificou a origem do basename desocupado");
                    string source, destination;
                    if (renameFlow)
                    {
                        Assert(FlowLibrary.Trash(path), "não liberou basename do fluxo");
                        source = FlowLibrary.Save(new Flow { Main = Path.GetFileName(child) }, "Catálogo substituto");
                        destination = path;
                    }
                    else
                    {
                        Assert(MacroLibrary.Trash(child), "não liberou basename do macro");
                        ReleaseCatalogChild(path, child);
                        source = main; destination = child;
                    }
                    string sourceBytes = Convert.ToBase64String(File.ReadAllBytes(source));
                    string catalogBytes = Convert.ToBase64String(File.ReadAllBytes(AutomationCatalog.FilePath));
                    string flowBytes = renameFlow ? null : Convert.ToBase64String(File.ReadAllBytes(path));
                    int writes = 0;
                    AutomationCatalog.BeforeWriteForTests = delegate
                    {
                        writes++;
                        Assert(!File.Exists(destination), "a fronteira do catálogo foi chamada só depois de criar destino");
                        throw new IOException("catálogo bloqueado antes de ocupar basename");
                    };
                    bool refused = false;
                    try
                    {
                        if (renameFlow) FlowLibrary.Rename(source, Path.GetFileNameWithoutExtension(destination));
                        else MacroLibrary.Rename(source, Path.GetFileNameWithoutExtension(destination));
                    }
                    catch (IOException) { refused = true; }
                    finally { AutomationCatalog.BeforeWriteForTests = null; }
                    Assert(refused && writes == 1, "o rename ignorou a falha real ao limpar classificação antiga");
                    Assert(!File.Exists(destination), "falha de catálogo ainda criou arquivo no basename desocupado");
                    Equal(sourceBytes, Convert.ToBase64String(File.ReadAllBytes(source)), "falha de catálogo alterou ou removeu o arquivo de origem");
                    Equal(catalogBytes, Convert.ToBase64String(File.ReadAllBytes(AutomationCatalog.FilePath)), "falha de catálogo alterou classificação anterior");
                    if (!renameFlow) Equal(flowBytes, Convert.ToBase64String(File.ReadAllBytes(path)), "falha de catálogo retargetou fluxos antes de validar o novo nome");
                });
        }

        private static string PrepareVacatedMacroTrash()
        {
            // This helper is called only inside the saved fixture below. Its
            // flow still uses the basename, so stale metadata would hide the
            // unrelated recording rather than simply staying orphaned.
            string child = MacroLibrary.PathFor("cat-filho");
            string path = FlowLibrary.PathFor("Catálogo fluxo");
            Assert(AutomationCatalog.MarkCreatedForFlow(child, path), "não classificou o ocupante antigo da Lixeira");
            Assert(MacroLibrary.Trash(child), "não levou o ocupante antigo à Lixeira");
            string trash = Path.Combine(MacroLibrary.TrashDir, Path.GetFileName(child));
            Assert(MacroLibrary.DeleteForever(trash), "não liberou o basename da Lixeira com Apagar de vez");
            Assert(!File.Exists(trash), "Apagar de vez não liberou a fixture");
            var original = Flow.Load(path);
            ReleaseCatalogChild(path, child);
            string legacy = MacroLibrary.Save(StepsMacro("nova gravação sem origem", "desktop"), "cat-filho");
            FlowLibrary.SaveOver(original, path);
            Equal(child, legacy, "a nova gravação não reutilizou o basename livre");
            Equal("", AutomationCatalog.OriginFlow(legacy), "a nova gravação já adotou origem antiga antes de ir à Lixeira");
            return legacy;
        }

        private static void TestCatalogVacatedTrash()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                string legacy = PrepareVacatedMacroTrash();
                // Restore parses and saves. Deliberately use a different key
                // order so this boundary cannot pass accidentally because
                // reflection returned the same ordering twice.
                string originalJson = File.ReadAllText(legacy);
                var restoreSerializer = Flow.NewSerializer();
                string reorderedJson = ReorderedJson3521(restoreSerializer, originalJson);
                Equal(JsonCanon.OfText(restoreSerializer, originalJson), JsonCanon.OfText(restoreSerializer, reorderedJson), "a fixture mudou valores ao reordenar as chaves");
                Assert(originalJson != reorderedJson, "a fixture não mudou a ordem das chaves");
                File.WriteAllText(legacy, reorderedJson, new System.Text.UTF8Encoding(false));
                string bytes = Convert.ToBase64String(File.ReadAllBytes(legacy));
                string flowBytes = Convert.ToBase64String(File.ReadAllBytes(path));
                Assert(MacroLibrary.Trash(legacy), "não levou a nova gravação à Lixeira reutilizada");
                string trash = Path.Combine(MacroLibrary.TrashDir, Path.GetFileName(legacy));
                Equal(bytes, Convert.ToBase64String(File.ReadAllBytes(trash)), "ir à Lixeira alterou a nova gravação");
                Equal(legacy, MacroLibrary.Restore(trash), "a nova gravação não voltou ao nome livre");
                Assert(Flow.Load(path).Uses(Path.GetFileName(legacy)), "o teste não exercitou a origem antiga ainda ativa");
                Equal("", AutomationCatalog.OriginFlow(legacy), "restaurar legado adotou a origem do antigo dono da Lixeira");
                Assert(AutomationCatalog.IsVisibleInMacros(legacy), "restaurar legado ocultou a gravação por classificação stale da Lixeira");
                Equal(JsonCanon.OfText(restoreSerializer, originalJson), JsonCanon.OfText(restoreSerializer, File.ReadAllText(legacy)), "restaurar alterou os dados da nova gravação");
                Equal(flowBytes, Convert.ToBase64String(File.ReadAllBytes(path)), "Lixeira/restaurar alteraram o fluxo");
            });
        }

        private static void TestCatalogVacatedTrashFailure()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                string legacy = PrepareVacatedMacroTrash();
                string trash = Path.Combine(MacroLibrary.TrashDir, Path.GetFileName(legacy));
                string bytes = Convert.ToBase64String(File.ReadAllBytes(legacy));
                DateTime write = File.GetLastWriteTimeUtc(legacy);
                string catalog = Convert.ToBase64String(File.ReadAllBytes(AutomationCatalog.FilePath));
                string flowBytes = Convert.ToBase64String(File.ReadAllBytes(path));
                int writes = 0;
                AutomationCatalog.BeforeWriteForTests = delegate
                {
                    writes++;
                    Assert(File.Exists(legacy) && !File.Exists(trash), "a limpeza foi tentada apenas depois de mover a gravação");
                    throw new IOException("catálogo bloqueado antes de ocupar a Lixeira");
                };
                bool moved;
                try { moved = MacroLibrary.Trash(legacy); }
                finally { AutomationCatalog.BeforeWriteForTests = null; }
                Assert(!moved && writes == 1, "a Lixeira ignorou falha real ao limpar origem antiga");
                StringContains(MacroLibrary.LastError, "bloqueado", "a Lixeira não explicou a falha do catálogo");
                Assert(File.Exists(legacy) && !File.Exists(trash), "falha ao limpar origem moveu/perdeu gravação");
                Equal(bytes, Convert.ToBase64String(File.ReadAllBytes(legacy)), "falha ao limpar origem alterou gravação");
                Equal(write, File.GetLastWriteTimeUtc(legacy), "falha ao limpar origem regravou macro");
                Equal(catalog, Convert.ToBase64String(File.ReadAllBytes(AutomationCatalog.FilePath)), "falha ao limpar origem alterou catálogo");
                Equal(flowBytes, Convert.ToBase64String(File.ReadAllBytes(path)), "falha ao limpar origem alterou fluxo");
            });
        }

        private static void TestCatalogRenameFailure()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                Assert(AutomationCatalog.MarkCreatedForFlow(child, path), "origem não foi salva");
                string before = File.ReadAllText(AutomationCatalog.FilePath);
                AutomationCatalog.BeforeWriteForTests = delegate { throw new IOException("catálogo bloqueado no limite da gravação"); };
                bool refused = false;
                try { MacroLibrary.Rename(child, "cat-renomeado"); }
                catch (IOException ex) { refused = true; Assert(ex.Message.Contains("dois macros"), "a falha não explicou o estado preservado"); }
                finally { AutomationCatalog.BeforeWriteForTests = null; }
                Assert(refused, "o renomear afirmou sucesso com o catálogo bloqueado");
                string next = MacroLibrary.PathFor("cat-renomeado");
                Assert(File.Exists(child) && File.Exists(next), "falha removeu um dos arquivos que mantêm as referências resolvidas");
                Equal(before, File.ReadAllText(AutomationCatalog.FilePath), "falha parcial reescreveu o catálogo");
                Equal(Path.GetFileName(next), Flow.Load(path).Reactions[0].Macro, "o macro novo deveria continuar resolvendo a referência já atualizada");
                Assert(AutomationCatalog.IsVisibleInMacros(next), "o novo nome sem metadata ficou invisível");
            });
        }

        private static void TestCatalogTrashRestore()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                Assert(AutomationCatalog.MarkCreatedForFlow(child, path), "origem não foi salva");
                Assert(MacroLibrary.Trash(child), "não levou o filho para a Lixeira");
                string trash = Path.Combine(MacroLibrary.TrashDir, Path.GetFileName(child));
                Assert(File.Exists(trash) && !File.Exists(child), "movimentação da Lixeira não aconteceu");
                string restored = MacroLibrary.Restore(trash);
                Equal(child, restored, "o arquivo livre não voltou ao nome referenciado");
                Assert(!AutomationCatalog.IsVisibleInMacros(restored), "restaurar perdeu a organização no fluxo");
                Assert(FlowLibrary.Trash(path), "não removeu o fluxo");
                Assert(File.Exists(main) && File.Exists(restored), "remover fluxo apagou suas dependências");
                Assert(AutomationCatalog.IsVisibleInMacros(restored), "macro de fluxo na Lixeira ficou oculto");
                string flowTrash = Path.Combine(FlowLibrary.TrashDir, Path.GetFileName(path));
                Equal(path, FlowLibrary.Restore(flowTrash), "não restaurou o fluxo no nome disponível");
                Assert(!AutomationCatalog.IsVisibleInMacros(restored), "origem não se recuperou quando o fluxo voltou");
                Assert(!FlowLibrary.DeleteForever(main), "a Lixeira dos fluxos aceitou apagar um macro ativo");
                Assert(File.Exists(main), "arquivo ativo foi apagado por API de Lixeira");
            });
        }

        private static void TestCatalogUntrusted()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                File.WriteAllText(AutomationCatalog.FilePath, "{\"Version\":99,\"Items\":{}}");
                string before = File.ReadAllText(AutomationCatalog.FilePath);
                Assert(AutomationCatalog.IsVisibleInMacros(main), "catálogo desconhecido ocultou legado");
                Assert(!AutomationCatalog.MarkCreatedForFlow(child, path), "a alteração aceitou catálogo desconhecido");
                Equal(before, File.ReadAllText(AutomationCatalog.FilePath), "sobrescreveu um catálogo de outra versão");
                string fresh = MacroLibrary.Save(StepsMacro("cat-novo", "desktop"), "cat-novo");
                Assert(File.Exists(fresh) && AutomationCatalog.IsVisibleInMacros(fresh), "metadata defeituosa bloqueou salvar uma gravação nova");
                string renamed = MacroLibrary.Rename(child, "cat-renomeado");
                Assert(File.Exists(renamed), "metadata defeituosa bloqueou um renomear existente");
                string outside = Path.Combine(Path.GetTempPath(), "catalog-victim-" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    File.WriteAllText(outside, "preservar");
                    File.Delete(AutomationCatalog.FilePath);
                    Assert(!AutomationCatalog.MarkCreatedForFlow(outside, path), "classificação aceitou caminho externo");
                    Equal("preservar", File.ReadAllText(outside), "classificação tocou arquivo externo");
                    Assert(!File.Exists(AutomationCatalog.FilePath), "ação rejeitada ainda criou catálogo");
                }
                finally { if (File.Exists(outside)) File.Delete(outside); }
            });
        }

        private static List<LibraryEntry> LibraryShown(LibraryPage page) { return PageField<List<LibraryEntry>>(page, "_shown"); }
        private static void LibrarySelect(LibraryPage page, string path)
        {
            var shown = LibraryShown(page); int index = shown.FindIndex(e => string.Equals(e.Path, path, StringComparison.OrdinalIgnoreCase));
            Assert(index >= 0, "item não apareceu na Biblioteca: " + path);
            PageField<LibraryPage.MacroList>(page, "_list").SelectedIndex = index;
        }

        private static void TestLibraryFlowNavigation()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                Assert(AutomationCatalog.MarkCreatedForFlow(child, path), "origem não foi salva");
                using (var form = new MainForm())
                {
                    form.Opacity = 0; form.Show(); PumpFor(80);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, main);
                    GoTo(form, "biblioteca"); var page = (LibraryPage)PageOf(form, "biblioteca");
                    var filter = PageField<Segmented>(page, "_filter");
                    filter.SelectedIndex = 2;
                    Assert(LibraryShown(page).Exists(e => e.Path == main) && !LibraryShown(page).Exists(e => e.Path == child), "Macros não distinguiu reutilizado de criado no fluxo");
                    filter.SelectedIndex = 1; LibrarySelect(page, path);
                    Assert(LibraryShown(page).TrueForAll(e => e.IsFlow), "Fluxos misturou macros simples");
                    Equal("Abrir em Fluxos", PageField<IconButton>(page, "_use").Caption, "fluxo ofereceu ir para o Controle em vez do editor");
                    string catalog = File.ReadAllText(AutomationCatalog.FilePath);
                    ClickControl(PageField<IconButton>(page, "_use")); PumpFor(30);
                    Equal("fluxos", FormField<string>(form, "_page"), "Abrir em Fluxos não foi ao editor de Fluxos");
                    var flowPage = (FlowsPage)PageOf(form, "fluxos");
                    Equal(path, PageField<string>(flowPage, "_flowPath"), "abriu outro fluxo");
                    Equal(main, SelectedPath(form), "navegar para o fluxo substituiu o macro do Controle");
                    Assert(!(bool)Slot(form, 0).GetType().GetField("Running").GetValue(Slot(form, 0)), "navegar rodou um macro");
                    Equal(catalog, File.ReadAllText(AutomationCatalog.FilePath), "navegar alterou organização");
                    form.Hide();
                }
            });
        }

        private static void TestLibraryCatalogMenu()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0; form.Show(); PumpFor(80); GoTo(form, "biblioteca");
                    var page = (LibraryPage)PageOf(form, "biblioteca"); LibrarySelect(page, child);
                    var menu = LibraryMenu36(page);
                    Assert(menu.Visible, "não abriu o ⋯ do macro"); menu.Close();
                    Assert(!File.Exists(AutomationCatalog.FilePath), "abrir/cancelar o menu gravou metadata");
                    menu = LibraryMenu36(page);
                    Assert(menu.Items["keep"] != null, "o ⋯ não ofereceu guardar no fluxo que usa o macro");
                    menu.Items["keep"].PerformClick(); menu.Close();
                    Assert(!AutomationCatalog.IsVisibleInMacros(child), "o usuário não conseguiu organizar o legado explicitamente");
                    StringContains(page.MessageText, "continua em Tudo", "não disse onde o macro continua aparecendo");
                    LibrarySelect(page, child);
                    menu = LibraryMenu36(page);
                    Assert(menu.Items["show"] != null && menu.Items["keep"] == null, "macro organizado não ofereceu a reversão para Macros");
                    menu.Items["show"].PerformClick(); menu.Close();
                    Assert(AutomationCatalog.IsVisibleInMacros(child), "o usuário não conseguiu reverter a organização");
                    // Used by two: it asks in which one.
                    string other = FlowLibrary.Save(new Flow { Main = Path.GetFileName(child) }, "Catálogo outro");
                    CallHidden(page, "Reload", child); PumpFor(10);
                    menu = LibraryMenu36(page);
                    menu.Items["keep"].PerformClick(); menu.Close(); PumpFor(40);
                    Assert(AutomationCatalog.IsVisibleInMacros(child), "com dois fluxos, guardou sem perguntar em qual");
                    Assert(page.MenuShown.Items["flow:" + Path.GetFileName(path)] != null && page.MenuShown.Items["flow:" + Path.GetFileName(other)] != null, "não ofereceu os dois fluxos");
                    page.MenuShown.Items["flow:" + Path.GetFileName(other)].PerformClick(); page.MenuShown.Close();
                    Equal(other, AutomationCatalog.OriginFlow(child), "guardou noutro fluxo");
                    form.Hide();
                }
            });
        }

        private static void TestLibraryFlowLayout()
        {
            foreach (var scale in new[] { 1f, 1.25f, 1.5f })
                AtDpi(96 * scale, delegate
                {
                    Draw.TextScale = scale;
                    try
                    {
                        WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
                        {
                            using (var form = new MainForm())
                            {
                                form.Opacity = 0; form.Show(); PumpFor(80); GoTo(form, "biblioteca");
                                // MainForm.OnHandleCreated restores the native
                                // text scale. Set the simulated text DPI only
                                // after the real host is shown, then relayout.
                                Draw.TextScale = scale;
                                var page = (LibraryPage)PageOf(form, "biblioteca");
                                PageField<Segmented>(page, "_filter").SelectedIndex = 1; LibrarySelect(page, path); page.Relayout();
                                // 3.6: the list on its card, the item chosen in the panel.
                                var list = PageField<LibraryPage.MacroList>(page, "_list");
                                var side = PageField<Card>(page, "_side");
                                var open = PageField<IconButton>(page, "_use");
                                Assert(OwnVisibleState(side) && side.Right <= page.ClientSize.Width && open.Bottom <= side.Height, "o painel saiu da página a " + scale * 100 + "%");
                                Assert(list.Width >= page.LogicalToDeviceUnits(260), "a lista ficou estreita demais");
                                Assert(open.Width >= open.MinimumWidthForCaption, "Abrir em Fluxos perdeu a legenda");
                                CheckLayout(page, "Biblioteca a " + scale * 100 + "%");
                                var output = Environment.GetEnvironmentVariable("MT_FOTOS3511");
                                if (!string.IsNullOrEmpty(output))
                                {
                                    Directory.CreateDirectory(output);
                                    using (var bmp = new Bitmap(page.Width, page.Height))
                                    { page.DrawToBitmap(bmp, page.ClientRectangle); bmp.Save(Path.Combine(output, "biblioteca-fluxos-" + (int)(scale * 100) + ".png")); }
                                }
                                form.Hide();
                            }
                        });
                    }
                    finally { Draw.TextScale = 1f; }
                });
        }
    }
}
