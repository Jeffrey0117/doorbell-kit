using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using H = Doorbell.Region.Handle;

namespace Doorbell.Region
{
    public enum RegionAction { Copy, Save, Upload, Continue, Ocr, Cancel }

    /// <summary>
    /// Full-screen overlay over a frozen screenshot: drag to select, 8 resize handles, move, size label,
    /// crosshair lines, and a six-button toolbar. Looks like DuckShot's capture.html.
    /// onAction gets the cropped bitmap (caller disposes) and the selection in virtual-screen coordinates.
    /// The overlay closes itself after every action except Continue (call Refreeze for the next shot).
    /// </summary>
    public sealed class RegionOverlay : Form
    {
        static readonly Color Blue = Color.FromArgb(0, 0x80, 0xff);
        static readonly Color CrossColor = Color.FromArgb(140, 245, 158, 30);
        static readonly (RegionAction act, string glyph, string label)[] Buttons =
        {
            (RegionAction.Copy, "", "複製"), (RegionAction.Save, "", "儲存"), (RegionAction.Upload, "", "上傳"),
            (RegionAction.Continue, "", "繼續"), (RegionAction.Ocr, "", "文字"), (RegionAction.Cancel, "", "取消"),
        };
        const int BtnW = 48, BtnH = 44, Pad = 6;

        readonly Rectangle screenBounds;
        readonly Action<RegionAction, Bitmap, Rectangle> onAction;
        Bitmap frozen, dimmed;
        Selection? sel;
        Point dragStart, mouse;
        Selection dragOrigin;
        H? dragging;
        bool selecting, busy;
        int hoverButton = -1;
        // Diagnostics for "the overlay is up but I cannot select yet" (2026-12-14): one summary line when it closes.
        readonly System.Diagnostics.Stopwatch life = new System.Diagnostics.Stopwatch();
        readonly Timer pulse = new Timer { Interval = 50 };
        long firstMoveMs = -1, firstDownMs = -1, paints, paintTotalMs, paintMaxMs, lastPulseMs, uiMaxGapMs;
        bool gotForeground;
        TimeSpan cpuAtShown;
        readonly Font labelFont = new Font("Consolas", 9f);
        readonly Font glyphFont = new Font("Segoe MDL2 Assets", 12f);
        readonly Font btnFont = new Font("Microsoft JhengHei UI", 7.5f);

        public RegionOverlay(Bitmap frozen, Rectangle screenBounds, Action<RegionAction, Bitmap, Rectangle> onAction)
        {
            this.screenBounds = screenBounds;
            this.onAction = onAction;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            Cursor = Cursors.Cross;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true);
            Bounds = screenBounds;
            SetFrozen(frozen);
        }

        /// <summary>Continue mode: swap in a new frozen screen and start a new selection.</summary>
        public void Refreeze(Bitmap newFrozen)
        {
            SetFrozen(newFrozen);
            sel = null;
            busy = false;
            Invalidate();
        }

        /// <summary>Self-test hook: put a selection on screen without the mouse.</summary>
        public void SetSelectionForTest(Rectangle r)
        {
            sel = new Selection(r);
            Invalidate();
        }

        void SetFrozen(Bitmap bmp)
        {
            frozen?.Dispose();
            dimmed?.Dispose();
            frozen = bmp;
            dimmed = new Bitmap(bmp.Width, bmp.Height, PixelFormat.Format32bppRgb);
            using (var g = Graphics.FromImage(dimmed))
            using (var shade = new SolidBrush(Color.FromArgb(128, 0, 0, 0)))
            {
                g.DrawImageUnscaled(bmp, 0, 0);
                g.FillRectangle(shade, 0, 0, bmp.Width, bmp.Height);
            }
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80 /* WS_EX_TOOLWINDOW */; return cp; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Keep the overlay out of screen captures, so Continue can re-grab the screen while the overlay is up
            // (Windows 10 2004+; older Windows just ignores it and Continue then sees the overlay).
            SetWindowDisplayAffinity(Handle, 0x11 /* WDA_EXCLUDEFROMCAPTURE */);
            // A window is on screen before its first WM_PAINT, and until then it shows an empty surface:
            // a white flash on every hotkey press. Stay cloaked until the first frame is painted (OnShown).
            Cloak(true);
        }

