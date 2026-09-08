# Activity Tracker

A Windows activity tracking application with a system tray interface, built with C# WinForms and SQLite.

## Features

- **System Tray Application**: Runs in the background with a custom tray icon
- **Activity Tracking**: Tracks terminal commands, notes, and window/app activity
- **Idle Detection**: Shows balloon notification when returning from idle (>3 minutes)
- **Enhanced Menu**: Custom animated menu with recent activity, notes, and quick actions
- **Resume Window**: View your last activity, commands, and files
- **Note Taking**: Quick notes to remember what you were working on
- **DPAPI Encryption**: Window titles encrypted for privacy
- **SQLite Database**: Efficient data storage with indexed queries

## Installation

### From Source

1. Build the project:
   ```bash
   cd src\ActivityTracker
   dotnet build --configuration Release
   ```

2. Run the executable:
   ```bash
   bin\Release\net6.0-windows\ActivityTracker.exe
   ```

### From Installer

Run the generated installer from the `installer` directory (requires Inno Setup).

## PowerShell Integration

The `ActivityTracker.psm1` module provides terminal integration:

- **Commands are automatically logged** via the prompt function
- **`note "text"`** - Leave yourself a note
- **`resume`** - Show what you were last doing
- **`activity-log`** - Open the database file

To install the module, add this to your PowerShell profile:
```powershell
. "$env:LOCALAPPDATA\ActivityTracker\ActivityTracker.psm1"
```

## Data Storage

- **Database**: `%LOCALAPPDATA%\ActivityTracker\activity.db`
- **Backup**: JSONL files are backed up during migration

## Building the Installer

Requires Inno Setup 6+:

```bash
cd installer
iscc setup.iss
```

## Project Structure

```
ActivityTracker/
├── src/
│   ├── ActivityTracker/
│   │   ├── Database/          # SQLite database layer
│   │   ├── Tracking/          # Window tracking and idle detection
│   │   ├── UI/                # Windows and menu components
│   │   ├── Win32/             # Windows API interop
│   │   ├── MainForm.cs        # Main tray application
│   │   └── Program.cs         # Entry point
│   └── ActivityTracker.psm1   # PowerShell module
├── installer/                 # Inno Setup installer
└── README.md
```

## Dependencies

- .NET 6.0 Windows
- Guna.UI2.WinForms (UI components)
- Microsoft.Data.Sqlite (SQLite database)
- System.Drawing.Common (Graphics)

## License

MIT License
