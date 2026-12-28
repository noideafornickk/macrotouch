using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.6: the Biblioteca in groups, with a panel for the item chosen, and the
    // Lixeira in the list's place. Each test at its boundary.
    internal static partial class RegressionTests
    {
        private static void RegisterLibrary36Tests()
        {
            Run("3.6 Biblioteca: fluxos, macros e autocliques em grupos; o título do grupo não se escolhe; mouse e teclado", TestLibraryGroups36);
            Run("3.6 Biblioteca: o painel de cada tipo, e um item leva ao outro mesmo com o filtro", TestLibraryPanel36);
            Run("3.6 Biblioteca: as telas de um fluxo, todas elas, e o fluxo aberto numa delas", TestLibraryScreens36);
            Run("3.6 Biblioteca: tudo cabe sem rolar a página, nas duas janelas", TestLibraryFits36);
            Run("3.6 Biblioteca: o ⋯ de cada item, o Novo e o que pedem à janela", TestLibraryMenus36);
            Run("3.6 Biblioteca: pasta que não abre, tentar de novo e a primeira vez", TestLibraryStates36);
            Run("3.6 Biblioteca: Lixeira parcial conserva os arquivos visíveis e a opção de tentar de novo", TestLibraryPartialTrash36);
            Run("3.6 Biblioteca: fluxo que sumiu não abre nem prepara outro em seu lugar", TestLibraryMissingFlow36);
            Run("3.6 Biblioteca: renomear no lugar do nome (Enter, Esc, sair do campo, recusa)", TestLibraryRename36);
            Run("3.6 Biblioteca: editar passos do arquivo, para todos ou em cópia, sem mexer no Controle", TestLibrarySteps36);
            Run("3.6 Biblioteca: prévia, fluxo novo e o intervalo do autoclique abrem no lugar certo", TestLibraryWays36);
            Run("3.6 Biblioteca: as fotos da lista vêm depois da página e somem com o fluxo", TestLibraryTiles36);
        }

        private static void WithLibrary36(Action<MainForm, LibraryPage, LibraryPage.MacroList> test)
        {
            using (var form = new MainForm())
            {
                form.Opacity = 0; form.Show(); PumpFor(100);
                GoTo(form, "biblioteca"); PumpFor(40);
                var page = (LibraryPage)PageOf(form, "biblioteca");
                test(form, page, PageField<LibraryPage.MacroList>(page, "_list"));
                form.Hide();
            }
        }

        // The Lixeira in the page, and out of it.
        private static void LibraryTrash36(object page, bool on) { CallHidden(page, "ShowTrash", on); PumpFor(20); }

        // Where an item's row is drawn (it has to be in view).
        private static Rectangle LibraryRow36(LibraryPage.MacroList list, int entry)
        {
            int v = (int)CallHidden(list, "RowOf", entry);
            int height = (int)typeof(LibraryPage.MacroList).GetProperty("RowHeight", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(list, null);
            return new Rectangle(0, (int)CallHidden(list, "TopOf", v), list.Width, height);
        }

        private static LibraryEntry LibraryNow36(LibraryPage page)
        {
            return (LibraryEntry)typeof(LibraryPage).GetProperty("Current", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(page, null);
        }

        // The "⋯" of the item chosen, open.
        private static ContextMenuStrip LibraryMenu36(LibraryPage page)
        {
            ClickControl(PageField<IconButton>(page, "_sideMore")); PumpFor(20);
            return page.MenuShown;
        }

        private static string MenuNames36(ContextMenuStrip menu)
        {
            var names = new List<string>();
            foreach (ToolStripItem it in menu.Items) if (!(it is ToolStripSeparator)) names.Add(it.Name);
            return string.Join(",", names.ToArray());
        }

        private static List<FieldButton> LibraryUses36(LibraryPage page)
        {
            return PageField<List<FieldButton>>(page, "_uses").FindAll(b => OwnVisibleState(b));
        }

        private static string SaveAutoClick36(string stem)
        {
            var auto = Macro.NewAutoClick();
            auto.Name = stem;
            return SaveMacro(auto, stem);
        }

        private static void TestLibraryGroups36()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                string auto = SaveAutoClick36("cat-novo");
                WithLibrary36(delegate(MainForm form, LibraryPage page, LibraryPage.MacroList list)
                {
                    var shown = LibraryShown(page);
                    int f = shown.FindIndex(e => e.Path == path), m = shown.FindIndex(e => e.Path == main), c = shown.FindIndex(e => e.Path == child), a = shown.FindIndex(e => e.Path == auto);
                    Assert(f >= 0 && f < m && f < c && m < a && c < a, "os grupos não ficaram na ordem fluxos, macros e autocliques (" + f + "," + m + "," + c + "," + a + ")");
                    int lastFlow = shown.FindLastIndex(e => e.IsFlow), firstMacro = shown.FindIndex(e => !e.IsFlow && !e.IsAutoClick);
                    Equal(lastFlow + 1, firstMacro, "os fluxos e os macros se misturaram");
                    // The first of the list comes with its heading, which nothing chooses.
                    list.SelectedIndex = 0;
                    var first = LibraryRow36(list, 0);
                    Assert(first.Top > list.LogicalToDeviceUnits(16), "o primeiro item não tem o título do grupo em cima (" + first.Top + ")");
                    list.SelectedIndex = firstMacro;
                    list.SelectedIndex = 0;
                    list.SelectedIndex = -1;
                    ClickRow3516(list, new Rectangle(0, 0, list.Width, first.Top - 2), 1);
                    Equal(-1, list.SelectedIndex, "clicar no título do grupo escolheu um item");
                    ClickRow3516(list, first, 1);
                    Equal(0, list.SelectedIndex, "clicar na primeira linha não a escolheu");
                    // The keyboard goes from a group to the next, over the headings.
                    list.Focus();
                    for (int i = 0; i < firstMacro; i++) Key3516(list, Keys.Down);
                    Equal(firstMacro, list.SelectedIndex, "↓ não passou do último fluxo para o primeiro macro");
                    Key3516(list, Keys.End); Equal(shown.Count - 1, list.SelectedIndex, "End não foi ao último");
                    Key3516(list, Keys.Home); Equal(0, list.SelectedIndex, "Home não foi ao primeiro");
                    // The filters: Tudo, Fluxos, Macros, Autocliques.
                    var filter = PageField<Segmented>(page, "_filter");
                    filter.SelectedIndex = 1; Assert(LibraryShown(page).Count > 0 && LibraryShown(page).TrueForAll(e => e.IsFlow), "Fluxos mostrou outra coisa");
                    filter.SelectedIndex = 2; Assert(LibraryShown(page).Count > 0 && LibraryShown(page).TrueForAll(e => !e.IsFlow && !e.IsAutoClick), "Macros mostrou outra coisa");
                    filter.SelectedIndex = 3; Assert(LibraryShown(page).Count > 0 && LibraryShown(page).TrueForAll(e => e.IsAutoClick), "Autocliques mostrou outra coisa");
                    // A double click is the panel's main button.
                    filter.SelectedIndex = 0; LibrarySelect(page, main); PumpFor(10);
                    var row = LibraryRow36(list, list.SelectedIndex);
                    ClickRow3516(list, row, 1); ClickRow3516(list, row, 2); PumpFor(30);
                    Equal("controle", FormField<string>(form, "_page"), "o clique duplo no macro não foi ao Controle");
                    Equal(main, SelectedPath(form), "o clique duplo não pôs o macro no Controle");
                });
            });
        }

        private static void TestLibraryPanel36()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                // Exercise display names different from the file names.
                var initial = Macro.Load(main); initial.Name = "Catálogo inicial"; MacroLibrary.SaveOver(initial, main);
                var follower = Macro.Load(child); follower.Name = "Catálogo filho"; MacroLibrary.SaveOver(follower, child);
                string auto = SaveAutoClick36("cat-novo");
                string bad = MacroLibrary.PathFor("cat-renomeado");
                File.WriteAllText(bad, "isto não é um macro");
                WithLibrary36(delegate(MainForm form, LibraryPage page, LibraryPage.MacroList list)
                {
                    var use = PageField<IconButton>(page, "_use");
                    var second = PageField<IconButton>(page, "_second");
                    var cap = PageField<TextLabel>(page, "_usesCap");
                    LibrarySelect(page, path); PumpFor(10);
                    Equal("Abrir em Fluxos|Prévia do fluxo", use.Caption + "|" + second.Caption, "os botões de um fluxo");
                    Equal("Macros que ele usa", cap.Text, "o que vem embaixo num fluxo");
                    var uses = LibraryUses36(page);
                    Equal("Catálogo inicial|Catálogo filho", string.Join("|", uses.ConvertAll(b => b.Caption).ToArray()), "os macros do fluxo, o da etapa 1 primeiro");
                    // From the flow to its macro, and back, whatever the filter shows.
                    PageField<Segmented>(page, "_filter").SelectedIndex = 1; LibrarySelect(page, path); PumpFor(10);
                    ClickControl(LibraryUses36(page)[1]); PumpFor(10);
                    Equal(child, LibraryNow36(page).Path, "clicar no macro do fluxo não foi a ele");
                    Equal(0, PageField<Segmented>(page, "_filter").SelectedIndex, "o macro escolhido ficou fora do filtro");
                    Equal("Usar no Controle|Editar passos", use.Caption + "|" + second.Caption, "os botões de um macro");
                    Equal("Onde é usado", cap.Text, "o que vem embaixo num macro");
                    StringContains(PageField<TextLabel>(page, "_phrase").Text, "muda também no fluxo", "não disse que mudar os passos muda no fluxo");
                    ClickControl(LibraryUses36(page)[0]); PumpFor(10);
                    Equal(path, LibraryNow36(page).Path, "clicar em Onde é usado não voltou ao fluxo");
                    LibrarySelect(page, auto); PumpFor(10);
                    Equal("Usar no Controle|Mudar o intervalo", use.Caption + "|" + second.Caption, "os botões de um autoclique");
                    Equal(0, LibraryUses36(page).Count, "o autoclique mostrou usos");
                    // What cannot be read is said, and nothing plays it.
                    LibrarySelect(page, bad); PumpFor(10);
                    Equal("Abrir a pasta|Mandar para a Lixeira", use.Caption + "|" + second.Caption, "os botões de um arquivo estragado");
                    StringContains(PageField<NoteBox>(page, "_note").Text, "Nada foi apagado", "o arquivo estragado não tranquilizou");
                    ClickRow3516(list, LibraryRow36(list, list.SelectedIndex), 2); PumpFor(20);
                    Equal("biblioteca", FormField<string>(form, "_page"), "o clique duplo num arquivo estragado saiu da página");
                });
            });
        }

        private static void TestLibraryScreens36()
        {
            ResetFormState(); FreshFlows();
            string main = SaveMacro(StepsMacro("Telas principal", "desktop"), "telas-principal");
            try
            {
                var flow = new Flow { Main = Path.GetFileName(main) };
                for (int i = 1; i <= 6; i++) flow.Reactions.Add(Reaction35("Tela " + i, "continue"));
                var twin = Reaction35("Tela 1", "continue");       // the same picture under the same name
                flow.Reactions.Add(twin);
                var off = Reaction35("Desligada", "switch"); off.Off = true;
                off.Next = new FlowNode { Kind = "watch" };
                off.Next.Reactions.Add(Reaction35("Filha de desligada", "back"));
                flow.Reactions.Add(off);
                var skipped = Reaction35("Fora de todas as etapas", "continue");
                skipped.Everywhere = true;
                flow.Reactions.Add(skipped);
                flow.MainSkipGlobals.Add(skipped.Id);
                var pending = Reaction35("Sem destino", "switch");
                pending.Next = new FlowNode();
                pending.Next.Reactions.Add(Reaction35("Filha de incompleta", "stop"));
                flow.Reactions.Add(pending);
                string path = FlowLibrary.Save(flow, "Telas fluxo");
                var saved = Flow.Load(path);
                WithLibrary36(delegate(MainForm form, LibraryPage page, LibraryPage.MacroList list)
                {
                    string slot = SelectedPath(form);
                    LibrarySelect(page, path); PumpFor(10);
                    var names = page.ScreensShown.All.ConvertAll(s => s.Name);
                    Equal("Tela 1|Tela 2|Tela 3|Tela 4|Tela 5|Tela 6", string.Join("|", names.ToArray()), "as telas do fluxo (sem repetir, desligadas, incompletas ou fora de alcance)");
                    StringContains(page.ScreensShown.All[0].Line, "Etapa 1 · ", "a tela não disse onde fica");
                    var peek = PageField<ScreensPeek>(page, "_peek");
                    Assert(OwnVisibleState(peek) && peek.Height > 0, "as telas não apareceram no painel");
                    ClickControl(peek); PumpFor(20);
                    var rows = PageField<List<ScreenRow>>(page, "_screenRows").FindAll(r => OwnVisibleState(r));
                    Equal(6, rows.Count, "a lista não mostrou todas as telas");
                    Equal("Telas de Telas fluxo", PageField<TextLabel>(page, "_name").Text, "o título da lista de telas");
                    Assert(!OwnVisibleState(PageField<Control>(page, "_use")) && !OwnVisibleState(PageField<Control>(page, "_sideMore")), "com as telas abertas, as ações do fluxo ficaram à vista");
                    CheckLayout(page, "Biblioteca com as telas abertas");
                    ClickControl(PageField<IconButton>(page, "_sideBack")); PumpFor(20);
                    Assert(OwnVisibleState(peek) && OwnVisibleState(PageField<Control>(page, "_use")), "voltar das telas não voltou ao fluxo");
                    ClickControl(peek); PumpFor(10);
                    ClickControl(rows[4]); PumpFor(40);
                    Equal("fluxos", FormField<string>(form, "_page"), "clicar na tela não foi à página Fluxos");
                    var flows = (FlowsPage)PageOf(form, "fluxos");
                    Equal(saved.Reactions[4].Id, PageField<string>(flows, "_selectReaction"), "abriu o fluxo noutra tela");
                    Equal(slot, SelectedPath(form), "abrir a tela mexeu no Controle");
                    Assert(!(bool)Slot(form, 0).GetType().GetField("Running").GetValue(Slot(form, 0)), "abrir a tela rodou um macro");
                });
            }
            finally { FreshFlows(); DeleteMacros("telas-principal"); ResetFormState(); }
        }

        private static void TestLibraryFits36()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                string auto = SaveAutoClick36("cat-novo");
                string bad = MacroLibrary.PathFor("cat-renomeado");
                File.WriteAllText(bad, "isto não é um macro");
                Assert(AutomationCatalog.MarkCreatedForFlow(child, path), "a sonda: o macro não ficou guardado no fluxo");
                foreach (bool wide in new[] { false, true })
                    WithLibrary36(delegate(MainForm form, LibraryPage page, LibraryPage.MacroList list)
                    {
                        string window = wide ? " (janela grande)" : " (janela pequena)";
                        ((IPageHost)form).SetFlowsWide(wide); PumpFor(60);
                        foreach (var item in new[] { path, main, child, auto, bad })
                        {
                            LibrarySelect(page, item); PumpFor(20);
                            Equal(0, page.MaxOffset, "a página rola com " + Path.GetFileName(item) + window);
                            CheckLayout(page, "Biblioteca com " + Path.GetFileName(item) + window);
                        }
                        // The filter that hides something says how many.
                        PageField<Segmented>(page, "_filter").SelectedIndex = 2; PumpFor(20);
                        var kept = PageField<IconButton>(page, "_kept");
                        Assert(OwnVisibleState(kept) && kept.Caption.StartsWith("Mais ", StringComparison.Ordinal), "o filtro Macros não disse que há macros guardados nos fluxos" + window);
                        CheckLayout(page, "filtro Macros" + window);
                        ClickControl(kept); PumpFor(20);
                        Equal(0, PageField<Segmented>(page, "_filter").SelectedIndex, "Ver em Tudo não voltou para Tudo" + window);
                        LibraryTrash36(page, true);
                        Equal(0, page.MaxOffset, "na Lixeira, a página rola" + window);
                        CheckLayout(page, "Lixeira" + window);
                        LibraryTrash36(page, false);
                    });
                var s = Settings.Load(); s.FlowsWide = false; s.Save();
            });
        }

        private static void TestLibraryMenus36()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                string auto = SaveAutoClick36("cat-novo");
                string bad = MacroLibrary.PathFor("cat-renomeado");
                File.WriteAllText(bad, "isto não é um macro");
                WithLibrary36(delegate(MainForm form, LibraryPage page, LibraryPage.MacroList list)
                {
                    LibrarySelect(page, path); PumpFor(10);
                    var menu = LibraryMenu36(page);
                    Equal("rename,export,trash", MenuNames36(menu), "o ⋯ de um fluxo");
                    Equal(Icons.Export, ((AppMenu.Look)menu.Items["export"].Tag).Icon, "o ícone de Exportar");
                    menu.Close();
                    LibrarySelect(page, child); PumpFor(10);
                    menu = LibraryMenu36(page);
                    Equal("rename,copy,export,keep,trash", MenuNames36(menu), "o ⋯ de um macro que um fluxo usa");
                    menu.Close();
                    LibrarySelect(page, auto); PumpFor(10);
                    menu = LibraryMenu36(page);
                    Equal("rename,copy,export,trash", MenuNames36(menu), "o ⋯ de um autoclique");
                    menu.Close();
                    // What cannot be read cannot take another name either: only the panel's two buttons.
                    LibrarySelect(page, bad); PumpFor(10);
                    Assert(!OwnVisibleState(PageField<Control>(page, "_sideMore")), "um arquivo estragado ficou com o ⋯");
                    CallHidden(page, "OpenItemMenu", list, new Point(40, 40)); PumpFor(10);
                    Equal("trash", MenuNames36(page.MenuShown), "o botão direito num arquivo estragado");
                    page.MenuShown.Close();
                    CallHidden(page, "BeginRename"); PumpFor(10);
                    Assert(!OwnVisibleState(PageField<TextField>(page, "_txtName")), "F2 abriu o nome de um arquivo estragado");
                    LibraryTrash36(page, true);
                    Assert(!OwnVisibleState(PageField<Control>(page, "_sideMore")), "na Lixeira, o ⋯ do item apareceu");
                });
                // What each one asks of the window.
                var host = new FakePageHost();
                using (var page = new LibraryPage(host) { Bounds = new Rectangle(0, 0, 900, 600) })
                {
                    host.W.Controls.Add(page);
                    page.EnterPage();
                    ClickControl(PageField<IconButton>(page, "_new"));
                    Equal("macro,auto,flow", MenuNames36(page.MenuShown), "o Novo");
                    foreach (var what in new[] { "macro", "auto", "flow" })
                    {
                        page.MenuShown.Items[what].PerformClick();
                        Equal("new " + what, host.LibraryAsked, "o Novo pediu outra coisa");
                    }
                    page.MenuShown.Close();
                    var second = PageField<IconButton>(page, "_second");
                    LibrarySelect(page, path); ClickControl(second);
                    Equal("preview " + Path.GetFileName(path), host.LibraryAsked, "Prévia do fluxo");
                    LibrarySelect(page, main); ClickControl(second);
                    Equal("steps " + Path.GetFileName(main), host.LibraryAsked, "Editar passos");
                    LibrarySelect(page, auto); ClickControl(second);
                    Equal("pace " + Path.GetFileName(auto), host.LibraryAsked, "Mudar o intervalo");
                    host.W.Controls.Remove(page);
                }
                host.W.Dispose();
            });
        }

        private static void TestLibraryStates36()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                WithLibrary36(delegate(MainForm form, LibraryPage page, LibraryPage.MacroList list)
                {
                    LibrarySelect(page, child); PumpFor(10);
                    Assert(page.WholeView == null, "a sonda: a página já começou sem a lista");
                    // The flows' folder in the way of a file: it cannot be read.
                    string aside = FlowLibrary.Dir + "-fora";
                    if (Directory.Exists(aside)) Directory.Delete(aside, true);
                    Directory.Move(FlowLibrary.Dir, aside);
                    File.WriteAllText(FlowLibrary.Dir, "arquivo em vez de diretório");
                    try
                    {
                        CallHidden(page, "Reload", child); PumpFor(20);
                        Assert(page.WholeView != null, "a falha de leitura não tomou a página");
                        StringContains(page.WholeView.HeadWords, "pasta dos fluxos", "não disse o que não conseguiu ler");
                        StringContains(page.WholeView.BodyWords, "não foram apagados", "não disse que os arquivos continuam lá");
                        Assert(LibraryNow36(page) == null, "com a pasta ilegível, sobrou um item para agir");
                        CheckLayout(page, "Biblioteca sem leitura");
                    }
                    finally
                    {
                        File.Delete(FlowLibrary.Dir);
                        Directory.Move(aside, FlowLibrary.Dir);
                    }
                    ClickControl(PageField<IconButton>(page, "_retry")); PumpFor(20);
                    Assert(page.WholeView == null, "Tentar de novo não trouxe a lista");
                    Equal(child, LibraryNow36(page).Path, "Tentar de novo não voltou ao item de antes");
                    StringContains(page.MessageText, "A lista voltou", "não disse que a pasta abriu");
                });
                // Nothing at all yet: the page is the invitation.
                var host = new FakePageHost();
                using (var page = new LibraryPage(host) { Bounds = new Rectangle(0, 0, 780, 560) })
                {
                    host.W.Controls.Add(page);
                    PageField<List<LibraryEntry>>(page, "_all").Clear();
                    CallHidden(page, "Refill", new object[] { null });
                    Assert(page.WholeView != null, "sem nada salvo, a página não convidou");
                    StringContains(page.WholeView.HeadWords, "Tudo que você gravar fica aqui", "o convite da primeira vez");
                    Assert(!OwnVisibleState(PageField<Control>(page, "_side")) && !OwnVisibleState(PageField<Control>(page, "_filter")), "a primeira vez mostrou o painel ou o filtro");
                    CheckLayout(page, "Biblioteca da primeira vez");
                    ClickControl(PageField<IconButton>(page, "_first"));
                    Equal("new macro", host.LibraryAsked, "Gravar o primeiro macro");
                    host.W.Controls.Remove(page);
                }
                host.W.Dispose();
            });
        }

        private static void TestLibraryPartialTrash36()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                Assert(MacroLibrary.Trash(child), "a sonda: o filho não foi para a Lixeira");
                string trash = Path.Combine(MacroLibrary.TrashDir, Path.GetFileName(child));
                string blocked = FlowLibrary.TrashDir;
                File.WriteAllText(blocked, "arquivo no lugar da pasta");
                try
                {
                    WithLibrary36(delegate(MainForm form, LibraryPage page, LibraryPage.MacroList list)
                    {
                        // No active files shown: access to Lixeira must survive an unknown count.
                        PageField<List<LibraryEntry>>(page, "_all").Clear();
                        CallHidden(page, "Refill", new object[] { null });
                        var open = PageField<IconButton>(page, "_firstTrash");
                        Assert(open.Visible, "a contagem desconhecida escondeu o acesso à Lixeira");
                        ClickControl(open);
                        LibrarySelect(page, trash);
                        var retry = PageField<IconButton>(page, "_retryTrash");
                        var empty = PageField<IconButton>(page, "_empty");
                        Assert(retry.Visible && !empty.Visible, "a Lixeira parcial ofereceu esvaziar ou não ofereceu nova leitura");
                        CheckLayout(page, "Lixeira parcial");
                        ClickControl(PageField<IconButton>(page, "_use"));
                        Assert(File.Exists(child) && !File.Exists(trash), "falha na outra pasta bloqueou restaurar o macro");
                        Assert(MacroLibrary.Trash(child), "a sonda: o filho não voltou à Lixeira");
                        LibraryTrash36(page, true);
                        LibrarySelect(page, trash);
                        File.Delete(blocked);
                        ClickControl(retry);
                        Assert(!retry.Visible && empty.Visible, "a leitura completa não retomou as opções da Lixeira");
                        Equal(trash, LibraryNow36(page).Path, "a nova leitura perdeu a seleção");
                    });
                }
                finally { if (File.Exists(blocked)) File.Delete(blocked); }
            });
        }

        private static void TestLibraryMissingFlow36()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                string other = FlowLibrary.Save(new Flow { Main = Path.GetFileName(child) }, "Outro fluxo");
                WithLibrary36(delegate(MainForm form, LibraryPage page, LibraryPage.MacroList list)
                {
                    LibrarySelect(page, path);
                    var host = (IPageHost)form;
                    host.PrepareFlow(null);
                    var flows = (FlowsPage)PageOf(form, "fluxos");
                    Assert(FlowLibrary.Trash(path), "a sonda: o fluxo não saiu da pasta");
                    foreach (string action in new[] { "_second", "_use" })
                    {
                        ClickControl(PageField<IconButton>(page, action));
                        Equal("biblioteca", FormField<string>(form, "_page"), "o pedido de um fluxo ausente levou a outro fluxo");
                        StringContains(page.MessageText, "não está mais disponível", "não informou o sumiço");
                        Assert(!flows.Previewing && string.IsNullOrEmpty(host.Settings.PreparedFlow), "abriu a prévia ou preparou outro fluxo");
                    }
                    // Disappears between OpenOn and the page reading the directory.
                    flows.OpenOn(path, null, false);
                    GoTo(form, "fluxos");
                    Assert(!flows.IsShowing(other) && !flows.Previewing && string.IsNullOrEmpty(host.Settings.PreparedFlow),
                        "a troca de página escolheu o primeiro fluxo no lugar do pedido");
                    Assert(flows.ShortcutBlock.Length > 0, "a troca que falhou liberou o atalho");
                    GoTo(form, "biblioteca");
                    LibrarySelect(page, other);
                    ClickControl(PageField<IconButton>(page, "_use"));
                    Assert(flows.IsShowing(other) && !flows.Previewing && flows.ShortcutBlock.Length == 0, "não abriu o outro quando foi realmente escolhido");
                    Equal(Path.GetFileName(other), host.Settings.PreparedFlow, "a seleção explícita não preparou o outro fluxo");
                    string third = FlowLibrary.Save(new Flow { Main = Path.GetFileName(main) }, "Terceiro fluxo");
                    Assert(FlowLibrary.Trash(other), "a sonda: o segundo fluxo não saiu da pasta");
                    flows.ShowAgain(other, null);
                    Assert(!flows.IsShowing(third) && flows.ShortcutBlock.Length > 0, "a volta da gravação preparou outro fluxo");
                    Equal(Path.GetFileName(other), host.Settings.PreparedFlow, "o retorno escolheu um terceiro arquivo");
                });
            });
        }

        private static void TestLibraryRename36()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                WithLibrary36(delegate(MainForm form, LibraryPage page, LibraryPage.MacroList list)
                {
                    var field = PageField<TextField>(page, "_txtName");
                    LibrarySelect(page, child); PumpFor(10);
                    Assert(!OwnVisibleState(field), "o campo do nome já estava aberto");
                    CallHidden(page, "BeginRename"); PumpFor(10);
                    Assert(OwnVisibleState(field) && !OwnVisibleState(PageField<Control>(page, "_name")), "o campo não tomou o lugar do nome");
                    CheckLayout(page, "Biblioteca renomeando");
                    field.Text = "cat-errado"; Key3516(field, Keys.Escape);
                    Assert(!OwnVisibleState(field) && File.Exists(child), "Esc mudou o nome (ou deixou o campo aberto)");
                    CallHidden(page, "BeginRename"); PumpFor(10);
                    field.Text = "cat-renomeado"; Key3516(field, Keys.Enter);
                    string renamed = MacroLibrary.PathFor("cat-renomeado");
                    Assert(File.Exists(renamed) && !File.Exists(child), "Enter não renomeou");
                    Equal(renamed, LibraryNow36(page).Path, "o item renomeado não ficou escolhido");
                    Equal("cat-renomeado.json", Flow.Load(path).Reactions[0].Macro, "o fluxo não acompanhou o nome novo");
                    // Refused with the original still there: keep the text on the same row.
                    string blocked = MacroLibrary.PathFor("cat-novo");
                    Directory.CreateDirectory(blocked);
                    try
                    {
                        CallHidden(page, "BeginRename"); PumpFor(10);
                        field.Text = "cat-novo"; Key3516(field, Keys.Enter);
                        Assert(OwnVisibleState(field) && field.Text == "cat-novo", "a recusa fechou o campo ou perdeu o que foi digitado");
                        StringContains(page.MessageText, "Não consegui renomear", "a recusa não foi dita");
                        Key3516(field, Keys.Escape);
                    }
                    finally { Directory.Delete(blocked); }
                    CallHidden(page, "BeginRename");
                    field.Text = "cat-inicial"; Key3516(field, Keys.Enter);
                    Assert(File.Exists(main) && LibraryNow36(page).Path != main, "o nome repetido passou por cima do outro macro");
                    // The file disappeared while typing. Enter, then loss of
                    // focus, must not apply that name to the new selection.
                    string gone = LibraryNow36(page).Path;
                    CallHidden(page, "BeginRename"); PumpFor(10);
                    field.Text = "cat-novo";
                    Assert(MacroLibrary.Trash(gone), "a sonda: o arquivo não sumiu");
                    Key3516(field, Keys.Enter); PumpFor(10);
                    Assert(!OwnVisibleState(field) && LibraryNow36(page).Path != gone, "a edição passou ao item seguinte");
                    list.Focus(); PumpFor(10);
                    Assert(File.Exists(main) && File.Exists(path) && !File.Exists(blocked) && !File.Exists(FlowLibrary.PathFor("cat-novo")),
                        "ao perder o foco, o nome antigo passou para outro arquivo");
                    // To another page with the name still open: saved, as anywhere else.
                    LibrarySelect(page, path); PumpFor(10);
                    CallHidden(page, "BeginRename"); PumpFor(10);
                    field.Text = "Catálogo de outro nome";
                    GoTo(form, "fluxos"); PumpFor(20);
                    Equal("fluxos", FormField<string>(form, "_page"), "o nome aberto prendeu a página");
                    Assert(!File.Exists(path) && File.Exists(FlowLibrary.PathFor("Catálogo de outro nome")), "sair da página perdeu o nome digitado");
                });
            });
        }

        private static void TestLibrarySteps36()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0; form.Show(); PumpFor(80);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, main);
                    GoTo(form, "biblioteca"); PumpFor(20);
                    var save = typeof(MainForm).GetMethod("SaveLibrarySteps", BindingFlags.Instance | BindingFlags.NonPublic);
                    Func<string, string, string[], string> run = delegate(string file, string answer, string[] seen)
                    {
                        var source = Macro.Load(file);
                        var steps = source.Clone().Steps; steps.RemoveAt(steps.Count - 1);
                        var args = new object[] { file, source, steps, null };
                        string said = null;
                        var asked = Answering(answer, delegate { said = (string)save.Invoke(form, args); });
                        seen[0] = asked == null ? null : string.Join(" ", asked);
                        seen[1] = (string)args[3];
                        return said;
                    };
                    var got = new string[2];
                    byte[] before = File.ReadAllBytes(child);
                    // Used by a flow: asked. Cancel: nothing changes.
                    StringContains(run(child, "Cancelar", got), "continuam como estavam", "cancelar não disse que nada mudou");
                    Assert(got[0] != null && got[0].Contains("Catálogo fluxo"), "não perguntou pelo fluxo que usa o macro: " + got[0]);
                    Equal(Convert.ToBase64String(before), Convert.ToBase64String(File.ReadAllBytes(child)), "cancelar mudou o arquivo");
                    // Even when the files are gone, active and restorable
                    // flows still reserve their names, including suffixes.
                    string absent = SaveMacro(StepsMacro("faltante", "desktop"), "cat-filho 2");
                    string waiting = FlowLibrary.Save(new Flow { Main = Path.GetFileName(absent) }, "Aguardando filho");
                    Assert(MacroLibrary.Trash(absent), "a sonda: o macro não foi para a Lixeira");
                    string restorable = FlowLibrary.Save(new Flow { Main = "cat-filho 3.json" }, "Fluxo guardado");
                    Assert(FlowLibrary.Trash(restorable), "a sonda: o fluxo não foi para a Lixeira");
                    run(child, "Salvar como cópia", got);
                    StringContains(got[0], "cat-filho 4", "a confirmação ofereceu um nome ainda reservado");
                    Equal(MacroLibrary.PathFor("cat-filho 4"), got[1], "a cópia não pulou os nomes reservados");
                    Assert(!File.Exists(absent) && !File.Exists(MacroLibrary.PathFor("cat-filho 3")), "a cópia preencheu dependência ausente");
                    Assert(got[1] != child && File.Exists(got[1]), "a cópia não virou outro arquivo");
                    Equal(Convert.ToBase64String(before), Convert.ToBase64String(File.ReadAllBytes(child)), "salvar como cópia mudou o original");
                    Equal(4, Macro.Load(got[1]).Steps.Count, "a cópia não tem os passos editados");
                    Equal(Path.GetFileName(child), Flow.Load(path).Reactions[0].Macro, "o fluxo trocou de macro sozinho");
                    File.Delete(got[1]);
                    string temporary = SaveMacro(StepsMacro("nova", "desktop"), "cat-novo");
                    string next = MacroLibrary.Rename(temporary, "cat-filho");
                    Equal(got[1], next, "renomear preencheu dependência ausente");
                    Equal(Path.GetFileName(absent), Flow.Load(waiting).Main, "a referência do fluxo que aguardava mudou");
                    string unrelated = Path.Combine(MacroLibrary.TrashDir, "outra-origem.json");
                    StepsMacro("cat-filho 2", "desktop").SaveNew(unrelated);
                    Equal(0, FlowLibrary.WaitingFor(unrelated).Count, "o nome interno prometeu reconectar outro macro");
                    string recovered = MacroLibrary.Restore(unrelated);
                    Assert(File.Exists(recovered) && !File.Exists(absent), "restaurar outro arquivo reativou o fluxo");
                    Assert(MacroLibrary.MatchesTrashOrigin("cat-filho 2 2026-12-27 005931.json", "cat-filho 2") &&
                        MacroLibrary.MatchesTrashOrigin("cat-filho 2 (antes de regravar 27-12 00h59m31.053 a12bc345).json", "cat-filho 2"),
                        "as variantes da Lixeira perderam a origem");
                    Equal(absent, MacroLibrary.Restore(Path.Combine(MacroLibrary.TrashDir, Path.GetFileName(absent))),
                        "restaurar o próprio macro não recuperou a referência");
                    // For all of them: the file itself.
                    run(child, "Salvar nos dois", got);
                    Equal(child, got[1], "salvar nos dois mudou de arquivo");
                    Equal(4, Macro.Load(child).Steps.Count, "salvar nos dois não gravou os passos");
                    Equal(main, SelectedPath(form), "editar passos pela Biblioteca mexeu no Controle");
                    // A file changed meanwhile is never written over.
                    var stale = Macro.Load(child);
                    var other = Macro.Load(child); other.Steps.RemoveAt(0); MacroLibrary.SaveOver(other, child);
                    bool refused = false;
                    Answering("Salvar nos dois", delegate
                    {
                        try { save.Invoke(form, new object[] { child, stale, stale.Clone().Steps, null }); }
                        catch (TargetInvocationException ex) { refused = ex.InnerException is InvalidDataException; }
                    });
                    Assert(refused, "gravou por cima de um arquivo que mudou no meio");
                    Equal(3, Macro.Load(child).Steps.Count, "a versão de fora foi perdida");
                    // Changed on the Controle and not saved yet: refused, and why.
                    AddStepInMemory(form, 0);
                    string why;
                    Assert(!((IPageHost)form).EditLibraryMacro(main, out why), "abriu os passos de um macro com mudança pendente no Controle");
                    StringContains(why, "Controle", "não disse onde está a mudança pendente");
                    form.Hide();
                }
            });
        }

        private static void TestLibraryWays36()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                string auto = SaveAutoClick36("cat-novo");
                WithLibrary36(delegate(MainForm form, LibraryPage page, LibraryPage.MacroList list)
                {
                    var host = (IPageHost)form;
                    var flows = (FlowsPage)PageOf(form, "fluxos");
                    host.PreviewFlow(path); PumpFor(40);
                    Equal("fluxos", FormField<string>(form, "_page"), "a prévia não foi à página Fluxos");
                    var walk = PageField<FlowPreviewSession>(flows, "_walk");
                    Assert(walk != null && walk.NodeId == "", "a prévia não começou, ou não começou pela etapa 1");
                    GoTo(form, "biblioteca"); PumpFor(20);
                    host.MakeNew("flow"); PumpFor(40);
                    Equal("fluxos", FormField<string>(form, "_page"), "montar um fluxo não foi à página Fluxos");
                    Assert(OwnVisibleState(PageField<MacroPicker>(flows, "_picker")), "montar um fluxo não perguntou qual macro começa");
                    PageField<MacroPicker>(flows, "_picker").Close();
                    foreach (bool wide in new[] { false, true })
                    {
                        host.SetFlowsWide(wide); PumpFor(40);
                        GoTo(form, "biblioteca"); PumpFor(20);
                        host.ChangePace(auto); PumpFor(40);
                        Equal("controle", FormField<string>(form, "_page"), "Mudar o intervalo não foi ao Controle");
                        Equal(auto, SelectedPath(form), "o autoclique não entrou no Controle");
                        var pace = wide ? FormField<RunPane[]>(form, "fullRun")[0].Interval : FormField<Stepper>(form, "stpInterval");
                        Assert(pace.Editing, "o intervalo não ficou pronto para digitar (" + (wide ? "janela grande" : "janela pequena") + ")");
                    }
                    host.SetFlowsWide(false);
                });
            });
        }

        private static void TestLibraryTiles36()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                WithLibrary36(delegate(MainForm form, LibraryPage page, LibraryPage.MacroList list)
                {
                    LibrarySelect(page, path);
                    var tiles = PageField<System.Collections.IDictionary>(page, "_tiles");
                    var until = DateTime.UtcNow.AddSeconds(5);
                    list.Invalidate();
                    while (!tiles.Contains(path) && DateTime.UtcNow < until) { list.Refresh(); PumpFor(20); }
                    Assert(tiles.Contains(path), "as fotos do fluxo não apareceram na lista");
                    object own = tiles[path];
                    var pictures = (List<Bitmap>)own.GetType().GetField("Pictures").GetValue(own);
                    int more = (int)own.GetType().GetField("More").GetValue(own);
                    Equal(new FlowScreens(Flow.Load(path)).All.Count, pictures.Count + more, "a lista não conta todas as telas");
                    Assert(pictures.Count > 0 && pictures.Count <= 4, "a lista mostrou " + pictures.Count + " fotos");
                    // A flow that left takes its pictures along.
                    Assert(FlowLibrary.Trash(path), "a sonda: o fluxo não foi para a Lixeira");
                    CallHidden(page, "Reload", new object[] { null }); PumpFor(20);
                    Assert(!tiles.Contains(path), "as fotos de um fluxo que saiu ficaram na memória");
                });
            }
            finally { Cleanup3515(); }
        }
    }
}
