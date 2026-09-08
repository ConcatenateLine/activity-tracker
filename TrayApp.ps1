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
public class Win32Menu {
    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out POINT lpPoint);
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT {
        public int X;
        public int Y;
    }
}
public class DwmApi {
    [DllImport("dwmapi.dll")]
    public static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);
    [StructLayout(LayoutKind.Sequential)]
    public struct MARGINS {
        public int cxLeftWidth;
        public int cxRightWidth;
        public int cyTopHeight;
        public int cyBottomHeight;
    }
}
"@

# --- Paths (shared with ActivityTracker.ps1) -------------------------------
$InstallDir = Join-Path $env:LOCALAPPDATA "ActivityTracker"
$CmdLogPath = Join-Path $InstallDir "history.jsonl"
$AppLogPath = Join-Path $InstallDir "recent_apps.jsonl"
$MaxAppEntries = 5
$PollMs = 3000
$IdleThresholdMinutes = 3

if (-not (Test-Path $InstallDir)) { New-Item -Path $InstallDir -ItemType Directory -Force | Out-Null }
if (-not (Test-Path $CmdLogPath)) { New-Item -Path $CmdLogPath -ItemType File -Force | Out-Null }
if (-not (Test-Path $AppLogPath)) { New-Item -Path $AppLogPath -ItemType File -Force | Out-Null }

# --- Custom icon creation ---------------------------------------------------
function New-CustomIcon {
    $bitmap = New-Object System.Drawing.Bitmap 32, 32
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    
    # Background - light gray
    $graphics.Clear([System.Drawing.Color]::FromArgb(240, 240, 240))
    
    # Draw a stylized clock/activity symbol in professional blue
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(0, 120, 212), 3)
    $brush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(0, 120, 212))
    
    # Outer circle
    $graphics.DrawEllipse($pen, 4, 4, 24, 24)
    
    # Clock hands
    $graphics.DrawLine($pen, 16, 16, 16, 8)  # Hour hand
    $graphics.DrawLine($pen, 16, 16, 22, 16) # Minute hand
    
    # Center dot
    $graphics.FillEllipse($brush, 14, 14, 4, 4)
    
    # Convert to icon
    $icon = [System.Drawing.Icon]::FromHandle($bitmap.GetHicon())
    $graphics.Dispose()
    $bitmap.Dispose()
    return $icon
}

# --- Menu icon creation functions -------------------------------------------
function New-CmdIcon {
    $bitmap = New-Object System.Drawing.Bitmap 20, 20
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.Clear([System.Drawing.Color]::Transparent)
    
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(0, 120, 212), 2)
    $brush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(0, 120, 212))
    
    # Terminal square
    $graphics.DrawRectangle($pen, 2, 4, 16, 12)
    # Prompt symbol >
    $graphics.DrawLine($pen, 5, 10, 9, 14)
    $graphics.DrawLine($pen, 5, 14, 9, 10)
    $graphics.DrawLine($pen, 9, 14, 14, 14)
    
    $graphics.Dispose()
    return $bitmap
}

function New-NoteIcon {
    $bitmap = New-Object System.Drawing.Bitmap 20, 20
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.Clear([System.Drawing.Color]::Transparent)
    
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(0, 120, 212), 2)
    
    # Document rectangle
    $graphics.DrawRectangle($pen, 3, 2, 14, 16)
    # Lines
    $graphics.DrawLine($pen, 5, 6, 15, 6)
    $graphics.DrawLine($pen, 5, 10, 15, 10)
    $graphics.DrawLine($pen, 5, 14, 12, 14)
    
    $graphics.Dispose()
    return $bitmap
}

function New-ActivityIcon {
    $bitmap = New-Object System.Drawing.Bitmap 20, 20
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.Clear([System.Drawing.Color]::Transparent)
    
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(0, 120, 212), 2)
    $brush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(0, 120, 212))
    
    # Circle
    $graphics.DrawEllipse($pen, 2, 2, 16, 16)
    # Hands
    $graphics.DrawLine($pen, 10, 10, 10, 5)
    $graphics.DrawLine($pen, 10, 10, 14, 10)
    # Center dot
    $graphics.FillEllipse($brush, 9, 9, 2, 2)
    
    $graphics.Dispose()
    return $bitmap
}

