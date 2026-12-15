# Known Limitations

1. **Standard User Access Restrictions**
   - Running without Administrator privileges limits access to certain Windows providers (TPM WMI readiness details, low-level SMART reliability counters on some NVMe controllers, Windows Defender status queries, `C:\Windows\Minidump` if ACL-restricted, and restricted Security Event Logs).
   - Affected fields are explicitly marked as `Unverified` / `Undetected` / `Administrator privileges required` instead of being guessed, and **Data Coverage (%)** reflects actual sensor availability independently of the device health score.
2. **Crash Dump Deep Symbol Analysis**
   - SysBrief inspects `C:\Windows\Minidump` and `C:\Windows\MEMORY.DMP` locally for file presence, timestamps, 30-day classification, and size without requiring external debuggers.
   - Determining the exact faulting kernel driver inside a `.dmp` file still requires opening it locally in WinDbg (`!analyze -v`); dump files are never uploaded externally.
3. **WebView2 Runtime for In-App Preview Only**
   - PDF generation itself is now **100% browser-independent** (uses built-in MIT-licensed `PDFsharp 6.2.4` and needs neither Edge, Chrome, nor WebView2).
   - Only the Report Center's *in-app embedded preview pane* uses Microsoft Edge WebView2 Runtime. On systems where WebView2 is absent or policy-disabled, PDF/HTML/JSON/CSV/DOCX generation and Report Center file management (external open, compare, export, rename, single/bulk delete) continue working normally.
4. **Unsigned Executables & Installer**
   - Release binaries (`IT-Cihaz-Raporlama-Setup-v0.9.2.exe` and `SysBrief-v0.9.2-Portable-win-x64.exe`) are not yet Authenticode code-signed. Windows SmartScreen may prompt on first run, and the startup update dialog intentionally directs users to the official GitHub Release page rather than auto-executing unsigned downloads.
5. **Tested OS Matrix**
   - Live build, 102 automated tests, native PDF verification, silent CLI, and Setup.exe install/uninstall verification were performed on Windows 11 (x64).
   - Physical Windows 10 22H2 re-verification of `v0.9.2`, Windows 10 LTSC, GPO-locked Active Directory domain endpoints, and ARM64 devices have **not** been physically executed in this build environment and remain explicitly unverified until tested on target hardware.
