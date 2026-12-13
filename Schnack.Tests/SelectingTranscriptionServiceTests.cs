using Moq;
using Schnack.Models;
using Schnack.Services;

namespace Schnack.Tests;

public sealed class SelectingTranscriptionServiceTests : IDisposable
{
    private readonly string _wav = Path.GetTempFileName();
    private readonly Mock<ITranscriptionService> _whisper = new();
    private readonly Mock<ITranscriptionService> _parakeet = new();
    private readonly Mock<IWhisperWarmup> _whisperWarmup = new();
    private readonly Mock<IWhisperWarmup> _parakeetWarmup = new();
    private AppSettings _settings = new();

    public SelectingTranscriptionServiceTests()
    {
        _whisper.Setup(t => t.TranscribeAsync(_wav, default)).ReturnsAsync("whisper");
        _parakeet.Setup(t => t.TranscribeAsync(_wav, default)).ReturnsAsync("parakeet");
    }

    public void Dispose() => File.Delete(_wav);

    private SelectingTranscriptionService Sut()
    {
        var settings = new Mock<ISettingsService>();
        settings.Setup(s => s.Settings).Returns(() => _settings);
        return new(settings.Object, _whisper.Object, _whisperWarmup.Object, _parakeet.Object, _parakeetWarmup.Object);
    }

    [Fact]
    public async Task Transcribe_UsesEngineFromSettings()
    {
        File.WriteAllBytes(_wav, new byte[32044]);
        var sut = Sut();

        Assert.Equal("whisper", await sut.TranscribeAsync(_wav));
        _settings = _settings with { SpeechEngine = SpeechEngine.Parakeet };
        Assert.Equal("parakeet", await sut.TranscribeAsync(_wav));
    }

    [Fact]
    public async Task Transcribe_ShortAudio_ReturnsEmptyWithoutCallingEngine()
    {
        File.WriteAllBytes(_wav, new byte[46]);
        var sut = Sut();

        Assert.Equal("", await sut.TranscribeAsync(_wav));
        Assert.Equal("", await sut.TranscribeSamplesAsync(new float[4799]));
        _whisper.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task WarmUp_WarmsOnlyTheSelectedEngine()
    {
        _settings = _settings with { SpeechEngine = SpeechEngine.Parakeet };

        await Sut().WarmUpAsync();

        _parakeetWarmup.Verify(w => w.WarmUpAsync(default), Times.Once);
        _whisperWarmup.VerifyNoOtherCalls();
    }
}
