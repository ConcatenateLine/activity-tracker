using System;
using System.Drawing;
using System.Windows.Forms;
using ActivityTracker.Database;

namespace ActivityTracker.UI
{
    /// <summary>
    /// /REMOVE confirmation card per the page-05 spec: title, permanence
    /// warning, task preview row (priority chip + key + title) and
    /// Cancel·Esc / Delete task actions. Enter confirms, Esc cancels.
    /// Returns DialogResult.OK only when the user picks "Delete task".
    /// </summary>
    internal sealed class ConfirmRemoveDialog : Form
    {
        private const int DialogWidth = 480;
        private const int Pad = 16;

        public ConfirmRemoveDialog(TodoEntry todo)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            BackColor = UiStyle.Background;
            KeyPreview = true;
            ShowInTaskbar = false;

            int previewH = 42;
            int btnH = 34;
            ClientSize = new Size(DialogWidth, Pad + 22 + 4 + 16 + 10 + previewH + 18 + btnH + Pad);

            // Center horizontally, sit near the bottom like the other notch UI.
            var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
            Location = new Point(
                wa.Left + (wa.Width - DialogWidth) / 2,
                wa.Bottom - ClientSize.Height - 120);

            UiStyle.ApplyRoundedRegion(this, 14);

            int y = Pad;

            Controls.Add(MakeLabel("Delete this task?", AppFonts.Title, UiStyle.TextPrimary,
                new Rectangle(Pad, y, DialogWidth - Pad * 2, 22)));
            y += 26;

            Controls.Add(MakeLabel("/REMOVE is permanent — there is no undo.",
                AppFonts.Body, UiStyle.TextSecondary,
                new Rectangle(Pad, y, DialogWidth - Pad * 2, 16)));
            y += 16 + 10;

            // Task preview card.
            var preview = new Panel
            {
                Location = new Point(Pad, y),
                Size = new Size(DialogWidth - Pad * 2, previewH),
                BackColor = UiStyle.BackgroundAlt
            };
            UiStyle.ApplyRoundedRegion(preview, 8);
            Controls.Add(preview);

            var prioColor = PriorityColor(todo.Priority);
            var chip = new Panel
            {
                Location = new Point(10, (previewH - 14) / 2),
                Size = new Size(22, 14),
                BackColor = prioColor
            };
            UiStyle.ApplyRoundedRegion(chip, 3);
            chip.Controls.Add(new Label
            {
                Text = todo.Priority.Substring(0, 1).ToUpperInvariant(),
                Font = AppFonts.MicroBold,
                ForeColor = Color.White,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter
            });
            preview.Controls.Add(chip);

            preview.Controls.Add(new Label
            {
                Text = todo.ShortKey,
                Font = AppFonts.SectionLabel,
                ForeColor = UiStyle.TextPrimary,
                Location = new Point(38, 0),
                Size = new Size(60, previewH),
                TextAlign = ContentAlignment.MiddleLeft
            });
            preview.Controls.Add(new Label
            {
                Text = todo.Title,
                Font = AppFonts.Body,
                ForeColor = UiStyle.TextPrimary,
                Location = new Point(38 + 60 + 8, 0),
                Size = new Size(preview.Width - 38 - 60 - 8 - 10, previewH),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            });
            y += previewH + 18;

            // Buttons — right aligned.
            var cancel = MakeButton("Cancel · Esc", UiStyle.BackgroundAlt, UiStyle.TextPrimary,
                new Point(DialogWidth - Pad - 290, y), new Size(140, btnH));
            var delete = MakeButton("Delete task", UiStyle.PriorityCritical, Color.White,
                new Point(DialogWidth - Pad - 140, y), new Size(140, btnH));
            Controls.Add(cancel);
            Controls.Add(delete);

            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            delete.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            cancel.Select();

            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); e.Handled = true; }
                else if (e.KeyCode == Keys.Enter) { DialogResult = DialogResult.OK; Close(); e.Handled = true; }
            };
        }

        private static Label MakeLabel(string text, Font font, Color color, Rectangle bounds)
        {
            return new Label
            {
                Text = text,
                Font = font,
                ForeColor = color,
                Bounds = bounds,
                BackColor = Color.Transparent
            };
        }

        private static Panel MakeButton(string text, Color back, Color fore, Point loc, Size size)
        {
            var btn = new Panel
            {
                Location = loc,
                Size = size,
                BackColor = back,
                Cursor = Cursors.Hand
            };
            UiStyle.ApplyRoundedRegion(btn, 6);
            btn.Controls.Add(new Label
            {
                Text = text,
                Font = AppFonts.Body,
                ForeColor = fore,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter
            });
            btn.MouseEnter += (s, e) => btn.BackColor = ControlPaint.Light(back, 0.08f);
            btn.MouseLeave += (s, e) => btn.BackColor = back;
            return btn;
        }

        private static Color PriorityColor(string priority) => priority.ToLowerInvariant() switch
        {
            "critical" => UiStyle.PriorityCritical,
            "high" => UiStyle.PriorityHigh,
            "low" => UiStyle.PriorityLow,
            _ => UiStyle.PriorityMedium
        };
    }
}
