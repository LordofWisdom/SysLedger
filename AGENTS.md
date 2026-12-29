# AGENTS.md

SysLedger is an offline WPF program (.NET 10, Windows) that reads a computer and writes reports and handover forms. These are the conventions that the code does not show by itself.

## Commands

```powershell
powershell -ExecutionPolicy Bypass -File build/dev.ps1 test                  # Debug build and all tests
powershell -ExecutionPolicy Bypass -File build/dev.ps1 test -Filter Masking  # tests whose name contains the text
powershell -ExecutionPolicy Bypass -File build/dev.ps1 check                 # what CI checks
powershell -ExecutionPolicy Bypass -File build/dev.ps1 silent                # masked report without a window, prints the result file
```

A change is done when `check` ends with exit code 0.

## Rules

- **Read-only.** Collectors read the computer. External tools run through `SafeProcessRunner`.
- **Offline.** The update check and the network test are opt-in. Everything else works without a network.
- **Honest values.** A value that could not be read stays `Unverified`, `Unavailable` or empty, with a collection warning.
- **Synthetic data.** Tests, docs, screenshots and commits use `CORP-LT-07`, `PF4X9012-DEMO`, `Demo Technician`, `Demo User`, `Example Holding Ltd`.
- **New report field:** give it a masking decision. `MaskingFieldInventoryTests` fails until it has one.
- **New text:** add the key to `en-US.json` and `tr-TR.json`.
- **New window or color:** follow `docs/UI_DESIGN.md`. `InterfaceRulesTests`, `ThemeContrastTests` and `ITDeviceReporting.App.Tests` check it.
- **Paths of users:** `%LocalAppData%\ITDeviceReporting` and `Documents\IT Device Reporting\Reports` keep their names, or updates lose data.
- **Version:** only `<Version>` in `Directory.Build.props`.
- **PDFsharp** stays on 6.2.x because of the license (`THIRD_PARTY_NOTICES.md`).

## Gotchas

- Start the Debug build with `dev.ps1 run`. It uses its own settings folder; a Release build uses the real settings of the person at the computer.
- `build/publish.ps1` empties `dist/`. Pass `-OutputRoot` to keep the packages that are there.
- `ITDeviceReporting.Tests` cannot see Windows code. Tests of `DataCollection` and `Application` go into `ITDeviceReporting.App.Tests`.
- To look at a window, let the tests save pictures (`docs/DEVELOPMENT.md`, Tests and Pictures).
- The program has no console. Read the exit code and the `--result` file (`docs/AUTOMATION.md`).
- `.cs` and `.xaml` use CRLF, `.json` and `.md` use LF.

## Needs the maintainer

Push, merge, tag, release and repository settings happen after an explicit yes. History is never rewritten; undo with a new commit (`docs/ROLLBACK.md`).

## Read when

- changing how data flows, the score or the archive: `docs/TECHNICAL_ARCHITECTURE.md`
- changing masking, logs or anything stored: `PRIVACY.md`, `SECURITY.md`
- changing forms or tags: `docs/HANDOVER_TEMPLATES.md`
- preparing a release: `docs/DEVELOPMENT.md`
