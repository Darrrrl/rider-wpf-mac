using System.Diagnostics;

namespace WpfMac.Cli.Tests;

internal static class Cli
{
    /// <summary>Runs the real wpfmac executable; returns exit code and combined output. Kills it after the timeout.</summary>
    public static (int ExitCode, string Output) Run(params string[] args) => Run(TimeSpan.FromMinutes(5), args);

    public static (int ExitCode, string Output) Run(TimeSpan timeout, params string[] args)
    {
        var psi = new ProcessStartInfo(Repo.Cli) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeout))
        {
            p.Kill(entireProcessTree: true);
            return (-1, $"timed out after {timeout}\n{stdout.Result}{stderr.Result}");
        }
        return (p.ExitCode, stdout.Result + stderr.Result);
    }
}
