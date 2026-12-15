# Security Policy

## Design Security Model

**SysBrief** (*IT-Cihaz-Raporlama / Windows IT Device Reporting*) is engineered as a local, read-only Windows diagnostics and reporting tool.

### Implemented Controls

1. **Read-Only Local Data Collection & Offline Default**
   - Uses read-only WMI/CIM, Win32 (`CfgMgr32`, `User32`, `Shell32`, `Propsys`), Registry, Event Log (`EventLogReader`), and strictly offline Windows Update Agent (`Online = false`) APIs.
   - Makes zero system modifications. Normal report collection and PDF generation perform **zero** outbound network requests.
   - Crash dump inspection (`C:\Windows\Minidump`, `C:\Windows\MEMORY.DMP`) reads file metadata locally only and **never** transmits dump files externally.
2. **Privacy-Preserving Single-Shot Startup Version Check**
   - When enabled in Settings (disabled automatically in `--silent` CLI mode), `UpdateCheckService` performs at most **one** HTTPS `GET` request per launch to the hardcoded endpoint `https://api.github.com/repos/LordofWisdom/SysBrief/releases/latest`.
   - Enforces full TLS certificate validation, disables auto-redirects, caps response size to 256 KB, enforces a 5-second timeout, and sends only a minimal static `User-Agent` with zero device, OS, hardware, or user telemetry.
   - **No automatic execution of unsigned binaries:** Without an independent Authenticode code-signing certificate chain, the update dialog intentionally directs the user to the official pinned GitHub Release page (`ExternalLinkGuard`) to review release notes and verify `SHA256SUMS.txt` manually.
3. **Browser-Independent Native PDF Generation**
   - `PdfReportGenerator` renders A4 PDFs directly in-process via MIT-licensed `PDFsharp 6.2.4` and local TrueType system fonts — zero external browser execution, zero temporary browser profiles, and zero `--no-sandbox` exposure.
4. **Least-Privilege Startup & Installer**
   - Application manifest requests `asInvoker` (no UAC elevation at startup).
   - `IT-Cihaz-Raporlama-Setup-v0.9.2.exe` uses `PrivilegesRequired=lowest` with `PrivilegesRequiredOverridesAllowed=dialog`, preserving `%LocalAppData%\ITDeviceReporting` and user report archives across upgrades and uninstallation.
   - Optional UAC relaunch uses strictly whitelisted arguments via `CommandLineGuard`.
5. **Path Traversal, Symlink/Junction, Protected Binary & Archive Concurrency Protection**
   - `PathSecurity` validates output directories, blocks path traversal (`..`), rejects reserved Windows device names (`CON`, `PRN`, `AUX`, `NUL`, `COM1–9`, `LPT1–9`), verifies write access, and performs atomic temporary-file moves.
   - `PathSecurity.HasReparsePointInChain` and `IsPathSafelyInsideRoot` block NTFS symlinks and junctions during single and batch archive rename/delete/export operations.
   - `PathSecurity.IsTrustedProtectedExecutable` ensures helper binaries (`nvidia-smi.exe`, `dsregcmd.exe`) are executed exclusively from protected `System32` / `Program Files` paths without reparse points.
   - `ReportArchiveService` synchronizes `Reports_Index.json` modifications across processes using a named `Mutex`.
6. **Output Encoding, Strict CSP & WebView2 Preview Isolation**
   - `SafeTextEncoder.HtmlEncode` escapes all dynamic values before HTML rendering; generated HTML includes strict `Content-Security-Policy` (`default-src 'none'; img-src data:; ...`, zero scripts in One-Page Summary).
   - `SafeTextEncoder.CsvEscape` neutralizes spreadsheet formula injection (`=`, `+`, `-`, `@`, `\t`, `\r`).
   - Optional `--mask` mode (`SensitiveDataMasker`) redacts serial numbers, UUID, MAC, IP addresses, and usernames for shareable reports.
   - Embedded WebView2 preview restricts `NavigationStarting` strictly to `about:blank` and the exact validated local report `file:///` URI, blocks `NewWindowRequested`, disables DevTools, and isolates user-data profiles by elevation context (`WebView2-User` vs `WebView2-Admin`).
7. **External Link Allowlist & Privacy-Safe Logging**
   - `ExternalLinkGuard` permits launching only the author's HTTPS GitHub/LinkedIn URLs and official `https://github.com/LordofWisdom/SysBrief/releases[/tag/<semver>]` URLs.
   - `SafeDiagnosticLogger` writes rotating logs (`%LocalAppData%\ITDeviceReporting\Logs`, 512 KB cap, max 5 files) containing event categories and exception types only — no serial numbers, MAC addresses, Event Log payloads, or report contents.

### Known Remaining Risks

- Distributed binaries (`IT-Cihaz-Raporlama-Setup-v0.9.2.exe` and `SysBrief-v0.9.2-Portable-win-x64.exe`) are not currently Authenticode code-signed; verify binary integrity against `SHA256SUMS.txt` published with each GitHub Release.
- Crash dump files are reported by metadata only; deep kernel stack trace analysis requires local WinDbg symbols.

### Reporting a Vulnerability

Please report security issues privately via the repository's GitHub Security Advisories or by contacting the maintainer directly via [GitHub (@LordofWisdom)](https://github.com/LordofWisdom).
