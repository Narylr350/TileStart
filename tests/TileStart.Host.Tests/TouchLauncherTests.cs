namespace TileStart.Host.Tests;

public sealed class TouchLauncherTests
{
    [Theory]
    [InlineData(2, 100u, 90u, 140u, true)]
    [InlineData(0, 100u, 90u, 140u, false)]
    [InlineData(1, 100u, 90u, 140u, false)]
    [InlineData(2, 100u, 100u, 140u, false)]
    [InlineData(2, 100u, 90u, 1600u, false)]
    [InlineData(2, uint.MaxValue - 10, 90u, 20u, true)]
    public void OnlyRecentSuppressedNonKeyboardInputCanRelay(int flags, uint lastInput, uint keyboard, uint now, bool expected)
    {
        Assert.Equal(expected, TouchLauncher.IsRecentTouch(flags, lastInput, keyboard, now));
    }
}
