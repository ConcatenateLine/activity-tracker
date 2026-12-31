# Activity Tracker

A Windows activity tracking application with a system tray interface, built with C# WinForms and SQLite.

## Features

- **System tray app**: Runs in the background with a tray icon and quick actions.
- **Activity tracking**: Tracks active windows/apps, notes, clipboard copies, and command log entries.
- **Idle resume notification**: When you return from idle, shows a resume notch with recent activity and an away timer.
- **Global hotkeys**: Leader hotkey (`Ctrl + Shift + Space`) then `N` (note), `A` (activities/resume), `T` (tasks), `L` (log), `X` (exit).
- **Resume window**: Browse Activities, Notes, Copies, Log, and Projects.
- **Task workflow (TODOs)**: Create and manage tasks with command-style input (`/ADD`, `/UPDATE`, `/FILTER`, etc.).
- **Note workflow**: Capture quick notes from the tray/hotkey and review them later in the Resume window.
- **Settings**: Configure idle threshold, clipboard tracking, startup, and resume-notification behavior.
- **Local storage + privacy**: Data is stored locally in SQLite; window titles are protected with DPAPI.

## Screenshots

### Tray & quick access

| | |
|---|---|
| ![Tray icon tooltip](docs/assets/tray-icon-tooltip.png) | ![Tray context menu](docs/assets/tray-icon-context-menu.png) |
| ![Hotkey overlay](docs/assets/hotkey-overlay-bar.png) | |

### Note workflow

| | |
|---|---|
| ![Note dialog](docs/assets/note-dialog.png) | ![Resume notes tab](docs/assets/resume-window-notes-tab.png) |

### Task workflow

| | |
|---|---|
| ![Todo command input](docs/assets/todo-window-command.png) | ![Todo command autocomplete](docs/assets/todo-window-command-autocomplete.png) |
| ![Todo task list](docs/assets/todo-window-task-list.png) | ![Todo task detail](docs/assets/todo-window-task-detail.png) |
| ![Todo project gantt](docs/assets/todo-window-project-gantt.png) | ![Todo help](docs/assets/todo-window-help.png) |

### Resume & review

| | |
|---|---|
| ![Resume activities](docs/assets/resume-window-activities-tab.png) | ![Resume copies](docs/assets/resume-window-copies-tab.png) |
| ![Resume log](docs/assets/resume-window-log-tab.png) | ![Resume projects](docs/assets/resume-window-projects-tab.png) |

### Settings

| | |
|---|---|
| ![Settings dialog](docs/assets/settings-dialog.png) | |

## Workflows

### Note workflow (quick capture)
1. Open the note dialog:
   - Press `Ctrl + Shift + Space`, then `N`, or
   - Use the tray menu action for notes.
2. Type your note and save it.
3. The note is stored locally and appears in the **Resume window → Notes** tab.
4. In Notes, you can search/filter, open note details, and copy note content.

### Task workflow (TODOs)
1. Open Tasks:
   - Press `Ctrl + Shift + Space`, then `T`, or
   - Open from the tray menu.
2. Use the command box to manage tasks (autocomplete is available):
   - `/ADD <title> [priority] [+project] [@context] [due:...] [desc:...]`
   - `/UPDATE <key> <field> <value>`
   - `/FILTER <type> <value>`
   - `/REMOVE <key>`
   - `/HELP`
3. Review tasks in the list/detail views (status, priority, project, due/start dates, notes).
4. Use project views (summary/Gantt) to see task timing and progress.

