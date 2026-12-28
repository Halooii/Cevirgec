using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Cevirgec
{
    internal sealed class StudioForm : Form
    {
        private sealed class StudioJob
        {
            public string Program;
            public string Arguments;
            public string SourcePath;
            public string Suffix;
            public string OutExt;
        }

        private sealed class VideoMeta
        {
            public int Width;
            public int Height;
            public double Duration;
            public bool HasAudio;
        }

        private sealed class LogoParams
        {
            public int En;
            public int Boy;
            public int Bos;
            public int Sira;
            public bool Serbest;
            public string SaydamStr;
            public string Yon;
            public int Bx;
            public int By;
            public string OlcuIm;
            public string XFf;
            public string YFf;
            public int HFf;
        }

        private sealed class OverlayBox
        {
            public int X;
            public int Y;
            public int W;
            public int H;
            public string Kind; // "logo" or "yazi"
        }

        private sealed class PreviewSnapshot
        {
            public string FilePath;
            public int TabIndex; // 0=Resim, 1=Video, 2=Ses, 3=Logo, 4=AI
            public bool ShowOriginal;
            public bool FastMode;
            public double? ScrubSec;
            public string VStartText;
            public string LogoPath;
            public LogoParams Logo;
            public string LogoPosLabel;
            public int LogoOpacity;
            public int TargetW;
            public int TargetH;
            public int FitIndex;
            public string FitLabel;
            public string ImgFormat;
            public int RotateIndex;
            public string RotateLabel;
            public int FilterIndex;
            public string FilterLabel;
            public string OverlayText;
            public string FontFamilyName;
            public string FontStyleName;
            public int PointSize;
            public int TextPosIndex;
            public int TextX;
            public int TextY;
            public Color TextColor;
            public Color StrokeColor;
            public int StrokeW;
            public bool TextBoxChecked;
            public int VideoOpIndex;
            public string VideoOpLabel;
            public string AudioOpLabel;
            public string CustomMp4CoverPath;
        }

        private sealed class PreviewResult
        {
            public Bitmap Image;
            public string TempPath;
            public string Info;
            public OverlayBox Overlay;
            public int CanvasW;
            public int CanvasH;
            public bool ShowTimePanel;
            public int TrackValue;
            public string TimeLabel;
            public bool ClearAll;
        }

        private readonly MainForm _owner;

        private Color _bgColor { get { return DarkUi.Bg; } }
        private Color _surfaceColor { get { return DarkUi.Surface; } }
        private Color _listBgColor { get { return DarkUi.ListBg; } }
        private Color _textColor { get { return DarkUi.Text; } }
        private Color _mutedColor { get { return DarkUi.Muted; } }
        private Color _accentColor { get { return DarkUi.Accent; } }
        private Color _borderColor { get { return DarkUi.Border; } }

        // Top file list
        private Label _lblFilesHeader;
        private Panel _fileListWrap;
        private ListBox _fileList;
        private Button _btnMoveUp, _btnMoveDown, _btnPick, _btnRemove, _btnClear;

        // Custom flat tab bar & pages
        private Panel _tabBar;
        private Panel _tabHost;
        private Button[] _tabButtons;
        private Panel[] _tabPages;
        private Panel _tabImage, _tabVideo, _tabAudio, _tabLogo, _tabAi;
        private int _activeTab = 0;

        // Preview right pane
        private Label _lblPreviewTitle, _lblPreviewInfo, _lblTime;
        private Button _btnCompare, _btnRefresh, _btnBigPreview, _btnOpenExt;
        private Panel _previewCard;
        private PictureBox _previewBox;
        private Panel _timePanel;
        private TrackBar _timeTrack;
        private Button _btnPlayInner, _btnSetStart, _btnSetEnd, _btnOpenVideoExt, _btnRefreshVideo;

        // Bottom status & action buttons
        private Label _lblStatus;
        private Button _btnApply, _btnCancel, _btnOpenOut;

        // Image tab controls
        private ComboBox _cbPreset, _cbImgFormat, _cbFit, _cbImgRotate, _cbImgFilter, _cbFont, _cbFontStyle, _cbTextPos;
        private NumericUpDown _numW, _numH, _numPt, _numStrokeW, _numTextX, _numTextY;
        private TextBox _txtOverlay;
        private Button _btnOrigDims, _btnAddFont, _btnTextColor, _btnStrokeColor;
        private CheckBox _chkTextBox;
        private LinkLabel _lnkFonts;
        private Color _textColorVal = Color.White;
        private Color _strokeColorVal = Color.Black;
        private readonly Dictionary<string, int[]> _presets = new Dictionary<string, int[]>();

        // Video tab controls
        private ComboBox _cbVideoOp;
        private TextBox _txtVStart, _txtVEnd;
        private Button _btnMakeWheelVideo;

        // Audio tab controls
        private ComboBox _cbAudioOp;
        private TextBox _txtAStart, _txtAEnd;
        private Button _btnCover;
        private Label _lblCoverInfo;
        public string CustomMp4CoverPath { get; private set; }

        // AI tab controls
        private ComboBox _cbAiProvider;
        private TextBox _txtAiPrompt, _txtAiKey, _txtAiModel;
        private Button _btnAiCopy, _btnAiPaste, _btnAiAsk;

        // Logo tab controls
        private TextBox _txtLogoPath;
        private Button _btnPickLogo, _btnClearLogo;
        private NumericUpDown _numLgW, _numLgH, _numLgX, _numLgY, _numLgMargin, _numLgOpacity;
        private ComboBox _cbLgPos;

        // Job & preview state
        private readonly Queue<StudioJob> _jobs = new Queue<StudioJob>();
        private Process _curProc;
        private string _curOutput;
        private Task<string> _curErrTask;
        private int _totalJobs, _doneJobs, _okJobs;
        private string _lastErr = "";
        private string _lastOut;
        private string _studioCustomName = "";
        private bool _studioSingleCustom;
        private readonly System.Windows.Forms.Timer _jobTimer;
        private readonly System.Windows.Forms.Timer _previewTimer;
        private readonly System.Windows.Forms.Timer _playTimer;

        private readonly object _cacheLock = new object();
        private Dictionary<string, string> _fontCache;
        private readonly PrivateFontCollection _userFonts = new PrivateFontCollection();
        private readonly Dictionary<string, FontFamily> _userFontMap = new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, VideoMeta> _videoMetaCache = new Dictionary<string, VideoMeta>(StringComparer.OrdinalIgnoreCase);
        private bool _showOriginal;
        private string _previewTempPath;
        private int _previewGen;
        private volatile bool _previewRunning;
        private bool _scrubLock;
        private double? _scrubSec;
        private int _canvasW, _canvasH;
        private OverlayBox _overlayBox;
        private Bitmap _dragBaseBmp;
        private Bitmap _dragLogoBmp;
        private string _dragLogoPath;
        private string _dragMode; // "tasi" or "boyut"
        private double _dragOffX, _dragOffY, _dragAspect = 1.0;
        private bool _dragHover;
        private bool _playing;
        private bool _programmaticChange;

        public StudioForm(MainForm owner)
        {
            _owner = owner;
            Text = "Çevirgeç Stüdyo";
            ClientSize = new Size(1120, 668);
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimumSize = new Size(1020, 640);
            MaximizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            AllowDrop = true;
            DoubleBuffered = true;
            BackColor = _bgColor;
            ForeColor = _textColor;
            Font = new Font("Segoe UI", 9.3f);
            if (owner != null && owner.Icon != null) Icon = owner.Icon;

            _jobTimer = new System.Windows.Forms.Timer { Interval = 150 };
            _jobTimer.Tick += JobTimer_Tick;

            _previewTimer = new System.Windows.Forms.Timer { Interval = AppSettings.LowRamModeEnabled ? 350 : 180 };
            _previewTimer.Tick += delegate { _previewTimer.Stop(); RefreshPreview(false); };

            _playTimer = new System.Windows.Forms.Timer { Interval = AppSettings.LowRamModeEnabled ? 450 : 280 };
            _playTimer.Tick += PlayTimer_Tick;

            BuildUi();
            ApplyTheme();
            WireEvents();
            LayoutRightPane();
        }

        private static void EnableDoubleBuffer(Control c)
        {
            try
            {
                System.Reflection.PropertyInfo pi = typeof(Control).GetProperty("DoubleBuffered",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (pi != null) pi.SetValue(c, true, null);
            }
            catch { }
        }

        private T AddCtrl<T>(Control parent, int x, int y, int w, int h, string text) where T : Control, new()
        {
            T c = new T();
            c.Left = x; c.Top = y; c.Width = w; c.Height = h;
            if (!(c is NumericUpDown)) c.Text = text;
            Button b = c as Button;
            if (b != null)
            {
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
                b.BackColor = _surfaceColor;
                b.ForeColor = _textColor;
                b.Cursor = Cursors.Hand;
                DarkUi.ApplyRounded(b, 8);
            }
            TextBox tb = c as TextBox;
            if (tb != null)
            {
                tb.BorderStyle = BorderStyle.FixedSingle;
                tb.BackColor = _listBgColor;
                tb.ForeColor = _textColor;
            }
            NumericUpDown nu = c as NumericUpDown;
            if (nu != null)
            {
                nu.BorderStyle = BorderStyle.FixedSingle;
                nu.BackColor = _listBgColor;
                nu.ForeColor = _textColor;
            }
            parent.Controls.Add(c);
            return c;
        }

        private DarkComboBox AddCombo(Control parent, int x, int y, int w, int h)
        {
            DarkComboBox cb = new DarkComboBox();
            cb.Left = x; cb.Top = y; cb.Width = w; cb.Height = h;
            parent.Controls.Add(cb);
            return cb;
        }

        private Label AddMutedLabel(Control parent, int x, int y, int w, int h, string text)
        {
            Label l = AddCtrl<Label>(parent, x, y, w, h, text);
            l.Tag = "muted";
            l.ForeColor = _mutedColor;
            l.Font = new Font("Segoe UI", 8.4f);
            return l;
        }

        private void BuildUi()
        {
            // Top file list section
            _lblFilesHeader = AddMutedLabel(this, 12, 10, 442, 18, "Dosyalar (0) — sürükleyip bırakabilirsiniz");

            _fileListWrap = new Panel
            {
                Left = 12, Top = 30, Width = 442, Height = 94,
                BackColor = _listBgColor,
                Padding = new Padding(1),
                Anchor = AnchorStyles.Top | AnchorStyles.Left
            };
            _fileListWrap.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(_borderColor))
                    e.Graphics.DrawRectangle(p, 0, 0, _fileListWrap.Width - 1, _fileListWrap.Height - 1);
            };
            Controls.Add(_fileListWrap);

            _fileList = new ListBox
            {
                Dock = DockStyle.Fill,
                HorizontalScrollbar = true,
                BorderStyle = BorderStyle.None,
                BackColor = _listBgColor,
                ForeColor = _textColor,
                IntegralHeight = false
            };
            _fileListWrap.Controls.Add(_fileList);

            _btnMoveUp = AddCtrl<Button>(this, 460, 30, 30, 44, "▲");
            _btnMoveDown = AddCtrl<Button>(this, 460, 80, 30, 44, "▼");
            _btnPick = AddCtrl<Button>(this, 496, 30, 112, 28, "Dosya seç");
            _btnRemove = AddCtrl<Button>(this, 496, 63, 112, 28, "Seçileni çıkar");
            _btnClear = AddCtrl<Button>(this, 496, 96, 112, 28, "Temizle");

            // Custom flat tab bar (replaces ugly WinForms white-bordered TabControl)
            _tabBar = new Panel
            {
                Left = 12, Top = 132, Width = 596, Height = 36,
                BackColor = _bgColor,
                Anchor = AnchorStyles.Top | AnchorStyles.Left
            };
            Controls.Add(_tabBar);

            string[] tabTitles = new string[] { "Resim", "Video", "Ses", "Logo", "Yapay Zekâ" };
            _tabButtons = new Button[tabTitles.Length];
            int btnW = 116;
            for (int i = 0; i < tabTitles.Length; i++)
            {
                int idx = i;
                Button tb = new Button
                {
                    Left = i * (btnW + 4),
                    Top = 0,
                    Width = btnW,
                    Height = 34,
                    Text = tabTitles[i],
                    FlatStyle = FlatStyle.Flat,
                    Cursor = Cursors.Hand,
                    Font = new Font("Segoe UI Semibold", 9.2f),
                    Tag = "tabbtn"
                };
                tb.FlatAppearance.BorderSize = 0;
                tb.Paint += delegate(object s, PaintEventArgs e)
                {
                    if (_activeTab == idx)
                    {
                        using (SolidBrush br = new SolidBrush(_accentColor))
                            e.Graphics.FillRectangle(br, 0, tb.Height - 3, tb.Width, 3);
                    }
                };
                tb.Click += delegate { SelectTab(idx); };
                _tabButtons[i] = tb;
                _tabBar.Controls.Add(tb);
            }

            _tabHost = new Panel
            {
                Left = 12, Top = 168, Width = 596, Height = 398,
                BackColor = _surfaceColor,
                Padding = new Padding(1),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left
            };
            _tabHost.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(_borderColor))
                    e.Graphics.DrawRectangle(p, 0, 0, _tabHost.Width - 1, _tabHost.Height - 1);
            };
            Controls.Add(_tabHost);

            _tabImage = CreateTabPage();
            _tabVideo = CreateTabPage();
            _tabAudio = CreateTabPage();
            _tabLogo = CreateTabPage();
            _tabAi = CreateTabPage();
            _tabPages = new Panel[] { _tabImage, _tabVideo, _tabAudio, _tabLogo, _tabAi };

            // Right preview pane
            _lblPreviewTitle = AddCtrl<Label>(this, 624, 12, 220, 26, "Canlı ön izleme");
            _lblPreviewTitle.Font = new Font("Segoe UI Semibold", 10.8f);
            _lblPreviewTitle.Anchor = AnchorStyles.Top | AnchorStyles.Left;

            _btnCompare = AddCtrl<Button>(this, 870, 10, 120, 28, "Önce (Orijinal)");
            _btnRefresh = AddCtrl<Button>(this, 996, 10, 112, 28, "Yenile");

            _previewCard = new Panel
            {
                Left = 624, Top = 44, Width = 484, Height = 410,
                BackColor = _listBgColor,
                Padding = new Padding(1)
            };
            _previewCard.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(_borderColor))
                    e.Graphics.DrawRectangle(p, 0, 0, _previewCard.Width - 1, _previewCard.Height - 1);
            };
            Controls.Add(_previewCard);

            _previewBox = new PictureBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                BackColor = _listBgColor,
                SizeMode = PictureBoxSizeMode.Zoom
            };
            EnableDoubleBuffer(_previewBox);
            _previewCard.Controls.Add(_previewBox);

            _timePanel = new Panel
            {
                Left = 624, Top = 460, Width = 484, Height = 68,
                BackColor = _bgColor,
                Visible = false
            };
            Controls.Add(_timePanel);

            _timeTrack = new TrackBar
            {
                Left = 0, Top = 0, Width = 376, Minimum = 0, Maximum = 1000, Value = 0,
                TickStyle = TickStyle.None, BackColor = _bgColor,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                AutoSize = false, Height = 28
            };
            _timePanel.Controls.Add(_timeTrack);

            _lblTime = AddMutedLabel(_timePanel, 380, 4, 104, 22, "00:00 / 00:00");
            _lblTime.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _lblTime.TextAlign = ContentAlignment.MiddleRight;

            _btnPlayInner = AddCtrl<Button>(_timePanel, 0, 34, 88, 28, "▶ Oynat");
            _btnSetStart = AddCtrl<Button>(_timePanel, 94, 34, 100, 28, "Başlangıç yap");
            _btnSetEnd = AddCtrl<Button>(_timePanel, 200, 34, 78, 28, "Bitiş yap");
            _btnOpenVideoExt = AddCtrl<Button>(_timePanel, 284, 34, 86, 28, "Harici aç");
            _btnRefreshVideo = AddCtrl<Button>(_timePanel, 376, 34, 108, 28, "Tazele");
            _btnRefreshVideo.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            _btnBigPreview = AddCtrl<Button>(this, 624, 536, 236, 32, "Büyük ön izleme");
            _btnOpenExt = AddCtrl<Button>(this, 872, 536, 236, 32, "Dosyayı aç / oynat");

            _lblPreviewInfo = AddMutedLabel(this, 624, 574, 484, 82, "Bir dosya seçin. Logo ve yazıyı ön izlemede fareyle sürükleyebilirsiniz.");
            _lblPreviewInfo.AutoEllipsis = true;

            // Bottom left controls
            _lblStatus = AddMutedLabel(this, 12, 574, 596, 22, "Hazır.");
            _lblStatus.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;

            _btnApply = AddCtrl<Button>(this, 12, 602, 210, 44, "Uygula");
            _btnApply.Font = new Font("Segoe UI Semibold", 10.2f);
            _btnApply.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;

            _btnCancel = AddCtrl<Button>(this, 230, 602, 104, 44, "İptal");
            _btnCancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            _btnCancel.Enabled = false;

            _btnOpenOut = AddCtrl<Button>(this, 398, 602, 210, 44, "Çıktının klasörünü aç");
            _btnOpenOut.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            _btnOpenOut.Enabled = false;

            BuildImageTab();
            BuildVideoTab();
            BuildAudioTab();
            BuildLogoTab();
            BuildAiTab();

            SelectTab(0);
        }

        private Panel CreateTabPage()
        {
            Panel p = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = _surfaceColor,
                Visible = false
            };
            EnableDoubleBuffer(p);
            _tabHost.Controls.Add(p);
            return p;
        }

        private void SelectTab(int index)
        {
            if (index < 0 || index >= _tabPages.Length) index = 0;
            _activeTab = index;
            for (int i = 0; i < _tabPages.Length; i++)
            {
                _tabPages[i].Visible = (i == index);
                Button b = _tabButtons[i];
                bool active = (i == index);
                b.BackColor = active ? _surfaceColor : DarkUi.Blend(_bgColor, _surfaceColor, 0.35);
                b.ForeColor = active ? _textColor : _mutedColor;
                b.Invalidate();
            }
            StopVideoPlay();
            SchedulePreview();
        }

        private void BuildImageTab()
        {
            AddCtrl<Label>(_tabImage, 14, 15, 136, 22, "Hazır ölçü");
            _cbPreset = AddCombo(_tabImage, 154, 12, 304, 26);
            _presets["Instagram kare (1080x1080)"] = new int[] { 1080, 1080 };
            _presets["Instagram dikey (1080x1350)"] = new int[] { 1080, 1350 };
            _presets["Hikaye / Reels (1080x1920)"] = new int[] { 1080, 1920 };
            _presets["YouTube kapak (1280x720)"] = new int[] { 1280, 720 };
            _presets["Full HD (1920x1080)"] = new int[] { 1920, 1080 };
            _presets["Profil fotoğrafı (400x400)"] = new int[] { 400, 400 };
            _presets["Vesikalık 50x60 mm (591x709)"] = new int[] { 591, 709 };
            _presets["A4 300 dpi (2480x3508)"] = new int[] { 2480, 3508 };
            foreach (string k in _presets.Keys) _cbPreset.Items.Add(k);

            _btnOrigDims = AddCtrl<Button>(_tabImage, 466, 12, 114, 26, "Orijinal ölçü");

            AddCtrl<Label>(_tabImage, 14, 47, 136, 22, "Genişlik × Yükseklik");
            _numW = AddCtrl<NumericUpDown>(_tabImage, 154, 44, 96, 26, "");
            _numH = AddCtrl<NumericUpDown>(_tabImage, 258, 44, 96, 26, "");
            _numW.Minimum = 1; _numW.Maximum = 20000; _numW.Value = 1080;
            _numH.Minimum = 1; _numH.Maximum = 20000; _numH.Value = 1080;

            AddCtrl<Label>(_tabImage, 366, 47, 48, 22, "Biçim");
            _cbImgFormat = AddCombo(_tabImage, 418, 44, 162, 26);
            _cbImgFormat.Items.AddRange(new object[] { "jpg", "png", "webp" });
            _cbImgFormat.SelectedIndex = 0;

            AddCtrl<Label>(_tabImage, 14, 79, 136, 22, "Yerleştirme");
            _cbFit = AddCombo(_tabImage, 154, 76, 200, 26);
            _cbFit.Items.AddRange(new object[] { "Doldur (taşanı kırp)", "Sığdır (beyaz boşluk)", "Esnet" });
            _cbFit.SelectedIndex = 0;

            AddCtrl<Label>(_tabImage, 366, 79, 54, 22, "Döndür");
            _cbImgRotate = AddCombo(_tabImage, 424, 76, 156, 26);
            _cbImgRotate.Items.AddRange(new object[] { "Yok", "90° Saat Yönü", "180°", "90° Sola", "Yatay Çevir" });
            _cbImgRotate.SelectedIndex = 0;

            AddCtrl<Label>(_tabImage, 14, 111, 136, 22, "Renk filtresi");
            _cbImgFilter = AddCombo(_tabImage, 154, 108, 426, 26);
            _cbImgFilter.Items.AddRange(new object[] {
                "Yok (Orijinal)",
                "Siyah-Beyaz",
                "Canlı & Keskin",
                "Sıcak Sinematik",
                "Soğuk Ton",
                "Hafif Bulanık"
            });
            _cbImgFilter.SelectedIndex = 0;

            AddCtrl<Label>(_tabImage, 14, 143, 136, 22, "Yazı (isteğe bağlı)");
            _txtOverlay = AddCtrl<TextBox>(_tabImage, 154, 140, 426, 26, "");

            AddCtrl<Label>(_tabImage, 14, 175, 136, 22, "Yazı tipi / stili");
            _cbFont = AddCombo(_tabImage, 154, 172, 214, 26);
            List<string> fontNames = new List<string>();
            foreach (FontFamily ff in FontFamily.Families)
            {
                if (!fontNames.Contains(ff.Name)) fontNames.Add(ff.Name);
            }
            LoadUserFonts(fontNames);
            fontNames.Sort(StringComparer.CurrentCultureIgnoreCase);
            foreach (string fn in fontNames) _cbFont.Items.Add(fn);
            if (_cbFont.Items.Contains("Segoe UI")) _cbFont.SelectedItem = "Segoe UI";
            else if (_cbFont.Items.Count > 0) _cbFont.SelectedIndex = 0;

            _cbFontStyle = AddCombo(_tabImage, 374, 172, 114, 26);
            _cbFontStyle.Items.AddRange(new object[] { "Kalın", "Normal", "İtalik", "Kalın İtalik" });
            _cbFontStyle.SelectedIndex = 0;

            _btnAddFont = AddCtrl<Button>(_tabImage, 494, 171, 86, 28, "Font ekle");

            AddCtrl<Label>(_tabImage, 14, 207, 136, 22, "Konum / punto");
            _cbTextPos = AddCombo(_tabImage, 154, 204, 214, 26);
            _cbTextPos.Items.AddRange(new object[] { "Üst", "Orta", "Alt", "Serbest (fareyle taşı)" });
            _cbTextPos.SelectedIndex = 2;

            _numPt = AddCtrl<NumericUpDown>(_tabImage, 374, 204, 114, 26, "");
            _numPt.Minimum = 8; _numPt.Maximum = 1000; _numPt.Value = 72;
            AddCtrl<Label>(_tabImage, 494, 207, 40, 22, "pt");

            AddCtrl<Label>(_tabImage, 14, 239, 136, 22, "Renk / kontur");
            _btnTextColor = AddCtrl<Button>(_tabImage, 154, 236, 86, 26, "Yazı rengi");
            _btnTextColor.Tag = "swatch";
            _btnTextColor.BackColor = _textColorVal; _btnTextColor.ForeColor = Color.Black;
            _btnStrokeColor = AddCtrl<Button>(_tabImage, 246, 236, 82, 26, "Kontur");
            _btnStrokeColor.Tag = "swatch";
            _btnStrokeColor.BackColor = _strokeColorVal; _btnStrokeColor.ForeColor = Color.White;
            AddCtrl<Label>(_tabImage, 334, 239, 54, 22, "Kalınlık");
            _numStrokeW = AddCtrl<NumericUpDown>(_tabImage, 392, 236, 56, 26, "");
            _numStrokeW.Minimum = 0; _numStrokeW.Maximum = 16; _numStrokeW.Value = 3;
            _chkTextBox = AddCtrl<CheckBox>(_tabImage, 458, 238, 122, 24, "Arka kutu");

            AddCtrl<Label>(_tabImage, 14, 271, 136, 22, "Serbest konum (X, Y)");
            _numTextX = AddCtrl<NumericUpDown>(_tabImage, 154, 268, 96, 26, "");
            _numTextY = AddCtrl<NumericUpDown>(_tabImage, 258, 268, 96, 26, "");
            _numTextX.Minimum = 0; _numTextX.Maximum = 20000; _numTextX.Value = 40;
            _numTextY.Minimum = 0; _numTextY.Maximum = 20000; _numTextY.Value = 40;
            AddMutedLabel(_tabImage, 362, 271, 218, 22, "(sağ panelde fareyle taşı)");

            _lnkFonts = new LinkLabel
            {
                Left = 14, Top = 304, Width = 260, Height = 22,
                Text = "Ücretsiz font indir (Google Fonts)",
                LinkColor = DarkUi.Cyan,
                ActiveLinkColor = _accentColor
            };
            _lnkFonts.LinkClicked += delegate { try { Process.Start(new ProcessStartInfo("https://fonts.google.com/") { UseShellExecute = true }); } catch { } };
            _tabImage.Controls.Add(_lnkFonts);

            AddMutedLabel(_tabImage, 14, 328, 566, 36, "İndirdiğiniz .ttf / .otf fontları 'Font ekle' ile anında yükleyip kullanabilirsiniz. Orijinal dosyalarınız değişmez.");
        }

        private void BuildVideoTab()
        {
            AddCtrl<Label>(_tabVideo, 14, 19, 136, 22, "İşlem");
            _cbVideoOp = AddCombo(_tabVideo, 154, 16, 426, 26);
            _cbVideoOp.Items.AddRange(new object[] {
                "Kes (başlangıç - bitiş)",
                "Sesi kaldır",
                "Sesi MP3 olarak ayır",
                "Dikey 9:16 (Reels)",
                "Kare 1:1",
                "Yatay 16:9",
                "90 derece döndür",
                "2 kat hızlandır",
                "GIF yap",
                "Bir kare fotoğraf al",
                "Küçült",
                "Birleştir (listedeki sırayla)",
                "Yavaşlat (0,5 kat)"
            });
            _cbVideoOp.SelectedIndex = 0;

            AddCtrl<Label>(_tabVideo, 14, 57, 136, 22, "Başlangıç");
            _txtVStart = AddCtrl<TextBox>(_tabVideo, 154, 54, 130, 26, "");
            AddCtrl<Label>(_tabVideo, 306, 57, 46, 22, "Bitiş");
            _txtVEnd = AddCtrl<TextBox>(_tabVideo, 356, 54, 130, 26, "");

            AddMutedLabel(_tabVideo, 14, 94, 566, 62,
                "Süreyi saniye (90) veya dakika:saniye (1:30) yazın. Boş bırakırsanız baştan ya da sona kadar alınır.\r\n" +
                "Başlangıç ve bitiş Kes, GIF ve kare almada kullanılır. Birleştirme sırasını listedeki ▲ / ▼ butonlarıyla ayarlayabilirsiniz.");

            _btnMakeWheelVideo = AddCtrl<Button>(_tabVideo, 14, 174, 266, 34, "Seçili videoyu 15 sn Çark Logosu Yap");
            _btnMakeWheelVideo.Tag = "cyan";
            _btnMakeWheelVideo.Font = new Font("Segoe UI Semibold", 9.0f);
            AddMutedLabel(_tabVideo, 290, 174, 290, 38, "Videonun ilk 15 saniyesini anında yüzen çark logosu olarak oynatır.");
        }

        private void BuildAudioTab()
        {
            AddCtrl<Label>(_tabAudio, 14, 19, 136, 22, "İşlem");
            _cbAudioOp = AddCombo(_tabAudio, 154, 16, 426, 26);
            _cbAudioOp.Items.AddRange(new object[] {
                "Sessiz kısımları at",
                "Ses düzeyini dengele",
                "Arka plan gürültüsünü azalt",
                "Kes (başlangıç - bitiş)",
                "1,5 kat hızlandır",
                "Sesi yükselt (+6 dB)",
                "Yumuşak giriş / çıkış (Fade)"
            });
            _cbAudioOp.SelectedIndex = 0;

            AddCtrl<Label>(_tabAudio, 14, 57, 136, 22, "Başlangıç");
            _txtAStart = AddCtrl<TextBox>(_tabAudio, 154, 54, 130, 26, "");
            AddCtrl<Label>(_tabAudio, 306, 57, 46, 22, "Bitiş");
            _txtAEnd = AddCtrl<TextBox>(_tabAudio, 356, 54, 130, 26, "");

            AddMutedLabel(_tabAudio, 14, 94, 566, 40, "Videodan da doğrudan ses alınabilir. Çıktı yüksek kaliteli MP3 olur.");

            _btnCover = AddCtrl<Button>(_tabAudio, 14, 146, 196, 32, "MP3 → MP4 görseli seç");
            _lblCoverInfo = AddMutedLabel(_tabAudio, 220, 146, 360, 36, "Albüm kapağı; yoksa uygulama logosu kullanılır.");
            _btnCover.Click += delegate
            {
                using (OpenFileDialog d = new OpenFileDialog { Filter = "Görseller|*.png;*.jpg;*.jpeg;*.webp;*.bmp", Multiselect = false })
                {
                    if (d.ShowDialog() == DialogResult.OK)
                    {
                        CustomMp4CoverPath = d.FileName;
                        _lblCoverInfo.Text = Path.GetFileName(d.FileName);
                        RefreshPreview(false);
                    }
                }
            };
        }

        private void BuildLogoTab()
        {
            AddCtrl<Label>(_tabLogo, 14, 19, 136, 22, "Logo dosyası");
            _txtLogoPath = AddCtrl<TextBox>(_tabLogo, 154, 16, 236, 26, "");
            _txtLogoPath.ReadOnly = true;
            _btnPickLogo = AddCtrl<Button>(_tabLogo, 398, 15, 96, 28, "Logo seç");
            _btnClearLogo = AddCtrl<Button>(_tabLogo, 500, 15, 80, 28, "Kaldır");
            _btnPickLogo.Click += delegate
            {
                using (OpenFileDialog d = new OpenFileDialog { Filter = "Logo resmi|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif" })
                {
                    if (d.ShowDialog() == DialogResult.OK)
                    {
                        _txtLogoPath.Text = d.FileName;
                        SchedulePreview();
                    }
                }
            };
            _btnClearLogo.Click += delegate { _txtLogoPath.Text = ""; SchedulePreview(); };

            AddCtrl<Label>(_tabLogo, 14, 55, 136, 22, "Logo genişliği (px)");
            _numLgW = AddCtrl<NumericUpDown>(_tabLogo, 154, 52, 100, 26, "");
            _numLgW.Minimum = 1; _numLgW.Maximum = 20000; _numLgW.Value = 200;

            AddCtrl<Label>(_tabLogo, 14, 91, 136, 22, "Logo yüksekliği (px)");
            _numLgH = AddCtrl<NumericUpDown>(_tabLogo, 154, 88, 100, 26, "");
            _numLgH.Minimum = 0; _numLgH.Maximum = 20000; _numLgH.Value = 0;
            AddMutedLabel(_tabLogo, 266, 91, 280, 22, "0 = oranı otomatik koru");

            AddCtrl<Label>(_tabLogo, 14, 127, 136, 22, "Konum");
            _cbLgPos = AddCombo(_tabLogo, 154, 124, 236, 26);
            _cbLgPos.Items.AddRange(new object[] {
                "Sol üst", "Üst orta", "Sağ üst", "Sol orta", "Tam orta", "Sağ orta",
                "Sol alt", "Alt orta", "Sağ alt", "Serbest (fareyle taşı)"
            });
            _cbLgPos.SelectedIndex = 8;

            AddCtrl<Label>(_tabLogo, 14, 163, 136, 22, "Serbest X / Y (px)");
            _numLgX = AddCtrl<NumericUpDown>(_tabLogo, 154, 160, 96, 26, "");
            _numLgY = AddCtrl<NumericUpDown>(_tabLogo, 258, 160, 96, 26, "");
            _numLgX.Minimum = 0; _numLgX.Maximum = 20000; _numLgX.Value = 30;
            _numLgY.Minimum = 0; _numLgY.Maximum = 20000; _numLgY.Value = 30;
            AddMutedLabel(_tabLogo, 362, 163, 218, 22, "(sağ panelde sürükle)");

            AddCtrl<Label>(_tabLogo, 14, 199, 136, 22, "Kenar boşluğu (px)");
            _numLgMargin = AddCtrl<NumericUpDown>(_tabLogo, 154, 196, 100, 26, "");
            _numLgMargin.Maximum = 5000; _numLgMargin.Value = 30;

            AddCtrl<Label>(_tabLogo, 14, 235, 136, 22, "Görünürlük (%)");
            _numLgOpacity = AddCtrl<NumericUpDown>(_tabLogo, 154, 232, 100, 26, "");
            _numLgOpacity.Minimum = 5; _numLgOpacity.Maximum = 100; _numLgOpacity.Value = 100;

            AddMutedLabel(_tabLogo, 14, 274, 566, 52, "Ön izleme alanında fareyle logoyu fotoğraf veya video içinde istediğiniz yere sürükleyip bırakabilir, sağ-alt köşesinden boyutlandırabilirsiniz. Orijinal dosyalar değişmez.");
        }

        private void BuildAiTab()
        {
            AddCtrl<Label>(_tabAi, 14, 19, 136, 22, "Yapay zekâ");
            _cbAiProvider = AddCombo(_tabAi, 154, 16, 210, 26);
            _cbAiProvider.Items.AddRange(new object[] { "Gemini", "ChatGPT", "Claude" });

            AddCtrl<Label>(_tabAi, 14, 52, 136, 40, "Ne yapılsın? (kendi cümlenizle)");
            _txtAiPrompt = AddCtrl<TextBox>(_tabAi, 154, 50, 426, 54, "");
            _txtAiPrompt.Multiline = true;

            _btnAiCopy = AddCtrl<Button>(_tabAi, 14, 114, 276, 30, "1) Komutu kopyala, siteyi aç");
            _btnAiPaste = AddCtrl<Button>(_tabAi, 302, 114, 278, 30, "2) Kopyaladığım yanıtı uygula");
            AddMutedLabel(_tabAi, 14, 150, 566, 34, "Anahtarsız yol: sitede kendi hesabınızla oturum açın, yapıştırın, gelen yanıtı kopyalayıp 2'ye basın.");

            AddCtrl<Label>(_tabAi, 14, 192, 136, 22, "API anahtarı");
            _txtAiKey = AddCtrl<TextBox>(_tabAi, 154, 188, 426, 26, "");
            _txtAiKey.UseSystemPasswordChar = true;

            AddCtrl<Label>(_tabAi, 14, 226, 136, 22, "Model");
            _txtAiModel = AddCtrl<TextBox>(_tabAi, 154, 222, 216, 26, "");
            _btnAiAsk = AddCtrl<Button>(_tabAi, 380, 221, 200, 28, "Otomatik sor");
            _btnAiAsk.Tag = "cyan";

            _cbAiProvider.SelectedIndexChanged += delegate
            {
                string prov = Convert.ToString(_cbAiProvider.SelectedItem);
                if (prov == "Gemini") _txtAiModel.Text = "gemini-2.5-flash";
                else if (prov == "ChatGPT") _txtAiModel.Text = "gpt-4o-mini";
                else _txtAiModel.Text = "claude-haiku-4-5";
                _txtAiKey.Text = AppSettings.LoadApiKey(prov);
            };
            _cbAiProvider.SelectedIndex = 0;
        }

        public void ApplyRamSaverMode(bool enabled)
        {
            if (IsDisposed) return;
            if (_previewTimer != null) _previewTimer.Interval = enabled ? 350 : 180;
            if (_playTimer != null) _playTimer.Interval = enabled ? 450 : 280;
            if (enabled && !Visible && !IsBusy)
            {
                ClearPreview(null);
                lock (_cacheLock)
                {
                    _videoMetaCache.Clear();
                    _fontCache = null;
                }
                if (_dragLogoBmp != null) { _dragLogoBmp.Dispose(); _dragLogoBmp = null; _dragLogoPath = null; }
            }
        }

        public void ApplyLanguage()
        {
            if (IsDisposed) return;
            L.ApplyToControl(this);
            UpdateFilesHeader();
            Invalidate(true);
        }

        public void ApplyTheme()
        {
            BackColor = _bgColor;
            ForeColor = _textColor;
            if (IsHandleCreated) NativeMethods.ApplyDarkTitleBar(Handle);

            if (_fileListWrap != null) { _fileListWrap.BackColor = _listBgColor; _fileListWrap.Invalidate(); }
            if (_fileList != null)
            {
                _fileList.BackColor = _listBgColor;
                _fileList.ForeColor = _textColor;
                DarkUi.ApplyDarkScrollbar(_fileList);
            }
            if (_tabBar != null) _tabBar.BackColor = _bgColor;
            if (_tabHost != null) { _tabHost.BackColor = _surfaceColor; _tabHost.Invalidate(); }
            if (_previewCard != null) { _previewCard.BackColor = _listBgColor; _previewCard.Invalidate(); }
            if (_previewBox != null) _previewBox.BackColor = _listBgColor;
            if (_timePanel != null) _timePanel.BackColor = _bgColor;
            if (_timeTrack != null) _timeTrack.BackColor = _bgColor;

            ApplyThemeRecursive(this, false);

            if (_tabPages != null)
            {
                for (int i = 0; i < _tabPages.Length; i++)
                {
                    _tabPages[i].BackColor = _surfaceColor;
                    ApplyThemeRecursive(_tabPages[i], true);
                }
            }

            if (_tabButtons != null)
            {
                for (int i = 0; i < _tabButtons.Length; i++)
                {
                    bool active = (i == _activeTab);
                    _tabButtons[i].BackColor = active ? _surfaceColor : DarkUi.Blend(_bgColor, _surfaceColor, 0.35);
                    _tabButtons[i].ForeColor = active ? _textColor : _mutedColor;
                    _tabButtons[i].Invalidate();
                }
            }

            if (_btnApply != null)
            {
                _btnApply.BackColor = _accentColor;
                _btnApply.ForeColor = DarkUi.Current.AccentText;
            }
            if (_lnkFonts != null)
            {
                _lnkFonts.LinkColor = DarkUi.IsLight ? DarkUi.Blend(DarkUi.Cyan, Color.Black, 0.35) : DarkUi.Cyan;
                _lnkFonts.ActiveLinkColor = _accentColor;
            }
            Invalidate(true);
        }

        private void ApplyThemeRecursive(Control parent, bool insideCard)
        {
            Color btnBg = insideCard ? _listBgColor : _surfaceColor;
            foreach (Control c in parent.Controls)
            {
                if (c == _tabBar || c == _tabHost || c == _previewCard || c == _fileListWrap) continue;
                if (c is Label && !(c is LinkLabel))
                {
                    string tg = Convert.ToString(c.Tag);
                    c.ForeColor = (tg == "muted") ? _mutedColor : _textColor;
                }
                else if (c is CheckBox)
                {
                    c.ForeColor = _textColor;
                    c.BackColor = insideCard ? _surfaceColor : _bgColor;
                }
                else if (c is Button)
                {
                    string tg = Convert.ToString(c.Tag);
                    if (tg == "swatch" || tg == "tabbtn") continue;
                    if (c == _btnApply) continue;
                    if (tg == "cyan")
                    {
                        c.BackColor = DarkUi.Blend(btnBg, DarkUi.Cyan, 0.22);
                        c.ForeColor = DarkUi.IsLight ? _textColor : DarkUi.Blend(DarkUi.Cyan, Color.White, 0.45);
                    }
                    else
                    {
                        c.BackColor = btnBg;
                        c.ForeColor = _textColor;
                    }
                }
                else if (c is TextBox || c is NumericUpDown)
                {
                    c.BackColor = _listBgColor;
                    c.ForeColor = _textColor;
                }
                else if (c is ComboBox)
                {
                    c.BackColor = _listBgColor;
                    c.ForeColor = _textColor;
                    c.Invalidate();
                }
                if (c == _timePanel) ApplyThemeRecursive(c, false);
            }
        }

        private void LayoutRightPane()
        {
            if (_previewCard == null) return;
            int sagX = 624;
            int sagW = Math.Max(360, ClientSize.Width - sagX - 12);
            _lblPreviewTitle.Left = sagX;
            _btnCompare.Left = sagX + sagW - 238;
            _btnRefresh.Left = sagX + sagW - 112;
            int previewH = Math.Max(200, ClientSize.Height - 246);
            _previewCard.SetBounds(sagX, 44, sagW, previewH);
            _timePanel.SetBounds(sagX, _previewCard.Bottom + 6, sagW, 68);
            int btnY = ClientSize.Height - 122;
            int halfW = (sagW - 12) / 2;
            _btnBigPreview.SetBounds(sagX, btnY, halfW, 32);
            _btnOpenExt.SetBounds(_btnBigPreview.Right + 12, btnY, sagW - halfW - 12, 32);
            _lblPreviewInfo.SetBounds(sagX, ClientSize.Height - 84, sagW, 74);
            DarkUi.ApplyRounded(_btnBigPreview, 8);
            DarkUi.ApplyRounded(_btnOpenExt, 8);
        }

        private void UpdateFilesHeader()
        {
            if (_lblFilesHeader != null && _fileList != null)
                _lblFilesHeader.Text = L.Tr(string.Format("Dosyalar ({0}) — sürükleyip bırakabilirsiniz", _fileList.Items.Count));
        }

        private void MoveSelectedFile(int delta)
        {
            if (!_btnApply.Enabled) return;
            int idx = _fileList.SelectedIndex;
            if (idx < 0) return;
            int next = idx + delta;
            if (next < 0 || next >= _fileList.Items.Count) return;
            object item = _fileList.Items[idx];
            _fileList.Items.RemoveAt(idx);
            _fileList.Items.Insert(next, item);
            _fileList.SelectedIndex = next;
        }

        private void WireEvents()
        {
            Resize += delegate { LayoutRightPane(); };

            Shown += delegate
            {
                ApplyTheme();
                ApplyLanguage();
                RefreshPreview(false);
            };

            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    Interlocked.Increment(ref _previewGen);
                    StopVideoPlay();
                    Hide();
                    ClearPreview(null);
                    if (_dragLogoBmp != null) { _dragLogoBmp.Dispose(); _dragLogoBmp = null; _dragLogoPath = null; }
                    if (AppSettings.LowRamModeEnabled)
                    {
                        lock (_cacheLock)
                        {
                            _videoMetaCache.Clear();
                            _fontCache = null;
                        }
                        NativeMethods.TrimWorkingSet(true);
                    }
                    else
                    {
                        NativeMethods.TrimWorkingSetLight();
                    }
                }
            };

            DragEnter += delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop) && _btnApply.Enabled)
                    e.Effect = DragDropEffects.Copy;
            };
            DragDrop += delegate(object s, DragEventArgs e)
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null) AddFiles(files);
            };

            _btnMoveUp.Click += delegate { MoveSelectedFile(-1); };
            _btnMoveDown.Click += delegate { MoveSelectedFile(1); };

            _fileList.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Delete && _btnApply.Enabled) _btnRemove.PerformClick();
            };

            _btnPick.Click += delegate
            {
                List<string> exts = new List<string>();
                foreach (string x in AppTools.ImageExts) exts.Add("*" + x);
                foreach (string x in AppTools.MediaExts) exts.Add("*" + x);
                using (OpenFileDialog d = new OpenFileDialog { Multiselect = true, Filter = "Resim, video ve ses|" + string.Join(";", exts.ToArray()) })
                {
                    if (d.ShowDialog() == DialogResult.OK) AddFiles(d.FileNames);
                }
            };
            _btnRemove.Click += delegate
            {
                int idx = _fileList.SelectedIndex;
                if (idx >= 0)
                {
                    _fileList.Items.RemoveAt(idx);
                    if (_fileList.Items.Count > 0) _fileList.SelectedIndex = Math.Min(idx, _fileList.Items.Count - 1);
                    _scrubSec = null;
                    UpdateFilesHeader();
                    SchedulePreview();
                }
            };
            _btnClear.Click += delegate
            {
                _fileList.Items.Clear();
                lock (_cacheLock) { _videoMetaCache.Clear(); }
                _scrubSec = null;
                UpdateFilesHeader();
                ClearPreview(null);
            };
            _btnOpenOut.Click += delegate
            {
                if (!string.IsNullOrEmpty(_lastOut))
                    AppTools.OpenExplorerSelect(_lastOut);
            };

            _btnOrigDims.Click += delegate
            {
                string k = SelectedFile();
                if (string.IsNullOrEmpty(k) || !File.Exists(k) || !AppTools.ImageExts.Contains(Path.GetExtension(k)))
                {
                    _lblStatus.Text = "Önce listeden bir görsel seçin.";
                    return;
                }
                _btnOrigDims.Enabled = false;
                Task.Run(delegate
                {
                    Size sz = GetImageDims(k);
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (IsDisposed) return;
                            _btnOrigDims.Enabled = true;
                            if (sz.Width > 0 && sz.Height > 0)
                            {
                                _programmaticChange = true;
                                _cbPreset.SelectedIndex = -1;
                                _numW.Value = Math.Max(_numW.Minimum, Math.Min(_numW.Maximum, sz.Width));
                                _numH.Value = Math.Max(_numH.Minimum, Math.Min(_numH.Maximum, sz.Height));
                                _programmaticChange = false;
                                _lblStatus.Text = string.Format("Orijinal ölçü uygulandı: {0}×{1} px", sz.Width, sz.Height);
                                SchedulePreview();
                            }
                            else
                            {
                                _lblStatus.Text = "Görsel boyutu okunamadı.";
                            }
                        }));
                    }
                    catch { }
                });
            };

            _btnMakeWheelVideo.Click += delegate
            {
                string k = SelectedFile();
                if (string.IsNullOrEmpty(k) || !File.Exists(k) || !AppTools.VideoExts.Contains(Path.GetExtension(k)))
                {
                    DarkUi.ShowMessage(this, "Önce listeden bir video dosyası seçin.", "Çark Video Logosu", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                _btnMakeWheelVideo.Enabled = false;
                _btnMakeWheelVideo.Text = "15 sn video hazırlanıyor…";
                _lblStatus.Text = "Seçili video 15 sn çark logosu olarak hazırlanıyor…";
                _owner.SetWheelVideoLogo(k, delegate(bool ok, string msg)
                {
                    if (IsDisposed) return;
                    _btnMakeWheelVideo.Enabled = true;
                    _btnMakeWheelVideo.Text = "Seçili videoyu 15 sn Çark Logosu Yap";
                    _lblStatus.Text = ok ? ("Çark videosu aktif: " + msg) : ("Hazırlanamadı: " + (msg ?? ""));
                    if (!ok) DarkUi.ShowMessage(this, msg ?? "Video logosu hazırlanamadı.", "Çark Video Logosu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                });
            };

            _btnApply.Click += BtnApply_Click;
            _btnCancel.Click += delegate { CancelJobs(); _lblStatus.Text = "İptal edildi."; };

            // Color & font buttons
            _btnTextColor.Click += delegate
            {
                using (ColorDialog cd = new ColorDialog { Color = _textColorVal, FullOpen = true })
                {
                    if (cd.ShowDialog() == DialogResult.OK)
                    {
                        _textColorVal = cd.Color;
                        _btnTextColor.BackColor = cd.Color;
                        double lum = cd.Color.R * 0.299 + cd.Color.G * 0.587 + cd.Color.B * 0.114;
                        _btnTextColor.ForeColor = lum > 140 ? Color.Black : Color.White;
                        SchedulePreview();
                    }
                }
            };
            _btnStrokeColor.Click += delegate
            {
                using (ColorDialog cd = new ColorDialog { Color = _strokeColorVal, FullOpen = true })
                {
                    if (cd.ShowDialog() == DialogResult.OK)
                    {
                        _strokeColorVal = cd.Color;
                        _btnStrokeColor.BackColor = cd.Color;
                        double lum = cd.Color.R * 0.299 + cd.Color.G * 0.587 + cd.Color.B * 0.114;
                        _btnStrokeColor.ForeColor = lum > 140 ? Color.Black : Color.White;
                        SchedulePreview();
                    }
                }
            };
            _btnAddFont.Click += BtnAddFont_Click;

            // AI buttons
            _btnAiCopy.Click += delegate
            {
                try
                {
                    Clipboard.SetText(BuildAiPrompt());
                    string prov = Convert.ToString(_cbAiProvider.SelectedItem);
                    string url = prov == "Gemini" ? "https://gemini.google.com/app" : (prov == "ChatGPT" ? "https://chatgpt.com/" : "https://claude.ai/new");
                    Process.Start(url);
                    _lblStatus.Text = "Komut kopyalandı. Sitede Ctrl+V ile yapıştırıp gönderin.";
                }
                catch (Exception ex) { ShowAiError(ex.Message); }
            };
            _btnAiPaste.Click += delegate
            {
                try { ApplyAiJson(Clipboard.GetText()); }
                catch (Exception ex) { ShowAiError(ex.Message); }
            };
            _btnAiAsk.Click += delegate
            {
                try
                {
                    string key = _txtAiKey.Text.Trim();
                    if (key.Length == 0) throw new Exception("API anahtarı girin veya anahtarsız yolu kullanın.");
                    string prompt = BuildAiPrompt();
                    string model = _txtAiModel.Text.Trim();
                    if (!Regex.IsMatch(model, @"^[a-zA-Z0-9._-]{1,80}$"))
                        throw new Exception("Geçersiz model adı. Yalnızca harf, rakam, nokta, tire ve alt çizgi kullanılabilir.");
                    string prov = Convert.ToString(_cbAiProvider.SelectedItem);

                    _btnAiAsk.Enabled = false;
                    _lblStatus.Text = "Yapay zekâya soruluyor…";
                    Task.Run(delegate
                    {
                        string resp = null;
                        string errMsg = null;
                        try { resp = AskAiApi(prov, key, model, prompt); }
                        catch (Exception ex) { errMsg = ex.Message; }
                        try
                        {
                            BeginInvoke(new Action(delegate
                            {
                                if (IsDisposed) return;
                                _btnAiAsk.Enabled = true;
                                if (!string.IsNullOrEmpty(errMsg)) ShowAiError(errMsg);
                                else
                                {
                                    try { ApplyAiJson(resp); }
                                    catch (Exception ex) { ShowAiError(ex.Message); }
                                }
                            }));
                        }
                        catch { }
                    });
                }
                catch (Exception ex) { ShowAiError(ex.Message); }
            };

            // Preview triggers
            _cbPreset.SelectedIndexChanged += delegate
            {
                if (_programmaticChange) return;
                string key = Convert.ToString(_cbPreset.SelectedItem);
                int[] dims;
                if (key != null && _presets.TryGetValue(key, out dims))
                {
                    _programmaticChange = true;
                    _numW.Value = dims[0];
                    _numH.Value = dims[1];
                    _programmaticChange = false;
                }
                SchedulePreview();
            };

            _fileList.SelectedIndexChanged += delegate { StopVideoPlay(); _scrubSec = null; SchedulePreview(); };
            _txtOverlay.TextChanged += delegate { SchedulePreview(); };
            _numPt.ValueChanged += delegate { SchedulePreview(); };
            _cbTextPos.SelectedIndexChanged += delegate { SchedulePreview(); };
            _cbFont.SelectedIndexChanged += delegate { SchedulePreview(); };
            _cbFontStyle.SelectedIndexChanged += delegate { SchedulePreview(); };
            _numStrokeW.ValueChanged += delegate { SchedulePreview(); };
            _chkTextBox.CheckedChanged += delegate { SchedulePreview(); };
            _numTextX.ValueChanged += delegate { if (!_programmaticChange) { _cbTextPos.SelectedIndex = 3; SchedulePreview(); } };
            _numTextY.ValueChanged += delegate { if (!_programmaticChange) { _cbTextPos.SelectedIndex = 3; SchedulePreview(); } };
            _cbFit.SelectedIndexChanged += delegate { SchedulePreview(); };
            _cbImgFormat.SelectedIndexChanged += delegate { SchedulePreview(); };
            _cbImgRotate.SelectedIndexChanged += delegate { SchedulePreview(); };
            _cbImgFilter.SelectedIndexChanged += delegate { SchedulePreview(); };
            _numW.ValueChanged += delegate { SchedulePreview(); };
            _numH.ValueChanged += delegate { SchedulePreview(); };
            _cbVideoOp.SelectedIndexChanged += delegate { SchedulePreview(); };
            _txtVStart.TextChanged += delegate { StopVideoPlay(); _scrubSec = null; SchedulePreview(); };
            _txtVEnd.TextChanged += delegate { SchedulePreview(); };
            _cbAudioOp.SelectedIndexChanged += delegate { SchedulePreview(); };
            _numLgW.ValueChanged += delegate { SchedulePreview(); };
            _numLgH.ValueChanged += delegate { SchedulePreview(); };
            _numLgMargin.ValueChanged += delegate { SchedulePreview(); };
            _numLgOpacity.ValueChanged += delegate { SchedulePreview(); };
            _cbLgPos.SelectedIndexChanged += delegate { SchedulePreview(); };
            _numLgX.ValueChanged += delegate { if (!_programmaticChange) { _cbLgPos.SelectedIndex = 9; SchedulePreview(); } };
            _numLgY.ValueChanged += delegate { if (!_programmaticChange) { _cbLgPos.SelectedIndex = 9; SchedulePreview(); } };

            // Video scrubber & buttons
            _btnCompare.Click += delegate
            {
                _showOriginal = !_showOriginal;
                _btnCompare.Text = _showOriginal ? "Sonra (Düzenli)" : "Önce (Orijinal)";
                RefreshPreview(false);
            };
            _btnRefresh.Click += delegate { RefreshPreview(false); };
            _btnRefreshVideo.Click += delegate { RefreshPreview(false); };
            _btnPlayInner.Click += delegate
            {
                if (_playing) { StopVideoPlay(); return; }
                string k = SelectedFile();
                if (string.IsNullOrEmpty(k) || !AppTools.VideoExts.Contains(Path.GetExtension(k))) return;
                _playing = true;
                _btnPlayInner.Text = "❚❚ Duraklat";
                _playTimer.Start();
            };
            _timeTrack.Scroll += delegate
            {
                if (_scrubLock) return;
                string k = SelectedFile();
                if (string.IsNullOrEmpty(k)) return;
                VideoMeta vm = GetVideoMetaCachedOnly(k);
                if (vm == null || vm.Duration <= 0) return;
                _scrubSec = vm.Duration * (_timeTrack.Value / 1000.0);
                _lblTime.Text = string.Format("{0} / {1}", AppTools.FormatTimestamp(_scrubSec.Value), AppTools.FormatTimestamp(vm.Duration));
                SchedulePreview();
            };
            _btnSetStart.Click += delegate
            {
                if (_scrubSec.HasValue)
                {
                    _txtVStart.Text = AppTools.FormatTimestamp(_scrubSec.Value);
                    _lblStatus.Text = "Başlangıç ayarlandı: " + _txtVStart.Text;
                }
            };
            _btnSetEnd.Click += delegate
            {
                if (_scrubSec.HasValue)
                {
                    _txtVEnd.Text = AppTools.FormatTimestamp(_scrubSec.Value);
                    _lblStatus.Text = "Bitiş ayarlandı: " + _txtVEnd.Text;
                }
            };
            EventHandler openExtHandler = delegate
            {
                string k = SelectedFile();
                if (!string.IsNullOrEmpty(k) && File.Exists(k))
                {
                    string ext = (Path.GetExtension(k) ?? "").ToLowerInvariant();
                    if (AppTools.ImageExts.Contains(ext) || AppTools.MediaExts.Contains(ext))
                        try { Process.Start(new ProcessStartInfo(k) { UseShellExecute = true }); } catch { }
                }
            };
            _btnOpenVideoExt.Click += openExtHandler;
            _btnOpenExt.Click += openExtHandler;
            _btnBigPreview.Click += delegate
            {
                if (_previewBox.Image == null) return;
                using (Form d = new Form { Text = "Büyük Ön İzleme", ClientSize = new Size(960, 640), StartPosition = FormStartPosition.CenterParent, BackColor = _bgColor, ForeColor = _textColor })
                {
                    if (Icon != null) d.Icon = Icon;
                    d.Shown += delegate { NativeMethods.ApplyDarkTitleBar(d.Handle); };
                    PictureBox pb = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = _listBgColor, Image = new Bitmap(_previewBox.Image) };
                    d.Controls.Add(pb);
                    d.FormClosed += delegate { if (pb.Image != null) pb.Image.Dispose(); };
                    d.ShowDialog(this);
                }
            };

            // Direct mouse drag & resize on preview box
            _previewBox.Paint += PreviewBox_Paint;
            _previewBox.MouseDown += PreviewBox_MouseDown;
            _previewBox.MouseMove += PreviewBox_MouseMove;
            _previewBox.MouseUp += PreviewBox_MouseUp;
            _previewBox.MouseLeave += delegate { if (_dragHover && _dragMode == null) { _dragHover = false; _previewBox.Invalidate(); } };
        }

        public bool IsBusy { get { return !_btnApply.Enabled; } }

        public void OpenWithFiles(IEnumerable<string> paths)
        {
            ApplyTheme();
            if (_btnApply.Enabled && paths != null) AddFiles(paths);
            Show();
            WindowState = FormWindowState.Normal;
            BringToFront();
            Activate();
            SchedulePreview();
        }

        public void AddFiles(IEnumerable<string> paths)
        {
            foreach (string y in paths)
            {
                if (string.IsNullOrEmpty(y)) continue;
                if (Directory.Exists(y))
                {
                    try { AddFiles(Directory.GetFiles(y)); } catch { }
                    continue;
                }
                string ext = Path.GetExtension(y);
                if ((AppTools.ImageExts.Contains(ext) || AppTools.MediaExts.Contains(ext)) && !_fileList.Items.Contains(y))
                    _fileList.Items.Add(y);
            }
            UpdateFilesHeader();
            if (_fileList.Items.Count > 0 && _activeTab < 3)
            {
                string ext = Path.GetExtension(Convert.ToString(_fileList.Items[0]));
                if (AppTools.VideoExts.Contains(ext))
                {
                    if (_activeTab == 0) SelectTab(1);
                }
                else if (AppTools.MediaExts.Contains(ext)) SelectTab(2);
                else SelectTab(0);
            }
            if (_fileList.Items.Count > 0 && _fileList.SelectedIndex < 0) _fileList.SelectedIndex = 0;
            _scrubSec = null;
            SchedulePreview();
        }

        private string SelectedFile()
        {
            if (_fileList.SelectedItem != null) return _fileList.SelectedItem.ToString();
            if (_fileList.Items.Count > 0) return _fileList.Items[0].ToString();
            return null;
        }

        private void LoadUserFonts(List<string> fontNames)
        {
            try
            {
                if (!Directory.Exists(AppSettings.UserFontsDir)) return;
                foreach (string f in Directory.GetFiles(AppSettings.UserFontsDir))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext != ".ttf" && ext != ".otf") continue;
                    try
                    {
                        _userFonts.AddFontFile(f);
                        if (_userFonts.Families.Length > 0)
                        {
                            FontFamily fam = _userFonts.Families[_userFonts.Families.Length - 1];
                            _userFontMap[fam.Name] = fam;
                            if (fontNames != null && !fontNames.Contains(fam.Name)) fontNames.Add(fam.Name);
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        private void BtnAddFont_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog d = new OpenFileDialog { Filter = "Yazı tipleri|*.ttf;*.otf", Multiselect = true })
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                try
                {
                    Directory.CreateDirectory(AppSettings.UserFontsDir);
                    foreach (string file in d.FileNames)
                    {
                        string dst = Path.Combine(AppSettings.UserFontsDir, Path.GetFileName(file));
                        File.Copy(file, dst, true);
                        _userFonts.AddFontFile(dst);
                        if (_userFonts.Families.Length > 0)
                        {
                            FontFamily fam = _userFonts.Families[_userFonts.Families.Length - 1];
                            _userFontMap[fam.Name] = fam;
                            if (!_cbFont.Items.Contains(fam.Name)) _cbFont.Items.Add(fam.Name);
                            _cbFont.SelectedItem = fam.Name;
                        }
                    }
                    lock (_cacheLock) { _fontCache = null; }
                    SchedulePreview();
                }
                catch (Exception ex)
                {
                    DarkUi.ShowMessage("Yazı tipi eklenemedi:\n" + ex.Message, "Çevirgeç Stüdyo");
                }
            }
        }

        private string ResolveFontFile(string family, string style)
        {
            string winFonts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");
            string defFont = Path.Combine(winFonts, "segoeuib.ttf");
            if (!File.Exists(defFont)) defFont = Path.Combine(winFonts, "segoeui.ttf");
            if (string.IsNullOrEmpty(family)) return defFont.Replace('\\', '/');

            Dictionary<string, string> cache;
            lock (_cacheLock)
            {
                if (_fontCache == null)
                {
                    Dictionary<string, string> built = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                    // 1) Kullanici ozel font klasoru (kucuk klasor - hizli & dusuk RAM)
                    if (Directory.Exists(AppSettings.UserFontsDir))
                    {
                        try
                        {
                            foreach (string f in Directory.GetFiles(AppSettings.UserFontsDir))
                            {
                                string ext = Path.GetExtension(f).ToLowerInvariant();
                                if (ext != ".ttf" && ext != ".otf") continue;
                                string fileStem = Path.GetFileNameWithoutExtension(f);
                                if (!built.ContainsKey(fileStem)) built[fileStem] = f;
                                try
                                {
                                    using (PrivateFontCollection pfc = new PrivateFontCollection())
                                    {
                                        pfc.AddFontFile(f);
                                        if (pfc.Families.Length > 0)
                                        {
                                            string famName = pfc.Families[0].Name;
                                            string lower = fileStem.ToLowerInvariant();
                                            string key = famName;
                                            if (lower.Contains("bold") && (lower.Contains("italic") || lower.Contains("oblique"))) key = famName + " Bold Italic";
                                            else if (lower.Contains("bold")) key = famName + " Bold";
                                            else if (lower.Contains("italic") || lower.Contains("oblique")) key = famName + " Italic";
                                            if (!built.ContainsKey(key)) built[key] = f;
                                            if (!built.ContainsKey(famName)) built[famName] = f;
                                        }
                                    }
                                }
                                catch { }
                            }
                        }
                        catch { }
                    }

                    // 2) Sistem fontlarini Windows Kayit Defteri'nden 0 MB GDI+ bellek ile aninda oku (400+ fontu RAM'e yuklemeden!)
                    string localFonts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Fonts");
                    Microsoft.Win32.RegistryKey[] regRoots = new Microsoft.Win32.RegistryKey[] {
                        Microsoft.Win32.Registry.CurrentUser,
                        Microsoft.Win32.Registry.LocalMachine
                    };
                    foreach (Microsoft.Win32.RegistryKey root in regRoots)
                    {
                        try
                        {
                            using (Microsoft.Win32.RegistryKey fk = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts"))
                            {
                                if (fk == null) continue;
                                foreach (string valName in fk.GetValueNames())
                                {
                                    string rawVal = fk.GetValue(valName) as string;
                                    if (string.IsNullOrWhiteSpace(rawVal)) continue;
                                    string fullPath = Path.IsPathRooted(rawVal) ? rawVal : Path.Combine(winFonts, rawVal);
                                    if (!File.Exists(fullPath))
                                    {
                                        string alt = Path.Combine(localFonts, Path.GetFileName(rawVal));
                                        if (File.Exists(alt)) fullPath = alt;
                                        else continue;
                                    }
                                    string ext = Path.GetExtension(fullPath).ToLowerInvariant();
                                    if (ext != ".ttf" && ext != ".otf") continue;

                                    string cleanName = Regex.Replace(valName, @"\s*\((TrueType|OpenType|All res)\)\s*$", "", RegexOptions.IgnoreCase).Trim();
                                    if (!string.IsNullOrEmpty(cleanName) && !built.ContainsKey(cleanName))
                                        built[cleanName] = fullPath;

                                    string stem = Path.GetFileNameWithoutExtension(fullPath);
                                    if (!string.IsNullOrEmpty(stem) && !built.ContainsKey(stem))
                                        built[stem] = fullPath;
                                }
                            }
                        }
                        catch { }
                    }

                    _fontCache = built;
                }
                cache = _fontCache;
            }

            string q = family.Trim();
            string[] candidates;
            if (style == "Normal") candidates = new string[] { q + " Regular", q + " Normal", q };
            else if (style == "İtalik") candidates = new string[] { q + " Italic", q + " İtalik", q + " Oblique", q };
            else if (style == "Kalın İtalik") candidates = new string[] { q + " Bold Italic", q + " Kalın İtalik", q + " Bold", q + " Kalın", q + " Italic", q };
            else candidates = new string[] { q + " Bold", q + " Kalın", q };

            foreach (string c in candidates)
            {
                string hit;
                if (cache.TryGetValue(c, out hit)) return hit.Replace('\\', '/');
            }
            foreach (KeyValuePair<string, string> kv in cache)
            {
                if (kv.Key.StartsWith(q, StringComparison.OrdinalIgnoreCase)) return kv.Value.Replace('\\', '/');
            }
            return defFont.Replace('\\', '/');
        }

        private VideoMeta GetVideoMetaCachedOnly(string path)
        {
            lock (_cacheLock)
            {
                VideoMeta cached;
                if (_videoMetaCache.TryGetValue(path, out cached)) return cached;
                return null;
            }
        }

        private VideoMeta GetVideoMeta(string path)
        {
            VideoMeta cached = GetVideoMetaCachedOnly(path);
            if (cached != null) return cached;

            VideoMeta vm = new VideoMeta();
            if (!string.IsNullOrEmpty(AppTools.Ffprobe))
            {
                try
                {
                    string stdout, stderr;
                    ConversionEngine.RunProcessSync(AppTools.Ffprobe,
                        string.Format("-v error -show_entries stream=codec_type,width,height -show_entries format=duration -of json {0}", AppTools.QuoteArg(path)),
                        out stdout, out stderr);
                    if (!string.IsNullOrWhiteSpace(stdout))
                    {
                        JavaScriptSerializer ser = new JavaScriptSerializer();
                        Dictionary<string, object> j = ser.Deserialize<Dictionary<string, object>>(stdout);
                        if (j != null)
                        {
                            if (j.ContainsKey("format") && j["format"] is Dictionary<string, object>)
                            {
                                Dictionary<string, object> fmt = (Dictionary<string, object>)j["format"];
                                if (fmt.ContainsKey("duration") && fmt["duration"] != null)
                                    double.TryParse(fmt["duration"].ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out vm.Duration);
                            }
                            if (j.ContainsKey("streams") && j["streams"] is System.Collections.IList)
                            {
                                foreach (object o in (System.Collections.IList)j["streams"])
                                {
                                    Dictionary<string, object> s = o as Dictionary<string, object>;
                                    if (s == null) continue;
                                    string ct = s.ContainsKey("codec_type") && s["codec_type"] != null ? s["codec_type"].ToString() : "";
                                    if (ct == "video" && vm.Width == 0)
                                    {
                                        if (s.ContainsKey("width") && s["width"] != null) vm.Width = Convert.ToInt32(s["width"], CultureInfo.InvariantCulture);
                                        if (s.ContainsKey("height") && s["height"] != null) vm.Height = Convert.ToInt32(s["height"], CultureInfo.InvariantCulture);
                                    }
                                    if (ct == "audio") vm.HasAudio = true;
                                }
                            }
                        }
                    }
                }
                catch { }
            }
            if (vm.Duration <= 0 && !string.IsNullOrEmpty(AppTools.Ffmpeg))
            {
                try
                {
                    string stderr;
                    ConversionEngine.RunProcessSync(AppTools.Ffmpeg, "-nostdin -hide_banner -i " + AppTools.QuoteArg(path), out stderr);
                    if (!string.IsNullOrEmpty(stderr))
                    {
                        Match m = Regex.Match(stderr, @"Duration: (\d+):(\d+):(\d+(\.\d+)?)");
                        if (m.Success)
                        {
                            vm.Duration = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 3600
                                + int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) * 60
                                + double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                        }
                        vm.HasAudio = Regex.IsMatch(stderr, @"Stream #.*Audio:");
                    }
                }
                catch { }
            }
            lock (_cacheLock)
            {
                if (_videoMetaCache.Count > 128) _videoMetaCache.Clear();
                _videoMetaCache[path] = vm;
            }
            return vm;
        }

        private Size GetImageDims(string path)
        {
            if (string.IsNullOrEmpty(AppTools.Magick)) return Size.Empty;
            try
            {
                string stdout, stderr;
                ConversionEngine.RunProcessSync(AppTools.Magick, string.Format("identify -format \"%w %h\" {0}", AppTools.QuoteArg(path + "[0]")), out stdout, out stderr);
                Match m = Regex.Match(stdout ?? "", @"(\d+)\s+(\d+)");
                if (m.Success)
                    return new Size(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
            }
            catch { }
            return Size.Empty;
        }

        private static string GetMagickRotateArgs(int rotateIndex)
        {
            switch (rotateIndex)
            {
                case 1: return " -rotate 90";
                case 2: return " -rotate 180";
                case 3: return " -rotate 270";
                case 4: return " -flop";
                default: return "";
            }
        }

        private static string GetMagickFilterArgs(int filterIndex)
        {
            switch (filterIndex)
            {
                case 1: return " -colorspace Gray";
                case 2: return " -modulate 104,126,100 -unsharp 0x1";
                case 3: return " -modulate 102,114,96 -color-matrix \"1.08 0 0 0 1.01 0 0 0 0.90\"";
                case 4: return " -modulate 100,108,104 -color-matrix \"0.92 0 0 0 1.00 0 0 0 1.10\"";
                case 5: return " -gaussian-blur 0x2.5";
                default: return "";
            }
        }

        private LogoParams GetLogoParams()
        {
            LogoParams lp = new LogoParams();
            lp.En = (int)_numLgW.Value;
            lp.Boy = (int)_numLgH.Value;
            lp.Bos = (int)_numLgMargin.Value;
            lp.Sira = _cbLgPos.SelectedIndex < 0 ? 8 : _cbLgPos.SelectedIndex;
            lp.Serbest = (lp.Sira == 9);
            lp.SaydamStr = ((double)_numLgOpacity.Value / 100.0).ToString(CultureInfo.InvariantCulture);
            lp.OlcuIm = lp.Boy > 0 ? string.Format("{0}x{1}!", lp.En, lp.Boy) : string.Format("{0}x", lp.En);
            lp.HFf = lp.Boy > 0 ? lp.Boy : -1;

            if (lp.Serbest)
            {
                lp.Yon = "northwest";
                lp.Bx = (int)_numLgX.Value;
                lp.By = (int)_numLgY.Value;
                lp.XFf = lp.Bx.ToString(CultureInfo.InvariantCulture);
                lp.YFf = lp.By.ToString(CultureInfo.InvariantCulture);
            }
            else
            {
                string[] grav = new string[] { "northwest", "north", "northeast", "west", "center", "east", "southwest", "south", "southeast" };
                lp.Yon = grav[lp.Sira];
                lp.Bx = (lp.Sira % 3 == 1) ? 0 : lp.Bos;
                lp.By = (lp.Sira >= 3 && lp.Sira <= 5) ? 0 : lp.Bos;
                string[] xExpr = new string[] { lp.Bos.ToString(CultureInfo.InvariantCulture), "(W-w)/2", "W-w-" + lp.Bos };
                string[] yExpr = new string[] { lp.Bos.ToString(CultureInfo.InvariantCulture), "(H-h)/2", "H-h-" + lp.Bos };
                lp.XFf = xExpr[lp.Sira % 3];
                lp.YFf = yExpr[lp.Sira / 3];
            }
            return lp;
        }

        private static OverlayBox ComputeLogoBox(int cw, int ch, int lw, int lh, LogoParams lp)
        {
            if (cw <= 0 || ch <= 0 || lw <= 0 || lh <= 0) return null;
            double w = lp.En;
            double h = lp.Boy > 0 ? lp.Boy : (double)lh * (w / lw);
            double x, y;
            if (lp.Serbest)
            {
                x = lp.Bx; y = lp.By;
            }
            else
            {
                int col = lp.Sira % 3;
                int row = lp.Sira / 3;
                x = col == 0 ? lp.Bos : (col == 1 ? (cw - w) / 2.0 : cw - w - lp.Bos);
                y = row == 0 ? lp.Bos : (row == 1 ? (ch - h) / 2.0 : ch - h - lp.Bos);
            }
            return new OverlayBox
            {
                X = (int)Math.Round(x),
                Y = (int)Math.Round(y),
                W = Math.Max(8, (int)Math.Round(w)),
                H = Math.Max(8, (int)Math.Round(h)),
                Kind = "logo"
            };
        }

        private RectangleF? GetDisplayedImageRect()
        {
            if (_previewBox.Image == null || _previewBox.ClientSize.Width <= 0 || _previewBox.ClientSize.Height <= 0) return null;
            double iw = _previewBox.Image.Width, ih = _previewBox.Image.Height;
            double cw = _previewBox.ClientSize.Width, ch = _previewBox.ClientSize.Height;
            if (iw <= 0 || ih <= 0) return null;
            double r = Math.Min(cw / iw, ch / ih);
            double rw = iw * r, rh = ih * r;
            return new RectangleF((float)((cw - rw) / 2.0), (float)((ch - rh) / 2.0), (float)rw, (float)rh);
        }

        private RectangleF? CanvasToMouseRect(OverlayBox box)
        {
            if (box == null || _canvasW <= 0 || _canvasH <= 0) return null;
            RectangleF? r = GetDisplayedImageRect();
            if (!r.HasValue || r.Value.Width <= 0 || r.Value.Height <= 0) return null;
            double sx = r.Value.Width / _canvasW, sy = r.Value.Height / _canvasH;
            return new RectangleF(
                (float)(r.Value.X + box.X * sx),
                (float)(r.Value.Y + box.Y * sy),
                (float)Math.Max(12.0, box.W * sx),
                (float)Math.Max(12.0, box.H * sy));
        }

        private PointF? MouseToCanvas(Point pt)
        {
            RectangleF? r = GetDisplayedImageRect();
            if (!r.HasValue || r.Value.Width <= 0 || r.Value.Height <= 0 || _canvasW <= 0 || _canvasH <= 0) return null;
            return new PointF(
                (float)((pt.X - r.Value.X) * ((double)_canvasW / r.Value.Width)),
                (float)((pt.Y - r.Value.Y) * ((double)_canvasH / r.Value.Height)));
        }

        private FontStyle GetGdiFontStyle()
        {
            string s = Convert.ToString(_cbFontStyle.SelectedItem);
            if (s == "Normal") return FontStyle.Regular;
            if (s == "İtalik") return FontStyle.Italic;
            if (s == "Kalın İtalik") return FontStyle.Bold | FontStyle.Italic;
            return FontStyle.Bold;
        }

        private void DrawDragFrame()
        {
            if (_dragBaseBmp == null || _canvasW <= 0 || _canvasH <= 0) return;
            int zw, zh;
            try { zw = _dragBaseBmp.Width; zh = _dragBaseBmp.Height; } catch { return; }
            if (zw <= 0 || zh <= 0) return;
            double sx = (double)zw / _canvasW, sy = (double)zh / _canvasH;

            Bitmap frame = new Bitmap(zw, zh, PixelFormat.Format32bppArgb);
            try
            {
                using (Graphics g = Graphics.FromImage(frame))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.DrawImage(_dragBaseBmp, 0, 0, zw, zh);

                    if (_activeTab == 3 && _dragLogoBmp != null && _overlayBox != null)
                    {
                        using (ImageAttributes ia = new ImageAttributes())
                        {
                            ColorMatrix cm = new ColorMatrix();
                            cm.Matrix33 = (float)((double)_numLgOpacity.Value / 100.0);
                            ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                            Rectangle dst = new Rectangle(
                                (int)Math.Round(_overlayBox.X * sx),
                                (int)Math.Round(_overlayBox.Y * sy),
                                Math.Max(4, (int)Math.Round(_overlayBox.W * sx)),
                                Math.Max(4, (int)Math.Round(_overlayBox.H * sy)));
                            g.DrawImage(_dragLogoBmp, dst, 0, 0, _dragLogoBmp.Width, _dragLogoBmp.Height, GraphicsUnit.Pixel, ia);
                        }
                    }
                    else if (_activeTab == 0 && !string.IsNullOrWhiteSpace(_txtOverlay.Text) && _overlayBox != null)
                    {
                        float ptSize = (float)Math.Max(6.0, (double)_numPt.Value * sy * 0.75);
                        Font fnt;
                        string famName = Convert.ToString(_cbFont.SelectedItem);
                        FontFamily customFam;
                        try
                        {
                            if (!string.IsNullOrEmpty(famName) && _userFontMap.TryGetValue(famName, out customFam))
                                fnt = new Font(customFam, ptSize, GetGdiFontStyle());
                            else
                                fnt = new Font(famName, ptSize, GetGdiFontStyle());
                        }
                        catch { fnt = new Font("Segoe UI", ptSize, FontStyle.Bold); }
                        using (fnt)
                        {
                            float px = (float)(_overlayBox.X * sx), py = (float)(_overlayBox.Y * sy);
                            SizeF sz = g.MeasureString(_txtOverlay.Text, fnt);
                            _overlayBox.W = Math.Max(20, (int)Math.Round(sz.Width / sx));
                            _overlayBox.H = Math.Max(16, (int)Math.Round(sz.Height / sy));

                            if (_chkTextBox.Checked)
                            {
                                using (SolidBrush bg = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                                    g.FillRectangle(bg, px - 4, py - 2, sz.Width + 8, sz.Height + 4);
                            }
                            float kal = (float)((double)_numStrokeW.Value * sy);
                            if (kal > 0.2f)
                            {
                                using (SolidBrush kb = new SolidBrush(_strokeColorVal))
                                {
                                    g.DrawString(_txtOverlay.Text, fnt, kb, px - kal, py);
                                    g.DrawString(_txtOverlay.Text, fnt, kb, px + kal, py);
                                    g.DrawString(_txtOverlay.Text, fnt, kb, px, py - kal);
                                    g.DrawString(_txtOverlay.Text, fnt, kb, px, py + kal);
                                }
                            }
                            using (SolidBrush yb = new SolidBrush(_textColorVal))
                                g.DrawString(_txtOverlay.Text, fnt, yb, px, py);
                        }
                    }
                }
                Image old = _previewBox.Image;
                _previewBox.Image = frame;
                frame = null;
                if (old != null) old.Dispose();
            }
            catch { }
            finally
            {
                if (frame != null) frame.Dispose();
            }
        }

        private void LoadDragBase(string path, string secStr)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "cevirgec_dz_" + Guid.NewGuid().ToString("N") + ".png");
            try
            {
                string ext = Path.GetExtension(path);
                string err;
                if (AppTools.ImageExts.Contains(ext) && !string.IsNullOrEmpty(AppTools.Magick))
                {
                    if (_activeTab == 3)
                    {
                        ConversionEngine.RunProcessSync(AppTools.Magick, string.Format("{0} {1} -auto-orient -thumbnail \"760x580>\" {2}",
                            AppTools.MagickLimits(), AppTools.QuoteArg(path + "[0]"), AppTools.QuoteArg(AppTools.EscapeMagickOutPath(tmp))), out err);
                    }
                    else
                    {
                        string dim = string.Format("{0}x{1}", (int)_numW.Value, (int)_numH.Value);
                        string rotArg = GetMagickRotateArgs(_cbImgRotate.SelectedIndex);
                        string fltArg = GetMagickFilterArgs(_cbImgFilter.SelectedIndex);
                        string fitArg = _cbFit.SelectedIndex == 0
                            ? string.Format("-resize \"{0}^\" -gravity center -extent {0}", dim)
                            : (_cbFit.SelectedIndex == 1
                                ? string.Format("-resize {0} -background white -gravity center -extent {0}", dim)
                                : string.Format("-resize \"{0}!\"", dim));
                        ConversionEngine.RunProcessSync(AppTools.Magick, string.Format("{0} {1} -auto-orient{2} {3}{4} -thumbnail \"760x580>\" {5}",
                            AppTools.MagickLimits(), AppTools.QuoteArg(path + "[0]"), rotArg, fitArg, fltArg, AppTools.QuoteArg(AppTools.EscapeMagickOutPath(tmp))), out err);
                    }
                }
                else if (AppTools.VideoExts.Contains(ext) && !string.IsNullOrEmpty(AppTools.Ffmpeg))
                {
                    ConversionEngine.RunProcessSync(AppTools.Ffmpeg, string.Format("-nostdin -loglevel error -ss {0} -i {1} -frames:v 1 -vf \"scale='min(760,iw)':-1\" -y {2}",
                        secStr, AppTools.QuoteArg(path), AppTools.QuoteArg(tmp)), out err);
                }
                if (File.Exists(tmp))
                {
                    if (_dragBaseBmp != null) { _dragBaseBmp.Dispose(); _dragBaseBmp = null; }
                    _dragBaseBmp = AppTools.LoadBitmapNoLock(tmp);
                }
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }

        private void PreviewBox_Paint(object sender, PaintEventArgs e)
        {
            if (_showOriginal || _overlayBox == null || _previewBox.Width < 4 || _previewBox.Height < 4) return;
            RectangleF? mr = CanvasToMouseRect(_overlayBox);
            if (!mr.HasValue || mr.Value.Width < 1f || mr.Value.Height < 1f) return;
            bool active = (_dragMode != null) || _dragHover;
            if (!active && _overlayBox.Kind == "yazi") return;

            try
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color penCol = _dragMode != null ? Color.FromArgb(245, _accentColor.R, _accentColor.G, _accentColor.B) : Color.FromArgb(200, DarkUi.Cyan.R, DarkUi.Cyan.G, DarkUi.Cyan.B);
                using (Pen pen = new Pen(penCol, 2f) { DashStyle = DashStyle.Dash })
                    g.DrawRectangle(pen, mr.Value.X, mr.Value.Y, mr.Value.Width, mr.Value.Height);

                if (_overlayBox.Kind == "logo")
                {
                    using (SolidBrush handleBrush = new SolidBrush(_accentColor))
                        g.FillRectangle(handleBrush, mr.Value.Right - 9, mr.Value.Bottom - 9, 10, 10);
                }
                if (_dragMode != null)
                {
                    string tag = string.Format("X:{0}  Y:{1}", _overlayBox.X, _overlayBox.Y)
                        + (_overlayBox.Kind == "logo" ? string.Format("  ({0}×{1} px)", _overlayBox.W, _overlayBox.H) : "");
                    using (Font ef = new Font("Segoe UI Semibold", 8.5f))
                    using (SolidBrush bb = new SolidBrush(Color.FromArgb(215, 14, 18, 30)))
                    {
                        SizeF sz = g.MeasureString(tag, ef);
                        float bx = Math.Max(4f, Math.Min(_previewBox.Width - sz.Width - 10f, mr.Value.X));
                        float by = Math.Max(4f, Math.Min(_previewBox.Height - sz.Height - 4f, mr.Value.Y - sz.Height - 6f));
                        g.FillRectangle(bb, bx, by, sz.Width + 8, sz.Height + 2);
                        g.DrawString(tag, ef, Brushes.WhiteSmoke, bx + 4, by + 1);
                    }
                }
            }
            catch { }
        }

        private void PreviewBox_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || _showOriginal || _overlayBox == null) return;
            string k = SelectedFile();
            if (string.IsNullOrEmpty(k) || !File.Exists(k)) return;
            bool logoActive = (_activeTab == 3 && !string.IsNullOrEmpty(_txtLogoPath.Text) && File.Exists(_txtLogoPath.Text));
            bool textActive = (_activeTab == 0 && AppTools.ImageExts.Contains(Path.GetExtension(k)) && !string.IsNullOrWhiteSpace(_txtOverlay.Text));
            if (!logoActive && !textActive) return;

            StopVideoPlay();
            RectangleF? mr = CanvasToMouseRect(_overlayBox);
            PointF? pt = MouseToCanvas(e.Location);
            if (!mr.HasValue || !pt.HasValue) return;

            bool onHandle = (_overlayBox.Kind == "logo" && e.X >= mr.Value.Right - 14 && e.X <= mr.Value.Right + 6 && e.Y >= mr.Value.Bottom - 14 && e.Y <= mr.Value.Bottom + 6);
            _dragMode = onHandle ? "boyut" : "tasi";
            _dragAspect = (double)_overlayBox.H / Math.Max(1, _overlayBox.W);

            if (!onHandle)
            {
                if (mr.Value.Contains(e.X, e.Y))
                {
                    _dragOffX = pt.Value.X - _overlayBox.X;
                    _dragOffY = pt.Value.Y - _overlayBox.Y;
                }
                else
                {
                    _dragOffX = _overlayBox.W / 2.0;
                    _dragOffY = _overlayBox.H / 2.0;
                    _overlayBox.X = Math.Max(0, Math.Min(_canvasW - _overlayBox.W, (int)Math.Round(pt.Value.X - _dragOffX)));
                    _overlayBox.Y = Math.Max(0, Math.Min(_canvasH - _overlayBox.H, (int)Math.Round(pt.Value.Y - _dragOffY)));
                }
            }

            string secStr = _scrubSec.HasValue ? _scrubSec.Value.ToString(CultureInfo.InvariantCulture) : "0.3";
            LoadDragBase(k, secStr);
            if (logoActive)
            {
                if (_dragLogoBmp == null || _dragLogoPath != _txtLogoPath.Text)
                {
                    if (_dragLogoBmp != null) _dragLogoBmp.Dispose();
                    _dragLogoBmp = AppTools.LoadBitmapNoLock(_txtLogoPath.Text);
                    _dragLogoPath = _txtLogoPath.Text;
                }
            }
            DrawDragFrame();
            _previewBox.Invalidate();
        }

        private void PreviewBox_MouseMove(object sender, MouseEventArgs e)
        {
            if (_dragMode != null && _overlayBox != null)
            {
                PointF? pt = MouseToCanvas(e.Location);
                if (!pt.HasValue) return;
                if (_dragMode == "boyut")
                {
                    int newW = Math.Max(16, Math.Min(_canvasW - _overlayBox.X, (int)Math.Round(pt.Value.X - _overlayBox.X)));
                    int newH = Math.Max(16, (int)Math.Round(newW * _dragAspect));
                    _overlayBox.W = newW; _overlayBox.H = newH;
                    _programmaticChange = true;
                    _numLgW.Value = Math.Max(_numLgW.Minimum, Math.Min(_numLgW.Maximum, newW));
                    _numLgH.Value = 0;
                    _programmaticChange = false;
                }
                else
                {
                    int maxX = Math.Max(0, _canvasW - _overlayBox.W);
                    int maxY = Math.Max(0, _canvasH - _overlayBox.H);
                    _overlayBox.X = Math.Max(0, Math.Min(maxX, (int)Math.Round(pt.Value.X - _dragOffX)));
                    _overlayBox.Y = Math.Max(0, Math.Min(maxY, (int)Math.Round(pt.Value.Y - _dragOffY)));
                }
                DrawDragFrame();
                _previewBox.Invalidate();
                return;
            }

            if (!_showOriginal && _overlayBox != null)
            {
                RectangleF? mr = CanvasToMouseRect(_overlayBox);
                if (mr.HasValue)
                {
                    if (_overlayBox.Kind == "logo" && e.X >= mr.Value.Right - 14 && e.X <= mr.Value.Right + 6 && e.Y >= mr.Value.Bottom - 14 && e.Y <= mr.Value.Bottom + 6)
                    {
                        _previewBox.Cursor = Cursors.SizeNWSE; _dragHover = true; _previewBox.Invalidate(); return;
                    }
                    if (mr.Value.Contains(e.X, e.Y))
                    {
                        _previewBox.Cursor = Cursors.SizeAll; _dragHover = true; _previewBox.Invalidate(); return;
                    }
                }
            }
            if (_dragHover) { _dragHover = false; _previewBox.Invalidate(); }
            _previewBox.Cursor = Cursors.Default;
        }

        private void PreviewBox_MouseUp(object sender, MouseEventArgs e)
        {
            if (_dragMode == null) return;
            string mode = _dragMode;
            _dragMode = null;
            if (_overlayBox != null)
            {
                _programmaticChange = true;
                if (_overlayBox.Kind == "logo")
                {
                    _numLgX.Value = Math.Max(_numLgX.Minimum, Math.Min(_numLgX.Maximum, _overlayBox.X));
                    _numLgY.Value = Math.Max(_numLgY.Minimum, Math.Min(_numLgY.Maximum, _overlayBox.Y));
                    _cbLgPos.SelectedIndex = 9;
                    _lblStatus.Text = string.Format("Logo taşındı: X={0} px, Y={1} px", _numLgX.Value, _numLgY.Value)
                        + (mode == "boyut" ? string.Format(" • Genişlik={0} px", _numLgW.Value) : "");
                }
                else if (_overlayBox.Kind == "yazi")
                {
                    _numTextX.Value = Math.Max(_numTextX.Minimum, Math.Min(_numTextX.Maximum, _overlayBox.X));
                    _numTextY.Value = Math.Max(_numTextY.Minimum, Math.Min(_numTextY.Maximum, _overlayBox.Y));
                    _cbTextPos.SelectedIndex = 3;
                    _lblStatus.Text = string.Format("Yazı taşındı: X={0} px, Y={1} px", _numTextX.Value, _numTextY.Value);
                }
                _programmaticChange = false;
            }
            RefreshPreview(false);
        }

        public void StopVideoPlay()
        {
            _playing = false;
            if (_playTimer != null) _playTimer.Stop();
            if (_btnPlayInner != null) _btnPlayInner.Text = "▶ Oynat";
        }

        private void PlayTimer_Tick(object sender, EventArgs e)
        {
            if (!_playing || _dragMode != null || _previewRunning) return;
            string k = SelectedFile();
            if (string.IsNullOrEmpty(k) || !File.Exists(k) || !AppTools.VideoExts.Contains(Path.GetExtension(k)))
            {
                StopVideoPlay();
                return;
            }
            VideoMeta vm = GetVideoMetaCachedOnly(k);
            if (vm == null || vm.Duration <= 0) { RefreshPreview(true); return; }
            double next = (_scrubSec.HasValue ? _scrubSec.Value : 0.0) + 0.35;
            if (next >= vm.Duration) next = 0.0;
            _scrubSec = next;
            RefreshPreview(true);
        }

        private void ClearPreview(string msg)
        {
            StopVideoPlay();
            Image old = _previewBox.Image;
            _previewBox.Image = null;
            if (old != null) old.Dispose();
            _overlayBox = null;
            _canvasW = 0; _canvasH = 0;
            if (_dragBaseBmp != null) { _dragBaseBmp.Dispose(); _dragBaseBmp = null; }
            _timePanel.Visible = false;
            try { if (!string.IsNullOrEmpty(_previewTempPath) && File.Exists(_previewTempPath)) File.Delete(_previewTempPath); } catch { }
            _previewTempPath = null;
            _lblPreviewInfo.Text = string.IsNullOrEmpty(msg) ? "Bir dosya seçin. Logo ve yazıyı ön izlemede fareyle sürükleyebilirsiniz." : msg;
        }

        private void SchedulePreview()
        {
            if (_programmaticChange || _previewTimer == null) return;
            _previewTimer.Stop();
            _previewTimer.Start();
        }

        private PreviewSnapshot CapturePreviewSnapshot(bool fastMode)
        {
            return new PreviewSnapshot
            {
                FilePath = SelectedFile(),
                TabIndex = _activeTab,
                ShowOriginal = _showOriginal,
                FastMode = fastMode,
                ScrubSec = _scrubSec,
                VStartText = _txtVStart.Text,
                LogoPath = _txtLogoPath.Text,
                Logo = GetLogoParams(),
                LogoPosLabel = Convert.ToString(_cbLgPos.SelectedItem),
                LogoOpacity = (int)_numLgOpacity.Value,
                TargetW = (int)_numW.Value,
                TargetH = (int)_numH.Value,
                FitIndex = _cbFit.SelectedIndex,
                FitLabel = Convert.ToString(_cbFit.SelectedItem),
                ImgFormat = Convert.ToString(_cbImgFormat.SelectedItem),
                RotateIndex = _cbImgRotate.SelectedIndex,
                RotateLabel = Convert.ToString(_cbImgRotate.SelectedItem),
                FilterIndex = _cbImgFilter.SelectedIndex,
                FilterLabel = Convert.ToString(_cbImgFilter.SelectedItem),
                OverlayText = _txtOverlay.Text,
                FontFamilyName = Convert.ToString(_cbFont.SelectedItem),
                FontStyleName = Convert.ToString(_cbFontStyle.SelectedItem),
                PointSize = (int)_numPt.Value,
                TextPosIndex = _cbTextPos.SelectedIndex,
                TextX = (int)_numTextX.Value,
                TextY = (int)_numTextY.Value,
                TextColor = _textColorVal,
                StrokeColor = _strokeColorVal,
                StrokeW = (int)_numStrokeW.Value,
                TextBoxChecked = _chkTextBox.Checked,
                VideoOpIndex = _cbVideoOp.SelectedIndex,
                VideoOpLabel = Convert.ToString(_cbVideoOp.SelectedItem),
                AudioOpLabel = Convert.ToString(_cbAudioOp.SelectedItem),
                CustomMp4CoverPath = CustomMp4CoverPath
            };
        }

        private void RefreshPreview(bool fastMode)
        {
            if (_previewBox == null || IsDisposed) return;
            PreviewSnapshot snap = CapturePreviewSnapshot(fastMode);
            int gen = Interlocked.Increment(ref _previewGen);
            _previewRunning = true;

            Task.Run(delegate
            {
                PreviewResult res = BuildPreviewOnWorker(snap, gen);
                try
                {
                    if (IsDisposed)
                    {
                        DisposePreviewResult(res);
                        return;
                    }
                    BeginInvoke(new Action(delegate
                    {
                        if (gen == _previewGen) _previewRunning = false;
                        if (IsDisposed || gen != _previewGen)
                        {
                            DisposePreviewResult(res);
                            return;
                        }
                        if (res.ClearAll)
                        {
                            ClearPreview(null);
                            return;
                        }
                        _overlayBox = res.Overlay;
                        _canvasW = res.CanvasW;
                        _canvasH = res.CanvasH;
                        _timePanel.Visible = res.ShowTimePanel;
                        if (res.ShowTimePanel)
                        {
                            _scrubLock = true;
                            _timeTrack.Value = Math.Max(0, Math.Min(1000, res.TrackValue));
                            _lblTime.Text = res.TimeLabel ?? "00:00 / 00:00";
                            _scrubLock = false;
                        }
                        if (res.Image != null)
                        {
                            Image old = _previewBox.Image;
                            _previewBox.Image = res.Image;
                            if (old != null) old.Dispose();
                            try { if (!string.IsNullOrEmpty(_previewTempPath) && File.Exists(_previewTempPath)) File.Delete(_previewTempPath); } catch { }
                            _previewTempPath = res.TempPath;
                        }
                        _lblPreviewInfo.Text = !string.IsNullOrEmpty(res.Info) ? res.Info : "Ön izleme oluşturulamadı.";
                    }));
                }
                catch
                {
                    if (gen == _previewGen) _previewRunning = false;
                    DisposePreviewResult(res);
                }
            });
        }

        private static void DisposePreviewResult(PreviewResult res)
        {
            if (res == null) return;
            try { if (res.Image != null) res.Image.Dispose(); } catch { }
            try { if (!string.IsNullOrEmpty(res.TempPath) && File.Exists(res.TempPath)) File.Delete(res.TempPath); } catch { }
        }

        private PreviewResult BuildPreviewOnWorker(PreviewSnapshot snap, int gen)
        {
            PreviewResult res = new PreviewResult();
            string k = snap.FilePath;
            string tmp = Path.Combine(Path.GetTempPath(), "cevirgec_oniz_" + Guid.NewGuid().ToString("N") + ".png");
            string tmpCover = null;
            int maxDim = AppSettings.LowRamModeEnabled
                ? (snap.FastMode ? 360 : 480)
                : (snap.FastMode ? 540 : 760);

            try
            {
                string err;
                if (string.IsNullOrEmpty(k) || !File.Exists(k))
                {
                    if (snap.TabIndex == 3 && !string.IsNullOrEmpty(snap.LogoPath) && File.Exists(snap.LogoPath) && !string.IsNullOrEmpty(AppTools.Magick))
                    {
                        Size lgDims = GetImageDims(snap.LogoPath);
                        ConversionEngine.RunProcessSync(AppTools.Magick,
                            string.Format("{0} -size 640x480 pattern:checkerboard -modulate 35,100,100 ( {1} -auto-orient -resize \"560x420>\" ) -gravity center -composite {2}",
                                AppTools.MagickLimits(), AppTools.QuoteArg(snap.LogoPath + "[0]"), AppTools.QuoteArg(AppTools.EscapeMagickOutPath(tmp))), out err);
                        res.Info = string.Format("Logo ön izleme: {0} ({1}×{2} px)\r\nListeye fotoğraf veya video eklediğinizde fareyle sürükleyerek yerleştirebilirsiniz.",
                            Path.GetFileName(snap.LogoPath), lgDims.Width, lgDims.Height);
                    }
                    else
                    {
                        res.ClearAll = true;
                        return res;
                    }
                }
                else
                {
                    string ext = Path.GetExtension(k).ToLowerInvariant();
                    string fileName = Path.GetFileName(k);
                    string origTag = snap.ShowOriginal ? "[ORİJİNAL] " : "";
                    bool logoPresent = (snap.TabIndex == 3 && !string.IsNullOrEmpty(snap.LogoPath) && File.Exists(snap.LogoPath));

                    if (AppTools.ImageExts.Contains(ext) && !string.IsNullOrEmpty(AppTools.Magick))
                    {
                        Size srcDim = GetImageDims(k);
                        if (gen != _previewGen) return res;

                        if (snap.ShowOriginal)
                        {
                            res.CanvasW = srcDim.Width; res.CanvasH = srcDim.Height;
                            ConversionEngine.RunProcessSync(AppTools.Magick, string.Format("{0} {1} -auto-orient -thumbnail \"{2}x580>\" {3}",
                                AppTools.MagickLimits(), AppTools.QuoteArg(k + "[0]"), maxDim, AppTools.QuoteArg(AppTools.EscapeMagickOutPath(tmp))), out err);
                            res.Info = string.Format("{0}{1}\r\nOrijinal: {2}×{3} px", origTag, fileName, srcDim.Width, srcDim.Height);
                        }
                        else if (snap.TabIndex == 3)
                        {
                            res.CanvasW = srcDim.Width; res.CanvasH = srcDim.Height;
                            if (logoPresent)
                            {
                                LogoParams lp = snap.Logo;
                                Size lgDim = GetImageDims(snap.LogoPath);
                                res.Overlay = ComputeLogoBox(srcDim.Width, srcDim.Height, lgDim.Width, lgDim.Height, lp);
                                ConversionEngine.RunProcessSync(AppTools.Magick,
                                    string.Format("{0} {1} -auto-orient ( {2} -auto-orient -resize {3} -alpha set -channel A -evaluate multiply {4} +channel ) -gravity {5} -geometry +{6}+{7} -composite -thumbnail \"{8}x580>\" {9}",
                                        AppTools.MagickLimits(), AppTools.QuoteArg(k + "[0]"), AppTools.QuoteArg(snap.LogoPath + "[0]"), AppTools.QuoteArg(lp.OlcuIm),
                                        lp.SaydamStr, lp.Yon, lp.Bx, lp.By, maxDim, AppTools.QuoteArg(AppTools.EscapeMagickOutPath(tmp))), out err);
                                string boyAd = lp.Boy > 0 ? string.Format("{0}×{1}", lp.En, lp.Boy) : string.Format("{0} px genişlik", lp.En);
                                res.Info = string.Format("Logo: {0} ({1}×{2} px) • Fareyle taşı / köşeden boyutlandır\r\n{3} • {4} • Görünürlük: %{5}",
                                    fileName, srcDim.Width, srcDim.Height, boyAd, snap.LogoPosLabel, snap.LogoOpacity);
                            }
                            else
                            {
                                ConversionEngine.RunProcessSync(AppTools.Magick, string.Format("{0} {1} -auto-orient -thumbnail \"{2}x580>\" {3}",
                                    AppTools.MagickLimits(), AppTools.QuoteArg(k + "[0]"), maxDim, AppTools.QuoteArg(AppTools.EscapeMagickOutPath(tmp))), out err);
                                res.Info = string.Format("{0} ({1}×{2} px)\r\nLogo seçtiğinizde fareyle istediğiniz yere yerleştirebilirsiniz.", fileName, srcDim.Width, srcDim.Height);
                            }
                        }
                        else
                        {
                            int tw = snap.TargetW, th = snap.TargetH;
                            res.CanvasW = tw; res.CanvasH = th;
                            string dim = string.Format("{0}x{1}", tw, th);
                            StringBuilder sb = new StringBuilder();
                            sb.Append(AppTools.MagickLimits()).Append(" ");
                            sb.Append(AppTools.QuoteArg(k + "[0]")).Append(" -auto-orient");
                            sb.Append(GetMagickRotateArgs(snap.RotateIndex)).Append(" ");
                            if (snap.FitIndex == 0) sb.AppendFormat("-resize \"{0}^\" -gravity center -extent {0}", dim);
                            else if (snap.FitIndex == 1) sb.AppendFormat("-resize {0} -background white -gravity center -extent {0}", dim);
                            else sb.AppendFormat("-resize \"{0}!\"", dim);
                            sb.Append(GetMagickFilterArgs(snap.FilterIndex));

                            string cleanTxt = SanitizeMagickAnnotateText(snap.OverlayText);
                            if (!string.IsNullOrWhiteSpace(cleanTxt))
                            {
                                string fontPath = ResolveFontFile(snap.FontFamilyName, snap.FontStyleName);
                                int pt = snap.PointSize;
                                string yHex = AppTools.ColorToHex(snap.TextColor);
                                string kHex = AppTools.ColorToHex(snap.StrokeColor);
                                int kW = snap.StrokeW;
                                string grav, geom;
                                int tx, ty;
                                if (snap.TextPosIndex == 3)
                                {
                                    grav = "northwest"; tx = snap.TextX; ty = snap.TextY;
                                    geom = string.Format("+{0}+{1}", tx, ty);
                                }
                                else
                                {
                                    string[] gArr = new string[] { "north", "center", "south" };
                                    int safePos = Math.Max(0, Math.Min(2, snap.TextPosIndex));
                                    grav = gArr[safePos];
                                    geom = "+0+40";
                                    tx = (int)(tw * 0.25);
                                    ty = safePos == 0 ? 40 : (safePos == 1 ? (th / 2 - pt / 2) : Math.Max(10, th - pt - 50));
                                }
                                int estW = Math.Min(tw, Math.Max(80, (int)(cleanTxt.Length * pt * 0.62)));
                                int estH = Math.Max(24, (int)(pt * 1.35));
                                res.Overlay = new OverlayBox { X = tx, Y = ty, W = estW, H = estH, Kind = "yazi" };

                                sb.AppendFormat(" -gravity {0} -font {1} -pointsize {2}", grav, AppTools.QuoteArg(fontPath), pt);
                                if (snap.TextBoxChecked) sb.Append(" -undercolor \"#00000099\"");
                                if (kW > 0)
                                    sb.AppendFormat(" -fill \"{0}\" -stroke \"{1}\" -strokewidth {2} -annotate {3} {4} -undercolor none -stroke none -annotate {3} {4}",
                                        yHex, kHex, kW, geom, AppTools.QuoteArg(cleanTxt));
                                else
                                    sb.AppendFormat(" -fill \"{0}\" -stroke none -annotate {1} {2}", yHex, geom, AppTools.QuoteArg(cleanTxt));
                            }

                            sb.AppendFormat(" -thumbnail \"{0}x580>\" {1}", maxDim, AppTools.QuoteArg(AppTools.EscapeMagickOutPath(tmp)));
                            ConversionEngine.RunProcessSync(AppTools.Magick, sb.ToString(), out err);
                            string extra = "";
                            if (snap.FilterIndex > 0) extra += " • " + snap.FilterLabel;
                            if (snap.RotateIndex > 0) extra += " • " + snap.RotateLabel;
                            if (!string.IsNullOrWhiteSpace(cleanTxt)) extra += string.Format(" • Yazı: {0} {1} {2}pt", snap.FontFamilyName, snap.FontStyleName, snap.PointSize);
                            res.Info = string.Format("{0} ({1}×{2} → {3} px • {4})\r\n{5}{6}",
                                fileName, srcDim.Width, srcDim.Height, dim, (snap.ImgFormat ?? "jpg").ToUpperInvariant(), snap.FitLabel, extra);
                        }
                    }
                    else if (AppTools.VideoExts.Contains(ext) && !string.IsNullOrEmpty(AppTools.Ffmpeg))
                    {
                        VideoMeta vm = GetVideoMeta(k);
                        if (gen != _previewGen) return res;
                        res.ShowTimePanel = true;
                        double dur = vm.Duration > 0 ? vm.Duration : 1.0;
                        double cur;
                        if (snap.ScrubSec.HasValue) cur = snap.ScrubSec.Value;
                        else
                        {
                            double bSec = 0.0;
                            try
                            {
                                string bs = ParseTimeSeconds(snap.VStartText);
                                if (!string.IsNullOrEmpty(bs)) bSec = double.Parse(bs, CultureInfo.InvariantCulture);
                            }
                            catch { }
                            cur = (bSec > 0 && bSec < dur) ? bSec : Math.Min(1.0, dur * 0.1);
                        }
                        if (cur >= dur) cur = Math.Max(0.0, dur - 0.1);
                        res.TrackValue = Math.Max(0, Math.Min(1000, (int)Math.Round(cur / dur * 1000.0)));
                        res.TimeLabel = string.Format("{0} / {1}", AppTools.FormatTimestamp(cur), AppTools.FormatTimestamp(vm.Duration));
                        string curStr = cur.ToString(CultureInfo.InvariantCulture);
                        res.CanvasW = vm.Width; res.CanvasH = vm.Height;

                        if (snap.ShowOriginal)
                        {
                            ConversionEngine.RunProcessSync(AppTools.Ffmpeg, string.Format("-nostdin -loglevel error -ss {0} -i {1} -frames:v 1 -vf \"scale='min({2},iw)':-1\" -y {3}",
                                curStr, AppTools.QuoteArg(k), maxDim, AppTools.QuoteArg(tmp)), out err);
                            res.Info = string.Format("{0}{1}\r\n{2}×{3} px • {4} • Kare: {5}", origTag, fileName, vm.Width, vm.Height, AppTools.FormatTimestamp(vm.Duration), AppTools.FormatTimestamp(cur));
                        }
                        else if (snap.TabIndex == 3 && logoPresent)
                        {
                            LogoParams lp = snap.Logo;
                            Size lgDim = GetImageDims(snap.LogoPath);
                            res.Overlay = ComputeLogoBox(vm.Width, vm.Height, lgDim.Width, lgDim.Height, lp);
                            string fg = string.Format("[1:v]scale={0}:{1},format=rgba,colorchannelmixer=aa={2}[l];[0:v][l]overlay=x={3}:y={4},scale='min({5},iw)':-1[v]",
                                lp.En, lp.HFf, lp.SaydamStr, lp.XFf, lp.YFf, maxDim);
                            ConversionEngine.RunProcessSync(AppTools.Ffmpeg, string.Format("-nostdin -loglevel error -ss {0} -i {1} -i {2} -filter_complex {3} -map \"[v]\" -frames:v 1 -y {4}",
                                curStr, AppTools.QuoteArg(k), AppTools.QuoteArg(snap.LogoPath), AppTools.QuoteArg(fg), AppTools.QuoteArg(tmp)), out err);
                            string boyAd = lp.Boy > 0 ? string.Format("{0}×{1}", lp.En, lp.Boy) : string.Format("{0} px genişlik", lp.En);
                            res.Info = string.Format("Video + Logo: {0} ({1}×{2} • Kare: {3})\r\n{4} • {5} • Görünürlük: %{6} • Fareyle taşı / köşeden boyutlandır",
                                fileName, vm.Width, vm.Height, AppTools.FormatTimestamp(cur), boyAd, snap.LogoPosLabel, snap.LogoOpacity);
                        }
                        else
                        {
                            string vf = string.Format("scale='min({0},iw)':-1", maxDim);
                            string opName = snap.TabIndex == 3 ? "Logo seçildiğinde bu karenin üstünde görünür." : snap.VideoOpLabel;
                            if (snap.TabIndex == 1)
                            {
                                switch (snap.VideoOpIndex)
                                {
                                    case 3: vf = "crop='min(iw,ih*9/16)':'min(ih,iw*16/9)',scale=360:640"; break;
                                    case 4: vf = "crop='min(iw,ih)':'min(iw,ih)',scale=480:480"; break;
                                    case 5: vf = "crop='min(iw,ih*16/9)':'min(ih,iw*9/16)',scale=640:360"; break;
                                    case 6: vf = string.Format("transpose=1,scale='min({0},iw)':-1", maxDim); break;
                                }
                            }
                            ConversionEngine.RunProcessSync(AppTools.Ffmpeg, string.Format("-nostdin -loglevel error -ss {0} -i {1} -frames:v 1 -vf \"{2}\" -y {3}",
                                curStr, AppTools.QuoteArg(k), vf, AppTools.QuoteArg(tmp)), out err);
                            res.Info = string.Format("{0} ({1}×{2} • {3} • Ses: {4})\r\nİşlem: {5} • Kare: {6}",
                                fileName, vm.Width, vm.Height, AppTools.FormatTimestamp(vm.Duration), vm.HasAudio ? "var" : "yok", opName, AppTools.FormatTimestamp(cur));
                        }
                    }
                    else if (AppTools.MediaExts.Contains(ext))
                    {
                        VideoMeta vm = GetVideoMeta(k);
                        tmpCover = Path.Combine(Path.GetTempPath(), "cevirgec_ac_" + Guid.NewGuid().ToString("N") + ".png");
                        CoverInfo ci = ConversionEngine.PrepareMp3Cover(k, tmpCover, snap.CustomMp4CoverPath);
                        string coverSrc = ci != null ? ci.SourceName : "Koyu zemin";
                        if (ci != null && File.Exists(ci.Path) && !string.IsNullOrEmpty(AppTools.Magick))
                        {
                            ConversionEngine.RunProcessSync(AppTools.Magick,
                                string.Format("{0} {1} -auto-orient -resize \"640x360\" -background \"#0e121e\" -gravity center -extent 640x360 {2}",
                                    AppTools.MagickLimits(), AppTools.QuoteArg(ci.Path + "[0]"), AppTools.QuoteArg(AppTools.EscapeMagickOutPath(tmp))), out err);
                        }
                        res.Info = string.Format("{0} • Süre: {1}\r\nMP3 → MP4 kapağı: {2} • Ses işlemi: {3}",
                            fileName, AppTools.FormatTimestamp(vm.Duration), coverSrc, snap.AudioOpLabel);
                    }
                }

                if (gen == _previewGen && File.Exists(tmp))
                {
                    res.Image = AppTools.LoadBitmapNoLock(tmp);
                    res.TempPath = tmp;
                    tmp = null;
                }
            }
            catch (Exception ex)
            {
                res.Info = "Ön izleme oluşturulamadı: " + ex.Message;
            }
            finally
            {
                try { if (tmp != null && File.Exists(tmp)) File.Delete(tmp); } catch { }
                try { if (tmpCover != null && File.Exists(tmpCover)) File.Delete(tmpCover); } catch { }
            }
            return res;
        }

        private static string SanitizeMagickAnnotateText(string raw)
        {
            string s = (raw ?? "").Replace("\r", " ").Replace("\n", " ").Replace("\0", "");
            s = s.Replace("\"", "'").Replace("\\", "/").Replace("%", "%%").Trim();
            // ImageMagick @dosya okuma ozelligine karsi tam koruma (bosluk + @ dahil)
            while (s.StartsWith("@")) s = s.Substring(1).TrimStart();
            if (s.Length > 500) s = s.Substring(0, 500);
            return s;
        }

        private static string ParseTimeSeconds(string txt)
        {
            string t = (txt ?? "").Trim().Replace(",", ".");
            if (t.Length == 0) return "";
            if (!Regex.IsMatch(t, @"^(\d+:){0,2}\d+(\.\d+)?$"))
                throw new Exception("Süre anlaşılamadı: " + txt);
            double total = 0.0;
            foreach (string part in t.Split(':'))
                total = total * 60.0 + double.Parse(part, CultureInfo.InvariantCulture);
            return total.ToString(CultureInfo.InvariantCulture);
        }

        private void EnqueueJob(string prog, string args, string src, string suffix, string outExt)
        {
            _jobs.Enqueue(new StudioJob { Program = prog, Arguments = args, SourcePath = src, Suffix = suffix, OutExt = outExt });
        }

        private void PrepareJobs()
        {
            List<string> files = new List<string>();
            foreach (object o in _fileList.Items) files.Add(o.ToString());
            if (_activeTab == 4)
                throw new Exception("Önce yapay zekâdan ayar alın veya Resim, Video, Ses, Logo sekmelerinden birini seçin.");
            if (files.Count == 0) throw new Exception("Önce dosya seçin.");

            string ffThreads = NativeMethods.IsLowRamSystem() ? " -threads 2" : "";

            if (_activeTab == 3)
            {
                string logoPath = _txtLogoPath.Text;
                if (string.IsNullOrEmpty(logoPath) || !File.Exists(logoPath)) throw new Exception("Önce logo dosyasını seçin.");
                LogoParams lp = GetLogoParams();
                foreach (string k in files)
                {
                    string ext = Path.GetExtension(k).ToLowerInvariant();
                    if (AppTools.ImageExts.Contains(ext))
                    {
                        string uz = (ext == ".png" || ext == ".webp") ? ext.TrimStart('.') : "jpg";
                        string a = string.Format("{0} {1} -auto-orient ( {2} -auto-orient -resize {3} -alpha set -channel A -evaluate multiply {4} +channel ) -gravity {5} -geometry +{6}+{7} -composite",
                            AppTools.MagickLimits(), AppTools.QuoteArg(k + "[0]"), AppTools.QuoteArg(logoPath + "[0]"), AppTools.QuoteArg(lp.OlcuIm), lp.SaydamStr, lp.Yon, lp.Bx, lp.By);
                        if (uz == "jpg") a += " -background white -flatten -quality 92";
                        EnqueueJob(AppTools.Magick, a + " \"{CIKTI}\"", k, "logolu", uz);
                    }
                    else if (AppTools.VideoExts.Contains(ext))
                    {
                        if (string.IsNullOrEmpty(AppTools.Ffmpeg)) throw new Exception("FFmpeg kurulu değil.");
                        string filt = string.Format("[1:v]scale={0}:{1},format=rgba,colorchannelmixer=aa={2}[l];[0:v][l]overlay=x={3}:y={4},scale=trunc(iw/2)*2:trunc(ih/2)*2[v]",
                            lp.En, lp.HFf, lp.SaydamStr, lp.XFf, lp.YFf);
                        string a = string.Format("-nostdin -loglevel error{0} -i {1} -i {2} -filter_complex {3} -map \"[v]\" -map 0:a? -c:v libx264 -pix_fmt yuv420p -crf 23 -c:a aac \"{{CIKTI}}\"",
                            ffThreads, AppTools.QuoteArg(k), AppTools.QuoteArg(logoPath), AppTools.QuoteArg(filt));
                        EnqueueJob(AppTools.Ffmpeg, a, k, "logolu", "mp4");
                    }
                }
                if (_jobs.Count == 0) throw new Exception("Listede fotoğraf veya video yok.");
                return;
            }

            if (_activeTab == 0)
            {
                string dim = string.Format("{0}x{1}", (int)_numW.Value, (int)_numH.Value);
                string uz = Convert.ToString(_cbImgFormat.SelectedItem);
                string rotArg = GetMagickRotateArgs(_cbImgRotate.SelectedIndex);
                string fltArg = GetMagickFilterArgs(_cbImgFilter.SelectedIndex);
                string cleanTxt = SanitizeMagickAnnotateText(_txtOverlay.Text);
                foreach (string k in files)
                {
                    if (!AppTools.ImageExts.Contains(Path.GetExtension(k))) continue;
                    StringBuilder sb = new StringBuilder();
                    sb.Append(AppTools.MagickLimits()).Append(" ");
                    sb.Append(AppTools.QuoteArg(k + "[0]")).Append(" -auto-orient").Append(rotArg).Append(" ");
                    if (_cbFit.SelectedIndex == 0) sb.AppendFormat("-resize \"{0}^\" -gravity center -extent {0}", dim);
                    else if (_cbFit.SelectedIndex == 1) sb.AppendFormat("-resize {0} -background white -gravity center -extent {0}", dim);
                    else sb.AppendFormat("-resize \"{0}!\"", dim);
                    sb.Append(fltArg);

                    if (!string.IsNullOrWhiteSpace(cleanTxt))
                    {
                        string font = ResolveFontFile(Convert.ToString(_cbFont.SelectedItem), Convert.ToString(_cbFontStyle.SelectedItem));
                        int pt = (int)_numPt.Value;
                        string yHex = AppTools.ColorToHex(_textColorVal);
                        string kHex = AppTools.ColorToHex(_strokeColorVal);
                        int kW = (int)_numStrokeW.Value;
                        string grav = _cbTextPos.SelectedIndex == 3 ? "northwest" : (new string[] { "north", "center", "south" })[Math.Max(0, Math.Min(2, _cbTextPos.SelectedIndex))];
                        string geom = _cbTextPos.SelectedIndex == 3 ? string.Format("+{0}+{1}", (int)_numTextX.Value, (int)_numTextY.Value) : "+0+40";
                        sb.AppendFormat(" -gravity {0} -font {1} -pointsize {2}", grav, AppTools.QuoteArg(font), pt);
                        if (_chkTextBox.Checked) sb.Append(" -undercolor \"#00000099\"");
                        if (kW > 0)
                            sb.AppendFormat(" -fill \"{0}\" -stroke \"{1}\" -strokewidth {2} -annotate {3} {4} -undercolor none -stroke none -annotate {3} {4}",
                                yHex, kHex, kW, geom, AppTools.QuoteArg(cleanTxt));
                        else
                            sb.AppendFormat(" -fill \"{0}\" -stroke none -annotate {1} {2}", yHex, geom, AppTools.QuoteArg(cleanTxt));
                    }
                    if (uz == "jpg") sb.Append(" -background white -flatten -quality 92");
                    EnqueueJob(AppTools.Magick, sb.ToString() + " \"{CIKTI}\"", k, dim, uz);
                }
            }
            else
            {
                if (string.IsNullOrEmpty(AppTools.Ffmpeg)) throw new Exception("FFmpeg kurulu değil.");
                string bas = "-nostdin -loglevel error" + ffThreads;
                const string cift = "scale=trunc(iw/2)*2:trunc(ih/2)*2";
                const string kod = "-c:v libx264 -pix_fmt yuv420p -crf 23 -c:a aac";
                bool isVid = (_activeTab == 1);
                string b = ParseTimeSeconds(isVid ? _txtVStart.Text : _txtAStart.Text);
                string s = ParseTimeSeconds(isVid ? _txtVEnd.Text : _txtAEnd.Text);
                if (!string.IsNullOrEmpty(b) && !string.IsNullOrEmpty(s) &&
                    double.Parse(s, CultureInfo.InvariantCulture) <= double.Parse(b, CultureInfo.InvariantCulture))
                    throw new Exception("Bitiş, başlangıçtan büyük olmalı.");
                string range = (!string.IsNullOrEmpty(b) ? " -ss " + b : "") + (!string.IsNullOrEmpty(s) ? " -to " + s : "");

                if (isVid && _cbVideoOp.SelectedIndex == 11)
                {
                    List<string> vids = new List<string>();
                    foreach (string k in files) if (AppTools.VideoExts.Contains(Path.GetExtension(k))) vids.Add(k);
                    if (vids.Count < 2) throw new Exception("Birleştirmek için en az iki video seçin.");
                    StringBuilder inputs = new StringBuilder();
                    StringBuilder filt = new StringBuilder();
                    StringBuilder order = new StringBuilder();
                    for (int idx = 0; idx < vids.Count; idx++)
                    {
                        VideoMeta vm = GetVideoMeta(vids[idx]);
                        inputs.Append(" -i ").Append(AppTools.QuoteArg(vids[idx]));
                        filt.AppendFormat("[{0}:v]scale=1280:720:force_original_aspect_ratio=decrease,pad=1280:720:(ow-iw)/2:(oh-ih)/2,setsar=1,fps=30,format=yuv420p[v{0}];", idx);
                        if (vm.HasAudio) filt.AppendFormat("[{0}:a]aresample=44100,aformat=channel_layouts=stereo[a{0}];", idx);
                        else filt.AppendFormat("anullsrc=r=44100:cl=stereo,atrim=duration={0}[a{1}];", vm.Duration.ToString(CultureInfo.InvariantCulture), idx);
                        order.AppendFormat("[v{0}][a{0}]", idx);
                    }
                    filt.AppendFormat("{0}concat=n={1}:v=1:a=1[v][a]", order.ToString(), vids.Count);
                    EnqueueJob(AppTools.Ffmpeg, string.Format("{0}{1} -filter_complex \"{2}\" -map \"[v]\" -map \"[a]\" {3} \"{{CIKTI}}\"", bas, inputs.ToString(), filt.ToString(), kod), vids[0], "birlesik", "mp4");
                    return;
                }

                foreach (string k in files)
                {
                    string ext = Path.GetExtension(k).ToLowerInvariant();
                    string inp = "-i " + AppTools.QuoteArg(k);
                    if (isVid)
                    {
                        if (!AppTools.VideoExts.Contains(ext)) continue;
                        switch (_cbVideoOp.SelectedIndex)
                        {
                            case 0: EnqueueJob(AppTools.Ffmpeg, string.Format("{0} {1}{2} -vf \"{3}\" {4} \"{{CIKTI}}\"", bas, inp, range, cift, kod), k, "kesilmis", "mp4"); break;
                            case 1: EnqueueJob(AppTools.Ffmpeg, string.Format("{0} {1} -an -c:v copy \"{{CIKTI}}\"", bas, inp), k, "sessiz", ext.TrimStart('.')); break;
                            case 2: EnqueueJob(AppTools.Ffmpeg, string.Format("{0} {1} -vn -q:a 2 \"{{CIKTI}}\"", bas, inp), k, "ses", "mp3"); break;
                            case 3: EnqueueJob(AppTools.Ffmpeg, string.Format("{0} {1} -vf \"crop='min(iw,ih*9/16)':'min(ih,iw*16/9)',scale=1080:1920,setsar=1\" {2} \"{{CIKTI}}\"", bas, inp, kod), k, "dikey", "mp4"); break;
                            case 4: EnqueueJob(AppTools.Ffmpeg, string.Format("{0} {1} -vf \"crop='min(iw,ih)':'min(iw,ih)',scale=1080:1080,setsar=1\" {2} \"{{CIKTI}}\"", bas, inp, kod), k, "kare", "mp4"); break;
                            case 5: EnqueueJob(AppTools.Ffmpeg, string.Format("{0} {1} -vf \"crop='min(iw,ih*16/9)':'min(ih,iw*9/16)',scale=1920:1080,setsar=1\" {2} \"{{CIKTI}}\"", bas, inp, kod), k, "yatay", "mp4"); break;
                            case 6: EnqueueJob(AppTools.Ffmpeg, string.Format("{0} {1} -vf \"transpose=1,{2}\" {3} \"{{CIKTI}}\"", bas, inp, cift, kod), k, "dondurulmus", "mp4"); break;
                            case 7:
                                {
                                    VideoMeta vm = GetVideoMeta(k);
                                    string audioArg = vm.HasAudio ? " -af atempo=2.0" : " -an";
                                    EnqueueJob(AppTools.Ffmpeg, string.Format("{0} {1} -vf \"setpts=0.5*PTS,{2}\"{3} {4} \"{{CIKTI}}\"", bas, inp, cift, audioArg, kod), k, "hizli", "mp4");
                                }
                                break;
                            case 8: EnqueueJob(AppTools.Ffmpeg, string.Format("{0} {1}{2} -vf \"fps=10,scale='min(480,iw)':-1\" \"{{CIKTI}}\"", bas, inp, range), k, "hareketli", "gif"); break;
                            case 9: EnqueueJob(AppTools.Ffmpeg, string.Format("{0} -ss {1} {2} -frames:v 1 -update 1 \"{{CIKTI}}\"", bas, string.IsNullOrEmpty(b) ? "0" : b, inp), k, "kare", "png"); break;
                            case 10: EnqueueJob(AppTools.Ffmpeg, string.Format("{0} {1} -vf \"{2}\" -c:v libx264 -pix_fmt yuv420p -crf 28 -c:a aac -b:a 128k \"{{CIKTI}}\"", bas, inp, cift), k, "kucuk", "mp4"); break;
                            case 12:
                                {
                                    VideoMeta vm = GetVideoMeta(k);
                                    string audioArg = vm.HasAudio ? " -af atempo=0.5" : " -an";
                                    EnqueueJob(AppTools.Ffmpeg, string.Format("{0} {1} -vf \"setpts=2.0*PTS,{2}\"{3} {4} \"{{CIKTI}}\"", bas, inp, cift, audioArg, kod), k, "yavas", "mp4");
                                }
                                break;
                        }
                    }
                    else
                    {
                        if (!AppTools.MediaExts.Contains(ext)) continue;
                        switch (_cbAudioOp.SelectedIndex)
                        {
                            case 0: EnqueueJob(AppTools.Ffmpeg, string.Format("{0} {1} -vn -af silenceremove=stop_periods=-1:stop_duration=0.8:stop_threshold=-40dB -q:a 2 \"{{CIKTI}}\"", bas, inp), k, "sessizliksiz", "mp3"); break;
                            case 1: EnqueueJob(AppTools.Ffmpeg, string.Format("{0} {1} -vn -af loudnorm -ar 44100 -q:a 2 \"{{CIKTI}}\"", bas, inp), k, "dengeli", "mp3"); break;
                            case 2: EnqueueJob(AppTools.Ffmpeg, string.Format("{0} {1} -vn -af afftdn -q:a 2 \"{{CIKTI}}\"", bas, inp), k, "temiz", "mp3"); break;
                            case 3: EnqueueJob(AppTools.Ffmpeg, string.Format("{0} {1}{2} -vn -q:a 2 \"{{CIKTI}}\"", bas, inp, range), k, "kesilmis", "mp3"); break;
                            case 4: EnqueueJob(AppTools.Ffmpeg, string.Format("{0} {1} -vn -af atempo=1.5 -q:a 2 \"{{CIKTI}}\"", bas, inp), k, "hizli", "mp3"); break;
                            case 5: EnqueueJob(AppTools.Ffmpeg, string.Format("{0} {1} -vn -af volume=6dB -q:a 2 \"{{CIKTI}}\"", bas, inp), k, "yuksek", "mp3"); break;
                            case 6:
                                {
                                    VideoMeta vm = GetVideoMeta(k);
                                    double dur = vm.Duration > 3.5 ? vm.Duration : 0.0;
                                    string af = dur > 0
                                        ? string.Format("afade=t=in:st=0:d=1.5,afade=t=out:st={0}:d=1.5", (dur - 1.5).ToString("0.##", CultureInfo.InvariantCulture))
                                        : "afade=t=in:st=0:d=1.2";
                                    EnqueueJob(AppTools.Ffmpeg, string.Format("{0} {1} -vn -af \"{2}\" -q:a 2 \"{{CIKTI}}\"", bas, inp, af), k, "fade", "mp3");
                                }
                                break;
                        }
                    }
                }
            }
            if (_jobs.Count == 0) throw new Exception("Listede bu sekmeye uygun dosya yok.");
        }

        private void SetLocked(bool busy)
        {
            _btnApply.Enabled = !busy;
            _btnPick.Enabled = !busy;
            _btnRemove.Enabled = !busy;
            _btnClear.Enabled = !busy;
            _btnMoveUp.Enabled = !busy;
            _btnMoveDown.Enabled = !busy;
            _tabBar.Enabled = !busy;
            _tabHost.Enabled = !busy;
            _btnCancel.Enabled = busy;
        }

        private void StartNextJob()
        {
            if (_jobs.Count == 0)
            {
                _jobTimer.Stop();
                SetLocked(false);
                _lblStatus.Text = string.Format("Bitti. Başarılı: {0} / {1}", _okJobs, _totalJobs);
                NativeMethods.TrimWorkingSetLight();
                if (!string.IsNullOrEmpty(_lastErr))
                    DarkUi.ShowMessage(_lastErr, "Bazı dosyalar işlenemedi");
                return;
            }
            StudioJob job = _jobs.Dequeue();
            string outDir = !string.IsNullOrEmpty(_owner.OutputFolder) ? _owner.OutputFolder : Path.GetDirectoryName(job.SourcePath);
            string baseName;
            if (!string.IsNullOrEmpty(_studioCustomName))
            {
                baseName = _studioSingleCustom
                    ? _studioCustomName
                    : string.Format("{0}_{1:D2}", _studioCustomName, _doneJobs + 1);
            }
            else
            {
                baseName = Path.GetFileNameWithoutExtension(job.SourcePath) + "_" + job.Suffix;
            }
            _curOutput = AppTools.UniquePath(outDir, baseName, job.OutExt, null);
            _lblStatus.Text = string.Format("İşleniyor {0} / {1}: {2}", _doneJobs + 1, _totalJobs, Path.GetFileName(job.SourcePath));

            string outArg = job.Program == AppTools.Magick ? AppTools.EscapeMagickOutPath(_curOutput) : _curOutput;
            string finalArgs = job.Arguments.Replace("\"{CIKTI}\"", AppTools.QuoteArg(outArg)).Replace("{CIKTI}", AppTools.QuoteArg(outArg));
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = job.Program,
                Arguments = finalArgs,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8
            };
            _curProc = Process.Start(psi);
            try { _curProc.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
            if (_owner != null) _owner.AttachToJobThrottle(_curProc);
            _curErrTask = _curProc.StandardError.ReadToEndAsync();
        }

        public void CancelJobs()
        {
            _jobTimer.Stop();
            _jobs.Clear();
            if (_curProc != null && !_curProc.HasExited)
            {
                try { _curProc.Kill(); _curProc.WaitForExit(); } catch { }
                try { if (!string.IsNullOrEmpty(_curOutput) && File.Exists(_curOutput)) File.Delete(_curOutput); } catch { }
            }
            if (_curProc != null) { _curProc.Dispose(); _curProc = null; }
            SetLocked(false);
        }

        private void JobTimer_Tick(object sender, EventArgs e)
        {
            try
            {
                if (_curProc != null && !_curProc.HasExited) return;
                if (_curProc != null)
                {
                    _doneJobs++;
                    if (_curProc.ExitCode == 0 && File.Exists(_curOutput))
                    {
                        _okJobs++;
                        _lastOut = _curOutput;
                        _btnOpenOut.Enabled = true;
                    }
                    else
                    {
                        string h = "";
                        try { if (_curErrTask != null) { _curErrTask.Wait(1500); if (_curErrTask.IsCompleted) h = (_curErrTask.Result ?? "").Trim(); } } catch { }
                        if (h.Length > 600) h = h.Substring(h.Length - 600);
                        _lastErr = Path.GetFileName(_curOutput) + " oluşturulamadı.\n" + h;
                    }
                    _curProc.Dispose();
                    _curProc = null;
                }
                StartNextJob();
            }
            catch (Exception ex)
            {
                CancelJobs();
                _lblStatus.Text = "Hata.";
                DarkUi.ShowMessage(ex.Message, "Çevirgeç Stüdyo");
            }
        }

        private void BtnApply_Click(object sender, EventArgs e)
        {
            try
            {
                _jobs.Clear();
                _studioCustomName = "";
                _studioSingleCustom = false;
                if (!string.IsNullOrEmpty(_owner.OutputFolder) && !Directory.Exists(_owner.OutputFolder))
                    throw new Exception("Kayıt klasörü bulunamadı.");
                PrepareJobs();

                bool isVideoConcat = (_activeTab == 1 && _cbVideoOp.SelectedIndex == 11 && _jobs.Count == 1);
                if (isVideoConcat)
                {
                    bool cancelled;
                    string chosen = DarkUi.PromptOutputName(
                        this,
                        "Birleşik Video Adı",
                        "Videolar tek MP4 dosyasında birleştirilecek. Dosya adını yazın:",
                        "Birlesik_Video",
                        "mp4",
                        false,
                        out cancelled);
                    if (cancelled) { _jobs.Clear(); return; }
                    _studioCustomName = chosen ?? "";
                    _studioSingleCustom = true;
                }
                else if (_jobs.Count > 1)
                {
                    StudioJob firstJob = _jobs.Peek();
                    bool cancelled;
                    string chosen = DarkUi.PromptOutputName(
                        this,
                        "Toplu Stüdyo Çıktı Adı",
                        string.Format("{0} dosya işlenecek. Ortak bir ad yazabilir veya boş bırakıp kendi adlarını koruyabilirsiniz:", _jobs.Count),
                        "",
                        firstJob != null ? firstJob.OutExt : "",
                        true,
                        out cancelled);
                    if (cancelled) { _jobs.Clear(); return; }
                    _studioCustomName = chosen ?? "";
                    _studioSingleCustom = false;
                }

                _totalJobs = _jobs.Count;
                _doneJobs = 0; _okJobs = 0; _lastErr = "";
                SetLocked(true);
                StartNextJob();
                _jobTimer.Start();
            }
            catch (Exception ex)
            {
                CancelJobs();
                DarkUi.ShowMessage(ex.Message, "Çevirgeç Stüdyo");
            }
        }

        // ---- Yapay Zekâ yardımcıları ----
        private string BuildAiPrompt()
        {
            if (string.IsNullOrWhiteSpace(_txtAiPrompt.Text)) throw new Exception("Önce ne yapılacağını yazın.");
            return string.Join("\n", new string[] {
                "Bir medya düzenleme programının ayarlarını dolduracaksın. Yalnızca tek bir JSON nesnesi yaz, başka hiçbir şey yazma.",
                "Alanlar: {\"sekme\":\"resim|video|ses\",\"islem\":0,\"baslangic\":\"\",\"bitis\":\"\",\"genislik\":1080,\"yukseklik\":1080,\"yerlestirme\":0,\"yazi\":\"\",\"konum\":2,\"punto\":72,\"bicim\":\"jpg\",\"filtre\":0,\"dondur\":0}",
                "video islem: 0 kes, 1 sesi kaldır, 2 sesi mp3 ayır, 3 dikey 9:16, 4 kare, 5 yatay 16:9, 6 döndür, 7 2x hızlandır, 8 gif, 9 kare fotoğraf, 10 küçült, 11 birleştir, 12 0.5x yavaşlat",
                "ses islem: 0 sessizlikleri at, 1 ses düzeyini dengele, 2 gürültü azalt, 3 kes, 4 1.5x hızlandır, 5 +6dB yükselt, 6 fade giriş/çıkış",
                "resim: yerlestirme 0 doldur-kırp, 1 sığdır, 2 esnet; konum 0 üst, 1 orta, 2 alt; bicim jpg, png veya webp; filtre 0 yok, 1 siyah-beyaz, 2 canlı, 3 sıcak, 4 soğuk, 5 bulanık; dondur 0 yok, 1 90sağ, 2 180, 3 90sol, 4 ayna",
                "Süreler saniye veya dakika:saniye. İstenen işlem listede yoksa yalnızca {\"sekme\":\"yok\"} yaz.",
                "İstek: " + _txtAiPrompt.Text.Trim()
            });
        }

        private static void SetNumericSafe(object val, NumericUpDown num)
        {
            if (val == null) return;
            int n;
            if (int.TryParse(val.ToString(), out n) && n >= num.Minimum && n <= num.Maximum)
                num.Value = n;
        }

        private static void SetComboSafe(object val, ComboBox cb)
        {
            int n;
            if (val == null || !int.TryParse(val.ToString(), out n) || n < 0 || n >= cb.Items.Count)
                throw new Exception("Yanıtta geçersiz işlem var.");
            cb.SelectedIndex = n;
        }

        private void ApplyAiJson(string text)
        {
            Match m = Regex.Match(text ?? "", @"(?s)\{.*\}");
            if (!m.Success) throw new Exception("Yanıtta ayar bulunamadı. Yapay zekânın yanıtını kopyaladığınızdan emin olun.");
            JavaScriptSerializer ser = new JavaScriptSerializer();
            Dictionary<string, object> j = ser.Deserialize<Dictionary<string, object>>(m.Value);
            if (j == null || !j.ContainsKey("sekme")) throw new Exception("Bu istek programın yapabildiği işlemlerden biri değil.");
            string tab = Convert.ToString(j["sekme"]);
            object v;
            if (tab == "resim")
            {
                _cbPreset.SelectedIndex = -1;
                if (j.TryGetValue("genislik", out v)) SetNumericSafe(v, _numW);
                if (j.TryGetValue("yukseklik", out v)) SetNumericSafe(v, _numH);
                if (j.TryGetValue("punto", out v)) SetNumericSafe(v, _numPt);
                if (j.TryGetValue("yerlestirme", out v) && v != null) SetComboSafe(v, _cbFit);
                if (j.TryGetValue("konum", out v) && v != null) SetComboSafe(v, _cbTextPos);
                if (j.TryGetValue("filtre", out v) && v != null) SetComboSafe(v, _cbImgFilter);
                if (j.TryGetValue("dondur", out v) && v != null) SetComboSafe(v, _cbImgRotate);
                if (j.TryGetValue("yazi", out v)) _txtOverlay.Text = Convert.ToString(v);
                if (j.TryGetValue("bicim", out v) && v != null && _cbImgFormat.Items.Contains(v.ToString()))
                    _cbImgFormat.SelectedItem = v.ToString();
                SelectTab(0);
            }
            else if (tab == "video")
            {
                if (j.TryGetValue("islem", out v)) SetComboSafe(v, _cbVideoOp);
                _txtVStart.Text = j.TryGetValue("baslangic", out v) && v != null ? v.ToString() : "";
                _txtVEnd.Text = j.TryGetValue("bitis", out v) && v != null ? v.ToString() : "";
                SelectTab(1);
            }
            else if (tab == "ses")
            {
                if (j.TryGetValue("islem", out v)) SetComboSafe(v, _cbAudioOp);
                _txtAStart.Text = j.TryGetValue("baslangic", out v) && v != null ? v.ToString() : "";
                _txtAEnd.Text = j.TryGetValue("bitis", out v) && v != null ? v.ToString() : "";
                SelectTab(2);
            }
            else throw new Exception("Bu istek programın yapabildiği işlemlerden biri değil.");

            _lblStatus.Text = "Ayarlar dolduruldu. Kontrol edip Uygula'ya basın.";
        }

        private static string AskAiApi(string prov, string key, string model, string prompt)
        {
            AppTools.EnableSecureTls();
            JavaScriptSerializer ser = new JavaScriptSerializer();
            string url, body;
            HttpWebRequest req;

            if (prov == "Gemini")
            {
                url = string.Format("https://generativelanguage.googleapis.com/v1beta/models/{0}:generateContent", model);
                req = (HttpWebRequest)WebRequest.Create(url);
                req.Headers["x-goog-api-key"] = key;
                body = ser.Serialize(new { contents = new object[] { new { parts = new object[] { new { text = prompt } } } } });
            }
            else if (prov == "ChatGPT")
            {
                url = "https://api.openai.com/v1/chat/completions";
                req = (HttpWebRequest)WebRequest.Create(url);
                req.Headers["Authorization"] = "Bearer " + key;
                body = ser.Serialize(new { model = model, messages = new object[] { new { role = "user", content = prompt } } });
            }
            else
            {
                url = "https://api.anthropic.com/v1/messages";
                req = (HttpWebRequest)WebRequest.Create(url);
                req.Headers["x-api-key"] = key;
                req.Headers["anthropic-version"] = "2023-06-01";
                body = ser.Serialize(new { model = model, max_tokens = 1000, messages = new object[] { new { role = "user", content = prompt } } });
            }

            req.Method = "POST";
            req.ContentType = "application/json; charset=utf-8";
            req.Timeout = 60000;
            req.AllowAutoRedirect = false;
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            using (Stream rs = req.GetRequestStream()) rs.Write(bytes, 0, bytes.Length);

            string respText;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream rStream = resp.GetResponseStream())
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] rbuf = new byte[16384];
                int rlen;
                long rtot = 0;
                const long maxApiResp = 2L * 1024L * 1024L;
                while ((rlen = rStream.Read(rbuf, 0, rbuf.Length)) > 0)
                {
                    rtot += rlen;
                    if (rtot > maxApiResp) throw new Exception("API yanıtı güvenli boyut sınırını aşıyor.");
                    ms.Write(rbuf, 0, rlen);
                }
                respText = Encoding.UTF8.GetString(ms.ToArray());
            }

            AppSettings.SaveApiKey(prov, key);

            Dictionary<string, object> j = ser.Deserialize<Dictionary<string, object>>(respText);
            if (prov == "Gemini")
            {
                object[] cands = (object[])j["candidates"];
                Dictionary<string, object> content = (Dictionary<string, object>)((Dictionary<string, object>)cands[0])["content"];
                StringBuilder sb = new StringBuilder();
                foreach (Dictionary<string, object> p in (object[])content["parts"])
                    if (p.ContainsKey("text")) sb.Append(p["text"]);
                return sb.ToString();
            }
            if (prov == "ChatGPT")
            {
                object[] choices = (object[])j["choices"];
                Dictionary<string, object> msg = (Dictionary<string, object>)((Dictionary<string, object>)choices[0])["message"];
                return Convert.ToString(msg["content"]);
            }
            else
            {
                StringBuilder sb = new StringBuilder();
                foreach (Dictionary<string, object> c in (object[])j["content"])
                    if (c.ContainsKey("text")) sb.Append(c["text"]);
                return sb.ToString();
            }
        }

        private void ShowAiError(string msg)
        {
            _lblStatus.Text = "Yapay zekâ: işlem yapılmadı.";
            DarkUi.ShowMessage(msg, "Yapay zekâ");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Interlocked.Increment(ref _previewGen);
                CancelJobs();
                StopVideoPlay();
                if (_jobTimer != null) _jobTimer.Dispose();
                if (_previewTimer != null) _previewTimer.Dispose();
                if (_playTimer != null) _playTimer.Dispose();
                if (_previewBox != null && _previewBox.Image != null) _previewBox.Image.Dispose();
                if (_dragBaseBmp != null) _dragBaseBmp.Dispose();
                if (_dragLogoBmp != null) _dragLogoBmp.Dispose();
                if (_userFonts != null) _userFonts.Dispose();
                try { if (!string.IsNullOrEmpty(_previewTempPath) && File.Exists(_previewTempPath)) File.Delete(_previewTempPath); } catch { }
            }
            base.Dispose(disposing);
        }
    }
}
