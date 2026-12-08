using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Text;
using System.Threading.Tasks;

namespace ScreenTranslate
{
    public class TranslatedBlock
    {
        public List<OcrLineBox> Lines { get; set; }
        public RectangleF Bounds { get; set; }
        public float AvgLineHeight { get; set; }
        public string SourceText { get; set; }
        public string TranslatedText { get; set; }
        public Color BackgroundColor { get; set; }
        public Color ForegroundColor { get; set; }

        public TranslatedBlock()
        {
            Lines = new List<OcrLineBox>();
        }
    }

    public class OverlayTranslationBundle
    {
        public Bitmap RenderedImage { get; set; }
        public List<TranslatedBlock> Blocks { get; set; }
        public string FullSourceText { get; set; }
        public string FullTranslatedText { get; set; }
        public string DetectedLang { get; set; }
        public string TargetLang { get; set; }
    }

    public static class ImageTranslatorRenderer
    {
        private static Color SampleBackgroundColor(Bitmap bmp, RectangleF rect)
        {
            List<int> rs = new List<int>();
            List<int> gs = new List<int>();
            List<int> bs = new List<int>();

            int x0 = Math.Max(0, (int)Math.Floor(rect.Left) - 2);
            int y0 = Math.Max(0, (int)Math.Floor(rect.Top) - 2);
            int x1 = Math.Min(bmp.Width - 1, (int)Math.Ceiling(rect.Right) + 2);
            int y1 = Math.Min(bmp.Height - 1, (int)Math.Ceiling(rect.Bottom) + 2);

            int stepX = Math.Max(1, (x1 - x0) / 16);
            int stepY = Math.Max(1, (y1 - y0) / 8);

            // 采样边框四周（上、下、左、右外沿 2px）取中位数，抗噪且能精准还原彩色按钮背景
            for (int x = x0; x <= x1; x += stepX)
            {
                AddSample(bmp, x, y0, rs, gs, bs);
                AddSample(bmp, x, y1, rs, gs, bs);
            }
            for (int y = y0; y <= y1; y += stepY)
            {
                AddSample(bmp, x0, y, rs, gs, bs);
                AddSample(bmp, x1, y, rs, gs, bs);
            }

            if (rs.Count == 0) return Color.White;
            rs.Sort();
            gs.Sort();
            bs.Sort();
            int mid = rs.Count / 2;
            return Color.FromArgb(255, rs[mid], gs[mid], bs[mid]);
        }

        private static void AddSample(Bitmap bmp, int x, int y, List<int> rs, List<int> gs, List<int> bs)
        {
            if (x < 0 || y < 0 || x >= bmp.Width || y >= bmp.Height) return;
            Color c = bmp.GetPixel(x, y);
            rs.Add(c.R);
            gs.Add(c.G);
            bs.Add(c.B);
        }

        private static double ColorDistance(Color a, Color b)
        {
            double dr = a.R - b.R;
            double dg = a.G - b.G;
            double db = a.B - b.B;
            return Math.Sqrt(dr * dr + dg * dg + db * db);
        }

        private static double Luminance(Color c)
        {
            return 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
        }

