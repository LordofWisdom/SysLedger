# Test & Verification Report — SysLedger v0.9.7

**Date:** 2026-12-30 (v0.9.7, sections 0i to 0n) · 2026-12-27 (v0.9.6) · 2026-12-20 (v0.9.5) · earlier sections: 2026-12-16 / 2026-12-19 (v0.9.4)  
**Verification Environment:** Windows 11 (`x64`), `.NET 10 SDK` (`10.0.405`), xUnit `2.9.3`  
**Core Reporting Rule:** Only checks actually executed on the stated version are marked **PASSED**. Any environment or scenario not physically executed is explicitly labeled **NOT TESTED**.

---

## 0n. `v0.9.7` Release Preparation

**Date:** 2026-12-30 · Windows 11 (`x64`), `.NET 10 SDK` · branch `feature/ledger-design` · standard user. Sections 0i to 0m describe the changes that are part of this version.

| Check | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Build, tests, vulnerable packages** | `build/dev.ps1 check` | **PASSED** | 0 Warnings; **966 / 966** (871 and 95); no vulnerable packages |
| **Examples and screenshots** | Written again by the program with synthetic data | **PASSED** | Every picture was looked at; only `CORP-LT-07`, `CORP-LT-11` and `CORP-DT-12` appear |
| **Web page** | `build/site.ps1`, both languages in a browser | **PASSED** | All files that the pages name are there |
| **Packages built by CI, setup, update from `v0.9.6`, return to it and removal** | `package-smoke` job of the tag `v0.9.7` | see the workflow run | The release is published only after this job has passed |
| **Everything that sections 0i to 0m list as not tested** | — | **NOT TESTED** | Unchanged |

## 0m. New Window, Company Networks and the Preview (`v0.9.7`)

**Date:** 2026-12-29 · Windows 11 (`x64`), `.NET 10 SDK` · branch `feature/ledger-design` · standard user, one laptop with a local account. The program was started as a Debug build with its own settings and driven by UI Automation, outside the screen.

| Check | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Build, tests, vulnerable packages** | `build/dev.ps1 check` | **PASSED** | 0 Warnings; **966 / 966** (871 and 95); no vulnerable packages. New project: `ITDeviceReporting.App.Tests` |
| **All pages and windows** | Tests and pictures with synthetic data: Turkish and English, light, dark and simulated contrast theme, wide, medium and 660 px | **PASSED** | Colors listed in `ThemeContrastTests` reach 4.5 : 1 for text and 3 : 1 for outlines and focus |
| **Create, cancel, open the result** | Real reports | **PASSED** | Standard in about 12 s, Advanced in 20 to 24 s; a cancelled report leaves no files |
| **Reports page, share window, handover window, comparison, settings, about** | Real program, both languages and themes, PDF and web page preview | **PASSED** | Windows opened and closed, normal exit |
| **Reports are the same as before** | Masked Advanced (tr-TR), One-Page and Standard (en-US) reports of one laptop with `598e929` and with this branch | **PASSED** | HTML, CSV, Word and JSON have the same lines; only measured values such as time, temperature and free memory differ. PDFs have the same pages (8 and 1) and layout. No computer name in the masked files |
| **Hostile report folder** | `HostileFolderTests`: list entries that point outside, damaged list and reports, strange names and dates | **PASSED** | Nothing outside the folder is opened, shown or deleted |
| **Preview without network** | HTML page in the report folder that tries images, frames, fetch, WebSocket, event stream, beacon and WebRTC against a local listener | **PASSED (after fix)** | 13 contacts before, 0 after. The same gap is in `v0.9.6` |
| **Preview: files on a server and proxies** | Pages that load pictures, styles, scripts, media, frames and links from `file://` addresses of an unused server; pages behind a proxy on the same computer. Counted: connection attempts | **PASSED** | 0 attempts. The same browser without the filter tried the server in every poll, and without the start options it contacted the proxy 5 times, so the counting works |
| **Independent review of the new code** | Source code of the start, network folders, preview and window read by a second AI model (Google Gemini) in two parts, 24 claims; the ones that seemed right were tested here | **PASSED (after fix)** | 10 new test cases failed before the fixes: links in the report folder, renamed result, marked reports during a run, closed Share window, server that is gone. Its claims that the preview reaches servers and proxies were wrong. Accepted as they are: a report whose file is in use keeps its entry although other files of it are gone, and marks of reports hidden by a search are kept |
| **Folder on a server that does not answer, drive letters, closed WMI, run as `SYSTEM`** | `NetworkFolderTests`, `CompanyNetworkTests` with prepared answers | **PASSED** | The rules were tested, not a real server, domain or management tool |
| **Finished packages** | Built from `2f60290` with `build/publish.ps1`; `build/dev.ps1 smoke`; Portable package in its window | **PASSED** | Portable and Slim write masked reports with exit code 0. The window appears after about 1 s, all three pages open, normal exit, saved settings unchanged. The setup was built and not started |
| **Diagnostic package of a Windows 10 22H2 desktop joined to Entra ID** | 2026-12-30, test build of this branch, started as administrator by the signed-in user (ENV-12); read locally, not stored in the repository | **PASSED (after fix)** | Five reports without an error or a collection warning, Advanced in 6 s; join state, 64-bit programs and network card (one, no filter interfaces) correct; no name, address, UUID or full serial number in the masked files. The person who tested found the package in the folder of the signed-in user. It showed that wear and temperature of drives were never read |
| **Wear, temperature and errors of drives after the fix** | Rules with prepared values; the way from the drive to its counters on one Windows 11 laptop as standard user | **PARTLY** | Windows gives the values to administrators only, so real values are **NOT TESTED** |
| **Active Directory and hybrid devices, Windows 11 with Entra ID, another administrator account, Intune / SCCM** | — | **NOT TESTED** | ENV-02 to ENV-05, ENV-11, ENV-13 and ENV-14 in [TESTING_ENTERPRISE_SCENARIOS.md](TESTING_ENTERPRISE_SCENARIOS.md) |
| **Mouse, screen reader, real contrast theme, scaling above 100 %, Windows 10 except for the package above** | — | **NOT TESTED** | |
| **Mail, save dialog, copy buttons, printing, setup with `/ALLUSERS`** | — | **NOT TESTED** | Not opened, so that the clipboard and the programs of the person at the computer stay untouched |

## 0l. Reports for the Signed-In User, Faster Reports and Sharing (`v0.9.7`)

**Date:** 2026-12-29 · Windows 11 (`x64`), `.NET 10 SDK` · branch `feature/session-user-quick-report` · standard user