function New-FolderIcon {
    $bitmap = New-Object System.Drawing.Bitmap 20, 20
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.Clear([System.Drawing.Color]::Transparent)
    
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(0, 120, 212), 2)
    
    # Folder shape
    $graphics.DrawLine($pen, 2, 6, 8, 6)
    $graphics.DrawLine($pen, 8, 6, 10, 4)
    $graphics.DrawLine($pen, 10, 4, 18, 4)
    $graphics.DrawLine($pen, 18, 4, 18, 16)
    $graphics.DrawLine($pen, 18, 16, 2, 16)
    $graphics.DrawLine($pen, 2, 16, 2, 6)
    
    $graphics.Dispose()
    return $bitmap
}

function New-ExitIcon {
    $bitmap = New-Object System.Drawing.Bitmap 20, 20
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.Clear([System.Drawing.Color]::Transparent)
    
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(200, 50, 50), 2)
    
    # X shape
    $graphics.DrawLine($pen, 5, 5, 15, 15)
    $graphics.DrawLine($pen, 15, 5, 5, 15)
    
    $graphics.Dispose()
    return $bitmap
}

function New-AddIcon {
    $bitmap = New-Object System.Drawing.Bitmap 20, 20
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.Clear([System.Drawing.Color]::Transparent)
    
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(0, 120, 212), 2)
    
    # Plus sign
    $graphics.DrawLine($pen, 10, 4, 10, 16)
    $graphics.DrawLine($pen, 4, 10, 16, 10)
    
    $graphics.Dispose()
    return $bitmap
}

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
    $form.Width = 700
    $form.Height = 550
    $form.StartPosition = "CenterScreen"
    $form.FormBorderStyle = "FixedDialog"
    $form.MaximizeBox = $false
    $form.MinimizeBox = $false
    $form.BackColor = [System.Drawing.Color]::FromArgb(245, 245, 245)
    
    # Header panel
    $headerPanel = New-Object System.Windows.Forms.Panel
    $headerPanel.Height = 50
    $headerPanel.Dock = "Top"
    $headerPanel.BackColor = [System.Drawing.Color]::FromArgb(0, 120, 212)
    
    $headerLabel = New-Object System.Windows.Forms.Label
    $headerLabel.Text = "Activity Tracker"
    $headerLabel.Font = New-Object System.Drawing.Font("Segoe UI", 12, [System.Drawing.FontStyle]::Bold)
    $headerLabel.ForeColor = [System.Drawing.Color]::White
    $headerLabel.Padding = New-Object System.Windows.Forms.Padding(15, 15, 0, 0)
    $headerLabel.Dock = "Fill"
    $headerPanel.Controls.Add($headerLabel)
    
    # Content text box
    $box = New-Object System.Windows.Forms.TextBox
    $box.Multiline = $true
    $box.ScrollBars = "Vertical"
    $box.ReadOnly = $true
    $box.Dock = "Fill"
    $box.Font = New-Object System.Drawing.Font("Segoe UI", 10)
    $box.BackColor = [System.Drawing.Color]::White
    $box.ForeColor = [System.Drawing.Color]::FromArgb(51, 51, 51)
    $box.Text = Get-ResumeText
    $box.Padding = New-Object System.Windows.Forms.Padding(15)
    $box.BorderStyle = "None"

    $form.Controls.Add($box)
    $form.Controls.Add($headerPanel)
    $form.Add_Shown({ $form.Activate() })
    [void]$form.ShowDialog()
}

