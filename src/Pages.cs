using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.5: what "Gravar um novo" records for, in a flow: the macro of a
    // branch ("node"), the one a reaction passes to ("switch") or runs ("act").
    internal sealed class FlowRecordTarget
    {
        public string FlowPath = "";
        public string FlowName = "";
        public string Part = "";          // "node" | "switch" | "act" | "main" (3.5.2)
        public string NodeId = "";        // "node"
        public string ReactionId = "";    // "switch", "act"
        public string What = "";          // the reaction it is for ("Reação 1"), for the words and the name
        public bool Desktop;              // the main's kind: the new one is of it
        // 3.5.2: a flow without a main: the kind is the selected slot's.
        public bool KindFromSlot;
        // 3.5.2: what a reaction already in the flow gets together with its
        // new macro (its new picture, name, where it came from): written only
        // when the macro is tied to it. Given up, the reaction stays as it was.
        public ReactionChange Pending;
        // 3.5.2: the reaction was made just before, without a macro: given
        // up, it stays in the flow, still without one.
        public bool NewReaction;

        // Compare just the part the recorder will write. Another branch, the
        // rehearsal notes or the name of the flow can change in the meantime.
        internal string Expected, Captured;

        internal string Binding(Flow flow)
        {
            if (flow == null) return null;
            if (Part == "main") return flow.Main ?? "";
            var r = Part == "node" ? flow.ReactionInto(NodeId) : flow.FindReaction(ReactionId);
            return ReactionBinding(flow, r);
        }

        internal static string ReactionBinding(Flow flow, Reaction r)
        {
            if (flow == null || r == null) return null;
            return JsonCanon.Of(Flow.NewSerializer(), new
            {
                flow.Main, Parent = flow.NodeOf(r.Id), r.Id, r.Name, r.Off, r.SourceRecording, r.SourceMs,
                Configuration = r.SignatureFor("", "")
            });
        }
    }

    // 3.5.2: the part of a reaction's change that waits for its new macro.
    internal sealed class ReactionChange
    {
        public List<ReactionImage> Images;    // null: its pictures stay
        public string Name;                   // null: its name stays
        public string SourceRecording = "";
        public int SourceMs = -1;
        public int ImageIndex = -1;           // of several pictures, the one it replaces (-1: all of them)
    }

    // 3.5.2: "Gravar um macro novo" chosen in the recording's Ação step: the
    // reaction whose macro is recorded once that window closes.
    internal sealed class MacroForReaction
    {
        internal string Expected;
        public string ReactionId = "";
        public ReactionChange Pending;        // a reaction already in the flow: its change, with the macro
        public bool NewReaction;              // made just now, saved without a macro
    }

    // What a page needs from the window it lives in. Pages replace the core
    // of the 3.0 window (Biblioteca, the five settings topics, Ajuda); they
    // were separate dialogs up to 2.9.
    internal interface IPageHost
    {
        Settings Settings { get; }
        Theme Theme { get; }
        bool TwoSlots { get; }
        Form Window { get; }
        // Settings: every change is saved on the spot ("Vale na hora").
        bool SaveSettings(out string error);
        void ApplyTheme();
        void ApplyWindow();
        void ApplyRail();
        bool CanRegister(Hotkey key);
        int Ask(string title, string message, string[] buttons, ButtonRole[] roles);
        // 3.3.3: a question as the redesign asks it (its object apart, marked words).
        int Ask(ChoiceSpec spec);
        void GoTo(string page);
        // Library.
        string SlotPath(int index);        // "" when that slot is empty or unused
        void UseFromLibrary(string path);
        void LibraryMoved(string from, string to, Macro saved = null);   // to == null: sent to Lixeira
        // 3.6: something new from the Biblioteca ("macro", "auto" or "flow"),
        // each on the page that makes it.
        void MakeNew(string what);
        // 3.6: an auto-clicker on the Controle, its interval ready to change.
        void ChangePace(string path);
        // 3.6: the step editor on a macro's file, in no slot. False with
        // `why`: it could not open; what was saved is said on the page.
        bool EditLibraryMacro(string path, out string why);
        // 3.6: Fluxos, on that flow's preview from the start.
        void PreviewFlow(string flowPath);
        // Ajuda: macros (and settings) copied from an older copy of the app.
        void BringFromOtherVersion();
        // Fluxos.
        string SlotFlowPath(int index);    // "" when that slot holds no flow
        // A capture over the game of that macro (a file name of the library).
        // Null: cancelled, or refused with `why`.
        CaptureResult CaptureOver(string macroFile, CaptureRequest request, out string why);
        IGameView GameViewOf(string macroFile, out string why);
        // Into the selected slot, back on Controle. False with `why`: refused,
        // and the page stays.
        bool UseFlow(string flowPath, out string why);
        // Asks who plays and starts an independent session on an existing
        // execution channel; the Controle choice stays intact.
        bool Rehearse(string flowPath, out string why, bool? how = null);
        // Records a round in an independent session, without replacing a
        // Controle choice. False with `why` when it could not start.
        // A null target is a generic recording. An empty one explicitly
        // requests the main box. Other values follow RecordingViewer.TargetNode.
        // For a requested next step, expectedAfter is the last reaction ID
        // or "" for an empty end box. Null means no specific step requested.
        bool RecordRound(string flowPath, out string why, string target = null, string expectedAfter = null);
        // 3.3: the flow's recording in its window; `reactionId`: cut that
        // reaction again on it ("Escolher na gravação"), or null. 3.5:
        // `nodeId`: where a new reaction goes ("" the main).
        void OpenRecording(string flowPath, string reactionId, string nodeId = "", int image = -1, string expectedAfter = null);
        // 3.5: a macro recorded in the main window for a part of a flow, tied
        // to it once saved (the page comes back on it). False with `why`: it
        // could not start.
        bool RecordForFlow(FlowRecordTarget target, out string why);
        // 3.5: the step editor on a macro's file (a branch's, or what a
        // reaction runs), not on a slot; the page comes back on that branch
        // or reaction. False with `why`: it could not open.
        bool EditMacroFile(string macroFile, string flowPath, string nodeId, string reactionId, out string why);
        // 3.3.3: "Escolher na gravação" from the reaction's window: the flow's
        // recording opens on `working` (a copy) over `owner`, and what is
        // chosen comes back (null: nothing, with `why` when it went wrong).
        ReactionPick PickInRecording(string flowPath, Reaction working, IWin32Window owner, out string why);
        // A flow renamed (to) or sent to its Lixeira (to == null): the slots follow.
        void FlowMoved(string from, string to);
        // "Rodar fluxo": a separate session reuses a compatible channel and
        // its existing Player. No Controle choice is replaced or persisted.
        // A refusal of the start itself returns to FlowsPage.Refused.
        bool RunFlow(string flowPath, out string why);
        // 3.5.8: how the last run of this flow ended (null: none, or closed).
        FlowRunResult FlowResultFor(string flowPath);
        void DismissFlowResult(string flowPath);
        // 3.5.8: the slot that holds this flow (-1: none), and the key that runs a slot ("": none).
        int SlotOfFlow(string flowPath);
        string PlayKeyText(int index);
        // Flow selection and execution have their own context. None of these
        // replaces the macro/autoclick selected on Controle.
        void PrepareFlow(string flowPath);
        string FlowPlayKeyText { get; }
        bool FlowIsRunning(string flowPath);
        FlowDiagnosticSnapshot FlowDiagnosticFor(string flowPath);
        void StopFlow();
        string FlowWindowText(string flowPath);
        void OpenFlowItem(string flowPath, string nodeId, string reactionId);
        // 3.5.15: Fluxos may take the whole work area (⤢ on its map). 3.5.16:
        // every page but Controle (□ on the title bar, the same state). Kept
        // in Settings.FlowsWide (its name from 3.5.15, kept for saved files).
        bool FlowsWide { get; }
        void SetFlowsWide(bool wide);
        // 3.5.20: a choice of the keyboard on the screen changed outside the
        // Janela page (a run going on shows or hides it now); "tamanho e
        // lugar em Janela" (the page, at its keyboard); the strip as the
        // Janela page pictures it (these slots, their keys).
        void KeysOverlayChanged();
        void ShowKeyboardSettings();
        StripSample StripSample();
    }

    // A page: a header and whatever follows, in a scrolling host. Layout is
    // computed at run time (P scales design pixels to the display), so a
    // row that grows or a message that appears just lays the page out again.
    internal abstract class PageBase : ScrollHost
    {
        protected readonly IPageHost Host;
        public readonly PageHeader Header = new PageHeader();
        public readonly string Key;
        public readonly string Title;

        protected PageBase(IPageHost host, string key, string title, string subtitle, bool live)
        {
            Host = host;
            Key = key;
            Title = title;
            Header.Title = title;
            Header.Subtitle = subtitle ?? "";
            Header.Live = live;
            Content.Controls.Add(Header);
        }

        protected int P(float v) { return (int)Math.Round(v * DeviceDpi / 96.0); }

        // 3.5.16: the widest the content goes (design pixels; 0: the whole
        // page). Enlarged, a form across the screen put its button far from
        // its words: past this the content is centred.
        protected virtual int MaxContent { get { return 0; } }

        // Left and right margins, and the width the content may use.
        protected int PadX
        {
            get
            {
                int pad = P(16);
                if (MaxContent <= 0) return pad;
                int most = P(MaxContent);
                return ClientSize.Width - pad * 2 > most ? (ClientSize.Width - most) / 2 : pad;
            }
        }
        // The same margin on both sides: the thin scroll bar lies inside the
        // right one.
        protected int Inner { get { return Math.Max(P(200), ClientSize.Width - PadX * 2); } }

        public void Relayout()
        {
            if (ClientSize.Width <= 0) return;
            int h = Arrange();
            ContentHeight = h;
        }

        // Positions everything; returns the height of the content.
        protected abstract int Arrange();

        // Called each time the page comes on screen, to show the values of now.
        public virtual void EnterPage() { }

        // Called when the page leaves the screen.
        public virtual void LeavePage() { }
        // A page with an editable draft may ask before navigation/closing.
        public virtual bool CanLeavePage() { return true; }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Relayout();
        }
    }

    // One settings row: a title with its description on the left, the
    // control on the right, and a divider under it unless it is the last.
    internal class SettingRow
    {
        public TextLabel Title, Desc;
        public Control Ctl;
        public int CtlW, CtlH;          // design pixels
        public bool Visible = true;
        public Divider Line;
    }

    // A card of settings rows. Each row is as tall as its description needs:
    // a fixed height is how a third line of explanation got sliced in half.
    internal class RowCard : Card
    {
        public readonly List<SettingRow> Rows = new List<SettingRow>();

        public SettingRow Add(string title, string desc, Control ctl, int ctlW, int ctlH)
        {
            var r = new SettingRow { Ctl = ctl, CtlW = ctlW, CtlH = ctlH };
            r.Title = new TextLabel { Text = title, Font = Fonts.Body };
            Controls.Add(r.Title);
            if (!string.IsNullOrEmpty(desc))
            {
                r.Desc = new TextLabel { Text = desc, Font = Fonts.Small, Muted = true, Wrap = true, Tag = "muted" };
                Controls.Add(r.Desc);
            }
            if (ctl != null) Controls.Add(ctl);
            r.Line = new Divider();
            Controls.Add(r.Line);
            r.Line.BringToFront();   // above the transparent labels, which repaint the card over it otherwise
            Rows.Add(r);
            return r;
        }

        private int P(float v) { return (int)Math.Round(v * DeviceDpi / 96.0); }

        public int Arrange(int width)
        {
            Width = width;
            int y = P(1);
            var shown = new List<SettingRow>();
            foreach (var r in Rows) if (r.Visible) shown.Add(r);
            foreach (var r in Rows)
            {
                if (r.Visible) continue;
                r.Title.Visible = false;
                if (r.Desc != null) r.Desc.Visible = false;
                if (r.Ctl != null) r.Ctl.Visible = false;
                r.Line.Visible = false;
            }
            for (int i = 0; i < shown.Count; i++)
            {
                var r = shown[i];
                // Options sized to their own text keep that width: sized again
                // when the text scale changes, a width fixed here cut them.
                var fitted = r.Ctl as Segmented;
                int ctlW = r.Ctl == null ? 0 : fitted != null && fitted.Fitted ? fitted.Width : P(r.CtlW);
                int textW = width - P(32) - (r.Ctl != null ? ctlW + P(14) : 0);
                int titleH = P(18);
                int descH = r.Desc != null ? Draw.MeasureWrappedHeight(r.Desc.Text, r.Desc.Font, textW) + P(2) : 0;
                int h = Math.Max(P(54), P(10) + titleH + (descH > 0 ? P(1) + descH : 0) + P(10));
                r.Title.Visible = true;
                r.Title.Bounds = new Rectangle(P(16), descH == 0 ? y + (h - titleH) / 2 : y + P(10), textW, titleH);
                if (r.Desc != null)
                {
                    r.Desc.Visible = true;
                    r.Desc.Bounds = new Rectangle(P(16), y + P(10) + titleH + P(1), textW, descH);
                }
                if (r.Ctl != null)
                {
                    r.Ctl.Visible = true;
                    r.Ctl.Bounds = new Rectangle(width - P(16) - ctlW, y + (h - P(r.CtlH)) / 2, ctlW, P(r.CtlH));
                }
                r.Line.Visible = i < shown.Count - 1;
                r.Line.Bounds = new Rectangle(P(1), y + h - 1, width - P(2), 1);
                y += h;
            }
            Height = y + P(1);
            return Height;
        }
    }

    // A slider with its value beside it ("30%"), as one control for a row.
    internal class SliderBox : ClearPanel
    {
        public readonly Slider Slider = new Slider { Minimum = 0, Maximum = 70 };
        public readonly TextLabel Value = new TextLabel { Font = Fonts.Small, Muted = true, TextAlign = ContentAlignment.MiddleRight, Tag = "muted" };

        public SliderBox()
        {
            Controls.Add(Slider);
            Controls.Add(Value);
            Size = new Size(206, 30);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int s20 = (int)Math.Round(20 * DeviceDpi / 96.0), s50 = (int)Math.Round(50 * DeviceDpi / 96.0);
            Slider.Bounds = new Rectangle(0, (Height - s20) / 2, Math.Max(10, Width - s50 - (int)Math.Round(6 * DeviceDpi / 96.0)), s20);
            Value.Bounds = new Rectangle(Width - s50, 0, s50, Height);
        }
    }

    // A message under a card, in the warning tone: why a key was refused,
    // what the app changed by itself to keep a setting valid.
    internal class NoticeLabel : TextLabel
    {
        public NoticeLabel() { Font = Fonts.Small; Wrap = true; Visible = false; }

        public override void ApplyTheme(Theme t)
        {
            T = t;
            base.ForeColor = t.Warning;
            Invalidate();
        }
    }
}
