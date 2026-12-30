# Developer Guide — SysLedger v0.9.7

## Prerequisites
- Windows 10 / 11 (`x64`)
- [.NET 10 SDK](https://dotnet.microsoft.com/) (verified with `10.0.405`)
- Optional: [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`ISCC.exe`) for building `SysLedger-v0.9.7-Setup-win-x64.exe`

## Everyday Commands

`build/dev.ps1` is the single entry point. Every command ends with exit code 0 only when it succeeded.

| Command | What it does |
| --- | --- |
| `dev.ps1 doctor` | Checks the tools and changes nothing |
| `dev.ps1 test [-Filter <text>]` | Debug build and tests |
| `dev.ps1 check` | What CI checks before packaging: Release build, all tests, vulnerable packages |
| `dev.ps1 run` | Starts the Debug build with its own settings folder (`SYSLEDGER_DEV_DATA`; only Debug builds read it) |
| `dev.ps1 silent` | Masked report without a window in a temporary folder; prints the result file |
| `dev.ps1 smoke -Packages <folder>` | Starts finished Portable and Slim packages and checks their masked reports |

`global.json` selects the .NET 10 SDK, `.editorconfig` the formatting.

## The Same Steps by Hand

```powershell
# 1. Clean Release build (warnings treated as errors)
dotnet build SysLedger.sln -c Release -warnaserror

# 2. Run all xUnit tests (expected: all passing; the last count is in docs/TEST_REPORT.md)
dotnet test SysLedger.sln -c Release --no-build

# 3. Check NuGet dependencies for vulnerabilities (expected: 0 vulnerable packages)
dotnet list SysLedger.sln package --vulnerable --include-transitive

# 4. Run interactive WPF application
dotnet run --project src\Application\ITDeviceReporting.App.csproj -c Release

# 5. Run headless silent masked CLI smoke test (strictly offline by default)
dotnet run --project src\Application\ITDeviceReporting.App.csproj -c Release -- --mode OnePageSummary --lang en-US --out "$env:TEMP\sysledger-test" --silent --mask

# 6. Build all distribution packages (Setup.exe, Portable EXE, Slim ZIP, SHA256SUMS.txt)
powershell -NoProfile -ExecutionPolicy Bypass -File build\publish.ps1
```

## Tests and Pictures of the Windows

| Project | Checks |
| --- | --- |
| `tests/ITDeviceReporting.Tests` | rules, reports, masking, forms, files; runs without Windows parts |
| `tests/ITDeviceReporting.App.Tests` | the real pages and windows, opened outside the screen, and `DataCollection` |

The second project can save pictures of the windows, with synthetic data only:

```powershell
$env:SYSLEDGER_PICTURES = "$env:TEMP\pictures"; $env:SYSLEDGER_PICTURES_SHOTS = "wide,dark,narrow,windows"
dotnet test tests/ITDeviceReporting.App.Tests/ITDeviceReporting.App.Tests.csproj --filter PictureTests
Remove-Item Env:SYSLEDGER_PICTURES, Env:SYSLEDGER_PICTURES_SHOTS
```

`SYSLEDGER_PICTURES_SHOTS` also knows `medium`, `contrast`, `empty` and `reports` (writes a folder of synthetic reports to open with `dev.ps1 run`). In a Debug build `SYSLEDGER_DEV_DEVICE=CORP-LT-07` shows a synthetic computer instead of the live figures, for screenshots. A screenshot for `docs/` never shows a real computer.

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

### Release Pipeline (CI-built packages)
Release packages are built by GitHub Actions, not on a developer machine (SL-017), so that the published files can be traced to a public build and later code-signed (SL-018).

1. **Dry run first:** *Actions → Build, Test & Package SysLedger → Run workflow* on `main`. The `release-check` job builds and packages everything a tag would, verifies the package names, `SHA256SUMS.txt` and the `CHANGELOG.md` section, and creates nothing on GitHub.
2. **Tag:** create a signed tag `v<Version>` (`git tag -s v0.9.7 -m "SysLedger v0.9.7"`) and push it. The workflow stops if the tag does not match `<Version>` in `Directory.Build.props` or if the `CHANGELOG.md` section is missing.
3. **Draft release:** the `draft-release` job (the only job with write access) uploads the CI-built Setup, Portable and Slim packages with their checksums as a **draft**. It never overwrites an existing release.
4. **Smoke test and publish:** download the draft's packages, run the manual smoke test on them, then publish the draft by hand.

`build\publish.ps1` stays the local developer build. It runs in stages (`-Stage Binaries | Package | Checksums`, default `All`) so CI can sign between them, and `-OutputRoot` writes to another folder instead of `dist/`.

### Code Signing (prepared, not active)
The workflow is prepared for the free code signing of the SignPath Foundation. No application has been made yet, and packages are unsigned; see the *Code signing policy* in `README.md`. The signing steps in `build.yml` run only for `v*` tags **and** when the repository variable `SIGNPATH_ENABLED` is `true`. Then the workflow signs the binaries (artifact configuration `binaries`), builds the installer from the signed EXE, signs the installer (`installer`) and writes checksums last. The artifact configurations are kept in `.signpath/artifact-configurations/`. Required repository settings: secret `SIGNPATH_API_TOKEN` (entered by the owner only) and variables `SIGNPATH_ORGANIZATION_ID`, `SIGNPATH_PROJECT_SLUG`, `SIGNPATH_POLICY_SLUG`, `SIGNPATH_ENABLED`. Inno Setup writes the uninstaller at install time, so `unins000.exe` stays unsigned.

### Automated Package Check
`build/package-smoke.ps1` starts the finished packages. In CI (`package-smoke` job, tags and manual runs) it also installs the published version, updates it, goes back and removes it. A release draft is created only after it passed. `-TestSetup` refuses to run outside CI, because it would replace the installation of the person who starts it.

### Manual Smoke Test
1. **Masked CLI run:** `SysLedger.exe --mode Standard --lang en-US --out "$env:TEMP\sysledger-smoke" --silent --mask` exits with code 0. Search the output folder (file names and contents, including `Reports_Index.json`) for the machine name (`$env:COMPUTERNAME`), the user name and the domain: there must be no match, except a user name inside the folder paths of `Reports_Index.json` (the program's own list, see `PRIVACY.md`); the file names contain `HOST-xxxxxx`.
2. **Update check default (new install):** close the app, rename `%LocalAppData%\ITDeviceReporting\preferences.json`, start the app. Settings shows the update check unchecked, and Resource Monitor (Network tab) shows no connection to `api.github.com`. Restore the file afterwards.
3. **Update check preserved (existing install):** with `"CheckUpdatesOnStartup": true` in `preferences.json`, the checkbox stays checked after an upgrade.
4. **GUI report:** generate a One-Page Summary and a Standard report from the main window, open the PDF and HTML, and confirm both languages render without raw localization keys.

## Web Page
`site/` holds the English and Turkish page: static files, no script, nothing loaded from elsewhere. `build/site.ps1 -Output <folder>` adds the pictures from `docs/screenshots` and `assets`. `WebPageTests` checks the version, both languages, the content security policy and the search texts.

`pages.yml` publishes it from `main`, but only after the maintainer has (1) selected *Settings → Pages → Source: GitHub Actions* and (2) set the repository variable `PAGES_ENABLED` to `true`. Do this after the release whose version the page shows. To take the page down, set the variable to `false` and unpublish the site in the same settings page.

`assets/social-preview.html` is the source of `social-preview.png`. GitHub does not read that file: upload it under *Settings → General → Social preview*.

## Version Synchronization
The version number lives in exactly one place: `<Version>` in `Directory.Build.props`.
- `<AssemblyVersion>` and `<FileVersion>` are derived from it (`$(Version).0`).
- `build/publish.ps1` reads it from `Directory.Build.props` and names the packages with it. Passing a different `-ReleaseVersion` makes the script fail instead of silently producing mismatched packages.
- `build/installer.iss` receives it from `publish.ps1` through `/DMyAppVersion` and has no fallback value; compiling it directly with ISCC stops with an error.
- The `release-check` CI job fails when a `v*` tag does not equal `v<Version>`.
- `src/Application/app.manifest` carries a fixed `assemblyIdentity` value that is not the product version.

The application UI, report metadata (`FullDeviceReport.AppVersion`) and diagnostic packages read the version at runtime from `ITDeviceReporting.Core.AppInfo.Version` (the assembly version set by `Directory.Build.props`), so no C# or XAML file carries a hard-coded version. `V094CompletionTests.AppInfoVersionMatchesDirectoryBuildProps` guards this.

## Localization Parity
Any new string key added to `src/Localization/Resources/en-US.json` must also be added to `tr-TR.json`. `LocalizationTests` verifies exact key parity automatically, and `V094CompletionTests.EveryLocalizationKeyReferencedInSourceExistsInBothLanguages` fails if code references a key that is missing from either file.

## Sample Reports
The files in `examples/` are generated from synthetic data only. `GoldenReportTests` compares every report with them and with `tests/ITDeviceReporting.Tests/Golden/` (a computer with problems, in Turkish), so a changed report or report text fails the test. When the change is intended, regenerate the files and review the diff:

```powershell
$env:SYSLEDGER_WRITE_EXAMPLES = "1"; dotnet test tests/ITDeviceReporting.Tests/ITDeviceReporting.Tests.csproj -c Release --filter "ExampleReportsTests|GoldenReportTests"; Remove-Item Env:SYSLEDGER_WRITE_EXAMPLES
```