function Show-NoteDialog {
    $form = New-Object System.Windows.Forms.Form
    $form.Text = "Add Note"
    $form.Width = 400
    $form.Height = 200
    $form.StartPosition = "CenterScreen"
    $form.FormBorderStyle = "FixedDialog"
    $form.MaximizeBox = $false
    $form.MinimizeBox = $false
    $form.BackColor = [System.Drawing.Color]::FromArgb(245, 245, 245)
    
    # Header panel
    $headerPanel = New-Object System.Windows.Forms.Panel
    $headerPanel.Height = 50
    $headerPanel.Dock = "Top"
    $headerPanel.BackColor = [System.Drawing.Color]::FromArgb(0, 120, 212)
    
    $headerLabel = New-Object System.Windows.Forms.Label
    $headerLabel.Text = "Add Note"
    $headerLabel.Font = New-Object System.Drawing.Font("Segoe UI", 12, [System.Drawing.FontStyle]::Bold)
    $headerLabel.ForeColor = [System.Drawing.Color]::White
    $headerLabel.Padding = New-Object System.Windows.Forms.Padding(15, 15, 0, 0)
    $headerLabel.Dock = "Fill"
    $headerPanel.Controls.Add($headerLabel)
    
    # Input text box
    $label = New-Object System.Windows.Forms.Label
    $label.Text = "What are you working on?"
    $label.Location = New-Object System.Drawing.Point(15, 65)
    $label.Size = New-Object System.Drawing.Size(360, 20)
    $label.Font = New-Object System.Drawing.Font("Segoe UI", 10)
    $label.ForeColor = [System.Drawing.Color]::FromArgb(51, 51, 51)
    
    $textBox = New-Object System.Windows.Forms.TextBox
    $textBox.Location = New-Object System.Drawing.Point(15, 90)
    $textBox.Size = New-Object System.Drawing.Size(350, 25)
    $textBox.Font = New-Object System.Drawing.Font("Segoe UI", 10)
    
    # OK button
    $okButton = New-Object System.Windows.Forms.Button
    $okButton.Text = "OK"
    $okButton.Location = New-Object System.Drawing.Point(220, 125)
    $okButton.Size = New-Object System.Drawing.Size(75, 30)
    $okButton.Font = New-Object System.Drawing.Font("Segoe UI", 10)
    $okButton.BackColor = [System.Drawing.Color]::FromArgb(0, 120, 212)
    $okButton.ForeColor = [System.Drawing.Color]::White
    $okButton.FlatStyle = "Flat"
    $okButton.DialogResult = [System.Windows.Forms.DialogResult]::OK
    
    # Cancel button
    $cancelButton = New-Object System.Windows.Forms.Button
    $cancelButton.Text = "Cancel"
    $cancelButton.Location = New-Object System.Drawing.Point(300, 125)
    $cancelButton.Size = New-Object System.Drawing.Size(75, 30)
    $cancelButton.Font = New-Object System.Drawing.Font("Segoe UI", 10)
    $cancelButton.FlatStyle = "Flat"
    $cancelButton.DialogResult = [System.Windows.Forms.DialogResult]::Cancel
    
    $form.Controls.Add($label)
    $form.Controls.Add($textBox)
    $form.Controls.Add($okButton)
    $form.Controls.Add($cancelButton)
    $form.Controls.Add($headerPanel)
    $form.AcceptButton = $okButton
    $form.CancelButton = $cancelButton
    
    $result = $form.ShowDialog()
    if ($result -eq [System.Windows.Forms.DialogResult]::OK -and $textBox.Text.Trim() -ne "") {
        $entry = [PSCustomObject]@{
            type = "note"
            time = (Get-Date -Format "yyyy-MM-dd HH:mm:ss")
            dir  = (Get-Location).Path
            text = $textBox.Text.Trim()
        }
        ($entry | ConvertTo-Json -Compress) | Add-Content -Path $CmdLogPath
        $script:TrayIcon.ShowBalloonTip(2000, "Noted", $textBox.Text.Trim(), [System.Windows.Forms.ToolTipIcon]::Info)
    }
}

# --- Tray icon and menu -----------------------------------------------------
$script:TrayIcon = New-Object System.Windows.Forms.NotifyIcon
$script:TrayIcon.Icon = New-CustomIcon
$script:TrayIcon.Text = "Activity Tracker"
$script:TrayIcon.Visible = $true

# Variables for idle detection
$script:lastActivityTime = $null
$script:wasIdle = $false

