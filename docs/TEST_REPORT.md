# Test & Verification Report — SysLedger v0.9.4

**Date:** 2026-12-16  
**Verification Environment:** Windows 11 (`x64`), `.NET 10 SDK` (`10.0.405`), xUnit `2.9.3`  
**Core Reporting Rule:** Only checks actually executed on `v0.9.4` are marked **PASSED**. Any environment or scenario not physically executed is explicitly labeled **NOT TESTED**.

---

## 1. Automated Build, Security & Unit Verification (`v0.9.4`)

| Check | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Clean Release Build (`-warnaserror`)** | `dotnet build SysLedger.sln -c Release -warnaserror` | **PASSED** | All 7 projects (`Localization`, `Security`, `Core`, `Reporting`, `DataCollection`, `Application -> SysLedger.dll`, `Tests`): **0 Warnings, 0 Errors**. |
| **Automated xUnit Test Suite** | `dotnet test tests/ITDeviceReporting.Tests/ITDeviceReporting.Tests.csproj -c Release --no-build` | **PASSED** | **138 / 138** passed, 0 failed, 0 skipped (Duration: ~0.8 s). Expanded from 109 baseline tests with 29 new `v0.9.4` tests (`V094ImprovementsTests.cs`). |
| **Software Categorizer & 32/64-bit Summary** | `V094ImprovementsTests.SoftwareCategorizer*` | **PASSED** | Verified all 11 standard enterprise categories, total/unique-publisher/version/64-bit/32-bit/System/User breakdown consistency. |
| **Multi-Source Serial Verification** | `V094ImprovementsTests.SerialNumberVerifier*` | **PASSED** | Verified `Verified`, `Detected`, `Conflicting`, `InvalidPlaceholder`, `Missing`, and `Unavailable` states across `Win32_BIOS`, `Win32_ComputerSystemProduct`, `Win32_SystemEnclosure`, and `Win32_BaseBoard` without fabricating values. |
| **Network Adapter Classification** | `V094ImprovementsTests.NetworkAdapterClassifier*` | **PASSED** | Verified Physical (Ethernet / Wi-Fi) vs Virtual (WSL / Hyper-V) vs VPN classification and IPv4/IPv6 splitting. |
| **One-Page Summary Technician Sign-Off** | `V094ImprovementsTests.OnePageSummaryIncludesTechnicianPhysicalConditionAndSignatureStrictlyOnePagePdf` | **PASSED** | Verified `tr-TR` and `en-US` physical condition checkboxes + technician name/signature/date in both HTML and native PDFsharp output, strictly **1 A4 page (`PageCount == 1`)**. |
| **Structured Logger & Secret Redaction** | `V094ImprovementsTests.SafeDiagnosticLoggerRedactsSecretsAndRecordsStructuredEventsAndMetrics` | **PASSED** | Verified `Bearer` tokens, `password=`, `api_key=ghp_...`, and `C:\Users\<name>` profile paths are redacted in both `app.log` and `app.events.jsonl` while recording correlation IDs, metrics, and WMI diagnostics. |
| **Diagnostic ZIP Export & Enterprise Scenarios** | `V094ImprovementsTests.DiagnosticPackageServiceExportsStandardizedMaskedZipAcrossEnterpriseJoinScenarios` | **PASSED** | Verified standardized 24-file `SysLedger_Diagnostic_*.zip` structure, SHA-256 `diagnostic_manifest.json`, 14-section `DEVELOPER_SUMMARY.md`, zero raw serial/IP/MAC/username leakage, non-mutation of live report, and Entra ID / Domain / Workgroup mock join scenarios. |
| **Localization Parity (`en-US` / `tr-TR`)** | `LocalizationTests` | **PASSED** | 100% key parity across all existing and new `v0.9.4` localization keys. |
| **NuGet Vulnerability Scan** | `dotnet list SysLedger.sln package --vulnerable --include-transitive` | **PASSED** | **0 vulnerable packages** across all 7 projects. |

---

## 2. Live Windows 11 (`x64`) Execution Checks (`v0.9.4`)

| Scenario | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Zero-Network Sandboxed `--silent --mask` One-Page Summary (`en-US`)** | `SysLedger.exe --lang en-US --mode OnePageSummary --out <temp> --silent --mask --no-docx` | **PASSED** | `ExitCode = 0`. Produced valid 1-page PDF (70.8 KB), HTML, JSON, CSV, and `Reports_Index.json`. |
| **Zero-Network Sandboxed `--silent --mask` Standard + Software (`en-US`)** | `SysLedger.exe --lang en-US --mode Standard --out <temp> --silent --mask --software --no-docx` | **PASSED** | `ExitCode = 0`. Collected 66 installed apps (30× 64-bit, 36× 32-bit), 10 network adapters, and gracefully reported `SerialStatus=Unavailable` across 4 WMI sources inside restricted sandbox without fabricating data. |

---

## 3. Explicitly Untested Real-Device Environments (`NOT TESTED` on `v0.9.4`)

The following environments were **not** physically executed in this session and are scheduled for upcoming field validation across 10–15 devices (see [TESTING_ENTERPRISE_SCENARIOS.md](TESTING_ENTERPRISE_SCENARIOS.md)):

- Physical **Windows 10 22H2** and **Windows 10 LTSC** (including Edge-removed endpoints).
- Live **Microsoft Entra ID Joined** and **Hybrid Joined** corporate endpoints (tested with mock data in unit tests only).
- Live **Active Directory Domain Joined** GPO-restricted endpoints (tested with mock data in unit tests only).
- Live physical **125% / 150% OS DPI** multi-monitor GUI walkthrough (Search box interaction, Report Center deletion flow, Developer Mode Settings card).
- Live **OneDrive Known Folder Move** interactive archive operations.
- **Windows ARM64** and **Authenticode-signed** binary execution.
