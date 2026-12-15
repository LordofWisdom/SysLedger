<p align="center">
  <img src="assets/logo/logo-readme.png" alt="SysBrief Logo" width="136" height="136" />
</p>

<h1 align="center">SysBrief</h1>

<p align="center">
  <strong>Offline, read-only Windows 10/11 IT device inventory, peripheral discovery, health scoring, and A4 PDF/HTML/JSON/CSV reporting.</strong>
</p>

<p align="center">
  <strong>Version:</strong> 0.9.2 (Public Preview) &nbsp;|&nbsp;
  <strong>Status:</strong> Active Development &nbsp;|&nbsp;
  <strong>Platform:</strong> Windows 10 / 11 (x64) &nbsp;|&nbsp;
  <strong>Runtime:</strong> .NET 10 LTS (WPF) &nbsp;|&nbsp;
  <strong>License:</strong> MIT
</p>

<p align="center">
  <strong>Author:</strong> Mustafa Gültekin &nbsp;·&nbsp;
  <a href="https://github.com/LordofWisdom">GitHub</a> &nbsp;·&nbsp;
  <a href="https://www.linkedin.com/in/mustafa1gultekin/">LinkedIn</a>
</p>

---

## 1. Project Overview

**SysBrief** (*Windows IT Device Reporting*) is a local, read-only Windows desktop utility written in C# and WPF (.NET 10 LTS). It collects hardware, operating system, network, peripheral, security posture, and health telemetry directly from native Windows interfaces (WMI/CIM, Win32 `CfgMgr32`/`User32`/Shell APIs, Registry, and Windows Event Logs) and writes structured reports in **PDF, HTML, JSON, CSV**, and optional **DOCX** formats.

SysBrief operates strictly read-only and offline during normal reporting, with **browser-independent native A4 PDF generation** (`PDFsharp 6.2.4`, MIT). An optional single-shot startup version check performs at most one telemetry-free HTTPS request to GitHub Releases. Every screen, message, and generated report supports both **Turkish (`tr-TR`)** and **English (`en-US`)**.

## 2. Project Goals

- Replace ad-hoc inventory scripts and manual system checks with a repeatable desktop and CLI workflow.
- Produce print-ready documentation — both a strict single-page A4 executive summary and multi-page technical audits — suitable for IT handovers, ticketing systems, and asset tracking.
- Prefer explicit verification statuses (`Unverified` / `Unavailable` / `Administrator privileges required`) over guessed or fabricated hardware readings.
- Operate strictly read-only so technicians can run the tool on production endpoints without modifying system settings or triggering unnecessary UAC prompts on launch.

## 3. Features

- **Three Reporting Modes**
  - **One-Page Summary Report:** Compact single-page A4 PDF + HTML + JSON + CSV executive summary with a technician physical inspection sign-off line.
  - **Standard Reporting:** Core hardware, OS, licensing, storage, network, and security inventory exported to PDF, HTML, JSON, CSV (and optional DOCX).
  - **Advanced Reporting:** Full Standard scope plus active peripheral discovery (EDID monitors, power/docking, keyboards, mice, touchpads, USB devices), 30-day system diagnostics (XPath Event Log analysis for Critical/Error/Kernel-Power/BSOD/Storage/NTFS/WHEA/Service crashes, local `Minidump` & `MEMORY.DMP` metadata inspection, offline Windows Update & KB status, detailed Pending Reboot indicators), deterministic 0–100 health score + 4-state status category (`Good` / `Needs Attention` / `Critical` / `Insufficient Data`) with independent **Data Coverage (%)**, severity-ranked findings, and installed software inventory.
- **Browser-Independent Native A4 PDF Engine (`PDFsharp 6.2.4`, MIT)**
  - Generates print-ready single-page and multi-page A4 PDFs directly in-process with embedded Unicode Turkish font support — zero Microsoft Edge, Google Chrome, WebView2, or internet dependency (works on Windows 10, Windows 10 LTSC, GPO-locked endpoints, and Windows 11).
