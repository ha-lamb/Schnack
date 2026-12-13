using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Schnack.Services.Internal;

/// <summary>
/// Rechnet während der Aufnahme wiederholt die ganze bisherige Aufnahme neu (Whisper.net kann
/// nicht streamen). Jeder Lauf wird abgewartet, es laufen also nie zwei gleichzeitig; ein
/// langsamer Lauf verlängert nur den Abstand bis zur nächsten Anzeige.
/// </summary>
internal static class LiveTranscriptionLoop
{
    // Unter einer Sekunde Audio liefert Whisper kaum mehr als Halluzinationen.
    private const int MinSamples = 16000;

    public static async Task RunAsync(
        Func<float[]> snapshot,
        Func<float[], CancellationToken, Task<string>> transcribe,
        Action<string> onText,
        TimeSpan interval,
        ILogger logger,
        CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var started = Stopwatch.GetTimestamp();
            try
            {
                var samples = snapshot();
                if (samples.Length >= MinSamples)
                {
                    var text = await transcribe(samples, ct);
                    if (!string.IsNullOrWhiteSpace(text))
                        onText(text);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Der letzte Stand bleibt stehen; Endtext und Einfügen sind davon unabhängig.
                logger.LogDebug("Live transcription run failed: {Type}", ex.GetType().Name);
            }

            var wait = interval - Stopwatch.GetElapsedTime(started);
            try
            {
                if (wait > TimeSpan.Zero)
                    await Task.Delay(wait, ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
