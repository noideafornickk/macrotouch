using System;
using System.Drawing;
using System.Windows.Forms;

namespace MacroTouch.Ui
{
    // Opt-in for read-only dialogs: fitting a primary monitor is not enough
    // when ShowDialog centers on an owner on a smaller or differently scaled one.
    internal static class DialogPlacement
    {
        internal static Rectangle FitBounds(Rectangle proposed, Rectangle area)
        {
            int width = Math.Max(1, Math.Min(proposed.Width, area.Width));
            int height = Math.Max(1, Math.Min(proposed.Height, area.Height));
            return new Rectangle(Math.Max(area.Left, Math.Min(proposed.Left, area.Right - width)),
                Math.Max(area.Top, Math.Min(proposed.Top, area.Bottom - height)), width, height);
        }

        internal static void Track(ChromeForm form)
        {
            form.Shown += delegate { Fit(form, true); };
            form.DpiChanged += delegate
            {
                if (!form.IsHandleCreated || form.IsDisposed || !form.Visible || ChromeForm.QuietForTests) return;
                form.BeginInvoke((Action)delegate { if (!form.IsDisposed && form.Visible) Fit(form, false); });
            };
        }

        private static void Fit(ChromeForm form, bool center)
        {
            if (ChromeForm.QuietForTests || form.IsDisposed) return;
            var owner = form.Owner;
            var area = Screen.FromControl(center && owner != null ? owner : form).WorkingArea;
            var proposed = form.Bounds;
            if (center && owner != null)
                proposed.Location = new Point(owner.Left + (owner.Width - proposed.Width) / 2,
                                              owner.Top + (owner.Height - proposed.Height) / 2);
            var fit = FitBounds(proposed, area);
            form.MinimumSize = new Size(Math.Min(form.MinimumSize.Width, fit.Width), Math.Min(form.MinimumSize.Height, fit.Height));
            form.Bounds = fit;
        }
    }
}
