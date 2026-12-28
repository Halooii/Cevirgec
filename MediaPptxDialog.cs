using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Cevirgec
{
    internal sealed class MediaPptxDialog : Form
    {
        private sealed class MediaListEntry
        {
            public string FilePath;
            public string Kind; // "video", "audio", "image"
            public long SizeBytes;

            public override string ToString()
            {
                string tag = Kind == "video" ? "[Video]" : (Kind == "audio" ? "[Ses]" : "[Görsel]");
                return string.Format("{0}  {1}  ({2})", tag, Path.GetFileName(FilePath), AppTools.FormatFileSize(SizeBytes));
            }
        }

        private Color _bgColor { get { return DarkUi.Bg; } }
        private Color _surfaceColor { get { return DarkUi.Surface; } }
        private Color _cardColor { get { return DarkUi.ListBg; } }
        private Color _borderColor { get { return DarkUi.Border; } }
        private Color _textColor { get { return DarkUi.Text; } }
        private Color _mutedColor { get { return DarkUi.Muted; } }
        private Color _accentColor { get { return DarkUi.Accent; } }
        private Color _tealColor { get { return DarkUi.Cyan; } }

        private readonly AppSettings _settings;
        private readonly string _defaultOutDir;
        private readonly string _appendPptxPath;
        private readonly List<MediaListEntry> _entries = new List<MediaListEntry>();

        // Controls
        private DragOrderListBox _listBox;
        private Label _lblCount;
        private Panel _previewPanel;
        private ComboBox _cbRatio, _cbFit, _cbBg, _cbPlayMode, _cbAudioStyle, _cbOutputMode;
        private TrackBar _tbScale, _tbVolume;
        private NumericUpDown _numScale, _numVolume;
        private CheckBox _chkFullScrn, _chkShowTitle, _chkLoop, _chkHideStopped, _chkAutoAdvance, _chkConvertCompat;
        private TextBox _txtCover;
        private Button _btnPickCover, _btnCreate, _btnCancel;
        private Button _btnAdd, _btnUp, _btnDown, _btnTop, _btnBottom, _btnSort, _btnReverse, _btnRemove;
        private Button _btnPresetFull, _btnPresetClass, _btnPresetAudio;
        private DarkProgressBar _progress;
        private Label _lblStatus;

        private bool _syncingControls;
        private bool _working;
        private CancellationTokenSource _cts;

        public string LastOutputPath { get; private set; }
        public int CreatedCount { get; private set; }

        public MediaPptxDialog(IEnumerable<string> initialFiles, string defaultOutDir, string appendPptxPath, AppSettings settings)
        {
            _settings = settings ?? new AppSettings();
            _defaultOutDir = defaultOutDir ?? "";
            _appendPptxPath = (!string.IsNullOrEmpty(appendPptxPath) && File.Exists(appendPptxPath)) ? appendPptxPath : null;

            Text = "Medya → PPTX Aktarım";
            ClientSize = new Size(920, 660);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = _bgColor;
            ForeColor = _textColor;
            Font = new Font("Segoe UI", 9f);
            Icon appIcon = AppTools.LoadAppIcon();
            if (appIcon != null) Icon = appIcon;

            BuildUi();
            LoadFiles(initialFiles);
            ApplyOptionsToUi(ConversionEngine.MediaToPptxOptions.FromSettings(_settings));
            UpdateDynamicStates();

            Shown += delegate { NativeMethods.ApplyDarkTitleBar(Handle); L.ApplyToControl(this); };
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (_working)
                {
                    e.Cancel = true;
                    if (_cts != null) _cts.Cancel();
                    _lblStatus.Text = "İptal ediliyor…";
                }
            };
        }

        private Panel CreateCard(int x, int y, int w, int h, string title)
        {
            Panel p = new Panel();
            p.SetBounds(x, y, w, h);
            p.BackColor = _cardColor;
            p.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen border = new Pen(_borderColor))
                    e.Graphics.DrawRectangle(border, 0, 0, p.Width - 1, p.Height - 1);
            };
            Label lbl = new Label();
            lbl.SetBounds(12, 7, w - 24, 18);
            lbl.Text = title;
            lbl.ForeColor = _accentColor;
            lbl.Font = new Font("Segoe UI Semibold", 8.8f);
            p.Controls.Add(lbl);
            Controls.Add(p);
            return p;
        }

        private Button MakeBtn(Control parent, int x, int y, int w, int h, string text, Color? bg, Color? fg)
        {
            Button b = new Button();
            b.SetBounds(x, y, w, h);
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = bg.HasValue ? bg.Value : _surfaceColor;
            b.ForeColor = fg.HasValue ? fg.Value : _textColor;
            b.Cursor = Cursors.Hand;
            ApplyRounded(b, 8);
            parent.Controls.Add(b);
            return b;
        }

        private static void ApplyRounded(Button btn, int radius)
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

        private ComboBox MakeCombo(Control parent, int x, int y, int w, string[] items)
        {
            DarkComboBox cb = new DarkComboBox();
            cb.SetBounds(x, y, w, 24);
            cb.ItemHeight = 20;
            cb.Items.AddRange(items);
            parent.Controls.Add(cb);
            return cb;
        }

        private Label MakeLbl(Control parent, int x, int y, int w, int h, string text, Color? fg)
        {
            Label l = new Label();
            l.SetBounds(x, y, w, h);
            l.Text = text;
            l.ForeColor = fg.HasValue ? fg.Value : _textColor;
            parent.Controls.Add(l);
            return l;
        }

        private CheckBox MakeChk(Control parent, int x, int y, int w, string text)
        {
            CheckBox ck = new CheckBox();
            ck.SetBounds(x, y, w, 22);
            ck.Text = text;
            ck.ForeColor = _textColor;
            ck.BackColor = parent.BackColor;
            parent.Controls.Add(ck);
            return ck;
        }

        private void BuildUi()
        {
            // Ust baslik + hizli hazir ayarlar
            Label title = MakeLbl(this, 16, 10, 360, 28, "MP4 / MP3 → PPTX Aktarım", _textColor);
            title.Font = new Font("Segoe UI Semibold", 14.5f);
            MakeLbl(this, 18, 38, 460, 18, "Videolar ve sesler PowerPoint içine gömülür; oynatma ve ekran boyutunu ayarlayın.", _mutedColor);

            MakeLbl(this, 502, 19, 86, 18, "Hazır ayar:", _mutedColor);
            _btnPresetFull = MakeBtn(this, 574, 15, 112, 28, "Tam Ekran Oto", DarkUi.Blend(_surfaceColor, _tealColor, 0.22), DarkUi.IsLight ? _textColor : DarkUi.Blend(_tealColor, Color.White, 0.45));
            _btnPresetClass = MakeBtn(this, 692, 15, 108, 28, "Sınıf / Sunum", _surfaceColor, _textColor);
            _btnPresetAudio = MakeBtn(this, 806, 15, 98, 28, "Ses Listesi", _surfaceColor, _textColor);

            // Sol sutun: siralama listesi + canli on izleme
            _lblCount = MakeLbl(this, 16, 64, 430, 18, "Dosya sırası (sürükleyip bırakarak sıralayın)", _mutedColor);

            Panel listFrame = new Panel();
            listFrame.SetBounds(16, 84, 430, 260);
            listFrame.BackColor = _cardColor;
            listFrame.Padding = new Padding(1);
            listFrame.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen border = new Pen(_borderColor))
                    e.Graphics.DrawRectangle(border, 0, 0, listFrame.Width - 1, listFrame.Height - 1);
            };
            _listBox = new DragOrderListBox();
            _listBox.Dock = DockStyle.Fill;
            _listBox.Font = new Font("Segoe UI", 9f);
            _listBox.ItemReordered = delegate(int fromIdx, int toIdx)
            {
                if (_working) return;
                if (fromIdx < 0 || fromIdx >= _entries.Count) return;
                MediaListEntry moved = _entries[fromIdx];
                _entries.RemoveAt(fromIdx);
                if (toIdx > fromIdx) toIdx--;
                toIdx = Math.Max(0, Math.Min(_entries.Count, toIdx));
                _entries.Insert(toIdx, moved);
                RefreshListBox(toIdx);
            };
            _listBox.SelectedIndexChanged += delegate { _previewPanel.Invalidate(); };
            listFrame.Controls.Add(_listBox);
            Controls.Add(listFrame);

            _btnAdd = MakeBtn(this, 16, 352, 114, 28, "+ Dosya ekle", _surfaceColor, _textColor);
            _btnUp = MakeBtn(this, 136, 352, 92, 28, "▲ Yukarı", _surfaceColor, _textColor);
            _btnDown = MakeBtn(this, 234, 352, 92, 28, "▼ Aşağı", _surfaceColor, _textColor);
            _btnRemove = MakeBtn(this, 332, 352, 114, 28, "Listeden çıkar",
                DarkUi.IsLight ? Color.FromArgb(248, 228, 232) : Color.FromArgb(46, 30, 36),
                DarkUi.IsLight ? Color.FromArgb(148, 42, 58) : Color.FromArgb(236, 178, 184));

            _btnSort = MakeBtn(this, 16, 386, 114, 26, "Ada göre sırala", _surfaceColor, _textColor);
            _btnReverse = MakeBtn(this, 136, 386, 92, 26, "Ters çevir", _surfaceColor, _textColor);
            _btnTop = MakeBtn(this, 234, 386, 92, 26, "En Üste", _surfaceColor, _textColor);
            _btnBottom = MakeBtn(this, 332, 386, 114, 26, "En Alta", _surfaceColor, _textColor);

            MakeLbl(this, 16, 424, 240, 18, "Canlı slayt yerleşim ön izlemesi", _mutedColor);
            _previewPanel = new Panel();
            _previewPanel.SetBounds(16, 444, 430, 142);
            _previewPanel.BackColor = Color.FromArgb(10, 13, 22);
            _previewPanel.Paint += PreviewPanel_Paint;
            Controls.Add(_previewPanel);

            // Sag sutun: Kart 1 - Video ve Slayt Yerlesimi
            Panel card1 = CreateCard(462, 64, 442, 210, "Video & Slayt Yerleşimi");

            MakeLbl(card1, 12, 34, 150, 18, "Slayt oranı", _mutedColor);
            _cbRatio = MakeCombo(card1, 168, 30, 260, new string[] {
                "16:9 Geniş Ekran (1920×1080)",
                "4:3 Standart",
                "9:16 Dikey (Shorts / Reels)",
                "İlk dosyaya göre otomatik"
            });

            MakeLbl(card1, 12, 66, 150, 18, "Video boyutu", _mutedColor);
            _cbFit = MakeCombo(card1, 168, 62, 260, new string[] {
                "Tam ekran (oranı koru / sığdır)",
                "Tam ekran (slaytı tamamen doldur)",
                "Özel boyut (%)"
            });

            MakeLbl(card1, 12, 100, 150, 18, "Özel boyut (%)", _mutedColor);
            _tbScale = new TrackBar();
            _tbScale.SetBounds(164, 92, 198, 28);
            _tbScale.Minimum = 15; _tbScale.Maximum = 100; _tbScale.Value = 85;
            _tbScale.TickStyle = TickStyle.None;
            _tbScale.BackColor = _cardColor;
            card1.Controls.Add(_tbScale);

            _numScale = new NumericUpDown();
            _numScale.SetBounds(368, 95, 60, 24);
            _numScale.Minimum = 15; _numScale.Maximum = 100; _numScale.Value = 85;
            _numScale.BackColor = _surfaceColor; _numScale.ForeColor = _textColor;
            _numScale.BorderStyle = BorderStyle.FixedSingle;
            card1.Controls.Add(_numScale);

            _chkFullScrn = MakeChk(card1, 12, 126, 416, "Slayt gösterisinde tam ekran oynat (PowerPoint Tam Ekran)");

            MakeLbl(card1, 12, 156, 150, 18, "Slayt arka planı", _mutedColor);
            _cbBg = MakeCombo(card1, 168, 152, 260, new string[] {
                "Siyah (#000000) — video için önerilir",
                "Koyu Lacivert (#0E121E)",
                "Beyaz (#FFFFFF)"
            });

            _chkShowTitle = MakeChk(card1, 12, 182, 416, "Üstte dosya adını slayt başlığı olarak göster");

            // Kart 2 - Oynatma ve Ses Ayarlari
            Panel card2 = CreateCard(462, 284, 442, 214, "Oynatma & Ses (MP4 / MP3)");

            MakeLbl(card2, 12, 34, 150, 18, "Başlama biçimi", _mutedColor);
            _cbPlayMode = MakeCombo(card2, 168, 30, 260, new string[] {
                "Slayt açılınca otomatik oynat",
                "Tıklayınca oynat"
            });

            _chkLoop = MakeChk(card2, 12, 60, 200, "Döngüde çal (tekrarla)");
            _chkHideStopped = MakeChk(card2, 224, 60, 206, "Oynatılmıyorken gizle");
            _chkAutoAdvance = MakeChk(card2, 12, 84, 416, "Süre bitince otomatik sonraki slayta geç");

            MakeLbl(card2, 12, 118, 150, 18, "Ses seviyesi (%)", _mutedColor);
            _tbVolume = new TrackBar();
            _tbVolume.SetBounds(164, 110, 198, 28);
            _tbVolume.Minimum = 0; _tbVolume.Maximum = 100; _tbVolume.Value = 100;
            _tbVolume.TickStyle = TickStyle.None;
            _tbVolume.BackColor = _cardColor;
            card2.Controls.Add(_tbVolume);

            _numVolume = new NumericUpDown();
            _numVolume.SetBounds(368, 113, 60, 24);
            _numVolume.Minimum = 0; _numVolume.Maximum = 100; _numVolume.Value = 100;
            _numVolume.BackColor = _surfaceColor; _numVolume.ForeColor = _textColor;
            _numVolume.BorderStyle = BorderStyle.FixedSingle;
            card2.Controls.Add(_numVolume);

            MakeLbl(card2, 12, 148, 150, 18, "MP3 / Ses görünümü", _mutedColor);
            _cbAudioStyle = MakeCombo(card2, 168, 144, 260, new string[] {
                "Gömülü albüm kapağı (yoksa ses kartı)",
                "Şık koyu ses kartı (dosya adı + süre)",
                "Özel kapak görseli…",
                "Küçük hoparlör simgesi"
            });

            MakeLbl(card2, 12, 180, 100, 18, "Kapak görseli", _mutedColor);
            _txtCover = new TextBox();
            _txtCover.SetBounds(112, 177, 246, 23);
            _txtCover.ReadOnly = true;
            _txtCover.BackColor = _surfaceColor; _txtCover.ForeColor = _textColor;
            _txtCover.BorderStyle = BorderStyle.FixedSingle;
            card2.Controls.Add(_txtCover);
            _btnPickCover = MakeBtn(card2, 364, 176, 64, 25, "Seç…", _surfaceColor, _textColor);

            // Kart 3 - Cikti & Uyumluluk
            Panel card3 = CreateCard(462, 508, 442, 78, "Çıktı & Uyumluluk");

            MakeLbl(card3, 12, 30, 100, 18, "Çıktı biçimi", _mutedColor);
            List<string> outItems = new List<string> {
                "Tek PPTX'te birleştir (her dosya 1 slayt)",
                "Her dosya için ayrı PPTX oluştur"
            };
            if (_appendPptxPath != null)
                outItems.Add("Mevcut PPTX'in sonuna ekle: " + Path.GetFileName(_appendPptxPath));
            _cbOutputMode = MakeCombo(card3, 112, 26, 316, outItems.ToArray());

            _chkConvertCompat = MakeChk(card3, 12, 52, 418, "Uyumsuz video/sesleri PowerPoint uyumlu MP4/MP3'e çevir");

            // Alt cubuk: ilerleme + tuslar
            _progress = new DarkProgressBar();
            _progress.SetBounds(16, 598, 888, 8);
            _progress.Maximum = 1000;
            _progress.Value = 0;
            Controls.Add(_progress);

            _lblStatus = MakeLbl(this, 16, 616, 580, 24, "Hazır. FFmpeg yoksa uyumsuz dosyalar olduğu gibi gömülür.", _mutedColor);
            _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            if (!string.IsNullOrEmpty(AppTools.Ffmpeg))
                _lblStatus.Text = "Hazır. Uyumlu MP4/MP3 dosyaları kayıpsız ve hızlı gömülür.";

            _btnCancel = MakeBtn(this, 612, 614, 110, 34, "Kapat", _surfaceColor, _textColor);
            _btnCreate = MakeBtn(this, 730, 614, 174, 34, "PPTX Oluştur", _accentColor, DarkUi.Current.AccentText);
            _btnCreate.Font = new Font("Segoe UI Semibold", 10f);

            WireEvents();
        }

        private void WireEvents()
        {
            _btnPresetFull.Click += delegate
            {
                if (_working) return;
                _cbRatio.SelectedIndex = 0;
                _cbFit.SelectedIndex = 0;
                _chkFullScrn.Checked = true;
                _cbBg.SelectedIndex = 0;
                _chkShowTitle.Checked = false;
                _cbPlayMode.SelectedIndex = 0;
                _chkLoop.Checked = false;
                _chkHideStopped.Checked = false;
                _chkAutoAdvance.Checked = false;
                _tbVolume.Value = 100; _numVolume.Value = 100;
                UpdateDynamicStates();
            };
            _btnPresetClass.Click += delegate
            {
                if (_working) return;
                _cbRatio.SelectedIndex = 0;
                _cbFit.SelectedIndex = 2;
                _tbScale.Value = 90; _numScale.Value = 90;
                _chkFullScrn.Checked = true;
                _cbBg.SelectedIndex = 1;
                _chkShowTitle.Checked = true;
                _cbPlayMode.SelectedIndex = 1;
                _chkLoop.Checked = false;
                _chkHideStopped.Checked = false;
                _chkAutoAdvance.Checked = false;
                _tbVolume.Value = 100; _numVolume.Value = 100;
                UpdateDynamicStates();
            };
            _btnPresetAudio.Click += delegate
            {
                if (_working) return;
                _cbRatio.SelectedIndex = 0;
                _cbFit.SelectedIndex = 0;
                _cbBg.SelectedIndex = 1;
                _chkShowTitle.Checked = false;
                _cbPlayMode.SelectedIndex = 0;
                _chkLoop.Checked = false;
                _chkHideStopped.Checked = false;
                _chkAutoAdvance.Checked = true;
                _cbAudioStyle.SelectedIndex = 0;
                _tbVolume.Value = 100; _numVolume.Value = 100;
                UpdateDynamicStates();
            };

            _btnAdd.Click += delegate
            {
                if (_working) return;
                List<string> exts = new List<string>();
                foreach (string x in AppTools.VideoExts) exts.Add("*" + x);
                foreach (string x in AppTools.AudioExts) exts.Add("*" + x);
                foreach (string x in AppTools.ImageExts) exts.Add("*" + x);
                using (OpenFileDialog d = new OpenFileDialog
                {
                    Multiselect = true,
                    Title = "MP4, MP3 veya görsel dosyaları seçin",
                    Filter = "Medya ve görseller|" + string.Join(";", exts.ToArray()) + "|Videolar (*.mp4;*.mkv;*.mov;*.avi;*.webm;*.wmv)|*.mp4;*.mkv;*.mov;*.avi;*.webm;*.wmv|Sesler (*.mp3;*.wav;*.m4a;*.flac;*.ogg;*.aac)|*.mp3;*.wav;*.m4a;*.flac;*.ogg;*.aac|Görseller|*.png;*.jpg;*.jpeg;*.webp;*.bmp"
                })
                {
                    if (d.ShowDialog(this) == DialogResult.OK) LoadFiles(d.FileNames);
                }
            };

            _btnUp.Click += delegate { MoveSelected(-1); };
            _btnDown.Click += delegate { MoveSelected(1); };
            _btnTop.Click += delegate { MoveSelectedTo(0); };
            _btnBottom.Click += delegate { MoveSelectedTo(_entries.Count - 1); };
            _btnRemove.Click += delegate
            {
                if (_working) return;
                int idx = _listBox.SelectedIndex;
                if (idx < 0 || idx >= _entries.Count) return;
                _entries.RemoveAt(idx);
                RefreshListBox(Math.Min(idx, _entries.Count - 1));
            };
            _btnSort.Click += delegate
            {
                if (_working || _entries.Count < 2) return;
                _entries.Sort(delegate(MediaListEntry a, MediaListEntry b)
                {
                    return string.CompareOrdinal(AppTools.NaturalSortKey(a.FilePath), AppTools.NaturalSortKey(b.FilePath));
                });
                RefreshListBox(0);
            };
            _btnReverse.Click += delegate
            {
                if (_working || _entries.Count < 2) return;
                _entries.Reverse();
                RefreshListBox(_listBox.SelectedIndex);
            };

            EventHandler stateChanged = delegate { if (!_syncingControls) UpdateDynamicStates(); };
            _cbRatio.SelectedIndexChanged += stateChanged;
            _cbFit.SelectedIndexChanged += stateChanged;
            _cbBg.SelectedIndexChanged += stateChanged;
            _cbPlayMode.SelectedIndexChanged += stateChanged;
            _cbAudioStyle.SelectedIndexChanged += stateChanged;
            _cbOutputMode.SelectedIndexChanged += stateChanged;
            _chkFullScrn.CheckedChanged += stateChanged;
            _chkShowTitle.CheckedChanged += stateChanged;
            _chkLoop.CheckedChanged += stateChanged;
            _chkHideStopped.CheckedChanged += stateChanged;
            _chkAutoAdvance.CheckedChanged += stateChanged;

            _tbScale.ValueChanged += delegate
            {
                if (_syncingControls) return;
                _syncingControls = true;
                _numScale.Value = _tbScale.Value;
                _syncingControls = false;
                _previewPanel.Invalidate();
            };
            _numScale.ValueChanged += delegate
            {
                if (_syncingControls) return;
                _syncingControls = true;
                _tbScale.Value = (int)_numScale.Value;
                _syncingControls = false;
                _previewPanel.Invalidate();
            };
            _tbVolume.ValueChanged += delegate
            {
                if (_syncingControls) return;
                _syncingControls = true;
                _numVolume.Value = _tbVolume.Value;
                _syncingControls = false;
            };
            _numVolume.ValueChanged += delegate
            {
                if (_syncingControls) return;
                _syncingControls = true;
                _tbVolume.Value = (int)_numVolume.Value;
                _syncingControls = false;
            };

            _btnPickCover.Click += delegate
            {
                if (_working) return;
                using (OpenFileDialog d = new OpenFileDialog
                {
                    Title = "MP3 / Ses kapak görseli seçin",
                    Filter = "Görseller|*.png;*.jpg;*.jpeg;*.webp;*.bmp"
                })
                {
                    if (d.ShowDialog(this) == DialogResult.OK)
                    {
                        _txtCover.Text = d.FileName;
                        _cbAudioStyle.SelectedIndex = 2;
                        UpdateDynamicStates();
                    }
                }
            };

            _btnCancel.Click += delegate
            {
                if (_working)
                {
                    if (_cts != null) _cts.Cancel();
                    _lblStatus.Text = "İptal ediliyor…";
                }
                else
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                }
            };

            _btnCreate.Click += delegate { StartExport(); };
        }

        private void LoadFiles(IEnumerable<string> paths)
        {
            if (paths == null) return;
            HashSet<string> existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (MediaListEntry e in _entries) existing.Add(e.FilePath);

            foreach (string raw in paths)
            {
                if (string.IsNullOrWhiteSpace(raw) || !File.Exists(raw)) continue;
                if (existing.Contains(raw)) continue;
                string ext = (Path.GetExtension(raw) ?? "").ToLowerInvariant();
                string kind = null;
                if (AppTools.VideoExts.Contains(ext)) kind = "video";
                else if (AppTools.AudioExts.Contains(ext)) kind = "audio";
                else if (AppTools.ImageExts.Contains(ext)) kind = "image";
                if (kind == null) continue;

                long size = 0;
                try { size = new FileInfo(raw).Length; } catch { }
                _entries.Add(new MediaListEntry { FilePath = raw, Kind = kind, SizeBytes = size });
                existing.Add(raw);
            }
            RefreshListBox(_entries.Count > 0 && _listBox.SelectedIndex < 0 ? 0 : _listBox.SelectedIndex);
        }

        private void RefreshListBox(int selectIdx)
        {
            _listBox.BeginUpdate();
            _listBox.Items.Clear();
            long totalBytes = 0;
            int vCount = 0, aCount = 0, iCount = 0;
            foreach (MediaListEntry e in _entries)
            {
                _listBox.Items.Add(e);
                totalBytes += e.SizeBytes;
                if (e.Kind == "video") vCount++;
                else if (e.Kind == "audio") aCount++;
                else iCount++;
            }
            if (selectIdx >= 0 && selectIdx < _listBox.Items.Count) _listBox.SelectedIndex = selectIdx;
            _listBox.EndUpdate();

            _lblCount.Text = string.Format("Sıra ({0} dosya: {1} video, {2} ses, {3} görsel • {4})",
                _entries.Count, vCount, aCount, iCount, AppTools.FormatFileSize(totalBytes));
            _previewPanel.Invalidate();
        }

        private void MoveSelected(int delta)
        {
            if (_working) return;
            int idx = _listBox.SelectedIndex;
            int target = idx + delta;
            if (idx < 0 || target < 0 || target >= _entries.Count) return;
            MediaListEntry e = _entries[idx];
            _entries.RemoveAt(idx);
            _entries.Insert(target, e);
            RefreshListBox(target);
        }

        private void MoveSelectedTo(int target)
        {
            if (_working) return;
            int idx = _listBox.SelectedIndex;
            if (idx < 0 || target < 0 || target >= _entries.Count || idx == target) return;
            MediaListEntry e = _entries[idx];
            _entries.RemoveAt(idx);
            _entries.Insert(target, e);
            RefreshListBox(target);
        }

        private void ApplyOptionsToUi(ConversionEngine.MediaToPptxOptions o)
        {
            _syncingControls = true;
            try
            {
                _cbRatio.SelectedIndex = Math.Max(0, Math.Min(3, o.RatioPreset));
                _cbFit.SelectedIndex = Math.Max(0, Math.Min(2, o.VideoFitMode));
                int sc = Math.Max(15, Math.Min(100, o.VideoScalePercent));
                _tbScale.Value = sc; _numScale.Value = sc;
                _chkFullScrn.Checked = o.FullScreenPlay;
                _cbBg.SelectedIndex = Math.Max(0, Math.Min(2, o.BgColorMode));
                _chkShowTitle.Checked = o.ShowTitle;
                _cbPlayMode.SelectedIndex = o.AutoPlay ? 0 : 1;
                _chkLoop.Checked = o.Loop;
                _chkHideStopped.Checked = o.HideWhenStopped;
                _chkAutoAdvance.Checked = o.AutoAdvance;
                int vol = Math.Max(0, Math.Min(100, o.VolumePercent));
                _tbVolume.Value = vol; _numVolume.Value = vol;
                _cbAudioStyle.SelectedIndex = Math.Max(0, Math.Min(3, o.AudioStyle));
                _txtCover.Text = o.CustomAudioCover ?? "";
                _chkConvertCompat.Checked = o.ConvertCompatible;
                if (_appendPptxPath != null) _cbOutputMode.SelectedIndex = 2;
                else _cbOutputMode.SelectedIndex = _settings.mpOnePerFile ? 1 : 0;
            }
            finally { _syncingControls = false; }
        }

        private ConversionEngine.MediaToPptxOptions ReadOptionsFromUi()
        {
            ConversionEngine.MediaToPptxOptions o = new ConversionEngine.MediaToPptxOptions();
            o.RatioPreset = _cbRatio.SelectedIndex;
            o.VideoFitMode = _cbFit.SelectedIndex;
            o.VideoScalePercent = (int)_numScale.Value;
            o.FullScreenPlay = _chkFullScrn.Checked;
            o.BgColorMode = _cbBg.SelectedIndex;
            o.ShowTitle = _chkShowTitle.Checked;
            o.AutoPlay = (_cbPlayMode.SelectedIndex == 0);
            o.Loop = _chkLoop.Checked;
            o.HideWhenStopped = _chkHideStopped.Checked;
            o.AutoAdvance = _chkAutoAdvance.Checked;
            o.VolumePercent = (int)_numVolume.Value;
            o.AudioStyle = _cbAudioStyle.SelectedIndex;
            o.CustomAudioCover = _txtCover.Text;
            o.ConvertCompatible = _chkConvertCompat.Checked;
            return o;
        }

        private void UpdateDynamicStates()
        {
            bool customScale = (_cbFit.SelectedIndex == 2);
            _tbScale.Enabled = customScale && !_working;
            _numScale.Enabled = customScale && !_working;

            bool customCover = (_cbAudioStyle.SelectedIndex == 2);
            _btnPickCover.Enabled = customCover && !_working;
            _txtCover.Enabled = customCover && !_working;

            _chkAutoAdvance.Enabled = !_chkLoop.Checked && !_working;
            if (_chkLoop.Checked && _chkAutoAdvance.Checked)
            {
                _syncingControls = true;
                _chkAutoAdvance.Checked = false;
                _syncingControls = false;
            }

            if (_appendPptxPath != null)
            {
                bool append = (_cbOutputMode.SelectedIndex == 2);
                _cbRatio.Enabled = !append && !_working;
            }
            _previewPanel.Invalidate();
        }

        private void PreviewPanel_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(10, 13, 22));

            using (Pen outer = new Pen(_borderColor))
                g.DrawRectangle(outer, 0, 0, _previewPanel.Width - 1, _previewPanel.Height - 1);

            double slideAspect = 16.0 / 9.0;
            if (_cbRatio.SelectedIndex == 1) slideAspect = 4.0 / 3.0;
            else if (_cbRatio.SelectedIndex == 2) slideAspect = 9.0 / 16.0;

            int pad = 12;
            int maxW = _previewPanel.Width - pad * 2;
            int maxH = _previewPanel.Height - pad * 2;
            int sw = maxW;
            int sh = (int)Math.Round(sw / slideAspect);
            if (sh > maxH) { sh = maxH; sw = (int)Math.Round(sh * slideAspect); }
            int sx = (_previewPanel.Width - sw) / 2;
            int sy = (_previewPanel.Height - sh) / 2;

            Color slideBg = Color.Black;
            if (_cbBg.SelectedIndex == 1) slideBg = Color.FromArgb(14, 18, 30);
            else if (_cbBg.SelectedIndex == 2) slideBg = Color.White;

            using (SolidBrush br = new SolidBrush(slideBg))
                g.FillRectangle(br, sx, sy, sw, sh);
            using (Pen sb = new Pen(Color.FromArgb(72, 92, 118)))
                g.DrawRectangle(sb, sx, sy, sw, sh);

            int topMargin = 0;
            if (_chkShowTitle.Checked)
            {
                topMargin = Math.Max(14, sh / 7);
                Color tc = _cbBg.SelectedIndex == 2 ? Color.FromArgb(20, 26, 38) : Color.FromArgb(236, 242, 248);
                MediaListEntry sel = (_listBox.SelectedIndex >= 0 && _listBox.SelectedIndex < _entries.Count) ? _entries[_listBox.SelectedIndex] : null;
                string sampleTitle = sel != null ? Path.GetFileNameWithoutExtension(sel.FilePath) : "Dosya Başlığı";
                using (Font tf = new Font("Segoe UI Semibold", 7.2f))
                    TextRenderer.DrawText(g, sampleTitle, tf, new Rectangle(sx + 4, sy + 1, sw - 8, topMargin), tc,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }

            Rectangle avail = new Rectangle(sx, sy + topMargin, sw, Math.Max(8, sh - topMargin));
            MediaListEntry cur = (_listBox.SelectedIndex >= 0 && _listBox.SelectedIndex < _entries.Count) ? _entries[_listBox.SelectedIndex] : null;
            bool isAudio = (cur != null && cur.Kind == "audio");
            bool smallIcon = (isAudio && _cbAudioStyle.SelectedIndex == 3);

            Rectangle mediaRect;
            if (smallIcon)
            {
                int side = Math.Max(16, Math.Min(avail.Width, avail.Height) / 3);
                mediaRect = new Rectangle(avail.X + (avail.Width - side) / 2, avail.Y + (avail.Height - side) / 2, side, side);
            }
            else if (_cbFit.SelectedIndex == 1 && !isAudio)
            {
                mediaRect = avail;
            }
            else if (_cbFit.SelectedIndex == 2)
            {
                double sc = (double)_numScale.Value / 100.0;
                int mw = Math.Max(12, (int)Math.Round(avail.Width * sc));
                int mh = Math.Max(10, (int)Math.Round(avail.Height * sc));
                mediaRect = new Rectangle(avail.X + (avail.Width - mw) / 2, avail.Y + (avail.Height - mh) / 2, mw, mh);
            }
            else
            {
                double targetAsp = isAudio ? slideAspect : (16.0 / 9.0);
                int mw = avail.Width;
                int mh = (int)Math.Round(mw / targetAsp);
                if (mh > avail.Height) { mh = avail.Height; mw = (int)Math.Round(mh * targetAsp); }
                mediaRect = new Rectangle(avail.X + (avail.Width - mw) / 2, avail.Y + (avail.Height - mh) / 2, mw, mh);
            }

            Color boxFill = isAudio ? Color.FromArgb(24, 42, 62) : Color.FromArgb(30, 52, 68);
            using (SolidBrush mb = new SolidBrush(boxFill))
                g.FillRectangle(mb, mediaRect);
            using (Pen mp = new Pen(isAudio ? _tealColor : _accentColor, 1.4f))
                g.DrawRectangle(mp, mediaRect);

            string badgeText = isAudio ? "♫" : "▶";
            if (smallIcon) badgeText = "♪";
            using (Font bf = new Font("Segoe UI Symbol", Math.Max(8f, Math.Min(16f, mediaRect.Height / 3.2f)), FontStyle.Bold))
                TextRenderer.DrawText(g, badgeText, bf, mediaRect, isAudio ? _tealColor : _accentColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            // Sag alt kucuk durum etiketleri
            List<string> tags = new List<string>();
            if (_chkFullScrn.Checked && !isAudio) tags.Add("TAM EKRAN");
            if (_cbPlayMode.SelectedIndex == 0) tags.Add("OTO");
            else tags.Add("TIKLA");
            if (_chkLoop.Checked) tags.Add("DÖNGÜ");
            if (_chkAutoAdvance.Checked) tags.Add("İLERLE");

            if (tags.Count > 0)
            {
                string tagStr = string.Join(" · ", tags.ToArray());
                using (Font gf = new Font("Segoe UI Semibold", 6.8f))
                    TextRenderer.DrawText(g, tagStr, gf, new Rectangle(8, _previewPanel.Height - 16, _previewPanel.Width - 16, 14),
                        _mutedColor, TextFormatFlags.Right | TextFormatFlags.Bottom);
            }
        }

        private void SetWorking(bool busy)
        {
            _working = busy;
            _btnCreate.Enabled = !busy;
            _btnCancel.Text = busy ? "İptal et" : "Kapat";
            _listBox.Enabled = !busy;
            _btnAdd.Enabled = !busy;
            _btnUp.Enabled = !busy;
            _btnDown.Enabled = !busy;
            _btnTop.Enabled = !busy;
            _btnBottom.Enabled = !busy;
            _btnSort.Enabled = !busy;
            _btnReverse.Enabled = !busy;
            _btnRemove.Enabled = !busy;
            _btnPresetFull.Enabled = !busy;
            _btnPresetClass.Enabled = !busy;
            _btnPresetAudio.Enabled = !busy;
            _cbRatio.Enabled = !busy;
            _cbFit.Enabled = !busy;
            _cbBg.Enabled = !busy;
            _cbPlayMode.Enabled = !busy;
            _cbAudioStyle.Enabled = !busy;
            _cbOutputMode.Enabled = !busy;
            _chkFullScrn.Enabled = !busy;
            _chkShowTitle.Enabled = !busy;
            _chkLoop.Enabled = !busy;
            _chkHideStopped.Enabled = !busy;
            _chkAutoAdvance.Enabled = !busy;
            _chkConvertCompat.Enabled = !busy;
            _tbVolume.Enabled = !busy;
            _numVolume.Enabled = !busy;
            if (!busy) UpdateDynamicStates();
            else
            {
                _tbScale.Enabled = false;
                _numScale.Enabled = false;
                _btnPickCover.Enabled = false;
            }
        }

        private async void StartExport()
        {
            if (_working) return;
            if (_entries.Count == 0)
            {
                DarkUi.ShowMessage(this, "Lütfen listeye en az bir MP4, MP3 veya görsel ekleyin.", "Medya → PPTX");
                return;
            }

            ConversionEngine.MediaToPptxOptions opts = ReadOptionsFromUi();
            opts.SaveToSettings(_settings);
            int mode = _cbOutputMode.SelectedIndex; // 0=Tek PPTX, 1=Ayrı PPTX, 2=Mevcut PPTX'e ekle
            if (mode != 2) _settings.mpOnePerFile = (mode == 1);
            _settings.Save();

            if (opts.AudioStyle == 2 && (string.IsNullOrEmpty(opts.CustomAudioCover) || !File.Exists(opts.CustomAudioCover)))
            {
                DialogResult dr = DarkUi.ShowMessage(this, "Özel kapak görseli seçilmedi. Şık koyu ses kartı kullanılsın mı?", "Medya → PPTX", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (dr != DialogResult.Yes) return;
                opts.AudioStyle = 1;
            }

            string firstDir = Path.GetDirectoryName(_entries[0].FilePath);
            string outDir = (!string.IsNullOrEmpty(_defaultOutDir) && Directory.Exists(_defaultOutDir)) ? _defaultOutDir : firstDir;
            List<string> files = new List<string>();
            foreach (MediaListEntry e in _entries) files.Add(e.FilePath);

            string targetPath = null;
            string batchPrefix = "";
            if (mode == 0)
            {
                string defBase = (files.Count == 1) ? Path.GetFileNameWithoutExtension(files[0]) : "Medya-Sunum";
                string suggested = Path.GetFileName(AppTools.UniquePath(outDir, defBase, "pptx", null));
                using (SaveFileDialog sfd = new SaveFileDialog
                {
                    Title = "PPTX sunumunu nereye kaydetmek istiyorsunuz?",
                    InitialDirectory = outDir,
                    FileName = suggested,
                    Filter = "PowerPoint Sunumu (*.pptx)|*.pptx"
                })
                {
                    if (sfd.ShowDialog(this) != DialogResult.OK) return;
                    targetPath = sfd.FileName;
                }
            }
            else if (mode == 1 && files.Count > 1)
            {
                bool cancelled;
                batchPrefix = DarkUi.PromptOutputName(
                    this,
                    "Ayrı PPTX Çıktı Adları",
                    string.Format("{0} dosya ayrı PPTX olarak kaydedilecek. Ortak bir ad yazabilir veya boş bırakıp kendi adlarını koruyabilirsiniz:", files.Count),
                    "",
                    "pptx",
                    true,
                    out cancelled);
                if (cancelled) return;
            }
            else if (mode == 2 && _appendPptxPath != null)
            {
                string baseName = Path.GetFileNameWithoutExtension(_appendPptxPath);
                string suggested = Path.GetFileName(AppTools.UniquePath(outDir, baseName + " (medya eklendi)", "pptx", null));
                using (SaveFileDialog sfd = new SaveFileDialog
                {
                    Title = "Güncellenmiş PPTX dosyasını kaydedin",
                    InitialDirectory = outDir,
                    FileName = suggested,
                    Filter = "PowerPoint Sunumu (*.pptx)|*.pptx"
                })
                {
                    if (sfd.ShowDialog(this) != DialogResult.OK) return;
                    targetPath = sfd.FileName;
                }
            }

            _cts = new CancellationTokenSource();
            CancellationToken token = _cts.Token;
            SetWorking(true);
            _progress.Maximum = Math.Max(1, files.Count);
            _progress.Value = 0;
            _lblStatus.Text = "Başlatılıyor…";

            Action<string, int, int> report = delegate(string msg, int cur, int total)
            {
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) return;
                        _lblStatus.Text = msg;
                        _progress.Maximum = Math.Max(1, total);
                        _progress.Value = Math.Max(0, Math.Min(_progress.Maximum, cur));
                    }));
                }
                catch { }
            };

            try
            {
                int created = 0;
                string lastOut = null;
                List<string> errors = new List<string>();

                await Task.Run(delegate
                {
                    if (mode == 0)
                    {
                        ConversionEngine.CreatePptxFromMedia(files, opts, targetPath, report, delegate { return token.IsCancellationRequested; });
                        created = 1;
                        lastOut = targetPath;
                    }
                    else if (mode == 2 && _appendPptxPath != null)
                    {
                        ConversionEngine.AppendMediaToPptx(_appendPptxPath, files, opts, targetPath, report, delegate { return token.IsCancellationRequested; });
                        created = 1;
                        lastOut = targetPath;
                    }
                    else
                    {
                        for (int i = 0; i < files.Count; i++)
                        {
                            if (token.IsCancellationRequested) throw new OperationCanceledException();
                            string src = files[i];
                            string baseName = (!string.IsNullOrEmpty(batchPrefix) && files.Count > 1)
                                ? string.Format("{0}_{1:D2}", batchPrefix, i + 1)
                                : Path.GetFileNameWithoutExtension(src);
                            string dir = (!string.IsNullOrEmpty(_defaultOutDir) && Directory.Exists(_defaultOutDir)) ? _defaultOutDir : Path.GetDirectoryName(src);
                            string singleOut = AppTools.UniquePath(dir, baseName, "pptx", null);
                            report(string.Format("Oluşturuluyor ({0}/{1}): {2}", i + 1, files.Count, Path.GetFileName(src)), i, files.Count);
                            try
                            {
                                ConversionEngine.CreatePptxFromMedia(new List<string> { src }, opts, singleOut,
                                    delegate(string subMsg, int sc, int st) { report(subMsg, i, files.Count); },
                                    delegate { return token.IsCancellationRequested; });
                                created++;
                                lastOut = singleOut;
                            }
                            catch (OperationCanceledException) { throw; }
                            catch (Exception ex)
                            {
                                errors.Add(Path.GetFileName(src) + ": " + ex.Message);
                            }
                        }
                    }
                });

                _progress.Value = _progress.Maximum;
                LastOutputPath = lastOut;
                CreatedCount = created;

                if (errors.Count > 0)
                {
                    _lblStatus.Text = string.Format("Tamamlandı. Başarılı: {0} / {1}", created, files.Count);
                    DarkUi.ShowMessage(this, string.Format("İşlem tamamlandı. Başarılı: {0} / {1}\n\nHatalar:\n{2}",
                        created, files.Count, string.Join("\n\n", errors.ToArray())), "Medya → PPTX", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else
                {
                    _lblStatus.Text = "Hazır!";
                    string doneMsg = (mode == 1)
                        ? string.Format("{0} ayrı PPTX dosyası oluşturuldu.", created)
                        : string.Format("PPTX hazır ({0} slayt):\n{1}", files.Count, lastOut);
                    DialogResult openRes = DarkUi.ShowMessage(this, doneMsg + "\n\nŞimdi PowerPoint'te / klasörde açmak ister misiniz?", "Medya → PPTX", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                    if (openRes == DialogResult.Yes && !string.IsNullOrEmpty(lastOut) && File.Exists(lastOut))
                    {
                        try
                        {
                            if (mode == 1) AppTools.OpenExplorerSelect(lastOut);
                            else if (string.Equals(Path.GetExtension(lastOut), ".pptx", StringComparison.OrdinalIgnoreCase))
                            {
                                string safeFull = Path.GetFullPath(lastOut);
                                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(safeFull) { UseShellExecute = true });
                            }
                        }
                        catch { }
                    }
                    DialogResult = DialogResult.OK;
                    Close();
                }
            }
            catch (OperationCanceledException)
            {
                _lblStatus.Text = "İptal edildi.";
                _progress.Value = 0;
            }
            catch (Exception ex)
            {
                _lblStatus.Text = "Hata oluştu.";
                DarkUi.ShowMessage(this, "PPTX oluşturulamadı:\n\n" + ex.Message, "Medya → PPTX", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetWorking(false);
                if (_cts != null) { _cts.Dispose(); _cts = null; }
            }
        }
    }
}
