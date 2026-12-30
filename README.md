# Çevirgeç v3.6 — Windows 10 & Windows 11 (Global)

**Gündelik Kolaylık.** Görsel, PDF, Word, Excel, PowerPoint, video, ses, YouTube (HD MP4 / MP3) ve klasör/ZIP işlemlerinizi tek bir hafif masaüstü uygulamasında toplayan, yerel ve çevrimdışı çalışan açık kaynak dosya dönüştürücü, birleştirici ve stüdyo.

> **Bağımsız Şahsi Yazılım Bildirimi:** Çevirgeç tamamen şahsi olarak geliştirilmiş bağımsız bir yazılımdır. Herhangi bir kamu kurumu, üniversite, şirket veya özel kuruluş ile hiçbir bağlantısı, ortaklığı ya da resmi ilişkisi bulunmamaktadır.

---

## İndirme & Kurulum (Önerilen)

1. **[Releases (Sürümler)](https://github.com/Halooii/Cevirgec/releases/latest)** sayfasından **`Cevirgec-Kurulum.exe`** dosyasını indirin.
   - Tüm çevrimdışı yardımcı araçlar (`FFmpeg`, `ImageMagick`, `qpdf`, `yt-dlp`) kurulumun içinde hazır gelir; ek indirme veya komut (CMD) penceresi açılmaz.
   - Zaten Çevirgeç kuruluysa yeni sürümlerde yalnızca **`Cevirgec-Guncelleme.exe`** (~3 MB) indirerek ayarlarınızı koruyup saniyeler içinde güncelleyebilirsiniz.
2. Çift tıklayıp kurulum sihirbazından Lisans Sözleşmesini onaylayarak kurun.

---

## Öne Çıkan Özellikler (v3.6)

- **Çok Yönlü Dönüştürücü:** PNG, JPG, WEBP, BMP, TIFF, GIF, ICO, PDF, **Düzenlenebilir PDF (OCR)**, Tek PDF, **Word (DOCX)**, PPTX, **PDF Küçült**, **PDF Şifrele (AES-256)**, **Metni Kopyala (OCR)**, MP4, MP3, WAV, ZIP, Video küçültme ve isteğe bağlı arka plan silme.
- **Düzenlenebilir PDF (Windows Yerleşik OCR) & PDF Araçları:**
  - Görsellerden ve taranmış PDF'lerden sıfır ek kurulumla **Türkçe tam destekli, seçilebilir ve aranabilir PDF** oluşturma.
  - **PDF → Word (`.docx`)** (Microsoft Word / LibreOffice / Windows OCR yedekli), çevrimdışı **PDF Küçültme**, **AES-256 PDF Şifreleme / Şifre Kaldırma** ve **Panoya Metin Kopyala (OCR)**.
  - Çarkı daraltmamak için varsayılan çarkta `Tek PDF` yerine `Düzenlenebilir PDF` yer alır; `Tek PDF`, `DOCX`, `PDF küçült`, `PDF şifrele` ve `Metni kopyala` isteyenler için **Ayarlar → Çark Özellikleri**'nden tek tıkla çarka eklenebilir.
- **İlk Kurulum Yardımcı Rehberi:** İlk açılışta 5 adımlık görsel rehber gösterilir ve kapanır; isteyen ana ekrandaki `? Rehber` düğmesinden veya Ayarlar'dan dilediği zaman yeniden açıp kapatabilir.
- **Yüzen Balon & Hızlı Çark:**
  - Dosya veya klasörleri masaüstündeki yüzen balona ya da `Ctrl + Sol Tık` kısayoluyla çarka sürükleyip tek hareketle dönüştürün.
  - 8 şekil, 6 çerçeve stili, 15 saniyelik döngülü video/resim logosu, balonla eşitlenen veya bağımsız ayarlanabilen çark iç logo boyutu, sağ tıktan **`Sunum → Görsel: Arka planla al`** geçişi ve özelleştirilebilir çark dilimleri.
- **PowerPoint İyileştirmeleri:**
  - Görsellerden oluşturulan `.pptx` sunumlarında PowerPoint **Tasarım / Arka Plan** temaları serbestçe değiştirilebilir.
  - PowerPoint → PNG/JPG/WEBP dönüşümünde varsayılan olarak **Full HD (1920px) arka temalı tam slayt**, Ayarlar'dan veya balon sağ tıkından değiştirilirse **yalnızca slayt içindeki gömülü fotoğraflar** çıkarılır.
- **PDF / Word / PPTX / PNG Birleştirme & Sayfa Kırpma:** Canlı sayfa ön izleme, sürükle-bırak özel sıralama ve toplu sayfa çıkarma.
- **Stüdyo (Düzenleme Atölyesi):** Görsel boyutlandırma/filtre/yazı/logo, video kesme/döndürme/GIF/hız/15 sn çark videosu ve ses işleme.
- **YouTube HD MP4 / MP3 İndirici:** Canlı kapak/başlık ön izlemeli Full HD 1080p / 720p / 4K MP4 ve kapaklı 320/192 kbps MP3 indirme.
- **Klasör & ZIP Araçları:** Her türlü dosya/klasörü tek tıkla ZIP yapma ve Zip Slip / aygıt adı korumalı güvenli ZIP çıkarma.
- **Düşük RAM & Oyun Koruması:** Boşta ~10–17 MB RAM, tek tıkla **RAM tasarruf modu** ve tam ekran oyunlarda otomatik duraklatma.
- **Türkçe & İngilizce (Canlı Dil) + Koyu/Açık Temalar + Tek Tıkla Uygulama İçi Otomatik Güncelleme.**
- **Temiz Kaldırma:** Ayarlar → Genel & Sistem içinden tek tıkla veya Windows Yüklü Uygulamalar'dan iz bırakmadan kaldırma (kullanıcı dosyalarına dokunulmaz).

---

## Kaynaktan Derleme

Windows 10 / 11'de yerleşik `.NET Framework 4.x` (`csc.exe`) ile ek Visual Studio gerektirmeden derlenir:

```cmd
derle.bat
```

Kurulum paketlerini oluşturmak için (Inno Setup 6 gerektirir):
- Tam çevrimdışı kurulum (`tools/` dahil): `Kurulum-Olustur.bat`
- Hızlı güncelleme paketi (~3 MB): `Guncelleme-Olustur.bat`

---

## Lisans

Çevirgeç kaynak kodları **MIT Lisansı** ile dağıtılır (bkz. [LISANS.txt](LISANS.txt)).  
Üçüncü taraf araç bildirimleri için [UCUNCU-TARAF-LISANSLARI.txt](UCUNCU-TARAF-LISANSLARI.txt) dosyasına bakabilirsiniz.

*Umarım Çevirgeç ihtiyacınızı giderir. — Ç.*
