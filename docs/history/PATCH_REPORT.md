# Patch Report — SysLedger v0.9.3

**Base Revision:** `v0.9.2` (Git commit `8d552b4`, formerly `SysBrief`)  
**Target Release:** `v0.9.3` (Development branch: `feat/v0.9.3-sysledger`)  
**Date:** 2026-12-15  

---

## 1. Executive Summary

`v0.9.3` is a comprehensive **security hardening, data accuracy, reliability, rebranding (`SysLedger`), and open-source transparency** release built directly on top of `v0.9.2` without removing existing user workflows or breaking backward-compatible local data storage (`%LocalAppData%\ITDeviceReporting` and `Documents\IT Device Reporting\Reports`).

All 22 consolidated technical findings (`F-01` through `F-22`) from both Claude's static code review (`SysBrief_Kod_Inceleme_Raporu.md`) and Antigravity's full-layer audit were addressed cleanly in modular patches and verified against `-warnaserror` Release builds and an expanded automated xUnit suite.

---

## 2. Patch Groups Applied

### Group A — Critical Security & Archive Hardening (`F-01`, `F-02`, `F-04`, `F-13`)
- **`src/Security/PathSecurity.cs`:** Added `IsSymlinkOrJunction` (`FileSystemInfo.LinkTarget != null`) so genuine NTFS symlinks/junctions remain strictly blocked while benign Windows OneDrive Known Folder Move / Files On-Demand cloud-filter reparse points work seamlessly. Added `IsAllowedReportFilePath` (root containment + allowed extension) and multi-directory `BuildUniqueBaseName`.
- **`src/Core/Services/ReportArchiveService.cs`:** Sanitized every loaded entry in `LoadIndex` against archive root containment and expected file extensions; added archive-root/extension verification and same-directory copy guard in `ExportReport`; added transactional rollback in `RenameReport`; fixed `WithArchiveLock` to throw `TimeoutException` if mutex acquisition times out instead of running unsynchronized.
- **`src/Application/Views/ReportCenterView.xaml.cs`:** Enforced `IsAllowedReportFilePath` on `TryOpenFileWithWarn`, `LoadSelectedPreviewAsync`, and `OnCenterOpenFolder` (switching `explorer.exe` to `ArgumentList`); hardened WebView2 preview with exact URI/`#fragment` matching, `WebResourceRequested` external/subresource blocking, `FrameNavigationStarting`/`DownloadStarting`/`PermissionRequested` cancellation, and locked-down `CoreWebView2Settings`. Restricted bulk delete to currently visible checked rows, captured `idToRename` prior to `await`, and added preview load sequencing.

### Group B — Comprehensive Privacy Masking & Safe Process Execution (`F-03`, `F-05`, `F-12`)
- **`src/Security/SafeProcessRunner.cs` (New):** Centralized protected-path process execution draining both stdout and stderr asynchronously before `WaitForExit` and killing hung process trees on timeout; added Win32 `CommandLineToArgvW` backslash-safe `EscapeWindowsArgument`.
- **`src/Core/Services/SensitiveDataMasker.cs` & `ReportOrchestrator.cs` & `JsonReportGenerator.cs`:** Moved masking prior to `HealthEvaluator.Evaluate` with post-evaluation defense-in-depth; extended coverage to `StandardFields` (`ActiveUser`, `SerialNumber`), `NetworkSummary`, `RamModules` serials, IPv6, `DeviceId`/`PnpDeviceId`/`ContainerId`, `Warnings`, `Handover`, and event summaries while preserving multi-word localized placeholders; stripped local user-profile file paths inside masked JSON exports without mutating live UI/archive paths or breaking `schemaVersion: 1` / `ReportDiffService`.
- **`src/Security/CommandLineGuard.cs` & `src/DataCollection/WmiClient.cs`:** Added `--no-software`, `--no-mask`, `--net-probe`, `--no-net-probe` CLI flags, trailing-backslash safe UAC relaunch quoting, and `Process` disposal.

