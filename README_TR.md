<p align="center">
  <a href="https://github.com/LordofWisdom/SysLedger"><img src="assets/logo/logo-readme.png" alt="SysLedger logosu" width="96" height="96"></a>
</p>

<h1 align="center">SysLedger</h1>

<p align="center">
  <strong>Bilgisayarı okur. Zimmeti hazırlar.</strong><br>
  Bilgisayarın bilgilerinden sistem raporu ve imzaya hazır<br>zimmet formu oluşturan ücretsiz Windows programı.
</p>

<p align="center">
  <a href="https://github.com/LordofWisdom/SysLedger/releases/latest"><strong>İndir</strong></a> &nbsp;&nbsp;&nbsp;
  <a href="examples/README.md">Örnek raporlar</a> &nbsp;&nbsp;&nbsp;
  <a href="#belgeler">Belgeler</a> &nbsp;&nbsp;&nbsp;
  <a href="README.md">English</a>
</p>

<p align="center">
  <picture>
    <source srcset="docs/screenshots/tr/03-main-dark.png" media="(prefers-color-scheme: dark)">
    <img src="docs/screenshots/tr/02-main-light.png" alt="SysLedger açılış ekranı: üç rapor seçeneği, Rapor Oluştur düğmesi, son raporlar ve bilgisayarın durumu" width="880">
  </picture>
</p>

SysLedger, Windows 10 veya 11 bilgisayarın donanımını, yazılımını, ağını, güvenliğini ve sağlık durumunu okur. Bu tek taramadan hem kayıtlarınız için rapor hem de bilgisayarı teslim alan kişi için form hazırlar. İnternetsiz çalışır, sunucu ve hesap istemez, bilgisayarda hiçbir ayarı değiştirmez.

Merkezi envanter sistemi olmayan BT ekipleri, saha teknisyenleri ve internete kapalı bilgisayarlar için yapılmıştır. Merkezi bir varlık yönetim sistemi değildir: ağ taramaz, bilgisayarları uzaktan yönetmez, elektronik imza toplamaz.

## Neler yapabilirsiniz

**Bilgisayarı belgeleyin.** Ne kadar ayrıntı istediğinizi seçin:

| Rapor | İçeriği |
| --- | --- |
| Tek Sayfa Özet | Cihaz tek bir A4 sayfasında; durum notu ve imza satırıyla |
| Standart | Donanım, diskler, seri numaraları, ağ, Windows, güvenlik ve yüklü yazılımlar |
| Gelişmiş | Ek olarak bağlı cihazlar, 30 günlük Windows olayları ve nedenleriyle birlikte 0–100 arası sağlık puanı |

Raporlar PDF, HTML, JSON ve CSV olarak, isterseniz Word (DOCX) olarak da kaydedilir. PDF’i program kendisi oluşturur; tarayıcı veya Office gerekmez. [Örnek raporu açın.](examples/CORP-LT-07_TekSayfa-Ozet_TR.pdf)

**Bilgisayarın durumunu görün.** *Bu Bilgisayar* sayfası bellek, boş alan ve çalışma süresini canlı gösterir. Yanında sağlık puanı, güvenlik durumu ve dikkat isteyen konular önerileriyle birlikte yer alır.

<p align="center"><img src="docs/screenshots/tr/10-this-computer.png" alt="Bu Bilgisayar sayfası: canlı değerler, bölümleriyle sağlık puanı, bulgular, donanım ve güvenlik durumu" width="820"></p>

**Ekipmanı zimmetleyin.** Bilgisayar, seri numarası, monitör, klavye ve dock forma hazır gelir. Teslim alanı ekleyin, tek sayfayı yazdırıp imzalatın. Zimmet verme, geçici verme, iade alma ve durum tespiti için formlar vardır; kurumunuzun kendi Word formunu da yükleyebilirsiniz. Her form Excel ve Power BI için kayıt olarak saklanır.

<p align="center"><img src="docs/screenshots/tr/08-handover-form.png" alt="Teslim alan, ekipman listesi ve formun canlı önizlemesini gösteren zimmet penceresi" width="820"></p>

**Raporu yeniden bulun.** Bütün raporlar arama, filtre ve önizlemeyle tek listededir.

<p align="center"><img src="docs/screenshots/tr/04-report-center.png" alt="Raporlarım sayfası: günlere ayrılmış liste, arama ve filtreler, yanında seçilen raporun önizlemesi" width="820"></p>

**Neyin değiştiğini görün.** Aynı bilgisayarın iki raporunu karşılaştırın: onarımdan önce ve sonra ya da zimmette ve iadede.

<p align="center"><img src="docs/screenshots/tr/07-report-diff.png" alt="İki raporun iyileşen, kötüleşen ve değişen değerlerle karşılaştırması" width="720"></p>

**Saniyeler içinde paylaşın.** Raporu sohbete veya e-postaya kopyalayın, USB belleğe kaydedin ya da e-posta başlatın. Tek bir anahtar, rapor oluşturulduktan sonra bile seri numaralarını, adları, adresleri ve hesapları gizler. Bilgisayar `HOST-1A2B3C` gibi bir takma ad alır; böylece aynı cihazın raporları yine eşleştirilebilir.

**Çok sayıda bilgisayarda çalıştırın.** Intune, SCCM, Grup İlkesi veya bir betikle penceresiz başlatın, kayıtlı raporları Snipe-IT içe aktarma aracı için dosyaya aktarın.

## İndirme