- **Built-in Report Center (`Raporlarım`), Bulk Deletion & Two-Report Diff**
  - Centralized local archive (`PDF/`, `HTML/`, `Archive/`, `Reports_Index.json`) persisted across restarts.
  - Multi-select checkboxes, **Select All / Clear Selection**, selected count badge, and atomic batch deletion with extra safeguards against accidental archive wipes (`DefaultResult = No`).
  - Embedded PDF and HTML preview powered by WebView2 (with elevation-isolated profiles, zoom controls, search, rename, export, folder reveal, and confirmed single/bulk delete).
  - **Two-Report Comparison (Diff):** Compare any two JSON-enabled archived reports side-by-side to track RAM, disk space, battery wear, BIOS/OS, security posture, health score, findings, and installed software changes over time.
- **Redesigned Settings UI & Secure Startup Version Check**
  - Resizable, scrollable card-grouped Settings window with aligned Appearance & Language controls, Fluent toggle switches, and a dedicated **Updates & Network Policy** switch.
  - Optional single-shot HTTPS startup version check against GitHub Releases (zero telemetry, 5-second timeout, disabled in `--silent` CLI) that notifies without auto-executing unsigned binaries.
- **Headless Silent CLI (`--silent`)**
  - Run unattended fleet scans from GPO, Intune, or SCCM with zero UI windows (`SysBrief.exe --silent --mode Advanced --software --no-docx`).
- **Light Mode & Dark Mode (with Native Windows Dark Title Bars)**
  - Instant runtime theme switching (`Ctrl+T` or top bar) across all windows, dialogs, and Windows 10/11 title bars (`dwmapi.dll`), persisted locally while keeping exported HTML/PDF reports in print-friendly Light styling.
- **Keyboard-Friendly Desktop UX & Quick Option Toggles**
  - Quick shortcuts (`Ctrl+F` search in Report Center, `Ctrl+T` toggle theme, `F5` refresh archive, `Esc` close dialogs), always-visible interactive Home screen toggles (**Installed Apps**, **Mask Sensitive Data**, **Include DOCX**) synced with Settings, and one-click output folder path copying.
- **Redesigned Installed Software Inventory (HTML, PDF, CSV, DOCX & JSON)**
  - Enabled by default on fresh installs; explicitly scans all 4 Windows Uninstall views (`HKLM` 64-bit, `HKLM` 32-bit, `HKCU` 64-bit, `HKCU` 32-bit) with duplicate merging, `QuietDisplayName` / `VersionMajor.VersionMinor` fallbacks, architecture (`64-bit` / `32-bit`) detection, ISO-8601 install dates, executive summary strip, top publisher chips, offline search + System/User scope filters, and full export parity across HTML, PDF, CSV, and DOCX.
- **Bilingual Interface and Outputs (`tr-TR` / `en-US`)**
  - Startup language selection appears once on first launch and remembers your choice thereafter, with instant `TR/EN` switching in the top bar.
- **Privacy-Safe Masked Sharing (`--mask` / Settings)**
  - Optional redaction of serial numbers, UUID, MAC addresses, IPv4 host octets, and active usernames for safe sharing in external support tickets or issue reports.
- **Corporate / Handover Metadata Foundation**
  - Extensible `CorporateHandoverMetadata` model (`OrganizationName`, `Department`, `AssetTag`, `AssignedTo`, `Notes`) integrated into HTML, PDF, and JSON templates while staying cleanly hidden when empty.
- **Data Accuracy Guardrails**
  - Cross-checks WMI/SMBIOS values against Win32 native APIs (`CfgMgr32` present-only filter, per-monitor `EnumDisplayDevices`/`EnumDisplaySettings`, non-admin BitLocker Shell property lookup) and rejects placeholder SMBIOS strings.

### Application Screenshots

| Language Selection | Main Window — Light Mode |
| :---: | :---: |
| ![Language Selection](docs/screenshots/01-language-selection.png) | ![Main Window Light](docs/screenshots/02-main-light.png) |

