using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ScreenTranslate
{
    public sealed class OverlayTranslateForm : Form
    {
        private static readonly Color TransparentMask = Color.FromArgb(255, 254, 1, 253);

        private readonly AppConfig _config;
        private Bitmap _originalBmp;
        private Bitmap _translatedBmp;
        private OcrOutput _lastOcr;
        private OverlayTranslationBundle _lastBundle;
        private bool _showingOriginal;
        private bool _isLoading;
        private string _statusText = "正在识别并翻译...";
        private bool _updatingLang;

        private bool _dragging;
        private Point _dragStartMouse;
        private Point _dragStartForm;

        private Panel _imageHost;
        private PictureBox _pic;
        private Panel _toolbar;
        private FlowLayoutPanel _toolbarFlow;
        private ComboBox _cmbSrc;
        private ComboBox _cmbDst;
        private Button _btnCompare;
        private Button _btnExtract;
        private Button _btnCopyText;
        private Button _btnCopyImg;
        private Button _btnRecapture;
        private Button _btnClose;

        public event Action<string, string> LanguageChanged;
        public event Action<Bitmap, OcrOutput, OverlayTranslationBundle> ExtractTextRequested;
        public event Action RecaptureRequested;

        public OverlayTranslateForm(AppConfig config, Icon appIcon)
        {
            _config = config;
            Icon = appIcon;
            Text = "原图翻译";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            BackColor = TransparentMask;
            TransparencyKey = TransparentMask;
            Font = new Font("Microsoft YaHei UI", 9f);

            BuildUi();
        }

        private void BuildUi()
        {
            // ---- 1. 原图 / 译图展示区（带清晰描边） ----
            _imageHost = new Panel();
            _imageHost.Padding = new Padding(2);
            _imageHost.BackColor = Color.FromArgb(59, 130, 246);

            _pic = new PictureBox();
            _pic.Dock = DockStyle.Fill;
            _pic.SizeMode = PictureBoxSizeMode.Normal;
            _pic.BackColor = Color.White;
            _pic.Cursor = Cursors.SizeAll;
            _pic.Paint += OnPicPaint;
            _pic.MouseDown += OnImageMouseDown;
            _pic.MouseMove += OnImageMouseMove;
            _pic.MouseUp += OnImageMouseUp;

            _imageHost.Controls.Add(_pic);

            // ---- 2. 底部深色悬浮工具栏（类有道风格） ----
            _toolbar = new Panel();
            _toolbar.Height = 40;
            _toolbar.BackColor = Color.FromArgb(32, 36, 44);
            _toolbar.Padding = new Padding(8, 5, 8, 5);
            _toolbar.MouseDown += OnImageMouseDown;
            _toolbar.MouseMove += OnImageMouseMove;
            _toolbar.MouseUp += OnImageMouseUp;

            FlowLayoutPanel flow = new FlowLayoutPanel();
            flow.Dock = DockStyle.Fill;
            flow.WrapContents = false;
            flow.FlowDirection = FlowDirection.LeftToRight;
            flow.BackColor = Color.Transparent;
            flow.Margin = new Padding(0);
            flow.Padding = new Padding(0);

            _cmbSrc = MakeDarkCombo(86);
            _cmbSrc.Items.AddRange(GoogleTranslator.SourceLanguages);
            _cmbSrc.SelectedIndexChanged += delegate { OnLangComboChanged(); };

            Label lblArrow = new Label();
            lblArrow.Text = "⇄";
            lblArrow.ForeColor = Color.FromArgb(148, 163, 184);
            lblArrow.AutoSize = true;
            lblArrow.Padding = new Padding(2, 6, 2, 0);
            lblArrow.Cursor = Cursors.Hand;
            lblArrow.Click += delegate { SwapLanguages(); };

            _cmbDst = MakeDarkCombo(86);
            _cmbDst.Items.AddRange(GoogleTranslator.TargetLanguages);
            _cmbDst.SelectedIndexChanged += delegate { OnLangComboChanged(); };

            Panel sep1 = MakeSep();

            _btnCompare = MakeDarkButton("对照", false);
            _btnCompare.Click += delegate { ToggleCompare(); };

            _btnExtract = MakeDarkButton("提取文本", true);
            _btnExtract.Click += delegate
            {
                Action<Bitmap, OcrOutput, OverlayTranslationBundle> h = ExtractTextRequested;
                if (h != null && _originalBmp != null)
                {
                    h((Bitmap)_originalBmp.Clone(), _lastOcr, _lastBundle);
                }
            };

            _btnCopyText = MakeDarkButton("复制译文", false);
            _btnCopyText.Click += delegate { CopyTranslatedText(); };

            _btnCopyImg = MakeDarkButton("复制图片", false);
            _btnCopyImg.Click += delegate { CopyTranslatedImage(); };

            _btnRecapture = MakeDarkButton("重截", false);
            _btnRecapture.Click += delegate
            {
                Hide();
                Action h = RecaptureRequested;
                if (h != null) h();
            };

            _btnClose = MakeDarkButton("✕", false);
            _btnClose.MinimumSize = new Size(30, 28);
            _btnClose.FlatAppearance.MouseOverBackColor = Color.FromArgb(220, 38, 38);
            _btnClose.Click += delegate { Hide(); };

            flow.Controls.Add(_cmbSrc);
            flow.Controls.Add(lblArrow);
            flow.Controls.Add(_cmbDst);
            flow.Controls.Add(sep1);
            flow.Controls.Add(_btnCompare);
            flow.Controls.Add(_btnExtract);
            flow.Controls.Add(_btnCopyText);
            flow.Controls.Add(_btnCopyImg);
            flow.Controls.Add(_btnRecapture);
            flow.Controls.Add(_btnClose);

            _toolbarFlow = flow;
            _toolbar.Controls.Add(flow);
            _toolbar.Width = ComputeToolbarWidth();

            Controls.Add(_imageHost);
            Controls.Add(_toolbar);

            SelectLang(_cmbSrc, _config.SourceLang);
            SelectLang(_cmbDst, _config.TargetLang);
        }

        private int ComputeToolbarWidth()
        {
            if (_toolbarFlow == null) return 660;
            _toolbarFlow.PerformLayout();
            int total = _toolbar.Padding.Horizontal + 12;
            for (int i = 0; i < _toolbarFlow.Controls.Count; i++)
            {
                Control c = _toolbarFlow.Controls[i];
                Size pref = c.AutoSize ? c.GetPreferredSize(Size.Empty) : c.Size;
                int w = Math.Max(pref.Width, c.MinimumSize.Width);
                total += w + c.Margin.Horizontal;
            }
            return Math.Max(580, total);
        }

        private static ComboBox MakeDarkCombo(int width)
        {
            ComboBox cmb = new ComboBox();
            cmb.DropDownStyle = ComboBoxStyle.DropDownList;
            cmb.FlatStyle = FlatStyle.Flat;
            cmb.BackColor = Color.FromArgb(46, 52, 64);
            cmb.ForeColor = Color.White;
            cmb.Width = width;
            cmb.Margin = new Padding(0, 2, 0, 0);
            cmb.Font = new Font("Microsoft YaHei UI", 8.5f);
            return cmb;
        }

        private static Panel MakeSep()
        {
            Panel p = new Panel();
            p.Width = 1;
            p.Height = 18;
            p.BackColor = Color.FromArgb(71, 85, 105);
            p.Margin = new Padding(6, 5, 6, 0);
            return p;
        }

        private static Button MakeDarkButton(string text, bool accent)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.AutoSize = true;
            btn.MinimumSize = new Size(46, 28);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.Cursor = Cursors.Hand;
            btn.Font = new Font("Microsoft YaHei UI", 8.5f, accent ? FontStyle.Bold : FontStyle.Regular);
            btn.Margin = new Padding(3, 0, 0, 0);
            if (accent)
            {
                btn.BackColor = Color.FromArgb(37, 99, 235);
                btn.ForeColor = Color.White;
                btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(29, 78, 216);
            }
            else
            {
                btn.BackColor = Color.FromArgb(46, 52, 64);
                btn.ForeColor = Color.FromArgb(241, 245, 249);
                btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(71, 85, 105);
            }
            return btn;
        }

        private static void SelectLang(ComboBox cmb, string code)
        {
            for (int i = 0; i < cmb.Items.Count; i++)
            {
                LanguageItem item = cmb.Items[i] as LanguageItem;
                if (item != null && string.Equals(item.Code, code, StringComparison.OrdinalIgnoreCase))
                {
                    cmb.SelectedIndex = i;
                    return;
                }
            }
            if (cmb.Items.Count > 0) cmb.SelectedIndex = 0;
        }

        public string CurrentSourceLang
        {
            get
            {
                LanguageItem item = _cmbSrc.SelectedItem as LanguageItem;
                return item != null ? item.Code : "auto";
            }
        }

        public string CurrentTargetLang
        {
            get
            {
                LanguageItem item = _cmbDst.SelectedItem as LanguageItem;
                return item != null ? item.Code : "zh-CN";
            }
        }

        public void RefreshDefaults(AppConfig cfg)
        {
            _updatingLang = true;
            SelectLang(_cmbSrc, cfg.SourceLang);
            SelectLang(_cmbDst, cfg.TargetLang);
            _updatingLang = false;
        }

        public void ShowLoading(Bitmap capturedImage, Rectangle screenRect)
        {
            ClearImages();
            _originalBmp = (Bitmap)capturedImage.Clone();
            _lastOcr = null;
            _lastBundle = null;
            _showingOriginal = false;
            _isLoading = true;
            _statusText = "正在识别并翻译...";
            UpdateCompareStyle();

            _pic.Image = _originalBmp;

            int imgW = _originalBmp.Width;
            int imgH = _originalBmp.Height;
            _toolbar.Width = ComputeToolbarWidth();
            int toolbarW = _toolbar.Width;
            int gap = 8;

            int totalW = Math.Max(imgW + 4, toolbarW);
            int totalH = imgH + 4 + gap + _toolbar.Height;

            Size = new Size(totalW, totalH);
            _imageHost.Bounds = new Rectangle(0, 0, imgW + 4, imgH + 4);
            _toolbar.Location = new Point(0, imgH + 4 + gap);

            // 尽量贴合原截图精确位置（屏幕边缘不足时智能微调，确保工具栏完整可见）
            Rectangle work = Screen.FromRectangle(screenRect).WorkingArea;
            int targetX = screenRect.X - 2;
            int targetY = screenRect.Y - 2;
            if (targetX + totalW > work.Right - 4) targetX = work.Right - totalW - 4;
            if (targetX < work.Left + 4) targetX = work.Left + 4;
            if (targetY + totalH > work.Bottom - 4) targetY = work.Bottom - totalH - 4;
            if (targetY < work.Top + 4) targetY = work.Top + 4;

            Location = new Point(targetX, targetY);

            if (!Visible) Show();
            Activate();
            BringToFront();
            _pic.Invalidate();
        }

        public void SetOcrOnly(OcrOutput ocr)
        {
            _lastOcr = ocr;
            if (ocr == null || ocr.Lines == null || ocr.Lines.Count == 0)
            {
                _isLoading = false;
                _statusText = "未检测到文字";
                _pic.Invalidate();
            }
            else
            {
                _statusText = "文字已识别，谷歌翻译中...";
                _pic.Invalidate();
            }
        }

        public void SetTranslatedResult(OcrOutput ocr, OverlayTranslationBundle bundle)
        {
            _lastOcr = ocr;
            if (_translatedBmp != null)
            {
                _translatedBmp.Dispose();
                _translatedBmp = null;
            }
            _lastBundle = bundle;
            _translatedBmp = bundle.RenderedImage;
            _isLoading = false;
            _showingOriginal = false;
            UpdateCompareStyle();

            if (_translatedBmp != null)
            {
                _pic.Image = _translatedBmp;
            }
            _pic.Invalidate();

            if (_config.AutoCopyTranslation && !string.IsNullOrWhiteSpace(bundle.FullTranslatedText))
            {
                try
                {
                    Clipboard.SetText(bundle.FullTranslatedText);
                    FlashButton(_btnCopyText, "已复制 ✓", "复制译文");
                }
                catch { }
            }
        }

        public void SetError(string message)
        {
            _isLoading = false;
            _statusText = "失败：" + message;
            _pic.Invalidate();
        }

        private void ToggleCompare()
        {
            if (_translatedBmp == null || _originalBmp == null) return;
            _showingOriginal = !_showingOriginal;
            _pic.Image = _showingOriginal ? _originalBmp : _translatedBmp;
            UpdateCompareStyle();
            _pic.Invalidate();
        }

        private void UpdateCompareStyle()
        {
            if (_showingOriginal)
            {
                _btnCompare.BackColor = Color.FromArgb(37, 99, 235);
                _btnCompare.Text = "看译图";
            }
            else
            {
                _btnCompare.BackColor = Color.FromArgb(46, 52, 64);
                _btnCompare.Text = "对照原图";
            }
        }

        private void SwapLanguages()
        {
            string src = CurrentSourceLang;
            string dst = CurrentTargetLang;
            if (src == "auto")
            {
                SelectLang(_cmbDst, dst == "zh-CN" ? "en" : "zh-CN");
                return;
            }
            _updatingLang = true;
            SelectLang(_cmbSrc, dst);
            SelectLang(_cmbDst, src);
            _updatingLang = false;
            OnLangComboChanged();
        }

        private void OnLangComboChanged()
        {
            if (_updatingLang || _originalBmp == null || _lastOcr == null) return;
            _isLoading = true;
            _statusText = "正在重新翻译...";
            _pic.Invalidate();
            Action<string, string> h = LanguageChanged;
            if (h != null) h(CurrentSourceLang, CurrentTargetLang);
        }

        private void FlashButton(Button btn, string temp, string orig)
        {
            btn.Text = temp;
            Timer t = new Timer();
            t.Interval = 1200;
            t.Tick += delegate
            {
                t.Stop();
                t.Dispose();
                if (!IsDisposed) btn.Text = orig;
            };
            t.Start();
        }

        private void CopyTranslatedText()
        {
            if (_lastBundle == null || string.IsNullOrWhiteSpace(_lastBundle.FullTranslatedText)) return;
            try
            {
                Clipboard.SetText(_lastBundle.FullTranslatedText);
                FlashButton(_btnCopyText, "已复制 ✓", "复制译文");
            }
            catch { }
        }

        private void CopyTranslatedImage()
        {
            Bitmap img = _showingOriginal ? _originalBmp : (_translatedBmp ?? _originalBmp);
            if (img == null) return;
            try
            {
                Clipboard.SetImage(img);
                FlashButton(_btnCopyImg, "已复制 ✓", "复制图片");
            }
            catch { }
        }

        private void OnPicPaint(object sender, PaintEventArgs e)
        {
            if (!_isLoading && (_lastBundle != null || _lastOcr == null)) return;
            if (string.IsNullOrEmpty(_statusText)) return;

            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Font font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold))
            {
                SizeF sz = g.MeasureString(_statusText, font);
                int w = Math.Min(_pic.Width - 16, (int)Math.Ceiling(sz.Width) + 26);
                int h = 30;
                int x = Math.Max(8, (_pic.Width - w) / 2);
                int y = Math.Max(8, (_pic.Height - h) / 2);
                Rectangle pill = new Rectangle(x, y, Math.Max(80, w), h);

                using (SolidBrush bg = new SolidBrush(Color.FromArgb(220, 15, 23, 42)))
                using (SolidBrush fg = new SolidBrush(Color.White))
                {
                    g.FillRectangle(bg, pill);
                    StringFormat sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    g.DrawString(_statusText, font, fg, pill, sf);
                }
            }
        }

        private void OnImageMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                Hide();
                return;
            }
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _dragStartMouse = Cursor.Position;
                _dragStartForm = Location;
            }
        }

        private void OnImageMouseMove(object sender, MouseEventArgs e)
        {
            if (_dragging && (Control.MouseButtons & MouseButtons.Left) == MouseButtons.Left)
            {
                Point cur = Cursor.Position;
                Location = new Point(
                    _dragStartForm.X + (cur.X - _dragStartMouse.X),
                    _dragStartForm.Y + (cur.Y - _dragStartMouse.Y));
            }
        }

        private void OnImageMouseUp(object sender, MouseEventArgs e)
        {
            _dragging = false;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Hide();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                Hide();
                e.Handled = true;
            }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible)
            {
                Win32.TrimMemory();
            }
        }

        private void ClearImages()
        {
            _pic.Image = null;
            if (_originalBmp != null)
            {
                _originalBmp.Dispose();
                _originalBmp = null;
            }
            if (_translatedBmp != null)
            {
                _translatedBmp.Dispose();
                _translatedBmp = null;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ClearImages();
            }
            base.Dispose(disposing);
        }
    }
}
