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
