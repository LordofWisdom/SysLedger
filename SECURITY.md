# Security Policy

## Design Security Model

**SysBrief** (*Windows IT Device Reporting*) is engineered as a local, offline, read-only Windows diagnostics and reporting tool.

### Implemented Controls

1. **Read-Only Local Data Collection**
   - Uses read-only WMI/CIM, Win32 (`CfgMgr32`, `User32`, `Shell32`, `Propsys`), Registry, and Event Log queries.
   - Makes zero system modifications and zero outbound network requests.
2. **Least-Privilege Startup**
   - Application manifest requests `asInvoker` (no UAC elevation at startup or language selection).
   - Optional UAC relaunch uses strictly whitelisted arguments via `CommandLineGuard`.
3. **Path Traversal, Symlink/Junction, Protected Binary & Archive Concurrency Protection**
   - `PathSecurity` validates output directories, blocks path traversal (`..`), rejects reserved Windows device names (`CON`, `PRN`, `AUX`, `NUL`, `COM1–9`, `LPT1–9`), verifies write access, and performs atomic temporary-file moves.
   - `PathSecurity.HasReparsePointInChain` and `IsPathSafelyInsideRoot` block NTFS symlinks and junctions during archive rename/delete/export operations.
   - `PathSecurity.IsTrustedProtectedExecutable` ensures local helper binaries (`msedge.exe`, `chrome.exe`, `nvidia-smi.exe`, `dsregcmd.exe`) are executed exclusively from protected `System32` / `Program Files` paths without reparse points.
   - `ReportArchiveService` synchronizes `Reports_Index.json` modifications across processes using a named `Mutex`.
4. **Output Encoding, Strict CSP & Sandboxed PDF Rendering**
   - `SafeTextEncoder.HtmlEncode` escapes all dynamic values before HTML/PDF rendering; generated HTML includes strict `Content-Security-Policy` (`default-src 'none'; img-src data:; ...`, zero scripts in One-Page Summary).
   - `PdfReportGenerator` keeps Chromium's sandbox enabled at all times (never uses `--no-sandbox`) and adds `--do-not-de-elevate --edge-skip-compat-layer-relaunch` for elevated Windows sessions.
   - `SafeTextEncoder.CsvEscape` neutralizes spreadsheet formula injection (`=`, `+`, `-`, `@`, `\t`, `\r`).
   - Optional `--mask` mode (`SensitiveDataMasker`) redacts serial numbers, UUID, MAC, IPv4, and usernames for shareable reports.
5. **WebView2 Preview Isolation & Temp Hygiene**
   - Embedded preview restricts `NavigationStarting` strictly to `about:blank` and the exact validated local report `file:///` URI, blocks `NewWindowRequested`, disables DevTools, and isolates user-data profiles by elevation context (`%LocalAppData%\ITDeviceReporting\WebView2-User` vs `WebView2-Admin`) to prevent cross-privilege `0x8007139F` locks.
   - `SafeTempFile.CleanupStaleTempFiles()` removes stale `%TEMP%` HTML/profile remnants on startup.
6. **External Link Allowlist**
   - `ExternalLinkGuard` permits launching only the author's HTTPS GitHub and LinkedIn URLs from About/Footer controls.
7. **Privacy-Safe Diagnostic Logging**
   - `SafeDiagnosticLogger` writes rotating logs (`%LocalAppData%\ITDeviceReporting\Logs`, 512 KB cap, max 5 files) containing event categories and exception types only — no hardware serial numbers, MAC addresses, or user report payloads.

### Known Remaining Risks

- Distributed binaries are not currently Authenticode code-signed; verify binary integrity via the `.sha256` checksum files published with each GitHub Release.
- Local PDF generation invokes the locally installed `msedge.exe` or `chrome.exe` binary in `--headless=new` mode with no external network URLs.

### Reporting a Vulnerability

Please report security issues privately via the repository's GitHub Security Advisories or by contacting the maintainer directly via [GitHub (@LordofWisdom)](https://github.com/LordofWisdom).
