# Release Notes — SysBrief v0.9.0 (Public Preview)

**Release Date:** 2026-12-15  
**Author:** Mustafa Gültekin  
**Development Status:** Active Development (*Aktif Geliştirme Sürecinde*)

## Highlights

- **First Public GitHub Preview (`SysBrief v0.9.0`):** Rebranded cleanly to **SysBrief** (*Windows IT Device Reporting*) with self-contained portable (`SysBrief-v0.9.0-Portable-win-x64.exe`) and compact slim (`SysBrief-v0.9.0-Slim-win-x64.zip`) release artifacts plus SHA-256 checksums.
- **Three Reporting Modes + Strict One-Page A4 PDF:** One-Page Summary, Standard, and Advanced reporting with hardware accuracy guardrails, 0–100 health scoring, independent Data Coverage (%), and optional installed software inventory (`--software`).
- **Sandboxed PDF Engine (Standard & Admin Verified):** Keeps Chromium's sandbox enabled (`--no-sandbox` never used) while supporting elevated Windows Administrator sessions cleanly via `--do-not-de-elevate --edge-skip-compat-layer-relaunch`.
- **Report Center, WebView2 Preview & Two-Report Diff:** Centralized persistent archive with elevation-isolated WebView2 profiles (`WebView2-User` / `WebView2-Admin`), zoom/search/rename/export/delete, and schema-versioned JSON side-by-side comparison.
- **Headless Silent CLI (`--silent`) & Privacy Masking (`--mask`):** Unattended background reporting for GPO/Intune/SCCM and one-click redaction of sensitive device identifiers.
- **Native Windows Dark Title Bars & UI Polish:** Light/Dark themes with `dwmapi.dll` immersive dark title bars across all windows, full Dark Mode ComboBox styling, keyboard shortcuts (`Ctrl+F`, `Ctrl+T`, `F5`, `Esc`), active option pills, and one-click path copy.
- **92/92 Automated Tests Passing:** Clean `-warnaserror` Release build and 0 NuGet vulnerabilities.
