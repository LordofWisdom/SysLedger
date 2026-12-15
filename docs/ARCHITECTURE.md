# Architecture Overview — SysBrief

## Layered Project Structure

```text
ITDeviceReporting.App (SysBrief.exe — WPF, net10.0-windows)
  ├── MainWindow (responsive shell: adaptive header/nav, update banner, shortcuts, theme/lang/settings/about)
  ├── Views/GenerateReportView (responsive 3/2/1-col mode cards, archive status bar, quick option pills, progress, result)
  ├── Views/ReportCenterView + ReportCenterViewModel (adaptive master-detail, bulk delete, format chips, WebView2 preview, compare)
  ├── ReportDiffWindow (side-by-side baseline vs target diff analysis)
  ├── Themes (LightTheme.xaml, DarkTheme.xaml, Controls.xaml, ThemeManager.cs + DWM dark title bars)
  ├── Dialogs (LanguageWindow, SettingsWindow, UpdateDialog, AboutWindow, RenameReportDialog)
  └── UserPreferences (%LocalAppData%\ITDeviceReporting\preferences.json)
        │
        ▼
ITDeviceReporting.Core (net10.0)
  ├── ReportOrchestrator (async pipeline: Collect -> Evaluate -> Optional Mask -> HTML/PDF/JSON/DOCX/CSV -> Archive)
  ├── ReportArchiveService (PDF/, HTML/, Archive/, Reports_Index.json with cross-process Mutex + batch delete)
  ├── ReportDiffService (chronological JSON snapshot diffing)
  ├── HealthEvaluator (weighted 0–100 score + 4-state health category + independent Data Coverage %)
  └── Domain Models (CoreInventoryData, HealthTelemetryData, CrashDumpSummary, WindowsUpdateStatusInfo, ReportArchiveModels)
        │
   ┌────┼───────────────────────┬─────────────────────┐
   ▼    ▼                       ▼                     ▼
DataCollection            Reporting               Localization         Security
(net10.0-windows)         (net10.0)               (net10.0)            (net10.0)
- WmiClient (cached)      - HtmlReportGenerator   - JsonLocalizer      - PathSecurity (symlink + protected exe)
- Win32HardwareNative     - HtmlReportGenerator.OnePage                - SafeTextEncoder
- Core (.Hardware,        - PdfReportGenerator    - tr-TR.json         - CommandLineGuard
  .NetworkSecurity)       - PdfReportGenerator.OnePage                 - ExternalLinkGuard
- Peripheral / Health     - PdfFontResolver       - en-US.json         - UpdateCheckService
  (30d EventLogReader,    - JsonReportGenerator                        - SafeDiagnosticLogger
   Minidump, offline WUA) - DocxReportGenerator                        - SensitiveDataMasker / SafeTempFile
- EdidHelper              - CsvReportGenerator
```

## Report Execution Flow

1. **Validation & Optional UAC:** `PathSecurity.ValidateOutputDirectory` verifies write permissions before collecting data or offering optional UAC elevation.
2. **Read-Only Collection:** `WindowsCoreInventoryCollector` runs for all modes (`OnePageSummary`, `Standard`, `Advanced`) with per-section fault isolation (`RunSectionSafely`) and 4-view Uninstall registry scanning (`HKLM`/`HKCU` 64/32-bit). `WindowsPeripheralCollector`, `WindowsHealthTelemetryCollector` (30-day XPath Event Log, local Minidump/MEMORY.DMP metadata, offline WUA/KB status, Pending Reboot breakdown), and `HealthEvaluator` execute in `Advanced` mode.
3. **Optional Privacy Masking:** When `--mask` (or the Settings/Home toggle) is enabled, `SensitiveDataMasker` redacts serial numbers, UUID, MAC, IP addresses, and active usernames before report generation.
4. **Structured Output Generation:**
   - When `UseStructuredArchive = true` (default in GUI), outputs are routed into `<ArchiveRoot>\HTML\`, `<ArchiveRoot>\PDF\`, and `<ArchiveRoot>\Archive\` (JSON/CSV/optional DOCX).
   - `HtmlReportGenerator` renders either the strict single-page A4 executive template (`HtmlReportGenerator.OnePage.cs`) or the interactive multi-page dashboard (`Standard` / `Advanced`) using strict CSP and print-friendly Light styling independent of the app UI theme.
   - `PdfReportGenerator` renders A4 PDFs natively in-process using MIT-licensed `PDFsharp 6.2.4` and `PdfFontResolver` (local Windows TrueType Unicode fonts) — zero Edge/Chrome/WebView2 dependency, atomic write, and `%PDF-` header validation.
   - `JsonReportGenerator`, `CsvReportGenerator`, and optional `DocxReportGenerator` write companion archive files.
5. **Archive Indexing:** `ReportArchiveService.RegisterReport` updates `Reports_Index.json` atomically under a named cross-process `Mutex` so reports persist across restarts and appear immediately in Report Center.
