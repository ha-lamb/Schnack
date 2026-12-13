using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;
using NAudio.Wave;
using Schnack.Models;
using Schnack.Services.Internal;
using SherpaOnnx;

namespace Schnack.Services;

/// <summary>
/// Lokale Transkription mit Parakeet Ultra über sherpa-onnx (CPU, kein Cloud-Aufruf).
/// Das Modell erkennt die Sprache selbst; die Diktiersprache wirkt hier nicht.
/// </summary>
public sealed class ParakeetTranscriptionService : ITranscriptionService, IWhisperWarmup
{
    private const int SampleRate = 16000;
    // Gemessen: 1,5 und 2,5 treffen weniger Begriffe, 6 nicht mehr als 4.
    private const float HotwordsScore = 4.0f;

    private readonly ISettingsService _settings;
    private readonly IParakeetModelDownloadService _model;
    private readonly ILogger<ParakeetTranscriptionService> _logger;

    // Schützt Aufbau und Decode: Vorladen und Diktat können sich überlappen.
    private readonly SemaphoreSlim _lock = new(1, 1);
    private OfflineRecognizer? _recognizer;
    private string? _loadedHotwords;
    // Mehrfach weitergeleitet registriert, siehe WhisperLocalTranscriptionService.
    private int _disposed;

    public ParakeetTranscriptionService(
        ISettingsService settings,
        IParakeetModelDownloadService model,
        ILogger<ParakeetTranscriptionService> logger)
    {
        _settings = settings;
        _model = model;
        _logger = logger;
    }

    public Task<string> TranscribeAsync(string wavFilePath, CancellationToken ct = default) =>
        DecodeAsync(ReadWav(wavFilePath), LogLevel.Information, ct);

    public Task<string> TranscribeSamplesAsync(ReadOnlyMemory<float> samples, CancellationToken ct = default) =>
        DecodeAsync(samples.ToArray(), LogLevel.Debug, ct);

    public async Task WarmUpAsync(CancellationToken ct = default)
    {
        try
        {
            if (_model.IsModelDownloaded())
                await DecodeAsync(new float[SampleRate], LogLevel.Debug, ct);
        }
        catch (Exception ex)
        {
            _logger.LogDebug("Parakeet warmup skipped: {Type}", ex.GetType().Name);
        }
    }

    private async Task<string> DecodeAsync(float[] samples, LogLevel level, CancellationToken ct)
    {
        if (!_model.IsModelDownloaded())
            throw new SchnackException(SchnackError.ParakeetModelMissing, "Parakeet model not downloaded");

        await _lock.WaitAsync(ct);
        try
        {
            // Beim Beenden noch wartende Aufrufe dürfen das Modell nicht neu laden.
            if (_disposed != 0)
                throw new OperationCanceledException("Parakeet service is disposed");

            // Decode ist nativ und nicht abbrechbar: ct nur davor und danach.
            var text = await Task.Run(() =>
            {
                var recognizer = GetOrCreateRecognizer();
                var started = Stopwatch.GetTimestamp();
                using var stream = recognizer.CreateStream();
                stream.AcceptWaveform(SampleRate, samples);
                recognizer.Decode(stream);

                var elapsed = Stopwatch.GetElapsedTime(started);
                var seconds = samples.Length / (double)SampleRate;
                _logger.Log(level,
                    "Parakeet transcription took {Ms} ms for {Seconds:F1} s audio (xRT {Factor:F2})",
                    (long)elapsed.TotalMilliseconds, seconds, seconds > 0 ? elapsed.TotalSeconds / seconds : 0);

                return stream.Result.Text.Trim();
            }, ct);

            ct.ThrowIfCancellationRequested();
            return text;
        }
        finally
        {
            _lock.Release();
        }
    }

    // Nur unter _lock aufrufen. Die Hotwords sind Teil des Recognizers, deshalb Neuaufbau bei Änderung.
    private OfflineRecognizer GetOrCreateRecognizer()
    {
        string File(string name) => Path.Combine(_model.ModelDirectory, name);

        var vocabulary = VocabularyPrompt.Normalize(_settings.Settings.Vocabulary);
        var hotwords = vocabulary.Length == 0
            ? []
            : ParakeetVocabulary.Hotwords(vocabulary, System.IO.File.ReadLines(File("tokens.txt")));
        var key = string.Join('\n', hotwords);
        if (_recognizer != null && _loadedHotwords == key)
            return _recognizer;

        _recognizer?.Dispose();
        _recognizer = null;

        if (hotwords.Length < vocabulary.Length)
            _logger.LogWarning("Vocabulary: {Count} term(s) cannot be encoded for Parakeet and are skipped",
                vocabulary.Length - hotwords.Length);

        var started = Stopwatch.GetTimestamp();
        var config = new OfflineRecognizerConfig();
        config.ModelConfig.Transducer.Encoder = File("encoder.int8.onnx");
        config.ModelConfig.Transducer.Decoder = File("decoder.int8.onnx");
        config.ModelConfig.Transducer.Joiner = File("joiner.int8.onnx");
        config.ModelConfig.Tokens = File("tokens.txt");
        config.ModelConfig.ModelType = "nemo_transducer";
        config.ModelConfig.NumThreads = Math.Max(1, Math.Min(8, Environment.ProcessorCount));
        config.DecodingMethod = "greedy_search";

        if (hotwords.Length > 0)
        {
            var utf8 = new UTF8Encoding(false);
            System.IO.File.WriteAllLines(File("hotwords.lst"), hotwords, utf8);
            System.IO.File.WriteAllLines(File("bpe.vocab"),
                ParakeetVocabulary.BpeVocab(System.IO.File.ReadLines(File("tokens.txt"))), utf8);
            config.DecodingMethod = "modified_beam_search";
            config.HotwordsFile = File("hotwords.lst");
            config.HotwordsScore = HotwordsScore;
            config.ModelConfig.ModelingUnit = "bpe";
            config.ModelConfig.BpeVocab = File("bpe.vocab");
        }

        _recognizer = new OfflineRecognizer(config);
        _loadedHotwords = key;
        _logger.LogInformation("Parakeet model loaded in {Ms} ms, vocabulary terms: {Terms}",
            (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds, hotwords.Length);
        return _recognizer;
    }

    private static float[] ReadWav(string path)
    {
        using var reader = new AudioFileReader(path);
        var samples = new List<float>();
        var buffer = new float[SampleRate];
        int read;
        while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
            samples.AddRange(buffer.AsSpan(0, read));
        return samples.ToArray();
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
            return;

        // ConfigureAwait(false): App blockiert beim Beenden den UI-Thread und wartet auf uns.
        // Das Semaphor bleibt unentsorgt, damit wartende Aufrufe sauber abbrechen.
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            _recognizer?.Dispose();
            _recognizer = null;
        }
        finally
        {
            _lock.Release();
        }
    }
}