| Check | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Build, tests, vulnerable packages** | `build/dev.ps1 check` | **PASSED** | 0 Warnings; **844 / 844**; no vulnerable packages. New: `ReportFolderRulesTests`, `FieldTestFindingsTests`, `MaskedReportCopyTests` |
| **Two diagnostic packages of Entra ID devices** | Read locally, not stored in the repository | **PASSED (after fix)** | Showed reports in the administrator's profile, 64-bit programs listed as 32-bit, missing drive states and driver versions, a computer without TPM shown as unread, and programs under *Other* |
| **Signed-in user and that user's folders** | Live query on one laptop with a single account | **PASSED** | Same folders as Windows reports; an unknown account gives no folder instead of a guess |
| **Start, progress and result screens** | Debug build with its own settings: Standard, Advanced and One-Page report; Turkish and English, light and dark, 1186 px and 660 px wide | **PASSED (after fix)** | Advanced report in about 23 s. Corrected on the way: a tile that showed zero warnings, a line break inside *Ctrl+V*, two names for the same list in English |
| **Share: copy the report** | Clipboard read by another program | **PASSED** | One existing PDF on the clipboard |
| **Share without identifying data** | Unmasked Advanced report, then the masked copy; 29 values of the computer searched in the text of the PDF | **PASSED** | No computer name, user, serial number, address or UUID; the original file unchanged |
| **Another administrator account, Entra ID or domain computer after the change** | — | **NOT TESTED** | Needs a second account and such a computer; see ENV-11 and ENV-12 in [TESTING_ENTERPRISE_SCENARIOS.md](TESTING_ENTERPRISE_SCENARIOS.md) |
| **Share: mail, save dialog, show in folder** | — | **NOT TESTED** | The address of the mail is covered by a test; the programs of Windows were not opened |

## 0k. Program Categories and Footer (`v0.9.7`)

**Date:** 2026-12-27 · Windows 11 (`x64`, region en-US), `.NET 10 SDK` · branch `fix/turkish-report-labels` · standard user

| Check | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Build, tests, vulnerable packages** | `build/dev.ps1 check` | **PASSED** | 0 Warnings; **774 / 774**; no vulnerable packages. New: `SoftwareCategoryTextTests` |
| **Turkish category names** | Masked Turkish Advanced report of one laptop with HTML, PDF, Word, CSV and JSON | **PASSED (after fix)** | No English category in HTML, Word and CSV; one page of the program list in the PDF was viewed; JSON keeps the English values |
| **Filters of the HTML report** | Stored Turkish report in a Chromium browser: category button, list, filter tag | **PASSED** | 3, 8 and 2 of 8 programs; the tag shows the Turkish name |
| **Visual C++ Redistributable packages** | Tests; the same laptop | **PASSED (after fix)** | They were listed under *Database* |
| **Program windows with the new footer text** | — | **NOT TESTED** | Only the text changed; the windows were not opened. |

## 0j. Open Items Before the Next Version (`v0.9.7`)

**Date:** 2026-12-27 · Windows 11 (`x64`, region en-US), `.NET 10 SDK` · branch `sprint-10/finish-open-items` · standard user

| Check | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Build, tests, vulnerable packages** | `build/dev.ps1 check` | **PASSED** | 0 Warnings; **764 / 764**; no vulnerable packages. New: `Sprint10ConsistencyTests` |
| **Numbers in the language of the report** | HTML and CSV created under five Windows regions by a test; masked Turkish and English reports of one laptop | **PASSED (after fix)** | Without the fix four of the new tests fail. In the live HTML reports all 15 decimal values had a comma in Turkish and a point in English. |
| **Exit codes** | Debug build: result file with a wrong ending, missing source folder, folder without permission, two normal runs | **PASSED** | 2, 2, 3, 0, 0; the saved settings were unchanged |
| **Printed HTML report with 120 programs** | Synthetic Turkish report, printed to PDF with Microsoft Edge, pages viewed | **PASSED (after fix)** | Three columns were missing at the right edge; all eight fit now |
| **Processor load** | `CpuLoadRules` with synthetic values; one live run | **PASSED** | The live run got a value at the first attempt, so the second one ran in tests only |
| **Printing on paper, setup with `/ALLUSERS`, several processors, a Windows with another region** | — | **NOT TESTED** | Regions were set inside the tests, not in Windows. |

## 0i. Reading Rules and Start Options (`v0.9.7`)

**Date:** 2026-12-27 · Windows 11 (`x64`), `.NET 10 SDK` · `main` at `fbca235`, and the correction of the start options after it · standard user. The changes are listed under `[0.9.7]` in [CHANGELOG.md](../CHANGELOG.md).

