using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using MacroTouch.Ui;

namespace MacroTouch
{
    public partial class MainForm
    {
        // The beta deliberately has no background camera authority. A first
        // Rodar adjusts only; a SECOND Rodar in the same game is the person's
        // confirmation, and the pose is photographed again before any step.
        private sealed class CameraTicket
        {
            public int Index;
            public string Path, Fingerprint;
            public IntPtr Window;
            public uint Pid;
            public Rectangle Client;
            public long Issued;
        }

        private bool _cameraBusy;
        private Task _cameraTask;
        private int _cameraGeneration;
        private CameraTicket _cameraReady, _cameraPermit;

        internal static bool CameraFocusRequiredForStage(bool ready, bool permit)
        { return ready || permit; }

        internal static int CameraPpmForPixel(int pixel, int extent)
        { return (pixel * CameraProfile.PpmScale + extent - 1) / extent; }

        internal static bool CameraFileSavedDespiteSettingsFailure(bool dirty)
        { return !dirty; }

        private bool CameraHotkeysReady(int index)
        {
            return _hotkeys != null && _hotkeys.IsOn(HotkeyManager.IdRecord) &&
                   _hotkeys.IsOn(index == 0 ? HotkeyManager.IdPlay : HotkeyManager.IdPlay2);
        }

        private bool CameraEligible(int index, Macro macro, bool teaching, out string why)
        {
            why = null;
            if (index < 0 || index > 1 || macro == null || macro.IsEmpty ||
                !macro.IsDesktop || macro.IsAutoClick || !macro.IsBound ||
                macro.Kind != "steps" || macro.CoordinateMode != "client" ||
                macro.WindowWidth != 1366 || macro.WindowHeight != 705 ||
                _slots[index].HasFlow)
                why = "Este beta só aceita um macro isolado do PC, vinculado à área interna 1366x705 do jogo.";
            else if (_recording || RunningCount != 0 || _cameraBusy || Probing)
                why = "Pare gravação, execução e outras verificações antes do ajuste de câmera.";
            else if (!CameraHotkeysReady(index))
                why = "As teclas de emergência e Rodar precisam estar registradas no Windows.";
            else if (!teaching)
                why = macro.Camera == null ? "Este macro não tem câmera ensinada." : macro.Camera.InvalidReason(macro);
            if (why != null) return false;
            string conflict;
            if (!CanUseInSlot(index, macro, _slots[index].Path, out conflict))
            { why = conflict; return false; }
            return true;
        }

        private bool CameraWindow(Macro macro, bool focusRequired, out IntPtr hwnd,
                                  out uint pid, out Rectangle client, out string why)
        {
            hwnd = IntPtr.Zero; pid = 0; client = Rectangle.Empty; why = null;
            Rectangle ignored;
            if (!TryResolveTargetWindow(macro, out hwnd, out ignored) || hwnd == IntPtr.Zero ||
                !WindowMatches(macro, hwnd) ||
                !Native.IsWindow(hwnd) || !Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd) ||
                Snapshot.IsHung(hwnd) ||
                !TryCoordinateRectangle(hwnd, "client", out client) ||
                client.Width != 1366 || client.Height != 705)
            { why = "Deixe uma única janela do jogo aberta e visível, com área interna 1366x705."; return false; }
            pid = Native.ProcessIdOfWindow(hwnd);
            if (pid == 0 || pid == (uint)Process.GetCurrentProcess().Id)
            { why = "Não consegui confirmar o processo do jogo."; return false; }
            if (focusRequired && Native.GetForegroundWindow() != hwnd)
            { why = "Deixe o jogo em foco e pressione a tecla de Rodar nele."; return false; }
            return true;
        }

        private CameraTicket NewCameraTicket(int index, Macro macro, IntPtr hwnd, uint pid,
                                             Rectangle client)
        {
            return new CameraTicket {
                Index = index, Path = _slots[index].Path, Fingerprint = VisualMacroFingerprint(macro),
                Window = hwnd, Pid = pid, Client = client, Issued = Stopwatch.GetTimestamp()
            };
        }

        private bool CameraTicketCurrent(CameraTicket t, bool foreground)
        {
            if (t == null || t.Index < 0 || t.Index > 1 || _disposedOrClosing) return false;
            Slot slot = _slots[t.Index];
            if (slot.HasFlow || slot.Running || slot.Macro == null ||
                !string.Equals(slot.Path, t.Path, StringComparison.OrdinalIgnoreCase)) return false;
            try { if (VisualMacroFingerprint(slot.Macro) != t.Fingerprint) return false; }
            catch { return false; }
            Rectangle client;
            if (!Native.IsWindow(t.Window) || !Native.IsWindowVisible(t.Window) || Native.IsIconic(t.Window) ||
                Snapshot.IsHung(t.Window) || Native.ProcessIdOfWindow(t.Window) != t.Pid ||
                !WindowMatches(slot.Macro, t.Window) ||
                !TryCoordinateRectangle(t.Window, "client", out client) || client != t.Client ||
                (foreground && Native.GetForegroundWindow() != t.Window)) return false;
            return true;
        }

