using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Cevirgec
{
    internal static class Program
    {
        private static Mutex _singleMutex;
        private static bool _errorShown;

        [STAThread]
        private static int Main(string[] args)
        {
            AppTools.EnableSecureTls();

            // Office ayrı süreç işçi modu: Cevirgec.exe -ofis <kaynak> <cikti> <uzanti> <izDosyasi>
            if (args != null && args.Length >= 5 && string.Equals(args[0], "-ofis", StringComparison.OrdinalIgnoreCase))
            {
                if (!File.Exists(args[1])) return 1;
                return ConversionEngine.RunOfficeWorker(args[1], args[2], args[3], args[4]);
            }
            // PPTX birleştirme ayrı süreç işçi modu: Cevirgec.exe -birles-pptx <specJson> <cikti> <izDosyasi>
            if (args != null && args.Length >= 4 && string.Equals(args[0], "-birles-pptx", StringComparison.OrdinalIgnoreCase))
            {
                if (!File.Exists(args[1])) return 1;
                return ConversionEngine.RunPptxMergeWorker(args[1], args[2], args[3]);
            }
            // Word birleştirme ayrı süreç işçi modu: Cevirgec.exe -birles-word <specJson> <cikti> <izDosyasi>
            if (args != null && args.Length >= 4 && string.Equals(args[0], "-birles-word", StringComparison.OrdinalIgnoreCase))
            {
                if (!File.Exists(args[1])) return 1;
                return ConversionEngine.RunWordMergeWorker(args[1], args[2], args[3]);
            }
            // PPTX slayt küçük resim ön izleme işçisi: Cevirgec.exe -pptx-oniz <kaynak> <ciktiKlasoru> <genislik>
            if (args != null && args.Length >= 4 && string.Equals(args[0], "-pptx-oniz", StringComparison.OrdinalIgnoreCase))
            {
                if (!File.Exists(args[1])) return 1;
                int w = 480;
                int.TryParse(args[3], out w);
                return ConversionEngine.RunPptxPreviewWorker(args[1], args[2], w > 0 ? w : 480);
            }

            bool startHidden = false;
            List<string> incomingFiles = new List<string>();
            if (args != null)
            {
                foreach (string a in args)
                {
                    if (string.Equals(a, "-arkaplan", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a, "--arka-plan", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a, "/arkaplan", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a, "--background", StringComparison.OrdinalIgnoreCase))
                        startHidden = true;
                    else if (!string.IsNullOrWhiteSpace(a)) incomingFiles.Add(a);
                }
            }

            bool isFirst;
            const string singleMutexName = @"Local\CevirgecTekKopya";
            const string queueLockName = @"Local\CevirgecQueueLock";
            _singleMutex = new Mutex(true, singleMutexName, out isFirst);
            if (!isFirst)
            {
                if (!startHidden)
                {
                    try { NativeMethods.AllowSetForegroundWindow(-1); } catch { }
                    Mutex qLock = null;
                    bool acquired = false;
                    try
                    {
                        qLock = new Mutex(false, queueLockName);
                        try { acquired = qLock.WaitOne(2000); }
                        catch (AbandonedMutexException) { acquired = true; }

                        Directory.CreateDirectory(AppSettings.AppDataDir);
                        List<string> lines = new List<string>();
                        foreach (string f in incomingFiles)
                        {
                            if (!string.IsNullOrWhiteSpace(f) && f.Length <= 1024 && f.IndexOf('\0') < 0)
                                lines.Add(f);
                        }
                        lines.Add("");
                        File.AppendAllLines(AppSettings.QueuePath, lines, Encoding.UTF8);
                    }
                    catch { }
                    finally
                    {
                        if (acquired && qLock != null) try { qLock.ReleaseMutex(); } catch { }
                        if (qLock != null) try { qLock.Dispose(); } catch { }
                    }
                }
                return 0;
            }

            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try { NativeMethods.SetCurrentProcessExplicitAppUserModelID("C.Cevirgec"); } catch { }

                AppSettings bootSettings = AppSettings.Load();
                DarkUi.ApplyThemeFromSettings(bootSettings);
                L.SetLanguage(bootSettings.dil);

                AppTools.Discover();
                if (string.IsNullOrEmpty(AppTools.Magick))
                {
                    DarkUi.ShowMessage(
                        L.T(
                            "ImageMagick bulunamadı.\n\nWindows 10 ve Windows 11 sistemlerde gerekli araçları tek tıkla kurmak için klasördeki 'Araclari-Kur.cmd' dosyasını çalıştırın.",
                            "ImageMagick was not found.\n\nRun 'Araclari-Kur.cmd' in the application folder to install required tools on Windows 10 / 11."),
                        "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return 0;
                }

                MainForm mainForm = new MainForm(incomingFiles.ToArray(), startHidden);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
                {
                    HandleFatalError(e.Exception, mainForm);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
                {
                    Exception ex = e.ExceptionObject as Exception;
                    if (ex != null) HandleFatalError(ex, mainForm);
                };

                Application.Run(new ApplicationContext());
                return 0;
            }
            finally
            {
                try { _singleMutex.ReleaseMutex(); } catch { }
                _singleMutex.Dispose();
            }
        }

        public static void HandleFatalError(Exception ex, MainForm form)
        {
            try
            {
                Directory.CreateDirectory(AppSettings.AppDataDir);
                string logFile = Path.Combine(AppSettings.AppDataDir, "hata.log");
                File.AppendAllText(logFile, string.Format("{0:yyyy-MM-dd HH:mm:ss} {1}\r\n", DateTime.Now, ex), Encoding.UTF8);
                if (form != null)
                {
                    try { form.SaveSettings(); } catch { }
                }
                if (!_errorShown)
                {
                    _errorShown = true;
                    DarkUi.ShowMessage(
                        L.T("Beklenmeyen bir hata oluştu (hata.log dosyasına kaydedildi):\n\n", "An unexpected error occurred (saved to hata.log):\n\n") + ex.Message,
                        "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            catch { }
        }
    }
}
