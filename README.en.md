# PartsDesk

[简体中文](README.md) · [![GPL-3.0-only](docs/gpl-3.0-only.svg)](LICENSE)

A native offline Windows workbench for receiving and finding PCB components, checking BOMs, and keeping stock by bin. No account or browser is required.

![PartsDesk Beta running on Windows with synthetic demo inventory](docs/screenshots/workbench.png)

[Compact window screenshot](docs/screenshots/workbench-narrow.png) · [Workflow screenshots (GIF)](docs/screenshots/quick-start.gif)

## Run

On Windows 10/11 x64 with .NET Framework 4.8, build from the repository root:

```powershell
.\build.ps1
.\out\PartsDesk.exe --demo
.\out\PartsDesk.exe
```

Use `--demo` for synthetic data only. Normal startup opens a separate blank inventory on first use. The data files are `%LOCALAPPDATA%\PartsDeskWorkbench\parts.db` and `demo.db`. To start, add stock or import a spreadsheet. To move your inventory to another computer, restore a PartsDesk backup from **Data management**. This is a source build, not a signed installer.

## Portable beta and data

Download and fully extract PartsDesk-0.1.0-beta-windows-x64.zip from [GitHub Releases](https://github.com/YYC8039/partsdesk/releases/tag/v0.1.0-beta), then double-click PartsDesk.exe. Keep PartsDesk.portable beside the EXE. Normal stock is stored in Data/parts.db; --demo uses a separate Data/demo.db. Unpackaged source builds default to %LOCALAPPDATA%\PartsDeskWorkbench, and an explicit --data-dir takes priority for an isolated profile. Save a manual snapshot before moving or updating; do not overwrite your working Data folder.

The beta targets Windows 11 x64 and uses system .NET Framework components. It is unsigned and not self-contained. Windows 10, clean offline setups and a range of DPI settings are not confirmed for this candidate.

While the app is running with a nonempty normal database, it creates at most one automatic SQLite snapshot per day. The auto-backups folder alongside the active database retains the latest 30 partsdesk-auto-date-random.db snapshots without pruning manual backups.

Synthetic EasyEDA/JLCEDA BOM headers can be used to test mapping; real LCSC store orders have not been verified. Stock import reads the first visible XLSX sheet, while BOM import lets you choose a sheet. Paste formulas as values before importing. Imports are limited to 16 MiB per file.

## Workflows in this branch

- Find a component or bin with Ctrl+K. Add, adjust, recount and archive inventory. Related records retain their catalog identity across locations.
- Record receipts, issues, returns and atomic transfers for exact inventory. Bulk CSV, TSV or XLSX intake previews rows before saving; explicit replenishment requires a stock record ID.
- Choose BOM worksheets, header rows and fields. Review per-board quantities, board count and extra pieces per line. Only verified exact stock is deducted when confirmed. Definite shortages can be exported to CSV or XLSX.
- Create consistent SQLite snapshots and restore a validated backup while preserving a rollback copy. CSV/XLSX exports are not full backups.

See the [synthetic samples](samples/README.md). Saved projects, budgets and a signed installer are not available in this phase.

```powershell
.\test.ps1 -CoreOnly
.\test.ps1
.\test.ps1 -CoreOnly -Benchmark
```

The [test notes](docs/TESTING.md) distinguish the Windows desktop checks from the synthetic in-memory benchmark. See the [release checklist](docs/RELEASE-CHECKLIST.md).

## Beta status and feedback

This is the v0.1.0-beta pre-release source. Find the Windows download and matching source under [GitHub Releases](https://github.com/YYC8039/partsdesk/releases). Start with the demo; use synthetic data in reports. See the [changelog](CHANGELOG.md) and [roadmap](docs/ROADMAP.md).

## License

PartsDesk source and original project materials that the project is entitled to license are under the [GNU General Public License version 3 only](LICENSE) (SPDX: `GPL-3.0-only`), without an “or later” option. See [copyright](COPYRIGHT) and [dependency and asset notices](THIRD-PARTY-NOTICES.md). This license does not grant rights to redistribute Windows components, system fonts or material whose origin is unverified. Public binary downloads must be accompanied by access to the corresponding source for that exact build.
