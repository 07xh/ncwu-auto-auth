// NCWU 校园网自动认证
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace CampusAuth
{
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        static string CrashPath
        {
            get { return Path.Combine(Application.StartupPath, "crash.log"); }
        }

        static string SafeError(Exception error)
        {
            if (error == null) return "UnknownError";
            var notes = new List<string>();
            var trace = new System.Diagnostics.StackTrace(error, true);
            for (int i = 0; i < Math.Min(trace.FrameCount, 12); i++)
            {
                var frame = trace.GetFrame(i);
                var method = frame.GetMethod();
                if (method != null) notes.Add(method.DeclaringType + "." + method.Name + ":" + frame.GetFileLineNumber());
            }
            return error.GetType().Name + " " + String.Join(" > ", notes.ToArray());
        }

        static void LogCrash(object ex)
        {
            try
            {
                File.AppendAllText(CrashPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + SafeError(ex as Exception) + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        [STAThread]
        static void Main(string[] args)
        {
            bool owner, legacyOwner;
            using (var mutex = new System.Threading.Mutex(true, @"Local\NCWU.CampusAuth", out owner))
            {
                if (!owner) return;
                // Prevent older releases from starting alongside the renamed app during upgrades.
                using (var legacy = new System.Threading.Mutex(true, @"Local\NXWU.CampusAuth", out legacyOwner))
                {
                    if (!legacyOwner) return;
                    RunOnce(args);
                }
            }
        }

        static void RunOnce(string[] args)
        {
            bool gui = args.Length == 0;
            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
                {
                    LogCrash(e.Exception);
                    MessageBox.Show("程序出错：" + e.Exception.GetType().Name + "\r\n\r\n详情见本目录下的 crash.log",
                        "NCWU 校园网自动认证", MessageBoxButtons.OK, MessageBoxIcon.Error);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
                {
                    LogCrash(e.ExceptionObject);
                };
                Run(args);
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                if (gui)
                {
                    MessageBox.Show("启动失败：" + ex.GetType().Name + "\r\n\r\n详情见本目录下的 crash.log",
                        "NCWU 校园网自动认证", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        static void Run(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            UiTheme.InitDpi();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(Array.IndexOf(args, "--tray") >= 0));
        }
    }
}
