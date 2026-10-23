using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace MacroTouch
{
    // Experimental, opt-in camera reference for a bound PC macro. This is a
    // *local* calibration, not permission to click: playback must still check
    // its focus, vision evidence and the person's confirmation.
    public sealed class CameraProfile
    {
        public const int CurrentVersion = 1;
        public const string FixedVisionVersion = "fixed1366x705-v1";
        public const int PpmScale = 1000000;
        public const int JacobianLength = 28; // 7 regions x (Jxx,Jxy,Jyx,Jyy)
        public const int MaxJpegBase64 = 6 * 1024 * 1024;
        // Audited empty floor in this one Roblox spawn at the taught angle.
        // This is intentionally not a general "click any ground" promise.
        public static readonly Rectangle SafeFloorClient = new Rectangle(960, 460, 36, 41);

        public int Version { get; set; }
        // The first beta's seven fixed world regions, in this exact order:
        // LU2, LL1, RU1, RU2, RL1, LL2, RL2. Future layouts need a new id.
        public string VisionProfileVersion { get; set; }
        public string ReferenceJpeg { get; set; }
        public int RefWidth { get; set; }
        public int RefHeight { get; set; }
        // User-taught safe floor point, in millionths of the client area.
        public int SafeDragXppm { get; set; }
        public int SafeDragYppm { get; set; }
        // Visual pixel displacement per signed mouse pulse, region-major.
        // The final two regions are independent holdouts, not fit controls.
        public double[] Jacobian { get; set; }

        public CameraProfile()
        {
            Version = CurrentVersion;
            VisionProfileVersion = FixedVisionVersion;
            ReferenceJpeg = "";
        }

        public CameraProfile Clone()
        {
            var copy = (CameraProfile)MemberwiseClone();
            if (Jacobian != null) copy.Jacobian = (double[])Jacobian.Clone();
            return copy;
        }

        // Null on success. This must be checked as a unit with the actions:
        // stripping an invalid picture and replaying its clicks is unsafe.
        public string InvalidReason(Macro macro)
        {
            if (macro == null || macro.Target != "desktop" || macro.Kind != "steps" ||
                string.IsNullOrWhiteSpace(macro.AppProcess) || macro.CoordinateMode != "client")
                return "a camera exige um macro do PC vinculado a uma janela e a area interna";
            if (Version != CurrentVersion || VisionProfileVersion != FixedVisionVersion)
                return "versao do perfil de camera desconhecida";
            if (RefWidth != 1366 || RefHeight != 705 ||
                macro.WindowWidth != RefWidth || macro.WindowHeight != RefHeight)
                return "o tamanho da imagem nao coincide com a janela calibrada";
            if (SafeDragXppm < 50000 || SafeDragXppm > 950000 ||
                SafeDragYppm < 50000 || SafeDragYppm > 950000)
                return "o ponto ensinado para girar a camera esta fora da area segura";
            int dragX = (int)Math.Round((double)RefWidth * SafeDragXppm / PpmScale);
            int dragY = (int)Math.Round((double)RefHeight * SafeDragYppm / PpmScale);
            if (dragX < 64 || dragY < 64 || dragX >= RefWidth - 64 || dragY >= RefHeight - 64)
                return "o ponto ensinado esta perto demais de uma borda";
            if (!SafeFloorClient.Contains(dragX, dragY))
                return "o ponto ensinado nao esta no piso conferido para este beta";
            if (Jacobian == null || Jacobian.Length != JacobianLength)
                return "faltam as sete calibracoes independentes";
            for (int region = 0; region < 7; region++)
            {
                int i = region * 4;
                double xx = Jacobian[i], xy = Jacobian[i + 1];
                double yx = Jacobian[i + 2], yy = Jacobian[i + 3];
                if (!Finite(xx) || !Finite(xy) || !Finite(yx) || !Finite(yy) ||
                    Math.Abs(xx) > 100 || Math.Abs(xy) > 100 ||
                    Math.Abs(yx) > 100 || Math.Abs(yy) > 100)
                    return "calibracao de camera invalida";
                double det = xx * yy - xy * yx;
                double norm2 = xx * xx + xy * xy + yx * yx + yy * yy;
                if (Math.Abs(det) < .01 || norm2 / Math.Abs(det) > 200)
                    return "calibracao de camera singular ou instavel";
            }
            if (string.IsNullOrEmpty(ReferenceJpeg) || ReferenceJpeg.Length > MaxJpegBase64)
                return "foto de referencia ausente ou grande demais";
            try
            {
                byte[] bytes = Convert.FromBase64String(ReferenceJpeg);
                if (bytes.Length < 128 || bytes.Length > MaxJpegBase64 * 3 / 4 ||
                    bytes[0] != 0xff || bytes[1] != 0xd8 ||
                    bytes[bytes.Length - 2] != 0xff || bytes[bytes.Length - 1] != 0xd9)
                    return "a referencia nao e um JPEG completo";
                int encodedWidth, encodedHeight;
                if (!TryJpegDimensions(bytes, out encodedWidth, out encodedHeight) ||
                    encodedWidth != RefWidth || encodedHeight != RefHeight)
                    return "o JPEG declara um tamanho diferente da area calibrada";
                using (var stream = new MemoryStream(bytes, false))
                using (var image = Image.FromStream(stream, true, true))
                    if (image.Width != RefWidth || image.Height != RefHeight ||
                        image.RawFormat.Guid != ImageFormat.Jpeg.Guid)
                        return "a foto nao corresponde ao tamanho e formato do perfil";
            }
            catch (FormatException) { return "foto de referencia invalida"; }
            catch (ArgumentException) { return "foto de referencia invalida"; }
            catch (OutOfMemoryException) { return "foto de referencia invalida"; }
            catch (IOException) { return "foto de referencia invalida"; }
            return null;
        }

        private static bool Finite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        // Read the JPEG header before asking GDI+ to decode an imported file:
        // an attacker must not supply a tiny, highly compressed huge bitmap.
        internal static bool TryJpegDimensions(byte[] bytes, out int width, out int height)
        {
            width = height = 0;
            if (bytes == null || bytes.Length < 4 || bytes[0] != 0xff || bytes[1] != 0xd8) return false;
            int at = 2;
            bool frameSeen = false;
            while (at + 4 < bytes.Length)
            {
                if (bytes[at++] != 0xff) return false;
                while (at < bytes.Length && bytes[at] == 0xff) at++;
                if (at >= bytes.Length) return false;
                int marker = bytes[at++];
                if (marker == 0xd8 || marker == 0xd9 || marker == 0x00) return false;
                if (marker == 0x01 || (marker >= 0xd0 && marker <= 0xd7)) continue;
                if (at + 2 > bytes.Length) return false;
                int length = (bytes[at] << 8) | bytes[at + 1];
                if (length < 2 || at + length > bytes.Length) return false;
                // Finish only at the first scan, not the first frame header.
                // A second SOF could otherwise hide different dimensions
                // from the pre-decode size boundary.
                if (marker == 0xda) return frameSeen && length >= 6;
                bool sof = (marker >= 0xc0 && marker <= 0xc3) ||
                           (marker >= 0xc5 && marker <= 0xc7) ||
                           (marker >= 0xc9 && marker <= 0xcb) ||
                           (marker >= 0xcd && marker <= 0xcf);
                if (sof)
                {
                    if (frameSeen || length < 8 || bytes[at + 2] != 8) return false;
                    int components = bytes[at + 7];
                    if (components < 1 || components > 4 || length != 8 + 3 * components) return false;
                    height = (bytes[at + 3] << 8) | bytes[at + 4];
                    width = (bytes[at + 5] << 8) | bytes[at + 6];
                    if (width <= 0 || height <= 0) return false;
                    frameSeen = true;
                }
                at += length;
            }
            return false;
        }
    }
}
