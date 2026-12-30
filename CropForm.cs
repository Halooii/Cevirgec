using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Cevirgec
{
    /// <summary>
    /// PDF, Microsoft PowerPoint (PPTX/PPT) ve Microsoft Word (DOCX/DOC/RTF) belgelerinin
    /// istenilen sayfalarini canli on izleme ile secip (toplu veya tekli) ayni formatta,
    /// PDF, PowerPoint, Word veya gorsel (PNG/JPG/WEBP) olarak disa aktaran Kirpma / Duzenleme penceresi.
    /// </summary>
    internal sealed class CropForm : Form
    {
        private enum DocKind { Pdf, Pptx, Word }

        private sealed class CropEntry
        {
            public string OrigPath;
            public DocKind Kind;
            public string PreviewPdfPath;   // Word veya PPT icin sayfa onizleme PDF'i
            public string SlidePreviewDir;  // PPTX icin slayt PNG onizleme klasoru
            public int TotalPages;
            public string RangeText;
            public List<string> PageLabels;

            public string DisplayName
            {
                get { return Path.GetFileName(OrigPath ?? ""); }
            }

            public string KindTag
            {
                get
                {
                    if (Kind == DocKind.Pdf) return "PDF";
                    if (Kind == DocKind.Pptx) return "PPTX";
                    return "WORD";
                }
            }
        }

        private readonly MainForm _owner;

        private Color _bgColor { get { return DarkUi.Bg; } }
        private Color _surfaceColor { get { return DarkUi.Surface; } }
        private Color _listBgColor { get { return DarkUi.ListBg; } }
        private Color _textColor { get { return DarkUi.Text; } }
        private Color _mutedColor { get { return DarkUi.Muted; } }
        private Color _accentColor { get { return DarkUi.Accent; } }
        private Color _cyanColor { get { return DarkUi.IsLight ? DarkUi.Text : DarkUi.Blend(DarkUi.Cyan, Color.White, 0.40); } }
        private Color _cyanBg { get { return DarkUi.Blend(DarkUi.Surface, DarkUi.Cyan, 0.22); } }
        private Color _footerBg { get { return DarkUi.Blend(DarkUi.Bg, DarkUi.Surface, 0.55); } }

        private readonly List<CropEntry> _entries = new List<CropEntry>();
        private DarkFileListView _fileList;
        private TextBox _txtRange;
        private DarkCheckedListBox _chkPages;
        private PictureBox _pbThumb;
        private TextBox _txtTextPreview;
        private Panel _imgWrap, _textWrap;
        private Label _lblTitle, _lblSub, _lblPreviewInfo, _lblNav, _lblStatus, _lblTotal, _lblRangeTitle;
        private CheckBox _chkRemoveMode;
        private Button _btnAdd, _btnRemove, _btnUp, _btnDown, _btnClear, _btnApplyAllRange;
        private Button _btnPrev, _btnNext, _btnToggle, _btnZoom, _btnLoadSlides;
        private DarkComboBox _cbOutFormat, _cbBatchMode;
        private TextBox _txtOutDir;
        private Button _btnPickDir, _btnBesideDir, _btnOpenOut, _btnRun;
        private DarkProgressBar _progress;

        private Panel _headerBar, _footerPanel, _mainHost;
        private bool _syncing;
        private bool _busy;
        private bool _cancelRequested;
        private string _lastOutput;

        public CropForm(MainForm owner)
        {
            _owner = owner;
            Text = "Çevirgeç — Sayfa Kırpma & Düzenleme (PDF / PowerPoint / Word)";
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int initW = Math.Min(1200, Math.Max(980, wa.Width - 70));
            int initH = Math.Min(700, Math.Max(600, wa.Height - 50));
            ClientSize = new Size(initW, initH);
            MinimumSize = new Size(960, 580);
            StartPosition = FormStartPosition.CenterScreen;
            AllowDrop = true;
            BackColor = _bgColor;
            ForeColor = _textColor;
            Font = new Font("Segoe UI", 9.2f);
            Icon appIcon = AppTools.LoadAppIcon();
            if (appIcon != null) Icon = appIcon;

            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            UpdateStyles();

            SuspendLayout();
            BuildUi();
            EnableDoubleBufferTree(this);
            ResumeLayout(true);

            DragEnter += delegate(object s, DragEventArgs e)
            {
                if (!_busy && e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                    e.Effect = DragDropEffects.Copy;
            };
            DragDrop += delegate(object s, DragEventArgs e)
            {
                if (_busy || e.Data == null) return;
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0) AddFiles(files);
            };

            Shown += delegate
            {
                NativeMethods.ApplyDarkTitleBar(Handle);
                ApplyTheme();
                ApplyLanguage();
            };
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    if (_busy)
                    {
                        _cancelRequested = true;
                        _lblStatus.Text = L.T("İptal ediliyor…", "Cancelling…");
                        return;
                    }
                    ClearThumb();
                    Hide();
                    NativeMethods.TrimWorkingSetLight();
                }
            };
        }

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

        private static void EnableDoubleBufferTree(Control root)
        {
            if (root == null) return;
            if (root is TableLayoutPanel || root is FlowLayoutPanel || root is Panel ||
                root is PictureBox || root is ListView || root is ListBox)
                EnableDoubleBuffer(root);
            foreach (Control ch in root.Controls) EnableDoubleBufferTree(ch);
        }

        private Button MakeBtn(string text, int w, int h, string tag)
        {
            bool primary = (tag == "primary");
            bool outline = (tag == "outline");
            Button b = new Button
            {
                Text = text,
                Width = w,
                Height = h,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                BackColor = primary ? _accentColor : (outline ? _cyanBg : _surfaceColor),
                ForeColor = primary ? DarkUi.Current.AccentText : (outline ? _cyanColor : _textColor),
                Margin = new Padding(0, 0, 5, 0),
                Tag = tag ?? ""
            };
            b.FlatAppearance.BorderSize = 0;
            if (primary || outline) b.Font = new Font("Segoe UI Semibold", primary ? 9.6f : 8.9f);
            b.Resize += delegate { DarkUi.ApplyRounded(b, 7); };
            DarkUi.ApplyRounded(b, 7);
            return b;
        }

        private void BuildUi()
        {
            // Ust baslik cubugu
            _headerBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 54,
                BackColor = _bgColor,
                Padding = new Padding(14, 8, 14, 6)
            };
            _headerBar.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen line = new Pen(DarkUi.Border, 1f))
                    e.Graphics.DrawLine(line, 0, _headerBar.Height - 1, _headerBar.Width, _headerBar.Height - 1);
            };
            _lblTitle = new Label
            {
                Text = "Sayfa Kırpma & Düzenleme",
                Font = new Font("Segoe UI Semibold", 13.5f),
                ForeColor = _textColor,
                Bounds = new Rectangle(14, 6, 360, 24),
                Tag = "main"
            };
            _lblSub = new Label
            {
                Text = "PDF, PowerPoint ve Word dosyalarından çıkarmak istediğiniz sayfaları yazın veya işaretleyin (örn: 1-6 silinir, 7, 8… kalır).",
                Font = new Font("Segoe UI", 8.4f),
                ForeColor = _mutedColor,
                Bounds = new Rectangle(14, 30, 920, 18),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                AutoEllipsis = true,
                Tag = "muted"
            };
            _headerBar.Controls.Add(_lblTitle);
            _headerBar.Controls.Add(_lblSub);

            // Alt cikti & islem paneli
            _footerPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 112,
                BackColor = _footerBg,
                Padding = new Padding(12, 8, 12, 8),
                Tag = "footer"
            };
            _footerPanel.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen line = new Pen(DarkUi.Border, 1f))
                    e.Graphics.DrawLine(line, 0, 0, _footerPanel.Width, 0);
            };

            // Alt satir 1: Cikti bicimi + Toplu mod + Kayit klasoru
            TableLayoutPanel optRow = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 32,
                ColumnCount = 8,
                RowCount = 1,
                BackColor = _footerBg,
                Tag = "footer"
            };
            optRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86f));
            optRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 244f));
            optRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82f));
            optRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 232f));
            optRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82f));
            optRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            optRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 74f));
            optRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88f));
            optRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            optRow.Controls.Add(new Label { Text = "Çıktı biçimi:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = _mutedColor, Tag = "muted" }, 0, 0);
            _cbOutFormat = new DarkComboBox { Dock = DockStyle.Fill, Margin = new Padding(0, 3, 10, 0) };
            _cbOutFormat.Items.AddRange(new object[] {
                "Aynı format (orijinal biçimi koru)",
                "PDF (.pdf)",
                "PowerPoint (.pptx)",
                "Word (.docx)",
                "Görsel — PNG (.png)",
                "Görsel — JPG (.jpg)",
                "Görsel — WEBP (.webp)"
            });
            _cbOutFormat.SelectedIndex = 0;
            _cbOutFormat.SelectedIndexChanged += delegate { UpdateBatchModeAvailability(); UpdateTotals(); };
            optRow.Controls.Add(_cbOutFormat, 1, 0);

            optRow.Controls.Add(new Label { Text = "Toplu mod:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = _mutedColor, Tag = "muted" }, 2, 0);
            _cbBatchMode = new DarkComboBox { Dock = DockStyle.Fill, Margin = new Padding(0, 3, 10, 0) };
            _cbBatchMode.Items.AddRange(new object[] {
                "Her dosya ayrı çıktı (Toplu)",
                "Tüm seçilenleri tek dosyada birleştir"
            });
            _cbBatchMode.SelectedIndex = 0;
            optRow.Controls.Add(_cbBatchMode, 3, 0);

            optRow.Controls.Add(new Label { Text = "Kayıt yeri:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = _mutedColor, Tag = "muted" }, 4, 0);
            _txtOutDir = new TextBox { ReadOnly = true };
            if (_owner != null && !string.IsNullOrWhiteSpace(_owner.OutputFolder) && Directory.Exists(_owner.OutputFolder))
                _txtOutDir.Text = _owner.OutputFolder;
            Panel outDirWrap = DarkUi.WrapTextBox(_txtOutDir);
            outDirWrap.Margin = new Padding(0, 2, 6, 2);
            optRow.Controls.Add(outDirWrap, 5, 0);

            _btnPickDir = MakeBtn("Seç…", 68, 26, "");
            _btnPickDir.Dock = DockStyle.Fill;
            _btnPickDir.Margin = new Padding(0, 2, 4, 2);
            _btnPickDir.Click += delegate
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                {
                    if (fbd.ShowDialog(this) == DialogResult.OK) _txtOutDir.Text = fbd.SelectedPath;
                }
            };
            optRow.Controls.Add(_btnPickDir, 6, 0);

            _btnBesideDir = MakeBtn("Aynı klasör", 84, 26, "");
            _btnBesideDir.Dock = DockStyle.Fill;
            _btnBesideDir.Margin = new Padding(0, 2, 0, 2);
            _btnBesideDir.Click += delegate { _txtOutDir.Text = ""; };
            optRow.Controls.Add(_btnBesideDir, 7, 0);

            // Alt satir 2: Ilerleme cubugu
            _progress = new DarkProgressBar
            {
                Dock = DockStyle.Top,
                Height = 8,
                Maximum = 1000,
                Value = 0,
                Margin = new Padding(0, 6, 0, 6)
            };
            Panel progPad = new Panel { Dock = DockStyle.Top, Height = 16, Padding = new Padding(0, 5, 0, 3), BackColor = _footerBg, Tag = "footer" };
            progPad.Controls.Add(_progress);

            // Alt satir 3: Durum + Klasorde Goster + Kirp & Disa Aktar
            Panel actionRow = new Panel { Dock = DockStyle.Fill, BackColor = _footerBg, Padding = new Padding(0, 4, 0, 0), Tag = "footer" };

            _btnRun = MakeBtn("Kırp ve Dışa Aktar", 184, 38, "primary");
            _btnRun.Dock = DockStyle.Right;
            _btnRun.Click += delegate
            {
                if (_busy)
                {
                    _cancelRequested = true;
                    _lblStatus.Text = L.T("İptal ediliyor…", "Cancelling…");
                }
                else
                {
                    ExecuteCropAsync();
                }
            };

            Panel sp1 = new Panel { Dock = DockStyle.Right, Width = 8, BackColor = _footerBg, Tag = "footer" };

            _btnOpenOut = MakeBtn("Klasörde göster", 132, 38, "");
            _btnOpenOut.Dock = DockStyle.Right;
            _btnOpenOut.Enabled = false;
            _btnOpenOut.Click += delegate
            {
                if (!string.IsNullOrEmpty(_lastOutput))
                    AppTools.OpenExplorerSelect(_lastOutput);
            };

            _lblStatus = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = _textColor,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = "Hazır. PDF, PowerPoint veya Word dosyası ekleyin.",
                Tag = "main"
            };
            _lblTotal = new Label
            {
                Dock = DockStyle.Right,
                Width = 240,
                ForeColor = _mutedColor,
                TextAlign = ContentAlignment.MiddleRight,
                Text = "Toplam: 0 dosya · 0 sayfa",
                Padding = new Padding(0, 0, 12, 0),
                Tag = "muted"
            };

            actionRow.Controls.Add(_lblStatus);
            actionRow.Controls.Add(_lblTotal);
            actionRow.Controls.Add(_btnOpenOut);
            actionRow.Controls.Add(sp1);
            actionRow.Controls.Add(_btnRun);

            _footerPanel.Controls.Add(actionRow);
            _footerPanel.Controls.Add(progPad);
            _footerPanel.Controls.Add(optRow);

            // Orta 3 sutunlu ana alan
            _mainHost = new Panel { Dock = DockStyle.Fill, BackColor = _bgColor, Padding = new Padding(10, 8, 10, 6) };
            TableLayoutPanel grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                BackColor = _bgColor
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34f));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 224f));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 66f));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            // ---- SUTUN 1: DOSYALAR (TOPLU) ----
            TableLayoutPanel colLeft = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, Padding = new Padding(0, 0, 8, 0), BackColor = _bgColor };
            colLeft.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
            colLeft.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            colLeft.RowStyles.Add(new RowStyle(SizeType.Absolute, 36f));
            colLeft.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));

            colLeft.Controls.Add(new Label { Dock = DockStyle.Fill, ForeColor = _mutedColor, Text = "1) Belgeler (PDF / PowerPoint / Word — sürükleyin):", TextAlign = ContentAlignment.MiddleLeft, Tag = "muted" }, 0, 0);

            _fileList = new DarkFileListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                ShowItemToolTips = true,
                BorderStyle = BorderStyle.None,
                BackColor = _listBgColor,
                ForeColor = _textColor,
                HideSelection = false,
                AllowDrop = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            _fileList.Columns.Add("Belge", 160);
            _fileList.Columns.Add("Sayfa", 46);
            _fileList.Columns.Add("Durum", 114);
            _fileList.Resize += delegate
            {
                if (_fileList.Columns.Count == 3 && _fileList.ClientSize.Width > 180)
                {
                    int w1 = 46, w2 = 114;
                    _fileList.Columns[0].Width = Math.Max(80, _fileList.ClientSize.Width - w1 - w2);
                    _fileList.Columns[1].Width = w1;
                    _fileList.Columns[2].Width = w2;
                }
            };
            _fileList.SelectedIndexChanged += delegate { OnFileSelected(); };
            _fileList.DragEnter += delegate(object s, DragEventArgs e) { if (!_busy && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            _fileList.DragDrop += delegate(object s, DragEventArgs e)
            {
                if (_busy) return;
                string[] f = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (f != null && f.Length > 0) AddFiles(f);
            };
            colLeft.Controls.Add(DarkUi.WrapBorder(_fileList, _listBgColor), 0, 1);

            FlowLayoutPanel leftBtns = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, 5, 0, 0), BackColor = _bgColor };
            _btnAdd = MakeBtn("+ Ekle", 68, 28, "outline");
            _btnRemove = MakeBtn("Çıkar", 56, 28, "");
            _btnUp = MakeBtn("▲", 30, 28, "");
            _btnDown = MakeBtn("▼", 30, 28, "");
            _btnClear = MakeBtn("Temizle", 68, 28, "");
            leftBtns.Controls.AddRange(new Control[] { _btnAdd, _btnRemove, _btnUp, _btnDown, _btnClear });
            colLeft.Controls.Add(leftBtns, 0, 2);

            _btnApplyAllRange = MakeBtn("Bu aralığı tüm belgelere uygula (Toplu)", 220, 28, "");
            _btnApplyAllRange.Dock = DockStyle.Fill;
            _btnApplyAllRange.Margin = new Padding(0, 4, 0, 0);
            _btnApplyAllRange.Click += delegate { ApplyCurrentRangeToAllEntries(); };
            colLeft.Controls.Add(_btnApplyAllRange, 0, 3);

            _btnAdd.Click += delegate
            {
                if (_busy) return;
                using (OpenFileDialog d = new OpenFileDialog
                {
                    Multiselect = true,
                    Title = "Kırpılacak PDF, PowerPoint veya Word dosyalarını seçin",
                    Filter = "Desteklenen Belgeler (PDF, PowerPoint, Word)|*.pdf;*.pptx;*.ppt;*.docx;*.doc;*.rtf|PDF Dosyaları|*.pdf|PowerPoint Sunumları|*.pptx;*.ppt|Word Belgeleri|*.docx;*.doc;*.rtf"
                })
                {
                    if (d.ShowDialog(this) == DialogResult.OK) AddFiles(d.FileNames);
                }
            };
            _btnRemove.Click += delegate
            {
                if (_busy || _fileList.SelectedIndices.Count == 0) return;
                List<int> idxs = new List<int>();
                foreach (int idx in _fileList.SelectedIndices) idxs.Add(idx);
                idxs.Sort();
                for (int k = idxs.Count - 1; k >= 0; k--)
                {
                    CleanupEntry(_entries[idxs[k]]);
                    _entries.RemoveAt(idxs[k]);
                    _fileList.Items.RemoveAt(idxs[k]);
                }
                OnFileSelected();
                UpdateTotals();
            };
            _btnUp.Click += delegate { MoveSelectedFile(-1); };
            _btnDown.Click += delegate { MoveSelectedFile(1); };
            _btnClear.Click += delegate
            {
                if (_busy) return;
                CleanupAllEntries();
                _entries.Clear();
                _fileList.Items.Clear();
                OnFileSelected();
                UpdateTotals();
            };

            // ---- SUTUN 2: SAYFA / SLAYT SECIMI ----
            TableLayoutPanel colMid = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 5, ColumnCount = 1, Padding = new Padding(0, 0, 8, 0), BackColor = _bgColor };
            colMid.RowStyles.Add(new RowStyle(SizeType.Absolute, 22f));
            colMid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
            colMid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30f));
            colMid.RowStyles.Add(new RowStyle(SizeType.Absolute, 62f));
            colMid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            _lblRangeTitle = new Label { Dock = DockStyle.Fill, ForeColor = _mutedColor, Text = "2) Çıkarılacak (silinecek) sayfalar (örn: 1-6):", TextAlign = ContentAlignment.MiddleLeft, Tag = "muted" };
            colMid.Controls.Add(_lblRangeTitle, 0, 0);

            _chkRemoveMode = new CheckBox
            {
                Dock = DockStyle.Fill,
                Checked = true,
                ForeColor = _textColor,
                BackColor = _bgColor,
                Font = new Font("Segoe UI Semibold", 8.3f),
                Text = "Seçilenleri çıkar (kalanları kaydet)"
            };
            _chkRemoveMode.CheckedChanged += delegate { OnCropModeChanged(); };
            colMid.Controls.Add(_chkRemoveMode, 0, 1);

            _txtRange = new TextBox();
            _txtRange.TextChanged += delegate { OnRangeTextChanged(); };
            colMid.Controls.Add(DarkUi.WrapTextBox(_txtRange), 0, 2);

            TableLayoutPanel quick = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 3, Padding = new Padding(0, 2, 0, 2), BackColor = _bgColor };
            quick.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
            quick.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
            quick.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.4f));
            quick.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
            quick.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

            Button bAll = MakeBtn("Tümü", 54, 24, ""); bAll.Dock = DockStyle.Fill; bAll.Margin = new Padding(0, 0, 2, 2);
            Button bOdd = MakeBtn("Tek", 54, 24, ""); bOdd.Dock = DockStyle.Fill; bOdd.Margin = new Padding(2, 0, 2, 2);
            Button bInvert = MakeBtn("Tersini Seç", 54, 24, ""); bInvert.Dock = DockStyle.Fill; bInvert.Margin = new Padding(2, 0, 0, 2);
            Button bNone = MakeBtn("Hiçbiri", 54, 24, ""); bNone.Dock = DockStyle.Fill; bNone.Margin = new Padding(0, 2, 2, 0);
            Button bEven = MakeBtn("Çift", 54, 24, ""); bEven.Dock = DockStyle.Fill; bEven.Margin = new Padding(2, 2, 2, 0);
            Button bRev = MakeBtn("Sırayı Ters", 54, 24, ""); bRev.Dock = DockStyle.Fill; bRev.Margin = new Padding(2, 2, 0, 0);

            quick.Controls.Add(bAll, 0, 0); quick.Controls.Add(bOdd, 1, 0); quick.Controls.Add(bInvert, 2, 0);
            quick.Controls.Add(bNone, 0, 1); quick.Controls.Add(bEven, 1, 1); quick.Controls.Add(bRev, 2, 1);

            bAll.Click += delegate { ApplyQuickSelection(0); };
            bNone.Click += delegate { ApplyQuickSelection(1); };
            bOdd.Click += delegate { ApplyQuickSelection(2); };
            bEven.Click += delegate { ApplyQuickSelection(3); };
            bInvert.Click += delegate { ApplyQuickSelection(4); };
            bRev.Click += delegate { ReverseCurrentRange(); };
            colMid.Controls.Add(quick, 0, 3);

            _chkPages = new DarkCheckedListBox();
            _chkPages.ItemCheck += delegate(object s, ItemCheckEventArgs e)
            {
                if (_syncing) return;
                int idx = e.Index;
                bool isChk = (e.NewValue == CheckState.Checked);
                BeginInvoke(new Action(delegate
                {
                    if (_syncing || IsDisposed || _chkPages.IsDisposed || idx < 0 || idx >= _chkPages.Items.Count) return;
                    OnPageCheckChanged(idx, isChk);
                    UpdateNavLabel();
                }));
            };
            _chkPages.SelectedIndexChanged += delegate { LoadSelectedPagePreview(); UpdateNavLabel(); };
            colMid.Controls.Add(DarkUi.WrapBorder(_chkPages, _listBgColor), 0, 4);

            // ---- SUTUN 3: CANLI SAYFA / SLAYT ON IZLEME ----
            TableLayoutPanel colRight = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, BackColor = _bgColor };
            colRight.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
            colRight.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            colRight.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));

            _lblPreviewInfo = new Label { Dock = DockStyle.Fill, ForeColor = _mutedColor, Text = "3) Canlı sayfa ön izlemesi (soldan bir belge seçin):", TextAlign = ContentAlignment.MiddleLeft, Tag = "muted" };
            colRight.Controls.Add(_lblPreviewInfo, 0, 0);

            Panel previewHost = new Panel { Dock = DockStyle.Fill, BackColor = _listBgColor };
            _pbThumb = new PictureBox { BackColor = _listBgColor, SizeMode = PictureBoxSizeMode.Zoom };
            _imgWrap = DarkUi.WrapBorder(_pbThumb, _listBgColor);
            _txtTextPreview = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Segoe UI", 9.5f),
                Text = "Ön izleme için soldan bir PDF, PowerPoint veya Word dosyası ekleyin.\r\n\r\nİstediğiniz sayfaları işaretleyin, alttan çıkış biçimini seçin ve 'Kırp ve Dışa Aktar' düğmesine basın."
            };
            _textWrap = DarkUi.WrapTextBox(_txtTextPreview);
            _imgWrap.Visible = false;
            previewHost.Controls.Add(_textWrap);
            previewHost.Controls.Add(_imgWrap);
            colRight.Controls.Add(previewHost, 0, 1);

            FlowLayoutPanel navBar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, 6, 0, 0), BackColor = _bgColor };
            _btnPrev = MakeBtn("◀ Önceki", 82, 30, "");
            _lblNav = new Label { Width = 62, Height = 30, TextAlign = ContentAlignment.MiddleCenter, ForeColor = _textColor, Text = "- / -", Tag = "main" };
            _btnNext = MakeBtn("Sonraki ▶", 82, 30, "");
            _btnToggle = MakeBtn("✓ Seç / Kaldır", 104, 30, "");
            _btnZoom = MakeBtn("Büyüt", 64, 30, "");
            _btnLoadSlides = MakeBtn("Slaytları Önizle", 122, 30, "outline");
            _btnLoadSlides.Visible = false;
            navBar.Controls.AddRange(new Control[] { _btnPrev, _lblNav, _btnNext, _btnToggle, _btnZoom, _btnLoadSlides });
            colRight.Controls.Add(navBar, 0, 2);

            _btnPrev.Click += delegate { StepPage(-1); };
            _btnNext.Click += delegate { StepPage(1); };
            _btnToggle.Click += delegate
            {
                if (_chkPages.SelectedIndex >= 0)
                    _chkPages.SetItemChecked(_chkPages.SelectedIndex, !_chkPages.GetItemChecked(_chkPages.SelectedIndex));
            };
            _btnZoom.Click += delegate { ShowZoomDialog(); };
            _btnLoadSlides.Click += delegate { LoadPptxSlidePreviewsAsync(); };

            grid.Controls.Add(colLeft, 0, 0);
            grid.Controls.Add(colMid, 1, 0);
            grid.Controls.Add(colRight, 2, 0);
            _mainHost.Controls.Add(grid);

            Controls.Add(_mainHost);
            Controls.Add(_headerBar);
            Controls.Add(_footerPanel);
        }

        public void OpenWithFiles(IEnumerable<string> files)
        {
            ApplyTheme();
            Show();
            WindowState = FormWindowState.Normal;
            BringToFront();
            Activate();
            NativeMethods.ApplyDarkTitleBar(Handle);
            if (files != null) AddFiles(files);
        }

        public void ApplyLanguage()
        {
            if (IsDisposed) return;
            L.ApplyToControl(this);
            UpdateTotals();
            Invalidate(true);
        }

        public void ApplyTheme()
        {
            if (IsDisposed) return;
            BackColor = _bgColor;
            ForeColor = _textColor;
            if (IsHandleCreated) NativeMethods.ApplyDarkTitleBar(Handle);
            if (_headerBar != null) { _headerBar.BackColor = _bgColor; _headerBar.Invalidate(); }
            if (_mainHost != null) _mainHost.BackColor = _bgColor;
            if (_footerPanel != null) { _footerPanel.BackColor = _footerBg; _footerPanel.Invalidate(); }
            ApplyThemeRecursive(this);
            Invalidate(true);
        }

        private void ApplyThemeRecursive(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is Button)
                {
                    Button b = (Button)c;
                    string tg = Convert.ToString(b.Tag);
                    if (tg == "primary")
                    {
                        b.BackColor = _accentColor;
                        b.ForeColor = DarkUi.Current.AccentText;
                    }
                    else if (tg == "outline")
                    {
                        b.BackColor = _cyanBg;
                        b.ForeColor = _cyanColor;
                    }
                    else
                    {
                        Color disBg = DarkUi.Blend(_bgColor, _surfaceColor, 0.55);
                        b.BackColor = b.Enabled ? _surfaceColor : disBg;
                        b.ForeColor = b.Enabled ? _textColor : _mutedColor;
                    }
                }
                else if (c is TextBox)
                {
                    c.BackColor = _listBgColor;
                    c.ForeColor = _textColor;
                    DarkUi.ApplyDarkScrollbar(c);
                }
                else if (c is ListView || c is CheckedListBox)
                {
                    c.BackColor = _listBgColor;
                    c.ForeColor = _textColor;
                    DarkUi.ApplyDarkScrollbar(c);
                    c.Invalidate();
                }
                else if (c is ComboBox)
                {
                    c.BackColor = _surfaceColor;
                    c.ForeColor = _textColor;
                    c.Invalidate();
                }
                else if (c is PictureBox)
                {
                    c.BackColor = _listBgColor;
                }
                else if (c is Label)
                {
                    string tg = Convert.ToString(c.Tag);
                    c.ForeColor = (tg == "main") ? _textColor : _mutedColor;
                }
                else if (c is CheckBox)
                {
                    c.ForeColor = _textColor;
                    c.BackColor = _bgColor;
                }
                else if (c is Panel)
                {
                    string tg = Convert.ToString(c.Tag);
                    if (tg == "footer") c.BackColor = _footerBg;
                    else if (c.Padding.All == 1 || c.Padding.Left == 7) c.BackColor = _listBgColor;
                    else if (c is TableLayoutPanel || c is FlowLayoutPanel) c.BackColor = _bgColor;
                    c.Invalidate();
                }
                if (c.HasChildren) ApplyThemeRecursive(c);
            }
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _btnAdd.Enabled = !busy;
            _btnRemove.Enabled = !busy;
            _btnUp.Enabled = !busy;
            _btnDown.Enabled = !busy;
            _btnClear.Enabled = !busy;
            _btnApplyAllRange.Enabled = !busy;
            _cbOutFormat.Enabled = !busy;
            _cbBatchMode.Enabled = !busy && (_cbOutFormat.SelectedIndex <= 3);
            _btnPickDir.Enabled = !busy;
            _btnBesideDir.Enabled = !busy;
            _btnLoadSlides.Enabled = !busy;
            _txtRange.Enabled = !busy;
            _chkPages.Enabled = !busy;
            if (_chkRemoveMode != null) _chkRemoveMode.Enabled = !busy;
            _btnRun.Text = busy ? L.T("İptal Et", "Cancel") : L.T("Kırp ve Dışa Aktar", "Crop & Export");
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
        }

        private void UpdateBatchModeAvailability()
        {
            // Gorsel ciktilarda (PNG/JPG/WEBP) her zaman sayfa/dosya bazli cikti uretilir
            bool isImageOut = _cbOutFormat.SelectedIndex >= 4;
            if (isImageOut) _cbBatchMode.SelectedIndex = 0;
            _cbBatchMode.Enabled = !isImageOut && !_busy;
        }

        private async void AddFiles(IEnumerable<string> paths)
        {
            if (_busy || paths == null) return;
            List<string> toAdd = new List<string>();
            HashSet<string> existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CropEntry ce in _entries) existing.Add(ce.OrigPath);

            foreach (string p in paths)
            {
                if (string.IsNullOrWhiteSpace(p) || !File.Exists(p) || existing.Contains(p)) continue;
                string ext = (Path.GetExtension(p) ?? "").ToLowerInvariant();
                if (ext == ".pdf" || ext == ".pptx" || ext == ".ppt" || ext == ".docx" || ext == ".doc" || ext == ".rtf")
                {
                    toAdd.Add(p);
                    existing.Add(p);
                }
            }
            if (toAdd.Count == 0) return;

            SetBusy(true);
            _cancelRequested = false;
            _progress.Maximum = Math.Max(1, toAdd.Count);
            _progress.Value = 0;
            List<string> errs = new List<string>();

            try
            {
                for (int i = 0; i < toAdd.Count; i++)
                {
                    if (_cancelRequested || IsDisposed) break;
                    string f = toAdd[i];
                    _lblStatus.Text = string.Format(L.T("Belge okunuyor ({0}/{1}): {2}", "Reading document ({0}/{1}): {2}"), i + 1, toAdd.Count, Path.GetFileName(f));
                    _progress.Value = i;

                    CropEntry entry = null;
                    string errMsg = null;
                    await Task.Run(delegate
                    {
                        try { entry = LoadDocumentEntry(f); }
                        catch (Exception ex) { errMsg = ex.Message; }
                    });

                    if (IsDisposed) { CleanupEntry(entry); return; }
                    if (entry != null)
                    {
                        _entries.Add(entry);
                        ListViewItem lvi = new ListViewItem(string.Format("[{0}] {1}", entry.KindTag, entry.DisplayName));
                        lvi.SubItems.Add(entry.TotalPages.ToString());
                        lvi.SubItems.Add(FormatEntryListColumn(entry));
                        lvi.ToolTipText = entry.OrigPath;
                        _fileList.Items.Add(lvi);
                    }
                    else if (!string.IsNullOrEmpty(errMsg))
                    {
                        errs.Add(Path.GetFileName(f) + ": " + errMsg);
                    }
                }
                if (!IsDisposed) _progress.Value = _progress.Maximum;
            }
            finally
            {
                if (!IsDisposed)
                {
                    SetBusy(false);
                    if (_fileList.SelectedIndices.Count == 0 && _fileList.Items.Count > 0)
                        _fileList.Items[0].Selected = true;
                    UpdateTotals();
                    _lblStatus.Text = L.T("Belgeler hazır. Sayfaları seçip kırpabilirsiniz.", "Documents ready. Select pages to extract.");
                }
            }

            if (!IsDisposed && errs.Count > 0)
                DarkUi.ShowMessage(this, L.T("Bazı belgeler okunamadı:\n\n", "Some documents could not be read:\n\n") + string.Join("\n", errs.ToArray()), "Sayfa Kırpma", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private bool IsRemoveMode
        {
            get { return _chkRemoveMode == null || _chkRemoveMode.Checked; }
        }

        private List<int> ComputeOutputPages(CropEntry ce)
        {
            List<int> output = new List<int>();
            if (ce == null || ce.TotalPages <= 0) return output;

            List<int> typed = new List<int>();
            if (!string.IsNullOrWhiteSpace(ce.RangeText))
                typed = ConversionEngine.ParsePageRanges(ce.RangeText, ce.TotalPages);

            if (IsRemoveMode)
            {
                // Ters mantik (varsayilan): Yazilan/secilen sayfalar (orn. 1-6) cikarilir, kalanlar (7, 8...) korunur!
                HashSet<int> toRemove = new HashSet<int>(typed);
                for (int p = 1; p <= ce.TotalPages; p++)
                    if (!toRemove.Contains(p)) output.Add(p);
                return output;
            }
            return typed;
        }

        private string FormatEntryListColumn(CropEntry ce)
        {
            if (ce == null) return "";
            try
            {
                List<int> kept = ComputeOutputPages(ce);
                if (IsRemoveMode)
                {
                    if (string.IsNullOrWhiteSpace(ce.RangeText))
                        return string.Format(L.T("Tümü ({0})", "All ({0})"), kept.Count);
                    return string.Format(L.T("Sil:{0} ({1})", "Del:{0} ({1})"), ce.RangeText, kept.Count);
                }
                return string.IsNullOrWhiteSpace(ce.RangeText) ? L.T("(yok)", "(none)") : ce.RangeText;
            }
            catch { return ce.RangeText ?? ""; }
        }

        private void UpdatePreviewHeaderForEntry(CropEntry ce)
        {
            if (ce == null) return;
            _lblPreviewInfo.ForeColor = _mutedColor;
            try
            {
                List<int> kept = ComputeOutputPages(ce);
                if (IsRemoveMode)
                {
                    int remCount = Math.Max(0, ce.TotalPages - kept.Count);
                    string keptRange = kept.Count > 0 ? ConversionEngine.FormatPageRanges(kept) : L.T("yok", "none");
                    _lblPreviewInfo.Text = string.Format(
                        L.T("3) {0} — {1} çıkarılacak · {2} kalacak ({3})", "3) {0} — {1} removed · {2} kept ({3})"),
                        ce.DisplayName, remCount, kept.Count, keptRange);
                }
                else
                {
                    _lblPreviewInfo.Text = string.Format("3) {0} — {1} {2}", ce.DisplayName, kept.Count, L.T("alınacak", "selected"));
                }
            }
            catch (Exception ex)
            {
                _lblPreviewInfo.ForeColor = Color.FromArgb(248, 113, 113);
                _lblPreviewInfo.Text = ex.Message;
            }
        }

        private void OnCropModeChanged()
        {
            if (_lblRangeTitle != null)
            {
                _lblRangeTitle.Text = IsRemoveMode
                    ? L.T("2) Çıkarılacak (silinecek) sayfalar (örn: 1-6):", "2) Pages to remove (e.g. 1-6):")
                    : L.T("2) Alınacak (korunacak) sayfalar (örn: 1-6):", "2) Pages to keep (e.g. 1-6):");
            }
            for (int i = 0; i < _entries.Count && i < _fileList.Items.Count; i++)
                _fileList.Items[i].SubItems[2].Text = FormatEntryListColumn(_entries[i]);
            if (_fileList.SelectedIndices.Count == 1)
                UpdatePreviewHeaderForEntry(_entries[_fileList.SelectedIndices[0]]);
            UpdateTotals();
        }

        private CropEntry LoadDocumentEntry(string path)
        {
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            if (ext == ".pdf")
            {
                int count = ConversionEngine.GetPdfPageCount(path);
                List<string> labels = new List<string>(count);
                for (int i = 1; i <= count; i++) labels.Add(L.T("Sayfa ", "Page ") + i);
                return new CropEntry
                {
                    OrigPath = path,
                    Kind = DocKind.Pdf,
                    TotalPages = count,
                    RangeText = IsRemoveMode ? "" : (count == 1 ? "1" : ("1-" + count)),
                    PageLabels = labels
                };
            }
            if (ext == ".pptx")
            {
                List<string> labels = ConversionEngine.GetPptxSlidesInfo(path);
                int count = Math.Max(1, labels.Count);
                return new CropEntry
                {
                    OrigPath = path,
                    Kind = DocKind.Pptx,
                    TotalPages = count,
                    RangeText = IsRemoveMode ? "" : (count == 1 ? "1" : ("1-" + count)),
                    PageLabels = labels
                };
            }
            if (ext == ".ppt")
            {
                string tmpPdf = ConvertOfficeToTempPdfSync(path);
                int count = ConversionEngine.GetPdfPageCount(tmpPdf);
                List<string> labels = new List<string>(count);
                for (int i = 1; i <= count; i++) labels.Add(L.T("Slayt ", "Slide ") + i);
                return new CropEntry
                {
                    OrigPath = path,
                    Kind = DocKind.Pptx,
                    PreviewPdfPath = tmpPdf,
                    TotalPages = count,
                    RangeText = IsRemoveMode ? "" : (count == 1 ? "1" : ("1-" + count)),
                    PageLabels = labels
                };
            }
            // Word (.docx / .doc / .rtf)
            string previewPdf = null;
            int wCount = 1;
            try
            {
                previewPdf = ConvertOfficeToTempPdfSync(path);
                wCount = Math.Max(1, ConversionEngine.GetPdfPageCount(previewPdf));
            }
            catch
            {
                previewPdf = null;
                wCount = Math.Max(1, ConversionEngine.GetDocxAppXmlPageCount(path));
            }
            List<string> wLabels = new List<string>(wCount);
            for (int i = 1; i <= wCount; i++) wLabels.Add(L.T("Sayfa ", "Page ") + i);
            return new CropEntry
            {
                OrigPath = path,
                Kind = DocKind.Word,
                PreviewPdfPath = previewPdf,
                TotalPages = wCount,
                RangeText = IsRemoveMode ? "" : (wCount == 1 ? "1" : ("1-" + wCount)),
                PageLabels = wLabels
            };
        }

        private string ConvertOfficeToTempPdfSync(string srcPath)
        {
            string tmpPdf = Path.Combine(Path.GetTempPath(), "cevirgec_crop_p_" + Guid.NewGuid().ToString("N") + ".pdf");
            string tracePath = Path.Combine(Path.GetTempPath(), "cevirgec_crop_iz_" + Guid.NewGuid().ToString("N"));
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = Application.ExecutablePath,
                Arguments = string.Format("-ofis {0} {1} pdf {2}", AppTools.QuoteArg(srcPath), AppTools.QuoteArg(tmpPdf), AppTools.QuoteArg(tracePath)),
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
                    if (_cancelRequested) { try { proc.Kill(); } catch { } CleanupTrace(tracePath, true); throw new OperationCanceledException(); }
                    if (DateTime.Now > deadline) { try { proc.Kill(); } catch { } CleanupTrace(tracePath, true); throw new Exception("Office 2 dakikada yanıt vermedi."); }
                    Thread.Sleep(80);
                }
                string err = "";
                try { errT.Wait(1500); if (errT.IsCompleted) err = (errT.Result ?? "").Trim(); } catch { }
                CleanupTrace(tracePath, false);
                if (proc.ExitCode != 0 || !File.Exists(tmpPdf))
                {
                    try { if (File.Exists(tmpPdf)) File.Delete(tmpPdf); } catch { }
                    throw new Exception(string.IsNullOrEmpty(err) ? "Belge PDF'ye aktarılamadı." : err);
                }
            }
            return tmpPdf;
        }

        private void MoveSelectedFile(int dir)
        {
            if (_busy || _fileList.SelectedIndices.Count != 1) return;
            int idx = _fileList.SelectedIndices[0];
            int target = idx + dir;
            if (target < 0 || target >= _entries.Count) return;

            CropEntry tmp = _entries[idx];
            _entries[idx] = _entries[target];
            _entries[target] = tmp;

            ListViewItem item = _fileList.Items[idx];
            _fileList.Items.RemoveAt(idx);
            _fileList.Items.Insert(target, item);
            item.Selected = true;
            item.Focused = true;
        }

        private void OnFileSelected()
        {
            _syncing = true;
            try
            {
                _chkPages.Items.Clear();
                ClearThumb();
                if (_fileList.SelectedIndices.Count != 1)
                {
                    _txtRange.Text = "";
                    _lblNav.Text = "- / -";
                    _btnLoadSlides.Visible = false;
                    _imgWrap.Visible = false;
                    _textWrap.Visible = true;
                    _lblPreviewInfo.ForeColor = _mutedColor;
                    _lblPreviewInfo.Text = L.T("3) Canlı sayfa ön izlemesi (soldan bir belge seçin):", "3) Live page preview (select a document on the left):");
                    _txtTextPreview.Text = L.T("Ön izleme için soldan bir belge seçin.", "Select a document on the left to preview.");
                    return;
                }

                CropEntry ce = _entries[_fileList.SelectedIndices[0]];
                _txtRange.Text = ce.RangeText;
                HashSet<int> sel = new HashSet<int>();
                if (!string.IsNullOrWhiteSpace(ce.RangeText))
                {
                    try { foreach (int p in ConversionEngine.ParsePageRanges(ce.RangeText, ce.TotalPages)) sel.Add(p); } catch { }
                }
                for (int i = 1; i <= ce.TotalPages; i++)
                {
                    string lbl = (ce.PageLabels != null && i - 1 < ce.PageLabels.Count) ? ce.PageLabels[i - 1] : ("Sayfa " + i);
                    _chkPages.Items.Add(lbl, sel.Contains(i));
                }
                if (_chkPages.Items.Count > 0) _chkPages.SelectedIndex = 0;

                bool isNativePptx = (ce.Kind == DocKind.Pptx && string.Equals(Path.GetExtension(ce.OrigPath), ".pptx", StringComparison.OrdinalIgnoreCase));
                _btnLoadSlides.Visible = isNativePptx;
                UpdatePreviewHeaderForEntry(ce);
            }
            finally { _syncing = false; }
            UpdateNavLabel();
            LoadSelectedPagePreview();
        }

        private void LoadSelectedPagePreview()
        {
            if (_fileList.SelectedIndices.Count != 1 || _chkPages.SelectedIndex < 0)
            {
                ClearThumb();
                return;
            }
            CropEntry ce = _entries[_fileList.SelectedIndices[0]];
            int pageIdx = _chkPages.SelectedIndex; // 0-based

            try
            {
                if (ce.Kind == DocKind.Pdf)
                {
                    Bitmap bmp = ConversionEngine.RenderPdfSinglePageThumbnail(ce.OrigPath, pageIdx, 960);
                    if (bmp != null) { ShowImagePreview(bmp); return; }
                }
                else if (ce.Kind == DocKind.Pptx)
                {
                    if (!string.IsNullOrEmpty(ce.SlidePreviewDir))
                    {
                        string png = Path.Combine(ce.SlidePreviewDir, string.Format("slayt_{0:D4}.png", pageIdx + 1));
                        if (File.Exists(png)) { ShowImagePreview(AppTools.LoadBitmapNoLock(png)); return; }
                    }
                    if (!string.IsNullOrEmpty(ce.PreviewPdfPath) && File.Exists(ce.PreviewPdfPath))
                    {
                        Bitmap bmp = ConversionEngine.RenderPdfSinglePageThumbnail(ce.PreviewPdfPath, pageIdx, 960);
                        if (bmp != null) { ShowImagePreview(bmp); return; }
                    }
                    if (pageIdx == 0 && string.Equals(Path.GetExtension(ce.OrigPath), ".pptx", StringComparison.OrdinalIgnoreCase))
                    {
                        Bitmap emb = ConversionEngine.ExtractPptxEmbeddedThumbnail(ce.OrigPath);
                        if (emb != null) { ShowImagePreview(emb); return; }
                    }
                    // Gorsel henuz yuklenmediyse slayt ozetini goster
                    ClearThumb();
                    _imgWrap.Visible = false;
                    _textWrap.Visible = true;
                    string sLabel = (ce.PageLabels != null && pageIdx < ce.PageLabels.Count) ? ce.PageLabels[pageIdx] : ("Slayt " + (pageIdx + 1));
                    _txtTextPreview.Text = sLabel + "\r\n\r\n" + L.T("Tüm slaytların gerçek görsel ön izlemelerini görmek için aşağıdaki 'Slaytları Önizle' düğmesine tıklayın.", "Click 'Preview Slides' below to render visual thumbnails for all slides.");
                    return;
                }
                else // Word
                {
                    if (!string.IsNullOrEmpty(ce.PreviewPdfPath) && File.Exists(ce.PreviewPdfPath))
                    {
                        Bitmap bmp = ConversionEngine.RenderPdfSinglePageThumbnail(ce.PreviewPdfPath, pageIdx, 960);
                        if (bmp != null) { ShowImagePreview(bmp); return; }
                    }
                    ClearThumb();
                    _imgWrap.Visible = false;
                    _textWrap.Visible = true;
                    _txtTextPreview.Text = ConversionEngine.GetWordPreviewText(ce.OrigPath);
                    return;
                }
            }
            catch { }
            ClearThumb();
        }

        private void ShowImagePreview(Bitmap bmp)
        {
            _textWrap.Visible = false;
            _imgWrap.Visible = true;
            Image old = _pbThumb.Image;
            _pbThumb.Image = bmp;
            if (old != null) old.Dispose();
        }

        private void ClearThumb()
        {
            if (_pbThumb != null && _pbThumb.Image != null)
            {
                Image old = _pbThumb.Image;
                _pbThumb.Image = null;
                old.Dispose();
            }
        }

        private async void LoadPptxSlidePreviewsAsync()
        {
            if (_busy || _fileList.SelectedIndices.Count != 1) return;
            CropEntry ce = _entries[_fileList.SelectedIndices[0]];
            if (ce.Kind != DocKind.Pptx || !string.Equals(Path.GetExtension(ce.OrigPath), ".pptx", StringComparison.OrdinalIgnoreCase)) return;

            SetBusy(true);
            _cancelRequested = false;
            _lblStatus.Text = L.T("PowerPoint slayt ön izlemeleri hazırlanıyor…", "Rendering PowerPoint slide previews…");
            string outDir = Path.Combine(Path.GetTempPath(), "cevirgec_crop_spv_" + Guid.NewGuid().ToString("N"));
            try
            {
                string errText = null;
                bool ok = await Task.Run(delegate
                {
                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = Application.ExecutablePath,
                        Arguments = string.Format("-pptx-oniz {0} {1} 900", AppTools.QuoteArg(ce.OrigPath), AppTools.QuoteArg(outDir)),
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
                            if (_cancelRequested) { try { proc.Kill(); } catch { } return false; }
                            if (DateTime.Now > deadline) { try { proc.Kill(); } catch { } errText = "PowerPoint zaman aşımına uğradı."; return false; }
                            Thread.Sleep(100);
                        }
                        try { errT.Wait(1500); if (errT.IsCompleted) errText = (errT.Result ?? "").Trim(); } catch { }
                        return proc.ExitCode == 0 && Directory.Exists(outDir);
                    }
                });

                if (IsDisposed) { try { if (Directory.Exists(outDir)) Directory.Delete(outDir, true); } catch { } return; }
                if (ok)
                {
                    if (!string.IsNullOrEmpty(ce.SlidePreviewDir))
                    {
                        try { if (Directory.Exists(ce.SlidePreviewDir)) Directory.Delete(ce.SlidePreviewDir, true); } catch { }
                    }
                    ce.SlidePreviewDir = outDir;
                    _lblStatus.Text = L.T("Tüm slayt ön izlemeleri hazır!", "All slide previews ready!");
                    LoadSelectedPagePreview();
                }
                else
                {
                    try { if (Directory.Exists(outDir)) Directory.Delete(outDir, true); } catch { }
                    if (!_cancelRequested)
                        DarkUi.ShowMessage(this, string.IsNullOrEmpty(errText) ? L.T("Slayt ön izlemeleri oluşturulamadı.", "Could not render slide previews.") : errText, "Sayfa Kırpma", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            finally
            {
                if (!IsDisposed) SetBusy(false);
            }
        }

        private void OnRangeTextChanged()
        {
            if (_syncing || _fileList.SelectedIndices.Count != 1) return;
            _syncing = true;
            try
            {
                int idx = _fileList.SelectedIndices[0];
                CropEntry ce = _entries[idx];
                ce.RangeText = _txtRange.Text.Trim();
                List<int> parsed = string.IsNullOrWhiteSpace(ce.RangeText)
                    ? new List<int>()
                    : ConversionEngine.ParsePageRanges(ce.RangeText, ce.TotalPages);
                HashSet<int> set = new HashSet<int>(parsed);
                for (int i = 0; i < _chkPages.Items.Count; i++)
                {
                    bool want = set.Contains(i + 1);
                    if (_chkPages.GetItemChecked(i) != want)
                        _chkPages.SetItemChecked(i, want);
                }
                _fileList.Items[idx].SubItems[2].Text = FormatEntryListColumn(ce);
                UpdatePreviewHeaderForEntry(ce);
            }
            catch (Exception ex)
            {
                _lblPreviewInfo.ForeColor = Color.FromArgb(248, 113, 113);
                _lblPreviewInfo.Text = ex.Message;
            }
            finally { _syncing = false; }
            UpdateTotals();
        }

        private void OnPageCheckChanged(int changedIdx, bool isChecked)
        {
            if (_syncing || _fileList.SelectedIndices.Count != 1) return;
            _syncing = true;
            try
            {
                int idx = _fileList.SelectedIndices[0];
                CropEntry ce = _entries[idx];
                int pg = changedIdx + 1;
                List<int> cur = new List<int>();
                try
                {
                    if (!string.IsNullOrWhiteSpace(ce.RangeText))
                        cur = ConversionEngine.ParsePageRanges(ce.RangeText, ce.TotalPages);
                }
                catch { }
                if (isChecked) { if (!cur.Contains(pg)) cur.Add(pg); }
                else cur.RemoveAll(delegate(int x) { return x == pg; });
                string fmt = ConversionEngine.FormatPageRanges(cur);
                ce.RangeText = fmt;
                _txtRange.Text = fmt;
                _fileList.Items[idx].SubItems[2].Text = FormatEntryListColumn(ce);
                UpdatePreviewHeaderForEntry(ce);
            }
            finally { _syncing = false; }
            UpdateTotals();
        }

        private void ApplyQuickSelection(int mode)
        {
            if (_busy || _fileList.SelectedIndices.Count != 1) return;
            _syncing = true;
            try
            {
                int idx = _fileList.SelectedIndices[0];
                CropEntry ce = _entries[idx];
                List<int> sel = new List<int>();
                for (int i = 0; i < _chkPages.Items.Count; i++)
                {
                    bool chk;
                    if (mode == 0) chk = true;
                    else if (mode == 1) chk = false;
                    else if (mode == 2) chk = ((i + 1) % 2 == 1);
                    else if (mode == 3) chk = ((i + 1) % 2 == 0);
                    else chk = !_chkPages.GetItemChecked(i); // Tersini sec
                    _chkPages.SetItemChecked(i, chk);
                    if (chk) sel.Add(i + 1);
                }
                string fmt = ConversionEngine.FormatPageRanges(sel);
                ce.RangeText = fmt;
                _txtRange.Text = fmt;
                _fileList.Items[idx].SubItems[2].Text = FormatEntryListColumn(ce);
                UpdatePreviewHeaderForEntry(ce);
            }
            finally { _syncing = false; }
            UpdateTotals();
        }

        private void ReverseCurrentRange()
        {
            if (_busy || _fileList.SelectedIndices.Count != 1) return;
            _syncing = true;
            try
            {
                int idx = _fileList.SelectedIndices[0];
                CropEntry ce = _entries[idx];
                List<int> cur = new List<int>();
                try { cur = ConversionEngine.ParsePageRanges(ce.RangeText, ce.TotalPages); } catch { }
                if (cur.Count == 0) return;
                cur.Reverse();
                string fmt = ConversionEngine.FormatPageRanges(cur);
                ce.RangeText = fmt;
                _txtRange.Text = fmt;
                _fileList.Items[idx].SubItems[2].Text = fmt;
            }
            finally { _syncing = false; }
            UpdateTotals();
        }

        private void ApplyCurrentRangeToAllEntries()
        {
            if (_busy || _entries.Count < 2) return;
            string expr = (_txtRange.Text ?? "").Trim();
            if (string.IsNullOrEmpty(expr))
            {
                DarkUi.ShowMessage(this, L.T("Önce bir sayfa aralığı yazın (ör. 1-3).", "Enter a page range first (e.g. 1-3)."), "Sayfa Kırpma");
                return;
            }
            int updated = 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                CropEntry ce = _entries[i];
                // Belge sayfa sayisina sigan kisimlari sec
                List<int> valid = new List<int>();
                string[] parts = expr.Split(new char[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string raw in parts)
                {
                    int dash = raw.IndexOf('-');
                    if (dash > 0)
                    {
                        int a, b;
                        if (int.TryParse(raw.Substring(0, dash), out a) && int.TryParse(raw.Substring(dash + 1), out b))
                        {
                            a = Math.Max(1, Math.Min(ce.TotalPages, a));
                            b = Math.Max(1, Math.Min(ce.TotalPages, b));
                            if (a <= b) { for (int p = a; p <= b; p++) valid.Add(p); }
                            else { for (int p = a; p >= b; p--) valid.Add(p); }
                        }
                    }
                    else
                    {
                        int n;
                        if (int.TryParse(raw, out n) && n >= 1 && n <= ce.TotalPages)
                            valid.Add(n);
                    }
                }
                if (valid.Count > 0)
                {
                    ce.RangeText = ConversionEngine.FormatPageRanges(valid);
                    _fileList.Items[i].SubItems[2].Text = FormatEntryListColumn(ce);
                    updated++;
                }
            }
            if (_fileList.SelectedIndices.Count == 1)
                UpdatePreviewHeaderForEntry(_entries[_fileList.SelectedIndices[0]]);
            UpdateTotals();
            _lblStatus.Text = string.Format(L.T("Aralık {0} belgeye uygulandı.", "Range applied to {0} documents."), updated);
        }

        private void StepPage(int delta)
        {
            if (_chkPages.Items.Count == 0) return;
            int idx = _chkPages.SelectedIndex;
            idx = idx < 0 ? 0 : Math.Max(0, Math.Min(_chkPages.Items.Count - 1, idx + delta));
            _chkPages.SelectedIndex = idx;
        }

        private void UpdateNavLabel()
        {
            if (_chkPages.Items.Count == 0 || _chkPages.SelectedIndex < 0) _lblNav.Text = "- / -";
            else _lblNav.Text = string.Format("{0} / {1}", _chkPages.SelectedIndex + 1, _chkPages.Items.Count);
        }

        private void UpdateTotals()
        {
            int totalKept = 0;
            foreach (CropEntry ce in _entries)
            {
                try { totalKept += ComputeOutputPages(ce).Count; } catch { }
            }
            _lblTotal.Text = string.Format(
                L.T("Toplam: {0} belge · {1} sayfa kalacak", "Total: {0} files · {1} pages kept"),
                _entries.Count, totalKept);
        }

        private void ShowZoomDialog()
        {
            if (_pbThumb.Image == null)
            {
                DarkUi.ShowMessage(this, L.T("Önce görsel ön izlemesi olan bir sayfa seçin.", "Select a page with a visual preview first."), "Sayfa Kırpma");
                return;
            }
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            using (Form d = new Form
            {
                Text = L.T("Tam Boy Sayfa Ön İzleme", "Full Page Preview"),
                ClientSize = new Size(Math.Min(1000, wa.Width - 60), Math.Min(700, wa.Height - 60)),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = _bgColor, ForeColor = _textColor, MinimizeBox = false, Icon = Icon
            })
            {
                PictureBox pb = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = _bgColor, Image = new Bitmap(_pbThumb.Image) };
                d.Controls.Add(pb);
                d.FormClosed += delegate { if (pb.Image != null) pb.Image.Dispose(); };
                d.Shown += delegate { NativeMethods.ApplyDarkTitleBar(d.Handle); };
                d.ShowDialog(this);
            }
        }

        // ==================== KIRPMA & DISA AKTARMA MOTORU ====================
        private async void ExecuteCropAsync()
        {
            if (_busy) return;
            if (_entries.Count == 0)
            {
                DarkUi.ShowMessage(this, L.T("Önce en az bir PDF, PowerPoint veya Word dosyası ekleyin.", "Add at least one PDF, PowerPoint, or Word file first."), "Sayfa Kırpma");
                return;
            }

            // Tum girislerin kalacak sayfalarini dogrula
            List<KeyValuePair<CropEntry, List<int>>> plan = new List<KeyValuePair<CropEntry, List<int>>>();
            foreach (CropEntry ce in _entries)
            {
                try
                {
                    List<int> pages = ComputeOutputPages(ce);
                    if (pages.Count > 0) plan.Add(new KeyValuePair<CropEntry, List<int>>(ce, pages));
                }
                catch (Exception ex)
                {
                    DarkUi.ShowMessage(this, ce.DisplayName + ": " + ex.Message, "Sayfa Kırpma", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
            if (plan.Count == 0)
            {
                DarkUi.ShowMessage(this,
                    IsRemoveMode
                        ? L.T("Tüm sayfaları silemezsiniz; çıktıda en az 1 sayfa kalmalı.", "You cannot remove all pages; at least 1 page must remain.")
                        : L.T("En az bir sayfa seçin.", "Select at least one page."),
                    "Sayfa Kırpma");
                return;
            }

            int outFmtIdx = _cbOutFormat.SelectedIndex; // 0=Ayni, 1=PDF, 2=PPTX, 3=DOCX, 4=PNG, 5=JPG, 6=WEBP
            bool combineSingle = (_cbBatchMode.SelectedIndex == 1 && outFmtIdx <= 3 && plan.Count > 1);
            string forcedDir = (_txtOutDir.Text ?? "").Trim();
            if (!string.IsNullOrEmpty(forcedDir) && !Directory.Exists(forcedDir))
            {
                DarkUi.ShowMessage(this, L.T("Seçili kayıt klasörü bulunamadı.", "Selected output folder was not found."), "Sayfa Kırpma");
                return;
            }

            // Tek dosyada birlestirme seciliyse ve "Ayni format" seciliyse ortak formati belirle
            string singleTargetPath = null;
            if (combineSingle || (plan.Count == 1 && outFmtIdx <= 3))
            {
                string ext = ResolveSingleOutputExtension(plan, outFmtIdx);
                if (ext == null)
                {
                    DarkUi.ShowMessage(this, L.T("Farklı belge türlerini tek dosyada birleştirmek için çıktı biçimini PDF veya PowerPoint seçin.", "To combine different document types into one file, choose PDF or PowerPoint as output format."), "Sayfa Kırpma", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                string defDir = !string.IsNullOrEmpty(forcedDir) ? forcedDir : Path.GetDirectoryName(plan[0].Key.OrigPath);
                string defBase = (plan.Count == 1)
                    ? (Path.GetFileNameWithoutExtension(plan[0].Key.OrigPath) + "_kirpilmis")
                    : "Kirpilmis_Birlesik";
                string suggested = Path.GetFileName(AppTools.UniquePath(defDir, defBase, ext, null));
                using (SaveFileDialog sfd = new SaveFileDialog
                {
                    Title = L.T("Kırpılmış çıktıyı kaydedin", "Save cropped output"),
                    InitialDirectory = defDir,
                    FileName = suggested,
                    Filter = string.Format("{0} (*.{1})|*.{1}", ext.ToUpperInvariant(), ext)
                })
                {
                    if (sfd.ShowDialog(this) != DialogResult.OK) return;
                    singleTargetPath = sfd.FileName;
                }
            }

            SetBusy(true);
            _cancelRequested = false;
            _progress.Maximum = 1000;
            _progress.Value = 0;

            int okCount = 0;
            string lastOut = null;
            List<string> errors = new List<string>();

            Action<string, int> report = delegate(string status, int pct)
            {
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) return;
                        _lblStatus.Text = status;
                        _progress.Value = Math.Max(0, Math.Min(1000, pct));
                    }));
                }
                catch { }
            };

            try
            {
                await Task.Run(delegate
                {
                    if (combineSingle && !string.IsNullOrEmpty(singleTargetPath))
                    {
                        string ext = Path.GetExtension(singleTargetPath).TrimStart('.').ToLowerInvariant();
                        ExportCombined(plan, ext, singleTargetPath, report);
                        okCount = plan.Count;
                        lastOut = singleTargetPath;
                    }
                    else
                    {
                        for (int i = 0; i < plan.Count; i++)
                        {
                            if (_cancelRequested) throw new OperationCanceledException();
                            CropEntry ce = plan[i].Key;
                            List<int> pages = plan[i].Value;
                            int basePct = (int)(i * 1000.0 / plan.Count);
                            report(string.Format(L.T("İşleniyor ({0}/{1}): {2}", "Processing ({0}/{1}): {2}"), i + 1, plan.Count, ce.DisplayName), basePct);

                            try
                            {
                                string outDir = !string.IsNullOrEmpty(forcedDir) ? forcedDir : Path.GetDirectoryName(ce.OrigPath);
                                string outPath = (plan.Count == 1 && !string.IsNullOrEmpty(singleTargetPath)) ? singleTargetPath : null;
                                string produced = ExportSingleDocument(ce, pages, outFmtIdx, outDir, outPath);
                                if (!string.IsNullOrEmpty(produced))
                                {
                                    okCount++;
                                    lastOut = produced;
                                }
                            }
                            catch (OperationCanceledException) { throw; }
                            catch (Exception ex) { errors.Add(ce.DisplayName + ": " + ex.Message); }
                        }
                    }
                });

                if (IsDisposed) return;
                _progress.Value = 1000;
                if (!string.IsNullOrEmpty(lastOut))
                {
                    _lastOutput = lastOut;
                    _btnOpenOut.Enabled = true;
                }
                if (errors.Count > 0)
                {
                    _lblStatus.Text = string.Format(L.T("Tamamlandı. Başarılı: {0} / {1}", "Done. Succeeded: {0} / {1}"), okCount, plan.Count);
                    DarkUi.ShowMessage(this, string.Format(L.T("İşlem tamamlandı. Başarılı: {0} / {1}\n\nHatalar:\n{2}", "Finished. Succeeded: {0} / {1}\n\nErrors:\n{2}"),
                        okCount, plan.Count, string.Join("\n\n", errors.ToArray())), "Sayfa Kırpma", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else
                {
                    _lblStatus.Text = L.T("Kırpma tamamlandı ✓", "Cropping completed ✓");
                    string msg = (plan.Count == 1 || combineSingle)
                        ? (L.T("Kırpılmış çıktı hazır:\n", "Cropped output ready:\n") + lastOut)
                        : string.Format(L.T("{0} belge başarıyla kırpıldı.\nSon çıktı:\n{1}", "{0} documents cropped successfully.\nLast output:\n{1}"), okCount, lastOut);
                    DarkUi.ShowMessage(this, msg, "Sayfa Kırpma", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed) { _lblStatus.Text = L.T("İptal edildi.", "Cancelled."); _progress.Value = 0; }
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    _lblStatus.Text = L.T("Hata oluştu.", "An error occurred.");
                    DarkUi.ShowMessage(this, ex.Message, "Sayfa Kırpma", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            finally
            {
                if (!IsDisposed)
                {
                    SetBusy(false);
                    NativeMethods.TrimWorkingSetLight();
                }
            }
        }

        private static string ResolveSingleOutputExtension(List<KeyValuePair<CropEntry, List<int>>> plan, int outFmtIdx)
        {
            if (outFmtIdx == 1) return "pdf";
            if (outFmtIdx == 2) return "pptx";
            if (outFmtIdx == 3) return "docx";
            if (outFmtIdx == 0)
            {
                DocKind firstKind = plan[0].Key.Kind;
                foreach (KeyValuePair<CropEntry, List<int>> kv in plan)
                    if (kv.Key.Kind != firstKind) return null;
                if (firstKind == DocKind.Pdf) return "pdf";
                if (firstKind == DocKind.Pptx) return "pptx";
                return "docx";
            }
            return null;
        }

        private string EnsurePdfForEntry(CropEntry ce, List<string> tempFilesToDelete)
        {
            if (ce.Kind == DocKind.Pdf) return ce.OrigPath;
            if (!string.IsNullOrEmpty(ce.PreviewPdfPath) && File.Exists(ce.PreviewPdfPath))
                return ce.PreviewPdfPath;
            string tmp = ConvertOfficeToTempPdfSync(ce.OrigPath);
            tempFilesToDelete.Add(tmp);
            return tmp;
        }

        private string ExportSingleDocument(CropEntry ce, List<int> pages, int outFmtIdx, string outDir, string explicitOutPath)
        {
            string targetExt;
            if (outFmtIdx == 0)
                targetExt = ce.Kind == DocKind.Pdf ? "pdf" : (ce.Kind == DocKind.Pptx ? "pptx" : "docx");
            else if (outFmtIdx == 1) targetExt = "pdf";
            else if (outFmtIdx == 2) targetExt = "pptx";
            else if (outFmtIdx == 3) targetExt = "docx";
            else if (outFmtIdx == 4) targetExt = "png";
            else if (outFmtIdx == 5) targetExt = "jpg";
            else targetExt = "webp";

            string stem = Path.GetFileNameWithoutExtension(ce.OrigPath);
            List<string> tempFiles = new List<string>();
            List<string> tempDirs = new List<string>();

            try
            {
                // 1) Gorsel cikti (PNG / JPG / WEBP)
                if (targetExt == "png" || targetExt == "jpg" || targetExt == "webp")
                {
                    string pdfSrc = EnsurePdfForEntry(ce, tempFiles);
                    string tmpCroppedPdf = Path.Combine(Path.GetTempPath(), "cevirgec_crop_sub_" + Guid.NewGuid().ToString("N") + ".pdf");
                    tempFiles.Add(tmpCroppedPdf);

                    List<ConversionEngine.OrderedMergeItem> order = new List<ConversionEngine.OrderedMergeItem>();
                    foreach (int pg in pages) order.Add(new ConversionEngine.OrderedMergeItem { path = pdfSrc, page = pg });
                    ConversionEngine.MergePdfsByExactOrder(order, tmpCroppedPdf);

                    string tmpImgDir = Path.Combine(Path.GetTempPath(), "cevirgec_crop_imgs_" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(tmpImgDir);
                    tempDirs.Add(tmpImgDir);

                    List<string> rendered = ConversionEngine.RenderPdfPages(tmpCroppedPdf, tmpImgDir, null, delegate { return _cancelRequested; });
                    string lastImg = null;
                    for (int i = 0; i < rendered.Count; i++)
                    {
                        if (_cancelRequested) throw new OperationCanceledException();
                        int origPageNo = i < pages.Count ? pages[i] : (i + 1);
                        string imgBase = string.Format("{0}_s{1:D2}", stem, origPageNo);
                        string dstImg = AppTools.UniquePath(outDir, imgBase, targetExt, null);
                        if (targetExt == "png")
                        {
                            File.Copy(rendered[i], dstImg, true);
                        }
                        else
                        {
                            string err;
                            string bg = targetExt == "jpg" ? "-background white -flatten " : "";
                            int rc = ConversionEngine.RunProcessSync(AppTools.Magick,
                                string.Format("{0} {1} {2}-quality 92 {3}", AppTools.MagickLimits(), AppTools.QuoteArg(rendered[i]), bg, AppTools.QuoteArg(AppTools.EscapeMagickOutPath(dstImg))),
                                out err);
                            if (rc != 0 || !File.Exists(dstImg)) throw new Exception("Görsel kaydedilemedi: " + err);
                        }
                        lastImg = dstImg;
                    }
                    return lastImg;
                }

                string outPath = !string.IsNullOrEmpty(explicitOutPath)
                    ? explicitOutPath
                    : AppTools.UniquePath(outDir, stem + "_kirpilmis", targetExt, null);

                // 2) PDF cikti (kayipsiz qpdf)
                if (targetExt == "pdf")
                {
                    string pdfSrc = EnsurePdfForEntry(ce, tempFiles);
                    List<ConversionEngine.OrderedMergeItem> order = new List<ConversionEngine.OrderedMergeItem>();
                    foreach (int pg in pages) order.Add(new ConversionEngine.OrderedMergeItem { path = pdfSrc, page = pg });
                    ConversionEngine.MergePdfsByExactOrder(order, outPath);
                    return outPath;
                }

                // 3) PowerPoint (.pptx) cikti
                if (targetExt == "pptx")
                {
                    if (ce.Kind == DocKind.Pptx && string.Equals(Path.GetExtension(ce.OrigPath), ".pptx", StringComparison.OrdinalIgnoreCase))
                    {
                        // Duzenlenebilir kayipsiz PowerPoint slayt kirpma!
                        ConversionEngine.PptxExactRequest req = new ConversionEngine.PptxExactRequest { exactOrder = new List<ConversionEngine.OrderedMergeItem>() };
                        foreach (int pg in pages) req.exactOrder.Add(new ConversionEngine.OrderedMergeItem { path = ce.OrigPath, page = pg });
                        RunOfficeWorkerSync("-birles-pptx", req, outPath);
                        return outPath;
                    }
                    // PDF / Word / PPT -> secili sayfalari 1920x1080 kaymasiz PPTX yap
                    string pdfSrc = EnsurePdfForEntry(ce, tempFiles);
                    string tmpSubPdf = Path.Combine(Path.GetTempPath(), "cevirgec_crop_p2p_" + Guid.NewGuid().ToString("N") + ".pdf");
                    tempFiles.Add(tmpSubPdf);
                    List<ConversionEngine.OrderedMergeItem> order = new List<ConversionEngine.OrderedMergeItem>();
                    foreach (int pg in pages) order.Add(new ConversionEngine.OrderedMergeItem { path = pdfSrc, page = pg });
                    ConversionEngine.MergePdfsByExactOrder(order, tmpSubPdf);

                    string tmpImgDir = Path.Combine(Path.GetTempPath(), "cevirgec_crop_p2pi_" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(tmpImgDir);
                    tempDirs.Add(tmpImgDir);
                    List<string> rendered = ConversionEngine.RenderPdfPages(tmpSubPdf, tmpImgDir, null, delegate { return _cancelRequested; });
                    ConversionEngine.CreatePptxFromImages(rendered, outPath);
                    return outPath;
                }

                // 4) Word (.docx) cikti
                if (targetExt == "docx")
                {
                    if (ce.Kind != DocKind.Word)
                        throw new Exception(L.T("DOCX çıktısı yalnızca Word belgelerinden doğrudan kırpılabilir. PDF/PPTX için PDF, PPTX veya Görsel seçin.", "DOCX export is supported directly from Word documents. Choose PDF, PPTX, or Images for PDF/PPTX."));
                    ConversionEngine.WordMergeSpec spec = new ConversionEngine.WordMergeSpec
                    {
                        items = new List<ConversionEngine.WordMergeItem> { new ConversionEngine.WordMergeItem { path = ce.OrigPath, pageRanges = ce.RangeText } },
                        exactOrder = new List<ConversionEngine.OrderedMergeItem>(),
                        pageBreak = true,
                        exportPdf = false
                    };
                    foreach (int pg in pages) spec.exactOrder.Add(new ConversionEngine.OrderedMergeItem { path = ce.OrigPath, page = pg });
                    RunOfficeWorkerSync("-birles-word", spec, outPath);
                    return outPath;
                }

                return null;
            }
            finally
            {
                foreach (string tf in tempFiles) try { if (File.Exists(tf)) File.Delete(tf); } catch { }
                foreach (string td in tempDirs) try { if (Directory.Exists(td)) Directory.Delete(td, true); } catch { }
            }
        }

        private void ExportCombined(List<KeyValuePair<CropEntry, List<int>>> plan, string ext, string outPath, Action<string, int> report)
        {
            List<string> tempFiles = new List<string>();
            List<string> tempDirs = new List<string>();
            try
            {
                if (ext == "pdf")
                {
                    List<ConversionEngine.OrderedMergeItem> all = new List<ConversionEngine.OrderedMergeItem>();
                    for (int i = 0; i < plan.Count; i++)
                    {
                        if (_cancelRequested) throw new OperationCanceledException();
                        report(string.Format(L.T("Hazırlanıyor ({0}/{1}): {2}", "Preparing ({0}/{1}): {2}"), i + 1, plan.Count, plan[i].Key.DisplayName), (int)(i * 700.0 / plan.Count));
                        string pdfSrc = EnsurePdfForEntry(plan[i].Key, tempFiles);
                        foreach (int pg in plan[i].Value)
                            all.Add(new ConversionEngine.OrderedMergeItem { path = pdfSrc, page = pg });
                    }
                    report(L.T("PDF birleştiriliyor…", "Merging PDF…"), 850);
                    ConversionEngine.MergePdfsByExactOrder(all, outPath);
                }
                else if (ext == "pptx")
                {
                    bool allNativePptx = true;
                    foreach (KeyValuePair<CropEntry, List<int>> kv in plan)
                        if (kv.Key.Kind != DocKind.Pptx || !string.Equals(Path.GetExtension(kv.Key.OrigPath), ".pptx", StringComparison.OrdinalIgnoreCase))
                            allNativePptx = false;

                    if (allNativePptx)
                    {
                        ConversionEngine.PptxExactRequest req = new ConversionEngine.PptxExactRequest { exactOrder = new List<ConversionEngine.OrderedMergeItem>() };
                        foreach (KeyValuePair<CropEntry, List<int>> kv in plan)
                            foreach (int pg in kv.Value)
                                req.exactOrder.Add(new ConversionEngine.OrderedMergeItem { path = kv.Key.OrigPath, page = pg });
                        report(L.T("PowerPoint sunumu oluşturuluyor…", "Creating PowerPoint presentation…"), 500);
                        RunOfficeWorkerSync("-birles-pptx", req, outPath);
                    }
                    else
                    {
                        List<ConversionEngine.OrderedMergeItem> all = new List<ConversionEngine.OrderedMergeItem>();
                        for (int i = 0; i < plan.Count; i++)
                        {
                            if (_cancelRequested) throw new OperationCanceledException();
                            report(string.Format(L.T("Hazırlanıyor ({0}/{1}): {2}", "Preparing ({0}/{1}): {2}"), i + 1, plan.Count, plan[i].Key.DisplayName), (int)(i * 400.0 / plan.Count));
                            string pdfSrc = EnsurePdfForEntry(plan[i].Key, tempFiles);
                            foreach (int pg in plan[i].Value)
                                all.Add(new ConversionEngine.OrderedMergeItem { path = pdfSrc, page = pg });
                        }
                        string tmpMerged = Path.Combine(Path.GetTempPath(), "cevirgec_crop_cp_" + Guid.NewGuid().ToString("N") + ".pdf");
                        tempFiles.Add(tmpMerged);
                        ConversionEngine.MergePdfsByExactOrder(all, tmpMerged);

                        string tmpImgDir = Path.Combine(Path.GetTempPath(), "cevirgec_crop_cpi_" + Guid.NewGuid().ToString("N"));
                        Directory.CreateDirectory(tmpImgDir);
                        tempDirs.Add(tmpImgDir);
                        report(L.T("Slaytlar oluşturuluyor…", "Rendering slides…"), 650);
                        List<string> rendered = ConversionEngine.RenderPdfPages(tmpMerged, tmpImgDir, null, delegate { return _cancelRequested; });
                        ConversionEngine.CreatePptxFromImages(rendered, outPath);
                    }
                }
                else if (ext == "docx")
                {
                    foreach (KeyValuePair<CropEntry, List<int>> kv in plan)
                        if (kv.Key.Kind != DocKind.Word)
                            throw new Exception(L.T("Tek DOCX çıktısı için tüm belgeler Word formatında olmalıdır.", "All files must be Word documents for single DOCX output."));
                    ConversionEngine.WordMergeSpec spec = new ConversionEngine.WordMergeSpec
                    {
                        items = new List<ConversionEngine.WordMergeItem>(),
                        exactOrder = new List<ConversionEngine.OrderedMergeItem>(),
                        pageBreak = true,
                        exportPdf = false
                    };
                    foreach (KeyValuePair<CropEntry, List<int>> kv in plan)
                    {
                        spec.items.Add(new ConversionEngine.WordMergeItem { path = kv.Key.OrigPath, pageRanges = kv.Key.RangeText });
                        foreach (int pg in kv.Value)
                            spec.exactOrder.Add(new ConversionEngine.OrderedMergeItem { path = kv.Key.OrigPath, page = pg });
                    }
                    report(L.T("Word belgesi oluşturuluyor…", "Building Word document…"), 500);
                    RunOfficeWorkerSync("-birles-word", spec, outPath);
                }
            }
            finally
            {
                foreach (string tf in tempFiles) try { if (File.Exists(tf)) File.Delete(tf); } catch { }
                foreach (string td in tempDirs) try { if (Directory.Exists(td)) Directory.Delete(td, true); } catch { }
            }
        }

        private void RunOfficeWorkerSync(string flag, object payload, string outPath)
        {
            string specPath = Path.Combine(Path.GetTempPath(), "cevirgec_cspec_" + Guid.NewGuid().ToString("N") + ".json");
            string tracePath = Path.Combine(Path.GetTempPath(), "cevirgec_ciz_" + Guid.NewGuid().ToString("N"));
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                File.WriteAllText(specPath, ser.Serialize(payload), new UTF8Encoding(false));
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = Application.ExecutablePath,
                    Arguments = string.Format("{0} {1} {2} {3}", flag, AppTools.QuoteArg(specPath), AppTools.QuoteArg(outPath), AppTools.QuoteArg(tracePath)),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    StandardErrorEncoding = Encoding.UTF8
                };
                using (Process proc = Process.Start(psi))
                {
                    Task<string> errT = proc.StandardError.ReadToEndAsync();
                    DateTime deadline = DateTime.Now.AddSeconds(180);
                    while (!proc.HasExited)
                    {
                        if (_cancelRequested) { try { proc.Kill(); } catch { } CleanupTrace(tracePath, true); throw new OperationCanceledException(); }
                        if (DateTime.Now > deadline) { try { proc.Kill(); } catch { } CleanupTrace(tracePath, true); throw new Exception("Microsoft Office yanıt vermedi."); }
                        Thread.Sleep(100);
                    }
                    string err = "";
                    try { errT.Wait(1500); if (errT.IsCompleted) err = (errT.Result ?? "").Trim(); } catch { }
                    CleanupTrace(tracePath, false);
                    if (proc.ExitCode != 0 || !File.Exists(outPath))
                        throw new Exception(string.IsNullOrEmpty(err) ? "Office işlemi başarısız oldu." : err);
                }
            }
            finally
            {
                try { if (File.Exists(specPath)) File.Delete(specPath); } catch { }
                CleanupTrace(tracePath, false);
            }
        }

        private static void CleanupTrace(string tracePath, bool forceKill)
        {
            if (string.IsNullOrEmpty(tracePath)) return;
            try
            {
                if (forceKill && File.Exists(tracePath))
                {
                    string[] lines = File.ReadAllLines(tracePath, Encoding.UTF8);
                    if (lines.Length > 0)
                    {
                        HashSet<int> oldPids = new HashSet<int>();
                        for (int i = 1; i < lines.Length; i++) { int pid; if (int.TryParse(lines[i], out pid)) oldPids.Add(pid); }
                        foreach (Process p in Process.GetProcessesByName(lines[0]))
                        {
                            try { if (!oldPids.Contains(p.Id) && p.MainWindowHandle == IntPtr.Zero) p.Kill(); } catch { }
                            p.Dispose();
                        }
                    }
                }
            }
            catch { }
            try { if (File.Exists(tracePath)) File.Delete(tracePath); } catch { }
            try { string d = tracePath + ".d"; if (Directory.Exists(d)) Directory.Delete(d, true); } catch { }
        }

        private static void CleanupEntry(CropEntry ce)
        {
            if (ce == null) return;
            if (!string.IsNullOrEmpty(ce.PreviewPdfPath))
            {
                try { if (File.Exists(ce.PreviewPdfPath)) File.Delete(ce.PreviewPdfPath); } catch { }
                ce.PreviewPdfPath = null;
            }
            if (!string.IsNullOrEmpty(ce.SlidePreviewDir))
            {
                try { if (Directory.Exists(ce.SlidePreviewDir)) Directory.Delete(ce.SlidePreviewDir, true); } catch { }
                ce.SlidePreviewDir = null;
            }
        }

        private void CleanupAllEntries()
        {
            foreach (CropEntry ce in _entries) CleanupEntry(ce);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ClearThumb();
                CleanupAllEntries();
            }
            base.Dispose(disposing);
        }
    }
}
