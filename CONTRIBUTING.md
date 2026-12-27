# Contributing to SysLedger / Katkıda Bulunma

Thank you for your interest in contributing to **SysLedger**!

## Core Rules / Temel Kurallar

1. **Strictly Read-Only Guarantee:** All data collection and diagnostics MUST remain strictly read-only. Never introduce system, registry, or service modifications.
2. **Offline-First Policy:** Default report generation must perform **zero** outbound network calls. Any optional network probe must remain opt-in and clearly disclosed in outputs.
3. **Data Honesty:** If a hardware sensor, serial number, or telemetry provider is unavailable or requires elevation, report it explicitly (`Unverified` / `Unavailable` / `Administrator privileges required`) instead of guessing.
4. **Bilingual Parity (`tr-TR` & `en-US`):** Every new UI or report localization key MUST be added to both `src/Localization/Resources/tr-TR.json` and `en-US.json`.
5. **MIT License Compatibility:** Never introduce runtime dependencies incompatible with the MIT License without explicit maintainer review and attribution in `THIRD_PARTY_NOTICES.md`.
6. **Zero PII / Security Hygiene:** Never commit real device reports, hostnames, serials, MAC/IP addresses, credentials, or keys. Always encode outputs via `SafeTextEncoder` and execute external Windows utilities via `SafeProcessRunner`.
7. **AI Transparency:** If AI tools or models assisted your pull request, disclose them transparently and confirm human review and testing.

## Development Workflow

```powershell
powershell -ExecutionPolicy Bypass -File build/dev.ps1 doctor   # are the tools there?
git switch -c feature/your-change
powershell -ExecutionPolicy Bypass -File build/dev.ps1 run      # try it; your own settings stay untouched
powershell -ExecutionPolicy Bypass -File build/dev.ps1 check    # build, tests, vulnerable packages: what CI checks
```

Conventions that tools and AI agents need as well are in [AGENTS.md](AGENTS.md). How to undo a change is in [docs/ROLLBACK.md](docs/ROLLBACK.md).

Open a Pull Request using the repository template with a concise summary and test verification results.
