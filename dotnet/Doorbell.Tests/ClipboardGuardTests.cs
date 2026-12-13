using System;
using Doorbell.Core;
using Xunit;

public class ClipboardGuardTests
{
    static readonly DateTime T0 = new DateTime(2026, 12, 14, 6, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void NothingToReportBeforeAnyCopy()
    {
        var g = new ClipboardGuard(TimeSpan.FromSeconds(60));
        Assert.Null(g.Overwritten(5, T0));
    }

    [Fact]
    public void OwnWriteIsNotAnOverwrite()
    {
        var g = new ClipboardGuard(TimeSpan.FromSeconds(60));
        g.MarkOwn(10, T0);
        Assert.Null(g.Overwritten(10, T0.AddMilliseconds(5)));
        // still armed: a later foreign write is reported
        Assert.Equal(2.0, g.Overwritten(11, T0.AddSeconds(2)));
    }

    [Fact]
    public void ForeignWriteInsideWindowReportsSecondsSinceCopy()
    {
        var g = new ClipboardGuard(TimeSpan.FromSeconds(60));
        g.MarkOwn(10, T0);
        Assert.Equal(2.5, g.Overwritten(11, T0.AddSeconds(2.5)));
    }

    [Fact]
    public void ReportsOnlyOncePerCopy()
    {
        var g = new ClipboardGuard(TimeSpan.FromSeconds(60));
        g.MarkOwn(10, T0);
        Assert.NotNull(g.Overwritten(11, T0.AddSeconds(1)));
        Assert.Null(g.Overwritten(12, T0.AddSeconds(2)));
    }

    [Fact]
    public void ForeignWriteAfterWindowIsIgnored()
    {
        var g = new ClipboardGuard(TimeSpan.FromSeconds(60));
        g.MarkOwn(10, T0);
        Assert.Null(g.Overwritten(11, T0.AddSeconds(61)));
        Assert.Null(g.Overwritten(12, T0.AddSeconds(62)));
    }

    [Fact]
    public void NewCopyRearms()
    {
        var g = new ClipboardGuard(TimeSpan.FromSeconds(60));
        g.MarkOwn(10, T0);
        Assert.NotNull(g.Overwritten(11, T0.AddSeconds(1)));
        g.MarkOwn(20, T0.AddSeconds(5));
        Assert.Equal(1.0, g.Overwritten(21, T0.AddSeconds(6)));
    }
}
