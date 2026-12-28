using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace MacroTouch
{
    internal sealed class ManualPreparationTicket
    {
        internal int Index;
        internal bool AfterAlignment;
        internal string Path, Fingerprint, DiskFingerprint;
        internal IntPtr Window;
        internal uint Pid;
        internal Size Size;
    }

    public partial class MainForm
    {
        private ManualPreparationTicket _preparation, _preparationPermit;
        // Tests intercept presentation only; the default never bypasses the
        // normal Player, focus, window or input checks after confirmation.
        internal Action<int> PresentPreparationForTests = null;

        internal static bool CanPrepareMacro(Macro macro)
        { return SupportsVisualReference(macro) && !macro.IsEmpty; }

        internal static VisualReference UsablePreparationPhoto(Macro macro)
        {
            var reference = macro == null ? null : macro.VisualReference;
            if (reference == null || reference.InvalidReason() != null ||
                !string.Equals(reference.AppProcess, macro.AppProcess, StringComparison.OrdinalIgnoreCase) ||
                RecordedGuideSize(macro, null) != new Size(reference.Width, reference.Height)) return null;
            return reference.Clone();
        }

        private void SetSelectedGuideBeforePlay(bool enabled)
        {
            string why;
            var slot = Sel;
            if (_dialogOpen || slot.HasFlow || !SupportsVisualReference(slot.Macro) || !ReferenceIdle(out why)) return;
            CloseVisualGuide();
            if (slot.Macro.ShowGuideBeforePlay == enabled) return;
            slot.Macro.ShowGuideBeforePlay = enabled;
            bool saved = AutoSave(slot);
            RefreshAll();
            if (saved)
            {
                SetStatus(enabled ? "Vai preparar antes de rodar" : "Vai rodar sem preparar", _theme.Text);
                lblInfo.Text = enabled ? "Rodar mostra a foto e os passos por cima do jogo; você ajusta a câmera e confirma o início."
                                      : "Rodar começa direto.";
            }
        }

        private bool ManualGuideBeforePlay(int index, Macro macro)
        {
            if (_preparation != null)
            {
                if (_preparation.Index == index) ConfirmManualPreparation();
                else CloseVisualGuide();
                return false;
            }
            var permit = _preparationPermit;
            _preparationPermit = null; // one synchronous start only, never a later run
            if (permit != null)
            {
                if (PreparationCurrent(permit)) return true;
                RefusePlay(_slots[index], index == _sel, "Preparação cancelada", "O macro ou a janela mudou. Prepare de novo antes de rodar.");
                return false;
            }
            if (!macro.ShowGuideBeforePlay || !SupportsVisualReference(macro)) return true;
            if (PresentPreparationForTests != null) PresentPreparationForTests(index);
            else OpenPreparationGuide(index);
            return false;
        }

        private void OpenSelectedPreparationGuide() { OpenPreparationGuide(_sel); }

        private void OpenPreparationGuide(int index)
        {
            string why;
            if (index < 0 || index > 1 || index != _sel || _dialogOpen) return;
            if (!ReferenceIdle(out why)) { CameraNotice("Preparação indisponível", why); return; }
            var slot = _slots[index];
            if (slot.HasFlow || !CanPrepareMacro(slot.Macro)) return;
            CloseVisualGuide();
            if ((slot.Dirty || string.IsNullOrEmpty(slot.Path)) && !SaveSlot(index)) return;
            ReferenceCurtain curtain = null;
            try
            {
                var macro = slot.Macro;
                var photo = UsablePreparationPhoto(macro);
                Rectangle client;
                IntPtr hwnd = ReferenceWindow(macro, out client);
                var expected = RecordedGuideSize(macro, photo);
                if (expected.IsEmpty) throw new InvalidOperationException(MissingGuideSize);
                if (expected != client.Size)
                    throw new InvalidOperationException("Deixe a área do jogo em " + expected.Width + " × " + expected.Height + " px, como na gravação.");
                var disk = string.IsNullOrEmpty(slot.Path) ? null : Macro.Load(slot.Path);
                if (disk == null) throw new IOException("O arquivo do macro não está disponível. Salve-o antes de preparar.");
                var ticket = new ManualPreparationTicket {
                    Index = index, Path = slot.Path, Fingerprint = VisualMacroFingerprint(macro),
                    DiskFingerprint = VisualMacroFingerprint(disk), Window = hwnd,
                    Pid = Native.ProcessIdOfWindow(hwnd), Size = expected
                };
                if (ticket.Fingerprint != ticket.DiskFingerprint)
                    throw new IOException("O arquivo mudou fora do aplicativo. Abra o macro novamente para preparar a versão atual.");
                curtain = new ReferenceCurtain();
                Native.SetForegroundWindow(hwnd); Native.TryDwmFlush();
                if (Native.GetForegroundWindow() != hwnd)
                    throw new InvalidOperationException("Não consegui trazer o jogo para a frente. Volte ao jogo e aperte a tecla de Rodar.");
                var guide = VisualReferenceOverlay.ShowGuide(this, photo, GuideStepsOf(macro), hwnd, expected, _theme,
                    photo == null || _settings.GuideShows == "steps" ? ReferenceGuideMode.Steps
                    : _settings.GuideShows == "photo" ? ReferenceGuideMode.Image : ReferenceGuideMode.Both);
                _preparation = ticket; _visualGuide = guide;
                var ownedCurtain = curtain; curtain = null;
                bool restored = false;
                EventHandler restore = delegate
                {
                    if (restored) return;
                    restored = true;
                    if (ReferenceEquals(_visualGuide, guide)) _visualGuide = null;
                    if (ReferenceEquals(_preparation, ticket))
                    {
                        if (ticket.AfterAlignment) _cameraReady = null;
                        _preparation = null;
                    }
                    ownedCurtain.Dispose();
                };
                guide.FormClosed += delegate { restore(guide, EventArgs.Empty); }; guide.Disposed += restore;
                guide.StartRequested += ConfirmManualPreparation;
                guide.EditStepsRequested += delegate(int step) { ChangePreparationSteps(ticket, step); };
                guide.ChangePhotoRequested += delegate { ChangePreparationPhoto(ticket); };
                guide.SetActions(true, true, true);
                if (guide.IsDisposed || !guide.Visible)
                {
                    guide.Dispose(); restore(guide, EventArgs.Empty);
                    throw new InvalidOperationException("O jogo saiu da frente antes da preparação.");
                }
            }
            catch (Exception ex)
            {
                CloseVisualGuide();
                if (curtain != null) curtain.Dispose();
                CameraNotice("Preparação indisponível", ex.Message);
            }
        }

        private ReferenceGuideWindowState PreparationWindow(ManualPreparationTicket ticket)
        {
            var state = new ReferenceGuideWindowState { Exists = Native.IsWindow(ticket.Window) };
            if (!state.Exists) return state;
            state.ProcessId = Native.ProcessIdOfWindow(ticket.Window);
            state.Visible = Native.IsWindowVisible(ticket.Window); state.Minimized = Native.IsIconic(ticket.Window);
            state.Foreground = Native.GetForegroundWindow() == ticket.Window;
            WindowGeometrySnapshot geometry;
            if (WindowGeometry.TryCapture(ticket.Window, out geometry)) state.Client = geometry.ClientBounds;
            return state;
        }

        // The same predicate is used before the action button and again by the
        // actual StartPlaying consumer after the overlay has been disposed.
        internal static bool PreparationMatches(ManualPreparationTicket ticket, int index, string path,
            string fingerprint, string diskFingerprint, bool busyOrFlow, ReferenceGuideWindowState state)
        {
            return PreparationDocumentMatches(ticket, index, path, fingerprint, diskFingerprint, busyOrFlow) &&
                PreparationWindowMatches(ticket, state);
        }

        internal static bool PreparationWindowMatches(ManualPreparationTicket ticket, ReferenceGuideWindowState state)
        { return ticket != null && state != null && state.Exists && state.Visible && !state.Minimized && state.Foreground &&
                 ticket.Pid != 0 && state.ProcessId == ticket.Pid && state.Client.Size == ticket.Size; }

        internal static bool PreparationDocumentMatches(ManualPreparationTicket ticket, int index, string path,
            string fingerprint, string diskFingerprint, bool busyOrFlow)
        {
            return ticket != null && ticket.Index == index && !busyOrFlow &&
                string.Equals(ticket.Path, path, StringComparison.OrdinalIgnoreCase) &&
                ticket.Fingerprint == fingerprint && ticket.DiskFingerprint == diskFingerprint;
        }

        private bool PreparationDocumentCurrent(ManualPreparationTicket ticket)
        {
            if (ticket == null || ticket.Index < 0 || ticket.Index > 1 || _disposedOrClosing || _dialogOpen) return false;
            var slot = _slots[ticket.Index];
            try
            {
                var disk = string.IsNullOrEmpty(slot.Path) ? null : Macro.Load(slot.Path);
                return disk != null && PreparationDocumentMatches(ticket, _sel, slot.Path,
                    VisualMacroFingerprint(slot.Macro), VisualMacroFingerprint(disk),
                    slot.HasFlow || slot.Running || _recording || RunningCount != 0 || Probing || _cameraBusy);
            }
            catch { return false; }
        }

        private bool PreparationCurrent(ManualPreparationTicket ticket)
        {
            if (!PreparationDocumentCurrent(ticket)) return false;
            try
            {
                var state = PreparationWindow(ticket);
                return !Snapshot.IsHung(ticket.Window) && WindowMatches(_slots[ticket.Index].Macro, ticket.Window) &&
                    PreparationWindowMatches(ticket, state);
            }
            catch { return false; }
        }

        private void ConfirmManualPreparation()
        {
            var ticket = _preparation;
            if (!PreparationCurrent(ticket))
            {
                CloseVisualGuide();
                CameraNotice("Preparação cancelada", "O macro ou a janela mudou, ou o jogo saiu da frente. Nada rodou; prepare de novo.");
                return;
            }
            var ready = ticket.AfterAlignment ? _cameraReady : null;
            CloseVisualGuide();
            if (ticket.AfterAlignment && (ready == null || ready.Window != ticket.Window || ready.Pid != ticket.Pid ||
                ready.Index != ticket.Index || CameraTicketExpired(ready)))
            {
                CameraNotice("Preparação cancelada", "O ajuste de câmera expirou ou mudou. Prepare o macro novamente.");
                return;
            }
            _cameraReady = ready;
            _preparationPermit = ticket;
            try { StartPlaying(ticket.Index); }
            finally { _preparationPermit = null; _cameraReady = null; }
        }

        private bool CancelManualPreparation()
        {
            if (_preparation == null) return false;
            CloseVisualGuide();
            SetStatus("Preparação cancelada", _theme.Text);
            lblInfo.Text = "Nenhum passo rodou.";
            return true;
        }

        private void ChangePreparationSteps(ManualPreparationTicket ticket, int step)
        {
            if (!PreparationCurrent(ticket)) { CancelManualPreparation(); return; }
            CloseVisualGuide();
            BeginInvoke((Action)delegate
            {
                if (IsDisposed || !PreparationDocumentCurrent(ticket)) return;
                OpenEditor(step);
                if (!IsDisposed && !_disposedOrClosing && _sel == ticket.Index) OpenSelectedPreparationGuide();
            });
        }

        private void ChangePreparationPhoto(ManualPreparationTicket ticket)
        {
            if (!PreparationCurrent(ticket)) { CancelManualPreparation(); return; }
            CloseVisualGuide();
            BeginInvoke((Action)delegate
            {
                if (IsDisposed || !PreparationDocumentCurrent(ticket)) return;
                EditSelectedVisualReference();
                if (!IsDisposed && !_disposedOrClosing && _sel == ticket.Index) OpenSelectedPreparationGuide();
            });
        }
    }
}
