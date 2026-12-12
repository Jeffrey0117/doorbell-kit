using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Doorbell.Core
{
    /// <summary>
    /// Wakes the Electron app with `App.exe --doorbell cmd args...`. If the app is running, Electron's
    /// single-instance lock forwards the argv to the running copy; otherwise the app starts.
    /// Queue + Flush hold commands back while an overlay is open (only the last of each cmd is sent).
    /// </summary>
    public sealed class Waker
    {
        readonly string appExe;
        readonly Action<string, string> start;
        readonly Func<string, bool> exists;
        readonly List<KeyValuePair<string, string[]>> queued = new List<KeyValuePair<string, string[]>>();

        public Waker(string appExe, Action<string, string> start = null, Func<string, bool> exists = null)
        {
            this.appExe = appExe;
            this.start = start ?? ((exe, args) => Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false }));
            this.exists = exists ?? File.Exists;
        }

        public void Send(string cmd, params string[] args)
        {
            if (string.IsNullOrEmpty(appExe) || !exists(appExe))
            {
                Log.Write($"app not found, dropped '{cmd}': {appExe}");
                return;
            }
            var line = "--doorbell " + cmd + string.Concat(args.Select(a => " " + Quote(a)));
            try { start(appExe, line); }
            catch (Exception e) { Log.Write($"wake '{cmd}' failed: {e.Message}"); }
        }

        public void Queue(string cmd, params string[] args)
        {
            queued.RemoveAll(q => q.Key == cmd);
            queued.Add(new KeyValuePair<string, string[]>(cmd, args));
        }

        public void Flush()
        {
            var pending = queued.ToList();
            queued.Clear();
            foreach (var q in pending) Send(q.Key, q.Value);
        }

        static string Quote(string a) => "\"" + (a ?? "").Replace("\"", "\\\"") + "\"";
    }
}
