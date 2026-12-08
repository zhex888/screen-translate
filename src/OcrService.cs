using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace ScreenTranslate
{
    public class OcrLineBox
    {
        public string Text { get; set; }
        public double X0 { get; set; }
        public double Y0 { get; set; }
        public double X1 { get; set; }
        public double Y1 { get; set; }
    }

    public class OcrOutput
    {
        public string RawText { get; set; }
        public string MergedText { get; set; }
        public List<OcrLineBox> Lines { get; set; }
        public string EngineName { get; set; }
    }

    public static class OcrService
    {
        private const int RapidPadding = 50;

        private static readonly Regex TextBoxRegex = new Regex(
            @"TextBox\[(\d+)\]\(\+padding\)\[score\(([0-9.\-]+)\),\[x:\s*(\-?\d+),\s*y:\s*(\-?\d+)\],\s*\[x:\s*(\-?\d+),\s*y:\s*(\-?\d+)\],\s*\[x:\s*(\-?\d+),\s*y:\s*(\-?\d+)\],\s*\[x:\s*(\-?\d+),\s*y:\s*(\-?\d+)\]\]",
            RegexOptions.Compiled);

        private static readonly Regex TextLineRegex = new Regex(
            @"^textLine\[(\d+)\]\((.*)\)$",
            RegexOptions.Compiled);

        private static readonly Regex CjkSpaceRegex = new Regex(
            @"(?<=[\u4e00-\u9fff\u3000-\u303f\uff00-\uffef\u3040-\u30ff])\s+(?=[\u4e00-\u9fff\u3000-\u303f\uff00-\uffef\u3040-\u30ff])",
            RegexOptions.Compiled);

        private static readonly Regex CjkPunctSpaceLeftRegex = new Regex(
            @"\s+(?=[，。！？；：、）】》」』])",
            RegexOptions.Compiled);

        private static readonly Regex CjkPunctSpaceRightRegex = new Regex(
            @"(?<=[（【《「『])\s+",
            RegexOptions.Compiled);

        private static readonly Regex BulletRegex = new Regex(
            @"^([•·\-\*]|(\d+|[a-zA-Z])[\.\)、\)])\s*",
            RegexOptions.Compiled);

        private static readonly Regex HardEndRegex = new Regex(
            @"[。！？!?：:]$",
            RegexOptions.Compiled);

        public static bool IsCjk(char ch)
        {
            return (ch >= 0x4E00 && ch <= 0x9FFF)
                || (ch >= 0x3400 && ch <= 0x4DBF)
                || (ch >= 0x3040 && ch <= 0x30FF)
                || (ch >= 0xAC00 && ch <= 0xD7AF)
                || (ch >= 0x3000 && ch <= 0x303F)
                || (ch >= 0xFF00 && ch <= 0xFFEF);
        }

        private static bool IsPureAscii(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] > 127) return false;
            }
            return true;
        }

        public static bool IsRapidOcrAvailable()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            return File.Exists(Path.Combine(baseDir, @"ocr\RapidOcrOnnx.exe"))
                && File.Exists(Path.Combine(baseDir, @"ocr\models\ch_PP-OCRv4_det_infer.onnx"))
                && File.Exists(Path.Combine(baseDir, @"ocr\models\noop_cls.onnx"))
                && File.Exists(Path.Combine(baseDir, @"ocr\models\ch_PP-OCRv4_rec_infer.onnx"))
                && File.Exists(Path.Combine(baseDir, @"ocr\models\ppocr_keys_v1.txt"));
        }

        public static void Shutdown()
        {
            // RapidOcrOnnx.exe 为按需短进程，无常驻内存需要手动释放
        }

        public static string MergeLines(List<OcrLineBox> lines)
        {
            if (lines == null || lines.Count == 0) return "";
            if (lines.Count == 1) return lines[0].Text;

            List<double> heights = new List<double>();
            for (int i = 0; i < lines.Count; i++)
            {
                heights.Add(Math.Max(1.0, lines[i].Y1 - lines[i].Y0));
            }
            heights.Sort();
            double medianH = heights[heights.Count / 2];

            List<string> paragraphs = new List<string>();
            StringBuilder cur = new StringBuilder(lines[0].Text);
            OcrLineBox prev = lines[0];

            for (int i = 1; i < lines.Count; i++)
            {
                OcrLineBox ln = lines[i];
                string text = ln.Text;
                if (string.IsNullOrEmpty(text)) continue;

                double lineH = Math.Max(1.0, ln.Y1 - ln.Y0);
                double prevH = Math.Max(1.0, prev.Y1 - prev.Y0);
                double avgH = (lineH + prevH) / 2.0;

                bool sameRow = Math.Abs(ln.Y0 - prev.Y0) < avgH * 0.45 && ln.X0 >= prev.X1 - avgH * 0.3;
                double vGap = ln.Y0 - prev.Y1;
                string curStr = cur.ToString();
                bool startsBullet = BulletRegex.IsMatch(text);
                bool endsHard = HardEndRegex.IsMatch(curStr);

                bool newPara = (!sameRow) && (
                    vGap > medianH * 0.85
                    || startsBullet
                    || (endsHard && (Math.Abs(ln.X0 - prev.X0) > medianH * 1.2 || vGap > medianH * 0.35))
                );

                if (newPara)
                {
                    paragraphs.Add(curStr);
                    cur.Clear();
                    cur.Append(text);
                }
                else
                {
                    char lastCh = curStr.Length > 0 ? curStr[curStr.Length - 1] : ' ';
                    char firstCh = text[0];

                    if (curStr.EndsWith("-") && curStr.Length >= 2 && char.IsLetter(curStr[curStr.Length - 2]) && char.IsLetter(firstCh))
                    {
                        cur.Length -= 1;
                        cur.Append(text);
                    }
                    else if (IsCjk(lastCh) && IsCjk(firstCh))
                    {
                        cur.Append(text);
                    }
                    else
                    {
                        cur.Append(' ');
                        cur.Append(text);
                    }
                }
                prev = ln;
            }

            if (cur.Length > 0) paragraphs.Add(cur.ToString());
            return string.Join(Environment.NewLine, paragraphs);
        }

        private static Bitmap PrepareForRapidOcr(Bitmap source, out int scale)
        {
            scale = 1;
            if (source.Height < 34 || source.Width < 90)
            {
                scale = (Math.Min(source.Width, source.Height) < 22) ? 3 : 2;
            }
            int newW = source.Width * scale;
            int newH = source.Height * scale;
            Bitmap rgb = new Bitmap(newW, newH, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(rgb))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(source, 0, 0, newW, newH);
            }
            return rgb;
        }

        private static OcrOutput RecognizeWithRapidOcr(Bitmap bitmap)
        {
            if (!IsRapidOcrAvailable())
            {
                throw new InvalidOperationException("未找到 ocr\\RapidOcrOnnx.exe 或 PP-OCRv4 模型文件");
            }

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string tempDir = Path.GetTempPath();
            bool useRelativeTemp = !IsPureAscii(tempDir);
            string stem = "st_ocr_" + Guid.NewGuid().ToString("N");
            string fileName = stem + ".png";
            string fullPath = useRelativeTemp
                ? Path.Combine(Path.Combine(baseDir, "ocr"), fileName)
                : Path.Combine(tempDir, fileName);
            string imgArg = useRelativeTemp ? (@"ocr\" + fileName) : fullPath;

            int scale;
            try
            {
                using (Bitmap prepared = PrepareForRapidOcr(bitmap, out scale))
                {
                    prepared.Save(fullPath, ImageFormat.Png);
                }

                int threads = Math.Max(2, Math.Min(4, Environment.ProcessorCount));
                string args = string.Format(
                    CultureInfo.InvariantCulture,
                    "--models \"ocr\\models\" --det \"ch_PP-OCRv4_det_infer.onnx\" --cls \"noop_cls.onnx\" --rec \"ch_PP-OCRv4_rec_infer.onnx\" --keys \"ppocr_keys_v1.txt\" --image \"{0}\" --numThread {1} --padding {2} --maxSideLen 1536 --boxScoreThresh 0.5 --boxThresh 0.3 --unClipRatio 1.8 --doAngle 0 --mostAngle 0",
                    imgArg,
                    threads,
                    RapidPadding);

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Path.Combine(baseDir, @"ocr\RapidOcrOnnx.exe");
                psi.Arguments = args;
                psi.WorkingDirectory = baseDir;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;

                string stdout;
                using (Process proc = Process.Start(psi))
                {
                    stdout = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit(20000);
                }

                Dictionary<int, OcrLineBox> boxesByIdx = new Dictionary<int, OcrLineBox>();
                Dictionary<int, string> textByIdx = new Dictionary<int, string>();

                string[] outLines = stdout.Replace("\r\n", "\n").Split('\n');
                for (int i = 0; i < outLines.Length; i++)
                {
                    string ln = outLines[i];
                    Match bm = TextBoxRegex.Match(ln);
                    if (bm.Success)
                    {
                        int idx = int.Parse(bm.Groups[1].Value, CultureInfo.InvariantCulture);
                        int x0 = int.Parse(bm.Groups[3].Value, CultureInfo.InvariantCulture);
                        int y0 = int.Parse(bm.Groups[4].Value, CultureInfo.InvariantCulture);
                        int x1 = int.Parse(bm.Groups[5].Value, CultureInfo.InvariantCulture);
                        int y1 = int.Parse(bm.Groups[6].Value, CultureInfo.InvariantCulture);
                        int x2 = int.Parse(bm.Groups[7].Value, CultureInfo.InvariantCulture);
                        int y2 = int.Parse(bm.Groups[8].Value, CultureInfo.InvariantCulture);
                        int x3 = int.Parse(bm.Groups[9].Value, CultureInfo.InvariantCulture);
                        int y3 = int.Parse(bm.Groups[10].Value, CultureInfo.InvariantCulture);

                        double minX = (Math.Min(Math.Min(x0, x1), Math.Min(x2, x3)) - RapidPadding) / (double)scale;
                        double maxX = (Math.Max(Math.Max(x0, x1), Math.Max(x2, x3)) - RapidPadding) / (double)scale;
                        double minY = (Math.Min(Math.Min(y0, y1), Math.Min(y2, y3)) - RapidPadding) / (double)scale;
                        double maxY = (Math.Max(Math.Max(y0, y1), Math.Max(y2, y3)) - RapidPadding) / (double)scale;

                        minX = Math.Max(0, Math.Min(bitmap.Width - 1, minX));
                        maxX = Math.Max(minX + 1, Math.Min(bitmap.Width, maxX));
                        minY = Math.Max(0, Math.Min(bitmap.Height - 1, minY));
                        maxY = Math.Max(minY + 1, Math.Min(bitmap.Height, maxY));

                        OcrLineBox box = new OcrLineBox();
                        box.X0 = minX;
                        box.Y0 = minY;
                        box.X1 = maxX;
                        box.Y1 = maxY;
                        boxesByIdx[idx] = box;
                        continue;
                    }

                    Match tm = TextLineRegex.Match(ln);
                    if (tm.Success)
                    {
                        int idx = int.Parse(tm.Groups[1].Value, CultureInfo.InvariantCulture);
                        textByIdx[idx] = tm.Groups[2].Value.Trim();
                    }
                }

                List<int> indices = new List<int>(textByIdx.Keys);
                indices.Sort();

                List<OcrLineBox> ordered = new List<OcrLineBox>();
                List<string> rawLines = new List<string>();
                for (int i = 0; i < indices.Count; i++)
                {
                    int idx = indices[i];
                    string txt = textByIdx[idx];
                    if (string.IsNullOrEmpty(txt)) continue;

                    OcrLineBox box;
                    if (!boxesByIdx.TryGetValue(idx, out box))
                    {
                        box = new OcrLineBox();
                        box.X0 = 0;
                        box.Y0 = i * 24;
                        box.X1 = bitmap.Width;
                        box.Y1 = box.Y0 + 20;
                    }
                    box.Text = txt;
                    ordered.Add(box);
                    rawLines.Add(txt);
                }

                OcrOutput output = new OcrOutput();
                output.Lines = ordered;
                output.RawText = string.Join(Environment.NewLine, rawLines);
                output.MergedText = MergeLines(ordered);
                output.EngineName = "RapidOCR PP-OCRv4";
                return output;
            }
            finally
            {
                // 清理临时图片及 RapidOcrOnnx.exe 自动生成的 *-result.txt / *-result.jpg
                string cleanDir = Path.GetDirectoryName(fullPath);
                try
                {
                    string[] leftover = Directory.GetFiles(cleanDir, stem + "*");
                    for (int i = 0; i < leftover.Length; i++)
                    {
                        try { File.Delete(leftover[i]); } catch { }
                    }
                }
                catch { }
            }
        }

        // ==================== Windows 原生 OCR（备用 / 可选） ====================

        private static Task<T> AsTask<T>(IAsyncOperation<T> op)
        {
            TaskCompletionSource<T> tcs = new TaskCompletionSource<T>();
            op.Completed = delegate(IAsyncOperation<T> info, AsyncStatus status)
            {
                if (status == AsyncStatus.Completed)
                {
                    tcs.TrySetResult(info.GetResults());
                }
                else if (status == AsyncStatus.Error)
                {
                    tcs.TrySetException(info.ErrorCode ?? new Exception("WinRT OCR operation failed."));
                }
                else
                {
                    tcs.TrySetCanceled();
                }
            };
            return tcs.Task;
        }

        private static string CleanWinOcrLine(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            string s = text.Trim();
            s = CjkSpaceRegex.Replace(s, "");
            s = CjkPunctSpaceLeftRegex.Replace(s, "");
            s = CjkPunctSpaceRightRegex.Replace(s, "");
            return s.Trim();
        }

        private static Bitmap PreprocessForWinOcr(Bitmap source, out int scale, out int pad)
        {
            scale = (source.Width < 300 || source.Height < 90) ? 3 : 2;
            pad = 20;
            int newW = source.Width * scale;
            int newH = source.Height * scale;
            Color bg = source.GetPixel(0, 0);
            Bitmap canvas = new Bitmap(newW + pad * 2, newH + pad * 2, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.Clear(bg);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(source, pad, pad, newW, newH);
            }
            return canvas;
        }

        private static async Task<OcrOutput> RecognizeWithWindowsOcrAsync(Bitmap bitmap)
        {
            OcrEngine engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null)
            {
                IReadOnlyList<Language> langs = OcrEngine.AvailableRecognizerLanguages;
                if (langs != null && langs.Count > 0)
                {
                    engine = OcrEngine.TryCreateFromLanguage(langs[0]);
                }
            }
            if (engine == null)
            {
                throw new InvalidOperationException("当前系统未安装 Windows OCR 语言包。");
            }

            int scale;
            int pad;
            using (Bitmap prepared = PreprocessForWinOcr(bitmap, out scale, out pad))
            using (MemoryStream ms = new MemoryStream())
            {
                prepared.Save(ms, ImageFormat.Png);
                byte[] bytes = ms.ToArray();

                InMemoryRandomAccessStream ras = new InMemoryRandomAccessStream();
                DataWriter writer = new DataWriter(ras);
                writer.WriteBytes(bytes);
                await AsTask(writer.StoreAsync()).ConfigureAwait(false);
                ras.Seek(0);

                BitmapDecoder decoder = await AsTask(BitmapDecoder.CreateAsync(ras)).ConfigureAwait(false);
                SoftwareBitmap sbmp = await AsTask(decoder.GetSoftwareBitmapAsync()).ConfigureAwait(false);
                OcrResult res = await AsTask(engine.RecognizeAsync(sbmp)).ConfigureAwait(false);

                List<OcrLineBox> boxes = new List<OcrLineBox>();
                List<string> rawLines = new List<string>();
                if (res != null && res.Lines != null)
                {
                    for (int i = 0; i < res.Lines.Count; i++)
                    {
                        OcrLine line = res.Lines[i];
                        string cleaned = CleanWinOcrLine(line.Text);
                        if (cleaned.Length == 0) continue;

                        double x0 = double.MaxValue, y0 = double.MaxValue;
                        double x1 = 0, y1 = 0;
                        if (line.Words != null && line.Words.Count > 0)
                        {
                            for (int w = 0; w < line.Words.Count; w++)
                            {
                                var r = line.Words[w].BoundingRect;
                                if (r.X < x0) x0 = r.X;
                                if (r.Y < y0) y0 = r.Y;
                                if (r.X + r.Width > x1) x1 = r.X + r.Width;
                                if (r.Y + r.Height > y1) y1 = r.Y + r.Height;
                            }
                            x0 = Math.Max(0, (x0 - pad) / scale);
                            y0 = Math.Max(0, (y0 - pad) / scale);
                            x1 = Math.Min(bitmap.Width, (x1 - pad) / scale);
                            y1 = Math.Min(bitmap.Height, (y1 - pad) / scale);
                        }
                        else
                        {
                            x0 = 0; y0 = i * 24; x1 = bitmap.Width; y1 = y0 + 20;
                        }

                        OcrLineBox box = new OcrLineBox();
                        box.Text = cleaned;
                        box.X0 = x0;
                        box.Y0 = y0;
                        box.X1 = Math.Max(x0 + 1, x1);
                        box.Y1 = Math.Max(y0 + 1, y1);
                        boxes.Add(box);
                        rawLines.Add(cleaned);
                    }
                }

                OcrOutput output = new OcrOutput();
                output.Lines = boxes;
                output.RawText = string.Join(Environment.NewLine, rawLines);
                output.MergedText = MergeLines(boxes);
                output.EngineName = "Windows OCR";
                return output;
            }
        }

        public static Task<OcrOutput> RecognizeAsync(Bitmap bitmap, string preferredEngine)
        {
            string mode = string.IsNullOrEmpty(preferredEngine) ? "rapidocr" : preferredEngine;
            if (mode == "windows")
            {
                return RecognizeWithWindowsOcrAsync(bitmap);
            }

            return Task.Run(delegate()
            {
                try
                {
                    return RecognizeWithRapidOcr(bitmap);
                }
                catch
                {
                    return RecognizeWithWindowsOcrAsync(bitmap).GetAwaiter().GetResult();
                }
            });
        }
    }
}
