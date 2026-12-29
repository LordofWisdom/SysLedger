# Security Policy

## Design Security Model

**SysLedger** *(formerly previewed as SysBrief)* is engineered as a local, strictly **read-only**, offline-first Windows diagnostics and IT inventory reporting tool.

### Implemented Controls (`v0.9.6`)

1. **Read-Only Local Data Collection & Strictly Offline Default**
   - Uses read-only WMI/CIM, Win32 (`CfgMgr32`, `User32`, `Shell32`, `Propsys`), Registry, Event Log (`EventLogReader`), and strictly offline Windows Update Agent (`Online = false`, timeout-guarded, COM-released) APIs.
   - Makes zero system, registry, or service modifications.
   - **Zero outbound network calls by default during reporting:** Local LAN connectivity probing (Gateway ICMP ping + DNS TCP 53) in Advanced mode is **disabled by default** (`EnableNetworkProbe = false`) and runs **only** when explicitly enabled via Settings or `--net-probe` CLI (with strict `CancellationTokenSource` cancellation and transparent status reporting in HTML/PDF).
   - Crash dump inspection (`C:\Windows\Minidump`, `C:\Windows\MEMORY.DMP`) reads file metadata locally only and **never** transmits dump files externally.
2. **Privacy-Preserving Single-Shot Startup Version Check**
   - Off by default for new installations. When the user enables it in Settings (it is always disabled in `--silent` CLI mode), `UpdateCheckService` performs at most **one** HTTPS `GET` request per session to the hardcoded endpoint `https://api.github.com/repos/LordofWisdom/SysLedger/releases/latest`.
   - Enforces full TLS certificate validation, disables auto-redirects and cookies, caps response size to 256 KB, enforces a 5-second timeout, and sends only a static `User-Agent` with zero device, OS, hardware, or user telemetry.
   - **No automatic execution of unsigned binaries:** Without an independent Authenticode signing chain, the update dialog directs users to the pinned GitHub Release page (`ExternalLinkGuard`) to inspect release notes and verify `SHA256SUMS.txt` manually.
3. **Browser-Independent Native PDF Generation**
   - `PdfReportGenerator` renders A4 PDFs directly in-process via MIT-licensed `PDFsharp 6.2.4` and local TrueType system fonts — zero external browser execution, zero temporary browser profiles, and zero `--no-sandbox` exposure.
4. **Least-Privilege Startup, Safe Process Runner & Hardened UAC Relaunch**
   - Application manifest requests `asInvoker` (no UAC elevation on startup); `SysLedger-v0.9.6-Setup-win-x64.exe` defaults to per-user least-privilege (`PrivilegesRequired=lowest`).
   - When another account runs the program (administrator password typed by a standard user), `SessionUser` finds the person signed in to the Windows session. Output goes to that profile only when `PathSecurity` accepts it: links and junctions below the profile are refused, so a standard user cannot redirect the writes of an administrator. Registry values of that person are read, never written. Folders and mail drafts are opened through `explorer.exe` of the session.
   - Helper executables (`nvidia-smi.exe`, `dsregcmd.exe`) are executed exclusively through `SafeProcessRunner`, which enforces protected `System32` / `Program Files` path validation (`PathSecurity.IsTrustedProtectedExecutable`), asynchronous stdout/stderr draining prior to `WaitForExit`, and process-tree termination on timeout.
   - Optional UAC elevation arguments are whitelisted by `CommandLineGuard` (including `--no-software`, `--no-mask`, `--no-net-probe`) and escaped with Win32 `CommandLineToArgvW` backslash rules (`SafeProcessRunner.EscapeWindowsArgument`).
