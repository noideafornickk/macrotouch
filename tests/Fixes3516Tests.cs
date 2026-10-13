using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.5.16: the Biblioteca as a tree (a flow's parts under it), □ in the
    // title bar (one enlarged state with the map's ⤢; since 3.5.17 Controle
    // participates too), the overview's boxes as wide as their names, the line into
    // "fim", reaction names never saved empty, and "etapa" gone. Each test
    // at its boundary.
    internal static partial class RegressionTests
    {
        private static void RegisterFixes3516Tests()
        {
            Run("3.5.16 Biblioteca: o fluxo escolhido abre as partes embaixo dele (menores, recuadas, na ordem do mapa); clicar de novo fecha; seta e teclado", TestLibraryTree3516);
            Run("3.5.16 Biblioteca: uma parte escolhida mostra o que é e Abrir no fluxo (o clique duplo e o Enter também levam)", TestLibraryPart3516);
            Run("3.5.16 Biblioteca: a coluna da direita cabe sem rolar (fluxo, parte, macro usado, Lixeira)", TestLibraryNoScroll3516);
            Run("3.5.16 Biblioteca: Importar e Abrir pasta no alto da lista; a nota da Lixeira na hora de mandar", TestLibraryTopAndTrashNote3516);
            Run("3.5.16 □ / 3.5.17: maximizar na barra (_ □ X), duplo clique, um estado só com o ⤢ inclusive no Controle", TestMaximize3516);
            Run("3.5.16 □: ampliada, configurações e Ajuda centradas na largura delas, a Biblioteca maior, Fluxos inteira", TestWidePages3516);
            Run("3.5.16 D5: a caixa do Geral tem a largura do nome mais comprido (176 a 300), sem cortar a 100, 75 e 50%", TestOverviewBoxNames3516);
            Run("3.5.16 D5: além de 300 o nome corta só onde não cabe, e aparece inteiro ao parar o mouse", TestOverviewBoxTip3516);
            Run("3.5.16: a caixa sem nada depois liga ao \"fim\" por uma linha", TestOverviewEndLine3516);
            Run("3.5.16 S1: nome de reação nunca salvo vazio; sem nome num arquivo antigo, um nome único no fluxo", TestReactionNameNeverEmpty3516);
            Run("3.5.16 S1: a reação sem nome tem um nome só em todas as telas (Diagnóstico, recuperação, gravação, outra leitura do fluxo)", TestReactionNameShown3516);
            Run("3.5.16 I4: nenhum texto do app diz \"etapa\"", TestNoEtapa3516);
            Run("3.5.16: os testes comparam JSON pelos valores (a ordem das chaves não conta, um valor diferente sim)", TestSameJson3516);
            Run("3.5.16: Importar tem ícone próprio (não o de Usar este macro), nos três lugares", TestImportIcon3516);
            Run("3.5.16 I14: ícone sem legenda direto sobre a foto ganha fundo próprio; na barra de título e no mapa, não", TestBareIconPlate3516);
        }

        // ---- helpers ----

        // JSON with its keys in one order (sorted), whatever order the
        // serializer wrote them in: it follows the reflection cache, which a
        // collection can rebuild in another order.
        internal static string CanonicalJson(string json)
        {
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 256 };
            var sb = new System.Text.StringBuilder();
            CanonicalOf(ser, ser.DeserializeObject(json ?? "null"), sb);
            return sb.ToString();
        }

        private static void CanonicalOf(System.Web.Script.Serialization.JavaScriptSerializer ser, object o, System.Text.StringBuilder sb)
        {
            var d = o as IDictionary<string, object>;
            if (d != null)
            {
                var keys = new List<string>(d.Keys);
                keys.Sort(StringComparer.Ordinal);
                sb.Append('{');
                for (int i = 0; i < keys.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(ser.Serialize(keys[i])).Append(':');
                    CanonicalOf(ser, d[keys[i]], sb);
                }
                sb.Append('}');
                return;
            }
            var list = o as System.Collections.IList;
            if (list != null)
            {
                sb.Append('[');
                for (int i = 0; i < list.Count; i++) { if (i > 0) sb.Append(','); CanonicalOf(ser, list[i], sb); }
                sb.Append(']');
                return;
            }
            sb.Append(ser.Serialize(o));
        }

        private static void SameJson(string expected, string actual, string message)
        {
            Equal(CanonicalJson(expected), CanonicalJson(actual), message);
        }

        // Each row of the list (by its index on screen: entries and parts),
        // where the list's own hit test puts it.
        private static Dictionary<int, Rectangle> ListRows3516(LibraryPage.MacroList list)
        {
            var rowAt = typeof(LibraryPage.MacroList).GetMethod("RowAt", BindingFlags.Instance | BindingFlags.NonPublic);
            var first = new Dictionary<int, int>();
            var last = new Dictionary<int, int>();
            for (int y = 0; y < list.Height; y++)
            {
                int v = (int)rowAt.Invoke(list, new object[] { new Point(list.Width / 3, y) });
                if (v < 0) continue;
                if (!first.ContainsKey(v)) first[v] = y;
                last[v] = y;
            }
            var rows = new Dictionary<int, Rectangle>();
            foreach (var kv in first) rows[kv.Key] = new Rectangle(0, kv.Value, list.Width, last[kv.Key] - kv.Value + 1);
            return rows;
        }

        private static void ClickRow3516(LibraryPage.MacroList list, Rectangle row, int clicks)
        {
            var args = new MouseEventArgs(MouseButtons.Left, clicks, list.Width / 3, row.Top + row.Height / 2, 0);
            typeof(Control).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(list, new object[] { args });
            typeof(Control).GetMethod("OnMouseUp", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(list, new object[] { args });
            PumpFor(10);
        }

        private static void Key3516(Control c, Keys key)
        {
            typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(c, new object[] { new KeyEventArgs(key) });
            PumpFor(10);
        }

        private static string Parts3516(LibraryPage.MacroList list)
        {
            var texts = new List<string>();
            foreach (var c in list.Children) texts.Add(c.Text);
            return string.Join(" | ", texts.ToArray());
        }

        // How far a rectangle of a picture strays from its first pixel (0: flat).
        private static int Ink3516(Bitmap b, Rectangle r)
        {
            var c0 = b.GetPixel(r.Left, r.Top);
            int most = 0;
            for (int x = r.Left; x < r.Right; x++)
                for (int y = r.Top; y < r.Bottom; y++)
                {
                    var c = b.GetPixel(x, y);
                    most = Math.Max(most, Math.Abs(c.R - c0.R) + Math.Abs(c.G - c0.G) + Math.Abs(c.B - c0.B));
                }
            return most;
        }

        private static Bitmap Picture3516(Control c)
        {
            var b = new Bitmap(c.Width, c.Height);
            c.DrawToBitmap(b, new Rectangle(0, 0, c.Width, c.Height));
            return b;
        }

        // Where an entry's chevron is drawn (its row's end).
        private static Rectangle Chevron3516(LibraryPage.MacroList list, Rectangle row)
        {
            int c = list.LogicalToDeviceUnits(14), right = list.Width - 1 - list.LogicalToDeviceUnits(14);
            return new Rectangle(right - c, row.Top + (row.Height - c) / 2, c, c);
        }

        private static void DoubleClickBar3516(TitleBar bar)
        {
            var lp = (IntPtr)(((bar.Height / 2) << 16) | ((bar.Width / 3) & 0xFFFF));
            SendMessage(bar.Handle, 0x0203 /* WM_LBUTTONDBLCLK */, (IntPtr)1, lp);
            SendMessage(bar.Handle, 0x0202 /* WM_LBUTTONUP */, IntPtr.Zero, lp);
            PumpFor(20);
        }

        private static int PageInt3516(object page, string name)
        {
            return (int)typeof(PageBase).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(page, null);
        }

        // ---- the Biblioteca ----

        private static void TestLibraryTree3516()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                // A second flow: only the chosen one is open.
                string otherPath = FlowLibrary.Save(new Flow { Main = Path.GetFileName(main) }, "Catálogo outro");
                using (var form = new MainForm())
                {
                    form.Opacity = 0; form.Show(); PumpFor(80);
                    GoTo(form, "biblioteca"); PumpFor(30);
                    var page = (LibraryPage)PageOf(form, "biblioteca");
                    var list = PageField<LibraryPage.MacroList>(page, "_list");
                    LibrarySelect(page, main); PumpFor(10);
                    Equal(-1, list.Expanded, "escolher um macro abriu partes embaixo dele");
                    int macroAt = list.SelectedIndex;
                    LibrarySelect(page, path); PumpFor(10);
                    int at = list.SelectedIndex;
                    Equal(at, list.Expanded, "escolher o fluxo não abriu as partes embaixo dele");
                    Equal(4, list.Children.Count, "as partes do fluxo: " + Parts3516(list));
                    var parts = list.Children;
                    Assert(parts[0].Text.StartsWith("Macro principal · ") && parts[1].Text == "Reação · Imagem ensinada" &&
                           parts[2].Text.StartsWith("Macro da reação · ") && parts[3].Text.StartsWith("Caixa · "),
                           "as partes não vieram na ordem do mapa, com o papel: " + Parts3516(list));
                    Equal("0,0,0,1", parts[0].Depth + "," + parts[1].Depth + "," + parts[2].Depth + "," + parts[3].Depth, "a caixa não ficou um nível mais funda");
                    Equal(Icons.Play + "," + Icons.Image + "," + Icons.Play + "," + Icons.Window,
                          parts[0].Icon + "," + parts[1].Icon + "," + parts[2].Icon + "," + parts[3].Icon, "os ícones dos papéis");
                    // Right under the flow, lower than an entry's row.
                    var rows = ListRows3516(list);
                    Assert(rows.ContainsKey(at) && rows.ContainsKey(at + 4), "a sonda: o fluxo e as partes não estão à vista");
                    Equal(rows[at].Bottom, rows[at + 1].Top, "a primeira parte não ficou logo embaixo do fluxo");
                    Assert(rows[at + 1].Height < rows[at].Height - 4, "as linhas das partes não são menores que as dos itens (" + rows[at + 1].Height + " de " + rows[at].Height + ")");
                    // The chevron: at the flow's end, "open" and "shut" drawn apart; none on a macro.
                    Rectangle chev = Chevron3516(list, rows[at]);
                    Bitmap open;
                    using (var b = Picture3516(list)) open = b.Clone(chev, b.PixelFormat);
                    Assert(Ink3516(open, new Rectangle(0, 0, open.Width, open.Height)) > 120, "o fluxo não tem a seta no fim da linha");
                    // Chosen again: shut (the chosen one stays); again: open.
                    ClickRow3516(list, rows[at], 1);
                    Equal(-1, list.Expanded, "clicar de novo no fluxo escolhido não fechou as partes");
                    Equal(at, list.SelectedIndex, "fechar as partes mudou a escolha");
                    using (var b = Picture3516(list))
                    using (var shut = b.Clone(chev, b.PixelFormat))
                    {
                        int differ = 0;
                        for (int x = 0; x < shut.Width; x++)
                            for (int y = 0; y < shut.Height; y++)
                            {
                                Color p = open.GetPixel(x, y), q = shut.GetPixel(x, y);
                                if (Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B) > 90) differ++;
                            }
                        Assert(differ >= 6, "a seta do fluxo fechado é a mesma do aberto (" + differ + " pontos diferentes)");
                    }
                    open.Dispose();
                    var shutRows = ListRows3516(list);
                    Assert(shutRows.ContainsKey(at + 1) && shutRows[at + 1].Height == rows[at].Height, "fechado, a linha embaixo do fluxo ainda é uma parte");
                    ClickRow3516(list, rows[at], 1);
                    Equal(at, list.Expanded, "clicar de novo não abriu as partes");
                    // The macro's row: no chevron.
                    using (var b = Picture3516(list))
                    {
                        var all = ListRows3516(list);
                        int mv = macroAt < at ? macroAt : macroAt + list.Children.Count;
                        Assert(all.ContainsKey(mv), "a sonda: a linha do macro não está à vista");
                        Assert(Ink3516(b, Chevron3516(list, all[mv])) < 60, "um macro ganhou a seta de abrir");
                    }
                    // A double click on another flow chooses it and keeps it open.
                    LibrarySelect(page, main); PumpFor(10);
                    var now = ListRows3516(list);
                    int flowRow = at;   // a macro chosen: nothing open, the rows are the entries
                    ClickRow3516(list, now[flowRow], 1);
                    ClickRow3516(list, now[flowRow], 2);
                    Equal(at, list.SelectedIndex, "a sonda: o clique não escolheu o fluxo");
                    Equal(at, list.Expanded, "o clique duplo no fluxo fechou as partes que o primeiro clique abriu");
                    // The keyboard: down into the parts, up back to the flow, ← shuts, → opens.
                    list.Focus();
                    Key3516(list, Keys.Down); Equal(0, list.SelectedChild, "↓ no fluxo aberto não foi à primeira parte");
                    Key3516(list, Keys.Down); Equal(1, list.SelectedChild, "↓ não foi à parte seguinte");
                    Key3516(list, Keys.Up); Key3516(list, Keys.Up);
                    Assert(list.SelectedChild == -1 && list.SelectedIndex == at, "↑ da primeira parte não voltou ao fluxo");
                    Key3516(list, Keys.Left); Equal(-1, list.Expanded, "← no fluxo aberto não fechou");
                    Key3516(list, Keys.Right); Equal(at, list.Expanded, "→ no fluxo fechado não abriu");
                    Key3516(list, Keys.Down); Key3516(list, Keys.Left);
                    Assert(list.SelectedChild == -1 && list.Expanded == at, "← numa parte não voltou ao fluxo (ou fechou)");
                    // Another flow chosen: it opens, and only it.
                    LibrarySelect(page, otherPath); PumpFor(10);
                    Equal(list.SelectedIndex, list.Expanded, "o outro fluxo não abriu");
                    Equal(1, list.Children.Count, "abriu partes que não são do fluxo escolhido: " + Parts3516(list));
                    StringContains(list.Children[0].Text, "Macro principal", "a parte do outro fluxo");
                    form.Hide();
                }
            });
        }

        private static void TestLibraryPart3516()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                var saved = Flow.Load(path);
                string reactionId = saved.Reactions[0].Id, boxId = saved.Reactions[0].Next.Id;
                using (var form = new MainForm())
                {
                    form.Opacity = 0; form.Show(); PumpFor(80);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, main);
                    GoTo(form, "biblioteca"); PumpFor(30);
                    var page = (LibraryPage)PageOf(form, "biblioteca");
                    var list = PageField<LibraryPage.MacroList>(page, "_list");
                    var openItem = PageField<IconButton>(page, "_openItem");
                    LibrarySelect(page, path); PumpFor(10);
                    int at = list.SelectedIndex;
                    Assert(!OwnVisibleState(openItem), "Abrir no fluxo apareceu sem parte escolhida");
                    var rows = ListRows3516(list);
                    ClickRow3516(list, rows[at + 2], 1);
                    Equal(1, list.SelectedChild, "clicar na reação não a escolheu");
                    Equal("PARTE DO FLUXO", PageField<TextLabel>(page, "_sideCap").Text, "a coluna não disse que é uma parte");
                    Equal("Imagem ensinada", PageField<TextLabel>(page, "_name").Text, "o nome da parte");
                    StringContains(PageField<TextLabel>(page, "_details").Text, "Reação · Quando aparecer a imagem", "o que a parte é");
                    StringContains(PageField<TextLabel>(page, "_details").Text, "No fluxo", "de que fluxo a parte é");
                    Assert(OwnVisibleState(openItem) && openItem.Caption == "Abrir no fluxo", "a parte não ofereceu Abrir no fluxo");
                    foreach (var name in new[] { "_txtName", "_rename", "_use", "_remove", "_export" })
                        Assert(!OwnVisibleState(PageField<Control>(page, name)), "com uma parte escolhida, " + name + " (do fluxo) ficou à vista");
                    // Its flow's row: back to the flow and its actions.
                    ClickRow3516(list, rows[at], 1);
                    Assert(list.SelectedChild == -1 && list.Expanded == at, "a linha do fluxo não voltou ao fluxo (ou fechou as partes)");
                    Assert(OwnVisibleState(PageField<Control>(page, "_txtName")) && !OwnVisibleState(openItem), "de volta ao fluxo, as ações dele não voltaram");
                    // Abrir no fluxo: the Fluxos page on that reaction; the slot untouched.
                    ClickRow3516(list, rows[at + 2], 1);
                    ClickControl(openItem); PumpFor(40);
                    Equal("fluxos", FormField<string>(form, "_page"), "Abrir no fluxo não foi à página Fluxos");
                    var flows = (FlowsPage)PageOf(form, "fluxos");
                    Equal(reactionId, PageField<string>(flows, "_selectReaction"), "Abrir no fluxo abriu outra reação");
                    Equal(main, SelectedPath(form), "abrir a parte trocou o macro do Controle");
                    // A double click on the box: there too.
                    GoTo(form, "biblioteca"); PumpFor(30);
                    LibrarySelect(page, path); PumpFor(10);
                    at = list.SelectedIndex;
                    rows = ListRows3516(list);
                    ClickRow3516(list, rows[at + 4], 1);
                    Equal(3, list.SelectedChild, "a sonda: o clique não escolheu a caixa");
                    ClickRow3516(list, rows[at + 4], 2);
                    Equal("fluxos", FormField<string>(form, "_page"), "o clique duplo na parte não foi ao fluxo");
                    Equal(boxId, PageField<string>(flows, "_selectNode"), "o clique duplo abriu outro lugar do fluxo");
                    // Enter on a part: the same.
                    GoTo(form, "biblioteca"); PumpFor(30);
                    LibrarySelect(page, path); PumpFor(10);
                    list.Focus();
                    Key3516(list, Keys.Down); Key3516(list, Keys.Down);
                    Equal(1, list.SelectedChild, "a sonda: o teclado não chegou à reação");
                    Key3516(list, Keys.Enter);
                    Equal("fluxos", FormField<string>(form, "_page"), "Enter na parte não foi ao fluxo");
                    Equal(reactionId, PageField<string>(flows, "_selectReaction"), "Enter abriu outra reação");
                    form.Hide();
                }
            });
        }

        private static void TestLibraryNoScroll3516()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0; form.Show(); PumpFor(80);
                    GoTo(form, "biblioteca"); PumpFor(30);
                    var page = (LibraryPage)PageOf(form, "biblioteca");
                    var list = PageField<LibraryPage.MacroList>(page, "_list");
                    Assert(form.Width < Screen.FromControl(form).WorkingArea.Width, "a sonda: a janela não está no tamanho normal");
                    LibrarySelect(page, path); PumpFor(20);
                    Equal(0, page.MaxOffset, "com o fluxo escolhido (as partes abertas), a página rola");
                    var rows = ListRows3516(list);
                    ClickRow3516(list, rows[list.SelectedIndex + 2], 1); PumpFor(10);
                    Equal(0, page.MaxOffset, "com uma parte escolhida, a página rola");
                    LibrarySelect(page, child); PumpFor(20);
                    Assert(OwnVisibleState(PageField<Control>(page, "_organize")), "a sonda: o macro usado pelo fluxo não mostrou Organizar");
                    Equal(0, page.MaxOffset, "com um macro usado por um fluxo (a coluna mais alta), a página rola");
                    ClickControl(PageField<IconButton>(page, "_trash")); PumpFor(20);
                    Equal(0, page.MaxOffset, "na Lixeira, a página rola");
                    ClickControl(PageField<IconButton>(page, "_trash")); PumpFor(20);
                    CheckLayout(page, "Biblioteca com o fluxo aberto");
                    form.Hide();
                }
            });
        }

        private static void TestLibraryTopAndTrashNote3516()
        {
            WithCatalogFixture(delegate(string main, string child, string path, Flow flow)
            {
                string loose = SaveMacro(StepsMacro("Catálogo solto", "desktop"), "cat-novo");
                using (var form = new MainForm())
                {
                    form.Opacity = 0; form.Show(); PumpFor(80);
                    GoTo(form, "biblioteca"); PumpFor(30);
                    var page = (LibraryPage)PageOf(form, "biblioteca");
                    var list = PageField<LibraryPage.MacroList>(page, "_list");
                    var filter = PageField<Segmented>(page, "_filter");
                    var import = PageField<IconButton>(page, "_import");
                    var folder = PageField<IconButton>(page, "_folder");
                    var tips = PageField<ToolTip>(page, "_tips");
                    var hint = PageField<NoteBox>(page, "_hint");
                    LibrarySelect(page, path); PumpFor(10);
                    // At the top of the list, beside the filters: the library's own.
                    Assert(OwnVisibleState(import) && OwnVisibleState(folder), "Importar ou Abrir pasta sumiram");
                    Equal(filter.Top, import.Top, "Importar não está na linha dos filtros");
                    Equal(filter.Top, folder.Top, "Abrir pasta não está na linha dos filtros");
                    Equal(list.Right, folder.Right, "Abrir pasta não está no fim da lista");
                    Assert(filter.Right <= import.Left && import.Right <= folder.Left, "os ícones encostam nos filtros ou um no outro");
                    Assert(import.Bottom <= list.Top, "os ícones invadem a lista");
                    Assert(import.Caption == "" && import.AccessibleName.Length > 0 && tips.GetToolTip(import).Length > 0, "Importar não é um ícone com nome e dica");
                    Equal("Abrir a pasta dos fluxos", tips.GetToolTip(folder), "a dica da pasta com um fluxo escolhido");
                    LibrarySelect(page, loose); PumpFor(10);
                    Equal("Abrir a pasta das automações", tips.GetToolTip(folder), "a dica da pasta com um macro escolhido");
                    // The note is not on the page any more.
                    Assert(string.IsNullOrEmpty(hint.Text) && !OwnVisibleState(hint), "a nota da Lixeira continuou na página: " + hint.Text);
                    // It is in the question when the flow goes...
                    LibrarySelect(page, path); PumpFor(10);
                    var asked = ClickAndReadBox(PageField<IconButton>(page, "_remove"));
                    Assert(asked != null, "mandar o fluxo para a Lixeira não perguntou");
                    StringContains(string.Join(" ", asked), "não é apagado de vez", "a pergunta do fluxo não diz que não apaga de vez");
                    Assert(File.Exists(path), "cancelar a pergunta mandou o fluxo mesmo assim");
                    // ...and when a macro a flow uses goes...
                    LibrarySelect(page, child); PumpFor(10);
                    asked = ClickAndReadBox(PageField<IconButton>(page, "_remove"));
                    Assert(asked != null, "mandar o macro usado para a Lixeira não perguntou");
                    StringContains(string.Join(" ", asked), "não é apagado de vez", "a pergunta do macro usado não diz que não apaga de vez");
                    // ...and, with no question (a macro no flow uses), said when it is done.
                    LibrarySelect(page, loose); PumpFor(10);
                    Assert(ClickAndReadBox(PageField<IconButton>(page, "_remove")) == null, "a sonda: o macro solto perguntou");
                    PumpFor(20);
                    Assert(!File.Exists(loose), "a sonda: o macro solto não foi para a Lixeira");
                    StringContains(hint.Text, "foi para a Lixeira", "depois de mandar, a página não disse que foi para a Lixeira");
                    StringContains(hint.Text, "restaurar", "depois de mandar, a página não disse que dá para restaurar");
                    Assert(OwnVisibleState(hint), "o aviso de que foi para a Lixeira ficou escondido");
                    form.Hide();
                }
            });
        }

        // ---- □ ----

        private static void TestMaximize3516()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            var drags = new List<IntPtr>();
            Native.WindowDragForTests = delegate(IntPtr h) { drags.Add(h); };
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0; form.Show(); PumpFor(150);
                    var bar = form.Bar;
                    var max = PageField<IconButton>(bar, "_max");
                    var min = PageField<IconButton>(bar, "_min");
                    var close = PageField<IconButton>(bar, "_close");
                    var area = Screen.FromControl(form).WorkingArea;
                    Assert(OwnVisibleState(max), "o □ não apareceu no Controle");
                    GoTo(form, "biblioteca"); PumpFor(60);
                    Assert(OwnVisibleState(max), "o □ não apareceu na Biblioteca");
                    Assert(min.Right <= max.Left && max.Right <= close.Left, "a ordem não é _ □ X");
                    Equal(Icons.Maximize, max.Icon, "o □ não começou como maximizar");
                    var normal = form.Bounds;
                    Assert(normal.Width < area.Width, "a sonda: a janela normal já ocupava a área toda");
                    // The bar drags a normal window (as before)...
                    MouseOn(bar, "OnMouseDown", MouseButtons.Left, bar.Width / 3, bar.Height / 2);
                    Equal(1, drags.Count, "a sonda: a barra não arrastou a janela normal");
                    ClickControl(max); PumpFor(60);
                    Equal(area, form.Bounds, "□ não levou a janela à área de trabalho");
                    Assert(bar.Maximized && max.Icon == Icons.Restore, "o □ não virou restaurar");
                    Assert(FormField<Settings>(form, "_settings").FlowsWide && Settings.Load().FlowsWide, "□ não ficou lembrado");
                    // ...not an enlarged one (as a maximised window).
                    MouseOn(bar, "OnMouseDown", MouseButtons.Left, bar.Width / 3, bar.Height / 2);
                    Equal(1, drags.Count, "ampliada, a barra arrastou a janela");
                    foreach (var key in new[] { "fluxos", "teclas", "aorodar", "setravar", "janela", "aparencia", "ajuda" })
                    {
                        GoTo(form, key); PumpFor(40);
                        Equal(area, form.Bounds, "a página " + key + " não ficou ampliada");
                    }
                    GoTo(form, "controle"); PumpFor(60);
                    Equal(area, form.Bounds, "navegar para Controle desfez o maximizado");
                    Assert(OwnVisibleState(max) && max.Icon == Icons.Restore, "o Controle ampliado não oferece restaurar");
                    GoTo(form, "biblioteca"); PumpFor(60);
                    Equal(area, form.Bounds, "de volta a uma página, a janela não voltou ampliada");
                    // A double click on the bar: back, then enlarged again; never a drag.
                    DoubleClickBar3516(bar); PumpFor(60);
                    Assert(!bar.Maximized && max.Icon == Icons.Maximize, "o duplo clique na barra não restaurou");
                    Equal(normal.Size, form.Size, "o duplo clique não devolveu o tamanho da página");
                    DoubleClickBar3516(bar); PumpFor(60);
                    Equal(area, form.Bounds, "o duplo clique na barra não ampliou");
                    Equal(1, drags.Count, "o duplo clique começou um arrasto");
                    // The map's ⤢ is the same state, both ways.
                    var flows = (FlowsPage)PageOf(form, "fluxos");
                    OpenFlow3515(form, flows, path, null);
                    var expand = PageField<IconButton>(flows, "_mapExpand");
                    Equal(Icons.Shrink, expand.Icon, "ampliada pelo □, o ⤢ do mapa não mostrou o voltar");
                    ClickControl(expand); PumpFor(60);
                    Assert(!bar.Maximized && !Settings.Load().FlowsWide && form.Width < area.Width, "o ⤢ (voltar) não desfez o □");
                    // □ on Fluxos keeps the map's view (as ⤢): its zoom and the point at its centre.
                    var map = flows.MapControl;
                    ZoomTo359(map, map.CenterOfMain, 75); PumpFor(20);
                    var view = map.CaptureViewport();
                    ClickControl(max); PumpFor(60);
                    Assert(bar.Maximized && expand.Icon == Icons.Shrink, "o □ em Fluxos não mudou o ⤢ do mapa");
                    var kept = map.CaptureViewport();
                    Assert(form.Width == area.Width, "a sonda: o □ em Fluxos não ampliou");
                    Assert(Math.Abs(view.Zoom - kept.Zoom) < 0.001 && Math.Abs(view.CenterX - kept.CenterX) < 1 && Math.Abs(view.CenterY - kept.CenterY) < 1,
                           "o □ em Fluxos mudou a vista do mapa (centro " + Math.Round(view.CenterX) + "," + Math.Round(view.CenterY) + " → " + Math.Round(kept.CenterX) + "," + Math.Round(kept.CenterY) + ")");
                    ClickControl(max); PumpFor(60);
                    Assert(!bar.Maximized && expand.Icon == Icons.Expand, "o □ (voltar) em Fluxos não mudou o ⤢ do mapa");
                    // Since 3.5.17 Controle shares the same state and title action.
                    GoTo(form, "controle"); PumpFor(40);
                    var before = form.Bounds;
                    DoubleClickBar3516(bar); PumpFor(40);
                    Equal(area, form.Bounds, "o duplo clique na barra não ampliou o Controle");
                    Assert(Settings.Load().FlowsWide, "o duplo clique no Controle não lembrou o ampliado");
                    DoubleClickBar3516(bar); PumpFor(40);
                    Equal(before.Size, form.Size, "o duplo clique no Controle não devolveu seu tamanho normal");
                    Assert(!Settings.Load().FlowsWide, "restaurar o Controle não desligou o ampliado");
                    form.Hide();
                }
            }
            finally
            {
                Native.WindowDragForTests = null;
                var s = Settings.Load(); s.FlowsWide = false; s.Save();
                Cleanup3515();
            }
        }

        private static void TestWidePages3516()
        {
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0; form.Show(); PumpFor(150);
                    var host = (IPageHost)form;
                    var keys = (PageBase)PageOf(form, "teclas");
                    var help = (PageBase)PageOf(form, "ajuda");
                    var library = (PageBase)PageOf(form, "biblioteca");
                    var flows = (FlowsPage)PageOf(form, "fluxos");
                    // Normal size: as before (the margins of 16).
                    GoTo(form, "teclas"); PumpFor(40);
                    Equal(keys.LogicalToDeviceUnits(16), PageInt3516(keys, "PadX"), "no tamanho normal, as configurações mudaram de margem");
                    GoTo(form, "biblioteca"); PumpFor(40);
                    int listNormal = PageField<LibraryPage.MacroList>(library, "_list").Width;
                    OpenFlow3515(form, flows, path, null);
                    int mapNormal = flows.MapControl.Width;
                    host.SetFlowsWide(true); PumpFor(60);
                    // Enlarged: the forms and Ajuda centred at their widths.
                    foreach (var pair in new[] { new KeyValuePair<string, int>("teclas", 760), new KeyValuePair<string, int>("aorodar", 760),
                                                 new KeyValuePair<string, int>("janela", 760), new KeyValuePair<string, int>("ajuda", 880) })
                    {
                        GoTo(form, pair.Key); PumpFor(40);
                        var p = (PageBase)PageOf(form, pair.Key);
                        int inner = PageInt3516(p, "Inner"), pad = PageInt3516(p, "PadX");
                        Assert(p.ClientSize.Width > p.LogicalToDeviceUnits(pair.Value) + p.LogicalToDeviceUnits(32), "a sonda: ampliada, " + pair.Key + " não ficou mais larga que a largura dela");
                        Equal(p.LogicalToDeviceUnits(pair.Value), inner, "ampliada, " + pair.Key + " esticou o conteúdo");
                        Assert(Math.Abs(pad - (p.ClientSize.Width - pad - inner)) <= 1, "ampliada, " + pair.Key + " não ficou centrada (" + pad + " e " + (p.ClientSize.Width - pad - inner) + ")");
                        Equal(pad, p.Header.Left, "o título de " + pair.Key + " não acompanhou o conteúdo");
                        CheckLayout(p, pair.Key + " ampliada");
                    }
                    // The Biblioteca: a longer list, up to its width.
                    GoTo(form, "biblioteca"); PumpFor(40);
                    int listWide = PageField<LibraryPage.MacroList>(library, "_list").Width;
                    Assert(listWide > listNormal + library.LogicalToDeviceUnits(200), "ampliada, a lista da Biblioteca não cresceu (" + listNormal + " → " + listWide + ")");
                    Assert(PageInt3516(library, "Inner") <= library.LogicalToDeviceUnits(1100), "ampliada, a Biblioteca passou da largura dela");
                    CheckLayout(library, "Biblioteca ampliada");
                    // Fluxos: everything.
                    GoTo(form, "fluxos"); PumpFor(60);
                    Assert(flows.MapControl.Width > mapNormal + flows.LogicalToDeviceUnits(400), "ampliada, o mapa de Fluxos não usou a largura (" + mapNormal + " → " + flows.MapControl.Width + ")");
                    Equal(flows.LogicalToDeviceUnits(16), PageInt3516(flows, "PadX"), "Fluxos ganhou margem de página centrada");
                    host.SetFlowsWide(false); PumpFor(60);
                    form.Hide();
                }
            }
            finally
            {
                var s = Settings.Load(); s.FlowsWide = false; s.Save();
                Cleanup3515();
            }
        }

        // ---- the overview's boxes ----

        private static void TestOverviewBoxNames3516()
        {
            ResetFormState();
            Macros3515();
            SaveMacro(ClientMacro("Portal do fogo", 2), "Portal do fogo");
            // A new flow (the placeholder, the user's case) and a flow of medium names.
            string fresh = FlowLibrary.Save(new Flow { Name = "Novo 3516" }, "Novo 3516");
            // The main is the widest box (its name and its wait of 5 s): its badges decide the width.
            var f = new Flow { Name = "Médio 3516", Main = "Portal do fogo.json", MainArriveMs = 5000 };
            var go = Reaction35("Bau", "switch");
            go.Next = new FlowNode { Kind = "macro", Macro = "Luta do boss.json" };
            go.Next.Reactions.Add(Reaction35("Volta", "back"));
            f.Reactions.Add(go);
            string medium = FlowLibrary.Save(f, "Médio 3516");
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = page.MapControl;
                    OpenFlow3515(form, page, fresh, null);
                    Assert(map.Overview, "a sonda: o mapa não abriu na visão geral");
                    Equal("Escolher o principal", map.MainName, "o texto do fluxo novo");
                    map.Fit(); map.Refresh();
                    float width = map.OverviewBoxWidth;
                    Assert(width > 176.5f, "a sonda: o nome do fluxo novo cabia na caixa antiga (" + width + ")");
                    foreach (int pct in new[] { 100, 75, 50 })
                    {
                        ZoomTo359(map, map.CenterOfMain, pct); PumpFor(20); map.Refresh();
                        float need = map.OverviewBoxNeed(null, pct / 100.0);
                        Assert(width + 0.5f >= need, "D5: a " + pct + "%, a caixa do fluxo novo (" + width + ") não tem o que o nome pede (" + need + ")");
                        Assert(!map.OverviewNameCut("main"), "D5: a " + pct + "%, \"Escolher o principal\" saiu cortado");
                    }
                    // Medium names, with their badges: every box the longest's width, none cut.
                    OpenFlow3515(form, page, medium, null);
                    map.Fit(); map.Refresh();
                    string node = Flow.Load(medium).Reactions[0].Next.Id;
                    width = map.OverviewBoxWidth;
                    Assert(width > 176.5f && width < 299.5f, "a sonda: os nomes médios não pediram uma caixa entre as duas larguras (" + width + ")");
                    Equal(width, map.MainOnCanvas.Width, "a caixa principal não tem a largura das caixas");
                    Assert(Math.Abs(width - map.OverviewBoxNeed(null, 0.5)) < 0.5f, "a sonda: a caixa principal (com a espera) não é a que decide a largura");
                    Equal(width, map.NodeOnCanvas(node).Width, "a caixa do baú não tem a largura das caixas");
                    foreach (int pct in new[] { 100, 75, 50 })
                    {
                        ZoomTo359(map, map.CenterOfMain, pct); PumpFor(20); map.Refresh();
                        Assert(width + 0.5f >= map.OverviewBoxNeed(null, pct / 100.0) && width + 0.5f >= map.OverviewBoxNeed(node, pct / 100.0),
                               "D5: a " + pct + "%, uma caixa não tem o que o nome pede");
                        Assert(!map.OverviewNameCut("main") && !map.OverviewNameCut("n:" + node), "D5: a " + pct + "%, um nome médio saiu cortado");
                        OverviewApart3515(map, "D5 caixas médias a " + pct + "%");
                    }
                });
            }
            finally { DeleteMacros("Portal do fogo"); Cleanup3515(); }
        }

        private static void TestOverviewBoxTip3516()
        {
            ResetFormState();
            Macros3515();
            const string longName = "Abrir o baú da torre e pegar o ouro";
            SaveMacro(ClientMacro(longName, 2), longName);
            var f = new Flow { Name = "Longo 3516", Main = "Enel-Portal.json" };
            var go = Reaction35("Bau", "switch");
            go.Next = new FlowNode { Kind = "macro", Macro = longName + ".json" };
            go.Next.Reactions.Add(Reaction35("Volta", "back"));
            f.Reactions.Add(go);
            string path = FlowLibrary.Save(f, "Longo 3516");
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = page.MapControl;
                    OpenFlow3515(form, page, path, null);
                    map.Fit(); map.Refresh();
                    string node = Flow.Load(path).Reactions[0].Next.Id;
                    Equal(300f, map.OverviewBoxWidth, "um nome longo não levou a caixa à largura mais larga");
                    // Where it fits (100%): whole, no tip.
                    ZoomTo359(map, map.CenterOfNode(node), 100); PumpFor(20); map.Refresh();
                    Assert(!map.OverviewNameCut("n:" + node), "a sonda: a 100% o nome longo já não cabia");
                    var at = map.CenterOfNode(node);
                    MouseOn(map, "OnMouseMove", MouseButtons.None, at.X, at.Y); PumpFor(10);
                    Equal("", map.OverviewTip, "com o nome inteiro, a caixa ainda deu a dica");
                    // Where it does not (50%): cut, and whole in the tip over it.
                    ZoomTo359(map, map.CenterOfNode(node), 50); PumpFor(20); map.Refresh();
                    Assert(map.OverviewNameCut("n:" + node), "a sonda: a 50% o nome longo não cortou");
                    at = map.CenterOfNode(node);
                    MouseOn(map, "OnMouseMove", MouseButtons.None, at.X, at.Y); PumpFor(10);
                    Equal(longName, map.OverviewTip, "o nome cortado não apareceu inteiro ao parar o mouse");
                    MouseOn(map, "OnMouseMove", MouseButtons.None, 4, map.Height - 4); PumpFor(10);
                    Equal("", map.OverviewTip, "longe da caixa, a dica ficou");
                    Assert(!map.OverviewNameCut("main"), "o nome curto do principal saiu cortado na caixa mais larga");
                });
            }
            finally { DeleteMacros(longName); Cleanup3515(); }
        }

        private static void TestOverviewEndLine3516()
        {
            ResetFormState();
            Macros3515();
            string fresh = FlowLibrary.Save(new Flow { Name = "Fim 3516" }, "Fim 3516");
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = page.MapControl;
                    OpenFlow3515(form, page, fresh, null);
                    map.Fit(); map.Refresh();
                    var box = map.MainOnCanvas;
                    var end = map.OverviewEndOnCanvas("");
                    Assert(!end.IsEmpty, "a sonda: o fluxo novo não tem o \"fim\" embaixo da caixa");
                    var line = map.OverviewEndLine("");
                    Assert(line.Length >= 2, "a caixa não liga ao \"fim\" por uma linha");
                    Assert(Math.Abs(line[0].X - (box.Left + box.Width / 2)) < 0.5f && Math.Abs(line[0].Y - box.Bottom) < 0.5f, "a linha não sai do pé da caixa");
                    Assert(Math.Abs(line[line.Length - 1].X - (end.Left + end.Width / 2)) < 0.5f && Math.Abs(line[line.Length - 1].Y - end.Top) < 0.5f, "a linha não chega ao alto do \"fim\"");
                    // Painted, in the "fim"'s colour, dashed: most of its points are that colour, its side is not.
                    // Each point of it is nearer the "fim"'s colour over the map than the accent's over
                    // the map (a step's line) and than the map itself.
                    var theme = Theme.Resolve(FormField<Settings>(form, "_settings"));
                    Point a = map.OverviewScreenOf(line[0]), b = map.OverviewScreenOf(line[line.Length - 1]);
                    Func<Color, Color, int> dist = delegate(Color x, Color y) { return Math.Abs(x.R - y.R) + Math.Abs(x.G - y.G) + Math.Abs(x.B - y.B); };
                    Func<Color, Color, Color> over = delegate(Color under, Color c) { return Color.FromArgb(under.R + (c.R - under.R) * 150 / 255, under.G + (c.G - under.G) * 150 / 255, under.B + (c.B - under.B) * 150 / 255); };
                    int on = 0, samples = 0;
                    using (var pic = Picture3516(map))
                    {
                        for (int y = a.Y + 3; y <= b.Y - 4; y++)
                        {
                            samples++;
                            var side = pic.GetPixel(a.X + 9, y);
                            Color warm = over(side, theme.Warning), accent = over(side, theme.Accent);
                            Color best = side;
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                var c = pic.GetPixel(a.X + dx, y);
                                if (dist(c, warm) < dist(best, warm)) best = c;
                            }
                            if (dist(best, warm) + 30 < Math.Min(dist(best, accent), dist(best, side))) on++;
                        }
                    }
                    Assert(samples >= 8, "a sonda: a linha é curta demais para medir (" + samples + ")");
                    Assert(on * 10 >= samples * 4, "a linha até o \"fim\" não foi pintada na cor dele (" + on + " de " + samples + ")");
                });
            }
            finally { Cleanup3515(); }
        }

        // ---- S1 ----

        private static void TestReactionNameNeverEmpty3516()
        {
            // Two unnamed (old files) in different lists: two names, never "Reação 1" twice.
            var f = new Flow { Name = "Sem nome", Main = "Enel-Portal.json" };
            var first = Reaction35("", "continue");
            var bar = Reaction35("Barra", "switch");
            bar.Next = new FlowNode { Kind = "macro", Macro = "Luta do boss.json" };
            var inner = Reaction35("", "back");
            bar.Next.Reactions.Add(inner);
            f.Reactions.Add(first);
            f.Reactions.Add(bar);
            string a = f.DisplayNameOf(first), b = f.DisplayNameOf(inner);
            Assert(a != b, "duas reações sem nome se chamaram igual: " + a);
            Assert(a.StartsWith("Reação sem nome") && b.StartsWith("Reação sem nome"), "sem nome, a reação não disse que não tem nome: " + a + " / " + b);
            Equal("Barra", f.DisplayNameOf(bar), "uma reação com nome perdeu o dela");
            ResetFormState();
            Macros3515();
            f.Reactions[0].Name = ""; f.Reactions[1].Next.Reactions[0].Name = "";
            string path = FlowLibrary.Save(f, "Sem nome");
            var saved = Flow.Load(path);
            Assert(saved.Reactions[0].Name == "" && saved.Reactions[1].Next.Reactions[0].Name == "", "a sonda: o arquivo antigo não ficou com as reações sem nome");
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    OpenFlow3515(form, page, path, null);
                    var names = new List<string>();
                    foreach (var r in page.MapControl.Rows) names.Add(r.Name);
                    Assert(names.Contains(saved.DisplayNameOf(saved.Reactions[0])) && names.Contains(saved.DisplayNameOf(saved.Reactions[1].Next.Reactions[0])),
                           "o mapa não usou o nome único das sem nome: " + string.Join(" | ", names.ToArray()));
                    // A name emptied in the editor keeps the one it had.
                    string barId = saved.Reactions[1].Id;
                    OpenFlow3515(form, page, path, barId);
                    FlowsPage.EditReactionForTests = delegate(Reaction r) { var c = FlowsPage.Clone(r); c.Name = "   "; return c; };
                    CallHidden(page, "DoEditReaction"); PumpFor(30);
                    Equal("Barra", Flow.Load(path).Reactions[1].Name, "o nome apagado no editor foi salvo vazio");
                    // An old one, edited with no name: a name of its own, unique in the flow.
                    string oldId = saved.Reactions[0].Id;
                    OpenFlow3515(form, page, path, oldId);
                    FlowsPage.EditReactionForTests = delegate(Reaction r) { var c = FlowsPage.Clone(r); c.Name = ""; return c; };
                    CallHidden(page, "DoEditReaction"); PumpFor(30);
                    var after = Flow.Load(path);
                    string given = after.Reactions[0].Name;
                    Assert(!string.IsNullOrWhiteSpace(given), "a reação sem nome, editada sem nome, foi salva vazia");
                    foreach (var r in after.AllReactions()) Assert(r == after.Reactions[0] || !string.Equals(r.Name, given, StringComparison.OrdinalIgnoreCase), "o nome dado repetiu outro: " + given);
                    // A new one with its name emptied: its default.
                    string offered = null;
                    FlowsPage.EditReactionForTests = delegate(Reaction r) { offered = r.Name; var c = FlowsPage.Clone(r); c.Name = ""; return c; };
                    CallHidden(page, "DoNewReaction"); PumpFor(30);
                    Assert(!string.IsNullOrEmpty(offered), "a sonda: a nova reação não chegou ao editor com um nome");
                    var made = Flow.Load(path).AllReactions().Find(x => x.Name == offered);
                    Assert(made != null, "a nova reação com o nome apagado não ficou com o nome padrão (" + offered + ")");
                    // The ones edited or made here have names; the old one nobody touched keeps its file as it was.
                    var last = Flow.Load(path);
                    Assert(last.Reactions[1].Name == "Barra" && !string.IsNullOrWhiteSpace(last.Reactions[0].Name), "uma reação editada ficou sem nome no arquivo");
                    Equal("", last.Reactions[1].Next.Reactions[0].Name, "a reação antiga que ninguém editou foi renomeada no arquivo");
                });
            }
            finally { FlowsPage.EditReactionForTests = null; Cleanup3515(); }
            // The recording's cut, saved with the name emptied: its default.
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            var rec = ScriptRound356(3516);
            string flowPath = PortalFlow356("Portais 3516", rec);
            try
            {
                using (var v = OpenViewer356(rec, flowPath, RecordingViewer.LineTarget))
                {
                    v.GoTo(rec.ShotAt(2500));
                    v.StartCut();
                    var field = ViewerField<TextField>(v, "_name");
                    string shown = field.Text;
                    shownName3516 = shown;
                    Assert(!string.IsNullOrEmpty(shown), "a sonda: o recorte não ofereceu um nome");
                    field.Text = "";
                    v.MarksForTests.Set(Card356, null);
                    v.Recount();
                    WaitCount(v, "recorte sem nome");
                    v.Next(); PumpFor(30);
                    v.ActControl.SelectedIndex = 2; PumpFor(20);
                    string err = v.Save();
                    Assert(err == null, "salvar o recorte sem nome falhou: " + err);
                    PumpFor(40);
                    var names = new List<string>();
                    foreach (var r in Flow.Load(flowPath).AllReactions()) names.Add(r.Name);
                    Assert(names.Contains(shown), "o recorte salvo sem nome não ficou com o nome padrão (" + shown + "): " + string.Join(" | ", names.ToArray()));
                    foreach (var n in names) Assert(!string.IsNullOrWhiteSpace(n), "o recorte foi salvo sem nome");
                    v.Close();
                }
                // The one just made, edited in the recording with its name emptied: it keeps its own.
                var made = Flow.Load(flowPath).AllReactions().Find(x => x.Name == shownName3516);
                Assert(made != null, "a sonda: a reação feita na gravação não foi achada");
                var settings = new Settings();
                using (var v = Quiet<RecordingViewer>(delegate { return new RecordingViewer(Theme.Resolve(settings), settings, rec, flowPath, made.Id, 0); }))
                {
                    v.Show(); PumpFor(150);
                    var field = ViewerField<TextField>(v, "_name");
                    Equal(made.Name, field.Text, "a sonda: a edição não abriu com o nome da reação");
                    field.Text = "";
                    v.Recount();
                    WaitCount(v, "edição sem nome");
                    v.Next(); PumpFor(30);
                    v.ActControl.SelectedIndex = 2; PumpFor(20);
                    string err = v.Save();
                    Assert(err == null, "salvar a edição sem nome falhou: " + err);
                    PumpFor(40);
                    Equal(made.Name, Flow.Load(flowPath).FindReaction(made.Id).Name, "a reação editada na gravação com o nome apagado mudou de nome");
                }
            }
            finally { FreshFlows(); FreshRecordingsDir(); ResetFormState(); }
        }

        // ---- found in the review of the screens ----

        private static void TestImportIcon3516()
        {
            using (var import = IconPicture3515(Icons.Import, false))
            using (var tray = IconPicture3515(Icons.TrayIn, false))
            {
                Assert(Ink3516(import, new Rectangle(0, 0, 32, 32)) > 300, "o ícone de Importar não foi desenhado");
                Assert(IconDifference3515(import, tray) > 255 * 20, "o ícone de Importar é o da bandeja (o de Usar este macro)");
            }
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0; form.Show(); PumpFor(100);
                    var lib = PageOf(form, "biblioteca");
                    Equal(Icons.Import, PageField<IconButton>(lib, "_import").Icon, "o Importar da Biblioteca");
                    GoTo(form, "biblioteca"); PumpFor(30);
                    Assert(PageField<IconButton>(lib, "_import").Icon != PageField<IconButton>(lib, "_use").Icon, "Importar e Usar este macro com o mesmo ícone na Biblioteca");
                    var flows = (FlowsPage)PageOf(form, "fluxos");
                    Equal(Icons.Import, PageField<IconButton>(flows, "_emptyImport").Icon, "o Importar da página Fluxos sem fluxo");
                    OpenFlow3515(form, flows, path, null);
                    CallHidden(flows, "OpenFlowMenu"); PumpFor(20);
                    var menu = PageField<ContextMenuStrip>(flows, "_moreMenu");
                    var item = menu.Items["import"];
                    Assert(item != null, "o ⋯ do fluxo não tem Importar (" + MenuText3515(menu) + ")");
                    Equal(Icons.Import, (string)item.Tag.GetType().GetField("Icon", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(item.Tag), "o Importar do ⋯ do fluxo");
                    menu.Close();
                    form.Hide();
                }
            }
            finally { Cleanup3515(); }
        }

        // Red pixels of the photo stand-in still showing inside a button's rectangle.
        private static int RedIn3516(Control back, Rectangle r)
        {
            using (var b = Picture3516(back))
            {
                int n = 0;
                for (int x = r.Left + 3; x < r.Right - 3; x++)
                    for (int y = r.Top + 3; y < r.Bottom - 3; y++)
                    {
                        var c = b.GetPixel(x, y);
                        if (c.R > 200 && c.G < 70 && c.B < 70) n++;
                    }
                return n;
            }
        }

        private static void TestBareIconPlate3516()
        {
            var theme = Theme.Preset("Meia-noite");
            Func<bool, string, double> redShare = delegate(bool photo, string caption)
            {
                using (var form = new ChromeForm { ClientSize = new Size(320, 120), ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000) })
                {
                    form.ApplyChrome(theme, new Settings { BackgroundMode = photo ? "image" : "color" });
                    var back = new Panel { BackColor = Color.Red, Bounds = new Rectangle(0, 0, 300, 100) };
                    var button = new IconButton { Icon = Icons.Plus, Caption = caption, Role = ButtonRole.Ghost, CaptionFont = Fonts.Control,
                                                  Bounds = new Rectangle(10, 10, caption.Length == 0 ? 40 : 200, 32) };
                    button.ApplyTheme(theme);
                    back.Controls.Add(button);
                    form.Controls.Add(back);
                    form.Show(); PumpFor(20);   // a hidden window does not paint its children
                    double share = RedIn3516(back, button.Bounds) / (double)((button.Width - 6) * (button.Height - 6));
                    form.Hide();
                    return share;
                }
            };
            double bare = redShare(true, ""), plain = redShare(false, ""), captioned = redShare(true, "Remover proteção");
            Assert(bare < 0.03, "I14: o ícone sem legenda sobre a foto não ganhou fundo (" + Math.Round(bare * 100) + "% de foto à vista)");
            Assert(plain > 0.5, "I14: sem foto, o ícone sem legenda ganhou fundo (" + Math.Round(plain * 100) + "% de fundo à vista)");
            Assert(captioned > 0.4, "I14: o botão com legenda sobre a foto ganhou fundo (era só a sombra) (" + Math.Round(captioned * 100) + "%)");
            // On the title bar and on the map (each its own plate): not on the photo.
            ResetFormState();
            Flow flow;
            string path = BossFlowPath35(out flow);
            new Settings { BackgroundMode = "image" }.Save();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0; form.Show(); PumpFor(150);
                    var flows = (FlowsPage)PageOf(form, "fluxos");
                    OpenFlow3515(form, flows, path, null);
                    foreach (var name in new[] { "_min", "_max", "_close" })
                        Assert(!Draw.OnPhoto(PageField<IconButton>(form.Bar, name)), "I14: o " + name + " da barra de título contou como sobre a foto");
                    Assert(!Draw.OnPhoto(PageField<IconButton>(flows, "_mapExpand")), "I14: o ⤢ do mapa contou como sobre a foto");
                    // Every icon alone straight on the photo, page by page: the ones the plate is for.
                    var bareOnes = new List<string>();
                    foreach (var key in new[] { "controle", "biblioteca", "fluxos", "teclas", "aorodar", "setravar", "janela", "aparencia", "ajuda" })
                    {
                        GoTo(form, key); PumpFor(60);
                        foreach (var c in Tree(form))
                        {
                            var b = c as IconButton;
                            if (b == null || !b.Visible || b.Role != ButtonRole.Ghost || b.Caption.Length > 0 || !Draw.OnPhoto(b)) continue;
                            bareOnes.Add(key + ":" + (b.AccessibleName ?? b.Icon));
                        }
                    }
                    Console.WriteLine("    [ícones sem legenda sobre a foto] " + string.Join(" | ", bareOnes.ToArray()));
                    Assert(bareOnes.Exists(x => x.StartsWith("fluxos:")), "a sonda: a varredura não achou os ícones do cabeçalho de Fluxos");
                    form.Hide();
                }
            }
            finally { ResetFormState(); Cleanup3515(); }
        }

        private static string shownName3516;

        private static void TestReactionNameShown3516()
        {
            ResetFormState();
            Macros3515();
            var f = new Flow { Name = "Mostrado", Main = "Enel-Portal.json" };
            var first = Reaction35("", "continue");
            var bar = Reaction35("Barra", "switch");
            bar.Next = new FlowNode { Kind = "macro", Macro = "Luta do boss.json" };
            bar.Next.Reactions.Add(Reaction35("", "back"));
            f.Reactions.Add(first);
            f.Reactions.Add(bar);
            string path = FlowLibrary.Save(f, "Mostrado");
            var saved = Flow.Load(path);
            var unnamed = saved.Reactions[1].Next.Reactions[0];
            string shown = saved.DisplayNameOf(unnamed);
            Assert(shown.StartsWith("Reação sem nome ") && shown != saved.DisplayNameOf(saved.Reactions[0]), "a sonda: as sem nome não têm nomes distintos: " + shown);
            // Another reading of the same file: the same name (by its id).
            var again = Flow.Load(path);
            Equal(shown, again.DisplayNameOf(unnamed), "outra leitura do fluxo chamou a reação sem nome de outro jeito");
            // A damaged (hand-made) file's message: the same name.
            var bad = Flow.Load(path);
            var stray = bad.Reactions[1].Next.Reactions[0];
            stray.Everywhere = true;   // one of the whole flow inside a box: a damaged file
            StringContains(bad.Damage() ?? "", "\"" + bad.DisplayNameOf(stray) + "\"", "a mensagem do arquivo com defeito não disse o nome da reação sem nome");
            var rec = MakeRecordingAt(DateTime.Now.AddMinutes(-5), 3516);
            try
            {
                var settings = new Settings();
                // The Diagnóstico's heading.
                using (var form = Quiet<FlowDiagnosticForm>(delegate { return new FlowDiagnosticForm(Theme.Resolve(settings), settings, saved, unnamed.Id, null, delegate { return null; }); }))
                    Equal(shown, PageField<TextLabel>(form, "_heading").Text, "o Diagnóstico chamou a reação sem nome de outro jeito");
                // The recovery's refusal (a trigger with no name, not finished).
                var guard = Flow.Load(path);
                var trigger = guard.Reactions[0];
                var args = new object[] { guard, trigger, null };
                bool ok = (bool)typeof(MainForm).GetMethod("RecoveryBranchReady", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args);
                Assert(!ok, "a sonda: a recuperação incompleta foi aceita");
                StringContains((string)args[2], "\"" + guard.DisplayNameOf(trigger) + "\"", "a recusa da recuperação não disse o nome da reação sem nome");
                // The recording's test rows.
                using (var v = Quiet<RecordingViewer>(delegate { return new RecordingViewer(Theme.Resolve(settings), settings, rec, path, null, 0); }))
                {
                    var own = PageField<Flow>(v, "_flow").Reactions[1].Next.Reactions[0];
                    string row = (string)typeof(RecordingViewer).GetMethod("TestName", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(v, new object[] { own });
                    StringContains(row, shown, "a linha do teste na gravação não disse o nome da reação sem nome");
                }
            }
            finally { Cleanup3515(); }
        }

        private static void TestSameJson3516()
        {
            string a = "{\"Name\":\"Carta\",\"Images\":[{\"Png\":\"x\",\"X\":10,\"RefW\":640,\"RefH\":360}],\"Next\":null}";
            string reordered = "{\"Next\":null,\"Images\":[{\"RefH\":360,\"Png\":\"x\",\"X\":10,\"RefW\":640}],\"Name\":\"Carta\"}";
            Equal(CanonicalJson(a), CanonicalJson(reordered), "a mesma coisa com as chaves noutra ordem pareceu diferente");
            Assert(CanonicalJson(a) != CanonicalJson(a.Replace("\"X\":10", "\"X\":11")), "um valor diferente pareceu igual");
            Assert(CanonicalJson(a) != CanonicalJson(a.Replace("Carta", "Outra")), "um nome diferente pareceu igual");
            string two = "[{\"X\":1},{\"X\":2}]", swapped = "[{\"X\":2},{\"X\":1}]";
            Assert(CanonicalJson(two) != CanonicalJson(swapped), "a ordem de uma lista deixou de contar");
            // A real one: a flow written by the app, against itself with its keys reversed.
            var f = new Flow { Name = "Ordem", Main = "Enel-Portal.json" };
            f.Reactions.Add(Reaction35("Carta", "continue"));
            string json = Flow.NewSerializer().Serialize(f);
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 256 };
            Equal(CanonicalJson(json), CanonicalJson(ser.Serialize(Reversed3516(ser.DeserializeObject(json)))), "o fluxo com as chaves ao contrário pareceu outro");
        }

        // The same JSON value with every object's keys in reverse order.
        private static object Reversed3516(object o)
        {
            var d = o as IDictionary<string, object>;
            if (d != null)
            {
                var keys = new List<string>(d.Keys);
                keys.Reverse();
                var r = new Dictionary<string, object>();
                foreach (var k in keys) r[k] = Reversed3516(d[k]);
                return r;
            }
            var list = o as System.Collections.IList;
            if (list != null) { var r = new List<object>(); foreach (var x in list) r.Add(Reversed3516(x)); return r; }
            return o;
        }

        // ---- I4 ----

        private static readonly Regex Literal3516 = new Regex("@\"(?:[^\"]|\"\")*\"|\"(?:[^\"\\\\\\n]|\\\\.)*\"", RegexOptions.Compiled);
        private static readonly Regex Etapa3516 = new Regex(@"\betapas?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static void TestNoEtapa3516()
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            string src = null;
            for (int i = 0; i < 5 && dir != null; i++, dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "src", "FlowsPage.cs"))) { src = Path.Combine(dir.FullName, "src"); break; }
            Assert(src != null, "a sonda: não achei os fontes do app");
            int literals = 0;
            var found = new List<string>();
            foreach (var file in Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories))
            {
                string text = File.ReadAllText(file);
                foreach (Match m in Literal3516.Matches(text))
                {
                    literals++;
                    if (Etapa3516.IsMatch(m.Value)) found.Add(Path.GetFileName(file) + ": " + m.Value);
                }
            }
            Assert(literals > 2000, "a sonda: poucos textos lidos dos fontes (" + literals + ")");
            Assert(Etapa3516.IsMatch("\"Macro da etapa\"") && !Etapa3516.IsMatch("\"SetApartmentState\""), "a sonda: a busca da palavra não distingue");
            Assert(found.Count == 0, "I4: textos ainda dizem \"etapa\": " + string.Join(" | ", found.ToArray()));
        }
    }
}
