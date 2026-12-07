using System.Xml.Linq;

namespace WpfMac.Cli;

public sealed class WpfMacException(string message) : Exception(message);

/// <summary>
/// Builds a WPF project with LibreWPF without touching the user's .csproj: writes a sibling project
/// (same directory, so globs, Directory.Build.* and relative paths behave the same) whose only differences are
/// the SDK, its own obj/bin folders and, if needed, the target framework.
/// </summary>
public static class ProjectSwitcher
{
    public const string LibreWpfSdkVersion = "0.1.0-preview.69";
    public const string RequiredTfm = "net10.0-windows";
    public const string Prefix = ".librewpf.";

    public sealed record Result(string ProjectPath, IReadOnlyList<string> GeneratedFiles, IReadOnlyList<string> Warnings);

    public static Result Generate(string csprojPath, string sdkVersion = LibreWpfSdkVersion)
    {
        var generated = new List<string>();
        var warnings = new List<string>();
        try
        {
            var path = GenerateOne(Path.GetFullPath(csprojPath), sdkVersion, generated, warnings, new Dictionary<string, string>());
            return new Result(path, generated, warnings);
        }
        catch
        {
            Cleanup(generated);
            throw;
        }
    }

    public static void Cleanup(IEnumerable<string> files)
    {
        foreach (var f in files) File.Delete(f);
    }

    public static bool IsWpfProject(XDocument doc)
    {
        var sdk = doc.Root?.Attribute("Sdk")?.Value ?? "";
        return sdk.Contains("WindowsDesktop", StringComparison.OrdinalIgnoreCase)
            || sdk.StartsWith("LibreWPF.Sdk", StringComparison.OrdinalIgnoreCase)
            || doc.Descendants().Any(e => e.Name.LocalName == "UseWPF" && e.Value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase));
    }

    private static string GenerateOne(string csproj, string sdkVersion, List<string> generated, List<string> warnings, Dictionary<string, string> done)
    {
        if (done.TryGetValue(csproj, out var existing)) return existing;
        if (!File.Exists(csproj)) throw new WpfMacException($"Project not found: {csproj}");

        var doc = XDocument.Load(csproj);
        var root = doc.Root!;
        var name = Path.GetFileNameWithoutExtension(csproj);
        var sdk = root.Attribute("Sdk")?.Value;

        if (sdk is null)
            throw new WpfMacException($"{name}: only SDK-style projects are supported. Convert the project (for example with 'dotnet upgrade-assistant') first.");
        if (sdk.StartsWith("LibreWPF.Sdk", StringComparison.OrdinalIgnoreCase))
            return done[csproj] = csproj; // already LibreWPF: build as is
        if (sdk is not ("Microsoft.NET.Sdk" or "Microsoft.NET.Sdk.WindowsDesktop"))
            throw new WpfMacException($"{name}: unsupported project SDK '{sdk}'. Expected Microsoft.NET.Sdk or Microsoft.NET.Sdk.WindowsDesktop.");
        if (!IsWpfProject(doc))
            throw new WpfMacException($"{name}: not a WPF project (UseWPF is not true).");

        var ns = root.Name.Namespace;
        var dir = Path.GetDirectoryName(csproj)!;
        var output = Path.Combine(dir, Prefix + name + Path.GetExtension(csproj));
        done[csproj] = output;

        var pre = new XElement(ns + "PropertyGroup",
            new XElement(ns + "BaseIntermediateOutputPath", "obj/librewpf/"),
            new XElement(ns + "MSBuildProjectExtensionsPath", "obj/librewpf/"),
            new XElement(ns + "BaseOutputPath", "bin/librewpf/"),
            new XElement(ns + "AssemblyName", name),
            new XElement(ns + "RootNamespace", name.Replace(' ', '_')));

        var post = new XElement(ns + "PropertyGroup",
            new XElement(ns + "DefaultItemExcludes", "$(DefaultItemExcludes);bin/**;obj/**"));

        var tfms = root.Descendants(ns + "TargetFramework").Concat(root.Descendants(ns + "TargetFrameworks"))
            .SelectMany(e => e.Value.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)).ToList();
        if (tfms.Count == 0)
        {
            warnings.Add($"{name}: no TargetFramework in {Path.GetFileName(csproj)}; building as {RequiredTfm}.");
            post.Add(new XElement(ns + "TargetFramework", RequiredTfm), new XElement(ns + "TargetFrameworks", ""));
        }
        else if (tfms.Count != 1 || tfms[0] != RequiredTfm)
        {
            if (tfms.Any(t => !t.StartsWith("net") || t.StartsWith("net4") || t.StartsWith("netcore") || t.StartsWith("netstandard")) && !tfms.Contains(RequiredTfm))
                throw new WpfMacException($"{name}: target framework '{string.Join(";", tfms)}' cannot run on LibreWPF. Use {RequiredTfm} (.NET Framework and netcoreapp are not supported).");
            if (!tfms.Contains(RequiredTfm))
                warnings.Add($"{name}: retargeted from '{string.Join(";", tfms)}' to {RequiredTfm} for this run only; LibreWPF {sdkVersion} supports only {RequiredTfm}.");
            post.Add(new XElement(ns + "TargetFramework", RequiredTfm), new XElement(ns + "TargetFrameworks", ""));
        }

        var refs = new XElement(ns + "ItemGroup");
        foreach (var pr in root.Descendants(ns + "ProjectReference").ToList())
        {
            var include = pr.Attribute("Include")?.Value;
            if (include is null || include.Contains('$')) continue; // shortcut: references built from MSBuild properties are left alone
            var refPath = Path.GetFullPath(Path.Combine(dir, include.Replace('\\', '/')));
            if (!File.Exists(refPath) || !IsWpfProject(XDocument.Load(refPath))) continue;
            var genRef = GenerateOne(refPath, sdkVersion, generated, warnings, done);
            if (genRef == refPath) continue;
            refs.Add(new XElement(ns + "ProjectReference", new XAttribute("Remove", include)));
            refs.Add(new XElement(ns + "ProjectReference", new XAttribute("Include", genRef), pr.Attributes().Where(a => a.Name != "Include"), pr.Elements()));
        }

        var project = new XElement(ns + "Project",
            root.Attributes().Where(a => a.Name != "Sdk" && !a.IsNamespaceDeclaration),
            new XComment($" Generated by rider-wpf-mac from {Path.GetFileName(csproj)} for a LibreWPF build. Deleted after the build; do not edit. "),
            pre,
            SdkImport(ns, "Sdk.props", sdkVersion),
            root.Nodes(),
            post,
            refs.HasElements ? refs : null,
            SdkImport(ns, "Sdk.targets", sdkVersion));

        new XDocument(project).Save(output);
        generated.Add(output);
        return output;
    }

    private static XElement SdkImport(XNamespace ns, string file, string version) =>
        new(ns + "Import", new XAttribute("Project", file), new XAttribute("Sdk", "LibreWPF.Sdk"), new XAttribute("Version", version));
}
