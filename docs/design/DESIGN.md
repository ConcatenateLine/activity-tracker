# Activity Tracker — Design Spec

Agent-facing reference for the Activity Tracker UI. The canonical source is the
Doop canvas `dREj2SqDE8` ("activity-tracker"); this directory is a dated
snapshot — see `README.md` for how to re-export after design changes.

The app is a Windows tray tool (C# WinForms, .NET 6) in `src/ActivityTracker`.
Its real palette lives in `src/ActivityTracker/UI/UiStyle.cs`; the type scale in
`src/ActivityTracker/UI/AppFonts.cs` (Ubuntu Mono everywhere). Token values
below are the same ones the canvas uses.

## Palette

| Token | Value | Role |
|---|---|---|
| `--color-bg` | `#1C1C1C` | Window/page background |
| `--color-bg-alt` | `#2B2B2B` | Inset surfaces: text areas, list backgrounds |
| `--color-hover` | `#383838` | Hover / selected row |
| `--color-card` | `#2C2C2C` | Cards, panels, menus, dialogs |
| `--color-copy-bg` | `#363738` | Clipboard entry chips |
| `--color-notch-bg` | `#242424` | Screen-attached notch container backdrop |
| `--color-notch-bar` | `#1C1C1C` | Top notch bar |
| `--color-text` | `#F7F8F8` | Primary text |
| `--color-text-secondary` | `#818181` | Secondary / meta text |
| `--color-border` / `--color-divider` | `#404040` | Card borders, dividers |
| `--color-accent` | `#71D4DB` | **The only accent** — cyan-teal: buttons, selected tabs, icons |
| `--color-accent-hover` | `#68C5CC` | Accent hover state |

### Semantic colors (tasks only)

| Priority | Value | Status | Value |
|---|---|---|---|
| critical | `#DC3545` | todo | `#6C757D` |
| high | `#ED7600` | in-progress | `#0DCAF0` |
| medium | `#E4AD05` | review | `#E4AD05` |
| low | `#6C757D` | completed | `#198754` |
| | | archived | `#6C757D` |

Tags: `+project` = `#6610F2` (purple), `@context` = `#20C997` (teal-green).

## Type

- Font: **Ubuntu Mono** for everything (`--font-mono`); Segoe UI is the
  `--font-sans` fallback only.
- Scale: Title `13px` · Section `10px` (bold, letter-spaced caps) · Body
  `10.5px` · Caption `8.5px` · Micro `7.5px` (badges, timestamps, pill letters).
- Section labels use `letter-spacing: .5px`, weight 700, secondary color.

## Shape & spacing

- Card / dialog radius `14px`; screen-attached notch container `20px`
  (pill-shaped top bar is `border-radius: 0 0 21px 21px` on a 42px bar);
  pills / progress bars `999px` or half-height radius.
- Spacing scale: `4 / 8 / 12 / 16px` (`--spacing-1..4`). Cards typically
  `padding: 12–16px`, `border: 1px solid var(--color-border)`.
- Surfaces layer: `--color-notch-bg` page → `--color-card` panels →
  `--color-bg-alt` inner wells → `--color-copy-bg` chips.

## Screen inventory

Each HTML file is self-contained (token `:root` block injected). Directory =
workflow page on the canvas.

| File | Canvas frame | Recreates | Workflow loop |
|---|---|---|---|
| `frames/00-overview/workflow-map.html` | Workflow map | — | Index of all workflows + states coverage |
| `frames/01-system-tray/tray-context-menu.html` | Tray icon + context menu | `ActivityTracker.cs` (`TrayApplicationContext`) | Tray presence → menu actions (target UX: icons, dark theme) |
| `frames/01-system-tray/tray-menu-paused.html` | Tray menu — paused state | `ActivityTracker.cs`, `Tracking/*` | Pause/resume tracking toggle (target UX) |
| `frames/01-system-tray/tray-balloon.html` | Tray balloon tip | `ActivityTracker.cs` | Startup notification |
| `frames/01-system-tray/tray-balloon-note-saved.html` | Balloon — note saved | `ActivityTracker.cs`, `NoteDialog.cs` | Save confirmation |
| `frames/01-system-tray/tray-balloon-error.html` | Balloon — error state | `AppSettings.cs`, `ActivityTracker.cs` | Themed error toast replacing native MessageBox (target UX) |
| `frames/01-system-tray/tray-icon-states.html` | Tray icon states + tooltip | `IconGenerator.cs`, `ActivityTracker.cs` | Active/paused/idle icon variants + live tooltip (target UX) |
| `frames/02-hotkey-overlay/overlay-bar.html` | Hotkey overlay bar | `HotkeyOverlay.cs` | Global hotkey → letter routing (target UX: key guard notes) |
| `frames/02-hotkey-overlay/routing-loop.html` | Hotkey routing loop | — | N/A/T/L/X → destinations + guard rules |
| `frames/02-hotkey-overlay/overlay-key-feedback.html` | Overlay — key pressed | `HotkeyOverlay.cs` | Accent fill + route toast (target UX) |
| `frames/02-hotkey-overlay/overlay-invalid-key.html` | Overlay — invalid key | `HotkeyOverlay.cs` | Denied keypress: amber edge + hint, overlay stays open (target UX) |
| `frames/02-hotkey-overlay/overlay-hotkey-conflict.html` | Hotkey conflict | `ActivityTracker.cs`, `HockeyManager.cs` | RegisterHotKey failure balloon + rebind (target UX) |
| `frames/03-notes/note-dialog-empty.html` | Note dialog empty | `NoteDialog.cs` | Composer, disabled send |
| `frames/03-notes/note-dialog-filled.html` | Note dialog filled | `NoteDialog.cs` | Composer, enabled send, markdown + auto-topic hint, inline key hints |
| `frames/03-notes/note-dialog-long.html` | Note dialog long note | `NoteDialog.cs` | No character limit — live counter only (target UX) |
| `frames/03-notes/saved-note-surfaces.html` | Saved note surfaces | `ResumeWindow.cs`, `ResumeNotification.cs` | Note → SQLite → master-detail + topics + markdown render + notch rows (target UX) |
| `frames/04-resume-idle/resume-notification.html` | Resume notification notch | `ResumeNotification.cs` | Idle return → summary card; wide low-profile layout = 3 side-by-side sections of compact timestamped rows, idle caption, View-all (target UX) |
| `frames/04-resume-idle/resume-notification-empty.html` | Notification — empty | `ResumeNotification.cs` | "Nothing to resume" state (target UX) |
| `frames/04-resume-idle/resume-activities.html` | Resume window — Activities | `ResumeWindow.cs` | Sidebar: tabs + custom date/time range filters; day-grouped rows, type chips, search, pager (target UX) |
| `frames/04-resume-idle/resume-notes.html` | Resume window — Notes | `ResumeWindow.cs` | Sidebar: tabs + TOPICS classifier; master-detail list/markdown detail, search, pager (target UX) |
| `frames/04-resume-idle/resume-copies.html` | Resume window — Copies | `ResumeWindow.cs` | Sidebar: tabs + custom date/time range filters; clipboard history, search, pager, copy-back (target UX) |
| `frames/04-resume-idle/resume-command-log.html` | Resume window — Command log | `ResumeWindow.cs`, `TodoWindow.cs` | 4th tab: chat transcript of Tasks-window commands + replies, TYPE chips, date filter, search, pager (target UX) |
| `frames/04-resume-idle/resume-projects.html` | Resume window — Projects | `ResumeWindow.cs`, `TodoWindow.cs` | 5th tab: gantt lanes per project + No project (Project == null), range/status filters, start→due bars (target UX — needs TodoEntry.StartDate) |
| `frames/04-resume-idle/resume-window-empty-states.html` | Resume window — empty states | `ResumeWindow.cs` | Per-tab empty states (target UX) |
| `frames/05-tasks/todo-list.html` | Todo window — task list | `TodoWindow.cs` | Slash-command task list |
| `frames/05-tasks/todo-list-empty.html` | Todo window — empty list | `TodoWindow.cs` | Empty-state CTA (target UX) |
| `frames/05-tasks/todo-task-detail.html` | Todo window — task detail | `TodoWindow.cs` | Timeline, description, notes |
| `frames/05-tasks/todo-project.html` | Todo window — project view | `TodoWindow.cs` | Project summary + next up + /GANTT hint |
| `frames/05-tasks/todo-gantt.html` | Todo window — gantt view | `TodoWindow.cs` (/GANTT) | Per-project task schedule: start→due bars, today marker, status colors (target UX — needs TodoEntry.StartDate) |
| `frames/05-tasks/todo-autocomplete.html` | Todo window — autocomplete | `TodoWindow.cs` | Command argument popup |
| `frames/05-tasks/autocomplete-no-match.html` | Autocomplete — no match | `TodoWindow.cs` | Valid-values suggestion (target UX) |
| `frames/05-tasks/command-error-inline.html` | Command error reply | `TodoWindow.cs` | Error as assistant row in Resume Log tab + suggestion (target UX) |
| `frames/05-tasks/remove-confirmation.html` | Remove confirmation | `TodoWindow.cs` | /REMOVE confirm as inline assistant row in Resume Log tab (target UX) |
| `frames/05-tasks/command-success-reply.html` | Command success reply | `TodoWindow.cs` | /EXPORT success as assistant row in Resume Log tab (target UX) |
| `frames/05-tasks/commands-help.html` | Commands help window | `TodoWindow.cs` (/HELP) | Grouped command reference in notch chrome + legend (target UX — replaces unstyled Form) |
| `frames/06-settings/settings-dialog.html` | Settings dialog | `SettingsForm.cs` | Dark-themed controls (target UX), hotkey/data info |
| `frames/06-settings/tracking-pipeline.html` | Tracking pipeline | `Tracking/*`, `Database/*` | Sources → SQLite → surfaces |

Rows marked **(target UX)** document proposed improvements, not current code:
dark-themed settings controls, inline command errors (replacing the native
MessageBox), /REMOVE confirmation, success toasts, autocomplete no-match
suggestions, per-tab/per-surface empty states, overlay key-press feedback,
the note-saved balloon, tray menu icons + dark theme (no shortcut hints —
overlay hotkeys live on page 02), pause/resume
tracking with dimmed menu state, themed error balloons (replacing the native
`MessageBox` in `AppSettings.Save`), dynamic tray icon states, and the live
status tooltip; overlay key guard (only N/A/T/L/X route, Esc cancels, modified
combos ignored), invalid-key feedback, and hotkey-registration failure
surface; expanded resume notch (wide ~920px low-profile card, three
side-by-side sections of compact timestamped rows, elapsed idle-time
caption, View-all action); Resume window widened to
~880px with search across all tabs, numbered pagination per tab, Activities
grouped by day with type chips, and a Notes master-detail view (list left,
detail pane renders the note as small markdown — headings, inline code,
lists, bold). The sidebar below the tabs hosts per-tab filters: Activities
and Copies get custom date (from–to inputs + Today/Yesterday/7 days/All
presets) and time (HH:MM range + Any time/AM/PM presets) controls; Notes
gets a TOPICS classifier chip row (#deploy/#review/#bug/#idea/#meeting)
with colored topic tags on items. Treat them as the design to implement.

## Usage rules for agents

- Dark theme only. Never introduce a light theme or a second accent color.
- Accent `#71D4DB` is reserved for primary actions, selected state, and the
  app glyph. Do not use it for decorative text.
- Text on accent backgrounds is `--color-bg` (`#1C1C1C`), never white.
- Priority/status/tag colors are semantic — only use them for their meaning
  (priority pills, status badges, `+project`/`@context` tags).
- Keep the compact density: body text ~10.5px, generous use of
  `--color-text-secondary` for metadata.
- Reuse tokens via `var(--…)` / `tokens.css`; do not hardcode hex values in
  new markup.| rames/06-settings/settings-dialog.html | Settings dialog | SettingsForm.cs | Dark-themed sections (tracking/startup/hotkeys/data), Ctrl+Shift+Space leader, clipboard opt-out, Open-folder action (target UX) |
| rames/06-settings/settings-error.html | Settings save error | SettingsForm.cs, AppSettings.cs | Inline amber error banner + dimmed/disabled form; replaces native MessageBox (target UX) |
| rames/06-settings/tracking-pipeline.html | Tracking pipeline | Tracking/*, Database/* | Sources/config/store/surfaces refreshed: leader hotkey, clipboard opt-out, Log + Projects gantt tabs, start-date gap; tray pause excluded |

Rows marked **(target UX)** document proposed improvements, not current code:
dark-themed settings controls, inline command errors (replacing the native
MessageBox), /REMOVE confirmation, success toasts, autocomplete no-match
suggestions, per-tab/per-surface empty states, overlay key-press feedback,
the note-saved balloon, tray menu icons + dark theme (no shortcut hints —
overlay hotkeys live on page 02), pause/resume
tracking with dimmed menu state, themed error balloons (replacing the native
`MessageBox` in `AppSettings.Save`), dynamic tray icon states, and the live
status tooltip; overlay key guard (only N/A/T/L/X route, Esc cancels, modified
combos ignored), invalid-key feedback, and hotkey-registration failure
surface; expanded resume notch (wide ~920px low-profile card, three
side-by-side sections of compact timestamped rows, elapsed idle-time
caption, View-all action); Resume window widened to
~880px with search across all tabs, numbered pagination per tab, Activities
grouped by day with type chips, and a Notes master-detail view (list left,
detail pane renders the note as small markdown — headings, inline code,
lists, bold). The sidebar below the tabs hosts per-tab filters: Activities
and Copies get custom date (from–to inputs + Today/Yesterday/7 days/All
presets) and time (HH:MM range + Any time/AM/PM presets) controls; Notes
gets a TOPICS classifier chip row (#deploy/#review/#bug/#idea/#meeting)
with colored topic tags on items. Treat them as the design to implement.

## Usage rules for agents

- Dark theme only. Never introduce a light theme or a second accent color.
- Accent `#71D4DB` is reserved for primary actions, selected state, and the
  app glyph. Do not use it for decorative text.
- Text on accent backgrounds is `--color-bg` (`#1C1C1C`), never white.
- Priority/status/tag colors are semantic — only use them for their meaning
  (priority pills, status badges, `+project`/`@context` tags).
- Keep the compact density: body text ~10.5px, generous use of
  `--color-text-secondary` for metadata.
- Reuse tokens via `var(--…)` / `tokens.css`; do not hardcode hex values in
  new markup.
