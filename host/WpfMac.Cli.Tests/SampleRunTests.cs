using System.Reflection.Metadata;
using System.Text.Json;

namespace WpfMac.Cli.Tests;

/// <summary>M2 check: every sample builds through LibreWPF, launches, and its window renders.</summary>
public sealed class SampleRunTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("wpfmac-run-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    public static TheoryData<string> Samples() =>
        new(Directory.GetDirectories(Path.Combine(Repo.Root, "samples")).Select(Path.GetFileName).Order()!);

    [Theory]
    [MemberData(nameof(Samples))]
    public void SampleBuildsLaunchesAndRendersItsWindow(string sample)
    {
        var csproj = Path.Combine(Repo.Root, "samples", sample, sample + ".csproj");
        var before = File.ReadAllBytes(csproj);
        var png = Path.Combine(_dir, sample + ".png");

        var (code, output) = Cli.Run(TimeSpan.FromMinutes(3), "run", csproj, "--snap", png, "--exit-after-snap");

        Assert.True(code == 0, $"exit {code}\n{output}\n{(File.Exists(png + ".error.txt") ? File.ReadAllText(png + ".error.txt") : "")}");
        Assert.True(File.Exists(png), output);
        var info = JsonDocument.Parse(File.ReadAllText(png + ".json")).RootElement;
        Assert.True(info.GetProperty("Width").GetInt32() > 100 && info.GetProperty("Height").GetInt32() > 100, info.ToString());
        Assert.True(info.GetProperty("DistinctColors").GetInt32() > 2, "window rendered blank: " + info);
        Assert.Equal(before, File.ReadAllBytes(csproj));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(csproj)!, ".librewpf.*"));
    }

    [Fact]
    public void DebugSymbolsPointAtTheUsersOwnSourceFiles()
    {
        // Breakpoints bind only if the PDB names the files the user edits, not copies of them.
        var csproj = Path.Combine(Repo.Root, "samples", "Mvvm", "Mvvm.csproj");
        var (code, output) = Cli.Run("build", csproj);
        Assert.True(code == 0, output);
        var dll = output.Split('\n').Single(l => l.StartsWith("wpfmac-dll: "))["wpfmac-dll: ".Length..].Trim();

        using var pdb = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(Path.ChangeExtension(dll, ".pdb")));
        var md = pdb.GetMetadataReader();
        var docs = md.Documents.Select(d => md.GetString(md.GetDocument(d).Name)).ToList();

        Assert.Contains(Path.Combine(Repo.Root, "samples", "Mvvm", "CounterViewModel.cs"), docs);
        Assert.Contains(Path.Combine(Repo.Root, "samples", "Mvvm", "MainWindow.xaml.cs"), docs);
    }

    [Fact]
    public void UnsupportedProjectGetsAClearError()
    {
        var csproj = Path.Combine(_dir, "Lib.csproj");
        File.WriteAllText(csproj, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net48</TargetFramework><UseWPF>true</UseWPF></PropertyGroup></Project>");
        var (code, output) = Cli.Run("build", csproj);
        Assert.Equal(1, code);
        Assert.Contains("error: Lib: target framework 'net48' cannot run on LibreWPF", output);
    }
}