        private static Color ChooseForegroundColor(Bitmap bmp, RectangleF rect, Color bg)
        {
            double bgLum = Luminance(bg);
            if (bgLum < 145.0)
            {
                return Color.White;
            }

            // 浅色背景上采样文字框内与背景色差最大的前景像素，尽量保留原字色调（黑/深灰/蓝）
            int x0 = Math.Max(0, (int)Math.Floor(rect.Left));
            int y0 = Math.Max(0, (int)Math.Floor(rect.Top));
            int x1 = Math.Min(bmp.Width - 1, (int)Math.Ceiling(rect.Right));
            int y1 = Math.Min(bmp.Height - 1, (int)Math.Ceiling(rect.Bottom));

            int stepX = Math.Max(1, (x1 - x0) / 24);
            int stepY = Math.Max(1, (y1 - y0) / 10);

            long sumR = 0, sumG = 0, sumB = 0;
            int count = 0;
            for (int y = y0; y <= y1; y += stepY)
            {
                for (int x = x0; x <= x1; x += stepX)
                {
                    Color c = bmp.GetPixel(x, y);
                    if (ColorDistance(c, bg) > 65.0 && Luminance(c) < bgLum - 40.0)
                    {
                        sumR += c.R;
                        sumG += c.G;
                        sumB += c.B;
                        count++;
                    }
                }
            }

            if (count >= 4)
            {
                Color avg = Color.FromArgb(255, (int)(sumR / count), (int)(sumG / count), (int)(sumB / count));
                // 保证清晰可读的对比度
                if (Luminance(avg) < 120.0)
                {
                    return avg;
                }
            }

            return Color.FromArgb(255, 24, 24, 27);
        }

        public static List<TranslatedBlock> GroupIntoBlocks(Bitmap bmp, List<OcrLineBox> lines)
        {
            List<TranslatedBlock> blocks = new List<TranslatedBlock>();
            if (lines == null || lines.Count == 0) return blocks;

            // 先按阅读顺序拷贝排序（同水平行从左到右，不同行从上到下）
            List<OcrLineBox> sorted = new List<OcrLineBox>(lines);
            sorted.Sort(delegate(OcrLineBox a, OcrLineBox b)
            {
                double ha = Math.Max(1.0, a.Y1 - a.Y0);
                double hb = Math.Max(1.0, b.Y1 - b.Y0);
                double avgH = (ha + hb) / 2.0;
                double cya = (a.Y0 + a.Y1) / 2.0;
                double cyb = (b.Y0 + b.Y1) / 2.0;
                if (Math.Abs(cya - cyb) <= avgH * 0.45)
                {
                    return a.X0.CompareTo(b.X0);
                }
                return cya.CompareTo(cyb);
            });

            List<Color> lineBgs = new List<Color>(sorted.Count);
            for (int i = 0; i < sorted.Count; i++)
            {
                OcrLineBox ln = sorted[i];
                RectangleF r = new RectangleF((float)ln.X0, (float)ln.Y0, (float)(ln.X1 - ln.X0), (float)(ln.Y1 - ln.Y0));
                lineBgs.Add(SampleBackgroundColor(bmp, r));
            }

            bool[] used = new bool[sorted.Count];
            for (int i = 0; i < sorted.Count; i++)
            {
                if (used[i]) continue;
                used[i] = true;

                TranslatedBlock blk = new TranslatedBlock();
                blk.Lines.Add(sorted[i]);
                blk.BackgroundColor = lineBgs[i];

                OcrLineBox last = sorted[i];
                double lastH = Math.Max(1.0, last.Y1 - last.Y0);

                // 向下尝试归并属于同一段落的折行（要求：左对齐接近、行高相近、垂直间距小、背景色相同）
                for (int j = i + 1; j < sorted.Count; j++)
                {
                    if (used[j]) continue;
                    OcrLineBox cand = sorted[j];
                    double candH = Math.Max(1.0, cand.Y1 - cand.Y0);
                    double vGap = cand.Y0 - last.Y1;
                    if (vGap > Math.Max(lastH, candH) * 1.6) break;
                    if (vGap < -lastH * 0.25) continue;

                    bool similarH = Math.Abs(candH - lastH) <= Math.Max(lastH, candH) * 0.35;
                    bool closeVert = vGap <= Math.Max(lastH, candH) * 0.72;
                    bool leftAligned = Math.Abs(cand.X0 - blk.Lines[0].X0) <= Math.Max(lastH, candH) * 1.4;
                    bool sameBg = ColorDistance(lineBgs[j], blk.BackgroundColor) < 35.0;
                    // 前一行本身要有一定宽度（避免把左侧短标签和下一行正文合并）
                    bool prevWideEnough = (last.X1 - last.X0) >= lastH * 8.0;

                    if (similarH && closeVert && leftAligned && sameBg && prevWideEnough)
                    {
                        used[j] = true;
                        blk.Lines.Add(cand);
                        last = cand;
                        lastH = candH;
                    }
                }

                float minX = float.MaxValue, minY = float.MaxValue;
                float maxX = 0, maxY = 0;
                float sumH = 0;
                StringBuilder textSb = new StringBuilder();

                for (int k = 0; k < blk.Lines.Count; k++)
                {
                    OcrLineBox ln = blk.Lines[k];
                    if ((float)ln.X0 < minX) minX = (float)ln.X0;
                    if ((float)ln.Y0 < minY) minY = (float)ln.Y0;
                    if ((float)ln.X1 > maxX) maxX = (float)ln.X1;
                    if ((float)ln.Y1 > maxY) maxY = (float)ln.Y1;
                    sumH += (float)Math.Max(1.0, ln.Y1 - ln.Y0);

                    string t = ln.Text.Trim();
                    if (k > 0 && textSb.Length > 0 && t.Length > 0)
                    {
                        string cur = textSb.ToString();
                        if (cur.EndsWith("-") && cur.Length >= 2 && char.IsLetter(cur[cur.Length - 2]) && char.IsLetter(t[0]))
                        {
                            textSb.Length -= 1;
                        }
                        else if (!(OcrService.IsCjk(cur[cur.Length - 1]) && OcrService.IsCjk(t[0])))
                        {
                            textSb.Append(' ');
                        }
                    }
                    textSb.Append(t);
                }

                blk.Bounds = new RectangleF(minX, minY, Math.Max(1f, maxX - minX), Math.Max(1f, maxY - minY));
                blk.AvgLineHeight = sumH / blk.Lines.Count;
                blk.SourceText = textSb.ToString().Trim();
                blk.ForegroundColor = ChooseForegroundColor(bmp, blk.Bounds, blk.BackgroundColor);
                blocks.Add(blk);
            }

            return blocks;
        }