| Main Window — Dark Mode | Report Center (In-App Preview) |
| :---: | :---: |
| ![Main Window Dark](docs/screenshots/03-main-dark.png) | ![Report Center](docs/screenshots/04-report-center.png) |

| One-Page A4 PDF Output | Two-Report Comparison (Diff) |
| :---: | :---: |
| ![One-Page A4 Summary](docs/screenshots/05-one-page-pdf.png) | ![Two-Report Diff](docs/screenshots/07-report-diff.png) |

| About Dialog |
| :---: |
| ![About Dialog](docs/screenshots/06-about-dialog.png) |

## 4. Technical Architecture

The solution is split into focused class libraries under `src/` with unit and integration tests under `tests/`:

```text
SysBrief/
├── src/
│   ├── Core/            # Domain models, HealthEvaluator (with Data Coverage), ReportOrchestrator, ReportArchiveService, ReportDiffService
│   ├── DataCollection/  # Cached WMI/CIM client, Win32 native P/Invoke (CfgMgr32/User32/Shell), EDID, Event Logs, optional Software scan
│   ├── Reporting/       # Offline HTML, native PDFsharp A4 PDF, schema-versioned JSON, OpenXML DOCX, RFC-4180 CSV
│   ├── Security/        # PathSecurity, SafeTextEncoder, CommandLineGuard, ExternalLinkGuard, UpdateCheckService, SafeDiagnosticLogger, SensitiveDataMasker
│   ├── Localization/    # Embedded tr-TR.json & en-US.json resource localizer
│   └── Application/     # Modular WPF UI (MainWindow, Views/GenerateReportView, Views/ReportCenterView, SettingsWindow, UpdateDialog, ReportDiffWindow, Themes)
├── assets/
│   ├── logo/            # SVG source + Light/Dark PNG variants
│   └── icons/           # Multi-resolution Windows app.ico (16–256px)
├── build/               # publish.ps1 + installer.iss (Inno Setup 6 Setup.exe, Portable EXE, Slim ZIP, SHA256SUMS.txt)
├── docs/                # Architecture, Development, Test Report, Screenshots
└── tests/               # xUnit test suite (102 tests)
```

For deeper module diagrams and data flow details, see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## 5. Reporting System

Every report run executes asynchronously with cancellation support and writes outputs using atomic temporary-file moves to prevent truncated or corrupted files.

| Format | Engine | Notes |
| --- | --- | --- |
| **PDF** | `PdfReportGenerator` | Native, browser-independent in-process A4 PDF generator powered by MIT-licensed `PDFsharp 6.2.4` and local TrueType Unicode fonts (`Segoe UI` / `Arial` / `Consolas`). Zero Edge/Chrome dependency, repeating table headers, orphan-heading protection, `Page X / Y` footers, and strict single-page One-Page Summary output. |
| **HTML** | `HtmlReportGenerator` | Single-file, fully offline HTML5 document with embedded base64 PNG logo, strict `Content-Security-Policy`, inline CSS, client-side search/sort/severity filters, and print media queries (`break-after: avoid`, `break-inside: avoid`, repeating `thead`). |
| **JSON** | `JsonReportGenerator` | Schema-versioned (`schemaVersion: 1`) machine-readable snapshot for CMDB ingestion, automation scripts, and built-in two-report diffing. |
| **DOCX** | `DocxReportGenerator` | Optional pure `System.IO.Compression` OpenXML generator (no Word required). Opt-in via Settings or `--docx` CLI flag. |
| **CSV** | `CsvReportGenerator` | UTF-8 with BOM for Excel Turkish character compatibility, with OWASP CSV formula injection neutralization. |

Standard and Advanced multi-page PDFs use A4 portrait geometry (`@page { size: A4; margin: 13mm 12mm 16mm 12mm; }`) with running page numbers, orphan-heading prevention, and row-split protection.

## 6. One-Page PDF Report

