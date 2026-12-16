using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Extensions.Logging;
using Schnack.Models;
using Schnack.Services.Internal;

namespace Schnack.Services;

/// <summary>
/// Nachbearbeitung über die lokal angemeldete CLI des gewählten Dienstes (Abo statt
/// API-Schlüssel). Schnack ruft nur die unveränderte CLI auf und fasst nie ein Token an.
/// </summary>
public sealed class CliPostProcessingService : IPostProcessingService
{
    private readonly ICliRunner _runner;
    private readonly ISettingsService _settingsService;
    private readonly ILogger<CliPostProcessingService> _logger;

    public CliPostProcessingService(
        ICliRunner runner, ISettingsService settingsService, ILogger<CliPostProcessingService> logger)
    {
        _runner = runner;
        _settingsService = settingsService;
        _logger = logger;
    }

    public async Task<ClaudeProcessResult> ProcessAsync(string transcript, DictationMode mode, CancellationToken ct = default)
    {
        var settings = _settingsService.Settings;
        var command = CliCommands.For(settings.AiService);
        var model = CliCommands.ModelFor(settings).Trim();

        if (!CliCommands.IsValidModel(model))
            throw new SchnackException(SchnackError.CliFailed, "Invalid CLI model name");

        var executable = _runner.Find(command.Program)
            ?? throw new SchnackException(SchnackError.CliFailed, "CLI not found");

        var prompt = DictationPrompts.Build(settings.DictationLanguage, mode, transcript, settings.Vocabulary);
        var workDir = Path.Combine(Path.GetTempPath(), "Schnack", "cli");
        Directory.CreateDirectory(workDir);
        var promptFile = Path.Combine(workDir, $"system-{Guid.NewGuid():N}.txt");

        try
        {
            await File.WriteAllTextAsync(promptFile, prompt.System, new UTF8Encoding(false), ct);

            var psi = new ProcessStartInfo(executable) { WorkingDirectory = workDir };
            foreach (var arg in CliCommands.Arguments(settings.AiService, model, promptFile))
                psi.ArgumentList.Add(arg);
            foreach (var name in command.RemoveEnvironment)
                psi.Environment.Remove(name);
            foreach (var (name, value) in command.SetEnvironment ?? new Dictionary<string, string>())
                psi.Environment[name] = value;

            // Nur Programmname und Modell — der Pfad enthielte den Benutzernamen.
            _logger.LogInformation("CLI post-processing via {Program}, model: {Model}", command.Program, model);
            var started = Stopwatch.GetTimestamp();
            var (exitCode, stdout) = await _runner.RunAsync(psi, prompt.UserContent, CliCommands.Timeout, ct);
            _logger.LogInformation("CLI {Program} exited with {ExitCode} after {Ms} ms",
                command.Program, exitCode, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);

            var text = exitCode == 0 ? CliCommands.ParseResult(settings.AiService, stdout) : null;
            if (text is null)
                throw new SchnackException(SchnackError.CliFailed, "CLI reported an error");

            return new ClaudeProcessResult(text, false);
        }
        finally
        {
            try { File.Delete(promptFile); }
            catch (Exception ex) { _logger.LogWarning("Could not delete CLI prompt file: {Type}", ex.GetType().Name); }
        }
    }
}
