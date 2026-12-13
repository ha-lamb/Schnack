using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Moq;
using Schnack.Services;
using Schnack.Services.Internal;

namespace Schnack.Tests;

public sealed class ParakeetModelDownloadServiceTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("SchnackParakeet_").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static HttpClient Client(string body) => new(new FakeMessageHandler(
        new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) }));

    [Fact]
    public async Task ToFile_WrongHash_ThrowsAndLeavesNoFile()
    {
        var path = Path.Combine(_dir, "a.bin");

        await Assert.ThrowsAsync<InvalidDataException>(() => FileDownload.ToFileAsync(
            Client("abc"), "https://example.test/a", path, new string('0', 64), null, default));

        Assert.False(File.Exists(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public async Task ToFile_CorrectHash_WritesFile()
    {
        var path = Path.Combine(_dir, "a.bin");
        var hash = Convert.ToHexString(SHA256.HashData("abc"u8.ToArray())).ToLowerInvariant();

        await FileDownload.ToFileAsync(Client("abc"), "https://example.test/a", path, hash, null, default);

        Assert.Equal("abc", File.ReadAllText(path));
    }

    [Fact]
    public async Task Download_CalledTwice_DoesNotRunInParallel()
    {
        var handler = new SlowHandler();
        // Je Aufruf ein neuer Client, wie bei der echten Factory: der Dienst entsorgt ihn.
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler, false));
        var service = new ParakeetModelDownloadService(
            factory.Object, Mock.Of<ILogger<ParakeetModelDownloadService>>(), _dir);

        // Beide scheitern an der Prüfsumme; entscheidend ist, dass sie sich nicht überlappen.
        var first = service.DownloadModelAsync();
        var second = service.DownloadModelAsync();

        await Assert.ThrowsAsync<InvalidDataException>(() => first);
        await Assert.ThrowsAsync<InvalidDataException>(() => second);

        Assert.Equal(1, handler.MaxInFlight);
    }

    private sealed class SlowHandler : HttpMessageHandler
    {
        private int _inFlight;
        public int MaxInFlight { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            MaxInFlight = Math.Max(MaxInFlight, Interlocked.Increment(ref _inFlight));
            await Task.Delay(100, ct);
            Interlocked.Decrement(ref _inFlight);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("x") };
        }
    }

    [Fact]
    public void IsModelDownloaded_MissingOneFile_False()
    {
        var service = new ParakeetModelDownloadService(
            Mock.Of<IHttpClientFactory>(), Mock.Of<ILogger<ParakeetModelDownloadService>>(), _dir);
        foreach (var name in new[] { "encoder.int8.onnx", "decoder.int8.onnx", "joiner.int8.onnx" })
            File.WriteAllText(Path.Combine(_dir, name), "x");

        Assert.False(service.IsModelDownloaded());

        File.WriteAllText(Path.Combine(_dir, "tokens.txt"), "x");
        Assert.True(service.IsModelDownloaded());
    }
}
