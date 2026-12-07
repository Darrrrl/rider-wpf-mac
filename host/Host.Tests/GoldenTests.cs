using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace Host.Tests;

/// <summary>
/// M3 check: every XAML file of every sample renders to the stored golden image and reports the stored element tree.
/// Regenerate after an intended change with UPDATE_GOLDEN=1 and review the diff of host/Host.Tests/golden/.
/// </summary>
public sealed class GoldenTests
{
    private static readonly string GoldenDir = Path.Combine(Repo.Root, "host", "Host.Tests", "golden");
    private static bool Update => Environment.GetEnvironmentVariable("UPDATE_GOLDEN") == "1";

    public static TheoryData<string, string> Documents()
    {
        var data = new TheoryData<string, string>();
        foreach (var dir in Directory.GetDirectories(Path.Combine(Repo.Root, "samples")).Order())
        foreach (var file in Directory.GetFiles(dir, "*.xaml").Select(Path.GetFileName).Where(f => f != "App.xaml").Order())
            data.Add(Path.GetFileName(dir), file!);
        return data;
    }

    [Theory]
    [MemberData(nameof(Documents))]
    public void RendersGoldenImageAndTree(string sample, string file)
    {
        using var host = new HostProcess();
        var state = host.Open(sample, file);

        Assert.Empty(state["diagnostics"]!.AsArray().Where(d => d!["severity"]!.GetValue<string>() != "Info"));
        var render = state["render"]!;
        Assert.False(render["stale"]!.GetValue<bool>());
        var png = Convert.FromBase64String(render["data"]!.GetValue<string>());
        var tree = TreeText(state["tree"]!);

        var name = $"{sample}.{Path.GetFileNameWithoutExtension(file)}";
        var goldenPng = Path.Combine(GoldenDir, name + ".png");
        var goldenTree = Path.Combine(GoldenDir, name + ".tree.txt");
        if (Update)
        {
            Directory.CreateDirectory(GoldenDir);
            File.WriteAllBytes(goldenPng, png);
            File.WriteAllText(goldenTree, tree);
        }

        Assert.True(File.Exists(goldenPng), $"missing golden {goldenPng}; run with UPDATE_GOLDEN=1");
        Assert.Equal(File.ReadAllText(goldenTree), tree);
        AssertImagesMatch(File.ReadAllBytes(goldenPng), png, name);
    }

    /// <summary>Same size, and at most 0.1% of pixels differ by more than 24 in any channel (GPU antialiasing).</summary>
    private static void AssertImagesMatch(byte[] expectedPng, byte[] actualPng, string name)
    {
        var e = PngReader.Read(expectedPng);
        var a = PngReader.Read(actualPng);
        Assert.Equal((e.Width, e.Height), (a.Width, a.Height));
        var differing = 0;
        for (var i = 0; i < e.Rgba.Length; i += 4)
            for (var c = 0; c < 4; c++)
                if (Math.Abs(e.Rgba[i + c] - a.Rgba[i + c]) > 24) { differing++; break; }
        var limit = e.Width * e.Height / 1000;
        if (differing > limit)
        {
            var path = Path.Combine(Path.GetTempPath(), name + ".actual.png");
            File.WriteAllBytes(path, actualPng);
            Assert.Fail($"{name}: {differing} pixels differ (limit {limit}); actual image: {path}");
        }
    }

    public static string TreeText(JsonNode node)
    {
        var sb = new StringBuilder();
        void Write(JsonNode n, int depth)
        {
            var name = n["name"]?.GetValue<string>();
            sb.Append(' ', depth * 2).Append(n["type"]!.GetValue<string>());
            if (name is not null) sb.Append(" #").Append(name);
            sb.Append(CultureInfo.InvariantCulture, $" L{n["line"]}:{n["column"]} [{n["x"]},{n["y"]} {n["width"]}x{n["height"]}] id={n["id"]}\n");
            foreach (var c in n["children"]!.AsArray()) Write(c!, depth + 1);
        }
        Write(node, 0);
        return sb.ToString();
    }
}
