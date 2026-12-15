# Changelog

All notable changes to **SysBrief** are documented in this file.

## [0.9.2] - 2026-12-15 (Browser-Independent PDF, 30-Day Diagnostics, Bulk Management & Setup Installer · Active Development)

Major reliability, diagnostics, UX, and distribution milestone removing all external browser dependencies from PDF generation and introducing an Inno Setup Windows installer.

### Added
- **Browser-Independent Native A4 PDF Engine (`PDFsharp 6.2.4`, MIT License):**
  - Completely removed external Microsoft Edge / Google Chrome headless execution and temp browser profiles from `PdfReportGenerator`.
  - Added `PdfFontResolver` loading local TrueType Unicode system fonts (`Segoe UI` / `Arial` / `Tahoma` / `Consolas`) with embedded Turkish glyphs, embedded logo, crisp multi-page pagination with repeating table headers, orphan-heading prevention, `Page X / Y` footers, and a strictly single-page A4 One-Page Summary layout.
  - Works offline on Windows 10, Windows 10 LTSC, GPO-locked endpoints, Edge-less installations, and Windows 11.
- **30-Day System Diagnostics, BSOD/Minidump, Windows Update & Pending Reboot Analysis:**
  - Replaced 14-day classic `EventLog` scans with fast server-side XPath `EventLogReader` queries over a **30-day** window distinguishing Critical (`Level=1`) vs Error (`Level=2`) events across Kernel-Power 41 / EventLog 6008, BugCheck 1001, Storage/NTFS errors, WHEA hardware errors, Service Control Manager crashes (`7031`/`7034`/`7023`), and display driver TDR resets — listing up to 25 deduplicated high-impact events in HTML and PDF.
  - Added read-only local metadata inspection of `C:\Windows\Minidump` and `C:\Windows\MEMORY.DMP` (total count, last 30 days count, latest timestamp, size, and clear notice that deep stack analysis requires local WinDbg; never uploaded externally).
  - Added strictly offline (`Online = false`) Windows Update & Patch analysis combining `Win32_QuickFixEngineering` installed KBs, Auto Update registry detect/install timestamps (with check-to-install day delta), and offline WUA cache.
  - Added detailed Pending Reboot indicator breakdown (`Component Based Servicing`, `Windows Update`, `UpdateExeVolatile`, and informational `PendingFileRenameOperations` count).
  - Added 4-state health status classification (`Good` / `Needs Attention` / `Critical` / `Insufficient Data`) alongside the 0–100 score and explicit impact factors.
- **Report Center Bulk Selection & Deletion (`Raporlarım`):**
  - Added per-card checkboxes, Select All / Clear Selection tri-state control, live selected count badge, single-lock atomic batch delete (`ReportArchiveService.DeleteReports`), and double-safe confirmation warnings (`DefaultResult = No`) when deleting multiple or all reports.
- **Redesigned Settings Window (`SettingsWindow`):**
  - Rebuilt Settings into a resizable, scrollable, card-grouped Fluent layout with vector icons, Fluent toggle switches, and a fixed row-aligned 2-column Appearance & Language grid (eliminating the wrapped-label ComboBox misalignment).
- **Secure Single-Shot Startup Version Check (`UpdateCheckService`, `UpdateDialog`):**
  - Performs at most one HTTPS `GET` request on startup (controllable in Settings, disabled in `--silent` CLI) against the pinned GitHub Releases API with strict TLS validation, zero telemetry, 5-second timeout, and non-intrusive update banner.
  - Intentionally directs users to the official GitHub Release page (`ExternalLinkGuard`) instead of auto-executing unsigned binaries without an independent Authenticode signature chain.
- **Responsive UI/UX Revision & Unified SysBrief Branding (`v0.9.2`):**
  - Rebuilt **Generate Report** mode cards with colored top accents, crisp high-contrast typography, structured vector-checkmark feature lists, and dynamic 3/2/1-column responsive layout.
  - Redesigned **Report Center** cards with left selection accents, mode badges, individual format pills (`PDF`, `HTML`, `JSON`, `CSV`, `DOCX`), wrapping action buttons, and adaptive side-by-side / stacked layout for half-screen and narrow windows.
  - Made the **MainWindow** top header fully responsive (`MinWidth="640"`) with adaptive navigation strip placement so tabs and utility buttons never overlap on half-screen windows or 125%/150% DPI scaling.
  - Rebuilt the **Settings > Central Reports Archive Folder** card with a DPI-safe non-clipping path input, live folder accessibility status pill, direct **Open Folder** button, and inline status notifications.
  - Standardized branding to **SysBrief** across window titles, installer (`SysBrief-v0.9.2-Setup-win-x64.exe`), shortcuts, release assets, and documentation, and removed unused duplicate logo PNGs.
- **Windows Installer (`SysBrief-v0.9.2-Setup-win-x64.exe`):**
  - Added `build/installer.iss` (Inno Setup 6, Turkish + English wizard, selectable install directory, Start Menu + optional Desktop shortcut, least-privilege `lowest` default with admin override dialog, preserving user settings and report archives across upgrades and uninstallation) plus unified `SHA256SUMS.txt`.

