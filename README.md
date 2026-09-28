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

### Publish a Release

Public releases are published as a self-contained, single-file Windows x64 app:

```powershell
cd src\ActivityTracker
dotnet publish -c Release -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:PublishTrimmed=false `
  -p:EnableCompressionInSingleFile=true
```

The executable is written to `bin\Release\net6.0-windows\win-x64\publish\ActivityTracker.exe`.

## Data Storage

- **Database**: `%LOCALAPPDATA%\ActivityTracker\activity.db`
- **Backup**: JSONL files are backed up during migration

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
└── README.md
```

## Dependencies

- .NET 6.0 Windows
- Guna.UI2.WinForms (UI components)
- Microsoft.Data.Sqlite (SQLite database)
- System.Drawing.Common (Graphics)

## License

MIT License
