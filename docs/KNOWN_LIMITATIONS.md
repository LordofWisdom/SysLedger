# Known Limitations

1. **Standard User Access Restrictions**
   - Running without Administrator privileges limits access to certain Windows providers (TPM WMI readiness details, low-level SMART reliability counters on some NVMe drives, Windows Defender status queries, and restricted Security Event Logs).
   - Affected fields are explicitly marked as `Unverified` / `Administrator privileges required` instead of being guessed, and **Data Coverage (%)** reflects actual sensor availability independently of the device health score.
2. **Local Browser Dependency for PDF Export**
   - `PdfReportGenerator` relies on locally installed Microsoft Edge (built into Windows 10/11) or Google Chrome in headless mode from verified protected paths (`Program Files` / `Program Files (x86)`).
   - If neither browser binary is present, HTML, JSON, DOCX, and CSV outputs still succeed and an explicit info banner is shown in the UI.
3. **WebView2 Runtime for In-App Preview**
   - The Report Center's embedded PDF/HTML viewer requires Microsoft Edge WebView2 Runtime (preinstalled on Windows 11 and updated Windows 10).
   - If WebView2 is absent or disabled by policy, the Report Center displays a clear fallback notice and retains full external open, compare, export, rename, and delete functionality.
4. **Unsigned Executable**
   - Release binaries are currently unsigned (no Authenticode certificate). Windows SmartScreen may prompt on first run on downloaded copies.
5. **Tested OS Matrix**
   - Live hardware, PDF, and UI verification has been performed on Windows 11 (x64, Standard User & Elevated Administrator), and `v0.9.0` was validated on Windows 10 22H2 (x64), whose findings directly drove `v0.9.1`.
   - Direct Windows 10 hardware re-verification of `v0.9.1` binaries, ARM64, Active Directory Domain-joined endpoints, and Edge/WebView2-absent systems have not yet been live-tested.
