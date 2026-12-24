using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("鼠标放大镜")]
[assembly: AssemblyDescription("跟随鼠标的本地屏幕放大镜")]
[assembly: AssemblyProduct("鼠标放大镜")]
[assembly: AssemblyCopyright("Copyright © 2026")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace MouseLens
{
    internal static class Logger
    {
        private const long MaxLogBytes = 256 * 1024;
        private static readonly object Sync = new object();
        private static string _filePath;

        public static string FilePath
        {
            get { return _filePath ?? Path.Combine(AppSettings.DataDir, "mouse-lens.log"); }
        }

        public static void Init()
        {
            try
            {
                Directory.CreateDirectory(AppSettings.DataDir);
                _filePath = Path.Combine(AppSettings.DataDir, "mouse-lens.log");
                FileInfo fi = new FileInfo(_filePath);
                if (fi.Exists && fi.Length > MaxLogBytes)
                {
                    string oldPath = _filePath + ".old";
                    if (File.Exists(oldPath)) File.Delete(oldPath);
                    File.Move(_filePath, oldPath);
                }
            }
            catch
            {
                // Logging must never prevent the app from starting.
            }
        }

        public static void Info(string message)
        {
            Write("INFO", message);
        }

        public static void Warn(string message)
        {
            Write("WARN", message);
        }

        public static void Error(string message, Exception ex)
        {
            Write("ERROR", ex == null ? message : message + Environment.NewLine + ex);
        }

        private static void Write(string level, string message)
        {
            lock (Sync)
            {
                try
                {
                    if (string.IsNullOrEmpty(_filePath))
                    {
                        Init();
                    }
                    string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss.fff}] [{1}] {2}{3}",
                        DateTime.Now, level, message, Environment.NewLine);
                    File.AppendAllText(_filePath, line, new UTF8Encoding(false));
                }
                catch
                {
                    // Ignore logging failures.
                }
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool createdNew;
            Mutex mutex = new Mutex(true, "Local\\MouseLens.SingleInstance.7f3c9a5e", out createdNew);
            if (!createdNew)
            {
                // A second launch only forwards --settings / --help to the running instance.
                if (HasArg(args, "--settings") || HasArg(args, "--help"))
                {
                    IntPtr existing = Native.FindWindow(null, Native.MessageWindowTitle);
                    if (existing != IntPtr.Zero)
                    {
                        if (HasArg(args, "--settings"))
                        {
                            Native.PostMessage(existing, Native.WM_APP_OPEN_SETTINGS, IntPtr.Zero, IntPtr.Zero);
                        }
                        if (HasArg(args, "--help"))
                        {
                            Native.PostMessage(existing, Native.WM_APP_OPEN_HELP, IntPtr.Zero, IntPtr.Zero);
                        }
                    }
                }
                mutex.Dispose();
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
            {
                HandleUnexpected(e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                HandleUnexpected(e.ExceptionObject as Exception);
            };

            try
            {
                Logger.Init();
                Logger.Info("Application starting. Version=" + Assembly.GetExecutingAssembly().GetName().Version +
                            ", Exe=" + Application.ExecutablePath +
                            ", OS=" + Environment.OSVersion.VersionString);
                AppSettings settings = AppSettings.Load();
                bool openSettings = HasArg(args, "--settings");
                bool openHelp = HasArg(args, "--help");
                using (TrayContext context = new TrayContext(settings, openSettings, openHelp))
                {
                    Application.Run(context);
                }
                Logger.Info("Application stopped.");
            }
            catch (Exception ex)
            {
                Logger.Error("Fatal startup error", ex);
                try
                {
                    MessageBox.Show(
                        "鼠标放大镜启动失败：\r\n" + ex.Message + "\r\n\r\n日志位置：\r\n" + Logger.FilePath,
                        "鼠标放大镜",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
                catch
                {
                }
            }
            finally
            {
                try { mutex.ReleaseMutex(); }
                catch { }
                mutex.Dispose();
            }
        }

        private static void HandleUnexpected(Exception ex)
        {
            if (ex == null) return;
            Logger.Error("Unexpected UI error", ex);
        }

        private static bool HasArg(string[] args, string expected)
        {
            if (args == null) return false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], expected, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
    }
}