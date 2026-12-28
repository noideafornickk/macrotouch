using System;
using System.Drawing;
using System.IO;
using System.Threading;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RegisterMacroFrameExtraWriteTests()
        {
            Run("Imagens do macro: erro em extra preserva a foto regular já na fila", TestMacroExtraQueueFailure);
            Run("Imagens do macro: falha na foto ou miniatura extra desfaz só o par incompleto", TestMacroExtraPairFailure);
            Run("Imagens do macro: erro no índice compartilhado continua fatal durante uma extra", TestMacroExtraIndexFailure);
            Run("Imagens do macro: aceita 300 extras e reserva o próximo segundo", TestMacroExtraCountLimit);
            Run("Imagens do macro: 64 MiB incluem a miniatura e cancelam extras na fila", TestMacroExtraByteLimit);
        }

        private static void TestMacroExtraQueueFailure()
        {
            var previous = RoundRecorder.BeforeWriteForTests;
            using (var entered = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            using (var capture = StartMacroFrames3526())
            {
                try
                {
                    int starts = 0;
                    RoundRecorder.BeforeWriteForTests = delegate
                    {
                        if (++starts != 2) return;
                        entered.Set();
                        if (!release.WaitOne(5000)) throw new TimeoutException();
                        throw new IOException("falha isolada na extra");
                    };
                    Assert(capture.Feed(Backdrop(64, 40, 40), 0), "sem foto inicial");
                    capture.BreakContinuity();
                    var extra = Backdrop(64, 40, 70);
                    Assert(WaitUntil(delegate { return capture.Offer(extra, 300, true); }, 3000) &&
                        entered.WaitOne(3000), "o escritor não recebeu a extra");
                    Assert(capture.Offer(Backdrop(64, 40, 80), 600, true) &&
                        capture.Feed(Backdrop(64, 40, 90), 1000), "não enfileirou o restante");
                    release.Set();
                    Equal(capture.Id, capture.Finish("fim", DateTime.Now), "descartou a galeria");
                    var rec = RoundRecordings.Open(capture.Id);
                    Equal("0,1000", Joined(rec.Shots.ConvertAll(s => s.T)), "perdeu a regular ou gravou outra extra");
                    Assert(!rec.Shots[0].BreakBefore && rec.Shots[1].BreakBefore,
                        "a extra perdida consumiu a interrupção ou alterou a foto anterior");
                    Equal(0, rec.Skipped, "a falha da extra contou como segundo perdido");
                }
                finally
                {
                    release.Set();
                    capture.Discard();
                    RoundRecorder.BeforeWriteForTests = previous;
                }
            }
        }

        private static void TestMacroExtraPairFailure()
        {
            foreach (bool failThumb in new[] { false, true })
            using (var capture = StartMacroFrames3526())
            {
                try
                {
                    Assert(capture.Feed(Backdrop(64, 40, 20), 0) &&
                        WaitUntil(delegate { return capture.Status.Shots == 1; }, 3000), "sem foto inicial");
                    string dir = RoundRecordings.FolderOf(capture.Id);
                    string photo = Path.Combine(dir, RoundRecording.PhotoName(2));
                    string thumb = Path.Combine(dir, RoundRecording.ThumbName(2));
                    string occupied = failThumb ? thumb : photo;
                    using (var blocker = File.Open(occupied, FileMode.CreateNew, FileAccess.Write)) blocker.WriteByte(77);
                    var next = Backdrop(64, 40, 90);
                    Assert(WaitUntil(delegate { return capture.Offer(next, 350, true); }, 3000) &&
                        WaitUntil(delegate { return !capture.CanSampleExtra; }, 3000), "não desativou as extras com erro");
                    Assert(WaitUntil(delegate { return !capture.Accepting; }, 3000) &&
                        capture.Status.Shots == 1 && capture.Status.Photos == 1,
                        "publicou meio par ou permitiu outra gravação sobre o nome ocupado");
                    Assert(File.ReadAllBytes(occupied)[0] == 77 && !File.Exists(failThumb ? photo : thumb),
                        "apagou o arquivo preexistente ou deixou o par incompleto");
                    Assert(!capture.Feed(next, 1000), "tentou gravar por cima de um arquivo existente");
                    Equal(capture.Id, capture.Finish("fim", DateTime.Now), "perdeu a galeria após a falha");
                    var rec = RoundRecordings.Open(capture.Id);
                    Equal("1", Joined(rec.Shots.ConvertAll(s => s.F)), "incluiu o par incompleto");
                    using (var small = rec.LoadThumb(0))
                        Assert(small != null && rec.LoadPixels(0) != null, "par anterior inválido");
                    Assert(rec.EndReason.Contains("já existe") && File.ReadAllBytes(occupied)[0] == 77,
                        "faltou o motivo ou o arquivo conflitante foi alterado");
                }
                finally { capture.Discard(); }
            }
        }

        private static void TestMacroExtraIndexFailure()
        {
            using (var capture = StartMacroFrames3526())
            {
                try
                {
                    // First checkpoint at 500 ms. The extra at 10,500 ms owns
                    // the next checkpoint, so this exercises the writer's swap.
                    Assert(capture.Feed(Backdrop(64, 40, 20), 500) && WaitUntil(delegate
                    {
                        var rec = RoundRecordings.Open(capture.Id);
                        return rec != null && rec.Shots.Count == 1;
                    }, 3000), "sem índice inicial");
                    Assert(capture.Feed(Backdrop(64, 40, 40), 10000) &&
                        WaitUntil(delegate { return capture.Status.Shots == 2; }, 3000), "sem a regular");
                    string index = Path.Combine(RoundRecordings.FolderOf(capture.Id), RoundRecording.IndexName);
                    using (File.Open(index, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        var extra = Backdrop(64, 40, 60);
                        Assert(WaitUntil(delegate { return capture.Offer(extra, 10500, true); }, 3000),
                            "não aceitou a extra do índice");
                        Assert(WaitUntil(delegate { return !capture.Accepting; }, 5000) && capture.Status.Shots == 3,
                            "ignorou o erro no índice compartilhado");
                    }
                    Assert(capture.Finish("fim", DateTime.Now) == null, "publicou uma galeria com erro compartilhado");
                }
                finally { capture.Discard(); }
            }
        }

        private static RoundRecorder StartMacroExtraWriter()
        {
            string why;
            var writer = RoundRecorder.StartMacroReference("Limites", "game.exe", new Size(64, 40), DateTime.Now, out why);
            Assert(writer != null, "não iniciou a gravação de teste: " + why);
            return writer;
        }

        private static void TestMacroExtraCountLimit()
        {
            var writer = StartMacroExtraWriter();
            using (var written = new AutoResetEvent(false))
            {
                try
                {
                    writer.Progress += delegate { written.Set(); };
                    var still = Backdrop(64, 40, 30);
                    Assert(writer.Feed(still, 0) && written.WaitOne(3000), "sem a inicial");
                    for (int i = 1; i <= 300; i++)
                    {
                        Assert(WaitUntil(delegate { return writer.FeedMacroExtra(still, i); }, 3000) &&
                            written.WaitOne(3000), "faltou a extra " + i);
                    }
                    Assert(!writer.CanSampleExtra && !writer.FeedMacroExtra(still, 301), "aceitou a extra 301");
                    Assert(writer.Feed(still, 1000), "o limite impediu a foto regular");
                    var rec = writer.Finish("fim", DateTime.Now);
                    Equal(302, rec.Shots.Count, "número de amostras reabertas");
                    Equal(1, rec.Photos, "as amostras iguais duplicaram o JPEG");
                }
                finally { writer.Abandon(); }
            }
        }

        private static void TestMacroExtraByteLimit()
        {
            var previous = RoundRecorder.BeforeWriteForTests;
            var writer = StartMacroExtraWriter();
            using (var entered = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            {
                try
                {
                    var a = Backdrop(64, 40, 35);
                    var b = Backdrop(64, 40, 60);
                    Assert(FeedAndWait(writer, a, 0), "sem a inicial");
                    Assert(FeedAndWait(writer, b, 1000), "sem a segunda foto");
                    // Leave room for exactly these two pairs, then write them
                    // again in order. No 64 MiB fixture needed.
                    long pairs = 0;
                    foreach (var path in Directory.GetFiles(writer.Folder, "*.jpg")) pairs += new FileInfo(path).Length;
                    SetField(typeof(RoundRecorder), writer, "_extraBytes", 64L * 1024 * 1024 - pairs);
                    Assert(WaitUntil(delegate { return writer.FeedMacroExtra(a, 1100); }, 3000) &&
                        WaitUntil(delegate { return writer.Now().LastMs == 1100; }, 3000) &&
                        writer.CanSampleExtra, "desativou as extras antes do limite");
                    RoundRecorder.BeforeWriteForTests = delegate { entered.Set(); release.WaitOne(5000); };
                    Assert(WaitUntil(delegate { return writer.FeedMacroExtra(b, 1200); }, 3000) &&
                        entered.WaitOne(3000), "não iniciou o último par");
                    Assert(writer.FeedMacroExtra(Backdrop(64, 40, 75), 1400) &&
                        writer.Feed(Backdrop(64, 40, 90), 2000), "fila incompleta");
                    release.Set();
                    Assert(WaitUntil(delegate { return writer.Now().LastMs == 2000; }, 5000) &&
                        writer.Accepting && !writer.CanSampleExtra, "o limite de bytes não isolou as extras");
                    var rec = writer.Finish("fim", DateTime.Now);
                    Equal("0,1000,1100,1200,2000", Joined(rec.Shots.ConvertAll(s => s.T)), "limite de pares no índice");
                    Equal(5, rec.Photos, "não publicou o último par completo");
                }
                finally
                {
                    release.Set();
                    writer.Abandon();
                    RoundRecorder.BeforeWriteForTests = previous;
                }
            }
        }
    }
}
