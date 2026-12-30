using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Cevirgec
{
    /// <summary>
    /// Ilk kurulumda tema secimi (veya varsayilanla devam) ve 5 adimlik kullanim rehberi sunar.
    /// Aktif temayla (Koyu/Acik tum temalar) anlik senkronize olur; kapaninca bir daha acilmaz,
    /// isteyen "? Rehber", tepsi menusu veya Ayarlar'dan diledigi zaman tekrar acabilir.
    /// </summary>
    internal sealed class OnboardingForm : Form
    {
        private sealed class GuideSlide
        {
            public string BadgeTr, BadgeEn;
            public string TitleTr, TitleEn;
            public string[] BulletsTr, BulletsEn;
        }

        private sealed class ThemeCardHit
        {
            public string ThemeId;
            public string ShortNameTr;
            public string ShortNameEn;
            public Rectangle Rect;
        }

        private readonly MainForm _owner;
        private readonly AppSettings _settings;
        private readonly GuideSlide[] _slides;
        private readonly ThemeCardHit[] _themeCards;
        private int _index;
        private int _hoverThemeIdx = -1;

        private Panel _topCard;
        private Panel _artPanel;
        private Panel _dotsPanel;
        private Panel _sepLine;
        private Label _lblStepCounter;
        private Label _lblBadge;
        private Label _lblTitle;
        private Label _lblBody;
        private CheckBox _chkDontShowAgain;
        private Button _btnDefaultContinue;
        private Button _btnSkip;
        private Button _btnPrev;
        private Button _btnNext;

        public OnboardingForm(MainForm owner, AppSettings settings)
        {
            _owner = owner;
            _settings = settings;
            _slides = BuildSlides();
            _themeCards = BuildThemeCards();

            Text = L.T("Çevirgeç — Hızlı Kullanım Rehberi", "Cevirgec — Quick Start Guide");
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(700, 526);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = DarkUi.Bg;
            ForeColor = DarkUi.Text;
            Font = new Font("Segoe UI", 9.3f);
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            UpdateStyles();

            Icon ico = AppTools.LoadAppIcon();
            if (ico != null) Icon = ico;

            BuildUi();
            ApplyThemeToSelf();
            RenderSlide();

            Shown += delegate { NativeMethods.ApplyDarkTitleBar(Handle); };
            FormClosing += delegate { PersistPreference(); };
        }

        private static ThemeCardHit[] BuildThemeCards()
        {
            // 7 hazir tema (ustte 4, altta ortalanmis 3 kart -> 660x182 alanina sifir tasma ile oturur)
            string[,] defs = new string[,]
            {
                { "night",   "Gece / Mint",     "Night / Mint" },
                { "ocean",   "Derin Okyanus",   "Deep Ocean" },
                { "purple",  "Mor Stüdyo",      "Purple Studio" },
                { "emerald", "Zümrüt",          "Emerald" },
                { "amber",   "Kömür & Kehribar","Charcoal & Amber" },
                { "crimson", "Koyu Yakut",      "Dark Crimson" },
                { "light",   "Açık (Gündüz)",   "Light (Daylight)" }
            };
            ThemeCardHit[] cards = new ThemeCardHit[7];
            for (int i = 0; i < 7; i++)
            {
                int x, y;
                if (i < 4)
                {
                    x = 16 + i * 160;
                    y = 14;
                }
                else
                {
                    x = 96 + (i - 4) * 160;
                    y = 96;
                }
                cards[i] = new ThemeCardHit
                {
                    ThemeId = defs[i, 0],
                    ShortNameTr = defs[i, 1],
                    ShortNameEn = defs[i, 2],
                    Rect = new Rectangle(x, y, 148, 72)
                };
            }
            return cards;
        }

        private static GuideSlide[] BuildSlides()
        {
            return new GuideSlide[]
            {
                new GuideSlide
                {
                    BadgeTr = "1 / 6  ·  HOŞ GELDİNİZ & TEMA SEÇİMİ",
                    BadgeEn = "1 / 6  ·  WELCOME & THEME",
                    TitleTr = "Görünümünüzü Seçin veya Varsayılanla Devam Edin",
                    TitleEn = "Choose Your Theme or Continue with Default",
                    BulletsTr = new string[]
                    {
                        "• Yukarıdaki temalardan birine tıklayarak uygulamanın ve bu rehberin görünümünü anında değiştirebilirsiniz.",
                        "• Varsayılan Gece / Mint temasıyla devam etmek için 'Varsayılanla Devam Et' veya 'İleri →' düğmesine basın.",
                        "• Seçtiğiniz temayı daha sonra Ayarlar'dan veya balona sağ tıklayarak dilediğiniz zaman değiştirebilirsiniz."
                    },
                    BulletsEn = new string[]
                    {
                        "• Click any theme card above to preview and apply it live to both the app and this guide.",
                        "• Click 'Continue with Default' to use Night / Mint, or 'Next →' to keep your chosen theme.",
                        "• You can change the theme anytime later in Settings or from the floating balloon right-click menu."
                    }
                },
                new GuideSlide
                {
                    BadgeTr = "2 / 6  ·  HIZLI DÖNÜŞTÜRME",
                    BadgeEn = "2 / 6  ·  FAST CONVERSION",
                    TitleTr = "Sürükle, Bırak ve Saniyeler İçinde Dönüştür",
                    TitleEn = "Drag, Drop, and Convert in Seconds",
                    BulletsTr = new string[]
                    {
                        "• Görsel (PNG, JPG, WEBP, HEIC…), PDF, Office (Word, PowerPoint, Excel), video ve ses dosyalarını ana pencereye bırakın.",
                        "• Birden fazla dosya seçtiğinizde toplu dosya adı belirleyebilir veya orijinal adları koruyabilirsiniz.",
                        "• Tüm dönüşümler tamamen bilgisayarınızda (çevrimdışı) çalışır; dosyalarınız hiçbir sunucuya gönderilmez."
                    },
                    BulletsEn = new string[]
                    {
                        "• Drop images (PNG, JPG, WEBP, HEIC…), PDFs, Office docs (Word, PowerPoint, Excel), video, or audio into the main window.",
                        "• Set a custom batch name for multiple files or keep each file's original name.",
                        "• All conversions run 100% locally offline — your files never leave your PC."
                    }
                },
                new GuideSlide
                {
                    BadgeTr = "3 / 6  ·  YÜZEN BALON & ÇARK",
                    BadgeEn = "3 / 6  ·  FLOATING WHEEL",
                    TitleTr = "Masaüstü Balonu ve Ctrl + Sol Tık Kısayolu",
                    TitleEn = "Floating Balloon & Ctrl + Left-Drag Shortcut",
                    BulletsTr = new string[]
                    {
                        "• Herhangi bir dosya veya klasörü masaüstündeki balonun üzerine sürükleyin; anında hızlı işlem çarkı açılır.",
                        "• Balon gizliyken bile bir dosyayı Ctrl + Sol Tık ile sürüklediğinizde çark doğrudan imlecinizde açılır.",
                        "• Balona sağ tıklayarak boyut, şekil, 15 sn video logo ve 'Sunum → Görsel: Arka planla al' ayarını anında değiştirin."
                    },
                    BulletsEn = new string[]
                    {
                        "• Drag any file or folder onto the floating balloon to open the instant conversion wheel.",
                        "• Even when hidden, holding Ctrl + Left-Drag on a file opens the wheel right under your cursor.",
                        "• Right-click the balloon to adjust size, shape, 15s video logo, or toggle slide background export."
                    }
                },
                new GuideSlide
                {
                    BadgeTr = "4 / 6  ·  DÜZENLENEBİLİR PDF & OFİS",
                    BadgeEn = "4 / 6  ·  EDITABLE PDF & OFFICE",
                    TitleTr = "Düzenlenebilir PDF (OCR), Word, Kırpma ve Birleştirme",
                    TitleEn = "Editable PDF (OCR), Word, Cropping & Merging",
                    BulletsTr = new string[]
                    {
                        "• Düzenlenebilir PDF: Görsellerden ve taranmış PDF'lerden Windows yerleşik OCR ile metinleri seçilebilir PDF üretir.",
                        "• Ana pencereden PDF → Word (DOCX), PDF küçült, PDF şifrele (AES-256) ve Metni kopyala (OCR) araçlarını kullanın.",
                        "• Ek araçlar çarkı daraltmamak için isteğe bağlıdır; Ayarlar → Çark Özellikleri'nden istediğinizi çarka ekleyebilirsiniz."
                    },
                    BulletsEn = new string[]
                    {
                        "• Editable PDF: Uses Windows built-in OCR to turn images and scanned PDFs into selectable, searchable PDFs.",
                        "• Access PDF → Word (DOCX), Compress PDF, Encrypt PDF (AES-256), and Copy Text (OCR) from the main window.",
                        "• Extra tools stay optional so the wheel stays roomy — customize slices anytime in Settings → Wheel Features."
                    }
                },
                new GuideSlide
                {
                    BadgeTr = "5 / 6  ·  STÜDYO & YOUTUBE HD",
                    BadgeEn = "5 / 6  ·  STUDIO & YOUTUBE HD",
                    TitleTr = "Stüdyo Düzenleyici ve YouTube HD MP4 / MP3",
                    TitleEn = "Media Studio & YouTube HD MP4 / MP3",
                    BulletsTr = new string[]
                    {
                        "• Stüdyo ile resimlere yazı/logo/filtre ekleyin, videoları kırpın/birleştirin veya 15 sn çark videosu yapın.",
                        "• Üstteki 'YouTube İndir' sekmesinden bağlantıyı yapıştırıp ön izlemeyle Full HD MP4 veya 320 kbps MP3 indirin.",
                        "• 'Sayfa Kırp' ile istemediğiniz sayfaları (örn. 1-6) çıkarıp kalanları kaydedin; 'Birleştir' ile belgeleri sıralayın."
                    },
                    BulletsEn = new string[]
                    {
                        "• Use Studio to add text/logos/filters to images, trim or merge videos, or create a 15s wheel video logo.",
                        "• Open the 'YouTube Downloader' tab to preview covers and download Full HD MP4 or 320 kbps MP3.",
                        "• Use 'Crop Pages' to remove unwanted pages (e.g. 1-6) and keep the rest; use 'Merge' to combine files."
                    }
                },
                new GuideSlide
                {
                    BadgeTr = "6 / 6  ·  PERFORMANS & GÜNCELLEME",
                    BadgeEn = "6 / 6  ·  PERFORMANCE & UPDATES",
                    TitleTr = "Oyun Koruması, Düşük RAM ve Tek Tıkla Güncelleme",
                    TitleEn = "Game Guard, Low RAM & One-Click Updates",
                    BulletsTr = new string[]
                    {
                        "• Tam ekran oyun açıldığında Çevirgeç kendini ve balonu otomatik duraklatır, oyundan çıkınca devam eder.",
                        "• Ayarlar → Genel & Sistem'den RAM tasarruf modunu açabilir, tek tıkla güncelleme kontrolü yapabilirsiniz.",
                        "• Bu rehberi istediğiniz zaman ana ekrandaki '? Rehber' düğmesinden veya Ayarlar'dan tekrar açabilirsiniz."
                    },
                    BulletsEn = new string[]
                    {
                        "• Automatically pauses conversions and hides the balloon during fullscreen games, resuming when you exit.",
                        "• Enable RAM Saver Mode or check for one-click updates anytime in Settings → General & System.",
                        "• Re-open this guide anytime from the '? Guide' button on the main window or inside Settings."
                    }
                }
            };
        }

        private void BuildUi()
        {
            _topCard = new Panel
            {
                Bounds = new Rectangle(18, 16, 664, 186),
                BackColor = DarkUi.Surface
            };
            _topCard.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen border = new Pen(DarkUi.Border))
                    e.Graphics.DrawRectangle(border, 0, 0, _topCard.Width - 1, _topCard.Height - 1);
            };
            Controls.Add(_topCard);

            _artPanel = new Panel
            {
                Bounds = new Rectangle(2, 2, 660, 182),
                BackColor = DarkUi.Surface
            };
            try
            {
                typeof(Control).GetProperty("DoubleBuffered",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .SetValue(_artPanel, true, null);
            }
            catch { }
            _artPanel.Paint += ArtPanel_Paint;
            _artPanel.MouseMove += ArtPanel_MouseMove;
            _artPanel.MouseLeave += delegate
            {
                if (_hoverThemeIdx != -1) { _hoverThemeIdx = -1; _artPanel.Cursor = Cursors.Default; _artPanel.Invalidate(); }
            };
            _artPanel.MouseClick += ArtPanel_MouseClick;
            _topCard.Controls.Add(_artPanel);

            _lblBadge = new Label
            {
                Bounds = new Rectangle(20, 214, 536, 22),
                Font = new Font("Segoe UI Semibold", 8.6f),
                ForeColor = DarkUi.Accent,
                UseMnemonic = false
            };
            Controls.Add(_lblBadge);

            _lblStepCounter = new Label
            {
                Bounds = new Rectangle(572, 214, 108, 22),
                Font = new Font("Segoe UI", 8.4f),
                ForeColor = DarkUi.Muted,
                TextAlign = ContentAlignment.MiddleRight,
                UseMnemonic = false
            };
            Controls.Add(_lblStepCounter);

            _lblTitle = new Label
            {
                Bounds = new Rectangle(20, 240, 660, 30),
                Font = new Font("Segoe UI Semibold", 12.5f),
                ForeColor = DarkUi.Text,
                UseMnemonic = false
            };
            Controls.Add(_lblTitle);

            _lblBody = new Label
            {
                Bounds = new Rectangle(20, 278, 660, 146),
                Font = new Font("Segoe UI", 9.3f),
                ForeColor = DarkUi.Muted,
                UseMnemonic = false
            };
            Controls.Add(_lblBody);

            _dotsPanel = new Panel
            {
                Bounds = new Rectangle(20, 430, 660, 18),
                BackColor = DarkUi.Bg
            };
            _dotsPanel.Paint += DotsPanel_Paint;
            Controls.Add(_dotsPanel);

            _sepLine = new Panel { Bounds = new Rectangle(18, 458, 664, 1), BackColor = DarkUi.Border };
            Controls.Add(_sepLine);

            _chkDontShowAgain = new CheckBox
            {
                Text = L.T("Açılışta tekrar gösterme", "Don't show on startup again"),
                Bounds = new Rectangle(20, 477, 226, 24),
                Checked = true,
                ForeColor = DarkUi.Muted,
                BackColor = DarkUi.Bg
            };
            Controls.Add(_chkDontShowAgain);

            _btnDefaultContinue = MakeBtn(254, 472, 182, 34, L.T("Varsayılanla Devam Et", "Continue with Default"), false);
            _btnDefaultContinue.Click += delegate
            {
                ApplyThemeSelection("night");
                _index = 1;
                RenderSlide();
            };

            _btnSkip = MakeBtn(338, 472, 90, 34, L.T("Kapat", "Close"), false);
            _btnSkip.Click += delegate { Close(); };

            _btnPrev = MakeBtn(436, 472, 104, 34, L.T("← Geri", "← Back"), false);
            _btnPrev.Click += delegate
            {
                if (_index > 0) { _index--; RenderSlide(); }
            };

            _btnNext = MakeBtn(548, 472, 134, 34, L.T("İleri →", "Next →"), true);
            _btnNext.Click += delegate
            {
                if (_index < _slides.Length - 1) { _index++; RenderSlide(); }
                else { Close(); }
            };
        }

        private Button MakeBtn(int x, int y, int w, int h, string text, bool primary)
        {
            Button b = new Button
            {
                Text = text,
                Bounds = new Rectangle(x, y, w, h),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI Semibold", 9.0f),
                Tag = primary ? "primary" : "secondary",
                UseVisualStyleBackColor = false
            };
            b.FlatAppearance.BorderSize = primary ? 0 : 1;
            b.Paint += delegate(object s, PaintEventArgs e)
            {
                if (b.Enabled) return;
                Color disBg = DarkUi.Blend(DarkUi.Surface, DarkUi.Bg, 0.50);
                using (SolidBrush br = new SolidBrush(disBg))
                    e.Graphics.FillRectangle(br, b.ClientRectangle);
                using (Pen pen = new Pen(DarkUi.Border))
                    e.Graphics.DrawRectangle(pen, 0, 0, b.Width - 1, b.Height - 1);
                TextRenderer.DrawText(e.Graphics, b.Text, b.Font, b.ClientRectangle, DarkUi.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };
            b.EnabledChanged += delegate { b.Invalidate(); };
            DarkUi.ApplyRounded(b, 8);
            Controls.Add(b);
            return b;
        }

        private void ApplyThemeSelection(string themeId)
        {
            if (_settings != null)
            {
                _settings.appTema = themeId;
                if (_settings.carkTemaMod != 2) _settings.carkTemaMod = 1;
                _settings.Save();
                DarkUi.ApplyThemeFromSettings(_settings);
            }
            if (_owner != null && !_owner.IsDisposed)
                _owner.ApplyAppTheme();
            ApplyThemeToSelf();
        }

        public void ApplyThemeToSelf()
        {
            if (IsDisposed) return;
            BackColor = DarkUi.Bg;
            ForeColor = DarkUi.Text;
            if (IsHandleCreated) NativeMethods.ApplyDarkTitleBar(Handle);

            if (_topCard != null) { _topCard.BackColor = DarkUi.Surface; _topCard.Invalidate(); }
            if (_artPanel != null) { _artPanel.BackColor = DarkUi.Surface; _artPanel.Invalidate(); }
            if (_dotsPanel != null) { _dotsPanel.BackColor = DarkUi.Bg; _dotsPanel.Invalidate(); }
            if (_sepLine != null) _sepLine.BackColor = DarkUi.Border;

            Color badgeCol = DarkUi.IsLight ? DarkUi.Blend(DarkUi.Accent, Color.Black, 0.35) : DarkUi.Accent;
            if (_lblBadge != null) { _lblBadge.ForeColor = badgeCol; _lblBadge.BackColor = DarkUi.Bg; }
            if (_lblStepCounter != null) { _lblStepCounter.ForeColor = DarkUi.Muted; _lblStepCounter.BackColor = DarkUi.Bg; }
            if (_lblTitle != null) { _lblTitle.ForeColor = DarkUi.Text; _lblTitle.BackColor = DarkUi.Bg; }
            if (_lblBody != null) { _lblBody.ForeColor = DarkUi.IsLight ? DarkUi.Blend(DarkUi.Text, DarkUi.Muted, 0.35) : DarkUi.Muted; _lblBody.BackColor = DarkUi.Bg; }
            if (_chkDontShowAgain != null) { _chkDontShowAgain.ForeColor = DarkUi.Muted; _chkDontShowAgain.BackColor = DarkUi.Bg; }

            foreach (Button b in new Button[] { _btnDefaultContinue, _btnSkip, _btnPrev, _btnNext })
            {
                if (b == null) continue;
                bool isPrimary = string.Equals(Convert.ToString(b.Tag), "primary", StringComparison.Ordinal);
                b.BackColor = isPrimary ? DarkUi.Accent : DarkUi.Surface;
                b.ForeColor = isPrimary ? DarkUi.Current.AccentText : DarkUi.Text;
                b.FlatAppearance.BorderColor = DarkUi.Border;
                b.Invalidate();
            }
            Invalidate(true);
        }

        private int HitThemeCard(Point pt)
        {
            if (_index != 0) return -1;
            for (int i = 0; i < _themeCards.Length; i++)
                if (_themeCards[i].Rect.Contains(pt)) return i;
            return -1;
        }

        private void ArtPanel_MouseMove(object sender, MouseEventArgs e)
        {
            int hit = HitThemeCard(e.Location);
            if (hit != _hoverThemeIdx)
            {
                _hoverThemeIdx = hit;
                _artPanel.Cursor = (hit >= 0) ? Cursors.Hand : Cursors.Default;
                _artPanel.Invalidate();
            }
        }

        private void ArtPanel_MouseClick(object sender, MouseEventArgs e)
        {
            int hit = HitThemeCard(e.Location);
            if (hit >= 0 && hit < _themeCards.Length)
                ApplyThemeSelection(_themeCards[hit].ThemeId);
        }

        private void RenderSlide()
        {
            GuideSlide s = _slides[_index];
            _lblBadge.Text = L.IsEn ? s.BadgeEn : s.BadgeTr;
            _lblStepCounter.Text = string.Format("{0} / {1}", _index + 1, _slides.Length);
            _lblTitle.Text = L.IsEn ? s.TitleEn : s.TitleTr;
            string[] bullets = L.IsEn ? s.BulletsEn : s.BulletsTr;
            _lblBody.Text = string.Join("\r\n\r\n", bullets);

            bool onThemeSlide = (_index == 0);
            _btnDefaultContinue.Visible = onThemeSlide;
            _btnSkip.Visible = !onThemeSlide;
            _btnPrev.Visible = !onThemeSlide;
            if (!onThemeSlide)
            {
                _btnPrev.Enabled = (_index > 0);
                _btnPrev.Invalidate();
            }
            else
            {
                _btnSkip.Bounds = new Rectangle(444, 472, 96, 34);
                _btnSkip.Visible = true;
            }
            if (!onThemeSlide)
                _btnSkip.Bounds = new Rectangle(338, 472, 90, 34);

            bool isLast = (_index == _slides.Length - 1);
            _btnNext.Text = isLast ? L.T("Başla! ✓", "Get Started! ✓") : L.T("İleri →", "Next →");
            _hoverThemeIdx = -1;
            _artPanel.Cursor = Cursors.Default;
            _artPanel.Invalidate();
            _dotsPanel.Invalidate();
        }

        private void PersistPreference()
        {
            if (_settings == null) return;
            _settings.rehberGoruldu = _chkDontShowAgain.Checked;
            _settings.Save();
        }

        private void DotsPanel_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int total = _slides.Length;
            int totalW = total * 22;
            int startX = (_dotsPanel.Width - totalW) / 2;
            Color activeDot = DarkUi.IsLight ? DarkUi.Blend(DarkUi.Accent, Color.Black, 0.20) : DarkUi.Accent;
            for (int i = 0; i < total; i++)
            {
                bool active = (i == _index);
                int w = active ? 22 : 8;
                int x = startX + i * 22 + (active ? -4 : 3);
                using (SolidBrush br = new SolidBrush(active ? activeDot : DarkUi.Border))
                    g.FillEllipse(br, x, 5, w, 8);
            }
        }

        private void ArtPanel_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            int w = _artPanel.Width, h = _artPanel.Height;

            using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, w, h),
                DarkUi.Blend(DarkUi.Surface, DarkUi.Bg, 0.25),
                DarkUi.Blend(DarkUi.Surface, DarkUi.Cyan, DarkUi.IsLight ? 0.08 : 0.14), 25f))
            {
                g.FillRectangle(bg, 0, 0, w, h);
            }

            Color safeAccentText = DarkUi.IsLight ? DarkUi.Blend(DarkUi.Accent, Color.Black, 0.35) : DarkUi.Accent;
            Color safeCyanText = DarkUi.IsLight ? DarkUi.Blend(DarkUi.Cyan, Color.Black, 0.32) : DarkUi.Cyan;

            using (Font fBig = new Font("Segoe UI Semibold", 10.5f))
            using (Font fSmall = new Font("Segoe UI Semibold", 8.4f))
            using (Font fTiny = new Font("Segoe UI Semibold", 7.8f))
            using (SolidBrush accBr = new SolidBrush(DarkUi.Accent))
            using (SolidBrush accTxtBr = new SolidBrush(safeAccentText))
            using (SolidBrush cyTxtBr = new SolidBrush(safeCyanText))
            using (SolidBrush txtBr = new SolidBrush(DarkUi.Text))
            using (SolidBrush invBr = new SolidBrush(DarkUi.Current.AccentText))
            using (SolidBrush cardBr = new SolidBrush(DarkUi.ListBg))
            using (Pen borderPen = new Pen(DarkUi.Border, 1.4f))
            using (Pen accPen = new Pen(DarkUi.Accent, 2.2f))
            using (Pen cyPen = new Pen(safeCyanText, 2.0f))
            using (StringFormat center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                if (_index == 0)
                {
                    // Adim 1: Canli Tema Secici Kartlari
                    string activeId = (_settings != null && !string.IsNullOrEmpty(_settings.appTema)) ? _settings.appTema : "night";
                    for (int i = 0; i < _themeCards.Length; i++)
                    {
                        ThemeCardHit tc = _themeCards[i];
                        AppThemePalette pal = AppThemePalette.GetPreset(tc.ThemeId, null, null);
                        bool selected = string.Equals(activeId, tc.ThemeId, StringComparison.OrdinalIgnoreCase);
                        bool hovered = (i == _hoverThemeIdx);

                        using (SolidBrush pBg = new SolidBrush(pal.Bg))
                        using (SolidBrush pSurf = new SolidBrush(pal.Surface))
                        using (SolidBrush pAcc = new SolidBrush(pal.Accent))
                        using (SolidBrush pCy = new SolidBrush(pal.Cyan))
                        using (SolidBrush pTxt = new SolidBrush(pal.Text))
                        using (Pen pBord = new Pen(selected ? DarkUi.Accent : (hovered ? safeCyanText : pal.Border), selected ? 2.4f : 1.4f))
                        {
                            FillRoundRect(g, pBg, pBord, tc.Rect, 10);
                            // Mini pencere on izleme cubugu
                            Rectangle topStrip = new Rectangle(tc.Rect.X + 8, tc.Rect.Y + 8, tc.Rect.Width - 16, 22);
                            FillRoundRect(g, pSurf, null, topStrip, 5);
                            // Renk noktalari / vurgu hapi
                            g.FillEllipse(pAcc, topStrip.X + 6, topStrip.Y + 5, 12, 12);
                            g.FillEllipse(pCy, topStrip.X + 22, topStrip.Y + 5, 12, 12);
                            Rectangle pill = new Rectangle(topStrip.Right - 44, topStrip.Y + 5, 38, 12);
                            FillRoundRect(g, pAcc, null, pill, 4);

                            string label = L.IsEn ? tc.ShortNameEn : tc.ShortNameTr;
                            if (selected) label = "✓ " + label;
                            g.DrawString(label, fTiny, pTxt, new Rectangle(tc.Rect.X + 4, tc.Rect.Y + 36, tc.Rect.Width - 8, 28), center);
                        }
                    }
                    return;
                }

                if (_index == 1)
                {
                    string[] inTags = new string[] { "PNG / JPG", "PDF", "PPTX / DOC", "MP4 / MP3" };
                    for (int i = 0; i < inTags.Length; i++)
                    {
                        Rectangle r = new Rectangle(46 + (i % 2) * 110, 42 + (i / 2) * 54, 100, 42);
                        FillRoundRect(g, cardBr, borderPen, r, 10);
                        g.DrawString(inTags[i], fSmall, txtBr, r, center);
                    }
                    g.DrawLine(accPen, 286, 91, 352, 91);
                    g.FillPolygon(accBr, new Point[] { new Point(352, 83), new Point(368, 91), new Point(352, 99) });
                    string[] outTags = new string[] { "PDF / OCR", "DOCX", "PNG / WEBP", "MP3 / ZIP" };
                    for (int i = 0; i < outTags.Length; i++)
                    {
                        Rectangle r = new Rectangle(398 + (i % 2) * 110, 42 + (i / 2) * 54, 100, 42);
                        FillRoundRect(g, i == 0 ? accBr : cardBr, i == 0 ? accPen : cyPen, r, 10);
                        g.DrawString(outTags[i], fSmall, i == 0 ? invBr : txtBr, r, center);
                    }
                }
                else if (_index == 2)
                {
                    int cx = 200, cy = 91, rOuter = 68, rInner = 26;
                    using (SolidBrush wBg = new SolidBrush(DarkUi.ListBg))
                        g.FillEllipse(wBg, cx - rOuter, cy - rOuter, rOuter * 2, rOuter * 2);
                    g.FillPie(accBr, cx - rOuter + 2, cy - rOuter + 2, (rOuter - 2) * 2, (rOuter - 2) * 2, -55, 52);
                    g.DrawEllipse(cyPen, cx - rOuter, cy - rOuter, rOuter * 2, rOuter * 2);
                    for (int k = 0; k < 7; k++)
                    {
                        double rad = (k * 360.0 / 7.0) * Math.PI / 180.0;
                        g.DrawLine(borderPen,
                            (float)(cx + rInner * Math.Cos(rad)), (float)(cy + rInner * Math.Sin(rad)),
                            (float)(cx + rOuter * Math.Cos(rad)), (float)(cy + rOuter * Math.Sin(rad)));
                    }
                    g.FillEllipse(cardBr, cx - rInner, cy - rInner, rInner * 2, rInner * 2);
                    g.DrawEllipse(accPen, cx - rInner, cy - rInner, rInner * 2, rInner * 2);
                    g.DrawString("Ç.", fBig, accTxtBr, new Rectangle(cx - rInner, cy - rInner, rInner * 2, rInner * 2), center);

                    Rectangle badge1 = new Rectangle(318, 42, 294, 42);
                    FillRoundRect(g, cardBr, accPen, badge1, 10);
                    g.DrawString(L.T("Ctrl + Sol Tık → Anlık Çark", "Ctrl + Left-Drag → Instant Wheel"), fSmall, txtBr, badge1, center);

                    Rectangle badge2 = new Rectangle(318, 98, 294, 42);
                    FillRoundRect(g, cardBr, cyPen, badge2, 10);
                    g.DrawString(L.T("Sağ Tık → Boyut, Video & Arka Plan", "Right-Click → Size, Video & Theme"), fSmall, txtBr, badge2, center);
                }
                else if (_index == 3)
                {
                    Rectangle docR = new Rectangle(66, 32, 102, 118);
                    FillRoundRect(g, cardBr, borderPen, docR, 10);
                    for (int ln = 0; ln < 4; ln++)
                        g.DrawLine(borderPen, 84, 54 + ln * 16, 150, 54 + ln * 16);
                    g.DrawLine(accPen, 56, 82, 178, 82);
                    g.DrawString("OCR", fSmall, accTxtBr, new Rectangle(66, 114, 102, 26), center);

                    g.DrawLine(accPen, 194, 91, 246, 91);
                    g.FillPolygon(accBr, new Point[] { new Point(246, 83), new Point(262, 91), new Point(246, 99) });

                    string[] cards = new string[] {
                        L.T("Düzenlenebilir PDF", "Editable PDF"),
                        "PDF → Word (DOCX)",
                        L.T("PDF Küçült", "Compress PDF"),
                        L.T("AES-256 Şifrele", "AES-256 Encrypt")
                    };
                    for (int i = 0; i < cards.Length; i++)
                    {
                        Rectangle r = new Rectangle(282 + (i % 2) * 166, 40 + (i / 2) * 56, 156, 44);
                        FillRoundRect(g, i == 0 ? accBr : cardBr, i == 0 ? accPen : cyPen, r, 10);
                        g.DrawString(cards[i], fSmall, i == 0 ? invBr : txtBr, r, center);
                    }
                }
                else if (_index == 4)
                {
                    Rectangle stR = new Rectangle(48, 32, 264, 118);
                    FillRoundRect(g, cardBr, accPen, stR, 12);
                    g.DrawString(L.T("STÜDYO", "STUDIO"), fBig, accTxtBr, new Rectangle(48, 46, 264, 28), center);
                    g.DrawString(L.T("Yazı · Logo · Filtre\nVideo Kırp · 15 sn Çark Videosu", "Text · Logo · Filters\nTrim Video · 15s Wheel Loop"), fSmall, txtBr, new Rectangle(56, 78, 248, 56), center);

                    Rectangle ytR = new Rectangle(348, 32, 264, 118);
                    FillRoundRect(g, cardBr, cyPen, ytR, 12);
                    g.DrawString("YOUTUBE HD", fBig, cyTxtBr, new Rectangle(348, 46, 264, 28), center);
                    g.DrawString(L.T("1080p / 4K MP4 Video\n320 kbps MP3 + Kapak Önizleme", "1080p / 4K MP4 Video\n320 kbps MP3 + Cover Preview"), fSmall, txtBr, new Rectangle(356, 78, 248, 56), center);
                }
                else
                {
                    string[] titles = new string[] {
                        L.T("Oyun Koruması", "Game Guard"),
                        L.T("RAM Tasarrufu", "RAM Saver"),
                        L.T("Oto Güncelleme", "Auto Update")
                    };
                    string[] subs = new string[] {
                        L.T("Tam ekranda\notomatik durur", "Auto-pauses\nin fullscreen"),
                        L.T("~17 MB düşük\nbellek tüketimi", "~17 MB low\nmemory usage"),
                        L.T("Tek tıkla yeni\nsürümü kurar", "One-click\nfast updates")
                    };
                    for (int i = 0; i < 3; i++)
                    {
                        Rectangle r = new Rectangle(34 + i * 202, 32, 186, 118);
                        FillRoundRect(g, cardBr, i == 1 ? accPen : cyPen, r, 12);
                        g.DrawString(titles[i], fBig, i == 1 ? accTxtBr : cyTxtBr, new Rectangle(r.X, r.Y + 18, r.Width, 28), center);
                        g.DrawString(subs[i], fSmall, txtBr, new Rectangle(r.X + 8, r.Y + 52, r.Width - 16, 54), center);
                    }
                }
            }
        }

        private static void FillRoundRect(Graphics g, Brush fill, Pen border, Rectangle r, int radius)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddArc(r.X, r.Y, radius, radius, 180, 90);
                path.AddArc(r.Right - radius, r.Y, radius, radius, 270, 90);
                path.AddArc(r.Right - radius, r.Bottom - radius, radius, radius, 0, 90);
                path.AddArc(r.X, r.Bottom - radius, radius, radius, 90, 90);
                path.CloseFigure();
                if (fill != null) g.FillPath(fill, path);
                if (border != null) g.DrawPath(border, path);
            }
        }
    }

    /// <summary>
    /// Uygulama guncellendikten sonra bir kez otomatik acilan ve Ayarlar / Tepsi menusunden
    /// istenildigi zaman ulasilabilen tema uyumlu "Guncelleme Notlari" penceresi.
    /// </summary>
    internal sealed class ReleaseNotesForm : Form
    {
        public bool OpenGuideRequested { get; private set; }

        public ReleaseNotesForm(bool isAfterUpdate)
        {
            string ver = AppUpdater.GetCurrentVersionText();
            Text = L.T("Güncelleme Notları — Çevirgeç v", "Release Notes — Cevirgec v") + ver;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(600, 466);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = DarkUi.Bg;
            ForeColor = DarkUi.Text;
            Font = new Font("Segoe UI", 9.3f);
            DoubleBuffered = true;

            Icon ico = AppTools.LoadAppIcon();
            if (ico != null) Icon = ico;

            Color badgeCol = DarkUi.IsLight ? DarkUi.Blend(DarkUi.Accent, Color.Black, 0.35) : DarkUi.Accent;

            Panel header = new Panel
            {
                Bounds = new Rectangle(18, 16, 564, 68),
                BackColor = DarkUi.Surface
            };
            header.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen border = new Pen(DarkUi.Border))
                    e.Graphics.DrawRectangle(border, 0, 0, header.Width - 1, header.Height - 1);
                using (SolidBrush bar = new SolidBrush(DarkUi.Accent))
                    e.Graphics.FillRectangle(bar, 0, 0, 4, header.Height);
            };
            Controls.Add(header);

            Label lblBadge = new Label
            {
                Text = isAfterUpdate
                    ? string.Format(L.T("YENİ SÜRÜM YÜKLENDİ  ·  v{0}", "UPDATED SUCCESSFULLY  ·  v{0}"), ver)
                    : string.Format(L.T("GÜNCELLEME NOTLARI  ·  v{0}", "RELEASE NOTES  ·  v{0}"), ver),
                Bounds = new Rectangle(16, 10, 536, 20),
                Font = new Font("Segoe UI Semibold", 8.8f),
                ForeColor = badgeCol,
                BackColor = DarkUi.Surface,
                UseMnemonic = false
            };
            header.Controls.Add(lblBadge);

            Label lblSub = new Label
            {
                Text = isAfterUpdate
                    ? L.T("Çevirgeç başarıyla güncellendi! Bu sürümde eklenen yenilikler:", "Cevirgec has been updated! Here is what is new in this version:")
                    : L.T("Kurulu sürümde yapılan yenilikler ve iyileştirmeler:", "Changes and improvements included in this version:"),
                Bounds = new Rectangle(16, 34, 536, 22),
                Font = new Font("Segoe UI Semibold", 10.2f),
                ForeColor = DarkUi.Text,
                BackColor = DarkUi.Surface,
                UseMnemonic = false
            };
            header.Controls.Add(lblSub);

            TextBox txtNotes = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BorderStyle = BorderStyle.None,
                BackColor = DarkUi.ListBg,
                ForeColor = DarkUi.Text,
                Font = new Font("Segoe UI", 9.3f),
                Text = AppUpdater.GetNotesForCurrentVersion(),
                SelectionStart = 0,
                SelectionLength = 0
            };
            DarkUi.ApplyDarkScrollbar(txtNotes);
            Panel notesWrap = DarkUi.WrapBorder(txtNotes, DarkUi.ListBg);
            notesWrap.Dock = DockStyle.None;
            notesWrap.Bounds = new Rectangle(18, 96, 564, 304);
            notesWrap.Padding = new Padding(10, 8, 6, 8);
            Controls.Add(notesWrap);

            Label lblVer = new Label
            {
                Text = string.Format(L.T("Kurulu sürüm: v{0}", "Installed version: v{0}"), ver),
                Bounds = new Rectangle(18, 420, 210, 22),
                ForeColor = DarkUi.Muted,
                Font = new Font("Segoe UI", 8.5f),
                UseMnemonic = false
            };
            Controls.Add(lblVer);

            Button btnGuide = new Button
            {
                Text = L.T("Yardımcı Rehberi Aç", "Open Welcome Guide"),
                Bounds = new Rectangle(292, 414, 158, 34),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI Semibold", 9.0f),
                BackColor = DarkUi.Surface,
                ForeColor = DarkUi.Text,
                UseVisualStyleBackColor = false
            };
            btnGuide.FlatAppearance.BorderSize = 1;
            btnGuide.FlatAppearance.BorderColor = DarkUi.Border;
            DarkUi.ApplyRounded(btnGuide, 8);
            btnGuide.Click += delegate { OpenGuideRequested = true; Close(); };
            Controls.Add(btnGuide);

            Button btnOk = new Button
            {
                Text = L.T("Tamam", "OK"),
                Bounds = new Rectangle(458, 414, 124, 34),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI Semibold", 9.4f),
                BackColor = DarkUi.Accent,
                ForeColor = DarkUi.Current.AccentText,
                DialogResult = DialogResult.OK,
                UseVisualStyleBackColor = false
            };
            btnOk.FlatAppearance.BorderSize = 0;
            DarkUi.ApplyRounded(btnOk, 8);
            btnOk.Click += delegate { Close(); };
            Controls.Add(btnOk);

            AcceptButton = btnOk;
            CancelButton = btnOk;
            Shown += delegate
            {
                NativeMethods.ApplyDarkTitleBar(Handle);
                btnOk.Focus();
            };
        }
    }
}
