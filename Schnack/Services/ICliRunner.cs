using System.Diagnostics;

namespace Schnack.Services;

/// <summary>
/// Findet und startet die lokal installierten KI-CLIs (claude, grok). Eigene Schnittstelle,
/// damit der Nachbearbeitungsdienst ohne echte CLI testbar bleibt.
/// </summary>
public interface ICliRunner
{
    /// <summary>Voller Pfad der Programmdatei (.exe oder npm-Shim .cmd) oder null. Gecacht.</summary>
    string? Find(string program);

    /// <summary>Cache leeren — nach einer Installation findet <see cref="Find"/> die CLI neu.</summary>
    void Refresh();

    /// <summary>
    /// Startet den Prozess ohne Fenster, schreibt <paramref name="stdin"/> und liefert Exit-Code
    /// und stdout. Nach <paramref name="timeout"/> wird der ganze Prozessbaum beendet und
    /// <c>SchnackException(CliTimeout)</c> geworfen.
    /// </summary>
    Task<(int ExitCode, string StdOut)> RunAsync(
        ProcessStartInfo psi, string stdin, TimeSpan timeout, CancellationToken ct);
}
