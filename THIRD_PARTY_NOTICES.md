# Third-Party Notices

This application uses the following open-source and proprietary redistributable packages. All runtime packages are referenced via NuGet during build.

## Runtime Dependencies

1. **PDFsharp** (`6.2.4` — pinned to the MIT-licensed 6.2 release line)
   - Copyright © empira Software GmbH
   - License: MIT License (`https://github.com/empira/PDFsharp/blob/master/LICENSE`)
   - Usage: Native, browser-independent in-process A4 PDF report generation with embedded Unicode TrueType font support.
   - Upgrade note: PDFsharp 6.5.0 and later is dual-licensed under AGPL-3.0 / commercial terms and enforces a runtime license check (`PdfSharpLicenseException` without a valid license). Do not upgrade past the 6.2 line without an explicit licensing decision; Dependabot is configured to ignore `>= 6.5.0`, and `DependencyLicenseTests` fails the build on such an upgrade.

2. **System.Security.Cryptography.Pkcs** (`11.0.1`)
   - Copyright © .NET Foundation and Contributors
   - License: MIT License
   - Usage: Patched cryptographic dependency required by PDFsharp (explicitly pinned to eliminate known transitive vulnerabilities).

3. **System.Management** (`11.0.1`)
   - Copyright © .NET Foundation and Contributors
   - License: MIT License
   - Usage: Read-only WMI / CIM queries for Windows hardware, OS, and security inventory.

4. **System.Diagnostics.EventLog** (`11.0.1`)
   - Copyright © .NET Foundation and Contributors
   - License: MIT License
   - Usage: Read-only 30-day Windows Event Log diagnostics via XPath `EventLogReader`.

5. **System.ServiceProcess.ServiceController** (`11.0.1`)
   - Copyright © .NET Foundation and Contributors
   - License: MIT License
   - Usage: Read-only Windows service state inspection.

6. **Microsoft.Web.WebView2** (`1.0.4402.50`)
   - Copyright © Microsoft Corporation
   - License: Microsoft WebView2 SDK License (`https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4402.50/license`)
   - Usage: Embedded in-app PDF and HTML preview inside the Report Center tab (not required for PDF generation).

## Build & Installer Tooling (Not Shipped as Runtime Libraries)

7. **Inno Setup 6** (`6.7.x`)
   - Copyright © Jordan Russell & Martijn Laan
   - License: Inno Setup License (permissive BSD-style free license; `https://jrsoftware.org/files/is/license.txt`)
   - Usage: Compiles `build/installer.iss` into `SysLedger-v<version>-Setup-win-x64.exe`.

## Test-Only Dependencies (Not Shipped in Distributed Binaries)

8. **xUnit (`xunit`, `xunit.runner.visualstudio`)** (`2.9.3` / `4.0.2`)
   - Copyright © .NET Foundation and Contributors
   - License: Apache-2.0 License
   - Usage: Automated unit and integration tests under `tests/ITDeviceReporting.Tests/`.

9. **Microsoft.NET.Test.Sdk** (`18.13.0`)
   - Copyright © Microsoft Corporation
   - License: MIT License
   - Usage: .NET test host runner.

10. **coverlet.collector** (`10.1.1`)
   - Copyright © Toni Solarin-Sodara and contributors
   - License: MIT License
   - Usage: Code coverage data collector for `dotnet test`.
