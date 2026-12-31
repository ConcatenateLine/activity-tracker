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
        #nullable enable
        private readonly SQLiteDatabase _database;
        private Timer? _timer;
        private bool _wasIdle = false;
        private DateTime _idleStartedAt = DateTime.MinValue;
        private const int PollIntervalMs = 3000; // 3 seconds
        private readonly AppSettings _settings;


        public IdleDetector(SQLiteDatabase database, NotifyIcon trayIcon)
            : this(database, trayIcon, AppSettings.Load())
        {
        }
        
        public IdleDetector(SQLiteDatabase database, NotifyIcon trayIcon, AppSettings settings)
        {
            _database = database;
            _settings = settings;
            _ = trayIcon; // retained for call-site compatibility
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
                bool isIdleNow = idleTime.TotalMinutes >= _settings.IdleThresholdMinutes;

                if (isIdleNow && !_wasIdle)
                {
                    _wasIdle = true;
                    _idleStartedAt = DateTime.Now;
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
                if (!_settings.ShowResumeNotification)
                    return;

                var recentWork = _database.GetRecentAppActivity(4)
                    .Select(a => new ActivityTracker.UI.ResumeNotification.ActivityItem(
                        $"{a.AppName} - {Migration.UnprotectTitle(a.TitleEncrypted)}",
                        a.Timestamp, ActivityTracker.UI.ResumeNotification.ActivityKind.Work))
                    .ToList();

                var recentNotes = _database.GetRecentNotes(4)
                    .Select(n => new ActivityTracker.UI.ResumeNotification.ActivityItem(
                        n.Text, n.Timestamp, ActivityTracker.UI.ResumeNotification.ActivityKind.Note))
                    .ToList();

                var recentCopies = _database.GetRecentCopyActions(4)
                    .Select(c => new ActivityTracker.UI.ResumeNotification.ActivityItem(
                        c.Text, c.Timestamp, ActivityTracker.UI.ResumeNotification.ActivityKind.Copy))
                    .ToList();

                DateTime awayStartedAt = _idleStartedAt;
                if (_settings.AwayTimeSource == ResumeAwayTimeSource.LastInput)
                {
                    // "Last input" uses the OS-reported idle duration (keyboard/mouse).
                    // This can differ slightly from the detector's idle-start timestamp.
                    var idleTime = Win32Interop.GetSystemIdleTime();
                    awayStartedAt = DateTime.Now - idleTime;
                }
                if (awayStartedAt == DateTime.MinValue)
                    awayStartedAt = DateTime.Now;

                ActivityTracker.UI.ResumeNotification.ShowSingle(
                    recentWork, recentNotes, recentCopies,
                    awayStartedAt,
                    onViewAll: () => ActivityTracker.UI.ResumeWindow.ShowSingle(_database));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Resume toast error: {ex.Message}");

                // Fall back to the themed toast if the custom resume notch fails
                // for any reason (e.g. no primary screen in an unusual session state).
                ActivityTracker.UI.TrayToast.Show(
                    ActivityTracker.UI.TrayToastKind.Info,
                    "Welcome back!",
                    "Activity resumed.",
                    3000);
            }
        }
    }
}