# Function to get last 5 log entries for menu (commands only, excluding notes)
function Get-RecentLogsForMenu {
    $logs = @()
    if (Test-Path $CmdLogPath) {
        $content = Get-Content $CmdLogPath -ErrorAction SilentlyContinue
        if ($content -and $content.Count -gt 0) {
            $logs = $content | Select-Object -Last 10 | ForEach-Object {
                try { $_ | ConvertFrom-Json } catch { $null }
            } | Where-Object { $_ -ne $null -and $_.cmd } | Select-Object -Last 5
        }
    }
    return $logs
}

# Function to get last 2 notes specifically
function Get-RecentNotesForMenu {
    $notes = @()
    if (Test-Path $CmdLogPath) {
        $content = Get-Content $CmdLogPath -ErrorAction SilentlyContinue
        if ($content -and $content.Count -gt 0) {
            $notes = $content | Select-Object -Last 20 | ForEach-Object {
                try { $_ | ConvertFrom-Json } catch { $null }
            } | Where-Object { $_ -ne $null -and $_.type -eq "note" } | Select-Object -Last 2
        }
    }
    return $notes
}

# Function to create a menu item panel
function New-MenuItemPanel {
    param(
        [System.Drawing.Bitmap]$icon,
        [string]$text,
        [string]$actionName,
        [bool]$enabled = $true,
        [bool]$highlighted = $false
    )
    
    $panel = New-Object System.Windows.Forms.Panel
    $panel.Height = 36
    $panel.Width = 280
    $panel.BackColor = if ($highlighted) { [System.Drawing.Color]::FromArgb(230, 245, 255) } else { [System.Drawing.Color]::White }
    
    # Icon
    $pictureBox = New-Object System.Windows.Forms.PictureBox
    $pictureBox.Image = $icon
    $pictureBox.Size = New-Object System.Drawing.Size(20, 20)
    $pictureBox.Location = New-Object System.Drawing.Point(10, 8)
    $pictureBox.SizeMode = "Zoom"
    $panel.Controls.Add($pictureBox)
    
    # Text label
    $label = New-Object System.Windows.Forms.Label
    $label.Text = $text
    $label.Location = New-Object System.Drawing.Point(40, 8)
    $label.Size = New-Object System.Drawing.Size(230, 20)
    $label.Font = New-Object System.Drawing.Font("Segoe UI", 9)
    $label.ForeColor = if ($enabled) { [System.Drawing.Color]::FromArgb(51, 51, 51) } else { [System.Drawing.Color]::Gray }
    $label.TextAlign = "MiddleLeft"
    $panel.Controls.Add($label)
    
    # Hover effect with smooth transition
    $panel.Add_MouseEnter({
        if ($enabled -and -not $highlighted) {
            $targetColor = [System.Drawing.Color]::FromArgb(229, 243, 255)
            $startColor = $this.BackColor
            $steps = 10
            $stepR = ($targetColor.R - $startColor.R) / $steps
            $stepG = ($targetColor.G - $startColor.G) / $steps
            $stepB = ($targetColor.B - $startColor.B) / $steps
            $currentStep = 0
            
            $hoverTimer = New-Object System.Windows.Forms.Timer
            $hoverTimer.Interval = 10
            $hoverTimer.Add_Tick({
                if ($currentStep -lt $steps) {
                    $newR = [Math]::Min(255, [Math]::Max(0, $startColor.R + ($stepR * $currentStep)))
                    $newG = [Math]::Min(255, [Math]::Max(0, $startColor.G + ($stepG * $currentStep)))
                    $newB = [Math]::Min(255, [Math]::Max(0, $startColor.B + ($stepB * $currentStep)))
                    $this.BackColor = [System.Drawing.Color]::FromArgb([int]$newR, [int]$newG, [int]$newB)
                    $currentStep++
                } else {
                    $this.BackColor = $targetColor
                    $hoverTimer.Stop()
                }
            })
            $hoverTimer.Start()
        }
    })
    $panel.Add_MouseLeave({
        if ($enabled -and -not $highlighted) {
            $targetColor = [System.Drawing.Color]::White
            $startColor = $this.BackColor
            $steps = 10
            $stepR = ($targetColor.R - $startColor.R) / $steps
            $stepG = ($targetColor.G - $startColor.G) / $steps
            $stepB = ($targetColor.B - $startColor.B) / $steps
            $currentStep = 0
            
            $hoverTimer = New-Object System.Windows.Forms.Timer
            $hoverTimer.Interval = 10
            $hoverTimer.Add_Tick({
                if ($currentStep -lt $steps) {
                    $newR = [Math]::Min(255, [Math]::Max(0, $startColor.R + ($stepR * $currentStep)))
                    $newG = [Math]::Min(255, [Math]::Max(0, $startColor.G + ($stepG * $currentStep)))
                    $newB = [Math]::Min(255, [Math]::Max(0, $startColor.B + ($stepB * $currentStep)))
                    $this.BackColor = [System.Drawing.Color]::FromArgb([int]$newR, [int]$newG, [int]$newB)
                    $currentStep++
                } else {
                    $this.BackColor = $targetColor
                    $hoverTimer.Stop()
                }
            })
            $hoverTimer.Start()
        }
    })
    
    # Click handler - execute action first, then close with animation
    if ($enabled -and $actionName) {
        $panel.Tag = $actionName
        $panel.Add_Click({
            $action = $this.Tag
            # Execute action first
            switch ($action) {
                "ShowResume" { Show-ResumeWindow }
                "AddNote" { Show-NoteDialog }
                "OpenLog" { Invoke-Item $InstallDir }
                "Exit" {
                    $script:TrayIcon.Visible = $false
                    $timer.Stop()
                    [System.Windows.Forms.Application]::Exit()
                }
            }
            # Then close the form with animation
            if ($script:menuForm) {
                Close-MenuWithAnimation -form $script:menuForm
                $script:menuForm = $null
            }
        })
        $label.Tag = $actionName
        $label.Add_Click({
            $action = $this.Tag
            switch ($action) {
                "ShowResume" { Show-ResumeWindow }
                "AddNote" { Show-NoteDialog }
                "OpenLog" { Invoke-Item $InstallDir }
                "Exit" {
                    $script:TrayIcon.Visible = $false
                    $timer.Stop()
                    [System.Windows.Forms.Application]::Exit()
                }
            }
            if ($script:menuForm) {
                Close-MenuWithAnimation -form $script:menuForm
                $script:menuForm = $null
            }
        })
        $pictureBox.Tag = $actionName
        $pictureBox.Add_Click({
            $action = $this.Tag
            switch ($action) {
                "ShowResume" { Show-ResumeWindow }
                "AddNote" { Show-NoteDialog }
                "OpenLog" { Invoke-Item $InstallDir }
                "Exit" {
                    $script:TrayIcon.Visible = $false
                    $timer.Stop()
                    [System.Windows.Forms.Application]::Exit()
                }
            }
            if ($script:menuForm) {
                Close-MenuWithAnimation -form $script:menuForm
                $script:menuForm = $null
            }
        })
        $panel.Cursor = [System.Windows.Forms.Cursors]::Hand
    }
    
    return $panel
}

