using System;
using System.IO;
using Doorbell.Core;
using Xunit;

public class AppSettingsTests
{
    [Fact]
    public void KeepsLastGoodCopyWhenFileIsHalfWritten()
    {
        var path = Path.Combine(Path.GetTempPath(), "doorbell-settings-" + Guid.NewGuid() + ".json");
        try
        {
            File.WriteAllText(path, "{\"saveDirectory\":\"C:\\\\x\",\"n\":1}");
            var s = new JsonSettingsFile(path, watch: false);
            Assert.Equal("C:\\x", s.Current["saveDirectory"]);

            File.WriteAllText(path, "{\"shortcuts\":");
            s.Reload();
            Assert.Equal("C:\\x", s.Current["saveDirectory"]);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void MissingFileGivesEmptySettings()
    {
        var s = new JsonSettingsFile(Path.Combine(Path.GetTempPath(), "nope-" + Guid.NewGuid() + ".json"), watch: false);
        Assert.Empty(s.Current);
    }
}
