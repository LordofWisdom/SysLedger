# User Interface Guide — SysLedger

How the windows are built and which rules they follow. Changes are listed in [CHANGELOG.md](../CHANGELOG.md). For the code behind it see [TECHNICAL_ARCHITECTURE.md](TECHNICAL_ARCHITECTURE.md).

## 1. Who It Is For

Two people: an IT technician who opens the program a few times a week, often with somebody waiting, and an employee who was asked to "send a report of your computer" and sees the program for the first time. The common path is short enough for both: **create a report → open or share it**. Everything else stays available but out of the way.

```mermaid
flowchart LR
    H["Home<br/>one choice, one button"] --> P["Progress"]
    P --> R["Your report is ready"]
    R -->|"main action"| O["Open Report"]
    R --> S["Share<br/>copy, mail, save, folder"]
    R --> F["Create Handover Form"]
    R --> D["This Computer<br/>live figures, score, findings"]
    H --> D
    H -->|"recent reports"| L["Reports<br/>list and preview"]
    L --> O
    L --> S
    L --> F
    L --> C["Compare two reports"]
    L --> M["More: PDF, browser, folder,<br/>copy, rename, delete"]
    F --> W["Word form + register entry"]
```

## 2. The Idea: a Ledger

The program is a ledger of computers, so the window looks like one.

- **Cover:** the navy title bar and navigation, in the color of the logo. It stays the same in the light and the dark theme.
- **Page:** everything a person reads lies on one page beside it. The chosen entry of the navigation belongs to the page, so it is clear where you are.
- **Line of entries:** on *Home* a thin line runs from the new report down through the earlier ones. Each report is an entry with its day and a dot in the color of its kind.

This is the only decoration. Everything on the page is plain text, space and hairlines.

| Page | Question it answers |
| --- | --- |
| **Home** | Which report do you need? The state of this computer stands beside it. |
| **This Computer** | How is this computer doing? Live figures now, the rest from the last report, with its date. |
| **Reports** | Where is that report? Search, filter, preview, share, compare. |

## 3. Rules

1. **One main action per screen.** Only one button is filled. Rare actions are in the *More* menu.
2. **Buttons say what happens.** “Delete 2 Reports”, not “Yes”.
3. **Nothing dangerous on Enter.** When something would be lost, the focus is on *Cancel*, the action button is red, and Escape changes nothing.
4. **Show it when it matters.** Options and single files are folded away with a line that says what is inside, bulk buttons only while reports are ticked, a note only when something is wrong.
5. **Do not ask before the work.** The report starts with one click. What needs a decision, such as administrator rights, is offered on the result screen, where it is clear what is missing.
6. **Everyday words.** "Hide identifying data", not "mask". Technical terms stay where a technician looks for them.
7. **No false praise, no guesses.** A value that could not be read is `Unverified` / `Doğrulanamadı`. A value from an earlier report shows when it was read. An empty list of findings is not the same as a complete report, so the two are worded differently.
8. **Color is never the only signal.** Every colored label also has text or an icon.
9. **Both languages, both themes, small windows.** Every change is checked in Turkish and English, light and dark, and at a narrow width.

### Look

- **Color has a job.** Blue marks what can be pressed or is chosen. Teal, blue and orange name the kind of report. Red, amber and green stay for findings and results. Everything else is ink on paper.
- **Group with space and hairlines, not with boxes in boxes.**
- **A setting that is on or off is a switch** with its state in words. A choice between a few views is a row of buttons with one pressed.
- **One type scale:** page title 26, section 18, emphasis 14, text 12.5 to 13.5, never below 12. No capital-letter labels.
- **Movement answers an action** and is short. When animations are switched off in Windows, there is none.
- **The preview of a report is a real window** that WPF cannot clip. Give it a star-sized row, never a minimum height.

`InterfaceRulesTests` checks the parts of this that can be read from the files.

### Widths

The window is at least 640 × 520. `MainViewModel.Width` holds the class of the window:

| Class | Window width | Navigation | Reports |
| --- | --- | --- | --- |
| Narrow | below 800 | icons only | list without preview, buttons below it |
| Medium | 800 to 1119 | smaller | smaller list beside the preview |
| Wide | from 1120 | full | full list beside the preview |

*Home* and *This Computer* decide by themselves: `Beside` (`Controls/Panels.cs`) puts the second column below the first when there is no room for both, and `FlowGrid` changes the number of columns.

## 4. Screens

