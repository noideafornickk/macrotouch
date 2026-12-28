using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;

namespace MacroTouch
{
    // Uses the round writer, deduplication, limits and cleanup. This wrapper
    // owns no hooks, capture APIs or input authority: its caller supplies only
    // validated pictures from the same recorded game/client rectangle.
    internal sealed class MacroFrameRecording : IDisposable
    {
        internal const string Purpose = "macro-reference";
        internal const string PendingFile = "macro.pending";
        private static readonly HashSet<string> Active = new HashSet<string>();
        private readonly RoundRecorder _writer;
        private readonly Size _size;
        private bool _closed;
        private string _finishedId;

        private MacroFrameRecording(RoundRecorder writer, Size size) { _writer = writer; _size = size; }
        internal string Id { get { return _writer.Id; } }
        internal bool Accepting { get { return !_closed && _writer.Accepting; } }
        internal bool CanSampleExtra { get { return !_closed && _writer.CanSampleExtra; } }
        internal MacroFrameTiming Timing { get; set; }
        internal void CheckClock(long at) { _writer.CheckClock(at); }
        internal void BreakContinuity() { _writer.BreakContinuity(); }
        internal RoundRecorder.Status Status { get { return _writer.Now(); } }
        internal string FinishError { get { return _writer.FinishError ?? Status.Limit; } }

        internal static MacroFrameRecording Start(string macroName, string process, Size clientSize, DateTime now, out string why)
        {
            why = null;
            if (!ValidProcess(process) || !ValidSize(clientSize))
            { why = "A janela gravada não tem aplicativo ou tamanho válido para guardar imagens."; return null; }
            var writer = RoundRecorder.StartMacroReference(macroName, process.ToLowerInvariant(), clientSize, now, out why);
            if (writer == null) return null;
            lock (Active) Active.Add(writer.Id);
            try
            {
                // If Windows exits during the write/discard, the next
                // start can retry cleanup even with retention set to Never.
                using (File.Open(Path.Combine(writer.Folder, PendingFile), FileMode.CreateNew)) { }
                return new MacroFrameRecording(writer, clientSize);
            }
            catch (Exception ex)
            {
                writer.Abandon();
                lock (Active) Active.Remove(writer.Id);
                why = ex.Message;
                return null;
            }
        }

        internal bool Feed(Pixels picture, long activeElapsedMs)
        {
            if (!Accepting || picture == null || activeElapsedMs < 0 ||
                picture.Width != _size.Width || picture.Height != _size.Height) return false;
            // The reusable writer keeps Pixels until the background save. A
            // caller may reuse its capture buffer, so detach before queuing it.
            var copy = new Pixels(picture.Width, picture.Height);
            Buffer.BlockCopy(picture.Bgr, 0, copy.Bgr, 0, picture.Bgr.Length);
            return Offer(copy, activeElapsedMs, false);
        }

        // True transfers ownership permanently, including when the writer
        // keeps the pixels for deduplication. False leaves the buffer reusable.
        internal bool Offer(Pixels picture, long at, bool extra)
        {
            if (!Accepting || picture == null || picture.Size != _size) return false;
            return extra ? _writer.FeedMacroExtra(picture, at) : _writer.Feed(picture, at);
        }

        internal string Finish(string reason, DateTime now)
        {
            if (_closed) return _finishedId;
            _closed = true;
            try
            {
                var rec = _writer.Finish(reason, now, Timing);
                if (rec != null && rec.Finished && rec.Shots.Count > 0 && !_writer.WriteFailed) _finishedId = rec.Id;
            }
            finally
            {
                if (_finishedId == null) Discard();
            }
            return _finishedId;
        }

        internal void Abandon()
        {
            if (_closed) return;
            Discard();
        }

        internal void Discard()
        {
            _closed = true;
            _finishedId = null;
            try { _writer.Abandon(); }
            finally { lock (Active) Active.Remove(Id); }
        }

        internal void Linked()
        {
            try
            {
                if (!MacroLibrary.IsRedirecting(RoundRecordings.Dir) && !MacroLibrary.IsRedirecting(_writer.Folder))
                    File.Delete(Path.Combine(_writer.Folder, PendingFile));
            }
            catch { }   // The saved macro protects its gallery on reopening.
            lock (Active) Active.Remove(Id);
        }

        public void Dispose()
        {
            if (_finishedId == null) Abandon();
            else lock (Active) Active.Remove(Id);
        }

        internal static bool PendingWithoutOwner(RoundRecording rec)
        {
            if (rec.Purpose != Purpose || !File.Exists(Path.Combine(rec.Folder, PendingFile))) return false;
            lock (Active) if (Active.Contains(rec.Id)) return false;
            rec = RoundRecordings.Open(rec.Id);
            if (rec == null || rec.Purpose != Purpose || !File.Exists(Path.Combine(rec.Folder, PendingFile))) return false;
            if (!rec.Finished) return true;
            // A crash between saving the macro and clearing its marker is
            // safe. Include restorable copies and keep on any uncertainty.
            try
            {
                foreach (var folder in new[] { MacroLibrary.Dir, MacroLibrary.TrashDir })
                    foreach (var extension in new[] { MacroLibrary.Extension, ".recovery.bak" })
                        foreach (var file in MacroLibrary.LibraryFiles(folder, extension))
                        {
                            var macro = MacroLibrary.IsRedirecting(file) ? null : Macro.Load(file);
                            if (macro == null || macro.FrameRecordingId == rec.Id) return false;
                        }
                return true;
            }
            catch { return false; }
        }