5. **Path Containment, Symlink/Junction Protection & Archive Integrity**
   - `PathSecurity` blocks path traversal (`..`), rejects Windows reserved device names (`CON`, `NUL`, `COM1–9`, `LPT1–9`), verifies writability, and performs atomic temporary-file moves.
   - `PathSecurity.IsSymlinkOrJunction` distinguishes genuine NTFS symlinks/junctions (`LinkTarget != null`) from benign Windows cloud-filter reparse points (such as OneDrive Known Folder Move / Files On-Demand).
   - `ReportArchiveService` synchronizes `Reports_Index.json` via a named cross-process `Mutex` (throwing on lock timeout rather than running unsynchronized), sanitizes all loaded index paths against archive root containment and allowed extensions (`.pdf`, `.html`, `.json`, `.csv`, `.docx`), performs rollback on partial rename failure, and validates every export/open operation to prevent tampered-index code execution under elevated sessions.
6. **Output Encoding, Strict SHA-256 CSP & Hardened WebView2 Preview Isolation**
   - `SafeTextEncoder` provides context-appropriate escaping: `HtmlEncode`, XML 1.0 `XmlEscape` (stripping control chars and `U+FFFE`/`U+FFFF`), `CssStringEscape` for `@page` print rules, and OWASP `CsvEscape` (`=`, `+`, `-`, `@`, `\t`, `\r` including after leading whitespace, while preserving pure negative numeric literals).
   - Generated multi-page HTML uses a deterministic **`script-src 'sha256-...'`** Content-Security-Policy (no `script-src 'unsafe-inline'` and zero inline `onclick` handlers); One-Page Summary HTML contains zero scripts.
   - Optional `--mask` mode (`SensitiveDataMasker`) runs prior to health evaluation (and defense-in-depth post-evaluation), redacting serial numbers (system, disks, RAM, peripherals, monitors), UUIDs, MACs, IPv4 & IPv6 addresses, PnP/USB instance IDs, usernames (with and without the domain) and account prefixes, e-mail addresses, network share paths, domain / workgroup and Microsoft Entra tenant names, free-text warnings/findings, and local user-profile paths in exported JSON.
   - The computer name is replaced in report content, output file names, the HTML `<title>` and `Reports_Index.json` by a keyed alias `HOST-xxxxxx` (HMAC-SHA256 over the name with a random 32-byte per-installation key stored at `%LocalAppData%\ITDeviceReporting\mask-alias.key`; `MaskAliasKeyStore`). The key is never written into a report, so the alias cannot be reversed by guessing likely host names. The Windows default workgroup name `WORKGROUP` is kept because it identifies nobody.
   - The embedded WebView2 has no network: it is started with a rule that makes every host name and address unknown, and WebRTC may not send anything directly. A page that somebody places in the report folder can therefore not contact a server, not even with a WebSocket or a beacon. `v0.9.6` and earlier block normal requests but not these; open only reports you created there.
   - The preview also restricts `NavigationStarting` strictly to `about:blank` or the exact validated local report `file:///` URI (and `#fragment` anchors), cancels `FrameNavigationStarting`, `NewWindowRequested`, and `DownloadStarting`, denies `PermissionRequested`, blocks external/outbound subresources via `WebResourceRequested`, disables DevTools/host objects/web messaging/autofill, isolates elevation profiles (`WebView2-User` vs `WebView2-Admin`), and cleans stale fallback session folders on startup.
7. **External Link Allowlist & Privacy-Safe Logging**
   - `ExternalLinkGuard.MailDraft` builds `mailto:` addresses without a recipient and escapes subject and text, so a report name cannot add recipients.
   - `ExternalLinkGuard` permits opening only the author's HTTPS GitHub/LinkedIn URLs and official `https://github.com/LordofWisdom/SysLedger/releases[/tag/<semver>]` URLs.
   - `SafeDiagnosticLogger` writes rotating local logs under `%LocalAppData%\ITDeviceReporting\logs` (`app.log` up to 512 KB, `app.events.jsonl` up to 1 MB, 2 rotated copies each), redacting user profile paths and neutralizing log-forging line breaks.
8. **Masked Diagnostic Export & Handover Data**
   - The opt-in Diagnostic Export Center (`DiagnosticPackageService`) redacts usernames, profile paths, serials, UUIDs, MACs, IPv4/IPv6, PnP IDs and credential-like tokens by default and asks for explicit confirmation before an unmasked export. Packages are written locally only; nothing is uploaded.
   - Technician names entered in the Technician & Handover panel are redacted by `--mask` / masked sharing like other personal names.
   - `MaskedReportCopy` makes a masked PDF from a saved report. It uses the same `SensitiveDataMasker` as a masked run, and the Share window never falls back to the original when it fails.
