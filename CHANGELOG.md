# Changelog

All notable changes to **SysLedger** *(formerly previewed as SysBrief)* are documented in this file.

## [Unreleased]

## [0.9.7] - 2026-12-30 (New Window, Reports for the Signed-In User & More Accurate Values · Active Development)

One window instead of two tabs, reports in the right folder when an administrator account runs the program, drive wear and temperature, and many corrections in what is read from Windows (Sprint-08 to Sprint-10 and the new interface).

### Security
- **The preview of a report has no network.** A page that somebody else places in the report folder could contact a server from the preview with a WebSocket, a beacon, an event stream or WebRTC, although normal requests were blocked. The browser of the preview now finds no address at all. This concerns v0.9.6 and earlier; reports made by SysLedger contain nothing of that kind.
- **Started with the password of an administrator:** reports are no longer written through a link that somebody put into the report folder, nor into folders of Windows, of programs or of another person that *Documents* was pointed at. Which person is signed in is taken from a list only Windows writes.

### Changed
- **One new window.** Navigation on the left, one page beside it, and three places: *Home*, *This Computer* and *Reports*. It replaces the two tabs and works from 640 pixels width. *Report Center* is now called *Reports*.
- **Home** asks which report you need, shows the state of this computer beside it and the last reports below, each with its day, kind and score.
- **Reports** has one search, filters by kind, days as headings and the preview beside the list. *Open*, *Share* and *Handover Form* are always in reach, everything else is under *More*.
- **Comparison, handover, settings, share and message windows** use the same look, and all colors were chosen again for contrast.
- **Creating a report takes one choice and one button.** The answer is remembered, options are folded away and one line says what is on. The three-step guide is gone.
- **No question before the report:** the program no longer stops to ask about administrator rights. A switch beside the button turns them on, and the result screen offers to create the report again as administrator when fields are missing.
- **Result screen:** *Open Report*, *Share* and *Create Handover Form* come first; the single files are folded. The number of warnings appears only when there are any.
- **Plain words:** *Mask Sensitive Data* is now *Hide identifying data* (Turkish: *Kimlik bilgilerini gizle*), and the steps of a running report say what is being read. The command line keeps `--mask`.
- **Drives with a Windows warning:** the report showed *Warning* in the drive table only. It now adds a medium finding and lowers the storage score by 25, so scores can be lower than in v0.9.6. A drive that already has a finding for failure or wear is not counted twice.
- **Administrator question answered with *No*:** the program says that the report continues without administrator rights. When Windows could not start it as administrator, it says that instead and how to try again.
- **BitLocker finding:** it is now called *Not Protected by BitLocker*, because it also appears while BitLocker is suspended or still encrypting. The recommendation mentions resuming it.
- `SHA256SUMS.txt` and the `.sha256` files use LF, so `sha256sum -c` reads them directly on Linux and macOS.
- `Microsoft.Web.WebView2` 1.0.4443.33.
- **Numbers follow the language of the report:** `31,7 GB` in Turkish and `31.7 GB` in English. Tables used the region set in Windows and sentences the language of the report, so one report could contain both. The comparison of two reports treats both forms as the same value.
- **Exit codes of runs without a window:** `2` for a path that cannot be used and `3` for a folder or file that cannot be read or written; both were `1` before. Scripts that test for "not `0`" need no change ([docs/AUTOMATION.md](docs/AUTOMATION.md)).
- **The name in the footer** of reports and windows says *Developed by* (Turkish: *Geliştiren*). *Created by* could be read as the person who made the report.
- `SECURITY.md` says which version is supported, what to expect after a report and how to install the program on managed computers. The two reports about v0.9.3 moved to `docs/history/`.

### Fixed
- **Report folder on a server that does not answer:** the program could stand still for up to a minute when the company network was away. It now waits four seconds, uses a folder on the computer, names the one that is out of reach and keeps it in the settings. Several folders on one server are waited for once. When the server goes away while the window is open, the list of reports stays and says so.
- **Renaming a finished report** broke *Open Report*, *Share* and the handover form on the result screen, which looked for the old file names.
- **While a report is being created** several marked reports could still be deleted, compared or exported.
- **Closing the Share window** while the masked copy was being made ended with an error message.
- **Reset to default** in the settings did not forget a saved report folder that was out of reach.
- **Report folder on a drive letter such as `H:`** was lost when the program was started again as administrator, because Windows does not show drive letters there. The address of the server is passed on instead.
- **Domain membership** is read a second way when a policy closes WMI; it was *Unverified* before.
- **Intune, SCCM and other runs as `SYSTEM`** named the system account as the user. The report names the person at the screen now, or the only one signed in with Remote Desktop or on a virtual desktop, and nothing is written into that person's profile.
- **Reports went to the administrator's folders** when a standard user typed the password of another account, as is usual on Entra ID and domain computers. Reports, diagnostic packages and the suggested folders now belong to the person signed in to Windows. The report also names that person, and programs, printers and the work account are read from that person's settings instead of the administrator's. When those settings cannot be read, the report has a warning.
- **Folders opened by the program** in that case are shown in the Windows Explorer of the signed-in user, so they no longer end with *access denied*. A folder that only the administrator can open is named in a message.
- **Wear, temperature and operating hours of drives** were never read, also not as administrator, because Windows answers the way they were asked for with an empty list. They are asked for from each drive now, so reports can show an SSD wear finding (−25) that was missing before.
- **Errors that a drive repaired itself** are no reason for *Warning* in the SMART column any more; Windows counts them in the same total as real ones. The wear in the web report is called *Wear* instead of a bare percentage.
- **Computers without a TPM** say so instead of *Unverified*, when the program ran as administrator and Windows answered.
- **Programs marked as 32-bit** that are 64-bit: the program file is checked when the entry in Windows leaves it open.
- **Drive state and driver version** that Windows gave were missing for some drives and network cards.
- **IP-HTTPS and similar tunnels** are virtual adapters and are listed only while connected.
- **Program categories:** Acronis Cyber Protect, the Teams installer and printer software of Ricoh, Lexmark, Kyocera, Xerox and Konica Minolta were under *Other*.
- **Printed HTML report:** the program list was cut off at the right edge of the paper, so the installation date, architecture and scope were missing. All columns fit on A4 now.
- **Program categories in Turkish reports** were in English (*Other*, *Development Tools*). HTML, PDF, Word and CSV show them in Turkish now; the JSON file keeps the English values, so programs that read it need no change.
- **Processor load** is read a second time when Windows gives no value the first time, so the health score changes less between two reports. With several processors it is the average instead of the value of the first one.
- **Update check:** a release is newer than its own pre-releases (`0.9.7` > `0.9.7-rc.1`), and pre-releases are ordered by Semantic Versioning.
- **CSV:** a negative number with a decimal comma (`-12,5`) keeps its sign without an apostrophe.
- **Dates in file names and findings** no longer depend on the calendar of the Windows region (for example Thai or Arabic).
- **`--mask` had no effect when the window was opened** (without `--silent`), so a report made there could be unmasked. `--mask`, `--software`, `--docx`, `--net-probe` and their opposites now set the options of that session, and the switches show them. The saved settings stay as they are.
- **BitLocker that could not be read was reported as *Disabled*** and lowered the score when Windows returned an incomplete answer. The program now asks Windows Explorer's property as a second source and otherwise leaves the value unverified. *Locked* is no longer shown when Windows only says that the state cannot be determined.
- **A drive with a predicted failure was shown as *Unknown*** on computers without the Windows storage classes, and no finding was created.
- ***SMART Normal* needs a value about the condition of the drive.** A temperature or the operating hours alone were enough before.
- **Several drives:** the SMART state of one drive could be taken from another whose device name starts the same way.
- **Impossible drive values** (for example 255 % wear) are left out.
- **The finding for a failing drive** showed `Unhealthy / SMART=True` in every language. It is written in the language of the report now.
- **The finding for storage errors in the event log** named 14 days; the program looks at 30 days.
- **A computer whose domain or Entra ID state could not be read was reported as *Workgroup*, verified.** It says *Unverified* now.
- **Mobile broadband cards** (4G/5G) with *Wireless* in their name were reported as Wi-Fi. They have their own type, *Mobile Broadband*.
- **The connection name no longer changes what a network card is:** a built-in card whose connection is called "Office VPN" was reported as a VPN.
- **Program categories:** short product names inside other words put programs into the wrong category, for example a fingerprint driver under *Network Tools* (`Fing`) or *Reset* tools under *Security* (`ESET`), and Visual C++ *Redistributable* packages under *Database* (`Redis`).
- **Program list:** a program could be listed twice when one of its entries does not say its architecture, and the uninstaller of Windows in `System32` no longer counts as a sign of a 64-bit program.
- **Unread values are visible:** program entries, restart indicators and join states that cannot be read add a collection warning. Settings that cannot be read or saved, an unusable report folder, a damaged report list and unreadable report files are written to the log.

