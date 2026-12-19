# Developer Guide — SysLedger v0.9.4

## Prerequisites
- Windows 10 / 11 (`x64`)
- [.NET 10 SDK](https://dotnet.microsoft.com/) (verified with `10.0.405`)
- Optional: [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`ISCC.exe`) for building `SysLedger-v0.9.4-Setup-win-x64.exe`

## Build, Test & Security Audit Commands

```powershell
# 1. Clean Release build (warnings treated as errors)
dotnet build SysLedger.sln -c Release -warnaserror

# 2. Run all xUnit tests (expected: 188 / 188 passing)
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

## Version Synchronization
Keep the version number synchronized in:
- `Directory.Build.props` (`<Version>`, `<AssemblyVersion>`, `<FileVersion>`)
- `build/installer.iss` (`#define MyAppVersion`)
- `build/publish.ps1` (`$ReleaseVersion`)

The application UI, report metadata (`FullDeviceReport.AppVersion`) and diagnostic packages read the version at runtime from `ITDeviceReporting.Core.AppInfo.Version` (the assembly version set by `Directory.Build.props`), so no C# or XAML file carries a hard-coded version. `V094CompletionTests.AppInfoVersionMatchesDirectoryBuildProps` guards this.

## Localization Parity
Any new string key added to `src/Localization/Resources/en-US.json` must also be added to `tr-TR.json`. `LocalizationTests` verifies exact key parity automatically, and `V094CompletionTests.EveryLocalizationKeyReferencedInSourceExistsInBothLanguages` fails if code references a key that is missing from either file.

## Sample Reports
The files in `examples/` are generated from synthetic data only. After changing a report generator, regenerate them with:

```powershell
$env:SYSLEDGER_WRITE_EXAMPLES = "1"; dotnet test tests/ITDeviceReporting.Tests/ITDeviceReporting.Tests.csproj -c Release --filter ExampleReportsTests; Remove-Item Env:SYSLEDGER_WRITE_EXAMPLES
```
