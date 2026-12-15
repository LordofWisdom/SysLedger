# Development Guide — SysBrief

## Prerequisites

- Windows 10/11 (x64)
- .NET 10 SDK (`10.0.405` or newer)
- Microsoft Edge (preinstalled on Windows 10/11) and WebView2 Runtime for PDF generation and in-app preview testing

## Building and Testing

```powershell
# Full Release build with warnings treated as errors
dotnet build IT-Device-Reporting.sln -c Release -warnaserror

# Run the complete xUnit test suite (92 tests)
dotnet test IT-Device-Reporting.sln -c Release

# Audit NuGet dependencies for known vulnerabilities
dotnet list IT-Device-Reporting.sln package --vulnerable --include-transitive
```

## Publishing Distribution Builds

```powershell
powershell -ExecutionPolicy Bypass -File build/publish.ps1
```

Outputs generated under `dist/`:
- `dist/SysBrief-v0.9.0-Portable-win-x64.exe` (+ `.sha256`) — Self-contained single-file portable executable.
- `dist/SysBrief-v0.9.0-Slim-win-x64.zip` (+ `.sha256`) — Compact framework-dependent archive requiring .NET 10 Desktop Runtime.
- `dist/win-x64/SysBrief.exe` and `dist/framework-dependent/` — Direct local binaries.

## Code Conventions & Invariants

- **Strict build quality:** `Directory.Build.props` enables .NET analyzers (`latest-recommended`) and builds must pass `-warnaserror`.
- **Localization symmetry:** Every key added to `src/Localization/Resources/tr-TR.json` must also be added to `en-US.json` (enforced by `LocalizationTests`).
- **No fabricated telemetry:** If a hardware sensor, serial, or security provider cannot be verified on the host, emit explicit unverified/unavailable markers rather than guessed defaults.
- **Theme decoupling:** All WPF window brushes must use `DynamicResource` referencing `Themes/LightTheme.xaml` and `Themes/DarkTheme.xaml`, while HTML/PDF reports remain Light-mode print-optimized.
- **Safe elevation & preview isolation:** Never pass `--no-sandbox` to headless Chromium, and keep WebView2 user-data folders separated between Standard (`WebView2-User`) and Administrator (`WebView2-Admin`) sessions.
