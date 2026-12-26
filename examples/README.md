# Sample Reports (`SysLedger v0.9.6`)

All sample files in this directory are generated directly by **SysLedger v0.9.6**'s production report generators (`PdfReportGenerator`, `HtmlReportGenerator`, `JsonReportGenerator`, `CsvReportGenerator`) using **100% synthetic demo data** (`CORP-LT-07`, `Lenovo ThinkPad X1 Carbon Gen 12`, `Contoso Enterprise IT (Demo)`, `PF4X9012-DEMO`, `10.20.4.42`, `AA:BB:CC:DD:EE:11`).

**Zero real hostnames, serial numbers, IP/MAC addresses, usernames, or local user paths are included.** The handover block uses the synthetic technician `Demo Technician` and physical condition `Good`.

The files are reproducible: `tests/ITDeviceReporting.Tests/ExampleReportsTests.cs` rebuilds them from the synthetic JSON (see `docs/DEVELOPMENT.md`).

| File | Mode & Language | Format | Highlights |
| --- | --- | --- | --- |
| [CORP-LT-07_OnePage-Summary_EN.pdf](CORP-LT-07_OnePage-Summary_EN.pdf) | One-Page Summary (`en-US`) | Native A4 PDF | Strict 1-page executive handover sheet generated in-process via `PDFsharp 6.2.4` |
| [CORP-LT-07_OnePage-Summary_EN.html](CORP-LT-07_OnePage-Summary_EN.html) | One-Page Summary (`en-US`) | Offline HTML5 | Self-contained single-file HTML summary with zero external resources |
| [CORP-LT-07_TekSayfa-Ozet_TR.pdf](CORP-LT-07_TekSayfa-Ozet_TR.pdf) | Tek Sayfalık Özet (`tr-TR`) | Native A4 PDF | Strict 1-page Turkish A4 summary demonstrating embedded Unicode TrueType fonts |
| [CORP-LT-07_Advanced-Health-Audit_EN.pdf](CORP-LT-07_Advanced-Health-Audit_EN.pdf) | Advanced Audit (`en-US`) | Native A4 PDF (4 pages) | Full hardware inventory, `96/100` health score, 30-day diagnostics, peripherals, findings & software |
| [CORP-LT-07_Advanced-Health-Audit_EN.html](CORP-LT-07_Advanced-Health-Audit_EN.html) | Advanced Audit (`en-US`) | Offline HTML5 | Interactive search, severity/software filters, table sorting & `script-src 'sha256-...'` CSP |
| [CORP-LT-07_Advanced-Health-Audit_EN.json](CORP-LT-07_Advanced-Health-Audit_EN.json) | Advanced Audit (`en-US`) | JSON (`schemaVersion: 1`) | Structured CMDB & Two-Report Diff snapshot |
| [CORP-LT-07_Advanced-Health-Audit_EN.csv](CORP-LT-07_Advanced-Health-Audit_EN.csv) | Advanced Audit (`en-US`) | CSV (UTF-8 BOM) | Excel-ready flat inventory export with OWASP CSV formula neutralization |