Inspired by the project's earlier single-sheet IT handover scripts, **Tek Sayfalık Özet Rapor / One-Page Summary Report** generates a compact executive A4 document engineered to fit strictly on **1 page** without overflowing onto a second page.

Included sections:
- Brand header with logo, hostname, device chassis type, report timestamp, and privilege context.
- 4-card KPI strip (OS & build, CPU cores/threads, RAM total/free, system drive free/total).
- 6-card balanced 2-column grid:
  1. Device identity (manufacturer/model, serial, UUID, motherboard, BIOS/UEFI, active user)
  2. Operating system (edition, license, domain/Entra ID join status, install date, last boot, uptime)
  3. Hardware (CPU, RAM modules, GPU + driver version, monitors, resolutions)
  4. Storage & battery (physical drives, up to 6 fixed disk volumes, battery charge/health, C: system disk serial & aggregate multi-disk health)
  5. Network (primary adapter, IPv4, MAC, gateway, DNS, link speed)
  6. Security posture (Secure Boot, TPM, BitLocker C:, Antivirus, platform type)
- Bottom physical inspection / technician note line and `Hazırlayan: Mustafa Gültekin` attribution footer.

Automated tests assert `PdfReportGenerator.CountPdfPages(pdfPath) == 1` on real headless PDF output, including an overflow stress test with long hardware names and 4 partitions.

## 7. Report Center

The **Raporlarım / Report Center** tab provides centralized access to previously generated reports stored under the configured archive directory (default: `Documents\IT Device Reporting\Reports`):

```text
Reports/
├── PDF/                  # Generated A4 PDF reports
├── HTML/                 # Offline HTML reports
├── Archive/              # JSON, CSV, and optional DOCX companion files
└── Reports_Index.json    # Persistent archive index (atomic, mutex-synchronized JSON)
```