| Check | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Build, tests, vulnerable packages** | `build/dev.ps1 check`; the same steps in CI ([52126864046](https://github.com/LordofWisdom/SysLedger/actions/runs/52126864046)) | **PASSED** | 0 Warnings; **729 / 729** (717 / 717 in CI at `fbca235`); no vulnerable packages. New: `GoldenReportTests`, `Sprint08ReadingRulesTests`, `Sprint09ReadingRulesTests`, `SessionOptionTests`. |
| **Faults in reading BitLocker, drives, network adapters, programs and the join state** | Code review, then tests with synthetic values | **PASSED (after fix)** | None of these faults was seen on a real computer. |
| **Same values as before on a normal computer** | Masked Advanced report on one Windows 11 laptop with the code before and after the reading rules were changed | **PASSED** | BitLocker, drive, findings, 115 programs, network adapters and security fields are equal. In one run Windows gave no processor load, so the score was 81 instead of 83; it was read again in the next two runs (see [KNOWN_LIMITATIONS.md](KNOWN_LIMITATIONS.md)). |
| **Portable package without a window** | Masked run | **PASSED** | Exit code 0; PDF, HTML, JSON and CSV written; settings unchanged. |
| **Portable package in its window** | Dark theme, tr-TR: administrator question → *Continue as Standard*, masked Advanced report, result screen, Report Center with PDF and HTML preview (WebView2 1.0.4443.33), zoom, light theme, switch to English | **PASSED** | Report in 21 s without collection warnings; no error in the log; computer name and profile path not in HTML, CSV or JSON. The settings were restored byte for byte. |
| **Report options when the window is opened** | `SysLedger.exe --mask --no-software` without `--silent`: `SessionOptionTests`, then a Debug build with its own settings folder, driven by UI Automation | **PASSED (after fix)** | Found with the Portable package of `fbca235`: the options had no effect, so a report could be unmasked although `--mask` was given. Now the switches show them, the report was masked and without programs, and the saved settings kept their values when another option was changed. |
| **Search in Report Center, scrolling inside the preview** | — | **NOT TESTED** | Not possible with the automation used. |
| **New messages after the Windows administrator prompt, elevated run** | — | **NOT TESTED** | The prompt can be answered only by a person. |
| **Mobile broadband card, domain or Entra ID joined computer, unreadable registry keys, a failing drive or one with a Windows warning, several drives** | — | **NOT TESTED** | Synthetic values only; no such computer was available. |

## 0h. Interface, Automation and Rollback (`v0.9.6`)

**Date:** 2026-12-27 · Windows 11 (`x64`), `.NET 10 SDK` · branch `feature/experience-and-readiness` · standard user

| Check | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Build, tests, vulnerable packages** | `build/dev.ps1 check` | **PASSED** | 0 Warnings; **568 / 568**; no vulnerable packages. New: `InterfaceRulesTests`, `RunResultTests`, `SettingsBackupTests`, `WebPageTests`. |
| **Finished packages** | `build/package-smoke.ps1` on the Portable and Slim packages | **PASSED (after fix)** | Checksums, exit code, result file, four formats. The first run reported the author credit in the HTML footer as a name of the computer's user; the script now leaves out exactly that line. |
| **Live masked run** | Portable package, `--mode Advanced --mask --software --docx`, tr-TR; 25 real values of the computer searched in PDF text, HTML, JSON, CSV and DOCX | **PASSED** | No personal or device value found. The only match was the author credit in the HTML footer. |
| **Real start of the Portable package** | Window opened and closed; settings compared before and after | **PASSED** | The two settings files were copied to `Backups\before-0.9.6` unchanged. The settings of the computer were restored byte for byte afterwards. |
| **Command line** | Report, inventory export, mistyped mode, missing source folder, wrong result file name | **PASSED** | Exit codes and result file as described in [AUTOMATION.md](AUTOMATION.md). |
| **Screens after the redesign** | Program windows with demo data: home (light, dark, 680 and 980 px), Report Center (light, dark, narrow), selection, comparison, handover form, settings, about, language, administrator question, delete question, progress, result | **PASSED (after fix)** | Viewed one by one; not every screen in every combination. Found and fixed: the preview covered the footer in a narrow window, and *Select all* did nothing when changed through UI Automation. |
| **Web page** | English and Turkish in headless Edge, light and dark, 1280, 500 and 320 px | **PASSED** | No horizontal scrolling, no missing picture, no console message. Not published. |
| **Secrets and real data in the repository** | Changes since `main` searched for keys and addresses, all tracked files for 11 real values of the computer | **PASSED** | None. |
| **Setup: installation, update from v0.9.5, rollback, removal** | CI job `package-smoke`, manual run [52100119965](https://github.com/LordofWisdom/SysLedger/actions/runs/52100119965) on `windows-2025-vs2026` (Windows Server) | **PASSED (after fix)** | Silent installation for the current user. The settings file stayed unchanged by update and rollback and was still there after removal; each installed version wrote a masked report. The first run stopped because the check counted the folder paths in `Reports_Index.json` as a leak; reports and file names had none. The windows of Setup were not clicked through. |
| **`pages.yml`** | — | **NOT TESTED** | Needs GitHub Pages to be enabled. |
| **Screen reader, high contrast, display scaling above 100 %, Windows 10, printing, elevated run** | — | **NOT TESTED** | |

## 0g. `v0.9.6` Release Preparation

**Date:** 2026-12-26 · Windows 11 (`x64`), `.NET 10 SDK` · branch `release/v0.9.6` · standard user. Sections 0a to 0f describe the changes that are part of this version.

| Check | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Clean Build (`-warnaserror`)** | `dotnet build -c Release` | **PASSED** | 0 Warnings, 0 Errors. |
| **Automated xUnit Test Suite** | `dotnet test -c Release` | **PASSED** | **501 / 501**, including the new `HandoverReleaseReviewTests` (15 cases) `InstalledSoftwareNoticeTests` (10 cases) and `HandoverIndependentReviewTests` (19 cases). |
| **New tests fail without the fixes** | 14 of the 15 cases run on the previous commit | **PASSED** | 13 failed; the other one guards behavior that must not change. The fifteenth case tests a method that did not exist before. |
| **Vulnerable packages** | `dotnet list package --vulnerable --include-transitive` | **PASSED** | None. |
| **Packaging** | `publish.ps1 -OutputRoot <temp>` | **PASSED** | Setup, Portable and Slim packages named `v0.9.6`, with checksums. Only the Portable program was started. |
| **Live masked run** | Portable package, `--mode Advanced --silent --mask --software --docx`; 27 real values of the computer searched in PDF text, HTML, JSON, CSV and DOCX | **PASSED** | No personal or device value found. Two matches were checked and are not leaks: the author credit in the HTML footer, and a drive label that is also the name of an installed program (the label field itself is masked). |
| **Handover form in the program window** | Portable program with demo reports, driven by UI Automation | **PASSED** | Form, record and both CSV files created; fields locked afterwards; the window reports the file name. |
| **Installed applications option off** | `InstalledSoftwareNoticeTests`; masked live runs of all three report types with `--no-software`, PDF pages viewed; Standard run of the Portable package with `--software` | **PASSED (after fix)** | 8 of 10 cases failed before the change. Off: PDF, HTML and CSV (and DOCX for Standard and Advanced) state it, and the One-Page Summary stays on one page. On: 115 applications listed, no notice. |
| **Option buttons** | Program window driven by UI Automation, both languages | **PASSED** | The text changes between On and Off with the state. |
| **Screenshots** | Program windows captured with demo data | **PASSED** | Viewed one by one. User settings, logo and templates restored byte for byte. |
| **Independent review of the archive, register and Word form code** (2026-12-27) | Source code read by a second AI model (Google Gemini) in five parts; every claim checked here with synthetic values | **PASSED (after fix)** | `HandoverIndependentReviewTests`: 15 of the first 17 cases failed before the fixes, the other 2 guard behavior that must not change. No defect was reported in the record and CSV code. Whether Word really runs or loads the refused constructions was not tried; they are refused as a precaution. |
| **Automatic tagging with a real, filled Word form** | — | **NOT TESTED** | Synthetic documents only. |
| **Setup package: installation, update from v0.9.5, removal; Slim package** | — | **NOT TESTED** | Tested later, see 0h. |
| **Printing on paper, Windows 10, Entra ID-joined devices, display scaling above 100 %, screen reader, LibreOffice** | — | **NOT TESTED** | |

## 0f. Unreleased Changes (Sprint-07, after `v0.9.5`)

**Date:** 2026-12-24 to 2026-12-26 · Windows 11 (`x64`), `.NET 10 SDK` · branches `sprint-06/standard-handover-form` and `review/handover-archive` · standard user

| Check | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Clean Build (`-warnaserror`)** | `dotnet build SysLedger.sln` Debug and Release | **PASSED** | 0 Warnings, 0 Errors. |
| **Automated xUnit Test Suite** | `dotnet test` (Debug and Release) | **PASSED** | **457 / 457** (432 / 432 before the archive and handover review), including the new `MaskingFieldInventoryTests` (5 cases), `HandoverArchiveReviewTests` (20 cases), `Sprint07HardeningTests` (24 cases), `ThemeContrastTests` (4 cases), `Sprint07MaskingGapTests` (41 cases), `Sprint07OnePageMemoryTests` (8 cases) and `Sprint07DiskSerialTests` (12 cases). |
| **New tests fail without the fixes** | `Sprint07HardeningTests` run on the old code | **PASSED** | 22 of 24 cases failed before the fixes; the other 2 guard behavior that must not change. |
| **Every text field of a report** | `MaskingFieldInventoryTests`: a synthetic secret in each field, then masking | **PASSED (after fix)** | 4 of 5 cases failed before the fixes; the fifth checks that an unmasked report keeps the error text. |
| **Masked run of every published version** | v0.9.0, v0.9.2, v0.9.3, v0.9.4 and v0.9.5 built from their tags, plus the current code; Advanced mode with `--mask`; output compared with the real values of the same computer (counts only) | **PASSED (current code)** | v0.9.0 and v0.9.2 still show the serial number, IP and MAC addresses, tenant and computer name (v0.9.1 has the same masking code); v0.9.3 and v0.9.4 the tenant and computer name; v0.9.5 the drive label and a monitor identifier. In the current code no value is left in the report files; `Reports_Index.json` holds local file paths (see `PRIVACY.md`). |
| **Independent masking review** | `SensitiveDataMasker.cs` read by a second AI model (Google Gemini); every claim checked here with synthetic values | **PASSED (after fix)** | `Sprint07MaskingGapTests`: 31 of 41 cases failed before the fixes. |
| **Live masked CLI run** | Release single-file build, `--mode Standard --lang tr-TR --silent --mask --software --no-docx`, standard user | **PASSED** | Exit code 0. 23 real values of the computer (names, serial numbers, UUID, MAC, IP, gateway) searched in JSON, CSV and HTML: none left (the PDF was searched as raw bytes only, so its compressed page text is not covered). The only match was the author credit in the footer. No time or BIOS / driver version was damaged. |
| **Memory modules in the One-Page Summary** | A laptop with 2 × 32 GB; `Sprint07OnePageMemoryTests`; live masked One-Page run on the same laptop, PDF viewed | **PASSED (after fix)** | The first 4 cases were run on the old code: 3 failed, 1 guards behavior that must not change. The PDF row now reads `2 × 32 GB DDR5 …` in full. A Standard PDF of the same laptop (5 pages, first 2 viewed) contains no shortened text. |
| **PDF page text of a masked report** | Same live run; text extracted with `pdftotext`, 18 real values of the computer searched | **PASSED** | None found. One-Page Summary only. |
| **NVMe disk serial number** | `Sprint07DiskSerialTests`; the Windows field compared with the number read from the disk itself (NVMe *Identify Controller*) on one laptop | **PASSED (after fix)** | 3 of 12 cases failed before the fix, the other 9 guard the fallback. Both numbers are equal. The field is not documented by Microsoft. |
| **NVMe disk serial number on other disk makers, several disks, Intel RST / VMD and Windows 10** | — | **NOT TESTED** | Only one disk was available. |
| **Review of the archive, register and Word form code** | Code read again; every suspected fault tested with synthetic values before anything was changed (`HandoverArchiveReviewTests`) | **PASSED (after fix)** | First version of the tests on the old code: 17 of 18 cases failed. 16 were real faults and are fixed. One suspicion was wrong: a ZIP entry with a forged size is never unpacked beyond the declared size (measured), so that case now guards this behavior. 2 cases were added with the fixes. |
| **Stricter template check against real Word files** | Copies of the 42 Word templates installed with Microsoft Office, some with page number, table of contents and conditional fields | **PASSED** | None refused. |
| **These fixes in the running program** | — | **NOT TESTED** | Automated tests only; the window was not opened again after them. |
| **Independent review of the archive, register and Word form code** | — | **NOT TESTED** | The request limit of the service was reached. |
| **Vulnerable packages** | `dotnet list package --vulnerable --include-transitive` | **PASSED** | None. |
| **Real program run** | Debug build with a temporary archive, driven by UI Automation | **PASSED** | Preview loaded; search and *Clear search*; delete dialog opened with the focus on *Cancel*, cancelling kept 4 reports, deleting left 3; a Standard report was created in 14 s; the administrator question did not come back after “do not ask again”; exit code 0. This run was before the focus ring was added. |
| **Screens in both themes and languages** | Program windows rendered off-screen with synthetic data: home, first start, handover panel, progress, result, Report Center, comparison, settings, language, about, inventory export, dialogs, menu; 1200 px and 660 px | **PASSED** | Viewed one by one; not every screen in every combination. |
| **Keyboard focus** | Home screen in the dark theme, focus moved element by element | **PASSED** | All 18 elements reached in order; ring viewed on the tabs, an option and a list entry. |
| **Preferences unchanged** | MD5 of `preferences.json` before and after | **PASSED** | Byte-identical. |
| **Report Center and handover window, real window** | Debug build with a temporary archive, two synthetic reports and a damaged `Reports_Index.json`; driven by UI Automation and window messages, en-US, dark theme | **PASSED (after fix)** | List rebuilt with 2 reports; F2 opened the rename window; Delete asked first and closing the question kept the files; a missing recipient was reported and no form was written; logo chosen through the Windows file dialog, stored and its white margin cut (300 × 100 to 180 × 50); form and register files created; exit code 0. Found and fixed: the fields could still be changed after the form had been created. |
| **Form created in that run, in Word** | Opened read-only in Microsoft Word and exported to PDF | **PASSED** | One page; recipient, serial number and reference checked in the first part of the page text. Not printed on paper. |
| **Settings, logo and template files restored** | Byte comparison with a copy made before the run | **PASSED** | Identical. |
| **Enter and double click in the list of the running program** | — | **NOT TESTED** | Code reviewed only. |
| **Screen reader, high contrast, display scaling above 100 %** | — | **NOT TESTED** | |
| **Elevated run** | — | **NOT TESTED** | The administrator prompt was not accepted. |
| **File dialogs other than the logo one, a real mouse in the handover window, printing on paper, LibreOffice** | — | **NOT TESTED** | |

## 0e. Unreleased Changes (Sprint-06, after `v0.9.5`)

**Date:** 2026-12-24 · Windows 11 (`x64`), `.NET 10 SDK`, Microsoft Word (desktop) · branch `sprint-06/standard-handover-form` · all form data synthetic

| Check | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Clean Build (`-warnaserror`)** | `dotnet build SysLedger.sln` Debug and Release | **PASSED** | 0 Warnings, 0 Errors. |
| **Automated xUnit Test Suite** | `dotnet test` (Debug and Release) | **PASSED** | **343 / 343**, including the new `Sprint06StandardFormTests` and `Sprint06DeviceDetailTests`. |
| **Standard form in Word** | 6 form types × 2 languages with 7 items, one form without a logo and one 34-item list, opened in Word and exported to PDF; 5 of the first PDFs viewed (final version: party cards swapped, row height and spacing changed; page counts checked again, not viewed again in Word) | **PASSED** | Every 7-item form fits on one A4 page; 34 items continue on a second page with the signatures kept together; no compatibility mode. |
| **Device details and connected equipment, real computer** | Collectors run on one Windows 11 laptop; handover window opened off-screen with a live scan in tr-TR / en-US, light / dark | **PASSED** | Disk written with size, shape, maker and model; memory with 2 modules; external monitor and USB mouse found in about 1.5 s; built-in keyboard, touchpad, USB disk, camera and printers left out; *Scan Again* kept an unticked line. |
| **External keyboard, dock, Bluetooth and wireless-receiver devices** | Unit tests only | **NOT TESTED** | No such device was connected. |
| **Recognition of untagged forms** | 21 blank real-world Turkish Word forms, in `%TEMP%` only, deleted afterwards | **PASSED** | Fields recognized in all 21 (9–14 per form) and every result is a valid template. 4 were filled with synthetic data and opened in Word: 3 stayed on one page, one condition report with 4 items grew from 1 to 2 pages because of its narrow name column. |
| **Handover window** | Real window rendered off-screen: tr-TR and en-US, light and dark, 1240 × 860 and 640 × 700 | **PASSED** | Layout readable in all combinations; preview hidden in the narrow window. |
| **Handover window, full flow** | Window handlers called with synthetic data | **PASSED** | Missing recipient and unusable logo reported; logo, own commitment text and details remembered; form created with its register record; untagged form imported and used for a return linked to the open handover; *Clear remembered details* removed everything. |
| **Preferences restored** | SHA-256 of `preferences.json` / `settings.json` before and after | **PASSED** | Byte-identical; test-created `Templates` and `Branding` folders removed. |
| **Report mode cards, real window** | Single-file Release build started on the desktop, tr-TR, dark theme, home screen viewed | **PASSED** | Card text sharp and readable. The view showed that the hovered main button was too light in the dark theme; its colors were changed afterwards and that change was not viewed again. |
| **File dialogs for logo and form, mouse and keyboard use** | — | **NOT TESTED** | The code behind the dialogs was run directly; the dialogs themselves were not used. |
| **Screen reader, high contrast, display scaling above 100 %** | — | **NOT TESTED** | |
| **Generated `.docx` in LibreOffice or other Word versions** | — | **NOT TESTED** | Only the installed Microsoft Word was used. |
| **Legal review of the commitment clauses** | — | **NOT TESTED** | The clauses are a general starting point; no lawyer has reviewed them. |

## 0d. Unreleased Changes (Sprint-05, after `v0.9.5`)

**Date:** 2026-12-21 · Windows 11 (`x64`), `.NET 10 SDK`, Microsoft Word (desktop) · branch `sprint-05/handover-ui` · standard user (administrator prompt declined) · all data synthetic

| Check | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Clean Build (`-warnaserror`)** | `dotnet build SysLedger.sln -c Debug -warnaserror` and `-c Release` | **PASSED** | 0 Warnings, 0 Errors. |
| **Automated xUnit Test Suite** | `dotnet test` (Debug and Release) | **PASSED** | **297 / 297** (278 existing + 19 new in `Sprint05HandoverUiTests`). |
| **Form rules (SL-041b)** | Unit tests | **PASSED** | Masked reports and reports without JSON are refused with a reason; report values win over remembered ones and the recipient is never taken from preferences; missing recipient, template, items, temporary end date (or one before the form date) and return reason are reported; return candidates are the open handovers of the same form number, newest first; excluded detected items are left out and item conditions kept. |
| **Sample template** | Unit tests (tr-TR and en-US) plus the generated file opened in Word and exported to PDF | **PASSED** | Passes template validation with every common tag; each save creates a new file; filled result opened in Word without a repair prompt, 1 page, 3 tables, items row repeated. |
| **Inventory export of selected reports (SL-042)** | Unit test plus GUI | **PASSED** | Newest report per device; GUI export of 3 synthetic reports wrote the Snipe-IT CSV and JSON to the chosen folder, no `***` in either file, masked report without serial, company or person. |
| **GUI handover screen, dark theme, tr-TR** | Debug build, synthetic archive in `%TEMP%` | **PASSED** | *Handover Form* and *Export Inventory* buttons shown; button disabled with a reason for a masked report; sample template created and selected; fields prefilled from the report; detected items listed with tick boxes; manual item added; form created and the Open Form / Open Folder buttons shown; record and both CSV files correct (2 detected + 1 manual item); invalid date and empty recipient shown as errors; second opening prefilled the remembered template and delivery location only. |
| **GUI handover screen, light theme, en-US** | Same build, window opened and viewed | **PASSED** | Labels in English, date format `M/d/yyyy`, layout readable. Form not created in this run. |
| **Preferences restored** | `preferences.json` / `settings.json` SHA-256 before and after | **PASSED** | Byte-identical after the GUI runs; the test-created `Templates` folder and temporary data were deleted. |
| **Return / temporary form types in the GUI** | — | **NOT TESTED** | The drop-down could not be driven by the automation used; the rules behind them are covered by unit tests only. |
| **Template import through the file dialog** | — | **NOT TESTED** | Validation and import are covered by unit tests; the dialog itself was not used. |
| **Narrow window / high DPI layout of the new window** | — | **NOT TESTED** | Only the default window size at 100 % scaling was viewed. |
| **Generated `.docx` in LibreOffice or other Word versions** | — | **NOT TESTED** | Only the installed Microsoft Word was used. |
| **Import into a real Snipe-IT instance** | — | **NOT TESTED** | No instance was used. |

## 0c. Unreleased Changes (Sprint-04, after `v0.9.5`)

**Date:** 2026-12-21 · Windows 11 (`x64`), `.NET 10 SDK`, Microsoft Word (desktop) · branch `sprint-04/handover-engine` · all data synthetic

| Check | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Clean Build (`-warnaserror`)** | `dotnet build SysLedger.sln -c Debug -warnaserror` and `-c Release` | **PASSED** | 0 Warnings, 0 Errors. |
| **Automated xUnit Test Suite** | `dotnet test` (Debug and Release) | **PASSED** | **278 / 278** (234 existing + 44 new in `Sprint04HandoverTests` and `SchemaContractTests`). |
| **Vulnerable Packages** | `dotnet list SysLedger.sln package --vulnerable --include-transitive` | **PASSED** | No vulnerable packages in all 7 projects. |
| **Template validation (SL-041a)** | Unit tests | **PASSED** | Unknown and malformed tags, item tags outside the `{{#Items}}` row, macro-enabled / foreign / broken files and DTD content are rejected; tags match case-insensitively and with Turkish `İ`/`ı`. |
| **Template filling (SL-041a)** | Unit tests | **PASSED** | Tags split across Word runs are replaced; run formatting is kept; the item row repeats and the table keeps its row count; values are XML-safe; an unverified serial becomes `Doğrulanamadı`; masked reports are refused. |
| **Real Word template, end to end** | Copy of a real blank handover form, tags added in Word, filled with synthetic data, opened in Word and exported to PDF (in `%TEMP%`, deleted afterwards) | **PASSED** | Word opened the result without a repair prompt; 1 page, same table row count as the template, logo and layout intact, 5 items listed. This run found that Word's all-caps replace writes tags such as `{{DELİVERYLOCATİON}}`; matching was made case- and `İ`-insensitive and unknown tags are now reported. |
| **Handover register (SL-043)** | Unit tests | **PASSED** | `.handover.json` is written once (`CreateNew`); both CSV files are rebuilt from the records, are byte-identical under `tr-TR` and `en-US`, start with a UTF-8 BOM, use stable English codes, skip a damaged record and neutralize formula prefixes. |
| **JSON schemas (SL-023)** | `SchemaContractTests` | **PASSED** | The example report, a handover record and an inventory export validate against `report.v1`, `handover-record.v1` and `inventory.v1`; a broken document fails. |
| **Offline inventory export (SL-042), CLI** | `SysLedger.exe --export-inventory <temp> --out <temp> --format both` on synthetic reports | **PASSED** | Exit code 0; Snipe-IT CSV and inventory JSON written; a junk JSON file was skipped. `preferences.json` and `settings.json` were byte-identical before and after. Masked reports export without a person and without `***`. |
| **One-Page storage card label (SL-039)** | Unit tests plus a Turkish One-Page PDF of the example report, viewed | **PASSED** | Label reads `Fiziksel Diskler` in full; the report stays on one page. |
| **GUI handover screen** | — | **NOT TESTED** | Not built in Sprint-04; see section 0d. |
| **Generated `.docx` in LibreOffice or other Word versions** | — | **NOT TESTED** | Only the installed Microsoft Word was used. |
| **Import into a real Snipe-IT instance** | — | **NOT TESTED** | Column names follow Snipe-IT's importer documentation; no instance was used. |
| **Power BI / Excel import of the register CSV** | — | **NOT TESTED** | Format checked by tests only. |

## 0b. Unreleased Changes (Sprint-03, after `v0.9.5`)

**Date:** 2026-12-21 · Windows 11 (`x64`), `.NET 10 SDK`, Inno Setup 6 · branch `sprint-03/ci-release-signing`

| Check | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Clean Release Build (`-warnaserror`)** | `dotnet build SysLedger.sln -c Release -warnaserror` | **PASSED** | 0 Warnings, 0 Errors. |
| **Automated xUnit Test Suite** | `dotnet test ... -c Release` | **PASSED** | **234 / 234** (230 existing + 4 new `Sprint03HandoverMaskingTests`). With the masker change reverted, 3 of the 4 new tests failed, so they detect the leak. |
| **Vulnerable Packages** | `dotnet list SysLedger.sln package --vulnerable --include-transitive` | **PASSED** | No vulnerable packages in all 7 projects. |
| **Handover organization / department masking (SL-040)** | `Sprint03HandoverMaskingTests` | **PASSED** | Unmasked: values shown. Masked: `***` in the model, and absent from JSON, One-Page HTML, Standard HTML and CSV; a 2-letter department is masked as a whole value; the diagnostic-log redactor removes both. PDF and DOCX read the same masked model; no separate byte check. |
| **Staged packaging (local)** | `publish.ps1 -Stage Binaries`, `Package`, `Checksums` and `-Stage All`, each with `-OutputRoot` in `%TEMP%` | **PASSED** | Both ways produce the same file list and the same checksum manifest names; the Slim ZIP has exactly the entries of the published v0.9.5 Slim ZIP; Inno Setup packaged the EXE passed through `/DPortableExe`. The published packages in `dist/` were not touched. Two separate builds of the single-file Portable EXE are not byte-identical (not investigated; the published v0.9.5 packages were built the same way). |
| **Release-check script (local simulation)** | `release-check` bash step from `build.yml`, run in Git Bash with dummy packages and CRLF checksum files | **PASSED** | Passes for matching files and extracts the `CHANGELOG.md` section; fails when the tag does not match `<Version>`; fails when one package byte changes. |
| **Workflow on GitHub (PR run, dry run)** | PR #13 checks; manual `workflow_dispatch` on `31e0f19` | **PASSED** | PR run: `build-test-publish`, CodeQL (csharp, actions) green; `release-check` and `draft-release` skipped as designed. Dry run: `build-test-publish` and `release-check` green, all 3 packages `OK` in both checksum files, `release-notes` artifact produced; `draft-release` skipped, no tag or release created. |
| **Workflow on GitHub (tag run)** | — | **NOT TESTED** | No release tag has been pushed since the workflow change. |
| **SignPath signing steps** | — | **NOT TESTED** | Disabled until the SignPath Foundation accepts the project and the owner enables `SIGNPATH_ENABLED`. |

## 0a. Unreleased Changes (Sprint-02, after `v0.9.5`)

**Date:** 2026-12-20 · Windows 11 (`x64`), `.NET 10 SDK` · branch `sprint-02/report-quality-privacy`

| Check | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Clean Release Build (`-warnaserror`)** | `dotnet build SysLedger.sln -c Release -warnaserror` | **PASSED** | 0 Warnings, 0 Errors. |
| **Automated xUnit Test Suite** | `dotnet test ... -c Release` | **PASSED** | **230 / 230** (203 existing + 27 new: `ReportTextCasingTests`, `Sprint02MaskingTests`). Two existing assertions updated for the intended IP-mask change (`10.50.*.*` → `10.*.*.*`). |
| **Vulnerable Packages** | `dotnet list SysLedger.sln package --vulnerable --include-transitive` | **PASSED** | No vulnerable packages in all 7 projects. |
| **Diagnostic Package Redaction** | `Sprint02MaskingTests` | **PASSED** | With redaction on, no ZIP entry contains the synthetic computer, domain, tenant or account name, serial number, raw IP / MAC or the alias key; `device_identity.json` carries the same `HOST-xxxxxx` alias as a masked report made with the same key. The test first failed on `diagnostics/logs/app.log` (identifiers inside log text were not replaced); fixed in this change. |
| **Live Masked CLI Run** | `SysLedger.exe --mode {OnePageSummary --lang tr-TR, Advanced --lang en-US} --silent --mask --no-docx` | **PASSED** | Exit code 0; file names use `HOST-xxxxxx`; the real computer and user name appear in no output file (PDF content streams are compressed, so the PDF byte search is weak evidence); all masked IPv4 values use the new one-octet form, no two-octet form left. Output folder deleted after the check. |
| **Turkish PDF labels / One-Page titles** | Synthetic `examples/CORP-LT-07_TekSayfa-Ozet_TR.pdf`, visual check | **PASSED** | KPI labels `BİLGİSAYAR ADI`, `İŞLEMCİ`, `İŞLETİM SİSTEMİ`; card titles `DEPOLAMA` and `SİSTEM DURUMU`; still 1 page (also asserted by `ExampleReportsTests` for EN and TR). |
| **Report Center selection bar (GUI)** | Built app, temporary masked archive with 3 reports, dark theme, `tr-TR` and `en-US` | **PASSED** | 2 selected (compare + delete visible) and 3 selected (*Clear selection*): count badge and *Select all* on the first row, action buttons on the second row, no overlap. The owner's `preferences.json` / `settings.json` were backed up and restored byte-identically (SHA-256). |
| **Compare window columns (GUI)** | Same session, default size and maximized | **PASSED** | *Field*, *Previous* and *Current* widen with the window; a long GPU value is trimmed with `…` at default size and shown in full when maximized. |
| **Light theme, 10+ / 100+ selections, 125 % / 150 % DPI** | — | **NOT TESTED** | Only dark theme at 100 % scaling with 3 reports was checked. |
| **Windows 10 22H2** | — | **NOT TESTED** | No Windows 10 machine or VM used. |

---

## 0. `v0.9.5` Changes

**Date:** 2026-12-19 (build, tests, packaging) · 2026-12-20 (GUI smoke test) · Windows 11 (`x64`), `.NET 10 SDK`

| Check | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Clean Release Build (`-warnaserror`)** | `dotnet build SysLedger.sln -c Release -warnaserror` | **PASSED** | 0 Warnings, 0 Errors. |
| **Automated xUnit Test Suite** | `dotnet test SysLedger.sln -c Release --no-build` | **PASSED** | **203 / 203** passed (188 existing + 10 `MaskingCoverageTests` incl. 3 theory rows and the alias key-store test + 4 `VersionSourceTests` + 1 `DependencyLicenseTests`). Two existing assertions were updated for intended behavior: account prefix `CORP\***` → `***\***`, domain name in the diagnostic summary is now masked. |
| **Masked Output Coverage** | `MaskingCoverageTests` | **PASSED** | Orchestrator runs (One-Page, Standard, Advanced) with synthetic host / domain / tenant / account values: none appear in any HTML, CSV, JSON or DOCX content, output file name or `Reports_Index.json`. PDF text is not extracted; the masked model is checked field by field instead. |
| **Live Masked CLI Run** | `SysLedger.exe --mode {OnePageSummary,Standard,Advanced} --lang en-US --silent --mask` | **PASSED** | Exit code 0 for all three modes; the real computer name appears in no file name or content (searched all 13 output files incl. PDF bytes and `Reports_Index.json`); all files use the same alias `HOST-xxxxxx`. The machine was in the default `WORKGROUP`, so domain masking was verified only by unit tests. Output folder deleted after the check. |
| **Version Source** | `VersionSourceTests`, `publish.ps1 -ReleaseVersion 9.9.9` | **PASSED** | EXE `FileVersion` = `<Version>.0`; a mismatching `-ReleaseVersion` stops the script. |
| **GitHub Actions CI** | PR #8 (`build.yml`) | **PASSED** | Build, tests, vulnerable-package check, portable publish and artifact upload on `windows-latest`. CodeQL default setup reported no alerts. |
| **Dependency Updates** | Dependabot PRs #2–#5, #7 + `e240718` | **PASSED** | Test SDK 18.13.0, xUnit runner 4.0.2, coverlet 10.1.1, checkout v7, setup-dotnet v6, upload-artifact v7: local `-warnaserror` build 0 warnings, 203 / 203 tests, 0 vulnerable packages; CI on `main` green without the Node.js 20 deprecation warning. |
| **Packaging (`publish.ps1`)** | `build\publish.ps1` on the `v0.9.5` release branch | **PASSED** | Exit code 0; reads `0.9.5` from `Directory.Build.props`; Setup, Portable and Slim packages named `v0.9.5`; Portable EXE `FileVersion` 0.9.5.0. Release packages are rebuilt from the tagged commit. |
| **Synthetic Sample Reports** | `SYSLEDGER_WRITE_EXAMPLES=1` + `ExampleReportsTests` | **PASSED** | `examples/` regenerated with `v0.9.5`; only the version text and `exportedAt` changed. |
| **Update Check Default (GUI)** | Portable `v0.9.5` EXE, `--lang tr-TR`, `preferences.json` moved aside | **PASSED** | `Get-NetTCPConnection -OwningProcess` polled every 100 ms for 20 s: no TCP connection. Settings → "Check for a new version at startup" is off. A `preferences.json` written from defaults (by toggling a quick option) contains `"CheckUpdatesOnStartup": false`. |
| **Update Check Opt-In (positive control)** | Same EXE with an existing `preferences.json` where `CheckUpdatesOnStartup` = `true` | **PASSED** | One HTTPS connection to `140.82.121.6:443` (GitHub) within 20 s; the setting is kept after the upgrade and shown as on in Settings; `preferences.json` unchanged by the run. |
| **GUI Report Generation (`tr-TR`)** | One-Page (elevated after the UAC prompt) and Standard (standard user, "No" on the admin prompt) from the main window | **PASSED** | Both completed with 0 warnings; PDF, HTML, JSON and CSV written; One-Page PDF exactly 1 page, Standard PDF 5 pages; `v0.9.5` shown in the PDF. No raw localization key in HTML, CSV or PDF text (all 811 keys searched; the search was checked against a sample containing a key). Output files moved to the local private test folder afterwards. |
| **GUI Masked Report** | "Sensitive Data Masking" quick option + One-Page, standard user | **PASSED** | File names start with `HOST-xxxxxx`; the real computer name appears in none of the PDF text, HTML, CSV or JSON; serial numbers, UUID and disk serial are masked in JSON. The only personal name left is the fixed author credit in the footer, which is not collected from the device. |
| **Turkish upper-case labels in PDF** | Visual / `pdftotext` review of the `tr-TR` PDFs above | **KNOWN ISSUE** | KPI card labels use `ToUpperInvariant()`, so `ı`/`i` are not converted the Turkish way (e.g. "ADı", "İŞLEMCI" instead of "ADI", "İŞLEMCİ"). Present since `v0.9.2` (`PdfReportGenerator.OnePage.cs`, `PdfReportGenerator.cs`); cosmetic, not fixed in `v0.9.5`. |
| **Windows 10 22H2** | Manual Smoke Test | **NOT TESTED** | No Windows 10 machine or VM used. |

---

## 1. Automated Build, Security & Unit Verification (`v0.9.4`)

| Check | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Clean Release Build (`-warnaserror`)** | `dotnet build SysLedger.sln -c Release -warnaserror` | **PASSED** | All 7 projects (`Localization`, `Security`, `Core`, `Reporting`, `DataCollection`, `Application -> SysLedger.dll`, `Tests`): **0 Warnings, 0 Errors**. |
| **Automated xUnit Test Suite** | `dotnet test tests/ITDeviceReporting.Tests/ITDeviceReporting.Tests.csproj -c Release --no-build` | **PASSED** | **188 / 188** passed, 0 failed, 0 skipped (Duration: ~0.4 s). 109 baseline tests + 29 `V094ImprovementsTests` + 15 `V094CompletionTests` + 1 `ExampleReportsTests` + 16 `NetworkFilterInterfaceTests` + 7 `FindingAccuracyTests` + 11 `SoftwareFilterHtmlTests`. |
| **Software Categorizer & 32/64-bit Summary** | `V094ImprovementsTests.SoftwareCategorizer*` | **PASSED** | Verified all 11 standard enterprise categories, total/unique-publisher/version/64-bit/32-bit/System/User breakdown consistency. |
| **Multi-Source Serial Verification** | `V094ImprovementsTests.SerialNumberVerifier*` | **PASSED** | Verified `Verified`, `Detected`, `Conflicting`, `InvalidPlaceholder`, `Missing`, and `Unavailable` states across `Win32_BIOS`, `Win32_ComputerSystemProduct`, `Win32_SystemEnclosure`, and `Win32_BaseBoard` without fabricating values. |
| **Network Adapter Classification** | `V094ImprovementsTests.NetworkAdapterClassifier*` | **PASSED** | Verified Physical (Ethernet / Wi-Fi) vs Virtual (WSL / Hyper-V) vs VPN classification and IPv4/IPv6 splitting. |
| **One-Page Summary Technician Sign-Off** | `V094ImprovementsTests.OnePageSummaryIncludesTechnicianPhysicalConditionAndSignatureStrictlyOnePagePdf` | **PASSED** | Verified `tr-TR` and `en-US` physical condition checkboxes + technician name/signature/date in both HTML and native PDFsharp output, strictly **1 A4 page (`PageCount == 1`)**. |
| **Structured Logger & Secret Redaction** | `V094ImprovementsTests.SafeDiagnosticLoggerRedactsSecretsAndRecordsStructuredEventsAndMetrics` | **PASSED** | Verified `Bearer` tokens, `password=`, `api_key=ghp_...`, and `C:\Users\<name>` profile paths are redacted in both `app.log` and `app.events.jsonl` while recording correlation IDs, metrics, and WMI diagnostics. |
| **Diagnostic ZIP Export & Enterprise Scenarios** | `V094ImprovementsTests.DiagnosticPackageServiceExportsStandardizedMaskedZipAcrossEnterpriseJoinScenarios` | **PASSED** | Verified standardized 24-file `SysLedger_Diagnostic_*.zip` structure, SHA-256 `diagnostic_manifest.json`, 14-section `DEVELOPER_SUMMARY.md`, zero raw serial/IP/MAC/username leakage, non-mutation of live report, and Entra ID / Domain / Workgroup mock join scenarios. |
| **Localization Parity (`en-US` / `tr-TR`)** | `LocalizationTests` | **PASSED** | 100% key parity across all existing and new `v0.9.4` localization keys. |
| **Localization Key Coverage** | `V094CompletionTests.EveryLocalizationKeyReferencedInSourceExistsInBothLanguages` | **PASSED** | Scans every `Get("…")` / `Format("…")` key in `src/` and requires it in both `en-US.json` and `tr-TR.json` (caught 9 keys that previously rendered as raw names). |
| **Report Diff Analysis** | `V094CompletionTests.BuildAnalysis*`, `Compare*` | **PASSED** | Trend verdict (`Improved`, `Regressed`, `Mixed`, `Stable`), serial-number and network adapter added/removed detection, Markdown summary with escaped `|` characters. |
| **Handover Fields in Every Format** | `V094CompletionTests.HandoverRows*`, `StandardReportFormatsAllIncludeTechnicianHandover`, `OnePageWithFilledHandover*`, `MaskingRedactsTechnicianName` | **PASSED** | Technician name and physical condition appear in Standard HTML, CSV, DOCX and PDF (en-US / tr-TR, no raw keys); One-Page output pre-checks the condition box and stays on 1 A4 page; masking redacts the technician name. |
| **Single Version Source** | `V094CompletionTests.AppInfoVersionMatchesDirectoryBuildProps` | **PASSED** | `AppInfo.Version` equals `<Version>` in `Directory.Build.props`. |
| **Synthetic Sample Reports** | `ExampleReportsTests` | **PASSED** | Regenerates `examples/` from the synthetic `CORP-LT-07` JSON (JSON round-trip, version `0.9.4`, both One-Page PDFs exactly 1 page). |
| **Installer Script Compilation** | `build/publish.ps1` → Inno Setup 6 `ISCC.exe` | **PASSED** | `installer.iss` including the SysBrief migration `[Code]` section compiles; Setup, Portable and Slim packages plus `SHA256SUMS.txt` produced. |
| **NuGet Vulnerability Scan** | `dotnet list SysLedger.sln package --vulnerable --include-transitive` | **PASSED** | **0 vulnerable packages** across all 7 projects. |

---

## 2. Live Windows 11 (`x64`) Execution Checks (`v0.9.4`)

| Scenario | Command / Scope | Result | Details |
| --- | --- | :---: | --- |
| **Zero-Network Sandboxed `--silent --mask` One-Page Summary (`en-US`)** | `SysLedger.exe --lang en-US --mode OnePageSummary --out <temp> --silent --mask --no-docx` | **PASSED** | `ExitCode = 0`. Produced valid 1-page PDF (70.8 KB), HTML, JSON, CSV, and `Reports_Index.json`. |
| **Zero-Network Sandboxed `--silent --mask` Standard + Software (`en-US`)** | `SysLedger.exe --lang en-US --mode Standard --out <temp> --silent --mask --software --no-docx` | **PASSED** | `ExitCode = 0`. Collected 66 installed apps (30× 64-bit, 36× 32-bit), 10 network adapters, and gracefully reported `SerialStatus=Unavailable` across 4 WMI sources inside restricted sandbox without fabricating data. |

| **Field diagnostic package review (Windows 10 22H2, Entra ID–joined desktop, masked export)** | `SysLedger_Diagnostic_*.zip` from a real device, reviewed locally and deleted afterwards | **PASSED (after fix)** | Redaction verified (no MAC/IP/user path/tenant leakage). Found NDIS filter interfaces counted as adapters and a 1.7 s license query; both fixed. The fix was verified on Windows 11 only; re-running on the Windows 10 device is still pending. |
| **Finding data-source audit (Windows 11 development PC)** | Raw Event Log / registry / `GetFirmwareType` read with PowerShell and compared with the report values | **PASSED (after fix)** | Service-termination value 36 = 11 × (7031/7034) + 25 × 7023; 7023 is no longer counted. Crash value 1 confirmed (41 + 6008 + 1001 within 12 s, de-duplicated). Firmware = UEFI with Secure Boot off, so the UEFI recommendation applies. The Legacy BIOS branch is covered by unit tests only (no Legacy BIOS device available). |
| **HTML software filters (browser)** | Synthetic sample opened in a Chromium-based browser; cards, chips, table cells, tags, search, reset and publisher expansion exercised | **PASSED** | CSP hash accepted (no console errors); combined filters and counts verified. Printing and very large real inventories were not re-checked visually. |
| **Interactive GUI walkthrough (Windows 11, dark theme, Turkish UI)** | Generate Report → *Teknisyen ve Teslim* drawer | **PASSED** | Drawer opens and closes from the toggle; 4-column field grid with equal 34 px inputs; *Fiziksel Durum* list shows localized labels (previously raw tuple text). |
| **Interactive GUI walkthrough (Windows 11)** | Report Center search box | **PASSED** | Placeholder and caret no longer overlap. |
| **Interactive GUI walkthrough (Windows 11, dark theme)** | Report Center → tick 2 reports → *Compare Selected* | **PASSED** | Bulk bar shows “2 selected” and enables *Compare Selected*; the diff window opens with the older report as baseline, trend badge, summary, and working category filters (empty-state message shown). Found and fixed: filter labels were invisible in dark theme. |

---

## 3. Explicitly Untested Real-Device Environments (`NOT TESTED` on `v0.9.4`)

The following environments were **not** physically executed in this session and are scheduled for upcoming field validation on available physical devices and virtual machines (see [TESTING_ENTERPRISE_SCENARIOS.md](TESTING_ENTERPRISE_SCENARIOS.md)):

- Physical **Windows 10 22H2** and **Windows 10 LTSC** (including Edge-removed endpoints).
- Live **Microsoft Entra ID Joined** and **Hybrid Joined** corporate endpoints (tested with mock data in unit tests only).
- Live **Active Directory Domain Joined** GPO-restricted endpoints (tested with mock data in unit tests only).
- Live physical **125% / 150% OS DPI** multi-monitor GUI walkthrough (Search box interaction, Report Center deletion flow, Developer Mode Settings card).
- Live **OneDrive Known Folder Move** interactive archive operations.
- **Windows ARM64** and **Authenticode-signed** binary execution.
- Re-run of the network adapter / license fixes on the original **Windows 10 22H2 Entra ID** device.
- **SysBrief → SysLedger installer upgrade** on a machine with a real SysBrief v0.9.0 – v0.9.2 installation (script compiled only; the legacy uninstall path was not executed).
- GUI: typing into the handover fields, *Copy Analysis* clipboard output, the light theme, and the narrow (2-column) handover layout.
