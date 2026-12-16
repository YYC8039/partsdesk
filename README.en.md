# PartsDesk

[简体中文](README.md)

A native offline Windows workbench for receiving and finding PCB components, checking BOMs, and keeping stock by bin. No account or browser is required.

![Graphite workbench with synthetic demo inventory](docs/screenshots/workbench-graphite.png)

## Run

On Windows 10/11 x64 with .NET Framework 4.8, build from the repository root:

```powershell
.\build.ps1
.\out\PartsDesk.exe --demo
.\out\PartsDesk.exe
```

Use `--demo` for synthetic data only. Normal startup opens a separate blank inventory on first use. The data files are `%LOCALAPPDATA%\PartsDeskWorkbench\parts.db` and `demo.db`. To start, add stock or import a spreadsheet. To move your inventory to another computer, restore a PartsDesk backup from **Data management**. This is a source build, not a signed installer.

## Workflows in this branch

- Find a component or bin with Ctrl+K. Add, adjust, recount and archive inventory. Related records retain their catalog identity across locations.
- Record receipts, issues, returns and atomic transfers for exact inventory. Bulk CSV, TSV or XLSX intake previews rows before saving; explicit replenishment requires a stock record ID.
- Choose BOM worksheets, header rows and fields. Review per-board quantities, board count and extra pieces per line. Only verified exact stock is deducted when confirmed. Definite shortages can be exported to CSV or XLSX.
- Create consistent SQLite snapshots and restore a validated backup while preserving a rollback copy. CSV/XLSX exports are not full backups.

See the [synthetic samples](samples/README.md). Saved projects and budgets, scheduled backups and a signed installer are not available in this phase.

```powershell
.\test.ps1 -CoreOnly
.\test.ps1
.\test.ps1 -CoreOnly -Benchmark
```

The [test notes](docs/TESTING.md) distinguish the Windows desktop checks from the synthetic in-memory benchmark. See the [release checklist](docs/RELEASE-CHECKLIST.md). The maintainer has not selected the repository license.

## Beta status and feedback

This is the v0.1.0-beta source candidate. If a Windows download is published, find it under [GitHub Releases](https://github.com/YYC8039/partsdesk/releases). Start with the demo; use synthetic data in reports. See the [changelog](CHANGELOG.md) and [roadmap](docs/ROADMAP.md).
