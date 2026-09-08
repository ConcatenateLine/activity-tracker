# =========================================================================
# ActivityTracker.ps1
# Tracks your terminal activity so you can instantly resume after an
# interruption: last commands run, last directory, recently touched files,
# your last 5 app/window switches, and any notes you left yourself.
#
# INSTALL (manual):
#   1. Save this file to, e.g., %LOCALAPPDATA%\ActivityTracker\ActivityTracker.ps1
#   2. Open your PowerShell profile:  notepad $PROFILE
#      (if missing, run: New-Item -Path $PROFILE -ItemType File -Force)
#   3. Add this line at the bottom (adjust the path):
#        . "$env:LOCALAPPDATA\ActivityTracker\ActivityTracker.ps1"
#   4. Restart PowerShell (or run: . $PROFILE)
#
#   Easier: just run Install.ps1, which does all of this for you.
#
# USE:
#   resume            -> shows what you were last doing
#   note "some text"  -> leave yourself a breadcrumb before you step away
#   activity-log      -> opens the raw (encrypted) log file
# =========================================================================

$Global:ActivityLogDir  = Join-Path $env:LOCALAPPDATA "ActivityTracker"
$Global:ActivityLogPath = Join-Path $ActivityLogDir "history.jsonl"
$Global:AppLogPath      = Join-Path $ActivityLogDir "recent_apps.jsonl"

if (-not (Test-Path $ActivityLogDir)) {
    New-Item -Path $ActivityLogDir -ItemType Directory -Force | Out-Null
}
if (-not (Test-Path $ActivityLogPath)) {
    New-Item -Path $ActivityLogPath -ItemType File -Force | Out-Null
}

# --- DPAPI decryption ------------------------------------------------------
# AppActivityWatcher.ps1 encrypts window titles with the Windows Data
# Protection API, scoped to the currently logged-in user. Decryption only
# works when run as that same Windows account -- there's no key file
# involved, so nothing can be copied off this machine to read the titles.
Add-Type -AssemblyName System.Security

function local:Unprotect-Title {
    param([string]$Encoded)
    try {
        $bytes = [Convert]::FromBase64String($Encoded)
        $plain = [System.Security.Cryptography.ProtectedData]::Unprotect(
            $bytes, $null, [System.Security.Cryptography.DataProtectionScope]::CurrentUser
        )
        return [System.Text.Encoding]::UTF8.GetString($plain)
    } catch {
        return "(unreadable - different user/machine, or corrupted entry)"
    }
}

# --- Log every command automatically via the prompt function --------------
# PowerShell calls `prompt` after every command you run, so this is a
# reliable hook without needing external modules.
function global:prompt {
    $last = Get-History -Count 1
    if ($last -and $last.CommandLine -ne $Global:__LastLoggedCmd) {
        $Global:__LastLoggedCmd = $last.CommandLine
        $entry = [PSCustomObject]@{
            type = "cmd"
            time = (Get-Date -Format "yyyy-MM-dd HH:mm:ss")
            dir  = (Get-Location).Path
            cmd  = $last.CommandLine
        }
        try {
            ($entry | ConvertTo-Json -Compress) | Add-Content -Path $Global:ActivityLogPath -ErrorAction Stop
        } catch {
            # Never let logging failures break the shell prompt itself
        }
    }
    "PS $($executionContext.SessionState.Path.CurrentLocation)$('>' * ($nestedPromptLevel + 1)) "
}

# --- Leave yourself a manual note (context/why, not just what) ------------
function global:note {
    param(
        [Parameter(Mandatory = $true, ValueFromRemainingArguments = $true)]
        [string[]]$Message
    )
    $text = $Message -join " "
    $entry = [PSCustomObject]@{
        type = "note"
        time = (Get-Date -Format "yyyy-MM-dd HH:mm:ss")
        dir  = (Get-Location).Path
        text = $text
    }
    ($entry | ConvertTo-Json -Compress) | Add-Content -Path $Global:ActivityLogPath
    Write-Host "Noted: $text" -ForegroundColor Green
}

