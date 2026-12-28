using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;

namespace MacroTouch.Tests
{
    // 3.3: recording a round. Photos once a second, the same screen not
    // saved again, the moments, the limits, and the folder's upkeep.
    internal static partial class RegressionTests
    {
        // The recorders a group started: a group that fails in the middle
        // leaves one writing, and its folder cannot be deleted under it (the
        // cleanup's error then hid the failure). Each is let go first.
        private static readonly List<RoundRecorder> _recorders = new List<RoundRecorder>();

        // Each group starts with no recording at all.
        private static void FreshRecordingsDir()
        {
            foreach (var open in _recorders) open.Abandon();
            _recorders.Clear();
            var dir = RoundRecordings.Dir;
            if (!Directory.Exists(dir)) return;
            Assert(!MacroLibrary.IsRedirecting(dir), "a pasta Gravações dos testes leva para outro lugar");
            foreach (var sub in Directory.GetDirectories(dir))
                if (MacroLibrary.IsRedirecting(sub)) Directory.Delete(sub);   // the link only, never where it leads
            Directory.Delete(dir, true);
        }

        private static RoundRecorder StartRecording(string flowName, DateTime now)
        {
            string refusal;
            var r = RoundRecorder.Start(flowName, "Principal", false, "desktop", "Jogo", now, out refusal);
            Assert(r != null, "a gravação não começou: " + refusal);
            _recorders.Add(r);
            return r;
        }

        // One look; when it is taken, waits for the writer to have written it
        // (the queue holds only a few: fed faster, looks would be skipped).
        private static bool FeedAndWait(RoundRecorder r, Pixels picture, long atMs)
        {
            int before = r.Now().Shots;
            if (!r.Feed(picture, atMs)) return false;
            Assert(WaitUntil(delegate { return r.Now().Shots > before; }, 5000), "a foto de " + atMs + " ms não foi escrita");
            return true;
        }

        private static string Joined<T>(IEnumerable<T> items)
        {
            var parts = new List<string>();
            foreach (var i in items) parts.Add(Convert.ToString(i, System.Globalization.CultureInfo.InvariantCulture));
            return string.Join(",", parts.ToArray());
        }

        // A picture that stays in the middle of the brightness range, so a
        // shade up or down moves every point by exactly that much.
        private static Pixels LowContrast(int w, int h, int seed)
        {
            var p = Backdrop(w, h, seed);
            for (int i = 0; i < p.Bgr.Length; i++) p.Bgr[i] = (byte)(100 + p.Bgr[i] * 40 / 255);
            return p;
        }

        private static Pixels Shade(Pixels src, int delta)
        {
            var p = CopyOf(src);
            for (int i = 0; i < p.Bgr.Length; i++) p.Bgr[i] = (byte)Math.Max(0, Math.Min(255, p.Bgr[i] + delta));
            return p;
        }

        private static Pixels Panel(Pixels src, Rectangle r, byte value)
        {
            var p = CopyOf(src);
            for (int y = r.Top; y < r.Bottom; y++)
                for (int x = r.Left; x < r.Right; x++)
                {
                    int o = (y * p.Width + x) * 3;
                    p.Bgr[o] = value; p.Bgr[o + 1] = value; p.Bgr[o + 2] = value;
                }
            return p;
        }

        private static double MeanGap(Pixels a, Pixels b)
        {
            Assert(a.Width == b.Width && a.Height == b.Height, "fotos de tamanhos diferentes");
            long total = 0;
            for (int i = 0; i < a.Bgr.Length; i++) total += Math.Abs(a.Bgr[i] - b.Bgr[i]);
            return total / (double)a.Bgr.Length;
        }

        // The first value of a JPEG's first quantization table (the luminance
        // DC): 3 at quality 90 with the standard tables, 5 at 85, 8 at 75.
        private static int JpegFirstQuant(byte[] jpg)
        {
            int i = 2;
            while (i + 5 < jpg.Length)
            {
                if (jpg[i] != 0xFF) return -1;
                int marker = jpg[i + 1];
                int len = (jpg[i + 2] << 8) | jpg[i + 3];
                if (marker == 0xDB) return (jpg[i + 4] >> 4) == 0 ? jpg[i + 5] : -1;
                i += 2 + len;
            }
            return -1;
        }

        private static void MakeJunction(string link, string target)
        {
            var psi = new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"")
            { CreateNoWindow = true, UseShellExecute = false };
            using (var p = Process.Start(psi)) p.WaitForExit(10000);
            Assert(Directory.Exists(link) && MacroLibrary.IsRedirecting(link), "não consegui criar a junção de teste");
        }

        // ---------------- the photos ----------------

