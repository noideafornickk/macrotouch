using System;
using System.Drawing;
using System.Windows.Forms;
using MacroTouch.Ui;

namespace MacroTouch
{
    public partial class MainForm
    {
        private IconButton btnCompactPrepare, btnCompactPrepare2;

        private void InitializeCompactPreparation()
        {
            btnCompactPrepare = NewCompactPreparationButton(0);
            btnCompactPrepare2 = NewCompactPreparationButton(1);
        }

        private IconButton NewCompactPreparationButton(int row)
        {
            var button = new IconButton {
                Icon = Icons.Eye, Role = ButtonRole.Neutral, CornerRadius = 6,
                Visible = false, AccessibleName = "Preparar macro sem executar",
                FocusOnMouseDown = false
            };
            button.ApplyTheme(_theme);
            pnlCompact.Controls.Add(button);
            _tips.SetToolTip(button, "Conferir a imagem e os passos antes de rodar");
            button.Click += delegate { OpenCompactPreparation(row); };
            return button;
        }

        private bool CanOpenCompactPreparation(int index)
        {
            if (!_compact || index < 0 || index > 1 || (index == 1 && !TwoSlots) ||
                _recording || RunningCount != 0 || Probing || _dialogOpen || _cameraBusy || _disposedOrClosing) return false;
            var slot = StripSlot(index);
            return !slot.HasFlow && !slot.Running && CanPrepareMacro(slot.Macro);
        }

        private void OpenCompactPreparation(int row)
        {
            int index = CompactTwoRows ? row : _sel;
            if (!CanOpenCompactPreparation(index)) return;
            if (index != _sel) SelectSlot(index);
            // The existing presentation seam never changes the guide's
            // production behavior; it lets tests prove the row routing.
            if (PresentPreparationForTests != null) PresentPreparationForTests(index);
            else OpenPreparationGuide(index);
        }

        // Called after the line knows the key's real width. Returns the left
        // edge reserved for the key/guide/buttons, before the text's gap.
        private int PlaceCompactPreparation(Slot slot, int index, bool two, TextLabel key, IconButton stop, int centerY)
        {
            int before = key.Text.Length > 0 ? key.Left : stop.Left;
            var button = two && index == 1 ? btnCompactPrepare2 : btnCompactPrepare;
            if (button == null) return before;
            bool show = CanOpenCompactPreparation(index) && ReferenceEquals(slot, _slots[index]);
            button.Visible = show;
            button.Enabled = show;
            if (!show) { button.Bounds = Rectangle.Empty; return before; }
            button.Bounds = StripLayout.Preparation(two, before, centerY, Px);
            button.BringToFront();
            return button.Left;
        }

        private void HideCompactPreparation()
        {
            foreach (var button in new[] { btnCompactPrepare, btnCompactPrepare2 })
                if (button != null) { button.Visible = false; button.Bounds = Rectangle.Empty; }
        }
    }
}
