# =========================================================================
# Install.ps1
# Sets up the whole activity tracker in one run:
#   1. Copies ActivityTracker.ps1 and TrayApp.ps1 to a permanent location
#      (%LOCALAPPDATA%\ActivityTracker)
#   2. Locks that folder down to your Windows account only (icacls)
#   3. Hooks ActivityTracker.ps1 into your PowerShell profile (for the
#      terminal 'resume' and 'note' commands)
#   4. Adds a shortcut to your Startup folder so TrayApp.ps1 launches at
#      logon, giving you a system tray icon with a menu (Show Last
#      Activity, Add Note, Open Log Folder, Exit) -- no admin rights needed
#
# USAGE:
#   Run this from the SAME folder as ActivityTracker.ps1 and TrayApp.ps1:
#       powershell -ExecutionPolicy Bypass -File .\Install.ps1
# =========================================================================

$ErrorActionPreference = "Stop"
$InstallDir = Join-Path $env:LOCALAPPDATA "ActivityTracker"

Write-Host "Installing to $InstallDir ..." -ForegroundColor Cyan

# --- 1. Copy scripts --------------------------------------------------
if (-not (Test-Path $InstallDir)) {
    New-Item -Path $InstallDir -ItemType Directory -Force | Out-Null
}

$sourceDir = $PSScriptRoot
Copy-Item -Path (Join-Path $sourceDir "ActivityTracker.ps1") -Destination $InstallDir -Force
Copy-Item -Path (Join-Path $sourceDir "TrayApp.ps1")          -Destination $InstallDir -Force

# --- 2. Lock the folder down to the current user only ------------------
# Removes inherited permissions and grants full control only to the
# currently logged-in account. This matters once log files exist in it.
try {
    icacls $InstallDir /inheritance:r | Out-Null
    icacls $InstallDir /grant:r "$($env:USERDOMAIN)\$($env:USERNAME):(OI)(CI)F" | Out-Null
    Write-Host "Secured folder permissions to current user only." -ForegroundColor Green
} catch {
    Write-Host "Warning: could not fully lock down folder permissions ($_)." -ForegroundColor Yellow
}

# --- 3. Hook into PowerShell profile ------------------------------------
$hookLine = ". `"$InstallDir\ActivityTracker.ps1`""

if (-not (Test-Path $PROFILE)) {
    New-Item -Path $PROFILE -ItemType File -Force | Out-Null
}

$profileContent = Get-Content $PROFILE -Raw -ErrorAction SilentlyContinue
if ($profileContent -notmatch [regex]::Escape($hookLine)) {
    Add-Content -Path $PROFILE -Value "`n# Activity Tracker`n$hookLine"
    Write-Host "Added Activity Tracker to your PowerShell profile." -ForegroundColor Green
} else {
    Write-Host "Profile already hooked in." -ForegroundColor Green
}

# --- 4. Add a Startup shortcut so the tray app launches at logon ---------
# (Using the Startup folder instead of Task Scheduler avoids needing admin
# rights -- Register-ScheduledTask can fail with "Access is denied" on a
# lot of setups unless PowerShell is run elevated.)
$trayAppPath = Join-Path $InstallDir "TrayApp.ps1"
$startupFolder = [Environment]::GetFolderPath("Startup")
$shortcutPath = Join-Path $startupFolder "ActivityTracker.lnk"

$wshShell = New-Object -ComObject WScript.Shell
$shortcut = $wshShell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = "powershell.exe"
$shortcut.Arguments = "-WindowStyle Hidden -NoProfile -ExecutionPolicy Bypass -File `"$trayAppPath`""
$shortcut.WorkingDirectory = $InstallDir
$shortcut.Description = "Activity Tracker tray app"
$shortcut.Save()

Write-Host "Added Startup shortcut: $shortcutPath" -ForegroundColor Green

# --- Start it now too, so you don't have to log off/on -------------------
Start-Process powershell.exe -WindowStyle Hidden -ArgumentList `
    "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", "`"$trayAppPath`""
Write-Host "Started the tray app for this session." -ForegroundColor Green

Write-Host ""
Write-Host "Done. Restart PowerShell (or run '. `$PROFILE') to load the 'resume' and 'note' commands." -ForegroundColor Cyan
