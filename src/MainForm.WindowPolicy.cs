using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace MacroTouch
{
    public partial class MainForm
    {
        // The pill belongs above the game; the full window belongs in the
        // normal Windows stack unless the person explicitly pins it. Do not
        // use Form.TopMost after a handle exists: its Framework setter calls
        // SetWindowPos without NOACTIVATE, including when the value is equal.
        // Entering AND leaving the pill must leave the game's keyboard alone.
        private bool WindowAboveOthers
        {
            get { return _compact || (_settings != null && _settings.AlwaysOnTop); }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                if (WindowAboveOthers) cp.ExStyle |= Native.WS_EX_TOPMOST;
                else cp.ExStyle &= ~Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        private void ApplyWindowOpacity(double opacity)
        {
            // Framework opacity updates may rewrite the native style. Apply
            // our policy last, including the pill's hover opacity changes.
            Opacity = opacity;
            ApplyWindowZOrder();
        }

        private void ApplyWindowZOrder()
        {
            if (!IsHandleCreated || IsDisposed) return;
            if (!Native.SetWindowPos(Handle, WindowAboveOthers ? Native.HWND_TOPMOST : Native.HWND_NOTOPMOST,
                0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE))
                Trace.TraceWarning("MacroTouch: Windows did not apply the window stacking policy.");
        }
    }
}