        private static void TestRecordingPhotos()
        {
            FreshRecordingsDir();

            // The rule of "the same screen": no colour of no point moved by
            // more than the tolerance. One point beyond it is another screen.
            int tol = RoundRecorder.SameTolerance;
            var x = Backdrop(40, 30, 5);
            var y = CopyOf(x);
            int o = 3 * (10 * 40 + 10);
            y.Bgr[o] = (byte)(x.Bgr[o] <= 255 - tol ? x.Bgr[o] + tol : x.Bgr[o] - tol);
            Assert(RoundRecorder.SameScreen(x, y), "um ponto dentro da tolerância fez a tela contar como outra");
            y.Bgr[o] = (byte)(x.Bgr[o] <= 255 - (tol + 1) ? x.Bgr[o] + tol + 1 : x.Bgr[o] - tol - 1);
            Assert(!RoundRecorder.SameScreen(x, y), "um ponto que mudou além da tolerância passou por tela igual");
            Assert(!RoundRecorder.SameScreen(x, Backdrop(41, 30, 5)), "fotos de tamanhos diferentes passaram por tela igual");

            var a = Backdrop(320, 200, 11);
            var b = CopyOf(a);
            Paste(b, Sticker(60, 40, 3), new Point(40, 40));
            // The same screen with every seventh colour moved by the tolerance.
            var bNoise = CopyOf(b);
            for (int i = 0; i < bNoise.Bgr.Length; i += 7) bNoise.Bgr[i] = (byte)(bNoise.Bgr[i] <= 255 - tol ? bNoise.Bgr[i] + tol : bNoise.Bgr[i] - tol);
            // A small icon (12×12, 0.2% of the screen) appears: a new photo.
            var icon = Sticker(12, 12, 9);
            var c = CopyOf(bNoise);
            Paste(c, icon, new Point(200, 150));
            Func<long, Pixels> scene = delegate(long t) { return t < 2000 ? a : t < 4000 ? b : t < 5000 ? bNoise : c; };

            var r = StartRecording("Fluxo de teste", new DateTime(2026, 9, 25, 10, 0, 0));
            string folder = r.Folder;
            try
            {
                Assert(File.Exists(Path.Combine(folder, RoundRecording.IndexName)), "a pasta nova não tem índice desde o começo");
                // Looks every 300 ms: the first of each second is kept.
                var taken = new List<long>();
                for (long t = 0; t <= 7200; t += 300)
                    if (FeedAndWait(r, scene(t), t)) taken.Add(t);
                Equal("0,1200,2100,3000,4200,5100,6000,7200", Joined(taken), "não ficou uma foto por segundo (a primeira olhada de cada um)");

                var rec = r.Finish("parada", new DateTime(2026, 9, 25, 10, 0, 8));
                Assert(rec != null, "a gravação terminada não foi lida de volta");
                Equal(8, rec.Shots.Count, "segundos gravados");
                Equal("0,1200,2100,3000,4200,5100,6000,7200", Joined(rec.Shots.ConvertAll(s => s.T)), "os tempos dos segundos");
                Equal("1,1,2,2,2,3,3,3", Joined(rec.Shots.ConvertAll(s => s.F)),
                      "tela igual não apontou para a foto anterior, ou o ícone pequeno não virou foto nova");
                Equal(3, rec.Photos, "fotos salvas");
                for (int f = 1; f <= 3; f++)
                {
                    Assert(File.Exists(Path.Combine(folder, "f00000" + f + ".jpg")), "falta a foto " + f);
                    Assert(File.Exists(Path.Combine(folder, "t00000" + f + ".jpg")), "falta a cópia pequena " + f);
                }
                Assert(!File.Exists(Path.Combine(folder, "f000004.jpg")) && !File.Exists(Path.Combine(folder, "t000004.jpg")), "uma tela igual foi salva de novo");

                // The photo is the game's picture, whole, at quality 90.
                var photo = rec.LoadPixels(0);
                Assert(photo != null, "a foto não pôde ser lida");
                Equal(320, photo.Width, "largura da foto");
                Equal(200, photo.Height, "altura da foto");
                double gap = MeanGap(photo, a);
                Assert(gap < 4.0, "a foto ficou longe da tela gravada (diferença média " + gap.ToString("0.00") + ")");
                int dc = JpegFirstQuant(File.ReadAllBytes(rec.PhotoPath(0)));
                Assert(dc > 0 && dc <= 4, "a foto não saiu em JPEG 90 (quantizador " + dc + ")");
                using (var thumb = rec.LoadThumb(0))
                {
                    Assert(thumb != null, "a cópia pequena não pôde ser lida");
                    Equal(80, thumb.Width, "largura da cópia pequena (um quarto)");
                    Equal(50, thumb.Height, "altura da cópia pequena (um quarto)");
                }
                // The icon of 12×12 is in its photo, where it was.
                var withIcon = rec.LoadPixels(rec.ShotAt(5100));
                int score = ImageFind.ScoreAt(withIcon, new Point(200, 150), icon);
                Assert(score >= ImageFind.DefaultMinScore, "o ícone pequeno não está na foto (" + score + "%)");

                long onDisk = 0;
                foreach (var file in Directory.GetFiles(folder, "*.jpg")) onDisk += new FileInfo(file).Length;
                Equal(onDisk, rec.Bytes, "o tamanho no índice não é o das fotos");
                Assert(rec.Finished, "a gravação terminada não ficou como terminada");
                Equal("parada", rec.EndReason, "motivo do fim");
                Equal("2026-09-25 10:00:00", rec.Started, "começo");
                Equal("2026-09-25 10:00:08", rec.Ended, "fim");
                Equal(rec.Ended, rec.LastUsed, "o último uso de uma gravação nova é o fim dela");
                Equal(7200, rec.DurationMs, "duração");
                Equal("main", rec.WhoPlays, "quem jogou");
                Equal("desktop", rec.Target, "modo");
                Equal("Fluxo de teste", rec.FlowName, "nome do fluxo");

                Equal(0, rec.ShotAt(-5), "antes do começo");
                Equal(0, rec.ShotAt(1199), "no meio do primeiro segundo");
                Equal(1, rec.ShotAt(1200), "no segundo exato");
                Equal(7, rec.ShotAt(999999), "depois do fim");

                var again = RoundRecordings.Open(rec.Id);
                Assert(again != null && again.Shots.Count == 8 && again.Photos == 3 && again.Finished, "a gravação não reabriu igual");
                Assert(RoundRecordings.All().Exists(z => z.Id == rec.Id), "a lista das gravações não tem a nova");
                Assert(ReferenceEquals(rec, r.Finish("outra", DateTime.Now)), "terminar de novo deu outra gravação");
                Assert(!r.Feed(a, 9000), "depois do fim, uma olhada ainda foi aceita");
            }
            finally
            {
                r.Abandon();
                FreshRecordingsDir();
            }
        }

