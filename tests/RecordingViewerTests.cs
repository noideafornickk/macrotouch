using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    // 3.3: the recording's window and what it stands on: the cut and the
    // clicks marked on a picture, and the search across the photos.
    internal static partial class RegressionTests
    {
        // ---------------- the cut and the clicks on a picture ----------------

        private static void TestPictureMarks()
        {
            // A picture of 400×200 drawn at half its size, 50 px from the
            // left and 20 from the top (a photo in a bigger box).
            var m = new PictureMarks { Picture = new Size(400, 200), View = new Rectangle(50, 20, 200, 100), HitRadius = 8 };
            int changed = 0;
            m.Changed += delegate { changed++; };
            Equal(new Point(50, 20), m.ToView(Point.Empty), "o canto da imagem na tela");
            Equal(new Point(150, 70), m.ToView(new Point(200, 100)), "o meio da imagem na tela");
            Equal(new Point(200, 100), m.ToPicture(new Point(150, 70)), "o meio da tela na imagem");
            Equal(new Point(0, 0), m.ToPicture(new Point(0, 0)), "fora da imagem, à esquerda: a borda");
            Equal(new Point(399, 199), m.ToPicture(new Point(900, 900)), "fora da imagem, à direita: a borda");
            // A cut kept from a bigger photo (the window resized during the
            // recording): only what is on the picture is taken, and its place says so.
            string cutWhy;
            var smaller = Backdrop(200, 160, 55);
            var part = ReactionForm.ImageFrom(smaller, new Rectangle(150, 120, 100, 100), out cutWhy);
            Assert(part != null, "o recorte que passa da foto foi recusado: " + cutWhy);
            Equal(new Rectangle(150, 120, 50, 40), new Rectangle(part.X, part.Y, part.W, part.H), "o lugar guardado não é o que está na foto");
            var decoded = Pixels.FromPngBase64(part.Png, 1000);
            Equal(new Size(50, 40), new Size(decoded.Width, decoded.Height), "a imagem guardada não tem o tamanho do lugar");
            // Drawn bigger than itself, at any scale: a mark drawn on a pixel is
            // on it, and a click there comes back as that very pixel.
            foreach (var scale in new[] { 1.0, 1.3, 5.0 / 3, 2.5 })
            {
                var z = new PictureMarks { Picture = new Size(480, 270), View = new Rectangle(7, 5, (int)Math.Round(480 * scale), (int)Math.Round(270 * scale)) };
                for (int x = 0; x < 480; x++)
                {
                    var p = new Point(x, (x * 7) % 270);
                    Equal(p, z.ToPicture(z.ToView(p)), "na escala " + scale + ", o ponto marcado voltou como outro pixel");
                }
            }
            Assert(!m.Down(new Point(10, 10)), "um clique fora da imagem foi aceito");

            // A drag draws the cut, in the picture's pixels.
            Assert(m.Down(new Point(60, 30)), "o clique na imagem não foi aceito");
            m.Move(new Point(62, 31));
            Assert(m.Cut.IsEmpty, "um tremor de 3 px virou recorte");
            m.Move(new Point(100, 50));
            m.Up(new Point(100, 50));
            Equal(Rectangle.FromLTRB(20, 20, 101, 61), m.Cut, "o recorte arrastado");
            Equal(1, changed, "arrastar não avisou a mudança uma vez");
            // Dragged from inside, it moves (and stays in the picture).
            m.Down(new Point(70, 35));
            m.Move(new Point(400, 400));
            m.Up(new Point(400, 400));
            Equal(new Rectangle(400 - 81, 200 - 41, 81, 41), m.Cut, "o recorte movido para fora ficou dentro da imagem");
            m.Undo();
            Equal(Rectangle.FromLTRB(20, 20, 101, 61), m.Cut, "desfazer não voltou o recorte ao lugar");
            // Without clicks allowed, a click marks nothing.
            m.Down(new Point(200, 90));
            m.Up(new Point(200, 90));
            Equal(0, m.Clicks.Count, "com cliques desligados, um clique marcou um ponto");

            // Clicks only (a recording's second step): a click marks a point,
            // a drag from a point moves it, a drag elsewhere draws nothing.
            m.AllowCut = false;
            m.AllowClicks = true;
            var cutBefore = m.Cut;
            m.Down(new Point(150, 70));
            m.Up(new Point(150, 70));
            Equal("{X=200,Y=100}", Joined(m.Clicks), "o clique marcado");
            m.Down(new Point(151, 71));
            m.Move(new Point(170, 80));
            m.Up(new Point(170, 80));
            Equal("{X=240,Y=120}", Joined(m.Clicks), "o ponto arrastado");
            m.Down(new Point(60, 100));
            m.Move(new Point(120, 110));
            m.Up(new Point(120, 110));
            Equal(cutBefore, m.Cut, "sem recorte ligado, arrastar mexeu no recorte");
            Equal(1, m.Clicks.Count, "um arrasto longe dos pontos marcou um ponto");
            m.MaxClicks = 2;
            m.Down(new Point(60, 25)); m.Up(new Point(60, 25));
            m.Down(new Point(240, 110)); m.Up(new Point(240, 110));
            Equal(2, m.Clicks.Count, "passou do máximo de cliques");
            m.Undo();
            Equal(1, m.Clicks.Count, "desfazer não tirou o último clique");

            // One click inside the cut (a step's button): kept inside it.
            var one = new PictureMarks { Picture = new Size(400, 200), View = new Rectangle(0, 0, 400, 200), HitRadius = 8, AllowClicks = true, ClickInsideCut = true };
            one.Set(new Rectangle(100, 50, 40, 20), null);
            one.Down(new Point(10, 10)); one.Up(new Point(10, 10));
            Equal(0, one.Clicks.Count, "um clique fora do recorte marcou o ponto");
            one.Down(new Point(110, 60)); one.Up(new Point(110, 60));
            Equal("{X=110,Y=60}", Joined(one.Clicks), "o clique dentro do recorte");
            one.Down(new Point(110, 60)); one.Move(new Point(300, 150)); one.Up(new Point(300, 150));
            Equal("{X=139,Y=69}", Joined(one.Clicks), "o ponto arrastado para fora saiu do recorte");
            one.ForgetUndo();
            Assert(!one.CanUndo, "esquecer o desfazer deixou o que desfazer");
        }

        // ---------------- the search across the photos ----------------

        // A still round of `seconds`, with `show(t)` pasted on it (null: nothing).
        private static RoundRecording StillRound(int seconds, Func<int, Pixels> show, DateTime when)
        {
            var r = StartRecording("Busca", when);
            for (int t = 0; t < seconds; t++) FeedAndWait(r, show(t), t * 1000L);
            var rec = r.Finish("parada", when.AddSeconds(seconds));
            Assert(rec != null, "a gravação da busca não ficou salva");
            return rec;
        }

        private static void TestRecordingSearch()
        {
            FreshRecordingsDir();
            int rearm = Player.RearmMs;
            try
            {
                var still = Backdrop(320, 180, 91);
                var reward = Sticker(60, 30, 11);
                var energy = Sticker(50, 24, 12);
                Func<int, Pixels> show = delegate(int t)
                {
                    var p = CopyOf(still);
                    // The reward from 2 to 4 and again from 8 to 20 s (13 s on the screen).
                    if ((t >= 2 && t <= 4) || (t >= 8 && t <= 20)) Paste(p, reward, new Point(100, 40));
                    // Energy at 3 and 4 s, together with the reward.
                    if (t == 3 || t == 4) Paste(p, energy, new Point(200, 120));
                    return p;
                };
                var rec = StillRound(24, show, new DateTime(2026, 9, 25, 15, 0, 0));
                Func<Pixels, Point, FlowRunReaction> probeOf = delegate(Pixels needle, Point at)
                {
                    return new FlowRunReaction
                    {
                        NearOnly = true,
                        MinScore = ImageFind.DefaultMinScore,
                        Images = new List<FlowRunImage> { new FlowRunImage { Needle = needle, Cut = new Rectangle(at, needle.Size), Ref = new Size(320, 180) } }
                    };
                };
                var probes = new List<FlowRunReaction> { probeOf(reward, new Point(100, 40)), probeOf(energy, new Point(200, 120)) };
                int calls = 0;
                var found = RecordingSearch.Run(rec, probes, null, delegate(int n, int of) { Interlocked.Increment(ref calls); });
                Assert(!found.Cancelled, "a busca disse que foi cancelada");
                Equal(rec.Photos, calls, "a busca não andou foto a foto");
                Equal(16, found.Seconds(0), "segundos com a recompensa");
                Equal("0:02 a 0:04 e 0:08 a 0:20", found.SpansText(0, 3), "onde a recompensa aparece");
                Equal("0:03 a 0:04", found.SpansText(1, 3), "onde a energia aparece");
                Equal(2, found.Together(0, 1), "segundos em que as duas aparecem juntas");
                // A run acts when it shows up, and again only after it went
                // away or stayed the rearm time (10 s): 2 s, 8 s and 18 s.
                Player.RearmMs = 10000;
                Equal("2,8,18", Joined(found.Acts(0).ConvertAll(i => rec.Shots[i].T / 1000)), "quando a recompensa agiria");
                int low, high;
                found.Range(0, out low, out high);
                Assert(low >= ImageFind.DefaultMinScore && high <= 100 && low <= high, "a faixa de parecido da recompensa: " + low + " a " + high);
                // Almost: a slightly different picture (a tenth of it 30 levels
                // off), with a minimum just above its likeness.
                var soft = CopyOf(reward);
                for (int i = 0; i < soft.Bgr.Length; i += 10) soft.Bgr[i] = (byte)Math.Min(255, soft.Bgr[i] + 30);
                var loose = probeOf(soft, new Point(100, 40));
                loose.MinScore = 50;
                int softLow, softHigh;
                RecordingSearch.Run(rec, new List<FlowRunReaction> { loose }, null, null).Range(0, out softLow, out softHigh);
                Assert(softHigh >= 60 && softHigh <= 96, "o parecido da imagem alterada saiu " + softLow + " a " + softHigh + " (a prova do quase precisa de folga até 99)");
                var strict = probeOf(soft, new Point(100, 40));
                strict.MinScore = softHigh + 3;
                var nearly = RecordingSearch.Run(rec, new List<FlowRunReaction> { strict }, null, null);
                Equal(0, nearly.Seconds(0), "acima do parecido, ainda achou (a prova do quase não valeria)");
                Equal(16, nearly.Near(0, strict.MinScore).Count, "os quase: parecido, abaixo do mínimo");
                Equal(0, nearly.Acts(0).Count, "abaixo do mínimo, agiria");
                // "Almost every photo": 90% or more of 20 or more, counted exactly.
                Assert(!RecordingSearch.NearlyAlways(18, 21), "18 de 21 fotos (85,7%) contou como quase todas");
                Assert(RecordingSearch.NearlyAlways(19, 21), "19 de 21 fotos (90,5%) não contou como quase todas");
                Assert(RecordingSearch.NearlyAlways(18, 20), "18 de 20 fotos (90%) não contou como quase todas");
                Assert(!RecordingSearch.NearlyAlways(26, 29), "26 de 29 fotos (89,7%) contou como quase todas");
                Assert(!RecordingSearch.NearlyAlways(19, 19), "com menos de 20 fotos, contou como quase todas");
                // More spans than the text shows: "e mais".
                StringContains(found.SpansText(0, 1), "0:02 a 0:04 e mais 1", "o texto não disse que há mais trechos");
                // Asked to stop: it stops.
                int looked = 0;
                var stopped = RecordingSearch.Run(rec, probes, delegate { return Interlocked.Increment(ref looked) > 3; }, null);
                Assert(stopped.Cancelled, "a busca interrompida não disse que foi cancelada");
            }
            finally
            {
                Player.RearmMs = rearm;
                FreshRecordingsDir();
            }
        }

        // ---------------- the recording's window ----------------

        private static T ViewerField<T>(RecordingViewer v, string name)
        {
            var f = typeof(RecordingViewer).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(f != null, "campo da janela da gravação não encontrado: " + name);
            return (T)f.GetValue(v);
        }

        private static void WaitCount(RecordingViewer v, string what)
        {
            PumpFor(300);   // the count starts a moment after the cut or the photo changes
            Assert(PumpUntil(delegate { return !v.Counting; }, 20000), "a contagem nas fotos não terminou (" + what + ")");
            PumpFor(50);
        }

        // Opens the flow's recording through the app (as the page and the end
        // of a take do) and runs `drive` on its window; a failure inside is
        // brought out (the app would only say it on its info line).
        private static string DriveViewer(MainForm form, string flowPath, string reactionId, Func<RecordingViewer, string> drive)
        {
            Exception failed = null;
            bool opened = false;
            MainForm.ShowViewerForTests = delegate(RecordingViewer v)
            {
                opened = true;
                try
                {
                    v.Show();
                    PumpFor(150);
                    return drive(v);
                }
                catch (Exception ex) { failed = ex; return null; }
                finally { if (!v.IsDisposed) v.Close(); }
            };
            try { ((IPageHost)form).OpenRecording(flowPath, reactionId); }
            finally { MainForm.ShowViewerForTests = null; }
            if (failed != null) throw new Exception(failed.Message, failed);
            return opened ? "aberta" : null;
        }

        private static void TestRecordingViewer()
        {
            ResetFormState();
            FreshFlows();
            FreshRecordingsDir();
            MacroLibrary.Ensure();
            var still = Backdrop(480, 270, 95);
            // A flat patch in every photo (a cut there is refused as flat).
            var flat = new Pixels(100, 40);
            for (int i = 0; i < flat.Bgr.Length; i++) flat.Bgr[i] = 128;
            Paste(still, flat, new Point(360, 220));
            var reward = Sticker(90, 40, 31);
            var collect = Sticker(50, 20, 32);
            var defeat = Sticker(120, 50, 33);
            // The reward from 0:10 to 0:14, its button one second later; a defeat from 0:25 to 0:27.
            Func<int, Pixels> show = delegate(int t)
            {
                var p = CopyOf(still);
                if (t >= 10 && t <= 14) Paste(p, reward, new Point(160, 60));
                if (t >= 11 && t <= 14) Paste(p, collect, new Point(200, 200));
                if (t >= 25 && t <= 27) Paste(p, defeat, new Point(180, 120));
                return p;
            };
            // Recorded days ago: opening it must count as a use from today.
            var rec = StillRound(42, show, DateTime.Now.Date.AddDays(-5).AddHours(16));
            // Almost: the defeat a little different (mixed with another picture
            // until its likeness is some points under 100; sparse noise barely
            // moves a color correlation), with a minimum just above its likeness.
            var other = Sticker(120, 50, 77);
            var defeatShot = rec.LoadPixels(rec.ShotAt(26000));
            Pixels soft = null;
            int softScore = 100;
            for (int mix = 10; mix <= 60 && softScore > 92; mix += 5)
            {
                soft = CopyOf(defeat);
                for (int i = 0; i < soft.Bgr.Length; i++) soft.Bgr[i] = (byte)((defeat.Bgr[i] * (100 - mix) + other.Bgr[i] * mix) / 100);
                softScore = ImageFind.ScoreAt(defeatShot, new Point(180, 120), soft);
            }
            Assert(softScore >= 60 && softScore <= 96, "o parecido da derrota alterada saiu " + softScore + " (a prova do quase precisa de folga)");
            var size = new Size(480, 270);
            var flow = new Flow { Name = "Fluxo da gravação" };
            flow.Recording = rec.Id;
            var r1 = new Reaction { Name = "Recompensa", Act = "clicks", ClickRefW = 480, ClickRefH = 270 };
            r1.Images.Add(ImageOfSticker(reward, new Point(160, 60), size));
            r1.Clicks.Add(new ReactionClick { X = 225, Y = 210, DelayAfterMs = 800 });
            var r2 = new Reaction { Name = "Derrota", Act = "none", Then = "restart" };
            r2.Images.Add(ImageOfSticker(defeat, new Point(180, 120), size));
            var r3 = new Reaction { Name = "Quase", Act = "none", MinScore = softScore + 3 };
            r3.Images.Add(ImageOfSticker(soft, new Point(180, 120), size));
            flow.Reactions.Add(r1);
            flow.Reactions.Add(r2);
            flow.Reactions.Add(r3);
            string flowPath = FlowLibrary.Save(flow, "Fluxo da gravação");
            try
            {
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    PumpFor(120);
                    var status = FormField<TextLabel>(form, "lblStatus");
                    var info = FormField<TextLabel>(form, "lblInfo");
                    string newId = null;

                    // A reaction made on the recording: moments, the keys, a cut
                    // judged on all the photos, a click on a later photo, saved.
                    DriveViewer(form, flowPath, null, delegate(RecordingViewer v)
                    {
                        Equal("Browse", v.ModeName, "a janela não abriu olhando a gravação");
                        Equal(0, v.Shot, "a janela não abriu no começo");
                        StringContains(v.Text, "Fotos da rodada · Fluxo da gravação", "o título da janela");
                        var times = rec.Moments.ConvertAll(m => m.T);
                        Assert(times.Contains(10000) && times.Contains(25000), "os momentos não marcaram o aviso e a derrota: " + Joined(times));
                        // The photo's tag steps aside near the mouse, and comes back.
                        var photoView = ViewerField<RecordingViewer.PhotoView>(v, "_frame");
                        bool badgeBefore = photoView.BadgeShown;
                        SendMessage(photoView.Handle, 0x0200 /* WM_MOUSEMOVE */, IntPtr.Zero, (IntPtr)((22 << 16) | 30));
                        Assert(badgeBefore && !photoView.BadgeShown, "a etiqueta da foto não saiu de perto do mouse (antes " + badgeBefore + ", perto " + photoView.BadgeShown + ")");
                        SendMessage(photoView.Handle, 0x0200, IntPtr.Zero, (IntPtr)((200 << 16) | 300));
                        Assert(photoView.BadgeShown, "longe do mouse, a etiqueta da foto não voltou");
                        PostMessage(v.Handle, 0x0100, (IntPtr)(int)Keys.Right, IntPtr.Zero);
                        PumpFor(60);
                        Equal(1, v.Shot, "→ não andou uma foto");
                        PostMessage(v.Handle, 0x0100, (IntPtr)(int)Keys.End, IntPtr.Zero);
                        PumpFor(60);
                        Equal(rec.Shots.Count - 1, v.Shot, "End não foi ao fim");
                        PostMessage(v.Handle, 0x0100, (IntPtr)(int)Keys.Home, IntPtr.Zero);
                        PostMessage(v.Handle, 0x0100, (IntPtr)(int)Keys.Left, IntPtr.Zero);
                        PumpFor(60);
                        Equal(0, v.Shot, "Home e ← no começo não ficaram no começo");
                        v.GoTo(rec.ShotAt(10000));
                        v.StartCut();
                        Equal("Cut", v.ModeName, "Criar reação não foi ao recorte");
                        Assert(!photoView.BadgeShown, "ao fazer a reação, a etiqueta ficou por cima da foto");
                        Assert(!v.CanNext, "sem recorte, Próximo ficou ativo");
                        StringContains(v.VerdictText, "Arraste na foto", "sem recorte, o quadro não disse o que fazer");
                        var marks = v.MarksForTests;
                        marks.Set(new Rectangle(370, 225, 80, 30), null);
                        v.Recount();
                        StringContains(v.VerdictText, "liso", "um recorte liso não foi recusado");
                        Assert(!v.CanNext, "um recorte liso deixou seguir");
                        marks.Set(new Rectangle(0, 0, 470, 260), null);
                        v.Recount();
                        StringContains(v.VerdictText, "grande demais", "um recorte grande demais não foi recusado");
                        marks.Set(new Rectangle(20, 20, 60, 40), null);
                        v.Recount();
                        WaitCount(v, "fundo");
                        StringContains(v.VerdictText, "aparece em quase todas as 42 fotos", "um pedaço do jogo de sempre não foi recusado");
                        Assert(!v.CanNext, "um pedaço de todas as fotos deixou seguir");
                        marks.Set(new Rectangle(160, 60, 90, 40), null);
                        v.Recount();
                        WaitCount(v, "aviso");
                        StringContains(v.VerdictText, "Aparece em 5 das 42 fotos: 0:10 a 0:14", "o veredito do aviso");
                        Assert(v.CanNext, "com um bom recorte, Próximo não ficou ativo");
                        // The cut is of the photo on the screen: on the defeat's
                        // photo the same place is the game of always, in every
                        // photo but the 5 of the warning (37 of 42 is 88%, under
                        // the 90% of "quase todas": it may go on).
                        v.GoTo(rec.ShotAt(26000));
                        WaitCount(v, "outra foto");
                        StringContains(v.VerdictText, "Aparece em 37 das 42 fotos: 0:00 a 0:09 e 0:15 a 0:41", "o recorte não valeu para a foto na tela");
                        v.GoTo(rec.ShotAt(10000));
                        WaitCount(v, "de volta");
                        Assert(v.CanNext, "de volta à foto do aviso, Próximo não voltou");
                        // Named beside its photo, before what it does.
                        Assert(v.NameAsked, "a reação nova não pediu o nome junto da foto");
                        Equal("Reação 4", ViewerField<TextField>(v, "_name").Text, "o nome que a reação nova ganha sozinha");
                        ViewerField<TextField>(v, "_name").Text = "Recompensa nova";
                        v.Next();
                        Equal("Clicks", v.ModeName, "Próximo não foi aos cliques");
                        // Cancelar in every step (from the clicks the only way out was Salvar).
                        var cancelHere = ViewerField<IconButton>(v, "_cancel");
                        Assert(cancelHere.Visible && cancelHere.Caption == "Cancelar", "no passo dos cliques não há Cancelar");
                        CheckLayout(v, "janela da gravação no passo dos cliques");
                        StringContains(v.AskText, "O que ele faz quando Recompensa nova aparecer?", "os cliques não disseram de qual reação");
                        StringContains(v.VerdictText, "Nenhum clique ainda", "sem clique, o quadro não disse que ela só olha");
                        // The button shows one photo later: the click is marked there, with the mouse.
                        v.GoTo(rec.ShotAt(11000));
                        PumpFor(80);
                        var frame = ViewerField<Control>(v, "_frame");
                        var at = marks.ToView(new Point(225, 210));
                        IntPtr lp = (IntPtr)((at.Y << 16) | (at.X & 0xFFFF));
                        SendMessage(frame.Handle, 0x0201, (IntPtr)1, lp);
                        SendMessage(frame.Handle, 0x0202, IntPtr.Zero, lp);
                        PumpFor(60);
                        Equal("{X=225,Y=210}", Joined(marks.Clicks), "o clique marcado com o mouse");
                        StringContains(v.VerdictText, "1 clique marcado", "o quadro não contou o clique");
                        marks.Undo();
                        PumpFor(30);
                        StringContains(v.VerdictText, "Nenhum clique ainda", "desfazer não tirou o clique");
                        SendMessage(frame.Handle, 0x0201, (IntPtr)1, lp);
                        SendMessage(frame.Handle, 0x0202, IntPtr.Zero, lp);
                        string err = v.Save();
                        Assert(err == null, "salvar a reação falhou: " + err);
                        // 3.5.5: a new one saved, the window stays (for the next one), back on the recording.
                        Assert(!v.IsDisposed && v.ModeName == "Browse", "salvar uma reação nova fechou a janela (ou não voltou à gravação)");
                        newId = v.SavedReactionId;
                        return newId;
                    });
                    Assert(newId != null, "a reação salva não voltou para o app");
                    DateTime used;
                    Assert(RoundRecording.TryParseTime(RoundRecordings.Open(rec.Id).LastUsed, out used) && used.Date == DateTime.Now.Date,
                           "abrir a gravação não contou como uso (a limpeza por idade a apagaria)");
                    Equal("fluxos", FormField<string>(form, "_page"), "depois de salvar, o app não foi à página do fluxo");
                    // Said on the page now on screen (the status line is on Controle, out of sight).
                    var shownPage = (FlowsPage)PageOf(form, "fluxos");
                    StringContains(shownPage.MessageText, "Reação salva", "a página do fluxo não disse que a reação foi salva");
                    Assert(PageField<Control>(shownPage, "_msg").Visible, "o aviso de reação salva ficou escondido");
                    var saved = Flow.Load(flowPath);
                    Equal(4, saved.Reactions.Count, "reações no fluxo");
                    var made = saved.Reactions[3];
                    Equal(newId, made.Id, "a reação salva não é a nova");
                    Equal("Recompensa nova", made.Name, "o nome da reação");
                    var im = made.Images[0];
                    Equal(new Rectangle(160, 60, 90, 40), new Rectangle(im.X, im.Y, im.W, im.H), "o recorte guardado");
                    Equal(new Size(480, 270), new Size(im.RefW, im.RefH), "o tamanho da tela do recorte");
                    var png = Pixels.FromPngBase64(im.Png, ImageFind.MaxSide);
                    CollectionEqual(rec.LoadPixels(rec.ShotAt(10000)).Crop(new Rectangle(160, 60, 90, 40)).Bgr, png.Bgr, "a imagem da reação não é o recorte da foto");
                    Equal("clicks", made.Act, "a reação com clique não ficou de clique");
                    Equal("{X=225,Y=210}", Joined(made.Clicks.ConvertAll(c => new Point(c.X, c.Y))), "o clique guardado");
                    Equal(800, made.Clicks[0].DelayAfterMs, "a pausa depois do clique");
                    Equal(new Size(480, 270), new Size(made.ClickRefW, made.ClickRefH), "o tamanho da tela do clique");
                    Equal(rec.Id, made.SourceRecording, "a reação não guardou de qual gravação veio");
                    Equal(10000, made.SourceMs, "a reação não guardou o instante da gravação");
                    Equal("near", made.Where, "onde procura");
                    Equal(ImageFind.DefaultMinScore, made.MinScore, "o mínimo");

                    // The test on the recording: where each one would act, the
                    // almost and the one seen together with another.
                    List<string> rows = null;
                    List<RecordingViewer.HitBox> hits = null;
                    DriveViewer(form, flowPath, null, delegate(RecordingViewer v)
                    {
                        v.StartTest();
                        Equal("Test", v.ModeName, "Testar não foi ao teste");
                        WaitCount(v, "teste");
                        rows = v.TestRows;
                        v.GoTo(rec.ShotAt(26000));
                        PumpFor(60);
                        hits = ViewerField<RecordingViewer.PhotoView>(v, "_frame").Hits;
                        v.Back();
                        Equal("Browse", v.ModeName, "Voltar do teste não voltou à gravação");
                        PostMessage(v.Handle, 0x0100, (IntPtr)(int)Keys.Escape, IntPtr.Zero);
                        PumpFor(80);
                        Assert(v.IsDisposed || !v.Visible, "Esc olhando a gravação não fechou a janela");
                        return null;
                    });
                    Equal(4, rows.Count, "linhas do teste: " + string.Join(" | ", rows.ToArray()));
                    StringContains(rows[0], "Recompensa: agiria 1 vez", "a linha da recompensa");
                    StringContains(rows[0], "[certo]", "a recompensa não ficou certa");
                    StringContains(rows[1], "Derrota: agiria 1 vez", "a linha da derrota");
                    StringContains(rows[2], "Quase: não apareceu nas fotos · quase agiu em 3 fotos (" + softScore + "%, abaixo do mínimo de " + (softScore + 3) + "%)", "a linha do quase");
                    StringContains(rows[2], "[confira]", "o quase não pediu para conferir");
                    StringContains(rows[3], "aparece junto com Recompensa em 5 fotos; a de cima vence", "a reação repetida não disse que aparece junto");
                    StringContains(rows[3], "[confira]", "a repetida não pediu para conferir");
                    Assert(hits != null && hits.Exists(h => h.Label.StartsWith("Derrota · ") && !h.Near), "a foto da derrota não mostrou a derrota achada");
                    Assert(hits.Exists(h => h.Near && h.Label.Contains("abaixo de " + (softScore + 3) + "%: não age")), "a foto da derrota não mostrou o quase");

                    // "Escolher na gravação": the reaction's own cut and click,
                    // where it was cut; saved again, it replaces its picture.
                    saved = Flow.Load(flowPath);
                    saved.Reactions[3].MarkChecked(true, "conferida");
                    FlowLibrary.SaveOver(saved, flowPath);
                    // Cancelar in the clicks step, pressed as a person does: the
                    // window closes and the reaction stays as it was (its cut, its
                    // click, its rehearsal mark), even with the cut moved before.
                    string cancelledId = "(não abriu)";
                    DriveViewer(form, flowPath, newId, delegate(RecordingViewer v)
                    {
                        var marks = v.MarksForTests;
                        marks.Set(new Rectangle(162, 62, 86, 36), new List<Point>(marks.Clicks));
                        v.Recount();
                        WaitCount(v, "cancelar nos cliques");
                        Assert(v.CanNext, "o recorte mexido não deixou seguir: " + v.VerdictText);
                        v.Next();
                        Equal("Clicks", v.ModeName, "Próximo não foi aos cliques");
                        var cancel = ViewerField<IconButton>(v, "_cancel");
                        Assert(cancel.Visible, "no passo dos cliques não há Cancelar");
                        typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(cancel, new object[] { EventArgs.Empty });
                        PumpFor(60);
                        Assert(v.IsDisposed || !v.Visible, "Cancelar nos cliques não fechou a janela");
                        cancelledId = v.SavedReactionId;
                        return cancelledId;
                    });
                    Assert(string.IsNullOrEmpty(cancelledId), "Cancelar nos cliques salvou a reação (" + cancelledId + ")");
                    var kept = Flow.Load(flowPath);
                    Equal(4, kept.Reactions.Count, "Cancelar nos cliques mudou o número de reações");
                    var keptR = kept.Reactions[3];
                    Equal(new Rectangle(160, 60, 90, 40), new Rectangle(keptR.Images[0].X, keptR.Images[0].Y, keptR.Images[0].W, keptR.Images[0].H), "Cancelar nos cliques mudou o recorte");
                    Assert(keptR.Clicks.Count == 1 && keptR.Clicks[0].X == 225 && keptR.Clicks[0].Y == 210, "Cancelar nos cliques mudou o clique");
                    Assert(keptR.IsChecked, "Cancelar nos cliques tirou a marca de conferida");
                    // 3.3.3: from the reaction's window, a copy of the reaction is cut
                    // again; what is chosen comes back, and the flow is not written.
                    var workingCopy = FlowsPage.Clone(kept.Reactions[3]);
                    workingCopy.Name = "";   // unnamed: the window calls it by its place ("Reação 4")
                    string keyToast = null, viewerTab = null;
                    int clicksBeforeUndo = -1, clicksAfterUndo = -1;
                    Rectangle cutAfterUndo = Rectangle.Empty;
                    string flowBefore = File.ReadAllText(flowPath);
                    ReactionPick pickedBack = null;
                    string pickWhy = null, pickCaption = null, fromNote = null;
                    bool nameAsked = true, driven = false;
                    Rectangle refCut = Rectangle.Empty;
                    MainForm.ShowViewerForTests = delegate(RecordingViewer v)
                    {
                        driven = true;
                        v.Show();
                        PumpFor(150);
                        try
                        {
                            var marks = v.MarksForTests;
                            refCut = marks.Reference;
                            marks.Set(new Rectangle(162, 62, 86, 36), new List<Point>(marks.Clicks));
                            v.Recount();
                            WaitCount(v, "vinda da janela da reação");
                            nameAsked = ViewerField<TextField>(v, "_name").Visible;
                            fromNote = ViewerField<NoteBox>(v, "_from").Text;
                            v.Next();
                            // Tab as the side reads: Desfazer, the way on, and under it Voltar and Cancelar.
                            var tabOrder = new List<string>();
                            Control tc = v.GetNextControl(null, true);
                            for (int ti = 0; ti < 80 && tc != null; ti++, tc = v.GetNextControl(tc, true))
                                foreach (var tn in new[] { "_undo", "_backCut", "_cancel", "_save" })
                                    if (tc.Visible && ReferenceEquals(tc, ViewerField<Control>(v, tn))) tabOrder.Add(tn);
                            viewerTab = string.Join(",", tabOrder.ToArray());
                            // Desfazer takes back the click there was, never the cut.
                            clicksBeforeUndo = marks.Clicks.Count;
                            marks.Undo();
                            clicksAfterUndo = marks.Clicks.Count;
                            cutAfterUndo = marks.Cut;
                            marks.Set(marks.Cut, new List<Point> { new Point(225, 210) });
                            // A key of the app now: it says what to do from here.
                            CallHidden(form, "KeyWithViewerOpen", HotkeyManager.IdPlay);
                            keyToast = v.ToastText;
                            pickCaption = ViewerField<IconButton>(v, "_save").Caption;
                            v.Save();
                        }
                        finally { if (!v.IsDisposed) v.Close(); }
                        return null;
                    };
                    try { pickedBack = ((IPageHost)form).PickInRecording(flowPath, workingCopy, null, out pickWhy); }
                    finally { MainForm.ShowViewerForTests = null; }
                    Assert(driven, "a gravação não abriu para a janela da reação (a prova não provaria nada): " + pickWhy);
                    Assert(pickedBack != null && pickedBack.Image != null, "a gravação não devolveu a imagem escolhida: " + pickWhy);
                    Equal(new Rectangle(160, 60, 90, 40), refCut, "o recorte de antes não veio de referência");
                    Equal(new Rectangle(162, 62, 86, 36), new Rectangle(pickedBack.Image.X, pickedBack.Image.Y, pickedBack.Image.W, pickedBack.Image.H), "a imagem devolvida");
                    Equal(rec.Id, pickedBack.SourceRecording, "a imagem devolvida não disse de que gravação veio");
                    Assert(pickedBack.Photo != null && pickedBack.Clicks.Count == 1, "a imagem devolvida veio sem a foto ou sem o clique");
                    Equal("Usar esta foto", pickCaption, "no fim, o botão não disse que volta para a reação");
                    Assert(!nameAsked, "vinda da janela da reação, a gravação pediu o nome de novo");
                    StringContains(fromNote, "Cancelar volta para ela sem mudar nada", "a gravação não disse de onde a pessoa veio");
                    // 3.5.16 (S1): an unnamed one is called as the map calls it ("Reação sem nome N", N in the whole flow).
                    StringContains(fromNote, "Imagem da " + Flow.Load(flowPath).DisplayNameOf(workingCopy) + ".", "a reação sem nome foi chamada por outro número");
                    StringContains(fromNote, "Reação sem nome ", "a sonda: a reação da janela não é uma sem nome");
                    Assert(clicksBeforeUndo == 1 && clicksAfterUndo == 0, "Desfazer não tirou o clique de antes (" + clicksBeforeUndo + " → " + clicksAfterUndo + ")");
                    Equal(new Rectangle(162, 62, 86, 36), cutAfterUndo, "Desfazer nos cliques mexeu no recorte");
                    StringContains(keyToast, "janela da reação", "a tecla, com a gravação aberta pela janela da reação, mandou fazer o que ali não dá");
                    Equal("_undo,_save,_backCut,_cancel", viewerTab, "o Tab da janela da gravação não segue a ordem da tela nos cliques");

                    // The page's own way (T4): the panel shows the photo of the round
                    // the reaction came from. Mais opções opens there too, never in a
                    // window of its own; and another photo is chosen on the round's,
                    // opened where this one was cut. Cancelar there changes nothing.
                    var pageF = (FlowsPage)PageOf(form, "fluxos");
                    pageF.OpenOn(flowPath, newId, false);
                    GoTo(form, "fluxos");
                    PumpFor(100);
                    string flowBeforePage = File.ReadAllText(flowPath);
                    if (!PageField<Card>(pageF, "_pane").Visible)
                        ClickControl(PageField<IconButton>(pageF, "_detailsToggle"));
                    ShowPaneTab3515(pageF, 1);
                    PumpFor(30);
                    var card = PageField<ReactionCard>(pageF, "_card");
                    Equal("0:10 da rodada", card.PreviewTag, "o painel não mostrou a foto da rodada de onde a reação veio");
                    Assert(card.AdvancedButton.Visible, "a reação selecionada não oferece Mais opções no painel");
                    ClickControl(card.AdvancedButton);
                    PumpFor(60);
                    var options = OptionsNow36(pageF);
                    Assert(options != null && options.Visible && options.IsHandleCreated, "Mais opções não abriu no painel");
                    Assert(ReferenceEquals(options.Parent, PageField<Card>(pageF, "_pane")) &&
                           !PageField<ScrollHost>(pageF, "_detailBody").Visible,
                           "Mais opções abriu fora do painel ou deixou a reação por baixo");
                    foreach (Form open in Application.OpenForms)
                        Assert(!(open is ReactionForm), "Mais opções ainda abriu uma janela modal separada");
                    ClickControl(PageField<IconButton>(pageF, "_paneBack"));
                    PumpFor(30);
                    Assert(OptionsNow36(pageF) == null && PageField<ScrollHost>(pageF, "_detailBody").Visible,
                           "Voltar, em Mais opções, não trouxe a reação de volta ao painel");
                    bool pickDriven = false;
                    string pickMode = null, pickNext = null, pickedId = "(não abriu)";
                    int pickShot = -1;
                    Rectangle pickCut = Rectangle.Empty;
                    MainForm.ShowViewerForTests = delegate(RecordingViewer v)
                    {
                        pickDriven = true;
                        v.Show();
                        PumpFor(120);
                        try
                        {
                            var marks = v.MarksForTests;
                            pickMode = v.ModeName;
                            pickShot = v.Shot;
                            pickCut = marks.Cut;
                            marks.Set(new Rectangle(162, 62, 86, 36), new List<Point>(marks.Clicks));
                            v.Recount();
                            WaitCount(v, "da página, pelo painel da reação");
                            v.Next();
                            pickNext = v.ModeName;
                            ClickControl(ViewerField<IconButton>(v, "_cancel"));
                            PumpFor(30);
                            pickedId = v.SavedReactionId;
                        }
                        finally { if (!v.IsDisposed) v.Close(); }
                        return pickedId;
                    };
                    try { ChooseCard3515(card, "image", "pick"); }
                    finally { MainForm.ShowViewerForTests = null; }
                    Assert(pickDriven, "Escolher nas fotos da rodada, pelo painel, não abriu as fotos");
                    Equal("Cut", pickMode, "Escolher nas fotos da rodada, pelo painel, não abriu no recorte");
                    Equal(rec.ShotAt(10000), pickShot, "as fotos não abriram na de onde a reação veio");
                    Equal(new Rectangle(160, 60, 90, 40), pickCut, "o recorte de antes não veio marcado");
                    Equal("Clicks", pickNext, "o recorte novo não levou aos cliques");
                    Assert(string.IsNullOrEmpty(pickedId), "Cancelar nas fotos, vindo do painel, salvou a reação (" + pickedId + ")");
                    Equal(flowBeforePage, File.ReadAllText(flowPath), "Cancelar nas fotos, vindo do painel, mudou o fluxo");
                    Equal(flowBefore, File.ReadAllText(flowPath), "escolher para a janela da reação escreveu no fluxo");
                    DriveViewer(form, flowPath, newId, delegate(RecordingViewer v)
                    {
                        Equal("Cut", v.ModeName, "Escolher na gravação não abriu no recorte");
                        Equal(rec.ShotAt(10000), v.Shot, "Escolher na gravação não abriu no instante da reação");
                        var marks = v.MarksForTests;
                        Equal(new Rectangle(160, 60, 90, 40), marks.Cut, "o recorte da reação não veio marcado");
                        Equal("{X=225,Y=210}", Joined(marks.Clicks), "o clique da reação não veio marcado");
                        marks.Set(new Rectangle(162, 62, 86, 36), new List<Point>(marks.Clicks));
                        v.Recount();
                        WaitCount(v, "de novo");
                        Assert(v.CanNext, "o recorte novo não deixou seguir: " + v.VerdictText);
                        v.Next();
                        string err = v.Save();
                        Assert(err == null, "salvar de novo falhou: " + err);
                        return v.SavedReactionId;
                    });
                    saved = Flow.Load(flowPath);
                    Equal(4, saved.Reactions.Count, "escolher de novo criou outra reação");
                    var again = saved.Reactions[3];
                    Equal(1, again.Images.Count, "a imagem nova não tomou o lugar");
                    Equal(new Rectangle(162, 62, 86, 36), new Rectangle(again.Images[0].X, again.Images[0].Y, again.Images[0].W, again.Images[0].H), "o recorte novo");
                    Assert(!again.IsChecked, "a imagem nova ficou com a marca de conferida da antiga");
                    Equal("", again.Checked ?? "", "escolher de novo deixou guardado o veredito do ensaio da imagem antiga");

                    // A full flow (12 reactions): no new one from the recording, and said.
                    var full = Flow.Load(flowPath);
                    while (full.Reactions.Count < Flow.MaxReactions)
                    {
                        var extra = new Reaction { Name = "Extra " + full.Reactions.Count, Act = "none" };
                        // One cut on a window of another shape (square): it cannot be looked for here.
                        extra.Images.Add(ImageOfSticker(defeat, new Point(180, 120), full.Reactions.Count == 5 ? new Size(480, 480) : size));
                        full.Reactions.Add(extra);
                    }
                    List<string> rows12 = null;
                    FlowLibrary.SaveOver(full, flowPath);
                    DriveViewer(form, flowPath, null, delegate(RecordingViewer v)
                    {
                        Assert(!ViewerField<IconButton>(v, "_create").Enabled, "com 12 reações, Criar reação ficou ativo");
                        StringContains(ViewerField<TextLabel>(v, "_note").Text, "já tem 12 reações", "com 12 reações, a janela não disse por quê");
                        v.StartCut();
                        Equal("Browse", v.ModeName, "com 12 reações, o recorte começou");
                        // The test of 12: the rows that do not fit are said, and the
                        // wheel shows them.
                        v.StartTest();
                        WaitCount(v, "teste de 12");
                        var results = ViewerField<RecordingViewer.ResultList>(v, "_results");
                        results.Refresh();
                        Assert(results.HiddenBelow > 0, "com 12 reações, a lista do teste não disse que há mais abaixo");
                        results.ScrollBy(Flow.MaxReactions);
                        results.Refresh();
                        Equal(0, results.HiddenBelow, "rolada até o fim, a lista do teste ainda escondeu reações");
                        rows12 = v.TestRows;
                        return null;
                    });
                    Assert(rows12 != null && rows12.Exists(x => x.StartsWith("Extra 5: ") && x.Contains("não dá para procurar nestas fotos") && x.EndsWith("[não dá]")),
                           "a reação de uma janela de outra forma disse que não apareceu: " + (rows12 == null ? "" : string.Join(" | ", rows12.ToArray())));

                    // No recording: said, and no window.
                    var bare = new Flow { Name = "Sem fotos da rodada" };
                    string barePath = FlowLibrary.Save(bare, "Sem fotos da rodada");
                    Assert(DriveViewer(form, barePath, null, delegate(RecordingViewer v) { return null; }) == null, "a janela abriu num fluxo sem gravação");
                    // Said where the person is: the Fluxos page (the status line is on Controle).
                    Equal("fluxos", FormField<string>(form, "_page"), "a janela da gravação não voltou para a página Fluxos (a prova não valeria)");
                    var barePage = (FlowsPage)PageOf(form, "fluxos");
                    StringContains(barePage.MessageText, "Este fluxo não tem fotos de uma rodada", "sem gravação, a página não disse");
                    StringContains(barePage.MessageText, "Fotografe uma para montar as reações nelas", "sem gravação, a página não disse o que fazer");
                    form.Hide();
                }
            }
            finally
            {
                MainForm.ShowViewerForTests = null;
                FreshRecordingsDir();
                FreshFlows();
                ResetFormState();
            }
        }
    }
}
