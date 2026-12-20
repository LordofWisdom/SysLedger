# SysLedger v0.9.5 — Release Notes

**Release Type:** Privacy-Safe Masking, Offline-by-Default Update Check & Release Hygiene (`Active Development`)  
**Target Platform:** Windows 10 / Windows 11 (`x64`)  
**License:** MIT License  

Previous release notes: [CHANGELOG.md](https://github.com/LordofWisdom/SysLedger/blob/main/CHANGELOG.md) and the [v0.9.4 release page](https://github.com/LordofWisdom/SysLedger/releases/tag/v0.9.4).

---

## Highlights

- **Masked reports no longer reveal the computer or the organization (`--mask` / Settings toggle):**
  - In v0.9.4, the computer name was still written into masked output file names, the HTML `<title>` and `Reports_Index.json`.
  - It is now replaced everywhere by a keyed alias such as `HOST-1A2B3C`. Reports from the same installation keep the same alias, so they stay comparable.
  - The alias comes from a random per-installation key in `%LocalAppData%\ITDeviceReporting\mask-alias.key`. The key is never written into a report, so the real name cannot be recovered by trying likely host names.
  - Domain names, Microsoft Entra tenant names and account prefixes (`CORP\user` → `***\***`) are masked too, including inside free-text fields.
  - The Windows default workgroup name `WORKGROUP` is kept, because it identifies nobody.
- **Update check is off by default for new installations:**
  - A fresh install makes no network call at all.
  - Users who enabled the check earlier keep their setting. You can turn it on in Settings.
- **Release hygiene:**
  - The version number now lives in one place (`Directory.Build.props`), and the packaging script refuses a mismatching version.
  - PDFsharp stays on the MIT-licensed 6.2.x line. PDFsharp 6.5.0 and later are AGPL / commercial and stop working without a license key.
  - A written release checklist and manual smoke test are now part of `docs/DEVELOPMENT.md`.
- **Dependencies and CI:**
  - GitHub Actions moved off the deprecated Node.js 20 runtime: `checkout` v7, `setup-dotnet` v6, `upload-artifact` v7.
  - Test-only packages were updated: Test SDK 18, xUnit runner 4, coverlet 10.
  - `SECURITY.md` now describes the supply-chain checks: CI gates, CodeQL code scanning and Dependabot.

---

## Distribution Packages

- `SysLedger-v0.9.5-Setup-win-x64.exe` — Windows x64 installer (Inno Setup 6, Turkish/English wizard, least-privilege default).
- `SysLedger-v0.9.5-Portable-win-x64.exe` — Self-contained single-file portable executable (no external .NET runtime required).
- `SysLedger-v0.9.5-Slim-win-x64.zip` — Framework-dependent archive (requires .NET 10 Desktop Runtime x64).
- `SHA256SUMS.txt` — Unified SHA-256 verification manifest.

> **Verification Transparency:**
> - **Passed:**
>   - Release build (`-warnaserror`, 0 warnings).
>   - Automated xUnit suite (**203 / 203 passing**).
>   - NuGet vulnerability scan (0 vulnerabilities).
>   - GitHub CI and CodeQL.
>   - Live Windows 11 (x64) `--silent --mask` CLI runs in all three modes: the real computer name appeared in no output file name or content.
> - **Covered by unit tests only:** Domain masking, because the test machine is in a workgroup.
> - **Remaining to be field-tested:**
>   - Physical Windows 10 22H2 / LTSC.
>   - Physical 125% / 150% DPI scaling.
>   - Active Directory GPO domains and live Entra ID endpoints.
>   - ARM64.
>   - The SysBrief → SysLedger upgrade.
>   - Authenticode code signing.
>
> See [docs/TEST_REPORT.md](https://github.com/LordofWisdom/SysLedger/blob/main/docs/TEST_REPORT.md).
