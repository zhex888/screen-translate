using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace ScreenTranslate
{
    public sealed class TrayAppContext : ApplicationContext
    {
        private readonly AppConfig _config;
        private readonly Icon _appIcon;
        private readonly NotifyIcon _tray;
        private readonly ToolStripMenuItem _miTranslate;
        private readonly ToolStripMenuItem _miOcr;
        private readonly ResultForm _resultForm;
        private readonly OverlayTranslateForm _overlayForm;
        private readonly GlobalHotkeyHost _hotkeys;
        private GoogleTranslator _translator;
        private CaptureOverlay _activeOverlay;
        private Bitmap _currentOverlayImage;
        private OcrOutput _currentOverlayOcr;
        private int _jobId;

        public TrayAppContext(bool silent)
        {
            _config = AppConfig.Load(null);
            _appIcon = CreateAppIcon();
            _translator = new GoogleTranslator(_config.Proxy);

            _resultForm = new ResultForm(_config, _appIcon);
            _resultForm.NewCaptureRequested += StartCapture;
            _resultForm.RetranslateRequested += OnRetranslateRequested;
            _resultForm.SettingsRequested += OpenSettings;

            _overlayForm = new OverlayTranslateForm(_config, _appIcon);
            _overlayForm.LanguageChanged += OnOverlayLanguageChanged;
            _overlayForm.ExtractTextRequested += OnOverlayExtractText;
            _overlayForm.RecaptureRequested += delegate { StartCapture("translate"); };

            _miTranslate = new ToolStripMenuItem();
            _miTranslate.Click += delegate { StartCapture("translate"); };

            _miOcr = new ToolStripMenuItem();
            _miOcr.Click += delegate { StartCapture("ocr"); };

            ToolStripMenuItem miClip = new ToolStripMenuItem("识别剪贴板图片并翻译");
            miClip.Click += delegate { TranslateClipboardImage(); };

            ToolStripMenuItem miShow = new ToolStripMenuItem("打开主窗口");
            miShow.Click += delegate { ShowResultWindow(); };

            ToolStripMenuItem miSettings = new ToolStripMenuItem("设置...");
            miSettings.Click += delegate { OpenSettings(); };

            ToolStripMenuItem miQuit = new ToolStripMenuItem("退出");
            miQuit.Click += delegate { QuitApp(); };

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(_miTranslate);
            menu.Items.Add(_miOcr);
            menu.Items.Add(miClip);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miShow);
            menu.Items.Add(miSettings);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miQuit);

            _tray = new NotifyIcon();
            _tray.Icon = _appIcon;
            _tray.ContextMenuStrip = menu;
            _tray.Visible = true;
            _tray.DoubleClick += delegate { StartCapture("translate"); };

            _hotkeys = new GlobalHotkeyHost();
            _hotkeys.HotkeyPressed += OnHotkeyPressed;

            RegisterHotkeys(true);

            if (!silent)
            {
                ShowResultWindow();
            }
            else
            {
                Win32.TrimMemory();
            }
        }

        public static Icon CreateAppIcon()
        {
            const int size = 32;
            using (Bitmap bmp = new Bitmap(size, size))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                Rectangle rect = new Rectangle(1, 1, size - 2, size - 2);
                using (GraphicsPath path = new GraphicsPath())
                {
                    int d = 14;
                    path.AddArc(rect.X, rect.Y, d, d, 180, 90);
                    path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
                    path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
                    path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
                    path.CloseFigure();

                    using (LinearGradientBrush brush = new LinearGradientBrush(
                        rect, Color.FromArgb(37, 99, 235), Color.FromArgb(79, 70, 229), 45f))
                    {
                        g.FillPath(brush, path);
                    }
                }

                using (Pen p = new Pen(Color.FromArgb(200, 255, 255, 255), 2f))
                {
                    g.DrawLine(p, 6, 6, 11, 6);
                    g.DrawLine(p, 6, 6, 6, 11);
                    g.DrawLine(p, 26, 26, 21, 26);
                    g.DrawLine(p, 26, 26, 26, 21);
                }

                using (Font f = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush white = new SolidBrush(Color.White))
                {
                    StringFormat sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString("译", f, white, new RectangleF(0, 1, size, size), sf);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    return (Icon)Icon.FromHandle(hIcon).Clone();
                }
                finally
                {
                    Win32.DestroyIcon(hIcon);
                }
            }
        }

        private void RefreshTrayLabels()
        {
            string hkT = string.IsNullOrEmpty(_config.HotkeyTranslate) ? "未设置" : _config.HotkeyTranslate;
            string hkO = string.IsNullOrEmpty(_config.HotkeyOcr) ? "未设置" : _config.HotkeyOcr;
            _miTranslate.Text = string.Format("截图翻译 ({0})", hkT);
            _miOcr.Text = string.Format("截图提取文字 ({0})", hkO);

            string tip = string.Format("截图翻译 (Google)\n翻译: {0} | 提取: {1}", hkT, hkO);
            _tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }

        private void RegisterHotkeys(bool notifyStartup)
        {
            List<string> errors = new List<string>();
            string err;
            if (!_hotkeys.Register("translate", _config.HotkeyTranslate, out err))
            {
                errors.Add(err);
            }
            if (!_hotkeys.Register("ocr", _config.HotkeyOcr, out err))
            {
                errors.Add(err);
            }
            RefreshTrayLabels();

            if (errors.Count > 0)
            {
                _tray.ShowBalloonTip(
                    4000,
                    "快捷键冲突提示",
                    string.Join("\n", errors) + "\n可在右键「设置」中修改快捷键。",
                    ToolTipIcon.Warning);
            }
            else if (notifyStartup)
            {
                _tray.ShowBalloonTip(
                    2500,
                    "截图翻译已启动",
                    string.Format("按 {0} 截图翻译并提取文字\n按 {1} 仅提取文字", _config.HotkeyTranslate, _config.HotkeyOcr),
                    ToolTipIcon.Info);
            }
        }

        private void OnHotkeyPressed(string name)
        {
            if (name == "translate" || name == "ocr")
            {
                StartCapture(name);
            }
        }

        private void StartCapture(string mode)
        {
            if (_activeOverlay != null && !_activeOverlay.IsDisposed)
            {
                return;
            }

            bool wasVisible = _resultForm.Visible || _overlayForm.Visible;
            if (_resultForm.Visible) _resultForm.Hide();
            if (_overlayForm.Visible) _overlayForm.Hide();

            // 等待窗口完全隐藏再截屏，避免把自身结果窗口截进去
            System.Windows.Forms.Timer delay = new System.Windows.Forms.Timer();
            delay.Interval = wasVisible ? 120 : 20;
            delay.Tick += delegate
            {
                delay.Stop();
                delay.Dispose();
                LaunchOverlay(mode);
            };
            delay.Start();
        }

        private void LaunchOverlay(string mode)
        {
            if (_activeOverlay != null && !_activeOverlay.IsDisposed) return;

            CaptureOverlay overlay = new CaptureOverlay(mode, _config.InstantMode);
            _activeOverlay = overlay;
            overlay.FormClosed += delegate
            {
                if (_activeOverlay == overlay) _activeOverlay = null;
                overlay.Dispose();
                GC.Collect();
            };
            overlay.Captured += delegate(object sender, CaptureResultEventArgs e)
            {
                HandleCapturedImage(e.Image, e.Action, e.AnchorScreenPoint, e.SelectionScreenRect);
            };
            overlay.Show();
        }

        private void TranslateClipboardImage()
        {
            try
            {
                if (!Clipboard.ContainsImage())
                {
                    _tray.ShowBalloonTip(2000, "剪贴板中没有图片", "请先截图或复制图片到剪贴板。", ToolTipIcon.Info);
                    return;
                }
                Image img = Clipboard.GetImage();
                if (img == null) return;
                Bitmap bmp = new Bitmap(img);
                img.Dispose();
                Rectangle screen = Screen.PrimaryScreen.WorkingArea;
                Rectangle centerRect = new Rectangle(
                    screen.Left + Math.Max(20, (screen.Width - bmp.Width) / 2),
                    screen.Top + Math.Max(20, (screen.Height - bmp.Height) / 2),
                    bmp.Width,
                    bmp.Height);
                HandleCapturedImage(bmp, "translate", null, centerRect);
            }
            catch (Exception ex)
            {
                MessageBox.Show("读取剪贴板图片失败：" + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private async void HandleCapturedImage(Bitmap image, string mode, Point? anchor, Rectangle? selectionRect)
        {
            int currentJob = Interlocked.Increment(ref _jobId);

            // 1. 翻译模式且开启「原图覆盖翻译」（类有道效果）
            if (mode == "translate" && _config.OverlayTranslateMode && selectionRect.HasValue)
            {
                if (_currentOverlayImage != null)
                {
                    _currentOverlayImage.Dispose();
                    _currentOverlayImage = null;
                }
                _currentOverlayImage = (Bitmap)image.Clone();
                _currentOverlayOcr = null;

                _overlayForm.ShowLoading(image, selectionRect.Value);
                string srcLang = _overlayForm.CurrentSourceLang;
                string dstLang = _overlayForm.CurrentTargetLang;

                try
                {
                    OcrOutput ocr;
                    using (image)
                    {
                        ocr = await OcrService.RecognizeAsync(image, _config.OcrEngine);
                    }
                    if (currentJob != _jobId) return;

                    _currentOverlayOcr = ocr;
                    _overlayForm.SetOcrOnly(ocr);
                    if (ocr == null || ocr.Lines == null || ocr.Lines.Count == 0) return;

                    OverlayTranslationBundle bundle = await ImageTranslatorRenderer.BuildTranslatedOverlayAsync(
                        _currentOverlayImage,
                        ocr,
                        _translator,
                        srcLang,
                        dstLang,
                        _config.AutoSwapSameLang,
                        _config.FallbackTargetLang);

                    if (currentJob != _jobId)
                    {
                        if (bundle.RenderedImage != null) bundle.RenderedImage.Dispose();
                        return;
                    }
                    _overlayForm.SetTranslatedResult(ocr, bundle);
                }
                catch (Exception ex)
                {
                    if (currentJob != _jobId) return;
                    _overlayForm.SetError(ex.Message);
                }
                return;
            }

            // 2. 纯文字提取模式（Alt+W）或经典双栏窗口模式
            _resultForm.ShowLoading(image, mode, anchor);
            string rSrc = _resultForm.CurrentSourceLang;
            string rDst = _resultForm.CurrentTargetLang;

            try
            {
                OcrOutput ocr;
                using (image)
                {
                    ocr = await OcrService.RecognizeAsync(image, _config.OcrEngine);
                }

                if (currentJob != _jobId) return;
                _resultForm.SetOcrResult(ocr);

                if (mode != "translate") return;

                string text = (_config.MergeLines ? ocr.MergedText : ocr.RawText);
                if (string.IsNullOrWhiteSpace(text)) return;

                TranslationOutput tr = await _translator.TranslateAsync(
                    text,
                    rSrc,
                    rDst,
                    _config.AutoSwapSameLang,
                    _config.FallbackTargetLang);

                if (currentJob != _jobId) return;
                _resultForm.SetTranslationResult(tr);
            }
            catch (Exception ex)
            {
                if (currentJob != _jobId) return;
                string stage = (ex is System.Net.WebException) ? "翻译" : "处理";
                _resultForm.SetError(stage, ex.Message);
            }
        }

        private async void OnOverlayLanguageChanged(string srcLang, string dstLang)
        {
            if (_currentOverlayImage == null || _currentOverlayOcr == null) return;
            int currentJob = Interlocked.Increment(ref _jobId);
            try
            {
                OverlayTranslationBundle bundle = await ImageTranslatorRenderer.BuildTranslatedOverlayAsync(
                    _currentOverlayImage,
                    _currentOverlayOcr,
                    _translator,
                    srcLang,
                    dstLang,
                    _config.AutoSwapSameLang,
                    _config.FallbackTargetLang);

                if (currentJob != _jobId)
                {
                    if (bundle.RenderedImage != null) bundle.RenderedImage.Dispose();
                    return;
                }
                _overlayForm.SetTranslatedResult(_currentOverlayOcr, bundle);
            }
            catch (Exception ex)
            {
                if (currentJob != _jobId) return;
                _overlayForm.SetError(ex.Message);
            }
        }

        private void OnOverlayExtractText(Bitmap originalCopy, OcrOutput ocr, OverlayTranslationBundle bundle)
        {
            _overlayForm.Hide();
            using (originalCopy)
            {
                _resultForm.ShowLoading(originalCopy, "translate", null);
            }
            if (ocr != null)
            {
                _resultForm.SetOcrResult(ocr);
            }
            if (bundle != null)
            {
                TranslationOutput tr = new TranslationOutput();
                tr.TranslatedText = bundle.FullTranslatedText;
                tr.DetectedLang = bundle.DetectedLang;
                tr.TargetLang = bundle.TargetLang;
                _resultForm.SetTranslationResult(tr);
            }
        }

        private async void OnRetranslateRequested(string text, string srcLang, string dstLang)
        {
            int currentJob = Interlocked.Increment(ref _jobId);
            try
            {
                TranslationOutput tr = await _translator.TranslateAsync(
                    text,
                    srcLang,
                    dstLang,
                    _config.AutoSwapSameLang,
                    _config.FallbackTargetLang);

                if (currentJob != _jobId) return;
                _resultForm.SetTranslationResult(tr);
            }
            catch (Exception ex)
            {
                if (currentJob != _jobId) return;
                _resultForm.SetError("翻译", ex.Message);
            }
        }

        private void ShowResultWindow()
        {
            if (!_resultForm.Visible) _resultForm.Show();
            if (_resultForm.WindowState == FormWindowState.Minimized)
            {
                _resultForm.WindowState = FormWindowState.Normal;
            }
            _resultForm.Activate();
            _resultForm.BringToFront();
        }

        private void OpenSettings()
        {
            _hotkeys.UnregisterAll();
            using (SettingsForm dlg = new SettingsForm(_config, _appIcon))
            {
                dlg.ShowDialog(_resultForm.Visible ? (IWin32Window)_resultForm : null);
            }
            _translator = new GoogleTranslator(_config.Proxy);
            _resultForm.RefreshConfig(_config);
            _overlayForm.RefreshDefaults(_config);
            RegisterHotkeys(false);
        }

        private void QuitApp()
        {
            _hotkeys.Dispose();
            OcrService.Shutdown();
            _tray.Visible = false;
            _tray.Dispose();
            if (_currentOverlayImage != null)
            {
                _currentOverlayImage.Dispose();
                _currentOverlayImage = null;
            }
            _overlayForm.Close();
            _overlayForm.Dispose();
            _resultForm.AllowRealClose();
            _resultForm.Close();
            _resultForm.Dispose();
            _appIcon.Dispose();
            ExitThread();
        }
    }
}