# Function to create a separator line
function New-SeparatorPanel {
    $panel = New-Object System.Windows.Forms.Panel
    $panel.Height = 1
    $panel.Width = 280
    $panel.BackColor = [System.Drawing.Color]::FromArgb(208, 208, 208)
    return $panel
}

# Function to create section header
function New-SectionHeaderPanel {
    param([string]$text)
    
    $panel = New-Object System.Windows.Forms.Panel
    $panel.Height = 28
    $panel.Width = 280
    $panel.BackColor = [System.Drawing.Color]::FromArgb(245, 245, 245)
    
    $label = New-Object System.Windows.Forms.Label
    $label.Text = $text
    $label.Location = New-Object System.Drawing.Point(10, 5)
    $label.Size = New-Object System.Drawing.Size(260, 18)
    $label.Font = New-Object System.Drawing.Font("Segoe UI", 8, [System.Drawing.FontStyle]::Bold)
    $label.ForeColor = [System.Drawing.Color]::FromArgb(102, 102, 102)
    $label.TextAlign = "MiddleLeft"
    $panel.Controls.Add($label)
    
    return $panel
}

# Animation functions for menu
function Show-MenuWithAnimation {
    param($form)
    $form.Opacity = 0
    $form.Show()
    
    $timer = New-Object System.Windows.Forms.Timer
    $timer.Interval = 15
    $step = 0.1
    $timer.Add_Tick({
        if ($form.Opacity -lt 1) {
            $form.Opacity = [Math]::Min(1, $form.Opacity + $step)
        } else {
            $timer.Stop()
        }
    })
    $timer.Start()
}