        // ---------------- the moments ----------------

        private static void TestRecordingMoments()
        {
            FreshRecordingsDir();
            try
            {
                // A still screen, then a panel over 40% of it: a moment. A
                // second panel 1 s later belongs to the same moment; a big
                // change 5 s later is another one.
                var still = Backdrop(320, 200, 21);
                var popup = Panel(still, new Rectangle(0, 0, 200, 128), 250);
                var second = Panel(popup, new Rectangle(200, 120, 120, 80), 10);
                var big = Panel(second, new Rectangle(0, 0, 320, 200), 30);
                Func<long, Pixels> scene = delegate(long t) { return t < 5000 ? still : t < 6000 ? popup : t < 10000 ? second : big; };
                var r = StartRecording("Momentos", new DateTime(2026, 9, 25, 11, 0, 0));
                for (long t = 0; t <= 12000; t += 1000) FeedAndWait(r, scene(t), t);
                var rec = r.Finish("parada", new DateTime(2026, 9, 25, 11, 0, 13));
                Equal("5000,10000", Joined(rec.Moments.ConvertAll(m => m.T)), "momentos de uma tela parada que muda");
                Equal("5,10", Joined(rec.Moments.ConvertAll(m => m.Shot)), "os momentos apontam para os segundos certos");

                // On a still screen, a banner of 1% of it is a moment (where
                // warnings, rewards and defeats show up). A small icon (0.2%)
                // is not, and neither is the whole screen moving by exactly
                // the tolerance.
                var calm = LowContrast(320, 200, 41);
                var banner = Panel(calm, new Rectangle(100, 60, 64, 10), 250);
                var icon = Panel(calm, new Rectangle(10, 10, 6, 6), 250);
                var dim = Shade(calm, RoundRecorder.CellTolerance);
                var sequence = new[] { calm, calm, icon, calm, dim, calm, banner, banner };
                r = StartRecording("Aviso", new DateTime(2026, 9, 25, 11, 1, 0));
                for (int i = 0; i < sequence.Length; i++) FeedAndWait(r, sequence[i], i * 1000L);
                rec = r.Finish("parada", new DateTime(2026, 9, 25, 11, 1, 9));
                Equal("6000", Joined(rec.Moments.ConvertAll(m => m.T)), "momentos numa tela parada: aviso, ícone, brilho");

                // A banner that changes only the colour (as bright as the game
                // behind it: a red panel over a grey game) is a moment too.
                var tinted = CopyOf(calm);
                double grayGap = 0;
                for (int y = 80; y < 120; y++)
                    for (int x = 40; x < 280; x++)
                    {
                        int o = (y * 320 + x) * 3;
                        int g0 = (calm.Bgr[o + 2] * 30 + calm.Bgr[o + 1] * 59 + calm.Bgr[o] * 11) / 100;
                        tinted.Bgr[o] = (byte)(g0 + 60);
                        tinted.Bgr[o + 1] = (byte)(g0 - 42);
                        tinted.Bgr[o + 2] = (byte)(g0 + 60);
                        int g1 = (tinted.Bgr[o + 2] * 30 + tinted.Bgr[o + 1] * 59 + tinted.Bgr[o] * 11) / 100;
                        grayGap += Math.Abs(g1 - g0);
                    }
                // The probe: its brightness did not change (by brightness alone it is invisible).
                Assert(grayGap / (240 * 40) < 2, "a faixa colorida mudou o brilho (a prova não valeria)");
                r = StartRecording("Cor", new DateTime(2026, 9, 25, 11, 1, 30));
                var colours = new[] { calm, calm, calm, tinted, tinted };
                for (int i = 0; i < colours.Length; i++) FeedAndWait(r, colours[i], i * 1000L);
                rec = r.Finish("parada", new DateTime(2026, 9, 25, 11, 1, 36));
                Equal("3000", Joined(rec.Moments.ConvertAll(m => m.T)), "uma faixa que só muda a cor não virou momento");

                // A game that always moves (a fifth of the screen changes
                // every second): a banner of 5% is no moment there, a cut to a
                // dark screen is; and its first change is only the baseline.
                var still3 = LowContrast(320, 200, 51);
                Func<int, Pixels> moving = delegate(int k) { var p = CopyOf(still3); Paste(p, Backdrop(64, 200, 60 + k), new Point(0, 0)); return p; };
                r = StartRecording("Movimento", new DateTime(2026, 9, 25, 11, 2, 0));
                for (int k = 0; k < 12; k++)
                {
                    var frame = k == 6 ? Panel(moving(k), new Rectangle(120, 80, 160, 20), 250) : k == 9 ? Panel(moving(k), new Rectangle(0, 0, 320, 200), 20) : moving(k);
                    FeedAndWait(r, frame, k * 1000L);
                }
                rec = r.Finish("parada", new DateTime(2026, 9, 25, 11, 2, 13));
                Equal("9000", Joined(rec.Moments.ConvertAll(m => m.T)), "momentos de um jogo que sempre se mexe");
            }
            finally { FreshRecordingsDir(); }
        }

        // ---------------- the limits ----------------

