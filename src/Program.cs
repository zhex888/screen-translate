using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ScreenTranslate
{
    static class Program
    {
        private const string MutexName = "Global\\ScreenTranslate_Google_OCR_Native_v1";

        [STAThread]
        static void Main(string[] args)
        {
            Win32.EnableDpiAwareness();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show(
                        "截图翻译已经在后台运行啦！\n请查看右下角系统托盘图标，或直接按快捷键 Alt+Q 开始截图。",
                        "截图翻译",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                bool silent = false;
                if (args != null)
                {
                    for (int i = 0; i < args.Length; i++)
                    {
                        if (string.Equals(args[i], "--silent", StringComparison.OrdinalIgnoreCase))
                        {
                            silent = true;
                        }
                    }
                }

                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
                {
                    LogError(e.Exception);
                    MessageBox.Show(
                        "运行遇到异常：\n" + e.Exception.Message,
                        "截图翻译 - 错误",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                };

                Application.Run(new TrayAppContext(silent));
            }
        }

        private static void LogError(Exception ex)
        {
            try
            {
                string logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.log");
                File.AppendAllText(
                    logPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + ex.ToString() + Environment.NewLine + Environment.NewLine,
                    Encoding.UTF8);
            }
            catch { }
        }
    }
}
