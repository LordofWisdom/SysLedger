# Automation Guide

For scripts, management tools and AI agents that run SysLedger without a window.

## Create a report

```powershell
$run = Start-Process .\SysLedger.exe -Wait -PassThru -ArgumentList `
  '--silent', '--mode', 'Standard', '--lang', 'en-US', '--out', 'C:\ITReports', '--result', 'C:\ITReports\result.json'
$run.ExitCode
Get-Content C:\ITReports\result.json | ConvertFrom-Json
```

SysLedger is a window program: it prints nothing, and a shell does not wait for it by itself. Use `-Wait`, then read the exit code and the result file.

| Argument | Meaning |
| --- | --- |
| `--silent` | No window, no question. Required for automation. |
| `--mode` | `OnePageSummary`, `Standard` (default) or `Advanced` |
| `--lang` | `en-US` or `tr-TR`. Without it: the language saved for the user, then Turkish |
| `--out <folder>` | Reports folder. Without it: the saved folder, then `Documents\IT Device Reporting\Reports` |
| `--result <file.json>` | Writes what happened. An existing file is replaced only if it is an earlier result |
| `--mask` / `--no-mask` | Mask serial numbers, names, addresses and accounts |
| `--software` / `--no-software` | Include the installed applications |
| `--docx` / `--no-docx` | Also write a Word file (Standard and Advanced) |
| `--net-probe` / `--no-net-probe` | Allow the optional network test. The only option that uses the network |

Without `--silent` the window opens. `--mask`, `--software`, `--docx` and `--net-probe` and their opposites then set the options of that session; the saved settings change only when somebody changes the option in the window. Version 0.9.6 ignores them there: check the masking switch before you create a report.

Every pair falls back to the settings saved for the user. State the ones that matter, so that the result does not depend on the computer.

**Intune, SCCM and scheduled tasks** run the program as Windows itself (`SYSTEM`). The report then names the person at the screen, or the only one signed in with Remote Desktop; between several it names nobody. Always pass `--out`: the default folder would be in the profile of the system account.

## Read the result

| Exit code | Meaning | What to do |
| --- | --- | --- |
| `0` | The files were written | Read the result file |
| `1` | The run failed for another reason | See `app.log` |
| `2` | A path in the arguments cannot be used, for example a source folder that does not exist | Correct the call; repeating it does not help |
| `3` | A folder or file could not be read or written: no permission, disk full, or open in another program | Correct the cause and repeat |

Up to version 0.9.6 every failure was `1`, so test for "not `0`". Values that the computer did not give are no failure: the exit code stays `0` and `WarningCount` counts them.

The result file follows [`run-result.v1.json`](schema/run-result.v1.json):

- `Files` lists format and path relative to `--out`.
- `Elevated: false` means that TPM, BitLocker and drive health could not be read completely. Start the shell as administrator to include them.
- `IgnoredArguments` names arguments that were not understood. The run used the default for them, so treat a non-empty list as a mistake in the call.
- `Error` names the kind of failure. The details are in `%LocalAppData%\ITDeviceReporting\logs\app.log`.

## Read the data

Parse the JSON report, not the PDF or HTML: its fields are described in [`report.v1.json`](schema/report.v1.json) and do not depend on the language. A value of `Unverified`, `Unavailable` or `null` means that the computer did not give it. Report it that way and do not fill it in.

## Export the inventory of many devices

```powershell
.\SysLedger.exe --export-inventory C:\ITReports --format both --out C:\Export --result C:\Export\result.json
```

`--format` is `snipeit`, `json` or `both`. The export reads saved reports only; it does not read the computer. See [HANDOVER_DATA.md](HANDOVER_DATA.md) and [`inventory.v1.json`](schema/inventory.v1.json).

## Share safely

Reports identify a device and its user. Create the report with `--mask` before it goes to a ticket, a chat or an AI service. Masking covers the fields listed in [PRIVACY.md](../PRIVACY.md); look through the report once before you share it.
