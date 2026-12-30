<p align="center">
  <a href="https://github.com/LordofWisdom/SysLedger"><img src="assets/logo/logo-readme.png" alt="SysLedger logo" width="96" height="96"></a>
</p>

<h1 align="center">SysLedger</h1>

<p align="center">System reports and equipment handover forms for Windows computers</p>

<p align="center">
  <a href="https://github.com/LordofWisdom/SysLedger/releases/latest"><strong>Download</strong></a> &nbsp;&nbsp;&nbsp;
  <a href="#getting-started">Getting started</a> &nbsp;&nbsp;&nbsp;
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

SysLedger is a free Windows program for the people who prepare, repair and hand out computers. It reads the hardware, software, network and security settings of a Windows 10 or 11 computer and saves them as a report. When the computer goes to someone, the same details fill in the handover form, so you do not have to copy model names and serial numbers by hand.

It works without an internet connection, a server or an account, and it does not change any settings on the computer.

## Getting started

1. Download `SysLedger-v0.9.7-Portable-win-x64.exe` from the [releases page](https://github.com/LordofWisdom/SysLedger/releases/latest) and open it. There is nothing to install.
2. Choose a report and select **Create Report**. The computers used for testing took between 6 and 24 seconds.
3. Open the finished report, share it, or select **Create Handover Form**.

Windows may show a warning the first time, because the files are not code-signed yet. [Download](#download) explains how to check a file before you open it.

## Reports

| Report | Contents |
| --- | --- |
| One-Page Summary | The computer on one A4 page, with room for a condition note and a signature |
| Standard | Hardware, drives, serial numbers, network, Windows, security and installed software |
| Advanced | Everything in Standard, plus connected devices, Windows events of the last 30 days and a health score |

Each report is saved as PDF, HTML, JSON and CSV, and as a Word file if you turn that on. You do not need Office or a browser to create them. The [sample reports](examples/README.md) show what they look like.

<details>
<summary>Full list of what a report can contain</summary>

- **Device:** manufacturer, model, device type, BIOS / UEFI, motherboard and serial number. The serial number is compared across four Windows sources, and placeholders such as `To Be Filled By O.E.M.` are recognized.
- **Hardware:** processor, each memory module, graphics, physical drives and their health, volumes, battery.
- **Windows:** edition, build, license, updates, pending restart, and membership in Microsoft Entra ID, a domain or a workgroup.
- **Security:** Secure Boot, TPM, BitLocker, antivirus and, in the Advanced report, the firewall.
- **Network:** physical, virtual and VPN adapters with IPv4 / IPv6, MAC address, DNS, gateway, speed and configured VLAN.
- **Software:** installed 32-bit and 64-bit programs with version, publisher, installation date and category.
- **Connected equipment (Advanced):** monitors, docks, keyboards, mice and USB devices.
- **Health (Advanced):** critical events, errors of drives, hardware, graphics and services, crash dumps, and how much of the data could be read.

</details>

## Handover forms

The computer, its serial number and the connected monitor, keyboard and dock are already on the form. Add the person who receives them, print the page and have it signed. There are separate forms for permanent use, temporary use, returns and the condition of a device.

If your organization has its own form, load the Word file and SysLedger fills in that one. Every form is also added to a register that you can open in Excel or Power BI.

<p align="center"><img src="docs/screenshots/08-handover-form.png" alt="Handover window with recipient, equipment list and a live preview of the form" width="820"></p>

## Condition of the computer

*This Computer* shows memory in use, free space and running time as they change. The last Advanced report adds a health score, the security state and a list of things to look at, each with a recommendation.

<p align="center"><img src="docs/screenshots/10-this-computer.png" alt="This Computer: live figures, health score with its parts, findings, hardware and security state" width="820"></p>

## Finding, comparing and sharing reports

All reports are kept in one list with a search, filters and a preview. Two reports of the same computer can be compared, for example from before and after a repair, or from the day it was handed over and the day it came back.

<p align="center"><img src="docs/screenshots/07-report-diff.png" alt="Comparison of two reports with improved, worse and changed values" width="720"></p>

You can copy a report into a chat or an e-mail, or save it to a USB drive. If the person receiving it does not need to know whose computer it is, turn on **Hide identifying data**. Serial numbers, names, addresses and accounts are then left out, and the computer gets a code such as `HOST-1A2B3C` that stays the same in all of its reports.

## Many computers

SysLedger can also run without a window, from Intune, SCCM, Group Policy or a script:

```powershell
.\SysLedger.exe --silent --mode Standard --lang en-US --mask --out C:\ITReports --result C:\ITReports\result.json
```

The exit code is `0` when the report was written, and the result file says what happened. Saved reports can be exported for the Snipe-IT importer. The [automation guide](docs/AUTOMATION.md) lists all arguments.

SysLedger documents one computer at a time. It is not a central asset management system: it does not search the network, manage computers remotely or collect electronic signatures.

## Download

All files are on the [releases page](https://github.com/LordofWisdom/SysLedger/releases/latest).

| File | For |
| --- | --- |
| `Portable-win-x64.exe` | Trying it out, or carrying it on a USB drive. One file, no installation |
| `Setup-win-x64.exe` | Your own computer. Installs without administrator rights; updates keep your settings and reports |
| `Slim-win-x64.zip` | Computers that already have the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) |

**Requirements:** Windows 10 (version 1809 or later) or Windows 11, 64-bit. The preview inside the program uses the Microsoft Edge WebView2 Runtime, which most Windows computers already have.

**Checking a download:** the files are not code-signed yet, so Windows SmartScreen may warn about an unknown publisher. Compare the value below with the one in `SHA256SUMS.txt` on the releases page. If they are the same, the file is the one that was published.

```powershell
Get-FileHash .\SysLedger-v0.9.7-Portable-win-x64.exe -Algorithm SHA256
```

Setup also replaces SysBrief, the earlier name of the program (v0.9.0 to v0.9.2), and keeps its settings and reports. If an update causes trouble, you can [go back to the previous version](docs/ROLLBACK.md).

## Privacy

- SysLedger only reads. It does not change Windows settings, the registry or services.
- It has no server and collects no usage data. Two features can use the network, the check for a new version and a test of the local network. Both are off until you turn them on.
- Reports are saved in `Documents\IT Device Reporting\Reports`, or in a folder you choose. The program does not send them anywhere.
- Information that Windows does not provide is marked `Unverified`; the program does not fill it with an estimate. TPM, BitLocker and drive health can only be read completely with administrator rights.

[PRIVACY.md](PRIVACY.md) lists every field that is read and whether it can be hidden. [SECURITY.md](SECURITY.md) describes the security design and how to report a vulnerability.

## Project status

SysLedger is a preview on the way to version 1.0 and is still being tested on more kinds of computers.

- **Checked so far:** a Windows 11 laptop, and a Windows 10 22H2 desktop that belongs to Microsoft Entra ID. Automated tests run for every change. The [test report](docs/TEST_REPORT.md) has the details.
- **Not checked yet:** computers in an Active Directory domain, deployment through a real Intune or SCCM, display scaling above 100 %, screen readers, Windows LTSC and ARM64. See [known limitations](docs/KNOWN_LIMITATIONS.md).

If something does not work, please [open an issue](https://github.com/LordofWisdom/SysLedger/issues). Hide identifying data before you attach a report.

## Documentation

| Topic | Documents |
| --- | --- |
| Handover forms and your own Word form | [Handover forms](docs/HANDOVER_TEMPLATES.md), [register and inventory data](docs/HANDOVER_DATA.md) |
| Scripts and management tools | [Automation](docs/AUTOMATION.md), [JSON schemas](docs/schema), [llms.txt](llms.txt) |
| Administration | [Going back to an earlier version](docs/ROLLBACK.md), [field test checklist](docs/TESTING_ENTERPRISE_SCENARIOS.md), [changelog](CHANGELOG.md) |
| Development | [Contributing](CONTRIBUTING.md), [developer guide](docs/DEVELOPMENT.md), [architecture](docs/TECHNICAL_ARCHITECTURE.md), [interface](docs/UI_DESIGN.md), [AGENTS.md](AGENTS.md) |

To build it from source you need the .NET 10 SDK:

```powershell
powershell -ExecutionPolicy Bypass -File build/dev.ps1 check
```

### Code signing policy

**Status:** release packages are **unsigned**, so Windows SmartScreen may warn; verify every download against `SHA256SUMS.txt`. The release workflow is prepared for the free open-source code signing of the [SignPath Foundation](https://signpath.org), but no application has been made yet.

How releases are built and signed:

- Release packages are built only by the public GitHub Actions workflow ([`build.yml`](.github/workflows/build.yml)) on GitHub-hosted runners, from a version tag in this repository. The workflow creates a **draft** release; the maintainer reviews and publishes it manually.
- Once signing is enabled, only SysLedger's own files are signed (`SysLedger.exe`, `SysLedger.dll`, `ITDeviceReporting.*.dll` and the Setup installer; see [`.signpath/`](.signpath/artifact-configurations)). Third-party libraries are shipped as published by their authors. Every signing request is approved manually.
- Team roles (single maintainer): **Author, Reviewer and Approver:** [Mustafa Gültekin (@LordofWisdom)](https://github.com/LordofWisdom). External contributions are reviewed before merge. AI tools used in development are listed in [AI_DISCLOSURE.md](AI_DISCLOSURE.md); they cannot approve signing.

**Privacy:** This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it. The two optional network features (update check and LAN gateway / DNS probe) are off by default; details in [PRIVACY.md](PRIVACY.md).

## License

SysLedger is developed by [Mustafa Gültekin](https://github.com/LordofWisdom) ([LinkedIn](https://www.linkedin.com/in/mustafa1gultekin/)) and released under the [MIT License](LICENSE). It uses .NET 10, PDFsharp, WebView2 and Inno Setup; see the [third-party notices](THIRD_PARTY_NOTICES.md). The use of AI tools during development is described in [AI_DISCLOSURE.md](AI_DISCLOSURE.md).

The pictures and samples on this page contain demo data only.
