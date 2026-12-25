using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MouseLens
{
    internal sealed class TrayContext : ApplicationContext
    {
        private const int HotkeyToggleId = 1;
        private const int HotkeyFreezeId = 2;
        private const int FrameIntervalMs = 30;

        private readonly AppSettings _settings;
        private readonly bool _openSettingsAtStart;
        private readonly bool _openHelpAtStart;
        private readonly RawWindow _messageWindow;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly GlobalInputHooks _hooks = new GlobalInputHooks();
        private readonly GlobalHotkeyHook _hotkeyHook = new GlobalHotkeyHook();
        private ContextMenuStrip _menu;
        private ToolStripMenuItem _toggleItem;
        private ToolStripMenuItem _freezeItem;
        private ToolStripMenuItem _settingsItem;
        private ToolStripMenuItem _startupItem;
        private ToolStripMenuItem _helpItem;
        private ToolStripMenuItem _exitItem;
        private NotifyIcon _notifyIcon;
        private readonly LensOverlay _lens;
        private readonly System.Windows.Forms.Timer _paintTimer;
        private readonly System.Windows.Forms.Timer _guardTimer;
        private readonly System.Windows.Forms.Timer _saveTimer;
        private readonly System.Windows.Forms.Timer _startupTimer;

        private Font _menuFont;
        private Icon _trayIcon;
        private SettingsForm _settingsForm;
        private HelpForm _helpForm;
        private int _openDialogs;
        private bool _lensWasVisibleBeforeDialog;
        private bool _settingsPreviewActive;
        private int _previewLensWidth = 260;
        private int _previewLensHeight = 260;
        private long _lastFrameMs;
        private bool _toggleHotkeyOk;
        private bool _freezeHotkeyOk;
        private string _startupWarning;
        private bool _coreDisposed;
        private bool _exitRequested;

        public TrayContext(AppSettings settings, bool openSettingsAtStart, bool openHelpAtStart)
        {
            _settings = settings.Clone();
            _settings.Normalize();
            _openSettingsAtStart = openSettingsAtStart;
            _openHelpAtStart = openHelpAtStart;

            _messageWindow = new RawWindow(Native.MessageWindowTitle, 0, 0, 0, 0, 1, 1);
            if (_messageWindow.Handle == IntPtr.Zero)
            {
                throw new InvalidOperationException("无法创建程序消息窗口。");
            }
            _messageWindow.Handler = HandleMessage;

            RegisterInitialHotkeys();
            RefreshStartupRegistrationPath();

            _lens = new LensOverlay(_settings.MinZoom, _settings.MaxZoom, _settings.Zoom, _settings.LensWidth, _settings.LensHeight, _settings.Shape);
            _lens.ZoomChanged += OnLensZoomChanged;
            _lens.PreviewSizeChanged += OnLensPreviewSizeChanged;

            BuildTrayMenu();
            CreateTrayIcon();

            _paintTimer = new System.Windows.Forms.Timer();
            _paintTimer.Interval = 15;
            _paintTimer.Tick += OnPaintTick;

            _guardTimer = new System.Windows.Forms.Timer();
            _guardTimer.Interval = 80;
            _guardTimer.Tick += delegate { _lens.TickEnvironment(); };

            _saveTimer = new System.Windows.Forms.Timer();
            _saveTimer.Interval = 650;
            _saveTimer.Tick += delegate
            {
                _saveTimer.Stop();
                SaveNow();
            };

            _startupTimer = new System.Windows.Forms.Timer();
            _startupTimer.Interval = 350;
            _startupTimer.Tick += OnStartupTimerTick;
            _startupTimer.Start();

            UpdateMenuTexts();
            Logger.Info(string.Format(CultureInfo.InvariantCulture,
                "Tray started: screen={0}x{1}, toggleHotkeyOk={2}, freezeHotkeyOk={3}",
                SystemInformation.PrimaryMonitorSize.Width, SystemInformation.PrimaryMonitorSize.Height,
                _toggleHotkeyOk, _freezeHotkeyOk));
            if (!string.IsNullOrEmpty(_startupWarning))
            {
                Logger.Warn("Hotkey startup warning: " + _startupWarning.Replace("\r\n", " "));
            }
        }

        private void RegisterInitialHotkeys()
        {
            // Use an always-on low-level keyboard hook instead of RegisterHotKey so the hotkeys
            // distinguish left/right modifiers (e.g. right Alt) and work in every lens state.
            _hotkeyHook.Configure(_settings.ToggleMods, _settings.ToggleKey, _settings.FreezeMods, _settings.FreezeKey);
            bool installed = _hotkeyHook.Install(_messageWindow.Handle);
            _toggleHotkeyOk = installed;
            _freezeHotkeyOk = installed;
            if (!installed)
            {
                _startupWarning = "全局快捷键监听启动失败，快捷键暂时无法生效。\r\n请尝试重新启动程序。";
                Logger.Warn("全局快捷键监听启动失败。");
            }
            else
            {
                _startupWarning = null;
                Logger.Info("Hotkeys active (global hook): Toggle=" + HotkeyUtil.Format(_settings.ToggleMods, _settings.ToggleKey, false) +
                            ", Freeze=" + HotkeyUtil.Format(_settings.FreezeMods, _settings.FreezeKey, false));
            }
        }

        private void RefreshStartupRegistrationPath()
        {
            try
            {
                if (StartupManager.IsEnabled() && !StartupManager.IsCommandCurrent())
                {
                    StartupManager.SetEnabled(true);
                    Logger.Info("Updated autostart command to current exe path.");
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("刷新开机自启动路径失败：" + ex.Message);
            }
        }

        private void BuildTrayMenu()
        {
            _menuFont = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
            _menu = new ContextMenuStrip();
            _menu.Font = _menuFont;

            _toggleItem = new ToolStripMenuItem("显示放大镜");
            _toggleItem.Click += delegate { ToggleLens(); };

            _freezeItem = new ToolStripMenuItem("定格画面");
            _freezeItem.Enabled = false;
            _freezeItem.Click += delegate { if (_lens.Visible) ToggleFreeze(); };

            _settingsItem = new ToolStripMenuItem("设置…");
            _settingsItem.Click += delegate { ShowSettings(); };

            _startupItem = new ToolStripMenuItem("开机自动启动");
            _startupItem.Click += delegate { ToggleStartup(); };

            _helpItem = new ToolStripMenuItem("使用说明");
            _helpItem.Click += delegate { ShowHelp(); };

            _exitItem = new ToolStripMenuItem("退出");
            _exitItem.Click += delegate { ExitApp(); };

            _menu.Items.Add(_toggleItem);
            _menu.Items.Add(_freezeItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_settingsItem);
            _menu.Items.Add(_startupItem);
            _menu.Items.Add(_helpItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_exitItem);

            _menu.Opening += delegate
            {
                _startupItem.Checked = StartupManager.IsEnabled();
                UpdateMenuTexts();
            };
        }

        private void CreateTrayIcon()
        {
            _trayIcon = AppIcon.CreateIcon(32);
            _notifyIcon = new NotifyIcon();
            _notifyIcon.Icon = _trayIcon;
            _notifyIcon.Text = "鼠标放大镜";
            _notifyIcon.ContextMenuStrip = _menu;
            _notifyIcon.MouseDoubleClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    ToggleLens();
                }
            };
            _notifyIcon.Visible = true;
        }

        private void OnStartupTimerTick(object sender, EventArgs e)
        {
            _startupTimer.Stop();
            if (_openSettingsAtStart)
            {
                ShowSettings();
                return;
            }
            if (_openHelpAtStart)
            {
                ShowHelp();
                return;
            }
            if (!string.IsNullOrEmpty(_startupWarning))
            {
                ShowBalloon("快捷键需要处理", _startupWarning.Replace("\r\n", "\n"), ToolTipIcon.Warning, 7000);
            }
            else
            {
                ShowBalloon("鼠标放大镜已在后台运行",
                    "按 " + HotkeyUtil.Format(_settings.ToggleMods, _settings.ToggleKey, true) + " 显示或隐藏镜片。\n" +
                    "右键托盘图标可打开设置或退出。",
                    ToolTipIcon.Info, 3500);
            }
        }

        private void ShowBalloon(string title, string text, ToolTipIcon icon, int timeoutMs)
        {
            try
            {
                if (_notifyIcon != null && _notifyIcon.Visible)
                {
                    _notifyIcon.ShowBalloonTip(timeoutMs, title, text, icon);
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("显示托盘通知失败：" + ex.Message);
            }
        }

        private bool HandleMessage(ref Message m)
        {
            if (m.Msg == Native.WM_APP_HOTKEY || m.Msg == Native.WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HotkeyToggleId)
                {
                    ToggleLens();
                }
                else if (id == HotkeyFreezeId)
                {
                    if (_lens.Visible)
                    {
                        ToggleFreeze();
                    }
                }
                m.Result = IntPtr.Zero;
                return true;
            }
            if (m.Msg == Native.WM_APP_ZOOM)
            {
                int steps = m.WParam.ToInt32();
                if (steps != 0 && _lens.Visible)
                {
                    _lens.AdjustZoom(steps);
                }
                m.Result = IntPtr.Zero;
                return true;
            }
            if (m.Msg == Native.WM_APP_OPEN_SETTINGS)
            {
                ShowSettings();
                m.Result = IntPtr.Zero;
                return true;
            }
            if (m.Msg == Native.WM_APP_OPEN_HELP)
            {
                ShowHelp();
                m.Result = IntPtr.Zero;
                return true;
            }
            return false;
        }

        private void ToggleLens()
        {
            if (_lens.Visible)
            {
                HideLens();
            }
            else
            {
                ShowLens();
            }
        }

        private void ShowLens()
        {
            if (_exitRequested || _lens.Visible) return;
            _lens.Configure(_settings.MinZoom, _settings.MaxZoom, _lens.Zoom, _settings.LensWidth, _settings.LensHeight, _settings.Shape);
            _lens.ShowAtCursor();
            _hooks.Install(_messageWindow.Handle);
            _lastFrameMs = -1000;
            _paintTimer.Start();
            _guardTimer.Start();
            UpdateMenuTexts();

            Native.POINT cursor;
            Native.GetCursorPos(out cursor);
            Logger.Info(string.Format(CultureInfo.InvariantCulture,
                "Lens shown: zoom={0:0.0}, width={1}, height={2}, shape={3}, cursor=({4},{5})",
                _lens.Zoom, _lens.LensWidth, _lens.LensHeight, _lens.Shape, cursor.X, cursor.Y));
        }

        private void HideLens()
        {
            if (!_lens.Visible) return;
            _lens.Hide();
            _hooks.Uninstall();
            _paintTimer.Stop();
            _guardTimer.Stop();
            SaveNow();
            UpdateMenuTexts();
            Logger.Info("Lens hidden.");
        }

        private void ToggleFreeze()
        {
            if (!_lens.Visible) return;
            bool frozen = _lens.ToggleFreeze();
            if (frozen)
            {
                _paintTimer.Stop();
                _hooks.Uninstall();
                Native.POINT cursor;
                Native.GetCursorPos(out cursor);
                Logger.Info(string.Format(CultureInfo.InvariantCulture,
                    "Lens frozen: zoom={0:0.0}, cursor=({1},{2})", _lens.Zoom, cursor.X, cursor.Y));
            }
            else
            {
                _hooks.Install(_messageWindow.Handle);
                _lastFrameMs = -1000;
                _paintTimer.Start();
                Logger.Info("Lens unfrozen (live).");
            }
            UpdateMenuTexts();
        }

        private void OnPaintTick(object sender, EventArgs e)
        {
            long now = _clock.ElapsedMilliseconds;
            if (_lastFrameMs < 0 || now - _lastFrameMs >= FrameIntervalMs)
            {
                _lastFrameMs = now;
                _lens.Tick();
            }
        }

        private void OnLensZoomChanged(double zoom)
        {
            _settings.Zoom = zoom;
            ScheduleSave();
            Logger.Info(string.Format(CultureInfo.InvariantCulture, "Zoom changed: {0:0.0}", zoom));
        }

        private void OnLensPreviewSizeChanged(int width, int height)
        {
            _previewLensWidth = width;
            _previewLensHeight = height;
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                _settingsForm.UpdatePreviewSize(width, height);
            }
        }

        private void ApplyPreviewAppearance(LensShape shape, int width, int height)
        {
            if (!_settingsPreviewActive || !_lens.EditMode) return;
            _lens.SetEditAppearance(shape, width, height);
            _previewLensWidth = _lens.LensWidth;
            _previewLensHeight = _lens.LensHeight;
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                _settingsForm.UpdatePreviewSize(_previewLensWidth, _previewLensHeight);
            }
        }

        private void ScheduleSave()
        {
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        private void SaveNow()
        {
            if (_lens != null)
            {
                _settings.Zoom = _lens.Zoom;
            }
            _settings.Save();
        }

        private void UpdateMenuTexts()
        {
            if (_menu == null || _toggleItem == null) return;

            _toggleItem.Text = _lens.Visible ? "隐藏放大镜" : "显示放大镜";
            _toggleItem.ShortcutKeyDisplayString = _toggleHotkeyOk
                ? HotkeyUtil.Format(_settings.ToggleMods, _settings.ToggleKey, false)
                : string.Empty;
            if (!_toggleHotkeyOk)
            {
                _toggleItem.Text += "（快捷键未生效）";
            }

            _freezeItem.Enabled = _lens.Visible;
            _freezeItem.Text = _lens.Frozen ? "恢复实时" : "定格画面";
            _freezeItem.ShortcutKeyDisplayString = _freezeHotkeyOk
                ? HotkeyUtil.Format(_settings.FreezeMods, _settings.FreezeKey, false)
                : string.Empty;
            if (!_freezeHotkeyOk)
            {
                _freezeItem.Text += "（快捷键未生效）";
            }
        }

        private void ToggleStartup()
        {
            bool target = !StartupManager.IsEnabled();
            try
            {
                StartupManager.SetEnabled(target);
                Logger.Info("Autostart set to " + target);
            }
            catch (Exception ex)
            {
                Logger.Error("修改开机自启动失败", ex);
                MessageBox.Show("无法修改开机自动启动：\r\n" + ex.Message, "鼠标放大镜",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            _startupItem.Checked = StartupManager.IsEnabled();
        }

        private void OnDialogOpened(bool forSettings)
        {
            _openDialogs++;
            if (_openDialogs == 1)
            {
                // Suspend global input handling while a dialog is open: lens actions must not fire
                // and hotkey boxes must be able to capture combinations already registered by us.
                _guardTimer.Stop();
                _hooks.Suspended = true;
                _hotkeyHook.Suspended = true;
                _lensWasVisibleBeforeDialog = _lens.Visible;
                if (!forSettings && _lens.Visible)
                {
                    // Help dialog hides the lens; settings instead shows a pinned preview.
                    _lens.Hide();
                    _paintTimer.Stop();
                    UpdateMenuTexts();
                    Logger.Info("Lens hidden while dialog is open.");
                }
            }
        }

        private void OnDialogClosed()
        {
            if (_openDialogs > 0) _openDialogs--;
            if (_openDialogs == 0)
            {
                if (_settingsPreviewActive)
                {
                    _settingsPreviewActive = false;
                    _lens.EndAppearancePreview();
                }
                _hooks.Suspended = false;
                _hotkeyHook.Suspended = false;
                RegisterHotkeysFromSettings();
                if (_lensWasVisibleBeforeDialog)
                {
                    _lensWasVisibleBeforeDialog = false;
                    if (!_exitRequested)
                    {
                        ShowLens();
                    }
                }
                else
                {
                    UpdateMenuTexts();
                }
                if (_lens.Visible) _guardTimer.Start();
                else _guardTimer.Stop();
            }
        }

        private void RegisterHotkeysFromSettings()
        {
            _hotkeyHook.Configure(_settings.ToggleMods, _settings.ToggleKey, _settings.FreezeMods, _settings.FreezeKey);
            _toggleHotkeyOk = _hotkeyHook.IsInstalled;
            _freezeHotkeyOk = _hotkeyHook.IsInstalled;
            if (!_hotkeyHook.IsInstalled)
            {
                Logger.Warn("全局快捷键监听未安装，快捷键不可用。");
            }
            UpdateMenuTexts();
        }

        private void ShowSettings()
        {
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                _settingsForm.Activate();
                return;
            }
            SettingsForm form = new SettingsForm(_settings.Clone(), StartupManager.IsEnabled(), TryApplySettings, ApplyPreviewAppearance);
            _settingsForm = form;
            _previewLensWidth = _settings.LensWidth;
            _previewLensHeight = _settings.LensHeight;
            OnDialogOpened(true);
            form.FormClosed += delegate
            {
                if (ReferenceEquals(_settingsForm, form))
                {
                    _settingsForm = null;
                }
                OnDialogClosed();
            };
            form.Show();
            form.Activate();
            if (!_exitRequested && form.Visible && !form.IsDisposed)
            {
                _paintTimer.Stop();
                _settingsPreviewActive = true;
                _lens.BeginAppearancePreview(_settings.Shape, _settings.LensWidth, _settings.LensHeight, form.Bounds);
                _previewLensWidth = _lens.LensWidth;
                _previewLensHeight = _lens.LensHeight;
                form.UpdatePreviewSize(_previewLensWidth, _previewLensHeight);
            }
        }

        private void ShowHelp()
        {
            if (_helpForm != null && !_helpForm.IsDisposed)
            {
                _helpForm.Activate();
                return;
            }
            HelpForm form = new HelpForm(_settings.Clone());
            _helpForm = form;
            OnDialogOpened(false);
            form.FormClosed += delegate
            {
                if (ReferenceEquals(_helpForm, form))
                {
                    _helpForm = null;
                }
                OnDialogClosed();
            };
            form.Show();
            form.Activate();
        }

        private void UnregisterAllHotkeys()
        {
            _hotkeyHook.Suspended = true;
        }

        private void RestoreHotkeys(AppSettings old)
        {
            _hotkeyHook.Configure(old.ToggleMods, old.ToggleKey, old.FreezeMods, old.FreezeKey);
            _toggleHotkeyOk = _hotkeyHook.IsInstalled;
            _freezeHotkeyOk = _hotkeyHook.IsInstalled;
        }

        private bool TryApplySettings(AppSettings candidate, bool startupEnabled, out string error)
        {
            error = null;

            if (!HotkeyUtil.IsAllowed(candidate.ToggleMods, candidate.ToggleKey) ||
                !HotkeyUtil.IsAllowed(candidate.FreezeMods, candidate.FreezeKey))
            {
                error = "快捷键无效：需要 1 个修饰键（Ctrl / Alt / Shift / Win）+ 1 个其他键，共两个键。";
                return false;
            }
            if (candidate.ToggleMods == candidate.FreezeMods && candidate.ToggleKey == candidate.FreezeKey)
            {
                error = "“显示 / 隐藏”和“定格 / 恢复”不能使用同一个快捷键。";
                return false;
            }
            if (candidate.MinZoom >= candidate.MaxZoom)
            {
                error = "最小倍率必须小于最大倍率。";
                return false;
            }
            if (candidate.Zoom < candidate.MinZoom - 0.0001 || candidate.Zoom > candidate.MaxZoom + 0.0001)
            {
                error = "当前 / 默认倍率需要在最小倍率与最大倍率之间（含边界）。";
                return false;
            }

            bool inDialog = _openDialogs > 0;
            if (inDialog && _settingsPreviewActive)
            {
                // The on-screen preview is the source of truth for the dragged size.
                candidate.LensWidth = _lens.LensWidth;
                candidate.LensHeight = _lens.LensHeight;
                candidate.Shape = _lens.Shape;
            }

            AppSettings next = candidate.Clone();
            next.Normalize();
            AppSettings old = _settings.Clone();

            bool hotkeyChanged = next.ToggleMods != old.ToggleMods || next.ToggleKey != old.ToggleKey ||
                                 next.FreezeMods != old.FreezeMods || next.FreezeKey != old.FreezeKey;

            if (hotkeyChanged)
            {
                _hotkeyHook.Configure(next.ToggleMods, next.ToggleKey, next.FreezeMods, next.FreezeKey);
                _toggleHotkeyOk = _hotkeyHook.IsInstalled;
                _freezeHotkeyOk = _hotkeyHook.IsInstalled;
                if (!_toggleHotkeyOk)
                {
                    RestoreHotkeys(old);
                    error = "全局快捷键监听不可用，请尝试重新启动程序。";
                    return false;
                }
            }

            bool startupChanged = startupEnabled != StartupManager.IsEnabled();
            if (startupChanged)
            {
                try
                {
                    StartupManager.SetEnabled(startupEnabled);
                }
                catch (Exception ex)
                {
                    if (hotkeyChanged)
                    {
                        UnregisterAllHotkeys();
                        RestoreHotkeys(old);
                    }
                    Logger.Error("设置中修改开机自启动失败", ex);
                    error = "无法修改开机自启动设置：" + ex.Message;
                    return false;
                }
            }

            bool wasVisible = _lens.Visible;
            bool wasFrozen = _lens.Frozen;

            _settings.MinZoom = next.MinZoom;
            _settings.MaxZoom = next.MaxZoom;
            _settings.Zoom = next.Zoom;
            _settings.LensWidth = next.LensWidth;
            _settings.LensHeight = next.LensHeight;
            _settings.Shape = next.Shape;
            _settings.ToggleMods = next.ToggleMods;
            _settings.ToggleKey = next.ToggleKey;
            _settings.FreezeMods = next.FreezeMods;
            _settings.FreezeKey = next.FreezeKey;

            _lens.Configure(_settings.MinZoom, _settings.MaxZoom, _settings.Zoom, _settings.LensWidth, _settings.LensHeight, _settings.Shape);
            _settings.Zoom = _lens.Zoom;

            _saveTimer.Stop();
            _settings.Save();

            if (wasVisible && !inDialog)
            {
                if (wasFrozen || !_hooks.IsInstalled)
                {
                    _hooks.Install(_messageWindow.Handle);
                }
                _lastFrameMs = -1000;
                _paintTimer.Start();
                if (!inDialog && _lens.Visible) _guardTimer.Start();
            }

            UpdateMenuTexts();
            Logger.Info(string.Format(CultureInfo.InvariantCulture,
                "Settings applied: MinZoom={0:0.0}, MaxZoom={1:0.0}, Zoom={2:0.0}, LensWidth={3}, LensHeight={4}, Shape={5}, Toggle={6}, Freeze={7}, Startup={8}",
                _settings.MinZoom, _settings.MaxZoom, _settings.Zoom, _settings.LensWidth, _settings.LensHeight, _settings.Shape,
                HotkeyUtil.Format(_settings.ToggleMods, _settings.ToggleKey, false),
                HotkeyUtil.Format(_settings.FreezeMods, _settings.FreezeKey, false),
                startupEnabled));
            return true;
        }

        private void ExitApp()
        {
            if (_exitRequested || _coreDisposed) return;
            _exitRequested = true;
            Logger.Info("Exit requested.");
            SaveNow();
            _paintTimer.Stop();
            _guardTimer.Stop();
            _saveTimer.Stop();
            _startupTimer.Stop();
            _hooks.Uninstall();
            _hotkeyHook.Suspended = true;

            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                _settingsForm.Close();
            }
            if (_helpForm != null && !_helpForm.IsDisposed)
            {
                _helpForm.Close();
            }

            _lens.Hide();
            DisposeCore();
            ExitThread();
        }

        private void DisposeCore()
        {
            if (_coreDisposed) return;
            _coreDisposed = true;
            try
            {
                if (!_exitRequested)
                {
                    SaveNow();
                }
            }
            catch
            {
            }

            try { _paintTimer.Stop(); } catch { }
            try { _guardTimer.Stop(); } catch { }
            try { _saveTimer.Stop(); } catch { }
            try { _startupTimer.Stop(); } catch { }
            try { _hooks.Dispose(); } catch { }
            try { _hotkeyHook.Dispose(); } catch { }

            if (_messageWindow != null && _messageWindow.Handle != IntPtr.Zero)
            {
                try { _messageWindow.DestroyHandle(); } catch { }
            }

            if (_notifyIcon != null)
            {
                try { _notifyIcon.Visible = false; } catch { }
                try { _notifyIcon.Dispose(); } catch { }
            }
            if (_trayIcon != null) { try { _trayIcon.Dispose(); } catch { } }
            if (_menu != null) { try { _menu.Dispose(); } catch { } }
            if (_menuFont != null) { try { _menuFont.Dispose(); } catch { } }
            if (_paintTimer != null) { try { _paintTimer.Dispose(); } catch { } }
            if (_guardTimer != null) { try { _guardTimer.Dispose(); } catch { } }
            if (_saveTimer != null) { try { _saveTimer.Dispose(); } catch { } }
            if (_startupTimer != null) { try { _startupTimer.Dispose(); } catch { } }
            if (_lens != null) { try { _lens.Dispose(); } catch { } }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeCore();
            }
            base.Dispose(disposing);
        }
    }
}