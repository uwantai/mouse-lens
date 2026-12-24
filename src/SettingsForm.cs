using System;
using System.Drawing;
using System.Windows.Forms;

namespace MouseLens
{
    internal sealed class HotkeyBox : TextBox
    {
        public uint Mods;
        public int HotkeyKey;
        public event Action<string> InvalidInput;
        public event Action ChangedByUser;

        public HotkeyBox()
        {
            ReadOnly = true;
            TabStop = true;
            AutoSize = false;
            TextAlign = HorizontalAlignment.Center;
            ShortcutsEnabled = false;
            BackColor = Color.White;
            Cursor = Cursors.Hand;
        }

        public void SetHotkey(uint mods, int vk)
        {
            Mods = mods;
            HotkeyKey = vk;
            Text = (mods == 0 && vk == 0) ? string.Empty : HotkeyUtil.Format(mods, vk, true);
        }

        public void ClearHotkey()
        {
            Mods = 0;
            HotkeyKey = 0;
            Text = string.Empty;
        }

        protected override void OnEnter(EventArgs e)
        {
            base.OnEnter(e);
            BackColor = Color.FromArgb(239, 246, 255);
        }

        protected override void OnLeave(EventArgs e)
        {
            base.OnLeave(e);
            BackColor = Color.White;
        }

        // Some combinations (e.g. Ctrl+` or Ctrl+A) are consumed by the TextBox base class
        // before OnKeyDown fires, so capture them at the command-key stage.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            Keys modifiers = keyData & Keys.Modifiers;
            if (key == Keys.Tab) return base.ProcessCmdKey(ref msg, keyData);
            if ((key == Keys.Enter || key == Keys.Escape) && modifiers == Keys.None)
            {
                return base.ProcessCmdKey(ref msg, keyData);
            }
            if (HandleKey(key, (int)key)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            Keys key = e.KeyCode;
            if (key == Keys.Tab)
            {
                base.OnKeyDown(e);
                return;
            }
            if ((key == Keys.Enter || key == Keys.Escape) && ModifierKeys == Keys.None)
            {
                base.OnKeyDown(e);
                return;
            }
            if (HandleKey(key, e.KeyValue))
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
            }
        }

