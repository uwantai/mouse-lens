using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

internal static class VisualTarget
{
    [DllImport("user32.dll")]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    [STAThread]
    private static void Main(string[] args)
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        string readyFile = args.Length > 0 ? args[0] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "visual-target-ready.txt");
        string clickLog = args.Length > 1 ? args[1] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "visual-target-clicks.log");
        if (File.Exists(readyFile)) File.Delete(readyFile);
        if (File.Exists(clickLog)) File.Delete(clickLog);

        Form form = new Form();
        form.Text = "放大镜视觉测试目标";
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(180, 150);
        form.ClientSize = new Size(1240, 760);
        form.BackColor = Color.White;
        form.FormBorderStyle = FormBorderStyle.FixedSingle;
        form.MaximizeBox = false;
        form.Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel);
        form.Paint += PaintTarget;
        form.MouseDown += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Form f = (Form)sender;
                Point screen = f.PointToScreen(e.Location);
                File.AppendAllText(clickLog, string.Format("CLICK client=({0},{1}) screen=({2},{3}){4}", e.X, e.Y, screen.X, screen.Y, Environment.NewLine), Encoding.UTF8);
            }
        };
        form.Shown += delegate(object sender, EventArgs e)
        {
            Form f = (Form)sender;
            f.Activate();
            Point p = f.PointToScreen(Point.Empty);
            string info = string.Format("READY handle={0} clientOrigin={1},{2} clientSize={3},{4}",
                f.Handle.ToInt64(), p.X, p.Y, f.ClientSize.Width, f.ClientSize.Height);
            File.WriteAllText(readyFile, info, Encoding.UTF8);
        };

        Application.Run(form);
    }

    private static void PaintTarget(object sender, PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.White);

        Rectangle headerRect = new Rectangle(0, 0, 1240, 112);
        using (LinearGradientBrush headerBrush = new LinearGradientBrush(headerRect, Color.FromArgb(15, 23, 42), Color.FromArgb(30, 64, 175), LinearGradientMode.Horizontal))
        {
            g.FillRectangle(headerBrush, headerRect);
        }
        using (SolidBrush white = new SolidBrush(Color.White))
        using (SolidBrush ink = new SolidBrush(Color.FromArgb(15, 23, 42)))
        using (SolidBrush muted = new SolidBrush(Color.FromArgb(71, 85, 105)))
        using (SolidBrush blue = new SolidBrush(Color.FromArgb(37, 99, 235)))
        using (SolidBrush inkDark = new SolidBrush(Color.FromArgb(30, 41, 59)))
        {
            using (Font titleFont = new Font("Microsoft YaHei UI", 50f, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.DrawString("放大镜视觉测试  VISUAL TARGET 2026", titleFont, white, 36, 24);
            }

            using (Font bigFont = new Font("Microsoft YaHei UI", 38f, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.DrawString("鼠标跟随放大镜：看清每一处细节", bigFont, ink, 40, 142);
            }

            using (Font midFont = new Font("Microsoft YaHei UI", 28f, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.DrawString("目标区域：中心点 1234567890  ABCdef", midFont, blue, 40, 218);
            }

            string[] lines = new string[]
            {
                "第一行：春夏秋冬，东南西北，0.5 倍步进。",
                "第二行：The quick brown fox jumps over 13 lazy dogs.",
                "第三行：菜单、提示框、按钮文字都应清晰可读。",
                "第四行：0123456789 !@#$%^&*()_+-=[]{};:,.<>/?",
                "第五行：镜片不挡手，点击可以穿过镜片落到后面。",
                "第六行：靠近屏幕边缘时，镜片会自动向屏幕内收。",
                "第七行：定格画面后，镜片留在原地，再按一次恢复。"
            };
            using (Font bodyFont = new Font("Microsoft YaHei UI", 20f, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    g.DrawString(lines[i], bodyFont, ink, 42, 294 + i * 44);
                }
            }

            using (Font smallFont = new Font("Microsoft YaHei UI", 16f, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                g.DrawString("小字测试 10.5pt equivalent — 这是一行用来检查放大后锐度的小字。", smallFont, muted, 42, 632);
            }

            Color[] colors = new Color[]
            {
                Color.FromArgb(37, 99, 235), Color.FromArgb(5, 150, 105), Color.FromArgb(220, 38, 38),
                Color.FromArgb(217, 119, 6), Color.FromArgb(124, 58, 237), Color.FromArgb(8, 145, 178)
            };
            using (Font chipFont = new Font("Microsoft YaHei UI", 24f, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                for (int i = 0; i < colors.Length; i++)
                {
                    int x = 720 + (i % 2) * 250;
                    int y = 142 + (i / 2) * 88;
                    Rectangle rect = new Rectangle(x, y, 226, 64);
                    using (GraphicsPath path = RoundedRect(rect, 16))
                    using (SolidBrush brush = new SolidBrush(colors[i]))
                    {
                        g.FillPath(brush, path);
                    }
                    g.DrawString("菜单 0" + (i + 1), chipFont, white, x + 30, y + 16);
                }
            }

            Rectangle dlg = new Rectangle(720, 428, 476, 264);
            using (SolidBrush dlgBrush = new SolidBrush(Color.FromArgb(248, 250, 252)))
            using (Pen borderPen = new Pen(Color.FromArgb(148, 163, 184), 2f))
            {
                g.FillRectangle(dlgBrush, dlg);
                g.DrawRectangle(borderPen, dlg);
            }
            using (Font dlgTitleFont = new Font("Microsoft YaHei UI", 26f, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.DrawString("示例提示框", dlgTitleFont, ink, 742, 446);
            }
            using (Font dlgBodyFont = new Font("Microsoft YaHei UI", 19f, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                g.DrawString("确定要执行这个操作吗？", dlgBodyFont, ink, 742, 494);
                g.DrawString("放大后应能看清这里的每一行小字。", dlgBodyFont, muted, 742, 526);
                g.DrawString("快捷键：右 Alt + Z / 右 Alt + X", dlgBodyFont, muted, 742, 558);
            }

            using (SolidBrush btnBrush = new SolidBrush(Color.FromArgb(37, 99, 235)))
            using (SolidBrush btn2Brush = new SolidBrush(Color.FromArgb(226, 232, 240)))
            {
                g.FillRectangle(btnBrush, 1000, 620, 170, 48);
                g.FillRectangle(btn2Brush, 830, 620, 150, 48);
            }
            using (Font btnFont = new Font("Microsoft YaHei UI", 21f, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.DrawString("确定", btnFont, white, 1056, 632);
                g.DrawString("取消", btnFont, inkDark, 878, 632);
            }
        }

        using (Pen gridPen = new Pen(Color.FromArgb(203, 213, 225), 1f))
        {
            for (int x = 40; x <= 680; x += 20) g.DrawLine(gridPen, x, 676, x, 736);
            for (int y = 676; y <= 736; y += 20) g.DrawLine(gridPen, 40, y, 680, y);
        }
    }

    private static GraphicsPath RoundedRect(Rectangle r, int radius)
    {
        GraphicsPath path = new GraphicsPath();
        int d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}