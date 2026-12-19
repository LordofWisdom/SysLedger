# Naming & Branding Research — SysLedger (formerly SysBrief)

**Date:** 2026-12-15  
**Target Release:** `v0.9.3`  
**Owner:** Mustafa Gültekin  

> **Legal Notice:** This document summarizes open-web, GitHub, and public trademark pre-screening results for engineering and branding selection. It is **not** formal legal advice and does **not** guarantee trademark availability in any jurisdiction. Open-source software licensing (MIT) governs copyright in source code and is legally distinct from trademark rights.

---

## 1. Risk Assessment of Previous Name (`SysBrief`)

- **Finding:** `sysbrief.com` is an active independent IT infrastructure, DevOps, and cybersecurity newsletter/platform targeting system administrators — the exact same audience vertical as this application.
- **Public Trademark Pre-Screen:** No major USPTO, EUIPO, or WIPO registration was found in general web searches, yet sharing an identical name with an active IT sysadmin platform creates medium-to-high SEO collision, user confusion, and future trademark friction.
- **Decision:** Rebrand to a clean, original, minimalist English name prior to reaching `v1.0.0`, while preserving backward-compatible user data paths (`%LocalAppData%\ITDeviceReporting` and `Documents\IT Device Reporting\Reports`) and keeping historical releases (`v0.9.0`, `v0.9.1`, `v0.9.2`) intact.

---

## 2. Eliminated Candidates (Collisions Found During Pre-Screening)

The following candidates were actively screened and discarded due to existing software, SaaS platforms, papers, or active domains:

- `HostFolio`, `HostLedger`, `HostBrief`, `HostProof` (short-term rental / hosting SaaS apps)
- `SpecFolio`, `SpecLeaf`, `SpecLedger`, `SpecMemo`, `SpecBrief` (existing spec/catalog SaaS, SDD toolkit `specledger.io`, LLM paper)
- `RigLedger`, `RigFolio`, `RigBrief` (trucking fleet apps and iOS musician app)
- `NodeBrief`, `NodeLedger`, `NodeLeaf`, `SysLeaf`, `SysDigest`, `SysCarte`, `WinBrief`, `WinFolio`, `WinDossier`, `DeskBrief`

---

## 3. Clean Shortlist (6 Verified Candidates)

| # | Candidate | Meaning & Pronunciation | Brand Identity | Technical Fit | Pre-Screen Result | Confusion Risk | GitHub Fit |
| :---: | --- | --- | --- | --- | --- | :---: | --- |
| **1** | **`SysLedger`** *(Selected)* | *System + Ledger* (`/sɪs-ˈledʒ.ər/`) | Minimalist, enterprise, audit-grade | Directly reflects hardware/software inventory, persistent Report Center archive, and side-by-side Diff tracking | No prominent GitHub repo, app, or active commercial domain found | Very Low | Excellent (`SysLedger`, `SysLedger.exe`) |
| **2** | **`SysDossier`** | *System + Dossier* | Executive, formal reporting | Fits One-Page A4 executive summary and multi-page audit dossiers | No public tool/repo found (occasional ERP internal variable only) | Very Low | Strong |
| **3** | **`SysDocket`** | *System + Docket* | Short, sharp, sysadmin ticket feel | Suits handover dockets and support ticket snapshots | No active tool/repo found | Very Low | Excellent |
| **4** | **`SpecRecap`** | *Specification + Recap* | Accessible, self-explanatory | Clearly expresses concise hardware/OS specification recaps | No active tool/repo found | Very Low | Excellent |
| **5** | **`SpecDocket`** | *Specification + Docket* | Structured hardware audit sheet | Strong fit for asset handovers and A4 specification sheets | No active tool/repo found | Very Low | Strong |
| **6** | **`NodeDossier`** | *Node + Dossier* | Fleet/endpoint operations feel | Aligns well with GPO/Intune/SCCM silent fleet reporting | No active tool/repo found | Very Low | Strong |

---

## 4. Selected Brand: **`SysLedger`**

- **Selected Name:** `SysLedger`
- **Executable / Assembly:** `SysLedger.exe`
- **Installer / Packages:** `SysLedger-v0.9.3-Setup-win-x64.exe`, `SysLedger-v0.9.3-Portable-win-x64.exe`, `SysLedger-v0.9.3-Slim-win-x64.zip`
- **Recommended Official Trademark Self-Checks Before Commercial/Registered Use:**
  - USPTO Trademark Center: https://www.uspto.gov/trademarks/search
  - EUIPO TMview: https://www.euipo.europa.eu/en/tmview
  - WIPO Global Brand Database: https://branddb.wipo.int
  - TÜRKPATENT: https://www.turkpatent.gov.tr/arastirma-yap
- **Visual Assets Note:** The project's vector logo (`assets/logo/logo.svg`, `app.ico`, `logo-*.png`) is purely symbolic (enterprise laptop + server rack + telemetry wave + verified checkmark, zero embedded text), so it transfers cleanly to `SysLedger`. Existing synthetic screenshots under `docs/screenshots/01..07.png` depict the `v0.9.2` UI (showing the former `SysBrief` title bar) and are documented as assets to recapture with `SysLedger v0.9.3` synthetic data.

## v0.9.4 Update — Resolving the SysBrief / SysLedger Name Collision

- **Problem:** SysBrief v0.9.0 – v0.9.2 and SysLedger share the same installer AppId (`{B9F6E2A1-4C7D-4E53-A19E-7F8D6C3A0920}`) so upgrades keep settings. Without migration, upgrading from SysBrief left the old *SysBrief* name in Apps & Features, a `SysBrief` Start menu folder, a `SysBrief.lnk` desktop shortcut and a stale `SysBrief.exe` in a `...\SysBrief` install folder.
- **Fix (`build/installer.iss`):** The setup detects a legacy SysBrief registration, runs its Inno Setup uninstaller silently, deletes leftover shortcuts and executables, and installs into a `SysLedger` folder and Start menu group. User data (`%LocalAppData%\ITDeviceReporting`, `Documents\IT Device Reporting\Reports`) is untouched.
- **GitHub Releases:** The historical v0.9.0 – v0.9.2 releases keep their original `SysBrief-*` asset names (published checksums must stay valid); their titles and notes state that they were released under the former name and point to the latest SysLedger release.
- **Status:** The installer script compiles; the upgrade has not yet been executed on a machine with a real SysBrief installation (see `docs/TEST_REPORT.md`).
