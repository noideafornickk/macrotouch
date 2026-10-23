using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace MacroTouch
{
    // A portable, advisory picture. Unlike CameraProfile, this never grants
    // input permission and never changes the meaning of the recorded steps.
    // Invalid references are kept for diagnosis/replacement, not rendered.
    public sealed class VisualReference
    {
        public const int CurrentVersion = 1;
        public const int MaxImageBytes = 2 * 1024 * 1024;
        public const int MaxImageBase64 = ((MaxImageBytes + 2) / 3) * 4;
        public const int MaxSide = 4096;
        public const int MaxPixels = 8000000;
        public const int MaxPoints = 32;
        public const int MaxNameLength = 80;

        public int Version { get; set; }
        public string Label { get; set; }
        public string ImageJpeg { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        // Executable base name only. No machine path, PID or window handle.
        public string AppProcess { get; set; }
        public List<VisualReferencePoint> Points { get; set; }

        // Sanitizing/cloning a flow may inspect its reference repeatedly.
        // Cache only validation of immutable encoded bytes, never a Bitmap.
        // Point/name edits are validated on every call, outside this cache.
        private string _checkedJpeg;
        private int _checkedWidth, _checkedHeight;
        private string _imageProblem;
        private bool _imageChecked;

        public VisualReference()
        {
            Version = CurrentVersion;
            Label = "";
            ImageJpeg = "";
            AppProcess = "";
            Points = new List<VisualReferencePoint>();
        }

        public VisualReference Clone()
        {
            var copy = (VisualReference)MemberwiseClone();
            if (Points != null)
            {
                copy.Points = new List<VisualReferencePoint>(Points.Count);
                foreach (var point in Points) copy.Points.Add(point == null ? null : point.Clone());
            }
            return copy;
        }

        // Null means the reference is safe to present, not that the current
        // camera matches it. This method deliberately does not repair data.
        public string InvalidReason()
        {
            if (Version != CurrentVersion) return "versão da referência visual desconhecida";
            if (!ValidText(Label, MaxNameLength, false)) return "nome da referência visual inválido";
            if (!ValidProcess(AppProcess)) return "aplicativo da referência visual inválido";
            if (!ValidDimensions(Width, Height)) return "dimensões da referência visual fora do limite";
            if (Points == null || Points.Count > MaxPoints) return "lista de pontos da referência visual inválida";
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var point in Points)
            {
                if (point == null || !ValidId(point.Id) || !ids.Add(point.Id))
                    return "identificador de ponto da referência visual inválido ou repetido";
                if (!ValidText(point.Name, MaxNameLength, true)) return "nome de ponto da referência visual inválido";
                if (point.X < 0 || point.Y < 0 || point.X >= Width || point.Y >= Height)
                    return "ponto fora da imagem de referência";
            }
            if (!_imageChecked || !object.ReferenceEquals(_checkedJpeg, ImageJpeg) ||
                _checkedWidth != Width || _checkedHeight != Height)
            {
                _imageProblem = CheckImage();
                _checkedJpeg = ImageJpeg;
                _checkedWidth = Width;
                _checkedHeight = Height;
                _imageChecked = true;
            }
            return _imageProblem;
        }

        // Returns an independently owned bitmap: neither a disposed stream
        // nor another document's lifetime can invalidate it. Caller disposes.
        public Bitmap Decode()
        {
            string why = InvalidReason();
            if (why != null) throw new InvalidDataException("Referência visual indisponível: " + why + ".");
            byte[] bytes;
            why = ReadImageBytes(out bytes);
            if (why != null) throw new InvalidDataException("Referência visual indisponível: " + why + ".");
            try
            {
                using (var stream = new MemoryStream(bytes, false))
                using (var image = Image.FromStream(stream, true, true))
                {
                    if (!MatchesImage(image)) throw new InvalidDataException("A foto não corresponde ao tamanho e formato da referência.");
                    return new Bitmap(image);
                }
            }
            catch (ArgumentException ex) { throw new InvalidDataException("A foto da referência visual está inválida.", ex); }
            catch (OutOfMemoryException ex) { throw new InvalidDataException("Não foi possível abrir a foto da referência visual.", ex); }
            catch (ExternalException ex) { throw new InvalidDataException("Não foi possível abrir a foto da referência visual.", ex); }
        }

        // No resize here: pixels of the source and named markers stay in one
        // explicit coordinate space. Oversized captures require a new choice.
        public static VisualReference FromBitmap(Bitmap bitmap, string process, string label)
        {
            if (bitmap == null) throw new ArgumentNullException("bitmap");
            if (!ValidDimensions(bitmap.Width, bitmap.Height))
                throw new InvalidDataException("A imagem da referência excede 4096 px por lado ou 8 milhões de pixels.");
            var reference = new VisualReference {
                Width = bitmap.Width, Height = bitmap.Height,
                AppProcess = (process ?? "").Trim().ToLowerInvariant(), Label = (label ?? "").Trim()
            };
            if (!ValidProcess(reference.AppProcess)) throw new InvalidDataException("Escolha o aplicativo da referência visual, sem caminho de arquivo.");
            if (!ValidText(reference.Label, MaxNameLength, false)) throw new InvalidDataException("O nome da referência visual deve ter até 80 caracteres válidos.");
            using (var stream = new MemoryStream())
            {
                bitmap.Save(stream, ImageFormat.Jpeg);
                if (stream.Length > MaxImageBytes) throw new InvalidDataException("A foto da referência ultrapassa 2 MiB. Use uma janela menor.");
                reference.ImageJpeg = Convert.ToBase64String(stream.ToArray());
            }
            string why = reference.InvalidReason();
            if (why != null) throw new InvalidDataException("Referência visual inválida: " + why + ".");
            return reference;
        }

        private string CheckImage()
        {
            byte[] bytes;
            string why = ReadImageBytes(out bytes);
            if (why != null) return why;
            try
            {
                using (var stream = new MemoryStream(bytes, false))
                using (var image = Image.FromStream(stream, true, true))
                    if (!MatchesImage(image)) return "a foto não corresponde ao tamanho e formato da referência";
            }
            catch (ArgumentException) { return "foto da referência visual inválida"; }
            catch (OutOfMemoryException) { return "não foi possível validar a foto da referência visual"; }
            catch (IOException) { return "foto da referência visual inválida"; }
            catch (ExternalException) { return "foto da referência visual inválida"; }
            return null;
        }

        private string ReadImageBytes(out byte[] bytes)
        {
            bytes = null;
            if (string.IsNullOrEmpty(ImageJpeg) || ImageJpeg.Length > MaxImageBase64)
                return "foto da referência visual ausente ou maior que 2 MiB";
            try { bytes = Convert.FromBase64String(ImageJpeg); }
            catch (FormatException) { return "foto da referência visual não é base64 válido"; }
            if (bytes.Length < 128 || bytes.Length > MaxImageBytes || bytes[0] != 0xff || bytes[1] != 0xd8 ||
                bytes[bytes.Length - 2] != 0xff || bytes[bytes.Length - 1] != 0xd9)
                return "a referência visual não é um JPEG completo de até 2 MiB";
            int encodedWidth, encodedHeight;
            // Before GDI+: never decode a small compressed image declaring
            // enormous dimensions, even if its JSON metadata looks harmless.
            if (!CameraProfile.TryJpegDimensions(bytes, out encodedWidth, out encodedHeight) ||
                !ValidDimensions(encodedWidth, encodedHeight) || encodedWidth != Width || encodedHeight != Height)
                return "as dimensões do JPEG não correspondem à referência visual";
            return null;
        }

        private bool MatchesImage(Image image)
        { return image.Width == Width && image.Height == Height && image.RawFormat.Guid == ImageFormat.Jpeg.Guid; }

        private static bool ValidDimensions(int width, int height)
        { return width > 0 && height > 0 && width <= MaxSide && height <= MaxSide && (long)width * height <= MaxPixels; }

        private static bool ValidText(string value, int maximum, bool required)
        {
            if (value == null) return !required;
            if (value.Length > maximum || (required && string.IsNullOrWhiteSpace(value))) return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (char.IsControl(c) || CharUnicodeInfo.GetUnicodeCategory(value, i) == UnicodeCategory.Format) return false;
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 >= value.Length || !char.IsLowSurrogate(value[i + 1])) return false;
                    i++;
                }
                else if (char.IsLowSurrogate(c)) return false;
            }
            return true;
        }

        private static bool ValidProcess(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || !ValidText(value, 128, true) || value != value.Trim() ||
                value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || value.IndexOfAny(new[] { '\\', '/', ':' }) >= 0)
                return false;
            return value.Length > 4 && value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
        }

        private static bool ValidId(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 64) return false;
            foreach (char c in value)
                if (!(c >= 'a' && c <= 'z') && !(c >= 'A' && c <= 'Z') && !(c >= '0' && c <= '9') && c != '-' && c != '_')
                    return false;
            return true;
        }
    }

    public sealed class VisualReferencePoint
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int X { get; set; }
        public int Y { get; set; }

        public VisualReferencePoint()
        { Id = Guid.NewGuid().ToString("N"); Name = "Ponto"; }

        public VisualReferencePoint Clone() { return (VisualReferencePoint)MemberwiseClone(); }
    }
}