### Fixed
- **Windows 10 Installed Applications Visibility & Completeness:**
  - Changed `UserPreferences.IncludeInstalledSoftware` and `ReportOptions.IncludeInstalledSoftware` default to `true` so fresh Windows 10/11 installations capture installed apps out of the box.
  - Extended `WindowsCoreInventoryCollector` to scan all 4 Uninstall registry views (`HKLM` 64-bit, `HKLM` 32-bit, `HKCU` 64-bit, `HKCU` 32-bit), added `QuietDisplayName` and `VersionMajor.VersionMinor` fallbacks, inferred per-user architecture (`64-bit` / `32-bit`), detected `MSI` vs `EXE`, and added the **Architecture** column to HTML, PDF, CSV, and DOCX tables.
- **HTML Report Filter Scope Bug:** Scoped Findings severity filter buttons to `#findings .filter-btn` so clicking Installed Software scope filters no longer hides rows in the Findings table.
- **NuGet Transitive Security Pinning:** Explicitly pinned `System.Security.Cryptography.Pkcs` to `11.0.1` alongside `PDFsharp 6.2.4`, maintaining **0 NuGet vulnerabilities** across all 7 projects.

### Verified
- Release build (`-warnaserror`): **0 Warnings, 0 Errors**.
- Automated xUnit test suite: **102 / 102** passing.

## [0.9.1] - 2026-12-15 (Windows 10 Field Fixes & Software Report Redesign · Active Development)

Targeted quality, accuracy, PDF pagination, and UX release driven by multi-disk Windows 10 compatibility validation.

### Fixed (6 Windows 10 Field Findings)
- **Standard Mode Disk Table SMART Column:** Omitted the `SMART Telemetry` column in Standard mode (where SMART probes are intentionally not executed) so healthy drives are no longer mislabeled as `Unverified (Unavailable)`.
- **Storage Vendor Inference:** Added bus/interface tokens (`NVMe`, `SCSI`, `ATA`, `SATA`, `IDE`, `RAID`, `USB`) to generic storage driver manufacturers and expanded source-generated hardware model-prefix recognition (`ST*`, `WD*`, `MZ*`, `HFM*`, `KBG*`, `CT*`, `MTFD*`, etc.) so drives with generic bus labels or prefix-coded model identifiers resolve accurately to their verified vendor.
- **One-Page Multi-Volume & System Disk Accuracy:** Single-page A4 reports now display up to 6 fixed disk volumes compactly (adding `+N` when more exist), identify the physical OS (`C:`) disk via `MSFT_Partition.DiskNumber` in a single query (`System Disk SN (C:)`), aggregate multi-disk health summaries, and format top KPI cards with clean 2-line wrapping instead of awkward ellipsis truncation.
- **PDF Pagination, Empty Network Cells & Narrow Wrapping:** Replaced blank grey `<code></code>` boxes in empty Gateway/DNS cells with muted `—`; kept short serials, MACs, Gateways, and Findings detected-value chips intact without mid-word/single-digit line splits; wrapped zero-warning notices and footers in a compact `closing-block` to eliminate almost-empty trailing PDF pages.
- **Custom-Built Desktop vs OEM Classification:** Expanded `HardwareValueValidator.IsCustomBuiltSystem` to recognize retail desktop motherboard patterns when the system serial number is absent/placeholder, while preserving serialized OEM laptops and workstations as `OEM System`.
- **Quick Option Toggles on Home Screen:** Replaced hidden read-only badges with always-visible, interactive pill toggles (**Installed Apps**, **Mask Sensitive Data**, **Include DOCX**) directly inside the Home status card, persisted immediately and synced with Settings.

### Improved
- **Redesigned Installed Applications Report (HTML, PDF, CSV & DOCX):**
  - Scans 64-bit HKLM, 32-bit HKLM, and HKCU explicitly (`RegistryView.Registry64` / `Registry32`), merges duplicate entries sharing the same application name to retain richer metadata, uses exact `^KB\d{6,8}$` hotfix filtering, and normalizes `InstallDate` into ISO-8601 (`yyyy-MM-dd`).
  - Redesigned HTML/PDF `#software` section with an executive 3-metric summary strip (Total Apps, Unique Publishers, With Version), top publishers chips, offline inline search + System/User scope filter pills, zebra-striped fixed-layout table optimized for 150+ applications, and placed as a clean appendix after Findings & Recommendations in Advanced mode.
  - Added full Installed Software table export to both **CSV** and **DOCX** outputs for complete format parity.
- **Code & Build Optimizations:** Moved deterministic disk-vendor and install-date helpers to `HardwareValueValidator` with `[GeneratedRegex]`, added `PDF` warning entries to `SafeDiagnosticLogger`, and moved temp staging cleanup in `build/publish.ps1` into a `finally` block.
- **Automated Test Suite:** Expanded from 92 to **98 / 98** passing xUnit tests with **0 warnings** (`-warnaserror`) and **0 NuGet vulnerabilities**.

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
