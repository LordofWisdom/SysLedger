# Enterprise Multi-Device Field Testing Guide (SysLedger v0.9.6)

This guide provides structured test plans for validating **SysLedger v0.9.6** across the real Windows 10/11 endpoints that are available (corporate and personal devices, plus Windows 10 / 11 virtual machines where no physical device is available) and collecting standardized **Diagnostic Export ZIP** bundles for cross-device issue analysis.

---

## 1. Environment Test Matrix

| Scenario ID | Target OS | Join / Identity Type | Privilege Context | Key Validation Focus |
| --- | --- | --- | --- | --- |
| **ENV-01** | Windows 10 22H2 / LTSC | Workgroup | Standard User + Admin | One-Page PDF technician sign-off layout, 32/64-bit software scan, PDFsharp fonts without Edge/WebView2 |
| **ENV-02** | Windows 11 23H2 / 24H2 | Microsoft Entra ID Joined | Standard User + Admin | `CloudDomainJoin\JoinInfo` detection, BitLocker/TPM status, OneDrive Documents archive path |
| **ENV-03** | Windows 10 / 11 Enterprise | Active Directory Domain Joined | Standard User + Admin | `PartOfDomain` + domain name, GPO-restricted WMI namespaces, UNC `--out` silent CLI |
| **ENV-04** | Windows 11 Enterprise | Hybrid Joined (AD + Entra ID) | Admin | Dual `Hybrid Joined (domain + Entra ID)` display & diagnostic `device_identity.json` |
| **ENV-05** | Windows 10 / 11 | Workplace Joined (Entra Registered) | Standard User | `WorkplaceJoin` tenant extraction (`TenantInfo` + `dsregcmd /status` fallback) |
| **ENV-06** | OEM Laptop (Lenovo/Dell/HP) | Any | Admin | Multi-source serial verification (`Win32_BIOS` + `Win32_ComputerSystemProduct` -> `Verified`), Battery health/cycles, EDID internal+external monitors |
| **ENV-07** | Custom-Built Desktop | Workgroup | Admin | OEM placeholder detection (`InvalidPlaceholder` / `Custom-Built PC`), multi-disk NVMe/SATA SMART & `[C:]` tagging, a drive that Windows warns about or that reports a failure |
| **ENV-08** | Virtual Machine (Hyper-V/VMware/VBox) | Any | Admin | Virtualization platform detection, virtual NIC classification (`Virtual`), graceful missing sensor handling |
| **ENV-09** | Multi-NIC / VPN / VLAN Endpoint | Corporate | Standard / Admin | Physical (Ethernet + Wi-Fi) + VPN (Cisco/WireGuard/OpenVPN/FortiClient/GlobalProtect) + WSL/Hyper-V classification, 4G/5G card as *Mobile Broadband*, IPv4/IPv6 + subnet masks, optional VLAN registry detection |
| **ENV-10** | High-DPI Display (125% / 150%) | Windows 10 / 11 | Standard | The three pages at normal and at smallest window size, settings, search, preview |
| **ENV-11** | Windows 10 / 11, Entra ID or domain joined | Standard user, password of **another** administrator account typed | Admin (other account) | Reports and diagnostic packages in the folders of the signed-in user; *Open Folder* works without *access denied*; signed-in user and that user's programs in the report |
| **ENV-12** | Windows 10 / 11, Entra ID or domain joined | Signed-in user is a local administrator | Admin (same account) | No password asked; same folder as without administrator rights |
| **ENV-13** | Windows 10 / 11, domain joined | `Documents` or the report folder on a server (`\\server\share` or `H:`) | Standard + Admin | Report is saved on the server, also as administrator; without the network the window opens within a few seconds and names the folder that is away |
| **ENV-14** | Windows 10 / 11, managed by Intune or SCCM | Script started as SYSTEM with `--silent --out` | SYSTEM | Exit code 0, files in the given folder, the person at the screen in the report, nothing new in that person's profile |

---

## 2. Functional Verification Checklist per Device

1. **UI & Navigation:**
   - [ ] Create a One-Page Summary -> open **Reports** -> delete the report -> press **Home** and confirm that the start screen appears at once.
   - [ ] Open **This Computer** and compare name, model, memory and free space with Windows.
   - [ ] Press **Share** on the result screen: *Copy Report* and Ctrl+V in Teams or Outlook adds the PDF; with *Hide identifying data* the file is called `HOST-…` and shows no name, serial number or address.
   - [ ] Turn on the administrator switch and type another account's password: the report is in the `Documents` folder of the signed-in user, and that user can open and delete it.
   - [ ] Press Ctrl+F: the search on the **Reports** page has the focus, typing filters the list, the `✕` button clears it.
2. **One-Page Summary PDF & HTML (Windows 10 & 11):**
   - [ ] Confirm PDF is strictly **1 page** (`Page 1 / 1`).
   - [ ] Confirm **Physical Condition** checkboxes (`Good / Minor Wear / Damaged`), **Notes**, **Technician Name**, **Signature**, and **Date** fields render cleanly with zero card overlap.
3. **Inventory Engine Accuracy:**
   - [ ] Verify **Serial Number** badge (`Verified`, `Detected`, `Conflicting`, `Invalid / Placeholder`, `Missing`, or `Unavailable`) matches actual BIOS/chassis sticker; confirm no placeholder or random string is ever fabricated.
   - [ ] Verify **Installed Software** total count matches category breakdown sum, 64-bit vs 32-bit counts are accurate, and System (`HKLM`) vs User (`HKCU`) apps are separated cleanly.
   - [ ] Verify **Network Adapters** show Ethernet/Wi-Fi/VPN/Virtual classification, Connected/Disconnected status, IPv4/IPv6, subnet mask, MAC, Gateway, DNS, DHCP, and Link Speed.
4. **Developer Mode & Diagnostic Export Center:**
   - [ ] Open **Settings** -> enable **Developer Mode** (optionally enable **Verbose Debug Logging**).
   - [ ] Keep **Mask sensitive device, user, and network identifiers** checked (default).
   - [ ] Click **Export Diagnostic Package (.zip)** -> confirm `SysLedger_Diagnostic_YYYYMMDD_HHMMSS.zip` is created under `<Archive>\Diagnostics\`.
   - [ ] Open `DEVELOPER_SUMMARY.md` inside the ZIP and verify all 14 sections are populated and no raw serial, IP, MAC, username, or credentials appear when masked.

---

## 3. Collecting Diagnostic Packages from Several Devices

When testing across several endpoints:
1. Run at least one **Standard** or **Advanced** report on each test machine (so WMI timings and warnings are captured in the session logger).
2. Open **Settings -> Developer Options -> Export Diagnostic Package (.zip)** (keep masking enabled unless explicitly inspecting raw serials internally).
3. Rename or group the exported ZIPs by test tag (e.g., `ENV01_Win10_Standard_SysLedger_Diagnostic_*.zip`).
4. Look through each package before it leaves the organization. Do not attach packages to a public issue; send them only to the person who analyzes them, and only with masking on.
