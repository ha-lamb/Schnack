using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using Schnack.Models;

namespace Schnack.Services;

public sealed class CliRunner : ICliRunner
{
    // .exe zuerst; npm legt claude als .cmd-Shim ab, den CreateProcess ohne Endung nicht findet.
    private static readonly string[] Extensions = [".exe", ".cmd"];

    private readonly ConcurrentDictionary<string, string?> _cache = new(StringComparer.OrdinalIgnoreCase);

    public string? Find(string program) => _cache.GetOrAdd(program, p => Search(p, SearchPath()));

    public void Refresh() => _cache.Clear();

    /// <summary>
    /// PATH des Prozesses plus der aktuelle Benutzer- und System-PATH aus der Registry: der
    /// Prozess-PATH steht auf dem Stand des Schnack-Starts, eine danach installierte CLI
    /// fände er sonst erst nach einem Neustart.
    /// </summary>
    internal static string SearchPath() => string.Join(Path.PathSeparator, new[]
    {
        Environment.GetEnvironmentVariable("PATH"),
        Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User),
        Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine)
    }.Where(p => !string.IsNullOrEmpty(p)));

    internal static string? Search(string program, string searchPath)
    {
        foreach (var dir in searchPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var ext in Extensions)
            {
                try
                {
                    var candidate = Path.Combine(dir.Trim().Trim('"'), program + ext);
                    if (File.Exists(candidate))
                        return candidate;
                }
                catch (ArgumentException) { /* kaputter PATH-Eintrag */ }
            }
        }
        return null;
    }

    public async Task<(int ExitCode, string StdOut)> RunAsync(
        ProcessStartInfo psi, string stdin, TimeSpan timeout, CancellationToken ct)
    {
        psi.UseShellExecute = false;
        // Ohne CreateNoWindow blitzt ein Konsolenfenster auf und nimmt dem Zielfenster den Fokus.
        psi.CreateNoWindow = true;
        psi.RedirectStandardInput = true;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        // Eine GUI-App nähme sonst die OEM-Codepage — Umlaute gingen kaputt. Ohne BOM, sonst
        // landete das BOM im Prompt.
        psi.StandardInputEncoding = new UTF8Encoding(false);
        psi.StandardOutputEncoding = Encoding.UTF8;
        psi.StandardErrorEncoding = Encoding.UTF8;
        psi.Environment["PATH"] = SearchPath();

        using var process = Process.Start(psi)
            ?? throw new SchnackException(SchnackError.CliFailed, "CLI process did not start");

        // Beide Ströme parallel leeren, sonst blockiert die CLI bei vollem stderr-Puffer.
        var stdOut = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stdErr = process.StandardError.ReadToEndAsync(CancellationToken.None);

        using var timeoutCts = new CancellationTokenSource(timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
        try
        {
            try
            {
                await process.StandardInput.WriteAsync(stdin.AsMemory(), linked.Token);
                process.StandardInput.Close();
            }
            catch (IOException) { /* CLI hat vorzeitig beendet — Exit-Code sagt mehr */ }

            await process.WaitForExitAsync(linked.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (Exception) { /* schon beendet */ }

            if (ct.IsCancellationRequested)
                throw;
            throw new SchnackException(SchnackError.CliTimeout, "CLI did not answer in time");
        }

        // Ein Enkelprozess kann die Pipe offen halten — nicht unbegrenzt warten.
        var output = await stdOut.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        _ = stdErr.ContinueWith(t => t.Exception, TaskScheduler.Default);
        return (process.ExitCode, output);
    }
}