function Close-MenuWithAnimation {
    param($form)
    $timer = New-Object System.Windows.Forms.Timer
    $timer.Interval = 15
    $step = 0.15
    $timer.Add_Tick({
        if ($form.Opacity -gt 0) {
            $form.Opacity = [Math]::Max(0, $form.Opacity - $step)
        } else {
            $timer.Stop()
            $form.Close()
        }
    })
    $timer.Start()
}

# Function to build enhanced dropdown menu
function Show-EnhancedMenu {
    param(
        [System.Drawing.Point]$mousePos
    )
    
    # Create popup form
    $form = New-Object System.Windows.Forms.Form
    $form.Text = ""
    $form.FormBorderStyle = "None"
    $form.ShowInTaskbar = $false
    $form.TopMost = $true
    $form.StartPosition = "Manual"
    $form.BackColor = [System.Drawing.Color]::White
    $form.Width = 300
    
    # Add shadow effect using DWM
    $margins = New-Object DwmApi+MARGINS
    $margins.cxLeftWidth = -1
    $margins.cxRightWidth = -1
    $margins.cyTopHeight = -1
    $margins.cyBottomHeight = -1
    $form.Add_Shown({
        [DwmApi]::DwmExtendFrameIntoClientArea($this.Handle, [ref]$margins) | Out-Null
    })
    
    # Add border
    $form.Add_Paint({
        $graphics = $_.Graphics
        $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(208, 208, 208), 1)
        $graphics.DrawRectangle($pen, 0, 0, $this.Width - 1, $this.Height - 1)
        $pen.Dispose()
    })
    
    # Store form reference globally
    $script:menuForm = $form
    $script:menuClosing = $false
    
    # Main panel for content
    $mainPanel = New-Object System.Windows.Forms.Panel
    $mainPanel.Dock = "Fill"
    $mainPanel.BackColor = [System.Drawing.Color]::White
    $mainPanel.Padding = New-Object System.Windows.Forms.Padding(10)
    $form.Controls.Add($mainPanel)
    
    $yPos = 0
    
    # Section 1: Recent Activity (Last 5 logs)
    $recentLogs = Get-RecentLogsForMenu
    if ($recentLogs.Count -gt 0) {
        $header = New-SectionHeaderPanel -text "RECENT ACTIVITY"
        $header.Location = New-Object System.Drawing.Point(0, $yPos)
        $mainPanel.Controls.Add($header)
        $yPos += $header.Height
        
        foreach ($log in $recentLogs) {
            $icon = if ($log.type -eq "note") { New-NoteIcon } else { New-CmdIcon }
            $prefix = if ($log.type -eq "note") { "NOTE:" } else { "CMD:" }
            $text = if ($log.type -eq "note") { $log.text } else { $log.cmd }
            $timestamp = $log.time.Substring(11)
            $displayText = "$timestamp $prefix $(if ($text.Length -gt 50) { $text.Substring(0, 50) + "..." } else { $text })"
            
            $item = New-MenuItemPanel -icon $icon -text $displayText -enabled $false
            $item.Location = New-Object System.Drawing.Point(0, $yPos)
            $mainPanel.Controls.Add($item)
            $yPos += $item.Height
        }
        
        $separator = New-SeparatorPanel
        $separator.Location = New-Object System.Drawing.Point(0, $yPos)
        $mainPanel.Controls.Add($separator)
        $yPos += $separator.Height + 5
    }
    
    # Section 2: Last 2 Notes (highlighted)
    $recentNotes = Get-RecentNotesForMenu
    if ($recentNotes.Count -gt 0) {
        $header = New-SectionHeaderPanel -text "RECENT NOTES"
        $header.Location = New-Object System.Drawing.Point(0, $yPos)
        $mainPanel.Controls.Add($header)
        $yPos += $header.Height
        
        foreach ($note in $recentNotes) {
            $icon = New-NoteIcon
            $timestamp = $note.time.Substring(11)
            $displayText = "$timestamp $(if ($note.text.Length -gt 50) { $note.text.Substring(0, 50) + "..." } else { $note.text })"
            
            $item = New-MenuItemPanel -icon $icon -text $displayText -actionName "ShowResume" -highlighted $true
            $item.Location = New-Object System.Drawing.Point(0, $yPos)
            $mainPanel.Controls.Add($item)
            $yPos += $item.Height
        }
        
        $separator = New-SeparatorPanel
        $separator.Location = New-Object System.Drawing.Point(0, $yPos)
        $mainPanel.Controls.Add($separator)
        $yPos += $separator.Height + 5
    }
    
    # Section 3: Standard Actions
    $itemResume = New-MenuItemPanel -icon (New-ActivityIcon) -text "Show Last Activity" -actionName "ShowResume"
    $itemResume.Location = New-Object System.Drawing.Point(0, $yPos)
    $mainPanel.Controls.Add($itemResume)
    $yPos += $itemResume.Height
    
    $itemNote = New-MenuItemPanel -icon (New-AddIcon) -text "Add Note..." -actionName "AddNote"
    $itemNote.Location = New-Object System.Drawing.Point(0, $yPos)
    $mainPanel.Controls.Add($itemNote)
    $yPos += $itemNote.Height
    
    $separator2 = New-SeparatorPanel
    $separator2.Location = New-Object System.Drawing.Point(0, $yPos)
    $mainPanel.Controls.Add($separator2)
    $yPos += $separator2.Height + 5
    
    $itemLog = New-MenuItemPanel -icon (New-FolderIcon) -text "Open Log Folder" -actionName "OpenLog"
    $itemLog.Location = New-Object System.Drawing.Point(0, $yPos)
    $mainPanel.Controls.Add($itemLog)
    $yPos += $itemLog.Height
    
    $itemExit = New-MenuItemPanel -icon (New-ExitIcon) -text "Exit" -actionName "Exit"
    $itemExit.Location = New-Object System.Drawing.Point(0, $yPos)
    $mainPanel.Controls.Add($itemExit)
    $yPos += $itemExit.Height
    
    # Set form height based on content
    $form.Height = $yPos + 15
    
    # Position form above cursor, centered horizontally
    $xPos = $mousePos.X - ($form.Width / 2)
    $yPos = $mousePos.Y - $form.Height - 5
    $form.Location = New-Object System.Drawing.Point([int]$xPos, [int]$yPos)
    
    # Ensure form doesn't go off-screen
    $screen = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    if ($form.Right -gt $screen.Right) {
        $form.Location = New-Object System.Drawing.Point($screen.Right - $form.Width, $form.Location.Y)
    }
    if ($form.Bottom -gt $screen.Bottom) {
        $form.Location = New-Object System.Drawing.Point($form.Location.X, $screen.Bottom - $form.Height)
    }
    if ($form.Top -lt $screen.Top) {
        $form.Location = New-Object System.Drawing.Point($form.Location.X, $mousePos.Y + 20)
    }
    if ($form.Left -lt $screen.Left) {
        $form.Location = New-Object System.Drawing.Point($screen.Left, $form.Location.Y)
    }
    
    # Show with fade-in animation
    Show-MenuWithAnimation -form $form
    
    # Auto-close timeout (30 seconds)
    $closeTimer = New-Object System.Windows.Forms.Timer
    $closeTimer.Interval = 30000
    $closeTimer.Add_Tick({
        Close-MenuWithAnimation -form $form
    })
    $closeTimer.Start()
    
    # Reset timer on mouse move
    $form.Add_MouseMove({
        $closeTimer.Stop()
        $closeTimer.Start()
    })
    
    # Click outside detection
    $outsideTimer = New-Object System.Windows.Forms.Timer
    $outsideTimer.Interval = 100
    $outsideTimer.Add_Tick({
        $mousePos = [System.Windows.Forms.Control]::MousePosition
        $formRect = $form.RectangleToScreen($form.ClientRectangle)
        
        if (-not $formRect.Contains($mousePos)) {
            if ([System.Windows.Forms.Control]::MouseButtons -ne [System.Windows.Forms.MouseButtons]::None) {
                $outsideTimer.Stop()
                $closeTimer.Stop()
                Close-MenuWithAnimation -form $form
            }
        }
    })
    $outsideTimer.Start()
    
    # Close on Escape key
    $form.Add_KeyDown({
        if ($_.KeyCode -eq [System.Windows.Forms.Keys]::Escape) {
            $outsideTimer.Stop()
            $closeTimer.Stop()
            Close-MenuWithAnimation -form $form
        }
    })
    
    $form.Add_FormClosed({ 
        $script:menuClosing = $false
        $outsideTimer.Stop()
        $closeTimer.Stop()
    })
}

