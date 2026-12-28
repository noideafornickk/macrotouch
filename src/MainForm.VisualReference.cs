using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // Optional page capability: existing hosts do not acquire capture or input
    // authority just because they implement the ordinary flow page contract.
    internal interface IVisualReferenceHost
    {
        bool EditVisualReference(Macro target, VisualReference initial, string context,
                                 out VisualReference result, out string why);
    }

    public partial class MainForm : IVisualReferenceHost
    {
        private VisualReferenceOverlay _visualGuide;

        internal static bool SupportsVisualReference(Macro macro)
        {
            return macro != null && macro.IsDesktop && macro.IsBound && !macro.IsAutoClick &&
                   macro.CoordinateMode == "client";
        }

        private bool ReferenceIdle(out string why)
        {
            why = null;
            if (_recording || RunningCount != 0 || Probing || _cameraBusy || _disposedOrClosing)
                why = "Pare o que está gravando ou rodando antes de abrir a foto do jogo.";
            return why == null;
        }

        bool IVisualReferenceHost.EditVisualReference(Macro target, VisualReference initial, string context,
                                                     out VisualReference result, out string why)
        { return EditVisualReferenceDocument(target, initial, context, false, out result, out why); }

        private bool EditVisualReferenceDocument(Macro target, VisualReference initial, string context, bool simplePhoto,
                                                 out VisualReference result, out string why)
        {
            result = null;
            if (!ReferenceIdle(out why)) return false;
            bool canCapture = SupportsVisualReference(target);
            if (!canCapture && initial == null)
            { why = "Só dá para preparar um macro da tela do PC que segue a janela do jogo."; return false; }
            var snapshot = target == null ? null : target.Clone();
            VisualReference made = null;
            try
            {
                bool saved = WithModal(delegate
                {
                    VisualReferenceForm dialog = null;
                    Func<VisualReference> capture = null;
                    Action<VisualReference> guide = null;
                    if (canCapture)
                    {
                        capture = delegate
                        {
                            try
                            {
                                using (var picture = CaptureReferencePicture(snapshot))
                                    return VisualReference.FromBitmap(picture, snapshot.AppProcess, ReferenceLabel(context));
                            }
                            finally { if (!dialog.IsDisposed && dialog.IsHandleCreated) dialog.Activate(); }
                        };
                        guide = delegate(VisualReference reference) { ShowVisualGuide(dialog, snapshot, reference); };
                    }
                    using (dialog = new VisualReferenceForm(_theme, _settings, initial, capture, guide, context))
                    {
                        dialog.SimplePhotoMode = simplePhoto;
                        if (simplePhoto && canCapture && RoundRecordings.IsValidId(snapshot.FrameRecordingId)) dialog.ChooseFromRecording = delegate
                        {
                            var frames = MacroFrameRecording.Open(snapshot);
                            if (frames == null) throw new InvalidOperationException("As imagens ainda estão sendo salvas ou não estão mais disponíveis. Aguarde um instante e tente novamente; para macros antigos sem imagens, use Capturar foto atual.");
                            RoundRecordings.Touch(frames.Id, DateTime.Now);
                            using (var choose = new MacroPhotoPicker(_theme, _settings, snapshot, frames))
                            {
                                choose.ShowDialog(dialog);
                                return choose.Result == null ? null : choose.Result.Clone();
                            }
                        };
                        dialog.GuideSteps = GuideStepsOf(snapshot);
                        dialog.ShowGuideOnOpen = !simplePhoto && canCapture && snapshot.Steps.Count > 0;
                        if (canCapture) dialog.CompareRequested = delegate(VisualReference reference)
                        {
                            Bitmap picture = null;
                            try
                            {
                                picture = CaptureReferencePicture(snapshot);
                                dialog.Activate();
                                using (var compare = new ReferenceComparisonForm(_theme, _settings, reference, picture))
                                    compare.ShowDialog(dialog);
                            }
                            finally
                            {
                                if (picture != null) picture.Dispose();
                                if (!dialog.IsDisposed) dialog.Activate();
                            }
                        };
                        try
                        {
                            if (dialog.ShowDialog(this) != DialogResult.OK || !dialog.Changed) return false;
                            made = dialog.Result == null ? null : dialog.Result.Clone();
                            return true;
                        }
                        finally { CloseVisualGuide(); }
                    }
                });
                if (!saved) return false;
                result = made;
                return true;
            }
            catch (Exception ex) { why = "Não consegui abrir a foto do jogo: " + ex.Message; return false; }
        }

        // Where the macro's new picture comes from: true with it (null: the
        // macro goes without one); false: nothing changes (why, null when the
        // person gave up).
        private delegate bool PictureSource(Slot slot, out VisualReference made, out string why);

        private void EditSelectedVisualReference() { ChangeGamePicture(PictureFromEditor); }

        private bool PictureFromEditor(Slot slot, out VisualReference made, out string why)
        {
            return EditVisualReferenceDocument(slot.Macro, slot.Macro.VisualReference, MacroName(slot), true, out made, out why);
        }

        // 3.6: the wide Controle's "Foto do jogo" does each of these at once.
        private bool PictureFromRecording(Slot slot, out VisualReference made, out string why)
        {
            made = null;
            why = null;
            var snapshot = slot.Macro.Clone();
            try
            {
                made = WithModal(delegate
                {
                    var frames = MacroFrameRecording.Open(snapshot);
                    if (frames == null) throw new InvalidOperationException("As fotos ainda estão sendo salvas ou não estão mais guardadas. Espere um instante e tente de novo, ou tire uma foto do jogo agora.");
                    RoundRecordings.Touch(frames.Id, DateTime.Now);
                    using (var choose = new MacroPhotoPicker(_theme, _settings, snapshot, frames))
                    {
                        choose.ShowDialog(this);
                        return choose.Result == null ? null : choose.Result.Clone();
                    }
                });
                return made != null;
            }
            catch (Exception ex) { why = ex.Message; return false; }
        }

        private bool PictureFromGame(Slot slot, out VisualReference made, out string why)
        {
            made = null;
            why = null;
            var snapshot = slot.Macro.Clone();
            string label = ReferenceLabel(MacroName(slot));
            try
            {
                made = WithModal(delegate
                {
                    try { using (var picture = CaptureReferencePicture(snapshot)) return VisualReference.FromBitmap(picture, snapshot.AppProcess, label); }
                    finally { if (!IsDisposed && IsHandleCreated) Activate(); }
                });
                return made != null;
            }
            catch (Exception ex) { why = ex.Message; return false; }
        }

        private bool NoPicture(Slot slot, out VisualReference made, out string why)
        {
            made = null;
            why = null;
            return true;
        }

        private void ChangeGamePicture(PictureSource pick)
        {
            Slot slot = Sel;
            if (slot.HasFlow) { GoToPage("fluxos"); return; }
            string why;
            if (!ReferenceIdle(out why)) { CameraNotice("A foto não mudou", why); return; }
            string path = slot.Path;
            string disk = null;
            try
            {
                string original = ReferenceMacroSignature(slot.Macro);
                if (!string.IsNullOrEmpty(path))
                {
                    var loaded = Macro.Load(path);
                    if (loaded == null) throw new IOException("O arquivo do macro não pôde ser lido.");
                    disk = ReferenceMacroSignature(loaded);
                }
                VisualReference result;
                if (!pick(slot, out result, out why))
                { if (why != null) CameraNotice("A foto não mudou", why); return; }
                if (!ReferenceIdle(out why)) throw new InvalidOperationException(why);
                if ((!(string.IsNullOrEmpty(slot.Path) && string.IsNullOrEmpty(path)) && !SamePath(slot.Path, path)) ||
                    ReferenceMacroSignature(slot.Macro) != original)
                    throw new IOException("O macro mudou enquanto a referência estava aberta. Abra novamente; nada foi sobrescrito.");
                if (!string.IsNullOrEmpty(path))
                {
                    var current = Macro.Load(path);
                    if (current == null || ReferenceMacroSignature(current) != disk)
                        throw new IOException("O arquivo mudou fora desta tela. Nada foi sobrescrito.");
                }
                var candidate = slot.Macro.Clone();
                candidate.VisualReference = result;
                if (string.IsNullOrEmpty(path)) path = MacroLibrary.Save(candidate, MacroLibrary.Suggest(candidate));
                else MacroLibrary.SaveOver(candidate, path);
                slot.Macro = candidate;
                slot.Path = path;
                slot.Dirty = false;
                bool persisted = PersistSlots();
                RefreshAll();
                if (persisted)
                {
                    SetStatus("Foto salva", _theme.Text);
                    lblInfo.Text = result == null ? "A foto saiu. Os passos continuam iguais." : "Em Preparar antes de rodar, ela aparece por cima do jogo.";
                    if (WideFull) SayFull(result == null ? "A foto saiu. Os passos continuam iguais." : "Foto guardada com o macro.");
                }
            }
            catch (Exception ex) { CameraNotice("A foto não mudou", ex.Message); }
        }

        private IntPtr ReferenceWindow(Macro macro, out Rectangle client)
        {
            string why;
            if (!ReferenceIdle(out why)) throw new InvalidOperationException(why);
            if (!SupportsVisualReference(macro)) throw new InvalidOperationException("Escolha um macro do PC vinculado ao jogo.");
            IntPtr hwnd;
            Rectangle ignored;
            if (!TryResolveTargetWindow(macro, out hwnd, out ignored) || !WindowMatches(macro, hwnd) ||
                !Native.IsWindow(hwnd) || !Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd) ||
                Snapshot.IsHung(hwnd) || !TryCoordinateRectangle(hwnd, "client", out client))
                throw new InvalidOperationException("Deixe uma única janela do jogo aberta, visível e sem minimizar.");
            if (client.Width <= 0 || client.Height <= 0 || client.Width > VisualReference.MaxSide || client.Height > VisualReference.MaxSide ||
                (long)client.Width * client.Height > VisualReference.MaxPixels)
                throw new InvalidOperationException("A área do jogo ultrapassa o limite de 8 milhões de pixels ou 4096 pixels por lado.");
            return hwnd;
        }

        // Only capture: does not use Player, mouse hooks, SendInput or a camera
        // controller. All own visible windows become transparent, including on
        // systems where capture exclusion is unavailable. Hide() would end an
        // owned modal dialog, so restore opacity instead, on every exit path.
        private Bitmap CaptureReferencePicture(Macro macro)
        {
            CloseVisualGuide();
            Rectangle before;
            IntPtr hwnd = ReferenceWindow(macro, out before);
            string sizeProblem = ReferenceCaptureSizeReason(macro, before.Size);
            if (sizeProblem != null) throw new InvalidOperationException(sizeProblem);
            uint pid = Native.ProcessIdOfWindow(hwnd);
            using (var curtain = new ReferenceCurtain())
            {
                Native.SetForegroundWindow(hwnd);
                Native.TryDwmFlush();
                Rectangle after;
                if (Native.GetForegroundWindow() != hwnd || ReferenceWindow(macro, out after) != hwnd ||
                    Native.ProcessIdOfWindow(hwnd) != pid || before != after)
                    throw new InvalidOperationException("O jogo não ficou em foco ou mudou de janela. Volte ao jogo e tente novamente.");
                Pixels picture;
                Point origin;
                if (!CleanGrab.Grab(new DesktopGameView(delegate { return hwnd; }), out picture, out origin) ||
                    picture == null || origin != before.Location || picture.Width != before.Width || picture.Height != before.Height)
                    throw new InvalidOperationException("A captura do jogo não ficou disponível. Nenhuma referência foi substituída.");
                Rectangle final;
                if (Native.GetForegroundWindow() != hwnd || ReferenceWindow(macro, out final) != hwnd ||
                    Native.ProcessIdOfWindow(hwnd) != pid || final != before)
                    throw new InvalidOperationException("A janela mudou durante a captura. Tente novamente.");
                return picture.ToBitmap();
            }
        }

        private void ShowVisualGuide(Form dialog, Macro macro, VisualReference reference)
        {
            CloseVisualGuide();
            Rectangle client;
            IntPtr hwnd = ReferenceWindow(macro, out client);
            string invalid = reference == null ? null : reference.InvalidReason();
            if (invalid != null) throw new InvalidDataException(invalid);
            if (reference != null && !string.Equals(reference.AppProcess, macro.AppProcess, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("A referência pertence a outro aplicativo. Guarde uma referência deste jogo.");
            Size expected = RecordedGuideSize(macro, reference);
            if (expected.IsEmpty)
                throw new InvalidOperationException(MissingGuideSize);
            if (client.Size != expected)
                throw new InvalidOperationException("Deixe a área interna do jogo em " + expected.Width + " × " + expected.Height +
                    ". A foto não é esticada para parecer certa.");
            var curtain = new ReferenceCurtain();
            try
            {
                Native.SetForegroundWindow(hwnd);
                Native.TryDwmFlush();
                if (Native.GetForegroundWindow() != hwnd) throw new InvalidOperationException("Deixe o jogo na frente antes de preparar.");
                var guide = VisualReferenceOverlay.ShowGuide(dialog, reference, GuideStepsOf(macro), hwnd, expected, _theme,
                    reference == null ? ReferenceGuideMode.Steps : ReferenceGuideMode.Both);
                _visualGuide = guide;
                bool restored = false;
                EventHandler restore = delegate
                {
                    if (restored) return;
                    restored = true;
                    if (ReferenceEquals(_visualGuide, guide)) _visualGuide = null;
                    curtain.Dispose();
                    // A focus change belongs to the user. Only the explicit
                    // Close guide action returns focus to this modal editor.
                    if (guide.StopReason == "Preparação fechada." && !dialog.IsDisposed && !Disposing && !_disposedOrClosing)
                        dialog.Activate();
                };
                guide.FormClosed += delegate { restore(guide, EventArgs.Empty); };
                guide.Disposed += restore;
                if (guide.IsDisposed) restore(guide, EventArgs.Empty);
                else if (!guide.Visible)
                {
                    // The target may lose focus between the precheck and Show.
                    // Do not leave the editor transparent waiting indefinitely.
                    guide.Dispose();
                    throw new InvalidOperationException("O jogo saiu da frente antes da preparação. Tente de novo.");
                }
            }
            catch { curtain.Dispose(); throw; }
        }

        private void CloseVisualGuide()
        {
            if (_preparation != null && _preparation.AfterAlignment) _cameraReady = null;
            _preparation = null;
            _preparationPermit = null;
            var guide = _visualGuide;
            _visualGuide = null;
            if (guide != null && !guide.IsDisposed) { guide.Close(); guide.Dispose(); }
        }

        internal static Size RecordedGuideSize(Macro macro, VisualReference reference)
        {
            int width, height;
            if (macro != null && macro.CoordinateMode == "client")
            {
                width = macro.WindowWidth; height = macro.WindowHeight;
                return width > 0 && height > 0 && width <= VisualReference.MaxSide && height <= VisualReference.MaxSide &&
                    (long)width * height <= VisualReference.MaxPixels ? new Size(width, height) : Size.Empty;
            }
            var parts = macro == null || string.IsNullOrEmpty(macro.Resolution)
                ? new string[0] : macro.Resolution.ToLowerInvariant().Split('x');
            if (parts.Length == 2 && int.TryParse(parts[0], out width) && int.TryParse(parts[1], out height) &&
                width > 0 && height > 0 && width <= VisualReference.MaxSide && height <= VisualReference.MaxSide &&
                (long)width * height <= VisualReference.MaxPixels)
                return new Size(width, height);
            // An old, photo-only reference already carries the captured size.
            // Never infer a steps-only macro's coordinate system from today's window.
            if ((macro == null || macro.Steps.Count == 0) && reference != null && reference.InvalidReason() == null)
                return new Size(reference.Width, reference.Height);
            return Size.Empty;
        }

        private const string MissingGuideSize = "Falta o tamanho da janela neste macro. Grave de novo para preparar com ele.";

        internal static string ReferenceCaptureSizeReason(Macro macro, Size current)
        {
            if (macro == null || macro.Steps.Count == 0) return null;
            var recorded = RecordedGuideSize(macro, null);
            if (recorded.IsEmpty) return MissingGuideSize;
            if (recorded == current) return null;
            return "Deixe a área interna do jogo no tamanho gravado (" + recorded.Width + " × " + recorded.Height +
                ") antes de guardar a referência. A foto anterior foi preservada.";
        }

        internal static List<Step> GuideStepsOf(Macro macro)
        {
            var steps = new List<Step>();
            if (macro == null) return steps;
            foreach (var step in macro.Steps) steps.Add(step == null ? null : step.Clone());
            if (macro.CoordinateMode == "client")
            {
                // Saved PC steps use desktop coordinates, even when playback
                // binds them to a client rectangle. The picture is client-local.
                TransformEditorCoordinates(steps, delegate(int x, int y) {
                    return new Point(checked(x - macro.WindowLeft), checked(y - macro.WindowTop));
                });
            }
            return steps;
        }

        internal static string ReferenceLabel(string context)
        {
            string label = context ?? "Referência";
            if (label.Length <= VisualReference.MaxNameLength) return label;
            int length = VisualReference.MaxNameLength;
            if (char.IsHighSurrogate(label[length - 1])) length--;
            return label.Substring(0, length);
        }

        private static string ReferenceMacroSignature(Macro macro)
        {
            return JsonCanon.OfText(new System.Web.Script.Serialization.JavaScriptSerializer {
                MaxJsonLength = Macro.MaxMacroFileBytes, RecursionLimit = 100 }, macro.ToJson());
        }

        private static string VisualMacroFingerprint(Macro macro)
        {
            // Serializer property ordering is not document content. The same
            // file can be read after the runtime warmed a reflection cache.
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(ReferenceMacroSignature(macro))));
        }

        private sealed class ReferenceCurtain : IDisposable
        {
            private readonly Dictionary<Form, double> _opacity = new Dictionary<Form, double>();
            public ReferenceCurtain()
            {
                try
                {
                    foreach (Form form in Application.OpenForms)
                        if (!form.IsDisposed && form.Visible && form.Opacity > 0)
                        { _opacity.Add(form, form.Opacity); form.Opacity = 0; }
                    Native.TryDwmFlush();
                }
                catch { Dispose(); throw; }
            }
            public void Dispose()
            {
                foreach (var pair in _opacity)
                    if (!pair.Key.IsDisposed) pair.Key.Opacity = pair.Value;
                _opacity.Clear();
            }
        }
    }
}
