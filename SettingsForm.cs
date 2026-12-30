using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Cevirgec
{
    /// <summary>
    /// Herkesin kolayca anlayabilecegi gruplandirilmis Ayarlar penceresi:
    ///   1) Tema Ayarlari (Uygulama temasi, renkler, menu yazi boyutu, dil)
    ///   2) Cark & Balon (Logo, 15 sn video, boyut, sekil, cerceve, balon temasi)
    ///   3) Cark Ozellikleri (Carkta gorunecek islem dilimlerini kisisellestirme)
    ///   4) Genel & Sistem (Balon gorunurlugu, kisayol, Windows acilisi, RAM tasarrufu)
    /// Sag tarafta canli cark, kapali balon ve sag-tik menu on izlemesi her zaman gorunur.
    /// </summary>
    internal sealed class SettingsForm : Form
    {
        private readonly MainForm _owner;
        private readonly AppSettings _settings;
        private readonly BalloonForm _balloon;

        private Panel _navRail, _pageHost, _previewCard;
        private readonly List<Button> _navButtons = new List<Button>();
        private readonly List<Panel> _pages = new List<Panel>();
        private int _activePage;

        // 1) Tema Ayarlari
        private ComboBox _cbAppTheme, _cbLanguage, _cbMenuFont;
        private Button _btnAppBg, _btnAppAccent;
        private Panel _appBgSwatch, _appAccentSwatch;
        private CheckBox _chkThemeShapeSync;

        // 2) Cark & Balon
        private ComboBox _cbShape, _cbFrameStyle, _cbLogoHarmony, _cbWheelPreset;
        private CheckBox _chkFrameEnabled;
        private Button _btnLogoPick, _btnLogoReset, _btnHubSync;
        private TrackBar _tbSizePx, _tbHubSizePx, _tbOpacity, _tbFrameThick;
        private NumericUpDown _numSizePx, _numHubSizePx;
        private Label _lblOpacityVal, _lblFrameThickVal;
        private Panel _frameColorSw;
        private Button _btnFrameColor, _btnFrameColorAuto;
        private RadioButton _rbWheelAuto, _rbWheelApp, _rbWheelCustom;
        private Button _btnWheelBg, _btnWheelR1, _btnWheelR2;
        private Panel _wheelBgSw, _wheelR1Sw, _wheelR2Sw;

        // 3) Cark Ozellikleri
        private readonly Dictionary<string, CheckBox> _actionChecks = new Dictionary<string, CheckBox>(StringComparer.OrdinalIgnoreCase);
        private ComboBox _cbPreviewExt;

        // 4) Genel & Sistem
        private CheckBox _chkBalloon, _chkShortcut, _chkAutoStart, _chkAutoUpdate, _chkRamSaver, _chkPptxImagesOnly, _chkShowGuide;
        private Button _btnCheckUpdate, _btnReleaseNotes, _btnCenterBalloon, _btnOpenGuide, _btnResetAll, _btnUninstall;

        // Sag Canli On Izleme & Alt Bar
        private Panel _wheelPreview;
        private Button _btnResetDefaults;
        private Button _btnClose;
        private ToolTip _tip;

        private Color _appBgColor, _appAccentColor;
        private Color _wheelBgColor, _wheelR1Color, _wheelR2Color;
        private Color _frameColor;
        private bool _loading;
        private Action _onVideoFrame;

        public SettingsForm(MainForm owner, AppSettings settings, BalloonForm balloon)
        {
            _owner = owner;
            _settings = settings;
            _balloon = balloon;

            Text = "Ayarlar — Tema, Çark & Özellikler";
            ClientSize = new Size(920, 624);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            AllowDrop = true;
            BackColor = DarkUi.Bg;
            ForeColor = DarkUi.Text;
            Font = new Font("Segoe UI", 9.1f);
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            UpdateStyles();

            Icon ico = AppTools.LoadAppIcon();
            if (ico != null) Icon = ico;

            _appBgColor = DarkUi.ParseHexColor(_settings.appCustomBg, Color.FromArgb(14, 18, 30));
            _appAccentColor = DarkUi.ParseHexColor(_settings.appCustomAccent, Color.FromArgb(196, 249, 120));
            _wheelBgColor = DarkUi.ParseHexColor(_settings.carkBgRenk, Color.FromArgb(16, 22, 36));
            _wheelR1Color = DarkUi.ParseHexColor(_settings.carkVurgu1, Color.FromArgb(196, 249, 120));
            _wheelR2Color = DarkUi.ParseHexColor(_settings.carkVurgu2, Color.FromArgb(45, 196, 180));
            _frameColor = DarkUi.ParseHexColor(_settings.carkCerceveRenk, DarkUi.Accent);

            BuildUi();
            LoadStateToUi();
            SelectPage(0);
            ApplyThemeToSelf();

            DragEnter += SettingsForm_DragEnter;
            DragDrop += SettingsForm_DragDrop;

            _onVideoFrame = delegate
            {
                if (!IsDisposed && _wheelPreview != null && !_wheelPreview.IsDisposed)
                    _wheelPreview.Invalidate();
            };

            Shown += delegate
            {
                NativeMethods.ApplyDarkTitleBar(Handle);
                L.ApplyToControl(this);
                if (_balloon != null)
                {
                    _balloon.VideoFrameAdvanced += _onVideoFrame;
                    _balloon.RefreshVideoPreviewSubscription();
                }
            };
            Activated += delegate
            {
                if (!_loading && !IsDisposed)
                {
                    LoadStateToUi();
                    if (_wheelPreview != null) _wheelPreview.Invalidate();
                }
            };
            FormClosed += delegate
            {
                if (_balloon != null)
                {
                    _balloon.VideoFrameAdvanced -= _onVideoFrame;
                    _balloon.RefreshVideoPreviewSubscription();
                }
                if (_tip != null) { _tip.Dispose(); _tip = null; }
            };
        }

        private void SettingsForm_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        }

        private void SettingsForm_DragDrop(object sender, DragEventArgs e)
        {
            if (_balloon == null || e.Data == null) return;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;
            string path = files[0];
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return;
            string ext = (System.IO.Path.GetExtension(path) ?? "").ToLowerInvariant();
            if (WheelTheme.IsWheelVideoExt(ext))
            {
                _btnLogoPick.Enabled = false;
                _btnLogoPick.Text = L.T("Video hazırlanıyor…", "Preparing video…");
                _balloon.SetCustomVideoLogoAsync(path, delegate(bool ok, string msg)
                {
                    if (IsDisposed) return;
                    _btnLogoPick.Enabled = true;
                    _btnLogoPick.Text = L.T("Görsel / Video Logo Seç…", "Select Image / Video Logo…");
                    if (ok) { LoadStateToUi(); _wheelPreview.Invalidate(); }
                    else DarkUi.ShowMessage(this, msg, "Çark Video Logosu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                });
            }
            else if (AppTools.ImageExts.Contains(ext) || ext == ".svg")
            {
                try { _balloon.SetCustomLogo(path); LoadStateToUi(); _wheelPreview.Invalidate(); }
                catch (Exception ex) { DarkUi.ShowMessage(this, "Logo yüklenemedi:\n" + ex.Message, "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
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

        private Panel MakeCard(Control parent, int x, int y, int w, int h, string heading)
        {
            Panel p = new Panel();
            EnableDoubleBuffer(p);
            p.SetBounds(x, y, w, h);
            p.Tag = "card";
            p.BackColor = DarkUi.Surface;
            p.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen border = new Pen(DarkUi.Border))
                    e.Graphics.DrawRectangle(border, 0, 0, p.Width - 1, p.Height - 1);
            };
            Label lbl = new Label
            {
                Text = heading,
                Font = new Font("Segoe UI Semibold", 9.6f),
                ForeColor = DarkUi.Accent,
                Tag = "accent",
                Bounds = new Rectangle(12, 8, w - 24, 20)
            };
            p.Controls.Add(lbl);
            parent.Controls.Add(p);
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
                ForeColor = DarkUi.Text,
                UseVisualStyleBackColor = false
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = DarkUi.Border;
            b.Paint += delegate(object s, PaintEventArgs e)
            {
                if (b.Enabled) return;
                Color disBg = DarkUi.Blend(DarkUi.Surface, DarkUi.Bg, 0.45);
                using (SolidBrush br = new SolidBrush(disBg))
                    e.Graphics.FillRectangle(br, b.ClientRectangle);
                using (Pen pen = new Pen(DarkUi.Border))
                    e.Graphics.DrawRectangle(pen, 0, 0, b.Width - 1, b.Height - 1);
                TextRenderer.DrawText(e.Graphics, b.Text, b.Font, b.ClientRectangle, DarkUi.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };
            b.EnabledChanged += delegate { b.Invalidate(); };
            DarkUi.ApplyRounded(b, 8);
            parent.Controls.Add(b);
            return b;
        }

        private Panel MakeSwatch(Control parent, int x, int y, Color col)
        {
            Panel sw = new Panel { Bounds = new Rectangle(x, y, 22, 22), BackColor = col, Tag = "swatch" };
            sw.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(DarkUi.Border))
                    e.Graphics.DrawRectangle(pen, 0, 0, sw.Width - 1, sw.Height - 1);
            };
            parent.Controls.Add(sw);
            return sw;
        }

        private void BuildUi()
        {
            _tip = new ToolTip();

            // ---- SOL KATEGORI MENUSU (GRUPLANDIRMA) ----
            _navRail = new Panel
            {
                Bounds = new Rectangle(12, 12, 174, 556),
                BackColor = DarkUi.Surface,
                Tag = "nav"
            };
            _navRail.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen border = new Pen(DarkUi.Border))
                    e.Graphics.DrawRectangle(border, 0, 0, _navRail.Width - 1, _navRail.Height - 1);
            };
            Controls.Add(_navRail);

            Label navTitle = new Label
            {
                Text = "Ayarlar",
                Font = new Font("Segoe UI Semibold", 13.5f),
                ForeColor = DarkUi.Text,
                Bounds = new Rectangle(14, 12, 146, 26)
            };
            _navRail.Controls.Add(navTitle);

            Label navSub = new Label
            {
                Text = "Kategori seçin",
                Font = new Font("Segoe UI", 8.2f),
                ForeColor = DarkUi.Muted,
                Tag = "muted",
                Bounds = new Rectangle(14, 38, 146, 18)
            };
            _navRail.Controls.Add(navSub);

            string[] navLabels = new string[] {
                "Tema Ayarları",
                "Çark & Balon",
                "Çark Özellikleri",
                "Genel & Sistem"
            };
            string[] navDescs = new string[] {
                "Renkler, yazı boyutu, dil",
                "Logo, boyut, şekil, çerçeve",
                "Çarkta görünecek işlemler",
                "Kısayol, başlangıç, RAM"
            };
            for (int i = 0; i < navLabels.Length; i++)
            {
                int pageIdx = i;
                Button nb = new Button
                {
                    Bounds = new Rectangle(10, 68 + i * 56, 154, 48),
                    Text = navLabels[i] + "\n" + navDescs[i],
                    TextAlign = ContentAlignment.MiddleLeft,
                    Padding = new Padding(10, 0, 4, 0),
                    FlatStyle = FlatStyle.Flat,
                    Cursor = Cursors.Hand,
                    Font = new Font("Segoe UI Semibold", 8.8f),
                    Tag = "navbtn"
                };
                nb.FlatAppearance.BorderSize = 0;
                nb.Paint += delegate(object s, PaintEventArgs e)
                {
                    if (pageIdx == _activePage)
                    {
                        using (SolidBrush br = new SolidBrush(DarkUi.Accent))
                            e.Graphics.FillRectangle(br, 0, 6, 4, nb.Height - 12);
                    }
                };
                nb.Click += delegate { SelectPage(pageIdx); };
                DarkUi.ApplyRounded(nb, 8);
                _navButtons.Add(nb);
                _navRail.Controls.Add(nb);
            }

            // ---- ORTA SAYFA ALANI ----
            _pageHost = new Panel
            {
                Bounds = new Rectangle(196, 12, 464, 556),
                BackColor = DarkUi.Bg
            };
            Controls.Add(_pageHost);

            Panel pTheme = new Panel { Dock = DockStyle.Fill, BackColor = DarkUi.Bg, Visible = false };
            Panel pWheel = new Panel { Dock = DockStyle.Fill, BackColor = DarkUi.Bg, Visible = false, AutoScroll = true };
            Panel pActions = new Panel { Dock = DockStyle.Fill, BackColor = DarkUi.Bg, Visible = false, AutoScroll = true };
            Panel pGeneral = new Panel { Dock = DockStyle.Fill, BackColor = DarkUi.Bg, Visible = false };
            DarkUi.ApplyDarkScrollbar(pWheel);
            DarkUi.ApplyDarkScrollbar(pActions);

            _pages.Add(pTheme);
            _pages.Add(pWheel);
            _pages.Add(pActions);
            _pages.Add(pGeneral);
            foreach (Panel pg in _pages) _pageHost.Controls.Add(pg);

            BuildThemePage(pTheme);
            BuildWheelPage(pWheel);
            BuildWheelActionsPage(pActions);
            BuildGeneralPage(pGeneral);

            // ---- SAG CANLI ON IZLEME KARTI ----
            _previewCard = MakeCard(this, 670, 12, 238, 556, "Canlı Balon Ön İzleme");

            Label lblPrevKind = new Label { Text = "Önizleme türü:", Bounds = new Rectangle(12, 34, 92, 20), Tag = "muted", Font = new Font("Segoe UI", 8.2f) };
            _previewCard.Controls.Add(lblPrevKind);
            _cbPreviewExt = new DarkComboBox();
            _cbPreviewExt.Bounds = new Rectangle(104, 31, 122, 24);
            _cbPreviewExt.Items.AddRange(new object[] { "Görsel (PNG/JPG)", "Belge (PDF)", "PowerPoint (PPTX)", "Video (MP4)" });
            _cbPreviewExt.SelectedIndex = 0;
            _cbPreviewExt.SelectedIndexChanged += delegate { _wheelPreview.Invalidate(); };
            _previewCard.Controls.Add(_cbPreviewExt);

            _wheelPreview = new Panel
            {
                Bounds = new Rectangle(11, 62, 216, 444),
                BackColor = DarkUi.ListBg,
                AllowDrop = true
            };
            try
            {
                System.Reflection.PropertyInfo pi = typeof(Control).GetProperty("DoubleBuffered",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (pi != null) pi.SetValue(_wheelPreview, true, null);
            }
            catch { }
            _wheelPreview.DragEnter += SettingsForm_DragEnter;
            _wheelPreview.DragDrop += SettingsForm_DragDrop;
            _wheelPreview.Paint += WheelPreview_Paint;
            _previewCard.Controls.Add(_wheelPreview);

            _previewCard.Controls.Add(new Label
            {
                Text = "İpucu: Balon logosu için buraya resim veya 15 sn video sürükleyebilirsiniz.",
                Bounds = new Rectangle(12, 512, 214, 34),
                Font = new Font("Segoe UI", 7.8f),
                TextAlign = ContentAlignment.MiddleCenter,
                Tag = "muted"
            });

            // ---- ALT BAR: VARSAYILANA DON + TAMAM ----
            _btnResetDefaults = new Button
            {
                Text = "Varsayılana Dön",
                Bounds = new Rectangle(586, 578, 178, 34),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI Semibold", 9.2f),
                UseVisualStyleBackColor = false
            };
            _btnResetDefaults.FlatAppearance.BorderSize = 1;
            DarkUi.ApplyRounded(_btnResetDefaults, 10);
            _btnResetDefaults.Click += delegate { ResetEverythingToDefaults(); };
            Controls.Add(_btnResetDefaults);

            _btnClose = new Button
            {
                Text = "Tamam",
                Bounds = new Rectangle(776, 578, 132, 34),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI Semibold", 9.6f),
                BackColor = DarkUi.Accent,
                ForeColor = DarkUi.Current.AccentText,
                UseVisualStyleBackColor = false
            };
            _btnClose.FlatAppearance.BorderSize = 0;
            DarkUi.ApplyRounded(_btnClose, 10);
            _btnClose.Click += delegate { _settings.Save(); Close(); };
            Controls.Add(_btnClose);
        }

        private void SelectPage(int idx)
        {
            if (idx < 0 || idx >= _pages.Count) idx = 0;
            _activePage = idx;
            for (int i = 0; i < _pages.Count; i++)
            {
                _pages[i].Visible = (i == idx);
                if (i == idx) _pages[i].BringToFront();
            }
            StyleNavButtons();
            if (_wheelPreview != null) _wheelPreview.Invalidate();
        }

        private void StyleNavButtons()
        {
            for (int i = 0; i < _navButtons.Count; i++)
            {
                bool active = (i == _activePage);
                Button nb = _navButtons[i];
                nb.BackColor = active ? DarkUi.SelectBg : DarkUi.Surface;
                nb.ForeColor = active ? DarkUi.GetContrastText(DarkUi.SelectBg) : DarkUi.Text;
                nb.Invalidate();
            }
        }

        // ==================== SAYFA 1: TEMA AYARLARI ====================
        private void BuildThemePage(Panel page)
        {
            Panel cApp = MakeCard(page, 0, 0, 464, 174, "Uygulama Teması (Ana Pencere & Menüler)");
            cApp.Controls.Add(new Label { Text = "Hazır tema:", Bounds = new Rectangle(12, 38, 102, 20), Tag = "muted" });

            _cbAppTheme = new DarkComboBox();
            _cbAppTheme.Bounds = new Rectangle(116, 35, 334, 26);
            _cbAppTheme.Items.AddRange(AppThemePalette.PresetNames);
            _cbAppTheme.SelectedIndexChanged += delegate
            {
                if (_loading) return;
                if (_chkThemeShapeSync.Checked)
                {
                    int idx = _cbAppTheme.SelectedIndex;
                    string id = (idx >= 0 && idx < AppThemePalette.PresetIds.Length) ? AppThemePalette.PresetIds[idx] : "night";
                    AppThemePalette pal = AppThemePalette.GetPreset(id, DarkUi.ToHexColor(_appBgColor), DarkUi.ToHexColor(_appAccentColor));
                    _settings.carkSekil = pal.DefaultWheelShape;
                    _loading = true;
                    if (_cbShape != null) _cbShape.SelectedIndex = Math.Max(0, Math.Min(WheelTheme.ShapeNames.Length - 1, pal.DefaultWheelShape));
                    _loading = false;
                }
                // Kullanici ayri/ozel balon rengi belirlemediyse balon ve cark da yeni temayla birlikte degissin
                if (_settings.carkTemaMod != 2)
                {
                    _settings.carkTemaMod = 1;
                    _loading = true;
                    if (_rbWheelApp != null) _rbWheelApp.Checked = true;
                    _loading = false;
                }
                ApplyAppThemeLive();
            };
            cApp.Controls.Add(_cbAppTheme);

            cApp.Controls.Add(new Label { Text = "Özel renkler:", Bounds = new Rectangle(12, 78, 102, 20), Tag = "muted" });
            _appBgSwatch = MakeSwatch(cApp, 116, 76, _appBgColor);
            _btnAppBg = MakeBtn(cApp, 144, 74, 134, 26, "Arka Plan Rengi");
            _btnAppBg.Click += delegate
            {
                Color? c = PickColor(_appBgColor);
                if (!c.HasValue) return;
                _appBgColor = c.Value;
                _appBgSwatch.BackColor = c.Value;
                if (_settings.carkTemaMod != 2)
                {
                    _settings.carkTemaMod = 1;
                    _loading = true;
                    if (_rbWheelApp != null) _rbWheelApp.Checked = true;
                    _loading = false;
                }
                _cbAppTheme.SelectedIndex = AppThemePalette.IndexOfId("custom");
                ApplyAppThemeLive();
            };

            _appAccentSwatch = MakeSwatch(cApp, 290, 76, _appAccentColor);
            _btnAppAccent = MakeBtn(cApp, 318, 74, 132, 26, "Vurgu Rengi");
            _btnAppAccent.Click += delegate
            {
                Color? c = PickColor(_appAccentColor);
                if (!c.HasValue) return;
                _appAccentColor = c.Value;
                _appAccentSwatch.BackColor = c.Value;
                if (_settings.carkTemaMod != 2)
                {
                    _settings.carkTemaMod = 1;
                    _loading = true;
                    if (_rbWheelApp != null) _rbWheelApp.Checked = true;
                    _loading = false;
                }
                _cbAppTheme.SelectedIndex = AppThemePalette.IndexOfId("custom");
                ApplyAppThemeLive();
            };

            _chkThemeShapeSync = new CheckBox
            {
                Text = "Tema değişince balon şeklini de temaya göre değiştir",
                Bounds = new Rectangle(14, 114, 434, 22)
            };
            _chkThemeShapeSync.CheckedChanged += delegate
            {
                if (_loading) return;
                _settings.carkTemaSekilUyar = _chkThemeShapeSync.Checked;
                _settings.Save();
            };
            cApp.Controls.Add(_chkThemeShapeSync);

            cApp.Controls.Add(new Label
            {
                Text = "Açık ve koyu temalarda sağ tık menüleri ve tüm pencereler otomatik uyarlanır.",
                Bounds = new Rectangle(14, 142, 436, 20),
                Font = new Font("Segoe UI", 8.1f),
                Tag = "muted"
            });

            // Kart 2: Yazi Boyutu & Dil
            Panel cRead = MakeCard(page, 0, 186, 464, 128, "Okunaklılık & Dil");
            cRead.Controls.Add(new Label { Text = "Menü yazı boyutu:", Bounds = new Rectangle(12, 38, 124, 20), Tag = "muted" });
            _cbMenuFont = new DarkComboBox();
            _cbMenuFont.Bounds = new Rectangle(140, 35, 310, 26);
            _cbMenuFont.Items.AddRange(new object[] { "Normal", "Büyük (Daha okunaklı)", "Kompakt" });
            _cbMenuFont.SelectedIndexChanged += delegate
            {
                if (_loading) return;
                int fm = Math.Max(0, Math.Min(2, _cbMenuFont.SelectedIndex));
                _settings.menuYaziBoyut = fm;
                DarkUi.MenuFontSizeMode = fm;
                _settings.Save();
                _owner.ApplyAppTheme();
                _wheelPreview.Invalidate();
            };
            cRead.Controls.Add(_cbMenuFont);

            cRead.Controls.Add(new Label { Text = "Dil / Language:", Bounds = new Rectangle(12, 78, 124, 20), Tag = "muted" });
            _cbLanguage = new DarkComboBox();
            _cbLanguage.Bounds = new Rectangle(140, 75, 310, 26);
            _cbLanguage.Items.AddRange(new object[] { "Türkçe", "English" });
            _cbLanguage.SelectedIndexChanged += delegate
            {
                if (_loading) return;
                _settings.dil = (_cbLanguage.SelectedIndex == 1) ? "en" : "tr";
                _settings.Save();
                L.SetLanguage(_settings.dil);
                _owner.ApplyLanguage();
                L.ApplyToControl(this);
                _wheelPreview.Invalidate();
            };
            cRead.Controls.Add(_cbLanguage);

            // Kart 3: Hizli Bilgi
            Panel cTip = MakeCard(page, 0, 326, 464, 114, "Balon & Çark Tema Uyumu");
            cTip.Controls.Add(new Label
            {
                Text = "Uygulama temasını değiştirdiğinizde balon ve çark da otomatik olarak temaya uyarlanır. İsterseniz 'Çark & Balon' sekmesinden ayrı balon/çark renkleri seçebilirsiniz.",
                Bounds = new Rectangle(12, 34, 438, 42),
                Tag = "muted"
            });
            Button btnGoWheel = MakeBtn(cTip, 12, 78, 220, 26, "Çark & Balon Renklerini Ayarla →");
            btnGoWheel.Click += delegate { SelectPage(1); };
        }

        // ==================== SAYFA 2: CARK & BALON AYARLARI ====================
        private void BuildWheelPage(Panel page)
        {
            int cw = 446; // Kaydirma cubugu payi
            // Kart 1: Logo & Boyut
            Panel cLogo = MakeCard(page, 0, 0, cw, 198, "Balon Logosu (Görsel / 15 sn Video) & Boyut");

            _btnLogoPick = MakeBtn(cLogo, 12, 34, 214, 28, "Görsel / Video Logo Seç…");
            _btnLogoPick.Click += delegate
            {
                if (_balloon == null) return;
                using (OpenFileDialog d = new OpenFileDialog
                {
                    Title = "Yüzen çark logosu seçin (Resim veya 15 sn Video Döngüsü)",
                    Filter = "Görsel ve Videolar (15 sn Döngü)|*.png;*.jpg;*.jpeg;*.jfif;*.webp;*.bmp;*.gif;*.tif;*.tiff;*.ico;*.heic;*.heif;*.avif;*.svg;*.mp4;*.mkv;*.mov;*.avi;*.webm;*.wmv|Videolar (15 sn Döngü)|*.mp4;*.mkv;*.mov;*.avi;*.webm;*.wmv|Görseller|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif;*.ico|Tüm Dosyalar|*.*"
                })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    string ext = (System.IO.Path.GetExtension(d.FileName) ?? "").ToLowerInvariant();
                    if (WheelTheme.IsWheelVideoExt(ext))
                    {
                        _btnLogoPick.Enabled = false;
                        _btnLogoPick.Text = L.T("Video hazırlanıyor…", "Preparing video…");
                        _balloon.SetCustomVideoLogoAsync(d.FileName, delegate(bool ok, string msg)
                        {
                            if (IsDisposed) return;
                            _btnLogoPick.Enabled = true;
                            _btnLogoPick.Text = L.T("Görsel / Video Logo Seç…", "Select Image / Video Logo…");
                            if (ok) { LoadStateToUi(); _wheelPreview.Invalidate(); }
                            else DarkUi.ShowMessage(this, msg, "Çark Video Logosu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        });
                    }
                    else
                    {
                        try { _balloon.SetCustomLogo(d.FileName); LoadStateToUi(); _wheelPreview.Invalidate(); }
                        catch (Exception ex) { DarkUi.ShowMessage(this, "Logo yüklenemedi:\n" + ex.Message, "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                    }
                }
            };

            _btnLogoReset = MakeBtn(cLogo, 234, 34, 200, 28, "Varsayılan Logoya Dön");
            _btnLogoReset.Click += delegate
            {
                if (_balloon != null)
                {
                    _balloon.ResetDefaultLogo();
                    _wheelBgColor = DarkUi.ParseHexColor(_settings.carkBgRenk, Color.FromArgb(16, 22, 36));
                    _wheelR1Color = DarkUi.ParseHexColor(_settings.carkVurgu1, Color.FromArgb(196, 249, 120));
                    _wheelR2Color = DarkUi.ParseHexColor(_settings.carkVurgu2, Color.FromArgb(45, 196, 180));
                    _frameColor = _wheelR1Color;
                    LoadStateToUi();
                    _wheelPreview.Invalidate();
                }
            };

            cLogo.Controls.Add(new Label { Text = "Balon boyutu:", Bounds = new Rectangle(12, 72, 100, 20), Tag = "muted" });
            _tbSizePx = new TrackBar { Bounds = new Rectangle(112, 66, 220, 28), Minimum = 36, Maximum = 240, TickStyle = TickStyle.None, BackColor = DarkUi.Surface };
            _tbSizePx.ValueChanged += delegate { if (!_loading) ApplySizePx(_tbSizePx.Value, true); };
            cLogo.Controls.Add(_tbSizePx);

            _numSizePx = new NumericUpDown { Bounds = new Rectangle(338, 68, 62, 24), Minimum = 36, Maximum = 280, BackColor = DarkUi.ListBg, ForeColor = DarkUi.Text, BorderStyle = BorderStyle.FixedSingle };
            _numSizePx.ValueChanged += delegate { if (!_loading) ApplySizePx((int)_numSizePx.Value, false); };
            cLogo.Controls.Add(_numSizePx);
            cLogo.Controls.Add(new Label { Text = "px", Bounds = new Rectangle(404, 72, 28, 18), Tag = "muted" });

            cLogo.Controls.Add(new Label { Text = "Çark iç logosu:", Bounds = new Rectangle(12, 104, 100, 20), Tag = "muted" });
            _tbHubSizePx = new TrackBar { Bounds = new Rectangle(112, 98, 142, 28), Minimum = 36, Maximum = 240, TickStyle = TickStyle.None, BackColor = DarkUi.Surface };
            _tbHubSizePx.ValueChanged += delegate { if (!_loading) ApplyHubSizePx(_tbHubSizePx.Value, true); };
            cLogo.Controls.Add(_tbHubSizePx);

            _numHubSizePx = new NumericUpDown { Bounds = new Rectangle(258, 100, 58, 24), Minimum = 36, Maximum = 280, BackColor = DarkUi.ListBg, ForeColor = DarkUi.Text, BorderStyle = BorderStyle.FixedSingle };
            _numHubSizePx.ValueChanged += delegate { if (!_loading) ApplyHubSizePx((int)_numHubSizePx.Value, false); };
            cLogo.Controls.Add(_numHubSizePx);
            cLogo.Controls.Add(new Label { Text = "px", Bounds = new Rectangle(319, 104, 20, 18), Tag = "muted" });

            _btnHubSync = MakeBtn(cLogo, 342, 99, 92, 26, "Balonla eşit");
            _btnHubSync.Font = new Font("Segoe UI Semibold", 8.2f);
            _btnHubSync.Click += delegate
            {
                _settings.carkSimgeBoyutPx = 0;
                _settings.Save();
                LoadStateToUi();
                if (_balloon != null) _balloon.ApplyThemeAndSettings();
                _wheelPreview.Invalidate();
            };

            cLogo.Controls.Add(new Label { Text = "Görünürlük:", Bounds = new Rectangle(12, 136, 100, 20), Tag = "muted" });
            _tbOpacity = new TrackBar { Bounds = new Rectangle(112, 130, 264, 28), Minimum = 35, Maximum = 100, TickStyle = TickStyle.None, BackColor = DarkUi.Surface };
            _tbOpacity.ValueChanged += delegate
            {
                if (_loading) return;
                _settings.saydam = _tbOpacity.Value / 100.0;
                _settings.Save();
                UpdateLabels();
                if (_balloon != null) _balloon.ApplyThemeAndSettings();
                _wheelPreview.Invalidate();
            };
            cLogo.Controls.Add(_tbOpacity);
            _lblOpacityVal = new Label { Bounds = new Rectangle(380, 134, 54, 20), TextAlign = ContentAlignment.MiddleRight };
            cLogo.Controls.Add(_lblOpacityVal);

            cLogo.Controls.Add(new Label { Text = "Logo uyumu:", Bounds = new Rectangle(12, 166, 100, 20), Tag = "muted" });
            _cbLogoHarmony = new DarkComboBox();
            _cbLogoHarmony.Bounds = new Rectangle(112, 162, 322, 26);
            _cbLogoHarmony.Items.AddRange(WheelTheme.LogoHarmonyNames);
            _cbLogoHarmony.SelectedIndexChanged += delegate
            {
                if (_loading) return;
                _settings.carkLogoUyum = Math.Max(0, _cbLogoHarmony.SelectedIndex);
                _settings.Save();
                if (_balloon != null) _balloon.ApplyThemeAndSettings();
                _wheelPreview.Invalidate();
            };
            cLogo.Controls.Add(_cbLogoHarmony);

            // Kart 2: Sekil & Cerceve
            Panel cShape = MakeCard(page, 0, 208, cw, 132, "Balon Şekli & Çerçeve");
            if (cShape.Controls.Count > 0 && cShape.Controls[0] is Label) cShape.Controls[0].Width = 250;

            _chkFrameEnabled = new CheckBox { Text = "Çerçeveyi göster", Bounds = new Rectangle(286, 7, 148, 22), ForeColor = DarkUi.Text, BackColor = DarkUi.Surface };
            _chkFrameEnabled.CheckedChanged += delegate
            {
                if (_loading) return;
                bool on = _chkFrameEnabled.Checked;
                _settings.carkCerceveAcik = on;
                if (on && _settings.carkCerceveStil == 5)
                {
                    _settings.carkCerceveStil = 0;
                    _loading = true; _cbFrameStyle.SelectedIndex = 0; _loading = false;
                }
                _settings.Save();
                UpdateColorControlsEnabled();
                if (_balloon != null) _balloon.ApplyThemeAndSettings();
                _wheelPreview.Invalidate();
            };
            cShape.Controls.Add(_chkFrameEnabled);
            _chkFrameEnabled.BringToFront();

            cShape.Controls.Add(new Label { Text = "Balon şekli:", Bounds = new Rectangle(12, 36, 86, 20), Tag = "muted" });
            _cbShape = new DarkComboBox();
            _cbShape.Bounds = new Rectangle(100, 33, 152, 26);
            _cbShape.Items.AddRange(WheelTheme.ShapeNames);
            _cbShape.SelectedIndexChanged += delegate
            {
                if (_loading) return;
                _settings.carkSekil = Math.Max(0, _cbShape.SelectedIndex);
                _settings.Save();
                if (_balloon != null) _balloon.ApplyThemeAndSettings();
                _wheelPreview.Invalidate();
            };
            cShape.Controls.Add(_cbShape);

            cShape.Controls.Add(new Label { Text = "Stil:", Bounds = new Rectangle(260, 36, 36, 20), Tag = "muted" });
            _cbFrameStyle = new DarkComboBox();
            _cbFrameStyle.Bounds = new Rectangle(298, 33, 136, 26);
            _cbFrameStyle.Items.AddRange(WheelTheme.FrameStyleNames);
            _cbFrameStyle.SelectedIndexChanged += delegate
            {
                if (_loading) return;
                int sel = Math.Max(0, _cbFrameStyle.SelectedIndex);
                _settings.carkCerceveStil = sel;
                _settings.carkCerceveAcik = (sel != 5);
                _loading = true; _chkFrameEnabled.Checked = (sel != 5); _loading = false;
                _settings.Save();
                UpdateColorControlsEnabled();
                if (_balloon != null) _balloon.ApplyThemeAndSettings();
                _wheelPreview.Invalidate();
            };
            cShape.Controls.Add(_cbFrameStyle);

            cShape.Controls.Add(new Label { Text = "Kalınlık:", Bounds = new Rectangle(12, 68, 86, 20), Tag = "muted" });
            _tbFrameThick = new TrackBar { Bounds = new Rectangle(96, 62, 280, 28), Minimum = 0, Maximum = 12, TickStyle = TickStyle.None, BackColor = DarkUi.Surface };
            _tbFrameThick.ValueChanged += delegate
            {
                if (_loading) return;
                _settings.carkCerceveKalinlik = _tbFrameThick.Value;
                _settings.Save();
                UpdateLabels();
                if (_balloon != null) _balloon.ApplyThemeAndSettings();
                _wheelPreview.Invalidate();
            };
            cShape.Controls.Add(_tbFrameThick);
            _lblFrameThickVal = new Label { Bounds = new Rectangle(380, 66, 54, 20), TextAlign = ContentAlignment.MiddleRight };
            cShape.Controls.Add(_lblFrameThickVal);

            cShape.Controls.Add(new Label { Text = "Çerçeve rengi:", Bounds = new Rectangle(12, 99, 86, 20), Tag = "muted" });
            _frameColorSw = MakeSwatch(cShape, 100, 96, _frameColor);
            _btnFrameColor = MakeBtn(cShape, 128, 94, 134, 26, "Çerçeve Rengi Seç");
            _btnFrameColor.Click += delegate
            {
                Color? c = PickColor(_frameColor);
                if (!c.HasValue) return;
                _frameColor = c.Value; _frameColorSw.BackColor = c.Value;
                _settings.carkCerceveRenk = DarkUi.ToHexColor(c.Value);
                _settings.Save();
                if (_balloon != null) _balloon.ApplyThemeAndSettings();
                _wheelPreview.Invalidate();
            };
            _btnFrameColorAuto = MakeBtn(cShape, 270, 94, 164, 26, "Tema Rengini Kullan");
            _btnFrameColorAuto.Click += delegate
            {
                _settings.carkCerceveRenk = "";
                _settings.Save();
                _frameColor = (_balloon != null && _balloon.CurrentTheme != null) ? _balloon.CurrentTheme.RingStart : DarkUi.Accent;
                _frameColorSw.BackColor = _frameColor;
                if (_balloon != null) _balloon.ApplyThemeAndSettings();
                _wheelPreview.Invalidate();
            };

            // Kart 3: Balon Temasi
            Panel cWheel = MakeCard(page, 0, 350, cw, 148, "Yüzen Çark & Balon Renk Teması");

            _rbWheelApp = new RadioButton { Text = "Temayla değiş", Bounds = new Rectangle(12, 34, 134, 22), ForeColor = DarkUi.Text, BackColor = DarkUi.Surface, UseVisualStyleBackColor = false };
            _rbWheelCustom = new RadioButton { Text = "Ayrı / Özel renk", Bounds = new Rectangle(150, 34, 140, 22), ForeColor = DarkUi.Text, BackColor = DarkUi.Surface, UseVisualStyleBackColor = false };
            _rbWheelAuto = new RadioButton { Text = "Logo resminden", Bounds = new Rectangle(294, 34, 144, 22), ForeColor = DarkUi.Text, BackColor = DarkUi.Surface, UseVisualStyleBackColor = false };

            EventHandler wheelModeChanged = delegate
            {
                if (_loading) return;
                if (_rbWheelAuto.Checked) _settings.carkTemaMod = 0;
                else if (_rbWheelApp.Checked) _settings.carkTemaMod = 1;
                else _settings.carkTemaMod = 2;
                _settings.Save();
                UpdateColorControlsEnabled();
                if (_balloon != null) _balloon.ApplyThemeAndSettings();
                if (string.IsNullOrWhiteSpace(_settings.carkCerceveRenk) && _balloon != null && _balloon.CurrentTheme != null)
                    _frameColorSw.BackColor = _balloon.CurrentTheme.RingStart;
                _wheelPreview.Invalidate();
            };
            _rbWheelApp.CheckedChanged += wheelModeChanged;
            _rbWheelCustom.CheckedChanged += wheelModeChanged;
            _rbWheelAuto.CheckedChanged += wheelModeChanged;
            cWheel.Controls.Add(_rbWheelApp);
            cWheel.Controls.Add(_rbWheelCustom);
            cWheel.Controls.Add(_rbWheelAuto);

            _wheelBgSw = MakeSwatch(cWheel, 12, 70, _wheelBgColor);
            _btnWheelBg = MakeBtn(cWheel, 38, 68, 102, 26, "Arka Plan");
            _btnWheelBg.Click += delegate
            {
                Color? c = PickColor(_wheelBgColor);
                if (!c.HasValue) return;
                _wheelBgColor = c.Value; _wheelBgSw.BackColor = c.Value;
                _settings.carkBgRenk = DarkUi.ToHexColor(c.Value);
                _rbWheelCustom.Checked = true; _settings.carkTemaMod = 2; _settings.Save();
                if (_balloon != null) _balloon.ApplyThemeAndSettings();
                _wheelPreview.Invalidate();
            };

            _wheelR1Sw = MakeSwatch(cWheel, 152, 70, _wheelR1Color);
            _btnWheelR1 = MakeBtn(cWheel, 178, 68, 102, 26, "Halka 1");
            _btnWheelR1.Click += delegate
            {
                Color? c = PickColor(_wheelR1Color);
                if (!c.HasValue) return;
                _wheelR1Color = c.Value; _wheelR1Sw.BackColor = c.Value;
                _settings.carkVurgu1 = DarkUi.ToHexColor(c.Value);
                _rbWheelCustom.Checked = true; _settings.carkTemaMod = 2; _settings.Save();
                if (_balloon != null) _balloon.ApplyThemeAndSettings();
                _wheelPreview.Invalidate();
            };

            _wheelR2Sw = MakeSwatch(cWheel, 292, 70, _wheelR2Color);
            _btnWheelR2 = MakeBtn(cWheel, 318, 68, 114, 26, "Halka 2");
            _btnWheelR2.Click += delegate
            {
                Color? c = PickColor(_wheelR2Color);
                if (!c.HasValue) return;
                _wheelR2Color = c.Value; _wheelR2Sw.BackColor = c.Value;
                _settings.carkVurgu2 = DarkUi.ToHexColor(c.Value);
                _rbWheelCustom.Checked = true; _settings.carkTemaMod = 2; _settings.Save();
                if (_balloon != null) _balloon.ApplyThemeAndSettings();
                _wheelPreview.Invalidate();
            };

            cWheel.Controls.Add(new Label { Text = "Hazır balon teması:", Bounds = new Rectangle(12, 108, 120, 20), Tag = "muted" });
            _cbWheelPreset = new DarkComboBox();
            _cbWheelPreset.Bounds = new Rectangle(134, 105, 300, 26);
            _cbWheelPreset.Items.AddRange(WheelTheme.WheelPresetNames);
            _cbWheelPreset.SelectedIndexChanged += delegate
            {
                if (_loading || _cbWheelPreset.SelectedIndex < 0) return;
                string pid = WheelTheme.WheelPresetIds[_cbWheelPreset.SelectedIndex];
                Color bg, r1, r2;
                WheelTheme.GetWheelPresetColors(pid, out bg, out r1, out r2);
                _wheelBgColor = bg; _wheelR1Color = r1; _wheelR2Color = r2;
                _wheelBgSw.BackColor = bg; _wheelR1Sw.BackColor = r1; _wheelR2Sw.BackColor = r2;
                _settings.carkBgRenk = DarkUi.ToHexColor(bg);
                _settings.carkVurgu1 = DarkUi.ToHexColor(r1);
                _settings.carkVurgu2 = DarkUi.ToHexColor(r2);
                _settings.carkTemaMod = 2;
                _loading = true; _rbWheelCustom.Checked = true; _loading = false;
                _settings.Save();
                UpdateColorControlsEnabled();
                if (_balloon != null) _balloon.ApplyThemeAndSettings();
                if (string.IsNullOrWhiteSpace(_settings.carkCerceveRenk) && _balloon != null && _balloon.CurrentTheme != null)
                    _frameColorSw.BackColor = _balloon.CurrentTheme.RingStart;
                _wheelPreview.Invalidate();
            };
            cWheel.Controls.Add(_cbWheelPreset);
        }

        // ==================== SAYFA 3: CARK OZELLIKLERI (KISISELLESTIRME) ====================
        private void BuildWheelActionsPage(Panel page)
        {
            int cw = 446;
            Panel topCard = MakeCard(page, 0, 0, cw, 74, "Çarkta Görünecek Özellikleri Seçin");
            topCard.Controls.Add(new Label
            {
                Text = "Bir dosyayı çarkın üzerine sürüklediğinizde hangi seçeneklerin açılacağını belirleyin.",
                Bounds = new Rectangle(12, 30, 422, 18),
                Font = new Font("Segoe UI", 8.2f),
                Tag = "muted"
            });

            Button btnAll = MakeBtn(topCard, 12, 49, 102, 22, "Tümünü Seç");
            btnAll.Click += delegate
            {
                _loading = true;
                foreach (CheckBox cb in _actionChecks.Values) cb.Checked = true;
                _loading = false;
                SaveWheelActionsFromUi();
            };
            Button btnBasic = MakeBtn(topCard, 120, 49, 114, 22, "Sadece Temel");
            btnBasic.Click += delegate
            {
                HashSet<string> basic = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
                    "img:png", "img:jpg", "img:pdf", "img:pptx",
                    "doc:Sayfa kırp", "doc:Birleştir", "doc:pdf", "doc:pptx", "doc:png",
                    "media:mp4", "media:mp3", "media:pptx",
                    "arch:Klasöre çıkar", "arch:zip"
                };
                _loading = true;
                foreach (KeyValuePair<string, CheckBox> kv in _actionChecks)
                    kv.Value.Checked = basic.Contains(kv.Key);
                _loading = false;
                SaveWheelActionsFromUi();
            };
            Button btnDef = MakeBtn(topCard, 240, 49, 116, 22, "Varsayılan");
            btnDef.Click += delegate
            {
                _settings.carkOzellikler = "";
                _settings.Save();
                LoadWheelActionsToUi();
                _wheelPreview.Invalidate();
            };

            int y = 82;
            y = BuildWheelActionCategoryCard(page, y, cw, "img", "Görsel Sürükleyince (PNG, JPG, WEBP…)", 0);
            y = BuildWheelActionCategoryCard(page, y, cw, "doc", "Belge Sürükleyince (PDF, PowerPoint, Word)", 1);
            y = BuildWheelActionCategoryCard(page, y, cw, "media", "Video veya Ses Sürükleyince (MP4, MP3…)", 3);
            BuildWheelActionCategoryCard(page, y, cw, "arch", "ZIP veya Klasör Sürükleyince", 0);
        }

        private int BuildWheelActionCategoryCard(Panel parent, int y, int w, string cat, string title, int previewExtIndex)
        {
            List<AppSettings.WheelActionDef> defs = new List<AppSettings.WheelActionDef>();
            foreach (AppSettings.WheelActionDef d in AppSettings.AllWheelActions)
                if (d.Category == cat) defs.Add(d);

            int cols = 3;
            int rows = (defs.Count + cols - 1) / cols;
            int cardH = 38 + rows * 26 + 8;
            Panel card = MakeCard(parent, 0, y, w, cardH, title);

            int colW = (w - 24) / cols;
            for (int i = 0; i < defs.Count; i++)
            {
                AppSettings.WheelActionDef def = defs[i];
                int r = i / cols;
                int c = i % cols;
                CheckBox chk = new CheckBox
                {
                    Text = def.Label,
                    Bounds = new Rectangle(12 + c * colW, 34 + r * 26, colW - 4, 22),
                    Tag = def.Key
                };
                chk.CheckedChanged += delegate
                {
                    if (_loading) return;
                    if (_cbPreviewExt != null && _cbPreviewExt.SelectedIndex != previewExtIndex)
                        _cbPreviewExt.SelectedIndex = previewExtIndex;
                    SaveWheelActionsFromUi();
                };
                card.Controls.Add(chk);
                _actionChecks[def.Key] = chk;
            }
            return y + cardH + 8;
        }

        private void LoadWheelActionsToUi()
        {
            _loading = true;
            try
            {
                HashSet<string> enabled = _settings.GetEnabledWheelActionKeys();
                foreach (KeyValuePair<string, CheckBox> kv in _actionChecks)
                    kv.Value.Checked = enabled.Contains(kv.Key);
            }
            finally { _loading = false; }
        }

        private void SaveWheelActionsFromUi()
        {
            List<string> selected = new List<string>();
            foreach (KeyValuePair<string, CheckBox> kv in _actionChecks)
                if (kv.Value.Checked) selected.Add(kv.Key);
            _settings.SetEnabledWheelActionKeys(selected);
            _settings.Save();
            if (_wheelPreview != null) _wheelPreview.Invalidate();
        }

        // ==================== SAYFA 4: GENEL & SISTEM ====================
        private void BuildGeneralPage(Panel page)
        {
            Panel cGen = MakeCard(page, 0, 0, 464, 272, "Genel Davranış & Başlangıç");

            _chkBalloon = new CheckBox { Text = "Yüzen balonu masaüstünde göster", Bounds = new Rectangle(14, 30, 430, 22) };
            _chkShortcut = new CheckBox { Text = "Ctrl + Sol Tık sürükleme kısayolunu etkinleştir", Bounds = new Rectangle(14, 54, 430, 22) };
            _chkAutoStart = new CheckBox { Text = "Windows açılışında otomatik başlat", Bounds = new Rectangle(14, 78, 430, 22) };
            _chkAutoUpdate = new CheckBox { Text = "Açılışta yeni güncellemeleri otomatik kontrol et", Bounds = new Rectangle(14, 102, 430, 22) };
            _chkShowGuide = new CheckBox { Text = "Açılışta yardımcı rehberi göster", Bounds = new Rectangle(14, 126, 430, 22) };
            _chkRamSaver = new CheckBox { Text = "RAM tasarruf modu (düşük bellek kullanımı)", Bounds = new Rectangle(14, 150, 430, 22) };
            cGen.Controls.Add(new Label
            {
                Text = "Dönüştürme hızı korunur; ön izleme, video animasyonu ve önbellekler kısılarak RAM en aza indirilir.",
                Bounds = new Rectangle(32, 172, 418, 18),
                Font = new Font("Segoe UI", 7.8f),
                Tag = "muted"
            });

            _chkPptxImagesOnly = new CheckBox { Text = "PPTX → görselde sadece içindeki fotoğrafları çıkar", Bounds = new Rectangle(14, 196, 430, 22) };
            cGen.Controls.Add(new Label
            {
                Text = "Kapalı (varsayılan): arka plan temasıyla tam slayt. Açık: yalnızca slayt içindeki görseller.",
                Bounds = new Rectangle(32, 218, 418, 28),
                Font = new Font("Segoe UI", 7.8f),
                Tag = "muted"
            });

            _tip.SetToolTip(_chkRamSaver, "Dönüştürme hızı ve kalitesini korur; ön izleme, çark animasyonu ve önbellekleri kısarak RAM kullanımını en aza indirir.");
            _tip.SetToolTip(_chkPptxImagesOnly, "Kapalıyken PowerPoint slaytları arka plan temasıyla birlikte dönüştürülür. Açıkken yalnızca slaytların içindeki gömülü görseller çıkarılır.");
            _chkBalloon.CheckedChanged += delegate { if (!_loading) _owner.SetBalloonChecked(_chkBalloon.Checked); };
            _chkShortcut.CheckedChanged += delegate { if (!_loading) _owner.SetShortcutEnabled(_chkShortcut.Checked); };
            _chkAutoStart.CheckedChanged += delegate { if (!_loading) _owner.SetAutoStartChecked(_chkAutoStart.Checked); };
            _chkAutoUpdate.CheckedChanged += delegate
            {
                if (_loading) return;
                _settings.otoGuncelleme = _chkAutoUpdate.Checked;
                _settings.Save();
            };
            _chkShowGuide.CheckedChanged += delegate
            {
                if (_loading) return;
                _settings.rehberGoruldu = !_chkShowGuide.Checked;
                _settings.Save();
            };
            _chkRamSaver.CheckedChanged += delegate { if (!_loading) _owner.SetRamSaverMode(_chkRamSaver.Checked); };
            _chkPptxImagesOnly.CheckedChanged += delegate
            {
                if (_loading) return;
                _settings.pptxSadeceGorsel = _chkPptxImagesOnly.Checked;
                _settings.Save();
            };
            cGen.Controls.Add(_chkBalloon);
            cGen.Controls.Add(_chkShortcut);
            cGen.Controls.Add(_chkAutoStart);
            cGen.Controls.Add(_chkAutoUpdate);
            cGen.Controls.Add(_chkShowGuide);
            cGen.Controls.Add(_chkRamSaver);
            cGen.Controls.Add(_chkPptxImagesOnly);

            Panel cTools = MakeCard(page, 0, 280, 464, 138, "Güncelleme, Rehber & Bakım");

            _btnCheckUpdate = MakeBtn(cTools, 12, 32, 212, 28, "Güncellemeleri Denetle");
            _btnCheckUpdate.Click += delegate
            {
                if (_owner != null && !_owner.IsDisposed)
                    _owner.CheckForUpdatesInteractive(this, _btnCheckUpdate);
            };

            _btnReleaseNotes = MakeBtn(cTools, 236, 32, 214, 28, "Güncelleme Notları");
            _btnReleaseNotes.Click += delegate
            {
                if (_owner != null && !_owner.IsDisposed)
                    _owner.OpenReleaseNotes(this, false);
            };

            _btnOpenGuide = MakeBtn(cTools, 12, 66, 212, 28, "Yardımcı Rehberi Aç");
            _btnOpenGuide.Click += delegate
            {
                if (_owner != null && !_owner.IsDisposed)
                    _owner.OpenOnboardingGuide(this);
                RefreshFromSettings();
            };

            _btnCenterBalloon = MakeBtn(cTools, 236, 66, 214, 28, "Balonu Ekrana Ortala");
            _btnCenterBalloon.Click += delegate
            {
                if (_balloon != null && !_balloon.IsDisposed)
                {
                    if (!_owner.IsBalloonChecked) _owner.SetBalloonChecked(true);
                    _balloon.RecenterOnPrimaryScreen();
                }
            };

            _btnResetAll = MakeBtn(cTools, 12, 100, 438, 28, "Tüm Ayarları Varsayılana Dön");
            _btnResetAll.Click += delegate { ResetEverythingToDefaults(); };

            Panel cUninstall = MakeCard(page, 0, 426, 464, 108, "Programı Bilgisayardan Kaldır");
            _btnUninstall = MakeBtn(cUninstall, 12, 32, 438, 30, "Çevirgeç'i Bilgisayardan Tamamen Kaldır");
            _btnUninstall.Click += delegate { UninstallApplicationCompletely(); };
            cUninstall.Controls.Add(new Label
            {
                Text = "Programı, yardımcı araçlarını, kısayollarını ve ayarlarını tamamen siler. Dönüştürdüğünüz dosyalara dokunulmaz.",
                Bounds = new Rectangle(12, 68, 438, 32),
                Font = new Font("Segoe UI", 8.0f),
                Tag = "muted"
            });
        }

        private void UninstallApplicationCompletely()
        {
            DialogResult res = DarkUi.ShowMessage(this,
                L.T(
                    "Çevirgeç uygulaması, tüm yardımcı araçları, kısayolları ve ayarları bilgisayarınızdan tamamen kaldırılsın mı?\n\nNot: Dönüştürdüğünüz veya indirdiğiniz kendi dosyalarınıza KESİNLİKLE dokunulmaz.",
                    "Completely uninstall Cevirgec, all bundled tools, shortcuts, and settings from your computer?\n\nNote: Your own converted or downloaded files will NEVER be touched."),
                L.T("Çevirgeç'i Kaldır", "Uninstall Cevirgec"),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (res != DialogResult.Yes) return;

            try { StartupShortcut.Apply(false); } catch { }

            // Gecici cevirgec_* klasor ve dosyalarini temizle
            try
            {
                string tmpRoot = System.IO.Path.GetTempPath();
                foreach (string d in System.IO.Directory.GetDirectories(tmpRoot, "cevirgec_*"))
                    try { System.IO.Directory.Delete(d, true); } catch { }
                foreach (string f in System.IO.Directory.GetFiles(tmpRoot, "cevirgec_*"))
                    try { System.IO.File.Delete(f); } catch { }
            }
            catch { }

            // Resmi kurulum kaldiricisini (unins000.exe) bul
            string progFilesDir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "Cevirgec");
            string localProgDir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Programs\Cevirgec");
            string uninsPath = System.IO.Path.Combine(AppTools.AppDir, "unins000.exe");
            if (!System.IO.File.Exists(uninsPath))
                uninsPath = System.IO.Path.Combine(progFilesDir, "unins000.exe");
            if (!System.IO.File.Exists(uninsPath))
                uninsPath = System.IO.Path.Combine(localProgDir, "unins000.exe");

            if (System.IO.File.Exists(uninsPath))
            {
                try
                {
                    System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = uninsPath,
                        Arguments = "/SILENT /NORESTART /PURGEDATA",
                        UseShellExecute = true
                    };
                    System.Diagnostics.Process.Start(psi);
                }
                catch (Exception ex)
                {
                    DarkUi.ShowMessage(this,
                        L.T("Kaldırma aracı başlatılamadı:\n", "Could not start uninstaller:\n") + ex.Message,
                        L.T("Çevirgeç'i Kaldır", "Uninstall Cevirgec"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }
                Close();
                if (_owner != null && !_owner.IsDisposed) _owner.QuitForUninstall();
                else Application.ExitThread();
                return;
            }

            // Kurulumsuz (tasinabilir) calistiriliyorsa ayarlar, onbellek ve kisayollari temizle
            try { if (System.IO.Directory.Exists(AppSettings.AppDataDir)) System.IO.Directory.Delete(AppSettings.AppDataDir, true); } catch { }
            try
            {
                string localCache = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cevirgec");
                if (System.IO.Directory.Exists(localCache)) System.IO.Directory.Delete(localCache, true);
            }
            catch { }
            string[] lnkDirs = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Start Menu\Programs"),
                Environment.GetFolderPath(Environment.SpecialFolder.Startup)
            };
            foreach (string ld in lnkDirs)
            {
                foreach (string ln in new string[] { "Çevirgeç.lnk", "Cevirgec.lnk" })
                {
                    try
                    {
                        string lp = System.IO.Path.Combine(ld, ln);
                        if (System.IO.File.Exists(lp)) System.IO.File.Delete(lp);
                    }
                    catch { }
                }
            }

            DarkUi.ShowMessage(this,
                L.T(
                    "Tüm Çevirgeç ayarları, kısayolları ve geçici dosyaları temizlendi.\nUygulama şimdi kapanacak; taşınabilir sürüm kullandığınız için isterseniz kalan klasörü doğrudan silebilirsiniz.\n\nUmarım Çevirgeç ihtiyacınızı gidermiştir, kullandığınız için teşekkür ederim. Ç.",
                    "All Cevirgec settings, shortcuts, and temporary files have been removed.\nThe app will now close; since you are running the portable version, you may delete the remaining folder directly.\n\nHope Cevirgec met your needs, thank you for using it. C."),
                L.T("Temizlik Tamamlandı", "Cleanup Completed"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            Close();
            if (_owner != null && !_owner.IsDisposed) _owner.QuitForUninstall();
            else Application.ExitThread();
        }

        private void ApplySizePx(int px, bool fromSlider)
        {
            int clamped = Math.Max(36, Math.Min(280, px));
            _settings.carkBoyutPx = clamped;
            _settings.carkLogoBoyut = Math.Max(45, Math.Min(180, (int)Math.Round(clamped * 100.0 / 80.0)));
            _settings.Save();

            _loading = true;
            try
            {
                if (fromSlider) _numSizePx.Value = clamped;
                else _tbSizePx.Value = Math.Max(_tbSizePx.Minimum, Math.Min(_tbSizePx.Maximum, clamped));

                if (_settings.carkSimgeBoyutPx < 36 && _numHubSizePx != null && _tbHubSizePx != null)
                {
                    _numHubSizePx.Value = clamped;
                    _tbHubSizePx.Value = Math.Max(_tbHubSizePx.Minimum, Math.Min(_tbHubSizePx.Maximum, clamped));
                }
            }
            finally { _loading = false; }

            UpdateHubSyncVisual();
            if (_balloon != null) _balloon.ApplyThemeAndSettings();
            _wheelPreview.Invalidate();
        }

        private void ApplyHubSizePx(int px, bool fromSlider)
        {
            int clamped = Math.Max(36, Math.Min(280, px));
            _settings.carkSimgeBoyutPx = clamped;
            _settings.Save();

            _loading = true;
            try
            {
                if (fromSlider) _numHubSizePx.Value = clamped;
                else _tbHubSizePx.Value = Math.Max(_tbHubSizePx.Minimum, Math.Min(_tbHubSizePx.Maximum, clamped));
            }
            finally { _loading = false; }

            UpdateHubSyncVisual();
            if (_balloon != null) _balloon.ApplyThemeAndSettings();
            _wheelPreview.Invalidate();
        }

        private void UpdateHubSyncVisual()
        {
            if (_btnHubSync == null) return;
            bool synced = (_settings == null || _settings.carkSimgeBoyutPx < 36);
            _btnHubSync.ForeColor = synced ? DarkUi.Accent : DarkUi.Text;
            _btnHubSync.FlatAppearance.BorderColor = synced ? DarkUi.Accent : DarkUi.Border;
            _btnHubSync.Invalidate();
        }

        public void RefreshFromSettings()
        {
            if (_loading || IsDisposed) return;
            LoadStateToUi();
            if (_wheelPreview != null && !_wheelPreview.IsDisposed) _wheelPreview.Invalidate();
        }

        private void LoadStateToUi()
        {
            _loading = true;
            try
            {
                _cbAppTheme.SelectedIndex = AppThemePalette.IndexOfId(_settings.appTema);
                _appBgSwatch.BackColor = _appBgColor;
                _appAccentSwatch.BackColor = _appAccentColor;
                _chkThemeShapeSync.Checked = _settings.carkTemaSekilUyar;

                int currentPx = _balloon != null ? _balloon.CollapsedDiameter : (_settings.carkBoyutPx >= 36 ? _settings.carkBoyutPx : 80);
                currentPx = Math.Max(36, Math.Min(280, currentPx));
                _tbSizePx.Value = Math.Max(_tbSizePx.Minimum, Math.Min(_tbSizePx.Maximum, currentPx));
                _numSizePx.Value = currentPx;

                int hubPx = (_settings.carkSimgeBoyutPx >= 36) ? _settings.carkSimgeBoyutPx : currentPx;
                hubPx = Math.Max(36, Math.Min(280, hubPx));
                if (_tbHubSizePx != null) _tbHubSizePx.Value = Math.Max(_tbHubSizePx.Minimum, Math.Min(_tbHubSizePx.Maximum, hubPx));
                if (_numHubSizePx != null) _numHubSizePx.Value = hubPx;
                UpdateHubSyncVisual();
                _tbOpacity.Value = Math.Max(35, Math.Min(100, (int)Math.Round(_settings.saydam * 100.0)));
                _cbLogoHarmony.SelectedIndex = Math.Max(0, Math.Min(WheelTheme.LogoHarmonyNames.Length - 1, _settings.carkLogoUyum));

                _cbShape.SelectedIndex = Math.Max(0, Math.Min(WheelTheme.ShapeNames.Length - 1, _settings.carkSekil));
                _cbFrameStyle.SelectedIndex = Math.Max(0, Math.Min(WheelTheme.FrameStyleNames.Length - 1, _settings.carkCerceveStil));
                _chkFrameEnabled.Checked = _settings.carkCerceveAcik && _settings.carkCerceveStil != 5;
                _tbFrameThick.Value = Math.Max(0, Math.Min(12, _settings.carkCerceveKalinlik));
                _frameColorSw.BackColor = string.IsNullOrWhiteSpace(_settings.carkCerceveRenk)
                    ? ((_balloon != null && _balloon.CurrentTheme != null) ? _balloon.CurrentTheme.RingStart : DarkUi.Accent)
                    : _frameColor;

                _rbWheelAuto.Checked = (_settings.carkTemaMod == 0);
                _rbWheelApp.Checked = (_settings.carkTemaMod == 1);
                _rbWheelCustom.Checked = (_settings.carkTemaMod == 2);

                _wheelBgSw.BackColor = _wheelBgColor;
                _wheelR1Sw.BackColor = _wheelR1Color;
                _wheelR2Sw.BackColor = _wheelR2Color;
                int presetMatch = 0;
                for (int i = 0; i < WheelTheme.WheelPresetIds.Length; i++)
                {
                    Color pbg, pr1, pr2;
                    WheelTheme.GetWheelPresetColors(WheelTheme.WheelPresetIds[i], out pbg, out pr1, out pr2);
                    if (pbg.ToArgb() == _wheelBgColor.ToArgb() && pr1.ToArgb() == _wheelR1Color.ToArgb())
                    {
                        presetMatch = i;
                        break;
                    }
                }
                _cbWheelPreset.SelectedIndex = presetMatch;

                _chkBalloon.Checked = _owner != null ? _owner.IsBalloonChecked : _settings.balonAcik;
                _chkShortcut.Checked = _owner != null ? _owner.ShortcutEnabled : _settings.kisayolAcik;
                _chkAutoStart.Checked = _settings.otoBaslat;
                if (_chkAutoUpdate != null) _chkAutoUpdate.Checked = _settings.otoGuncelleme;
                if (_chkShowGuide != null) _chkShowGuide.Checked = !_settings.rehberGoruldu;
                if (_chkRamSaver != null) _chkRamSaver.Checked = _settings.ramTasarruf;
                if (_chkPptxImagesOnly != null) _chkPptxImagesOnly.Checked = _settings.pptxSadeceGorsel;
                if (_cbLanguage != null) _cbLanguage.SelectedIndex = string.Equals(_settings.dil, "en", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                if (_cbMenuFont != null) _cbMenuFont.SelectedIndex = Math.Max(0, Math.Min(2, _settings.menuYaziBoyut));

                UpdateLabels();
                UpdateColorControlsEnabled();
            }
            finally { _loading = false; }
            LoadWheelActionsToUi();
        }

        private void UpdateLabels()
        {
            _lblOpacityVal.Text = string.Format("%{0}", _tbOpacity.Value);
            _lblFrameThickVal.Text = string.Format("{0} px", _tbFrameThick.Value);
        }

        private void ResetEverythingToDefaults()
        {
            DialogResult res = DarkUi.ShowMessage(this,
                L.T(
                    "Tüm tema, balon/çark, özel logo, çark özellikleri, dil, kısayol ve dönüştürücü ayarları fabrika varsayılanlarına döndürülsün mü?",
                    "Reset all theme, balloon/wheel, custom logo, wheel actions, language, shortcut and converter settings to factory defaults?"),
                L.T("Varsayılana Dön", "Reset to Defaults"),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (res != DialogResult.Yes) return;

            if (_owner != null)
            {
                _owner.ResetAllSettingsToDefaults();
            }
            else
            {
                _settings.ResetToDefaults();
                DarkUi.ApplyThemeFromSettings(_settings);
                L.SetLanguage(_settings.dil);
                if (_balloon != null && !_balloon.IsDisposed) _balloon.ResetDefaultLogo();
                _settings.Save();
            }

            _appBgColor = DarkUi.ParseHexColor(_settings.appCustomBg, Color.FromArgb(14, 18, 30));
            _appAccentColor = DarkUi.ParseHexColor(_settings.appCustomAccent, Color.FromArgb(196, 249, 120));
            _wheelBgColor = DarkUi.ParseHexColor(_settings.carkBgRenk, Color.FromArgb(16, 22, 36));
            _wheelR1Color = DarkUi.ParseHexColor(_settings.carkVurgu1, Color.FromArgb(196, 249, 120));
            _wheelR2Color = DarkUi.ParseHexColor(_settings.carkVurgu2, Color.FromArgb(45, 196, 180));
            _frameColor = _wheelR1Color;

            LoadStateToUi();
            ApplyThemeToSelf();
            L.ApplyToControl(this);
            if (_wheelPreview != null) _wheelPreview.Invalidate();
        }

        private void UpdateColorControlsEnabled()
        {
            // Balon/cark renk dugmeleri her zaman tiklanabilir kalsin; tiklaninca otomatik Ayrı/Ozel moda gecer (siyah pasif yazi olusmaz)
            _btnWheelBg.Enabled = true;
            _btnWheelR1.Enabled = true;
            _btnWheelR2.Enabled = true;

            bool hasFrame = _chkFrameEnabled.Checked && _cbFrameStyle.SelectedIndex != 5;
            _cbFrameStyle.Enabled = _chkFrameEnabled.Checked;
            _tbFrameThick.Enabled = hasFrame;
            _btnFrameColor.Enabled = hasFrame;
            _btnFrameColorAuto.Enabled = hasFrame;
            _btnFrameColor.Invalidate();
            _btnFrameColorAuto.Invalidate();
        }

        private void ApplyAppThemeLive()
        {
            int idx = _cbAppTheme.SelectedIndex;
            if (idx < 0 || idx >= AppThemePalette.PresetIds.Length) idx = 0;
            _settings.appTema = AppThemePalette.PresetIds[idx];
            _settings.appCustomBg = DarkUi.ToHexColor(_appBgColor);
            _settings.appCustomAccent = DarkUi.ToHexColor(_appAccentColor);
            _settings.Save();

            DarkUi.ApplyThemeFromSettings(_settings);
            if (_owner != null) _owner.ApplyAppTheme();
            if (_balloon != null) _balloon.ApplyThemeAndSettings();
            if (string.IsNullOrWhiteSpace(_settings.carkCerceveRenk))
                _frameColorSw.BackColor = (_balloon != null && _balloon.CurrentTheme != null) ? _balloon.CurrentTheme.RingStart : DarkUi.Accent;
            ApplyThemeToSelf();
            _wheelPreview.Invalidate();
        }

        private void ApplyThemeToSelf()
        {
            BackColor = DarkUi.Bg;
            ForeColor = DarkUi.Text;
            if (IsHandleCreated) NativeMethods.ApplyDarkTitleBar(Handle);

            if (_navRail != null) { _navRail.BackColor = DarkUi.Surface; _navRail.Invalidate(); }
            if (_pageHost != null) _pageHost.BackColor = DarkUi.Bg;
            foreach (Panel pg in _pages)
            {
                pg.BackColor = DarkUi.Bg;
                DarkUi.ApplyDarkScrollbar(pg);
                ApplyThemeToContainer(pg);
            }
            if (_navRail != null) ApplyThemeToContainer(_navRail);
            if (_previewCard != null)
            {
                _previewCard.BackColor = DarkUi.Surface;
                ApplyThemeToContainer(_previewCard);
                _previewCard.Invalidate();
            }
            if (_wheelPreview != null) _wheelPreview.BackColor = DarkUi.ListBg;
            StyleNavButtons();
            if (_btnResetDefaults != null)
            {
                _btnResetDefaults.BackColor = DarkUi.IsLight ? Color.FromArgb(248, 232, 235) : Color.FromArgb(42, 28, 36);
                _btnResetDefaults.ForeColor = DarkUi.IsLight ? Color.FromArgb(148, 42, 58) : Color.FromArgb(240, 192, 198);
                _btnResetDefaults.FlatAppearance.BorderColor = DarkUi.IsLight ? Color.FromArgb(224, 178, 186) : Color.FromArgb(92, 54, 66);
                _btnResetDefaults.Invalidate();
            }
            if (_btnUninstall != null)
            {
                _btnUninstall.BackColor = DarkUi.IsLight ? Color.FromArgb(250, 228, 232) : Color.FromArgb(48, 26, 34);
                _btnUninstall.ForeColor = DarkUi.IsLight ? Color.FromArgb(156, 36, 52) : Color.FromArgb(248, 182, 190);
                _btnUninstall.FlatAppearance.BorderColor = DarkUi.IsLight ? Color.FromArgb(228, 168, 178) : Color.FromArgb(118, 56, 70);
                _btnUninstall.Invalidate();
            }
            if (_btnClose != null)
            {
                _btnClose.BackColor = DarkUi.Accent;
                _btnClose.ForeColor = DarkUi.Current.AccentText;
            }
            UpdateHubSyncVisual();
            Invalidate(true);
        }

        private void ApplyThemeToContainer(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                string tg = Convert.ToString(child.Tag);
                if (tg == "swatch" || tg == "navbtn" || child == _wheelPreview) continue;
                if (child is Panel)
                {
                    if (tg == "card") child.BackColor = DarkUi.Surface;
                    child.Invalidate();
                    ApplyThemeToContainer(child);
                }
                else if (child is Label)
                {
                    child.ForeColor = tg == "accent" ? DarkUi.Accent : (tg == "muted" ? DarkUi.Muted : DarkUi.Text);
                    child.BackColor = parent.BackColor;
                }
                else if (child is RadioButton)
                {
                    RadioButton rb = (RadioButton)child;
                    rb.UseVisualStyleBackColor = false;
                    rb.ForeColor = rb.Enabled ? DarkUi.Text : DarkUi.Muted;
                    rb.BackColor = parent.BackColor;
                }
                else if (child is CheckBox)
                {
                    CheckBox cb = (CheckBox)child;
                    cb.UseVisualStyleBackColor = false;
                    cb.ForeColor = cb.Enabled ? DarkUi.Text : DarkUi.Muted;
                    cb.BackColor = parent.BackColor;
                }
                else if (child is TrackBar)
                {
                    child.BackColor = parent.BackColor;
                }
                else if (child is NumericUpDown)
                {
                    child.BackColor = DarkUi.ListBg;
                    child.ForeColor = DarkUi.Text;
                    foreach (Control sub in child.Controls)
                    {
                        sub.BackColor = DarkUi.ListBg;
                        sub.ForeColor = DarkUi.Text;
                    }
                }
                else if (child is Button)
                {
                    Button b = (Button)child;
                    b.UseVisualStyleBackColor = false;
                    b.BackColor = DarkUi.ListBg;
                    b.ForeColor = DarkUi.Text;
                    b.FlatAppearance.BorderColor = DarkUi.Border;
                    b.Invalidate();
                }
                else if (child is ComboBox)
                {
                    child.BackColor = DarkUi.Surface;
                    child.ForeColor = DarkUi.Text;
                    child.Invalidate();
                }
            }
        }

        private static Color? PickColor(Color initial)
        {
            using (ColorDialog cd = new ColorDialog { Color = initial, FullOpen = true })
            {
                if (cd.ShowDialog() == DialogResult.OK) return cd.Color;
                return null;
            }
        }

        private string GetPreviewSampleExt()
        {
            int idx = _cbPreviewExt != null ? _cbPreviewExt.SelectedIndex : 0;
            if (idx == 1) return ".pdf";
            if (idx == 2) return ".pptx";
            if (idx == 3) return ".mp4";
            return ".png";
        }

        private void WheelPreview_Paint(object sender, PaintEventArgs e)
        {
            if (_wheelPreview == null || _wheelPreview.Width < 40 || _wheelPreview.Height < 40) return;
            try
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                WheelTheme th = (_balloon != null && !_balloon.IsDisposed && _balloon.CurrentTheme != null) ? _balloon.CurrentTheme : WheelTheme.CreateDefault();
                Image logo = (_balloon != null && !_balloon.IsDisposed) ? _balloon.GetRenderLogo() : null;
                Image exactOrig = (_balloon != null && !_balloon.IsDisposed && _balloon.ShouldDrawExactOriginalLogo()) ? _balloon.CurrentLogo : null;
                int shapeId = _settings.carkSekil;
                int frameStyle = (!_settings.carkCerceveAcik || _settings.carkCerceveStil == 5) ? 5 : _settings.carkCerceveStil;
                float frameThick = _settings.carkCerceveKalinlik;
                string frameHex = _settings.carkCerceveRenk;
                int w = _wheelPreview.Width;

                // Üst: Açık çark canlı dilim önizlemesi (kullanicinin sectigi ozelliklerle!)
                int dw = 186;
                int dx = (w - dw) / 2;
                int dy = 12;
                Rectangle rect = new Rectangle(dx, dy, dw, dw);
                string[] sample = BalloonForm.GetOptionsForExtension(GetPreviewSampleExt(), _settings);
                if (sample == null || sample.Length == 0) sample = new string[] { "png", "jpg", "pdf" };

                int realPx = (_balloon != null && !_balloon.IsDisposed) ? _balloon.CollapsedDiameter : (int)_numSizePx.Value;
                int hubRealPx = (_balloon != null && !_balloon.IsDisposed) ? _balloon.WheelHubDiameter : (_settings.carkSimgeBoyutPx >= 36 ? _settings.carkSimgeBoyutPx : realPx);
                int wheelOuterRealPx = (_balloon != null && !_balloon.IsDisposed) ? _balloon.WheelOuterDiameter : Math.Max(320, hubRealPx + 204);
                float pHubOuter = Math.Max(28f, Math.Min(dw * 0.62f, dw * ((float)hubRealPx / Math.Max(200f, (float)wheelOuterRealPx))));
                float pInnerR = pHubOuter * 0.5f;
                float pOuterR = dw * 0.5f - 4f;
                float pBand = Math.Max(18f, pOuterR - pInnerR);
                float pMidR = pInnerR + pBand * 0.53f;

                Color safeTxt = DarkUi.GetContrastText(th.SurfaceBg);
                using (LinearGradientBrush grad = new LinearGradientBrush(rect, th.RingStart, th.RingEnd, 45f))
                using (SolidBrush bg = new SolidBrush(th.SurfaceBg))
                using (SolidBrush cbg = new SolidBrush(th.CenterBg))
                using (Pen ring = new Pen(grad, 2.5f))
                using (Pen div = new Pen(th.Divider, 1f))
                using (SolidBrush txtBr = new SolidBrush(safeTxt))
                using (SolidBrush hTxtBr = new SolidBrush(th.HoverText))
                using (StringFormat fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.FillEllipse(bg, dx + 2, dy + 2, dw - 4, dw - 4);
                    g.DrawEllipse(ring, dx + 2, dy + 2, dw - 4, dw - 4);
                    float step = 360f / sample.Length;
                    double pHalfRad = (step * 0.5) * Math.PI / 180.0;
                    float pChord = (float)(2.0 * pMidR * Math.Sin(pHalfRad));
                    float pBoxW = (sample.Length == 2) ? Math.Min(dw * 0.44f, pBand * 1.4f) : Math.Max(26f, Math.Min(pBand * 0.94f, pChord * 0.88f));
                    float pBoxH = Math.Max(18f, Math.Min(28f, Math.Min(pBand * 0.74f, pChord * 0.80f)));
                    float pMaxPt = (sample.Length <= 6) ? 6.6f : ((sample.Length <= 8) ? 5.9f : 5.3f);

                    for (int i = 0; i < sample.Length; i++)
                    {
                        if (sample.Length == 1)
                        {
                            g.FillEllipse(grad, dx + 6, dy + 6, dw - 12, dw - 12);
                            float pTopY = dy + Math.Max(6f, (dw * 0.5f - pInnerR - 20f) * 0.5f + 2f);
                            BalloonForm.DrawFittedWheelText(g, L.Tr(sample[0]), "Segoe UI Semibold", 6.8f, 4.8f, hTxtBr, null, false, new RectangleF(dx + 20, pTopY, dw - 40, 22), fmt);
                        }
                        else
                        {
                            if (i == 0) g.FillPie(grad, dx + 5, dy + 5, dw - 10, dw - 10, i * step + 1f, step - 2f);
                            double rad = i * step * Math.PI / 180.0;
                            g.DrawLine(div,
                                (float)(dx + dw / 2.0 + pInnerR * Math.Cos(rad)), (float)(dy + dw / 2.0 + pInnerR * Math.Sin(rad)),
                                (float)(dx + dw / 2.0 + pOuterR * Math.Cos(rad)), (float)(dy + dw / 2.0 + pOuterR * Math.Sin(rad)));
                            double rm = (i + 0.5) * step * Math.PI / 180.0;
                            RectangleF box = new RectangleF(
                                (float)(dx + dw / 2.0 + pMidR * Math.Cos(rm) - pBoxW / 2.0),
                                (float)(dy + dw / 2.0 + pMidR * Math.Sin(rm) - pBoxH / 2.0),
                                pBoxW, pBoxH);
                            GraphicsState st = g.Save();
                            try
                            {
                                using (GraphicsPath pWedge = new GraphicsPath())
                                {
                                    pWedge.AddPie(dx + 5, dy + 5, dw - 10, dw - 10, i * step + 0.8f, Math.Max(1f, step - 1.6f));
                                    using (Region pReg = new Region(pWedge))
                                    using (GraphicsPath pHubEx = new GraphicsPath())
                                    {
                                        pHubEx.AddEllipse(dx + dw / 2f - pInnerR, dy + dw / 2f - pInnerR, pInnerR * 2f, pInnerR * 2f);
                                        pReg.Exclude(pHubEx);
                                        g.SetClip(pReg, CombineMode.Intersect);
                                        BalloonForm.DrawFittedWheelText(g, L.Tr(sample[i]), "Segoe UI Semibold", pMaxPt, 4.6f, i == 0 ? hTxtBr : txtBr, null, false, box, fmt);
                                    }
                                }
                            }
                            finally { g.Restore(st); }
                        }
                    }

                    RectangleF hubRect = new RectangleF(dx + (dw - pHubOuter) / 2f, dy + (dw - pHubOuter) / 2f, pHubOuter, pHubOuter);
                    if (exactOrig != null)
                    {
                        try { g.DrawImage(exactOrig, RectangleF.Inflate(hubRect, -1f, -1f)); } catch { }
                    }
                    else
                    {
                        float hubFrameThick = Math.Min(frameThick, 4f);
                        float pEdgePad = frameStyle == 5 ? 1.5f : Math.Max(1.5f, hubFrameThick * 0.35f + (frameStyle == 4 ? 3.5f : 1f));
                        if (pEdgePad > pHubOuter * 0.2f) pEdgePad = pHubOuter * 0.2f;
                        RectangleF pShapeRect = RectangleF.Inflate(hubRect, -pEdgePad, -pEdgePad);
                        using (GraphicsPath hubPath = WheelTheme.CreateShapePath(shapeId, pShapeRect))
                            g.FillPath(cbg, hubPath);
                        WheelTheme.DrawLogoInsideShape(g, logo, shapeId, pShapeRect, frameStyle, hubFrameThick);
                        WheelTheme.DrawWheelFrame(g, shapeId, pShapeRect, th, frameStyle, hubFrameThick, frameHex);
                    }
                }

                // Ayırıcı etiket
                using (SolidBrush lblBr = new SolidBrush(DarkUi.Muted))
                using (Font lblFnt = new Font("Segoe UI", 8.0f))
                using (StringFormat fmt = new StringFormat { Alignment = StringAlignment.Center })
                    g.DrawString(L.T("Kapalı Balon & Çerçeve", "Collapsed Wheel & Frame"), lblFnt, lblBr, new RectangleF(0, 206, w, 18), fmt);

                // Orta: Kapalı yüzen ikon önizlemesi
                int drawSize = Math.Max(36, Math.Min(126, (int)Math.Round(realPx * 0.56 + 22)));
                int mx = (w - drawSize) / 2;
                int my = 228 + (134 - drawSize) / 2;
                if (exactOrig != null)
                {
                    try { g.DrawImage(exactOrig, new RectangleF(mx + 2, my + 2, Math.Max(12f, drawSize - 4f), Math.Max(12f, drawSize - 4f))); } catch { }
                }
                else
                {
                    float edgePad = frameStyle == 5 ? 2f : Math.Max(2f, frameThick * 0.45f + (frameStyle == 4 ? 7f : 1.5f));
                    RectangleF mBounds = new RectangleF(mx + edgePad, my + edgePad, Math.Max(12f, drawSize - edgePad * 2f), Math.Max(12f, drawSize - edgePad * 2f));
                    using (GraphicsPath mPath = WheelTheme.CreateShapePath(shapeId, mBounds))
                    using (SolidBrush mb = new SolidBrush(th.CenterBg))
                        g.FillPath(mb, mPath);
                    WheelTheme.DrawLogoInsideShape(g, logo, shapeId, mBounds, frameStyle, frameThick);
                    WheelTheme.DrawWheelFrame(g, shapeId, mBounds, th, frameStyle, frameThick, frameHex);
                }

                using (SolidBrush capBr = new SolidBrush(DarkUi.Muted))
                using (Font capFnt = new Font("Segoe UI", 8.0f))
                using (StringFormat fmt = new StringFormat { Alignment = StringAlignment.Center })
                {
                    string vTag = (_balloon != null && !_balloon.IsDisposed && _balloon.HasVideoLogo) ? L.T("  ·  Video 15sn", "  ·  15s Video") : "";
                    string sizeTag = (hubRealPx == realPx)
                        ? string.Format("{0} px", realPx)
                        : string.Format("{0} / {1} px", realPx, hubRealPx);
                    g.DrawString(string.Format("{0}  ·  {1}{2}", L.Tr(WheelTheme.ShapeNames[Math.Max(0, Math.Min(7, shapeId))]), sizeTag, vTag),
                        capFnt, capBr, new RectangleF(0, 368, w, 18), fmt);
                }

                // Alt: Canli Sag-Tik Menu Kontrast Onizleme Seridi
                MenuThemeColors mpal = DarkUi.GetWheelMenuColors(th, _settings.carkTemaMod);
                Rectangle mRect = new Rectangle(10, 394, w - 20, 38);
                using (SolidBrush mBg = new SolidBrush(mpal.Bg))
                using (Pen mBdr = new Pen(mpal.Border, 1f))
                using (SolidBrush mHover = new SolidBrush(mpal.HoverBg))
                using (SolidBrush mDot = new SolidBrush(mpal.Accent))
                {
                    g.FillRectangle(mBg, mRect);
                    g.FillRectangle(mHover, mRect.X + 3, mRect.Y + 4, mRect.Width - 6, mRect.Height - 8);
                    g.DrawRectangle(mBdr, mRect);
                    g.FillEllipse(mDot, mRect.X + 9, mRect.Y + 13, 12, 12);
                    TextRenderer.DrawText(g, L.T("Sağ tık menü önizleme", "Right-click menu preview"),
                        DarkUi.GetMenuFont(),
                        new Rectangle(mRect.X + 26, mRect.Y, mRect.Width - 30, mRect.Height),
                        mpal.HoverText,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                }
            }
            catch { }
        }
    }
}
