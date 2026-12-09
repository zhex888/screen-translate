using System;
using System.Drawing;
using System.Windows.Forms;

namespace ScreenTranslate
{
    public sealed class ResultForm : Form
    {
        private AppConfig _config;
        private OcrOutput _lastOcr;
        private Bitmap _lastImage;
        private string _mode = "translate";
        private bool _updatingUi;
        private bool _allowClose;

        private Label _lblStatus;
        private Button _btnPin;
        private Button _btnNewTrans;
        private Button _btnNewOcr;
        private Panel _previewPanel;
        private PictureBox _picThumb;
        private Label _lblImgInfo;
        private Button _btnCopyImg;

        private ComboBox _cmbSrc;
        private ComboBox _cmbDst;
        private CheckBox _chkMerge;
        private Button _btnTranslate;

        private SplitContainer _split;
        private Label _lblOcrCount;
        private Button _btnCopyOcr;
        private TextBox _txtOcr;

        private Label _lblDetected;
        private Button _btnCopyTrans;
        private TextBox _txtTrans;
        private Label _lblFooter;

        public event Action<string, string, string> RetranslateRequested;
        public event Action<string> NewCaptureRequested;
        public event Action SettingsRequested;

        public ResultForm(AppConfig config, Icon appIcon)
        {
            _config = config;
            Text = "截图翻译 · Google Translate";
            Icon = appIcon;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(490, 400);
            Size = new Size(580, 520);
            BackColor = Color.White;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            ShowInTaskbar = false;
            TopMost = config.AlwaysOnTop;
            KeyPreview = true;

            BuildUi();
            RefreshConfig(config);
        }