        private static void TestRecordingLimits()
        {
            FreshRecordingsDir();
            var a = Backdrop(160, 100, 51);
            var b = Backdrop(160, 100, 52);
            long maxMs = RoundRecorder.MaxMinutes * 60000L;
            long oldMax = RoundRecorder.MaxBytes;
            try
            {
                // 20 minutes: the last second before it is recorded; the look
                // at 20:00 stops the recording, once, with the reason.
                var r = StartRecording("Tempo", new DateTime(2026, 9, 25, 12, 0, 0));
                var said = new List<string>();
                r.Stopped += delegate(string why) { lock (said) said.Add(why); };
                Assert(FeedAndWait(r, a, 0), "a primeira olhada não foi gravada");
                Assert(FeedAndWait(r, b, maxMs - 1), "o último segundo antes dos 20 minutos não foi gravado");
                Assert(!r.Feed(a, maxMs), "a olhada dos 20 minutos foi gravada");
                Assert(!r.Accepting, "aos 20 minutos a gravação continuou aceitando fotos");
                Assert(!r.Feed(b, maxMs + 5000), "depois dos 20 minutos uma olhada foi gravada");
                Equal("chegou a 20 minutos", Joined(said), "o aviso dos 20 minutos (uma vez)");
                var rec = r.Finish("parada", new DateTime(2026, 9, 25, 12, 20, 1));
                Equal("chegou a 20 minutos", rec.EndReason, "o motivo guardado é o do limite");
                Equal(2, rec.Shots.Count, "segundos até o limite");

                // With no look coming (the game out of the front), the clock
                // of the bar stops it at 20 minutes.
                r = StartRecording("Relógio", new DateTime(2026, 9, 25, 12, 30, 0));
                said.Clear();
                r.Stopped += delegate(string why) { lock (said) said.Add(why); };
                FeedAndWait(r, a, 0);
                r.CheckClock(maxMs - 1);
                Assert(r.Accepting && said.Count == 0, "o relógio parou a gravação antes dos 20 minutos");
                r.CheckClock(maxMs);
                Assert(!r.Accepting, "o relógio não parou a gravação aos 20 minutos");
                Equal("chegou a 20 minutos", Joined(said), "o aviso do relógio");
                r.Finish("parada", DateTime.Now);

                // The disk: refused below the minimum to start (no folder is
                // left), started at exactly the minimum.
                int before = Directory.Exists(RoundRecordings.Dir) ? Directory.GetDirectories(RoundRecordings.Dir).Length : 0;
                RoundRecorder.FreeSpaceForTests = delegate { return RoundRecorder.MinFreeToStart - 1; };
                string refusal;
                Assert(RoundRecorder.Start("Disco", "P", false, "desktop", "Jogo", DateTime.Now, out refusal) == null, "com o disco quase cheio, a gravação começou");
                StringContains(refusal, "livres no disco", "a recusa não disse o espaço livre");
                StringContains(refusal, "Há só 499 MB livres", "a recusa não disse o espaço livre, arredondado para baixo");
                StringContains(refusal, "pelo menos 500 MB", "a recusa não disse quanto liberar");
                Equal(before, Directory.Exists(RoundRecordings.Dir) ? Directory.GetDirectories(RoundRecordings.Dir).Length : 0, "a recusa deixou uma pasta");

                long free = RoundRecorder.MinFreeToStart;
                RoundRecorder.FreeSpaceForTests = delegate { return Interlocked.Read(ref free); };
                r = StartRecording("Disco", new DateTime(2026, 9, 25, 13, 0, 0));
                var stopped = new ManualResetEvent(false);
                string reason = null;
                r.Stopped += delegate(string why) { reason = why; stopped.Set(); };
                FeedAndWait(r, a, 0);
                // Exactly the minimum to go on: goes on.
                Interlocked.Exchange(ref free, RoundRecorder.MinFreeToGoOn);
                Assert(FeedAndWait(r, b, 1000), "com o mínimo exato livre, a foto não foi gravada");
                // Below it: the next new photo stops it, and is not written.
                Interlocked.Exchange(ref free, RoundRecorder.MinFreeToGoOn - 1);
                Assert(r.Feed(a, 2000), "a olhada nem entrou na fila");
                Assert(stopped.WaitOne(5000), "com o disco quase cheio, a gravação não parou");
                StringContains(reason, "o disco ficou quase cheio", "o motivo do disco");
                Assert(!r.Accepting, "com o disco quase cheio, ainda aceita fotos");
                rec = r.Finish("parada", DateTime.Now);
                Equal(2, rec.Shots.Count, "a foto do disco cheio foi gravada");
                Assert(!File.Exists(Path.Combine(rec.Folder, "f000003.jpg")), "a foto do disco cheio ficou no disco");
                StringContains(rec.EndReason, "o disco ficou quase cheio", "o motivo guardado do disco");
                RoundRecorder.FreeSpaceForTests = null;

                // The size of one recording: past it, the next new photo stops it.
                RoundRecorder.MaxBytes = 1;
                r = StartRecording("Tamanho", new DateTime(2026, 9, 25, 13, 10, 0));
                stopped.Reset();
                reason = null;
                r.Stopped += delegate(string why) { reason = why; stopped.Set(); };
                FeedAndWait(r, a, 0);
                // The same screen costs nothing: it goes on.
                Assert(FeedAndWait(r, a, 1000), "uma tela igual, que não ocupa nada, foi recusada pelo tamanho");
                Assert(r.Feed(b, 2000), "a olhada nem entrou na fila");
                Assert(stopped.WaitOne(5000), "passado o tamanho, a gravação não parou");
                StringContains(reason, "chegou a", "o motivo do tamanho");
                rec = r.Finish("parada", DateTime.Now);
                Equal(2, rec.Shots.Count, "a foto além do tamanho foi gravada");
                RoundRecorder.MaxBytes = oldMax;

                // A failure writing: the recording stops and says it; the app goes on.
                r = StartRecording("Erro", new DateTime(2026, 9, 25, 13, 20, 0));
                stopped.Reset();
                reason = null;
                r.Stopped += delegate(string why) { reason = why; stopped.Set(); };
                FeedAndWait(r, a, 0);
                RoundRecorder.BeforeWriteForTests = delegate { throw new IOException("o disco sumiu"); };
                Assert(r.Feed(b, 1000), "a olhada nem entrou na fila");
                Assert(stopped.WaitOne(5000), "com erro ao salvar, a gravação não parou");
                StringContains(reason, "não consegui salvar a foto", "o motivo do erro");
                StringContains(reason, "o disco sumiu", "o motivo do erro não trouxe o que o Windows disse");
                RoundRecorder.BeforeWriteForTests = null;
                rec = r.Finish("parada", DateTime.Now);
                Equal(1, rec.Shots.Count, "segundos antes do erro");

                // A slow disk: the queue holds three; a second that finds it
                // full is tried again on the next look and counted once.
                var entered = new ManualResetEvent(false);
                var release = new ManualResetEvent(false);
                r = StartRecording("Lento", new DateTime(2026, 9, 25, 13, 30, 0));
                RoundRecorder.BeforeWriteForTests = delegate { entered.Set(); release.WaitOne(10000); };
                Assert(r.Feed(a, 0), "a primeira olhada não entrou");
                Assert(entered.WaitOne(5000), "o escritor não pegou a primeira foto");
                Assert(r.Feed(b, 1000) && r.Feed(a, 2000) && r.Feed(b, 3000), "a fila não aceitou três");
                Assert(!r.Feed(a, 4000), "a fila cheia aceitou mais uma");
                Assert(!r.Feed(a, 4300), "a fila cheia aceitou mais uma no mesmo segundo");
                Equal(0, r.Now().Skipped, "contou um segundo ainda recuperável");
                Assert(!r.Feed(b, 5000), "a fila cheia aceitou mais uma no segundo seguinte");
                Equal(1, r.Now().Skipped, "só o primeiro segundo já era irrecuperável");
                RoundRecorder.BeforeWriteForTests = null;
                release.Set();
                Assert(WaitUntil(delegate { return r.Now().Shots == 4; }, 5000), "a fila não foi escrita");
                rec = r.Finish("parada", DateTime.Now);
                Equal("0,1000,2000,3000", Joined(rec.Shots.ConvertAll(s => s.T)), "os segundos da fila");
                Equal(2, rec.Skipped, "segundos perdidos contados uma vez cada");
                Assert(!rec.Shots.Exists(s => s.BreakBefore), "atraso de disco virou troca de foco em Fluxos");

                // A retry accepted in time still needs to reach the index.
                entered.Reset(); release.Reset();
                r = StartRecording("Recuperação interrompida", DateTime.Now);
                RoundRecorder.BeforeWriteForTests = delegate { entered.Set(); release.WaitOne(10000); };
                Assert(r.Feed(a, 0) && entered.WaitOne(5000), "não iniciou a gravação lenta");
                Assert(r.Feed(a, 1000) && r.Feed(a, 2000) && r.Feed(a, 3000) && !r.Feed(a, 4000),
                    "não houve recusa com a fila cheia");
                release.Set();
                Assert(WaitUntil(delegate { return r.Now().Shots == 4; }, 5000), "escritor não avançou");
                RoundRecorder.BeforeWriteForTests = delegate { throw new IOException("erro na repetição"); };
                Assert(r.Feed(a, 4800), "a repetição não entrou na fila");
                rec = r.Finish("parada", DateTime.Now);
                Equal(4, rec.Shots.Count, "a repetição com erro virou foto");
                Equal(1, rec.Skipped, "a recuperação com erro foi considerada concluída");
            }
            finally
            {
                RoundRecorder.FreeSpaceForTests = null;
                RoundRecorder.BeforeWriteForTests = null;
                RoundRecorder.MaxBytes = oldMax;
                FreshRecordingsDir();
            }
        }

