<p align="center">
  <img src="assets/logo/logo-readme.png" alt="SysLedger Logo" width="136" height="136" />
</p>

<h1 align="center">SysLedger</h1>

<p align="center">
  <strong>SysLedger reads the hardware, software and health of a Windows 10/11 computer and turns them into a system report and a ready-to-sign equipment handover form.</strong><br />
  Works offline, needs no server, and changes no setting on the computer.
</p>

<p align="center">
  <a href="README_TR.md"><strong>🇹🇷 Türkçe Dokümantasyon (README_TR.md)</strong></a> &nbsp;·&nbsp;
  <a href="PRIVACY.md"><strong>Privacy &amp; Data Inventory</strong></a> &nbsp;·&nbsp;
  <a href="AI_DISCLOSURE.md"><strong>AI Transparency Disclosure</strong></a> &nbsp;·&nbsp;
  <a href="SECURITY.md"><strong>Security Policy</strong></a> &nbsp;·&nbsp;
  <a href="CHANGELOG.md"><strong>Changelog</strong></a>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/version-0.9.6%20(Preview)-1D4ED8?style=flat-square" alt="Version 0.9.6" />
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%2F%2011%20(x64)-0F2942?style=flat-square" alt="Windows 10/11 x64" />
  <img src="https://img.shields.io/badge/.NET-10%20LTS%20(WPF)-512BD4?style=flat-square" alt=".NET 10 LTS" />
  <img src="https://img.shields.io/badge/mode-Read--Only%20%26%20Offline-15803D?style=flat-square" alt="Read-Only & Offline" />
  <img src="https://img.shields.io/badge/license-MIT-0EA5E9?style=flat-square" alt="MIT License" />
</p>

<p align="center">
  <strong>Author:</strong> Mustafa Gültekin &nbsp;·&nbsp;
  <a href="https://github.com/LordofWisdom">GitHub</a> &nbsp;·&nbsp;
  <a href="https://www.linkedin.com/in/mustafa1gultekin/">LinkedIn</a>
</p>

---

## 1. Overview

SysLedger does two jobs with one scan:

1. **System report:** hardware, installed software, network, security and 30-day health as PDF, HTML, JSON, CSV or DOCX, for audits, support and before / after comparisons.
2. **Equipment handover:** the same data fills an assignment or return form with the device, its serial number and connected equipment, ready to print and sign. Each form is also saved as a record for Excel or Power BI.

It is made for IT staff in small and mid-sized organizations without a central inventory system, for field technicians, and for computers without internet access. It is not a central asset management system: it does not scan a network, manage devices remotely or collect electronic signatures.

**SysLedger** *(formerly previewed as SysBrief / IT Device Reporting)* is a local, strictly **read-only** Windows 10/11 desktop and headless CLI utility built with C# and WPF (.NET 10 LTS). It gathers verified Windows system information, hardware inventory, peripheral discovery, installed software, security posture, and 30-day system diagnostics directly from native Windows interfaces (WMI/CIM, Win32 `CfgMgr32`/`User32`/`Shell32`/`Propsys`, Registry, Event Logs, and offline Windows Update Agent metadata) and exports print-ready **PDF, HTML, JSON, CSV**, and optional **DOCX** reports.

SysLedger produces **browser-independent native A4 PDF system reports** directly in-process via MIT-licensed `PDFsharp 6.2.4` — requiring zero Microsoft Edge, Google Chrome, WebView2, or internet access during reporting. Every UI screen and generated document supports both **English (`en-US`)** and **Turkish (`tr-TR`)**.

---

## 2. Screenshots

> All screenshots were captured from the **SysLedger v0.9.6** UI using 100% synthetic demo data (`CORP-LT-07`, `C:\SysLedger-Demo\Reports`, `Demo Technician`) — zero real hostnames, serial numbers, network addresses or personal data.

