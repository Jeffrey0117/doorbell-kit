using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Doorbell.Core
{
    /// <summary>
    /// Decides whether a clipboard change is another program replacing what we just copied.
    /// Call MarkOwn right after our own copy (with the sequence number at that moment), then feed every change to Overwritten.
    /// </summary>
    public sealed class ClipboardGuard
    {
        readonly TimeSpan window;
        uint ownSeq;
        DateTime ownAt;
        bool armed;

        public ClipboardGuard(TimeSpan window) { this.window = window; }

        public void MarkOwn(uint sequence, DateTime now)
        {
            ownSeq = sequence;
            ownAt = now;
            armed = true;
        }

        /// <summary>Seconds since our copy when this change is someone else's write inside the window; otherwise null. Reports once per copy.</summary>
        public double? Overwritten(uint sequence, DateTime now)
        {
            if (!armed || sequence == ownSeq) return null; // nothing copied yet, or the notification of our own write
            armed = false;
            var since = now - ownAt;
            return since <= window ? since.TotalSeconds : (double?)null;
        }
    }

    /// <summary>Hidden window that hears every clipboard change, plus who-did-it helpers. Never reads the clipboard's content.</summary>
    public sealed class ClipboardWatcher : NativeWindow, IDisposable
    {
        const int WM_CLIPBOARDUPDATE = 0x031D;

        public event Action Changed;

        public ClipboardWatcher()
        {
            CreateHandle(new CreateParams());
            if (!AddClipboardFormatListener(Handle)) Log.Write("clipboard listener could not be added");
        }

        public static uint Sequence => GetClipboardSequenceNumber();

        /// <summary>What kind of thing is on the clipboard now: "text", "image", "files" or "other".</summary>
        public static string Kind()
        {
            if (IsClipboardFormatAvailable(13 /* CF_UNICODETEXT */) || IsClipboardFormatAvailable(1 /* CF_TEXT */)) return "text";
            if (IsClipboardFormatAvailable(8 /* CF_DIB */) || IsClipboardFormatAvailable(2 /* CF_BITMAP */)) return "image";
            if (IsClipboardFormatAvailable(15 /* CF_HDROP */)) return "files";
            return "other";
        }

        /// <summary>Process that last wrote the clipboard ("unknown" when it left no owner window).</summary>
        public static string OwnerProcess() => ProcessOf(GetClipboardOwner());

        public static string ForegroundProcess() => ProcessOf(GetForegroundWindow());

        static string ProcessOf(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return "unknown";
            try
            {
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                using (var p = Process.GetProcessById((int)pid)) return p.ProcessName;
            }
            catch { return "unknown"; }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_CLIPBOARDUPDATE)
            {
                try { Changed?.Invoke(); } catch (Exception e) { Log.Write("clipboard handler failed: " + e.Message); }
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            try { RemoveClipboardFormatListener(Handle); } catch { }
            DestroyHandle();
        }

        [DllImport("user32.dll", SetLastError = true)] static extern bool AddClipboardFormatListener(IntPtr h);
        [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint format);
        [DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    }
}
