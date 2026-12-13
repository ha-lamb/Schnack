using System.Windows;
using System.Windows.Media;
using Schnack.Interop;
using Schnack.Localization;
using Schnack.Services.Internal;
using Schnack.Views;

namespace Schnack.Services;

public sealed class LivePreviewUiService : ILivePreviewUi
{
    private LivePreviewWindow? _window;
    private bool _disposed;

    public void Show(nint targetHwnd) => OnUi(() =>
    {
        _window ??= new LivePreviewWindow();
        _window.ResetForRecording();

        var scale = VisualTreeHelper.GetDpi(_window).DpiScaleX;
        var bounds = LivePreviewPlacement.Compute(WorkAreaDip(targetHwnd, scale), _window.Height);
        _window.Left = bounds.Left;
        _window.Top = bounds.Top;
        _window.Width = bounds.Width;
        _window.Show();
    });

    public void SetText(string text) => OnUi(() => _window?.SetText(text));

    public void SetSmoothing() => OnUi(() => _window?.SetSmoothing(Strings.LivePreview_Smoothing));

    public void Close() => OnUi(() => _window?.Hide());

    // Arbeitsbereich des Monitors, auf dem das Zielfenster steht — dort schaut der Nutzer hin.
    private static Rect WorkAreaDip(nint targetHwnd, double scale)
    {
        if (targetHwnd == 0)
            return SystemParameters.WorkArea;

        var monitor = Win32.MonitorFromWindow(targetHwnd, Win32.MONITOR_DEFAULTTOPRIMARY);
        var info = new Win32.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Win32.MONITORINFO>() };
        if (monitor == 0 || !Win32.GetMonitorInfo(monitor, ref info))
            return SystemParameters.WorkArea;

        // Schnack ist system-DPI-aware: Windows liefert die Pixel bereits auf die System-DPI skaliert.
        var r = info.rcWork;
        return new Rect(r.Left / scale, r.Top / scale, (r.Right - r.Left) / scale, (r.Bottom - r.Top) / scale);
    }

    private static void OnUi(Action action)
    {
        try
        {
            Application.Current?.Dispatcher.Invoke(action);
        }
        catch (TaskCanceledException)
        {
            // Shutdown: Dispatcher ist bereits beendet.
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        OnUi(() =>
        {
            _window?.Close();
            _window = null;
        });
    }
}