| Main Window — Light Mode (Technician & Handover open) | Main Window — Dark Mode |
| :---: | :---: |
| ![Main Window Light](docs/screenshots/02-main-light.png) | ![Main Window Dark](docs/screenshots/03-main-dark.png) |

| Report Center (In-App Preview) | Compare Selected — Trend Analysis |
| :---: | :---: |
| ![Report Center](docs/screenshots/04-report-center.png) | ![Report Comparison](docs/screenshots/07-report-diff.png) |

| Handover Form with Live Preview |
| :---: |
| ![Handover Form](docs/screenshots/08-handover-form.png) |

| One-Page A4 PDF Summary | Language Selection | About |
| :---: | :---: | :---: |
| ![One-Page A4 Summary](docs/screenshots/05-one-page-pdf.png) | ![Language Selection](docs/screenshots/01-language-selection.png) | ![About](docs/screenshots/06-about-dialog.png) |

---

## 3. Key Features

- **Three Purpose-Built Reporting Modes**
  - **One-Page Summary Report:** Strict single-page A4 PDF + HTML + JSON + CSV executive summary with structured **Physical Condition** checkboxes (`Good / Minor Wear / Damaged`), notes, and **Technician Name / Signature / Date** sign-off. Technician name, asset tag, assigned user, physical condition and notes are entered once in the **Technician & Handover** panel and appear in every output format (PDF, HTML, DOCX, CSV, JSON).
  - **Standard Reporting:** Core hardware inventory, BIOS/motherboard, multi-source verified serial numbers, CPU, RAM modules, GPU, storage volumes, OS & licensing, Entra ID / Active Directory Domain / Workgroup join status, Physical/Virtual/VPN network adapters, security posture (Secure Boot, TPM, BitLocker, Antivirus), and categorized 32-bit/64-bit installed software inventory.
  - **Advanced Reporting:** Full Standard scope plus active peripheral discovery (`CfgMgr32` present-only, EDID monitors, docking/power, HID, USB), 30-day Windows Event Log diagnostics (dedicated `Level=1` Critical pass + `Level=2`/`Level=3` Storage/WHEA/Display/Service crash analysis), local `Minidump` & `MEMORY.DMP` metadata inspection, strictly offline Windows Update / KB analysis, detailed Pending Reboot breakdown, deterministic 0–100 health scoring with 4-state status (`Good`, `Needs Attention`, `Critical`, `Insufficient Data`) and independent **Data Coverage (%)**.
