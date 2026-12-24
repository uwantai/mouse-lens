using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace MouseLens
{
    internal static class LensPreviewProgram
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int X, int Y);

        [STAThread]
        private static int Main(string[] args)
        {
            string outPath = null;
            double zoom = 2.0;
            double minZoom = 1.5;
            double maxZoom = 12.0;
            int size = 260;
            LensShape shape = LensShape.Circle;
            int cursorX = 600;
            int cursorY = 440;
            int adjust = 0;
            int ticks = 4;
            bool freeze = false;
            int holdMs = 0;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--out" && i + 1 < args.Length) outPath = args[++i];
                else if (a == "--zoom" && i + 1 < args.Length) zoom = double.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--min" && i + 1 < args.Length) minZoom = double.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--max" && i + 1 < args.Length) maxZoom = double.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--size" && i + 1 < args.Length) size = int.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--shape" && i + 1 < args.Length) shape = args[++i] == "rounded" ? LensShape.RoundedRect : LensShape.Circle;
                else if (a == "--cursor" && i + 1 < args.Length)
                {
                    string[] parts = args[++i].Split(',');
                    cursorX = int.Parse(parts[0], CultureInfo.InvariantCulture);
                    cursorY = int.Parse(parts[1], CultureInfo.InvariantCulture);
                }
                else if (a == "--adjust" && i + 1 < args.Length) adjust = int.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--ticks" && i + 1 < args.Length) ticks = int.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--freeze") freeze = true;
                else if (a == "--hold" && i + 1 < args.Length) holdMs = int.Parse(args[++i], CultureInfo.InvariantCulture);
            }

            if (string.IsNullOrEmpty(outPath))
            {
                Console.Error.WriteLine("Usage: LensPreview.exe --out <png> [--zoom 2.0] [--size 260] [--shape circle|rounded] [--cursor X,Y] [--adjust N] [--freeze]");
                return 2;
            }

            SetProcessDpiAwarenessContext(new IntPtr(-4));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            SetCursorPos(cursorX, cursorY);
            Thread.Sleep(120);

            AppSettings settings = new AppSettings();
            settings.MinZoom = minZoom;
            settings.MaxZoom = maxZoom;
            settings.Zoom = zoom;
            settings.LensWidth = size;
            settings.LensHeight = size;
            settings.Shape = shape;
            settings.Normalize();

            using (LensOverlay lens = new LensOverlay(settings.MinZoom, settings.MaxZoom, settings.Zoom, settings.LensWidth, settings.LensHeight, settings.Shape))
            {
                lens.ShowAtCursor();
                for (int i = 0; i < ticks; i++)
                {
                    Thread.Sleep(45);
                    lens.Tick();
                }
                if (adjust != 0)
                {
                    lens.AdjustZoom(adjust);
                    Thread.Sleep(30);
                }
                if (freeze)
                {
                    lens.ToggleFreeze();
                    Thread.Sleep(30);
                }
                lens.Tick();
                if (holdMs > 0) Thread.Sleep(holdMs);

                FieldInfo surfaceField = typeof(LensOverlay).GetField("_surface", BindingFlags.Instance | BindingFlags.NonPublic);
                Bitmap surface = (Bitmap)surfaceField.GetValue(lens);
                string dir = Path.GetDirectoryName(Path.GetFullPath(outPath));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                surface.Save(outPath, ImageFormat.Png);
                Console.WriteLine("SAVED " + outPath + " " + surface.Width + "x" + surface.Height);
                lens.Hide();
                Thread.Sleep(80);
            }
            return 0;
        }
    }
}