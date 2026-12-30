using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Cevirgec
{
    /// <summary>
    /// Türkçe (varsayılan) ve İngilizce (Global) canlı dil desteği.
    /// Yeniden başlatma gerekmeden tüm pencereleri, menüleri, sütunları ve bildirimleri çevirir.
    /// </summary>
    internal static class L
    {
        public static string Current { get; private set; }
        public static bool IsEn { get { return Current == "en"; } }

        private static readonly ConditionalWeakTable<object, string> _origText = new ConditionalWeakTable<object, string>();
        private static readonly Dictionary<string, string> _trToEn = new Dictionary<string, string>(StringComparer.Ordinal);

        static L()
        {
            Current = "tr";
            InitDictionary();
        }

        public static void SetLanguage(string code)
        {
            Current = string.Equals(code, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "tr";
        }

        public static string T(string tr, string en)
        {
            return IsEn ? en : tr;
        }

        public static string Tr(string trText)
        {
            if (!IsEn || string.IsNullOrEmpty(trText)) return trText ?? "";
            string hit;
            if (_trToEn.TryGetValue(trText, out hit)) return hit;
            return TranslateDynamic(trText);
        }

        public static string TranslateMessage(string trMessage)
        {
            if (!IsEn || string.IsNullOrEmpty(trMessage)) return trMessage ?? "";
            string exact;
            if (_trToEn.TryGetValue(trMessage, out exact)) return exact;

            // Satir satir cevir (dosya yollarini koru)
            string[] lines = trMessage.Replace("\r\n", "\n").Split('\n');
            StringBuilder sb = new StringBuilder(trMessage.Length + 32);
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) sb.Append(Environment.NewLine);
                string line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) continue;
                string trLine;
                if (_trToEn.TryGetValue(line, out trLine))
                    sb.Append(trLine);
                else
                    sb.Append(TranslateDynamic(line));
            }
            return sb.ToString();
        }

        private static string TranslateDynamic(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;

            // Dinamik kaliplar
            Match m;
            m = Regex.Match(s, @"^Bitti\. Başarılı: (\d+), hatalı: (\d+)$");
            if (m.Success) return string.Format("Done. Succeeded: {0}, failed: {1}", m.Groups[1].Value, m.Groups[2].Value);

            m = Regex.Match(s, @"^Bitti\. Başarılı: (\d+) / (\d+)$");
            if (m.Success) return string.Format("Done. Succeeded: {0} / {1}", m.Groups[1].Value, m.Groups[2].Value);

            m = Regex.Match(s, @"^Dosyalar \((\d+)\) — sürükleyip bırakabilirsiniz$");
            if (m.Success) return string.Format("Files ({0}) — drag and drop here", m.Groups[1].Value);

            m = Regex.Match(s, @"^Görünürlük %(\d+)$");
            if (m.Success) return string.Format("Opacity {0}%", m.Groups[1].Value);

            m = Regex.Match(s, @"^(\d+) öğe tek ZIP dosyasında sıkıştırılacak\. Arşiv adını yazın:$");
            if (m.Success) return string.Format("{0} items will be compressed into one ZIP archive. Enter the archive name:", m.Groups[1].Value);

            m = Regex.Match(s, @"^(\d+) dosya dönüştürülecek\. Ortak bir ad yazabilir veya boş bırakıp dosyaların kendi adlarını koruyabilirsiniz:$");
            if (m.Success) return string.Format("{0} files will be converted. Enter a common name or leave blank to keep original names:", m.Groups[1].Value);

            m = Regex.Match(s, @"^(\d+) görsel tek PDF dosyasında birleştirilecek\. Dosya adını yazın:$");
            if (m.Success) return string.Format("{0} images will be combined into one PDF. Enter the file name:", m.Groups[1].Value);

            m = Regex.Match(s, @"^(\d+) görselden PowerPoint sunumu oluşturulacak\. Sunum adını yazın:$");
            if (m.Success) return string.Format("A PowerPoint presentation will be created from {0} images. Enter the presentation name:", m.Groups[1].Value);

            m = Regex.Match(s, @"^(\d+) görsel sunuma eklenecek\. Çıktı sunumunun adını yazın:$");
            if (m.Success) return string.Format("{0} images will be added to the presentation. Enter the output name:", m.Groups[1].Value);

            m = Regex.Match(s, @"^(\d+) Word belgesi PPTX'e dönüştürülecek\. Ortak bir ad yazabilir veya boş bırakıp kendi adlarını koruyabilirsiniz:$");
            if (m.Success) return string.Format("{0} Word documents will be converted to PPTX. Enter a common name or leave blank to keep original names:", m.Groups[1].Value);

            m = Regex.Match(s, @"^(\d+) PDF dosyası PPTX'e dönüştürülecek\. Ortak bir ad yazabilir veya boş bırakıp kendi adlarını koruyabilirsiniz:$");
            if (m.Success) return string.Format("{0} PDF files will be converted to PPTX. Enter a common name or leave blank to keep original names:", m.Groups[1].Value);

            m = Regex.Match(s, @"^(\d+) dosya ayrı PPTX olarak kaydedilecek\. Ortak bir ad yazabilir veya boş bırakıp kendi adlarını koruyabilirsiniz:$");
            if (m.Success) return string.Format("{0} files will be saved as separate PPTX files. Enter a common name or leave blank to keep original names:", m.Groups[1].Value);

            m = Regex.Match(s, @"^(\d+) dosya işlenecek\. Ortak bir ad yazabilir veya boş bırakıp kendi adlarını koruyabilirsiniz:$");
            if (m.Success) return string.Format("{0} files will be processed. Enter a common name or leave blank to keep original names:", m.Groups[1].Value);

            m = Regex.Match(s, @"^(\d+) fotoğraf sunumun sonuna eklendi:$");
            if (m.Success) return string.Format("{0} images appended to the presentation:", m.Groups[1].Value);

            m = Regex.Match(s, @"^PDF hazır \((\d+) sayfa\):$");
            if (m.Success) return string.Format("PDF ready ({0} pages):", m.Groups[1].Value);

            m = Regex.Match(s, @"^PPTX hazır \((\d+) slayt\):$");
            if (m.Success) return string.Format("PPTX ready ({0} slides):", m.Groups[1].Value);

            m = Regex.Match(s, @"^Word belgeleri birleştirildi \((\d+) belge\):$");
            if (m.Success) return string.Format("Word documents merged ({0} documents):", m.Groups[1].Value);

            m = Regex.Match(s, @"^(\d+) ayrı PPTX dosyası oluşturuldu\.$");
            if (m.Success) return string.Format("{0} separate PPTX files created.", m.Groups[1].Value);

            m = Regex.Match(s, @"^(\d+) Word belgesi PPTX'e aktarıldı\.$");
            if (m.Success) return string.Format("{0} Word documents exported to PPTX.", m.Groups[1].Value);

            m = Regex.Match(s, @"^(\d+) PDF dosyası PPTX'e aktarıldı\.$");
            if (m.Success) return string.Format("{0} PDF files exported to PPTX.", m.Groups[1].Value);

            m = Regex.Match(s, @"^15 sn video döngüsü hazır \((\d+) kare\)\.$");
            if (m.Success) return string.Format("15s video loop ready ({0} frames).", m.Groups[1].Value);

            m = Regex.Match(s, @"^Örnek: (.+)$");
            if (m.Success)
            {
                string rest = m.Groups[1].Value;
                if (rest == "Her dosya kendi orijinal adıyla kaydedilir.")
                    return "Preview: Each file keeps its original name.";
                return "Preview: " + rest;
            }

            if (s.StartsWith("İşleniyor "))
                return "Processing " + s.Substring("İşleniyor ".Length);
            if (s.StartsWith("Duraklatıldı:"))
                return "Paused:" + s.Substring("Duraklatıldı:".Length);

            return s;
        }

        private static string GetOrStoreOriginal(object key, string currentText)
        {
            if (key == null) return currentText ?? "";
            string orig;
            if (_origText.TryGetValue(key, out orig)) return orig;
            string val = currentText ?? "";
            _origText.Add(key, val);
            return val;
        }

        public static void ApplyToControl(Control root)
        {
            if (root == null || root.IsDisposed) return;

            if (root is Form || root is Button || root is Label || root is CheckBox || root is RadioButton || root is GroupBox || root is LinkLabel)
            {
                string cur = root.Text ?? "";
                // Dinamik sayi/dosya yolu icermeyen veya sozlukte olan metinleri cevir
                string orig = GetOrStoreOriginal(root, cur);
                if (!string.IsNullOrEmpty(orig))
                {
                    string target = IsEn ? Tr(orig) : orig;
                    if (root.Text != target) root.Text = target;
                }
            }
            else if (root is ListView)
            {
                ListView lv = (ListView)root;
                foreach (ColumnHeader col in lv.Columns)
                {
                    string orig = GetOrStoreOriginal(col, col.Text);
                    string target = IsEn ? Tr(orig) : orig;
                    if (col.Text != target) col.Text = target;
                }
            }
            else if (root is ComboBox)
            {
                root.Invalidate();
            }

            foreach (Control child in root.Controls)
                ApplyToControl(child);
        }

        public static void ApplyToMenu(ToolStrip menu)
        {
            if (menu == null || menu.IsDisposed) return;
            foreach (ToolStripItem item in menu.Items)
                ApplyToMenuItem(item);
        }

        private static void ApplyToMenuItem(ToolStripItem item)
        {
            if (item == null || item is ToolStripSeparator) return;
            string orig = GetOrStoreOriginal(item, item.Text);
            if (!string.IsNullOrEmpty(orig))
            {
                string target = IsEn ? Tr(orig) : orig;
                if (item.Text != target) item.Text = target;
            }
            ToolStripDropDownItem ddi = item as ToolStripDropDownItem;
            if (ddi != null && ddi.DropDownItems != null)
            {
                foreach (ToolStripItem sub in ddi.DropDownItems)
                    ApplyToMenuItem(sub);
            }
        }

        private static void Add(string tr, string en)
        {
            _trToEn[tr] = en;
        }

        private static void InitDictionary()
        {
            // ---- Genel & Ortak Dugmeler ----
            Add("Çevirgeç", "Cevirgec");
            Add("Tamam", "OK");
            Add("İptal", "Cancel");
            Add("İptal et", "Cancel");
            Add("İptal Et", "Cancel");
            Add("Evet", "Yes");
            Add("Hayır", "No");
            Add("Kapat", "Close");
            Add("Vazgeç", "Cancel");
            Add("Devam Et", "Continue");
            Add("Uygula", "Apply");
            Add("Temizle", "Clear");
            Add("Yenile", "Refresh");
            Add("Tazele", "Refresh");
            Add("Kaldır", "Remove");
            Add("Seç", "Select");
            Add("Aç", "Open");
            Add("Hazır.", "Ready.");
            Add("Hazır!", "Ready!");
            Add("İptal edildi.", "Cancelled.");
            Add("Hata.", "Error.");
            Add("Hata oluştu", "An error occurred");
            Add("Tamamlandı.", "Completed.");
            Add("Bekliyor", "Waiting");
            Add("Sırada", "Queued");
            Add("Eklendi", "Added");
            Add("Desteklenmiyor", "Unsupported");
            Add("Dosya", "File");
            Add("Boyut", "Size");
            Add("Durum", "Status");

            // ---- Ana Pencere (MainForm) ----
            Add("Bırakın, dönüştürün. Çift tık: düzenle.", "Drop & convert. Double-click to edit.");
            Add("AI Doğrula", "AI Verify");
            Add("Ayarlar", "Settings");
            Add("Birleştir", "Merge");
            Add("Stüdyo", "Studio");
            Add("Dosya Dönüştürücü", "File Converter");
            Add("YouTube İndir (HD MP4 / MP3)", "YouTube Downloader (HD MP4 / MP3)");
            Add("Dosyaları buraya sürükleyip bırakın\r\nveya alttaki 'Dosya ekle' düğmesini kullanın.", "Drag and drop files here\r\nor click 'Add files' below.");
            Add("Hedef biçim", "Target format");
            Add("Tek PDF", "Single PDF");
            Add("Arka planı sil", "Remove background");
            Add("Video küçült", "Compress video");
            Add("PDF → PPTX aktarım modu", "PDF → PPTX export mode");
            Add("Birebir (sayfa görselleri — kaymaz)", "Exact (page images — lossless layout)");
            Add("Düzenlenebilir metin (LibreOffice)", "Editable text (LibreOffice)");
            Add("Kalite (1 - 100)", "Quality (1 - 100)");
            Add("En büyük genişlik (0 = koru)", "Max width (0 = keep)");
            Add("Fotoğraf bilgisini (EXIF) temizle", "Strip photo metadata (EXIF)");
            Add("Kayıt klasörü", "Output folder");
            Add("Seç…", "Browse…");
            Add("Aynı klasör", "Same folder");
            Add("Son çıktıyı göster", "Show last output");
            Add("Yüzen balon", "Floating wheel");
            Add("Çark logosu", "Wheel logo");
            Add("Varsayılan", "Default");
            Add("Dosya ekle", "Add files");
            Add("Klasör ekle", "Add folder");
            Add("Klasöre çıkar", "Extract ZIP");
            Add("ZIP Arşivi Adı", "ZIP Archive Name");
            Add("ZIP için önce dosya veya klasör ekleyin.", "Please add files or folders for ZIP first.");
            Add("Seçileni çıkar", "Remove selected");
            Add("Tamamen kapat", "Quit completely");
            Add("Dönüştür", "Convert");
            Add("Aynı anda işlem (0 = oto)", "Parallel jobs (0 = auto)");
            Add("Tam ekran oyun açılınca duraklat", "Pause during fullscreen games");
            Add("Windows açılışında başlat", "Start with Windows");
            Add("Sıra: otomatik", "Sort: auto");
            Add("Sıra: ada göre", "Sort: by name");
            Add("Sıra: tarihe göre", "Sort: by date");
            Add("Sıra: eklediğim gibi", "Sort: as added");

            // ---- Tepsi & Liste Menuleri ----
            Add("Çevirgeç'i aç", "Open Cevirgec");
            Add("MP4 / MP3 → PPTX", "MP4 / MP3 → PPTX");
            Add("AI Resim Doğrula…", "Verify AI Image…");
            Add("PDF / Word / PPTX / PNG Birleştir", "Merge PDF / Word / PPTX / PNG");
            Add("Tema & Çark Ayarları…", "Theme & Wheel Settings…");
            Add("Çark logosu (Görsel / 15 sn Video)…", "Wheel logo (Image / 15s Video)…");
            Add("Çark logosu (Resim / 15 sn Video)…", "Wheel logo (Image / 15s Video)…");
            Add("Varsayılan çark logosu", "Default wheel logo");
            Add("Varsayılan çark logosuna dön", "Reset to default wheel logo");
            Add("Varsayılan çark logosuna dön (aktif)", "Reset to default wheel logo (active)");
            Add("Balonu göster / gizle", "Show / hide floating wheel");
            Add("Balonu gizle", "Hide floating wheel");
            Add("Ana pencereyi aç", "Open main window");
            Add("Ctrl + sol tık sürükleme kısayolu", "Ctrl + left-drag shortcut");
            Add("RAM tasarruf modu", "RAM saver mode");
            Add("MP4 / MP3 / Görsel → PPTX Ayarları…", "MP4 / MP3 / Image → PPTX Settings…");
            Add("Dosya konumunu aç", "Open file location");
            Add("Çerçeveyi göster", "Show frame");
            Add("Çerçeveyi göster (Kaldırmak için tıkla)", "Show frame (Click to hide)");
            Add("Çerçeveyi göster (Açmak için tıkla)", "Show frame (Click to show)");
            Add("Balon şekli", "Wheel shape");
            Add("Uygulama teması", "App theme");
            Add("Balon teması", "Wheel theme");
            Add("Menü yazı boyutu", "Menu font size");
            Add("Menü yazı:", "Menu font:");
            Add("Büyük (Daha okunaklı)", "Large (More readable)");
            Add("Büyük", "Large");
            Add("Kompakt", "Compact");
            Add("Balonu ekrana getir (ortala)", "Bring wheel to screen (center)");
            Add("Logo renk uyumu", "Logo color harmony");
            Add("Çark / Logo boyutu", "Wheel / Logo size");
            Add("Görünürlük", "Opacity");
            Add("%100 (Tam)", "100% (Full)");
            Add("Uygulama temasını kullan", "Use app theme");
            Add("Resimden otomatik al", "Auto from image");

            // ---- Ayarlar (SettingsForm) ----
            Add("Ayarlar — Tema, Şekil & Çark", "Settings — Theme, Shape & Wheel");
            Add("Tema, Balon Şekli & Çerçeve Ayarları", "Theme, Wheel Shape & Frame Settings");
            Add("Uygulama Teması (Ana Pencere)", "App Theme (Main Window)");
            Add("Hazır tema:", "Preset theme:");
            Add("Özel renkler:", "Custom colors:");
            Add("Arka Plan Rengi", "Background Color");
            Add("Vurgu Rengi", "Accent Color");
            Add("Tema değişince balon şeklini de temaya göre değiştir", "Also adapt wheel shape when changing theme");
            Add("Balon Logosu (Görsel / 15 sn Video) & Boyut", "Wheel Logo (Image / 15s Video) & Size");
            Add("Görsel / Video Logo Seç…", "Select Image / Video Logo…");
            Add("Video hazırlanıyor…", "Preparing video…");
            Add("Varsayılan Logoya Dön", "Reset Default Logo");
            Add("Manuel boyut:", "Manual size:");
            Add("Görünürlük:", "Opacity:");
            Add("Logo uyumu:", "Logo harmony:");
            Add("Balon Şekli & Çerçeve", "Wheel Shape & Frame");
            Add("Balon şekli:", "Wheel shape:");
            Add("Çerçeve:", "Frame:");
            Add("Kalınlık:", "Thickness:");
            Add("Çerçeve rengi:", "Frame color:");
            Add("Çerçeve Rengi Seç", "Pick Frame Color");
            Add("Tema Rengini Kullan", "Use Theme Color");
            Add("Yüzen Çark & Balon Teması", "Floating Wheel Theme");
            Add("Resimden otomatik al", "Auto from image");
            Add("Uygulama teması", "App theme");
            Add("Sabit / Özel tema", "Fixed / Custom");
            Add("Arka Plan", "Background");
            Add("Halka 1", "Ring 1");
            Add("Halka 2", "Ring 2");
            Add("Hazır balon teması:", "Wheel theme preset:");
            Add("Canlı Balon Ön İzleme", "Live Wheel Preview");
            Add("İpucu: Görsel veya 15 sn video sürükleyip bırakabilirsiniz.", "Tip: Drag & drop an image or 15s video here.");
            Add("Genel", "General");
            Add("Yüzen balonu göster", "Show floating wheel");
            Add("Ctrl + sürükle kısayolu", "Ctrl + drag shortcut");
            Add("Tema & Çarkı Sıfırla", "Reset Theme & Wheel");
            Add("Dil / Language:", "Language:");

            // Tema, Sekil, Cerceve ve Uyum isimleri
            Add("Gece / Mint (Varsayılan)", "Night / Mint (Default)");
            Add("Derin Okyanus (Mavi)", "Deep Ocean (Blue)");
            Add("Mor Stüdyo", "Purple Studio");
            Add("Zümrüt (Koyu Yeşil)", "Emerald (Dark Green)");
            Add("Kömür & Kehribar", "Charcoal & Amber");
            Add("Koyu Yakut", "Dark Crimson");
            Add("Açık (Gündüz)", "Light (Daylight)");
            Add("Özel Renkler", "Custom Colors");
            Add("Yuvarlak (Daire)", "Circle");
            Add("Kare (Yumuşak Köşeli)", "Rounded Square");
            Add("Altıgen (Hexagon)", "Hexagon");
            Add("Kalp", "Heart");
            Add("Elmas (Baklava)", "Diamond");
            Add("Yıldız (5 Köşe)", "Star (5-Point)");
            Add("Sekizgen", "Octagon");
            Add("Kalkan", "Shield");
            Add("Geçişli (Gradient)", "Gradient");
            Add("Düz Tek Renk", "Solid Color");
            Add("Çift Çizgi", "Double Line");
            Add("Kesik Çizgi", "Dashed");
            Add("Parlak / Glow", "Glow");
            Add("Çerçevesiz", "Frameless");
            Add("Otomatik (Temaya uyumlu)", "Auto (Theme matched)");
            Add("Tam tema tonu (Duotone)", "Full theme tone (Duotone)");
            Add("Hafif tema uyumu", "Subtle theme tint");
            Add("Orijinal renkler", "Original colors");

            // ---- YouTube Paneli (YouTubePanel) ----
            Add("YouTube Video / Müzik Bağlantısı (HD MP4 & MP3)", "YouTube Video / Music URL (HD MP4 & MP3)");
            Add("Yapıştır", "Paste");
            Add("Bilgi Getir", "Fetch Info");
            Add("Alınıyor…", "Fetching…");
            Add("HD İndir", "Download HD");
            Add("Kuyruğa Ekle", "Add to Queue");
            Add("YouTube bağlantısı yapıştırıp 'Bilgi Getir' veya doğrudan 'HD İndir' tıklayın.", "Paste a YouTube link and click 'Fetch Info' or 'Download HD'.");
            Add("Desteklenenler: youtube.com/watch, youtu.be, youtube.com/shorts, music.youtube.com\r\nMP4 ve MP3 seçimlerinde video kapağı burada ön izleme olarak gösterilir.", "Supported: youtube.com/watch, youtu.be, youtube.com/shorts, music.youtube.com\r\nVideo cover thumbnail is previewed here for both MP4 and MP3.");
            Add("Kalite & Kayıt Ayarları", "Quality & Output Settings");
            Add("Biçim / Kalite:", "Format / Quality:");
            Add("Kayıt klasörü:", "Output folder:");
            Add("Klasör Seç…", "Browse…");
            Add("Klasörü Aç", "Open Folder");
            Add("İndirme bitince dönüştürücü listesine de otomatik ekle", "Automatically add downloaded file to converter list");
            Add("Araçları Yenile", "Refresh Tools");
            Add("yt-dlp Bul / Kur", "Find / Install yt-dlp");
            Add("İndirme Kuyruğu & Durum", "Download Queue & Status");
            Add("Video / Bağlantı", "Video / Link");
            Add("Biçim", "Format");
            Add("Durum / İlerleme", "Status / Progress");
            Add("Hazır. İndirilen videolar HD kalitede kaydedilir.", "Ready. Downloaded videos are saved in HD quality.");
            Add("Klasörde Göster", "Show in Folder");
            Add("Kuyruk temizlendi.", "Queue cleared.");
            Add("MP4 Video — Full HD (1080p · H.264/AAC)", "MP4 Video — Full HD (1080p · H.264/AAC)");
            Add("MP4 Video — HD (720p · H.264/AAC)", "MP4 Video — HD (720p · H.264/AAC)");
            Add("MP4 Video — En Yüksek Kalite (4K / 2K / HD)", "MP4 Video — Highest Quality (4K / 2K / HD)");
            Add("MP3 Ses — Yüksek Kalite (320 kbps + Kapak)", "MP3 Audio — High Quality (320 kbps + Cover)");
            Add("MP3 Ses — Standart (192 kbps + Kapak)", "MP3 Audio — Standard (192 kbps + Cover)");
            Add("MP4 En Yüksek", "MP4 Max HD");

            // ---- Studiyo (StudioForm) ----
            Add("Çevirgeç Stüdyo", "Cevirgec Studio");
            Add("Dosya seç", "Pick files");
            Add("Resim", "Image");
            Add("Video", "Video");
            Add("Ses", "Audio");
            Add("Logo", "Logo");
            Add("Yapay Zekâ", "AI Assist");
            Add("Canlı ön izleme", "Live preview");
            Add("Önce (Orijinal)", "Before (Original)");
            Add("Sonra (Düzenli)", "After (Edited)");
            Add("▶ Oynat", "▶ Play");
            Add("❚❚ Duraklat", "❚❚ Pause");
            Add("Başlangıç yap", "Set start");
            Add("Bitiş yap", "Set end");
            Add("Harici aç", "Open ext.");
            Add("Büyük ön izleme", "Large preview");
            Add("Dosyayı aç / oynat", "Open / play file");
            Add("Bir dosya seçin. Logo ve yazıyı ön izlemede fareyle sürükleyebilirsiniz.", "Select a file. You can drag logo and text directly on the preview.");
            Add("Çıktının klasörünü aç", "Open output folder");
            Add("Hazır ölçü", "Size preset");
            Add("Orijinal ölçü", "Original size");
            Add("Genişlik × Yükseklik", "Width × Height");
            Add("Yerleştirme", "Fit mode");
            Add("Döndür", "Rotate");
            Add("Renk filtresi", "Color filter");
            Add("Yazı (isteğe bağlı)", "Text (optional)");
            Add("Yazı tipi / stili", "Font / style");
            Add("Font ekle", "Add font");
            Add("Konum / punto", "Position / size");
            Add("Renk / kontur", "Color / stroke");
            Add("Yazı rengi", "Text color");
            Add("Kontur", "Stroke");
            Add("Kalınlık", "Width");
            Add("Arka kutu", "Back box");
            Add("Serbest konum (X, Y)", "Free position (X, Y)");
            Add("(sağ panelde fareyle taşı)", "(drag on right preview)");
            Add("Ücretsiz font indir (Google Fonts)", "Download free fonts (Google Fonts)");
            Add("İndirdiğiniz .ttf / .otf fontları 'Font ekle' ile anında yükleyip kullanabilirsiniz. Orijinal dosyalarınız değişmez.", "Load downloaded .ttf / .otf fonts via 'Add font'. Your original files are never modified.");
            Add("Doldur (taşanı kırp)", "Fill (crop excess)");
            Add("Sığdır (beyaz boşluk)", "Fit (white padding)");
            Add("Esnet", "Stretch");
            Add("Yok", "None");
            Add("90° Saat Yönü", "90° Clockwise");
            Add("90° Sola", "90° Counter-CW");
            Add("Yatay Çevir", "Flip Horizontal");
            Add("Yok (Orijinal)", "None (Original)");
            Add("Siyah-Beyaz", "Black & White");
            Add("Canlı & Keskin", "Vivid & Sharp");
            Add("Sıcak Sinematik", "Warm Cinematic");
            Add("Soğuk Ton", "Cool Tone");
            Add("Hafif Bulanık", "Soft Blur");
            Add("Kalın", "Bold");
            Add("Normal", "Regular");
            Add("İtalik", "Italic");
            Add("Kalın İtalik", "Bold Italic");
            Add("Üst", "Top");
            Add("Orta", "Center");
            Add("Alt", "Bottom");
            Add("Serbest (fareyle taşı)", "Free (drag with mouse)");
            Add("İşlem", "Operation");
            Add("Başlangıç", "Start");
            Add("Bitiş", "End");
            Add("Kes (başlangıç - bitiş)", "Trim (start - end)");
            Add("Sesi kaldır", "Remove audio");
            Add("Sesi MP3 olarak ayır", "Extract audio as MP3");
            Add("Dikey 9:16 (Reels)", "Vertical 9:16 (Reels)");
            Add("Kare 1:1", "Square 1:1");
            Add("Yatay 16:9", "Landscape 16:9");
            Add("90 derece döndür", "Rotate 90 degrees");
            Add("2 kat hızlandır", "Speed up 2x");
            Add("GIF yap", "Convert to GIF");
            Add("Bir kare fotoğraf al", "Capture single frame");
            Add("Küçült", "Compress");
            Add("Birleştir (listedeki sırayla)", "Concatenate (list order)");
            Add("Yavaşlat (0,5 kat)", "Slow down (0.5x)");
            Add("Seçili videoyu 15 sn Çark Logosu Yap", "Use Selected Video as 15s Wheel Logo");
            Add("Videonun ilk 15 saniyesini anında yüzen çark logosu olarak oynatır.", "Loops the first 15 seconds of the video as your floating wheel logo.");
            Add("Sessiz kısımları at", "Remove silence");
            Add("Ses düzeyini dengele", "Normalize loudness");
            Add("Arka plan gürültüsünü azalt", "Reduce background noise");
            Add("1,5 kat hızlandır", "Speed up 1.5x");
            Add("Sesi yükselt (+6 dB)", "Boost volume (+6 dB)");
            Add("Yumuşak giriş / çıkış (Fade)", "Smooth fade in / out");
            Add("Videodan da doğrudan ses alınabilir. Çıktı yüksek kaliteli MP3 olur.", "Audio can also be extracted from videos. Output is high-quality MP3.");
            Add("MP3 → MP4 görseli seç", "Pick MP3 → MP4 cover");
            Add("Albüm kapağı; yoksa uygulama logosu kullanılır.", "Album art; falls back to app logo if missing.");
            Add("Logo dosyası", "Logo file");
            Add("Logo seç", "Pick logo");
            Add("Logo genişliği (px)", "Logo width (px)");
            Add("Logo yüksekliği (px)", "Logo height (px)");
            Add("0 = oranı otomatik koru", "0 = keep aspect ratio");
            Add("Konum", "Position");
            Add("Serbest X / Y (px)", "Free X / Y (px)");
            Add("(sağ panelde sürükle)", "(drag on preview)");
            Add("Kenar boşluğu (px)", "Edge margin (px)");
            Add("Görünürlük (%)", "Opacity (%)");
            Add("Sol üst", "Top left");
            Add("Üst orta", "Top center");
            Add("Sağ üst", "Top right");
            Add("Sol orta", "Middle left");
            Add("Tam orta", "Center");
            Add("Sağ orta", "Middle right");
            Add("Sol alt", "Bottom left");
            Add("Alt orta", "Bottom center");
            Add("Sağ alt", "Bottom right");
            Add("Yapay zekâ", "AI Provider");
            Add("Ne yapılsın? (kendi cümlenizle)", "What to do? (in your own words)");
            Add("1) Komutu kopyala, siteyi aç", "1) Copy prompt & open site");
            Add("2) Kopyaladığım yanıtı uygula", "2) Apply copied response");
            Add("API anahtarı", "API key");
            Add("Model", "Model");
            Add("Otomatik sor", "Ask automatically");
            Add("Instagram kare (1080x1080)", "Instagram Square (1080x1080)");
            Add("Instagram dikey (1080x1350)", "Instagram Portrait (1080x1350)");
            Add("Hikaye / Reels (1080x1920)", "Story / Reels (1080x1920)");
            Add("YouTube kapak (1280x720)", "YouTube Thumbnail (1280x720)");
            Add("Full HD (1920x1080)", "Full HD (1920x1080)");
            Add("Profil fotoğrafı (400x400)", "Profile Photo (400x400)");
            Add("Vesikalık 50x60 mm (591x709)", "Passport 50x60 mm (591x709)");
            Add("A4 300 dpi (2480x3508)", "A4 300 dpi (2480x3508)");

            // ---- Birlestir (MergeForm) ----
            Add("Çevirgeç — PDF, Word, PPTX ve PNG Birleştir (Özel Sıra & Ön İzleme)", "Cevirgec — Merge PDF, Word, PPTX & PNG (Custom Order & Preview)");
            Add("PDF + Word + PPTX + PNG → PDF", "PDF + Word + PPTX + PNG → PDF");
            Add("PPTX + PNG Birleştir", "Merge PPTX + PNG");
            Add("Word + PNG Birleştir", "Merge Word + PNG");
            Add("PDF + Word + PPTX + PNG Ekle", "Add PDF / Word / PPTX / PNG");
            Add("PPTX + PNG Ekle", "Add PPTX / PNG");
            Add("Word + PNG Ekle", "Add Word / PNG");
            Add("Yukarı", "Up");
            Add("Aşağı", "Down");
            Add("Çıkar", "Remove");
            Add("Özel Sıra…", "Custom Order…");
            Add("Birleştir ve Kaydet…", "Merge & Save…");
            Add("Çıktıyı Aç", "Open Output");
            Add("Slaytları Önizle", "Preview Slides");
            Add("Her belge/görsel arasına sayfa sonu ekle", "Insert page break between items");
            Add("Çıktı biçimi:", "Output format:");

            // ---- Bildirim / Diyalog Baslik ve Mesajlari ----
            Add("AI Resim Doğrulama", "AI Image Verification");
            Add("Çıktı Adı Belirle", "Set Output Name");
            Add("Toplu Dönüştürme Adı", "Batch Output Name");
            Add("PDF Dosya Adı", "PDF File Name");
            Add("PowerPoint Sunum Adı", "PowerPoint Presentation Name");
            Add("Sunum Adı", "Presentation Name");
            Add("Word → PPTX Çıktı Adı", "Word → PPTX Output Name");
            Add("PDF → PPTX Çıktı Adı", "PDF → PPTX Output Name");
            Add("Ayrı PPTX Çıktı Adları", "Separate PPTX Output Names");
            Add("Toplu Stüdyo Çıktı Adı", "Batch Studio Output Name");
            Add("Birleşik Video Adı", "Merged Video Name");
            Add("Videolar tek MP4 dosyasında birleştirilecek. Dosya adını yazın:", "Videos will be merged into one MP4 file. Enter the file name:");
            Add("Önce dosya ekleyin.", "Please add files first.");
            Add("Önce dosya seçin.", "Please select files first.");
            Add("Kayıt klasörü bulunamadı.", "Output folder not found.");
            Add("Listeye resim ekleyin.", "Please add images to the list.");
            Add("PPTX için listeye resim veya PDF ekleyin.", "Please add images or PDF files for PPTX.");
            Add("PDF hazır:", "PDF ready:");
            Add("Sunum oluşturuldu:", "Presentation created:");
            Add("PDF oluşturulamadı.", "Could not create PDF.");
            Add("Sunum oluşturulamadı:", "Could not create presentation:");
            Add("Geçersiz Bağlantı", "Invalid Link");
            Add("FFmpeg Eksik", "FFmpeg Missing");
            Add("YouTube İndirici", "YouTube Downloader");
            Add("Çark Video Logosu", "Wheel Video Logo");
            Add("Bazı dosyalar işlenemedi", "Some files could not be processed");
            Add("Şimdi PowerPoint'te / klasörde açmak ister misiniz?", "Would you like to open it in PowerPoint / folder now?");
            Add("Word belgesi kaymasız olarak 1920×1080 PPTX'e aktarıldı:", "Word document exported losslessly to 1920×1080 PPTX:");
            Add("PDF sayfaları PPTX'e aktarıldı:", "PDF pages exported to PPTX:");

            // ---- Sayfa Kirpma & Duzenleme (CropForm) ----
            Add("Sayfa Kırp", "Crop Pages");
            Add("Sayfa kırp", "Crop pages");
            Add("Sayfa kırp (Düzenle)", "Crop pages (Edit)");
            Add("Sayfa Kırp / Düzenle…", "Crop / Edit Pages…");
            Add("PDF / PowerPoint / Word Sayfa Kırp…", "Crop PDF / PowerPoint / Word Pages…");
            Add("Çevirgeç — Sayfa Kırpma & Düzenleme (PDF / PowerPoint / Word)", "Cevirgec — Page Cropping & Extraction (PDF / PowerPoint / Word)");
            Add("Sayfa Kırpma & Düzenleme", "Page Cropping & Extraction");
            Add("PDF, PowerPoint ve Word dosyalarından istediğiniz sayfaları ön izleyip seçerek aynı formatta, PDF, PPTX, DOCX veya görsel olarak topluca çıkarın.", "Preview and select pages from PDF, PowerPoint and Word files, and batch export in the same format, PDF, PPTX, DOCX or images.");
            Add("PDF, PowerPoint ve Word dosyalarından çıkarmak istediğiniz sayfaları yazın veya işaretleyin (örn: 1-6 silinir, 7, 8… kalır).", "Enter or check the pages to remove from PDF, PowerPoint, and Word files (e.g. 1-6 removed, 7, 8… kept).");
            Add("2) Çıkarılacak (silinecek) sayfalar (örn: 1-6):", "2) Pages to remove (e.g. 1-6):");
            Add("Seçilenleri çıkar (kalanları kaydet)", "Remove selected (keep remaining)");
            Add("Belge Ekle", "Add Docs");
            Add("Belgeler (Toplu İşlem)", "Documents (Batch)");
            Add("Sayfa / Slayt Seçimi", "Page / Slide Selection");
            Add("Canlı Sayfa Ön İzleme", "Live Page Preview");
            Add("Sayfa aralığı:", "Page range:");
            Add("Tümü", "All");
            Add("Hiçbiri", "None");
            Add("Tek", "Odd");
            Add("Çift", "Even");
            Add("Tersini Seç", "Invert");
            Add("Sırayı Ters", "Reverse");
            Add("Bu aralığı tüm belgelere uygula (Toplu)", "Apply this range to all documents (Batch)");
            Add("Aynı format (orijinal biçimi koru)", "Same format (keep original)");
            Add("PDF (.pdf)", "PDF (.pdf)");
            Add("PowerPoint (.pptx)", "PowerPoint (.pptx)");
            Add("Word (.docx)", "Word (.docx)");
            Add("Görseller — PNG (.png)", "Images — PNG (.png)");
            Add("Görseller — JPG (.jpg)", "Images — JPG (.jpg)");
            Add("Görseller — WEBP (.webp)", "Images — WEBP (.webp)");
            Add("Her dosya ayrı çıktı (Toplu)", "Separate output per file (Batch)");
            Add("Tüm seçilenleri tek dosyada birleştir", "Combine all selected into one file");
            Add("Toplu mod:", "Batch mode:");
            Add("Klasörde göster", "Show in folder");
            Add("Kırp ve Dışa Aktar", "Crop & Export");
            Add("◀ Önceki", "◀ Prev");
            Add("Sonraki ▶", "Next ▶");
            Add("Seçimi Değiştir", "Toggle Selection");
            Add("Büyüt", "Zoom");

            // ---- Gruplandirilmis Ayarlar (SettingsForm) ----
            Add("Ayarlar — Tema, Çark & Özellikler", "Settings — Theme, Wheel & Features");
            Add("Tema Ayarları", "Theme Settings");
            Add("Çark & Balon", "Wheel & Balloon");
            Add("Çark Özellikleri", "Wheel Features");
            Add("Genel & Sistem", "General & System");
            Add("Kategoriler", "Categories");
            Add("Önizleme dosya türü:", "Preview file type:");
            Add("Görsel (.png / .jpg)", "Image (.png / .jpg)");
            Add("Belge (.pdf)", "Document (.pdf)");
            Add("PowerPoint (.pptx)", "PowerPoint (.pptx)");
            Add("Video / Ses (.mp4)", "Video / Audio (.mp4)");
            Add("Tümünü Seç", "Select All");
            Add("Sadece Temel", "Basic Only");
            Add("Balonu Ekrana Ortala", "Center Wheel on Screen");
            Add("Görsel Dosyaları Çarkı", "Image Files Wheel");
            Add("Belge Dosyaları Çarkı (PDF / Office)", "Document Files Wheel (PDF / Office)");
            Add("Video & Ses Dosyaları Çarkı", "Video & Audio Files Wheel");
            Add("ZIP & Klasör Çarkı", "ZIP & Folder Wheel");
            Add("Çarkta Gösterilecek Özellikleri Seçin", "Choose Features Shown on the Wheel");
            Add("Varsayılana Dön", "Reset to Defaults");
            Add("Tüm Ayarları Varsayılana Dön", "Reset All to Defaults");
            Add("Temayla değiş", "Follow app theme");
            Add("Ayrı / Özel renk", "Separate / Custom");
            Add("Logo resminden", "From logo image");
            Add("Balon & Çark Tema Uyumu", "Balloon & Wheel Theme Sync");
            Add("Çark & Balon Renklerini Ayarla →", "Customize Balloon & Wheel Colors →");
            Add("Balon boyutu", "Balloon size");
            Add("Balon boyutu:", "Balloon size:");
            Add("Çark logo boyutu", "Wheel center logo size");
            Add("Çark iç logosu:", "Wheel logo size:");
            Add("Balonla aynı (Varsayılan)", "Same as balloon (Default)");
            Add("Balonla eşit", "Match balloon");
            Add("Programı Bilgisayardan Kaldır", "Uninstall Application");
            Add("Çevirgeç'i Bilgisayardan Tamamen Kaldır", "Completely Uninstall Cevirgec");
            Add("Programı, yardımcı araçlarını, kısayollarını ve ayarlarını tamamen siler. Dönüştürdüğünüz dosyalara dokunulmaz.", "Removes the app, bundled tools, shortcuts, and settings completely. Your converted files are untouched.");
            Add("PPTX → görselde sadece içindeki fotoğrafları çıkar", "PPTX → images: extract embedded photos only");
            Add("Kapalı (varsayılan): arka plan temasıyla tam slayt. Açık: yalnızca slayt içindeki görseller.", "Off (default): full slide with background theme. On: embedded slide photos only.");
            Add("Sunum → Görsel: Arka planla al", "PPTX → Images: With background");
            Add("Sunum → Görsel: Arka planla al (Açık)", "PPTX → Images: With background (On)");
            Add("Sunum → Görsel: Arka planla al (Sadece görseller)", "PPTX → Images: With background (Images only)");
            Add("Açılışta yeni güncellemeleri otomatik kontrol et", "Automatically check for updates on startup");
            Add("Güncelleme, Bakım & Sıfırlama", "Updates, Maintenance & Reset");
            Add("Güncelleme, Rehber & Bakım", "Updates, Guide & Maintenance");
            Add("Güncellemeleri Denetle", "Check for Updates");
            Add("Güncellemeleri denetle…", "Check for updates…");
            Add("Güncelleme Notları", "Release Notes");
            Add("Güncelleme notları…", "Release notes…");
            Add("Güncelleme Kontrolü", "Update Check");
            Add("Düzenlenebilir PDF", "Editable PDF");
            Add("Word (DOCX)", "Word (DOCX)");
            Add("PDF küçült", "Compress PDF");
            Add("PDF şifrele", "Encrypt PDF");
            Add("Metni kopyala", "Copy text");
            Add("Açılışta yardımcı rehberi göster", "Show welcome guide on startup");
            Add("Yardımcı Rehberi Aç", "Open Welcome Guide");
            Add("Yardımcı Rehber…", "Welcome Guide…");
            Add("? Rehber", "? Guide");
        }
    }
}
