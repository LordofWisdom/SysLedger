# Test & Verification Report — SysBrief v0.9.2

**Date:** 2026-12-15  
**Primary Verification Environment:** Windows 11 (x64), `.NET 10 SDK`, Inno Setup 6.7.3 — direct build, automated test suite, visual UI/responsive verification, live Portable EXE verification, and live `Setup.exe` install/run/uninstall verification.  
**Development Status:** Active Development (Public Preview)

---

## 1. Automated Build, Test & Security Audit Results (`v0.9.2`)

| Check | Command / Target | Result |
| --- | --- | --- |
| **Clean Release Build** | `dotnet build IT-Device-Reporting.sln -c Release -warnaserror` | **PASS** — 0 Warnings, 0 Errors |
| **Automated xUnit Suite** | `dotnet test IT-Device-Reporting.sln -c Release` | **PASS** — **102 / 102 passed** (0 failed, 0 skipped) |
| **NuGet Vulnerability Scan** | `dotnet list IT-Device-Reporting.sln package --vulnerable --include-transitive` | **PASS** — 0 vulnerable packages across all 7 projects (`PDFsharp 6.2.4` + pinned `System.Security.Cryptography.Pkcs 11.0.1`) |
| **Privacy / Secret / Device-Data Audit** | `git diff`, working tree, docs, tests, screenshots, release notes | **PASS** — 0 real hostnames, serials, MACs, IPs, dumps, event logs, tokens, or local user paths |
| **Distribution Packaging** | `build/publish.ps1` (with Inno Setup 6) | **PASS** — `SysBrief-v0.9.2-Setup-win-x64.exe`, `SysBrief-v0.9.2-Portable-win-x64.exe`, `SysBrief-v0.9.2-Slim-win-x64.zip`, `SHA256SUMS.txt` |

### New `v0.9.2` Automated Tests Added (98 → 102 Tests)

- `BrowserIndependentAdvancedPdfRendersDiagnosticsAndTurkishSoftwareCleanly`: Verifies pure in-process `PDFsharp 6.2.4` rendering of Advanced mode with 30-day events, synthetic crash dump metadata, installed KBs, Pending Reboot breakdown, and Turkish Unicode application names (`ŞĞÜİÖÇ`) without invoking any browser.
- `ReportArchiveBatchDeleteRemovesSelectedPreservesUnselectedAndProtectsOutsideFiles`: Verifies atomic multi-report deletion (`ReportArchiveService.DeleteReports`), unselected retention, missing-ID counting, and NTFS outside-root file protection.
- `UpdateCheckServiceParsesSemVerRejectsUntrustedUrlsAndIgnoresDrafts`: Verifies SemVer comparison, draft filtering, rejection of untrusted API `html_url` values in favor of pinned official GitHub release URLs, and `ExternalLinkGuard` release-tag allowlisting.
- `HealthEvaluatorCategorizesInsufficientDataAndNewDiagnosticFindings`: Verifies 4-state health category (`insufficient` under low telemetry coverage) and new `OS-07` (crash dumps), `OS-08` (repeated service crashes), and `OS-09` (stale Windows Updates > 90 days) findings.

---

## 2. Visual UI, Responsive Layout & Branding Verification (`v0.9.2`)

- **Generate Report Screen (Light & Dark Modes):** Verified high-contrast typography, top accent bars, vector-checkmark feature checklists, above-the-fold CTA buttons at `1200×780`, and dynamic 3 → 2 → 1-column reflow at `1200px`, `820px` (half-screen), and `660px` (compact).
- **MainWindow Responsive Header:** Verified zero overlap between brand, navigation tabs (`Rapor Oluştur` / `Raporlarım`), and utility controls across `1200px`, `820px` (nav tabs relocate cleanly to dedicated row), and `660px` (icon-only utility controls).
- **Report Center (`Raporlarım`):** Verified redesigned cards (left selection accent, mode pills, individual `PDF`/`HTML`/`JSON`/`CSV` format chips, integrated bulk checkboxes), wrapping action buttons (`Sil` never clipped), and adaptive side-by-side (`>= 880px`) to stacked vertical (`< 880px`) split.
- **Settings > Central Reports Archive Folder:** Verified DPI-safe `ThemedTextBox` (zero vertical clipping), live accessibility status badge, **Open Folder** button, inline feedback banner, and aligned Appearance & Language controls.
- **Unified `SysBrief` Branding:** Verified `SysBrief` across window titles, About/Language dialogs, `Directory.Build.props`, Inno Setup installer (`SysBrief-v0.9.2-Setup-win-x64.exe`), Start Menu & Desktop shortcuts, README, CHANGELOG, and GitHub Release assets.

---

## 3. Live `v0.9.2` Binary & Installer Verification (Windows 11 x64)

### A. Live Portable EXE (`SysBrief-v0.9.2-Portable-win-x64.exe`, `FileVersion = 0.9.2.0`)

Executed in `--silent --mask --docx` mode across all three reporting modes (with zero Edge/Chrome invocation for PDF):

| Mode | Exit Code | Native PDF Output | Verification Summary |
| --- | :---: | --- | --- |
| **OnePageSummary** (`tr-TR`) | `0` | Valid `%PDF-`, **1 / 1 A4 page** | Strictly single page, embedded logo & Turkish fonts, 0 warnings |
| **Standard** (`tr-TR`) | `0` | Valid `%PDF-`, multi-page | Clean pagination, installed applications included by default with Architecture column |
| **Advanced** (`tr-TR`) | `0` | Valid `%PDF-`, multi-page | 30-day diagnostics (`id="diagnostics"`), software table with `64-bit`/`32-bit` architecture, `Warnings = 0`, `MojibakeHits = 0` |

### B. Live Setup Installer (`SysBrief-v0.9.2-Setup-win-x64.exe`, `FileVersion = 0.9.2.0`)

| Step | Command / Action | Result |
| --- | --- | --- |
| **Silent Per-User Install** | `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER /DIR=<temp>` | **PASS** (`ExitCode = 0`, `SysBrief.exe` + `unins000.exe` created without UAC) |
| **Run Installed Binary** | `SysBrief.exe --lang en-US --mode OnePageSummary --out <temp> --silent --mask` | **PASS** (`ExitCode = 0`, valid A4 PDF produced) |
| **Clean Uninstallation** | `unins000.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART` | **PASS** (`ExitCode = 0`, `SysBrief.exe` removed, user report archive preserved 100% intact) |

---

## 4. Explicitly Untested Environments (Not Claimed as Verified)

- **Physical Windows 10 22H2 re-test** of the `v0.9.2` binary and 4-view Uninstall registry scanner.
- **Physical Windows 10 LTSC** and **physically Edge-removed** Windows installations (although `PdfReportGenerator` contains zero references to Edge/Chrome/WebView2 and executes strictly in-process via `PDFsharp 6.2.4`).
- **Physical 125% and 150% Windows OS DPI scaling sessions** (DPI-safe `MinHeight`/padding layout verified in XAML and at 144 DPI visual rendering, not yet manually switched at OS display settings level on multiple monitors).
- **GPO-restricted / Active Directory Domain-joined** enterprise endpoints, **ARM64 Windows**, and **Authenticode code signing**.