- **Multi-Source Device Serial Verification (`SerialNumberVerifier`):** Cross-checks `Win32_BIOS`, `Win32_ComputerSystemProduct`, `Win32_SystemEnclosure`, and `Win32_BaseBoard`, rejects OEM placeholders, detects conflicts, and reports explicit verification statuses (`Verified`, `Detected`, `Missing`, `InvalidPlaceholder`, `Conflicting`, `Unavailable`) without fabricating values.
- **Categorized 32-bit & 64-bit Software Inventory (`SoftwareCategorizer`):** Scans `HKLM` (64-bit & 32-bit/WOW6432Node) and `HKCU` Uninstall hives, deduplicates entries while preserving distinct 32/64-bit installs, tracks System vs User scope, and classifies applications across 11 enterprise categories with consistent summary counts across HTML, PDF, CSV, and JSON.
- **Rich Multi-Adapter Network Inventory (`NetworkAdapterClassifier`):** Reports Physical vs Virtual vs VPN adapters, Ethernet vs Wi-Fi media types, connection status, IPv4 & IPv6 addresses, subnet masks/CIDR prefixes, MAC, DHCP, DNS, gateways, link speeds, and configured VLAN IDs (never guessed when unconfigured).
- **Developer Mode & Diagnostic Export Center:** Opt-in **Developer Options** in Settings providing structured JSONL/text diagnostics, WMI/CIM timing & HResult tracking, performance metrics, and one-click privacy-masked `SysLedger_Diagnostic_YYYYMMDD_HHMMSS.zip` packages (with a 14-section `DEVELOPER_SUMMARY.md` and SHA-256 manifest) for multi-device troubleshooting.
- **Browser-Independent Native A4 PDF Engine (`PDFsharp 6.2.4`, MIT):** In-process A4 PDF system reports with embedded Unicode TrueType fonts (`Segoe UI` / `Arial` / `Consolas`), repeating table headers, orphan-heading protection, and strict 1-page executive summaries — zero browser or internet dependency.
- **Offline Interactive HTML System Reports:** Single-file HTML5 reports protected by a deterministic **`script-src 'sha256-...'`** Content-Security-Policy, unified global search + severity/software filters, per-table column sorting, and print-friendly Light styling.
- **Report Center (`Raporlarım`) & Two-Report Diff:** Centralized local archive (`PDF/`, `HTML/`, `Archive/`, `Reports_Index.json`) with hardened WebView2 in-app PDF/HTML preview, zoom controls, search, safe rename with rollback, root-validated export, confirmed single/visible-batch deletion, and side-by-side JSON comparison (`ReportDiffWindow`): tick two reports and press **Compare Selected** to get an overall trend (Improved / Regressed / Mixed / Stable), key findings, category filters and a Markdown summary you can paste into a ticket.
- **Privacy-Safe Masked Sharing (`--mask`):** Redacts system/disk/RAM/peripheral/monitor serials, UUIDs, MACs, IPv4 & IPv6 addresses, USB/PnP instance IDs, usernames and account prefixes, job titles, domain / workgroup and Microsoft Entra tenant names (also inside program and service names), findings/warnings free text, and local user-profile JSON paths before external sharing. The computer name is replaced in report content, output file names and `Reports_Index.json` with a keyed alias (`HOST-xxxxxx`) derived from a random per-installation key (`%LocalAppData%\ITDeviceReporting\mask-alias.key`), so masked reports from the same machine stay comparable without revealing the real name. IPv4 / IPv6 addresses keep only the first octet / group (`10.*.*.*`, `fe80:****:****`). The full field-by-field list, including what is **not** masked, is in [PRIVACY.md](PRIVACY.md).
- **Offline by Default + Opt-In Network Features:** With default settings SysLedger makes no outbound network calls, neither at startup nor during reporting. Only two features can use the network, and both are off by default: the startup version check (one HTTPS request to GitHub Releases, enabled in Settings) and the local LAN gateway ICMP ping / DNS TCP 53 probe (enabled in Settings or via `--net-probe`).
- **Offline Inventory Export for Snipe-IT & Others (`--export-inventory`):** Report Center → *Export Inventory* (selected reports) or the CLI turns saved reports into one Snipe-IT importer CSV and a versioned JSON (`sysledger.inventory.v1`), newest report per device. SysLedger never connects to the target system; you upload the file. Details in [docs/HANDOVER_DATA.md](docs/HANDOVER_DATA.md).
- **Handover Forms & Analytics Register:** *Create Handover Form* produces a one-page standard form with your logo, device details, commitment text and signature boxes, or fills your organization's own Word form; ordinary forms without `{{Tag}}` placeholders are recognized by their labels (form number = computer name, detected computer, external monitors, keyboards, mice and docks, hand-entered accessories; assignment, temporary and return forms) and writes each form as a structured record plus Power BI-ready CSV tables. The standard form can be saved as an editable Word template. See [docs/HANDOVER_TEMPLATES.md](docs/HANDOVER_TEMPLATES.md).
- **Headless Fleet Automation (`--silent`):** Unattended CLI scanning for GPO, Intune, SCCM, or scheduled IT asset documentation with clean exit codes (`0` / `1`) and zero modal popups.
- **Light & Dark Themes + Bilingual UX (`en-US` / `tr-TR`):** Instant runtime theme switching (`Ctrl+T`) with native Windows dark title bars, responsive half-screen layout (`MinWidth="640"`), and one-click language switching.

---

## 4. Use Cases

