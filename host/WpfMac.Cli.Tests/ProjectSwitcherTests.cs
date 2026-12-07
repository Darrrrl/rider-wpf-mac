using System.Xml.Linq;
using WpfMac.Cli;

namespace WpfMac.Cli.Tests;

public sealed class ProjectSwitcherTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("wpfmac-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Project(string relPath, string body, string sdk = "Microsoft.NET.Sdk")
    {
        var path = Path.Combine(_dir, relPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $"<Project Sdk=\"{sdk}\">{body}</Project>");
        return path;
    }

    private const string Wpf = "<PropertyGroup><OutputType>WinExe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF></PropertyGroup>";

    [Fact]
    public void GeneratesSiblingWithLibreWpfSdkAndLeavesOriginalUntouched()
    {
        var csproj = Project("App/App.csproj", Wpf + "<ItemGroup><None Include=\"x.txt\" /></ItemGroup>");
        var before = File.ReadAllBytes(csproj);

        var r = ProjectSwitcher.Generate(csproj);

        Assert.Equal(Path.Combine(_dir, "App", ".librewpf.App.csproj"), r.ProjectPath);
        Assert.Equal(before, File.ReadAllBytes(csproj));
        Assert.Empty(r.Warnings);
        var root = XDocument.Load(r.ProjectPath).Root!;
        Assert.Null(root.Attribute("Sdk"));
        var imports = root.Elements("Import").ToList();
        Assert.All(imports, i => Assert.Equal("LibreWPF.Sdk", i.Attribute("Sdk")!.Value));
        Assert.All(imports, i => Assert.Equal(ProjectSwitcher.LibreWpfSdkVersion, i.Attribute("Version")!.Value));
        Assert.Equal(["Sdk.props", "Sdk.targets"], imports.Select(i => i.Attribute("Project")!.Value));
        Assert.Equal("App", root.Descendants("AssemblyName").Single().Value);
        Assert.Equal("obj/librewpf/", root.Descendants("BaseIntermediateOutputPath").Single().Value);
        Assert.Single(root.Descendants("None")); // body copied
        ProjectSwitcher.Cleanup(r.GeneratedFiles);
        Assert.False(File.Exists(r.ProjectPath));
    }

    [Fact]
    public void RetargetsOlderWindowsTfmWithWarning()
    {
        var csproj = Project("App/App.csproj", Wpf.Replace("net10.0-windows", "net8.0-windows"));
        var r = ProjectSwitcher.Generate(csproj);
        Assert.Contains(r.Warnings, w => w.Contains("net8.0-windows") && w.Contains(ProjectSwitcher.RequiredTfm));
        var tfms = XDocument.Load(r.ProjectPath).Root!.Descendants("TargetFramework").Select(e => e.Value).ToList();
        Assert.Equal(ProjectSwitcher.RequiredTfm, tfms.Last()); // the override comes after the user's value
    }

    [Fact]
    public void MissingTfmIsSetWithWarning()
    {
        var csproj = Project("App/App.csproj", "<PropertyGroup><UseWPF>true</UseWPF></PropertyGroup>");
        var r = ProjectSwitcher.Generate(csproj);
        Assert.Contains(r.Warnings, w => w.Contains("no TargetFramework"));
        Assert.Equal(ProjectSwitcher.RequiredTfm, XDocument.Load(r.ProjectPath).Root!.Descendants("TargetFramework").Single().Value);
    }

    [Theory]
    [InlineData("<PropertyGroup><TargetFramework>net48</TargetFramework><UseWPF>true</UseWPF></PropertyGroup>", "cannot run on LibreWPF")]
    [InlineData("<PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>", "not a WPF project")]
    public void RejectsUnsupportedProjects(string body, string message)
    {
        var csproj = Project("App/App.csproj", body);
        var e = Assert.Throws<WpfMacException>(() => ProjectSwitcher.Generate(csproj));
        Assert.Contains(message, e.Message);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(csproj)!, ".librewpf.*"));
    }

    [Fact]
    public void RejectsLegacyNonSdkProjects()
    {
        var path = Path.Combine(_dir, "Old.csproj");
        File.WriteAllText(path, "<Project ToolsVersion=\"15.0\" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\"><PropertyGroup /></Project>");
        Assert.Contains("SDK-style", Assert.Throws<WpfMacException>(() => ProjectSwitcher.Generate(path)).Message);
    }

    [Fact]
    public void LibreWpfProjectIsUsedAsIs()
    {
        var csproj = Project("App/App.csproj", Wpf, sdk: "LibreWPF.Sdk/0.1.0-preview.69");
        var r = ProjectSwitcher.Generate(csproj);
        Assert.Equal(csproj, r.ProjectPath);
        Assert.Empty(r.GeneratedFiles);
    }

    [Fact]
    public void RewritesWpfProjectReferencesButNotPlainOnes()
    {
        Project("Controls/Controls.csproj", "<PropertyGroup><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF></PropertyGroup>");
        Project("Model/Model.csproj", "<PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>");
        var csproj = Project("App/App.csproj", Wpf + "<ItemGroup><ProjectReference Include=\"..\\Controls\\Controls.csproj\" /><ProjectReference Include=\"../Model/Model.csproj\" /></ItemGroup>");

        var r = ProjectSwitcher.Generate(csproj);

        Assert.Equal(2, r.GeneratedFiles.Count);
        var refs = XDocument.Load(r.ProjectPath).Root!.Elements("ItemGroup").Last().Elements("ProjectReference").ToList();
        Assert.Equal("..\\Controls\\Controls.csproj", refs[0].Attribute("Remove")!.Value);
        Assert.Equal(Path.Combine(_dir, "Controls", ".librewpf.Controls.csproj"), refs[1].Attribute("Include")!.Value);
        Assert.DoesNotContain(refs, e => e.Attribute("Remove")?.Value.Contains("Model") == true);
        ProjectSwitcher.Cleanup(r.GeneratedFiles);
    }
}
