using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace MacroTouch.Tests
{
    // Offline fixtures only: never captures a live screen or sends input.
    public static class CameraAnchorMatcherTests
    {
        private static int _checks;
        private static readonly Rectangle WorldOne = new Rectangle(45, 135, 115, 68);
        private static readonly Rectangle WorldTwo = new Rectangle(195, 255, 105, 80);

        public static int Main()
        {
            try { RunChecks(); Console.WriteLine("PASS: camera anchor " + _checks + " checks"); return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        public static void RunChecks()
        {
            string root = CameraFixtureOptions.RequireRoot();
            string evidence = Path.Combine(root, "tests", "evidence", "camera-probe");
            string route = Path.Combine(evidence, "20260930-175259-route-d6f169");
            string other = Path.Combine(evidence, "20260930-172859-route-d0fd8f");
            string startPath = Path.Combine(route, "route-0000.jpg");
            string finishPath = Path.Combine(route, "route-0081.jpg");
            string startJpeg = Convert.ToBase64String(File.ReadAllBytes(startPath));
            string finishJpeg = Convert.ToBase64String(File.ReadAllBytes(finishPath));
            CameraAnchorMatcher matcher;
            string why;
            Check(CameraAnchorMatcher.TryCreate(startJpeg, finishJpeg, out matcher, out why) &&
                  matcher != null && why == null, "separate anchors were refused: " + why);

            Pixels start = Load(startPath);
            Pixels startNext = Load(Path.Combine(route, "route-0003.jpg"));
            Pixels finish = Load(finishPath);
            Pixels finishPrevious = Load(Path.Combine(route, "route-0080.jpg"));
            Check(Classify(matcher, start, startNext) == CameraAnchorKind.Start,
                  "stable start was not recognized");
            Check(Classify(matcher, finishPrevious, finish) == CameraAnchorKind.Finish,
                  "stable finish was not recognized");

            string[] earlierStarts = {
                Path.Combine(evidence, "20260929-202624-entry-c9101c", "frame-3.png"),
                Path.Combine(evidence, "20260930-083922-entry-43ad00", "frame-3.png"),
                Path.Combine(evidence, "20260930-100733-entry-48cead", "frame-3.png")
            };
            foreach (string path in earlierStarts)
            {
                Pixels image = Load(path);
                Check(Classify(matcher, image, image) == CameraAnchorKind.Start,
                      "independent spawn was not recognized: " + path);
            }
            foreach (string path in new[] {
                Path.Combine(route, "route-0005.jpg"), // already 2.3 px changed
                Path.Combine(route, "route-0007.jpg"),
                Path.Combine(route, "route-0010.jpg"),
                Path.Combine(route, "route-0030.jpg"),
                Path.Combine(other, "route-0000.jpg"),
                Path.Combine(other, "route-0039.jpg"),
                Path.Combine(evidence, "20260930-160450-entry-633593", "frame-3.png"),
                Path.Combine(evidence, "20260930-193926-target-9905d6", "frame-3.png")
            })
            {
                Pixels image = Load(path);
                Check(Classify(matcher, image, image) == CameraAnchorKind.Unknown,
                      "wrong camera pose passed: " + path);
            }
            Check(Classify(matcher, start, finish) == CameraAnchorKind.Unknown,
                  "moving between endpoints looked stable");

            // One covered region is tolerated; two independent covered world
            // regions are not. Neither case creates a permission to move/click.
            Pixels oneCovered = Cover(start, WorldOne);
            Pixels twoCovered = Cover(oneCovered, WorldTwo);
            Check(Classify(matcher, oneCovered, oneCovered) == CameraAnchorKind.Start,
                  "one covered region removed five independent matches");
            Check(Classify(matcher, twoCovered, twoCovered) == CameraAnchorKind.Unknown,
                  "two covered regions were accepted");
            Check(Classify(matcher, start, oneCovered) == CameraAnchorKind.Start,
                  "one changing region removed stability of the other five");
            Check(Classify(matcher, start, twoCovered) == CameraAnchorKind.Unknown,
                  "two changing regions were accepted as stable");

            long now = Stopwatch.GetTimestamp();
            long ms = Stopwatch.Frequency / 1000;
            var goodA = Frame(start, now - 500 * ms);
            var goodB = Frame(startNext, now - 200 * ms);
            Check(matcher.Classify(goodA, goodB, now, out why) == CameraAnchorKind.Start,
                  "fresh pair failed");
            Check(matcher.Classify(Frame(start, now - 500 * ms), Frame(start, now - 200 * ms),
                                   now, out why) == CameraAnchorKind.Unknown,
                  "the same captured Pixels object counted as two fresh photos");
            Check(matcher.Classify(Frame(start, now - 5100 * ms), Frame(startNext, now - 4800 * ms),
                                   now, out why) == CameraAnchorKind.Unknown,
                  "stale pair passed");
            Check(matcher.Classify(Frame(start, now - 250 * ms), Frame(startNext, now - 200 * ms),
                                   now, out why) == CameraAnchorKind.Unknown,
                  "captures without enough separation passed");
            Check(matcher.Classify(Frame(start, now - 2200 * ms), Frame(startNext, now - 200 * ms),
                                   now, out why) == CameraAnchorKind.Unknown,
                  "captures too far apart passed");
            Check(matcher.Classify(goodA, Frame(startNext, now - 200 * ms, 88),
                                   now, out why) == CameraAnchorKind.Unknown,
                  "another process passed");
            Check(matcher.Classify(goodA, new CameraAnchorFrame(startNext, now - 200 * ms,
                                   new IntPtr(6), 77, new Rectangle(1, 0, 1366, 705)),
                                   now, out why) == CameraAnchorKind.Unknown,
                  "moved client area passed");
            Check(matcher.Classify(goodA, new CameraAnchorFrame(startNext, now - 200 * ms,
                                   new IntPtr(7), 77, new Rectangle(0, 0, 1366, 705)),
                                   now, out why) == CameraAnchorKind.Unknown,
                  "another window passed");

            Check(!CameraAnchorMatcher.TryCreate(startJpeg, startJpeg, out matcher, out why),
                  "identical anchors accepted");
            Check(!CameraAnchorMatcher.TryCreate("not-base64", finishJpeg, out matcher, out why),
                  "invalid base64 accepted");
            Check(!CameraAnchorMatcher.TryCreate(new string('A', CameraProfile.MaxJpegBase64 + 1),
                                                 finishJpeg, out matcher, out why),
                  "oversize input accepted");
            string tinyJpeg;
            using (var bitmap = new Bitmap(1, 1))
            using (var stream = new MemoryStream())
            { bitmap.Save(stream, ImageFormat.Jpeg); tinyJpeg = Convert.ToBase64String(stream.ToArray()); }
            Check(!CameraAnchorMatcher.TryCreate(tinyJpeg, finishJpeg, out matcher, out why),
                  "tiny JPEG dimension accepted");
            byte[] truncated = File.ReadAllBytes(startPath);
            Array.Resize(ref truncated, truncated.Length - 40);
            Check(!CameraAnchorMatcher.TryCreate(Convert.ToBase64String(truncated), finishJpeg,
                                                 out matcher, out why),
                  "truncated JPEG accepted");
        }

        private static void Check(bool yes, string why)
        {
            _checks++;
            if (!yes) throw new Exception(why);
        }

        private static CameraAnchorKind Classify(CameraAnchorMatcher matcher, Pixels first, Pixels second)
        {
            // Offline fixtures may reuse one file, but a production call must
            // receive two independent captures, not one object with two stamps.
            if (ReferenceEquals(first, second))
            {
                Pixels copy = new Pixels(second.Width, second.Height);
                Buffer.BlockCopy(second.Bgr, 0, copy.Bgr, 0, second.Bgr.Length);
                second = copy;
            }
            long now = Stopwatch.GetTimestamp();
            long ms = Stopwatch.Frequency / 1000;
            string why;
            return matcher.Classify(Frame(first, now - 500 * ms), Frame(second, now - 200 * ms),
                                    now, out why);
        }

        private static CameraAnchorFrame Frame(Pixels picture, long ticks, uint pid = 77)
        {
            return new CameraAnchorFrame(picture, ticks, new IntPtr(6), pid,
                                         new Rectangle(0, 0, 1366, 705));
        }

        private static Pixels Cover(Pixels picture, Rectangle area)
        {
            using (Bitmap bitmap = picture.ToBitmap())
            {
                using (Graphics g = Graphics.FromImage(bitmap)) g.FillRectangle(Brushes.Black, area);
                return Pixels.FromBitmap(bitmap);
            }
        }

        private static Pixels Load(string path)
        {
            using (var input = new Bitmap(path))
            using (var bitmap = new Bitmap(input.Width, input.Height, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(bitmap)) g.DrawImageUnscaled(input, 0, 0);
                return Pixels.FromBitmap(bitmap);
            }
        }

    }
}
