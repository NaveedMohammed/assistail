using Xunit;

namespace Assistail.Tests;

public class HotkeyTests
{
    [Theory]
    [InlineData("Ctrl+Alt+Space", "Ctrl+Alt+Space")]
    [InlineData("alt + ctrl + t", "Ctrl+Alt+T")]                  // any order, any case, spaces
    [InlineData("Control+Shift+Alt+V", "Ctrl+Alt+Shift+V")]
    [InlineData("Win+Shift+F5", "Win+Shift+F5")]
    [InlineData("Windows+1", "Win+1")]                            // digits come back without the "D"
    [InlineData("Ctrl+Alt+0", "Ctrl+Alt+0")]
    public void Parses_and_formats(string input, string expected)
    {
        Assert.True(Hotkey.TryParse(input, out var hk));
        Assert.Equal(expected, hk.Text);
        Assert.NotEqual(0u, hk.Vk);
    }

    [Fact]
    public void Modifier_bits()
    {
        Assert.True(Hotkey.TryParse("Ctrl+Alt+T", out var hk));
        Assert.Equal(Native.MOD_CONTROL | Native.MOD_ALT, hk.Modifiers);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Ctrl+Alt")]          // no key
    [InlineData("Ctrl+Banana")]       // not a key
    public void Rejects_bad_input(string? input) => Assert.False(Hotkey.TryParse(input, out _));
}