### Added
- **This Computer:** memory in use, free space and time since the last start, live; below them the hardware, the security state, the health score with its parts and the findings of the last report, with the date it was read.
- **Contrast themes of Windows:** the program takes over their colors, also while it is open.
- **Keyboard:** Ctrl+1, 2 and 3 for the pages, Ctrl+N for a new report, Ctrl+F for the search, Ctrl+T for light or dark, F5 to read the list again.
- **Screen readers:** buttons, lists and fields have names in all windows, and the steps of a running report and its result are announced.
- **Share a report** from the result screen, *Home* or *Reports*: copy the file to paste it into a chat or mail, start a mail, save a copy or show it in its folder. The program itself sends nothing.
- **Share without identifying data** also after the report was created: a switch in the Share window makes a masked PDF from the saved report. The original stays as it is. When the copy cannot be made, nothing is shared.
- `Sprint10ConsistencyTests` creates reports under five Windows regions and compares them. The build now rejects text comparisons that depend on the Windows language (CA1304, CA1309, CA1310, CA1311).
- `GoldenReportTests` compares whole reports with stored ones; `Sprint08ReadingRulesTests` covers the answers Windows can give about BitLocker and drives, `Sprint09ReadingRulesTests` those about network adapters, installed programs and the join state.
- `ITDeviceReporting.App.Tests` opens all pages and windows in both languages and three themes, and tests hostile report folders, folders on a server and the wait for them.

## [0.9.6] - 2026-12-27 (Masking Fixes, Handover Forms & Simpler Interface · Active Development)

Masking gaps closed, handover forms with a register, offline inventory export, a simpler interface and CI-built release packages (Sprint-02 to Sprint-07 of the Phase-2 plan).

### Security
- **Handover forms from outside are checked more strictly:** a Word form with linked outside pictures or objects, ActiveX controls, embedded binary objects or DDE fields is refused with an explanation. A link to the template the form was made from is removed, because Word would contact that address whenever the finished form is opened. Extremely nested XML is refused instead of ending the program.
- **The same check could be bypassed:** a DDE field was missed when another field stood before it, when it was spread over two paragraphs or when it was in a footnote, and embedded objects were found only by their folder name. Fields are now read the way Word reads them, in every part of the file, and embedded objects are recognized by their type. `LINK` fields and files with two parts of the same name are refused as well.
- **More ways around the check are closed:** a field name put together from another field or hidden behind deleted text, objects embedded as ordinary Office files (for example an Excel sheet), and pictures that use the address of a hyperlink are refused.
- **Fields that load another file are refused in Word forms** (`INCLUDEPICTURE`, `INCLUDETEXT`, `DATABASE`, `IMPORT`), and so are Word parts stored under an unusual file name and macro types written in a disguised way.
- **Masked reports cover more fields:** serial numbers with spaces, handover notes, drive labels, network adapter and Bluetooth names, monitor and peripheral identifiers and `\\server\share` paths.
- **Names and addresses in running text are masked more completely:** an account name without its domain, e-mail addresses, profile paths written with `/`, with doubled backslashes or as `\Device\…\Users\<name>` (also in the diagnostic log), and shares addressed by IP (`\\10.50.4.42\Share`). Identifiers shorter than 8 characters are now hidden completely, because showing both ends of `10452` left ten possibilities.
- **Error text of a failed PDF export is masked:** the message was added after masking, so a masked report could show the path of the file and with it the user name.
- **More names are hidden in masked reports:** job titles on the handover, and the organization, computer and account names inside program, publisher, service and event source names (`Example Holding Agent` → `*** Agent`).
- **A test now checks every text field of a report:** a new field fails the test until it is masked or listed as technical data.
- **CSV:** cells starting with full-width formula characters are neutralized like the normal ones.
- **File names:** all reserved Windows device names are handled, and shortened names never end in a dot, a space or half a character.
- **Windows libraries are loaded only from `System32`**, and Windows Explorer is started by its full path, so a planted file in the program folder is not picked up.
- **Masked reports hide the handover organization and department (SL-040):** with `--mask` / the Settings toggle, the *Organization* and *Department* fields of the Technician & Handover panel are replaced by `***` in every output, and the same text is also replaced in notes and in redacted diagnostic logs. Unmasked reports are unchanged.
- **Handover delivery location is masked like the organization** in masked reports (new optional handover field).
- **CI actions are pinned to commit SHAs** (`actions/checkout`, `setup-dotnet`, `upload-artifact`, `download-artifact`); Dependabot keeps updating them.
- **Redacted diagnostic packages no longer leak identifiers in log text (`DiagnosticPackageService`):** log and exception messages inside `SysLedger_Diagnostic_*.zip` only received pattern masking (IP, MAC, UUID, profile paths), so a computer, domain or tenant name, account name or serial number written into a log message stayed readable. They now get the same identifier replacement as report free text.
- **Diagnostic packages use the same `HOST-xxxxxx` alias as masked reports:** the package used a new random key on every export (and masked the alias a second time), so support could not match a package to a masked report from the same device. It now uses the per-installation key; the key is still never written into the package.

### Changed
- **README and web page:** shorter README in both languages, and a page for GitHub Pages (`site/`) with structured data for search engines; `llms.txt` states when the program fits and when it does not.
- **New look:** neutral surfaces, colors taken from the logo, one comparison panel for the three reports, switches for the report options, and one type scale in all windows. Navigation stays usable in narrow windows.
- **Clearer description of the program:** README, the About window and the file details now say that SysLedger creates both system reports and handover forms.
- **Simpler home screen:** the report types come first with short descriptions and one highlighted button; options and folder are below. The three-step guide is shown only until the first report exists, afterwards the last report is one click away.
- **Report options show their state in words:** the buttons on the home screen read *Installed Apps: On* or *Installed Apps: Off* instead of differing by color only.
- **Reports say when installed applications were left out:** with the option off, the section disappeared without a word. HTML, PDF, DOCX and CSV reports and the One-Page Summary now state that the option was off.
- **Result screen:** *Open Report* is the main button, with health score, data coverage and collection warnings at a glance.
- **Report Center:** *Open Report*, *Handover Form* and *Compare* stay visible; the other actions are in *More* and in the right-click menu. Enter, F2, Delete and double click work in the list, names use two lines, and bulk buttons appear only while reports are ticked.
- **Messages use themed windows** with buttons named after the action. When something would be lost, the focus is on *Cancel*. The administrator question can be switched off until the program closes.
- **Better readable colors:** the main button in the dark theme and the outline of input fields in both themes now meet the WCAG contrast values; tests check them.
- **Handover window redesigned:** five numbered steps in plain language, form type as buttons instead of a drop-down list, one-click accessories, organization details asked once and then folded away, and a live preview of the form next to the fields.
- **Scroll bars follow the light / dark theme** in all windows.
- **Release packages are built by CI (SL-017):** a `v*` tag now builds, tests and packages the Setup, Portable and Slim files on GitHub-hosted runners, checks that the tag matches `Directory.Build.props`, verifies `SHA256SUMS.txt` and creates a **draft** GitHub release with the `CHANGELOG.md` section as notes. Publishing stays a manual step. A manual workflow run is a dry run that creates nothing.
- **`build/publish.ps1` runs in stages** (`-Stage Binaries | Package | Checksums`, default `All` with the same output as before) and accepts `-OutputRoot`; `installer.iss` takes the EXE to package through `/DPortableExe`. The unused PFX signing step was removed from the workflow.
- **Masked IP addresses show less (SL-030):** IPv4 keeps only the first octet (`10.50.4.42` → `10.*.*.*`, was `10.50.*.*`), IPv6 only the first group (`fe80:****:****`). Masked reports created with earlier versions show the IP fields as changed in *Compare Selected*.
- **One-Page PDF card titles are consistent:** all cards use capitalized group titles; the storage card is now `STORAGE` / `DEPOLAMA` and the second operating-system card (install date, last boot, uptime, privilege) is `SYSTEM STATUS` / `SİSTEM DURUMU` instead of repeating "Operating System".
- **README:** links to `PRIVACY.md` instead of `llms.txt` in the header (the file stays in the repository); masking section states the IP format and points to the field list; the roadmap no longer promises a fixed number of field-test devices.
- **Repository:** removed the internal `docs/GITHUB_SEO_REPORT.md` and `docs/NAMING_AND_BRANDING_RESEARCH.md` working documents (they were not product documentation).
- `AI_DISCLOSURE.md` describes the human approval gates and who ran which live checks.

