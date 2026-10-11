using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.2: running a flow in a slot. The main macro is checked exactly as a
    // macro alone is (its game, its window's shape, the emergency key), and
    // every answer (a macro or clicks) is mapped onto the same window; one
    // health check guards them all.
    public partial class MainForm
    {
        private void StartFlow(int index, bool shapeAdjusted, EmuProbe probe)
        {
            try { StartFlowCore(index, shapeAdjusted, probe); }
            catch (Exception ex)
            {
                if (_flowSession == null || index != _flowSessionIndex) throw;
                AbortFlowStart(index, ex);
            }
        }

        private void StartFlowCore(int index, bool shapeAdjusted, EmuProbe probe)
        {
            var slot = _slots[index];
            bool mine = index == _sel;
            // A rehearsal asked for this slot (kept across the emulator's probe
            // and the offer to fit the window; dropped when the start is refused).
            var rehearsal = PendingRehearsalFor(index);
            // Asked for another flow (the slot changed meanwhile): not this run's.
            if (rehearsal != null && !string.Equals(rehearsal.FlowPath, slot.FlowPath, StringComparison.OrdinalIgnoreCase))
            {
                DropPendingRehearsal(index);
                rehearsal = null;
            }
            // 3.3: a recording asked for this slot, the same way.
            var take = PendingTakeFor(index);
            if (take != null && !string.Equals(take.FlowPath, slot.FlowPath, StringComparison.OrdinalIgnoreCase))
            {
                DropPendingRehearsal(index);
                take = null;
            }
            bool mainPlays = take != null ? take.MainPlays : rehearsal == null || rehearsal.MainPlays;
            string why = RefreshSlotFlow(slot);
            if (why != null) { DropPendingRehearsal(index); RefusePlay(slot, mine, "Fluxo indisponível", why); return; }
            var flow = slot.Flow;
            var macro = slot.Macro;
            // The camera beta certifies only one standalone macro's starting
            // pose. A flow can enter a branch after the character moved, so
            // it must not silently play a camera-bound main/branch unchecked.
            if (macro.Camera != null)
            {
                RefusePlay(slot, mine, "Câmera beta fora de Fluxos",
                    "Use este perfil num macro individual. Fluxos exigem calibração por caixa.");
                return;
            }
            string conflict;
            if (!CanUseInSlot(index, macro, slot.Path, out conflict)) { DropPendingRehearsal(index); RefusePlay(slot, mine, "Combinação incompatível", conflict); return; }
            if (!IsFlowSession(slot) && !TwoSlots && macro.IsDesktop != Desktop)
            {
                DropPendingRehearsal(index);
                RefusePlay(slot, mine, "Fluxo de outro modo", "O macro principal deste fluxo é do " + macro.TargetLabel + ". Troque em \"Modo\".");
                return;
            }

            // What the flow will watch: reactions with a picture and something
            // to do (in every node). The rest is left out, and said.
            int left = 0, behind = 0;

            var run = new FlowRun
            {
                MainName = macro.Name,
                MainSpeed = macro.Speed,
                CheckEveryMs = macro.IsDesktop ? 300 : 900,
                Rehearsal = rehearsal
            };

            Func<bool> healthy;
            Action recovered = null;
            string pausedMessage;
            int healthInterval;
            IGameView view;
            Func<Rectangle> gameArea;       // where the game's picture is on the screen now (the rehearsal draws there)
            Adb pinned = null;
            int pinPort = 0, pinPid = 0;
            string runInstance = null;

            if (macro.IsDesktop)
            {
                if (_hotkeys == null || !_hotkeys.IsOn(HotkeyManager.IdRecord))
                {
                    DropPendingRehearsal(index);
                    RefusePlay(slot, mine, "Tecla de emergência indisponível",
                        "Escolha uma tecla de Gravar livre em Configurações antes de controlar o mouse.");
                    return;
                }
                if (!macro.IsBound || macro.CoordinateMode != "client")
                {
                    DropPendingRehearsal(index);
                    RefusePlay(slot, mine, "Macro antigo no fluxo",
                        "O " + macro.Name + " foi gravado sem estar preso à área do jogo (posições da tela). Regrave-o para usá-lo num fluxo.");
                    return;
                }
                if (!AppIsRunning(macro))
                {
                    DropPendingRehearsal(index);
                    RefusePlay(slot, mine, "Abra o " + macro.AppName, "Este fluxo roda no " + macro.AppName + ", e ele não está aberto.");
                    return;
                }
                IntPtr targetWindow;
                Rectangle outer;
                if (!TryResolveTargetWindow(macro, out targetWindow, out outer))
                {
                    DropPendingRehearsal(index);
                    RefusePlay(slot, mine, "Escolha a janela do jogo", "Há mais de uma janela possível. Deixe o jogo na frente e use a tecla de rodar.");
                    return;
                }
                Rectangle locked;
                if (!TryCoordinateRectangle(targetWindow, "client", out locked))
                {
                    DropPendingRehearsal(index);
                    RefusePlay(slot, mine, "Janela indisponível", "Não consegui medir a área segura da janela. Restaure o jogo e tente novamente.");
                    return;
                }
                var recorded = new Rectangle(macro.WindowLeft, macro.WindowTop, macro.WindowWidth, macro.WindowHeight);
                if (!StepsFitRectangle(macro.Steps, recorded))
                {
                    DropPendingRehearsal(index);
                    RefusePlay(slot, mine, "Passo fora da janela gravada", "Algum passo do " + macro.Name + " está fora da área gravada. Corrija em Passos.");
                    return;
                }
                if (!WindowGeometry.CanMap(WindowGeometry.Classify(recorded, locked)))
                {
                    if (!shapeAdjusted && mine && OfferToFitWindow(macro, targetWindow, recorded, locked))
                    {
                        StartPlaying(index, true);
                        return;
                    }
                    DropPendingRehearsal(index);
                    RefusePlay(slot, mine, "Janela noutra forma",
                        "Gravado com a janela em " + recorded.Width + "×" + recorded.Height + "; agora ela está " +
                        locked.Width + "×" + locked.Height + ". Devolva essa forma à janela ou regrave.");
                    return;
                }

                var desktopInput = new DesktopInput();
                desktopInput.SetTargetWindow(targetWindow);
                var mapped = new List<WindowMappedInput>();
                var mainSteps = new List<Step>();
                foreach (var s in macro.Steps) mainSteps.Add(s.Clone());
                RemoveUnsafeTracePoints(mainSteps, recorded);
                var mainInput = new WindowMappedInput(desktopInput, recorded, locked);
                mapped.Add(mainInput);
                run.Main = mainPlays ? mainSteps : null;
                run.MainInput = mainInput;

                string refusal;
                if (!BuildRunTree(run, flow, macro, mainPlays, locked, desktopInput, null, Size.Empty, mapped, out left, out behind, out refusal))
                {
                    DropPendingRehearsal(index);
                    RefusePlay(slot, mine, "Reação com problema", refusal, run.RefusedAt);
                    return;
                }

                IntPtr runWindow = targetWindow;
                Rectangle accepted = locked;
                Rectangle pending = Rectangle.Empty;
                int pendingSamples = 0;
                long pendingSince = 0;
                bool changedWhilePressed = false;
                healthy = delegate
                {
                    if (TargetGone(runWindow, Native.IsWindow))
                    {
                        StopForGoneTarget(slot, desktopInput);
                        return false;
                    }
                    var fg = Foreground();
                    if (fg == IntPtr.Zero) { slot.PauseWhy = "Pausado: " + macro.AppName + " saiu da frente"; return false; }
                    var root = Native.GetAncestor(fg, Native.GA_ROOT);
                    if (root == IntPtr.Zero) root = fg;
                    if (!WindowMatches(macro, root)) { slot.PauseWhy = "Pausado: " + macro.AppName + " saiu da frente"; return false; }
                    if (root != runWindow) { slot.PauseWhy = "Pausado: outra janela do " + macro.AppName; return false; }
                    if (changedWhilePressed) return false;
                    Rectangle current;
                    if (!TryCoordinateRectangle(root, "client", out current)) { slot.PauseWhy = "Pausado: " + macro.AppName + " minimizado"; return false; }
                    if (!WindowGeometry.CanMap(WindowGeometry.Classify(recorded, current))) { slot.PauseWhy = "Pausado: proporção mudou"; return false; }
                    if (current == accepted) { pending = Rectangle.Empty; pendingSamples = 0; }
                    else
                    {
                        if (desktopInput.ButtonDown)
                        {
                            changedWhilePressed = true;
                            slot.StopReason = "Janela mudou durante a ação";
                            slot.StopInfo = "Soltei o mouse e parei para não repetir um clique ou arrasto pela metade. Confira a janela e rode novamente.";
                            desktopInput.Cancel();
                            slot.Player.Stop();
                            return false;
                        }
                        long nowTicks = Stopwatch.GetTimestamp();
                        slot.PauseWhy = "Pausado: janela se ajustando";
                        if (current != pending) { pending = current; pendingSamples = 1; pendingSince = nowTicks; return false; }
                        pendingSamples++;
                        double stableMs = (nowTicks - pendingSince) * 1000.0 / Stopwatch.Frequency;
                        if (pendingSamples < 2 || stableMs < 150.0) return false;
                        foreach (var m in mapped) if (!m.SetCurrentBounds(current)) return false;
                        accepted = current;
                        pending = Rectangle.Empty;
                        pendingSamples = 0;
                    }
                    slot.PauseWhy = "";
                    return true;
                };
                pausedMessage = "Pausado: " + macro.AppName + " saiu da frente";
                healthInterval = 0;
                slot.TargetWindow = targetWindow;
                view = GameViewForTests != null ? GameViewForTests(macro) : new DesktopGameView(delegate { return runWindow; });
                gameArea = delegate
                {
                    WindowGeometrySnapshot g;
                    return WindowGeometry.TryCapture(runWindow, out g) ? g.ClientBounds : Rectangle.Empty;
                };
            }
            else
            {
                int outside = FirstStepOutsideScreen(macro);
                if (outside >= 0)
                {
                    DropPendingRehearsal(index);
                    RefusePlay(slot, mine, "Passo fora da tela", "O passo " + (outside + 1) + " do " + macro.Name + " fica fora da tela do emulador.");
                    return;
                }
                if (probe == null)
                {
                    // Asked off the window's thread; comes back through StartPlaying.
                    BeginPlayProbe(index, macro);
                    return;
                }
                if (probe.Adb == null || _adb == null) { DropPendingRehearsal(index); RefusePlay(slot, mine, "ADB não encontrado", Adb.LastLocateReason ?? AdbMissingInfo); return; }
                if (!probe.SizeOk)
                {
                    DropPendingRehearsal(index);
                    RefusePlay(slot, mine, !probe.Running ? "BlueStacks fechado" : (probe.Problem ?? "Emulador não responde"),
                        !probe.Running ? "Abra o BlueStacks e o jogo antes de rodar." : (probe.Error ?? "O BlueStacks não respondeu pelo ADB."));
                    return;
                }
                var android = new Size(probe.W, probe.H);
                var now = probe.W + "x" + probe.H;
                if (!string.IsNullOrEmpty(macro.Resolution) && now != macro.Resolution)
                {
                    DropPendingRehearsal(index);
                    RefusePlay(slot, mine, "Tela mudou", "Gravado em " + macro.Resolution + ", agora " + now + ". Regrave ou gire o jogo.");
                    return;
                }
                var adb = _adb;
                var adbInput = new AdbInput(adb);
                adbInput.SetBounds(probe.W, probe.H);
                var mainSteps = new List<Step>();
                foreach (var s in macro.Steps) mainSteps.Add(s.Clone());
                run.Main = mainPlays ? mainSteps : null;
                run.MainInput = adbInput;
                string refusal;
                if (!BuildRunTree(run, flow, macro, mainPlays, Rectangle.Empty, null, adbInput, android, null, out left, out behind, out refusal))
                {
                    DropPendingRehearsal(index);
                    RefusePlay(slot, mine, "Reação com problema", refusal, run.RefusedAt);
                    return;
                }
                runInstance = probe.Instance;
                pinned = adb;
                pinPort = probe.Aimed ? probe.AimPort : adb.AimPort;
                pinPid = probe.Aimed ? probe.AimPid : adb.AimPid;
                healthy = delegate
                {
                    if (!Emulator.IsRunning()) { slot.PauseWhy = "Pausado: BlueStacks fechado"; return false; }
                    if (!adb.HasDevice()) { slot.PauseWhy = EmulatorPauseWhy(adb); return false; }
                    slot.PauseWhy = "";
                    return true;
                };
                recovered = delegate { adb.CloseShell(); };
                pausedMessage = "Pausado: emulador não responde";
                healthInterval = 10000;
                view = GameViewForTests != null ? GameViewForTests(macro) : new EmulatorGameView(adb);
                gameArea = delegate
                {
                    RequestEmuSize();
                    if (_emuSize.IsEmpty) return Rectangle.Empty;
                    var located = Emulator.Locate(adb, _emuSize.Width, _emuSize.Height, _emuSizePid);
                    return located == null || located.Minimized ? Rectangle.Empty : located.ScreenRect;
                };
            }
            RoundRecorder recorder = null;
            if (take != null)
            {
                string refusal;
                recorder = RoundRecorder.Start(flow.Name, macro.Name, !mainPlays, macro.Target, macro.AppName, DateTime.Now, out refusal);
                if (recorder == null) { DropPendingRehearsal(index); RefusePlay(slot, mine, "A gravação não começou", refusal); return; }
                if (IsFlowSession(slot)) _flowStartingRecorder = recorder;
            }
            DropPendingRehearsal(index);

            if (mine && !IsFlowSession(slot)) SyncLoopFromUi();
            // Independent flows take the already-saved flow configuration,
            // never the Controle drawer values or its selection persistence.
            bool savedBeforeRun = IsFlowSession(slot) || SaveSlot(index);
            slot.Anchors = null;             // flows interrupt the cycle: the step watcher does not apply
            slot.Player.Anchors = null;
            var notes = new List<string>();
            if (!savedBeforeRun) notes.Add("a última alteração não foi salva no disco");
            int watchedAll = run.AllReactions().Count;
            notes.Add(watchedAll == 1 ? "1 reação" : watchedAll + " reações");
            string leftNote = LeftNote(left, behind);
            if (leftNote.Length > 0) notes.Add(leftNote);
            if (!string.IsNullOrEmpty(runInstance)) notes.Add("em " + runInstance);
            if (rehearsal != null) notes.Insert(0, mainPlays ? "ensaio" : "ensaio só olhando");
            if (take != null) notes.Insert(0, mainPlays ? "gravando" : "gravando, você joga");
            MarkRunStarted(slot, mine, string.Join(" · ", notes.ToArray()), take == null);
            FlowRunBegan(index, slot, flow, macro, run, rehearsal == null && take == null);   // 3.5.8
            if (pinned != null) { pinned.Pin(pinPort, pinPid); slot.Pinned = pinned; }
            slot.Player.View = view;
            LogLine(slot, (rehearsal != null ? "ensaio começou" : "fluxo começou") + " · " + string.Join(" · ", notes.ToArray()));
            // 3.5.1: a recording or a rehearsal waits in the game for the record
            // key (the person chooses the moment); with no key to press, the
            // countdown of Ao rodar, as before.
            bool byKey = (rehearsal != null || take != null) && StartsByKey;
            if (rehearsal != null) { rehearsal.ByKey = byKey; BeginRehearsal(rehearsal, slot, run, flow, macro, gameArea); }
            if (take != null) { take.ByKey = byKey; BeginTake(take, recorder, slot, flow, macro, gameArea); }
            if (take != null || rehearsal != null) SyncKeysOverlay();
            slot.Player.GoByKey = byKey;
            slot.Player.GoPrompt = byKey ? "Aperte " + _settings.RecordKey.Display() + " no jogo para começar" : null;
            if (BeforeFlowPlayerStartForTests != null) BeforeFlowPlayerStartForTests();
            slot.Player.StartFlow(run, SettingsFor(macro), healthy, recovered, pausedMessage, healthInterval);
            if (IsFlowSession(slot)) _flowStartingRecorder = null;
        }

        // Injection at the ownership boundary, after bars/power are acquired
        // and before a Player thread can send input (null in production).
        internal static Action BeforeFlowPlayerStartForTests = null;

        // 3.5.1: the record key is there to press (set, and heard now). The
        // tests that follow a recording or a rehearsal from its start keep
        // the old way; the ones of the key set it off.
        internal static bool StartAtOnceForTests = false;

        private bool StartsByKey
        {
            get
            {
                return !StartAtOnceForTests && KeyToStart && _hotkeys != null && _hotkeys.IsOn(HotkeyManager.IdRecord);
            }
        }

        // What the sheets promise (the keys are let go on a page: whether
        // Windows gives the key again is known only when the run starts).
        private bool KeyToStart { get { return !StartAtOnceForTests && _settings.RecordKey != null && _settings.RecordKey.IsBound; } }

        // The record key pressed while a recording or a rehearsal waits in the
        // game for it: it starts (nothing moved yet). With the other slot
        // running, the key keeps its one meaning there: stop everything.
        private bool GoByKeyPressed()
        {
            int waiting = -1;
            for (int i = 0; i < 2; i++) if (_slots[i].Running && _slots[i].Player.WaitingForGo) waiting = i;
            if (waiting < 0 || _slots[1 - waiting].Running) return false;
            _slots[waiting].Player.Go();
            return true;
        }

        // What the run left out: the incomplete reactions and (3.5) the
        // branches they pass to, since nothing else leads there.
        internal static string LeftNote(int left, int behind)
        {
            if (left == 0) return "";
            string note = left == 1 ? "1 reação incompleta ficou de fora" : left + " reações incompletas ficaram de fora";
            if (behind > 0)
                note += left == 1 ? ", e a ramificação dela também"
                                  : behind == 1 ? ", e a ramificação de uma delas também" : ", e as ramificações delas também";
            return note;
        }

        // 3.5: the run's tree from the flow: the main's reactions, the globals,
        // and each node a reaction passes to, with its own reactions. Off or
        // incomplete reactions are left out (counted in `left`), as before. A
        // node that cannot run (no macro chosen, a macro gone, from another
        // game) refuses the whole run: it would change the flow's path, not
        // just skip one answer. Index: one per reaction of the whole run (what
        // the rehearsal knows it by); Number: its place in its own list.
        internal static bool BuildRunTree(FlowRun run, Flow flow, Macro main, bool mainPlays, Rectangle locked,
                                  DesktopInput desktopInput, AdbInput adbInput, Size android,
                                  List<WindowMappedInput> mapped, out int left, out string refusal)
        {
            int behind;
            return BuildRunTree(run, flow, main, mainPlays, locked, desktopInput, adbInput, android, mapped, out left, out behind, out refusal);
        }

        // `behind`: how many of those left out pass to a branch (it goes with
        // them: nothing else leads there).
        internal static bool BuildRunTree(FlowRun run, Flow flow, Macro main, bool mainPlays, Rectangle locked,
                                  DesktopInput desktopInput, AdbInput adbInput, Size android,
                                  List<WindowMappedInput> mapped, out int left, out int behind, out string refusal)
        {
            refusal = null;
            run.Guarded = flow.ActiveGuardUsed;
            run.MaxRecoveries = flow.MaxRecoveries;
            if (run.Guarded && desktopInput == null)
            {
                left = behind = 0;
                refusal = "A recuperação por progresso está disponível só para Tela do PC. Este fluxo não será executado sem a proteção configurada.";
                return false;
            }
            if (run.Guarded)
                foreach (var reaction in flow.EnabledReactions())
                    if (reaction.StallAfterMinutes > 0 && !RecoveryBranchReady(flow, reaction, out refusal))
                    {
                        left = behind = 0;
                        run.RefusedAt = reaction.Id ?? "";   // 3.5.8
                        return false;
                    }
            run.MainArriveMs = flow.MainArriveMs;   // 3.5.3: the main's "espera ao chegar" (both ways in: PC, emulator)
            run.MainOnce = flow.MainOnce;           // 3.5.5: the main runs once, then only looks
            run.MainSkipGlobals = SkipSet(flow.MainSkipGlobals);   // 3.5.9
            var ctx = new RunBuild
            {
                Flow = flow, Main = main, MainPlays = mainPlays, Locked = locked,
                Desktop = desktopInput, Adb = adbInput, Android = android, Mapped = mapped
            };
            bool ok = true;
            foreach (var r in flow.Reactions)
            {
                if (r.Off || r.StallAfterMinutes == -1) continue;
                if (!r.IsReady) { ctx.Left++; if (r.Next != null) ctx.Behind++; continue; }
                var fr = MakeRunReaction(r, ctx, null, out refusal);
                if (fr == null) { ok = false; if (ctx.Culprit == null) ctx.Culprit = r.Id; break; }
                if (r.Everywhere) run.Globals.Add(fr); else run.Reactions.Add(fr);
            }
            left = ctx.Left;
            behind = ctx.Behind;
            if (!ok) { run.RefusedAt = ctx.Culprit ?? ""; return false; }
            var all = run.AllReactions();
            for (int i = 0; i < all.Count; i++) all[i].Index = i;
            return true;
        }

        private sealed class RunBuild
        {
            public Flow Flow;
            public Macro Main;
            public bool MainPlays;
            public Rectangle Locked;
            public DesktopInput Desktop;
            public AdbInput Adb;
            public Size Android;
            public List<WindowMappedInput> Mapped;
            public int Left, Behind;
            // 3.5.8: the innermost reaction a refusal came from (set by the
            // loop that met it first; the outer ones keep it).
            public string Culprit;
            // The nodes built so far, by id: a "back" goes to one before it,
            // so it is always here when the reaction is made.
            public readonly Dictionary<string, FlowRunNode> Nodes = new Dictionary<string, FlowRunNode>();
        }

        // A timed recovery is not a general-purpose macro. Every answer is
        // gated by a known image, can click at most one taught point, and the
        // return to the main is a separate, action-free lobby/start image.
        // An incomplete card may be saved while the person builds it, but the
        // whole flow is refused at Run until this contract holds.
        private static bool RecoveryBranchReady(Flow flow, Reaction trigger, out string refusal)
        {
            refusal = null;
            string name = flow.DisplayNameOf(trigger);   // 3.5.16 (S1): an unnamed one by its name in the flow
            bool returns = false;
            if (trigger.Off || !trigger.IsReady || trigger.Next == null || !trigger.Next.IsWatch || trigger.ActDelayMs != 0)
            {
                refusal = "A recuperação \"" + name + "\" precisa estar ligada, ter imagem e passar para uma espera.";
                return false;
            }
            var pending = new Stack<FlowNode>();
            pending.Push(trigger.Next);
            while (pending.Count > 0)
            {
                var node = pending.Pop();
                if (!node.IsWatch || node.Reactions == null || node.Reactions.Count == 0)
                {
                    refusal = "A recuperação \"" + name + "\" tem uma caixa sem reação visual.";
                    return false;
                }
                foreach (var r in node.Reactions)
                {
                    if (r.Off) continue;
                    if (!r.IsReady || r.StallAfterMinutes != 0 || r.Everywhere || r.Where == "all" || r.Act == "macro" || r.ActDelayMs != 0 ||
                        (r.Act == "clicks" && (r.Clicks == null || r.Clicks.Count != 1)) || r.Then == "restart")
                    {
                        refusal = "A recuperação \"" + name + "\" só aceita telas conhecidas com um clique ensinado por vez, sem macros nem recomeço cego.";
                        return false;
                    }
                    if (r.Act == "clicks" && (r.Images == null || r.Images.Count != 1))
                    {
                        refusal = "O clique de recuperação \"" + flow.DisplayNameOf(r) + "\" precisa de uma imagem ensinada naquele ponto. Para outra posição, crie outra reação.";
                        return false;
                    }
                    if (r.Then == "back")
                    {
                        if (r.Act != "none" || !string.IsNullOrEmpty(r.BackTo))
                        {
                            refusal = "Para confirmar o retorno da recuperação, use uma imagem do lobby sem clique e Volta para o principal.";
                            return false;
                        }
                        returns = true;
                    }
                    if (r.Then == "switch")
                    {
                        if (r.Next == null || !r.Next.IsWatch)
                        {
                            refusal = "A recuperação só pode passar para outra espera visual, nunca rodar um macro inteiro.";
                            return false;
                        }
                        pending.Push(r.Next);
                    }
                }
            }
            if (!returns)
                refusal = "A recuperação \"" + name + "\" precisa de uma reação que reconheça o lobby e volte ao principal sem clicar.";
            return returns;
        }

        // A reaction ready to run: its pictures, its answer mapped onto the
        // game's window (desktop) or Android (emulator), and (3.5) where it
        // leads. Null with `refusal` when it cannot run on this window.
        // `owner`: the node it lives in (null: the main).
        private static FlowRunReaction MakeRunReaction(Reaction r, RunBuild ctx, FlowRunNode owner, out string refusal)
        {
            refusal = null;
            int number = ctx.Flow.NumberOf(r);
            var fr = new FlowRunReaction
            {
                Number = number,
                Id = r.Id,
                Name = ctx.Flow.DisplayNameOf(r),
                NearOnly = r.Where != "all",
                MinScore = r.MinScore,
                Then = r.Then,
                NodeName = owner == null ? "" : owner.Name,
                Everywhere = r.Everywhere,
                InWatch = owner != null && owner.Watch,
                ActDelayMs = r.ActDelayMs,  // 3.5.3
                StallAfterMinutes = r.StallAfterMinutes,
                RecoveryMaxMinutes = r.RecoveryMaxMinutes
            };
            var images = FlowRunReaction.ImagesOf(r);
            if (images.Count == 0) { refusal = "A imagem da reação \"" + fr.Name + "\" não pôde ser lida. Capture de novo na página Fluxos."; return null; }
            fr.Images = images;
            if (!MakeAnswer(r, fr, ctx, out refusal)) return null;
            if (r.Then == "back")
            {
                FlowRunNode to = null;
                if (!string.IsNullOrEmpty(r.BackTo) && !ctx.Nodes.TryGetValue(r.BackTo, out to))
                {
                    refusal = "A reação \"" + fr.Name + "\" volta para um macro que não está antes dela.";
                    return null;
                }
                fr.BackTo = to;   // null: the main
            }
            if (r.Then == "switch" && r.Next != null)
            {
                fr.Next = MakeRunNode(r.Next, fr, ctx, owner, out refusal);
                if (fr.Next == null) return null;
            }
            return fr;
        }

        // What a reaction does when it shows up: nothing, its clicks, or a
        // macro of the library run once.
        private static bool MakeAnswer(Reaction r, FlowRunReaction fr, RunBuild ctx, out string refusal)
        {
            refusal = null;
            if (r.Act == "none") { fr.DoSay = "nada"; return true; }
            if (r.Act == "clicks")
            {
                var steps = new List<Step>();
                foreach (var c in r.Clicks)
                    steps.Add(new Step { X = c.X, Y = c.Y, X2 = c.X, Y2 = c.Y, DelayAfterMs = c.DelayAfterMs > 0 ? c.DelayAfterMs : 500 });
                fr.Response = steps;
                fr.ResponseSpeed = 1.0;
                fr.DoSay = r.Clicks.Count == 1 ? "clicar em 1 ponto" : "clicar em " + r.Clicks.Count + " pontos";
                if (ctx.Desktop != null)
                {
                    var reference = new Rectangle(0, 0, r.ClickRefW, r.ClickRefH);
                    if (!WindowGeometry.CanMap(WindowGeometry.Classify(reference, ctx.Locked)))
                    {
                        refusal = "Os cliques da reação \"" + fr.Name + "\" foram marcados com a janela noutra forma (" + r.ClickRefW + "×" + r.ClickRefH + "). Capture de novo.";
                        return false;
                    }
                    var input = new WindowMappedInput(ctx.Desktop, reference, ctx.Locked);
                    ctx.Mapped.Add(input);
                    fr.ResponseInput = input;
                }
                else
                {
                    if (r.ClickRefW != ctx.Android.Width || r.ClickRefH != ctx.Android.Height)
                    {
                        refusal = "Os cliques da reação \"" + fr.Name + "\" foram marcados numa tela de " + r.ClickRefW + "×" + r.ClickRefH +
                                  "; o emulador está em " + ctx.Android.Width + "×" + ctx.Android.Height + ". Capture de novo.";
                        return false;
                    }
                    fr.ResponseInput = ctx.Adb;
                }
                return true;
            }
            // Act = "macro": the library's own file, run once.
            List<Step> respSteps;
            IMacroInput respInput;
            double speed;
            string name;
            if (!LoadFlowMacro(r.Macro, fr.Name, false, ctx, out respSteps, out respInput, out speed, out name, out refusal)) return false;
            fr.DoSay = "rodar " + name;
            fr.ResponseSpeed = speed;
            fr.ResponseInput = respInput;
            fr.Response = respSteps;
            return true;
        }

        // 3.5.9: the reactions of the whole flow a box leaves out (null: none).
        private static HashSet<string> SkipSet(List<string> ids)
        {
            if (ids == null || ids.Count == 0) return null;
            return new HashSet<string>(ids);
        }

        // 3.5: the node a reaction passes to: its macro, checked as a
        // reaction's macro is (or "Só olhar"), and its own reactions.
        private static FlowRunNode MakeRunNode(FlowNode node, FlowRunReaction from, RunBuild ctx, FlowRunNode owner, out string refusal)
        {
            refusal = null;
            var rn = new FlowRunNode { Id = node.Id, Parent = owner, Recovery = from.StallAfterMinutes > 0 || (owner != null && owner.Recovery) };
            rn.SkipGlobals = SkipSet(node.SkipGlobals);   // 3.5.9
            if (node.IsWatch)
            {
                rn.Watch = true;
                rn.Name = "Espera a próxima reação";
            }
            else
            {
                if (string.IsNullOrEmpty(node.Macro))
                {
                    refusal = "A reação \"" + from.Name + "\" passa para outro macro, e ele não foi escolhido (ou saiu da Biblioteca). Escolha um macro, ou \"Esperar a próxima reação\", na página Fluxos.";
                    return null;
                }
                List<Step> steps;
                IMacroInput input;
                double speed;
                string name;
                if (!LoadFlowMacro(node.Macro, from.Name, true, ctx, out steps, out input, out speed, out name, out refusal)) return null;
                rn.Name = name;
                rn.ArriveMs = node.ArriveMs;   // 3.5.3
                rn.Once = node.Once;           // 3.5.5
                rn.Steps = ctx.MainPlays ? steps : null;
                rn.Input = input;
                rn.Speed = speed;
            }
            ctx.Nodes[node.Id] = rn;
            foreach (var x in node.Reactions)
            {
                if (x.Off || x.StallAfterMinutes == -1) continue;
                if (!x.IsReady) { ctx.Left++; if (x.Next != null) ctx.Behind++; continue; }
                var fx = MakeRunReaction(x, ctx, rn, out refusal);
                if (fx == null) { if (ctx.Culprit == null) ctx.Culprit = x.Id; return null; }
                rn.Reactions.Add(fx);
            }
            return rn;
        }

        // A macro of the library that a flow runs besides its main one (a
        // reaction's answer, or 3.5 a node's): checked against the main one,
        // on the same window. `node`: said as "passa para" instead of "roda".
        private static bool LoadFlowMacro(string file, string reactionName, bool node, RunBuild ctx, out List<Step> steps,
                                   out IMacroInput input, out double speed, out string name, out string refusal)
        {
            steps = null;
            input = null;
            speed = 1.0;
            refusal = null;
            var main = ctx.Main;
            var path = FlowLibrary.MacroPath(file);
            Macro m = null;
            try { if (path != null) m = Macro.Load(path); } catch { m = null; }
            string label = Path.GetFileNameWithoutExtension(file ?? "");
            name = label;
            string whose = node ? "para onde a reação \"" + reactionName + "\" passa" : "da reação \"" + reactionName + "\"";
            if (m == null || m.IsEmpty)
            {
                refusal = "A reação \"" + reactionName + "\" " + (node ? "passa para o " : "roda o ") + label + ", que não está na Biblioteca.";
                return false;
            }
            if (m.Camera != null)
            {
                refusal = "O " + label + " tem câmera beta; ainda não pode rodar como reação ou caixa de um fluxo.";
                return false;
            }
            if (m.IsAutoClick)
            {
                refusal = "A reação \"" + reactionName + "\" " + (node ? "passa para" : "aponta para") + " um autoclique; escolha um macro de passos.";
                return false;
            }
            if (m.Target != main.Target) { refusal = "O " + label + " (" + whose + ") é de outro modo que o macro principal."; return false; }
            name = string.IsNullOrEmpty(m.Name) ? label : m.Name;
            speed = m.Speed;
            var list = new List<Step>();
            foreach (var s in m.Steps) list.Add(s.Clone());
            if (ctx.Desktop != null)
            {
                if (!string.Equals(m.AppProcess, main.AppProcess, StringComparison.OrdinalIgnoreCase) || m.CoordinateMode != "client")
                {
                    refusal = "O " + label + " (" + whose + ") não foi gravado no mesmo jogo, preso à área dele. Regrave-o no " + main.AppName + ".";
                    return false;
                }
                var rec = new Rectangle(m.WindowLeft, m.WindowTop, m.WindowWidth, m.WindowHeight);
                if (!WindowGeometry.CanMap(WindowGeometry.Classify(rec, ctx.Locked)))
                {
                    refusal = "O " + label + " (" + whose + ") foi gravado com a janela noutra forma (" + rec.Width + "×" + rec.Height + ").";
                    return false;
                }
                if (!StepsFitRectangle(list, rec)) { refusal = "Algum passo do " + label + " está fora da área gravada. Corrija em Passos."; return false; }
                RemoveUnsafeTracePoints(list, rec);
                var mappedInput = new WindowMappedInput(ctx.Desktop, rec, ctx.Locked);
                ctx.Mapped.Add(mappedInput);
                input = mappedInput;
            }
            else
            {
                if (!string.IsNullOrEmpty(m.Resolution) && m.Resolution != ctx.Android.Width + "x" + ctx.Android.Height)
                {
                    refusal = "O " + label + " (" + whose + ") foi gravado em " + m.Resolution + "; o emulador está em " + ctx.Android.Width + "x" + ctx.Android.Height + ".";
                    return false;
                }
                if (FirstStepOutsideScreen(m) >= 0) { refusal = "Algum passo do " + label + " fica fora da tela do emulador."; return false; }
                input = ctx.Adb;
            }
            steps = list;
            return true;
        }
    }
}
