using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Xml;

namespace Cevirgec
{
    internal sealed class CoverInfo
    {
        public string Path;
        public string SourceName;
        public bool Ready1080p;
    }

    internal static class ConversionEngine
    {
        private static bool? _winRtPdfAvailable;
        private static Type _pdfDocType;
        private static Type _pdfOptsType;
        private static Type _memStreamType;
        private static Type _uiColorsType;
        private static MethodInfo _asTaskGeneric;
        private static MethodInfo _asTaskAction;
        private static MethodInfo _asRandomAccessStream;
        private static MethodInfo _asStreamForRead;

        public static bool IsWinRtPdfAvailable()
        {
            if (_winRtPdfAvailable.HasValue) return _winRtPdfAvailable.Value;
            try
            {
                Assembly winRtAsm = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
                _pdfDocType = Type.GetType("Windows.Data.Pdf.PdfDocument, Windows.Data.Pdf, ContentType=WindowsRuntime", true);
                _pdfOptsType = Type.GetType("Windows.Data.Pdf.PdfPageRenderOptions, Windows.Data.Pdf, ContentType=WindowsRuntime", true);
                _memStreamType = Type.GetType("Windows.Storage.Streams.InMemoryRandomAccessStream, Windows.Storage.Streams, ContentType=WindowsRuntime", true);
                _uiColorsType = Type.GetType("Windows.UI.Colors, Windows.UI, ContentType=WindowsRuntime", true);

                Type sysExt = winRtAsm.GetType("System.WindowsRuntimeSystemExtensions", true);
                foreach (MethodInfo m in sysExt.GetMethods(BindingFlags.Public | BindingFlags.Static))
                {
                    if (m.Name != "AsTask") continue;
                    ParameterInfo[] ps = m.GetParameters();
                    if (ps.Length != 1) continue;
                    if (ps[0].ParameterType.Name == "IAsyncOperation`1" && _asTaskGeneric == null)
                        _asTaskGeneric = m;
                    else if (ps[0].ParameterType.Name == "IAsyncAction" && _asTaskAction == null)
                        _asTaskAction = m;
                }

                Type streamExt = winRtAsm.GetType("System.IO.WindowsRuntimeStreamExtensions", true);
                foreach (MethodInfo m in streamExt.GetMethods(BindingFlags.Public | BindingFlags.Static))
                {
                    ParameterInfo[] ps = m.GetParameters();
                    if (m.Name == "AsRandomAccessStream" && ps.Length == 1 && ps[0].ParameterType == typeof(Stream))
                        _asRandomAccessStream = m;
                    else if (m.Name == "AsStreamForRead" && ps.Length == 1)
                        _asStreamForRead = m;
                }

                _winRtPdfAvailable = (_pdfDocType != null && _pdfOptsType != null && _memStreamType != null &&
                    _uiColorsType != null && _asTaskGeneric != null && _asTaskAction != null &&
                    _asRandomAccessStream != null && _asStreamForRead != null);
            }
            catch
            {
                _winRtPdfAvailable = false;
            }
            return _winRtPdfAvailable.Value;
        }

        private static object WaitWinRtOp(object asyncOp, Type resultType)
        {
            Task task = (Task)_asTaskGeneric.MakeGenericMethod(resultType).Invoke(null, new object[] { asyncOp });
            task.Wait();
            return task.GetType().GetProperty("Result").GetValue(task, null);
        }

        private static void WaitWinRtAction(object asyncAction)
        {
            Task task = (Task)_asTaskAction.Invoke(null, new object[] { asyncAction });
            task.Wait();
        }

        public static List<string> RenderPdfPages(string pdfPath, string outDir, Action<string> onStatus, Func<bool> isCancelled)
        {
            List<string> errors = new List<string>();

            // 1) Windows 10/11 yerleşik WinRT PDF motoru
            if (IsWinRtPdfAvailable())
            {
                FileStream fs = null;
                IDisposable ras = null;
                try
                {
                    fs = File.OpenRead(pdfPath);
                    object rasObj = _asRandomAccessStream.Invoke(null, new object[] { fs });
                    ras = rasObj as IDisposable;

                    MethodInfo loadMethod = null;
                    foreach (MethodInfo m in _pdfDocType.GetMethods(BindingFlags.Public | BindingFlags.Static))
                    {
                        if (m.Name == "LoadFromStreamAsync" && m.GetParameters().Length == 1)
                        {
                            loadMethod = m;
                            break;
                        }
                    }
                    object loadOp = loadMethod.Invoke(null, new object[] { rasObj });
                    object doc = WaitWinRtOp(loadOp, _pdfDocType);
                    uint pageCount = (uint)_pdfDocType.GetProperty("PageCount").GetValue(doc, null);
                    if (pageCount == 0) throw new Exception("PDF içinde sayfa bulunamadı.");

                    MethodInfo getPageMethod = _pdfDocType.GetMethod("GetPage", new Type[] { typeof(uint) });
                    object whiteColor = _uiColorsType.GetProperty("White").GetValue(null, null);
                    List<string> outputs = new List<string>();

                    bool lowRam = NativeMethods.IsLowRamSystem();
                    double targetMaxSide = lowRam ? 2200.0 : 2800.0;
                    for (uint i = 0; i < pageCount; i++)
                    {
                        if (isCancelled != null && isCancelled()) throw new OperationCanceledException("İptal edildi.");
                        if (onStatus != null) onStatus(string.Format("Sayfa {0} / {1}…", i + 1, pageCount));

                        object page = getPageMethod.Invoke(doc, new object[] { i });
                        IDisposable pageDisp = page as IDisposable;
                        IDisposable memDisp = null;
                        Stream netRead = null;
                        FileStream outFs = null;
                        try
                        {
                            object sizeObj = page.GetType().GetProperty("Size").GetValue(page, null);
                            double pw = Convert.ToDouble(sizeObj.GetType().GetProperty("Width").GetValue(sizeObj, null), CultureInfo.InvariantCulture);
                            double ph = Convert.ToDouble(sizeObj.GetType().GetProperty("Height").GetValue(sizeObj, null), CultureInfo.InvariantCulture);
                            double maxSide = Math.Max(pw, ph);
                            if (maxSide <= 0) maxSide = 792.0;
                            double scale = Math.Min(3.0, targetMaxSide / maxSide);
                            if (scale < 1.0) scale = 1.0;

                            object opts = Activator.CreateInstance(_pdfOptsType);
                            _pdfOptsType.GetProperty("DestinationWidth").SetValue(opts, (uint)Math.Max(1, (int)Math.Round(pw * scale)), null);
                            _pdfOptsType.GetProperty("DestinationHeight").SetValue(opts, (uint)Math.Max(1, (int)Math.Round(ph * scale)), null);
                            _pdfOptsType.GetProperty("BackgroundColor").SetValue(opts, whiteColor, null);

                            object memStream = Activator.CreateInstance(_memStreamType);
                            memDisp = memStream as IDisposable;

                            MethodInfo renderMethod = null;
                            foreach (MethodInfo m in page.GetType().GetMethods())
                            {
                                if (m.Name == "RenderToStreamAsync" && m.GetParameters().Length == 2)
                                {
                                    renderMethod = m;
                                    break;
                                }
                            }
                            object renderAct = renderMethod.Invoke(page, new object[] { memStream, opts });
                            WaitWinRtAction(renderAct);

                            _memStreamType.GetMethod("Seek").Invoke(memStream, new object[] { (ulong)0 });
                            string outPng = Path.Combine(outDir, string.Format("sayfa-{0:D4}.png", i + 1));
                            netRead = (Stream)_asStreamForRead.Invoke(null, new object[] { memStream });
                            outFs = File.Create(outPng);
                            netRead.CopyTo(outFs);
                            outputs.Add(outPng);
                        }
                        finally
                        {
                            if (outFs != null) outFs.Dispose();
                            if (netRead != null) netRead.Dispose();
                            if (memDisp != null) memDisp.Dispose();
                            if (pageDisp != null) pageDisp.Dispose();
                        }
                        if (lowRam && (i % 2 == 1)) GC.Collect(1, GCCollectionMode.Optimized);
                    }
                    return outputs;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Exception root = ex.InnerException != null ? ex.InnerException : ex;
                    errors.Add("Windows PDF: " + root.Message);
                }
                finally
                {
                    if (ras != null) ras.Dispose();
                    if (fs != null) fs.Dispose();
                }
            }

            // 2) Poppler pdftoppm
            if (!string.IsNullOrEmpty(AppTools.Pdftoppm))
            {
                try
                {
                    string prefix = Path.Combine(outDir, "sayfa");
                    string err;
                    int code = RunProcessSync(AppTools.Pdftoppm, string.Format("-png -r 180 {0} {1}", AppTools.QuoteArg(pdfPath), AppTools.QuoteArg(prefix)), out err);
                    string[] pages = Directory.GetFiles(outDir, "sayfa-*.png");
                    Array.Sort(pages, StringComparer.OrdinalIgnoreCase);
                    if (code == 0 && pages.Length > 0) return new List<string>(pages);
                    errors.Add("pdftoppm başarısız oldu.");
                }
                catch (Exception ex) { errors.Add("pdftoppm: " + ex.Message); }
            }

            // 3) ImageMagick + Ghostscript
            if (!string.IsNullOrEmpty(AppTools.Ghostscript) && !string.IsNullOrEmpty(AppTools.Magick))
            {
                try
                {
                    string pattern = Path.Combine(outDir, "sayfa-%04d.png");
                    string err;
                    int code = RunProcessSync(AppTools.Magick, string.Format("{0} -density 180 {1} -background white -alpha remove -alpha off {2}", AppTools.MagickLimits(), AppTools.QuoteArg(pdfPath), AppTools.QuoteArg(pattern)), out err);
                    string[] pages = Directory.GetFiles(outDir, "sayfa-*.png");
                    Array.Sort(pages, StringComparer.OrdinalIgnoreCase);
                    if (code == 0 && pages.Length > 0) return new List<string>(pages);
                    errors.Add("ImageMagick/Ghostscript başarısız oldu.");
                }
                catch (Exception ex) { errors.Add("ImageMagick: " + ex.Message); }
            }

            string detail = string.Join("\n", errors.ToArray());
            if (Regex.IsMatch(detail, "password|şifre|8007052B|parola", RegexOptions.IgnoreCase))
                throw new Exception("Bu PDF şifreli görünüyor. Önce şifreyi kaldırıp tekrar deneyin.\n" + detail);
            throw new Exception("PDF sayfaları görsele dönüştürülemedi.\n" + detail);
        }

        public static int RunProcessSync(string exe, string args, out string stderr)
        {
            string stdout;
            return RunProcessSync(exe, args, out stdout, out stderr);
        }

        public static int RunProcessSync(string exe, string args, out string stdout, out string stderr)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = exe;
            psi.Arguments = args;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            using (Process p = Process.Start(psi))
            {
                Task<string> outTask = p.StandardOutput.ReadToEndAsync();
                Task<string> errTask = p.StandardError.ReadToEndAsync();
                p.WaitForExit();
                stdout = "";
                stderr = "";
                try { outTask.Wait(2000); if (outTask.IsCompleted) stdout = outTask.Result ?? ""; } catch { }
                try { errTask.Wait(2000); if (errTask.IsCompleted) stderr = errTask.Result ?? ""; } catch { }
                return p.ExitCode;
            }
        }

