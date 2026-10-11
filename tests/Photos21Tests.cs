using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // For a design study, not a check: pictures of the windows as they are
    // (the capture bar cannot be printed by the person: it stays out of the
    // prints on purpose). Written only when MT_FOTOS names a folder; the
    // suite passes by it.
    internal static partial class RegressionTests
    {
        private static void TestPhotosForStudy()
        {
            string dir = Environment.GetEnvironmentVariable("MT_FOTOS");
            if (string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);
            var s = new Settings { ThemeName = "Grafite", AccentHex = "#4CAF82", RecordKey = new Hotkey(4, (Keys)54) };
            var t = Theme.Resolve(s);
            Action<Control, string> shot = delegate(Control c, string name)
            {
                using (var bmp = new Bitmap(c.Width, c.Height))
                {
                    c.DrawToBitmap(bmp, new Rectangle(0, 0, c.Width, c.Height));
                    bmp.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
                }
            };
            var frame = Backdrop(640, 360, 31);
            var sticker = Sticker(90, 40, 7);
            Paste(frame, sticker, new Point(200, 120));
            var view = new ScriptedView(frame);
            Func<Rectangle> area = delegate { return new Rectangle(0, 0, 640, 360); };
            var current = frame.Crop(new Rectangle(200, 120, 90, 40));

            // The capture bar, live: waiting for the screen (with the picture of now).
            using (var bar = new CaptureBar(t, s, new CaptureRequest { Title = "Capturar no jogo · Reação 1", Owner = "Reação 1", Purpose = "imagem nova, do jogo",
                                                                        What = "a tela de Reação 1", Key = s.RecordKey, WantClicks = true, NeedClicks = true, Current = current }, view, area))
            {
                bar.Opacity = 0;
                bar.Show();
                PumpFor(150);
                shot(bar, "captura-1-esperando");
                bar.Close();
            }
            // Frozen: the cut of before, then a new one beside it; then the clicks.
            var req = new CaptureRequest { Title = "Capturar no jogo · Reação 1", Owner = "Reação 1", Purpose = "imagem nova, do jogo", What = "a tela de Reação 1",
                                           Key = s.RecordKey, WantClicks = true, NeedClicks = true, Current = current,
                                           StartCut = new Rectangle(200, 120, 90, 40), StartClicks = new List<Point> { new Point(245, 140) } };
            using (var bar = new CaptureBar(t, s, req, view, area))
            {
                bar.Opacity = 0;
                bar.Show();
                PumpFor(150);
                bar.Freeze();
                FreezeView freeze = null;
                PumpUntil(delegate { freeze = (FreezeView)typeof(CaptureBar).GetField("_freeze", Hidden).GetValue(bar); return freeze != null; }, 3000);
                if (freeze != null)
                {
                    freeze.Opacity = 0;
                    PumpFor(100);
                    shot(bar, "captura-2-recorte");
                    shot(freeze, "captura-2-imagem");
                    freeze.Set(new Rectangle(180, 100, 140, 80), new List<Point>(freeze.Clicks));
                    PumpFor(100);
                    shot(bar, "captura-2b-recorte-novo");
                    shot(freeze, "captura-2b-imagem");
                    freeze.Set(new Rectangle(0, 0, 40, 30), new List<Point>(freeze.Clicks));
                    PumpFor(100);
                    shot(bar, "captura-2c-recorte-liso");
                    freeze.Set(new Rectangle(200, 120, 90, 40), new List<Point>(freeze.Clicks));
                    bar.Next();
                    PumpFor(100);
                    shot(bar, "captura-3-cliques");
                    shot(freeze, "captura-3-imagem");
                }
                bar.Close();
            }

            // The reaction's whole window (Avançado), from a photo of the recording.
            var macros = new List<LibraryEntry> { new LibraryEntry { Name = "Enel-Portal", Path = "x.json", Target = "desktop", Steps = 3, AppName = "Roblox" } };
            CaptureFunc capture = delegate(CaptureRequest rq, out string why)
            {
                why = null;
                return new CaptureResult { Frame = frame, Cut = new Rectangle(190, 110, 110, 60), Clicks = new List<Point> { new Point(245, 140) } };
            };
            ViewFunc viewOf = delegate(out string why) { why = null; return view; };
            var r = new Reaction { Name = "Reação 1", Act = "clicks", SourceRecording = "20260925-061000-a1b2", SourceMs = 74000 };
            r.Images.Add(ImageOfSticker(sticker, new Point(200, 120), new Size(640, 360)));
            r.Clicks.Add(new ReactionClick { X = 245, Y = 140, DelayAfterMs = 800 });
            r.ClickRefW = 640;
            r.ClickRefH = 360;
            r.MarkChecked(true, "conferida");
            var extras = new ReactionFormExtras
            {
                FlowName = "Novo fluxo", MainName = "Enel-Portal", HasRecording = true,
                Photo = delegate(Reaction x) { return frame; }
            };
            using (var f = new ReactionForm(t, s, 1, r, macros, capture, viewOf, extras))
            {
                f.Opacity = 0;
                f.Show();
                PumpFor(150);
                shot(f, "reacao-janela");
                ClickControl(PageField<Control>(f, "_grab"));
                PumpFor(150);
                shot(f, "reacao-janela-depois");
                f.Close();
            }
            // The same without a recording in the flow.
            using (var f = new ReactionForm(t, s, 1, r, macros, capture, viewOf, new ReactionFormExtras { FlowName = "Novo fluxo", MainName = "Enel-Portal" }))
            {
                f.Opacity = 0;
                f.Show();
                PumpFor(150);
                shot(f, "reacao-janela-sem-gravacao");
                f.Close();
            }

            // Questions of the app, in the new box.
            var specs = new Dictionary<string, ChoiceSpec>
            {
                { "pergunta-lixeira", new ChoiceSpec { Context = "Fluxos", Title = "Mandar para a Lixeira?", ObjectName = "Enel-Portal com eventos", ObjectIcon = Icons.Flow,
                    Message = "Ele sai da lista de fluxos e vai para a pasta **Fluxos\\Lixeira**: para trazer de volta, é só tirá-lo de lá. Os macros que ele usa continuam na Biblioteca.",
                    Buttons = new[] { "Cancelar", "Mandar para a Lixeira" }, Roles = new[] { ButtonRole.Neutral, ButtonRole.Danger }, ButtonIcons = new[] { "", Icons.Trash } } },
                { "pergunta-copia", new ChoiceSpec { Context = "Controle", Title = "Salvar uma cópia do fluxo?", ObjectName = "Novo fluxo", ObjectIcon = Icons.Flow,
                    Message = "A cópia fica na página **Fluxos** com o nome abaixo e usa os mesmos macros. O que está na vaga continua igual.",
                    Buttons = new[] { "Cancelar", "Salvar a cópia" }, Roles = new[] { ButtonRole.Ghost, ButtonRole.Accent }, ButtonIcons = new[] { "", Icons.Copy },
                    Icon = Icons.Copy, TextValue = "Novo fluxo cópia", Placeholder = "Nome da cópia" } },
            };
            foreach (var kv in specs)
                using (var box = new ChoiceForm(t, s, kv.Value))
                {
                    box.Opacity = 0;
                    box.Show();
                    PumpFor(120);
                    shot(box, kv.Key);
                    box.Close();
                }
            using (var box = new ChoiceForm(t, s, "Ajustar a janela do Roblox?", "O jogo está numa janela menor que a gravada. Ajustar deixa do tamanho de quando você gravou.",
                                            new[] { "Cancelar", "Ajustar e rodar" }, new[] { ButtonRole.Ghost, ButtonRole.Accent }, null, null))
            {
                box.Opacity = 0;
                box.Show();
                PumpFor(120);
                shot(box, "pergunta-generica");
                box.Close();
            }

            // Find the button of a step.
            var find = new StepFind { Image = sticker.ToPngBase64(), X = 200, Y = 120, W = 90, H = 40, RefW = 640, RefH = 360, ClickX = 45, ClickY = 20 };
            using (var sf = new StepFindForm(t, s, 2, find, capture, viewOf))
            {
                sf.Opacity = 0;
                sf.Show();
                PumpFor(120);
                shot(sf, "achar-botao");
                sf.Close();
            }
        }
    }
}
