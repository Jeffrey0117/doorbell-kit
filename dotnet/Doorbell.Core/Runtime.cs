using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Doorbell.Core
{
    /// <summary>Append-only log next to the app's own data (set Log.Path at startup).</summary>
    public static class Log
    {
        public static string Path;
        static readonly object Gate = new object();

        public static void Write(string line)
        {
            if (string.IsNullOrEmpty(Path)) return;
            try
            {
                lock (Gate)
                {
                    var fi = new FileInfo(Path);
                    if (fi.Exists && fi.Length > 512 * 1024) File.Delete(Path);
                    File.AppendAllText(Path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff ") + line + Environment.NewLine);
                }
            }
            catch { /* logging must never break the doorbell */ }
        }
    }

    /// <summary>One doorbell per app: holds the named mutex Local\doorbell-&lt;appId&gt;.</summary>
    public static class SingleInstance
    {
        static Mutex held;

        public static bool TryAcquire(string appId)
        {
            bool created;
            var m = new Mutex(true, MutexName(appId), out created);
            if (!created) { m.Dispose(); return false; }
            held = m;
            return true;
        }

        /// <summary>For `--ping`: exit code 0 when a doorbell for this app is running.</summary>
        public static int Ping(string appId)
        {
            try { using (Mutex.OpenExisting(MutexName(appId))) return 0; }
            catch { return 1; }
        }

        static string MutexName(string appId) => @"Local\doorbell-" + appId;
    }

    /// <summary>Restart the doorbell after an unhandled crash; give up after 3 crashes within a minute.</summary>
    public static class SelfRestart
    {
        public static void Install(string appId)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => Restart(appId, e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Restart(appId, e.ExceptionObject as Exception);
        }

        static void Restart(string appId, Exception e)
        {
            Log.Write("crash: " + e);
            try
            {
                var file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"doorbell-{appId}-crashes.txt");
                var now = DateTime.UtcNow;
                var recent = (File.Exists(file) ? File.ReadAllLines(file) : new string[0])
                    .Select(l => DateTime.TryParse(l, null, System.Globalization.DateTimeStyles.RoundtripKind, out var t) ? t : DateTime.MinValue)
                    .Where(t => now - t < TimeSpan.FromMinutes(1)).ToList();
                recent.Add(now);
                File.WriteAllLines(file, recent.Select(t => t.ToString("o")));
                if (recent.Count >= 3) { Log.Write("crashed 3 times in a minute, not restarting"); Environment.Exit(1); }
                Process.Start(Application.ExecutablePath, "--restarted");
            }
            catch (Exception ex) { Log.Write("restart failed: " + ex.Message); }
            Environment.Exit(1);
        }
    }

    /// <summary>Start with Windows via HKCU\Software\Microsoft\Windows\CurrentVersion\Run.</summary>
    public static class Autostart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool IsOn(string appId)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k?.GetValue("Doorbell-" + appId) != null;
        }

        public static void Set(string appId, string exePath, bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue("Doorbell-" + appId, "\"" + exePath + "\"");
                else k.DeleteValue("Doorbell-" + appId, false);
            }
        }
    }
}
