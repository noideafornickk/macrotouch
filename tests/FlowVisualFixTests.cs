using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Threading;
using MacroTouch.Ui;

namespace MacroTouch.Tests
{
    internal static partial class RegressionTests
    {
        private static void RunFlowVisualFixTests()
        {
            Run("3.3.4: F3 candidatos coloridos full e perto", TestColorCandidatesFull);
            Run("3.3.4: F3 candidatos coloridos coarse e negativo", TestColorCandidatesCoarse);
            Run("3.3.4: F3 custo visual em 720p e 1080p", TestColorCandidatesCost);
            Run("3.3.4: F4 callback antigo depois de mudar recorte", delegate { TestSearchRevision("cut"); });
            Run("3.3.4: F4 callback antigo depois de mudar foto", delegate { TestSearchRevision("photo"); });
            Run("3.3.4: F4 callback antigo durante arraste", delegate { TestSearchRevision("drag"); });
            Run("3.3.4: F4 callback antigo depois de cancelar", delegate { TestSearchRevision("cancel"); });
            Run("3.3.4: F4 callback antigo depois de Dispose", delegate { TestSearchRevision("dispose"); });
        }

        // Opposite colours, exactly the SAME grayscale bytes. More than six
        // decoys defeats both the old one-winner and the old coarse shortlist.
        private static Pixels IsoLuminant(int w, int h, int block, bool wrong)
        {
            var p = new Pixels(w, h);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int v = ((x / block * 17 + y / block * 29 + x / block * y / block * 13) % 7 < 3) ? 70 : 130;
                int o = (y * w + x) * 3, sign = wrong ? -1 : 1;
                p.Bgr[o] = (byte)(v + sign * 60);
                p.Bgr[o + 1] = (byte)v;
                p.Bgr[o + 2] = (byte)(v - sign * 22);
            }
            return p;
        }

        private static void TestColorCandidatesFull()
        {
            var n = IsoLuminant(8, 8, 1, false);
            var wrong = IsoLuminant(8, 8, 1, true);
            Equal(Joined(n.Gray()), Joined(wrong.Gray()), "os distratores devem ter cinza identico");
            var hay = new Pixels(64, 56);
            for (int y = 4; y <= 24; y += 10)
                for (int x = 4; x <= 24; x += 10) Paste(hay, wrong, new Point(x, y));
            var at = new Point(34, 24);
            Paste(hay, n, at);
            Equal(1, ImageFind.CoarseFactor(hay.Width, hay.Height, n.Width, n.Height), "fronteira full");
            foreach (bool near in new[] { false, true })
            {
                var look = ImageFind.Look(hay, n, new Rectangle(at, n.Size), hay.Size, near, 85, null);
                Assert(look.Found && look.Match.Location == at && look.Score == 100,
                    "full/near=" + near + " perdeu alvo atras de nove distratores: " + look.Match + ", " + look.Score);
            }
            Paste(hay, wrong, at);
            Assert(!ImageFind.Best(hay, new Rectangle(Point.Empty, hay.Size), n, 85).Found, "cor errada aprovada sem alvo");
        }