        void Cloak(bool on)
        {
            int v = on ? 1 : 0;
            try { DwmSetWindowAttribute(Handle, 13 /* DWMWA_CLOAK */, ref v, sizeof(int)); } catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            SetWindowPos(Handle, new IntPtr(-1), screenBounds.X, screenBounds.Y, screenBounds.Width, screenBounds.Height, 0x0040);
            Update(); // paint the first frame now, while still cloaked
            Cloak(false);
            base.OnShown(e); // Shown handlers (perf log) run once the frame is really visible
            Activate();
            SetForegroundWindow(Handle);
            mouse = PointToClient(Cursor.Position);
            gotForeground = GetForegroundWindow() == Handle;
            using (var me = System.Diagnostics.Process.GetCurrentProcess()) cpuAtShown = me.TotalProcessorTime;
            life.Start();
            // The pulse should tick every 50 ms; a much longer gap means this thread was stuck or starved.
            pulse.Tick += (s2, e2) => { var now = life.ElapsedMilliseconds; uiMaxGapMs = Math.Max(uiMaxGapMs, now - lastPulseMs); lastPulseMs = now; };
            pulse.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            pulse.Stop();
            if (life.IsRunning)
            {
                double cpu = 0;
                try { using (var me = System.Diagnostics.Process.GetCurrentProcess()) cpu = (me.TotalProcessorTime - cpuAtShown).TotalMilliseconds; } catch { }
                Doorbell.Core.Log.Write($"[perf] overlay open {life.ElapsedMilliseconds}ms: foreground {gotForeground}, first move +{firstMoveMs}ms, first press +{firstDownMs}ms, " +
                    $"{paints} paints avg {(paints > 0 ? paintTotalMs / paints : 0)}ms max {paintMaxMs}ms, longest stall {uiMaxGapMs}ms, cpu {cpu:0}ms");
            }
            base.OnFormClosed(e);
        }

