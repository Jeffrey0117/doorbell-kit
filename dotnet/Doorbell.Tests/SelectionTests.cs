using System.Drawing;
using Doorbell.Region;
using Xunit;

public class SelectionTests
{
    static readonly Size Screen = new Size(1920, 1080);

    [Fact]
    public void FromDragNormalisesCorners()
    {
        var s = Selection.FromDrag(new Point(50, 60), new Point(10, 20));
        Assert.Equal(new Rectangle(10, 20, 40, 40), s.Rect);
    }

    [Fact]
    public void ResizeKeepsMinimumTenByTen()
    {
        var s = new Selection(new Rectangle(100, 100, 50, 50)).Resize(Handle.BottomRight, -100, -100, Screen);
        Assert.Equal(new Rectangle(100, 100, 10, 10), s.Rect);
    }

    [Fact]
    public void ResizeStaysInsideScreen()
    {
        var s = new Selection(new Rectangle(10, 10, 50, 50)).Resize(Handle.TopLeft, -30, -30, Screen);
        Assert.Equal(new Rectangle(0, 0, 60, 60), s.Rect);
    }

    [Fact]
    public void MoveIsClampedToScreen()
    {
        var s = new Selection(new Rectangle(1800, 10, 100, 100)).Move(200, -50, Screen);
        Assert.Equal(new Rectangle(1820, 0, 100, 100), s.Rect);
    }

    [Fact]
    public void HitTestFindsHandlesInsideAndOutside()
    {
        var s = new Selection(new Rectangle(100, 100, 200, 100));
        Assert.Equal(Handle.TopLeft, s.HitTest(new Point(101, 99)));
        Assert.Equal(Handle.BottomRight, s.HitTest(new Point(300, 200)));
        Assert.Equal(Handle.MiddleRight, s.HitTest(new Point(300, 150)));
        Assert.Equal(Handle.Move, s.HitTest(new Point(200, 150)));
        Assert.Null(s.HitTest(new Point(10, 10)));
    }

    [Fact]
    public void TooSmallDragIsNotASelection()
    {
        Assert.False(Selection.FromDrag(new Point(0, 0), new Point(5, 30)).IsUsable);
        Assert.True(Selection.FromDrag(new Point(0, 0), new Point(10, 10)).IsUsable);
    }
}

public class ScreenGeometryTests
{
    [Fact]
    public void OverlayRectToScreenRect()
    {
        var r = ScreenGeometry.ToScreen(new Rectangle(1920, 0, 2560, 1440), new Rectangle(100, 50, 200, 100));
        Assert.Equal(new Rectangle(2020, 50, 200, 100), r);
    }

    [Fact]
    public void ToolbarGoesBelowThenAboveThenInside()
    {
        var bounds = new Size(1000, 800);
        var tb = new Size(300, 56);
        Assert.Equal(new Point(400, 308), ScreenGeometry.ToolbarPosition(new Rectangle(100, 100, 600, 200), tb, bounds));
        Assert.Equal(new Point(400, 636), ScreenGeometry.ToolbarPosition(new Rectangle(100, 700, 600, 90), tb, bounds));
        Assert.Equal(new Point(400, 731), ScreenGeometry.ToolbarPosition(new Rectangle(100, 10, 600, 785), tb, bounds));
    }
}

public class SelectionClampTests
{
    [Fact]
    public void DragPastTheScreenEdgeIsClamped()
    {
        var s = Selection.FromDrag(new System.Drawing.Point(100, 100), new System.Drawing.Point(2500, -50), new System.Drawing.Size(1920, 1080));
        Assert.Equal(new System.Drawing.Rectangle(100, 0, 1820, 100), s.Rect);
    }
}

public class RegionOverlayTests
{
    [Fact]
    public void AFailingActionDoesNotLeaveTheOverlayStuck()
    {
        int calls = 0;
        using (var frozen = new System.Drawing.Bitmap(200, 100))
        using (var o = new RegionOverlay((System.Drawing.Bitmap)frozen.Clone(), new System.Drawing.Rectangle(0, 0, 200, 100),
            (a, crop, r) => { calls++; crop?.Dispose(); if (calls == 1) throw new System.IO.IOException("clipboard busy"); }))
        {
            o.SetSelectionForTest(new System.Drawing.Rectangle(10, 10, 50, 50));
            o.PerformAction(RegionAction.Continue);
            o.PerformAction(RegionAction.Continue);
            Assert.Equal(2, calls);
        }
    }

    static void Mouse(RegionOverlay o, string method, System.Windows.Forms.MouseButtons button)
    {
        var m = typeof(RegionOverlay).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        m.Invoke(o, new object[] { new System.Windows.Forms.MouseEventArgs(button, 1, 100, 50, 0) });
    }

    // Closing on right-button DOWN let the right-button UP fall through to the window underneath,
    // which then opened its own context menu. The overlay must act on UP, so both halves land on it.
    [Fact]
    public void RightClickCancelsOnReleaseNotOnPress()
    {
        var acts = new System.Collections.Generic.List<RegionAction>();
        using (var frozen = new System.Drawing.Bitmap(200, 100))
        using (var o = new RegionOverlay((System.Drawing.Bitmap)frozen.Clone(), new System.Drawing.Rectangle(0, 0, 200, 100),
            (a, crop, r) => { acts.Add(a); crop?.Dispose(); }))
        {
            Mouse(o, "OnMouseDown", System.Windows.Forms.MouseButtons.Right);
            Assert.Empty(acts);
            Mouse(o, "OnMouseUp", System.Windows.Forms.MouseButtons.Right);
            Assert.Equal(new[] { RegionAction.Cancel }, acts);
        }
    }

    [Fact]
    public void RightClickWithASelectionClearsItOnRelease()
    {
        var acts = new System.Collections.Generic.List<RegionAction>();
        using (var frozen = new System.Drawing.Bitmap(200, 100))
        using (var o = new RegionOverlay((System.Drawing.Bitmap)frozen.Clone(), new System.Drawing.Rectangle(0, 0, 200, 100),
            (a, crop, r) => { acts.Add(a); crop?.Dispose(); }))
        {
            o.SetSelectionForTest(new System.Drawing.Rectangle(10, 10, 50, 50));
            Mouse(o, "OnMouseDown", System.Windows.Forms.MouseButtons.Right);
            Mouse(o, "OnMouseUp", System.Windows.Forms.MouseButtons.Right);
            Assert.Empty(acts);
            Mouse(o, "OnMouseDown", System.Windows.Forms.MouseButtons.Right);
            Mouse(o, "OnMouseUp", System.Windows.Forms.MouseButtons.Right);
            Assert.Equal(new[] { RegionAction.Cancel }, acts);
        }
    }
}
