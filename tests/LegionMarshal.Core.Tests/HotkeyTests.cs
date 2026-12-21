using System.Windows.Forms;
using LegionMarshal.Core.Services;
using Xunit;

namespace LegionMarshal.Core.Tests;

public sealed class HotkeyTests
{
    [Theory]
    [InlineData("Ctrl+Shift+F12")]
    [InlineData("Ctrl+Alt+L")]
    [InlineData("Alt+1")]
    [InlineData("Shift+Win+F23")] // the Copilot key
    [InlineData("F13")]
    [InlineData("Ctrl+Oemtilde")]
    public void Shortcuts_round_trip(string text) => Assert.Equal(text, Hotkey.Parse(text)?.ToString());

    [Fact]
    public void Default_is_g_helpers() => Assert.Equal(Hotkey.Default, Hotkey.Parse("ctrl + shift + f12"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("L")]         // would swallow the letter everywhere
    [InlineData("Shift+L")]
    [InlineData("F5")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+ControlKey")]
    [InlineData("Hyper+L")]
    [InlineData("Ctrl+99999")]
    public void Unusable_shortcuts_are_rejected(string? text) => Assert.Null(Hotkey.Parse(text));

    [Fact]
    public void Every_key_a_keyboard_can_send_survives_the_round_trip()
    {
        foreach (var key in Enum.GetValues<Keys>().Where(k => (int)k is > 0 and < 256 && !Hotkey.IsModifier(k)).Distinct())
        {
            var hotkey = new Hotkey(true, false, false, false, key);
            Assert.Equal(hotkey, Hotkey.Parse(hotkey.ToString()));
        }
    }
}