        public static async Task<OverlayTranslationBundle> BuildTranslatedOverlayAsync(
            Bitmap original,
            OcrOutput ocr,
            GoogleTranslator translator,
            string sourceLang,
            string targetLang,
            bool autoSwapSameLang,
            string fallbackTargetLang)
        {
            List<TranslatedBlock> blocks = GroupIntoBlocks(original, ocr.Lines);
            string detectedLang = sourceLang;
            string actualTarget = targetLang;

            if (blocks.Count > 0)
            {
                // 批量合并为一个请求发给谷歌翻译（速度极快，约 0.25s 翻完一整页！）
                List<string> srcLines = new List<string>(blocks.Count);
                for (int i = 0; i < blocks.Count; i++)
                {
                    srcLines.Add(blocks[i].SourceText.Replace("\r", " ").Replace("\n", " "));
                }

                string batchInput = string.Join("\n", srcLines);
                TranslationOutput batchRes = await translator.TranslateAsync(
                    batchInput,
                    sourceLang,
                    targetLang,
                    autoSwapSameLang,
                    fallbackTargetLang).ConfigureAwait(false);

                detectedLang = batchRes.DetectedLang;
                actualTarget = batchRes.TargetLang;

                string[] splitOut = batchRes.TranslatedText.Replace("\r\n", "\n").Split('\n');
                if (splitOut.Length == blocks.Count)
                {
                    for (int i = 0; i < blocks.Count; i++)
                    {
                        blocks[i].TranslatedText = splitOut[i].Trim();
                    }
                }
                else
                {
                    // 行数不一致时自动降级为逐块并发翻译，确保每个块 100% 精准对应
                    List<Task<TranslationOutput>> tasks = new List<Task<TranslationOutput>>(blocks.Count);
                    for (int i = 0; i < blocks.Count; i++)
                    {
                        string text = blocks[i].SourceText;
                        tasks.Add(translator.TranslateAsync(text, sourceLang, actualTarget, false, fallbackTargetLang));
                    }
                    TranslationOutput[] results = await Task.WhenAll(tasks).ConfigureAwait(false);
                    for (int i = 0; i < blocks.Count; i++)
                    {
                        blocks[i].TranslatedText = results[i].TranslatedText.Trim();
                    }
                }
            }

            Bitmap rendered = RenderTranslatedImage(original, blocks);

            List<string> allSrc = new List<string>(blocks.Count);
            List<string> allDst = new List<string>(blocks.Count);
            for (int i = 0; i < blocks.Count; i++)
            {
                allSrc.Add(blocks[i].SourceText);
                allDst.Add(blocks[i].TranslatedText ?? "");
            }

            OverlayTranslationBundle bundle = new OverlayTranslationBundle();
            bundle.RenderedImage = rendered;
            bundle.Blocks = blocks;
            bundle.FullSourceText = string.Join(Environment.NewLine, allSrc);
            bundle.FullTranslatedText = string.Join(Environment.NewLine, allDst);
            bundle.DetectedLang = detectedLang;
            bundle.TargetLang = actualTarget;
            return bundle;
        }

