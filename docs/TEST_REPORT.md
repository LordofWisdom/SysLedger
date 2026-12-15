# Test & Verification Report — IT-Cihaz-Raporlama / SysBrief v0.9.2

**Date:** 2026-12-15  
**Primary Verification Environment:** Windows 11 (x64), `.NET 10 SDK`, Inno Setup 6.7.3 — direct build, automated test suite, live Portable EXE verification, and live `Setup.exe` install/run/uninstall verification.  
**Development Status:** Active Development (Public Preview)

---

## 1. Automated Build, Test & Security Audit Results (`v0.9.2`)

| Check | Command / Target | Result |
| --- | --- | --- |
| **Clean Release Build** | `dotnet build IT-Device-Reporting.sln -c Release -warnaserror` | **PASS** — 0 Warnings, 0 Errors |
| **Automated xUnit Suite** | `dotnet test IT-Device-Reporting.sln -c Release` | **PASS** — **102 / 102 passed** (0 failed, 0 skipped, ~330 ms) |
| **NuGet Vulnerability Scan** | `dotnet list IT-Device-Reporting.sln package --vulnerable --include-transitive` | **PASS** — 0 vulnerable packages across all 7 projects (`PDFsharp 6.2.4` + pinned `System.Security.Cryptography.Pkcs 11.0.1`) |
| **Privacy / Secret / Device-Data Audit** | `git diff`, working tree, docs, tests, release notes | **PASS** — 0 real hostnames, serials, MACs, IPs, dumps, event logs, tokens, or local user paths |
| **Distribution Packaging** | `build/publish.ps1` (with Inno Setup 6) | **PASS** — `IT-Cihaz-Raporlama-Setup-v0.9.2.exe` (58.37 MB), `SysBrief-v0.9.2-Portable-win-x64.exe` (63.23 MB), `SysBrief-v0.9.2-Slim-win-x64.zip` (2.23 MB), `SHA256SUMS.txt` |

### New `v0.9.2` Automated Tests Added (98 → 102 Tests)

- `BrowserIndependentAdvancedPdfRendersDiagnosticsAndTurkishSoftwareCleanly`: Verifies pure in-process `PDFsharp 6.2.4` rendering of Advanced mode with 30-day events, synthetic crash dump metadata, installed KBs, Pending Reboot breakdown, and Turkish Unicode application names (`ŞĞÜİÖÇ`) without invoking any browser.
- `ReportArchiveBatchDeleteRemovesSelectedPreservesUnselectedAndProtectsOutsideFiles`: Verifies atomic multi-report deletion (`ReportArchiveService.DeleteReports`), unselected retention, missing-ID counting, and NTFS outside-root file protection.
- `UpdateCheckServiceParsesSemVerRejectsUntrustedUrlsAndIgnoresDrafts`: Verifies SemVer comparison, draft filtering, rejection of malicious API `html_url` values in favor of pinned official GitHub release URLs, and `ExternalLinkGuard` release-tag allowlisting.
- `HealthEvaluatorCategorizesInsufficientDataAndNewDiagnosticFindings`: Verifies 4-state health category (`insufficient` under low telemetry coverage) and new `OS-07` (crash dumps), `OS-08` (repeated service crashes), and `OS-09` (stale Windows Updates > 90 days) findings.

---

## 2. Live `v0.9.2` Binary & Installer Verification (Windows 11 x64)

### A. Live Portable EXE (`SysBrief-v0.9.2-Portable-win-x64.exe`, `FileVersion = 0.9.2.0`)

Executed in `--silent --mask --docx` mode across all three reporting modes (with zero Edge/Chrome invocation for PDF):

| Mode | Exit Code | Native PDF Output | Verification Summary |
| --- | :---: | --- | --- |
| **OnePageSummary** (`tr-TR`) | `0` | Valid `%PDF-`, **1 / 1 A4 page** (74.8 KB) | Strictly single page, embedded logo & Turkish fonts, 0 warnings |
| **Standard** (`tr-TR`) | `0` | Valid `%PDF-`, 5 pages (94.1 KB) | Clean pagination, installed applications included by default with Architecture column |
| **Advanced** (`tr-TR`) | `0` | Valid `%PDF-`, 7 pages (104.8 KB) | 30-day diagnostics (`id="diagnostics"`), software table with `64-bit`/`32-bit` architecture, `Warnings = 0`, `MojibakeHits = 0` |

### B. Live Setup Installer (`IT-Cihaz-Raporlama-Setup-v0.9.2.exe`, `FileVersion = 0.9.2.0`)

| Step | Command / Action | Result |
| --- | --- | --- |
| **Silent Per-User Install** | `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER /DIR=<temp>` | **PASS** (`ExitCode = 0`, `SysBrief.exe` + `unins000.exe` created without UAC) |
| **Run Installed Binary** | `SysBrief.exe --lang en-US --mode OnePageSummary --out <temp> --silent --mask` | **PASS** (`ExitCode = 0`, valid A4 PDF produced) |
| **Clean Uninstallation** | `unins000.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART` | **PASS** (`ExitCode = 0`, `SysBrief.exe` removed, user report archive preserved 100% intact) |

---

## 3. Explicitly Untested Environments (Not Claimed as Verified)

The following target environments were **not** physically available in this build environment and must be validated on real hardware before claiming full matrix certification:

- **Physical Windows 10 22H2 re-test** of the `v0.9.2` binary and 4-view Uninstall registry scanner.
- **Physical Windows 10 LTSC** and **physically Edge-removed** Windows installations (although `PdfReportGenerator` contains zero references to Edge/Chrome/WebView2 and executes strictly in-process via `PDFsharp 6.2.4`).
- **GPO-restricted / Active Directory Domain-joined** enterprise endpoints.
- **Air-gapped physical offline machine** test of startup version check timeout behavior (offline error handling is unit/code-verified with a 5-second timeout and non-blocking catch).
- **In-place upgrade test from a previously installed `v0.9.1` Setup** (no `v0.9.1` Setup existed previously; stable Inno Setup `AppId` and user-data preservation logic are configured in `build/installer.iss`).
- **ARM64 Windows** and **Authenticode code signing** (no code-signing certificate is configured).