# Right-click context menu with base actions
$contextMenu = New-Object System.Windows.Forms.ContextMenuStrip
$itemResume = $contextMenu.Items.Add("Show Last Activity")
$itemNote = $contextMenu.Items.Add("Add Note...")
[void]$contextMenu.Items.Add("-")
$itemLog = $contextMenu.Items.Add("Open Log Folder")
$itemExit = $contextMenu.Items.Add("Exit")

$itemResume.Add_Click({ Show-ResumeWindow })
$itemNote.Add_Click({ Show-NoteDialog })
$itemLog.Add_Click({ Invoke-Item $InstallDir })
$itemExit.Add_Click({
    $script:TrayIcon.Visible = $false
    $timer.Stop()
    [System.Windows.Forms.Application]::Exit()
})

$script:TrayIcon.ContextMenuStrip = $contextMenu

# Left-click handler for enhanced menu
$script:TrayIcon.Add_Click({
    if ($_.Button -eq [System.Windows.Forms.MouseButtons]::Left) {
        $mousePos = [System.Windows.Forms.Control]::MousePosition
        Show-EnhancedMenu -mousePos $mousePos
    }
})

# Double-click still shows resume window
$script:TrayIcon.Add_DoubleClick({ Show-ResumeWindow })

$script:TrayIcon.ShowBalloonTip(1500, "Activity Tracker", "Running in the background.", [System.Windows.Forms.ToolTipIcon]::Info)

