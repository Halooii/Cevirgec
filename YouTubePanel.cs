using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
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
    /// <summary>
    /// Ana pencereye entegre, tema uyumlu ve güvenlik sertleştirmeli YouTube HD MP4 / MP3 indirici bölümü.
    /// - Yalnızca doğrulanmış YouTube alan adlarını kabul eder (SSRF / komut enjeksiyonu korumalı)
    /// - yt-dlp.exe indirmesini resmi GitHub SHA2-256SUMS ile doğrular
    /// - Oyun / tam ekran modunda indirmeyi otomatik duraklatır
    /// </summary>
    internal sealed class YouTubePanel : UserControl
    {
        private sealed class YtQueueEntry
        {
            public string Url;
            public string VideoId;
            public string Title;
            public string Channel;
            public double DurationSec;
            public int FormatIndex; // 0=MP4 1080p, 1=MP4 720p, 2=MP4 En Yuksek HD, 3=MP3 320k, 4=MP3 192k
            public string OutputDir;
            public ListViewItem Row;
        }

        private readonly MainForm _owner;
        private readonly AppSettings _settings;

        private Panel _cardUrl, _cardOpts, _cardQueue, _urlWrap, _dirWrap;
        private TextBox _txtUrl, _txtOutDir;
        private Button _btnPaste, _btnFetch, _btnDownloadNow, _btnEnqueue, _btnPickDir, _btnOpenDir;
        private Button _btnCancel, _btnOpenLast, _btnClearQueue, _btnInstallYtDlp;
        private DarkComboBox _cbFormat;
        private CheckBox _chkAutoAdd;
        private PictureBox _pbThumb;
        private Label _lblMetaTitle, _lblMetaSub, _lblToolBanner, _lblProgressStatus;
        private Label _lblFmt, _lblDir;
        private ListView _queueList;
        private ImageList _rowImg;
        private DarkProgressBar _progress;
        private System.Windows.Forms.Timer _urlDebounceTimer;

        private readonly Queue<YtQueueEntry> _queue = new Queue<YtQueueEntry>();
        private Process _activeProc;
        private YtQueueEntry _activeEntry;
        private bool _isDownloading;
        private bool _isFetching;
        private bool _cancelRequested;
        private bool _gamePaused;
        private string _lastDownloadedPath;
        private string _lastFetchedUrl = "";
        private string _lastFetchedTitle = "";
        private string _lastFetchedChannel = "";
        private double _lastFetchedDuration;
        private string _lastPreviewVideoId = "";
        private string _previewDurationBadge = "";
        private int _thumbLoadGen;

        public bool IsBusy { get { return _isDownloading || _isFetching; } }

        private static readonly string[] FormatLabels = new string[] {
            "MP4 Video — Full HD (1080p · H.264/AAC)",
            "MP4 Video — HD (720p · H.264/AAC)",
            "MP4 Video — En Yüksek Kalite (4K / 2K / HD)",
            "MP3 Ses — Yüksek Kalite (320 kbps + Kapak)",
            "MP3 Ses — Standart (192 kbps + Kapak)"
        };

        private static readonly string[] FormatShortTags = new string[] {
            "MP4 1080p HD",
            "MP4 720p HD",
            "MP4 En Yüksek",
            "MP3 320 kbps",
            "MP3 192 kbps"
        };

        public YouTubePanel(MainForm owner, AppSettings settings)
        {
            _owner = owner;
            _settings = settings;

            SuspendLayout();
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            Size = new Size(912, 570);
            BackColor = DarkUi.Bg;
            ForeColor = DarkUi.Text;
            Font = new Font("Segoe UI", 9.3f);

            BuildUi();
            LoadSettings();
            ApplyTheme();
            RefreshToolStatus();
            ResumeLayout(true);
            LayoutAll();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutAll();
        }

        private void LayoutAll()
        {
            if (_cardUrl == null || _cardOpts == null || _cardQueue == null) return;
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            if (w < 300 || h < 260) return;

            int pad = 12;
            int cw = w - pad * 2;

            // 1) Ust kart: Baglanti + Onizleme (MP4 / MP3 kapak gorseli dahil)
            int hUrl = 172;
            _cardUrl.SetBounds(pad, 6, cw, hUrl);
            _btnInstallYtDlp.SetBounds(cw - 148, 5, 136, 24);
            _lblToolBanner.SetBounds(250, 7, Math.Max(80, cw - 406), 20);

            int urlBtnFetchW = 98;
            int urlBtnPasteW = 86;
            _btnFetch.SetBounds(cw - 12 - urlBtnFetchW, 34, urlBtnFetchW, 30);
            _btnPaste.SetBounds(_btnFetch.Left - 8 - urlBtnPasteW, 34, urlBtnPasteW, 30);
            _urlWrap.SetBounds(12, 34, Math.Max(120, _btnPaste.Left - 20), 30);

            _pbThumb.SetBounds(12, 72, 160, 90);
            _lblMetaTitle.SetBounds(184, 74, Math.Max(120, cw - 196), 28);
            _lblMetaSub.SetBounds(184, 104, Math.Max(120, cw - 196), 58);

            // 2) Orta kart: Bicim, Klasor Sec + Indir Dugmesi
            int hOpts = 110;
            _cardOpts.SetBounds(pad, _cardUrl.Bottom + 8, cw, hOpts);
            _lblFmt.SetBounds(12, 35, 96, 22);
            int cbW = Math.Min(330, Math.Max(220, cw / 2 - 120));
            _cbFormat.SetBounds(110, 32, cbW, 26);
            _chkAutoAdd.SetBounds(_cbFormat.Right + 14, 34, Math.Max(140, cw - (_cbFormat.Right + 26)), 22);

            _lblDir.SetBounds(12, 72, 96, 22);
            int btnDlW = 122;
            int btnEnqW = 86;
            int btnOpenW = 88;
            int btnPickW = 96;
            _btnDownloadNow.SetBounds(cw - 12 - btnDlW, 66, btnDlW, 32);
            _btnEnqueue.SetBounds(_btnDownloadNow.Left - 8 - btnEnqW, 68, btnEnqW, 28);
            _btnOpenDir.SetBounds(_btnEnqueue.Left - 8 - btnOpenW, 68, btnOpenW, 28);
            _btnPickDir.SetBounds(_btnOpenDir.Left - 6 - btnPickW, 68, btnPickW, 28);
            _dirWrap.SetBounds(110, 68, Math.Max(100, _btnPickDir.Left - 118), 28);

            // 3) Alt kart: Kuyruk & Canli Ilerleme
            int qTop = _cardOpts.Bottom + 8;
            int hQueue = Math.Max(140, h - qTop - 8);
            _cardQueue.SetBounds(pad, qTop, cw, hQueue);

            int btnY = hQueue - 40;
            _btnCancel.SetBounds(cw - 12 - 90, btnY, 90, 30);
            _btnOpenLast.SetBounds(_btnCancel.Left - 8 - 124, btnY, 124, 30);
            _btnClearQueue.SetBounds(_btnOpenLast.Left - 8 - 88, btnY, 88, 30);
            _lblProgressStatus.SetBounds(12, btnY, Math.Max(100, _btnClearQueue.Left - 20), 30);

            _progress.SetBounds(12, btnY - 14, Math.Max(100, cw - 24), 8);
            _queueList.SetBounds(12, 32, Math.Max(100, cw - 24), Math.Max(48, _progress.Top - 40));

            if (_queueList.Columns.Count == 3 && _queueList.ClientSize.Width > 320)
            {
                int w1 = 126;
                int w2 = 210;
                _queueList.Columns[0].Width = Math.Max(120, _queueList.ClientSize.Width - w1 - w2 - 4);
                _queueList.Columns[1].Width = w1;
                _queueList.Columns[2].Width = w2;
            }
        }

        private Panel MakeCard(int x, int y, int w, int h, string title)
        {
            Panel p = new Panel();
            p.SetBounds(x, y, w, h);
            p.Tag = "card";
            p.BackColor = DarkUi.Surface;
            p.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen border = new Pen(DarkUi.Border, 1f))
                    e.Graphics.DrawRectangle(border, 0, 0, p.Width - 1, p.Height - 1);
            };
            Label lbl = new Label
            {
                Text = title,
                Font = new Font("Segoe UI Semibold", 9.4f),
                ForeColor = DarkUi.Accent,
                Tag = "accent",
                Bounds = new Rectangle(12, 7, 236, 20)
            };
            p.Controls.Add(lbl);
            Controls.Add(p);
            return p;
        }

        private Button MakeBtn(Control parent, int x, int y, int w, int h, string text)
        {
            Button b = new Button
            {
                Text = text,
                Bounds = new Rectangle(x, y, w, h),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                BackColor = DarkUi.ListBg,
                ForeColor = DarkUi.Text
            };
            b.FlatAppearance.BorderSize = 0;
            b.Paint += delegate(object s, PaintEventArgs e)
            {
                if (b.Enabled) return;
                Color disBg = DarkUi.Blend(DarkUi.Bg, DarkUi.Surface, 0.55);
                using (SolidBrush br = new SolidBrush(disBg))
                    e.Graphics.FillRectangle(br, b.ClientRectangle);
                TextRenderer.DrawText(e.Graphics, b.Text, b.Font,
                    b.ClientRectangle, DarkUi.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            };
            b.EnabledChanged += delegate { b.Invalidate(); };
            b.Resize += delegate { DarkUi.ApplyRounded(b, 8); };
            DarkUi.ApplyRounded(b, 8);
            parent.Controls.Add(b);
            return b;
        }

        private void BuildUi()
        {
            // Üst Kart: YouTube Bağlantısı + Ön İzleme
            _cardUrl = MakeCard(12, 6, 888, 148, "YouTube Bağlantısı (HD MP4 / MP3)");

            _lblToolBanner = new Label
            {
                Bounds = new Rectangle(250, 7, 480, 20),
                TextAlign = ContentAlignment.MiddleRight,
                Font = new Font("Segoe UI", 8.2f),
                Tag = "muted"
            };
            _cardUrl.Controls.Add(_lblToolBanner);

            _btnInstallYtDlp = MakeBtn(_cardUrl, 740, 5, 136, 24, "yt-dlp Bul / Kur");
            _btnInstallYtDlp.Font = new Font("Segoe UI Semibold", 8.2f);
            _btnInstallYtDlp.Click += delegate { OpenYtDlpSetupGuide(); };

            _txtUrl = new TextBox();
            _txtUrl.Font = new Font("Segoe UI", 9.5f);
            _urlWrap = DarkUi.WrapTextBox(_txtUrl);
            _urlWrap.Dock = DockStyle.None;
            _urlWrap.SetBounds(12, 34, 670, 30);
            _cardUrl.Controls.Add(_urlWrap);

            _btnPaste = MakeBtn(_cardUrl, 690, 34, 86, 30, "Yapıştır");
            _btnPaste.Click += delegate
            {
                try
                {
                    if (Clipboard.ContainsText())
                    {
                        string t = (Clipboard.GetText() ?? "").Trim();
                        _txtUrl.Text = t;
                        if (AppTools.IsValidYouTubeUrl(t)) TriggerInstantPreview(t, true);
                    }
                }
                catch { }
            };

            _btnFetch = MakeBtn(_cardUrl, 782, 34, 98, 30, "Bilgi Getir");
            _btnFetch.Click += delegate { FetchVideoInfoAsync(); };

            _urlDebounceTimer = new System.Windows.Forms.Timer { Interval = 350 };
            _urlDebounceTimer.Tick += delegate
            {
                _urlDebounceTimer.Stop();
                string u = (_txtUrl.Text ?? "").Trim();
                if (AppTools.IsValidYouTubeUrl(u)) TriggerInstantPreview(u, false);
            };
            _txtUrl.TextChanged += delegate
            {
                if (_urlDebounceTimer != null)
                {
                    _urlDebounceTimer.Stop();
                    _urlDebounceTimer.Start();
                }
            };
            _txtUrl.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    FetchVideoInfoAsync();
                }
            };

            // Video / MP3 kapak önizleme kutusu (format & süre rozeti ile)
            _pbThumb = new PictureBox
            {
                Bounds = new Rectangle(12, 72, 160, 90),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = DarkUi.ListBg
            };
            _pbThumb.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                using (Pen p = new Pen(DarkUi.Border))
                    g.DrawRectangle(p, 0, 0, _pbThumb.Width - 1, _pbThumb.Height - 1);

                if (_pbThumb.Image == null)
                {
                    using (Font pf = new Font("Segoe UI Semibold", 8.2f))
                        TextRenderer.DrawText(g, "MP4 / MP3\nKapak Önizleme", pf,
                            _pbThumb.ClientRectangle, DarkUi.Muted,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    return;
                }

                // Sol ust kosede secili bicim rozeti (MP4 1080p / MP3 320k)
                int fIdx = (_cbFormat != null && _cbFormat.SelectedIndex >= 0 && _cbFormat.SelectedIndex < FormatShortTags.Length)
                    ? _cbFormat.SelectedIndex : 0;
                string fTag = FormatShortTags[fIdx];
                using (Font bf = new Font("Segoe UI Semibold", 7.3f))
                {
                    Size sz = TextRenderer.MeasureText(fTag, bf);
                    Rectangle pill = new Rectangle(4, 4, sz.Width + 6, 16);
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(205, 14, 18, 30)))
                        g.FillRectangle(br, pill);
                    TextRenderer.DrawText(g, fTag, bf, pill, fIdx >= 3 ? DarkUi.Cyan : DarkUi.Accent,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

                    if (!string.IsNullOrEmpty(_previewDurationBadge))
                    {
                        Size dsz = TextRenderer.MeasureText(_previewDurationBadge, bf);
                        Rectangle dpill = new Rectangle(_pbThumb.Width - dsz.Width - 10, _pbThumb.Height - 20, dsz.Width + 6, 16);
                        using (SolidBrush dbr = new SolidBrush(Color.FromArgb(215, 0, 0, 0)))
                            g.FillRectangle(dbr, dpill);
                        TextRenderer.DrawText(g, _previewDurationBadge, bf, dpill, Color.White,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    }
                }
            };
            _cardUrl.Controls.Add(_pbThumb);

            _lblMetaTitle = new Label
            {
                Bounds = new Rectangle(148, 72, 726, 24),
                Font = new Font("Segoe UI Semibold", 10.0f),
                AutoEllipsis = true,
                Text = "YouTube video bağlantısını yapıştırıp 'Bilgi Getir' veya doğrudan 'HD İndir' düğmesine basın."
            };
            _cardUrl.Controls.Add(_lblMetaTitle);

            _lblMetaSub = new Label
            {
                Bounds = new Rectangle(148, 98, 726, 42),
                Font = new Font("Segoe UI", 8.5f),
                Tag = "muted",
                Text = "Güvenli mod: Yalnızca resmi YouTube bağlantıları kabul edilir. Videolar HD (1080p/720p) H.264 MP4 veya 320 kbps MP3 olarak indirilir."
            };
            _cardUrl.Controls.Add(_lblMetaSub);

            // Orta Kart: Biçim, Klasör Seç ve İndir
            _cardOpts = MakeCard(12, 162, 888, 110, "İndirme Ayarları & Kayıt Yeri");

            _lblFmt = new Label { Text = "Biçim / Kalite:", Bounds = new Rectangle(12, 35, 96, 22), Tag = "muted" };
            _cardOpts.Controls.Add(_lblFmt);

            _cbFormat = new DarkComboBox();
            _cbFormat.Bounds = new Rectangle(110, 32, 330, 26);
            _cbFormat.Items.AddRange(FormatLabels);
            _cbFormat.SelectedIndex = 0;
            _cbFormat.SelectedIndexChanged += delegate
            {
                if (_settings != null) { _settings.ytFormat = Math.Max(0, _cbFormat.SelectedIndex); _settings.Save(); }
                if (_pbThumb != null) _pbThumb.Invalidate();
            };
            _cardOpts.Controls.Add(_cbFormat);

            _chkAutoAdd = new CheckBox
            {
                Text = "İndirdikten sonra dönüştürücü listesine ekle",
                Bounds = new Rectangle(454, 34, 418, 22)
            };
            _chkAutoAdd.CheckedChanged += delegate
            {
                if (_settings != null) { _settings.ytAutoAdd = _chkAutoAdd.Checked; _settings.Save(); }
            };
            _cardOpts.Controls.Add(_chkAutoAdd);

            _lblDir = new Label { Text = "Kayıt klasörü:", Bounds = new Rectangle(12, 72, 96, 22), Tag = "muted" };
            _cardOpts.Controls.Add(_lblDir);

            _txtOutDir = new TextBox { ReadOnly = true };
            _dirWrap = DarkUi.WrapTextBox(_txtOutDir);
            _dirWrap.Dock = DockStyle.None;
            _dirWrap.SetBounds(110, 68, 340, 28);
            _cardOpts.Controls.Add(_dirWrap);

            _btnPickDir = MakeBtn(_cardOpts, 456, 68, 96, 28, "Klasör Seç…");
            _btnPickDir.Click += delegate
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog { SelectedPath = ResolveOutputDir() })
                {
                    if (fbd.ShowDialog(this) == DialogResult.OK)
                    {
                        _txtOutDir.Text = fbd.SelectedPath;
                        if (_settings != null) { _settings.ytOutDir = fbd.SelectedPath; _settings.Save(); }
                    }
                }
            };

            _btnOpenDir = MakeBtn(_cardOpts, 558, 68, 88, 28, "Klasörü Aç");
            _btnOpenDir.Click += delegate
            {
                string dir = ResolveOutputDir();
                try { Directory.CreateDirectory(dir); } catch { }
                AppTools.OpenExplorerSelect(dir);
            };

            _btnEnqueue = MakeBtn(_cardOpts, 654, 68, 86, 28, "+ Kuyruğa");
            _btnEnqueue.Click += delegate { AddCurrentUrlToQueue(false); };

            _btnDownloadNow = MakeBtn(_cardOpts, 748, 66, 122, 32, "HD İndir");
            _btnDownloadNow.Font = new Font("Segoe UI Semibold", 9.8f);
            _btnDownloadNow.Tag = "primary";
            _btnDownloadNow.Click += delegate { AddCurrentUrlToQueue(true); };

            // Alt Kart: İndirme Kuyruğu & Canlı İlerleme
            _cardQueue = MakeCard(12, 280, 888, 282, "İndirme Kuyruğu & Durum");

            _queueList = new ListView
            {
                Bounds = new Rectangle(12, 32, 864, 180),
                View = View.Details,
                FullRowSelect = true,
                ShowItemToolTips = true,
                BorderStyle = BorderStyle.None,
                BackColor = DarkUi.ListBg,
                ForeColor = DarkUi.Text,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            _queueList.Columns.Add("Video / Bağlantı", 470);
            _queueList.Columns.Add("Biçim", 126);
            _queueList.Columns.Add("Durum / İlerleme", 210);
            _rowImg = new ImageList { ImageSize = new Size(1, 26) };
            _queueList.SmallImageList = _rowImg;
            _queueList.SelectedIndexChanged += delegate
            {
                if (_queueList.SelectedItems.Count == 1)
                {
                    YtQueueEntry qe = _queueList.SelectedItems[0].Tag as YtQueueEntry;
                    if (qe != null && !string.IsNullOrEmpty(qe.VideoId))
                    {
                        _lblMetaTitle.Text = string.IsNullOrWhiteSpace(qe.Title) ? qe.Url : qe.Title;
                        _previewDurationBadge = qe.DurationSec > 0 ? AppTools.FormatMediaDuration(qe.DurationSec) : "";
                        string ch = string.IsNullOrWhiteSpace(qe.Channel) ? "YouTube" : qe.Channel;
                        _lblMetaSub.Text = string.Format("Seçili kuyruk öğesi · {0} · {1}", FormatShortTags[qe.FormatIndex], ch);
                        LoadThumbnailByVideoIdAsync(qe.VideoId, null);
                    }
                }
            };
            DarkUi.ApplyDarkScrollbar(_queueList);
            _cardQueue.Controls.Add(_queueList);

            _progress = new DarkProgressBar
            {
                Bounds = new Rectangle(12, 224, 864, 8),
                Maximum = 1000,
                Value = 0
            };
            _cardQueue.Controls.Add(_progress);

            _lblProgressStatus = new Label
            {
                Bounds = new Rectangle(12, 240, 520, 30),
                TextAlign = ContentAlignment.MiddleLeft,
                Tag = "muted",
                Text = "Hazır. İndirilen videolar HD kalitede kaydedilir."
            };
            _cardQueue.Controls.Add(_lblProgressStatus);

            _btnClearQueue = MakeBtn(_cardQueue, 550, 240, 88, 30, "Temizle");
            _btnClearQueue.Click += delegate
            {
                if (_isDownloading) return;
                _queue.Clear();
                _queueList.Items.Clear();
                _progress.Value = 0;
                _lblProgressStatus.Text = "Kuyruk temizlendi.";
            };

            _btnOpenLast = MakeBtn(_cardQueue, 646, 240, 124, 30, "Klasörde Göster");
            _btnOpenLast.Enabled = false;
            _btnOpenLast.Click += delegate
            {
                if (!string.IsNullOrEmpty(_lastDownloadedPath) && File.Exists(_lastDownloadedPath))
                    AppTools.OpenExplorerSelect(_lastDownloadedPath);
            };

            _btnCancel = MakeBtn(_cardQueue, 778, 240, 90, 30, "İptal Et");
            _btnCancel.Enabled = false;
            _btnCancel.Click += delegate { CancelAll(); };
        }

        private void LoadSettings()
        {
            if (_settings == null) return;
            _cbFormat.SelectedIndex = Math.Max(0, Math.Min(FormatLabels.Length - 1, _settings.ytFormat));
            _chkAutoAdd.Checked = _settings.ytAutoAdd;
            _txtOutDir.Text = ResolveOutputDir();
        }

        private string ResolveOutputDir()
        {
            if (_settings != null && !string.IsNullOrWhiteSpace(_settings.ytOutDir) && Directory.Exists(_settings.ytOutDir))
                return _settings.ytOutDir;
            if (_owner != null && !string.IsNullOrWhiteSpace(_owner.OutputFolder) && Directory.Exists(_owner.OutputFolder))
                return _owner.OutputFolder;
            return AppTools.GetDownloadsCevirgecDir();
        }

        public void ApplyLanguage()
        {
            L.ApplyToControl(this);
            RefreshToolStatus();
            Invalidate(true);
        }

        public void RefreshToolStatus()
        {
            bool hasYt = !string.IsNullOrEmpty(AppTools.YtDlp) && File.Exists(AppTools.YtDlp);
            bool hasFf = !string.IsNullOrEmpty(AppTools.Ffmpeg) && File.Exists(AppTools.Ffmpeg);
            if (hasYt && hasFf)
            {
                _lblToolBanner.Text = L.T("yt-dlp: hazır  ·  FFmpeg: hazır (HD birleştirme aktif)", "yt-dlp: ready  ·  FFmpeg: ready (HD muxing active)");
                _lblToolBanner.ForeColor = DarkUi.Cyan;
                _btnInstallYtDlp.Text = L.T("Araçları Yenile", "Refresh Tools");
            }
            else if (hasYt)
            {
                _lblToolBanner.Text = L.T("yt-dlp: hazır  ·  FFmpeg eksik (Araclari-Kur.cmd ile kurun)", "yt-dlp: ready  ·  FFmpeg missing (run Araclari-Kur.cmd)");
                _lblToolBanner.ForeColor = Color.FromArgb(251, 191, 36);
                _btnInstallYtDlp.Text = L.T("Araçları Yenile", "Refresh Tools");
            }
            else
            {
                _lblToolBanner.Text = L.T("yt-dlp bulunamadı — Araclari-Kur.cmd ile kurun veya seçin →", "yt-dlp not found — run Araclari-Kur.cmd or browse →");
                _lblToolBanner.ForeColor = Color.FromArgb(251, 191, 36);
                _btnInstallYtDlp.Text = L.T("yt-dlp Bul / Kur", "Find / Install yt-dlp");
            }
        }

        public void ApplyTheme()
        {
            BackColor = DarkUi.Bg;
            ForeColor = DarkUi.Text;

            foreach (Control c in Controls)
            {
                Panel card = c as Panel;
                if (card != null && Convert.ToString(card.Tag) == "card")
                {
                    card.BackColor = DarkUi.Surface;
                    card.Invalidate();
                    foreach (Control ch in card.Controls)
                    {
                        if (ch is Label)
                        {
                            string tg = Convert.ToString(ch.Tag);
                            if (ch == _lblToolBanner) continue;
                            ch.ForeColor = tg == "accent" ? DarkUi.Accent : (tg == "muted" ? DarkUi.Muted : DarkUi.Text);
                        }
                        else if (ch is CheckBox)
                        {
                            ch.ForeColor = DarkUi.Text;
                            ch.BackColor = DarkUi.Surface;
                        }
                        else if (ch is Button)
                        {
                            Button b = (Button)ch;
                            if (Convert.ToString(b.Tag) == "primary")
                            {
                                b.BackColor = DarkUi.Accent;
                                b.ForeColor = DarkUi.Current.AccentText;
                            }
                            else
                            {
                                b.BackColor = DarkUi.ListBg;
                                b.ForeColor = DarkUi.Text;
                            }
                        }
                        else if (ch is ComboBox)
                        {
                            ch.BackColor = DarkUi.Surface;
                            ch.ForeColor = DarkUi.Text;
                            ch.Invalidate();
                        }
                    }
                }
            }

            if (_urlWrap != null) { _urlWrap.BackColor = DarkUi.ListBg; _urlWrap.Invalidate(); }
            if (_dirWrap != null) { _dirWrap.BackColor = DarkUi.ListBg; _dirWrap.Invalidate(); }
            if (_txtUrl != null) { _txtUrl.BackColor = DarkUi.ListBg; _txtUrl.ForeColor = DarkUi.Text; }
            if (_txtOutDir != null) { _txtOutDir.BackColor = DarkUi.ListBg; _txtOutDir.ForeColor = DarkUi.Text; }
            if (_pbThumb != null) { _pbThumb.BackColor = DarkUi.ListBg; _pbThumb.Invalidate(); }
            if (_queueList != null)
            {
                _queueList.BackColor = DarkUi.ListBg;
                _queueList.ForeColor = DarkUi.Text;
                DarkUi.ApplyDarkScrollbar(_queueList);
            }
            if (_progress != null) { _progress.BackColor = DarkUi.ListBg; _progress.Invalidate(); }
            RefreshToolStatus();
        }

        public void ApplyRamSaverMode(bool enabled)
        {
            if (_urlDebounceTimer != null)
                _urlDebounceTimer.Interval = enabled ? 550 : 350;
            if (enabled && !Visible && !IsBusy)
                TrimMemoryForRamSaver();
        }

        public void TrimMemoryForRamSaver()
        {
            if (IsDisposed || IsBusy) return;
            try
            {
                if (_pbThumb != null && _pbThumb.Image != null)
                {
                    Image old = _pbThumb.Image;
                    _pbThumb.Image = null;
                    old.Dispose();
                    _lastPreviewVideoId = "";
                }
            }
            catch { }
        }

        public void SetGamePaused(bool paused)
        {
            _gamePaused = paused;
            if (paused)
            {
                if (_activeProc != null)
                {
                    try { if (!_activeProc.HasExited) _activeProc.PriorityClass = ProcessPriorityClass.Idle; } catch { }
                }
                if (_isDownloading && !IsDisposed)
                {
                    _lblProgressStatus.Text = "Duraklatıldı: oyun / tam ekran açık. Çıkınca devam edecek.";
                }
            }
            else
            {
                if (_activeProc != null)
                {
                    try { if (!_activeProc.HasExited) _activeProc.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                }
                if (!_isDownloading && _queue.Count > 0 && !_cancelRequested)
                {
                    StartNextDownload();
                }
            }
        }

        public void CancelAll()
        {
            _cancelRequested = true;
            _queue.Clear();
            Process p = _activeProc;
            if (p != null)
            {
                try { if (!p.HasExited) p.Kill(); } catch { }
            }
            if (!IsDisposed)
            {
                _lblProgressStatus.Text = "İndirme iptal edildi.";
                _btnCancel.Enabled = false;
            }
        }

        /// <summary>
        /// Antivirüs uyumlu araç bulma/kurulum yönlendirmesi (uygulama içinden .exe indirmez).
        /// </summary>
        private void OpenYtDlpSetupGuide()
        {
            AppTools.Discover();
            RefreshToolStatus();
            if (!string.IsNullOrEmpty(AppTools.YtDlp) && File.Exists(AppTools.YtDlp))
            {
                _lblProgressStatus.Text = "yt-dlp bulundu: " + AppTools.YtDlp;
                return;
            }

            string installerCmd = Path.Combine(AppTools.AppDir, "Araclari-Kur.cmd");
            string msg = "YouTube HD MP4 / MP3 indirmek için açık kaynak 'yt-dlp.exe' gereklidir.\n\n"
                + "• Otomatik ve SHA-256 doğrulamalı kurulum için uygulama klasöründeki 'Araclari-Kur.cmd' dosyasını çalıştırın.\n"
                + "• Veya bilgisayarınızda zaten yt-dlp.exe varsa 'Evet' diyerek seçebilirsiniz.";
            DialogResult dr = DarkUi.ShowMessage(this, msg, "yt-dlp Kurulumu", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Information);
            if (dr == DialogResult.Yes)
            {
                using (OpenFileDialog ofd = new OpenFileDialog
                {
                    Title = "yt-dlp.exe dosyasını seçin",
                    Filter = "yt-dlp.exe|yt-dlp.exe|Tüm Çalıştırılabilirler|*.exe"
                })
                {
                    if (ofd.ShowDialog(this) == DialogResult.OK && File.Exists(ofd.FileName))
                    {
                        AppTools.YtDlp = ofd.FileName;
                        RefreshToolStatus();
                        _lblProgressStatus.Text = "yt-dlp seçildi: " + ofd.FileName;
                    }
                }
            }
            else if (dr == DialogResult.No && File.Exists(installerCmd))
            {
                AppTools.OpenExplorerSelect(installerCmd);
            }
        }

        private static byte[] SafeHttpsDownloadImageBytes(string url, long maxBytes)
        {
            AppTools.EnableSecureTls();
            string cur = url;
            for (int hop = 0; hop < 5; hop++)
            {
                if (!AppTools.IsSafePublicUrl(cur))
                    throw new Exception("Güvenli olmayan URL engellendi.");
                Uri u = new Uri(cur);
                if (u.Scheme != Uri.UriSchemeHttps)
                    throw new Exception("Yalnızca HTTPS bağlantısına izin verilir.");

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(cur);
                req.Timeout = 20000;
                req.AllowAutoRedirect = false;
                req.UserAgent = "Cevirgec/3.4";
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    int code = (int)resp.StatusCode;
                    if (code >= 300 && code < 400)
                    {
                        string loc = resp.Headers["Location"];
                        if (string.IsNullOrEmpty(loc)) throw new Exception("Geçersiz yönlendirme.");
                        Uri nextUri;
                        if (!Uri.TryCreate(u, loc, out nextUri)) throw new Exception("Geçersiz yönlendirme adresi.");
                        cur = nextUri.AbsoluteUri;
                        continue;
                    }
                    string ct = resp.ContentType ?? "";
                    if (!ct.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                        throw new Exception("Görsel olmayan yanıt reddedildi.");
                    if (resp.ContentLength > maxBytes)
                        throw new Exception("Görsel boyut sınırını aşıyor.");

                    using (Stream rs = resp.GetResponseStream())
                    using (MemoryStream ms = new MemoryStream())
                    {
                        byte[] buf = new byte[32768];
                        long total = 0;
                        int read;
                        while ((read = rs.Read(buf, 0, buf.Length)) > 0)
                        {
                            total += read;
                            if (total > maxBytes) throw new Exception("Görsel boyut sınırını aşıyor.");
                            ms.Write(buf, 0, read);
                        }
                        return ms.ToArray();
                    }
                }
            }
            throw new Exception("Çok fazla yönlendirme.");
        }

        public static string ExtractYouTubeVideoId(string rawUrl)
        {
            if (string.IsNullOrWhiteSpace(rawUrl)) return null;
            Uri uri;
            if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out uri)) return null;
            string host = (uri.Host ?? "").ToLowerInvariant();
            string path = (uri.AbsolutePath ?? "").Trim('/');

            // youtu.be/<id>
            if (host == "youtu.be" || host == "www.youtu.be")
            {
                string first = path.Split('/')[0];
                if (Regex.IsMatch(first, @"^[a-zA-Z0-9_-]{11}$")) return first;
            }
            // youtube.com/watch?v=<id>
            Match qm = Regex.Match(uri.Query ?? "", @"[?&]v=([a-zA-Z0-9_-]{11})(?:&|$)");
            if (qm.Success) return qm.Groups[1].Value;
            // youtube.com/shorts/<id>, /embed/<id>, /live/<id>
            Match pm = Regex.Match(path, @"^(?:shorts|embed|live|v)/([a-zA-Z0-9_-]{11})(?:/|$)", RegexOptions.IgnoreCase);
            if (pm.Success) return pm.Groups[1].Value;
            return null;
        }

        private async void TriggerInstantPreview(string url, bool alsoFetchDeep)
        {
            string vid = ExtractYouTubeVideoId(url);
            if (string.IsNullOrEmpty(vid))
            {
                if (alsoFetchDeep) FetchVideoInfoAsync();
                return;
            }
            if (vid == _lastPreviewVideoId && _pbThumb.Image != null && !alsoFetchDeep)
                return;

            _lastPreviewVideoId = vid;
            _previewDurationBadge = "";
            LoadThumbnailByVideoIdAsync(vid, null);

            // Hizli oEmbed (resmi YouTube JSON, ~150 ms, yt-dlp beklemeden baslik + kanal getirir)
            try
            {
                string title = "";
                string author = "";
                await Task.Run(delegate
                {
                    string oembedUrl = "https://www.youtube.com/oembed?url=" + Uri.EscapeDataString("https://www.youtube.com/watch?v=" + vid) + "&format=json";
                    byte[] raw = SafeHttpsDownloadJsonBytes(oembedUrl, 128 * 1024);
                    string json = Encoding.UTF8.GetString(raw);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Dictionary<string, object> d = ser.Deserialize<Dictionary<string, object>>(json);
                    if (d != null)
                    {
                        if (d.ContainsKey("title") && d["title"] != null) title = d["title"].ToString();
                        if (d.ContainsKey("author_name") && d["author_name"] != null) author = d["author_name"].ToString();
                    }
                });
                if (!IsDisposed && !string.IsNullOrWhiteSpace(title) && _lastPreviewVideoId == vid)
                {
                    _lastFetchedUrl = url;
                    _lastFetchedTitle = title;
                    _lastFetchedChannel = author;
                    _lastFetchedDuration = 0;
                    _lblMetaTitle.Text = title;
                    string modeLabel = (_cbFormat != null && _cbFormat.SelectedIndex >= 3) ? "MP3 Ses + Gömülü Kapak" : "HD MP4 Video";
                    _lblMetaSub.Text = string.Format("Kanal: {0}   ·   Hazır ({1})\r\nSüre ve tam kalite bilgisi için 'Bilgi Getir' veya doğrudan 'HD İndir' düğmesine basın.",
                        string.IsNullOrWhiteSpace(author) ? "YouTube" : author, modeLabel);
                }
            }
            catch { }

            if (alsoFetchDeep && !string.IsNullOrEmpty(AppTools.YtDlp) && File.Exists(AppTools.YtDlp))
                FetchVideoInfoAsync();
        }

        private static byte[] SafeHttpsDownloadJsonBytes(string url, long maxBytes)
        {
            AppTools.EnableSecureTls();
            if (!AppTools.IsSafePublicUrl(url)) throw new Exception("Güvenli olmayan URL.");
            Uri parsed = new Uri(url);
            if (parsed.Scheme != Uri.UriSchemeHttps || !string.Equals(parsed.Host, "www.youtube.com", StringComparison.OrdinalIgnoreCase))
                throw new Exception("Yalnızca resmi HTTPS YouTube uç noktasına izin verilir.");
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(parsed);
            req.Timeout = 10000;
            req.AllowAutoRedirect = false;
            req.UserAgent = "Cevirgec/3.4";
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream rs = resp.GetResponseStream())
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[16384];
                long total = 0;
                int read;
                while ((read = rs.Read(buf, 0, buf.Length)) > 0)
                {
                    total += read;
                    if (total > maxBytes) throw new Exception("Yanıt çok büyük.");
                    ms.Write(buf, 0, read);
                }
                return ms.ToArray();
            }
        }

        private async void FetchVideoInfoAsync()
        {
            if (_isFetching) return;
            string url = (_txtUrl.Text ?? "").Trim();
            if (!AppTools.IsValidYouTubeUrl(url))
            {
                DarkUi.ShowMessage(this, "Lütfen geçerli bir YouTube bağlantısı girin.\nÖrnek: https://www.youtube.com/watch?v=...",
                    "Geçersiz Bağlantı", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string vid = ExtractYouTubeVideoId(url);
            if (!string.IsNullOrEmpty(vid))
            {
                _lastPreviewVideoId = vid;
                LoadThumbnailByVideoIdAsync(vid, null);
            }
            if (string.IsNullOrEmpty(AppTools.YtDlp) || !File.Exists(AppTools.YtDlp))
            {
                OpenYtDlpSetupGuide();
                return;
            }

            _isFetching = true;
            _btnFetch.Enabled = false;
            _btnFetch.Text = "Alınıyor…";
            if (string.IsNullOrEmpty(_lastFetchedTitle) || _lastFetchedUrl != url)
                _lblMetaTitle.Text = "Video bilgileri alınıyor…";
            _lblMetaSub.Text = "YouTube üst verisi sorgulanıyor (lütfen bekleyin)…";

            try
            {
                string title = "";
                string channel = "";
                double dur = 0;
                string thumbUrl = "";
                string ytId = vid ?? "";

                await Task.Run(delegate
                {
                    string jsArg = BuildJsRuntimeArg();
                    string stdout, stderr;
                    string baseArgs = "--no-config --no-exec --no-playlist --no-warnings --socket-timeout 20 --skip-download --dump-single-json " + jsArg;
                    int rc = ConversionEngine.RunProcessSync(AppTools.YtDlp, baseArgs + "-- " + AppTools.QuoteArg(url), out stdout, out stderr);
                    if (rc != 0 || string.IsNullOrWhiteSpace(stdout))
                    {
                        // Alternatif istemci ile otomatik yeniden dene (HTTP 403 / SABR / EJS yedegi)
                        rc = ConversionEngine.RunProcessSync(AppTools.YtDlp,
                            baseArgs + "--extractor-args \"youtube:player_client=default,web_safari,ios\" -- " + AppTools.QuoteArg(url), out stdout, out stderr);
                    }
                    if (rc != 0 || string.IsNullOrWhiteSpace(stdout))
                        throw new Exception(ExtractYtDlpError(stderr, rc));

                    JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
                    Dictionary<string, object> info = ser.Deserialize<Dictionary<string, object>>(stdout);
                    if (info == null) throw new Exception("Video üst verisi ayrıştırılamadı.");

                    if (info.ContainsKey("id") && info["id"] != null && string.IsNullOrEmpty(ytId)) ytId = info["id"].ToString();
                    if (info.ContainsKey("title") && info["title"] != null) title = info["title"].ToString();
                    if (info.ContainsKey("uploader") && info["uploader"] != null) channel = info["uploader"].ToString();
                    else if (info.ContainsKey("channel") && info["channel"] != null) channel = info["channel"].ToString();
                    if (info.ContainsKey("duration") && info["duration"] != null)
                        double.TryParse(info["duration"].ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out dur);
                    if (info.ContainsKey("thumbnail") && info["thumbnail"] != null) thumbUrl = info["thumbnail"].ToString();
                });

                if (IsDisposed) return;
                _lastFetchedUrl = url;
                _lastFetchedTitle = title;
                _lastFetchedChannel = channel;
                _lastFetchedDuration = dur;
                _previewDurationBadge = dur > 0 ? AppTools.FormatMediaDuration(dur) : "";
                _lblMetaTitle.Text = string.IsNullOrWhiteSpace(title) ? url : title;
                string durTxt = dur > 0 ? AppTools.FormatMediaDuration(dur) : "Bilinmiyor";
                _lblMetaSub.Text = string.Format("Kanal: {0}   ·   Süre: {1}\r\nKapak ön izlemesi hazır! İstediğiniz HD MP4 veya MP3 biçimini seçip indirebilirsiniz.",
                    string.IsNullOrWhiteSpace(channel) ? "YouTube" : channel, durTxt);

                LoadThumbnailByVideoIdAsync(ytId, thumbUrl);
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    if (string.IsNullOrEmpty(_lastFetchedTitle) || _lastFetchedUrl != url)
                        _lblMetaTitle.Text = "Video bilgisi alınamadı.";
                    string msg = ex.Message;
                    if (msg.Length > 260) msg = msg.Substring(0, 260) + "…";
                    _lblMetaSub.Text = msg;
                }
            }
            finally
            {
                _isFetching = false;
                if (!IsDisposed)
                {
                    _btnFetch.Enabled = true;
                    _btnFetch.Text = "Bilgi Getir";
                    _pbThumb.Invalidate();
                }
            }
        }

        private async void LoadThumbnailByVideoIdAsync(string videoId, string fallbackUrl)
        {
            int gen = Interlocked.Increment(ref _thumbLoadGen);
            List<string> candidates = new List<string>();
            if (!string.IsNullOrEmpty(videoId) && Regex.IsMatch(videoId, @"^[a-zA-Z0-9_-]{11}$"))
            {
                // Saf JPEG kapak adresleri (.NET GDI+ WebP acamadigi icin her zaman JPEG kullan!)
                candidates.Add("https://i.ytimg.com/vi/" + videoId + "/hqdefault.jpg");
                candidates.Add("https://i.ytimg.com/vi/" + videoId + "/mqdefault.jpg");
                candidates.Add("https://i.ytimg.com/vi/" + videoId + "/sddefault.jpg");
            }
            if (!string.IsNullOrEmpty(fallbackUrl) && AppTools.IsSafePublicUrl(fallbackUrl) &&
                !fallbackUrl.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
            {
                candidates.Add(fallbackUrl);
            }
            if (candidates.Count == 0) return;

            try
            {
                Bitmap bmp = await Task.Run(delegate
                {
                    foreach (string url in candidates)
                    {
                        try
                        {
                            byte[] data = SafeHttpsDownloadImageBytes(url, 5 * 1024 * 1024);
                            if (data == null || data.Length < 512) continue;
                            using (MemoryStream ms = new MemoryStream(data, false))
                            using (Image img = Image.FromStream(ms, false, false))
                            {
                                // 16:9 siyah letterbox seritlerini kirparak temiz kapak uret (RAM tasarruf modunda 160x90)
                                int tw = AppSettings.LowRamModeEnabled ? 160 : 320;
                                int th = AppSettings.LowRamModeEnabled ? 90 : 180;
                                Bitmap small = new Bitmap(tw, th);
                                using (Graphics g = Graphics.FromImage(small))
                                {
                                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                    g.Clear(Color.Black);
                                    double srcAsp = (double)img.Width / Math.Max(1, img.Height);
                                    double dstAsp = (double)tw / th;
                                    RectangleF srcRect;
                                    if (srcAsp < dstAsp - 0.1)
                                    {
                                        // 4:3 hqdefault.jpg ust/alt siyah bantlarini kirp -> tam 16:9
                                        float cropH = (float)(img.Width / dstAsp);
                                        float cropY = (img.Height - cropH) * 0.5f;
                                        srcRect = new RectangleF(0, Math.Max(0, cropY), img.Width, Math.Min(img.Height, cropH));
                                    }
                                    else
                                    {
                                        srcRect = new RectangleF(0, 0, img.Width, img.Height);
                                    }
                                    g.DrawImage(img, new RectangleF(0, 0, tw, th), srcRect, GraphicsUnit.Pixel);
                                }
                                return small;
                            }
                        }
                        catch { }
                    }
                    return null;
                });

                if (bmp == null) return;
                if (IsDisposed || gen != _thumbLoadGen) { bmp.Dispose(); return; }
                Image old = _pbThumb.Image;
                _pbThumb.Image = bmp;
                if (old != null) old.Dispose();
                _pbThumb.Invalidate();
            }
            catch { }
        }

        private void AddCurrentUrlToQueue(bool startImmediately)
        {
            string url = (_txtUrl.Text ?? "").Trim();
            if (!AppTools.IsValidYouTubeUrl(url))
            {
                DarkUi.ShowMessage(this, "Lütfen geçerli bir YouTube bağlantısı girin.\nÖrnek: https://www.youtube.com/watch?v=...",
                    "Geçersiz Bağlantı", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (string.IsNullOrEmpty(AppTools.YtDlp) || !File.Exists(AppTools.YtDlp))
            {
                OpenYtDlpSetupGuide();
                return;
            }
            if (string.IsNullOrEmpty(AppTools.Ffmpeg) || !File.Exists(AppTools.Ffmpeg))
            {
                DarkUi.ShowMessage(this, "HD MP4 (1080p ses+görüntü birleştirme) ve MP3 dönüşümü için FFmpeg gerekli.\nKlasördeki 'Araclari-Kur.cmd' dosyasını çalıştırın.",
                    "FFmpeg Eksik", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string outDir = ResolveOutputDir();
            try { Directory.CreateDirectory(outDir); }
            catch (Exception ex)
            {
                DarkUi.ShowMessage(this, "Kayıt klasörü oluşturulamadı:\n" + ex.Message, "YouTube İndirici");
                return;
            }

            int fmtIdx = Math.Max(0, Math.Min(FormatLabels.Length - 1, _cbFormat.SelectedIndex));
            string vid = ExtractYouTubeVideoId(url);
            bool sameFetched = string.Equals(url, _lastFetchedUrl, StringComparison.OrdinalIgnoreCase);
            string displayTitle = (sameFetched && !string.IsNullOrWhiteSpace(_lastFetchedTitle))
                ? _lastFetchedTitle : url;

            if (!string.IsNullOrEmpty(vid)) LoadThumbnailByVideoIdAsync(vid, null);

            ListViewItem row = new ListViewItem(displayTitle);
            row.SubItems.Add(FormatShortTags[fmtIdx]);
            row.SubItems.Add("Sırada");
            row.ToolTipText = url;

            YtQueueEntry entry = new YtQueueEntry
            {
                Url = url,
                VideoId = vid,
                Title = displayTitle,
                Channel = sameFetched ? _lastFetchedChannel : "",
                DurationSec = sameFetched ? _lastFetchedDuration : 0,
                FormatIndex = fmtIdx,
                OutputDir = outDir,
                Row = row
            };
            row.Tag = entry;
            _queueList.Items.Add(row);
            _queue.Enqueue(entry);
            _txtUrl.Text = "";

            if (startImmediately || !_isDownloading)
            {
                _cancelRequested = false;
                if (!_isDownloading) StartNextDownload();
            }
        }

        private static string BuildJsRuntimeArg()
        {
            try
            {
                string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string userProf = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

                string deno = AppTools.FindInPath("deno.exe");
                if (string.IsNullOrEmpty(deno))
                {
                    string d2 = Path.Combine(userProf, @".deno\bin\deno.exe");
                    if (File.Exists(d2)) deno = d2;
                }
                if (!string.IsNullOrEmpty(deno) && File.Exists(deno))
                    return "--js-runtimes " + AppTools.QuoteArg("deno:" + deno) + " ";

                string node = AppTools.FindInPath("node.exe");
                if (string.IsNullOrEmpty(node))
                {
                    string[] cands = new string[] {
                        Path.Combine(pf, @"nodejs\node.exe"),
                        Path.Combine(localApp, @"Programs\nodejs\node.exe")
                    };
                    foreach (string c in cands) { if (File.Exists(c)) { node = c; break; } }
                }
                if (!string.IsNullOrEmpty(node) && File.Exists(node))
                    return "--js-runtimes " + AppTools.QuoteArg("node:" + node) + " ";

                string bun = AppTools.FindInPath("bun.exe");
                if (!string.IsNullOrEmpty(bun) && File.Exists(bun))
                    return "--js-runtimes " + AppTools.QuoteArg("bun:" + bun) + " ";
            }
            catch { }
            return "";
        }

        private static string ExtractYtDlpError(string rawStderr, int exitCode)
        {
            if (string.IsNullOrWhiteSpace(rawStderr))
                return L.T("Video indirilemedi (çıkış kodu: ", "Download failed (exit code: ") + exitCode + ").";
            string[] lines = rawStderr.Replace("\r\n", "\n").Split('\n');
            List<string> errLines = new List<string>();
            foreach (string l in lines)
            {
                string t = l.Trim();
                if (t.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
                    errLines.Add(t);
            }
            string picked = errLines.Count > 0 ? string.Join("\n", errLines.ToArray()) : rawStderr.Trim();
            if (picked.Length > 500) picked = picked.Substring(0, 500) + "…";
            return picked;
        }

        private string BuildYtDlpArguments(YtQueueEntry entry, bool fallbackMode)
        {
            string ffDir = Path.GetDirectoryName(AppTools.Ffmpeg);
            string outTemplate = Path.Combine(entry.OutputDir, "%(title).120B [%(id)s].%(ext)s");
            StringBuilder sb = new StringBuilder();
            sb.Append("--no-config --no-exec --no-playlist --no-warnings --newline --progress --windows-filenames ");
            sb.Append("--retries 5 --fragment-retries 5 --retry-sleep 2 --socket-timeout 25 ");
            sb.Append(BuildJsRuntimeArg());
            if (fallbackMode)
                sb.Append("--extractor-args \"youtube:player_client=default,web_safari,ios\" ");
            sb.Append("--ffmpeg-location ").Append(AppTools.QuoteArg(ffDir)).Append(' ');
            sb.Append("--print after_move:filepath ");

            switch (entry.FormatIndex)
            {
                case 0: // MP4 Full HD 1080p
                    if (fallbackMode)
                        sb.Append("-f \"bv*[height<=1080]+ba/bv*+ba/b\" --merge-output-format mp4 ");
                    else
                        sb.Append("-f \"bestvideo[height<=1080]+bestaudio/best[height<=1080]/best\" -S \"res:1080,vcodec:h264,acodec:aac,ext:mp4:m4a\" --merge-output-format mp4 ");
                    break;
                case 1: // MP4 HD 720p
                    if (fallbackMode)
                        sb.Append("-f \"bv*[height<=720]+ba/bv*+ba/b\" --merge-output-format mp4 ");
                    else
                        sb.Append("-f \"bestvideo[height<=720]+bestaudio/best[height<=720]/best\" -S \"res:720,vcodec:h264,acodec:aac,ext:mp4:m4a\" --merge-output-format mp4 ");
                    break;
                case 2: // MP4 En Yuksek HD / 2K / 4K
                    if (fallbackMode)
                        sb.Append("-f \"bv*+ba/b\" --merge-output-format mp4 ");
                    else
                        sb.Append("-f \"bestvideo+bestaudio/best\" -S \"vcodec:h264,acodec:aac,ext:mp4:m4a\" --merge-output-format mp4 ");
                    break;
                case 3: // MP3 320 kbps
                    if (fallbackMode)
                        sb.Append("-f \"ba/b\" -x --audio-format mp3 --audio-quality 0 --add-metadata ");
                    else
                        sb.Append("-f \"bestaudio/best\" -x --audio-format mp3 --audio-quality 0 --embed-thumbnail --convert-thumbnails jpg --add-metadata ");
                    break;
                default: // MP3 192 kbps
                    if (fallbackMode)
                        sb.Append("-f \"ba/b\" -x --audio-format mp3 --audio-quality 192K --add-metadata ");
                    else
                        sb.Append("-f \"bestaudio/best\" -x --audio-format mp3 --audio-quality 192K --embed-thumbnail --convert-thumbnails jpg --add-metadata ");
                    break;
            }

            sb.Append("-o ").Append(AppTools.QuoteArg(outTemplate)).Append(" -- ").Append(AppTools.QuoteArg(entry.Url));
            return sb.ToString();
        }

        private int RunSingleYtDlpAttempt(YtQueueEntry entry, bool fallbackMode, out string finalFile, out string errText)
        {
            finalFile = null;
            StringBuilder errBuf = new StringBuilder();
            int exitCode = -1;

            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = AppTools.YtDlp,
                Arguments = BuildYtDlpArguments(entry, fallbackMode),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using (Process proc = Process.Start(psi))
            {
                _activeProc = proc;
                try { proc.PriorityClass = _gamePaused ? ProcessPriorityClass.Idle : ProcessPriorityClass.BelowNormal; } catch { }
                if (_owner != null) _owner.AttachToJobThrottle(proc);

                Task errReader = Task.Run(delegate
                {
                    try
                    {
                        string line;
                        while ((line = proc.StandardError.ReadLine()) != null)
                        {
                            // ERROR satirlarini her zaman koru, uyarilarla tasma yapma
                            if (line.IndexOf("ERROR:", StringComparison.OrdinalIgnoreCase) >= 0 || errBuf.Length < 4000)
                                errBuf.AppendLine(line);
                        }
                    }
                    catch { }
                });

                string outLine;
                while ((outLine = proc.StandardOutput.ReadLine()) != null)
                {
                    string trimmed = outLine.Trim();
                    if (trimmed.Length == 0) continue;

                    Match pm = Regex.Match(trimmed, @"\[download\]\s+(\d+(?:\.\d+)?)%(?:.*?at\s+(\S+))?(?:.*?ETA\s+(\S+))?");
                    if (pm.Success)
                    {
                        double pct;
                        if (double.TryParse(pm.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out pct))
                        {
                            string spd = pm.Groups[2].Success ? pm.Groups[2].Value : "";
                            string eta = pm.Groups[3].Success ? pm.Groups[3].Value : "";
                            ReportProgress(entry, pct, spd, eta);
                        }
                    }
                    else if (trimmed.StartsWith("[Merger]", StringComparison.OrdinalIgnoreCase)
                        || trimmed.StartsWith("[ExtractAudio]", StringComparison.OrdinalIgnoreCase))
                    {
                        ReportStage(entry, L.T("HD birleştiriliyor / dönüştürülüyor…", "Muxing / converting HD…"));
                    }
                    else if (File.Exists(trimmed) && AppTools.IsPathInsideDirectory(trimmed, entry.OutputDir))
                    {
                        finalFile = trimmed;
                    }
                }

                proc.WaitForExit();
                try { errReader.Wait(1500); } catch { }
                exitCode = proc.ExitCode;
                _activeProc = null;
            }

            if (exitCode == 0 && (string.IsNullOrEmpty(finalFile) || !File.Exists(finalFile)) && !string.IsNullOrEmpty(entry.VideoId))
            {
                try
                {
                    string extWant = (entry.FormatIndex >= 3) ? ".mp3" : ".mp4";
                    string[] matches = Directory.GetFiles(entry.OutputDir, "*[" + entry.VideoId + "]*" + extWant);
                    if (matches.Length > 0) finalFile = matches[0];
                }
                catch { }
            }

            errText = ExtractYtDlpError(errBuf.ToString(), exitCode);
            return exitCode;
        }

        private async void StartNextDownload()
        {
            if (_isDownloading || _cancelRequested) return;
            if (_gamePaused)
            {
                _lblProgressStatus.Text = L.T("Duraklatıldı: oyun / tam ekran açık. Çıkınca indirme başlayacak.", "Paused: fullscreen game active. Download will resume automatically.");
                return;
            }
            if (_queue.Count == 0)
            {
                _btnCancel.Enabled = false;
                _btnClearQueue.Enabled = true;
                NativeMethods.TrimWorkingSet();
                return;
            }

            YtQueueEntry entry = _queue.Dequeue();
            _activeEntry = entry;
            _isDownloading = true;
            _btnCancel.Enabled = true;
            _btnClearQueue.Enabled = false;
            _progress.Value = 0;
            entry.Row.SubItems[2].Text = L.T("Başlatılıyor…", "Starting…");
            _lblProgressStatus.Text = L.T("İndiriliyor: ", "Downloading: ") + entry.Title;

            string finalFile = null;
            string errText = "";
            int exitCode = -1;

            try
            {
                await Task.Run(delegate
                {
                    exitCode = RunSingleYtDlpAttempt(entry, false, out finalFile, out errText);
                    if (exitCode != 0 && !_cancelRequested)
                    {
                        // 2. otomatik deneme: android_vr/tv yedek istemcisi + guvenli format secimi
                        ReportStage(entry, L.T("Alternatif istemci deneniyor…", "Trying fallback client…"));
                        string fbFile, fbErr;
                        int fbCode = RunSingleYtDlpAttempt(entry, true, out fbFile, out fbErr);
                        if (fbCode == 0)
                        {
                            exitCode = 0;
                            finalFile = fbFile;
                            errText = "";
                        }
                        else if (!string.IsNullOrWhiteSpace(fbErr))
                        {
                            errText = fbErr;
                        }
                    }
                });

                if (IsDisposed) return;

                if (_cancelRequested)
                {
                    entry.Row.SubItems[2].Text = L.T("İptal edildi", "Cancelled");
                    _lblProgressStatus.Text = L.T("İndirme iptal edildi.", "Download cancelled.");
                }
                else if (exitCode == 0)
                {
                    _progress.Value = 1000;
                    entry.Row.SubItems[2].Text = L.T("Tamamlandı ✓", "Completed ✓");
                    if (!string.IsNullOrEmpty(finalFile) && File.Exists(finalFile))
                    {
                        entry.Row.Text = Path.GetFileName(finalFile);
                        _lastDownloadedPath = finalFile;
                        _btnOpenLast.Enabled = true;
                        _lblProgressStatus.Text = L.T("Tamamlandı: ", "Completed: ") + Path.GetFileName(finalFile);
                        if (_chkAutoAdd.Checked && _owner != null && !_owner.IsBusy)
                        {
                            _owner.AddFiles(new string[] { finalFile });
                        }
                    }
                    else
                    {
                        _lblProgressStatus.Text = L.T("İndirme tamamlandı.", "Download completed.");
                    }
                }
                else
                {
                    entry.Row.SubItems[2].Text = L.T("Hata (üzerine gelin)", "Error (hover for details)");
                    entry.Row.ToolTipText = string.IsNullOrEmpty(errText) ? ("Exit code: " + exitCode) : errText;
                    _lblProgressStatus.Text = L.T("İndirme başarısız: ", "Download failed: ") + (errText.Length > 120 ? errText.Substring(0, 120) + "…" : errText);
                }
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    entry.Row.SubItems[2].Text = "Hata";
                    entry.Row.ToolTipText = ex.Message;
                    _lblProgressStatus.Text = "Hata: " + ex.Message;
                }
            }
            finally
            {
                _activeProc = null;
                _activeEntry = null;
                _isDownloading = false;
                if (!IsDisposed)
                {
                    if (!_cancelRequested && _queue.Count > 0 && !_gamePaused)
                    {
                        StartNextDownload();
                    }
                    else
                    {
                        _btnCancel.Enabled = false;
                        _btnClearQueue.Enabled = true;
                        NativeMethods.TrimWorkingSet();
                    }
                }
            }
        }

        private void ReportProgress(YtQueueEntry entry, double pct, string speed, string eta)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed) return;
                    int val = Math.Max(0, Math.Min(1000, (int)Math.Round(pct * 10.0)));
                    _progress.Value = val;
                    string status = string.Format("%{0:0.0}", pct);
                    if (!string.IsNullOrEmpty(speed)) status += " · " + speed;
                    if (!string.IsNullOrEmpty(eta) && eta != "Unknown") status += " · " + eta;
                    entry.Row.SubItems[2].Text = status;
                    _lblProgressStatus.Text = _gamePaused
                        ? "Duraklatıldı: oyun / tam ekran açık."
                        : ("İndiriliyor: " + status);
                }));
            }
            catch { }
        }

        private void ReportStage(YtQueueEntry entry, string stage)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed) return;
                    entry.Row.SubItems[2].Text = stage;
                    _lblProgressStatus.Text = stage;
                }));
            }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                CancelAll();
                if (_urlDebounceTimer != null) { _urlDebounceTimer.Stop(); _urlDebounceTimer.Dispose(); }
                if (_pbThumb != null && _pbThumb.Image != null)
                {
                    _pbThumb.Image.Dispose();
                    _pbThumb.Image = null;
                }
                if (_rowImg != null) _rowImg.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