        // ---------------- an app closed in the middle ----------------

        private static void TestRecordingSurvivesClose()
        {
            FreshRecordingsDir();
            try
            {
                var a = Backdrop(160, 100, 61);
                var b = Backdrop(160, 100, 62);
                var r = StartRecording("Fechado", new DateTime(2026, 9, 25, 14, 0, 0));
                for (long t = 0; t <= 25000; t += 1000) FeedAndWait(r, (t / 1000) % 2 == 0 ? a : b, t);
                // Never finished: what the folder holds is the index of 20 s.
                var left = RoundRecording.Load(r.Folder);
                Assert(left != null, "a gravação interrompida não pôde ser lida");
                Assert(!left.Finished, "a gravação interrompida ficou como terminada");
                Equal(21, left.Shots.Count, "o índice escrito a cada 10 s não tem os segundos até 20 s");
                Equal(20000, left.DurationMs, "duração até o último índice");
                Assert(File.Exists(left.PhotoPath(20)), "a foto do último segundo do índice não está lá");
                Assert(RoundRecordings.Exists(left.Id), "a gravação interrompida não abre");
                // Cancelled: nothing is kept.
                string folder = r.Folder;
                r.Abandon();
                Assert(!Directory.Exists(folder), "cancelar deixou a pasta da gravação");
                // Nothing recorded: no folder is left either.
                r = StartRecording("Vazia", new DateTime(2026, 9, 25, 14, 10, 0));
                folder = r.Folder;
                Assert(r.Finish("parada", DateTime.Now) == null, "uma gravação sem nenhum segundo foi guardada");
                Assert(!Directory.Exists(folder), "uma gravação sem nenhum segundo deixou a pasta");
            }
            finally { FreshRecordingsDir(); }
        }

