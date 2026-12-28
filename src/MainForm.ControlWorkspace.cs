using System;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    public partial class MainForm
    {
        // The wide Controle is another presentation of the same slots, not
        // another page or another runner. A single scrollable surface keeps it
        // whole on short / high-DPI screens.
        //
        // 3.6: with room enough it is MainForm.ControlFull.cs, with controls of
        // its own over the small window's. A narrower area keeps the 3.5.17
        // column: the small window's card and drawer.
        private ScrollHost controlWorkspace;
        private PageHeader controlHeader;
        private const int ControlWorkspaceMax = 810;
        private const int ControlWideCore = 440;
        private const int ControlWideDrawer = 320;
        private const int ControlWideGap = 18;

        private enum WideKind { None, Narrow, Full }
        private WideKind _wideKind = WideKind.None;
        private bool WideFull { get { return _wideKind == WideKind.Full; } }

        private void BuildControlWorkspace()
        {
            controlWorkspace = new ScrollHost { Visible = false, TabStop = false };
            Controls.Add(controlWorkspace);
            controlHeader = new PageHeader
            {
                Title = "Controle",
                Subtitle = "Rode um macro, um fluxo ou um autoclique."
            };
            controlWorkspace.Content.Controls.Add(controlHeader);
            BuildControlFull();
        }

        private void LayoutControlWorkspace(Size size, int bodyH, int railCol, int top)
        {
            bool wideControl = WideNow && !OnPage;
            if (!wideControl)
            {
                // The small window retains its original coordinates and drawer
                // slide. Reparent only when the presentation actually changes.
                if (pnlMain.Parent != this) pnlMain.Parent = this;
                if (pnlDrawer.Parent != this) pnlDrawer.Parent = this;
                controlWorkspace.Visible = false;
                pnlDrawer.Floating = false;
                SetWideKind(WideKind.None);
                return;
            }

            var content = controlWorkspace.Content;
            if (pnlMain.Parent != content) pnlMain.Parent = content;
            if (pnlDrawer.Parent != content) pnlDrawer.Parent = content;
            controlWorkspace.Visible = true;
            pnlDrawer.Floating = true;

            int actualW = IsHandleCreated ? Math.Min(size.Width, ClientSize.Width) : size.Width;
            controlWorkspace.Bounds = new Rectangle(railCol, top,
                Math.Max(1, actualW - railCol), Math.Max(1, bodyH));
            int viewW = controlWorkspace.ClientSize.Width;
            bool full = viewW - Px(FullPad) * 2 >= Px(FullMainMin);
            SetWideKind(full ? WideKind.Full : WideKind.Narrow);
            if (full) { LayoutControlFull(viewW, controlWorkspace.ClientSize.Height); return; }

            int room = Math.Max(1, viewW - Px(32));
            bool columns = _drawerOpen && room >= Px(CoreW + ControlWideDrawer + ControlWideGap);
            int totalW = columns ? Math.Min(Px(ControlWorkspaceMax), room)
                                 : Math.Min(Px(ControlWideCore), room);
            int coreW = columns ? totalW - Px(ControlWideDrawer + ControlWideGap) : totalW;
            int x = (viewW - totalW) / 2;
            controlHeader.Bounds = new Rectangle(x + Px(12), Px(16), Math.Max(1, totalW - Px(24)), Px(50));
            int coreY = controlHeader.Bottom + Px(8);
            int coreH = CoreHeight - Px(TitleH);
            pnlMain.Bounds = new Rectangle(x, coreY, coreW, coreH);

            int bottom = pnlMain.Bottom;
            if (_drawerOpen)
            {
                int drawerY = columns ? coreY + Px(12) : pnlMain.Bottom + Px(12);
                int drawerH = coreH - Px(24);
                // Taller monitors give the existing drawer more useful room;
                // short monitors scroll the workspace instead of cutting it.
                if (columns)
                    drawerH = Math.Max(drawerH, controlWorkspace.ClientSize.Height - drawerY - Px(16));
                pnlDrawer.Bounds = new Rectangle(columns ? pnlMain.Right + Px(ControlWideGap) : x + Px(12),
                    drawerY, columns ? Px(ControlWideDrawer) : Math.Max(1, totalW - Px(24)), drawerH);
                bottom = Math.Max(bottom, pnlDrawer.Bottom);
            }
            controlWorkspace.ContentHeight = bottom + Px(16);
        }

        // Which of the two presentations is on screen. The small window's
        // controls go out of sight under the full one, and come back with it.
        private void SetWideKind(WideKind kind)
        {
            bool full = kind == WideKind.Full, was = WideFull;
            _wideKind = kind;
            controlHeader.Visible = kind == WideKind.Narrow;
            // (LayoutCore shows them again, as the small window needs them.)
            if (full)
            {
                foreach (Control c in new Control[] { cardSlots, cardSel, btnAddSlot, btnSummary, pnlDrawer }) c.Visible = false;
                _smallFirst = false;
            }
            if (was && !full) HideFull();
        }
    }
}
