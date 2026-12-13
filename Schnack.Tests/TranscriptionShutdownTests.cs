using System.Reflection;
using Microsoft.Extensions.Logging;
using Moq;
using Schnack.Services;

namespace Schnack.Tests;

public class TranscriptionShutdownTests
{
    // Wie der UI-Thread beim Beenden: er blockiert und arbeitet nichts mehr ab.
    private sealed class BlockedContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) { }
    }

    public static TheoryData<IAsyncDisposable, string> Services() => new()
    {
        { new ParakeetTranscriptionService(Mock.Of<ISettingsService>(), Mock.Of<IParakeetModelDownloadService>(),
            Mock.Of<ILogger<ParakeetTranscriptionService>>()), "_lock" },
        { new WhisperLocalTranscriptionService(Mock.Of<ISettingsService>(), Mock.Of<IWhisperModelDownloadService>(),
            Mock.Of<ILogger<WhisperLocalTranscriptionService>>()), "_factoryLock" }
    };

    [Theory]
    [MemberData(nameof(Services))]
    public async Task Dispose_WhileDecodeRuns_DoesNotNeedTheCallingThread(IAsyncDisposable service, string lockField)
    {
        var gate = (SemaphoreSlim)service.GetType()
            .GetField(lockField, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(service)!;
        gate.Wait();

        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new BlockedContext());
        var dispose = service.DisposeAsync().AsTask();
        SynchronizationContext.SetSynchronizationContext(previous);
        gate.Release();

        await dispose.WaitAsync(TimeSpan.FromSeconds(2)); // TimeoutException = haengt
    }
}
