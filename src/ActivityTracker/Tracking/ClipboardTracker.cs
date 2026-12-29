using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ActivityTracker.Database;
using ActivityTracker.Win32;

namespace ActivityTracker.Tracking
{
    public class ClipboardTracker : NativeWindow, IDisposable
    {
        #nullable enable
        
        private const int WM_CLIPBOARDUPDATE = 0x031D;
        private readonly SQLiteDatabase _database;
        private bool _disposed;
        private readonly object _disposeLock = new object();
        private int _debugMessageCount = 0;
        private readonly string _logFilePath;

        /// <summary>Settings toggle — when false, clipboard changes are ignored.</summary>
        public bool Enabled { get; set; } = true;

        public ClipboardTracker(SQLiteDatabase database)
        {
            _database = database ?? throw new ArgumentNullException(nameof(database));
            
            var appDataPath = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ActivityTracker"
            );
            _logFilePath = System.IO.Path.Combine(appDataPath, "clipboard_debug.log");
            
            Log("=== ClipboardTracker initializing ===");
            
            // Create a hidden window to receive clipboard messages
            CreateHandle(new CreateParams());
            Log($"Handle created: {this.Handle}");
            
            if (this.Handle == IntPtr.Zero)
            {
                Log("ERROR: Failed to create window handle for clipboard tracking");
                throw new InvalidOperationException("Failed to create window handle for clipboard tracking");
            }
            
            bool listenerAdded = Win32Interop.AddClipboardFormatListener(this.Handle);
            Log($"Clipboard format listener added: {listenerAdded}");
            
            if (!listenerAdded)
            {
                int error = Marshal.GetLastWin32Error();
                Log($"ERROR: Failed to register clipboard listener: {error}");
                throw new InvalidOperationException($"Failed to register clipboard listener: {error}");
            }
            
            Log("=== ClipboardTracker initialized successfully ===");
        }
        
        private void Log(string message)
        {
            try
            {
                string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
                string logMessage = $"[{timestamp}] {message}";
                System.IO.File.AppendAllText(_logFilePath, logMessage + Environment.NewLine);
            }
            catch
            {
                // If logging fails, don't break the application
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_CLIPBOARDUPDATE)
            {
                if (!Enabled)
                {
                    base.WndProc(ref m);
                    return;
                }

                _debugMessageCount++;
                Log($"WM_CLIPBOARDUPDATE received (#{_debugMessageCount})");
                
                // Validate STA thread requirement for clipboard access
                var apartmentState = System.Threading.Thread.CurrentThread.GetApartmentState();
                Log($"Thread apartment state: {apartmentState}");
                
                if (apartmentState != System.Threading.ApartmentState.STA)
                {
                    Log("Not on STA thread, skipping clipboard access");
                    base.WndProc(ref m);
                    return;
                }
                
                try
                {
                    Log("Attempting to get clipboard text...");
                    string? text = Clipboard.GetText();
                    Log($"Got clipboard text: {(text != null ? text.Length + " chars" : "null")}");
                    
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        Log("Getting active app name...");
                        string appName = GetActiveAppName();
                        Log($"Active app: {appName}");
                        
                        Log("Adding copy action to database...");
                        _database.AddCopyAction(DateTime.Now, text, appName);
                        Log("Copy action added successfully");
                    }
                    else
                    {
                        Log("Clipboard text is null or whitespace, skipping");
                    }
                }
                catch (System.Runtime.InteropServices.ExternalException ex)
                {
                    Log($"ExternalException: {ex.Message}");
                    // Clipboard format not supported or access denied - ignore
                }
                catch (Exception ex)
                {
                    Log($"Unexpected exception: {ex.GetType().Name} - {ex.Message}");
                }
            }
            base.WndProc(ref m);
        }

        private string GetActiveAppName()
        {
            IntPtr hwnd = Win32Interop.GetForegroundWindow();
            Log($"Foreground window handle: {hwnd}");
            
            if (hwnd == IntPtr.Zero)
            {
                Log("No foreground window, returning Unknown");
                return "Unknown";
            }
            
            Win32Interop.GetWindowThreadProcessId(hwnd, out uint pid);
            Log($"Process ID: {pid}");

            try
            {
                using var process = System.Diagnostics.Process.GetProcessById((int)pid);
                string processName = process.ProcessName;
                Log($"Process name: {processName}");
                return processName;
            }
            catch (ArgumentException ex)
            {
                Log($"ArgumentException getting process: {ex.Message}");
                return "Unknown";
            }
            catch (InvalidOperationException ex)
            {
                Log($"InvalidOperationException getting process: {ex.Message}");
                return "Unknown";
            }
        }

        public void Dispose()
        {
            lock (_disposeLock)
            {
                if (!_disposed)
                {
                    if (this.Handle != IntPtr.Zero)
                    {
                        Win32Interop.RemoveClipboardFormatListener(this.Handle);
                    }
                    DestroyHandle();
                    _disposed = true;
                }
            }
        }
    }
}
