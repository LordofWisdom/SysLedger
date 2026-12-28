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
    H -->|"last report"| S
    R --> C["Report Center"]
    H -->|"last report"| C
    C --> O
    C --> S
    C --> F
    C --> D["Compare two reports"]
    C --> M["More: PDF, browser, folder,<br/>copy, rename, delete"]
    F --> W["Word form + register entry"]
```

## 2. Rules

1. **One main action per screen.** Only one button is filled. Rare actions are in the *More* menu.
2. **Buttons say what happens.** “Delete 2 Reports”, not “Yes”.
3. **Nothing dangerous on Enter.** When something would be lost, the focus is on *Cancel*, the action button is red, and Escape changes nothing.
4. **Show it when it matters.** Options and single files are folded away with a line that says what is inside, bulk buttons only while reports are ticked, a status label only when something is wrong.
5. **Do not ask before the work.** The report starts with one click. What needs a decision, such as administrator rights, is offered on the result screen, where it is clear what is missing.
6. **Everyday words.** "Hide identifying data", not "mask". Technical terms stay where a technician looks for them.
7. **No false praise, no guesses.** A value that could not be read is `Unverified` / `Doğrulanamadı`. An empty warning list is not the same as a complete report, so the two are worded differently.
8. **Color is never the only signal.** Every colored label also has text or an icon.
9. **Both languages, both themes, small windows.** Every change is checked in Turkish and English, light and dark, and at a narrow width.

### Look

- **Neutral surfaces, color for meaning.** Navy and blue come from the logo and mark the main action, links and the selected state. Icons take the text color.
- **Group with space and hairlines, not with boxes in boxes.** The three reports are one list with one button below it.
- **A setting that is on or off is a switch** with its state in words. A choice between views is a segmented control.
- **One type scale:** page title 22 to 26, section 15 to 18, text 12.5 to 13.5, never below 12. SemiBold for emphasis; no capital-letter labels.
- **The preview of a report is a real window** that WPF cannot clip. Give it a star-sized row, never a minimum height.

`InterfaceRulesTests` checks the parts of this that can be read from the files.

## 3. Screens

| Screen | File | Main action | Shown only when needed |
| --- | --- | --- | --- |
| Home | `Views/GenerateReportView.xaml` | *Create Report* | options, handover fields, last report; the contents list needs 820 px |
| Progress | same view | — | notes box (when there is a note), *Cancel* |
| Result | same view | *Open Report* | administrator note, collection warnings, single files |
| Report Center | `Views/ReportCenterView.xaml` | *Open Report* | bulk buttons, *Clear search*, status label |
| Share | `ShareReportWindow.xaml` | *Copy Report* | status line after each action |
| Handover form | `HandoverFormWindow.xaml` | *Create Form* | end date, return reason, own form |
| Comparison | `ReportDiffWindow.xaml` | — | filters |
| Settings | `SettingsWindow.xaml` | *Save* | developer options |

**Report Center keys:** Enter or double click opens the report, F2 renames, Delete asks before deleting, right click opens the same menu as *More*.

## 4. Messages

All messages use `AppDialog`. Two system message boxes remain in `App.xaml.cs`, for errors so early or so severe that the themes may not be available.

| Call | Use |
| --- | --- |
| `AppDialog.Inform` | something finished or failed, one button |
| `AppDialog.Confirm` | one action that can be cancelled; pass the action name |

Kinds: `Info`, `Success`, `Warning`, `Danger`. `Danger` turns the action button red and puts the focus on *Cancel*.

## 5. Colors and Controls

Colors are named by role in `Themes/LightTheme.xaml` and `Themes/DarkTheme.xaml`; controls take them with `DynamicResource`, so switching the theme needs no restart. Both files must contain the same names.

| Role | Light | Dark |
| --- | --- | --- |
| Window background, `AppBgBrush` | `#F5F5F7` | `#1C1C1E` |
| Card, `SurfaceBrush` | `#FFFFFF` | `#28282B` |
| Text, `TextPrimaryBrush` | `#1D1D1F` | `#F0F0F3` |
| Secondary text, `TextMutedBrush` | `#5C5C64` | `#B0B0B8` |
| Main button, `PrimaryButtonBrush` | `#0F3560` | `#0B78B7` |
| Main button under the mouse, `PrimaryHoverBrush` | `#17497F` | `#086496` |
| Input outline, `InputBorderBrush` | `#83838C` | `#85858F` |
| Keyboard focus, `FocusRingBrush` | `#0369A1` | `#66B6E6` |
| Dangerous action, `DangerSolidBrush` | `#B3261E` | `#C4322B` |

`ThemeContrastTests` fails the build when text falls below 4.5 : 1 or an input outline or the focus ring below 3 : 1 (WCAG 2.2, 1.4.3 and 1.4.11), or when a name exists in only one theme. This checks the listed color pairs; it is not a complete accessibility audit.

Shared styles are in `Themes/Controls.xaml`. Do not put shadow effects on containers with text: WPF then draws the text as a picture and it looks blurred.

## 6. Accessibility

- Buttons that show only an icon, and list entries, have a name for screen readers (`AutomationProperties.Name`).
- Labels are linked to their fields (`Label.Target` or `AutomationProperties.LabeledBy`).
- Keyboard focus is drawn as a colored ring (`FocusRing`) that is visible in both themes. `ThemeContrastTests` fails when a clickable style has none.
- **Not tested yet:** a real screen reader, Windows high contrast, display scaling above 100 %. See [TEST_REPORT.md](TEST_REPORT.md).

## 7. Checklist for a New Screen

- [ ] One filled button, named after what it does
- [ ] All text in `en-US.json` and `tr-TR.json`
- [ ] Colors only from the themes, no fixed values
- [ ] Usable at 660 px width, nothing cut off in either language
- [ ] Works with the keyboard; Escape closes without changes
- [ ] Names for icon buttons and lists
- [ ] Errors say what happened and what to do next
