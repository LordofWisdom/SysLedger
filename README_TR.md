<p align="center">
  <img src="assets/logo/logo-readme.png" alt="SysLedger Logo" width="136" height="136" />
</p>

<h1 align="center">SysLedger (Türkçe Dokümantasyon)</h1>

<p align="center">
  <strong>SysLedger, Windows 10/11 bilgisayarın donanımını, yazılımını ve sağlık durumunu okur; bu bilgilerden hem sistem raporunu hem de imzaya hazır zimmet formunu hazırlar.</strong><br />
  Çevrimdışı çalışır, sunucu istemez, bilgisayarda hiçbir ayarı değiştirmez.
</p>

<p align="center">
  <a href="README.md"><strong>🇬🇧 English README (Main)</strong></a> &nbsp;·&nbsp;
  <a href="PRIVACY.md"><strong>Gizlilik ve Veri Envanteri (EN)</strong></a> &nbsp;·&nbsp;
  <a href="AI_DISCLOSURE.md"><strong>Yapay Zekâ Şeffaflık Raporu</strong></a> &nbsp;·&nbsp;
  <a href="SECURITY.md"><strong>Güvenlik Politikası</strong></a> &nbsp;·&nbsp;
  <a href="CHANGELOG.md"><strong>Değişiklik Günlüğü</strong></a>
</p>

---

## 1. Proje Özeti

SysLedger tek taramayla iki iş yapar:

1. **Sistem raporu:** Donanım, yüklü yazılımlar, ağ, güvenlik ve 30 günlük sağlık durumu; denetim, destek ve öncesi / sonrası karşılaştırması için PDF, HTML, JSON, CSV veya DOCX olarak.
2. **Zimmet:** Aynı bilgilerle teslim veya iade formunu doldurur; cihaz, seri numarası ve bağlı ekipman hazır gelir, form yazdırılıp imzalanır. Her form Excel veya Power BI için kayıt olarak da saklanır.

Merkezi envanter sistemi olmayan küçük ve orta boy kurumların IT çalışanları, saha teknisyenleri ve internete kapalı bilgisayarlar için yapılmıştır. Merkezi bir varlık yönetim sistemi değildir: ağ taramaz, cihazları uzaktan yönetmez, elektronik imza toplamaz.

**SysLedger** *(önceki önizleme adı: SysBrief / IT Cihaz Raporlama)*, Windows 10 ve Windows 11 (x64) sistemlerde hiçbir ayar, kayıt defteri veya servis değişikliği yapmadan (**salt okunur**) çalışan bir `.NET 10` / WPF masaüstü ve sessiz CLI raporlama aracıdır.

