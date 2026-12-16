using System.Diagnostics;
using Schnack.Models;
using Schnack.Services;

namespace Schnack.Tests;

public class CliRunnerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "SchnackCliTests_" + Guid.NewGuid().ToString("N"));

    public CliRunnerTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Search_FindsTheNpmCmdShim()
    {
        var shim = Path.Combine(_dir, "claude.cmd");
        File.WriteAllText(shim, "@echo off");

        Assert.Equal(shim, CliRunner.Search("claude", "Z:\\nowhere;" + _dir));
        Assert.Null(CliRunner.Search("grok", _dir));
    }

    [Fact]
    public void Search_PrefersExeOverCmd()
    {
        File.WriteAllText(Path.Combine(_dir, "grok.cmd"), "");
        var exe = Path.Combine(_dir, "grok.exe");
        File.WriteAllText(exe, "");

        Assert.Equal(exe, CliRunner.Search("grok", _dir));
    }

    [Fact]
    public async Task RunAsync_PassesUtf8BothWays()
    {
        // findstr gibt passende Zeilen von stdin unverändert zurück.
        var psi = new ProcessStartInfo("findstr") { ArgumentList = { "^" } };

        var (exitCode, stdout) = await new CliRunner().RunAsync(
            psi, "äöü ß\n", TimeSpan.FromSeconds(10), CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Equal("äöü ß", stdout.Trim());
    }

    [Fact]
    public async Task RunAsync_Timeout_KillsTheProcessQuickly()
    {
        var psi = new ProcessStartInfo("ping") { ArgumentList = { "-n", "30", "127.0.0.1" } };
        var watch = Stopwatch.StartNew();

        var ex = await Assert.ThrowsAsync<SchnackException>(() => new CliRunner().RunAsync(
            psi, "", TimeSpan.FromMilliseconds(500), CancellationToken.None));

        Assert.Equal(SchnackError.CliTimeout, ex.Code);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(8), $"took {watch.Elapsed}");
    }

    [Fact]
    public async Task RunAsync_Cancellation_IsNotReportedAsTimeout()
    {
        var psi = new ProcessStartInfo("ping") { ArgumentList = { "-n", "30", "127.0.0.1" } };
        using var cts = new CancellationTokenSource(300);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new CliRunner().RunAsync(
            psi, "", TimeSpan.FromSeconds(30), cts.Token));
    }
}
