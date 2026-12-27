using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.5.16: the Biblioteca as a tree (a flow's parts under it), □ in the
    // title bar (one enlarged state for every page; since 3.5.17 the Controle
    // too), the overview's boxes as wide as their names, the line into
    // "fim", reaction names never saved empty, and map terminology. Each test
    // at its boundary.
    internal static partial class RegressionTests
    {
        private static void RegisterFixes3516Tests()
        {
            Run("3.5.16 Biblioteca: que mandar para a Lixeira não apaga é dito na hora de mandar", TestLibraryTopAndTrashNote3516);
            Run("3.5.16 □ / 3.5.17: maximizar na barra (_ □ X), duplo clique, um estado só em todas as páginas, inclusive Fluxos (o mapa fica onde estava) e Controle", TestMaximize3516);
            Run("3.5.16 □: ampliada, configurações e Ajuda centradas na largura delas, a Biblioteca maior, Fluxos inteira", TestWidePages3516);
            Run("3.5.16 S1: nome de reação nunca salvo vazio; sem nome num arquivo antigo, um nome único no fluxo", TestReactionNameNeverEmpty3516);
            Run("3.5.16 S1: a reação sem nome tem um nome só em todas as telas (Diagnóstico, recuperação, gravação, outra leitura do fluxo)", TestReactionNameShown3516);
            Run("Fluxos: mapa distingue etapa numerada, reação geral e reação desligada", TestStageVocabulary);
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
                    // No note on the page: it is in the question when the flow goes...
                    Equal("", page.MessageText, "a página já abriu com um aviso");
                    LibrarySelect(page, path); PumpFor(10);
                    var asked = Answering("Cancelar", delegate { CallHidden(page, "DoRemove"); });
                    Assert(asked != null, "mandar o fluxo para a Lixeira não perguntou");
                    StringContains(string.Join(" ", asked), "não é apagado de vez", "a pergunta do fluxo não diz que não apaga de vez");
                    Assert(File.Exists(path), "cancelar a pergunta mandou o fluxo mesmo assim");
                    // ...and when a macro a flow uses goes...
                    LibrarySelect(page, child); PumpFor(10);
                    asked = Answering("Cancelar", delegate { CallHidden(page, "DoRemove"); });
                    Assert(asked != null, "mandar o macro usado para a Lixeira não perguntou");
                    StringContains(string.Join(" ", asked), "não é apagado de vez", "a pergunta do macro usado não diz que não apaga de vez");
                    // ...and, with no question (a macro no flow uses), said when it is done.
                    LibrarySelect(page, loose); PumpFor(10);
                    Assert(Answering("Cancelar", delegate { CallHidden(page, "DoRemove"); }) == null, "a sonda: o macro solto perguntou");
                    PumpFor(20);
                    Assert(!File.Exists(loose), "a sonda: o macro solto não foi para a Lixeira");
                    StringContains(page.MessageText, "foi para a Lixeira", "depois de mandar, a página não disse que foi para a Lixeira");
                    StringContains(page.MessageText, "restaurar", "depois de mandar, a página não disse que dá para restaurar");
                    Assert(OwnVisibleState(PageField<Control>(page, "_msg")), "o aviso de que foi para a Lixeira ficou escondido");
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
                    // On Fluxos it is the same state, both ways.
                    var flows = (FlowsPage)PageOf(form, "fluxos");
                    OpenFlow3515(form, flows, path, null);
                    Assert(form.Bounds == area && max.Icon == Icons.Restore, "ampliada, a página Fluxos não ofereceu restaurar no □");
                    ClickControl(max); PumpFor(60);
                    Assert(!bar.Maximized && !Settings.Load().FlowsWide && form.Width < area.Width, "em Fluxos, o □ (voltar) não desfez o ampliado");
                    // It keeps the map's view: its zoom and the point at its centre. (The
                    // panel folded: a narrow map is another drawing, in one column.)
                    CallHidden(flows, "ToggleDetails"); PumpFor(20);
                    var map = flows.MapControl;
                    Assert(map.Overview && !map.OneColumn, "a sonda: com o painel recolhido, o mapa ficou numa coluna só");
                    ZoomTo359(map, map.CenterOfMain, 75); PumpFor(20);
                    var view = map.CaptureViewport();
                    ClickControl(max); PumpFor(60);
                    Assert(bar.Maximized && max.Icon == Icons.Restore, "o □ em Fluxos não virou restaurar");
                    var kept = map.CaptureViewport();
                    Assert(form.Width == area.Width, "a sonda: o □ em Fluxos não ampliou");
                    Assert(Math.Abs(view.Zoom - kept.Zoom) < 0.001 && Math.Abs(view.CenterX - kept.CenterX) < 1 && Math.Abs(view.CenterY - kept.CenterY) < 1,
                           "o □ em Fluxos mudou a vista do mapa (centro " + Math.Round(view.CenterX) + "," + Math.Round(view.CenterY) + " → " + Math.Round(kept.CenterX) + "," + Math.Round(kept.CenterY) + ")");
                    ClickControl(max); PumpFor(60);
                    Assert(!bar.Maximized && max.Icon == Icons.Maximize, "o □ (voltar) em Fluxos não virou maximizar");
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
                    Assert(PageInt3516(library, "Inner") <= library.LogicalToDeviceUnits(1280), "ampliada, a Biblioteca passou da largura dela");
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
                    AddLive36(page); PumpFor(30);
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
                    // It does not click: its new photo is all there is to save.
                    Assert(v.CanNext, "a sonda: a foto da edição não pôde ser usada: " + v.VerdictText);
                    v.Next(); PumpFor(40);
                    Equal(made.Id, v.SavedReactionId, "a edição sem nome não foi salva");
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
                    // With a flow open: at the foot of the list of flows, under the title.
                    OpenFlow3515(form, flows, path, null);
                    CallHidden(flows, "OpenFlowList"); PumpFor(20);
                    var picker = PageField<MacroPicker>(flows, "_picker");
                    Assert(picker.Visible && picker.ManageLabel == "Importar um fluxo…", "a lista dos fluxos não tem Importar (" + picker.ManageLabel + ")");
                    Equal(Icons.Import, picker.ManageIcon, "o Importar da lista dos fluxos");
                    picker.Close();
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
            double bare = redShare(true, ""), plain = redShare(false, ""), captioned = redShare(true, "Tirar a proteção");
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
                    Assert(!Draw.OnPhoto(PageField<IconButton>(flows, "_undoFlow")), "I14: o Desfazer do mapa contou como sobre a foto");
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

        // 3.5.26 distinguishes numbered stages from reactions outside the main line.
        private static void TestStageVocabulary()
        {
            var row = new MapRow { Step = 2, Name = "Chefe" };
            Equal("Etapa 2 · Chefe", FlowMap.RowLabel(row), "uma etapa numerada perdeu a posição no mapa");
            row.Step = 0;
            row.Global = true;
            Equal("Reação · Chefe · geral", FlowMap.RowLabel(row), "uma reação geral sem número foi anunciada como etapa");
            row.Off = true;
            Equal("Reação · Chefe · desligada", FlowMap.RowLabel(row), "a reação suspensa foi anunciada como disponível");
            using (var map = new FlowMap())
            {
                StringContains(map.AccessibleDescription, "Ctrl+L", "atalho ausente da descrição do mapa");
                StringContains(map.AccessibleDescription, "listar todas as etapas", "a lista perdeu a terminologia do mapa");
            }
        }
    }
}
