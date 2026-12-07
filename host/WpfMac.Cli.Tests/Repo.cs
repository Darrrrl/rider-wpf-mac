namespace WpfMac.Cli.Tests;

internal static class Repo
{
    public static readonly string Root = FindRoot();

    /// <summary>The real wpfmac build output (it carries the snapshot hook), same configuration as these tests.</summary>
    public static string Cli => Path.Combine(Root, "host", "WpfMac.Cli", "bin", Configuration, "net10.0", "wpfmac");

    private static string Configuration => AppContext.BaseDirectory.Contains($"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}") ? "Release" : "Debug";

    private static string FindRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "check.sh"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repo root (check.sh) not found");
    }
}