### Fixed
- **Report Center in a narrow window:** the preview covered the footer. It stays inside its card now.
- ***Select all* in Report Center** did nothing when a screen reader changed the box.
- **Own forms without tags that show both parties side by side** (*Teslim Eden | Teslim Alan*) got the recipient's name and title in both places. Each side now gets its own person.
- **English return forms without tags:** *Received By* was filled with the person who returns the equipment, and the old name next to *Returned By* stayed.
- **Old titles such as "Teknisyen" and serial numbers written "S/N: …"** next to their label stayed on forms made from a filled one. Printed note rows without a colon and statements after *Teslim Alan:* are no longer replaced.
- **A deleted `Reports_Index.json`** left only the next new report in the list. The list is rebuilt from the report files.
- **A copy started as administrator** could make a normal copy fail with an access error while both saved at the same moment. It waits now.
- **Repeated equipment rows** no longer repeat ids of bookmarks, content controls and pictures that may occur only once in a Word file.
- **Old names no longer stay on forms made from a filled one:** when an own form without tags had the earlier holder's name, title or serial number in the cell next to its label, that text stayed on every new form beside the new value. It is replaced now; printed organization names, addresses and notes stay.
- **Word forms saved as *Strict Open XML*** were accepted but left unfilled. They are refused with an explanation now.
- **Report list repair with a locked file:** when the damaged list was rebuilt while a report file was open in another program, that report was missing from then on. The change is stopped now and works again when the file is free.
- **Two running copies of the program** could leave the newest form out of the register's CSV files until the next form. They take turns now, and a copy waits for a record the other one is still writing instead of reporting that the list could not be updated.
- **A form that could not be written in full** (disk full) is removed instead of leaving a cut-off Word file.
- **A damaged `Reports_Index.json` no longer empties the report list:** the list is rebuilt from the report files and the damaged file is kept as a copy. An index that is locked by another program is never overwritten.
- **Reports whose files are open elsewhere** stay in the list when deleting, and the program says so, instead of disappearing while their files remain on disk.
- **A handover register that is open in Excel** no longer makes creating a form fail; the CSV files are brought up to date by the next form.
- **Renaming a report to an existing long name** could hang the program.
- **Masked reports no longer damage harmless text:** times (`14:32:05`), version numbers (BIOS, graphics driver, `version 8.0.4.0`), words that contain a short account name, `AzureAD` in the join status, and hardware names that contain an everyday department name such as “Network”.
- **One-Page Summary shows every memory module:** the PDF cut the *RAM (Modules)* row after two lines, so a computer with 2 × 32 GB looked as if it had one 32 GB module (the 64 GB total was correct). Equal modules are now counted together (`2 × 32 GB DDR5 5200 MHz …`). The HTML version described all modules by the first one, so 16 GB + 8 GB was shown as `2x 16 GB`.
- **NVMe disks show the serial number printed on the disk:** reports showed an identifier that Windows builds for the storage area (`0000_0000_…_0001.`). When Windows does not provide the printed number, the identifier is still shown. New reports of the same computer therefore show a different disk serial number than older ones; *Compare* does not look at this field.
- **Cleared handover fields stay empty:** when the title, department, organization, delivery location or technician was emptied in the handover window, the value stored with the report came back on the form, for example the title of the previous holder.
- **Own forms built with a layout table:** the whole page was repeated for each piece of equipment when the equipment table was inside another table. Only the equipment row is repeated now. Rows that hold only a picture or a symbol are no longer removed as empty.
- **Own forms without tags:** signature and note rows directly below the equipment, with the same number of columns, were emptied together with the old equipment. They are kept now; check such a form for old names before you use it as a template.
- **Handover register:** an earlier record that another program had locked was missing from the CSV files without a message. The files now stay as they are, the program says so, and the next form completes them. A record that could not be written in full (disk full) is removed.
- **Renaming a report to a name that is already used** gave its files different numbers, so files of two reports could be mixed up when the list was rebuilt. All files of a report now keep one common name.
- **Handover form fields are locked once the form is created:** they could still be changed, so the preview showed something else than the saved form that is opened and printed.
- **Shortened text in PDF reports ends with `…`:** a value that did not fit was cut without any sign. One-Page cards now also use the free space on the page before they shorten a value. Table headers such as *Install Date* wrap to a second line.
- **Damaged settings** are kept as `preferences.json.damaged` instead of being lost without notice; inventory export skips folders it may not open and damaged reports instead of stopping.
- **Report Center search without a match** showed the “no reports yet” screen; it now says that nothing matches and offers *Clear search*.
- **Keyboard focus in the dark theme** was a black dotted line that could not be seen; it is now a colored ring in both themes.
- **Dark theme:** radio buttons and table headers in the comparison window were white.
- **Pale, blurry text on the report mode cards:** the cards used a shadow effect that made Windows draw their text as a picture. The effect was removed, and the cards now have a tinted header, stronger borders and darker text.
- **Dark theme, main buttons under the mouse:** the button became so light that its white text was hard to read; it now gets darker instead.
- **Handover item names no longer repeat the manufacturer:** a monitor whose model already starts with the maker was listed as `Dell Dell U2723QE`; it is now `Dell U2723QE`.
- **One-Page PDF labels are no longer cut off (SL-039):** "Fiziksel Diskler ve Depolama Sağlığı" was clipped to "Fiziksel Diskler ve". The card uses a short label (`Fiziksel Diskler` / `Physical Disks`) and any label longer than the key column now wraps to a second line instead of being cut.
- **Turkish upper-casing in PDF labels (SL-034):** KPI and score labels used `ToUpperInvariant()`, which produced `İŞLEMCI` and `ADı` in tr-TR PDFs. Labels are now upper-cased with the report language's culture (`İŞLEMCİ`, `ADI`); English output is unchanged.
- **Report Center selection bar (SL-005):** in the narrow list pane the *N selected* badge drew over the *Select all* text when the compare and delete buttons were shown. The bar now uses two rows (selection and count on top, actions below) and long labels are trimmed with a tooltip.
- **Compare window columns (SL-006):** *Field*, *Previous* and *Current* now grow and shrink with the window instead of keeping fixed widths; long values are trimmed with the full text in a tooltip.

