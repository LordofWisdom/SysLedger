# User Interface Guide — SysLedger

How the windows are built and which rules they follow. It describes the current branch, including changes listed under `[Unreleased]` in [CHANGELOG.md](../CHANGELOG.md). For the code behind it see [TECHNICAL_ARCHITECTURE.md](TECHNICAL_ARCHITECTURE.md).

## 1. Who It Is For

An IT technician who opens the program a few times a week, often with somebody waiting. The common path is short: **create a report → open it → make a handover form**. Everything else stays available but out of the way.

```mermaid
flowchart LR
    H["Home<br/>choose a report type"] -->|"one click"| P["Progress"]
    P --> R["Your report is ready"]
    R -->|"main action"| O["Open Report"]
    R --> F["Create Handover Form"]
    R --> C["Report Center"]
    H -->|"last report"| C
    C --> O
    C --> F
    C --> D["Compare two reports"]
    C --> M["More: PDF, browser, folder,<br/>copy, rename, delete"]
    F --> W["Word form + register entry"]
```

## 2. Rules

1. **One main action per screen.** Only one button is filled. Rare actions are in the *More* menu.
2. **Buttons say what happens.** “Delete 2 Reports”, not “Yes”.
3. **Nothing dangerous on Enter.** When something would be lost, the focus is on *Cancel*, the action button is red, and Escape changes nothing.
4. **Show it when it matters.** The three-step guide appears only while there is no report, bulk buttons only while reports are ticked, a status label only when something is wrong.
5. **No false praise, no guesses.** A value that could not be read is `Unverified` / `Doğrulanamadı`. An empty warning list is not the same as a complete report, so the two are worded differently.
6. **Color is never the only signal.** Every colored label also has text or an icon.
7. **Both languages, both themes, small windows.** Every change is checked in Turkish and English, light and dark, and at a narrow width.

## 3. Screens

| Screen | File | Main action | Shown only when needed |
| --- | --- | --- | --- |
| Home | `Views/GenerateReportView.xaml` | *Generate Standard Report* | guide (no report yet), last report, handover fields |
| Progress | same view | — | notes box (when there is a note), *Cancel* |
| Result | same view | *Open Report* | list of collection warnings |
| Report Center | `Views/ReportCenterView.xaml` | *Open Report* | bulk buttons, *Clear search*, status label |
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
| `AppDialog.Choose` | two ways forward plus *Cancel*, optional check box (“do not ask again until the app closes”) |

Kinds: `Info`, `Success`, `Warning`, `Danger`. `Danger` turns the action button red and puts the focus on *Cancel*.

## 5. Colors and Controls

Colors are named by role in `Themes/LightTheme.xaml` and `Themes/DarkTheme.xaml`; controls take them with `DynamicResource`, so switching the theme needs no restart. Both files must contain the same names.

| Role | Light | Dark |
| --- | --- | --- |
| Window background, `AppBgBrush` | `#F1F5F9` | `#0A101F` |
| Card, `SurfaceBrush` | `#FFFFFF` | `#121E33` |
| Text, `TextPrimaryBrush` | `#0F172A` | `#F1F5F9` |
| Secondary text, `TextMutedBrush` | `#52647A` | `#A8B8CD` |
| Main button, `PrimaryButtonBrush` | `#1D4ED8` | `#2563EB` |
| Main button under the mouse, `PrimaryHoverBrush` | `#1E40AF` | `#1D4ED8` |
| Input outline, `InputBorderBrush` | `#7488A0` | `#6C84A8` |
| Keyboard focus, `FocusRingBrush` | `#3478EC` | `#3B82F6` |
| Dangerous action, `DangerSolidBrush` | `#B91C1C` | `#DC2626` |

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
