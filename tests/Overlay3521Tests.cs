using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterOverlay3521Tests()
        {
            Run("3.5.21 teclado: dois produtores seguram a mesma tecla e mouse; soltar ou pausar um preserva o outro", TestKeysProducers3521);
            Run("3.5.21 teclado: desativar, parar ou trocar uma vaga limpa apenas sua contribuicao; mudar de modo limpa todas", TestKeysProducerLifecycle3521);
            Run("3.5.21 previa: pilula longa cabe na janela estreita em 100, 125, 150 e 200 por cento sem alterar a cena real", TestPillPreviewFit3521);
        }

        private static void TestKeysProducers3521()
        {
            long now = 1000;
            KeysArt.ClockForTests = delegate { return now; };
            try
            {
                var art = new KeysArt();
                int w = KeysArt.CapOf('W', 0x11);
                art.KeyDown(0, 'W', 0x11, "W", 3000, false);
                art.KeyDown(1, 'W', 0x11, "W", 5000, false);
                art.Button(0, false, true); art.Button(1, false, true);
                art.Button(0, true, true); art.Button(1, true, true);
                now += 250;
                art.KeyUp(1, 'W', 0x11, false);
                art.Button(1, false, false); art.Button(1, true, false);
                Assert(art.IsLit(w) && art.LeftLit && art.RightLit, "soltar a vaga 1 apagou entradas ainda seguradas pela vaga 0");
                Equal(1, art.Chips().Count, "a soltura tirou o chip errado ou manteve o chip da vaga solta");
                art.KeyUp(1, 'W', 0x11, false); // unknown release must not consume another producer
                Assert(art.IsLit(w), "uma soltura repetida consumiu o aperto de outra vaga");
                art.KeyDown(1, 'W', 0x11, "W", 5000, false);
                now += 250;
                art.KeyUp(0, 'W', 0x11, true);
                Assert(art.IsLit(w), "pausar uma vaga apagou a tecla da outra");
                Assert(art.Chips().Count == 2, "a pausa perdeu o tempo proprio de uma das vagas");
                now += 100;
                art.KeyDown(0, 'W', 0x11, "W", 3000, true);
                art.ClearProducer(1);
                Assert(art.IsLit(w) && art.LeftLit && art.RightLit, "limpar um produtor apagou o outro");
                art.KeyUp(0, 'W', 0x11, false);
                art.Button(0, false, false); art.Button(0, true, false);
                Assert(!art.IsLit(w) && !art.LeftLit && !art.RightLit, "a ultima soltura deixou entrada acesa");
                now += KeysArt.TrailMs + 1;
                Assert(!art.Animating && art.Chips().Count == 0, "sem produtores o desenho continuou animando");
                // The unchanged producer-less API is used by recording, live input and preview.
                art.KeyDown('D', 0x20, "D", 0, false);
                art.Button(false, true);
                art.ClearProducer(0);
                Assert(art.IsLit(KeysArt.CapOf('D', 0x20)) && art.LeftLit, "limpar uma vaga apagou a entrada de gravacao/previa");
                art.Clear();
                now += KeysArt.TrailMs + 1;
                Assert(!art.Animating && !art.LeftLit && art.Chips().Count == 0, "Clear deixou contribuicoes para o proximo modo");
            }
            finally { KeysArt.ClockForTests = null; }
        }

        private static void TestKeysProducerLifecycle3521()
        {
            ResetFormState();
            KeysOverlay.ExcludeForTests = delegate { return true; };
            MainForm.LiveKeyStateForTests = delegate { return 0; };
            long now = 1000;
            KeysArt.ClockForTests = delegate { return now; };
            try
            {
                using (var form = new MainForm())
                {
                    var settings = FormField<Settings>(form, "_settings");
                    settings.KeysOverlayPlay = settings.KeysOverlayMacro = true;
                    AsFlow3520(Slot(form, 0), KeysMacro3520());
                    var second = Slot(form, 1);
                    SlotField3520(second, "Used", true);
                    var macro = KeysMacro3520(); macro.Target = "adb";
                    NotFlow3520(second, macro);
                    SetRunning(form, 0, true); SetRunning(form, 1, true);
                    Action sync = delegate { InvokeForm(form, "SyncKeysOverlay", new Type[0]); };
                    sync();
                    var art = FormField<KeysOverlay>(form, "_keysOverlay").Art;
                    int w = KeysArt.CapOf('W', 0x11), d = KeysArt.CapOf('D', 0x20), a = KeysArt.CapOf('A', 0x1e);
                    Key3520(form, 0, 'W', 0x11, true); Key3520(form, 1, 'W', 0x11, true);
                    Button3520(form, 0, false, true); Button3520(form, 1, false, true);
                    Key3520(form, 1, 'W', 0x11, false); Button3520(form, 1, false, false);
                    Assert(art.IsLit(w) && art.LeftLit, "o handler de uma vaga soltou o desenho da outra");
                    Key3520(form, 1, 'D', 0x20, true); Button3520(form, 1, true, true);
                    settings.KeysOverlayMacro = false;
                    form.KeysOverlayChoiceChanged();
                    Equal("play", FormField<string>(form, "_keysOverlayMode"), "desligar uma escolha escondeu o teclado da outra vaga");
                    Assert(!art.IsLit(d) && !art.RightLit && art.IsLit(w) && art.LeftLit,
                           "desligar a escolha deixou sua tecla/botao presos ou limpou os da outra vaga");
                    Key3520(form, 1, 'D', 0x20, false); Button3520(form, 1, true, false);
                    Key3520(form, 0, 'W', 0x11, false); Button3520(form, 0, false, false);
                    now += KeysArt.TrailMs + 1;
                    Assert(!art.Animating && art.Chips().Count == 0, "a escolha desligada deixou a repintura ativa");
                    // The release itself also clears a producer that just became ineligible.
                    settings.KeysOverlayMacro = true; sync();
                    Key3520(form, 1, 'D', 0x20, true); Button3520(form, 1, true, true);
                    settings.KeysOverlayMacro = false;
                    Key3520(form, 1, 'D', 0x20, false);
                    Assert(!art.IsLit(d), "a propria soltura da tecla inelegivel nao retirou o aperto registrado");
                    Button3520(form, 1, true, false);
                    Assert(!art.IsLit(d) && !art.RightLit, "a soltura de uma vaga agora inelegivel foi descartada");
                    settings.KeysOverlayMacro = true; sync();
                    Key3520(form, 0, 'W', 0x11, true); Key3520(form, 1, 'D', 0x20, true);
                    SetRunning(form, 1, false); sync();
                    Assert(art.IsLit(w) && !art.IsLit(d), "parar uma vaga manteve sua contribuicao ou apagou a outra");
                    SetRunning(form, 1, true); sync();
                    Key3520(form, 1, 'D', 0x20, true);
                    int generation = (int)second.GetType().GetField("RunId").GetValue(second);
                    SlotField3520(second, "RunId", generation + 1);
                    sync();
                    Assert(art.IsLit(w) && !art.IsLit(d), "trocar a execucao preservou entrada da geracao antiga");
                    Key3520(form, 1, 'A', 0x1e, true);
                    Assert(art.IsLit(a), "a nova execucao nao pode mais acender o teclado");
                    SetFormField3520(form, "_activeTake", NewNested3520(form, "RoundTake", 0, "Fluxo3520.json", false));
                    sync();
                    Equal("live", FormField<string>(form, "_keysOverlayMode"), "nao entrou no modo da pessoa jogando");
                    Assert(!art.IsLit(w) && !art.IsLit(a) && art.Chips().Count == 0, "mudar de modo deixou entradas do motor");
                    SetFormField3520(form, "_activeTake", null);
                    SetRunning(form, 0, false); SetRunning(form, 1, false); sync();
                    now += KeysArt.TrailMs + 1;
                    Assert(!art.Animating, "parar tudo nao encerrou a animacao");
                }
            }
            finally
            {
                KeysOverlay.ExcludeForTests = null;
                MainForm.LiveKeyStateForTests = null;
                KeysArt.ClockForTests = null;
                ResetFormState();
            }
        }

        private static void TestPillPreviewFit3521()
        {
            ResetFormState();
            var settings = new Settings { RailMode = "pinned", FlowsWide = true, TwoSlots = true, AlwaysOnTop = false, CompactOpacity = 100 };
            Assert(settings.Save(), "nao preparou configuracoes isoladas");
            try
            {
                using (var form = new MainForm())
                {
                    form.WorkAreaForTests = delegate { return new Rectangle(0, 0, 760, 560); };
                    form.Opacity = 0;
                    form.Show(); PumpFor(100);
                    AsFlow3520(Slot(form, 0), ClicksMacro3520());
                    var flow = (Flow)Slot(form, 0).GetType().GetField("Flow").GetValue(Slot(form, 0));
                    flow.Name = "Evento muito longo de exemplo para conferir a largura da pilula no aplicativo";
                    GoTo(form, "janela"); PumpFor(60);
                    var preview = PageField<WindowPreview>(PageOf(form, "janela"), "_preview");
                    var scene = preview.Scene();
                    var actual = preview.PillBounds(scene.Size);
                    Assert(scene.Size.Width > preview.Width, "fixture nao exercita uma pilula maior do que a previa");
                    Assert(new Rectangle(Point.Empty, preview.Size).Contains(actual), "a pilula da janela estreita ainda ficou cortada: " + actual);
                    Equal(scene.Size, preview.Scene().Size, "o ajuste da previa alterou a cena real");
                    using (var bmp = new Bitmap(preview.Width, preview.Height, PixelFormat.Format32bppArgb))
                    {
                        using (var g = Graphics.FromImage(bmp)) { g.SmoothingMode = SmoothingMode.AntiAlias; preview.Render(g); }
                        string qa = Environment.GetEnvironmentVariable("MT_OVERLAY_3521_QA");
                        if (!string.IsNullOrEmpty(qa)) { Directory.CreateDirectory(qa); bmp.Save(Path.Combine(qa, "previa-estreita.png"), ImageFormat.Png); }
                        var t = FormField<Theme>(form, "_theme");
                        double k = actual.Width / (double)scene.Size.Width;
                        var dot = scene.Dots[0];
                        int cx = actual.X + (int)Math.Round((dot.X + dot.Width / 2.0) * k);
                        int cy = actual.Y + (int)Math.Round((dot.Y + dot.Height / 2.0) * k);
                        var pixel = bmp.GetPixel(cx, cy);
                        Assert(Math.Abs(pixel.R - t.Success.R) + Math.Abs(pixel.G - t.Success.G) + Math.Abs(pixel.B - t.Success.B) < 100,
                               "o ponto no inicio da pilula nao esta visivel onde o ajuste o colocou");
                    }
                    // Geometry of the scene is in device pixels. Exercise the same
                    // fit with the scene/viewport scaled as on 125/150/200% screens.
                    foreach (double dpi in new[] { 1.0, 1.25, 1.5, 2.0 })
                    {
                        var device = new Size((int)Math.Round(scene.Size.Width * dpi), (int)Math.Round(scene.Size.Height * dpi));
                        preview.Size = new Size((int)Math.Round(520 * dpi), (int)Math.Round(117 * dpi));
                        var fitted = preview.PillBounds(device);
                        Assert(new Rectangle(Point.Empty, preview.Size).Contains(fitted), "corte na previa a " + dpi + ": " + fitted);
                        Assert(fitted.Width <= device.Width && fitted.Height <= device.Height, "a previa ampliou a pilula");
                        Assert(Math.Abs(fitted.Width / (double)device.Width - fitted.Height / (double)device.Height) <= 1.1 / device.Height,
                               "a previa deformou a proporcao da pilula");
                    }
                    preview.Size = new Size(760, 120);
                    Equal(scene.Size, preview.PillBounds(scene.Size).Size, "a pilula que ja cabia foi reduzida");
                    form.Hide();
                }
            }
            finally { ResetFormState(); }
        }
    }
}
