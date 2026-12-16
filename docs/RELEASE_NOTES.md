# SysLedger v0.9.4 — Release Notes

**Release Type:** Product Quality, Reliable Inventory Engine, Developer Mode Diagnostics & AI Discoverability (`Active Development`)  
**Target Platform:** Windows 10 / Windows 11 (`x64`)  
**License:** MIT License  

---

## Highlights

- **Developer Mode & Diagnostic Export Center:**
  - New opt-in **Developer Options** section in Settings (disabled by default so standard IT workflows stay clean).
  - Structured central diagnostic logger (`app.log` + rotating `app.events.jsonl`), session/operation correlation IDs, performance metrics, WMI/CIM query timings & HResult error tracking, and secret/credential redaction.
  - One-click **Export Diagnostic Package (.zip)** generating standardized `SysLedger_Diagnostic_YYYYMMDD_HHMMSS.zip` bundles with SHA-256 manifest, JSON/CSV/TXT artifacts, and a 14-section `DEVELOPER_SUMMARY.md` designed for multi-device Windows 10/11 troubleshooting and AI-assisted analysis.
  - Sensitive identifiers are **masked by default**, with an explicit confirmation warning if unmasked export is chosen.
- **Reliable Inventory Engine Upgrades:**
  - **Multi-Source Device Serial Verification:** Cross-checks `Win32_BIOS`, `Win32_ComputerSystemProduct`, `Win32_SystemEnclosure`, and `Win32_BaseBoard`, rejects OEM placeholders, flags conflicts, and reports explicit states (`Verified`, `Detected`, `Missing`, `InvalidPlaceholder`, `Conflicting`, `Unavailable`) without fabricating values.
  - **Categorized 32-bit & 64-bit Installed Software:** Scans `HKLM` (64-bit & 32-bit/WOW6432Node) and `HKCU` Uninstall hives, separates 32-bit vs 64-bit and System vs User installs, deduplicates overlapping entries, and classifies apps across 11 enterprise categories with consistent counts across HTML, PDF, CSV, JSON, and Diagnostics.
  - **Rich Multi-Adapter Network Inventory:** Combines `.NET NetworkInterface`, WMI, and NIC registry metadata for Physical/Virtual/VPN classification, Ethernet/Wi-Fi media types, connection status, IPv4 & IPv6, subnet masks/CIDR, DHCP, DNS, gateways, link speeds, and configured VLAN IDs.
- **Critical UI & One-Page Report Bug Fixes:**
  - Fixed Report Center search box placeholder/caret overlap, focus border jitter, and accidental empty selection; added inline Clear (`✕`) button and `Escape` key clearing.
  - Fixed navigation after deleting reports in Report Center so returning to **Generate Report** always resets cleanly to the mode selection home screen, plus a direct **Generate Another Report** button in the empty state.
  - Added a dedicated, print-safe **Physical Condition** (`Good / Minor Wear / Damaged`), **Notes**, **Technician Name**, **Signature**, and **Date** sign-off block to both native `PdfReportGenerator.OnePage` and `HtmlReportGenerator.OnePage` while preserving strict single-page A4 output (`Page 1 / 1`).
- **International Product Identity & AI Discoverability:**
  - Added root `llms.txt` and `docs/TESTING_ENTERPRISE_SCENARIOS.md` for Windows 10/11, Entra ID, Active Directory Domain, Hybrid Join, and Workgroup field validation.

---

## Distribution Packages

- `SysLedger-v0.9.4-Setup-win-x64.exe` — Windows x64 installer (Inno Setup 6, Turkish/English wizard, least-privilege default).
- `SysLedger-v0.9.4-Portable-win-x64.exe` — Self-contained single-file portable executable (no external .NET runtime required).
- `SysLedger-v0.9.4-Slim-win-x64.zip` — Framework-dependent archive (requires .NET 10 Desktop Runtime x64).
- `SHA256SUMS.txt` — Unified SHA-256 verification manifest.

> **Verification Transparency:** Release build (`-warnaserror`, 0 warnings), automated xUnit suite (**138 / 138 passing**), NuGet vulnerability scan (0 vulnerabilities), and live Windows 11 (x64) zero-network CLI smoke tests passed. Physical Windows 10 22H2 / LTSC, physical 125%/150% DPI scaling, Active Directory GPO domains, Entra ID live endpoints, ARM64, and Authenticode code signing remain to be field-tested — see [docs/TEST_REPORT.md](TEST_REPORT.md) and [docs/TESTING_ENTERPRISE_SCENARIOS.md](TESTING_ENTERPRISE_SCENARIOS.md).