        public void AllowRealClose()
        {
            _allowClose = true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Hide();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Enter))
            {
                TriggerRetranslate();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible)
            {
                Win32.TrimMemory();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                Hide();
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.Enter)
            {
                TriggerRetranslate();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        private void BuildUi()
        {
            // ---- 1. 顶部操作工具栏 ----
            Panel topBar = new Panel();
            topBar.Dock = DockStyle.Top;
            topBar.Height = 44;
            topBar.BackColor = Color.FromArgb(248, 250, 252);
            topBar.Padding = new Padding(12, 7, 12, 7);

            _lblStatus = new Label();
            _lblStatus.AutoSize = true;
            _lblStatus.Text = "已就绪";
            _lblStatus.ForeColor = Color.FromArgb(37, 99, 235);
            _lblStatus.BackColor = Color.FromArgb(239, 246, 255);
            _lblStatus.Padding = new Padding(8, 4, 8, 4);
            _lblStatus.Location = new Point(12, 9);

            FlowLayoutPanel topBtns = new FlowLayoutPanel();
            topBtns.Dock = DockStyle.Right;
            topBtns.AutoSize = true;
            topBtns.WrapContents = false;
            topBtns.FlowDirection = FlowDirection.LeftToRight;

            _btnNewTrans = MakeButton("截图翻译", true);
            _btnNewTrans.Click += delegate { EmitCapture("translate"); };

            _btnNewOcr = MakeButton("提取文字", false);
            _btnNewOcr.Click += delegate { EmitCapture("ocr"); };

            _btnPin = MakeButton("置顶", false);
            _btnPin.Click += delegate { TogglePin(); };

            Button btnSettings = MakeButton("设置", false);
            btnSettings.Click += delegate
            {
                Action h = SettingsRequested;
                if (h != null) h();
            };

            topBtns.Controls.Add(_btnNewTrans);
            topBtns.Controls.Add(_btnNewOcr);
            topBtns.Controls.Add(_btnPin);
            topBtns.Controls.Add(btnSettings);

            topBar.Controls.Add(_lblStatus);
            topBar.Controls.Add(topBtns);

            Panel divider = new Panel();
            divider.Dock = DockStyle.Top;
            divider.Height = 1;
            divider.BackColor = Color.FromArgb(226, 232, 240);

            // ---- 2. 截图预览条 ----
            _previewPanel = new Panel();
            _previewPanel.Dock = DockStyle.Top;
            _previewPanel.Height = 64;
            _previewPanel.BackColor = Color.FromArgb(248, 250, 252);
            _previewPanel.Padding = new Padding(12, 6, 12, 6);
            _previewPanel.Visible = false;

            _picThumb = new PictureBox();
            _picThumb.Size = new Size(120, 50);
            _picThumb.Location = new Point(12, 7);
            _picThumb.SizeMode = PictureBoxSizeMode.Zoom;
            _picThumb.BackColor = Color.White;
            _picThumb.BorderStyle = BorderStyle.FixedSingle;

            _lblImgInfo = new Label();
            _lblImgInfo.AutoSize = true;
            _lblImgInfo.ForeColor = Color.FromArgb(100, 116, 139);
            _lblImgInfo.Location = new Point(142, 22);

            _btnCopyImg = MakeButton("复制截图", false);
            _btnCopyImg.Dock = DockStyle.Right;
            _btnCopyImg.Click += delegate { CopyScreenshot(); };

            _previewPanel.Controls.Add(_picThumb);
            _previewPanel.Controls.Add(_lblImgInfo);
            _previewPanel.Controls.Add(_btnCopyImg);

            // ---- 3. 语言切换栏 ----
            Panel langBar = new Panel();
            langBar.Dock = DockStyle.Top;
            langBar.Height = 42;
            langBar.Padding = new Padding(12, 7, 12, 5);

            FlowLayoutPanel langLeft = new FlowLayoutPanel();
            langLeft.Dock = DockStyle.Left;
            langLeft.AutoSize = true;
            langLeft.WrapContents = false;

            _cmbSrc = new ComboBox();
            _cmbSrc.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbSrc.Width = 104;
            _cmbSrc.Items.AddRange(GoogleTranslator.SourceLanguages);
            _cmbSrc.SelectedIndexChanged += delegate { OnLangChanged(); };

            Button btnSwap = MakeButton("⇄", false);
            btnSwap.Width = 34;
            btnSwap.Click += delegate { SwapLanguages(); };

            _cmbDst = new ComboBox();
            _cmbDst.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbDst.Width = 104;
            _cmbDst.Items.AddRange(GoogleTranslator.TargetLanguages);
            _cmbDst.SelectedIndexChanged += delegate { OnLangChanged(); };

            langLeft.Controls.Add(_cmbSrc);
            langLeft.Controls.Add(btnSwap);
            langLeft.Controls.Add(_cmbDst);

            FlowLayoutPanel langRight = new FlowLayoutPanel();
            langRight.Dock = DockStyle.Right;
            langRight.AutoSize = true;
            langRight.WrapContents = false;

            _chkMerge = new CheckBox();
            _chkMerge.Text = "合并换行";
            _chkMerge.AutoSize = true;
            _chkMerge.Padding = new Padding(0, 5, 6, 0);
            _chkMerge.CheckedChanged += delegate { OnMergeToggled(); };

            _btnTranslate = MakeButton("翻译", true);
            _btnTranslate.Click += delegate { TriggerRetranslate(); };

            langRight.Controls.Add(_chkMerge);
            langRight.Controls.Add(_btnTranslate);

            langBar.Controls.Add(langLeft);
            langBar.Controls.Add(langRight);

            // ---- 4. 底部快捷键提示 ----
            _lblFooter = new Label();
            _lblFooter.Dock = DockStyle.Bottom;
            _lblFooter.Height = 26;
            _lblFooter.TextAlign = ContentAlignment.MiddleLeft;
            _lblFooter.Padding = new Padding(12, 0, 12, 0);
            _lblFooter.ForeColor = Color.FromArgb(148, 163, 184);
            _lblFooter.Font = new Font("Microsoft YaHei UI", 8.5f);

            // ---- 5. 上下可调分割区（原文提取 + 谷歌翻译） ----
            _split = new SplitContainer();
            _split.Dock = DockStyle.Fill;
            _split.Orientation = Orientation.Horizontal;
            _split.SplitterWidth = 8;
            _split.Padding = new Padding(12, 2, 12, 4);
            _split.BackColor = Color.White;

            // 上半区：OCR 原文提取
            Panel ocrHead = new Panel();
            ocrHead.Dock = DockStyle.Top;
            ocrHead.Height = 32;

            Label lblOcrTitle = new Label();
            lblOcrTitle.Text = "提取的文字（可编辑，按 Ctrl+Enter 重译）";
            lblOcrTitle.AutoSize = true;
            lblOcrTitle.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            lblOcrTitle.ForeColor = Color.FromArgb(71, 85, 105);
            lblOcrTitle.Location = new Point(0, 7);

            _lblOcrCount = new Label();
            _lblOcrCount.AutoSize = true;
            _lblOcrCount.ForeColor = Color.FromArgb(148, 163, 184);
            _lblOcrCount.Location = new Point(268, 7);

            _btnCopyOcr = MakeButton("复制原文", false);
            _btnCopyOcr.Dock = DockStyle.Right;
            _btnCopyOcr.Click += delegate { CopyText(_txtOcr.Text, _btnCopyOcr, "复制原文"); };

            ocrHead.Controls.Add(lblOcrTitle);
            ocrHead.Controls.Add(_lblOcrCount);
            ocrHead.Controls.Add(_btnCopyOcr);

            _txtOcr = new TextBox();
            _txtOcr.Dock = DockStyle.Fill;
            _txtOcr.Multiline = true;
            _txtOcr.ScrollBars = ScrollBars.Vertical;
            _txtOcr.BackColor = Color.FromArgb(248, 250, 252);
            _txtOcr.BorderStyle = BorderStyle.FixedSingle;
            _txtOcr.Font = new Font("Microsoft YaHei UI", 10.5f);
            _txtOcr.TextChanged += delegate { UpdateCharCount(); };

            _split.Panel1.Controls.Add(_txtOcr);
            _split.Panel1.Controls.Add(ocrHead);

            // 下半区：谷歌翻译
            Panel transHead = new Panel();
            transHead.Dock = DockStyle.Top;
            transHead.Height = 32;

            Label lblTransTitle = new Label();
            lblTransTitle.Text = "谷歌翻译结果";
            lblTransTitle.AutoSize = true;
            lblTransTitle.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            lblTransTitle.ForeColor = Color.FromArgb(71, 85, 105);
            lblTransTitle.Location = new Point(0, 7);

            _lblDetected = new Label();
            _lblDetected.AutoSize = true;
            _lblDetected.ForeColor = Color.FromArgb(100, 116, 139);
            _lblDetected.Location = new Point(92, 7);

            _btnCopyTrans = MakeButton("复制译文", true);
            _btnCopyTrans.Dock = DockStyle.Right;
            _btnCopyTrans.Click += delegate { CopyText(_txtTrans.Text, _btnCopyTrans, "复制译文"); };

            transHead.Controls.Add(lblTransTitle);
            transHead.Controls.Add(_lblDetected);
            transHead.Controls.Add(_btnCopyTrans);

            _txtTrans = new TextBox();
            _txtTrans.Dock = DockStyle.Fill;
            _txtTrans.Multiline = true;
            _txtTrans.ReadOnly = true;
            _txtTrans.ScrollBars = ScrollBars.Vertical;
            _txtTrans.BackColor = Color.FromArgb(248, 250, 252);
            _txtTrans.BorderStyle = BorderStyle.FixedSingle;
            _txtTrans.Font = new Font("Microsoft YaHei UI", 10.5f);

            _split.Panel2.Controls.Add(_txtTrans);
            _split.Panel2.Controls.Add(transHead);

            // 按 WinForms Dock 倒序添加（Fill 在前，Top/Bottom 在后确保布局正确）
            Controls.Add(_split);
            Controls.Add(_lblFooter);
            Controls.Add(langBar);
            Controls.Add(_previewPanel);
            Controls.Add(divider);
            Controls.Add(topBar);

            Load += delegate
            {
                if (_split.Height > 120)
                {
                    _split.SplitterDistance = _split.Height / 2;
                }
            };
        }

        private static Button MakeButton(string text, bool primary)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.AutoSize = true;
            btn.MinimumSize = new Size(64, 28);
            btn.FlatStyle = FlatStyle.Flat;
            btn.Cursor = Cursors.Hand;
            btn.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);
            btn.Margin = new Padding(4, 0, 0, 0);
            if (primary)
            {
                btn.BackColor = Color.FromArgb(37, 99, 235);
                btn.ForeColor = Color.White;
                btn.FlatAppearance.BorderColor = Color.FromArgb(37, 99, 235);
                btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(29, 78, 216);
            }
            else
            {
                btn.BackColor = Color.FromArgb(241, 245, 249);
                btn.ForeColor = Color.FromArgb(30, 41, 59);
                btn.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
                btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(226, 232, 240);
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

        public void RefreshConfig(AppConfig config)
        {
            _config = config;
            _updatingUi = true;
            SelectLang(_cmbSrc, config.SourceLang);
            SelectLang(_cmbDst, config.TargetLang);
            _chkMerge.Checked = config.MergeLines;
            TopMost = config.AlwaysOnTop;
            UpdatePinButtonStyle();
            _lblFooter.Text = string.Format(
                "快捷键：截图翻译 {0} ｜ 提取文字 {1} ｜ ESC 隐藏到托盘",
                string.IsNullOrEmpty(config.HotkeyTranslate) ? "未设置" : config.HotkeyTranslate,
                string.IsNullOrEmpty(config.HotkeyOcr) ? "未设置" : config.HotkeyOcr);
            _updatingUi = false;
        }

        private void UpdatePinButtonStyle()
        {
            if (TopMost)
            {
                _btnPin.BackColor = Color.FromArgb(219, 234, 254);
                _btnPin.ForeColor = Color.FromArgb(29, 78, 216);
                _btnPin.FlatAppearance.BorderColor = Color.FromArgb(147, 197, 253);
                _btnPin.Text = "已置顶";
            }
            else
            {
                _btnPin.BackColor = Color.FromArgb(241, 245, 249);
                _btnPin.ForeColor = Color.FromArgb(30, 41, 59);
                _btnPin.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
                _btnPin.Text = "置顶";
            }
        }

        private void TogglePin()
        {
            _config.AlwaysOnTop = !_config.AlwaysOnTop;
            _config.Save(null);
            TopMost = _config.AlwaysOnTop;
            UpdatePinButtonStyle();
        }

        private void EmitCapture(string mode)
        {
            Action<string> h = NewCaptureRequested;
            if (h != null) h(mode);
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

        private void SwapLanguages()
        {
            string src = CurrentSourceLang;
            string dst = CurrentTargetLang;
            if (src == "auto")
            {
                string nextDst = dst == "zh-CN" ? "en" : "zh-CN";
                SelectLang(_cmbDst, nextDst);
                return;
            }
            _updatingUi = true;
            SelectLang(_cmbSrc, dst);
            SelectLang(_cmbDst, src);
            _updatingUi = false;
            TriggerRetranslate();
        }

        private void OnLangChanged()
        {
            if (_updatingUi) return;
            if (!string.IsNullOrWhiteSpace(_txtOcr.Text) && !_split.Panel2Collapsed)
            {
                TriggerRetranslate();
            }
        }

        private void OnMergeToggled()
        {
            if (_updatingUi) return;
            _config.MergeLines = _chkMerge.Checked;
            _config.Save(null);
            if (_lastOcr != null)
            {
                _txtOcr.Text = _chkMerge.Checked ? _lastOcr.MergedText : _lastOcr.RawText;
                if (_mode == "translate" && !string.IsNullOrWhiteSpace(_txtOcr.Text))
                {
                    TriggerRetranslate();
                }
            }
        }

        private void TriggerRetranslate()
        {
            string text = _txtOcr.Text != null ? _txtOcr.Text.Trim() : "";
            if (text.Length == 0) return;
            _mode = "translate";
            _split.Panel2Collapsed = false;
            SetStatus("正在谷歌翻译...", false);
            Action<string, string, string> h = RetranslateRequested;
            if (h != null) h(text, CurrentSourceLang, CurrentTargetLang);
        }

        private void UpdateCharCount()
        {
            int len = _txtOcr.Text != null ? _txtOcr.Text.Trim().Length : 0;
            _lblOcrCount.Text = len > 0 ? string.Format("({0} 字)", len) : "";
        }

        private void FlashButton(Button btn, string tempText, string origText)
        {
            btn.Text = tempText;
            Timer t = new Timer();
            t.Interval = 1200;
            t.Tick += delegate
            {
                t.Stop();
                t.Dispose();
                if (!IsDisposed) btn.Text = origText;
            };
            t.Start();
        }

        private void CopyText(string text, Button btn, string origLabel)
        {
            if (string.IsNullOrEmpty(text)) return;
            try
            {
                Clipboard.SetText(text);
                FlashButton(btn, "已复制 ✓", origLabel);
            }
            catch { }
        }

        private void CopyScreenshot()
        {
            if (_lastImage == null) return;
            try
            {
                Clipboard.SetImage(_lastImage);
                FlashButton(_btnCopyImg, "已复制 ✓", "复制截图");
            }
            catch { }
        }

        public void SetStatus(string text, bool isError)
        {
            _lblStatus.Text = text;
            if (isError)
            {
                _lblStatus.ForeColor = Color.FromArgb(220, 38, 38);
                _lblStatus.BackColor = Color.FromArgb(254, 242, 242);
            }
            else
            {
                _lblStatus.ForeColor = Color.FromArgb(37, 99, 235);
                _lblStatus.BackColor = Color.FromArgb(239, 246, 255);
            }
        }

        public void ShowLoading(Bitmap image, string mode, Point? anchor)
        {
            _mode = mode;
            _lastOcr = null;

            if (_lastImage != null)
            {
                _lastImage.Dispose();
                _lastImage = null;
            }
            if (_picThumb.Image != null)
            {
                _picThumb.Image.Dispose();
                _picThumb.Image = null;
            }

            if (image != null)
            {
                _lastImage = (Bitmap)image.Clone();
                _picThumb.Image = (Bitmap)image.Clone();
                _lblImgInfo.Text = string.Format("截图尺寸：{0} × {1} px", image.Width, image.Height);
                _previewPanel.Visible = true;
            }
            else
            {
                _previewPanel.Visible = false;
            }

            _txtOcr.Clear();
            _txtTrans.Clear();
            _lblDetected.Text = "";

            if (mode == "ocr")
            {
                Text = "截图文字提取 · OCR";
                _split.Panel2Collapsed = true;
                SetStatus("正在识别文字...", false);
            }
            else
            {
                Text = "截图翻译 · Google Translate";
                _split.Panel2Collapsed = false;
                SetStatus("正在识别文字...", false);
            }

            if (anchor.HasValue)
            {
                PositionNear(anchor.Value);
            }

            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        private void PositionNear(Point anchor)
        {
            Rectangle area = Screen.FromPoint(anchor).WorkingArea;
            int x = anchor.X + 16;
            int y = anchor.Y - Height / 2;
            if (x + Width > area.Right - 8) x = anchor.X - Width - 16;
            if (x < area.Left + 8) x = area.Left + 8;
            if (x + Width > area.Right - 8) x = area.Right - Width - 8;
            if (y < area.Top + 8) y = area.Top + 8;
            if (y + Height > area.Bottom - 8) y = area.Bottom - Height - 8;
            Location = new Point(x, y);
        }

        public void SetOcrResult(OcrOutput ocr)
        {
            _lastOcr = ocr;
            string text = _chkMerge.Checked ? ocr.MergedText : ocr.RawText;
            _txtOcr.Text = text;

            if (string.IsNullOrWhiteSpace(text))
            {
                SetStatus("未识别到文字", true);
                _txtTrans.Text = "未在截图区域检测到可识别文字，请尝试放大选区重新截图。";
                return;
            }

            if (_mode == "ocr")
            {
                SetStatus("文字提取完成", false);
                if (_config.AutoCopyOcr)
                {
                    try
                    {
                        Clipboard.SetText(text);
                        FlashButton(_btnCopyOcr, "已自动复制 ✓", "复制原文");
                    }
                    catch { }
                }
            }
            else
            {
                SetStatus("文字已提取，谷歌翻译中...", false);
            }
        }

        public void SetTranslationResult(TranslationOutput tr)
        {
            _split.Panel2Collapsed = false;
            _txtTrans.Text = tr.TranslatedText;
            _lblDetected.Text = string.Format(
                "({0} → {1})",
                GoogleTranslator.GetLanguageName(tr.DetectedLang),
                GoogleTranslator.GetLanguageName(tr.TargetLang));
            SetStatus("翻译完成", false);

            if (_config.AutoCopyTranslation && !string.IsNullOrWhiteSpace(tr.TranslatedText))
            {
                try
                {
                    Clipboard.SetText(tr.TranslatedText);
                    FlashButton(_btnCopyTrans, "已自动复制 ✓", "复制译文");
                }
                catch { }
            }
        }

        public void SetError(string stage, string message)
        {
            SetStatus(stage + "失败", true);
            if (stage == "翻译")
            {
                _split.Panel2Collapsed = false;
                _txtTrans.Text = "谷歌翻译请求失败：\r\n" + message + "\r\n\r\n提示：如处于受限网络环境，可在「设置」中填写 HTTP 代理地址。";
            }
            else
            {
                _txtOcr.Text = "文字识别失败：\r\n" + message;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_lastImage != null) _lastImage.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