# --- Show a "what was I doing" summary -------------------------------------
function global:resume {
    param(
        [int]$Commands = 8,
        [int]$Files = 8
    )

    $haveCmdLog = (Test-Path $Global:ActivityLogPath) -and (Get-Item $Global:ActivityLogPath).Length -gt 0
    $haveAppLog = (Test-Path $Global:AppLogPath) -and (Get-Item $Global:AppLogPath).Length -gt 0

    if (-not $haveCmdLog -and -not $haveAppLog) {
        Write-Host "No activity logged yet." -ForegroundColor Yellow
        return
    }

    $lines = @()
    if ($haveCmdLog) {
        $lines = Get-Content $Global:ActivityLogPath -Tail 200 | ForEach-Object {
            try { $_ | ConvertFrom-Json } catch { $null }
        } | Where-Object { $_ -ne $null }
    }

    if ($lines -and $lines.Count -gt 0) {
        $lastEntry = $lines[-1]
        $lastDir   = $lastEntry.dir
        $lastTime  = [datetime]$lastEntry.time
        $ago       = (Get-Date) - $lastTime

        Write-Host ""
        Write-Host "=== Resuming from $($ago.ToString('hh\:mm\:ss')) ago ===" -ForegroundColor Cyan
        Write-Host "Last directory: $lastDir" -ForegroundColor Cyan
        Write-Host ""

        $lastNote = $lines | Where-Object { $_.type -eq "note" } | Select-Object -Last 1
        if ($lastNote) {
            Write-Host "Last note: `"$($lastNote.text)`"  ($($lastNote.time))" -ForegroundColor Magenta
            Write-Host ""
        }
    } else {
        Write-Host ""
        Write-Host "=== No terminal activity logged yet ===" -ForegroundColor Cyan
        Write-Host ""
    }

    # Recent app/window switches (written by AppActivityWatcher.ps1, if running)
    if ($haveAppLog) {
        $apps = Get-Content $Global:AppLogPath | ForEach-Object {
            try { $_ | ConvertFrom-Json } catch { $null }
        } | Where-Object { $_ -ne $null }

        if ($apps -and $apps.Count -gt 0) {
            Write-Host "Last $($apps.Count) app/window switches:" -ForegroundColor White
            $apps | ForEach-Object {
                $plainTitle = Unprotect-Title -Encoded $_.title
                Write-Host ("  [{0}] {1} - {2}" -f $_.time.Substring(11), $_.app, $plainTitle)
            }
            Write-Host ""
        }
    }

    # Recent commands
    if ($lines -and $lines.Count -gt 0) {
        Write-Host "Last $Commands commands:" -ForegroundColor White
        $lines | Where-Object { $_.type -eq "cmd" } | Select-Object -Last $Commands | ForEach-Object {
            Write-Host ("  [{0}] {1}" -f $_.time.Substring(11), $_.cmd)
        }
        Write-Host ""

        $lastEntry = $lines[-1]
        $lastDir = $lastEntry.dir
        if (Test-Path $lastDir) {
            Write-Host "Recently modified files in $lastDir :" -ForegroundColor White
            try {
                Get-ChildItem -Path $lastDir -File -Recurse -ErrorAction SilentlyContinue |
                    Sort-Object LastWriteTime -Descending |
                    Select-Object -First $Files |
                    ForEach-Object { Write-Host ("  {0}  {1}" -f $_.LastWriteTime, $_.FullName) }
            } catch {
                Write-Host "  (couldn't scan directory)" -ForegroundColor DarkGray
            }
            Write-Host ""

            $gitDir = Join-Path $lastDir ".git"
            if (Test-Path $gitDir) {
                Write-Host "Git status ($lastDir):" -ForegroundColor White
                Push-Location $lastDir
                git status --short
                Pop-Location
                Write-Host ""
            }
        }
    }
}

# --- Quick shortcut to open the raw (encrypted) log ------------------------
function global:activity-log {
    notepad $Global:ActivityLogPath
}
