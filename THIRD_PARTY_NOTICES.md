# Third-Party Notices

This application uses the following open-source and proprietary redistributable packages. All runtime packages are referenced via NuGet during build.

## Runtime Dependencies

1. **System.Management** (`10.0.5`)
   - Copyright © .NET Foundation and Contributors
   - License: MIT License
   - Usage: Read-only WMI / CIM queries for Windows hardware, OS, and security inventory.

2. **Microsoft.Web.WebView2** (`1.0.4402.50`)
   - Copyright © Microsoft Corporation
   - License: Microsoft WebView2 SDK License (`https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4402.50/license`)
   - Usage: Embedded in-app PDF and HTML preview inside the Report Center tab.

## Test-Only Dependencies (Not Shipped in Distributed EXE)

3. **xUnit (`xunit`, `xunit.runner.visualstudio`)** (`2.9.3` / `2.8.2`)
   - Copyright © .NET Foundation and Contributors
   - License: Apache-2.0 License
   - Usage: Automated unit and integration tests under `tests/ITDeviceReporting.Tests/`.

4. **Microsoft.NET.Test.Sdk** (`17.13.0`)
   - Copyright © Microsoft Corporation
   - License: MIT License
   - Usage: .NET test host runner.