        private static void ZipAddText(ZipArchive zip, string entryPath, string content)
        {
            ZipArchiveEntry entry = zip.CreateEntry(entryPath, CompressionLevel.Optimal);
            using (StreamWriter sw = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
            {
                sw.Write(content);
            }
        }

        private static void ZipAddFile(ZipArchive zip, string entryPath, string srcFile)
        {
            ZipArchiveEntry entry = zip.CreateEntry(entryPath, CompressionLevel.NoCompression);
            using (Stream dst = entry.Open())
            using (FileStream src = File.OpenRead(srcFile))
            {
                src.CopyTo(dst);
            }
        }

        private sealed class SlideImageInfo
        {
            public string Path;
            public int Width;
            public int Height;
            public string MimeExt;
            public string FileExt;
        }

        public static void CreatePptxFromImages(IList<string> imagePaths, string outputPath)
        {
            if (imagePaths == null || imagePaths.Count == 0)
                throw new Exception("Sunuma eklenecek görsel bulunamadı.");

            List<string> tempFiles = new List<string>();
            List<SlideImageInfo> prepared = new List<SlideImageInfo>();
            string tempZip = outputPath + ".tmp_" + Guid.NewGuid().ToString("N");
            try
            {
                foreach (string yol in imagePaths)
                {
                    string ext = Path.GetExtension(yol).ToLowerInvariant();
                    string usePath = yol;
                    string mimeExt = (ext == ".jpg" || ext == ".jpeg" || ext == ".jfif") ? "jpeg" : "png";
                    string fileExt = (mimeExt == "jpeg") ? "jpg" : "png";
                    if (ext != ".png")
                    {
                        string tmp = Path.Combine(Path.GetTempPath(), "cevirgec_slayt_" + Guid.NewGuid().ToString("N") + "." + fileExt);
                        string err;
                        int rc = RunProcessSync(AppTools.Magick, string.Format("{0} -auto-orient -quality 92 {1}",
                            AppTools.QuoteArg(yol + "[0]"), AppTools.QuoteArg(AppTools.EscapeMagickOutPath(tmp))), out err);
                        if (rc != 0 || !File.Exists(tmp))
                            throw new Exception("Resim açılamadı: " + yol);
                        tempFiles.Add(tmp);
                        usePath = tmp;
                    }
                    Size imgSz = AppTools.GetImageDimensionsFast(usePath);
                    int w = imgSz.Width, h = imgSz.Height;
                    if (w <= 0 || h <= 0) throw new Exception("Görsel boyutu okunamadı: " + yol);
                    SlideImageInfo info = new SlideImageInfo();
                    info.Path = usePath;
                    info.Width = w;
                    info.Height = h;
                    info.MimeExt = mimeExt;
                    info.FileExt = fileExt;
                    prepared.Add(info);
                }

                // Slayt boyutu her zaman standart 16:9 Geniş Ekran (1920x1080 oranı: 13.333" x 7.5")
                const long slaytCx = 12192000L;
                const long slaytCy = 6858000L;

                int n = prepared.Count;
                using (FileStream fs = File.Create(tempZip))
                using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create, false))
                {
                    bool hasPng = false, hasJpg = false;
                    foreach (SlideImageInfo g in prepared)
                    {
                        if (g.MimeExt == "png") hasPng = true;
                        else hasJpg = true;
                    }

                    StringBuilder ct = new StringBuilder();
                    ct.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
                    ct.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
                    ct.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
                    ct.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
                    if (hasPng) ct.Append("<Default Extension=\"png\" ContentType=\"image/png\"/>");
                    if (hasJpg) ct.Append("<Default Extension=\"jpg\" ContentType=\"image/jpeg\"/>");
                    ct.Append("<Override PartName=\"/ppt/presentation.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml\"/>");
                    ct.Append("<Override PartName=\"/ppt/slideMasters/slideMaster1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slideMaster+xml\"/>");
                    ct.Append("<Override PartName=\"/ppt/slideLayouts/slideLayout1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slideLayout+xml\"/>");
                    ct.Append("<Override PartName=\"/ppt/theme/theme1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.theme+xml\"/>");
                    ct.Append("<Override PartName=\"/ppt/presProps.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presProps+xml\"/>");
                    ct.Append("<Override PartName=\"/ppt/viewProps.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.viewProps+xml\"/>");
                    ct.Append("<Override PartName=\"/ppt/tableStyles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.tableStyles+xml\"/>");
                    ct.Append("<Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\"/>");
                    ct.Append("<Override PartName=\"/docProps/app.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.extended-properties+xml\"/>");
                    for (int i = 1; i <= n; i++)
                        ct.AppendFormat("<Override PartName=\"/ppt/slides/slide{0}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slide+xml\"/>", i);
                    ct.Append("</Types>");
                    ZipAddText(zip, "[Content_Types].xml", ct.ToString());

                    ZipAddText(zip, "_rels/.rels",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"ppt/presentation.xml\"/>" +
                        "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\"/>" +
                        "<Relationship Id=\"rId3\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties\" Target=\"docProps/app.xml\"/>" +
                        "</Relationships>");

                    string nowIso = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                    ZipAddText(zip, "docProps/core.xml",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:dcterms=\"http://purl.org/dc/terms/\" xmlns:dcmitype=\"http://purl.org/dc/dcmitype/\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">" +
                        "<dc:creator>Cevirgec</dc:creator>" +
                        "<dcterms:created xsi:type=\"dcterms:W3CDTF\">" + nowIso + "</dcterms:created>" +
                        "<dcterms:modified xsi:type=\"dcterms:W3CDTF\">" + nowIso + "</dcterms:modified>" +
                        "</cp:coreProperties>");

                    ZipAddText(zip, "docProps/app.xml",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\" xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\">" +
                        "<Application>Microsoft Office PowerPoint</Application>" +
                        "<Slides>" + n + "</Slides>" +
                        "<Notes>0</Notes><HiddenSlides>0</HiddenSlides><MMClips>0</MMClips>" +
                        "<ScaleCrop>false</ScaleCrop><LinksUpToDate>false</LinksUpToDate><SharedDoc>false</SharedDoc><HyperlinksChanged>false</HyperlinksChanged>" +
                        "<AppVersion>16.0000</AppVersion></Properties>");

                    StringBuilder presRels = new StringBuilder();
                    presRels.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
                    presRels.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
                    presRels.Append("<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster\" Target=\"slideMasters/slideMaster1.xml\"/>");
                    presRels.Append("<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/presProps\" Target=\"presProps.xml\"/>");
                    presRels.Append("<Relationship Id=\"rId3\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/viewProps\" Target=\"viewProps.xml\"/>");
                    presRels.Append("<Relationship Id=\"rId4\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme\" Target=\"theme/theme1.xml\"/>");
                    presRels.Append("<Relationship Id=\"rId5\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/tableStyles\" Target=\"tableStyles.xml\"/>");

                    StringBuilder sldIdLst = new StringBuilder();
                    for (int i = 1; i <= n; i++)
                    {
                        string rid = "rId" + (i + 5);
                        int sid = 255 + i;
                        presRels.AppendFormat("<Relationship Id=\"{0}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide\" Target=\"slides/slide{1}.xml\"/>", rid, i);
                        sldIdLst.AppendFormat("<p:sldId id=\"{0}\" r:id=\"{1}\"/>", sid, rid);
                    }
                    presRels.Append("</Relationships>");
                    ZipAddText(zip, "ppt/_rels/presentation.xml.rels", presRels.ToString());

                    ZipAddText(zip, "ppt/presentation.xml",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<p:presentation xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" saveSubsetFonts=\"1\">" +
                        "<p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst>" +
                        "<p:sldIdLst>" + sldIdLst.ToString() + "</p:sldIdLst>" +
                        string.Format("<p:sldSz cx=\"{0}\" cy=\"{1}\"/>", slaytCx, slaytCy) +
                        "<p:notesSz cx=\"6858000\" cy=\"9144000\"/>" +
                        "</p:presentation>");

                    ZipAddText(zip, "ppt/presProps.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><p:presentationPr xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>");
                    ZipAddText(zip, "ppt/viewProps.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><p:viewPr xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:normalViewPr><p:restoredLeft sz=\"15620\"/><p:restoredTop sz=\"94660\"/></p:normalViewPr></p:viewPr>");
                    ZipAddText(zip, "ppt/tableStyles.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><a:tblStyleLst xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" def=\"{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}\"/>");

                    ZipAddText(zip, "ppt/theme/theme1.xml",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<a:theme xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" name=\"Office Theme\"><a:themeElements>" +
                        "<a:clrScheme name=\"Office\"><a:dk1><a:sysClr val=\"windowText\" lastClr=\"000000\"/></a:dk1><a:lt1><a:sysClr val=\"window\" lastClr=\"FFFFFF\"/></a:lt1><a:dk2><a:srgbClr val=\"1F497D\"/></a:dk2><a:lt2><a:srgbClr val=\"EEECE1\"/></a:lt2><a:accent1><a:srgbClr val=\"4F81BD\"/></a:accent1><a:accent2><a:srgbClr val=\"C0504D\"/></a:accent2><a:accent3><a:srgbClr val=\"9BBB59\"/></a:accent3><a:accent4><a:srgbClr val=\"8064A2\"/></a:accent4><a:accent5><a:srgbClr val=\"4BACC6\"/></a:accent5><a:accent6><a:srgbClr val=\"F79646\"/></a:accent6><a:hlink><a:srgbClr val=\"0000FF\"/></a:hlink><a:folHlink><a:srgbClr val=\"800080\"/></a:folHlink></a:clrScheme>" +
                        "<a:fontScheme name=\"Office\"><a:majorFont><a:latin typeface=\"Calibri\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:majorFont><a:minorFont><a:latin typeface=\"Calibri\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:minorFont></a:fontScheme>" +
                        "<a:fmtScheme name=\"Office\"><a:fillStyleLst><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:fillStyleLst>" +
                        "<a:lnStyleLst><a:ln w=\"9525\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:ln><a:ln w=\"25400\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:ln><a:ln w=\"38100\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:ln></a:lnStyleLst>" +
                        "<a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst>" +
                        "<a:bgFillStyleLst><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:bgFillStyleLst></a:fmtScheme>" +
                        "</a:themeElements><a:objectDefaults/><a:extraClrSchemeLst/></a:theme>");

                    ZipAddText(zip, "ppt/slideMasters/_rels/slideMaster1.xml.rels",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout\" Target=\"../slideLayouts/slideLayout1.xml\"/>" +
                        "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme\" Target=\"../theme/theme1.xml\"/>" +
                        "</Relationships>");

                    ZipAddText(zip, "ppt/slideMasters/slideMaster1.xml",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<p:sldMaster xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\">" +
                        "<p:cSld><p:bg><p:bgRef idx=\"1001\"><a:schemeClr val=\"bg1\"/></p:bgRef></p:bg><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr></p:spTree></p:cSld>" +
                        "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>" +
                        "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/></p:sldLayoutIdLst>" +
                        "</p:sldMaster>");

                    ZipAddText(zip, "ppt/slideLayouts/_rels/slideLayout1.xml.rels",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster\" Target=\"../slideMasters/slideMaster1.xml\"/>" +
                        "</Relationships>");

                    ZipAddText(zip, "ppt/slideLayouts/slideLayout1.xml",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<p:sldLayout xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" type=\"blank\" preserve=\"1\">" +
                        "<p:cSld name=\"Blank\"><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr></p:spTree></p:cSld>" +
                        "<p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sldLayout>");

                    for (int i = 1; i <= n; i++)
                    {
                        SlideImageInfo g = prepared[i - 1];
                        string mediaName = string.Format("image{0}.{1}", i, g.FileExt);
                        ZipAddFile(zip, "ppt/media/" + mediaName, g.Path);

                        double ratio = Math.Min((double)slaytCx / g.Width, (double)slaytCy / g.Height);
                        long picCx = (long)Math.Round(g.Width * ratio);
                        long picCy = (long)Math.Round(g.Height * ratio);
                        long offX = (long)Math.Round((slaytCx - picCx) / 2.0);
                        long offY = (long)Math.Round((slaytCy - picCy) / 2.0);

                        ZipAddText(zip, string.Format("ppt/slides/_rels/slide{0}.xml.rels", i),
                            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout\" Target=\"../slideLayouts/slideLayout1.xml\"/>" +
                            string.Format("<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"../media/{0}\"/>", mediaName) +
                            "</Relationships>");

                        ZipAddText(zip, string.Format("ppt/slides/slide{0}.xml", i),
                            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                            "<p:sld xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\">" +
                            "<p:cSld>" +
                            "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>" +
                            "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>" +
                            string.Format("<p:pic><p:nvPicPr><p:cNvPr id=\"2\" name=\"Sayfa {0}\"/><p:cNvPicPr><a:picLocks noChangeAspect=\"1\"/></p:cNvPicPr><p:nvPr/></p:nvPicPr>", i) +
                            "<p:blipFill><a:blip r:embed=\"rId2\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>" +
                            string.Format("<p:spPr><a:xfrm><a:off x=\"{0}\" y=\"{1}\"/><a:ext cx=\"{2}\" cy=\"{3}\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>", offX, offY, picCx, picCy) +
                            "</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sld>");
                    }
                }

                if (File.Exists(outputPath)) File.Delete(outputPath);
                File.Move(tempZip, outputPath);
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
                foreach (string t in tempFiles)
                {
                    try { if (File.Exists(t)) File.Delete(t); } catch { }
                }
            }
        }

        private static XmlDocument ReadZipXml(ZipArchive zip, string entryPath)
        {
            ZipArchiveEntry e = zip.GetEntry(entryPath);
            if (e == null) throw new Exception("Geçerli bir PPTX değil: " + entryPath + " yok.");
            if (e.Length > 32L * 1024L * 1024L)
                throw new Exception("PPTX içindeki XML bölümü güvenli boyut sınırını aşıyor.");
            using (Stream s = e.Open())
            {
                return AppTools.SafeLoadXml(s, true);
            }
        }

        private static void WriteZipXml(ZipArchive zip, string entryPath, XmlDocument doc)
        {
            ZipArchiveEntry old = zip.GetEntry(entryPath);
            if (old != null) old.Delete();
            ZipAddText(zip, entryPath, doc.OuterXml);
        }

        public static void AppendImagesToPptx(string sourcePptx, IList<string> imagePaths, string outputPath)
        {
            const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
            const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            const string PR = "http://schemas.openxmlformats.org/package/2006/relationships";
            const string CT = "http://schemas.openxmlformats.org/package/2006/content-types";
            const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";

            string tempZip = outputPath + ".tmp_" + Guid.NewGuid().ToString("N");
            string tempJpg = Path.Combine(Path.GetTempPath(), "cevirgec_ek_" + Guid.NewGuid().ToString("N") + ".jpg");
            File.Copy(sourcePptx, tempZip, true);
            try
            {
                File.SetAttributes(tempZip, FileAttributes.Normal);
                using (ZipArchive zip = ZipFile.Open(tempZip, ZipArchiveMode.Update))
                {
                    XmlDocument sunu = ReadZipXml(zip, "ppt/presentation.xml");
                    XmlDocument rels = ReadZipXml(zip, "ppt/_rels/presentation.xml.rels");
                    XmlDocument tipler = ReadZipXml(zip, "[Content_Types].xml");

                    XmlElement boyut = (XmlElement)sunu.GetElementsByTagName("sldSz", P)[0];
                    double cx = double.Parse(boyut.GetAttribute("cx"), CultureInfo.InvariantCulture);
                    double cy = double.Parse(boyut.GetAttribute("cy"), CultureInfo.InvariantCulture);

                    List<string> layouts = new List<string>();
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        if (Regex.IsMatch(e.FullName, @"^ppt/slideLayouts/[^/]+\.xml$"))
                            layouts.Add(e.FullName);
                    }
                    layouts.Sort(StringComparer.OrdinalIgnoreCase);
                    if (layouts.Count == 0) throw new Exception("Sunumda slayt düzeni bulunamadı.");

                    string chosenLayout = null;
                    foreach (string l in layouts)
                    {
                        if (ReadZipXml(zip, l).DocumentElement.GetAttribute("type") == "blank")
                        {
                            chosenLayout = l;
                            break;
                        }
                    }
                    if (chosenLayout == null) chosenLayout = layouts[0];

                    XmlNode listeNode = sunu.GetElementsByTagName("sldIdLst", P)[0];
                    if (listeNode == null)
                    {
                        listeNode = sunu.CreateElement("p", "sldIdLst", P);
                        sunu.DocumentElement.InsertBefore(listeNode, boyut);
                    }

                    int no = 0;
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        Match m = Regex.Match(e.FullName, @"^ppt/slides/slide(\d+)\.xml$");
                        if (m.Success) no = Math.Max(no, int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
                    }

                    long kimlik = 255L;
                    foreach (XmlElement n in sunu.GetElementsByTagName("sldId", P))
                    {
                        if (n.HasAttribute("id"))
                            kimlik = Math.Max(kimlik, long.Parse(n.GetAttribute("id"), CultureInfo.InvariantCulture));
                    }

                    bool hasJpgExt = false;
                    bool hasPngExt = false;
                    foreach (XmlNode child in tipler.DocumentElement.ChildNodes)
                    {
                        XmlElement el = child as XmlElement;
                        if (el != null)
                        {
                            string exAttr = el.GetAttribute("Extension");
                            if (string.Equals(exAttr, "jpg", StringComparison.OrdinalIgnoreCase)) hasJpgExt = true;
                            if (string.Equals(exAttr, "png", StringComparison.OrdinalIgnoreCase)) hasPngExt = true;
                        }
                    }
                    if (!hasJpgExt)
                    {
                        XmlElement t = tipler.CreateElement("Default", CT);
                        t.SetAttribute("Extension", "jpg");
                        t.SetAttribute("ContentType", "image/jpeg");
                        tipler.DocumentElement.PrependChild(t);
                    }
                    if (!hasPngExt)
                    {
                        XmlElement tPng = tipler.CreateElement("Default", CT);
                        tPng.SetAttribute("Extension", "png");
                        tPng.SetAttribute("ContentType", "image/png");
                        tipler.DocumentElement.PrependChild(tPng);
                    }

                    XmlNodeList sections = sunu.GetElementsByTagName("section", P14);

                    foreach (string yol in imagePaths)
                    {
                        string inExt = (Path.GetExtension(yol) ?? "").ToLowerInvariant();
                        bool keepPng = (inExt == ".png" || inExt == ".webp" || inExt == ".gif");
                        string workImg = keepPng ? Path.ChangeExtension(tempJpg, ".png") : tempJpg;
                        string err;
                        int rc = keepPng
                            ? RunProcessSync(AppTools.Magick,
                                string.Format("{0} -auto-orient -resize \"3840x3840>\" {1}",
                                    AppTools.QuoteArg(yol + "[0]"), AppTools.QuoteArg(AppTools.EscapeMagickOutPath(workImg))),
                                out err)
                            : RunProcessSync(AppTools.Magick,
                                string.Format("{0} -auto-orient -resize \"3840x3840>\" -quality 92 {1}",
                                    AppTools.QuoteArg(yol + "[0]"), AppTools.QuoteArg(AppTools.EscapeMagickOutPath(workImg))),
                                out err);
                        if (rc != 0 || !File.Exists(workImg))
                            throw new Exception("Resim açılamadı: " + yol);

                        Size imgSz = AppTools.GetImageDimensionsFast(workImg);
                        int imgW = imgSz.Width, imgH = imgSz.Height;
                        if (imgW <= 0 || imgH <= 0) throw new Exception("Resim boyutu okunamadı: " + yol);

                        double ratio = Math.Min(cx / imgW, cy / imgH);
                        long w = (long)(imgW * ratio);
                        long h = (long)(imgH * ratio);
                        long x = (long)((cx - w) / 2.0);
                        long y = (long)((cy - h) / 2.0);

                        no++;
                        kimlik++;
                        string rid = "rIdCv" + no;
                        string mediaName = "cevirgec_" + Guid.NewGuid().ToString("N") + (keepPng ? ".png" : ".jpg");
                        ZipAddFile(zip, "ppt/media/" + mediaName, workImg);
                        if (keepPng) { try { File.Delete(workImg); } catch { } }

                        ZipAddText(zip, string.Format("ppt/slides/slide{0}.xml", no),
                            string.Format("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><p:sld xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"{0}\" xmlns:p=\"{1}\"><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/><p:pic><p:nvPicPr><p:cNvPr id=\"2\" name=\"Foto {2}\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rId2\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr><a:xfrm><a:off x=\"{3}\" y=\"{4}\"/><a:ext cx=\"{5}\" cy=\"{6}\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic></p:spTree></p:cSld></p:sld>",
                                R, P, no, x, y, w, h));

                        ZipAddText(zip, string.Format("ppt/slides/_rels/slide{0}.xml.rels", no),
                            string.Format("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"{0}\"><Relationship Id=\"rId1\" Type=\"{1}/slideLayout\" Target=\"/{2}\"/><Relationship Id=\"rId2\" Type=\"{1}/image\" Target=\"../media/{3}\"/></Relationships>",
                                PR, R, chosenLayout, mediaName));

                        XmlElement rel = rels.CreateElement("Relationship", PR);
                        rel.SetAttribute("Id", rid);
                        rel.SetAttribute("Type", R + "/slide");
                        rel.SetAttribute("Target", string.Format("slides/slide{0}.xml", no));
                        rels.DocumentElement.AppendChild(rel);

                        XmlElement sid = sunu.CreateElement("p", "sldId", P);
                        sid.SetAttribute("id", kimlik.ToString(CultureInfo.InvariantCulture));
                        XmlAttribute at = sunu.CreateAttribute("r", "id", R);
                        at.Value = rid;
                        sid.Attributes.Append(at);
                        listeNode.AppendChild(sid);

                        if (sections.Count > 0)
                        {
                            XmlElement lastSec = (XmlElement)sections[sections.Count - 1];
                            XmlNodeList secLst = lastSec.GetElementsByTagName("sldIdLst", P14);
                            if (secLst.Count > 0)
                            {
                                XmlElement b = sunu.CreateElement("p14", "sldId", P14);
                                b.SetAttribute("id", kimlik.ToString(CultureInfo.InvariantCulture));
                                secLst[0].AppendChild(b);
                            }
                        }

                        XmlElement ov = tipler.CreateElement("Override", CT);
                        ov.SetAttribute("PartName", string.Format("/ppt/slides/slide{0}.xml", no));
                        ov.SetAttribute("ContentType", "application/vnd.openxmlformats-officedocument.presentationml.slide+xml");
                        tipler.DocumentElement.AppendChild(ov);
                    }

                    WriteZipXml(zip, "ppt/presentation.xml", sunu);
                    WriteZipXml(zip, "ppt/_rels/presentation.xml.rels", rels);
                    WriteZipXml(zip, "[Content_Types].xml", tipler);
                }

                if (File.Exists(outputPath)) File.Delete(outputPath);
                File.Move(tempZip, outputPath);
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
                try { if (File.Exists(tempJpg)) File.Delete(tempJpg); } catch { }
            }
        }

        public static CoverInfo PrepareMp3Cover(string audioPath, string targetPng, string customCoverPath)
        {
            // 1) Gömülü albüm kapağı
            if (!string.IsNullOrEmpty(AppTools.Ffmpeg))
            {
                try
                {
                    string err;
                    int rc = RunProcessSync(AppTools.Ffmpeg,
                        string.Format("-nostdin -loglevel error -y -i {0} -map 0:v:0 -an -frames:v 1 -c:v png {1}",
                            AppTools.QuoteArg(audioPath), AppTools.QuoteArg(targetPng)),
                        out err);
                    if (rc == 0 && File.Exists(targetPng) && new FileInfo(targetPng).Length > 0)
                    {
                        CoverInfo ci = new CoverInfo();
                        ci.Path = targetPng;
                        ci.SourceName = "Gömülü albüm kapağı";
                        ci.Ready1080p = false;
                        return ci;
                    }
                    if (File.Exists(targetPng)) File.Delete(targetPng);
                }
                catch { }
            }

            // 2) Stüdyo > Ses seçili görseli
            if (!string.IsNullOrEmpty(customCoverPath) && File.Exists(customCoverPath))
            {
                CoverInfo ci = new CoverInfo();
                ci.Path = customCoverPath;
                ci.SourceName = "Seçili görsel";
                ci.Ready1080p = false;
                return ci;
            }

            // 3) Uygulama logosu
            string logoSource = null;
            string balonLogo = Path.Combine(AppTools.AppDir, "balon.png");
            string icoLogo = Path.Combine(AppTools.AppDir, "logo.ico");
            if (File.Exists(balonLogo)) logoSource = balonLogo;
            else if (File.Exists(icoLogo)) logoSource = icoLogo + "[0]";
            if (!string.IsNullOrEmpty(logoSource) && !string.IsNullOrEmpty(AppTools.Magick))
            {
                try
                {
                    string err;
                    int rc = RunProcessSync(AppTools.Magick,
                        string.Format("{0} -size 1920x1080 \"xc:#0e121e\" ( {1} -auto-orient -resize \"520x520>\" ) -gravity center -composite {2}",
                            AppTools.MagickLimits(), AppTools.QuoteArg(logoSource), AppTools.QuoteArg(AppTools.EscapeMagickOutPath(targetPng))),
                        out err);
                    if (rc == 0 && File.Exists(targetPng) && new FileInfo(targetPng).Length > 0)
                    {
                        CoverInfo ci = new CoverInfo();
                        ci.Path = targetPng;
                        ci.SourceName = "Uygulama logosu";
                        ci.Ready1080p = true;
                        return ci;
                    }
                }
                catch { }
            }
            return null;
        }

        public static bool CanStreamCopyToMp4(string videoPath)
        {
            if (string.IsNullOrEmpty(AppTools.Ffprobe)) return false;
            try
            {
                string stdout, stderr;
                int rc = RunProcessSync(AppTools.Ffprobe,
                    string.Format("-v error -show_entries \"stream=codec_type,codec_name,pix_fmt\" -of json {0}", AppTools.QuoteArg(videoPath)),
                    out stdout, out stderr);
                if (rc != 0 || string.IsNullOrWhiteSpace(stdout)) return false;

                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(stdout);
                if (root == null || !root.ContainsKey("streams")) return false;
                System.Collections.IList streams = root["streams"] as System.Collections.IList;
                if (streams == null) return false;

                int videoCount = 0;
                bool videoOk = false;
                foreach (object item in streams)
                {
                    Dictionary<string, object> st = item as Dictionary<string, object>;
                    if (st == null) continue;
                    string ctype = st.ContainsKey("codec_type") && st["codec_type"] != null ? st["codec_type"].ToString() : "";
                    string cname = st.ContainsKey("codec_name") && st["codec_name"] != null ? st["codec_name"].ToString() : "";
                    string pfmt = st.ContainsKey("pix_fmt") && st["pix_fmt"] != null ? st["pix_fmt"].ToString() : "";
                    if (ctype == "video")
                    {
                        videoCount++;
                        videoOk = (cname == "h264" && pfmt == "yuv420p");
                    }
                    else if (ctype == "audio")
                    {
                        if (cname != "aac" && cname != "mp3") return false;
                    }
                }
                return (videoCount == 1 && videoOk);
            }
            catch { return false; }
        }

        /// <summary>
        /// Ayrı süreçte (-ofis) çalışan güvenli Microsoft Office dönüştürücüsü.
        /// PowerShell veya Unblock-File kullanmadan doğrudan yerel C# COM otomasyonu yapar.
        /// </summary>
        /// <summary>
        /// Word belgesini yorum/izleme balonlarını gizleyerek ve baskı kalitesinde (vektörel, eksik fontları bitmapleyerek)
        /// tablo ve yazı kayması olmadan birebir PDF'ye aktarır.
        /// </summary>
        private static void ExportWordDocumentToPdf(dynamic doc, string outputPath)
        {
            try { doc.ShowRevisions = false; } catch { }
            try { doc.PrintRevisions = false; } catch { }
            try
            {
                dynamic win = doc.ActiveWindow;
                if (win != null)
                {
                    dynamic view = win.View;
                    if (view != null)
                    {
                        try { view.RevisionsView = 0; } catch { } // wdRevisionsViewFinal = 0
                        try { view.ShowRevisionsAndComments = false; } catch { }
                        try { view.ShowComments = false; } catch { }
                    }
                }
            }
            catch { }

            try
            {
                doc.ExportAsFixedFormat(
                    outputPath,
                    17,    // wdExportFormatPDF
                    false, // OpenAfterExport
                    0,     // wdExportOptimizeForPrint (yüksek baskı kalitesi)
                    0,     // wdExportAllDocument
                    1,     // From
                    1,     // To
                    0,     // wdExportDocumentContent (yorum/balon kenar boşluğu olmadan birebir)
                    true,  // IncludeDocProps
                    true,  // KeepIRM
                    1,     // wdExportCreateHeadingBookmarks
                    true,  // DocStructureTags
                    true,  // BitmapMissingFonts (eksik yazı tiplerinde tablo/düzen kaymasını önler)
                    false  // UseISO19005_1
                );
            }
            catch
            {
                doc.ExportAsFixedFormat(outputPath, 17);
            }
        }

        public static int RunOfficeWorker(string sourcePath, string outputPath, string targetExt, string tracePath)
        {
            int exitCode = 1;
            dynamic app = null;
            dynamic doc = null;
            object savedSecurity = null;
            string program = null;

            try
            {
                try { Console.OutputEncoding = Encoding.UTF8; } catch { }
                string ext = Path.GetExtension(sourcePath).ToLowerInvariant();
                string uz = targetExt.ToLowerInvariant();

                if (((ext == ".docx" || ext == ".doc" || ext == ".rtf") && uz == "pdf") || (ext == ".pdf" && uz == "docx")) program = "WINWORD";
                else if ((ext == ".xlsx" || ext == ".xls" || ext == ".csv") && uz == "pdf") program = "EXCEL";
                else if ((ext == ".pptx" || ext == ".ppt") && (uz == "pdf" || uz == "png" || uz == "jpg" || uz == "pngslides")) program = "POWERPNT";
                else throw new Exception("Bu dönüştürme desteklenmiyor.");

                // Saf akış kopyalaması: kaynak dosya kilitli olsa bile okunur ve temiz geçici kopya oluşturulur
                string tempDir = tracePath + ".d";
                Directory.CreateDirectory(tempDir);
                string copyPath = Path.Combine(tempDir, Path.GetFileName(sourcePath));
                using (FileStream src = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (FileStream dst = File.Create(copyPath))
                {
                    src.CopyTo(dst);
                }

                // Mevcut Office süreçlerini kaydet (zaman aşımında yalnızca bizim başlattığımız kapanır)
                List<string> traceLines = new List<string>();
                traceLines.Add(program);
                foreach (Process p in Process.GetProcessesByName(program))
                {
                    traceLines.Add(p.Id.ToString(CultureInfo.InvariantCulture));
                    p.Dispose();
                }
                File.WriteAllLines(tracePath, traceLines.ToArray(), Encoding.UTF8);

                if (program == "WINWORD")
                {
                    Type t = Type.GetTypeFromProgID("Word.Application");
                    if (t == null) throw new Exception("Microsoft Word kurulu değil.");
                    app = Activator.CreateInstance(t);
                    app.DisplayAlerts = 0;
                    app.AutomationSecurity = 3; // Makrolar güvenlik için zorla devre dışı
                    doc = app.Documents.Open(copyPath, false, true, false, "-");
                    if (uz == "docx")
                    {
                        try { doc.SaveAs2(outputPath, 16); } // wdFormatXMLDocument = 16
                        catch { doc.SaveAs(outputPath, 16); }
                    }
                    else
                    {
                        ExportWordDocumentToPdf(doc, outputPath);
                    }
                }
                else if (program == "EXCEL")
                {
                    Type t = Type.GetTypeFromProgID("Excel.Application");
                    if (t == null) throw new Exception("Microsoft Excel kurulu değil.");
                    app = Activator.CreateInstance(t);
                    app.DisplayAlerts = false;
                    app.AutomationSecurity = 3;
                    object miss = Type.Missing;
                    if (ext == ".csv")
                        doc = app.Workbooks.Open(copyPath, 0, true, miss, miss, miss, miss, miss, miss, miss, miss, miss, miss, true);
                    else
                        doc = app.Workbooks.Open(copyPath, 0, true, miss, "-");
                    doc.ExportAsFixedFormat(0, outputPath); // xlTypePDF = 0
                }
                else
                {
                    Type t = Type.GetTypeFromProgID("PowerPoint.Application");
                    if (t == null) throw new Exception("Microsoft PowerPoint kurulu değil.");
                    app = Activator.CreateInstance(t);
                    savedSecurity = app.AutomationSecurity;
                    app.AutomationSecurity = 3;
                    doc = app.Presentations.Open(copyPath, -1, 0, 0);
                    if (uz == "pdf") doc.SaveAs(outputPath, 32); // ppSaveAsPDF = 32
                    else if (uz == "pngslides")
                    {
                        Directory.CreateDirectory(outputPath);
                        float sw = 960f, sh = 540f;
                        try { sw = (float)doc.PageSetup.SlideWidth; sh = (float)doc.PageSetup.SlideHeight; } catch { }
                        int wPx = 1920;
                        int hPx = (sw > 1f && sh > 1f) ? Math.Max(200, (int)Math.Round(1920.0 * sh / sw)) : 1080;
                        int sc = (int)doc.Slides.Count;
                        for (int si = 1; si <= sc; si++)
                        {
                            string sf = Path.Combine(outputPath, string.Format("slayt_{0:D4}.png", si));
                            doc.Slides[si].Export(sf, "PNG", wPx, hPx);
                        }
                    }
                    else doc.Export(outputPath, uz.ToUpperInvariant());
                }
                exitCode = 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
            }
            finally
            {
                if (doc != null)
                {
                    try
                    {
                        if (program == "POWERPNT") doc.Close();
                        else doc.Close(false);
                    }
                    catch { }
                    try { Marshal.FinalReleaseComObject(doc); } catch { }
                }
                if (app != null)
                {
                    try
                    {
                        if (savedSecurity != null) app.AutomationSecurity = savedSecurity;
                        bool keepOpen = (program == "POWERPNT" && (int)app.Presentations.Count > 0);
                        if (!keepOpen) app.Quit();
                    }
                    catch { }
                    try { Marshal.FinalReleaseComObject(app); } catch { }
                }
            }
            return exitCode;
        }

        public sealed class MergeSpecItem
        {
            public string path { get; set; }
            public string pages { get; set; }
            public int totalPages { get; set; }
        }

        public sealed class OrderedMergeItem
        {
            public string path;
            public int page;
        }

        public sealed class PptxExactRequest
        {
            public List<OrderedMergeItem> exactOrder;
        }

        public sealed class WordMergeItem
        {
            public string path;
            public string pageRanges;
        }

        public sealed class WordMergeSpec
        {
            public List<WordMergeItem> items;
            public List<OrderedMergeItem> exactOrder;
            public bool pageBreak;
            public bool exportPdf;
        }

        public static List<int> ParsePageRanges(string expr, int maxPage)
        {
            List<int> result = new List<int>();
            if (maxPage <= 0) return result;
            string s = (expr ?? "").Trim();
            if (string.IsNullOrEmpty(s) ||
                string.Equals(s, "tümü", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s, "tumu", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s, "all", StringComparison.OrdinalIgnoreCase) ||
                s == "*")
            {
                for (int i = 1; i <= maxPage; i++) result.Add(i);
                return result;
            }

            string[] parts = s.Split(new char[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in parts)
            {
                string part = raw.Trim();
                int dash = part.IndexOf('-');
                if (dash > 0)
                {
                    int a, b;
                    if (!int.TryParse(part.Substring(0, dash).Trim(), out a) ||
                        !int.TryParse(part.Substring(dash + 1).Trim(), out b))
                        throw new Exception("Geçersiz sayfa aralığı: " + part);
                    if (a < 1 || b < 1 || a > maxPage || b > maxPage)
                        throw new Exception(string.Format("Sayfa numarası 1–{0} arasında olmalı: {1}", maxPage, part));
                    if (a <= b)
                    {
                        for (int i = a; i <= b; i++) result.Add(i);
                    }
                    else
                    {
                        for (int i = a; i >= b; i--) result.Add(i);
                    }
                }
                else
                {
                    int n;
                    if (!int.TryParse(part, out n))
                        throw new Exception("Geçersiz sayfa numarası: " + part);
                    if (n < 1 || n > maxPage)
                        throw new Exception(string.Format("Sayfa numarası 1–{0} arasında olmalı: {1}", maxPage, part));
                    result.Add(n);
                }
            }
            return result;
        }

        public static string FormatPageRanges(List<int> pages)
        {
            if (pages == null || pages.Count == 0) return "";
            StringBuilder sb = new StringBuilder();
            int i = 0;
            while (i < pages.Count)
            {
                int start = pages[i];
                int end = start;
                while (i + 1 < pages.Count && pages[i + 1] == end + 1)
                {
                    i++;
                    end = pages[i];
                }
                if (sb.Length > 0) sb.Append(", ");
                if (start == end) sb.Append(start);
                else sb.Append(start).Append("-").Append(end);
                i++;
            }
            return sb.ToString();
        }

        public static string ToQpdfRangeArg(List<int> pages)
        {
            StringBuilder sb = new StringBuilder();
            int i = 0;
            while (i < pages.Count)
            {
                int start = pages[i];
                int end = start;
                while (i + 1 < pages.Count && pages[i + 1] == end + 1)
                {
                    i++;
                    end = pages[i];
                }
                if (sb.Length > 0) sb.Append(',');
                if (start == end) sb.Append(start);
                else sb.Append(start).Append('-').Append(end);
                i++;
            }
            return sb.ToString();
        }

        public static List<int[]> GroupContiguousRanges(List<int> pages)
        {
            List<int[]> ranges = new List<int[]>();
            if (pages == null || pages.Count == 0) return ranges;
            int i = 0;
            while (i < pages.Count)
            {
                int start = pages[i];
                int end = start;
                while (i + 1 < pages.Count && pages[i + 1] == end + 1)
                {
                    i++;
                    end = pages[i];
                }
                ranges.Add(new int[] { start, end });
                i++;
            }
            return ranges;
        }

        public static int GetPdfPageCount(string pdfPath)
        {
            if (!string.IsNullOrEmpty(AppTools.Qpdf))
            {
                try
                {
                    string stdout, stderr;
                    int rc = RunProcessSync(AppTools.Qpdf, "--show-npages " + AppTools.QuoteArg(pdfPath), out stdout, out stderr);
                    int n;
                    if (rc == 0 && int.TryParse((stdout ?? "").Trim(), out n) && n > 0) return n;
                }
                catch { }
            }
            if (IsWinRtPdfAvailable())
            {
                FileStream fs = null;
                IDisposable ras = null;
                try
                {
                    fs = File.OpenRead(pdfPath);
                    object rasObj = _asRandomAccessStream.Invoke(null, new object[] { fs });
                    ras = rasObj as IDisposable;
                    MethodInfo loadMethod = null;
                    foreach (MethodInfo m in _pdfDocType.GetMethods(BindingFlags.Public | BindingFlags.Static))
                    {
                        if (m.Name == "LoadFromStreamAsync" && m.GetParameters().Length == 1)
                        {
                            loadMethod = m;
                            break;
                        }
                    }
                    object doc = WaitWinRtOp(loadMethod.Invoke(null, new object[] { rasObj }), _pdfDocType);
                    uint pageCount = (uint)_pdfDocType.GetProperty("PageCount").GetValue(doc, null);
                    return (int)pageCount;
                }
                catch { }
                finally
                {
                    if (ras != null) ras.Dispose();
                    if (fs != null) fs.Dispose();
                }
            }
            throw new Exception("PDF sayfa sayısı okunamadı (şifreli veya bozuk olabilir): " + Path.GetFileName(pdfPath));
        }

        public static Bitmap RenderPdfSinglePageThumbnail(string pdfPath, int pageIndexZeroBased, int maxSide)
        {
            if (!IsWinRtPdfAvailable()) return null;
            FileStream fs = null;
            IDisposable ras = null;
            try
            {
                fs = File.OpenRead(pdfPath);
                object rasObj = _asRandomAccessStream.Invoke(null, new object[] { fs });
                ras = rasObj as IDisposable;
                MethodInfo loadMethod = null;
                foreach (MethodInfo m in _pdfDocType.GetMethods(BindingFlags.Public | BindingFlags.Static))
                {
                    if (m.Name == "LoadFromStreamAsync" && m.GetParameters().Length == 1)
                    {
                        loadMethod = m;
                        break;
                    }
                }
                object doc = WaitWinRtOp(loadMethod.Invoke(null, new object[] { rasObj }), _pdfDocType);
                uint pageCount = (uint)_pdfDocType.GetProperty("PageCount").GetValue(doc, null);
                if (pageIndexZeroBased < 0 || pageIndexZeroBased >= (int)pageCount) return null;

                MethodInfo getPageMethod = _pdfDocType.GetMethod("GetPage", new Type[] { typeof(uint) });
                object page = getPageMethod.Invoke(doc, new object[] { (uint)pageIndexZeroBased });
                IDisposable pageDisp = page as IDisposable;
                IDisposable memDisp = null;
                Stream netRead = null;
                try
                {
                    object sizeObj = page.GetType().GetProperty("Size").GetValue(page, null);
                    double pw = Convert.ToDouble(sizeObj.GetType().GetProperty("Width").GetValue(sizeObj, null), CultureInfo.InvariantCulture);
                    double ph = Convert.ToDouble(sizeObj.GetType().GetProperty("Height").GetValue(sizeObj, null), CultureInfo.InvariantCulture);
                    double largest = Math.Max(pw, ph);
                    if (largest <= 0) largest = 792.0;
                    double scale = Math.Min(1.5, maxSide / largest);

                    object opts = Activator.CreateInstance(_pdfOptsType);
                    _pdfOptsType.GetProperty("DestinationWidth").SetValue(opts, (uint)Math.Max(1, (int)Math.Round(pw * scale)), null);
                    _pdfOptsType.GetProperty("DestinationHeight").SetValue(opts, (uint)Math.Max(1, (int)Math.Round(ph * scale)), null);
                    _pdfOptsType.GetProperty("BackgroundColor").SetValue(opts, _uiColorsType.GetProperty("White").GetValue(null, null), null);

                    object memStream = Activator.CreateInstance(_memStreamType);
                    memDisp = memStream as IDisposable;
                    MethodInfo renderMethod = null;
                    foreach (MethodInfo m in page.GetType().GetMethods())
                    {
                        if (m.Name == "RenderToStreamAsync" && m.GetParameters().Length == 2)
                        {
                            renderMethod = m;
                            break;
                        }
                    }
                    WaitWinRtAction(renderMethod.Invoke(page, new object[] { memStream, opts }));
                    _memStreamType.GetMethod("Seek").Invoke(memStream, new object[] { (ulong)0 });
                    netRead = (Stream)_asStreamForRead.Invoke(null, new object[] { memStream });
                    using (MemoryStream ms = new MemoryStream())
                    {
                        netRead.CopyTo(ms);
                        ms.Position = 0;
                        using (Image tmp = Image.FromStream(ms))
                            return new Bitmap(tmp);
                    }
                }
                finally
                {
                    if (netRead != null) netRead.Dispose();
                    if (memDisp != null) memDisp.Dispose();
                    if (pageDisp != null) pageDisp.Dispose();
                }
            }
            catch { return null; }
            finally
            {
                if (ras != null) ras.Dispose();
                if (fs != null) fs.Dispose();
            }
        }

        public static void MergePdfsByExactOrder(List<OrderedMergeItem> order, string outputPath)
        {
            if (order == null || order.Count == 0)
                throw new Exception("Hiçbir sayfa seçilmedi.");

            // 1) qpdf varsa kayipsiz (vektorel) PDF birlestirme / kirpma yap
            if (!string.IsNullOrEmpty(AppTools.Qpdf))
            {
                // Ardışık aynı dosyaya ait sayfaları tek argümanda birleştir (hızlı ve kısa komut satırı)
                StringBuilder args = new StringBuilder();
                args.Append("--empty --pages");
                int i = 0;
                while (i < order.Count)
                {
                    string curPath = order[i].path;
                    List<int> batch = new List<int>();
                    while (i < order.Count && string.Equals(order[i].path, curPath, StringComparison.OrdinalIgnoreCase))
                    {
                        batch.Add(order[i].page);
                        i++;
                    }
                    args.Append(' ').Append(AppTools.QuoteArg(curPath));
                    args.Append(' ').Append(ToQpdfRangeArg(batch));
                }
                args.Append(" -- ").Append(AppTools.QuoteArg(outputPath));

                string stdout, stderr;
                int rc = RunProcessSync(AppTools.Qpdf, args.ToString(), out stdout, out stderr);
                if ((rc != 0 && rc != 3) || !File.Exists(outputPath) || new FileInfo(outputPath).Length == 0)
                {
                    try { if (File.Exists(outputPath)) File.Delete(outputPath); } catch { }
                    string msg = string.IsNullOrWhiteSpace(stderr) ? ("qpdf çıkış kodu: " + rc) : stderr.Trim();
                    throw new Exception("PDF birleştirme başarısız oldu:\n" + msg);
                }
                return;
            }

            // 2) qpdf kurulu degilse Windows Yerlesik WinRT PDF + ImageMagick ile yedek yuksek cozunurluklu kirpma/birlestirme
            if (IsWinRtPdfAvailable() && !string.IsNullOrEmpty(AppTools.Magick))
            {
                string tmpDir = Path.Combine(Path.GetTempPath(), "cevirgec_pdf_fb_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tmpDir);
                try
                {
                    List<string> pageImgs = new List<string>();
                    for (int k = 0; k < order.Count; k++)
                    {
                        OrderedMergeItem it = order[k];
                        using (Bitmap bmp = RenderPdfSinglePageThumbnail(it.path, Math.Max(0, it.page - 1), 1920))
                        {
                            if (bmp == null)
                                throw new Exception("PDF sayfası okunamadı: " + Path.GetFileName(it.path) + " (Sayfa " + it.page + ")");
                            string pPng = Path.Combine(tmpDir, string.Format("p_{0:D4}.png", k + 1));
                            bmp.Save(pPng, System.Drawing.Imaging.ImageFormat.Png);
                            pageImgs.Add(pPng);
                        }
                    }

                    StringBuilder sb = new StringBuilder();
                    sb.Append(AppTools.MagickLimits()).Append(" ");
                    foreach (string img in pageImgs)
                        sb.Append(AppTools.QuoteArg(img)).Append(" ");
                    sb.Append("-compress Zip ").Append(AppTools.QuoteArg(AppTools.EscapeMagickOutPath(outputPath)));

                    string err;
                    int rc = RunProcessSync(AppTools.Magick, sb.ToString(), out err);
                    if (rc != 0 || !File.Exists(outputPath) || new FileInfo(outputPath).Length == 0)
                    {
                        try { if (File.Exists(outputPath)) File.Delete(outputPath); } catch { }
                        throw new Exception("PDF oluşturulamadı:\n" + (string.IsNullOrWhiteSpace(err) ? ("ImageMagick kodu: " + rc) : err.Trim()));
                    }
                    return;
                }
                finally
                {
                    try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
                }
            }

            throw new Exception("PDF birleştirme/kırpma için qpdf bulunamadı.\nLütfen Çevirgeç'i resmi kurulum paketi (Cevirgec-Kurulum.exe) ile yeniden kurun.");
        }

        public static void MergePdfsLossless(List<MergeSpecItem> items, string outputPath)
        {
            List<OrderedMergeItem> flat = new List<OrderedMergeItem>();
            if (items != null)
            {
                foreach (MergeSpecItem it in items)
                {
                    List<int> selected = ParsePageRanges(it.pages, it.totalPages);
                    foreach (int p in selected)
                        flat.Add(new OrderedMergeItem { path = it.path, page = p });
                }
            }
            MergePdfsByExactOrder(flat, outputPath);
        }

        public static List<string> GetPptxSlidesInfo(string pptxPath)
        {
            List<string> titles = new List<string>();
            string ext = Path.GetExtension(pptxPath).ToLowerInvariant();
            if (ext != ".pptx")
                throw new Exception("Önizleme yalnızca .pptx dosyalarında desteklenir (.ppt için doğrudan dönüştürün).");

            using (FileStream fs = new FileStream(pptxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                ZipArchiveEntry presEntry = zip.GetEntry("ppt/presentation.xml");
                ZipArchiveEntry relsEntry = zip.GetEntry("ppt/_rels/presentation.xml.rels");
                if (presEntry == null || relsEntry == null)
                    throw new Exception("Geçerli bir PPTX dosyası değil.");

                if (presEntry.Length > 32L * 1024L * 1024L || relsEntry.Length > 16L * 1024L * 1024L)
                    throw new Exception("PPTX üst verisi güvenli boyut sınırını aşıyor.");

                Dictionary<string, string> relMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                XmlDocument relsDoc;
                using (Stream s = relsEntry.Open()) relsDoc = AppTools.SafeLoadXml(s, false);
                foreach (XmlNode n in relsDoc.DocumentElement.ChildNodes)
                {
                    if (n.LocalName == "Relationship" && n.Attributes != null)
                    {
                        XmlAttribute idAttr = n.Attributes["Id"];
                        XmlAttribute tgtAttr = n.Attributes["Target"];
                        if (idAttr != null && tgtAttr != null)
                            relMap[idAttr.Value] = tgtAttr.Value;
                    }
                }

                XmlDocument presDoc;
                using (Stream s = presEntry.Open()) presDoc = AppTools.SafeLoadXml(s, false);
                XmlNamespaceManager nsm = new XmlNamespaceManager(presDoc.NameTable);
                nsm.AddNamespace("p", "http://schemas.openxmlformats.org/presentationml/2006/main");
                nsm.AddNamespace("r", "http://schemas.openxmlformats.org/officeDocument/2006/relationships");
                XmlNodeList sldIds = presDoc.SelectNodes("//p:sldIdLst/p:sldId", nsm);
                if (sldIds == null) return titles;

                int idx = 1;
                foreach (XmlNode node in sldIds)
                {
                    string label = "Slayt " + idx;
                    XmlAttribute rid = node.Attributes != null ? node.Attributes["r:id"] : null;
                    if (rid != null && relMap.ContainsKey(rid.Value))
                    {
                        string tgt = relMap[rid.Value].Replace('\\', '/').TrimStart('/');
                        if (!tgt.StartsWith("ppt/", StringComparison.OrdinalIgnoreCase)) tgt = "ppt/" + tgt;
                        ZipArchiveEntry slideEntry = zip.GetEntry(tgt);
                        if (slideEntry != null && slideEntry.Length <= 16L * 1024L * 1024L)
                        {
                            try
                            {
                                XmlDocument sdoc;
                                using (Stream ss = slideEntry.Open()) sdoc = AppTools.SafeLoadXml(ss, false);
                                XmlNodeList textNodes = sdoc.GetElementsByTagName("a:t");
                                StringBuilder snippet = new StringBuilder();
                                foreach (XmlNode tn in textNodes)
                                {
                                    string t = (tn.InnerText ?? "").Trim();
                                    if (t.Length == 0) continue;
                                    if (snippet.Length > 0) snippet.Append(' ');
                                    snippet.Append(t);
                                    if (snippet.Length >= 55) break;
                                }
                                if (snippet.Length > 0)
                                {
                                    string txt = snippet.ToString();
                                    if (txt.Length > 55) txt = txt.Substring(0, 52) + "…";
                                    label = string.Format("Slayt {0} — {1}", idx, txt);
                                }
                            }
                            catch { }
                        }
                    }
                    titles.Add(label);
                    idx++;
                }
            }
            return titles;
        }

        public static int RunPptxMergeWorker(string specPath, string outputPath, string tracePath)
        {
            int exitCode = 1;
            dynamic app = null;
            dynamic dest = null;
            object savedSecurity = null;
            string tempDir = tracePath + ".d";

            try
            {
                try { Console.OutputEncoding = Encoding.UTF8; } catch { }
                FileInfo specFi = new FileInfo(specPath);
                if (!specFi.Exists || specFi.Length > 10L * 1024L * 1024L)
                    throw new Exception("Geçersiz veya aşırı büyük birleştirme tanım dosyası.");
                string rawJson = File.ReadAllText(specPath, Encoding.UTF8).Trim();
                JavaScriptSerializer ser = new JavaScriptSerializer();

                List<OrderedMergeItem> exact = new List<OrderedMergeItem>();
                if (rawJson.StartsWith("{"))
                {
                    PptxExactRequest req = ser.Deserialize<PptxExactRequest>(rawJson);
                    if (req != null && req.exactOrder != null) exact = req.exactOrder;
                }
                else
                {
                    List<MergeSpecItem> items = ser.Deserialize<List<MergeSpecItem>>(rawJson);
                    if (items != null)
                    {
                        foreach (MergeSpecItem it in items)
                        {
                            foreach (int p in ParsePageRanges(it.pages, it.totalPages))
                                exact.Add(new OrderedMergeItem { path = it.path, page = p });
                        }
                    }
                }
                if (exact.Count == 0) throw new Exception("Hiçbir slayt seçilmedi.");

                Directory.CreateDirectory(tempDir);
                List<string> traceLines = new List<string>();
                traceLines.Add("POWERPNT");
                foreach (Process p in Process.GetProcessesByName("POWERPNT"))
                {
                    traceLines.Add(p.Id.ToString(CultureInfo.InvariantCulture));
                    p.Dispose();
                }
                File.WriteAllLines(tracePath, traceLines.ToArray(), Encoding.UTF8);

                // Benzersiz kaynakları geçici klasöre bir kez kopyala (PPTX ve PNG/görsel destekli)
                Dictionary<string, string> copyMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                int fileNo = 0;
                string firstPptxOrig = null;
                foreach (OrderedMergeItem o in exact)
                {
                    if (string.IsNullOrWhiteSpace(o.path) || !File.Exists(o.path))
                        throw new Exception("Kaynak dosya bulunamadı: " + (o.path ?? ""));
                    string oExt = (Path.GetExtension(o.path) ?? "").ToLowerInvariant();
                    if (oExt != ".pptx" && !AppTools.ImageExts.Contains(oExt))
                        throw new Exception("Desteklenmeyen kaynak türü: " + oExt);
                    if (firstPptxOrig == null && oExt == ".pptx") firstPptxOrig = o.path;
                    if (!copyMap.ContainsKey(o.path))
                    {
                        fileNo++;
                        if (AppTools.ImageExts.Contains(oExt) && oExt != ".png" && oExt != ".jpg" && oExt != ".jpeg")
                        {
                            string convPng = Path.Combine(tempDir, string.Format("src_{0}.png", fileNo));
                            string err;
                            int rc = RunProcessSync(AppTools.Magick, string.Format("{0} {1} -auto-orient {2}",
                                AppTools.MagickLimits(), AppTools.QuoteArg(o.path + "[0]"), AppTools.QuoteArg(AppTools.EscapeMagickOutPath(convPng))), out err);
                            if (rc != 0 || !File.Exists(convPng))
                                throw new Exception("Görsel hazırlanamadı: " + Path.GetFileName(o.path));
                            copyMap[o.path] = convPng;
                        }
                        else
                        {
                            string copyPath = Path.Combine(tempDir, string.Format("src_{0}{1}", fileNo, oExt));
                            using (FileStream src = new FileStream(o.path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                            using (FileStream dst = File.Create(copyPath))
                                src.CopyTo(dst);
                            copyMap[o.path] = copyPath;
                        }
                    }
                }

                // Sadece görsel (PNG vb.) varsa PowerPoint COM açmadan doğrudan hızlı OpenXML motoruyla oluştur
                if (firstPptxOrig == null)
                {
                    List<string> onlyImgs = new List<string>();
                    foreach (OrderedMergeItem o in exact) onlyImgs.Add(copyMap[o.path]);
                    CreatePptxFromImages(onlyImgs, outputPath);
                    exitCode = 0;
                    return exitCode;
                }

                Type t = Type.GetTypeFromProgID("PowerPoint.Application");
                if (t == null) throw new Exception("Microsoft PowerPoint kurulu değil.");
                app = Activator.CreateInstance(t);
                savedSecurity = app.AutomationSecurity;
                app.AutomationSecurity = 3; // Makrolar devre dışı

                string firstOrig = firstPptxOrig;
                string firstCopy = copyMap[firstOrig];

                // Hızlı yol: tüm slaytlar ilk PPTX dosyasından ve kesin artan sıradaysa doğrudan fazlalıkları sil
                bool allSameFile = true;
                bool strictlyAsc = true;
                for (int k = 0; k < exact.Count; k++)
                {
                    if (!string.Equals(exact[k].path, firstOrig, StringComparison.OrdinalIgnoreCase)) allSameFile = false;
                    if (k > 0 && exact[k].page <= exact[k - 1].page) strictlyAsc = false;
                }

                // İlk PPTX dosyasının temasını, slayt ölçüsünü ve yazı tiplerini koru
                string destCopy = Path.Combine(tempDir, "dest_base" + Path.GetExtension(firstOrig));
                File.Copy(firstCopy, destCopy, true);
                dest = app.Presentations.Open(destCopy, 0, 0, 0);
                int origCount = (int)dest.Slides.Count;
                float slideW = (float)dest.PageSetup.SlideWidth;
                float slideH = (float)dest.PageSetup.SlideHeight;
                if (slideW <= 0 || slideH <= 0) { slideW = 960f; slideH = 540f; }

                if (allSameFile && strictlyAsc)
                {
                    HashSet<int> keep = new HashSet<int>();
                    foreach (OrderedMergeItem o in exact) keep.Add(o.page);
                    for (int s = origCount; s >= 1; s--)
                    {
                        if (!keep.Contains(s)) dest.Slides[s].Delete();
                    }
                }
                else
                {
                    // Tüm istenen slaytları ve PNG/görselleri tam özel sırayla sona ekle, ardından ilk sunumun orijinal slaytlarını sil
                    int insertPos = origCount;
                    int idx = 0;
                    while (idx < exact.Count)
                    {
                        string curPath = exact[idx].path;
                        string curExt = (Path.GetExtension(curPath) ?? "").ToLowerInvariant();
                        if (AppTools.ImageExts.Contains(curExt))
                        {
                            string imgCopy = copyMap[curPath];
                            int iw = 1920, ih = 1080;
                            using (Bitmap bmp = AppTools.LoadBitmapNoLock(imgCopy))
                            {
                                iw = Math.Max(1, bmp.Width);
                                ih = Math.Max(1, bmp.Height);
                            }
                            float ratio = Math.Min(slideW / iw, slideH / ih);
                            float drawW = iw * ratio;
                            float drawH = ih * ratio;
                            float offX = (slideW - drawW) * 0.5f;
                            float offY = (slideH - drawH) * 0.5f;

                            insertPos++;
                            dynamic newSlide = dest.Slides.Add(insertPos, 12); // ppLayoutBlank = 12
                            newSlide.Shapes.AddPicture(imgCopy, 0, -1, offX, offY, drawW, drawH);
                            try { Marshal.FinalReleaseComObject(newSlide); } catch { }
                            idx++;
                        }
                        else
                        {
                            List<int> batch = new List<int>();
                            while (idx < exact.Count && string.Equals(exact[idx].path, curPath, StringComparison.OrdinalIgnoreCase))
                            {
                                batch.Add(exact[idx].page);
                                idx++;
                            }
                            string srcCopy = copyMap[curPath];
                            foreach (int[] rng in GroupContiguousRanges(batch))
                            {
                                int added = (int)dest.Slides.InsertFromFile(srcCopy, insertPos, rng[0], rng[1]);
                                insertPos += added;
                            }
                        }
                    }
                    for (int s = origCount; s >= 1; s--)
                    {
                        dest.Slides[s].Delete();
                    }
                }

                if ((int)dest.Slides.Count == 0)
                    throw new Exception("Hiçbir slayt seçilmedi.");

                if (File.Exists(outputPath)) File.Delete(outputPath);
                dest.SaveAs(outputPath, 24); // ppSaveAsOpenXMLPresentation = 24
                exitCode = 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
            }
            finally
            {
                if (dest != null)
                {
                    try { dest.Close(); } catch { }
                    try { Marshal.FinalReleaseComObject(dest); } catch { }
                }
                if (app != null)
                {
                    try
                    {
                        if (savedSecurity != null) app.AutomationSecurity = savedSecurity;
                        if ((int)app.Presentations.Count == 0) app.Quit();
                    }
                    catch { }
                    try { Marshal.FinalReleaseComObject(app); } catch { }
                }
            }
            return exitCode;
        }

        public static string GetWordPreviewText(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".rtf")
            {
                try
                {
                    using (RichTextBox rtb = new RichTextBox())
                    {
                        rtb.LoadFile(path, RichTextBoxStreamType.RichText);
                        string txt = rtb.Text;
                        if (txt.Length > 2800) txt = txt.Substring(0, 2800) + "\r\n…";
                        return string.IsNullOrWhiteSpace(txt) ? "(Boş belge)" : txt;
                    }
                }
                catch { return "RTF ön izlemesi okunamadı."; }
            }
            if (ext != ".docx")
                return "Eski .doc biçimi için anlık metin ön izlemesi desteklenmiyor.\r\nBirleştirme işlemi Word ile sorunsuz yapılır.";

            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry docEntry = zip.GetEntry("word/document.xml");
                    if (docEntry == null) return "Geçerli bir DOCX belgesi değil.";
                    if (docEntry.Length > 32L * 1024L * 1024L) return "DOCX içeriği ön izleme için çok büyük.";
                    XmlDocument xdoc;
                    using (Stream s = docEntry.Open()) xdoc = AppTools.SafeLoadXml(s, false);
                    XmlNamespaceManager nsm = new XmlNamespaceManager(xdoc.NameTable);
                    nsm.AddNamespace("w", "http://schemas.openxmlformats.org/wordprocessingml/2006/main");
                    XmlNodeList paras = xdoc.SelectNodes("//w:body/w:p", nsm);
                    if (paras == null || paras.Count == 0) return "(Belgede metin paragrafı bulunamadı)";

                    StringBuilder sb = new StringBuilder();
                    int shown = 0;
                    foreach (XmlNode p in paras)
                    {
                        StringBuilder line = new StringBuilder();
                        XmlNodeList texts = p.SelectNodes(".//w:t", nsm);
                        if (texts != null)
                        {
                            foreach (XmlNode tn in texts) line.Append(tn.InnerText);
                        }
                        string ln = line.ToString().Trim();
                        if (ln.Length == 0) continue;
                        if (sb.Length > 0) sb.AppendLine();
                        sb.AppendLine(ln);
                        shown++;
                        if (sb.Length > 2800 || shown >= 45)
                        {
                            sb.AppendLine("…");
                            break;
                        }
                    }
                    return sb.Length == 0 ? "(Belgede yalnızca görsel/tablo olabilir)" : sb.ToString();
                }
            }
            catch (Exception ex)
            {
                return "Ön izleme okunamadı: " + ex.Message;
            }
        }

        private static void InsertImageIntoWordRange(dynamic doc, dynamic rng, string imgPath)
        {
            dynamic shape = doc.InlineShapes.AddPicture(imgPath, false, true, rng);
            try
            {
                float pageW = (float)doc.PageSetup.PageWidth - (float)doc.PageSetup.LeftMargin - (float)doc.PageSetup.RightMargin;
                float pageH = (float)doc.PageSetup.PageHeight - (float)doc.PageSetup.TopMargin - (float)doc.PageSetup.BottomMargin;
                if (pageW > 72f && pageH > 72f)
                {
                    try { shape.LockAspectRatio = -1; } catch { } // msoTrue
                    float sw = (float)shape.Width;
                    float sh = (float)shape.Height;
                    if (sw > pageW)
                    {
                        shape.Width = pageW;
                        sh = (float)shape.Height;
                    }
                    if (sh > pageH * 0.92f)
                    {
                        shape.Height = pageH * 0.92f;
                    }
                }
                try { shape.Range.ParagraphFormat.Alignment = 1; } catch { } // wdAlignParagraphCenter
            }
            catch { }
            finally
            {
                try { Marshal.FinalReleaseComObject(shape); } catch { }
            }
        }

        public static void ConvertImageToSinglePagePdf(string imgPath, string outPdf)
        {
            if (string.IsNullOrEmpty(AppTools.Magick))
                throw new Exception("Görseli PDF'ye çevirmek için ImageMagick gerekli.");
            string err;
            int rc = RunProcessSync(AppTools.Magick,
                string.Format("{0} {1} -auto-orient -background white -alpha remove -alpha off {2}",
                    AppTools.MagickLimits(), AppTools.QuoteArg(imgPath + "[0]"), AppTools.QuoteArg(AppTools.EscapeMagickOutPath(outPdf))),
                out err);
            if (rc != 0 || !File.Exists(outPdf))
                throw new Exception("Görsel PDF'ye çevrilemedi: " + (err ?? ""));
        }

        public static int GetDocxAppXmlPageCount(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return 1;
                if (!string.Equals(Path.GetExtension(path), ".docx", StringComparison.OrdinalIgnoreCase)) return 1;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry e = zip.GetEntry("docProps/app.xml");
                    if (e == null || e.Length > 2L * 1024L * 1024L) return 1;
                    XmlDocument xd;
                    using (Stream s = e.Open()) xd = AppTools.SafeLoadXml(s, false);
                    XmlNodeList nodes = xd.GetElementsByTagName("Pages");
                    if (nodes != null && nodes.Count > 0)
                    {
                        int n;
                        if (int.TryParse((nodes[0].InnerText ?? "").Trim(), out n) && n >= 1)
                            return n;
                    }
                }
            }
            catch { }
            return 1;
        }

        private static string PrepareWordMergeSourceCopy(string srcPath, string tempDir, Dictionary<string, string> copyByPath, out bool isImage)
        {
            string ext = (Path.GetExtension(srcPath) ?? "").ToLowerInvariant();
            isImage = AppTools.ImageExts.Contains(ext);
            string cached;
            if (copyByPath.TryGetValue(srcPath, out cached) && File.Exists(cached))
                return cached;

            int idx = copyByPath.Count + 1;
            if (isImage && ext != ".png" && ext != ".jpg" && ext != ".jpeg" && ext != ".bmp")
            {
                string convPng = Path.Combine(tempDir, string.Format("img_{0}.png", idx));
                string err;
                int rc = RunProcessSync(AppTools.Magick, string.Format("{0} {1} -auto-orient -colorspace sRGB {2}",
                    AppTools.MagickLimits(), AppTools.QuoteArg(srcPath + "[0]"), AppTools.QuoteArg(AppTools.EscapeMagickOutPath(convPng))), out err);
                if (rc != 0 || !File.Exists(convPng))
                    throw new Exception("Görsel hazırlanamadı: " + Path.GetFileName(srcPath));
                copyByPath[srcPath] = convPng;
                return convPng;
            }
            else
            {
                string copyPath = Path.Combine(tempDir, string.Format("doc_{0}{1}", idx, ext));
                using (FileStream src = new FileStream(srcPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (FileStream dst = File.Create(copyPath))
                    src.CopyTo(dst);
                copyByPath[srcPath] = copyPath;
                return copyPath;
            }
        }

        private static dynamic PrepareWordSeparatorRange(dynamic doc, bool isFirst, bool pageBreak)
        {
            int endPos = Math.Max(0, (int)doc.Content.End - 1);
            dynamic rng = doc.Range(endPos, endPos);
            if (!isFirst)
            {
                if (pageBreak)
                    rng.InsertBreak(7); // wdPageBreak = 7
                else
                    rng.InsertParagraphAfter();
                endPos = Math.Max(0, (int)doc.Content.End - 1);
                try { Marshal.FinalReleaseComObject(rng); } catch { }
                rng = doc.Range(endPos, endPos);
            }
            return rng;
        }

        private static string GetWordRangeCharText(dynamic doc, int start, int end)
        {
            dynamic r = null;
            try
            {
                r = doc.Range(start, end);
                return Convert.ToString(r.Text) ?? "";
            }
            catch { return ""; }
            finally { if (r != null) try { Marshal.FinalReleaseComObject(r); } catch { } }
        }

        private static bool IsWordBreakOrBlankChar(string ch)
        {
            return ch == "\f" || ch == "\x000c" || ch == "\x000e" || ch == "\r" || ch == "\n" || ch == "\v";
        }

        private static void InsertSingleWordPage(dynamic srcDoc, dynamic dstDoc, dynamic dstRng, int pageNum, int totalPages)
        {
            if (pageNum < 1) pageNum = 1;
            if (pageNum > totalPages) pageNum = totalPages;

            dynamic startRng = null;
            dynamic endRng = null;
            dynamic pageRng = null;
            try
            {
                startRng = srcDoc.GoTo(1, 1, pageNum); // wdGoToPage = 1, wdGoToAbsolute = 1
                int sPos = (int)startRng.Start;
                int ePos;
                if (pageNum < totalPages)
                {
                    endRng = srcDoc.GoTo(1, 1, pageNum + 1);
                    ePos = (int)endRng.Start;
                }
                else
                {
                    ePos = (int)srcDoc.Content.End;
                }
                if (ePos < sPos) ePos = sPos;

                // Sayfa basindaki artik sayfa/bolum sonu karakterlerini temizle
                while (sPos < ePos)
                {
                    string ch = GetWordRangeCharText(srcDoc, sPos, sPos + 1);
                    if (ch == "\f" || ch == "\x000c" || ch == "\x000e")
                        sPos++;
                    else
                        break;
                }

                // Sayfa sonundaki manuel sayfa/bolum sonu ve artik bos paragraf isaretlerini temizle
                // (Cift bos sayfa olusmasini tamamen engeller!)
                while (ePos > sPos)
                {
                    string ch = GetWordRangeCharText(srcDoc, ePos - 1, ePos);
                    if (IsWordBreakOrBlankChar(ch))
                        ePos--;
                    else
                        break;
                }

                if (ePos > sPos)
                {
                    pageRng = srcDoc.Range(sPos, ePos);
                    try
                    {
                        dstRng.FormattedText = pageRng.FormattedText;
                    }
                    catch
                    {
                        // Nadir COM senaryolarinda (eski .doc / ozel tablo) pano uzerinden kopyala
                        pageRng.Copy();
                        dstRng.PasteAndFormat(16); // wdFormatOriginalFormatting = 16
                    }
                }
            }
            finally
            {
                if (pageRng != null) try { Marshal.FinalReleaseComObject(pageRng); } catch { }
                if (endRng != null) try { Marshal.FinalReleaseComObject(endRng); } catch { }
                if (startRng != null) try { Marshal.FinalReleaseComObject(startRng); } catch { }
            }
        }

        public static int RunWordMergeWorker(string specPath, string outputPath, string tracePath)
        {
            int exitCode = 1;
            dynamic app = null;
            dynamic doc = null;
            string tempDir = tracePath + ".d";
            Dictionary<string, dynamic> openSrcDocs = new Dictionary<string, dynamic>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> srcPageCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            try
            {
                try { Console.OutputEncoding = Encoding.UTF8; } catch { }
                FileInfo specFi = new FileInfo(specPath);
                if (!specFi.Exists || specFi.Length > 10L * 1024L * 1024L)
                    throw new Exception("Geçersiz veya aşırı büyük Word birleştirme dosyası.");
                JavaScriptSerializer ser = new JavaScriptSerializer();
                WordMergeSpec spec = ser.Deserialize<WordMergeSpec>(File.ReadAllText(specPath, Encoding.UTF8));
                bool hasExactOrder = (spec != null && spec.exactOrder != null && spec.exactOrder.Count > 0);
                bool hasItems = (spec != null && spec.items != null && spec.items.Count > 0);
                if (!hasExactOrder && !hasItems)
                    throw new Exception("Birleştirilecek Word belgesi veya görsel seçilmedi.");

                Directory.CreateDirectory(tempDir);
                List<string> traceLines = new List<string>();
                traceLines.Add("WINWORD");
                foreach (Process p in Process.GetProcessesByName("WINWORD"))
                {
                    traceLines.Add(p.Id.ToString(CultureInfo.InvariantCulture));
                    p.Dispose();
                }
                File.WriteAllLines(tracePath, traceLines.ToArray(), Encoding.UTF8);

                Type t = Type.GetTypeFromProgID("Word.Application");
                if (t == null) throw new Exception("Microsoft Word kurulu değil.");
                app = Activator.CreateInstance(t);
                app.DisplayAlerts = 0;
                app.AutomationSecurity = 3; // Makrolar devre dışı

                Dictionary<string, string> copyByPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                if (hasExactOrder)
                {
                    // Sayfa bazli kesin sira modu: Word belgesinden yalnizca secilen sayfalari secilen sirayla ekler
                    List<OrderedMergeItem> order = spec.exactOrder;
                    // Tum belgeleri kontrol et: eger hepsi tek tek butun belge ise hizli InsertFile; degilse sayfa cikarma kullan
                    doc = null;
                    for (int i = 0; i < order.Count; i++)
                    {
                        OrderedMergeItem oi = order[i];
                        bool isImg;
                        string copyPath = PrepareWordMergeSourceCopy(oi.path, tempDir, copyByPath, out isImg);
                        if (isImg)
                        {
                            if (doc == null) doc = app.Documents.Add();
                            dynamic rng = PrepareWordSeparatorRange(doc, i == 0, spec.pageBreak);
                            try { InsertImageIntoWordRange(doc, rng, copyPath); }
                            finally { try { Marshal.FinalReleaseComObject(rng); } catch { } }
                            continue;
                        }

                        // Ardisik ayni dosyadan 1..total araliginin TAMAMI isteniyorsa hizli InsertFile kullan
                        dynamic srcDoc;
                        int totalPages;
                        if (!openSrcDocs.TryGetValue(copyPath, out srcDoc))
                        {
                            srcDoc = app.Documents.Open(copyPath, false, true, false, "-");
                            try { srcDoc.Repaginate(); } catch { }
                            totalPages = 1;
                            try { totalPages = Math.Max(1, (int)srcDoc.ComputeStatistics(2)); } catch { }
                            openSrcDocs[copyPath] = srcDoc;
                            srcPageCounts[copyPath] = totalPages;
                        }
                        else
                        {
                            totalPages = srcPageCounts[copyPath];
                        }

                        bool isFullSequentialDoc = (oi.page == 1 && i + totalPages <= order.Count);
                        if (isFullSequentialDoc)
                        {
                            for (int k = 0; k < totalPages; k++)
                            {
                                if (!string.Equals(order[i + k].path, oi.path, StringComparison.OrdinalIgnoreCase) || order[i + k].page != k + 1)
                                {
                                    isFullSequentialDoc = false;
                                    break;
                                }
                            }
                        }

                        if (isFullSequentialDoc)
                        {
                            if (doc == null)
                            {
                                doc = app.Documents.Open(copyPath, false, false, false, "-");
                            }
                            else
                            {
                                dynamic rng = PrepareWordSeparatorRange(doc, false, spec.pageBreak);
                                try { rng.InsertFile(copyPath); }
                                finally { try { Marshal.FinalReleaseComObject(rng); } catch { } }
                            }
                            i += totalPages - 1;
                        }
                        else
                        {
                            if (doc == null)
                            {
                                doc = app.Documents.Add();
                                // Ilk kaynak belgenin sayfa yapisini korumak icin kenar bosluklarini aktar
                                try
                                {
                                    doc.PageSetup.PageWidth = srcDoc.PageSetup.PageWidth;
                                    doc.PageSetup.PageHeight = srcDoc.PageSetup.PageHeight;
                                    doc.PageSetup.TopMargin = srcDoc.PageSetup.TopMargin;
                                    doc.PageSetup.BottomMargin = srcDoc.PageSetup.BottomMargin;
                                    doc.PageSetup.LeftMargin = srcDoc.PageSetup.LeftMargin;
                                    doc.PageSetup.RightMargin = srcDoc.PageSetup.RightMargin;
                                }
                                catch { }
                            }
                            dynamic rng = PrepareWordSeparatorRange(doc, i == 0, spec.pageBreak);
                            try { InsertSingleWordPage(srcDoc, doc, rng, oi.page, totalPages); }
                            finally { try { Marshal.FinalReleaseComObject(rng); } catch { } }
                        }
                    }
                }
                else
                {
                    // Eski/genel items modu (istege bagli item.pageRanges ile)
                    bool firstInserted = true;
                    for (int i = 0; i < spec.items.Count; i++)
                    {
                        WordMergeItem it = spec.items[i];
                        bool isImg;
                        string copyPath = PrepareWordMergeSourceCopy(it.path, tempDir, copyByPath, out isImg);
                        if (isImg)
                        {
                            if (doc == null) doc = app.Documents.Add();
                            dynamic rng = PrepareWordSeparatorRange(doc, firstInserted, spec.pageBreak);
                            try { InsertImageIntoWordRange(doc, rng, copyPath); }
                            finally { try { Marshal.FinalReleaseComObject(rng); } catch { } }
                            firstInserted = false;
                            continue;
                        }

                        string expr = (it.pageRanges ?? "").Trim();
                        bool wantAll = string.IsNullOrEmpty(expr) ||
                                       string.Equals(expr, "tümü", StringComparison.OrdinalIgnoreCase) ||
                                       string.Equals(expr, "tumu", StringComparison.OrdinalIgnoreCase) ||
                                       string.Equals(expr, "all", StringComparison.OrdinalIgnoreCase) ||
                                       expr == "*";

                        if (wantAll)
                        {
                            if (doc == null)
                                doc = app.Documents.Open(copyPath, false, false, false, "-");
                            else
                            {
                                dynamic rng = PrepareWordSeparatorRange(doc, firstInserted, spec.pageBreak);
                                try { rng.InsertFile(copyPath); }
                                finally { try { Marshal.FinalReleaseComObject(rng); } catch { } }
                            }
                            firstInserted = false;
                        }
                        else
                        {
                            dynamic srcDoc = app.Documents.Open(copyPath, false, true, false, "-");
                            try { srcDoc.Repaginate(); } catch { }
                            int totalPages = 1;
                            try { totalPages = Math.Max(1, (int)srcDoc.ComputeStatistics(2)); } catch { }
                            openSrcDocs[copyPath] = srcDoc;
                            srcPageCounts[copyPath] = totalPages;

                            List<int> pages = ParsePageRanges(expr, totalPages);
                            foreach (int pg in pages)
                            {
                                if (doc == null) doc = app.Documents.Add();
                                dynamic rng = PrepareWordSeparatorRange(doc, firstInserted, spec.pageBreak);
                                try { InsertSingleWordPage(srcDoc, doc, rng, pg, totalPages); }
                                finally { try { Marshal.FinalReleaseComObject(rng); } catch { } }
                                firstInserted = false;
                            }
                        }
                    }
                }

                if (doc == null)
                    throw new Exception("Birleştirilecek geçerli sayfa bulunamadı.");

                if (File.Exists(outputPath)) File.Delete(outputPath);
                if (spec.exportPdf)
                    ExportWordDocumentToPdf(doc, outputPath);
                else
                    doc.SaveAs2(outputPath, 16); // wdFormatXMLDocument = 16
                exitCode = 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
            }
            finally
            {
                foreach (KeyValuePair<string, dynamic> kv in openSrcDocs)
                {
                    if (kv.Value != null)
                    {
                        try { kv.Value.Close(false); } catch { }
                        try { Marshal.FinalReleaseComObject(kv.Value); } catch { }
                    }
                }
                openSrcDocs.Clear();
                if (doc != null)
                {
                    try { doc.Close(false); } catch { }
                    try { Marshal.FinalReleaseComObject(doc); } catch { }
                }
                if (app != null)
                {
                    try { app.Quit(); } catch { }
                    try { Marshal.FinalReleaseComObject(app); } catch { }
                }
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
            }
            return exitCode;
        }

        public static Bitmap ExtractPptxEmbeddedThumbnail(string pptxPath)
        {
            try
            {
                using (FileStream fs = new FileStream(pptxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    foreach (string entryName in new string[] { "docProps/thumbnail.jpeg", "docProps/thumbnail.jpg", "docProps/thumbnail.png" })
                    {
                        ZipArchiveEntry e = zip.GetEntry(entryName);
                        if (e == null || e.Length > 16L * 1024L * 1024L) continue;
                        using (Stream s = e.Open())
                        using (MemoryStream ms = new MemoryStream())
                        {
                            s.CopyTo(ms);
                            ms.Position = 0;
                            using (Image tmp = Image.FromStream(ms))
                                return new Bitmap(tmp);
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        public static int RunPptxPreviewWorker(string pptxPath, string outDir, int width)
        {
            int exitCode = 1;
            dynamic app = null;
            dynamic pres = null;
            object savedSecurity = null;
            string tempDir = Path.Combine(Path.GetTempPath(), "cevirgec_pvcopy_" + Guid.NewGuid().ToString("N"));
            try
            {
                try { Console.OutputEncoding = Encoding.UTF8; } catch { }
                Directory.CreateDirectory(outDir);
                Directory.CreateDirectory(tempDir);
                string copyPath = Path.Combine(tempDir, Path.GetFileName(pptxPath));
                using (FileStream src = new FileStream(pptxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (FileStream dst = File.Create(copyPath))
                    src.CopyTo(dst);

                Type t = Type.GetTypeFromProgID("PowerPoint.Application");
                if (t == null) throw new Exception("Microsoft PowerPoint kurulu değil.");
                app = Activator.CreateInstance(t);
                savedSecurity = app.AutomationSecurity;
                app.AutomationSecurity = 3;
                pres = app.Presentations.Open(copyPath, -1, 0, 0);
                int count = (int)pres.Slides.Count;
                float sw = (float)pres.PageSetup.SlideWidth;
                float sh = (float)pres.PageSetup.SlideHeight;
                if (sw <= 0 || sh <= 0) { sw = 16; sh = 9; }
                int w = Math.Max(240, Math.Min(800, width));
                int h = Math.Max(135, (int)Math.Round(w * (sh / sw)));

                for (int i = 1; i <= count; i++)
                {
                    string png = Path.Combine(outDir, string.Format("slayt_{0:D4}.png", i));
                    pres.Slides[i].Export(png, "PNG", w, h);
                }
                exitCode = 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
            }
            finally
            {
                if (pres != null)
                {
                    try { pres.Close(); } catch { }
                    try { Marshal.FinalReleaseComObject(pres); } catch { }
                }
                if (app != null)
                {
                    try
                    {
                        if (savedSecurity != null) app.AutomationSecurity = savedSecurity;
                        if ((int)app.Presentations.Count == 0) app.Quit();
                    }
                    catch { }
                    try { Marshal.FinalReleaseComObject(app); } catch { }
                }
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
            }
            return exitCode;
        }

        // ==================== MEDYA (MP4 / MP3 / GORSEL) -> PPTX MOTORU ====================

        public sealed class MediaProbeInfo
        {
            public double DurationSec;
            public int Width;
            public int Height;
            public bool HasVideo;
            public bool HasAudio;
            public string VideoCodec;
            public string PixFmt;
            public string AudioCodec;
            public string Extension;

            public bool IsCompatibleMp4
            {
                get
                {
                    return Extension == ".mp4"
                        && HasVideo
                        && string.Equals(VideoCodec, "h264", StringComparison.OrdinalIgnoreCase)
                        && (string.IsNullOrEmpty(PixFmt) || string.Equals(PixFmt, "yuv420p", StringComparison.OrdinalIgnoreCase))
                        && (!HasAudio || string.Equals(AudioCodec, "aac", StringComparison.OrdinalIgnoreCase) || string.Equals(AudioCodec, "mp3", StringComparison.OrdinalIgnoreCase));
                }
            }

            public bool IsCompatibleAudio
            {
                get
                {
                    return Extension == ".mp3" || Extension == ".wav" || Extension == ".m4a";
                }
            }
        }

        public sealed class MediaToPptxOptions
        {
            public int RatioPreset;        // 0=16:9, 1=4:3, 2=9:16, 3=Ilk dosyaya gore otomatik
            public int VideoFitMode;       // 0=Tam ekran sigdir (oran koru), 1=Tam ekran doldur (kirp), 2=Ozel boyut %
            public int VideoScalePercent;  // 15..100
            public bool FullScreenPlay;    // PowerPoint p:video fullScrn="1"
            public bool AutoPlay;          // true=Slayt acilinca otomatik, false=Tiklayinca
            public bool Loop;              // repeatCount="indefinite"
            public bool HideWhenStopped;   // showWhenStopped="0"
            public int VolumePercent;      // 0..100
            public bool AutoAdvance;       // p:transition advTm (sure biliniyorsa)
            public int BgColorMode;        // 0=Siyah, 1=Koyu Lacivert, 2=Beyaz
            public bool ShowTitle;         // Ustte dosya adi basligi
            public int AudioStyle;         // 0=Gomulu kapak / ses karti, 1=Ses karti, 2=Ozel kapak, 3=Kucuk hoparlor simgesi
            public string CustomAudioCover;
            public bool ConvertCompatible; // Uyumsuz video/sesleri H.264 MP4 / MP3'e donustur

            public MediaToPptxOptions()
            {
                RatioPreset = 0;
                VideoFitMode = 0;
                VideoScalePercent = 85;
                FullScreenPlay = true;
                AutoPlay = true;
                Loop = false;
                HideWhenStopped = false;
                VolumePercent = 100;
                AutoAdvance = false;
                BgColorMode = 0;
                ShowTitle = false;
                AudioStyle = 0;
                CustomAudioCover = "";
                ConvertCompatible = true;
            }

            public static MediaToPptxOptions FromSettings(AppSettings s)
            {
                MediaToPptxOptions o = new MediaToPptxOptions();
                if (s == null) return o;
                o.RatioPreset = s.mpRatio;
                o.VideoFitMode = s.mpVideoFit;
                o.VideoScalePercent = Math.Max(15, Math.Min(100, s.mpVideoScale));
                o.FullScreenPlay = s.mpFullScreenPlay;
                o.AutoPlay = s.mpAutoPlay;
                o.Loop = s.mpLoop;
                o.HideWhenStopped = s.mpHideWhenStopped;
                o.VolumePercent = Math.Max(0, Math.Min(100, s.mpVolume));
                o.AutoAdvance = s.mpAutoAdvance;
                o.BgColorMode = s.mpBgColor;
                o.ShowTitle = s.mpShowTitle;
                o.AudioStyle = s.mpAudioStyle;
                o.CustomAudioCover = s.mpAudioCover ?? "";
                o.ConvertCompatible = s.mpConvertCompat;
                return o;
            }

            public void SaveToSettings(AppSettings s)
            {
                if (s == null) return;
                s.mpRatio = RatioPreset;
                s.mpVideoFit = VideoFitMode;
                s.mpVideoScale = Math.Max(15, Math.Min(100, VideoScalePercent));
                s.mpFullScreenPlay = FullScreenPlay;
                s.mpAutoPlay = AutoPlay;
                s.mpLoop = Loop;
                s.mpHideWhenStopped = HideWhenStopped;
                s.mpVolume = Math.Max(0, Math.Min(100, VolumePercent));
                s.mpAutoAdvance = AutoAdvance;
                s.mpBgColor = BgColorMode;
                s.mpShowTitle = ShowTitle;
                s.mpAudioStyle = AudioStyle;
                s.mpAudioCover = CustomAudioCover ?? "";
                s.mpConvertCompat = ConvertCompatible;
            }

            public string BgHex
            {
                get
                {
                    if (BgColorMode == 1) return "0E121E";
                    if (BgColorMode == 2) return "FFFFFF";
                    return "000000";
                }
            }

            public string TitleHex
            {
                get { return BgColorMode == 2 ? "141824" : "F0F4FA"; }
            }
        }

        private sealed class PreparedMediaSlide
        {
            public string Kind;         // "video", "audio", "image"
            public string SourcePath;
            public string Title;
            public string MediaFile;    // video/audio file to embed
            public string MediaExt;     // without dot, lowercase (mp4, mp3, ...)
            public string PosterFile;   // png/jpg to embed
            public string PosterExt;    // png or jpg
            public int VisualWidth;
            public int VisualHeight;
            public double DurationSec;
            public bool SmallIcon;      // true when audio uses small speaker icon
        }

        public static MediaProbeInfo ProbeMedia(string path)
        {
            MediaProbeInfo info = new MediaProbeInfo();
            info.Extension = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            if (string.IsNullOrEmpty(AppTools.Ffprobe) || string.IsNullOrEmpty(path) || !File.Exists(path))
                return info;

            try
            {
                string stdout, stderr;
                int rc = RunProcessSync(AppTools.Ffprobe,
                    string.Format("-v error -show_entries \"format=duration:stream=codec_type,codec_name,pix_fmt,width,height\" -of json {0}", AppTools.QuoteArg(path)),
                    out stdout, out stderr);
                if (rc != 0 || string.IsNullOrWhiteSpace(stdout)) return info;

                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(stdout);
                if (root == null) return info;

                if (root.ContainsKey("format") && root["format"] is Dictionary<string, object>)
                {
                    Dictionary<string, object> fmt = (Dictionary<string, object>)root["format"];
                    if (fmt.ContainsKey("duration") && fmt["duration"] != null)
                    {
                        double d;
                        if (double.TryParse(fmt["duration"].ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d > 0)
                            info.DurationSec = d;
                    }
                }

                if (root.ContainsKey("streams") && root["streams"] is System.Collections.IList)
                {
                    System.Collections.IList streams = (System.Collections.IList)root["streams"];
                    foreach (object item in streams)
                    {
                        Dictionary<string, object> st = item as Dictionary<string, object>;
                        if (st == null) continue;
                        string ctype = st.ContainsKey("codec_type") && st["codec_type"] != null ? st["codec_type"].ToString() : "";
                        string cname = st.ContainsKey("codec_name") && st["codec_name"] != null ? st["codec_name"].ToString() : "";
                        if (ctype == "video" && !info.HasVideo)
                        {
                            // Gomulu album kapagi (mjpeg/png) gercek video sayilmaz
                            if (cname == "mjpeg" || cname == "png" || cname == "bmp") continue;
                            info.HasVideo = true;
                            info.VideoCodec = cname;
                            if (st.ContainsKey("pix_fmt") && st["pix_fmt"] != null) info.PixFmt = st["pix_fmt"].ToString();
                            if (st.ContainsKey("width") && st["width"] != null) info.Width = Convert.ToInt32(st["width"], CultureInfo.InvariantCulture);
                            if (st.ContainsKey("height") && st["height"] != null) info.Height = Convert.ToInt32(st["height"], CultureInfo.InvariantCulture);
                        }
                        else if (ctype == "audio" && !info.HasAudio)
                        {
                            info.HasAudio = true;
                            info.AudioCodec = cname;
                        }
                    }
                }
            }
            catch { }
            return info;
        }

        private static string MimeTypeForMediaExt(string extNoDot)
        {
            switch ((extNoDot ?? "").ToLowerInvariant())
            {
                case "png": return "image/png";
                case "jpg":
                case "jpeg": return "image/jpeg";
                case "mp4": return "video/mp4";
                case "mov": return "video/quicktime";
                case "wmv": return "video/x-ms-wmv";
                case "avi": return "video/x-msvideo";
                case "mkv": return "video/x-matroska";
                case "webm": return "video/webm";
                case "mp3": return "audio/mpeg";
                case "wav": return "audio/wav";
                case "m4a": return "audio/mp4";
                case "aac": return "audio/aac";
                case "flac": return "audio/flac";
                case "ogg": return "audio/ogg";
                default: return "application/octet-stream";
            }
        }

        private static string XmlEsc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return System.Security.SecurityElement.Escape(s) ?? "";
        }

        private static bool ExtractEmbeddedAudioArtOnly(string audioPath, string targetPng)
        {
            if (string.IsNullOrEmpty(AppTools.Ffmpeg)) return false;
            try
            {
                string err;
                int rc = RunProcessSync(AppTools.Ffmpeg,
                    string.Format("-nostdin -loglevel error -y -i {0} -map 0:v:0 -an -frames:v 1 -c:v png {1}",
                        AppTools.QuoteArg(audioPath), AppTools.QuoteArg(targetPng)),
                    out err);
                if (rc == 0 && File.Exists(targetPng) && new FileInfo(targetPng).Length > 0)
                    return true;
                if (File.Exists(targetPng)) File.Delete(targetPng);
            }
            catch { }
            return false;
        }

        private static bool ExtractVideoPosterFrame(string videoPath, double durationSec, string targetJpg)
        {
            if (string.IsNullOrEmpty(AppTools.Ffmpeg)) return false;
            double[] seekPoints = (durationSec > 3.0)
                ? new double[] { Math.Min(2.0, durationSec * 0.1), 0.0 }
                : new double[] { 0.0 };

            foreach (double seek in seekPoints)
            {
                try
                {
                    string seekArg = seek > 0.05
                        ? string.Format(CultureInfo.InvariantCulture, "-ss {0:0.00} ", seek)
                        : "";
                    string err;
                    int rc = RunProcessSync(AppTools.Ffmpeg,
                        string.Format("-nostdin -loglevel error -y {0}-i {1} -frames:v 1 -q:v 3 {2}",
                            seekArg, AppTools.QuoteArg(videoPath), AppTools.QuoteArg(targetJpg)),
                        out err);
                    if (rc == 0 && File.Exists(targetJpg) && new FileInfo(targetJpg).Length > 0)
                        return true;
                    if (File.Exists(targetJpg)) File.Delete(targetJpg);
                }
                catch { }
            }
            return false;
        }

        public static void GenerateMediaCardPng(string title, string subtitle, bool isVideo, int cardW, int cardH, bool lightBg, string targetPng)
        {
            using (Bitmap bmp = new Bitmap(cardW, cardH))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

                Color c1 = lightBg ? Color.FromArgb(242, 246, 252) : Color.FromArgb(14, 18, 30);
                Color c2 = lightBg ? Color.FromArgb(222, 232, 246) : Color.FromArgb(26, 38, 58);
                using (System.Drawing.Drawing2D.LinearGradientBrush bg =
                    new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, cardW, cardH), c1, c2, 135f))
                {
                    g.FillRectangle(bg, 0, 0, cardW, cardH);
                }

                // Dekoratif ses dalgasi / cizgi arka plani
                if (!isVideo)
                {
                    int barCount = 28;
                    int totalW = (int)(cardW * 0.62);
                    int startX = (cardW - totalW) / 2;
                    int barStep = Math.Max(4, totalW / barCount);
                    int barW = Math.Max(3, (int)(barStep * 0.45));
                    int centerY = (int)(cardH * 0.36);
                    Color barColor = lightBg ? Color.FromArgb(40, 45, 160, 150) : Color.FromArgb(55, 196, 249, 120);
                    using (SolidBrush bb = new SolidBrush(barColor))
                    {
                        for (int i = 0; i < barCount; i++)
                        {
                            double t = (double)i / (barCount - 1);
                            double env = Math.Sin(t * Math.PI);
                            double wave = 0.35 + 0.65 * Math.Abs(Math.Sin(i * 1.15 + 0.6));
                            int bh = Math.Max(14, (int)(cardH * 0.24 * env * wave));
                            g.FillRectangle(bb, startX + i * barStep, centerY - bh / 2, barW, bh);
                        }
                    }
                }

                // Orta daire + oynat / hoparlor simgesi
                int badge = Math.Max(80, Math.Min(cardW, cardH) / 5);
                int bx = (cardW - badge) / 2;
                int by = (int)(cardH * 0.36) - badge / 2;

                Color accent = Color.FromArgb(196, 249, 120);
                Color badgeBg = lightBg ? Color.FromArgb(24, 33, 48) : Color.FromArgb(230, 26, 38, 56);
                using (SolidBrush bbg = new SolidBrush(badgeBg))
                    g.FillEllipse(bbg, bx, by, badge, badge);
                using (Pen bpen = new Pen(lightBg ? Color.FromArgb(45, 196, 180) : accent, Math.Max(3f, badge / 28f)))
                    g.DrawEllipse(bpen, bx, by, badge, badge);

                if (isVideo)
                {
                    PointF[] tri = new PointF[]
                    {
                        new PointF(bx + badge * 0.40f, by + badge * 0.30f),
                        new PointF(bx + badge * 0.40f, by + badge * 0.70f),
                        new PointF(bx + badge * 0.72f, by + badge * 0.50f)
                    };
                    using (SolidBrush tb = new SolidBrush(accent))
                        g.FillPolygon(tb, tri);
                }
                else
                {
                    DrawSpeakerVector(g, new RectangleF(bx + badge * 0.24f, by + badge * 0.24f, badge * 0.52f, badge * 0.52f), accent);
                }

                // Baslik ve alt bilgi
                Color fgMain = lightBg ? Color.FromArgb(20, 26, 38) : Color.FromArgb(236, 242, 248);
                Color fgSub = lightBg ? Color.FromArgb(88, 102, 124) : Color.FromArgb(156, 172, 194);
                float titlePt = Math.Max(18f, Math.Min(cardW, cardH) / 22f);
                float subPt = Math.Max(13f, titlePt * 0.56f);

                using (Font fTitle = new Font("Segoe UI Semibold", titlePt, FontStyle.Regular, GraphicsUnit.Pixel))
                using (Font fSub = new Font("Segoe UI", subPt, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush bm = new SolidBrush(fgMain))
                using (SolidBrush bs = new SolidBrush(fgSub))
                {
                    StringFormat sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Near;
                    sf.Trimming = StringTrimming.EllipsisWord;

                    RectangleF tr = new RectangleF(cardW * 0.08f, by + badge + cardH * 0.07f, cardW * 0.84f, cardH * 0.24f);
                    g.DrawString(title ?? "", fTitle, bm, tr, sf);

                    if (!string.IsNullOrEmpty(subtitle))
                    {
                        RectangleF sr = new RectangleF(cardW * 0.08f, tr.Top + titlePt * 1.9f, cardW * 0.84f, cardH * 0.12f);
                        g.DrawString(subtitle, fSub, bs, sr, sf);
                    }
                }

                bmp.Save(targetPng, System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        public static void GenerateSpeakerIconPng(bool lightBg, string targetPng)
        {
            using (Bitmap bmp = new Bitmap(256, 256))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Color bg = lightBg ? Color.FromArgb(230, 26, 36, 52) : Color.FromArgb(220, 32, 46, 68);
                Color fg = Color.FromArgb(196, 249, 120);
                using (SolidBrush br = new SolidBrush(bg))
                    g.FillEllipse(br, 12, 12, 232, 232);
                using (Pen pen = new Pen(fg, 6f))
                    g.DrawEllipse(pen, 12, 12, 232, 232);
                DrawSpeakerVector(g, new RectangleF(62, 62, 132, 132), fg);
                bmp.Save(targetPng, System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        private static void DrawSpeakerVector(Graphics g, RectangleF r, Color color)
        {
            PointF[] body = new PointF[]
            {
                new PointF(r.X + r.Width * 0.10f, r.Y + r.Height * 0.36f),
                new PointF(r.X + r.Width * 0.28f, r.Y + r.Height * 0.36f),
                new PointF(r.X + r.Width * 0.50f, r.Y + r.Height * 0.16f),
                new PointF(r.X + r.Width * 0.50f, r.Y + r.Height * 0.84f),
                new PointF(r.X + r.Width * 0.28f, r.Y + r.Height * 0.64f),
                new PointF(r.X + r.Width * 0.10f, r.Y + r.Height * 0.64f)
            };
            using (SolidBrush br = new SolidBrush(color))
                g.FillPolygon(br, body);
            using (Pen wp = new Pen(color, Math.Max(3f, r.Width * 0.065f)))
            {
                wp.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                wp.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                g.DrawArc(wp, r.X + r.Width * 0.44f, r.Y + r.Height * 0.29f, r.Width * 0.26f, r.Height * 0.42f, -55, 110);
                g.DrawArc(wp, r.X + r.Width * 0.44f, r.Y + r.Height * 0.14f, r.Width * 0.46f, r.Height * 0.72f, -55, 110);
            }
        }

        private static void RunFfmpegWithCancel(string args, Func<bool> isCancelled)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = AppTools.Ffmpeg;
            psi.Arguments = args;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardError = true;
            psi.StandardErrorEncoding = Encoding.UTF8;
            using (Process p = Process.Start(psi))
            {
                try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                Task<string> errTask = p.StandardError.ReadToEndAsync();
                while (!p.HasExited)
                {
                    if (isCancelled != null && isCancelled())
                    {
                        try { p.Kill(); } catch { }
                        throw new OperationCanceledException("İptal edildi.");
                    }
                    Thread.Sleep(80);
                }
                string err = "";
                try { errTask.Wait(1500); if (errTask.IsCompleted) err = errTask.Result ?? ""; } catch { }
                if (p.ExitCode != 0)
                    throw new Exception("FFmpeg dönüştürme hatası:\n" + err);
            }
        }

        private static List<PreparedMediaSlide> PrepareMediaSlides(
            IList<string> filePaths,
            MediaToPptxOptions opts,
            List<string> tempFiles,
            Action<string, int, int> onProgress,
            Func<bool> isCancelled)
        {
            List<PreparedMediaSlide> prepared = new List<PreparedMediaSlide>();
            bool lightBg = opts.BgColorMode == 2;
            string ffThreads = NativeMethods.IsLowRamSystem() ? "-threads 2 " : "";
            int cardW = 1280, cardH = 720;
            if (opts.RatioPreset == 1) { cardW = 1024; cardH = 768; }
            else if (opts.RatioPreset == 2) { cardW = 720; cardH = 1280; }

            for (int i = 0; i < filePaths.Count; i++)
            {
                if (isCancelled != null && isCancelled()) throw new OperationCanceledException("İptal edildi.");
                string path = filePaths[i];
                string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
                string baseName = Path.GetFileNameWithoutExtension(path);

                if (onProgress != null)
                    onProgress(string.Format("Hazırlanıyor ({0}/{1}): {2}", i + 1, filePaths.Count, Path.GetFileName(path)), i, filePaths.Count);

                PreparedMediaSlide s = new PreparedMediaSlide();
                s.SourcePath = path;
                s.Title = baseName;

                if (AppTools.VideoExts.Contains(ext))
                {
                    s.Kind = "video";
                    MediaProbeInfo probe = ProbeMedia(path);
                    s.DurationSec = probe.DurationSec;
                    string useVideo = path;
                    string useExt = ext.TrimStart('.');

                    if (opts.ConvertCompatible && !probe.IsCompatibleMp4 && !string.IsNullOrEmpty(AppTools.Ffmpeg))
                    {
                        if (onProgress != null)
                            onProgress(string.Format("PowerPoint uyumlu MP4 yapılıyor ({0}/{1}): {2}", i + 1, filePaths.Count, Path.GetFileName(path)), i, filePaths.Count);
                        string tmpMp4 = Path.Combine(Path.GetTempPath(), "cevirgec_pv_" + Guid.NewGuid().ToString("N") + ".mp4");
                        tempFiles.Add(tmpMp4);
                        string ffArgs = string.Format("-nostdin -loglevel error -y -i {0} {1}-c:v libx264 -preset fast -crf 22 -vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2\" -pix_fmt yuv420p -c:a aac -b:a 160k -movflags +faststart {2}",
                            AppTools.QuoteArg(path), ffThreads, AppTools.QuoteArg(tmpMp4));
                        RunFfmpegWithCancel(ffArgs, isCancelled);
                        useVideo = tmpMp4;
                        useExt = "mp4";
                        MediaProbeInfo p2 = ProbeMedia(tmpMp4);
                        if (p2.DurationSec > 0) s.DurationSec = p2.DurationSec;
                        if (p2.Width > 0 && p2.Height > 0) { probe.Width = p2.Width; probe.Height = p2.Height; }
                    }

                    s.MediaFile = useVideo;
                    s.MediaExt = useExt;

                    string posterJpg = Path.Combine(Path.GetTempPath(), "cevirgec_pp_" + Guid.NewGuid().ToString("N") + ".jpg");
                    string posterPng = Path.Combine(Path.GetTempPath(), "cevirgec_pp_" + Guid.NewGuid().ToString("N") + ".png");
                    if (ExtractVideoPosterFrame(useVideo, s.DurationSec, posterJpg))
                    {
                        tempFiles.Add(posterJpg);
                        s.PosterFile = posterJpg;
                        s.PosterExt = "jpg";
                    }
                    else
                    {
                        string durTxt = AppTools.FormatMediaDuration(s.DurationSec);
                        GenerateMediaCardPng(baseName, string.IsNullOrEmpty(durTxt) ? "Video" : ("Video • " + durTxt), true, cardW, cardH, lightBg, posterPng);
                        tempFiles.Add(posterPng);
                        s.PosterFile = posterPng;
                        s.PosterExt = "png";
                    }

                    Size pSz = AppTools.GetImageDimensionsFast(s.PosterFile);
                    s.VisualWidth = pSz.Width > 0 ? pSz.Width : (probe.Width > 0 ? probe.Width : cardW);
                    s.VisualHeight = pSz.Height > 0 ? pSz.Height : (probe.Height > 0 ? probe.Height : cardH);
                }
                else if (AppTools.AudioExts.Contains(ext))
                {
                    s.Kind = "audio";
                    MediaProbeInfo probe = ProbeMedia(path);
                    s.DurationSec = probe.DurationSec;
                    string useAudio = path;
                    string useExt = ext.TrimStart('.');

                    if (opts.ConvertCompatible && !probe.IsCompatibleAudio && !string.IsNullOrEmpty(AppTools.Ffmpeg))
                    {
                        if (onProgress != null)
                            onProgress(string.Format("PowerPoint uyumlu MP3 yapılıyor ({0}/{1}): {2}", i + 1, filePaths.Count, Path.GetFileName(path)), i, filePaths.Count);
                        string tmpMp3 = Path.Combine(Path.GetTempPath(), "cevirgec_pa_" + Guid.NewGuid().ToString("N") + ".mp3");
                        tempFiles.Add(tmpMp3);
                        string ffArgs = string.Format("-nostdin -loglevel error -y -i {0} -vn -c:a libmp3lame -q:a 2 {1}",
                            AppTools.QuoteArg(path), AppTools.QuoteArg(tmpMp3));
                        RunFfmpegWithCancel(ffArgs, isCancelled);
                        useAudio = tmpMp3;
                        useExt = "mp3";
                    }

                    s.MediaFile = useAudio;
                    s.MediaExt = useExt;

                    string posterPng = Path.Combine(Path.GetTempPath(), "cevirgec_ap_" + Guid.NewGuid().ToString("N") + ".png");
                    tempFiles.Add(posterPng);
                    string durTxt = AppTools.FormatMediaDuration(s.DurationSec);
                    string subTxt = string.IsNullOrEmpty(durTxt) ? "Ses Dosyası" : ("Ses • " + durTxt);

                    bool gotCover = false;
                    if (opts.AudioStyle == 0)
                    {
                        gotCover = ExtractEmbeddedAudioArtOnly(path, posterPng);
                    }
                    else if (opts.AudioStyle == 2 && !string.IsNullOrEmpty(opts.CustomAudioCover) && File.Exists(opts.CustomAudioCover))
                    {
                        s.PosterFile = opts.CustomAudioCover;
                        s.PosterExt = (Path.GetExtension(opts.CustomAudioCover).ToLowerInvariant() == ".png") ? "png" : "jpg";
                        gotCover = true;
                    }
                    else if (opts.AudioStyle == 3)
                    {
                        GenerateSpeakerIconPng(lightBg, posterPng);
                        s.SmallIcon = true;
                        s.PosterFile = posterPng;
                        s.PosterExt = "png";
                        gotCover = true;
                    }

                    if (!gotCover)
                    {
                        GenerateMediaCardPng(baseName, subTxt, false, cardW, cardH, lightBg, posterPng);
                        s.PosterFile = posterPng;
                        s.PosterExt = "png";
                    }
                    else if (string.IsNullOrEmpty(s.PosterFile))
                    {
                        s.PosterFile = posterPng;
                        s.PosterExt = "png";
                    }

                    Size aSz = AppTools.GetImageDimensionsFast(s.PosterFile);
                    s.VisualWidth = aSz.Width > 0 ? aSz.Width : (s.SmallIcon ? 256 : cardW);
                    s.VisualHeight = aSz.Height > 0 ? aSz.Height : (s.SmallIcon ? 256 : cardH);
                }
                else if (AppTools.ImageExts.Contains(ext))
                {
                    s.Kind = "image";
                    string mimeExt = (ext == ".jpg" || ext == ".jpeg" || ext == ".jfif") ? "jpg" : "png";
                    string usePath = path;
                    if (ext != ".png" && ext != ".jpg" && ext != ".jpeg")
                    {
                        string tmpImg = Path.Combine(Path.GetTempPath(), "cevirgec_pi_" + Guid.NewGuid().ToString("N") + "." + mimeExt);
                        string err;
                        int rc = RunProcessSync(AppTools.Magick, string.Format("{0} -auto-orient -quality 92 {1}",
                            AppTools.QuoteArg(path + "[0]"), AppTools.QuoteArg(AppTools.EscapeMagickOutPath(tmpImg))), out err);
                        if (rc != 0 || !File.Exists(tmpImg))
                            throw new Exception("Resim açılamadı: " + path);
                        tempFiles.Add(tmpImg);
                        usePath = tmpImg;
                    }
                    s.PosterFile = usePath;
                    s.PosterExt = mimeExt;
                    Size iSz = AppTools.GetImageDimensionsFast(usePath);
                    s.VisualWidth = iSz.Width;
                    s.VisualHeight = iSz.Height;
                    if (s.VisualWidth <= 0 || s.VisualHeight <= 0)
                        throw new Exception("Görsel boyutu okunamadı: " + path);
                }
                else
                {
                    continue;
                }

                prepared.Add(s);
            }
            return prepared;
        }

        private static string BuildMediaSlideXml(
            PreparedMediaSlide s,
            int slideNum,
            long slaytCx,
            long slaytCy,
            MediaToPptxOptions opts,
            bool hasVideoOrAudioRels)
        {
            long topMargin = 0L;
            string titleShapeXml = "";
            if (opts.ShowTitle && !string.IsNullOrEmpty(s.Title))
            {
                topMargin = Math.Max(480000L, slaytCy / 11L);
                long fontSz = slaytCy >= 9000000L ? 2400L : 2200L;
                long titlePadX = slaytCx / 24L;
                titleShapeXml =
                    "<p:sp>" +
                    "<p:nvSpPr><p:cNvPr id=\"3\" name=\"Baslik\"/><p:cNvSpPr txBox=\"1\"/><p:nvPr/></p:nvSpPr>" +
                    string.Format("<p:spPr><a:xfrm><a:off x=\"{0}\" y=\"{1}\"/><a:ext cx=\"{2}\" cy=\"{3}\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom><a:noFill/></p:spPr>",
                        titlePadX, topMargin / 8L, slaytCx - titlePadX * 2L, topMargin - topMargin / 6L) +
                    "<p:txBody><a:bodyPr wrap=\"square\" anchor=\"ctr\"/><a:lstStyle/>" +
                    "<a:p><a:pPr algn=\"ctr\"/><a:r>" +
                    string.Format("<a:rPr lang=\"tr-TR\" sz=\"{0}\" b=\"1\"><a:solidFill><a:srgbClr val=\"{1}\"/></a:solidFill><a:latin typeface=\"Segoe UI\"/></a:rPr>", fontSz, opts.TitleHex) +
                    string.Format("<a:t>{0}</a:t></a:r></a:p></p:txBody></p:sp>", XmlEsc(s.Title));
            }

            long availX = 0L;
            long availY = topMargin;
            long availW = slaytCx;
            long availH = Math.Max(1000L, slaytCy - topMargin);

            long picCx, picCy, offX, offY;
            double vw = Math.Max(1.0, s.VisualWidth);
            double vh = Math.Max(1.0, s.VisualHeight);

            if (s.SmallIcon && s.Kind == "audio")
            {
                long iconSide = Math.Max(900000L, Math.Min(availW, availH) / 4L);
                picCx = iconSide;
                picCy = iconSide;
                offX = availX + (availW - picCx) / 2L;
                offY = availY + (availH - picCy) / 2L;
            }
            else if (opts.VideoFitMode == 1 && (s.Kind == "video" || s.Kind == "image"))
            {
                // Tam ekran doldur (orani koruyarak kapla, tasan kisimlar slayt gosterisinde kirpilir)
                double ratio = Math.Max((double)availW / vw, (double)availH / vh);
                picCx = (long)Math.Round(vw * ratio);
                picCy = (long)Math.Round(vh * ratio);
                offX = availX + (long)Math.Round((availW - picCx) / 2.0);
                offY = availY + (long)Math.Round((availH - picCy) / 2.0);
            }
            else if (opts.VideoFitMode == 2)
            {
                // Ozel boyut % (ortali)
                double scale = Math.Max(15, Math.Min(100, opts.VideoScalePercent)) / 100.0;
                double boxW = availW * scale;
                double boxH = availH * scale;
                double ratio = Math.Min(boxW / vw, boxH / vh);
                picCx = (long)Math.Round(vw * ratio);
                picCy = (long)Math.Round(vh * ratio);
                offX = availX + (long)Math.Round((availW - picCx) / 2.0);
                offY = availY + (long)Math.Round((availH - picCy) / 2.0);
            }
            else
            {
                // Tam ekran sigdir (orani koru, kirpma yok)
                double ratio = Math.Min((double)availW / vw, (double)availH / vh);
                picCx = (long)Math.Round(vw * ratio);
                picCy = (long)Math.Round(vh * ratio);
                offX = availX + (long)Math.Round((availW - picCx) / 2.0);
                offY = availY + (long)Math.Round((availH - picCy) / 2.0);
            }

            string shapeName = XmlEsc(string.IsNullOrEmpty(s.Title) ? ("Slayt " + slideNum) : s.Title);
            string picXml;
            string timingXml = "";
            string transitionXml = "";

            if (s.Kind == "image" || !hasVideoOrAudioRels)
            {
                picXml =
                    string.Format("<p:pic><p:nvPicPr><p:cNvPr id=\"2\" name=\"{0}\"/><p:cNvPicPr><a:picLocks noChangeAspect=\"1\"/></p:cNvPicPr><p:nvPr/></p:nvPicPr>", shapeName) +
                    "<p:blipFill><a:blip r:embed=\"rId2\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>" +
                    string.Format("<p:spPr><a:xfrm><a:off x=\"{0}\" y=\"{1}\"/><a:ext cx=\"{2}\" cy=\"{3}\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>", offX, offY, picCx, picCy);
            }
            else
            {
                bool isVideo = (s.Kind == "video");
                string mediaTag = isVideo ? "a:videoFile" : "a:audioFile";
                string pMediaTag = isVideo ? "p:video" : "p:audio";
                string fullScrnAttr = (isVideo && opts.FullScreenPlay) ? " fullScrn=\"1\"" : "";
                int volVal = Math.Max(0, Math.Min(100, opts.VolumePercent)) * 1000;
                string showAttr = opts.HideWhenStopped ? " showWhenStopped=\"0\"" : " showWhenStopped=\"1\"";
                string repeatAttr = opts.Loop ? " repeatCount=\"indefinite\"" : "";

                picXml =
                    "<p:pic>" +
                    "<p:nvPicPr>" +
                    string.Format("<p:cNvPr id=\"2\" name=\"{0}\"><a:hlinkClick r:id=\"\" action=\"ppaction://media\"/></p:cNvPr>", shapeName) +
                    "<p:cNvPicPr><a:picLocks noChangeAspect=\"1\"/></p:cNvPicPr>" +
                    "<p:nvPr>" +
                    string.Format("<{0} r:link=\"rId3\"/>", mediaTag) +
                    "<p:extLst><p:ext uri=\"{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}\"><p14:media r:embed=\"rId2\"/></p:ext></p:extLst>" +
                    "</p:nvPr>" +
                    "</p:nvPicPr>" +
                    "<p:blipFill><a:blip r:embed=\"rId4\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>" +
                    string.Format("<p:spPr><a:xfrm><a:off x=\"{0}\" y=\"{1}\"/><a:ext cx=\"{2}\" cy=\"{3}\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr>", offX, offY, picCx, picCy) +
                    "</p:pic>";

                if (opts.AutoAdvance && !opts.Loop && s.DurationSec > 0.2)
                {
                    long advMs = (long)Math.Round(s.DurationSec * 1000.0) + 300L;
                    transitionXml = string.Format("<p:transition advClick=\"1\" advTm=\"{0}\"/>", advMs);
                }

                string mainSeqXml = "";
                if (opts.AutoPlay)
                {
                    mainSeqXml =
                        "<p:seq concurrent=\"1\" nextAc=\"seek\">" +
                        "<p:cTn id=\"2\" dur=\"indefinite\" nodeType=\"mainSeq\"><p:childTnLst>" +
                        "<p:par><p:cTn id=\"3\" fill=\"hold\">" +
                        "<p:stCondLst><p:cond delay=\"indefinite\"/><p:cond evt=\"onBegin\" delay=\"0\"><p:tn val=\"2\"/></p:cond></p:stCondLst>" +
                        "<p:childTnLst><p:par><p:cTn id=\"4\" fill=\"hold\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst>" +
                        "<p:childTnLst><p:par><p:cTn id=\"5\" presetID=\"1\" presetClass=\"mediacall\" presetSubtype=\"0\" fill=\"hold\" nodeType=\"withEffect\">" +
                        "<p:stCondLst><p:cond delay=\"0\"/></p:stCondLst>" +
                        "<p:childTnLst><p:cmd type=\"call\" cmd=\"playFrom(0.0)\"><p:cBhvr><p:cTn id=\"6\" dur=\"1\" fill=\"hold\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl></p:cBhvr></p:cmd></p:childTnLst>" +
                        "</p:cTn></p:par></p:childTnLst></p:cTn></p:par></p:childTnLst>" +
                        "</p:cTn></p:par>" +
                        "</p:childTnLst></p:cTn>" +
                        "<p:prevCondLst><p:cond evt=\"onPrev\" delay=\"0\"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:prevCondLst>" +
                        "<p:nextCondLst><p:cond evt=\"onNext\" delay=\"0\"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:nextCondLst>" +
                        "</p:seq>";
                }

                string mediaDurAttr = (s.DurationSec > 0.1 && !opts.Loop)
                    ? string.Format(" dur=\"{0}\"", (long)Math.Round(s.DurationSec * 1000.0))
                    : "";

                string mediaNodeXml =
                    string.Format("<{0}{1}><p:cMediaNode vol=\"{2}\"{3}>", pMediaTag, fullScrnAttr, volVal, showAttr) +
                    string.Format("<p:cTn id=\"7\"{0}{1} fill=\"hold\" display=\"0\"><p:stCondLst><p:cond delay=\"indefinite\"/></p:stCondLst></p:cTn>", mediaDurAttr, repeatAttr) +
                    "<p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl>" +
                    string.Format("</p:cMediaNode></{0}>", pMediaTag);

                string interactiveSeqXml =
                    "<p:seq concurrent=\"1\" nextAc=\"seek\">" +
                    "<p:cTn id=\"8\" restart=\"whenNotActive\" fill=\"hold\" evtFilter=\"cancelBubble\" nodeType=\"interactiveSeq\">" +
                    "<p:stCondLst><p:cond evt=\"onClick\" delay=\"0\"><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl></p:cond></p:stCondLst>" +
                    "<p:endSync evt=\"end\" delay=\"0\"><p:rtn val=\"all\"/></p:endSync>" +
                    "<p:childTnLst><p:par><p:cTn id=\"9\" fill=\"hold\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst>" +
                    "<p:childTnLst><p:par><p:cTn id=\"10\" fill=\"hold\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst>" +
                    "<p:childTnLst><p:par><p:cTn id=\"11\" presetID=\"2\" presetClass=\"mediacall\" presetSubtype=\"0\" fill=\"hold\" nodeType=\"clickEffect\">" +
                    "<p:stCondLst><p:cond delay=\"0\"/></p:stCondLst>" +
                    "<p:childTnLst><p:cmd type=\"call\" cmd=\"togglePause\"><p:cBhvr><p:cTn id=\"12\" dur=\"1\" fill=\"hold\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl></p:cBhvr></p:cmd></p:childTnLst>" +
                    "</p:cTn></p:par></p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn></p:par></p:childTnLst>" +
                    "</p:cTn>" +
                    "<p:nextCondLst><p:cond evt=\"onClick\" delay=\"0\"><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl></p:cond></p:nextCondLst>" +
                    "</p:seq>";

                timingXml =
                    "<p:timing><p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" restart=\"never\" nodeType=\"tmRoot\"><p:childTnLst>" +
                    mainSeqXml + mediaNodeXml + interactiveSeqXml +
                    "</p:childTnLst></p:cTn></p:par></p:tnLst></p:timing>";
            }

            return
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<p:sld xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\">" +
                "<p:cSld>" +
                string.Format("<p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"{0}\"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>", opts.BgHex) +
                "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>" +
                "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>" +
                picXml + titleShapeXml +
                "</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>" +
                transitionXml + timingXml +
                "</p:sld>";
        }

        private static string BuildMediaSlideRelsXml(string layoutTarget, string mediaEntryName, string posterEntryName, string kind)
        {
            if (kind == "image")
            {
                return
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    string.Format("<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout\" Target=\"{0}\"/>", layoutTarget) +
                    string.Format("<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"../media/{0}\"/>", posterEntryName) +
                    "</Relationships>";
            }
            string legacyType = (kind == "video")
                ? "http://schemas.openxmlformats.org/officeDocument/2006/relationships/video"
                : "http://schemas.openxmlformats.org/officeDocument/2006/relationships/audio";
            return
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                string.Format("<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout\" Target=\"{0}\"/>", layoutTarget) +
                string.Format("<Relationship Id=\"rId2\" Type=\"http://schemas.microsoft.com/office/2007/relationships/media\" Target=\"../media/{0}\"/>", mediaEntryName) +
                string.Format("<Relationship Id=\"rId3\" Type=\"{0}\" Target=\"../media/{1}\"/>", legacyType, mediaEntryName) +
                string.Format("<Relationship Id=\"rId4\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"../media/{0}\"/>", posterEntryName) +
                "</Relationships>";
        }

        public static void CreatePptxFromMedia(
            IList<string> filePaths,
            MediaToPptxOptions opts,
            string outputPath,
            Action<string, int, int> onProgress,
            Func<bool> isCancelled)
        {
            if (filePaths == null || filePaths.Count == 0)
                throw new Exception("Sunuma eklenecek medya veya görsel bulunamadı.");
            if (opts == null) opts = new MediaToPptxOptions();

            List<string> tempFiles = new List<string>();
            string tempZip = outputPath + ".tmp_" + Guid.NewGuid().ToString("N");
            try
            {
                List<PreparedMediaSlide> prepared = PrepareMediaSlides(filePaths, opts, tempFiles, onProgress, isCancelled);
                if (prepared.Count == 0)
                    throw new Exception("Sunuma eklenecek desteklenen dosya bulunamadı.");

                long slaytCx, slaytCy;
                if (opts.RatioPreset == 1) { slaytCx = 9144000L; slaytCy = 6858000L; }       // 4:3
                else if (opts.RatioPreset == 2) { slaytCx = 6858000L; slaytCy = 12192000L; } // 9:16
                else if (opts.RatioPreset == 3)
                {
                    double fw = Math.Max(1.0, prepared[0].VisualWidth);
                    double fh = Math.Max(1.0, prepared[0].VisualHeight);
                    if (fw >= fh)
                    {
                        slaytCx = 12192000L;
                        slaytCy = (long)Math.Round(12192000.0 * fh / fw);
                        if (slaytCy > 12192000L) slaytCy = 12192000L;
                    }
                    else
                    {
                        slaytCy = 12192000L;
                        slaytCx = (long)Math.Round(12192000.0 * fw / fh);
                    }
                }
                else { slaytCx = 12192000L; slaytCy = 6858000L; } // 16:9

                int n = prepared.Count;
                int mediaCount = 0;
                HashSet<string> usedExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (PreparedMediaSlide s in prepared)
                {
                    usedExts.Add(s.PosterExt);
                    if (s.Kind == "video" || s.Kind == "audio")
                    {
                        usedExts.Add(s.MediaExt);
                        mediaCount++;
                    }
                }

                if (onProgress != null) onProgress("PPTX paketleniyor…", n, n);

                using (FileStream fs = File.Create(tempZip))
                using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create, false))
                {
                    StringBuilder ct = new StringBuilder();
                    ct.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
                    ct.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
                    ct.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
                    ct.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
                    foreach (string e in usedExts)
                        ct.AppendFormat("<Default Extension=\"{0}\" ContentType=\"{1}\"/>", e, MimeTypeForMediaExt(e));
                    ct.Append("<Override PartName=\"/ppt/presentation.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml\"/>");
                    ct.Append("<Override PartName=\"/ppt/slideMasters/slideMaster1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slideMaster+xml\"/>");
                    ct.Append("<Override PartName=\"/ppt/slideLayouts/slideLayout1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slideLayout+xml\"/>");
                    ct.Append("<Override PartName=\"/ppt/theme/theme1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.theme+xml\"/>");
                    ct.Append("<Override PartName=\"/ppt/presProps.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presProps+xml\"/>");
                    ct.Append("<Override PartName=\"/ppt/viewProps.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.viewProps+xml\"/>");
                    ct.Append("<Override PartName=\"/ppt/tableStyles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.tableStyles+xml\"/>");
                    ct.Append("<Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\"/>");
                    ct.Append("<Override PartName=\"/docProps/app.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.extended-properties+xml\"/>");
                    for (int i = 1; i <= n; i++)
                        ct.AppendFormat("<Override PartName=\"/ppt/slides/slide{0}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slide+xml\"/>", i);
                    ct.Append("</Types>");
                    ZipAddText(zip, "[Content_Types].xml", ct.ToString());

                    ZipAddText(zip, "_rels/.rels",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"ppt/presentation.xml\"/>" +
                        "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\"/>" +
                        "<Relationship Id=\"rId3\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties\" Target=\"docProps/app.xml\"/>" +
                        "</Relationships>");

                    string nowIso = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                    ZipAddText(zip, "docProps/core.xml",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:dcterms=\"http://purl.org/dc/terms/\" xmlns:dcmitype=\"http://purl.org/dc/dcmitype/\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">" +
                        "<dc:creator>Cevirgec</dc:creator>" +
                        "<dcterms:created xsi:type=\"dcterms:W3CDTF\">" + nowIso + "</dcterms:created>" +
                        "<dcterms:modified xsi:type=\"dcterms:W3CDTF\">" + nowIso + "</dcterms:modified>" +
                        "</cp:coreProperties>");

                    ZipAddText(zip, "docProps/app.xml",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\" xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\">" +
                        "<Application>Microsoft Office PowerPoint</Application>" +
                        "<Slides>" + n + "</Slides>" +
                        "<Notes>0</Notes><HiddenSlides>0</HiddenSlides><MMClips>" + mediaCount + "</MMClips>" +
                        "<ScaleCrop>false</ScaleCrop><LinksUpToDate>false</LinksUpToDate><SharedDoc>false</SharedDoc><HyperlinksChanged>false</HyperlinksChanged>" +
                        "<AppVersion>16.0000</AppVersion></Properties>");

                    StringBuilder presRels = new StringBuilder();
                    presRels.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
                    presRels.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
                    presRels.Append("<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster\" Target=\"slideMasters/slideMaster1.xml\"/>");
                    presRels.Append("<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/presProps\" Target=\"presProps.xml\"/>");
                    presRels.Append("<Relationship Id=\"rId3\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/viewProps\" Target=\"viewProps.xml\"/>");
                    presRels.Append("<Relationship Id=\"rId4\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme\" Target=\"theme/theme1.xml\"/>");
                    presRels.Append("<Relationship Id=\"rId5\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/tableStyles\" Target=\"tableStyles.xml\"/>");

                    StringBuilder sldIdLst = new StringBuilder();
                    for (int i = 1; i <= n; i++)
                    {
                        string rid = "rId" + (i + 5);
                        int sid = 255 + i;
                        presRels.AppendFormat("<Relationship Id=\"{0}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide\" Target=\"slides/slide{1}.xml\"/>", rid, i);
                        sldIdLst.AppendFormat("<p:sldId id=\"{0}\" r:id=\"{1}\"/>", sid, rid);
                    }
                    presRels.Append("</Relationships>");
                    ZipAddText(zip, "ppt/_rels/presentation.xml.rels", presRels.ToString());

                    ZipAddText(zip, "ppt/presentation.xml",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<p:presentation xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" saveSubsetFonts=\"1\">" +
                        "<p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst>" +
                        "<p:sldIdLst>" + sldIdLst.ToString() + "</p:sldIdLst>" +
                        string.Format("<p:sldSz cx=\"{0}\" cy=\"{1}\"/>", slaytCx, slaytCy) +
                        "<p:notesSz cx=\"6858000\" cy=\"9144000\"/>" +
                        "</p:presentation>");

                    ZipAddText(zip, "ppt/presProps.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><p:presentationPr xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>");
                    ZipAddText(zip, "ppt/viewProps.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><p:viewPr xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:normalViewPr><p:restoredLeft sz=\"15620\"/><p:restoredTop sz=\"94660\"/></p:normalViewPr></p:viewPr>");
                    ZipAddText(zip, "ppt/tableStyles.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><a:tblStyleLst xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" def=\"{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}\"/>");

                    ZipAddText(zip, "ppt/theme/theme1.xml",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<a:theme xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" name=\"Office Theme\"><a:themeElements>" +
                        "<a:clrScheme name=\"Office\"><a:dk1><a:sysClr val=\"windowText\" lastClr=\"000000\"/></a:dk1><a:lt1><a:sysClr val=\"window\" lastClr=\"FFFFFF\"/></a:lt1><a:dk2><a:srgbClr val=\"1F497D\"/></a:dk2><a:lt2><a:srgbClr val=\"EEECE1\"/></a:lt2><a:accent1><a:srgbClr val=\"4F81BD\"/></a:accent1><a:accent2><a:srgbClr val=\"C0504D\"/></a:accent2><a:accent3><a:srgbClr val=\"9BBB59\"/></a:accent3><a:accent4><a:srgbClr val=\"8064A2\"/></a:accent4><a:accent5><a:srgbClr val=\"4BACC6\"/></a:accent5><a:accent6><a:srgbClr val=\"F79646\"/></a:accent6><a:hlink><a:srgbClr val=\"0000FF\"/></a:hlink><a:folHlink><a:srgbClr val=\"800080\"/></a:folHlink></a:clrScheme>" +
                        "<a:fontScheme name=\"Office\"><a:majorFont><a:latin typeface=\"Calibri\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:majorFont><a:minorFont><a:latin typeface=\"Calibri\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:minorFont></a:fontScheme>" +
                        "<a:fmtScheme name=\"Office\"><a:fillStyleLst><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:fillStyleLst>" +
                        "<a:lnStyleLst><a:ln w=\"9525\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:ln><a:ln w=\"25400\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:ln><a:ln w=\"38100\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:ln></a:lnStyleLst>" +
                        "<a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst>" +
                        "<a:bgFillStyleLst><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:bgFillStyleLst></a:fmtScheme>" +
                        "</a:themeElements><a:objectDefaults/><a:extraClrSchemeLst/></a:theme>");

                    ZipAddText(zip, "ppt/slideMasters/_rels/slideMaster1.xml.rels",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout\" Target=\"../slideLayouts/slideLayout1.xml\"/>" +
                        "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme\" Target=\"../theme/theme1.xml\"/>" +
                        "</Relationships>");

                    ZipAddText(zip, "ppt/slideMasters/slideMaster1.xml",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<p:sldMaster xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\">" +
                        "<p:cSld><p:bg><p:bgRef idx=\"1001\"><a:schemeClr val=\"bg1\"/></p:bgRef></p:bg><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr></p:spTree></p:cSld>" +
                        "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>" +
                        "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/></p:sldLayoutIdLst>" +
                        "</p:sldMaster>");

                    ZipAddText(zip, "ppt/slideLayouts/_rels/slideLayout1.xml.rels",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster\" Target=\"../slideMasters/slideMaster1.xml\"/>" +
                        "</Relationships>");

                    ZipAddText(zip, "ppt/slideLayouts/slideLayout1.xml",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<p:sldLayout xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" type=\"blank\" preserve=\"1\">" +
                        "<p:cSld name=\"Blank\"><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr></p:spTree></p:cSld>" +
                        "<p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sldLayout>");

                    int mediaIdx = 0;
                    for (int i = 1; i <= n; i++)
                    {
                        if (isCancelled != null && isCancelled()) throw new OperationCanceledException("İptal edildi.");
                        PreparedMediaSlide s = prepared[i - 1];
                        string posterName = string.Format("image{0}.{1}", i, s.PosterExt);
                        ZipAddFile(zip, "ppt/media/" + posterName, s.PosterFile);

                        string mediaName = null;
                        bool hasMedia = (s.Kind == "video" || s.Kind == "audio");
                        if (hasMedia)
                        {
                            mediaIdx++;
                            mediaName = string.Format("media{0}.{1}", mediaIdx, s.MediaExt);
                            if (onProgress != null)
                                onProgress(string.Format("Gömülüyor ({0}/{1}): {2}", i, n, Path.GetFileName(s.SourcePath)), i - 1, n);
                            ZipAddFile(zip, "ppt/media/" + mediaName, s.MediaFile);
                        }

                        ZipAddText(zip, string.Format("ppt/slides/_rels/slide{0}.xml.rels", i),
                            BuildMediaSlideRelsXml("../slideLayouts/slideLayout1.xml", mediaName, posterName, s.Kind));
                        ZipAddText(zip, string.Format("ppt/slides/slide{0}.xml", i),
                            BuildMediaSlideXml(s, i, slaytCx, slaytCy, opts, hasMedia));
                    }
                }

                if (File.Exists(outputPath)) File.Delete(outputPath);
                File.Move(tempZip, outputPath);
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
                foreach (string t in tempFiles)
                {
                    try { if (File.Exists(t)) File.Delete(t); } catch { }
                }
            }
        }

        public static void AppendMediaToPptx(
            string sourcePptx,
            IList<string> filePaths,
            MediaToPptxOptions opts,
            string outputPath,
            Action<string, int, int> onProgress,
            Func<bool> isCancelled)
        {
            const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
            const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            const string PR = "http://schemas.openxmlformats.org/package/2006/relationships";
            const string CT = "http://schemas.openxmlformats.org/package/2006/content-types";
            const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";

            if (filePaths == null || filePaths.Count == 0)
                throw new Exception("Sunuma eklenecek medya veya görsel bulunamadı.");
            if (opts == null) opts = new MediaToPptxOptions();

            List<string> tempFiles = new List<string>();
            string tempZip = outputPath + ".tmp_" + Guid.NewGuid().ToString("N");
            File.Copy(sourcePptx, tempZip, true);
            try
            {
                List<PreparedMediaSlide> prepared = PrepareMediaSlides(filePaths, opts, tempFiles, onProgress, isCancelled);
                if (prepared.Count == 0) throw new Exception("Eklenecek desteklenen dosya bulunamadı.");

                File.SetAttributes(tempZip, FileAttributes.Normal);
                using (ZipArchive zip = ZipFile.Open(tempZip, ZipArchiveMode.Update))
                {
                    XmlDocument sunu = ReadZipXml(zip, "ppt/presentation.xml");
                    XmlDocument rels = ReadZipXml(zip, "ppt/_rels/presentation.xml.rels");
                    XmlDocument tipler = ReadZipXml(zip, "[Content_Types].xml");

                    XmlElement boyut = (XmlElement)sunu.GetElementsByTagName("sldSz", P)[0];
                    long cx = long.Parse(boyut.GetAttribute("cx"), CultureInfo.InvariantCulture);
                    long cy = long.Parse(boyut.GetAttribute("cy"), CultureInfo.InvariantCulture);

                    List<string> layouts = new List<string>();
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        if (Regex.IsMatch(e.FullName, @"^ppt/slideLayouts/[^/]+\.xml$"))
                            layouts.Add(e.FullName);
                    }
                    layouts.Sort(StringComparer.OrdinalIgnoreCase);
                    if (layouts.Count == 0) throw new Exception("Sunumda slayt düzeni bulunamadı.");

                    string chosenLayout = null;
                    foreach (string l in layouts)
                    {
                        if (ReadZipXml(zip, l).DocumentElement.GetAttribute("type") == "blank")
                        {
                            chosenLayout = l;
                            break;
                        }
                    }
                    if (chosenLayout == null) chosenLayout = layouts[0];

                    XmlNode listeNode = sunu.GetElementsByTagName("sldIdLst", P)[0];
                    if (listeNode == null)
                    {
                        listeNode = sunu.CreateElement("p", "sldIdLst", P);
                        sunu.DocumentElement.InsertBefore(listeNode, boyut);
                    }

                    int no = 0;
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        Match m = Regex.Match(e.FullName, @"^ppt/slides/slide(\d+)\.xml$");
                        if (m.Success) no = Math.Max(no, int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
                    }

                    long kimlik = 255L;
                    foreach (XmlElement n in sunu.GetElementsByTagName("sldId", P))
                    {
                        if (n.HasAttribute("id"))
                            kimlik = Math.Max(kimlik, long.Parse(n.GetAttribute("id"), CultureInfo.InvariantCulture));
                    }

                    HashSet<string> existingExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (XmlNode child in tipler.DocumentElement.ChildNodes)
                    {
                        XmlElement el = child as XmlElement;
                        if (el != null && el.LocalName == "Default" && el.HasAttribute("Extension"))
                            existingExts.Add(el.GetAttribute("Extension"));
                    }

                    HashSet<string> neededExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (PreparedMediaSlide s in prepared)
                    {
                        neededExts.Add(s.PosterExt);
                        if (s.Kind == "video" || s.Kind == "audio") neededExts.Add(s.MediaExt);
                    }
                    foreach (string ext in neededExts)
                    {
                        if (!existingExts.Contains(ext))
                        {
                            XmlElement t = tipler.CreateElement("Default", CT);
                            t.SetAttribute("Extension", ext);
                            t.SetAttribute("ContentType", MimeTypeForMediaExt(ext));
                            tipler.DocumentElement.PrependChild(t);
                        }
                    }

                    XmlNodeList sections = sunu.GetElementsByTagName("section", P14);

                    for (int idx = 0; idx < prepared.Count; idx++)
                    {
                        if (isCancelled != null && isCancelled()) throw new OperationCanceledException("İptal edildi.");
                        PreparedMediaSlide s = prepared[idx];
                        if (onProgress != null)
                            onProgress(string.Format("Sunuma ekleniyor ({0}/{1}): {2}", idx + 1, prepared.Count, Path.GetFileName(s.SourcePath)), idx, prepared.Count);

                        no++;
                        kimlik++;
                        string rid = "rIdCvM" + no + "_" + Guid.NewGuid().ToString("N").Substring(0, 6);
                        string posterName = "cevirgec_p_" + Guid.NewGuid().ToString("N") + "." + s.PosterExt;
                        ZipAddFile(zip, "ppt/media/" + posterName, s.PosterFile);

                        string mediaName = null;
                        bool hasMedia = (s.Kind == "video" || s.Kind == "audio");
                        if (hasMedia)
                        {
                            mediaName = "cevirgec_m_" + Guid.NewGuid().ToString("N") + "." + s.MediaExt;
                            ZipAddFile(zip, "ppt/media/" + mediaName, s.MediaFile);
                        }

                        ZipAddText(zip, string.Format("ppt/slides/slide{0}.xml", no),
                            BuildMediaSlideXml(s, no, cx, cy, opts, hasMedia));
                        ZipAddText(zip, string.Format("ppt/slides/_rels/slide{0}.xml.rels", no),
                            BuildMediaSlideRelsXml("/" + chosenLayout, mediaName, posterName, s.Kind));

                        XmlElement rel = rels.CreateElement("Relationship", PR);
                        rel.SetAttribute("Id", rid);
                        rel.SetAttribute("Type", R + "/slide");
                        rel.SetAttribute("Target", string.Format("slides/slide{0}.xml", no));
                        rels.DocumentElement.AppendChild(rel);

                        XmlElement sid = sunu.CreateElement("p", "sldId", P);
                        sid.SetAttribute("id", kimlik.ToString(CultureInfo.InvariantCulture));
                        XmlAttribute at = sunu.CreateAttribute("r", "id", R);
                        at.Value = rid;
                        sid.Attributes.Append(at);
                        listeNode.AppendChild(sid);

                        if (sections.Count > 0)
                        {
                            XmlElement lastSec = (XmlElement)sections[sections.Count - 1];
                            XmlNodeList secLst = lastSec.GetElementsByTagName("sldIdLst", P14);
                            if (secLst.Count > 0)
                            {
                                XmlElement b = sunu.CreateElement("p14", "sldId", P14);
                                b.SetAttribute("id", kimlik.ToString(CultureInfo.InvariantCulture));
                                secLst[0].AppendChild(b);
                            }
                        }

                        XmlElement ov = tipler.CreateElement("Override", CT);
                        ov.SetAttribute("PartName", string.Format("/ppt/slides/slide{0}.xml", no));
                        ov.SetAttribute("ContentType", "application/vnd.openxmlformats-officedocument.presentationml.slide+xml");
                        tipler.DocumentElement.AppendChild(ov);
                    }

                    WriteZipXml(zip, "ppt/presentation.xml", sunu);
                    WriteZipXml(zip, "ppt/_rels/presentation.xml.rels", rels);
                    WriteZipXml(zip, "[Content_Types].xml", tipler);
                }

                if (File.Exists(outputPath)) File.Delete(outputPath);
                File.Move(tempZip, outputPath);
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
                foreach (string t in tempFiles)
                {
                    try { if (File.Exists(t)) File.Delete(t); } catch { }
                }
            }
        }

        // =========================================================================
        // 6) KLASÖR VE HER TÜRLÜ DOSYA -> ZIP SIKIŞTIRMA & GÜVENLİ ZIP ÇIKARMA
        // =========================================================================
        private sealed class ZipWorkItem
        {
            public string FullPath;
            public string EntryName;
            public bool IsEmptyDir;
        }

        /// <summary>
        /// Seçilen dosya ve/veya klasörleri (alt klasörler ve boş klasörler dahil, UTF-8 Türkçe adlarla)
        /// atomik olarak tek bir ZIP arşivine dönüştürür. Kendi kendini arşivleme ve sembolik bağ döngülerine karşı korumalıdır.
        /// </summary>
        public static int CreateZipArchive(IEnumerable<string> inputPaths, string outputZipPath, Action<string, int, int> onProgress, Func<bool> isCancelled)
        {
            if (inputPaths == null) throw new Exception("Sıkıştırılacak dosya veya klasör seçilmedi.");
            if (string.IsNullOrWhiteSpace(outputZipPath)) throw new Exception("Geçersiz çıktı yolu.");

            string normOut = Path.GetFullPath(outputZipPath);
            string outDir = Path.GetDirectoryName(normOut);
            if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);

            List<ZipWorkItem> items = new List<ZipWorkItem>();
            HashSet<string> usedTopNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string raw in inputPaths)
            {
                if (isCancelled != null && isCancelled()) throw new OperationCanceledException();
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string full = Path.GetFullPath(raw.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

                if (File.Exists(full))
                {
                    if (string.Equals(full, normOut, StringComparison.OrdinalIgnoreCase)) continue;
                    string baseTop = Path.GetFileName(full);
                    string top = MakeUniqueZipName(baseTop, usedTopNames, false);
                    items.Add(new ZipWorkItem { FullPath = full, EntryName = top, IsEmptyDir = false });
                }
                else if (Directory.Exists(full))
                {
                    string folderName = Path.GetFileName(full);
                    if (string.IsNullOrWhiteSpace(folderName)) folderName = "Klasor";
                    string topDir = MakeUniqueZipName(folderName, usedTopNames, true);
                    CollectDirectoryForZip(full, topDir, normOut, items, isCancelled, 0);
                }
            }

            if (items.Count == 0)
                throw new Exception("ZIP arşivine eklenecek dosya veya klasör bulunamadı.");

            string tempZip = Path.Combine(Path.GetTempPath(), "cevirgec_zip_" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                using (FileStream fs = new FileStream(tempZip, FileMode.Create, FileAccess.Write, FileShare.None))
                using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create, false, Encoding.UTF8))
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (isCancelled != null && isCancelled()) throw new OperationCanceledException();
                        ZipWorkItem wi = items[i];
                        if (onProgress != null) onProgress(wi.EntryName, i + 1, items.Count);

                        string entryPath = wi.EntryName.Replace('\\', '/').TrimStart('/');
                        if (wi.IsEmptyDir)
                        {
                            if (!entryPath.EndsWith("/")) entryPath += "/";
                            zip.CreateEntry(entryPath, CompressionLevel.NoCompression);
                        }
                        else
                        {
                            ZipArchiveEntry entry = zip.CreateEntry(entryPath, CompressionLevel.Optimal);
                            try { entry.LastWriteTime = new DateTimeOffset(File.GetLastWriteTime(wi.FullPath)); } catch { }
                            using (FileStream src = new FileStream(wi.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                            using (Stream dst = entry.Open())
                            {
                                byte[] buf = new byte[65536];
                                int read;
                                while ((read = src.Read(buf, 0, buf.Length)) > 0)
                                {
                                    if (isCancelled != null && isCancelled()) throw new OperationCanceledException();
                                    dst.Write(buf, 0, read);
                                }
                            }
                        }
                    }
                }

                if (File.Exists(normOut)) File.Delete(normOut);
                try
                {
                    File.Move(tempZip, normOut);
                }
                catch
                {
                    File.Copy(tempZip, normOut, true);
                    try { File.Delete(tempZip); } catch { }
                }
                return items.Count;
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
            }
        }

        private static string MakeUniqueZipName(string name, HashSet<string> used, bool isDir)
        {
            string candidate = name;
            int n = 1;
            while (used.Contains(candidate))
            {
                if (isDir)
                {
                    candidate = string.Format("{0} ({1})", name, n);
                }
                else
                {
                    string stem = Path.GetFileNameWithoutExtension(name);
                    string ext = Path.GetExtension(name);
                    candidate = string.Format("{0} ({1}){2}", stem, n, ext);
                }
                n++;
            }
            used.Add(candidate);
            return candidate;
        }

        private static void CollectDirectoryForZip(string dirPath, string relPrefix, string skipOutputZip, List<ZipWorkItem> items, Func<bool> isCancelled, int depth)
        {
            if (depth > 32) return; // Sonsuz sembolik bag / derinlik korumasi
            if (isCancelled != null && isCancelled()) throw new OperationCanceledException();

            string[] files = new string[0];
            string[] subDirs = new string[0];
            try { files = Directory.GetFiles(dirPath); } catch { }
            try { subDirs = Directory.GetDirectories(dirPath); } catch { }

            if (files.Length == 0 && subDirs.Length == 0)
            {
                items.Add(new ZipWorkItem { FullPath = dirPath, EntryName = relPrefix + "/", IsEmptyDir = true });
                return;
            }

            foreach (string f in files)
            {
                if (isCancelled != null && isCancelled()) throw new OperationCanceledException();
                string fullF = Path.GetFullPath(f);
                if (string.Equals(fullF, skipOutputZip, StringComparison.OrdinalIgnoreCase)) continue;
                items.Add(new ZipWorkItem { FullPath = fullF, EntryName = relPrefix + "/" + Path.GetFileName(f), IsEmptyDir = false });
            }

            foreach (string sd in subDirs)
            {
                if (isCancelled != null && isCancelled()) throw new OperationCanceledException();
                try
                {
                    FileAttributes attrs = File.GetAttributes(sd);
                    if ((attrs & FileAttributes.ReparsePoint) != 0) continue; // Sembolik bag dongusu korumasi
                }
                catch { continue; }
                string subName = Path.GetFileName(sd);
                if (string.IsNullOrWhiteSpace(subName)) continue;
                CollectDirectoryForZip(sd, relPrefix + "/" + subName, skipOutputZip, items, isCancelled, depth + 1);
            }
        }

        /// <summary>
        /// PPTX sunumunun slaytlarının içine gömülü fotoğrafları slayt sırasıyla çıkarır (arka tema/şablon görsellerini almaz).
        /// </summary>
        public static List<string> ExtractImagesFromPptx(string pptxPath, string outDir)
        {
            List<string> extracted = new List<string>();
            if (string.IsNullOrEmpty(pptxPath) || !File.Exists(pptxPath))
                throw new FileNotFoundException("PPTX dosyası bulunamadı.", pptxPath);
            Directory.CreateDirectory(outDir);

            HashSet<string> allowedExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".png", ".jpg", ".jpeg", ".jfif", ".webp", ".bmp", ".gif", ".tif", ".tiff" };

            const long maxSingleImageBytes = 64L * 1024L * 1024L;
            const long maxTotalBytes = 512L * 1024L * 1024L;
            long totalWritten = 0;

            using (FileStream fs = new FileStream(pptxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read, false))
            {
                List<string> orderedMedia = new List<string>();
                HashSet<string> seenGlobal = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                // 1) presentation.xml -> slayt sirasi -> her slaytin kendi icindeki <a:blip r:embed> gorselleri
                try
                {
                    ZipArchiveEntry presEntry = zip.GetEntry("ppt/presentation.xml");
                    ZipArchiveEntry presRelsEntry = zip.GetEntry("ppt/_rels/presentation.xml.rels");
                    if (presEntry != null && presRelsEntry != null)
                    {
                        XmlDocument presDoc, presRelsDoc;
                        using (Stream s1 = presEntry.Open()) presDoc = AppTools.SafeLoadXml(s1, true);
                        using (Stream s2 = presRelsEntry.Open()) presRelsDoc = AppTools.SafeLoadXml(s2, true);

                        Dictionary<string, string> presRelMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (XmlNode rn in presRelsDoc.GetElementsByTagName("Relationship"))
                        {
                            XmlElement re = rn as XmlElement;
                            if (re == null) continue;
                            string id = re.GetAttribute("Id");
                            string tgt = re.GetAttribute("Target");
                            if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(tgt))
                                presRelMap[id] = tgt;
                        }

                        const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
                        const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
                        const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";

                        foreach (XmlNode sn in presDoc.GetElementsByTagName("sldId", P))
                        {
                            XmlElement se = sn as XmlElement;
                            if (se == null) continue;
                            string rid = se.GetAttribute("id", R);
                            string relTarget;
                            if (string.IsNullOrEmpty(rid) || !presRelMap.TryGetValue(rid, out relTarget)) continue;

                            string slidePath = relTarget.Replace('\\', '/').TrimStart('/');
                            if (!slidePath.StartsWith("ppt/", StringComparison.OrdinalIgnoreCase))
                                slidePath = "ppt/" + slidePath;
                            string slideDir = Path.GetDirectoryName(slidePath).Replace('\\', '/');
                            string slideFile = Path.GetFileName(slidePath);
                            string slideRelsPath = slideDir + "/_rels/" + slideFile + ".rels";

                            ZipArchiveEntry sEntry = zip.GetEntry(slidePath);
                            ZipArchiveEntry srEntry = zip.GetEntry(slideRelsPath);
                            if (sEntry == null || srEntry == null) continue;

                            XmlDocument sDoc, srDoc;
                            using (Stream ss1 = sEntry.Open()) sDoc = AppTools.SafeLoadXml(ss1, true);
                            using (Stream ss2 = srEntry.Open()) srDoc = AppTools.SafeLoadXml(ss2, true);

                            Dictionary<string, string> slideImgRels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            foreach (XmlNode rn in srDoc.GetElementsByTagName("Relationship"))
                            {
                                XmlElement re = rn as XmlElement;
                                if (re == null) continue;
                                string typeAttr = re.GetAttribute("Type") ?? "";
                                if (typeAttr.IndexOf("/image", StringComparison.OrdinalIgnoreCase) < 0) continue;
                                if (string.Equals(re.GetAttribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase)) continue;
                                string id = re.GetAttribute("Id");
                                string tgt = (re.GetAttribute("Target") ?? "").Replace('\\', '/');
                                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(tgt)) continue;
                                string resolved = ResolvePptxMediaPath(slideDir, tgt);
                                if (!string.IsNullOrEmpty(resolved)) slideImgRels[id] = resolved;
                            }

                            HashSet<string> seenInSlide = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            foreach (XmlNode bn in sDoc.GetElementsByTagName("blip", A))
                            {
                                XmlElement be = bn as XmlElement;
                                if (be == null) continue;
                                string embedId = be.GetAttribute("embed", R);
                                string mediaPath;
                                if (string.IsNullOrEmpty(embedId) || !slideImgRels.TryGetValue(embedId, out mediaPath)) continue;
                                // Slaytin kendi <p:bg> (arka plan dolgu) gorselini atla, yalnizca icerik gorsellerini al
                                bool insideBg = false;
                                XmlNode curParent = be.ParentNode;
                                while (curParent != null)
                                {
                                    if (string.Equals(curParent.LocalName, "bg", StringComparison.OrdinalIgnoreCase)) { insideBg = true; break; }
                                    curParent = curParent.ParentNode;
                                }
                                if (insideBg) continue;
                                if (seenInSlide.Add(mediaPath))
                                {
                                    orderedMedia.Add(mediaPath);
                                    seenGlobal.Add(mediaPath);
                                }
                            }
                        }
                    }
                }
                catch { }

                // 2) Fallback: slayt XML'inden bulunamadiysa ppt/media/* altindaki gorselleri sirali al
                if (orderedMedia.Count == 0)
                {
                    List<string> fallback = new List<string>();
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        string fn = (e.FullName ?? "").Replace('\\', '/');
                        if (!fn.StartsWith("ppt/media/", StringComparison.OrdinalIgnoreCase)) continue;
                        string ex = Path.GetExtension(fn);
                        if (!string.IsNullOrEmpty(ex) && allowedExts.Contains(ex))
                            fallback.Add(fn);
                    }
                    fallback.Sort(StringComparer.OrdinalIgnoreCase);
                    orderedMedia.AddRange(fallback);
                }

                int idx = 0;
                foreach (string mediaPath in orderedMedia)
                {
                    ZipArchiveEntry me = zip.GetEntry(mediaPath);
                    if (me == null) continue;
                    string ex = (Path.GetExtension(mediaPath) ?? "").ToLowerInvariant();
                    if (!allowedExts.Contains(ex)) continue;
                    if (me.Length <= 0 || me.Length > maxSingleImageBytes) continue;
                    if (totalWritten + me.Length > maxTotalBytes)
                        throw new Exception("PPTX görsel boyutu güvenlik sınırını (512 MB) aşıyor.");

                    idx++;
                    string outFile = Path.Combine(outDir, string.Format("img_{0:D4}{1}", idx, ex));
                    using (Stream src = me.Open())
                    using (FileStream dst = new FileStream(outFile, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] buf = new byte[65536];
                        int read;
                        while ((read = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            totalWritten += read;
                            if (totalWritten > maxTotalBytes)
                                throw new Exception("PPTX görsel boyutu güvenlik sınırını (512 MB) aşıyor.");
                            dst.Write(buf, 0, read);
                        }
                    }
                    extracted.Add(outFile);
                }
            }
            return extracted;
        }

        private static string ResolvePptxMediaPath(string baseDir, string relTarget)
        {
            if (string.IsNullOrEmpty(relTarget)) return null;
            string combined = relTarget.StartsWith("/") ? relTarget.TrimStart('/') : (baseDir + "/" + relTarget);
            string[] parts = combined.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> stack = new List<string>();
            foreach (string p in parts)
            {
                if (p == ".") continue;
                if (p == "..")
                {
                    if (stack.Count > 0) stack.RemoveAt(stack.Count - 1);
                }
                else stack.Add(p);
            }
            string res = string.Join("/", stack.ToArray());
            if (!res.StartsWith("ppt/media/", StringComparison.OrdinalIgnoreCase)) return null;
            return res;
        }

        /// <summary>
        /// ZIP arşivini Zip Slip (../ yol kaçışı) ve aşırı boyut korumasıyla güvenli olarak hedef klasöre çıkarır.
        /// </summary>
        public static int ExtractZipSafely(string zipPath, string destDir, Func<bool> isCancelled)
        {
            if (string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath))
                throw new FileNotFoundException("ZIP dosyası bulunamadı.", zipPath);
            Directory.CreateDirectory(destDir);
            string fullDestRoot = Path.GetFullPath(destDir);
            if (!fullDestRoot.EndsWith(Path.DirectorySeparatorChar.ToString()))
                fullDestRoot += Path.DirectorySeparatorChar;

            int count = 0;
            const long maxTotalBytes = 4L * 1024L * 1024L * 1024L; // 4 GB Zip Bomb siniri
            long totalWritten = 0;

            using (FileStream fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read, false, Encoding.UTF8))
            {
                if (zip.Entries.Count > 50000)
                    throw new Exception("ZIP arşivi 50.000 öğe güvenlik sınırını aşıyor.");

                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    if (isCancelled != null && isCancelled()) throw new OperationCanceledException();
                    string rawName = entry.FullName ?? "";
                    if (rawName.IndexOf('\0') >= 0)
                        throw new Exception("Güvenlik engeli: ZIP içinde geçersiz boş karakter tespit edildi.");
                    string rel = rawName.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
                    if (string.IsNullOrWhiteSpace(rel)) continue;
                    // NTFS Alternate Data Stream (:) ve Windows aygit adi (CON, NUL, COM1 vb.) korumasi
                    if (rel.IndexOf(':') >= 0)
                        throw new Exception("Güvenlik engeli: ZIP içinde geçersiz NTFS akış karakteri (:) tespit edildi.");
                    char[] badChars = Path.GetInvalidFileNameChars();
                    string[] relSegs = rel.Split(new char[] { Path.DirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (string seg in relSegs)
                    {
                        string trimmedSeg = seg.Trim();
                        if (trimmedSeg == ".." || trimmedSeg.IndexOfAny(badChars) >= 0)
                            throw new Exception("Güvenlik engeli: ZIP içinde geçersiz yol veya klasör kaçışı (Zip Slip) tespit edildi.");
                        string stemUp = Path.GetFileNameWithoutExtension(trimmedSeg).Trim().ToUpperInvariant();
                        if (stemUp == "CON" || stemUp == "PRN" || stemUp == "AUX" || stemUp == "NUL" ||
                            (stemUp.Length == 4 && (stemUp.StartsWith("COM") || stemUp.StartsWith("LPT")) && char.IsDigit(stemUp[3])))
                            throw new Exception("Güvenlik engeli: ZIP içinde ayrılmış sistem aygıt adı tespit edildi.");
                    }

                    string targetPath = Path.GetFullPath(Path.Combine(fullDestRoot, rel));
                    if (!targetPath.StartsWith(fullDestRoot, StringComparison.OrdinalIgnoreCase))
                        throw new Exception("Güvenlik engeli: ZIP içinde geçersiz klasör kaçışı (Zip Slip) tespit edildi.");

                    if (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\"))
                    {
                        Directory.CreateDirectory(targetPath);
                        continue;
                    }

                    string parent = Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

                    using (Stream src = entry.Open())
                    using (FileStream dst = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] buf = new byte[65536];
                        int read;
                        while ((read = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            if (isCancelled != null && isCancelled()) throw new OperationCanceledException();
                            totalWritten += read;
                            if (totalWritten > maxTotalBytes)
                                throw new Exception("Güvenlik engeli: ZIP açılmış boyutu 4 GB sınırını aşıyor.");
                            dst.Write(buf, 0, read);
                        }
                    }
                    count++;
                }
            }
            return count;
        }
    }
}
