# Handover Form Templates

> **In the app:** Report Center → select a report → **Handover Form**. The window lets you import a template (it is
> validated first; errors name the tag or problem), create a sample template, choose the form type, edit the people and
> place, untick or rate detected items and add accessories. The button is disabled for masked reports and for reports
> without a JSON file.

**Quickest start:** click **Create Sample Template**, open the file from **Templates Folder** in Word, add your logo and
wording, and keep the tags you need. The sample uses every common tag and an items table with the `{{#Items}}` row.

SysLedger fills **your organization's own Word form**. Layout, logo and the commitment text stay exactly as you designed
them; SysLedger only replaces tags written as `{{Tag}}`.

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
| `{{Asset.Tag}}` | Demirbaş no | Handover panel |
| `{{Report.Date}}`, `{{Report.Id}}` | Rapor tarihi / kimliği | From the report |
| `{{Organization}}` | Kurum | Handover panel |
| `{{DeliveryLocation}}` | Teslim yeri | Handover panel |
| `{{Department}}` | Departman | Handover panel |
| `{{Recipient.Name}}`, `{{Recipient.Title}}` | Teslim alan, unvanı | Handover panel |
| `{{Technician.Name}}`, `{{Technician.Title}}` | Teslim eden, unvanı | Handover panel |
| `{{Temporary.Until}}` | Geçici teslim bitişi | Temporary forms only |
| `{{Return.Reason}}` | İade gerekçesi | Return forms only |
| `{{Notes}}` | Notlar | Handover panel |

Item row tags (only inside the `{{#Items}}` row):

| Tag | Türkçe karşılığı |
|---|---|
| `{{Item.No}}` | Sıra no |
| `{{Item.Name}}` | Ekipman adı — `Manufacturer Model (Serial)` for detected devices |
| `{{Item.Quantity}}` | Miktar |
| `{{Item.Type}}` | Cinsi (localized category, or the free-text label you typed) |
| `{{Item.Manufacturer}}`, `{{Item.Model}}`, `{{Item.Serial}}`, `{{Item.AssetTag}}` | Ayrıntılar |
| `{{Item.Condition}}`, `{{Item.ConditionNote}}` | Durum (İyi / Hasarlı / Eksik), hasar notu |

## 3. What is filled automatically

- The computer (manufacturer, model, **verified** serial) and external monitors (EDID serial) from the report.
- Accessories (charger, mouse, keyboard, cables, IP phone, …) cannot be read reliably and are entered by hand.
- A value that could not be read is written as `Doğrulanamadı` / `Unverified`; nothing is guessed.

## 4. Rules

- **Masked reports cannot produce handover forms.** A handover form exists to identify the person and the device.
- Every generated form also writes an analytics record; see [HANDOVER_DATA.md](HANDOVER_DATA.md).
- Templates are stored under `%LocalAppData%\ITDeviceReporting\Templates`; forms and records under the reports folder in
  `Handover\`. Nothing is uploaded.
- Limits: template up to 10 MB; XML DTDs and external entities are refused.
- Output is `.docx` only. Print or export to PDF from Word.
- **Return / temporary return forms** list the open handovers (assignment, additional, temporary) of the same form
  number, newest first, and link the new record to the chosen one. A temporary handover needs an end date on or after
  the form date; a return needs a reason.
- The window remembers the last template, technician name and title, organization and delivery location on this
  computer (`preferences.json`); **Clear remembered details** removes them. The recipient is never remembered.
