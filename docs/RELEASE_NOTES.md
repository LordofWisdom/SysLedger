# SysLedger v0.9.6 — Release Notes

**Release Type:** Masking fixes, handover forms and a simpler interface (`Active Development`)  
**Target Platform:** Windows 10 / Windows 11 (`x64`)  
**License:** MIT License  

> **If you share masked reports, please update.** Masked reports made with v0.9.5 or earlier can still contain personal details: an account name written without its domain, e-mail addresses, handover notes, drive labels, network share paths and short serial numbers. Check masked reports you have already shared, and create them again with v0.9.6 if needed.

## Highlights

- **Masking hides more, and damages less.** The gaps above are closed. Job titles on handover records, your organization or user name inside a program name, and the file path in a PDF export error are now hidden too. IP addresses keep only their first part. Times, version numbers and ordinary words are no longer masked by mistake.
- **Handover forms.** Create a one-page A4 handover form from a report, in Turkish or English, for assignment, additional equipment, temporary use and return. Use the built-in form with your logo, or your own Word form. Everything stays on the computer.
- **Handover register.** Each form is also saved as a record and in two CSV files for Excel or Power BI.
- **Inventory export.** Export the newest report of each device as a Snipe-IT CSV or as JSON. Nothing is sent anywhere.
- **New, quieter interface.** The three reports stand side by side with one highlighted action, options are switches that show *On* or *Off*, and colors are easier to read in both themes.
- **A way back.** The settings are copied before this version uses them for the first time. The [rollback guide](https://github.com/LordofWisdom/SysLedger/blob/main/docs/ROLLBACK.md) describes how to return to an earlier version.
- **Better for scripts.** `--result <file.json>` writes what a run without a window did. See the [automation guide](https://github.com/LordofWisdom/SysLedger/blob/main/docs/AUTOMATION.md).
- **Honest about options.** A report made without the installed applications says so.
- **More accurate reports.** The One-Page Summary shows every memory module, and NVMe disks show the serial number printed on the disk when Windows provides it.

## Good to know when you update

- Reports of the same computer can show a different disk serial number than before, for the reason above.
- Masked IP fields appear as changed when you compare a new masked report with an old one.
- Settings and existing reports are kept.

## Safety of Word forms

A Word form from outside is checked before use. Forms with macros, embedded objects, ActiveX controls, DDE or LINK fields, or content loaded from elsewhere are refused with an explanation. If you use a form that was filled earlier, old values next to a known label are replaced; still check it for old names before you use it as a template.

## Distribution Packages

- `SysLedger-v0.9.6-Setup-win-x64.exe` — installer
- `SysLedger-v0.9.6-Portable-win-x64.exe` — single file, no .NET installation needed
- `SysLedger-v0.9.6-Slim-win-x64.zip` — needs the .NET 10 Desktop Runtime (x64)
- `SHA256SUMS.txt` — checksums

**These files are not code-signed.** Windows SmartScreen may warn about an unknown publisher. Compare the SHA-256 value with `SHA256SUMS.txt` before you run a file.

## Verification

- **Passed:** Release build without warnings; 567 / 567 automated tests; no vulnerable packages; silent installation, update from v0.9.5, return to v0.9.5 and removal on a Windows Server test computer; live masked run of the Portable package on Windows 11: 25 real values of the computer searched in PDF, HTML, JSON, CSV and DOCX, no personal or device value left; a handover form created in the program window with demo data.
- **Not tested:** Windows 10; Entra ID-joined devices; printing on paper; screen readers and high contrast; display scaling above 100 %; Intel RST / VMD and several disks; external keyboards, docks and Bluetooth devices on handover forms; LibreOffice.
- The handover form is a practical template, not legal advice. Have it checked before you rely on it.

Full list of changes: [CHANGELOG.md](https://github.com/LordofWisdom/SysLedger/blob/main/CHANGELOG.md). Details of the checks: [docs/TEST_REPORT.md](https://github.com/LordofWisdom/SysLedger/blob/main/docs/TEST_REPORT.md).
