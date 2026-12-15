# Release Notes — SysBrief v0.9.1 (Public Preview)

**Release Date:** 2026-12-15  
**Author:** Mustafa Gültekin  
**Development Status:** Active Development (*Aktif Geliştirme Sürecinde*)

## Highlights

- **6 Windows 10 Compatibility & Accuracy Fixes:**
  1. **Standard Mode SMART Column:** Omitted the SMART column in Standard mode (where SMART telemetry is not queried) so healthy drives are never shown as `Unverified (Unavailable)`.
  2. **Disk Manufacturer Accuracy:** Filtered generic storage bus/interface labels (`NVMe`, `SCSI`, `ATA`, `SATA`, `IDE`, `RAID`, `USB`) and expanded source-generated model-prefix inference so NVMe and prefix-coded drives resolve cleanly to their verified vendor names.
  3. **One-Page Multi-Volume & System Disk Clarity:** Displays up to 6 fixed disk volumes (`+N` if more exist), identifies the OS (`C:`) physical disk via `MSFT_Partition.DiskNumber` (`System Disk SN (C:)`), aggregates multi-disk health summaries, and allows clean 2-line wrapping on top KPI cards.
  4. **PDF Pagination & Narrow Cell Polish:** Replaced empty network `<code></code>` boxes with `—`, eliminated mid-word and single-digit wrapping in serials/MACs/gateways/findings chips, and grouped zero-warning notices with the footer (`closing-block`) to prevent almost-empty trailing PDF pages.
  5. **Custom-Built Desktop vs OEM Classification:** Accurately classifies retail desktop motherboard configurations without an OEM system serial as `Custom-Built PC` while preserving serialized OEM laptops and workstations as `OEM System`.
  6. **Quick Interactive Home Screen Option Toggles:** Always-visible pill toggles (**Installed Apps**, **Mask Sensitive Data**, **Include DOCX**) directly on the Home screen, synced with Settings.
- **Redesigned Installed Applications Report (HTML, PDF, CSV & DOCX):**
  - Explicit 64-bit / 32-bit HKLM + HKCU scanning, smart duplicate merging, exact `^KB\d{6,8}$` hotfix filtering, and ISO-8601 `InstallDate` normalization.
  - Executive summary strip (Total Apps, Unique Publishers, With Version), top publisher chips, offline inline search + System/User scope filters, clean zebra-striped table layout for large software inventories, and full CSV + DOCX export parity.
- **98/98 Automated Tests Passing:** Clean `-warnaserror` Release build and 0 NuGet vulnerabilities.