### Added
- **Result file for automated runs (`--result <file.json>`):** tells a script which files were written, whether the run was elevated and masked, and which arguments were not understood. Described in `docs/AUTOMATION.md` and `docs/schema/run-result.v1.json`.
- **Rollback:** the settings are copied before a new version uses them for the first time (newest three copies). `docs/ROLLBACK.md` covers going back to an earlier version, withdrawing a release and undoing a change.
- **For developers:** `build/dev.ps1` as single entry point, `build/package-smoke.ps1` with a CI job for installation, update, rollback and removal, `AGENTS.md`, `.editorconfig` and `global.json`.
- **Screen reader names** for icon buttons, list entries and input fields (not yet tested with a screen reader).
- **`docs/UI_DESIGN.md`** and a rewritten `docs/TECHNICAL_ARCHITECTURE.md` with diagrams of the layers, score, archive repair, handover forms and trust boundaries.
- `Sprint07HardeningTests`, `Sprint07MaskingGapTests`, `ThemeContrastTests`, `HandoverArchiveReviewTests`, `MaskingFieldInventoryTests`, `HandoverReleaseReviewTests`.
- **SysLedger Standard Form:** a handover form can now be created without preparing any template. One A4 page with the organization's name or logo, a strip with form number / date / reference (and asset tag when there is one), a card for each party, device details, an equipment table with its printed total and no blank rows, numbered commitment clauses and three dated signature boxes, for all six form types in Turkish and English. Values that could not be read are printed as `Doğrulanamadı` / `Unverified`.
- **Readable device details on handover forms:** storage is written with its label size, bus, maker and model (`2 TB M.2 NVMe SSD, KIOXIA KXG70DEMO2T0` instead of `1908 GB SSD`), memory with its modules (`32 GB DDR5 5600 MHz (2 × 16 GB, Micron)`). `M.2` is printed only for model series whose maker documents that shape, because Windows normally reports only the bus.
- **Connected equipment on handover forms:** external keyboards, mice and docks are now listed next to external monitors. When the report has no peripheral data, the handover window reads what is connected at that moment (same computer only) and offers *Scan Again*. Built-in keyboards and touchpads, remote-desktop devices, printers, cameras and USB disks are left out; a wireless USB receiver is mentioned but not listed, because it does not tell which keyboard or mouse is behind it.
- **Asset tag field** in the handover window with a short explanation; an empty asset tag no longer leaves a blank field on the form.
- **Own forms without tags:** *Use My Own Form* recognizes common Turkish and English labels and the equipment table of an ordinary Word form and adds the tags to a copy; the original file is not changed. A checklist shows which parts of a traceable handover form seem to be missing.
- **Organization logo and own commitment text** for the standard form, kept on this computer only.
- **Create Handover Form** button on the report result screen, and a three-step guide on the home screen.
- Template tags `Form.Reference`, `Device.Description`, `Device.Cpu`, `Device.Ram`, `Device.Storage`, `Device.Gpu`, `Device.Os`, `Item.Description`, `Items.Count`.
- `Sprint06StandardFormTests`, `Sprint06DeviceDetailTests`.
- **Handover form screen (SL-041b):** Report Center → *Handover Form* opens a window for the selected report: choose or import a template (it is checked before import and errors are explained), pick the form type (assignment, additional, temporary with an end date, return and temporary return linked to the open handover of the same device), edit recipient, technician, organization and delivery location, untick or rate detected items and add accessories by hand. The button is disabled with a reason for masked reports and reports without JSON. The finished form can be opened from the window.
- **Editable template:** *Edit Standard Form in Word* writes the standard form as a `.docx` with its tags, so an own template can be started from it.
- **Inventory export from Report Center (SL-042):** *Export Inventory* writes the Snipe-IT CSV and/or inventory JSON for the selected reports (newest per device) to a folder you choose.
- **Remembered handover details:** the last template, technician name and title, organization and delivery location are kept in `preferences.json` and can be cleared in the window. The recipient is never remembered.
- `Sprint05HandoverUiTests` (19 new tests).
- **Handover form engine (SL-041a):** fills an organization's own `.docx` form from `{{Tag}}` placeholders: form number (computer name), date, recipient, technician, delivery location and an equipment table whose row is repeated per item (computer and external monitors detected; accessories entered by hand). Tags are case-insensitive and tolerate Word's Turkish capital İ; unknown or malformed tags, `.docm` files, DTDs and oversized files are rejected. Masked reports cannot produce forms. No new dependency. See `docs/HANDOVER_TEMPLATES.md`.
- **Handover register for analytics (SL-043):** each form writes an immutable `.handover.json` record; `handover_records.csv` and `handover_items.csv` (UTF-8 BOM, invariant culture, fixed codes, append-only columns) are rebuilt from the records for Power BI / Excel. See `docs/HANDOVER_DATA.md`.
- **Offline inventory export (SL-042):** `--export-inventory <folder> [--out <folder>] [--format snipeit|json|both]` turns saved reports into a Snipe-IT importer CSV and a `sysledger.inventory.v1` JSON, newest report per device. SysLedger makes no network connection; the file is uploaded by the administrator. The assigned person is included only from unmasked reports.
- **JSON schemas (SL-023):** `docs/schema/report.v1.json`, `handover-record.v1.json`, `inventory.v1.json`, checked by tests.
- New handover fields: delivery location, recipient title, technician title.
- `Sprint04HandoverTests`, `SchemaContractTests` (44 new tests).
- **`PRIVACY.md`:** data inventory (fields, sources, masking status including the fields that stay visible), local data flow and the two opt-in network features, local storage and retention, sharing guidance. It is not a compliance statement.
- `ReportTextCasingTests`, `Sprint02MaskingTests` (27 new tests); `Sprint03HandoverMaskingTests` (4 new tests).
- **Code signing policy** section in `README.md` / `README_TR.md` (packages are unsigned; the workflow is prepared for the SignPath Foundation) and SignPath artifact configurations in `.signpath/`. Signing steps in the workflow stay off until the owner enables them.

## [0.9.5] - 2026-12-20 (Privacy-Safe Masking, Offline-by-Default Update Check & Release Hygiene · Active Development)

Privacy and release-hygiene release from Sprint-01 of the Phase-2 engineering plan.

### Security
- **Masked reports no longer reveal the computer or organization (`SensitiveDataMasker`, `MaskAliasKeyStore`):** With `--mask` / the Settings toggle, the computer name was still written into output file names, the HTML `<title>` and `Reports_Index.json`. It is now replaced everywhere by a keyed alias `HOST-xxxxxx` (HMAC-SHA256 with a random 32-byte per-installation key in `%LocalAppData%\ITDeviceReporting\mask-alias.key`). The domain / workgroup name (the Windows default `WORKGROUP` is kept), the Microsoft Entra tenant name and account prefixes (`CORP\user` → `***\***`) are masked as well, including inside free-text fields.
- **PDFsharp stays on the MIT-licensed 6.2.x line:** PDFsharp 6.5.0 and later are dual-licensed (AGPL / commercial) and fail at runtime without a license key. Dependabot now ignores PDFsharp `>= 6.5.0` and `DependencyLicenseTests` fails the build if the version is raised.

### Changed
- **Update check is off by default for new installations:** `CheckUpdatesOnStartup` now defaults to `false`; users who already enabled it keep their setting. The README, SECURITY and architecture documents describe the check as opt-in.
- **Single version source for packaging:** `AssemblyVersion` / `FileVersion` are derived from `<Version>` in `Directory.Build.props`; `build/publish.ps1` reads the version from there and fails on a mismatching `-ReleaseVersion`; `build/installer.iss` no longer has a fallback version; `app.manifest` uses a fixed identity version. Guarded by `VersionSourceTests`.
- **README screenshots and social preview show v0.9.5:** `docs/screenshots/01–07` recaptured from the v0.9.5 UI with the same synthetic demo data (`CORP-LT-07`, `Demo Technician`); in `assets/social-preview.png` only the version label changed.
- **CI:** `actions/checkout` v4 → v7, `actions/setup-dotnet` v4 → v6, `actions/upload-artifact` v4 → v7 (moves off the deprecated Node.js 20 runtime).
- **Test-only dependencies:** `Microsoft.NET.Test.Sdk` 17.14.1 → 18.13.0, `xunit.runner.visualstudio` 3.1.4 → 4.0.2, `coverlet.collector` 6.0.4 → 10.1.1 (all still MIT / Apache-2.0; not shipped). `THIRD_PARTY_NOTICES.md` now lists the current test package versions and coverlet.
- **Test fixtures use synthetic identities only:** the remaining real-person test user names were replaced with `CORP\demo.user` / `Demo User`.

### Added
- `SECURITY.md` section on supply-chain checks (CI gates, CodeQL default setup, Dependabot and the PDFsharp license pin).
- `MaskingCoverageTests` (masked output content, file names and index stay free of synthetic host / domain / tenant / account values; alias determinism; unmasked path unchanged), `VersionSourceTests`, `DependencyLicenseTests`.
- Release checklist and manual smoke test in `docs/DEVELOPMENT.md`.

## [0.9.4] - 2026-12-16 (Developer Mode Diagnostic Export Center, Reliable Inventory Engine, UI Bug Fixes & AI Discoverability · Active Development)

Product quality, inventory accuracy, diagnostics, and international documentation release preparing SysLedger for large-scale multi-device Windows 10/11 field testing.

### Added
- **Developer Mode & Diagnostic Export Center (`SettingsWindow`, `DiagnosticPackageService`):**
  - Added an opt-in **Developer Options / Geliştirici Seçenekleri** card in Settings (collapsed/off by default to keep standard workflows clean) with **Verbose Debug Logging** toggle, package contents preview, **Open Logs Folder**, and one-click **Export Diagnostic Package (.zip)**.
  - Exports standardized, atomic `SysLedger_Diagnostic_YYYYMMDD_HHMMSS.zip` bundles containing `DEVELOPER_SUMMARY.md` (14-section AI-ready technical summary), `diagnostics/` (logs, structured `events.jsonl`, grouped recurring error summary, sanitized exceptions, performance metrics, WMI/CIM query timings & HResult codes), `system/`, `inventory/` (JSON + CSV for software & network), `application/`, `reports/`, and `metadata/` (`diagnostic_manifest.json` with SHA-256 hashes + `export_summary.json`).
  - Redacts sensitive identifiers (usernames, profile paths, serials, UUIDs, MACs, IPv4/IPv6, PnP IDs, tokens/credentials) by default, with an explicit confirmation prompt if the user chooses unmasked export.
- **Multi-Source Hardware Serial Number Verification (`SerialNumberVerifier`):**
  - Evaluates `Win32_BIOS`, `Win32_ComputerSystemProduct`, `Win32_SystemEnclosure`, and `Win32_BaseBoard` (secondary fallback), filters OEM placeholders, flags conflicts explicitly without fabricating values, and reports structured states (`Verified`, `Detected`, `Missing`, `InvalidPlaceholder`, `Conflicting`, `Unavailable`) across JSON, HTML, PDF, and Diagnostic Export.
