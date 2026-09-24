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

            UiStyle.ThemeChanged += OnThemeChanged;
        }

        // ── Colors ────────────────────────────────────────────────────────────────

        private Color ColorFor(SyntaxKind kind)
        {
            bool dark = BackColor.GetBrightness() < 0.5f;

            return kind switch
            {
                SyntaxKind.Command  => dark ? Color.FromArgb(96, 165, 250)  : Color.FromArgb(0, 102, 204),   // blue
                SyntaxKind.Priority => dark ? Color.FromArgb(251, 146, 60)  : Color.FromArgb(217, 119, 6),   // orange
                SyntaxKind.Project  => dark ? Color.FromArgb(167, 139, 250) : Color.FromArgb(124, 58, 237),  // purple
                SyntaxKind.Context  => dark ? Color.FromArgb(196, 148, 98)  : Color.FromArgb(139, 90, 43),   // brown
                SyntaxKind.Due      => dark ? Color.FromArgb(74, 222, 128)  : Color.FromArgb(22, 163, 74),   // green
                SyntaxKind.Key      => dark ? Color.FromArgb(45, 212, 191)  : Color.FromArgb(13, 148, 136),  // teal
                SyntaxKind.Status   => dark ? Color.FromArgb(244, 114, 182) : Color.FromArgb(219, 39, 119),  // pink
                SyntaxKind.Error    => dark ? Color.FromArgb(248, 113, 113) : Color.FromArgb(220, 38, 38),   // red
                _                   => ForeColor
            };
        }

        private void OnThemeChanged()
        {
            if (IsDisposed) return;
            ForeColor = UiStyle.TextPrimary;
            BackColor = UiStyle.BackgroundAlt;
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