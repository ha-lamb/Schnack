using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Schnack.Models;
using Schnack.Services.Internal;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace Schnack.Services;

/// <summary>
/// Lokale Transkription via Whisper.net (kein Cloud-Aufruf; Audio bleibt auf dem Gerät).
/// </summary>
public sealed class WhisperLocalTranscriptionService : ITranscriptionService, IWhisperWarmup
{
    // 16 kHz mono 16 bit — das Format, das NAudioRecordingService aufnimmt.
    private const int SampleRate = 16000;
    private const int BytesPerSecond = SampleRate * 2;
    private const int WavHeaderBytes = 44;

    private readonly ISettingsService _settings;
    private readonly IWhisperModelDownloadService _downloadService;
    private readonly ILogger<WhisperLocalTranscriptionService> _logger;

    // Lazily created; guarded by _factoryLock. Disposed in DisposeAsync.
    private WhisperFactory? _factory;
    private string? _loadedModelName;
    private bool _loadedUseGpu;
    private readonly SemaphoreSlim _factoryLock = new(1, 1);

    // Der Dienst steht dreimal im Container (konkreter Typ plus die Weiterleitungen fuer
    // ITranscriptionService und IWhisperWarmup — bewusst dieselbe Instanz, sonst laege das
    // Modell doppelt im Speicher). Der Container erfasst jede dieser Aufloesungen einzeln
    // und ruft DisposeAsync entsprechend mehrfach auf. Ohne diese Sperre lief der zweite
    // Aufruf in ein bereits entsorgtes Semaphor.
    private int _disposed;

    public WhisperLocalTranscriptionService(
        ISettingsService settings,
        IWhisperModelDownloadService downloadService,
        ILogger<WhisperLocalTranscriptionService> logger)
    {
        _settings = settings;
        _downloadService = downloadService;
        _logger = logger;
    }

    public async Task<string> TranscribeAsync(string wavFilePath, CancellationToken ct = default)
    {
        await using var fileStream = File.OpenRead(wavFilePath);
        var audioSeconds = Math.Max(0, fileStream.Length - WavHeaderBytes) / (double)BytesPerSecond;
        return await TranscribeCoreAsync(p => p.ProcessAsync(fileStream, ct), audioSeconds, live: false, ct);
    }

    public Task<string> TranscribeSamplesAsync(ReadOnlyMemory<float> samples, CancellationToken ct = default) =>
        TranscribeCoreAsync(p => p.ProcessAsync(samples, ct), samples.Length / (double)SampleRate, live: true, ct);

    // live: alle 1,5 s ein Lauf — dort nur Debug-Logs, sonst flutet das Log.
    private async Task<string> TranscribeCoreAsync(
        Func<WhisperProcessor, IAsyncEnumerable<SegmentData>> process, double audioSeconds, bool live, CancellationToken ct)
    {
        var settings = _settings.Settings;
        var modelName = settings.WhisperModel;
        var level = live ? LogLevel.Debug : LogLevel.Information;

        if (!_downloadService.IsModelDownloaded(modelName))
            throw new SchnackException(SchnackError.WhisperModelMissing,
                $"Whisper model {modelName} not downloaded");

        var factory = await GetOrCreateFactoryAsync(modelName, settings.WhisperUseGpu, ct);

        _logger.Log(level, "Whisper local transcription start, model: {Model}", modelName);

        await using var processor = BuildProcessor(factory, settings, level);
        var started = Stopwatch.GetTimestamp();

        var segments = new List<SpeechSegment>();
        await foreach (var segment in process(processor))
            segments.Add(new SpeechSegment(segment.Text, segment.Probability));

        var elapsed = Stopwatch.GetElapsedTime(started);

        // Aus Stille erfundene Floskeln aussortieren, bevor sie in den Text gelangen.
        var filtered = SegmentFilter.Apply(segments);
        if (filtered.DroppedProbabilities.Count > 0)
        {
            _logger.Log(level,
                "Discarded {Count} of {Total} segment(s) below the speech-probability threshold {Threshold} " +
                "(values: {Values}) - most likely hallucinated from silence",
                filtered.DroppedProbabilities.Count, segments.Count, SegmentFilter.MinProbability,
                string.Join(", ", filtered.DroppedProbabilities.Select(p => p.ToString("F3"))));
        }

        var text = filtered.Text.Trim();

        // Der Realtime-Faktor ist der einzige Wert, der Konfigurationen vergleichbar macht.
        // Die Audiodauer stammt aus der Dateigröße bzw. Sample-Zahl und hat keinen Inhaltsbezug.
        _logger.Log(level,
            "Whisper transcription took {Ms} ms for {Seconds:F1} s audio (xRT {Factor:F2})",
            (long)elapsed.TotalMilliseconds, audioSeconds,
            audioSeconds > 0 ? elapsed.TotalSeconds / audioSeconds : 0);

        if (settings.DebugLogging)
            _logger.LogDebug("Whisper transcript length: {Length} chars", text.Length);

        return text;
    }

