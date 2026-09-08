# =========================================================================
# TrayApp.ps1
# The activity watcher, now with a system tray icon UI instead of running
# invisibly. Right-click the tray icon for a menu, or double-click it for
# a quick resume view.
#
# This REPLACES AppActivityWatcher.ps1 as the thing Install.ps1 runs at
# logon -- it still does the same window polling and DPAPI encryption in
# the background, just with a visible tray icon on top.
#
# Menu:
#   Show Last Activity  -> opens a window with the same info as 'resume'
#   Add Note...          -> quick popup to jot what you're doing
#   Open Log Folder      -> opens the folder in Explorer
#   Exit                 -> stops the tray app and the watcher
#
# Manual run (for testing):
#   powershell -File "%LOCALAPPDATA%\ActivityTracker\TrayApp.ps1"
# =========================================================================

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Security
Add-Type -AssemblyName Microsoft.VisualBasic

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

# --- Paths (shared with ActivityTracker.ps1) -------------------------------
$InstallDir = Join-Path $env:LOCALAPPDATA "ActivityTracker"
$CmdLogPath = Join-Path $InstallDir "history.jsonl"
$AppLogPath = Join-Path $InstallDir "recent_apps.jsonl"
$MaxAppEntries = 5
$PollMs = 3000

if (-not (Test-Path $InstallDir)) { New-Item -Path $InstallDir -ItemType Directory -Force | Out-Null }
if (-not (Test-Path $CmdLogPath)) { New-Item -Path $CmdLogPath -ItemType File -Force | Out-Null }
if (-not (Test-Path $AppLogPath)) { New-Item -Path $AppLogPath -ItemType File -Force | Out-Null }

# --- DPAPI encrypt/decrypt --------------------------------------------------
function Protect-Title {
    param([string]$Text)
    try {
        $bytes = [System.Text.Encoding]::UTF8.GetBytes($Text)
        $enc = [System.Security.Cryptography.ProtectedData]::Protect(
            $bytes, $null, [System.Security.Cryptography.DataProtectionScope]::CurrentUser)
        return [Convert]::ToBase64String($enc)
    } catch { return $null }
}
function Unprotect-Title {
    param([string]$Encoded)
    try {
        $bytes = [Convert]::FromBase64String($Encoded)
        $plain = [System.Security.Cryptography.ProtectedData]::Unprotect(
            $bytes, $null, [System.Security.Cryptography.DataProtectionScope]::CurrentUser)
        return [System.Text.Encoding]::UTF8.GetString($plain)
    } catch { return "(unreadable)" }
}

