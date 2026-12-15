# Release Notes — IT-Cihaz-Raporlama / SysBrief v0.9.2

**Release Date:** 2026-12-15  
**Author:** Mustafa Gültekin  
**Development Status:** Active Development (*Aktif Geliştirme Sürecinde*)

## Highlights

- **Browser-Independent Native A4 PDF Engine (`PDFsharp 6.2.4`, MIT):**
  - Completely removed Microsoft Edge / Google Chrome dependency from PDF generation.
  - Generates crisp A4 PDFs (both strict 1-page executive summaries and multi-page technical reports) natively in-process with embedded Unicode Turkish font support, repeating table headers, and `Page X / Y` footers — even on Edge-less, GPO-restricted, or offline systems.
- **30-Day System Diagnostics, BSOD/Minidump, Windows Update & Pending Reboot:**
  - Fast XPath `EventLogReader` analysis over the last 30 days covering Critical events, unexpected shutdowns (`Kernel-Power 41` / `EventLog 6008`), BSOD (`BugCheck 1001`), Disk/NTFS errors, WHEA hardware errors, Windows service crashes (`7031`/`7034`/`7023`), and display driver resets.
  - Local read-only inspection of `C:\Windows\Minidump` and `C:\Windows\MEMORY.DMP` metadata (never transmitted externally).
  - Offline Windows Update status (`Win32_QuickFixEngineering` + registry detect/install delta + offline WUA cache) and detailed Pending Reboot indicators (`CBS`, `Windows Update`, `UpdateExeVolatile`, `PendingFileRenameOperations`).
  - Clear 4-state health category (`Good` / `Needs Attention` / `Critical` / `Insufficient Data`) paired with the 0–100 score and impact factors.
- **Windows 10 Installed Applications Fix:**
  - Enabled installed software scanning by default on fresh installs, expanded registry scanning to all 4 Uninstall views (`HKLM` 64/32-bit + `HKCU` 64/32-bit), added `QuietDisplayName` / `VersionMajor.VersionMinor` fallbacks, and added the **Architecture** column across HTML, PDF, CSV, and DOCX outputs.
- **Report Center Bulk Selection & Deletion (`Raporlarım`):**
  - Added per-report checkboxes, Select All / Clear Selection, selected count badge, atomic multi-report deletion, and safe confirmation prompts (`DefaultResult = No`).
- **Redesigned Settings Window:**
  - Modern resizable card-based layout with aligned Appearance & Language controls, Fluent toggle switches, and clear section hierarchy in Light & Dark modes.
- **Secure Single-Shot Startup Version Check:**
  - Optional single HTTPS check against GitHub Releases on startup (zero telemetry, 5-second timeout, disabled in `--silent` CLI). Directs users to the official GitHub Release page rather than auto-executing unsigned downloads.
- **Windows Setup Installer (`IT-Cihaz-Raporlama-Setup-v0.9.2.exe`):**
  - Inno Setup 6 installer with Turkish/English wizard, selectable install directory, Start Menu & optional Desktop shortcuts, least-privilege default, and zero user data loss on upgrade/uninstall, accompanied by `SHA256SUMS.txt`.
- **Quality & Security:** **102 / 102** automated xUnit tests passing, `-warnaserror` clean build, and **0 NuGet vulnerabilities**.
