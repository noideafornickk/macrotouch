using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.5.9: the strip's line on one line; a step that starts right after the
    // last one, with no screen ("Próxima etapa" → "Um macro, logo em seguida";
    // on the lying map, "+ Próximo passo" → "Logo depois"); the reactions of
    // any stage under each box, and left out of one ("Não olha nesta etapa") —
    // in the file, on the page, and in a real run.
    internal static partial class RegressionTests
    {
        private static void RunFixes359Tests()
        {
            Run("3.5.9 pílula numa linha só: o fim da rodada, com uma e duas vagas; alarga só o que precisa; além do máximo quebra, nunca corta", TestPillOneLine359);
            Run("3.5.9 trilha: a espera ao chegar diz quanto falta e o que vem (nunca no começo), antes do que agiu", TestArrivalLine359);
            Run("3.5.9 arquivo: não olhar neste passo (chave nova só quando usado; ids limpos; a versão de antes recusa, e ignora o que não conhece)", TestSkipsFile359);
            Run("3.5.9 cartão e mapa: as de todo o fluxo em cada caixa (menos na ramificação dela), desligadas por passo, nada por cima", TestSkipsUi359);
            Run("3.5.9 etiquetas no mapa, longe (ajustado, 27%, 20%): terminam na coluna delas; a tinta nunca por cima de caixa, cartão ou nova", TestTagsClear359);
            Run("3.5.9 cartão: a chave de uma que vale em qualquer etapa, pelo teclado e pelo clique, fica onde está (o teclado nela), e só ela muda", TestGlobalsKeys359);
            Run("3.5.9 pílula: o fim da rodada só refaz o tamanho, e o nome do fluxo sai inteiro", TestStripSettles359);
            Run("3.5.9 pílula: alarga para o nome inteiro, nunca para a linha da gravação (nem para o aviso de energia)", TestRowNeedOnlyFlowName359);
            Run("3.5.9 Próxima etapa, depois de uma espera vazia: outra tela, ou um macro logo em seguida (uma vez, 3 s); depois de um macro, direto à foto", TestNextStage359);
            Run("3.5.9 mapa antigo, Próximo passo: pergunta por uma tela ou logo depois; a caixa nasce com uma vez e 3 s; sem essa pergunta onde não cabe", TestAfterStep359);
            Run("3.5.9 rodando: a global desligada num passo não age nele, age nos outros", TestSkipsRun359);
            Run("3.5.9 ensaio: a faixa mostra o que a caixa olha pela regra da rodada (sem a desligada nela)", TestRehearsalWatched359);
            Run("3.5.9 rodando: logo depois do passo, sem tela: a pílula diz a espera, e o macro roda uma vez", TestAfterStepRun359);
            Run("3.5.9 a 125% (DPI simulado): a pílula, o cartão com as globais, a Próxima etapa e o Próximo passo", TestAt125_359);
            Run("3.5.9 fotos: a pílula numa linha, a pergunta do Próximo passo, as globais no mapa e no cartão (só com MT_FOTOS359)", TestPhotos359);
        }

        private const BindingFlags Any359 = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        // The words of a control's labels, in order.
        private static string TextsOf359(Control root)
        {
            var parts = new List<string>();
            foreach (var c in Tree(root)) { var t = c as TextLabel; if (t != null && t.Visible) parts.Add(t.Text); }
            return string.Join(" | ", parts.ToArray());
        }

        private static FlowRunTrack TrackOf359(object slot) { return (FlowRunTrack)slot.GetType().GetField("Track").GetValue(slot); }

        // The tags' ink (the map drawn with them, less the map drawn without
        // them) never over a box, a reaction's card, a "new" card or a "+
        // Próximo passo", at the zoom of now. How much ink (the probe).
        private static int TagInkClear359(FlowMap map, string[] nodes, string when)
        {
            byte[] a, b;
            int stride, width, height;
            // Without them first: the last paint is with them (their boxes as drawn).
            Bitmap without;
            map.NoGlobalsTags = true;
            try { without = Shot343(map); }
            finally { map.NoGlobalsTags = false; }
            using (without)
            {
                using (var with = Shot343(map))
                {
                    var r = new Rectangle(0, 0, with.Width, with.Height);
                    var da = with.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    var db = without.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    try
                    {
                        stride = da.Stride; width = r.Width; height = r.Height;
                        a = new byte[stride * height];
                        b = new byte[db.Stride * height];
                        Marshal.Copy(da.Scan0, a, 0, a.Length);
                        Marshal.Copy(db.Scan0, b, 0, b.Length);
                    }
                    finally { with.UnlockBits(da); without.UnlockBits(db); }
                }
            }
            var others = new List<KeyValuePair<string, RectangleF>>();
            if (!map.StopTagOnScreen.IsEmpty) others.Add(new KeyValuePair<string, RectangleF>("o parou aqui", map.StopTagOnScreen));
            others.Add(new KeyValuePair<string, RectangleF>("a caixa do principal", map.MainOnScreen));
            others.Add(new KeyValuePair<string, RectangleF>("a nova do principal", map.AddOnScreen));
            foreach (var id in nodes)
            {
                others.Add(new KeyValuePair<string, RectangleF>("a caixa " + id, map.NodeOnScreen(id)));
                others.Add(new KeyValuePair<string, RectangleF>("a nova da caixa " + id, map.NodeAddOnScreen(id)));
            }
            for (int i = 0; i < map.Rows.Count; i++)
            {
                others.Add(new KeyValuePair<string, RectangleF>("o cartão " + map.Rows[i].Name, map.RowOnScreen(i)));
                var p = map.NextStepOnScreen(i);
                if (!p.IsEmpty) others.Add(new KeyValuePair<string, RectangleF>("o próximo passo de " + map.Rows[i].Name, p));
            }
            int ink = 0;
            var tags = new List<string> { "" };
            tags.AddRange(nodes);
            var words = new Dictionary<string, int>();
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int o = y * stride + x * 4, d = 0;
                    for (int c = 0; c < 3; c++) d = Math.Max(d, Math.Abs(a[o + c] - b[o + c]));
                    if (d < 24) continue;   // (the faintest edge of a letter)
                    ink++;
                    foreach (var kv in others)
                        if (kv.Value.Contains(x + 0.5f, y + 0.5f))
                            Assert(false, when + ": a tinta de uma etiqueta caiu sobre " + kv.Key + " em (" + x + ", " + y + "), zoom " + map.ZoomPercent + "%");
                    foreach (var id in tags)
                        if (map.GlobalsWordsRect(id).Contains(x + 0.5f, y + 0.5f)) { int n; words.TryGetValue(id, out n); words[id] = n + 1; }
                }
            // Words, not only the icon, under each box with a tag on the screen.
            var view = new RectangleF(0, 0, width, height);
            foreach (var id in tags)
            {
                var tag = map.GlobalsTagRect(id);
                if (tag.IsEmpty || !view.Contains(tag)) continue;
                int n;
                words.TryGetValue(id, out n);
                Assert(n >= 6, when + ": a etiqueta de " + (id.Length == 0 ? "principal" : id) + " ficou sem palavras (" + n + " pontos), zoom " + map.ZoomPercent + "%");
            }
            return ink;
        }

        // The map at exactly that zoom (its own, not the rounded percent), around `at`.
        private static void ZoomTo359(FlowMap map, Point at, int pct)
        {
            var view = typeof(FlowMap).GetMethod("View", Any359);
            var args = new object[3];
            view.Invoke(map, args);
            map.ZoomAt(at, pct / 100.0 / (double)args[0]);
        }

        // Fitted, then at 27% (the photo's) and at 20% (the least), from the main.
        private static void TagInkFar359(FlowMap map, string[] nodes, string what)
        {
            Assert(TagInkClear359(map, nodes, what + ", ajustado") > 0, "a sonda: nenhuma etiqueta desenhada (" + what + ", ajustado)");
            foreach (int pct in new[] { 27, 20 })
            {
                ZoomTo359(map, map.CenterOfMain, pct);
                PumpFor(20);
                Equal(pct, map.ZoomPercent, "o zoom da prova (" + what + ")");
                Assert(TagInkClear359(map, nodes, what + ", " + pct + "%") > 0, "a sonda: nenhuma etiqueta desenhada (" + what + ", " + pct + "%)");
            }
            map.Fit();
            PumpFor(20);
        }

        // ---- the strip ----

        // The strip widens for a row only when it says a name: while a
        // flow's round is recorded (new words every second), it keeps the
        // recording's width; the power warning neither.
        private static void TestRowNeedOnlyFlowName359()
        {
            ResetFormState();
            Flow flow;
            string path = PortalFlowPath358(out flow, false);
            var recording = typeof(MainForm).GetField("_recording", Any359);
            var power = typeof(MainForm).GetField("_powerNote", Any359);
            var sizeOf = typeof(MainForm).GetProperty("CompactSize", Any359);
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(120);
                    PutFlowInSlot358(form, path);
                    var slot = Slot(form, 0);
                    var need = FormField<int[]>(form, "_rowNeed");
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    Unseen358(form);
                    // The flow's name in the row (how it ended): measured.
                    var t = new FlowRunTrack(flow, path, "inicio", 2);
                    t.Stack(-1);
                    var res = t.Finish("Parado", "", TimeSpan.Zero, true);
                    res.FlowName = "Fluxo da masmorra do castelo de gelo";
                    SetSlot358(slot, "LastResult", res);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    Assert(need[0] > 0, "a sonda: a linha com o nome do fluxo não foi medida");
                    // The power warning in that row: not the flow's name.
                    string oldPower = (string)power.GetValue(form);
                    power.SetValue(form, "O Windows pode suspender o PC.");
                    try
                    {
                        InvokeForm(form, "UpdateCompact", new Type[0]);
                        Equal(0, need[0], "o aviso de energia contou como o nome do fluxo");
                    }
                    finally { power.SetValue(form, oldPower); }
                    // Recording in that slot (a flow's round): the row says the recording.
                    SetSlot358(slot, "LastResult", null);
                    recording.SetValue(form, true);
                    try
                    {
                        InvokeForm(form, "UpdateCompact", new Type[0]);
                        Equal(0, need[0], "gravando, a linha da gravação contou como o nome do fluxo");
                        Equal(form.LogicalToDeviceUnits(StripLayout.RecordingWidth), ((Size)sizeOf.GetValue(form, null)).Width, "gravando, a pílula não ficou na largura da gravação");
                    }
                    finally { recording.SetValue(form, false); }
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Hide();
                }
            }
            finally { FreshFlows(); FreshRecordingsDir(); DeletePortalMacros358(); ResetFormState(); }
        }

        // The end of a run resizes the strip alone (FlowRunEnded → ResizeCompact):
        // a flow's name longer than the strip, whole with nothing after it.
        private static void TestStripSettles359()
        {
            ResetFormState();
            Flow flow;
            string path = PortalFlowPath358(out flow, false);
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(120);
                    PutFlowInSlot358(form, path);
                    var slot = Slot(form, 0);
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    Unseen358(form);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    PumpFor(40);
                    Equal(form.LogicalToDeviceUnits(290), form.ClientSize.Width, "a sonda: a pílula do nome curto");
                    var t = new FlowRunTrack(flow, path, "inicio", 2);
                    t.Stack(-1);
                    var res = t.Finish("Parado", "", TimeSpan.Zero, true);
                    res.FlowName = "Fluxo da masmorra do castelo de gelo";
                    SetSlot358(slot, "LastResult", res);
                    InvokeForm(form, "ResizeCompact", new Type[0]);   // as FlowRunEnded: nothing after it
                    var main = FormField<TextLabel>(form, "lblCompactMain");
                    Equal(res.FlowName, main.Text, "só com a troca de tamanho, o nome do fluxo saiu cortado");
                    var sub = FormField<TextLabel>(form, "lblCompactSub");
                    Assert(OwnVisibleState(sub) && sub.Text == "· 0 s", "o tempo depois do nome comprido sumiu (" + sub.Text + ")");
                    Equal((Size)typeof(MainForm).GetProperty("CompactSize", Any359).GetValue(form, null), form.ClientSize, "a pílula não ficou no tamanho dela");
                    Assert(form.ClientSize.Width > form.LogicalToDeviceUnits(290), "a sonda: o nome comprido coube na pílula curta");
                    CheckLayout(FormField<Control>(form, "pnlCompact"), "pílula com o nome comprido ao fim da rodada");
                    // Running, the line as it was and the name longer: one refresh
                    // (no resize at its start: the size still matched), the strip follows.
                    SetSlot358(slot, "LastResult", null);
                    var t1 = new FlowRunTrack(flow, path, "inicio", 2);
                    t1.Stack(-1);
                    SetSlot358(slot, "Track", t1);
                    SetSlot358(slot, "State", PlayerState.Running);
                    SetRunning(form, 0, true);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    var sizeBefore = form.ClientSize;
                    Equal(sizeBefore, (Size)typeof(MainForm).GetProperty("CompactSize", Any359).GetValue(form, null), "a sonda: a pílula rodando não estava no tamanho dela");
                    var longer = Flow.Load(path);
                    longer.Name = "Fluxo da masmorra do castelo de gelo";
                    var t2 = new FlowRunTrack(longer, path, "inicio", 2);
                    t2.Stack(-1);
                    Equal(t1.Line(Environment.TickCount).ToString(), t2.Line(Environment.TickCount).ToString(), "a sonda: a linha mudou junto com o nome");
                    SetSlot358(slot, "Track", t2);
                    InvokeForm(form, "UpdateCompact", new Type[0]);   // one refresh, nothing pumped
                    Equal(longer.Name, main.Text, "o nome mais comprido saiu cortado na mesma atualização");
                    Assert(form.ClientSize.Width > sizeBefore.Width, "a sonda: o nome mais comprido coube sem alargar");
                    SetRunning(form, 0, false);
                    SetSlot358(slot, "State", PlayerState.Idle);
                    SetSlot358(slot, "Track", null);
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Hide();
                }
            }
            finally { FreshFlows(); FreshRecordingsDir(); DeletePortalMacros358(); ResetFormState(); }
        }

        private static void TestPillOneLine359()
        {
            ResetFormState();
            Flow flow;
            string path = PortalFlowPath358(out flow, false);
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(120);
                    PutFlowInSlot358(form, path);
                    var slot = Slot(form, 0);
                    // What his picture showed: stopped in the main at once.
                    var t = new FlowRunTrack(flow, path, "inicio", 2);
                    t.Stack(-1);
                    var res = t.Finish("Parado", "", TimeSpan.Zero, true);
                    Equal("Você parou em inicio", LineSaid358(res), "a sonda: o fim da rodada da foto");
                    SetSlot358(slot, "LastResult", res);
                    SetSlot358(slot, "State", PlayerState.Idle);
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    Unseen358(form);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    PumpFor(60);
                    var pnl = FormField<Control>(form, "pnlCompact");
                    var line = StripLine358(form, 0);
                    Assert(OwnVisibleState(line), "a pílula não mostrou como o fluxo terminou");
                    Assert(line.OneLineAt(line.Width), "o fim da rodada não ficou numa linha só: " + line.Value + " em " + line.Width + " px");
                    Equal(form.LogicalToDeviceUnits(290), form.ClientSize.Width, "a pílula alargou sem a linha precisar");
                    Assert(line.Height <= form.LogicalToDeviceUnits(30), "a linha ficou alta (" + line.Height + " px)");
                    Assert(form.ClientSize.Height <= form.LogicalToDeviceUnits(74), "a pílula ficou alta (" + form.ClientSize.Height + " px)");
                    Assert(line.Bottom <= form.ClientSize.Height, "a linha passou do fim da pílula");
                    CheckLayout(pnl, "pílula com o fim da rodada");
                    // Two slots, as in his picture: one line too, the strip of two slots' width.
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    SetSlot358(Slot(form, 1), "Used", true);
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    Unseen358(form);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    PumpFor(60);
                    if ((bool)typeof(MainForm).GetProperty("TwoSlots", Any359).GetValue(form, null))
                    {
                        Assert(line.OneLineAt(line.Width), "com duas vagas, o fim da rodada não ficou numa linha só");
                        Equal(form.LogicalToDeviceUnits(356), form.ClientSize.Width, "com duas vagas, a pílula alargou sem precisar");
                        Assert(form.ClientSize.Height <= form.LogicalToDeviceUnits(100), "com duas vagas, a pílula ficou alta (" + form.ClientSize.Height + " px)");
                        CheckLayout(pnl, "pílula de duas vagas com o fim da rodada");
                    }
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    SetSlot358(Slot(form, 1), "Used", false);
                    // A longer one (a step that acted): the strip widens for it, one line still.
                    var p1 = flow.Reactions[0];
                    var t2 = new FlowRunTrack(flow, path, "inicio", 2);
                    t2.Stack(-1);
                    var acted = RunReaction358(p1, RunNode358(p1.Next, "posicionamento 1"), false);
                    acted.Name = "Recompensa rara do chefe final";
                    t2.Acted(acted, Environment.TickCount);
                    SetSlot358(slot, "LastResult", null);
                    SetSlot358(slot, "Track", t2);
                    SetSlot358(slot, "State", PlayerState.Running);
                    SetRunning(form, 0, true);
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    Unseen358(form);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    PumpFor(60);
                    Equal("Recompensa rara do chefe final apareceu · clicou; vai para a etapa 2", line.Value.ToString(), "a sonda: a linha comprida");
                    Assert(line.OneLineAt(line.Width), "a linha comprida não ficou numa linha só");
                    Assert(form.ClientSize.Width > form.LogicalToDeviceUnits(290) && form.ClientSize.Width <= form.LogicalToDeviceUnits(MainForm.MaxStripWidth),
                           "a pílula não alargou para a linha comprida (ou passou do máximo): " + form.ClientSize.Width);
                    CheckLayout(pnl, "pílula com a linha comprida");
                    // Refused: its words and what to do, one line (wider).
                    SetRunning(form, 0, false);
                    SetSlot358(slot, "State", PlayerState.Idle);
                    SetSlot358(slot, "Track", null);
                    SetSlot358(slot, "RefusedWhy", "Abra o Jogo de teste");
                    SetSlot358(slot, "RefusedDetail", "Este fluxo roda no Jogo de teste, e ele não está aberto.");
                    SetSlot358(slot, "Status", "Abra o Jogo de teste");
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    PumpFor(60);
                    Equal("alert", line.Value.Kind, "a sonda: a recusa");
                    Assert(line.OneLineAt(line.Width), "a recusa não ficou numa linha só");
                    CheckLayout(pnl, "pílula com a recusa");
                    // Longer than the widest: the rest under the bold words, nothing cut.
                    SetSlot358(slot, "RefusedDetail", "A reação \"Recompensa rara que só aparece no fim da partida do chefe final\" passa para o posicionamento 1, que não está mais na Biblioteca do MacroTouch.");
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    PumpFor(60);
                    Assert(!line.OneLineAt(line.Width), "a sonda: a recusa enorme coube numa linha");
                    Equal(form.LogicalToDeviceUnits(MainForm.MaxStripWidth), form.ClientSize.Width, "a recusa enorme não levou a pílula ao máximo");
                    Equal(null, line.CutReport(), "a recusa enorme foi cortada");
                    Assert(line.Bottom <= form.ClientSize.Height, "a recusa enorme passou do fim da pílula");
                    CheckLayout(pnl, "pílula com a recusa enorme");
                    SetSlot358(slot, "RefusedWhy", "");
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Hide();
                }
            }
            finally { FreshFlows(); DeletePortalMacros358(); ResetFormState(); }
        }

        // ---- the strip's line while a box waits before its macro ----

        private static void TestArrivalLine359()
        {
            var flow = new Flow { Name = "Lobby", Main = "inicio.json", MainOnce = true };
            var p1 = Step358("Passo 1", "switch");
            p1.Next = new FlowNode { Kind = "macro", Macro = "lobby.json", Once = true, ArriveMs = 3000 };
            p1.Next.Reactions.Add(Step358("Passo 2", "continue"));
            flow.Reactions.Add(p1);
            var t = new FlowRunTrack(flow, "x.json", "inicio", 2);
            int now = 100000;
            int keepShow = FlowRunTrack.ActedShowMs;
            try
            {
                FlowRunTrack.ActedShowMs = 3000;
                // At the start, the main's own wait is never waited.
                var main = new FlowRunNode { Id = "", Name = "inicio", Steps = new List<Step> { new Step() }, ArriveMs = 2000, Once = true };
                t.Node(main, now);
                Assert(t.Line(now + 10).Kind != "clock", "no começo, a pílula disse a espera ao chegar do primeiro macro");
                t.Stack(-1);
                t.Stack(-2);
                // Passo 1 acts and passes to the lobby: its wait comes first (over "Passo 1 apareceu").
                var lobby = new FlowRunNode { Id = p1.Next.Id, Name = "lobby", Steps = new List<Step> { new Step() }, ArriveMs = 3000, Once = true };
                t.Acted(RunReaction358(p1, lobby, false), now + 1000);
                t.Node(lobby, now + 1100);
                Equal("Etapa 2 · lobby · começa em 3 s", t.Line(now + 1150).ToString(), "a espera ao chegar na pílula");
                Equal("começa em 1 s", t.Line(now + 1100 + 2100).Rest, "a espera ao chegar contando");
                Equal("começa em 0,5 s", t.Line(now + 1100 + 2700).Rest, "o meio segundo");
                Equal("Etapa 2 · lobby · roda uma vez e olha 1 tela", t.Line(now + 1100 + 3000 + 3100).ToString(), "depois da espera, o macro");
                // Brought back to a box with no wait: none said.
                var plain = new FlowRunNode { Id = "x", Name = "outro", Steps = new List<Step> { new Step() } };
                t.Node(plain, now + 20000);
                Assert(t.Line(now + 20001).Kind != "clock", "uma etapa sem espera disse a espera ao chegar");
            }
            finally { FlowRunTrack.ActedShowMs = keepShow; }
        }

        // ---- the file ----

        private static Flow GlobalsFlow359(out Reaction carta, out Reaction queda, out Reaction p1)
        {
            var f = new Flow { Name = "Fluxo com globais", Main = "inicio.json" };
            carta = Step358("Carta", "continue");
            carta.Everywhere = true;
            queda = Step358("Queda", "switch");
            queda.Everywhere = true;
            queda.Next = new FlowNode { Kind = "watch" };
            var saguao = Step358("Saguão", "back");
            saguao.BackTo = "";
            queda.Next.Reactions.Add(saguao);
            p1 = Step358("Passo 1", "switch");
            p1.Next = new FlowNode { Kind = "watch" };
            p1.Next.Reactions.Add(Step358("Passo 2", "continue"));
            f.Reactions.Add(carta);
            f.Reactions.Add(queda);
            f.Reactions.Add(p1);
            return f;
        }

        private static void TestSkipsFile359()
        {
            Reaction carta, queda, p1;
            var f = GlobalsFlow359(out carta, out queda, out p1);
            // Nothing left out: the key of before (globals: BranchedKey), never the new one.
            string plain = f.ToJson();
            var plainRoot = (Dictionary<string, object>)Flow.NewSerializer().DeserializeObject(plain);
            Assert(!plainRoot.ContainsKey(Flow.SkippedKey), "sem nada desligado, o arquivo usou a chave nova");
            Assert(plainRoot.ContainsKey(Flow.BranchedKey), "a sonda: o fluxo com globais não usou a chave das ramificações");
            // Only a box leaves one out: the new key too.
            Reaction c0, q0, p0;
            var only = GlobalsFlow359(out c0, out q0, out p0);
            p0.Next.SkipGlobals.Add(c0.Id);
            var onlyRoot = (Dictionary<string, object>)Flow.NewSerializer().DeserializeObject(only.ToJson());
            Assert(onlyRoot.ContainsKey(Flow.SkippedKey), "só uma caixa com uma global desligada: o arquivo não usou a chave nova");
            // A box leaves Carta out (twice, with junk), the main leaves Queda out.
            p1.Next.SkipGlobals.Add(carta.Id);
            p1.Next.SkipGlobals.Add(carta.Id);
            p1.Next.SkipGlobals.Add("naoexiste");
            p1.Next.SkipGlobals.Add(p1.Id);
            f.MainSkipGlobals.Add(queda.Id);
            string json = f.ToJson();
            var root = (Dictionary<string, object>)Flow.NewSerializer().DeserializeObject(json);
            Assert(root.ContainsKey(Flow.SkippedKey), "com uma global desligada, o arquivo não usou a chave nova");
            // A version of before reads only these: finding none, it refuses the file.
            foreach (var old in new[] { "Reactions", Flow.BranchedKey, Flow.WaitedKey, Flow.OnceKey, Flow.GuardedKey })
                Assert(!root.ContainsKey(old), "com uma global desligada, uma versão de antes leria o fluxo (" + old + ")");
            var back = Flow.ReadRaw(json).Sanitized();
            var box = back.Reactions.Find(x => x.Id == p1.Id).Next;
            Equal(carta.Id, string.Join(",", box.SkipGlobals.ToArray()), "a caixa não guardou só a Carta, uma vez");
            Equal(queda.Id, string.Join(",", back.MainSkipGlobals.ToArray()), "o principal não guardou a Queda");
            // Turned into a reaction of the main, Carta leaves the lists.
            back.Reactions.Find(x => x.Id == carta.Id).Everywhere = false;
            var again = Flow.ReadRaw(back.ToJson()).Sanitized();
            Equal(0, again.Reactions.Find(x => x.Id == p1.Id).Next.SkipGlobals.Count, "a Carta, que não vale mais no fluxo todo, ficou desligada na caixa");
            // What a version of before does with what it does not know: ignored (a 3.5.9 file with nothing left out opens there).
            var dict = (Dictionary<string, object>)Flow.NewSerializer().DeserializeObject(plain);
            Assert(dict.ContainsKey("MainSkipGlobals"), "a sonda: o arquivo novo não tem a lista do principal");
            dict["UmCampoQueNenhumaVersaoConhece"] = 7;
            Flow read = null;
            try { dict["Reactions"] = dict[Flow.BranchedKey]; dict.Remove(Flow.BranchedKey); read = Flow.NewSerializer().ConvertToType<Flow>(dict); }
            catch (Exception ex) { Assert(false, "um campo desconhecido impediu a leitura: " + ex.Message); }
            Assert(read != null && read.Reactions.Count == 3, "um campo desconhecido mudou a leitura");
            // What a box offers is what a run looks for: on, ready, and not
            // inside the branch it opens itself.
            Reaction c2, q2, s2;
            var h = GlobalsFlow359(out c2, out q2, out s2);
            Equal("Carta, Queda", Names359(FlowsPage.GlobalsHere(h, s2.Next.Id)), "a sonda: a espera do passo 2 oferece as duas");
            Equal("Carta, Queda", Names359(FlowsPage.GlobalsHere(h, "")), "a sonda: o principal oferece as duas");
            Equal("Carta", Names359(FlowsPage.GlobalsHere(h, q2.Next.Id)), "a ramificação da Queda ofereceu a própria Queda");
            c2.Off = true;
            Equal("Queda", Names359(FlowsPage.GlobalsHere(h, s2.Next.Id)), "uma global desligada foi oferecida");
            c2.Off = false;
            c2.Images.Clear();
            Assert(!c2.IsReady, "a sonda: a Carta sem imagem ficou pronta");
            Equal("Queda", Names359(FlowsPage.GlobalsHere(h, s2.Next.Id)), "uma global sem imagem (a rodada a deixa de fora) foi oferecida");
            Equal("Queda", Names359(FlowsPage.GlobalsHere(h, "")), "no principal, uma global sem imagem foi oferecida");
        }

        private static string Names359(List<FlowsPage.GlobalHere> list)
        {
            var names = new List<string>();
            foreach (var g in list) names.Add(g.Name);
            return string.Join(", ", names.ToArray());
        }

        // ---- the page: the box's card and the map ----

        private static void TestSkipsUi359()
        {
            ResetFormState();
            SavePortalMacros358("jogo.exe");
            Reaction carta, queda, p1;
            var flow = GlobalsFlow359(out carta, out queda, out p1);
            string path = FlowLibrary.Save(flow, "Fluxo com globais");
            string w = p1.Next.Id, q = queda.Next.Id;
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    page.OpenOn(path, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    var map = page.MapControl;
                    var card = PageField<NodeCard>(page, "_nodeCard");
                    Action draw = delegate
                    {
                        map.Fit();
                        PumpFor(30);
                        using (var bmp = new Bitmap(map.Width, map.Height)) map.DrawToBitmap(bmp, new Rectangle(0, 0, map.Width, map.Height));
                    };
                    // 3.5.15: first the overview (the page opens on it): nothing over anything.
                    draw();
                    OverviewApart3515(map, "visão geral do fluxo com globais");
                    MapComplete3515(page);
                    draw();
                    Equal("também olha: Carta, Queda", map.GlobalsTagOf(""), "o principal não disse as de todo o fluxo");
                    Equal("também olha: Carta, Queda", map.GlobalsTagOf(w), "a espera do passo 2 não disse as de todo o fluxo");
                    Equal("também olha: Carta", map.GlobalsTagOf(q), "a ramificação da Queda disse a própria Queda");
                    // Nothing drawn over a box or a reaction's card.
                    Action noOverlap = delegate
                    {
                        foreach (var id in new[] { "", w, q })
                        {
                            var tag = map.GlobalsTagRect(id);
                            if (tag.IsEmpty) continue;
                            foreach (var other in new[] { "", w, q })
                                Assert(!tag.IntersectsWith(other.Length == 0 ? map.MainOnScreen : map.NodeOnScreen(other)), "a etiqueta de " + (id.Length == 0 ? "principal" : id) + " ficou por cima da caixa " + (other.Length == 0 ? "principal" : other));
                            for (int i = 0; i < map.Rows.Count; i++)
                                Assert(!tag.IntersectsWith(map.RowOnScreen(i)), "a etiqueta de " + (id.Length == 0 ? "principal" : id) + " ficou por cima do cartão " + map.Rows[i].Name);
                        }
                    };
                    noOverlap();
                    TagInkFar359(map, new[] { w, q }, "o fluxo com globais");   // (the photos: 27%)
                    // The box's card: each with its switch; off, the box leaves it out.
                    ClickMap(map, map.CenterOfNode(w));
                    PumpFor(40);
                    Assert(OwnVisibleState(card) && card.GlobalsShown, "o cartão da espera não mostrou as de todo o fluxo");
                    Equal("Carta=sim, Queda=sim", card.GlobalsText, "o cartão da espera");
                    CheckPage35(form, page, "cartão da espera com as de todo o fluxo");
                    ClickControl(card.GlobalToggleFor(carta.Id));
                    PumpFor(40);
                    var saved = Flow.Load(path);
                    Equal(carta.Id, string.Join(",", saved.FindNode(w).SkipGlobals.ToArray()), "desligar a Carta não ficou na espera");
                    Equal(0, saved.MainSkipGlobals.Count, "desligar na espera desligou no principal");
                    Equal("Carta=não, Queda=sim", card.GlobalsText, "o cartão não disse a Carta desligada");
                    StringContains(card.LooksText, "Não olha nesta etapa", "a linha da Carta não disse que ela não é olhada aqui");
                    draw();
                    Equal("também olha: Queda · sem Carta", map.GlobalsTagOf(w), "o mapa não disse a Carta desligada na espera");
                    Equal("também olha: Carta, Queda", map.GlobalsTagOf(""), "o principal mudou junto");
                    // Both off there.
                    ClickControl(card.GlobalToggleFor(queda.Id));
                    PumpFor(40);
                    draw();
                    Equal("não olha as de todo o fluxo", map.GlobalsTagOf(w), "com as duas desligadas, o mapa não disse");
                    noOverlap();
                    // The Queda's own branch: only Carta to choose.
                    ClickMap(map, map.CenterOfNode(q));
                    PumpFor(40);
                    Equal("Carta=sim", card.GlobalsText, "a ramificação da Queda ofereceu a própria Queda");
                    // The main's card: the same, for the main.
                    ClickMap(map, map.CenterOfMain);
                    PumpFor(40);
                    Equal("Carta=sim, Queda=sim", card.GlobalsText, "o cartão do principal");
                    ClickControl(card.GlobalToggleFor(queda.Id));
                    PumpFor(40);
                    Equal(queda.Id, string.Join(",", Flow.Load(path).MainSkipGlobals.ToArray()), "desligar a Queda não ficou no principal");
                    draw();
                    Equal("também olha: Carta · sem Queda", map.GlobalsTagOf(""), "o mapa não disse a Queda desligada no principal");
                    ClickControl(card.GlobalToggleFor(queda.Id));
                    PumpFor(40);
                    Equal(0, Flow.Load(path).MainSkipGlobals.Count, "religar a Queda não voltou");
                    CheckPage35(form, page, "cartão do principal com as de todo o fluxo");
                    // Names too long beside the box: how many, never cut.
                    var renamed = Flow.Load(path);
                    renamed.Reactions.Find(x => x.Id == carta.Id).Name = "Recompensa rara do chefe final";
                    renamed.Save(path);
                    page.OpenOn(path, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    draw();
                    Equal("também olha: 2 de todo o fluxo", map.GlobalsTagOf(""), "com um nome comprido, o principal não contou");
                    noOverlap();
                });
            }
            finally { FreshFlows(); DeletePortalMacros358(); ResetFormState(); }
        }

        // A switch pressed (the keyboard, then a click): the same switch after it,
        // the keyboard still on it, its words and the file changed, nothing else.
        private static void TestGlobalsKeys359()
        {
            ResetFormState();
            SavePortalMacros358("jogo.exe");
            Reaction carta, queda, p1;
            var flow = GlobalsFlow359(out carta, out queda, out p1);
            string path = FlowLibrary.Save(flow, "Fluxo com globais");
            string w = p1.Next.Id;
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    page.OpenOn(path, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    var map = page.MapControl;
                    MapComplete3515(page);   // 3.5.15: the complete map's tags
                    var card = PageField<NodeCard>(page, "_nodeCard");
                    map.Fit();
                    PumpFor(30);
                    ClickMap(map, map.CenterOfNode(w));
                    PumpFor(40);
                    Equal("Carta=sim, Queda=sim", card.GlobalsText, "a sonda: o cartão da espera");
                    var cartaSwitch = card.GlobalToggleFor(carta.Id);
                    var quedaSwitch = card.GlobalToggleFor(queda.Id);
                    cartaSwitch.Focus();
                    PumpFor(20);
                    Assert(FocusedNow() == cartaSwitch, "a sonda: o teclado não foi para a chave da Carta (" + FocusName() + ")");
                    Key(cartaSwitch, Keys.Space, false);
                    PumpFor(40);
                    Equal(carta.Id, string.Join(",", Flow.Load(path).FindNode(w).SkipGlobals.ToArray()), "o Espaço não desligou a Carta na espera");
                    Assert(card.GlobalToggleFor(carta.Id) == cartaSwitch && !cartaSwitch.IsDisposed, "a chave da Carta foi refeita (descartada) pelo próprio Espaço");
                    Assert(card.GlobalToggleFor(queda.Id) == quedaSwitch && !quedaSwitch.IsDisposed, "a chave da Queda foi refeita sem mudar");
                    Assert(FocusedNow() == cartaSwitch, "o teclado saiu da chave depois do Espaço (" + FocusName() + ")");
                    Equal("Carta=não, Queda=sim", card.GlobalsText, "o cartão não disse a Carta desligada");
                    StringContains(card.LooksText, "Não olha nesta etapa", "a linha da Carta não disse que ela não é olhada aqui");
                    Equal("também olha: Queda · sem Carta", DrawnTag359(map, w), "o mapa não acompanhou o Espaço");
                    // The click (as the mouse: the focus, then the change), back on.
                    ClickControl(cartaSwitch);
                    PumpFor(40);
                    Equal(0, Flow.Load(path).FindNode(w).SkipGlobals.Count, "o clique não religou a Carta");
                    Assert(card.GlobalToggleFor(carta.Id) == cartaSwitch && !cartaSwitch.IsDisposed, "a chave da Carta foi refeita pelo próprio clique");
                    Assert(!card.LooksText.Contains("Não olha nesta etapa"), "religada, a Carta ainda diz que não é olhada aqui");
                    Equal("Carta=sim, Queda=sim", card.GlobalsText, "o cartão depois do clique");
                    // Off in the wait again; the main's card says the main's own
                    // (its switches told its state: that alone saves nothing).
                    Key(cartaSwitch, Keys.Space, false);
                    PumpFor(40);
                    Equal("Carta=não, Queda=sim", card.GlobalsText, "a sonda: a Carta desligada na espera de novo");
                    var stamp = File.GetLastWriteTimeUtc(path);
                    PumpFor(30);
                    ClickMap(map, map.CenterOfMain);
                    PumpFor(40);
                    Equal(stamp, File.GetLastWriteTimeUtc(path), "mostrar o cartão do principal salvou o fluxo (as chaves devolveram o que só mostravam)");
                    Equal("Carta=sim, Queda=sim", card.GlobalsText, "o cartão do principal mostrou o estado da espera");
                    Assert(!card.LooksText.Contains("Não olha nesta etapa"), "o principal disse a Carta desligada (era a espera)");
                    ClickControl(card.GlobalToggleFor(queda.Id));
                    PumpFor(40);
                    var saved = Flow.Load(path);
                    Equal(queda.Id, string.Join(",", saved.MainSkipGlobals.ToArray()), "a chave no cartão do principal não mudou o principal");
                    Equal(carta.Id, string.Join(",", saved.FindNode(w).SkipGlobals.ToArray()), "a chave no principal mexeu na espera");
                    CheckPage35(form, page, "cartão do principal depois das chaves");
                });
            }
            finally { FreshFlows(); DeletePortalMacros358(); ResetFormState(); }
        }

        // What the map says under a box, drawn now.
        private static string DrawnTag359(FlowMap map, string nodeId)
        {
            using (var bmp = Shot343(map)) { }
            return map.GlobalsTagOf(nodeId);
        }

        // The least room under a tag: two empty boxes, one right under the other.
        private static void TestTagsClear359()
        {
            ResetFormState();
            SavePortalMacros358("jogo.exe");
            var f = new Flow { Name = "Caixas coladas", Main = "inicio.json" };
            var carta = Step358("Carta", "continue");
            carta.Everywhere = true;
            var a = Step358("Porta A", "switch");
            a.Next = new FlowNode { Kind = "watch" };
            var b = Step358("Porta B", "switch");
            b.Next = new FlowNode { Kind = "watch" };
            f.Reactions.Add(carta);
            f.Reactions.Add(a);
            f.Reactions.Add(b);
            string path = FlowLibrary.Save(f, "Caixas coladas");
            string wa = a.Next.Id, wb = b.Next.Id;
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    page.OpenOn(path, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    var map = page.MapControl;
                    MapComplete3515(page);   // 3.5.15: the complete map's boxes, one under the other
                    map.Fit();
                    PumpFor(30);
                    Equal("também olha: Carta", map.GlobalsTagOf(wa), "a sonda: a caixa de cima sem a etiqueta");
                    // The probe: only the tag's room between them (24 of the box's 64).
                    RectangleF ra = map.NodeOnScreen(wa), rb = map.NodeOnScreen(wb);
                    Assert(rb.Top > ra.Bottom && rb.Top - ra.Bottom <= ra.Height * 0.4f,
                           "a sonda: as caixas não ficaram uma logo abaixo da outra (" + ra + " / " + rb + ")");
                    TagInkFar359(map, new[] { wa, wb }, "caixas coladas");
                    // Stopped in the lower one (3.5.8's "parou aqui" over it), at 100%
                    // and at 80% (the map opens there at 80%): clear of the box above
                    // and of its tag; the tags' ink clear of it.
                    typeof(MainForm).GetField("_flowResult", Any359).SetValue(form, new FlowRunResult { FlowPath = path, FlowName = f.Name, StopBox = wb });
                    page.OpenOn(path, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    foreach (int pct in new[] { 100, 80 })
                    {
                        map.Fit();
                        PumpFor(20);
                        ZoomTo359(map, map.CenterOfNode(wb), pct);
                        PumpFor(20);
                        Equal(pct, map.ZoomPercent, "o zoom da prova do parou aqui");
                        Assert(TagInkClear359(map, new[] { wa, wb }, "caixas coladas, parou na de baixo, " + pct + "%") > 0, "a sonda: nenhuma etiqueta a " + pct + "%");
                        Equal(wb, map.StoppedDrawn, "a sonda: o mapa não marcou a caixa de baixo");
                        var stop = map.StopTagOnScreen;
                        Assert(!stop.IsEmpty, "a sonda: o parou aqui não foi desenhado");
                        Assert(!stop.IntersectsWith(map.NodeOnScreen(wa)), "o parou aqui ficou por cima da caixa de cima (" + pct + "%)");
                        Assert(!stop.IntersectsWith(map.GlobalsWordsRect(wa)), "o parou aqui ficou por cima do também olha da caixa de cima (" + pct + "%): " + stop + " / " + map.GlobalsWordsRect(wa));
                        Assert(!stop.IntersectsWith(map.NodeOnScreen(wb)), "o parou aqui entrou na própria caixa (" + pct + "%)");
                    }
                    typeof(MainForm).GetField("_flowResult", Any359).SetValue(form, null);
                });
            }
            finally { FreshFlows(); DeletePortalMacros358(); ResetFormState(); }
        }

        // ---- "Próxima etapa" after an empty wait: another screen, or a macro right away ----

        private static void TestNextStage359()
        {
            ResetFormState();
            SavePortalMacros358("jogo.exe");
            var f = new Flow { Name = "Linha com espera", Main = "inicio.json", MainOnce = true };
            var p1 = Step358("Passo 1", "switch");
            p1.Next = new FlowNode { Kind = "watch" };
            f.Reactions.Add(p1);
            string path = FlowLibrary.Save(f, "Linha com espera");
            string w = p1.Next.Id;
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = page.MapControl;
                    var picker = PageField<MacroPicker>(page, "_picker");
                    page.OpenOn(path, null, false);
                    GoTo(form, "controle");
                    GoTo(form, "fluxos");
                    PumpFor(60);
                    Assert(map.Overview, "a sonda: a página não abriu no mapa em pé");
                    Action next = delegate
                    {
                        map.ShowAll();
                        PumpFor(20);
                        Assert(!map.StageInviteOnScreen(w).IsEmpty, "o mapa não oferece a Próxima etapa no fim do caminho");
                        ClickMap(map, Middle36(map.StageInviteOnScreen(w)));
                    };
                    // Cancelar: nothing changes.
                    var asked = Answering("Cancelar", next);
                    Assert(asked != null, "a Próxima etapa não perguntou o que vem depois da espera");
                    string all = string.Join(" | ", asked);
                    StringContains(all, "O que vem depois?", "a pergunta da Próxima etapa");
                    StringContains(all, "Outra tela:", "a pergunta não explicou a outra tela");
                    StringContains(all, "Um macro, logo em seguida:", "a pergunta não explicou o macro logo em seguida");
                    StringContains(all, "3 s", "a pergunta não disse a espera");
                    Assert(Flow.Load(path).Reactions[0].Next.IsWatch, "Cancelar mudou o fluxo");
                    // A macro right away: its list; closed, the wait stays as it was.
                    Answering("Um macro, logo em seguida", next);
                    PumpFor(40);
                    Assert(picker.Visible && PageField<string>(page, "_pickerFor") == "after", "a lista do macro da etapa nova não abriu");
                    Assert(Flow.Load(path).Reactions[0].Next.IsWatch, "abrir a lista mudou a espera antes da confirmação");
                    Key(picker, Keys.Escape, false);
                    PumpFor(30);
                    Assert(!picker.Visible && Flow.Load(path).Reactions[0].Next.IsWatch, "Esc na lista mudou a espera");
                    // Chosen: the empty wait becomes the stage: its macro runs once, 3 s after.
                    Answering("Um macro, logo em seguida", next);
                    PumpFor(40);
                    PickWithKeys(picker, "portal 2");
                    PumpFor(40);
                    Equal(w, PageField<string>(page, "_selectNode"), "o cartão da etapa nova não abriu");
                    var made = Flow.Load(path).Reactions[0];
                    Equal("switch", made.Then, "a reação não avança para a etapa nova");
                    Equal(w, made.Next.Id, "a espera não virou a etapa nova");
                    Equal("portal 2.json", made.Next.Macro, "o macro escolhido não foi para a etapa");
                    Assert(made.Next.Once && made.Next.ArriveMs == FlowsPage.AfterStepWaitMs, "a etapa não nasceu com uma vez e a espera de 3 s");
                    Equal("espera 3 s · 3 passos · uma vez", map.Rows[0].Next.Line, "o mapa não disse como a etapa nova roda");
                    CheckPage35(form, page, "página com a etapa logo em seguida");
                    // After a macro, the next one waits for a screen: only where its photo comes from is asked.
                    string sheetAsked = null;
                    MainForm.SheetForTests = delegate(RoundSheet s) { sheetAsked = s.Text; return 0; };
                    try
                    {
                        var origin = Answering("Fotografar uma rodada", next);
                        Assert(origin != null, "depois de um macro, a Próxima etapa não pediu a tela");
                        string said = string.Join(" | ", origin);
                        StringContains(said, "De onde vem a foto do jogo?", "depois de um macro, a Próxima etapa não foi direto à foto");
                        Assert(!said.Contains("O que vem depois?"), "depois de um macro, a Próxima etapa perguntou o que vem depois: " + said);
                    }
                    finally { MainForm.SheetForTests = null; }
                    StringContains(sheetAsked ?? "", "Fotografar uma rodada", "sem fotos, a Próxima etapa depois do macro não pediu uma rodada");
                });
            }
            finally { FreshFlows(); DeletePortalMacros358(); ResetFormState(); }
        }

        // ---- the lying map's "+ Próximo passo": by a screen, or right after the last step ----

        private static void TestAfterStep359()
        {
            ResetFormState();
            SavePortalMacros358("jogo.exe");
            var a = new Flow { Name = "Linha com espera", Main = "inicio.json", MainOnce = true };
            var a1 = Step358("Passo 1", "switch");
            a1.Next = new FlowNode { Kind = "watch" };
            a.Reactions.Add(a1);
            string pathA = FlowLibrary.Save(a, "Linha com espera");
            var b = new Flow { Name = "Passo que continua", Main = "inicio.json" };
            b.Reactions.Add(Step358("Passo 1", "continue"));
            string pathB = FlowLibrary.Save(b, "Passo que continua");
            // A box off the line (a global's branch) and one on it.
            var d = new Flow { Name = "Fora da linha", Main = "inicio.json" };
            var dq = Step358("Queda", "switch");
            dq.Everywhere = true;
            dq.Next = new FlowNode { Kind = "macro", Macro = "posicionamento 1.json" };
            var d1 = Step358("Passo 1", "switch");
            d1.Next = new FlowNode { Kind = "macro", Macro = "portal 2.json" };
            d.Reactions.Add(dq);
            d.Reactions.Add(d1);
            string pathD = FlowLibrary.Save(d, "Fora da linha");
            var c = new Flow { Name = "Sem passo", Main = "inicio.json" };
            string pathC = FlowLibrary.Save(c, "Sem passo");
            string w = a1.Next.Id;
            try
            {
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    var map = page.MapControl;
                    var picker = PageField<MacroPicker>(page, "_picker");
                    Action<string> open = delegate(string p)
                    {
                        page.OpenOn(p, null, false);
                        GoTo(form, "controle");
                        GoTo(form, "fluxos");
                        PumpFor(60);
                    };
                    open(pathA);
                    MapComplete3515(page);   // 3.6: the numbered steps are the lying map's (it stays for the flows opened next)
                    var node = map.Rows[0].Next;
                    Equal(2, node.NextStep, "a sonda: a espera vazia não é o fim da linha");
                    Equal("por uma tela, ou logo depois do passo 1", node.AddNote, "o Próximo passo não disse que também pode vir logo depois");
                    // Cancelar: nothing changes.
                    var asked = Answering("Cancelar", delegate { ClickMap(map, map.CenterOfNodeAdd(w)); });
                    Assert(asked != null, "o Próximo passo não perguntou como o passo começa");
                    string all = string.Join(" | ", asked);
                    StringContains(all, "Como o passo 2 começa?", "a pergunta não disse de qual passo é");
                    StringContains(all, "Por uma tela:", "a pergunta não explicou o por uma tela");
                    StringContains(all, "Logo depois do passo 1:", "a pergunta não explicou o logo depois");
                    StringContains(all, "3 s", "a pergunta não disse a espera");
                    Assert(Flow.Load(pathA).Reactions[0].Next.IsWatch, "Cancelar mudou o fluxo");
                    // Logo depois: the empty Espera becomes the step's box: its macro runs once, 3 s after.
                    Answering("Logo depois", delegate { ClickMap(map, map.CenterOfNodeAdd(w)); });
                    PumpFor(40);
                    var after = Flow.Load(pathA).Reactions[0];
                    Equal("switch", after.Then, "o passo 1 não passa para a caixa nova");
                    Equal(w, after.Next.Id, "a espera não virou a caixa do passo novo");
                    Assert(after.Next.IsWatch, "abrir a lista mudou a espera antes da confirmação");
                    Assert(picker.Visible && PageField<string>(page, "_pickerFor") == "after", "a lista do macro da caixa nova não abriu");
                    PickWithKeys(picker, "portal 2");
                    PumpFor(40);
                    Equal(w, PageField<string>(page, "_selectNode"), "o cartão da caixa nova não abriu");
                    var chosen = Flow.Load(pathA).Reactions[0].Next;
                    Equal("portal 2.json", chosen.Macro, "o macro escolhido não foi para a caixa");
                    Assert(chosen.Once && chosen.ArriveMs == FlowsPage.AfterStepWaitMs, "escolher o macro desfez o uma vez ou a espera");
                    var box = map.Rows[0].Next;
                    Equal("Após etapa 1 · 3 passos", box.Sub, "a caixa não disse que vem logo depois do passo 1");
                    Equal("roda 1 vez e espera", box.Loop, "a caixa não disse que roda uma vez");
                    Equal("3 s", box.Wait, "a caixa não disse a espera");
                    CheckPage35(form, page, "página com a caixa logo depois do passo 1");
                    // The line ends in that box now: its + goes the screen's way: only where the photo comes from is asked.
                    map.Fit();
                    PumpFor(20);
                    string sheetAsked = null;
                    MainForm.SheetForTests = delegate(RoundSheet s) { sheetAsked = s.Text; return 0; };
                    try
                    {
                        var origin = Answering("Fotografar uma rodada", delegate { ClickMap(map, map.CenterOfNodeAdd(w)); });
                        Assert(origin != null, "depois de um macro, o Próximo passo não pediu a tela");
                        string said = string.Join(" | ", origin);
                        StringContains(said, "De onde vem a foto do jogo?", "depois de um macro, o Próximo passo não foi direto à foto");
                        Assert(!said.Contains("Como o passo"), "depois de um macro, o Próximo passo perguntou como começa: " + said);
                    }
                    finally { MainForm.SheetForTests = null; }
                    StringContains(sheetAsked ?? "", "Fotografar uma rodada", "sem gravação, o Próximo passo depois do macro não pediu uma rodada");
                    // A step that continues: Logo depois makes it pass to a box of its own.
                    open(pathB);
                    Equal(2, map.Rows[0].NextStep, "a sonda: o passo que continua não é o fim da linha");
                    Answering("Logo depois", delegate { ClickMap(map, map.CenterOfNextStep(0)); });
                    PumpFor(40);
                    var b1 = Flow.Load(pathB).Reactions[0];
                    Assert(b1.Then == "continue" && b1.Next == null, "a lista mudou o passo antes da confirmação");
                    Assert(picker.Visible && PageField<string>(page, "_pickerFor") == "after", "a lista do macro da caixa nova não abriu (passo que continua)");
                    Key(picker, Keys.Escape, false);
                    PumpFor(30);
                    var cancelled = Flow.Load(pathB).Reactions[0];
                    Assert(cancelled.Then == "continue" && cancelled.Next == null, "Esc deixou uma caixa vazia");
                    // No step yet: nothing to come right after: only where the photo comes from is asked.
                    open(pathC);
                    // One photo taken now is enough for the first step: no round is needed.
                    bool live = false;
                    FlowsPage.EditReactionForTests = delegate(Reaction x) { live = true; return null; };
                    Answering("Tirar uma foto só", delegate { ClickMap(map, map.CenterOfAdd); });
                    FlowsPage.EditReactionForTests = null;
                    Assert(live, "o primeiro passo exige uma gravação");
                    Equal(0, Flow.Load(pathC).Reactions.Count, "desistir da foto do primeiro passo deixou uma reação");
                    sheetAsked = null;
                    MainForm.SheetForTests = delegate(RoundSheet s) { sheetAsked = s.Text; return 0; };
                    try
                    {
                        var origin = Answering("Fotografar uma rodada", delegate { ClickMap(map, map.CenterOfAdd); });
                        Assert(origin != null, "o Primeiro passo não pediu a tela");
                        Assert(!string.Join(" | ", origin).Contains("Como o passo"), "sem passo nenhum, o Primeiro passo perguntou como começa");
                    }
                    finally { MainForm.SheetForTests = null; }
                    StringContains(sheetAsked ?? "", "Fotografar uma rodada", "sem gravação, o Primeiro passo não pediu uma rodada");
                    // Off the line, a box says what it is; on it, the step it comes after.
                    open(pathD);
                    var offLine = map.Rows.Find(x => x.Id == dq.Id).Next;
                    var onLine = map.Rows.Find(x => x.Id == d1.Id).Next;
                    Assert(offLine != null && onLine != null, "a sonda: as duas caixas não vieram para o mapa");
                    Assert(offLine.Sub.StartsWith("macro · ") && !offLine.Sub.Contains("Após etapa"), "a caixa fora da linha não disse que é um macro: " + offLine.Sub);
                    Equal("Após etapa 1 · 3 passos", onLine.Sub, "a caixa da linha não disse depois de qual passo vem");
                });
            }
            finally { FreshFlows(); DeletePortalMacros358(); DeleteMacros("posicionamento 1"); ResetFormState(); }
        }

        // ---- a real run ----

        private static void TestSkipsRun359()
        {
            WithLiveGame358(true, delegate(MainForm form, QuietForm game, ScriptedView view)
            {
                var f = new Flow { Name = "Fluxo com globais", Main = "inicio.json", MainOnce = true };
                var carta = StepImg358("Carta", "continue", 3583);
                carta.Everywhere = true;
                var aviso = StepImg358("Aviso", "continue", 3591);
                aviso.Everywhere = true;
                var p1 = StepImg358("Passo 1", "switch", 3581);
                p1.Next = new FlowNode { Kind = "macro", Macro = "posicionamento 1.json" };
                var p2 = StepImg358("Passo 2", "switch", 3582);
                p2.Next = new FlowNode { Kind = "macro", Macro = "portal 2.json", Once = true };
                p1.Next.Reactions.Add(p2);
                p1.Next.SkipGlobals.Add(carta.Id);   // the posicionamento 1 does not look for Carta
                f.MainSkipGlobals.Add(aviso.Id);     // the main does not look for Aviso
                f.Reactions.Add(carta);
                f.Reactions.Add(aviso);
                f.Reactions.Add(p1);
                string path = FlowLibrary.Save(f, "Fluxo com globais");
                var host = (IPageHost)form;
                var page = (FlowsPage)PageOf(form, "fluxos");
                page.OpenOn(path, null, false);
                GoTo(form, "fluxos");
                PumpFor(60);
                ClickControl(page.RunButton);
                Unseen358(form);
                var slot = Slot(form, 0);
                Func<bool> running = delegate { return (bool)slot.GetType().GetField("Running").GetValue(slot); };
                Assert(PumpUntil(running, 5000), "o fluxo não começou: " + FormField<TextLabel>(form, "lblStatus").Text + " · " + FormField<TextLabel>(form, "lblInfo").Text);
                var line = StripLine358(form, 0);
                // (Two: Carta and Passo 1; the Aviso, left out of the main, does not count.)
                Assert(PumpUntil(delegate { return line.Value.ToString() == "Etapa 1 · inicio · terminou; olha 2 telas"; }, 8000), "não chegou a esperar o passo 1: " + line.Value);
                FlowRunTrack.ActedShowMs = 0;
                // In the main, which leaves Aviso out, Aviso does not act (it does later).
                var track0 = TrackOf359(slot);
                view.Show("aviso", Sticker(40, 30, 3591), new Point(300, 150));
                PumpFor(2500);
                Assert(!track0.Counts.ContainsKey(aviso.Id), "no principal, o Aviso (desligado nele) agiu");
                view.Hide("aviso");
                PumpFor(300);
                view.Show("p1", Sticker(40, 30, 3581), new Point(300, 150));
                Assert(PumpUntil(delegate { return line.Value.Bold == "Etapa 2 · posicionamento 1"; }, 8000), "o passo 1 não levou ao posicionamento 1: " + line.Value);
                view.Hide("p1");
                PumpFor(400);
                var track = TrackOf359(slot);
                // There, a global left on acts (the box looks for the whole flow's)...
                FlowRunTrack.ActedShowMs = 60000;
                view.Show("aviso", Sticker(40, 30, 3591), new Point(300, 150));
                Assert(PumpUntil(delegate { return track.Counts.ContainsKey(aviso.Id); }, 8000), "no posicionamento 1, o Aviso (de todo o fluxo) não agiu: " + line.Value);
                Equal("Aviso apareceu", line.Value.Bold, "a pílula não disse o Aviso");
                view.Hide("aviso");
                FlowRunTrack.ActedShowMs = 0;
                PumpFor(400);
                // ...and the one left out there does not.
                view.Show("carta", Sticker(40, 30, 3583), new Point(300, 150));
                PumpFor(2500);
                Assert(!track.Counts.ContainsKey(carta.Id), "no posicionamento 1, a Carta (desligada nele) agiu");
                view.Hide("carta");
                PumpFor(300);
                // Past it, in the portal 2, Carta acts (the box does not leave it out).
                view.Show("p2", Sticker(40, 30, 3582), new Point(300, 150));
                Assert(PumpUntil(delegate { return track.Counts.ContainsKey(p2.Id); }, 8000), "o passo 2 não agiu: " + line.Value);
                view.Hide("p2");
                PumpFor(400);
                view.Show("carta", Sticker(40, 30, 3583), new Point(300, 150));
                Assert(PumpUntil(delegate { return track.Counts.ContainsKey(carta.Id); }, 8000), "no portal 2, a Carta não agiu (a sonda: ela é vista)");
                view.Hide("carta");
                InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 0);
                Assert(PumpUntil(delegate { return !running(); }, 6000), "o fluxo não parou");
                InvokeForm(form, "ExitCompact", new Type[0]);
                form.Opacity = 0;
            });
        }

        // The rehearsal's chips: what the box looks for, by the run's rule (it had
        // a copy of it, without what a box leaves out).
        private static void TestRehearsalWatched359()
        {
            ResetFormState();
            using (var form = new MainForm())
            {
                var rehType = typeof(MainForm).GetNestedType("Rehearsal", BindingFlags.NonPublic);
                var reh = Activator.CreateInstance(rehType, Any359, null, new object[] { form, 0, "ensaio.json", true }, null);
                var carta = new FlowRunReaction { Id = "c", Name = "Carta" };
                var aviso = new FlowRunReaction { Id = "a", Name = "Aviso" };
                var run = new FlowRun();
                run.Globals.Add(carta);
                run.Globals.Add(aviso);
                run.Reactions.Add(new FlowRunReaction { Id = "p", Name = "Passo 1" });
                run.MainSkipGlobals = new HashSet<string> { "a" };
                var box = new FlowRunNode { Id = "n1", Name = "posicionamento 1", Reactions = new List<FlowRunReaction> { new FlowRunReaction { Id = "o", Name = "Passo 2" } },
                                            SkipGlobals = new HashSet<string> { "c" } };
                rehType.GetField("_run", Any359).SetValue(reh, run);
                var watched = rehType.GetMethod("WatchedNow", Any359);
                Func<string> names = delegate
                {
                    var list = new List<string>();
                    foreach (var r in (List<FlowRunReaction>)watched.Invoke(reh, null)) list.Add(r.Name);
                    return string.Join(", ", list.ToArray());
                };
                rehType.GetField("_node", Any359).SetValue(reh, box);
                Equal("Aviso, Passo 2", names(), "no ensaio, a caixa mostrou a Carta (desligada nela)");
                rehType.GetField("_node", Any359).SetValue(reh, null);
                Equal("Carta, Passo 1", names(), "no ensaio, o principal mostrou o Aviso (desligado nele)");
                box.SkipGlobals = null;
                rehType.GetField("_node", Any359).SetValue(reh, box);
                Equal("Carta, Aviso, Passo 2", names(), "a sonda: sem nada desligado, a caixa olha as duas");
            }
        }

        private static void TestAfterStepRun359()
        {
            WithLiveGame358(true, delegate(MainForm form, QuietForm game, ScriptedView view)
            {
                var f = new Flow { Name = "Logo depois", Main = "inicio.json", MainOnce = true };
                var p1 = StepImg358("Passo 1", "switch", 3581);
                p1.Next = new FlowNode { Kind = "macro", Macro = "portal 2.json", Once = true, ArriveMs = 1500 };
                p1.Next.Reactions.Add(StepImg358("Passo 2", "continue", 3582));
                f.Reactions.Add(p1);
                string path = FlowLibrary.Save(f, "Logo depois");
                var page = (FlowsPage)PageOf(form, "fluxos");
                page.OpenOn(path, null, false);
                GoTo(form, "fluxos");
                PumpFor(60);
                ClickControl(page.RunButton);
                Unseen358(form);
                var slot = Slot(form, 0);
                Func<bool> running = delegate { return (bool)slot.GetType().GetField("Running").GetValue(slot); };
                Assert(PumpUntil(running, 5000), "o fluxo não começou");
                var line = StripLine358(form, 0);
                Assert(PumpUntil(delegate { return line.Value.ToString() == "Etapa 1 · inicio · terminou; olha 1 tela"; }, 8000), "não chegou a esperar o passo 1: " + line.Value);
                FlowRunTrack.ActedShowMs = 0;
                view.Show("p1", Sticker(40, 30, 3581), new Point(300, 150));
                // Right after the step: its wait, said; then the macro once, with no screen at all.
                Assert(PumpUntil(delegate { return line.Value.Kind == "clock" && line.Value.Bold == "Etapa 2 · portal 2"; }, 8000),
                       "depois do passo 1, a pílula não disse a espera antes do portal 2: " + line.Value);
                StringContains(line.Value.Rest, "começa em ", "a espera na pílula");
                view.Hide("p1");
                Assert(PumpUntil(delegate { return line.Value.ToString() == "Etapa 2 · portal 2 · terminou; olha 1 tela"; }, 10000),
                       "o portal 2 não rodou sozinho depois do passo 1: " + line.Value);
                InvokeForm(form, "TogglePlay", new[] { typeof(int) }, 0);
                Assert(PumpUntil(delegate { return !running(); }, 6000), "o fluxo não parou");
                InvokeForm(form, "ExitCompact", new Type[0]);
                form.Opacity = 0;
            });
        }

        // ---- 125% ----

        private static void TestAt125_359()
        {
            var helper = typeof(Control).Assembly.GetType("System.Windows.Forms.DpiHelper");
            var dpi = helper == null ? null : helper.GetField("deviceDpi", BindingFlags.Static | BindingFlags.NonPublic);
            var init = helper == null ? null : helper.GetField("isInitialized", BindingFlags.Static | BindingFlags.NonPublic);
            Assert(dpi != null && init != null && dpi.FieldType == typeof(double), "o WinForms desta máquina não deixa simular o DPI");
            object oldDpi = dpi.GetValue(null), oldInit = init.GetValue(null);
            init.SetValue(null, true);
            dpi.SetValue(null, 120.0);
            try
            {
                using (var probe = new Control()) Equal(120, probe.DeviceDpi, "a simulação de DPI não pegou");
                TestPillOneLine359();
                TestSkipsUi359();
                TestNextStage359();
                TestAfterStep359();
            }
            finally
            {
                dpi.SetValue(null, oldDpi);
                init.SetValue(null, oldInit);
            }
        }

        // ---- pictures ----

        // The question that opens under `act`, pictured, then answered Cancelar.
        private static void ShotQuestion359(string file, Action act)
        {
            var watch = new System.Windows.Forms.Timer { Interval = 30 };
            watch.Tick += delegate
            {
                foreach (Form f in Application.OpenForms)
                {
                    var box = f as ChoiceForm;
                    if (box == null || !box.Visible) continue;
                    watch.Stop();
                    using (var bmp = new Bitmap(box.Width, box.Height))
                    {
                        box.DrawToBitmap(bmp, new Rectangle(0, 0, box.Width, box.Height));
                        bmp.Save(file, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    box.Choice = 0;
                    box.Close();
                    return;
                }
            };
            watch.Start();
            try { act(); }
            finally { watch.Stop(); watch.Dispose(); }
        }

        private static void TestPhotos359()
        {
            string dir = Environment.GetEnvironmentVariable("MT_FOTOS359");
            if (string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);
            ResetFormState();
            Flow flow;
            string path = PortalFlowPath358(out flow, false);
            Reaction carta, queda, p1;
            var g = GlobalsFlow359(out carta, out queda, out p1);
            g.Recording = flow.Recording;
            string gPath = FlowLibrary.Save(g, "Fluxo com globais");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(150);
                    Action<string> shot = delegate(string name)
                    {
                        PumpFor(80);
                        using (var b = new Bitmap(form.Width, form.Height))
                        {
                            form.DrawToBitmap(b, new Rectangle(0, 0, form.Width, form.Height));
                            b.Save(Path.Combine(dir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                        }
                    };
                    PutFlowInSlot358(form, path);
                    var slot = Slot(form, 0);
                    // The strip, as in his picture (two slots), now on one line.
                    var t = new FlowRunTrack(flow, path, "inicio", 2);
                    t.Stack(-1);
                    SetSlot358(slot, "LastResult", t.Finish("Parado", "", TimeSpan.Zero, true));
                    SetSlot358(Slot(form, 1), "Used", true);
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    Unseen358(form);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    shot("1-pilula-duas-vagas-parou");
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    SetSlot358(Slot(form, 1), "Used", false);
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    Unseen358(form);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    shot("2-pilula-uma-vaga-parou");
                    var t2 = new FlowRunTrack(flow, path, "inicio", 2);
                    t2.Stack(-1);
                    var fp1 = flow.Reactions[0];
                    t2.Acted(RunReaction358(fp1, RunNode358(fp1.Next, "posicionamento 1"), false), Environment.TickCount);
                    SetSlot358(slot, "LastResult", null);
                    SetSlot358(slot, "Track", t2);
                    SetSlot358(slot, "State", PlayerState.Running);
                    SetRunning(form, 0, true);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    shot("3-pilula-rodando-passo-apareceu");
                    var lobby = new FlowRunNode { Id = fp1.Next.Id, Name = "posicionamento 1", Steps = new List<Step> { new Step() }, ArriveMs = 3000 };
                    t2.Node(lobby, Environment.TickCount);
                    InvokeForm(form, "UpdateCompact", new Type[0]);
                    shot("4-pilula-espera-ao-chegar");
                    SetRunning(form, 0, false);
                    SetSlot358(slot, "State", PlayerState.Idle);
                    SetSlot358(slot, "Track", null);
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Opacity = 0;
                    // The page: the globals under each box, the box's card with its switches.
                    var page = (FlowsPage)PageOf(form, "fluxos");
                    page.OpenOn(gPath, null, false);
                    GoTo(form, "fluxos");
                    PumpFor(80);
                    var map = page.MapControl;
                    MapComplete3515(page);   // the tags under the boxes and the numbered steps are the lying map's
                    map.Fit();
                    shot("5-pagina-globais-no-mapa");
                    ClickMap(map, map.CenterOfNode(p1.Next.Id));
                    PumpFor(60);
                    var card = PageField<NodeCard>(page, "_nodeCard");
                    ClickControl(card.GlobalToggleFor(carta.Id));
                    PumpFor(60);
                    shot("6-cartao-da-espera-carta-desligada");
                    // Nearer: the tags whole (fitted, far out, they end in "…").
                    map.ZoomAt(map.CenterOfMain, 60 / (double)map.ZoomPercent);
                    shot("8-mapa-a-60");
                    map.Fit();
                    PumpFor(30);
                    // The question of "+ Próximo passo" (the line ends after Passo 2, which continues).
                    ShotQuestion359(Path.Combine(dir, "7-pergunta-proximo-passo.png"), delegate { ClickMap(map, map.CenterOfNextStep(map.Rows.FindIndex(x => x.NextStep > 0))); });
                    GoTo(form, "controle");
                    form.Hide();
                }
            }
            finally { FreshFlows(); FreshRecordingsDir(); DeletePortalMacros358(); ResetFormState(); }
        }
    }
}