        // ---------------- the folder's upkeep ----------------

        private static RoundRecording MakeRecordingAt(DateTime when, int seed)
        {
            var r = StartRecording("Fluxo " + seed, when);
            FeedAndWait(r, Backdrop(64, 48, seed), 0);
            FeedAndWait(r, Backdrop(64, 48, seed + 1), 1000);
            var rec = r.Finish("parada", when);
            Assert(rec != null, "a gravação não ficou salva");
            return rec;
        }

        private static void TestRecordingCleanup()
        {
            FreshRecordingsDir();
            string outside = NewTempDir();
            string link = null;
            try
            {
                var now = new DateTime(2026, 9, 25, 12, 0, 0);
                var old8 = MakeRecordingAt(now.AddDays(-8), 1);
                var young6 = MakeRecordingAt(now.AddDays(-6), 3);
                var exactly7 = MakeRecordingAt(now.AddDays(-7), 5);
                var old31 = MakeRecordingAt(now.AddDays(-31), 7);
                var kept40 = MakeRecordingAt(now.AddDays(-40), 9);
                var opened = MakeRecordingAt(now.AddDays(-20), 11);
                Assert(RoundRecordings.Touch(opened.Id, now.AddDays(-1)), "abrir não marcou o uso");
                Equal("2026-09-24 12:00:00", RoundRecordings.Open(opened.Id).LastUsed, "o uso marcado");

                // Not recordings: a folder of another name, and a folder with
                // a recording's name that leads elsewhere.
                var foreign = Path.Combine(RoundRecordings.Dir, "minhas coisas");
                Directory.CreateDirectory(foreign);
                File.WriteAllText(Path.Combine(foreign, "index.json"), "{}");
                File.WriteAllText(Path.Combine(outside, "index.json"), File.ReadAllText(Path.Combine(old31.Folder, RoundRecording.IndexName)));
                File.WriteAllBytes(Path.Combine(outside, "f000001.jpg"), File.ReadAllBytes(old31.PhotoPath(0)));
                var linkId = RoundRecordings.NewId(now.AddDays(-50));
                link = Path.Combine(RoundRecordings.Dir, linkId);
                MakeJunction(link, outside);
                // The app closed within the first second: no index. Two days
                // old, it goes even with "Nunca"; hours old, it stays. One
                // with an index that cannot be read now stays.
                var bare = Path.Combine(RoundRecordings.Dir, RoundRecordings.NewId(now.AddDays(-2)));
                Directory.CreateDirectory(bare);
                File.WriteAllBytes(Path.Combine(bare, "f000001.jpg"), new byte[] { 1, 2, 3 });
                var fresh = Path.Combine(RoundRecordings.Dir, RoundRecordings.NewId(now.AddHours(-3)));
                Directory.CreateDirectory(fresh);
                File.WriteAllBytes(Path.Combine(fresh, "f000001.jpg"), new byte[] { 1, 2, 3 });
                var garbled = Path.Combine(RoundRecordings.Dir, RoundRecordings.NewId(now.AddDays(-90)));
                Directory.CreateDirectory(garbled);
                File.WriteAllText(Path.Combine(garbled, RoundRecording.IndexName), "{{{ não é json");

                long own = 0;
                foreach (var rec in new[] { old8, young6, exactly7, old31, kept40, opened })
                    foreach (var f in Directory.GetFiles(rec.Folder)) own += new FileInfo(f).Length;
                foreach (var d in new[] { bare, fresh, garbled })
                    foreach (var f in Directory.GetFiles(d)) own += new FileInfo(f).Length;
                Equal(own, RoundRecordings.TotalBytes(), "o total guardado não é o das gravações (sem a junção e a pasta alheia)");
                Assert(!RoundRecordings.All().Exists(z => z.Id == linkId), "a junção entrou na lista das gravações");

                // Never: only the folder without index of two days goes.
                var gone = RoundRecordings.Cleanup(0, now, null);
                Equal(Path.GetFileName(bare), Joined(gone), "com Nunca, a limpeza apagou outra coisa");
                Assert(Directory.Exists(fresh) && Directory.Exists(garbled), "a limpeza apagou a pasta sem índice recente ou a de índice ilegível");

                // 30 days, the old one of 40 days kept (being recorded, say).
                gone = RoundRecordings.Cleanup(30, now, new[] { kept40.Id });
                Equal(old31.Id, Joined(gone), "30 dias");

                // 7 days: 8 and exactly 7 go; 6, the one opened yesterday and the kept one stay.
                gone = RoundRecordings.Cleanup(7, now, new[] { kept40.Id });
                gone.Sort(StringComparer.Ordinal);
                var expected = new List<string> { old8.Id, exactly7.Id };
                expected.Sort(StringComparer.Ordinal);
                Equal(Joined(expected), Joined(gone), "7 dias");
                Assert(RoundRecordings.Exists(young6.Id) && RoundRecordings.Exists(opened.Id) && RoundRecordings.Exists(kept40.Id), "a limpeza apagou uma gravação em uso");

                // Never through a junction, never another folder.
                Assert(File.Exists(Path.Combine(outside, "index.json")) && File.Exists(Path.Combine(outside, "f000001.jpg")), "a limpeza entrou na junção");
                Assert(!RoundRecordings.Delete(linkId), "apagar pela junção disse que apagou");
                Assert(File.Exists(Path.Combine(outside, "f000001.jpg")), "apagar entrou na junção");
                Assert(File.Exists(Path.Combine(foreign, "index.json")), "a limpeza mexeu numa pasta de outro nome");

                // A file someone put in a recording's folder stays, and so
                // does the folder; the recording is gone.
                File.WriteAllText(Path.Combine(young6.Folder, "nota.txt"), "minha nota");
                Assert(RoundRecordings.Delete(young6.Id), "com um arquivo alheio, a gravação não foi apagada");
                Assert(File.Exists(Path.Combine(young6.Folder, "nota.txt")), "apagar a gravação levou um arquivo alheio");
                Assert(!RoundRecordings.Exists(young6.Id), "a gravação apagada ainda abre");
                Assert(Directory.GetFiles(young6.Folder).Length == 1, "sobrou arquivo da gravação na pasta");
                StringContains(RoundRecordings.LastError, "não são dela", "apagar não disse que ficaram arquivos alheios");
                Assert(!RoundRecordings.Delete("..\\Macros") && !RoundRecordings.Delete("C:\\Windows"), "um nome inválido foi aceito para apagar");

                // Apagar todas, except the one kept.
                int n = RoundRecordings.DeleteAll(new[] { kept40.Id });
                Assert(RoundRecordings.Exists(kept40.Id), "Apagar todas levou a que estava protegida");
                Assert(!RoundRecordings.Exists(opened.Id), "Apagar todas deixou uma gravação");
                Assert(n >= 2, "Apagar todas contou " + n);
                Assert(File.Exists(Path.Combine(outside, "f000001.jpg")) && File.Exists(Path.Combine(foreign, "index.json")), "Apagar todas mexeu no que não é gravação");
                Assert(RoundRecordings.Delete(kept40.Id) && !Directory.Exists(kept40.Folder), "a última gravação não foi apagada com a pasta");
            }
            finally
            {
                if (link != null && Directory.Exists(link)) Directory.Delete(link);   // the junction only
                FreshRecordingsDir();
                Directory.Delete(outside, true);
            }
        }

