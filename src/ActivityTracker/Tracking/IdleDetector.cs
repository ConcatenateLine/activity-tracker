using System;
using System.Linq;
using System.Windows.Forms;
using ActivityTracker.Database;
using Timer = System.Windows.Forms.Timer;

namespace ActivityTracker.Tracking
{
    public class IdleDetector
    {
        private readonly SQLiteDatabase _database;
        private readonly NotifyIcon _trayIcon;
        private Timer? _timer;
        private DateTime? _lastActivityTime;
        private bool _wasIdle = false;
        private const int PollIntervalMs = 3000;
        private const int IdleThresholdMinutes = 3;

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
                var lastTimestamp = _database.GetLastCommandTimestamp();

                if (lastTimestamp.HasValue)
                {
                    if (_lastActivityTime == null)
                    {
                        _lastActivityTime = lastTimestamp.Value;
                    }
                    else
                    {
                        var timeDiff = (lastTimestamp.Value - _lastActivityTime.Value).TotalMinutes;

                        // Check if we were idle and now have new activity
                        if (timeDiff > IdleThresholdMinutes && !_wasIdle)
                        {
                            _wasIdle = true;
                        }
                        else if (timeDiff <= IdleThresholdMinutes && _wasIdle)
                        {
                            // User returned from idle - show popup
                            _wasIdle = false;

                            // Get last 3 logs before the idle period
                            var recentCommands = _database.GetRecentCommands(3);
                            var recentNotes = _database.GetRecentNotes(3);

                            if (recentCommands.Count > 0 || recentNotes.Count > 0)
                            {
                                var summary = string.Join("\n",
                                    recentCommands.Take(3).Select(c => $"CMD: {c.Command}").Concat(
                                    recentNotes.Take(3).Select(n => $"NOTE: {n.Text}")));

                                _trayIcon.ShowBalloonTip(5000, "Welcome back!", $"Last activity:\n{summary}", ToolTipIcon.Info);
                            }
                        }

                        _lastActivityTime = lastTimestamp.Value;
                    }
                }
            }
            catch (Exception ex)
            {
                // Log error but continue running
                System.Diagnostics.Debug.WriteLine($"Idle detection error: {ex.Message}");
            }
        }
    }
}