- **IT Asset Handover & Onboarding:** Print or archive a 1-page A4 hardware & security handover sheet signed by the technician.
- **Hardware & Software Audits:** Capture multi-view Windows Uninstall software inventories (64-bit/32-bit, MSI/EXE, ISO-8601 install dates) alongside hardware specs in CSV/JSON/PDF/DOCX.
- **Air-Gapped & GPO-Locked Endpoints:** Generate full A4 PDF and HTML reports on isolated Windows 10/11 machines without Edge, Chrome, or internet access.
- **Before/After Maintenance Diffing:** Compare two archived JSON snapshots side-by-side to track RAM upgrades, disk space trends, BIOS/OS updates, battery wear, serial-number, network adapter and software changes, with an automatic trend verdict.
- **Helpdesk & External Ticket Sharing:** Export `--mask` sanitized reports with serial numbers, user names, the computer / domain / tenant names and internal IP addresses masked (see [PRIVACY.md](PRIVACY.md) for the fields that stay visible).

---

## 5. System Requirements

- **Operating System:** Windows 10 (64-bit, 1809+) or Windows 11 (64-bit)
- **Setup / Portable EXE:** Self-contained `.NET 10` — **no external .NET runtime, Edge, or Chrome required**
- **Slim ZIP Only:** `.NET 10 Desktop Runtime (x64)`
- **In-App Preview (Optional):** Microsoft Edge WebView2 Runtime (only used inside the Report Center preview pane; PDF export works completely without it)
- **Building from Source:** `.NET 10 SDK` (Windows x64) + optional Inno Setup 6 (`ISCC.exe`) for `Setup.exe`

---

## 6. Installation

