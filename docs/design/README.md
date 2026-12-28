# Design snapshot — Activity Tracker

UI designs for this app, exported from the Doop canvas **"activity-tracker"**
(canvas id `dREj2SqDE8`). Two audiences:

- **Agents**: read `DESIGN.md` for the design spec and `frames/**/*.html` for
  per-screen markup (self-contained, tokens inlined).
- **Humans**: skim `preview/*.png` for a visual pass, or open the HTML files
  in a browser.

## Layout

```
docs/design/
  README.md          — this file
  DESIGN.md          — agent-facing spec (palette, type, shape, screen map)
  tokens.css         — design tokens (:root custom properties)
  frames/            — self-contained HTML per screen, grouped by workflow page
    00-overview/     — workflow map
    01-system-tray/  — tray icon/menu (+paused), balloons, icon states
    02-hotkey-overlay/ — overlay bar, routing loop
    03-notes/        — note dialog, saved-note surfaces
    04-resume-idle/  — resume notification + Resume window tabs
    05-tasks/        — TodoWindow list/detail/project/gantt/autocomplete/help
    06-settings/     ? settings dialog, save-error state, tracking pipeline
  preview/           — PNG screenshot (2×) of every frame
```

## Canvas reference

| Page | Page id | Contents |
|---|---|---|
| 00 · Overview | `dREj2SqDE8:page1` | Workflow map |
| 01 · System Tray | `-3fFKBK7d8` | Tray menu (+paused state), balloons ×3, icon states + tooltip |
| 02 · Hotkey Overlay | `_98Nf0xAKP` | Overlay bar, routing, key feedback, invalid-key guard, hotkey conflict |
| 03 · Notes | `5QU1TyMGdB` | Dialog ×3 (empty/filled/long-note), note surfaces |
| 04 · Resume & Idle | `T4lZBjdS3E` | Notch + empty, Resume ×5 tabs (search, pager, day groups, notes master-detail, command-log chat, projects gantt) + per-tab empty states |
| 05 · Tasks (TODO) | `U5jWnMeviC` | List, detail, project, gantt view, autocomplete ×2, error/confirm/success reply states, empty list, help |
| 06 ? Settings & Tracking | HDCrPg1UvT | Settings (sections, Ctrl+Shift+Space, clipboard opt-out), save-error state, pipeline (refreshed) |

Canvas URL: `http://localhost:4400/c/dREj2SqDE8` (Doop desktop app).

## Reviewing the designs

- Quick look: open `preview/<name>.png`.
- Interactive-ish look: open any `frames/**/*.html` in a browser — each file
  carries its own `:root` token block and loads Ubuntu Mono from Google Fonts.

## Loading into your own Doop account

The canvas is the live source of truth. To recreate it elsewhere:

1. Share the canvas link, or
2. Have an agent (with the Doop MCP) create a new canvas + pages, then call
   `create_frame` once per `frames/**/*.html` file using its contents as the
   frame HTML. The files are self-contained, so no extra token setup is needed
   (the `:root` block resolves the `var(--…)` references).

## Freshness caveat

This is a **dated snapshot**. If the Doop canvas is updated, re-export:
`get_frame` per frame → rewrite the HTML, `export_frame` (png, scale 2) →
refresh `preview/`, and update the frame-id table if frames were recreated.
