# Rollback Guide

What to do when a version, a release or a change turns out to be wrong. Each case says who acts, how to go back and how to know that it worked.

| What went wrong | Go to |
| --- | --- |
| The new version does not work on a computer | [1. Go back to the earlier version](#1-go-back-to-the-earlier-version) |
| Settings are lost or wrong after an update | [2. Bring settings back](#2-bring-settings-back) |
| Reports are missing from the list or were deleted | [3. Reports and handover records](#3-reports-and-handover-records) |
| A published release is faulty | [4. Withdraw a release](#4-withdraw-a-release) |
| A merged change is faulty | [5. Undo a change in the code](#5-undo-a-change-in-the-code) |
| A secret or personal data was published | [6. Published secrets or personal data](#6-published-secrets-or-personal-data) |

## What makes a rollback safe

- SysLedger only reads the computer. An update changes the program files and nothing else in Windows, so there is no system setting to restore.
- Setup never deletes `%LocalAppData%\ITDeviceReporting` or the reports folder, neither on update nor on removal.
- Before a new version writes the settings for the first time, the program copies them to `%LocalAppData%\ITDeviceReporting\Backups\before-<version>` (from 0.9.6, newest three versions).
- Reports, records and exports carry a schema version. Readers skip fields they do not know.

## 1. Go back to the earlier version

**Installed with Setup**

1. Close SysLedger.
2. Download the earlier `SysLedger-v<version>-Setup-win-x64.exe` and its `.sha256` file from the [releases page](https://github.com/LordofWisdom/SysLedger/releases).
3. Compare the checksum: `Get-FileHash .\SysLedger-v<version>-Setup-win-x64.exe`.
4. Run it. It replaces the newer version; removing that first is not necessary.

**Portable or Slim:** delete the new file or folder and start the earlier one.

**Many computers (Intune, SCCM, GPO):** assign the earlier Setup again with `/VERYSILENT /NORESTART`. The installer has no block against older versions.

*It worked when* the version beside the program name is the earlier one and the list of reports (*Report Center* up to v0.9.6) is the same as before.

## 2. Bring settings back

1. Close SysLedger.
2. Open `%LocalAppData%\ITDeviceReporting\Backups\before-<newer version>`.
3. Copy `preferences.json` and, if it is there, `settings.json` two folders up and replace the files.

If the program could not read its settings, the unreadable file is kept as `preferences.json.damaged`. *Clear remembered details* in the handover window deletes the copies as well.

## 3. Reports and handover records

| Situation | What happens or what to do |
| --- | --- |
| `Reports_Index.json` is missing | The list is rebuilt from the report files at the next start. |
| `Reports_Index.json` is damaged | It is kept as `Reports_Index.damaged-*.json`, and the list is rebuilt. |
| A report was deleted in SysLedger | It is gone; the program has no recycle bin. Restore the files from your own backup of the reports folder, then delete `Reports_Index.json` so that the list is rebuilt. |
| `handover_records.csv` is damaged | The `*.handover.json` file beside each form holds the same record. |

The reports folder is the only place with this data. Include it in your normal backup.

## 4. Withdraw a release

Done by the maintainer. Tags stay: they are the proof of what was published.

1. Edit the release on GitHub: set it to **pre-release** and put a warning with the reason and the recommended version in the first line. For a dangerous fault choose **draft**, which hides the files.
2. Check that the earlier good version is marked **latest**. The optional update check of the program reads that mark, so it stops offering the faulty version.
3. Open an issue that says who is affected and how to go back (link to section 1).
4. Correct the fault and publish it under a **new** version number. A version number is never used twice.

*It worked when* <https://github.com/LordofWisdom/SysLedger/releases/latest> opens the good version.

## 5. Undo a change in the code

History is never rewritten: no force-push and no deleted tag. A change is undone by a new commit.

```powershell
git switch -c revert/<topic> main
git revert --no-edit <first-bad>^..<last-bad>
powershell -ExecutionPolicy Bypass -File build/dev.ps1 check
```

Open a pull request and merge it like any other change. *It worked when* `git diff <last-good> HEAD` is empty, or shows only changes that should stay.

**Not merged yet:** close the pull request. `main` was never touched.

## 6. Published secrets or personal data

1. **Secret:** revoke it at its provider first. Removing it from the repository does not make it safe again.
2. Remove the file or value with a normal commit and withdraw any release that contains it (section 4).
3. Data that stays reachable in the history or in caches needs a request to GitHub Support.
4. Tell the people affected, and follow [PRIVACY.md](../PRIVACY.md) and [SECURITY.md](../SECURITY.md).

## How rollback is tested

- `SettingsBackupTests` cover the copies of the settings on every build.
- The CI job `package-smoke` installs the published version, updates it, goes back and removes it again before a release draft can be created. It runs for version tags and manual runs.
- Results are recorded in [TEST_REPORT.md](TEST_REPORT.md). A check that has not run yet is marked *NOT TESTED* there.
