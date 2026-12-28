using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Cevirgec
{
    internal sealed class AiEvidenceItem
    {
        public string Tag;       // "AI", "GERÇEK", "BİLGİ", "DİKKAT"
        public string Title;
        public string Detail;
        public int Weight;       // +AI yönünde, -Gerçek yönünde, 0 bilgi
    }

    internal sealed class AiCheckResult
    {
        public string FilePath;
        public int Width;
        public int Height;
        public long FileSize;
        public string FormatName;
        public int AiScore; // 0..100
        public string Verdict;
        public string Summary;
        public Color VerdictColor;
        public List<AiEvidenceItem> Evidence = new List<AiEvidenceItem>();
    }

    /// <summary>
    /// Yerel (çevrimdışı) AI görsel doğrulama motoru.
    /// C2PA / JUMBF / XMP / PNG chunk / EXIF kamera verisi, model boyutları,
    /// gürültü ve JPEG ELA (Error Level Analysis) sinyallerini birlikte değerlendirir.
    /// </summary>
    internal static class AiImageAnalyzer
    {
        private static readonly string[] StrongAiSignatures = new string[] {
            "trainedalgorithmicmedia",
            "compositewithtrainedalgorithmicmedia",
            "algorithmicmedia",
            "stable diffusion",
            "stablediffusion",
            "comfyui",
            "automatic1111",
            "midjourney",
            "dall-e",
            "dall·e",
            "dalle",
            "gpt-image",
            "openai",
            "adobe firefly",
            "firefly",
            "imagen",
            "synthid",
            "google generative",
            "invokeai",
            "novelai",
            "ideogram",
            "leonardo.ai",
            "leonardo ai",
            "dreamstudio",
            "recraft",
            "bing image creator",
            "image creator from designer",
            "civitai",
            "flux.1",
            "krea.ai",
            "runwayml",
            "black forest labs",
            "xai aurora",
            "made with google ai",
            "imagined with ai",
            "ai generated"
        };

        private static readonly string[] KnownEditors = new string[] {
            "adobe photoshop",
            "adobe lightroom",
            "gimp",
            "snapseed",
            "canva",
            "pixlr",
            "affinity photo",
            "capture one",
            "darktable",
            "photopea"
        };

        private static readonly string[] AiSizes = new string[] {
            "512x512", "768x768", "1024x1024", "2048x2048",
            "1024x1792", "1792x1024", "1024x1536", "1536x1024",
            "896x1152", "1152x896", "832x1216", "1216x832",
            "768x1344", "1344x768", "640x1536", "1536x640",
            "1024x1280", "1280x1024", "1280x768", "768x1280",
            "1360x768", "768x1360", "1408x768", "768x1408",
            "1024x768", "768x1024", "1216x896", "896x1216"
        };

        public static AiCheckResult Analyze(string filePath)
        {
            Bitmap unused = null;
            try
            {
                return Analyze(filePath, out unused, false);
            }
            finally
            {
                if (unused != null) unused.Dispose();
            }
        }

        public static AiCheckResult Analyze(string filePath, out Bitmap previewBitmap)
        {
            return Analyze(filePath, out previewBitmap, true);
        }

        private static AiCheckResult Analyze(string filePath, out Bitmap previewBitmap, bool keepPreview)
        {
            previewBitmap = null;
            AiCheckResult res = new AiCheckResult { FilePath = filePath };
            FileInfo fi = new FileInfo(filePath);
            res.FileSize = fi.Length;
            res.FormatName = (Path.GetExtension(filePath) ?? "").TrimStart('.').ToUpperInvariant();

            int score = 50; // Nötr başlangıç
            bool explicitAiHit = false;
            bool strongCameraHit = false;

            // 1) Görüntüyü yükle (GDI+ + WebP/HEIC/AVIF/CMYK/hatalı uzantı için ImageMagick geri dönüşü)
            Bitmap bmp = null;
            bool usedFallback = false;
            try
            {
                bmp = AppTools.LoadBitmapNoLock(filePath, out usedFallback);
                res.Width = bmp.Width;
                res.Height = bmp.Height;

                // 2) EXIF / Kamera metaverisi kontrolü (CloneToArgb32 EXIF sildiği için doğrudan dosyadan oku!)
                int propDelta = InspectExifFromFile(filePath, usedFallback, res.Evidence, ref strongCameraHit, ref explicitAiHit);
                score += propDelta;

                // 3) Ham dosya baytlarında C2PA / XMP / JUMBF / PNG chunk taraması (baş + son blok)
                byte[] raw = ReadHeaderAndTailBytes(filePath, 2 * 1024 * 1024, 512 * 1024);
                int metaDelta = InspectRawSignatures(filePath, raw, res.Evidence, ref explicitAiHit);
                score += metaDelta;

                // 4) Çözünürlük ve en/boy oranı analizi
                score += InspectDimensions(bmp.Width, bmp.Height, res.Evidence);

                // 5) Piksel gürültüsü, pürüzsüzlük ve renk dağılımı analizi
                score += InspectPixelSignals(bmp, res.Evidence);

                // 6) JPEG ELA (Error Level Analysis) analizi
                if (res.FormatName == "JPG" || res.FormatName == "JPEG" || res.FormatName == "JFIF")
                    score += InspectJpegEla(bmp, filePath, res.Evidence);

                if (keepPreview)
                    previewBitmap = CreatePreviewThumbnail(bmp, 512);
            }
            finally
            {
                if (bmp != null) bmp.Dispose();
            }

            if (explicitAiHit)
                score = Math.Max(score, 88);
            if (strongCameraHit && !explicitAiHit)
                score = Math.Min(score, 32);

            score = Math.Max(2, Math.Min(98, score));
            res.AiScore = score;

            if (explicitAiHit || score >= 78)
            {
                res.Verdict = explicitAiHit ? "Güçlü Yapay Zeka İzi" : "Yüksek AI Olasılığı";
                res.Summary = explicitAiHit
                    ? "Dosya üst verilerinde doğrudan yapay zeka üretim imzası veya C2PA/prompt bilgisi bulundu."
                    : "Görsel boyut, doku/gürültü ve üst veri sinyalleri yapay zeka üretimiyle güçlü uyum gösteriyor.";
                res.VerdictColor = Color.FromArgb(248, 113, 113);
            }
            else if (score >= 60)
            {
                res.Verdict = "Şüpheli / AI Olabilir";
                res.Summary = "Bazı sinyaller yapay zeka veya yoğun dijital işlem izi taşıyor; kesin karar için ek doğrulama önerilir.";
                res.VerdictColor = Color.FromArgb(251, 191, 36);
            }
            else if (score >= 40)
            {
                res.Verdict = "Belirsiz / Yetersiz Kanıt";
                res.Summary = "Üst veriler silinmiş (ör. WhatsApp / sosyal medya) veya sinyaller dengeli; net ayrım yapılamadı.";
                res.VerdictColor = Color.FromArgb(148, 163, 184);
            }
            else if (score >= 25)
            {
                res.Verdict = "Büyük İhtimalle Gerçek";
                res.Summary = "Doğal fotoğraf sinyalleri ağır basıyor; belirgin bir yapay zeka imzasına rastlanmadı.";
                res.VerdictColor = Color.FromArgb(74, 222, 128);
            }
            else
            {
                res.Verdict = "Gerçek Fotoğraf İzi Güçlü";
                res.Summary = "Kamera EXIF verileri ve doğal sensör/doku özellikleri gerçek çekimle uyumlu görünüyor.";
                res.VerdictColor = Color.FromArgb(45, 212, 191);
            }

            // Önem sırasına göre sırala
            res.Evidence.Sort(delegate(AiEvidenceItem a, AiEvidenceItem b)
            {
                return Math.Abs(b.Weight).CompareTo(Math.Abs(a.Weight));
            });

            return res;
        }

        private static Bitmap CreatePreviewThumbnail(Bitmap src, int maxSide)
        {
            if (src == null || src.Width <= 0 || src.Height <= 0) return null;
            double scale = Math.Min(1.0, Math.Min((double)maxSide / src.Width, (double)maxSide / src.Height));
            int tw = Math.Max(1, (int)Math.Round(src.Width * scale));
            int th = Math.Max(1, (int)Math.Round(src.Height * scale));
            Bitmap thumb = new Bitmap(tw, th, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(thumb))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, 0, 0, tw, th);
            }
            return thumb;
        }

        private static byte[] ReadHeaderAndTailBytes(string path, int headMax, int tailMax)
        {
            using (FileStream fs = File.OpenRead(path))
            {
                long total = fs.Length;
                if (total <= headMax + tailMax)
                {
                    byte[] all = new byte[(int)total];
                    int read = 0;
                    while (read < all.Length)
                    {
                        int r = fs.Read(all, read, all.Length - read);
                        if (r <= 0) break;
                        read += r;
                    }
                    if (read < all.Length) Array.Resize(ref all, read);
                    return all;
                }

                byte[] buf = new byte[headMax + 1 + tailMax];
                int readHead = 0;
                while (readHead < headMax)
                {
                    int r = fs.Read(buf, readHead, headMax - readHead);
                    if (r <= 0) break;
                    readHead += r;
                }
                buf[readHead] = (byte)'\n';
                fs.Seek(total - tailMax, SeekOrigin.Begin);
                int readTail = 0;
                while (readTail < tailMax)
                {
                    int r = fs.Read(buf, readHead + 1 + readTail, tailMax - readTail);
                    if (r <= 0) break;
                    readTail += r;
                }
                int used = readHead + 1 + readTail;
                if (used < buf.Length) Array.Resize(ref buf, used);
                return buf;
            }
        }

        private static string GetAsciiProp(Image img, int[] propIds, int id)
        {
            try
            {
                if (propIds == null || Array.IndexOf(propIds, id) < 0) return "";
                PropertyItem pi = img.GetPropertyItem(id);
                if (pi == null || pi.Value == null) return "";
                return Encoding.UTF8.GetString(pi.Value).Trim('\0', ' ', '\r', '\n');
            }
            catch { return ""; }
        }

        private static bool HasProp(Image img, int[] propIds, int id)
        {
            try
            {
                if (propIds == null || Array.IndexOf(propIds, id) < 0) return false;
                PropertyItem pi = img.GetPropertyItem(id);
                return pi != null && pi.Value != null && pi.Value.Length > 0;
            }
            catch { return false; }
        }

        private static bool ReadExifViaMagick(string filePath,
            ref string make, ref string model, ref string software, ref string dtOrig, ref string lens,
            ref bool hasExposure, ref bool hasFNumber, ref bool hasIso, ref bool hasFocal, ref bool hasGps)
        {
            if (string.IsNullOrEmpty(AppTools.Magick) || !File.Exists(AppTools.Magick)) return false;
            try
            {
                string fmt = "%[exif:Make]\n%[exif:Model]\n%[exif:Software]\n%[exif:DateTimeOriginal]\n%[exif:LensModel]\n%[exif:ExposureTime]\n%[exif:FNumber]\n%[exif:ISOSpeedRatings]\n%[exif:FocalLength]\n%[exif:GPSLatitude]";
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = AppTools.Magick,
                    Arguments = string.Format("identify -quiet -format {0} {1}", AppTools.QuoteArg(fmt), AppTools.QuoteArg(filePath + "[0]")),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8
                };
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
                {
                    System.Threading.Tasks.Task<string> outT = p.StandardOutput.ReadToEndAsync();
                    System.Threading.Tasks.Task<string> errT = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(10000)) { try { p.Kill(); } catch { } return false; }
                    try { outT.Wait(1000); } catch { }
                    try { errT.Wait(500); } catch { }
                    if (p.ExitCode != 0 || !outT.IsCompleted) return false;
                    string[] lines = (outT.Result ?? "").Replace("\r", "").Split('\n');
                    if (lines.Length >= 10)
                    {
                        if (string.IsNullOrEmpty(make)) make = lines[0].Trim();
                        if (string.IsNullOrEmpty(model)) model = lines[1].Trim();
                        if (string.IsNullOrEmpty(software)) software = lines[2].Trim();
                        if (string.IsNullOrEmpty(dtOrig)) dtOrig = lines[3].Trim();
                        if (string.IsNullOrEmpty(lens)) lens = lines[4].Trim();
                        if (!hasExposure) hasExposure = !string.IsNullOrEmpty(lines[5].Trim());
                        if (!hasFNumber) hasFNumber = !string.IsNullOrEmpty(lines[6].Trim());
                        if (!hasIso) hasIso = !string.IsNullOrEmpty(lines[7].Trim());
                        if (!hasFocal) hasFocal = !string.IsNullOrEmpty(lines[8].Trim());
                        if (!hasGps) hasGps = !string.IsNullOrEmpty(lines[9].Trim());
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static int InspectExifFromFile(string filePath, bool usedMagickFallback, List<AiEvidenceItem> list, ref bool strongCameraHit, ref bool explicitAiHit)
        {
            string make = "", model = "", software = "", dtOrig = "", lens = "";
            bool hasExposure = false, hasFNumber = false, hasIso = false, hasFocal = false, hasGps = false;

            if (!usedMagickFallback)
            {
                try
                {
                    using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (Image img = Image.FromStream(fs, false, false))
                    {
                        int[] ids = img.PropertyIdList;
                        make = GetAsciiProp(img, ids, 0x010F);
                        model = GetAsciiProp(img, ids, 0x0110);
                        software = GetAsciiProp(img, ids, 0x0131);
                        dtOrig = GetAsciiProp(img, ids, 0x9003);
                        lens = GetAsciiProp(img, ids, 0xA434);
                        hasExposure = HasProp(img, ids, 0x829A);
                        hasFNumber = HasProp(img, ids, 0x829D);
                        hasIso = HasProp(img, ids, 0x8827);
                        hasFocal = HasProp(img, ids, 0x920A);
                        hasGps = HasProp(img, ids, 0x0002) || HasProp(img, ids, 0x0004);
                    }
                }
                catch { usedMagickFallback = true; }
            }

            if (usedMagickFallback || (string.IsNullOrEmpty(make) && string.IsNullOrEmpty(model) && string.IsNullOrEmpty(software)))
            {
                ReadExifViaMagick(filePath, ref make, ref model, ref software, ref dtOrig, ref lens,
                    ref hasExposure, ref hasFNumber, ref hasIso, ref hasFocal, ref hasGps);
            }

            int delta = 0;

            if (!string.IsNullOrEmpty(make) || !string.IsNullOrEmpty(model))
            {
                int optCount = (hasExposure ? 1 : 0) + (hasFNumber ? 1 : 0) + (hasIso ? 1 : 0) + (hasFocal ? 1 : 0);
                string cam = (make + " " + model).Trim();
                if (optCount >= 2)
                {
                    strongCameraHit = true;
                    delta -= 32;
                    list.Add(new AiEvidenceItem
                    {
                        Tag = "GERÇEK",
                        Title = "Kamera ve lens EXIF verisi mevcut",
                        Detail = string.Format("Cihaz: {0}{1} ({2}/4 optik parametre kayıtlı).", cam, string.IsNullOrEmpty(lens) ? "" : (" · " + lens), optCount),
                        Weight = -32
                    });
                }
                else
                {
                    delta -= 14;
                    list.Add(new AiEvidenceItem
                    {
                        Tag = "GERÇEK",
                        Title = "Cihaz bilgisi mevcut",
                        Detail = "EXIF cihaz kaydı: " + cam,
                        Weight = -14
                    });
                }
            }
            else
            {
                delta += 6;
                list.Add(new AiEvidenceItem
                {
                    Tag = "DİKKAT",
                    Title = "Kamera EXIF verisi yok",
                    Detail = "Üst veriler silinmiş olabilir (sosyal medya/ekran görüntüsü) veya görsel kamera dışı üretilmiş olabilir.",
                    Weight = 6
                });
            }

            if (!string.IsNullOrEmpty(dtOrig))
            {
                delta -= 5;
                list.Add(new AiEvidenceItem
                {
                    Tag = "GERÇEK",
                    Title = "Orijinal çekim zamanı kayıtlı",
                    Detail = "DateTimeOriginal: " + dtOrig,
                    Weight = -5
                });
            }

            if (hasGps)
            {
                delta -= 6;
                list.Add(new AiEvidenceItem
                {
                    Tag = "GERÇEK",
                    Title = "GPS konum etiketi mevcut",
                    Detail = "Gerçek mobil/kamera çekimlerinde sık görülür.",
                    Weight = -6
                });
            }

            if (!string.IsNullOrEmpty(software))
            {
                string low = software.ToLowerInvariant();
                bool aiSoft = false;
                foreach (string sig in StrongAiSignatures)
                {
                    if (low.Contains(sig)) { aiSoft = true; break; }
                }
                if (aiSoft)
                {
                    explicitAiHit = true;
                    delta += 45;
                    list.Add(new AiEvidenceItem
                    {
                        Tag = "AI",
                        Title = "Yazılım alanında AI imzası",
                        Detail = "EXIF Software: " + software,
                        Weight = 45
                    });
                }
                else
                {
                    bool isEditor = KnownEditors.Any(e => low.Contains(e));
                    list.Add(new AiEvidenceItem
                    {
                        Tag = "BİLGİ",
                        Title = isEditor ? "Düzenleme yazılımı tespit edildi" : "Yazılım etiketi",
                        Detail = "Software: " + software,
                        Weight = 0
                    });
                }
            }

            return delta;
        }

        private static int InspectRawSignatures(string path, byte[] raw, List<AiEvidenceItem> list, ref bool explicitAiHit)
        {
            int delta = 0;
            string ascii = Encoding.GetEncoding("ISO-8859-1").GetString(raw).ToLowerInvariant();

            // PNG özel chunk okuma (tEXt / iTXt)
            if (raw.Length > 8 && raw[0] == 137 && raw[1] == 80 && raw[2] == 78 && raw[3] == 71)
            {
                string pngMeta = ExtractPngTextChunks(path);
                if (!string.IsNullOrEmpty(pngMeta))
                {
                    string lowPng = pngMeta.ToLowerInvariant();
                    if (lowPng.Contains("steps:") && (lowPng.Contains("sampler:") || lowPng.Contains("cfg scale:") || lowPng.Contains("seed:")))
                    {
                        explicitAiHit = true;
                        delta += 50;
                        list.Add(new AiEvidenceItem
                        {
                            Tag = "AI",
                            Title = "Stable Diffusion / A1111 üretim parametreleri",
                            Detail = "PNG metin bloğunda Steps / Sampler / CFG / Seed verileri bulundu.",
                            Weight = 50
                        });
                    }
                    else if (lowPng.Contains("\"class_type\"") && lowPng.Contains("\"inputs\""))
                    {
                        explicitAiHit = true;
                        delta += 50;
                        list.Add(new AiEvidenceItem
                        {
                            Tag = "AI",
                            Title = "ComfyUI iş akışı (workflow) verisi",
                            Detail = "PNG içine gömülü ComfyUI düğüm grafiği tespit edildi.",
                            Weight = 50
                        });
                    }
                    ascii += "\n" + lowPng;
                }
            }

            // C2PA / Content Credentials / JUMBF kontrolü
            bool hasC2pa = ascii.Contains("c2pa") || ascii.Contains("jumbf") || ascii.Contains("contentcredentials");
            bool hasTrained = ascii.Contains("trainedalgorithmicmedia") || ascii.Contains("compositewithtrainedalgorithmicmedia");
            if (hasTrained)
            {
                explicitAiHit = true;
                delta += 52;
                list.Add(new AiEvidenceItem
                {
                    Tag = "AI",
                    Title = "IPTC / C2PA Yapay Zeka etiketi",
                    Detail = "DigitalSourceType = trainedAlgorithmicMedia (doğrudan üretken AI bildirimi).",
                    Weight = 52
                });
            }
            else if (hasC2pa)
            {
                list.Add(new AiEvidenceItem
                {
                    Tag = "BİLGİ",
                    Title = "C2PA içerik kimliği bloğu bulundu",
                    Detail = "Dosyada Content Credentials / JUMBF imzası mevcut (düzenleme veya üretim kaydı içerebilir).",
                    Weight = 4
                });
                delta += 4;
            }

            // Bilinen üretici araç imzaları
            HashSet<string> matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string sig in StrongAiSignatures)
            {
                if (sig == "trainedalgorithmicmedia" || sig == "compositewithtrainedalgorithmicmedia" || sig == "algorithmicmedia")
                    continue;
                if (ascii.Contains(sig))
                    matched.Add(sig);
            }
            if (matched.Count > 0)
            {
                explicitAiHit = true;
                delta += 48;
                string foundTxt = string.Join(", ", matched.Take(4).ToArray());
                list.Add(new AiEvidenceItem
                {
                    Tag = "AI",
                    Title = "Yapay zeka aracı imzası tespit edildi",
                    Detail = "Dosya üst verisinde bulunan eşleşme(ler): " + foundTxt,
                    Weight = 48
                });
            }

            return delta;
        }

        private static string ExtractPngTextChunks(string path)
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                using (FileStream fs = File.OpenRead(path))
                {
                    byte[] sig = new byte[8];
                    if (fs.Read(sig, 0, 8) != 8) return "";
                    byte[] hdr = new byte[8];
                    int safety = 0;
                    while (fs.Position + 8 <= fs.Length && safety++ < 256)
                    {
                        if (fs.Read(hdr, 0, 8) != 8) break;
                        int len = (hdr[0] << 24) | (hdr[1] << 16) | (hdr[2] << 8) | hdr[3];
                        if (len < 0 || len > 8 * 1024 * 1024) break;
                        string type = Encoding.ASCII.GetString(hdr, 4, 4);
                        if (type == "tEXt" || type == "iTXt")
                        {
                            byte[] data = new byte[len];
                            if (fs.Read(data, 0, len) != len) break;
                            sb.Append(Encoding.UTF8.GetString(data).Replace('\0', ' ')).Append('\n');
                            fs.Seek(4, SeekOrigin.Current); // CRC
                        }
                        else if (type == "IEND")
                        {
                            break;
                        }
                        else
                        {
                            fs.Seek(len + 4, SeekOrigin.Current);
                        }
                    }
                }
            }
            catch { }
            return sb.ToString();
        }

        private static int InspectDimensions(int w, int h, List<AiEvidenceItem> list)
        {
            string key = w + "x" + h;
            if (Array.IndexOf(AiSizes, key) >= 0)
            {
                int d = (w == 1024 && h == 1024) || (w == 512 && h == 512) ? 14 : 10;
                list.Add(new AiEvidenceItem
                {
                    Tag = "DİKKAT",
                    Title = "Tipik AI üretim çözünürlüğü",
                    Detail = string.Format("{0}×{1} px, üretken modellerin (Midjourney, DALL·E, SD, Flux vb.) yaygın çıktı boyutlarındandır.", w, h),
                    Weight = d
                });
                return d;
            }
            if (w >= 512 && h >= 512 && (w % 64 == 0) && (h % 64 == 0) && Math.Max(w, h) <= 2048)
            {
                list.Add(new AiEvidenceItem
                {
                    Tag = "DİKKAT",
                    Title = "64 piksel katı latent boyut",
                    Detail = string.Format("{0}×{1} px hem genişlik hem yükseklikte 64'ün katı (difüzyon modellerinde yaygındır).", w, h),
                    Weight = 5
                });
                return 5;
            }
            double ratio = (double)Math.Max(w, h) / Math.Max(1, Math.Min(w, h));
            if ((Math.Abs(ratio - 1.5) < 0.02 || Math.Abs(ratio - 1.333) < 0.02) && Math.Max(w, h) >= 2400)
            {
                list.Add(new AiEvidenceItem
                {
                    Tag = "GERÇEK",
                    Title = "Yüksek çözünürlüklü kamera oranı",
                    Detail = string.Format("{0}×{1} px (yaklaşık {2:0.00}:1), standart kamera sensör oranlarıyla uyumlu.", w, h, ratio),
                    Weight = -6
                });
                return -6;
            }
            return 0;
        }

        private static int InspectPixelSignals(Bitmap orig, List<AiEvidenceItem> list)
        {
            int delta = 0;
            int sw = Math.Min(256, orig.Width);
            int sh = Math.Min(256, orig.Height);
            if (sw < 64 || sh < 64) return 0;

            // Sensör gürültüsünün ölçeklemeyle silinmemesi için merkezden 1:1 doğal kesit al
            int srcX = Math.Max(0, (orig.Width - sw) / 2);
            int srcY = Math.Max(0, (orig.Height - sh) / 2);

            using (Bitmap small = new Bitmap(sw, sh, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(small))
                {
                    g.DrawImage(orig, new Rectangle(0, 0, sw, sh), new Rectangle(srcX, srcY, sw, sh), GraphicsUnit.Pixel);
                }

                BitmapData bd = small.LockBits(new Rectangle(0, 0, sw, sh), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                try
                {
                    int stride = bd.Stride;
                    byte[] px = new byte[stride * sh];
                    Marshal.Copy(bd.Scan0, px, 0, px.Length);

                    double[,] lum = new double[sh, sw];
                    double sumSat = 0;
                    int highSat = 0;
                    int total = sw * sh;
                    for (int y = 0; y < sh; y++)
                    {
                        int row = y * stride;
                        for (int x = 0; x < sw; x++)
                        {
                            int b = px[row + x * 3];
                            int gr = px[row + x * 3 + 1];
                            int r = px[row + x * 3 + 2];
                            lum[y, x] = 0.299 * r + 0.587 * gr + 0.114 * b;
                            int max = Math.Max(r, Math.Max(gr, b));
                            int min = Math.Min(r, Math.Min(gr, b));
                            double s = max == 0 ? 0 : (max - min) / (double)max;
                            sumSat += s;
                            if (s > 0.65) highSat++;
                        }
                    }

                    // Laplacian yüksek frekans sensör gürültüsü tahmini (düz bölgelerde, O(1) bellek)
                    double sumNoise = 0.0;
                    int noiseCount = 0;
                    for (int y = 1; y < sh - 1; y++)
                    {
                        for (int x = 1; x < sw - 1; x++)
                        {
                            double gx = Math.Abs(lum[y, x + 1] - lum[y, x - 1]);
                            double gy = Math.Abs(lum[y + 1, x] - lum[y - 1, x]);
                            if (gx + gy < 10.0)
                            {
                                double lap = Math.Abs(4.0 * lum[y, x] - lum[y - 1, x] - lum[y + 1, x] - lum[y, x - 1] - lum[y, x + 1]);
                                sumNoise += lap;
                                noiseCount++;
                            }
                        }
                    }

                    if (noiseCount > 200)
                    {
                        double avgNoise = sumNoise / noiseCount;
                        if (avgNoise < 1.35)
                        {
                            delta += 9;
                            list.Add(new AiEvidenceItem
                            {
                                Tag = "DİKKAT",
                                Title = "Aşırı pürüzsüz düz bölgeler",
                                Detail = string.Format("Düz alanlarda sensör gürültüsü çok düşük ({0:0.00}); AI üretimi veya yoğun yumuşatma göstergesi olabilir.", avgNoise),
                                Weight = 9
                            });
                        }
                        else if (avgNoise >= 3.2 && avgNoise <= 14.0)
                        {
                            delta -= 6;
                            list.Add(new AiEvidenceItem
                            {
                                Tag = "GERÇEK",
                                Title = "Doğal sensör doku/gürültü seviyesi",
                                Detail = string.Format("Düz bölgelerde ölçülü doğal doku ({0:0.00}) saptandı.", avgNoise),
                                Weight = -6
                            });
                        }
                    }

                    double avgSat = sumSat / total;
                    double highSatRatio = (double)highSat / total;
                    if (avgSat > 0.44 && highSatRatio > 0.24)
                    {
                        delta += 6;
                        list.Add(new AiEvidenceItem
                        {
                            Tag = "DİKKAT",
                            Title = "Yüksek renk doygunluğu",
                            Detail = string.Format("Piksel doygunluğu ortalaması %{0:0} (AI görsellerde sinematik canlı renkler sık görülür).", avgSat * 100.0),
                            Weight = 6
                        });
                    }
                }
                finally
                {
                    small.UnlockBits(bd);
                }
            }
            return delta;
        }

        private static int InspectJpegEla(Bitmap orig, string path, List<AiEvidenceItem> list)
        {
            try
            {
                ImageCodecInfo jpegCodec = ImageCodecInfo.GetImageEncoders().FirstOrDefault(c => c.MimeType == "image/jpeg");
                if (jpegCodec == null) return 0;

                int tw = Math.Min(320, orig.Width);
                int th = Math.Min(320, orig.Height);
                using (Bitmap scaled = new Bitmap(tw, th, PixelFormat.Format24bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(scaled))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.DrawImage(orig, 0, 0, tw, th);
                    }
                    using (MemoryStream ms = new MemoryStream())
                    using (EncoderParameters ep = new EncoderParameters(1))
                    {
                        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
                        scaled.Save(ms, jpegCodec, ep);
                        ms.Position = 0;
                        using (Bitmap resavedRaw = new Bitmap(ms))
                        using (Bitmap resaved = new Bitmap(tw, th, PixelFormat.Format24bppRgb))
                        {
                            using (Graphics rg = Graphics.FromImage(resaved))
                                rg.DrawImage(resavedRaw, 0, 0, tw, th);

                            BitmapData bd1 = scaled.LockBits(new Rectangle(0, 0, tw, th), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                            BitmapData bd2 = resaved.LockBits(new Rectangle(0, 0, tw, th), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                            double sumDiff = 0;
                            double sumSq = 0;
                            int count = 0;
                            try
                            {
                                byte[] p1 = new byte[bd1.Stride * th];
                                byte[] p2 = new byte[bd2.Stride * th];
                                Marshal.Copy(bd1.Scan0, p1, 0, p1.Length);
                                Marshal.Copy(bd2.Scan0, p2, 0, p2.Length);
                                for (int y = 0; y < th; y += 2)
                                {
                                    int r1 = y * bd1.Stride;
                                    int r2 = y * bd2.Stride;
                                    for (int x = 0; x < tw; x += 2)
                                    {
                                        int o1 = r1 + x * 3;
                                        int o2 = r2 + x * 3;
                                        double d = (Math.Abs(p1[o1] - p2[o2]) + Math.Abs(p1[o1 + 1] - p2[o2 + 1]) + Math.Abs(p1[o1 + 2] - p2[o2 + 2])) / 3.0;
                                        sumDiff += d;
                                        sumSq += d * d;
                                        count++;
                                    }
                                }
                            }
                            finally
                            {
                                scaled.UnlockBits(bd1);
                                resaved.UnlockBits(bd2);
                            }
                            if (count == 0) return 0;
                            double mean = sumDiff / count;
                            double std = Math.Sqrt(Math.Max(0.0, sumSq / count - mean * mean));
                            if (std > 6.5)
                            {
                                list.Add(new AiEvidenceItem
                                {
                                    Tag = "DİKKAT",
                                    Title = "Düzensiz sıkıştırma (ELA) farkı",
                                    Detail = string.Format("Bölgesel yeniden sıkıştırma sapması yüksek ({0:0.0}); düzenleme/birleştirme izi olabilir.", std),
                                    Weight = 4
                                });
                                return 4;
                            }
                            list.Add(new AiEvidenceItem
                            {
                                Tag = "BİLGİ",
                                Title = "JPEG ELA sıkıştırma profili tutarlı",
                                Detail = string.Format("Ortalama fark {0:0.00}, sapma {1:0.00}.", mean, std),
                                Weight = 0
                            });
                        }
                    }
                }
            }
            catch { }
            return 0;
        }
    }

    /// <summary>
    /// Aktif uygulama temasına tam uyumlu AI Resim Doğrulama penceresi.
    /// </summary>
    internal sealed class AiCheckDialog : Form
    {
        private PictureBox _pbPreview;
        private Label _lblFile, _lblVerdict, _lblScore, _lblSummary, _lblDisclaimer, _lblDialogTitle, _lblDialogSub, _lblEvTitle;
        private Panel _scoreBar, _headerCard, _previewCard, _evidenceCard;
        private FlowLayoutPanel _evidenceList;
        private Button _btnPick, _btnClose;
        private AiCheckResult _current;
        private bool _analyzing;
        private int _inspectGen;
        private readonly Font _fntTag = new Font("Segoe UI Semibold", 7.6f);
        private readonly Font _fntTitle = new Font("Segoe UI Semibold", 9.0f);
        private readonly Font _fntWeight = new Font("Segoe UI Semibold", 8.2f);
        private readonly Font _fntDetail = new Font("Segoe UI", 8.1f);

        private static void EnableDoubleBuffer(Control c)
        {
            if (c == null) return;
            try
            {
                System.Reflection.PropertyInfo pi = typeof(Control).GetProperty("DoubleBuffered",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (pi != null) pi.SetValue(c, true, null);
            }
            catch { }
        }

        public AiCheckDialog(string initialFile)
        {
            Text = "AI Resim Doğrulama — Çevirgeç";
            ClientSize = new Size(760, 560);
            MinimumSize = new Size(700, 520);
            StartPosition = FormStartPosition.CenterParent;
            AllowDrop = true;
            BackColor = DarkUi.Bg;
            ForeColor = DarkUi.Text;
            Font = new Font("Segoe UI", 9.3f);
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            UpdateStyles();

            Icon ico = AppTools.LoadAppIcon();
            if (ico != null) Icon = ico;

            BuildUi();
            Shown += delegate { NativeMethods.ApplyDarkTitleBar(Handle); L.ApplyToControl(this); };
            Resize += delegate
            {
                if (_current != null && _evidenceList != null && _evidenceList.IsHandleCreated)
                    ResizeEvidenceCards();
            };

            DragEnter += delegate(object s, DragEventArgs e)
            {
                if (!_analyzing && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
            };
            DragDrop += delegate(object s, DragEventArgs e)
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0) InspectFile(files[0]);
            };

            if (!string.IsNullOrEmpty(initialFile) && File.Exists(initialFile))
                InspectFile(initialFile);
        }

        private Panel MakeCard(int x, int y, int w, int h)
        {
            Panel p = new Panel();
            p.SetBounds(x, y, w, h);
            p.BackColor = DarkUi.Surface;
            EnableDoubleBuffer(p);
            p.Paint += delegate(object s, PaintEventArgs e)
            {
                if (p.Width < 2 || p.Height < 2) return;
                using (Pen border = new Pen(DarkUi.Border))
                    e.Graphics.DrawRectangle(border, 0, 0, p.Width - 1, p.Height - 1);
            };
            Controls.Add(p);
            return p;
        }

        private void BuildUi()
        {
            _lblDialogTitle = new Label
            {
                Text = "AI Resim Doğrulama",
                Font = new Font("Segoe UI Semibold", 15f),
                ForeColor = DarkUi.Text,
                Bounds = new Rectangle(18, 12, 340, 28)
            };
            Controls.Add(_lblDialogTitle);

            _lblDialogSub = new Label
            {
                Text = "Görselin yapay zeka ile mi üretildiğini yoksa gerçek çekim mi olduğunu yerel olarak analiz eder.",
                ForeColor = DarkUi.Muted,
                Font = new Font("Segoe UI", 8.8f),
                Bounds = new Rectangle(20, 40, 560, 18)
            };
            Controls.Add(_lblDialogSub);

            _btnPick = new Button
            {
                Text = "Görsel Seç…",
                FlatStyle = FlatStyle.Flat,
                BackColor = DarkUi.Accent,
                ForeColor = DarkUi.Current.AccentText,
                Font = new Font("Segoe UI Semibold", 9.5f),
                Cursor = Cursors.Hand,
                Bounds = new Rectangle(614, 16, 128, 34),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _btnPick.FlatAppearance.BorderSize = 0;
            DarkUi.ApplyRounded(_btnPick, 10);
            _btnPick.Click += delegate
            {
                using (OpenFileDialog d = new OpenFileDialog
                {
                    Title = "Analiz edilecek görseli seçin",
                    Filter = "Tüm Desteklenen Görseller|*.jpg;*.jpeg;*.jfif;*.png;*.webp;*.bmp;*.gif;*.tif;*.tiff;*.ico;*.heic;*.heif;*.avif|PNG / JPG / WEBP|*.png;*.jpg;*.jpeg;*.jfif;*.webp|HEIC / AVIF|*.heic;*.heif;*.avif|Tüm Dosyalar|*.*"
                })
                {
                    if (d.ShowDialog(this) == DialogResult.OK) InspectFile(d.FileName);
                }
            };
            Controls.Add(_btnPick);

            // Sol: Önizleme kartı
            _previewCard = MakeCard(18, 68, 250, 310);
            _previewCard.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Bottom;

            _pbPreview = new PictureBox
            {
                Bounds = new Rectangle(10, 10, 230, 230),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = DarkUi.ListBg,
                AllowDrop = true
            };
            _pbPreview.DragEnter += delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
            };
            _pbPreview.DragDrop += delegate(object s, DragEventArgs e)
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0) InspectFile(files[0]);
            };
            _previewCard.Controls.Add(_pbPreview);

            _lblFile = new Label
            {
                Bounds = new Rectangle(10, 248, 230, 52),
                ForeColor = DarkUi.Muted,
                Font = new Font("Segoe UI", 8.5f),
                Text = "Görseli buraya sürükleyin\r\nveya sağ üstten seçin."
            };
            _previewCard.Controls.Add(_lblFile);

            // Sağ üst: Sonuç & Skor kartı
            _headerCard = MakeCard(280, 68, 462, 136);
            _headerCard.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            _lblVerdict = new Label
            {
                Bounds = new Rectangle(16, 12, 330, 30),
                Font = new Font("Segoe UI Semibold", 14.5f),
                ForeColor = DarkUi.Text,
                Text = "Analiz Bekleniyor"
            };
            _headerCard.Controls.Add(_lblVerdict);

            _lblScore = new Label
            {
                Bounds = new Rectangle(350, 12, 96, 30),
                Font = new Font("Segoe UI Semibold", 15f),
                ForeColor = DarkUi.Accent,
                TextAlign = ContentAlignment.MiddleRight,
                Text = "—",
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _headerCard.Controls.Add(_lblScore);

            _scoreBar = new Panel
            {
                Bounds = new Rectangle(16, 52, 430, 16),
                BackColor = DarkUi.ListBg,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            EnableDoubleBuffer(_scoreBar);
            _scoreBar.Paint += ScoreBar_Paint;
            _headerCard.Controls.Add(_scoreBar);

            Label lblLeft = new Label
            {
                Text = "Gerçek",
                ForeColor = Color.FromArgb(45, 212, 191),
                Font = new Font("Segoe UI", 7.8f),
                Bounds = new Rectangle(16, 70, 80, 14)
            };
            _headerCard.Controls.Add(lblLeft);

            Label lblRight = new Label
            {
                Text = "Yapay Zeka",
                ForeColor = Color.FromArgb(248, 113, 113),
                Font = new Font("Segoe UI", 7.8f),
                TextAlign = ContentAlignment.MiddleRight,
                Bounds = new Rectangle(356, 70, 90, 14),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _headerCard.Controls.Add(lblRight);

            _lblSummary = new Label
            {
                Bounds = new Rectangle(16, 90, 430, 38),
                ForeColor = DarkUi.Muted,
                Font = new Font("Segoe UI", 8.8f),
                Text = "C2PA, PNG parametreleri, kamera EXIF, çözünürlük, sensör gürültüsü ve JPEG ELA analiz edilir.",
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            _headerCard.Controls.Add(_lblSummary);

            // Sağ alt: Bulgular listesi
            _evidenceCard = MakeCard(280, 214, 462, 286);
            _evidenceCard.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

            _lblEvTitle = new Label
            {
                Text = "Tespit Edilen Bulgular",
                Font = new Font("Segoe UI Semibold", 9.6f),
                ForeColor = DarkUi.Text,
                Bounds = new Rectangle(14, 10, 280, 20)
            };
            _evidenceCard.Controls.Add(_lblEvTitle);

            _evidenceList = new FlowLayoutPanel
            {
                Bounds = new Rectangle(10, 34, 442, 242),
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                BackColor = DarkUi.ListBg,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            EnableDoubleBuffer(_evidenceList);
            DarkUi.ApplyDarkScrollbar(_evidenceList);
            _evidenceCard.Controls.Add(_evidenceList);

            // Alt açıklama + kapat
            _lblDisclaimer = new Label
            {
                Text = "Not: Çevirgeç bu analizi tamamen cihazınızda yapar (veri dışarı gönderilmez). Sosyal medyadan indirilmiş görsellerde üst veriler silindiği için sonuç kesin kanıt değil, olasılık değerlendirmesidir.",
                ForeColor = DarkUi.Muted,
                Font = new Font("Segoe UI", 8.1f),
                Bounds = new Rectangle(18, 508, 610, 36),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            Controls.Add(_lblDisclaimer);

            _btnClose = new Button
            {
                Text = "Kapat",
                FlatStyle = FlatStyle.Flat,
                BackColor = DarkUi.Surface,
                ForeColor = DarkUi.Text,
                Cursor = Cursors.Hand,
                Bounds = new Rectangle(642, 510, 100, 32),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right
            };
            _btnClose.FlatAppearance.BorderSize = 0;
            DarkUi.ApplyRounded(_btnClose, 8);
            _btnClose.Click += delegate { Close(); };
            Controls.Add(_btnClose);
        }

        public void ApplyTheme()
        {
            if (IsDisposed) return;
            BackColor = DarkUi.Bg;
            ForeColor = DarkUi.Text;
            if (IsHandleCreated) NativeMethods.ApplyDarkTitleBar(Handle);
            if (_lblDialogTitle != null) _lblDialogTitle.ForeColor = DarkUi.Text;
            if (_lblDialogSub != null) _lblDialogSub.ForeColor = DarkUi.Muted;
            if (_lblEvTitle != null) _lblEvTitle.ForeColor = DarkUi.Text;
            if (_lblFile != null) _lblFile.ForeColor = DarkUi.Muted;
            if (_lblSummary != null) _lblSummary.ForeColor = DarkUi.Muted;
            if (_lblDisclaimer != null) _lblDisclaimer.ForeColor = DarkUi.Muted;
            if (_previewCard != null) { _previewCard.BackColor = DarkUi.Surface; _previewCard.Invalidate(); }
            if (_headerCard != null) { _headerCard.BackColor = DarkUi.Surface; _headerCard.Invalidate(); }
            if (_evidenceCard != null) { _evidenceCard.BackColor = DarkUi.Surface; _evidenceCard.Invalidate(); }
            if (_pbPreview != null) _pbPreview.BackColor = DarkUi.ListBg;
            if (_scoreBar != null) { _scoreBar.BackColor = DarkUi.ListBg; _scoreBar.Invalidate(); }
            if (_evidenceList != null)
            {
                _evidenceList.BackColor = DarkUi.ListBg;
                DarkUi.ApplyDarkScrollbar(_evidenceList);
            }
            if (_btnPick != null) { _btnPick.BackColor = DarkUi.Accent; _btnPick.ForeColor = DarkUi.Current.AccentText; }
            if (_btnClose != null) { _btnClose.BackColor = DarkUi.Surface; _btnClose.ForeColor = DarkUi.Text; }
            if (_current != null) RenderEvidence(_current.Evidence);
            else
            {
                if (_lblVerdict != null) _lblVerdict.ForeColor = DarkUi.Text;
                if (_lblScore != null) _lblScore.ForeColor = DarkUi.Accent;
            }
            Invalidate(true);
        }

        private void ScoreBar_Paint(object sender, PaintEventArgs e)
        {
            int w = _scoreBar.Width;
            int h = _scoreBar.Height;
            if (w < 8 || h < 6) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int barY = 3, barH = Math.Max(4, h - 6);
            int rad = Math.Min(barH, 8);
            using (GraphicsPath pill = new GraphicsPath())
            {
                pill.AddArc(0, barY, rad, rad, 180, 90);
                pill.AddArc(w - rad - 1, barY, rad, rad, 270, 90);
                pill.AddArc(w - rad - 1, barY + barH - rad, rad, rad, 0, 90);
                pill.AddArc(0, barY + barH - rad, rad, rad, 90, 90);
                pill.CloseFigure();

                using (LinearGradientBrush grad = new LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(1, w), Math.Max(1, h)),
                    Color.FromArgb(45, 212, 191),
                    Color.FromArgb(248, 113, 113),
                    0f))
                {
                    ColorBlend cb = new ColorBlend(3);
                    cb.Colors = new Color[] { Color.FromArgb(45, 212, 191), Color.FromArgb(251, 191, 36), Color.FromArgb(248, 113, 113) };
                    cb.Positions = new float[] { 0f, 0.5f, 1f };
                    grad.InterpolationColors = cb;
                    g.FillPath(grad, pill);
                }
            }

            if (_current != null)
            {
                int mx = (int)Math.Round((w - 10) * (_current.AiScore / 100.0)) + 5;
                using (SolidBrush mb = new SolidBrush(DarkUi.IsLight ? Color.FromArgb(20, 26, 38) : Color.White))
                using (Pen mp = new Pen(DarkUi.Bg, 1.8f))
                {
                    g.FillEllipse(mb, mx - 5, 1, 10, h - 2);
                    g.DrawEllipse(mp, mx - 5, 1, 10, h - 2);
                }
            }
        }

        public async void InspectFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            if (!AppTools.ImageExts.Contains(ext))
            {
                DarkUi.ShowMessage("Lütfen desteklenen bir görsel dosyası seçin (JPG, PNG, WEBP, BMP, TIFF…).", "AI Resim Doğrulama");
                return;
            }

            int gen = System.Threading.Interlocked.Increment(ref _inspectGen);
            _analyzing = true;
            _btnPick.Enabled = false;
            Cursor = Cursors.WaitCursor;
            _lblVerdict.Text = L.T("Analiz ediliyor…", "Analyzing…");
            _lblVerdict.ForeColor = DarkUi.Text;
            _lblScore.Text = "…";
            _lblSummary.Text = L.T("Üst veriler, doku ve sıkıştırma sinyalleri inceleniyor…", "Inspecting metadata, noise, and compression signals…");

            Bitmap preview = null;
            try
            {
                AiCheckResult res = null;
                await System.Threading.Tasks.Task.Run(delegate
                {
                    Bitmap bmpOut;
                    res = AiImageAnalyzer.Analyze(path, out bmpOut);
                    preview = bmpOut;
                });

                if (IsDisposed || gen != _inspectGen)
                {
                    if (preview != null) preview.Dispose();
                    return;
                }

                _current = res;

                Image old = _pbPreview.Image;
                _pbPreview.Image = preview;
                preview = null;
                if (old != null) old.Dispose();

                _lblFile.Text = string.Format("{0}\r\n{1}×{2} px · {3} · {4}",
                    Path.GetFileName(path),
                    res.Width, res.Height, res.FormatName,
                    AppTools.FormatFileSize(res.FileSize));

                _lblVerdict.Text = res.Verdict;
                _lblVerdict.ForeColor = res.VerdictColor;
                _lblScore.Text = string.Format("%{0} AI", res.AiScore);
                _lblScore.ForeColor = res.VerdictColor;
                _lblSummary.Text = res.Summary;
                _scoreBar.Invalidate();

                RenderEvidence(res.Evidence);
                NativeMethods.TrimWorkingSetLight();
            }
            catch (Exception ex)
            {
                if (preview != null) preview.Dispose();
                if (!IsDisposed && gen == _inspectGen)
                    DarkUi.ShowMessage("Görsel analiz edilemedi:\n" + ex.Message, "AI Resim Doğrulama");
            }
            finally
            {
                if (!IsDisposed && gen == _inspectGen)
                {
                    _analyzing = false;
                    _btnPick.Enabled = true;
                    Cursor = Cursors.Default;
                }
            }
        }

        private void ResizeEvidenceCards()
        {
            int cardW = Math.Max(300, _evidenceList.ClientSize.Width - 26);
            _evidenceList.SuspendLayout();
            try
            {
                foreach (Control row in _evidenceList.Controls)
                {
                    row.Width = cardW;
                    foreach (Control child in row.Controls)
                    {
                        if (child.Tag as string == "ev_title")
                            child.Width = Math.Max(120, cardW - 122);
                        else if (child.Tag as string == "ev_weight")
                            child.Left = cardW - 48;
                        else if (child.Tag as string == "ev_detail")
                            child.Width = Math.Max(160, cardW - 22);
                    }
                }
            }
            finally
            {
                _evidenceList.ResumeLayout(true);
            }
        }

        private void RenderEvidence(List<AiEvidenceItem> items)
        {
            _evidenceList.SuspendLayout();
            try
            {
                foreach (Control c in _evidenceList.Controls) c.Dispose();
                _evidenceList.Controls.Clear();

                int cardW = Math.Max(300, _evidenceList.ClientSize.Width - 26);
                foreach (AiEvidenceItem ev in items)
                {
                    Color badgeCol = DarkUi.Muted;
                    if (ev.Tag == "AI") badgeCol = Color.FromArgb(248, 113, 113);
                    else if (ev.Tag == "GERÇEK") badgeCol = Color.FromArgb(45, 212, 191);
                    else if (ev.Tag == "DİKKAT") badgeCol = Color.FromArgb(251, 191, 36);
                    else badgeCol = DarkUi.Cyan;

                    Panel row = new Panel
                    {
                        Width = cardW,
                        Height = 56,
                        BackColor = DarkUi.Surface,
                        Margin = new Padding(6, 5, 6, 0)
                    };
                    EnableDoubleBuffer(row);
                    row.Paint += delegate(object s, PaintEventArgs e)
                    {
                        if (row.Height <= 0) return;
                        using (SolidBrush bar = new SolidBrush(badgeCol))
                            e.Graphics.FillRectangle(bar, 0, 0, 4, row.Height);
                    };

                    Label tagLbl = new Label
                    {
                        Text = ev.Tag,
                        ForeColor = badgeCol,
                        Font = _fntTag,
                        Bounds = new Rectangle(12, 6, 60, 16)
                    };
                    row.Controls.Add(tagLbl);

                    Label titleLbl = new Label
                    {
                        Tag = "ev_title",
                        Text = ev.Title,
                        ForeColor = DarkUi.Text,
                        Font = _fntTitle,
                        Bounds = new Rectangle(72, 5, Math.Max(120, cardW - 122), 18)
                    };
                    row.Controls.Add(titleLbl);

                    if (ev.Weight != 0)
                    {
                        Label wLbl = new Label
                        {
                            Tag = "ev_weight",
                            Text = (ev.Weight > 0 ? "+" : "") + ev.Weight,
                            ForeColor = badgeCol,
                            Font = _fntWeight,
                            TextAlign = ContentAlignment.MiddleRight,
                            Bounds = new Rectangle(cardW - 48, 6, 40, 16)
                        };
                        row.Controls.Add(wLbl);
                    }

                    Label detLbl = new Label
                    {
                        Tag = "ev_detail",
                        Text = ev.Detail,
                        ForeColor = DarkUi.Muted,
                        Font = _fntDetail,
                        Bounds = new Rectangle(12, 24, Math.Max(160, cardW - 22), 28)
                    };
                    row.Controls.Add(detLbl);

                    _evidenceList.Controls.Add(row);
                }
            }
            finally
            {
                _evidenceList.ResumeLayout(true);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_pbPreview != null && _pbPreview.Image != null)
                {
                    _pbPreview.Image.Dispose();
                    _pbPreview.Image = null;
                }
                _fntTag.Dispose();
                _fntTitle.Dispose();
                _fntWeight.Dispose();
                _fntDetail.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
