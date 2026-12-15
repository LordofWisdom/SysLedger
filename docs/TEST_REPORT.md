# Test & Verification Report — SysBrief v0.9.0

**Date:** 2026-12-15  
**Environment:** Windows 11 Pro 26H2 (x64, Standard User & Elevated Administrator), `.NET 10.0.405 SDK`, Microsoft Edge + WebView2 Runtime  
**Development Status:** Active Development (Public Preview)

---

## 1. Automated Build, Test & Security Audit Results

| Check | Command / Target | Result |
| --- | --- | --- |
| **Clean Release Build** | `dotnet build IT-Device-Reporting.sln -c Release -warnaserror` | **PASS** — 0 Warnings, 0 Errors |
| **Automated xUnit Suite** | `dotnet test IT-Device-Reporting.sln -c Release` | **PASS** — **92 / 92 passed** (0 failed, 0 skipped) |
| **NuGet Vulnerability Scan** | `dotnet list IT-Device-Reporting.sln package --vulnerable --include-transitive` | **PASS** — 0 vulnerable packages across all 7 projects |
| **Secret / PII / Personal Path Scan** | Source, XAML, JSON, Markdown, PS1, CI workflows, screenshots | **PASS** — 0 leaked secrets, personal device identifiers, or local user paths |
| **Portable EXE & Slim ZIP** | `build/publish.ps1` | **PASS** — `SysBrief-v0.9.0-Portable-win-x64.exe` + `SysBrief-v0.9.0-Slim-win-x64.zip` + SHA-256 |

### Automated Test Breakdown (92 Tests)

- **LocalizationTests:** 100% key parity between `tr-TR.json` and `en-US.json`, zero legacy tag leaks.
- **SecurityTests:** `PathSecurity`, `SafeTextEncoder`, `CommandLineGuard`, `ExternalLinkGuard`, `SafeDiagnosticLogger`.
- **DataAccuracyTests:** OEM placeholder rejection, generic driver filtering, JEDEC RAM decoding, virtualization detection, trigger-started service handling.
- **HealthEvaluatorTests:** Weighted 0–100 scoring, critical finding caps, severity sorting.
- **ReportGenerationTests:** HTML, OpenXML DOCX, UTF-8 BOM CSV generation in TR & EN.
- **PdfAndArchiveTests:** One-Page HTML offline/XSS checks, live Edge headless 1-page PDF proof (`CountPdfPages == 1`), Standard PDF validation, `ReportArchiveService` persistence, sanitized rename, export, missing-file status, and root-containment delete protection.
- **JsonAndDiffTests:** Schema-versioned JSON export + chronological diff, `CorporateHandoverMetadata`, independent `DataCoveragePercent`, `--silent`/`--software`/`--no-docx`/`--choose-lang` CLI flags.
- **HardeningAndSnapshotTests:**
  - **One-Page A4 Stress Test:** Extreme long hardware names + 4 partitions still verify `CountPdfPages == 1`.
  - **HTML Snapshot Invariants:** Strict `Content-Security-Policy` (`default-src 'none'`) verified across One-Page, Standard, and Advanced outputs.
  - **SensitiveDataMasker:** Verifies redaction of serials, UUID, MAC, IPv4, and usernames while preserving CPU/OS/security diagnostics.
  - **Protected Executable Guard:** Rejects user-writable `%TEMP%` binaries and accepts protected `System32`/`Program Files` binaries.
  - **Stale Temp Cleanup:** Deletes old stale temp files while preserving active ones.

---

## 2. Live Windows 11 Verification (`v0.9.0`)

- **Elevated Administrator (`Admin=True`) Live PDF Verification:** Verified live on Windows 11 Pro 26H2 in elevated Administrator mode across all 3 reporting modes (`Standard`, `OnePageSummary`, and `Advanced + --software`) — all completed with `Warnings=0` and valid A4 PDFs without disabling Chromium's sandbox.
- **WebView2 Standard/Admin Profile Isolation:** Verified live after elevated sessions that isolating `WebView2-User` vs `WebView2-Admin` eliminates `COMException (0x8007139F)` and renders live in-app preview cleanly.
- **Visual Verification:** Inspected all 7 refreshed `SysBrief v0.9.0` screenshots (`01` through `07`) confirming Language Selection, Light Mode, Dark Mode, Report Center with live WebView2 preview, One-Page A4 PDF, About dialog, and Two-Report Diff window with zero personal machine data.
- **Live `--silent --mask` Smoke Test:** Executed published `dist/win-x64/SysBrief.exe --lang tr-TR --mode OnePageSummary --silent --mask` cleanly (`ExitCode = 0`, `FileVersion = 0.9.0.0`, 1-page A4 PDF verified, sensitive fields redacted in JSON & HTML).

---

## 3. Explicitly Untested Scenarios (Not Claimed as Verified)

- **Windows 10 (22H2 / LTSC), ARM64, Active Directory Domain-Joined, and Edge/WebView2-absent systems** were not live-tested in this cycle.
- **Authenticode Code Signing:** Distributed binaries remain unsigned.