    private WhisperProcessor BuildProcessor(WhisperFactory factory, AppSettings settings, LogLevel level)
    {
        // whisper.cpp skaliert bis etwa acht Threads; darüber bringt mehr Parallelität nichts
        // und kostet durch Synchronisation eher Zeit.
        var threads = Math.Max(1, Math.Min(8, Environment.ProcessorCount));

        // Greedy statt Beam Search: deutlich schneller. Seit Whisper.net 1.9.1 wird die Strategie
        // per Action konfiguriert und der Prozessor-Builder zurueckgegeben.
        var processorBuilder = factory.CreateBuilder()
            .WithLanguage(settings.DictationLanguage.ToIsoCode())
            .WithThreads(threads)
            // Ohne diese Option bleibt SegmentData.Probability auf 0 — gemessen, nicht vermutet.
            // Der Segmentfilter haengt daran.
            .WithProbabilities()
            .WithGreedySamplingStrategy(greedy => greedy.WithBestOf(1));

        var vocabulary = VocabularyPrompt.Normalize(settings.Vocabulary);
        if (vocabulary.Length > 0)
        {
            var speechPrompt = VocabularyPrompt.ForSpeech(
                vocabulary, settings.DictationLanguage, out var droppedTerms);
            if (droppedTerms > 0)
                _logger.Log(level == LogLevel.Debug ? LogLevel.Debug : LogLevel.Warning, "Vocabulary too long for the speech prompt, {Count} term(s) omitted", droppedTerms);

            // CarryInitialPrompt: ohne das wirkt die Begriffsliste nur im ersten 30-Sekunden-Fenster
            // einer Aufnahme. Bei Qualitätsproblemen ist diese Zeile der erste Kandidat zum Entfernen.
            processorBuilder = processorBuilder
                .WithPrompt(speechPrompt)
                .WithCarryInitialPrompt(true);
            _logger.Log(level, "Whisper vocabulary terms: {Terms}", vocabulary.Length);
        }

        return processorBuilder.Build();
    }

    /// <summary>
    /// Lädt das Modell und rechnet eine Sekunde Stille durch. Der zweite Teil ist der wichtigere:
    /// er erzwingt Graph-Allokation und — bei aktiver GPU — die Shader-Übersetzung, also genau den
    /// Aufwand, der sonst im ersten echten Diktat steckt.
    /// Scheitert bewusst still: ein fehlgeschlagenes Vorladen darf den Start nicht stören.
    /// </summary>
    public async Task WarmUpAsync(CancellationToken ct = default)
    {
        try
        {
            var settings = _settings.Settings;
            if (!_downloadService.IsModelDownloaded(settings.WhisperModel))
                return;

            var started = Stopwatch.GetTimestamp();
            var factory = await GetOrCreateFactoryAsync(settings.WhisperModel, settings.WhisperUseGpu, ct);

            await using var processor = BuildProcessor(factory, settings, LogLevel.Information);
            await using var silence = new MemoryStream(CreateSilenceWav(seconds: 1));
            await foreach (var _ in processor.ProcessAsync(silence, ct)) { }

            _logger.LogInformation("Whisper warmup completed in {Ms} ms",
                (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        catch (OperationCanceledException)
        {
            // Beenden während des Vorladens ist kein Fehler.
        }
        catch (ObjectDisposedException)
        {
            // Der Dienst wurde beim Herunterfahren bereits entsorgt.
        }
        catch (Exception ex)
        {
            _logger.LogDebug("Whisper warmup skipped: {Type}", ex.GetType().Name);
        }
    }

    /// <summary>Minimaler PCM-WAV mit Stille — spart das Schreiben einer Datei fürs Vorladen.</summary>
    private static byte[] CreateSilenceWav(int seconds)
    {
        var dataSize = BytesPerSecond * seconds;
        var buffer = new byte[WavHeaderBytes + dataSize];

        using var writer = new BinaryWriter(new MemoryStream(buffer));
        writer.Write("RIFF"u8);
        writer.Write(36 + dataSize);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);                       // Größe des fmt-Blocks
        writer.Write((short)1);                 // PCM
        writer.Write((short)1);                 // mono
        writer.Write(SampleRate);
        writer.Write(BytesPerSecond);
        writer.Write((short)2);                 // Blockausrichtung
        writer.Write((short)16);                // Bit pro Sample
        writer.Write("data"u8);
        writer.Write(dataSize);
        // Die Nutzdaten bleiben null — das ist die Stille.

        return buffer;
    }

    private async Task<WhisperFactory> GetOrCreateFactoryAsync(string modelName, bool useGpu, CancellationToken ct)
    {
        await _factoryLock.WaitAsync(ct);
        try
        {
            // useGpu gehört in die Cache-Bedingung: sonst wirkt ein Umschalten erst nach Neustart.
            if (_factory != null && _loadedModelName == modelName && _loadedUseGpu == useGpu)
                return _factory;

            _factory?.Dispose();
            _factory = null;

            var modelPath = _downloadService.GetModelPath(modelName);

            // Muss vor dem ersten FromPath stehen. Whisper.net probt die Liste der Reihe nach und
            // fällt selbsttätig zurück — ein eigener Fallback wäre schädliche Doppelung.
            RuntimeOptions.RuntimeLibraryOrder = useGpu
                ? [RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx]
                : [RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];

            var started = Stopwatch.GetTimestamp();
            _factory = useGpu
                ? WhisperFactory.FromPath(modelPath, new WhisperFactoryOptions { UseGpu = true })
                : WhisperFactory.FromPath(modelPath);

            _logger.LogInformation(
                "Whisper model {Model} loaded in {Ms} ms (gpu requested: {Gpu}, runtime in use: {Runtime})",
                modelName, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds, useGpu,
                RuntimeOptions.LoadedLibrary?.ToString() ?? "unknown");

            _loadedModelName = modelName;
            _loadedUseGpu = useGpu;
            return _factory;
        }
        finally
        {
            _factoryLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        // Interlocked statt eines bool: Beim Herunterfahren koennen zwei Aufrufe gleichzeitig
        // eintreffen, und der zweite darf das Semaphor nicht mehr anfassen.
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
            return;

        // ConfigureAwait(false): App blockiert beim Beenden den UI-Thread und wartet auf uns.
        await _factoryLock.WaitAsync().ConfigureAwait(false);
        try
        {
            _factory?.Dispose();
            _factory = null;
        }
        finally
        {
            _factoryLock.Release();
            _factoryLock.Dispose();
        }
    }
}
