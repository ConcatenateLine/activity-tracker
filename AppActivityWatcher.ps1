# =========================================================================
# AppActivityWatcher.ps1
# HEADLESS ALTERNATIVE to TrayApp.ps1 -- same background window tracking
# and DPAPI encryption, but no tray icon or popups. Use this instead of
# TrayApp.ps1 if you'd rather have zero UI and just use the 'resume' and
# 'note' terminal commands. Install.ps1 uses TrayApp.ps1 by default; run
# this one manually / register it yourself if you prefer no tray icon.
#
# It NEVER logs keystrokes or content - only the app name and window title
# (e.g. "Code.exe - auth.py - MyProject"), and only when you switch to a
# different window than the one already logged.
#
# Keeps a rolling log of the LAST 5 SWITCHES ONLY. The trim to 5 entries
# only happens right after a new entry is written - so if you go idle,
# the file is never touched and your last known state is preserved exactly.
#
# Easiest setup: run Install.ps1, which copies this file, registers it as
# a scheduled task at logon, and secures the log folder automatically.
#
# Manual run (for testing):
#   powershell -File "%LOCALAPPDATA%\ActivityTracker\AppActivityWatcher.ps1"
# =========================================================================

Add-Type @"
using System;
using System.Runtime.InteropServices;
using System.Text;
public class Win32ActivityWatcher {
    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
}
"@

$Global:ActivityLogDir = Join-Path $env:LOCALAPPDATA "ActivityTracker"
$Global:AppLogPath     = Join-Path $ActivityLogDir "recent_apps.jsonl"
$MaxEntries            = 5
$PollSeconds           = 3

if (-not (Test-Path $ActivityLogDir)) {
    New-Item -Path $ActivityLogDir -ItemType Directory -Force | Out-Null
}
if (-not (Test-Path $AppLogPath)) {
    New-Item -Path $AppLogPath -ItemType File -Force | Out-Null
}

# --- DPAPI encryption -----------------------------------------------------
# Windows Data Protection API ties encryption to the currently logged-in
# Windows account. There is no key file to steal: the OS derives the key
# from your user profile's credentials. Only a process running as *you*
# (this session or a future one you log into) can decrypt these titles.
Add-Type -AssemblyName System.Security

function Protect-Title {
    param([string]$Text)
    try {
        $bytes = [System.Text.Encoding]::UTF8.GetBytes($Text)
        $encrypted = [System.Security.Cryptography.ProtectedData]::Protect(
            $bytes, $null, [System.Security.Cryptography.DataProtectionScope]::CurrentUser
        )
        return [Convert]::ToBase64String($encrypted)
    } catch {
        return $null   # if encryption fails, we skip logging that title rather than store plaintext
    }
}

$lastKey = $null

Write-Host "Watching active window every $PollSeconds s. Keeping last $MaxEntries switches. Ctrl+C to stop."

while ($true) {
    try {
        $hwnd = [Win32ActivityWatcher]::GetForegroundWindow()
        $sb = New-Object System.Text.StringBuilder 256
        [Win32ActivityWatcher]::GetWindowText($hwnd, $sb, 256) | Out-Null
        $title = $sb.ToString().Trim()

        $procId = 0
        [Win32ActivityWatcher]::GetWindowThreadProcessId($hwnd, [ref]$procId) | Out-Null
        $procName = try { (Get-Process -Id $procId -ErrorAction Stop).ProcessName } catch { "unknown" }

        $key = "$procName|$title"

        # Only act when the focused window actually changed, and it's not empty
        if ($key -ne $lastKey -and $title -ne "") {
            $lastKey = $key

            $encodedTitle = Protect-Title -Text $title
            if ($null -eq $encodedTitle) { continue }  # skip logging if encryption failed

            $entry = [PSCustomObject]@{
                time  = (Get-Date -Format "yyyy-MM-dd HH:mm:ss")
                app   = $procName
                title = $encodedTitle
            }
            Add-Content -Path $Global:AppLogPath -Value ($entry | ConvertTo-Json -Compress)

            # Trim to last N entries -- only runs here, i.e. only on real activity.
            # Idle time never touches this file, so state is conserved while away.
            $all = @(Get-Content $Global:AppLogPath)
            if ($all.Count -gt $MaxEntries) {
                $all[($all.Count - $MaxEntries)..($all.Count - 1)] | Set-Content -Path $Global:AppLogPath
            }
        }
    } catch {
        # Ignore transient errors (e.g. window closed mid-read) and keep polling
    }

    Start-Sleep -Seconds $PollSeconds
}
