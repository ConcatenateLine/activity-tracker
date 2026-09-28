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

## Architecture

```mermaid
graph TB
    subgraph "Entry Point"
        Program[Program.cs]
        TrayContext[TrayApplicationContext]
    end

    subgraph "Main Application"
        MainForm[MainForm.cs<br/>System Tray Icon]
    end

    subgraph "Tracking Layer"
        WindowTracker[WindowTracker<br/>Active Window/App Tracking]
        IdleDetector[IdleDetector<br/>User Idle Detection]
        ClipboardTracker[ClipboardTracker<br/>Clipboard Monitoring]
    end

    subgraph "Database Layer"
        SQLiteDatabase[SQLiteDatabase.cs<br/>SQLite Database]
        Migration[Migration.cs<br/>Data Migration]
    end

    subgraph "UI Layer"
        ResumeWindow[ResumeWindow<br/>Activity History]
        NoteDialog[NoteDialog<br/>Quick Notes]
        TodoWindow[TodoWindow<br/>Task Management]
        SettingsForm[SettingsForm<br/>Configuration]
        ResumeNotification[ResumeNotification<br/>Idle Resume Toast]
    end

    subgraph "Commands Layer"
        CommandRegistry[CommandRegistry<br/>Command Registration]
        CommandParser[CommandParser<br/>CLI Parser]
        Commands[Commands<br/>Add/Remove/Update/Filter]
    end

    subgraph "Win32 Layer"
        Win32Interop[Win32Interop<br/>Windows API]
        HotkeyWindow[HotkeyWindow<br/>Global Hotkeys]
        HockeyManager[HockeyManager<br/>HockeyApp Integration]
    end

    subgraph "Data Storage"
        SQLiteDB[(SQLite Database<br/>%LOCALAPPDATA%\ActivityTracker\activity.db)]
        Tables[Tables:<br/>- Commands<br/>- Notes<br/>- AppActivity<br/>- CopyActions<br/>- Todos<br/>- TodoNotes]
    end

    Program --> TrayContext
    TrayContext --> MainForm

    MainForm --> WindowTracker
    MainForm --> IdleDetector
    MainForm --> ClipboardTracker
    MainForm --> SQLiteDatabase

    WindowTracker --> Win32Interop
    IdleDetector --> Win32Interop
    ClipboardTracker --> Win32Interop

    WindowTracker --> SQLiteDatabase
    IdleDetector --> SQLiteDatabase
    ClipboardTracker --> SQLiteDatabase

    SQLiteDatabase --> SQLiteDB
    SQLiteDB --> Tables

    MainForm --> ResumeWindow
    MainForm --> NoteDialog
    MainForm --> TodoWindow
    MainForm --> SettingsForm
    MainForm --> ResumeNotification

    ResumeWindow --> SQLiteDatabase
    NoteDialog --> SQLiteDatabase
    TodoWindow --> SQLiteDatabase
    ResumeNotification --> SQLiteDatabase

    TodoWindow --> CommandRegistry
    TodoWindow --> CommandParser
    CommandRegistry --> Commands

    MainForm --> HotkeyWindow
    HotkeyWindow --> Win32Interop

    SQLiteDatabase --> Migration

    style Program fill:#e1f5ff
    style MainForm fill:#fff4e1
    style SQLiteDatabase fill:#e8f5e9
    style SQLiteDB fill:#f3e5f5
    style Win32Interop fill:#fce4ec
```

### Component Overview

| Layer | Components | Responsibility |
|-------|-----------|----------------|
| **Entry Point** | Program.cs, TrayApplicationContext | Application bootstrap and lifecycle |
| **Main Application** | MainForm.cs | System tray icon, service coordination |
| **Tracking Layer** | WindowTracker, IdleDetector, ClipboardTracker | Monitor user activity, idle state, clipboard |
| **Database Layer** | SQLiteDatabase, Migration | Data persistence, schema management |
| **UI Layer** | ResumeWindow, NoteDialog, TodoWindow, etc. | User interfaces for viewing and managing data |
| **Commands Layer** | CommandRegistry, CommandParser, Commands | CLI-style task management system |
| **Win32 Layer** | Win32Interop, HotkeyWindow | Windows API integration, global hotkeys |
| **Data Storage** | SQLite Database | Persistent storage with DPAPI encryption |

### Data Flow

1. **Activity Tracking**: WindowTracker polls active windows every 3 seconds → encrypts titles with DPAPI → stores in AppActivity table
2. **Idle Detection**: IdleDetector checks system idle time → when user returns from idle → shows ResumeNotification with recent activity
3. **Clipboard Monitoring**: ClipboardTracker receives WM_CLIPBOARDUPDATE messages → captures text → stores in CopyActions table
4. **Command Processing**: TodoWindow accepts CLI commands → CommandParser parses → CommandRegistry executes → updates Todos table
5. **Data Persistence**: All tracking data flows through SQLiteDatabase → stored in SQLite database at `%LOCALAPPDATA%\ActivityTracker\activity.db`

## Project Structure

```
ActivityTracker/
├── src/
│   ├── ActivityTracker/
│   │   ├── Database/          # SQLite database layer
│   │   ├── Tracking/          # Window tracking and idle detection
│   │   ├── UI/                # Windows and menu components
│   │   ├── Win32/             # Windows API interop
│   │   ├── Commands/          # CLI command system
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
