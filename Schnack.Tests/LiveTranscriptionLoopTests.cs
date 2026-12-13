using Microsoft.Extensions.Logging.Abstractions;
using Schnack.Services.Internal;

namespace Schnack.Tests;

public sealed class LiveTranscriptionLoopTests
{
    private static readonly float[] TwoSeconds = new float[32000];
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(10);

    private static Task Run(Func<float[]> snapshot, Func<float[], CancellationToken, Task<string>> transcribe,
        Action<string> onText, CancellationToken ct) =>
        LiveTranscriptionLoop.RunAsync(snapshot, transcribe, onText, Interval, NullLogger.Instance, ct);

    [Fact]
    public async Task Runs_NeverOverlap()
    {
        using var cts = new CancellationTokenSource();
        int running = 0, maxRunning = 0, calls = 0;

        var loop = Run(() => TwoSeconds, async (_, ct) =>
        {
            var now = Interlocked.Increment(ref running);
            maxRunning = Math.Max(maxRunning, now);
            await Task.Delay(30, ct);
            Interlocked.Decrement(ref running);
            if (Interlocked.Increment(ref calls) == 4) cts.Cancel();
            return "text";
        }, _ => { }, cts.Token);

        await loop.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, maxRunning);
        Assert.True(calls >= 4);
    }

    [Fact]
    public async Task ShortAudio_IsNotTranscribed()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
        var calls = 0;

        await Run(() => new float[8000], (_, _) => { calls++; return Task.FromResult("x"); }, _ => { }, cts.Token)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task Failure_KeepsLoopRunning_AndEmptyTextIsNotShown()
    {
        using var cts = new CancellationTokenSource();
        var calls = 0;
        var shown = new List<string>();

        await Run(() => TwoSeconds, (_, _) =>
        {
            calls++;
            if (calls == 1) throw new InvalidOperationException();
            if (calls == 2) return Task.FromResult("  ");
            cts.Cancel();
            return Task.FromResult("Hallo");
        }, shown.Add, cts.Token).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(["Hallo"], shown);
    }
}
