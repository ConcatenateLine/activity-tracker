using System;
using System.Linq;
using System.Windows.Forms;
using ActivityTracker.Database;
using ActivityTracker.Win32;
using Timer = System.Windows.Forms.Timer;

namespace ActivityTracker.Tracking
{
    public class IdleDetector
    {
        private readonly SQLiteDatabase _database;
        private readonly NotifyIcon _trayIcon;
        private Timer? _timer;
        private bool _wasIdle = false;
        private const int PollIntervalMs = 500; // Check every 500ms
        private readonly double IdleThresholdMinutes = 0.5; // Consider idle after 0.5 minute

        public IdleDetector(SQLiteDatabase database, NotifyIcon trayIcon)
        {
            _database = database;
            _trayIcon = trayIcon;
        }

        public void Start()
        {
            _timer = new Timer { Interval = PollIntervalMs };
            _timer.Tick += OnTick;
            _timer.Start();
        }

        public void Stop()
        {
            _timer?.Stop();
            _timer?.Dispose();
        }

        private void OnTick(object? sender, EventArgs e)
        {
            try
            {
                // Real, system-wide idle time (keyboard/mouse), not derived
                // from the activity log - this is what actually tells us
                // whether the user is at the machine right now.
                var idleTime = Win32Interop.GetSystemIdleTime();
                bool isIdleNow = idleTime.TotalMinutes >= IdleThresholdMinutes;

                if (isIdleNow && !_wasIdle)
                {
                    _wasIdle = true;
                }
                else if (!isIdleNow && _wasIdle)
                {
                    // Input just resumed after being idle - show the resume toast.
                    _wasIdle = false;
                    ShowResumeToast();
                }
            }
            catch (Exception ex)
            {
                // Log error but continue running
                System.Diagnostics.Debug.WriteLine($"Idle detection error: {ex.Message}");
            }
        }

        private void ShowResumeToast()
        {
            try
            {
                var recentCommands = _database.GetRecentCommands(3)
                    .Select(c => c.Command)
                    .ToList();

                var recentNotes = _database.GetRecentNotes(3)
                    .Select(n => n.Text)
                    .ToList();

                var toast = new ActivityTracker.UI.ResumeNotification("Welcome back!", recentCommands, recentNotes);
                toast.ShowSlide();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Resume toast error: {ex.Message}");

                // Fall back to the balloon tip if the custom toast fails for any reason
                // (e.g. no primary screen available in an unusual session state).
                _trayIcon.ShowBalloonTip(5000, "Welcome back!", "Activity resumed.", ToolTipIcon.Info);
            }
        }
    }
}
