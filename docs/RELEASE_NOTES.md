# SysLedger v0.9.3 — Release Notes

**Release Type:** Security Hardening, Data Accuracy, Rebranding & Transparency Preview (`Active Development`)  
**Formerly Previewed As:** `SysBrief` (`v0.9.0` – `v0.9.2`)  
**Target Platform:** Windows 10 / Windows 11 (`x64`)  
**License:** MIT License  

---

## Highlights

- **Rebranded to `SysLedger`:** Adopted a distinct, minimalist brand identity (`SysLedger.exe`, `SysLedger-v0.9.3-Setup-win-x64.exe`, `SysLedger-v0.9.3-Portable-win-x64.exe`) to avoid name/domain overlap with unrelated IT publications, while preserving existing user preferences (`%LocalAppData%\ITDeviceReporting`) and report archives (`Documents\IT Device Reporting\Reports`).
- **Critical Security & Sandbox Hardening:**
  - Hardened `Reports_Index.json` loading, Report Center file opening, Explorer reveal, and Export with strict archive-root containment and extension allowlisting.
  - Hardened WebView2 local preview with exact URI/`#fragment` matching, `WebResourceRequested` external/subresource blocking, and disabled frames/downloads/permissions/host objects.
  - Upgraded HTML report Content-Security-Policy from `script-src 'unsafe-inline'` to a deterministic **`script-src 'sha256-...'`** hash with zero inline `onclick` handlers.
- **Zero-Leak Privacy Masking (`--mask`):** Moved masking before health evaluation and closed PII leaks across `StandardFields`, CSV, DOCX, JSON, IPv6, RAM serials, `DeviceId`/`ContainerId`, `Warnings`, and local JSON paths — verified by a new automated 5-format PII leak test.
- **Strictly Offline Default + Opt-In Network Probe:** Gateway Ping and DNS TCP 53 probing in Advanced mode is now **disabled by default** (`--net-probe` / Settings toggle to opt in), ensuring truly zero outbound network traffic during standard offline audits.
- **Reliability & Data Accuracy Fixes:**
  - Fixed Windows 11 OneDrive Known Folder Move (`ReparsePoint`) compatibility in archive delete/rename/export.
  - Replaced blocking `ReadToEnd()` calls in `nvidia-smi` / `dsregcmd` with async-draining `SafeProcessRunner` (real timeouts + process-tree termination).
  - Fixed Turkish PDF `Kritik` badge color (`I`/`İ` casing bug), HTML `.sortable` column sorting across all tables, 7 missing `Level=3` Disk/WHEA Event Log warnings, BitLocker Suspended/Decrypting status mapping, multi-disk SMART correlation, 64-bit `HKCU` user app architecture labeling, `D3DKMDT_VOT_INTERNAL` laptop panel mapping, offline WUA COM cleanup + timeout, empty-telemetry `Insufficient Data` score rendering, and `--silent` headless crash handling.
- **Open Development Transparency:** Added [AI_DISCLOSURE.md](../AI_DISCLOSURE.md), bilingual documentation ([README.md](../README.md) & [README_TR.md](../README_TR.md)), and full audit traceability under `docs/`.

---

## Distribution Packages

- `SysLedger-v0.9.3-Setup-win-x64.exe` — Windows x64 installer (Inno Setup 6, Turkish/English wizard, least-privilege default).
- `SysLedger-v0.9.3-Portable-win-x64.exe` — Self-contained single-file portable executable (no external .NET runtime required).
- `SysLedger-v0.9.3-Slim-win-x64.zip` — Framework-dependent archive (requires .NET 10 Desktop Runtime x64).
- `SHA256SUMS.txt` — Unified SHA-256 verification manifest.

> **Verification Transparency:** Release build (`-warnaserror`), automated xUnit tests, NuGet vulnerability audit, and live Windows 11 (x64) verification were executed directly. Physical Windows 10 22H2 / LTSC, physical OS 125%/150% DPI scaling, Active Directory GPO domains, ARM64, and Authenticode code signing remain explicitly unverified — see [docs/TEST_REPORT.md](TEST_REPORT.md).
