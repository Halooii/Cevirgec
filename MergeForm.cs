using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Cevirgec
{
    internal sealed class DarkFileListView : ListView
    {
        public int InsertIndex = -1;
        private static Color BgEven { get { return DarkUi.ListBg; } }
        private static Color BgOdd { get { return DarkUi.ListAlt; } }
        private static Color BgSel { get { return DarkUi.SelectBg; } }
        private static Color BgHeader { get { return DarkUi.Surface; } }
        private static Color BorderLine { get { return DarkUi.Border; } }
        private static Color TextMain { get { return DarkUi.Text; } }
        private static Color TextMuted { get { return DarkUi.Muted; } }
        private static Color Accent { get { return DarkUi.Accent; } }

        public DarkFileListView()
        {
            DoubleBuffered = true;
            OwnerDraw = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            UpdateStyles();
            DarkUi.ApplyDarkScrollbar(this);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0014) // WM_ERASEBKGND: beyaz parlama onlemi
            {
                try
                {
                    using (Graphics g = Graphics.FromHdc(m.WParam))
                    using (SolidBrush br = new SolidBrush(BgEven))
                        g.FillRectangle(br, ClientRectangle);
                    m.Result = (IntPtr)1;
                    return;
                }
                catch { }
            }
            base.WndProc(ref m);
        }

        public void SetInsertIndex(int idx)
        {
            if (InsertIndex == idx) return;
            InsertIndex = idx;
            Invalidate();
        }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            if (e.Bounds.Width <= 0 || e.Bounds.Height <= 0) return;
            using (SolidBrush bg = new SolidBrush(BgHeader))
                e.Graphics.FillRectangle(bg, e.Bounds);
            using (Pen p = new Pen(BorderLine))
            {
                e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                e.Graphics.DrawLine(p, e.Bounds.Right - 1, e.Bounds.Top + 4, e.Bounds.Right - 1, e.Bounds.Bottom - 4);
            }
            Rectangle txtRect = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 10), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, Font, txtRect, TextMuted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }

        protected override void OnDrawItem(DrawListViewItemEventArgs e)
        {
            // Alt öğeler OnDrawSubItem içinde çizilir
        }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            if (e.Bounds.Width <= 0 || e.Bounds.Height <= 0) return;
            bool selected = e.Item.Selected;
            Color bg = selected ? BgSel : ((e.ItemIndex % 2 == 0) ? BgEven : BgOdd);
            using (SolidBrush br = new SolidBrush(bg))
                e.Graphics.FillRectangle(br, e.Bounds);

            if (selected && e.ColumnIndex == 0)
            {
                using (SolidBrush acc = new SolidBrush(Accent))
                    e.Graphics.FillRectangle(acc, e.Bounds.Left, e.Bounds.Top + 1, 3, Math.Max(1, e.Bounds.Height - 2));
            }

            Rectangle rect = new Rectangle(e.Bounds.X + (e.ColumnIndex == 0 ? 8 : 5), e.Bounds.Y, Math.Max(0, e.Bounds.Width - 10), e.Bounds.Height);
            string txt = e.ColumnIndex == 0 ? ("⋮⋮  " + e.SubItem.Text) : e.SubItem.Text;
            Color fg = selected ? DarkUi.GetContrastText(bg) : (e.ColumnIndex == 0 ? TextMain : TextMuted);
            TextRenderer.DrawText(e.Graphics, txt, Font, rect, fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);

            using (Pen sep = new Pen(DarkUi.Border))
                e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);

            if (InsertIndex >= 0)
            {
                if (e.ItemIndex == InsertIndex)
                {
                    using (SolidBrush line = new SolidBrush(Accent))
                        e.Graphics.FillRectangle(line, e.Bounds.Left, e.Bounds.Top, e.Bounds.Width, 2);
                }
                else if (InsertIndex >= Items.Count && e.ItemIndex == Items.Count - 1)
                {
                    using (SolidBrush line = new SolidBrush(Accent))
                        e.Graphics.FillRectangle(line, e.Bounds.Left, e.Bounds.Bottom - 2, e.Bounds.Width, 2);
                }
            }
        }
    }

    internal sealed class DragOrderListBox : ListBox
    {
        public Action<int, int> ItemReordered;
        private Point _dragStart = Point.Empty;
        private int _dragIndex = -1;
        private int _insertIndex = -1;
        private bool _dragging;

        private static Color BgEven { get { return DarkUi.ListBg; } }
        private static Color BgOdd { get { return DarkUi.ListAlt; } }
        private static Color BgSel { get { return DarkUi.SelectBg; } }
        private static Color TextMain { get { return DarkUi.Text; } }
        private static Color Accent { get { return DarkUi.Accent; } }

        public DragOrderListBox()
        {
            DoubleBuffered = true;
            DrawMode = DrawMode.OwnerDrawFixed;
            ItemHeight = 26;
            BorderStyle = BorderStyle.None;
            IntegralHeight = false;
            AllowDrop = true;
            BackColor = BgEven;
            ForeColor = TextMain;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            UpdateStyles();
            DarkUi.ApplyDarkScrollbar(this);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0014) // WM_ERASEBKGND: beyaz parlama onlemi
            {
                try
                {
                    using (Graphics g = Graphics.FromHdc(m.WParam))
                    using (SolidBrush br = new SolidBrush(BgEven))
                        g.FillRectangle(br, ClientRectangle);
                    m.Result = (IntPtr)1;
                    return;
                }
                catch { }
            }
            base.WndProc(ref m);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count)
            {
                using (SolidBrush bg = new SolidBrush(BgEven))
                    e.Graphics.FillRectangle(bg, e.Bounds);
                return;
            }
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Color rowBg = selected ? BgSel : ((e.Index % 2 == 0) ? BgEven : BgOdd);
            using (SolidBrush br = new SolidBrush(rowBg))
                e.Graphics.FillRectangle(br, e.Bounds);

            if (selected)
            {
                using (SolidBrush acc = new SolidBrush(Accent))
                    e.Graphics.FillRectangle(acc, e.Bounds.Left, e.Bounds.Top + 2, 3, Math.Max(1, e.Bounds.Height - 4));
            }

            string text = "⋮⋮  " + Convert.ToString(Items[e.Index]);
            Rectangle tr = new Rectangle(e.Bounds.Left + 8, e.Bounds.Top, Math.Max(0, e.Bounds.Width - 12), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, text, Font, tr, selected ? DarkUi.GetContrastText(rowBg) : TextMain,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);

            using (Pen sep = new Pen(DarkUi.Border))
                e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);

            if (_insertIndex == e.Index)
            {
                using (SolidBrush line = new SolidBrush(Accent))
                    e.Graphics.FillRectangle(line, e.Bounds.Left, e.Bounds.Top, e.Bounds.Width, 2);
            }
            else if (_insertIndex >= Items.Count && e.Index == Items.Count - 1)
            {
                using (SolidBrush line = new SolidBrush(Accent))
                    e.Graphics.FillRectangle(line, e.Bounds.Left, e.Bounds.Bottom - 2, e.Bounds.Width, 2);
            }
        }

        private int ComputeInsertIndex(Point clientPt)
        {
            if (Items.Count == 0) return 0;
            int idx = IndexFromPoint(clientPt);
            if (idx == NoMatches || idx < 0)
            {
                if (clientPt.Y < 0) return Math.Max(0, TopIndex);
                return Items.Count;
            }
            Rectangle r = GetItemRectangle(idx);
            return (clientPt.Y > r.Top + r.Height / 2) ? (idx + 1) : idx;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                int idx = IndexFromPoint(e.Location);
                if (idx != NoMatches && idx >= 0 && idx < Items.Count)
                {
                    _dragIndex = idx;
                    _dragStart = e.Location;
                    SelectedIndex = idx;
                }
                else
                {
                    _dragIndex = -1;
                    _dragStart = Point.Empty;
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (e.Button == MouseButtons.Left && _dragIndex >= 0 && !_dragging)
            {
                if (Math.Abs(e.X - _dragStart.X) + Math.Abs(e.Y - _dragStart.Y) > 6)
                {
                    _dragging = true;
                    try
                    {
                        DoDragDrop(new DataObject("CevirgecOrderDrag", _dragIndex), DragDropEffects.Move);
                    }
                    finally
                    {
                        _dragging = false;
                        _dragIndex = -1;
                        _insertIndex = -1;
                        Invalidate();
                    }
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragIndex = -1;
            _dragStart = Point.Empty;
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);
            if (!e.Data.GetDataPresent("CevirgecOrderDrag"))
            {
                e.Effect = DragDropEffects.None;
                return;
            }
            e.Effect = DragDropEffects.Move;
            Point pt = PointToClient(new Point(e.X, e.Y));
            // Kenarlara gelince otomatik kaydır
            if (pt.Y < ItemHeight && TopIndex > 0) TopIndex = TopIndex - 1;
            else if (pt.Y > ClientSize.Height - ItemHeight && TopIndex < Items.Count - 1) TopIndex = TopIndex + 1;

            int newIns = ComputeInsertIndex(pt);
            if (newIns != _insertIndex)
            {
                _insertIndex = newIns;
                Invalidate();
            }
        }

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);
            if (_insertIndex != -1)
            {
                _insertIndex = -1;
                Invalidate();
            }
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            if (!e.Data.GetDataPresent("CevirgecOrderDrag")) return;
            int fromIdx = (int)e.Data.GetData("CevirgecOrderDrag");
            Point pt = PointToClient(new Point(e.X, e.Y));
            int toIdx = ComputeInsertIndex(pt);
            _insertIndex = -1;
            Invalidate();
            if (fromIdx < 0 || fromIdx >= Items.Count) return;
            if (toIdx > fromIdx) toIdx--;
            if (toIdx < 0) toIdx = 0;
            if (toIdx >= Items.Count) toIdx = Items.Count - 1;
            if (fromIdx != toIdx && ItemReordered != null)
                ItemReordered(fromIdx, toIdx);
        }
    }

    internal sealed class MergeForm : Form
    {
        private sealed class MergeEntry
        {
            public string OrigPath;      // Kullanıcıya görünen orijinal dosya yolu
            public string Path;          // Gerçek işlenecek yol (PDF sekmesinde Office->PDF geçici yolu olabilir)
            public string PreviewPdfPath;// Word sekmesinde sayfa sayısı ve canlı önizleme için geçici PDF
            public bool IsTempPdf;       // Kapatırken/çıkarırken silinmesi gereken geçici PDF
            public int TotalPages;
            public string RangeText;
            public List<string> SlideLabels;
            public string PreviewCacheDir;

            public string DisplayName
            {
                get { return System.IO.Path.GetFileName(string.IsNullOrEmpty(OrigPath) ? Path : OrigPath); }
            }
        }

        private enum MergeTabKind { Pdf, Pptx, Word }

        private sealed class OrderQueueItem
        {
            public MergeEntry Entry;
            public int Page; // 1-indexed

            public string Label(string unit)
            {
                if (Entry.SlideLabels != null && Page >= 1 && Page <= Entry.SlideLabels.Count)
                    return string.Format("{0} — {1}", Entry.DisplayName, Entry.SlideLabels[Page - 1]);
                return string.Format("{0} — {1} {2}", Entry.DisplayName, unit, Page);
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

        private Panel _tabBar;
        private Panel _tabContentHost;
        private readonly List<Panel> _tabPages = new List<Panel>();
        private readonly List<Button> _tabButtons = new List<Button>();
        private int _activeTabIndex;
        private bool _syncing;
        private bool _busy;
        private string _lastOutput;
        private bool _renderingPptx;

        // PDF (+ Word/PPTX -> PDF) Tab
        private DarkFileListView _pdfList;
        private TextBox _txtPdfRange;
        private DarkCheckedListBox _chkPdfPages;
        private PictureBox _pbPdfThumb;
        private Label _lblPdfInfo, _lblPdfTotal, _lblPdfNav;
        private Button _btnPdfMerge, _btnPdfOpenOut, _btnPdfOrder, _btnPdfToggle, _btnPdfPrev, _btnPdfNext, _btnPdfZoom;
        private readonly List<MergeEntry> _pdfEntries = new List<MergeEntry>();
        private List<OrderQueueItem> _pdfCustomOrder; // null ise dosya + aralık sırası kullanılır

        // PPTX Tab
        private DarkFileListView _pptxList;
        private TextBox _txtPptxRange;
        private DarkCheckedListBox _chkPptxSlides;
        private PictureBox _pbPptxThumb;
        private Label _lblPptxInfo, _lblPptxTotal, _lblPptxNav;
        private Button _btnPptxMerge, _btnPptxOpenOut, _btnPptxOrder, _btnPptxPreview, _btnPptxToggle, _btnPptxPrev, _btnPptxNext, _btnPptxZoom;
        private readonly List<MergeEntry> _pptxEntries = new List<MergeEntry>();
        private List<OrderQueueItem> _pptxCustomOrder;

        // Word Tab
        private DarkFileListView _wordList;
        private TextBox _txtWordRange;
        private DarkCheckedListBox _chkWordPages;
        private TextBox _txtWordPreview;
        private Panel _wordTextWrap;
        private PictureBox _pbWordThumb;
        private Panel _wordImgWrap;
        private CheckBox _chkWordPageBreak;
        private DarkComboBox _cbWordOutFormat;
        private Label _lblWordInfo, _lblWordTotal, _lblWordNav;
        private Button _btnWordMerge, _btnWordOpenOut, _btnWordOrder, _btnWordToggle, _btnWordPrev, _btnWordNext, _btnWordZoom;
        private readonly List<MergeEntry> _wordEntries = new List<MergeEntry>();
        private List<OrderQueueItem> _wordCustomOrder;

        public MergeForm(MainForm owner)
        {
            _owner = owner;
            Text = "Çevirgeç — PDF, Word, PPTX ve PNG Birleştir (Özel Sıra & Ön İzleme)";
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int initW = Math.Min(1180, Math.Max(960, wa.Width - 80));
            int initH = Math.Min(660, Math.Max(570, wa.Height - 50));
            ClientSize = new Size(initW, initH);
            MinimumSize = new Size(940, 560);
            StartPosition = FormStartPosition.CenterScreen;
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

            Shown += delegate { NativeMethods.ApplyDarkTitleBar(Handle); ApplyLanguage(); };
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    if (_busy) return;
                    ClearThumb(_pbPdfThumb);
                    ClearThumb(_pbPptxThumb);
                    ClearThumb(_pbWordThumb);
                    Hide();
                    NativeMethods.TrimWorkingSet();
                }
            };
        }

        public void ApplyLanguage()
        {
            if (IsDisposed) return;
            L.ApplyToControl(this);
            Invalidate(true);
        }

        public void ApplyTheme()
        {
            if (IsDisposed) return;
            BackColor = _bgColor;
            ForeColor = _textColor;
            if (IsHandleCreated) NativeMethods.ApplyDarkTitleBar(Handle);
            if (_tabBar != null) { _tabBar.BackColor = _bgColor; _tabBar.Invalidate(); }
            if (_tabContentHost != null) _tabContentHost.BackColor = _bgColor;
            for (int i = 0; i < _tabPages.Count; i++)
            {
                _tabPages[i].BackColor = _bgColor;
                _tabPages[i].ForeColor = _textColor;
                ApplyThemeRecursive(_tabPages[i]);
            }
            SelectTab(_activeTabIndex);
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
                else if (c is ListView || c is CheckedListBox || c is ListBox)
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
                else if (c is CheckBox)
                {
                    c.ForeColor = _textColor;
                    c.BackColor = _bgColor;
                }
                else if (c is Label)
                {
                    string tg = Convert.ToString(c.Tag);
                    c.ForeColor = (tg == "main") ? _textColor : _mutedColor;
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
            if (_tabBar != null) _tabBar.Enabled = !busy;
            if (_tabContentHost != null) _tabContentHost.Enabled = !busy;
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
        }

        private void SelectTab(int index)
        {
            if (index < 0 || index >= _tabPages.Count) return;
            _activeTabIndex = index;
            for (int i = 0; i < _tabPages.Count; i++)
            {
                _tabPages[i].Visible = (i == index);
                if (i == index) _tabPages[i].BringToFront();
            }
            for (int i = 0; i < _tabButtons.Count; i++)
            {
                bool active = (i == index);
                _tabButtons[i].BackColor = active ? _cyanBg : _surfaceColor;
                _tabButtons[i].ForeColor = active ? (DarkUi.IsLight ? DarkUi.Text : _accentColor) : _mutedColor;
                _tabButtons[i].Invalidate();
            }
        }

        private Button MakeBtn(string text, int width, int height, bool primary)
        {
            Button b = new Button
            {
                Text = text,
                Width = width,
                Height = height,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                BackColor = primary ? _accentColor : _surfaceColor,
                ForeColor = primary ? DarkUi.Current.AccentText : _textColor,
                Margin = new Padding(0, 0, 5, 0),
                Tag = primary ? "primary" : ""
            };
            b.FlatAppearance.BorderSize = 0;
            if (primary) b.Font = new Font("Segoe UI Semibold", 9.6f);
            b.Resize += delegate { DarkUi.ApplyRounded(b, 7); };
            DarkUi.ApplyRounded(b, 7);
            return b;
        }

        private void StyleAccentOutline(Button b)
        {
            b.Tag = "outline";
            b.BackColor = _cyanBg;
            b.ForeColor = _cyanColor;
            b.Font = new Font("Segoe UI Semibold", 9f);
        }

        private void StyleDisabledAware(Button b)
        {
            b.Paint += delegate(object s, PaintEventArgs e)
            {
                if (b.Enabled) return;
                Color disBg = DarkUi.Blend(_bgColor, _surfaceColor, 0.55);
                using (SolidBrush br = new SolidBrush(disBg))
                    e.Graphics.FillRectangle(br, b.ClientRectangle);
                TextRenderer.DrawText(e.Graphics, b.Text, b.Font,
                    b.ClientRectangle, _mutedColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            };
            b.EnabledChanged += delegate
            {
                Color disBg = DarkUi.Blend(_bgColor, _surfaceColor, 0.55);
                b.BackColor = b.Enabled ? _surfaceColor : disBg;
                b.ForeColor = b.Enabled ? _textColor : _mutedColor;
                b.Invalidate();
            };
            Color initDis = DarkUi.Blend(_bgColor, _surfaceColor, 0.55);
            b.BackColor = b.Enabled ? _surfaceColor : initDis;
            b.ForeColor = b.Enabled ? _textColor : _mutedColor;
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
            {
                EnableDoubleBuffer(root);
            }
            foreach (Control child in root.Controls)
                EnableDoubleBufferTree(child);
        }

        private DarkFileListView MakeFileList(string col0, string col1, string col2)
        {
            DarkFileListView lv = new DarkFileListView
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
            lv.Columns.Add(col0, 195);
            lv.Columns.Add(col1, 48);
            lv.Columns.Add(col2, 100);
            lv.Resize += delegate
            {
                if (lv.Columns.Count == 3 && lv.ClientSize.Width > 180)
                {
                    int w1 = 50;
                    int w2 = 96;
                    lv.Columns[0].Width = Math.Max(90, lv.ClientSize.Width - w1 - w2);
                    lv.Columns[1].Width = w1;
                    lv.Columns[2].Width = w2;
                }
            };
            return lv;
        }

        private void WireRowDragAndDrop(DarkFileListView lv, List<MergeEntry> entries, string dragTag, Action onReordered, Action<string[]> onExternalFiles)
        {
            Point dragStart = Point.Empty;
            int dragIdx = -1;
            bool dragging = false;

            lv.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                ListViewItem hit = lv.GetItemAt(e.X, e.Y);
                if (hit != null)
                {
                    dragIdx = hit.Index;
                    dragStart = e.Location;
                }
                else
                {
                    dragIdx = -1;
                    dragStart = Point.Empty;
                }
            };

            lv.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && dragIdx >= 0 && !dragging)
                {
                    if (Math.Abs(e.X - dragStart.X) + Math.Abs(e.Y - dragStart.Y) > 6)
                    {
                        dragging = true;
                        try
                        {
                            DataObject dobj = new DataObject();
                            dobj.SetData(dragTag, dragIdx);
                            lv.DoDragDrop(dobj, DragDropEffects.Move);
                        }
                        finally
                        {
                            dragging = false;
                            dragIdx = -1;
                            lv.SetInsertIndex(-1);
                        }
                    }
                }
            };

            lv.MouseUp += delegate
            {
                dragIdx = -1;
                dragStart = Point.Empty;
            };

            lv.DragEnter += delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(dragTag)) e.Effect = DragDropEffects.Move;
                else if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
                else e.Effect = DragDropEffects.None;
            };

            lv.DragOver += delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(dragTag))
                {
                    e.Effect = DragDropEffects.Move;
                    Point pt = lv.PointToClient(new Point(e.X, e.Y));
                    ListViewItem hit = lv.GetItemAt(Math.Max(4, pt.X), pt.Y);
                    int ins;
                    if (hit == null)
                        ins = (pt.Y < 32) ? 0 : lv.Items.Count;
                    else
                        ins = (pt.Y > hit.Bounds.Top + hit.Bounds.Height / 2) ? (hit.Index + 1) : hit.Index;
                    lv.SetInsertIndex(ins);
                }
                else if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effect = DragDropEffects.Copy;
                    lv.SetInsertIndex(-1);
                }
                else
                {
                    e.Effect = DragDropEffects.None;
                }
            };

            lv.DragLeave += delegate { lv.SetInsertIndex(-1); };

            lv.DragDrop += delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(dragTag))
                {
                    int fromIdx = (int)e.Data.GetData(dragTag);
                    int toIdx = lv.InsertIndex;
                    lv.SetInsertIndex(-1);
                    if (fromIdx < 0 || fromIdx >= entries.Count || toIdx < 0) return;
                    if (toIdx > fromIdx) toIdx--;
                    toIdx = Math.Max(0, Math.Min(entries.Count - 1, toIdx));
                    if (fromIdx == toIdx) return;

                    lv.BeginUpdate();
                    try
                    {
                        MergeEntry me = entries[fromIdx];
                        entries.RemoveAt(fromIdx);
                        entries.Insert(toIdx, me);

                        ListViewItem item = lv.Items[fromIdx];
                        lv.Items.RemoveAt(fromIdx);
                        lv.Items.Insert(toIdx, item);
                        lv.SelectedIndices.Clear();
                        item.Selected = true;
                        item.Focused = true;
                        item.EnsureVisible();
                    }
                    finally { lv.EndUpdate(); }
                    if (onReordered != null) onReordered();
                }
                else if (e.Data.GetDataPresent(DataFormats.FileDrop) && onExternalFiles != null)
                {
                    lv.SetInsertIndex(-1);
                    string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Length > 0) onExternalFiles(files);
                }
            };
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
                Color bg = (selected && dropped) ? Color.FromArgb(45, 72, 92) : _surfaceColor;
                using (SolidBrush br = new SolidBrush(bg)) e.Graphics.FillRectangle(br, e.Bounds);
                TextRenderer.DrawText(e.Graphics, cb.Items[e.Index].ToString(), cb.Font,
                    new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height),
                    _textColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            };
        }

        private void BuildUi()
        {
            _tabBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 46,
                BackColor = _bgColor,
                Padding = new Padding(12, 8, 12, 0)
            };
            _tabBar.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen line = new Pen(DarkUi.Border, 1f))
                    e.Graphics.DrawLine(line, 0, _tabBar.Height - 1, _tabBar.Width, _tabBar.Height - 1);
            };

            string[] titles = new string[] {
                "PDF + Word + PPTX + PNG → PDF",
                "PPTX + PNG Birleştir (Slayt)",
                "Word + PNG Birleştir (DOCX/PDF)"
            };
            int tx = 12;
            for (int i = 0; i < titles.Length; i++)
            {
                int tabIdx = i;
                Button tb = new Button
                {
                    Text = titles[i],
                    Left = tx,
                    Top = 8,
                    Width = 258,
                    Height = 36,
                    FlatStyle = FlatStyle.Flat,
                    Cursor = Cursors.Hand,
                    BackColor = _surfaceColor,
                    ForeColor = _mutedColor,
                    Font = new Font("Segoe UI Semibold", 9.2f)
                };
                tb.FlatAppearance.BorderSize = 0;
                tb.FlatAppearance.MouseOverBackColor = Color.FromArgb(30, 44, 64);
                tb.Paint += delegate(object s, PaintEventArgs e)
                {
                    if (tabIdx == _activeTabIndex)
                    {
                        using (SolidBrush acc = new SolidBrush(_accentColor))
                            e.Graphics.FillRectangle(acc, 0, tb.Height - 3, tb.Width, 3);
                    }
                };
                tb.Click += delegate { SelectTab(tabIdx); };
                _tabButtons.Add(tb);
                _tabBar.Controls.Add(tb);
                tx += 264;
            }

            _tabContentHost = new Panel { Dock = DockStyle.Fill, BackColor = _bgColor, Padding = new Padding(4, 2, 4, 4) };

            Panel pdfTab = new Panel { Dock = DockStyle.Fill, BackColor = _bgColor, ForeColor = _textColor, Visible = false };
            Panel pptxTab = new Panel { Dock = DockStyle.Fill, BackColor = _bgColor, ForeColor = _textColor, Visible = false };
            Panel wordTab = new Panel { Dock = DockStyle.Fill, BackColor = _bgColor, ForeColor = _textColor, Visible = false };
            _tabPages.Add(pdfTab);
            _tabPages.Add(pptxTab);
            _tabPages.Add(wordTab);
            _tabContentHost.Controls.Add(pdfTab);
            _tabContentHost.Controls.Add(pptxTab);
            _tabContentHost.Controls.Add(wordTab);

            Controls.Add(_tabContentHost);
            Controls.Add(_tabBar);

            BuildPdfTab(pdfTab);
            BuildPptxTab(pptxTab);
            BuildWordTab(wordTab);
            SelectTab(0);
        }

        private TableLayoutPanel CreateMainGrid()
        {
            TableLayoutPanel root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                BackColor = _bgColor,
                Padding = new Padding(8, 8, 8, 4)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36f));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 206f));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            return root;
        }

        private TableLayoutPanel CreateQuickButtons(CheckedListBox clb, Action onSort, Action onReverse)
        {
            TableLayoutPanel quick = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 3, Padding = new Padding(0, 2, 0, 2) };
            quick.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
            quick.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
            quick.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.4f));
            quick.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
            quick.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

            Button btnAll = MakeBtn("Tümü", 50, 24, false); btnAll.Dock = DockStyle.Fill; btnAll.Margin = new Padding(0, 0, 2, 2);
            Button btnOdd = MakeBtn("Tek", 50, 24, false); btnOdd.Dock = DockStyle.Fill; btnOdd.Margin = new Padding(2, 0, 2, 2);
            Button btnSort = MakeBtn("Sırala", 50, 24, false); btnSort.Dock = DockStyle.Fill; btnSort.Margin = new Padding(2, 0, 0, 2);
            Button btnNone = MakeBtn("Hiçbiri", 50, 24, false); btnNone.Dock = DockStyle.Fill; btnNone.Margin = new Padding(0, 2, 2, 0);
            Button btnEven = MakeBtn("Çift", 50, 24, false); btnEven.Dock = DockStyle.Fill; btnEven.Margin = new Padding(2, 2, 2, 0);
            Button btnRev = MakeBtn("Ters", 50, 24, false); btnRev.Dock = DockStyle.Fill; btnRev.Margin = new Padding(2, 2, 0, 0);

            quick.Controls.Add(btnAll, 0, 0); quick.Controls.Add(btnOdd, 1, 0); quick.Controls.Add(btnSort, 2, 0);
            quick.Controls.Add(btnNone, 0, 1); quick.Controls.Add(btnEven, 1, 1); quick.Controls.Add(btnRev, 2, 1);

            btnAll.Click += delegate { SetQuickSelection(clb, 0); };
            btnNone.Click += delegate { SetQuickSelection(clb, 1); };
            btnOdd.Click += delegate { SetQuickSelection(clb, 2); };
            btnEven.Click += delegate { SetQuickSelection(clb, 3); };
            btnSort.Click += delegate { if (onSort != null) onSort(); };
            btnRev.Click += delegate { if (onReverse != null) onReverse(); };
            return quick;
        }

        private void BuildPdfTab(Panel tab)
        {
            tab.AllowDrop = true;
            tab.DragEnter += delegate(object s, DragEventArgs e) { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            tab.DragDrop += delegate(object s, DragEventArgs e)
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null) AddMixedToPdfTab(files);
            };

            Panel footer = new Panel { Dock = DockStyle.Bottom, Height = 58, BackColor = _footerBg, Padding = new Padding(12, 8, 12, 8), Tag = "footer" };
            _btnPdfMerge = MakeBtn("PDF'leri Birleştir", 172, 40, true);
            _btnPdfMerge.Dock = DockStyle.Right;
            _btnPdfMerge.Click += delegate { ExecutePdfMerge(); };

            Panel sp1 = new Panel { Dock = DockStyle.Right, Width = 8, BackColor = footer.BackColor };

            _btnPdfOpenOut = MakeBtn("Klasörde göster", 132, 40, false);
            _btnPdfOpenOut.Dock = DockStyle.Right;
            _btnPdfOpenOut.Enabled = false;
            StyleDisabledAware(_btnPdfOpenOut);
            _btnPdfOpenOut.Click += delegate { OpenLastOutput(); };

            Panel sp2 = new Panel { Dock = DockStyle.Right, Width = 8, BackColor = footer.BackColor };

            _btnPdfOrder = MakeBtn("Sırayı Düzenle…", 136, 40, false);
            _btnPdfOrder.Dock = DockStyle.Right;
            StyleAccentOutline(_btnPdfOrder);
            _btnPdfOrder.Click += delegate { OpenOrderDialog(MergeTabKind.Pdf); };

            _lblPdfTotal = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = _textColor,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = "Toplam: 0 sayfa   |   qpdf " + (!string.IsNullOrEmpty(AppTools.Qpdf) ? "hazır" : "yok")
            };
            footer.Controls.Add(_lblPdfTotal);
            footer.Controls.Add(_btnPdfOrder);
            footer.Controls.Add(sp2);
            footer.Controls.Add(_btnPdfOpenOut);
            footer.Controls.Add(sp1);
            footer.Controls.Add(_btnPdfMerge);

            TableLayoutPanel grid = CreateMainGrid();

            TableLayoutPanel colLeft = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Padding = new Padding(0, 0, 8, 0) };
            colLeft.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
            colLeft.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            colLeft.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));

            colLeft.Controls.Add(new Label { Dock = DockStyle.Fill, ForeColor = _mutedColor, Text = "1) Dosyalar (fareyle tutup sürükleyin):", TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
            _pdfList = MakeFileList("Dosya", "Sayfa", "Seçilen");
            _pdfList.SelectedIndexChanged += delegate { OnPdfSelected(); };
            WireRowDragAndDrop(_pdfList, _pdfEntries, "CevirgecPdfRow",
                delegate { InvalidateCustomOrder(true); UpdatePdfTotal(); },
                delegate(string[] files) { AddMixedToPdfTab(files); });
            colLeft.Controls.Add(DarkUi.WrapBorder(_pdfList, _listBgColor), 0, 1);

            FlowLayoutPanel leftBtns = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
            Button btnAdd = MakeBtn("Ekle", 58, 30, false); btnAdd.Margin = new Padding(0, 0, 4, 0);
            Button btnRem = MakeBtn("Çıkar", 56, 30, false); btnRem.Margin = new Padding(0, 0, 4, 0);
            Button btnUp = MakeBtn("▲", 32, 30, false); btnUp.Margin = new Padding(0, 0, 4, 0);
            Button btnDn = MakeBtn("▼", 32, 30, false); btnDn.Margin = new Padding(0, 0, 4, 0);
            Button btnClr = MakeBtn("Temizle", 68, 30, false); btnClr.Margin = new Padding(0, 0, 0, 0);
            leftBtns.Controls.AddRange(new Control[] { btnAdd, btnRem, btnUp, btnDn, btnClr });
            colLeft.Controls.Add(leftBtns, 0, 2);

            btnAdd.Click += delegate
            {
                using (OpenFileDialog d = new OpenFileDialog { Multiselect = true, Filter = "PDF, Office ve PNG/Görsel|*.pdf;*.docx;*.doc;*.rtf;*.pptx;*.ppt;*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.tif;*.tiff|PDF Dosyaları|*.pdf|Word / PowerPoint|*.docx;*.doc;*.rtf;*.pptx;*.ppt|PNG ve Görseller|*.png;*.jpg;*.jpeg;*.webp;*.bmp" })
                    if (d.ShowDialog() == DialogResult.OK) AddMixedToPdfTab(d.FileNames);
            };
            btnRem.Click += delegate
            {
                RemoveSelected(_pdfList, _pdfEntries);
                InvalidateCustomOrder(true);
                OnPdfSelected();
                UpdatePdfTotal();
            };
            btnUp.Click += delegate { MoveSelected(_pdfList, _pdfEntries, -1); InvalidateCustomOrder(true); UpdatePdfTotal(); };
            btnDn.Click += delegate { MoveSelected(_pdfList, _pdfEntries, 1); InvalidateCustomOrder(true); UpdatePdfTotal(); };
            btnClr.Click += delegate
            {
                CleanupAllCaches(_pdfEntries);
                _pdfList.Items.Clear();
                _pdfEntries.Clear();
                InvalidateCustomOrder(true);
                OnPdfSelected();
                UpdatePdfTotal();
            };

            TableLayoutPanel colMid = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, Padding = new Padding(0, 0, 8, 0) };
            colMid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
            colMid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30f));
            colMid.RowStyles.Add(new RowStyle(SizeType.Absolute, 62f));
            colMid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            colMid.Controls.Add(new Label { Dock = DockStyle.Fill, ForeColor = _mutedColor, Text = "2) Sıra / aralık (örn: 3, 1-2, 5):", TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
            _txtPdfRange = new TextBox();
            _txtPdfRange.TextChanged += delegate { ApplyRangeTextToChecks(_pdfList, _pdfEntries, _txtPdfRange, _chkPdfPages, _lblPdfInfo, UpdatePdfTotal, true); };
            colMid.Controls.Add(DarkUi.WrapTextBox(_txtPdfRange), 0, 1);

            _chkPdfPages = new DarkCheckedListBox();
            _chkPdfPages.ItemCheck += delegate(object s, ItemCheckEventArgs e)
            {
                int idx = e.Index;
                bool isChk = (e.NewValue == CheckState.Checked);
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed || _chkPdfPages.IsDisposed || idx < 0 || idx >= _chkPdfPages.Items.Count) return;
                    ApplyChecksPreserveOrder(_pdfList, _pdfEntries, _txtPdfRange, _chkPdfPages, _lblPdfInfo, idx, isChk, UpdatePdfTotal, true);
                    UpdateNavLabel(_chkPdfPages, _lblPdfNav);
                }));
            };
            _chkPdfPages.SelectedIndexChanged += delegate { LoadSelectedPdfThumb(); UpdateNavLabel(_chkPdfPages, _lblPdfNav); };

            TableLayoutPanel quick = CreateQuickButtons(_chkPdfPages,
                delegate { SortOrReverseEntry(_pdfList, _pdfEntries, _txtPdfRange, _chkPdfPages, _lblPdfInfo, false, UpdatePdfTotal, true); },
                delegate { SortOrReverseEntry(_pdfList, _pdfEntries, _txtPdfRange, _chkPdfPages, _lblPdfInfo, true, UpdatePdfTotal, true); });
            colMid.Controls.Add(quick, 0, 2);
            colMid.Controls.Add(DarkUi.WrapBorder(_chkPdfPages, _listBgColor), 0, 3);

            TableLayoutPanel colRight = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
            colRight.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
            colRight.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            colRight.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));

            _lblPdfInfo = new Label { Dock = DockStyle.Fill, ForeColor = _mutedColor, Text = "3) Ön izleme (soldan bir dosya seçin):", TextAlign = ContentAlignment.MiddleLeft };
            colRight.Controls.Add(_lblPdfInfo, 0, 0);

            _pbPdfThumb = new PictureBox { BackColor = _listBgColor, SizeMode = PictureBoxSizeMode.Zoom };
            colRight.Controls.Add(DarkUi.WrapBorder(_pbPdfThumb, _listBgColor), 0, 1);

            FlowLayoutPanel navBar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
            _btnPdfPrev = MakeBtn("◀ Önceki", 82, 30, false);
            _lblPdfNav = new Label { Width = 66, Height = 30, TextAlign = ContentAlignment.MiddleCenter, ForeColor = _textColor, Text = "- / -" };
            _btnPdfNext = MakeBtn("Sonraki ▶", 82, 30, false);
            _btnPdfToggle = MakeBtn("Seç / Kaldır", 98, 30, false);
            _btnPdfZoom = MakeBtn("Tam Boy Büyüt", 108, 30, false);
            navBar.Controls.AddRange(new Control[] { _btnPdfPrev, _lblPdfNav, _btnPdfNext, _btnPdfToggle, _btnPdfZoom });
            colRight.Controls.Add(navBar, 0, 2);

            _btnPdfPrev.Click += delegate { StepSelection(_chkPdfPages, -1); };
            _btnPdfNext.Click += delegate { StepSelection(_chkPdfPages, 1); };
            _btnPdfToggle.Click += delegate { ToggleCurrentCheck(_chkPdfPages); };
            _btnPdfZoom.Click += delegate { ShowZoomDialog(_pbPdfThumb, "Sayfa Ön İzleme"); };

            grid.Controls.Add(colLeft, 0, 0);
            grid.Controls.Add(colMid, 1, 0);
            grid.Controls.Add(colRight, 2, 0);

            tab.Controls.Add(grid);
            tab.Controls.Add(footer);
        }

        private void BuildPptxTab(Panel tab)
        {
            tab.AllowDrop = true;
            tab.DragEnter += delegate(object s, DragEventArgs e) { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            tab.DragDrop += delegate(object s, DragEventArgs e)
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null) AddPptxFiles(files);
            };

            Panel footer = new Panel { Dock = DockStyle.Bottom, Height = 58, BackColor = _footerBg, Padding = new Padding(12, 8, 12, 8), Tag = "footer" };
            _btnPptxMerge = MakeBtn("PPTX'leri Birleştir", 172, 40, true);
            _btnPptxMerge.Dock = DockStyle.Right;
            _btnPptxMerge.Click += delegate { ExecutePptxMerge(); };

            Panel sp1 = new Panel { Dock = DockStyle.Right, Width = 8, BackColor = footer.BackColor };

            _btnPptxOpenOut = MakeBtn("Klasörde göster", 132, 40, false);
            _btnPptxOpenOut.Dock = DockStyle.Right;
            _btnPptxOpenOut.Enabled = false;
            StyleDisabledAware(_btnPptxOpenOut);
            _btnPptxOpenOut.Click += delegate { OpenLastOutput(); };

            Panel sp2 = new Panel { Dock = DockStyle.Right, Width = 8, BackColor = footer.BackColor };

            _btnPptxOrder = MakeBtn("Sırayı Düzenle…", 136, 40, false);
            _btnPptxOrder.Dock = DockStyle.Right;
            StyleAccentOutline(_btnPptxOrder);
            _btnPptxOrder.Click += delegate { OpenOrderDialog(MergeTabKind.Pptx); };

            _lblPptxTotal = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = _textColor,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = "Toplam: 0 slayt   |   Tema ve düzenlenebilir içerik korunur."
            };
            footer.Controls.Add(_lblPptxTotal);
            footer.Controls.Add(_btnPptxOrder);
            footer.Controls.Add(sp2);
            footer.Controls.Add(_btnPptxOpenOut);
            footer.Controls.Add(sp1);
            footer.Controls.Add(_btnPptxMerge);

            TableLayoutPanel grid = CreateMainGrid();

            TableLayoutPanel colLeft = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Padding = new Padding(0, 0, 8, 0) };
            colLeft.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
            colLeft.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            colLeft.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));

            colLeft.Controls.Add(new Label { Dock = DockStyle.Fill, ForeColor = _mutedColor, Text = "1) PPTX sunumları (fareyle sürükleyin):", TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
            _pptxList = MakeFileList("Sunum", "Slayt", "Seçilen");
            _pptxList.SelectedIndexChanged += delegate { OnPptxSelected(); };
            WireRowDragAndDrop(_pptxList, _pptxEntries, "CevirgecPptxRow",
                delegate { InvalidateCustomOrder(false); UpdatePptxTotal(); },
                delegate(string[] files) { AddPptxFiles(files); });
            colLeft.Controls.Add(DarkUi.WrapBorder(_pptxList, _listBgColor), 0, 1);

            FlowLayoutPanel leftBtns = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
            Button btnAdd = MakeBtn("Ekle", 58, 30, false); btnAdd.Margin = new Padding(0, 0, 4, 0);
            Button btnRem = MakeBtn("Çıkar", 56, 30, false); btnRem.Margin = new Padding(0, 0, 4, 0);
            Button btnUp = MakeBtn("▲", 32, 30, false); btnUp.Margin = new Padding(0, 0, 4, 0);
            Button btnDn = MakeBtn("▼", 32, 30, false); btnDn.Margin = new Padding(0, 0, 4, 0);
            Button btnClr = MakeBtn("Temizle", 68, 30, false); btnClr.Margin = new Padding(0, 0, 0, 0);
            leftBtns.Controls.AddRange(new Control[] { btnAdd, btnRem, btnUp, btnDn, btnClr });
            colLeft.Controls.Add(leftBtns, 0, 2);

            btnAdd.Click += delegate
            {
                using (OpenFileDialog d = new OpenFileDialog { Multiselect = true, Filter = "PowerPoint ve PNG/Görsel|*.pptx;*.png;*.jpg;*.jpeg;*.webp;*.bmp|PowerPoint Sunumları|*.pptx|PNG ve Görseller|*.png;*.jpg;*.jpeg;*.webp;*.bmp" })
                    if (d.ShowDialog() == DialogResult.OK) AddPptxFiles(d.FileNames);
            };
            btnRem.Click += delegate
            {
                RemoveSelected(_pptxList, _pptxEntries);
                InvalidateCustomOrder(false);
                OnPptxSelected();
                UpdatePptxTotal();
            };
            btnUp.Click += delegate { MoveSelected(_pptxList, _pptxEntries, -1); InvalidateCustomOrder(false); UpdatePptxTotal(); };
            btnDn.Click += delegate { MoveSelected(_pptxList, _pptxEntries, 1); InvalidateCustomOrder(false); UpdatePptxTotal(); };
            btnClr.Click += delegate
            {
                CleanupAllCaches(_pptxEntries);
                _pptxList.Items.Clear();
                _pptxEntries.Clear();
                InvalidateCustomOrder(false);
                OnPptxSelected();
                UpdatePptxTotal();
            };

            TableLayoutPanel colMid = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, Padding = new Padding(0, 0, 8, 0) };
            colMid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
            colMid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30f));
            colMid.RowStyles.Add(new RowStyle(SizeType.Absolute, 62f));
            colMid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            colMid.Controls.Add(new Label { Dock = DockStyle.Fill, ForeColor = _mutedColor, Text = "2) Sıra / aralık (örn: 3, 1-2, 5):", TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
            _txtPptxRange = new TextBox();
            _txtPptxRange.TextChanged += delegate { ApplyRangeTextToChecks(_pptxList, _pptxEntries, _txtPptxRange, _chkPptxSlides, _lblPptxInfo, UpdatePptxTotal, false); };
            colMid.Controls.Add(DarkUi.WrapTextBox(_txtPptxRange), 0, 1);

            _chkPptxSlides = new DarkCheckedListBox();
            _chkPptxSlides.ItemCheck += delegate(object s, ItemCheckEventArgs e)
            {
                int idx = e.Index;
                bool isChk = (e.NewValue == CheckState.Checked);
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed || _chkPptxSlides.IsDisposed || idx < 0 || idx >= _chkPptxSlides.Items.Count) return;
                    ApplyChecksPreserveOrder(_pptxList, _pptxEntries, _txtPptxRange, _chkPptxSlides, _lblPptxInfo, idx, isChk, UpdatePptxTotal, false);
                    UpdateNavLabel(_chkPptxSlides, _lblPptxNav);
                }));
            };
            _chkPptxSlides.SelectedIndexChanged += delegate { LoadSelectedPptxThumb(); UpdateNavLabel(_chkPptxSlides, _lblPptxNav); };

            TableLayoutPanel quick = CreateQuickButtons(_chkPptxSlides,
                delegate { SortOrReverseEntry(_pptxList, _pptxEntries, _txtPptxRange, _chkPptxSlides, _lblPptxInfo, false, UpdatePptxTotal, false); },
                delegate { SortOrReverseEntry(_pptxList, _pptxEntries, _txtPptxRange, _chkPptxSlides, _lblPptxInfo, true, UpdatePptxTotal, false); });
            colMid.Controls.Add(quick, 0, 2);
            colMid.Controls.Add(DarkUi.WrapBorder(_chkPptxSlides, _listBgColor), 0, 3);

            TableLayoutPanel colRight = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
            colRight.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
            colRight.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            colRight.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));

            _lblPptxInfo = new Label { Dock = DockStyle.Fill, ForeColor = _mutedColor, Text = "3) Slayt ön izleme (soldan bir PPTX seçin):", TextAlign = ContentAlignment.MiddleLeft };
            colRight.Controls.Add(_lblPptxInfo, 0, 0);

            _pbPptxThumb = new PictureBox { BackColor = _listBgColor, SizeMode = PictureBoxSizeMode.Zoom };
            colRight.Controls.Add(DarkUi.WrapBorder(_pbPptxThumb, _listBgColor), 0, 1);

            FlowLayoutPanel navBar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
            _btnPptxPrev = MakeBtn("◀ Önceki", 80, 30, false);
            _lblPptxNav = new Label { Width = 58, Height = 30, TextAlign = ContentAlignment.MiddleCenter, ForeColor = _textColor, Text = "- / -" };
            _btnPptxNext = MakeBtn("Sonraki ▶", 80, 30, false);
            _btnPptxToggle = MakeBtn("Seç/Kaldır", 82, 30, false);
            _btnPptxZoom = MakeBtn("Büyüt", 56, 30, false);
            _btnPptxPreview = MakeBtn("Ön izlemeleri Yükle", 132, 30, false);
            StyleAccentOutline(_btnPptxPreview);
            _btnPptxPreview.Click += delegate { GeneratePptxPreviews(); };
            navBar.Controls.AddRange(new Control[] { _btnPptxPrev, _lblPptxNav, _btnPptxNext, _btnPptxToggle, _btnPptxZoom, _btnPptxPreview });
            colRight.Controls.Add(navBar, 0, 2);

            _btnPptxPrev.Click += delegate { StepSelection(_chkPptxSlides, -1); };
            _btnPptxNext.Click += delegate { StepSelection(_chkPptxSlides, 1); };
            _btnPptxToggle.Click += delegate { ToggleCurrentCheck(_chkPptxSlides); };
            _btnPptxZoom.Click += delegate { ShowZoomDialog(_pbPptxThumb, "PPTX Slayt Ön İzleme"); };

            grid.Controls.Add(colLeft, 0, 0);
            grid.Controls.Add(colMid, 1, 0);
            grid.Controls.Add(colRight, 2, 0);

            tab.Controls.Add(grid);
            tab.Controls.Add(footer);
        }

        private void BuildWordTab(Panel tab)
        {
            tab.AllowDrop = true;
            tab.DragEnter += delegate(object s, DragEventArgs e) { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            tab.DragDrop += delegate(object s, DragEventArgs e)
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null) AddWordFiles(files);
            };

            Panel footer = new Panel { Dock = DockStyle.Bottom, Height = 58, BackColor = _footerBg, Padding = new Padding(12, 8, 12, 8), Tag = "footer" };
            _btnWordMerge = MakeBtn("Word'leri Birleştir", 168, 40, true);
            _btnWordMerge.Dock = DockStyle.Right;
            _btnWordMerge.Click += delegate { ExecuteWordMerge(); };

            Panel sp1 = new Panel { Dock = DockStyle.Right, Width = 8, BackColor = footer.BackColor };

            _btnWordOpenOut = MakeBtn("Klasörde göster", 128, 40, false);
            _btnWordOpenOut.Dock = DockStyle.Right;
            _btnWordOpenOut.Enabled = false;
            StyleDisabledAware(_btnWordOpenOut);
            _btnWordOpenOut.Click += delegate { OpenLastOutput(); };

            Panel sp2 = new Panel { Dock = DockStyle.Right, Width = 8, BackColor = footer.BackColor };

            _btnWordOrder = MakeBtn("Sırayı Düzenle…", 132, 40, false);
            _btnWordOrder.Dock = DockStyle.Right;
            StyleAccentOutline(_btnWordOrder);
            _btnWordOrder.Click += delegate { OpenOrderDialog(MergeTabKind.Word); };

            Panel sp3 = new Panel { Dock = DockStyle.Right, Width = 10, BackColor = footer.BackColor };

            Panel fmtPanel = new Panel { Dock = DockStyle.Right, Width = 152, BackColor = footer.BackColor, Padding = new Padding(0, 8, 0, 0) };
            _cbWordOutFormat = new DarkComboBox { Dock = DockStyle.Top };
            _cbWordOutFormat.Items.AddRange(new object[] { "Çıktı: DOCX (.docx)", "Çıktı: PDF (.pdf)" });
            _cbWordOutFormat.SelectedIndex = 0;
            fmtPanel.Controls.Add(_cbWordOutFormat);

            _lblWordTotal = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = _textColor,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = "Toplam: 0 sayfa (0 belge)   |   Sayfa seçimi aktif."
            };
            footer.Controls.Add(_lblWordTotal);
            footer.Controls.Add(fmtPanel);
            footer.Controls.Add(sp3);
            footer.Controls.Add(_btnWordOrder);
            footer.Controls.Add(sp2);
            footer.Controls.Add(_btnWordOpenOut);
            footer.Controls.Add(sp1);
            footer.Controls.Add(_btnWordMerge);

            TableLayoutPanel grid = CreateMainGrid();

            TableLayoutPanel colLeft = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, Padding = new Padding(0, 0, 8, 0) };
            colLeft.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
            colLeft.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            colLeft.RowStyles.Add(new RowStyle(SizeType.Absolute, 26f));
            colLeft.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));

            colLeft.Controls.Add(new Label { Dock = DockStyle.Fill, ForeColor = _mutedColor, Text = "1) Word belgeleri ve PNG görselleri (sürükleyin):", TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
            _wordList = MakeFileList("Belge", "Sayfa", "Seçilen");
            _wordList.SelectedIndexChanged += delegate { OnWordSelected(); };
            WireRowDragAndDrop(_wordList, _wordEntries, "CevirgecWordRow",
                delegate { _wordCustomOrder = null; UpdateWordTotal(); },
                delegate(string[] files) { AddWordFiles(files); });
            colLeft.Controls.Add(DarkUi.WrapBorder(_wordList, _listBgColor), 0, 1);

            _chkWordPageBreak = new CheckBox { Dock = DockStyle.Fill, Text = "Belgeler / sayfalar arasına yeni sayfa sonu ekle", Checked = true, ForeColor = _textColor };
            colLeft.Controls.Add(_chkWordPageBreak, 0, 2);

            FlowLayoutPanel leftBtns = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
            Button btnAdd = MakeBtn("Ekle", 58, 30, false); btnAdd.Margin = new Padding(0, 0, 4, 0);
            Button btnRem = MakeBtn("Çıkar", 56, 30, false); btnRem.Margin = new Padding(0, 0, 4, 0);
            Button btnUp = MakeBtn("▲", 32, 30, false); btnUp.Margin = new Padding(0, 0, 4, 0);
            Button btnDn = MakeBtn("▼", 32, 30, false); btnDn.Margin = new Padding(0, 0, 4, 0);
            Button btnClr = MakeBtn("Temizle", 68, 30, false); btnClr.Margin = new Padding(0, 0, 0, 0);
            leftBtns.Controls.AddRange(new Control[] { btnAdd, btnRem, btnUp, btnDn, btnClr });
            colLeft.Controls.Add(leftBtns, 0, 3);

            btnAdd.Click += delegate
            {
                using (OpenFileDialog d = new OpenFileDialog { Multiselect = true, Filter = "Word Belgeleri ve PNG/Görsel|*.docx;*.doc;*.rtf;*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.tif;*.tiff|Word Belgeleri|*.docx;*.doc;*.rtf|PNG ve Görseller|*.png;*.jpg;*.jpeg;*.webp;*.bmp" })
                    if (d.ShowDialog() == DialogResult.OK) AddWordFiles(d.FileNames);
            };
            btnRem.Click += delegate
            {
                RemoveSelected(_wordList, _wordEntries);
                _wordCustomOrder = null;
                OnWordSelected();
                UpdateWordTotal();
            };
            btnUp.Click += delegate { MoveSelected(_wordList, _wordEntries, -1); _wordCustomOrder = null; UpdateWordTotal(); };
            btnDn.Click += delegate { MoveSelected(_wordList, _wordEntries, 1); _wordCustomOrder = null; UpdateWordTotal(); };
            btnClr.Click += delegate
            {
                CleanupAllCaches(_wordEntries);
                _wordList.Items.Clear();
                _wordEntries.Clear();
                _wordCustomOrder = null;
                OnWordSelected();
                UpdateWordTotal();
            };

            TableLayoutPanel colMid = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, Padding = new Padding(0, 0, 8, 0) };
            colMid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
            colMid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30f));
            colMid.RowStyles.Add(new RowStyle(SizeType.Absolute, 62f));
            colMid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            colMid.Controls.Add(new Label { Dock = DockStyle.Fill, ForeColor = _mutedColor, Text = "2) Sıra / aralık (örn: 3, 1-2, 5):", TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
            _txtWordRange = new TextBox();
            _txtWordRange.TextChanged += delegate { ApplyWordRangeTextToChecks(); };
            colMid.Controls.Add(DarkUi.WrapTextBox(_txtWordRange), 0, 1);

            _chkWordPages = new DarkCheckedListBox();
            _chkWordPages.ItemCheck += delegate(object s, ItemCheckEventArgs e)
            {
                int idx = e.Index;
                bool isChk = (e.NewValue == CheckState.Checked);
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed || _chkWordPages.IsDisposed || idx < 0 || idx >= _chkWordPages.Items.Count) return;
                    ApplyWordChecksPreserveOrder(idx, isChk);
                    UpdateNavLabel(_chkWordPages, _lblWordNav);
                }));
            };
            _chkWordPages.SelectedIndexChanged += delegate { LoadSelectedWordThumb(); UpdateNavLabel(_chkWordPages, _lblWordNav); };

            TableLayoutPanel quick = CreateQuickButtons(_chkWordPages,
                delegate { SortOrReverseWordEntry(false); },
                delegate { SortOrReverseWordEntry(true); });
            colMid.Controls.Add(quick, 0, 2);
            colMid.Controls.Add(DarkUi.WrapBorder(_chkWordPages, _listBgColor), 0, 3);

            TableLayoutPanel colRight = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
            colRight.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
            colRight.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            colRight.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));

            _lblWordInfo = new Label { Dock = DockStyle.Fill, ForeColor = _mutedColor, Text = "3) Sayfa ön izleme (soldan bir Word belgesi seçin):", TextAlign = ContentAlignment.MiddleLeft };
            colRight.Controls.Add(_lblWordInfo, 0, 0);

            Panel wordPreviewHost = new Panel { Dock = DockStyle.Fill, BackColor = _listBgColor };
            _txtWordPreview = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Segoe UI", 9.4f),
                Text = "Ön izleme ve sayfa seçimi için soldan bir Word belgesi veya PNG görseli ekleyin.\r\n\r\nİstediğiniz sayfaları seçip DOCX veya PDF olarak birleştirebilirsiniz."
            };
            _wordTextWrap = DarkUi.WrapTextBox(_txtWordPreview);
            _pbWordThumb = new PictureBox { BackColor = _listBgColor, SizeMode = PictureBoxSizeMode.Zoom };
            _wordImgWrap = DarkUi.WrapBorder(_pbWordThumb, _listBgColor);
            _wordImgWrap.Visible = false;
            wordPreviewHost.Controls.Add(_wordTextWrap);
            wordPreviewHost.Controls.Add(_wordImgWrap);
            colRight.Controls.Add(wordPreviewHost, 0, 1);

            FlowLayoutPanel navBar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
            _btnWordPrev = MakeBtn("◀ Önceki", 82, 30, false);
            _lblWordNav = new Label { Width = 66, Height = 30, TextAlign = ContentAlignment.MiddleCenter, ForeColor = _textColor, Text = "- / -" };
            _btnWordNext = MakeBtn("Sonraki ▶", 82, 30, false);
            _btnWordToggle = MakeBtn("Seç / Kaldır", 98, 30, false);
            _btnWordZoom = MakeBtn("Tam Boy Büyüt", 108, 30, false);
            navBar.Controls.AddRange(new Control[] { _btnWordPrev, _lblWordNav, _btnWordNext, _btnWordToggle, _btnWordZoom });
            colRight.Controls.Add(navBar, 0, 2);

            _btnWordPrev.Click += delegate { StepSelection(_chkWordPages, -1); };
            _btnWordNext.Click += delegate { StepSelection(_chkWordPages, 1); };
            _btnWordToggle.Click += delegate { ToggleCurrentCheck(_chkWordPages); };
            _btnWordZoom.Click += delegate { ShowZoomDialog(_pbWordThumb, "Word Sayfa Ön İzleme"); };

            grid.Controls.Add(colLeft, 0, 0);
            grid.Controls.Add(colMid, 1, 0);
            grid.Controls.Add(colRight, 2, 0);

            tab.Controls.Add(grid);
            tab.Controls.Add(footer);
        }

        public void OpenWithFiles(IEnumerable<string> files)
        {
            List<string> pdfs = new List<string>();
            List<string> pptxs = new List<string>();
            List<string> words = new List<string>();
            List<string> imgs = new List<string>();
            if (files != null)
            {
                foreach (string f in files)
                {
                    if (!File.Exists(f)) continue;
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".pdf") pdfs.Add(f);
                    else if (ext == ".pptx" || ext == ".ppt") pptxs.Add(f);
                    else if (ext == ".docx" || ext == ".doc" || ext == ".rtf") words.Add(f);
                    else if (AppTools.ImageExts.Contains(ext)) imgs.Add(f);
                }
            }

            // Karışık dosya geldiyse en uygun sekmeyi otomatik aç (Word+PNG -> Word, PPTX+PNG -> PPTX, diğer karma -> PDF)
            int docKindCount = (pdfs.Count > 0 ? 1 : 0) + (pptxs.Count > 0 ? 1 : 0) + (words.Count > 0 ? 1 : 0);
            if (docKindCount > 1)
            {
                List<string> all = new List<string>();
                all.AddRange(pdfs); all.AddRange(words); all.AddRange(pptxs); all.AddRange(imgs);
                AddMixedToPdfTab(all);
                SelectTab(0);
            }
            else if (pdfs.Count > 0)
            {
                List<string> all = new List<string>(pdfs);
                all.AddRange(imgs);
                AddMixedToPdfTab(all);
                SelectTab(0);
            }
            else if (pptxs.Count > 0)
            {
                List<string> all = new List<string>(pptxs);
                all.AddRange(imgs);
                AddPptxFiles(all);
                SelectTab(1);
            }
            else if (words.Count > 0)
            {
                List<string> all = new List<string>(words);
                all.AddRange(imgs);
                AddWordFiles(all);
                SelectTab(2);
            }
            else if (imgs.Count > 0)
            {
                AddMixedToPdfTab(imgs);
                SelectTab(0);
            }

            ApplyTheme();
            Show();
            WindowState = FormWindowState.Normal;
            BringToFront();
            Activate();
            NativeMethods.ApplyDarkTitleBar(Handle);
        }

        private string ConvertOfficeToTempPdf(string srcPath)
        {
            string tmpPdf = Path.Combine(Path.GetTempPath(), "cevirgec_mrg_" + Guid.NewGuid().ToString("N") + ".pdf");
            string tracePath = Path.Combine(Path.GetTempPath(), "cevirgec_mrg_iz_" + Guid.NewGuid().ToString("N"));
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
                    if (DateTime.Now > deadline)
                    {
                        try { proc.Kill(); } catch { }
                        CleanupTrace(tracePath, true);
                        throw new Exception("Office 2 dakikada yanıt vermedi.");
                    }
                    Application.DoEvents();
                    Thread.Sleep(80);
                }
                string err = "";
                try { errT.Wait(1500); if (errT.IsCompleted) err = (errT.Result ?? "").Trim(); } catch { }
                CleanupTrace(tracePath, false);
                if (proc.ExitCode != 0 || !File.Exists(tmpPdf))
                {
                    try { if (File.Exists(tmpPdf)) File.Delete(tmpPdf); } catch { }
                    throw new Exception(string.IsNullOrEmpty(err) ? "PDF'ye dönüştürülemedi." : err);
                }
            }
            return tmpPdf;
        }

        private void AddMixedToPdfTab(IEnumerable<string> files)
        {
            if (_busy) return;
            List<string> errs = new List<string>();
            SetBusy(true);
            try
            {
                foreach (string f in files)
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    bool isPdf = (ext == ".pdf");
                    bool isOffice = (ext == ".docx" || ext == ".doc" || ext == ".rtf" || ext == ".pptx" || ext == ".ppt");
                    bool isImg = AppTools.ImageExts.Contains(ext);
                    if (!isPdf && !isOffice && !isImg) continue;
                    try
                    {
                        string pdfPath = f;
                        bool isTemp = false;
                        if (isOffice)
                        {
                            _lblPdfInfo.Text = "Office → PDF dönüştürülüyor: " + Path.GetFileName(f) + "…";
                            Application.DoEvents();
                            pdfPath = ConvertOfficeToTempPdf(f);
                            isTemp = true;
                        }
                        else if (isImg)
                        {
                            _lblPdfInfo.Text = "Görsel → PDF hazırlanıyor: " + Path.GetFileName(f) + "…";
                            Application.DoEvents();
                            string tmpImgPdf = Path.Combine(Path.GetTempPath(), "cevirgec_imgpdf_" + Guid.NewGuid().ToString("N") + ".pdf");
                            ConversionEngine.ConvertImageToSinglePagePdf(f, tmpImgPdf);
                            pdfPath = tmpImgPdf;
                            isTemp = true;
                        }
                        int n = ConversionEngine.GetPdfPageCount(pdfPath);
                        string rng = n > 0 ? (n == 1 ? "1" : "1-" + n) : "";
                        MergeEntry me = new MergeEntry { OrigPath = f, Path = pdfPath, IsTempPdf = isTemp, TotalPages = n, RangeText = rng };
                        _pdfEntries.Add(me);
                        ListViewItem item = new ListViewItem(me.DisplayName);
                        item.SubItems.Add(n.ToString());
                        item.SubItems.Add(rng);
                        item.ToolTipText = f;
                        _pdfList.Items.Add(item);
                    }
                    catch (Exception ex) { errs.Add(Path.GetFileName(f) + ": " + ex.Message); }
                }
            }
            finally { SetBusy(false); }

            InvalidateCustomOrder(true);
            if (_pdfList.SelectedIndices.Count == 0 && _pdfList.Items.Count > 0)
                _pdfList.Items[0].Selected = true;
            UpdatePdfTotal();
            if (errs.Count > 0)
                DarkUi.ShowMessage("Bazı dosyalar eklenemedi:\n\n" + string.Join("\n", errs.ToArray()), "Çevirgeç");
        }

        private void AddPptxFiles(IEnumerable<string> files)
        {
            List<string> errs = new List<string>();
            foreach (string f in files)
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext == ".ppt")
                {
                    errs.Add(Path.GetFileName(f) + ": Eski .ppt biçimi slayt birleştirmede desteklenmiyor. Lütfen .pptx olarak kaydedin veya ilk sekmede PDF'ye aktarın.");
                    continue;
                }
                bool isImg = AppTools.ImageExts.Contains(ext);
                if (ext != ".pptx" && !isImg) continue;
                try
                {
                    List<string> labels = isImg
                        ? new List<string> { "Slayt 1 — " + ext.TrimStart('.').ToUpperInvariant() + " Görsel" }
                        : ConversionEngine.GetPptxSlidesInfo(f);
                    int n = labels.Count;
                    string rng = n > 0 ? (n == 1 ? "1" : "1-" + n) : "";
                    MergeEntry me = new MergeEntry { OrigPath = f, Path = f, TotalPages = n, RangeText = rng, SlideLabels = labels };
                    _pptxEntries.Add(me);
                    ListViewItem item = new ListViewItem(me.DisplayName);
                    item.SubItems.Add(n.ToString());
                    item.SubItems.Add(rng);
                    item.ToolTipText = f;
                    _pptxList.Items.Add(item);
                }
                catch (Exception ex) { errs.Add(Path.GetFileName(f) + ": " + ex.Message); }
            }
            InvalidateCustomOrder(false);
            if (_pptxList.SelectedIndices.Count == 0 && _pptxList.Items.Count > 0)
                _pptxList.Items[0].Selected = true;
            UpdatePptxTotal();
            if (errs.Count > 0)
                DarkUi.ShowMessage("Bazı PPTX'ler eklenemedi:\n\n" + string.Join("\n", errs.ToArray()), "Çevirgeç");
        }

        private void AddWordFiles(IEnumerable<string> files)
        {
            if (_busy) return;
            List<string> notes = new List<string>();
            SetBusy(true);
            try
            {
                foreach (string f in files)
                {
                    if (!File.Exists(f)) continue;
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    bool isWord = (ext == ".docx" || ext == ".doc" || ext == ".rtf");
                    bool isImg = AppTools.ImageExts.Contains(ext);
                    if (!isWord && !isImg) continue;

                    string previewPdf = null;
                    int pageCount = 1;
                    if (isWord)
                    {
                        try
                        {
                            _lblWordInfo.ForeColor = _mutedColor;
                            _lblWordInfo.Text = "Sayfa düzeni okunuyor: " + Path.GetFileName(f) + "…";
                            Application.DoEvents();
                            previewPdf = ConvertOfficeToTempPdf(f);
                            pageCount = Math.Max(1, ConversionEngine.GetPdfPageCount(previewPdf));
                        }
                        catch (Exception ex)
                        {
                            // Microsoft Word PDF onizlemesi hazirlanamazsa app.xml sayfa sayisi + metin onizlemesine dus
                            previewPdf = null;
                            pageCount = Math.Max(1, ConversionEngine.GetDocxAppXmlPageCount(f));
                            notes.Add(Path.GetFileName(f) + ": Canlı sayfa görseli hazırlanamadı (" + ex.Message + "). Tahmini sayfa sayısı kullanıldı.");
                        }
                    }

                    string rng = pageCount == 1 ? "1" : "1-" + pageCount;
                    MergeEntry me = new MergeEntry
                    {
                        OrigPath = f,
                        Path = f,
                        PreviewPdfPath = previewPdf,
                        TotalPages = pageCount,
                        RangeText = rng
                    };
                    _wordEntries.Add(me);
                    ListViewItem item = new ListViewItem(me.DisplayName);
                    item.SubItems.Add(pageCount.ToString());
                    item.SubItems.Add(rng);
                    item.ToolTipText = f;
                    _wordList.Items.Add(item);
                }
            }
            finally { SetBusy(false); }

            _wordCustomOrder = null;
            if (_wordList.SelectedIndices.Count == 0 && _wordList.Items.Count > 0)
                _wordList.Items[0].Selected = true;
            UpdateWordTotal();
            if (notes.Count > 0)
                DarkUi.ShowMessage(string.Join("\n\n", notes.ToArray()), "Çevirgeç — Word Sayfa Seçimi");
        }

        private static void CleanupEntryCache(MergeEntry me)
        {
            if (me == null) return;
            if (!string.IsNullOrEmpty(me.PreviewCacheDir))
            {
                try { if (Directory.Exists(me.PreviewCacheDir)) Directory.Delete(me.PreviewCacheDir, true); } catch { }
                me.PreviewCacheDir = null;
            }
            if (!string.IsNullOrEmpty(me.PreviewPdfPath))
            {
                try { if (File.Exists(me.PreviewPdfPath)) File.Delete(me.PreviewPdfPath); } catch { }
                me.PreviewPdfPath = null;
            }
            if (me.IsTempPdf && !string.IsNullOrEmpty(me.Path))
            {
                try { if (File.Exists(me.Path)) File.Delete(me.Path); } catch { }
                me.IsTempPdf = false;
            }
        }

        private static void CleanupAllCaches(List<MergeEntry> entries)
        {
            foreach (MergeEntry me in entries) CleanupEntryCache(me);
        }

        private static void RemoveSelected(ListView lv, List<MergeEntry> entries)
        {
            if (lv.SelectedIndices.Count == 0) return;
            List<int> idxs = new List<int>();
            foreach (int i in lv.SelectedIndices) idxs.Add(i);
            idxs.Sort();
            for (int k = idxs.Count - 1; k >= 0; k--)
            {
                CleanupEntryCache(entries[idxs[k]]);
                entries.RemoveAt(idxs[k]);
                lv.Items.RemoveAt(idxs[k]);
            }
        }

        private static void MoveSelected(ListView lv, List<MergeEntry> entries, int dir)
        {
            if (lv.SelectedIndices.Count != 1) return;
            int idx = lv.SelectedIndices[0];
            int target = idx + dir;
            if (target < 0 || target >= entries.Count) return;

            MergeEntry tmp = entries[idx];
            entries[idx] = entries[target];
            entries[target] = tmp;

            ListViewItem item = lv.Items[idx];
            lv.Items.RemoveAt(idx);
            lv.Items.Insert(target, item);
            item.Selected = true;
            item.Focused = true;
        }

        private static void MoveSelectedExtreme(ListView lv, List<MergeEntry> entries, bool toTop)
        {
            if (lv.SelectedIndices.Count != 1) return;
            int idx = lv.SelectedIndices[0];
            int target = toTop ? 0 : entries.Count - 1;
            if (idx == target) return;

            MergeEntry me = entries[idx];
            entries.RemoveAt(idx);
            entries.Insert(target, me);

            ListViewItem item = lv.Items[idx];
            lv.Items.RemoveAt(idx);
            lv.Items.Insert(target, item);
            item.Selected = true;
            item.Focused = true;
        }

        private static void ReverseList(ListView lv, List<MergeEntry> entries)
        {
            if (entries.Count < 2) return;
            entries.Reverse();
            List<ListViewItem> items = new List<ListViewItem>();
            foreach (ListViewItem it in lv.Items) items.Add(it);
            items.Reverse();
            lv.BeginUpdate();
            lv.Items.Clear();
            foreach (ListViewItem it in items) lv.Items.Add(it);
            lv.EndUpdate();
        }

        private void InvalidateCustomOrder(bool isPdf)
        {
            if (isPdf) _pdfCustomOrder = null;
            else _pptxCustomOrder = null;
        }

        private void OnPdfSelected()
        {
            _syncing = true;
            try
            {
                _chkPdfPages.Items.Clear();
                ClearThumb(_pbPdfThumb);
                if (_pdfList.SelectedIndices.Count != 1)
                {
                    _txtPdfRange.Text = "";
                    _lblPdfInfo.Text = "3) Ön izleme (soldan bir dosya seçin):";
                    _lblPdfNav.Text = "- / -";
                    return;
                }
                MergeEntry me = _pdfEntries[_pdfList.SelectedIndices[0]];
                _txtPdfRange.Text = me.RangeText;
                HashSet<int> set = new HashSet<int>();
                try { foreach (int p in ConversionEngine.ParsePageRanges(me.RangeText, me.TotalPages)) set.Add(p); } catch { }
                for (int i = 1; i <= me.TotalPages; i++)
                    _chkPdfPages.Items.Add("Sayfa " + i, set.Contains(i));
                if (_chkPdfPages.Items.Count > 0) _chkPdfPages.SelectedIndex = 0;
                _lblPdfInfo.Text = string.Format("3) {0} — {1} sayfa", me.DisplayName, me.TotalPages);
            }
            finally { _syncing = false; }
            UpdateNavLabel(_chkPdfPages, _lblPdfNav);
            LoadSelectedPdfThumb();
        }

        private void OnPptxSelected()
        {
            _syncing = true;
            try
            {
                _chkPptxSlides.Items.Clear();
                ClearThumb(_pbPptxThumb);
                if (_pptxList.SelectedIndices.Count != 1)
                {
                    _txtPptxRange.Text = "";
                    _lblPptxInfo.Text = "3) Slayt ön izleme (soldan bir PPTX seçin):";
                    _lblPptxNav.Text = "- / -";
                    return;
                }
                MergeEntry me = _pptxEntries[_pptxList.SelectedIndices[0]];
                _txtPptxRange.Text = me.RangeText;
                HashSet<int> set = new HashSet<int>();
                try { foreach (int p in ConversionEngine.ParsePageRanges(me.RangeText, me.TotalPages)) set.Add(p); } catch { }
                for (int i = 1; i <= me.TotalPages; i++)
                {
                    string lbl = (me.SlideLabels != null && i - 1 < me.SlideLabels.Count) ? me.SlideLabels[i - 1] : ("Slayt " + i);
                    _chkPptxSlides.Items.Add(lbl, set.Contains(i));
                }
                if (_chkPptxSlides.Items.Count > 0) _chkPptxSlides.SelectedIndex = 0;
                _lblPptxInfo.Text = string.Format("3) {0} — {1} slayt", me.DisplayName, me.TotalPages);
            }
            finally { _syncing = false; }
            UpdateNavLabel(_chkPptxSlides, _lblPptxNav);
            LoadSelectedPptxThumb();
        }

        private void OnWordSelected()
        {
            _syncing = true;
            try
            {
                _chkWordPages.Items.Clear();
                ClearThumb(_pbWordThumb);
                if (_wordList.SelectedIndices.Count != 1)
                {
                    _txtWordRange.Text = "";
                    _lblWordNav.Text = "- / -";
                    if (_wordImgWrap != null) _wordImgWrap.Visible = false;
                    if (_wordTextWrap != null) _wordTextWrap.Visible = true;
                    _lblWordInfo.ForeColor = _mutedColor;
                    _lblWordInfo.Text = "3) Sayfa ön izleme (soldan bir Word belgesi seçin):";
                    _txtWordPreview.Text = "Ön izleme ve sayfa seçimi için soldan bir Word belgesi veya PNG görseli seçin.";
                    return;
                }
                MergeEntry me = _wordEntries[_wordList.SelectedIndices[0]];
                _txtWordRange.Text = me.RangeText;
                HashSet<int> set = new HashSet<int>();
                try { foreach (int p in ConversionEngine.ParsePageRanges(me.RangeText, me.TotalPages)) set.Add(p); } catch { }
                string ext = (Path.GetExtension(me.Path) ?? "").ToLowerInvariant();
                bool isImg = AppTools.ImageExts.Contains(ext);
                for (int i = 1; i <= me.TotalPages; i++)
                    _chkWordPages.Items.Add(isImg ? "Görsel 1" : ("Sayfa " + i), set.Contains(i));
                if (_chkWordPages.Items.Count > 0) _chkWordPages.SelectedIndex = 0;
                _lblWordInfo.ForeColor = _mutedColor;
                _lblWordInfo.Text = string.Format("3) {0} — {1} sayfa", me.DisplayName, me.TotalPages);
            }
            finally { _syncing = false; }
            UpdateNavLabel(_chkWordPages, _lblWordNav);
            LoadSelectedWordThumb();
        }

        private void LoadSelectedWordThumb()
        {
            if (_wordList.SelectedIndices.Count != 1 || _chkWordPages.SelectedIndex < 0)
            {
                ClearThumb(_pbWordThumb);
                return;
            }
            MergeEntry me = _wordEntries[_wordList.SelectedIndices[0]];
            string ext = (Path.GetExtension(me.Path) ?? "").ToLowerInvariant();
            if (AppTools.ImageExts.Contains(ext))
            {
                if (_wordTextWrap != null) _wordTextWrap.Visible = false;
                if (_wordImgWrap != null) _wordImgWrap.Visible = true;
                try { SetThumbImage(_pbWordThumb, AppTools.LoadBitmapNoLock(me.Path)); }
                catch { ClearThumb(_pbWordThumb); }
                return;
            }

            if (!string.IsNullOrEmpty(me.PreviewPdfPath) && File.Exists(me.PreviewPdfPath))
            {
                try
                {
                    Bitmap bmp = ConversionEngine.RenderPdfSinglePageThumbnail(me.PreviewPdfPath, _chkWordPages.SelectedIndex, 900);
                    if (bmp != null)
                    {
                        if (_wordTextWrap != null) _wordTextWrap.Visible = false;
                        if (_wordImgWrap != null) _wordImgWrap.Visible = true;
                        SetThumbImage(_pbWordThumb, bmp);
                        return;
                    }
                }
                catch { }
            }

            ClearThumb(_pbWordThumb);
            if (_wordImgWrap != null) _wordImgWrap.Visible = false;
            if (_wordTextWrap != null) _wordTextWrap.Visible = true;
            _txtWordPreview.Text = ConversionEngine.GetWordPreviewText(me.Path);
        }

        private void ApplyWordRangeTextToChecks()
        {
            if (_syncing || _wordList.SelectedIndices.Count != 1) return;
            _syncing = true;
            try
            {
                int idx = _wordList.SelectedIndices[0];
                MergeEntry me = _wordEntries[idx];
                me.RangeText = _txtWordRange.Text.Trim();
                _wordList.Items[idx].SubItems[2].Text = string.IsNullOrEmpty(me.RangeText) ? "(yok)" : me.RangeText;
                List<int> parsed = ConversionEngine.ParsePageRanges(me.RangeText, me.TotalPages);
                HashSet<int> set = new HashSet<int>(parsed);
                for (int i = 0; i < _chkWordPages.Items.Count; i++)
                    _chkWordPages.SetItemChecked(i, set.Contains(i + 1));
                _lblWordInfo.ForeColor = _mutedColor;
                _lblWordInfo.Text = string.Format("3) {0} — {1} sayfa seçildi", me.DisplayName, parsed.Count);
                _wordCustomOrder = null;
            }
            catch (Exception ex)
            {
                _lblWordInfo.ForeColor = Color.FromArgb(255, 130, 120);
                _lblWordInfo.Text = ex.Message;
            }
            finally { _syncing = false; }
            UpdateWordTotal();
        }

        private void ApplyWordChecksPreserveOrder(int changedIdx, bool isNowChecked)
        {
            if (_syncing || _wordList.SelectedIndices.Count != 1) return;
            _syncing = true;
            try
            {
                int idx = _wordList.SelectedIndices[0];
                MergeEntry me = _wordEntries[idx];
                int pageNum = changedIdx + 1;
                List<int> cur = new List<int>();
                try { cur = ConversionEngine.ParsePageRanges(me.RangeText, me.TotalPages); }
                catch { cur = new List<int>(); }

                if (isNowChecked)
                {
                    if (!cur.Contains(pageNum)) cur.Add(pageNum);
                }
                else
                {
                    cur.RemoveAll(delegate(int p) { return p == pageNum; });
                }

                string formatted = ConversionEngine.FormatPageRanges(cur);
                me.RangeText = formatted;
                _txtWordRange.Text = formatted;
                _wordList.Items[idx].SubItems[2].Text = string.IsNullOrEmpty(formatted) ? "(yok)" : formatted;
                _lblWordInfo.ForeColor = _mutedColor;
                _lblWordInfo.Text = string.Format("3) {0} — {1} sayfa seçildi", me.DisplayName, cur.Count);
                _wordCustomOrder = null;
            }
            finally { _syncing = false; }
            UpdateWordTotal();
        }

        private void SortOrReverseWordEntry(bool reverse)
        {
            if (_wordList.SelectedIndices.Count != 1) return;
            _syncing = true;
            try
            {
                int idx = _wordList.SelectedIndices[0];
                MergeEntry me = _wordEntries[idx];
                List<int> cur;
                try { cur = ConversionEngine.ParsePageRanges(me.RangeText, me.TotalPages); }
                catch { cur = new List<int>(); }
                if (cur.Count == 0) return;
                if (reverse) cur.Reverse();
                else cur.Sort();
                string formatted = ConversionEngine.FormatPageRanges(cur);
                me.RangeText = formatted;
                _txtWordRange.Text = formatted;
                _wordList.Items[idx].SubItems[2].Text = formatted;
                _lblWordInfo.ForeColor = _mutedColor;
                _lblWordInfo.Text = string.Format("3) {0} — {1} sayfa ({2})", me.DisplayName, cur.Count, reverse ? "ters sıra" : "artan sıra");
            }
            finally { _syncing = false; }
            _wordCustomOrder = null;
            UpdateWordTotal();
        }

        private static void StepSelection(CheckedListBox clb, int delta)
        {
            if (clb.Items.Count == 0) return;
            int idx = clb.SelectedIndex;
            if (idx < 0) idx = 0;
            else idx = Math.Max(0, Math.Min(clb.Items.Count - 1, idx + delta));
            clb.SelectedIndex = idx;
        }

        private static void ToggleCurrentCheck(CheckedListBox clb)
        {
            if (clb.SelectedIndex < 0) return;
            int idx = clb.SelectedIndex;
            clb.SetItemChecked(idx, !clb.GetItemChecked(idx));
        }

        private static void UpdateNavLabel(CheckedListBox clb, Label lbl)
        {
            if (clb.Items.Count == 0 || clb.SelectedIndex < 0) lbl.Text = "- / -";
            else lbl.Text = string.Format("{0} / {1}", clb.SelectedIndex + 1, clb.Items.Count);
        }

        private void ShowZoomDialog(PictureBox src, string title)
        {
            if (src == null || src.Image == null)
            {
                DarkUi.ShowMessage("Önce ön izlenecek bir sayfa/slayt seçin.", "Çevirgeç");
                return;
            }
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            using (Form d = new Form
            {
                Text = title,
                ClientSize = new Size(Math.Min(1000, wa.Width - 60), Math.Min(680, wa.Height - 60)),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = _bgColor, ForeColor = _textColor, MinimizeBox = false
            })
            {
                PictureBox pb = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = _bgColor, Image = new Bitmap(src.Image) };
                d.Controls.Add(pb);
                d.FormClosed += delegate { if (pb.Image != null) pb.Image.Dispose(); };
                d.Shown += delegate { NativeMethods.ApplyDarkTitleBar(d.Handle); };
                d.ShowDialog(this);
            }
        }

        private void SetQuickSelection(CheckedListBox clb, int mode)
        {
            // Hızlı seçim (Tümü / Hiçbiri / Tek / Çift) temiz sıralı liste oluşturur
            bool isPdf = (clb == _chkPdfPages);
            bool isWord = (clb == _chkWordPages);
            ListView lv = isPdf ? _pdfList : (isWord ? _wordList : _pptxList);
            List<MergeEntry> entries = isPdf ? _pdfEntries : (isWord ? _wordEntries : _pptxEntries);
            TextBox txt = isPdf ? _txtPdfRange : (isWord ? _txtWordRange : _txtPptxRange);
            Label info = isPdf ? _lblPdfInfo : (isWord ? _lblWordInfo : _lblPptxInfo);
            if (lv.SelectedIndices.Count != 1) return;

            _syncing = true;
            try
            {
                int idx = lv.SelectedIndices[0];
                MergeEntry me = entries[idx];
                List<int> sel = new List<int>();
                for (int i = 0; i < clb.Items.Count; i++)
                {
                    bool check = mode == 0 ? true : mode == 1 ? false : mode == 2 ? ((i + 1) % 2 == 1) : ((i + 1) % 2 == 0);
                    clb.SetItemChecked(i, check);
                    if (check) sel.Add(i + 1);
                }
                string formatted = ConversionEngine.FormatPageRanges(sel);
                me.RangeText = formatted;
                txt.Text = formatted;
                lv.Items[idx].SubItems[2].Text = string.IsNullOrEmpty(formatted) ? "(yok)" : formatted;
                info.ForeColor = _mutedColor;
                info.Text = string.Format("3) {0} — {1} adet seçildi", me.DisplayName, sel.Count);
            }
            finally { _syncing = false; }
            if (isWord) { _wordCustomOrder = null; UpdateWordTotal(); }
            else
            {
                InvalidateCustomOrder(isPdf);
                if (isPdf) UpdatePdfTotal(); else UpdatePptxTotal();
            }
        }

        private void SortOrReverseEntry(ListView lv, List<MergeEntry> entries, TextBox txt, CheckedListBox clb, Label info, bool reverse, Action updateTotal, bool isPdf)
        {
            if (lv.SelectedIndices.Count != 1) return;
            _syncing = true;
            try
            {
                int idx = lv.SelectedIndices[0];
                MergeEntry me = entries[idx];
                List<int> cur;
                try { cur = ConversionEngine.ParsePageRanges(me.RangeText, me.TotalPages); }
                catch { cur = new List<int>(); }
                if (cur.Count == 0) return;
                if (reverse) cur.Reverse();
                else cur.Sort();
                string formatted = ConversionEngine.FormatPageRanges(cur);
                me.RangeText = formatted;
                txt.Text = formatted;
                lv.Items[idx].SubItems[2].Text = formatted;
                info.ForeColor = _mutedColor;
                info.Text = string.Format("3) {0} — {1} adet ({2})", me.DisplayName, cur.Count, reverse ? "ters sıra" : "artan sıra");
            }
            finally { _syncing = false; }
            InvalidateCustomOrder(isPdf);
            updateTotal();
        }

        private void ApplyRangeTextToChecks(ListView lv, List<MergeEntry> entries, TextBox txt, CheckedListBox clb, Label info, Action updateTotal, bool isPdf)
        {
            if (_syncing || lv.SelectedIndices.Count != 1) return;
            _syncing = true;
            try
            {
                int idx = lv.SelectedIndices[0];
                MergeEntry me = entries[idx];
                me.RangeText = txt.Text.Trim();
                lv.Items[idx].SubItems[2].Text = string.IsNullOrEmpty(me.RangeText) ? "(yok)" : me.RangeText;
                List<int> parsed = ConversionEngine.ParsePageRanges(me.RangeText, me.TotalPages);
                HashSet<int> set = new HashSet<int>(parsed);
                for (int i = 0; i < clb.Items.Count; i++)
                    clb.SetItemChecked(i, set.Contains(i + 1));
                info.ForeColor = _mutedColor;
                info.Text = string.Format("3) {0} — {1} adet seçildi", me.DisplayName, parsed.Count);
                InvalidateCustomOrder(isPdf);
            }
            catch (Exception ex)
            {
                info.ForeColor = Color.FromArgb(255, 130, 120);
                info.Text = ex.Message;
            }
            finally { _syncing = false; }
            updateTotal();
        }

        private void ApplyChecksPreserveOrder(ListView lv, List<MergeEntry> entries, TextBox txt, CheckedListBox clb, Label info, int changedIdx, bool isNowChecked, Action updateTotal, bool isPdf)
        {
            if (_syncing || lv.SelectedIndices.Count != 1) return;
            _syncing = true;
            try
            {
                int idx = lv.SelectedIndices[0];
                MergeEntry me = entries[idx];
                int pageNum = changedIdx + 1;
                List<int> cur = new List<int>();
                try { cur = ConversionEngine.ParsePageRanges(me.RangeText, me.TotalPages); }
                catch { cur = new List<int>(); }

                if (isNowChecked)
                {
                    if (!cur.Contains(pageNum)) cur.Add(pageNum); // Kullanıcının seçme sırasını koru!
                }
                else
                {
                    cur.RemoveAll(delegate(int p) { return p == pageNum; });
                }

                string formatted = ConversionEngine.FormatPageRanges(cur);
                me.RangeText = formatted;
                txt.Text = formatted;
                lv.Items[idx].SubItems[2].Text = string.IsNullOrEmpty(formatted) ? "(yok)" : formatted;
                info.ForeColor = _mutedColor;
                info.Text = string.Format("3) {0} — {1} adet seçildi", me.DisplayName, cur.Count);
                InvalidateCustomOrder(isPdf);
            }
            finally { _syncing = false; }
            updateTotal();
        }

        private List<OrderQueueItem> BuildDefaultQueue(List<MergeEntry> entries)
        {
            List<OrderQueueItem> q = new List<OrderQueueItem>();
            foreach (MergeEntry me in entries)
            {
                if (string.IsNullOrWhiteSpace(me.RangeText)) continue;
                try
                {
                    foreach (int p in ConversionEngine.ParsePageRanges(me.RangeText, me.TotalPages))
                        q.Add(new OrderQueueItem { Entry = me, Page = p });
                }
                catch { }
            }
            return q;
        }

        private List<OrderQueueItem> GetEffectiveQueue(MergeTabKind kind)
        {
            List<OrderQueueItem> custom = kind == MergeTabKind.Pdf ? _pdfCustomOrder : (kind == MergeTabKind.Word ? _wordCustomOrder : _pptxCustomOrder);
            if (custom != null) return new List<OrderQueueItem>(custom);
            List<MergeEntry> entries = kind == MergeTabKind.Pdf ? _pdfEntries : (kind == MergeTabKind.Word ? _wordEntries : _pptxEntries);
            return BuildDefaultQueue(entries);
        }

        private void UpdatePdfTotal()
        {
            List<OrderQueueItem> q = GetEffectiveQueue(MergeTabKind.Pdf);
            string tag = _pdfCustomOrder != null ? " (Özel sıra aktif)" : "";
            _lblPdfTotal.Text = string.Format("Toplam: {0} sayfa ({1} dosya){2}   |   qpdf {3}",
                q.Count, _pdfEntries.Count, tag, !string.IsNullOrEmpty(AppTools.Qpdf) ? "hazır" : "yok");
        }

        private void UpdatePptxTotal()
        {
            List<OrderQueueItem> q = GetEffectiveQueue(MergeTabKind.Pptx);
            string tag = _pptxCustomOrder != null ? " (Özel sıra aktif)" : "";
            _lblPptxTotal.Text = string.Format("Toplam: {0} slayt ({1} sunum){2}   |   Tema korunur.",
                q.Count, _pptxEntries.Count, tag);
        }

        private void UpdateWordTotal()
        {
            List<OrderQueueItem> q = GetEffectiveQueue(MergeTabKind.Word);
            string tag = _wordCustomOrder != null ? " (Özel sıra aktif)" : "";
            _lblWordTotal.Text = string.Format("Toplam: {0} sayfa ({1} belge){2}   |   Sayfa seçimi aktif.",
                q.Count, _wordEntries.Count, tag);
        }

        private Bitmap RenderItemPreview(OrderQueueItem qi, MergeTabKind kind, int maxSide)
        {
            if (qi == null || qi.Entry == null) return null;
            try
            {
                if (kind == MergeTabKind.Pdf)
                    return ConversionEngine.RenderPdfSinglePageThumbnail(qi.Entry.Path, qi.Page - 1, maxSide);
                string ext = (Path.GetExtension(qi.Entry.Path) ?? "").ToLowerInvariant();
                if (AppTools.ImageExts.Contains(ext))
                    return AppTools.LoadBitmapNoLock(qi.Entry.Path);
                if (kind == MergeTabKind.Word)
                {
                    if (!string.IsNullOrEmpty(qi.Entry.PreviewPdfPath) && File.Exists(qi.Entry.PreviewPdfPath))
                        return ConversionEngine.RenderPdfSinglePageThumbnail(qi.Entry.PreviewPdfPath, qi.Page - 1, maxSide);
                    return null;
                }
                if (!string.IsNullOrEmpty(qi.Entry.PreviewCacheDir))
                {
                    string png = Path.Combine(qi.Entry.PreviewCacheDir, string.Format("slayt_{0:D4}.png", qi.Page));
                    if (File.Exists(png))
                        return AppTools.LoadBitmapNoLock(png);
                }
                if (qi.Page == 1) return ConversionEngine.ExtractPptxEmbeddedThumbnail(qi.Entry.Path);
            }
            catch { }
            return null;
        }

        private void OpenOrderDialog(MergeTabKind kind)
        {
            List<MergeEntry> entries = kind == MergeTabKind.Pdf ? _pdfEntries : (kind == MergeTabKind.Word ? _wordEntries : _pptxEntries);
            string unit = kind == MergeTabKind.Pptx ? "Slayt" : "Sayfa";
            string titleKind = kind == MergeTabKind.Pdf ? "PDF / Karma" : (kind == MergeTabKind.Word ? "Word" : "PPTX");
            List<OrderQueueItem> working = GetEffectiveQueue(kind);
            if (working.Count == 0)
            {
                DarkUi.ShowMessage("Önce dosya ekleyip en az bir " + unit.ToLowerInvariant() + " seçin.", "Çevirgeç");
                return;
            }

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            using (Form dlg = new Form
            {
                Text = "Birleştirme Sırasını Düzenle — " + titleKind,
                ClientSize = new Size(Math.Min(1000, wa.Width - 80), Math.Min(600, wa.Height - 80)),
                MinimumSize = new Size(820, 480),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = _bgColor, ForeColor = _textColor, Font = Font, Icon = Icon
            })
            {
                bool mergeNow = false;
                bool applied = false;

                Panel footer = new Panel { Dock = DockStyle.Bottom, Height = 56, BackColor = _footerBg, Padding = new Padding(12, 8, 12, 8), Tag = "footer" };
                Button btnMergeNow = MakeBtn("Bu Sırayla Birleştir", 174, 38, true); btnMergeNow.Dock = DockStyle.Right;
                Panel sp1 = new Panel { Dock = DockStyle.Right, Width = 8, BackColor = footer.BackColor };
                Button btnApply = MakeBtn("Sırayı Uygula", 128, 38, false); btnApply.Dock = DockStyle.Right; StyleAccentOutline(btnApply);
                Panel sp2 = new Panel { Dock = DockStyle.Right, Width = 8, BackColor = footer.BackColor };
                Button btnCancel = MakeBtn("Vazgeç", 90, 38, false); btnCancel.Dock = DockStyle.Right;
                Label lblCount = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = _textColor };
                footer.Controls.Add(lblCount);
                footer.Controls.Add(btnCancel); footer.Controls.Add(sp2);
                footer.Controls.Add(btnApply); footer.Controls.Add(sp1);
                footer.Controls.Add(btnMergeNow);

                TableLayoutPanel body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(10) };
                body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56f));
                body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44f));
                body.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

                TableLayoutPanel left = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, Padding = new Padding(0, 0, 10, 0) };
                left.RowStyles.Add(new RowStyle(SizeType.Absolute, 22f));
                left.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                left.RowStyles.Add(new RowStyle(SizeType.Absolute, 36f));
                left.RowStyles.Add(new RowStyle(SizeType.Absolute, 36f));

                left.Controls.Add(new Label { Dock = DockStyle.Fill, ForeColor = _mutedColor, Text = "Birleşme sırası — fareyle tutup yukarı / aşağı kaydırıp taşıyın:" }, 0, 0);
                DragOrderListBox lb = new DragOrderListBox();
                left.Controls.Add(DarkUi.WrapBorder(lb, _listBgColor), 0, 1);

                FlowLayoutPanel moveRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 4, 0, 0) };
                Button bTop = MakeBtn("En Üste", 74, 28, false);
                Button bUp = MakeBtn("▲ Yukarı", 80, 28, false);
                Button bDn = MakeBtn("▼ Aşağı", 80, 28, false);
                Button bBot = MakeBtn("En Alta", 74, 28, false);
                Button bDel = MakeBtn("Çıkar", 64, 28, false);
                moveRow.Controls.AddRange(new Control[] { bTop, bUp, bDn, bBot, bDel });
                left.Controls.Add(moveRow, 0, 2);

                FlowLayoutPanel smartRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 4, 0, 0) };
                Button bInterleave = MakeBtn("Harmanla (A1, B1, A2, B2)", 178, 28, false);
                Button bRev = MakeBtn("Ters Çevir", 86, 28, false);
                Button bReset = MakeBtn("Dosya Sırasına Sıfırla", 150, 28, false);
                smartRow.Controls.AddRange(new Control[] { bInterleave, bRev, bReset });
                left.Controls.Add(smartRow, 0, 3);

                PictureBox pb = new PictureBox { BackColor = _listBgColor, SizeMode = PictureBoxSizeMode.Zoom };
                body.Controls.Add(left, 0, 0);
                body.Controls.Add(DarkUi.WrapBorder(pb, _listBgColor), 1, 0);

                Action<int> refreshList = delegate(int selectIdx)
                {
                    lb.BeginUpdate();
                    lb.Items.Clear();
                    for (int i = 0; i < working.Count; i++)
                        lb.Items.Add(string.Format("{0}.  {1}", i + 1, working[i].Label(unit)));
                    lb.EndUpdate();
                    if (working.Count > 0)
                        lb.SelectedIndex = Math.Max(0, Math.Min(working.Count - 1, selectIdx));
                    lblCount.Text = string.Format("Toplam {0} {1} — fareyle veya düğmelerle istediğiniz sıraya taşıyabilirsiniz.", working.Count, unit.ToLowerInvariant());
                };

                lb.ItemReordered = delegate(int fromIdx, int toIdx)
                {
                    if (fromIdx < 0 || fromIdx >= working.Count || toIdx < 0 || toIdx >= working.Count) return;
                    OrderQueueItem moved = working[fromIdx];
                    working.RemoveAt(fromIdx);
                    working.Insert(toIdx, moved);
                    refreshList(toIdx);
                };

                lb.SelectedIndexChanged += delegate
                {
                    if (lb.SelectedIndex >= 0 && lb.SelectedIndex < working.Count)
                    {
                        Bitmap bmp = RenderItemPreview(working[lb.SelectedIndex], kind, 700);
                        SetThumbImage(pb, bmp);
                    }
                    else
                    {
                        ClearThumb(pb);
                    }
                };

                bUp.Click += delegate
                {
                    int i = lb.SelectedIndex;
                    if (i <= 0) return;
                    OrderQueueItem t = working[i]; working[i] = working[i - 1]; working[i - 1] = t;
                    refreshList(i - 1);
                };
                bDn.Click += delegate
                {
                    int i = lb.SelectedIndex;
                    if (i < 0 || i >= working.Count - 1) return;
                    OrderQueueItem t = working[i]; working[i] = working[i + 1]; working[i + 1] = t;
                    refreshList(i + 1);
                };
                bTop.Click += delegate
                {
                    int i = lb.SelectedIndex;
                    if (i <= 0) return;
                    OrderQueueItem t = working[i]; working.RemoveAt(i); working.Insert(0, t);
                    refreshList(0);
                };
                bBot.Click += delegate
                {
                    int i = lb.SelectedIndex;
                    if (i < 0 || i >= working.Count - 1) return;
                    OrderQueueItem t = working[i]; working.RemoveAt(i); working.Add(t);
                    refreshList(working.Count - 1);
                };
                bDel.Click += delegate
                {
                    int i = lb.SelectedIndex;
                    if (i < 0) return;
                    working.RemoveAt(i);
                    refreshList(i);
                };
                bRev.Click += delegate
                {
                    working.Reverse();
                    refreshList(0);
                };
                bReset.Click += delegate
                {
                    working = BuildDefaultQueue(entries);
                    refreshList(0);
                };
                bInterleave.Click += delegate
                {
                    List<List<OrderQueueItem>> groups = new List<List<OrderQueueItem>>();
                    foreach (MergeEntry me in entries)
                    {
                        List<OrderQueueItem> g = new List<OrderQueueItem>();
                        if (!string.IsNullOrWhiteSpace(me.RangeText))
                        {
                            try
                            {
                                foreach (int p in ConversionEngine.ParsePageRanges(me.RangeText, me.TotalPages))
                                    g.Add(new OrderQueueItem { Entry = me, Page = p });
                            }
                            catch { }
                        }
                        if (g.Count > 0) groups.Add(g);
                    }
                    if (groups.Count < 2)
                    {
                        DarkUi.ShowMessage("Harmanlama için en az 2 farklı dosyadan seçim yapılmalıdır.", "Çevirgeç");
                        return;
                    }
                    List<OrderQueueItem> interleaved = new List<OrderQueueItem>();
                    int maxLen = 0;
                    foreach (List<OrderQueueItem> g in groups) if (g.Count > maxLen) maxLen = g.Count;
                    for (int r = 0; r < maxLen; r++)
                        foreach (List<OrderQueueItem> g in groups)
                            if (r < g.Count) interleaved.Add(g[r]);
                    working = interleaved;
                    refreshList(0);
                };

                btnCancel.Click += delegate { dlg.Close(); };
                btnApply.Click += delegate { applied = true; dlg.Close(); };
                btnMergeNow.Click += delegate { applied = true; mergeNow = true; dlg.Close(); };

                dlg.Controls.Add(body);
                dlg.Controls.Add(footer);
                EnableDoubleBufferTree(dlg);
                dlg.Shown += delegate { NativeMethods.ApplyDarkTitleBar(dlg.Handle); refreshList(0); };
                dlg.FormClosed += delegate { ClearThumb(pb); };
                dlg.ShowDialog(this);

                if (applied)
                {
                    if (kind == MergeTabKind.Pdf) { _pdfCustomOrder = working; UpdatePdfTotal(); }
                    else if (kind == MergeTabKind.Word) { _wordCustomOrder = working; UpdateWordTotal(); }
                    else { _pptxCustomOrder = working; UpdatePptxTotal(); }
                    if (mergeNow)
                    {
                        if (kind == MergeTabKind.Pdf) ExecutePdfMerge();
                        else if (kind == MergeTabKind.Word) ExecuteWordMerge();
                        else ExecutePptxMerge();
                    }
                }
            }
        }

        private static void SetThumbImage(PictureBox pb, Bitmap newBmp)
        {
            if (pb == null)
            {
                if (newBmp != null) newBmp.Dispose();
                return;
            }
            Image old = pb.Image;
            pb.Image = newBmp;
            if (old != null) old.Dispose();
        }

        private static void ClearThumb(PictureBox pb)
        {
            SetThumbImage(pb, null);
        }

        private void LoadSelectedPdfThumb()
        {
            if (_pdfList.SelectedIndices.Count != 1 || _chkPdfPages.SelectedIndex < 0)
            {
                ClearThumb(_pbPdfThumb);
                return;
            }
            try
            {
                MergeEntry me = _pdfEntries[_pdfList.SelectedIndices[0]];
                Bitmap bmp = ConversionEngine.RenderPdfSinglePageThumbnail(me.Path, _chkPdfPages.SelectedIndex, 900);
                SetThumbImage(_pbPdfThumb, bmp);
            }
            catch { ClearThumb(_pbPdfThumb); }
        }

        private void LoadSelectedPptxThumb()
        {
            if (_pptxList.SelectedIndices.Count != 1 || _chkPptxSlides.SelectedIndex < 0)
            {
                ClearThumb(_pbPptxThumb);
                return;
            }
            MergeEntry me = _pptxEntries[_pptxList.SelectedIndices[0]];
            string ext = (Path.GetExtension(me.Path) ?? "").ToLowerInvariant();
            if (AppTools.ImageExts.Contains(ext))
            {
                try { SetThumbImage(_pbPptxThumb, AppTools.LoadBitmapNoLock(me.Path)); }
                catch { ClearThumb(_pbPptxThumb); }
                return;
            }
            int idx = _chkPptxSlides.SelectedIndex + 1;
            if (!string.IsNullOrEmpty(me.PreviewCacheDir))
            {
                string png = Path.Combine(me.PreviewCacheDir, string.Format("slayt_{0:D4}.png", idx));
                if (File.Exists(png))
                {
                    try { SetThumbImage(_pbPptxThumb, AppTools.LoadBitmapNoLock(png)); return; } catch { }
                }
            }
            if (idx == 1)
            {
                SetThumbImage(_pbPptxThumb, ConversionEngine.ExtractPptxEmbeddedThumbnail(me.Path));
                return;
            }
            ClearThumb(_pbPptxThumb);
        }

        private void GeneratePptxPreviews()
        {
            if (_renderingPptx || _pptxList.SelectedIndices.Count != 1) return;
            MergeEntry me = _pptxEntries[_pptxList.SelectedIndices[0]];
            string meExt = (Path.GetExtension(me.Path) ?? "").ToLowerInvariant();
            if (AppTools.ImageExts.Contains(meExt))
            {
                _lblPptxInfo.ForeColor = _mutedColor;
                _lblPptxInfo.Text = "3) Görsel ön izlemesi zaten hazır!";
                LoadSelectedPptxThumb();
                return;
            }
            _renderingPptx = true;
            _btnPptxPreview.Enabled = false;
            _lblPptxInfo.ForeColor = _mutedColor;
            _lblPptxInfo.Text = "Slayt görselleri hazırlanıyor (PowerPoint)…";
            SetBusy(true);
            string outDir = Path.Combine(Path.GetTempPath(), "cevirgec_slayt_oniz_" + Guid.NewGuid().ToString("N"));
            try
            {
                if (!string.IsNullOrEmpty(me.PreviewCacheDir))
                {
                    try { if (Directory.Exists(me.PreviewCacheDir)) Directory.Delete(me.PreviewCacheDir, true); } catch { }
                    me.PreviewCacheDir = null;
                }
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = Application.ExecutablePath,
                    Arguments = string.Format("-pptx-oniz {0} {1} 800", AppTools.QuoteArg(me.Path), AppTools.QuoteArg(outDir)),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    StandardErrorEncoding = Encoding.UTF8
                };
                using (Process proc = Process.Start(psi))
                {
                    Task<string> errT = proc.StandardError.ReadToEndAsync();
                    DateTime deadline = DateTime.Now.AddSeconds(90);
                    while (!proc.HasExited)
                    {
                        if (DateTime.Now > deadline) { try { proc.Kill(); } catch { } throw new Exception("PowerPoint ön izleme zaman aşımına uğradı."); }
                        Application.DoEvents();
                        Thread.Sleep(100);
                    }
                    string err = "";
                    try { errT.Wait(1500); if (errT.IsCompleted) err = (errT.Result ?? "").Trim(); } catch { }
                    if (proc.ExitCode == 0 && Directory.Exists(outDir))
                    {
                        me.PreviewCacheDir = outDir;
                        _lblPptxInfo.Text = "3) Tüm slayt ön izlemeleri hazır!";
                        LoadSelectedPptxThumb();
                    }
                    else
                    {
                        try { if (Directory.Exists(outDir)) Directory.Delete(outDir, true); } catch { }
                        throw new Exception(string.IsNullOrEmpty(err) ? "Slayt görselleri oluşturulamadı." : err);
                    }
                }
            }
            catch (Exception ex)
            {
                _lblPptxInfo.ForeColor = Color.FromArgb(255, 130, 120);
                _lblPptxInfo.Text = "Ön izleme başarısız.";
                DarkUi.ShowMessage(ex.Message, "Çevirgeç");
            }
            finally
            {
                SetBusy(false);
                _btnPptxPreview.Enabled = true;
                _renderingPptx = false;
                NativeMethods.TrimWorkingSet();
            }
        }

        private void OpenLastOutput()
        {
            if (!string.IsNullOrEmpty(_lastOutput) && File.Exists(_lastOutput))
                AppTools.OpenExplorerSelect(_lastOutput);
        }

        private void ExecutePdfMerge()
        {
            if (_pdfEntries.Count == 0) { DarkUi.ShowMessage("Önce dosya ekleyin.", "Çevirgeç"); return; }
            if (string.IsNullOrEmpty(AppTools.Qpdf))
            {
                DarkUi.ShowMessage("Kayıpsız PDF birleştirme için qpdf bulunamadı.\nLütfen Çevirgeç'i resmi kurulum paketiyle (Cevirgec-Kurulum.exe) yeniden kurun.", "Çevirgeç");
                return;
            }
            // Geçersiz aralık varsa uyar
            if (_pdfCustomOrder == null)
            {
                foreach (MergeEntry me in _pdfEntries)
                {
                    try { if (!string.IsNullOrWhiteSpace(me.RangeText)) ConversionEngine.ParsePageRanges(me.RangeText, me.TotalPages); }
                    catch (Exception ex) { DarkUi.ShowMessage(me.DisplayName + ": " + ex.Message, "Çevirgeç"); return; }
                }
            }
            List<OrderQueueItem> q = GetEffectiveQueue(MergeTabKind.Pdf);
            if (q.Count == 0) { DarkUi.ShowMessage("En az bir sayfa seçin.", "Çevirgeç"); return; }

            List<ConversionEngine.OrderedMergeItem> exact = new List<ConversionEngine.OrderedMergeItem>();
            foreach (OrderQueueItem qi in q)
                exact.Add(new ConversionEngine.OrderedMergeItem { path = qi.Entry.Path, page = qi.Page });

            string defaultDir = !string.IsNullOrEmpty(_owner.OutputFolder) ? _owner.OutputFolder : Path.GetDirectoryName(_pdfEntries[0].OrigPath);
            string defBase = (_pdfEntries.Count == 1) ? Path.GetFileNameWithoutExtension(_pdfEntries[0].OrigPath) : "Birlesik";
            string suggested = Path.GetFileName(AppTools.UniquePath(defaultDir, defBase, "pdf", null));
            using (SaveFileDialog sfd = new SaveFileDialog { InitialDirectory = defaultDir, FileName = suggested, Filter = "PDF Dosyası|*.pdf" })
            {
                if (sfd.ShowDialog() != DialogResult.OK) return;
                _btnPdfMerge.Enabled = false;
                SetBusy(true);
                try
                {
                    ConversionEngine.MergePdfsByExactOrder(exact, sfd.FileName);
                    _lastOutput = sfd.FileName;
                    _btnPdfOpenOut.Enabled = true;
                    DarkUi.ShowMessage(string.Format("PDF hazır ({0} sayfa):\n{1}", exact.Count, sfd.FileName), "Çevirgeç");
                }
                catch (Exception ex) { DarkUi.ShowMessage(ex.Message, "Çevirgeç"); }
                finally
                {
                    SetBusy(false);
                    _btnPdfMerge.Enabled = true;
                    NativeMethods.TrimWorkingSet();
                }
            }
        }

        private void ExecutePptxMerge()
        {
            if (_pptxEntries.Count == 0) { DarkUi.ShowMessage("Önce PPTX sunumu ekleyin.", "Çevirgeç"); return; }
            if (_pptxCustomOrder == null)
            {
                foreach (MergeEntry me in _pptxEntries)
                {
                    try { if (!string.IsNullOrWhiteSpace(me.RangeText)) ConversionEngine.ParsePageRanges(me.RangeText, me.TotalPages); }
                    catch (Exception ex) { DarkUi.ShowMessage(me.DisplayName + ": " + ex.Message, "Çevirgeç"); return; }
                }
            }
            List<OrderQueueItem> q = GetEffectiveQueue(MergeTabKind.Pptx);
            if (q.Count == 0) { DarkUi.ShowMessage("En az bir slayt seçin.", "Çevirgeç"); return; }

            ConversionEngine.PptxExactRequest req = new ConversionEngine.PptxExactRequest();
            req.exactOrder = new List<ConversionEngine.OrderedMergeItem>();
            foreach (OrderQueueItem qi in q)
                req.exactOrder.Add(new ConversionEngine.OrderedMergeItem { path = qi.Entry.Path, page = qi.Page });

            string defaultDir = !string.IsNullOrEmpty(_owner.OutputFolder) ? _owner.OutputFolder : Path.GetDirectoryName(_pptxEntries[0].OrigPath);
            string defBase = (_pptxEntries.Count == 1) ? Path.GetFileNameWithoutExtension(_pptxEntries[0].OrigPath) : "Birlesik";
            string suggested = Path.GetFileName(AppTools.UniquePath(defaultDir, defBase, "pptx", null));
            using (SaveFileDialog sfd = new SaveFileDialog { InitialDirectory = defaultDir, FileName = suggested, Filter = "PowerPoint Sunumu|*.pptx" })
            {
                if (sfd.ShowDialog() != DialogResult.OK) return;
                RunOfficeMergeProcess("-birles-pptx", req, sfd.FileName, _btnPptxMerge, _btnPptxOpenOut, _lblPptxInfo,
                    string.Format("PPTX hazır ({0} slayt):", req.exactOrder.Count), "PowerPoint birleştirme çalışıyor…");
            }
        }

        private void ExecuteWordMerge()
        {
            if (_wordEntries.Count == 0) { DarkUi.ShowMessage("Önce Word belgesi ekleyin.", "Çevirgeç"); return; }
            if (_wordCustomOrder == null)
            {
                foreach (MergeEntry me in _wordEntries)
                {
                    try { if (!string.IsNullOrWhiteSpace(me.RangeText)) ConversionEngine.ParsePageRanges(me.RangeText, me.TotalPages); }
                    catch (Exception ex) { DarkUi.ShowMessage(me.DisplayName + ": " + ex.Message, "Çevirgeç"); return; }
                }
            }
            List<OrderQueueItem> q = GetEffectiveQueue(MergeTabKind.Word);
            if (q.Count == 0) { DarkUi.ShowMessage("En az bir sayfa seçin.", "Çevirgeç"); return; }

            bool exportPdf = (_cbWordOutFormat.SelectedIndex == 1);
            string ext = exportPdf ? "pdf" : "docx";
            string filter = exportPdf ? "PDF Dosyası|*.pdf" : "Word Belgesi|*.docx";

            ConversionEngine.WordMergeSpec spec = new ConversionEngine.WordMergeSpec
            {
                items = new List<ConversionEngine.WordMergeItem>(),
                exactOrder = new List<ConversionEngine.OrderedMergeItem>(),
                pageBreak = _chkWordPageBreak.Checked,
                exportPdf = exportPdf
            };
            foreach (OrderQueueItem qi in q)
                spec.exactOrder.Add(new ConversionEngine.OrderedMergeItem { path = qi.Entry.Path, page = qi.Page });
            foreach (MergeEntry me in _wordEntries)
                spec.items.Add(new ConversionEngine.WordMergeItem { path = me.Path, pageRanges = me.RangeText });

            string defaultDir = !string.IsNullOrEmpty(_owner.OutputFolder) ? _owner.OutputFolder : Path.GetDirectoryName(_wordEntries[0].OrigPath);
            string defBase = (_wordEntries.Count == 1) ? Path.GetFileNameWithoutExtension(_wordEntries[0].OrigPath) : "Birlesik";
            string suggested = Path.GetFileName(AppTools.UniquePath(defaultDir, defBase, ext, null));
            using (SaveFileDialog sfd = new SaveFileDialog { InitialDirectory = defaultDir, FileName = suggested, Filter = filter })
            {
                if (sfd.ShowDialog() != DialogResult.OK) return;
                RunOfficeMergeProcess("-birles-word", spec, sfd.FileName, _btnWordMerge, _btnWordOpenOut, _lblWordInfo,
                    string.Format("Word belgeleri birleştirildi ({0} sayfa):", spec.exactOrder.Count), "Word birleştirme çalışıyor…");
            }
        }

        private void RunOfficeMergeProcess(string workerFlag, object payload, string outPath, Button btnRun, Button btnOpen, Label lblInfo, string okPrefix, string busyText)
        {
            string specPath = Path.Combine(Path.GetTempPath(), "cevirgec_spec_" + Guid.NewGuid().ToString("N") + ".json");
            string tracePath = Path.Combine(Path.GetTempPath(), "cevirgec_iz_" + Guid.NewGuid().ToString("N"));
            btnRun.Enabled = false;
            lblInfo.ForeColor = _mutedColor;
            lblInfo.Text = busyText;
            SetBusy(true);
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                File.WriteAllText(specPath, ser.Serialize(payload), new UTF8Encoding(false));

                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = Application.ExecutablePath,
                    Arguments = string.Format("{0} {1} {2} {3}",
                        workerFlag, AppTools.QuoteArg(specPath), AppTools.QuoteArg(outPath), AppTools.QuoteArg(tracePath)),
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
                        if (DateTime.Now > deadline)
                        {
                            try { proc.Kill(); } catch { }
                            CleanupTrace(tracePath, true);
                            throw new Exception("Microsoft Office 2 dakikada yanıt vermedi. Word/PowerPoint'i bir kez elle açıp bekleyen pencereleri kapatın ve tekrar deneyin.");
                        }
                        Application.DoEvents();
                        Thread.Sleep(100);
                    }
                    string errMsg = "";
                    try { errT.Wait(1500); if (errT.IsCompleted) errMsg = (errT.Result ?? "").Trim(); } catch { }
                    CleanupTrace(tracePath, false);
                    if (proc.ExitCode == 0 && File.Exists(outPath))
                    {
                        _lastOutput = outPath;
                        btnOpen.Enabled = true;
                        lblInfo.Text = "Tamamlandı.";
                        DarkUi.ShowMessage(okPrefix + "\n" + outPath, "Çevirgeç");
                    }
                    else
                    {
                        throw new Exception(string.IsNullOrEmpty(errMsg) ? "Birleştirme başarısız oldu." : errMsg);
                    }
                }
            }
            catch (Exception ex)
            {
                lblInfo.ForeColor = Color.FromArgb(255, 130, 120);
                lblInfo.Text = "Hata oluştu";
                DarkUi.ShowMessage(ex.Message, "Çevirgeç");
            }
            finally
            {
                try { if (File.Exists(specPath)) File.Delete(specPath); } catch { }
                CleanupTrace(tracePath, false);
                SetBusy(false);
                btnRun.Enabled = true;
                NativeMethods.TrimWorkingSet();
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
                        for (int i = 1; i < lines.Length; i++)
                        {
                            int pid;
                            if (int.TryParse(lines[i], out pid)) oldPids.Add(pid);
                        }
                        foreach (Process p in Process.GetProcessesByName(lines[0]))
                        {
                            try
                            {
                                if (!oldPids.Contains(p.Id) && p.MainWindowHandle == IntPtr.Zero) p.Kill();
                            }
                            catch { }
                            p.Dispose();
                        }
                    }
                }
            }
            catch { }
            try { if (File.Exists(tracePath)) File.Delete(tracePath); } catch { }
            try { string d = tracePath + ".d"; if (Directory.Exists(d)) Directory.Delete(d, true); } catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ClearThumb(_pbPdfThumb);
                ClearThumb(_pbPptxThumb);
                ClearThumb(_pbWordThumb);
                CleanupAllCaches(_pdfEntries);
                CleanupAllCaches(_pptxEntries);
                CleanupAllCaches(_wordEntries);
            }
            base.Dispose(disposing);
        }
    }
}