        // ---------- painting ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            var started = life.ElapsedMilliseconds;
            try { PaintOverlay(e); }
            finally
            {
                if (life.IsRunning)
                {
                    var ms = life.ElapsedMilliseconds - started;
                    paints++; paintTotalMs += ms; paintMaxMs = Math.Max(paintMaxMs, ms);
                }
            }
        }

        void PaintOverlay(PaintEventArgs e)
        {
            var g = e.Graphics;
            var clip = e.ClipRectangle;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(dimmed, clip, clip, GraphicsUnit.Pixel);
            if (sel.HasValue)
            {
                var r = sel.Value.Rect;
                var inner = Rectangle.Intersect(r, clip);
                if (!inner.IsEmpty) g.DrawImage(frozen, inner, inner, GraphicsUnit.Pixel);
                using (var pen = new Pen(Blue, 2)) g.DrawRectangle(pen, r.X - 1, r.Y - 1, r.Width + 1, r.Height + 1);
                if (!selecting) DrawHandles(g, sel.Value);
                DrawSizeLabel(g, r);
                if (!selecting && dragging == null) DrawToolbar(g, r);
            }
            if (!sel.HasValue || selecting) DrawCrosshair(g);
        }

        void DrawHandles(Graphics g, Selection s)
        {
            using (var fill = new SolidBrush(Color.FromArgb(204, 255, 255, 255)))
            using (var pen = new Pen(Blue, 2))
                foreach (var kv in s.HandlePoints())
                {
                    var hr = new Rectangle(kv.Value.X - 6, kv.Value.Y - 6, 12, 12);
                    g.FillRectangle(fill, hr);
                    g.DrawRectangle(pen, hr);
                }
        }

        void DrawSizeLabel(Graphics g, Rectangle r)
        {
            var text = $"{r.Width} × {r.Height}";
            var size = g.MeasureString(text, labelFont).ToSize();
            var box = new Rectangle(r.X, r.Y - size.Height - 10, size.Width + 12, size.Height + 6);
            if (box.Y < 0) box.Y = r.Y + 6;
            using (var bg = new SolidBrush(Color.FromArgb(204, 0, 0, 0))) g.FillRectangle(bg, box);
            g.DrawString(text, labelFont, Brushes.White, box.X + 6, box.Y + 3);
        }

        void DrawCrosshair(Graphics g)
        {
            using (var pen = new Pen(CrossColor, 1))
            {
                g.DrawLine(pen, 0, mouse.Y, Width, mouse.Y);
                g.DrawLine(pen, mouse.X, 0, mouse.X, Height);
            }
        }

        Rectangle ToolbarRect(Rectangle sel)
        {
            var size = new Size(Buttons.Length * BtnW + (Buttons.Length - 1) * Pad + Pad * 2, BtnH + Pad * 2);
            return new Rectangle(ScreenGeometry.ToolbarPosition(sel, size, ClientSize), size);
        }

        Rectangle ButtonRect(Rectangle tb, int i) => new Rectangle(tb.X + Pad + i * (BtnW + Pad), tb.Y + Pad, BtnW, BtnH);

        void DrawToolbar(Graphics g, Rectangle r)
        {
            var tb = ToolbarRect(r);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(Color.FromArgb(204, 0, 0, 0))) FillRounded(g, bg, tb, 8);
            var center = new StringFormat { Alignment = StringAlignment.Center };
            for (int i = 0; i < Buttons.Length; i++)
            {
                var br = ButtonRect(tb, i);
                using (var b = new SolidBrush(Color.FromArgb(i == hoverButton ? 64 : 38, 255, 255, 255))) FillRounded(g, b, br, 6);
                g.DrawString(Buttons[i].glyph, glyphFont, Brushes.White, new RectangleF(br.X, br.Y + 5, br.Width, 20), center);
                g.DrawString(Buttons[i].label, btnFont, Brushes.White, new RectangleF(br.X, br.Y + 27, br.Width, 14), center);
            }
            g.SmoothingMode = SmoothingMode.None;
        }

        static void FillRounded(Graphics g, Brush b, Rectangle r, int radius)
        {
            using (var path = new GraphicsPath())
            {
                int d = radius * 2;
                path.AddArc(r.X, r.Y, d, d, 180, 90);
                path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                g.FillPath(b, path);
            }
        }

        // ---------- mouse ----------

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (firstDownMs < 0) firstDownMs = life.ElapsedMilliseconds;
            if (busy) return;
            // Right button acts on release (OnMouseUp): closing on press lets the release fall through
            // to the window underneath, which then opens its own context menu.
            if (e.Button != MouseButtons.Left) return;
            if (sel.HasValue && !selecting)
            {
                int b = ButtonAt(e.Location);
                if (b >= 0) { Finish(Buttons[b].act); return; }
                var hit = sel.Value.HitTest(e.Location);
                if (hit.HasValue) { dragging = hit; dragStart = e.Location; dragOrigin = sel.Value; Invalidate(); return; }
            }
            selecting = true;
            dragStart = e.Location;
            sel = Selection.FromDrag(e.Location, e.Location);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (firstMoveMs < 0) firstMoveMs = life.ElapsedMilliseconds;
            var old = mouse;
            mouse = e.Location;
            if (selecting)
            {
                sel = Selection.FromDrag(dragStart, e.Location, ClientSize);
                Invalidate();
            }
            else if (dragging.HasValue)
            {
                int dx = e.X - dragStart.X, dy = e.Y - dragStart.Y;
                sel = dragging == H.Move ? dragOrigin.Move(dx, dy, ClientSize) : dragOrigin.Resize(dragging.Value, dx, dy, ClientSize);
                Invalidate();
            }
            else if (sel.HasValue)
            {
                int b = ButtonAt(e.Location);
                if (b != hoverButton) { hoverButton = b; Invalidate(ToolbarRect(sel.Value.Rect)); }
                Cursor = b >= 0 ? Cursors.Hand : CursorFor(sel.Value.HitTest(e.Location));
            }
            else
            {
                Invalidate(new Rectangle(0, old.Y - 1, Width, 3));
                Invalidate(new Rectangle(old.X - 1, 0, 3, Height));
                Invalidate(new Rectangle(0, mouse.Y - 1, Width, 3));
                Invalidate(new Rectangle(mouse.X - 1, 0, 3, Height));
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                if (busy || selecting || dragging.HasValue) return;
                if (sel.HasValue) { sel = null; Invalidate(); } else Finish(RegionAction.Cancel);
                return;
            }
            if (selecting)
            {
                selecting = false;
                if (!sel.HasValue || !sel.Value.IsUsable) sel = null;
            }
            dragging = null;
            Invalidate();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && sel.HasValue && sel.Value.Rect.Contains(e.Location)) Finish(RegionAction.Save);
        }

        int ButtonAt(Point p)
        {
            if (!sel.HasValue) return -1;
            var tb = ToolbarRect(sel.Value.Rect);
            if (!tb.Contains(p)) return -1;
            for (int i = 0; i < Buttons.Length; i++) if (ButtonRect(tb, i).Contains(p)) return i;
            return -1;
        }

        static Cursor CursorFor(H? h)
        {
            switch (h)
            {
                case H.TopLeft: case H.BottomRight: return Cursors.SizeNWSE;
                case H.TopRight: case H.BottomLeft: return Cursors.SizeNESW;
                case H.TopCenter: case H.BottomCenter: return Cursors.SizeNS;
                case H.MiddleLeft: case H.MiddleRight: return Cursors.SizeWE;
                case H.Move: return Cursors.SizeAll;
                default: return Cursors.Cross;
            }
        }

        // ---------- keys ----------

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Finish(RegionAction.Cancel); return true; }
            if (sel.HasValue && !selecting)
            {
                switch (keyData)
                {
                    case Keys.Enter: case Keys.D2: case Keys.NumPad2: Finish(RegionAction.Save); return true;
                    case Keys.Control | Keys.C: case Keys.D1: case Keys.NumPad1: Finish(RegionAction.Copy); return true;
                    case Keys.D3: case Keys.NumPad3: Finish(RegionAction.Upload); return true;
                    case Keys.D4: case Keys.NumPad4: Finish(RegionAction.Continue); return true;
                    case Keys.D5: case Keys.NumPad5: Finish(RegionAction.Ocr); return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ---------- result ----------

        /// <summary>Same as pressing the toolbar button / key for this action.</summary>
        public void PerformAction(RegionAction act) => Finish(act);

        void Finish(RegionAction act)
        {
            if (busy) return;
            if (act == RegionAction.Cancel || !sel.HasValue) { busy = true; onAction(RegionAction.Cancel, null, Rectangle.Empty); Close(); return; }
            busy = true;
            try
            {
                var r = Rectangle.Intersect(sel.Value.Rect, new Rectangle(Point.Empty, frozen.Size));
                if (r.Width < 1 || r.Height < 1) { busy = false; return; }
                var crop = frozen.Clone(r, PixelFormat.Format32bppArgb);
                onAction(act, crop, ScreenGeometry.ToScreen(screenBounds, r));
            }
            catch (Exception e)
            {
                // Clipboard held by another program, save folder gone…: stay open so the user can retry or press Esc.
                Doorbell.Core.Log.Write($"{act} failed, overlay stays open: {e.Message}");
                busy = false;
                return;
            }
            if (act != RegionAction.Continue) Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                frozen?.Dispose(); dimmed?.Dispose();
                labelFont.Dispose(); glyphFont.Dispose(); btnFont.Dispose(); pulse.Dispose();
            }
            base.Dispose(disposing);
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    }
}
