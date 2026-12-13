using System.Windows;

namespace Schnack.Services.Internal;

/// <summary>Position des schwebenden Buttons; alle Werte in DIP.</summary>
internal static class FloatingButtonPlacement
{
    private const double Margin = 20;

    // Gespeicherte Position nur, wenn die Button-Mitte auf einem Monitor liegt — nach
    // Monitorwechsel läge er sonst unsichtbar außerhalb.
    public static Point Resolve(double? left, double? top, double size, Rect primaryWorkArea, Func<Point, bool> isOnScreen)
    {
        if (left is { } x && top is { } y && isOnScreen(new Point(x + size / 2, y + size / 2)))
            return new Point(x, y);

        return new Point(primaryWorkArea.Right - size - Margin, primaryWorkArea.Bottom - size - Margin);
    }
}
