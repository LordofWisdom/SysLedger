<p align="center">
  <a href="https://github.com/LordofWisdom/SysLedger"><img src="assets/logo/logo-readme.png" alt="SysLedger logosu" width="96" height="96"></a>
</p>

<h1 align="center">SysLedger</h1>

<p align="center">Windows bilgisayarlar için sistem raporu ve zimmet formu programı</p>

<p align="center">
  <a href="https://github.com/LordofWisdom/SysLedger/releases/latest"><strong>İndir</strong></a> &nbsp;&nbsp;&nbsp;
  <a href="#başlarken">Başlarken</a> &nbsp;&nbsp;&nbsp;
  <a href="examples/README.md">Örnek raporlar</a> &nbsp;&nbsp;&nbsp;
  <a href="#belgeler">Belgeler</a> &nbsp;&nbsp;&nbsp;
  <a href="README.md">English</a>
</p>

<p align="center">
  <picture>
    <source srcset="docs/screenshots/tr/03-main-dark.png" media="(prefers-color-scheme: dark)">
    <img src="docs/screenshots/tr/02-main-light.png" alt="SysLedger açılış ekranı: üç rapor seçeneği, Raporu Oluştur düğmesi, son raporlar ve bilgisayarın durumu" width="880">
  </picture>
</p>

SysLedger, bilgisayar hazırlayan, onaran ve zimmetleyen BT çalışanları için geliştirilmiş ücretsiz bir Windows programıdır. Windows 10 veya 11 yüklü bilgisayarın donanım, yazılım, ağ ve güvenlik bilgilerini okuyup rapor olarak kaydeder. Bilgisayar birine teslim edileceği zaman zimmet formunu da aynı bilgilerle doldurur; model ve seri numaralarını tek tek elle yazmanız gerekmez.

Çalışması için internet bağlantısına, sunucuya veya üyeliğe ihtiyaç yoktur. Bilgisayardaki hiçbir ayarı değiştirmez.

## Başlarken

