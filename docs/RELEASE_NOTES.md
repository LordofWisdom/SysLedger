# SysLedger v0.9.7 — Release Notes

[Türkçe özet aşağıda](#türkçe-özet)

SysLedger reads a Windows 10 or 11 computer and creates a system report and an equipment handover form. This version has a new window, saves reports in the right folder when an administrator password is typed, and corrects many values that Windows gives in different ways on different computers.

**Which file do I need?** `Portable` to try it out or to carry it on a USB drive, `Setup` to install it, `Slim` if the .NET 10 Desktop Runtime is already installed.

## What is new

- **New window.** *Home*, *This Computer* and *Reports* are now on the left, with one page beside them. You choose a report and select *Create Report*; there are no questions in between.
- **This Computer** shows memory, free space and running time as they change, together with the health score, the security state and what needs attention.
- **Sharing.** Copy a report into a chat or an e-mail, or save a copy. Identifying data can now also be hidden after the report was created.
- **Keyboard and contrast themes.** All pages can be reached with the keyboard, and the program takes over the colors of a Windows contrast theme.

## What was corrected

- **Reports in the wrong folder.** When a standard user typed the password of another administrator, reports went to the administrator's folders. They now go to the person who is signed in to Windows.
- **Wear, temperature and operating hours of drives** were never shown, not even with administrator rights. They are read now.
- **BitLocker, drive health, domain membership and network adapters** are no longer reported with a definite value when Windows gave an incomplete answer.
- **A report folder on a server that does not answer** no longer blocks the program. After four seconds it uses a folder on the computer and tells you.
- **Printed web reports** no longer cut off the program list, and Turkish reports show program categories in Turkish.
- **The preview inside the program** can no longer connect to any address, even if somebody places a changed file in the report folder.

## Before you update

- Settings and reports are kept. If you need to, you can [go back to v0.9.6](https://github.com/LordofWisdom/SysLedger/blob/main/docs/ROLLBACK.md).
- The health score of the same computer can be lower than before, because warnings about drives and their wear now count.
- Scripts: failed runs now end with exit code `1`, `2` or `3` instead of always `1`. If your script tests for "not 0", nothing changes. See the [automation guide](https://github.com/LordofWisdom/SysLedger/blob/main/docs/AUTOMATION.md).

## Check the download

The files are **not code-signed** yet, so Windows SmartScreen may warn about an unknown publisher. Compare the SHA-256 value of the file with `SHA256SUMS.txt` before you open it:

```powershell
Get-FileHash .\SysLedger-v0.9.7-Portable-win-x64.exe -Algorithm SHA256
```

## What was tested

- 966 automated tests; installation, update from v0.9.6, return to v0.9.6 and removal on a Windows Server test computer.
- Real reports on a Windows 11 laptop and on a Windows 10 22H2 desktop joined to Microsoft Entra ID.
- **Not tested yet:** Active Directory and hybrid devices, a real Intune or SCCM deployment, real drive wear values with administrator rights, display scaling above 100 %, screen readers, printing on paper, Windows LTSC and ARM64.

This is a preview on the way to version 1.0. Please report problems in the [issues](https://github.com/LordofWisdom/SysLedger/issues), and hide identifying data before you attach a report.

[All changes](https://github.com/LordofWisdom/SysLedger/blob/main/CHANGELOG.md) · [Test report](https://github.com/LordofWisdom/SysLedger/blob/main/docs/TEST_REPORT.md) · [Known limitations](https://github.com/LordofWisdom/SysLedger/blob/main/docs/KNOWN_LIMITATIONS.md)

## Türkçe özet

SysLedger, Windows 10 ve 11 bilgisayarların bilgilerini okuyup sistem raporu ve zimmet formu hazırlar.

**Hangi dosyayı indirmeliyim?** Denemek veya USB bellekte taşımak için `Portable`, bilgisayara kurmak için `Setup`, .NET 10 Desktop Runtime zaten yüklüyse `Slim`.

**Yenilikler**

- Program penceresi yenilendi. *Ana Sayfa*, *Bu Bilgisayar* ve *Raporlarım* solda yer alıyor. Rapor türünü seçip *Raporu Oluştur* düğmesine basmanız yeterli.
- *Bu Bilgisayar* sayfasında bellek, boş disk alanı ve çalışma süresi anlık olarak görünüyor; sağlık skoru ve güvenlik durumu da aynı sayfada.
- Raporu sohbete veya e-postaya yapıştırabilir, kopyasını kaydedebilirsiniz. Kimlik bilgilerini rapor oluşturulduktan sonra da gizleyebilirsiniz.

**Düzeltmeler**

- Standart kullanıcı başka bir yönetici hesabının parolasını girdiğinde raporlar yöneticinin klasörüne gidiyordu. Artık Windows’ta oturum açmış kişinin klasörüne kaydediliyor.
- Disklerin aşınma, sıcaklık ve çalışma saati bilgileri yönetici yetkisiyle bile görünmüyordu; artık okunuyor.
- Rapor klasörü ulaşılamayan bir sunucudaysa program beklemede kalmıyor, bilgisayardaki bir klasörü kullanıp bunu bildiriyor.

**Bilmeniz gerekenler:** Ayarlarınız ve raporlarınız korunur. Dosyalar henüz dijital olarak imzalı değildir; Windows uyarı verirse dosyanın SHA-256 değerini `SHA256SUMS.txt` ile karşılaştırın. Active Directory, gerçek Intune / SCCM dağıtımı, %100’ün üzerinde ekran ölçeği ve kâğıda yazdırma henüz denenmedi.