        private static void TestColorCandidatesCoarse()
        {
            var n = IsoLuminant(40, 24, 4, false);
            var wrong = IsoLuminant(40, 24, 4, true);
            Equal(Joined(n.Gray()), Joined(wrong.Gray()), "os distratores coarse devem ter cinza identico");
            var hay = new Pixels(560, 80);
            for (int i = 0; i < 10; i++) Paste(hay, wrong, new Point(4 + i * 48, 4));
            var at = new Point(500, 4);
            Paste(hay, n, at);
            Assert(ImageFind.CoarseFactor(hay.Width, hay.Height, n.Width, n.Height) > 1, "fronteira coarse");
            foreach (bool near in new[] { false, true })
            {
                var look = ImageFind.Look(hay, n, new Rectangle(at, n.Size), hay.Size, near, 85, null);
                Assert(look.Found && look.Match.Location == at && look.Score == 100,
                    "coarse/near=" + near + " perdeu alvo atras de dez distratores: " + look.Match + ", " + look.Score);
            }
            var dark = CopyOf(n);
            for (int i = 0; i < dark.Bgr.Length; i++) dark.Bgr[i] = (byte)(dark.Bgr[i] * 0.8);
            Paste(hay, dark, at);
            var dim = ImageFind.Best(hay, new Rectangle(Point.Empty, hay.Size), n, 85);
            Assert(dim.Found && dim.At == at && dim.Score >= 99, "alteracao de brilho deixou de reconhecer");
            Paste(hay, wrong, at);
            Assert(!ImageFind.Best(hay, new Rectangle(Point.Empty, hay.Size), n, 85).Found, "coarse aprovou cor errada sem alvo");
            int f = ImageFind.CoarseFactor(hay.Width, hay.Height, n.Width, n.Height);
            for (int dy = 0; dy < f; dy++) for (int dx = 0; dx < f; dx++)
            {
                var moved = CopyOf(hay);
                var point = new Point(at.X + dx, at.Y + dy);
                Paste(moved, n, point);
                foreach (bool near in new[] { false, true })
                {
                    var look = ImageFind.Look(moved, n, new Rectangle(point, n.Size), moved.Size, near, 85, null);
                    Assert(look.Found && look.Match.Location == point && look.Score == 100,
                        "alinhamento coarse " + dx + "," + dy + "/" + f + " near=" + near + " perdeu alvo");
                }
            }
        }

