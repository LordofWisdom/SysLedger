# Developer Guide — SysLedger v0.9.3

## Prerequisites
- Windows 10 / 11 (`x64`)
- [.NET 10 SDK](https://dotnet.microsoft.com/) (verified with `10.0.405`)
- Optional: [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`ISCC.exe`) for building `SysLedger-v0.9.3-Setup-win-x64.exe`

## Build, Test & Security Audit Commands

```powershell
# 1. Clean Release build (warnings treated as errors)
dotnet build IT-Device-Reporting.sln -c Release -warnaserror

# 2. Run all xUnit tests (expected: 109 / 109 passing)
dotnet test tests/ITDeviceReporting.Tests/ITDeviceReporting.Tests.csproj -c Release --no-build

# 3. Check NuGet dependencies for vulnerabilities (expected: 0 vulnerable packages)
dotnet list IT-Device-Reporting.sln package --vulnerable --include-transitive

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
- `src/Core/Models/ReportModels.cs` (`FullDeviceReport.AppVersion`)
- `src/Application/MainWindow.xaml.cs` (`CurrentAppVersion`)
- `src/Application/LanguageWindow.xaml` (subtitle version label)

## Localization Parity
Any new string key added to `src/Localization/Resources/en-US.json` must also be added to `tr-TR.json`. `LocalizationTests` verifies exact key parity automatically.
