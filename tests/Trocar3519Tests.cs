using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.5.19: Trocar organised as the Biblioteca: a flow holds its macros
    // (shut until its › opens it), the rest stay on top in the order they
    // went into a slot. The real MainForm, hidden; nothing starts a macro,
    // records, sends game input or moves the physical cursor.
    internal static partial class RegressionTests
    {
        private static void RegisterTrocar3519Tests()
        {
            Run("3.5.19 Trocar: os macros de um fluxo ficam dentro dele, fechado, e os soltos em cima; o › abre com o principal primeiro e um macro de dentro vai sozinho para a vaga", TestTrocarGroups3519);
            Run("3.5.19 Trocar: o nome do fluxo põe o fluxo na vaga e o › só abre e fecha; → abre, ← fecha e, de um macro de dentro, volta ao fluxo", TestTrocarFlowRow3519);
            Run("3.5.19 Trocar: a ordem é a do que entrou na vaga por último, com o da vaga primeiro; macro de fluxo usado na vaga não volta para cima depois", TestTrocarRecentOrder3519);
            Run("3.5.19 Ordem de uso: settings antigo começa pelo que as vagas lembram; fora de Macros, repetido e excesso saem calados; renomear e Lixeira mantêm o lugar", TestRecentSettings3519);
            Run("3.5.19 Ordem de uso: só conta a vaga que mudou; reabrir, rodar o fluxo pela página e esperar um macro novo para o fluxo não contam", TestRecentOnlyChanges3519);
            Run("3.5.19 Trocar: 'Também mostrar em Macros' e o macro da vaga ficam em cima também; fluxo cinza (principal na outra vaga) ainda abre e não entra", TestTrocarAlsoOnTop3519);
            Run("3.5.19 Trocar: fluxo ainda sem principal guarda os macros dele (gravados lá também) e só abre; fluxo na Lixeira não guarda nada", TestTrocarDraftFlow3519);
            Run("3.5.19 Lista: abrir um fluxo cresce até 5 linhas dentro da área, para cima quando abriu em cima; fechar volta; os macros dele aparecem com o fluxo", TestPickerGrowth3519);
            Run("3.5.19 Trocar: abrir um fluxo enquanto a lista ainda desenrola termina de desenrolar e cresce do tamanho certo", TestTrocarToggleWhileUnrolling3519);
            Run("3.5.19 Página Fluxos: a lista do macro da reação abre com este fluxo aberto em cima, o outro fluxo só abre, e Seus fluxos não muda", TestFlowsPageGroups3519);
            Run("3.5.19 Avançado, gravação e captura: a lista do macro da reação abre com o fluxo dela aberto, e o Depois também", TestReactionWindowsGroup3519);
            Run("3.5.19 Trazer de outra versão: a ordem de uso vem com os nomes daqui, e o que não veio sai sem virar falha", TestImportRecent3519);
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MT_TROCAR_3519_QA")))
                Run("3.5.19 QA: capturas da lista agrupada (Trocar fechado e aberto, página Fluxos)", TestTrocarPictures3519);
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MT_TROCAR_3519_REAL")))
                Run("3.5.19 QA: Trocar com a cópia de uma biblioteca de verdade (lista e fotos)", TestTrocarRealCopy3519);
        }

        private sealed class Fixture3519
        {
            public string Antigo, Novo, Principal, Um, Dois, FlowPath;
        }

        // Two loose macros (older files) and a flow whose three macros are the
        // newest files, as in the report: recorded for the flow, they pushed
        // the one in daily use down.
        private static void WithFixture3519(Action<Fixture3519> test)
        {
            ResetFormState();
            FreshFlows();
            byte[] catalog = File.Exists(AutomationCatalog.FilePath) ? File.ReadAllBytes(AutomationCatalog.FilePath) : null;
            if (catalog != null) File.Delete(AutomationCatalog.FilePath);
            var fx = new Fixture3519();
            try
            {
                var now = DateTime.Now;
                fx.Antigo = Saved3519("Solto3519 Antigo", now.AddDays(-3));
                fx.Novo = Saved3519("Solto3519 Novo", now.AddDays(-2));
                fx.Principal = Saved3519("Principal3519", now.AddHours(-1));
                fx.Um = Saved3519("Reacao3519 Um", now.AddMinutes(-30));
                fx.Dois = Saved3519("Reacao3519 Dois", now.AddMinutes(-10));
                var flow = new Flow { Name = "Fluxo3519", Main = "Principal3519.json" };
                flow.Reactions.Add(new Reaction { Name = "Tela um", Act = "macro", Macro = "Reacao3519 Um.json", Then = "continue" });
                flow.Reactions.Add(new Reaction { Name = "Tela dois", Act = "macro", Macro = "Reacao3519 Dois.json", Then = "continue" });
                fx.FlowPath = FlowLibrary.Save(flow, "Fluxo3519");
                test(fx);
            }
            finally
            {
                FreshFlows();
                DeleteMacros("Solto3519", "Principal3519", "Reacao3519", "Outro3519", "Rascunho3519", "Emu3519");
                ResetFormState();
                if (catalog == null) { if (File.Exists(AutomationCatalog.FilePath)) File.Delete(AutomationCatalog.FilePath); }
                else File.WriteAllBytes(AutomationCatalog.FilePath, catalog);
            }
        }

        private static string Saved3519(string name, DateTime when)
        {
            string path = SaveMacro(ClientMacro(name, 3), name);
            File.SetLastWriteTime(path, when);
            return path;
        }

        private static Settings Desktop3519()
        {
            return new Settings { RailMode = "icons", Target = "desktop", AlwaysOnTop = false, DrawerOpen = false, OpenMode = "last" };
        }

        private static void WithTrocar3519(Settings settings, Action<MainForm> test)
        {
            Assert(settings.Save(), "não consegui preparar as configurações do teste: " + Settings.LastSaveError);
            using (var form = new MainForm())
            {
                form.Opacity = 0;
                form.Show();
                PumpFor(100);
                test(form);
                form.Hide();
            }
        }

        private static MacroPicker OpenTrocar3519(MainForm form)
        {
            InvokeForm(form, "OpenPicker", new Type[0]);
            PumpFor(30);
            var picker = FormField<MacroPicker>(form, "picker");
            Assert(picker.Visible, "Trocar não abriu a lista");
            return picker;
        }

        private static string Rows3519(MacroPicker picker) { return string.Join(" | ", picker.ShownForTests.ToArray()); }

        // The keyboard to the row named so (a flow too, even a grey one).
        private static void CursorTo3519(MacroPicker picker, string name)
        {
            Key(picker, Keys.Home, false);
            for (int i = 0; i < 120 && picker.KeyboardItem != name; i++) Key(picker, Keys.Down, false);
            Equal(name, picker.KeyboardItem, "o teclado não chegou a " + name + ": " + Rows3519(picker));
        }

        private static Point Middle3519(Rectangle r) { return new Point(r.X + r.Width / 2, r.Y + r.Height / 2); }

        // On a row, where the name is: never on a flow's ›.
        private static Point OnName3519(MacroPicker picker, Rectangle row) { return new Point(row.X + Dp.Of(picker, 60), row.Y + row.Height / 2); }

        private static void Load3519(MainForm form, string path)
        {
            InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
            PumpFor(20);
            Equal(path, SelectedPath(form), "o macro não foi para a vaga");
        }

        private static string Files3519(IEnumerable<string> paths)
        {
            var names = new List<string>();
            if (paths != null) foreach (var p in paths) names.Add(Path.GetFileName(p));
            return string.Join("|", names.ToArray());
        }

        private static List<string> Strings3519(object value)
        {
            var list = new List<string>();
            var items = value as IEnumerable;
            if (items != null && !(value is string)) foreach (var item in items) list.Add(item as string);
            return list;
        }

        private static string ReactionId3519(string flowPath, int index) { return Flow.Load(flowPath).Reactions[index].Id; }

        // ---------------- Trocar ----------------

        private static void TestTrocarGroups3519()
        {
            WithFixture3519(delegate(Fixture3519 fx)
            {
                WithTrocar3519(Desktop3519(), delegate(MainForm form)
                {
                    var picker = OpenTrocar3519(form);
                    var main = FormField<Control>(form, "pnlMain");
                    Assert(!picker.Room.IsEmpty && main.ClientRectangle.Contains(picker.Room) && picker.Room.Contains(picker.Bounds),
                           "a área onde a lista cresce não é a parte visível do Controle: " + picker.Room + " (lista " + picker.Bounds + ", miolo " + main.ClientRectangle + ")");
                    var shown = picker.ShownForTests;
                    string rows = Rows3519(picker);
                    int novo = shown.IndexOf("Solto3519 Novo"), antigo = shown.IndexOf("Solto3519 Antigo"), flow = shown.IndexOf("Fluxo3519 ›");
                    Assert(novo >= 0 && antigo >= 0, "os macros soltos não ficaram em cima: " + rows);
                    Assert(flow > Math.Max(novo, antigo), "o fluxo não veio fechado depois dos macros: " + rows);
                    foreach (var inside in new[] { "Principal3519", "Reacao3519 Um", "Reacao3519 Dois" })
                        Assert(!shown.Exists(x => x.TrimStart().StartsWith(inside)), "o macro " + inside + " do fluxo ficou solto na lista: " + rows);
                    Equal("Jogo de teste · fluxo · 3 macros · hoje", picker.SubForTests(flow), "a linha do fluxo não diz quantos macros ele guarda");

                    // The ›: it opens, nothing chosen; the main first, then the
                    // reactions' macros in the flow's order.
                    CursorTo3519(picker, "Fluxo3519");
                    var zone = picker.ToggleZoneForTests("Fluxo3519");
                    Assert(!zone.IsEmpty, "o › do fluxo não está na tela: " + Rows3519(picker));
                    MouseDown3518(picker, Middle3519(zone));
                    PumpFor(20);
                    Assert(picker.Visible, "o › escolheu o fluxo em vez de abrir");
                    shown = picker.ShownForTests;
                    rows = Rows3519(picker);
                    flow = shown.IndexOf("Fluxo3519 ⌄");
                    Assert(flow >= 0 && flow + 3 < shown.Count, "o › não abriu o fluxo: " + rows);
                    Equal("  Principal3519 [principal]", shown[flow + 1], "o principal não veio primeiro dentro do fluxo: " + rows);
                    Equal("  Reacao3519 Um", shown[flow + 2], "os macros das reações não vieram na ordem do fluxo: " + rows);
                    Equal("  Reacao3519 Dois", shown[flow + 3], "os macros das reações não vieram na ordem do fluxo: " + rows);
                    Assert(!picker.RowBoundsForTests("Fluxo3519", false).IsEmpty && !picker.RowBoundsForTests("Reacao3519 Dois", true).IsEmpty,
                           "aberto, o fluxo e os macros dele não ficaram à vista juntos");

                    // One of its macros goes into the slot alone.
                    var part = picker.RowBoundsForTests("Reacao3519 Um", true);
                    MouseDown3518(picker, OnName3519(picker, part));
                    PumpFor(30);
                    Assert(!picker.Visible, "escolher um macro de dentro do fluxo não fechou a lista");
                    Equal(fx.Um, SelectedPath(form), "o macro de dentro do fluxo não foi para a vaga");
                    Assert(!SlotHasFlow(Slot(form, 0)), "o macro de dentro do fluxo foi para a vaga como fluxo");
                });
            });
        }

        private static void TestTrocarFlowRow3519()
        {
            WithFixture3519(delegate(Fixture3519 fx)
            {
                WithTrocar3519(Desktop3519(), delegate(MainForm form)
                {
                    // The flow's name: the whole flow into the slot, as before.
                    var picker = OpenTrocar3519(form);
                    CursorTo3519(picker, "Fluxo3519");
                    MouseDown3518(picker, OnName3519(picker, picker.RowBoundsForTests("Fluxo3519", false)));
                    PumpFor(40);
                    Assert(!picker.Visible, "o clique no nome do fluxo não escolheu");
                    Assert(SlotHasFlow(Slot(form, 0)) && string.Equals(fx.FlowPath, SlotString(Slot(form, 0), "FlowPath"), StringComparison.OrdinalIgnoreCase),
                           "o nome do fluxo não pôs o fluxo na vaga");

                    // Reopened: the slot's flow on top; the keys.
                    picker = OpenTrocar3519(form);
                    Equal("Fluxo3519 ›", picker.ShownForTests[0], "o fluxo da vaga não veio no alto: " + Rows3519(picker));
                    Key(picker, Keys.Down, false);
                    Equal("Fluxo3519", picker.KeyboardItem, "o primeiro ↓ não parou no fluxo da vaga");
                    Key(picker, Keys.Right, false);
                    Equal("  Principal3519 [principal]", picker.ShownForTests[1], "→ não abriu o fluxo: " + Rows3519(picker));
                    Equal("Fluxo3519", picker.KeyboardItem, "→ tirou o cursor do fluxo");
                    Key(picker, Keys.Down, false);
                    Equal("Principal3519", picker.KeyboardItem, "↓ não entrou nos macros do fluxo aberto");
                    Key(picker, Keys.Left, false);
                    Equal("Fluxo3519", picker.KeyboardItem, "← num macro de dentro não voltou ao fluxo");
                    Assert(picker.ShownForTests.Contains("Fluxo3519 ⌄"), "← num macro de dentro fechou o fluxo");
                    Key(picker, Keys.Left, false);
                    Assert(picker.ShownForTests.Contains("Fluxo3519 ›") && !picker.ShownForTests.Exists(x => x.StartsWith("  ")),
                           "← no fluxo aberto não fechou: " + Rows3519(picker));
                    Equal("Fluxo3519", picker.KeyboardItem, "fechar tirou o cursor do fluxo");

                    // The › with the mouse: open, shut, nothing chosen.
                    MouseDown3518(picker, Middle3519(picker.ToggleZoneForTests("Fluxo3519")));
                    PumpFor(20);
                    Assert(picker.Visible && picker.ShownForTests.Contains("Fluxo3519 ⌄"), "o › não abriu");
                    MouseDown3518(picker, Middle3519(picker.ToggleZoneForTests("Fluxo3519")));
                    PumpFor(20);
                    Assert(picker.Visible && picker.ShownForTests.Contains("Fluxo3519 ›"), "o › não fechou");
                    Assert(SlotHasFlow(Slot(form, 0)), "abrir e fechar mudou a vaga");

                    // Enter on a macro inside: that macro alone, out of the flow.
                    Key(picker, Keys.Right, false);
                    Key(picker, Keys.Down, false);
                    Key(picker, Keys.Down, false);
                    Equal("Reacao3519 Um", picker.KeyboardItem, "o teclado não chegou ao segundo macro do fluxo");
                    Key(picker, Keys.Enter, false);
                    PumpFor(30);
                    Assert(!picker.Visible, "Enter num macro de dentro não fechou a lista");
                    Assert(!SlotHasFlow(Slot(form, 0)), "Enter num macro de dentro deixou o fluxo na vaga");
                    Equal(fx.Um, SelectedPath(form), "Enter num macro de dentro não o pôs na vaga");

                    // Enter on the flow itself: the flow, as the click on its name.
                    picker = OpenTrocar3519(form);
                    CursorTo3519(picker, "Fluxo3519");
                    Key(picker, Keys.Enter, false);
                    PumpFor(30);
                    Assert(!picker.Visible && SlotHasFlow(Slot(form, 0)), "Enter no fluxo não o pôs na vaga");
                });
            });
        }

        private static void TestTrocarRecentOrder3519()
        {
            WithFixture3519(delegate(Fixture3519 fx)
            {
                // The newest file of all, never put in a slot: by date it would
                // lead; by use it comes after every macro used.
                Saved3519("Solto3519 Recente", DateTime.Now);
                WithTrocar3519(Desktop3519(), delegate(MainForm form)
                {
                    var settings = FormField<Settings>(form, "_settings");
                    Assert(settings.RecentMacros != null && settings.RecentMacros.Count == 0,
                           "sem nada nas vagas, a ordem de uso não começou vazia: " + Files3519(settings.RecentMacros));
                    var picker = OpenTrocar3519(form);
                    var shown = picker.ShownForTests;
                    Assert(shown.IndexOf("Solto3519 Recente") < shown.IndexOf("Solto3519 Novo") && shown.IndexOf("Solto3519 Novo") < shown.IndexOf("Solto3519 Antigo"),
                           "sem uso, os arquivos mais novos não vieram antes: " + Rows3519(picker));
                    picker.Close();

                    Load3519(form, fx.Antigo);
                    Load3519(form, fx.Novo);
                    Load3519(form, fx.Antigo);
                    Equal("Solto3519 Antigo.json|Solto3519 Novo.json", Files3519(settings.RecentMacros), "a ordem de uso não seguiu o que entrou na vaga");
                    picker = OpenTrocar3519(form);
                    shown = picker.ShownForTests;
                    Equal("Solto3519 Antigo", shown[0], "o macro da vaga não veio primeiro: " + Rows3519(picker));
                    Equal("Solto3519 Novo", shown[1], "o usado antes não veio à frente do nunca usado (de arquivo mais novo): " + Rows3519(picker));
                    Equal("Solto3519 Recente", shown[2], "o nunca usado não veio depois dos usados: " + Rows3519(picker));
                    picker.Close();

                    // A flow's macro in the slot: on top while it is there...
                    Load3519(form, fx.Dois);
                    picker = OpenTrocar3519(form);
                    Equal("Reacao3519 Dois", picker.ShownForTests[0], "o macro do fluxo na vaga não veio em cima: " + Rows3519(picker));
                    picker.Close();
                    // ...and back inside its flow once something else goes there.
                    Load3519(form, fx.Novo);
                    picker = OpenTrocar3519(form);
                    shown = picker.ShownForTests;
                    Assert(!shown.Contains("Reacao3519 Dois"), "o macro do fluxo, usado na vaga antes, voltou para cima depois de trocado: " + Rows3519(picker));
                    Equal("Solto3519 Novo", shown[0], "o da vaga não veio primeiro: " + Rows3519(picker));
                    Equal("Solto3519 Antigo", shown[1], "a ordem de uso se perdeu (o usado veio depois do nunca usado): " + Rows3519(picker));
                    Equal("Solto3519 Recente", shown[2], "o nunca usado passou à frente: " + Rows3519(picker));
                    picker.Close();

                    // Saved inside Macros (never absolute) and read back in order.
                    var stored = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(Settings.FilePath));
                    var items = Strings3519(stored["RecentMacros"]);
                    Assert(items.Count == 3 && items.TrueForAll(x => !Path.IsPathRooted(x) && x.StartsWith("Macros\\", StringComparison.OrdinalIgnoreCase)),
                           "a ordem de uso não foi gravada como as vagas (Macros\\...): " + string.Join(", ", items.ToArray()));
                    var loaded = Settings.Load();
                    Equal("Solto3519 Novo.json|Reacao3519 Dois.json|Solto3519 Antigo.json", Files3519(loaded.RecentMacros), "a ordem de uso não voltou ao reabrir");
                    Equal(fx.Novo, loaded.RecentMacros[0], "a ordem de uso voltou com outro caminho");

                    // Renamed with the Biblioteca's own calls: the same place,
                    // under the new name (a macro, then a flow).
                    string renamed = MacroLibrary.Rename(fx.Antigo, "Solto3519 Renomeado");
                    Assert(!string.IsNullOrEmpty(renamed), "não renomeou o macro: " + MacroLibrary.LastError);
                    ((IPageHost)form).LibraryMoved(fx.Antigo, renamed);
                    Equal("Solto3519 Novo.json|Reacao3519 Dois.json|Solto3519 Renomeado.json", Files3519(settings.RecentMacros),
                          "renomear o macro pela Biblioteca tirou o lugar dele na ordem");
                    string why;
                    Assert(form.LoadFlowIntoSelected(fx.FlowPath, out why), "o fluxo não entrou na vaga: " + why);
                    Load3519(form, fx.Novo);
                    Equal("Fluxo3519.json", string.Join("|", settings.RecentFlows.ToArray()), "o fluxo posto na vaga não entrou na ordem");
                    string flowRenamed = FlowLibrary.Rename(fx.FlowPath, "Fluxo3519 Renomeado");
                    Assert(!string.IsNullOrEmpty(flowRenamed), "não renomeou o fluxo: " + FlowLibrary.LastError);
                    ((IPageHost)form).FlowMoved(fx.FlowPath, flowRenamed);
                    Equal("Fluxo3519 Renomeado.json", string.Join("|", settings.RecentFlows.ToArray()), "renomear o fluxo tirou o lugar dele na ordem");
                    Equal("Solto3519 Novo.json|Reacao3519 Dois.json|Solto3519 Renomeado.json", Files3519(settings.RecentMacros),
                          "renomear o fluxo mexeu na ordem dos macros");
                });
            });
        }

        private static void TestRecentSettings3519()
        {
            ResetFormState();
            var ser = new JavaScriptSerializer();
            try
            {
                // An older file: no order of use. It starts from the slots (the
                // chosen one first) and what each mode remembers.
                File.WriteAllText(Settings.FilePath, ser.Serialize(new Dictionary<string, object>
                {
                    { "Slot1Path", "Macros\\A3519.json" }, { "Slot2Path", "Macros\\B3519.json" }, { "TwoSlots", true }, { "SelectedSlot", 1 },
                    { "Slot1Pc", "Macros\\C3519.json" }, { "Slot1Emu", "Macros\\A3519.json" }, { "LastMacroPath", "D:\\fora\\macro.json" },
                    { "Slot1Flow", "" }, { "Slot2Flow", "F3519.json" }, { "PreparedFlow", "G3519.json" }
                }));
                var s = Settings.Load();
                Equal("B3519.json|A3519.json|C3519.json", Files3519(s.RecentMacros), "o settings antigo não começou pelas vagas (a escolhida primeiro)");
                Equal("F3519.json|G3519.json", string.Join("|", s.RecentFlows.ToArray()), "os fluxos não começaram pelas vagas e o preparado");

                // A newer file: only what is inside Macros, once each, at most 30,
                // dropped without a warning (it is only an order).
                var macros = new List<string> { "Macros\\A3519.json", "..\\fora3519.json", "C:\\Windows\\win.ini", "Macros\\A3519.json", "Macros\\sub\\x3519.json", "Macros\\sem3519" };
                for (int i = 0; i < 40; i++) macros.Add("Macros\\N3519 " + i + ".json");
                File.WriteAllText(Settings.FilePath, ser.Serialize(new Dictionary<string, object>
                {
                    { "RecentMacros", macros }, { "RecentFlows", new[] { "F3519.json", "a\\b.json", "..\\c.json", "F3519.json", "sem" } }
                }));
                s = Settings.Load();
                Equal(Settings.RecentMax, s.RecentMacros.Count, "a ordem de uso não parou em " + Settings.RecentMax);
                Equal("A3519.json", Path.GetFileName(s.RecentMacros[0]), "o primeiro da ordem mudou");
                Assert(s.RecentMacros.TrueForAll(p => string.Equals(Path.GetDirectoryName(p), Path.GetFullPath(MacroLibrary.Dir), StringComparison.OrdinalIgnoreCase)),
                       "um caminho fora de Macros ficou na ordem de uso: " + string.Join(", ", s.RecentMacros.ToArray()));
                Equal(1, s.RecentMacros.FindAll(p => p.EndsWith("\\A3519.json", StringComparison.OrdinalIgnoreCase)).Count, "um macro repetido ficou duas vezes");
                Equal("F3519.json", string.Join("|", s.RecentFlows.ToArray()), "fluxo inválido ou repetido ficou na ordem");
                Assert(string.IsNullOrEmpty(Settings.LoadWarning), "a ordem de uso estranha virou aviso de configurações: " + Settings.LoadWarning);

                // A use goes first, once; renamed, the same place; to the
                // Lixeira, the place is kept for Restaurar.
                string a = s.RecentMacros[0], b = s.RecentMacros[1];
                s.NoteMacroUse(b);
                Equal(b, s.RecentMacros[0], "o uso não foi para o alto");
                Equal(a, s.RecentMacros[1], "o uso não tirou o mesmo macro do lugar antigo");
                Equal(Settings.RecentMax, s.RecentMacros.Count, "o uso repetiu um macro ou passou do limite");
                string a2 = Path.Combine(MacroLibrary.Dir, "A3519 novo.json");
                s.RecentMacroMoved(a, a2);
                Equal(a2, s.RecentMacros[1], "renomear tirou o macro do lugar");
                s.RecentMacroMoved(b, null);
                Equal(b, s.RecentMacros[0], "mandar para a Lixeira apagou o lugar");
                s.NoteFlowUse("Outro3519.json");
                Equal("Outro3519.json", s.RecentFlows[0], "o fluxo usado não foi para o alto");
                s.NoteFlowUse("..\\x.json");
                Equal("Outro3519.json", s.RecentFlows[0], "um nome de fluxo inválido entrou na ordem");
                s.RecentFlowMoved("Outro3519.json", "Renomeado3519.json");
                Equal("Renomeado3519.json|F3519.json", string.Join("|", s.RecentFlows.ToArray()), "renomear o fluxo tirou o lugar");

                // Saved as the slots are: inside Macros, never absolute.
                Assert(s.Save(), "não salvou: " + Settings.LastSaveError);
                var stored = Strings3519(ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(Settings.FilePath))["RecentMacros"]);
                Assert(stored.Count == Settings.RecentMax && stored.TrueForAll(x => !Path.IsPathRooted(x) && x.StartsWith("Macros\\", StringComparison.OrdinalIgnoreCase)),
                       "a ordem de uso não foi gravada como as vagas: " + string.Join(", ", stored.ToArray()));
            }
            finally { ResetFormState(); }
        }

        private static void TestRecentOnlyChanges3519()
        {
            WithFixture3519(delegate(Fixture3519 fx)
            {
                var settings = Desktop3519();
                settings.Slot1Path = fx.Antigo;
                settings.RecentMacros = new List<string> { fx.Novo };
                settings.RecentFlows = new List<string>();
                WithTrocar3519(settings, delegate(MainForm form)
                {
                    var s = FormField<Settings>(form, "_settings");
                    Equal(fx.Antigo, SelectedPath(form), "a vaga não abriu com o macro salvo");
                    Equal("Solto3519 Novo.json", Files3519(s.RecentMacros), "abrir o app contou o macro que já estava na vaga");
                    // What the slot holds leads even when another went in last.
                    var picker = OpenTrocar3519(form);
                    Equal("Solto3519 Antigo|Solto3519 Novo", string.Join("|", picker.ShownForTests.GetRange(0, 2).ToArray()),
                          "o macro da vaga não veio primeiro quando outro foi o último usado: " + Rows3519(picker));
                    picker.Close();
                    InvokeForm(form, "PersistSlots", new Type[0]);
                    Equal("Solto3519 Novo.json", Files3519(s.RecentMacros), "salvar as vagas sem mudança contou um uso");

                    // The flow run from its page (Rodar, Ensaiar, Gravar rodada)
                    // is a session of its own: the slot stays as it was.
                    var prepare = typeof(MainForm).GetMethod("PrepareFlowSession", Hidden);
                    var args = new object[] { fx.FlowPath, -1, null };
                    Assert((bool)prepare.Invoke(form, args), "o fluxo não preparou a sessão: " + args[2]);
                    InvokeForm(form, "PersistSlots", new Type[0]);
                    Assert(s.RecentFlows.Count == 0 && Files3519(s.RecentMacros) == "Solto3519 Novo.json",
                           "rodar o fluxo pela página contou como posto na vaga: " + Files3519(s.RecentMacros) + " / " + string.Join("|", s.RecentFlows.ToArray()));
                    InvokeForm(form, "ReturnFlowSession", new[] { typeof(bool) }, true);
                    Equal(fx.Antigo, SelectedPath(form), "a sessão não devolveu a vaga");

                    // A macro recorded for the flow waits in the slot: lent, not used.
                    var target = new FlowRecordTarget { FlowPath = fx.FlowPath, FlowName = "Fluxo3519", Part = "act", ReactionId = ReactionId3519(fx.FlowPath, 0), What = "Tela um", Desktop = true };
                    string why;
                    Assert(((IPageHost)form).RecordForFlow(target, out why), "a gravação para o fluxo não começou a esperar: " + why);
                    Assert(form.FlowRecordActive, "a vaga não ficou esperando o macro novo do fluxo");
                    Equal("Solto3519 Novo.json", Files3519(s.RecentMacros), "esperar um macro novo para o fluxo contou um uso");
                    Assert((bool)InvokeForm(form, "GiveUpFlowRecord", new[] { typeof(int) }, 0), "não desistiu da espera");
                    Equal(fx.Antigo, SelectedPath(form), "desistir não devolveu a vaga");
                    Equal("Solto3519 Novo.json", Files3519(s.RecentMacros), "desistir da espera contou um uso");
                    Assert(s.RecentFlows.Count == 0, "a espera do fluxo entrou na ordem dos fluxos");

                    // What counts: putting something there.
                    Load3519(form, fx.Novo);
                    Load3519(form, fx.Antigo);
                    Equal("Solto3519 Antigo.json|Solto3519 Novo.json", Files3519(s.RecentMacros), "pôr na vaga não contou");
                    string flowWhy;
                    Assert(form.LoadFlowIntoSelected(fx.FlowPath, out flowWhy), "o fluxo não entrou na vaga: " + flowWhy);
                    Equal("Fluxo3519.json", string.Join("|", s.RecentFlows.ToArray()), "o fluxo posto na vaga não entrou na ordem dos fluxos");
                    Equal("Solto3519 Antigo.json|Solto3519 Novo.json", Files3519(s.RecentMacros), "o principal do fluxo contou como macro solto");
                });
            });
        }

        private static void TestTrocarAlsoOnTop3519()
        {
            WithFixture3519(delegate(Fixture3519 fx)
            {
                // Recorded inside the flow (organised there); one of them also
                // shown in Macros, by choice in the Biblioteca.
                Assert(AutomationCatalog.MarkCreatedForFlow(fx.Um, fx.FlowPath), "não organizou o macro no fluxo: " + AutomationCatalog.LastError);
                Assert(AutomationCatalog.SetVisibleInMacros(fx.Um, true), "não mostrou o macro em Macros: " + AutomationCatalog.LastError);
                Assert(AutomationCatalog.MarkCreatedForFlow(fx.Dois, fx.FlowPath), "não organizou o macro no fluxo: " + AutomationCatalog.LastError);
                var settings = Desktop3519();
                settings.Slot1Path = fx.Principal;
                WithTrocar3519(settings, delegate(MainForm form)
                {
                    var picker = OpenTrocar3519(form);
                    var shown = picker.ShownForTests;
                    Equal("Principal3519", shown[0], "o macro da vaga, que o fluxo usa, não ficou em cima: " + Rows3519(picker));
                    Assert(shown.Contains("Reacao3519 Um"), "'Também mostrar em Macros' não deixou o macro em cima: " + Rows3519(picker));
                    Assert(!shown.Contains("Reacao3519 Dois"), "um macro organizado no fluxo ficou solto: " + Rows3519(picker));
                    CursorTo3519(picker, "Fluxo3519");
                    Key(picker, Keys.Right, false);
                    shown = picker.ShownForTests;
                    int flow = shown.IndexOf("Fluxo3519 ⌄");
                    Assert(flow >= 0 && flow + 3 < shown.Count, "o fluxo não abriu: " + Rows3519(picker));
                    Equal("  Principal3519 [principal]|  Reacao3519 Um|  Reacao3519 Dois", string.Join("|", shown.GetRange(flow + 1, 3).ToArray()),
                          "dentro do fluxo faltou um dos macros que também estão em cima");
                    picker.Close();
                });

                // Two slots: the second's list is the emulator's. The flow whose
                // main is in the first is grey, yet it opens (its macro greyed
                // too), with a click anywhere or Enter, and never goes in.
                var two = Desktop3519();
                two.TwoSlots = true;
                two.Slot1Path = fx.Principal;
                two.SelectedSlot = 1;
                // A PC flow that also runs that macro, in a reaction: a flow that
                // goes in a PC slot, so nothing of this emulator list.
                var also = new Flow { Name = "Outro3519", Main = "Solto3519 Novo.json" };
                also.Reactions.Add(new Reaction { Name = "Tela", Act = "macro", Macro = "Principal3519.json", Then = "continue" });
                FlowLibrary.Save(also, "Outro3519");
                WithTrocar3519(two, delegate(MainForm form)
                {
                    Equal(1, FormField<int>(form, "_sel"), "a 2ª vaga não abriu escolhida");
                    var picker = OpenTrocar3519(form);
                    Assert(picker.ShownForTests.Contains("Fluxo3519 › (cinza)"), "o fluxo do principal da outra vaga não ficou cinza: " + Rows3519(picker));
                    Assert(!picker.ShownForTests.Exists(x => x.StartsWith("Outro3519")), "um fluxo do PC apareceu na lista do emulador: " + Rows3519(picker));
                    CursorTo3519(picker, "Fluxo3519");
                    MouseDown3518(picker, OnName3519(picker, picker.RowBoundsForTests("Fluxo3519", false)));
                    PumpFor(20);
                    Assert(picker.Visible, "o clique no fluxo cinza fechou a lista");
                    var shown = picker.ShownForTests;
                    Assert(shown.Contains("Fluxo3519 ⌄ (cinza)") && shown.Contains("  Principal3519 [principal] (cinza)"),
                           "o clique no fluxo cinza não o abriu: " + Rows3519(picker));
                    Key(picker, Keys.Enter, false);
                    Assert(picker.Visible && picker.ShownForTests.Contains("Fluxo3519 › (cinza)"), "Enter no fluxo cinza não o fechou: " + Rows3519(picker));
                    Assert(!SlotHasFlow(Slot(form, 1)) && string.IsNullOrEmpty(SlotString(Slot(form, 1), "Path")), "o fluxo cinza entrou na vaga");
                    picker.Close();
                });
            });
        }

        private static void TestTrocarDraftFlow3519()
        {
            WithFixture3519(delegate(Fixture3519 fx)
            {
                // A flow still without its main, whose macros were recorded
                // from it (organised there in the Biblioteca too).
                string a = Saved3519("Rascunho3519 A", DateTime.Now.AddMinutes(-3));
                Saved3519("Rascunho3519 B", DateTime.Now.AddMinutes(-2));
                var draft = new Flow { Name = "Rascunho3519" };
                draft.Reactions.Add(new Reaction { Name = "Tela A", Act = "macro", Macro = "Rascunho3519 A.json", Then = "continue" });
                draft.Reactions.Add(new Reaction { Name = "Tela B", Act = "macro", Macro = "Rascunho3519 B.json", Then = "continue" });
                string draftPath = FlowLibrary.Save(draft, "Rascunho3519");
                Assert(AutomationCatalog.MarkCreatedForFlow(a, draftPath), "não organizou o macro no rascunho: " + AutomationCatalog.LastError);
                // A flow sent to the Lixeira holds nothing: its macro stays loose.
                var old = new Flow { Name = "Velho3519", Main = "Solto3519 Antigo.json" };
                Assert(FlowLibrary.Trash(FlowLibrary.Save(old, "Velho3519")), "não mandou o fluxo velho para a Lixeira");
                WithTrocar3519(Desktop3519(), delegate(MainForm form)
                {
                    var picker = OpenTrocar3519(form);
                    var shown = picker.ShownForTests;
                    string rows = Rows3519(picker);
                    int at = shown.IndexOf("Rascunho3519 ›");
                    Assert(at >= 0, "o fluxo sem principal não guardou os macros dele (ou ficou cinza): " + rows);
                    Assert(!shown.Contains("Rascunho3519 A") && !shown.Contains("Rascunho3519 B"), "um macro do fluxo sem principal ficou solto: " + rows);
                    Equal("fluxo sem principal · 2 macros · hoje", picker.SubForTests(at), "a linha do fluxo sem principal não diz por que só abre");
                    Assert(shown.Contains("Solto3519 Antigo"), "o macro do fluxo da Lixeira sumiu de cima: " + rows);
                    Assert(!shown.Exists(x => x.StartsWith("Velho3519")), "o fluxo da Lixeira apareceu: " + rows);
                    // Its name only opens it (it cannot go in a slot); a macro of it can.
                    CursorTo3519(picker, "Rascunho3519");
                    MouseDown3518(picker, OnName3519(picker, picker.RowBoundsForTests("Rascunho3519", false)));
                    PumpFor(20);
                    Assert(picker.Visible && picker.ShownForTests.Contains("Rascunho3519 ⌄") && picker.ShownForTests.Contains("  Rascunho3519 A"),
                           "o clique no fluxo sem principal não o abriu: " + Rows3519(picker));
                    MouseDown3518(picker, OnName3519(picker, picker.RowBoundsForTests("Rascunho3519 A", true)));
                    PumpFor(30);
                    Assert(!picker.Visible, "escolher o macro do fluxo sem principal não fechou a lista");
                    Equal(a, SelectedPath(form), "o macro do fluxo sem principal não foi para a vaga");
                });
            });
        }

        // ---------------- the list itself ----------------

        private static LibraryEntry Entry3519(string name, string target)
        {
            return new LibraryEntry { Name = name, Path = Path.Combine(MacroLibrary.Dir, name + ".json"), Target = target, Steps = 3, AppName = "Jogo", Saved = DateTime.Now };
        }

        private static void TestPickerGrowth3519()
        {
            var theme = Theme.Resolve(new Settings());
            var entries = new List<LibraryEntry>();
            for (int i = 0; i < 2; i++) entries.Add(Entry3519("Solto " + i, "desktop"));
            var parts = new List<string>();
            for (int i = 0; i < 4; i++) { var p = Entry3519("Parte " + i, "desktop"); entries.Add(p); parts.Add(Path.GetFileName(p.Path)); }
            var flow = new LibraryEntry { Name = "Fluxo", Path = Path.Combine(FlowLibrary.Dir, "Fluxo.json"), IsFlow = true, FlowReady = true, Target = "desktop",
                                          AppName = "Jogo", FlowMain = Path.Combine(MacroLibrary.Dir, parts[0]), FlowMacros = parts, Saved = DateTime.Now };
            entries.Add(flow);
            using (var host = new QuietForm { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual, Location = new Point(40, 40), ClientSize = new Size(700, 760) })
            {
                var picker = new MacroPicker();
                host.Controls.Add(picker);
                picker.ApplyTheme(theme);
                host.Show();
                PumpFor(40);
                int rowH = Dp.Of(picker, 44);
                var problems = new List<string>();

                // Under its button: shut, three rows; open, five (of seven), the
                // top where it was, inside the room; shut again, as it was.
                picker.Open(entries, "desktop", null, null, "Teste", new Point(400, 100), false, false);
                picker.Room = new Rectangle(0, 20, 700, 720);
                int shutH = picker.Height, top = picker.Top;
                Equal(3, picker.ShownForTests.Count, "fechado, a lista não tem três linhas: " + Rows3519(picker));
                CursorTo3519(picker, "Fluxo");
                Key(picker, Keys.Right, false);
                if (picker.Height != shutH + 2 * rowH) problems.Add("aberto, não cresceu até 5 linhas: " + picker.Height + " (fechado " + shutH + ", linha " + rowH + ")");
                if (picker.Top != top) problems.Add("aberta embaixo do botão, cresceu para cima: " + picker.Top + " (era " + top + ")");
                if (picker.FirstVisibleRow > 2 || picker.FirstVisibleRow + 5 < 3 + 4) problems.Add("os macros do fluxo não vieram à vista com ele: primeira linha " + picker.FirstVisibleRow);
                if (picker.RowBoundsForTests("Fluxo", false).IsEmpty) problems.Add("ao abrir, o fluxo saiu da vista");
                Key(picker, Keys.Left, false);
                if (picker.Height != shutH || picker.Top != top) problems.Add("fechado de novo, não voltou ao tamanho: " + picker.Bounds + " (era " + top + ", " + shutH + ")");
                picker.Close();

                // Over its button (moved up by its owner): it grows upwards.
                picker.Open(entries, "desktop", null, null, "Teste", new Point(400, 500), false, false);
                picker.Room = new Rectangle(0, 20, 700, 720);
                picker.Top = 500 - picker.Height - 40;
                int bottom = picker.Bottom;
                CursorTo3519(picker, "Fluxo");
                Key(picker, Keys.Right, false);
                if (picker.Bottom != bottom) problems.Add("aberta em cima do botão, não cresceu para cima: embaixo " + picker.Bottom + " (era " + bottom + ")");
                if (picker.Height <= shutH) problems.Add("aberta em cima do botão, não cresceu");
                picker.Close();

                // A short room: fewer rows, never out of it; the rest scrolls.
                picker.Open(entries, "desktop", null, null, "Teste", new Point(400, 100), false, false);
                picker.Room = new Rectangle(0, 100, 700, shutH + rowH);
                CursorTo3519(picker, "Fluxo");
                Key(picker, Keys.Right, false);
                if (picker.Bottom > 100 + shutH + rowH || picker.Top < 100) problems.Add("numa área curta, a lista saiu dela: " + picker.Bounds);
                if (picker.Height != shutH + rowH) problems.Add("numa área curta, não ficou com as linhas que cabem: " + picker.Height);
                Key(picker, Keys.End, false);
                Key(picker, Keys.Up, false);
                Equal("Parte 3", picker.KeyboardItem, "numa área curta, o último macro do fluxo não foi alcançável");
                if (picker.RowBoundsForTests("Parte 3", true).IsEmpty) problems.Add("numa área curta, o teclado não rolou até o último macro do fluxo");
                picker.Close();
                host.Hide();
                Assert(problems.Count == 0, string.Join(" | ", problems.ToArray()));
            }
        }

        // A key handled at once, with no message pumped: nothing else (an
        // animation's frame) runs in between.
        private static void KeyNow3519(Control c, Keys k)
        {
            typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(c, new object[] { new KeyEventArgs(k) });
        }

        // The Controle animates the list open (170 ms). A flow opened in that
        // time used to be overwritten by the animation's next frames, which
        // put back the height it had before. Only the fixture's macros in the
        // library, so the list is short enough to grow.
        private static void TestTrocarToggleWhileUnrolling3519()
        {
            WithFixture3519(delegate(Fixture3519 fx)
            {
                string aside = Path.Combine(Settings.Dir, "macros-de-lado-3519");
                var moved = new List<string>();
                Directory.CreateDirectory(aside);
                bool motion = Motion.Enabled;
                try
                {
                    foreach (var f in Directory.GetFiles(MacroLibrary.Dir, "*" + MacroLibrary.Extension))
                    {
                        string name = Path.GetFileName(f);
                        if (name.StartsWith("Solto3519") || name.StartsWith("Principal3519") || name.StartsWith("Reacao3519")) continue;
                        File.Move(f, Path.Combine(aside, name));
                        moved.Add(name);
                    }
                    WithTrocar3519(Desktop3519(), delegate(MainForm form)
                    {
                        var picker = OpenTrocar3519(form);
                        int shut = picker.Height, rowH = Dp.Of(picker, 44), shutRows = picker.ShownForTests.Count;
                        Assert(shutRows == 3, "a prova pede só os macros do teste na biblioteca: " + Rows3519(picker));
                        picker.Close();
                        Motion.Enabled = true;
                        InvokeForm(form, "OpenPicker", new Type[0]);   // starts unrolling
                        KeyNow3519(picker, Keys.End);
                        KeyNow3519(picker, Keys.Up);
                        KeyNow3519(picker, Keys.Up);
                        Equal("Fluxo3519", picker.KeyboardItem, "o teclado não chegou ao fluxo");
                        KeyNow3519(picker, Keys.Right);
                        PumpFor(Motion.OpenMs + 300);
                        Assert(picker.Visible && picker.ShownForTests.Contains("Fluxo3519 ⌄"), "o fluxo não abriu durante a animação: " + Rows3519(picker));
                        int open = Math.Min(MacroPicker.MaxRows, picker.ShownForTests.Count);
                        Equal(shut + (open - shutRows) * rowH, picker.Height, "a animação devolveu a altura de antes do fluxo abrir");
                        picker.Close();
                    });
                }
                finally
                {
                    Motion.Enabled = motion;
                    foreach (var name in moved)
                        if (File.Exists(Path.Combine(aside, name)) && !File.Exists(Path.Combine(MacroLibrary.Dir, name)))
                            File.Move(Path.Combine(aside, name), Path.Combine(MacroLibrary.Dir, name));
                    try { Directory.Delete(aside, false); } catch (IOException) { }
                }
            });
        }

        // ---------------- the lists over a flow ----------------

        private static void TestFlowsPageGroups3519()
        {
            WithFixture3519(delegate(Fixture3519 fx)
            {
                Saved3519("Outro3519 Principal", DateTime.Now.AddMinutes(-5));
                Saved3519("Outro3519 Reacao", DateTime.Now.AddMinutes(-4));
                var other = new Flow { Name = "Outro3519", Main = "Outro3519 Principal.json" };
                other.Reactions.Add(new Reaction { Name = "Tela", Act = "macro", Macro = "Outro3519 Reacao.json", Then = "continue" });
                FlowLibrary.Save(other, "Outro3519");
                // A flow of the emulator: nothing of it fits a PC reaction's list.
                SaveMacro(StepsMacro("Emu3519 Principal", "emulator"), "Emu3519 Principal");
                FlowLibrary.Save(new Flow { Name = "Emu3519", Main = "Emu3519 Principal.json" }, "Emu3519");
                var settings = Desktop3519();
                settings.PreparedFlow = Path.GetFileName(fx.FlowPath);
                Assert(settings.Save(), "não consegui preparar as configurações do teste");
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    CallHidden(page, "Select", fx.FlowPath, ReactionId3519(fx.FlowPath, 0));
                    PumpFor(30);
                    var picker = PageField<MacroPicker>(page, "_picker");
                    CallHidden(page, "ChangeAct", "macro");
                    PumpFor(30);
                    Assert(picker.Visible, "a lista do macro da reação não abriu");
                    var shown = picker.ShownForTests;
                    string rows = Rows3519(picker);
                    Equal("Fluxo3519 ⌄|  Principal3519 [principal]|  Reacao3519 Um|  Reacao3519 Dois", string.Join("|", shown.GetRange(0, Math.Min(4, shown.Count)).ToArray()),
                          "este fluxo não abriu em cima com os macros dele: " + rows);
                    Equal("Jogo de teste · este fluxo · 3 macros", picker.SubForTests(0), "a linha deste fluxo não diz que é ele");
                    Assert(shown.Contains("Outro3519 ›") && !shown.Contains("  Outro3519 Reacao"), "o outro fluxo não ficou fechado: " + rows);
                    Assert(shown.Contains("Solto3519 Novo") && shown.Contains("Solto3519 Antigo"), "os macros soltos sumiram: " + rows);
                    Assert(!shown.Contains("Reacao3519 Um"), "o macro da reação, dentro do fluxo aberto, repetiu em cima: " + rows);
                    Assert(!shown.Exists(x => x.TrimStart().StartsWith("Emu3519")), "um fluxo sem nenhum macro desta lista apareceu: " + rows);
                    // It grows only inside what the page shows.
                    var seen = page.RectangleToScreen(page.ClientRectangle);
                    var room = picker.Parent.RectangleToScreen(picker.Room);
                    Assert(!picker.Room.IsEmpty && room.Top >= seen.Top && room.Bottom <= seen.Bottom,
                           "a área onde a lista cresce passou da parte visível da página: " + room + " em " + seen);

                    // The other flow only opens here: a click on it is no choice.
                    CursorTo3519(picker, "Outro3519");
                    MouseDown3518(picker, OnName3519(picker, picker.RowBoundsForTests("Outro3519", false)));
                    PumpFor(20);
                    Assert(picker.Visible && picker.ShownForTests.Contains("Outro3519 ⌄") && picker.ShownForTests.Contains("  Outro3519 Reacao"),
                           "o clique no outro fluxo não o abriu (ou o escolheu): " + Rows3519(picker));
                    // One of its macros becomes the reaction's.
                    MouseDown3518(picker, OnName3519(picker, picker.RowBoundsForTests("Outro3519 Reacao", true)));
                    PumpFor(40);
                    Assert(!picker.Visible, "escolher o macro de dentro do outro fluxo não fechou a lista");
                    Equal("Outro3519 Reacao.json", Flow.Load(fx.FlowPath).Reactions[0].Macro, "o macro de dentro do outro fluxo não virou o da reação");

                    // Seus fluxos: the flows themselves, nothing that opens.
                    CallHidden(page, "OpenFlowList");
                    PumpFor(30);
                    shown = picker.ShownForTests;
                    Assert(shown.Contains("Fluxo3519") && shown.Contains("Outro3519") && !shown.Exists(x => x.Contains("›") || x.Contains("⌄")),
                           "Seus fluxos mudou: " + Rows3519(picker));
                    picker.Close();

                    // Macro principal: this flow open, its main chosen inside it.
                    CallHidden(page, "OpenMainList");
                    PumpFor(30);
                    shown = picker.ShownForTests;
                    Assert(shown.Count > 1 && shown[0] == "Fluxo3519 ⌄" && shown[1] == "  Principal3519 [principal]",
                           "o Macro principal não abriu com este fluxo aberto em cima: " + Rows3519(picker));
                    picker.Close();
                });
            });
        }

        private static void TestReactionWindowsGroup3519()
        {
            WithFixture3519(delegate(Fixture3519 fx)
            {
                FreshRecordingsDir();
                var settings = new Settings();
                var theme = Theme.Resolve(settings);
                var problems = new List<string>();

                // The Avançado: the reaction's macro and its Depois.
                var r = Flow.Load(fx.FlowPath).Reactions[1];
                using (var f = Quiet<ReactionForm>(delegate
                {
                    return new ReactionForm(theme, settings, 2, r, FlowsPage.ActMacros("Principal3519.json"), null, null,
                                            new ReactionFormExtras { MainKind = "desktop", FlowPath = fx.FlowPath });
                }))
                {
                    f.Show();
                    PumpFor(60);
                    var field = PageField<MacroField>(f.Editor, "_macro");
                    field.OpenList();
                    PumpFor(30);
                    var shown = field.Picker.ShownForTests;
                    if (shown.Count == 0 || shown[0] != "Fluxo3519 ⌄") problems.Add("Avançado: a lista não abriu com o fluxo dela aberto: " + Rows3519(field.Picker));
                    if (!shown.Contains("  Reacao3519 Dois") || shown.Contains("Reacao3519 Dois")) problems.Add("Avançado: o macro da reação não ficou dentro do fluxo (só lá): " + Rows3519(field.Picker));
                    field.CloseList();
                    CallHidden(f.Editor, "OpenThenList");
                    PumpFor(30);
                    var then = f.Editor.ThenPicker;
                    if (!then.Visible || then.ShownForTests.Count == 0 || then.ShownForTests[0] != "Fluxo3519 ⌄")
                        problems.Add("Avançado, Depois: a lista não abriu com o fluxo aberto: " + Rows3519(then));
                    then.Close();
                    f.Hide();
                }

                // The capture asked from the page carries the flow, and its bar's list opens it.
                CaptureRequest asked = null;
                var settingsPage = Desktop3519();
                settingsPage.PreparedFlow = Path.GetFileName(fx.FlowPath);
                Assert(settingsPage.Save(), "não consegui preparar as configurações do teste");
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    CallHidden(page, "Select", fx.FlowPath, ReactionId3519(fx.FlowPath, 0));
                    PumpFor(30);
                    // The Avançado inside the page: the page tells it the flow.
                    CallHidden(page, "DoEditReaction");
                    PumpFor(80);
                    var inPage = PageField<MacroField>(PageField<ReactionEditor>(page, "_editor"), "_macro");
                    if (!string.Equals(inPage.FlowPath, fx.FlowPath, StringComparison.OrdinalIgnoreCase))
                        problems.Add("Avançado da página: a caixa do macro não recebeu o fluxo: '" + inPage.FlowPath + "'");
                    else
                    {
                        inPage.OpenList();
                        PumpFor(30);
                        if (inPage.Picker.ShownForTests.Count == 0 || inPage.Picker.ShownForTests[0] != "Fluxo3519 ⌄")
                            problems.Add("Avançado da página: a lista não abriu com o fluxo aberto: " + Rows3519(inPage.Picker));
                        inPage.CloseList();
                    }
                    CallHidden(page, "DropEditor", false);
                    PumpFor(30);
                    FlowsPage.CaptureForTests = delegate(CaptureRequest q) { asked = q; return null; };
                    CallHidden(page, "DoCaptureLive", false);
                });
                if (asked == null) problems.Add("captura: a página não pediu a captura");
                else if (!string.Equals(asked.FlowPath, fx.FlowPath, StringComparison.OrdinalIgnoreCase)) problems.Add("captura: o pedido não levou o fluxo: '" + asked.FlowPath + "'");
                var frame = Backdrop(640, 360, 3519);
                Paste(frame, Sticker(70, 34, 3520), new Point(200, 120));
                var req = new CaptureRequest { Title = "Capturar no jogo · Tela um", What = "a tela", WantClicks = true, ChooseAct = true, Act = "clicks",
                                               Macros = FlowsPage.ActMacros("Principal3519.json"), MaxClicks = 20, Frozen = frame, OfferRecordNew = true, FlowPath = fx.FlowPath };
                RunCapture333(req, new ScriptedView(frame), delegate(CaptureBar bar, FreezeView fz)
                {
                    if (fz == null) return false;
                    fz.Set(new Rectangle(200, 120, 70, 34), new List<Point>());
                    bar.Next();
                    bar.ActControl.SelectedIndex = 1;
                    PumpFor(30);
                    var field = bar.ActMacroControl;
                    if (!string.Equals(field.FlowPath, fx.FlowPath, StringComparison.OrdinalIgnoreCase)) problems.Add("captura: a caixa do macro não recebeu o fluxo");
                    field.OpenList();
                    PumpFor(30);
                    if (field.Picker.ShownForTests.Count == 0 || field.Picker.ShownForTests[0] != "Fluxo3519 ⌄")
                        problems.Add("captura: a lista não abriu com o fluxo aberto: " + Rows3519(field.Picker));
                    field.CloseList();
                    return true;
                });

                // The recording's window: its box knows the flow (the list
                // itself is the same MacroField as the Avançado's and the
                // capture's, opened above).
                var still = Backdrop(480, 270, 3521);
                var rec = StillRound(8, delegate(int t) { return CopyOf(still); }, DateTime.Now);
                var withRec = Flow.Load(fx.FlowPath);
                withRec.Recording = rec.Id;
                FlowLibrary.SaveOver(withRec, fx.FlowPath);
                ResetFormState();
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(120);
                    string opened = DriveViewer(form, fx.FlowPath, null, delegate(RecordingViewer v)
                    {
                        if (!string.Equals(v.ActMacroControl.FlowPath, fx.FlowPath, StringComparison.OrdinalIgnoreCase))
                            problems.Add("gravação: a caixa do macro não recebeu o fluxo: '" + v.ActMacroControl.FlowPath + "'");
                        return null;
                    });
                    if (opened == null) problems.Add("gravação: a janela da gravação não abriu");
                    form.Hide();
                }
                FreshRecordingsDir();
                Assert(problems.Count == 0, string.Join(" | ", problems.ToArray()));
            });
        }

        // ---------------- Trazer de outra versão ----------------

        private static void TestImportRecent3519()
        {
            FreshBox();
            FreshFlows();
            string oldRoot = Path.Combine(ImportBox, "antiga3519", "MacroTouch");
            string pending = Path.Combine(Settings.Dir, Importer.PendingName);
            try
            {
                if (File.Exists(pending)) File.Delete(pending);
                Directory.CreateDirectory(Path.Combine(oldRoot, "Macros"));
                Directory.CreateDirectory(Path.Combine(oldRoot, "Fluxos"));
                ClientMacro("Trazido3519", 3).Save(Path.Combine(oldRoot, "Macros", "Trazido3519.json"));
                ClientMacro("Igual3519", 2).Save(Path.Combine(oldRoot, "Macros", "Igual3519.json"));
                new Flow { Name = "FluxoTrazido3519", Main = "Igual3519.json" }.Save(Path.Combine(oldRoot, "Fluxos", "FluxoTrazido3519.json"));
                SaveMacro(ClientMacro("Trazido3519", 5), "Trazido3519");   // a different one here: theirs comes numbered
                File.WriteAllText(Path.Combine(oldRoot, "settings.json"), new JavaScriptSerializer().Serialize(new Dictionary<string, object>
                {
                    { "RecentMacros", new[] { "Macros\\Trazido3519.json", "Macros\\NaoVeio3519.json", "Macros\\Igual3519.json" } },
                    { "RecentFlows", new[] { "FluxoTrazido3519.json", "NaoVeio3519.json" } }
                }));
                var result = Importer.Copy(new Importer.Source { Root = oldRoot }, Settings.Dir, true, false);
                Assert(File.Exists(pending), "as configurações trazidas não ficaram esperando: " + result.Summary());
                var got = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(pending));
                var macros = Strings3519(got["RecentMacros"]);
                Equal(2, macros.Count, "a ordem de uso trouxe o que não veio: " + string.Join(", ", macros.ToArray()));
                Assert(macros[0].StartsWith("Macros\\Trazido3519", StringComparison.OrdinalIgnoreCase) && !string.Equals(macros[0], "Macros\\Trazido3519.json", StringComparison.OrdinalIgnoreCase),
                       "o macro que veio numerado não veio com o nome daqui: " + macros[0]);
                Equal("Macros\\Igual3519.json", macros[1], "o macro trazido com o mesmo nome mudou na ordem");
                Equal("FluxoTrazido3519.json", string.Join("|", Strings3519(got["RecentFlows"]).ToArray()), "a ordem dos fluxos não veio com os nomes daqui");
                Assert(!result.Failed.Exists(x => x.IndexOf("Recent", StringComparison.OrdinalIgnoreCase) >= 0), "a ordem de uso virou falha: " + result.Summary());
            }
            finally
            {
                if (File.Exists(pending)) File.Delete(pending);
                FreshBox();
                FreshFlows();
                DeleteMacros("Trazido3519", "Igual3519");
                ResetFormState();
            }
        }

        // ---------------- QA ----------------

        // A COPY of a real library (MT_TROCAR_3519_REAL: a folder with Macros,
        // Fluxos and settings.json; never the folder in use), brought into
        // this run's own folder: what Trocar lists with it, written out and
        // photographed (MT_TROCAR_3519_QA). Whoever makes the copy sets its
        // keys to ones nobody uses (F13-F16) and its target to the PC (no ADB).
        private static void TestTrocarRealCopy3519()
        {
            string src = Environment.GetEnvironmentVariable("MT_TROCAR_3519_REAL");
            string qa = Environment.GetEnvironmentVariable("MT_TROCAR_3519_QA");
            Assert(Path.IsPathRooted(src) && Directory.Exists(Path.Combine(src, "Macros")) && File.Exists(Path.Combine(src, "settings.json")),
                   "MT_TROCAR_3519_REAL precisa ser uma pasta com Macros, Fluxos e settings.json");
            Assert(!string.Equals(Path.GetFullPath(src).TrimEnd('\\'), Path.GetFullPath(Settings.Dir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase),
                   "a cópia não pode ser a pasta deste teste");
            ResetFormState();
            FreshFlows();
            var brought = new List<string>();
            try
            {
                MacroLibrary.Ensure();
                FlowLibrary.Ensure();
                foreach (var f in Directory.GetFiles(Path.Combine(src, "Macros"), "*.json"))
                {
                    string to = Path.Combine(MacroLibrary.Dir, Path.GetFileName(f));
                    Assert(!File.Exists(to), "a pasta do teste já tinha " + Path.GetFileName(f));
                    File.Copy(f, to);
                    File.SetLastWriteTime(to, File.GetLastWriteTime(f));
                    brought.Add(to);
                }
                string icons = Path.Combine(src, "Macros", ".icones");
                if (Directory.Exists(icons))
                {
                    Directory.CreateDirectory(MacroLibrary.IconsDir);
                    foreach (var f in Directory.GetFiles(icons))
                    {
                        string to = Path.Combine(MacroLibrary.IconsDir, Path.GetFileName(f));
                        if (!File.Exists(to)) { File.Copy(f, to); brought.Add(to); }
                    }
                }
                foreach (var f in Directory.GetFiles(Path.Combine(src, "Fluxos"), "*.json"))
                {
                    File.Copy(f, Path.Combine(FlowLibrary.Dir, Path.GetFileName(f)));
                    File.SetLastWriteTime(Path.Combine(FlowLibrary.Dir, Path.GetFileName(f)), File.GetLastWriteTime(f));
                }
                File.Copy(Path.Combine(src, "settings.json"), Settings.FilePath, true);
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    NoAdbCheck3518(form);
                    form.Show();
                    PumpFor(150);
                    var mine = FormField<Settings>(form, "_settings");
                    foreach (var key in new[] { mine.RecordKey, mine.PlayKey, mine.PlayKey2 })
                        Assert(key.Key >= (int)Keys.F13 && key.Key <= (int)Keys.F16, "a cópia não trocou as teclas por F13-F16 (" + key.Display() + ")");
                    Console.WriteLine("    ordem de uso ao abrir: " + Files3519(mine.RecentMacros));
                    FormField<Segmented>(form, "segWhere").SelectedIndex = 1;   // Tela do PC: the slot takes the PC macro it remembers
                    PumpFor(60);
                    Console.WriteLine("    na vaga: " + Path.GetFileName(SelectedPath(form)) + " · ordem: " + Files3519(mine.RecentMacros));
                    var picker = OpenTrocar3519(form);
                    Console.WriteLine("    Trocar (PC), fechado:");
                    for (int i = 0; i < picker.ShownForTests.Count; i++) Console.WriteLine("      " + picker.ShownForTests[i] + "   — " + picker.SubForTests(i));
                    Action<string> photo = delegate(string name)
                    {
                        if (string.IsNullOrEmpty(qa)) return;
                        Directory.CreateDirectory(qa);
                        var host = picker.FindForm();
                        using (var bitmap = new Bitmap(host.ClientSize.Width, host.ClientSize.Height))
                        {
                            host.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                            using (var list = new Bitmap(picker.Width, picker.Height))
                            using (var g = Graphics.FromImage(bitmap))
                            {
                                picker.DrawToBitmap(list, new Rectangle(Point.Empty, list.Size));
                                g.DrawImage(list, host.PointToClient(picker.PointToScreen(Point.Empty)));
                            }
                            bitmap.Save(Path.Combine(qa, name + ".png"), ImageFormat.Png);
                        }
                    };
                    photo("real-1-fechado");
                    var flows = picker.ShownForTests.FindAll(x => x.EndsWith(" ›"));
                    foreach (var line in flows)
                    {
                        CursorTo3519(picker, line.Substring(0, line.Length - 2));
                        Key(picker, Keys.Right, false);
                    }
                    Console.WriteLine("    Trocar (PC), fluxos abertos:");
                    for (int i = 0; i < picker.ShownForTests.Count; i++) Console.WriteLine("      " + picker.ShownForTests[i]);
                    photo("real-2-aberto");
                    picker.Close();
                    form.Hide();
                }
            }
            finally
            {
                foreach (var f in brought) if (File.Exists(f)) File.Delete(f);
                FreshFlows();
                ResetFormState();
            }
        }

        private static void TestTrocarPictures3519()
        {
            string root = Environment.GetEnvironmentVariable("MT_TROCAR_3519_QA");
            Assert(Path.IsPathRooted(root), "a pasta QA precisa ser um caminho absoluto explícito");
            string output = Path.Combine(Path.GetFullPath(root), "trocar-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            // DrawToBitmap paints the children back to front: the floating
            // list comes out under the controls it covers. It is painted again
            // on top, where it is.
            Action<MacroPicker, string> picture = delegate(MacroPicker p, string name)
            {
                PumpFor(30);
                var form = p.FindForm();
                using (var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
                {
                    form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                    Assert(p.Visible, "a lista fechou antes da foto " + name);
                    using (var list = new Bitmap(p.Width, p.Height))
                    using (var g = Graphics.FromImage(bitmap))
                    {
                        p.DrawToBitmap(list, new Rectangle(Point.Empty, list.Size));
                        g.DrawImage(list, form.PointToClient(p.PointToScreen(Point.Empty)));
                    }
                    bitmap.Save(Path.Combine(output, name + ".png"), ImageFormat.Png);
                }
            };
            WithFixture3519(delegate(Fixture3519 fx)
            {
                // As in the report: more loose macros, and a flow with more of its own.
                Saved3519("Solto3519 Expedição", DateTime.Now.AddDays(-30));
                Saved3519("Solto3519 PC com emulador", DateTime.Now.AddDays(-20));
                var flow = Flow.Load(fx.FlowPath);
                for (int i = 3; i <= 6; i++)
                {
                    Saved3519("Reacao3519 " + i, DateTime.Now.AddMinutes(-i));
                    flow.Reactions.Add(new Reaction { Name = "Tela " + i, Act = "macro", Macro = "Reacao3519 " + i + ".json", Then = "continue" });
                }
                FlowLibrary.SaveOver(flow, fx.FlowPath);
                var settings = Desktop3519();
                settings.ThemeName = "Meia-noite";   // the user's: cyan accent on the gradient backdrop
                settings.AccentHex = "#00FFFF";
                settings.BackgroundMode = "gradient";
                settings.Slot1Path = fx.Antigo;
                settings.RecentMacros = new List<string> { fx.Antigo, fx.Novo };
                Action<MainForm, string> both = delegate(MainForm form, string prefix)
                {
                    var picker = OpenTrocar3519(form);
                    picture(picker, prefix + "-fechado");
                    CursorTo3519(picker, "Fluxo3519");
                    Key(picker, Keys.Right, false);
                    picture(picker, prefix + "-aberto");
                    picker.Close();
                };
                WithTrocar3519(settings, delegate(MainForm form) { both(form, "1-janela"); });
                // The wide Controle, the person's, on a 1366×728 work area.
                settings.FlowsWide = true;
                WithTrocar3519(settings, delegate(MainForm form)
                {
                    NoAdbCheck3518(form);
                    var monitor = Screen.FromControl(form).WorkingArea;
                    form.WorkAreaForTests = delegate { return new Rectangle(monitor.Location, Laptop3518); };
                    InvokeForm(form, "ApplyLayout", new Type[0]);
                    PumpFor(40);
                    try { both(form, "2-ampliado"); }
                    finally { form.WorkAreaForTests = null; }
                });
                settings.FlowsWide = false;
                Assert(settings.Save(), "não consegui preparar as configurações do teste");
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    CallHidden(page, "Select", fx.FlowPath, ReactionId3519(fx.FlowPath, 0));
                    PumpFor(30);
                    CallHidden(page, "ChangeAct", "macro");
                    picture(PageField<MacroPicker>(page, "_picker"), "3-fluxos-macro-da-reacao");
                    PageField<MacroPicker>(page, "_picker").Close();
                });
            });
            Console.WriteLine("    fotos: " + output);
        }
    }
}
