# =========================================================================
# ActivityTracker.psm1
# PowerShell module for terminal activity tracking
# Integrates with the C# ActivityTracker application
# =========================================================================

$Global:ActivityLogDir = Join-Path $env:LOCALAPPDATA "ActivityTracker"
$Global:ActivityDbPath = Join-Path $ActivityLogDir "activity.db"

if (-not (Test-Path $ActivityLogDir)) {
    New-Item -Path $ActivityLogDir -ItemType Directory -Force | Out-Null
}

# --- SQLite Helper Functions -----------------------------------------------

function Invoke-SqliteCommand {
    param(
        [string]$Query,
        [hashtable]$Parameters = @{}
    )
    
    $connectionString = "Data Source=$Global:ActivityDbPath"
    $connection = New-Object System.Data.SQLite.SQLiteConnection($connectionString)
    
    try {
        $connection.Open()
        $command = $connection.CreateCommand()
        $command.CommandText = $Query
        
        foreach ($param in $Parameters.GetEnumerator()) {
            $command.Parameters.AddWithValue($param.Key, $param.Value) | Out-Null
        }
        
        $reader = $command.ExecuteReader()
        $results = @()
        
        while ($reader.Read()) {
            $row = @{}
            for ($i = 0; $i -lt $reader.FieldCount; $i++) {
                $row[$reader.GetName($i)] = $reader[$i]
            }
            $results += [PSCustomObject]$row
        }
        
        return $results
    }
    finally {
        $connection.Close()
    }
}

function Invoke-SqliteNonQuery {
    param(
        [string]$Query,
        [hashtable]$Parameters = @{}
    )
    
    $connectionString = "Data Source=$Global:ActivityDbPath"
    $connection = New-Object System.Data.SQLite.SQLiteConnection($connectionString)
    
    try {
        $connection.Open()
        $command = $connection.CreateCommand()
        $command.CommandText = $Query
        
        foreach ($param in $Parameters.GetEnumerator()) {
            $command.Parameters.AddWithValue($param.Key, $param.Value) | Out-Null
        }
        
        $command.ExecuteNonQuery() | Out-Null
    }
    finally {
        $connection.Close()
    }
}

# --- Load SQLite Assembly --------------------------------------------------

try {
    Add-Type -Path "$PSScriptRoot\bin\Release\net6.0-windows\System.Data.SQLite.dll" -ErrorAction SilentlyContinue
} catch {
    # Try to load from GAC if available
    try {
        Add-Type -AssemblyName System.Data.SQLite -ErrorAction SilentlyContinue
    } catch {
        Write-Warning "System.Data.SQLite not found. Some features may not work."
    }
}

# --- Log every command automatically via the prompt function --------------

$Global:__LastLoggedCmd = $null

function global:prompt {
    $last = Get-History -Count 1
    if ($last -and $last.CommandLine -ne $Global:__LastLoggedCmd) {
        $Global:__LastLoggedCmd = $last.CommandLine
        
        $timestamp = (Get-Date -Format "yyyy-MM-dd HH:mm:ss")
        $directory = (Get-Location).Path
        $command = $last.CommandLine
        
        $query = @"
            INSERT INTO Commands (Timestamp, Directory, Command)
            VALUES (@timestamp, @directory, @command)
        "@
        
        $params = @{
            timestamp = $timestamp
            directory = $directory
            command = $command
        }
        
        try {
            Invoke-SqliteNonQuery -Query $query -Parameters $params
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
    
    $timestamp = (Get-Date -Format "yyyy-MM-dd HH:mm:ss")
    $directory = (Get-Location).Path
    
    $query = @"
        INSERT INTO Notes (Timestamp, Directory, Text)
        VALUES (@timestamp, @directory, @text)
    "@
    
    $params = @{
        timestamp = $timestamp
        directory = $directory
        text = $text
    }
    
    try {
        Invoke-SqliteNonQuery -Query $query -Parameters $params
        Write-Host "Noted: $text" -ForegroundColor Green
    } catch {
        Write-Error "Failed to save note: $_"
    }
}

# --- Show a "what was I doing" summary -------------------------------------

function global:resume {
    param(
        [int]$Commands = 8,
        [int]$Files = 8
    )

    $haveDb = Test-Path $Global:ActivityDbPath

    if (-not $haveDb) {
        Write-Host "No activity database found." -ForegroundColor Yellow
        return
    }

    # Get recent commands
    $recentCommands = Invoke-SqliteCommand -Query @"
        SELECT Timestamp, Directory, Command
        FROM Commands
        ORDER BY Timestamp DESC
        LIMIT 200
"@

    # Get recent app activity
    $recentApps = Invoke-SqliteCommand -Query @"
        SELECT Timestamp, AppName, TitleEncrypted
        FROM AppActivity
        ORDER BY Timestamp DESC
        LIMIT 5
"@

    if ($recentCommands.Count -eq 0 -and $recentApps.Count -eq 0) {
        Write-Host "No activity logged yet." -ForegroundColor Yellow
        return
    }

    if ($recentCommands.Count -gt 0) {
        $lastEntry = $recentCommands[0]
        $lastDir = $lastEntry.Directory
        $lastTime = [DateTime]$lastEntry.Timestamp
        $ago = (Get-Date) - $lastTime

        Write-Host ""
        Write-Host "=== Resuming from $($ago.ToString('hh\:mm\:ss')) ago ===" -ForegroundColor Cyan
        Write-Host "Last directory: $lastDir" -ForegroundColor Cyan
        Write-Host ""

        # Get last note
        $lastNote = Invoke-SqliteCommand -Query @"
            SELECT Timestamp, Text
            FROM Notes
            ORDER BY Timestamp DESC
            LIMIT 1
"@

        if ($lastNote.Count -gt 0) {
            Write-Host "Last note: `"$($lastNote[0].Text)`"  ($($lastNote[0].Timestamp))" -ForegroundColor Magenta
            Write-Host ""
        }
    } else {
        Write-Host ""
        Write-Host "=== No terminal activity logged yet ===" -ForegroundColor Cyan
        Write-Host ""
    }

    # Recent app/window switches
    if ($recentApps.Count -gt 0) {
        Write-Host "Last $($recentApps.Count) app/window switches:" -ForegroundColor White
        foreach ($app in $recentApps) {
            $plainTitle = Unprotect-Title -Encoded $app.TitleEncrypted
            Write-Host ("  [{0}] {1} - {2}" -f $app.Timestamp.Substring(11), $app.AppName, $plainTitle)
        }
        Write-Host ""
    }

    # Recent commands
    if ($recentCommands.Count -gt 0) {
        Write-Host "Last $Commands commands:" -ForegroundColor White
        $recentCommands | Select-Object -First $Commands | ForEach-Object {
            Write-Host ("  [{0}] {1}" -f $_.Timestamp.Substring(11), $_.Command)
        }
        Write-Host ""

        $lastDir = $recentCommands[0].Directory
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

# --- DPAPI decryption for window titles --------------------------------------

function Unprotect-Title {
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

# --- Quick shortcut to open the database ------------------------------------

function global:activity-log {
    notepad $Global:ActivityDbPath
}

# --- Export module members --------------------------------------------------

Export-ModuleMember -Function @('note', 'resume', 'activity-log')
