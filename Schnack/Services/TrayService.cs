using System.Windows;
using Schnack.Services.Internal;
using Schnack.Interop;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Controls.Primitives;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Microsoft.Extensions.Logging;
using Schnack.Localization;
using Schnack.Models;

namespace Schnack.Services;

public sealed class TrayService : ITrayService
{
    private readonly ILogger<TrayService> _logger;
    private readonly ISettingsService _settings;
    // Die verfügbaren Diktat-Optionen hängen daran, ob ein Schlüssel hinterlegt ist. Bewusst
    // der Dienst statt eines durchgereichten Bools: sonst hinge jeder spätere RebuildMenu an
    // einem Stand von vor Minuten.
    private readonly ISecretService _secrets;
    private readonly ICliRunner _cli;
    private TaskbarIcon? _taskbarIcon;
    private readonly Dictionary<DictationChoice, MenuItem> _choiceItems = [];
    private MenuItem? _floatingItem;
    private MenuItem? _updateItem;
    private bool _disposed;

    // Zustand, der einen Menü-Neuaufbau (Sprachwechsel) überleben muss
    private DictationChoice _currentChoice = DictationChoice.All[0];
    private RecordingState _currentState = RecordingState.Idle;
    private bool _floatingVisible;
    private string? _pendingUpdateVersion;

    public event EventHandler<DictationChoice>? ModeChangeRequested;
    public event EventHandler? SettingsRequested;
    public event EventHandler? AboutRequested;
    public event EventHandler? ToggleFloatingRecorderRequested;
    public event EventHandler? ApplyUpdateRequested;
    public event EventHandler? CheckForUpdatesRequested;
    public event EventHandler? ExitRequested;

    public TrayService(ILogger<TrayService> logger, ISettingsService settings, ISecretService secrets,
        ICliRunner cli)
    {
        _logger = logger;
        _settings = settings;
        _secrets = secrets;
        _cli = cli;
    }

    public void Initialize()
    {
        _taskbarIcon = new TaskbarIcon();

        var iconStream = Application.GetResourceStream(
            new Uri("pack://application:,,,/Resources/tray-icon.ico"))?.Stream;

        if (iconStream != null)
            _taskbarIcon.Icon = new System.Drawing.Icon(iconStream);

        _taskbarIcon.TrayLeftMouseDoubleClick += (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty);

        // Platzierung selbst übernehmen — siehe OnPreviewContextMenuOpen
        _taskbarIcon.PreviewTrayContextMenuOpen += OnPreviewContextMenuOpen;

        _taskbarIcon.ContextMenu = BuildContextMenu();
        _taskbarIcon.ForceCreate();
        UpdateState(_currentState);

        _logger.LogInformation("Tray initialized");
    }