        private static bool CameraTicketExpired(CameraTicket t)
        {
            return t == null || (Stopwatch.GetTimestamp() - t.Issued) /
                   (double)Stopwatch.Frequency > 60.0;
        }

        // Called by the global stop/record/close/slot-switch paths. A running
        // worker stays busy until its finally releases RMB; no new job starts.
        private bool CancelCamera(string reason)
        {
            bool had = _cameraBusy || _cameraReady != null || _cameraPermit != null;
            Interlocked.Increment(ref _cameraGeneration);
            _cameraReady = null;
            _cameraPermit = null;
            if (had && reason != null && !_disposedOrClosing && !IsDisposed)
            { SetStatus(reason, _theme.Warning); lblInfo.Text = "Nenhum passo do macro foi iniciado."; }
            return had;
        }

        private static bool CameraWaitForFocus(CameraTicket t, Func<bool> canceled, out string why)
        {
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 20000)
            {
                if (canceled()) { why = "Ajuste cancelado."; return false; }
                WindowGeometrySnapshot geometry;
                if (!Native.IsWindow(t.Window) || !Native.IsWindowVisible(t.Window) || Native.IsIconic(t.Window) ||
                    Snapshot.IsHung(t.Window) || Native.ProcessIdOfWindow(t.Window) != t.Pid ||
                    !WindowGeometry.TryCapture(t.Window, out geometry) ||
                    !geometry.IsValid || geometry.ClientBounds != t.Client)
                { why = "A janela do jogo mudou durante a preparação."; return false; }
                if (Native.GetForegroundWindow() == t.Window) { why = null; return true; }
                Thread.Sleep(50);
            }
            why = "O jogo não voltou ao foco em 20 segundos. Nenhum gesto foi enviado.";
            return false;
        }

        private void CameraNotice(string title, string detail)
        {
            if (_sel >= 0 && _sel < _slots.Length) _slots[_sel].RefusedWhy = "";
            SetStatus(title, _theme.Warning);
            lblInfo.Text = detail;
            RefreshSlots();
            UpdateCompact();
        }

        private void TeachCamera()
        {
            int index = _sel;
            Slot slot = _slots[index];
            Macro macro = slot.Macro;
            string why;
            if (!CameraEligible(index, macro, true, out why))
            { CameraNotice("Câmera indisponível", why); return; }
            IntPtr hwnd; uint pid; Rectangle client;
            if (!CameraWindow(macro, false, out hwnd, out pid, out client, out why))
            { CameraNotice("Câmera indisponível", why); return; }
            CameraTicket original;
            try { original = NewCameraTicket(index, macro, hwnd, pid, client); }
            catch (Exception ex) { CameraNotice("Câmera indisponível", ex.Message); return; }
            int choice = Ask("Ensinar câmera (beta)",
                "Use somente neste cenário e com o personagem no spawn e zoom usados ao gravar. " +
                "Marque VOCÊ um ponto no pequeno trecho de piso seguro indicado na foto, à direita e abaixo do centro; " +
                "nenhum ponto será escolhido automaticamente. O app fará quatro pequenos giros com o botão direito " +
                "para medir a câmera; não iniciará o macro.\n\n" +
                "A foto de referência fica DENTRO do arquivo do macro e acompanha cópias/exportações. " +
                "Se não quiser compartilhar essa imagem, cancele. Não mexa no jogo durante a calibração.",
                new[] { "Cancelar", "Continuar" },
                new[] { ButtonRole.Neutral, ButtonRole.Accent });
            if (choice != 1 || !CameraTicketCurrent(original, false) ||
                !CameraHotkeysReady(index)) return;

            var request = new CaptureRequest {
                Title = "Ensinar câmera", What = "um ponto de piso seguro para girar a câmera",
                ClicksOnly = true, WantClicks = true, NeedClicks = true, MaxClicks = 1,
                StartCut = CameraProfile.SafeFloorClient, StartRef = new Size(1366, 705),
                ClickInsideCut = false,
                PointInstruction = "Marque um ponto no piso destacado (não clica no jogo)",
                PointExplanation = "O ponto só será usado para segurar o botão direito e girar a câmera.",
                PointMissing = "Nenhum ponto marcado.",
                PointMarked = "Ponto de arrasto marcado"
            };
            CaptureResult result = RunCapture(request, macro, null, out why);
            if (result == null)
            { if (why != null) CameraNotice("Captura cancelada", why); return; }
            if (!CameraHotkeysReady(index))
            {
                CameraNotice("Câmera não ensinada", "A tecla de emergência não voltou após a captura. Nenhum giro foi enviado; libere a tecla no Windows e tente novamente.");
                return;
            }
            if (!CameraTicketCurrent(original, false) || result.Frame == null ||
                result.Frame.Width != 1366 || result.Frame.Height != 705 ||
                result.Clicks == null || result.Clicks.Count != 1 ||
                !CameraProfile.SafeFloorClient.Contains(result.Clicks[0]))
            {
                CameraNotice("Ponto recusado", "Marque um ponto dentro do pequeno trecho de piso indicado, sem mover o jogo.");
                return;
            }
            string jpeg;
            try { jpeg = CameraVisionController.EncodeReferenceJpeg(result.Frame); }
            catch (Exception ex) { CameraNotice("Foto recusada", ex.Message); return; }
            Point point = result.Clicks[0];
            int generation = Interlocked.Increment(ref _cameraGeneration);
            _cameraBusy = true;
            _cameraReady = _cameraPermit = null;
            CameraNotice("Calibrando câmera", "Volte ao jogo em até 20 segundos e não toque em mouse ou teclado. A tecla de emergência cancela.");
            Func<bool> canceled = delegate { return Volatile.Read(ref _cameraGeneration) != generation; };
            _cameraTask = Task.Run(delegate {
                string resultWhy;
                double[] matrix = null;
                try {
                    if (CameraWaitForFocus(original, canceled, out resultWhy))
                        matrix = CameraVisionController.Calibrate(result.Frame, hwnd, point, canceled, out resultWhy);
                }
                catch (Exception ex) { resultWhy = ex.Message; }
                TryPost(delegate {
                    _cameraBusy = false;
                    if (canceled() || !CameraTicketCurrent(original, false)) return;
                    if (matrix == null)
                    { CameraNotice("Câmera não ensinada", resultWhy ?? "A calibração não foi confirmada."); return; }
                    var profile = new CameraProfile {
                        ReferenceJpeg = jpeg, RefWidth = 1366, RefHeight = 705,
                        // Keep the taught pixel stable through normalized
                        // storage and rounded decoding, including the edges.
                        SafeDragXppm = CameraPpmForPixel(point.X, 1366),
                        SafeDragYppm = CameraPpmForPixel(point.Y, 705),
                        Jacobian = matrix
                    };
                    string invalid = profile.InvalidReason(macro);
                    if (invalid != null) { CameraNotice("Câmera não ensinada", invalid); return; }
                    CameraProfile old = macro.Camera;
                    macro.Camera = profile;
                    if (!SaveSlot(index))
                    {
                        if (!CameraFileSavedDespiteSettingsFailure(slot.Dirty))
                        {
                            macro.Camera = old;
                            CameraNotice("Câmera não salva", "Não consegui gravar o perfil; libere o arquivo/disco e tente novamente.");
                        }
                        else
                        {
                            RefreshAll();
                            CameraNotice("Câmera salva; seleção pendente", "O perfil foi gravado no macro, mas as configurações de seleção não foram persistidas.");
                        }
                        return;
                    }
                    RefreshAll();
                    CameraNotice("Câmera ensinada", "O perfil beta foi salvo. Ao rodar, o ajuste termina e espera uma segunda confirmação sua.");
                });
            });
        }

        private bool CameraBeforePlay(int index, Macro macro)
        {
            Slot slot = _slots[index];
            string why;
            if (!CameraEligible(index, macro, false, out why))
            { RefusePlay(slot, index == _sel, "Câmera indisponível", why); return false; }
            IntPtr hwnd; uint pid; Rectangle client;
            bool confirmation = CameraFocusRequiredForStage(_cameraReady != null, _cameraPermit != null);
            if (!CameraWindow(macro, confirmation, out hwnd, out pid, out client, out why))
            { RefusePlay(slot, index == _sel, "Câmera indisponível", why); return false; }
            CameraTicket now;
            try { now = NewCameraTicket(index, macro, hwnd, pid, client); }
            catch (Exception ex) { RefusePlay(slot, index == _sel, "Câmera indisponível", ex.Message); return false; }

            if (_cameraPermit != null)
            {
                bool allowed = CameraTicketCurrent(_cameraPermit, true) &&
                               _cameraPermit.Index == index && !CameraTicketExpired(_cameraPermit);
                _cameraPermit = null;
                if (!allowed)
                    RefusePlay(slot, index == _sel, "Câmera não confirmada", "A janela, o macro ou o tempo de confirmação mudou; nenhum passo foi iniciado.");
                return allowed;
            }

            if (_cameraReady != null)
            {
                CameraTicket ready = _cameraReady;
                _cameraReady = null;
                if (ready.Index != index || !CameraTicketCurrent(ready, true) || CameraTicketExpired(ready) ||
                    ready.Window != hwnd || ready.Pid != pid || ready.Client != client)
                { RefusePlay(slot, index == _sel, "Confirmação expirada", "A janela ou o macro mudou. Recomece o ajuste de câmera."); return false; }
                var guide = _preparationPermit;
                if (macro.ShowGuideBeforePlay && (guide == null || !guide.AfterAlignment || !PreparationCurrent(guide)))
                { CameraNotice("Preparação cancelada", "Prepare e confirme de novo no jogo."); return false; }
                BeginCameraCheck(ready, macro.Camera.Clone(), guide);
                return false;
            }

            int choice = Ask("Ajustar câmera antes de rodar?",
                "Beta para este cenário. O app pode fazer até quatro giros pequenos com o botão direito " +
                "no trecho de piso ensinado. Não fará cliques nem iniciará passos agora. " +
                "Se a foto não confirmar a posição, o macro não rodará. Depois do ajuste, " +
                "inspecione a tela e pressione Rodar de novo dentro do jogo para autorizar os passos.",
                new[] { "Cancelar", "Ajustar câmera" },
                new[] { ButtonRole.Neutral, ButtonRole.Accent });
            if (choice != 1 || !CameraTicketCurrent(now, false) ||
                !CameraHotkeysReady(index)) return false;
            BeginCameraAlign(now, macro.Camera.Clone());
            return false;
        }

        private void BeginCameraAlign(CameraTicket ticket, CameraProfile profile)
        {
            int generation = Interlocked.Increment(ref _cameraGeneration);
            _cameraBusy = true;
            CameraNotice("Ajustando câmera", "Volte ao jogo em até 20 segundos. Não toque em mouse/teclado; emergência cancela. O macro ainda não vai rodar.");
            Func<bool> canceled = delegate { return Volatile.Read(ref _cameraGeneration) != generation; };
            _cameraTask = Task.Run(delegate {
                string why;
                bool okay = false;
                try {
                    if (CameraWaitForFocus(ticket, canceled, out why))
                        okay = CameraVisionController.Align(profile, ticket.Window, canceled, out why);
                }
                catch (Exception ex) { why = ex.Message; }
                TryPost(delegate {
                    _cameraBusy = false;
                    if (canceled()) return;
                    if (!okay || !CameraTicketCurrent(ticket, true))
                    { CameraNotice("Ajuste recusado", why ?? "O jogo, o macro ou o foco mudou."); return; }
                    ticket.Issued = Stopwatch.GetTimestamp();
                    if (_slots[ticket.Index].Macro.ShowGuideBeforePlay)
                    {
                        OpenPreparationGuide(ticket.Index);
                        if (_preparation == null || _preparation.Window != ticket.Window || _preparation.Pid != ticket.Pid)
                        {
                            CloseVisualGuide();
                            CameraNotice("Preparação cancelada", "Não consegui mostrar a preparação no jogo ajustado. Tente de novo.");
                            return;
                        }
                        _preparation.AfterAlignment = true;
                    }
                    _cameraReady = ticket;
                    System.Media.SystemSounds.Asterisk.Play();
                    CameraNotice("Câmera ajustada; confirme", "Confira a tela. Em até 60 segundos, pressione a tecla de Rodar DENTRO do jogo para verificar novamente e começar. Emergência cancela.");
                });
            });
        }

        private void BeginCameraCheck(CameraTicket ticket, CameraProfile profile, ManualPreparationTicket guide)
        {
            int generation = Interlocked.Increment(ref _cameraGeneration);
            _cameraBusy = true;
            CameraNotice("Conferindo câmera", "Comparando duas fotos antes de qualquer passo; não mexa no jogo.");
            Func<bool> canceled = delegate { return Volatile.Read(ref _cameraGeneration) != generation; };
            _cameraTask = Task.Run(delegate {
                string why;
                bool okay;
                try { okay = CameraVisionController.CheckPose(profile, ticket.Window, canceled, out why); }
                catch (Exception ex) { okay = false; why = ex.Message; }
                TryPost(delegate {
                    _cameraBusy = false;
                    if (canceled()) return;
                    if (!okay || !CameraTicketCurrent(ticket, true) || CameraTicketExpired(ticket))
                    { CameraNotice("Câmera não confirmada", why ?? "A janela, o macro ou a posição mudou."); return; }
                    // The manual confirmation and camera check authorize only
                    // this one synchronous start. Both consumers recheck identity.
                    _cameraPermit = ticket;
                    _preparationPermit = guide;
                    try { StartPlaying(ticket.Index); }
                    finally { _cameraPermit = null; _preparationPermit = null; }
                });
            });
        }
    }
}
