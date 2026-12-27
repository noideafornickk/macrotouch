using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.5.18: the approved study "Controle ampliado", built as a layout of the
    // same controls. The real MainForm, hidden; no group starts a macro, sends
    // game input, records, moves the physical cursor or asks ADB anything.
    internal static partial class RegressionTests
    {
        private static void RegisterControls3518Tests()
        {
            Run("3.5.18 Controle: a tecla da vaga é a mesma no Rodar das duas janelas e em Detalhes", TestSlotKeys3518);
            Run("3.5.18 Texto: o espaço no fim de 'Tela do PC · ' conta na medida da linha do cartão", TestTrailingSpace3518);
            Run("3.5.18 JSON por valor: chaves em outra ordem continuam iguais, ordem das listas e valores ainda contam, e os pontos do app comparam por valor", TestJsonCanon3518);
        }

        private static readonly Size Laptop3518 = new Size(1366, 728);

        private static bool WideFull3518(MainForm form)
        {
            return (bool)typeof(MainForm).GetProperty("WideFull", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form, null);
        }

        // The emulator's chip is never asked over ADB here: the flag the
        // check raises while it runs keeps it from starting.
        private static void NoAdbCheck3518(MainForm form)
        {
            typeof(MainForm).GetField("_emuChecking", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, true);
        }

        // The wide Controle in a work area of `area` (the user's screen is
        // 1366×768 with its taskbar: 1366×728), whatever monitor runs the test.
        private static void WithWide3518(Size area, Action<MainForm> action)
        {
            WithControl3517(true, delegate(MainForm form)
            {
                NoAdbCheck3518(form);
                var monitor = Screen.FromControl(form).WorkingArea;
                form.WorkAreaForTests = delegate { return new Rectangle(monitor.Location, area); };
                InvokeForm(form, "ApplyLayout", new Type[0]);
                PumpFor(20);
                try { action(form); }
                finally { form.WorkAreaForTests = null; }
            });
        }

        // A screen macro tied to a game that is "open": the test's own
        // process, so the chip can say the game is running.
        private static Macro BoundMacro3518(string name)
        {
            var m = StepsMacro(name, "desktop");
            using (var me = Process.GetCurrentProcess()) m.AppProcess = me.ProcessName + ".exe";
            m.AppName = "Roblox";
            m.CoordinateMode = "client";
            m.WindowWidth = 1366;
            m.WindowHeight = 768;
            return m;
        }

        private static bool Wheel3518(Control c, int delta)
        {
            var e = new HandledMouseEventArgs(MouseButtons.None, 0, c.Width / 2, c.Height / 2, delta);
            typeof(Control).GetMethod("OnMouseWheel", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(c, new object[] { e });
            return e.Handled;
        }

        private static void MouseDown3518(Control c, Point at)
        {
            typeof(Control).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(c, new object[] { new MouseEventArgs(MouseButtons.Left, 1, at.X, at.Y, 0) });
        }

        private static void TestSlotKeys3518()
        {
            string path = SaveMacro(BoundMacro3518("Teclas3518"), "controle3518-teclas");
            try
            {
                WithWide3518(Laptop3518, delegate(MainForm form)
                {
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, path); PumpFor(10);
                    Drawer3517(form, false);
                    var key = (Hotkey)InvokeForm(form, "SlotPlayKey", new[] { typeof(int) }, 0);
                    Assert(key != null && key.IsBound, "a vaga 1 não tem tecla na preparação");
                    Equal(key.Display(), FormField<KvBlock>(form, "kvKeys").KeyChip, "Detalhes mostra outra tecla da vaga");
                    var play = FormField<PlayButton>(form, "btnPlay");
                    Assert(play.Hint == "" || play.Hint == key.Display(), "Rodar mostra outra tecla: " + play.Hint);
                    var look = FormField<RunPane[]>(form, "fullRun")[0].Shown;
                    Assert(look.Key == "" || look.Key == key.Display(), "o painel do Controle ampliado mostra outra tecla: " + look.Key);
                });
            }
            finally { DeleteMacros("controle3518-teclas"); }
        }

        private static void TestTrailingSpace3518()
        {
            Equal("Tela do PC · ", Draw.KeepTrailingSpace("Tela do PC · "), "o espaço no fim não foi guardado");
            Equal("Tela do PC", Draw.KeepTrailingSpace("Tela do PC"), "um texto sem espaço no fim mudou");
            Assert(Draw.MeasureText(Draw.KeepTrailingSpace("A · "), Fonts.Info, 0f).Width > Draw.MeasureText("A ·", Fonts.Info, 0f).Width,
                "o espaço guardado não conta na medida");
            var need = typeof(SubLine).GetMethod("NeedWidth", BindingFlags.Instance | BindingFlags.NonPublic);
            using (var withSpace = new SubLine { Prefix = "Tela do PC · ", Suffix = "Roblox" })
            using (var without = new SubLine { Prefix = "Tela do PC ·", Suffix = "Roblox" })
                Assert((int)need.Invoke(withSpace, null) > (int)need.Invoke(without, null),
                    "a linha do cartão não mede o espaço depois do ponto (o nome do jogo encostava nele a 125%)");
        }

        private static void TestJsonCanon3518()
        {
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
            // The boundary: the same values, keys in another order.
            Equal(JsonCanon.OfText(ser, "{\"a\":1,\"b\":[2,{\"d\":4,\"c\":\"x\"}],\"e\":null}"),
                  JsonCanon.OfText(ser, "{\"e\":null,\"b\":[2,{\"c\":\"x\",\"d\":4}],\"a\":1}"),
                  "o mesmo JSON com as chaves em outra ordem não ficou igual");
            // ... and what must still count.
            Assert(JsonCanon.OfText(ser, "[1,2]") != JsonCanon.OfText(ser, "[2,1]"), "a ordem de uma lista deixou de contar");
            Assert(JsonCanon.OfText(ser, "{\"a\":1}") != JsonCanon.OfText(ser, "{\"a\":2}"), "um valor diferente ficou igual");
            Assert(JsonCanon.OfText(ser, "{\"a\":1}") != JsonCanon.OfText(ser, "{\"a\":1,\"b\":0}"), "uma chave a mais ficou igual");

            // The app's comparisons: equal for a copy, different for a change.
            var reaction = new Reaction { Id = "r1", Name = "Reação 1", MinScore = 80 };
            var same = typeof(FlowsPage).GetMethod("Same", BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(Reaction), typeof(Reaction) }, null);
            var copy = ser.Deserialize<Reaction>(ser.Serialize(reaction));
            Assert((bool)same.Invoke(null, new object[] { reaction, copy }), "a página Fluxos tomou uma cópia da reação por outra");
            copy.MinScore = 81;
            Assert(!(bool)same.Invoke(null, new object[] { reaction, copy }), "a página Fluxos não viu a reação mudada");

            var macro = StepsMacro("Json3518", "desktop");
            var other = macro.Clone();
            other.Name = "Outro nome";
            Assert(FlowLibrary.SameContent(macro, other), "a biblioteca de fluxos tomou o mesmo macro (outro nome) por outro");
            other.Steps[0].X += 1;
            Assert(!FlowLibrary.SameContent(macro, other), "a biblioteca de fluxos não viu o passo mudado");

            var importSame = typeof(Importer).GetMethod("SameContent", BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(Macro), typeof(Macro) }, null);
            var mine = macro.Clone();
            mine.Name = "Meu";
            Assert((bool)importSame.Invoke(null, new object[] { mine, macro.Clone() }), "Trazer de outra versão tomou o mesmo macro por outro");
            Equal("Meu", mine.Name, "comparar mudou o nome do macro daqui");
            var changed = macro.Clone();
            changed.Speed = 2;
            Assert(!(bool)importSame.Invoke(null, new object[] { mine, changed }), "Trazer de outra versão não viu o macro mudado");
        }

    }
}
