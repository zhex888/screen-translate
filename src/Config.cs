using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace ScreenTranslate
{
    public class AppConfig
    {
        public string HotkeyTranslate { get; set; }
        public string HotkeyOcr { get; set; }
        public string SourceLang { get; set; }
        public string TargetLang { get; set; }
        public bool AutoSwapSameLang { get; set; }
        public string FallbackTargetLang { get; set; }
        public bool MergeLines { get; set; }
        public bool InstantMode { get; set; }
        public bool AutoCopyOcr { get; set; }
        public bool AutoCopyTranslation { get; set; }
        public bool AlwaysOnTop { get; set; }
        public string Proxy { get; set; }
        public string OcrEngine { get; set; }
        public bool OverlayTranslateMode { get; set; }

        public AppConfig()
        {
            HotkeyTranslate = "Alt+Q";
            HotkeyOcr = "Alt+W";
            SourceLang = "auto";
            TargetLang = "zh-CN";
            AutoSwapSameLang = true;
            FallbackTargetLang = "en";
            MergeLines = true;
            InstantMode = true;
            AutoCopyOcr = false;
            AutoCopyTranslation = false;
            AlwaysOnTop = true;
            Proxy = "";
            OcrEngine = "rapidocr";
            OverlayTranslateMode = true;
        }

        public static string DefaultPath
        {
            get
            {
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
            }
        }

        public static AppConfig Load(string path)
        {
            string file = string.IsNullOrEmpty(path) ? DefaultPath : path;
            if (!File.Exists(file))
            {
                AppConfig fresh = new AppConfig();
                fresh.Save(file);
                return fresh;
            }

            try
            {
                string json = File.ReadAllText(file, Encoding.UTF8);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                AppConfig cfg = serializer.Deserialize<AppConfig>(json);
                if (cfg == null)
                {
                    return new AppConfig();
                }
                if (string.IsNullOrEmpty(cfg.SourceLang)) cfg.SourceLang = "auto";
                if (string.IsNullOrEmpty(cfg.TargetLang)) cfg.TargetLang = "zh-CN";
                if (string.IsNullOrEmpty(cfg.FallbackTargetLang)) cfg.FallbackTargetLang = "en";
                if (cfg.Proxy == null) cfg.Proxy = "";
                if (string.IsNullOrEmpty(cfg.OcrEngine)) cfg.OcrEngine = "rapidocr";
                // 旧版 config.json 没有 OverlayTranslateMode 字段时默认开启原图覆盖翻译
                if (!json.Contains("OverlayTranslateMode")) cfg.OverlayTranslateMode = true;
                return cfg;
            }
            catch
            {
                return new AppConfig();
            }
        }

        public void Save(string path)
        {
            string file = string.IsNullOrEmpty(path) ? DefaultPath : path;
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                string json = serializer.Serialize(this);
                File.WriteAllText(file, json, Encoding.UTF8);
            }
            catch
            {
                // Ignore disk write failure on read-only folders
            }
        }
    }
}
