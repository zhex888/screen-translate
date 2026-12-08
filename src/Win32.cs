using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ScreenTranslate
{
    public static class Win32
    {
        public const int WM_HOTKEY = 0x0312;
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;
        public const uint MOD_NOREPEAT = 0x4000;

        private static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern bool DestroyIcon(IntPtr handle);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("psapi.dll")]
        private static extern bool EmptyWorkingSet(IntPtr hProcess);

        public static void TrimMemory()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                EmptyWorkingSet(GetCurrentProcess());
            }
            catch { }
        }

        public static void EnableDpiAwareness()
        {
            try
            {
                if (!SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2))
                {
                    SetProcessDPIAware();
                }
            }
            catch
            {
                try { SetProcessDPIAware(); } catch { }
            }
        }

        private static readonly Dictionary<string, uint> SpecialKeys = CreateSpecialKeys();

        private static Dictionary<string, uint> CreateSpecialKeys()
        {
            Dictionary<string, uint> map = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
            map["SPACE"] = 0x20;
            map["TAB"] = 0x09;
            map["ENTER"] = 0x0D;
            map["RETURN"] = 0x0D;
            map["ESC"] = 0x1B;
            map["ESCAPE"] = 0x1B;
            map["BACKSPACE"] = 0x08;
            map["DELETE"] = 0x2E;
            map["DEL"] = 0x2E;
            map["INSERT"] = 0x2D;
            map["INS"] = 0x2D;
            map["HOME"] = 0x24;
            map["END"] = 0x23;
            map["PAGEUP"] = 0x21;
            map["PAGEDOWN"] = 0x22;
            map["UP"] = 0x26;
            map["DOWN"] = 0x28;
            map["LEFT"] = 0x25;
            map["RIGHT"] = 0x27;
            map["PRINTSCREEN"] = 0x2C;
            map["PRTSC"] = 0x2C;
            map["`"] = 0xC0;
            map["-"] = 0xBD;
            map["="] = 0xBB;
            map["["] = 0xDB;
            map["]"] = 0xDD;
            map["\\"] = 0xDC;
            map[";"] = 0xBA;
            map["'"] = 0xDE;
            map[","] = 0xBC;
            map["."] = 0xBE;
            map["/"] = 0xBF;
            for (int i = 1; i <= 24; i++)
            {
                map["F" + i] = (uint)(0x6F + i);
            }
            return map;
        }

        public static bool TryParseHotkey(string hotkeyText, out uint modifiers, out uint vk, out string error)
        {
            modifiers = 0;
            vk = 0;
            error = "";
            if (string.IsNullOrWhiteSpace(hotkeyText))
            {
                return true;
            }

            string[] parts = hotkeyText.Split('+');
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i].Trim();
                if (part.Length == 0) continue;
                string upper = part.ToUpperInvariant();

                if (upper == "CTRL" || upper == "CONTROL")
                {
                    modifiers |= MOD_CONTROL;
                }
                else if (upper == "ALT")
                {
                    modifiers |= MOD_ALT;
                }
                else if (upper == "SHIFT")
                {
                    modifiers |= MOD_SHIFT;
                }
                else if (upper == "WIN" || upper == "META")
                {
                    modifiers |= MOD_WIN;
                }
                else
                {
                    if (vk != 0)
                    {
                        error = "快捷键包含多个主键: " + hotkeyText;
                        return false;
                    }
                    if (upper.Length == 1 && ((upper[0] >= 'A' && upper[0] <= 'Z') || (upper[0] >= '0' && upper[0] <= '9')))
                    {
                        vk = (uint)upper[0];
                    }
                    else
                    {
                        uint mapped;
                        if (SpecialKeys.TryGetValue(upper, out mapped))
                        {
                            vk = mapped;
                        }
                        else
                        {
                            error = "不支持的按键: " + part;
                            return false;
                        }
                    }
                }
            }

            if (vk == 0)
            {
                error = "快捷键缺少主键: " + hotkeyText;
                return false;
            }
            return true;
        }
    }

    public sealed class GlobalHotkeyHost : NativeWindow, IDisposable
    {
        private int _nextId = 1001;
        private readonly Dictionary<int, string> _idToName = new Dictionary<int, string>();
        private readonly Dictionary<string, int> _nameToId = new Dictionary<string, int>();

        public event Action<string> HotkeyPressed;

        public GlobalHotkeyHost()
        {
            CreateHandle(new CreateParams());
        }

        public bool Register(string name, string hotkeyText, out string error)
        {
            Unregister(name);
            error = "";
            if (string.IsNullOrWhiteSpace(hotkeyText))
            {
                return true;
            }

            uint mods;
            uint vk;
            if (!Win32.TryParseHotkey(hotkeyText, out mods, out vk, out error))
            {
                return false;
            }

            int id = _nextId++;
            bool ok = Win32.RegisterHotKey(Handle, id, mods | Win32.MOD_NOREPEAT, vk);
            if (!ok)
            {
                error = string.Format("快捷键 {0} 注册失败，可能已被其他程序占用", hotkeyText);
                return false;
            }

            _idToName[id] = name;
            _nameToId[name] = id;
            return true;
        }

        public void Unregister(string name)
        {
            int id;
            if (_nameToId.TryGetValue(name, out id))
            {
                _nameToId.Remove(name);
                _idToName.Remove(id);
                Win32.UnregisterHotKey(Handle, id);
            }
        }

        public void UnregisterAll()
        {
            List<string> names = new List<string>(_nameToId.Keys);
            for (int i = 0; i < names.Count; i++)
            {
                Unregister(names[i]);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Win32.WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                string name;
                if (_idToName.TryGetValue(id, out name))
                {
                    Action<string> handler = HotkeyPressed;
                    if (handler != null)
                    {
                        handler(name);
                    }
                }
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            UnregisterAll();
            if (Handle != IntPtr.Zero)
            {
                DestroyHandle();
            }
        }
    }
}