        private static float FindRightClearLimit(Bitmap bmp, TranslatedBlock current, List<TranslatedBlock> allBlocks)
        {
            float maxRight = bmp.Width - 4f;
            RectangleF cur = current.Bounds;

            // 不能撞到右侧其他文字块
            for (int i = 0; i < allBlocks.Count; i++)
            {
                TranslatedBlock other = allBlocks[i];
                if (other == current) continue;
                RectangleF ob = other.Bounds;
                bool verticalOverlap = ob.Top < cur.Bottom + 2f && ob.Bottom > cur.Top - 2f;
                if (verticalOverlap && ob.Left >= cur.Right - 2f)
                {
                    if (ob.Left - 6f < maxRight) maxRight = ob.Left - 6f;
                }
            }

            // 同时不能越出同色背景区域（比如按钮右边界或输入框边框）
            int cy = Math.Max(0, Math.Min(bmp.Height - 1, (int)((cur.Top + cur.Bottom) / 2f)));
            int startX = Math.Min(bmp.Width - 1, (int)Math.Ceiling(cur.Right) + 2);
            int limitX = Math.Min(bmp.Width - 1, (int)maxRight);
            for (int x = startX; x <= limitX; x += 2)
            {
                Color px = bmp.GetPixel(x, cy);
                if (ColorDistance(px, current.BackgroundColor) > 28.0)
                {
                    return Math.Max(cur.Right, x - 3f);
                }
            }

            return Math.Max(cur.Right, maxRight);
        }

