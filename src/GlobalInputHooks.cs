using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace MouseLens
{
    /// <summary>
    /// Low-level hooks that only exist while the lens is visible and live.
    /// Right-button + wheel (and +/-) change zoom; only those gestures are consumed so a plain
    /// wheel still scrolls the page underneath.
    /// </summary>
    internal sealed class GlobalInputHooks : IDisposable
    {
        private readonly Native.HookProc _mouseProc;
        private readonly Native.HookProc _keyProc;
        private IntPtr _mouseHook = IntPtr.Zero;
        private IntPtr _keyHook = IntPtr.Zero;
        private IntPtr _messageWindow = IntPtr.Zero;
        private bool _suspended;
        private bool _rightButtonDown;
        private int _wheelAccumulator;
        private int _lastKeyZoomTick;

        public GlobalInputHooks()
        {
            _mouseProc = MouseProc;
            _keyProc = KeyProc;
        }

        public bool IsInstalled
        {
            get { return _mouseHook != IntPtr.Zero || _keyHook != IntPtr.Zero; }
        }

        public bool Suspended
        {
            get { return _suspended; }
            set
            {
                if (_suspended == value) return;
                _suspended = value;
                _wheelAccumulator = 0;
                _lastKeyZoomTick = 0;
            }
        }

        public void Install(IntPtr messageWindow)
        {
            _messageWindow = messageWindow;
            _rightButtonDown = IsDown(Native.VK_RBUTTON);
            _wheelAccumulator = 0;
            _lastKeyZoomTick = 0;
            if (_mouseHook == IntPtr.Zero)
            {
                _mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _mouseProc, Native.GetModuleHandle(null), 0);
                if (_mouseHook == IntPtr.Zero)
                {
                    Logger.Warn("安装鼠标滚轮监听失败，Win32Error=" + Marshal.GetLastWin32Error());
                }
            }
            if (_keyHook == IntPtr.Zero)
            {
                _keyHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _keyProc, Native.GetModuleHandle(null), 0);
                if (_keyHook == IntPtr.Zero)
                {
                    Logger.Warn("安装键盘 +/- 监听失败，Win32Error=" + Marshal.GetLastWin32Error());
                }
            }
        }

        public void Uninstall()
        {
            if (_mouseHook != IntPtr.Zero)
            {
                Native.UnhookWindowsHookEx(_mouseHook);
                _mouseHook = IntPtr.Zero;
            }
            if (_keyHook != IntPtr.Zero)
            {
                Native.UnhookWindowsHookEx(_keyHook);
                _keyHook = IntPtr.Zero;
            }
            _rightButtonDown = false;
            _wheelAccumulator = 0;
            _lastKeyZoomTick = 0;
        }

        private IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && !_suspended)
            {
                int msg = wParam.ToInt32();
                if (msg == Native.WM_RBUTTONDOWN)
                {
                    _rightButtonDown = true;
                }
                else if (msg == Native.WM_RBUTTONUP)
                {
                    _rightButtonDown = false;
                    _wheelAccumulator = 0;
                }
                else if (msg == Native.WM_MOUSEWHEEL)
                {
                    // Plain wheel belongs to the page underneath; only right-button + wheel zooms.
                    if (!_rightButtonDown && !IsDown(Native.VK_RBUTTON))
                    {
                        _wheelAccumulator = 0;
                        return Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
                    }
                    Native.MSLLHOOKSTRUCT info = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                    int rawDelta = (short)((info.mouseData >> 16) & 0xFFFF);
                    int total = _wheelAccumulator + rawDelta;
                    int steps = total / 120;
                    _wheelAccumulator = total - steps * 120;
                    if (steps != 0)
                    {
                        Native.PostMessage(_messageWindow, Native.WM_APP_ZOOM, new IntPtr(steps), IntPtr.Zero);
                    }
                    // Consume the wheel event only while the zoom gesture owns it.
                    return new IntPtr(1);
                }
            }
            return Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }

        private IntPtr KeyProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && !_suspended)
            {
                int msg = wParam.ToInt32();
                bool isKeyMessage = msg == Native.WM_KEYDOWN || msg == Native.WM_KEYUP ||
                                    msg == Native.WM_SYSKEYDOWN || msg == Native.WM_SYSKEYUP;
                if (isKeyMessage)
                {
                    Native.KBDLLHOOKSTRUCT info = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                    int vk = (int)info.vkCode;
                    int direction = ZoomKeyDirection(vk);
                    if (direction != 0 && !IsDown(Native.VK_CONTROL) && !IsDown(Native.VK_MENU) &&
                        !IsDown(Native.VK_LWIN) && !IsDown(Native.VK_RWIN))
                    {
                        bool isDownMsg = msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN;
                        if (isDownMsg)
                        {
                            int now = Environment.TickCount;
                            int elapsed = unchecked(now - _lastKeyZoomTick);
                            if (_lastKeyZoomTick == 0 || elapsed < 0 || elapsed >= 85)
                            {
                                _lastKeyZoomTick = now;
                                Native.PostMessage(_messageWindow, Native.WM_APP_ZOOM, new IntPtr(direction), IntPtr.Zero);
                            }
                        }
                        return new IntPtr(1);
                    }
                }
            }
            return Native.CallNextHookEx(_keyHook, nCode, wParam, lParam);
        }

        private static int ZoomKeyDirection(int vk)
        {
            if (vk == Native.VK_OEM_PLUS || vk == Native.VK_ADD) return 1;
            if (vk == Native.VK_OEM_MINUS || vk == Native.VK_SUBTRACT) return -1;
            return 0;
        }

        private static bool IsDown(int vk)
        {
            return (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        public void Dispose()
        {
            Uninstall();
        }
    }

    /// <summary>
    /// Always-on low-level keyboard hook for the two global hotkeys, running on its own message-loop
    /// thread so lens screen capture/rendering on the UI thread can never delay or starve it.
    /// Unlike RegisterHotKey it can distinguish left/right Alt (and other side-specific modifiers),
    /// works regardless of lens state, and still catches right Alt even when Windows reports it as AltGr.
    /// </summary>
    internal sealed class GlobalHotkeyHook : IDisposable
    {
        private const int HookThreadTimeoutMs = 1500;

        private readonly Native.HookProc _keyProc;
        private readonly ManualResetEvent _ready = new ManualResetEvent(false);
        private Thread _thread;
        private uint _threadId;
        private IntPtr _keyHook = IntPtr.Zero;
        private IntPtr _messageWindow = IntPtr.Zero;
        private volatile int _installed;
        private volatile bool _suspended;
        private volatile bool _resetPending;
        private volatile uint _toggleMods;
        private volatile int _toggleKey;
        private volatile uint _freezeMods;
        private volatile int _freezeKey;
        private volatile uint _modState;
        private bool _latched;
        private int _latchedVk;
        private int _latchedId;

        public GlobalHotkeyHook()
        {
            _keyProc = KeyProc;
        }

        public bool IsInstalled
        {
            get { return _installed != 0; }
        }

        public bool Suspended
        {
            get { return _suspended; }
            set
            {
                if (_suspended == value) return;
                _suspended = value;
                _resetPending = true;
            }
        }

        public void Configure(uint toggleMods, int toggleKey, uint freezeMods, int freezeKey)
        {
            _toggleMods = toggleMods;
            _toggleKey = toggleKey;
            _freezeMods = freezeMods;
            _freezeKey = freezeKey;
            _resetPending = true;
        }

        public bool Install(IntPtr messageWindow)
        {
            _messageWindow = messageWindow;
            _modState = 0;
            HotkeyUtil.ResetLiveModifiers();
            if (_thread != null)
            {
                return _installed != 0;
            }

            _ready.Reset();
            Thread t = new Thread(HookThreadProc);
            t.IsBackground = true;
            t.Name = "MouseLens.HotkeyHook";
            t.SetApartmentState(ApartmentState.STA);
            _thread = t;
            t.Start();
            _ready.WaitOne(HookThreadTimeoutMs);
            return _installed != 0;
        }

        private void HookThreadProc()
        {
            _threadId = Native.GetCurrentThreadId();
            Native.MSG msg;
            // Create the thread message queue before installing the hook.
            Native.PeekMessage(out msg, IntPtr.Zero, 0, 0, Native.PM_NOREMOVE);
            _keyHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _keyProc, Native.GetModuleHandle(null), 0);
            if (_keyHook == IntPtr.Zero)
            {
                Logger.Warn("安装全局快捷键键盘监听失败，Win32Error=" + Marshal.GetLastWin32Error());
                _installed = 0;
                _ready.Set();
                _threadId = 0;
                return;
            }
            _installed = 1;
            _ready.Set();
            try
            {
                while (Native.GetMessage(out msg, IntPtr.Zero, 0, 0) > 0)
                {
                    Native.TranslateMessage(ref msg);
                    Native.DispatchMessage(ref msg);
                }
            }
            finally
            {
                if (_keyHook != IntPtr.Zero)
                {
                    Native.UnhookWindowsHookEx(_keyHook);
                    _keyHook = IntPtr.Zero;
                }
                _installed = 0;
                _threadId = 0;
            }
        }

        public void Uninstall()
        {
            Thread t = _thread;
            _thread = null;
            if (t != null)
            {
                uint tid = _threadId;
                if (tid != 0)
                {
                    Native.PostThreadMessage(tid, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
                }
                if (!t.Join(HookThreadTimeoutMs) && tid != 0)
                {
                    Native.PostThreadMessage(tid, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
                    t.Join(200);
                }
            }
            _installed = 0;
            _keyHook = IntPtr.Zero;
            _modState = 0;
            _resetPending = true;
            HotkeyUtil.ResetLiveModifiers();
        }

        private void ResetLatch()
        {
            _latched = false;
            _latchedVk = 0;
            _latchedId = 0;
        }

        private bool UsesModifier(uint mods, uint bit)
        {
            return (_toggleMods & mods & bit) != 0 || (_freezeMods & mods & bit) != 0;
        }

        // Swallow the dedicated right Alt / right Win presses themselves when one of them is a hotkey
        // modifier, so the foreground app never sees a stray AltGr / menu activation or Start menu.
        private bool ShouldSuppressDedicatedModifier(int vk)
        {
            if (vk == Native.VK_RMENU && UsesModifier(Native.MOD_RALT, Native.MOD_RALT)) return true;
            if (vk == Native.VK_RWIN && UsesModifier(Native.MOD_RWIN, Native.MOD_RWIN)) return true;
            return false;
        }

        private uint CurrentModifiers()
        {
            uint mods = _modState;
            // AltGr keyboards/apps report right Alt together with a synthetic left Ctrl;
            // treat that as right Alt alone so right-Alt hotkeys still match.
            if ((mods & Native.MOD_RALT) != 0 && (mods & Native.MOD_LCONTROL) != 0 &&
                (mods & ~(Native.MOD_RALT | Native.MOD_LCONTROL)) == 0)
            {
                mods = Native.MOD_RALT;
            }
            return mods;
        }

        private static uint ModifierBitForVk(int vk, uint flags)
        {
            bool extended = (flags & 0x01) != 0;
            switch (vk)
            {
                case Native.VK_LMENU: return Native.MOD_LALT;
                case Native.VK_RMENU: return Native.MOD_RALT;
                case Native.VK_LCONTROL: return Native.MOD_LCONTROL;
                case Native.VK_RCONTROL: return Native.MOD_RCONTROL;
                case Native.VK_LSHIFT: return Native.MOD_LSHIFT;
                case Native.VK_RSHIFT: return Native.MOD_RSHIFT;
                case Native.VK_LWIN: return Native.MOD_LWIN;
                case Native.VK_RWIN: return Native.MOD_RWIN;
                case Native.VK_MENU: return extended ? Native.MOD_RALT : Native.MOD_LALT;
                case Native.VK_CONTROL: return extended ? Native.MOD_RCONTROL : Native.MOD_LCONTROL;
                case 0x10: return Native.MOD_LSHIFT;
                default: return 0;
            }
        }

        private int MatchHotkey(int vk)
        {
            uint state = CurrentModifiers();
            if (_toggleKey != 0 && vk == _toggleKey && state == _toggleMods) return 1;
            if (_freezeKey != 0 && vk == _freezeKey && state == _freezeMods) return 2;
            return 0;
        }

        private IntPtr KeyProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0)
                {
                    if (_resetPending)
                    {
                        _resetPending = false;
                        ResetLatch();
                        _modState = 0;
                        HotkeyUtil.ResetLiveModifiers();
                    }

                    int msg = wParam.ToInt32();
                    bool isDown = msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN;
                    bool isUp = msg == Native.WM_KEYUP || msg == Native.WM_SYSKEYUP;
                    if (isDown || isUp)
                    {
                        Native.KBDLLHOOKSTRUCT info = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                        int vk = (int)info.vkCode;
                        uint modBit = ModifierBitForVk(vk, info.flags);
                        if (modBit != 0)
                        {
                            // Track modifier state from hook events themselves; GetAsyncKeyState is unreliable
                            // for injected or AltGr-style right-Alt input.
                            if (isDown)
                            {
                                _modState |= modBit;
                                // A fresh modifier press starts a new chord; clears a latch left behind by a missed key-up.
                                ResetLatch();
                            }
                            else
                            {
                                _modState &= ~modBit;
                            }
                            HotkeyUtil.UpdateLiveModifier(modBit, isDown);
                        }
                        if (!_suspended)
                        {
                            if (ShouldSuppressDedicatedModifier(vk))
                            {
                                return new IntPtr(1);
                            }
                            if (isDown)
                            {
                                int id = MatchHotkey(vk);
                                if (id != 0)
                                {
                                    if (!_latched)
                                    {
                                        _latched = true;
                                        _latchedVk = vk;
                                        _latchedId = id;
                                        Native.PostMessage(_messageWindow, Native.WM_APP_HOTKEY, new IntPtr(id), IntPtr.Zero);
                                    }
                                    return new IntPtr(1);
                                }
                            }
                            else if (_latched && vk == _latchedVk)
                            {
                                ResetLatch();
                                return new IntPtr(1);
                            }
                        }
                    }
                }
            }
            catch
            {
                // Never let an exception escape a native hook callback.
            }
            return Native.CallNextHookEx(_keyHook, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            Uninstall();
            _ready.Close();
        }
    }
}