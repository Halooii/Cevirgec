using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Cevirgec
{
    internal sealed class AppSettings
    {
        public string bicim;
        public int kalite;
        public int genislik;
        public bool meta;
        public int paralel;
        public bool oyun;
        public bool dokunGoruldu;
        public int sira;
        public int pdfMod;
        public bool pptxSadeceGorsel; // false = arka temayla tam slayt (varsayilan), true = yalnizca slayt icindeki gorseller
        public bool otoGuncelleme; // true = acilista GitHub Releases uzerinden yeni surum denetle
        public bool rehberGoruldu; // false = ilk acilista baslangic rehberini goster
        public string sonGorulenSurum; // Kullanicinin gordugu son surum (guncelleme notlarini bir kez gostermek icin)
        public string hedef;
        public int? balonX;
        public int? balonY;
        public double saydam;
        public bool balonAcik;
        public bool kisayolAcik;
        public bool otoBaslat;
        public string carkLogo;
        public int carkLogoBoyut;
        public int carkBoyutPx; // 0 = yuzdeye gore (carkLogoBoyut), 36..280 = manuel piksel capi
        public int carkSimgeBoyutPx; // 0 = balon boyutuyla esit (varsayilan), 36..280 = acik cark orta logo capi
        public int carkLogoUyum; // 0 = Otomatik (temaya uyumlu), 1 = Tam tema tonu (duotone), 2 = Hafif uyum, 3 = Orijinal
        public int carkSekil;   // 0=Yuvarlak, 1=Kare, 2=Altigen, 3=Kalp, 4=Elmas, 5=Yildiz, 6=Sekizgen, 7=Kalkan
        public bool carkTemaSekilUyar;
        public bool carkCerceveAcik;     // true = cerceve gorunur, false = cercevesiz (eski stil korunur)
        public int carkCerceveStil;      // 0=Gradient, 1=Duz, 2=Cift, 3=Kesik, 4=Parlak/Glow, 5=Cercevesiz
        public int carkCerceveKalinlik;  // 0..12 px
        public string carkCerceveRenk;   // bos = tema rengini kullan
        public int carkTemaMod; // 0 = logo renginden oto, 1 = uygulama temasi, 2 = ozel cark temasi
        public string carkBgRenk;
        public string carkVurgu1;
        public string carkVurgu2;
        public string appTema;
        public string appCustomBg;
        public string appCustomAccent;
        // Medya -> PPTX ayarlari
        public int mpRatio;
        public int mpVideoFit;
        public int mpVideoScale;
        public bool mpFullScreenPlay;
        public bool mpAutoPlay;
        public bool mpLoop;
        public bool mpHideWhenStopped;
        public int mpVolume;
        public bool mpAutoAdvance;
        public int mpBgColor;
        public bool mpShowTitle;
        public int mpAudioStyle;
        public string mpAudioCover;
        public bool mpConvertCompat;
        public bool mpOnePerFile;
        // Video cark logosu ve YouTube indirici ayarlari
        public bool carkLogoVideo;
        public int ytFormat;       // 0=MP4 1080p, 1=MP4 720p, 2=MP4 Max HD, 3=MP3 320k, 4=MP3 192k
        public string ytOutDir;
        public bool ytAutoAdd;
        public bool ramTasarruf;   // Dusuk bellek / RAM tasarruf modu (donusturme haric)
        public string dil;         // "tr" = Turkce (varsayilan), "en" = English
        public int menuYaziBoyut;  // 0 = Normal, 1 = Buyuk, 2 = Kompakt
        public string carkOzellikler; // Bos = varsayilan cark secenekleri; dolu = virgul ile secili anahtarlar

        public sealed class WheelActionDef
        {
            public string Key;
            public string Category; // "img", "doc", "media", "arch"
            public string Action;
            public string Label;
            public bool DefaultOn;
        }

        public static readonly WheelActionDef[] AllWheelActions = new WheelActionDef[]
        {
            // Gorsel surukleyince (varsayilan 7 dilim — Tek PDF yerine Duzenlenebilir PDF, digerleri ayarlardan eklenebilir)
            new WheelActionDef { Key = "img:png", Category = "img", Action = "png", Label = "PNG", DefaultOn = true },
            new WheelActionDef { Key = "img:jpg", Category = "img", Action = "jpg", Label = "JPG", DefaultOn = true },
            new WheelActionDef { Key = "img:webp", Category = "img", Action = "webp", Label = "WEBP", DefaultOn = true },
            new WheelActionDef { Key = "img:bmp", Category = "img", Action = "bmp", Label = "BMP", DefaultOn = false },
            new WheelActionDef { Key = "img:ico", Category = "img", Action = "ico", Label = "ICO (Simge)", DefaultOn = false },
            new WheelActionDef { Key = "img:pdf", Category = "img", Action = "pdf", Label = "PDF", DefaultOn = true },
            new WheelActionDef { Key = "img:Düzenlenebilir PDF", Category = "img", Action = "Düzenlenebilir PDF", Label = "Düzenlenebilir PDF", DefaultOn = true },
            new WheelActionDef { Key = "img:Tek PDF", Category = "img", Action = "Tek PDF", Label = "Tek PDF", DefaultOn = false },
            new WheelActionDef { Key = "img:docx", Category = "img", Action = "docx", Label = "Word (DOCX)", DefaultOn = false },
            new WheelActionDef { Key = "img:pptx", Category = "img", Action = "pptx", Label = "PPTX", DefaultOn = true },
            new WheelActionDef { Key = "img:Metni kopyala", Category = "img", Action = "Metni kopyala", Label = "Metni kopyala", DefaultOn = false },
            new WheelActionDef { Key = "img:Arka planı sil", Category = "img", Action = "Arka planı sil", Label = "Arka planı sil", DefaultOn = false },
            new WheelActionDef { Key = "img:AI Doğrula", Category = "img", Action = "AI Doğrula", Label = "AI Doğrula", DefaultOn = false },
            new WheelActionDef { Key = "img:Stüdyo", Category = "img", Action = "Stüdyo", Label = "Stüdyo", DefaultOn = false },
            new WheelActionDef { Key = "img:zip", Category = "img", Action = "zip", Label = "ZIP", DefaultOn = true },

            // Belge (PDF / PowerPoint / Word) surukleyince (varsayilan 7 dilim — ek araclar ayarlardan acilabilir)
            new WheelActionDef { Key = "doc:Sayfa kırp", Category = "doc", Action = "Sayfa kırp", Label = "Sayfa kırp (Düzenle)", DefaultOn = true },
            new WheelActionDef { Key = "doc:Düzenlenebilir PDF", Category = "doc", Action = "Düzenlenebilir PDF", Label = "Düzenlenebilir PDF", DefaultOn = true },
            new WheelActionDef { Key = "doc:docx", Category = "doc", Action = "docx", Label = "Word (DOCX)", DefaultOn = false },
            new WheelActionDef { Key = "doc:Birleştir", Category = "doc", Action = "Birleştir", Label = "Birleştir", DefaultOn = true },
            new WheelActionDef { Key = "doc:pdf", Category = "doc", Action = "pdf", Label = "PDF", DefaultOn = true },
            new WheelActionDef { Key = "doc:pptx", Category = "doc", Action = "pptx", Label = "PPTX", DefaultOn = true },
            new WheelActionDef { Key = "doc:png", Category = "doc", Action = "png", Label = "PNG", DefaultOn = true },
            new WheelActionDef { Key = "doc:jpg", Category = "doc", Action = "jpg", Label = "JPG", DefaultOn = true },
            new WheelActionDef { Key = "doc:webp", Category = "doc", Action = "webp", Label = "WEBP", DefaultOn = false },
            new WheelActionDef { Key = "doc:PDF küçült", Category = "doc", Action = "PDF küçült", Label = "PDF küçült", DefaultOn = false },
            new WheelActionDef { Key = "doc:PDF şifrele", Category = "doc", Action = "PDF şifrele", Label = "PDF şifrele", DefaultOn = false },
            new WheelActionDef { Key = "doc:Metni kopyala", Category = "doc", Action = "Metni kopyala", Label = "Metni kopyala", DefaultOn = false },
            new WheelActionDef { Key = "doc:zip", Category = "doc", Action = "zip", Label = "ZIP", DefaultOn = true },

            // Video / Ses surukleyince
            new WheelActionDef { Key = "media:mp3", Category = "media", Action = "mp3", Label = "MP3", DefaultOn = true },
            new WheelActionDef { Key = "media:wav", Category = "media", Action = "wav", Label = "WAV", DefaultOn = true },
            new WheelActionDef { Key = "media:mp4", Category = "media", Action = "mp4", Label = "MP4", DefaultOn = true },
            new WheelActionDef { Key = "media:gif", Category = "media", Action = "gif", Label = "GIF", DefaultOn = true },
            new WheelActionDef { Key = "media:pptx", Category = "media", Action = "pptx", Label = "PPTX", DefaultOn = true },
            new WheelActionDef { Key = "media:Video küçült", Category = "media", Action = "Video küçült", Label = "Video küçült", DefaultOn = true },
            new WheelActionDef { Key = "media:Stüdyo", Category = "media", Action = "Stüdyo", Label = "Stüdyo", DefaultOn = false },
            new WheelActionDef { Key = "media:zip", Category = "media", Action = "zip", Label = "ZIP", DefaultOn = true },

            // ZIP / Klasor surukleyince
            new WheelActionDef { Key = "arch:Klasöre çıkar", Category = "arch", Action = "Klasöre çıkar", Label = "Klasöre çıkar", DefaultOn = true },
            new WheelActionDef { Key = "arch:zip", Category = "arch", Action = "zip", Label = "ZIP Yap", DefaultOn = true }
        };

        public HashSet<string> GetEnabledWheelActionKeys()
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(carkOzellikler))
            {
                foreach (WheelActionDef d in AllWheelActions)
                    if (d.DefaultOn) set.Add(d.Key);
                return set;
            }
            string[] parts = carkOzellikler.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string p in parts)
            {
                string t = p.Trim();
                if (t.Length > 0) set.Add(t);
            }
            return set;
        }

        public bool IsWheelActionEnabled(string key)
        {
            return GetEnabledWheelActionKeys().Contains(key);
        }

        public void SetEnabledWheelActionKeys(IEnumerable<string> keys)
        {
            List<string> list = new List<string>();
            if (keys != null)
            {
                foreach (string k in keys)
                    if (!string.IsNullOrWhiteSpace(k)) list.Add(k.Trim());
            }
            carkOzellikler = list.Count > 0 ? string.Join(",", list.ToArray()) : "__none__";
        }

        public static volatile bool LowRamModeEnabled;
        public static bool HadExistingSettingsFileOnBoot;

        public AppSettings()
        {
            ResetToDefaults();
        }

        public void ResetToDefaults()
        {
            bicim = "png";
            kalite = 90;
            genislik = 0;
            meta = false;
            paralel = 0;
            oyun = true;
            dokunGoruldu = false;
            sira = 0;
            pdfMod = 0;
            pptxSadeceGorsel = false;
            otoGuncelleme = true;
            rehberGoruldu = false;
            sonGorulenSurum = "";
            hedef = "";
            balonX = null;
            balonY = null;
            saydam = 1.0;
            balonAcik = true;
            kisayolAcik = true;
            otoBaslat = true;
            carkLogo = "";
            carkLogoBoyut = 100;
            carkBoyutPx = 0;
            carkSimgeBoyutPx = 0;
            carkLogoUyum = 0;
            carkSekil = 1; // Varsayilan orijinal logo sekli: Kare (yumusatmalı)
            carkTemaSekilUyar = false;
            carkCerceveAcik = true;
            carkCerceveStil = 0;
            carkCerceveKalinlik = 3;
            carkCerceveRenk = "";
            carkTemaMod = 1; // Varsayilan: Uygulama temasiyla birlikte degisir (kullanici isterse ayri ozel renk secebilir)
            carkBgRenk = "#101624";
            carkVurgu1 = "#C4F978";
            carkVurgu2 = "#2DC4B4";
            appTema = "night";
            appCustomBg = "#0E121E";
            appCustomAccent = "#C4F978";
            mpRatio = 0;
            mpVideoFit = 0;
            mpVideoScale = 85;
            mpFullScreenPlay = true;
            mpAutoPlay = true;
            mpLoop = false;
            mpHideWhenStopped = false;
            mpVolume = 100;
            mpAutoAdvance = false;
            mpBgColor = 0;
            mpShowTitle = false;
            mpAudioStyle = 0;
            mpAudioCover = "";
            mpConvertCompat = true;
            mpOnePerFile = false;
            carkLogoVideo = false;
            ytFormat = 0;
            ytOutDir = "";
            ytAutoAdd = false;
            ramTasarruf = false;
            dil = "tr";
            menuYaziBoyut = 0;
            carkOzellikler = "";
        }

        public static string AppDataDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cevirgec"); }
        }

        public static string UserFontsDir
        {
            get { return Path.Combine(AppDataDir, "Fonts"); }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(AppDataDir, "ayar.json"); }
        }

        public static string QueuePath
        {
            get { return Path.Combine(AppDataDir, "gelen.txt"); }
        }

        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            try
            {
                if (!File.Exists(SettingsPath))
                {
                    HadExistingSettingsFileOnBoot = false;
                    return s;
                }
                HadExistingSettingsFileOnBoot = true;
                string json = File.ReadAllText(SettingsPath, Encoding.UTF8);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> dict = ser.Deserialize<Dictionary<string, object>>(json);
                if (dict == null) return s;

                object v;
                if (dict.TryGetValue("bicim", out v) && v != null) s.bicim = v.ToString();
                if (dict.TryGetValue("kalite", out v) && v != null) s.kalite = Clamp(ToInt(v, 90), 1, 100);
                if (dict.TryGetValue("genislik", out v) && v != null) s.genislik = Clamp(ToInt(v, 0), 0, 20000);
                if (dict.TryGetValue("meta", out v) && v != null) s.meta = ToBool(v, false);
                if (dict.TryGetValue("paralel", out v) && v != null) s.paralel = Clamp(ToInt(v, 0), 0, 64);
                if (dict.TryGetValue("oyun", out v) && v != null) s.oyun = ToBool(v, true);
                if (dict.TryGetValue("dokunGoruldu", out v) && v != null) s.dokunGoruldu = ToBool(v, false);
                if (dict.TryGetValue("sira", out v) && v != null) s.sira = Clamp(ToInt(v, 0), 0, 3);
                if (dict.TryGetValue("pdfMod", out v) && v != null) s.pdfMod = Clamp(ToInt(v, 0), 0, 1);
                if (dict.TryGetValue("hedef", out v) && v != null) s.hedef = v.ToString();
                if (dict.TryGetValue("balonX", out v) && v != null) s.balonX = ToInt(v, 0);
                if (dict.TryGetValue("balonY", out v) && v != null) s.balonY = ToInt(v, 0);
                if (dict.TryGetValue("saydam", out v) && v != null)
                {
                    double sd = ToDouble(v, 1.0);
                    s.saydam = (sd >= 0.3 && sd <= 1.0) ? sd : 1.0;
                }
                if (dict.TryGetValue("balonAcik", out v) && v != null) s.balonAcik = ToBool(v, true);
                if (dict.TryGetValue("kisayolAcik", out v) && v != null) s.kisayolAcik = ToBool(v, true);
                if (dict.TryGetValue("otoBaslat", out v) && v != null) s.otoBaslat = ToBool(v, true);
                if (dict.TryGetValue("carkLogo", out v) && v != null) s.carkLogo = v.ToString();
                if (dict.TryGetValue("carkLogoBoyut", out v) && v != null) s.carkLogoBoyut = Clamp(ToInt(v, 100), 45, 180);
                if (dict.TryGetValue("carkBoyutPx", out v) && v != null) s.carkBoyutPx = Clamp(ToInt(v, 0), 0, 280);
                if (dict.TryGetValue("carkSimgeBoyutPx", out v) && v != null) s.carkSimgeBoyutPx = Clamp(ToInt(v, 0), 0, 280);
                if (dict.TryGetValue("carkLogoUyum", out v) && v != null) s.carkLogoUyum = Clamp(ToInt(v, 0), 0, 3);
                if (dict.TryGetValue("carkSekil", out v) && v != null) s.carkSekil = Clamp(ToInt(v, 1), 0, 7);
                if (dict.TryGetValue("carkTemaSekilUyar", out v) && v != null) s.carkTemaSekilUyar = ToBool(v, false);
                if (dict.TryGetValue("carkCerceveAcik", out v) && v != null) s.carkCerceveAcik = ToBool(v, true);
                if (dict.TryGetValue("carkCerceveStil", out v) && v != null) s.carkCerceveStil = Clamp(ToInt(v, 0), 0, 5);
                if (dict.TryGetValue("carkCerceveKalinlik", out v) && v != null) s.carkCerceveKalinlik = Clamp(ToInt(v, 3), 0, 12);
                if (dict.TryGetValue("carkCerceveRenk", out v) && v != null) s.carkCerceveRenk = v.ToString();
                if (dict.TryGetValue("carkTemaMod", out v) && v != null) s.carkTemaMod = Clamp(ToInt(v, 0), 0, 2);
                if (dict.TryGetValue("carkBgRenk", out v) && v != null) s.carkBgRenk = v.ToString();
                if (dict.TryGetValue("carkVurgu1", out v) && v != null) s.carkVurgu1 = v.ToString();
                if (dict.TryGetValue("carkVurgu2", out v) && v != null) s.carkVurgu2 = v.ToString();
                if (dict.TryGetValue("appTema", out v) && v != null) s.appTema = v.ToString();
                if (dict.TryGetValue("appCustomBg", out v) && v != null) s.appCustomBg = v.ToString();
                if (dict.TryGetValue("appCustomAccent", out v) && v != null) s.appCustomAccent = v.ToString();
                if (dict.TryGetValue("mpRatio", out v) && v != null) s.mpRatio = Clamp(ToInt(v, 0), 0, 3);
                if (dict.TryGetValue("mpVideoFit", out v) && v != null) s.mpVideoFit = Clamp(ToInt(v, 0), 0, 2);
                if (dict.TryGetValue("mpVideoScale", out v) && v != null) s.mpVideoScale = Clamp(ToInt(v, 85), 15, 100);
                if (dict.TryGetValue("mpFullScreenPlay", out v) && v != null) s.mpFullScreenPlay = ToBool(v, true);
                if (dict.TryGetValue("mpAutoPlay", out v) && v != null) s.mpAutoPlay = ToBool(v, true);
                if (dict.TryGetValue("mpLoop", out v) && v != null) s.mpLoop = ToBool(v, false);
                if (dict.TryGetValue("mpHideWhenStopped", out v) && v != null) s.mpHideWhenStopped = ToBool(v, false);
                if (dict.TryGetValue("mpVolume", out v) && v != null) s.mpVolume = Clamp(ToInt(v, 100), 0, 100);
                if (dict.TryGetValue("mpAutoAdvance", out v) && v != null) s.mpAutoAdvance = ToBool(v, false);
                if (dict.TryGetValue("mpBgColor", out v) && v != null) s.mpBgColor = Clamp(ToInt(v, 0), 0, 2);
                if (dict.TryGetValue("mpShowTitle", out v) && v != null) s.mpShowTitle = ToBool(v, false);
                if (dict.TryGetValue("mpAudioStyle", out v) && v != null) s.mpAudioStyle = Clamp(ToInt(v, 0), 0, 3);
                if (dict.TryGetValue("mpAudioCover", out v) && v != null) s.mpAudioCover = v.ToString();
                if (dict.TryGetValue("mpConvertCompat", out v) && v != null) s.mpConvertCompat = ToBool(v, true);
                if (dict.TryGetValue("mpOnePerFile", out v) && v != null) s.mpOnePerFile = ToBool(v, false);
                if (dict.TryGetValue("carkLogoVideo", out v) && v != null) s.carkLogoVideo = ToBool(v, false);
                if (dict.TryGetValue("ytFormat", out v) && v != null) s.ytFormat = Clamp(ToInt(v, 0), 0, 4);
                if (dict.TryGetValue("ytOutDir", out v) && v != null) s.ytOutDir = v.ToString();
                if (dict.TryGetValue("ytAutoAdd", out v) && v != null) s.ytAutoAdd = ToBool(v, false);
                if (dict.TryGetValue("ramTasarruf", out v) && v != null) s.ramTasarruf = ToBool(v, false);
                if (dict.TryGetValue("dil", out v) && v != null)
                {
                    string dl = v.ToString().Trim().ToLowerInvariant();
                    s.dil = (dl == "en") ? "en" : "tr";
                }
                if (dict.TryGetValue("menuYaziBoyut", out v) && v != null) s.menuYaziBoyut = Clamp(ToInt(v, 0), 0, 2);
                if (dict.TryGetValue("carkOzellikler", out v) && v != null) s.carkOzellikler = v.ToString();
                if (dict.TryGetValue("pptxSadeceGorsel", out v) && v != null) s.pptxSadeceGorsel = ToBool(v, false);
                if (dict.TryGetValue("otoGuncelleme", out v) && v != null) s.otoGuncelleme = ToBool(v, true);
                if (dict.TryGetValue("rehberGoruldu", out v) && v != null) s.rehberGoruldu = ToBool(v, false);
                if (dict.TryGetValue("sonGorulenSurum", out v) && v != null) s.sonGorulenSurum = v.ToString();
            }
            catch { }
            LowRamModeEnabled = s.ramTasarruf;
            DarkUi.MenuFontSizeMode = s.menuYaziBoyut;
            L.SetLanguage(s.dil);
            return s;
        }

        public void Save()
        {
            LowRamModeEnabled = ramTasarruf;
            DarkUi.MenuFontSizeMode = menuYaziBoyut;
            L.SetLanguage(dil);
            try
            {
                Directory.CreateDirectory(AppDataDir);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string json = ser.Serialize(this);
                string tmp = SettingsPath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(SettingsPath))
                {
                    try { File.Replace(tmp, SettingsPath, null); }
                    catch { File.Copy(tmp, SettingsPath, true); try { File.Delete(tmp); } catch { } }
                }
                else
                {
                    File.Move(tmp, SettingsPath);
                }
            }
            catch { }
        }

        private static int Clamp(int val, int min, int max)
        {
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }

        private static int ToInt(object v, int def)
        {
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); }
            catch { return def; }
        }

        private static double ToDouble(object v, double def)
        {
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); }
            catch { return def; }
        }

        private static bool ToBool(object v, bool def)
        {
            try { return Convert.ToBoolean(v, CultureInfo.InvariantCulture); }
            catch { return def; }
        }

        // Standart AES-256-CBC + HMAC-SHA256 + PBKDF2 (100k iterasyon) ile yerel API anahtarı saklama
        // (DPAPI, gizli dosya veya NTFS ACL değişikliği kullanmaz; antivirüs uyumludur)
        public static string ApiKeyPath(string provider)
        {
            string safeProv = Regex.Replace(provider ?? "default", @"[^a-zA-Z0-9_-]", "");
            if (string.IsNullOrEmpty(safeProv)) safeProv = "default";
            return Path.Combine(AppDataDir, "anahtar_" + safeProv + ".enc");
        }

        private static string LocalMachinePassphraseLegacy()
        {
            return Environment.MachineName + "|" + Environment.UserName + "|Cevirgec-v2.8";
        }

        private static string LocalMachinePassphraseV2()
        {
            return Environment.MachineName + "|" + Environment.UserName + "|" + Environment.UserDomainName + "|Cevirgec-v3.4-HMAC";
        }

        private static bool ConstantTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= (a[i] ^ b[i]);
            return diff == 0;
        }

        public static void SaveApiKey(string provider, string plainKey)
        {
            try
            {
                Directory.CreateDirectory(AppDataDir);
                string path = ApiKeyPath(provider);
                if (string.IsNullOrEmpty(plainKey))
                {
                    if (File.Exists(path)) File.Delete(path);
                    return;
                }
                byte[] salt = new byte[16];
                byte[] iv = new byte[16];
                using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
                {
                    rng.GetBytes(salt);
                    rng.GetBytes(iv);
                }
                byte[] encKey = null, macKey = null, cipher = null, mac = null, data = null;
                try
                {
                    using (Rfc2898DeriveBytes kdf = new Rfc2898DeriveBytes(LocalMachinePassphraseV2(), salt, 100000))
                    {
                        encKey = kdf.GetBytes(32);
                        macKey = kdf.GetBytes(32);
                    }
                    using (Aes aes = Aes.Create())
                    {
                        aes.Mode = CipherMode.CBC;
                        aes.Padding = PaddingMode.PKCS7;
                        aes.Key = encKey;
                        aes.IV = iv;
                        using (MemoryStream ms = new MemoryStream())
                        using (CryptoStream cs = new CryptoStream(ms, aes.CreateEncryptor(), CryptoStreamMode.Write))
                        {
                            data = Encoding.UTF8.GetBytes(plainKey);
                            cs.Write(data, 0, data.Length);
                            cs.FlushFinalBlock();
                            cipher = ms.ToArray();
                        }
                    }
                    byte[] payload = new byte[32 + cipher.Length];
                    Buffer.BlockCopy(salt, 0, payload, 0, 16);
                    Buffer.BlockCopy(iv, 0, payload, 16, 16);
                    Buffer.BlockCopy(cipher, 0, payload, 32, cipher.Length);
                    using (HMACSHA256 hmac = new HMACSHA256(macKey))
                        mac = hmac.ComputeHash(payload);

                    byte[] combined = new byte[payload.Length + mac.Length];
                    Buffer.BlockCopy(payload, 0, combined, 0, payload.Length);
                    Buffer.BlockCopy(mac, 0, combined, payload.Length, mac.Length);
                    string tmp = path + ".tmp";
                    File.WriteAllText(tmp, "v2:" + Convert.ToBase64String(combined), Encoding.ASCII);
                    if (File.Exists(path))
                    {
                        try { File.Replace(tmp, path, null); }
                        catch { File.Copy(tmp, path, true); try { File.Delete(tmp); } catch { } }
                    }
                    else File.Move(tmp, path);
                }
                finally
                {
                    if (encKey != null) Array.Clear(encKey, 0, encKey.Length);
                    if (macKey != null) Array.Clear(macKey, 0, macKey.Length);
                    if (data != null) Array.Clear(data, 0, data.Length);
                }
            }
            catch { }
        }

        public static string LoadApiKey(string provider)
        {
            try
            {
                string path = ApiKeyPath(provider);
                if (!File.Exists(path)) return "";
                string raw = File.ReadAllText(path, Encoding.ASCII).Trim();
                if (raw.StartsWith("v2:", StringComparison.Ordinal))
                {
                    byte[] combined = Convert.FromBase64String(raw.Substring(3));
                    if (combined.Length <= 64) return "";
                    int payloadLen = combined.Length - 32;
                    byte[] payload = new byte[payloadLen];
                    byte[] expectedMac = new byte[32];
                    Buffer.BlockCopy(combined, 0, payload, 0, payloadLen);
                    Buffer.BlockCopy(combined, payloadLen, expectedMac, 0, 32);

                    byte[] salt = new byte[16];
                    byte[] iv = new byte[16];
                    byte[] cipher = new byte[payloadLen - 32];
                    Buffer.BlockCopy(payload, 0, salt, 0, 16);
                    Buffer.BlockCopy(payload, 16, iv, 0, 16);
                    Buffer.BlockCopy(payload, 32, cipher, 0, cipher.Length);

                    byte[] encKey = null, macKey = null;
                    try
                    {
                        using (Rfc2898DeriveBytes kdf = new Rfc2898DeriveBytes(LocalMachinePassphraseV2(), salt, 100000))
                        {
                            encKey = kdf.GetBytes(32);
                            macKey = kdf.GetBytes(32);
                        }
                        using (HMACSHA256 hmac = new HMACSHA256(macKey))
                        {
                            byte[] actualMac = hmac.ComputeHash(payload);
                            if (!ConstantTimeEquals(actualMac, expectedMac)) return "";
                        }
                        using (Aes aes = Aes.Create())
                        {
                            aes.Mode = CipherMode.CBC;
                            aes.Padding = PaddingMode.PKCS7;
                            aes.Key = encKey;
                            aes.IV = iv;
                            using (MemoryStream ms = new MemoryStream(cipher))
                            using (CryptoStream cs = new CryptoStream(ms, aes.CreateDecryptor(), CryptoStreamMode.Read))
                            using (StreamReader sr = new StreamReader(cs, Encoding.UTF8))
                            {
                                return sr.ReadToEnd();
                            }
                        }
                    }
                    finally
                    {
                        if (encKey != null) Array.Clear(encKey, 0, encKey.Length);
                        if (macKey != null) Array.Clear(macKey, 0, macKey.Length);
                    }
                }

                // Eski v1 formati ile geriye donuk uyumluluk + otomatik v2 (HMAC) yukseltme
                byte[] legacy = Convert.FromBase64String(raw);
                if (legacy.Length <= 32) return "";
                byte[] lsalt = new byte[16];
                byte[] liv = new byte[16];
                byte[] lcipher = new byte[legacy.Length - 32];
                Buffer.BlockCopy(legacy, 0, lsalt, 0, 16);
                Buffer.BlockCopy(legacy, 16, liv, 0, 16);
                Buffer.BlockCopy(legacy, 32, lcipher, 0, lcipher.Length);

                string plainLegacy;
                using (Rfc2898DeriveBytes kdf = new Rfc2898DeriveBytes(LocalMachinePassphraseLegacy(), lsalt, 10000))
                using (Aes aes = Aes.Create())
                {
                    aes.Key = kdf.GetBytes(32);
                    aes.IV = liv;
                    using (MemoryStream ms = new MemoryStream(lcipher))
                    using (CryptoStream cs = new CryptoStream(ms, aes.CreateDecryptor(), CryptoStreamMode.Read))
                    using (StreamReader sr = new StreamReader(cs, Encoding.UTF8))
                    {
                        plainLegacy = sr.ReadToEnd();
                    }
                }
                if (!string.IsNullOrEmpty(plainLegacy)) SaveApiKey(provider, plainLegacy);
                return plainLegacy;
            }
            catch { return ""; }
        }
    }

    internal static class AppTools
    {
        public static readonly HashSet<string> ImageExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".jfif", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".heif", ".avif", ".ico"
        };

        public static readonly HashSet<string> OfficeExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".docx", ".doc", ".rtf", ".xlsx", ".xls", ".csv", ".pptx", ".ppt"
        };

        public static readonly HashSet<string> VideoExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".mp4", ".mkv", ".mov", ".avi", ".webm", ".wmv"
        };

        public static readonly HashSet<string> AudioExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".mp3", ".wav", ".m4a", ".flac", ".ogg", ".aac"
        };

        public static readonly HashSet<string> MediaExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".mp4", ".mkv", ".mov", ".avi", ".webm", ".wmv", ".mp3", ".wav", ".m4a", ".flac", ".ogg", ".aac"
        };

        public static readonly HashSet<string> AllInputExts;

        static AppTools()
        {
            AllInputExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string e in ImageExts) AllInputExts.Add(e);
            foreach (string e in OfficeExts) AllInputExts.Add(e);
            foreach (string e in MediaExts) AllInputExts.Add(e);
            AllInputExts.Add(".pdf");
        }

        public static string AppDir
        {
            get { return AppDomain.CurrentDomain.BaseDirectory; }
        }

        public static string Magick;
        public static string Ffmpeg;
        public static string Ffprobe;
        public static string Rembg;
        public static string LibreOffice;
        public static string Pdftoppm;
        public static string Ghostscript;
        public static string Qpdf;
        public static string YtDlp;

        public static string ManagedToolsDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Cevirgec\tools"); }
        }

        public static string MagickLimits()
        {
            ulong total = NativeMethods.GetTotalMemoryBytes();
            ulong avail = NativeMethods.GetAvailableMemoryBytes();
            if (total <= 4831838208UL || avail < 1610612736UL) // <= 4.5 GB total or < 1.5 GB free
                return "-limit thread 1 -limit memory 192MiB -limit map 384MiB -limit disk 1GiB";
            if (total <= 9126805504UL) // <= 8.5 GB
                return "-limit thread 2 -limit memory 384MiB -limit map 768MiB";
            return "-limit thread 2 -limit memory 512MiB -limit map 1GiB";
        }

        public static void Discover()
        {
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string localTools = Path.Combine(AppDir, "tools");
            string appDataTools = Path.Combine(localApp, @"Programs\Cevirgec\tools");

            Magick = FirstExisting(
                Path.Combine(localTools, @"imagemagick\magick.exe"),
                Path.Combine(appDataTools, @"imagemagick\magick.exe"),
                Path.Combine(localTools, "magick.exe")
            );
            if (string.IsNullOrEmpty(Magick)) Magick = FindInPath("magick.exe");
            if (string.IsNullOrEmpty(Magick))
            {
                string localMagick = Path.Combine(localApp, @"Microsoft\WinGet\Links\magick.exe");
                if (File.Exists(localMagick)) Magick = localMagick;
            }
            if (string.IsNullOrEmpty(Magick))
                Magick = FindGlob(Path.Combine(localApp, "Programs"), "ImageMagick*", "magick.exe");
            if (string.IsNullOrEmpty(Magick))
                Magick = FindGlob(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "ImageMagick*", "magick.exe");

            Ffmpeg = FirstExisting(
                Path.Combine(localTools, @"ffmpeg\ffmpeg.exe"),
                Path.Combine(localTools, @"ffmpeg\bin\ffmpeg.exe"),
                Path.Combine(appDataTools, @"ffmpeg\ffmpeg.exe"),
                Path.Combine(appDataTools, @"ffmpeg\bin\ffmpeg.exe"),
                Path.Combine(localTools, "ffmpeg.exe")
            );
            if (string.IsNullOrEmpty(Ffmpeg)) Ffmpeg = FindInPath("ffmpeg.exe");
            if (string.IsNullOrEmpty(Ffmpeg))
            {
                string link = Path.Combine(localApp, @"Microsoft\WinGet\Links\ffmpeg.exe");
                if (File.Exists(link)) Ffmpeg = link;
                else
                {
                    string pkgs = Path.Combine(localApp, @"Microsoft\WinGet\Packages");
                    Ffmpeg = FindDeep(pkgs, "Gyan.FFmpeg*", "ffmpeg.exe");
                }
            }
            if (string.IsNullOrEmpty(Ffmpeg))
                Ffmpeg = FindDeep(Path.Combine(localApp, "Programs"), "FFmpeg*", "ffmpeg.exe");

            Ffprobe = FindInPath("ffprobe.exe");
            if (string.IsNullOrEmpty(Ffprobe) && !string.IsNullOrEmpty(Ffmpeg))
            {
                string fp = Path.Combine(Path.GetDirectoryName(Ffmpeg), "ffprobe.exe");
                if (File.Exists(fp)) Ffprobe = fp;
            }

            Rembg = FindInPath("rembg.exe");
            if (string.IsNullOrEmpty(Rembg))
            {
                string pyRoot = Path.Combine(localApp, @"Programs\Python");
                Rembg = FindGlob(pyRoot, "Python3*", @"Scripts\rembg.exe");
            }

            LibreOffice = FindLibreOffice();
            Pdftoppm = FindInPath("pdftoppm.exe");

            Ghostscript = FindInPath("gswin64c.exe");
            if (string.IsNullOrEmpty(Ghostscript)) Ghostscript = FindInPath("gswin32c.exe");
            if (string.IsNullOrEmpty(Ghostscript))
                Ghostscript = FindDeep(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "gs"), "*", "gswin64c.exe");
            if (string.IsNullOrEmpty(Ghostscript))
                Ghostscript = FindDeep(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "gs"), "*", "gswin32c.exe");

            Qpdf = FirstExisting(
                Path.Combine(localTools, @"qpdf\qpdf.exe"),
                Path.Combine(appDataTools, @"qpdf\qpdf.exe"),
                Path.Combine(localTools, "qpdf.exe")
            );
            if (string.IsNullOrEmpty(Qpdf)) Qpdf = FindInPath("qpdf.exe");
            if (string.IsNullOrEmpty(Qpdf))
                Qpdf = FindDeep(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "qpdf*", "qpdf.exe");

            YtDlp = FirstExisting(
                Path.Combine(localTools, @"yt-dlp\yt-dlp.exe"),
                Path.Combine(appDataTools, @"yt-dlp\yt-dlp.exe"),
                Path.Combine(localTools, "yt-dlp.exe"),
                Path.Combine(appDataTools, "yt-dlp.exe")
            );
            if (string.IsNullOrEmpty(YtDlp)) YtDlp = FindInPath("yt-dlp.exe");
            if (string.IsNullOrEmpty(YtDlp))
            {
                string link = Path.Combine(localApp, @"Microsoft\WinGet\Links\yt-dlp.exe");
                if (File.Exists(link)) YtDlp = link;
            }
        }

        private static string FirstExisting(params string[] paths)
        {
            foreach (string p in paths)
            {
                try { if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p; } catch { }
            }
            return null;
        }

        public static string GetDownloadsCevirgecDir()
        {
            return Path.Combine(NativeMethods.GetKnownDownloadsPath(), "Cevirgec");
        }

        public static string FindLibreOffice()
        {
            string s = FindInPath("soffice.exe");
            if (!string.IsNullOrEmpty(s)) return s;
            string[] candidates = new string[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"LibreOffice\program\soffice.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"LibreOffice\program\soffice.exe")
            };
            foreach (string c in candidates)
                if (File.Exists(c)) return c;
            return null;
        }

        public static string FindInPath(string exeName)
        {
            try
            {
                string pathEnv = Environment.GetEnvironmentVariable("PATH");
                if (string.IsNullOrEmpty(pathEnv)) return null;
                foreach (string dir in pathEnv.Split(Path.PathSeparator))
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    try
                    {
                        string full = Path.Combine(dir.Trim(), exeName);
                        if (File.Exists(full)) return full;
                    }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        private static string FindGlob(string root, string dirPattern, string relativeFile)
        {
            try
            {
                if (!Directory.Exists(root)) return null;
                foreach (string d in Directory.GetDirectories(root, dirPattern))
                {
                    string f = Path.Combine(d, relativeFile);
                    if (File.Exists(f)) return f;
                }
            }
            catch { }
            return null;
        }

        private static string FindDeep(string root, string dirPattern, string fileName)
        {
            try
            {
                if (!Directory.Exists(root)) return null;
                foreach (string d in Directory.GetDirectories(root, dirPattern))
                {
                    try
                    {
                        string[] found = Directory.GetFiles(d, fileName, SearchOption.AllDirectories);
                        if (found.Length > 0) return found[0];
                    }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        public static string QuoteArg(string arg)
        {
            if (arg == null) return "\"\"";
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            int backslashes = 0;
            for (int i = 0; i < arg.Length; i++)
            {
                char c = arg[i];
                if (c == '\\') backslashes++;
                else if (c == '"')
                {
                    sb.Append('\\', backslashes * 2 + 1);
                    sb.Append('"');
                    backslashes = 0;
                }
                else
                {
                    if (backslashes > 0) { sb.Append('\\', backslashes); backslashes = 0; }
                    sb.Append(c);
                }
            }
            if (backslashes > 0) sb.Append('\\', backslashes * 2);
            sb.Append('"');
            return sb.ToString();
        }

        public static string EscapeMagickOutPath(string path)
        {
            return path == null ? "" : path.Replace("%", "%%");
        }

        public static string UniquePath(string dir, string baseName, string ext, HashSet<string> reserved)
        {
            string p = Path.Combine(dir, baseName + "." + ext);
            int n = 1;
            while (File.Exists(p) || (reserved != null && reserved.Contains(p)))
            {
                p = Path.Combine(dir, string.Format("{0} ({1}).{2}", baseName, n, ext));
                n++;
            }
            if (reserved != null) reserved.Add(p);
            return p;
        }

        public static string NaturalSortKey(string path)
        {
            string name = Path.GetFileName(path).ToLowerInvariant();
            return Regex.Replace(name, @"\d+", delegate(Match m) { return m.Value.PadLeft(20, '0'); });
        }

        public static DateTime CaptureTime(string path)
        {
            string ext = Path.GetExtension(path);
            if (string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".jfif", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".tif", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".tiff", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using (FileStream fs = File.OpenRead(path))
                    using (Image img = Image.FromStream(fs, false, false))
                    {
                        System.Drawing.Imaging.PropertyItem prop = img.GetPropertyItem(36867);
                        if (prop != null && prop.Value != null)
                        {
                            string raw = Encoding.ASCII.GetString(prop.Value).Trim('\0');
                            DateTime dt;
                            if (DateTime.TryParseExact(raw, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                                return dt;
                        }
                    }
                }
                catch { }
            }
            try { return File.GetLastWriteTime(path); }
            catch { return DateTime.MaxValue; }
        }

        public static Size GetImageDimensionsFast(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return Size.Empty;
            try
            {
                // Piksel verisini RAM'e acmadan yalnizca gorsel basligindan boyut oku (<50 KB RAM)
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image img = Image.FromStream(fs, false, false))
                {
                    int w = img.Width;
                    int h = img.Height;
                    try
                    {
                        int[] ids = img.PropertyIdList;
                        if (ids != null && Array.IndexOf(ids, 0x0112) >= 0)
                        {
                            System.Drawing.Imaging.PropertyItem p = img.GetPropertyItem(0x0112);
                            if (p != null && p.Value != null && p.Value.Length >= 2)
                            {
                                int orient = BitConverter.ToUInt16(p.Value, 0);
                                if (orient >= 5 && orient <= 8) { int t = w; w = h; h = t; }
                            }
                        }
                    }
                    catch { }
                    if (w > 0 && h > 0) return new Size(w, h);
                }
            }
            catch { }
            try
            {
                using (Bitmap bmp = LoadBitmapNoLock(path))
                    return new Size(bmp.Width, bmp.Height);
            }
            catch { return Size.Empty; }
        }

        public static Bitmap LoadBitmapNoLock(string path)
        {
            bool dummyFallback;
            return LoadBitmapNoLock(path, out dummyFallback);
        }

        public static Bitmap LoadBitmapNoLock(string path, out bool usedMagickFallback)
        {
            usedMagickFallback = false;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                throw new FileNotFoundException("Görsel dosyası bulunamadı.", path);

            FileInfo fi = new FileInfo(path);
            if (fi.Length <= 0)
                throw new Exception("Görsel dosyası boş.");
            if (fi.Length > 262144000L) // 250 MB OOM korumasi
                throw new Exception("Görsel dosyası çok büyük (en fazla 250 MB).");

            byte[] bytes = File.ReadAllBytes(path);
            if (bytes == null || bytes.Length == 0)
                throw new Exception("Görsel dosyası boş.");

            // ICO dosyasindan en yuksek cozunurluklu kareyi (256x256 PNG dahil) dogrudan cikar
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            if (ext == ".ico" && bytes.Length >= 22 && bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 1 && bytes[3] == 0)
            {
                try
                {
                    int count = BitConverter.ToUInt16(bytes, 4);
                    int bestSize = -1, bestOff = 0, bestLen = 0;
                    for (int i = 0; i < count; i++)
                    {
                        int off = 6 + i * 16;
                        if (off + 16 > bytes.Length) break;
                        int iw = bytes[off] == 0 ? 256 : bytes[off];
                        int ih = bytes[off + 1] == 0 ? 256 : bytes[off + 1];
                        int len = (int)BitConverter.ToUInt32(bytes, off + 8);
                        int imgOff = (int)BitConverter.ToUInt32(bytes, off + 12);
                        int area = iw * ih;
                        if (area > bestSize && imgOff > 0 && len > 0 && imgOff + len <= bytes.Length)
                        {
                            bestSize = area;
                            bestOff = imgOff;
                            bestLen = len;
                        }
                    }
                    if (bestLen > 8 && bytes[bestOff] == 0x89 && bytes[bestOff + 1] == 0x50)
                    {
                        using (MemoryStream pms = new MemoryStream(bytes, bestOff, bestLen, false))
                        using (Image pImg = Image.FromStream(pms, false, false))
                        {
                            return CloneToArgb32(pImg);
                        }
                    }
                    using (MemoryStream ims = new MemoryStream(bytes))
                    using (Icon ico = new Icon(ims, 256, 256))
                    using (Bitmap ib = ico.ToBitmap())
                    {
                        return CloneToArgb32(ib);
                    }
                }
                catch { }
            }

            Exception gdiError = null;
            try
            {
                using (MemoryStream ms = new MemoryStream(bytes, false))
                using (Image tmp = Image.FromStream(ms, false, false))
                {
                    if (tmp.Width <= 0 || tmp.Height <= 0)
                        throw new Exception("Görsel boyutları geçersiz.");
                    Bitmap clean = CloneToArgb32(tmp);
                    try { ApplyExifOrientation(tmp, clean); } catch { }
                    return clean;
                }
            }
            catch (Exception ex)
            {
                gdiError = ex;
            }

            // GDI+ desteklemiyorsa (WEBP, HEIC, AVIF, CMYK JPG, JXL, yanlis uzantili dosya, bozuk EXIF/ICC vb.) ImageMagick ile coz
            if (string.IsNullOrEmpty(Magick))
            {
                try { Discover(); } catch { }
            }
            if (!string.IsNullOrEmpty(Magick) && File.Exists(Magick))
            {
                string tempPng = Path.Combine(Path.GetTempPath(), "cevirgec_imgload_" + Guid.NewGuid().ToString("N") + ".png");
                try
                {
                    string magickErr = "";
                    // PNG32 + sRGB + auto-orient: WEBP/HEIC/AVIF/CMYK/16-bit dahil tum bicimleri guvenle cozer
                    string args = string.Format("{0} -background none {1} -auto-orient -colorspace sRGB -alpha set {2}",
                        MagickLimits(),
                        QuoteArg(path + "[0]"),
                        QuoteArg("PNG32:" + EscapeMagickOutPath(tempPng)));
                    int rc = RunMagickSimple(args, 45000, out magickErr);
                    if (rc != 0 || !File.Exists(tempPng) || new FileInfo(tempPng).Length == 0)
                    {
                        // Bazi cok ozel PNG/alpha dosyalarinda -alpha set olmadan tekrar dene
                        try { if (File.Exists(tempPng)) File.Delete(tempPng); } catch { }
                        string args2 = string.Format("{0} {1} -auto-orient -colorspace sRGB {2}",
                            MagickLimits(),
                            QuoteArg(path + "[0]"),
                            QuoteArg("PNG32:" + EscapeMagickOutPath(tempPng)));
                        rc = RunMagickSimple(args2, 45000, out magickErr);
                    }
                    if (rc == 0 && File.Exists(tempPng) && new FileInfo(tempPng).Length > 0)
                    {
                        byte[] pngBytes = File.ReadAllBytes(tempPng);
                        using (MemoryStream pms = new MemoryStream(pngBytes, false))
                        using (Image pImg = Image.FromStream(pms, false, false))
                        {
                            usedMagickFallback = true;
                            return CloneToArgb32(pImg);
                        }
                    }
                    throw new Exception(string.Format("Görsel biçimi okunamadı ({0}): {1}",
                        string.IsNullOrEmpty(ext) ? "bilinmiyor" : ext.TrimStart('.').ToUpperInvariant(),
                        string.IsNullOrWhiteSpace(magickErr) ? gdiError.Message : magickErr.Trim()));
                }
                finally
                {
                    try { if (File.Exists(tempPng)) File.Delete(tempPng); } catch { }
                }
            }

            throw new Exception(string.Format("Bu görsel biçimi ({0}) doğrudan açılamadı: {1}",
                string.IsNullOrEmpty(ext) ? "bilinmiyor" : ext.TrimStart('.').ToUpperInvariant(),
                gdiError != null ? gdiError.Message : "Bilinmeyen hata"));
        }

        private static int RunMagickSimple(string args, int timeoutMs, out string stdErr)
        {
            stdErr = "";
            if (string.IsNullOrEmpty(Magick)) return -1;
            System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = Magick,
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8
            };
            using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
            {
                string errBuf = "";
                try
                {
                    System.Threading.Tasks.Task<string> outT = p.StandardOutput.ReadToEndAsync();
                    System.Threading.Tasks.Task<string> errT = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        stdErr = "Zaman aşımı.";
                        return -1;
                    }
                    try { errT.Wait(1000); if (errT.IsCompleted) errBuf = errT.Result ?? ""; } catch { }
                    try { outT.Wait(500); } catch { }
                    stdErr = errBuf;
                    return p.ExitCode;
                }
                catch (Exception ex)
                {
                    stdErr = ex.Message;
                    return -1;
                }
            }
        }

        private static Bitmap CloneToArgb32(Image src)
        {
            int w = Math.Max(1, src.Width);
            int h = Math.Max(1, src.Height);
            // Asiri buyuk cozunurlukte GDI+ bellek hatasi vermemesi icin guvenli tavan (12000 px)
            const int maxSide = 12000;
            if (w > maxSide || h > maxSide)
            {
                double scale = Math.Min((double)maxSide / w, (double)maxSide / h);
                w = Math.Max(1, (int)Math.Round(w * scale));
                h = Math.Max(1, (int)Math.Round(h * scale));
            }
            Bitmap dst = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel);
            }
            return dst;
        }

        private static void ApplyExifOrientation(Image src, Bitmap dst)
        {
            const int exifOrientId = 0x0112;
            int[] ids = src.PropertyIdList;
            if (ids == null || Array.IndexOf(ids, exifOrientId) < 0) return;
            System.Drawing.Imaging.PropertyItem prop = src.GetPropertyItem(exifOrientId);
            if (prop == null || prop.Value == null || prop.Value.Length < 2) return;
            int orient = BitConverter.ToUInt16(prop.Value, 0);
            switch (orient)
            {
                case 2: dst.RotateFlip(RotateFlipType.RotateNoneFlipX); break;
                case 3: dst.RotateFlip(RotateFlipType.Rotate180FlipNone); break;
                case 4: dst.RotateFlip(RotateFlipType.Rotate180FlipX); break;
                case 5: dst.RotateFlip(RotateFlipType.Rotate90FlipX); break;
                case 6: dst.RotateFlip(RotateFlipType.Rotate90FlipNone); break;
                case 7: dst.RotateFlip(RotateFlipType.Rotate270FlipX); break;
                case 8: dst.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
            }
        }

        public static Bitmap LoadAssetBitmap(string fileName)
        {
            try
            {
                string diskPath = Path.Combine(AppDir, fileName);
                if (File.Exists(diskPath)) return LoadBitmapNoLock(diskPath);
            }
            catch { }
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream(fileName))
                {
                    if (s != null)
                    {
                        using (Image tmp = Image.FromStream(s))
                            return new Bitmap(tmp);
                    }
                }
            }
            catch { }
            return null;
        }

        public static Icon LoadAppIcon()
        {
            try
            {
                string diskPath = Path.Combine(AppDir, "logo.ico");
                if (File.Exists(diskPath)) return new Icon(diskPath);
            }
            catch { }
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("logo.ico"))
                {
                    if (s != null) return new Icon(s);
                }
            }
            catch { }
            return null;
        }

        public static string FormatDuration(double sec)
        {
            if (sec < 60.0) return "1 dakikadan az";
            return string.Format("yaklaşık {0} dk", (int)Math.Ceiling(sec / 60.0));
        }

        public static string FormatTimestamp(double sec)
        {
            if (sec < 0 || double.IsNaN(sec) || double.IsInfinity(sec)) sec = 0;
            TimeSpan ts = TimeSpan.FromSeconds(sec);
            if (ts.TotalHours >= 1.0)
                return string.Format("{0:D2}:{1:D2}:{2:D2}", (int)Math.Floor(ts.TotalHours), ts.Minutes, ts.Seconds);
            return string.Format("{0:D2}:{1:D2}.{2}", ts.Minutes, ts.Seconds, (int)Math.Floor(ts.Milliseconds / 100.0));
        }

        public static string FormatFileSize(long bytes)
        {
            if (bytes >= 1073741824L)
                return string.Format(CultureInfo.CurrentCulture, "{0:0.0} GB", bytes / 1073741824.0);
            if (bytes >= 1048576L)
                return string.Format(CultureInfo.CurrentCulture, "{0:0.0} MB", bytes / 1048576.0);
            long kb = Math.Max(1L, (long)Math.Round(bytes / 1024.0));
            return string.Format(CultureInfo.CurrentCulture, "{0:N0} KB", kb);
        }

        public static string FormatMediaDuration(double sec)
        {
            if (sec <= 0 || double.IsNaN(sec) || double.IsInfinity(sec)) return "";
            TimeSpan ts = TimeSpan.FromSeconds(sec);
            if (ts.TotalHours >= 1.0)
                return string.Format("{0}:{1:D2}:{2:D2}", (int)Math.Floor(ts.TotalHours), ts.Minutes, ts.Seconds);
            return string.Format("{0:D2}:{1:D2}", ts.Minutes, ts.Seconds);
        }

        public static string ColorToHex(Color c)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }

        // ==================== GÜVENLİK YARDIMCILARI ====================

        public static void EnableSecureTls()
        {
            try
            {
                System.Net.SecurityProtocolType proto = System.Net.SecurityProtocolType.Tls12;
                try { proto |= (System.Net.SecurityProtocolType)12288; } catch { } // TLS 1.3
                System.Net.ServicePointManager.SecurityProtocol = proto;
            }
            catch { }
        }

        private static bool IsPrivateOrReservedIp(System.Net.IPAddress ip)
        {
            if (ip == null) return true;
            if (System.Net.IPAddress.IsLoopback(ip)) return true;
            if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || ip.IsIPv6Teredo) return true;
            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();

            byte[] b = ip.GetAddressBytes();
            if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && b.Length == 4)
            {
                if (b[0] == 0) return true;                                     // 0.0.0.0/8
                if (b[0] == 10) return true;                                    // 10.0.0.0/8
                if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) return true;      // 100.64.0.0/10 (CGNAT)
                if (b[0] == 127) return true;                                   // 127.0.0.0/8
                if (b[0] == 169 && b[1] == 254) return true;                    // 169.254.0.0/16 (Link-local / Cloud metadata)
                if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;       // 172.16.0.0/12
                if (b[0] == 192 && b[1] == 0 && b[2] == 0) return true;         // 192.0.0.0/24
                if (b[0] == 192 && b[1] == 168) return true;                    // 192.168.0.0/16
                if (b[0] == 198 && (b[1] == 18 || b[1] == 19)) return true;     // 198.18.0.0/15
                if (b[0] >= 224) return true;                                   // Multicast & Reserved
                return false;
            }
            if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 && b.Length == 16)
            {
                if ((b[0] & 0xFE) == 0xFC) return true;                         // fc00::/7 Unique Local
                if (b[0] == 0xFE && (b[1] & 0xC0) == 0x80) return true;         // fe80::/10 Link-Local
                if (b[0] == 0xFF) return true;                                  // ff00::/8 Multicast
                bool allZero = true;
                for (int i = 0; i < 15; i++) if (b[i] != 0) { allZero = false; break; }
                if (allZero && (b[15] == 0 || b[15] == 1)) return true;         // :: and ::1
                return false;
            }
            return true;
        }

        public static bool IsSafePublicUrl(string addr)
        {
            if (string.IsNullOrWhiteSpace(addr) || addr.Length > 2048) return false;
            Uri uri;
            if (!Uri.TryCreate(addr.Trim(), UriKind.Absolute, out uri)) return false;
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;
            if (!string.IsNullOrEmpty(uri.UserInfo)) return false;
            if (uri.IsLoopback || string.IsNullOrWhiteSpace(uri.Host)) return false;
            if (uri.Port != 80 && uri.Port != 443) return false;
            try
            {
                System.Net.IPAddress[] addrs = System.Net.Dns.GetHostAddresses(uri.Host);
                if (addrs == null || addrs.Length == 0) return false;
                foreach (System.Net.IPAddress ip in addrs)
                {
                    if (IsPrivateOrReservedIp(ip)) return false;
                }
            }
            catch { return false; }
            return true;
        }

        public static bool IsValidYouTubeUrl(string rawUrl)
        {
            if (string.IsNullOrWhiteSpace(rawUrl) || rawUrl.Length > 512) return false;
            string s = rawUrl.Trim();
            if (s.StartsWith("-")) return false;
            for (int i = 0; i < s.Length; i++)
            {
                if (char.IsControl(s[i]) || char.IsWhiteSpace(s[i])) return false;
            }
            Uri uri;
            if (!Uri.TryCreate(s, UriKind.Absolute, out uri)) return false;
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;
            if (!string.IsNullOrEmpty(uri.UserInfo)) return false;
            if (uri.Port != 80 && uri.Port != 443) return false;
            string host = (uri.Host ?? "").ToLowerInvariant();
            return host == "youtube.com" || host == "www.youtube.com" || host == "m.youtube.com"
                || host == "music.youtube.com" || host == "youtu.be" || host == "www.youtu.be"
                || host == "youtube-nocookie.com" || host == "www.youtube-nocookie.com";
        }

        public static System.Xml.XmlDocument SafeLoadXml(Stream stream, bool preserveWhitespace)
        {
            System.Xml.XmlReaderSettings rs = new System.Xml.XmlReaderSettings();
            rs.DtdProcessing = System.Xml.DtdProcessing.Prohibit;
            rs.XmlResolver = null;
            rs.MaxCharactersFromEntities = 1024;
            rs.MaxCharactersInDocument = 32 * 1024 * 1024;
            System.Xml.XmlDocument doc = new System.Xml.XmlDocument();
            doc.XmlResolver = null;
            doc.PreserveWhitespace = preserveWhitespace;
            using (System.Xml.XmlReader xr = System.Xml.XmlReader.Create(stream, rs))
                doc.Load(xr);
            return doc;
        }

        public static bool IsPathInsideDirectory(string filePath, string rootDir)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(rootDir)) return false;
                string fullFile = Path.GetFullPath(filePath);
                string fullRoot = Path.GetFullPath(rootDir);
                if (!fullRoot.EndsWith(Path.DirectorySeparatorChar.ToString()))
                    fullRoot += Path.DirectorySeparatorChar;
                return fullFile.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        public static void OpenExplorerSelect(string filePath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(filePath)) return;
                string full = Path.GetFullPath(filePath);
                if (full.IndexOf('"') >= 0 || full.IndexOf('\r') >= 0 || full.IndexOf('\n') >= 0) return;
                if (!File.Exists(full) && !Directory.Exists(full)) return;
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo();
                psi.FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                psi.Arguments = File.Exists(full) ? ("/select,\"" + full + "\"") : ("\"" + full + "\"");
                psi.UseShellExecute = false;
                System.Diagnostics.Process.Start(psi);
            }
            catch { }
        }
    }

    internal sealed class UpdateCheckResult
    {
        public bool Success;
        public bool HasUpdate;
        public bool NoReleasesYet;
        public string CurrentVersion;
        public string LatestVersion;
        public string ReleaseTitle;
        public string ReleaseNotes;
        public string DownloadUrl;
        public string ReleasePageUrl;
        public string ErrorMessage;
    }

    internal static class AppUpdater
    {
        public const string RepoOwner = "Halooii";
        public const string RepoName = "Cevirgec";
        public const string LatestReleaseApiUrl = "https://api.github.com/repos/Halooii/Cevirgec/releases/latest";
        public const string ReleasesPageUrl = "https://github.com/Halooii/Cevirgec/releases";

        public static string CachedReleaseNotesPath(string versionText)
        {
            string safeVer = System.Text.RegularExpressions.Regex.Replace(versionText ?? "", @"[^0-9A-Za-z._-]", "");
            if (string.IsNullOrWhiteSpace(safeVer)) safeVer = GetCurrentVersionText();
            return Path.Combine(AppSettings.AppDataDir, "guncelleme_notlari_" + safeVer + ".txt");
        }

        public static void SaveCachedReleaseNotes(string versionText, string notes)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(notes)) return;
                Directory.CreateDirectory(AppSettings.AppDataDir);
                File.WriteAllText(CachedReleaseNotesPath(versionText), notes.Trim(), new UTF8Encoding(false));
            }
            catch { }
        }

        public static string GetNotesForCurrentVersion()
        {
            string cur = GetCurrentVersionText();
            try
            {
                string cached = CachedReleaseNotesPath(cur);
                if (File.Exists(cached))
                {
                    string txt = File.ReadAllText(cached, Encoding.UTF8).Trim();
                    if (!string.IsNullOrWhiteSpace(txt)) return txt;
                }
            }
            catch { }

            if (L.IsEn)
            {
                return
                    "=== What's New in v3.6.0 ===\r\n" +
                    "• Editable PDF (Windows Built-in OCR): Turn images and scanned PDFs into selectable, Ctrl+F searchable PDFs with full Turkish & English character support — zero extra downloads.\r\n" +
                    "• PDF → Word (DOCX): Convert PDFs (and images via OCR) into editable Word documents.\r\n" +
                    "• Compress PDF & Encrypt/Unlock PDF (AES-256): Reduce PDF file sizes offline (Balanced / Max / Lossless) and protect or unlock PDFs with AES-256.\r\n" +
                    "• Copy Text (OCR): Extract text from images or PDFs straight to your clipboard (Ctrl+V).\r\n" +
                    "• Smarter Page Cropping: Default mode removes entered pages (e.g. 1-6 removed, 7, 8… kept) with one-click mode toggle and smooth comma entry.\r\n" +
                    "• Clean Wheel Defaults: Editable PDF replaces Single PDF on the default wheel; optional tools can be added anytime in Settings → Wheel Features.\r\n" +
                    "• First-Launch Theme Picker & Welcome Guide: Choose from 7 themes or continue with default; the guide adapts to your active theme.\r\n" +
                    "• Windows 10 & 11 Stability + Security Hardening: Crisp DPI GDI scaling, instant dark/light title bar refresh, and hardened qpdf password handling.\r\n\r\n" +
                    "=== Previous Updates (v3.5.x) ===\r\n" +
                    "• One-click in-app automatic updates with silent install & auto-relaunch.\r\n" +
                    "• Balloon right-click toggle for 'PPTX → Images: With background'.\r\n" +
                    "• Editable PowerPoint themes on generated PPTX files and Full HD slide export.";
            }

            return
                "=== v3.6.0 Yenilikleri ===\r\n" +
                "• Düzenlenebilir PDF (Windows Yerleşik OCR): Görsellerden ve taranmış PDF'lerden sıfır ek indirmeyle Türkçe tam destekli, metinleri seçilebilir ve Ctrl+F ile aranabilir PDF üretir.\r\n" +
                "• PDF → Düzenlenebilir Word (DOCX): PDF ve görselleri Word, LibreOffice veya Windows OCR ile düzenlenebilir .docx belgesine çevirir.\r\n" +
                "• PDF Küçült & PDF Şifrele (AES-256): Çevrimdışı PDF boyut küçültme (Dengeli / Maksimum / Kayıpsız) ve AES-256 parola koyma / kaldırma.\r\n" +
                "• Metni Kopyala (OCR): Görsel veya PDF içindeki yazıyı tek tıkla panoya (Ctrl+V) kopyalar ve .TXT olarak kaydeder.\r\n" +
                "• Sayfa Kırpma İyileştirmesi: Varsayılan olarak yazılan sayfaları (örn. 1-6) çıkarıp kalanları (7, 8…) kaydeder; virgüllü giriş hatası giderildi.\r\n" +
                "• Sade Çark Varsayılanları: Çarkta Tek PDF yerine Düzenlenebilir PDF yer alır; Tek PDF, DOCX, PDF küçült, PDF şifrele ve Metni kopyala Ayarlar → Çark Özellikleri'nden eklenebilir.\r\n" +
                "• İlk Kurulum Tema Seçimi & Tema Uyumlu Rehber: İlk girişte 7 hazır temadan birini seçebilir veya Varsayılanla Devam Et diyebilirsiniz; rehber aktif temaya otomatik uyar.\r\n" +
                "• Windows 10 & 11 Kararlılık ve Güvenlik: Net DPI/GDI ölçekleme, canlı koyu/açık başlık çubuğu yenilemesi ve sertleştirilmiş PDF şifre güvenliği.\r\n\r\n" +
                "=== Önceki Sürümler (v3.5.x) ===\r\n" +
                "• Uygulama içinden tek tıkla otomatik güncelleme indirici.\r\n" +
                "• Balon sağ tık menüsünde 'Sunum → Görsel: Arka planla al' tek tık geçişi.\r\n" +
                "• PowerPoint arka plan temalarının serbestçe değiştirilmesi ve Full HD slayt aktarımı.";
        }

        public static Version GetCurrentVersion()
        {
            try
            {
                Version v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
                if (v != null) return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            }
            catch { }
            return new Version(3, 5, 0);
        }

        public static string GetCurrentVersionText()
        {
            Version v = GetCurrentVersion();
            return string.Format("{0}.{1}.{2}", v.Major, v.Minor, v.Build);
        }

        public static Version ParseVersionTag(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return null;
            string s = tag.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int dash = s.IndexOf('-');
            if (dash > 0) s = s.Substring(0, dash);
            string[] parts = s.Split('.');
            int maj = 0, min = 0, pat = 0;
            if (parts.Length >= 1 && !int.TryParse(parts[0], out maj)) return null;
            if (parts.Length >= 2) int.TryParse(parts[1], out min);
            if (parts.Length >= 3) int.TryParse(parts[2], out pat);
            return new Version(Math.Max(0, maj), Math.Max(0, min), Math.Max(0, pat));
        }

        public static bool IsSafeReleaseUrl(string rawUrl)
        {
            if (string.IsNullOrWhiteSpace(rawUrl)) return false;
            Uri u;
            if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out u)) return false;
            if (!string.Equals(u.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
            string host = (u.Host ?? "").ToLowerInvariant();
            if (host != "github.com" && host != "www.github.com") return false;
            string path = (u.AbsolutePath ?? "").ToLowerInvariant();
            return path.StartsWith("/halooii/cevirgec/", StringComparison.Ordinal);
        }

        public static bool IsSafeGitHubDownloadHost(string rawUrl)
        {
            if (string.IsNullOrWhiteSpace(rawUrl)) return false;
            Uri u;
            if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out u)) return false;
            if (!string.Equals(u.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
            string host = (u.Host ?? "").ToLowerInvariant();
            if (host == "github.com" || host == "www.github.com")
                return (u.AbsolutePath ?? "").ToLowerInvariant().StartsWith("/halooii/cevirgec/", StringComparison.Ordinal);
            return host == "objects.githubusercontent.com" ||
                   host == "release-assets.githubusercontent.com" ||
                   host == "github-releases.githubusercontent.com";
        }

        public static string DownloadUpdateSync(
            string initialUrl,
            string versionTag,
            Action<int, long, long> onProgress,
            Func<bool> isCancelled)
        {
            if (!IsSafeReleaseUrl(initialUrl))
                throw new Exception("Yalnızca resmi Halooii/Cevirgec güncelleme bağlantısına izin verilir.");

            AppTools.EnableSecureTls();
            string curUrl = initialUrl.Trim();
            System.Net.HttpWebResponse finalResp = null;

            try
            {
                for (int hop = 0; hop < 6; hop++)
                {
                    if (isCancelled != null && isCancelled()) throw new OperationCanceledException();
                    if (!IsSafeGitHubDownloadHost(curUrl))
                        throw new Exception("Güvenilmeyen yönlendirme adresi engellendi.");

                    System.Net.HttpWebRequest req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(curUrl);
                    req.Method = "GET";
                    req.Timeout = 20000;
                    req.ReadWriteTimeout = 30000;
                    req.AllowAutoRedirect = false;
                    req.UserAgent = "Cevirgec/" + GetCurrentVersionText();

                    System.Net.HttpWebResponse resp = (System.Net.HttpWebResponse)req.GetResponse();
                    int code = (int)resp.StatusCode;
                    if (code >= 300 && code < 400)
                    {
                        string loc = resp.Headers["Location"];
                        resp.Close();
                        if (string.IsNullOrWhiteSpace(loc)) throw new Exception("Geçersiz yönlendirme yanıtı.");
                        Uri nextUri;
                        if (!Uri.TryCreate(new Uri(curUrl), loc, out nextUri))
                            throw new Exception("Geçersiz yönlendirme bağlantısı.");
                        curUrl = nextUri.AbsoluteUri;
                        continue;
                    }
                    if (code != 200)
                    {
                        resp.Close();
                        throw new Exception("İndirme sunucusu hata döndürdü: HTTP " + code);
                    }
                    finalResp = resp;
                    break;
                }

                if (finalResp == null)
                    throw new Exception("Çok fazla yönlendirme nedeniyle indirme durduruldu.");

                const long maxAllowedBytes = 200L * 1024L * 1024L;
                long totalLen = finalResp.ContentLength;
                if (totalLen > maxAllowedBytes)
                    throw new Exception("Güncelleme dosyası beklenen boyut sınırını (200 MB) aşıyor.");

                string safeTag = System.Text.RegularExpressions.Regex.Replace(versionTag ?? "yeni", @"[^0-9A-Za-z._-]", "");
                if (string.IsNullOrWhiteSpace(safeTag)) safeTag = "yeni";
                string targetFile = Path.Combine(Path.GetTempPath(), "Cevirgec-Guncelleme-" + safeTag + ".exe");
                string partFile = targetFile + ".part";
                if (File.Exists(partFile)) { try { File.Delete(partFile); } catch { } }

                long downloaded = 0;
                byte[] header = new byte[2];
                int headerRead = 0;

                using (Stream rs = finalResp.GetResponseStream())
                using (FileStream fs = new FileStream(partFile, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] buf = new byte[65536];
                    int read;
                    int lastPct = -1;
                    while ((read = rs.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (isCancelled != null && isCancelled())
                            throw new OperationCanceledException();

                        if (headerRead < 2)
                        {
                            int take = Math.Min(2 - headerRead, read);
                            Array.Copy(buf, 0, header, headerRead, take);
                            headerRead += take;
                        }

                        downloaded += read;
                        if (downloaded > maxAllowedBytes)
                            throw new Exception("Güncelleme dosyası boyut sınırını (200 MB) aşıyor.");

                        fs.Write(buf, 0, read);

                        if (onProgress != null)
                        {
                            int pct = (totalLen > 0) ? (int)Math.Min(100, (downloaded * 100L) / totalLen) : 0;
                            if (pct != lastPct || totalLen <= 0)
                            {
                                lastPct = pct;
                                onProgress(pct, downloaded, totalLen);
                            }
                        }
                    }
                }

                if (downloaded < 200L * 1024L || headerRead < 2 || header[0] != (byte)'M' || header[1] != (byte)'Z')
                {
                    try { File.Delete(partFile); } catch { }
                    throw new Exception("İndirilen dosya geçerli bir Windows kurulum paketi değil.");
                }

                if (File.Exists(targetFile)) { try { File.Delete(targetFile); } catch { } }
                File.Move(partFile, targetFile);
                return targetFile;
            }
            catch
            {
                try
                {
                    string safeTag = System.Text.RegularExpressions.Regex.Replace(versionTag ?? "yeni", @"[^0-9A-Za-z._-]", "");
                    if (string.IsNullOrWhiteSpace(safeTag)) safeTag = "yeni";
                    string partFile = Path.Combine(Path.GetTempPath(), "Cevirgec-Guncelleme-" + safeTag + ".exe.part");
                    if (File.Exists(partFile)) File.Delete(partFile);
                }
                catch { }
                throw;
            }
            finally
            {
                if (finalResp != null) { try { finalResp.Close(); } catch { } }
            }
        }

        public static UpdateCheckResult CheckSync()
        {
            UpdateCheckResult res = new UpdateCheckResult();
            Version cur = GetCurrentVersion();
            res.CurrentVersion = GetCurrentVersionText();
            res.ReleasePageUrl = ReleasesPageUrl;

            try
            {
                AppTools.EnableSecureTls();
                System.Net.HttpWebRequest req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(LatestReleaseApiUrl);
                req.Method = "GET";
                req.Timeout = 10000;
                req.ReadWriteTimeout = 10000;
                req.UserAgent = "Cevirgec/" + res.CurrentVersion;
                req.Accept = "application/vnd.github+json";

                string json;
                using (System.Net.HttpWebResponse resp = (System.Net.HttpWebResponse)req.GetResponse())
                using (Stream rs = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(rs, Encoding.UTF8))
                {
                    json = sr.ReadToEnd();
                }

                return ParseReleaseJson(json, cur);
            }
            catch (System.Net.WebException wex)
            {
                System.Net.HttpWebResponse hr = wex.Response as System.Net.HttpWebResponse;
                if (hr != null && (int)hr.StatusCode == 404)
                {
                    res.Success = true;
                    res.NoReleasesYet = true;
                    res.HasUpdate = false;
                    res.LatestVersion = res.CurrentVersion;
                    return res;
                }
                res.Success = false;
                res.ErrorMessage = wex.Message;
                return res;
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.ErrorMessage = ex.Message;
                return res;
            }
        }

        internal static UpdateCheckResult ParseReleaseJson(string json, Version cur)
        {
            UpdateCheckResult res = new UpdateCheckResult();
            if (cur == null) cur = GetCurrentVersion();
            res.CurrentVersion = string.Format("{0}.{1}.{2}", cur.Major, cur.Minor, Math.Max(0, cur.Build));
            res.ReleasePageUrl = ReleasesPageUrl;

            JavaScriptSerializer ser = new JavaScriptSerializer();
            Dictionary<string, object> obj = ser.Deserialize<Dictionary<string, object>>(json);
            if (obj == null) throw new Exception("Geçersiz sürüm yanıtı.");

            string tag = obj.ContainsKey("tag_name") && obj["tag_name"] != null ? obj["tag_name"].ToString() : "";
            string name = obj.ContainsKey("name") && obj["name"] != null ? obj["name"].ToString() : tag;
            string body = obj.ContainsKey("body") && obj["body"] != null ? obj["body"].ToString().Trim() : "";
            string htmlUrl = obj.ContainsKey("html_url") && obj["html_url"] != null ? obj["html_url"].ToString() : ReleasesPageUrl;

            if (body.Length > 520) body = body.Substring(0, 520).Trim() + "…";
            if (!IsSafeReleaseUrl(htmlUrl)) htmlUrl = ReleasesPageUrl;

            Version latest = ParseVersionTag(tag);
            if (latest == null) latest = ParseVersionTag(name);
            if (latest == null) throw new Exception("Sürüm numarası okunamadı.");

            string fastUpdateUrl = null;
            string fullSetupUrl = null;
            object assetsObj;
            if (obj.TryGetValue("assets", out assetsObj) && assetsObj is System.Collections.IList)
            {
                foreach (object item in (System.Collections.IList)assetsObj)
                {
                    Dictionary<string, object> asset = item as Dictionary<string, object>;
                    if (asset == null) continue;
                    string aname = asset.ContainsKey("name") && asset["name"] != null ? asset["name"].ToString() : "";
                    string aurl = asset.ContainsKey("browser_download_url") && asset["browser_download_url"] != null ? asset["browser_download_url"].ToString() : "";
                    if (!IsSafeReleaseUrl(aurl)) continue;
                    if (aname.IndexOf("Guncelleme", StringComparison.OrdinalIgnoreCase) >= 0 && aname.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        fastUpdateUrl = aurl;
                    else if (aname.IndexOf("Kurulum", StringComparison.OrdinalIgnoreCase) >= 0 && aname.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        fullSetupUrl = aurl;
                }
            }

            res.Success = true;
            res.LatestVersion = string.Format("{0}.{1}.{2}", latest.Major, latest.Minor, latest.Build);
            res.ReleaseTitle = string.IsNullOrWhiteSpace(name) ? ("v" + res.LatestVersion) : name;
            res.ReleaseNotes = body;
            res.ReleasePageUrl = htmlUrl;
            res.DownloadUrl = !string.IsNullOrEmpty(fastUpdateUrl) ? fastUpdateUrl : (!string.IsNullOrEmpty(fullSetupUrl) ? fullSetupUrl : htmlUrl);
            res.HasUpdate = (latest > cur);
            return res;
        }
    }
}
