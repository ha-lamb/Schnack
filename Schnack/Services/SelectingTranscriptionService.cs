using Schnack.Models;

namespace Schnack.Services;

/// <summary>
/// Wählt je Aufruf die eingestellte Erkennung, damit ein Wechsel ohne Neustart wirkt.
/// </summary>
public sealed class SelectingTranscriptionService : ITranscriptionService, IWhisperWarmup
{
    // Unter 0,3 s gibt es nichts zu erkennen, und Whisper stürzt auf leerem Audio nativ ab.
    private const int MinSamples = 4800;
    private const int WavHeaderBytes = 44;

    private readonly ISettingsService _settings;
    private readonly ITranscriptionService _whisper;
    private readonly IWhisperWarmup _whisperWarmup;
    private readonly ITranscriptionService _parakeet;
    private readonly IWhisperWarmup _parakeetWarmup;

    public SelectingTranscriptionService(
        ISettingsService settings,
        ITranscriptionService whisper, IWhisperWarmup whisperWarmup,
        ITranscriptionService parakeet, IWhisperWarmup parakeetWarmup)
    {
        _settings = settings;
        _whisper = whisper;
        _whisperWarmup = whisperWarmup;
        _parakeet = parakeet;
        _parakeetWarmup = parakeetWarmup;
    }

    private bool UseParakeet => _settings.Settings.SpeechEngine == SpeechEngine.Parakeet;

    // shortcut: nach einem Wechsel bleiben beide Modelle bis zum Beenden im Speicher; entladen, wenn das stört.
    private ITranscriptionService Engine => UseParakeet ? _parakeet : _whisper;

    public Task<string> TranscribeAsync(string wavFilePath, CancellationToken ct = default) =>
        new FileInfo(wavFilePath) is { Exists: true } file && file.Length <= WavHeaderBytes + MinSamples * 2
            ? Task.FromResult(string.Empty)
            : Engine.TranscribeAsync(wavFilePath, ct);

    public Task<string> TranscribeSamplesAsync(ReadOnlyMemory<float> samples, CancellationToken ct = default) =>
        samples.Length < MinSamples
            ? Task.FromResult(string.Empty)
            : Engine.TranscribeSamplesAsync(samples, ct);

    public Task WarmUpAsync(CancellationToken ct = default) =>
        (UseParakeet ? _parakeetWarmup : _whisperWarmup).WarmUpAsync(ct);

    // Die beiden Dienste entsorgt der Container selbst.
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