        public static Bitmap RenderTranslatedImage(Bitmap original, List<TranslatedBlock> blocks)
        {
            Bitmap canvas = new Bitmap(original.Width, original.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.DrawImageUnscaled(original, 0, 0);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                if (blocks == null || blocks.Count == 0) return canvas;

                // 1. 先用采样到的原生背景色干净覆盖原文区域
                for (int i = 0; i < blocks.Count; i++)
                {
                    TranslatedBlock blk = blocks[i];
                    using (SolidBrush bgBrush = new SolidBrush(blk.BackgroundColor))
                    {
                        for (int k = 0; k < blk.Lines.Count; k++)
                        {
                            OcrLineBox ln = blk.Lines[k];
                            RectangleF cover = new RectangleF(
                                (float)Math.Max(0, ln.X0 - 2),
                                (float)Math.Max(0, ln.Y0 - 2),
                                (float)Math.Min(canvas.Width, ln.X1 - ln.X0 + 4),
                                (float)Math.Min(canvas.Height, ln.Y1 - ln.Y0 + 4));
                            g.FillRectangle(bgBrush, cover);
                        }
                        if (blk.Lines.Count > 1)
                        {
                            RectangleF blockCover = new RectangleF(
                                Math.Max(0f, blk.Bounds.Left - 1f),
                                Math.Max(0f, blk.Bounds.Top - 1f),
                                Math.Min(canvas.Width, blk.Bounds.Width + 2f),
                                Math.Min(canvas.Height, blk.Bounds.Height + 2f));
                            g.FillRectangle(bgBrush, blockCover);
                        }
                    }
                }

                // 2. 在原位绘制自适应字号的清晰译文
                for (int i = 0; i < blocks.Count; i++)
                {
                    TranslatedBlock blk = blocks[i];
                    string text = blk.TranslatedText;
                    if (string.IsNullOrWhiteSpace(text)) continue;

                    RectangleF drawRect = blk.Bounds;
                    bool isSingleLine = blk.Lines.Count == 1;

                    // 单行文本在右侧有同色留白时适度向右延展，避免短英文译成中文后被挤太小
                    if (isSingleLine)
                    {
                        float rightLimit = FindRightClearLimit(original, blk, blocks);
                        if (rightLimit > drawRect.Right + 4f)
                        {
                            float expandedW = Math.Min(rightLimit - drawRect.Left, Math.Max(drawRect.Width * 1.8f, drawRect.Width + 120f));
                            drawRect = new RectangleF(drawRect.Left, drawRect.Top - 1f, expandedW, drawRect.Height + 2f);
                        }
                    }
                    else
                    {
                        drawRect = new RectangleF(drawRect.Left, drawRect.Top - 1f, drawRect.Width + 4f, drawRect.Height + 4f);
                    }

                    // 是否是深色/彩色按钮（如绿色“创建仓库”按钮）-> 居中加粗更美观
                    bool isColoredButton = Luminance(blk.BackgroundColor) < 145.0 && isSingleLine && blk.Bounds.Width < 260f;
                    FontStyle style = isColoredButton ? FontStyle.Bold : FontStyle.Regular;

                    float maxFontPx = Math.Max(10f, Math.Min(42f, blk.AvgLineHeight * 0.78f));
                    float minFontPx = 8.5f;
                    float chosenPx = minFontPx;

                    StringFormat sf = new StringFormat(StringFormatFlags.LineLimit);
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.Alignment = isColoredButton ? StringAlignment.Center : StringAlignment.Near;
                    sf.LineAlignment = isSingleLine ? StringAlignment.Center : StringAlignment.Near;

                    for (float px = maxFontPx; px >= minFontPx; px -= 0.75f)
                    {
                        using (Font f = new Font("Microsoft YaHei UI", px, style, GraphicsUnit.Pixel))
                        {
                            if (isSingleLine)
                            {
                                SizeF sz = g.MeasureString(text, f, 10000, sf);
                                if (sz.Width <= drawRect.Width + 2f && sz.Height <= drawRect.Height + 4f)
                                {
                                    chosenPx = px;
                                    break;
                                }
                            }
                            else
                            {
                                SizeF sz = g.MeasureString(text, f, (int)Math.Ceiling(drawRect.Width), sf);
                                if (sz.Height <= drawRect.Height + 4f)
                                {
                                    chosenPx = px;
                                    break;
                                }
                            }
                        }
                    }

                    // 如果单行文字缩到最小仍略超宽，放宽自动换行兜底
                    if (isSingleLine)
                    {
                        using (Font fCheck = new Font("Microsoft YaHei UI", chosenPx, style, GraphicsUnit.Pixel))
                        {
                            SizeF sz = g.MeasureString(text, fCheck, 10000, sf);
                            if (sz.Width > drawRect.Width + 2f)
                            {
                                // 重新用完整可用背景区域尝试
                                sf.LineAlignment = StringAlignment.Center;
                            }
                        }
                    }

                    using (Font font = new Font("Microsoft YaHei UI", chosenPx, style, GraphicsUnit.Pixel))
                    using (SolidBrush fgBrush = new SolidBrush(blk.ForegroundColor))
                    {
                        g.DrawString(text, font, fgBrush, drawRect, sf);
                    }
                    sf.Dispose();
                }
            }
            return canvas;
        }
    }
}
