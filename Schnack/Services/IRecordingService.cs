namespace Schnack.Services;

public interface IRecordingService : IDisposable
{
    bool IsRecording { get; }
    void StartRecording(string filePath);
    string StopRecording();

    /// <summary>Bisher aufgenommene Samples (16 kHz mono, -1..1) für die Live-Vorschau.</summary>
    float[] SnapshotSamples();
}
