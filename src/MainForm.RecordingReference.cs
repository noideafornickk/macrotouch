using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace MacroTouch
{
    public partial class MainForm
    {
        private VisualReference _recordingReference;
        private Timer _recordingReferenceTimer;
        private Stopwatch _recordingReferenceWait;
        private bool _recordingReferenceBusy;
        private int _recordingReferenceGeneration;
        internal static Func<IntPtr, VisualReference> RecordingReferenceCaptureForTests = null;
        internal static Action<VisualReference, IntPtr> RecordingFramesStartForTests = null;

        private void ResetRecordingReference()
        {
            AbandonMacroFrames();
            CancelRecordingReferenceTimer();
            _recordingReference = null;
        }

        private void CancelRecordingReferenceTimer()
        {
            _recordingReferenceGeneration++;
            if (_recordingReferenceTimer != null)
            {
                _recordingReferenceTimer.Stop();
                _recordingReferenceTimer.Dispose();
                _recordingReferenceTimer = null;
            }
            _recordingReferenceWait = null;
        }

        // StateChanged can come from the window-selection hook. It only queues
        // work. Capturing, JPEG encoding and changing our windows happen in a
        // later UI timer, after the selection click has been released.
        private void QueueRecordingReference()
        {
            if (IsDisposed || !_recording || !_recorder.PreparingGame || _recordingReferenceBusy ||
                _recordingReferenceTimer != null) return;
            int generation = _recordingReferenceGeneration;
            _recordingReferenceWait = Stopwatch.StartNew();
            _recordingReferenceTimer = new Timer { Interval = 50 };
            _recordingReferenceTimer.Tick += delegate
            {
                if (IsDisposed || !_recording || !_recorder.PreparingGame || generation != _recordingReferenceGeneration)
                { CancelRecordingReferenceTimer(); return; }
                var hwnd = _recorder.GameWindow;
                bool ready = Native.GetForegroundWindow() == hwnd &&
                             (Native.GetAsyncKeyState(0x01) & 0x8000) == 0 &&
                             (Native.GetAsyncKeyState(0x02) & 0x8000) == 0;
                if (!ready && _recordingReferenceWait.ElapsedMilliseconds < 3000) return;
                _recordingReferenceBusy = true;
                CancelRecordingReferenceTimer();
                try
                {
                    if (!ready) throw new InvalidOperationException("O jogo não ficou em foco com os botões soltos. Prepare a câmera e tente gravar novamente.");
                    var capture = RecordingReferenceCaptureForTests;
                    var reference = capture == null ? CaptureRecordingReference(hwnd) : capture(hwnd);
                    string invalid = reference == null ? "A captura não ficou disponível." : reference.InvalidReason();
                    if (invalid != null) throw new InvalidOperationException(invalid);
                    CompleteInitialReference(reference, hwnd);
                    try { System.Media.SystemSounds.Asterisk.Play(); } catch { }
                    RefreshRecordingLine();
                }
                catch (Exception ex)
                {
                    _recordingReference = null;
                    if (_recording) StopRecording();
                    SetStatus("Gravação não iniciada", _theme.Warning);
                    lblInfo.Text = "Não consegui guardar o enquadramento: " + ex.Message + " O macro anterior foi preservado.";
                }
                finally { _recordingReferenceBusy = false; }
            };
            _recordingReferenceTimer.Start();
        }

        private void CompleteInitialReference(VisualReference reference, IntPtr hwnd)
        {
            // Disk setup and the initial cache frame belong to preparation,
            // before the action clock is released and the start sound plays.
            _recordNote = "Enquadramento guardado. Agora grave os passos normalmente.";
            _recordNoteUntil = Environment.TickCount + 5000;
            try
            {
                if (RecordingFramesStartForTests != null) RecordingFramesStartForTests(reference, hwnd);
                else BeginMacroFrames(reference, hwnd);
            }
            catch (Exception ex)
            {
                AbandonMacroFrames();
                _recordNote = "Foto inicial guardada; imagens da gravação indisponíveis: " + ex.Message;
                _recordNoteUntil = Environment.TickCount + 8000;
            }
            if (!_recording || !_recorder.CompleteGamePreparation())
                throw new InvalidOperationException("O jogo mudou durante a preparação. A gravação foi cancelada.");
            _recordingReference = reference.Clone();
        }

        private Bitmap InitialReferencePixels(IntPtr hwnd, uint pid, Rectangle bounds)
        {
            Pixels pixels; Point origin;
            if (!CleanGrab.Grab(new DesktopGameView(delegate { return hwnd; }), out pixels, out origin) ||
                pixels == null || origin != bounds.Location || pixels.Width != bounds.Width || pixels.Height != bounds.Height)
                throw new InvalidOperationException("A foto do jogo não ficou disponível.");
            WindowGeometrySnapshot after;
            if (!Native.IsWindow(hwnd) || !Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd) ||
                Native.GetForegroundWindow() != hwnd || Native.ProcessIdOfWindow(hwnd) != pid ||
                !WindowGeometry.TryCapture(hwnd, out after) || after.ClientBounds != bounds)
                throw new InvalidOperationException("A janela mudou durante a foto.");
            return pixels.ToBitmap();
        }

        private VisualReference CaptureRecordingReference(IntPtr hwnd)
        {
            CloseVisualGuide();
            uint pid = Native.ProcessIdOfWindow(hwnd);
            WindowGeometrySnapshot before;
            if (hwnd == IntPtr.Zero || pid == 0 || !Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd) ||
                Native.GetForegroundWindow() != hwnd || !WindowGeometry.TryCapture(hwnd, out before))
                throw new InvalidOperationException("A janela escolhida não está disponível em primeiro plano.");
            var size = before.ClientBounds.Size;
            if (size.Width <= 0 || size.Height <= 0 || size.Width > VisualReference.MaxSide || size.Height > VisualReference.MaxSide ||
                (long)size.Width * size.Height > VisualReference.MaxPixels)
                throw new InvalidOperationException("A área do jogo ultrapassa o limite da referência visual.");
            string process = Path.GetFileName(Native.ExePathOfProcess(pid));
            if (string.IsNullOrEmpty(process)) throw new InvalidOperationException("Não consegui identificar o aplicativo do jogo.");
            using (var curtain = new ReferenceCurtain())
            {
                Native.TryDwmFlush();
                using (var picture = InitialReferencePixels(hwnd, pid, before.ClientBounds))
                    return VisualReference.FromBitmap(picture, process, "Início da gravação");
            }
        }

        // A photo belongs to this take only when the final coordinate system
        // and process still match. A re-recording never inherits an old photo.
        internal static VisualReference RecordingReferenceFor(Macro macro, VisualReference captured)
        {
            if (!SupportsVisualReference(macro) || captured == null || captured.InvalidReason() != null ||
                !string.Equals(macro.AppProcess, captured.AppProcess, StringComparison.OrdinalIgnoreCase) ||
                macro.WindowWidth != captured.Width || macro.WindowHeight != captured.Height) return null;
            return captured.Clone();
        }
    }
}