# --- Background polling via a UI timer (keeps the tray message loop alive) -
$lastKey = $null
$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = $PollMs
$timer.Add_Tick({
    try {
        # Check for idle detection based on command log
        if ((Get-Item $CmdLogPath).Length -gt 0) {
            $lastLog = Get-Content $CmdLogPath -Tail 1 | ForEach-Object {
                try { $_ | ConvertFrom-Json } catch { $null }
            } | Where-Object { $_ -ne $null }
            
            if ($lastLog) {
                $currentLastTime = [datetime]$lastLog.time
                
                if ($script:lastActivityTime -eq $null) {
                    $script:lastActivityTime = $currentLastTime
                } else {
                    $timeDiff = ($currentLastTime - $script:lastActivityTime).TotalMinutes
                    
                    # Check if we were idle and now have new activity
                    if ($timeDiff -gt $IdleThresholdMinutes -and -not $script:wasIdle) {
                        $script:wasIdle = $true
                    } elseif ($timeDiff -le $IdleThresholdMinutes -and $script:wasIdle) {
                        # User returned from idle - show popup
                        $script:wasIdle = $false
                        
                        # Get last 3 logs before the idle period
                        $recentLogs = Get-Content $CmdLogPath -Tail 10 | ForEach-Object {
                            try { $_ | ConvertFrom-Json } catch { $null }
                        } | Where-Object { $_ -ne $null } | Select-Object -Last 3
                        
                        if ($recentLogs.Count -gt 0) {
                            $summary = ($recentLogs | ForEach-Object {
                                $prefix = if ($_.type -eq "note") { "NOTE:" } else { "CMD:" }
                                $text = if ($_.type -eq "note") { $_.text } else { $_.cmd }
                                "$prefix $text"
                            }) -join "`n"
                            
                            $script:TrayIcon.ShowBalloonTip(5000, "Welcome back!", "Last activity:`n$summary", [System.Windows.Forms.ToolTipIcon]::Info)
                        }
                    }
                    
                    $script:lastActivityTime = $currentLastTime
                }
            }
        }
        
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
