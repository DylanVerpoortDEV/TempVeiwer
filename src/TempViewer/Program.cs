using System;
using System.Threading;
using System.Windows.Forms;

namespace TempViewer
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            using (var mutex = new Mutex(true, @"Local\TempViewer.SingleInstance", out bool created))
            {
                if (!created)
                    return;

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += (s, e) => Log(e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log(e.ExceptionObject as Exception);

                Application.Run(new TrayContext());
                GC.KeepAlive(mutex);
            }
        }

        private static void Log(Exception ex)
        {
            try
            {
                System.IO.File.AppendAllText(System.IO.Path.Combine(Config.BaseDir, "error.log"),
                    DateTime.Now.ToString("s") + " " + ex + Environment.NewLine);
            }
            catch { }
        }
    }
}
