using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace MouseLens
{
    internal static class Native
    {
        public const int WM_HOTKEY = 0x0312;
        public const int WM_MOUSEWHEEL = 0x020A;
        public const int WM_RBUTTONDOWN = 0x0204;
        public const int WM_RBUTTONUP = 0x0205;
        public const int VK_RBUTTON = 0x02;
        public const int WM_KEYDOWN = 0x0100;
        public const int WM_KEYUP = 0x0101;
        public const int WM_SYSKEYDOWN = 0x0104;
        public const int WM_SYSKEYUP = 0x0105;
        public const int WM_MOUSEACTIVATE = 0x0021;
        public const int WM_NCHITTEST = 0x0084;

        public const int WM_APP = 0x8000;
        public const int WM_APP_ZOOM = WM_APP + 10;
        public const int WM_APP_OPEN_SETTINGS = WM_APP + 11;
        public const int WM_APP_OPEN_HELP = WM_APP + 12;
        public const int WM_APP_HOTKEY = WM_APP + 13;

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;
        public const uint MOD_NOREPEAT = 0x4000;

        // Side-specific modifier bits (stored in settings) so left/right Alt, Ctrl, Shift, Win can be told apart.
        public const uint MOD_LALT = 0x0100;
        public const uint MOD_RALT = 0x0200;
        public const uint MOD_LCONTROL = 0x0400;
        public const uint MOD_RCONTROL = 0x0800;
        public const uint MOD_LSHIFT = 0x1000;
        public const uint MOD_RSHIFT = 0x2000;
        public const uint MOD_LWIN = 0x4000;
        public const uint MOD_RWIN = 0x8000;

        public const int VK_CONTROL = 0x11;
        public const int VK_MENU = 0x12;
        public const int VK_LSHIFT = 0xA0;
        public const int VK_RSHIFT = 0xA1;
        public const int VK_LCONTROL = 0xA2;
        public const int VK_RCONTROL = 0xA3;
        public const int VK_LMENU = 0xA4;
        public const int VK_RMENU = 0xA5;
        public const int VK_LWIN = 0x5B;
        public const int VK_RWIN = 0x5C;
        public const int VK_OEM_PLUS = 0xBB;
        public const int VK_OEM_MINUS = 0xBD;
        public const int VK_ADD = 0x6B;
        public const int VK_SUBTRACT = 0x6D;

        public const int WH_KEYBOARD_LL = 13;
        public const int WH_MOUSE_LL = 14;

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_FRAMECHANGED = 0x0020;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const int GWL_EXSTYLE = -20;
        public const int HTTRANSPARENT = -1;
        public const int HTCLIENT = 1;
        public const int WM_SETCURSOR = 0x0020;
        public const int WM_LBUTTONDOWN = 0x0201;
        public const int WM_LBUTTONUP = 0x0202;
        public const int WM_MOUSEMOVE = 0x0200;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        public const int SW_HIDE = 0;
        public const int SW_SHOWNOACTIVATE = 4;

        public const int MONITOR_DEFAULTTONEAREST = 2;
        public const int ULW_ALPHA = 2;
        public const int SRCCOPY = 0x00CC0020;

        public const int WS_POPUP = unchecked((int)0x80000000);
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        public const string MessageWindowTitle = "MouseLens.MessageWindow.7f3c9a";
        public const string LensWindowTitle = "MouseLens.LensWindow.7f3c9a";

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;

            public int Width { get { return Right - Left; } }
            public int Height { get { return Bottom - Top; } }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE
        {
            public int cx;
            public int cy;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSG
        {
            public IntPtr hwnd;
            public uint message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public POINT pt;
            public uint lPrivate;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        public const uint DIB_RGB_COLORS = 0;
        public const uint BI_RGB = 0;
        public const uint WDA_NONE = 0x00000000;
        // Makes the lens window invisible to BitBlt/screen-capture APIs while still visible on screen,
        // so grabbing the desktop around the cursor never captures the lens itself (no feedback loop).
        public const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

        public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("shcore.dll")]
        public static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(
            IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll", SetLastError = true)]
        public static extern bool BitBlt(
            IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight,
            IntPtr hdcSrc, int nXSrc, int nYSrc, int dwRop);

        [DllImport("gdi32.dll", SetLastError = true)]
        public static extern IntPtr CreateDIBSection(
            IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint usage, out IntPtr bits, IntPtr hSection, uint offset);

        [DllImport("gdi32.dll", SetLastError = true)]
        public static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll", SetLastError = true)]
        public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

        [DllImport("gdi32.dll", SetLastError = true)]
        public static extern bool DeleteObject(IntPtr obj);

        [DllImport("gdi32.dll", SetLastError = true)]
        public static extern bool DeleteDC(IntPtr hdc);

        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
        public static extern void CopyMemory(IntPtr dest, IntPtr src, UIntPtr length);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetCapture(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SetCursor(IntPtr hCursor);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(
            IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool PeekMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

        [DllImport("user32.dll")]
        public static extern bool TranslateMessage(ref MSG lpMsg);

        [DllImport("user32.dll")]
        public static extern IntPtr DispatchMessage(ref MSG lpMsg);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool PostThreadMessage(uint idThread, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        public const int WM_QUIT = 0x0012;
        public const uint PM_NOREMOVE = 0x0000;

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        public static extern short GetKeyState(int vKey);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool PostMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        public const int DWMWA_CLOAKED = 14;

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hWnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        public static IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex)
        {
            if (IntPtr.Size == 8)
            {
                return GetWindowLongPtr64(hWnd, nIndex);
            }
            return new IntPtr(GetWindowLong32(hWnd, nIndex));
        }

        public static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
        {
            if (IntPtr.Size == 8)
            {
                return SetWindowLongPtr64(hWnd, nIndex, dwNewLong);
            }
            return new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));
        }
    }

    /// <summary>
    /// Thin NativeWindow wrapper that lets us create a plain top-level STATIC window
    /// with arbitrary extended styles (layered / click-through lens, or hidden message sink).
    /// </summary>
    internal class RawWindow : NativeWindow
    {
        public delegate bool RawMessageHandler(ref Message m);
        public RawMessageHandler Handler;

        public RawWindow(string caption, uint style, uint exStyle, int x, int y, int width, int height)
        {
            CreateParams cp = new CreateParams();
            cp.Caption = caption;
            cp.ClassName = "STATIC";
            cp.Style = unchecked((int)style);
            cp.ExStyle = unchecked((int)exStyle);
            cp.X = x;
            cp.Y = y;
            cp.Width = width;
            cp.Height = height;
            cp.Parent = IntPtr.Zero;
            CreateHandle(cp);
        }

        protected override void WndProc(ref Message m)
        {
            if (Handler != null && Handler(ref m))
            {
                return;
            }
            base.WndProc(ref m);
        }
    }

    internal static class UiDpi
    {
        /// <summary>DPI scale (1.0 at 96 DPI) of the monitor currently under the cursor.</summary>
        public static float GetScaleForCursorMonitor()
        {
            Native.POINT cursor;
            if (Native.GetCursorPos(out cursor))
            {
                IntPtr monitor = Native.MonitorFromPoint(cursor, Native.MONITOR_DEFAULTTONEAREST);
                uint dpiX = 0;
                uint dpiY = 0;
                if (monitor != IntPtr.Zero)
                {
                    try
                    {
                        if (Native.GetDpiForMonitor(monitor, 0, out dpiX, out dpiY) == 0 && dpiX > 0)
                        {
                            float scale = dpiX / 96f;
                            if (scale >= 0.5f && scale <= 6f) return scale;
                        }
                    }
                    catch
                    {
                    }
                }
            }
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                float fallback = g.DpiX / 96f;
                if (fallback < 0.5f) fallback = 1f;
                return fallback;
            }
        }
    }

    internal static class HotkeyUtil
    {
        public static bool IsModifierKey(int vk)
        {
            switch (vk)
            {
                case 0x10: // Shift
                case 0x11: // Control
                case 0x12: // Alt
                case 0x5B: // LWin
                case 0x5C: // RWin
                case 0xA0:
                case 0xA1:
                case 0xA2:
                case 0xA3:
                case 0xA4:
                case 0xA5:
                    return true;
                default:
                    return false;
            }
        }

        public static bool IsFunctionKey(int vk)
        {
            return vk >= 0x70 && vk <= 0x87;
        }

        public static int CountModifiers(uint mods)
        {
            int count = 0;
            if ((mods & (Native.MOD_CONTROL | Native.MOD_LCONTROL | Native.MOD_RCONTROL)) != 0) count++;
            if ((mods & (Native.MOD_ALT | Native.MOD_LALT | Native.MOD_RALT)) != 0) count++;
            if ((mods & (Native.MOD_SHIFT | Native.MOD_LSHIFT | Native.MOD_RSHIFT)) != 0) count++;
            if ((mods & (Native.MOD_WIN | Native.MOD_LWIN | Native.MOD_RWIN)) != 0) count++;
            return count;
        }

        // Legacy settings stored only generic bits (MOD_ALT...); migrate them to concrete sides.
        // Alt defaults to the right key because it is requested as the preferred comfortable hotkey.
        public static uint NormalizeMods(uint mods)
        {
            uint result = mods & ~(Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT | Native.MOD_WIN);
            bool hasCtrlSide = (mods & (Native.MOD_LCONTROL | Native.MOD_RCONTROL)) != 0;
            bool hasAltSide = (mods & (Native.MOD_LALT | Native.MOD_RALT)) != 0;
            bool hasShiftSide = (mods & (Native.MOD_LSHIFT | Native.MOD_RSHIFT)) != 0;
            bool hasWinSide = (mods & (Native.MOD_LWIN | Native.MOD_RWIN)) != 0;

            if (!hasCtrlSide && (mods & Native.MOD_CONTROL) != 0) result |= Native.MOD_LCONTROL;
            if (!hasAltSide && (mods & Native.MOD_ALT) != 0) result |= Native.MOD_RALT;
            if (!hasShiftSide && (mods & Native.MOD_SHIFT) != 0) result |= Native.MOD_LSHIFT;
            if (!hasWinSide && (mods & Native.MOD_WIN) != 0) result |= Native.MOD_LWIN;
            return result;
        }

        public static bool IsAllowed(uint mods, int vk)
        {
            if (vk <= 0 || IsModifierKey(vk))
            {
                return false;
            }
            // Two-key combinations only: exactly one modifier (Ctrl / Alt / Shift / Win) + one other key.
            return CountModifiers(mods) == 1;
        }

        public static string Format(uint mods, int vk, bool spaces)
        {
            List<string> parts = new List<string>();
            if ((mods & (Native.MOD_RCONTROL | Native.MOD_LCONTROL | Native.MOD_CONTROL)) != 0)
            {
                if ((mods & Native.MOD_RCONTROL) != 0) parts.Add("右 Ctrl");
                else if ((mods & Native.MOD_LCONTROL) != 0) parts.Add("左 Ctrl");
                else parts.Add("Ctrl");
            }
            if ((mods & (Native.MOD_RALT | Native.MOD_LALT | Native.MOD_ALT)) != 0)
            {
                if ((mods & Native.MOD_RALT) != 0) parts.Add("右 Alt");
                else if ((mods & Native.MOD_LALT) != 0) parts.Add("左 Alt");
                else parts.Add("Alt");
            }
            if ((mods & (Native.MOD_RSHIFT | Native.MOD_LSHIFT | Native.MOD_SHIFT)) != 0)
            {
                if ((mods & Native.MOD_RSHIFT) != 0) parts.Add("右 Shift");
                else if ((mods & Native.MOD_LSHIFT) != 0) parts.Add("左 Shift");
                else parts.Add("Shift");
            }
            if ((mods & (Native.MOD_RWIN | Native.MOD_LWIN | Native.MOD_WIN)) != 0)
            {
                if ((mods & Native.MOD_RWIN) != 0) parts.Add("右 Win");
                else if ((mods & Native.MOD_LWIN) != 0) parts.Add("左 Win");
                else parts.Add("Win");
            }
            parts.Add(KeyName(vk));
            return string.Join(spaces ? " + " : "+", parts.ToArray());
        }

        private static bool IsDown(int vk)
        {
            // GetAsyncKeyState misses right-Alt in some layouts; GetKeyState reflects the UI thread's
            // message-queue modifier state and catches it reliably.
            return (Native.GetAsyncKeyState(vk) & 0x8000) != 0 || (Native.GetKeyState(vk) & 0x8000) != 0;
        }

        private static volatile uint _liveModifiers;

        // Side-specific modifier state tracked by the always-on keyboard hook. Settings input boxes
        // read this because polling APIs are unreliable for right Alt / AltGr.
        public static uint LiveModifiers
        {
            get { return _liveModifiers; }
        }

        public static void ResetLiveModifiers()
        {
            _liveModifiers = 0;
        }

        public static void UpdateLiveModifier(uint bit, bool down)
        {
            if (down) _liveModifiers |= bit;
            else _liveModifiers &= ~bit;
        }

        public static uint GetLiveModifiers()
        {
            uint mods = _liveModifiers;
            // AltGr keyboards/apps report right Alt together with a synthetic left Ctrl;
            // treat that as right Alt alone so right-Alt hotkeys still match.
            if ((mods & Native.MOD_RALT) != 0 && (mods & Native.MOD_LCONTROL) != 0 &&
                (mods & ~(Native.MOD_RALT | Native.MOD_LCONTROL)) == 0)
            {
                mods = Native.MOD_RALT;
            }
            return mods;
        }

        // Current physical modifier state with left/right sides.
        public static uint GetPhysicalModifiers()
        {
            uint mods = 0;
            if (IsDown(Native.VK_LCONTROL)) mods |= Native.MOD_LCONTROL;
            if (IsDown(Native.VK_RCONTROL)) mods |= Native.MOD_RCONTROL;
            if (IsDown(Native.VK_LMENU)) mods |= Native.MOD_LALT;
            if (IsDown(Native.VK_RMENU)) mods |= Native.MOD_RALT;
            if (IsDown(Native.VK_LSHIFT)) mods |= Native.MOD_LSHIFT;
            if (IsDown(Native.VK_RSHIFT)) mods |= Native.MOD_RSHIFT;
            if (IsDown(Native.VK_LWIN)) mods |= Native.MOD_LWIN;
            if (IsDown(Native.VK_RWIN)) mods |= Native.MOD_RWIN;

            // AltGr keyboards/apps report right Alt together with a synthetic left Ctrl;
            // treat that as right Alt alone so right-Alt hotkeys still match.
            if ((mods & Native.MOD_RALT) != 0 && (mods & Native.MOD_LCONTROL) != 0 &&
                (mods & ~(Native.MOD_RALT | Native.MOD_LCONTROL)) == 0)
            {
                mods = Native.MOD_RALT;
            }
            return mods;
        }

        public static string KeyName(int vk)
        {
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
            if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F).ToString();

            switch (vk)
            {
                case 0x08: return "Backspace";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x13: return "Pause";
                case 0x14: return "CapsLock";
                case 0x1B: return "Esc";
                case 0x20: return "Space";
                case 0x21: return "PageUp";
                case 0x22: return "PageDown";
                case 0x23: return "End";
                case 0x24: return "Home";
                case 0x25: return "Left";
                case 0x26: return "Up";
                case 0x27: return "Right";
                case 0x28: return "Down";
                case 0x2C: return "PrintScreen";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0x90: return "NumLock";
                case 0x91: return "ScrollLock";
                case 0x6A: return "Num *";
                case 0x6B: return "Num +";
                case 0x6D: return "Num -";
                case 0x6F: return "Num /";
                case 0xBA: return ";";
                case 0xBB: return "Plus";
                case 0xBC: return ",";
                case 0xBD: return "Minus";
                case 0xBE: return ".";
                case 0xBF: return "/";
                case 0xC0: return "`";
                case 0xDB: return "[";
                case 0xDC: return "\\";
                case 0xDD: return "]";
                case 0xDE: return "'";
            }

            try
            {
                string name = new KeysConverter().ConvertToString((Keys)vk);
                if (!string.IsNullOrEmpty(name) && name.StartsWith("Oem", StringComparison.Ordinal))
                {
                    name = name.Substring(3);
                }
                return string.IsNullOrEmpty(name) ? ("0x" + vk.ToString("X2")) : name;
            }
            catch
            {
                return "0x" + vk.ToString("X2");
            }
        }
    }
}