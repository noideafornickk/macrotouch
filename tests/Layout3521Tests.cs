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

        private static void AssertChannelKeys3521(MainForm form, string expected)
        {
            InvokeForm(form, "RefreshAll", new Type[0]);
            Equal(expected, FormField<KvBlock>(form, "kvKeys").KeyChip, "Detalhes da vaga 2 diz outra tecla");
            string panel = FormField<RunPane[]>(form, "fullRun")[1].Shown.Key;
            Assert(panel.Length == 0 || panel == expected, "o painel do lado 2 diz outra tecla: " + panel);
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
