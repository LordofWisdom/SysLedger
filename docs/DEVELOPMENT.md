# Development Guide — SysBrief

## Prerequisites

- Windows 10/11 (x64)
- .NET 10 SDK (`10.0.405` or newer)
- Inno Setup 6 (`ISCC.exe`) for building `SysBrief-v0.9.2-Setup-win-x64.exe` (optional for local dev; automatically detected by `build/publish.ps1`)
- WebView2 Runtime (optional; used only for the Report Center in-app preview pane — not required for PDF generation)

## Building and Testing

```powershell
# Full Release build with warnings treated as errors
dotnet build IT-Device-Reporting.sln -c Release -warnaserror

# Run the complete xUnit test suite (102 tests)
dotnet test IT-Device-Reporting.sln -c Release

# Audit NuGet dependencies for known vulnerabilities
dotnet list IT-Device-Reporting.sln package --vulnerable --include-transitive
```

## Publishing Distribution Builds

```powershell
powershell -ExecutionPolicy Bypass -File build/publish.ps1
```

Outputs generated under `dist/`:
- `dist/SysBrief-v0.9.2-Setup-win-x64.exe` (+ `.sha256`) — Inno Setup 6 Windows x64 installer.
- `dist/SysBrief-v0.9.2-Portable-win-x64.exe` (+ `.sha256`) — Self-contained single-file portable executable.
- `dist/SysBrief-v0.9.2-Slim-win-x64.zip` (+ `.sha256`) — Compact framework-dependent archive requiring .NET 10 Desktop Runtime.
- `dist/SHA256SUMS.txt` — Unified SHA-256 checksum manifest.
- `dist/win-x64/SysBrief.exe` and `dist/framework-dependent/` — Direct local binaries.

## Code Conventions & Invariants

- **Strict build quality:** `Directory.Build.props` enables .NET analyzers (`latest-recommended`) and builds must pass `-warnaserror`.
- **Localization symmetry:** Every key added to `src/Localization/Resources/tr-TR.json` must also be added to `en-US.json` (enforced by `LocalizationTests`).
- **No fabricated telemetry:** If a hardware sensor, serial, update, or security provider cannot be verified on the host, emit explicit unverified/unavailable markers rather than guessed defaults.
- **Browser-independent PDF & MIT licensing:** `PdfReportGenerator` uses `PDFsharp 6.2.4` (pinned to the MIT-licensed 6.2 line) with `System.Security.Cryptography.Pkcs 11.0.1` pinned for zero known vulnerabilities.
- **Theme decoupling & responsive layout:** All WPF window brushes must use `DynamicResource` referencing `Themes/LightTheme.xaml` and `Themes/DarkTheme.xaml`, while HTML/PDF reports remain Light-mode print-optimized. Layouts must adapt gracefully down to `MinWidth = 640px` without horizontal overlap.
- **Preview isolation & zero-telemetry updates:** Keep WebView2 user-data folders separated between Standard (`WebView2-User`) and Administrator (`WebView2-Admin`) sessions, and never auto-execute unsigned update downloads.