Capabilities:
- **Persistent history:** Reports remain indexed across restarts and show live file integrity status (`Available`, `Partial`, or `Missing` if moved/deleted externally).
- **In-app preview:** Embedded `Microsoft.Web.WebView2` renders both local PDF and HTML reports directly inside the application with PDF/HTML switching and zoom controls (`50%`–`200%`, reset `100%`). WebView2 user data is stored under `%LocalAppData%\ITDeviceReporting\` with separate profiles for Standard and Elevated sessions (`WebView2-User` / `WebView2-Admin`) so switching privilege levels never triggers `0x8007139F` locks.
- **Archive management:** Search/filter (`Ctrl+F`) by name, device, or mode; compare two reports side-by-side; open PDF/HTML externally; reveal file in Windows Explorer; rename safely; export a copy to another folder; or permanently delete (confirmation prompt + strict root-path & symlink containment).

## 8. Light and Dark Themes

SysBrief includes a runtime **Light Mode** and **Dark Mode** architecture (`src/Application/Themes/LightTheme.xaml`, `DarkTheme.xaml`, `Controls.xaml`, and `ThemeManager.cs`).

- Switching themes (`Ctrl+T`, top bar, or Settings) updates all open windows, dialogs, ComboBoxes, navigation controls, archive lists, and native Windows 10/11 title bars (`DwmSetWindowAttribute`) immediately.
- Theme selection is persisted locally in `%LocalAppData%\ITDeviceReporting\preferences.json` and restored on startup.
- Exported HTML and PDF reports are intentionally decoupled from the UI theme and always render in a print-friendly Light palette so printed pages stay legible and ink-efficient.

## 9. Security

- **Read-only local execution & offline reporting:** Performs zero registry writes, zero service/configuration changes, and zero outbound network calls during data collection, PDF rendering, or crash-dump metadata inspection.
- **Single-shot, zero-telemetry startup version check:** When enabled in Settings (never in `--silent` CLI), performs at most one HTTPS `GET` to the hardcoded GitHub Releases API (`5s` timeout, full TLS validation, no auto-redirects, zero device/user telemetry). Never auto-executes unsigned binaries — directs the user to the official GitHub Release page to verify `SHA256SUMS.txt`.
- **Browser-independent PDF generation:** Eliminates external browser spawning and temporary browser profiles completely via in-process `PDFsharp 6.2.4` (MIT).
- **No UAC required at startup:** Runs as a standard user (`asInvoker`); `IT-Cihaz-Raporlama-Setup-v0.9.2.exe` defaults to per-user least-privilege installation while preserving user settings and report archives across upgrades and uninstallation.
- **Path, symlink & concurrency safety:** `PathSecurity` blocks path traversal, rejects Windows reserved device names (`CON`, `NUL`, `COM1`, etc.), verifies destination writability, checks NTFS reparse points/symlinks (`HasReparsePointInChain`, `IsPathSafelyInsideRoot`), validates protected OS/Program Files paths before launching external binaries (`nvidia-smi.exe`, `dsregcmd.exe`), and uses atomic writes. `ReportArchiveService` synchronizes `Reports_Index.json` updates across processes via a named `Mutex`.
- **Output encoding & strict CSP:** `SafeTextEncoder` HTML-encodes all dynamic text, emits strict HTML `Content-Security-Policy` headers (`default-src 'none'`), and neutralizes CSV formula prefixes (`=`, `+`, `-`, `@`, `\t`, `\r`). Optional `--mask` redacts sensitive identifiers before sharing.
- **External link whitelist & privacy-safe logging:** `ExternalLinkGuard` permits opening only the author's HTTPS GitHub/LinkedIn URLs and official GitHub Release tag URLs. `SafeDiagnosticLogger` writes rotating local logs under `%LocalAppData%\ITDeviceReporting\Logs` (512 KB cap, max 5 files) without serials, MACs, Event Log payloads, or report contents.
- **Dependency audit:** Verified 0 known NuGet vulnerabilities via `dotnet list package --vulnerable --include-transitive`.

Full details are documented in [SECURITY.md](SECURITY.md).

## 10. Installation

### System Requirements

- **OS:** Windows 10 (64-bit, 1809+) or Windows 11 (64-bit)
- **PDF Export:** Built-in (`PDFsharp 6.2.4` + standard Windows TrueType fonts) — **no Edge, Chrome, or internet required**
- **In-App Preview (Optional):** Microsoft Edge WebView2 Runtime (preinstalled on Windows 11 and modern Windows 10; if absent, reports still generate and open in external viewers)
- **For Slim ZIP Build Only:** .NET 10 Desktop Runtime (`x64`)

### Running from GitHub Releases

Choose the distribution package that fits your workflow from [GitHub Releases](https://github.com/LordofWisdom/SysBrief/releases):

1. **Windows Installer (Recommended for daily IT use):** Download **`IT-Cihaz-Raporlama-Setup-v0.9.2.exe`** (Turkish/English wizard, selectable install folder, Start Menu & optional Desktop shortcut, clean uninstall preserving your reports and settings).
2. **Portable Single-File EXE (USB / zero-install):** Download **`SysBrief-v0.9.2-Portable-win-x64.exe`** (self-contained, no .NET runtime required).
3. **Compact Slim ZIP:** Download **`SysBrief-v0.9.2-Slim-win-x64.zip`** (~1.6 MB; requires .NET 10 Desktop Runtime).
4. Verify package integrity against **`SHA256SUMS.txt`**:
   ```powershell
   Get-FileHash .\IT-Cihaz-Raporlama-Setup-v0.9.2.exe -Algorithm SHA256
   ```

## 11. Usage

### Interactive GUI Workflow

1. Select **Türkçe** or **English** on the first-run language screen (remembered for future launches).
2. On the **Generate Report** tab, review your privilege status and output folder, and toggle **Installed Apps**, **Mask Sensitive Data**, or **Include DOCX** directly from the quick options bar.
3. Choose one of the three modes:
   - **One-Page Summary Report** (single A4 PDF + HTML + JSON + CSV)
   - **Standard Reporting** (multi-page PDF + HTML + JSON + CSV + optional DOCX)
   - **Advanced Reporting** (multi-page PDF + HTML + JSON + CSV + optional DOCX with peripherals, telemetry, 0–100 health score, and Data Coverage %)
4. Decide whether to elevate via UAC for deeper hardware/security telemetry or continue as a standard user.
5. Open generated files, copy the report path with one click, or switch to **Raporlarım / Report Center** to preview, zoom, compare, rename, export, or delete archived reports.

### Command-Line & Headless Fleet Automation

```powershell
# Headless silent execution (zero UI windows — ideal for GPO, Intune, SCCM)
.\SysBrief.exe --lang tr-TR --mode OnePageSummary --out "\\fileserver\ITReports" --silent

