using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Schnack.Interop;
using Schnack.Models;
using Schnack.Services.Internal;
using Schnack.Views;

namespace Schnack.Services;

public sealed class FloatingRecordUiService : IFloatingRecordUi
{
    private readonly ISettingsService _settingsService;
    private FloatingRecordWindow? _window;
    private bool _disposed;

    public FloatingRecordUiService(ISettingsService settingsService)
    {
        _settingsService = settingsService;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    public event EventHandler? ToggleRecordingRequested;
    public event EventHandler? VisibilityChanged;

    public bool IsVisible => _window?.IsVisible ?? false;

    public void ShowOrActivate()
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            if (_window == null)
            {
                _window = new FloatingRecordWindow();
                _window.ToggleRecording += (_, _) => ToggleRecordingRequested?.Invoke(this, EventArgs.Empty);
                _window.HideRequested += (_, _) => Hide();
                _window.DragCompleted += (_, _) => SavePosition();
                _window.Closed += (_, _) =>
                {
                    _window = null;
                    VisibilityChanged?.Invoke(this, EventArgs.Empty);
                };
            }

            ApplyPosition();
            _window.Show();
            VisibilityChanged?.Invoke(this, EventArgs.Empty);
        });
    }

    public void Hide()
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            _window?.Hide();
            VisibilityChanged?.Invoke(this, EventArgs.Empty);
        });
    }

    // Gespeichert wird nur nach dem Ziehen; die Ausweichposition überschreibt sie nicht.
    private void ApplyPosition()
    {
        if (_window == null)
            return;

        var s = _settingsService.Settings;
        var scale = VisualTreeHelper.GetDpi(_window).DpiScaleX;
        var position = FloatingButtonPlacement.Resolve(
            s.FloatingButtonLeft, s.FloatingButtonTop, _window.Width, SystemParameters.WorkArea,
            center => Win32.MonitorFromPoint(
                new Win32.POINT { X = (int)(center.X * scale), Y = (int)(center.Y * scale) },
                Win32.MONITOR_DEFAULTTONULL) != 0);
        _window.Left = position.X;
        _window.Top = position.Y;
    }

    // BeginInvoke: erst nachdem WPF den neuen Arbeitsbereich übernommen hat.
    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        Application.Current?.Dispatcher.BeginInvoke(ApplyPosition, DispatcherPriority.Background);

    private void SavePosition()
    {
        if (_window == null) return;
        var updated = _settingsService.Settings with
        {
            FloatingButtonLeft = _window.Left,
            FloatingButtonTop = _window.Top
        };
        _settingsService.UpdateSettings(updated);
        _ = _settingsService.SaveAsync();
    }

    public void ApplyLanguage()
    {
        Application.Current.Dispatcher.Invoke(() => _window?.ApplyLocalization());
    }

    public void SetRecordingState(RecordingState state)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            if (_window == null)
                return;

            _window.SetRecordingVisual(
                isRecording: state == RecordingState.Recording,
                isProcessing: state == RecordingState.Processing);
        });
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;

        try
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                if (_window != null)
                {
                    _window.Close();
                    _window = null;
                }
            });
        }
        catch
        {
            // Shutdown: Dispatcher kann bereits beendet sein
        }
    }
}
