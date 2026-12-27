# Handover Forms

> **In the app:** create a report and click **Create Handover Form**, or open Report Center → select a report →
> **Handover Form**. The button explains why it cannot be used for masked reports and for reports without a JSON file.

There are two ways to get a form:

| | SysLedger Standard Form (default) | Your own Word form |
|---|---|---|
| Preparation | None. Optionally choose a logo once | Click **Use My Own Form…** and pick the `.docx` |
| Layout | One A4 page: logo, form no / date / reference, a card for each party, device details, equipment table with total, commitment, three signature boxes | Exactly as you designed it |
| Commitment text | Built-in clauses, or your own text | From your form |

### The standard form

- **What it records:** who received what, from whom, when, where, in which condition, on which terms, with whose
  signatures. The short *Reference* links the paper to its register record.
- **Device details** (processor, memory, storage, graphics, operating system, serial, asset tag) come from the report. A
  value that could not be read is written as `Doğrulanamadı` / `Unverified`. USB disks are left out.
- **Storage and memory** are written as `2 TB M.2 NVMe SSD, KIOXIA KXG70DEMO2T0` and `32 GB DDR5 5600 MHz (2 × 16 GB, Micron)`.
  Windows reports the bus (NVMe) but normally not the shape, so `M.2` appears only for model series whose maker documents it;
  other disks are written as `NVMe SSD`.
- **Asset tag** (Turkish: *Demirbaş No*) is the inventory or barcode number your organization gives a device. It cannot be
  read from the computer. When it is empty, the form has no such field.
- **Equipment table:** no blank rows, and the number of lines is printed below it, so nothing can be added unnoticed after signing.
- **Form types:** hand over, add equipment, lend, take back, take back loan, condition report. Each has its own clauses.
- **Logo:** PNG, JPG or BMP. The picture is redrawn, so metadata such as camera or location data is not copied into the form.
- **Edit Standard Form in Word** saves an editable copy with all tags into the Templates folder.

The content was designed with the *outcomes* of ISO/IEC 27001:2022 Annex A 5.9 (inventory and ownership), 5.10
(acceptable use) and 5.11 (return of assets) in mind. The standard does not prescribe a form, and using this form does
not make an organization compliant or certified. The clauses are a general starting point, not legal advice: have them
checked by your legal or HR department. A signed form alone does not permit a deduction from wages in every country.

### Your own form without tags

If the file contains no tags, SysLedger looks for common Turkish and English labels (`FORM NO:`, `TARİH:`,
`Teslim Alanın Adı Soyadı:`, `Unvanı:`, `DEPARTMANI:`, `Employee Name:` …) and for the header row of the equipment table,
and adds the tags to a **copy**. Your original file is not changed. Rules:

- Only the first date is filled; dates next to signatures are left for handwriting, and so is the approver.
- Text you printed on purpose, such as a fixed delivery location, is kept.
- Rows below the equipment header are emptied, so a form that was filled earlier does not carry old equipment over.
- An old value in the cell next to a known label (name, title, serial number and so on) is replaced by the tag. Printed organization names, addresses and notes stay.
  **Other text in a previously filled form is not removed; start from a blank form.**
- The window shows how many fields were recognized and which parts of a traceable handover form seem to be missing.
  It never blocks your form. Check the first result before it is signed.

If something was not recognized, add the tag yourself as described below.

## 1. Preparing a template in Word

1. Open your blank handover form (`.docx`).
2. Type the tags where values should appear, for example `FORM NO: {{Device.Name}}`, `DATE: {{Form.Date}}`.
3. In the equipment table, put the item tags in **one** row and mark that row with `{{#Items}}` at the start and
   `{{/Items}}` at the end:

   | NO | ITEM | QTY | TYPE |
   |---|---|---|---|
   | `{{#Items}}{{Item.No}}` | `{{Item.Name}}` | `{{Item.Quantity}}` | `{{Item.Type}}{{/Items}}` |
   | *(empty rows)* | | | |

   The row is repeated once per equipment line. The same number of **empty rows below it are removed**, so the table
   keeps its height and the form stays on one page.
4. Save as `.docx` (macro-enabled `.docm` files are rejected).

Tags are not case sensitive: `{{DEVICE.NAME}}` works, and so does the form Word produces on all-caps lines with Turkish
dotted capitals (`{{DELİVERYLOCATİON}}`). Anything else written between `{{` and `}}` is reported as an unknown tag when
the template is loaded; it is never silently left on the form.

## 2. Tags

