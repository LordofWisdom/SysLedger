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
- **Report Comparison with Analysis (Report Center):**
  - Tick two reports and press **Compare Selected**; the older one becomes the baseline automatically.
  - The comparison window shows an overall trend (Improved / Regressed / Mixed / Stable), key findings, category filters with search, serial-number and network adapter changes, and **Copy Analysis** as Markdown for tickets.
- **Generate Report Panel & Technician Handover:**
  - Redesigned report panel with per-format output hints, privilege and archive indicators, and a collapsible **Technician & Handover** drawer (technician, asset tag, assigned user, physical condition, notes).
  - Handover details now appear in every output (PDF, HTML, DOCX, CSV, JSON) and pre-fill the One-Page sign-off block.
- **Fixes from the v0.9.4 completion pass:**
  - 9 localization keys that showed up as raw names in CSV/DOCX/HTML; checkbox and toggle selection that ignored keyboard/accessibility input; the Physical Condition list showing raw text; the CA1859 build warning.
  - **SysBrief name collision:** the installer now removes an old SysBrief (v0.9.0 – v0.9.2) installation and its shortcut/Start menu entries, so Apps & Features shows only SysLedger. Settings and archived reports are kept.
  - **Windows 10 network inventory (field finding):** NDIS LightWeight Filter / WFP / QoS pseudo-interfaces are no longer reported as extra physical or VPN adapters; the Windows license query is several times faster.
  - **Findings that state exactly what was measured:** service terminations count only Event 7031/7034 and name the services (7023 inflated the count); the crash finding uses the correct 30-day wording and separates BugCheck from unexpected shutdowns; Secure Boot distinguishes Legacy BIOS from UEFI; the BitLocker recommendation notes when no usable TPM is present.
- **Interactive Installed-Software View (HTML):** Summary cards, category and publisher chips, and the category/publisher/architecture values in the table are clickable filters that combine with search and scope buttons, with removable filter tags and a live result count. Older reports with `x64`/`x86` spellings are normalized. PDF/DOCX list the top publishers.
- **International Product Identity & AI Discoverability:**
  - Added root `llms.txt` and `docs/TESTING_ENTERPRISE_SCENARIOS.md` for Windows 10/11, Entra ID, Active Directory Domain, Hybrid Join, and Workgroup field validation.

---

## Distribution Packages

- `SysLedger-v0.9.4-Setup-win-x64.exe` — Windows x64 installer (Inno Setup 6, Turkish/English wizard, least-privilege default).
- `SysLedger-v0.9.4-Portable-win-x64.exe` — Self-contained single-file portable executable (no external .NET runtime required).
- `SysLedger-v0.9.4-Slim-win-x64.zip` — Framework-dependent archive (requires .NET 10 Desktop Runtime x64).
- `SHA256SUMS.txt` — Unified SHA-256 verification manifest.

> **Verification Transparency:** Release build (`-warnaserror`, 0 warnings), automated xUnit suite (**188 / 188 passing**), NuGet vulnerability scan (0 vulnerabilities), and live Windows 11 (x64) zero-network CLI smoke tests passed. Physical Windows 10 22H2 / LTSC, physical 125%/150% DPI scaling, Active Directory GPO domains, Entra ID live endpoints, ARM64, and Authenticode code signing remain to be field-tested, as does the SysBrief → SysLedger upgrade on a machine with a real SysBrief installation — see [docs/TEST_REPORT.md](https://github.com/LordofWisdom/SysLedger/blob/main/docs/TEST_REPORT.md) and [docs/TESTING_ENTERPRISE_SCENARIOS.md](https://github.com/LordofWisdom/SysLedger/blob/main/docs/TESTING_ENTERPRISE_SCENARIOS.md).
