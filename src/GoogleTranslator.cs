using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ScreenTranslate
{
    public class LanguageItem
    {
        public string Code { get; set; }
        public string Name { get; set; }

        public LanguageItem(string code, string name)
        {
            Code = code;
            Name = name;
        }

        public override string ToString()
        {
            return Name;
        }
    }

    public class TranslationOutput
    {
        public string TranslatedText { get; set; }
        public string DetectedLang { get; set; }
        public string TargetLang { get; set; }
    }

    public class GoogleTranslator
    {
        private const string Endpoint = "https://translate.googleapis.com/translate_a/single";
        private const int MaxChunkChars = 3200;

        public static readonly LanguageItem[] SourceLanguages = new LanguageItem[]
        {
            new LanguageItem("auto", "自动检测"),
            new LanguageItem("en", "英语"),
            new LanguageItem("zh-CN", "简体中文"),
            new LanguageItem("zh-TW", "繁體中文"),
            new LanguageItem("ja", "日语"),
            new LanguageItem("ko", "韩语"),
            new LanguageItem("fr", "法语"),
            new LanguageItem("de", "德语"),
            new LanguageItem("es", "西班牙语"),
            new LanguageItem("ru", "俄语"),
            new LanguageItem("pt", "葡萄牙语"),
            new LanguageItem("it", "意大利语"),
            new LanguageItem("ar", "阿拉伯语"),
            new LanguageItem("vi", "越南语"),
            new LanguageItem("th", "泰语"),
        };

        public static readonly LanguageItem[] TargetLanguages = BuildTargetLanguages();

        private static LanguageItem[] BuildTargetLanguages()
        {
            List<LanguageItem> list = new List<LanguageItem>();
            for (int i = 0; i < SourceLanguages.Length; i++)
            {
                if (SourceLanguages[i].Code != "auto")
                {
                    list.Add(SourceLanguages[i]);
                }
            }
            return list.ToArray();
        }

        public static string GetLanguageName(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            for (int i = 0; i < SourceLanguages.Length; i++)
            {
                if (string.Equals(SourceLanguages[i].Code, code, StringComparison.OrdinalIgnoreCase))
                {
                    return SourceLanguages[i].Name;
                }
            }
            string norm = NormalizeLang(code);
            for (int i = 0; i < SourceLanguages.Length; i++)
            {
                if (string.Equals(SourceLanguages[i].Code, norm, StringComparison.OrdinalIgnoreCase))
                {
                    return SourceLanguages[i].Name;
                }
            }
            return code;
        }

        private readonly string _proxy;

        static GoogleTranslator()
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
            }
            catch
            {
                // Fallback if OS uses default TLS
            }
        }

        public GoogleTranslator(string proxy)
        {
            _proxy = proxy != null ? proxy.Trim() : "";
        }

        private static string NormalizeLang(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            string c = code.ToLowerInvariant();
            if (c == "zh" || c == "zh-cn" || c == "zh-hans" || c == "zh-sg") return "zh-CN";
            if (c == "zh-tw" || c == "zh-hant" || c == "zh-hk") return "zh-TW";
            return c;
        }

        private static List<string> SplitChunks(string text)
        {
            List<string> chunks = new List<string>();
            if (text.Length <= MaxChunkChars)
            {
                chunks.Add(text);
                return chunks;
            }

            string[] paragraphs = text.Replace("\r\n", "\n").Split('\n');
            StringBuilder current = new StringBuilder();
            for (int i = 0; i < paragraphs.Length; i++)
            {
                string para = paragraphs[i];
                if (para.Length > MaxChunkChars)
                {
                    if (current.Length > 0)
                    {
                        chunks.Add(current.ToString());
                        current.Clear();
                    }
                    string[] sentences = Regex.Split(para, @"(?<=[。！？.!?])\s*");
                    StringBuilder buf = new StringBuilder();
                    for (int s = 0; s < sentences.Length; s++)
                    {
                        string seg = sentences[s];
                        if (string.IsNullOrEmpty(seg)) continue;
                        if (buf.Length + seg.Length + 1 <= MaxChunkChars)
                        {
                            if (buf.Length > 0) buf.Append(' ');
                            buf.Append(seg);
                        }
                        else
                        {
                            if (buf.Length > 0)
                            {
                                chunks.Add(buf.ToString());
                                buf.Clear();
                            }
                            while (seg.Length > MaxChunkChars)
                            {
                                chunks.Add(seg.Substring(0, MaxChunkChars));
                                seg = seg.Substring(MaxChunkChars);
                            }
                            buf.Append(seg);
                        }
                    }
                    if (buf.Length > 0) chunks.Add(buf.ToString());
                    continue;
                }

                int added = para.Length + (current.Length > 0 ? 1 : 0);
                if (current.Length + added > MaxChunkChars && current.Length > 0)
                {
                    chunks.Add(current.ToString());
                    current.Clear();
                }
                if (current.Length > 0) current.Append('\n');
                current.Append(para);
            }

            if (current.Length > 0) chunks.Add(current.ToString());
            return chunks;
        }

        private void TranslateSingle(string text, string sourceLang, string targetLang, out string translated, out string detected)
        {
            string baseQuery = string.Format(
                "client=gtx&sl={0}&tl={1}&dt=t",
                Uri.EscapeDataString(sourceLang),
                Uri.EscapeDataString(targetLang));

            HttpWebRequest req;
            if (text.Length > 900)
            {
                req = (HttpWebRequest)WebRequest.Create(Endpoint + "?" + baseQuery);
                req.Method = "POST";
                req.ContentType = "application/x-www-form-urlencoded; charset=utf-8";
                byte[] postBytes = Encoding.UTF8.GetBytes("q=" + Uri.EscapeDataString(text));
                req.ContentLength = postBytes.Length;
                ConfigureRequest(req);
                using (Stream reqStream = req.GetRequestStream())
                {
                    reqStream.Write(postBytes, 0, postBytes.Length);
                }
            }
            else
            {
                string fullUrl = Endpoint + "?" + baseQuery + "&q=" + Uri.EscapeDataString(text);
                req = (HttpWebRequest)WebRequest.Create(fullUrl);
                req.Method = "GET";
                ConfigureRequest(req);
            }

            string body;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream stream = resp.GetResponseStream())
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
            {
                body = reader.ReadToEnd();
            }

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            object rootObj = serializer.DeserializeObject(body);
            object[] root = rootObj as object[];

            StringBuilder sb = new StringBuilder();
            detected = sourceLang;
            if (root != null)
            {
                object[] segments = root.Length > 0 ? root[0] as object[] : null;
                if (segments != null)
                {
                    for (int i = 0; i < segments.Length; i++)
                    {
                        object[] seg = segments[i] as object[];
                        if (seg != null && seg.Length > 0 && seg[0] != null)
                        {
                            sb.Append(seg[0].ToString());
                        }
                    }
                }
                if (root.Length > 2 && root[2] is string)
                {
                    detected = (string)root[2];
                }
            }

            translated = sb.ToString();
        }

        private void ConfigureRequest(HttpWebRequest req)
        {
            req.Timeout = 12000;
            req.ReadWriteTimeout = 12000;
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
            if (!string.IsNullOrEmpty(_proxy))
            {
                req.Proxy = new WebProxy(_proxy);
            }
        }

        public TranslationOutput Translate(
            string text,
            string sourceLang,
            string targetLang,
            bool autoSwapSameLang,
            string fallbackTargetLang)
        {
            string cleaned = text != null ? text.Trim() : "";
            if (cleaned.Length == 0)
            {
                TranslationOutput empty = new TranslationOutput();
                empty.TranslatedText = "";
                empty.DetectedLang = sourceLang;
                empty.TargetLang = targetLang;
                return empty;
            }

            List<string> chunks = SplitChunks(cleaned);
            List<string> translatedParts = new List<string>();
            string detectedLang = sourceLang;

            for (int i = 0; i < chunks.Count; i++)
            {
                string part;
                string det;
                TranslateSingle(chunks[i], sourceLang, targetLang, out part, out det);
                if (i == 0 && !string.IsNullOrEmpty(det))
                {
                    detectedLang = det;
                }
                translatedParts.Add(part);
            }

            if (autoSwapSameLang
                && sourceLang == "auto"
                && !string.IsNullOrEmpty(detectedLang)
                && NormalizeLang(detectedLang) == NormalizeLang(targetLang)
                && NormalizeLang(fallbackTargetLang) != NormalizeLang(targetLang))
            {
                return Translate(cleaned, detectedLang, fallbackTargetLang, false, fallbackTargetLang);
            }

            TranslationOutput result = new TranslationOutput();
            result.TranslatedText = string.Join(Environment.NewLine, translatedParts);
            result.DetectedLang = string.IsNullOrEmpty(detectedLang) ? sourceLang : detectedLang;
            result.TargetLang = targetLang;
            return result;
        }

        public Task<TranslationOutput> TranslateAsync(
            string text,
            string sourceLang,
            string targetLang,
            bool autoSwapSameLang,
            string fallbackTargetLang)
        {
            return Task.Run(delegate()
            {
                return Translate(text, sourceLang, targetLang, autoSwapSameLang, fallbackTargetLang);
            });
        }
    }
}
