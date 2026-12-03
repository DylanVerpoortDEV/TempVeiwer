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

        // SSD wear guard: a fault that repeats every poll must not write every 2 s.
        // Each distinct error is logged once per run, at most 10 per run, and never past 64 KB on disk.
        private const int MaxEntriesPerRun = 10;
        private const long MaxLogBytes = 64 * 1024;
        private static readonly System.Collections.Generic.HashSet<string> Logged = new System.Collections.Generic.HashSet<string>();

        private static void Log(Exception ex)
        {
            if (ex == null) return;
            try
            {
                string key = ex.GetType().FullName + ": " + ex.Message;
                if (Logged.Count >= MaxEntriesPerRun || !Logged.Add(key))
                    return;

                string path = System.IO.Path.Combine(Config.BaseDir, "error.log");
                var info = new System.IO.FileInfo(path);
                if (info.Exists && info.Length > MaxLogBytes)
                    return;

                System.IO.File.AppendAllText(path, DateTime.Now.ToString("s") + " " + ex + Environment.NewLine);
            }
            catch { }
        }
    }
}
