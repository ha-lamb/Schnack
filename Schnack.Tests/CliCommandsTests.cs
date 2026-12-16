using Schnack.Models;
using Schnack.Services.Internal;

namespace Schnack.Tests;

public class CliCommandsTests
{
    [Fact]
    public void Claude_IsIsolated_AndUsesTheSubscriptionNotTheApiKey()
    {
        var args = CliCommands.Arguments(AiService.Claude, "claude-haiku-4-5", "sys.txt");

        Assert.Contains("--system-prompt-file", args);
        Assert.Contains("--strict-mcp-config", args);
        Assert.Contains("--no-session-persistence", args);
        // --bare läse die Abo-Anmeldung nicht.
        Assert.DoesNotContain("--bare", args);
        Assert.Equal("", args[args.ToList().IndexOf("--tools") + 1]);
        Assert.Equal("", args[args.ToList().IndexOf("--setting-sources") + 1]);
        Assert.Equal("claude-haiku-4-5", args[args.ToList().IndexOf("--model") + 1]);
        Assert.Contains("ANTHROPIC_API_KEY", CliCommands.For(AiService.Claude).RemoveEnvironment);
    }

    [Fact]
    public void EmptyModel_LeavesTheCliDefault()
    {
        Assert.DoesNotContain("--model", CliCommands.Arguments(AiService.Claude, "", "f"));
        Assert.DoesNotContain("-m", CliCommands.Arguments(AiService.Grok, "", "f"));
    }

    [Fact]
    public void Grok_PassesModelAndStaysSingleTurn()
    {
        var args = CliCommands.Arguments(AiService.Grok, "grok-4.6", "f").ToList();

        Assert.Equal("grok-4.6", args[args.IndexOf("-m") + 1]);
        Assert.Equal("1", args[args.IndexOf("--max-turns") + 1]);
        Assert.Contains("--disable-web-search", args);
    }

    [Fact]
    public void Codex_IsIsolated_ReadsStdin_AndUsesTheSubscription()
    {
        var args = CliCommands.Arguments(AiService.OpenAi, "", @"C:\t\sys.txt").ToList();

        Assert.Equal("exec", args[0]);
        Assert.Equal("-", args[^1]);
        Assert.Contains("--ignore-user-config", args);
        Assert.Contains("--ephemeral", args);
        Assert.Equal("read-only", args[args.IndexOf("--sandbox") + 1]);
        Assert.Contains("model_instructions_file=\"C:/t/sys.txt\"", args);
        Assert.DoesNotContain("-m", args);
        Assert.Contains("OPENAI_API_KEY", CliCommands.For(AiService.OpenAi).RemoveEnvironment);
    }

    [Fact]
    public void Codex_PlainOutput_EmptyIsAnError()
    {
        Assert.Equal("Hallo.", CliCommands.ParseResult(AiService.OpenAi, "Hallo.\r\n"));
        Assert.Null(CliCommands.ParseResult(AiService.OpenAi, "  \n"));
    }

    [Theory]
    [InlineData("claude-haiku-4-5", true)]
    [InlineData("claude-opus-5-5[1m]", true)]
    [InlineData("", true)]
    [InlineData("x & calc", false)]
    [InlineData("a\"b", false)]
    [InlineData("%PATH%", false)]
    public void IsValidModel_RejectsShellCharacters(string model, bool expected)
    {
        Assert.Equal(expected, CliCommands.IsValidModel(model));
    }

    [Fact]
    public void ParseResult_ReturnsTrimmedText()
    {
        // Ein abschließender Umbruch würde sonst als Enter getippt.
        Assert.Equal("Hallo, Welt.",
            CliCommands.ParseResult(AiService.Claude, """{"type":"result","is_error":false,"result":"Hallo, Welt.\n"}"""));
    }

    [Theory]
    [InlineData("""{"is_error":true,"result":"Not logged in · Please run /login"}""")]
    [InlineData("Not logged in")]
    [InlineData("")]
    [InlineData("""{"is_error":false}""")]
    public void ParseResult_ErrorsAndGarbage_ReturnNull(string stdout)
    {
        // Eine Fehlermeldung der CLI darf nie als Diktat eingefügt werden.
        Assert.Null(CliCommands.ParseResult(AiService.Grok, stdout));
    }
}
