# Test & Verification Report — SysBrief v0.9.1

**Date:** 2026-12-15  
**Environments:**
- **Windows 11 (x64, Standard User & Elevated Administrator):** `.NET 10 SDK`, Microsoft Edge + WebView2 Runtime — direct build, automated test suite, and live `v0.9.1` Portable EXE verification.
- **Windows 10 22H2 (x64, Elevated Administrator):** Multi-disk desktop validation with `v0.9.0` across all TR/EN reporting modes; the 6 compatibility and layout findings identified directly drove `v0.9.1`.

**Development Status:** Active Development (Public Preview)

---

## 1. Automated Build, Test & Security Audit Results (`v0.9.1`)

| Check | Command / Target | Result |
| --- | --- | --- |
| **Clean Release Build** | `dotnet build IT-Device-Reporting.sln -c Release -warnaserror` | **PASS** — 0 Warnings, 0 Errors |
| **Automated xUnit Suite** | `dotnet test IT-Device-Reporting.sln -c Release` | **PASS** — **98 / 98 passed** (0 failed, 0 skipped) |
| **NuGet Vulnerability Scan** | `dotnet list IT-Device-Reporting.sln package --vulnerable --include-transitive` | **PASS** — 0 vulnerable packages across all 7 projects |
| **Secret / PII / Device Data Scan** | Source, XAML, JSON, Markdown, PS1, CI workflows, screenshots | **PASS** — 0 leaked secrets, device details, or local user paths |
| **Portable EXE & Slim ZIP** | `build/publish.ps1` | **PASS** — `SysBrief-v0.9.1-Portable-win-x64.exe` + `SysBrief-v0.9.1-Slim-win-x64.zip` + SHA-256 |

### New `v0.9.1` Regression Tests Added (92 -> 98 Tests)

- `DiskVendorInferenceHandlesNvmePrefixAndSeagateModelCodes`: Verifies generic storage bus filtering (`NVMe`, `SCSI`) and model-prefix resolution using synthetic drive model fixtures.
- `CustomBuiltSystemDetectionSeparatesRetailBoardsFromSerializedOemLaptops`: Verifies unserialized retail desktop boards classify as `Custom-Built PC` while serialized OEM laptops remain `OEM System`.
- `StandardReportOmitsSmartColumnAndRendersDashForEmptyNetworkCells`: Verifies Standard HTML omits `SMART Telemetry` and renders `—` instead of empty `<code></code>` pills.
- `OnePageReportIncludesFiveVolumesAndSelectsSystemDiskSerial`: Verifies 5+ fixed disk volumes, `System Disk SN (C:)`, and multi-disk aggregate health using synthetic storage fixtures.
- `InstalledSoftwareRedesignRendersLargeListInHtmlCsvAndDocxWithoutErrors`: Stress-tests 150 synthetic installed applications across HTML (summary strip, inline search, appendix ordering after Findings), CSV, and DOCX.
- `InstallDateNormalizerHandlesStandardFormatsAndRejectsGarbage`: Verifies ISO-8601 date normalization and invalid-date rejection.

---

## 2. Live `v0.9.1` Portable EXE Verification (Windows 11 x64)

Executed the packaged `dist/SysBrief-v0.9.1-Portable-win-x64.exe` (`FileVersion = 0.9.1.0`) in `--silent --software --mask` mode across all three reporting modes:

| Mode | Flags | Exit Code | Outputs Verified | Visual & Data Audit |
| --- | --- | :---: | --- | --- |
| **OnePageSummary** | `--lang tr-TR --silent --software --mask` | `0` | PDF, HTML, JSON, CSV | **1 / 1 A4 page**, no KPI ellipsis truncation, installed software count included cleanly, `0` mojibake |
| **Standard** | `--lang tr-TR --silent --software --mask --no-docx` | `0` | PDF, HTML, JSON, CSV | SMART column omitted, `[C:]` system disk pill shown, redesigned software table with clean pagination, no orphan trailing page, `0` mojibake |
| **Advanced** | `--lang tr-TR --silent --software --mask --docx` | `0` | PDF, HTML, JSON, CSV, DOCX | Findings & Recommendations rendered ahead of software appendix, executive summary strip + top publishers chips verified, clean word-boundary wrapping, `0` empty `<code>` pills, `0` mojibake |

---

## 3. Windows 10 22H2 Validation Notes

- `v0.9.0` was validated on Windows 10 22H2 across all TR/EN modes (`Warnings = 0`, all PDFs rendered cleanly).
- All 6 edge cases identified (Standard SMART column, generic bus storage vendor inference, One-Page 5+ volumes & `C:` disk serial, PDF orphan footer & empty network `<code>` pills, Custom PC vs OEM classification, and quick Home screen toggles) were fixed and verified via synthetic regression tests and live `v0.9.1` execution.

---

## 4. Explicitly Untested Scenarios (Not Claimed as Verified)

- **Direct Windows 10 hardware re-test of the `v0.9.1` binary:** Automated regression tests cover the multi-disk/network/board scenarios synthetically; running the `v0.9.1` EXE directly on physical Windows 10 hardware remains to be performed by the author.
- **ARM64, Active Directory Domain-Joined, and Edge/WebView2-absent systems** were not live-tested in this cycle.
- **Authenticode Code Signing:** Distributed binaries remain unsigned.