- **Software Categorizer & Aggregated Inventory Summary (`SoftwareCategorizer`, `SoftwareInventorySummary`):**
  - Classifies installed applications across 11 enterprise categories (`Operating System`, `Security / Antivirus`, `Office & Productivity`, `Development Tools`, `Remote Access`, `Network Tools`, `Drivers & Utilities`, `Database`, `Virtualization`, `Browsers`, `Other`).
  - Scans `HKLM` (64-bit & 32-bit/WOW6432Node) and `HKCU` (primary & WOW6432Node), preserves genuine side-by-side 32-bit/64-bit installs while merging incomplete duplicates, and ensures identical totals and category statistics across HTML, PDF, CSV, JSON, and Diagnostic bundles.
- **Enhanced Multi-Adapter Network Inventory (`NetworkAdapterClassifier`):**
  - Combines `.NET NetworkInterface`, `Win32_NetworkAdapter`, `Win32_NetworkAdapterConfiguration`, and read-only NIC class registry data to classify `Physical` vs `Virtual` vs `VPN` adapters, `Ethernet` vs `Wi-Fi` media kinds, connection status, separated IPv4/IPv6 addresses, subnet masks/CIDR prefixes, DHCP, DNS, gateways, link speeds, and configured VLAN IDs (never guessed when absent).
- **Report Comparison with Analysis (`ReportCenterView`, `ReportDiffWindow`, `ReportDiffService`):**
  - Report Center rows now have selection checkboxes and a **Compare Selected** action: select exactly two archived JSON reports and they open in the diff window (older report as baseline automatically).
  - The diff window shows both reports in side-by-side selectors (baseline/current can be re-chosen from the archive), an overall trend badge (`Improved`, `Regressed`, `Mixed`, `Stable`), an analysis headline with key findings, category filters (All / Regressed / Improved / Changed / Added-Removed) with text search, and **Copy Analysis (Markdown)** for tickets.
  - `ReportDiffService` additionally compares serial-number verification state and network adapters (added / removed / changed IPv4, status) and exposes `BuildAnalysis` / `BuildMarkdownSummary` (Markdown pipe characters escaped).
- **Technician & Handover Details in Every Format:** The Generate Report screen has a collapsible **Technician & Handover** drawer (technician name, asset tag, assigned user, physical condition, notes). The same values now appear consistently in the Standard/Advanced HTML, PDF, DOCX and CSV outputs (shared `HtmlReportGenerator.BuildHandoverRows`) and pre-fill the One-Page sign-off block (checked condition box, technician name) while keeping the one-page A4 fit.
- **Single Version Source (`AppInfo`):** Added `ITDeviceReporting.Core.AppInfo` (`ProductName`, `Version` read from the assembly version set by `Directory.Build.props`); About, Settings, main window footer, language window, report metadata and diagnostic packages no longer carry hard-coded version strings.
- **AI Discoverability & Field Test Documentation:**
  - Added root `llms.txt` for accurate indexing by AI assistants and search engines.
  - Added `docs/TESTING_ENTERPRISE_SCENARIOS.md` with structured field test matrices for Windows 10/11, Microsoft Entra ID, Active Directory Domain, Hybrid Join, and Workgroup endpoints.

### Improved
- **Clickable Installed-Software Filters (HTML):** Summary cards (total = reset, 64-bit / 32-bit, distinct publishers, version present / missing), category chips, publisher chips (all publishers, including *No publisher*, behind an expandable list) and the category, publisher and architecture values inside the table are now filters. They combine with the search box, category list and scope/architecture buttons; active filters are shown as removable tags with a live "Showing X of Y" count and a *Clear filters* action. No inline handlers; the script stays under the hash-based CSP.
- **HTML Report Styling:** Accent-bar section headings, sortable-column hints, a 4-column software summary grid (2 columns on narrow screens), a minimum table width with horizontal scrolling instead of crushed columns, keyboard focus outlines, and print rules that keep the new controls compact.
- **PDF & DOCX Software Summary:** Top publishers are listed under the category summary; the PDF scope line is localized (it was English-only).
- **Structured Diagnostic Logger (`SafeDiagnosticLogger`):** Added session/operation correlation IDs, structured `app.events.jsonl` logging with 1 MB rotation, bounded in-memory event/metric/WMI ring buffers, `WmiClient` query timing and HResult telemetry, and expanded credential/token redaction (`Bearer`, `ghp_`, `api_key`, `password`, `secret`, user paths).
- **Generate Report Panel UI/UX:** Redesigned mode cards with per-format output hints, privilege status pill, archive location row, active-option badges, and a responsive handover grid (4 columns on wide windows, 2 on narrow); uniform 34 px input heights.
- **Stage Timing Metrics:** `ReportOrchestrator` records per-stage durations (core inventory, peripherals, health telemetry, health evaluation and each export format) into the diagnostic metrics buffer; `App.OnExit` records the app session duration.
- **HTML, PDF & CSV Inventory Tables:** Added serial verification status/source badges, software 64-bit/32-bit & category breakdowns, scope/install source columns, and richer network adapter type/status/IPv4/IPv6/subnet/VLAN presentation.
- **README Screenshots:** All seven screenshots in `docs/screenshots/` were recaptured from the v0.9.4 UI with synthetic demo data (Technician & Handover panel, Report Center HTML preview, Compare Selected trend analysis, One-Page A4 PDF); README_TR now shows them too.
- **Consistent v0.9.4 Versioning:** Updated `Directory.Build.props`, `FullDeviceReport.AppVersion`, `MainWindow`, `AboutWindow`, `build/installer.iss`, `build/publish.ps1`, and documentation consistently to `0.9.4`.

### Fixed
- **Service Termination Finding Inflated (field finding):** The 30-day "repeated service crashes" count also included Event 7023 (*service terminated with an error*), which Windows logs for many benign start/stop failures. On the test device this turned 11 real terminations into 36. The finding now counts only 7031/7034, names the most frequent services (e.g. `5 — Example Agent (x4), …`) and is titled *Unexpected Windows Service Terminations*.
- **Crash Finding Text & Value:** The cause text said "last 14 days" although the window is 30 days and also counts EventLog 6008. The value now shows the breakdown (`BugCheck/BSOD` vs. `unexpected shutdown`), and the recommendation separates driver/firmware causes from power-supply causes instead of assuming a laptop adapter.
- **Secure Boot on Legacy BIOS:** Secure Boot was read only from the registry, so a Legacy BIOS (CSM) boot was reported as *Disabled* with a vague "if GPT" recommendation. The firmware type is now read with `GetFirmwareType`; Legacy BIOS gets its own finding (MBR2GPT → UEFI → Secure Boot), and UEFI devices get a direct recommendation including suspending BitLocker first.
- **BitLocker Recommendation without TPM:** When no usable TPM is detected, the recommendation now notes that the TPM must be enabled first or a startup PIN/password policy is needed.
- **Software Architecture & Category in Older/Imported Reports:** `x64`/`AMD64`/`ARM64`/`x86` spellings are normalized to `64-bit`/`32-bit` (they were counted as 0 in the summary), and a stored generic `Other` category is re-evaluated with the current rules in every format.
- **Network Adapter Over-Counting on Windows 10 (field finding):** A masked diagnostic package from a Windows 10 22H2, Microsoft Entra ID–joined desktop showed one physical NIC reported as 3 Physical adapters and its VPN-client filter layer reported as a *connected VPN*. Windows 10 returns NDIS LightWeight Filter instances (`<adapter>-WFP … LightWeight Filter-0000`, VPN client filters, QoS schedulers) from `NetworkInterface.GetAllNetworkInterfaces()`. These pseudo interfaces are now excluded by `NetworkAdapterClassifier.IsFilterOrNoiseInterface`; real VPN virtual adapters are kept.
- **Slow Windows License Query:** The `SoftwareLicensingProduct` query filtered by `Name LIKE 'Windows%'` took ~1.7 s per report on the same device (77 % of all WMI time). It now filters by the Windows ApplicationId (2–6× faster in local measurement, identical result) and falls back to the previous query if no row is returned.
- **Report Center Checkbox Selection:** Row checkboxes now update the bulk-action bar on every state change (`Checked`/`Unchecked`), including keyboard and UI Automation toggles; previously only mouse clicks were counted.
- **Option & Handover Toggles:** The quick-option toggles and the **Technician & Handover** drawer react to all toggle sources (keyboard, accessibility tools), with a re-entrancy guard while preferences are synchronized.
- **Physical Condition Selector:** The combo box showed raw tuple text (e.g. `[, Not specified]`); it now shows localized labels and stores a stable code (`Good`, `MinorWear`, `Damaged`).
- **Missing Localization Keys:** Added 9 keys (`net.col.*`, `serial.verificationLabel`, `serial.sourcesChecked`, `software.filterAllArch`, `software.filterAllCategories`) that appeared as raw key names in CSV, DOCX and HTML outputs; a regression test now checks that every key used in source exists in both `en-US` and `tr-TR`.
- **Comparison Filter Labels in Dark Theme:** The diff window filter radio buttons used the default black text and were unreadable on the dark theme; they now follow the theme text colour.
- **DOCX Wording:** An empty adapter list is reported as *Unavailable* instead of *Disconnected*; software architecture/scope summary labels are localized.
- **Search Box Placeholder:** Placeholder text stays visible (dimmed) while the empty search box is focused; `ThemedTextBox` inner padding no longer doubles up.
- **Build Warning CA1859:** `ReportOrchestrator.TimeStage` returns `Task<bool>`; the `-warnaserror` Release build is clean again.
- **Installer Name Collision with SysBrief (v0.9.0 – v0.9.2):** Both products share the same installer AppId, so upgrading left the old *SysBrief* name in Apps & Features, the Start menu folder, the desktop shortcut and the install directory. The setup now detects a legacy SysBrief registration (per-user and per-machine), runs its uninstaller silently before installing, removes leftover `SysBrief.lnk` / Start-menu group / `SysBrief.exe`, and rewrites a remembered `...\SysBrief` directory or group to `SysLedger`. User data in `%LocalAppData%\ITDeviceReporting` and archived reports are not touched.
- **Diagnostic Settings:** After a diagnostic export, *Open Folder* opens Explorer with the exported ZIP pre-selected.
- **Report Center Search Box Focus & Placeholder Bug (§2.2):** Removed `ThemedTextBox` focus border-thickness jitter, added explicit `SelectionBrush`/`SelectionOpacity`, fixed placeholder alignment and visibility on focus/blur so caret never overlaps placeholder text, prevented accidental full-box selection on empty clicks, and added an inline Clear (`✕`) button + `Escape` shortcut.
- **Report Creation Navigation After Deletion (§2.3):** Wired `ReportCenterView.ReportsDeleted` and `NewReportRequested` to `MainWindow` and `GenerateReportView` so deleting a report clears stale result state immediately, clicking the **Generate Report** tab always returns cleanly to the mode selection home screen when idle, and the Report Center empty state includes a direct **Generate Another Report** action.
- **One-Page Summary Technician Physical Condition & Signature Block (§2.4):** Added a dedicated, print-safe **Physical Condition** (`Good / Minor Wear / Damaged`), **Notes**, **Technician Name**, **Signature**, and **Date** sign-off block to both native `PdfReportGenerator.OnePage` and `HtmlReportGenerator.OnePage` while preserving strict single-page A4 fit (`Page 1 / 1`) on Windows 10 and Windows 11.

