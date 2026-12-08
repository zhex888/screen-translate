using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace ScreenTranslate
{
    public class CaptureResultEventArgs : EventArgs
    {
        public Bitmap Image { get; private set; }
        public string Action { get; private set; }
        public Point AnchorScreenPoint { get; private set; }
        public Rectangle SelectionScreenRect { get; private set; }

        public CaptureResultEventArgs(Bitmap image, string action, Point anchor, Rectangle selectionScreenRect)
        {
            Image = image;
            Action = action;
            AnchorScreenPoint = anchor;
            SelectionScreenRect = selectionScreenRect;
        }
    }

    public sealed class CaptureOverlay : Form
    {
        private readonly Rectangle _virtualBounds;
        private readonly Bitmap _screenBmp;
        private readonly Bitmap _darkBmp;
        private readonly string _mode;
        private readonly bool _instantMode;

        private bool _dragging;
        private bool _hasSelection;
        private Point _startPt;
        private Point _endPt;
        private Point _cursorPt;
        private bool _hasCursor;

        private readonly Panel _toolbar;

        public event EventHandler<CaptureResultEventArgs> Captured;

        public CaptureOverlay(string mode, bool instantMode)
            : this(CaptureVirtualScreen(), SystemInformation.VirtualScreen, mode, instantMode)
        {
        }

        private static Bitmap CaptureVirtualScreen()
        {
            Rectangle vs = SystemInformation.VirtualScreen;
            Bitmap bmp = new Bitmap(vs.Width, vs.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(vs.Left, vs.Top, 0, 0, vs.Size, CopyPixelOperation.SourceCopy);
            }
            return bmp;
        }

        public CaptureOverlay(Bitmap preCapturedScreen, Rectangle virtualBounds, string mode, bool instantMode)
        {
            _mode = string.IsNullOrEmpty(mode) ? "translate" : mode;
            _instantMode = instantMode;
            _virtualBounds = virtualBounds;
            _screenBmp = preCapturedScreen;

            // 预生成暗化底图，拖动选区时无需每帧全屏半透明合成，确保 60fps 流畅无卡顿
            _darkBmp = new Bitmap(_screenBmp.Width, _screenBmp.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(_darkBmp))
            {
                g.DrawImageUnscaled(_screenBmp, 0, 0);
                using (SolidBrush mask = new SolidBrush(Color.FromArgb(115, 15, 23, 42)))
                {
                    g.FillRectangle(mask, 0, 0, _darkBmp.Width, _darkBmp.Height);
                }
            }

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = _virtualBounds;
            TopMost = true;
            ShowInTaskbar = false;
            KeyPreview = true;
            Cursor = Cursors.Cross;

            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer,
                true);
            DoubleBuffered = true;

            _toolbar = BuildToolbar();
            _toolbar.Visible = false;
            Controls.Add(_toolbar);

            Point cur = Cursor.Position;
            _cursorPt = new Point(cur.X - _virtualBounds.Left, cur.Y - _virtualBounds.Top);
            _hasCursor = true;
        }

        private Panel BuildToolbar()
        {
            Panel bar = new Panel();
            bar.BackColor = Color.FromArgb(24, 33, 52);
            bar.Height = 36;
            bar.Padding = new Padding(4);
            bar.Cursor = Cursors.Default;

            FlowLayoutPanel flow = new FlowLayoutPanel();
            flow.Dock = DockStyle.Fill;
            flow.WrapContents = false;
            flow.FlowDirection = FlowDirection.LeftToRight;
            flow.AutoSize = true;
            flow.Margin = new Padding(0);
            flow.Padding = new Padding(0);

            Button btnTrans = MakeToolButton("翻译", Color.FromArgb(37, 99, 235));
            btnTrans.Click += delegate { CommitAction("translate"); };

            Button btnOcr = MakeToolButton("提取文字", Color.FromArgb(51, 65, 85));
            btnOcr.Click += delegate { CommitAction("ocr"); };

            Button btnCopy = MakeToolButton("复制图片", Color.FromArgb(51, 65, 85));
            btnCopy.Click += delegate { CommitAction("copy_image"); };

            Button btnCancel = MakeToolButton("取消", Color.FromArgb(185, 28, 28));
            btnCancel.Click += delegate { Close(); };

            flow.Controls.Add(btnTrans);
            flow.Controls.Add(btnOcr);
            flow.Controls.Add(btnCopy);
            flow.Controls.Add(btnCancel);

            bar.Controls.Add(flow);
            bar.Width = 286;
            return bar;
        }

        private static Button MakeToolButton(string text, Color hoverColor)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = hoverColor;
            btn.BackColor = Color.Transparent;
            btn.ForeColor = Color.White;
            btn.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            btn.AutoSize = true;
            btn.MinimumSize = new Size(58, 28);
            btn.Margin = new Padding(2, 0, 2, 0);
            btn.Cursor = Cursors.Hand;
            return btn;
        }

        private Rectangle GetSelectionRect()
        {
            int x = Math.Min(_startPt.X, _endPt.X);
            int y = Math.Min(_startPt.Y, _endPt.Y);
            int w = Math.Abs(_endPt.X - _startPt.X);
            int h = Math.Abs(_endPt.Y - _startPt.Y);
            Rectangle r = new Rectangle(x, y, w, h);
            r.Intersect(new Rectangle(0, 0, _screenBmp.Width, _screenBmp.Height));
            return r;
        }

        private void PositionToolbar()
        {
            Rectangle sel = GetSelectionRect();
            int x = sel.Right - _toolbar.Width;
            if (x < 8) x = 8;
            if (x + _toolbar.Width > Width - 8) x = Width - _toolbar.Width - 8;

            int y = sel.Bottom + 10;
            if (y + _toolbar.Height > Height - 8)
            {
                y = sel.Top - _toolbar.Height - 10;
                if (y < 8) y = 8;
            }
            _toolbar.Location = new Point(x, y);
            _toolbar.Visible = true;
            _toolbar.BringToFront();
        }

        private void CommitAction(string action)
        {
            Rectangle sel = GetSelectionRect();
            if (sel.Width < 6 || sel.Height < 6)
            {
                Close();
                return;
            }

            Bitmap cropped = _screenBmp.Clone(sel, PixelFormat.Format32bppArgb);
            if (action == "copy_image")
            {
                try
                {
                    Clipboard.SetImage(cropped);
                }
                catch { }
                cropped.Dispose();
                Close();
                return;
            }

            Point anchor = new Point(_virtualBounds.Left + sel.Right, _virtualBounds.Top + sel.Bottom);
            Rectangle screenRect = new Rectangle(_virtualBounds.Left + sel.X, _virtualBounds.Top + sel.Y, sel.Width, sel.Height);
            EventHandler<CaptureResultEventArgs> handler = Captured;
            Close();
            if (handler != null)
            {
                handler(this, new CaptureResultEventArgs(cropped, action, anchor, screenRect));
            }
            else
            {
                cropped.Dispose();
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            Focus();
            BringToFront();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right)
            {
                Close();
                return;
            }
            if (e.Button == MouseButtons.Left)
            {
                _toolbar.Visible = false;
                _dragging = true;
                _hasSelection = true;
                _startPt = e.Location;
                _endPt = e.Location;
                _cursorPt = e.Location;
                _hasCursor = true;
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _cursorPt = e.Location;
            _hasCursor = true;
            if (_dragging)
            {
                _endPt = e.Location;
            }
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && _dragging)
            {
                _dragging = false;
                _endPt = e.Location;
                Rectangle sel = GetSelectionRect();
                if (sel.Width < 8 || sel.Height < 8)
                {
                    _hasSelection = false;
                    Invalidate();
                    return;
                }

                bool shiftHeld = (Control.ModifierKeys & Keys.Shift) == Keys.Shift;
                if (_instantMode && !shiftHeld)
                {
                    CommitAction(_mode);
                }
                else
                {
                    PositionToolbar();
                    Invalidate();
                }
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (_hasSelection && GetSelectionRect().Contains(e.Location))
            {
                CommitAction(_mode);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                Close();
            }
            else if (e.KeyCode == Keys.Enter && _hasSelection)
            {
                CommitAction(_mode);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 1. 绘制预暗化底图
            g.DrawImageUnscaled(_darkBmp, 0, 0);

            // 2. 未框选时在主屏幕顶部绘制提示胶囊
            if (!_hasSelection)
            {
                DrawTopHint(g);
            }

            // 3. 绘制亮色选区与边框
            if (_hasSelection)
            {
                Rectangle sel = GetSelectionRect();
                if (sel.Width > 1 && sel.Height > 1)
                {
                    g.DrawImage(_screenBmp, sel, sel, GraphicsUnit.Pixel);

                    using (Pen borderPen = new Pen(Color.FromArgb(59, 130, 246), 2f))
                    {
                        g.DrawRectangle(borderPen, sel);
                    }

                    // 四个角高亮圆点（全部用整数坐标，避免浮点重载问题）
                    using (SolidBrush dotBrush = new SolidBrush(Color.FromArgb(59, 130, 246)))
                    using (Pen dotPen = new Pen(Color.White, 1.5f))
                    {
                        Point[] corners = new Point[]
                        {
                            new Point(sel.Left, sel.Top),
                            new Point(sel.Right, sel.Top),
                            new Point(sel.Left, sel.Bottom),
                            new Point(sel.Right, sel.Bottom)
                        };
                        for (int i = 0; i < corners.Length; i++)
                        {
                            Rectangle dotRect = new Rectangle(corners[i].X - 4, corners[i].Y - 4, 8, 8);
                            g.FillEllipse(dotBrush, dotRect);
                            g.DrawEllipse(dotPen, dotRect);
                        }
                    }

                    DrawSizeBadge(g, sel);
                }
            }

            // 4. 实时 3 倍像素放大镜
            if (_hasCursor && (_dragging || !_hasSelection))
            {
                DrawMagnifier(g, _cursorPt);
            }
        }

        private void DrawTopHint(Graphics g)
        {
            string hint = _mode == "translate"
                ? "拖动框选区域 · 松开自动翻译并提取文字 · 按住 Shift 可选操作 · 右键 / ESC 取消"
                : "拖动框选区域 · 松开自动提取文字 · 右键 / ESC 取消";

            Screen curScreen = Screen.FromPoint(Cursor.Position);
            Rectangle sb = curScreen.Bounds;
            int localCenterX = (sb.Left - _virtualBounds.Left) + sb.Width / 2;
            int localTopY = (sb.Top - _virtualBounds.Top) + 22;

            using (Font font = new Font("Microsoft YaHei UI", 10f, FontStyle.Regular))
            {
                SizeF textSize = g.MeasureString(hint, font);
                int w = (int)Math.Ceiling(textSize.Width) + 28;
                int h = 34;
                Rectangle pill = new Rectangle(localCenterX - w / 2, localTopY, w, h);

                using (GraphicsPath path = RoundedRect(pill, 16))
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(215, 15, 23, 42)))
                using (SolidBrush fg = new SolidBrush(Color.White))
                {
                    g.FillPath(bg, path);
                    StringFormat sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(hint, font, fg, pill, sf);
                }
            }
        }

        private static void DrawSizeBadge(Graphics g, Rectangle sel)
        {
            string dim = string.Format("{0} × {1}", sel.Width, sel.Height);
            using (Font font = new Font("Consolas", 9.5f, FontStyle.Bold))
            {
                SizeF sz = g.MeasureString(dim, font);
                int bw = (int)Math.Ceiling(sz.Width) + 14;
                int bh = 22;
                int bx = sel.Left;
                int by = sel.Top - bh - 6 >= 4 ? sel.Top - bh - 6 : sel.Top + 6;
                Rectangle badge = new Rectangle(bx, by, bw, bh);

                using (GraphicsPath path = RoundedRect(badge, 5))
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(220, 15, 23, 42)))
                using (SolidBrush fg = new SolidBrush(Color.White))
                {
                    g.FillPath(bg, path);
                    StringFormat sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(dim, font, fg, badge, sf);
                }
            }
        }

        private void DrawMagnifier(Graphics g, Point pos)
        {
            const int loupeSize = 114;
            const int zoom = 3;
            int halfSrc = (loupeSize / zoom) / 2;

            int lx = pos.X + 22;
            int ly = pos.Y + 22;
            if (lx + loupeSize + 10 > Width) lx = pos.X - loupeSize - 22;
            if (ly + loupeSize + 10 > Height) ly = pos.Y - loupeSize - 22;

            Rectangle dst = new Rectangle(lx, ly, loupeSize, loupeSize);
            Rectangle src = new Rectangle(pos.X - halfSrc, pos.Y - halfSrc, halfSrc * 2, halfSrc * 2);

            GraphicsState saved = g.Save();
            using (GraphicsPath clip = RoundedRect(dst, 10))
            {
                g.SetClip(clip);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(15, 23, 42)))
                {
                    g.FillRectangle(bg, dst);
                }
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(_screenBmp, dst, src, GraphicsUnit.Pixel);

                int mx = dst.Left + dst.Width / 2;
                int my = dst.Top + dst.Height / 2;
                using (Pen cross = new Pen(Color.FromArgb(200, 59, 130, 246), 1f))
                {
                    g.DrawLine(cross, dst.Left, my, dst.Right, my);
                    g.DrawLine(cross, mx, dst.Top, mx, dst.Bottom);
                }
            }
            g.Restore(saved);

            using (GraphicsPath border = RoundedRect(dst, 10))
            using (Pen p = new Pen(Color.FromArgb(226, 232, 240), 2f))
            {
                g.DrawPath(p, border);
            }
        }

        private static GraphicsPath RoundedRect(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_screenBmp != null) _screenBmp.Dispose();
                if (_darkBmp != null) _darkBmp.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
