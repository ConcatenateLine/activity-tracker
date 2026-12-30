#nullable enable
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ActivityTracker.UI
{
    /// <summary>
    /// Drop-in replacement for the command TextBox: single line, plain-text only,
    /// and the text is colored by section (command, priority, project, ...).
    /// </summary>
    public class CommandInputBox : RichTextBox
    {
        private const int WM_SETREDRAW = 0x000B;
        private const int WM_PASTE = 0x0302;
        private const int EM_HIDESELECTION = 0x043F;
        private const int EM_GETSCROLLPOS = 0x04DD;
        private const int EM_SETSCROLLPOS = 0x04DE;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref Point lParam);

        private bool _highlighting;
        private string _lastText = string.Empty;

        public CommandInputBox()
        {
            Multiline = true;              // Enter is blocked below, so it stays one line
            WordWrap = false;
            ScrollBars = RichTextBoxScrollBars.None;
            BorderStyle = BorderStyle.None;
            DetectUrls = false;
            AutoWordSelection = false;
            AcceptsTab = false;
            EnableAutoDragDrop = false;
            BackColor = UiStyle.CardBackground;

            UiStyle.ThemeChanged += OnThemeChanged;
        }

        // ── Colors ────────────────────────────────────────────────────────────────

        private Color ColorFor(SyntaxKind kind) => SyntaxPalette.Get(kind, BackColor, ForeColor);   

        private void OnThemeChanged()
        {
            if (IsDisposed) return;
            ForeColor = UiStyle.TextPrimary;
            BackColor = UiStyle.CardBackground;
            ApplyHighlight();
        }

        // ── Highlighting ──────────────────────────────────────────────────────────

        public void ApplyHighlight()
        {
            if (_highlighting || !IsHandleCreated) return;

            _highlighting = true;
            int selStart = SelectionStart;
            int selLength = SelectionLength;
            var scroll = Point.Empty;

            try
            {
                SendMessage(Handle, EM_GETSCROLLPOS, IntPtr.Zero, ref scroll);
                SendMessage(Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);          // no flicker
                SendMessage(Handle, EM_HIDESELECTION, (IntPtr)1, IntPtr.Zero);

                SelectAll();
                SelectionColor = ForeColor;                                            // reset

                foreach (var token in CommandSyntax.Tokenize(Text))
                {
                    Select(token.Start, token.Length);
                    SelectionColor = ColorFor(token.Kind);
                }

                Select(selStart, selLength);                                           // restore caret
                _lastText = Text;
            }
            finally
            {
                SendMessage(Handle, EM_SETSCROLLPOS, IntPtr.Zero, ref scroll);
                SendMessage(Handle, EM_HIDESELECTION, IntPtr.Zero, IntPtr.Zero);
                SendMessage(Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
                Invalidate();
                _highlighting = false;
            }
        }

        protected override void OnTextChanged(EventArgs e)
        {
            // Formatting changes can raise TextChanged too; only react to real text edits
            if (_highlighting || Text == _lastText) return;

            ApplyHighlight();
            base.OnTextChanged(e);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyHighlight();
        }

        // ── Keep it a plain, single-line command box ──────────────────────────────

        protected override void OnKeyDown(KeyEventArgs e)
        {
            // Never insert a line break; the window's KeyDown handler still sees Enter
            if (e.KeyCode == Keys.Enter)
                e.SuppressKeyPress = true;

            base.OnKeyDown(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // RichEdit formatting shortcuts (bold, italic, alignment...) make no sense here
            switch (keyData)
            {
                case Keys.Control | Keys.B:
                case Keys.Control | Keys.I:
                case Keys.Control | Keys.U:
                case Keys.Control | Keys.E:
                case Keys.Control | Keys.L:
                case Keys.Control | Keys.R:
                case Keys.Control | Keys.J:
                    return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_PASTE)
            {
                // Paste as plain text on one line (no rich formatting, no line breaks)
                if (Clipboard.ContainsText())
                {
                    var text = Clipboard.GetText()
                        .Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
                    SelectedText = text;
                }
                return;
            }

            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                UiStyle.ThemeChanged -= OnThemeChanged;

            base.Dispose(disposing);
        }
    }
}