1. [İndirme sayfasından](https://github.com/LordofWisdom/SysLedger/releases/latest) `SysLedger-v0.9.7-Portable-win-x64.exe` dosyasını indirip açın. Kurulum yapmanıza gerek yoktur.
2. Rapor türünü seçip **Raporu Oluştur** düğmesine basın. Denenen bilgisayarlarda bu işlem 6 ile 24 saniye arasında sürdü.
3. Hazırlanan raporu açın, paylaşın ya da aynı ekrandan zimmet formunu oluşturun.

Dosyalar henüz dijital olarak imzalanmadığı için Windows ilk açılışta uyarı verebilir. Dosyayı açmadan önce nasıl kontrol edeceğiniz [İndirme](#i̇ndirme) bölümünde anlatılıyor.

## Raporlar

| Rapor | İçeriği |
| --- | --- |
| Tek sayfalık özet | Bilgisayarın temel bilgileri, durum notu ve imza alanıyla tek bir A4 sayfasında |
| Standart rapor | Donanım, diskler, seri numaraları, ağ, Windows, güvenlik ve yüklü programlar |
| Gelişmiş rapor | Standart rapordaki her şey; ayrıca bağlı cihazlar, son 30 günün Windows olayları ve sağlık skoru |

Raporlar PDF, HTML, JSON ve CSV olarak kaydedilir. İsterseniz Word dosyası da oluşturulur. Bunun için Office veya tarayıcı gerekmez. Raporların neye benzediğini [Türkçe örnek raporda](examples/CORP-LT-07_TekSayfa-Ozet_TR.pdf) görebilirsiniz.

<details>
<summary>Raporda yer alabilen bilgilerin tamamı</summary>

- **Cihaz:** üretici, model, cihaz türü, BIOS / UEFI, anakart ve seri numarası. Seri numarası Windows’un dört ayrı kaynağından karşılaştırılır; `To Be Filled By O.E.M.` gibi boş bırakılmış değerler ayıklanır.
- **Donanım:** işlemci, bellek modülleri, ekran kartı, fiziksel diskler ve sağlık durumları, bölümler, batarya.
- **Windows:** sürüm, derleme, lisans durumu, güncellemeler, bekleyen yeniden başlatma; bilgisayarın Microsoft Entra ID’ye, etki alanına veya çalışma grubuna bağlı olup olmadığı.
- **Güvenlik:** Secure Boot, TPM, BitLocker, virüsten koruma ve gelişmiş raporda güvenlik duvarı.
- **Ağ:** fiziksel, sanal ve VPN bağdaştırıcıları; IPv4 / IPv6, MAC adresi, DNS, ağ geçidi, hız ve tanımlı VLAN.
- **Yazılım:** yüklü 32 ve 64 bit programlar; sürüm, yayımcı, kurulum tarihi ve kategori bilgisiyle.
- **Bağlı cihazlar (gelişmiş):** monitör, dock, klavye, fare ve USB aygıtları.
- **Sağlık (gelişmiş):** kritik olaylar; disk, donanım, ekran kartı ve hizmet hataları; çökme kayıtları ve bilgilerin ne kadarının okunabildiği.

</details>

## Zimmet formu

Bilgisayar, seri numarası, bağlı monitör, klavye ve dock formda hazır gelir. Teslim alan kişinin bilgilerini girip formu yazdırmanız ve imzalatmanız yeterlidir. Kalıcı zimmet, geçici zimmet, iade ve durum tespiti için ayrı formlar bulunur.

Kurumunuzun kendi zimmet formu varsa Word dosyasını programa yükleyebilirsiniz; SysLedger bu formu doldurur. Oluşturulan her form, Excel ve Power BI ile açılabilen bir zimmet kaydına da eklenir.

<p align="center"><img src="docs/screenshots/tr/08-handover-form.png" alt="Teslim alan, ekipman listesi ve formun canlı önizlemesini gösteren zimmet penceresi" width="820"></p>

## Bilgisayarın durumu

*Bu Bilgisayar* sayfasında bellek kullanımı, boş disk alanı ve çalışma süresi anlık olarak görünür. Gelişmiş rapor oluşturulduysa sağlık skoru, güvenlik durumu ve ilgilenilmesi gereken konular da önerileriyle birlikte burada listelenir.

<p align="center"><img src="docs/screenshots/tr/10-this-computer.png" alt="Bu Bilgisayar sayfası: canlı değerler, bölümleriyle sağlık skoru, bulgular, donanım ve güvenlik durumu" width="820"></p>

## Raporları bulma, karşılaştırma ve paylaşma

Oluşturduğunuz bütün raporlar *Raporlarım* sayfasında durur. Arama yapabilir, türe göre süzebilir ve raporu açmadan önizleyebilirsiniz. Aynı bilgisayara ait iki raporu karşılaştırarak onarım öncesi ile sonrasını ya da teslim ile iade arasındaki farkları görebilirsiniz.

<p align="center"><img src="docs/screenshots/tr/07-report-diff.png" alt="İki raporun iyileşen, kötüleşen ve değişen değerlerle karşılaştırması" width="720"></p>

Raporu sohbete veya e-postaya yapıştırabilir, USB belleğe kaydedebilirsiniz. Bilgisayarın kime ait olduğunun görünmesini istemiyorsanız **Kimlik bilgilerini gizle** seçeneğini açın. Seri numaraları, adlar, adresler ve hesaplar rapordan çıkarılır; bilgisayar adı yerine `HOST-1A2B3C` gibi, o bilgisayarın bütün raporlarında aynı kalan bir kod yazılır.

## Birden çok bilgisayarda kullanım

SysLedger; Intune, SCCM, Grup İlkesi veya bir betik üzerinden pencere açmadan da çalıştırılabilir:

```powershell
.\SysLedger.exe --silent --mode Standard --lang tr-TR --mask --out C:\ITRaporlar --result C:\ITRaporlar\sonuc.json
```

Rapor yazıldığında çıkış kodu `0` olur, ayrıntılar sonuç dosyasında yer alır. Kayıtlı raporlar Snipe-IT’e aktarılmak üzere dışa verilebilir. Bütün seçenekler [otomasyon kılavuzunda](docs/AUTOMATION.md) açıklanmıştır (İngilizce).

SysLedger her seferinde tek bir bilgisayarı belgeler. Merkezi bir varlık yönetim sistemi değildir; ağdaki cihazları taramaz, bilgisayarları uzaktan yönetmez ve elektronik imza toplamaz.

## İndirme

Bütün dosyalar [indirme sayfasındadır](https://github.com/LordofWisdom/SysLedger/releases/latest).

| Dosya | Kime uygun |
| --- | --- |
| `Portable-win-x64.exe` | Denemek veya USB bellekte taşımak isteyenler. Tek dosyadır, kurulmaz |
| `Setup-win-x64.exe` | Kendi bilgisayarına kurmak isteyenler. Yönetici yetkisi gerekmez; güncellemelerde ayarlar ve raporlar korunur |
| `Slim-win-x64.zip` | [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) yüklü bilgisayarlar |

**Sistem gereksinimi:** 64 bit Windows 10 (sürüm 1809 ve sonrası) veya Windows 11. Program içindeki önizleme, çoğu Windows bilgisayarda hazır bulunan Microsoft Edge WebView2 Runtime’ı kullanır.

**İndirdiğiniz dosyayı kontrol edin:** Dosyalar henüz dijital olarak imzalı değildir, bu yüzden Windows SmartScreen “bilinmeyen yayımcı” uyarısı verebilir. Aşağıdaki komutun verdiği değeri indirme sayfasındaki `SHA256SUMS.txt` ile karşılaştırın. İki değer aynıysa dosya, yayımlanan dosyadır.

```powershell
Get-FileHash .\SysLedger-v0.9.7-Portable-win-x64.exe -Algorithm SHA256
```

Kurulum dosyası, programın eski adıyla yayımlanan SysBrief’in (v0.9.0 – v0.9.2) yerine geçer; ayarlarınız ve raporlarınız kaybolmaz. Güncellemeden sonra sorun yaşarsanız [önceki sürüme dönebilirsiniz](docs/ROLLBACK.md) (İngilizce).

## Gizlilik

- SysLedger yalnızca okuma yapar. Windows ayarlarını, kayıt defterini veya hizmetleri değiştirmez.
- Sunucusu yoktur, kullanım verisi toplamaz. Ağ bağlantısı kullanabilen iki özellik vardır: yeni sürüm denetimi ve yerel ağ testi. Siz açmadıkça ikisi de kapalıdır.
- Raporlar `Belgeler\IT Device Reporting\Reports` klasörüne veya seçtiğiniz klasöre kaydedilir. Program bunları hiçbir yere göndermez.
- Windows’tan okunamayan bilgiler `Doğrulanamadı` olarak gösterilir, yerine tahmini değer yazılmaz. TPM, BitLocker ve disk sağlığı bilgilerinin tamamı ancak yönetici yetkisiyle okunabilir.

Okunan bütün alanlar ve hangilerinin gizlenebildiği [PRIVACY.md](PRIVACY.md) belgesinde, güvenlik tasarımı ve güvenlik açığı bildirme yolu [SECURITY.md](SECURITY.md) belgesinde yer alır (İngilizce).

## Projenin durumu

SysLedger şu anda 1.0 öncesi önizleme sürümündedir ve farklı bilgisayarlarda denenmeye devam ediyor.

- **Şimdiye kadar denenenler:** bir Windows 11 dizüstü bilgisayar ve Microsoft Entra ID’ye bağlı bir Windows 10 22H2 masaüstü bilgisayar. Her değişiklikte otomatik testler çalıştırılır. Ayrıntılar [test raporundadır](docs/TEST_REPORT.md).
- **Henüz denenmeyenler:** Active Directory etki alanındaki bilgisayarlar, gerçek bir Intune veya SCCM ortamından dağıtım, %100’ün üzerinde ekran ölçeği, ekran okuyucular, Windows LTSC ve ARM64. Bkz. [bilinen sınırlamalar](docs/KNOWN_LIMITATIONS.md).

Bir sorunla karşılaşırsanız [buradan bildirebilirsiniz](https://github.com/LordofWisdom/SysLedger/issues). Rapor ekleyecekseniz önce kimlik bilgilerini gizleyin.

## Belgeler

Ayrıntılı belgeler İngilizcedir.

| Konu | Belgeler |
| --- | --- |
| Zimmet formları ve kendi Word formunuz | [Zimmet formları](docs/HANDOVER_TEMPLATES.md), [zimmet kaydı ve envanter verisi](docs/HANDOVER_DATA.md) |
| Betikler ve yönetim araçları | [Otomasyon](docs/AUTOMATION.md), [JSON şemaları](docs/schema) |
| Sistem yönetimi | [Önceki sürüme dönüş](docs/ROLLBACK.md), [saha testi listesi](docs/TESTING_ENTERPRISE_SCENARIOS.md), [sürüm notları](CHANGELOG.md) |
| Geliştirme | [Katkıda bulunma](CONTRIBUTING.md), [geliştirici kılavuzu](docs/DEVELOPMENT.md), [mimari](docs/TECHNICAL_ARCHITECTURE.md), [arayüz](docs/UI_DESIGN.md) |

**Kod imzalama:** Yayımlanan dosyalar şu an **imzasızdır**. Yayın süreci, [SignPath Foundation](https://signpath.org)’ın açık kaynak projelere sunduğu ücretsiz imzalama programına göre hazırlandı; henüz başvuru yapılmadı. Politikanın tamamı [İngilizce sayfadadır](README.md#code-signing-policy).

## Lisans

SysLedger, [Mustafa Gültekin](https://github.com/LordofWisdom) ([LinkedIn](https://www.linkedin.com/in/mustafa1gultekin/)) tarafından geliştirilir ve [MIT Lisansı](LICENSE) ile yayımlanır. Kullanılan bileşenler [üçüncü taraf bildirimlerinde](THIRD_PARTY_NOTICES.md), geliştirme sırasında yararlanılan yapay zekâ araçları [AI_DISCLOSURE.md](AI_DISCLOSURE.md) belgesinde listelenmiştir.

Bu sayfadaki görseller ve örnekler yalnızca demo verisi içerir.
