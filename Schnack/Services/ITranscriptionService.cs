namespace Schnack.Services;

public interface ITranscriptionService : IAsyncDisposable
{
    Task<string> TranscribeAsync(string wavFilePath, CancellationToken ct = default);

    /// <summary>Live-Vorschau: transkribiert Samples aus dem Speicher und loggt nur auf Debug-Ebene.</summary>
    Task<string> TranscribeSamplesAsync(ReadOnlyMemory<float> samples, CancellationToken ct = default);
}
