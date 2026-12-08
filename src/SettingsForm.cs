using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ScreenTranslate
{
    public sealed class HotkeyTextBox : TextBox
    {
        public HotkeyTextBox(string initial)
        {
            ReadOnly = true;
            BackColor = Color.White;
            Text = initial ?? "";
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;

            Keys key = e.KeyCode;
            if (key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu
                || key == Keys.LWin || key == Keys.RWin)
            {
                return;
            }
            if (key == Keys.Escape)
            {
                Parent.Focus();
                return;
            }
            if (key == Keys.Back && e.Modifiers == Keys.None)
            {
                Text = "";
                return;
            }

            List<string> parts = new List<string>();
            if (e.Control) parts.Add("Ctrl");
            if (e.Alt) parts.Add("Alt");
            if (e.Shift) parts.Add("Shift");

            string keyName = FormatKey(key);
            if (string.IsNullOrEmpty(keyName)) return;
            parts.Add(keyName);
            Text = string.Join("+", parts);
        }

        private static string FormatKey(Keys key)
        {
            if (key >= Keys.A && key <= Keys.Z) return key.ToString();
            if (key >= Keys.D0 && key <= Keys.D9) return ((char)('0' + (key - Keys.D0))).ToString();
            if (key >= Keys.F1 && key <= Keys.F24) return key.ToString();
            switch (key)
            {
                case Keys.Space: return "Space";
                case Keys.Tab: return "Tab";
                case Keys.Return: return "Enter";
                case Keys.Delete: return "Delete";
                case Keys.Insert: return "Insert";
                case Keys.Home: return "Home";
                case Keys.End: return "End";
                case Keys.PageUp: return "PageUp";
                case Keys.PageDown: return "PageDown";
                case Keys.Up: return "Up";
                case Keys.Down: return "Down";
                case Keys.Left: return "Left";
                case Keys.Right: return "Right";
                case Keys.PrintScreen: return "PrintScreen";
                case Keys.Oemtilde: return "`";
                case Keys.OemMinus: return "-";
                case Keys.Oemplus: return "=";
                default: return "";
            }
        }
    }

    public sealed class SettingsForm : Form
    {
        private const string StartupRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string StartupAppName = "ScreenTranslateGoogleOCR";

        private readonly AppConfig _config;
        private HotkeyTextBox _hkTrans;
        private HotkeyTextBox _hkOcr;
        private ComboBox _cmbSrc;
        private ComboBox _cmbDst;
        private CheckBox _chkAutoSwap;
        private TextBox _txtProxy;
        private CheckBox _chkInstant;
        private CheckBox _chkMerge;
        private CheckBox _chkAutoCopyOcr;
        private CheckBox _chkAutoCopyTrans;
        private CheckBox _chkAutoStart;
        private CheckBox _chkOverlayMode;
        private ComboBox _cmbEngine;

        public SettingsForm(AppConfig config, Icon appIcon)
        {
            _config = config;
            Text = "截图翻译 - 设置";
            Icon = appIcon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(440, 530);
            Font = new Font("Microsoft YaHei UI", 9.5f);
            BackColor = Color.White;

            BuildUi();
        }

        private void BuildUi()
        {
            int y = 14;

            // ---- 快捷键组 ----
            GroupBox grpHk = new GroupBox();
            grpHk.Text = "全局快捷键（点击输入框直接按键录入，Backspace 清空）";
            grpHk.Location = new Point(14, y);
            grpHk.Size = new Size(412, 92);

            Label l1 = new Label();
            l1.Text = "截图翻译 + 提取文字：";
            l1.AutoSize = true;
            l1.Location = new Point(14, 28);
            _hkTrans = new HotkeyTextBox(_config.HotkeyTranslate);
            _hkTrans.Location = new Point(176, 24);
            _hkTrans.Width = 216;

            Label l2 = new Label();
            l2.Text = "截图仅提取文字 (OCR)：";
            l2.AutoSize = true;
            l2.Location = new Point(14, 60);
            _hkOcr = new HotkeyTextBox(_config.HotkeyOcr);
            _hkOcr.Location = new Point(176, 56);
            _hkOcr.Width = 216;

            grpHk.Controls.Add(l1);
            grpHk.Controls.Add(_hkTrans);
            grpHk.Controls.Add(l2);
            grpHk.Controls.Add(_hkOcr);
            Controls.Add(grpHk);
            y += 102;

            // ---- 谷歌翻译组 ----
            GroupBox grpTr = new GroupBox();
            grpTr.Text = "谷歌翻译设置";
            grpTr.Location = new Point(14, y);
            grpTr.Size = new Size(412, 146);

            Label lSrc = new Label();
            lSrc.Text = "默认源语言：";
            lSrc.AutoSize = true;
            lSrc.Location = new Point(14, 28);
            _cmbSrc = new ComboBox();
            _cmbSrc.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbSrc.Location = new Point(116, 24);
            _cmbSrc.Width = 276;
            _cmbSrc.Items.AddRange(GoogleTranslator.SourceLanguages);
            SelectLang(_cmbSrc, _config.SourceLang);

            Label lDst = new Label();
            lDst.Text = "默认目标语言：";
            lDst.AutoSize = true;
            lDst.Location = new Point(14, 60);
            _cmbDst = new ComboBox();
            _cmbDst.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbDst.Location = new Point(116, 56);
            _cmbDst.Width = 276;
            _cmbDst.Items.AddRange(GoogleTranslator.TargetLanguages);
            SelectLang(_cmbDst, _config.TargetLang);

            _chkAutoSwap = new CheckBox();
            _chkAutoSwap.Text = "源语言与目标语言相同时自动译为英语（中英互译）";
            _chkAutoSwap.AutoSize = true;
            _chkAutoSwap.Location = new Point(14, 88);
            _chkAutoSwap.Checked = _config.AutoSwapSameLang;

            Label lProxy = new Label();
            lProxy.Text = "HTTP 代理：";
            lProxy.AutoSize = true;
            lProxy.Location = new Point(14, 117);
            _txtProxy = new TextBox();
            _txtProxy.Location = new Point(116, 113);
            _txtProxy.Width = 276;
            _txtProxy.Text = _config.Proxy;

            grpTr.Controls.Add(lSrc);
            grpTr.Controls.Add(_cmbSrc);
            grpTr.Controls.Add(lDst);
            grpTr.Controls.Add(_cmbDst);
            grpTr.Controls.Add(_chkAutoSwap);
            grpTr.Controls.Add(lProxy);
            grpTr.Controls.Add(_txtProxy);
            Controls.Add(grpTr);
            y += 156;

            // ---- 交互与系统组 ----
            GroupBox grpUi = new GroupBox();
            grpUi.Text = "识别引擎、交互与启动";
            grpUi.Location = new Point(14, y);
            grpUi.Size = new Size(412, 210);

            Label lEng = new Label();
            lEng.Text = "OCR 识别引擎：";
            lEng.AutoSize = true;
            lEng.Location = new Point(14, 28);
            _cmbEngine = new ComboBox();
            _cmbEngine.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbEngine.Location = new Point(116, 24);
            _cmbEngine.Width = 276;
            _cmbEngine.Items.Add(new LanguageItem("rapidocr", "RapidOCR PP-OCRv4（高精度中英混合，推荐）"));
            _cmbEngine.Items.Add(new LanguageItem("windows", "Windows 系统内置 OCR（极速轻量）"));
            SelectLang(_cmbEngine, _config.OcrEngine);

            _chkOverlayMode = new CheckBox();
            _chkOverlayMode.Text = "原图覆盖翻译模式（在截图原位置贴合显示译文，推荐）";
            _chkOverlayMode.AutoSize = true;
            _chkOverlayMode.Location = new Point(14, 58);
            _chkOverlayMode.Checked = _config.OverlayTranslateMode;

            _chkInstant = new CheckBox();
            _chkInstant.Text = "框选松开鼠标后直接识别（按住 Shift 可临时呼出操作栏）";
            _chkInstant.AutoSize = true;
            _chkInstant.Location = new Point(14, 82);
            _chkInstant.Checked = _config.InstantMode;

            _chkMerge = new CheckBox();
            _chkMerge.Text = "默认自动合并段落内换行";
            _chkMerge.AutoSize = true;
            _chkMerge.Location = new Point(14, 106);
            _chkMerge.Checked = _config.MergeLines;

            _chkAutoCopyOcr = new CheckBox();
            _chkAutoCopyOcr.Text = "「仅提取文字」完成后自动复制到剪贴板";
            _chkAutoCopyOcr.AutoSize = true;
            _chkAutoCopyOcr.Location = new Point(14, 130);
            _chkAutoCopyOcr.Checked = _config.AutoCopyOcr;

            _chkAutoCopyTrans = new CheckBox();
            _chkAutoCopyTrans.Text = "翻译完成后自动复制译文到剪贴板";
            _chkAutoCopyTrans.AutoSize = true;
            _chkAutoCopyTrans.Location = new Point(14, 154);
            _chkAutoCopyTrans.Checked = _config.AutoCopyTranslation;

            _chkAutoStart = new CheckBox();
            _chkAutoStart.Text = "开机自动静默启动到系统托盘";
            _chkAutoStart.AutoSize = true;
            _chkAutoStart.Location = new Point(14, 178);
            _chkAutoStart.Checked = IsAutoStartEnabled();

            grpUi.Controls.Add(lEng);
            grpUi.Controls.Add(_cmbEngine);
            grpUi.Controls.Add(_chkOverlayMode);
            grpUi.Controls.Add(_chkInstant);
            grpUi.Controls.Add(_chkMerge);
            grpUi.Controls.Add(_chkAutoCopyOcr);
            grpUi.Controls.Add(_chkAutoCopyTrans);
            grpUi.Controls.Add(_chkAutoStart);
            Controls.Add(grpUi);
            y += 220;

            // ---- 底部按钮 ----
            Button btnSave = new Button();
            btnSave.Text = "保存设置";
            btnSave.BackColor = Color.FromArgb(37, 99, 235);
            btnSave.ForeColor = Color.White;
            btnSave.FlatStyle = FlatStyle.Flat;
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Size = new Size(92, 32);
            btnSave.Location = new Point(334, y);
            btnSave.Click += delegate { SaveAndClose(); };

            Button btnCancel = new Button();
            btnCancel.Text = "取消";
            btnCancel.BackColor = Color.FromArgb(241, 245, 249);
            btnCancel.FlatStyle = FlatStyle.Flat;
            btnCancel.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnCancel.Size = new Size(80, 32);
            btnCancel.Location = new Point(246, y);
            btnCancel.Click += delegate
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };

            Controls.Add(btnCancel);
            Controls.Add(btnSave);
            AcceptButton = btnSave;
            CancelButton = btnCancel;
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

        private static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(StartupRegKey, false))
                {
                    return key != null && key.GetValue(StartupAppName) != null;
                }
            }
            catch
            {
                return false;
            }
        }

        private static void SetAutoStart(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(StartupRegKey, true))
                {
                    if (key == null) return;
                    if (enabled)
                    {
                        key.SetValue(StartupAppName, "\"" + Application.ExecutablePath + "\" --silent");
                    }
                    else
                    {
                        key.DeleteValue(StartupAppName, false);
                    }
                }
            }
            catch { }
        }

        private void SaveAndClose()
        {
            string hkT = _hkTrans.Text.Trim();
            string hkO = _hkOcr.Text.Trim();

            uint m, v;
            string err;
            if (!Win32.TryParseHotkey(hkT, out m, out v, out err))
            {
                MessageBox.Show("截图翻译快捷键无效：" + err, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!Win32.TryParseHotkey(hkO, out m, out v, out err))
            {
                MessageBox.Show("提取文字快捷键无效：" + err, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (hkT.Length > 0 && hkO.Length > 0 && string.Equals(hkT, hkO, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show("两个快捷键不能相同，请分别设置。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _config.HotkeyTranslate = hkT;
            _config.HotkeyOcr = hkO;
            LanguageItem srcItem = _cmbSrc.SelectedItem as LanguageItem;
            LanguageItem dstItem = _cmbDst.SelectedItem as LanguageItem;
            _config.SourceLang = srcItem != null ? srcItem.Code : "auto";
            _config.TargetLang = dstItem != null ? dstItem.Code : "zh-CN";
            _config.AutoSwapSameLang = _chkAutoSwap.Checked;
            _config.Proxy = _txtProxy.Text.Trim();
            LanguageItem engItem = _cmbEngine.SelectedItem as LanguageItem;
            _config.OcrEngine = engItem != null ? engItem.Code : "rapidocr";
            _config.OverlayTranslateMode = _chkOverlayMode.Checked;
            _config.InstantMode = _chkInstant.Checked;
            _config.MergeLines = _chkMerge.Checked;
            _config.AutoCopyOcr = _chkAutoCopyOcr.Checked;
            _config.AutoCopyTranslation = _chkAutoCopyTrans.Checked;
            _config.Save(null);

            SetAutoStart(_chkAutoStart.Checked);

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