| Screen | File | Main action | Shown only when needed |
| --- | --- | --- | --- |
| Frame | `Views/Shell.xaml` | — | note about a new version or a folder that is out of reach |
| Home | `Views/HomePage.xaml` | *Create Report* | extras, handover fields (`HandoverPanel.xaml`), recent reports |
| Progress | same page | — | *Cancel*, note |
| Result | same page | *Open Report* | administrator note, things that could not be read, single files |
| This Computer | `Views/DevicePage.xaml` | *Create Report*, while there is no report | findings, parts of the score |
| Reports | `Views/ReportsPage.xaml` | *Open* | bulk buttons, *Clear search*, preview |
| Share | `ShareReportWindow.xaml` | *Copy Report* | result of each action |
| Handover form | `HandoverFormWindow.xaml` | *Create Form* | end date, return reason, own form |
| Comparison | `ReportDiffWindow.xaml` | — | filters |
| Settings | `SettingsWindow.xaml` | *Save* | developer options |

All pages share `MainViewModel`; a page contains no logic of its own.

### Keys

| Key | Action |
| --- | --- |
| Ctrl+1, Ctrl+2, Ctrl+3 | Home, This Computer, Reports |
| Ctrl+N | new report |
| Ctrl+F | search in the reports |
| Ctrl+T | light or dark |
| F5 | read the list of reports again |
| Enter, F2, Delete in the list | open, rename, delete (asks first) |
| Escape | close a window without changes |

## 5. Messages

All messages use `AppDialog`. Two system message boxes remain in `App.xaml.cs`, for errors so early or so severe that the themes may not be available.

| Call | Use |
| --- | --- |
| `AppDialog.Inform` | something finished or failed, one button |
| `AppDialog.Confirm` | one action that can be cancelled; pass the action name |

Kinds: `Info`, `Success`, `Warning`, `Danger`. `Danger` turns the action button red and puts the focus on *Cancel*.

## 6. Colors and Controls

Colors are named by role in `Themes/LightTheme.xaml`, `DarkTheme.xaml` and `HighContrastTheme.xaml`; controls take them with `DynamicResource`, so switching the theme needs no restart. All three files must contain the same names. The third one has no colors of its own: it uses those of the contrast theme that the person chose in Windows, and it goes before the other two while such a theme is on.

| Role | Light | Dark |
| --- | --- | --- |
| Cover, `CoverBrush` | `#0D2A4A` | `#081627` |
| Page, `SurfaceBrush` | `#FFFFFF` | `#121D2B` |
| Quiet area on the page, `SurfaceAltBrush` | `#F4F7FB` | `#182637` |
| Text, `TextPrimaryBrush` | `#16263A` | `#E4ECF4` |
| Secondary text, `TextMutedBrush` | `#4F6072` | `#A6B5C5` |
| Main button, `PrimaryButtonBrush` | `#0B5FA8` | `#1F74BD` |
| Input outline, `InputBorderBrush` | `#76879A` | `#7E92A8` |
| Keyboard focus, `FocusRingBrush` | `#0B5FA8` | `#8CC4F7` |
| Dangerous action, `DangerSolidBrush` | `#B3261E` | `#B3261E` |
| One-Page Summary, `KindPageBrush` | `#0E7780` | `#56B7BF` |
| Standard report, `KindStandardBrush` | `#0B5FA8` | `#6FB1EE` |
| Advanced report, `KindAdvancedBrush` | `#A94C16` | `#E59C68` |

`ThemeContrastTests` fails the build when text falls below 4.5 : 1 or an input outline or the focus ring below 3 : 1 (WCAG 2.2, 1.4.3 and 1.4.11), or when a name exists in only one theme. This checks the listed color pairs; it is not a complete accessibility audit.

Styles of buttons, fields and lists are in `Themes/Controls.xaml`, the larger parts of a page in `Themes/Parts.xaml`, icons and drawn controls (score ring, line of entries) in `Controls/`. Do not put shadow effects on containers with text: WPF then draws the text as a picture and it looks blurred.

## 7. Accessibility

- Buttons that show only an icon, and list entries, have a name for screen readers (`AutomationProperties.Name`). A button in a row also names its report.
- Labels are linked to their fields (`Label.Target` or `AutomationProperties.LabeledBy`).
- The steps of a running report and its result are announced (`Controls/Announce.cs`).
- Keyboard focus is drawn as a colored ring (`FocusRing`) that is visible in both themes. `ThemeContrastTests` fails when a clickable style has none.
- **Not tested yet:** a real screen reader, a real contrast theme of Windows, display scaling above 100 %. See [TEST_REPORT.md](TEST_REPORT.md).

## 8. Checklist for a New Screen

- [ ] One filled button, named after what it does
- [ ] All text in `en-US.json` and `tr-TR.json`
- [ ] Colors only from the themes, no fixed values
- [ ] Usable at 640 px width, nothing cut off in either language
- [ ] Works with the keyboard; Escape closes without changes
- [ ] Names for icon buttons and lists
- [ ] Errors say what happened and what to do next

`ITDeviceReporting.App.Tests` opens the real pages and windows outside the screen. It can also save pictures of them for a look, see [DEVELOPMENT.md](DEVELOPMENT.md#tests-and-pictures-of-the-windows).
