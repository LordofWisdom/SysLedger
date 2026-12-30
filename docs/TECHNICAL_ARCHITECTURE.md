# Technical Architecture — SysLedger v0.9.7

**SysLedger** *(formerly previewed as SysBrief)* is a modular `.NET 10 LTS` solution with strict separation between UI, orchestration, read-only Windows data collection, reporting engines, localization, and security controls.

This document describes the current code on `main`: the version in its title and the changes under `[Unreleased]` in [CHANGELOG.md](../CHANGELOG.md). It is written for two readers: people who want to understand the design from the diagrams, and AI assistants that need exact type names, thresholds and rules before changing code. The user interface has its own guide: [UI_DESIGN.md](UI_DESIGN.md).

| If you want to know… | Read |
| --- | --- |
| which project may use which | [§1](#1-layers-and-dependencies) |
| what happens when a report is created | [§2](#2-end-to-end-execution-pipeline) |
| how the 0–100 score is calculated | [§4](#4-health-score-algorithm) |
| how the archive survives damage and locked files | [§6](#6-report-archive) |
| how a handover form is made | [§7](#7-handover-subsystem) |
| what is trusted and what is not | [§8](#8-trust-boundaries) |
| what is stored where | [§9](#9-data-on-disk) |
| which rules must never be broken | [§10](#10-critical-design-invariants) |
| where to make a change | [§11](#11-where-to-change-what) |

---

## 1. Layers and Dependencies

Dependencies point in one direction only. `Core`, `Reporting`, `Security` and `Localization` target plain `net10.0` and contain no Windows UI code, so the first test project runs them directly. The second one opens the pages and windows of the program. Everything Windows-specific is in `DataCollection` and `Application`.

```mermaid
flowchart TB
    APP["<b>Application</b> · net10.0-windows<br/>WPF windows, themes, WebView2 preview, silent CLI"]
    DC["<b>DataCollection</b> · net10.0-windows<br/>WMI/CIM, registry, Win32, event log"]
    RP["<b>Reporting</b> · net10.0<br/>PDF, HTML, JSON, CSV, DOCX, handover forms"]
    CORE["<b>Core</b> · net10.0<br/>orchestration, scoring, masking, archive, comparison, inventory, handover rules"]
    LOC["<b>Localization</b> · net10.0<br/>tr-TR, en-US"]
    SEC["<b>Security</b> · net10.0<br/>paths, processes, encoding, logging, links"]
    T["<b>Tests</b> · xUnit, net10.0"]
    TA["<b>App.Tests</b> · xUnit, net10.0-windows<br/>pages and windows outside the screen"]
    APP --> DC & RP & CORE & LOC & SEC
    DC --> CORE & LOC & SEC
    RP --> CORE & LOC & SEC
    CORE --> LOC & SEC
    T -.-> CORE & RP & SEC & LOC
    TA -.-> APP & DC
```

External packages: `Microsoft.Web.WebView2` (Application, optional at run time), `System.Management` / `System.Diagnostics.EventLog` / `ServiceController` (DataCollection), `PDFsharp 6.2.x` (Reporting, MIT; 6.5.0 and later are refused by a test because of their license).

## 2. End-to-End Execution Pipeline

```mermaid
flowchart TD
    A["App.xaml.cs (Entry Point / Global Crash Guard)"] --> B["UserPreferences + CommandLineGuard"]
    B --> C{"--silent CLI?"}
    C -- "Yes" --> D["ReportOrchestrator (Headless, Exit 0–3)"]
    C -- "No" --> E["MainWindow (WPF Shell, WorkArea-Clamped)"]
    E --> V["MainViewModel: one model for the pages Home, This Computer and Reports"]
    V --> F["ReportRunner"]
    V --> G["ReportsPage with ReportPreview (WebView2 without network)"]
    E --> H["SettingsWindow / ReportDiffWindow / HandoverFormWindow / UpdateDialog"]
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

A collector that cannot read a field never invents a value: the field is marked `Unverified` / `Doğrulanamadı` and a `CollectionWarning` is added. A failing PDF does not stop the other formats.

| Mode | Collected | Score |
| --- | --- | --- |
| One-Page Summary | core inventory | no |
| Standard | core inventory | no |
| Advanced | core inventory, peripherals, 30-day telemetry | yes |

Installed software is an option in every mode; DOCX is an option in Standard and Advanced.

---

## 3. Layer Responsibilities

| Layer | Target | Key Components |
| --- | --- | --- |
| **`src/Application`** | `net10.0-windows` (`SysLedger.exe`) | WPF UI: one window (`MainWindow`, `Views/Shell`) with the pages `HomePage`, `DevicePage` and `ReportsPage`, which share `MainViewModel`; `ReportRunner` creates a report, `LiveDevice` reads the live figures, `ReportPreview` shows a file in a WebView2 without network. Windows of their own (`SettingsWindow`, `ReportDiffWindow`, `AboutWindow`, `LanguageWindow`, `UpdateDialog`, `RenameReportDialog`, `ShareReportWindow`, `HandoverFormWindow`, `InventoryExportDialog`, `AppDialog`), light, dark and contrast themes, headless `--silent` CLI entrypoint. |
| **`src/Core`** | `net10.0` | `ReportOrchestrator`, `ReportArchiveService` (cross-process named `Mutex`, index sanitization, rollback rename, root-validated export), `ReportDiffService`, `HealthEvaluator`, reading rules that turn answers of Windows into report values without guessing (`BitLockerRules`, `DiskHealthRules`, `JoinStateRules`, `NetworkAdapterClassifier`, `SoftwareInventoryRules`, `SoftwareCategorizer`, `SerialNumberVerifier`), `SensitiveDataMasker`, `InventoryExporter` (offline Snipe-IT CSV / JSON), `Handover/*` (form rules, detected items, readable device details, immutable register), domain models (`CorporateHandoverMetadata`, `ReportOptions`, `HealthAnalysisResult`). |
| **`src/DataCollection`** | `net10.0-windows` | `SessionUser` (person signed in to the Windows session, when another account or Windows itself runs the program), `NetworkFolder` (folders on a server: a limited wait, and the address behind a drive letter), `JoinNative` (domain membership without WMI), `WmiClient` (timeout-guarded, caches successful queries only), `Win32HardwareNative` (`CfgMgr32`, 220-byte `DEVMODEW` `User32`, non-admin `IShellItem2` BitLocker), `EdidHelper`, `WindowsCoreInventoryCollector` (3-view Uninstall scan without `HKCU` 32-bit duplication, `SafeProcessRunner` for `nvidia-smi`/`dsregcmd`, accurate BitLocker WMI states), `WindowsPeripheralCollector`, `WindowsHealthTelemetryCollector` (2-pass 30-day XPath EventLog, PNP-correlated SMART, COM-released timeout-guarded offline WUA, deduplicated Minidump/`MEMORY.DMP`, opt-in LAN probe). |
| **`src/Reporting`** | `net10.0` | `PdfReportGenerator` (+ `.OnePage` + `PdfFontResolver` with `volatile` DCL & user-fonts fallback), `HtmlReportGenerator` (+ `.OnePage`, deterministic `script-src 'sha256-...'` CSP, `th.cellIndex` sorting, unified JS filters), `JsonReportGenerator` (`schemaVersion: 1`), `CsvReportGenerator`, `DocxReportGenerator`, `MaskedReportCopy` (masked PDF from a saved report), `Handover/*` (`DocxTemplateEngine`, `HandoverStandardForm`, `HandoverTemplateAutoTagger`, `HandoverFormGenerator`, template and branding stores). |
| **`src/Security`** | `net10.0` | `PathSecurity` (`IsSymlinkOrJunction` OneDrive-compatible `LinkTarget` check, `IsAllowedReportFilePath`, atomic writes), `SafeProcessRunner` (async stdout/stderr draining + timeout kill + Win32 `EscapeWindowsArgument`), `SafeTextEncoder` (HTML/XML 1.0/CSS/CSV), `CommandLineGuard`, `ExternalLinkGuard`, `UpdateCheckService`, `SafeTempFile`, `SafeDiagnosticLogger`. |
| **`src/Localization`** | `net10.0` | `JsonLocalizer` loading embedded `en-US.json` and `tr-TR.json` with automated key-parity tests. |

---

## 4. Health Score Algorithm

`HealthEvaluator.Evaluate` is deterministic: the same input always gives the same score. Each category starts at 100 and loses points when a rule fires; every rule also writes a finding with the measured value, the expected value, a severity and a reference standard.

```mermaid
flowchart TD
    IN["core inventory + telemetry + privilege"] --> C["7 categories, each 100 minus penalties<br/>not measurable = null"]
    C --> W["weighted average over the measured categories only"]
    W --> K{"critical findings"}
    K -->|"2 or more"| K2["score at most 39"]
    K -->|"exactly 1"| K1["score at most 59"]
    K -->|"none"| K0["unchanged"]
    K2 & K1 & K0 --> COV["data coverage = readable probes / 13, or / 14 with a battery"]
    COV --> S{"status"}
    S -->|"nothing measured or coverage below 35 %"| S0["Insufficient data"]
    S -->|"critical finding or score below 55"| S1["Critical"]
    S -->|"high finding or score below 80"| S2["Attention"]
    S -->|"otherwise"| S3["Good"]
```

| Category | Weight | Penalties |
| --- | :---: | --- |
| Storage | 22 | SMART failure −60 (critical) · wear ≥ 85 % −25 · otherwise a Windows warning for the drive −25 (medium) · C: below 10 % or 15 GB −35, below 20 % −15 · 5 or more disk errors in 30 days −25 |
| Security | 22 | no active antivirus −35 (critical) · BitLocker off −20 · a firewall profile off −20 · Secure Boot off −15 · TPM not ready −15 · UAC off −15 |
| Operating system | 18 | WHEA errors −30 · unexpected shutdowns −20, 3 or more −35 · stopped critical services up to −30 · license −15 · 3 or more service crashes −12 · no update for 90 days −12 · pending restart −10 · uptime over 14 days −10 |
| RAM | 12 | usage ≥ 92 % −40, ≥ 85 % −15 |
| CPU | 10 | temperature ≥ 90 °C −35, ≥ 85 °C −15 · load ≥ 90 % −15 |
| Battery | 8 | health below 70 %: 70 points, below 50 %: 35 points (no battery: not counted) |
| Network | 8 | only with the opt-in probe: DNS −25 · gateway −20 |

**Why it works this way:** a missing value must not look like good health, so it leaves the average instead of counting as 100, and coverage is shown beside the score. Status and score band are separate: one *High* finding is enough for *Attention* even at 90 points.

---

## 5. Masking and Comparison

`SensitiveDataMasker` runs **before** scoring, so findings can only quote masked values, and once more afterwards for generated text. The computer name becomes `HOST-xxxxxx` (HMAC-SHA256 with a random per-installation key that never enters a report); the same device therefore keeps one alias in all masked reports from the same installation. Free text is cleaned in two passes: known values of this report (computer, domain, account, serial numbers, organization) and patterns (profile paths, `\\server\share`, e-mail, MAC, IP, UUID; paths go first, so a share addressed by IP is still recognized). In text written by Windows or a driver, a department or location that is one everyday word is left alone, so “Intel Network Adapter” survives a department called “Network”. The field list is in [PRIVACY.md](../PRIVACY.md).

`ReportDiffService` compares two archived JSON files and never touches the live system. The older report is always the baseline. Every difference is one of *Improved, Regressed, Changed, Added, Removed*; the trend is *Regressed*, *Improved*, *Mixed* or *Stable* depending on which kinds occur. JSON files over 64 MB are not loaded.

---

## 6. Report Archive

`Reports_Index.json` is a convenience list; the report files are the truth. The index is therefore treated as untrusted input **and** as replaceable.

```mermaid
flowchart TD
    A["change requested<br/>register / rename / delete"] --> L["named mutex, 10 s at most"]
    L --> R{"read the index"}
    R -->|"file missing"| N["empty list"]
    R -->|"valid JSON"| OK["drop broken entries,<br/>clear paths outside the archive"]
    R -->|"damaged"| D["rebuild from Archive/*.json,<br/>keep the damaged file as a copy"]
    R -->|"locked by another program"| X["stop: nothing is written"]
    N & OK & D --> CH["apply the change"]
    CH --> W["write a temporary file, flush to disk, replace"]
    CH -->|"rename fails halfway"| RB["move the files back"]
    CH -->|"a file is in use while deleting"| U["the report stays listed and is reported as in use"]
```

- An index that cannot be opened is **never** overwritten with an empty list.
- When a report is deleted, its JSON file goes last, because the list can be rebuilt from it.
- Displaying the list never writes; repair happens with the next change.

---

## 7. Handover Subsystem

A handover form is a Word file for signing on paper, plus one immutable JSON record for analysis. Three sources lead to the same engine:

```mermaid
flowchart LR
    S1["SysLedger Standard Form<br/>built in code, 6 types, 2 languages"] --> V
    S2["organization's form with tags"] --> V
    S3["organization's form without tags"] --> AT["HandoverTemplateAutoTagger<br/>recognizes labels, writes tags into a copy"] --> V
    V["DocxTemplateEngine.Validate"] -->|"rejected"| E["error code, explained in the window"]
    V -->|"accepted"| F["Fill: tags, one table row per item"]
    REP["report JSON"] --> RF["HandoverRecordFactory<br/>refuses masked reports"] --> F
    P["connected monitor, keyboard,<br/>mouse, dock"] --> RF
    F --> DOC["CORP-LT-07_2026-12-24_Assign.docx"]
    F --> REC[".handover.json (written once)"]
    REC --> CSV["handover_records.csv<br/>handover_items.csv (rebuilt)"]
```

**Template safety.** A `.docx` is untrusted input. Refused: macro files, DTDs, more than 10 MB (200 MB unpacked, 2,000 entries), XML deeper than 256 levels, linked pictures or objects, ActiveX, embedded objects (by relationship type), DDE, LINK and file-loading fields in any part, two parts with one name, Word parts not named `.xml`, *Strict Open XML*. A link to the `.dotx` the form was made from is removed, because Word would contact that address whenever the form is opened. Ordinary hyperlinks stay.

**Recognizing an untagged form.** Paragraph text is folded (upper case, Turkish letters to ASCII, same length), then matched against a fixed list of Turkish and English labels. A *party* state (recipient, technician, approver) carries over from paragraph to paragraph, so a plain “Name:” goes to the right person. Only the first date becomes the form date; dates beside signatures stay empty for handwriting. The value goes into the text after the label or into the empty cell on its right. Anything not recognized with certainty is left alone, and the original file is never changed.

**Register.** The JSON record is the source; both CSV files are rebuilt from all records each time. A CSV that is open in Excel does not fail the form: the user is told, and the next form brings the CSV up to date. If the record itself cannot be written, the new `.docx` is removed again, so no form exists without its record. Columns: [HANDOVER_DATA.md](HANDOVER_DATA.md). Tags: [HANDOVER_TEMPLATES.md](HANDOVER_TEMPLATES.md).

---

## 8. Trust Boundaries

```mermaid
flowchart LR
    subgraph U["Untrusted input"]
        U1["command line"]
        U2["Reports_Index.json, report JSON"]
        U3["preferences.json"]
        U4["Word template, logo"]
        U5["device names, serials, software names"]
        U6["HTML in the preview"]
    end
    subgraph G["Guard"]
        G1["CommandLineGuard: allowlist"]
        G2["PathSecurity: inside the archive, right extension, no junction"]
        G3["damaged file kept, defaults used"]
        G4["size, depth and content limits; the logo is redrawn"]
        G5["SafeTextEncoder: HTML, CSS, XML, CSV"]
        G6["CSP + request filter + browser without network"]
    end
    subgraph O["Result"]
        O1["reports, forms, CSV"]
    end
    U1 --> G1 --> O1
    U2 --> G2 --> O1
    U3 --> G3 --> O1
    U4 --> G4 --> O1
    U5 --> G5 --> O1
    U6 --> G6 --> O1
```

Programs are started only by full path from protected folders (`SafeProcessRunner`, `ShellLauncher`), native libraries are loaded only from `System32`, and web links only from a fixed list (`ExternalLinkGuard`). Details and remaining risks: [SECURITY.md](../SECURITY.md).

---

## 9. Data on Disk

| Location | Content | Lifetime |
| --- | --- | --- |
| `<reports>\PDF`, `HTML`, `Archive` | reports; `Archive` holds JSON, CSV, DOCX | until the user deletes them |
| `<reports>\Shared` | masked PDF copies made in the Share window; not in the list | until the user deletes them |
| `<reports>\Reports_Index.json` | list shown under *Reports* | rebuilt when damaged |
| `<reports>\Reports_Index.damaged-*.json` | copy of a damaged list | until the user deletes it |
| `<reports>\Handover` | forms, `.handover.json` records, two CSV files | until the user deletes them |
| `%LocalAppData%\ITDeviceReporting\preferences.json` | settings and remembered handover details (never the recipient) | *Clear remembered details* removes the handover part |
| `…\Backups\before-<version>\` | settings from before an update, for a rollback | newest three; *Clear remembered details* deletes them |
| `…\preferences.json.damaged` | copy of unreadable settings | replaced by the next one |
| `…\Templates`, `…\Branding` | imported forms, organization logo | until replaced or cleared |
| `…\mask-alias.key` | key for `HOST-xxxxxx` | permanent; never in a report |
| `…\logs` | rotating, redacted logs | 3 files |

`<reports>` is the folder chosen by the user; the default is `Documents\IT Device Reporting\Reports` of the person signed in to Windows (`SessionUser`, `ReportFolderRules`), also when another account runs the program. `%LocalAppData%` is that of the account that runs it.

---

## 10. Critical Design Invariants

1. **Backward-Compatible User Paths:** `%LocalAppData%\ITDeviceReporting` and default `Documents\IT Device Reporting\Reports` are intentionally preserved across rebranding (`SysBrief` → `SysLedger`) so existing users retain settings and archives seamlessly.
2. **Pre-Evaluation Masking & Schema Preservation:** `SensitiveDataMasker.Apply` runs *before* `HealthEvaluator.Evaluate`, with `MaskPostEvaluation` after evaluation. `JsonReportGenerator` redacts local filesystem paths on a shallow clone of `ReportOutputFiles` when `IsMasked == true` so `schemaVersion: 1` and `ReportDiffService` remain 100% compatible without breaking live UI "Open Report/Folder" actions.
3. **Zero-Network Default Reporting:** `ReportOptions.EnableNetworkProbe` defaults to `false`. Only the opt-in single-shot startup update check (`UpdateCheckService`, off by default, disabled in `--silent`) or an explicit opt-in `--net-probe` / Settings toggle initiates network activity.
4. **Defense-in-Depth Archive Isolation:** `Reports_Index.json` is treated as untrusted input — every loaded path is validated for archive-root containment and expected extension before preview, shell-open, rename, delete, or export.
5. **Single Version Source:** `ITDeviceReporting.Core.AppInfo.Version` is read from the assembly version (set once in `Directory.Build.props`); UI, report metadata and diagnostic packages never hard-code a version.
6. **One Handover Row Builder:** `HtmlReportGenerator.BuildHandoverRows` is the single source for the technician / handover rows rendered by the HTML, PDF, DOCX and CSV generators, so every format shows the same fields in the same order.
7. **Read-Only Comparison:** `ReportDiffService` compares two archived JSON snapshots (`Compare`, `BuildAnalysis`, `BuildMarkdownSummary`) without touching the live system; the *Reports* page passes the two checked entries to `ReportDiffWindow`, which always uses the older one as the baseline.
8. **The Index Is Replaceable, the Reports Are Not:** an unreadable `Reports_Index.json` is rebuilt from the report files and never overwritten with an empty list; a report whose files are in use is not removed from the list.
9. **Records Before Convenience:** a handover form exists only together with its immutable `.handover.json`; CSV files are derived and may lag behind while they are open elsewhere.
10. **Output Belongs to the Person at the Computer:** the account that runs the program decides what can be read, the signed-in person where it is saved.
11. **No Form From Masked Data:** masked reports cannot produce handover forms or person fields in inventory exports.
12. **The Windows Region Does Not Change a Report:** `ReportCulture.Use` sets the culture of the report language for collection, evaluation, every generator and the comparison. Files for machines (JSON numbers, register, inventory) use the invariant culture. Text that Windows wrote for its own region is read with `ReportCulture.Windows`.

---

## 11. Where to Change What

| Change | Files |
| --- | --- |
| New collected field | `Core/Models/*` → `DataCollection/*Collector*.cs` → `Reporting/*Generator.cs` → both locale files → decide in `SensitiveDataMasker` whether it identifies a person or device → `PRIVACY.md` → test |
| How an answer of Windows is read | the rule class in `Core/Services` (see §3), not the collector; an unread value stays unverified → `Sprint08ReadingRulesTests`, `Sprint09ReadingRulesTests` |
| New health rule | `HealthEvaluator.cs` + `issue.*`, `rec.*`, `factor.*` texts + `FindingAccuracyTests` + the table in §4 |
| New report section | all generators, then regenerate `examples/` (see [DEVELOPMENT.md](DEVELOPMENT.md)) |
| New handover tag | `HandoverTemplateTags.cs`, `HandoverRecordFactory.BuildTagValues`, `HANDOVER_TEMPLATES.md` |
| New register column | append at the end in `HandoverLedger`, `HANDOVER_DATA.md`, `docs/schema` |
| New command line option | `CommandLineGuard.cs` allowlist + `App.xaml.cs` + [AUTOMATION.md](AUTOMATION.md) |
| New exit code | `RunExitCode` in `RunResult.cs` + `docs/schema/run-result.v1.json` + [AUTOMATION.md](AUTOMATION.md); existing codes keep their meaning |
| Any text on screen | `en-US.json` **and** `tr-TR.json`; `mode.*.title` and `home.privilege*` are also printed in reports |
| Color or control style | `LightTheme.xaml`, `DarkTheme.xaml` **and** `HighContrastTheme.xaml` in `Themes/`, then `Controls.xaml` or `Parts.xaml`; `ThemeContrastTests` checks the contrast |
| Page or window | `Views/` and `MainViewModel` (see [UI_DESIGN.md](UI_DESIGN.md)); `ITDeviceReporting.App.Tests` opens it in both languages |
| Message to the user | `AppDialog` (see [UI_DESIGN.md](UI_DESIGN.md)), not `MessageBox` |
