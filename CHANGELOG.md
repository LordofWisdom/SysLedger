# Changelog

All notable changes to **SysBrief** (*Windows IT Device Reporting*) are documented in this file.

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