# Silent Advanced scan with installed software inventory, masked identifiers, and no DOCX
.\SysBrief.exe --lang en-US --mode Advanced --out "C:\ITReports" --silent --software --mask --no-docx

# Interactive auto-run inside GUI
.\SysBrief.exe --lang tr-TR --mode Standard --out "C:\ITReports" --autorun
```

Supported flags: `--mode <OnePageSummary|Standard|Advanced>`, `--lang <tr-TR|en-US>`, `--out <path>`, `--autorun`, `--silent`, `--software`, `--mask`, `--docx`, `--no-docx`, `--choose-lang`.

## 12. Build and Deployment

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/) (verified with `10.0.405`) on Windows x64.

### Build & Run Tests from Source

```powershell
dotnet build IT-Device-Reporting.sln -c Release -warnaserror
dotnet test IT-Device-Reporting.sln -c Release
```

### Publish Distribution Artifacts

```powershell
powershell -ExecutionPolicy Bypass -File build/publish.ps1
```

Outputs generated locally under `dist/` (excluded from Git via `.gitignore`):
- `dist/IT-Cihaz-Raporlama-Setup-v0.9.2.exe` (+ `.sha256`) — Inno Setup 6 Windows x64 installer (requires Inno Setup 6 `ISCC.exe` to compile).
- `dist/SysBrief-v0.9.2-Portable-win-x64.exe` (+ `.sha256`) — Self-contained, compressed single-file Windows x64 executable.
- `dist/SysBrief-v0.9.2-Slim-win-x64.zip` (+ `.sha256`) — Compact framework-dependent release archive for systems with .NET 10 Desktop Runtime.
- `dist/SHA256SUMS.txt` — Unified SHA-256 checksum manifest for all release assets.

See [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) for developer workflow details.

## 13. Development Status

**Development Status: Active Development** (*Geliştirme Durumu: Aktif Geliştirme Sürecinde*)

`v0.9.2` removes external Edge/Chrome dependencies from PDF generation via MIT-licensed `PDFsharp 6.2.4`, introduces 30-day Event Log / BSOD / Windows Update / Pending Reboot diagnostics, resolves Windows 10 installed software visibility, adds bulk report management and a redesigned Settings UI, implements a telemetry-free startup version check, and ships a native Windows `Setup.exe` installer. Active development continues toward `v1.0.0`.

## 14. Technologies and Dependencies

| Component | Version / Detail | Purpose |
| --- | --- | --- |
| **C# / .NET** | .NET 10 LTS (`net10.0-windows`) | Core application runtime & WPF desktop UI |
| **PDFsharp** | `6.2.4` (MIT License) | Browser-independent in-process A4 PDF generation with Unicode Turkish fonts |
| **System.Management** | `11.0.1` | Read-only WMI / CIM hardware, OS, and security queries |
| **System.Diagnostics.EventLog** | `11.0.1` | Fast XPath 30-day Windows Event Log diagnostics |
| **System.Security.Cryptography.Pkcs** | `11.0.1` | Patched transitive dependency pinned for zero known CVEs |
| **Microsoft.Web.WebView2** | `1.0.4402.50` | Optional embedded in-app PDF and HTML preview inside Report Center |
| **Win32 Native P/Invoke** | `CfgMgr32`, `User32`, `Shell32`, `Propsys`, `Dwmapi` | Active-only PnP devices, per-monitor modes, non-admin BitLocker, native dark title bars |
| **System.IO.Compression** | Built-in (.NET BCL) | Dependency-free OpenXML `.docx` report generation |
| **Inno Setup 6** | `6.7.x` (build-time) | Compiles `build/installer.iss` into `IT-Cihaz-Raporlama-Setup-v0.9.2.exe` |
| **xUnit** | `2.9.3` (test project only) | Automated unit, security, localization, PDF, diff, update, and archive tests |

Third-party license notices are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## 15. Development Contributions

This project is designed, authored, and owned by **Mustafa Gültekin**:

- **Project Ownership & Core Development (Mustafa Gültekin):** Conceived the project, designed the reporting concept and original architecture (including the earlier PowerShell/BAT reporting scripts and C#/.NET desktop application structure), authored the core source code, defined IT inventory requirements, performed live hardware/admin verification, and directs ongoing development.
- **AI-Assisted Development Support (AI coding assistants):** Used on top of the existing codebase for targeted refinements, including live Windows hardware/WMI/Win32 bug fixes, One-Page A4 PDF and multi-page print layout improvements, Report Center and WebView2 preview implementation, JSON diffing, Light/Dark theme architecture, SVG/ICO logo refinement, security hardening, automated xUnit test expansion, and documentation drafting.

All automated test results and live Windows checks reported in [docs/TEST_REPORT.md](docs/TEST_REPORT.md) were executed directly on local hardware; scenarios that have not yet been tested (such as ARM64, Active Directory domain-joined endpoints, and Authenticode code signing) are documented explicitly as unverified.

## 16. Known Limitations

- **Standard user privilege boundaries:** Without UAC elevation, certain Windows providers (TPM WMI readiness details, low-level SMART reliability counters on some NVMe controllers, `C:\Windows\Minidump` if ACL-restricted, and restricted Security Event Logs) are inaccessible; affected fields are reported honestly as `Unverified`, `Undetected`, or `Administrator privileges required`.
- **Crash dump stack analysis:** Crash dump files are inspected locally for presence, timestamp, 30-day recency, and size only; deep faulting-driver symbol analysis requires local WinDbg (`!analyze -v`).
- **WebView2 in-app preview:** PDF generation itself needs no browser at all, while the optional Report Center embedded preview pane uses Microsoft Edge WebView2 Runtime (falling back cleanly to external open if absent).
- **Unsigned binaries:** Release executables and the Setup installer are not yet Authenticode code-signed, so Windows SmartScreen may show an unknown publisher prompt on first run.
- **Tested OS coverage:** Live validation of `v0.9.2` binaries, native PDF generation, and `Setup.exe` install/uninstall was performed on Windows 11 (x64). Direct physical re-verification on Windows 10 22H2, Windows 10 LTSC, GPO-locked Active Directory endpoints, and ARM64 remains explicitly documented as unverified in [docs/TEST_REPORT.md](docs/TEST_REPORT.md).

See [docs/KNOWN_LIMITATIONS.md](docs/KNOWN_LIMITATIONS.md) for the complete list.

## 17. Roadmap

- Add optional Corporate / Handover metadata UI form (on top of the existing `CorporateHandoverMetadata` model foundation).
- Validate live telemetry on Windows 10 22H2 and Active Directory domain-joined devices.
- Support optional Authenticode signing integration in CI/CD release workflows.
- Reach `v1.0.0` stable release once multi-OS field validation is complete.

## 18. Author and Contact

**Hazırlayan / Author:** Mustafa Gültekin

- **GitHub:** [https://github.com/LordofWisdom](https://github.com/LordofWisdom)
- **LinkedIn:** [https://www.linkedin.com/in/mustafa1gultekin/](https://www.linkedin.com/in/mustafa1gultekin/)

## 19. License

This project is licensed under the **MIT License**. See [LICENSE](LICENSE) for full terms.
