using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;

namespace Doorbell.Core
{
    /// <summary>
    /// Reads the app's JSON settings file (written by the Electron app) and keeps the last good copy:
    /// a half-written file never wipes the settings. Raises Changed after edits settle (200 ms).
    /// </summary>
    public sealed class JsonSettingsFile : IDisposable
    {
        readonly string path;
        readonly FileSystemWatcher watcher;
        readonly Timer debounce;
        IReadOnlyDictionary<string, object> current = new Dictionary<string, object>();

        public event Action Changed;
        public IReadOnlyDictionary<string, object> Current => current;

        public JsonSettingsFile(string path, bool watch = true)
        {
            this.path = path;
            Reload();
            if (!watch) return;
            var dir = Path.GetDirectoryName(path);
            if (!Directory.Exists(dir)) return;
            debounce = new Timer(_ => { if (Reload()) Changed?.Invoke(); });
            watcher = new FileSystemWatcher(dir, Path.GetFileName(path)) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName };
            watcher.Changed += (s, e) => debounce.Change(200, Timeout.Infinite);
            watcher.Created += (s, e) => debounce.Change(200, Timeout.Infinite);
            watcher.Renamed += (s, e) => debounce.Change(200, Timeout.Infinite);
            watcher.EnableRaisingEvents = true;
        }

        /// <summary>Returns true when a new good copy was loaded.</summary>
        public bool Reload()
        {
            try
            {
                if (!File.Exists(path)) return false;
                string text;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs)) text = sr.ReadToEnd();
                var parsed = new JavaScriptSerializer().DeserializeObject(text) as Dictionary<string, object>;
                if (parsed == null) return false;
                current = parsed;
                return true;
            }
            catch (Exception e)
            {
                Log.Write("settings read failed, keeping last copy: " + e.Message);
                return false;
            }
        }

        /// <summary>Parse a JSON string value (electron-store sometimes stores nested objects as strings).</summary>
        public static Dictionary<string, object> ParseObject(object value)
        {
            if (value is Dictionary<string, object> d) return d;
            if (value is string s)
            {
                try { return new JavaScriptSerializer().DeserializeObject(s) as Dictionary<string, object>; }
                catch { return null; }
            }
            return null;
        }

        public void Dispose()
        {
            watcher?.Dispose();
            debounce?.Dispose();
        }
    }
}
