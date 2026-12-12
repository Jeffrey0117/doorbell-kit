using System.Collections.Generic;
using Doorbell.Core;
using Xunit;

public class WakerTests
{
    [Fact]
    public void QueueKeepsOnlyLastOfEachCommand()
    {
        var sent = new List<string>();
        var w = new Waker(@"C:\app.exe", (exe, args) => sent.Add(args), exists: _ => true);
        w.Queue("saved", "a.png");
        w.Queue("saved", "b.png");
        w.Flush();
        Assert.Equal(new[] { "--doorbell saved \"b.png\"" }, sent);
        w.Flush();
        Assert.Single(sent);
    }

    [Fact]
    public void QuotesArgumentsWithSpaces()
    {
        var sent = new List<string>();
        var w = new Waker(@"C:\app.exe", (exe, args) => sent.Add(args), exists: _ => true);
        w.Send("ocr", @"C:\a b\x.png", "1", "2");
        Assert.Equal("--doorbell ocr \"C:\\a b\\x.png\" \"1\" \"2\"", sent[0]);
    }

    [Fact]
    public void MissingExeDoesNotThrow()
    {
        var sent = new List<string>();
        var w = new Waker(@"C:\missing.exe", (exe, args) => sent.Add(args), exists: _ => false);
        w.Send("show");
        Assert.Empty(sent);
    }
}
