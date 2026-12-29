# Privacy & Data Inventory — SysLedger

This document describes what SysLedger reads from a Windows device, where the data goes, and what the `--mask` option changes. It is written from the source code (`src/Core/Models`, `src/Core/Services/SensitiveDataMasker.cs`, `src/Core/Services/DiagnosticPackageService.cs`) and is kept in sync with it.

> **This is not a compliance statement.** SysLedger does not claim to be "KVKK compliant" or "GDPR compliant". Compliance depends on how an organization uses the tool and the reports. This document gives the facts an organization needs for its own assessment.

## 1. Roles

- **The organization (or person) that runs SysLedger** decides which devices are inventoried, where reports are stored and with whom they are shared. In KVKK / GDPR terms it is the data controller for the reports it creates.
- **The SysLedger developer does not receive any data.** The application has no telemetry, no analytics, no crash upload and no account. The developer only sees data that a user deliberately sends (for example an issue with an attached report or diagnostic package).

## 2. Data flow

Everything is read and written **locally**. Report generation makes no network calls. There are exactly two optional network features, both off by default:

| Feature | When | What is sent | Destination |
| --- | --- | --- | --- |
| Update check | Only if *Check for new releases on startup* is enabled in Settings (off by default for new installations since v0.9.5) | One HTTPS `GET` with the user agent `SysLedger-UpdateCheck/1.0`; no device data. The server sees the device's public IP address, as with any web request. | `api.github.com` (latest SysLedger release) |
| Network probe | Only in Advanced mode, with `--net-probe` or the *Local Network Connectivity Probe* setting | One ICMP ping to the default gateway and one TCP connection attempt to the first DNS server on port 53; no payload | The device's own gateway and DNS server |

The preview on the *Reports* page uses Microsoft Edge WebView2. It shows only the local file and has no network: every address is unknown to it, and other files, frames and downloads are blocked.

*Home* and *This Computer* read the memory in use, the free space of the system drive and the time since the last start every few seconds while they are open. These figures are shown and not stored.

## 3. Data collected in a report

Values that Windows does not return are left as `Unverified` / `Unavailable` (or `Doğrulanamadı` in Turkish) instead of being guessed.

**Masked column:** ✅ replaced or partly hidden with `--mask` · ⚠️ only pattern-based masking inside free text · — not masked (technical data)

