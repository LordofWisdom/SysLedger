# Developer Guide — SysLedger v0.9.5

## Prerequisites
- Windows 10 / 11 (`x64`)
- [.NET 10 SDK](https://dotnet.microsoft.com/) (verified with `10.0.405`)
- Optional: [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`ISCC.exe`) for building `SysLedger-v0.9.5-Setup-win-x64.exe`

## Build, Test & Security Audit Commands

```powershell
# 1. Clean Release build (warnings treated as errors)
dotnet build SysLedger.sln -c Release -warnaserror

# 2. Run all xUnit tests (expected: 203 / 203 passing)
dotnet test tests/ITDeviceReporting.Tests/ITDeviceReporting.Tests.csproj -c Release --no-build

# 3. Check NuGet dependencies for vulnerabilities (expected: 0 vulnerable packages)
dotnet list SysLedger.sln package --vulnerable --include-transitive

# 4. Run interactive WPF application
dotnet run --project src\Application\ITDeviceReporting.App.csproj -c Release

# 5. Run headless silent masked CLI smoke test (strictly offline by default)
dotnet run --project src\Application\ITDeviceReporting.App.csproj -c Release -- --mode OnePageSummary --lang en-US --out "$env:TEMP\sysledger-test" --silent --mask

# 6. Build all distribution packages (Setup.exe, Portable EXE, Slim ZIP, SHA256SUMS.txt)
powershell -NoProfile -ExecutionPolicy Bypass -File build\publish.ps1
```

## Release Checklist
Run before every tag. Record the results in `docs/TEST_REPORT.md`; only mark a check PASSED if it was actually run on that build.

1. `<Version>` in `Directory.Build.props` is the intended release version and `CHANGELOG.md` has a matching section (move the `[Unreleased]` entries).
2. Steps 1–3 above pass: 0 warnings, all tests green, 0 vulnerable packages.
3. `build\publish.ps1` succeeds and the EXE `FileVersion` equals `<Version>.0` (right-click → Properties → Details).
   `publish.ps1` empties `dist/` before building. Copy the previous release's packages somewhere else first if you need a local copy; the published files stay on the GitHub Release page.
4. Dependency licenses: no package was moved to a copyleft or commercial-only license (see `THIRD_PARTY_NOTICES.md`; PDFsharp must stay below 6.5.0).
5. Privacy scan of the release diff: no real host names, serials, user names, IPs, tenant or domain names; only the synthetic sample values (`CORP-LT-07`, `PF4X9012-DEMO`, `Demo Technician`).
6. Manual smoke test below passes on Windows 11 and, if available, Windows 10 22H2.
7. Tag, release and publish only after the owner's explicit approval.

### Manual Smoke Test
1. **Masked CLI run:** `SysLedger.exe --mode Standard --lang en-US --out "$env:TEMP\sysledger-smoke" --silent --mask` exits with code 0. Search the output folder (file names and contents, including `Reports_Index.json`) for the machine name (`$env:COMPUTERNAME`), the user name and the domain: there must be no match; the file names contain `HOST-xxxxxx`.
2. **Update check default (new install):** close the app, rename `%LocalAppData%\ITDeviceReporting\preferences.json`, start the app. Settings shows the update check unchecked, and Resource Monitor (Network tab) shows no connection to `api.github.com`. Restore the file afterwards.
3. **Update check preserved (existing install):** with `"CheckUpdatesOnStartup": true` in `preferences.json`, the checkbox stays checked after an upgrade.
4. **GUI report:** generate a One-Page Summary and a Standard report from the main window, open the PDF and HTML, and confirm both languages render without raw localization keys.

## Version Synchronization
The version number lives in exactly one place: `<Version>` in `Directory.Build.props`.
- `<AssemblyVersion>` and `<FileVersion>` are derived from it (`$(Version).0`).
- `build/publish.ps1` reads it from `Directory.Build.props` and names the packages with it. Passing a different `-ReleaseVersion` makes the script fail instead of silently producing mismatched packages.
- `build/installer.iss` receives it from `publish.ps1` through `/DMyAppVersion` and has no fallback value; compiling it directly with ISCC stops with an error.
- `src/Application/app.manifest` carries a fixed `assemblyIdentity` value that is not the product version.

The application UI, report metadata (`FullDeviceReport.AppVersion`) and diagnostic packages read the version at runtime from `ITDeviceReporting.Core.AppInfo.Version` (the assembly version set by `Directory.Build.props`), so no C# or XAML file carries a hard-coded version. `V094CompletionTests.AppInfoVersionMatchesDirectoryBuildProps` guards this.

## Localization Parity
Any new string key added to `src/Localization/Resources/en-US.json` must also be added to `tr-TR.json`. `LocalizationTests` verifies exact key parity automatically, and `V094CompletionTests.EveryLocalizationKeyReferencedInSourceExistsInBothLanguages` fails if code references a key that is missing from either file.

## Sample Reports
The files in `examples/` are generated from synthetic data only. After changing a report generator, regenerate them with:

```powershell
$env:SYSLEDGER_WRITE_EXAMPLES = "1"; dotnet test tests/ITDeviceReporting.Tests/ITDeviceReporting.Tests.csproj -c Release --filter ExampleReportsTests; Remove-Item Env:SYSLEDGER_WRITE_EXAMPLES
```
