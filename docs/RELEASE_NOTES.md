# Release Notes — SysBrief v0.9.2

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
- **Responsive UI/UX Redesign (Generate Report, Report Center & Settings):**
  - Rebuilt **Generate Report** cards with high-contrast WCAG AA+ typography, colored top accents, vector-checkmark feature lists, and responsive 3/2/1-column layout.
  - Redesigned **Report Center** cards with left selection accent strips, mode pills, individual format chips (`PDF`, `HTML`, `JSON`, `CSV`, `DOCX`), bulk multi-select deletion with safe confirmation (`DefaultResult = No`), wrapping action buttons, and adaptive side-by-side / stacked split for half-screen windows.
  - Made the **MainWindow** top header fully responsive (`MinWidth = 640px`) with zero overlap across full-screen, half-screen, compact windows, and 100%/125%/150% Windows DPI scaling.
  - Rebuilt **Settings** with aligned Appearance & Language controls, Fluent toggle switches, and a redesigned **Central Reports Archive Folder** card featuring a DPI-safe path input, live accessibility status pill, **Open Folder** button, and inline feedback.
- **Secure Single-Shot Startup Version Check:**
  - Optional single HTTPS check against GitHub Releases on startup (zero telemetry, 5-second timeout, disabled in `--silent` CLI). Directs users to the official GitHub Release page rather than auto-executing unsigned downloads.
- **Windows Setup Installer (`SysBrief-v0.9.2-Setup-win-x64.exe`):**
  - Unified `SysBrief` branding across installer, Start Menu & Desktop shortcuts, Add/Remove Programs, and release packages (`SysBrief-v0.9.2-Setup-win-x64.exe`, `SysBrief-v0.9.2-Portable-win-x64.exe`, `SysBrief-v0.9.2-Slim-win-x64.zip`, `SHA256SUMS.txt`).
- **Quality & Security:** **102 / 102** automated xUnit tests passing, `-warnaserror` clean build, and **0 NuGet vulnerabilities**.
