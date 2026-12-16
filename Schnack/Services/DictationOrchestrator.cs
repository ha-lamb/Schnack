using System.Diagnostics;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Schnack.Localization;
using Schnack.Models;
using Schnack.Services.Internal;

namespace Schnack.Services;

public sealed class DictationOrchestrator : IDictationOrchestrator
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ISettingsService _settingsService;
    private readonly ISecretService _secretService;
    private readonly ICliRunner _cliRunner;
    private readonly ITranscriptionService _transcriptionService;
    private readonly IRecordingService _recordingService;
    private readonly ITextInsertionService _textInsertionService;
    private readonly ITrayService _trayService;
    private readonly IFloatingRecordUi _floatingRecordUi;
    private readonly ILivePreviewUi _livePreview;
    private readonly ILogger<DictationOrchestrator> _logger;

    // Thread-safe state: values from RecordingState enum
    private int _recordingState;
    private nint _cachedTargetHwnd;
    private CancellationTokenSource? _pipelineCts;
    private bool _disposed;

    private static readonly TimeSpan LiveInterval = TimeSpan.FromSeconds(1.5);
    private (CancellationTokenSource Cts, Task Loop)? _live;

    // Ohne Schlüssel läuft die Pipeline still über den Passthrough. Damit der Nutzer nicht
    // rätselt, warum der Text ungeglättet ankommt, gibt es genau einen Hinweis pro Sitzung.
    private bool _missingKeyReported;

    public DictationMode CurrentMode { get; set; } = DictationMode.Correct;

    public RecordingState State => (RecordingState)_recordingState;

    public DictationOrchestrator(
        IServiceProvider serviceProvider,
        ISettingsService settingsService,
        ISecretService secretService,
        ICliRunner cliRunner,
        ITranscriptionService transcriptionService,
        IRecordingService recordingService,
        ITextInsertionService textInsertionService,
        ITrayService trayService,
        IFloatingRecordUi floatingRecordUi,
        ILivePreviewUi livePreview,
        ILogger<DictationOrchestrator> logger)
    {
        _serviceProvider = serviceProvider;
        _settingsService = settingsService;
        _secretService = secretService;
        _cliRunner = cliRunner;
        _transcriptionService = transcriptionService;
        _recordingService = recordingService;
        _textInsertionService = textInsertionService;
        _trayService = trayService;
        _floatingRecordUi = floatingRecordUi;
        _livePreview = livePreview;
        _logger = logger;
    }

    public Task ToggleRecordingAsync(nint foregroundHwnd)
    {
        int prev = Interlocked.CompareExchange(ref _recordingState, (int)RecordingState.Recording, (int)RecordingState.Idle);
        if (prev == (int)RecordingState.Idle)
        {
            _cachedTargetHwnd = foregroundHwnd;
            StartRecording();
            return Task.CompletedTask;
        }

        prev = Interlocked.CompareExchange(ref _recordingState, (int)RecordingState.Processing, (int)RecordingState.Recording);
        if (prev == (int)RecordingState.Recording)
            return StopAndProcessAsync();

        // Processing läuft bereits — Toggle wird ignoriert
        return Task.CompletedTask;
    }

    private void StartRecording()
    {
        try
        {
            var tempDir = _settingsService.Settings.TempAudioPath
                ?? Path.Combine(Path.GetTempPath(), "Schnack");
            // InvariantCulture: der Dateiname darf nicht von der eingestellten Kultur abhängen
            var wavPath = Path.Combine(tempDir,
                $"rec_{DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture)}.wav");

            _recordingService.StartRecording(wavPath);
            _trayService.UpdateState(RecordingState.Recording);
            _floatingRecordUi.SetRecordingState(RecordingState.Recording);
            StartLivePreview();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex.GetType().Name + ": Failed to start recording");
            Interlocked.Exchange(ref _recordingState, (int)RecordingState.Idle);
            _trayService.UpdateState(RecordingState.Idle);
            _floatingRecordUi.SetRecordingState(RecordingState.Idle);
            _trayService.ShowBalloonTip(Strings.Balloon_MicErrorTitle, Strings.Balloon_MicErrorStart);
        }
    }

    private void StartLivePreview()
    {
        var settings = _settingsService.Settings;
        var smoothing = SmoothingPolicy.IsActive(settings,
            SmoothingPolicy.AccessAvailable(settings, _secretService, _cliRunner));
        if (!LivePreviewPolicy.IsActive(settings, smoothing))
            return;

        _livePreview.Show(_cachedTargetHwnd);
        var cts = new CancellationTokenSource();
        var loop = Task.Run(() => LiveTranscriptionLoop.RunAsync(
            _recordingService.SnapshotSamples,
            (samples, ct) => _transcriptionService.TranscribeSamplesAsync(samples, ct),
            _livePreview.SetText,
            LiveInterval,
            _logger,
            cts.Token));
        _live = (cts, loop);
    }

    // Abwarten, bevor der Endlauf startet: sonst rechneten Live- und Endlauf gleichzeitig auf der GPU.
    private async Task StopLivePreviewAsync()
    {
        if (_live is not { } live)
            return;
        _live = null;

        live.Cts.Cancel();
        try { await live.Loop; }
        catch (Exception ex) { _logger.LogDebug("Live loop ended with {Type}", ex.GetType().Name); }
        live.Cts.Dispose();
    }

    private Task StopAndProcessAsync()
    {
        // Vorheriger Lauf ist sicher beendet (State-Machine erlaubt Stop nur nach Idle→Recording),
        // daher kann der alte CTS hier gefahrlos entsorgt werden.
        _pipelineCts?.Dispose();
        _pipelineCts = new CancellationTokenSource();
        var token = _pipelineCts.Token;

        // Pipeline darf nicht auf dem UI-Thread laufen: StopRecording() blockiert mit Wait() und
        // verklemmt sich mit Tray/WPF und NAudio-Callbacks.
        return Task.Run(async () =>
        {
            try
            {
                await RunPipelineAsync(token);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex.GetType().Name + ": Pipeline task faulted");
            }
        }, token);
    }

    private async Task RunPipelineAsync(CancellationToken ct)
    {
        string? wavPath = null;
        try
        {
            _logger.LogDebug("Pipeline start, thread {Thread}", Environment.CurrentManagedThreadId);
            var livePreviewShown = _live != null;
            await StopLivePreviewAsync();
            wavPath = _recordingService.StopRecording();
            _logger.LogDebug("Recording stop completed, wav path length {Len}", wavPath.Length);
            _trayService.UpdateState(RecordingState.Processing);
            _floatingRecordUi.SetRecordingState(RecordingState.Processing);

            // Nachbearbeitung pro Lauf auflösen (Keyed DI, bewusste Ausnahme von der
            // Konstruktor-Injection — Dienst und Glättung sind zur Laufzeit umschaltbar).
            // Ohne Glättung liefert SmoothingPolicy den Passthrough-Schlüssel; die Auflösung
            // bleibt dadurch einheitlich, ohne Sonderpfad in der State-Machine.
            var settings = _settingsService.Settings;
            var keyAvailable = SmoothingPolicy.AccessAvailable(settings, _secretService, _cliRunner);
            var smoothing = SmoothingPolicy.IsActive(settings, keyAvailable);
            var postProcessingService = _serviceProvider.GetRequiredKeyedService<IPostProcessingService>(
                SmoothingPolicy.PostProcessingKey(settings, keyAvailable));

            if (settings.TextSmoothing && !keyAvailable)
                ReportMissingKeyOnce(settings);

            if (livePreviewShown && smoothing)
                _livePreview.SetSmoothing();

            _logger.LogDebug("Transcription phase, smoothing: {Smoothing}, service: {Service}",
                smoothing, settings.AiService);
            var phaseStarted = Stopwatch.GetTimestamp();
            var transcript = await _transcriptionService.TranscribeAsync(wavPath, ct);
            _logger.LogDebug("Transcription finished in {Ms} ms, empty: {Empty}",
                (long)Stopwatch.GetElapsedTime(phaseStarted).TotalMilliseconds,
                string.IsNullOrWhiteSpace(transcript));

            if (string.IsNullOrWhiteSpace(transcript))
            {
                _trayService.ShowBalloonTip(Strings.Balloon_AppTitle, Strings.Balloon_NoSpeech);
                return;
            }

            _logger.LogDebug("Post-processing phase");
            phaseStarted = Stopwatch.GetTimestamp();
            // Effektiver Modus aus den Settings ableiten statt aus der mutablen CurrentMode-
            // Property: ohne Glättung kann niemand übersetzen, und die Property wird von drei
            // Stellen gesetzt — ein vergessener Pfad hieße sonst still nicht übersetzt.
            var effectiveMode = LivePreviewPolicy.EffectiveMode(settings, smoothing);
            ClaudeProcessResult result;
            (string Title, string Message)? fallback = null;
            try
            {
                result = await postProcessingService.ProcessAsync(transcript, effectiveMode, ct);
                if (string.IsNullOrWhiteSpace(result.Text))
                    throw new SchnackException(SchnackError.EmptyApiResponse, "Post-processing returned no text");
            }
            // Ein Timeout kommt als TaskCanceledException; nur ct selbst bedeutet echten Abbruch.
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogWarning("Post-processing failed, inserting raw text: {Type}", ex.GetType().Name);
                result = new ClaudeProcessResult(transcript, false);
                fallback = DescribeError(ex);
            }
            _logger.LogDebug("Post-processing finished in {Ms} ms",
                (long)Stopwatch.GetElapsedTime(phaseStarted).TotalMilliseconds);

            if (effectiveMode == DictationMode.Correct)
                WarnIfLengthDeviates(transcript, result.Text);

            _logger.LogDebug("Text insertion phase");
            _livePreview.Close();
            if (_cachedTargetHwnd == 0)
            {
                await Application.Current.Dispatcher.InvokeAsync(() => ClipboardText.Set(result.Text));
                _trayService.ShowBalloonTip(Strings.Error_NoTargetWindowTitle, Strings.Error_NoTargetWindowClipboard);
                return;
            }
            await _textInsertionService.InsertTextAsync(_cachedTargetHwnd, result.Text, ct);

            // Erst nach dem Einfügen melden — Windows zeigt nur den zuletzt gesendeten Ballon.
            if (fallback is { } failed)
                _trayService.ShowBalloonTip(failed.Title, $"{failed.Message} {Strings.Balloon_RawTextInserted}");
            else if (result.IsPossiblyTruncated)
                _trayService.ShowBalloonTip(Strings.Balloon_HintTitle, Strings.Balloon_Truncated);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            _logger.LogInformation("Pipeline cancelled");
        }
        catch (Exception ex)
        {
            if (ex is SchnackException schnack)
                _logger.LogWarning("Pipeline error: {Code}", schnack.Code);
            else
                _logger.LogError(ex.GetType().Name + ": Pipeline error");
            var (title, message) = DescribeError(ex);
            _trayService.ShowBalloonTip(title, message);
        }
        finally
        {
            _logger.LogDebug("Pipeline finally, resetting state");
            _livePreview.Close();
            if (wavPath != null && File.Exists(wavPath))
            {
                try { File.Delete(wavPath); }
                catch { /* ignore cleanup failures */ }
            }
            Interlocked.Exchange(ref _recordingState, (int)RecordingState.Idle);
            _trayService.UpdateState(RecordingState.Idle);
            _floatingRecordUi.SetRecordingState(RecordingState.Idle);
        }
    }

    /// <summary>
    /// Glätten darf die Länge kaum verändern. Weicht sie stark ab, hat das Sprachmodell
    /// vermutlich geantwortet statt korrigiert oder etwas weggelassen — beim Gegenlesen ist das
    /// leicht zu übersehen, im Log nicht.
    /// Nur bei Korrektur sinnvoll: eine Übersetzung darf die Länge verschieben.
    /// Geloggt werden ausschließlich Zeichenzahlen, nie Inhalt.
    /// </summary>
    private void WarnIfLengthDeviates(string transcript, string result)
    {
        // Kurze Diktate schwanken relativ stark; der Sockel verhindert Fehlalarme.
        const int MinLength = 40;
        if (transcript.Length < MinLength)
            return;

        var ratio = result.Length / (double)transcript.Length;
        if (ratio is >= 0.6 and <= 1.4)
            return;

        _logger.LogWarning(
            "Smoothing changed the length unexpectedly: {Before} -> {After} chars (factor {Ratio:F2}). " +
            "The model may have answered instead of correcting.",
            transcript.Length, result.Length, ratio);
    }

    /// <summary>Einmal pro Sitzung darauf hinweisen, dass ohne Schlüssel nicht geglättet wird.</summary>
    private void ReportMissingKeyOnce(AppSettings settings)
    {
        if (_missingKeyReported)
            return;
        _missingKeyReported = true;

        var usesCli = SmoothingPolicy.UsesCli(settings);
        _logger.LogWarning("Smoothing requested but no access for {Service} (CLI: {UsesCli}); inserting raw text",
            settings.AiService, usesCli);
        // Gefundene CLI neu suchen lassen: vielleicht wurde sie inzwischen installiert.
        if (usesCli)
            _cliRunner.Refresh();
        _trayService.ShowBalloonTip(Strings.Balloon_AppTitle,
            usesCli ? Strings.Balloon_NoSmoothingWithoutCli : Strings.Balloon_NoSmoothingWithoutKey);
    }

    private static (string Title, string Message) DescribeError(Exception ex) => ex switch
    {
        SchnackException s => s.Code switch
        {
            SchnackError.MicrophoneStopTimeout => (Strings.Error_MicTimeoutTitle, Strings.Error_MicTimeout),
            SchnackError.NoTargetWindow => (Strings.Error_NoTargetWindowTitle, Strings.Error_NoTargetWindow),
            SchnackError.MissingOpenAiKey => (Strings.Error_MissingOpenAiKeyTitle, Strings.Error_MissingOpenAiKey),
            SchnackError.MissingAnthropicKey => (Strings.Error_MissingAnthropicKeyTitle, Strings.Error_MissingAnthropicKey),
            SchnackError.WhisperModelMissing => (Strings.Error_WhisperModelMissingTitle, Strings.Error_WhisperModelMissing),
            SchnackError.ParakeetModelMissing => (Strings.Error_ParakeetModelMissingTitle, Strings.Error_ParakeetModelMissing),
            SchnackError.ApiKeyInvalid => (Strings.Error_ApiKeyInvalidTitle, Strings.Error_ApiKeyInvalid),
            SchnackError.RateLimit => (Strings.Error_RateLimitTitle, Strings.Error_RateLimit),
            SchnackError.EmptyApiResponse => (Strings.Error_GenericTitle, Strings.Error_EmptyResponse),
            SchnackError.CliTimeout => (Strings.Error_CliTimeoutTitle, Strings.Error_CliTimeout),
            SchnackError.CliFailed => (Strings.Error_CliFailedTitle, Strings.Error_CliFailed),
            _ => (Strings.Error_GenericTitle, Strings.Error_Generic)
        },
        // Ohne StatusCode kam keine Antwort an; TaskCanceledException ist hier ein Timeout.
        HttpRequestException { StatusCode: null } or TaskCanceledException =>
            (Strings.Error_NetworkTitle, Strings.Error_Network),
        _ => (Strings.Error_GenericTitle, Strings.Error_Generic)
    };

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _live?.Cts.Cancel();
        _pipelineCts?.Cancel();
        _pipelineCts?.Dispose();
        _pipelineCts = null;
    }
}