### Security
- Hardened `SafeDiagnosticLogger` against credential/token leakage (`Bearer`, API keys, passwords, GitHub tokens) in logs and stack traces.
- **Installer migration hardening:** an elevated (per-machine) setup never executes an uninstall command read from the user-writable `HKCU` hive, and only an existing `unins*.exe` is ever launched for legacy SysBrief removal.
- Extended `SensitiveDataMasker` to redact multi-source `SerialVerification` readings, `Ipv4Addresses`/`Ipv6Addresses`, and `InstalledSoftwareInfo.InstallLocation` user profile paths; guaranteed non-mutating deep-clone masking during Diagnostic ZIP exports.
- `SensitiveDataMasker` also redacts `Handover.TechnicianName` when masking is on (physical condition is kept because it is not personal data).

### Verified
- Release build (`-warnaserror`): **0 Warnings, 0 Errors**.
- Automated xUnit test suite: **188 / 188** passing (79 v0.9.4 tests: software categorization, multi-source serial verification, network classification, one-page technician sign-off 1-page PDF, secret redaction, masked Diagnostic ZIP exports across Entra ID, Domain, and Workgroup scenarios, plus localization-key coverage, version single-source, diff trend/serial/network analysis, Markdown escaping, handover rows in HTML/PDF/DOCX/CSV, NDIS filter-interface exclusion, and reproducible synthetic samples).
- Live zero-network sandboxed CLI smoke tests (`OnePageSummary` + `Standard --software --mask`): **ExitCode = 0**.

## [0.9.3] - 2026-12-15 (Security Hardening, Data Accuracy, Rebrand to SysLedger & Open-Development Transparency · Active Development)

Comprehensive security, reliability, data-accuracy, rebranding, and transparency release addressing all 22 consolidated findings (`F-01` – `F-22`) from Claude's static review and Antigravity's full-layer codebase audit.

### Security
- **Archive Index & File-Open Hardening (`F-01`):** Added `PathSecurity.IsAllowedReportFilePath`, sanitized all paths loaded from `Reports_Index.json` against archive root containment and expected extensions, enforced root + extension validation in `ReportCenterView` (`TryOpenFileWithWarn`, `LoadSelectedPreviewAsync`, `OnCenterOpenFolder` via `ArgumentList`) and `ReportArchiveService.ExportReport` (blocking tampered-index code execution under elevated sessions).
- **Hardened WebView2 Preview Isolation (`F-02`):** Upgraded `NavigationStarting` to exact URI / `#fragment` matching (closing prefix-match bypass), canceled `FrameNavigationStarting` and `DownloadStarting`, denied `PermissionRequested`, blocked external/outbound subresources via `WebResourceRequested`, and disabled host objects, web messaging, autofill, context menus, and browser accelerator keys.
- **Zero-Leak Privacy Masking (`F-03`):** Moved `SensitiveDataMasker.Apply` prior to `HealthEvaluator.Evaluate` with post-evaluation defense-in-depth; added redaction for `StandardFields` (`ActiveUser`, `SerialNumber`), `NetworkSummary`, `RamModules` serials, IPv6 addresses, PnP/USB `DeviceId` & `ContainerId`, `Warnings`, event summaries, `Handover`, and local user-profile JSON paths (via redacted export copy preserving `schemaVersion: 1` and live UI paths).
- **Deterministic SHA-256 HTML CSP & CSS Escaping (`F-19`):** Replaced `script-src 'unsafe-inline'` and inline `onclick` with deterministic `script-src 'sha256-...'` hash CSP, and added `SafeTextEncoder.CssStringEscape` for `@page` print footers.
- **OWASP CSV Formula Hardening (`F-21`):** Added `\t` (TAB) and leading-whitespace formula trigger detection in `SafeTextEncoder.CsvEscape` while preserving pure negative numeric literals (`-1`, `-12.5`).

### Added
- **Rebrand to `SysLedger`:** Adopted the distinct `SysLedger` brand identity (`SysLedger.exe`, `SysLedger-v0.9.3-Setup-win-x64.exe`, `SysLedger-v0.9.3-Portable-win-x64.exe`, `SysLedger-v0.9.3-Slim-win-x64.zip`) after trademark/domain pre-screening, preserving `%LocalAppData%\ITDeviceReporting` and `Documents\IT Device Reporting\Reports` for seamless upgrades.
- **Opt-In Local Network Probe (`F-14`):** Added `ReportOptions.EnableNetworkProbe` / `UserPreferences.EnableNetworkProbe` (default `false` — strictly zero outbound network calls), Settings toggle, `--net-probe` / `--no-net-probe` CLI flags, `CancellationTokenSource(1500)` timeout cancellation, and explicit probe status reporting in HTML and PDF.
- **`SafeProcessRunner` (`F-05`):** Centralized protected-path external process runner draining stdout and stderr asynchronously prior to `WaitForExit` with process-tree termination on timeout and Win32 `CommandLineToArgvW` backslash-safe quoting (`EscapeWindowsArgument`).
- **Negative CLI Flags (`F-12`):** Added `--no-software` and `--no-mask` so user choices survive UAC elevation across different admin accounts and `--silent` overrides saved preferences cleanly.
- **Open-Source Governance & Transparency Docs:** Added `README_TR.md`, `AI_DISCLOSURE.md`, `CODE_OF_CONDUCT.md`, `.github/ISSUE_TEMPLATE/`, `.github/PULL_REQUEST_TEMPLATE.md`, `docs/CODE_REVIEW_FINDINGS.md`, `docs/PATCH_REPORT.md`, `docs/TECHNICAL_ARCHITECTURE.md`, `docs/NAMING_AND_BRANDING_RESEARCH.md`, and `docs/GITHUB_SEO_REPORT.md`.