        internal static RoundRecording Open(Macro macro)
        {
            if (macro == null || !MainForm.SupportsVisualReference(macro) ||
                !RoundRecordings.IsValidId(macro.FrameRecordingId)) return null;
            var recording = RoundRecordings.Open(macro.FrameRecordingId);
            if (recording == null || !recording.Finished || recording.Purpose != Purpose || recording.Target != "desktop" ||
                !string.Equals(recording.AppProcess, macro.AppProcess, StringComparison.OrdinalIgnoreCase) ||
                recording.ReferenceWidth != macro.WindowWidth || recording.ReferenceHeight != macro.WindowHeight ||
                !ValidSize(new Size(recording.ReferenceWidth, recording.ReferenceHeight)) || recording.Shots.Count == 0) return null;
            foreach (var shot in recording.Shots)
                if (shot.W != recording.ReferenceWidth || shot.H != recording.ReferenceHeight) return null;
            return recording;
        }

        internal static VisualReference CreateReference(Macro macro, RoundRecording selectedRecording, int shotIndex)
        {
            var current = Open(macro);
            if (current == null || selectedRecording == null || current.Id != selectedRecording.Id ||
                shotIndex < 0 || shotIndex >= selectedRecording.Shots.Count)
                throw new InvalidOperationException("Esta gravação não está disponível para este macro. Grave novas imagens ou capture a foto atual.");
            var chosen = selectedRecording.Shots[shotIndex];
            RecordingShot shot = null;
            foreach (var candidate in current.Shots)
                if (candidate.T == chosen.T && candidate.F == chosen.F && candidate.W == chosen.W && candidate.H == chosen.H)
                { shot = candidate; break; }
            if (shot == null) throw new InvalidOperationException("A gravação mudou enquanto a foto estava aberta. Escolha a imagem novamente.");
            string path = Path.Combine(current.Folder, RoundRecording.PhotoName(shot.F));
            if (MacroLibrary.IsRedirecting(RoundRecordings.Dir) || MacroLibrary.IsRedirecting(current.Folder) || MacroLibrary.IsRedirecting(path))
                throw new InvalidDataException("O arquivo da imagem leva para outro lugar; nenhuma foto foi alterada.");
            byte[] bytes;
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (file.Length <= 0 || file.Length > VisualReference.MaxImageBytes)
                    throw new InvalidDataException("Esta foto ultrapassa o limite de 2 MiB da referência. Escolha outra imagem.");
                bytes = new byte[(int)file.Length];
                int read = 0;
                while (read < bytes.Length)
                {
                    int n = file.Read(bytes, read, bytes.Length - read);
                    if (n == 0) throw new EndOfStreamException("A foto foi alterada durante a leitura.");
                    read += n;
                }
            }
            // InvalidReason checks actual JPEG format/dimensions, not just the
            // recording index. The returned JPEG is detached from the cache.
            var reference = new VisualReference {
                AppProcess = macro.AppProcess, Width = macro.WindowWidth, Height = macro.WindowHeight,
                Label = "Gravação · " + MomentText(shot.T), ImageJpeg = Convert.ToBase64String(bytes)
            };
            string invalid = reference.InvalidReason();
            if (invalid != null) throw new InvalidDataException("Não foi possível usar esta foto: " + invalid + ".");
            return reference;
        }

        internal static string MomentText(int milliseconds)
        {
            milliseconds = Math.Max(0, milliseconds);
            int seconds = milliseconds / 1000, fraction = milliseconds % 1000;
            string time = (seconds / 60).ToString("00", CultureInfo.InvariantCulture) + ":" +
                (seconds % 60).ToString("00", CultureInfo.InvariantCulture);
            return fraction == 0 ? time : time + "," + fraction.ToString("000", CultureInfo.InvariantCulture);
        }

        private static bool ValidSize(Size size)
        { return size.Width > 0 && size.Height > 0 && size.Width <= VisualReference.MaxSide && size.Height <= VisualReference.MaxSide &&
            (long)size.Width * size.Height <= VisualReference.MaxPixels; }

        private static bool ValidProcess(string process)
        {
            if (string.IsNullOrWhiteSpace(process) || process.Length > 128 || process != process.Trim() ||
                process.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || process.IndexOfAny(new[] { '\\', '/', ':' }) >= 0 ||
                process.Length <= 4 || !process.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return false;
            foreach (char c in process) if (char.IsControl(c)) return false;
            return true;
        }
    }
}
