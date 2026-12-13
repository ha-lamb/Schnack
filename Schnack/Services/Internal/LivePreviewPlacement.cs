using System.Windows;

namespace Schnack.Services.Internal;

/// <summary>Lage des Vorschaufensters: unten mittig über der Taskleiste; alle Werte in DIP.</summary>
internal static class LivePreviewPlacement
{
    private const double WidthShare = 0.4;
    private const double MaxWidth = 800;
    private const double BottomMargin = 12;

    public static Rect Compute(Rect workArea, double height)
    {
        var width = Math.Min(workArea.Width * WidthShare, MaxWidth);
        return new Rect(
            workArea.Left + (workArea.Width - width) / 2,
            workArea.Bottom - BottomMargin - height,
            width,
            height);
    }
}
