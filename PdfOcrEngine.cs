using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Cevirgec
{
    internal sealed class OcrWordBox
    {
        public string Text;
        public double X;
        public double Y;
        public double Width;
        public double Height;
    }

    internal sealed class OcrPageResult
    {
        public int ImageWidth;
        public int ImageHeight;
        public string FullText = "";
        public List<OcrWordBox> Words = new List<OcrWordBox>();
    }

    /// <summary>
    /// Windows 10/11 yerlesik WinRT OCR motoru, aranabilir/duzenlenebilir PDF yazici,
    /// PDF -> DOCX (Word / LibreOffice / OCR), PDF sikistirma ve qpdf AES-256 sifreleme motoru.
    /// Ek yazilim indirmez, tamamen cevrimdisidir ve antivirüs uyumludur.
    /// </summary>
    internal static class PdfOcrEngine
    {
        private static bool? _winRtOcrAvailable;
        private static Type _ocrEngineType;
        private static Type _ocrResultType;
        private static Type _bmpDecoderType;
        private static Type _softBmpType;
        private static Type _bmpPixelFmtType;
        private static MethodInfo _asTaskGeneric;
        private static MethodInfo _asRandomAccessStream;

        public static bool IsWinRtOcrAvailable()
        {
            if (_winRtOcrAvailable.HasValue) return _winRtOcrAvailable.Value;
            try
            {
                Assembly winRtAsm = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
                _ocrEngineType = Type.GetType("Windows.Media.Ocr.OcrEngine, Windows.Media.Ocr, ContentType=WindowsRuntime", true);
                _ocrResultType = Type.GetType("Windows.Media.Ocr.OcrResult, Windows.Media.Ocr, ContentType=WindowsRuntime", true);
                _bmpDecoderType = Type.GetType("Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics.Imaging, ContentType=WindowsRuntime", true);
                _softBmpType = Type.GetType("Windows.Graphics.Imaging.SoftwareBitmap, Windows.Graphics.Imaging, ContentType=WindowsRuntime", true);
                _bmpPixelFmtType = Type.GetType("Windows.Graphics.Imaging.BitmapPixelFormat, Windows.Graphics.Imaging, ContentType=WindowsRuntime", false);

                Type sysExt = winRtAsm.GetType("System.WindowsRuntimeSystemExtensions", true);
                foreach (MethodInfo m in sysExt.GetMethods(BindingFlags.Public | BindingFlags.Static))
                {
                    if (m.Name != "AsTask") continue;
                    ParameterInfo[] ps = m.GetParameters();
                    if (ps.Length == 1 && ps[0].ParameterType.Name == "IAsyncOperation`1")
                    {
                        _asTaskGeneric = m;
                        break;
                    }
                }

                Type streamExt = winRtAsm.GetType("System.IO.WindowsRuntimeStreamExtensions", true);
                foreach (MethodInfo m in streamExt.GetMethods(BindingFlags.Public | BindingFlags.Static))
                {
                    ParameterInfo[] ps = m.GetParameters();
                    if (m.Name == "AsRandomAccessStream" && ps.Length == 1 && ps[0].ParameterType == typeof(Stream))
                    {
                        _asRandomAccessStream = m;
                        break;
                    }
                }

                object eng = CreateOcrEngineInstance();
                _winRtOcrAvailable = (eng != null && _asTaskGeneric != null && _asRandomAccessStream != null);
            }
            catch
            {
                _winRtOcrAvailable = false;
            }
            return _winRtOcrAvailable.Value;
        }

        private static object CreateOcrEngineInstance()
        {
            if (_ocrEngineType == null) return null;
            try
            {
                MethodInfo tryProf = _ocrEngineType.GetMethod("TryCreateFromUserProfileLanguages", BindingFlags.Public | BindingFlags.Static);
                if (tryProf != null)
                {
                    object eng = tryProf.Invoke(null, null);
                    if (eng != null) return eng;
                }
            }
            catch { }

            try
            {
                PropertyInfo availProp = _ocrEngineType.GetProperty("AvailableRecognizerLanguages", BindingFlags.Public | BindingFlags.Static);
                object langsObj = availProp != null ? availProp.GetValue(null, null) : null;
                System.Collections.IEnumerable langs = langsObj as System.Collections.IEnumerable;
                if (langs != null)
                {
                    object preferred = null;
                    object first = null;
                    foreach (object lang in langs)
                    {
                        if (first == null) first = lang;
                        string tag = Convert.ToString(lang.GetType().GetProperty("LanguageTag").GetValue(lang, null) ?? "").ToLowerInvariant();
                        if (tag.StartsWith("tr") || (preferred == null && tag.StartsWith("en")))
                            preferred = lang;
                    }
                    object chosen = preferred ?? first;
                    if (chosen != null)
                    {
                        MethodInfo tryLang = _ocrEngineType.GetMethod("TryCreateFromLanguage", BindingFlags.Public | BindingFlags.Static);
                        if (tryLang != null) return tryLang.Invoke(null, new object[] { chosen });
                    }
                }
            }
            catch { }
            return null;
        }

        private static object WaitWinRtOp(object asyncOp, Type resultType)
        {
            Task task = (Task)_asTaskGeneric.MakeGenericMethod(resultType).Invoke(null, new object[] { asyncOp });
            task.Wait();
            return task.GetType().GetProperty("Result").GetValue(task, null);
        }

        public static OcrPageResult RecognizeImageWords(string imagePath)
        {
            OcrPageResult result = new OcrPageResult();
            if (!IsWinRtOcrAvailable() || string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath))
                return result;

            string tempPng = null;
            string workPath = imagePath;
            try
            {
                string ext = (Path.GetExtension(imagePath) ?? "").ToLowerInvariant();
                bool nativeWic = (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".tif" || ext == ".tiff" || ext == ".gif");
                if (!nativeWic && !string.IsNullOrEmpty(AppTools.Magick))
                {
                    tempPng = Path.Combine(Path.GetTempPath(), "cevirgec_ocr_" + Guid.NewGuid().ToString("N") + ".png");
                    string err;
                    int rc = ConversionEngine.RunProcessSync(AppTools.Magick,
                        string.Format("{0} {1} -auto-orient -background white -alpha remove -alpha off {2}",
                            AppTools.MagickLimits(), AppTools.QuoteArg(imagePath + "[0]"), AppTools.QuoteArg(AppTools.EscapeMagickOutPath(tempPng))),
                        out err);
                    if (rc == 0 && File.Exists(tempPng)) workPath = tempPng;
                }

                object engine = CreateOcrEngineInstance();
                if (engine == null) return result;

                using (FileStream fs = File.OpenRead(workPath))
                {
                    object ras = _asRandomAccessStream.Invoke(null, new object[] { fs });
                    IDisposable rasDisp = ras as IDisposable;
                    IDisposable softDisp = null;
                    IDisposable convDisp = null;
                    try
                    {
                        MethodInfo createDec = null;
                        foreach (MethodInfo m in _bmpDecoderType.GetMethods(BindingFlags.Public | BindingFlags.Static))
                        {
                            if (m.Name == "CreateAsync" && m.GetParameters().Length == 1)
                            {
                                createDec = m;
                                break;
                            }
                        }
                        object dec = WaitWinRtOp(createDec.Invoke(null, new object[] { ras }), _bmpDecoderType);
                        uint pw = Convert.ToUInt32(_bmpDecoderType.GetProperty("PixelWidth").GetValue(dec, null));
                        uint ph = Convert.ToUInt32(_bmpDecoderType.GetProperty("PixelHeight").GetValue(dec, null));
                        result.ImageWidth = (int)pw;
                        result.ImageHeight = (int)ph;

                        MethodInfo getSoft = null;
                        foreach (MethodInfo m in _bmpDecoderType.GetMethods(BindingFlags.Public | BindingFlags.Instance))
                        {
                            if (m.Name == "GetSoftwareBitmapAsync" && m.GetParameters().Length == 0)
                            {
                                getSoft = m;
                                break;
                            }
                        }
                        object softBmp = WaitWinRtOp(getSoft.Invoke(dec, null), _softBmpType);
                        softDisp = softBmp as IDisposable;

                        // Bgra8 degilse donustur (OcrEngine Bgra8 / Gray8 ister)
                        object ocrBmp = softBmp;
                        try
                        {
                            if (_bmpPixelFmtType != null)
                            {
                                object curFmt = _softBmpType.GetProperty("BitmapPixelFormat").GetValue(softBmp, null);
                                object bgra8 = Enum.Parse(_bmpPixelFmtType, "Bgra8");
                                if (!Equals(curFmt, bgra8))
                                {
                                    MethodInfo convM = _softBmpType.GetMethod("Convert", new Type[] { _softBmpType, _bmpPixelFmtType });
                                    if (convM != null)
                                    {
                                        ocrBmp = convM.Invoke(null, new object[] { softBmp, bgra8 });
                                        convDisp = ocrBmp as IDisposable;
                                    }
                                }
                            }
                        }
                        catch { }

                        MethodInfo recMethod = _ocrEngineType.GetMethod("RecognizeAsync", BindingFlags.Public | BindingFlags.Instance);
                        object ocrRes = WaitWinRtOp(recMethod.Invoke(engine, new object[] { ocrBmp }), _ocrResultType);

                        StringBuilder fullText = new StringBuilder();
                        object linesObj = _ocrResultType.GetProperty("Lines").GetValue(ocrRes, null);
                        System.Collections.IEnumerable lines = linesObj as System.Collections.IEnumerable;
                        if (lines != null)
                        {
                            foreach (object line in lines)
                            {
                                string lineText = Convert.ToString(line.GetType().GetProperty("Text").GetValue(line, null) ?? "").Trim();
                                if (lineText.Length > 0)
                                {
                                    if (fullText.Length > 0) fullText.AppendLine();
                                    fullText.Append(lineText);
                                }
                                object wordsObj = line.GetType().GetProperty("Words").GetValue(line, null);
                                System.Collections.IEnumerable words = wordsObj as System.Collections.IEnumerable;
                                if (words == null) continue;
                                foreach (object w in words)
                                {
                                    string wt = Convert.ToString(w.GetType().GetProperty("Text").GetValue(w, null) ?? "").Trim();
                                    if (wt.Length == 0) continue;
                                    object rect = w.GetType().GetProperty("BoundingRect").GetValue(w, null);
                                    Type rt = rect.GetType();
                                    OcrWordBox box = new OcrWordBox
                                    {
                                        Text = wt,
                                        X = Convert.ToDouble(rt.GetProperty("X").GetValue(rect, null), CultureInfo.InvariantCulture),
                                        Y = Convert.ToDouble(rt.GetProperty("Y").GetValue(rect, null), CultureInfo.InvariantCulture),
                                        Width = Convert.ToDouble(rt.GetProperty("Width").GetValue(rect, null), CultureInfo.InvariantCulture),
                                        Height = Convert.ToDouble(rt.GetProperty("Height").GetValue(rect, null), CultureInfo.InvariantCulture)
                                    };
                                    result.Words.Add(box);
                                }
                            }
                        }
                        result.FullText = fullText.ToString();
                    }
                    finally
                    {
                        if (convDisp != null) { try { convDisp.Dispose(); } catch { } }
                        if (softDisp != null) { try { softDisp.Dispose(); } catch { } }
                        if (rasDisp != null) { try { rasDisp.Dispose(); } catch { } }
                    }
                }
            }
            catch { }
            finally
            {
                if (!string.IsNullOrEmpty(tempPng)) { try { if (File.Exists(tempPng)) File.Delete(tempPng); } catch { } }
            }
            return result;
        }

        // ==================== ARANABILIR / DUZENLENEBILIR PDF YAZICI (TAM TURKCE ToUnicode) ====================

        private sealed class PdfPageImageData
        {
            public byte[] JpegBytes;
            public int PixelWidth;
            public int PixelHeight;
            public double PageWidthPt;
            public double PageHeightPt;
            public OcrPageResult Ocr;
        }

        private static byte[] EncodeImageAsJpeg(string srcPath, int quality, int maxSidePx, out int outW, out int outH)
        {
            string tmpJpg = Path.Combine(Path.GetTempPath(), "cevirgec_pdfjpg_" + Guid.NewGuid().ToString("N") + ".jpg");
            try
            {
                if (!string.IsNullOrEmpty(AppTools.Magick))
                {
                    StringBuilder sb = new StringBuilder();
                    sb.Append(AppTools.MagickLimits()).Append(" ");
                    sb.Append(AppTools.QuoteArg(srcPath + "[0]"));
                    sb.Append(" -auto-orient -background white -alpha remove -alpha off -colorspace sRGB -type TrueColor -interlace none");
                    if (maxSidePx > 0) sb.AppendFormat(" -resize \"{0}x{0}>\"", maxSidePx);
                    sb.AppendFormat(" -quality {0} ", Math.Max(40, Math.Min(96, quality)));
                    sb.Append(AppTools.QuoteArg(AppTools.EscapeMagickOutPath(tmpJpg)));
                    string err;
                    int rc = ConversionEngine.RunProcessSync(AppTools.Magick, sb.ToString(), out err);
                    if (rc == 0 && File.Exists(tmpJpg))
                    {
                        using (Bitmap b = AppTools.LoadBitmapNoLock(tmpJpg))
                        {
                            outW = b.Width;
                            outH = b.Height;
                        }
                        return File.ReadAllBytes(tmpJpg);
                    }
                }

                // Yedek GDI+ yolu
                using (Bitmap orig = AppTools.LoadBitmapNoLock(srcPath))
                {
                    int nw = orig.Width, nh = orig.Height;
                    if (maxSidePx > 0 && Math.Max(nw, nh) > maxSidePx)
                    {
                        double sc = (double)maxSidePx / Math.Max(nw, nh);
                        nw = Math.Max(1, (int)Math.Round(nw * sc));
                        nh = Math.Max(1, (int)Math.Round(nh * sc));
                    }
                    using (Bitmap flat = new Bitmap(nw, nh, PixelFormat.Format24bppRgb))
                    {
                        using (Graphics g = Graphics.FromImage(flat))
                        {
                            g.Clear(Color.White);
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.DrawImage(orig, 0, 0, nw, nh);
                        }
                        outW = nw;
                        outH = nh;
                        ImageCodecInfo jpgCodec = null;
                        foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders())
                            if (c.MimeType == "image/jpeg") { jpgCodec = c; break; }
                        using (MemoryStream ms = new MemoryStream())
                        {
                            if (jpgCodec != null)
                            {
                                EncoderParameters eps = new EncoderParameters(1);
                                eps.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)Math.Max(40, Math.Min(96, quality)));
                                flat.Save(ms, jpgCodec, eps);
                            }
                            else flat.Save(ms, ImageFormat.Jpeg);
                            return ms.ToArray();
                        }
                    }
                }
            }
            finally
            {
                try { if (File.Exists(tmpJpg)) File.Delete(tmpJpg); } catch { }
            }
        }

        public static int CreateSearchablePdfFromImages(
            List<string> imagePaths,
            string outPdf,
            int jpegQuality,
            int maxSidePx,
            bool enableOcr,
            Action<string> onStatus,
            Func<bool> isCancelled)
        {
            if (imagePaths == null || imagePaths.Count == 0)
                throw new Exception("PDF için görsel bulunamadı.");
            if (imagePaths.Count > 500)
                throw new Exception("Tek seferde en fazla 500 sayfa işlenebilir.");

            List<PdfPageImageData> pages = new List<PdfPageImageData>();
            int totalWords = 0;

            for (int i = 0; i < imagePaths.Count; i++)
            {
                if (isCancelled != null && isCancelled()) throw new OperationCanceledException("İptal edildi.");
                if (onStatus != null)
                {
                    onStatus(enableOcr
                        ? string.Format(L.T("OCR metin okunuyor ({0}/{1})…", "Running OCR ({0}/{1})…"), i + 1, imagePaths.Count)
                        : string.Format(L.T("Sayfa hazırlanıyor ({0}/{1})…", "Preparing page ({0}/{1})…"), i + 1, imagePaths.Count));
                }

                string p = imagePaths[i];
                if (!File.Exists(p)) throw new Exception("Dosya bulunamadı: " + Path.GetFileName(p));
                if (new FileInfo(p).Length > 120L * 1024L * 1024L)
                    throw new Exception("Görsel 120 MB güvenlik sınırını aşıyor: " + Path.GetFileName(p));
                int wPx, hPx;
                byte[] jpg = EncodeImageAsJpeg(p, jpegQuality, maxSidePx, out wPx, out hPx);

                OcrPageResult ocr = null;
                if (enableOcr && IsWinRtOcrAvailable())
                {
                    // OCR'yi ayni boyutlu JPEG uzerinden calistir ki koordinatlar birebir tutsun
                    string ocrTmp = Path.Combine(Path.GetTempPath(), "cevirgec_ocrpg_" + Guid.NewGuid().ToString("N") + ".jpg");
                    try
                    {
                        File.WriteAllBytes(ocrTmp, jpg);
                        ocr = RecognizeImageWords(ocrTmp);
                        if (ocr != null && ocr.Words != null) totalWords += ocr.Words.Count;
                    }
                    finally { try { if (File.Exists(ocrTmp)) File.Delete(ocrTmp); } catch { } }
                }

                // A4 orantili PDF sayfa boyutu (72 pt/inc)
                double maxPt = 842.0;
                double scalePt = maxPt / Math.Max(1.0, Math.Max(wPx, hPx));
                if (Math.Max(wPx, hPx) < 900) scalePt = Math.Min(1.0, 72.0 / 96.0);
                double pageW = Math.Max(72.0, wPx * scalePt);
                double pageH = Math.Max(72.0, hPx * scalePt);

                pages.Add(new PdfPageImageData
                {
                    JpegBytes = jpg,
                    PixelWidth = wPx,
                    PixelHeight = hPx,
                    PageWidthPt = pageW,
                    PageHeightPt = pageH,
                    Ocr = ocr
                });
            }

            if (onStatus != null) onStatus(L.T("PDF dosyası yazılıyor…", "Writing PDF file…"));
            WriteSearchablePdfDocument(pages, outPdf);
            return totalWords;
        }

        private static void WriteSearchablePdfDocument(List<PdfPageImageData> pages, string outPdf)
        {
            // Tum sayfalardaki benzersiz non-ASCII Unicode karakterleri 0x80..0xFE arasina esle (Turkce ğ,ş,ı,İ,ç,ö,ü dahil!)
            Dictionary<char, byte> charToCode = new Dictionary<char, byte>();
            Dictionary<byte, char> codeToChar = new Dictionary<byte, char>();
            for (int c = 32; c <= 126; c++)
            {
                char ch = (char)c;
                charToCode[ch] = (byte)c;
                codeToChar[(byte)c] = ch;
            }
            byte nextExtra = 0x80;
            foreach (PdfPageImageData pg in pages)
            {
                if (pg.Ocr == null || pg.Ocr.Words == null) continue;
                foreach (OcrWordBox wb in pg.Ocr.Words)
                {
                    if (string.IsNullOrEmpty(wb.Text)) continue;
                    foreach (char ch in wb.Text)
                    {
                        if (charToCode.ContainsKey(ch)) continue;
                        if (nextExtra <= 0xFE)
                        {
                            charToCode[ch] = nextExtra;
                            codeToChar[nextExtra] = ch;
                            nextExtra++;
                        }
                    }
                }
            }

            // ToUnicode CMap olustur (her PDF okuyucuda birebir Turkce kopyala/yapistir + Ctrl+F arama)
            StringBuilder cmap = new StringBuilder();
            cmap.AppendLine("/CIDInit /ProcSet findresource begin");
            cmap.AppendLine("12 dict begin");
            cmap.AppendLine("begincmap");
            cmap.AppendLine("/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def");
            cmap.AppendLine("/CMapName /Cevirgec-OCR-UTF16 def");
            cmap.AppendLine("/CMapType 2 def");
            cmap.AppendLine("1 begincodespacerange");
            cmap.AppendLine("<20> <FE>");
            cmap.AppendLine("endcodespacerange");

            List<KeyValuePair<byte, char>> entries = new List<KeyValuePair<byte, char>>(codeToChar);
            entries.Sort(delegate(KeyValuePair<byte, char> a, KeyValuePair<byte, char> b) { return a.Key.CompareTo(b.Key); });
            int idx = 0;
            while (idx < entries.Count)
            {
                int chunk = Math.Min(90, entries.Count - idx);
                cmap.AppendFormat(CultureInfo.InvariantCulture, "{0} beginbfchar\n", chunk);
                for (int k = 0; k < chunk; k++)
                {
                    KeyValuePair<byte, char> kv = entries[idx + k];
                    cmap.AppendFormat(CultureInfo.InvariantCulture, "<{0:X2}> <{1:X4}>\n", kv.Key, (int)kv.Value);
                }
                cmap.AppendLine("endbfchar");
                idx += chunk;
            }
            cmap.AppendLine("endcmap");
            cmap.AppendLine("CMapName currentdict /CMap defineresource pop");
            cmap.AppendLine("end");
            cmap.AppendLine("end");
            byte[] cmapBytes = Encoding.ASCII.GetBytes(cmap.ToString());

            // PDF nesne numaralari:
            // 1: Catalog, 2: Pages, 3: Font /F1, 4: ToUnicode CMap
            // Her sayfa i icin: PageObj = 5 + i*3, ImgObj = 6 + i*3, ContentObj = 7 + i*3
            int objCount = 4 + pages.Count * 3;
            long[] offsets = new long[objCount + 1];

            string tmpPdf = outPdf + ".tmp";
            using (FileStream fs = new FileStream(tmpPdf, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                WriteAscii(fs, "%PDF-1.4\n%\xE2\xE3\xCF\xD3\n");

                // 1: Catalog
                offsets[1] = fs.Position;
                WriteAscii(fs, "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

                // 2: Pages
                offsets[2] = fs.Position;
                StringBuilder kids = new StringBuilder();
                for (int i = 0; i < pages.Count; i++)
                {
                    if (i > 0) kids.Append(' ');
                    kids.Append(5 + i * 3).Append(" 0 R");
                }
                WriteAscii(fs, string.Format(CultureInfo.InvariantCulture,
                    "2 0 obj\n<< /Type /Pages /Count {0} /Kids [ {1} ] >>\nendobj\n", pages.Count, kids));

                // 3: Font (Helvetica + ToUnicode CMap)
                offsets[3] = fs.Position;
                WriteAscii(fs, "3 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding /ToUnicode 4 0 R >>\nendobj\n");

                // 4: ToUnicode CMap stream
                offsets[4] = fs.Position;
                WriteAscii(fs, string.Format(CultureInfo.InvariantCulture, "4 0 obj\n<< /Length {0} >>\nstream\n", cmapBytes.Length));
                fs.Write(cmapBytes, 0, cmapBytes.Length);
                WriteAscii(fs, "\nendstream\nendobj\n");

                for (int i = 0; i < pages.Count; i++)
                {
                    PdfPageImageData pg = pages[i];
                    int pageObj = 5 + i * 3;
                    int imgObj = 6 + i * 3;
                    int contentObj = 7 + i * 3;

                    // Page object
                    offsets[pageObj] = fs.Position;
                    WriteAscii(fs, string.Format(CultureInfo.InvariantCulture,
                        "{0} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {1:0.##} {2:0.##}] /Resources << /XObject << /Im1 {3} 0 R >> /Font << /F1 3 0 R >> >> /Contents {4} 0 R >>\nendobj\n",
                        pageObj, pg.PageWidthPt, pg.PageHeightPt, imgObj, contentObj));

                    // Image XObject
                    offsets[imgObj] = fs.Position;
                    WriteAscii(fs, string.Format(CultureInfo.InvariantCulture,
                        "{0} 0 obj\n<< /Type /XObject /Subtype /Image /Width {1} /Height {2} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {3} >>\nstream\n",
                        imgObj, pg.PixelWidth, pg.PixelHeight, pg.JpegBytes.Length));
                    fs.Write(pg.JpegBytes, 0, pg.JpegBytes.Length);
                    WriteAscii(fs, "\nendstream\nendobj\n");

                    // Content stream: 1) Sayfa gorseli, 2) Gorunmez secilebilir OCR metin katmani (3 Tr)
                    StringBuilder cs = new StringBuilder();
                    cs.AppendFormat(CultureInfo.InvariantCulture, "q\n{0:0.##} 0 0 {1:0.##} 0 0 cm\n/Im1 Do\nQ\n", pg.PageWidthPt, pg.PageHeightPt);

                    if (pg.Ocr != null && pg.Ocr.Words != null && pg.Ocr.Words.Count > 0 && pg.PixelWidth > 0 && pg.PixelHeight > 0)
                    {
                        double sx = pg.PageWidthPt / pg.PixelWidth;
                        double sy = pg.PageHeightPt / pg.PixelHeight;
                        cs.AppendLine("BT");
                        cs.AppendLine("3 Tr"); // Gorunmez ama secilebilir, kopyalanabilir ve aranabilir metin!
                        foreach (OcrWordBox wb in pg.Ocr.Words)
                        {
                            if (string.IsNullOrWhiteSpace(wb.Text)) continue;
                            double pdfX = Math.Max(0.0, wb.X * sx);
                            double pdfW = Math.Max(2.0, wb.Width * sx);
                            double pdfH = Math.Max(4.0, wb.Height * sy);
                            double pdfY = Math.Max(0.0, pg.PageHeightPt - (wb.Y + wb.Height) * sy);
                            double fontSize = Math.Max(4.0, pdfH * 0.88);
                            string wordWithSpace = wb.Text + " ";
                            double estUnscaledW = Math.Max(1.0, wordWithSpace.Length * fontSize * 0.52);
                            double tz = Math.Max(30.0, Math.Min(300.0, (pdfW / estUnscaledW) * 100.0));

                            cs.AppendFormat(CultureInfo.InvariantCulture, "/F1 {0:0.##} Tf {1:0.#} Tz 1 0 0 1 {2:0.##} {3:0.##} Tm <",
                                fontSize, tz, pdfX, pdfY);
                            foreach (char ch in wordWithSpace)
                            {
                                byte code;
                                if (!charToCode.TryGetValue(ch, out code)) code = (byte)'?';
                                cs.AppendFormat(CultureInfo.InvariantCulture, "{0:X2}", code);
                            }
                            cs.AppendLine("> Tj");
                        }
                        cs.AppendLine("ET");
                    }

                    byte[] csBytes = Encoding.ASCII.GetBytes(cs.ToString());
                    offsets[contentObj] = fs.Position;
                    WriteAscii(fs, string.Format(CultureInfo.InvariantCulture, "{0} 0 obj\n<< /Length {1} >>\nstream\n", contentObj, csBytes.Length));
                    fs.Write(csBytes, 0, csBytes.Length);
                    WriteAscii(fs, "\nendstream\nendobj\n");
                }

                long xrefPos = fs.Position;
                WriteAscii(fs, string.Format(CultureInfo.InvariantCulture, "xref\n0 {0}\n0000000000 65535 f \n", objCount + 1));
                for (int i = 1; i <= objCount; i++)
                    WriteAscii(fs, string.Format(CultureInfo.InvariantCulture, "{0:D10} 00000 n \n", offsets[i]));

                WriteAscii(fs, string.Format(CultureInfo.InvariantCulture,
                    "trailer\n<< /Size {0} /Root 1 0 R >>\nstartxref\n{1}\n%%EOF\n", objCount + 1, xrefPos));
            }

            if (File.Exists(outPdf)) File.Delete(outPdf);
            File.Move(tmpPdf, outPdf);
        }

        private static void WriteAscii(Stream s, string text)
        {
            byte[] b = Encoding.ASCII.GetBytes(text);
            s.Write(b, 0, b.Length);
        }

        public static int MakePdfSearchable(string pdfPath, string outPdf, Action<string> onStatus, Func<bool> isCancelled)
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "cevirgec_ocrpdf_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                List<string> pagePngs = ConversionEngine.RenderPdfPages(pdfPath, tmpDir, onStatus, isCancelled);
                if (pagePngs == null || pagePngs.Count == 0)
                    throw new Exception("PDF sayfaları okunamadı.");
                return CreateSearchablePdfFromImages(pagePngs, outPdf, 86, 2200, true, onStatus, isCancelled);
            }
            finally
            {
                try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
            }
        }

        // ==================== PDF / GORSEL -> DUZENLENEBILIR WORD (.DOCX) ====================

        public static void CreateEditableDocxFromPages(List<string> pageTexts, string outDocx)
        {
            string tmp = outDocx + ".tmp";
            if (File.Exists(tmp)) File.Delete(tmp);

            using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                WriteZipUtf8(zip, "[Content_Types].xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                    "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                    "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                    "<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>" +
                    "</Types>");

                WriteZipUtf8(zip, "_rels/.rels",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/>" +
                    "</Relationships>");

                StringBuilder body = new StringBuilder();
                body.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
                body.Append("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>");

                if (pageTexts == null || pageTexts.Count == 0)
                {
                    body.Append("<w:p><w:r><w:t></w:t></w:r></w:p>");
                }
                else
                {
                    for (int pi = 0; pi < pageTexts.Count; pi++)
                    {
                        if (pi > 0)
                            body.Append("<w:p><w:r><w:br w:type=\"page\"/></w:r></w:p>");
                        string txt = (pageTexts[pi] ?? "").Replace("\r\n", "\n");
                        string[] lines = txt.Split('\n');
                        foreach (string ln in lines)
                        {
                            string esc = EscapeXml(ln);
                            body.Append("<w:p><w:r><w:rPr><w:rFonts w:ascii=\"Calibri\" w:hAnsi=\"Calibri\"/><w:sz w:val=\"22\"/></w:rPr><w:t xml:space=\"preserve\">");
                            body.Append(esc);
                            body.Append("</w:t></w:r></w:p>");
                        }
                    }
                }
                body.Append("<w:sectPr><w:pgSz w:w=\"11906\" w:h=\"16838\"/><w:pgMar w:top=\"1440\" w:right=\"1440\" w:bottom=\"1440\" w:left=\"1440\"/></w:sectPr>");
                body.Append("</w:body></w:document>");
                WriteZipUtf8(zip, "word/document.xml", body.ToString());
            }

            if (File.Exists(outDocx)) File.Delete(outDocx);
            File.Move(tmp, outDocx);
        }

        private static void WriteZipUtf8(ZipArchive zip, string entryName, string content)
        {
            ZipArchiveEntry e = zip.CreateEntry(entryName, CompressionLevel.Optimal);
            byte[] data = new UTF8Encoding(false).GetBytes(content);
            using (Stream s = e.Open()) s.Write(data, 0, data.Length);
        }

        private static string EscapeXml(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length + 16);
            foreach (char ch in s)
            {
                if (ch == '&') sb.Append("&amp;");
                else if (ch == '<') sb.Append("&lt;");
                else if (ch == '>') sb.Append("&gt;");
                else if (ch == '"') sb.Append("&quot;");
                else if (ch == '\'') sb.Append("&apos;");
                else if (ch >= 0x20 || ch == '\t') sb.Append(ch);
            }
            return sb.ToString();
        }

        public static string ConvertPdfToDocx(string pdfPath, string outDocx, Action<string> onStatus, Func<bool> isCancelled)
        {
            // 1) Microsoft Word COM (en yuksek duzen koruma + yerlesik PDF Reflow)
            string tracePath = Path.Combine(Path.GetTempPath(), "cevirgec_ofis_" + Guid.NewGuid().ToString("N"));
            try
            {
                if (onStatus != null) onStatus(L.T("Word ile dönüştürülüyor…", "Converting with Word…"));
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = Application.ExecutablePath,
                    Arguments = string.Format("-ofis {0} {1} docx {2}",
                        AppTools.QuoteArg(pdfPath), AppTools.QuoteArg(outDocx), AppTools.QuoteArg(tracePath)),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    StandardErrorEncoding = Encoding.UTF8
                };
                using (Process p = Process.Start(psi))
                {
                    Task<string> errTask = p.StandardError.ReadToEndAsync();
                    DateTime dl = DateTime.Now.AddSeconds(120);
                    while (!p.HasExited)
                    {
                        if (isCancelled != null && isCancelled()) { try { p.Kill(); } catch { } throw new OperationCanceledException(); }
                        if (DateTime.Now > dl) { try { p.Kill(); } catch { } break; }
                        Thread.Sleep(60);
                    }
                    if (p.HasExited && p.ExitCode == 0 && File.Exists(outDocx) && new FileInfo(outDocx).Length > 0)
                        return "Microsoft Word";
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
            finally
            {
                try { if (File.Exists(tracePath)) File.Delete(tracePath); } catch { }
                try { if (Directory.Exists(tracePath + ".d")) Directory.Delete(tracePath + ".d", true); } catch { }
            }

            // 2) LibreOffice yedek yolu
            string soffice = AppTools.FindLibreOffice();
            if (!string.IsNullOrEmpty(soffice))
            {
                string loTmp = Path.Combine(Path.GetTempPath(), "cevirgec_lodocx_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(loTmp);
                try
                {
                    if (onStatus != null) onStatus(L.T("LibreOffice ile dönüştürülüyor…", "Converting with LibreOffice…"));
                    string err;
                    int rc = ConversionEngine.RunProcessSync(soffice,
                        string.Format("--headless --infilter=\"writer_pdf_import\" --convert-to docx --outdir {0} {1}",
                            AppTools.QuoteArg(loTmp), AppTools.QuoteArg(pdfPath)), out err);
                    string[] built = Directory.GetFiles(loTmp, "*.docx");
                    if (rc == 0 && built.Length > 0 && new FileInfo(built[0]).Length > 0)
                    {
                        if (File.Exists(outDocx)) File.Delete(outDocx);
                        File.Move(built[0], outDocx);
                        return "LibreOffice";
                    }
                }
                finally { try { if (Directory.Exists(loTmp)) Directory.Delete(loTmp, true); } catch { } }
            }

            // 3) Tam cevrimdisi WinRT PDF + WinRT OCR yedek yolu (Word/LO olmadan da calisir!)
            string ocrDir = Path.Combine(Path.GetTempPath(), "cevirgec_pdfdocx_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(ocrDir);
            try
            {
                List<string> pagePngs = ConversionEngine.RenderPdfPages(pdfPath, ocrDir, onStatus, isCancelled);
                List<string> pageTexts = new List<string>();
                for (int i = 0; i < pagePngs.Count; i++)
                {
                    if (isCancelled != null && isCancelled()) throw new OperationCanceledException();
                    if (onStatus != null) onStatus(string.Format(L.T("OCR metin okunuyor ({0}/{1})…", "Running OCR ({0}/{1})…"), i + 1, pagePngs.Count));
                    OcrPageResult r = RecognizeImageWords(pagePngs[i]);
                    pageTexts.Add(r != null ? (r.FullText ?? "") : "");
                }
                CreateEditableDocxFromPages(pageTexts, outDocx);
                return "Windows OCR";
            }
            finally { try { if (Directory.Exists(ocrDir)) Directory.Delete(ocrDir, true); } catch { } }
        }

        // ==================== PDF KUCULTME / SIKISTIRMA ====================

        public static void CompressPdf(string pdfPath, string outPdf, int level, Action<string> onStatus, Func<bool> isCancelled)
        {
            if (level == 2)
            {
                // Kayipsiz (yalnizca qpdf stream/object sikistirma)
                if (string.IsNullOrEmpty(AppTools.Qpdf))
                    throw new Exception("Kayıpsız PDF sıkıştırma için qpdf gerekli.");
                if (onStatus != null) onStatus(L.T("PDF kayıpsız sıkıştırılıyor…", "Optimizing PDF losslessly…"));
                string so, se;
                int rc = ConversionEngine.RunProcessSync(AppTools.Qpdf,
                    string.Format("--object-streams=generate --recompress-flate --compression-level=9 -- {0} {1}",
                        AppTools.QuoteArg(pdfPath), AppTools.QuoteArg(outPdf)), out so, out se);
                if (rc != 0 && rc != 3)
                    throw new Exception("PDF sıkıştırılamadı: " + (string.IsNullOrWhiteSpace(se) ? ("qpdf kodu " + rc) : se.Trim()));
                return;
            }

            // Dengeli (level 0: 1500px, Q74) veya Maksimum (level 1: 1150px, Q56)
            int maxPx = (level == 1) ? 1150 : 1550;
            int q = (level == 1) ? 56 : 74;

            string tmpDir = Path.Combine(Path.GetTempPath(), "cevirgec_cmp_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                List<string> pagePngs = ConversionEngine.RenderPdfPages(pdfPath, tmpDir, onStatus, isCancelled);
                string rawOut = Path.Combine(tmpDir, "raw.pdf");
                CreateSearchablePdfFromImages(pagePngs, rawOut, q, maxPx, false, onStatus, isCancelled);

                // qpdf ile son sikistirma gecisi
                if (!string.IsNullOrEmpty(AppTools.Qpdf))
                {
                    string so, se;
                    int rc = ConversionEngine.RunProcessSync(AppTools.Qpdf,
                        string.Format("--object-streams=generate --recompress-flate --compression-level=9 -- {0} {1}",
                            AppTools.QuoteArg(rawOut), AppTools.QuoteArg(outPdf)), out so, out se);
                    if ((rc == 0 || rc == 3) && File.Exists(outPdf) && new FileInfo(outPdf).Length > 0)
                        return;
                }
                if (File.Exists(outPdf)) File.Delete(outPdf);
                File.Move(rawOut, outPdf);
            }
            finally
            {
                try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
            }
        }

        // ==================== PDF SIFRELEME / SIFRE KALDIRMA (qpdf AES-256) ====================

        private static void SecureDeleteFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (File.Exists(path))
                {
                    long len = new FileInfo(path).Length;
                    if (len > 0 && len <= 65536)
                        File.WriteAllBytes(path, new byte[len]);
                    File.Delete(path);
                }
            }
            catch { }
        }

        public static void EncryptPdf(string pdfPath, string outPdf, string password)
        {
            if (string.IsNullOrEmpty(AppTools.Qpdf))
                throw new Exception("PDF şifreleme için qpdf bulunamadı.");
            if (string.IsNullOrEmpty(password))
                throw new Exception("Parola boş olamaz.");
            if (password.IndexOf('\r') >= 0 || password.IndexOf('\n') >= 0 || password.IndexOf('\0') >= 0)
                throw new Exception("Parola geçersiz kontrol karakteri içeremez.");

            // qpdf 11.7+ --user-password= / --owner-password= ile '-' veya ozel karakterle baslayan parolalar da guvenle islenir
            string qUser = AppTools.QuoteArg("--user-password=" + password);
            string qOwner = AppTools.QuoteArg("--owner-password=" + password);
            string args = string.Format("--encrypt {0} {1} --bits=256 -- {2} {3}",
                qUser, qOwner, AppTools.QuoteArg(pdfPath), AppTools.QuoteArg(outPdf));
            string so, se;
            int rc = ConversionEngine.RunProcessSync(AppTools.Qpdf, args, out so, out se);
            if ((rc != 0 && rc != 3) || !File.Exists(outPdf) || new FileInfo(outPdf).Length == 0)
            {
                try { if (File.Exists(outPdf)) File.Delete(outPdf); } catch { }
                throw new Exception(L.T("PDF şifrelenemedi. Dosya zaten şifreli olabilir.", "Could not encrypt PDF. The file may already be encrypted."));
            }
        }

        public static void DecryptPdf(string pdfPath, string outPdf, string password)
        {
            if (string.IsNullOrEmpty(AppTools.Qpdf))
                throw new Exception("PDF şifre kaldırma için qpdf bulunamadı.");
            if (!string.IsNullOrEmpty(password) && (password.IndexOf('\r') >= 0 || password.IndexOf('\n') >= 0 || password.IndexOf('\0') >= 0))
                throw new Exception("Parola geçersiz kontrol karakteri içeremez.");

            // Parolayi komut satirina yazmadan --password-file ile guvenli aktar (flag enjeksiyonu ve Task Manager sizintisi sifir!)
            string pwFile = Path.Combine(Path.GetTempPath(), "cevirgec_pw_" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(pwFile, password ?? "", new UTF8Encoding(false));
                string args = string.Format("--password-file={0} --decrypt -- {1} {2}",
                    AppTools.QuoteArg(pwFile), AppTools.QuoteArg(pdfPath), AppTools.QuoteArg(outPdf));
                string so, se;
                int rc = ConversionEngine.RunProcessSync(AppTools.Qpdf, args, out so, out se);
                if ((rc != 0 && rc != 3) || !File.Exists(outPdf) || new FileInfo(outPdf).Length == 0)
                {
                    try { if (File.Exists(outPdf)) File.Delete(outPdf); } catch { }
                    throw new Exception(L.T("Şifre kaldırılamadı. Girdiğiniz parola hatalı olabilir.", "Could not remove password. The password may be incorrect."));
                }
            }
            finally
            {
                SecureDeleteFile(pwFile);
            }
        }

        // ==================== TEMA UYUMLU DIYALOGLAR ====================

        public static bool PromptPdfCompressLevel(Form owner, out int level)
        {
            level = 0;
            using (Form dlg = new Form())
            {
                dlg.Text = L.T("PDF Küçültme Düzeyi", "PDF Compression Level");
                dlg.ClientSize = new Size(420, 214);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.BackColor = DarkUi.Bg;
                dlg.ForeColor = DarkUi.Text;
                dlg.Font = new Font("Segoe UI", 9.3f);
                Icon ico = AppTools.LoadAppIcon();
                if (ico != null) dlg.Icon = ico;

                Label title = new Label
                {
                    Text = L.T("Sıkıştırma yöntemini seçin:", "Select compression level:"),
                    Bounds = new Rectangle(18, 16, 384, 22),
                    Font = new Font("Segoe UI Semibold", 9.8f),
                    ForeColor = DarkUi.Accent
                };
                RadioButton rbBal = new RadioButton
                {
                    Text = L.T("Dengeli (Önerilen — net görüntü, ciddi boyut düşüşü)", "Balanced (Recommended — clear pages, strong size reduction)"),
                    Bounds = new Rectangle(20, 48, 382, 26),
                    Checked = true,
                    ForeColor = DarkUi.Text,
                    BackColor = DarkUi.Bg
                };
                RadioButton rbMax = new RadioButton
                {
                    Text = L.T("Maksimum sıkıştırma (En küçük boyut, e-posta/yükleme için)", "Maximum compression (Smallest size for email/upload)"),
                    Bounds = new Rectangle(20, 80, 382, 26),
                    ForeColor = DarkUi.Text,
                    BackColor = DarkUi.Bg
                };
                RadioButton rbLossless = new RadioButton
                {
                    Text = L.T("Kayıpsız (Sadece yapısal optimizasyon — kalite değişmez)", "Lossless (Structure optimization only — zero quality loss)"),
                    Bounds = new Rectangle(20, 112, 382, 26),
                    ForeColor = DarkUi.Text,
                    BackColor = DarkUi.Bg
                };

                Button btnCancel = new Button
                {
                    Text = L.T("İptal", "Cancel"),
                    Bounds = new Rectangle(206, 162, 92, 34),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = DarkUi.Surface,
                    ForeColor = DarkUi.Text,
                    DialogResult = DialogResult.Cancel,
                    Cursor = Cursors.Hand
                };
                btnCancel.FlatAppearance.BorderColor = DarkUi.Border;
                DarkUi.ApplyRounded(btnCancel, 8);

                Button btnOk = new Button
                {
                    Text = L.T("Küçült", "Compress"),
                    Bounds = new Rectangle(306, 162, 96, 34),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = DarkUi.Accent,
                    ForeColor = DarkUi.Current.AccentText,
                    Font = new Font("Segoe UI Semibold", 9.3f),
                    DialogResult = DialogResult.OK,
                    Cursor = Cursors.Hand
                };
                btnOk.FlatAppearance.BorderSize = 0;
                DarkUi.ApplyRounded(btnOk, 8);

                dlg.Controls.AddRange(new Control[] { title, rbBal, rbMax, rbLossless, btnCancel, btnOk });
                dlg.AcceptButton = btnOk;
                dlg.CancelButton = btnCancel;
                dlg.Shown += delegate { NativeMethods.ApplyDarkTitleBar(dlg.Handle); };

                if (dlg.ShowDialog(owner) != DialogResult.OK) return false;
                if (rbMax.Checked) level = 1;
                else if (rbLossless.Checked) level = 2;
                else level = 0;
                return true;
            }
        }

        public static bool PromptPdfSecurity(Form owner, out bool isDecrypt, out string password)
        {
            isDecrypt = false;
            password = "";
            using (Form dlg = new Form())
            {
                dlg.Text = L.T("PDF Şifrele / Şifre Kaldır (AES-256)", "Encrypt / Unlock PDF (AES-256)");
                dlg.ClientSize = new Size(424, 246);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.BackColor = DarkUi.Bg;
                dlg.ForeColor = DarkUi.Text;
                dlg.Font = new Font("Segoe UI", 9.3f);
                Icon ico = AppTools.LoadAppIcon();
                if (ico != null) dlg.Icon = ico;

                RadioButton rbEnc = new RadioButton
                {
                    Text = L.T("PDF'ye şifre koy (AES-256 koruma)", "Encrypt PDF with password (AES-256)"),
                    Bounds = new Rectangle(18, 16, 386, 24),
                    Checked = true,
                    ForeColor = DarkUi.Text,
                    BackColor = DarkUi.Bg
                };
                RadioButton rbDec = new RadioButton
                {
                    Text = L.T("Mevcut PDF şifresini kaldır", "Remove existing PDF password"),
                    Bounds = new Rectangle(18, 44, 386, 24),
                    ForeColor = DarkUi.Text,
                    BackColor = DarkUi.Bg
                };

                Label lblPw = new Label { Text = L.T("Parola:", "Password:"), Bounds = new Rectangle(18, 80, 120, 20), ForeColor = DarkUi.Muted };
                TextBox txtPw = new TextBox
                {
                    Bounds = new Rectangle(18, 102, 386, 26),
                    BackColor = DarkUi.Surface,
                    ForeColor = DarkUi.Text,
                    BorderStyle = BorderStyle.FixedSingle,
                    UseSystemPasswordChar = true
                };

                Label lblPw2 = new Label { Text = L.T("Parola (tekrar):", "Confirm password:"), Bounds = new Rectangle(18, 134, 160, 20), ForeColor = DarkUi.Muted };
                TextBox txtPw2 = new TextBox
                {
                    Bounds = new Rectangle(18, 156, 386, 26),
                    BackColor = DarkUi.Surface,
                    ForeColor = DarkUi.Text,
                    BorderStyle = BorderStyle.FixedSingle,
                    UseSystemPasswordChar = true
                };

                CheckBox chkShow = new CheckBox
                {
                    Text = L.T("Parolayı göster", "Show password"),
                    Bounds = new Rectangle(18, 196, 150, 22),
                    ForeColor = DarkUi.Muted,
                    BackColor = DarkUi.Bg
                };
                chkShow.CheckedChanged += delegate
                {
                    txtPw.UseSystemPasswordChar = !chkShow.Checked;
                    txtPw2.UseSystemPasswordChar = !chkShow.Checked;
                };

                rbEnc.CheckedChanged += delegate
                {
                    bool enc = rbEnc.Checked;
                    lblPw2.Visible = enc;
                    txtPw2.Visible = enc;
                };

                Button btnCancel = new Button
                {
                    Text = L.T("İptal", "Cancel"),
                    Bounds = new Rectangle(210, 196, 92, 34),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = DarkUi.Surface,
                    ForeColor = DarkUi.Text,
                    DialogResult = DialogResult.Cancel,
                    Cursor = Cursors.Hand
                };
                btnCancel.FlatAppearance.BorderColor = DarkUi.Border;
                DarkUi.ApplyRounded(btnCancel, 8);

                Button btnOk = new Button
                {
                    Text = L.T("Uygula", "Apply"),
                    Bounds = new Rectangle(310, 196, 94, 34),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = DarkUi.Accent,
                    ForeColor = DarkUi.Current.AccentText,
                    Font = new Font("Segoe UI Semibold", 9.3f),
                    Cursor = Cursors.Hand
                };
                btnOk.FlatAppearance.BorderSize = 0;
                DarkUi.ApplyRounded(btnOk, 8);
                btnOk.Click += delegate
                {
                    if (string.IsNullOrEmpty(txtPw.Text))
                    {
                        DarkUi.ShowMessage(dlg, L.T("Lütfen bir parola girin.", "Please enter a password."), "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    if (rbEnc.Checked && txtPw.Text != txtPw2.Text)
                    {
                        DarkUi.ShowMessage(dlg, L.T("Girdiğiniz parolalar eşleşmiyor.", "Passwords do not match."), "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    dlg.DialogResult = DialogResult.OK;
                    dlg.Close();
                };

                dlg.Controls.AddRange(new Control[] { rbEnc, rbDec, lblPw, txtPw, lblPw2, txtPw2, chkShow, btnCancel, btnOk });
                dlg.AcceptButton = btnOk;
                dlg.CancelButton = btnCancel;
                dlg.Shown += delegate { NativeMethods.ApplyDarkTitleBar(dlg.Handle); txtPw.Focus(); };

                if (dlg.ShowDialog(owner) != DialogResult.OK) return false;
                isDecrypt = rbDec.Checked;
                password = txtPw.Text;
                return true;
            }
        }

        public static void ShowOcrTextDialog(Form owner, string sourceName, string text)
        {
            string safeText = text ?? "";
            bool copied = false;
            try
            {
                if (!string.IsNullOrEmpty(safeText))
                {
                    Clipboard.SetText(safeText);
                    copied = true;
                }
            }
            catch { }

            using (Form dlg = new Form())
            {
                dlg.Text = L.T("Metin Okundu (OCR) — ", "Text Extracted (OCR) — ") + sourceName;
                dlg.ClientSize = new Size(560, 410);
                dlg.FormBorderStyle = FormBorderStyle.Sizable;
                dlg.MinimumSize = new Size(440, 300);
                dlg.StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
                dlg.BackColor = DarkUi.Bg;
                dlg.ForeColor = DarkUi.Text;
                dlg.Font = new Font("Segoe UI", 9.3f);
                Icon ico = AppTools.LoadAppIcon();
                if (ico != null) dlg.Icon = ico;

                Label lblTop = new Label
                {
                    Text = copied
                        ? L.T("Metin okundu ve otomatik olarak panoya (Ctrl+V) kopyalandı:", "Text extracted and automatically copied to clipboard (Ctrl+V):")
                        : L.T("Okunan metin:", "Extracted text:"),
                    Bounds = new Rectangle(16, 12, 528, 22),
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                    ForeColor = DarkUi.Accent,
                    Font = new Font("Segoe UI Semibold", 9.3f)
                };

                TextBox tb = new TextBox
                {
                    Multiline = true,
                    ScrollBars = ScrollBars.Vertical,
                    Text = string.IsNullOrWhiteSpace(safeText)
                        ? L.T("(Görselde okunabilir metin bulunamadı.)", "(No readable text was detected.)")
                        : safeText,
                    Bounds = new Rectangle(16, 40, 528, 308),
                    Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                    BackColor = DarkUi.Surface,
                    ForeColor = DarkUi.Text,
                    BorderStyle = BorderStyle.FixedSingle,
                    Font = new Font("Segoe UI", 9.8f)
                };

                Button btnCopy = new Button
                {
                    Text = L.T("Panoya Kopyala", "Copy to Clipboard"),
                    Bounds = new Rectangle(16, 360, 144, 34),
                    Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = DarkUi.Accent,
                    ForeColor = DarkUi.Current.AccentText,
                    Font = new Font("Segoe UI Semibold", 9.2f),
                    Cursor = Cursors.Hand
                };
                btnCopy.FlatAppearance.BorderSize = 0;
                DarkUi.ApplyRounded(btnCopy, 8);
                btnCopy.Click += delegate
                {
                    try { if (!string.IsNullOrEmpty(tb.Text)) Clipboard.SetText(tb.Text); } catch { }
                    lblTop.Text = L.T("Panoya kopyalandı!", "Copied to clipboard!");
                };

                Button btnSave = new Button
                {
                    Text = L.T(".TXT Kaydet…", "Save .TXT…"),
                    Bounds = new Rectangle(168, 360, 124, 34),
                    Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = DarkUi.Surface,
                    ForeColor = DarkUi.Text,
                    Cursor = Cursors.Hand
                };
                btnSave.FlatAppearance.BorderColor = DarkUi.Border;
                DarkUi.ApplyRounded(btnSave, 8);
                btnSave.Click += delegate
                {
                    using (SaveFileDialog sfd = new SaveFileDialog
                    {
                        Title = L.T("Metni Kaydet", "Save Text"),
                        Filter = "Metin Dosyası (*.txt)|*.txt",
                        FileName = Path.GetFileNameWithoutExtension(sourceName) + ".txt"
                    })
                    {
                        if (sfd.ShowDialog(dlg) == DialogResult.OK)
                        {
                            File.WriteAllText(sfd.FileName, tb.Text, new UTF8Encoding(true));
                            lblTop.Text = L.T("Kaydedildi: ", "Saved: ") + Path.GetFileName(sfd.FileName);
                        }
                    }
                };

                Button btnClose = new Button
                {
                    Text = L.T("Kapat", "Close"),
                    Bounds = new Rectangle(452, 360, 92, 34),
                    Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = DarkUi.Surface,
                    ForeColor = DarkUi.Text,
                    DialogResult = DialogResult.Cancel,
                    Cursor = Cursors.Hand
                };
                btnClose.FlatAppearance.BorderColor = DarkUi.Border;
                DarkUi.ApplyRounded(btnClose, 8);

                dlg.Controls.AddRange(new Control[] { lblTop, tb, btnCopy, btnSave, btnClose });
                dlg.CancelButton = btnClose;
                dlg.Shown += delegate { NativeMethods.ApplyDarkTitleBar(dlg.Handle); };
                dlg.ShowDialog(owner);
            }
        }
    }
}
