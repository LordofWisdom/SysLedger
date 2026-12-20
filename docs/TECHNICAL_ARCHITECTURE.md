# Technical Architecture — SysLedger v0.9.5

**SysLedger** *(formerly previewed as SysBrief)* is structured as a modular `.NET 10 LTS` solution with strict separation between UI, orchestration, read-only Windows data collection, reporting engines, localization, and security controls.

---

## 1. End-to-End Execution Pipeline

```mermaid
flowchart TD
    A["App.xaml.cs (Entry Point / Global Crash Guard)"] --> B["UserPreferences + CommandLineGuard"]
    B --> C{"--silent CLI?"}
    C -- "Yes" --> D["ReportOrchestrator (Headless, Exit 0/1)"]
    C -- "No" --> E["MainWindow (WPF Shell, WorkArea-Clamped)"]
    E --> F["GenerateReportView"]
    E --> G["ReportCenterView (Hardened WebView2)"]
    E --> H["SettingsWindow / ReportDiffWindow / UpdateDialog"]
    F --> D
    D --> I["PathSecurity.ValidateOutputDirectory"]
    I --> J["WindowsCoreInventoryCollector (WMI/CIM + SafeProcessRunner + Registry)"]
    J --> K{"Mode == Advanced?"}
    K -- "Yes" --> L["WindowsPeripheralCollector + WindowsHealthTelemetryCollector (Opt-in Net Probe)"]
    K -- "No" --> M{"MaskSensitiveData (--mask)?"}
    L --> M
    M -- "Yes" --> N["SensitiveDataMasker.Apply (Pre-Evaluation: HOST-xxxxxx alias via MaskAliasKeyStore, domain / tenant / account prefix masking)"]
    M -- "No" --> O{"Mode == Advanced?"}
    N --> O
    O -- "Yes" --> P["HealthEvaluator (0–100 Score + Coverage % + Insufficient Data Guard)"]
    O -- "No" --> Q["Report Generators"]
    P --> R["SensitiveDataMasker.MaskPostEvaluation (If Masked)"]
    R --> Q
    Q --> Q1["HtmlReportGenerator (SHA-256 CSP, CssStringEscape)"]
    Q --> Q2["PdfReportGenerator (PDFsharp 6.2.4, PdfFontResolver)"]
    Q --> Q3["JsonReportGenerator (schemaVersion: 1, Redacted Paths If Masked)"]
    Q --> Q4["CsvReportGenerator (OWASP CsvEscape, Fixed Columns)"]
    Q --> Q5["DocxReportGenerator (OpenXML tblGrid, XML 1.0 Sanitized)"]
    Q1 & Q2 & Q3 & Q4 & Q5 --> S["ReportArchiveService (Named Mutex + Rollback + Index Sanitization; masked runs use the alias in file names and index)"]
    S --> G
```

---

## 2. Layer Responsibilities

| Layer | Target | Key Components |
| --- | --- | --- |
| **`src/Application`** | `net10.0-windows` (`SysLedger.exe`) | Responsive WPF UI (`MainWindow`, `GenerateReportView`, `ReportCenterView`, `SettingsWindow`, `ReportDiffWindow`, `AboutWindow`, `LanguageWindow`, `UpdateDialog`, `RenameReportDialog`), Light/Dark themes, hardened WebView2 local preview, headless `--silent` CLI entrypoint. |
| **`src/Core`** | `net10.0` | `ReportOrchestrator`, `ReportArchiveService` (cross-process named `Mutex`, index sanitization, rollback rename, root-validated export), `ReportDiffService`, `HealthEvaluator`, `SensitiveDataMasker`, domain models (`CorporateHandoverMetadata`, `ReportOptions`, `HealthAnalysisResult`). |
| **`src/DataCollection`** | `net10.0-windows` | `WmiClient` (timeout-guarded, caches successful queries only), `Win32HardwareNative` (`CfgMgr32`, 220-byte `DEVMODEW` `User32`, non-admin `IShellItem2` BitLocker), `EdidHelper`, `WindowsCoreInventoryCollector` (3-view Uninstall scan without `HKCU` 32-bit duplication, `SafeProcessRunner` for `nvidia-smi`/`dsregcmd`, accurate BitLocker WMI states), `WindowsPeripheralCollector`, `WindowsHealthTelemetryCollector` (2-pass 30-day XPath EventLog, PNP-correlated SMART, COM-released timeout-guarded offline WUA, deduplicated Minidump/`MEMORY.DMP`, opt-in LAN probe). |
| **`src/Reporting`** | `net10.0` | `PdfReportGenerator` (+ `.OnePage` + `PdfFontResolver` with `volatile` DCL & user-fonts fallback), `HtmlReportGenerator` (+ `.OnePage`, deterministic `script-src 'sha256-...'` CSP, `th.cellIndex` sorting, unified JS filters), `JsonReportGenerator` (`schemaVersion: 1`), `CsvReportGenerator`, `DocxReportGenerator`. |
| **`src/Security`** | `net10.0` | `PathSecurity` (`IsSymlinkOrJunction` OneDrive-compatible `LinkTarget` check, `IsAllowedReportFilePath`, atomic writes), `SafeProcessRunner` (async stdout/stderr draining + timeout kill + Win32 `EscapeWindowsArgument`), `SafeTextEncoder` (HTML/XML 1.0/CSS/CSV), `CommandLineGuard`, `ExternalLinkGuard`, `UpdateCheckService`, `SafeTempFile`, `SafeDiagnosticLogger`. |
| **`src/Localization`** | `net10.0` | `JsonLocalizer` loading embedded `en-US.json` and `tr-TR.json` with automated key-parity tests. |

---

## 3. Critical Design Invariants

1. **Backward-Compatible User Paths:** `%LocalAppData%\ITDeviceReporting` and default `Documents\IT Device Reporting\Reports` are intentionally preserved across rebranding (`SysBrief` → `SysLedger`) so existing users retain settings and archives seamlessly.
2. **Pre-Evaluation Masking & Schema Preservation:** `SensitiveDataMasker.Apply` runs *before* `HealthEvaluator.Evaluate`, with `MaskPostEvaluation` after evaluation. `JsonReportGenerator` redacts local filesystem paths on a shallow clone of `ReportOutputFiles` when `IsMasked == true` so `schemaVersion: 1` and `ReportDiffService` remain 100% compatible without breaking live UI "Open Report/Folder" actions.
3. **Zero-Network Default Reporting:** `ReportOptions.EnableNetworkProbe` defaults to `false`. Only the opt-in single-shot startup update check (`UpdateCheckService`, off by default, disabled in `--silent`) or an explicit opt-in `--net-probe` / Settings toggle initiates network activity.
4. **Defense-in-Depth Archive Isolation:** `Reports_Index.json` is treated as untrusted input — every loaded path is validated for archive-root containment and expected extension before preview, shell-open, rename, delete, or export.
5. **Single Version Source:** `ITDeviceReporting.Core.AppInfo.Version` is read from the assembly version (set once in `Directory.Build.props`); UI, report metadata and diagnostic packages never hard-code a version.
6. **One Handover Row Builder:** `HtmlReportGenerator.BuildHandoverRows` is the single source for the technician / handover rows rendered by the HTML, PDF, DOCX and CSV generators, so every format shows the same fields in the same order.
7. **Read-Only Comparison:** `ReportDiffService` compares two archived JSON snapshots (`Compare`, `BuildAnalysis`, `BuildMarkdownSummary`) without touching the live system; Report Center passes the two checked entries to `ReportDiffWindow`, which always uses the older one as the baseline.
