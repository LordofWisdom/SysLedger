# Architecture Overview — SysBrief

## Layered Project Structure

```text
ITDeviceReporting.App (SysBrief.exe — WPF, net10.0-windows)
  ├── MainWindow (shell: header, tabs, keyboard shortcuts, theme/lang/settings/about)
  ├── Views/GenerateReportView (3 modes, active option pills, progress, result + copy path + Data Coverage)
  ├── Views/ReportCenterView + ReportCenterViewModel (archive list, elevation-isolated WebView2 preview, compare)
  ├── ReportDiffWindow (side-by-side baseline vs target diff analysis)
  ├── Themes (LightTheme.xaml, DarkTheme.xaml, Controls.xaml, ThemeManager.cs + DWM dark title bars)
  ├── Dialogs (LanguageWindow [first launch], SettingsWindow, AboutWindow, RenameReportDialog)
  └── UserPreferences (%LocalAppData%\ITDeviceReporting\preferences.json)
        │
        ▼
ITDeviceReporting.Core (net10.0)
  ├── ReportOrchestrator (async pipeline: Collect -> Evaluate -> Optional Mask -> HTML/PDF/JSON/DOCX/CSV -> Archive)
  ├── ReportArchiveService (PDF/, HTML/, Archive/, Reports_Index.json with cross-process Mutex)
  ├── ReportDiffService (chronological JSON snapshot diffing)
  ├── HealthEvaluator (weighted 0–100 score + independent Data Coverage %)
  └── Domain Models (CoreInventoryData, CorporateHandoverMetadata, InstalledSoftwareInfo, ReportArchiveModels, ReportDiffModels)
        │
   ┌────┼───────────────────────┬─────────────────────┐
   ▼    ▼                       ▼                     ▼
DataCollection            Reporting               Localization         Security
(net10.0-windows)         (net10.0)               (net10.0)            (net10.0)
- WmiClient (cached)      - HtmlReportGenerator   - JsonLocalizer      - PathSecurity (symlink + protected exe)
- Win32HardwareNative     - HtmlReportGenerator.OnePage                - SafeTextEncoder
- Core (.Hardware,        - PdfReportGenerator    - tr-TR.json         - CommandLineGuard
  .NetworkSecurity)       - JsonReportGenerator   - en-US.json         - ExternalLinkGuard
- Peripheral / Health     - DocxReportGenerator                        - SafeDiagnosticLogger
- EdidHelper              - CsvReportGenerator                         - SensitiveDataMasker / SafeTempFile
```

## Report Execution Flow

1. **Validation & Optional UAC:** `PathSecurity.ValidateOutputDirectory` verifies write permissions before collecting data or offering optional UAC elevation.
2. **Read-Only Collection:** `WindowsCoreInventoryCollector` runs for all modes (`OnePageSummary`, `Standard`, `Advanced`) with per-section fault isolation (`RunSectionSafely`). `WindowsPeripheralCollector`, `WindowsHealthTelemetryCollector`, and `HealthEvaluator` execute only in `Advanced` mode.
3. **Optional Privacy Masking:** When `--mask` (or the Settings toggle) is enabled, `SensitiveDataMasker` redacts serial numbers, UUID, MAC, IPv4, and active usernames before report generation.
4. **Structured Output Generation:**
   - When `UseStructuredArchive = true` (default in GUI), outputs are routed into `<ArchiveRoot>\HTML\`, `<ArchiveRoot>\PDF\`, and `<ArchiveRoot>\Archive\` (JSON/CSV/optional DOCX).
   - `HtmlReportGenerator` renders either the strict single-page A4 executive template (`HtmlReportGenerator.OnePage.cs`) or the interactive multi-page dashboard (`Standard` / `Advanced`) using strict CSP and print-friendly Light styling independent of the app UI theme.
   - `PdfReportGenerator` converts the generated HTML into an A4 PDF via verified local Microsoft Edge/Chrome headless print-to-pdf (Chromium sandbox enabled, `--do-not-de-elevate --edge-skip-compat-layer-relaunch` for elevated sessions, atomic write, `%PDF-` header validation).
   - `JsonReportGenerator`, `CsvReportGenerator`, and optional `DocxReportGenerator` write companion archive files.
5. **Archive Indexing:** `ReportArchiveService.RegisterReport` updates `Reports_Index.json` atomically under a named cross-process `Mutex` so reports persist across restarts and appear immediately in Report Center.