| Area | Fields | Source | Masked |
| --- | --- | --- | --- |
| Device identity | Computer name | Windows / WMI | ✅ keyed alias `HOST-xxxxxx` in content, file names, HTML `<title>` and `Reports_Index.json` |
| | System serial number, serial verification readings | WMI (BIOS, baseboard, system enclosure) | ✅ partly hidden (e.g. `PF4X9012-DEMO` → `PF********MO`) |
| | System UUID | WMI | ✅ partly hidden |
| | Manufacturer, model, SKU, device type, virtual-machine flag, motherboard, BIOS vendor / version / date | WMI | — |
| Users | Active user, target user (`DOMAIN\user`) | Windows | ✅ `***\***` |
| Organization | Domain / workgroup name (inside join status) | WMI / Windows | ✅ `***` (the Windows default `WORKGROUP` is kept) |
| | Microsoft Entra tenant name | Windows (workplace join) | ✅ `***` |
| | Join type (domain / Entra / hybrid / workplace) | Windows | — |
| Hardware | CPU, RAM total / free, RAM modules (slot, vendor, part number, speed), GPUs (name, driver, VRAM), monitors summary, resolution, battery (status, capacity, cycle count) | WMI / Windows APIs | — |
| | RAM module serials, disk serials, monitor serials | WMI | ✅ partly hidden |
| | GPU PnP device ID | WMI | ✅ instance part hidden (`PCI\VEN_…\****`) |
| Storage | Physical disks (model, bus, size, firmware, health), volumes (drive letter, **volume label**, file system, size) | WMI / Storage APIs | ✅ volume label `***`; the rest is not masked |
| Network | Adapter name / type, MAC address | Windows networking APIs | ✅ MAC `AA:BB:**:**:**:FF`; ⚠️ name: pattern masking plus the identifiers of this device; type not masked |
| | IPv4 / IPv6 addresses, default gateway, DNS servers | Windows networking APIs | ✅ first IPv4 octet / first IPv6 group only (`10.*.*.*`, `fe80:****:****`) |
| | Subnet mask, DHCP flag, link speed, VLAN ID | Windows networking APIs | — |
| Security posture | BitLocker, Secure Boot, TPM, antivirus / Defender, firewall profiles, UAC, Windows license status | WMI / registry / Windows APIs | — |
| Operating system | Edition, version, build, architecture, install date, last boot, uptime, updates (KB list, pending updates, pending reboot reasons) | WMI / registry / Windows Update API | — |
| Installed software (optional, `--software`) | Name, version, publisher, install date, scope, architecture, installer type, category, install location | Registry (uninstall keys) | ⚠️ install locations: pattern masking (`C:\Users\***`, `\\***\***`); in names and publishers only the known names of this computer, its users and the organization are replaced |
| Peripherals | Category, manufacturer, model, connection type, status | WMI / PnP | — except the name of a Bluetooth device, which people choose themselves: ✅ `***` |
| | Peripheral serials, PnP device IDs, container IDs | WMI / PnP | ✅ partly hidden |
| Health (Standard / Advanced) | Disk SMART health, temperatures, critical services, event-log counters, services that stopped unexpectedly, recent important events (source, ID, short message), crash-dump metadata (count, time, size; no dump contents) | WMI / Event Log / file metadata | ⚠️ event messages: pattern masking plus the identifiers above |
| Findings & warnings | Health findings, impact factors, collection warnings | Computed by SysLedger | ⚠️ pattern masking plus the identifiers above |
| Handover panel (optional, typed by the user) | Assigned to, technician name | User input | ✅ `***` |
| | Asset tag | User input | ✅ partly hidden; fully hidden below 8 characters, like all serial numbers |
| | Notes | User input | ⚠️ pattern masking plus the identifiers above |
| | Organization name, department | User input | ✅ `***`; also replaced where the same text appears in notes and diagnostic logs. A department or location that is one everyday word (“Network”) is left in hardware names |
| | Delivery location | User input | ✅ `***`, like the organization name |
| | Recipient title, technician title | User input | ✅ `***` |
| | Physical condition | User input | — not masked (Good / Minor wear / Damaged) |
| Report metadata | App version, language, mode, generation time, administrator flag, output file paths | SysLedger | JSON: local file paths are removed in masked mode |

*Pattern masking* replaces MAC addresses, IPv4 / IPv6 addresses, UUIDs, e-mail addresses, `\\server\share` and `C:\Users\<name>` paths, together with the device's own computer name, domain, tenant, account names (with and without the domain) and serial number when they appear in free text. Built-in names such as `Administrator` or `User` stay readable. A four-part version number can look like an IP address; it is kept only when it is recognizable as a version. It cannot recognize every personal detail that a person types into a note.

## 4. What stays on the device

