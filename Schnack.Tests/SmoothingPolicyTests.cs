using Moq;
using Schnack.Services;
using Schnack.Models;
using Schnack.Services.Internal;

namespace Schnack.Tests;

public class SmoothingPolicyTests
{
    private static AppSettings Settings(bool textSmoothing, AiService service = AiService.OpenAi) =>
        new() { TextSmoothing = textSmoothing, AiService = service };

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]   // Schalter an, aber kein Schlüssel
    [InlineData(false, true, false)]   // Schlüssel da, aber bewusst abgeschaltet
    [InlineData(false, false, false)]
    public void IsActive_NeedsBothTheSwitchAndAKey(bool switchOn, bool keyAvailable, bool expected)
    {
        Assert.Equal(expected, SmoothingPolicy.IsActive(Settings(switchOn), keyAvailable));
    }

    [Theory]
    [InlineData(AiService.OpenAi)]
    [InlineData(AiService.Claude)]
    public void PostProcessingKey_WithSmoothing_ResolvesTheChosenService(AiService service)
    {
        Assert.Equal(service.ToString(),
            SmoothingPolicy.PostProcessingKey(Settings(true, service), accessAvailable: true));
    }

    [Theory]
    [InlineData(AiService.OpenAi)]
    [InlineData(AiService.Claude)]
    public void PostProcessingKey_WithoutKey_ResolvesThePassthrough(AiService service)
    {
        Assert.Equal(SmoothingPolicy.Passthrough,
            SmoothingPolicy.PostProcessingKey(Settings(true, service), accessAvailable: false));
    }

    [Fact]
    public void PostProcessingKey_SwitchedOff_ResolvesThePassthrough()
    {
        Assert.Equal(SmoothingPolicy.Passthrough,
            SmoothingPolicy.PostProcessingKey(Settings(false), accessAvailable: true));
    }

    [Fact]
    public void Passthrough_IsNotAServiceName()
    {
        // Der Passthrough-Schlüssel darf mit keinem Dienstnamen kollidieren, sonst löste die
        // Keyed-DI bei abgeschalteter Glättung einen echten Cloud-Dienst auf.
        Assert.NotEqual(SmoothingPolicy.Passthrough, AiService.OpenAi.ToString());
        Assert.NotEqual(SmoothingPolicy.Passthrough, AiService.Claude.ToString());
    }

    // ── CLI-Zugang ────────────────────────────────────────────────────────

    [Theory]
    [InlineData(AiService.OpenAi, false, false)]
    [InlineData(AiService.OpenAi, true, true)]
    [InlineData(AiService.Claude, false, false)]
    [InlineData(AiService.Claude, true, true)]
    [InlineData(AiService.Grok, false, true)]
    public void UsesCli_GrokAlways_OthersOnRequest(AiService service, bool useCli, bool expected)
    {
        var settings = new AppSettings { AiService = service, ClaudeUseCli = useCli, OpenAiUseCli = useCli };
        Assert.Equal(expected, SmoothingPolicy.UsesCli(settings));
    }

    [Theory]
    [InlineData(AiService.Grok, false)]
    [InlineData(AiService.Claude, true)]
    public void PostProcessingKey_ViaCli_ResolvesTheCliService_NeverGrok(AiService service, bool claudeUseCli)
    {
        var settings = new AppSettings { AiService = service, ClaudeUseCli = claudeUseCli, TextSmoothing = true };
        Assert.Equal(SmoothingPolicy.Cli, SmoothingPolicy.PostProcessingKey(settings, accessAvailable: true));
    }

    [Fact]
    public void AccessAvailable_ViaCli_AsksTheRunner_NotTheKeyStore()
    {
        var settings = new AppSettings { AiService = AiService.Claude, ClaudeUseCli = true };
        var secrets = new Mock<ISecretService>();
        secrets.Setup(s => s.HasKeyFor(It.IsAny<AiService>())).Returns(true);
        var cli = new Mock<ICliRunner>();

        Assert.False(SmoothingPolicy.AccessAvailable(settings, secrets.Object, cli.Object));

        cli.Setup(c => c.Find("claude")).Returns(@"C:\x\claude.cmd");
        Assert.True(SmoothingPolicy.AccessAvailable(settings, secrets.Object, cli.Object));
    }

    [Fact]
    public void AccessAvailable_ViaKey_AsksTheKeyStore()
    {
        var settings = new AppSettings { AiService = AiService.Claude };
        var secrets = new Mock<ISecretService>();
        var cli = new Mock<ICliRunner>();
        cli.Setup(c => c.Find(It.IsAny<string>())).Returns("found");

        Assert.False(SmoothingPolicy.AccessAvailable(settings, secrets.Object, cli.Object));
    }
}