Download the package matching your workflow from [GitHub Releases](https://github.com/LordofWisdom/SysLedger/releases):

1. **Windows Installer (Recommended):** `SysLedger-v0.9.6-Setup-win-x64.exe` — Turkish/English wizard, least-privilege per-user default, preserves user preferences and report archives across upgrades and uninstallation.
2. **Portable Single-File EXE (USB / Zero-Install):** `SysLedger-v0.9.6-Portable-win-x64.exe` — run directly with no installation.
3. **Compact Slim ZIP:** `SysLedger-v0.9.6-Slim-win-x64.zip` — requires `.NET 10 Desktop Runtime (x64)`.

**Upgrading from SysBrief (v0.9.0 – v0.9.2):** The SysLedger installer detects an existing SysBrief installation, removes it silently (shortcut, Start menu group, old `SysBrief.exe`) and installs under the SysLedger name. Your preferences in `%LocalAppData%\ITDeviceReporting` and archived reports are kept.

Always verify integrity against `SHA256SUMS.txt`:

```powershell
Get-FileHash .\SysLedger-v0.9.6-Setup-win-x64.exe -Algorithm SHA256
```

Release packages are currently **not code-signed**; see the [Code signing policy](#code-signing-policy).

---

## 7. Quick Start

### From Release Binary
1. Launch `SysLedger.exe`.
2. Choose **English** or **Türkçe** on first startup (saved locally).
3. Select **One-Page Summary**, **Standard Reporting**, or **Advanced Reporting**.
4. Review generated PDF/HTML/JSON/CSV files directly or inside **Report Center**.

### From Source
```powershell
dotnet build SysLedger.sln -c Release -warnaserror
dotnet test tests/ITDeviceReporting.Tests/ITDeviceReporting.Tests.csproj -c Release
dotnet run --project src\Application\ITDeviceReporting.App.csproj -c Release
```

---

## 8. Usage (GUI & Headless CLI)

```powershell
# Headless silent One-Page Summary (zero UI windows — ideal for GPO / Intune / SCCM)
.\SysLedger.exe --lang en-US --mode OnePageSummary --out "\\fileserver\ITReports" --silent

# Silent Advanced audit with masked PII, no DOCX, strictly offline (default)
.\SysLedger.exe --lang en-US --mode Advanced --out "C:\ITReports" --silent --software --mask --no-docx

# Silent Advanced audit opting in to local LAN Gateway Ping + DNS TCP 53 probe
.\SysLedger.exe --lang tr-TR --mode Advanced --out "C:\ITReports" --silent --net-probe

# Interactive GUI auto-run
.\SysLedger.exe --lang en-US --mode Standard --out "C:\ITReports" --autorun

# Offline inventory export of all saved reports (Snipe-IT CSV + JSON); no data collection, no network
.\SysLedger.exe --export-inventory "C:\ITReports" --out "C:\ITReports\Export" --format both
```

**Supported CLI Flags:**
`--mode <OnePageSummary|Standard|Advanced>`, `--lang <tr-TR|en-US>`, `--out <path>`, `--autorun`, `--silent`, `--software`, `--no-software`, `--mask`, `--no-mask`, `--docx`, `--no-docx`, `--net-probe`, `--no-net-probe`, `--choose-lang`, `--export-inventory <path>`, `--format <snipeit|json|both>`.

---

## 9. Sample Reports & Output Formats

Browse real, ready-to-open **100% synthetic** (`CORP-LT-07`) sample outputs generated by `SysLedger v0.9.6` (reproducible via `ExampleReportsTests`) in [examples/](examples/README.md):

- **One-Page A4 PDF Summary:** [English PDF](examples/CORP-LT-07_OnePage-Summary_EN.pdf) · [Turkish PDF](examples/CORP-LT-07_TekSayfa-Ozet_TR.pdf) · [Offline HTML](examples/CORP-LT-07_OnePage-Summary_EN.html)
- **Full Advanced Health & Inventory Audit:** [4-Page A4 PDF](examples/CORP-LT-07_Advanced-Health-Audit_EN.pdf) · [Interactive Offline HTML](examples/CORP-LT-07_Advanced-Health-Audit_EN.html) · [CMDB JSON (`schemaVersion: 1`)](examples/CORP-LT-07_Advanced-Health-Audit_EN.json) · [Excel-Safe CSV](examples/CORP-LT-07_Advanced-Health-Audit_EN.csv)

| Format | Generator | Highlights |
| --- | --- | --- |
| **PDF** | `PdfReportGenerator` | Native in-process A4 (`PDFsharp 6.2.4`), embedded Turkish TrueType fonts, strict 1-page summary or paginated technical audit |
| **HTML** | `HtmlReportGenerator` | Single-file offline HTML5, SHA-256 script CSP, unified global/severity/software filters, per-table sorting, Light print layout |
| **JSON** | `JsonReportGenerator` | `schemaVersion: 1` structured snapshot for CMDB ingestion & Two-Report Diff (redacts local file paths when `--mask` is active) |
| **CSV** | `CsvReportGenerator` | UTF-8 with BOM for Excel compatibility, consistent columns (`SystemUuid` always emitted), OWASP CSV formula neutralization |
| **DOCX** | `DocxReportGenerator` | Optional dependency-free OpenXML `.docx` (`--docx` / Settings) with valid `<w:tblGrid>` and XML 1.0 character sanitization |

---

## 10. Project Architecture

```text
SysLedger/
├── src/
│   ├── Core/            # Domain models, ReportOrchestrator, HealthEvaluator, ReportArchiveService, ReportDiffService, SensitiveDataMasker
│   ├── DataCollection/  # Cached WmiClient, Win32HardwareNative (CfgMgr32/User32/Shell32), EdidHelper, Core/Peripheral/Health collectors
│   ├── Reporting/       # Offline HTML (SHA-256 CSP), Native PDFsharp A4 PDF, JSON (schema v1), OpenXML DOCX, RFC-4180 CSV
│   ├── Security/        # PathSecurity, SafeProcessRunner, SafeTextEncoder, CommandLineGuard, ExternalLinkGuard, UpdateCheckService, SafeDiagnosticLogger
│   ├── Localization/    # Embedded en-US.json & tr-TR.json localizer
│   └── Application/     # Responsive WPF UI (MainWindow, GenerateReportView, ReportCenterView, SettingsWindow, ReportDiffWindow, Themes)
├── assets/              # Vector SVG logo, Light/Dark PNGs, multi-resolution app.ico, 1280x640 social-preview.png
├── build/               # publish.ps1 (build/test/audit/package) & installer.iss (Inno Setup 6)
├── docs/                # Architecture, Code Review, Patch, Test & Enterprise Field Test Scenarios
├── examples/            # 100% synthetic sample PDF, HTML, JSON, and CSV outputs (CORP-LT-07)
├── tests/               # Automated xUnit suite (472 tests)
├── llms.txt             # Structured product metadata for AI assistants and search discoverability
├── PRIVACY.md           # Data inventory: collected fields, masking status, local data flow
├── SysLedger.sln        # Visual Studio / .NET 10 solution
└── .github/             # CI workflow (build.yml), Dependabot config, Issue & PR templates
```

See [docs/TECHNICAL_ARCHITECTURE.md](docs/TECHNICAL_ARCHITECTURE.md) for data-flow diagrams, algorithms and module boundaries, and [docs/UI_DESIGN.md](docs/UI_DESIGN.md) for the design of the user interface.

---

## 11. Technology Stack

- **Runtime & UI:** C# / `.NET 10 LTS` (`net10.0-windows`), WPF/XAML
- **Native Windows APIs:** `System.Management` (WMI/CIM), `System.Diagnostics.EventLog` (XPath `EventLogReader`), `System.ServiceProcess.ServiceController`, Win32 P/Invoke (`CfgMgr32`, `User32`, `Shell32`, `Propsys`, `Dwmapi`)
- **PDF & Office Export:** `PDFsharp 6.2.4` (MIT License), built-in `System.IO.Compression` (OpenXML DOCX)
- **Optional In-App Preview:** `Microsoft.Web.WebView2 1.0.4402.50`
- **Packaging & Testing:** Inno Setup 6 (`installer.iss`), PowerShell (`build/publish.ps1`), `xUnit 2.9.3`

Full dependency attributions are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

---

## 12. Configuration

- **User Preferences:** `%LocalAppData%\ITDeviceReporting\preferences.json` *(technical folder preserved for backward compatibility with previous `v0.9.x` installations)*
- **Default Report Archive:** `Documents\IT Device Reporting\Reports` (`PDF/`, `HTML/`, `Archive/`, `Reports_Index.json`) — configurable in Settings
- **Diagnostic Logs:** `%LocalAppData%\ITDeviceReporting\logs\app.log` (512 KB cap, 3 rotating files, user profile paths redacted)

---

## 13. Troubleshooting

- **Fields show `Administrator privileges required` or `Unverified`:** Run with UAC elevation when prompted to access restricted TPM WMI, low-level NVMe SMART counters, ACL-protected `C:\Windows\Minidump`, or restricted Event Logs.
- **In-app preview unavailable:** Install the Microsoft Edge WebView2 Runtime, or use the **Open PDF** / **Open HTML** buttons (PDF generation itself never requires WebView2 or a browser).
- **Windows SmartScreen warning:** Binaries are not yet Authenticode code-signed; verify downloads against `SHA256SUMS.txt` before running.

---

## 14. Security Considerations

- Strictly read-only local execution with **zero outbound network calls by default** during report generation (LAN gateway/DNS probe is opt-in via `--net-probe` / Settings).
- Opt-in single-shot, zero-telemetry startup version check against GitHub Releases (off by default, enabled in Settings; `5s` timeout, disabled in `--silent`, never auto-executes unsigned binaries).
- Hardened archive index sanitization (`Reports_Index.json`), OneDrive-compatible symlink/junction isolation (`LinkTarget`), `SafeProcessRunner` async timeout/kill for protected helpers, deterministic SHA-256 HTML CSP, hardened WebView2 preview blocking external subresources/frames/downloads, and comprehensive `--mask` PII redaction.

Full details: [SECURITY.md](SECURITY.md) · [docs/CODE_REVIEW_FINDINGS.md](docs/CODE_REVIEW_FINDINGS.md).

### Code signing policy

**Status:** SysLedger has applied for free open-source code signing from the [SignPath Foundation](https://signpath.org). Until the application is accepted, release packages are **unsigned** and Windows SmartScreen may warn; verify every download against `SHA256SUMS.txt`.

How releases are built and signed:

- Release packages are built only by the public GitHub Actions workflow ([`build.yml`](.github/workflows/build.yml)) on GitHub-hosted runners, from a version tag in this repository. The workflow creates a **draft** release; the maintainer reviews and publishes it manually.
- Once signing is enabled, only SysLedger's own files are signed (`SysLedger.exe`, `SysLedger.dll`, `ITDeviceReporting.*.dll` and the Setup installer; see [`.signpath/`](.signpath/artifact-configurations)). Third-party libraries are shipped as published by their authors. Every signing request is approved manually.
- Team roles (single maintainer): **Author, Reviewer and Approver:** [Mustafa Gültekin (@LordofWisdom)](https://github.com/LordofWisdom). External contributions are reviewed before merge. AI tools used in development are listed in [AI_DISCLOSURE.md](AI_DISCLOSURE.md); they cannot approve signing.

**Privacy:** This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it. The two optional network features (update check and LAN gateway / DNS probe) are off by default; details in [PRIVACY.md](PRIVACY.md).

---

## 15. Testing

- **Release Build (`-warnaserror`):** Passing (**0 Warnings, 0 Errors**)
- **Automated xUnit Test Suite:** Passing (**472 / 472** tests, including masked-output coverage (no host / domain / tenant / account names in content, file names or the archive index), single version source, dependency license guard, software categorization, multi-source serial verification, network adapter classification, 1-page technician sign-off PDF, secret redaction, masked Diagnostic ZIP exports across Entra ID, Domain, and Workgroup scenarios, report-diff trend analysis, handover fields in every format, localization key coverage, and reproducible synthetic samples)
- **NuGet Vulnerability Scan:** **0 vulnerable packages** across all 7 projects
- **Live Windows 11 (x64) `--silent --mask` run:** Passing on `v0.9.6` (`Advanced`; 27 real values of the computer searched in PDF, HTML, JSON, CSV and DOCX, no personal or device value left)

Detailed verification matrix (including explicitly **untested** environments): [docs/TEST_REPORT.md](docs/TEST_REPORT.md) · Enterprise multi-device field test checklist: [docs/TESTING_ENTERPRISE_SCENARIOS.md](docs/TESTING_ENTERPRISE_SCENARIOS.md).

---

## 16. Roadmap

- Field validation on the physical devices available to the maintainer plus Windows 10 22H2 / Windows 11 virtual machines (Entra ID, Domain and Workgroup where accessible), using the Diagnostic Export Center. Results are published per environment as tested or not tested.
- Build release packages in CI (draft GitHub Release from a version tag) as the basis for code signing: implemented, first used for the next release.
- Integrate Authenticode code signing into release builds before `v1.0.0`: SignPath Foundation application in progress (see *Code signing policy*).

---

## 17. Known Limitations

- Standard user execution cannot read ACL-restricted TPM WMI, some NVMe SMART counters, or restricted `Minidump` folders (reported honestly as `Unverified` / `Administrator privileges required`).
- Crash dump inspection reads local metadata only; stack trace symbol analysis requires local WinDbg.
- Release binaries are currently unsigned (SmartScreen prompt possible).
- Physical Windows 10 22H2 / LTSC, physical 125%/150% DPI, GPO-locked AD domain, and ARM64 have not been live-tested on `v0.9.6`.

See [docs/KNOWN_LIMITATIONS.md](docs/KNOWN_LIMITATIONS.md).

---

## 18. Version History

- **`v0.9.6`:** Masking gaps closed (account names without domain, e-mail addresses, notes, drive labels, share paths, short serial numbers, job titles); handover forms with logo or your own Word form and a register for Excel / Power BI; offline Snipe-IT inventory export; simpler home, result and Report Center screens; NVMe disk serial numbers; 472 xUnit tests.
- **`v0.9.5` (2026-12-20):** Masked reports hide the computer name (keyed `HOST-xxxxxx` alias in content, file names and the archive index), domain, Entra tenant and account prefixes; update check off by default for new installations; single version source; PDFsharp kept on the MIT 6.2.x line; test and CI dependency updates; 203 xUnit tests.
- **`v0.9.4` (2026-12-16, updated 2026-12-19):** Developer Mode & Diagnostic Export Center, multi-source serial verification, categorized software and multi-adapter network inventory, Report Center checkbox comparison with trend analysis and Markdown export, technician & handover details in every output format, SysBrief → SysLedger installer migration, 188 xUnit tests.
- **`v0.9.3` (2026-12-15):** Rebrand to `SysLedger`, P0–P3 security & data-accuracy hardening (22 findings resolved), opt-in network probe, SHA-256 HTML CSP, 109 xUnit tests, bilingual docs & AI transparency disclosure.
- **`v0.9.2` (2026-12-15):** Browser-independent `PDFsharp 6.2.4` PDF engine, 30-day diagnostics, bulk archive delete, Inno Setup 6 installer, responsive UI redesign *(as SysBrief)*.
- **`v0.9.1` (2026-12-15):** Windows 10 field fixes, redesigned Installed Software report, home quick toggles *(as SysBrief)*.
- **`v0.9.0` (2026-12-15):** Initial public preview release *(as SysBrief)*.

Full history: [CHANGELOG.md](CHANGELOG.md).

---

## 19. AI Development Disclosure

**SysLedger** is designed, owned, and governed by **Mustafa Gültekin**, with transparent assistance from multiple AI tools and models during planning, development, static review, and hardening:

- **ChatGPT Free** *(user-reported):* Prompt drafting, technical planning, and documentation framing (not full source authorship).
- **Claude Code** *(development tool)* with **DeepSeek-V4.1-Flash** *(model support, user-reported):* Script and source-code editing workflow.
- **Claude:** Independent static code audit (`SysBrief_Kod_Inceleme_Raporu.md`).
- **Antigravity** *(IDE/agent environment, Gemini 4 Neon in `v0.9.3`):* Full-layer audit, verified patch implementation, test expansion, branding/SEO research, and documentation.
- **Claude Code** *(Claude Opus 5.5, `v0.9.4` completion pass):* Review and debugging of the unfinished `v0.9.4` work, handover propagation, localization coverage, installer SysBrief migration, regression tests, and documentation updates.
- **Claude Code** *(Claude Opus 5.5, `v0.9.5`):* Phase-2 engineering plan and Sprint-01: masking coverage, update-check default, single version source, dependency license pin and triage, tests and documentation.
- **Claude Code** *(Claude Opus 5.5 and 5.6, `v0.9.6`):* Sprint-02 to Sprint-07 and the review before the release: report quality, CI-built packages, handover forms and register, masking and archive hardening, simpler interface, tests and documentation.
- **Google Gemini 4 Hydrogen** *(`v0.9.6`):* Independent review of the masking code.

All AI-assisted outputs are verified against actual code, automated tests, and human maintainer approval. Full details: [AI_DISCLOSURE.md](AI_DISCLOSURE.md).

---

## 20. Contributing, License & Acknowledgements

- **Contributing:** See [CONTRIBUTING.md](CONTRIBUTING.md) and [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md).
- **License:** Distributed under the **MIT License**. See [LICENSE](LICENSE).
- **Acknowledgements:** Built on `.NET 10`, `PDFsharp 6.2.4` (empira Software GmbH), `Microsoft.Web.WebView2`, `Inno Setup 6`, and `xUnit`. See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