- **Tarayıcıdan Bağımsız Yerel A4 PDF Motoru:** `PDFsharp 6.2.4` (MIT) ve yerel TrueType Türkçe font gömme ile Edge, Chrome, WebView2 veya internet olmadan doğrudan A4 PDF üretir.
- **Varsayılan Olarak Tamamen Çevrimdışı:** Varsayılan ayarlarla ne açılışta ne de rapor üretimi sırasında giden ağ çağrısı yapar. Açılıştaki tek seferlik sürüm kontrolü (GitHub Releases'a tek HTTPS isteği) **varsayılan olarak kapalıdır** ve Ayarlar'dan açılır. Gelişmiş moddaki yerel ağ geçidi Ping / DNS TCP 53 testi **varsayılan olarak kapalıdır**; yalnızca kullanıcı Ayarlar'dan veya `--net-probe` ile açtığında çalışır.
- **Veri Dürüstlüğü:** Okunamayan veya yönetici yetkisi gerektiren alanlar tahmin edilmez; açıkça `Doğrulanamadı`, `Tespit Edilemedi` veya `Yönetici yetkisi gerekli` olarak işaretlenir.

---

## Ekran Görüntüleri

> Tüm görüntüler **SysLedger v0.9.6** arayüzünden %100 sentetik demo verisiyle (`CORP-LT-07`) alınmıştır; gerçek cihaz, seri numarası, ağ adresi veya kişisel veri içermez.

| Ana Pencere — Açık Tema | Ana Pencere — Koyu Tema |
| :---: | :---: |
| ![Ana Pencere Açık](docs/screenshots/02-main-light.png) | ![Ana Pencere Koyu](docs/screenshots/03-main-dark.png) |

| Rapor Merkezi (Uygulama İçi Önizleme) | Seçilenleri Karşılaştır — Trend Analizi |
| :---: | :---: |
| ![Rapor Merkezi](docs/screenshots/04-report-center.png) | ![Rapor Karşılaştırma](docs/screenshots/07-report-diff.png) |

| Zimmet Formu — Canlı Önizleme |
| :---: |
| ![Zimmet Formu](docs/screenshots/08-handover-form.png) |

Daha fazlası için [İngilizce README](README.md#2-screenshots) bölümüne bakın.

---

## 2. Temel Özellikler (`v0.9.6`)

- **Üç Raporlama Modu:**
  1. **Tek Sayfalık Özet Rapor:** Kesin 1 A4 sayfasına sığan yönetici/zimmet özeti (PDF, HTML, JSON, CSV) ile yapılandırılmış **Fiziksel Durum** (`İyi / Hafif İz / Hasarlı`), **Not**, **Teknisyen Adı**, **İmza** ve **Tarih** alanı. Teknisyen adı, demirbaş no, zimmetli kullanıcı, fiziksel durum ve notlar **Teknisyen ve Teslim** panelinden bir kez girilir; PDF, HTML, DOCX, CSV ve JSON çıktılarının hepsinde görünür.
  2. **Standart Raporlama:** Anakart/BIOS, çok kaynaklı doğrulanmış seri numarası, CPU, RAM modülleri, GPU, diskler, işletim sistemi, lisans, Entra ID / Domain / Workgroup, Fiziksel/Sanal/VPN/VLAN ağ adaptörleri, güvenlik (Secure Boot, TPM, BitLocker, Antivirüs) ve 11 kategorili 32-bit/64-bit yüklü yazılım envanteri.
  3. **Gelişmiş Raporlama:** Standart kapsam + aktif çevre birimleri (`CfgMgr32`, EDID monitörler, dock/güç, HID, USB), 30 günlük Windows Olay Günlüğü teşhisi (`Level=1` Kritik + `Level=2`/`Level=3` Disk/WHEA/Ekran/Servis çökmesi), yerel `Minidump`/`MEMORY.DMP` üstveri kontrolü, çevrimdışı Windows Update/KB analizi, detaylı Pending Reboot göstergeleri, 0–100 sağlık skoru + 4 kademeli durum (`İyi`, `Dikkat Gerekiyor`, `Kritik`, `Veri Yetersiz`) ve bağımsız **Veri Kapsama Oranı (%)**.
- **Çok Kaynaklı Seri Numarası Doğrulaması (`SerialNumberVerifier`):** `Win32_BIOS`, `Win32_ComputerSystemProduct`, `Win32_SystemEnclosure` ve `Win32_BaseBoard` kaynaklarını çapraz kontrol eder; OEM yer tutucularını (`To Be Filled By O.E.M.`, `Default string`) eler, çelişkileri ve durumları (`Doğrulandı`, `Tespit Edildi`, `Çelişkili`, `Geçersiz / Yer Tutucu`, `Eksik`, `Erişilemedi`) açıkça raporlar.
- **Geliştirici Modu ve Tanılama Dışa Aktarma Merkezi (Diagnostic Export Center):** Ayarlar altındaki isteğe bağlı **Geliştirici Seçenekleri** ile yapısal JSONL günlükleri, WMI/CIM süre ve hata kodlarını, envanter JSON/CSV çıktılarını ve 14 bölümlük `DEVELOPER_SUMMARY.md` özetini varsayılan olarak maskeli `SysLedger_Diagnostic_YYYYMMDD_HHMMSS.zip` paketi hâlinde tek tıkla dışa aktarır.
- **Raporlarım (Rapor Merkezi) ve İki Rapor Karşılaştırma (Diff):** Kalıcı yerel arşiv (`PDF/`, `HTML/`, `Archive/`, `Reports_Index.json`), sıkılaştırılmış WebView2 uygulama içi önizleme, düzeltilmiş arama kutusu odak/temizleme deneyimi, silme sonrası kesintisiz yeni rapor akışı, güvenli yeniden adlandırma (geri alma/rollback destekli), kök dizin doğrulamalı dışa aktarma, görünür öğelerle sınırlı toplu silme ve iki JSON raporunu yan yana karşılaştırma. Listeden iki raporu işaretleyip **Seçilenleri Karşılaştır** dediğinizde genel eğilim (İyileşme / Kötüleşme / Karışık / Stabil), öne çıkan bulgular, kategori filtreleri, seri numarası ve ağ adaptörü değişiklikleri ile bilet sistemlerine yapıştırılabilir Markdown özeti sunulur.
- **Maskeli Paylaşım (`--mask`):** Sistem/disk/RAM/çevre birimi/monitör seri numaraları, UUID, MAC, IPv4/IPv6, USB/PnP örnek kimlikleri, kullanıcı adları ve hesap önekleri, unvanlar, etki alanı / çalışma grubu ve Microsoft Entra kiracı adları (program ve hizmet adlarının içinde de), bulgu/uyarı metinleri ve JSON içindeki yerel kullanıcı yolları maskelenir. Bilgisayar adı; rapor içeriğinde, çıktı dosya adlarında ve `Reports_Index.json` içinde, kuruluma özel rastgele bir anahtardan (`%LocalAppData%\ITDeviceReporting\mask-alias.key`) türetilen `HOST-xxxxxx` takma adıyla değiştirilir. Böylece aynı cihazın maskeli raporları karşılaştırılabilir kalır, gerçek ad açığa çıkmaz. IPv4 / IPv6 adreslerinde yalnızca ilk oktet / ilk blok kalır (`10.*.*.*`, `fe80:****:****`).
- **Çevrimdışı Envanter Aktarımı (`--export-inventory`):** Rapor Merkezi → *Envanter Aktar* (seçili raporlar) veya komut satırı ile kayıtlı raporlardan Snipe-IT içe aktarma ekranına uygun tek bir CSV ve sürümlü JSON (`sysledger.inventory.v1`) üretir; her cihazın en yeni raporu kullanılır. Uygulama hedef sisteme bağlanmaz, dosyayı siz yüklersiniz. Ayrıntı: [docs/HANDOVER_DATA.md](docs/HANDOVER_DATA.md).
- **Zimmet Formları ve Analiz Kaydı:** *Zimmet Formu Oluştur* ile logolu, cihaz özellikli, taahhüt metinli ve imza alanlı tek sayfalık standart form üretir veya kurumun kendi Word formunu doldurur; `{{Etiket}}` içermeyen sıradan formlar da başlıklarından tanınır (FORM NO = bilgisayar adı, okunan bilgisayar, harici ekran, klavye, mouse ve dock, elle girilen aksesuarlar; zimmet, geçici zimmet ve iade formları) ve her formu Power BI'a hazır CSV tablolarına da yazar. Standart form, düzenlenebilir Word şablonu olarak da kaydedilebilir. Etiket listesi: [docs/HANDOVER_TEMPLATES.md](docs/HANDOVER_TEMPLATES.md).
- **Sessiz CLI (`--silent`):** GPO, Intune ve SCCM otomasyonu için penceresiz ve modal diyalogsuz çalışma (`0`/`1` çıkış kodları).
- **Açık/Koyu Tema (`Ctrl+T`) ve Çift Dil (`tr-TR`/`en-US`).**

### Örnek Çıktılar (`%100` Sentetik Veri — `CORP-LT-07`)
Kişisel veri içermeyen gerçek `SysLedger v0.9.6` çıktıları (`ExampleReportsTests` ile yeniden üretilebilir) [examples/](examples/README.md) klasöründe incelenebilir:
- **Tek Sayfa A4 PDF:** [Türkçe PDF](examples/CORP-LT-07_TekSayfa-Ozet_TR.pdf) · [İngilizce PDF](examples/CORP-LT-07_OnePage-Summary_EN.pdf) · [Çevrimdışı HTML](examples/CORP-LT-07_OnePage-Summary_EN.html)
- **Gelişmiş Sağlık & Envanter Raporu:** [4 Sayfalık A4 PDF](examples/CORP-LT-07_Advanced-Health-Audit_EN.pdf) · [Etkileşimli HTML](examples/CORP-LT-07_Advanced-Health-Audit_EN.html) · [JSON](examples/CORP-LT-07_Advanced-Health-Audit_EN.json) · [CSV](examples/CORP-LT-07_Advanced-Health-Audit_EN.csv)

---

## 3. Kurulum ve Çalıştırma

### Hazır Dağıtım Paketleri
- **Kurulum Sihirbazı (Önerilen):** `SysLedger-v0.9.6-Setup-win-x64.exe` (Türkçe/İngilizce, standart kullanıcı dostu kurulum, ayar ve rapor arşivini korur).
- **SysBrief (v0.9.0 – v0.9.2) Üzerine Yükseltme:** Kurulum sihirbazı eski SysBrief kurulumunu algılar, sessizce kaldırır (masaüstü kısayolu, Başlat menüsü grubu, eski `SysBrief.exe`) ve uygulamayı SysLedger adıyla kurar. `%LocalAppData%\ITDeviceReporting` altındaki ayarlarınız ve arşivlenmiş raporlarınız korunur.
- **Taşınabilir Tek Dosya EXE:** `SysLedger-v0.9.6-Portable-win-x64.exe` (kurulum ve harici `.NET` gerektirmez).
- **Slim ZIP:** `SysLedger-v0.9.6-Slim-win-x64.zip` (`.NET 10 Desktop Runtime x64` gerektirir).

### Kaynak Koddan Derleme ve Test
```powershell
dotnet build SysLedger.sln -c Release -warnaserror
dotnet test tests/ITDeviceReporting.Tests/ITDeviceReporting.Tests.csproj -c Release
dotnet run --project src\Application\ITDeviceReporting.App.csproj -c Release
```

### Sessiz CLI Örnekleri
```powershell
# Maskeli Tek Sayfalık Özet (sıfır pencere, çevrimdışı)
.\SysLedger.exe --lang tr-TR --mode OnePageSummary --out "C:\ITRaporlar" --silent --mask

# Gelişmiş Rapor (isteğe bağlı yerel LAN ping/DNS sondası açık)
.\SysLedger.exe --lang tr-TR --mode Advanced --out "C:\ITRaporlar" --silent --software --no-docx --net-probe

# Kayıtlı raporlardan çevrimdışı envanter dosyası (Snipe-IT CSV + JSON); veri toplamaz, ağa çıkmaz
.\SysLedger.exe --export-inventory "C:\ITRaporlar" --out "C:\ITRaporlar\Aktarim" --format both
```

---

## 4. Güvenlik ve Şeffaflık

- **Güvenlik Sertleştirmeleri (`v0.9.3`):** Kurcalanmış `Reports_Index.json` engellemesi, sıkılaştırılmış WebView2 önizleme sandbox'ı (`WebResourceRequested` + frame/indirme/izin bloklama), deterministik `script-src 'sha256-...'` HTML CSP, OneDrive `ReparsePoint` uyumu, `SafeProcessRunner` asenkron timeout/kill ve OWASP CSV formül koruması. Ayrıntılar: [SECURITY.md](SECURITY.md) ve [docs/CODE_REVIEW_FINDINGS.md](docs/CODE_REVIEW_FINDINGS.md).
- **Gizlilik ve Veri Envanteri:** SysLedger telemetri, analiz veya otomatik hata gönderimi içermez; raporlar yalnızca yerelde üretilir. İsteğe bağlı iki ağ özelliği vardır, ikisi de varsayılan olarak kapalıdır: GitHub sürüm kontrolü ve Gelişmiş modda yerel ağ geçidi / DNS yoklaması. Raporu kullanan kurum, raporlardaki veriden sorumludur; geliştiriciye veri gitmez. Toplanan alanlar, `--mask` ile hangilerinin gizlendiği (ve hangilerinin **görünür kaldığı**: ör. donanım, yazılım adları, birim etiketleri; teslim panelindeki kurum / departman `--mask` açıkken gizlenir), yerelde saklanan dosyalar ve OneDrive uyarısı için: [PRIVACY.md](PRIVACY.md). Bu belge bir KVKK / GDPR uyumluluk beyanı değildir; kurumun kendi değerlendirmesi için olguları verir.
- **Test Durumu (Dürüst Özet):** Windows 11 (x64) üzerinde `-warnaserror` Release derleme (0 uyarı), **472 / 472** xUnit testi (maskeli çıktı kapsamı, tek sürüm kaynağı, bağımlılık lisansı koruması, yazılım kategorileme, çok kaynaklı seri doğrulama, ağ sınıflandırma, 1 sayfalık teknisyen imza PDF'i, gizli anahtar maskeleme, Entra ID/Domain/Workgroup Diagnostic ZIP, rapor karşılaştırma eğilim analizi, tüm formatlarda teslim bilgileri ve yerelleştirme anahtarı kapsamı testleri dahil), 0 NuGet zafiyeti ve sıfır-ağ sandbox içinde canlı `--silent --mask` CLI testleri **BAŞARILI** oldu. Fiziksel Windows 10 22H2 / LTSC, fiziksel `%125`/`%150` OS DPI, GPO kısıtlı AD domain, ARM64 ve Authenticode imzalı çalıştırma henüz **GERÇEK CİHAZLARDA TEST EDİLMEDİ**. Ayrıntılar: [docs/TEST_REPORT.md](docs/TEST_REPORT.md) ve [docs/TESTING_ENTERPRISE_SCENARIOS.md](docs/TESTING_ENTERPRISE_SCENARIOS.md).
- **Kod imzalama politikası (Code signing policy):** SysLedger, [SignPath Foundation](https://signpath.org)'ın ücretsiz açık kaynak kod imzalama programına başvuru aşamasındadır. Başvuru kabul edilene kadar sürüm paketleri **imzasızdır** ve Windows SmartScreen uyarı verebilir; her indirmeyi `SHA256SUMS.txt` ile doğrulayın. Sürüm paketleri yalnızca bu depodaki herkese açık GitHub Actions iş akışıyla, GitHub'ın sunucularında derlenir ve **taslak** Release olarak oluşturulur; yayımlamayı proje sahibi elle yapar. İmza etkinleştiğinde yalnızca SysLedger'in kendi dosyaları imzalanır ve her imza isteği elle onaylanır. Roller (tek bakımcı): Yazar, İnceleyici ve Onaylayıcı **Mustafa Gültekin**. Program, kullanıcı açıkça istemedikçe ağdaki başka sistemlere bilgi göndermez. Ayrıntılar: [README → Code signing policy](README.md#code-signing-policy).
- **Yapay Zekâ ve Araç Şeffaflığı:** Projenin sahibi ve karar vericisi **Mustafa Gültekin**'dir. Geliştirme ve inceleme sürecinde kullanılan araç ve modeller (`ChatGPT Free`, `Claude Code` + `DeepSeek-V4.1-Flash`, `Claude` statik inceleme ve `Antigravity` / `Gemini 4 Neon`) v0.9.4 tamamlama turunda ve v0.9.5 Faz-2 planı / Sprint-01'de `Claude Code` (Claude Opus 5.5), v0.9.6'da `Claude Code` (Claude Opus 5.5 ve 5.6) ve maskeleme incelemesinde `Google Gemini 4 Hydrogen` rolleriyle birlikte [AI_DISCLOSURE.md](AI_DISCLOSURE.md) dosyasında açıkça belgelenmiştir.

---

## 5. Lisans ve İletişim

- **Lisans:** [MIT License](LICENSE)
- **Proje Sahibi:** Mustafa Gültekin ([GitHub](https://github.com/LordofWisdom) · [LinkedIn](https://www.linkedin.com/in/mustafa1gultekin/))
