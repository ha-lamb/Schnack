using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Schnack.Interop;

namespace Schnack.Views;

public partial class LivePreviewWindow : Window
{
    private static readonly SolidColorBrush Red = Freeze(Color.FromRgb(220, 53, 69));
    private static readonly SolidColorBrush Yellow = Freeze(Color.FromRgb(255, 193, 7));

    private static SolidColorBrush Freeze(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public LivePreviewWindow() => InitializeComponent();

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0)
            return;

        // Kein Fokus (Zielfenster bleibt vorn) und Klicks gehen durch auf das Fenster darunter.
        nint ex = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE);
        uint style = unchecked((uint)(long)ex);
        style |= Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TRANSPARENT;
        Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, unchecked((nint)(long)style));
    }

    public void SetText(string text) => PreviewText.Text = text;

    public void SetSmoothing(string label)
    {
        StatusDot.Fill = Yellow;
        PreviewText.Text = label;
    }

    public void ResetForRecording()
    {
        StatusDot.Fill = Red;
        PreviewText.Text = string.Empty;
    }
}