### Fixed
- **OneDrive Known Folder Move Compatibility (`F-04`):** Replaced raw `FileAttributes.ReparsePoint` rejection with `PathSecurity.IsSymlinkOrJunction` (`FileSystemInfo.LinkTarget != null`), fixing silent export/delete/rename failures inside Windows 11 OneDrive `Documents` while keeping genuine NTFS symlink/junction blocking intact.
- **Turkish PDF Critical Severity Color (`F-07`):** Fixed `ResolveSeverityColors` (`"Kritik".ToUpperInvariant()` ASCII `I` vs Turkish `İ` mismatch) so Turkish `Kritik` findings render in red instead of gray.
- **HTML Table Column Sorting & Unified Filters (`F-08`, `F-19`):** Switched `.sortable` JS to per-table `th.cellIndex` (fixing sorting on 7 of 8 tables) and unified `#globalSearch`, `#findings`, and `#software` filter visibility states.
- **30-Day Event Log Storage/WHEA Coverage (`F-09`):** Split System Event Log into a dedicated `Level=1` Critical pass and a `Level=2`/`Level=3` pass explicitly capturing Disk/Storport (`51, 129, 153, 157`) and WHEA (`17, 19, 47`) warnings.
- **BitLocker WMI Status Mapping (`F-10`):** Fixed `Win32_EncryptableVolume` mapping so Suspended (`ProtectionStatus=0, ConversionStatus=1/4/5`), Decrypting (`ConversionStatus=3`), and Locked/Unknown (`ProtectionStatus=2`) volumes are reported accurately instead of `"Off"`.
- **Multi-Disk SMART Correlation & Reporting (`F-11`):** Correlated `MSStorageDriver_FailurePredictStatus` via `PNPDeviceID`, aligned HTML/DOCX to positional `DiskHealth[i]` (preventing identical-model 2nd disk faults from being hidden), and prevented stressed/warning disks from reporting `"SMART Healthy"`.
- **Headless `--silent` Crash & Zombie Process Protection (`F-06`):** Added top-level `OnStartup` exception handling and ensured `OnDispatcherUnhandledException` never opens modal `MessageBox` in `--silent` mode and exits cleanly with code `1`.
- **Bulk Delete, Rename Rollback & Mutex Lock Safety (`F-13`):** Scoped bulk deletion to visible checked items, captured `idToRename` prior to `await`, added file-move rollback in `RenameReport`, and made `WithArchiveLock` throw `TimeoutException` instead of executing unlocked.
- **Empty Telemetry Scoring (`F-15`):** Fixed `EvaluateOs` returning `100` on empty inputs and rendered `—` / `Insufficient Data` across HTML, PDF, CSV, and DOCX instead of `100 / 100 (Excellent)`.
- **Hardware & Software Accuracy (`F-16`, `F-17`, `F-18`):** Fixed 64-bit `HKCU` user app mislabeling as `"32-bit"`, `D3DKMDT_VOT_INTERNAL` (`0x80000000`) -> `"Internal Panel"` (was `"VGA"`), Bluetooth/USB hub ancestor climbing, `SWD\` GUID serial leakage, 220-byte `DEVMODEW`, unsigned 2–4 GiB GPU VRAM `REG_DWORD`, WUA COM release + 6s timeout + Defender-definition filtering, `MEMORY.DMP` deduplication, isolated Pending Reboot checks, and `WmiClient` failed-query caching.
- **DOCX, CSV, PDF & UI Polish (`F-19`, `F-20`, `F-22`):** Stripped XML 1.0 `U+FFFE`/`U+FFFF`, added OOXML `<w:tblGrid>`, switched `CountPdfPages` to `PdfReader.Open(..., Import)`, hardened `PdfFontResolver`, stabilized CSV `SystemUuid` column alignment, cleaned stale `WebView2-Session\p-*` profiles, clamped dialog dimensions to `WorkArea`, enforced NuGet vulnerability failures in CI/`publish.ps1`, and refreshed `SHA256SUMS.txt` after CI Authenticode signing.

### Verified
- Release build (`-warnaserror`): **0 Warnings, 0 Errors**.
- Automated xUnit test suite: **109 / 109** passing (including new 5-format PII leak & archive security tests).
- NuGet dependency vulnerability scan: **0 vulnerable packages** across all 7 projects.
- Live zero-network sandboxed CLI smoke tests (`SysLedger.exe --silent --mask` in One-Page & Advanced modes): **ExitCode = 0**.

## [0.9.2] - 2026-12-15 (Browser-Independent PDF, 30-Day Diagnostics, Bulk Management & Setup Installer · Active Development)

Major reliability, diagnostics, UX, and distribution milestone removing all external browser dependencies from PDF generation and introducing an Inno Setup Windows installer.

### Added
- **Browser-Independent Native A4 PDF Engine (`PDFsharp 6.2.4`, MIT License):**
  - Completely removed external Microsoft Edge / Google Chrome headless execution and temp browser profiles from `PdfReportGenerator`.
  - Added `PdfFontResolver` loading local TrueType Unicode system fonts (`Segoe UI` / `Arial` / `Tahoma` / `Consolas`) with embedded Turkish glyphs, embedded logo, crisp multi-page pagination with repeating table headers, orphan-heading prevention, `Page X / Y` footers, and a strictly single-page A4 One-Page Summary layout.
  - Works offline on Windows 10, Windows 10 LTSC, GPO-locked endpoints, Edge-less installations, and Windows 11.
- **30-Day System Diagnostics, BSOD/Minidump, Windows Update & Pending Reboot Analysis:**
  - Replaced 14-day classic `EventLog` scans with fast server-side XPath `EventLogReader` queries over a **30-day** window distinguishing Critical (`Level=1`) vs Error (`Level=2`) events across Kernel-Power 41 / EventLog 6008, BugCheck 1001, Storage/NTFS errors, WHEA hardware errors, Service Control Manager crashes (`7031`/`7034`/`7023`), and display driver TDR resets — listing up to 25 deduplicated high-impact events in HTML and PDF.
  - Added read-only local metadata inspection of `C:\Windows\Minidump` and `C:\Windows\MEMORY.DMP` (total count, last 30 days count, latest timestamp, size, and clear notice that deep stack analysis requires local WinDbg; never uploaded externally).
  - Added strictly offline (`Online = false`) Windows Update & Patch analysis combining `Win32_QuickFixEngineering` installed KBs, Auto Update registry detect/install timestamps (with check-to-install day delta), and offline WUA cache.
  - Added detailed Pending Reboot indicator breakdown (`Component Based Servicing`, `Windows Update`, `UpdateExeVolatile`, and informational `PendingFileRenameOperations` count).
  - Added 4-state health status classification (`Good` / `Needs Attention` / `Critical` / `Insufficient Data`) alongside the 0–100 score and explicit impact factors.
- **Report Center Bulk Selection & Deletion (`Raporlarım`):**
  - Added per-card checkboxes, Select All / Clear Selection tri-state control, live selected count badge, single-lock atomic batch delete (`ReportArchiveService.DeleteReports`), and double-safe confirmation warnings (`DefaultResult = No`) when deleting multiple or all reports.
- **Redesigned Settings Window (`SettingsWindow`):**
  - Rebuilt Settings into a resizable, scrollable, card-grouped Fluent layout with vector icons, Fluent toggle switches, and a fixed row-aligned 2-column Appearance & Language grid (eliminating the wrapped-label ComboBox misalignment).
- **Secure Single-Shot Startup Version Check (`UpdateCheckService`, `UpdateDialog`):**
  - Performs at most one HTTPS `GET` request on startup (controllable in Settings, disabled in `--silent` CLI) against the pinned GitHub Releases API with strict TLS validation, zero telemetry, 5-second timeout, and non-intrusive update banner.
  - Intentionally directs users to the official GitHub Release page (`ExternalLinkGuard`) instead of auto-executing unsigned binaries without an independent Authenticode signature chain.
- **Responsive UI/UX Revision & Unified SysBrief Branding (`v0.9.2`):**
  - Rebuilt **Generate Report** mode cards with colored top accents, crisp high-contrast typography, structured vector-checkmark feature lists, and dynamic 3/2/1-column responsive layout.
  - Redesigned **Report Center** cards with left selection accents, mode badges, individual format pills (`PDF`, `HTML`, `JSON`, `CSV`, `DOCX`), wrapping action buttons, and adaptive side-by-side / stacked layout for half-screen and narrow windows.
  - Made the **MainWindow** top header fully responsive (`MinWidth="640"`) with adaptive navigation strip placement so tabs and utility buttons never overlap on half-screen windows or 125%/150% DPI scaling.
  - Rebuilt the **Settings > Central Reports Archive Folder** card with a DPI-safe non-clipping path input, live folder accessibility status pill, direct **Open Folder** button, and inline status notifications.
  - Standardized branding to **SysBrief** across window titles, installer (`SysBrief-v0.9.2-Setup-win-x64.exe`), shortcuts, release assets, and documentation, and removed unused duplicate logo PNGs.
- **Windows Installer (`SysBrief-v0.9.2-Setup-win-x64.exe`):**
  - Added `build/installer.iss` (Inno Setup 6, Turkish + English wizard, selectable install directory, Start Menu + optional Desktop shortcut, least-privilege `lowest` default with admin override dialog, preserving user settings and report archives across upgrades and uninstallation) plus unified `SHA256SUMS.txt`.

### Fixed
- **Windows 10 Installed Applications Visibility & Completeness:**
  - Changed `UserPreferences.IncludeInstalledSoftware` and `ReportOptions.IncludeInstalledSoftware` default to `true` so fresh Windows 10/11 installations capture installed apps out of the box.
  - Extended `WindowsCoreInventoryCollector` to scan all 4 Uninstall registry views (`HKLM` 64-bit, `HKLM` 32-bit, `HKCU` 64-bit, `HKCU` 32-bit), added `QuietDisplayName` and `VersionMajor.VersionMinor` fallbacks, inferred per-user architecture (`64-bit` / `32-bit`), detected `MSI` vs `EXE`, and added the **Architecture** column to HTML, PDF, CSV, and DOCX tables.
- **HTML Report Filter Scope Bug:** Scoped Findings severity filter buttons to `#findings .filter-btn` so clicking Installed Software scope filters no longer hides rows in the Findings table.
- **NuGet Transitive Security Pinning:** Explicitly pinned `System.Security.Cryptography.Pkcs` to `11.0.1` alongside `PDFsharp 6.2.4`, maintaining **0 NuGet vulnerabilities** across all 7 projects.