        // ---------------- the flow keeps only its name ----------------

        private static void TestRecordingLinkAndIndex()
        {
            FreshRecordingsDir();
            const string id = "20260925-103215-7f3a";
            var f = new Flow { Name = "Com gravação" };
            f.Recording = id;
            var back = Flow.FromJson(f.ToJson());
            Equal(id, back.Recording, "o fluxo não guardou a gravação");
            foreach (var bad in new[] { "..\\x", "C:\\Windows", "20260925-103215-7F3A", "20261325-103215-7f3a", "20260925-103215-7f3a\\..", " " + id, "20260925103215-7f3a0", null })
            {
                f.Recording = bad;
                f.Sanitized();
                Equal("", f.Recording, "o fluxo aceitou \"" + bad + "\" como gravação");
            }
            Assert(new Flow().Recording == "", "fluxo novo com gravação");

            // Exported: the file does not carry it (the flow here keeps it).
            f.Recording = id;
            List<string> missing;
            var bundle = FlowLibrary.ExportBundle(f, out missing);
            var root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(bundle) as Dictionary<string, object>;
            var sent = Flow.FromJson(root["Flow"] as string);
            Equal("", sent.Recording, "o fluxo exportado levou a gravação");
            Equal(id, f.Recording, "exportar tirou a gravação do fluxo daqui");

            // Imported with one: it does not stay (it is on the sender's PC).
            var carrying = new Flow { Name = "Recebido com gravação " + Guid.NewGuid().ToString("N").Substring(0, 6) };
            carrying.Recording = id;
            var crafted = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(new Dictionary<string, object>
            {
                { "MacroTouchFluxo", 1 }, { "Flow", carrying.ToJson() }, { "Macros", new Dictionary<string, object>() }
            });
            var imported = FlowLibrary.ImportBundle(crafted);
            try
            {
                Equal("", Flow.Load(imported.FlowPath).Recording, "o fluxo importado trouxe a gravação de outro PC");
            }
            finally { File.Delete(imported.FlowPath); }

            // The setting: 7 by default, 30 and never kept, anything else 7.
            Equal(7, new Settings().RecordingKeepDays, "o padrão da limpeza");
            byte[] saved = File.Exists(Settings.FilePath) ? File.ReadAllBytes(Settings.FilePath) : null;
            try
            {
                foreach (var pair in new[] { new[] { "30", "30" }, new[] { "0", "0" }, new[] { "5", "7" }, new[] { "-1", "7" } })
                {
                    File.WriteAllText(Settings.FilePath, "{\"RecordingKeepDays\":" + pair[0] + "}", System.Text.Encoding.UTF8);
                    Equal(int.Parse(pair[1]), Settings.Load().RecordingKeepDays, "limpeza lida de " + pair[0]);
                }
                File.WriteAllText(Settings.FilePath, "{\"ThemeName\":\"Escuro\"}", System.Text.Encoding.UTF8);
                Equal(7, Settings.Load().RecordingKeepDays, "um settings.json antigo, sem o campo, não ficou com 7");
            }
            finally
            {
                if (saved != null) File.WriteAllBytes(Settings.FilePath, saved);
                else if (File.Exists(Settings.FilePath)) File.Delete(Settings.FilePath);
            }

            // An index changed by hand: seconds out of order, pointing past
            // the photos or at a file of another size are left out; the
            // moments follow the seconds that stay.
            var dir = Path.Combine(RoundRecordings.Dir, id);
            Directory.CreateDirectory(dir);
            try
            {
                var tampered = new RoundRecording { Photos = 2, Started = "2026-09-25 10:32:15", Ended = "ontem", LastUsed = "2026-09-25 10:40:00", WhoPlays = "alguém", Target = "Android" };
                tampered.Shots.Add(new RecordingShot { T = 0, F = 1, W = 100, H = 80 });
                tampered.Shots.Add(new RecordingShot { T = 1000, F = 3, W = 100, H = 80 });     // no such photo
                tampered.Shots.Add(new RecordingShot { T = 2000, F = 1, W = 90, H = 80 });      // file 1 of another size
                tampered.Shots.Add(new RecordingShot { T = 1500, F = 2, W = 100, H = 80 });     // out of order? no: 1500 > 0
                tampered.Shots.Add(new RecordingShot { T = 1400, F = 2, W = 100, H = 80 });     // before the one kept
                tampered.Shots.Add(new RecordingShot { T = 3000, F = 2, W = 4, H = 80 });       // too small
                tampered.Shots.Add(new RecordingShot { T = 4000, F = 2, W = 100, H = 80 });
                tampered.Moments.Add(new RecordingMoment { T = 99, Shot = 3 });
                tampered.Moments.Add(new RecordingMoment { T = 99, Shot = 2 });   // a second left out
                tampered.Moments.Add(new RecordingMoment { T = 99, Shot = 6 });
                tampered.Moments.Add(new RecordingMoment { T = 99, Shot = 40 });
                File.WriteAllText(Path.Combine(dir, RoundRecording.IndexName), RoundRecording.NewSerializer().Serialize(tampered));
                var read = RoundRecordings.Open(id);
                Assert(read != null, "o índice mexido não abriu");
                Equal("0,1500,4000", Joined(read.Shots.ConvertAll(s => s.T)), "os segundos que ficam");
                Equal("1,2", Joined(read.Moments.ConvertAll(m => m.Shot)), "os momentos seguem os segundos que ficam");
                Equal("1500,4000", Joined(read.Moments.ConvertAll(m => m.T)), "o tempo do momento é o do segundo");
                Equal(id, read.Id, "o nome é o da pasta");
                Equal("", read.Ended, "data inválida");
                Assert(!read.Finished, "com fim inválido, ficou como terminada");
                Equal("main", read.WhoPlays, "quem joga inválido");
                Equal("", read.Target, "modo inválido");
                Equal(4000, read.DurationMs, "duração corrigida pelo último segundo");
                Equal(2, read.Photos, "o número de fotos não é o dos arquivos que os segundos citam");

                // A photo count beyond the files the seconds point at is not believed
                // (the search would size its work by it).
                var bloated = new RoundRecording { Photos = 2000000000, Started = "2026-09-25 10:32:15" };
                bloated.Shots.Add(new RecordingShot { T = 0, F = 1, W = 100, H = 80 });
                bloated.Shots.Add(new RecordingShot { T = 1000, F = 2, W = 100, H = 80 });
                File.WriteAllText(Path.Combine(dir, RoundRecording.IndexName), RoundRecording.NewSerializer().Serialize(bloated));
                Equal(2, RoundRecordings.Open(id).Photos, "o número de fotos inventado no índice valeu");
            }
            finally { FreshRecordingsDir(); }

            // Replaced in one flow, a recording another flow also holds stays;
            // held by no other, it goes.
            FreshFlows();
            try
            {
                var shared = MakeRecordingAt(DateTime.Now.AddHours(-3), 151);
                string pa = FlowLibrary.Save(new Flow { Recording = shared.Id }, "Fluxo A");
                string pb = FlowLibrary.Save(new Flow { Recording = shared.Id }, "Fluxo B");
                string replaced;
                Equal(null, MainForm.LinkRecordingIfCurrent(pa, MakeRecordingAt(DateTime.Now.AddHours(-2), 161), shared.Id, out replaced), "ligar a gravação nova ao fluxo A falhou");
                Equal(shared.Id, replaced, "a troca não disse qual gravação saiu");
                Assert(RoundRecordings.Exists(shared.Id), "trocar a gravação do fluxo A apagou a que o fluxo B ainda usa");
                Equal(null, MainForm.LinkRecordingIfCurrent(pb, MakeRecordingAt(DateTime.Now.AddHours(-1), 171), shared.Id, out replaced), "ligar a gravação nova ao fluxo B falhou");
                Assert(!RoundRecordings.Exists(shared.Id), "a gravação trocada, sem outro fluxo que a use, ficou");
            }
            finally { FreshFlows(); FreshRecordingsDir(); }

            // Brought from another copy: one that stopped half way is not taken
            // for the recording, and the next time it is made whole.
            string other = NewTempDir();
            try
            {
                var src = MakeRecordingAt(DateTime.Now.AddHours(-1), 181);
                string to = Path.Combine(Path.Combine(other, RoundRecordings.FolderName), src.Id);
                string error;
                int copied = 0;
                RoundRecordings.CopyFileForTests = delegate(string name) { if (++copied == 2) throw new IOException("o disco encheu (teste)"); };
                Assert(!RoundRecordings.CopyRecording(Settings.Dir, other, src.Id, out error), "a cópia que parou no meio disse que trouxe");
                Assert(error != null, "a cópia que parou no meio não disse por quê");
                Assert(!Directory.Exists(to), "a cópia pela metade ficou com o nome da gravação");
                RoundRecordings.CopyFileForTests = null;
                Assert(RoundRecordings.CopyRecording(Settings.Dir, other, src.Id, out error), "a segunda vez não trouxe: " + error);
                Equal(Directory.GetFiles(src.Folder).Length, Directory.GetFiles(to).Length, "a cópia refeita não trouxe todos os arquivos");
                Assert(!Directory.Exists(to + RoundRecordings.PartialSuffix), "sobrou a cópia pela metade");
            }
            finally
            {
                RoundRecordings.CopyFileForTests = null;
                if (Directory.Exists(other)) Directory.Delete(other, true);
                FreshRecordingsDir();
            }
        }
    }
}
