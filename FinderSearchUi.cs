// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Windows.Forms;

namespace Fm24Editor
{
    sealed class FinderSearchTextBox : TextBox
    {
        const int ImeStartComposition = 0x010D, ImeEndComposition = 0x010E, ImeNotify = 0x0282;
        const int CloseCandidate = 4, OpenCandidate = 5;
        bool composing, candidateOpen;

        internal bool ImeActive { get { return composing || candidateOpen; } }

        protected override bool IsInputKey(Keys keyData)
        {
            if (!ImeActive && keyData == Keys.Escape && TextLength > 0) return true;
            if (Parent is DirectoryBar && !ImeActive && (keyData == Keys.Enter || keyData == Keys.Down)) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyData == Keys.Escape && TextLength > 0 && !ImeActive)
            {
                Clear();
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void WndProc(ref Message message)
        {
            // Let the IME consume its candidate-selection Enter before accepting a search Enter.
            if (message.Msg == ImeStartComposition) composing = true;
            if (message.Msg == ImeNotify && message.WParam.ToInt32() == OpenCandidate) candidateOpen = true;
            base.WndProc(ref message);
            if (message.Msg == ImeEndComposition) composing = candidateOpen = false;
            if (message.Msg == ImeNotify && message.WParam.ToInt32() == CloseCandidate) candidateOpen = false;
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            composing = candidateOpen = false;
        }
    }

    sealed class FinderFilterBar : FlowLayoutPanel
    {
        internal Button SearchButton { get; set; }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (keyData == Keys.Enter && SubmitSearch(Control.FromChildHandle(message.HWnd))) return true;
            return base.ProcessCmdKey(ref message, keyData);
        }

        bool SubmitSearch(Control source)
        {
            if (source == null || SearchButton == null || !SearchButton.Enabled || !Contains(source)) return false;
            for (var control = source; control != this; control = control.Parent)
            {
                var text = control as FinderSearchTextBox;
                var choice = control as ComboBox;
                if (text != null) return !text.ImeActive && ClickSearch();
                if (choice != null) return !choice.DroppedDown && ClickSearch();
                if (control is NumericUpDown) return ClickSearch();
            }
            return false;
        }

        bool ClickSearch()
        {
            if (!SearchButton.CanSelect) return false;
            SearchButton.PerformClick();
            return true;
        }
    }
}
