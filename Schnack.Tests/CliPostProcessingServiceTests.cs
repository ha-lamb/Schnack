using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Moq;
using Schnack.Models;
using Schnack.Services;

namespace Schnack.Tests;

public class CliPostProcessingServiceTests
{
    private readonly Mock<ICliRunner> _runner = new();
    private ProcessStartInfo? _started;
    private string? _stdin;
    private string? _promptFileContent;

    private CliPostProcessingService CreateSut(AppSettings settings, int exitCode, string stdout)
    {
        _runner.Setup(r => r.Find(It.IsAny<string>())).Returns(@"C:\cli\claude.cmd");
        _runner.Setup(r => r.RunAsync(It.IsAny<ProcessStartInfo>(), It.IsAny<string>(),
                It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .Callback<ProcessStartInfo, string, TimeSpan, CancellationToken>((psi, stdin, _, _) =>
            {
                _started = psi;
                _stdin = stdin;
                var file = psi.ArgumentList[psi.ArgumentList.IndexOf("--system-prompt-file") + 1];
                _promptFileContent = File.ReadAllText(file);
            })
            .ReturnsAsync((exitCode, stdout));

        return new CliPostProcessingService(_runner.Object,
            Mock.Of<ISettingsService>(s => s.Settings == settings),
            Mock.Of<ILogger<CliPostProcessingService>>());
    }

    private static AppSettings Claude => new() { AiService = AiService.Claude, ClaudeUseCli = true };

    [Fact]
    public async Task Success_ReturnsTrimmedResult_TranscriptOnStdin_RulesInFile()
    {
        var sut = CreateSut(Claude, 0, """{"is_error":false,"result":"Das ist ein Test.\n"}""");

        var result = await sut.ProcessAsync("das ist ein test", DictationMode.Correct);

        Assert.Equal("Das ist ein Test.", result.Text);
        Assert.Contains("das ist ein test", _stdin);
        Assert.DoesNotContain("das ist ein test", _promptFileContent);
        Assert.False(_started!.Environment.ContainsKey("ANTHROPIC_API_KEY"));
        Assert.Equal("0", _started.Environment["MAX_THINKING_TOKENS"]);
    }

    [Fact]
    public async Task PromptFile_IsDeletedAfterwards()
    {
        var sut = CreateSut(Claude, 0, """{"is_error":false,"result":"ok"}""");

        await sut.ProcessAsync("x", DictationMode.Correct);

        var file = _started!.ArgumentList[_started.ArgumentList.IndexOf("--system-prompt-file") + 1];
        Assert.False(File.Exists(file));
    }

    [Theory]
    [InlineData(1, """{"is_error":true,"result":"Not logged in"}""")]
    [InlineData(0, """{"is_error":true,"result":"limit"}""")]
    [InlineData(0, "kein json")]
    public async Task CliError_ThrowsCliFailed(int exitCode, string stdout)
    {
        var sut = CreateSut(Claude, exitCode, stdout);

        var ex = await Assert.ThrowsAsync<SchnackException>(() => sut.ProcessAsync("x", DictationMode.Correct));
        Assert.Equal(SchnackError.CliFailed, ex.Code);
    }

    [Fact]
    public async Task InvalidModel_IsRejectedBeforeStarting()
    {
        var sut = CreateSut(Claude with { ClaudeCliModel = "x & calc" }, 0, "");

        var ex = await Assert.ThrowsAsync<SchnackException>(() => sut.ProcessAsync("x", DictationMode.Correct));
        Assert.Equal(SchnackError.CliFailed, ex.Code);
        _runner.Verify(r => r.RunAsync(It.IsAny<ProcessStartInfo>(), It.IsAny<string>(),
            It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