9. **Safe SysBrief → SysLedger Installer Migration**
   - The installer removes a legacy SysBrief (v0.9.0 – v0.9.2) installation by running only an existing Inno Setup `unins*.exe` referenced by that AppId's uninstall key. An elevated (per-machine) setup never executes an uninstall command read from the user-writable `HKCU` hive; per-user legacy installs are removed only by a per-user setup.
10. **Supply Chain & Continuous Verification**
   - Every push and pull request to `main` runs a clean `-warnaserror` Release build, the full xUnit suite and `dotnet list package --vulnerable --include-transitive` (`.github/workflows/build.yml`, least-privilege `contents: read`).
   - GitHub CodeQL code scanning (default setup, C# and GitHub Actions) analyses pull requests and `main`.
   - Dependabot proposes NuGet and GitHub Actions updates weekly. PDFsharp `>= 6.5.0` is ignored because those versions are AGPL / commercial with a runtime license check; `DependencyLicenseTests` fails the build if PDFsharp is raised to 6.5.0 or later.

11. **Handover Templates and Local Files as Untrusted Input**
   - `DocxTemplateEngine` refuses macro files, DTDs, oversized or extremely nested XML, linked outside content, ActiveX controls, embedded objects, DDE and LINK fields, fields that load another file (`INCLUDEPICTURE`, `INCLUDETEXT`, `DATABASE`), Word parts under an unusual file name and the *Strict Open XML* format, and removes the link to an attached `.dotx`. A logo is redrawn, so nothing but its pixels reaches the form.
   - The settings are copied before a new version uses them for the first time, so an update can be undone ([docs/ROLLBACK.md](docs/ROLLBACK.md)).
   - A damaged `Reports_Index.json` or `preferences.json` is kept as a copy and replaced by a rebuilt list or the defaults; a locked index is never overwritten.
   - Native Windows libraries are resolved only from `System32` (`DefaultDllImportSearchPaths`), and Windows Explorer is started by its full path.

### Known Remaining Risks

- An elevated run uses the same `%LocalAppData%` profile folder as a normal run of the same user. A program that already runs under that account can change the settings or the report list there. File paths from both are validated, but the folder itself is not a security boundary.
- Links in the report folder are looked for before writing. Somebody who can change that folder could still exchange a part of it at the same moment.
- The archive lock covers one Windows session. Two people signed in at the same time who write to the same report folder are not synchronized with each other.
- Distributed binaries (`SysLedger-v0.9.6-Setup-win-x64.exe`, `SysLedger-v0.9.6-Portable-win-x64.exe` and the Slim ZIP) are not yet Authenticode code-signed; verify package integrity against `SHA256SUMS.txt` published with each GitHub Release.
- Crash dump files are inspected for metadata only; deep faulting-driver symbol analysis requires local WinDbg.

### Supported Versions

Only the [latest release](https://github.com/LordofWisdom/SysLedger/releases/latest) receives security fixes. A fix is published as a new version; earlier versions are not changed. The program does not update itself.

### Installing on Managed Computers

- The setup installs for the signed-in user by default, without administrator rights. That user, and every program running under the account, can then replace the program files.
- On managed computers install it for all users from an elevated prompt: `SysLedger-v<version>-Setup-win-x64.exe /ALLUSERS /VERYSILENT /NORESTART`. The files are then in `Program Files`, which standard users cannot change. This matters most when reports are created with administrator rights.
- Compare the SHA-256 checksum before you distribute a package, and keep the report folder readable only for the people who need it: an unmasked report identifies a device and its user.

### Reporting a Vulnerability

Please report security issues privately via GitHub Security Advisories or by contacting the maintainer directly via [GitHub (@LordofWisdom)](https://github.com/LordofWisdom).

Please include the version, the steps and what an attacker gains, and leave out real device data. One person maintains the project, so no response time is guaranteed. Please wait for a fixed version before you publish details.
