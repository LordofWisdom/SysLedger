<p align="center">
  <a href="https://github.com/LordofWisdom/SysLedger"><img src="assets/logo/logo-readme.png" alt="SysLedger logo" width="96" height="96"></a>
</p>

<h1 align="center">SysLedger</h1>

<p align="center">
  <strong>Read the computer. Hand it over.</strong><br>
  A free Windows program that turns a computer into a system report<br>and an equipment handover form that is ready to sign.
</p>

<p align="center">
  <a href="https://github.com/LordofWisdom/SysLedger/releases/latest"><strong>Download</strong></a> &nbsp;&nbsp;&nbsp;
  <a href="examples/README.md">Sample reports</a> &nbsp;&nbsp;&nbsp;
  <a href="#documentation">Documentation</a> &nbsp;&nbsp;&nbsp;
  <a href="README_TR.md">Türkçe</a>
</p>

<p align="center">
  <picture>
    <source srcset="docs/screenshots/03-main-dark.png" media="(prefers-color-scheme: dark)">
    <img src="docs/screenshots/02-main-light.png" alt="SysLedger start screen: a choice of three reports, the button Create Report, recent reports and the state of the computer" width="880">
  </picture>
</p>

SysLedger reads the hardware, software, network, security and health of a Windows 10 or 11 computer. From that one scan it creates a report for your records and a form for the person who receives the computer. It works offline, needs no server and no account, and changes no setting on the computer.

It is made for IT staff without a central inventory system, for field technicians, and for computers without internet access. It is not a central asset management system: it does not scan a network, manage computers remotely or collect electronic signatures.

## What you can do with it

**Document a computer.** Choose how much detail you need:

| Report | What you get |
| --- | --- |
| One-Page Summary | The device on a single A4 page, with a condition note and a signature line |
| Standard | Hardware, drives, serial numbers, network, Windows, security and installed software |
| Advanced | Also connected devices, 30 days of Windows events and a health score from 0 to 100 with its reasons |

Reports are saved as PDF, HTML, JSON and CSV, and as Word (DOCX) if you want. The PDF is created by the program itself, without a browser or Office. [Open a sample report.](examples/README.md)

**See how a computer is doing.** *This Computer* shows memory, free space and running time live, and beside them the health score, the security state and what needs attention, each with a recommendation.

<p align="center"><img src="docs/screenshots/10-this-computer.png" alt="This Computer: live figures, health score with its parts, findings, hardware and security state" width="820"></p>

**Hand over equipment.** Computer, serial number, monitor, keyboard and dock are already on the form. Add the recipient, print one page and sign it. There are forms for handing over, lending, taking back and recording the condition, or load your organization's own Word form. Every form is also kept as a record for Excel and Power BI.

<p align="center"><img src="docs/screenshots/08-handover-form.png" alt="Handover window with recipient, equipment list and a live preview of the form" width="820"></p>

**Find it again.** All reports are in one list with search, filters and a preview.

<p align="center"><img src="docs/screenshots/04-report-center.png" alt="Reports: list by day with search and filters, and the preview of the chosen report beside it" width="820"></p>

**See what changed.** Compare two reports of the same computer, for example before and after a repair, or at handover and at return.

<p align="center"><img src="docs/screenshots/07-report-diff.png" alt="Comparison of two reports with improved, worse and changed values" width="720"></p>

**Share it in seconds.** Copy the report into a chat or mail, save it to a USB drive or start a mail. One switch hides serial numbers, names, addresses and accounts, also after the report was created. The computer gets an alias such as `HOST-1A2B3C`, so reports of the same device can still be matched.

**Run it on many computers.** Start it without a window from Intune, SCCM, Group Policy or a script, and export saved reports for the Snipe-IT importer.

<details>
<summary><strong>Everything a report can contain</strong></summary>

- **Device:** manufacturer, model, device type, BIOS / UEFI, motherboard, and a serial number that is cross-checked between four Windows sources. Placeholders such as `To Be Filled By O.E.M.` are recognized.
- **Hardware:** processor, each memory module, graphics, physical drives with health, volumes, battery.
- **Windows:** edition, build, license state, updates, pending restart, and whether the computer belongs to Microsoft Entra ID, a domain or a workgroup.
- **Security:** Secure Boot, TPM, BitLocker, antivirus, and in the Advanced report the firewall.
- **Network:** physical, virtual and VPN adapters with IPv4 / IPv6, MAC, DNS, gateway, speed and configured VLAN.
- **Software:** installed 32-bit and 64-bit programs in 11 categories, with version, publisher and install date.
- **Connected equipment (Advanced):** monitors, docks, keyboards, mice and USB devices that are really present.
- **Health (Advanced):** critical events, disk, hardware, display and service errors of the last 30 days, crash dumps, and a separate figure for how much of the data could be read.

</details>

## Download

