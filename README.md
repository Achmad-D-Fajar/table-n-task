# Table & Task

A lightweight, **100% local and offline** desktop widget for **Windows 10/11** built with **C# (.NET 8 WPF)**. Styled as a warm classic Windows 95/98 sibling to **Retro Inbox Widget**, it pins cleanly to your desktop (survives `Win+D`) and pairs a customizable **Schedule Timetable** on top with a generalized **Task Reminder** ledger below.

## Features

- **Customizable timetable grid** — Defaults to **Universitas Negeri Malang (UM) Reguler** (`07:00–21:40`, 14 slots + 2 `Istirahat` rows). Switch between **UM Reguler**, **UM Bulan Puasa** (`07:30–17:15`), `Hourly (07:00–21:00)`, `Workday (09:00–17:00)`, `90-Min Deep Work`, `Morning / Afternoon / Evening`, and custom saved presets directly from the **Presets** dropdown. Schedule blocks stay anchored to slot numbers so switching presets updates every clock time without losing entries.
- **Full-cell color fills & no touching colors** — Ten curated, contrast-safe retro colors fill each block completely; touching vertical or adjacent-day blocks automatically avoid sharing the same color. Merged multi-cell blocks center their text horizontally and vertically.
- **Reactive readability & active-row highlight** — Automatically prioritizes showing the whole readable timetable (trimming empty outer rows before scrolling, and switching to Today view only when too narrow). The entire active hour row highlights across all columns.
- **Scheduled table updates** — Plan a future timetable switch via **Schedule** (defaults to **Monday next week**, with optional start-day selector or custom date). Choose to update times/preset only or replace table blocks using an interactive preview grid.
- **Multi-cell selection & auto-merge** — Drag across empty cells (or `Shift+Click` / `Ctrl+Click`) to fill multiple slots at once; contiguous vertical cells automatically merge into one clean spanning block.
- **Generalized task reminder** — Inline quick-add bar (`Title`, optional `Group`, customizable `Type`, optional `Due Date`, optional `Time` accepting `HHmm` → auto-formatted to `HH:mm`). Selecting a group with filled timetable blocks automatically shows a contextual linked-block selector. Includes urgency filter chips (`All`, `Overdue`, `Due soon`, `Pending`, `Done`) and `Hide done`.
- **Local toast notifications** — Quiet Windows toast alerts for upcoming schedule blocks (configurable lead time) and approaching/due task deadlines (`1 day`, `1 hour`, `at due time`), with a global **Quiet** mute toggle.
- **Hot-reloadable retro themes** — Ships with `warm-win95` (default), `classic-win95`, `amber-crt`, `throwback-ryb-aero`, and `throwback-ryb-contrast` JSON themes in `%LocalAppData%\TableNTaskWidget\themes\`.
- **100% local & offline** — Zero cloud accounts, zero telemetry, zero network requests. Everything lives in SQLite (`data.db`) and JSON (`config.json`) under `%LocalAppData%\TableNTaskWidget\`, with built-in JSON backup & restore.

## Build & Run

Requires the **.NET 8 SDK** and Windows 10/11:

```powershell
$dotnet = if (Get-Command dotnet -ErrorAction SilentlyContinue) { "dotnet" } else { "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" }
& $dotnet build TableNTaskWidget.sln --configuration Release
& $dotnet test TableNTaskWidget.sln --configuration Release
.\scripts\create-shortcut.ps1
```

## Runtime Files

All local state stays outside this repository in `%LocalAppData%\TableNTaskWidget\`:

- `data.db` — SQLite database (boards, time slots, schedule blocks, categories, task types, tasks, custom presets, notification history)
- `config.json` — window position/size, split ratio, active board, view mode, pin/lock/auto-start, notification preferences
- `themes/*.json` — editable color & font theme files (`warm-win95`, `classic-win95`, `amber-crt`, `throwback-ryb-aero`, `throwback-ryb-contrast`)
- `backups/` — default location for exported JSON backups

## License

MIT — see [LICENSE](LICENSE).
