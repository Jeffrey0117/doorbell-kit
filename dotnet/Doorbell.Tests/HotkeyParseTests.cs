using System.Windows.Forms;
using Doorbell.Core;
using Xunit;

public class HotkeyParseTests
{
    [Fact]
    public void ShiftLetter()
    {
        Assert.True(Hotkey.TryParse("Shift+T", out var hk));
        Assert.Equal(Hotkey.MOD_SHIFT, hk.Modifiers);
        Assert.Equal(Keys.T, hk.Key);
    }

    [Fact]
    public void AltPrintScreen()
    {
        Assert.True(Hotkey.TryParse("Alt+PrintScreen", out var hk));
        Assert.Equal(Hotkey.MOD_ALT, hk.Modifiers);
        Assert.Equal(Keys.PrintScreen, hk.Key);
    }

    [Fact]
    public void BarePrintScreen()
    {
        Assert.True(Hotkey.TryParse("PrintScreen", out var hk));
        Assert.Equal(0u, hk.Modifiers);
        Assert.Equal(Keys.PrintScreen, hk.Key);
    }

    [Fact]
    public void CommandOrControlShiftDigit()
    {
        Assert.True(Hotkey.TryParse("CommandOrControl+Shift+5", out var hk));
        Assert.Equal(Hotkey.MOD_CONTROL | Hotkey.MOD_SHIFT, hk.Modifiers);
        Assert.Equal(Keys.D5, hk.Key);
    }

    [Fact]
    public void SuperAndFunctionKeys()
    {
        Assert.True(Hotkey.TryParse("Super+X", out var hk));
        Assert.Equal(Hotkey.MOD_WIN, hk.Modifiers);
        Assert.Equal(Keys.X, hk.Key);
        Assert.True(Hotkey.TryParse("Ctrl+F12", out var f));
        Assert.Equal(Keys.F12, f.Key);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Shift+")]
    [InlineData("Foo+T")]
    [InlineData("Shift+T+U")]
    public void Rejects(string accel)
    {
        Assert.False(Hotkey.TryParse(accel, out _));
    }
}
