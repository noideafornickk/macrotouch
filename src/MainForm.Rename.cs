using System;
using MacroTouch.Ui;

namespace MacroTouch
{
    public partial class MainForm
    {
        private bool ShowRecovery()
        {
            if (Sel.HasFlow || !Sel.Macro.IsRecovered) return false;
            SetStatus("Macro recuperado", _theme.Warning);
            lblInfo.Text = Macro.RecoveryHint;
            return true;
        }

        private bool EnsureRecoveryCopy()
        {
            if (!_macro.IsRecovered) return true;
            SaveCopy();
            return !_macro.IsRecovered;
        }

        // Keep the version written by SaveNew. CheckSource still reads the
        // file before editing or running, even after a temporary sharing lock.
        private static void LoadSavedInto(Slot slot, string path, Macro saved)
        {
            DropFlow(slot);
            slot.Macro = saved;
            slot.Path = path;
            slot.Dirty = false;
        }

        internal bool CanRenameControlSlot(int index)
        {
            if (index < 0 || index > 1 || (index == 1 && !TwoSlots) || _recording || RunningCount != 0 ||
                Probing || _cameraBusy || _dialogOpen || _disposedOrClosing) return false;
            var slot = _slots[index];
            return slot != null && !slot.HasFlow && slot.Macro != null && slot.Macro.HasContent &&
                !string.IsNullOrEmpty(slot.Path);
        }

        private void RenameControlSlot(int index)
        {
            if (!CanRenameControlSlot(index)) return;
            SelectSlot(index);
            var slot = _slots[index];
            if (slot.Macro.IsRecovered) { SaveCopy(); return; }
            if (slot.Dirty && !SaveSlot(index)) return;
            string path = slot.Path;
            string current = MacroName(slot);
            int answer = Ask(new ChoiceSpec {
                Title = "Renomear macro",
                Message = "Escolha o novo nome. Os fluxos que usam este macro acompanham a alteração.",
                TextValue = current, Placeholder = "Nome do macro",
                Buttons = new[] { "Cancelar", "Renomear" },
                Roles = new[] { ButtonRole.Neutral, ButtonRole.Accent },
                ButtonIcons = new[] { "", Icons.Pencil }
            });
            RefreshSlots();
            string wanted = (_askValue ?? "").Trim();
            if (answer != 1 || wanted.Length == 0 || MacroLibrary.Sanitize(wanted) == current) return;
            if (!CanRenameControlSlot(index) || !SamePath(slot.Path, path))
            { SetStatus("Nome não alterado", _theme.Warning); lblInfo.Text = "O macro daqui mudou. Tente renomear de novo."; return; }
            try
            {
                Macro saved;
                string renamed = MacroLibrary.Rename(path, wanted, out saved);
                if (AfterRenameForTests != null) AfterRenameForTests(renamed);
                bool persisted = ApplyLibraryMove(path, renamed, saved);
                RefreshAll();
                if (persisted)
                {
                    SetStatus("Macro renomeado", _theme.Text);
                    lblInfo.Text = "Nome atualizado para " + MacroName(slot) + ".";
                }
            }
            catch (Exception ex)
            {
                RefreshAll();
                SetStatus("Não consegui renomear", _theme.Warning);
                lblInfo.Text = ex.Message;
            }
        }
    }
}