| Tag | Türkçe karşılığı | Value |
|---|---|---|
| `{{Form.No}}`, `{{Device.Name}}` | Form no / Cihaz adı | Computer name |
| `{{Form.Date}}` | Tarih | Form date (report language format, e.g. `21.12.2026`) |
| `{{Form.Type}}` | Form türü | e.g. "Ekipman Zimmet Formu" |
| `{{Device.Type}}` | Cihaz türü | Laptop / Bilgisayar / … |
| `{{Device.Manufacturer}}`, `{{Device.Model}}` | Üretici, model | From the report |
| `{{Device.Serial}}` | Seri no | Verified serial, otherwise `Doğrulanamadı` |
| `{{Device.Description}}` | Marka / model | Manufacturer and model without repeating the maker |
| `{{Device.Cpu}}`, `{{Device.Ram}}`, `{{Device.Storage}}`, `{{Device.Gpu}}`, `{{Device.Os}}` | İşlemci, bellek, depolama, ekran kartı, işletim sistemi | From the report, otherwise `Doğrulanamadı` |
| `{{Form.Reference}}` | Referans | First 8 characters of the register record id |
| `{{Asset.Tag}}` | Demirbaş no | Handover panel or handover window |
| `{{Report.Date}}`, `{{Report.Id}}` | Rapor tarihi / kimliği | From the report |
| `{{Organization}}` | Kurum | Handover panel |
| `{{DeliveryLocation}}` | Teslim yeri | Handover panel |
| `{{Department}}` | Departman | Handover panel |
| `{{Recipient.Name}}`, `{{Recipient.Title}}` | Teslim alan, unvanı | Handover panel |
| `{{Technician.Name}}`, `{{Technician.Title}}` | Teslim eden, unvanı | Handover panel |
| `{{Temporary.Until}}` | Geçici teslim bitişi | Temporary forms only |
| `{{Return.Reason}}` | İade gerekçesi | Return forms only |
| `{{Notes}}` | Notlar | Handover panel |
| `{{Items.Count}}` | Kalem sayısı | Number of equipment lines |

Item row tags (only inside the `{{#Items}}` row):

| Tag | Türkçe karşılığı |
|---|---|
| `{{Item.No}}` | Sıra no |
| `{{Item.Name}}` | Ekipman adı — `Manufacturer Model (Serial)` for detected devices |
| `{{Item.Description}}` | Ekipman adı, seri numarası olmadan (ayrı seri no sütunu olan formlar için) |
| `{{Item.Quantity}}` | Miktar |
| `{{Item.Type}}` | Cinsi (localized category, or the free-text label you typed) |
| `{{Item.Manufacturer}}`, `{{Item.Model}}`, `{{Item.Serial}}`, `{{Item.AssetTag}}` | Ayrıntılar |
| `{{Item.Condition}}`, `{{Item.ConditionNote}}` | Durum (İyi / Hasarlı / Eksik), hasar notu |

## 3. What is filled automatically

- The computer (manufacturer, model, **verified** serial).
- External monitors, keyboards, mice and docks. They come from the Advanced report; for other reports the window reads what is
  connected at that moment, if the report belongs to the same computer. Untick what is not handed over.
- A keyboard or mouse is listed only if it is a separate USB or Bluetooth device. Built-in keyboards, touchpads and
  remote-desktop devices are left out. Behind a wireless USB receiver the device cannot be read; add it by hand.
- The serial number of a mouse or keyboard is the one it reports over USB; it can differ from the number printed on it.
- Chargers, cables, headsets, IP phones and the like cannot be read reliably and are entered by hand.
- A value that could not be read is written as `Doğrulanamadı` / `Unverified`; nothing is guessed.

## 4. Rules

- **Masked reports cannot produce handover forms.** A handover form exists to identify the person and the device.
- Every generated form also writes an analytics record; see [HANDOVER_DATA.md](HANDOVER_DATA.md).
- Templates are stored under `%LocalAppData%\ITDeviceReporting\Templates`, the logo under
  `%LocalAppData%\ITDeviceReporting\Branding`; forms and records under the reports folder in
  `Handover\`. Nothing is uploaded.
- Limits: template up to 10 MB; XML DTDs and external entities are refused.
- Forms with linked (not inserted) pictures or objects, ActiveX controls, embedded objects (also Excel sheets), DDE or LINK fields, or fields that load another file (`INCLUDEPICTURE`, `INCLUDETEXT`, `DATABASE`) are refused. *Strict Open XML* files are refused too; save them as *Word Document (\*.docx)*. In Word, delete the picture and insert it from a file without a link. Ordinary hyperlinks are fine.
- The link to the `.dotx` a form was made from is removed from the finished form.
- Output is `.docx` only. Print or export to PDF from Word.
- **Return / temporary return forms** list the open handovers (assignment, additional, temporary) of the same form
  number, newest first, and link the new record to the chosen one. A temporary handover needs an end date on or after
  the form date; a return needs a reason.
- The window remembers the last layout, technician name and title, organization, delivery location, your own commitment
  text and the logo on this computer; **Clear remembered details** removes them, also from the settings copies kept for a rollback. The recipient is never remembered.
