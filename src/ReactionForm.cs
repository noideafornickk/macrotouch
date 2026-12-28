using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    // 3.3.3: what "Escolher na gravação" gives the reaction's window back.
    // Nothing is saved there: the window's OK keeps it, its Cancelar not.
    internal sealed class ReactionPick
    {
        public ReactionImage Image;
        public List<ReactionClick> Clicks = new List<ReactionClick>();
        public int ClickRefW, ClickRefH;
        public string SourceRecording = "";
        public int SourceMs = -1;
        public Pixels Photo;                      // the photo it was cut from (the window's picture)
        // 3.5.1: the Ação chosen in the recording's second step ("clicks",
        // "macro", "none"; empty: not chosen there) and its macro.
        public string Act = "";
        public string Macro = "";
    }

    // The recording opened on a copy of the reaction (null: nothing chosen,
    // with why when something went wrong); the photo a reaction was cut from
    // in the flow's recording (null: none here).
    internal delegate ReactionPick PickFunc(Reaction working, IWin32Window owner, out string why);
    internal delegate Pixels PhotoFunc(Reaction r);

    // What the page knows about the reaction's flow, for its window.
    internal sealed class ReactionFormExtras
    {
        public string FlowName = "";
        public string MainName = "";
        // 3.5: where the reaction lives (its Depois' choices); null: the main.
        public ReactionPlace Place = null;
        // 3.5: the main's kind ("desktop", "emulator"; "" any): what it may pass to.
        public string MainKind = "";
        // 3.5.19: the flow's file: its macros open under it in the lists.
        public string FlowPath = "";
        // (3.6: the page has its own card, and gives none of these nor the place.)
        public bool HasRecording = false;
        public PickFunc Pick = null;
        public PhotoFunc Photo = null;
    }

    // A dialog host for the same editor used in the flow inspector.
    internal sealed class ReactionForm : ChromeForm
    {
        internal readonly ReactionEditor Editor;
        private bool _arranging;
        internal static Func<Rectangle> AreaBeforeShownForTests = null;
        public Reaction Result { get { return Editor.Result; } }
        public ReactionForm(Theme theme, Settings settings, int number, Reaction current, List<LibraryEntry> macros, CaptureFunc capture, ViewFunc view)
            : this(theme, settings, number, current, macros, capture, view, null) { }
        public ReactionForm(Theme theme, Settings settings, int number, Reaction current, List<LibraryEntry> macros, CaptureFunc capture, ViewFunc view, ReactionFormExtras extras)
        {
            Frosted = true; SmokesOwner = true; ShowInTaskbar = false; KeyPreview = true;
            Text = "Reação"; Bar.Title = "Reação " + number;
            Bar.Subtitle = extras != null && extras.Place != null && extras.Place.Path.Length > 0 ? extras.Place.Path : extras == null ? "" : extras.FlowName;
            Bar.Badge = Icons.Flow; Bar.ShowMinimize = false; Bar.ShowAppDot = false;
            ClientSize = new Size(Px(580), Px(640));
            Editor = new ReactionEditor(theme, settings, number, current, macros, capture, view, extras);
            Controls.Add(Editor);
            Editor.Accepted += delegate { DialogResult = DialogResult.OK; Close(); };
            Editor.Cancelled += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Editor.ContentSizeChanged += Relayout;
            ApplyChrome(theme, settings); Relayout(); FadeInOnShow();
        }
        private int Px(int value) { return LogicalToDeviceUnits(value); }
        private void Relayout()
        {
            if (_arranging || Editor == null) return;
            _arranging = true;
            try
            {
                var wa = IsHandleCreated ? Screen.FromControl(this).WorkingArea : AreaBeforeShownForTests != null ? AreaBeforeShownForTests() : Screen.FromPoint(Cursor.Position).WorkingArea;
                int wanted = Math.Max(Px(200), Editor.WantedHeight) + Bar.Bottom;
                int height = Math.Min(wanted, Math.Max(Px(200), wa.Height - Math.Max(0, Height - ClientSize.Height) - Px(8)));
                if (ClientSize.Height != height) ClientSize = new Size(ClientSize.Width, height);
                Editor.Bounds = new Rectangle(0, Bar.Bottom, ClientSize.Width, Math.Max(Px(32), ClientSize.Height - Bar.Bottom));
                Kit.KeepOnScreen(this);
            }
            finally { _arranging = false; }
        }
        protected override void OnLoad(EventArgs e) { base.OnLoad(e); Relayout(); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); if (QuietForTests) Native.TrySetCloaked(Handle, true); }
        internal bool BodyScrolls { get { return Editor.BodyScrolls; } }
        internal ScrollHost Body { get { return Editor.Body; } }
        internal Stepper WaitControl { get { return Editor.WaitControl; } }
        internal double PreviewAspect { get { return Editor.PreviewAspect; } }
        internal Size PreviewSize { get { return Editor.PreviewSize; } }
        internal string PreviewTag { get { return Editor.PreviewTag; } }
        internal bool PreviewFromRecording { get { return Editor.PreviewFromRecording; } }
        internal string ChangeNote { get { return Editor.ChangeNote; } }
        internal string MarkText { get { return Editor.MarkText; } }
        internal string SayText { get { return Editor.SayText; } }
        internal bool PickShown { get { return Editor.PickShown; } }
        internal int ShownImage { get { return Editor.ShownImage; } }
        internal string ImageAtText { get { return Editor.ImageAtText; } }
        internal string GrabCaption { get { return Editor.GrabCaption; } }
        internal string PickCaption { get { return Editor.PickCaption; } }
        internal Reaction Working { get { return Editor.Working; } }
        internal List<string> ThenValues { get { return Editor.ThenValues; } }
        internal MacroPicker ThenPicker { get { return Editor.ThenPicker; } }
        internal static ReactionImage ImageFrom(Pixels frame, Rectangle cut, out string why) { return ReactionEditor.ImageFrom(frame, cut, out why); }
    }
}