        private bool HandleKey(Keys key, int vk)
        {
            if (HotkeyUtil.IsModifierKey(vk))
            {
                return true;
            }

            uint mods = HotkeyUtil.GetLiveModifiers();

            int modifierCount = HotkeyUtil.CountModifiers(mods);
            if (modifierCount == 0)
            {
                if (key == Keys.Back || key == Keys.Delete)
                {
                    ClearHotkey();
                    if (ChangedByUser != null) ChangedByUser();
                    return true;
                }
                if (InvalidInput != null)
                {
                    InvalidInput("快捷键需要按下 1 个修饰键（Ctrl、Alt、Shift 或 Win，区分左右）再搭配 1 个其他键，共两个键。");
                }
                return true;
            }
            if (modifierCount != 1 || !HotkeyUtil.IsAllowed(mods, vk))
            {
                if (InvalidInput != null)
                {
                    InvalidInput("快捷键只能是 1 个修饰键（Ctrl、Alt、Shift 或 Win）+ 1 个其他键，共两个键。");
                }
                return true;
            }

            Mods = mods;
            HotkeyKey = vk;
            Text = HotkeyUtil.Format(mods, vk, true);
            if (ChangedByUser != null) ChangedByUser();
            return true;
        }
    }

    internal sealed class SettingsForm : Form
    {
        private readonly ApplySettingsDelegate _apply;
        private readonly PreviewAppearanceDelegate _previewChanged;
        private readonly float _scale;

        private NumericUpDown _minNum;
        private NumericUpDown _maxNum;
        private NumericUpDown _zoomNum;
        private RadioButton _shapeCircle;
        private RadioButton _shapeRounded;
        private Label _sizeValueLabel;
        private HotkeyBox _toggleBox;
        private HotkeyBox _freezeBox;
        private CheckBox _startupCheck;
        private Label _messageLabel;
        private Button _resetButton;
        private Button _cancelButton;
        private Button _saveButton;
        private bool _showingError;
        private bool _loading;
        private int _previewWidth;
        private int _previewHeight;

        public delegate bool ApplySettingsDelegate(AppSettings candidate, bool startupEnabled, out string error);
        public delegate void PreviewAppearanceDelegate(LensShape shape, int width, int height);

        public SettingsForm(AppSettings current, bool startupEnabled, ApplySettingsDelegate apply, PreviewAppearanceDelegate previewChanged)
        {
            _apply = apply;
            _previewChanged = previewChanged;
            _scale = UiDpi.GetScaleForCursorMonitor();
            _previewWidth = current.LensWidth;
            _previewHeight = current.LensHeight;

            Text = "鼠标放大镜 · 设置";
            Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
            BackColor = Color.FromArgb(244, 246, 250);
            ForeColor = Color.FromArgb(30, 41, 59);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = true;
            TopMost = true;
            KeyPreview = false;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = ScaledSize(560, 692);

            SuspendLayout();
            BuildUi();
            ResumeLayout(false);

            LoadFromSettings(current);
            _startupCheck.Checked = startupEnabled;
            Load += delegate { CenterOnCursorScreen(); };
        }

        private int S(int value)
        {
            return (int)Math.Round(value * _scale);
        }

        private Point P(int x, int y)
        {
            return new Point(S(x), S(y));
        }

        private Size ScaledSize(int width, int height)
        {
            return new Size(S(width), S(height));
        }

        private void CenterOnCursorScreen()
        {
            // Dock to the right edge so the live lens preview has the left side of the screen free.
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            int margin = S(24);
            int x = area.Right - Width - margin;
            int y = area.Top + (area.Height - Height) / 2;
            if (x < area.Left) x = area.Left;
            if (y < area.Top) y = area.Top;
            Location = new Point(x, y);
        }

        private void BuildUi()
        {
            Label title = new Label();
            title.Text = "放大镜设置";
            title.Font = new Font("Microsoft YaHei UI", 16f, FontStyle.Bold, GraphicsUnit.Point);
            title.ForeColor = Color.FromArgb(15, 23, 42);
            title.AutoSize = true;
            title.Location = P(28, 18);
            Controls.Add(title);

            Label subtitle = new Label();
            subtitle.Text = "修改外观时镜片会显示在屏幕上，可直接拖动边缘调整大小；点“保存并应用”后生效。";
            subtitle.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            subtitle.ForeColor = Color.FromArgb(100, 116, 139);
            subtitle.AutoSize = true;
            subtitle.Location = P(30, 56);
            Controls.Add(subtitle);

            // 倍率卡片
            Panel zoomCard = CreateCard("倍率", 94, 138);
            AddLabel(zoomCard, "最小倍率", 18, 51, 90, 24, 9.5f, Color.FromArgb(51, 65, 85));
            _minNum = MakeNumeric("MinZoomInput", "最小倍率", 1.0m, 19.5m, 0.5m, 1, 100, 53, 86);
            _minNum.ValueChanged += OnAnyChanged;
            zoomCard.Controls.Add(_minNum);
            AddLabel(zoomCard, "倍", 192, 51, 24, 24, 9.5f, Color.FromArgb(100, 116, 139));

            AddLabel(zoomCard, "最大倍率", 232, 51, 90, 24, 9.5f, Color.FromArgb(51, 65, 85));
            _maxNum = MakeNumeric("MaxZoomInput", "最大倍率", 1.5m, 20.0m, 0.5m, 1, 314, 53, 86);
            _maxNum.ValueChanged += OnAnyChanged;
            zoomCard.Controls.Add(_maxNum);
            AddLabel(zoomCard, "倍", 406, 51, 24, 24, 9.5f, Color.FromArgb(100, 116, 139));

            AddLabel(zoomCard, "当前 / 默认倍率", 18, 89, 112, 24, 9.5f, Color.FromArgb(51, 65, 85));
            _zoomNum = MakeNumeric("ZoomInput", "当前 / 默认倍率", 1.0m, 20.0m, 0.5m, 1, 140, 91, 86);
            _zoomNum.ValueChanged += OnAnyChanged;
            zoomCard.Controls.Add(_zoomNum);
            AddLabel(zoomCard, "按住右键滚轮或 + / - 每次 0.5 倍", 240, 89, 250, 24, 8.8f, Color.FromArgb(100, 116, 139));

            // 外观卡片
            Panel lookCard = CreateCard("外观", 242, 148);
            AddLabel(lookCard, "镜片形状", 18, 50, 90, 24, 9.5f, Color.FromArgb(51, 65, 85));
            _shapeCircle = new RadioButton();
            _shapeCircle.Name = "ShapeCircleRadio";
            _shapeCircle.Text = "圆形";
            _shapeCircle.AutoSize = true;
            _shapeCircle.ForeColor = Color.FromArgb(51, 65, 85);
            _shapeCircle.Location = P(110, 48);
            _shapeCircle.TabIndex = 3;
            _shapeCircle.CheckedChanged += OnShapeChanged;
            lookCard.Controls.Add(_shapeCircle);

            _shapeRounded = new RadioButton();
            _shapeRounded.Name = "ShapeRoundedRadio";
            _shapeRounded.Text = "圆角矩形";
            _shapeRounded.AutoSize = true;
            _shapeRounded.ForeColor = Color.FromArgb(51, 65, 85);
            _shapeRounded.Location = P(200, 48);
            _shapeRounded.TabIndex = 4;
            _shapeRounded.CheckedChanged += OnShapeChanged;
            lookCard.Controls.Add(_shapeRounded);

            AddLabel(lookCard, "镜片大小", 18, 86, 90, 24, 9.5f, Color.FromArgb(51, 65, 85));
            _sizeValueLabel = AddLabel(lookCard, string.Empty, 110, 86, 380, 24, 9.5f, Color.FromArgb(37, 99, 235));
            _sizeValueLabel.Name = "SizeValueLabel";
            AddLabel(lookCard, "在屏幕上的镜片边缘/控制点拖动即可调整；圆形最小直径 200，圆角矩形最小 200×200。", 18, 114, 478, 22, 8.4f, Color.FromArgb(100, 116, 139));

            // 快捷键卡片
            Panel keyCard = CreateCard("快捷键", 400, 138);
            AddLabel(keyCard, "显示 / 隐藏", 18, 51, 96, 24, 9.5f, Color.FromArgb(51, 65, 85));
            _toggleBox = new HotkeyBox();
            _toggleBox.Name = "ToggleHotkeyBox";
            _toggleBox.AccessibleName = "显示 / 隐藏快捷键";
            _toggleBox.Location = P(120, 45);
            _toggleBox.Size = ScaledSize(180, 30);
            _toggleBox.TabIndex = 5;
            _toggleBox.ChangedByUser += OnHotkeyChanged;
            _toggleBox.InvalidInput += OnInvalidHotkeyInput;
            keyCard.Controls.Add(_toggleBox);

            AddLabel(keyCard, "定格 / 恢复", 18, 90, 96, 24, 9.5f, Color.FromArgb(51, 65, 85));
            _freezeBox = new HotkeyBox();
            _freezeBox.Name = "FreezeHotkeyBox";
            _freezeBox.AccessibleName = "定格 / 恢复快捷键";
            _freezeBox.Location = P(120, 84);
            _freezeBox.Size = ScaledSize(180, 30);
            _freezeBox.TabIndex = 6;
            _freezeBox.ChangedByUser += OnHotkeyChanged;
            _freezeBox.InvalidInput += OnInvalidHotkeyInput;
            keyCard.Controls.Add(_freezeBox);

            Label keyHint = new Label();
            keyHint.Text = "点击输入框后直接按新组合键\r\nBackspace 清空；两个快捷键不能相同";
            keyHint.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
            keyHint.ForeColor = Color.FromArgb(100, 116, 139);
            keyHint.Location = P(318, 46);
            keyHint.Size = ScaledSize(186, 48);
            keyCard.Controls.Add(keyHint);

            AddLabel(keyCard, "每个快捷键 = 1 个修饰键（区分左右，如 右 Alt）+ 1 个其他键，共两个键。", 18, 113, 470, 22, 8.5f, Color.FromArgb(100, 116, 139));

            _startupCheck = new CheckBox();
            _startupCheck.Name = "StartupCheck";
            _startupCheck.AccessibleName = "开机自动启动";
            _startupCheck.Text = "开机自动启动（登录后在右下角托盘运行）";
            _startupCheck.AutoSize = true;
            _startupCheck.ForeColor = Color.FromArgb(51, 65, 85);
            _startupCheck.Location = P(28, 556);
            _startupCheck.TabIndex = 7;
            _startupCheck.CheckedChanged += OnAnyChanged;
            Controls.Add(_startupCheck);

            _messageLabel = new Label();
            _messageLabel.Name = "MessageLabel";
            _messageLabel.Text = string.Empty;
            _messageLabel.Location = P(28, 590);
            _messageLabel.Size = ScaledSize(504, 38);
            _messageLabel.ForeColor = Color.FromArgb(185, 28, 28);
            _messageLabel.AutoSize = false;
            Controls.Add(_messageLabel);

            _resetButton = MakeButton("恢复默认", false, 28, 638, 100, 34);
            _resetButton.Name = "ResetButton";
            _resetButton.TabIndex = 8;
            _resetButton.Click += OnResetClick;
            Controls.Add(_resetButton);

            _cancelButton = MakeButton("取消", false, 330, 638, 96, 34);
            _cancelButton.Name = "CancelButton";
            _cancelButton.TabIndex = 9;
            _cancelButton.DialogResult = DialogResult.Cancel;
            _cancelButton.Click += delegate { Close(); };
            Controls.Add(_cancelButton);

            _saveButton = MakeButton("保存并应用", true, 434, 638, 102, 34);
            _saveButton.Name = "SaveButton";
            _saveButton.TabIndex = 10;
            _saveButton.Click += OnSaveClick;
            Controls.Add(_saveButton);

            AcceptButton = _saveButton;
            CancelButton = _cancelButton;
        }

        private NumericUpDown MakeNumeric(string name, string accessibleName, decimal min, decimal max,
            decimal increment, int decimalPlaces, int x, int y, int width)
        {
            NumericUpDown num = new NumericUpDown();
            num.Name = name;
            num.AccessibleName = accessibleName;
            num.AutoSize = false;
            num.DecimalPlaces = decimalPlaces;
            num.Increment = increment;
            num.Minimum = min;
            num.Maximum = max;
            num.Location = P(x, y);
            num.Size = ScaledSize(width, 30);
            num.TextAlign = HorizontalAlignment.Center;
            return num;
        }

        private Panel CreateCard(string title, int y, int height)
        {
            Panel card = new Panel();
            card.Location = P(24, y);
            card.Size = ScaledSize(512, height);
            card.BackColor = Color.White;
            Label titleLabel = new Label();
            titleLabel.Text = title;
            titleLabel.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold, GraphicsUnit.Point);
            titleLabel.ForeColor = Color.FromArgb(15, 23, 42);
            titleLabel.AutoSize = true;
            titleLabel.Location = P(18, 12);
            card.Controls.Add(titleLabel);
            Controls.Add(card);
            return card;
        }

        private Label AddLabel(Control parent, string text, int x, int y, int width, int height, float fontSize, Color color)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = new Font("Microsoft YaHei UI", fontSize, FontStyle.Regular, GraphicsUnit.Point);
            label.ForeColor = color;
            label.Location = P(x, y);
            label.Size = ScaledSize(width, height);
            label.AutoSize = false;
            label.TextAlign = ContentAlignment.MiddleLeft;
            parent.Controls.Add(label);
            return label;
        }

        private Button MakeButton(string text, bool primary, int x, int y, int width, int height)
        {
            Button button = new Button();
            button.Text = text;
            button.Location = P(x, y);
            button.Size = ScaledSize(width, height);
            button.FlatStyle = FlatStyle.Flat;
            button.Cursor = Cursors.Hand;
            button.Font = new Font("Microsoft YaHei UI", 9.5f, primary ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
            button.ForeColor = primary ? Color.White : Color.FromArgb(51, 65, 85);
            button.BackColor = primary ? Color.FromArgb(37, 99, 235) : Color.White;
            button.FlatAppearance.BorderSize = primary ? 0 : 1;
            button.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            Color normal = button.BackColor;
            Color hover = primary ? Color.FromArgb(29, 78, 216) : Color.FromArgb(241, 245, 249);
            button.MouseEnter += delegate { button.BackColor = hover; };
            button.MouseLeave += delegate { button.BackColor = normal; };
            return button;
        }

        private void LoadFromSettings(AppSettings s)
        {
            _loading = true;
            try
            {
                _minNum.Value = ClampDecimal((decimal)s.MinZoom, _minNum.Minimum, _minNum.Maximum);
                _maxNum.Value = ClampDecimal((decimal)s.MaxZoom, _maxNum.Minimum, _maxNum.Maximum);
                _zoomNum.Value = ClampDecimal((decimal)s.Zoom, _zoomNum.Minimum, _zoomNum.Maximum);
                _shapeCircle.Checked = s.Shape != LensShape.RoundedRect;
                _shapeRounded.Checked = s.Shape == LensShape.RoundedRect;
                _previewWidth = s.LensWidth;
                _previewHeight = s.LensHeight;
                _toggleBox.SetHotkey(s.ToggleMods, s.ToggleKey);
                _freezeBox.SetHotkey(s.FreezeMods, s.FreezeKey);
            }
            finally
            {
                _loading = false;
            }
            UpdateSizeLabel();
        }

        private LensShape SelectedShape
        {
            get { return _shapeRounded.Checked ? LensShape.RoundedRect : LensShape.Circle; }
        }

        public void UpdatePreviewSize(int width, int height)
        {
            _previewWidth = width;
            _previewHeight = height;
            UpdateSizeLabel();
        }

        private void UpdateSizeLabel()
        {
            if (_sizeValueLabel == null) return;
            if (SelectedShape == LensShape.Circle)
            {
                _sizeValueLabel.Text = "当前直径：" + _previewWidth.ToString() + " 像素";
            }
            else
            {
                _sizeValueLabel.Text = "当前尺寸：" + _previewWidth.ToString() + " × " + _previewHeight.ToString() + " 像素";
            }
        }

        private void OnShapeChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            ClearError();
            LensShape shape = SelectedShape;
            int width = _previewWidth;
            int height = _previewHeight;
            if (shape == LensShape.Circle && width != height)
            {
                width = Math.Max(width, height);
                height = width;
            }
            RequestPreviewChange(shape, width, height);
        }

        private void RequestPreviewChange(LensShape shape, int width, int height)
        {
            width = AppSettings.ClampLensSide(width);
            height = AppSettings.ClampLensSide(height);
            if (shape == LensShape.Circle) height = width;
            _previewWidth = width;
            _previewHeight = height;
            UpdateSizeLabel();
            if (_previewChanged != null)
            {
                _previewChanged(shape, width, height);
            }
        }

        private static decimal ClampDecimal(decimal value, decimal min, decimal max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private void OnAnyChanged(object sender, EventArgs e)
        {
            ClearError();
        }

        private void OnHotkeyChanged()
        {
            ClearError();
        }

        private void OnInvalidHotkeyInput(string message)
        {
            SetMessage(message, true);
        }

        private void ClearError()
        {
            if (_showingError)
            {
                _showingError = false;
                _messageLabel.Text = string.Empty;
            }
        }

        private void SetMessage(string text, bool error)
        {
            _showingError = error;
            _messageLabel.ForeColor = error ? Color.FromArgb(185, 28, 28) : Color.FromArgb(71, 85, 105);
            _messageLabel.Text = text;
        }

        private void OnResetClick(object sender, EventArgs e)
        {
            LoadFromSettings(new AppSettings());
            _startupCheck.Checked = false;
            RequestPreviewChange(SelectedShape, _previewWidth, _previewHeight);
            SetMessage("已恢复默认选项，点击“保存并应用”后生效。", false);
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            double min = AppSettings.SnapZoom((double)_minNum.Value);
            double max = AppSettings.SnapZoom((double)_maxNum.Value);
            double zoom = AppSettings.SnapZoom((double)_zoomNum.Value);

            if (min >= max)
            {
                SetMessage("最小倍率必须小于最大倍率。", true);
                _minNum.Focus();
                return;
            }
            if (zoom < min || zoom > max)
            {
                SetMessage("当前 / 默认倍率需要在最小倍率与最大倍率之间（含边界）。", true);
                _zoomNum.Focus();
                return;
            }
            if (_toggleBox.HotkeyKey == 0 || _freezeBox.HotkeyKey == 0)
            {
                SetMessage("请为“显示 / 隐藏”和“定格 / 恢复”都设置快捷键。", true);
                if (_toggleBox.HotkeyKey == 0) _toggleBox.Focus(); else _freezeBox.Focus();
                return;
            }
            if (_toggleBox.Mods == _freezeBox.Mods && _toggleBox.HotkeyKey == _freezeBox.HotkeyKey)
            {
                SetMessage("“显示 / 隐藏”和“定格 / 恢复”不能使用同一个快捷键。", true);
                _freezeBox.Focus();
                return;
            }

            AppSettings candidate = new AppSettings();
            candidate.MinZoom = min;
            candidate.MaxZoom = max;
            candidate.Zoom = zoom;
            candidate.Shape = SelectedShape;
            candidate.LensWidth = AppSettings.ClampLensSide(_previewWidth);
            candidate.LensHeight = candidate.Shape == LensShape.Circle
                ? candidate.LensWidth
                : AppSettings.ClampLensSide(_previewHeight);
            candidate.ToggleMods = _toggleBox.Mods;
            candidate.ToggleKey = _toggleBox.HotkeyKey;
            candidate.FreezeMods = _freezeBox.Mods;
            candidate.FreezeKey = _freezeBox.HotkeyKey;

            string error;
            if (!_apply(candidate, _startupCheck.Checked, out error))
            {
                SetMessage(error, true);
                return;
            }
            Close();
        }
    }

    internal sealed class HelpForm : Form
    {
        private readonly float _scale;

        public HelpForm(AppSettings settings)
        {
            _scale = UiDpi.GetScaleForCursorMonitor();

            Text = "鼠标放大镜 · 使用说明";
            Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Regular, GraphicsUnit.Point);
            BackColor = Color.FromArgb(244, 246, 250);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = ScaledSize(610, 640);

            Label title = new Label();
            title.Text = "使用说明";
            title.Font = new Font("Microsoft YaHei UI", 16f, FontStyle.Bold, GraphicsUnit.Point);
            title.ForeColor = Color.FromArgb(15, 23, 42);
            title.AutoSize = true;
            title.Location = P(26, 18);
            Controls.Add(title);

            RichTextBox rtb = new RichTextBox();
            rtb.Name = "HelpText";
            rtb.ReadOnly = true;
            rtb.BorderStyle = BorderStyle.None;
            rtb.BackColor = Color.White;
            rtb.DetectUrls = false;
            rtb.ScrollBars = RichTextBoxScrollBars.Vertical;
            rtb.WordWrap = true;
            rtb.Location = P(24, 64);
            rtb.Size = ScaledSize(562, 502);
            Controls.Add(rtb);

            Font headingFont = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point);
            Font bodyFont = new Font("Microsoft YaHei UI", 10f, FontStyle.Regular, GraphicsUnit.Point);
            Color headingColor = Color.FromArgb(15, 23, 42);
            Color bodyColor = Color.FromArgb(51, 65, 85);

            string toggle = HotkeyUtil.Format(settings.ToggleMods, settings.ToggleKey, true);
            string freeze = HotkeyUtil.Format(settings.FreezeMods, settings.FreezeKey, true);
            string minZoom = settings.MinZoom.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            string maxZoom = settings.MaxZoom.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

            rtb.Text = string.Empty;
            AppendLine(rtb, "启动与托盘", headingFont, headingColor);
            AppendLine(rtb, "• 双击“鼠标放大镜.exe”即可运行：不安装、不联网，也不占任务栏。\r\n• 右下角托盘会出现一个蓝色放大镜图标；左键双击图标可显示或隐藏镜片。\r\n", bodyFont, bodyColor);

            AppendLine(rtb, "快捷键", headingFont, headingColor);
            AppendLine(rtb,
                "• 显示 / 隐藏镜片：" + toggle + "\r\n" +
                "• 定格 / 恢复实时：" + freeze + "\r\n" +
                "• 调倍率：镜片显示时，按住鼠标右键滚动滚轮（向上放大、向下缩小）；也可用键盘 + 放大、- 缩小，每次 0.5 倍。\r\n" +
                "• 当前倍率范围：" + minZoom + "× – " + maxZoom + "×（可在设置中修改）。到达上下限后会短暂提示当前倍率。\r\n", bodyFont, bodyColor);

            AppendLine(rtb, "镜片如何跟随鼠标", headingFont, headingColor);
            AppendLine(rtb,
                "• 镜片始终浮在其他窗口最上面，并跟着鼠标移动，显示鼠标周围的一小块放大画面。\r\n" +
                "• 镜片会“点击穿透”：鼠标照样能点中镜片后面的按钮和文字，不会挡住操作。\r\n" +
                "• 靠近屏幕边缘时镜片会自动向内收，保证放大画面完整可见。\r\n", bodyFont, bodyColor);

            AppendLine(rtb, "调整镜片大小和形状", headingFont, headingColor);
            AppendLine(rtb,
                "• 打开“设置…”后，镜片会固定在屏幕上作为预览，设置窗口停靠在屏幕右侧。\r\n" +
                "• 点击“圆形”或“圆角矩形”，屏幕上的镜片立即切换成对应形状。\r\n" +
                "• 直接用鼠标拖动镜片边缘或边缘上的白色控制点即可调整大小：\r\n" +
                "  - 圆形：拖动镜片任何边缘位置，从圆心等比例放大/缩小，最小直径 200 像素。\r\n" +
                "  - 圆角矩形：拖动左右边缘改宽、上下边缘改高，拖动角落同时改宽高；宽高可自由拉伸，不再固定等比例，最小 200×200 像素。\r\n" +
                "• 预览期间的拖动结果点“保存并应用”后生效；点“取消”或关闭设置窗口会恢复原来的外观。\r\n", bodyFont, bodyColor);

            AppendLine(rtb, "定格画面", headingFont, headingColor);
            AppendLine(rtb,
                "• 按 " + freeze + "（或托盘菜单“定格画面”），把当前镜片画面冻住，镜片停在原地。\r\n" +
                "• 再按一次恢复实时，镜片重新跟随鼠标。\r\n" +
                "• 定格期间按住右键滚轮与 + / - 不调整倍率，避免破坏已经冻住的画面。\r\n", bodyFont, bodyColor);

            AppendLine(rtb, "设置", headingFont, headingColor);
            AppendLine(rtb,
                "• 托盘图标右键 →“设置…”：可修改倍率上下限、当前 / 默认倍率、镜片形状和大小（在屏幕预览上拖动边缘调整）以及两个快捷键。\r\n" +
                "• 快捷键格式：1 个修饰键（Ctrl / Alt / Shift / Win，区分左、右）+ 1 个其他键，共两个键；例如 右 Alt + Z、左 Ctrl + F9。\r\n" +
                "• 保存后立即生效；镜片单边 200 – 720 像素，倍率范围 1.0× – 20.0×。\r\n", bodyFont, bodyColor);

            AppendLine(rtb, "开机自动启动与退出", headingFont, headingColor);
            AppendLine(rtb,
                "• 托盘图标右键 → 勾选“开机自动启动”（也可在设置中勾选）。默认关闭，可随时取消。\r\n" +
                "• 退出：托盘图标右键 →“退出”。\r\n" +
                "• 设置文件：%LOCALAPPDATA%\\MouseLens\\settings.ini\r\n" +
                "• 运行日志：%LOCALAPPDATA%\\MouseLens\\mouse-lens.log\r\n", bodyFont, bodyColor);

            rtb.SelectionStart = 0;
            rtb.SelectionLength = 0;
            rtb.ScrollToCaret();

            Button ok = new Button();
            ok.Name = "HelpCloseButton";
            ok.Text = "知道了";
            ok.Location = P(486, 588);
            ok.Size = ScaledSize(100, 34);
            ok.FlatStyle = FlatStyle.Flat;
            ok.FlatAppearance.BorderSize = 0;
            ok.BackColor = Color.FromArgb(37, 99, 235);
            ok.ForeColor = Color.White;
            ok.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point);
            ok.Cursor = Cursors.Hand;
            ok.DialogResult = DialogResult.OK;
            ok.Click += delegate { Close(); };
            Controls.Add(ok);
            AcceptButton = ok;
            CancelButton = ok;
            Load += delegate { CenterOnCursorScreen(); };
        }

        private int S(int value)
        {
            return (int)Math.Round(value * _scale);
        }

        private Point P(int x, int y)
        {
            return new Point(S(x), S(y));
        }

        private Size ScaledSize(int width, int height)
        {
            return new Size(S(width), S(height));
        }

        private void CenterOnCursorScreen()
        {
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            int x = area.Left + (area.Width - Width) / 2;
            int y = area.Top + (area.Height - Height) / 2;
            if (x < area.Left) x = area.Left;
            if (y < area.Top) y = area.Top;
            Location = new Point(x, y);
        }

        private static void AppendLine(RichTextBox rtb, string text, Font font, Color color)
        {
            rtb.SelectionStart = rtb.TextLength;
            rtb.SelectionLength = 0;
            rtb.SelectionFont = font;
            rtb.SelectionColor = color;
            rtb.AppendText(text + "\r\n");
        }
    }
}