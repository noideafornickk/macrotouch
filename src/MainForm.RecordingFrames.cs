using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MacroTouch
{
    public partial class MainForm
    {
        private MacroFrameRecording _macroFrames;
        private Timer _macroFramesTimer;
        private IntPtr _macroFramesWindow;
        private uint _macroFramesPid;
        private Size _macroFramesSize;
        private int _macroFramesGeneration;
        private volatile bool _macroFrameBusy;
        private sealed class FrameSave
        {
            public MacroFrameRecording Recorder;
            public string Path, Error;
            public Macro Source;
            public Task<string> Work;
        }
        private readonly List<FrameSave> _frameSaves = new List<FrameSave>();

        internal static bool RecordingFrameWindowMatches(ReferenceGuideWindowState state, uint pid, Size size)
        {
            return state != null && state.Exists && state.Visible && !state.Minimized && state.Foreground &&
                pid != 0 && state.ProcessId == pid && state.Client.Size == size;
        }

        private static ReferenceGuideWindowState FrameWindowState(IntPtr hwnd)
        {
            var state = new ReferenceGuideWindowState { Exists = Native.IsWindow(hwnd) };
            if (!state.Exists) return state;
            state.Visible = Native.IsWindowVisible(hwnd); state.Minimized = Native.IsIconic(hwnd);
            state.Foreground = Native.GetForegroundWindow() == hwnd; state.ProcessId = Native.ProcessIdOfWindow(hwnd);
            WindowGeometrySnapshot geometry;
            if (WindowGeometry.TryCapture(hwnd, out geometry)) state.Client = geometry.ClientBounds;
            return state;
        }

        private void BeginMacroFrames(VisualReference first, IntPtr hwnd)
        {
            AbandonMacroFrames();
            if (!_recording || !_settings.ReferenceOnRecord || first == null || first.InvalidReason() != null) return;
            var state = FrameWindowState(hwnd);
            var size = new Size(first.Width, first.Height);
            if (!RecordingFrameWindowMatches(state, state.ProcessId, size) ||
                !string.Equals(first.AppProcess, Path.GetFileName(Native.ExePathOfProcess(state.ProcessId)), StringComparison.OrdinalIgnoreCase)) return;
            string why;
            var recorder = MacroFrameRecording.Start(MacroName(Sel), first.AppProcess, size, DateTime.Now, out why);
            if (recorder == null)
            {
                _recordNote = "Foto inicial guardada; imagens da gravação indisponíveis: " + why;
                _recordNoteUntil = Environment.TickCount + 8000;
                return;
            }
            _macroFrames = recorder; _macroFramesWindow = hwnd; _macroFramesPid = state.ProcessId; _macroFramesSize = size;
            using (var image = first.Decode()) recorder.Feed(Pixels.FromBitmap(image), 0);
            _macroFramesTimer = new Timer { Interval = RoundRecorder.EveryMs };
            _macroFramesTimer.Tick += delegate { CaptureMacroFrame(); };
            _macroFramesTimer.Start();
        }

        private void CaptureMacroFrame()
        {
            var recorder = _macroFrames;
            if (!_recording || recorder == null) return;
            if (!recorder.Accepting)
            {
                if (_macroFramesTimer != null) _macroFramesTimer.Stop();
                _recordNote = "As imagens da gravação pararam: " + (recorder.Status.Limit ?? "limite do cache") + ". Os passos continuam sendo gravados.";
                _recordNoteUntil = Environment.TickCount + 8000;
                RefreshRecordingLine();
                return;
            }
            if (_macroFrameBusy || !_recorder.GameInFront) return;
            var hwnd = _macroFramesWindow; var pid = _macroFramesPid; var size = _macroFramesSize;
            var before = FrameWindowState(hwnd);
            if (!RecordingFrameWindowMatches(before, pid, size)) return;
            var exclusion = new MacroFrameExclusion(before.Client);
            if (!exclusion.Ready) { exclusion.Dispose(); return; }
            int generation = _macroFramesGeneration;
            long at = _recorder.ElapsedMs;
            _macroFrameBusy = true;
            // Only the native screen grab happens here. UI/window enumeration
            // stays on the UI thread; hooks and the writer never capture it.
            Task.Run(delegate
            {
                Pixels picture = null;
                try
                {
                    Native.TryDwmFlush();
                    var start = FrameWindowState(hwnd);
                    if (RecordingFrameWindowMatches(start, pid, size) && start.Client == before.Client)
                    {
                        Point origin; Pixels made;
                        if (new DesktopGameView(delegate { return hwnd; }).Grab(out made, out origin) && origin == before.Client.Location)
                        {
                            var after = FrameWindowState(hwnd);
                            if (RecordingFrameWindowMatches(after, pid, size) && after.Client == before.Client) picture = made;
                        }
                    }
                }
                catch { /* An auxiliary photo must never stop or alter the macro. */ }
                finally { exclusion.Dispose(); }
                if (!TryPost(delegate
                {
                    _macroFrameBusy = false;
                    if (_recording && generation == _macroFramesGeneration && ReferenceEquals(_macroFrames, recorder) &&
                        _recorder.GameInFront && RecordingFrameWindowMatches(FrameWindowState(hwnd), pid, size) && picture != null)
                        recorder.Feed(picture, at);
                })) _macroFrameBusy = false;
            });
        }

        // Stops accepting new photos immediately, then drains the existing
        // bounded writer off the UI thread. The cache is offered only after
        // its finished index is readable; the macro's own actions never wait.
        private void FinishMacroFrames(Macro macro, string path)
        {
            if (_macroFrames == null) return;
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(CompatibleMacroFrames(macro, _recordingReference, _macroFrames.Id)))
            { AbandonMacroFrames(); return; }
            CloseMacroFrames(macro, path);
        }

        private void AbandonMacroFrames()
        {
            CloseMacroFrames(null, null);
        }

        private void CloseMacroFrames(Macro macro, string path)
        {
            _macroFramesGeneration++;
            if (_macroFramesTimer != null) { _macroFramesTimer.Stop(); _macroFramesTimer.Dispose(); _macroFramesTimer = null; }
            var recorder = _macroFrames; _macroFrames = null;
            _macroFramesWindow = IntPtr.Zero; _macroFramesPid = 0; _macroFramesSize = Size.Empty;
            if (recorder == null) return;
            QueueFrameSave(recorder, macro, path);
        }

        private void QueueFrameSave(MacroFrameRecording recorder, Macro macro, string path)
        {
            var job = new FrameSave { Recorder = recorder, Path = path };
            if (macro != null)
            {
                // Snapshot just the identity of the saved take. A later edit
                // in the same slot must never inherit these pictures.
                job.Source = new Macro();
                job.Source.InheritSource(macro);
            }
            _frameSaves.Add(job);
            job.Work = Task.Run<string>(delegate
            {
                try
                {
                    if (job.Source == null) { recorder.Discard(); return null; }
                    return recorder.Finish("Gravação do macro encerrada", DateTime.Now);
                }
                catch (Exception ex) { job.Error = ex.Message; return null; }
            });
            job.Work.ContinueWith(delegate(Task<string> done)
            {
                TryPost(delegate { CompleteFrameSave(job); });
            }, TaskScheduler.Default);
        }

        private void CompleteFrameSave(FrameSave job)
        {
            if (!_frameSaves.Remove(job) || job.Source == null) return;
            string id = job.Work.Result;
            Macro disk;
            try
            {
                if (id == null) throw new IOException(job.Error ?? job.Recorder.FinishError ?? "nenhuma foto disponível");
                disk = Macro.Load(job.Path);
                if (disk == null || job.Source.SourceChanged(disk) || !string.IsNullOrEmpty(disk.FrameRecordingId))
                    throw new IOException("o macro mudou antes do fim da gravação das fotos");
                disk.FrameRecordingId = id;
                if (MacroFrameRecording.Open(disk) == null) throw new IOException("as fotos não estão disponíveis");
                MacroLibrary.SaveOver(disk, job.Path);
            }
            catch (Exception ex)
            {
                if (id != null) QueueFrameSave(job.Recorder, null, null);
                if (!IsDisposed && !_disposedOrClosing && !_recording && SamePath(_macroPath, job.Path) &&
                    !job.Source.SourceChanged(_macro))
                {
                    lblInfo.Text = "Passos e foto inicial salvos. Não consegui anexar as demais fotos: " + ex.Message;
                    UpdateCompact();
                }
                return;
            }
            job.Recorder.Linked();
            foreach (var slot in _slots)
                if (SamePath(slot.Path, job.Path) && slot.Macro != null && !job.Source.SourceChanged(slot.Macro))
                {
                    slot.Macro.FrameRecordingId = id;
                    slot.Macro.InheritSource(disk);
                }
        }

        private void DrainMacroFrames()
        {
            AbandonMacroFrames();
            if (_frameSaves.Count == 0) return;
            // Workers never wait on the UI. A slow disk cannot hold Windows
            // open. Only a completed gallery can still be attached here.
            Task.WaitAll(_frameSaves.ConvertAll(job => (Task)job.Work).ToArray(), _leaving ? 100 : 750);
            foreach (var job in _frameSaves.ToArray())
            {
                if (job.Work.IsCompleted) CompleteFrameSave(job);
                else
                {
                    _frameSaves.Remove(job);
                    job.Work.ContinueWith(delegate(Task<string> done)
                    {
                        if (done.Result != null) job.Recorder.Discard();
                    }, TaskScheduler.Default);
                }
            }
        }

        internal static string CompatibleMacroFrames(Macro macro, VisualReference first, string recordingId)
        {
            return RecordingReferenceFor(macro, first) != null && RoundRecordings.IsValidId(recordingId) ? recordingId : "";
        }

        private sealed class MacroFrameExclusion : IDisposable
        {
            private readonly List<IntPtr> _changed = new List<IntPtr>();
            private readonly uint _ownerPid;
            internal bool Ready = true;
            internal MacroFrameExclusion(Rectangle target)
            {
                using (var owner = System.Diagnostics.Process.GetCurrentProcess()) _ownerPid = (uint)owner.Id;
                try
                {
                    foreach (Form form in Application.OpenForms)
                    {
                        if (form.IsDisposed || !form.IsHandleCreated || !form.Visible) continue;
                        uint affinity;
                        if (Native.GetWindowDisplayAffinity(form.Handle, out affinity) && affinity == Native.WDA_EXCLUDEFROMCAPTURE) continue;
                        if (Native.TrySetExcludedFromCapture(form.Handle, true)) _changed.Add(form.Handle);
                        else if (form.Bounds.IntersectsWith(target)) Ready = false;
                    }
                }
                catch { Ready = false; }
            }
            public void Dispose()
            {
                foreach (var handle in _changed)
                    if (Native.IsWindow(handle) && Native.ProcessIdOfWindow(handle) == _ownerPid)
                        Native.TrySetExcludedFromCapture(handle, false);
                _changed.Clear();
            }
        }
    }
}
