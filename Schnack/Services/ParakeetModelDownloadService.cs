using System.Net.Http;
using Microsoft.Extensions.Logging;
using Schnack.Services.Internal;

namespace Schnack.Services;

public interface IParakeetModelDownloadService
{
    string ModelDirectory { get; }

    bool IsModelDownloaded();

    Task DownloadModelAsync(IProgress<double>? progress = null, CancellationToken ct = default);
}

public sealed class ParakeetModelDownloadService : IParakeetModelDownloadService
{
    // Drittanbieter-Export von Moondreams Parakeet Ultra (CC BY 4.0); die Prüfsummen
    // schützen davor, dass sich die Dateien dort unbemerkt ändern.
    private const string BaseUrl =
        "https://huggingface.co/chrmongeau/sherpa-onnx-nemo-parakeet-ultra-int8/resolve/main/";

    private static readonly (string Name, long Bytes, string Sha256)[] Files =
    [
        ("encoder.int8.onnx", 652282328, "1a6742994c486e39c4f97c0843ccb3ecc1653f76bc5daaa63473189c4d3230c5"),
        ("decoder.int8.onnx", 11845275, "94373c6405c8149d1c9d1e9862514e0e3e88dab1c7de18fac9d5df9c6ba5efdd"),
        ("joiner.int8.onnx", 6355277, "8a71aaccfdba3d451775507a889afd2257d2e754463fd81095a8c8f290f924c2"),
        ("tokens.txt", 93939, "d58544679ea4bc6ac563d1f545eb7d474bd6cfa467f0a6e2c1dc1c7d37e3c35d")
    ];

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<ParakeetModelDownloadService> _logger;

    public string ModelDirectory { get; }

    // Der Dialog kann während eines Downloads geschlossen und neu geöffnet werden.
    private readonly SemaphoreSlim _downloadLock = new(1, 1);

    public ParakeetModelDownloadService(
        IHttpClientFactory httpClientFactory, ILogger<ParakeetModelDownloadService> logger)
        : this(httpClientFactory, logger, Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Schnack", "models", "parakeet-ultra-int8"))
    {
    }

    internal ParakeetModelDownloadService(
        IHttpClientFactory httpClientFactory, ILogger<ParakeetModelDownloadService> logger, string directory)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        ModelDirectory = directory;
    }

    public bool IsModelDownloaded() => Files.All(f => File.Exists(Path.Combine(ModelDirectory, f.Name)));

    public async Task DownloadModelAsync(IProgress<double>? progress = null, CancellationToken ct = default)
    {
        await _downloadLock.WaitAsync(ct);
        try
        {
            await DownloadFilesAsync(progress, ct);
        }
        finally
        {
            _downloadLock.Release();
        }
    }

    private async Task DownloadFilesAsync(IProgress<double>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(ModelDirectory);
        var total = (double)Files.Sum(f => f.Bytes);
        long done = 0;

        using var client = _httpClientFactory.CreateClient();
        foreach (var (name, bytes, sha256) in Files)
        {
            var path = Path.Combine(ModelDirectory, name);
            if (!File.Exists(path))
            {
                _logger.LogInformation("Downloading Parakeet file {File}", name);
                var before = done;
                var fileProgress = progress == null
                    ? null
                    : new Relay(p => progress.Report((before + p * bytes) / total));
                await FileDownload.ToFileAsync(client, BaseUrl + name, path, sha256, fileProgress, ct);
            }

            done += bytes;
            progress?.Report(done / total);
        }
    }

    // Progress<T> postet asynchron; hier soll der Wert direkt weitergereicht werden.
    private sealed class Relay(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