Get the latest version from the [releases page](https://github.com/LordofWisdom/SysLedger/releases/latest).

| Package | Choose it when |
| --- | --- |
| `Setup-win-x64.exe` | You want to install it. No administrator rights needed; updates keep settings and reports |
| `Portable-win-x64.exe` | You want one file that runs from a USB drive |
| `Slim-win-x64.zip` | The [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) is already installed |

**Requirements:** Windows 10 (version 1809 or later) or Windows 11, 64-bit. The preview inside the program uses the Microsoft Edge WebView2 Runtime if it is there.

The packages are not code-signed yet, so Windows SmartScreen may warn. Compare the checksum with `SHA256SUMS.txt` on the release page before you start a download:

```powershell
Get-FileHash .\SysLedger-v0.9.6-Setup-win-x64.exe -Algorithm SHA256
```

Setup also replaces SysBrief, the earlier name of this program (v0.9.0 to v0.9.2), and keeps its settings and reports. If an update causes a problem, see [how to go back](docs/ROLLBACK.md).

## Use it from a script

```powershell
.\SysLedger.exe --silent --mode Standard --lang en-US --mask --out C:\ITReports --result C:\ITReports\result.json
.\SysLedger.exe --export-inventory C:\ITReports --format both --out C:\Export
```

The exit code is `0` when the files were written, and `--result` writes a small JSON file that says what happened. All arguments, the result file and the report schemas are in the [automation guide](docs/AUTOMATION.md).

## Privacy and security

- **Read-only.** SysLedger changes no Windows setting, registry value or service.
- **Offline.** No telemetry and no server. The only two features that use a connection are off until you switch them on: the check for a new version and the test of the local network (`--net-probe`).
- **No guesses.** What Windows does not reveal is marked `Unverified`. Some fields, such as TPM, BitLocker and drive health, need administrator rights.
- **Your files.** Reports are saved in `Documents\IT Device Reporting\Reports` of the signed-in user or a folder you choose, and stay there.

Every collected field, and whether masking hides it, is listed in [PRIVACY.md](PRIVACY.md). The security design and how to report a vulnerability are in [SECURITY.md](SECURITY.md).

### Code signing policy

**Status:** release packages are **unsigned**, so Windows SmartScreen may warn; verify every download against `SHA256SUMS.txt`. The release workflow is prepared for the free open-source code signing of the [SignPath Foundation](https://signpath.org), but no application has been made yet.

How releases are built and signed:

- Release packages are built only by the public GitHub Actions workflow ([`build.yml`](.github/workflows/build.yml)) on GitHub-hosted runners, from a version tag in this repository. The workflow creates a **draft** release; the maintainer reviews and publishes it manually.
- Once signing is enabled, only SysLedger's own files are signed (`SysLedger.exe`, `SysLedger.dll`, `ITDeviceReporting.*.dll` and the Setup installer; see [`.signpath/`](.signpath/artifact-configurations)). Third-party libraries are shipped as published by their authors. Every signing request is approved manually.
- Team roles (single maintainer): **Author, Reviewer and Approver:** [Mustafa Gültekin (@LordofWisdom)](https://github.com/LordofWisdom). External contributions are reviewed before merge. AI tools used in development are listed in [AI_DISCLOSURE.md](AI_DISCLOSURE.md); they cannot approve signing.

**Privacy:** This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it. The two optional network features (update check and LAN gateway / DNS probe) are off by default; details in [PRIVACY.md](PRIVACY.md).

## Project status

SysLedger is a preview on the way to version 1.0.

- **Tested:** automated tests on every change, and live runs on Windows 11. What was checked, and what was not, is listed in the [test report](docs/TEST_REPORT.md).
- **Not tested live yet:** Windows 10 22H2 and LTSC, display scaling above 100 %, screen readers, computers under strict Group Policy, and ARM64. See [known limitations](docs/KNOWN_LIMITATIONS.md).
- **Next:** more field tests and signed packages.

## Documentation

| For | Read |
| --- | --- |
| Handover forms and your own Word form | [Handover forms](docs/HANDOVER_TEMPLATES.md), [register and inventory data](docs/HANDOVER_DATA.md) |
| Scripts, management tools and AI agents | [Automation](docs/AUTOMATION.md), [JSON schemas](docs/schema), [llms.txt](llms.txt) |
| Administrators | [Rollback](docs/ROLLBACK.md), [field test checklist](docs/TESTING_ENTERPRISE_SCENARIOS.md), [changelog](CHANGELOG.md) |
| Developers | [Contributing](CONTRIBUTING.md), [developer guide](docs/DEVELOPMENT.md), [architecture](docs/TECHNICAL_ARCHITECTURE.md), [interface](docs/UI_DESIGN.md), [AGENTS.md](AGENTS.md) |

Build it from source with the .NET 10 SDK:

```powershell
powershell -ExecutionPolicy Bypass -File build/dev.ps1 check
```

## License and credits

SysLedger is made by [Mustafa Gültekin](https://github.com/LordofWisdom) ([LinkedIn](https://www.linkedin.com/in/mustafa1gultekin/)) and published under the [MIT License](LICENSE). It uses .NET 10, PDFsharp, WebView2 and Inno Setup; see [third-party notices](THIRD_PARTY_NOTICES.md). AI tools helped with the development; [AI_DISCLOSURE.md](AI_DISCLOSURE.md) says which and how.

All pictures and samples show demo data.
