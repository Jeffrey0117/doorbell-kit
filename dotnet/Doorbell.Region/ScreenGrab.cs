using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Doorbell.Region
{
    /// <summary>GDI screen capture in physical pixels (the process must be Per-Monitor V2 DPI aware).</summary>
    public static class ScreenGrab
    {
        public static Rectangle ScreenUnderCursor() => Screen.FromPoint(Cursor.Position).Bounds;

        public static Bitmap Capture(Rectangle bounds, bool includeCursor)
        {
            var bmp = new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
                if (includeCursor) DrawCursor(g, bounds.Location);
            }
            return bmp;
        }

        /// <summary>Bounds of the foreground window without the invisible resize border.</summary>
        public static Rectangle ForegroundWindowBounds()
        {
            var h = GetForegroundWindow();
            if (h == IntPtr.Zero) return ScreenUnderCursor();
            RECT r;
            if (DwmGetWindowAttribute(h, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out r, Marshal.SizeOf(typeof(RECT))) != 0 && !GetWindowRect(h, out r))
                return ScreenUnderCursor();
            var rect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            return rect.Width > 0 && rect.Height > 0 ? rect : ScreenUnderCursor();
        }

        static void DrawCursor(Graphics g, Point origin)
        {
            var ci = new CURSORINFO { cbSize = Marshal.SizeOf(typeof(CURSORINFO)) };
            if (!GetCursorInfo(ref ci) || ci.flags != 1 /* CURSOR_SHOWING */) return;
            var hdc = g.GetHdc();
            try { DrawIconEx(hdc, ci.ptScreenPos.X - origin.X, ci.ptScreenPos.Y - origin.Y, ci.hCursor, 0, 0, 0, IntPtr.Zero, 3); }
            finally { g.ReleaseHdc(hdc); }
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int cbSize; public int flags; public IntPtr hCursor; public POINT ptScreenPos; }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO ci);
        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
    }
}