    /// <summary>
    /// Baut das Kontextmenü in der aktuellen Sprache neu auf. Nötig, weil die Menü-Header
    /// beim Erzeugen fest in die MenuItems geschrieben werden — ein Sprachwechsel greift sonst nicht.
    /// </summary>
    public void RebuildMenu()
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            if (_taskbarIcon == null) return;
            _taskbarIcon.ContextMenu = BuildContextMenu();
            UpdateState(_currentState);
            _logger.LogInformation("Tray menu rebuilt");
        });
    }

    private ContextMenu BuildContextMenu()
    {
        var hintItem = new MenuItem
        {
            Header = string.Format(Strings.Tray_Hint, _settings.Settings.Hotkey),
            IsEnabled = false
        };

        _choiceItems.Clear();
        // Ohne aktive Glättung übersetzt niemand — dann nur die reinen Diktiersprachen zeigen.
        var settings = _settings.Settings;
        var smoothing = SmoothingPolicy.IsActive(settings, SmoothingPolicy.AccessAvailable(settings, _secrets, _cli));
        foreach (var choice in DictationChoice.Available(smoothing))
        {
            var item = new MenuItem
            {
                Header = choice.DisplayName,
                IsCheckable = true,
                IsChecked = choice == _currentChoice
            };
            var captured = choice;
            item.Click += (_, _) => ModeChangeRequested?.Invoke(this, captured);
            _choiceItems[choice] = item;
        }

        var settingsItem = new MenuItem { Header = Strings.Tray_Settings };
        settingsItem.Click += (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty);

        _floatingItem = new MenuItem
        {
            Header = Strings.Tray_FloatingButton,
            IsCheckable = true,
            IsChecked = _floatingVisible
        };
        _floatingItem.Click += (_, _) => ToggleFloatingRecorderRequested?.Invoke(this, EventArgs.Empty);

        var aboutItem = new MenuItem { Header = Strings.Tray_About };
        aboutItem.Click += (_, _) => AboutRequested?.Invoke(this, EventArgs.Empty);

        _updateItem = new MenuItem
        {
            Header = _pendingUpdateVersion is null
                ? string.Empty
                : string.Format(Strings.Tray_UpdateInstall, _pendingUpdateVersion),
            Visibility = _pendingUpdateVersion is null ? Visibility.Collapsed : Visibility.Visible
        };
        _updateItem.Click += (_, _) => ApplyUpdateRequested?.Invoke(this, EventArgs.Empty);

        var checkUpdatesItem = new MenuItem { Header = Strings.Tray_CheckUpdates };
        checkUpdatesItem.Click += (_, _) => CheckForUpdatesRequested?.Invoke(this, EventArgs.Empty);

        var exitItem = new MenuItem { Header = Strings.Tray_Exit };
        exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        var menu = new ContextMenu();
        menu.Items.Add(hintItem);
        menu.Items.Add(new Separator());
        foreach (var item in _choiceItems.Values)
            menu.Items.Add(item);
        menu.Items.Add(new Separator());
        menu.Items.Add(settingsItem);
        menu.Items.Add(_floatingItem);
        menu.Items.Add(aboutItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(_updateItem);
        menu.Items.Add(checkUpdatesItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(exitItem);

        return menu;
    }

    /// <summary>
    /// H.NotifyIcon setzt das Menü stur auf die Cursorposition (Placement = AbsolutePoint)
    /// und überlässt die Korrektur WPFs Popup-Automatik. Die greift aber nur, wenn die
    /// Menühöhe beim Öffnen schon bekannt ist — sonst wächst das Menü nach unten hinter
    /// die Taskleiste. ShowContextMenu ist nicht überschreibbar, deshalb brechen wir das
    /// Öffnen hier ab und machen es selbst.
    /// </summary>
    private void OnPreviewContextMenuOpen(object sender, RoutedEventArgs e)
    {
        var menu = _taskbarIcon?.ContextMenu;
        if (menu == null)
            return;

        e.Handled = true;   // verhindert die Platzierung durch die Bibliothek

        try
        {
            var scale = GetDpiScale();
            var cursor = GetCursorPositionDip(scale);
            var workArea = GetWorkAreaDip(scale);
            var size = MeasureMenu(menu);

            var position = TrayMenuPlacement.Place(cursor, size, workArea);
            menu.Placement = PlacementMode.AbsolutePoint;
            menu.HorizontalOffset = position.X;
            menu.VerticalOffset = position.Y;
        }
        catch (Exception ex)
        {
            // Lieber ein schlecht platziertes Menü als gar keines
            _logger.LogWarning("Tray menu placement failed: {Type}", ex.GetType().Name);
        }

        menu.IsOpen = true;

        // Ohne Vordergrund-Fokus bliebe das Menü offen, wenn man daneben klickt.
        // Das erledigt sonst die Bibliothek direkt nach dem Öffnen.
        if (PresentationSource.FromVisual(menu) is HwndSource source)
            Win32.SetForegroundWindow(source.Handle);
    }

    private double GetDpiScale()
    {
        try { return VisualTreeHelper.GetDpi(_taskbarIcon!).DpiScaleY; }
        catch { return 1.0; }
    }

    private static Point GetCursorPositionDip(double scale)
    {
        if (!Win32.GetCursorPos(out var p))
            return new Point(0, 0);
        return new Point(p.X / scale, p.Y / scale);
    }

    /// <summary>Arbeitsbereich des Monitors unter dem Cursor — nicht des Primärmonitors.</summary>
    private static Rect GetWorkAreaDip(double scale)
    {
        Win32.GetCursorPos(out var p);
        var monitor = Win32.MonitorFromPoint(p, Win32.MONITOR_DEFAULTTONEAREST);
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };

        if (monitor == 0 || !Win32.GetMonitorInfo(monitor, ref info))
            return SystemParameters.WorkArea;   // Rückfall: Primärmonitor

        var w = info.rcWork;
        return new Rect(w.Left / scale, w.Top / scale,
                        (w.Right - w.Left) / scale, (w.Bottom - w.Top) / scale);
    }

    /// <summary>Misst das Menü vor dem Öffnen; fällt auf eine Schätzung zurück, falls
    /// das Template noch nicht steht (kommt beim allerersten Öffnen vor).</summary>
    private static Size MeasureMenu(ContextMenu menu)
    {
        menu.ApplyTemplate();
        menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = menu.DesiredSize;

        if (size.Height > 0 && size.Width > 0)
            return size;

        // Grobschätzung aus dem bekannten Aufbau des Menüs
        const double itemHeight = 22, separatorHeight = 7, chrome = 8;
        double height = chrome, width = 240;
        foreach (var entry in menu.Items)
            height += entry is Separator ? separatorHeight : itemHeight;
        return new Size(width, height);
    }

    public void UpdateState(RecordingState state)
    {
        _currentState = state;
        Application.Current.Dispatcher.Invoke(() =>
        {
            if (_taskbarIcon == null) return;

            _taskbarIcon.ToolTipText = state switch
            {
                RecordingState.Idle => Strings.Tray_TooltipIdle,
                RecordingState.Recording => Strings.Tray_TooltipRecording,
                RecordingState.Processing => Strings.Tray_TooltipProcessing,
                _ => "Schnack"
            };
        });
    }

    public void UpdateMode(DictationChoice choice)
    {
        _currentChoice = choice;
        Application.Current.Dispatcher.Invoke(() =>
        {
            foreach (var (candidate, item) in _choiceItems)
                item.IsChecked = candidate == choice;
        });
    }

    public void UpdateFloatingButtonVisibility(bool visible)
    {
        _floatingVisible = visible;
        Application.Current.Dispatcher.Invoke(() =>
        {
            if (_floatingItem != null)
                _floatingItem.IsChecked = visible;
        });
    }

    public void ShowUpdateMenuItem(string version)
    {
        _pendingUpdateVersion = version;
        Application.Current.Dispatcher.Invoke(() =>
        {
            if (_updateItem == null) return;
            _updateItem.Header = string.Format(Strings.Tray_UpdateInstall, version);
            _updateItem.Visibility = Visibility.Visible;
        });
    }

    public void HideUpdateMenuItem()
    {
        _pendingUpdateVersion = null;
        Application.Current.Dispatcher.Invoke(() =>
        {
            if (_updateItem != null)
                _updateItem.Visibility = Visibility.Collapsed;
        });
    }

    public void ShowBalloonTip(string title, string message)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            _taskbarIcon?.ShowNotification(title, message, NotificationIcon.Info);
        });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _taskbarIcon?.Dispose();
    }
}
