using Schnack.Models;

namespace Schnack.Services.Internal;

/// <summary>
/// Beantwortet an genau einer Stelle, ob nachbearbeitet wird und wer es tut.
/// Die Frage stellen Pipeline, Tray-Menü und Einstellungsdialog — liefen die auseinander,
/// böte die Oberfläche Optionen an, die die Pipeline nicht bedienen kann.
/// Der Aufrufer beschafft die Zugangs-Verfügbarkeit über <see cref="AccessAvailable"/>.
/// </summary>
internal static class SmoothingPolicy
{
    /// <summary>Keyed-DI-Schlüssel für die Nachbearbeitung, die nichts tut.</summary>
    internal const string Passthrough = "None";

    /// <summary>Keyed-DI-Schlüssel für die Nachbearbeitung über eine lokal angemeldete CLI.</summary>
    internal const string Cli = "Cli";

    /// <summary>Läuft der gewählte Dienst über seine CLI? Grok gibt es nur so.</summary>
    internal static bool UsesCli(AppSettings settings) => settings.AiService switch
    {
        AiService.Grok => true,
        AiService.Claude => settings.ClaudeUseCli,
        AiService.OpenAi => settings.OpenAiUseCli,
        _ => false
    };

    /// <summary>
    /// Ist der gewählte Zugang nutzbar: API-Schlüssel hinterlegt bzw. CLI installiert?
    /// Ob die CLI angemeldet ist, zeigt erst der Aufruf — eine Probe wäre zu langsam.
    /// </summary>
    internal static bool AccessAvailable(AppSettings settings, ISecretService secrets, ICliRunner cli) =>
        UsesCli(settings)
            ? cli.Find(CliCommands.For(settings.AiService).Program) is not null
            : secrets.HasKeyFor(settings.AiService);

    /// <summary>
    /// Wird tatsächlich geglättet? Nur wenn der Nutzer es will UND der Zugang verfügbar ist —
    /// sonst gäbe es bei jedem Diktat einen Fehler statt eines brauchbaren Ergebnisses.
    /// </summary>
    internal static bool IsActive(AppSettings settings, bool accessAvailable) =>
        settings.TextSmoothing && accessAvailable;

    /// <summary>
    /// Schlüssel, unter dem der <see cref="IPostProcessingService"/> aufgelöst wird. Ohne
    /// Glättung der Passthrough — dadurch bleibt die Auflösung im Orchestrator einheitlich.
    /// </summary>
    internal static string PostProcessingKey(AppSettings settings, bool accessAvailable) =>
        !IsActive(settings, accessAvailable) ? Passthrough
        : UsesCli(settings) ? Cli
        : settings.AiService.ToString();
}
