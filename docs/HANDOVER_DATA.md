# Handover Register & Inventory Export (Analytics Data)

SysLedger stays offline. Data for Power BI, Excel, Snipe-IT or other tools is written as **local files**; you decide
where they go.

## 1. Handover register (`Reports\Handover\`)

Each generated handover form writes three things into the `Handover` folder:

| File | Purpose |
|---|---|
| `<FormNo>_<yyyy-MM-dd>_<FormType>.docx` | The form to print and sign |
| `<same name>.handover.json` | **Source of truth.** Written once, never changed ([schema](schema/handover-record.v1.json)) |
| `handover_records.csv`, `handover_items.csv` | Analytics tables, **rebuilt from all JSON records** after every form |

If a CSV file is deleted or damaged it is regenerated from the JSON records. Corrections are new records that point to
the old one (`Supersedes`); records are never edited in place.

### CSV format

UTF-8 with BOM · comma separated · every field quoted (RFC 4180) · dates `yyyy-MM-dd` · timestamps ISO 8601 with offset ·
numbers with `.` decimal separator, independent of the Windows language. Columns are only ever **appended** in later
versions; existing columns are never renamed or reordered (`SchemaVersion`). Values that start with `=`, `+`, `-` or `@`
are prefixed with `'` so spreadsheet tools do not run them as formulas.

### `handover_records.csv` — one row per form

`RecordId, SchemaVersion, FormType, FormNo, FormDate, CreatedAt, Organization, DeliveryLocation, Department,
RecipientName, RecipientKey, RecipientTitle, TechnicianName, TechnicianTitle, TemporaryUntil, ReturnReason,
RelatedRecordId, Supersedes, ReportId, TemplateName, TemplateSha256, AppVersion, ItemCount`

- `RecipientKey`: the name trimmed, single-spaced and upper-cased with Turkish rules, so "Ad Soyad" and "AD  SOYAD"
  join to the same person.
- `RelatedRecordId`: on a return, the `RecordId` of the handover being returned.
- `ReportId`: links to the SysLedger report JSON for hardware details.

### `handover_items.csv` — one row per equipment line

`RecordId, LineNo, ItemType, ItemName, Manufacturer, Model, SerialNumber, AssetTag, Quantity, Source, Condition,
ConditionNote, TypeLabel`

### Fixed codes

| Column | Codes |
|---|---|
| `FormType` | `Assign`, `Additional`, `Temporary`, `Return`, `TemporaryReturn`, `ConditionReport` |
| `ItemType` | `Laptop`, `Desktop`, `AllInOne`, `Tablet`, `Server`, `Monitor`, `Keyboard`, `Mouse`, `Charger`, `Cable`, `Dock`, `IpPhone`, `Headset`, `Other` |
| `ReturnReason` | `RoleChange`, `Termination`, `CompanyRequest`, `FaultOrEndOfLife`, `Other` (empty when not a return) |
| `Source` | `Detected` (read from the device), `Manual` (typed by the technician) |
| `Condition` | `Good`, `Damaged`, `Missing` (empty when not recorded) |

Grouping on these codes keeps counts correct even when people type "charger", "adapter" or "AC adaptör" in `ItemName`.

### Using it in Power BI

1. **Get data → Text/CSV** (or **Folder** to also pick up the JSON records) and choose `handover_records.csv` and
   `handover_items.csv`. Set *File origin* to *65001: Unicode (UTF-8)*.
2. In **Model view**, relate `handover_items[RecordId]` → `handover_records[RecordId]` (many-to-one).
3. Typical measures:
   - **Currently assigned:** `Assign` / `Additional` / `Temporary` records that no `Return` / `TemporaryReturn` record points
     to through `RelatedRecordId`.
   - **Overdue temporary handovers:** `FormType = Temporary`, `TemporaryUntil < TODAY()` and no return.
   - **History of a device:** filter `handover_items[SerialNumber]`.

### Sample (synthetic)

```csv
"RecordId","SchemaVersion","FormType","FormNo","FormDate","CreatedAt","Organization","DeliveryLocation","Department","RecipientName","RecipientKey",…
"5d1c…","1","Assign","CORP-LT-07","2026-12-21","2026-12-21T09:05:00+03:00","Example Holding Ltd","Head Office","Finance Operations","Demo User","DEMO USER",…
```

## 2. Inventory export (Snipe-IT and others)

In the app: Report Center → tick the reports → **Export Inventory** → choose Snipe-IT CSV, JSON or both → choose a
folder. The same rules as the command line apply to the selected reports. From the command line:

```powershell
.\SysLedger.exe --export-inventory "C:\ITReports" --out "C:\ITReports\Export" --format both
```

- Reads every saved SysLedger JSON report under the folder (sub-folders included) and keeps the **newest report per
  device** (verified serial, otherwise computer name).
- `--format snipeit` → `sysledger_snipeit_<timestamp>.csv` with the column names of Snipe-IT's asset importer
  (`Asset Tag, Name, Serial, Model Name, Model Number, Manufacturer, Category, Status, Company, Full Name, Notes`;
  see <https://snipe-it.readme.io/docs/importing-assets>). Upload it in Snipe-IT under **Import**.
- `--format json` → `sysledger_inventory_<timestamp>.json` ([schema](schema/inventory.v1.json)).
- `Status` is `Ready to Deploy` (the label used in Snipe-IT's importer documentation). The label must exist in your instance; replace it in the file if yours is named differently.
  `Full Name` (the assigned person) is filled only from unmasked reports.
- An unverified serial is written as an **empty** cell, not `Doğrulanamadı`, so it never becomes a fake serial in the
  target system. Masked values (`***`) are written as empty cells as well.
- Exit code `0` on success, `1` on error (details in the local diagnostic log). No network connection is made.

## 3. Schemas

| Schema | File |
|---|---|
| Report JSON (`schemaVersion: 1`) | [schema/report.v1.json](schema/report.v1.json) |
| Handover record | [schema/handover-record.v1.json](schema/handover-record.v1.json) |
| Inventory export | [schema/inventory.v1.json](schema/inventory.v1.json) |

Automated tests check the example report and freshly generated records and exports against these schemas.