# --- Build the same summary 'resume' shows, as plain text -------------------
function Get-ResumeText {
    $sb = New-Object System.Text.StringBuilder

    $cmdLines = @()
    if ((Get-Item $CmdLogPath).Length -gt 0) {
        $cmdLines = Get-Content $CmdLogPath -Tail 200 | ForEach-Object {
            try { $_ | ConvertFrom-Json } catch { $null }
        } | Where-Object { $_ -ne $null }
    }

    if ($cmdLines.Count -gt 0) {
        $lastEntry = $cmdLines[-1]
        $lastDir   = $lastEntry.dir
        $ago       = (Get-Date) - [datetime]$lastEntry.time
        [void]$sb.AppendLine("Resuming from $($ago.ToString('hh\:mm\:ss')) ago")
        [void]$sb.AppendLine("Last directory: $lastDir")
        [void]$sb.AppendLine("")

        $lastNote = $cmdLines | Where-Object { $_.type -eq "note" } | Select-Object -Last 1
        if ($lastNote) {
            [void]$sb.AppendLine("Last note: `"$($lastNote.text)`"  ($($lastNote.time))")
            [void]$sb.AppendLine("")
        }
    } else {
        [void]$sb.AppendLine("No terminal activity logged yet.")
        [void]$sb.AppendLine("")
    }

    if ((Get-Item $AppLogPath).Length -gt 0) {
        $apps = Get-Content $AppLogPath | ForEach-Object {
            try { $_ | ConvertFrom-Json } catch { $null }
        } | Where-Object { $_ -ne $null }

        if ($apps.Count -gt 0) {
            [void]$sb.AppendLine("Last $($apps.Count) app/window switches:")
            $apps | ForEach-Object {
                $plainTitle = Unprotect-Title -Encoded $_.title
                [void]$sb.AppendLine("  [$($_.time.Substring(11))] $($_.app) - $plainTitle")
            }
            [void]$sb.AppendLine("")
        }
    }

    if ($cmdLines.Count -gt 0) {
        [void]$sb.AppendLine("Last 8 commands:")
        $cmdLines | Where-Object { $_.type -eq "cmd" } | Select-Object -Last 8 | ForEach-Object {
            [void]$sb.AppendLine("  [$($_.time.Substring(11))] $($_.cmd)")
        }
        [void]$sb.AppendLine("")

        $lastDir = $cmdLines[-1].dir
        if (Test-Path $lastDir) {
            [void]$sb.AppendLine("Recently modified files in ${lastDir}:")
            Get-ChildItem -Path $lastDir -File -Recurse -ErrorAction SilentlyContinue |
                Sort-Object LastWriteTime -Descending | Select-Object -First 8 |
                ForEach-Object { [void]$sb.AppendLine("  $($_.LastWriteTime)  $($_.FullName)") }
            [void]$sb.AppendLine("")

            $gitDir = Join-Path $lastDir ".git"
            if (Test-Path $gitDir) {
                Push-Location $lastDir
                $status = git status --short | Out-String
                Pop-Location
                [void]$sb.AppendLine("Git status (${lastDir}):")
                [void]$sb.AppendLine($status)
            }
        }
    }

    return $sb.ToString()
}

function Show-ResumeWindow {
    $form = New-Object System.Windows.Forms.Form
    $form.Text = "Activity Tracker - Last Activity"
    $form.Width = 650
    $form.Height = 520
    $form.StartPosition = "CenterScreen"

    $box = New-Object System.Windows.Forms.TextBox
    $box.Multiline = $true
    $box.ScrollBars = "Vertical"
    $box.ReadOnly = $true
    $box.Dock = "Fill"
    $box.Font = New-Object System.Drawing.Font("Consolas", 10)
    $box.Text = Get-ResumeText

    $form.Controls.Add($box)
    $form.Add_Shown({ $form.Activate() })
    [void]$form.ShowDialog()
}

function Show-NoteDialog {
    $note = [Microsoft.VisualBasic.Interaction]::InputBox("What are you working on?", "Add Note", "")
    if ($note -and $note.Trim() -ne "") {
        $entry = [PSCustomObject]@{
            type = "note"
            time = (Get-Date -Format "yyyy-MM-dd HH:mm:ss")
            dir  = (Get-Location).Path
            text = $note.Trim()
        }
        ($entry | ConvertTo-Json -Compress) | Add-Content -Path $CmdLogPath
        $script:TrayIcon.ShowBalloonTip(2000, "Noted", $note.Trim(), [System.Windows.Forms.ToolTipIcon]::Info)
    }
}

# --- Tray icon and menu -----------------------------------------------------
$script:TrayIcon = New-Object System.Windows.Forms.NotifyIcon
$script:TrayIcon.Icon = [System.Drawing.SystemIcons]::Application
$script:TrayIcon.Text = "Activity Tracker"
$script:TrayIcon.Visible = $true

$menu = New-Object System.Windows.Forms.ContextMenuStrip
$itemResume = $menu.Items.Add("Show Last Activity")
$itemNote   = $menu.Items.Add("Add Note...")
[void]$menu.Items.Add("-")
$itemLog    = $menu.Items.Add("Open Log Folder")
$itemExit   = $menu.Items.Add("Exit")
$script:TrayIcon.ContextMenuStrip = $menu

$itemResume.Add_Click({ Show-ResumeWindow })
$itemNote.Add_Click({ Show-NoteDialog })
$itemLog.Add_Click({ Invoke-Item $InstallDir })
$script:TrayIcon.Add_DoubleClick({ Show-ResumeWindow })

$itemExit.Add_Click({
    $script:TrayIcon.Visible = $false
    $timer.Stop()
    [System.Windows.Forms.Application]::Exit()
})

$script:TrayIcon.ShowBalloonTip(1500, "Activity Tracker", "Running in the background.", [System.Windows.Forms.ToolTipIcon]::Info)

# --- Background polling via a UI timer (keeps the tray message loop alive) -
$lastKey = $null
$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = $PollMs
$timer.Add_Tick({
    try {
        $hwnd = [Win32ActivityWatcher]::GetForegroundWindow()
        $sb = New-Object System.Text.StringBuilder 256
        [Win32ActivityWatcher]::GetWindowText($hwnd, $sb, 256) | Out-Null
        $title = $sb.ToString().Trim()

        $procId = 0
        [Win32ActivityWatcher]::GetWindowThreadProcessId($hwnd, [ref]$procId) | Out-Null
        $procName = try { (Get-Process -Id $procId -ErrorAction Stop).ProcessName } catch { "unknown" }

        $key = "$procName|$title"

        if ($key -ne $script:lastKey -and $title -ne "") {
            $script:lastKey = $key

            $encodedTitle = Protect-Title -Text $title
            if ($null -ne $encodedTitle) {
                $entry = [PSCustomObject]@{
                    time  = (Get-Date -Format "yyyy-MM-dd HH:mm:ss")
                    app   = $procName
                    title = $encodedTitle
                }
                Add-Content -Path $AppLogPath -Value ($entry | ConvertTo-Json -Compress)

                $all = @(Get-Content $AppLogPath)
                if ($all.Count -gt $MaxAppEntries) {
                    $all[($all.Count - $MaxAppEntries)..($all.Count - 1)] | Set-Content -Path $AppLogPath
                }
            }
        }
    } catch {
        # Ignore transient errors and keep polling
    }
})
$timer.Start()

[System.Windows.Forms.Application]::Run()