### Group C — Data Collection Accuracy & Offline Policy (`F-09`, `F-10`, `F-11`, `F-14`, `F-16`, `F-17`, `F-18`)
- **`WindowsHealthTelemetryCollector.cs`:** Made local LAN probing (Gateway Ping + DNS TCP 53) strictly **opt-in** (`EnableNetworkProbe = false` default) with `CancellationTokenSource(1500)`; split System Event Log into dedicated `Level=1` Critical pass + `Level=2`/`Level=3` pass capturing Storage (`51/129/153/157`) and WHEA (`17/19/47`) warnings; correlated SMART via `Win32_DiskDrive.PNPDeviceID` and flagged stressed counters honestly; added COM RCW release (`Marshal.ReleaseComObject`), 6-second timeout, and Defender-definition/uninstall filtering to offline WUA metadata; fixed `MEMORY.DMP` total count and 5-minute BSOD deduplication; isolated Pending Reboot checks.
- **`WindowsCoreInventoryCollector*.cs`, `EdidHelper.cs`, `Win32HardwareNative.cs`:** Fixed `Win32_EncryptableVolume` BitLocker status mapping; removed duplicate `HKCU` 32-bit registry pass that mislabeled 64-bit user apps; fixed `D3DKMDT_VOT_INTERNAL` (`0x80000000`) -> `"Internal Panel"` and `SWD\` GUID rejection; stopped Bluetooth/USB ancestor walking at physical endpoints & hubs; completed 220-byte `DEVMODEW` struct; fixed 2–4 GiB `REG_DWORD` GPU VRAM unsigned conversion; prevented `WmiClient` from caching failed queries.

### Group D — Reporting Engine, Health Scoring & WPF Reliability (`F-06`, `F-07`, `F-08`, `F-15`, `F-19`, `F-20`, `F-21`, `F-22`)
- **`HealthEvaluator.cs` & All Generators:** Returned `null` from `EvaluateOs` when no OS probes are present and displayed `—` / `Insufficient Data` across HTML, PDF, CSV, and DOCX whenever data is insufficient (eliminating misleading `100 / 100 (Excellent)`).
- **`HtmlReportGenerator*.cs`:** Upgraded CSP to deterministic `script-src 'sha256-...'` (removing `unsafe-inline` and inline `onclick`), escaped `@page` CSS strings with `SafeTextEncoder.CssStringEscape`, fixed `.sortable` per-table sorting via `th.cellIndex`, unified global search + severity/software filters, fixed positional multi-disk SMART matching, and fixed One-Page unknown disk/TPM pills.
- **`PdfReportGenerator*.cs` & `PdfFontResolver.cs`:** Fixed Turkish `"Kritik"` severity badge color (`ToUpperInvariant` `I`/`İ` bug), switched `CountPdfPages` to `PdfReader.Open(..., PdfDocumentOpenMode.Import)`, fixed relative path directory creation, hardened `PdfFontResolver` (`volatile`, user fonts folder, locked-file fallback), and fixed One-Page empty handover/disk health edge cases.
- **`DocxReportGenerator.cs`, `CsvReportGenerator.cs`, `SafeTextEncoder.cs`:** Stripped XML 1.0 forbidden `U+FFFE`/`U+FFFF`, added OOXML `<w:tblGrid>` and duplicate-key protection, stabilized CSV `SystemUuid` column alignment and `d.Details` output, and upgraded `CsvEscape` with `\t`/leading-whitespace neutralization and pure negative number preservation.
- **`App.xaml.cs`, `MainWindow.xaml.cs`, `GenerateReportView.xaml.cs`, `SettingsWindow.xaml*`, `ReportDiffWindow.xaml.cs`, `SafeTempFile.cs`:** Hardened `--silent` headless crash handling (never showing modal `MessageBox`), wired opt-in Network Probe toggle in Settings, added `WorkArea` DPI window clamping, prevented UNC typing freezes, cleaned stale `WebView2-Session\p-*` profiles, and fixed `MainWindow.Dispose` and `ReportDiffWindow` error states.

### Group E — Rebranding (`SysLedger v0.9.3`), Build & CI Hardening
- Consistently updated branding to **SysLedger** (`v0.9.3`) across assembly name, WPF `pack://` URIs, localization (`tr-TR`/`en-US`), `Directory.Build.props`, `ExternalLinkGuard`, `UpdateCheckService`, `build/installer.iss`, `build/publish.ps1`, and `.github/workflows/build.yml`.
- Enforced NuGet vulnerability failure detection in `build/publish.ps1` and `.github/workflows/build.yml`, and updated optional CI Authenticode signing to sign both Portable and Setup executables and refresh `SHA256SUMS.txt`.

---

## 3. Backward-Compatibility Notes

- **Preserved:** `%LocalAppData%\ITDeviceReporting\preferences.json`, default `Documents\IT Device Reporting\Reports` archive path, `schemaVersion: 1` JSON schema for `ReportDiffService`, and Inno Setup `AppId` for seamless in-place upgrades.
- **Intentional Behavior Change (Documented):** Local LAN connectivity probing (Gateway ICMP Ping + DNS TCP 53) in Advanced mode is now **off by default** (`EnableNetworkProbe = false`) so default reporting strictly fulfills the zero-outbound-network-calls guarantee. Technicians who want gateway/DNS reachability tests can enable it in **Settings → Updates & Network Privacy Policy** or pass `--net-probe` via CLI.
