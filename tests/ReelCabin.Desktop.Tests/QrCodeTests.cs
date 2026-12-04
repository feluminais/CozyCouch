using ReelCabin.Desktop.Controls;

namespace ReelCabin.Desktop.Tests;

public sealed class QrCodeTests
{
    private const int QuietZone = 4;

    [Fact]
    public void AnInvite_FitsWithAQuietZoneAndTheThreeFinderSquares()
    {
        var invite = "mb1-" + new string('A', 400);

        var modules = QrCode.Modules(invite);
        var side = modules.GetLength(0);

        Assert.Equal(side, modules.GetLength(1));
        Assert.InRange(side, 21 + 2 * QuietZone, 177 + 2 * QuietZone);
        for (var i = 0; i < side; i++)
        {
            Assert.False(modules[0, i]);
            Assert.False(modules[i, 0]);
        }

        // Each finder's outer ring starts right inside the quiet zone: top left, top right, bottom left.
        Assert.True(modules[QuietZone, QuietZone]);
        Assert.True(modules[QuietZone, side - QuietZone - 1]);
        Assert.True(modules[side - QuietZone - 1, QuietZone]);
        Assert.False(modules[side - QuietZone - 1, side - QuietZone - 1]);
    }
}
