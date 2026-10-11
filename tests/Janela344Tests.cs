using System;
using System.Collections;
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
    // 3.4.4 (27/09/2026): the art stays with the core (the drawer and the
    // pinned rail no longer scale it again), "Fechar" in the recording, and
    // the windows that open over another one: frosted, with the one behind dim.
    internal static partial class RegressionTests
    {
        private static void RunJanela344Tests()
        {
            Run("3.4.4 fundo: abrir e fechar a gaveta não estica a imagem do miolo (imagem e degradê)", TestArtKeepsOnDrawer344);
            Run("3.4.4 fundo: fixar e recolher não mexem na imagem do miolo nem da página; a faixa tem a sua", TestArtKeepsOnPin344);
            Run("3.4.4 gravação: botão Fechar na tela da gravação, fora do recorte", TestRecordingClose344);
            Run("3.4.4 janelas por cima: vidro fosco, e a janela de trás escura e desfocada enquanto estão abertas", TestWindowsOnTop344);
            Run("3.4.4 fotos: antes e depois (só com MT_FOTOS344 e MT_FUNDO344)", TestPhotos344);
        }

        private static Bitmap WindowShot344(Form f)
        {
            var b = new Bitmap(f.Width, f.Height);
            f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height));
            return b;
        }

        // The window behind and the one on top where they are on the screen,
        // over a plain desktop.
        private static void Compose344(Bitmap behind, Form back, Form top, string file)
        {
            var all = Rectangle.Union(back.Bounds, top.Bounds);
            all.Inflate(24, 24);
            using (var shot = new Bitmap(all.Width, all.Height))
            using (var front = WindowShot344(top))
            {
                using (var g = Graphics.FromImage(shot))
                {
                    g.Clear(Color.FromArgb(38, 42, 48));
                    g.DrawImageUnscaled(behind, back.Left - all.Left, back.Top - all.Top);
                    g.DrawImageUnscaled(front, top.Left - all.Left, top.Top - all.Top);
                }
                shot.Save(file, ImageFormat.Png);
            }
        }

        // Pictures for the person and the report: the round's sheet over the
        // Fluxos page, before (3.4.3's look: the sharp picture, nothing dim)
        // and now; the core with the drawer shut and open. With the person's
        // own picture, only when MT_FOTOS344 names a folder and MT_FUNDO344 the
        // picture; the suite passes by it.
        private static void TestPhotos344()
        {
            string dir = Environment.GetEnvironmentVariable("MT_FOTOS344");
            string img = Environment.GetEnvironmentVariable("MT_FUNDO344");
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(img) || !File.Exists(img)) return;
            Directory.CreateDirectory(dir);
            ResetFormState();
            Motion.Enabled = true;
            try
            {
                using (var form = ArtForm344("image", img))
                {
                    var theme = (Theme)typeof(ChromeForm).GetField("T", Hidden344).GetValue(form);
                    var settings = (Settings)typeof(ChromeForm).GetField("S", Hidden344).GetValue(form);
                    var core = FormField<Control>(form, "pnlMain");
                    using (var shut = Shot343(core)) shut.Save(Path.Combine(dir, "miolo-gaveta-fechada.png"), ImageFormat.Png);
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, true);
                    PumpUntil(delegate { return !FormTween(form, "_windowTween").Running; }, 2000);
                    PumpFor(80);
                    using (var whole = WindowShot344(form)) whole.Save(Path.Combine(dir, "janela-gaveta-aberta.png"), ImageFormat.Png);
                    using (var open = Shot343(core)) open.Save(Path.Combine(dir, "miolo-gaveta-aberta.png"), ImageFormat.Png);
                    InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, false);
                    PumpUntil(delegate { return !FormTween(form, "_windowTween").Running; }, 2000);

                    GoTo(form, "fluxos");
                    PumpFor(150);
                    var info = new SheetInfo
                    {
                        Title = "Gravar uma rodada",
                        FlowName = "Novo fluxo",
                        FlowSub = "Tela do PC · Roblox · principal: Enel-Portal",
                        Tag = "a gravação fica com este fluxo",
                        Lead = "O MacroTouch fotografa o jogo enquanto a rodada acontece. Depois você monta as reações em cima das fotos, com calma.",
                        MainTitle = "O Enel-Portal joga",
                        MainText = "Ele roda de verdade, como numa rodada. Você só olha. As 5 reações prontas também agem.",
                        MeText = "Nada é clicado. Você joga com a mão e o app só fotografa.",
                        MainNote = "O Enel-Portal começa assim que você clicar: solte o mouse logo depois. A espera antes de começar é a contagem regressiva de Ao rodar.",
                        MeNote = "Você joga: a primeira foto sai quando o Roblox estiver na frente.",
                        Replace = "Este fluxo já tem uma gravação (0:29 · 30 fotos · 3,7 MB, de 26/09 09:45). A nova toma o lugar dela quando terminar; se a nova parar sozinha, a de antes fica.",
                        StopKey = "F5"
                    };
                    info.Fact(Icons.Camera, "Até 1 foto por segundo", "tela igual à anterior não repete");
                    info.Fact(Icons.Window, "Só a janela do Roblox", "o resto da tela fica de fora");
                    info.Fact(Icons.Clock, "Até 20 minutos", "depois para sozinha");
                    info.Fact(Icons.Disk, "Fica neste PC", "cerca de 180 MB em 20 min");

                    // Before: the sheet with the sharp picture, the window behind as it is.
                    using (var behind = WindowShot344(form))
                    {
                        var sheet = Quiet<RoundSheet>(delegate { return new RoundSheet(theme, settings, info); });
                        try
                        {
                            typeof(ChromeForm).GetField("Frosted", Hidden344).SetValue(sheet, false);
                            typeof(ChromeForm).GetField("SmokesOwner", Hidden344).SetValue(sheet, false);
                            typeof(ChromeForm).GetMethod("InvalidateBackdrop", Hidden344).Invoke(sheet, null);
                            sheet.PlaceOver(form);
                            sheet.Show(form);
                            PumpFor(100);
                            Compose344(behind, form, sheet, Path.Combine(dir, "janela-por-cima-antes.png"));
                        }
                        finally { sheet.Close(); sheet.Dispose(); }
                    }
                    PumpFor(60);
                    // Now: frosted, and the window behind dim while it is open.
                    var now = Quiet<RoundSheet>(delegate { return new RoundSheet(theme, settings, info); });
                    try
                    {
                        now.PlaceOver(form);
                        now.Show(form);
                        PumpFor(300);   // the dim has faded in
                        // What the screen shows behind: the dim picture over the whole
                        // window (DrawToBitmap draws the children bottom-up the wrong
                        // way round, and the layer on top would come out underneath).
                        Assert(form.SmokedForTests, "fotos: a janela de trás não escureceu");
                        using (var behind = (Bitmap)form.SmokePictureForTests.Clone())
                            Compose344(behind, form, now, Path.Combine(dir, "janela-por-cima-depois.png"));
                    }
                    finally { now.Close(); now.Dispose(); }
                    GoTo(form, "controle");
                    form.Hide();
                }
            }
            finally
            {
                Motion.Enabled = false;
                ResetFormState();
            }
        }

        private static readonly BindingFlags Hidden344 = BindingFlags.Instance | BindingFlags.NonPublic;

        // A square picture of the size of the person's (1254 × 1254), with detail.
        private static string SquareImage344(string dir, int seed)
        {
            string path = Path.Combine(dir, "fundo-" + seed + ".png");
            using (var b = Backdrop(1254, 1254, seed).ToBitmap()) b.Save(path, ImageFormat.Png);
            return path;
        }

        private static MainForm ArtForm344(string mode, string image)
        {
            var s = new Settings { BackgroundMode = mode, BackgroundImagePath = mode == "image" ? image : "", BackgroundDim = 11 };
            Assert(s.Save(), "não consegui gravar o settings de teste");
            var form = new MainForm();
            form.Opacity = 0;
            form.Show();
            PumpFor(200);
            var wa = Screen.FromControl(form).WorkingArea;
            form.Location = new Point(wa.Left + 400, wa.Top + 40);   // room for the rail to grow left
            PumpFor(50);
            return form;
        }

        // The backdrop the window paints now (its art, before the veil).
        private static Bitmap Backdrop344(ChromeForm form)
        {
            return (Bitmap)typeof(ChromeForm).GetProperty("Backdrop", Hidden344).GetValue(form, null);
        }

        private static void Same344(Bitmap before, Bitmap now, string what)
        {
            var name = new System.Text.StringBuilder();
            foreach (char ch in what) name.Append(char.IsLetterOrDigit(ch) ? ch : '-');
            string d = DiffRegion343(before, Point.Empty, now, name.ToString());
            Assert(d == null, what + ": " + d);
        }

        // The same, leaving out what changes on purpose with the drawer: its
        // line in the core (the arrow turns) and the window's edge, which is
        // the core's last columns while the drawer is shut.
        private static void SameBut344(Bitmap before, Bitmap now, string what, params Rectangle[] masks)
        {
            using (var a = before.Clone(new Rectangle(0, 0, before.Width, before.Height), PixelFormat.Format32bppArgb))
            using (var b = now.Clone(new Rectangle(0, 0, now.Width, now.Height), PixelFormat.Format32bppArgb))
            {
                foreach (var bmp in new[] { a, b })
                    using (var g = Graphics.FromImage(bmp))
                        foreach (var m in masks) g.FillRectangle(Brushes.Magenta, m);
                Same344(a, b, what);
            }
        }

        // How much a picture changes from one pixel to the next (0: flat).
        private static double Detail344(Bitmap b)
        {
            var r = new Rectangle(0, 0, b.Width, b.Height);
            var d = b.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var px = new byte[d.Stride * d.Height];
                Marshal.Copy(d.Scan0, px, 0, px.Length);
                double sum = 0;
                long n = 0;
                for (int y = 0; y < b.Height; y += 2)
                    for (int x = 1; x < b.Width; x++)
                    {
                        int i = y * d.Stride + x * 4, j = i - 4;
                        sum += Math.Abs(px[i] - px[j]) + Math.Abs(px[i + 1] - px[j + 1]) + Math.Abs(px[i + 2] - px[j + 2]);
                        n++;
                    }
                return sum / Math.Max(1, n);
            }
            finally { b.UnlockBits(d); }
        }

        private static double Brightness344(Bitmap b)
        {
            var r = new Rectangle(0, 0, b.Width, b.Height);
            var d = b.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var px = new byte[d.Stride * d.Height];
                Marshal.Copy(d.Scan0, px, 0, px.Length);
                double sum = 0;
                long n = 0;
                for (int y = 0; y < b.Height; y += 2)
                    for (int x = 0; x < b.Width; x++)
                    {
                        int i = y * d.Stride + x * 4;
                        sum += (px[i] + px[i + 1] + px[i + 2]) / 3.0;
                        n++;
                    }
                return sum / Math.Max(1, n);
            }
            finally { b.UnlockBits(d); }
        }

        // How many colours a part of a picture has (1: a flat fill).
        private static int Colours344(Bitmap b, Rectangle part)
        {
            var seen = new HashSet<int>();
            for (int y = part.Top; y < part.Bottom; y += 4)
                for (int x = part.Left; x < part.Right; x += 4)
                {
                    seen.Add(b.GetPixel(x, y).ToArgb());
                    if (seen.Count > 200) return seen.Count;
                }
            return seen.Count;
        }

        private static void TestArtKeepsOnDrawer344()
        {
            string dir = NewTempDir();
            ResetFormState();
            Motion.Enabled = true;
            try
            {
                string img = SquareImage344(dir, 3441);
                foreach (var mode in new[] { "image", "gradient" })
                {
                    using (var form = ArtForm344(mode, img))
                    {
                        var core = FormField<Control>(form, "pnlMain");
                        var line = FormField<Control>(form, "btnSummary");
                        var masks = new[] { new Rectangle(core.Width - Dp.Of(core, 10), 0, Dp.Of(core, 10), core.Height), line.Bounds };
                        // The art under the core is the window without the drawer's,
                        // as before 3.4.4: its frame is that window, where it is.
                        Equal(0, form.ArtOffsetForTests + form.ArtFrameForTests.X, mode + ": a imagem não começa na borda da janela sem a gaveta");
                        Equal(form.ClientSize, form.ArtFrameForTests.Size, mode + ": a imagem não é a da janela sem a gaveta");
                        using (var before = Shot343(core))
                        {
                            // A shot of the core inside a step of the slide (the
                            // window at a width between the two).
                            int narrow = form.Width;
                            Bitmap midway = null;
                            int resizeCount = 0, maxWidth = narrow;
                            EventHandler step = delegate
                            {
                                resizeCount++;
                                maxWidth = Math.Max(maxWidth, form.Width);
                                if (midway == null && FormTween(form, "_windowTween").Running && form.Width > narrow) midway = Shot343(core);
                            };
                            form.Resize += step;
                            InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, true);
                            bool started = FormTween(form, "_windowTween").Running;
                            Assert(PumpUntil(delegate { return !FormTween(form, "_windowTween").Running; }, 2000), mode + ": a gaveta não terminou de abrir");
                            form.Resize -= step;
                            Assert(midway != null, mode + ": a gaveta abriu sem passo no meio (inicial " + narrow + ", final " + form.Width + ", maior " + maxWidth + ", eventos " + resizeCount + ", tween iniciado " + started + ", visivel " + form.Visible + ")");
                            using (midway) SameBut344(before, midway, mode + ": no meio da abertura da gaveta o fundo do miolo mudou", masks);
                            PumpFor(50);
                            using (var open = Shot343(core)) SameBut344(before, open, mode + ": com a gaveta aberta o fundo do miolo mudou", masks);

                            // The drawer's room: the picture goes on (not a flat fill).
                            var art = Backdrop344(form);
                            var frame = form.ArtFrameForTests;
                            var drawerRoom = new Rectangle(frame.Right, 0, art.Width - frame.Right, art.Height);
                            Assert(drawerRoom.Width > 0, mode + ": o fundo não tem lugar para a gaveta");
                            // Its far half: past where the picture itself reaches (a square
                            // one reaches 44 px into the 400 of the drawer).
                            var farHalf = new Rectangle(frame.Right + drawerRoom.Width / 2, 0, drawerRoom.Width - drawerRoom.Width / 2, art.Height);
                            Assert(Colours344(art, farHalf) > 20, mode + ": sob a gaveta, além da foto, o fundo ficou liso, sem a continuação da imagem");

                            InvokeForm(form, "SetDrawer", new[] { typeof(bool) }, false);
                            Assert(PumpUntil(delegate { return !FormTween(form, "_windowTween").Running; }, 2000), mode + ": a gaveta não terminou de fechar");
                            PumpFor(50);
                            using (var closed = Shot343(core)) Same344(before, closed, mode + ": fechada de novo, o fundo do miolo mudou");
                        }

                        {
                            // The core's art is the picture (or the gradient) laid out
                            // for the window without the drawer, as it always was: the
                            // frame of the canvas is the art painted straight at that
                            // size, the way before 3.4.4 (1 level of rounding apart at most).
                            var art = Backdrop344(form);
                            var frame = form.ArtFrameForTests;
                            using (var straight = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppPArgb))
                            using (var cut = art.Clone(frame, PixelFormat.Format32bppArgb))
                            {
                                var theme = (Theme)typeof(ChromeForm).GetField("T", Hidden344).GetValue(form);
                                var settings = (Settings)typeof(ChromeForm).GetField("S", Hidden344).GetValue(form);
                                using (var picture = mode == "image" ? Image.FromFile(img) : null)
                                using (var g = Graphics.FromImage(straight))
                                    ChromeForm.PaintArt(g, new Rectangle(0, 0, frame.Width, frame.Height), theme, settings, picture);
                                using (var straight32 = straight.Clone(new Rectangle(0, 0, frame.Width, frame.Height), PixelFormat.Format32bppArgb))
                                {
                                    int far = 0, n = 0;
                                    var where = new List<string>();
                                    int worst = 0;
                                    for (int y = 0; y < frame.Height; y += 3)
                                        for (int x = 0; x < frame.Width; x += 3)
                                        {
                                            var a = cut.GetPixel(x, y);
                                            var b = straight32.GetPixel(x, y);
                                            n++;
                                            int diff = Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));
                                            worst = Math.Max(worst, diff);
                                            if (diff > 1) { far++; if (where.Count < 8) where.Add(x + "," + y + " " + a + " x " + b); }
                                        }
                                    // GDI+ rounds a scaled picture a level apart depending on the
                                    // size it paints into: 1 level (of 255) is the same picture.
                                    Equal(0, far, mode + ": a imagem sob o miolo não é a de antes (" + far + " de " + n + " pontos a mais de 1 nível: " + string.Join(" | ", where.ToArray()) + ")");
                                    Assert(worst <= 1, mode + ": diferença de " + worst + " níveis na imagem sob o miolo");
                                }
                            }
                        }
                        form.Hide();
                    }
                }
            }
            finally
            {
                Motion.Enabled = false;
                ResetFormState();
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        private static void TestArtKeepsOnPin344()
        {
            string dir = NewTempDir();
            ResetFormState();
            Motion.Enabled = true;
            try
            {
                string img = SquareImage344(dir, 3442);
                using (var form = ArtForm344("image", img))
                {
                    var rail = FormField<RailBar>(form, "rail");
                    var cover = FormField<PageFader>(form, "cover");
                    var core = FormField<Control>(form, "pnlMain");
                    int open = Dp.Of(rail, RailBar.OpenWidth);
                    using (var watch = WatchRail343(form, cover))
                    using (var before = Shot343(core))
                    {
                        var at = new Point(core.Left - form.Bar.Left, core.Top - form.Bar.Height);
                        foreach (bool pin in new[] { true, false })
                        {
                            string what = pin ? "fixar" : "recolher";
                            watch.Reset();
                            rail.SimulatePin();
                            Assert(PumpUntil(delegate { return !FormTween(form, "_railSlide").Running; }, 2000), what + ": o deslize não terminou");
                            PumpFor(50);
                            // The picture that slid is the core as it was and as it is:
                            // the same art at both ends (3.4.3 changed it at one).
                            Assert(watch.Held != null, what + ": nenhuma foto deslizou");
                            string d = DiffRegion343(watch.Held, at, before, what + "-foto");
                            Assert(d == null, what + ": a foto que deslizou não é o miolo de antes: " + d);
                            using (var now = Shot343(core)) Same344(before, now, what + ": o fundo do miolo mudou");
                            Equal(form.Bar.Left - open, form.ArtOffsetForTests, what + ": o fundo não ficou preso ao conteúdo");
                        }
                    }

                    // A page: the same, around the page (not the Janela page: its
                    // "Barra lateral" shows the mode, and changes with it).
                    GoTo(form, "aparencia");
                    PumpFor(80);
                    var pages = FormField<Control>(form, "pnlPages");
                    using (var before = Shot343(pages))
                    {
                        foreach (bool pin in new[] { true, false })
                        {
                            rail.SimulatePin();
                            Assert(PumpUntil(delegate { return !FormTween(form, "_railSlide").Running; }, 2000), "página: o deslize não terminou");
                            PumpFor(80);
                            using (var now = Shot343(pages)) Same344(before, now, "página: " + (pin ? "fixar" : "recolher") + " mudou o fundo da página");
                        }
                    }
                    GoTo(form, "controle");
                    PumpFor(50);

                    // The strip lays its own picture over the whole strip.
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    form.Opacity = 0;
                    Equal(0, form.ArtOffsetForTests, "a faixa não pôs a imagem na borda dela");
                    Equal(new Rectangle(Point.Empty, form.ClientSize), form.ArtFrameForTests, "a faixa não usa a imagem inteira nela");
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Opacity = 0;
                    PumpFor(50);
                    Equal(form.Bar.Left - open, form.ArtOffsetForTests, "de volta da faixa, o fundo não voltou para o conteúdo");
                    form.RailSlideStepForTests = null;
                    form.Hide();
                }
            }
            finally
            {
                Motion.Enabled = false;
                ResetFormState();
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        private static void TestRecordingClose344()
        {
            FreshFlows();
            FreshRecordingsDir();
            MacroLibrary.Ensure();
            var rec = StillRound(3, delegate(int t) { return Backdrop(320, 180, 3443 + t); }, DateTime.Now);
            var flow = new Flow { Name = "Fechar 344", Recording = rec.Id };
            string path = FlowLibrary.Save(flow, "Fechar 344");
            var settings = new Settings();
            using (var v = Quiet<RecordingViewer>(delegate { return new RecordingViewer(Theme.Resolve(settings), settings, rec, path, null, 0); }))
            {
                var handle = v.Handle;   // a hidden handle: never shown
                Func<string, IconButton> button = delegate(string name) { return (IconButton)typeof(RecordingViewer).GetField(name, Hidden344).GetValue(v); };
                var close = button("_close");
                Equal("Browse", v.ModeName, "a gravação não abriu na tela da gravação");
                Equal("Voltar ao fluxo", close.Caption, "o botão de sair (3.5.6: Voltar ao fluxo; Fechar parecia desistir)");
                Assert(OwnVisibleState(close), "a tela da gravação não tem botão de sair");
                Assert(close.Width >= close.MinimumWidthForCaption, "\"Fechar\" cortado: " + close.Width + " de " + close.MinimumWidthForCaption);
                Assert(new Rectangle(Point.Empty, v.ClientSize).Contains(close.Bounds), "o Fechar ficou fora da janela");
                foreach (var name in new[] { "_again", "_test", "_create" })
                {
                    var other = button(name);
                    if (!OwnVisibleState(other)) continue;
                    Assert(!other.Bounds.IntersectsWith(close.Bounds), "o Fechar ficou por cima de \"" + other.Caption + "\"");
                    Assert(close.Bottom >= other.Bottom, "o Fechar não ficou embaixo de \"" + other.Caption + "\"");
                    Assert(other.Width >= other.MinimumWidthForCaption, "\"" + other.Caption + "\" ficou cortado com o Fechar ao lado");
                }
                Assert(close.TabIndex > button("_test").TabIndex, "o Fechar vem antes dos outros no Tab");

                // Only on the recording itself: the cut has its own Cancelar.
                v.StartCut();
                Assert(!OwnVisibleState(close), "o Fechar ficou no recorte, que tem Cancelar");
                Assert(OwnVisibleState(button("_cancel")), "o recorte ficou sem Cancelar");
                v.Back();
                Equal("Browse", v.ModeName, "Cancelar não voltou à gravação");
                Assert(OwnVisibleState(close), "de volta à gravação, o Fechar sumiu");

                // It closes the window, and nothing is saved or asked.
                bool closed = false;
                v.FormClosed += delegate { closed = true; };
                ClickControl(close);
                PumpFor(30);
                Assert(closed || v.IsDisposed, "o Fechar não fechou a gravação");
                Assert(v.SavedReactionId == null, "fechar salvou uma reação");
                Assert(!v.RerecordRequested, "fechar pediu outra gravação");
            }
        }

        private static ChoiceForm Ask344(Theme theme, Settings settings)
        {
            return Quiet<ChoiceForm>(delegate
            {
                return new ChoiceForm(theme, settings, "Pergunta de teste", "Um texto para ler com calma.", new[] { "Cancelar", "Seguir" }, null, null, null);
            });
        }

        private static void TestWindowsOnTop344()
        {
            string dir = NewTempDir();
            ResetFormState();
            try
            {
                string img = SquareImage344(dir, 3444);
                using (var form = ArtForm344("image", img))
                {
                    var theme = (Theme)typeof(ChromeForm).GetField("T", Hidden344).GetValue(form);
                    var settings = (Settings)typeof(ChromeForm).GetField("S", Hidden344).GetValue(form);
                    Assert(!form.SmokedForTests, "a janela começou escura");
                    using (var sharp = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
                    {
                        form.DrawToBitmap(sharp, new Rectangle(Point.Empty, form.ClientSize));
                        var ask = Ask344(theme, settings);
                        try
                        {
                            ask.Show(form);
                            PumpFor(60);
                            Assert(form.SmokedForTests, "com a pergunta aberta, a janela de trás não escureceu");
                            var layer = (Control)typeof(ChromeForm).GetField("_smoke", Hidden344).GetValue(form);
                            Equal(new Rectangle(Point.Empty, form.ClientSize), layer.Bounds, "o escuro não cobre a janela inteira");
                            Equal(0, form.Controls.GetChildIndex(layer), "o escuro não ficou por cima de tudo");
                            var dim = form.SmokePictureForTests;
                            Console.WriteLine("    escuro: brilho " + (Brightness344(dim) / Brightness344(sharp)).ToString("0.00") + " do original, detalhe " + (Detail344(dim) / Detail344(sharp)).ToString("0.00") + " do original");
                            Assert(Brightness344(dim) < Brightness344(sharp) * 0.8, "a janela de trás não escureceu (" + Brightness344(dim).ToString("0") + " contra " + Brightness344(sharp).ToString("0") + ")");
                            // Measured: 0.09 of the detail with the blur, 0.30 with only the
                            // half-size copy (no blur): the line between the two.
                            Assert(Detail344(dim) < Detail344(sharp) * 0.18, "a janela de trás não desfocou (" + Detail344(dim).ToString("0.0") + " contra " + Detail344(sharp).ToString("0.0") + ")");
                        }
                        finally { ask.Close(); ask.Dispose(); }
                        PumpFor(30);
                        Assert(!form.SmokedForTests, "fechada a pergunta, a janela de trás continuou escura");
                    }

                    // The way the app opens them: modal (ShowDialog), with the window
                    // behind as the owner; closed from inside its own loop.
                    var modal = Ask344(theme, settings);
                    bool dimWhileOpen = false;
                    var closer = new System.Windows.Forms.Timer { Interval = 80 };
                    closer.Tick += delegate { closer.Stop(); dimWhileOpen = form.SmokedForTests; modal.Close(); };
                    try
                    {
                        closer.Start();
                        modal.ShowDialog(form);
                    }
                    finally { closer.Dispose(); modal.Dispose(); }
                    Assert(dimWhileOpen, "aberta como o app abre (ShowDialog), a pergunta não escureceu a janela de trás");
                    Assert(!form.SmokedForTests, "fechada a pergunta do ShowDialog, a janela de trás continuou escura");

                    // Two at once: dim until the last one closes.
                    var a = Ask344(theme, settings);
                    var b = Ask344(theme, settings);
                    try
                    {
                        a.Show(form);
                        b.Show(form);
                        PumpFor(40);
                        Assert(form.SmokedForTests, "com duas por cima, a janela de trás não escureceu");
                        a.Close();
                        PumpFor(20);
                        Assert(form.SmokedForTests, "fechar uma de duas tirou o escuro com a outra aberta");
                        b.Close();
                        PumpFor(20);
                        Assert(!form.SmokedForTests, "fechadas as duas, a janela de trás continuou escura");
                    }
                    finally { a.Dispose(); b.Dispose(); }

                    // Disposed without closing: the dim goes with it.
                    var c = Ask344(theme, settings);
                    c.Show(form);
                    PumpFor(30);
                    Assert(form.SmokedForTests, "a terceira pergunta não escureceu a janela");
                    c.Dispose();
                    PumpFor(20);
                    Assert(!form.SmokedForTests, "descartada a pergunta, a janela de trás continuou escura");

                    // The strip is not the window behind: no dim over it.
                    InvokeForm(form, "EnterCompact", new Type[0]);
                    form.Opacity = 0;
                    var d = Ask344(theme, settings);
                    try
                    {
                        d.Show(form);
                        PumpFor(30);
                        Assert(!form.SmokedForTests, "a faixa escureceu sob uma pergunta");
                    }
                    finally { d.Close(); d.Dispose(); }
                    InvokeForm(form, "ExitCompact", new Type[0]);
                    form.Opacity = 0;
                    PumpFor(30);
                    Assert(!form.SmokedForTests, "de volta da faixa, a janela ficou escura");

                    // Frosted: the same picture, blurred hard and darker, whatever the
                    // "Escurecer" (11% here) — against the same window without it.
                    var frosted = Ask344(theme, settings);
                    var plain = Ask344(theme, settings);
                    try
                    {
                        Assert(frosted.FrostedForTests, "a pergunta não usa o vidro fosco");
                        typeof(ChromeForm).GetField("Frosted", Hidden344).SetValue(plain, false);
                        typeof(ChromeForm).GetMethod("InvalidateBackdrop", Hidden344).Invoke(plain, null);
                        var soft = Backdrop344(frosted);
                        var sharpArt = Backdrop344(plain);
                        Assert(soft != null && sharpArt != null, "sem fundo de imagem nas perguntas");
                        Assert(Detail344(soft) < Detail344(sharpArt) * 0.25, "o vidro fosco não desfocou a imagem (" + Detail344(soft).ToString("0.0") + " contra " + Detail344(sharpArt).ToString("0.0") + ")");
                        var veil = (Color)typeof(ChromeForm).GetProperty("Veil", Hidden344).GetValue(frosted, null);
                        var plainVeil = (Color)typeof(ChromeForm).GetProperty("Veil", Hidden344).GetValue(plain, null);
                        Assert(veil.A >= 140 && veil.A > plainVeil.A, "o vidro fosco não escureceu o bastante (" + veil.A + ", sem ele " + plainVeil.A + ")");
                    }
                    finally { frosted.Dispose(); plain.Dispose(); }
                    form.Hide();
                }

                // Every window that opens over another one is frosted and dims it.
                var s2 = new Settings { BackgroundMode = "image", BackgroundImagePath = img, BackgroundDim = 11 };
                var t2 = Theme.Resolve(s2);
                var made = new List<Func<ChromeForm>>
                {
                    delegate { return Ask344(t2, s2); },
                    delegate { return Quiet<RoundSheet>(delegate { return new RoundSheet(t2, s2, new SheetInfo { FlowName = "F", MainTitle = "O macro joga" }); }); },
                    delegate { return Quiet<KeyPickForm>(delegate { return new KeyPickForm(t2, s2, "Tecla", "", false, delegate(int m, uint k) { return null; }); }); },
                    delegate { return Quiet<RehearsalResultForm>(delegate { return new RehearsalResultForm(t2, s2, "F", "Ensaio", new List<RehearsalRow>(), null); }); },
                    delegate { return Quiet<ReactionForm>(delegate { return new ReactionForm(t2, s2, 1, new Reaction(), new List<LibraryEntry>(), null, null); }); },
                };
                foreach (var make in made)
                    using (var w = make())
                    {
                        Assert(w.FrostedForTests, w.GetType().Name + " sem o vidro fosco");
                        Assert((bool)typeof(ChromeForm).GetField("SmokesOwner", Hidden344).GetValue(w), w.GetType().Name + " não escurece a janela de trás");
                    }
                using (var overlay = new OverlayForm())
                using (var editor = Quiet<EditorForm>(delegate
                {
                    return new EditorForm(new Macro { Target = "desktop" }, null, overlay, t2, s2, delegate { return (RenderSurface)null; }, null);
                }))
                {
                    Assert(editor.FrostedForTests, "os Passos sem o vidro fosco");
                    Assert((bool)typeof(ChromeForm).GetField("SmokesOwner", Hidden344).GetValue(editor), "os Passos não escurecem a janela de trás");
                }
            }
            finally
            {
                ResetFormState();
                try { Directory.Delete(dir, true); } catch { }
            }
        }
    }
}
