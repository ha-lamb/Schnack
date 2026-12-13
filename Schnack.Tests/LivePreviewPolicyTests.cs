using Schnack.Models;
using Schnack.Services.Internal;

namespace Schnack.Tests;

public sealed class LivePreviewPolicyTests
{
    private static readonly AppSettings On = new() { LiveDictation = true, WhisperUseGpu = true };

    [Fact]
    public void LiveWithGpuAndCorrect_IsActive() => Assert.True(LivePreviewPolicy.IsActive(On, smoothingActive: true));

    [Fact]
    public void SwitchedOff_IsInactive() =>
        Assert.False(LivePreviewPolicy.IsActive(On with { LiveDictation = false }, true));

    [Fact]
    public void WithoutGpu_IsInactive() =>
        Assert.False(LivePreviewPolicy.IsActive(On with { WhisperUseGpu = false }, true));

    [Fact]
    public void Parakeet_NeedsNoGpu() =>
        Assert.True(LivePreviewPolicy.IsActive(On with { WhisperUseGpu = false, SpeechEngine = SpeechEngine.Parakeet }, true));

    [Fact]
    public void TranslateWithSmoothing_IsInactive() =>
        Assert.False(LivePreviewPolicy.IsActive(On with { DefaultMode = "translate" }, true));

    [Fact]
    public void TranslateWithoutSmoothing_IsActive_BecauseNothingIsTranslated() =>
        Assert.True(LivePreviewPolicy.IsActive(On with { DefaultMode = "translate" }, false));
}
