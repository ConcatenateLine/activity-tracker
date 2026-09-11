using System;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using ActivityTracker.Database;
using ActivityTracker.Win32;
using Timer = System.Windows.Forms.Timer;

namespace ActivityTracker.Tracking
{
    public class WindowTracker
    {
        #nullable enable
        private readonly SQLiteDatabase _database;
        private Timer? _timer;
        private string? _lastKey;
        private const int PollIntervalMs = 3000;
        private const int MaxAppEntries = 5;

        public WindowTracker(SQLiteDatabase database)
        {
            _database = database;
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
                var hwnd = Win32Interop.GetForegroundWindow();
                var sb = new StringBuilder(256);
                Win32Interop.GetWindowText(hwnd, sb, 256);
                var title = sb.ToString().Trim();

                uint procId = 0;
                Win32Interop.GetWindowThreadProcessId(hwnd, out procId);
                var procName = "unknown";
                try
                {
                    var process = Process.GetProcessById((int)procId);
                    procName = process.ProcessName;
                }
                catch
                {
                    // Process may have ended
                }

                var key = $"{procName}|{title}";

                if (key != _lastKey && !string.IsNullOrEmpty(title))
                {
                    _lastKey = key;

                    var encodedTitle = ProtectTitle(title);
                    if (!string.IsNullOrEmpty(encodedTitle))
                    {
                        _database.AddAppActivity(DateTime.Now, procName, encodedTitle);
                    }
                }
            }
            catch (Exception ex)
            {
                // Log error but continue running
                Debug.WriteLine($"Window tracking error: {ex.Message}");
            }
        }

        private static string ProtectTitle(string text)
        {
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                byte[] encrypted = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
                return Convert.ToBase64String(encrypted);
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
