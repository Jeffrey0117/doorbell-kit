using System;
using System.Collections.Generic;
using System.Text;
using System.Web.Script.Serialization;
using Doorbell.Core;
using Xunit;

public class WakerTests
{
    // Decode the single --doorbell=<base64url(JSON)> switch the same way electron/doorbell.js does.
    static (string cmd, string[] args) Decode(string commandLine)
    {
        Assert.StartsWith("--doorbell=", commandLine);
        Assert.DoesNotContain(" ", commandLine);
        var b64 = commandLine.Substring("--doorbell=".Length).Replace('-', '+').Replace('_', '/');
        b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
        var o = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(Encoding.UTF8.GetString(Convert.FromBase64String(b64)));
        var args = Array.ConvertAll((object[])o["args"], a => (string)a);
        return ((string)o["cmd"], args);
    }

    [Fact]
    public void QueueKeepsOnlyLastOfEachCommand()
    {
        var sent = new List<string>();
        var w = new Waker(@"C:\app.exe", (exe, args) => sent.Add(args), exists: _ => true);
        w.Queue("saved", "a.png");
        w.Queue("saved", "b.png");
        w.Flush();
        Assert.Single(sent);
        var (cmd, args) = Decode(sent[0]);
        Assert.Equal("saved", cmd);
        Assert.Equal(new[] { "b.png" }, args);
        w.Flush();
        Assert.Single(sent);
    }

    [Fact]
    public void EncodesSpacesNegativeNumbersAndUnicodeAsOneSwitch()
    {
        var sent = new List<string>();
        var w = new Waker(@"C:\app.exe", (exe, args) => sent.Add(args), exists: _ => true);
        w.Send("ocr", @"C:\截圖 a\x.png", "-1920", "2");
        var (cmd, args) = Decode(sent[0]);
        Assert.Equal("ocr", cmd);
        Assert.Equal(new[] { @"C:\截圖 a\x.png", "-1920", "2" }, args);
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