| Data | Location | Retention |
| --- | --- | --- |
| Reports (HTML, PDF, JSON, CSV, optional DOCX) and the archive index `Reports_Index.json` | `Documents\IT Device Reporting\Reports` or the folder chosen in Settings / `--out` | Until the user deletes them (*Reports* deletes one or several) |
| Shared copies without identifying data (`HOST-*.pdf`) | `Shared` inside the report folder | Created when you switch on *Hide identifying data* in the Share window. They stay until you delete them; the *Reports* page does not list them and does not delete them with the report |
| Copies of damaged files (`Reports_Index.damaged-*.json`, `preferences.json.damaged`) | Report folder; `%LocalAppData%\ITDeviceReporting` | Created only when the original could not be read. They hold the same kind of data as the original, for example computer names. The list copies stay until you delete them; the settings copy is replaced by the next one |
| Preferences and settings | `%LocalAppData%\ITDeviceReporting\preferences.json`, `settings.json` | Until uninstall / manual deletion. `preferences.json` also remembers the last report type and the administrator switch. After a handover form is created, it also keeps the last template file name, technician name and title, organization, delivery location, your own commitment text and inventory export folder; **Clear remembered details** in the handover window removes the handover values. The recipient is never stored there. |
| Copies of the settings from before an update | `%LocalAppData%\ITDeviceReporting\Backups\before-<version>` | Made once per version for a rollback ([docs/ROLLBACK.md](docs/ROLLBACK.md)); the newest three are kept. They hold the same data as the settings. *Clear remembered details* deletes them |
| Result file of an automated run (`--result`) | The path you give | Created only on request. Holds version, time, options, report file names relative to `--out` and the kind of error; no device data. Without `--mask` the file names contain the computer name |
| Handover forms and register (`*.docx`, `*.handover.json`, `handover_records.csv`, `handover_items.csv`) | `Reports\Handover\` inside the report folder | Until the user deletes them. They contain the names and titles typed for the recipient and technician. After a `.handover.json` is deleted, the CSV files drop it the next time a form is created. Forms are never created from masked reports. |
| Handover templates | `%LocalAppData%\ITDeviceReporting\Templates` | Until deleted. A copy of the form you load is stored here; load blank forms, because text already written in a filled form stays in the copy |
| Organization logo for handover forms (`logo.png`) | `%LocalAppData%\ITDeviceReporting\Branding` | Until *Remove Logo* or *Clear remembered details* is used. Redrawn without the metadata of the original picture; never uploaded |
| Inventory export (`sysledger_snipeit_*.csv`, `sysledger_inventory_*.json`) | Folder given with `--out` (default: the source folder), or the folder chosen in Reports → *Export Inventory* | Created only on request (`--export-inventory` or the button); includes the assigned person only from unmasked reports. Uploading it to Snipe-IT or another system is the user's decision. |
| Masking alias key (32 random bytes) | `%LocalAppData%\ITDeviceReporting\mask-alias.key` | Kept so aliases stay stable; never written into a report. Deleting it changes future aliases. |
| Application log | `%LocalAppData%\ITDeviceReporting\logs\` (`app.log` up to 512 KB, `app.events.jsonl` up to 1 MB, 2 rotated copies each) | Rotated by size; user-profile paths, the user name after `\`, tokens and key-value secrets are redacted when written |

**Another account:** when an administrator account runs the program for the person signed in to Windows, reports are saved in the folders of the signed-in person. Settings, logs and the alias key stay in the profile of the account that runs it.

**Synchronized folders:** If the report folder is inside OneDrive, SharePoint or another synchronized folder, reports leave the device through that service. Choose a local folder when this is not intended.

## 5. Sharing reports and diagnostic packages

- Switch on *Hide identifying data* in the Share window, in the options of a report or with `--mask` for any report that leaves the organization, for example a helpdesk ticket or a public issue.
- The Share window sends nothing. It puts the file on the clipboard, saves a copy or opens a mail without a recipient in your mail program. The subject of that mail contains the report name, and with it the computer name unless identifying data is hidden.
- Fields marked "—" above (hardware, software names, security posture, handover physical condition) remain visible in masked reports. Review a masked report before sharing it.
- Share the masked report files, not the whole report folder. `Reports_Index.json` is the program's own list: it holds the full file paths, which can contain a user name, and the real computer names of unmasked reports.
- **Diagnostic package** (`SysLedger_Diagnostic_YYYYMMDD_HHMMSS.zip`, Developer Options): created only when the user exports it. Redaction is on by default. It contains logs, WMI timing, inventory JSON / CSV and a summary. With redaction on, it uses the same `HOST-xxxxxx` alias as masked reports from the same installation, and log / exception text gets the same identifier replacement as report free text. It is never sent anywhere automatically.
- The developer asks for masked reports or redacted diagnostic packages only and does not store them in the public repository.

## 6. Questions

Open an issue at <https://github.com/LordofWisdom/SysLedger/issues>. Do not attach unmasked reports. For security issues see [SECURITY.md](SECURITY.md).
