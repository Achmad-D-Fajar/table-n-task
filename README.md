# Table & Task

A lightweight, **100% local and offline** desktop widget for **Windows 10/11** built with **C# (.NET 8 WPF)**. Styled as a warm classic Windows 95/98 sibling to **Retro Inbox Widget**, it pins cleanly to your desktop (survives `Win+D`) and pairs a customizable **Schedule Timetable** on top with a generalized **Task Reminder** ledger below.

## Features

- **Customizable timetable grid** — Defaults to **Universitas Negeri Malang (UM) Reguler** (`07:00–21:40`, 14 slots + 2 `Istirahat` rows) with compact one-click **`Reg`** / **`Puasa`** (`07:30–17:15`) toggle buttons. Schedule blocks stay anchored to slot numbers so switching presets updates every clock time without losing entries.
- **Additional built-in presets** — `Hourly (07:00–21:00)`, `Workday (09:00–17:00)`, `90-Min Deep Work`, and `Morning / Afternoon / Evening`, plus custom user-saved presets and full slot/break/day editing via **Edit grid**.
- **Multi-cell selection & auto-merge** — Drag across empty cells (or `Shift+Click` / `Ctrl+Click`) to fill multiple slots at once; contiguous vertical cells automatically merge into one clean spanning block.
- **Weekly & Today views** — Switch between the full weekly timetable and a compact single-day agenda view for narrow desktop footprints.
- **Generalized task reminder** — Inline quick-add bar (`Title`, optional `Category`, customizable `Type`, optional `Due Date`), urgency filter chips (`All`, `Overdue`, `Due soon`, `Pending`, `Done`), `Hide done` toggle, and optional links to any schedule block.
- **Local toast notifications** — Quiet Windows toast alerts for upcoming schedule blocks (configurable lead time) and approaching/due task deadlines (`1 day`, `1 hour`, `at due time`), with a global **Quiet** mute toggle.
- **Hot-reloadable retro themes** — Ships with `warm-win95` (default), `classic-win95`, and `amber-crt` JSON themes in `%LocalAppData%\TableNTaskWidget\themes\`.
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
- `themes/*.json` — editable color & font theme files (`warm-win95`, `classic-win95`, `amber-crt`)
- `backups/` — default location for exported JSON backups

## License

MIT — see [LICENSE](LICENSE).
