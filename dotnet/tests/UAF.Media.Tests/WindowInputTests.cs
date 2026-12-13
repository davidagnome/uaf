using UAF.Media;

namespace UAF.Media.Tests;

/// <summary>The host-level window gestures, which must not reach the game as menu input.</summary>
public class WindowInputTests
{
    [Fact]
    public void F11_toggles_fullscreen()
    {
        Assert.True(WindowInput.TogglesFullscreen(InputEvent.KeyDown(VirtualKey.F11)));
    }

    [Fact]
    public void Alt_enter_toggles_fullscreen()
    {
        Assert.True(WindowInput.TogglesFullscreen(
            InputEvent.KeyDown(VirtualKey.Return, KeyModifiers.Alt)));
    }

    [Fact]
    public void A_plain_enter_does_not()
    {
        Assert.False(WindowInput.TogglesFullscreen(InputEvent.KeyDown(VirtualKey.Return)));
        Assert.False(WindowInput.TogglesFullscreen(
            InputEvent.KeyDown(VirtualKey.Return, KeyModifiers.Control)));
    }

    [Fact]
    public void Key_up_does_not_toggle()
    {
        Assert.False(WindowInput.TogglesFullscreen(InputEvent.KeyUp(VirtualKey.F11)));
    }
}
