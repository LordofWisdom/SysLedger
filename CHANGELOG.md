# Changelog

All notable changes to **SysBrief** (*Windows IT Device Reporting*) are documented in this file.

## [0.9.0] - 2026-12-15 (Initial Public Preview · Active Development)

First public GitHub release of **SysBrief**, built on top of Mustafa Gültekin's Windows IT Device Reporting desktop architecture and earlier single-sheet PowerShell/BAT reporting workflows.

### Reporting & Analysis
- **Three Reporting Modes:**
  - **One-Page Summary Report:** Strict single-page A4 PDF + HTML + JSON + CSV executive summary with embedded logo, 4-card KPI strip, 6-card hardware/security grid, and technician physical inspection sign-off line.
  - **Standard Reporting:** Complete core hardware, OS, licensing, storage, network, and security inventory.
  - **Advanced Reporting:** Active peripheral discovery (`CfgMgr32` present-only, EDID monitors, docking/power, HID, USB), health telemetry (SMART, Event Logs, services, battery wear, GPU temperatures), deterministic 0–100 health score with an independent **Data Coverage (%)** metric, severity-ranked findings, and optional installed software summary (`--software`).
- **Print-Ready Sandboxed A4 PDF Engine (`PdfReportGenerator`):** Converts offline HTML to A4 PDF via local Microsoft Edge/Chrome headless mode while keeping Chromium's sandbox enabled, supporting both Standard User and Elevated Administrator sessions (`--do-not-de-elevate --edge-skip-compat-layer-relaunch`).
- **Machine-Readable JSON & Two-Report Diff (`JsonReportGenerator`, `ReportDiffService`, `ReportDiffWindow`):** Schema-versioned (`schemaVersion: 1`) snapshots with built-in side-by-side comparison across hardware, storage, battery, BIOS/OS, security controls, health score, findings, and installed software.
- **Headless Silent CLI (`--silent`):** Unattended background reporting for GPO, Intune, and SCCM with `--mode`, `--lang`, `--out`, `--software`, `--mask`, `--docx`, `--no-docx`, `--autorun`, and `--choose-lang`.
- **Corporate / Handover Metadata Foundation (`CorporateHandoverMetadata`):** Ready-to-use data model and HTML/PDF/JSON templates for a future optional handover UI form.

### Desktop UI & Experience
- **Report Center (`Raporlarım`):** Centralized archive (`PDF/`, `HTML/`, `Archive/`, `Reports_Index.json`) with WebView2 in-app PDF/HTML preview (elevation-isolated user-data profiles to prevent `0x8007139F` locks), zoom controls, search, rename, export, Explorer reveal, compare, and root-contained delete.
- **Light Mode & Dark Mode:** Runtime theme switching (`Ctrl+T`) across all windows, dialogs, ComboBoxes, and native Windows 10/11 immersive dark title bars (`DwmSetWindowAttribute`), decoupled from print-friendly Light reports.
- **Bilingual (`tr-TR` / `en-US`):** First-run language picker (remembered automatically) and instant top-bar `TR/EN` switching.
- **Productivity Polish:** Keyboard shortcuts (`Ctrl+F`, `Ctrl+T`, `F5`, `Esc`), active option status pills (`Masked`, `Software`, `DOCX`), and one-click output folder path copying.

### Security & Quality
- **Read-Only, Least-Privilege Design:** `asInvoker` startup, whitelisted UAC arguments (`CommandLineGuard`), protected binary verification (`System32` / `Program Files`), NTFS symlink/junction checks, cross-process `Mutex` archive locking, strict HTML `Content-Security-Policy`, WebView2 URI allowlisting, CSV formula neutralization, privacy masking (`--mask`), stale temp cleanup, and privacy-safe rotating logs.
- **Verified Build & Test Suite:** Clean `-warnaserror` Release build, **92 / 92** xUnit tests passing, 0 NuGet vulnerabilities, and distribution packaging (`SysBrief-v0.9.0-Portable-win-x64.exe` + `SysBrief-v0.9.0-Slim-win-x64.zip` + SHA-256 checksums).
