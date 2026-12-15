# Contributing / Katkıda Bulunma

Thank you for your interest in contributing to **SysBrief** (*Windows IT Device Reporting*)!

## Guidelines / Kurallar

1. **Read-Only Guarantee**: All data collection and health checks MUST remain strictly read-only. Never add automated system modification actions.
2. **Bilingual Parity**: Any new UI label, warning, or finding must be added to both `src/Localization/Resources/tr-TR.json` and `src/Localization/Resources/en-US.json`. Run `dotnet test` to verify key parity.
3. **No Fabricated Hardware Data**: If a sensor or peripheral serial number is unavailable, report the localized unavailable/unsupported message instead of guessing.
4. **MIT License Compatibility**: Do not introduce dependencies with licenses incompatible with the MIT License.
5. **Security**: Never commit credentials, certificates, private keys, or personal device reports. Ensure all HTML/XML/CSV outputs use `SafeTextEncoder`.

## Development Workflow / Geliştirme Akışı

```bash
git checkout -b feature/your-change
dotnet build IT-Device-Reporting.sln -c Release -warnaserror
dotnet test tests/ITDeviceReporting.Tests/ITDeviceReporting.Tests.csproj -c Release
```

Open a Pull Request with a clear summary of your changes and test results.