### Resume workflow (after idle / review)
1. When you return from idle, the app can show a **resume notification** with recent activity and an away timer.
2. Click **View all** (or press `Ctrl + Shift + Space`, then `A`) to open the Resume window.
3. Use the tabs to review what you were doing:
   - **Activities** (apps/windows)
   - **Notes**
   - **Copies** (clipboard history)
   - **Log** (commands)
   - **Projects** (task timeline)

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
    end

    subgraph "App Core"
        TrayApp[TrayApplicationContext<br/>ActivityTracker.cs<br/>Tray icon + orchestration]
        Settings[AppSettings<br/>settings.json]
    end

    subgraph "Tracking Layer"
        WindowTracker[WindowTracker<br/>Active window/app polling]
        IdleDetector[IdleDetector<br/>Idle/resume detection]
        ClipboardTracker[ClipboardTracker<br/>Clipboard monitoring]
    end

    subgraph "Database Layer"
        SQLiteDatabase[SQLiteDatabase.cs<br/>SQLite access + schema]
        Migration[Migration.cs<br/>JSONL migration]
    end

    subgraph "UI Layer"
        TrayMenu[TrayMenu]
        HotkeyOverlay[HotkeyOverlay]
        ResumeWindow[ResumeWindow]
        NoteDialog[NoteDialog]
        TodoWindow[TodoWindow]
        SettingsForm[SettingsForm]
        ResumeNotification[ResumeNotification]
        AboutForm[AboutForm]
    end

    subgraph "Commands Layer"
        CommandRegistry[CommandRegistry]
        CommandParser[CommandParser]
        Commands[Command handlers<br/>Add/Update/Filter/...]
    end

    subgraph "Win32 / System Integration"
        Win32Interop[Win32Interop<br/>Native API calls]
        HotkeyWindow[HotkeyWindow<br/>WM_HOTKEY receiver]
        HotkeyManager[HotkeyManager<br/>Register/Unregister hotkeys]
    end

    subgraph "Data Storage"
        SQLiteDB[(SQLite DB<br/>%LOCALAPPDATA%\ActivityTracker\activity.db)]
        Tables[Tables:<br/>Commands / Notes / AppActivity /<br/>CopyActions / Todos / TodoNotes / CommandLog]
    end

    Program --> TrayApp
    TrayApp --> Settings
    TrayApp --> WindowTracker
    TrayApp --> IdleDetector
    TrayApp --> ClipboardTracker
    TrayApp --> SQLiteDatabase
    TrayApp --> TrayMenu
    TrayApp --> HotkeyOverlay
    TrayApp --> ResumeWindow
    TrayApp --> NoteDialog
    TrayApp --> TodoWindow
    TrayApp --> SettingsForm
    TrayApp --> ResumeNotification
    TrayApp --> AboutForm
    TrayApp --> HotkeyWindow

    HotkeyWindow --> HotkeyManager
    TrayApp --> HotkeyManager
    HotkeyManager --> Win32Interop

    WindowTracker --> Win32Interop
    IdleDetector --> Win32Interop
    IdleDetector --> Settings
    ClipboardTracker --> Win32Interop
    ClipboardTracker --> Settings

    WindowTracker --> SQLiteDatabase
    IdleDetector --> SQLiteDatabase
    ClipboardTracker --> SQLiteDatabase
    IdleDetector --> ResumeNotification

    ResumeWindow --> SQLiteDatabase
    NoteDialog --> SQLiteDatabase
    TodoWindow --> SQLiteDatabase
    ResumeNotification --> SQLiteDatabase
    SettingsForm --> Settings

    TodoWindow --> CommandParser
    TodoWindow --> CommandRegistry
    CommandRegistry --> Commands
    Commands --> SQLiteDatabase

    SQLiteDatabase --> Migration
    SQLiteDatabase --> SQLiteDB
    SQLiteDB --> Tables

    style Program fill:#e1f5ff
    style TrayApp fill:#fff4e1
    style SQLiteDatabase fill:#e8f5e9
    style SQLiteDB fill:#f3e5f5
    style Win32Interop fill:#fce4ec
```

### Component Overview

| Layer | Components | Responsibility |
|-------|-----------|----------------|
| **Entry Point** | `Program.cs` | App bootstrap (`Application.Run(new TrayApplicationContext())`) |
| **App Core** | `TrayApplicationContext` (`ActivityTracker.cs`), `AppSettings` | Tray lifecycle, service wiring, settings load/save |
| **Tracking Layer** | `WindowTracker`, `IdleDetector`, `ClipboardTracker` | Monitor active windows, idle state, and clipboard changes |
| **Database Layer** | `SQLiteDatabase`, `Migration` | SQLite persistence, schema setup/migrations, JSONL import |
| **UI Layer** | `TrayMenu`, `HotkeyOverlay`, `ResumeWindow`, `NoteDialog`, `TodoWindow`, `SettingsForm`, `ResumeNotification`, `AboutForm` | User interaction, review surfaces, dialogs, notifications |
| **Commands Layer** | `CommandRegistry`, `CommandParser`, command handlers | Parse/execute TODO command input (`/ADD`, `/UPDATE`, `/FILTER`, etc.) |
| **Win32 / System Integration** | `Win32Interop`, `HotkeyWindow`, `HotkeyManager` | Global hotkeys and native Windows API access |
| **Data Storage** | SQLite database | Local persisted activity, notes, copies, tasks, and command logs |

### Data Flow

1. **Activity tracking**: `WindowTracker` polls the active window, protects titles with DPAPI, and stores records in `AppActivity`.
2. **Idle/resume**: `IdleDetector` reads system idle time (threshold from `AppSettings`) and shows `ResumeNotification` with recent work/notes/copies when the user returns.
3. **Clipboard tracking**: `ClipboardTracker` listens for clipboard updates (when enabled in settings) and stores text in `CopyActions`.
4. **Hotkeys & quick actions**: `HotkeyManager` + `HotkeyWindow` capture the leader hotkey; `HotkeyOverlay` routes secondary keys to note, resume, tasks, log folder, or exit.
5. **Task commands**: `TodoWindow` uses `CommandParser` + `CommandRegistry` to execute task commands and persist task/command data through `SQLiteDatabase`.
6. **Persistence**: All data is stored locally in `%LOCALAPPDATA%\ActivityTracker\activity.db` (SQLite).

## Project Structure

```text
ActivityTracker/
├── src/
│   └── ActivityTracker/
│       ├── Commands/          # TODO command parsing/handlers
│       ├── Database/          # SQLite database + migration
│       ├── Tracking/          # Window/idle/clipboard trackers
│       ├── UI/                # Tray, dialogs, windows, notifications
│       ├── Win32/             # Native interop + global hotkeys
│       ├── ActivityTracker.cs # TrayApplicationContext (app orchestration)
│       ├── MainForm.cs        # Legacy/alternate tray form
│       └── Program.cs         # Entry point
└── README.md
```

## Dependencies

- .NET 6.0 Windows
- Guna.UI2.WinForms (UI components)
- Microsoft.Data.Sqlite (SQLite database)
- System.Drawing.Common (Graphics)

## License

MIT License
