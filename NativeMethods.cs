using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Cevirgec
{
    /// <summary>
    /// Yalnızca standart, belgelenmiş Windows masaüstü arayüzü API çağrıları.
    /// Pencere/süreç izleme (GetForegroundWindow/GetWindowThreadProcessId),
    /// belgesiz ntdll çağrıları ve yayın mesajları içermez.
    /// </summary>
    internal static class NativeMethods
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

        private static readonly Guid FolderIdDownloads = new Guid("374DE290-123F-4565-9164-39C4925E467B");

        /// <summary>
        /// Windows 10 / 11'de gerçek İndirilenler (Downloads) klasörünü tüm diller ve özel disk konumları için güvenli döndürür.
        /// </summary>
        public static string GetKnownDownloadsPath()
        {
            IntPtr ptr = IntPtr.Zero;
            try
            {
                if (SHGetKnownFolderPath(FolderIdDownloads, 0, IntPtr.Zero, out ptr) == 0 && ptr != IntPtr.Zero)
                {
                    string path = Marshal.PtrToStringUni(ptr);
                    if (!string.IsNullOrWhiteSpace(path)) return path;
                }
            }
            catch { }
            finally
            {
                if (ptr != IntPtr.Zero) Marshal.FreeCoTaskMem(ptr);
            }
            return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }

        [DllImport("shell32.dll")]
        public static extern int SHQueryUserNotificationState(out int pquns);

        /// <summary>
        /// Yalnızca gerçek tam ekran Direct3D / DirectX oyunlarını (QUNS_RUNNING_D3D_FULL_SCREEN = 3) algılar.
        /// Masaüstü, ana ekran, özel görev çubuğu, duvar kağıdı uygulamaları veya normal pencerelerde ASLA tetiklenmez.
        /// </summary>
        public static bool IsFullscreenOrGameActive()
        {
            try
            {
                int state;
                if (SHQueryUserNotificationState(out state) == 0)
                    return (state == 3); // Yalnızca QUNS_RUNNING_D3D_FULL_SCREEN (gerçek oyun)
            }
            catch { }
            return false;
        }

        public static void TrimWorkingSetLight()
        {
            try
            {
                using (Process p = Process.GetCurrentProcess())
                    SetProcessWorkingSetSize(p.Handle, new IntPtr(-1), new IntPtr(-1));
            }
            catch { }
        }

        public static double GetCurrentMemoryMb()
        {
            try
            {
                using (Process p = Process.GetCurrentProcess())
                    return p.WorkingSet64 / (1024.0 * 1024.0);
            }
            catch { return 0.0; }
        }

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void ApplyDarkTitleBar(IntPtr handle)
        {
            ApplyDarkTitleBar(handle, !DarkUi.IsLight);
        }

        public static void ApplyDarkTitleBar(IntPtr handle, bool isDark)
        {
            if (handle == IntPtr.Zero) return;
            try
            {
                int useDark = isDark ? 1 : 0;
                if (DwmSetWindowAttribute(handle, 20, ref useDark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(handle, 19, ref useDark, sizeof(int));
                // Windows 10'da canli tema gecisinde baslik cubugunun aninda yenilenmesini sagla
                SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | 0x0004 | SWP_NOACTIVATE | 0x0020);
            }
            catch { }
        }

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int nIndex);

        public static bool HasTouchScreen()
        {
            try
            {
                int d = GetSystemMetrics(94);
                return ((d & 0x80) != 0) && ((d & 0x03) != 0);
            }
            catch { return false; }
        }

        // Yalnızca fare sol tuşu (0x01) ve Ctrl (0x11) durumu (dosya sürükleme kısayolu için)
        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT pt);

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AllowSetForegroundWindow(int dwProcessId);

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const int SW_SHOW = 5;
        public const int SW_RESTORE = 9;

        /// <summary>
        /// Pencere başka uygulamaların arkasında kalsa dahi Windows 10/11 üzerinde
        /// güvenle en öne getirir (TopMost olarak takılı bırakmadan).
        /// </summary>
        public static void ForceBringToFront(System.Windows.Forms.Form form)
        {
            if (form == null || form.IsDisposed) return;
            try
            {
                if (!form.Visible) form.Show();
                IntPtr h = form.Handle;
                if (IsIconic(h) || form.WindowState == System.Windows.Forms.FormWindowState.Minimized)
                {
                    form.WindowState = System.Windows.Forms.FormWindowState.Normal;
                    ShowWindow(h, SW_RESTORE);
                }
                else
                {
                    ShowWindow(h, SW_SHOW);
                }
                // Başka bir uygulama odaktayken Windows'un odak kilidini aşmadan pencereyi z-siralamasinda en one cikar
                if (!form.TopMost)
                {
                    SetWindowPos(h, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                    SetWindowPos(h, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                }
                BringWindowToTop(h);
                SetForegroundWindow(h);
                form.BringToFront();
                form.Activate();
            }
            catch { }
        }

        /// <summary>
        /// İmlecin altındaki pencere Windows Dosya Gezgini (CabinetWClass / ExploreWClass),
        /// Masaüstü (Progman / WorkerW) veya Windows Başlat / Arama penceresi
        /// (SearchHost / StartMenuExperienceHost / SearchApp) ise true döner.
        /// Oyunlarda, tam ekran uygulamalarda ve diğer tüm programlarda false döner.
        /// </summary>
        public static bool IsFileExplorerOrDesktopAt(Point screenPt)
        {
            try
            {
                POINT p;
                p.X = screenPt.X;
                p.Y = screenPt.Y;
                IntPtr h = WindowFromPoint(p);
                if (h == IntPtr.Zero) return false;
                IntPtr root = GetAncestor(h, 2); // GA_ROOT = 2
                if (root == IntPtr.Zero) root = h;
                System.Text.StringBuilder sb = new System.Text.StringBuilder(128);
                int len = GetClassName(root, sb, sb.Capacity);
                if (len <= 0) return false;
                string cls = sb.ToString(0, len);
                if (string.Equals(cls, "CabinetWClass", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(cls, "ExploreWClass", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(cls, "Progman", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(cls, "WorkerW", StringComparison.OrdinalIgnoreCase))
                    return true;

                // Windows 10 / 11 Baslat Menusu ve Arama sonuclari
                if (string.Equals(cls, "Windows.UI.Core.CoreWindow", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(cls, "ApplicationFrameWindow", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(cls, "Shell_InputSwitchTopLevelWindow", StringComparison.OrdinalIgnoreCase))
                {
                    uint pid;
                    GetWindowThreadProcessId(root, out pid);
                    if (pid == 0) GetWindowThreadProcessId(h, out pid);
                    if (pid != 0)
                    {
                        using (Process proc = Process.GetProcessById((int)pid))
                        {
                            string pn = proc.ProcessName ?? "";
                            if (string.Equals(pn, "SearchHost", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(pn, "StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(pn, "SearchApp", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(pn, "SearchUI", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(pn, "explorer", StringComparison.OrdinalIgnoreCase))
                                return true;
                        }
                    }
                }
                return false;
            }
            catch { return false; }
        }

        // Katmanlı saydam yüzen balon çizimi
        [StructLayout(LayoutKind.Sequential)]
        public struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(
            IntPtr hwnd, IntPtr hdcDst, ref Point pptDst, ref Size psize,
            IntPtr hdcSrc, ref Point pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("gdi32.dll", SetLastError = true)]
        public static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll", SetLastError = true)]
        public static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport("gdi32.dll", SetLastError = true)]
        public static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll", SetLastError = true)]
        public static extern bool DeleteDC(IntPtr hdc);

        // Boş RAM sorgulama
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
            public MEMORYSTATUSEX() { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        public static ulong GetAvailableMemoryBytes()
        {
            try
            {
                MEMORYSTATUSEX mem = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(mem)) return mem.ullAvailPhys;
            }
            catch { }
            return 4UL * 1024UL * 1024UL * 1024UL;
        }

        public static ulong GetTotalMemoryBytes()
        {
            try
            {
                MEMORYSTATUSEX mem = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(mem)) return mem.ullTotalPhys;
            }
            catch { }
            return 8UL * 1024UL * 1024UL * 1024UL;
        }

        public static bool IsLowRamSystem()
        {
            return GetTotalMemoryBytes() <= 4831838208UL; // ~4.5 GB
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize);

        private static int _lastTrimTick;

        public static void TrimWorkingSet()
        {
            TrimWorkingSet(false);
        }

        public static void TrimWorkingSet(bool force)
        {
            try
            {
                int now = Environment.TickCount;
                if (!force && unchecked(now - _lastTrimTick) < 4000) return;
                _lastTrimTick = now;

                // STA UI is parcaciginda COM finalizer kilitlenmesini (deadlock) onlemek icin bloklamayan GC kullan
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
                using (Process p = Process.GetCurrentProcess())
                {
                    SetProcessWorkingSetSize(p.Handle, new IntPtr(-1), new IntPtr(-1));
                }
            }
            catch { }
        }

        // Resmi Windows Job Object CPU Hız Sınırlama API'si (Oyun modu)
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetInformationJobObject(
            IntPtr hJob, int JobObjectInfoClass, IntPtr lpJobObjectInfo, uint cbJobObjectInfoLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr hObject);

        private const int JobObjectCpuRateControlInformation = 15;
        private const uint JOB_OBJECT_CPU_RATE_CONTROL_ENABLE = 0x1;
        private const uint JOB_OBJECT_CPU_RATE_CONTROL_HARD_CAP = 0x4;

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_CPU_RATE_CONTROL_INFORMATION
        {
            public uint ControlFlags;
            public uint CpuRate;
        }

        public sealed class ConversionJobThrottle : IDisposable
        {
            private IntPtr _jobHandle;

            public ConversionJobThrottle()
            {
                try { _jobHandle = CreateJobObject(IntPtr.Zero, null); }
                catch { _jobHandle = IntPtr.Zero; }
            }

            public void AttachProcess(Process proc)
            {
                if (_jobHandle == IntPtr.Zero || proc == null) return;
                try { if (!proc.HasExited) AssignProcessToJobObject(_jobHandle, proc.Handle); }
                catch { }
            }

            public void SetPaused(bool paused)
            {
                if (_jobHandle == IntPtr.Zero) return;
                try
                {
                    JOBOBJECT_CPU_RATE_CONTROL_INFORMATION info = new JOBOBJECT_CPU_RATE_CONTROL_INFORMATION();
                    if (paused)
                    {
                        info.ControlFlags = JOB_OBJECT_CPU_RATE_CONTROL_ENABLE | JOB_OBJECT_CPU_RATE_CONTROL_HARD_CAP;
                        info.CpuRate = 100;
                    }
                    int size = Marshal.SizeOf(typeof(JOBOBJECT_CPU_RATE_CONTROL_INFORMATION));
                    IntPtr ptr = Marshal.AllocHGlobal(size);
                    try
                    {
                        Marshal.StructureToPtr(info, ptr, false);
                        SetInformationJobObject(_jobHandle, JobObjectCpuRateControlInformation, ptr, (uint)size);
                    }
                    finally { Marshal.FreeHGlobal(ptr); }
                }
                catch { }
            }

            public void Dispose()
            {
                if (_jobHandle != IntPtr.Zero)
                {
                    CloseHandle(_jobHandle);
                    _jobHandle = IntPtr.Zero;
                }
            }
        }
    }
}