### Verified
- Release build (`-warnaserror`): **0 Warnings, 0 Errors**.
- Automated xUnit test suite: **102 / 102** passing.

## [0.9.1] - 2026-12-15 (Windows 10 Field Fixes & Software Report Redesign · Active Development)

Targeted quality, accuracy, PDF pagination, and UX release driven by multi-disk Windows 10 compatibility validation.

### Fixed (6 Windows 10 Field Findings)
- **Standard Mode Disk Table SMART Column:** Omitted the `SMART Telemetry` column in Standard mode (where SMART probes are intentionally not executed) so healthy drives are no longer mislabeled as `Unverified (Unavailable)`.
- **Storage Vendor Inference:** Added bus/interface tokens (`NVMe`, `SCSI`, `ATA`, `SATA`, `IDE`, `RAID`, `USB`) to generic storage driver manufacturers and expanded source-generated hardware model-prefix recognition (`ST*`, `WD*`, `MZ*`, `HFM*`, `KBG*`, `CT*`, `MTFD*`, etc.) so drives with generic bus labels or prefix-coded model identifiers resolve accurately to their verified vendor.
- **One-Page Multi-Volume & System Disk Accuracy:** Single-page A4 reports now display up to 6 fixed disk volumes compactly (adding `+N` when more exist), identify the physical OS (`C:`) disk via `MSFT_Partition.DiskNumber` in a single query (`System Disk SN (C:)`), aggregate multi-disk health summaries, and format top KPI cards with clean 2-line wrapping instead of awkward ellipsis truncation.
- **PDF Pagination, Empty Network Cells & Narrow Wrapping:** Replaced blank grey `<code></code>` boxes in empty Gateway/DNS cells with muted `—`; kept short serials, MACs, Gateways, and Findings detected-value chips intact without mid-word/single-digit line splits; wrapped zero-warning notices and footers in a compact `closing-block` to eliminate almost-empty trailing PDF pages.
- **Custom-Built Desktop vs OEM Classification:** Expanded `HardwareValueValidator.IsCustomBuiltSystem` to recognize retail desktop motherboard patterns when the system serial number is absent/placeholder, while preserving serialized OEM laptops and workstations as `OEM System`.
- **Quick Option Toggles on Home Screen:** Replaced hidden read-only badges with always-visible, interactive pill toggles (**Installed Apps**, **Mask Sensitive Data**, **Include DOCX**) directly inside the Home status card, persisted immediately and synced with Settings.

### Improved
- **Redesigned Installed Applications Report (HTML, PDF, CSV & DOCX):**
  - Scans 64-bit HKLM, 32-bit HKLM, and HKCU explicitly (`RegistryView.Registry64` / `Registry32`), merges duplicate entries sharing the same application name to retain richer metadata, uses exact `^KB\d{6,8}$` hotfix filtering, and normalizes `InstallDate` into ISO-8601 (`yyyy-MM-dd`).
  - Redesigned HTML/PDF `#software` section with an executive 3-metric summary strip (Total Apps, Unique Publishers, With Version), top publishers chips, offline inline search + System/User scope filter pills, zebra-striped fixed-layout table optimized for 150+ applications, and placed as a clean appendix after Findings & Recommendations in Advanced mode.
  - Added full Installed Software table export to both **CSV** and **DOCX** outputs for complete format parity.
- **Code & Build Optimizations:** Moved deterministic disk-vendor and install-date helpers to `HardwareValueValidator` with `[GeneratedRegex]`, added `PDF` warning entries to `SafeDiagnosticLogger`, and moved temp staging cleanup in `build/publish.ps1` into a `finally` block.
- **Automated Test Suite:** Expanded from 92 to **98 / 98** passing xUnit tests with **0 warnings** (`-warnaserror`) and **0 NuGet vulnerabilities**.

## [0.9.0] - 2026-12-15 (Initial Public Preview · Active Development)

First public GitHub release of **SysBrief**, built on top of Mustafa Gültekin's Windows IT Device Reporting desktop architecture and earlier single-sheet PowerShell/BAT reporting workflows.

### Reporting & Analysis
- **Three Reporting Modes:**
  - **One-Page Summary Report:** Strict single-page A4 PDF + HTML + JSON + CSV executive summary with embedded logo, 4-card KPI strip, 6-card hardware/security grid, and technician physical inspection sign-off line.
  - **Standard Reporting:** Complete core hardware, OS, licensing, storage, network, and security inventory.
  - **Advanced Reporting:** Active peripheral discovery (`CfgMgr32` present-only, EDID monitors, docking/power, HID, USB), health telemetry (SMART, Event Logs, services, battery wear, GPU temperatures), deterministic 0–100 health score with an independent **Data Coverage (%)** metric, severity-ranked findings, and optional installed software summary (`--software`).
- **Print-Ready Sandboxed A4 PDF Engine (`PdfReportGenerator`):** Converts offline HTML to A4 PDF via local Microsoft Edge/Chrome headless mode while keeping Chromium's sandbox enabled, supporting both Standard User and Elevated Administrator sessions (`--do-not-de-elevate --edge-skip-compat-layer-relaunch`).
- **Machine-Readable JSON & Two-Report Diff (`JsonReportGenerator`, `ReportDiffService`, `ReportDiffWindow`):** Schema-versioned (`schemaVersion: 1`) snapshots with built-in side-by-side comparison across hardware, storage, battery, BIOS/OS, security controls, health score, findings, and installed software.
- **Headless Silent CLI (`--silent`):** Unattended background reporting for GPO, Intune, and SCCM with `--mode`, `--lang`, `--out`, `--software`, `--mask`, `--docx`, `--no-docx`, `--autorun`, and `--choose-lang`.
- **Corporate / Handover Metadata Foundation (`CorporateHandoverMetadata`):** Ready-to-use data model and HTML/PDF/JSON templates for a future optional handover UI form.

### Desktop UI & Experience
- **Report Center (`Raporlarım`):** Centralized archive (`PDF/`, `HTML/`, `Archive/`, `Reports_Index.json`) with WebView2 in-app PDF/HTML preview (elevation-isolated user-data profiles to prevent `0x8007139F` locks), zoom controls, search, rename, export, Explorer reveal, compare, and root-contained delete.
- **Light Mode & Dark Mode:** Runtime theme switching (`Ctrl+T`) across all windows, dialogs, ComboBoxes, and native Windows 10/11 immersive dark title bars (`DwmSetWindowAttribute`), decoupled from print-friendly Light reports.
- **Bilingual (`tr-TR` / `en-US`):** First-run language picker (remembered automatically) and instant top-bar `TR/EN` switching.
- **Productivity Polish:** Keyboard shortcuts (`Ctrl+F`, `Ctrl+T`, `F5`, `Esc`), active option status pills (`Masked`, `Software`, `DOCX`), and one-click output folder path copying.

### Security & Quality
- **Read-Only, Least-Privilege Design:** `asInvoker` startup, whitelisted UAC arguments (`CommandLineGuard`), protected binary verification (`System32` / `Program Files`), NTFS symlink/junction checks, cross-process `Mutex` archive locking, strict HTML `Content-Security-Policy`, WebView2 URI allowlisting, CSV formula neutralization, privacy masking (`--mask`), stale temp cleanup, and privacy-safe rotating logs.
- **Verified Build & Test Suite:** Clean `-warnaserror` Release build, **92 / 92** xUnit tests passing, 0 NuGet vulnerabilities, and distribution packaging (`SysBrief-v0.9.0-Portable-win-x64.exe` + `SysBrief-v0.9.0-Slim-win-x64.zip` + SHA-256 checksums).
