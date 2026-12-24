using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MouseLens
{
    internal enum LensShape
    {
        Circle = 0,
        RoundedRect = 1
    }

    internal sealed class AppSettings
    {
        public const double ZoomStep = 0.5;
        public const double MinZoomFloor = 1.0;
        public const double MaxZoomCeil = 20.0;
        public const int MinLensSide = 200;
        public const int MaxLensSide = 720;

        public double MinZoom = 1.5;
        public double MaxZoom = 12.0;
        public double Zoom = 2.0;
        // Logical (96-DPI) pixels. Circle always uses LensWidth == LensHeight (diameter);
        // rounded rectangle may have independent width/height.
        public int LensWidth = 260;
        public int LensHeight = 260;
        public LensShape Shape = LensShape.Circle;
        public uint ToggleMods = Native.MOD_RALT;
        public int ToggleKey = (int)Keys.Z;
        public uint FreezeMods = Native.MOD_RALT;
        public int FreezeKey = (int)Keys.X;

        public static string DataDir
        {
            get
            {
                string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(root, "MouseLens");
            }
        }

        public static string FilePath
        {
            get { return Path.Combine(DataDir, "settings.ini"); }
        }

        public AppSettings Clone()
        {
            AppSettings c = new AppSettings();
            c.MinZoom = MinZoom;
            c.MaxZoom = MaxZoom;
            c.Zoom = Zoom;
            c.LensWidth = LensWidth;
            c.LensHeight = LensHeight;
            c.Shape = Shape;
            c.ToggleMods = ToggleMods;
            c.ToggleKey = ToggleKey;
            c.FreezeMods = FreezeMods;
            c.FreezeKey = FreezeKey;
            return c;
        }

        public static double SnapZoom(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return 2.0;
            double snapped = Math.Round(value / ZoomStep, MidpointRounding.AwayFromZero) * ZoomStep;
            if (snapped < MinZoomFloor) snapped = MinZoomFloor;
            if (snapped > MaxZoomCeil) snapped = MaxZoomCeil;
            return snapped;
        }

        public static int ClampLensSide(int value)
        {
            if (value < MinLensSide) return MinLensSide;
            if (value > MaxLensSide) return MaxLensSide;
            return value;
        }

        public void Normalize()
        {
            MinZoom = SnapZoom(MinZoom);
            MaxZoom = SnapZoom(MaxZoom);
            if (MinZoom >= MaxZoom)
            {
                if (MinZoom <= MinZoomFloor)
                {
                    MaxZoom = MinZoom + ZoomStep;
                }
                else
                {
                    MinZoom = MinZoomFloor;
                    MaxZoom = 12.0;
                }
            }
            Zoom = SnapZoom(Zoom);
            if (Zoom < MinZoom) Zoom = MinZoom;
            if (Zoom > MaxZoom) Zoom = MaxZoom;
            LensWidth = ClampLensSide(LensWidth);
            LensHeight = ClampLensSide(LensHeight);
            if (Shape != LensShape.Circle && Shape != LensShape.RoundedRect) Shape = LensShape.Circle;
            if (Shape == LensShape.Circle) LensHeight = LensWidth;

            ToggleMods = HotkeyUtil.NormalizeMods(ToggleMods);
            FreezeMods = HotkeyUtil.NormalizeMods(FreezeMods);
            bool toggleOk = HotkeyUtil.IsAllowed(ToggleMods, ToggleKey);
            bool freezeOk = HotkeyUtil.IsAllowed(FreezeMods, FreezeKey);
            bool same = toggleOk && freezeOk && ToggleMods == FreezeMods && ToggleKey == FreezeKey;
            if (!toggleOk || !freezeOk || same)
            {
                ToggleMods = Native.MOD_RALT;
                ToggleKey = (int)Keys.Z;
                FreezeMods = Native.MOD_RALT;
                FreezeKey = (int)Keys.X;
            }
        }

        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            try
            {
                if (!File.Exists(FilePath))
                {
                    s.Normalize();
                    s.Save();
                    return s;
                }

                Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }

                s.MinZoom = GetDouble(values, "MinZoom", s.MinZoom);
                s.MaxZoom = GetDouble(values, "MaxZoom", s.MaxZoom);
                s.Zoom = GetDouble(values, "Zoom", s.Zoom);
                int legacySize = GetInt(values, "LensSize", s.LensWidth);
                s.LensWidth = GetInt(values, "LensWidth", legacySize);
                s.LensHeight = GetInt(values, "LensHeight", s.LensWidth);
                s.ToggleMods = (uint)GetInt(values, "ToggleMods", (int)s.ToggleMods);
                s.ToggleKey = GetInt(values, "ToggleKey", s.ToggleKey);
                s.FreezeMods = (uint)GetInt(values, "FreezeMods", (int)s.FreezeMods);
                s.FreezeKey = GetInt(values, "FreezeKey", s.FreezeKey);

                string shapeText;
                if (values.TryGetValue("Shape", out shapeText))
                {
                    s.Shape = string.Equals(shapeText, "RoundedRect", StringComparison.OrdinalIgnoreCase)
                        ? LensShape.RoundedRect
                        : LensShape.Circle;
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("读取设置失败，将使用默认设置：" + ex.Message);
                s = new AppSettings();
            }

            s.Normalize();
            Logger.Info(string.Format(CultureInfo.InvariantCulture,
                "Settings loaded: MinZoom={0}, MaxZoom={1}, Zoom={2}, LensWidth={3}, LensHeight={4}, Shape={5}, Toggle={6}, Freeze={7}",
                s.MinZoom, s.MaxZoom, s.Zoom, s.LensWidth, s.LensHeight, s.Shape,
                HotkeyUtil.Format(s.ToggleMods, s.ToggleKey, false),
                HotkeyUtil.Format(s.FreezeMods, s.FreezeKey, false)));
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                List<string> lines = new List<string>();
                lines.Add("# 鼠标放大镜设置（可在程序托盘的“设置…”中修改）");
                lines.Add("MinZoom=" + MinZoom.ToString("0.0", CultureInfo.InvariantCulture));
                lines.Add("MaxZoom=" + MaxZoom.ToString("0.0", CultureInfo.InvariantCulture));
                lines.Add("Zoom=" + Zoom.ToString("0.0", CultureInfo.InvariantCulture));
                lines.Add("LensWidth=" + LensWidth.ToString(CultureInfo.InvariantCulture));
                lines.Add("LensHeight=" + LensHeight.ToString(CultureInfo.InvariantCulture));
                lines.Add("Shape=" + (Shape == LensShape.RoundedRect ? "RoundedRect" : "Circle"));
                lines.Add("ToggleMods=" + ((int)ToggleMods).ToString(CultureInfo.InvariantCulture));
                lines.Add("ToggleKey=" + ToggleKey.ToString(CultureInfo.InvariantCulture));
                lines.Add("FreezeMods=" + ((int)FreezeMods).ToString(CultureInfo.InvariantCulture));
                lines.Add("FreezeKey=" + FreezeKey.ToString(CultureInfo.InvariantCulture));
                File.WriteAllLines(FilePath, lines.ToArray(), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                Logger.Error("保存设置失败", ex);
            }
        }

        private static double GetDouble(Dictionary<string, string> values, string key, double fallback)
        {
            string text;
            double parsed;
            if (values.TryGetValue(key, out text) &&
                double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
            {
                return parsed;
            }
            return fallback;
        }

        private static int GetInt(Dictionary<string, string> values, string key, int fallback)
        {
            string text;
            int parsed;
            if (values.TryGetValue(key, out text) &&
                int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            {
                return parsed;
            }
            return fallback;
        }
    }

    internal static class StartupManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "MouseLens";

        public static string CurrentCommand
        {
            get { return "\"" + Application.ExecutablePath + "\" --autostart"; }
        }

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    string value = key.GetValue(ValueName, null) as string;
                    return !string.IsNullOrEmpty(value);
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("读取开机自启动状态失败：" + ex.Message);
                return false;
            }
        }

        public static bool IsCommandCurrent()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    string value = key.GetValue(ValueName, null) as string;
                    return string.Equals(value, CurrentCommand, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetEnabled(bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
            {
                if (key == null)
                {
                    throw new InvalidOperationException("无法打开当前用户的启动项注册表。");
                }
                if (enabled)
                {
                    key.SetValue(ValueName, CurrentCommand, RegistryValueKind.String);
                }
                else
                {
                    key.DeleteValue(ValueName, false);
                }
            }
        }
    }

    internal static class AppIcon
    {
        public static Bitmap CreateBitmap(int size)
        {
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                float inset = size * 0.055f;
                RectangleF bg = new RectangleF(inset, inset, size - inset * 2f, size - inset * 2f);
                float radius = size * 0.24f;
                using (GraphicsPath path = UiGeometry.CreateRoundedRect(bg, radius))
                using (LinearGradientBrush brush = new LinearGradientBrush(
                    new PointF(bg.Left, bg.Top), new PointF(bg.Right, bg.Bottom),
                    Color.FromArgb(59, 130, 246), Color.FromArgb(29, 78, 216)))
                {
                    g.FillPath(brush, path);
                }

                // Subtle top highlight on the tile.
                using (GraphicsPath gloss = UiGeometry.CreateRoundedRect(
                    new RectangleF(inset + size * 0.04f, inset + size * 0.035f, size - inset * 2f - size * 0.08f, size * 0.42f),
                    radius * 0.8f))
                using (SolidBrush glossBrush = new SolidBrush(Color.FromArgb(26, 255, 255, 255)))
                {
                    g.FillPath(glossBrush, gloss);
                }

                float cx = size * 0.43f;
                float cy = size * 0.42f;
                float r = size * 0.205f;

                using (Pen handlePen = new Pen(Color.White, size * 0.115f))
                {
                    handlePen.StartCap = LineCap.Round;
                    handlePen.EndCap = LineCap.Round;
                    g.DrawLine(handlePen,
                        cx + r * 0.73f, cy + r * 0.73f,
                        size * 0.79f, size * 0.79f);
                }

                using (SolidBrush glass = new SolidBrush(Color.FromArgb(72, 255, 255, 255)))
                {
                    g.FillEllipse(glass, cx - r, cy - r, r * 2f, r * 2f);
                }
                using (Pen ring = new Pen(Color.White, size * 0.09f))
                {
                    g.DrawEllipse(ring, cx - r, cy - r, r * 2f, r * 2f);
                }

                // Small glint in the glass.
                using (Pen glint = new Pen(Color.FromArgb(190, 255, 255, 255), size * 0.045f))
                {
                    glint.StartCap = LineCap.Round;
                    glint.EndCap = LineCap.Round;
                    g.DrawArc(glint, cx - r * 0.52f, cy - r * 0.52f, r * 1.04f, r * 1.04f, 200f, 62f);
                }
            }
            return bmp;
        }

        public static Icon CreateIcon(int size)
        {
            using (Bitmap bmp = CreateBitmap(size))
            {
                IntPtr handle = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(handle))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    Native.DestroyIcon(handle);
                }
            }
        }
    }

    internal static class UiGeometry
    {
        public static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float max = Math.Min(rect.Width, rect.Height) / 2f;
            if (radius > max) radius = max;
            if (radius <= 0.01f)
            {
                path.AddRectangle(rect);
                path.CloseFigure();
                return path;
            }
            float d = radius * 2f;
            path.AddArc(rect.X, rect.Y, d, d, 180f, 90f);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270f, 90f);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        public static GraphicsPath CreateLensPath(RectangleF rect, LensShape shape)
        {
            if (shape == LensShape.RoundedRect)
            {
                return CreateRoundedRect(rect, Math.Min(rect.Width, rect.Height) * 0.16f);
            }
            GraphicsPath path = new GraphicsPath();
            path.AddEllipse(rect);
            return path;
        }
    }
}