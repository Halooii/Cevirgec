using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Cevirgec
{
    internal sealed class WebDropInfo
    {
        public string Name;
        public string Ext;
        public string Src;
        public string Url;
        public byte[] Bytes;
    }

    /// <summary>
    /// Katmanlı (saydam) yüzen dönüştürme balonu.
    /// Ctrl + Sol Tık + Sürükleme yalnızca gerçek bir desteklenen dosya sürüklendiğinde açılır;
    /// tam ekranda ve oyunlarda kendini otomatik durdurur, boş ekranda ve ana ekranda açılmaz.
    /// </summary>
    internal sealed class BalloonForm : Form
    {
        private readonly MainForm _owner;
        private readonly AppSettings _settings;
        private Image _logoImg;
        private bool _hasCustomLogo;
        private List<byte[]> _videoFrames;
        private List<string> _videoFramePaths;
        private int _videoFrameIdx;
        private Bitmap _currentVideoFrameBmp;
        private readonly Timer _videoTimer;
        private bool _loadingVideo;
        private Bitmap _themedLogoCache;
        private string _themedLogoKey = "";
        private Bitmap _layeredBuf;
        private Bitmap _frameOverlayCache;
        private string _frameOverlayKey = "";
        private Bitmap _wheelRingCache;
        private string _wheelRingKey = "";
        private Bitmap _hubFrameCache;
        private string _hubFrameKey = "";
        private Bitmap _probeBuf;
        private int _lastVideoFrameTick;
        private WheelTheme _theme;
        private readonly Timer _watchTimer;
        private ContextMenuStrip _wheelMenu;

        private string[] _options = new string[0];
        private int _hoverSlice = -1;
        private Point? _dragStart;
        private bool _didDragMove;
        private readonly Font _wheelSliceFont = new Font("Segoe UI Semibold", 9.4f);
        private readonly Font _wheelBigFont = new Font("Segoe UI Semibold", 11.5f);

        private bool _shortcutActive;
        private bool _probing;
        private int _probeTicks;
        private bool _rejected;
        private Point? _mouseDownPos;
        private bool _startedInExplorer;
        private int _releaseTicks;
        private int _wheelOpenedTick;
        private int _wheelReleaseTicks;
        private int _wheelOutsideTicks;
        private bool _hiddenForFullscreen;
        private bool _gamePaused;

        public int CenterX;
        public int CenterY;
        public double OpacityLevel = 1.0;

        public event Action VideoFrameAdvanced;

        public WheelTheme CurrentTheme { get { return _theme; } }
        public Image CurrentLogo { get { return (HasVideoLogo && _currentVideoFrameBmp != null) ? (Image)_currentVideoFrameBmp : _logoImg; } }
        private int VideoFrameCount
        {
            get
            {
                if (_videoFrames != null && _videoFrames.Count > 1) return _videoFrames.Count;
                if (_videoFramePaths != null && _videoFramePaths.Count > 1) return _videoFramePaths.Count;
                return 0;
            }
        }
        public bool HasVideoLogo { get { return VideoFrameCount > 1; } }

        public Image GetRenderLogo()
        {
            Image baseImg = CurrentLogo;
            if (baseImg == null) return null;
            WheelTheme th = _theme ?? WheelTheme.CreateDefault();
            int harmony = _settings != null ? _settings.carkLogoUyum : 0;
            int shapeId = _settings != null ? _settings.carkSekil : 1;
            bool isDefault = !HasCustomLogo;
            bool manualTheme = _settings != null && _settings.carkTemaMod != 0;

            // Video logosunda sifir takilma ve dusuk RAM icin kareyi dogrudan ciz (LockBits dongusu calistirma)
            if (HasVideoLogo)
                return baseImg;

            string key = string.Format("{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}|{8}",
                baseImg.GetHashCode(), isDefault, harmony, manualTheme, shapeId,
                th.CenterBg.ToArgb(), th.RingStart.ToArgb(), th.RingEnd.ToArgb(), th.SurfaceBg.ToArgb());
            if (_themedLogoCache != null && _themedLogoKey == key)
            {
                try { if (_themedLogoCache.Width > 0 && _themedLogoCache.Height > 0) return _themedLogoCache; }
                catch { InvalidateThemedLogo(); }
            }

            try
            {
                Bitmap next = WheelTheme.BuildThemedLogo(baseImg, th, harmony, isDefault, manualTheme, shapeId);
                if (next != null)
                {
                    int nw = next.Width; // Dispose kontrolu
                    if (nw > 0)
                    {
                        Bitmap old = _themedLogoCache;
                        _themedLogoCache = next;
                        _themedLogoKey = key;
                        if (old != null) old.Dispose();
                        return _themedLogoCache;
                    }
                    next.Dispose();
                }
            }
            catch { }
            return baseImg;
        }

        private void InvalidateThemedLogo()
        {
            _themedLogoKey = "";
            if (_themedLogoCache != null)
            {
                _themedLogoCache.Dispose();
                _themedLogoCache = null;
            }
            _frameOverlayKey = "";
            if (_frameOverlayCache != null)
            {
                _frameOverlayCache.Dispose();
                _frameOverlayCache = null;
            }
            _wheelRingKey = "";
            if (_wheelRingCache != null)
            {
                _wheelRingCache.Dispose();
                _wheelRingCache = null;
            }
            _hubFrameKey = "";
            if (_hubFrameCache != null)
            {
                _hubFrameCache.Dispose();
                _hubFrameCache = null;
            }
        }

        public bool HasCustomLogo
        {
            get { return _hasCustomLogo; }
        }

        public double LogoScale
        {
            get
            {
                int pct = _settings != null ? _settings.carkLogoBoyut : 100;
                if (pct < 45) pct = 45;
                if (pct > 180) pct = 180;
                return pct / 100.0;
            }
        }

        public int CollapsedDiameter
        {
            get
            {
                int raw = (_settings != null && _settings.carkBoyutPx >= 36)
                    ? _settings.carkBoyutPx
                    : (int)Math.Round(80.0 * LogoScale);
                if (raw < 36) raw = 36;
                if (raw > 280) raw = 280;
                try
                {
                    Rectangle area = Screen.FromPoint(new Point(CenterX, CenterY)).WorkingArea;
                    int maxAllowed = Math.Max(36, Math.Min(area.Width, area.Height) - 16);
                    if (raw > maxAllowed) raw = maxAllowed;
                }
                catch { }
                return raw;
            }
        }

        public int WheelHubDiameter
        {
            get
            {
                int raw = (_settings != null && _settings.carkSimgeBoyutPx >= 36)
                    ? _settings.carkSimgeBoyutPx
                    : CollapsedDiameter;
                if (raw < 36) raw = 36;
                if (raw > 280) raw = 280;
                try
                {
                    Rectangle area = Screen.FromPoint(new Point(CenterX, CenterY)).WorkingArea;
                    if (area.Width >= 200 && area.Height >= 200)
                    {
                        int maxHub = Math.Max(36, Math.Min(area.Width, area.Height) - 180);
                        if (raw > maxHub) raw = maxHub;
                    }
                }
                catch { }
                return raw;
            }
        }

        public int WheelOuterDiameter
        {
            get
            {
                int hub = WheelHubDiameter;
                int outer = Math.Max(320, hub + 204);
                try
                {
                    Rectangle area = Screen.FromPoint(new Point(CenterX, CenterY)).WorkingArea;
                    if (area.Width >= 120 && area.Height >= 120)
                    {
                        int maxOuter = Math.Max(240, Math.Min(area.Width, area.Height) - 16);
                        if (outer > maxOuter) outer = maxOuter;
                    }
                }
                catch { }
                return outer;
            }
        }

        public BalloonForm(MainForm owner, AppSettings settings)
        {
            _owner = owner;
            _settings = settings;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AllowDrop = true;
            BackColor = Color.FromArgb(14, 18, 30);

            _theme = WheelTheme.CreateDefault();
            _videoTimer = new Timer();
            _videoTimer.Interval = 100; // 10 FPS: akici 15 sn dongu, dusuk CPU/GPU
            _videoTimer.Tick += VideoTimer_Tick;

            LoadInitialWheelLogo();

            Rectangle screen = Screen.PrimaryScreen.WorkingArea;
            CenterX = settings.balonX.HasValue ? settings.balonX.Value : screen.Right - 60;
            CenterY = settings.balonY.HasValue ? settings.balonY.Value : screen.Bottom - 60;
            EnsureOnVisibleScreen();
            OpacityLevel = (settings.saydam >= 0.3 && settings.saydam <= 1.0) ? settings.saydam : 1.0;

            BuildContextMenu();
            WireEvents();

            _watchTimer = new Timer();
            _watchTimer.Interval = 150;
            _watchTimer.Tick += WatchTimer_Tick;
            _watchTimer.Start();
        }

        private void EnsureOnVisibleScreen()
        {
            try
            {
                bool onAnyScreen = false;
                foreach (Screen sc in Screen.AllScreens)
                {
                    if (sc.WorkingArea.Contains(CenterX, CenterY))
                    {
                        onAnyScreen = true;
                        break;
                    }
                }
                if (!onAnyScreen)
                {
                    Rectangle prim = Screen.PrimaryScreen.WorkingArea;
                    CenterX = prim.Right - 68;
                    CenterY = prim.Bottom - 68;
                }
            }
            catch { }
        }

        public void RecenterOnPrimaryScreen()
        {
            Rectangle prim = Screen.PrimaryScreen.WorkingArea;
            CenterX = prim.Right - 72;
            CenterY = prim.Bottom - 72;
            if (_settings != null)
            {
                _settings.balonX = CenterX;
                _settings.balonY = CenterY;
                _settings.Save();
            }
            if (!Visible && _owner != null && _owner.IsBalloonChecked) Show();
            Collapse();
        }

        private MenuThemeColors GetWheelMenuPalette()
        {
            int mod = _settings != null ? _settings.carkTemaMod : 0;
            return DarkUi.GetWheelMenuColors(_theme, mod);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible && AppSettings.LowRamModeEnabled)
                ReleaseOffscreenBuffers();
            UpdateVideoTimerState();
        }

        private void ReleaseOffscreenBuffers()
        {
            InvalidateThemedLogo();
            if (_layeredBuf != null)
            {
                _layeredBuf.Dispose();
                _layeredBuf = null;
            }
            if (_wheelRingCache != null)
            {
                _wheelRingCache.Dispose();
                _wheelRingCache = null;
                _wheelRingKey = "";
            }
            if (_hubFrameCache != null)
            {
                _hubFrameCache.Dispose();
                _hubFrameCache = null;
                _hubFrameKey = "";
            }
            if (_probeBuf != null)
            {
                _probeBuf.Dispose();
                _probeBuf = null;
            }
            if (_currentVideoFrameBmp != null)
            {
                _currentVideoFrameBmp.Dispose();
                _currentVideoFrameBmp = null;
            }
        }

        public void ApplyRamSaverMode(bool enabled)
        {
            if (IsDisposed) return;
            if (_videoTimer != null)
                _videoTimer.Interval = enabled ? 250 : 100;

            if (enabled)
            {
                // RAM tasarruf modunda video karelerini RAM'de tutmak yerine diskten anlik oku (~0 MB heap)
                if (_videoFrames != null && _videoFrames.Count > 1)
                {
                    if (_videoFramePaths == null || _videoFramePaths.Count <= 1)
                        _videoFramePaths = WheelTheme.LoadCachedWheelVideoPaths();
                    if (_videoFramePaths != null && _videoFramePaths.Count > 1)
                        _videoFrames = null;
                }
                if (!Visible) ReleaseOffscreenBuffers();
            }
            else
            {
                if (_videoFrames == null && _videoFramePaths != null && _videoFramePaths.Count > 1)
                {
                    List<byte[]> loaded = WheelTheme.LoadCachedWheelVideoFrames();
                    if (loaded != null && loaded.Count > 1) _videoFrames = loaded;
                }
            }
            UpdateVideoTimerState();
        }

        private void UpdateVideoTimerState()
        {
            if (_videoTimer == null || IsDisposed) return;
            _videoTimer.Interval = AppSettings.LowRamModeEnabled ? 250 : 100;
            bool shouldRun = HasVideoLogo && !_gamePaused && !_hiddenForFullscreen && (Visible || VideoFrameAdvanced != null);
            if (shouldRun)
            {
                if (!_videoTimer.Enabled) _videoTimer.Start();
            }
            else
            {
                if (_videoTimer.Enabled) _videoTimer.Stop();
            }
        }

        private void VideoTimer_Tick(object sender, EventArgs e)
        {
            int count = VideoFrameCount;
            if (count <= 1 || _gamePaused || _hiddenForFullscreen)
            {
                if (_videoTimer != null) _videoTimer.Stop();
                return;
            }
            if (!Visible && VideoFrameAdvanced == null)
            {
                if (_videoTimer != null) _videoTimer.Stop();
                return;
            }
            // Yalnizca kapali balonu suruklerken, gizli probe alanindayken veya sag-tik menusu acikken duraklat
            // Acik carkta (_options.Length > 0) ortadaki video KESINTISIZ oynamaya devam eder!
            bool reallyDragging = _dragStart.HasValue && (Control.MouseButtons & MouseButtons.Left) != 0;
            if (!reallyDragging && _dragStart.HasValue) _dragStart = null;
            if (reallyDragging || _probing || (_wheelMenu != null && _wheelMenu.Visible)) return;

            AdvanceVideoFrame(true);
        }

        private void AdvanceVideoFrameIfDue()
        {
            if (!HasVideoLogo || _gamePaused || _hiddenForFullscreen || _probing) return;
            int minMs = AppSettings.LowRamModeEnabled ? 230 : 90;
            if (unchecked(Environment.TickCount - _lastVideoFrameTick) >= minMs)
            {
                AdvanceVideoFrame(true);
            }
        }

        private void AdvanceVideoFrame(bool allowRedraw)
        {
            int count = VideoFrameCount;
            if (count <= 1) return;
            try
            {
                _lastVideoFrameTick = Environment.TickCount;
                // RAM tasarruf modunda 250ms aralikta 2 kare atlayarak 15 sn gercek sureyi koru (%60 daha az CPU/GDI)
                int step = AppSettings.LowRamModeEnabled ? 2 : 1;
                _videoFrameIdx = (_videoFrameIdx + step) % count;

                byte[] jpg = null;
                if (_videoFrames != null && _videoFrameIdx < _videoFrames.Count)
                {
                    jpg = _videoFrames[_videoFrameIdx];
                }
                else if (_videoFramePaths != null && _videoFrameIdx < _videoFramePaths.Count)
                {
                    string fp = _videoFramePaths[_videoFrameIdx];
                    if (File.Exists(fp)) jpg = File.ReadAllBytes(fp);
                }
                if (jpg == null || jpg.Length == 0) return;

                using (MemoryStream ms = new MemoryStream(jpg, false))
                using (Image tmp = Image.FromStream(ms, false, false))
                {
                    // Tek bir hedef Bitmap tamponunu yeniden kullan -> saniyede 10 Bitmap tahsis/dispose sifirlanir!
                    if (_currentVideoFrameBmp == null || _currentVideoFrameBmp.Width != tmp.Width || _currentVideoFrameBmp.Height != tmp.Height)
                    {
                        Bitmap old = _currentVideoFrameBmp;
                        _currentVideoFrameBmp = new Bitmap(tmp.Width, tmp.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                        if (old != null) old.Dispose();
                    }
                    using (Graphics fg = Graphics.FromImage(_currentVideoFrameBmp))
                    {
                        fg.CompositingMode = CompositingMode.SourceCopy;
                        fg.DrawImageUnscaled(tmp, 0, 0);
                    }
                }

                if (allowRedraw && Visible) Redraw();
                Action cb = VideoFrameAdvanced;
                if (cb != null) cb();
            }
            catch { }
        }

        public void RefreshVideoPreviewSubscription()
        {
            UpdateVideoTimerState();
        }

        public void SetGamePaused(bool paused)
        {
            if (_gamePaused == paused) return;
            _gamePaused = paused;
            if (paused)
            {
                if (_shortcutActive) CancelShortcut();
                _mouseDownPos = null;
                if (Visible) { _hiddenForFullscreen = true; Hide(); }
                if (_videoTimer != null) _videoTimer.Stop();
                if (_watchTimer != null) _watchTimer.Interval = 1000;
                if (_currentVideoFrameBmp != null)
                {
                    _currentVideoFrameBmp.Dispose();
                    _currentVideoFrameBmp = null;
                }
            }
            else
            {
                if (_watchTimer != null) _watchTimer.Interval = 100;
                if (_hiddenForFullscreen)
                {
                    _hiddenForFullscreen = false;
                    if (_owner != null && !_owner.IsDisposed && _owner.IsBalloonChecked) { Show(); Collapse(); }
                }
                UpdateVideoTimerState();
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x80; // WS_EX_LAYERED | WS_EX_TOOLWINDOW
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        public void RenderLayered(Bitmap bmp, double opacity)
        {
            RenderLayeredAt(bmp, Left, Top, opacity);
        }

        private void RenderLayeredAt(Bitmap bmp, int x, int y, double opacity)
        {
            if (IsDisposed || !IsHandleCreated || bmp == null || bmp.Width <= 0 || bmp.Height <= 0) return;
            IntPtr dc = NativeMethods.CreateCompatibleDC(IntPtr.Zero);
            IntPtr hBmp = IntPtr.Zero;
            IntPtr oldObj = IntPtr.Zero;
            try
            {
                hBmp = bmp.GetHbitmap(Color.FromArgb(0));
                oldObj = NativeMethods.SelectObject(dc, hBmp);
                Point pos = new Point(x, y);
                Point srcPt = Point.Empty;
                Size size = bmp.Size;
                NativeMethods.BLENDFUNCTION blend = new NativeMethods.BLENDFUNCTION();
                blend.BlendOp = 0;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = (byte)Math.Max(1, Math.Min(255, (int)(opacity * 255.0)));
                blend.AlphaFormat = 1; // AC_SRC_ALPHA
                NativeMethods.UpdateLayeredWindow(Handle, IntPtr.Zero, ref pos, ref size, dc, ref srcPt, 0, ref blend, 2);
            }
            catch { }
            finally
            {
                if (oldObj != IntPtr.Zero) NativeMethods.SelectObject(dc, oldObj);
                if (hBmp != IntPtr.Zero) NativeMethods.DeleteObject(hBmp);
                if (dc != IntPtr.Zero) NativeMethods.DeleteDC(dc);
            }
        }

        private void LoadInitialWheelLogo()
        {
            try
            {
                if (_settings != null && _settings.carkLogoVideo)
                {
                    List<string> paths = WheelTheme.LoadCachedWheelVideoPaths();
                    if (paths != null && paths.Count > 1)
                    {
                        _videoFramePaths = paths;
                        if (!AppSettings.LowRamModeEnabled)
                            _videoFrames = WheelTheme.LoadCachedWheelVideoFrames();
                        else
                            _videoFrames = null;
                        _videoFrameIdx = 0;
                        byte[] firstBytes = (_videoFrames != null && _videoFrames.Count > 0)
                            ? _videoFrames[0] : File.ReadAllBytes(paths[0]);
                        using (MemoryStream ms = new MemoryStream(firstBytes, false))
                        using (Image tmp = Image.FromStream(ms, false, false))
                        {
                            _logoImg = new Bitmap(tmp);
                            _currentVideoFrameBmp = new Bitmap(tmp);
                        }
                        _hasCustomLogo = true;
                        ApplyWheelThemeOnly();
                        UpdateVideoTimerState();
                        return;
                    }
                    _settings.carkLogoVideo = false;
                }

                string custom = _settings != null ? _settings.carkLogo : "";
                if (!string.IsNullOrEmpty(custom) && File.Exists(custom))
                {
                    _logoImg = AppTools.LoadBitmapNoLock(custom);
                    _hasCustomLogo = true;
                    ApplyWheelThemeOnly();
                    return;
                }
                string cached = WheelTheme.CustomWheelLogoPath;
                if (!string.IsNullOrEmpty(custom) && File.Exists(cached))
                {
                    _logoImg = AppTools.LoadBitmapNoLock(cached);
                    _hasCustomLogo = true;
                    ApplyWheelThemeOnly();
                    return;
                }
            }
            catch { }
            _logoImg = AppTools.LoadAssetBitmap("balon.png");
            _hasCustomLogo = false;
            ApplyWheelThemeOnly();
        }

        public void ApplyWheelThemeOnly()
        {
            int mod = _settings != null ? _settings.carkTemaMod : 1;
            if (mod == 1)
            {
                _theme = WheelTheme.FromAppTheme(DarkUi.Current);
            }
            else if (mod == 2 && _settings != null)
            {
                Color bg = DarkUi.ParseHexColor(_settings.carkBgRenk, Color.FromArgb(16, 22, 36));
                Color r1 = DarkUi.ParseHexColor(_settings.carkVurgu1, Color.FromArgb(196, 249, 120));
                Color r2 = DarkUi.ParseHexColor(_settings.carkVurgu2, Color.FromArgb(45, 196, 180));
                _theme = WheelTheme.FromCustomColors(bg, r1, r2);
            }
            else
            {
                // Mod 0: Ozel logo varsa onun baskin renklerinden al; varsayilan logoda uygulama temasiyla uyumlu ol
                if (HasCustomLogo && _logoImg != null)
                    _theme = WheelTheme.FromImage(_logoImg);
                else
                    _theme = WheelTheme.FromAppTheme(DarkUi.Current);
            }
        }

        public void ApplyLanguage()
        {
            if (IsDisposed) return;
            if (_wheelMenu != null)
            {
                L.ApplyToMenu(_wheelMenu);
                DarkUi.RefreshMenuStyle(_wheelMenu, GetWheelMenuPalette);
            }
            _wheelRingKey = "";
            if (_wheelRingCache != null) { _wheelRingCache.Dispose(); _wheelRingCache = null; }
            _hubFrameKey = "";
            if (_hubFrameCache != null) { _hubFrameCache.Dispose(); _hubFrameCache = null; }
            _frameOverlayKey = "";
            if (_frameOverlayCache != null) { _frameOverlayCache.Dispose(); _frameOverlayCache = null; }
            if (Visible) Redraw();
        }

        public void ApplyThemeAndSettings()
        {
            if (_settings != null)
                OpacityLevel = (_settings.saydam >= 0.3 && _settings.saydam <= 1.0) ? _settings.saydam : 1.0;
            ApplyWheelThemeOnly();
            InvalidateThemedLogo();
            if (_wheelMenu != null && !_wheelMenu.IsDisposed)
                DarkUi.RefreshMenuStyle(_wheelMenu, GetWheelMenuPalette);
            if (_options.Length == 0 && !_probing)
                SetSizeAndCenter(CollapsedDiameter, CenterX, CenterY);
            else if (_options.Length > 0)
                SetSizeAndCenter(WheelOuterDiameter, CenterX, CenterY);
            else
                Redraw();
        }

        private void StopAndClearVideoLogo()
        {
            if (_videoTimer != null) _videoTimer.Stop();
            _videoFrames = null;
            _videoFramePaths = null;
            _videoFrameIdx = 0;
            if (_currentVideoFrameBmp != null)
            {
                _currentVideoFrameBmp.Dispose();
                _currentVideoFrameBmp = null;
            }
        }

        public void SetCustomLogo(string sourcePath)
        {
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath)) return;
            string ext = (Path.GetExtension(sourcePath) ?? "").ToLowerInvariant();
            if (WheelTheme.IsWheelVideoExt(ext))
            {
                SetCustomVideoLogoAsync(sourcePath, null);
                return;
            }

            StopAndClearVideoLogo();
            WheelTheme.ClearWheelVideoCache();
            Bitmap newBmp = WheelTheme.SaveNormalizedWheelLogo(sourcePath);
            Image old = _logoImg;
            _logoImg = newBmp;
            _hasCustomLogo = true;
            if (old != null) old.Dispose();
            if (_settings != null)
            {
                _settings.carkLogo = WheelTheme.CustomWheelLogoPath;
                _settings.carkLogoVideo = false;
                _settings.carkTemaMod = 0;  // Yeni resim yuklendiginde cark temasi otomatik resimle uyumlu olsun
                _settings.carkLogoUyum = 0; // Yuklenen resim ilk anda kendi net renkleriyle gorunsun
                _settings.Save();
            }
            InvalidateThemedLogo();
            ApplyWheelThemeOnly();
            Redraw();
        }

        public void SetCustomVideoLogoAsync(string sourceVideoPath, Action<bool, string> onDone)
        {
            if (_loadingVideo)
            {
                if (onDone != null) onDone(false, "Başka bir video zaten hazırlanıyor.");
                return;
            }
            if (string.IsNullOrEmpty(sourceVideoPath) || !File.Exists(sourceVideoPath))
            {
                if (onDone != null) onDone(false, "Seçilen video dosyası bulunamadı.");
                return;
            }
            _loadingVideo = true;
            System.Threading.Tasks.Task.Run(delegate
            {
                Bitmap first = null;
                List<byte[]> frames = null;
                string errMsg = null;
                try
                {
                    frames = WheelTheme.SaveNormalizedWheelVideo(sourceVideoPath, out first);
                }
                catch (Exception ex)
                {
                    errMsg = ex.Message;
                }

                Action finish = delegate
                {
                    _loadingVideo = false;
                    if (IsDisposed)
                    {
                        if (first != null) first.Dispose();
                        return;
                    }
                    if (!string.IsNullOrEmpty(errMsg) || frames == null || frames.Count == 0 || first == null)
                    {
                        if (first != null) first.Dispose();
                        if (onDone != null) onDone(false, errMsg ?? "Video logosu hazırlanamadı.");
                        else DarkUi.ShowMessage("Video logosu hazırlanamadı:\n" + (errMsg ?? ""), "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    StopAndClearVideoLogo();
                    Image old = _logoImg;
                    _logoImg = first;
                    _currentVideoFrameBmp = new Bitmap(first);
                    _videoFramePaths = WheelTheme.LoadCachedWheelVideoPaths();
                    _videoFrames = AppSettings.LowRamModeEnabled ? null : frames;
                    _videoFrameIdx = 0;
                    _hasCustomLogo = true;
                    if (old != null) old.Dispose();

                    if (_settings != null)
                    {
                        _settings.carkLogo = WheelTheme.CustomWheelLogoPath;
                        _settings.carkLogoVideo = true;
                        _settings.carkTemaMod = 0;
                        _settings.carkLogoUyum = 0;
                        _settings.Save();
                    }
                    InvalidateThemedLogo();
                    ApplyWheelThemeOnly();
                    // Kullanici yeni video logo sectiginde balon gizliyse otomatik goster ki hemen oynadigini gorsun
                    if (_owner != null && !_owner.IsBalloonChecked)
                        _owner.SetBalloonChecked(true);
                    else if (Visible)
                        Redraw();
                    UpdateVideoTimerState();
                    NativeMethods.TrimWorkingSet();
                    if (onDone != null) onDone(true, string.Format("15 sn video döngüsü hazır ({0} kare).", frames.Count));
                };

                try
                {
                    if (!IsDisposed && IsHandleCreated) BeginInvoke(finish);
                    else if (_owner != null && !_owner.IsDisposed && _owner.IsHandleCreated) _owner.BeginInvoke(finish);
                    else finish();
                }
                catch { _loadingVideo = false; if (first != null) first.Dispose(); }
            });
        }

        public bool IsFrameVisible
        {
            get { return _settings == null || (_settings.carkCerceveAcik && _settings.carkCerceveStil != 5); }
        }

        public bool ShouldDrawExactOriginalLogo()
        {
            if (HasCustomLogo || _logoImg == null || _settings == null) return false;
            if (!IsFrameVisible) return false;                   // Cerceve kapatildiysa orijinal gomulu cerceveyi cizme!
            if (_settings.carkSekil != 1) return false;          // Yalnizca orijinal Kare sekli
            if (_settings.carkCerceveStil != 0) return false;    // Yalnizca varsayilan bevel/gecisli cerceve
            if (_settings.carkCerceveKalinlik != 3) return false; // Kalinlik degistirildiyse canli cerceveyi ciz
            if (!string.IsNullOrWhiteSpace(_settings.carkCerceveRenk)) return false;
            if (_settings.carkLogoUyum != 0 && _settings.carkLogoUyum != 3) return false;
            WheelTheme th = _theme ?? WheelTheme.CreateDefault();
            if (th.IsCustom) return false;
            if (DarkUi.IsLight && _settings.carkTemaMod != 2) return false;
            bool isDefaultColors =
                Math.Abs(th.RingStart.R - 196) <= 10 && Math.Abs(th.RingStart.G - 249) <= 10 &&
                Math.Abs(th.RingEnd.R - 45) <= 10 && Math.Abs(th.RingEnd.G - 196) <= 10 &&
                th.CenterBg.R < 30 && th.CenterBg.G < 34 && th.CenterBg.B < 52;
            return isDefaultColors;
        }

        public void ResetDefaultLogo()
        {
            StopAndClearVideoLogo();
            WheelTheme.ClearWheelVideoCache();
            Image old = _logoImg;
            _logoImg = AppTools.LoadAssetBitmap("balon.png");
            _hasCustomLogo = false;
            if (old != null) old.Dispose();
            try
            {
                string cached = WheelTheme.CustomWheelLogoPath;
                if (File.Exists(cached)) File.Delete(cached);
            }
            catch { }
            if (_settings != null)
            {
                _settings.carkLogo = "";
                _settings.carkLogoVideo = false;
                _settings.carkSekil = 1;           // Orijinal logo sekli: Kare (yumusatmalı)
                _settings.carkCerceveAcik = true;  // Cerceve acik
                _settings.carkCerceveStil = 0;     // Orijinal egimli cam cerceve
                _settings.carkCerceveKalinlik = 3; // Varsayilan kalinlik
                _settings.carkCerceveRenk = "";    // Tema rengi
                _settings.carkLogoUyum = 0;        // Otomatik
                _settings.carkTemaMod = 1;         // Uygulama temasiyla uyumlu
                _settings.carkBgRenk = "#101624";
                _settings.carkVurgu1 = "#C4F978";
                _settings.carkVurgu2 = "#2DC4B4";
                _settings.Save();
            }
            InvalidateThemedLogo();
            ApplyWheelThemeOnly();
            Redraw();
        }

        public void PickCustomLogoDialog()
        {
            using (OpenFileDialog d = new OpenFileDialog
            {
                Title = "Yüzen çark logosunu seçin (Resim veya 15 sn Video Döngüsü)",
                Filter = "Görsel ve Videolar (15 sn Döngü)|*.png;*.jpg;*.jpeg;*.jfif;*.webp;*.bmp;*.gif;*.tif;*.tiff;*.ico;*.heic;*.heif;*.avif;*.svg;*.mp4;*.mkv;*.mov;*.avi;*.webm;*.wmv|Videolar (15 sn Döngü)|*.mp4;*.mkv;*.mov;*.avi;*.webm;*.wmv|Görseller|*.png;*.jpg;*.jpeg;*.jfif;*.webp;*.bmp;*.gif;*.tif;*.tiff;*.ico;*.heic;*.heif;*.avif;*.svg|Tüm Dosyalar|*.*"
            })
            {
                if (d.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        string ext = (Path.GetExtension(d.FileName) ?? "").ToLowerInvariant();
                        if (WheelTheme.IsWheelVideoExt(ext))
                        {
                            if (_owner != null) _owner.SetSummaryStatus("15 sn çark videosu hazırlanıyor…");
                            SetCustomVideoLogoAsync(d.FileName, delegate(bool ok, string msg)
                            {
                                if (_owner != null) _owner.SetSummaryStatus(ok ? msg : "Çark videosu hazırlanamadı.");
                                if (!ok) DarkUi.ShowMessage("Video logosu hazırlanamadı:\n" + (msg ?? ""), "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            });
                        }
                        else
                        {
                            SetCustomLogo(d.FileName);
                            if (_owner != null && !_owner.IsBalloonChecked) _owner.SetBalloonChecked(true);
                        }
                    }
                    catch (Exception ex) { DarkUi.ShowMessage("Logo yüklenemedi:\n" + ex.Message, "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                }
            }
        }

        private void RunFromWheelMenu(Action act)
        {
            if (_wheelMenu != null && _wheelMenu.Visible)
            {
                try { _wheelMenu.Close(ToolStripDropDownCloseReason.ItemClicked); } catch { }
            }
            if (act == null) return;
            try
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke(act);
                else act();
            }
            catch { }
        }

        private void BuildContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();

            ToolStripMenuItem settingsItem = new ToolStripMenuItem("Tema & Çark Ayarları…");
            settingsItem.Click += delegate { RunFromWheelMenu(delegate { if (_owner != null && !_owner.IsDisposed) _owner.OpenSettings(); }); };
            menu.Items.Add(settingsItem);

            ToolStripMenuItem changeLogoItem = new ToolStripMenuItem("Çark logosu (Resim / 15 sn Video)…");
            changeLogoItem.Click += delegate { RunFromWheelMenu(delegate { PickCustomLogoDialog(); }); };
            menu.Items.Add(changeLogoItem);

            ToolStripMenuItem resetLogoItem = new ToolStripMenuItem("Varsayılan çark logosuna dön");
            resetLogoItem.Click += delegate { RunFromWheelMenu(delegate { ResetDefaultLogo(); }); };
            menu.Items.Add(resetLogoItem);

            ToolStripMenuItem toggleFrameItem = new ToolStripMenuItem("Çerçeveyi göster");
            toggleFrameItem.Click += delegate
            {
                if (_settings != null)
                {
                    bool nextOn = !IsFrameVisible;
                    _settings.carkCerceveAcik = nextOn;
                    if (nextOn && _settings.carkCerceveStil == 5)
                        _settings.carkCerceveStil = 0;
                    _settings.Save();
                }
                ApplyThemeAndSettings();
            };
            menu.Items.Add(toggleFrameItem);

            ToolStripMenuItem shapeMenu = new ToolStripMenuItem("Balon şekli");
            List<ToolStripMenuItem> shapeItems = new List<ToolStripMenuItem>();
            for (int si = 0; si < WheelTheme.ShapeNames.Length; si++)
            {
                int shapeId = si;
                ToolStripMenuItem shItem = new ToolStripMenuItem(WheelTheme.ShapeNames[si]);
                shItem.Tag = shapeId;
                shItem.Click += delegate
                {
                    if (_settings != null)
                    {
                        _settings.carkSekil = shapeId;
                        _settings.Save();
                    }
                    ApplyThemeAndSettings();
                };
                shapeItems.Add(shItem);
                shapeMenu.DropDownItems.Add(shItem);
            }
            menu.Items.Add(shapeMenu);

            ToolStripMenuItem appThemeMenu = new ToolStripMenuItem("Uygulama teması");
            List<ToolStripMenuItem> appThemeItems = new List<ToolStripMenuItem>();
            for (int ai = 0; ai < AppThemePalette.PresetIds.Length; ai++)
            {
                string appPid = AppThemePalette.PresetIds[ai];
                if (appPid == "custom") continue;
                ToolStripMenuItem atItem = new ToolStripMenuItem(AppThemePalette.PresetNames[ai]);
                atItem.Tag = appPid;
                atItem.Click += delegate
                {
                    if (_settings != null)
                    {
                        _settings.appTema = appPid;
                        if (_settings.carkTemaMod != 2) _settings.carkTemaMod = 1;
                        _settings.Save();
                        DarkUi.ApplyThemeFromSettings(_settings);
                    }
                    if (_owner != null && !_owner.IsDisposed) _owner.ApplyAppTheme();
                    else ApplyThemeAndSettings();
                };
                appThemeItems.Add(atItem);
                appThemeMenu.DropDownItems.Add(atItem);
            }
            menu.Items.Add(appThemeMenu);

            ToolStripMenuItem themeMenu = new ToolStripMenuItem("Balon teması");
            List<ToolStripMenuItem> themePresetItems = new List<ToolStripMenuItem>();
            for (int ti = 0; ti < WheelTheme.WheelPresetIds.Length; ti++)
            {
                string presetId = WheelTheme.WheelPresetIds[ti];
                ToolStripMenuItem thItem = new ToolStripMenuItem(WheelTheme.WheelPresetNames[ti]);
                thItem.Tag = presetId;
                thItem.Click += delegate
                {
                    if (_settings != null)
                    {
                        Color bg, r1, r2;
                        WheelTheme.GetWheelPresetColors(presetId, out bg, out r1, out r2);
                        _settings.carkTemaMod = 2;
                        _settings.carkBgRenk = DarkUi.ToHexColor(bg);
                        _settings.carkVurgu1 = DarkUi.ToHexColor(r1);
                        _settings.carkVurgu2 = DarkUi.ToHexColor(r2);
                        _settings.Save();
                    }
                    ApplyThemeAndSettings();
                };
                themePresetItems.Add(thItem);
                themeMenu.DropDownItems.Add(thItem);
            }
            themeMenu.DropDownItems.Add(new ToolStripSeparator());
            ToolStripMenuItem themeFollowApp = new ToolStripMenuItem("Uygulama temasını kullan");
            themeFollowApp.Click += delegate
            {
                if (_settings != null) { _settings.carkTemaMod = 1; _settings.Save(); }
                ApplyThemeAndSettings();
            };
            ToolStripMenuItem themeAutoImg = new ToolStripMenuItem("Resimden otomatik al");
            themeAutoImg.Click += delegate
            {
                if (_settings != null) { _settings.carkTemaMod = 0; _settings.Save(); }
                ApplyThemeAndSettings();
            };
            themeMenu.DropDownItems.Add(themeFollowApp);
            themeMenu.DropDownItems.Add(themeAutoImg);
            menu.Items.Add(themeMenu);

            ToolStripMenuItem menuFontMenu = new ToolStripMenuItem("Menü yazı boyutu");
            List<ToolStripMenuItem> menuFontItems = new List<ToolStripMenuItem>();
            string[] fontLabels = new string[] { "Normal", "Büyük (Daha okunaklı)", "Kompakt" };
            for (int fi = 0; fi < fontLabels.Length; fi++)
            {
                int fMode = fi;
                ToolStripMenuItem fItem = new ToolStripMenuItem(fontLabels[fi]);
                fItem.Tag = fMode;
                fItem.Click += delegate
                {
                    DarkUi.MenuFontSizeMode = fMode;
                    if (_settings != null) { _settings.menuYaziBoyut = fMode; _settings.Save(); }
                    if (_owner != null) _owner.ApplyAppTheme();
                    else ApplyThemeAndSettings();
                };
                menuFontItems.Add(fItem);
                menuFontMenu.DropDownItems.Add(fItem);
            }
            menu.Items.Add(menuFontMenu);

            ToolStripMenuItem harmonyMenu = new ToolStripMenuItem("Logo renk uyumu");
            List<ToolStripMenuItem> harmonyItems = new List<ToolStripMenuItem>();
            for (int hi = 0; hi < WheelTheme.LogoHarmonyNames.Length; hi++)
            {
                int hMode = hi;
                ToolStripMenuItem hItem = new ToolStripMenuItem(WheelTheme.LogoHarmonyNames[hi]);
                hItem.Tag = hMode;
                hItem.Click += delegate
                {
                    if (_settings != null) { _settings.carkLogoUyum = hMode; _settings.Save(); }
                    ApplyThemeAndSettings();
                };
                harmonyItems.Add(hItem);
                harmonyMenu.DropDownItems.Add(hItem);
            }
            menu.Items.Add(harmonyMenu);

            ToolStripMenuItem sizeMenu = new ToolStripMenuItem("Balon boyutu");
            List<ToolStripMenuItem> sizeItems = new List<ToolStripMenuItem>();
            int[] sizes = new int[] { 60, 80, 100, 120, 160, 200 };
            foreach (int sp in sizes)
            {
                int valPx = sp;
                ToolStripMenuItem si = new ToolStripMenuItem(string.Format("{0} px", valPx));
                si.Tag = valPx;
                si.Click += delegate
                {
                    if (_settings != null)
                    {
                        _settings.carkBoyutPx = valPx;
                        _settings.carkLogoBoyut = Math.Max(45, Math.Min(180, (int)Math.Round(valPx * 100.0 / 80.0)));
                        _settings.Save();
                    }
                    ApplyThemeAndSettings();
                };
                sizeItems.Add(si);
                sizeMenu.DropDownItems.Add(si);
            }
            menu.Items.Add(sizeMenu);

            ToolStripMenuItem hubSizeMenu = new ToolStripMenuItem("Çark logo boyutu");
            List<ToolStripMenuItem> hubSizeItems = new List<ToolStripMenuItem>();
            ToolStripMenuItem hubSyncItem = new ToolStripMenuItem("Balonla aynı (Varsayılan)");
            hubSyncItem.Tag = 0;
            hubSyncItem.Click += delegate
            {
                if (_settings != null)
                {
                    _settings.carkSimgeBoyutPx = 0;
                    _settings.Save();
                }
                ApplyThemeAndSettings();
            };
            hubSizeItems.Add(hubSyncItem);
            hubSizeMenu.DropDownItems.Add(hubSyncItem);
            hubSizeMenu.DropDownItems.Add(new ToolStripSeparator());
            int[] hubSizes = new int[] { 48, 60, 80, 100, 120, 160, 200 };
            foreach (int hsp in hubSizes)
            {
                int valHubPx = hsp;
                ToolStripMenuItem hsi = new ToolStripMenuItem(string.Format("{0} px", valHubPx));
                hsi.Tag = valHubPx;
                hsi.Click += delegate
                {
                    if (_settings != null)
                    {
                        _settings.carkSimgeBoyutPx = valHubPx;
                        _settings.Save();
                    }
                    ApplyThemeAndSettings();
                };
                hubSizeItems.Add(hsi);
                hubSizeMenu.DropDownItems.Add(hsi);
            }
            menu.Items.Add(hubSizeMenu);

            ToolStripMenuItem opacityMenu = new ToolStripMenuItem("Görünürlük");
            List<ToolStripMenuItem> opacityItems = new List<ToolStripMenuItem>();
            int[] levels = new int[] { 100, 90, 80, 70, 60, 50, 40 };
            foreach (int pct in levels)
            {
                string lbl = (pct == 100) ? "%100 (Tam)" : string.Format("%{0}", pct);
                ToolStripMenuItem item = new ToolStripMenuItem(lbl);
                double val = pct / 100.0;
                item.Tag = pct;
                item.Click += delegate
                {
                    OpacityLevel = val;
                    if (_settings != null) { _settings.saydam = val; _settings.Save(); }
                    Redraw();
                };
                opacityItems.Add(item);
                opacityMenu.DropDownItems.Add(item);
            }
            menu.Items.Add(opacityMenu);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem pptxBgItem = new ToolStripMenuItem("Sunum → Görsel: Arka planla al");
            pptxBgItem.Click += delegate
            {
                if (_settings != null)
                {
                    _settings.pptxSadeceGorsel = !_settings.pptxSadeceGorsel;
                    _settings.Save();
                }
                if (_owner != null && !_owner.IsDisposed) _owner.RefreshOpenSettings();
            };
            menu.Items.Add(pptxBgItem);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem hideItem = new ToolStripMenuItem("Balonu gizle");
            hideItem.Click += delegate { if (_owner != null && !_owner.IsDisposed) _owner.SetBalloonChecked(false); else Hide(); };
            menu.Items.Add(hideItem);

            ToolStripMenuItem openItem = new ToolStripMenuItem("Ana pencereyi aç");
            openItem.Click += delegate { RunFromWheelMenu(delegate { if (_owner != null && !_owner.IsDisposed) _owner.ShowMainWindow(); }); };
            menu.Items.Add(openItem);

            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem quitItem = new ToolStripMenuItem("Tamamen kapat");
            quitItem.Click += delegate { RunFromWheelMenu(delegate { if (_owner != null && !_owner.IsDisposed) _owner.QuitApplication(); else Application.Exit(); }); };
            menu.Items.Add(quitItem);

            menu.Opening += delegate
            {
                // Her acilista aktif tema ve yazi tipini zorla tazele -> Acik/Koyu tema gecislerinde yazilar ASLA kaybolmaz!
                DarkUi.RefreshMenuStyle(menu, GetWheelMenuPalette);

                int curShape = _settings != null ? _settings.carkSekil : 1;
                foreach (ToolStripMenuItem sh in shapeItems)
                    sh.Checked = ((int)sh.Tag == curShape);

                toggleFrameItem.Checked = IsFrameVisible;
                toggleFrameItem.Text = IsFrameVisible
                    ? L.T("Çerçeveyi göster (Kaldırmak için tıkla)", "Show frame (Click to hide)")
                    : L.T("Çerçeveyi göster (Açmak için tıkla)", "Show frame (Click to show)");

                string curAppTema = _settings != null ? (_settings.appTema ?? "night") : "night";
                foreach (ToolStripMenuItem atIt in appThemeItems)
                    atIt.Checked = string.Equals((string)atIt.Tag, curAppTema, StringComparison.OrdinalIgnoreCase);

                int curMod = _settings != null ? _settings.carkTemaMod : 1;
                string curBgHex = _settings != null ? (_settings.carkBgRenk ?? "") : "";
                string curR1Hex = _settings != null ? (_settings.carkVurgu1 ?? "") : "";
                themeFollowApp.Checked = (curMod == 1 || (curMod == 0 && !HasCustomLogo));
                themeAutoImg.Checked = (curMod == 0 && HasCustomLogo);
                foreach (ToolStripMenuItem thIt in themePresetItems)
                {
                    Color pbg, pr1, pr2;
                    WheelTheme.GetWheelPresetColors((string)thIt.Tag, out pbg, out pr1, out pr2);
                    thIt.Checked = (curMod == 2 &&
                        string.Equals(curBgHex, DarkUi.ToHexColor(pbg), StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(curR1Hex, DarkUi.ToHexColor(pr1), StringComparison.OrdinalIgnoreCase));
                }

                int curFontMode = _settings != null ? _settings.menuYaziBoyut : DarkUi.MenuFontSizeMode;
                foreach (ToolStripMenuItem fi in menuFontItems)
                    fi.Checked = ((int)fi.Tag == curFontMode);

                int curHarmony = _settings != null ? _settings.carkLogoUyum : 0;
                foreach (ToolStripMenuItem hi in harmonyItems)
                    hi.Checked = ((int)hi.Tag == curHarmony);

                int curDia = CollapsedDiameter;
                foreach (ToolStripMenuItem sz in sizeItems)
                    sz.Checked = (Math.Abs((int)sz.Tag - curDia) <= 2);

                int curHubRaw = _settings != null ? _settings.carkSimgeBoyutPx : 0;
                foreach (ToolStripMenuItem hsz in hubSizeItems)
                {
                    int tagVal = (int)hsz.Tag;
                    if (tagVal == 0) hsz.Checked = (curHubRaw < 36);
                    else hsz.Checked = (curHubRaw >= 36 && Math.Abs(tagVal - curHubRaw) <= 2);
                }

                int curPct = (int)Math.Round(OpacityLevel * 100.0);
                opacityMenu.Text = string.Format(L.T("Görünürlük (%{0})", "Opacity ({0}%)"), curPct);
                foreach (ToolStripMenuItem op in opacityItems)
                    op.Checked = (Math.Abs((int)op.Tag - curPct) <= 4);

                bool pptxWithBg = (_settings == null || !_settings.pptxSadeceGorsel);
                pptxBgItem.Checked = pptxWithBg;
                pptxBgItem.Text = pptxWithBg
                    ? L.T("Sunum → Görsel: Arka planla al (Açık)", "PPTX → Images: With background (On)")
                    : L.T("Sunum → Görsel: Arka planla al (Sadece görseller)", "PPTX → Images: With background (Images only)");

                resetLogoItem.Text = HasCustomLogo
                    ? L.T("Varsayılan çark logosuna dön", "Reset to default wheel logo")
                    : L.T("Varsayılan çark logosuna dön (aktif)", "Reset to default wheel logo (active)");
            };

            DarkUi.StyleMenu(menu, true, GetWheelMenuPalette);
            _wheelMenu = menu;
        }

        private void WireEvents()
        {
            MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (_options.Length > 0)
                {
                    Collapse();
                    return;
                }
                if (e.Button == MouseButtons.Left)
                {
                    _dragStart = e.Location;
                    _didDragMove = false;
                }
            };
            MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (_dragStart.HasValue && (e.X != _dragStart.Value.X || e.Y != _dragStart.Value.Y))
                {
                    if (Math.Abs(e.X - _dragStart.Value.X) + Math.Abs(e.Y - _dragStart.Value.Y) > 3)
                        _didDragMove = true;
                    int nx = Left + (e.X - _dragStart.Value.X);
                    int ny = Top + (e.Y - _dragStart.Value.Y);
                    Rectangle area = Screen.FromPoint(new Point(nx + Width / 2, ny + Height / 2)).WorkingArea;
                    nx = Math.Max(area.Left + 2, Math.Min(nx, area.Right - Width - 2));
                    ny = Math.Max(area.Top + 2, Math.Min(ny, area.Bottom - Height - 2));
                    Location = new Point(nx, ny);
                    CenterX = nx + Width / 2;
                    CenterY = ny + Height / 2;
                }
            };
            MouseUp += delegate(object s, MouseEventArgs e)
            {
                bool moved = _dragStart.HasValue && _didDragMove;
                _dragStart = null;
                if (moved && _settings != null)
                {
                    _settings.balonX = CenterX;
                    _settings.balonY = CenterY;
                    _settings.Save();
                }
                if (e.Button == MouseButtons.Right && _wheelMenu != null && _options.Length == 0)
                {
                    // RefreshMenuStyle zaten menu.Opening icinde tek sefer calisir (cift stil/layout gecikmesini onle)
                    DarkUi.ShowMenuOnCurrentScreen(_wheelMenu, Cursor.Position);
                }
            };
            MouseCaptureChanged += delegate { _dragStart = null; };
            Deactivate += delegate { _dragStart = null; };
            DoubleClick += delegate
            {
                if (_didDragMove) { _didDragMove = false; return; }
                _dragStart = null;
                if (_owner != null && !_owner.IsDisposed) _owner.ShowMainWindow();
            };

            DragEnter += Balloon_DragEnter;
            DragOver += Balloon_DragOver;
            DragLeave += Balloon_DragLeave;
            DragDrop += Balloon_DragDrop;
        }

        public void SetSizeAndCenter(int diameter, int cx, int cy)
        {
            if (IsDisposed) return;
            try
            {
                Rectangle area = Screen.FromPoint(new Point(cx, cy)).WorkingArea;
                if (area.Width < 100 || area.Height < 100) area = Screen.PrimaryScreen.WorkingArea;
                int safeDia = Math.Max(36, Math.Min(diameter, Math.Min(area.Width, area.Height) - 12));
                int pad = 4;
                int x = cx - safeDia / 2;
                int y = cy - safeDia / 2;

                // Ekran / calisma alani disina tasmayi onle: sag/sol veya ust/alt sinirda iceri cek
                if (x + safeDia > area.Right - pad) x = area.Right - safeDia - pad;
                if (x < area.Left + pad) x = area.Left + pad;
                if (y + safeDia > area.Bottom - pad) y = area.Bottom - safeDia - pad;
                if (y < area.Top + pad) y = area.Top + pad;

                if (_options.Length == 0 && !_probing)
                {
                    CenterX = x + safeDia / 2;
                    CenterY = y + safeDia / 2;
                }
                // Once yeni boyuttaki goruntuyu bellekte hazirla, sonra tek adimda tasiyip ekrana bas (sifir sicrama + tam WinForms senkronu!)
                PaintLayeredBuffer(safeDia);
                SetBounds(x, y, safeDia, safeDia);
                if (IsHandleCreated && _layeredBuf != null)
                {
                    RenderLayeredAt(_layeredBuf, x, y, OpacityLevel);
                    if (Visible)
                    {
                        NativeMethods.SetWindowPos(Handle, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE);
                    }
                }
            }
            catch { }
        }

        public void Collapse()
        {
            _options = new string[0];
            _hoverSlice = -1;
            _dragStart = null;
            _wheelOpenedTick = 0;
            _wheelReleaseTicks = 0;
            _wheelOutsideTicks = 0;
            if (_wheelRingCache != null)
            {
                _wheelRingCache.Dispose();
                _wheelRingCache = null;
                _wheelRingKey = "";
            }
            SetSizeAndCenter(CollapsedDiameter, CenterX, CenterY);
            UpdateVideoTimerState();
        }

        private int HitSlice(DragEventArgs e)
        {
            Point p = PointToClient(new Point(e.X, e.Y));
            double dx = p.X - Width / 2.0;
            double dy = p.Y - Height / 2.0;
            double deadRadius = Math.Max(18.0, Math.Min(Width * 0.36, WheelHubDiameter * 0.5 - 3.0));
            if (_options.Length == 0 || Math.Sqrt(dx * dx + dy * dy) < deadRadius) return -1;
            double deg = (Math.Atan2(dy, dx) * 180.0 / Math.PI + 360.0) % 360.0;
            int idx = (int)Math.Floor(deg / (360.0 / _options.Length));
            return (idx >= 0 && idx < _options.Length) ? idx : -1;
        }

        private static string ReadStreamText(IDataObject data, string format, Encoding enc)
        {
            try
            {
                object v = data.GetData(format);
                MemoryStream ms = v as MemoryStream;
                if (ms != null) return enc.GetString(ms.ToArray()).Trim('\0');
                return v != null ? v.ToString().Trim('\0') : "";
            }
            catch { return ""; }
        }

        private static bool IsWebMediaExt(string ext)
        {
            return AppTools.ImageExts.Contains(ext) || AppTools.VideoExts.Contains(ext);
        }

        private static WebDropInfo ExtractWebInfo(IDataObject data)
        {
            string name = "", src = "", url = "";
            if (data.GetDataPresent("FileGroupDescriptorW"))
            {
                try
                {
                    MemoryStream ms = data.GetData("FileGroupDescriptorW") as MemoryStream;
                    if (ms != null)
                    {
                        byte[] b = ms.ToArray();
                        if (b.Length >= 596)
                        {
                            string raw = Encoding.Unicode.GetString(b, 76, 520);
                            int nul = raw.IndexOf('\0');
                            name = nul >= 0 ? raw.Substring(0, nul) : raw;
                        }
                    }
                }
                catch { }
            }
            if (data.GetDataPresent("HTML Format"))
            {
                string html = ReadStreamText(data, "HTML Format", Encoding.UTF8);
                Match m = Regex.Match(html, @"(?is)<(?:img|video|source)\b[^>]*?\ssrc\s*=\s*[""']([^""']+)[""']");
                if (m.Success) src = WebUtility.HtmlDecode(m.Groups[1].Value);
            }
            if (data.GetDataPresent("UniformResourceLocatorW"))
            {
                url = ReadStreamText(data, "UniformResourceLocatorW", Encoding.Unicode);
            }

            string ext = Path.GetExtension(name).ToLowerInvariant();
            if (!IsWebMediaExt(ext))
                ext = Path.GetExtension(url.Split('?', '#')[0]).ToLowerInvariant();
            if (!IsWebMediaExt(ext))
            {
                if (string.IsNullOrEmpty(src)) return null;
                ext = Path.GetExtension(src.Split('?', '#')[0]).ToLowerInvariant();
                if (!IsWebMediaExt(ext)) ext = ".jpg";
                name = "";
            }

            WebDropInfo info = new WebDropInfo();
            info.Name = name;
            info.Ext = ext;
            info.Src = src;
            info.Url = url;
            return info;
        }

        private static string ResolveIfShortcut(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            if (!string.Equals(Path.GetExtension(path), ".lnk", StringComparison.OrdinalIgnoreCase))
                return path;
            string target = StartupShortcut.ResolveShortcutTarget(path);
            if (!string.IsNullOrEmpty(target) && (File.Exists(target) || Directory.Exists(target)))
                return target;
            return path;
        }

        private static string[] ExtractDroppedPaths(IDataObject data, bool resolveShortcuts)
        {
            if (data == null) return new string[0];
            List<string> results = new List<string>();
            if (data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] paths = data.GetData(DataFormats.FileDrop) as string[];
                if (paths != null)
                {
                    int limit = resolveShortcuts ? paths.Length : Math.Min(paths.Length, 24);
                    for (int i = 0; i < limit; i++)
                    {
                        string raw = paths[i];
                        if (string.IsNullOrEmpty(raw)) continue;
                        string p = (resolveShortcuts || (i < 3 && raw.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)))
                            ? ResolveIfShortcut(raw)
                            : raw;
                        if (!string.IsNullOrEmpty(p)) results.Add(p);
                    }
                }
            }
            if (results.Count == 0 && data.GetDataPresent("FileNameW"))
            {
                string p = ResolveIfShortcut(ReadStreamText(data, "FileNameW", Encoding.Unicode));
                if (!string.IsNullOrEmpty(p) && (File.Exists(p) || Directory.Exists(p))) results.Add(p);
            }
            if (results.Count == 0 && data.GetDataPresent("FileName"))
            {
                string p = ResolveIfShortcut(ReadStreamText(data, "FileName", Encoding.Default));
                if (!string.IsNullOrEmpty(p) && (File.Exists(p) || Directory.Exists(p))) results.Add(p);
            }
            if (results.Count == 0 && data.GetDataPresent("UniformResourceLocatorW"))
            {
                string url = ReadStreamText(data, "UniformResourceLocatorW", Encoding.Unicode);
                if (!string.IsNullOrEmpty(url) && url.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
                {
                    Uri uri;
                    if (Uri.TryCreate(url, UriKind.Absolute, out uri) && uri.IsFile)
                    {
                        string p = ResolveIfShortcut(uri.LocalPath);
                        if (!string.IsNullOrEmpty(p) && (File.Exists(p) || Directory.Exists(p))) results.Add(p);
                    }
                }
            }
            return results.ToArray();
        }

        private static string DetectDragExtension(IDataObject data, string[] preExtractedPaths)
        {
            string[] paths = preExtractedPaths ?? ExtractDroppedPaths(data, false);
            if (paths.Length > 0)
            {
                bool hasDir = false;
                string firstSupported = null;
                bool hasAnyFile = false;
                bool allZip = true;

                int scanLimit = Math.Min(paths.Length, 24);
                for (int i = 0; i < scanLimit; i++)
                {
                    string rawPath = paths[i];
                    if (Directory.Exists(rawPath))
                    {
                        hasDir = true;
                        break; // Klasor goruldugu anda hemen cik (0 gecikme!)
                    }
                    if (!File.Exists(rawPath)) continue;
                    hasAnyFile = true;
                    string ext = (Path.GetExtension(rawPath) ?? "").ToLowerInvariant();
                    if (ext != ".zip") allZip = false;
                    if (firstSupported == null && AppTools.AllInputExts.Contains(ext))
                        firstSupported = ext;
                }

                // Klasor suruklendiyse her zaman ZIP secenegi acilsin
                if (hasDir) return "__dir__";
                if (hasAnyFile && allZip) return ".zip";
                if (!string.IsNullOrEmpty(firstSupported)) return firstSupported;
                // Diger tum dosya turleri (.txt, .py, .exe, .rar, .json vb.) -> ZIP yap!
                if (hasAnyFile) return "__any__";
                return null;
            }
            WebDropInfo w = ExtractWebInfo(data);
            return w != null ? w.Ext : null;
        }

        private static bool IsSafePublicUrl(string addr)
        {
            return AppTools.IsSafePublicUrl(addr);
        }

        private static string SaveWebDrop(WebDropInfo w)
        {
            if (w == null || !IsWebMediaExt(w.Ext))
                throw new Exception("Desteklenmeyen web dosya biçimi reddedildi.");
            string dir = AppTools.GetDownloadsCevirgecDir();
            Directory.CreateDirectory(dir);
            string safe = Regex.Replace(w.Name ?? "", @"[\\/:*?""<>|]", "_");
            string baseName = Path.GetFileNameWithoutExtension(safe);
            if (string.IsNullOrWhiteSpace(baseName))
                baseName = "web_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");

            string target = Path.Combine(dir, baseName + w.Ext);
            int n = 1;
            while (File.Exists(target))
            {
                target = Path.Combine(dir, string.Format("{0} ({1}){2}", baseName, n, w.Ext));
                n++;
            }

            const long maxBytes = 100L * 1024L * 1024L;
            if (w.Bytes != null && w.Bytes.Length > 0)
            {
                if (w.Bytes.Length > maxBytes) throw new Exception("Dosya boyutu 100 MB sınırını aşıyor.");
                File.WriteAllBytes(target, w.Bytes);
                return target;
            }

            AppTools.EnableSecureTls();
            string[] candidates = new string[] { w.Src, w.Url };
            foreach (string addr in candidates)
            {
                if (string.IsNullOrEmpty(addr)) continue;
                if (addr.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    if (addr.Length > 140 * 1024 * 1024)
                        throw new Exception("Veri boyutu 100 MB sınırını aşıyor.");
                    Match dm = Regex.Match(addr, @"^data:(image|video)/[\w.+-]+;base64,(.+)$");
                    if (dm.Success)
                    {
                        string b64 = dm.Groups[2].Value;
                        byte[] decoded = Convert.FromBase64String(b64);
                        if (decoded.Length > maxBytes)
                            throw new Exception("Dosya boyutu 100 MB sınırını aşıyor.");
                        File.WriteAllBytes(target, decoded);
                        return target;
                    }
                    continue;
                }
                if (!IsSafePublicUrl(addr)) continue;
                try
                {
                    string currentUrl = addr;
                    for (int hop = 0; hop < 5; hop++)
                    {
                        if (!IsSafePublicUrl(currentUrl)) break;
                        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(currentUrl);
                        req.Timeout = 30000;
                        req.AllowAutoRedirect = false; // SSRF yonlendirme korumasi
                        req.UserAgent = "Cevirgec/3.4";
                        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                        {
                            int code = (int)resp.StatusCode;
                            if (code >= 300 && code < 400)
                            {
                                string loc = resp.Headers["Location"];
                                if (string.IsNullOrEmpty(loc)) break;
                                Uri nextUri;
                                if (!Uri.TryCreate(new Uri(currentUrl), loc, out nextUri)) break;
                                currentUrl = nextUri.AbsoluteUri;
                                continue;
                            }
                            string ct = resp.ContentType ?? "";
                            if (!Regex.IsMatch(ct, @"^(image|video)/", RegexOptions.IgnoreCase)) break;
                            if (resp.ContentLength > maxBytes) break;
                            using (Stream rs = resp.GetResponseStream())
                            using (FileStream fs = File.Create(target))
                            {
                                byte[] buf = new byte[65536];
                                long total = 0;
                                int read;
                                while ((read = rs.Read(buf, 0, buf.Length)) > 0)
                                {
                                    total += read;
                                    if (total > maxBytes) throw new Exception("Dosya boyutu 100 MB sınırını aşıyor.");
                                    fs.Write(buf, 0, read);
                                }
                            }
                            return target;
                        }
                    }
                }
                catch { try { if (File.Exists(target)) File.Delete(target); } catch { } }
            }
            throw new Exception("Bu içerik tarayıcıdan alınamadı. Dosyayı indirip sürükleyin.");
        }

        public static string[] GetOptionsForExtension(string ext, AppSettings settings)
        {
            HashSet<string> enabled = (settings != null) ? settings.GetEnabledWheelActionKeys() : new AppSettings().GetEnabledWheelActionKeys();
            List<string> result = new List<string>();

            Action<string, string> addIf = delegate(string cat, string action)
            {
                if (enabled.Contains(cat + ":" + action)) result.Add(action);
            };

            if (ext == "__dir__" || ext == "__any__")
            {
                addIf("arch", "zip");
                return result.Count > 0 ? result.ToArray() : new string[] { "zip" };
            }
            if (ext == ".zip")
            {
                addIf("arch", "Klasöre çıkar");
                addIf("arch", "zip");
                return result.Count > 0 ? result.ToArray() : new string[] { "Klasöre çıkar" };
            }
            if (AppTools.ImageExts.Contains(ext))
            {
                string[] imgOrder = new string[] { "png", "jpg", "webp", "bmp", "ico", "pdf", "Düzenlenebilir PDF", "Tek PDF", "docx", "pptx", "Metni kopyala", "Arka planı sil", "AI Doğrula", "Stüdyo", "zip" };
                foreach (string a in imgOrder) addIf("img", a);
                return result.Count > 0 ? result.ToArray() : new string[] { "png", "jpg" };
            }
            if (ext == ".pdf")
            {
                string[] pdfOrder = new string[] { "Sayfa kırp", "Düzenlenebilir PDF", "docx", "pptx", "png", "jpg", "webp", "PDF küçült", "PDF şifrele", "Metni kopyala", "Birleştir", "zip" };
                foreach (string a in pdfOrder) addIf("doc", a);
                return result.Count > 0 ? result.ToArray() : new string[] { "Sayfa kırp", "Düzenlenebilir PDF" };
            }
            if (ext == ".pptx" || ext == ".ppt")
            {
                string[] pptOrder = new string[] { "Sayfa kırp", "pdf", "png", "jpg", "Birleştir", "zip" };
                foreach (string a in pptOrder) addIf("doc", a);
                return result.Count > 0 ? result.ToArray() : new string[] { "Sayfa kırp", "pdf" };
            }
            if (ext == ".docx" || ext == ".doc" || ext == ".rtf")
            {
                string[] wordOrder = new string[] { "Sayfa kırp", "pdf", "pptx", "Birleştir", "zip" };
                foreach (string a in wordOrder) addIf("doc", a);
                return result.Count > 0 ? result.ToArray() : new string[] { "Sayfa kırp", "pdf" };
            }
            if (AppTools.OfficeExts.Contains(ext))
            {
                addIf("doc", "pdf");
                addIf("doc", "zip");
                return result.Count > 0 ? result.ToArray() : new string[] { "pdf" };
            }
            if (AppTools.VideoExts.Contains(ext))
            {
                string[] vidOrder = new string[] { "mp3", "wav", "mp4", "gif", "pptx", "Video küçült", "Stüdyo", "zip" };
                foreach (string a in vidOrder) addIf("media", a);
                return result.Count > 0 ? result.ToArray() : new string[] { "mp3", "mp4" };
            }
            string[] audOrder = new string[] { "mp3", "wav", "mp4", "pptx", "Stüdyo", "zip" };
            foreach (string a in audOrder) addIf("media", a);
            return result.Count > 0 ? result.ToArray() : new string[] { "mp3", "wav" };
        }

        private string[] OptionsForExt(string ext)
        {
            return GetOptionsForExtension(ext, _settings);
        }

        private void ShowProbeArea(Point p)
        {
            int x = p.X - 60;
            int y = p.Y - 60;
            if (!IsHandleCreated) CreateControl();
            if (_probeBuf == null)
            {
                _probeBuf = new Bitmap(120, 120, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(_probeBuf))
                    g.Clear(Color.FromArgb(1, 0, 0, 0));
            }
            SetBounds(x, y, 120, 120);
            RenderLayered(_probeBuf, 1.0);
            if (!Visible) Show();
            NativeMethods.SetWindowPos(Handle, NativeMethods.HWND_TOPMOST, x, y, 120, 120,
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
        }

        private void CancelShortcut()
        {
            _shortcutActive = false;
            _probing = false;
            _probeTicks = 0;
            _rejected = true;
            if (_owner == null || _owner.IsDisposed || !_owner.IsBalloonChecked) Hide();
            Collapse();
        }

        private void Balloon_DragEnter(object sender, DragEventArgs e)
        {
            try
            {
                if (e == null || e.Data == null)
                {
                    if (e != null) e.Effect = DragDropEffects.None;
                    if (_shortcutActive) CancelShortcut();
                    return;
                }
                // Tek seferde hizli yol okuma (COM/disk tekrarini onler -> anlik acilis!)
                string[] fastPaths = ExtractDroppedPaths(e.Data, false);
                if (_shortcutActive && fastPaths.Length == 0)
                {
                    e.Effect = DragDropEffects.None;
                    CancelShortcut();
                    return;
                }
                string ext = (_owner != null && !_owner.IsDisposed && _owner.IsBusy) ? null : DetectDragExtension(e.Data, fastPaths);
                if (ext == null)
                {
                    e.Effect = DragDropEffects.None;
                    if (_shortcutActive) CancelShortcut();
                    return;
                }
                e.Effect = DragDropEffects.Copy;
                _probing = false;
                _probeTicks = 0;
                _wheelReleaseTicks = 0;
                _wheelOutsideTicks = 0;
                if (_options.Length > 0) return;
                _options = OptionsForExt(ext);
                _wheelOpenedTick = Environment.TickCount;
                Point cp = _shortcutActive ? Cursor.Position : new Point(Left + Width / 2, Top + Height / 2);
                SetSizeAndCenter(WheelOuterDiameter, cp.X, cp.Y);
                if (_watchTimer != null)
                {
                    _watchTimer.Interval = 35;
                    if (!_watchTimer.Enabled) _watchTimer.Start();
                }
                UpdateVideoTimerState();
            }
            catch
            {
                if (e != null) e.Effect = DragDropEffects.None;
                Collapse();
            }
        }

        private void Balloon_DragOver(object sender, DragEventArgs e)
        {
            try
            {
                if (_options.Length == 0)
                {
                    e.Effect = DragDropEffects.None;
                    return;
                }
                e.Effect = DragDropEffects.Copy;
                _wheelReleaseTicks = 0;
                _wheelOutsideTicks = 0;
                int idx = HitSlice(e);
                if (idx != _hoverSlice)
                {
                    _hoverSlice = idx;
                    Redraw();
                }
                else if (HasVideoLogo)
                {
                    // OLE surukle-birak dongusunde WM_TIMER gecikse bile acik carktaki video akici oynamaya devam eder
                    AdvanceVideoFrameIfDue();
                }
            }
            catch
            {
                if (e != null) e.Effect = DragDropEffects.None;
            }
        }

        private void Balloon_DragLeave(object sender, EventArgs e)
        {
            try
            {
                if (_probing || _rejected) return;
                if (_shortcutActive)
                {
                    _hoverSlice = -1;
                    Redraw();
                    return;
                }
                // Yalnizca 320x320 genisleme anindaki (ilk 180 ms) sahte DragLeave titremesini yoksay;
                // ESC, birakma veya disari cikma durumlarinda cark asla takili kalmasin!
                bool mouseHeld = ((NativeMethods.GetAsyncKeyState(0x01) & 0x8000) != 0) ||
                                 ((NativeMethods.GetAsyncKeyState(0x02) & 0x8000) != 0);
                int elapsedMs = unchecked(Environment.TickCount - _wheelOpenedTick);
                if (_options.Length > 0 && mouseHeld && elapsedMs >= 0 && elapsedMs < 180 && Bounds.Contains(Cursor.Position))
                {
                    return;
                }
                Collapse();
            }
            catch { Collapse(); }
        }

        private void Balloon_DragDrop(object sender, DragEventArgs e)
        {
            try
            {
                int idx = HitSlice(e);
                string chosen = (idx >= 0 && idx < _options.Length) ? _options[idx] : null;
                string[] droppedFiles = null;
                WebDropInfo webDrop = null;

                if (chosen != null && e != null && e.Data != null)
                {
                    string[] droppedPaths = ExtractDroppedPaths(e.Data, true);
                    if (droppedPaths.Length > 0)
                    {
                        droppedFiles = droppedPaths;
                    }
                    else
                    {
                        webDrop = ExtractWebInfo(e.Data);
                        if (webDrop != null && !string.IsNullOrEmpty(webDrop.Name))
                        {
                            try
                            {
                                MemoryStream ms = e.Data.GetData("FileContents") as MemoryStream;
                                if (ms != null && ms.Length > 0) webDrop.Bytes = ms.ToArray();
                            }
                            catch { }
                        }
                    }
                }

                bool wasShortcut = _shortcutActive;
                _shortcutActive = false;
                _probing = false;
                _probeTicks = 0;
                _rejected = false;
                if (wasShortcut && (_owner == null || _owner.IsDisposed || !_owner.IsBalloonChecked)) Hide();
                Collapse();

                if (chosen != null && (droppedFiles != null || webDrop != null))
                {
                    BeginInvoke(new Action(delegate
                    {
                        try
                        {
                            string[] files = droppedFiles;
                            if (webDrop != null) files = new string[] { SaveWebDrop(webDrop) };
                            if (files == null || files.Length == 0) return;
                            if (_owner != null && !_owner.IsDisposed) _owner.QuickConvertFromBalloon(files, chosen);
                        }
                        catch (Exception ex)
                        {
                            DarkUi.ShowMessage(ex.Message, "Çevirgeç");
                        }
                    }));
                }
            }
            catch
            {
                _shortcutActive = false;
                _probing = false;
                _probeTicks = 0;
                Collapse();
            }
        }

        private Bitmap EnsureFrameOverlay(int w, int shapeId, WheelTheme th, int frameStyle, float frameThick, string frameHex, RectangleF shapeBounds)
        {
            if (w < 8 || th == null || shapeBounds.Width < 2f || shapeBounds.Height < 2f) return null;
            string key = string.Format("{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}",
                w, shapeId, frameStyle, frameThick, frameHex ?? "",
                th.CenterBg.ToArgb(), th.RingStart.ToArgb(), th.RingEnd.ToArgb());
            if (_frameOverlayCache != null && _frameOverlayKey == key)
                return _frameOverlayCache;

            Bitmap ov = new Bitmap(w, w, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(ov))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                WheelTheme.DrawWheelFrame(g, shapeId, shapeBounds, th, frameStyle, frameThick, frameHex);
            }
            Bitmap old = _frameOverlayCache;
            _frameOverlayCache = ov;
            _frameOverlayKey = key;
            if (old != null) old.Dispose();
            return _frameOverlayCache;
        }

        internal static void DrawFittedWheelText(
            Graphics g, string text, string fontName, float maxPt, float minPt,
            Brush textBrush, Brush shadowBrush, bool drawShadow, RectangleF box, StringFormat baseFmt)
        {
            if (g == null || string.IsNullOrEmpty(text) || box.Width < 8f || box.Height < 8f) return;
            using (StringFormat fmt = (StringFormat)baseFmt.Clone())
            {
                fmt.Trimming = StringTrimming.EllipsisCharacter;
                fmt.FormatFlags = StringFormatFlags.LineLimit;
                Font chosen = null;
                try
                {
                    float pt = maxPt;
                    while (pt >= minPt - 0.01f)
                    {
                        Font cand = new Font(fontName, pt, FontStyle.Regular);
                        SizeF measured = g.MeasureString(text, cand, new SizeF(box.Width, 1000f), fmt);
                        bool fits = (measured.Height <= box.Height + 1.5f && measured.Width <= box.Width + 1.5f);
                        if (fits)
                        {
                            string[] words = text.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                            foreach (string wd in words)
                            {
                                SizeF ws = g.MeasureString(wd, cand, 1000, StringFormat.GenericTypographic);
                                if (ws.Width > box.Width - 2f) { fits = false; break; }
                            }
                        }
                        if (fits || pt <= minPt + 0.01f)
                        {
                            chosen = cand;
                            break;
                        }
                        cand.Dispose();
                        pt -= 0.5f;
                    }
                    if (chosen != null)
                    {
                        if (drawShadow && shadowBrush != null)
                            g.DrawString(text, chosen, shadowBrush, new RectangleF(box.X, box.Y + 1f, box.Width, box.Height), fmt);
                        g.DrawString(text, chosen, textBrush, box, fmt);
                    }
                }
                finally
                {
                    if (chosen != null) chosen.Dispose();
                }
            }
        }

        private Bitmap EnsureWheelRingCache(int w, WheelTheme th)
        {
            int n = _options.Length;
            if (w < 24 || n <= 0 || th == null) return null;
            float hubOuter = Math.Min(WheelHubDiameter, Math.Max(36f, w - 96f));
            float innerR = hubOuter * 0.5f;
            float outerR = w * 0.5f - 8.0f;
            float bandDepth = Math.Max(28f, outerR - innerR);
            float midR = innerR + bandDepth * 0.53f;
            string key = string.Format("{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}|{8}|{9}",
                w, n, _hoverSlice, string.Join(",", _options), L.Current,
                th.SurfaceBg.ToArgb(), th.RingStart.ToArgb(), th.RingEnd.ToArgb(), th.NormalText.ToArgb(), (int)Math.Round(hubOuter));
            if (_wheelRingCache != null && _wheelRingKey == key)
                return _wheelRingCache;

            Bitmap ringBmp = new Bitmap(w, w, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(ringBmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                Rectangle rect = new Rectangle(0, 0, w, w);
                bool lightSurface = DarkUi.RelativeLuminance(th.SurfaceBg) > 0.56;
                Color safeNormalTxt = DarkUi.GetContrastText(th.SurfaceBg);
                using (LinearGradientBrush grad = new LinearGradientBrush(rect, th.RingStart, th.RingEnd, 45.0f))
                using (StringFormat fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (SolidBrush bg = new SolidBrush(th.SurfaceBg))
                using (Pen outerShadow = new Pen(Color.FromArgb(lightSurface ? 48 : 95, 0, 0, 0), 5.5f))
                using (Pen ring = new Pen(grad, 3.2f))
                using (Pen innerHighlight = new Pen(Color.FromArgb(lightSurface ? 90 : 38, 255, 255, 255), 1.2f))
                using (Pen divPen = new Pen(th.Divider, 1.1f))
                using (SolidBrush normalTxt = new SolidBrush(safeNormalTxt))
                using (SolidBrush hoverTxt = new SolidBrush(th.HoverText))
                using (SolidBrush textShadow = new SolidBrush(Color.FromArgb(lightSurface ? 0 : 120, 0, 0, 0)))
                {
                    float step = 360.0f / n;
                    g.DrawEllipse(outerShadow, 4, 4, w - 8, w - 8);
                    g.FillEllipse(bg, 5, 5, w - 10, w - 10);
                    g.DrawEllipse(ring, 5, 5, w - 10, w - 10);
                    g.DrawEllipse(innerHighlight, 8, 8, w - 16, w - 16);
                    if (n == 1)
                    {
                        // Tek secenekli halka (Klasor veya genel dosya -> ZIP): temiz tam halka vurgusu + ust/alt etiket
                        if (_hoverSlice == 0) g.FillEllipse(grad, 10, 10, w - 20, w - 20);
                        Brush txtBrush = (_hoverSlice == 0) ? (Brush)hoverTxt : (Brush)normalTxt;
                        string lbl = L.Tr(_options[0]).ToUpperInvariant();
                        float topY = Math.Max(12f, (w * 0.5f - innerR - 32f) * 0.5f + 4f);
                        RectangleF topBox = new RectangleF(w / 2f - 54f, topY, 108f, 34f);
                        RectangleF botBox = new RectangleF(w / 2f - 64f, w - topY - 30f, 128f, 30f);
                        if (!lightSurface && _hoverSlice != 0)
                        {
                            g.DrawString(lbl, _wheelBigFont, textShadow, new RectangleF(topBox.X, topBox.Y + 1f, topBox.Width, topBox.Height), fmt);
                            g.DrawString(L.T("ZIP Yap", "Make ZIP"), _wheelSliceFont, textShadow, new RectangleF(botBox.X, botBox.Y + 1f, botBox.Width, botBox.Height), fmt);
                        }
                        g.DrawString(lbl, _wheelBigFont, txtBrush, topBox, fmt);
                        g.DrawString(L.T("ZIP Yap", "Make ZIP"), _wheelSliceFont, txtBrush, botBox, fmt);
                    }
                    else
                    {
                        double halfRad = (step * 0.5) * Math.PI / 180.0;
                        float chordAtLabel = (float)(2.0 * midR * Math.Sin(halfRad));
                        float boxW = (n == 2) ? Math.Min(w * 0.44f, bandDepth * 1.4f) : Math.Max(38f, Math.Min(bandDepth * 0.94f, chordAtLabel * 0.88f));
                        float boxH = Math.Max(26f, Math.Min(46f, Math.Min(bandDepth * 0.72f, chordAtLabel * 0.78f)));
                        float maxPt = (n <= 6) ? 9.1f : ((n <= 8) ? 8.3f : 7.5f);

                        for (int i = 0; i < n; i++)
                        {
                            if (i == _hoverSlice)
                            {
                                g.FillPie(grad, 10, 10, w - 20, w - 20, i * step + 1f, step - 2f);
                                using (Pen glowArc = new Pen(Color.FromArgb(145, 255, 255, 255), 1.6f))
                                    g.DrawArc(glowArc, 11, 11, w - 22, w - 22, i * step + 2f, Math.Max(1f, step - 4f));
                            }
                            double radLine = i * step * Math.PI / 180.0;
                            g.DrawLine(divPen,
                                (float)(w / 2.0 + innerR * Math.Cos(radLine)), (float)(w / 2.0 + innerR * Math.Sin(radLine)),
                                (float)(w / 2.0 + outerR * Math.Cos(radLine)), (float)(w / 2.0 + outerR * Math.Sin(radLine)));
                            double r = (i + 0.5) * step * Math.PI / 180.0;
                            RectangleF box = new RectangleF((float)(w / 2.0 + midR * Math.Cos(r) - boxW / 2.0), (float)(w / 2.0 + midR * Math.Sin(r) - boxH / 2.0), boxW, boxH);
                            string optText = L.Tr(_options[i]);
                            Brush txtBrush = (i == _hoverSlice) ? (Brush)hoverTxt : (Brush)normalTxt;

                            // Yazi asla komsu dilime veya orta logoya tasmaz (geometrik dilim kirpmasi + otomatik font olcekleme)
                            GraphicsState st = g.Save();
                            try
                            {
                                using (GraphicsPath wedgeClip = new GraphicsPath())
                                {
                                    wedgeClip.AddPie(10, 10, w - 20, w - 20, i * step + 0.8f, Math.Max(1f, step - 1.6f));
                                    using (Region reg = new Region(wedgeClip))
                                    using (GraphicsPath hubExcl = new GraphicsPath())
                                    {
                                        hubExcl.AddEllipse(w / 2f - innerR, w / 2f - innerR, innerR * 2f, innerR * 2f);
                                        reg.Exclude(hubExcl);
                                        g.SetClip(reg, CombineMode.Intersect);
                                        DrawFittedWheelText(g, optText, "Segoe UI Semibold", maxPt, 6.2f, txtBrush, textShadow, !lightSurface && i != _hoverSlice, box, fmt);
                                    }
                                }
                            }
                            finally { g.Restore(st); }
                        }
                    }
                }
            }
            Bitmap old = _wheelRingCache;
            _wheelRingCache = ringBmp;
            _wheelRingKey = key;
            if (old != null) old.Dispose();
            return _wheelRingCache;
        }

        public void Redraw()
        {
            if (IsDisposed || Width <= 0 || Height <= 0) return;
            PaintLayeredBuffer(Width);
            if (_layeredBuf != null) RenderLayeredAt(_layeredBuf, Left, Top, OpacityLevel);
        }

        private void PaintLayeredBuffer(int targetDia)
        {
            if (IsDisposed || targetDia <= 0) return;
            try
            {
            int w = targetDia;
            int n = _options.Length;
            if (_layeredBuf == null || _layeredBuf.Width != w || _layeredBuf.Height != w)
            {
                if (_layeredBuf != null) _layeredBuf.Dispose();
                _layeredBuf = new Bitmap(w, w, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            }

            Bitmap bmp = _layeredBuf;
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.InterpolationMode = HasVideoLogo ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                    WheelTheme th = _theme ?? WheelTheme.CreateDefault();
                    int shapeId = _settings != null ? _settings.carkSekil : 1;
                    int frameStyle = (!IsFrameVisible) ? 5 : (_settings != null ? _settings.carkCerceveStil : 0);
                    float frameThick = _settings != null ? _settings.carkCerceveKalinlik : 3f;
                    string frameHex = _settings != null ? _settings.carkCerceveRenk : "";
                    Rectangle rect = new Rectangle(0, 0, w, w);

                    if (n > 0)
                    {
                        {
                            // Dis dilim halkasini onbellekten ciz -> video oynarken milisaniyede 0 takilma!
                            Bitmap ringBmp = EnsureWheelRingCache(w, th);
                            if (ringBmp != null) g.DrawImageUnscaled(ringBmp, 0, 0);

                            float hubOuter = Math.Min(WheelHubDiameter, Math.Max(36f, w - 96f));
                            if (ShouldDrawExactOriginalLogo())
                            {
                                RectangleF origRect = new RectangleF(
                                    w / 2f - hubOuter / 2f + 1f,
                                    w / 2f - hubOuter / 2f + 1f,
                                    Math.Max(12f, hubOuter - 2f),
                                    Math.Max(12f, hubOuter - 2f));
                                try { if (_logoImg != null) g.DrawImage(_logoImg, origRect); } catch { }
                            }
                            else
                            {
                                Image drawLogo = GetRenderLogo();
                                float hubFrameThick = frameThick;
                                float hubEdgePad = frameStyle == 5 ? 2f : Math.Max(2f, hubFrameThick * 0.45f + (frameStyle == 4 ? 7f : 1.5f));
                                if (hubEdgePad > hubOuter * 0.22f) hubEdgePad = hubOuter * 0.22f;
                                float hubShapeDia = Math.Max(12f, hubOuter - hubEdgePad * 2f);
                                RectangleF hubBounds = new RectangleF(w / 2f - hubShapeDia / 2f, w / 2f - hubShapeDia / 2f, hubShapeDia, hubShapeDia);
                                using (SolidBrush centerBg = new SolidBrush(th.CenterBg))
                                using (GraphicsPath hubPath = WheelTheme.CreateShapePath(shapeId, hubBounds))
                                {
                                    g.FillPath(centerBg, hubPath);
                                }
                                WheelTheme.DrawLogoInsideShape(g, drawLogo, shapeId, hubBounds, frameStyle, hubFrameThick);
                                // Acik cark orta cercevesini de onbellege al -> 0 gecikme!
                                int hubSide = Math.Max(48, (int)Math.Ceiling(hubOuter) + 16);
                                float cacheOffset = (hubSide - hubShapeDia) * 0.5f;
                                string hubKey = string.Format("{0}|{1}|{2:F2}|{3}|{4}|{5}|{6}|{7:F1}",
                                    shapeId, frameStyle, hubFrameThick, frameHex ?? "",
                                    th.CenterBg.ToArgb(), th.RingStart.ToArgb(), th.RingEnd.ToArgb(), hubOuter);
                                if (_hubFrameCache == null || _hubFrameKey != hubKey)
                                {
                                    Bitmap hf = new Bitmap(hubSide, hubSide, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                                    using (Graphics hg = Graphics.FromImage(hf))
                                    {
                                        hg.SmoothingMode = SmoothingMode.AntiAlias;
                                        hg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                        hg.Clear(Color.Transparent);
                                        WheelTheme.DrawWheelFrame(hg, shapeId, new RectangleF(cacheOffset, cacheOffset, hubShapeDia, hubShapeDia), th, frameStyle, hubFrameThick, frameHex);
                                    }
                                    Bitmap oldHf = _hubFrameCache;
                                    _hubFrameCache = hf;
                                    _hubFrameKey = hubKey;
                                    if (oldHf != null) oldHf.Dispose();
                                }
                                if (_hubFrameCache != null) g.DrawImageUnscaled(_hubFrameCache, (int)Math.Round(w / 2f - hubSide / 2f), (int)Math.Round(w / 2f - hubSide / 2f));
                            }
                        }
                    }
                    else
                    {
                        // Kapali halde: orijinal varsayilan logo+Kare+Gece/Mint ise gercek balon.png birebir cizilir
                        if (ShouldDrawExactOriginalLogo())
                        {
                            RectangleF origRect = new RectangleF(1f, 1f, Math.Max(12f, w - 2f), Math.Max(12f, w - 2f));
                            try { if (_logoImg != null) g.DrawImage(_logoImg, origRect); } catch { }
                        }
                        else
                        {
                            Image drawLogo = GetRenderLogo();
                            float edgePad = frameStyle == 5 ? 2f : Math.Max(2f, frameThick * 0.45f + (frameStyle == 4 ? 7f : 1.5f));
                            if (edgePad > w * 0.22f) edgePad = w * 0.22f;
                            RectangleF shapeBounds = new RectangleF(edgePad, edgePad, Math.Max(12f, w - edgePad * 2f), Math.Max(12f, w - edgePad * 2f));

                            using (GraphicsPath shapePath = WheelTheme.CreateShapePath(shapeId, shapeBounds))
                            using (SolidBrush bg = new SolidBrush(th.CenterBg))
                            {
                                // Hafif golge halkasi: acik veya koyu masaustunde balon keskin ayrilsin
                                using (Pen dropPen = new Pen(Color.FromArgb(46, 0, 0, 0), 3.0f))
                                {
                                    dropPen.LineJoin = LineJoin.Round;
                                    g.DrawPath(dropPen, shapePath);
                                }
                                g.FillPath(bg, shapePath);
                            }
                            WheelTheme.DrawLogoInsideShape(g, drawLogo, shapeId, shapeBounds, frameStyle, frameThick);
                            // Cerceveyi tek sefer onbellege al -> video oynarken 0 yeniden hesaplama!
                            Bitmap overlay = EnsureFrameOverlay(w, shapeId, th, frameStyle, frameThick, frameHex, shapeBounds);
                            if (overlay != null) g.DrawImageUnscaled(overlay, 0, 0);
                        }
                    }
                }
            }
            }
            catch { }
        }

        private void WatchTimer_Tick(object sender, EventArgs e)
        {
            try
            {
                // Oyun / tam ekran kontrolu tek merkezden (MainForm._gameMonitorTimer) yonetilir
                if (_gamePaused)
                {
                    if (_shortcutActive) CancelShortcut();
                    if (Visible) { _hiddenForFullscreen = true; Hide(); }
                    if (_videoTimer != null && _videoTimer.Enabled) _videoTimer.Stop();
                    _mouseDownPos = null;
                    if (_watchTimer.Interval != 1000) _watchTimer.Interval = 1000;
                    return;
                }
                if (_hiddenForFullscreen)
                {
                    _hiddenForFullscreen = false;
                    if (_owner != null && !_owner.IsDisposed && _owner.IsBalloonChecked) { Show(); Collapse(); }
                    UpdateVideoTimerState();
                }

                // Video logosu aktif ve balon gorunur oldugu halde timer durduysa kendini otomatik baslat
                if (HasVideoLogo && Visible && !_gamePaused && _videoTimer != null && !_videoTimer.Enabled)
                {
                    _videoTimer.Start();
                }

                // Sag-tik menusu acikken Ctrl+surukle kisayolu veya probe alani balonu bozmasin (cakisma onlemi)
                if (_wheelMenu != null && _wheelMenu.Visible)
                {
                    _mouseDownPos = null;
                    _startedInExplorer = false;
                    return;
                }

                bool leftDown = (NativeMethods.GetAsyncKeyState(0x01) & 0x8000) != 0;
                bool rightDown = (NativeMethods.GetAsyncKeyState(0x02) & 0x8000) != 0;
                bool anyMouseDown = leftDown || rightDown;
                bool ctrlDown = (NativeMethods.GetAsyncKeyState(0x11) & 0x8000) != 0;

                // Cark aciksa (surukleme kisayolundan veya dogrudan balon uzerine suruklemekten gelmis olsun):
                // fare tusu birakildiginda veya imlec carktan ciktiginda takili kalmadan otomatik kapat!
                if (_options.Length > 0)
                {
                    if (_watchTimer.Interval != 35) _watchTimer.Interval = 35;
                    if (!anyMouseDown)
                    {
                        _wheelOutsideTicks = 0;
                        if (++_wheelReleaseTicks >= 2)
                        {
                            bool wasShortcut = _shortcutActive;
                            _shortcutActive = false;
                            _probing = false;
                            _probeTicks = 0;
                            _mouseDownPos = null;
                            _startedInExplorer = false;
                            _rejected = false;
                            if (wasShortcut && (_owner == null || _owner.IsDisposed || !_owner.IsBalloonChecked)) Hide();
                            Collapse();
                        }
                        return;
                    }
                    _wheelReleaseTicks = 0;
                    if (!_shortcutActive)
                    {
                        Rectangle safeArea = Rectangle.Inflate(Bounds, 18, 18);
                        if (!safeArea.Contains(Cursor.Position))
                        {
                            if (++_wheelOutsideTicks >= 3)
                            {
                                Collapse();
                                return;
                            }
                        }
                        else
                        {
                            _wheelOutsideTicks = 0;
                        }
                    }
                    return;
                }

                bool ownerOk = (_owner != null && !_owner.IsDisposed);
                if (!ownerOk || (!_owner.ShortcutEnabled && !_shortcutActive))
                {
                    int offIv = AppSettings.LowRamModeEnabled ? 1000 : 600;
                    if (_watchTimer.Interval != offIv) _watchTimer.Interval = offIv;
                    return;
                }

                // Sifir gecikmeli Ctrl+Sol Tik algilama:
                // Ctrl basili oldugu anda 16 ms (~60 Hz) hizina cik, bosta iken dusuk CPU (55 ms / 90 ms)
                int idleIv = AppSettings.LowRamModeEnabled ? 90 : 55;
                int interval = (_shortcutActive || ctrlDown) ? 16 : idleIv;
                if (_watchTimer.Interval != interval) _watchTimer.Interval = interval;

                if (leftDown && (ctrlDown || _shortcutActive))
                {
                    Point pos = Cursor.Position;
                    _releaseTicks = 0;
                    if (!_mouseDownPos.HasValue)
                    {
                        _mouseDownPos = pos;
                        // Sürüklemenin başlangıç noktası yalnızca Dosya Gezgini veya Masaüstü ise izin ver
                        _startedInExplorer = NativeMethods.IsFileExplorerOrDesktopAt(pos);
                    }
                    int dist = Math.Abs(pos.X - _mouseDownPos.Value.X) + Math.Abs(pos.Y - _mouseDownPos.Value.Y);

                    if (_startedInExplorer && ctrlDown && dist > 8 && !_shortcutActive && !_owner.IsBusy && !_dragStart.HasValue && _owner.ShortcutEnabled && !_rejected)
                    {
                        _shortcutActive = true;
                        _probing = true;
                        _probeTicks = 0;
                        _options = new string[0];
                        _hoverSlice = -1;
                        ShowProbeArea(pos);
                    }
                    // ~0.9 saniye içinde gerçek bir dosya sürüklemesi (DragEnter) gelmezse boş alanda vazgeç
                    if (_probing)
                    {
                        _probeTicks++;
                        if (_probeTicks > 55)
                        {
                            CancelShortcut();
                        }
                        else
                        {
                            NativeMethods.SetWindowPos(Handle, NativeMethods.HWND_TOPMOST, pos.X - 60, pos.Y - 60, 120, 120,
                                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
                        }
                    }
                }
                else
                {
                    _mouseDownPos = null;
                    _startedInExplorer = false;
                    _rejected = false;
                    if (_shortcutActive && ++_releaseTicks >= 3)
                    {
                        _shortcutActive = false;
                        _probing = false;
                        _probeTicks = 0;
                        if (_owner == null || _owner.IsDisposed || !_owner.IsBalloonChecked) Hide();
                        Collapse();
                    }
                }
            }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_watchTimer != null)
                {
                    _watchTimer.Stop();
                    _watchTimer.Dispose();
                }
                if (_videoTimer != null)
                {
                    _videoTimer.Stop();
                    _videoTimer.Dispose();
                }
                if (_currentVideoFrameBmp != null) _currentVideoFrameBmp.Dispose();
                if (_layeredBuf != null) _layeredBuf.Dispose();
                if (_frameOverlayCache != null) _frameOverlayCache.Dispose();
                if (_wheelRingCache != null) _wheelRingCache.Dispose();
                if (_hubFrameCache != null) _hubFrameCache.Dispose();
                if (_probeBuf != null) _probeBuf.Dispose();
                if (_wheelMenu != null) _wheelMenu.Dispose();
                if (_themedLogoCache != null) _themedLogoCache.Dispose();
                if (_logoImg != null) _logoImg.Dispose();
                if (_wheelSliceFont != null) _wheelSliceFont.Dispose();
                if (_wheelBigFont != null) _wheelBigFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
