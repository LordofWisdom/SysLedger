# Test & Verification Report — SysLedger v0.9.3

**Date:** 2026-12-15  
**Verification Environment:** Windows 11 (`x64`), `.NET 10 SDK` (`10.0.405`), xUnit `2.9.3`  
**Core Reporting Rule:** Only checks actually executed on `v0.9.3` are marked **PASSED**. Any environment or scenario not physically executed is explicitly labeled **NOT TESTED**.

---

## 1. Automated Build, Security & Unit Verification (`v0.9.3`)

| Check | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Clean Release Build (`-warnaserror`)** | `dotnet build IT-Device-Reporting.sln -c Release -warnaserror` | **PASSED** | All 7 projects (`Localization`, `Security`, `Core`, `Reporting`, `DataCollection`, `Application -> SysLedger.dll`, `Tests`): **0 Warnings, 0 Errors**. |
| **Automated xUnit Test Suite** | `dotnet test tests/ITDeviceReporting.Tests/ITDeviceReporting.Tests.csproj -c Release --no-build` | **PASSED** | **109 / 109** passed, 0 failed, 0 skipped (Duration: ~1 s). Expanded from 102 baseline tests with 7 new `v0.9.3` security, PII-leak, archive, CLI, and scoring regression tests (`AuditHardeningV093Tests.cs`). |
| **NuGet Vulnerability Scan** | `dotnet list IT-Device-Reporting.sln package --vulnerable --include-transitive` | **PASSED** | **0 vulnerable packages** across all 7 projects against `api.nuget.org`. |
| **5-Format `--mask` PII Leak Test** | `AuditHardeningV093Tests.MaskedReportLeaksZeroPiiAcrossAllFiveExportFormats` | **PASSED** | Verified zero leak of synthetic serials (system, disk, RAM), username, IPv4, IPv6, MAC, USB instance tail, gateway/DNS, and `C:\Users\...` paths across HTML, PDF, JSON, CSV, and DOCX XML, while preserving `ReportDiffService` JSON round-trip and live `report.Files`. |
| **Tampered Index & Export Defense** | `AuditHardeningV093Tests.ArchiveServiceSanitizesTamperedIndexPathsAndBlocksOutOfRootExport` | **PASSED** | Verified `LoadIndex` strips out-of-root `.exe` / `.ini` / mismatched-extension entries and `ExportReport` refuses to copy them. |
| **SafeProcessRunner & CLI Guards** | `AuditHardeningV093Tests.SafeProcessRunnerEscapesTrailingBackslashAndRejectsUntrustedPaths`, `CommandLineGuardSupportsNegativeAndNetProbeFlags` | **PASSED** | Verified Win32 trailing-backslash quoting (`"C:\IT Reports\\"`), untrusted path rejection, and `--no-software` / `--no-mask` / `--net-probe` / `--no-net-probe` parsing. |
| **Empty Telemetry Scoring & HTML CSP/Sorting** | `EmptyTelemetryDoesNotProduce100ExcellentScoreInAnyReport`, `HtmlReportUsesStrictScriptHashCspCellIndexSortingAndSafeXmlEscape` | **PASSED** | Verified `HasMeasuredScore == false` (`0` / `Insufficient Data`, never `100 / Mükemmel`), `script-src 'sha256-...'` CSP, `th.cellIndex` sorting, dual identical-model disk fault isolation, and XML 1.0 `U+FFFE`/`U+FFFF` stripping. |

---

## 2. Live Windows 11 (`x64`) Execution Checks (`v0.9.3`)

| Scenario | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Zero-Network Sandboxed `--silent --mask` One-Page Summary (`tr-TR`)** | `SysLedger.exe --mode OnePageSummary --lang tr-TR --out <temp> --silent --mask` | **PASSED** | `ExitCode = 0` inside zero-network sandbox. Produced valid PDF, HTML, JSON, CSV, and `Reports_Index.json`; temp directory removed cleanly afterward. |
| **Zero-Network Sandboxed `--silent --mask` Advanced (`en-US`)** | `SysLedger.exe --mode Advanced --lang en-US --out <temp> --silent --mask --no-docx` | **PASSED** | `ExitCode = 0` inside zero-network sandbox (confirming opt-in network probe stays off by default with zero outbound traffic). Produced valid multi-page PDF, HTML, JSON, and CSV. |

---

## 3. Explicitly Untested Environments (`NOT TESTED` on `v0.9.3`)

The following environments were **not** physically executed in this session and must be verified before declaring a stable `v1.0.0` release:

- Physical **Windows 10 22H2** and **Windows 10 LTSC** (including Edge-removed endpoints).
- Physical **Windows 11 OneDrive Known Folder Move** live interactive delete/rename/export smoke test (covered by unit test on `IsSymlinkOrJunction`, not yet manually exercised against live OneDrive cloud sync).
- Physical **Windows OS 125% and 150% DPI** multi-monitor GUI walkthrough (window clamping to `WorkArea` verified in code, not visually captured on physical scaled displays).
- **GPO-restricted Active Directory Domain** environment (standard user and elevated admin accounts).
- **Inno Setup 6 (`SysLedger-v0.9.3-Setup-win-x64.exe`)** live install/upgrade/uninstall execution on `v0.9.3` (will be verified upon running `build/publish.ps1` prior to GitHub release upload).
- **Windows ARM64** and **Authenticode-signed** binary execution.
