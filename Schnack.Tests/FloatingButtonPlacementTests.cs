using System.Windows;
using Schnack.Services.Internal;

namespace Schnack.Tests;

public sealed class FloatingButtonPlacementTests
{
    private const double Size = 52;
    private static readonly Rect Primary = new(0, 0, 1920, 1040);

    // Zwei Full-HD-Monitore nebeneinander.
    private static bool OnScreen(Point p) => p.X >= 0 && p.X < 3840 && p.Y >= 0 && p.Y < 1080;

    private static Point Resolve(double? left, double? top) =>
        FloatingButtonPlacement.Resolve(left, top, Size, Primary, OnScreen);

    [Fact]
    public void SavedPositionOnSecondMonitor_IsKept() =>
        Assert.Equal(new Point(3000, 500), Resolve(3000, 500));

    [Theory]
    [InlineData(4040d, 1624d)]  // gespeichert auf einem größeren Monitor
    [InlineData(-500d, 100d)]
    [InlineData(3830d, 100d)]   // nur ein schmaler Rand sichtbar
    [InlineData(null, null)]
    public void MissingOrOffScreenPosition_FallsBackToBottomRight(double? left, double? top) =>
        Assert.Equal(new Point(1848, 968), Resolve(left, top));
}
