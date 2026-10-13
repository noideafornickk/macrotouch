using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterLayout3521Tests()
        {
            Run("3.5.21 Layout captura: lista e barra cabem a 100/125/150/200%; última opção por teclado e roda, gravação nova preservada", TestCaptureList3521);
            Run("3.5.21 Layout atalhos: combinação longa não cobre o nome e Como roda preserva também a tecla de parada", TestLongKeys3521);
            Run("3.5.21 Layout troca: mudar vaga entre teclas curta e longa recalcula altura mínima e rolagem nas duas direções", TestSummaryTransition3521);
            Run("3.5.21 Layout prefixo: SlotRow mede e pinta o mesmo espaço depois do ponto a 100/125/150/200%", TestSlotPrefix3521);
            Run("3.5.21 Layout fluxo: sessão no canal 2 mostra PlayKey; macro simples na mesma vaga volta a PlayKey2", TestFlowKeyChannel3521);
        }

        private static void LayoutPicture3521(Control control, string name)
        {
            string folder = Environment.GetEnvironmentVariable("MT_LAYOUT_3521_QA");
            if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            using (var picture = new Bitmap(control.Width, control.Height))
            {
                control.DrawToBitmap(picture, new Rectangle(Point.Empty, picture.Size));
                picture.Save(Path.Combine(folder, name + ".png"));
            }
        }

        private static void TestCaptureList3521()
        {
            float savedScale = Draw.TextScale;
            try
            {
                foreach (int dpi in new[] { 96, 120, 144, 192 }) AtDpi(dpi, delegate
                {
                    var frame = Backdrop(640, 360, 3521);
                    Paste(frame, Sticker(70, 34, 3521), new Point(200, 120));
                    var entries = new List<LibraryEntry>();
                    for (int i = 0; i < 8; i++) entries.Add(new LibraryEntry { Path = "layout3521-" + i + ".json", Name = "Macro " + i, Target = "desktop", Steps = 3 });
                    var request = new CaptureRequest { Title = "Capturar no jogo · Teste", What = "a tela", WantClicks = true,
                        ChooseAct = true, Act = "clicks", Macros = entries, MaxClicks = 20, Frozen = frame, OfferRecordNew = true };
                    RunCapture333(request, new ScriptedView(frame), delegate(CaptureBar bar, FreezeView freeze)
                    {
                        if (freeze == null) return false;
                        freeze.Set(new Rectangle(200, 120, 70, 34), new List<Point>());
                        bar.Next();
                        bar.ActControl.SelectedIndex = 1;
                        PumpFor(20);
                        int before = bar.Height;
                        var area = Screen.FromControl(bar).WorkingArea;
                        var field = bar.ActMacroControl;
                        field.OpenList();
                        PumpFor(20);
                        var picker = field.Picker;
                        var screenList = picker.RectangleToScreen(picker.ClientRectangle);
                        Equal(0, bar.Controls.GetChildIndex(picker), "a lista não está na frente dos controles da barra");
                        Assert(field.ListOpen && area.Contains(bar.Bounds) && area.Contains(screenList),
                            "a " + dpi + " dpi barra/lista saíram do monitor: " + bar.Bounds + " / " + screenList + " / " + area);
                        Assert(picker.Room.Contains(picker.Bounds), "a lista saiu da área útil do dono: " + picker.Bounds + " / " + picker.Room);
                        KeyNow3519(picker, Keys.End);
                        Equal("Macro 7", picker.KeyboardItem, "End não alcançou o último macro");
                        var last = picker.RowBoundsForTests("Macro 7", false);
                        Assert(!last.IsEmpty && picker.ClientRectangle.Contains(last), "o último macro selecionável não aparece inteiro");
                        KeyNow3519(picker, Keys.Enter);
                        Assert(ReferenceEquals(entries[7], field.Chosen) && !field.ListOpen, "a última escolha não foi devolvida à captura");
                        Equal(before, bar.Height, "fechar a lista deixou a barra esticada");
                        field.SelectedIndex = 0;
                        field.OpenList();
                        KeyNow3519(picker, Keys.Home);
                        for (int i = 0; i < 12; i++) Wheel3518(picker, -120);
                        last = picker.RowBoundsForTests("Macro 7", false);
                        Assert(!last.IsEmpty && picker.ClientRectangle.Contains(last), "a roda não alcançou a última opção inteira");
                        // WinForms DrawToBitmap reverses overlapping sibling
                        // composition. Render the overlay itself; z-order and
                        // its screen bounds are asserted above, independently.
                        LayoutPicture3521(picker, "capture-picker-" + dpi);
                        KeyNow3519(picker, Keys.Home);
                        KeyNow3519(picker, Keys.Enter);
                        Assert(field.RecordChosen && !field.ListOpen, "a ação Gravar um macro novo desapareceu");
                        LayoutPicture3521(bar, "capture-closed-" + dpi);
                        // Independent owner boundary: even an excessive request
                        // cannot grow the capture bar beyond the monitor.
                        typeof(CaptureBar).GetField("_listRoom", Hidden).SetValue(bar, area.Height + 300);
                        typeof(CaptureBar).GetMethod("Relayout", Hidden).Invoke(bar, null);
                        Assert(area.Contains(bar.Bounds), "a barra aceitou um pedido de altura maior que o monitor");
                        Console.WriteLine("    capture " + dpi + " dpi: bar=" + bar.Bounds + "; picker=" + screenList + "; last=" + last);
                        return true;
                    });
                    // Same shared field inside a window which cannot grow.
                    // This requires reducing visible rows, not only moving
                    // a five-row picker back onto the screen.
                    using (var host = new QuietForm { Opacity = 0, ShowInTaskbar = false,
                        StartPosition = FormStartPosition.Manual, Location = Screen.PrimaryScreen.WorkingArea.Location,
                        ClientSize = new Size(380 * dpi / 96, 200 * dpi / 96) })
                    using (var field = new MacroField { Location = new Point(20 * dpi / 96, 80 * dpi / 96), Size = new Size(300 * dpi / 96, 30 * dpi / 96) })
                    {
                        host.Controls.Add(field);
                        field.SetMacros(entries, true);
                        host.Show(); PumpFor(10);
                        field.OpenList();
                        var picker = field.Picker;
                        Assert(picker.Room.Contains(picker.Bounds), "janela sem crescimento cortou a lista a " + dpi + " dpi: " + picker.Bounds + " / " + picker.Room);
                        KeyNow3519(picker, Keys.End);
                        Assert(!picker.RowBoundsForTests("Macro 7", false).IsEmpty, "janela curta perdeu a última linha");
                        KeyNow3519(picker, Keys.Enter);
                        Assert(ReferenceEquals(entries[7], field.Chosen), "janela curta não entregou a última escolha");
                        host.Hide();
                    }
                });
            }
            finally { Draw.TextScale = savedScale; }
        }

        private static Hotkey LongKey3521()
        {
            return new Hotkey(Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT, Keys.F12);
        }

        private static void TestLongKeys3521()
        {
            string path = SaveMacro(BoundMacro3518("Coleta 3521"), "layout3521-key");
            float savedScale = Draw.TextScale;
            try
            {
                foreach (int dpi in new[] { 96, 120, 144, 192 }) AtDpi(dpi, delegate
                {
                    Draw.TextScale = dpi / 96f;
                    using (var row = new SlotRow { CardStyle = true, Size = new Size(366 * dpi / 96, 64 * dpi / 96),
                        MacroName = "Coleta", Where = "Roblox", WherePrefix = "Tela do PC · ", State = "Pronto", ReserveRight = 91 * dpi / 96 })
                    {
                        row.KeyText = LongKey3521().Display();
                        Assert(!row.CardKeyShown, "a combinação longa não cedeu espaço ao nome a " + dpi + " dpi");
                        bool cut;
                        var capsule = row.CapsuleBounds(out cut);
                        Assert(capsule.Left >= Dp.Of(row, 52 + 60 + 10), "estado invadiu o nome: " + capsule);
                        LayoutPicture3521(row, "slot-long-" + dpi);
                        row.KeyText = "F6";
                        Assert(row.CardKeyShown, "a tecla curta sumiu mesmo cabendo");
                    }
                    WithWide3518(new Size(1366, 728), delegate(MainForm form)
                    {
                        var settings = FormField<Settings>(form, "_settings");
                        settings.RailMode = "pinned";
                        settings.PlayKey = LongKey3521();
                        settings.RecordKey = new Hotkey(0, Keys.F5);
                        InvokeForm(form, "ApplyLayout", new Type[0]);
                        InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                        Drawer3517(form, false);
                        PumpFor(20);
                        var box = FormField<RunSummaryBox>(form, "runSummary");
                        if (dpi == 96) Assert(box.Visible, "preparação não mostrou Como roda a 100%");
                        if (box.Visible) Assert(box.CutReport() == null, "Como roda cortou atalhos: " + box.CutReport());
                        else if (WideFull3518(form)) Assert(OwnVisibleState(FormField<Control>(form, "btnSummary")), "a largura não comportou resumo nem acesso ao painel");
                        var keys = box.Lines[box.Lines.Count - 1].Keys;
                        Assert(keys.Length == 2 && keys[0] == LongKey3521().Display() && keys[1] == "F5", "a correção removeu uma tecla para caber");
                        // The app falls back to the regular Controle on a
                        // small physical monitor at high DPI. Measure the
                        // same summary at its requested width as well.
                        using (var measured = new RunSummaryBox())
                        {
                            measured.BackColor = Theme.Resolve(new Settings()).Surface;
                            measured.Lines.AddRange(box.Lines);
                            measured.Size = new Size(measured.PreferredSummaryWidth, Dp.Of(measured, 188));
                            Assert(measured.CutReport() == null, "a largura pedida não comporta os glifos: " + measured.CutReport());
                            LayoutPicture3521(measured, "summary-long-" + dpi);
                        }
                        if (dpi <= 144) CheckLayout(form, "3521 long keys " + dpi);
                        Console.WriteLine("    keys " + dpi + " dpi: summary=" + box.Bounds + "; preferred=" + box.PreferredSummaryWidth);
                    });
                });
                AtDpi(96, delegate
                {
                    WithWide3518(new Size(1000, 728), delegate(MainForm form)
                    {
                        var settings = FormField<Settings>(form, "_settings");
                        settings.RailMode = "pinned"; settings.PlayKey = LongKey3521();
                        InvokeForm(form, "ApplyLayout", new Type[0]);
                        InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path);
                        Drawer3517(form, false);
                        Assert(!FormField<SlotRow>(form, "slotRow0").CardKeyShown, "cartão real estreito ainda cobre o nome");
                        Assert(!OwnVisibleState(FormField<RunSummaryBox>(form, "runSummary")) && OwnVisibleState(FormField<Control>(form, "btnSummary")),
                            "Como roda não coube nem ofereceu a linha que abre o painel");
                        CheckLayout(form, "3521 long keys narrow");
                    });
                });
            }
            finally { Draw.TextScale = savedScale; DeleteMacros("layout3521-key"); ResetFormState(); }
        }

        private static void TestSlotPrefix3521()
        {
            float savedScale = Draw.TextScale;
            try
            {
                foreach (int dpi in new[] { 96, 120, 144, 192 }) AtDpi(dpi, delegate
                {
                    Draw.TextScale = dpi / 96f;
                    using (var row = new SlotRow { CardStyle = true, WherePrefix = "Tela do PC · ", Where = "Roblox" })
                    {
                        var property = typeof(SlotRow).GetProperty("CardPrefixWidth", Hidden);
                        int withSpace = (int)property.GetValue(row, null);
                        row.WherePrefix = "Tela do PC ·";
                        int without = (int)property.GetValue(row, null);
                        Assert(withSpace > without, "SlotRow perdeu o espaço entre ponto/ícone a " + dpi + " dpi");
                    }
                });
            }
            finally { Draw.TextScale = savedScale; }
        }

        private static void TestSummaryTransition3521()
        {
            string pc = SaveMacro(BoundMacro3518("PC transição"), "layout3521-transition-pc");
            var emulator = StepsMacro("Emulador transição", "emulator");
            string emu = SaveMacro(emulator, "layout3521-transition-emu");
            try
            {
                WithWide3518(new Size(1210, 520), delegate(MainForm form)
                {
                    var settings = FormField<Settings>(form, "_settings");
                    settings.RailMode = "pinned";
                    settings.PlayKey = new Hotkey(0, Keys.F6);
                    settings.PlayKey2 = LongKey3521();
                    settings.RecordKey = new Hotkey(0, Keys.F5);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, pc);
                    var second = Slot(form, 1);
                    second.GetType().GetField("Macro").SetValue(second, emulator);
                    second.GetType().GetField("Path").SetValue(second, emu);
                    second.GetType().GetField("Used").SetValue(second, true);
                    InvokeForm(form, "ApplyLayout", new Type[0]);
                    InvokeForm(form, "RefreshAll", new Type[0]);
                    Drawer3517(form, false);
                    var summary = FormField<RunSummaryBox>(form, "runSummary");
                    var main = FormField<Control>(form, "pnlMain");
                    var workspace = FormField<ScrollHost>(form, "controlWorkspace");
                    var list = FormField<StepList>(form, "stepsView");
                    Assert(summary.Visible, "a preparação curta precisa caber no cartão");
                    int initialHeight = main.Height, initialContent = workspace.ContentHeight;
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 1);
                    Assert(!summary.Visible && OwnVisibleState(FormField<Control>(form, "btnSummary")), "o atalho longo não acionou o fallback da prova");
                    int minimum = (int)InvokeForm(form, "MinCoreHeight", new[] { typeof(int) }, main.Width);
                    Assert(main.Height >= minimum, "a linha nova ficou sem altura: " + main.Height + " < " + minimum);
                    Assert(list.Height >= list.HeaderHeight + list.RowHeight * 3 + Dp.Of(list, 4), "a troca apertou os passos abaixo de três linhas");
                    Assert(workspace.ContentHeight > initialContent && workspace.ContentHeight >= main.Bottom, "a rolagem não cresceu com a linha nova");
                    workspace.Offset = workspace.MaxOffset;
                    InvokeForm(form, "SelectSlot", new[] { typeof(int) }, 0);
                    Assert(summary.Visible && !OwnVisibleState(FormField<Control>(form, "btnSummary")), "voltar à tecla curta deixou a linha extra");
                    Equal(initialHeight, main.Height, "a altura não voltou ao mínimo anterior");
                    Equal(initialContent, workspace.ContentHeight, "a rolagem não voltou ao conteúdo anterior");
                    Assert(workspace.Offset <= workspace.MaxOffset, "a rolagem ficou além do novo fim");
                    CheckLayout(form, "3521 troca de vaga curta/larga");
                });
            }
            finally { DeleteMacros("layout3521-transition"); ResetFormState(); }
        }

        private static void AssertChannelKeys3521(MainForm form, string expected)
        {
            InvokeForm(form, "RefreshAll", new Type[0]);
            Equal(expected, FormField<SlotRow>(form, "slotRow1").KeyText, "cartão da vaga 2 diz outra tecla");
            Equal(expected, FormField<KvBlock>(form, "kvKeys").KeyChip, "Detalhes da vaga 2 diz outra tecla");
            var box = FormField<RunSummaryBox>(form, "runSummary");
            Equal(expected, box.Lines[box.Lines.Count - 1].Keys[0], "Como roda diz outra tecla");
            string hint = FormField<PlayButton>(form, "btnPlay").Hint;
            Assert(hint.Length == 0 || hint == expected, "Rodar diz outra tecla: " + hint);
        }

        private static void TestFlowKeyChannel3521()
        {
            WithFixture3519(delegate(Fixture3519 fixture)
            {
                string emulator = SaveMacro(StepsMacro("Emu3519 key", "emulator"), "Emu3519-key");
                var settings = Desktop3519();
                settings.FlowsWide = true;
                settings.TwoSlots = true;
                settings.Slot1Path = emulator;
                settings.Slot2Path = fixture.Antigo;
                settings.PlayKey = new Hotkey(0, Keys.F6);
                settings.PlayKey2 = new Hotkey(0, Keys.F8);
                WithTrocar3519(settings, delegate(MainForm form)
                {
                    NoAdbCheck3518(form);
                    var args = new object[] { fixture.FlowPath, -1, null };
                    Assert((bool)typeof(MainForm).GetMethod("PrepareFlowSession", Hidden).Invoke(form, args), "não preparou fluxo: " + args[2]);
                    try
                    {
                        Equal(1, (int)args[1], "fluxo não usa o canal 2 na preparação");
                        AssertChannelKeys3521(form, "F6");
                    }
                    finally { InvokeForm(form, "ReturnFlowSession", new[] { typeof(bool) }, true); }
                    typeof(MainForm).GetField("_sel", Hidden).SetValue(form, 1);
                    AssertChannelKeys3521(form, "F8");
                });
            });
        }
    }
}
