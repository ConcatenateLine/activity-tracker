using System;
using System.Drawing;
using System.Windows.Forms;

namespace ActivityTracker.UI
{
    public class SettingsForm : Form
    {
        #nullable enable
        
        private readonly NumericUpDown _idleThreshold;
        private readonly CheckBox _startWithWindows;
        private readonly Button _saveButton;
        private readonly Button _cancelButton;

        public AppSettings Settings { get; }

        public SettingsForm(AppSettings settings)
        {
            Settings = settings;

            Text = "Activity Tracker Settings";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            ClientSize = new Size(420, 210);

            var title = new Label
            {
                AutoSize = true,
                Text = "Activity Tracker Settings",
                Font = AppFonts.Title,
                Location = new Point(24, 20)
            };

            var idleLabel = new Label
            {
                AutoSize = true,
                Text = "Idle threshold",
                Font = AppFonts.Body,
                Location = new Point(24, 68)
            };

            _idleThreshold = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 120,
                Value = Math.Clamp(Settings.IdleThresholdMinutes, 1, 120),
                Location = new Point(190, 64),
                Width = 80
            };

            var minutesLabel = new Label
            {
                AutoSize = true,
                Text = "minutes",
                Font = AppFonts.Body,
                Location = new Point(278, 68)
            };

            _startWithWindows = new CheckBox
            {
                AutoSize = true,
                Text = "Start Activity Tracker with Windows",
                Checked = Settings.StartWithWindows,
                Location = new Point(24, 105),
                Font = AppFonts.Body
            };

            var helpLabel = new Label
            {
                AutoSize = false,
                Text = "When you stop using the keyboard or mouse for this amount\nof time, Activity Tracker considers you idle.",
                ForeColor = SystemColors.GrayText,
                Location = new Point(24, 133),
                Size = new Size(365, 40),
                Font = AppFonts.Body
            };

            _saveButton = new Button
            {
                Text = "Save",
                Location = new Point(234, 173),
                Size = new Size(75, 28),
                Font = AppFonts.Body
            };
            _saveButton.Click += SaveButton_Click;

            _cancelButton = new Button
            {
                Text = "Cancel",
                DialogResult = DialogResult.Cancel,
                Location = new Point(319, 173),
                Size = new Size(75, 28),
                Font = AppFonts.Body
            };

            Controls.AddRange(new Control[]
            {
                title,
                idleLabel,
                _idleThreshold,
                minutesLabel,
                _startWithWindows,
                helpLabel,
                _saveButton,
                _cancelButton
            });

            AcceptButton = _saveButton;
            CancelButton = _cancelButton;
        }

        private void SaveButton_Click(object? sender, EventArgs e)
        {
            Settings.IdleThresholdMinutes = (int)_idleThreshold.Value;
            Settings.StartWithWindows = _startWithWindows.Checked;

            if (Settings.Save(out var error))
            {
                DialogResult = DialogResult.OK;
            }
            else
            {
                // Themed toast replaces the native MessageBox from AppSettings.Save.
                TrayToast.Show(
                    TrayToastKind.Error,
                    "Could not save settings",
                    "%LOCALAPPDATA% is not writable or the settings file is locked. " +
                    "Your change was not applied." +
                    (string.IsNullOrWhiteSpace(error) ? "" : $"\n{error}"),
                    4000);
            }
        }
    }
}