Son sürümü [sürümler sayfasından](https://github.com/LordofWisdom/SysLedger/releases/latest) alın.

| Paket | Ne zaman |
| --- | --- |
| `Setup-win-x64.exe` | Kurmak istiyorsanız. Yönetici yetkisi gerekmez; güncellemede ayarlar ve raporlar korunur |
| `Portable-win-x64.exe` | USB bellekten çalışan tek dosya istiyorsanız |
| `Slim-win-x64.zip` | [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) zaten yüklüyse |

**Gereksinim:** Windows 10 (sürüm 1809 veya sonrası) ya da Windows 11, 64 bit. Program içindeki önizleme, varsa Microsoft Edge WebView2 Runtime’ı kullanır.

Paketler henüz kod imzalı değildir; Windows SmartScreen uyarabilir. İndirdiğiniz dosyayı çalıştırmadan önce değerini sürüm sayfasındaki `SHA256SUMS.txt` ile karşılaştırın:

```powershell
Get-FileHash .\SysLedger-v0.9.6-Setup-win-x64.exe -Algorithm SHA256
```

Kurulum, programın eski adı olan SysBrief’in (v0.9.0 – v0.9.2) yerini alır; ayarları ve raporları korur. Güncelleme sorun çıkarırsa [önceki sürüme dönüş adımlarına](docs/ROLLBACK.md) bakın (İngilizce).

## Betikle kullanma

```powershell
.\SysLedger.exe --silent --mode Standard --lang tr-TR --mask --out C:\ITRaporlar --result C:\ITRaporlar\sonuc.json
.\SysLedger.exe --export-inventory C:\ITRaporlar --format both --out C:\Aktarim
```

Dosyalar yazıldıysa çıkış kodu `0` olur; `--result` ne olduğunu anlatan küçük bir JSON dosyası yazar. Bütün seçenekler [otomasyon kılavuzunda](docs/AUTOMATION.md) (İngilizce).

## Gizlilik ve güvenlik

- **Salt okunur.** SysLedger hiçbir Windows ayarını, kayıt defteri değerini veya hizmeti değiştirmez.
- **Çevrimdışı.** Kullanım verisi toplamaz, sunucusu yoktur. Bağlantı kullanan iki özellik siz açana kadar kapalıdır: yeni sürüm denetimi ve yerel ağ testi (`--net-probe`).
- **Tahmin yok.** Windows’un vermediği bilgi `Doğrulanamadı` olarak işaretlenir. TPM, BitLocker ve disk sağlığı gibi bazı alanlar yönetici yetkisi ister.
- **Dosyalar sizde.** Raporlar `Belgeler\IT Device Reporting\Reports` klasörüne veya seçtiğiniz klasöre kaydedilir ve orada kalır.

Toplanan her alan ve maskelemenin onu gizleyip gizlemediği [PRIVACY.md](PRIVACY.md) belgesindedir. Güvenlik tasarımı ve açık bildirme yolu [SECURITY.md](SECURITY.md) belgesindedir (İngilizce).

**Kod imzalama:** Paketler şu an **imzasızdır**. Yayın hattı, [SignPath Foundation](https://signpath.org)’ın ücretsiz açık kaynak kod imzalama programına göre hazırlanmıştır; başvuru henüz yapılmamıştır. Politikanın tamamı [İngilizce README](README.md#code-signing-policy) içindedir.

## Projenin durumu

SysLedger, 1.0 sürümüne giden bir önizlemedir.

- **Denendi:** Her değişiklikte otomatik testler ve Windows 11 üzerinde canlı çalıştırmalar. Neyin denendiği ve denenmediği [test raporunda](docs/TEST_REPORT.md) yazar.
- **Henüz canlı denenmedi:** Windows 10 22H2 ve LTSC, %100 üzeri ekran ölçeği, ekran okuyucular, sıkı Grup İlkesi altındaki bilgisayarlar ve ARM64. Bkz. [bilinen sınırlar](docs/KNOWN_LIMITATIONS.md).
- **Sırada:** daha fazla saha testi ve imzalı paketler.

## Belgeler

Ayrıntılı belgeler İngilizcedir.

| Kimin için | Belge |
| --- | --- |
| Zimmet formu ve kendi Word formunuz | [Zimmet formları](docs/HANDOVER_TEMPLATES.md), [kayıt ve envanter verisi](docs/HANDOVER_DATA.md) |
| Betikler ve yönetim araçları | [Otomasyon](docs/AUTOMATION.md), [JSON şemaları](docs/schema) |
| Yöneticiler | [Geri dönüş](docs/ROLLBACK.md), [saha testi listesi](docs/TESTING_ENTERPRISE_SCENARIOS.md), [değişiklikler](CHANGELOG.md) |
| Geliştiriciler | [Katkı](CONTRIBUTING.md), [geliştirici kılavuzu](docs/DEVELOPMENT.md), [mimari](docs/TECHNICAL_ARCHITECTURE.md), [arayüz](docs/UI_DESIGN.md) |

## Lisans

SysLedger’ı [Mustafa Gültekin](https://github.com/LordofWisdom) ([LinkedIn](https://www.linkedin.com/in/mustafa1gultekin/)) hazırlar; [MIT Lisansı](LICENSE) ile yayımlanır. Kullanılan bileşenler: [üçüncü taraf bildirimleri](THIRD_PARTY_NOTICES.md). Geliştirmede yapay zekâ araçlarından yararlanılmıştır; hangileri ve nasıl: [AI_DISCLOSURE.md](AI_DISCLOSURE.md).

Bütün resim ve örneklerde demo verisi vardır.