        // An aggregate of three reaction images at real resolutions, not a
        // micro-template benchmark. Logs are compared against 3.3.3 separately.
        private static void TestColorCandidatesCost()
        {
            foreach (var size in new[] { new Size(1280, 720), new Size(1920, 1080) })
            {
                var hay = Backdrop(size.Width, size.Height, 41);
                var needles = new[] { Sticker(140, 44, 11), Sticker(80, 32, 17), Sticker(180, 60, 23) };
                var points = new[] { new Point(120, 80), new Point(480, 220), new Point(900, 500) };
                foreach (string scenario in new[] { "exact", "darker", "absent" })
                {
                  for (int i = 0; i < needles.Length; i++)
                  {
                    var shown = scenario == "absent" ? Backdrop(needles[i].Width, needles[i].Height, 721 + i) : CopyOf(needles[i]);
                    if (scenario == "darker") for (int b = 0; b < shown.Bgr.Length; b++) shown.Bgr[b] = (byte)(shown.Bgr[b] * 0.83);
                    Paste(hay, shown, points[i]);
                  }
                  foreach (bool near in new[] { true, false })
                  {
                    var times = new List<double>();
                    for (int pass = 0; pass < 5; pass++)
                    {
                        var watch = Stopwatch.StartNew();
                        for (int i = 0; i < needles.Length; i++)
                        {
                            var look = ImageFind.Look(hay, needles[i], new Rectangle(points[i], needles[i].Size), size, near, 85, null);
                            Assert(scenario == "absent" ? !look.Found : (look.Found && look.Match.Location == points[i]), "benchmark " + scenario + " errou alvo " + i);
                        }
                        watch.Stop();
                        if (pass > 0) times.Add(watch.Elapsed.TotalMilliseconds);
                    }
                    times.Sort();
                    Console.WriteLine("PERF F3 " + size.Width + "x" + size.Height + " " + scenario + " near=" + near + " three-images median-ms=" + times[2].ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
                    Assert(times[2] < (near ? 350 : 1200), "tres imagens excederam o orcamento visual");
                  }
                }
            }
        }

        private sealed class SearchDelivery : IDisposable
        {
            private readonly List<Action> _pending = new List<Action>();
            private readonly ManualResetEvent _ready = new ManualResetEvent(false);
            public void Post(Action a)
            {
                lock (_pending) { _pending.Add(a); if (_pending.Count == 2) _ready.Set(); }
            }
            public void Await()
            {
                Assert(_ready.WaitOne(10000), "a busca real nao publicou progresso20 e resultado das24 fotos");
            }
            public void Deliver()
            {
                Action[] copy;
                lock (_pending) { copy = _pending.ToArray(); _pending.Clear(); }
                foreach (var a in copy) a();
            }
            public void Dispose() { _ready.Dispose(); }
        }

        private static void TestSearchRevision(string change)
        {
            FreshFlows(); FreshRecordingsDir(); MacroLibrary.Ensure();
            var rare = Sticker(40, 24, 211);
            var common = Sticker(40, 24, 311);
            var rareCut = new Rectangle(20, 20, 40, 24);
            var commonCut = new Rectangle(220, 100, 40, 24);
            var rec = StillRound(24, delegate(int t)
            {
                // A different background on each second forces24physical
                // photos, with genuine progress callbacks from the worker.
                var p = Backdrop(320, 180, 511 + t);
                Paste(p, common, commonCut.Location);
                Paste(p, t == 0 ? rare : common, rareCut.Location);
                return p;
            }, DateTime.Now);
            Equal(24, rec.Photos, "a fronteira deve conter24arquivos fisicos");
            var flow = new Flow { Name = "F4 race", Recording = rec.Id };
            string path = FlowLibrary.Save(flow, "F4 race");
            var settings = new Settings();
            using (var v = Quiet<RecordingViewer>(delegate { return new RecordingViewer(Theme.Resolve(settings), settings, rec, path, null, 0); }))
            using (var old = new SearchDelivery())
            {
                var handle = v.Handle; // a hidden handle, never Show or input
                v.StartCut();
                v.MarksForTests.Set(rareCut, null);
                v.SearchPostForTests = old.Post;
                v.Recount();
                old.Await(); // computed1/24, but UI has not received anything
                if (change == "cut") v.MarksForTests.Set(commonCut, null);
                else if (change == "photo") v.GoTo(1);
                else if (change == "drag")
                {
                    var marks = v.MarksForTests;
                    marks.View = new Rectangle(Point.Empty, new Size(320, 180));
                    marks.Down(new Point(25, 25)); marks.Move(new Point(225, 105));
                    Equal(commonCut, marks.Cut, "o arraste precisa mudar o recorte antes do Up");
                }
                else if (change == "cancel") v.Back();
                else v.Dispose();
                Assert(!v.CanNext, "Próximo liberado imediatamente apos " + change);
                old.Deliver(); // progress and completion, BEFORE the debounce
                Assert(!v.CanNext, "resultado antigo aprovou " + change);
                Equal(0, (int)typeof(RecordingViewer).GetField("_done", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(v),
                    "progresso antigo alterou a revisao seguinte: " + change);
                if (change == "cancel" || change == "dispose") return;
                if (change == "drag") v.MarksForTests.Up(new Point(225, 105));
                using (var current = new SearchDelivery())
                {
                    v.SearchPostForTests = current.Post;
                    v.Recount(); current.Await(); current.Deliver();
                    Assert(!v.Counting && !v.CanNext, "recorte ubiquo deve bloquear");
                    StringContains(v.VerdictText, "quase todas", "24fotos precisam recusar o fundo ubiquo");
                    var result = (RecordingSearch)typeof(RecordingViewer).GetField("_cutSearch", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(v);
                    Equal(change == "photo" ? 23 : 24, result.Seconds(0), "contagem real do recorte novo");
                }
                // Positive control: an unchanged1/24cut must become ready.
                v.GoTo(0); v.MarksForTests.Set(rareCut, null);
                using (var valid = new SearchDelivery())
                {
                    v.SearchPostForTests = valid.Post;
                    v.Recount(); valid.Await(); valid.Deliver();
                    Assert(v.CanNext, "recorte raro valido deixou de poder avancar");
                    var result = (RecordingSearch)typeof(RecordingViewer).GetField("_cutSearch", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(v);
                    Equal(1, result.Seconds(0), "controle positivo deve aparecer em1/24");
                    v.Next(); Equal("Clicks", v.ModeName, "controle positivo nao avancou");
                }
            }
        }
    }
}
