using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Doorbell.Core
{
    /// <summary>Hidden message window that owns RegisterHotKey registrations.</summary>
    public sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        const int WM_HOTKEY = 0x0312;
        readonly Dictionary<int, Action> handlers = new Dictionary<int, Action>();
        int nextId = 1;

        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        public HotkeyWindow() { CreateHandle(new CreateParams()); }

        /// <summary>Returns false when another program already holds the combination.</summary>
        public bool Register(Hotkey hk, Action onPress)
        {
            int id = nextId++;
            if (!RegisterHotKey(Handle, id, hk.Modifiers | Hotkey.MOD_NOREPEAT, (uint)hk.Key)) return false;
            handlers[id] = onPress;
            return true;
        }

        public void UnregisterAll()
        {
            foreach (var id in handlers.Keys) UnregisterHotKey(Handle, id);
            handlers.Clear();
        }

        protected override void WndProc(ref Message m)
        {
            Action a;
            if (m.Msg == WM_HOTKEY && handlers.TryGetValue(m.WParam.ToInt32(), out a))
            {
                try { a(); } catch (Exception e) { Log.Write("hotkey handler failed: " + e); }
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            UnregisterAll();
            DestroyHandle();
        }
    }
}
