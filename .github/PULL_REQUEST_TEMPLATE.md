## Summary
Briefly describe the change and its rationale.

## Checklist
- [ ] All data collection remains strictly **read-only** (zero system/registry/service modifications).
- [ ] Zero outbound network calls added to default offline reporting.
- [ ] New localization keys added to both `src/Localization/Resources/tr-TR.json` and `en-US.json`.
- [ ] `dotnet build IT-Device-Reporting.sln -c Release -warnaserror` succeeds with **0 warnings**.
- [ ] `dotnet test tests/ITDeviceReporting.Tests/ITDeviceReporting.Tests.csproj -c Release` passes all tests.
- [ ] Zero personal device data, real hostnames, serials, MAC/IP addresses, or secrets included.
- [ ] AI-assisted contributions (if any) are reviewed, tested, and transparently disclosed.
