using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace MacroTouch
{
    // Recognition only. These labels do not authorize a camera gesture, a
    // macro click, or playback. The caller still owns focus/window checks,
    // safe-point checks, consent, and final visual confirmation.
    public enum CameraAnchorKind { Unknown, Start, Finish, Ambiguous }

    public sealed class CameraAnchorFrame
    {
        public readonly Pixels Picture;
        // Stopwatch timestamp taken when the capture completed, not when this
        // object was subsequently constructed.
        public readonly long CapturedTicks;
        public readonly IntPtr Window;
        public readonly uint ProcessId;
        public readonly Rectangle ClientBounds;

        public CameraAnchorFrame(Pixels picture, long capturedTicks, IntPtr window,
                                 uint processId, Rectangle clientBounds)
        {
            Picture = picture;
            CapturedTicks = capturedTicks;
            Window = window;
            ProcessId = processId;
            ClientBounds = clientBounds;
        }
    }

    // Fixed-layout, offline-friendly classifier for the one tested Roblox
    // scene. The six rectangles deliberately exclude the player, VFX, HUD,
    // and portal. A different map, layout, or resolution needs new evidence.
    public sealed class CameraAnchorMatcher
    {
        private const int Width = 1366, Height = 705;
        private const int MinRegions = 5;
        private const int AnchorScore = 90;
        private const int StabilityScore = 95;
        private const double MinimumFrameGapMs = 150;
        private const double MaximumFrameGapMs = 1500;
        private const double MaximumLatestAgeMs = 2000;
        private static readonly Rectangle[] Areas = {
            new Rectangle(45, 135, 115, 68),
            new Rectangle(195, 255, 105, 80),
            new Rectangle(120, 390, 115, 90),
            new Rectangle(995, 130, 105, 76),
            new Rectangle(1170, 105, 108, 75),
            new Rectangle(965, 465, 100, 75)
        };

        private readonly Pixels _start, _finish;

        private CameraAnchorMatcher(Pixels start, Pixels finish)
        {
            _start = start;
            _finish = finish;
        }

        public static bool TryCreate(string startJpegBase64, string finishJpegBase64,
                                     out CameraAnchorMatcher matcher, out string why)
        {
            matcher = null;
            Pixels start, finish;
            if (!TryDecodeJpeg(startJpegBase64, out start) ||
                !TryDecodeJpeg(finishJpegBase64, out finish))
            { why = "As duas referencias precisam ser JPEGs validos de 1366x705."; return false; }
            foreach (Rectangle area in Areas)
                if (!ImageFind.HasDetail(start.Crop(area)) || !ImageFind.HasDetail(finish.Crop(area)))
                { why = "Uma regiao do mundo esta sem detalhes para reconhecer."; return false; }
            // Do not create a profile whose two labels can both match one view.
            if (CountAtLeast(start, finish, AnchorScore) >= MinRegions ||
                CountAtLeast(finish, start, AnchorScore) >= MinRegions)
            { why = "As vistas inicial e final nao sao distinguiveis."; return false; }
            matcher = new CameraAnchorMatcher(start, finish);
            why = null;
            return true;
        }

        public CameraAnchorKind Classify(CameraAnchorFrame first, CameraAnchorFrame second,
                                         long nowTicks, out string why)
        {
            if (!FramesValid(first, second, nowTicks, out why)) return CameraAnchorKind.Unknown;
            // A scene moving between captures is unknown, even if a single
            // frame happens to resemble a reference.
            if (CountAtLeast(first.Picture, second.Picture, StabilityScore) < MinRegions ||
                CountAtLeast(second.Picture, first.Picture, StabilityScore) < MinRegions)
            { why = "A imagem mudou entre as duas capturas."; return CameraAnchorKind.Unknown; }
            bool start = CountAtLeast(_start, first.Picture, AnchorScore) >= MinRegions &&
                         CountAtLeast(_start, second.Picture, AnchorScore) >= MinRegions;
            bool finish = CountAtLeast(_finish, first.Picture, AnchorScore) >= MinRegions &&
                          CountAtLeast(_finish, second.Picture, AnchorScore) >= MinRegions;
            if (start && finish)
            { why = "As duas vistas parecem presentes; estado ambiguo."; return CameraAnchorKind.Ambiguous; }
            if (start) { why = null; return CameraAnchorKind.Start; }
            if (finish) { why = null; return CameraAnchorKind.Finish; }
            why = "Nem a vista inicial nem a final foram confirmadas.";
            return CameraAnchorKind.Unknown;
        }

        private static bool FramesValid(CameraAnchorFrame first, CameraAnchorFrame second,
                                        long nowTicks, out string why)
        {
            why = "Capturas ausentes, antigas ou de janelas diferentes.";
            if (first == null || second == null || first.Picture == null || second.Picture == null ||
                ReferenceEquals(first.Picture, second.Picture) ||
                ReferenceEquals(first.Picture.Bgr, second.Picture.Bgr) ||
                first.Picture.Width != Width || first.Picture.Height != Height ||
                second.Picture.Width != Width || second.Picture.Height != Height ||
                first.Window == IntPtr.Zero || first.Window != second.Window ||
                first.ProcessId == 0 || first.ProcessId != second.ProcessId ||
                first.ClientBounds.Width != Width || first.ClientBounds.Height != Height ||
                first.ClientBounds != second.ClientBounds || first.CapturedTicks <= 0 ||
                second.CapturedTicks <= first.CapturedTicks || nowTicks < second.CapturedTicks)
                return false;
            double gapMs = 1000.0 * (second.CapturedTicks - first.CapturedTicks) / Stopwatch.Frequency;
            double ageMs = 1000.0 * (nowTicks - second.CapturedTicks) / Stopwatch.Frequency;
            return gapMs >= MinimumFrameGapMs && gapMs <= MaximumFrameGapMs &&
                   ageMs <= MaximumLatestAgeMs;
        }

        private static int CountAtLeast(Pixels reference, Pixels query, int minimumScore)
        {
            int count = 0;
            foreach (Rectangle area in Areas)
                if (ImageFind.ScoreAt(query, area.Location, reference.Crop(area)) >= minimumScore)
                    count++;
            return count;
        }

        private static bool TryDecodeJpeg(string encoded, out Pixels picture)
        {
            picture = null;
            if (string.IsNullOrEmpty(encoded) || encoded.Length > CameraProfile.MaxJpegBase64)
                return false;
            try
            {
                byte[] bytes = Convert.FromBase64String(encoded);
                if (bytes.Length < 128 || bytes.Length > CameraProfile.MaxJpegBase64 * 3 / 4 ||
                    bytes[0] != 0xff || bytes[1] != 0xd8 ||
                    bytes[bytes.Length - 2] != 0xff || bytes[bytes.Length - 1] != 0xd9 ||
                    !JpegHasExpectedDimensions(bytes)) return false;
                using (var stream = new MemoryStream(bytes, false))
                using (var image = Image.FromStream(stream, true, true))
                {
                    if (image.Width != Width || image.Height != Height ||
                        image.RawFormat.Guid != ImageFormat.Jpeg.Guid) return false;
                    using (var bitmap = new Bitmap(Width, Height, PixelFormat.Format24bppRgb))
                    {
                        using (Graphics g = Graphics.FromImage(bitmap)) g.DrawImageUnscaled(image, 0, 0);
                        picture = Pixels.FromBitmap(bitmap);
                        return true;
                    }
                }
            }
            catch (FormatException) { return false; }
            catch (ArgumentException) { return false; }
            catch (NotSupportedException) { return false; }
            catch (OutOfMemoryException) { return false; }
            catch (IOException) { return false; }
            catch (ExternalException) { return false; }
        }

        // Inspect the JPEG SOF before GDI+ decodes an imported file. This
        // keeps a tiny compressed image from declaring huge dimensions.
        private static bool JpegHasExpectedDimensions(byte[] bytes)
        {
            int at = 2;
            while (at + 4 < bytes.Length)
            {
                if (bytes[at++] != 0xff) return false;
                while (at < bytes.Length && bytes[at] == 0xff) at++;
                if (at >= bytes.Length) return false;
                int marker = bytes[at++];
                if (marker == 0xda || marker == 0xd9) return false;
                if (marker == 0x01 || (marker >= 0xd0 && marker <= 0xd7)) continue;
                if (at + 2 > bytes.Length) return false;
                int length = (bytes[at] << 8) | bytes[at + 1];
                if (length < 2 || at + length > bytes.Length) return false;
                bool sof = (marker >= 0xc0 && marker <= 0xc3) ||
                           (marker >= 0xc5 && marker <= 0xc7) ||
                           (marker >= 0xc9 && marker <= 0xcb) ||
                           (marker >= 0xcd && marker <= 0xcf);
                if (sof)
                    return length >= 7 &&
                           ((bytes[at + 3] << 8) | bytes[at + 4]) == Height &&
                           ((bytes[at + 5] << 8) | bytes[at + 6]) == Width;
                at += length;
            }
            return false;
        }
    }
}
