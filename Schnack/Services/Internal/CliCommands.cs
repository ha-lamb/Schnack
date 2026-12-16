using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Schnack.Models;

namespace Schnack.Services.Internal;

/// <summary>Programm, Umgebung und Installationshinweis einer CLI.</summary>
internal sealed record CliCommand(
    string Program, string[] RemoveEnvironment, string InstallHint,
    IReadOnlyDictionary<string, string>? SetEnvironment = null);

/// <summary>
/// Aufrufe der lokal angemeldeten KI-CLIs, an einer Stelle und ohne Seiteneffekte.
/// Die Flags schotten den Lauf ab: keine Werkzeuge, kein MCP, keine Nutzer-Einstellungen
/// und Hooks, keine gespeicherte Sitzung. Für Claude gemessen am 13.12.2026.
/// </summary>
internal static partial class CliCommands
{
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    internal static CliCommand For(AiService service) => service switch
    {
        // Mit gesetztem API-Schlüssel rechnete die CLI über die API statt über das Abo ab.
        // Kein --bare: das liest die Abo-Anmeldung nicht.
        // Ohne Thinking: Glätten braucht kein Nachdenken. Gemessen 1,9 s statt 5–19 s.
        AiService.Claude => new("claude", ["ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN"],
            "npm i -g @anthropic-ai/claude-code · claude",
            new Dictionary<string, string> { ["MAX_THINKING_TOKENS"] = "0" }),
        AiService.Grok => new("grok", ["XAI_API_KEY"], "docs.grok.com/build · grok login"),
        // Mit OPENAI_API_KEY/CODEX_API_KEY rechnete Codex über die API statt über das ChatGPT-Abo ab.
        AiService.OpenAi => new("codex", ["OPENAI_API_KEY", "CODEX_API_KEY"],
            "npm i -g @openai/codex · codex login"),
        _ => throw new ArgumentOutOfRangeException(nameof(service), service, "No CLI for this service")
    };

    internal static string ModelFor(AppSettings settings) => settings.AiService switch
    {
        AiService.Claude => settings.ClaudeCliModel,
        AiService.Grok => settings.GrokCliModel,
        AiService.OpenAi => settings.CodexCliModel,
        _ => ""
    };

    /// <summary>
    /// Der System-Prompt kommt als Datei: durch den .cmd-Shim von npm gingen Zeilenumbrüche
    /// und Zeichen wie &lt; &gt; &amp; % nicht sicher hindurch. Das Transkript läuft über stdin.
    /// </summary>
    internal static IReadOnlyList<string> Arguments(AiService service, string model, string systemPromptFile)
    {
        var args = new List<string>();
        switch (service)
        {
            case AiService.Claude:
                args.AddRange(["-p", "--system-prompt-file", systemPromptFile, "--tools", "",
                    "--strict-mcp-config", "--setting-sources", "", "--no-session-persistence",
                    "--output-format", "json"]);
                if (model.Length > 0)
                    args.AddRange(["--model", model]);
                break;
            case AiService.Grok:
                args.AddRange(["-p", "--system-prompt-file", systemPromptFile, "--disable-web-search",
                    "--no-subagents", "--no-memory", "--max-turns", "1", "--output-format", "json"]);
                if (model.Length > 0)
                    args.AddRange(["-m", model]);
                break;
            case AiService.OpenAi:
                // Codex kennt keine System-Prompt-Datei als Flag; model_instructions_file ersetzt
                // die Grundanweisungen (gemessen: greift). TOML-String, daher Schrägstriche.
                // --ignore-user-config: keine MCP-Server und Einstellungen aus config.toml.
                args.AddRange(["exec", "--skip-git-repo-check", "--ephemeral", "--ignore-user-config",
                    "--ignore-rules", "--sandbox", "read-only", "--color", "never",
                    "-c", $"model_instructions_file=\"{systemPromptFile.Replace('\\', '/')}\"",
                    "-c", "approval_policy=\"never\"",
                    "-c", "model_reasoning_effort=\"low\""]);
                if (model.Length > 0)
                    args.AddRange(["-m", model]);
                args.Add("-");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(service), service, "No CLI for this service");
        }
        return args;
    }

    /// <summary>Das Modell ist ein freies Textfeld und landet auf der Kommandozeile eines .cmd.</summary>
    internal static bool IsValidModel(string model) => model.Length == 0 || ModelPattern().IsMatch(model);

    [GeneratedRegex(@"^[\w.:\-/\[\]]+$")]
    private static partial Regex ModelPattern();

    /// <summary>
    /// Liest das Ergebnis aus der Ausgabe. Claude und Grok liefern JSON mit denselben Feldern;
    /// Null bei Fehler-Flag oder unlesbarer Ausgabe — im Textmodus würde eine Fehlermeldung
    /// der CLI sonst als Diktat eingefügt. Codex schreibt auf stdout nur die letzte Antwort
    /// (Meldungen gehen nach stderr); Fehler zeigt dort allein der Exit-Code.
    /// </summary>
    internal static string? ParseResult(AiService service, string stdout)
    {
        if (service == AiService.OpenAi)
            return string.IsNullOrWhiteSpace(stdout) ? null : stdout.Trim();
        return ParseJsonResult(stdout);
    }

    private static string? ParseJsonResult(string stdout)
    {
        try
        {
            var parsed = JsonSerializer.Deserialize<CliResult>(stdout);
            return parsed is { IsError: false, Result: { } text } ? text.Trim() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record CliResult
    {
        [JsonPropertyName("result")] public string? Result { get; init; }
        [JsonPropertyName("is_error")] public bool IsError { get; init; }
    }
}
