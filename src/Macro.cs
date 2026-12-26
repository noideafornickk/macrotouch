using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace MacroTouch
{
    // Kept outside Macro itself so its two root keys cannot be mistaken for
    // the ordinary macro format by a pre-camera MacroTouch installation.
    public sealed class CameraMacroEnvelope
    {
        public int MacroTouchCamera { get; set; }
        public Macro Payload { get; set; }
    }

    // Down and Up only exist for keys (3.4): a key pressed in one step and
    // released in a later one, with other steps happening while it is held.
    public enum StepKind { Tap = 0, Swipe = 1, Hold = 2, Down = 3, Up = 4 }

    // One recorded action and the pause that follows it. Modelling the pause
    // as a property of the action (rather than a separate "wait" step) keeps
    // the editor to one row per thing the user actually did.
    public class Step
    {
        public int Kind { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int X2 { get; set; }
        public int Y2 { get; set; }
        public int DurationMs { get; set; }     // swipe / hold length
        public int DelayAfterMs { get; set; }   // pause before the next step

        // Where the mouse went on the way to this step (screen macros only),
        // as flat triples x, y, ms-since-the-previous-release. Played back
        // the cursor travels instead of jumping. `Drag` is the same for the
        // stretch between press and release of a drag.
        public List<int> Path { get; set; }
        public List<int> Drag { get; set; }

        // A key instead of a click (3.4): the key's virtual-key code, its scan
        // code (| 0x100 when extended) and the name shown for it. KeyVk zero:
        // a click, hold or drag of the mouse.
        public int KeyVk { get; set; }
        public int KeyScan { get; set; }
        public string KeyName { get; set; }

        // The mouse button a click, hold or drag uses: "right", or null for
        // the left one (every step before 3.4).
        public string Button { get; set; }

        // Playback only: the step's place in the macro as the editor shows it
        // (a "Segurar" plays as two, see Player.RunSteps). Never saved.
        [ScriptIgnore]
        public int Source { get; set; }

        // Playback only: for a "Segura", how long the key stays down until its
        // "Solta" (the pauses and steps between), for the on-screen keyboard.
        [ScriptIgnore]
        public int PlannedHoldMs { get; set; }

        [ScriptIgnore]
        public bool IsKey { get { return KeyVk != 0; } }
        [ScriptIgnore]
        public bool IsRight { get { return KeyVk == 0 && Button == "right"; } }

        // A step an older version would play wrong: it reads an unknown kind
        // as a click and ignores the button, so a key or a right click must
        // never reach it (see Macro.ToJson).
        [ScriptIgnore]
        public bool NeedsNewFormat { get { return KeyVk != 0 || Button == "right" || Kind > (int)StepKind.Hold; } }

        // How long a key tap keeps the key down: long enough for a game that
        // looks at its keys once a frame (measured on Roblox, 27/09/2026).
        public const int KeyTapMs = 50;

        [ScriptIgnore]
        public bool HasPath { get { return Path != null && Path.Count >= 3; } }
        [ScriptIgnore]
        public bool HasDrag { get { return Drag != null && Drag.Count >= 3; } }

        // Moves the end of a recorded path to a new click point after the
        // user edits X/Y, bending only the last stretch so the gesture stays.
        public void RetargetPath(int newX, int newY) { if (HasPath) BendTail(Path, newX, newY); }
        public void RetargetDrag(int newX2, int newY2) { if (HasDrag) BendTail(Drag, newX2, newY2); }

        private static void BendTail(List<int> pts, int newX, int newY)
        {
            int n = pts.Count / 3;
            int ox = newX - pts[(n - 1) * 3], oy = newY - pts[(n - 1) * 3 + 1];
            if (ox == 0 && oy == 0) return;
            int t0 = pts[(n - 1) * 3 + 2];
            int tStart = (int)(t0 * 0.7);
            for (int i = 0; i < n; i++)
            {
                int t = pts[i * 3 + 2];
                if (t < tStart) continue;
                double f = t0 > tStart ? (t - tStart) / (double)(t0 - tStart) : 1.0;
                pts[i * 3] += (int)Math.Round(ox * f);
                pts[i * 3 + 1] += (int)Math.Round(oy * f);
            }
        }

        [ScriptIgnore]
        public StepKind KindValue
        {
            get { return (StepKind)Kind; }
            set { Kind = (int)value; }
        }

        public string ActionLabel()
        {
            if (IsKey)
            {
                switch (KindValue)
                {
                    case StepKind.Hold: return "Segurar";
                    case StepKind.Down: return "Segura";
                    case StepKind.Up: return "Solta";
                    default: return "Tecla";
                }
            }
            string label;
            switch (KindValue)
            {
                case StepKind.Swipe: label = "Arrastar"; break;
                case StepKind.Hold: label = "Segurar"; break;
                default: label = "Clique"; break;
            }
            return IsRight ? label + " direito" : label;
        }

        public string PositionLabel()
        {
            if (IsKey) return string.IsNullOrEmpty(KeyName) ? "tecla" : KeyName;
            if (KindValue == StepKind.Swipe)
                return string.Format("({0}, {1}) → ({2}, {3})", X, Y, X2, Y2);
            return string.Format("({0}, {1})", X, Y);
        }

        // Time the action itself occupies, before the pause after it. A key
        // pressed in one step and released in another takes none: what
        // happens while it is held are the pauses and steps in between.
        public int ActionMs()
        {
            if (IsKey)
            {
                if (KindValue == StepKind.Tap) return KeyTapMs;
                return KindValue == StepKind.Hold ? DurationMs : 0;
            }
            return KindValue == StepKind.Tap ? 0 : DurationMs;
        }

        // The same key (the identity playback presses and releases).
        public bool SameKey(Step other)
        {
            return KeyNames.SamePhysicalKey(this, other);
        }

        // "Procurar este botão": the step looks for a picture of its button
        // before clicking and clicks where the button is now. Null for an
        // ordinary step, which clicks where it was recorded.
        public StepFind Find { get; set; }

        [ScriptIgnore]
        public bool HasFind { get { return Find != null; } }

        public Step Clone()
        {
            var c = (Step)MemberwiseClone();
            if (Path != null) c.Path = new List<int>(Path);
            if (Drag != null) c.Drag = new List<int>(Drag);
            if (Find != null) c.Find = Find.Clone();
            return c;
        }
    }

    // The picture a step looks for, and what to do with it. Positions are in
    // the game's drawable area as it was when the picture was cut (RefW ×
    // RefH: the window's client area, or the Android screen), so a window
    // resized since then only scales them.
    public class StepFind
    {
        public string Image { get; set; }    // PNG, base64
        public int X { get; set; }           // where the picture was cut
        public int Y { get; set; }
        public int W { get; set; }
        public int H { get; set; }
        public int RefW { get; set; }        // the drawable area at that moment
        public int RefH { get; set; }
        public int ClickX { get; set; }      // the click, inside the picture
        public int ClickY { get; set; }
        public string Where { get; set; }    // "all": the whole area | "near": around where it was cut
        public int MinScore { get; set; }    // how alike, 0..100, to count as found
        public int WaitMs { get; set; }      // how long to keep looking before giving up
        public string Else { get; set; }     // not found: "skip" | "click" (where recorded) | "stop"

        public StepFind()
        {
            Image = "";
            Where = "all";
            MinScore = ImageFind.DefaultMinScore;
            WaitMs = 3000;
            Else = "skip";
        }

        public StepFind Clone() { return (StepFind)MemberwiseClone(); }

        public const int MinMinScore = 50;
        public const int MaxWaitMs = 60000;

        // Null when there is nothing usable left (no picture, sizes out of
        // range); otherwise every field inside its range. `warn` names what was
        // corrected, for Macro.FlagUnsafe.
        public StepFind Sanitized(out string warn)
        {
            warn = null;
            if (string.IsNullOrEmpty(Image) || Image.Length > ImageFind.MaxImageBase64) { warn = "imagem de busca inválida removida"; return null; }
            if (RefW < ImageFind.MinSide || RefH < ImageFind.MinSide || RefW > Macro.MaxCoordinate || RefH > Macro.MaxCoordinate ||
                W < ImageFind.MinSide || H < ImageFind.MinSide || W > ImageFind.MaxSide || H > ImageFind.MaxSide ||
                W > RefW || H > RefH)
            { warn = "imagem de busca com tamanho inválido removida"; return null; }
            int x = Math.Max(0, Math.Min(RefW - W, X)), y = Math.Max(0, Math.Min(RefH - H, Y));
            if (x != X || y != Y) { X = x; Y = y; warn = "posição da imagem de busca corrigida"; }
            if (ClickX < 0 || ClickX >= W || ClickY < 0 || ClickY >= H) { ClickX = W / 2; ClickY = H / 2; warn = warn ?? "ponto do clique da busca corrigido"; }
            if (Where != "near") Where = "all";
            int score = Math.Max(MinMinScore, Math.Min(99, MinScore <= 0 ? ImageFind.DefaultMinScore : MinScore));
            if (score != MinScore && MinScore > 0) warn = warn ?? "semelhança mínima limitada";
            MinScore = score;
            int wait = Math.Max(0, Math.Min(MaxWaitMs, WaitMs));
            if (wait != WaitMs) warn = warn ?? "tempo de busca limitado";
            WaitMs = wait;
            if (Else != "click" && Else != "stop") Else = "skip";
            return this;
        }
    }

    public class Macro
    {
        // File/input limits are deliberately shared by loading, importing and
        // saving.  A macro is active content (it drives a real pointer), so a
        // hand-edited or received file must not be able to bypass the limits
        // enforced by the editor.
        public const int MaxMacroFileBytes = 8 * 1024 * 1024;
        public const int MaxStepCount = 10000;
        public const int MaxTracePointsPerStep = 5000;
        public const int MaxTotalTracePoints = 100000;
        public const int MaxStepDurationMs = 60000;
        public const int MaxDelayAfterMs = 3600000;
        public const int MinCoordinate = -32768;
        public const int MaxCoordinate = 32767;

        public string Name { get; set; }
        public string Resolution { get; set; }
        public string Target { get; set; }       // "emulator" | "desktop"
        public List<Step> Steps { get; set; }

        // An opt-in PC camera reference. Files with this profile are wrapped
        // in CameraMacroEnvelope, so 3.5.7 and earlier cannot accidentally
        // play their clicks while ignoring the camera requirement.
        public CameraProfile Camera { get; set; }

        // Optional guide only: does not participate in input compatibility,
        // calibration, playback authorization or CameraMacroEnvelope.
        public VisualReference VisualReference { get; set; }

        // Manual preparation belongs to this macro, independently of whether
        // it has a saved photo. Old files omit this and continue to run normally.
        // Flow occurrences do not inherit this interactive preparation policy.
        public bool ShowGuideBeforePlay { get; set; }

        // Local photo cache only. The selected VisualReference is embedded;
        // this id is not needed to play or prepare an exported macro.
        public string FrameRecordingId { get; set; }

        // 3.4: where a macro with a key or a right click keeps its steps in
        // the file, with Steps left empty. A version before 3.4 then reads a
        // macro with nothing to play ("Nada para rodar") instead of turning
        // each key into a left click at (0,0). In memory everything is in
        // Steps; this is only the file's side (see ToJson and Sanitized).
        public List<Step> Actions { get; set; }

        // Desktop coordinate metadata.  Existing files have no such fields
        // and remain in the legacy, absolute-screen mode.  New recordings may
        // opt into "window" (legacy outer frame) or "client" (drawable area)
        // and use this rectangle as the source coordinate space.  Keeping the
        // old value distinct is important: title bars and invisible borders
        // differ between Windows 10/11 and must not shift an existing macro.
        public string CoordinateMode { get; set; } // "screen" | "window" | "client"
        public int WindowLeft { get; set; }
        public int WindowTop { get; set; }
        public int WindowWidth { get; set; }
        public int WindowHeight { get; set; }

        // How to play THIS macro. These used to be app-wide settings; with two
        // macros loaded at once each one needs its own speed and repeat rule.
        public double Speed { get; set; }
        public string LoopMode { get; set; }     // "infinite" | "time"
        public int MaxMinutes { get; set; }

        // For a screen macro: the program it was recorded on. It only runs
        // while that program's window is in front, so a Palworld macro can
        // never click into Roblox by mistake. Empty means "any window", the
        // way it worked before.
        public string AppName { get; set; }      // what people see: "Roblox"
        public string AppProcess { get; set; }   // what is matched: "robloxplayerbeta.exe"
        public string AppExe { get; set; }       // where its icon came from

        // "steps" replays a recording; "autoclick" clicks wherever the mouse
        // is, every IntervalMs, with the chosen button. An auto-clicker has
        // no steps, lives on the real mouse and is bound to a game the same
        // way a screen recording is.
        public string Kind { get; set; }
        public int IntervalMs { get; set; }
        public string Button { get; set; }       // "left" | "right"

        [ScriptIgnore]
        public bool IsAutoClick { get { return Kind == "autoclick"; } }
        // "Nothing here yet": no steps and not an auto-clicker.
        [ScriptIgnore]
        public bool IsEmpty { get { return !IsAutoClick && Steps.Count == 0; } }
        [ScriptIgnore]
        public bool HasContent { get { return !IsEmpty; } }
        [ScriptIgnore]
        public bool RightButton { get { return Button == "right"; } }
        [ScriptIgnore]
        public string ButtonLabel { get { return RightButton ? "botão direito" : "botão esquerdo"; } }
        [ScriptIgnore]
        public string IntervalShort
        {
            get
            {
                return IntervalMs >= 1000
                    ? (IntervalMs / 1000.0).ToString("0.#").Replace('.', ',') + " s"
                    : IntervalMs + " ms";
            }
        }
        [ScriptIgnore]
        public string IntervalLabel { get { return "a cada " + IntervalShort; } }
        // "4 passos" or "autoclique a cada 100 ms": the short description of
        // what this macro is, used wherever a step count used to be.
        [ScriptIgnore]
        public string ContentLabel
        {
            get
            {
                if (IsAutoClick) return IntervalLabel;   // the name already says it is one
                return Steps.Count + (Steps.Count == 1 ? " passo" : " passos");
            }
        }

        public static Macro NewAutoClick()
        {
            return new Macro { Kind = "autoclick", Target = "desktop", IntervalMs = 100, Button = "left", Name = "Autoclique" };
        }

        // Recorded with the mouse's travel: playback follows it. Older
        // recordings have none and keep jumping from point to point.
        [ScriptIgnore]
        public bool HasPaths
        {
            get { foreach (var s in Steps) if (s.HasPath || s.HasDrag) return true; return false; }
        }

        // Some step looks for its button before clicking.
        [ScriptIgnore]
        public bool HasFinds
        {
            get { foreach (var s in Steps) if (s != null && s.HasFind) return true; return false; }
        }

        [ScriptIgnore]
        public bool IsBound { get { return IsDesktop && !string.IsNullOrEmpty(AppProcess); } }
        [ScriptIgnore]
        public string WhereLabel { get { return IsBound ? AppName : TargetLabel; } }

        public Macro()
        {
            Name = "";
            Resolution = "";
            Target = "emulator";
            Steps = new List<Step>();
            CoordinateMode = "screen";
            WindowLeft = 0;
            WindowTop = 0;
            WindowWidth = 0;
            WindowHeight = 0;
            Speed = 1.0;
            LoopMode = "infinite";
            MaxMinutes = 60;
            AppName = "";
            AppProcess = "";
            AppExe = "";
            Kind = "steps";
            IntervalMs = 100;
            Button = "left";
            FrameRecordingId = "";
        }

        [ScriptIgnore]
        public bool IsDesktop { get { return Target == "desktop"; } }
        [ScriptIgnore]
        public string TargetLabel { get { return IsDesktop ? "Tela do PC" : "Emulador"; } }

        [ScriptIgnore]
        public bool HadUnsafeInput { get; private set; }

        [ScriptIgnore]
        public string ValidationWarning { get; private set; }

        [ScriptIgnore]
        public string VisualReferenceWarning { get; private set; }

        // A half-written, hand-edited or received file must not put the app in
        // a state the UI cannot represent or keep an input action unbounded.
        public Macro Sanitized()
        {
            return Sanitized(true);
        }

        // Import boundary: executable paths describe the sender's computer,
        // not the receiver's.  Callers importing a file should use this method
        // (or LoadImported) so even a syntactically local path is discarded.
        public Macro SanitizedForImport()
        {
            return Sanitized(false);
        }

        private Macro Sanitized(bool keepSafeLocalAppExe)
        {
            if (!keepSafeLocalAppExe || !RoundRecordings.IsValidId(FrameRecordingId)) FrameRecordingId = "";
            VisualReferenceWarning = VisualReference == null ? null : VisualReference.InvalidReason();
            if (Steps == null) Steps = new List<Step>();
            // A file written by 3.4+ with keys: its steps are in Actions.
            if (Actions != null)
            {
                if (Actions.Count > 0 && Steps.Count == 0) Steps = Actions;
                Actions = null;
            }
            Name = CleanText(Name, 120);
            Resolution = CleanText(Resolution, 40);
            if (Target != "desktop") Target = "emulator";
            SanitizeCoordinateMetadata();
            if (LoopMode == "count") LoopMode = "time";   // cycle counting was retired
            if (LoopMode != "time") LoopMode = "infinite";
            if (MaxMinutes < 1) MaxMinutes = 60;
            if (MaxMinutes > 525600) { MaxMinutes = 525600; FlagUnsafe("tempo de repetição limitado"); }
            AppName = CleanText(AppName, 120);
            AppProcess = CleanProcessName(AppProcess);
            if (!keepSafeLocalAppExe && !string.IsNullOrEmpty(AppProcess))
            {
                // A received friendly name is not an identity.  Showing it
                // next to a different process name could disguise what will
                // actually be matched during playback.
                var processLabel = Path.GetFileNameWithoutExtension(AppProcess);
                if (!string.Equals(AppName, processLabel, StringComparison.OrdinalIgnoreCase))
                    FlagUnsafe("nome do aplicativo importado corrigido");
                AppName = processLabel;
            }
            string safeExe;
            if (!keepSafeLocalAppExe || !TryNormalizeLocalExecutablePath(AppExe, out safeExe))
            {
                if (!string.IsNullOrEmpty(AppExe)) FlagUnsafe("caminho de aplicativo externo removido");
                AppExe = "";
            }
            else AppExe = safeExe;
            Speed = Settings.SnapSpeed(Speed <= 0 ? 1.0 : Speed);
            if (Kind != "autoclick") Kind = "steps";
            if (IsAutoClick)
            {
                Target = "desktop";
                if (Steps.Count > 0) FlagUnsafe("passos ignorados no autoclique");
                Steps.Clear();
                // An auto-clicker runs until it is stopped; the window offers
                // no time limit for it, so a limit left in an older file would
                // stop it with nowhere to see or change that.
                if (LoopMode == "time") { LoopMode = "infinite"; FlagUnsafe("limite de tempo removido do autoclique: ele roda até parar"); }
            }
            if (IntervalMs < 10) IntervalMs = 100;
            if (IntervalMs > 600000) IntervalMs = 600000;
            if (Button != "right") Button = "left";
            if (!IsAutoClick) SanitizeSteps();
            if (Camera != null)
            {
                string why = Camera.InvalidReason(this);
                if (why != null || Steps.Count == 0)
                    throw new InvalidDataException("Perfil de camera invalido: " + (why ?? "macro sem passos"));
            }
            return this;
        }

        private void SanitizeCoordinateMetadata()
        {
            bool relative = CoordinateMode == "window" || CoordinateMode == "client";
            if (Target != "desktop" || !relative) CoordinateMode = "screen";
            WindowLeft = Clamp(WindowLeft, MinCoordinate, MaxCoordinate);
            WindowTop = Clamp(WindowTop, MinCoordinate, MaxCoordinate);
            if (CoordinateMode == "window" || CoordinateMode == "client")
            {
                if (WindowWidth < 1 || WindowWidth > MaxCoordinate ||
                    WindowHeight < 1 || WindowHeight > MaxCoordinate)
                {
                    CoordinateMode = "screen";
                    WindowWidth = 0;
                    WindowHeight = 0;
                    FlagUnsafe("retângulo da janela inválido; usando coordenadas da tela");
                }
            }
            else
            {
                WindowWidth = 0;
                WindowHeight = 0;
            }
        }

        private void SanitizeSteps()
        {
            var clean = new List<Step>(Math.Min(Steps.Count, MaxStepCount));
            int remainingPoints = MaxTotalTracePoints;
            for (int i = 0; i < Steps.Count && clean.Count < MaxStepCount; i++)
            {
                var s = Steps[i];
                if (s == null) { FlagUnsafe("passo nulo removido"); continue; }

                if (s.KeyVk != 0)
                {
                    if (!SanitizeKeyStep(s)) continue;
                    clean.Add(s);
                    continue;
                }
                if (s.Kind < (int)StepKind.Tap || s.Kind > (int)StepKind.Hold)
                {
                    s.KindValue = StepKind.Tap;
                    FlagUnsafe("tipo de passo inválido convertido em clique");
                }
                if (s.Button == "right" && Target != "desktop") FlagUnsafe("botão direito não vale no emulador");
                s.Button = s.Button == "right" && Target == "desktop" ? "right" : null;
                s.KeyScan = 0;
                s.KeyName = null;
                s.X = ClampCoordinate(s.X);
                s.Y = ClampCoordinate(s.Y);
                s.X2 = ClampCoordinate(s.X2);
                s.Y2 = ClampCoordinate(s.Y2);
                s.DelayAfterMs = ClampTracked(s.DelayAfterMs, 0, MaxDelayAfterMs, "pausa limitada");

                if (s.KindValue == StepKind.Tap)
                {
                    s.X2 = s.X; s.Y2 = s.Y; s.DurationMs = 0; s.Drag = null;
                }
                else
                {
                    s.DurationMs = ClampTracked(s.DurationMs, 50, MaxStepDurationMs, "duração limitada");
                    if (s.KindValue == StepKind.Hold)
                    {
                        s.X2 = s.X; s.Y2 = s.Y; s.Drag = null;
                    }
                }

                s.Path = SanitizeTrace(s.Path, MaxDelayAfterMs, ref remainingPoints);
                if (s.KindValue == StepKind.Swipe)
                    s.Drag = SanitizeTrace(s.Drag, MaxStepDurationMs, ref remainingPoints);
                if (s.Find != null)
                {
                    // Looking for a button is for a click or a hold: a drag
                    // has two ends and no one place to go.
                    if (s.KindValue == StepKind.Swipe) { s.Find = null; FlagUnsafe("busca de botão removida de um arrasto"); }
                    else
                    {
                        string warn;
                        s.Find = s.Find.Sanitized(out warn);
                        if (warn != null) FlagUnsafe(warn);
                    }
                }
                clean.Add(s);
            }
            if (Steps.Count > MaxStepCount) FlagUnsafe("excesso de passos removido");
            Steps = PairKeys(clean);
        }

        // A key step: in range, with a name, and nothing of a click left on it.
        // False: dropped (a key no playback could press).
        private bool SanitizeKeyStep(Step s)
        {
            if (s.KeyVk < 1 || s.KeyVk > 254 || s.KeyScan < 0 || s.KeyScan > 0x1FF)
            {
                FlagUnsafe("tecla inválida removida");
                return false;
            }
            if (s.Kind < (int)StepKind.Tap || s.Kind > (int)StepKind.Up || s.KindValue == StepKind.Swipe)
            {
                s.KindValue = StepKind.Tap;
                FlagUnsafe("tipo de passo de tecla inválido convertido em toque");
            }
            s.KeyName = CleanText(s.KeyName, 24);
            if (s.KeyName.Length == 0) s.KeyName = KeyNames.Name(s.KeyVk, s.KeyScan);
            s.X = s.Y = s.X2 = s.Y2 = 0;
            s.Path = null; s.Drag = null; s.Find = null; s.Button = null;
            s.DelayAfterMs = ClampTracked(s.DelayAfterMs, 0, MaxDelayAfterMs, "pausa limitada");
            if (s.KindValue == StepKind.Hold) s.DurationMs = ClampTracked(s.DurationMs, 50, MaxStepDurationMs, "duração limitada");
            else s.DurationMs = 0;
            return true;
        }

        // Every "Segura" gets its "Solta", in that order, one at a time per
        // key: a "Solta" of a key not held goes; a key held until the end of
        // the macro is released there, so a run never leaves a key down.
        private List<Step> PairKeys(List<Step> steps)
        {
            var open = new List<Step>();
            var paired = new List<Step>(steps.Count);
            foreach (var s in steps)
            {
                if (!s.IsKey || (s.KindValue != StepKind.Down && s.KindValue != StepKind.Up)) { paired.Add(s); continue; }
                int at = open.FindIndex(delegate(Step o) { return o.SameKey(s); });
                if (s.KindValue == StepKind.Down)
                {
                    if (at >= 0) { FlagUnsafe("tecla segurada duas vezes: a segunda saiu"); continue; }
                    open.Add(s);
                    paired.Add(s);
                }
                else
                {
                    if (at < 0) { FlagUnsafe("tecla solta sem estar segurada: saiu"); continue; }
                    open.RemoveAt(at);
                    paired.Add(s);
                }
            }
            for (int i = open.Count - 1; i >= 0; i--)
            {
                if (paired.Count >= MaxStepCount) { paired.Remove(open[i]); FlagUnsafe("tecla segurada sem soltar removida"); continue; }
                paired.Add(new Step { Kind = (int)StepKind.Up, KeyVk = open[i].KeyVk, KeyScan = open[i].KeyScan, KeyName = open[i].KeyName });
                FlagUnsafe("tecla segurada sem soltar: solta no fim");
            }
            return paired;
        }

        // The steps from `index` up to the "Solta" of the key its "Segura"
        // presses (the step's own index when it is not a "Segura").
        public int ReleaseOf(int index)
        {
            if (index < 0 || index >= Steps.Count) return index;
            var down = Steps[index];
            if (down == null || !down.IsKey || down.KindValue != StepKind.Down) return index;
            for (int i = index + 1; i < Steps.Count; i++)
                if (Steps[i] != null && Steps[i].KindValue == StepKind.Up && Steps[i].SameKey(down)) return i;
            return index;
        }

        // The "Segura" a "Solta" belongs to (the step's own index otherwise).
        public int PressOf(int index)
        {
            if (index < 0 || index >= Steps.Count) return index;
            var up = Steps[index];
            if (up == null || !up.IsKey || up.KindValue != StepKind.Up) return index;
            for (int i = index - 1; i >= 0; i--)
                if (Steps[i] != null && Steps[i].KindValue == StepKind.Down && Steps[i].SameKey(up)) return i;
            return index;
        }

        // For each step, the index of the other half of its key pair (the
        // "Solta" of a "Segura" and back), or -1.
        public static int[] Pairs(IList<Step> steps)
        {
            int n = steps == null ? 0 : steps.Count;
            var pair = new int[n];
            for (int i = 0; i < n; i++) pair[i] = -1;
            for (int i = 0; i < n; i++)
            {
                var d = steps[i];
                if (d == null || !d.IsKey || d.KindValue != StepKind.Down || pair[i] >= 0) continue;
                for (int j = i + 1; j < n; j++)
                {
                    var u = steps[j];
                    if (u == null || u.KindValue != StepKind.Up || !u.SameKey(d) || pair[j] >= 0) continue;
                    pair[i] = j;
                    pair[j] = i;
                    break;
                }
            }
            return pair;
        }

        // When each step starts in one cycle as recorded (speed 1), and the
        // whole cycle: each step's action, then its pause.
        public static long[] StartTimes(IList<Step> steps, out long total)
        {
            int n = steps == null ? 0 : steps.Count;
            var at = new long[n];
            long t = 0;
            for (int i = 0; i < n; i++)
            {
                at[i] = t;
                var s = steps[i];
                if (s == null) continue;
                t += Math.Max(0, s.ActionMs()) + Math.Max(0, s.DelayAfterMs);
            }
            total = t;
            return at;
        }

        [ScriptIgnore]
        public bool HasKeys
        {
            get { foreach (var s in Steps) if (s != null && s.IsKey) return true; return false; }
        }

        [ScriptIgnore]
        public bool NeedsNewFormat
        {
            get { foreach (var s in Steps) if (s != null && s.NeedsNewFormat) return true; return false; }
        }

        // The file's text. A macro with a key or a right click writes its
        // steps under Actions and an empty Steps (see Actions).
        public string ToJson()
        {
            var ser = NewSerializer();
            if (Camera != null)
            {
                string why = Camera.InvalidReason(this);
                if (why != null || Steps == null || Steps.Count == 0)
                    throw new InvalidDataException("Perfil de camera invalido: " + (why ?? "macro sem passos"));
                return ser.Serialize(new CameraMacroEnvelope { MacroTouchCamera = 1, Payload = this });
            }
            if (!NeedsNewFormat) return ser.Serialize(this);
            var steps = Steps;
            var actions = Actions;
            try
            {
                Actions = steps;
                Steps = new List<Step>();
                return ser.Serialize(this);
            }
            finally
            {
                Steps = steps;
                Actions = actions;
            }
        }

        private List<int> SanitizeTrace(List<int> trace, int maxTime, ref int remainingPoints)
        {
            if (trace == null || trace.Count < 3 || remainingPoints <= 0)
            {
                if (trace != null && trace.Count > 0) FlagUnsafe("trajeto inválido removido");
                return null;
            }

            int sourcePoints = trace.Count / 3;
            int points = Math.Min(sourcePoints, Math.Min(MaxTracePointsPerStep, remainingPoints));
            if (trace.Count % 3 != 0 || points != sourcePoints) FlagUnsafe("trajeto truncado");
            if (points <= 0) return null;

            var clean = new List<int>(points * 3);
            int lastTime = 0;
            for (int i = 0; i < points; i++)
            {
                int x = ClampCoordinate(trace[i * 3]);
                int y = ClampCoordinate(trace[i * 3 + 1]);
                int time = Clamp(trace[i * 3 + 2], 0, maxTime);
                if (time < lastTime) { time = lastTime; FlagUnsafe("tempo de trajeto reordenado"); }
                if (x != trace[i * 3] || y != trace[i * 3 + 1] || time != trace[i * 3 + 2])
                    FlagUnsafe("valor de trajeto limitado");
                clean.Add(x); clean.Add(y); clean.Add(time);
                lastTime = time;
            }
            remainingPoints -= points;
            return clean;
        }

        private int ClampCoordinate(int value)
        {
            int clean = Clamp(value, Target == "emulator" ? 0 : MinCoordinate, MaxCoordinate);
            if (clean != value) FlagUnsafe("coordenada limitada");
            return clean;
        }

        private int ClampTracked(int value, int min, int max, string warning)
        {
            int clean = Clamp(value, min, max);
            if (clean != value) FlagUnsafe(warning);
            return clean;
        }

        private static int Clamp(int value, int min, int max)
        {
            return value < min ? min : value > max ? max : value;
        }

        private void FlagUnsafe(string warning)
        {
            HadUnsafeInput = true;
            if (string.IsNullOrEmpty(ValidationWarning)) ValidationWarning = warning;
        }

        private static string CleanText(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value)) return "";
            var sb = new StringBuilder(Math.Min(value.Length, maxLength));
            foreach (char c in value)
            {
                var category = CharUnicodeInfo.GetUnicodeCategory(c);
                if (char.IsControl(c) || category == UnicodeCategory.Format) continue;
                sb.Append(c);
                if (sb.Length >= maxLength) break;
            }
            return sb.ToString().Trim();
        }

        private static string CleanProcessName(string value)
        {
            var clean = CleanText(value, 128).Trim().ToLowerInvariant();
            if (clean.Length == 0 || clean.IndexOfAny(new[] { '\\', '/', ':' }) >= 0) return "";
            try
            {
                if (!string.Equals(Path.GetFileName(clean), clean, StringComparison.Ordinal) ||
                    !string.Equals(Path.GetExtension(clean), ".exe", StringComparison.OrdinalIgnoreCase)) return "";
            }
            catch { return ""; }
            return clean;
        }

        // Does not touch the filesystem: in particular, it never probes a UNC
        // path merely to decide whether that path is safe.
        public static bool TryNormalizeLocalExecutablePath(string value, out string normalized)
        {
            normalized = "";
            if (string.IsNullOrWhiteSpace(value)) return true;
            var path = value.Trim();
            if (path.Length > 1024 || path.StartsWith(@"\\", StringComparison.Ordinal) ||
                path.StartsWith("//", StringComparison.Ordinal) || path.IndexOf('\0') >= 0) return false;
            if (path.Length < 3 || !char.IsLetter(path[0]) || path[1] != ':' ||
                (path[2] != '\\' && path[2] != '/')) return false;
            if (path.IndexOf(':', 2) >= 0) return false; // alternate data stream / device syntax
            try
            {
                var full = Path.GetFullPath(path);
                if (full.Length > 1024 || !string.Equals(Path.GetExtension(full), ".exe", StringComparison.OrdinalIgnoreCase))
                    return false;
                if (ContainsReservedDeviceSegment(full)) return false;
                normalized = full;
                return true;
            }
            catch { return false; }
        }

        private static bool ContainsReservedDeviceSegment(string path)
        {
            string[] reserved =
            {
                "CON", "PRN", "AUX", "NUL", "CLOCK$",
                "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
                "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
            };
            var parts = path.Substring(3).Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var part in parts)
            {
                var baseName = part.TrimEnd(' ', '.');
                int dot = baseName.IndexOf('.');
                if (dot >= 0) baseName = baseName.Substring(0, dot);
                baseName = baseName.TrimEnd(' ', '.');
                foreach (var name in reserved)
                    if (string.Equals(baseName, name, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        // Version of the local file this working copy came from. Never a
        // serialized field: an imported macro cannot choose its own version.
        private string _sourcePath, _sourceVersion;

        // Rehearsal evidence follows the actual commands, not the name,
        // gallery link or optional guide. Reuse the expensive normalization
        // only for identical file contents (even when dates are preserved).
        private static readonly Dictionary<string, string> ExecutionVersions = new Dictionary<string, string>();

        internal string ExecutionVersion()
        {
            return ContentVersion(JsonCanon.Of(NewSerializer(), new
            {
                Target, Kind, Speed, Steps, Resolution, AppProcess, CoordinateMode,
                WindowLeft, WindowTop, WindowWidth, WindowHeight, Camera
            }));
        }

        internal static string StoredExecutionVersion(string file)
        {
            try
            {
                string path = FlowLibrary.MacroPath(file);
                if (path == null) return null;
                string json = ReadLimitedUtf8(path, false);
                string key = ContentVersion(json), version;
                lock (ExecutionVersions)
                    if (ExecutionVersions.TryGetValue(key, out version)) return version;
                var m = ParseExisting(json, true);
                if (m == null || m.IsEmpty) return null;
                version = m.ExecutionVersion();
                lock (ExecutionVersions)
                {
                    if (ExecutionVersions.Count >= 128) ExecutionVersions.Clear();
                    ExecutionVersions[key] = version;
                }
                return version;
            }
            catch { return null; } // unknown content cannot substantiate a badge
        }

        private static string ContentVersion(string json)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(json)));
        }

        internal void InheritSource(Macro from)
        {
            _sourcePath = from._sourcePath;
            _sourceVersion = from._sourceVersion;
        }

        // Load keeps the actual backup as the source until an explicit copy
        // has been saved. Never authorize editing it under the missing name.
        internal bool IsRecovered
        {
            get { return _sourcePath != null && _sourcePath.EndsWith(".recovery.bak", StringComparison.OrdinalIgnoreCase); }
        }

        internal const string RecoveryHint = "Abri o backup do macro. Use Salvar cópia para editar ou rodar sem alterar o backup.";

        internal bool MatchesFile(string path, bool retry = true)
        {
            return _sourceVersion != null &&
                string.Equals(_sourcePath, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase) &&
                _sourceVersion == ContentVersion(ReadLimitedUtf8(path, retry));
        }

        internal bool SourceChanged(Macro loaded)
        {
            return _sourceVersion != null && (loaded == null || loaded._sourceVersion != _sourceVersion ||
                !string.Equals(_sourcePath, loaded._sourcePath, StringComparison.OrdinalIgnoreCase));
        }

        internal void CheckSource(string path, bool retry = true)
        {
            if (_sourceVersion == null || string.IsNullOrEmpty(path)) return;
            if (IsRecovered) throw new InvalidDataException(RecoveryHint);
            if (!MatchesFile(path, retry))
                throw new InvalidDataException("O arquivo do macro mudou. Abra o macro novamente ou salve uma cópia para manter suas alterações.");
        }

        public Macro Clone()
        {
            var ser = NewSerializer();
            var copy = ser.Deserialize<Macro>(ser.Serialize(this)).Sanitized();
            copy.InheritSource(this);
            return copy;
        }

        // Wall-clock length of one cycle at a given speed. Speed scales the
        // pauses only; the actions themselves take what they take. A pause
        // with a key held keeps its time too: a walk is not made shorter.
        public int CycleMs(double speed)
        {
            double total = 0;
            var exact = ExactPauses();
            for (int i = 0; i < Steps.Count; i++)
            {
                var s = Steps[i];
                if (s == null) continue;
                total += s.ActionMs() + (exact[i] ? s.DelayAfterMs : s.DelayAfterMs / Math.Max(0.1, speed));
                if (total >= int.MaxValue) return int.MaxValue;
            }
            return (int)Math.Min(int.MaxValue, Math.Max(0, Math.Round(total)));
        }

        // For each step: whether a key is held during the pause after it, so
        // the pause keeps its recorded time at any speed and without jitter.
        public bool[] ExactPauses()
        {
            return ExactPauses(Steps);
        }

        public static bool[] ExactPauses(IList<Step> steps)
        {
            var exact = new bool[steps == null ? 0 : steps.Count];
            var held = new List<Step>();
            for (int i = 0; i < exact.Length; i++)
            {
                var s = steps[i];
                if (s != null && s.IsKey)
                {
                    if (s.KindValue == StepKind.Down) { if (!held.Exists(s.SameKey)) held.Add(s); }
                    else if (s.KindValue == StepKind.Up) held.RemoveAll(s.SameKey);
                }
                exact[i] = held.Count > 0;
            }
            return exact;
        }

        // Written to a temporary file and swapped in, so a crash or a full
        // disk mid-write leaves the old recording whole instead of half a
        // file. Losing macros to a bad save is what soured TinyTask.
        public void Save(string path)
        {
            SaveCore(path, false, false);
        }

        internal void SaveNew(string path)
        {
            SaveCore(path, true, false);
        }

        internal void SaveEdited(string path)
        {
            SaveCore(path, false, true);
        }

        private void SaveCore(string path, bool createOnly, bool edited)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Caminho de macro vazio.", "path");
            Sanitized();
            var json = ToJson();
            if (Encoding.UTF8.GetByteCount(json) > MaxMacroFileBytes)
                throw new InvalidDataException("O macro ultrapassa o limite de tamanho.");
            string version = ContentVersion(json);

            path = Path.GetFullPath(path);
            if (IsRecovered && string.Equals(_sourcePath, path, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(RecoveryHint);
            var dir = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                throw new DirectoryNotFoundException("A pasta do macro não existe.");

            var token = Guid.NewGuid().ToString("N");
            var tmp = path + "." + token + ".tmp";
            var backup = path + "." + token + ".recovery.bak";
            bool tempExists = false;
            try
            {
                WriteDurably(tmp, json);
                tempExists = true;
                if (createOnly || !File.Exists(path))
                {
                    if (edited) CheckSource(path);
                    FileRetry.Run(delegate { File.Move(tmp, path); });
                    tempExists = false;
                    _sourcePath = path;
                    _sourceVersion = version;
                    return;
                }

                try
                {
                    // Held for a moment (an antivirus, OneDrive): tried again
                    // before the save is called failed. Each try is whole: the
                    // old file stays until one of them swaps the new one in.
                    FileRetry.Run(delegate
                    {
                        // The outer retry already covers both the read and the swap.
                        if (edited) CheckSource(path, false);
                        File.Replace(tmp, path, backup, true);
                    });
                    tempExists = false;
                    _sourcePath = path;
                    _sourceVersion = version;
                    TryDelete(backup); // the replacement is now the durable copy
                    return;
                }
                catch (PlatformNotSupportedException) { }
                catch (NotSupportedException) { }

                // An IOException commonly means the destination is locked,
                // full or otherwise unhealthy.  It deliberately propagates:
                // trying the two-rename fallback in that state would turn a
                // harmless failed save into a window without the main file.
                // Only runtimes that explicitly do not support Replace reach
                // this compatibility fallback.

                if (edited) CheckSource(path);
                File.Move(path, backup);
                try
                {
                    File.Move(tmp, path);
                    tempExists = false;
                    _sourcePath = path;
                    _sourceVersion = version;
                }
                catch
                {
                    try
                    {
                        if (!File.Exists(path) && File.Exists(backup)) File.Move(backup, path);
                    }
                    catch { }
                    throw;
                }
                TryDelete(backup);
            }
            finally
            {
                if (tempExists) TryDelete(tmp);
            }
        }

        // Reads the current format, and also the file the PowerShell version
        // wrote ({"res":..,"steps":[{"tap":[x,y]},{"wait":ms},..]}) so nobody
        // loses a recording to the upgrade.
        public static Macro Load(string path)
        {
            return LoadCore(path, true);
        }

        public static Macro LoadImported(string path)
        {
            return LoadCore(path, false);
        }

        // A macro received as text (inside an exported flow): the same
        // import rules as a received file. Null for anything that is not one.
        public static Macro ParseImported(string json)
        {
            if (string.IsNullOrWhiteSpace(json) || Encoding.UTF8.GetByteCount(json) > MaxMacroFileBytes) return null;
            try
            {
                var ser = NewSerializer();
                var root = ser.DeserializeObject(json) as Dictionary<string, object>;
                return ReadCurrent(json, ser, root, false);
            }
            catch { return null; }
        }

        private static Macro LoadCore(string path, bool keepSafeLocalAppExe)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            path = Path.GetFullPath(path);
            if (!File.Exists(path))
            {
                // A crash can happen between the two fallback renames.  Such a
                // backup is already a complete old macro.  Read it in place so
                // recovery never deletes or overwrites the sole valid copy.
                foreach (var recovery in RecoveryCandidates(path))
                {
                    try
                    {
                        var recovered = LoadExisting(recovery, keepSafeLocalAppExe);
                        if (recovered != null) return recovered;
                    }
                    catch (InvalidDataException) { }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    catch (ArgumentException) { }
                    catch (InvalidOperationException) { }
                    catch (FormatException) { }
                    catch (OverflowException) { }
                }
                return null;
            }
            return LoadExisting(path, keepSafeLocalAppExe);
        }

        private static Macro LoadExisting(string path, bool keepSafeLocalAppExe)
        {
            var json = ReadLimitedUtf8(path);
            if (string.IsNullOrWhiteSpace(json)) return null;
            var macro = ParseExisting(json, keepSafeLocalAppExe);
            if (macro != null && keepSafeLocalAppExe)
            {
                macro._sourcePath = path;
                macro._sourceVersion = ContentVersion(json);
            }
            return macro;
        }

        private static Macro ParseExisting(string json, bool keepSafeLocalAppExe)
        {
            var ser = NewSerializer();
            var root = ser.DeserializeObject(json) as Dictionary<string, object>;
            if (root == null) return null;

            if (root.ContainsKey("MacroTouchCamera") || root.ContainsKey("Payload") || HasDirectCamera(root))
                return ReadCurrent(json, ser, root, keepSafeLocalAppExe);

            if (root.ContainsKey("Steps"))
            {
                var macro = ser.Deserialize<Macro>(json);
                return macro == null ? null : (keepSafeLocalAppExe ? macro.Sanitized() : macro.SanitizedForImport());
            }

            if (root.ContainsKey("steps"))
            {
                var legacy = LoadLegacy(root);
                return keepSafeLocalAppExe ? legacy.Sanitized() : legacy.SanitizedForImport();
            }
            return null;
        }

        // A camera macro is an atomic envelope with no root Steps/Actions.
        // 3.5.7's loader requires root Steps (or legacy "steps"), so it sees
        // this as unreadable rather than silently running without alignment.
        // A corrupt/unknown envelope never falls back to the ordinary parser.
        private static Macro ReadCurrent(string json, JavaScriptSerializer ser,
                                         Dictionary<string, object> root, bool keepSafeLocalAppExe)
        {
            if (root == null) return null;
            if (root.ContainsKey("MacroTouchCamera") || root.ContainsKey("Payload"))
            {
                object marker;
                if (root.Count != 2 || !root.TryGetValue("MacroTouchCamera", out marker) ||
                    !(marker is int) || (int)marker != 1 || !root.ContainsKey("Payload")) return null;
                CameraMacroEnvelope envelope;
                try { envelope = ser.Deserialize<CameraMacroEnvelope>(json); }
                catch { return null; }
                var macro = envelope == null ? null : envelope.Payload;
                if (macro == null || macro.Camera == null || macro.Steps == null || macro.Steps.Count == 0 ||
                    (macro.Actions != null && macro.Actions.Count > 0) ||
                    macro.Camera.InvalidReason(macro) != null) return null;
                try
                {
                    string stepsBefore = JsonCanon.Of(ser, macro.Steps);
                    macro = keepSafeLocalAppExe ? macro.Sanitized() : macro.SanitizedForImport();
                    // A malformed received step must not silently become a
                    // different click/key while retaining its camera badge.
                    return macro.Camera.InvalidReason(macro) == null &&
                           stepsBefore == JsonCanon.Of(ser, macro.Steps) ? macro : null;
                }
                catch (InvalidDataException) { return null; }
            }
            if (HasDirectCamera(root)) return null;
            if (!root.ContainsKey("Steps")) return null;
            var ordinary = ser.Deserialize<Macro>(json);
            return ordinary == null ? null : (keepSafeLocalAppExe ? ordinary.Sanitized() : ordinary.SanitizedForImport());
        }

        private static bool HasDirectCamera(Dictionary<string, object> root)
        {
            object value;
            return root != null && root.TryGetValue("Camera", out value) && value != null;
        }

        private static IEnumerable<string> RecoveryCandidates(string path)
        {
            var matches = new List<KeyValuePair<DateTime, string>>();
            var dir = Path.GetDirectoryName(path);
            var file = Path.GetFileName(path);
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(file) || !Directory.Exists(dir))
                return new string[0];

            const string suffix = ".recovery.bak";
            string prefix = file + ".";
            try
            {
                foreach (var candidate in Directory.EnumerateFiles(dir, "*" + suffix, SearchOption.TopDirectoryOnly))
                {
                    var name = Path.GetFileName(candidate);
                    if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                        !name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
                    var token = name.Substring(prefix.Length, name.Length - prefix.Length - suffix.Length);
                    if (!IsSaveToken(token)) continue;
                    try
                    {
                        if (MacroLibrary.IsRedirecting(candidate)) continue;   // links only; sync placeholders are fine
                        matches.Add(new KeyValuePair<DateTime, string>(File.GetLastWriteTimeUtc(candidate), candidate));
                    }
                    catch { }
                }
            }
            catch { }
            matches.Sort(delegate(KeyValuePair<DateTime, string> a, KeyValuePair<DateTime, string> b)
            {
                return b.Key.CompareTo(a.Key);
            });
            var result = new List<string>(Math.Min(matches.Count, 32));
            for (int i = 0; i < matches.Count && i < 32; i++) result.Add(matches[i].Value);
            return result;
        }

        private static bool IsSaveToken(string value)
        {
            if (value == null || value.Length != 32) return false;
            foreach (char c in value)
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            return true;
        }

        private static Macro LoadLegacy(Dictionary<string, object> root)
        {
            var m = new Macro();
            object res;
            if (root.TryGetValue("res", out res) && res != null) m.Resolution = res.ToString();

            var items = root["steps"] as IEnumerable;
            if (items == null) return m;

            Step last = null;
            foreach (var item in items)
            {
                if (m.Steps.Count >= MaxStepCount) break;
                var d = item as Dictionary<string, object>;
                if (d == null) continue;

                object tap;
                if (d.TryGetValue("tap", out tap) && tap is IEnumerable)
                {
                    var coords = new List<int>();
                    foreach (var c in (IEnumerable)tap)
                    {
                        int coordinate;
                        if (!TryLegacyInt(c, out coordinate)) { coords.Clear(); break; }
                        coords.Add(coordinate);
                        if (coords.Count == 2) break;
                    }
                    if (coords.Count >= 2)
                    {
                        last = new Step { KindValue = StepKind.Tap, X = coords[0], Y = coords[1], X2 = coords[0], Y2 = coords[1] };
                        m.Steps.Add(last);
                    }
                    continue;
                }

                object wait;
                if (d.TryGetValue("wait", out wait) && last != null)
                {
                    int milliseconds;
                    if (TryLegacyInt(wait, out milliseconds))
                    {
                        long combined = (long)last.DelayAfterMs + milliseconds;
                        last.DelayAfterMs = (int)Math.Max(0L, Math.Min(MaxDelayAfterMs, combined));
                    }
                }
            }
            return m;
        }

        private static bool TryLegacyInt(object value, out int result)
        {
            result = 0;
            try
            {
                long converted = Convert.ToInt64(value, CultureInfo.InvariantCulture);
                if (converted < int.MinValue || converted > int.MaxValue) return false;
                result = (int)converted;
                return true;
            }
            catch { return false; }
        }

        private static JavaScriptSerializer NewSerializer()
        {
            return new JavaScriptSerializer { MaxJsonLength = MaxMacroFileBytes, RecursionLimit = 100 };
        }

        private static string ReadLimitedUtf8(string path, bool retry = true)
        {
            // Held for a moment (an antivirus, OneDrive): opened on a later try,
            // like the saves and moves (FileRetry).
            FileStream opened = null;
            Action open = delegate { opened = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read); };
            if (retry) FileRetry.Run(open);
            else open();
            using (var fs = opened)
            {
                if (fs.Length > MaxMacroFileBytes)
                    throw new InvalidDataException("O arquivo de macro ultrapassa o limite de tamanho.");
                using (var reader = new StreamReader(fs, new UTF8Encoding(false, true), true))
                {
                    var sb = new StringBuilder((int)Math.Min(fs.Length, 65536));
                    var buffer = new char[8192];
                    int read;
                    while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        if (sb.Length + read > MaxMacroFileBytes)
                            throw new InvalidDataException("O arquivo de macro ultrapassa o limite de tamanho.");
                        sb.Append(buffer, 0, read);
                    }
                    return sb.ToString();
                }
            }
        }

        private static void WriteDurably(string path, string text)
        {
            using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096,
                                            FileOptions.WriteThrough))
            using (var writer = new StreamWriter(fs, new UTF8Encoding(false)))
            {
                writer.Write(text);
                writer.Flush();
                fs.Flush(true);
            }
        }

        private static void TryDelete(string path)
        {
            try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); }
            catch { }
        }
    }
}
