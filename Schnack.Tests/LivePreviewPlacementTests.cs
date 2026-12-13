using System.Windows;
using Schnack.Services.Internal;

namespace Schnack.Tests;

public sealed class LivePreviewPlacementTests
{
    private const double Height = 90;

    [Fact]
    public void FullHd_UsesFortyPercent_Centered()
    {
        var r = LivePreviewPlacement.Compute(new Rect(0, 0, 1920, 1040), Height);
        Assert.Equal(new Rect(576, 1040 - 12 - Height, 768, Height), r);
    }

    [Fact]
    public void Ultrawide_IsCappedAt800()
    {
        var r = LivePreviewPlacement.Compute(new Rect(0, 0, 4096, 1680), Height);
        Assert.Equal(800, r.Width);
        Assert.Equal(1648, r.X);
    }

    [Fact]
    public void SecondMonitor_KeepsOffset()
    {
        var r = LivePreviewPlacement.Compute(new Rect(1920, 0, 1920, 1040), Height);
        Assert.Equal(1920 + 576, r.X);
    }
}
