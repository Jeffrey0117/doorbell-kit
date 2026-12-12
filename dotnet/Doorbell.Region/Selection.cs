using System;
using System.Drawing;

namespace Doorbell.Region
{
    public enum Handle { TopLeft, TopCenter, TopRight, MiddleLeft, MiddleRight, BottomLeft, BottomCenter, BottomRight, Move }

    /// <summary>The selected rectangle in overlay pixels. Immutable; every edit returns a new one.</summary>
    public struct Selection
    {
        public const int MinSize = 10;
        public const int HandleSize = 12;

        public readonly Rectangle Rect;
        public Selection(Rectangle rect) { Rect = rect; }

        public bool IsUsable => Rect.Width >= MinSize && Rect.Height >= MinSize;

        public static Selection FromDrag(Point a, Point b) =>
            new Selection(Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));

        /// <summary>Drag clamped to the overlay: the mouse can leave the window mid-drag (another monitor).</summary>
        public static Selection FromDrag(Point a, Point b, Size bounds) =>
            new Selection(Rectangle.Intersect(FromDrag(a, b).Rect, new Rectangle(Point.Empty, bounds)));

        public Selection Move(int dx, int dy, Size bounds)
        {
            int x = Clamp(Rect.X + dx, 0, bounds.Width - Rect.Width);
            int y = Clamp(Rect.Y + dy, 0, bounds.Height - Rect.Height);
            return new Selection(new Rectangle(x, y, Rect.Width, Rect.Height));
        }

        /// <summary>Same rules as DuckShot capture.html adjustSelection: min 10x10, then clip to the screen.</summary>
        public Selection Resize(Handle h, int dx, int dy, Size bounds)
        {
            int x = Rect.X, y = Rect.Y, w = Rect.Width, hgt = Rect.Height;
            bool left = h == Handle.TopLeft || h == Handle.MiddleLeft || h == Handle.BottomLeft;
            bool right = h == Handle.TopRight || h == Handle.MiddleRight || h == Handle.BottomRight;
            bool top = h == Handle.TopLeft || h == Handle.TopCenter || h == Handle.TopRight;
            bool bottom = h == Handle.BottomLeft || h == Handle.BottomCenter || h == Handle.BottomRight;
            if (left) { x += dx; w -= dx; }
            if (right) w += dx;
            if (top) { y += dy; hgt -= dy; }
            if (bottom) hgt += dy;
            if (w < MinSize) w = MinSize;
            if (hgt < MinSize) hgt = MinSize;
            if (x < 0) { w += x; x = 0; }
            if (y < 0) { hgt += y; y = 0; }
            if (x + w > bounds.Width) w = bounds.Width - x;
            if (y + hgt > bounds.Height) hgt = bounds.Height - y;
            return new Selection(new Rectangle(x, y, w, hgt));
        }

        /// <summary>Which handle is under the point; Move inside; null outside.</summary>
        public Handle? HitTest(Point p)
        {
            foreach (var kv in HandlePoints())
            {
                var r = new Rectangle(kv.Value.X - HandleSize / 2, kv.Value.Y - HandleSize / 2, HandleSize, HandleSize);
                if (r.Contains(p)) return kv.Key;
            }
            if (Rect.Contains(p)) return Handle.Move;
            return null;
        }

        public System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<Handle, Point>> HandlePoints()
        {
            int l = Rect.Left, t = Rect.Top, r = Rect.Right, b = Rect.Bottom, cx = l + Rect.Width / 2, cy = t + Rect.Height / 2;
            yield return Pair(Handle.TopLeft, l, t);
            yield return Pair(Handle.TopCenter, cx, t);
            yield return Pair(Handle.TopRight, r, t);
            yield return Pair(Handle.MiddleLeft, l, cy);
            yield return Pair(Handle.MiddleRight, r, cy);
            yield return Pair(Handle.BottomLeft, l, b);
            yield return Pair(Handle.BottomCenter, cx, b);
            yield return Pair(Handle.BottomRight, r, b);
        }

        static System.Collections.Generic.KeyValuePair<Handle, Point> Pair(Handle h, int x, int y) =>
            new System.Collections.Generic.KeyValuePair<Handle, Point>(h, new Point(x, y));

        static int Clamp(int v, int lo, int hi) => v < lo ? lo : (v > hi ? hi : v);
    }

    public static class ScreenGeometry
    {
        const int Safe = 8, Margin = 10;

        /// <summary>Overlay-local rectangle to virtual-screen coordinates.</summary>
        public static Rectangle ToScreen(Rectangle screenBounds, Rectangle local) =>
            new Rectangle(screenBounds.X + local.X, screenBounds.Y + local.Y, local.Width, local.Height);

        /// <summary>Right-aligned under the selection; above if it does not fit; inside the bottom edge otherwise.</summary>
        public static Point ToolbarPosition(Rectangle sel, Size toolbar, Size bounds)
        {
            int x = sel.Right - toolbar.Width;
            if (x < Margin) x = Margin;
            if (x + toolbar.Width > bounds.Width - Margin) x = bounds.Width - Margin - toolbar.Width;
            int below = sel.Bottom + Safe;
            if (below + toolbar.Height <= bounds.Height - Margin) return new Point(x, below);
            int above = sel.Top - Safe - toolbar.Height;
            if (above >= Margin) return new Point(x, above);
            return new Point(x, sel.Bottom - Safe - toolbar.Height);
        }
    }
}
