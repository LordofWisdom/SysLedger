# AI & Development Tools Disclosure — SysLedger

This document transparently discloses the artificial intelligence models and software development tools used alongside human engineering throughout the lifecycle of **SysLedger** *(formerly previewed as SysBrief / IT Device Reporting)*.

## 1. Human Ownership & Governance

**Mustafa Gültekin** is the project owner, author, and final decision-maker for SysLedger. All architectural direction, feature priorities, security boundaries and final code/release approvals are decided and owned by the human maintainer. Live checks are run by the maintainer or, when stated in `docs/TEST_REPORT.md`, by an AI tool on the maintainer's Windows 11 machine (for example the v0.9.5 GUI smoke test run by Claude Code); the maintainer reviews the results.

> AI assistance does not replace human judgment. Every AI-assisted suggestion, patch, or document must be reviewed, verified against actual code behavior, and validated with automated and live tests before acceptance.

**Human approval gates (since v0.9.5):** the maintainer approves (1) the scope and plan of each sprint, (2) the result after tests and review, and (3) separately each commit, push, pull-request merge, release and repository-setting change. AI tools do not push, merge or publish without that approval. Commits are SSH-signed by the maintainer's key and carry no AI co-author line; AI use is documented in this file instead.

## 2. Tools & Models Used

The table below distinguishes between **development tools/environments** and **underlying AI models**, reflecting reported and verified contributions accurately:

| Role / Tool / Model | Scope & Usage | Contribution Type |
| --- | --- | --- |
| **Mustafa Gültekin** *(Human Maintainer)* | Project concept, original Windows BAT/PowerShell and .NET desktop architecture, requirements definition, live Windows testing, security/brand decisions, and final review/approval | Project ownership, engineering & final governance |
| **ChatGPT Free** *(user-reported)* | Drafting most development prompts, technical problem framing, planning workflows, code-review preparation, and documentation outlines | AI-assisted planning & prompting |
| **Claude Code** *(user-reported development tool)* | Interactive CLI/editor development environment used during script and source code authoring/editing | Development tool / environment |
| **DeepSeek-V4.1-Flash** *(user-reported model inside Claude Code)* | Coding model assistance used within the Claude Code workflow during development iterations | AI coding assistance |
| **Claude (Static Code Review)** | Produced `SysBrief_Kod_Inceleme_Raporu.md` (static code inspection of `v0.9.2` identifying 5 concrete findings across masking, network probes, process timeouts, CSV escaping, and empty-score handling) | Independent static code review |
| **Antigravity** *(IDE/agent environment — running Gemini 4 Neon in the `v0.9.3` audit & hardening session)* | Codebase analysis, independent full-layer security and data-accuracy audit (17 additional verified findings), safe `v0.9.3` patch implementation, regression/PII-leak test suite expansion, branding/SEO research, and bilingual documentation preparation | AI-assisted engineering, testing & documentation |
| **Antigravity** *(IDE/agent environment, `v0.9.4` session, user-reported)* | Initial `v0.9.4` implementation: Developer Mode & Diagnostic Export Center, inventory engine upgrades, report comparison and Generate Report panel redesign (partly unfinished at hand-over) | AI-assisted engineering |
| **Claude Code** *(running Claude Opus 5.5, `v0.9.4` completion pass)* | Review and debugging of the unfinished `v0.9.4` work: missing localization keys, handover data in all formats, checkbox/toggle/ComboBox UI bugs, single version source, SysBrief installer migration, 16 regression tests, reproducible samples, and documentation updates; GUI checks were partly visual on Windows 11 | AI-assisted engineering, testing & documentation |
| **Claude Code** *(running Claude Opus 5.5, `v0.9.5` Phase-2 planning and Sprint-01)* | Critical review of an earlier analysis report, engineering plan and backlog (kept outside the repository), masking coverage (`HOST-xxxxxx` alias, domain / tenant / account prefixes), update-check default, single version source, PDFsharp license pin, Dependabot triage, 15 new tests and documentation; every step approved by the maintainer before commit, merge or release | AI-assisted engineering, testing & documentation |
| **Claude Code** *(running Claude Opus 5.5, Sprint-02 after `v0.9.5`)* | Verification of an external profile review against the repository, Turkish upper-casing in PDF labels, consistent One-Page card titles, diagnostic-package alias and log redaction, tighter IP masking, Report Center and comparison-window layout fixes, `PRIVACY.md`, 27 new tests and documentation; scope, result and every commit / release approved by the maintainer | AI-assisted engineering, testing & documentation |
| **Claude Code** *(running Claude Opus 5.5, Sprint-03 after `v0.9.5`)* | CI-built draft releases (SL-017), staged `publish.ps1`, SignPath code-signing preparation (disabled until approved), handover organization / department masking (SL-040), code signing policy text, 4 new tests and documentation; scope, result and every commit / release approved by the maintainer | AI-assisted engineering, testing & documentation |
| **Claude Code** *(running Claude Opus 5.5, Sprint-04 after `v0.9.5`)* | Handover form engine for organization-supplied Word templates (SL-041a), immutable handover records with a CSV register for Power BI / Excel (SL-043), offline Snipe-IT / JSON inventory export (SL-042), JSON schemas (SL-023), One-Page storage label fix (SL-039), 44 new tests and documentation; design decisions, scope and every commit / release approved by the maintainer | AI-assisted engineering, testing & documentation |

## 3. Scope Clarifications & Transparency Principles

- **ChatGPT Free vs. Code Authorship:** Although most development prompts were drafted using ChatGPT Free, this does **not** mean the entire source code was written by ChatGPT. Implementation spanned human engineering, earlier BAT/PowerShell iterations, and multiple tool-assisted development sessions.
- **Tool vs. Model Distinction:** `Claude Code` is documented distinctly as the development tool/environment, while `DeepSeek-V4.1-Flash` is documented separately as the model support used within it (per maintainer disclosure).
- **Independent Verification of AI Reviews:** Recommendations from `SysBrief_Kod_Inceleme_Raporu.md` were **not** accepted blindly. Each finding was verified line-by-line against the actual source code:
  - **Accepted & Refined:** `--mask` pipeline ordering and field expansion (plus additional `StandardFields`, `NetworkSummary`, and `RamModules` leaks found during verification), `SafeProcessRunner` async stdout/stderr + timeout/kill, opt-in local network probe with `CancellationTokenSource`, CSV `\t`/leading-whitespace neutralization with pure negative number exemption, and empty-telemetry `Insufficient Data` score display.
  - **Adjusted / Not Applied As-Suggested:**
    - *Separate Masked JSON DTO Schema:* Not adopted because changing the JSON shape would break `schemaVersion: 1` and `ReportDiffService.TryLoadJsonReport` deserialization compatibility. Instead, full masking is applied while `JsonReportGenerator` strips local user-profile file paths on a redacted copy of `ReportOutputFiles`, backed by an automated 5-format PII leak test.
    - *Direct Mutation of `report.Files.OutputDirectory`:* Not applied on the live in-memory report object because `ReportArchiveService` and UI "Open Folder / Open Report" actions require real local paths.
    - *Test Count Uncertainty (54 vs 102):* Statically verified as `42 [Fact] + 12 [Theory] (60 [InlineData]) = 102` baseline cases before expanding the suite in `v0.9.3`.
- **No Fabricated Claims:** Unused models are intentionally omitted, unexecuted environments (such as physical Windows 10 22H2 / LTSC, physical OS 125%/150% DPI, Active Directory GPO domains, and ARM64) are explicitly documented as **untested**, and no claim is made that AI output is error-free without human review.
