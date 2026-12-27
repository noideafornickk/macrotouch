using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.5.20: the keyboard on the screen. A key let go keeps a green border
    // for a moment (it was every key of the macro, green the whole run); a
    // macro shows the keyboard only when asked ("Ao rodar um macro"), a flow
    // by its own choice and from the start, an auto-clicker never, and each
    // slot lights it only by its own choice. The choices sit where a run is
    // set up (Controle, Fluxos) and lead to Janela, whose picture of the
    // strip is now the strip. The real MainForm, hidden; nothing starts a
    // macro, records, sends game input or moves the physical cursor.
    internal static partial class RegressionTests
    {
        private static void RegisterKeys3520Tests()
        {
            Run("3.5.20 Teclado: a borda verde fica 0,45 s depois de soltar e some aos poucos até 0,85 s; tecla repetida não perde a borda; nenhuma tecla tem borda sem aperto", TestKeysTrail3520);
            Run("3.5.20 Teclado: o desenho pinta a borda verde só em volta da tecla solta e do lado do mouse clicado, e nada depois de 0,85 s", TestKeysTrailPaint3520);
            Run("3.5.20 Teclado: fluxo mostra desde o começo (também no teste e na rodada em que ele joga) pela chave dos fluxos; macro pela sua; autoclique nunca", TestKeysWhen3520);
            Run("3.5.20 Teclado: com fluxo num lado e macro no outro, só o lado com a chave ligada acende teclas e mouse; na rodada em que você joga, as teclas do motor não trocam o modo", TestKeysPerSlot3520);
            Run("3.5.20 Controle: Como rodar tem Teclas e cliques sobre o jogo, com a chave do que está no lado (macro ou fluxo), que vale na hora (rodando também); some no autoclique; o link abre a Janela no teclado", TestKeysControle3520);
            Run("3.5.20 Janela: três chaves (gravar, fluxo, macro); Ao rodar um macro vem desligada e é salva; settings antigo sem ela fica desligado", TestKeysJanela3520);
            Run("3.5.20 Página Fluxos: os Ajustes têm a chave dos fluxos (a mesma da Janela) e o caminho para a Janela no teclado", TestKeysFluxos3520);
            Run("3.5.20 Janela: a prévia da pílula tem as medidas, as teclas, as linhas e os botões da pílula de verdade (um lado, dois lados, fluxo com a linha)", TestStripPreview3520);
            Run("3.5.20 Janela, mesma classe: a faixa ao lado do teclado na prévia tem o tamanho da faixa gravando de verdade (mais alta com dois lados)", TestKeysPreviewStrip3520);
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MT_KEYS_3520_QA")))
                Run("3.5.20 QA: fotos do teclado (borda quadro a quadro), do Como rodar e da prévia da pílula", TestKeysPictures3520);
        }

        // ------------------------------------------------------------------
        // Helpers

        private static string Rgb3520(Color c) { return c.R + "," + c.G + "," + c.B; }

        private static void SlotField3520(object slot, string name, object value)
        {
            slot.GetType().GetField(name).SetValue(slot, value);
        }

        // A flow in the slot (as LoadFlowInto leaves it): its main is the slot's macro.
        private static void AsFlow3520(object slot, Macro main)
        {
            string mainPath = Path.Combine(MacroLibrary.Dir, "Principal3520.json");
            SlotField3520(slot, "Macro", main);
            SlotField3520(slot, "Path", mainPath);
            SlotField3520(slot, "FlowMainPath", mainPath);
            SlotField3520(slot, "Flow", new Flow { Name = "Fluxo3520", Main = "Principal3520.json" });
            SlotField3520(slot, "FlowPath", Path.Combine(FlowLibrary.Dir, "Fluxo3520.json"));
        }

        private static void NotFlow3520(object slot, Macro macro)
        {
            SlotField3520(slot, "Macro", macro);
            SlotField3520(slot, "Path", "");
            SlotField3520(slot, "FlowMainPath", "");
            SlotField3520(slot, "Flow", null);
            SlotField3520(slot, "FlowPath", "");
        }

        private static Macro KeysMacro3520()
        {
            var m = new Macro { Name = "Teclas3520", Target = "desktop" };
            m.Steps.Add(KeyStep('W', 0x11, StepKind.Down, 100));
            m.Steps.Add(KeyStep('W', 0x11, StepKind.Up, 100));
            return m;
        }

        private static Macro ClicksMacro3520()
        {
            var m = new Macro { Name = "Cliques3520", Target = "desktop" };
            m.Steps.Add(new Step { X = 1, Y = 1, X2 = 1, Y2 = 1, DelayAfterMs = 100 });
            return m;
        }

        private static object NewNested3520(MainForm form, string type, int slot, string flow, bool mainPlays)
        {
            var t = typeof(MainForm).GetNestedType(type, BindingFlags.NonPublic);
            return Activator.CreateInstance(t, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                                            null, new object[] { form, slot, flow, mainPlays }, null);
        }

        private static void SetFormField3520(MainForm form, string name, object value)
        {
            typeof(MainForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(form, value);
        }

        private static void Key3520(MainForm form, int slot, int vk, int scan, bool down)
        {
            InvokeForm(form, "OnPlayKey", new[] { typeof(int), typeof(Step), typeof(bool), typeof(bool) },
                       slot, KeyStep(vk, scan, StepKind.Tap, 0), down, false);
        }

        private static void Button3520(MainForm form, int slot, bool right, bool down)
        {
            InvokeForm(form, "OnPlayButton", new[] { typeof(int), typeof(bool), typeof(bool) }, slot, right, down);
        }

        private static void ClickControl3520(Control c)
        {
            typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(c, new object[] { EventArgs.Empty });
        }

        // The Janela page on screen, scrolled to its keyboard: the section's
        // title at the top of what the page shows.
        private static void AssertAtKeyboard3520(MainForm form, string how)
        {
            Equal("janela", FormField<string>(form, "_page"), how + " não abriu a página Janela");
            var page = (WindowPage)PageOf(form, "janela");
            int top = page.KeyboardTopForTests - page.Offset;
            Assert(page.MaxOffset > 0, "a página Janela coube inteira: o teste não exerce a rolagem");
            // At the top; or, the page ending soon after it, scrolled to its end with the title in the upper half.
            Assert(page.Offset > 0 && top >= 0 && (top <= Dp.Of(page, 24) || page.Offset == page.MaxOffset) && top < page.ClientSize.Height / 2,
                   how + " não rolou até o Teclado na tela (título a " + top + " px do alto, rolagem " + page.Offset + " de " + page.MaxOffset + ")");
        }

        // ------------------------------------------------------------------
        // The border after a release

        private static void TestKeysTrail3520()
        {
            long now = 0;
            KeysArt.ClockForTests = delegate { return now; };
            try
            {
                var art = new KeysArt();   // 100%, 96 dpi: the border is 2 px
                int w = KeysArt.CapOf('W', 0x11), d = KeysArt.CapOf('D', 0x20);
                Func<int, string> look = delegate(int cap) { var o = art.CapOutline(cap); return Rgb3520(o.Color) + "/" + o.Width; };
                string plain = Rgb3520(KeysArt.PlainEdge) + "/1", green = Rgb3520(KeysArt.GreenEdge) + "/2", white = "255,255,255/2";
                Equal(450, KeysArt.TrailHoldMs, "o tempo da borda inteira não é o combinado");
                Equal(850, KeysArt.TrailMs, "o tempo até a borda sumir não é o combinado");
                Equal(plain, look(w), "W tinha borda antes de qualquer aperto");
                now = 1000;
                art.KeyDown('W', 0x11, "W", 0, false);
                Equal(white, look(w), "W apertada não ficou com a borda branca");
                now = 1100;
                art.KeyUp('W', 0x11, false);
                Equal(white, look(w), "W solta perdeu o branco de uma vez (passa ao verde em 0,2 s)");
                now = 1100 + 100;
                var mid = art.CapOutline(w);
                Assert(mid.Width == 2 && mid.Color != Color.White && mid.Color != KeysArt.GreenEdge,
                       "no meio do branco, a borda não estava entre o branco e o verde: " + look(w));
                now = 1100 + KeysArt.FadeMs;
                Equal(green, look(w), "depois do branco a borda não ficou verde");
                now = 1100 + KeysArt.TrailHoldMs - 1;
                Equal(green, look(w), "a borda verde não ficou inteira até 0,45 s");
                // Going: the colour all the way, the width a pixel at a time.
                now = 1100 + KeysArt.TrailHoldMs + 100;
                var going = art.CapOutline(w);
                Assert(going.Width == 2 && going.Color != KeysArt.GreenEdge && going.Color != KeysArt.PlainEdge,
                       "aos 0,55 s a borda não estava clareando: " + look(w));
                now = 1100 + KeysArt.TrailHoldMs + 200;
                Equal(1, art.CapOutline(w).Width, "na metade do sumiço a borda não afinou para 1 px");
                Assert(art.Animating, "a borda ainda sumindo e o teclado parou de se redesenhar");
                // Still there at 0,80 s (its last milliseconds round to the plain grey).
                now = 1100 + KeysArt.TrailMs - 50;
                Assert(art.CapOutline(w).Color != KeysArt.PlainEdge, "a borda sumiu antes de 0,80 s: " + look(w));
                now = 1100 + KeysArt.TrailMs - 1;
                Assert(art.Animating, "o teclado parou de se redesenhar antes de 0,85 s");
                now = 1100 + KeysArt.TrailMs;
                Equal(plain, look(w), "a borda ficou depois de 0,85 s (era para ser passageira)");
                Assert(!art.Animating, "sem nada mudando, o teclado continuou se redesenhando");
                Equal(plain, look(d), "uma tecla nunca apertada ganhou borda");
                // A key pressed every 280 ms (a macro that repeats it) never loses it.
                now = 5000;
                for (int i = 0; i < 6; i++)
                {
                    art.KeyDown('W', 0x11, "W", 0, false);
                    now += 80;
                    art.KeyUp('W', 0x11, false);
                    for (int t = 0; t < 200; t += 40)
                    {
                        now += 40;
                        Assert(art.CapOutline(w).Color != KeysArt.PlainEdge, "repetida, W perdeu a borda entre um aperto e outro");
                    }
                }
                now += KeysArt.TrailMs;
                Equal(plain, look(w), "depois da última repetição a borda não sumiu");
                // The mouse: the clicked side, for the same time.
                now = 9000;
                art.Button(false, true);
                Equal(white, Rgb3520(art.ButtonOutline(false).Color) + "/" + art.ButtonOutline(false).Width, "o botão esquerdo apertado não ficou com a borda branca");
                now = 9050;
                art.Button(false, false);
                now = 9050 + 300;
                Equal(green, Rgb3520(art.ButtonOutline(false).Color) + "/" + art.ButtonOutline(false).Width, "o botão esquerdo solto não ficou com a borda verde");
                Equal(plain, Rgb3520(art.ButtonOutline(true).Color) + "/" + art.ButtonOutline(true).Width, "o botão direito ganhou borda sem ser clicado");
                now = 9050 + KeysArt.TrailMs;
                Equal(plain, Rgb3520(art.ButtonOutline(false).Color) + "/" + art.ButtonOutline(false).Width, "a borda do botão ficou depois de 0,85 s");
                Assert(!art.Animating, "a borda do mouse sumiu e o teclado continuou se redesenhando");
                // Recording (and the Janela page's keyboard, which is a recording's): the same border.
                var rec = new KeysArt { Recording = true };
                now = 15000; rec.KeyDown('W', 0x11, "W", 0, false);
                now = 15050; rec.KeyUp('W', 0x11, false);
                now = 15050 + 300;
                Equal(green, Rgb3520(rec.CapOutline(w).Color) + "/" + rec.CapOutline(w).Width, "ao gravar, a tecla solta não ganhou a borda verde");
                now = 15050 + KeysArt.TrailMs;
                Equal(plain, Rgb3520(rec.CapOutline(w).Color) + "/" + rec.CapOutline(w).Width, "ao gravar, a borda ficou depois de 0,85 s");
                // Bigger, on a sharper screen: a thicker border, still whole pixels.
                var big = new KeysArt { Size = 1.6f, Dpi = 1.5f };
                now = 20000; big.KeyDown('W', 0x11, "W", 0, false);
                now = 20010; big.KeyUp('W', 0x11, false);
                now = 20300;
                Assert(big.CapOutline(w).Width >= 3 && big.CapOutline(w).Color == KeysArt.GreenEdge, "no tamanho 160% a 150% de escala a borda não engrossou (" + big.CapOutline(w).Width + " px)");
            }
            finally { KeysArt.ClockForTests = null; }
        }

        // The pixels of `art` painted on the overlay's colour key.
        private static Bitmap PaintArt3520(KeysArt art)
        {
            var size = art.Measure();
            var bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(254, 0, 253));
                art.Paint(g, Point.Empty);
            }
            return bmp;
        }

        // Where the green pixels are (none: Rectangle.Empty).
        private static Rectangle GreenBox3520(Bitmap bmp, Rectangle within, out int count)
        {
            count = 0;
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
            var green = KeysArt.GreenEdge;
            var area = Rectangle.Intersect(within, new Rectangle(0, 0, bmp.Width, bmp.Height));
            for (int y = area.Top; y < area.Bottom; y++)
                for (int x = area.Left; x < area.Right; x++)
                {
                    var c = bmp.GetPixel(x, y);
                    if (c.R != green.R || c.G != green.G || c.B != green.B) continue;
                    count++;
                    x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y);
                }
            return count == 0 ? Rectangle.Empty : Rectangle.FromLTRB(x0, y0, x1 + 1, y1 + 1);
        }

        private static void TestKeysTrailPaint3520()
        {
            long now = 0;
            KeysArt.ClockForTests = delegate { return now; };
            try
            {
                var art = new KeysArt();   // 100%, 96 dpi: a key unit is 17 px
                float u = 17f;
                float top = art.ChipRow + 6f;
                var cap = KeysArt.Caps[KeysArt.CapOf('W', 0x11)];
                var key = Rectangle.Round(new RectangleF((cap.X + 0.05f) * u, top + (cap.Y + 0.05f) * u, (cap.W - 0.1f) * u, (cap.H - 0.1f) * u));
                var all = new Rectangle(0, 0, 4000, 4000);
                int n;
                using (var bmp = PaintArt3520(art))
                    Equal(Rectangle.Empty, GreenBox3520(bmp, all, out n), "o teclado sem aperto nenhum tem verde (" + n + " px)");
                now = 1000; art.KeyDown('W', 0x11, "W", 0, false);
                now = 1050; art.KeyUp('W', 0x11, false);
                now = 1050 + 300;
                using (var bmp = PaintArt3520(art))
                {
                    var box = GreenBox3520(bmp, all, out n);
                    Assert(n > key.Width, "a tecla solta não ganhou a borda verde no desenho (" + n + " px verdes)");
                    Assert(Rectangle.Inflate(key, 2, 2).Contains(box), "o verde passou da tecla solta: " + box + " (tecla " + key + ")");
                    Assert(box.Width >= key.Width && box.Height >= key.Height, "o verde não contornou a tecla inteira: " + box + " (tecla " + key + ")");
                }
                now = 1050 + KeysArt.TrailMs;
                using (var bmp = PaintArt3520(art))
                    Equal(Rectangle.Empty, GreenBox3520(bmp, all, out n), "o verde ficou no desenho depois de 0,85 s (" + n + " px)");
                // The mouse's left side.
                float mx = (KeysArt.Width + KeysArt.Gap) * u, my = top + (KeysArt.Height - KeysArt.MouseH) * u;
                var body = Rectangle.Round(new RectangleF(mx + 0.05f * u, my + 0.05f * u, 2.6f * u, 4.3f * u));
                int split = (int)Math.Round(mx + 1.35f * u), line = (int)Math.Round(my + 1.6f * u);
                now = 3000; art.Button(false, true);
                now = 3060; art.Button(false, false);
                now = 3060 + 300;
                using (var bmp = PaintArt3520(art))
                {
                    var box = GreenBox3520(bmp, all, out n);
                    Assert(n > 10, "o lado clicado do mouse não ganhou a borda verde (" + n + " px)");
                    Assert(box.Left >= body.Left - 3 && box.Right <= split + 2 && box.Top >= body.Top - 3 && box.Bottom <= line + 3,
                           "o verde do clique passou do lado esquerdo do mouse: " + box + " (corpo " + body + ", divisão " + split + ", linha " + line + ")");
                }
            }
            finally { KeysArt.ClockForTests = null; }
        }

        // ------------------------------------------------------------------
        // When it shows

        private static void TestKeysWhen3520()
        {
            ResetFormState();
            KeysOverlay.ExcludeForTests = delegate { return true; };
            try
            {
                using (var form = new MainForm())
                {
                    var settings = FormField<Settings>(form, "_settings");
                    Func<string> mode = delegate { return FormField<string>(form, "_keysOverlayMode"); };
                    Action sync = delegate { InvokeForm(form, "SyncKeysOverlay", new Type[0]); };
                    var slot = Slot(form, 0);
                    Assert(settings.KeysOverlayPlay && !settings.KeysOverlayMacro, "as chaves não vieram como de fábrica (fluxo ligada, macro desligada)");
                    // A flow of clicks only: up to 3.5.19 nothing showed before a key.
                    AsFlow3520(slot, ClicksMacro3520());
                    SetRunning(form, 0, true);
                    sync();
                    Equal("play", mode(), "o fluxo só de cliques não mostrou o teclado desde o começo");
                    settings.KeysOverlayPlay = false;
                    settings.KeysOverlayMacro = true;   // a macro's choice says nothing of a flow
                    sync();
                    Equal("", mode(), "com a chave dos fluxos desligada o fluxo mostrou o teclado");
                    settings.KeysOverlayPlay = true;
                    settings.KeysOverlayMacro = false;
                    // A rehearsal where the flow plays, and a round recorded with the flow playing.
                    SetFormField3520(form, "_activeRehearsal", NewNested3520(form, "Rehearsal", 0, "Fluxo3520.json", true));
                    sync();
                    Equal("play", mode(), "o ensaio em que o fluxo joga não mostrou o teclado");
                    settings.KeysOverlayPlay = false;
                    sync();
                    Equal("", mode(), "o ensaio mostrou o teclado com a chave dos fluxos desligada");
                    SetFormField3520(form, "_activeRehearsal", null);
                    settings.KeysOverlayPlay = true;
                    SetFormField3520(form, "_activeTake", NewNested3520(form, "RoundTake", 0, "Fluxo3520.json", true));
                    sync();
                    Equal("play", mode(), "a rodada gravada com o fluxo jogando não mostrou o teclado");
                    SetFormField3520(form, "_activeTake", null);
                    SetRunning(form, 0, false);
                    sync();
                    Equal("", mode(), "o teclado ficou depois do fluxo parar");
                    // A macro: only with its own choice on.
                    NotFlow3520(slot, KeysMacro3520());
                    SetRunning(form, 0, true);
                    sync();
                    Equal("", mode(), "o macro mostrou o teclado com Ao rodar um macro desligada (pela chave dos fluxos?)");
                    settings.KeysOverlayMacro = true;
                    sync();
                    Equal("play", mode(), "Ao rodar um macro ligada e o macro ficou sem o teclado");
                    SetRunning(form, 0, false);
                    sync();
                    // An auto-clicker: never, whatever the choices.
                    NotFlow3520(slot, new Macro { Kind = "autoclick", Target = "desktop", Name = "Auto3520" });
                    settings.KeysOverlayMacro = true;
                    settings.KeysOverlayPlay = true;
                    SetRunning(form, 0, true);
                    sync();
                    Equal("", mode(), "o autoclique mostrou o teclado");
                    SetRunning(form, 0, false);
                    sync();
                }
            }
            finally { KeysOverlay.ExcludeForTests = null; ResetFormState(); }
        }

        private static void TestKeysPerSlot3520()
        {
            ResetFormState();
            KeysOverlay.ExcludeForTests = delegate { return true; };
            MainForm.LiveKeyStateForTests = delegate { return 0; };
            try
            {
                using (var form = new MainForm())
                {
                    var settings = FormField<Settings>(form, "_settings");
                    Func<string> mode = delegate { return FormField<string>(form, "_keysOverlayMode"); };
                    Action sync = delegate { InvokeForm(form, "SyncKeysOverlay", new Type[0]); };
                    // The first slot runs a flow (its choice on), the second a macro (its choice off).
                    AsFlow3520(Slot(form, 0), ClicksMacro3520());
                    var second = Slot(form, 1);
                    SlotField3520(second, "Used", true);
                    NotFlow3520(second, KeysMacro3520());
                    SetRunning(form, 0, true);
                    SetRunning(form, 1, true);
                    sync();
                    Equal("play", mode(), "o fluxo da 1ª vaga não mostrou o teclado");
                    var o = FormField<KeysOverlay>(form, "_keysOverlay");
                    int e = KeysArt.CapOf('E', 0x12), dk = KeysArt.CapOf('D', 0x20), q = KeysArt.CapOf('Q', 0x10);
                    Key3520(form, 1, 'E', 0x12, true);
                    Assert(!o.Art.IsLit(e), "a tecla do macro da 2ª vaga (Ao rodar um macro desligada) acendeu o teclado");
                    Key3520(form, 1, 'E', 0x12, false);
                    Equal(KeysArt.PlainEdge, o.Art.CapOutline(e).Color, "a tecla do macro da 2ª vaga deixou borda");
                    Button3520(form, 1, false, true);
                    Assert(!o.Art.LeftLit, "o clique do macro da 2ª vaga acendeu o mouse");
                    Button3520(form, 1, false, false);
                    Key3520(form, 0, 'E', 0x12, true);
                    Assert(o.Art.IsLit(e), "a tecla do fluxo não acendeu");
                    Key3520(form, 0, 'E', 0x12, false);
                    Assert(!o.Art.IsLit(e) && o.Art.CapOutline(e).Color != KeysArt.PlainEdge, "a tecla do fluxo solta ficou sem a borda");
                    Button3520(form, 0, true, true);
                    Assert(o.Art.RightLit, "o clique do fluxo não acendeu o mouse");
                    Button3520(form, 0, true, false);
                    // The macro's choice on: its keys light too.
                    settings.KeysOverlayMacro = true;
                    Key3520(form, 1, 'D', 0x20, true);
                    Assert(o.Art.IsLit(dk), "com Ao rodar um macro ligada, a tecla do macro não acendeu");
                    Key3520(form, 1, 'D', 0x20, false);
                    // The flow's choice off, the macro's on: the flow's keys stay out.
                    settings.KeysOverlayPlay = false;
                    sync();
                    Equal("play", mode(), "com a chave dos macros ligada, o macro da 2ª vaga ficou sem o teclado");
                    Key3520(form, 0, 'Q', 0x10, true);
                    Assert(!o.Art.IsLit(q), "com a chave dos fluxos desligada, a tecla do fluxo acendeu");
                    Key3520(form, 0, 'Q', 0x10, false);
                    // The person plays a round: the keyboard reads the keys
                    // itself; the player's keys do not switch it to the macro's.
                    settings.KeysOverlayPlay = true;
                    settings.KeysOverlayMacro = false;
                    SetRunning(form, 1, false);
                    SetFormField3520(form, "_activeTake", NewNested3520(form, "RoundTake", 0, "Fluxo3520.json", false));
                    sync();
                    Equal("live", mode(), "a rodada em que você joga não ficou no modo que lê as teclas");
                    Key3520(form, 0, 'E', 0x12, true);
                    Equal("live", mode(), "uma tecla do motor trocou o teclado da rodada para o modo do macro");
                    Key3520(form, 0, 'E', 0x12, false);
                    SetFormField3520(form, "_activeTake", null);
                    SetRunning(form, 0, false);
                    sync();
                    Equal("", mode(), "o teclado ficou depois de tudo parar");
                }
            }
            finally
            {
                KeysOverlay.ExcludeForTests = null;
                MainForm.LiveKeyStateForTests = null;
                ResetFormState();
            }
        }

        // ------------------------------------------------------------------
        // Where it is chosen

        private static void TestKeysControle3520()
        {
            ResetFormState();
            KeysOverlay.ExcludeForTests = delegate { return true; };
            var s = new Settings { RailMode = "icons", Target = "desktop", AlwaysOnTop = false, DrawerOpen = true, DrawerTab = "run", OpenMode = "last" };
            Assert(s.Save(), "não consegui preparar as configurações do teste: " + Settings.LastSaveError);
            string macroPath = SaveMacro(ClientMacro("Teclado3520", 3), "Teclado3520");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(100);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, macroPath);
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, true);
                    PumpFor(60);
                    var settings = FormField<Settings>(form, "_settings");
                    var choice = FormField<KeysOverlayChoice>(form, "kbChoice");
                    var cap = FormField<TextLabel>(form, "lblKbCap");
                    var keys = FormField<KvBlock>(form, "kvKeys");
                    var tip = FormField<Control>(form, "tipRun");
                    Func<string> mode = delegate { return FormField<string>(form, "_keysOverlayMode"); };
                    Assert(OwnVisibleState(choice) && OwnVisibleState(cap) && choice.Visible, "a chave do teclado não apareceu no Como rodar do macro");
                    Equal("Teclas e cliques sobre o jogo", cap.Text, "o título da seção");
                    Equal("Mostrar ao rodar um macro", choice.Title, "a chave do macro");
                    StringContains(choice.Note, "Vale para todos os macros", "a nota da chave do macro");
                    Assert(!choice.Switch.Checked, "a chave dos macros veio ligada");
                    Assert(cap.Top >= keys.Bottom && choice.Top > cap.Bottom && tip.Top >= choice.Bottom,
                           "a chave do teclado não ficou entre a tecla dele e a nota: tecla " + keys.Bounds + ", título " + cap.Bounds + ", bloco " + choice.Bounds + ", nota " + tip.Bounds);
                    Equal(null, choice.CutReport(), "o bloco do teclado ficou cortado");
                    Assert(choice.Link.Bottom <= choice.Height && choice.Switch.Right <= choice.Width, "o link ou a chave saíram do bloco");
                    // It is the Janela page's choice: saved, and right away while a macro runs.
                    choice.Switch.Checked = true;
                    Assert(settings.KeysOverlayMacro && Settings.Load().KeysOverlayMacro, "ligar no Controle não ligou (ou não salvou) Ao rodar um macro");
                    Assert(settings.KeysOverlayPlay, "a chave dos macros mexeu na dos fluxos");
                    choice.Switch.Checked = false;
                    SetRunning(form, 0, true);
                    InvokeForm(form, "SyncKeysOverlay", new Type[0]);
                    Equal("", mode(), "desligada, o macro rodando mostrou o teclado");
                    choice.Switch.Checked = true;
                    Equal("play", mode(), "ligar com o macro rodando não mostrou o teclado na hora");
                    choice.Switch.Checked = false;
                    Equal("", mode(), "desligar com o macro rodando não escondeu o teclado na hora");
                    SetRunning(form, 0, false);
                    InvokeForm(form, "SyncKeysOverlay", new Type[0]);
                    // A flow in the slot: the flows' choice.
                    AsFlow3520(Slot(form, 0), ClientMacro("Principal3520", 3));
                    InvokeForm(form, "RefreshAll", new Type[0]);
                    PumpFor(30);
                    Equal("Mostrar ao rodar ou testar um fluxo", choice.Title, "a chave com um fluxo no lado");
                    Assert(choice.Switch.Checked == settings.KeysOverlayPlay && settings.KeysOverlayPlay, "a chave do fluxo não mostrou Ao rodar ou testar um fluxo");
                    choice.Switch.Checked = false;
                    Assert(!settings.KeysOverlayPlay && !Settings.Load().KeysOverlayPlay, "desligar com um fluxo na vaga não desligou a chave dos fluxos");
                    Assert(!settings.KeysOverlayMacro, "a chave do fluxo mexeu na dos macros");
                    choice.Switch.Checked = true;
                    // An auto-clicker: no keyboard to choose.
                    NotFlow3520(Slot(form, 0), new Macro { Kind = "autoclick", Target = "desktop", Name = "Auto3520" });
                    InvokeForm(form, "RefreshAll", new Type[0]);
                    PumpFor(30);
                    Assert(!OwnVisibleState(choice) && !OwnVisibleState(cap), "a chave do teclado ficou no autoclique");
                    // Back to the macro: the link leads to the Janela page, at its keyboard.
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, macroPath);
                    PumpFor(30);
                    Assert(OwnVisibleState(choice), "a chave do teclado não voltou com o macro");
                    ClickControl3520(choice.Link);
                    PumpFor(60);
                    AssertAtKeyboard3520(form, "tamanho e lugar em Janela (Controle)");
                    GoTo(form, "controle");
                    form.Hide();
                }
            }
            finally
            {
                KeysOverlay.ExcludeForTests = null;
                DeleteMacros("Teclado3520");
                ResetFormState();
            }
        }

        private static void TestKeysJanela3520()
        {
            ResetFormState();
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(100);
                    GoTo(form, "janela");
                    PumpFor(60);
                    var page = (WindowPage)PageOf(form, "janela");
                    var settings = FormField<Settings>(form, "_settings");
                    var card = PageField<RowCard>(page, "_keysCard");
                    var titles = new List<string>();
                    foreach (var r in card.Rows) titles.Add(r.Title.Text);
                    Equal("Ao gravar|Ao rodar ou testar um fluxo|Ao rodar um macro", string.Join("|", titles.GetRange(0, 3).ToArray()), "as três chaves do teclado na Janela");
                    StringContains(card.Rows[2].Desc.Text, "mesmo num macro só de cliques", "a chave dos macros não diz que acende os cliques");
                    var macro = PageField<ToggleSwitch>(page, "_keysMacro");
                    Assert(!macro.Checked && !settings.KeysOverlayMacro, "Ao rodar um macro veio ligada");
                    macro.Checked = true;
                    Assert(settings.KeysOverlayMacro, "ligar Ao rodar um macro não mudou a configuração");
                    page.LeavePage();
                    Assert(Settings.Load().KeysOverlayMacro, "Ao rodar um macro não foi salva");
                    Assert(PageField<ToggleSwitch>(page, "_keysRecord").Checked && PageField<ToggleSwitch>(page, "_keysPlay").Checked, "as outras chaves mudaram junto");
                    GoTo(form, "controle");
                    form.Hide();
                }
                // A settings.json of 3.5.19 has no such key: off, the others as they were.
                var old = new Settings { KeysOverlayMacro = true, KeysOverlayPlay = false };
                Assert(old.Save(), "não consegui gravar o settings de teste: " + Settings.LastSaveError);
                string text = File.ReadAllText(Settings.FilePath);
                int at = text.IndexOf("\"KeysOverlayMacro\"", StringComparison.Ordinal);
                Assert(at >= 0, "o settings.json não guardou a chave nova");
                string without = System.Text.RegularExpressions.Regex.Replace(text, "\"KeysOverlayMacro\"\\s*:\\s*true\\s*,?", "");
                Assert(without.IndexOf("KeysOverlayMacro", StringComparison.Ordinal) < 0, "não consegui tirar a chave nova do arquivo de teste");
                File.WriteAllText(Settings.FilePath, without);
                var loaded = Settings.Load();
                Assert(!loaded.KeysOverlayMacro, "um settings antigo (sem a chave) ligou Ao rodar um macro");
                Assert(!loaded.KeysOverlayPlay, "um settings antigo perdeu a chave dos fluxos que tinha");
            }
            finally { ResetFormState(); }
        }

        private static void TestKeysFluxos3520()
        {
            ResetFormState();
            FreshFlows();
            try
            {
                SaveMacro(ClientMacro("Principal3520", 3), "Principal3520");
                string flowPath = FlowLibrary.Save(new Flow { Name = "Fluxo3520", Main = "Principal3520.json" }, "Fluxo3520");
                var settings0 = new Settings { RailMode = "icons", Target = "desktop", AlwaysOnTop = false, PreparedFlow = Path.GetFileName(flowPath) };
                Assert(settings0.Save(), "não consegui preparar as configurações do teste");
                WithFlowsPage35(delegate(MainForm form, FlowsPage page)
                {
                    ShowPaneTab3515(page, 0);
                    PumpFor(60);
                    var settings = FormField<Settings>(form, "_settings");
                    var line = PageField<SettingLine>(page, "_keysLine");
                    var keysOn = PageField<ToggleSwitch>(page, "_keysOn");
                    var photos = PageField<Control>(page, "_photosCap");
                    var loop = PageField<Control>(page, "_loop");
                    Assert(OwnVisibleState(line) && line.Visible && keysOn.Visible, "os Ajustes do fluxo não mostraram a chave do teclado");
                    Equal("Mostrar teclas e cliques sobre o jogo", line.Caption, "a chave da página Fluxos");
                    StringContains(line.Hint, "testar", "a chave não diz que vale no teste");
                    Assert(keysOn.Checked && settings.KeysOverlayPlay, "a chave dos fluxos não veio ligada");
                    Assert(line.Top >= loop.Bottom && photos.Top >= line.Bottom, "a chave não ficou entre Até quando e as fotos: " + loop.Bounds + " / " + line.Bounds + " / " + photos.Bounds);
                    Equal(null, line.CutReport(), "a linha do teclado ficou cortada na página Fluxos");
                    keysOn.Checked = false;
                    Assert(!settings.KeysOverlayPlay && !Settings.Load().KeysOverlayPlay, "desligar na página Fluxos não desligou (ou não salvou) a chave dos fluxos");
                    Assert(!settings.KeysOverlayMacro, "a chave dos fluxos mexeu na dos macros");
                    keysOn.Checked = true;
                    Assert(settings.KeysOverlayPlay, "religar na página Fluxos não religou");
                    Assert(line.Way.Visible && line.ClientRectangle.Contains(line.Way.Bounds), "o caminho para a Janela ficou fora da linha: " + line.Way.Bounds + " em " + line.Size);
                    ClickControl3520(line.Way);
                    PumpFor(60);
                    AssertAtKeyboard3520(form, "Tamanho e lugar (Fluxos)");
                    Assert(PageField<ToggleSwitch>(PageOf(form, "janela"), "_keysPlay").Checked, "a Janela não mostrou a mesma chave dos fluxos");
                });
            }
            finally
            {
                FreshFlows();
                DeleteMacros("Principal3520");
                ResetFormState();
            }
        }

        // ------------------------------------------------------------------
        // The Janela page's picture of the strip

        private static void TestStripPreview3520()
        {
            ResetFormState();
            FreshFlows();
            try
            {
                string mainPath = SaveMacro(ClientMacro("Principal3520", 3), "Principal3520");
                string flowPath = FlowLibrary.Save(new Flow { Name = "Fluxo3520 com um nome que alarga a pílula", Main = "Principal3520.json" }, "Fluxo3520");
                for (int variant = 1; variant <= 3; variant++)   // one slot; two slots; two slots with a flow in the first
                {
                    ResetFormState();
                    var s = new Settings
                    {
                        RailMode = "icons", Target = "desktop", AlwaysOnTop = false, TwoSlots = variant > 1, CompactOpacity = 100,
                        RecordKey = new Hotkey(0, Keys.F14), PlayKey = new Hotkey(0, Keys.F13), PlayKey2 = new Hotkey(0, Keys.F15)
                    };
                    Assert(s.Save(), "não consegui preparar as configurações do teste: " + Settings.LastSaveError);
                    string label = variant == 1 ? "uma vaga" : variant == 2 ? "duas vagas" : "duas vagas, fluxo";
                    using (var form = new MainForm())
                    {
                        form.Opacity = 0;
                        form.Show();
                        PumpFor(100);
                        if (variant < 3) InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, mainPath);
                        else
                        {
                            string why;
                            Assert(((IPageHost)form).UseFlow(flowPath, out why), "o fluxo não entrou na vaga: " + why);
                        }
                        PumpFor(30);
                        GoTo(form, "janela");
                        PumpFor(60);
                        var page = (WindowPage)PageOf(form, "janela");
                        var preview = PageField<WindowPreview>(page, "_preview");
                        var scene = preview.Scene();
                        var theme = FormField<Theme>(form, "_theme");
                        Equal(preview.PreferredHeight, preview.Height, "a prévia não ficou da altura que a pílula pede (" + label + ")");
                        Assert(preview.Height >= scene.Size.Height + Dp.Of(preview, 22), "a pílula não coube na prévia (" + label + ")");
                        Bitmap picture = new Bitmap(preview.Width, preview.Height, PixelFormat.Format32bppArgb);
                        using (var g = Graphics.FromImage(picture)) { g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; preview.Render(g); }
                        GoTo(form, "controle");
                        PumpFor(30);
                        // The same slots on the real strip, the first one mid-run.
                        var slot = Slot(form, 0);
                        SlotField3520(slot, "Cycles", 12);
                        SlotField3520(slot, "Elapsed", TimeSpan.FromSeconds(41));
                        if (variant == 3)
                        {
                            var flow = (Flow)slot.GetType().GetField("Flow").GetValue(slot);
                            var macro = (Macro)slot.GetType().GetField("Macro").GetValue(slot);
                            SlotField3520(slot, "Track", new FlowRunTrack(flow, (string)slot.GetType().GetField("FlowPath").GetValue(slot), macro.Name, 0));
                        }
                        SetRunning(form, 0, true);
                        try
                        {
                            InvokeForm(form, "EnterCompact", new Type[0]);
                            InvokeForm(form, "UpdateCompact", new Type[0]);
                            PumpFor(40);
                            Equal(scene.Size, form.ClientSize, "o tamanho da pílula da prévia não é o da pílula de verdade (" + label + ")");
                            Equal(scene.Corner, (int)typeof(ChromeForm).GetField("CornerRadius", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form),
                                  "o arredondado da pílula da prévia não é o da de verdade (" + label + ")");
                            Equal(scene.Dots[0], FormField<Control>(form, "dotCompact").Bounds, "o ponto da 1ª linha (" + label + ")");
                            Equal(scene.Stops[0], FormField<Control>(form, "btnCompactStop").Bounds, "o botão de parar da 1ª linha (" + label + ")");
                            Equal(scene.Expand, FormField<Control>(form, "btnCompactExpand").Bounds, "o botão de voltar à janela (" + label + ")");
                            var key1 = FormField<TextLabel>(form, "lblCompactKey");
                            Equal("F13", key1.Text, "a pílula de verdade não mostrou a tecla da 1ª vaga (" + label + ")");
                            Equal("F13", preview.Sample.Rows[0].Key, "a prévia não mostrou a tecla da 1ª vaga (" + label + ")");
                            Equal(scene.Keys[0], key1.Bounds, "a tecla da 1ª linha (" + label + ")");
                            var main1 = FormField<TextLabel>(form, "lblCompactMain");
                            Equal(main1.Text, scene.MainTexts[0], "as palavras da 1ª linha (" + label + ")");
                            Equal(main1.Bounds, scene.Mains[0], "o lugar das palavras da 1ª linha (" + label + ")");
                            if (variant > 1)
                            {
                                Equal(scene.Dots[1], FormField<Control>(form, "dotCompact2").Bounds, "o ponto da 2ª linha (" + label + ")");
                                Equal(scene.Stops[1], FormField<Control>(form, "btnCompactStop2").Bounds, "o botão da 2ª linha (" + label + ")");
                                var key2 = FormField<TextLabel>(form, "lblCompact2Key");
                                Equal("F15", key2.Text, "a pílula de verdade não mostrou a tecla da 2ª vaga (" + label + ")");
                                Equal(scene.Keys[1], key2.Bounds, "a tecla da 2ª linha (" + label + ")");
                                var main2 = FormField<TextLabel>(form, "lblCompact2Main");
                                Equal(main2.Text, scene.MainTexts[1], "as palavras da 2ª linha (" + label + ")");
                            }
                            var line = FormField<FlowStripLine>(form, "flowLine1");
                            if (variant == 3)
                            {
                                Assert(OwnVisibleState(line), "a pílula de verdade ficou sem a linha do fluxo");
                                Equal(line.Bounds, scene.Line, "a linha do fluxo (" + label + ")");
                                Equal(line.Value.ToString(), preview.Sample.Line.ToString(), "as palavras da linha do fluxo");
                                Equal(line.SlotNumber, scene.LineSlot, "o número da vaga na linha do fluxo");
                            }
                            else Assert(scene.Line.IsEmpty && !OwnVisibleState(line), "uma linha de fluxo sem fluxo (" + label + ")");
                        }
                        finally
                        {
                            InvokeForm(form, "ExitCompact", new Type[0]);
                            SetRunning(form, 0, false);
                            SlotField3520(slot, "Track", null);
                        }
                        // The picture itself: the buttons where the strip has them, in their colours.
                        using (picture)
                        {
                            var at = new Point(preview.Width - Dp.Of(preview, 14) - scene.Size.Width, (preview.Height - scene.Size.Height) / 2);
                            Func<Rectangle, Color> inside = delegate(Rectangle r) { return picture.GetPixel(at.X + r.X + 4, at.Y + r.Y + 4); };
                            Equal(Rgb3520(theme.Danger), Rgb3520(inside(scene.Stops[0])), "a prévia não desenhou o botão de parar onde a pílula o tem (" + label + ")");
                            Equal(Rgb3520(theme.Surface), Rgb3520(inside(scene.Expand)), "a prévia não desenhou o botão de voltar onde a pílula o tem (" + label + ")");
                            if (variant > 1)
                                Equal(Rgb3520(Theme.Blend(theme.Accent, theme.Background, 0.55)), Rgb3520(inside(scene.Stops[1])),
                                      "a prévia não desenhou o Rodar apagado da 2ª vaga vazia (" + label + ")");
                            int ink = 0;
                            var k = scene.Keys[0];
                            for (int y = k.Top; y < k.Bottom; y++)
                                for (int x = k.Left; x < k.Right; x++)
                                {
                                    var c = picture.GetPixel(at.X + x, at.Y + y);
                                    if (Math.Abs(c.R - theme.TextSecondary.R) + Math.Abs(c.G - theme.TextSecondary.G) + Math.Abs(c.B - theme.TextSecondary.B) < 90) ink++;
                                }
                            Assert(ink >= 6, "a prévia não escreveu a tecla ao lado do botão (" + label + ", " + ink + " px)");
                        }
                        form.Hide();
                    }
                }
            }
            finally
            {
                FreshFlows();
                DeleteMacros("Principal3520");
                ResetFormState();
            }
        }

        // The keyboard's preview draws the strip (as it is while recording)
        // in its corner, and places the keyboard beside it: the size the real
        // strip has then (CompactSize with the recording line).
        private static void TestKeysPreviewStrip3520()
        {
            for (int two = 0; two <= 1; two++)
            {
                ResetFormState();
                var s = new Settings { RailMode = "icons", Target = "desktop", AlwaysOnTop = false, TwoSlots = two == 1, Corner = "tr" };
                Assert(s.Save(), "não consegui preparar as configurações do teste");
                try
                {
                    using (var form = new MainForm())
                    {
                        form.Opacity = 0;
                        form.Show();
                        PumpFor(100);
                        GoTo(form, "janela");
                        PumpFor(60);
                        var preview = PageField<KeysPreview>(PageOf(form, "janela"), "_keysPreview");
                        float k = preview.Width / 1920f;
                        var drawn = preview.StripRect(k);
                        GoTo(form, "controle");
                        SetFormField3520(form, "_recording", true);
                        Size real;
                        try { real = (Size)typeof(MainForm).GetProperty("CompactSize", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form, null); }
                        finally { SetFormField3520(form, "_recording", false); }
                        float dpi = form.DeviceDpi / 96f;
                        string label = two == 1 ? "duas vagas" : "uma vaga";
                        Assert(Math.Abs(drawn.Width - real.Width / dpi * k) <= 1.01f && Math.Abs(drawn.Height - real.Height / dpi * k) <= 1.01f,
                               "a faixa da prévia do teclado (" + drawn.Size + " a " + k.ToString("0.000") + ") não tem o tamanho da faixa gravando (" + real + ", " + label + ")");
                        form.Hide();
                    }
                }
                finally { ResetFormState(); }
            }
        }

        // ------------------------------------------------------------------
        // QA: pictures (MT_KEYS_3520_QA=<folder>)

        private static void TestKeysPictures3520()
        {
            string dir = Environment.GetEnvironmentVariable("MT_KEYS_3520_QA");
            Directory.CreateDirectory(dir);
            long now = 0;
            KeysArt.ClockForTests = delegate { return now; };
            try
            {
                // One key, frame by frame, 4x (the study's frames).
                int[] at = { 80, 150 + 70, 150 + 300, 150 + 440, 150 + 600, 150 + 700, 150 + 870 };
                string[] names = { "1-apertada", "2-solta", "3-0,30s", "4-0,45s", "5-0,60s", "6-0,70s", "7-0,85s" };
                for (int i = 0; i < at.Length; i++)
                {
                    var art = new KeysArt();
                    now = 0; art.KeyDown('W', 0x11, "W", 0, false);
                    if (at[i] >= 150) { now = 150; art.KeyUp('W', 0x11, false); }
                    now = at[i];
                    using (var bmp = PaintArt3520(art))
                    {
                        var crop = new Rectangle(17, art.ChipRow + 6 + 34, 70, 22);
                        using (var big = new Bitmap(crop.Width * 4, crop.Height * 4))
                        using (var g = Graphics.FromImage(big))
                        {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                            g.DrawImage(bmp, new Rectangle(0, 0, big.Width, big.Height), crop, GraphicsUnit.Pixel);
                            big.Save(Path.Combine(dir, "borda-" + names[i] + ".png"), ImageFormat.Png);
                        }
                    }
                }
                // The whole keyboard at the person's size: W just let go, the left button clicked.
                var full = new KeysArt { Size = 1.6f };
                now = 0; full.KeyDown('W', 0x11, "W", 0, false); full.Button(false, true);
                now = 100; full.KeyUp('W', 0x11, false); full.Button(false, false);
                full.KeyDown('D', 0x20, "D", 3000, false);
                now = 400;
                using (var bmp = PaintArt3520(full)) bmp.Save(Path.Combine(dir, "teclado-160.png"), ImageFormat.Png);
            }
            finally { KeysArt.ClockForTests = null; }

            ResetFormState();
            FreshFlows();
            try
            {
                string mainPath = SaveMacro(ClientMacro("Principal3520", 3), "Principal3520");
                string flowPath = FlowLibrary.Save(new Flow { Name = "Evento3520", Main = "Principal3520.json" }, "Evento3520");
                var s = new Settings { RailMode = "icons", Target = "desktop", AlwaysOnTop = false, DrawerOpen = true, DrawerTab = "run", OpenMode = "last",
                                       TwoSlots = true, CompactOpacity = 100, PlayKey = new Hotkey(0, Keys.F13), PlayKey2 = new Hotkey(0, Keys.F15) };
                Assert(s.Save(), "não consegui preparar as configurações do teste");
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(100);
                    InvokeForm(form, "LoadIntoSelected", new[] { typeof(string) }, mainPath);
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, true);
                    PumpFor(80);
                    using (var bmp = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height)); bmp.Save(Path.Combine(dir, "controle-macro.png"), ImageFormat.Png); }
                    string why;
                    Assert(((IPageHost)form).UseFlow(flowPath, out why), "o fluxo não entrou na vaga: " + why);
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, true);
                    PumpFor(80);
                    using (var bmp = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height)); bmp.Save(Path.Combine(dir, "controle-fluxo.png"), ImageFormat.Png); }
                    GoTo(form, "janela");
                    PumpFor(80);
                    var page = (WindowPage)PageOf(form, "janela");
                    var preview = PageField<WindowPreview>(page, "_preview");
                    using (var bmp = new Bitmap(preview.Width, preview.Height, PixelFormat.Format32bppArgb))
                    {
                        using (var g = Graphics.FromImage(bmp)) { g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; preview.Render(g); }
                        bmp.Save(Path.Combine(dir, "janela-previa-fluxo.png"), ImageFormat.Png);
                    }
                    page.ShowKeyboard();
                    PumpFor(60);
                    using (var bmp = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height)); bmp.Save(Path.Combine(dir, "janela-teclado.png"), ImageFormat.Png); }
                    GoTo(form, "controle");
                    // The real strip, mid-run, for the comparison.
                    var slot = Slot(form, 0);
                    SlotField3520(slot, "Cycles", 12);
                    SlotField3520(slot, "Elapsed", TimeSpan.FromSeconds(41));
                    var flow = (Flow)slot.GetType().GetField("Flow").GetValue(slot);
                    var macro = (Macro)slot.GetType().GetField("Macro").GetValue(slot);
                    SlotField3520(slot, "Track", new FlowRunTrack(flow, (string)slot.GetType().GetField("FlowPath").GetValue(slot), macro.Name, 0));
                    SetRunning(form, 0, true);
                    try
                    {
                        InvokeForm(form, "EnterCompact", new Type[0]);
                        InvokeForm(form, "UpdateCompact", new Type[0]);
                        PumpFor(60);
                        using (var bmp = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height)); bmp.Save(Path.Combine(dir, "pilula-de-verdade-fluxo.png"), ImageFormat.Png); }
                    }
                    finally
                    {
                        InvokeForm(form, "ExitCompact", new Type[0]);
                        SetRunning(form, 0, false);
                        SlotField3520(slot, "Track", null);
                    }
                    form.Hide();
                }
            }
            finally
            {
                FreshFlows();
                DeleteMacros("Principal3520");
                ResetFormState();
            }
        }
    }
}
