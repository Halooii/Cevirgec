using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Cevirgec
{
    internal sealed class DarkProgressBar : Control
    {
        private int _value;
        private int _maximum = 100;
        public int Maximum { get { return _maximum; } set { _maximum = Math.Max(1, value); if (_value > _maximum) _value = _maximum; Invalidate(); } }
        public int Value { get { return _value; } set { _value = Math.Max(0, Math.Min(_maximum, value)); Invalidate(); } }

        public DarkProgressBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            BackColor = DarkUi.ListBg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            int w = Width, h = Height;
            if (w <= 0 || h <= 0) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int r = Math.Max(2, Math.Min(h, 8));
            using (GraphicsPath track = new GraphicsPath())
            {
                track.AddArc(0, 0, r, r, 180, 90);
                track.AddArc(w - r - 1, 0, r, r, 270, 90);
                track.AddArc(w - r - 1, h - r - 1, r, r, 0, 90);
                track.AddArc(0, h - r - 1, r, r, 90, 90);
                track.CloseFigure();

                using (SolidBrush bg = new SolidBrush(DarkUi.Surface))
                    e.Graphics.FillPath(bg, track);
                using (Pen border = new Pen(DarkUi.Border, 1f))
                    e.Graphics.DrawPath(border, track);

                if (_maximum > 0 && _value > 0)
                {
                    int fw = Math.Max(r, Math.Min(w, (int)Math.Round(w * ((double)_value / _maximum))));
                    GraphicsState st = e.Graphics.Save();
                    try
                    {
                        e.Graphics.SetClip(track);
                        using (LinearGradientBrush fg = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, fw), Math.Max(1, h)), DarkUi.Cyan, DarkUi.Accent, 0f))
                            e.Graphics.FillRectangle(fg, 0, 0, fw, h);
                    }
                    finally { e.Graphics.Restore(st); }
                }
            }
        }
    }

    internal sealed class MainForm : Form
    {
        private sealed class ActiveJob
        {
            public Process Proc;
            public ListViewItem Row;
            public string OutputPath;
            public Task<string> ErrTask;
            public string ProgressFile;
            public double MediaDuration;
        }

        private Color _bgColor { get { return DarkUi.Bg; } }
        private Color _surfaceColor { get { return DarkUi.Surface; } }
        private Color _listBgColor { get { return DarkUi.ListBg; } }
        private Color _textColor { get { return DarkUi.Text; } }
        private Color _mutedColor { get { return DarkUi.Muted; } }
        private Color _accentColor { get { return DarkUi.Accent; } }

        private readonly AppSettings _settings;
        private readonly bool _hasTouch;
        private readonly NativeMethods.ConversionJobThrottle _jobThrottle;

        // UI Controls
        private Panel _sectionBar, _contentHost, _panelConverter;
        private Button _tabBtnConverter, _tabBtnYoutube, _btnGuide;
        private Label _lblRamStatus;
        private int _activeSection; // 0 = Donusturucu, 1 = YouTube Indir
        private YouTubePanel _ytPanel;
        private ToolTip _wheelTip;

        private ListView _list;
        private ComboBox _cbFormat, _cbPdfMode, _cbSort;
        private NumericUpDown _numQuality, _numMaxW, _numParallel;
        private CheckBox _chkStripMeta, _chkBalloon, _chkGamePause, _chkAutoStart;
        private TextBox _txtOutDir;
        private Button _btnPickDir, _btnBeside, _btnOpenLast, _btnAdd, _btnAddFolder, _btnRemove, _btnClear, _btnQuit, _btnStart, _btnStudio, _btnMerge, _btnCrop, _btnWheelLogo, _btnWheelReset, _btnAiCheck, _btnSettings;
        private DarkProgressBar _progress;
        private Label _lblSummary, _lblTools, _lblEmpty, _lblTitle, _lblSub;
        private PictureBox _pbHeader;
        private NotifyIcon _tray;
        private ImageList _rowHeight;
        private ContextMenuStrip _listMenu, _trayMenu;

        private BalloonForm _balloon;
        private StudioForm _studio;
        private MergeForm _mergeForm;
        private CropForm _cropForm;
        private SettingsForm _settingsForm;
        private AiCheckDialog _aiDialog;
        private MediaPptxDialog _mediaPptxDialog;

        // State
        private readonly Dictionary<string, int> _addOrder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly List<ActiveJob> _pool = new List<ActiveJob>();
        private readonly HashSet<string> _reservedOutputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly System.Windows.Forms.Timer _queueTimer;
        private readonly System.Windows.Forms.Timer _ipcTimer;
        private readonly System.Windows.Forms.Timer _gameMonitorTimer;
        private readonly System.Windows.Forms.Timer _ramTimer;

        private bool _inGamePause;
        private int _gameEnterConfirmTicks;
        private int _gameExitConfirmTicks;
        private int _idleTrimTicks;

        private bool _isBusy;
        private bool _exiting;
        private int _curIndex;
        private int _okCount;
        private double _doneWeight;
        private double _totalWeight;
        private Stopwatch _watch;
        private DateTime? _pausedAt;
        private Process _singleProc;
        private string _singleOutput;
        private Task<string> _singleErrTask;
        private DateTime? _singleDeadline;
        private string _singleProgressFile;
        private double _singleMediaDur;
        private string _singleTempCover;
        private string _officeTracePath;
        private bool _forceOfficeKill;
        private string _lastOutputPath;
        private string _batchCustomName = "";
        private bool _startupUpdateChecked;
        private bool _guidePromptShown;

        public bool ShortcutEnabled { get; private set; }
        public bool IsBusy { get { return _isBusy; } }
        public bool IsBalloonChecked { get { return _chkBalloon != null && _chkBalloon.Checked; } }
        public string OutputFolder { get { return _txtOutDir != null ? _txtOutDir.Text : ""; } }

        public MainForm(string[] initialFiles, bool startHidden)
        {
            _settings = AppSettings.Load();
            DarkUi.ApplyThemeFromSettings(_settings);
            L.SetLanguage(_settings.dil);
            _hasTouch = NativeMethods.HasTouchScreen();
            _jobThrottle = new NativeMethods.ConversionJobThrottle();
            ShortcutEnabled = _settings.kisayolAcik;

            Text = "Çevirgeç";
            ClientSize = new Size(912, 676);
            MinimumSize = new Size(880, 704);
            StartPosition = FormStartPosition.CenterScreen;
            AllowDrop = true;
            DoubleBuffered = true;
            BackColor = _bgColor;
            ForeColor = _textColor;
            Font = new Font("Segoe UI", 9.5f);

            Icon appIcon = AppTools.LoadAppIcon();
            if (appIcon != null) Icon = appIcon;

            BuildUi();
            ApplySettingsToUi();
            BuildTrayAndSubforms();
            ApplyLanguage();

            _queueTimer = new System.Windows.Forms.Timer { Interval = 100 };
            _queueTimer.Tick += QueueTimer_Tick;

            _ipcTimer = new System.Windows.Forms.Timer { Interval = _settings.ramTasarruf ? 500 : 350 };
            _ipcTimer.Tick += IpcTimer_Tick;
            _ipcTimer.Start();

            _gameMonitorTimer = new System.Windows.Forms.Timer { Interval = 1500 };
            _gameMonitorTimer.Tick += GameMonitorTimer_Tick;
            _gameMonitorTimer.Start();

            _ramTimer = new System.Windows.Forms.Timer { Interval = _settings.ramTasarruf ? 12000 : 6000 };
            _ramTimer.Tick += delegate { UpdateRamPill(); };
            ApplyRamSaverInternal(_settings.ramTasarruf);

            try { if (File.Exists(AppSettings.QueuePath)) File.Delete(AppSettings.QueuePath); } catch { }

            // Dokunmatik ekran ilk kez algılandığında balonu aç
            if (_hasTouch && !_settings.dokunGoruldu)
            {
                _chkBalloon.Checked = true;
                _settings.dokunGoruldu = true;
            }
            else
            {
                _chkBalloon.Checked = _settings.balonAcik;
            }

            if (initialFiles != null && initialFiles.Length > 0) AddFiles(initialFiles);

            // Windows acilis kisayolu (shell:startup icinde tek bir kisayol tutar)
            StartupShortcut.Apply(_settings.otoBaslat);

            Shown += delegate
            {
                NativeMethods.ApplyDarkTitleBar(Handle);
                BeginInvoke(new Action(delegate
                {
                    NativeMethods.TrimWorkingSetLight();
                    UpdateRamPill();
                    if (_settings != null && !_guidePromptShown && Visible && !IsDisposed)
                    {
                        _guidePromptShown = true;
                        string curVer = AppUpdater.GetCurrentVersionText();
                        bool isUpgrade = AppSettings.HadExistingSettingsFileOnBoot &&
                            !string.Equals(_settings.sonGorulenSurum ?? "", curVer, StringComparison.OrdinalIgnoreCase);

                        if (isUpgrade)
                        {
                            _settings.sonGorulenSurum = curVer;
                            _settings.rehberGoruldu = true;
                            _settings.Save();
                            OpenReleaseNotes(this, true);
                        }
                        else if (!_settings.rehberGoruldu)
                        {
                            _settings.sonGorulenSurum = curVer;
                            _settings.Save();
                            OpenOnboardingGuide(this);
                        }
                    }
                }));
                if (_settings != null && _settings.otoGuncelleme && !_startupUpdateChecked)
                {
                    _startupUpdateChecked = true;
                    Task.Run(delegate
                    {
                        try
                        {
                            Thread.Sleep(5000);
                            if (IsDisposed || _exiting) return;
                            UpdateCheckResult r = AppUpdater.CheckSync();
                            if (r != null && r.Success && r.HasUpdate && !IsDisposed && !_exiting && IsHandleCreated)
                            {
                                BeginInvoke(new Action(delegate
                                {
                                    if (!IsDisposed && !_exiting && !IsGameOrFullscreen())
                                        ShowUpdatePrompt(r, this);
                                }));
                            }
                        }
                        catch { }
                    });
                }
            };
            if (!startHidden) ShowMainWindow();
            else NativeMethods.TrimWorkingSet(true);
        }

        private T AddCtrl<T>(int x, int y, int w, int h, string text, AnchorStyles anchor) where T : Control, new()
        {
            return AddCtrlTo<T>(this, x, y, w, h, text, anchor);
        }

        private T AddCtrlTo<T>(Control parent, int x, int y, int w, int h, string text, AnchorStyles anchor) where T : Control, new()
        {
            T c = new T();
            c.Left = x; c.Top = y; c.Width = w; c.Height = h;
            if (!(c is NumericUpDown)) c.Text = text;
            if (anchor != AnchorStyles.None) c.Anchor = anchor;
            parent.Controls.Add(c);
            return c;
        }

        private void EnsureYouTubePanel()
        {
            if (_ytPanel != null && !_ytPanel.IsDisposed) return;
            _ytPanel = new YouTubePanel(this, _settings);
            _ytPanel.Dock = DockStyle.Fill;
            _ytPanel.Visible = false;
            _contentHost.Controls.Add(_ytPanel);
            _ytPanel.ApplyLanguage();
        }

        private void SelectMainSection(int idx)
        {
            _activeSection = (idx == 1) ? 1 : 0;
            if (_activeSection == 1) EnsureYouTubePanel();
            if (_panelConverter != null) _panelConverter.Visible = (_activeSection == 0);
            if (_ytPanel != null)
            {
                _ytPanel.Visible = (_activeSection == 1);
                if (_activeSection == 1)
                {
                    _ytPanel.BringToFront();
                    _ytPanel.RefreshToolStatus();
                }
                else if (AppSettings.LowRamModeEnabled && !_ytPanel.IsBusy)
                {
                    _ytPanel.TrimMemoryForRamSaver();
                    NativeMethods.TrimWorkingSetLight();
                }
            }
            if (_cbSort != null) _cbSort.Enabled = (_activeSection == 0);
            StyleSectionButtons();
        }

        private void StyleSectionButtons()
        {
            if (_tabBtnConverter == null || _tabBtnYoutube == null) return;
            Color activeBg = DarkUi.Blend(_surfaceColor, DarkUi.Cyan, 0.22);
            _tabBtnConverter.BackColor = (_activeSection == 0) ? activeBg : _surfaceColor;
            _tabBtnConverter.ForeColor = (_activeSection == 0) ? (DarkUi.IsLight ? DarkUi.Text : DarkUi.Accent) : _mutedColor;
            _tabBtnYoutube.BackColor = (_activeSection == 1) ? activeBg : _surfaceColor;
            _tabBtnYoutube.ForeColor = (_activeSection == 1) ? (DarkUi.IsLight ? DarkUi.Text : DarkUi.Accent) : _mutedColor;
            _tabBtnConverter.Invalidate();
            _tabBtnYoutube.Invalidate();
        }

        private void UpdateRamPill()
        {
            if (_lblRamStatus == null || IsDisposed || !Visible) return;
            double mb = NativeMethods.GetCurrentMemoryMb();
            bool gOn = (_chkGamePause != null && _chkGamePause.Checked);
            string gTxt = gOn
                ? L.T("Oyun Koruması: Açık", "Game Guard: On")
                : L.T("Oyun Koruması: Kapalı", "Game Guard: Off");
            string rTag = AppSettings.LowRamModeEnabled ? L.T("  ·  Tasarruf Modu", "  ·  Saver Mode") : "";
            string trimTxt = L.T("Temizle", "Trim");
            _lblRamStatus.Text = string.Format("RAM: {0:0} MB{1}  ·  {2}  ({3})", mb, rTag, gTxt, trimTxt);
        }

        public void ApplyLanguage()
        {
            L.ApplyToControl(this);
            if (_trayMenu != null) { L.ApplyToMenu(_trayMenu); DarkUi.RefreshMenuStyle(_trayMenu, null); }
            if (_listMenu != null) { L.ApplyToMenu(_listMenu); DarkUi.RefreshMenuStyle(_listMenu, null); }
            if (_balloon != null && !_balloon.IsDisposed) _balloon.ApplyLanguage();
            if (_ytPanel != null && !_ytPanel.IsDisposed) _ytPanel.ApplyLanguage();
            if (_studio != null && !_studio.IsDisposed) _studio.ApplyLanguage();
            if (_mergeForm != null && !_mergeForm.IsDisposed) _mergeForm.ApplyLanguage();
            if (_cropForm != null && !_cropForm.IsDisposed) _cropForm.ApplyLanguage();
            UpdateToolsLabel();
            UpdateRamPill();
            Invalidate(true);
        }

        private void UpdateToolsLabel()
        {
            if (_lblTools == null || _lblTools.IsDisposed) return;
            bool hasPdf = ConversionEngine.IsWinRtPdfAvailable() || !string.IsNullOrEmpty(AppTools.Ghostscript) || !string.IsNullOrEmpty(AppTools.Pdftoppm);
            string okTxt = L.T("var", "ok");
            string noTxt = L.T("yok", "missing");
            _lblTools.Text = string.Format("ImageMagick: {0}  FFmpeg: {1}  yt-dlp: {2}\nqpdf: {3}   PDF: {4}   LO: {5}",
                !string.IsNullOrEmpty(AppTools.Magick) ? okTxt : noTxt,
                !string.IsNullOrEmpty(AppTools.Ffmpeg) ? okTxt : noTxt,
                !string.IsNullOrEmpty(AppTools.YtDlp) ? okTxt : noTxt,
                !string.IsNullOrEmpty(AppTools.Qpdf) ? okTxt : noTxt,
                hasPdf ? okTxt : noTxt,
                !string.IsNullOrEmpty(AppTools.LibreOffice) ? okTxt : noTxt);
        }

        public void AttachToJobThrottle(Process proc)
        {
            if (_jobThrottle != null && proc != null)
                _jobThrottle.AttachProcess(proc);
        }

        private void BuildUi()
        {
            _pbHeader = AddCtrl<PictureBox>(12, 10, 50, 50, "", AnchorStyles.Top | AnchorStyles.Left);
            _pbHeader.SizeMode = PictureBoxSizeMode.Zoom;
            Bitmap hdrImg = AppTools.LoadAssetBitmap("balon.png");
            if (hdrImg != null) _pbHeader.Image = hdrImg;

            _lblTitle = AddCtrl<Label>(68, 8, 162, 32, "Çevirgeç", AnchorStyles.Top | AnchorStyles.Left);
            _lblTitle.Font = new Font("Segoe UI Semibold", 17f);
            _lblTitle.AutoSize = false;

            _lblSub = AddCtrl<Label>(70, 40, 208, 20, "Bırakın, dönüştürün. Çift tık: düzenle.", AnchorStyles.Top | AnchorStyles.Left);
            _lblSub.ForeColor = _mutedColor;
            _lblSub.AutoSize = false;
            _lblSub.AutoEllipsis = true;

            _btnAiCheck = AddCtrl<Button>(288, 17, 92, 36, "AI Doğrula", AnchorStyles.Top | AnchorStyles.Right);
            _btnSettings = AddCtrl<Button>(386, 17, 76, 36, "Ayarlar", AnchorStyles.Top | AnchorStyles.Right);

            _cbSort = AddCtrl<DarkComboBox>(468, 21, 140, 28, "", AnchorStyles.Top | AnchorStyles.Right);
            _cbSort.Items.AddRange(new object[] { "Sıra: otomatik", "Sıra: ada göre", "Sıra: tarihe göre", "Sıra: eklediğim gibi" });
            _cbSort.SelectedIndex = 0;

            _btnCrop = AddCtrl<Button>(614, 17, 94, 36, "Sayfa Kırp", AnchorStyles.Top | AnchorStyles.Right);
            _btnMerge = AddCtrl<Button>(714, 17, 90, 36, "Birleştir", AnchorStyles.Top | AnchorStyles.Right);
            _btnStudio = AddCtrl<Button>(810, 17, 90, 36, "Stüdyo", AnchorStyles.Top | AnchorStyles.Right);

            // Bölüm seçici çubuk (Dosya Dönüştürücü | YouTube HD MP4/MP3 İndir)
            _sectionBar = new Panel
            {
                Left = 12, Top = 66, Width = 888, Height = 36,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = _bgColor
            };
            _sectionBar.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen line = new Pen(DarkUi.Border, 1f))
                    e.Graphics.DrawLine(line, 0, _sectionBar.Height - 1, _sectionBar.Width, _sectionBar.Height - 1);
            };
            Controls.Add(_sectionBar);

            _tabBtnConverter = AddCtrlTo<Button>(_sectionBar, 0, 1, 186, 33, "Dosya Dönüştürücü", AnchorStyles.Top | AnchorStyles.Left);
            _tabBtnConverter.Font = new Font("Segoe UI Semibold", 9.3f);
            _tabBtnConverter.Paint += delegate(object s, PaintEventArgs e)
            {
                if (_activeSection == 0)
                {
                    using (SolidBrush br = new SolidBrush(DarkUi.Accent))
                        e.Graphics.FillRectangle(br, 0, _tabBtnConverter.Height - 3, _tabBtnConverter.Width, 3);
                }
            };
            _tabBtnConverter.Click += delegate { SelectMainSection(0); };

            _tabBtnYoutube = AddCtrlTo<Button>(_sectionBar, 194, 1, 248, 33, "YouTube İndir (HD MP4 / MP3)", AnchorStyles.Top | AnchorStyles.Left);
            _tabBtnYoutube.Font = new Font("Segoe UI Semibold", 9.3f);
            _tabBtnYoutube.Paint += delegate(object s, PaintEventArgs e)
            {
                if (_activeSection == 1)
                {
                    using (SolidBrush br = new SolidBrush(DarkUi.Accent))
                        e.Graphics.FillRectangle(br, 0, _tabBtnYoutube.Height - 3, _tabBtnYoutube.Width, 3);
                }
            };
            _tabBtnYoutube.Click += delegate { SelectMainSection(1); };

            _btnGuide = AddCtrlTo<Button>(_sectionBar, 450, 3, 86, 28, "? Rehber", AnchorStyles.Top | AnchorStyles.Left);
            _btnGuide.Font = new Font("Segoe UI Semibold", 8.5f);
            _btnGuide.Click += delegate { OpenOnboardingGuide(this); };

            _lblRamStatus = AddCtrlTo<Label>(_sectionBar, 542, 7, 346, 22, "RAM: — MB  ·  Oyun Koruması: Açık", AnchorStyles.Top | AnchorStyles.Right);
            _lblRamStatus.TextAlign = ContentAlignment.MiddleRight;
            _lblRamStatus.ForeColor = _mutedColor;
            _lblRamStatus.Font = new Font("Segoe UI", 8.2f);
            _lblRamStatus.Cursor = Cursors.Hand;
            _lblRamStatus.Click += delegate
            {
                double before = NativeMethods.GetCurrentMemoryMb();
                NativeMethods.TrimWorkingSet(true);
                double after = NativeMethods.GetCurrentMemoryMb();
                UpdateRamPill();
                if (_lblSummary != null && !_isBusy)
                    _lblSummary.Text = string.Format(L.T("RAM temizlendi: {0:0} MB → {1:0} MB", "RAM trimmed: {0:0} MB → {1:0} MB"), before, after);
            };

            // İçerik alanı
            _contentHost = new Panel
            {
                Left = 0, Top = 106, Width = 912, Height = 570,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = _bgColor
            };
            Controls.Add(_contentHost);

            _panelConverter = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = _bgColor
            };
            _contentHost.Controls.Add(_panelConverter);

            _list = AddCtrlTo<ListView>(_panelConverter, 12, 4, 620, 424, "", AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right);
            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.ShowItemToolTips = true;
            _list.BorderStyle = BorderStyle.None;
            _list.BackColor = _listBgColor;
            _list.ForeColor = _textColor;
            _list.HeaderStyle = ColumnHeaderStyle.None;
            _list.Columns.Add("Dosya", 330);
            _list.Columns.Add("Boyut", 84);
            _list.Columns.Add("Durum", 184);
            _rowHeight = new ImageList();
            _rowHeight.ImageSize = new Size(1, 30);
            _list.SmallImageList = _rowHeight;
            DarkUi.ApplyDarkScrollbar(_list);

            _lblEmpty = new Label
            {
                Left = 24, Top = 172, Width = 524, Height = 56,
                Anchor = AnchorStyles.None,
                AllowDrop = true,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = _listBgColor,
                ForeColor = _mutedColor,
                Text = "Dosyaları buraya sürükleyip bırakın\r\nveya alttaki 'Dosya ekle' düğmesini kullanın."
            };
            _lblEmpty.DragEnter += delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop) && !_isBusy) e.Effect = DragDropEffects.Copy;
            };
            _lblEmpty.DragDrop += delegate(object s, DragEventArgs e)
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && !_isBusy) AddFiles(files);
            };
            _panelConverter.Controls.Add(_lblEmpty);
            _lblEmpty.BringToFront();

            AddCtrlTo<Label>(_panelConverter, 648, 4, 252, 18, "Hedef biçim", AnchorStyles.Top | AnchorStyles.Right);
            _cbFormat = AddCtrlTo<DarkComboBox>(_panelConverter, 648, 24, 252, 28, "", AnchorStyles.Top | AnchorStyles.Right);
            _cbFormat.Items.AddRange(new object[] {
                "png", "jpg", "webp", "bmp", "tiff", "gif", "ico", "jpeg",
                "pdf", "Düzenlenebilir PDF", "Tek PDF", "docx", "pptx",
                "PDF küçült", "PDF şifrele", "Metni kopyala",
                "mp4", "mp3", "wav", "zip", "Video küçült", "Arka planı sil"
            });

            AddCtrlTo<Label>(_panelConverter, 648, 60, 252, 18, "Kalite (jpg / webp)", AnchorStyles.Top | AnchorStyles.Right);
            _numQuality = AddCtrlTo<NumericUpDown>(_panelConverter, 648, 80, 252, 26, "", AnchorStyles.Top | AnchorStyles.Right);
            _numQuality.Minimum = 1; _numQuality.Maximum = 100; _numQuality.Value = 90;

            AddCtrlTo<Label>(_panelConverter, 648, 114, 252, 18, "En fazla genişlik (0 = aynı kalsın)", AnchorStyles.Top | AnchorStyles.Right);
            _numMaxW = AddCtrlTo<NumericUpDown>(_panelConverter, 648, 134, 252, 26, "", AnchorStyles.Top | AnchorStyles.Right);
            _numMaxW.Maximum = 20000;

            _chkStripMeta = AddCtrlTo<CheckBox>(_panelConverter, 648, 166, 252, 24, "Konum ve çekim bilgilerini sil", AnchorStyles.Top | AnchorStyles.Right);

            AddCtrlTo<Label>(_panelConverter, 648, 196, 252, 18, "PDF / Word → PPTX aktarım biçimi", AnchorStyles.Top | AnchorStyles.Right);
            _cbPdfMode = AddCtrlTo<DarkComboBox>(_panelConverter, 648, 216, 252, 28, "", AnchorStyles.Top | AnchorStyles.Right);
            _cbPdfMode.Items.AddRange(new object[] { "Birebir sayfa görselleri", "Düzenlenebilir aktarım (LibreOffice)" });
            _cbPdfMode.SelectedIndex = 0;

            AddCtrlTo<Label>(_panelConverter, 648, 252, 252, 18, "Kayıt yeri (boş = dosyanın yanı)", AnchorStyles.Top | AnchorStyles.Right);
            _txtOutDir = AddCtrlTo<TextBox>(_panelConverter, 648, 272, 252, 26, "", AnchorStyles.Top | AnchorStyles.Right);
            _txtOutDir.ReadOnly = true;

            _btnPickDir = AddCtrlTo<Button>(_panelConverter, 648, 304, 122, 28, "Klasör seç", AnchorStyles.Top | AnchorStyles.Right);
            _btnBeside = AddCtrlTo<Button>(_panelConverter, 778, 304, 122, 28, "Dosyanın yanı", AnchorStyles.Top | AnchorStyles.Right);
            _btnOpenLast = AddCtrlTo<Button>(_panelConverter, 648, 338, 252, 28, "Son çıktının klasörünü aç", AnchorStyles.Top | AnchorStyles.Right);
            _btnOpenLast.Enabled = false;

            _chkBalloon = AddCtrlTo<CheckBox>(_panelConverter, 648, 371, 134, 22, "Yüzen balon", AnchorStyles.Top | AnchorStyles.Right);
            _btnWheelLogo = AddCtrlTo<Button>(_panelConverter, 786, 368, 82, 26, "Çark logosu", AnchorStyles.Top | AnchorStyles.Right);
            _btnWheelLogo.Font = new Font("Segoe UI", 8.2f);
            _btnWheelReset = AddCtrlTo<Button>(_panelConverter, 872, 368, 28, 26, "↺", AnchorStyles.Top | AnchorStyles.Right);
            _btnWheelReset.Font = new Font("Segoe UI", 9.5f);
            _wheelTip = new ToolTip();
            _wheelTip.SetToolTip(_btnWheelLogo, "Yüzen çarkın logosunu değiştir (Resim veya 15 sn Video Döngüsü). Boyut ve tema için üstteki 'Ayarlar' düğmesini kullanın.");
            _wheelTip.SetToolTip(_btnWheelReset, "Çark logosunu varsayılana döndür.");

            _lblTools = AddCtrlTo<Label>(_panelConverter, 648, 396, 252, 34, "", AnchorStyles.Top | AnchorStyles.Right);
            _lblTools.ForeColor = _mutedColor;
            _lblTools.Font = new Font("Segoe UI", 8.0f);
            UpdateToolsLabel();

            _btnAdd = AddCtrlTo<Button>(_panelConverter, 12, 444, 96, 34, "Dosya ekle", AnchorStyles.Bottom | AnchorStyles.Left);
            _btnAddFolder = AddCtrlTo<Button>(_panelConverter, 114, 444, 104, 34, "Klasör ekle", AnchorStyles.Bottom | AnchorStyles.Left);
            _btnRemove = AddCtrlTo<Button>(_panelConverter, 224, 444, 110, 34, "Seçileni çıkar", AnchorStyles.Bottom | AnchorStyles.Left);
            _btnClear = AddCtrlTo<Button>(_panelConverter, 340, 444, 88, 34, "Temizle", AnchorStyles.Bottom | AnchorStyles.Left);
            _btnQuit = AddCtrlTo<Button>(_panelConverter, 434, 444, 126, 34, "Tamamen kapat", AnchorStyles.Bottom | AnchorStyles.Left);

            _btnStart = AddCtrlTo<Button>(_panelConverter, 648, 436, 252, 44, "Dönüştür", AnchorStyles.Bottom | AnchorStyles.Right);
            _progress = AddCtrlTo<DarkProgressBar>(_panelConverter, 12, 490, 888, 8, "", AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right);
            _lblSummary = AddCtrlTo<Label>(_panelConverter, 12, 504, 888, 20, "", AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right);
            _lblSummary.ForeColor = _mutedColor;

            AddCtrlTo<Label>(_panelConverter, 12, 535, 206, 22, "Aynı anda işlem (0 = oto)", AnchorStyles.Bottom | AnchorStyles.Left);
            _numParallel = AddCtrlTo<NumericUpDown>(_panelConverter, 220, 532, 58, 26, "", AnchorStyles.Bottom | AnchorStyles.Left);
            _numParallel.Maximum = 64;

            _chkGamePause = AddCtrlTo<CheckBox>(_panelConverter, 292, 532, 286, 26, "Tam ekran oyun açılınca duraklat", AnchorStyles.Bottom | AnchorStyles.Left);
            _chkGamePause.Checked = true;
            _chkGamePause.CheckedChanged += delegate { UpdateRamPill(); };

            _chkAutoStart = AddCtrlTo<CheckBox>(_panelConverter, 636, 532, 264, 26, "Windows açılışında başlat", AnchorStyles.Bottom | AnchorStyles.Right);
            _chkAutoStart.Checked = true;

            // Modern koyu tema + özel çizimli ComboBox + yuvarlak düğme köşeleri
            List<Control> styledCtrls = new List<Control>();
            foreach (Control k in Controls) styledCtrls.Add(k);
            foreach (Control k in _panelConverter.Controls) styledCtrls.Add(k);
            foreach (Control k in _sectionBar.Controls) styledCtrls.Add(k);
            foreach (Control k in styledCtrls)
            {
                Button b = k as Button;
                if (b != null)
                {
                    b.FlatStyle = FlatStyle.Flat;
                    b.FlatAppearance.BorderSize = 0;
                    b.Cursor = Cursors.Hand;
                    b.BackColor = _surfaceColor;
                    b.ForeColor = _textColor;
                    if (b != _tabBtnConverter && b != _tabBtnYoutube)
                        ApplyRoundedCorners(b, 10);
                }
                ComboBox cb = k as ComboBox;
                if (cb != null && !(cb is DarkComboBox))
                {
                    StyleDarkComboBox(cb);
                }
                if (k is TextBox || k is NumericUpDown)
                {
                    k.BackColor = _surfaceColor;
                    k.ForeColor = _textColor;
                    TextBox tb = k as TextBox;
                    if (tb != null) tb.BorderStyle = BorderStyle.FixedSingle;
                    NumericUpDown nu = k as NumericUpDown;
                    if (nu != null) nu.BorderStyle = BorderStyle.FixedSingle;
                }
            }

            _btnStart.BackColor = _accentColor;
            _btnStart.ForeColor = DarkUi.Current.AccentText;
            _btnStart.Font = new Font("Segoe UI Semibold", 11f);
            _btnStudio.BackColor = _accentColor;
            _btnStudio.ForeColor = DarkUi.Current.AccentText;
            _btnStudio.Font = new Font("Segoe UI Semibold", 9.5f);
            _btnCrop.BackColor = DarkUi.Blend(_surfaceColor, DarkUi.Accent, 0.22);
            _btnCrop.ForeColor = DarkUi.IsLight ? DarkUi.Text : DarkUi.Blend(DarkUi.Accent, Color.White, 0.45);
            _btnCrop.Font = new Font("Segoe UI Semibold", 9.5f);
            _btnMerge.BackColor = DarkUi.Blend(_surfaceColor, DarkUi.Cyan, 0.22);
            _btnMerge.ForeColor = DarkUi.IsLight ? DarkUi.Text : DarkUi.Blend(DarkUi.Cyan, Color.White, 0.45);
            _btnMerge.Font = new Font("Segoe UI Semibold", 9.5f);
            _btnAiCheck.BackColor = DarkUi.Blend(_surfaceColor, DarkUi.Cyan, 0.16);
            _btnAiCheck.ForeColor = DarkUi.IsLight ? DarkUi.Text : DarkUi.Blend(DarkUi.Cyan, Color.White, 0.50);
            _btnAiCheck.Font = new Font("Segoe UI Semibold", 9.0f);
            _btnSettings.Font = new Font("Segoe UI Semibold", 9.0f);
            _btnQuit.BackColor = DarkUi.IsLight ? Color.FromArgb(248, 228, 232) : Color.FromArgb(32, 26, 36);
            _btnQuit.ForeColor = DarkUi.IsLight ? Color.FromArgb(148, 42, 58) : Color.FromArgb(220, 175, 180);

            _btnOpenLast.Paint += delegate(object s, PaintEventArgs e)
            {
                if (_btnOpenLast.Enabled) return;
                Color disBg = DarkUi.Blend(_bgColor, _surfaceColor, 0.55);
                using (SolidBrush br = new SolidBrush(disBg))
                    e.Graphics.FillRectangle(br, _btnOpenLast.ClientRectangle);
                TextRenderer.DrawText(e.Graphics, _btnOpenLast.Text, _btnOpenLast.Font,
                    _btnOpenLast.ClientRectangle, _mutedColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            };
            _btnOpenLast.EnabledChanged += delegate
            {
                Color disBg = DarkUi.Blend(_bgColor, _surfaceColor, 0.55);
                _btnOpenLast.BackColor = _btnOpenLast.Enabled ? _surfaceColor : disBg;
                _btnOpenLast.ForeColor = _btnOpenLast.Enabled ? _textColor : _mutedColor;
                _btnOpenLast.Invalidate();
            };
            _btnOpenLast.BackColor = DarkUi.Blend(_bgColor, _surfaceColor, 0.55);
            _btnOpenLast.ForeColor = _mutedColor;

            SelectMainSection(0);
            UpdateRamPill();

            // Empty placeholder hint konumu
            Resize += delegate { CenterEmptyHint(); };
            CenterEmptyHint();

            WireMainEvents();
        }

        private void CenterEmptyHint()
        {
            if (_lblEmpty == null || _list == null) return;
            _lblEmpty.Left = _list.Left + (_list.Width - _lblEmpty.Width) / 2;
            _lblEmpty.Top = _list.Top + (_list.Height - _lblEmpty.Height) / 2;
        }

        private void UpdateEmptyHint()
        {
            if (_lblEmpty != null && _list != null)
                _lblEmpty.Visible = (_list.Items.Count == 0);
        }

        private void StyleDarkComboBox(ComboBox cb)
        {
            cb.FlatStyle = FlatStyle.Flat;
            cb.BackColor = _surfaceColor;
            cb.ForeColor = _textColor;
            cb.DrawMode = DrawMode.OwnerDrawFixed;
            cb.ItemHeight = 22;
            cb.DrawItem += delegate(object s, DrawItemEventArgs e)
            {
                if (e.Index < 0) return;
                bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
                bool dropped = (e.State & DrawItemState.ComboBoxEdit) != DrawItemState.ComboBoxEdit;
                Color bg = (selected && dropped) ? DarkUi.SelectBg : _surfaceColor;
                Color fg = _textColor;
                using (SolidBrush br = new SolidBrush(bg)) e.Graphics.FillRectangle(br, e.Bounds);
                string text = L.Tr(cb.Items[e.Index].ToString());
                TextRenderer.DrawText(e.Graphics, text, cb.Font, new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height),
                    fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            };
        }

        private static void ApplyRoundedCorners(Button btn, int radius)
        {
            if (btn == null || radius <= 0 || btn.Width <= radius || btn.Height <= radius) return;
            try
            {
                using (GraphicsPath path = new GraphicsPath())
                {
                    int w = btn.Width, h = btn.Height;
                    path.AddArc(0, 0, radius, radius, 180, 90);
                    path.AddArc(w - radius, 0, radius, radius, 270, 90);
                    path.AddArc(w - radius, h - radius, radius, radius, 0, 90);
                    path.AddArc(0, h - radius, radius, radius, 90, 90);
                    path.CloseFigure();
                    Region old = btn.Region;
                    btn.Region = new Region(path);
                    if (old != null) old.Dispose();
                }
            }
            catch { }
        }

        private void ApplySettingsToUi()
        {
            _cbFormat.SelectedItem = _cbFormat.Items.Contains(_settings.bicim) ? (object)_settings.bicim : "png";
            _numQuality.Value = _settings.kalite;
            _numQuality.Text = _numQuality.Value.ToString();
            _numMaxW.Value = _settings.genislik;
            _numMaxW.Text = _numMaxW.Value.ToString();
            _cbPdfMode.SelectedIndex = _settings.pdfMod;
            _chkStripMeta.Checked = _settings.meta;
            _numParallel.Value = _settings.paralel;
            _numParallel.Text = _numParallel.Value.ToString();
            _chkGamePause.Checked = _settings.oyun;
            _chkAutoStart.Checked = _settings.otoBaslat;
            _cbSort.SelectedIndex = _settings.sira;
            if (!string.IsNullOrEmpty(_settings.hedef) && Directory.Exists(_settings.hedef))
                _txtOutDir.Text = _settings.hedef;
        }

        private void RunFromTray(Action action)
        {
            if (_trayMenu != null && _trayMenu.Visible)
            {
                try { _trayMenu.Close(ToolStripDropDownCloseReason.ItemClicked); } catch { }
            }
            if (action == null) return;
            try
            {
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke(action);
                else
                    action();
            }
            catch { }
        }

        private void BuildTrayAndSubforms()
        {
            _balloon = new BalloonForm(this, _settings);

            _tray = new NotifyIcon { Text = "Çevirgeç", Icon = Icon != null ? Icon : SystemIcons.Application, Visible = true };
            ContextMenuStrip tm = new ContextMenuStrip();
            _trayMenu = tm;
            // Görev çubuğu tepsi menüsü kendi konumlandırmasını kullanır; MenuScreenGuard alt sınıfı takılma yapmasın diye kapalı
            DarkUi.StyleMenu(tm, false);
            tm.Items.Add("Çevirgeç'i aç").Click += delegate { RunFromTray(delegate { ShowMainWindow(); SelectMainSection(0); }); };
            tm.Items.Add("YouTube İndir (HD MP4 / MP3)").Click += delegate { RunFromTray(delegate { ShowMainWindow(); SelectMainSection(1); }); };
            tm.Items.Add("MP4 / MP3 → PPTX").Click += delegate { RunFromTray(delegate { ShowMainWindow(); OpenMediaToPptx(null, null); }); };
            tm.Items.Add("AI Resim Doğrula…").Click += delegate { RunFromTray(delegate { OpenAiChecker(null); }); };
            tm.Items.Add("PDF / PowerPoint / Word Sayfa Kırp…").Click += delegate { RunFromTray(delegate { OpenCrop(null); }); };
            tm.Items.Add("PDF / Word / PPTX / PNG Birleştir").Click += delegate { RunFromTray(delegate { OpenMerge(); }); };
            tm.Items.Add("Stüdyo").Click += delegate { RunFromTray(delegate { OpenStudio(); }); };
            tm.Items.Add("Tema & Çark Ayarları…").Click += delegate { RunFromTray(delegate { OpenSettings(); }); };
            tm.Items.Add("Yardımcı Rehber…").Click += delegate { RunFromTray(delegate { ShowMainWindow(); OpenOnboardingGuide(this); }); };
            tm.Items.Add("Güncelleme notları…").Click += delegate { RunFromTray(delegate { ShowMainWindow(); OpenReleaseNotes(this, false); }); };
            tm.Items.Add("Güncellemeleri denetle…").Click += delegate { RunFromTray(delegate { ShowMainWindow(); CheckForUpdatesInteractive(this); }); };
            tm.Items.Add(new ToolStripSeparator());
            tm.Items.Add("Çark logosu (Görsel / 15 sn Video)…").Click += delegate { RunFromTray(delegate { if (_balloon != null) _balloon.PickCustomLogoDialog(); }); };
            tm.Items.Add("Varsayılan çark logosu").Click += delegate { RunFromTray(delegate { if (_balloon != null) _balloon.ResetDefaultLogo(); }); };
            tm.Items.Add(new ToolStripSeparator());
            tm.Items.Add("Balonu göster / gizle").Click += delegate { RunFromTray(delegate { _chkBalloon.Checked = !_chkBalloon.Checked; }); };
            tm.Items.Add("Balonu ekrana getir (ortala)").Click += delegate { RunFromTray(delegate { if (!_chkBalloon.Checked) _chkBalloon.Checked = true; if (_balloon != null && !_balloon.IsDisposed) _balloon.RecenterOnPrimaryScreen(); }); };
            ToolStripMenuItem kisa = new ToolStripMenuItem("Ctrl + sol tık sürükleme kısayolu") { CheckOnClick = true, Checked = ShortcutEnabled };
            kisa.Click += delegate { ShortcutEnabled = kisa.Checked; SaveSettings(); };
            tm.Items.Add(kisa);
            ToolStripMenuItem autoSt = new ToolStripMenuItem("Windows açılışında başlat") { CheckOnClick = true, Checked = _settings.otoBaslat };
            autoSt.Click += delegate { _chkAutoStart.Checked = autoSt.Checked; };
            tm.Items.Add(autoSt);
            ToolStripMenuItem ramSv = new ToolStripMenuItem("RAM tasarruf modu") { CheckOnClick = true, Checked = _settings.ramTasarruf };
            ramSv.Click += delegate { SetRamSaverMode(ramSv.Checked); };
            tm.Items.Add(ramSv);
            tm.Opening += delegate
            {
                DarkUi.RefreshMenuStyle(tm, null);
                kisa.Checked = ShortcutEnabled;
                autoSt.Checked = _chkAutoStart.Checked;
                ramSv.Checked = _settings.ramTasarruf;
            };
            tm.Items.Add(new ToolStripSeparator());
            tm.Items.Add("Tamamen kapat").Click += delegate { RunFromTray(delegate { QuitApplication(); }); };
            _tray.ContextMenuStrip = tm;
            _tray.DoubleClick += delegate { RunFromTray(delegate { ShowMainWindow(); }); };
        }

        private void WireMainEvents()
        {
            _cbSort.SelectedIndexChanged += delegate { if (!_isBusy) SortList(); };
            _btnStart.Click += delegate { StartOrCancelConversion(); };
            _btnCrop.Click += delegate { OpenCrop(null); };
            _btnMerge.Click += delegate { OpenMerge(); };
            _btnStudio.Click += delegate { OpenStudio(); };
            _btnAiCheck.Click += delegate
            {
                string firstImg = null;
                foreach (ListViewItem it in _list.SelectedItems)
                {
                    string p = Convert.ToString(it.Tag);
                    if (AppTools.ImageExts.Contains(Path.GetExtension(p))) { firstImg = p; break; }
                }
                OpenAiChecker(firstImg);
            };
            _btnSettings.Click += delegate { OpenSettings(); };
            _list.DoubleClick += delegate { OpenStudio(); };

            _btnAdd.Click += delegate
            {
                List<string> exts = new List<string>();
                foreach (string x in AppTools.AllInputExts) exts.Add("*" + x);
                bool zipSelected = string.Equals(Convert.ToString(_cbFormat.SelectedItem), "zip", StringComparison.OrdinalIgnoreCase);
                string flt = zipSelected
                    ? ("Tüm dosyalar (ZIP için)|*.*|Desteklenen medya ve belgeler|" + string.Join(";", exts.ToArray()))
                    : ("Desteklenen dosyalar|" + string.Join(";", exts.ToArray()) + "|Tüm dosyalar (ZIP için)|*.*");
                using (OpenFileDialog d = new OpenFileDialog { Multiselect = true, Filter = flt })
                {
                    if (d.ShowDialog() == DialogResult.OK) AddFiles(d.FileNames);
                }
            };
            _btnAddFolder.Click += delegate
            {
                if (_isBusy) return;
                using (FolderBrowserDialog d = new FolderBrowserDialog { Description = L.T("ZIP yapılacak klasörü seçin", "Select folder to compress into ZIP") })
                {
                    if (d.ShowDialog(this) == DialogResult.OK && Directory.Exists(d.SelectedPath))
                    {
                        AddPathsForZip(new string[] { d.SelectedPath });
                        if (_cbFormat.Items.Contains("zip")) _cbFormat.SelectedItem = "zip";
                    }
                }
            };
            _btnRemove.Click += delegate
            {
                if (_isBusy) return;
                List<ListViewItem> sel = new List<ListViewItem>();
                foreach (ListViewItem it in _list.SelectedItems) sel.Add(it);
                foreach (ListViewItem it in sel)
                {
                    string key = Convert.ToString(it.Tag);
                    if (!string.IsNullOrEmpty(key)) _addOrder.Remove(key);
                    it.Remove();
                }
                UpdateEmptyHint();
            };
            _list.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Delete && !_isBusy) _btnRemove.PerformClick();
            };
            ContextMenuStrip listMenu = new ContextMenuStrip();
            _listMenu = listMenu;
            DarkUi.StyleMenu(listMenu, false);
            ToolStripMenuItem miCropPages = new ToolStripMenuItem("Sayfa Kırp / Düzenle…");
            miCropPages.Click += delegate { OpenCrop(null); };
            ToolStripMenuItem miMediaPptx = new ToolStripMenuItem("MP4 / MP3 / Görsel → PPTX Ayarları…");
            miMediaPptx.Click += delegate { OpenMediaToPptx(null, null); };
            ToolStripMenuItem miAiCheck = new ToolStripMenuItem("AI Resim Doğrula…");
            miAiCheck.Click += delegate
            {
                string p = _list.SelectedItems.Count > 0 ? Convert.ToString(_list.SelectedItems[0].Tag) : null;
                if (p != null && !AppTools.ImageExts.Contains(Path.GetExtension(p))) p = null;
                OpenAiChecker(p);
            };
            ToolStripMenuItem miOpenLoc = new ToolStripMenuItem("Dosya konumunu aç");
            miOpenLoc.Click += delegate
            {
                if (_list.SelectedItems.Count > 0)
                {
                    string p = Convert.ToString(_list.SelectedItems[0].Tag);
                    if (File.Exists(p)) AppTools.OpenExplorerSelect(p);
                }
            };
            ToolStripMenuItem miRem = new ToolStripMenuItem("Seçileni çıkar");
            miRem.Click += delegate { _btnRemove.PerformClick(); };
            listMenu.Items.Add(miCropPages);
            listMenu.Items.Add(miMediaPptx);
            listMenu.Items.Add(miAiCheck);
            listMenu.Items.Add(new ToolStripSeparator());
            listMenu.Items.Add(miOpenLoc);
            listMenu.Items.Add(miRem);
            listMenu.Opening += delegate { DarkUi.RefreshMenuStyle(listMenu, null); };
            _list.ContextMenuStrip = listMenu;
            _btnClear.Click += delegate { if (!_isBusy) { _list.Items.Clear(); _addOrder.Clear(); _progress.Value = 0; UpdateEmptyHint(); } };
            _btnPickDir.Click += delegate
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    if (d.ShowDialog() == DialogResult.OK) _txtOutDir.Text = d.SelectedPath;
                }
            };
            _btnBeside.Click += delegate { _txtOutDir.Text = ""; };
            _btnOpenLast.Click += delegate
            {
                if (!string.IsNullOrEmpty(_lastOutputPath))
                    AppTools.OpenExplorerSelect(_lastOutputPath);
            };
            _btnQuit.Click += delegate { QuitApplication(); };

            _chkBalloon.CheckedChanged += delegate
            {
                if (_balloon == null) return;
                if (_chkBalloon.Checked) { _balloon.Show(); _balloon.Collapse(); }
                else _balloon.Hide();
            };
            _btnWheelLogo.Click += delegate
            {
                if (_balloon != null) _balloon.PickCustomLogoDialog();
            };
            _btnWheelReset.Click += delegate
            {
                if (_balloon != null) _balloon.ResetDefaultLogo();
            };
            _chkAutoStart.CheckedChanged += delegate
            {
                StartupShortcut.Apply(_chkAutoStart.Checked);
                _settings.otoBaslat = _chkAutoStart.Checked;
                _settings.Save();
            };

            DragEnter += delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
            };
            DragDrop += delegate(object s, DragEventArgs e)
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null) AddFiles(files);
            };

            VisibleChanged += delegate
            {
                if (_ramTimer == null) return;
                if (Visible && !_inGamePause)
                {
                    UpdateRamPill();
                    if (!_ramTimer.Enabled) _ramTimer.Start();
                }
                else
                {
                    _ramTimer.Stop();
                }
            };

            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (_exiting) return;
                if (e.CloseReason == CloseReason.UserClosing || e.CloseReason == CloseReason.None)
                {
                    e.Cancel = true;
                    Hide();
                    // Ana pencere kapaninca yuzen balon acik kalmaya devam eder
                    if (_chkBalloon != null && _chkBalloon.Checked && _balloon != null && !_balloon.IsDisposed && !_inGamePause)
                    {
                        if (!_balloon.Visible) _balloon.Show();
                    }
                    SaveSettings();
                    BeginInvoke(new Action(delegate { NativeMethods.TrimWorkingSet(true); }));
                }
                else
                {
                    QuitApplication();
                }
            };
        }

        public void SetBalloonChecked(bool val)
        {
            if (_chkBalloon != null) _chkBalloon.Checked = val;
        }

        public void SetSummaryStatus(string text)
        {
            if (_lblSummary != null && !IsDisposed)
                _lblSummary.Text = text ?? "";
        }

        public void SetWheelVideoLogo(string videoPath, Action<bool, string> onDone)
        {
            if (_balloon == null || _balloon.IsDisposed)
            {
                if (onDone != null) onDone(false, "Yüzen çark hazır değil.");
                return;
            }
            _balloon.SetCustomVideoLogoAsync(videoPath, onDone);
        }

        public void SetShortcutEnabled(bool val)
        {
            ShortcutEnabled = val;
            SaveSettings();
        }

        public void SetAutoStartChecked(bool val)
        {
            if (_chkAutoStart != null) _chkAutoStart.Checked = val;
        }

        public void SetRamSaverMode(bool enabled)
        {
            _settings.ramTasarruf = enabled;
            AppSettings.LowRamModeEnabled = enabled;
            _settings.Save();
            ApplyRamSaverInternal(enabled);
            if (enabled) NativeMethods.TrimWorkingSet(true);
            UpdateRamPill();
        }

        private void ApplyRamSaverInternal(bool enabled)
        {
            AppSettings.LowRamModeEnabled = enabled;
            if (_ipcTimer != null && !_inGamePause) _ipcTimer.Interval = enabled ? 500 : 350;
            if (_ramTimer != null) _ramTimer.Interval = enabled ? 12000 : 6000;
            if (_balloon != null && !_balloon.IsDisposed) _balloon.ApplyRamSaverMode(enabled);
            if (_studio != null && !_studio.IsDisposed) _studio.ApplyRamSaverMode(enabled);
            if (_ytPanel != null && !_ytPanel.IsDisposed) _ytPanel.ApplyRamSaverMode(enabled);
        }

        public void ResetAllSettingsToDefaults()
        {
            _settings.ResetToDefaults();
            _settings.dokunGoruldu = true;
            DarkUi.ApplyThemeFromSettings(_settings);
            L.SetLanguage(_settings.dil);

            ShortcutEnabled = _settings.kisayolAcik;
            ApplySettingsToUi();
            if (_txtOutDir != null) _txtOutDir.Text = "";

            StartupShortcut.Apply(_settings.otoBaslat);
            AppSettings.LowRamModeEnabled = _settings.ramTasarruf;
            ApplyRamSaverInternal(_settings.ramTasarruf);

            if (_balloon != null && !_balloon.IsDisposed)
            {
                _balloon.ResetDefaultLogo();
                _balloon.RecenterOnPrimaryScreen();
            }
            SetBalloonChecked(_settings.balonAcik);
            ApplyAppTheme();
            ApplyLanguage();
            _settings.Save();
            UpdateRamPill();
        }

        public void CheckForUpdatesInteractive(Form dialogOwner, Button triggerBtn = null)
        {
            Form ownerForm = (dialogOwner != null && !dialogOwner.IsDisposed) ? dialogOwner : this;
            string origBtnText = triggerBtn != null ? triggerBtn.Text : null;
            if (triggerBtn != null && !triggerBtn.IsDisposed)
            {
                triggerBtn.Enabled = false;
                triggerBtn.Text = L.T("Kontrol ediliyor…", "Checking…");
            }

            Task.Run(delegate
            {
                UpdateCheckResult res = AppUpdater.CheckSync();
                Action uiDone = delegate
                {
                    if (triggerBtn != null && !triggerBtn.IsDisposed)
                    {
                        triggerBtn.Enabled = true;
                        if (origBtnText != null) triggerBtn.Text = origBtnText;
                    }
                    if (ownerForm == null || ownerForm.IsDisposed) return;

                    if (res == null || !res.Success)
                    {
                        DarkUi.ShowMessage(ownerForm,
                            L.T("Güncelleme sunucusuna ulaşılamadı. İnternet bağlantınızı kontrol edip tekrar deneyin.", "Could not reach the update server. Please check your internet connection and try again."),
                            L.T("Güncelleme Kontrolü", "Update Check"),
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                        return;
                    }
                    if (res.HasUpdate)
                    {
                        ShowUpdatePrompt(res, ownerForm);
                    }
                    else
                    {
                        DarkUi.ShowMessage(ownerForm,
                            string.Format(L.T("Çevirgeç en güncel sürümde (v{0}).", "Cevirgec is up to date (v{0})."), res.CurrentVersion),
                            L.T("Güncelleme Kontrolü", "Update Check"),
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                };
                try
                {
                    if (ownerForm != null && !ownerForm.IsDisposed && ownerForm.IsHandleCreated) ownerForm.BeginInvoke(uiDone);
                    else if (!IsDisposed && IsHandleCreated) BeginInvoke(uiDone);
                }
                catch { }
            });
        }

        private void ShowUpdatePrompt(UpdateCheckResult res, Form ownerForm)
        {
            if (res == null || !res.HasUpdate) return;
            StringBuilder msg = new StringBuilder();
            msg.AppendFormat(L.T("Çevirgeç için yeni bir güncelleme hazır!\n\nMevcut sürüm: v{0}\nYeni sürüm: v{1}",
                "A new update is available for Cevirgec!\n\nCurrent version: v{0}\nNew version: v{1}"),
                res.CurrentVersion, res.LatestVersion);
            if (!string.IsNullOrWhiteSpace(res.ReleaseNotes))
            {
                msg.Append("\n\n").Append(L.T("Yenilikler:\n", "What's new:\n")).Append(res.ReleaseNotes);
            }
            msg.Append("\n\n").Append(L.T(
                "Şimdi otomatik olarak indirip güncellemek ister misiniz? Tüm ayarlarınız ve araçlarınız korunur, işlem bitince Çevirgeç yeniden açılır.",
                "Would you like to automatically download and install the update now? All your settings and tools are preserved, and Cevirgec will relaunch automatically."));

            DialogResult dr = DarkUi.ShowMessage(ownerForm, msg.ToString(),
                L.T("Yeni Güncelleme Hazır", "Update Available"),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);
            if (dr == DialogResult.Yes)
            {
                string targetUrl = AppUpdater.IsSafeReleaseUrl(res.DownloadUrl) ? res.DownloadUrl : AppUpdater.ReleasesPageUrl;
                if (targetUrl.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    DownloadAndInstallUpdate(res, targetUrl, ownerForm);
                else
                    try { Process.Start(new ProcessStartInfo(targetUrl) { UseShellExecute = true }); } catch { }
            }
        }

        private void DownloadAndInstallUpdate(UpdateCheckResult res, string downloadUrl, Form ownerForm)
        {
            bool cancelled = false;
            string downloadedFile = null;
            Exception downloadErr = null;

            using (Form dlg = new Form())
            {
                dlg.Text = L.T("Çevirgeç Güncelleniyor", "Updating Cevirgec");
                dlg.ClientSize = new Size(430, 146);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = (ownerForm != null && ownerForm.Visible) ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
                dlg.BackColor = DarkUi.Bg;
                dlg.ForeColor = DarkUi.Text;
                dlg.Font = new Font("Segoe UI", 9.2f);
                if (Icon != null) dlg.Icon = Icon;

                Label lblInfo = new Label
                {
                    Text = string.Format(L.T("Çevirgeç v{0} indiriliyor…", "Downloading Cevirgec v{0}…"), res.LatestVersion),
                    Bounds = new Rectangle(18, 16, 394, 22),
                    ForeColor = DarkUi.Text,
                    BackColor = DarkUi.Bg
                };
                ProgressBar bar = new ProgressBar
                {
                    Bounds = new Rectangle(18, 48, 394, 22),
                    Minimum = 0,
                    Maximum = 100,
                    Value = 0,
                    Style = ProgressBarStyle.Continuous
                };
                Label lblDetail = new Label
                {
                    Text = L.T("GitHub sunucusuna bağlanılıyor…", "Connecting to GitHub…"),
                    Bounds = new Rectangle(18, 76, 280, 20),
                    ForeColor = DarkUi.Muted,
                    BackColor = DarkUi.Bg,
                    Font = new Font("Segoe UI", 8.3f)
                };
                Button btnCancel = new Button
                {
                    Text = L.T("İptal", "Cancel"),
                    Bounds = new Rectangle(322, 102, 90, 28),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = DarkUi.Surface,
                    ForeColor = DarkUi.Text
                };
                btnCancel.FlatAppearance.BorderColor = DarkUi.Border;
                btnCancel.Click += delegate { cancelled = true; btnCancel.Enabled = false; };

                dlg.Controls.Add(lblInfo);
                dlg.Controls.Add(bar);
                dlg.Controls.Add(lblDetail);
                dlg.Controls.Add(btnCancel);

                dlg.Shown += delegate
                {
                    NativeMethods.ApplyDarkTitleBar(dlg.Handle);
                    Task.Run(delegate
                    {
                        try
                        {
                            downloadedFile = AppUpdater.DownloadUpdateSync(
                                downloadUrl,
                                res.LatestVersion,
                                delegate(int pct, long doneBytes, long totalBytes)
                                {
                                    if (dlg.IsDisposed || !dlg.IsHandleCreated) return;
                                    try
                                    {
                                        dlg.BeginInvoke(new Action(delegate
                                        {
                                            if (dlg.IsDisposed) return;
                                            bar.Value = Math.Max(0, Math.Min(100, pct));
                                            if (totalBytes > 0)
                                                lblDetail.Text = string.Format("%{0}  ·  {1:F1} / {2:F1} MB", pct, doneBytes / 1048576.0, totalBytes / 1048576.0);
                                            else
                                                lblDetail.Text = string.Format("{0:F1} MB", doneBytes / 1048576.0);
                                        }));
                                    }
                                    catch { }
                                },
                                delegate { return cancelled; });
                        }
                        catch (Exception ex) { downloadErr = ex; }
                        finally
                        {
                            if (!dlg.IsDisposed && dlg.IsHandleCreated)
                            {
                                try { dlg.BeginInvoke(new Action(delegate { if (!dlg.IsDisposed) dlg.Close(); })); }
                                catch { }
                            }
                        }
                    });
                };

                dlg.FormClosing += delegate { cancelled = true; };
                dlg.ShowDialog(ownerForm);
            }

            if (downloadErr is OperationCanceledException) return;
            if (downloadErr != null || string.IsNullOrEmpty(downloadedFile) || !File.Exists(downloadedFile))
            {
                DialogResult openWeb = DarkUi.ShowMessage(ownerForm,
                    L.T("Otomatik indirme tamamlanamadı:\n", "Automatic download could not complete:\n") +
                    (downloadErr != null ? downloadErr.Message : "") +
                    L.T("\n\nGüncelleme sayfasını tarayıcıda açmak ister misiniz?", "\n\nWould you like to open the download page in your browser?"),
                    L.T("Güncelleme", "Update"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (openWeb == DialogResult.Yes)
                    try { Process.Start(new ProcessStartInfo(AppUpdater.IsSafeReleaseUrl(res.ReleasePageUrl) ? res.ReleasePageUrl : AppUpdater.ReleasesPageUrl) { UseShellExecute = true }); } catch { }
                return;
            }

            try
            {
                if (res != null && !string.IsNullOrWhiteSpace(res.LatestVersion) && !string.IsNullOrWhiteSpace(res.ReleaseNotes))
                    AppUpdater.SaveCachedReleaseNotes(res.LatestVersion, res.ReleaseNotes);
                Process.Start(new ProcessStartInfo
                {
                    FileName = downloadedFile,
                    Arguments = "/SILENT /NORESTART",
                    UseShellExecute = true
                });
                QuitApplication();
            }
            catch (Exception ex)
            {
                DarkUi.ShowMessage(ownerForm,
                    L.T("Güncelleme kurulumu başlatılamadı:\n", "Could not start the update installer:\n") + ex.Message,
                    L.T("Güncelleme", "Update"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        public void OpenReleaseNotes(Form ownerForm, bool isAfterUpdate)
        {
            Form host = (ownerForm != null && !ownerForm.IsDisposed) ? ownerForm : this;
            bool openGuide = false;
            try
            {
                using (ReleaseNotesForm dlg = new ReleaseNotesForm(isAfterUpdate))
                {
                    dlg.ShowDialog(host);
                    openGuide = dlg.OpenGuideRequested;
                }
            }
            catch { }
            if (openGuide && !IsDisposed)
                OpenOnboardingGuide(host);
        }

        public void OpenOnboardingGuide(Form ownerForm)
        {
            Form host = (ownerForm != null && !ownerForm.IsDisposed) ? ownerForm : this;
            try
            {
                using (OnboardingForm dlg = new OnboardingForm(this, _settings))
                {
                    dlg.ShowDialog(host);
                }
            }
            catch { }
            RefreshOpenSettings();
        }

        public void RefreshOpenSettings()
        {
            if (_settingsForm != null && !_settingsForm.IsDisposed)
                _settingsForm.RefreshFromSettings();
        }

        public void OpenSettings()
        {
            ShowMainWindow();
            if (_settingsForm != null && !_settingsForm.IsDisposed && _settingsForm.Visible)
            {
                _settingsForm.BringToFront();
                _settingsForm.Activate();
                return;
            }
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                _settingsForm.Dispose();
                _settingsForm = null;
            }
            try
            {
                _settingsForm = new SettingsForm(this, _settings, _balloon);
                _settingsForm.ShowDialog(this);
            }
            finally
            {
                if (_settingsForm != null && !_settingsForm.IsDisposed)
                    _settingsForm.Dispose();
                _settingsForm = null;
                if (AppSettings.LowRamModeEnabled)
                    NativeMethods.TrimWorkingSetLight();
            }
        }

        public void OpenAiChecker(string imagePath)
        {
            ShowMainWindow();
            if (_aiDialog == null || _aiDialog.IsDisposed)
                _aiDialog = new AiCheckDialog(imagePath);
            else
            {
                _aiDialog.ApplyTheme();
                if (!string.IsNullOrEmpty(imagePath))
                    _aiDialog.InspectFile(imagePath);
            }
            if (!_aiDialog.Visible) _aiDialog.Show(this);
            if (_aiDialog.WindowState == FormWindowState.Minimized) _aiDialog.WindowState = FormWindowState.Normal;
            _aiDialog.BringToFront();
            _aiDialog.Activate();
        }

        public void ApplyAppTheme()
        {
            BackColor = _bgColor;
            ForeColor = _textColor;
            if (_sectionBar != null) { _sectionBar.BackColor = _bgColor; _sectionBar.Invalidate(); }
            if (_contentHost != null) _contentHost.BackColor = _bgColor;
            if (_panelConverter != null) _panelConverter.BackColor = _bgColor;
            NativeMethods.ApplyDarkTitleBar(Handle);

            List<Control> themed = new List<Control>();
            foreach (Control k in Controls) themed.Add(k);
            if (_panelConverter != null) foreach (Control k in _panelConverter.Controls) themed.Add(k);
            if (_sectionBar != null) foreach (Control k in _sectionBar.Controls) themed.Add(k);

            foreach (Control k in themed)
            {
                if (k is Label)
                {
                    if (k == _lblTools || k == _lblSummary || k == _lblSub || k == _lblEmpty || k == _lblRamStatus)
                        k.ForeColor = _mutedColor;
                    else
                        k.ForeColor = _textColor;
                    if (k == _lblEmpty) k.BackColor = _listBgColor;
                }
                else if (k is CheckBox)
                {
                    k.ForeColor = _textColor;
                    k.BackColor = _bgColor;
                }
                else if (k is Button)
                {
                    k.BackColor = _surfaceColor;
                    k.ForeColor = _textColor;
                }
                else if (k is ComboBox || k is TextBox || k is NumericUpDown)
                {
                    k.BackColor = _surfaceColor;
                    k.ForeColor = _textColor;
                    k.Invalidate();
                }
            }

            _list.BackColor = _listBgColor;
            _list.ForeColor = _textColor;
            DarkUi.ApplyDarkScrollbar(_list);
            _progress.BackColor = _listBgColor;
            _progress.Invalidate();

            _btnStart.BackColor = _accentColor;
            _btnStart.ForeColor = DarkUi.Current.AccentText;
            _btnStudio.BackColor = _accentColor;
            _btnStudio.ForeColor = DarkUi.Current.AccentText;
            if (_btnCrop != null)
            {
                _btnCrop.BackColor = DarkUi.Blend(_surfaceColor, DarkUi.Accent, 0.22);
                _btnCrop.ForeColor = DarkUi.IsLight ? DarkUi.Text : DarkUi.Blend(DarkUi.Accent, Color.White, 0.45);
            }
            _btnMerge.BackColor = DarkUi.Blend(_surfaceColor, DarkUi.Cyan, 0.22);
            _btnMerge.ForeColor = DarkUi.IsLight ? DarkUi.Text : DarkUi.Blend(DarkUi.Cyan, Color.White, 0.45);
            _btnAiCheck.BackColor = DarkUi.Blend(_surfaceColor, DarkUi.Cyan, 0.16);
            _btnAiCheck.ForeColor = DarkUi.IsLight ? DarkUi.Text : DarkUi.Blend(DarkUi.Cyan, Color.White, 0.50);
            _btnQuit.BackColor = DarkUi.IsLight ? Color.FromArgb(248, 228, 232) : Color.FromArgb(32, 26, 36);
            _btnQuit.ForeColor = DarkUi.IsLight ? Color.FromArgb(148, 42, 58) : Color.FromArgb(220, 175, 180);
            Color disBg = DarkUi.Blend(_bgColor, _surfaceColor, 0.55);
            _btnOpenLast.BackColor = _btnOpenLast.Enabled ? _surfaceColor : disBg;
            _btnOpenLast.ForeColor = _btnOpenLast.Enabled ? _textColor : _mutedColor;
            _btnOpenLast.Invalidate();

            StyleSectionButtons();
            if (_ytPanel != null) _ytPanel.ApplyTheme();
            if (_studio != null && !_studio.IsDisposed) _studio.ApplyTheme();
            if (_mergeForm != null && !_mergeForm.IsDisposed) _mergeForm.ApplyTheme();
            if (_cropForm != null && !_cropForm.IsDisposed) _cropForm.ApplyTheme();
            if (_aiDialog != null && !_aiDialog.IsDisposed) _aiDialog.ApplyTheme();
            if (_listMenu != null) DarkUi.RefreshMenuStyle(_listMenu, null);
            if (_trayMenu != null) DarkUi.RefreshMenuStyle(_trayMenu, null);
            if (_balloon != null) _balloon.ApplyThemeAndSettings();
            Invalidate(true);
        }

        private void GameMonitorTimer_Tick(object sender, EventArgs e)
        {
            if (_exiting) return;
            try
            {
                // Boşta iken periyodik RAM azaltma (Tasarruf modunda daha sık ve daha düşük eşikte, dönüştürme hariç)
                _idleTrimTicks++;
                int trimEvery = AppSettings.LowRamModeEnabled ? 4 : 12; // ~6 sn veya ~18 sn
                if (_idleTrimTicks >= trimEvery)
                {
                    _idleTrimTicks = 0;
                    bool anyBusy = _isBusy || (_ytPanel != null && _ytPanel.IsBusy) || (_studio != null && !_studio.IsDisposed && _studio.IsBusy);
                    if (!anyBusy)
                    {
                        double memMb = NativeMethods.GetCurrentMemoryMb();
                        double limitMb = AppSettings.LowRamModeEnabled
                            ? (Visible ? 12.0 : 6.0)
                            : (Visible ? 24.0 : 10.0);
                        if (memMb > limitMb) NativeMethods.TrimWorkingSetLight();
                    }
                }

                if (_chkGamePause == null || !_chkGamePause.Checked)
                {
                    if (_inGamePause) ExitGamePauseMode();
                    return;
                }

                bool fsActive = NativeMethods.IsFullscreenOrGameActive();
                if (fsActive)
                {
                    _gameExitConfirmTicks = 0;
                    if (!_inGamePause)
                    {
                        _gameEnterConfirmTicks++;
                        if (_gameEnterConfirmTicks >= 2)
                            EnterGamePauseMode();
                    }
                }
                else
                {
                    _gameEnterConfirmTicks = 0;
                    if (_inGamePause)
                    {
                        _gameExitConfirmTicks++;
                        if (_gameExitConfirmTicks >= 2)
                            ExitGamePauseMode();
                    }
                }
            }
            catch { }
        }

        private void EnterGamePauseMode()
        {
            _inGamePause = true;
            _gameExitConfirmTicks = 0;

            // Oyun / tam ekran videoda YALNIZCA yüzen çark, video animasyonu ve arka plan işleri duraklatılır;
            // ana pencere kendiliğinden kapatılıp tekrar açılmaz (kararlılık korunur).
            _jobThrottle.SetPaused(true);
            SetActiveProcessesPriority(ProcessPriorityClass.Idle);
            if (_isBusy && !_pausedAt.HasValue)
            {
                _pausedAt = DateTime.Now;
                if (_watch != null) _watch.Stop();
                _lblSummary.Text = "Duraklatıldı: oyun / tam ekran açık. Çıkınca devam edecek.";
            }

            if (_ytPanel != null) _ytPanel.SetGamePaused(true);
            if (_balloon != null) _balloon.SetGamePaused(true);
            if (_studio != null && !_studio.IsDisposed) _studio.StopVideoPlay();

            if (_ipcTimer != null) _ipcTimer.Interval = 2500;
            if (_ramTimer != null) _ramTimer.Stop();

            if (_tray != null) _tray.Text = "Çevirgeç (Oyun/Tam ekran: Duraklatıldı)";
            NativeMethods.TrimWorkingSet(true);
        }

        private void ExitGamePauseMode()
        {
            _inGamePause = false;
            _gameEnterConfirmTicks = 0;
            _gameExitConfirmTicks = 0;

            _jobThrottle.SetPaused(false);
            SetActiveProcessesPriority(ProcessPriorityClass.BelowNormal);
            if (_pausedAt.HasValue)
            {
                if (_singleDeadline.HasValue) _singleDeadline = _singleDeadline.Value + (DateTime.Now - _pausedAt.Value);
                _pausedAt = null;
                if (_isBusy && _watch != null) _watch.Start();
            }

            if (_ipcTimer != null) _ipcTimer.Interval = AppSettings.LowRamModeEnabled ? 500 : 350;
            if (_ytPanel != null) _ytPanel.SetGamePaused(false);
            if (_balloon != null) _balloon.SetGamePaused(false);

            if (_tray != null) _tray.Text = "Çevirgeç";
            if (Visible && _ramTimer != null)
            {
                _ramTimer.Start();
                UpdateRamPill();
            }
        }

        public void ShowMainWindow()
        {
            NativeMethods.ForceBringToFront(this);
            NativeMethods.ApplyDarkTitleBar(Handle);
            // Acik alt/modal pencere (orn. Ayarlar) varsa ana pencerenin arkasinda kalmasin
            if (_settingsForm != null && !_settingsForm.IsDisposed && _settingsForm.Visible)
                NativeMethods.ForceBringToFront(_settingsForm);
            else if (_mediaPptxDialog != null && !_mediaPptxDialog.IsDisposed && _mediaPptxDialog.Visible)
                NativeMethods.ForceBringToFront(_mediaPptxDialog);
        }

        public void OpenStudio()
        {
            if (_studio == null || _studio.IsDisposed) _studio = new StudioForm(this);
            List<string> selected = new List<string>();
            foreach (ListViewItem it in _list.SelectedItems) selected.Add(Convert.ToString(it.Tag));
            _studio.OpenWithFiles(selected);
        }

        public void OpenCrop(IEnumerable<string> explicitFiles)
        {
            if (_cropForm == null || _cropForm.IsDisposed) _cropForm = new CropForm(this);
            List<string> files = new List<string>();
            if (explicitFiles != null)
            {
                files.AddRange(explicitFiles);
            }
            else
            {
                IEnumerable<ListViewItem> src = _list.SelectedItems.Count > 0
                    ? (IEnumerable<ListViewItem>)CollectSelectedItems()
                    : (IEnumerable<ListViewItem>)CollectAllItems();
                foreach (ListViewItem it in src)
                {
                    string p = Convert.ToString(it.Tag);
                    if (string.IsNullOrEmpty(p) || !File.Exists(p)) continue;
                    string ext = Path.GetExtension(p).ToLowerInvariant();
                    if (ext == ".pdf" || ext == ".pptx" || ext == ".ppt" || ext == ".docx" || ext == ".doc" || ext == ".rtf")
                        files.Add(p);
                }
            }
            _cropForm.OpenWithFiles(files);
        }

        private List<ListViewItem> CollectSelectedItems()
        {
            List<ListViewItem> res = new List<ListViewItem>();
            foreach (ListViewItem it in _list.SelectedItems) res.Add(it);
            return res;
        }

        private List<ListViewItem> CollectAllItems()
        {
            List<ListViewItem> res = new List<ListViewItem>();
            foreach (ListViewItem it in _list.Items) res.Add(it);
            return res;
        }

        public void OpenMerge()
        {
            if (_mergeForm == null || _mergeForm.IsDisposed) _mergeForm = new MergeForm(this);
            List<string> files = new List<string>();
            if (_list.SelectedItems.Count > 0)
            {
                foreach (ListViewItem it in _list.SelectedItems) files.Add(Convert.ToString(it.Tag));
            }
            else
            {
                foreach (ListViewItem it in _list.Items) files.Add(Convert.ToString(it.Tag));
            }
            _mergeForm.OpenWithFiles(files);
        }

        public void QuickConvertFromBalloon(string[] files, string targetFormat)
        {
            if (targetFormat == "Sayfa kırp")
            {
                OpenCrop(files);
                return;
            }
            if (targetFormat == "AI Doğrula")
            {
                string firstImg = null;
                if (files != null)
                {
                    foreach (string f in files)
                    {
                        if (!string.IsNullOrEmpty(f) && AppTools.ImageExts.Contains(Path.GetExtension(f)))
                        {
                            firstImg = f;
                            break;
                        }
                    }
                }
                OpenAiChecker(firstImg);
                return;
            }
            if (targetFormat == "Stüdyo")
            {
                if (_studio == null || _studio.IsDisposed) _studio = new StudioForm(this);
                _studio.OpenWithFiles(files ?? new string[0]);
                return;
            }
            if (targetFormat == "Birleştir")
            {
                if (_mergeForm == null || _mergeForm.IsDisposed) _mergeForm = new MergeForm(this);
                _mergeForm.OpenWithFiles(files);
                return;
            }
            if (targetFormat == "Klasöre çıkar")
            {
                if (_isBusy || files == null || files.Length == 0) return;
                ExtractZipFilesAsync(files);
                return;
            }
            if (targetFormat == "zip")
            {
                if (_isBusy || files == null || files.Length == 0) return;
                _list.Items.Clear();
                AddPathsForZip(files);
                if (_cbFormat.Items.Contains("zip")) _cbFormat.SelectedItem = "zip";
                StartOrCancelConversion();
                return;
            }
            if (_isBusy) return;
            _list.Items.Clear();
            AddFiles(files);
            if (_cbFormat.Items.Contains(targetFormat)) _cbFormat.SelectedItem = targetFormat;
            StartOrCancelConversion();
        }

        public void SaveSettings()
        {
            try
            {
                _settings.bicim = Convert.ToString(_cbFormat.SelectedItem);
                _settings.kalite = (int)_numQuality.Value;
                _settings.genislik = (int)_numMaxW.Value;
                _settings.meta = _chkStripMeta.Checked;
                _settings.paralel = (int)_numParallel.Value;
                _settings.oyun = _chkGamePause.Checked;
                _settings.otoBaslat = _chkAutoStart.Checked;
                _settings.sira = _cbSort.SelectedIndex;
                _settings.pdfMod = _cbPdfMode.SelectedIndex;
                _settings.hedef = _txtOutDir.Text;
                if (_balloon != null)
                {
                    _settings.balonX = _balloon.CenterX;
                    _settings.balonY = _balloon.CenterY;
                    _settings.saydam = _balloon.OpacityLevel;
                }
                _settings.balonAcik = _chkBalloon.Checked;
                _settings.kisayolAcik = ShortcutEnabled;
                _settings.Save();
            }
            catch { }
        }

        public void QuitApplication()
        {
            if (_exiting) return;
            _exiting = true;
            if (_gameMonitorTimer != null) _gameMonitorTimer.Stop();
            if (_ramTimer != null) _ramTimer.Stop();
            if (_isBusy) CancelConversion();
            if (_ytPanel != null) _ytPanel.CancelAll();
            if (_studio != null) _studio.CancelJobs();
            SaveSettings();
            if (_tray != null) _tray.Visible = false;
            Application.ExitThread();
        }

        public void QuitForUninstall()
        {
            if (_exiting) return;
            _exiting = true;
            if (_gameMonitorTimer != null) _gameMonitorTimer.Stop();
            if (_ramTimer != null) _ramTimer.Stop();
            if (_ipcTimer != null) _ipcTimer.Stop();
            if (_isBusy) CancelConversion();
            if (_ytPanel != null) _ytPanel.CancelAll();
            if (_studio != null) _studio.CancelJobs();
            if (_balloon != null && !_balloon.IsDisposed) { try { _balloon.Hide(); _balloon.Dispose(); } catch { } }
            if (_tray != null) { try { _tray.Visible = false; _tray.Dispose(); } catch { } }
            Application.ExitThread();
        }

        private void IpcTimer_Tick(object sender, EventArgs e)
        {
            if (_inGamePause || !File.Exists(AppSettings.QueuePath)) return;
            const string queueLockName = @"Local\CevirgecQueueLock";
            Mutex qLock = null;
            bool acquired = false;
            try
            {
                qLock = new Mutex(false, queueLockName);
                try { acquired = qLock.WaitOne(200); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired || !File.Exists(AppSettings.QueuePath)) return;

                string[] lines = File.ReadAllLines(AppSettings.QueuePath, Encoding.UTF8);
                try { File.Delete(AppSettings.QueuePath); } catch { }

                List<string> paths = new List<string>();
                int limit = Math.Min(lines.Length, 500);
                for (int i = 0; i < limit; i++)
                {
                    string l = lines[i];
                    if (string.IsNullOrWhiteSpace(l)) continue;
                    string p = l.Trim();
                    if (p.Length > 1024 || p.IndexOf('\0') >= 0) continue;
                    if (File.Exists(p) || Directory.Exists(p)) paths.Add(p);
                }
                ShowMainWindow();
                if (!_isBusy && paths.Count > 0) AddFiles(paths);
            }
            catch { }
            finally
            {
                if (acquired && qLock != null) try { qLock.ReleaseMutex(); } catch { }
                if (qLock != null) try { qLock.Dispose(); } catch { }
            }
        }

        public void OpenMediaToPptx(IEnumerable<string> explicitFiles, string appendPptx)
        {
            if (_mediaPptxDialog != null && !_mediaPptxDialog.IsDisposed && _mediaPptxDialog.Visible)
            {
                _mediaPptxDialog.BringToFront();
                _mediaPptxDialog.Activate();
                return;
            }
            List<string> files = new List<string>();
            string autoAppend = appendPptx;
            if (explicitFiles != null)
            {
                files.AddRange(explicitFiles);
            }
            else
            {
                List<string> pptxList = new List<string>();
                foreach (ListViewItem it in _list.Items)
                {
                    string p = Convert.ToString(it.Tag);
                    string ext = Path.GetExtension(p).ToLowerInvariant();
                    if (AppTools.MediaExts.Contains(ext) || AppTools.ImageExts.Contains(ext))
                        files.Add(p);
                    else if (ext == ".pptx")
                        pptxList.Add(p);
                }
                if (autoAppend == null && pptxList.Count == 1) autoAppend = pptxList[0];
            }

            using (MediaPptxDialog dlg = new MediaPptxDialog(files, _txtOutDir.Text, autoAppend, _settings))
            {
                _mediaPptxDialog = dlg;
                try
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.LastOutputPath))
                    {
                        _lastOutputPath = dlg.LastOutputPath;
                        _btnOpenLast.Enabled = true;
                    }
                }
                finally { _mediaPptxDialog = null; }
            }
        }

        public void AddPathsForZip(IEnumerable<string> paths)
        {
            if (_isBusy || paths == null) return;
            _list.BeginUpdate();
            try
            {
                foreach (string raw in paths)
                {
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    string y = raw.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    if (!File.Exists(y) && !Directory.Exists(y)) continue;
                    if (_list.Items.ContainsKey(y)) continue;

                    bool isDir = Directory.Exists(y);
                    string label = isDir ? ("[Klasör] " + Path.GetFileName(y)) : Path.GetFileName(y);
                    ListViewItem item = _list.Items.Add(y, label, -1);
                    item.Tag = y;
                    _addOrder[y] = _addOrder.Count;
                    if (isDir)
                    {
                        item.SubItems.Add(L.T("Klasör", "Folder"));
                    }
                    else
                    {
                        long fsize = 0;
                        try { fsize = new FileInfo(y).Length; } catch { }
                        item.SubItems.Add(AppTools.FormatFileSize(fsize));
                    }
                    item.SubItems.Add(L.T("Bekliyor", "Waiting"));
                }
            }
            finally { _list.EndUpdate(); }
            UpdateEmptyHint();
            SortList();
        }

        public void AddFiles(IEnumerable<string> paths)
        {
            if (_isBusy) return;
            bool zipMode = string.Equals(Convert.ToString(_cbFormat.SelectedItem), "zip", StringComparison.OrdinalIgnoreCase);
            bool switchedToZip = false;
            _list.BeginUpdate();
            try
            {
                foreach (string raw in paths)
                {
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    string y = raw.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    if (Directory.Exists(y))
                    {
                        if (zipMode)
                        {
                            if (!_list.Items.ContainsKey(y))
                            {
                                ListViewItem dirItem = _list.Items.Add(y, "[Klasör] " + Path.GetFileName(y), -1);
                                dirItem.Tag = y;
                                _addOrder[y] = _addOrder.Count;
                                dirItem.SubItems.Add(L.T("Klasör", "Folder"));
                                dirItem.SubItems.Add(L.T("Bekliyor", "Waiting"));
                            }
                            continue;
                        }
                        // Klasor icinde donusturulebilir dosya varsa ac, yoksa klasorun kendisini ZIP icin ekle
                        bool hasConvertible = false;
                        string[] dirFiles = new string[0];
                        try
                        {
                            dirFiles = Directory.GetFiles(y);
                            foreach (string df in dirFiles)
                            {
                                if (AppTools.AllInputExts.Contains(Path.GetExtension(df))) { hasConvertible = true; break; }
                            }
                        }
                        catch { }

                        if (hasConvertible)
                        {
                            try { AddFiles(dirFiles); } catch { }
                        }
                        else if (!_list.Items.ContainsKey(y))
                        {
                            ListViewItem dirItem = _list.Items.Add(y, "[Klasör] " + Path.GetFileName(y), -1);
                            dirItem.Tag = y;
                            _addOrder[y] = _addOrder.Count;
                            dirItem.SubItems.Add(L.T("Klasör", "Folder"));
                            dirItem.SubItems.Add(L.T("Bekliyor", "Waiting"));
                            switchedToZip = true;
                        }
                        continue;
                    }
                    if (!File.Exists(y)) continue;
                    bool isKnown = AppTools.AllInputExts.Contains(Path.GetExtension(y));
                    if (!isKnown && !zipMode)
                    {
                        // Desteklenmeyen herhangi bir dosya (.txt, .py, .exe, .json vb.) -> ZIP icin kabul et
                        switchedToZip = true;
                    }
                    if (_list.Items.ContainsKey(y)) continue;

                    ListViewItem item = _list.Items.Add(y, Path.GetFileName(y), -1);
                    item.Tag = y;
                    _addOrder[y] = _addOrder.Count;
                    long fsize = 0;
                    try { fsize = new FileInfo(y).Length; } catch { }
                    item.SubItems.Add(AppTools.FormatFileSize(fsize));
                    item.SubItems.Add(L.T("Bekliyor", "Waiting"));
                }
            }
            finally { _list.EndUpdate(); }
            if (switchedToZip && _cbFormat.Items.Contains("zip"))
                _cbFormat.SelectedItem = "zip";
            UpdateEmptyHint();
            SortList();
        }

        private void SortList()
        {
            if (_list.Items.Count < 2) return;
            List<ListViewItem> items = new List<ListViewItem>();
            foreach (ListViewItem it in _list.Items) items.Add(it);

            int mode = _cbSort.SelectedIndex;
            if (mode == 0)
            {
                bool allImages = true;
                foreach (ListViewItem it in items)
                {
                    if (!AppTools.ImageExts.Contains(Path.GetExtension(Convert.ToString(it.Tag))))
                    {
                        allImages = false;
                        break;
                    }
                }
                mode = allImages ? 2 : 1;
            }

            if (mode == 1)
            {
                items.Sort(delegate(ListViewItem a, ListViewItem b)
                {
                    string pa = Convert.ToString(a.Tag), pb = Convert.ToString(b.Tag);
                    int cmp = string.CompareOrdinal(AppTools.NaturalSortKey(pa), AppTools.NaturalSortKey(pb));
                    return cmp != 0 ? cmp : string.Compare(pa, pb, StringComparison.OrdinalIgnoreCase);
                });
            }
            else if (mode == 2)
            {
                Dictionary<string, DateTime> dates = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
                foreach (ListViewItem it in items)
                {
                    string p = Convert.ToString(it.Tag);
                    if (!dates.ContainsKey(p)) dates[p] = AppTools.CaptureTime(p);
                }
                items.Sort(delegate(ListViewItem a, ListViewItem b)
                {
                    string pa = Convert.ToString(a.Tag), pb = Convert.ToString(b.Tag);
                    int cmp = dates[pa].CompareTo(dates[pb]);
                    return cmp != 0 ? cmp : string.CompareOrdinal(AppTools.NaturalSortKey(pa), AppTools.NaturalSortKey(pb));
                });
            }
            else
            {
                items.Sort(delegate(ListViewItem a, ListViewItem b)
                {
                    int oa, ob;
                    _addOrder.TryGetValue(Convert.ToString(a.Tag), out oa);
                    _addOrder.TryGetValue(Convert.ToString(b.Tag), out ob);
                    return oa.CompareTo(ob);
                });
            }

            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (ListViewItem it in items) _list.Items.Add(it);
            _list.EndUpdate();
        }

        private void SetControlsEnabled(bool enabled)
        {
            _btnAdd.Enabled = enabled;
            if (_btnAddFolder != null) _btnAddFolder.Enabled = enabled;
            _btnRemove.Enabled = enabled;
            _btnClear.Enabled = enabled;
            _btnPickDir.Enabled = enabled;
            _btnBeside.Enabled = enabled;
            _cbFormat.Enabled = enabled;
            _numQuality.Enabled = enabled;
            _numMaxW.Enabled = enabled;
            _chkStripMeta.Enabled = enabled;
            _cbPdfMode.Enabled = enabled;
            _cbSort.Enabled = enabled;
            _btnStart.Text = enabled ? L.T("Dönüştür", "Convert") : L.T("İptal et", "Cancel");
        }

        private static double FileWeight(string path)
        {
            try { return Math.Max(1.0, new FileInfo(path).Length); }
            catch { return 1.0; }
        }

        private int MaxParallel()
        {
            if (_numParallel.Value > 0) return (int)_numParallel.Value;
            ulong total = NativeMethods.GetTotalMemoryBytes();
            if (total <= 4831838208UL) return 1; // <= 4.5 GB RAM: tek tek çalıştır
            if (total <= 9126805504UL) return Math.Max(1, Math.Min(2, Environment.ProcessorCount - 1));
            return Math.Max(1, Math.Min(4, Environment.ProcessorCount - 1));
        }

        private bool IsGameOrFullscreen()
        {
            if (!_chkGamePause.Checked) return false;
            return NativeMethods.IsFullscreenOrGameActive();
        }

        private static bool HasEnoughRam()
        {
            return NativeMethods.GetAvailableMemoryBytes() > 1610612736UL; // 1.5 GB
        }

        private bool CanRunParallel(string path)
        {
            string ext = Path.GetExtension(path);
            string target = Convert.ToString(_cbFormat.SelectedItem);
            bool manual = _numParallel.Value > 1;
            if (manual && AppTools.VideoExts.Contains(ext)) return true;
            if (target == "Arka planı sil") return manual && AppTools.ImageExts.Contains(ext);
            if (target == "Video küçült") return false;
            if (AppTools.ImageExts.Contains(ext)) return true;
            return AppTools.AudioExts.Contains(ext) && (target == "mp3" || target == "wav");
        }

        private void CleanupOfficeTrace()
        {
            if (string.IsNullOrEmpty(_officeTracePath)) return;
            try
            {
                if (_forceOfficeKill && File.Exists(_officeTracePath))
                {
                    string[] lines = File.ReadAllLines(_officeTracePath, Encoding.UTF8);
                    if (lines.Length > 0)
                    {
                        string progName = lines[0];
                        HashSet<int> oldPids = new HashSet<int>();
                        for (int i = 1; i < lines.Length; i++)
                        {
                            int pid;
                            if (int.TryParse(lines[i], out pid)) oldPids.Add(pid);
                        }
                        foreach (Process p in Process.GetProcessesByName(progName))
                        {
                            try
                            {
                                if (!oldPids.Contains(p.Id) && p.MainWindowHandle == IntPtr.Zero)
                                    p.Kill();
                            }
                            catch { }
                            p.Dispose();
                        }
                    }
                }
                try { if (File.Exists(_officeTracePath)) File.Delete(_officeTracePath); } catch { }
                string dir = _officeTracePath + ".d";
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
            catch { }
            _officeTracePath = null;
            _forceOfficeKill = false;
        }

        private void StartOrCancelConversion()
        {
            if (_isBusy) { CancelConversion(); return; }
            if (_list.Items.Count == 0) { DarkUi.ShowMessage("Önce dosya ekleyin.", "Çevirgeç"); return; }
            if (!string.IsNullOrEmpty(_txtOutDir.Text) && !Directory.Exists(_txtOutDir.Text))
            {
                DarkUi.ShowMessage("Kayıt klasörü bulunamadı.", "Çevirgeç");
                return;
            }

            string target = Convert.ToString(_cbFormat.SelectedItem);
            if (target == "pptx")
            {
                List<ListViewItem> pdfRows = new List<ListViewItem>();
                List<ListViewItem> wordRows = new List<ListViewItem>();
                List<string> mediaAndImages = new List<string>();
                List<string> pptxList = new List<string>();
                bool hasMedia = false;
                foreach (ListViewItem it in _list.Items)
                {
                    string p = Convert.ToString(it.Tag);
                    string ext = Path.GetExtension(p).ToLowerInvariant();
                    if (ext == ".pdf") pdfRows.Add(it);
                    else if (ext == ".docx" || ext == ".doc" || ext == ".rtf") wordRows.Add(it);
                    else if (AppTools.MediaExts.Contains(ext)) { hasMedia = true; mediaAndImages.Add(p); }
                    else if (AppTools.ImageExts.Contains(ext)) mediaAndImages.Add(p);
                    else if (ext == ".pptx") pptxList.Add(p);
                }
                if (hasMedia)
                {
                    OpenMediaToPptx(mediaAndImages, pptxList.Count == 1 ? pptxList[0] : null);
                    return;
                }
                if (wordRows.Count > 0)
                {
                    ConvertWordsToPptx(wordRows);
                    return;
                }
                if (pdfRows.Count > 0)
                {
                    ConvertPdfsToPptx(pdfRows);
                    return;
                }
                ConvertImagesToPptx();
                return;
            }
            if (target == "Tek PDF")
            {
                List<string> mergeables = new List<string>();
                bool hasDoc = false;
                foreach (ListViewItem it in _list.Items)
                {
                    string p = Convert.ToString(it.Tag);
                    string ext = Path.GetExtension(p).ToLowerInvariant();
                    if (ext == ".pdf" || ext == ".docx" || ext == ".doc" || ext == ".rtf" || ext == ".pptx" || ext == ".ppt")
                    {
                        hasDoc = true;
                        mergeables.Add(p);
                    }
                    else if (AppTools.ImageExts.Contains(ext))
                    {
                        mergeables.Add(p);
                    }
                }
                if (hasDoc)
                {
                    if (_mergeForm == null || _mergeForm.IsDisposed) _mergeForm = new MergeForm(this);
                    _mergeForm.OpenWithFiles(mergeables);
                    return;
                }
                ConvertToSinglePdf();
                return;
            }
            if (target == "Düzenlenebilir PDF")
            {
                ConvertToEditablePdfAsync();
                return;
            }
            if (target == "docx")
            {
                ConvertToDocxAsync();
                return;
            }
            if (target == "PDF küçült")
            {
                CompressPdfsAsync();
                return;
            }
            if (target == "PDF şifrele")
            {
                EncryptOrDecryptPdfsAsync();
                return;
            }
            if (target == "Metni kopyala")
            {
                CopyOcrTextAsync();
                return;
            }
            if (target == "zip")
            {
                ConvertToZipAsync();
                return;
            }

            _batchCustomName = "";
            if (_list.Items.Count > 1)
            {
                string extPreview = target;
                if (target == "Arka planı sil") extPreview = "png";
                else if (target == "Video küçült") extPreview = "mp4";
                bool cancelled;
                string chosen = DarkUi.PromptOutputName(
                    this,
                    "Toplu Dönüştürme Adı",
                    string.Format("{0} dosya dönüştürülecek. Ortak bir ad yazabilir veya boş bırakıp dosyaların kendi adlarını koruyabilirsiniz:", _list.Items.Count),
                    "",
                    extPreview,
                    true,
                    out cancelled);
                if (cancelled) return;
                _batchCustomName = chosen ?? "";
            }

            _isBusy = true;
            _curIndex = 0;
            _okCount = 0;
            _singleProc = null;
            _pool.Clear();
            _reservedOutputs.Clear();
            _progress.Maximum = 1000;
            _progress.Value = 0;
            _doneWeight = 0.0;
            _totalWeight = 0.0;
            foreach (ListViewItem it in _list.Items) _totalWeight += FileWeight(Convert.ToString(it.Tag));
            _pausedAt = null;
            _jobThrottle.SetPaused(false);
            _watch = Stopwatch.StartNew();

            SetControlsEnabled(false);
            AdvanceQueue();
            if (_isBusy) _queueTimer.Start();
        }

        private async void ConvertToEditablePdfAsync()
        {
            List<string> imgPaths = new List<string>();
            List<ListViewItem> pdfRows = new List<ListViewItem>();
            foreach (ListViewItem it in _list.Items)
            {
                string p = Convert.ToString(it.Tag);
                if (string.IsNullOrEmpty(p) || !File.Exists(p)) continue;
                string ext = Path.GetExtension(p).ToLowerInvariant();
                if (AppTools.ImageExts.Contains(ext)) imgPaths.Add(p);
                else if (ext == ".pdf") pdfRows.Add(it);
            }

            if (imgPaths.Count == 0 && pdfRows.Count == 0)
            {
                DarkUi.ShowMessage(this, L.T("Düzenlenebilir PDF (OCR) için listeye görsel (PNG/JPG/WEBP…) veya PDF ekleyin.", "Add images (PNG/JPG/WEBP…) or PDF files for Editable PDF (OCR)."), "Çevirgeç");
                return;
            }

            if (!PdfOcrEngine.IsWinRtOcrAvailable())
            {
                DarkUi.ShowMessage(this, L.T("Windows yerleşik OCR dili bulunamadı; PDF görsel olarak oluşturulacak.", "Windows built-in OCR language was not found; PDF will be created without OCR text layer."), "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            if (imgPaths.Count > 0 && pdfRows.Count == 0)
            {
                string first = imgPaths[0];
                string dir = !string.IsNullOrEmpty(_txtOutDir.Text) ? _txtOutDir.Text : Path.GetDirectoryName(first);
                string baseName;
                if (imgPaths.Count == 1)
                {
                    baseName = Path.GetFileNameWithoutExtension(first) + "_duzenlenebilir";
                }
                else
                {
                    bool cancelled;
                    baseName = DarkUi.PromptOutputName(
                        this,
                        L.T("Düzenlenebilir PDF Adı", "Editable PDF Name"),
                        string.Format(L.T("{0} görsel OCR ile tek düzenlenebilir PDF dosyasında birleştirilecek. Dosya adını yazın:", "{0} images will be combined into one OCR editable PDF. Enter the file name:"), imgPaths.Count),
                        "Duzenlenebilir_PDF",
                        "pdf",
                        false,
                        out cancelled);
                    if (cancelled) return;
                }

                string outPdf = AppTools.UniquePath(dir, baseName, "pdf", null);
                _isBusy = true;
                SetControlsEnabled(false);
                _progress.Maximum = 100;
                _progress.Value = 20;
                _lblSummary.Text = L.T("Düzenlenebilir PDF (OCR) hazırlanıyor…", "Building Editable PDF (OCR)…");
                foreach (ListViewItem it in _list.Items) it.SubItems[2].Text = L.T("OCR…", "OCR…");

                try
                {
                    int words = await Task.Run(delegate
                    {
                        return PdfOcrEngine.CreateSearchablePdfFromImages(imgPaths, outPdf, 88, 2400, true, delegate(string st)
                        {
                            try { if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(delegate { if (!IsDisposed) _lblSummary.Text = st; })); } catch { }
                        }, delegate { return !_isBusy; });
                    });
                    if (IsDisposed) return;
                    _progress.Value = 100;
                    foreach (ListViewItem it in _list.Items) it.SubItems[2].Text = L.T("Tamam", "Done");
                    _lastOutputPath = outPdf;
                    _btnOpenLast.Enabled = true;
                    _lblSummary.Text = L.T("%100 · Düzenlenebilir PDF hazır", "100% · Editable PDF ready");
                    DarkUi.ShowMessage(this, string.Format(
                        L.T("Düzenlenebilir (seçilebilir metinli) PDF hazır ({0} kelime tanındı):\n{1}", "Editable (searchable text) PDF ready ({0} words recognized):\n{1}"),
                        words, outPdf), "Çevirgeç");
                }
                catch (OperationCanceledException)
                {
                    _lblSummary.Text = L.T("İptal edildi.", "Cancelled.");
                }
                catch (Exception ex)
                {
                    _lblSummary.Text = L.T("Hata.", "Error.");
                    DarkUi.ShowMessage(this, L.T("Düzenlenebilir PDF oluşturulamadı:\n", "Could not create Editable PDF:\n") + ex.Message, "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally
                {
                    _isBusy = false;
                    if (!IsDisposed) { SetControlsEnabled(true); NativeMethods.TrimWorkingSetLight(); }
                }
                return;
            }

            // PDF dosyalarini OCR ile aranabilir/duzenlenebilir yap
            _isBusy = true;
            SetControlsEnabled(false);
            _progress.Maximum = Math.Max(1, pdfRows.Count);
            _progress.Value = 0;
            int ok = 0;
            int totalWords = 0;
            List<string> errs = new List<string>();
            try
            {
                for (int i = 0; i < pdfRows.Count; i++)
                {
                    if (!_isBusy) break;
                    ListViewItem row = pdfRows[i];
                    string src = Convert.ToString(row.Tag);
                    string dir = !string.IsNullOrEmpty(_txtOutDir.Text) ? _txtOutDir.Text : Path.GetDirectoryName(src);
                    string outPdf = AppTools.UniquePath(dir, Path.GetFileNameWithoutExtension(src) + "_duzenlenebilir", "pdf", null);
                    row.SubItems[2].Text = L.T("OCR işleniyor…", "Running OCR…");
                    try
                    {
                        int w = await Task.Run(delegate
                        {
                            return PdfOcrEngine.MakePdfSearchable(src, outPdf, delegate(string st)
                            {
                                try { if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(delegate { if (!IsDisposed) { row.SubItems[2].Text = st; _lblSummary.Text = st; } })); } catch { }
                            }, delegate { return !_isBusy; });
                        });
                        totalWords += w;
                        ok++;
                        _lastOutputPath = outPdf;
                        _btnOpenLast.Enabled = true;
                        row.SubItems[2].Text = L.T("Tamam", "Done");
                    }
                    catch (OperationCanceledException) { row.SubItems[2].Text = L.T("İptal edildi", "Cancelled"); break; }
                    catch (Exception ex) { row.SubItems[2].Text = L.T("Hata", "Error"); row.ToolTipText = ex.Message; errs.Add(Path.GetFileName(src) + ": " + ex.Message); }
                    _progress.Value = Math.Min(_progress.Maximum, i + 1);
                }
            }
            finally
            {
                _isBusy = false;
                if (!IsDisposed) { SetControlsEnabled(true); NativeMethods.TrimWorkingSetLight(); }
            }

            if (errs.Count > 0)
                DarkUi.ShowMessage(this, string.Format(L.T("Tamamlandı ({0}/{1}). Bazı hatalar:\n\n{2}", "Completed ({0}/{1}). Some errors:\n\n{2}"), ok, pdfRows.Count, string.Join("\n", errs.ToArray())), "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else if (ok > 0)
                DarkUi.ShowMessage(this, string.Format(L.T("Düzenlenebilir PDF hazır ({0} kelime tanındı):\n{1}", "Editable PDF ready ({0} words recognized):\n{1}"), totalWords, _lastOutputPath), "Çevirgeç");
        }

        private async void ConvertToDocxAsync()
        {
            List<ListViewItem> pdfRows = new List<ListViewItem>();
            List<ListViewItem> imgRows = new List<ListViewItem>();
            foreach (ListViewItem it in _list.Items)
            {
                string p = Convert.ToString(it.Tag);
                if (string.IsNullOrEmpty(p) || !File.Exists(p)) continue;
                string ext = Path.GetExtension(p).ToLowerInvariant();
                if (ext == ".pdf") pdfRows.Add(it);
                else if (AppTools.ImageExts.Contains(ext)) imgRows.Add(it);
            }
            if (pdfRows.Count == 0 && imgRows.Count == 0)
            {
                DarkUi.ShowMessage(this, L.T("Word (DOCX) dönüşümü için listeye PDF veya görsel ekleyin.", "Add PDF or image files for Word (DOCX) conversion."), "Çevirgeç");
                return;
            }

            _isBusy = true;
            SetControlsEnabled(false);
            _progress.Maximum = Math.Max(1, pdfRows.Count + (imgRows.Count > 0 ? 1 : 0));
            _progress.Value = 0;
            int ok = 0;
            string engineUsed = "";
            List<string> errs = new List<string>();
            try
            {
                for (int i = 0; i < pdfRows.Count; i++)
                {
                    if (!_isBusy) break;
                    ListViewItem row = pdfRows[i];
                    string src = Convert.ToString(row.Tag);
                    string dir = !string.IsNullOrEmpty(_txtOutDir.Text) ? _txtOutDir.Text : Path.GetDirectoryName(src);
                    string outDocx = AppTools.UniquePath(dir, Path.GetFileNameWithoutExtension(src), "docx", null);
                    row.SubItems[2].Text = L.T("DOCX hazırlanıyor…", "Building DOCX…");
                    try
                    {
                        engineUsed = await Task.Run(delegate
                        {
                            return PdfOcrEngine.ConvertPdfToDocx(src, outDocx, delegate(string st)
                            {
                                try { if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(delegate { if (!IsDisposed) { row.SubItems[2].Text = st; _lblSummary.Text = st; } })); } catch { }
                            }, delegate { return !_isBusy; });
                        });
                        ok++;
                        _lastOutputPath = outDocx;
                        _btnOpenLast.Enabled = true;
                        row.SubItems[2].Text = L.T("Tamam", "Done");
                    }
                    catch (OperationCanceledException) { row.SubItems[2].Text = L.T("İptal edildi", "Cancelled"); break; }
                    catch (Exception ex) { row.SubItems[2].Text = L.T("Hata", "Error"); row.ToolTipText = ex.Message; errs.Add(Path.GetFileName(src) + ": " + ex.Message); }
                    _progress.Value = Math.Min(_progress.Maximum, i + 1);
                }

                if (_isBusy && imgRows.Count > 0)
                {
                    string first = Convert.ToString(imgRows[0].Tag);
                    string dir = !string.IsNullOrEmpty(_txtOutDir.Text) ? _txtOutDir.Text : Path.GetDirectoryName(first);
                    string outDocx = AppTools.UniquePath(dir, Path.GetFileNameWithoutExtension(first), "docx", null);
                    try
                    {
                        await Task.Run(delegate
                        {
                            List<string> pageTexts = new List<string>();
                            for (int j = 0; j < imgRows.Count; j++)
                            {
                                if (!_isBusy) throw new OperationCanceledException();
                                string p = Convert.ToString(imgRows[j].Tag);
                                OcrPageResult r = PdfOcrEngine.RecognizeImageWords(p);
                                pageTexts.Add(r != null ? (r.FullText ?? "") : "");
                            }
                            PdfOcrEngine.CreateEditableDocxFromPages(pageTexts, outDocx);
                        });
                        engineUsed = "Windows OCR";
                        ok++;
                        _lastOutputPath = outDocx;
                        _btnOpenLast.Enabled = true;
                        foreach (ListViewItem ir in imgRows) ir.SubItems[2].Text = L.T("Tamam", "Done");
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex) { errs.Add(ex.Message); }
                    _progress.Value = _progress.Maximum;
                }
            }
            finally
            {
                _isBusy = false;
                if (!IsDisposed) { SetControlsEnabled(true); NativeMethods.TrimWorkingSetLight(); }
            }

            if (errs.Count > 0)
                DarkUi.ShowMessage(this, L.T("Bazı dosyalar DOCX'e çevrilemedi:\n\n", "Some files could not be converted to DOCX:\n\n") + string.Join("\n", errs.ToArray()), "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else if (ok > 0)
                DarkUi.ShowMessage(this, string.Format(L.T("Düzenlenebilir Word belgesi hazır ({0}):\n{1}", "Editable Word document ready ({0}):\n{1}"), engineUsed, _lastOutputPath), "Çevirgeç");
        }

        private async void CompressPdfsAsync()
        {
            List<ListViewItem> pdfRows = new List<ListViewItem>();
            foreach (ListViewItem it in _list.Items)
            {
                string p = Convert.ToString(it.Tag);
                if (!string.IsNullOrEmpty(p) && File.Exists(p) && string.Equals(Path.GetExtension(p), ".pdf", StringComparison.OrdinalIgnoreCase))
                    pdfRows.Add(it);
            }
            if (pdfRows.Count == 0)
            {
                DarkUi.ShowMessage(this, L.T("PDF küçültmek için listeye PDF dosyası ekleyin.", "Add PDF files to compress."), "Çevirgeç");
                return;
            }

            int level;
            if (!PdfOcrEngine.PromptPdfCompressLevel(this, out level)) return;

            _isBusy = true;
            SetControlsEnabled(false);
            _progress.Maximum = pdfRows.Count;
            _progress.Value = 0;
            int ok = 0;
            long beforeSum = 0, afterSum = 0;
            List<string> errs = new List<string>();
            try
            {
                for (int i = 0; i < pdfRows.Count; i++)
                {
                    if (!_isBusy) break;
                    ListViewItem row = pdfRows[i];
                    string src = Convert.ToString(row.Tag);
                    string dir = !string.IsNullOrEmpty(_txtOutDir.Text) ? _txtOutDir.Text : Path.GetDirectoryName(src);
                    string outPdf = AppTools.UniquePath(dir, Path.GetFileNameWithoutExtension(src) + "_kucuk", "pdf", null);
                    row.SubItems[2].Text = L.T("Küçültülüyor…", "Compressing…");
                    try
                    {
                        long bLen = new FileInfo(src).Length;
                        await Task.Run(delegate
                        {
                            PdfOcrEngine.CompressPdf(src, outPdf, level, delegate(string st)
                            {
                                try { if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(delegate { if (!IsDisposed) { row.SubItems[2].Text = st; _lblSummary.Text = st; } })); } catch { }
                            }, delegate { return !_isBusy; });
                        });
                        long aLen = new FileInfo(outPdf).Length;
                        beforeSum += bLen;
                        afterSum += aLen;
                        ok++;
                        _lastOutputPath = outPdf;
                        _btnOpenLast.Enabled = true;
                        row.SubItems[2].Text = string.Format("{0} → {1}", AppTools.FormatFileSize(bLen), AppTools.FormatFileSize(aLen));
                    }
                    catch (OperationCanceledException) { row.SubItems[2].Text = L.T("İptal edildi", "Cancelled"); break; }
                    catch (Exception ex) { row.SubItems[2].Text = L.T("Hata", "Error"); row.ToolTipText = ex.Message; errs.Add(Path.GetFileName(src) + ": " + ex.Message); }
                    _progress.Value = i + 1;
                }
            }
            finally
            {
                _isBusy = false;
                if (!IsDisposed) { SetControlsEnabled(true); NativeMethods.TrimWorkingSetLight(); }
            }

            if (errs.Count > 0)
                DarkUi.ShowMessage(this, L.T("Bazı PDF'ler küçültülemedi:\n\n", "Some PDFs could not be compressed:\n\n") + string.Join("\n", errs.ToArray()), "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else if (ok > 0)
            {
                double savedPct = beforeSum > 0 ? Math.Max(0.0, (1.0 - (double)afterSum / beforeSum) * 100.0) : 0.0;
                DarkUi.ShowMessage(this, string.Format(
                    L.T("PDF küçültüldü: {0} → {1} (%{2:0} tasarruf)\n{3}", "PDF compressed: {0} → {1} ({2:0}% smaller)\n{3}"),
                    AppTools.FormatFileSize(beforeSum), AppTools.FormatFileSize(afterSum), savedPct, _lastOutputPath), "Çevirgeç");
            }
        }

        private async void EncryptOrDecryptPdfsAsync()
        {
            List<ListViewItem> pdfRows = new List<ListViewItem>();
            foreach (ListViewItem it in _list.Items)
            {
                string p = Convert.ToString(it.Tag);
                if (!string.IsNullOrEmpty(p) && File.Exists(p) && string.Equals(Path.GetExtension(p), ".pdf", StringComparison.OrdinalIgnoreCase))
                    pdfRows.Add(it);
            }
            if (pdfRows.Count == 0)
            {
                DarkUi.ShowMessage(this, L.T("PDF şifreleme / şifre kaldırma için listeye PDF dosyası ekleyin.", "Add PDF files to encrypt or unlock."), "Çevirgeç");
                return;
            }

            bool isDecrypt;
            string password;
            if (!PdfOcrEngine.PromptPdfSecurity(this, out isDecrypt, out password)) return;

            _isBusy = true;
            SetControlsEnabled(false);
            _progress.Maximum = pdfRows.Count;
            _progress.Value = 0;
            int ok = 0;
            List<string> errs = new List<string>();
            try
            {
                for (int i = 0; i < pdfRows.Count; i++)
                {
                    if (!_isBusy) break;
                    ListViewItem row = pdfRows[i];
                    string src = Convert.ToString(row.Tag);
                    string dir = !string.IsNullOrEmpty(_txtOutDir.Text) ? _txtOutDir.Text : Path.GetDirectoryName(src);
                    string suffix = isDecrypt ? "_sifresiz" : "_sifreli";
                    string outPdf = AppTools.UniquePath(dir, Path.GetFileNameWithoutExtension(src) + suffix, "pdf", null);
                    row.SubItems[2].Text = isDecrypt ? L.T("Şifre kaldırılıyor…", "Unlocking…") : L.T("Şifreleniyor…", "Encrypting…");
                    try
                    {
                        await Task.Run(delegate
                        {
                            if (isDecrypt) PdfOcrEngine.DecryptPdf(src, outPdf, password);
                            else PdfOcrEngine.EncryptPdf(src, outPdf, password);
                        });
                        ok++;
                        _lastOutputPath = outPdf;
                        _btnOpenLast.Enabled = true;
                        row.SubItems[2].Text = L.T("Tamam", "Done");
                    }
                    catch (Exception ex) { row.SubItems[2].Text = L.T("Hata", "Error"); row.ToolTipText = ex.Message; errs.Add(Path.GetFileName(src) + ": " + ex.Message); }
                    _progress.Value = i + 1;
                }
            }
            finally
            {
                password = "";
                _isBusy = false;
                if (!IsDisposed) { SetControlsEnabled(true); NativeMethods.TrimWorkingSetLight(); }
            }

            if (errs.Count > 0)
                DarkUi.ShowMessage(this, string.Join("\n", errs.ToArray()), "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else if (ok > 0)
                DarkUi.ShowMessage(this, (isDecrypt
                    ? L.T("PDF şifresi kaldırıldı:\n", "PDF password removed:\n")
                    : L.T("PDF AES-256 ile şifrelendi:\n", "PDF encrypted with AES-256:\n")) + _lastOutputPath, "Çevirgeç");
        }

        private async void CopyOcrTextAsync()
        {
            List<string> inputs = new List<string>();
            foreach (ListViewItem it in _list.Items)
            {
                string p = Convert.ToString(it.Tag);
                if (string.IsNullOrEmpty(p) || !File.Exists(p)) continue;
                string ext = Path.GetExtension(p).ToLowerInvariant();
                if (AppTools.ImageExts.Contains(ext) || ext == ".pdf") inputs.Add(p);
            }
            if (inputs.Count == 0)
            {
                DarkUi.ShowMessage(this, L.T("Metin kopyalamak (OCR) için listeye görsel veya PDF ekleyin.", "Add image or PDF files to extract text (OCR)."), "Çevirgeç");
                return;
            }
            if (!PdfOcrEngine.IsWinRtOcrAvailable())
            {
                DarkUi.ShowMessage(this, L.T("Bu bilgisayarda Windows OCR dil paketi bulunamadı.", "Windows OCR language pack is not installed on this PC."), "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _isBusy = true;
            SetControlsEnabled(false);
            _progress.Maximum = 100;
            _progress.Value = 25;
            _lblSummary.Text = L.T("Metin okunuyor (OCR)…", "Recognizing text (OCR)…");

            string combined = "";
            string firstName = Path.GetFileName(inputs[0]);
            try
            {
                combined = await Task.Run(delegate
                {
                    StringBuilder sb = new StringBuilder();
                    foreach (string inp in inputs)
                    {
                        if (!_isBusy) throw new OperationCanceledException();
                        string ext = Path.GetExtension(inp).ToLowerInvariant();
                        if (ext == ".pdf")
                        {
                            string tmp = Path.Combine(Path.GetTempPath(), "cevirgec_ocrtxt_" + Guid.NewGuid().ToString("N"));
                            Directory.CreateDirectory(tmp);
                            try
                            {
                                List<string> pages = ConversionEngine.RenderPdfPages(inp, tmp, null, delegate { return !_isBusy; });
                                for (int pi = 0; pi < pages.Count; pi++)
                                {
                                    if (!_isBusy) throw new OperationCanceledException();
                                    OcrPageResult r = PdfOcrEngine.RecognizeImageWords(pages[pi]);
                                    if (r != null && !string.IsNullOrWhiteSpace(r.FullText))
                                    {
                                        if (sb.Length > 0) sb.AppendLine().AppendLine();
                                        sb.Append(r.FullText);
                                    }
                                }
                            }
                            finally { try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { } }
                        }
                        else
                        {
                            OcrPageResult r = PdfOcrEngine.RecognizeImageWords(inp);
                            if (r != null && !string.IsNullOrWhiteSpace(r.FullText))
                            {
                                if (sb.Length > 0) sb.AppendLine().AppendLine();
                                sb.Append(r.FullText);
                            }
                        }
                    }
                    return sb.ToString();
                });

                if (IsDisposed) return;
                _progress.Value = 100;
                _lblSummary.Text = L.T("%100 · Metin okundu", "100% · Text extracted");
                PdfOcrEngine.ShowOcrTextDialog(this, firstName, combined);
            }
            catch (OperationCanceledException)
            {
                _lblSummary.Text = L.T("İptal edildi.", "Cancelled.");
            }
            catch (Exception ex)
            {
                DarkUi.ShowMessage(this, L.T("Metin okunamadı:\n", "Could not extract text:\n") + ex.Message, "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                _isBusy = false;
                if (!IsDisposed) { SetControlsEnabled(true); NativeMethods.TrimWorkingSetLight(); }
            }
        }

        private async void ConvertToZipAsync()
        {
            List<string> inputs = new List<string>();
            foreach (ListViewItem it in _list.Items)
            {
                string p = Convert.ToString(it.Tag);
                if (!string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p)))
                    inputs.Add(p);
            }
            if (inputs.Count == 0)
            {
                DarkUi.ShowMessage("ZIP için önce dosya veya klasör ekleyin.", "Çevirgeç");
                return;
            }

            string first = inputs[0].TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string outDir = !string.IsNullOrEmpty(_txtOutDir.Text) ? _txtOutDir.Text : Path.GetDirectoryName(first);
            if (string.IsNullOrEmpty(outDir)) outDir = AppTools.GetDownloadsCevirgecDir();

            string zipBase;
            if (inputs.Count == 1)
            {
                zipBase = Directory.Exists(first) ? Path.GetFileName(first) : Path.GetFileNameWithoutExtension(first);
                if (string.IsNullOrWhiteSpace(zipBase)) zipBase = "Arsiv";
            }
            else
            {
                bool cancelled;
                zipBase = DarkUi.PromptOutputName(
                    this,
                    "ZIP Arşivi Adı",
                    string.Format("{0} öğe tek ZIP dosyasında sıkıştırılacak. Arşiv adını yazın:", inputs.Count),
                    "Arsiv",
                    "zip",
                    false,
                    out cancelled);
                if (cancelled) return;
            }

            string outZip = AppTools.UniquePath(outDir, zipBase, "zip", null);
            _isBusy = true;
            SetControlsEnabled(false);
            _progress.Maximum = 1000;
            _progress.Value = 0;
            _lblSummary.Text = L.T("ZIP arşivi oluşturuluyor…", "Creating ZIP archive…");
            foreach (ListViewItem it in _list.Items) it.SubItems[2].Text = L.T("Sıkıştırılıyor…", "Zipping…");

            try
            {
                int addedCount = await Task.Run(delegate
                {
                    return ConversionEngine.CreateZipArchive(inputs, outZip, delegate(string itemName, int cur, int total)
                    {
                        try
                        {
                            if (!IsDisposed && IsHandleCreated)
                            {
                                BeginInvoke(new Action(delegate
                                {
                                    if (IsDisposed) return;
                                    int pct = total > 0 ? Math.Max(0, Math.Min(1000, (int)(cur * 1000L / total))) : 0;
                                    _progress.Value = pct;
                                    _lblSummary.Text = string.Format("{0} ({1}/{2}): {3}",
                                        L.T("ZIP oluşturuluyor", "Creating ZIP"), cur, total, Path.GetFileName(itemName.TrimEnd('/')));
                                }));
                            }
                        }
                        catch { }
                    }, delegate { return !_isBusy; });
                });

                if (IsDisposed) return;
                _progress.Value = 1000;
                foreach (ListViewItem it in _list.Items) it.SubItems[2].Text = L.T("Tamam", "Done");
                _lastOutputPath = outZip;
                _btnOpenLast.Enabled = true;
                _lblSummary.Text = L.T("%100 · ZIP hazır", "100% · ZIP ready");
                DarkUi.ShowMessage(this, string.Format("{0} ({1} {2}):\n{3}",
                    L.T("ZIP arşivi hazır", "ZIP archive ready"), addedCount, L.T("öğe", "items"), outZip), "Çevirgeç");
            }
            catch (OperationCanceledException)
            {
                foreach (ListViewItem it in _list.Items) it.SubItems[2].Text = L.T("İptal edildi", "Cancelled");
                _lblSummary.Text = L.T("İptal edildi.", "Cancelled.");
            }
            catch (Exception ex)
            {
                foreach (ListViewItem it in _list.Items) it.SubItems[2].Text = L.T("Hata", "Error");
                _lblSummary.Text = L.T("Hata.", "Error.");
                DarkUi.ShowMessage(this, L.T("ZIP oluşturulamadı:\n", "Could not create ZIP:\n") + ex.Message, "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _isBusy = false;
                if (!IsDisposed)
                {
                    SetControlsEnabled(true);
                    NativeMethods.TrimWorkingSetLight();
                }
            }
        }

        private async void ExtractZipFilesAsync(string[] zipFiles)
        {
            _isBusy = true;
            SetControlsEnabled(false);
            _progress.Maximum = Math.Max(1, zipFiles.Length);
            _progress.Value = 0;
            _lblSummary.Text = L.T("ZIP çıkarılıyor…", "Extracting ZIP…");

            int ok = 0;
            string lastDir = null;
            List<string> errs = new List<string>();
            try
            {
                await Task.Run(delegate
                {
                    for (int i = 0; i < zipFiles.Length; i++)
                    {
                        if (!_isBusy) throw new OperationCanceledException();
                        string zf = zipFiles[i];
                        if (!File.Exists(zf)) continue;
                        string parent = !string.IsNullOrEmpty(_txtOutDir.Text) ? _txtOutDir.Text : Path.GetDirectoryName(zf);
                        string folderBase = Path.GetFileNameWithoutExtension(zf);
                        string dest = Path.Combine(parent, folderBase);
                        int n = 1;
                        while (Directory.Exists(dest))
                        {
                            dest = Path.Combine(parent, string.Format("{0} ({1})", folderBase, n));
                            n++;
                        }
                        try
                        {
                            ConversionEngine.ExtractZipSafely(zf, dest, delegate { return !_isBusy; });
                            ok++;
                            lastDir = dest;
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception ex) { errs.Add(Path.GetFileName(zf) + ": " + ex.Message); }
                    }
                });

                if (IsDisposed) return;
                _progress.Value = _progress.Maximum;
                if (!string.IsNullOrEmpty(lastDir))
                {
                    _lastOutputPath = lastDir;
                    _btnOpenLast.Enabled = true;
                }
                if (errs.Count > 0)
                    DarkUi.ShowMessage(this, L.T("Bazı ZIP dosyaları çıkarılamadı:\n\n", "Some ZIP files could not be extracted:\n\n") + string.Join("\n", errs.ToArray()), "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                else if (ok > 0)
                    DarkUi.ShowMessage(this, L.T("ZIP klasöre çıkarıldı:\n", "ZIP extracted to folder:\n") + lastDir, "Çevirgeç");
            }
            catch (OperationCanceledException)
            {
                _lblSummary.Text = L.T("İptal edildi.", "Cancelled.");
            }
            finally
            {
                _isBusy = false;
                if (!IsDisposed)
                {
                    SetControlsEnabled(true);
                    NativeMethods.TrimWorkingSetLight();
                }
            }
        }

        private async void ConvertToSinglePdf()
        {
            List<string> args = new List<string>();
            string firstPath = null;
            foreach (ListViewItem it in _list.Items)
            {
                string p = Convert.ToString(it.Tag);
                string ext = Path.GetExtension(p);
                if (!AppTools.ImageExts.Contains(ext)) continue;
                if (firstPath == null) firstPath = p;
                bool isTiff = string.Equals(ext, ".tif", StringComparison.OrdinalIgnoreCase) || string.Equals(ext, ".tiff", StringComparison.OrdinalIgnoreCase);
                args.Add(AppTools.QuoteArg(isTiff ? p : p + "[0]"));
            }
            if (args.Count == 0) { DarkUi.ShowMessage("Listeye resim ekleyin.", "Çevirgeç"); return; }
            string dir = !string.IsNullOrEmpty(_txtOutDir.Text) ? _txtOutDir.Text : Path.GetDirectoryName(firstPath);
            string baseName;
            if (args.Count == 1)
            {
                baseName = Path.GetFileNameWithoutExtension(firstPath);
            }
            else
            {
                bool cancelled;
                baseName = DarkUi.PromptOutputName(
                    this,
                    "PDF Dosya Adı",
                    string.Format("{0} görsel tek PDF dosyasında birleştirilecek. Dosya adını yazın:", args.Count),
                    "Birlesik",
                    "pdf",
                    false,
                    out cancelled);
                if (cancelled) return;
            }
            string outPdf = AppTools.UniquePath(dir, baseName, "pdf", null);
            string cmdArgs = AppTools.MagickLimits() + " " + string.Join(" ", args.ToArray()) + " -auto-orient -background white -alpha remove " + AppTools.QuoteArg(AppTools.EscapeMagickOutPath(outPdf));

            _isBusy = true;
            SetControlsEnabled(false);
            _progress.Maximum = 100;
            _progress.Value = 35;
            _lblSummary.Text = L.T("Tek PDF oluşturuluyor…", "Creating single PDF…");
            try
            {
                string err = "";
                int rc = await Task.Run(delegate
                {
                    string e2;
                    int code = ConversionEngine.RunProcessSync(AppTools.Magick, cmdArgs, out e2);
                    err = e2 ?? "";
                    return code;
                });
                if (IsDisposed) return;
                if (rc == 0 && File.Exists(outPdf))
                {
                    _progress.Value = 100;
                    _lastOutputPath = outPdf;
                    _btnOpenLast.Enabled = true;
                    _lblSummary.Text = L.T("%100 · PDF hazır", "100% · PDF ready");
                    DarkUi.ShowMessage("PDF hazır:\n" + outPdf, "Çevirgeç");
                }
                else
                {
                    _progress.Value = 0;
                    _lblSummary.Text = L.T("Hata.", "Error.");
                    DarkUi.ShowMessage("PDF oluşturulamadı.\n" + err, "Çevirgeç");
                }
            }
            finally
            {
                _isBusy = false;
                if (!IsDisposed)
                {
                    SetControlsEnabled(true);
                    NativeMethods.TrimWorkingSetLight();
                }
            }
        }

        private async void ConvertImagesToPptx()
        {
            List<ListViewItem> imgRows = new List<ListViewItem>();
            List<ListViewItem> pptxRows = new List<ListViewItem>();
            foreach (ListViewItem it in _list.Items)
            {
                string ext = Path.GetExtension(Convert.ToString(it.Tag));
                if (AppTools.ImageExts.Contains(ext)) imgRows.Add(it);
                else if (string.Equals(ext, ".pptx", StringComparison.OrdinalIgnoreCase)) pptxRows.Add(it);
            }
            if (imgRows.Count == 0) { DarkUi.ShowMessage("PPTX için listeye resim veya PDF ekleyin.", "Çevirgeç"); return; }
            if (pptxRows.Count > 1) { DarkUi.ShowMessage("Fotoğraf eklemek için listede tek bir PPTX bırakın.", "Çevirgeç"); return; }

            List<string> imgPaths = new List<string>();
            foreach (ListViewItem it in imgRows) imgPaths.Add(Convert.ToString(it.Tag));

            if (pptxRows.Count == 1)
            {
                string src = Convert.ToString(pptxRows[0].Tag);
                string dir = !string.IsNullOrEmpty(_txtOutDir.Text) ? _txtOutDir.Text : Path.GetDirectoryName(src);
                string defaultBase = Path.GetFileNameWithoutExtension(src) + " (eklendi)";
                string chosenBase = defaultBase;
                if (imgPaths.Count > 1)
                {
                    bool cancelled;
                    chosenBase = DarkUi.PromptOutputName(
                        this,
                        "Sunum Adı",
                        string.Format("{0} görsel sunuma eklenecek. Çıktı sunumunun adını yazın:", imgPaths.Count),
                        defaultBase,
                        "pptx",
                        false,
                        out cancelled);
                    if (cancelled) return;
                }
                string outPptx = AppTools.UniquePath(dir, chosenBase, "pptx", null);
                _isBusy = true;
                SetControlsEnabled(false);
                _progress.Maximum = 100;
                _progress.Value = 35;
                _lblSummary.Text = L.T("Görseller sunuma ekleniyor…", "Appending images to presentation…");
                try
                {
                    await Task.Run(delegate { ConversionEngine.AppendImagesToPptx(src, imgPaths, outPptx); });
                    if (IsDisposed) return;
                    foreach (ListViewItem it in imgRows) it.SubItems[2].Text = L.T("Eklendi", "Added");
                    _progress.Value = 100;
                    _lastOutputPath = outPptx; _btnOpenLast.Enabled = true;
                    _lblSummary.Text = L.T("%100 · PPTX hazır", "100% · PPTX ready");
                    DarkUi.ShowMessage(string.Format("{0} fotoğraf sunumun sonuna eklendi:\n{1}", imgRows.Count, outPptx), "Çevirgeç");
                }
                catch (Exception ex) { DarkUi.ShowMessage("Fotoğraflar eklenemedi:\n" + ex.Message, "Çevirgeç"); }
                finally
                {
                    _isBusy = false;
                    if (!IsDisposed) { SetControlsEnabled(true); NativeMethods.TrimWorkingSetLight(); }
                }
                return;
            }

            string outDir = !string.IsNullOrEmpty(_txtOutDir.Text) ? _txtOutDir.Text : Path.GetDirectoryName(imgPaths[0]);
            string pptxBase;
            if (imgPaths.Count == 1)
            {
                pptxBase = Path.GetFileNameWithoutExtension(imgPaths[0]);
            }
            else
            {
                bool cancelled;
                pptxBase = DarkUi.PromptOutputName(
                    this,
                    "PowerPoint Sunum Adı",
                    string.Format("{0} görselden PowerPoint sunumu oluşturulacak. Sunum adını yazın:", imgPaths.Count),
                    "Sunum",
                    "pptx",
                    false,
                    out cancelled);
                if (cancelled) return;
            }
            string targetPptx = AppTools.UniquePath(outDir, pptxBase, "pptx", null);
            _isBusy = true;
            SetControlsEnabled(false);
            _progress.Maximum = 100;
            _progress.Value = 35;
            _lblSummary.Text = L.T("PPTX sunumu oluşturuluyor…", "Creating PPTX presentation…");
            try
            {
                await Task.Run(delegate { ConversionEngine.CreatePptxFromImages(imgPaths, targetPptx); });
                if (IsDisposed) return;
                foreach (ListViewItem it in imgRows) it.SubItems[2].Text = L.T("Eklendi", "Added");
                _progress.Value = 100;
                _lastOutputPath = targetPptx; _btnOpenLast.Enabled = true;
                _lblSummary.Text = L.T("%100 · PPTX hazır", "100% · PPTX ready");
                DarkUi.ShowMessage("Sunum oluşturuldu:\n" + targetPptx, "Çevirgeç");
            }
            catch (Exception ex) { DarkUi.ShowMessage("Sunum oluşturulamadı:\n" + ex.Message, "Çevirgeç"); }
            finally
            {
                _isBusy = false;
                if (!IsDisposed) { SetControlsEnabled(true); NativeMethods.TrimWorkingSetLight(); }
            }
        }

        private void ConvertWordsToPptx(List<ListViewItem> wordRows)
        {
            string customPrefix = "";
            if (wordRows.Count > 1)
            {
                bool cancelled;
                customPrefix = DarkUi.PromptOutputName(
                    this,
                    "Word → PPTX Çıktı Adı",
                    string.Format("{0} Word belgesi PPTX'e dönüştürülecek. Ortak bir ad yazabilir veya boş bırakıp kendi adlarını koruyabilirsiniz:", wordRows.Count),
                    "",
                    "pptx",
                    true,
                    out cancelled);
                if (cancelled) return;
            }

            _isBusy = true;
            SetControlsEnabled(false);
            _progress.Value = 0;
            _progress.Maximum = wordRows.Count;
            int ok = 0;
            List<string> errors = new List<string>();
            try
            {
                for (int i = 0; i < wordRows.Count; i++)
                {
                    if (!_isBusy) break;
                    ListViewItem row = wordRows[i];
                    string src = Convert.ToString(row.Tag);
                    string dir = !string.IsNullOrEmpty(_txtOutDir.Text) ? _txtOutDir.Text : Path.GetDirectoryName(src);
                    string baseName = (!string.IsNullOrEmpty(customPrefix) && wordRows.Count > 1)
                        ? string.Format("{0}_{1:D2}", customPrefix, i + 1)
                        : Path.GetFileNameWithoutExtension(src);
                    string outPptx = AppTools.UniquePath(dir, baseName, "pptx", null);
                    string tmpPdf = Path.Combine(Path.GetTempPath(), "cevirgec_w2p_" + Guid.NewGuid().ToString("N") + ".pdf");
                    string trace = Path.Combine(Path.GetTempPath(), "cevirgec_w2pt_" + Guid.NewGuid().ToString("N"));
                    string tmpDir = Path.Combine(Path.GetTempPath(), "cevirgec_w2pi_" + Guid.NewGuid().ToString("N"));
                    try
                    {
                        row.SubItems[2].Text = "Word → PDF (birebir)…";
                        Application.DoEvents();
                        _officeTracePath = trace;
                        _forceOfficeKill = false;
                        ProcessStartInfo psi = new ProcessStartInfo
                        {
                            FileName = Application.ExecutablePath,
                            Arguments = string.Format("-ofis {0} {1} pdf {2}",
                                AppTools.QuoteArg(src), AppTools.QuoteArg(tmpPdf), AppTools.QuoteArg(trace)),
                            UseShellExecute = false,
                            CreateNoWindow = true,
                            RedirectStandardError = true,
                            StandardErrorEncoding = Encoding.UTF8
                        };
                        using (Process proc = Process.Start(psi))
                        {
                            Task<string> errT = proc.StandardError.ReadToEndAsync();
                            DateTime deadline = DateTime.Now.AddSeconds(120);
                            while (!proc.HasExited)
                            {
                                if (!_isBusy) { try { proc.Kill(); } catch { } _forceOfficeKill = true; throw new OperationCanceledException(); }
                                if (DateTime.Now > deadline) { try { proc.Kill(); } catch { } _forceOfficeKill = true; throw new Exception("Microsoft Word 2 dakikada yanıt vermedi."); }
                                Application.DoEvents();
                                Thread.Sleep(100);
                            }
                            string errTxt = "";
                            try { errT.Wait(1500); if (errT.IsCompleted) errTxt = errT.Result ?? ""; } catch { }
                            if (proc.ExitCode != 0 || !File.Exists(tmpPdf))
                                throw new Exception("Word belgesi PDF'ye aktarılamadı.\n" + errTxt);
                        }
                        CleanupOfficeTrace();

                        Directory.CreateDirectory(tmpDir);
                        List<string> pages = ConversionEngine.RenderPdfPages(tmpPdf, tmpDir, delegate(string st)
                        {
                            row.SubItems[2].Text = st;
                            Application.DoEvents();
                        }, delegate { return !_isBusy; });

                        row.SubItems[2].Text = "PPTX oluşturuluyor (1920×1080)…";
                        Application.DoEvents();
                        ConversionEngine.CreatePptxFromImages(pages, outPptx);
                        _lastOutputPath = outPptx;
                        _btnOpenLast.Enabled = true;
                        row.SubItems[2].Text = string.Format("Tamam ({0} slayt)", pages.Count);
                        ok++;
                    }
                    catch (OperationCanceledException)
                    {
                        row.SubItems[2].Text = "İptal edildi";
                        break;
                    }
                    catch (Exception ex)
                    {
                        row.SubItems[2].Text = "Hata (üzerine gelin)";
                        row.ToolTipText = ex.Message;
                        errors.Add(Path.GetFileName(src) + ": " + ex.Message);
                    }
                    finally
                    {
                        CleanupOfficeTrace();
                        try { if (File.Exists(tmpPdf)) File.Delete(tmpPdf); } catch { }
                        try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
                    }
                    _progress.Value = Math.Min(_progress.Maximum, i + 1);
                }
            }
            finally
            {
                _isBusy = false;
                SetControlsEnabled(true);
            }

            if (errors.Count > 0)
                DarkUi.ShowMessage(string.Format("Word → PPTX tamamlandı. Başarılı: {0} / {1}\n\n{2}", ok, wordRows.Count, string.Join("\n\n", errors.ToArray())), "Çevirgeç");
            else if (ok == 1 && wordRows.Count == 1)
                DarkUi.ShowMessage("Word belgesi kaymasız olarak 1920×1080 PPTX'e aktarıldı:\n" + _lastOutputPath, "Çevirgeç");
            else if (ok > 0)
                DarkUi.ShowMessage(string.Format("{0} Word belgesi PPTX'e aktarıldı.", ok), "Çevirgeç");
        }

        private void ConvertPdfsToPptx(List<ListViewItem> pdfRows)
        {
            string customPrefix = "";
            if (pdfRows.Count > 1)
            {
                bool cancelled;
                customPrefix = DarkUi.PromptOutputName(
                    this,
                    "PDF → PPTX Çıktı Adı",
                    string.Format("{0} PDF dosyası PPTX'e dönüştürülecek. Ortak bir ad yazabilir veya boş bırakıp kendi adlarını koruyabilirsiniz:", pdfRows.Count),
                    "",
                    "pptx",
                    true,
                    out cancelled);
                if (cancelled) return;
            }

            _isBusy = true;
            SetControlsEnabled(false);
            _progress.Value = 0;
            _progress.Maximum = pdfRows.Count;
            int ok = 0;
            List<string> errors = new List<string>();
            try
            {
                for (int i = 0; i < pdfRows.Count; i++)
                {
                    if (!_isBusy) break;
                    ListViewItem row = pdfRows[i];
                    string src = Convert.ToString(row.Tag);
                    string customBase = (!string.IsNullOrEmpty(customPrefix) && pdfRows.Count > 1)
                        ? string.Format("{0}_{1:D2}", customPrefix, i + 1)
                        : null;
                    try
                    {
                        ConvertSinglePdfToPptx(src, row, customBase);
                        ok++;
                    }
                    catch (OperationCanceledException)
                    {
                        row.SubItems[2].Text = "İptal edildi";
                        break;
                    }
                    catch (Exception ex)
                    {
                        row.SubItems[2].Text = "Hata (üzerine gelin)";
                        row.ToolTipText = ex.Message;
                        errors.Add(Path.GetFileName(src) + ": " + ex.Message);
                    }
                    _progress.Value = Math.Min(_progress.Maximum, i + 1);
                }
            }
            finally
            {
                _isBusy = false;
                SetControlsEnabled(true);
            }

            if (errors.Count > 0)
                DarkUi.ShowMessage(string.Format("PDF → PPTX tamamlandı. Başarılı: {0} / {1}\n\n{2}", ok, pdfRows.Count, string.Join("\n\n", errors.ToArray())), "Çevirgeç");
            else if (ok == 1 && pdfRows.Count == 1)
                DarkUi.ShowMessage("PDF sayfaları PPTX'e aktarıldı:\n" + _lastOutputPath, "Çevirgeç");
            else if (ok > 0)
                DarkUi.ShowMessage(string.Format("{0} PDF dosyası PPTX'e aktarıldı.", ok), "Çevirgeç");
        }

        private void ConvertSinglePdfToPptx(string pdfPath, ListViewItem row, string customBaseName)
        {
            string dir = !string.IsNullOrEmpty(_txtOutDir.Text) ? _txtOutDir.Text : Path.GetDirectoryName(pdfPath);
            string baseName = !string.IsNullOrEmpty(customBaseName) ? customBaseName : Path.GetFileNameWithoutExtension(pdfPath);
            string outPptx = AppTools.UniquePath(dir, baseName, "pptx", null);

            if (_cbPdfMode.SelectedIndex == 1)
            {
                string soffice = AppTools.FindLibreOffice();
                if (string.IsNullOrEmpty(soffice))
                {
                    row.SubItems[2].Text = "LibreOffice yok";
                    throw new Exception("Düzenlenebilir PDF aktarımı için LibreOffice kurulu olmalı.\nBirebir sayfa görselleri modu ek kurulum olmadan doğrudan çalışır.");
                }
                string loTemp = Path.Combine(Path.GetTempPath(), "cevirgec_lo_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(loTemp);
                try
                {
                    row.SubItems[2].Text = "LibreOffice çalışıyor…";
                    Application.DoEvents();
                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = soffice,
                        Arguments = string.Format("--headless --infilter=\"impress_pdf_import\" --convert-to pptx --outdir {0} {1}", AppTools.QuoteArg(loTemp), AppTools.QuoteArg(pdfPath)),
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardError = true,
                        RedirectStandardOutput = true
                    };
                    using (Process proc = Process.Start(psi))
                    {
                        Task<string> errT = proc.StandardError.ReadToEndAsync();
                        Task<string> outT = proc.StandardOutput.ReadToEndAsync();
                        DateTime deadline = DateTime.Now.AddSeconds(120);
                        while (!proc.HasExited)
                        {
                            if (!_isBusy) { try { proc.Kill(); } catch { } throw new OperationCanceledException(); }
                            if (DateTime.Now > deadline) { try { proc.Kill(); } catch { } throw new Exception("LibreOffice 2 dakikada yanıt vermedi."); }
                            Application.DoEvents();
                            Thread.Sleep(100);
                        }
                        string loOut = Path.Combine(loTemp, baseName + ".pptx");
                        if (proc.ExitCode == 0 && File.Exists(loOut))
                        {
                            if (File.Exists(outPptx)) File.Delete(outPptx);
                            File.Move(loOut, outPptx);
                            _lastOutputPath = outPptx; _btnOpenLast.Enabled = true;
                            row.SubItems[2].Text = "Tamam";
                            return;
                        }
                        string loErr = "", loOutTxt = "";
                        try { errT.Wait(1500); if (errT.IsCompleted) loErr = errT.Result ?? ""; } catch { }
                        try { outT.Wait(1500); if (outT.IsCompleted) loOutTxt = outT.Result ?? ""; } catch { }
                        throw new Exception("LibreOffice PDF aktarımı başarısız oldu.\n" + loErr + "\n" + loOutTxt);
                    }
                }
                finally { try { if (Directory.Exists(loTemp)) Directory.Delete(loTemp, true); } catch { } }
            }

            string tmpDir = Path.Combine(Path.GetTempPath(), "cevirgec_pdf_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                List<string> pages = ConversionEngine.RenderPdfPages(pdfPath, tmpDir, delegate(string st)
                {
                    row.SubItems[2].Text = st;
                    Application.DoEvents();
                }, delegate { return !_isBusy; });

                row.SubItems[2].Text = "PPTX oluşturuluyor…";
                Application.DoEvents();
                ConversionEngine.CreatePptxFromImages(pages, outPptx);
                _lastOutputPath = outPptx; _btnOpenLast.Enabled = true;
                row.SubItems[2].Text = string.Format("Tamam ({0} sayfa)", pages.Count);
            }
            finally { try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { } }
        }

        private void ConvertPdfToImages(string pdfPath, string targetExt, ListViewItem row, string customBaseName)
        {
            string dir = !string.IsNullOrEmpty(_txtOutDir.Text) ? _txtOutDir.Text : Path.GetDirectoryName(pdfPath);
            string baseName = !string.IsNullOrEmpty(customBaseName) ? customBaseName : Path.GetFileNameWithoutExtension(pdfPath);
            string tmpDir = Path.Combine(Path.GetTempPath(), "cevirgec_pdfimg_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                List<string> pages = ConversionEngine.RenderPdfPages(pdfPath, tmpDir, delegate(string st)
                {
                    row.SubItems[2].Text = st;
                    Application.DoEvents();
                    while (_isBusy && IsGameOrFullscreen())
                    {
                        _lblSummary.Text = "Duraklatıldı: oyun açık.";
                        Application.DoEvents();
                        Thread.Sleep(300);
                    }
                }, delegate { return !_isBusy; });

                string last = null;
                for (int i = 0; i < pages.Count; i++)
                {
                    if (!_isBusy) throw new OperationCanceledException("İptal edildi.");
                    string fileBase = pages.Count == 1 ? baseName : string.Format("{0}_sayfa{1:D2}", baseName, i + 1);
                    string outFile = AppTools.UniquePath(dir, fileBase, targetExt, null);

                    StringBuilder sb = new StringBuilder();
                    sb.Append(AppTools.MagickLimits()).Append(" ");
                    sb.Append(AppTools.QuoteArg(pages[i]));
                    if (_numMaxW.Value > 0) sb.AppendFormat(" -resize \"{0}x>\"", (int)_numMaxW.Value);
                    if (targetExt == "ico") sb.Append(" -resize \"256x256>\"");
                    if (targetExt == "jpg" || targetExt == "jpeg" || targetExt == "bmp") sb.Append(" -background white -flatten");
                    if (targetExt == "jpg" || targetExt == "jpeg" || targetExt == "webp") sb.AppendFormat(" -quality {0}", (int)_numQuality.Value);
                    if (_chkStripMeta.Checked) sb.Append(" -strip");
                    sb.Append(" ").Append(AppTools.QuoteArg(AppTools.EscapeMagickOutPath(outFile)));

                    string err;
                    int rc = ConversionEngine.RunProcessSync(AppTools.Magick, sb.ToString(), out err);
                    if (rc != 0) throw new Exception("Sayfa kaydedilemedi: " + Path.GetFileName(outFile));
                    last = outFile;
                }
                _lastOutputPath = last; _btnOpenLast.Enabled = true;
                row.SubItems[2].Text = pages.Count == 1 ? "Tamam" : string.Format("Tamam ({0} sayfa)", pages.Count);
            }
            finally { try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { } }
        }

        private void ConvertPptxToImages(string pptxPath, string targetExt, ListViewItem row, string customBaseName)
        {
            string dir = !string.IsNullOrEmpty(_txtOutDir.Text) ? _txtOutDir.Text : Path.GetDirectoryName(pptxPath);
            string baseName = !string.IsNullOrEmpty(customBaseName) ? customBaseName : Path.GetFileNameWithoutExtension(pptxPath);
            string extIn = (Path.GetExtension(pptxPath) ?? "").ToLowerInvariant();
            string tmpDir = Path.Combine(Path.GetTempPath(), "cevirgec_pptimg_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            string tracePath = Path.Combine(Path.GetTempPath(), "cevirgec_ofis_" + Guid.NewGuid().ToString("N"));
            try
            {
                List<string> sourceImgs = new List<string>();
                bool embeddedOnly = (_settings != null && _settings.pptxSadeceGorsel && extIn == ".pptx");

                if (embeddedOnly)
                {
                    row.SubItems[2].Text = L.T("Görseller çıkarılıyor…", "Extracting images…");
                    Application.DoEvents();
                    sourceImgs = ConversionEngine.ExtractImagesFromPptx(pptxPath, tmpDir);
                    if (sourceImgs.Count == 0)
                        throw new Exception(L.T("Bu sunumun içinde gömülü görsel bulunamadı. Tam slayt için Ayarlar'dan arka temalı modu açın.", "No embedded images found in this presentation. Disable image-only mode in Settings for full slides."));
                }
                else
                {
                    // Varsayilan: Arka plan temasiyla tam slayt (Full HD 1920px PowerPoint COM -> yoksa LibreOffice -> PDF fallback)
                    row.SubItems[2].Text = L.T("Slaytlar hazırlanıyor…", "Rendering slides…");
                    Application.DoEvents();
                    string slidesDir = Path.Combine(tmpDir, "slides");
                    Directory.CreateDirectory(slidesDir);

                    bool renderedByOffice = false;
                    string officeErr = "";
                    try
                    {
                        ProcessStartInfo psi = new ProcessStartInfo
                        {
                            FileName = Application.ExecutablePath,
                            Arguments = string.Format("-ofis {0} {1} pngslides {2}",
                                AppTools.QuoteArg(pptxPath), AppTools.QuoteArg(slidesDir), AppTools.QuoteArg(tracePath)),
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
                                if (!_isBusy) { try { p.Kill(); } catch { } throw new OperationCanceledException("İptal edildi."); }
                                if (DateTime.Now > dl) { try { p.Kill(); } catch { } break; }
                                Application.DoEvents();
                                Thread.Sleep(40);
                            }
                            try { officeErr = errTask.Result; } catch { }
                            if (p.HasExited && p.ExitCode == 0)
                            {
                                string[] rendered = Directory.GetFiles(slidesDir, "slayt_*.png");
                                Array.Sort(rendered, StringComparer.OrdinalIgnoreCase);
                                if (rendered.Length > 0)
                                {
                                    sourceImgs.AddRange(rendered);
                                    renderedByOffice = true;
                                }
                            }
                        }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { officeErr = ex.Message; }

                    if (!renderedByOffice && !string.IsNullOrEmpty(AppTools.LibreOffice))
                    {
                        // PowerPoint kurulu degilse LibreOffice -> PDF -> Gorsel yedek yolu
                        string loPdfDir = Path.Combine(tmpDir, "lopdf");
                        Directory.CreateDirectory(loPdfDir);
                        string loErr;
                        int loRc = ConversionEngine.RunProcessSync(AppTools.LibreOffice,
                            string.Format("--headless --convert-to pdf --outdir {0} {1}",
                                AppTools.QuoteArg(loPdfDir), AppTools.QuoteArg(pptxPath)), out loErr);
                        string[] pdfs = Directory.GetFiles(loPdfDir, "*.pdf");
                        if (loRc == 0 && pdfs.Length > 0)
                        {
                            sourceImgs = ConversionEngine.RenderPdfPages(pdfs[0], slidesDir, delegate(string st)
                            {
                                row.SubItems[2].Text = st;
                                Application.DoEvents();
                            }, delegate { return !_isBusy; });
                        }
                    }

                    if (sourceImgs.Count == 0)
                    {
                        string reason = !string.IsNullOrWhiteSpace(officeErr) ? officeErr.Trim() : L.T("PowerPoint veya LibreOffice bulunamadı.", "PowerPoint or LibreOffice not found.");
                        throw new Exception(reason);
                    }
                }

                string last = null;
                string suffixWord = embeddedOnly ? "gorsel" : "slayt";
                for (int i = 0; i < sourceImgs.Count; i++)
                {
                    if (!_isBusy) throw new OperationCanceledException("İptal edildi.");
                    row.SubItems[2].Text = string.Format("{0} / {1}", i + 1, sourceImgs.Count);
                    Application.DoEvents();

                    string fileBase = sourceImgs.Count == 1 ? baseName : string.Format("{0}_{1}{2:D2}", baseName, suffixWord, i + 1);
                    string outFile = AppTools.UniquePath(dir, fileBase, targetExt, null);

                    StringBuilder sb = new StringBuilder();
                    sb.Append(AppTools.MagickLimits()).Append(" ");
                    sb.Append(AppTools.QuoteArg(sourceImgs[i]));
                    if (_numMaxW.Value > 0) sb.AppendFormat(" -resize \"{0}x>\"", (int)_numMaxW.Value);
                    if (targetExt == "ico") sb.Append(" -resize \"256x256>\"");
                    if (targetExt == "jpg" || targetExt == "jpeg" || targetExt == "bmp") sb.Append(" -background white -flatten");
                    if (targetExt == "jpg" || targetExt == "jpeg" || targetExt == "webp") sb.AppendFormat(" -quality {0}", (int)_numQuality.Value);
                    if (_chkStripMeta.Checked) sb.Append(" -strip");
                    sb.Append(" ").Append(AppTools.QuoteArg(AppTools.EscapeMagickOutPath(outFile)));

                    string err;
                    int rc = ConversionEngine.RunProcessSync(AppTools.Magick, sb.ToString(), out err);
                    if (rc != 0) throw new Exception("Görsel kaydedilemedi: " + Path.GetFileName(outFile));
                    last = outFile;
                }

                _lastOutputPath = last;
                _btnOpenLast.Enabled = true;
                if (sourceImgs.Count == 1)
                    row.SubItems[2].Text = "Tamam";
                else
                    row.SubItems[2].Text = embeddedOnly
                        ? string.Format(L.T("Tamam ({0} görsel)", "Done ({0} images)"), sourceImgs.Count)
                        : string.Format(L.T("Tamam ({0} slayt)", "Done ({0} slides)"), sourceImgs.Count);
            }
            finally
            {
                try { if (File.Exists(tracePath)) File.Delete(tracePath); } catch { }
                try { if (Directory.Exists(tracePath + ".d")) Directory.Delete(tracePath + ".d", true); } catch { }
                try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
            }
        }

        private static double ReadFfmpegRatio(string progressFile, double durSec)
        {
            if (string.IsNullOrEmpty(progressFile) || durSec <= 0 || !File.Exists(progressFile)) return 0.0;
            try
            {
                using (FileStream fs = new FileStream(progressFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                {
                    string[] lines = sr.ReadToEnd().Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = lines.Length - 1; i >= Math.Max(0, lines.Length - 16); i--)
                    {
                        if (lines[i].StartsWith("out_time_us="))
                        {
                            double us;
                            if (double.TryParse(lines[i].Substring(12), NumberStyles.Float, CultureInfo.InvariantCulture, out us))
                                return Math.Min(0.99, us / 1e6 / durSec);
                        }
                    }
                }
            }
            catch { }
            return 0.0;
        }

        private void UpdateProgressUi()
        {
            double done = _doneWeight;
            double elapsed = _watch != null ? _watch.Elapsed.TotalSeconds : 0.0;

            List<ActiveJob> active = new List<ActiveJob>(_pool);
            if (_singleProc != null && _curIndex < _list.Items.Count)
            {
                active.Add(new ActiveJob { Row = _list.Items[_curIndex], ProgressFile = _singleProgressFile, MediaDuration = _singleMediaDur });
            }
            foreach (ActiveJob j in active)
            {
                double r = ReadFfmpegRatio(j.ProgressFile, j.MediaDuration);
                if (r <= 0) continue;
                done += r * FileWeight(Convert.ToString(j.Row.Tag));
                string txt = string.Format("%{0}", (int)Math.Floor(r * 100.0));
                if (r > 0.02) txt += " · " + AppTools.FormatDuration((elapsed * (1.0 - r)) / r);
                j.Row.SubItems[2].Text = txt;
            }

            double p = Math.Min(1.0, done / Math.Max(1.0, _totalWeight));
            _progress.Value = Math.Min(1000, Math.Max(0, (int)(p * 1000.0)));
            string rem = (p > 0.02 && elapsed > 5.0) ? "kalan " + AppTools.FormatDuration(elapsed * (1.0 - p) / p) : "süre hesaplanıyor…";
            _lblSummary.Text = string.Format("%{0} · {1}", (int)Math.Floor(p * 100.0), rem);
        }

        private void FinishJob(Process proc, ListViewItem row, string outPath, Task<string> errTask, bool timedOut)
        {
            if (proc.ExitCode == 0 && !timedOut)
            {
                row.SubItems[2].Text = "Tamam";
                _okCount++;
                _lastOutputPath = outPath;
                _btnOpenLast.Enabled = true;
            }
            else
            {
                try { if (!string.IsNullOrEmpty(outPath) && File.Exists(outPath)) File.Delete(outPath); } catch { }
                if (timedOut)
                {
                    row.SubItems[2].Text = "Zaman aşımı";
                    row.ToolTipText = "Office 2 dakikada yanıt vermedi. Word/Excel'i bir kez elle açıp ekrandaki pencereleri (etkinleştirme, kurtarma vb.) kapatın ve yeniden deneyin.";
                }
                else
                {
                    row.SubItems[2].Text = "Hata (üzerine gelin)";
                    string errTxt = "";
                    try { if (errTask != null) { errTask.Wait(1500); if (errTask.IsCompleted) errTxt = errTask.Result ?? ""; } } catch { }
                    row.ToolTipText = errTxt;
                }
            }
            proc.Dispose();
            _doneWeight += FileWeight(Convert.ToString(row.Tag));
        }

        private void SetActiveProcessesPriority(ProcessPriorityClass prio)
        {
            foreach (ActiveJob j in _pool)
            {
                try { if (!j.Proc.HasExited) j.Proc.PriorityClass = prio; } catch { }
            }
            if (_singleProc != null && string.IsNullOrEmpty(_officeTracePath))
            {
                try { if (!_singleProc.HasExited) _singleProc.PriorityClass = prio; } catch { }
            }
        }

        private void AdvanceQueue()
        {
            // 1) Havuzda biten işler
            for (int i = _pool.Count - 1; i >= 0; i--)
            {
                ActiveJob j = _pool[i];
                if (j.Proc.HasExited)
                {
                    FinishJob(j.Proc, j.Row, j.OutputPath, j.ErrTask, false);
                    try { if (!string.IsNullOrEmpty(j.ProgressFile) && File.Exists(j.ProgressFile)) File.Delete(j.ProgressFile); } catch { }
                    _pool.RemoveAt(i);
                }
            }

            // 2) Oyun / tam ekran algılama: resmi Job Object CPU sınırı + Idle öncelik (belgesiz NtSuspendProcess yok!)
            if (IsGameOrFullscreen())
            {
                if (!_pausedAt.HasValue)
                {
                    _pausedAt = DateTime.Now;
                    _watch.Stop();
                    _jobThrottle.SetPaused(true);
                    SetActiveProcessesPriority(ProcessPriorityClass.Idle);
                    _lblSummary.Text = "Duraklatıldı: oyun / tam ekran açık. Kapanınca devam edecek.";
                }
                return;
            }
            if (_pausedAt.HasValue)
            {
                _jobThrottle.SetPaused(false);
                SetActiveProcessesPriority(ProcessPriorityClass.BelowNormal);
                if (_singleDeadline.HasValue) _singleDeadline = _singleDeadline.Value + (DateTime.Now - _pausedAt.Value);
                _pausedAt = null;
                _watch.Start();
            }

            int maxConc = MaxParallel();

            // 3) Tek başına çalışan iş
            if (_singleProc != null)
            {
                bool timedOut = false;
                if (!_singleProc.HasExited)
                {
                    if (!_singleDeadline.HasValue || DateTime.Now < _singleDeadline.Value) return;
                    try { _singleProc.Kill(); _singleProc.WaitForExit(); } catch { }
                    timedOut = true;
                    _forceOfficeKill = true;
                }
                FinishJob(_singleProc, _list.Items[_curIndex], _singleOutput, _singleErrTask, timedOut);
                CleanupOfficeTrace();
                try { if (!string.IsNullOrEmpty(_singleProgressFile) && File.Exists(_singleProgressFile)) File.Delete(_singleProgressFile); } catch { }
                try { if (!string.IsNullOrEmpty(_singleTempCover) && File.Exists(_singleTempCover)) File.Delete(_singleTempCover); } catch { }
                _singleTempCover = null;
                _singleProc = null;
                _curIndex++;
            }

            // 4) Yeni iş başlat
            while (_isBusy && _curIndex < _list.Items.Count)
            {
                bool parallel = CanRunParallel(Convert.ToString(_list.Items[_curIndex].Tag));
                if (parallel)
                {
                    if (_pool.Count >= maxConc || (_pool.Count > 0 && !HasEnoughRam())) break;
                }
                else if (_pool.Count > 0) break;

                StartItemJob();
                if (_singleProc == null)
                {
                    _doneWeight += FileWeight(Convert.ToString(_list.Items[_curIndex].Tag));
                    _curIndex++;
                }
                else if (parallel)
                {
                    _pool.Add(new ActiveJob
                    {
                        Proc = _singleProc,
                        Row = _list.Items[_curIndex],
                        OutputPath = _singleOutput,
                        ErrTask = _singleErrTask,
                        ProgressFile = _singleProgressFile,
                        MediaDuration = _singleMediaDur
                    });
                    _singleProc = null;
                    _curIndex++;
                }
                else break;
            }

            if (_isBusy && _curIndex >= _list.Items.Count && _singleProc == null && _pool.Count == 0)
            {
                _queueTimer.Stop();
                _isBusy = false;
                SetControlsEnabled(true);
                _progress.Value = 1000;
                _lblSummary.Text = "%100 · Tamamlandı";
                NativeMethods.TrimWorkingSet();
                DarkUi.ShowMessage(string.Format("Bitti. Başarılı: {0}, hatalı: {1}", _okCount, _list.Items.Count - _okCount), "Çevirgeç");
                return;
            }
            if (_isBusy) UpdateProgressUi();
        }

        private void StartItemJob()
        {
            ListViewItem row = _list.Items[_curIndex];
            try
            {
                string src = Convert.ToString(row.Tag);
                string mode = Convert.ToString(_cbFormat.SelectedItem);
                string extOut = mode;
                if (mode == "Arka planı sil") extOut = "png";
                if (mode == "Video küçült") extOut = "mp4";

                string outDir = !string.IsNullOrEmpty(_txtOutDir.Text) ? _txtOutDir.Text : Path.GetDirectoryName(src);
                string baseName = (!string.IsNullOrEmpty(_batchCustomName) && _list.Items.Count > 1)
                    ? string.Format("{0}_{1:D2}", _batchCustomName, _curIndex + 1)
                    : Path.GetFileNameWithoutExtension(src);
                _singleOutput = AppTools.UniquePath(outDir, baseName, extOut, _reservedOutputs);

                string extIn = Path.GetExtension(src).ToLowerInvariant();
                _singleProc = null;
                _singleDeadline = null;
                _singleProgressFile = null;
                _singleMediaDur = 0.0;

                if (mode == "Arka planı sil" && (!AppTools.ImageExts.Contains(extIn) || string.IsNullOrEmpty(AppTools.Rembg)))
                {
                    row.SubItems[2].Text = !string.IsNullOrEmpty(AppTools.Rembg) ? "Desteklenmiyor" : "rembg kurulu değil";
                    return;
                }
                if (mode == "Video küçült" && !AppTools.VideoExts.Contains(extIn))
                {
                    row.SubItems[2].Text = "Desteklenmiyor";
                    return;
                }

                // PowerPoint -> Görsel (arka temayla tam slayt [varsayilan] veya Ayarlar'dan acilirsa sadece icindeki gorseller)
                if ((extIn == ".pptx" || extIn == ".ppt") &&
                    (extOut == "png" || extOut == "jpg" || extOut == "jpeg" || extOut == "webp" || extOut == "bmp" || extOut == "tiff" || extOut == "gif" || extOut == "ico"))
                {
                    try
                    {
                        ConvertPptxToImages(src, extOut, row, (!string.IsNullOrEmpty(_batchCustomName) && _list.Items.Count > 1) ? baseName : null);
                        _okCount++;
                    }
                    catch (OperationCanceledException)
                    {
                        row.SubItems[2].Text = "İptal edildi";
                    }
                    catch (Exception ex)
                    {
                        row.SubItems[2].Text = "Hata (üzerine gelin)";
                        row.ToolTipText = ex.Message;
                    }
                    return;
                }

                // Office dönüştürmesi: ayrı Cevirgec.exe -ofis sürecinde
                if (AppTools.OfficeExts.Contains(extIn))
                {
                    _officeTracePath = Path.Combine(Path.GetTempPath(), "cevirgec_ofis_" + Guid.NewGuid().ToString("N"));
                    string selfExe = Application.ExecutablePath;
                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = selfExe,
                        Arguments = string.Format("-ofis {0} {1} {2} {3}",
                            AppTools.QuoteArg(src), AppTools.QuoteArg(_singleOutput), AppTools.QuoteArg(extOut), AppTools.QuoteArg(_officeTracePath)),
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardError = true,
                        StandardErrorEncoding = Encoding.UTF8
                    };
                    _singleProc = Process.Start(psi);
                    _singleErrTask = _singleProc.StandardError.ReadToEndAsync();
                    _singleDeadline = DateTime.Now.AddSeconds(120);
                    row.SubItems[2].Text = "Office çalışıyor…";
                    return;
                }

                // PDF -> Görsel
                if (extIn == ".pdf")
                {
                    if (extOut == "png" || extOut == "jpg" || extOut == "jpeg" || extOut == "webp" || extOut == "bmp" || extOut == "tiff" || extOut == "gif" || extOut == "ico")
                    {
                        try
                        {
                            ConvertPdfToImages(src, extOut, row, (!string.IsNullOrEmpty(_batchCustomName) && _list.Items.Count > 1) ? baseName : null);
                            _okCount++;
                        }
                        catch (OperationCanceledException)
                        {
                            row.SubItems[2].Text = "İptal edildi";
                        }
                        catch (Exception ex)
                        {
                            row.SubItems[2].Text = "Hata (üzerine gelin)";
                            row.ToolTipText = ex.Message;
                        }
                    }
                    else row.SubItems[2].Text = "Desteklenmiyor";
                    return;
                }

                string program = AppTools.Magick;
                string args;

                if (AppTools.MediaExts.Contains(extIn))
                {
                    if (string.IsNullOrEmpty(AppTools.Ffmpeg) || (extOut != "mp4" && extOut != "mp3" && extOut != "wav" && extOut != "gif"))
                    {
                        row.SubItems[2].Text = !string.IsNullOrEmpty(AppTools.Ffmpeg) ? "Desteklenmiyor" : "FFmpeg kurulu değil";
                        return;
                    }
                    program = AppTools.Ffmpeg;

                    string ffThreads = NativeMethods.IsLowRamSystem() ? "-threads 2 " : "";
                    if (mode == "Video küçült")
                    {
                        args = string.Format("-nostdin -loglevel error -i {0} {1}-c:v libx264 -vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2\" -pix_fmt yuv420p -crf 28 -c:a aac -b:a 128k {2}",
                            AppTools.QuoteArg(src), ffThreads, AppTools.QuoteArg(_singleOutput));
                    }
                    else if (extOut == "mp4" && AppTools.AudioExts.Contains(extIn))
                    {
                        _singleTempCover = Path.Combine(Path.GetTempPath(), "cevirgec_kapak_" + Guid.NewGuid().ToString("N") + ".png");
                        CoverInfo ci = ConversionEngine.PrepareMp3Cover(src, _singleTempCover, _studio != null ? _studio.CustomMp4CoverPath : null);
                        if (ci != null && File.Exists(ci.Path))
                        {
                            string vf = ci.Ready1080p ? "" : "-vf \"scale=1920:1080:force_original_aspect_ratio=decrease,pad=1920:1080:(ow-iw)/2:(oh-ih)/2:color=#0e121e\" ";
                            args = string.Format("-nostdin -loglevel error -loop 1 -framerate 2 -i {0} -i {1} -map 0:v:0 -map 1:a:0 {2}-c:v libx264 -tune stillimage -pix_fmt yuv420p -c:a aac -b:a 192k -movflags +faststart -shortest {3}",
                                AppTools.QuoteArg(ci.Path), AppTools.QuoteArg(src), vf, AppTools.QuoteArg(_singleOutput));
                        }
                        else
                        {
                            args = string.Format("-nostdin -loglevel error -f lavfi -i color=c=#0e121e:s=1920x1080:r=2 -i {0} -c:v libx264 -pix_fmt yuv420p -c:a aac -movflags +faststart -shortest {1}",
                                AppTools.QuoteArg(src), AppTools.QuoteArg(_singleOutput));
                        }
                    }
                    else if (extOut == "mp4" && mode == "mp4" && (extIn == ".mp4" || extIn == ".mkv" || extIn == ".mov" || extIn == ".avi") && ConversionEngine.CanStreamCopyToMp4(src))
                    {
                        args = string.Format("-nostdin -loglevel error -i {0} -c:v copy -c:a copy -sn -dn -movflags +faststart {1}",
                            AppTools.QuoteArg(src), AppTools.QuoteArg(_singleOutput));
                    }
                    else
                    {
                        string vn = (extOut == "mp3" || extOut == "wav") ? "-vn " : (extOut == "mp4" ? "-vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2\" -pix_fmt yuv420p " : "");
                        args = string.Format("-nostdin -loglevel error -i {0} {1}{2}", AppTools.QuoteArg(src), vn, AppTools.QuoteArg(_singleOutput));
                    }
                }
                else if (mode == "Arka planı sil")
                {
                    program = AppTools.Rembg;
                    args = string.Format("i {0} {1}", AppTools.QuoteArg(src), AppTools.QuoteArg(_singleOutput));
                }
                else
                {
                    if (extOut == "mp4" || extOut == "mp3" || extOut == "wav")
                    {
                        row.SubItems[2].Text = "Desteklenmiyor";
                        return;
                    }
                    bool animated = (extIn == ".gif" || extIn == ".webp") && (extOut == "gif" || extOut == "webp");
                    bool multipage = (extIn == ".tif" || extIn == ".tiff") && (extOut == "pdf" || extOut == "tiff");
                    string inp = (animated || multipage) ? src : src + "[0]";

                    StringBuilder sb = new StringBuilder();
                    sb.Append(AppTools.MagickLimits()).Append(" ");
                    if (_numMaxW.Value > 0 && (extIn == ".jpg" || extIn == ".jpeg" || extIn == ".jfif"))
                        sb.AppendFormat("-define jpeg:size={0}x{0} ", (int)_numMaxW.Value * 2);
                    sb.Append(AppTools.QuoteArg(inp)).Append(" -auto-orient");
                    if (animated) sb.Append(" -coalesce");
                    if (_numMaxW.Value > 0) sb.AppendFormat(" -resize \"{0}x>\"", (int)_numMaxW.Value);
                    if (extOut == "ico") sb.Append(" -resize \"256x256>\"");
                    if (multipage && extOut == "pdf") sb.Append(" -background white -alpha remove");
                    else if (extOut == "jpg" || extOut == "jpeg" || extOut == "bmp" || extOut == "pdf") sb.Append(" -background white -flatten");
                    if (extOut == "jpg" || extOut == "jpeg" || extOut == "webp") sb.AppendFormat(" -quality {0}", (int)_numQuality.Value);
                    if (_chkStripMeta.Checked) sb.Append(" -strip");
                    if (animated && extOut == "gif") sb.Append(" -layers optimize");
                    sb.Append(" ").Append(AppTools.QuoteArg(AppTools.EscapeMagickOutPath(_singleOutput)));
                    args = sb.ToString();
                }

                row.SubItems[2].Text = "Dönüştürülüyor…";

                if (program == AppTools.Ffmpeg && !string.IsNullOrEmpty(AppTools.Ffprobe))
                {
                    try
                    {
                        string stdout, stderr;
                        ConversionEngine.RunProcessSync(AppTools.Ffprobe, "-v error -show_entries format=duration -of csv=p=0 " + AppTools.QuoteArg(src), out stdout, out stderr);
                        double dur;
                        if (double.TryParse((stdout ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out dur) && dur > 0)
                        {
                            _singleMediaDur = dur;
                            _singleProgressFile = Path.Combine(Path.GetTempPath(), "cevirgec_ilerleme_" + Guid.NewGuid().ToString("N") + ".txt");
                            args = string.Format("-progress {0} -nostats {1}", AppTools.QuoteArg(_singleProgressFile), args);
                        }
                    }
                    catch { }
                }

                ProcessStartInfo runPsi = new ProcessStartInfo
                {
                    FileName = program,
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    StandardErrorEncoding = Encoding.UTF8
                };
                _singleProc = Process.Start(runPsi);
                _singleErrTask = _singleProc.StandardError.ReadToEndAsync();
                try { _singleProc.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                _jobThrottle.AttachProcess(_singleProc);
            }
            catch (Exception ex)
            {
                _singleProc = null;
                row.SubItems[2].Text = "Hata (üzerine gelin)";
                row.ToolTipText = ex.Message;
            }
        }

        private void CancelConversion()
        {
            _queueTimer.Stop();
            _isBusy = false;
            _jobThrottle.SetPaused(false);

            foreach (ActiveJob j in _pool)
            {
                if (!j.Proc.HasExited)
                {
                    try { j.Proc.Kill(); j.Proc.WaitForExit(); } catch { }
                    try { if (File.Exists(j.OutputPath)) File.Delete(j.OutputPath); } catch { }
                    j.Row.SubItems[2].Text = "İptal edildi";
                    j.Proc.Dispose();
                }
                else
                {
                    FinishJob(j.Proc, j.Row, j.OutputPath, j.ErrTask, false);
                }
                try { if (!string.IsNullOrEmpty(j.ProgressFile) && File.Exists(j.ProgressFile)) File.Delete(j.ProgressFile); } catch { }
            }
            _pool.Clear();

            if (_singleProc != null && !_singleProc.HasExited)
            {
                try { _singleProc.Kill(); _singleProc.WaitForExit(); } catch { }
                try { if (!string.IsNullOrEmpty(_singleOutput) && File.Exists(_singleOutput)) File.Delete(_singleOutput); } catch { }
                if (_curIndex < _list.Items.Count) _list.Items[_curIndex].SubItems[2].Text = "İptal edildi";
                _forceOfficeKill = true;
            }
            if (_singleProc != null) { _singleProc.Dispose(); _singleProc = null; }
            try { if (!string.IsNullOrEmpty(_singleProgressFile) && File.Exists(_singleProgressFile)) File.Delete(_singleProgressFile); } catch { }
            _singleProgressFile = null;
            try { if (!string.IsNullOrEmpty(_singleTempCover) && File.Exists(_singleTempCover)) File.Delete(_singleTempCover); } catch { }
            _singleTempCover = null;
            _pausedAt = null;
            CleanupOfficeTrace();
            _lblSummary.Text = "İptal edildi";
            SetControlsEnabled(true);
            UpdateEmptyHint();
            NativeMethods.TrimWorkingSet();
        }

        private void QueueTimer_Tick(object sender, EventArgs e)
        {
            try
            {
                _queueTimer.Stop();
                AdvanceQueue();
                if (_isBusy) _queueTimer.Start();
            }
            catch (Exception ex)
            {
                Program.HandleFatalError(ex, this);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_queueTimer != null) _queueTimer.Dispose();
                if (_ipcTimer != null) _ipcTimer.Dispose();
                if (_gameMonitorTimer != null) _gameMonitorTimer.Dispose();
                if (_ramTimer != null) _ramTimer.Dispose();
                if (_jobThrottle != null) _jobThrottle.Dispose();
                if (_balloon != null) _balloon.Dispose();
                if (_studio != null) _studio.Dispose();
                if (_mergeForm != null) _mergeForm.Dispose();
                if (_cropForm != null) _cropForm.Dispose();
                if (_settingsForm != null) _settingsForm.Dispose();
                if (_aiDialog != null) _aiDialog.Dispose();
                if (_ytPanel != null) _ytPanel.Dispose();
                if (_wheelTip != null) _wheelTip.Dispose();
                if (_listMenu != null) _listMenu.Dispose();
                if (_trayMenu != null) _trayMenu.Dispose();
                if (_rowHeight != null) _rowHeight.Dispose();
                if (_tray != null) _tray.Dispose();
                if (_pbHeader != null && _pbHeader.Image != null) _pbHeader.Image.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
