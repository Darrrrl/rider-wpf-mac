using System.Diagnostics;
using System.IO.Compression;
using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Host.Tests;

internal static class Repo
{
    public static readonly string Root = FindRoot();
    private static string Configuration => AppContext.BaseDirectory.Contains("/Release/") ? "Release" : "Debug";
    public static string HostExe => Path.Combine(Root, "host", "Host", "bin", Configuration, "net10.0-windows", "Host");
    public static string Cli => Path.Combine(Root, "host", "WpfMac.Cli", "bin", Configuration, "net10.0", "wpfmac");

    private static string FindRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "check.sh"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repo root not found");
    }

    private static readonly Dictionary<string, string> Built = [];

    /// <summary>Builds a sample through LibreWPF (once per test run) and returns its assembly path.</summary>
    public static string BuildSample(string sample)
    {
        lock (Built)
        {
            if (Built.TryGetValue(sample, out var dll)) return dll;
            var psi = new ProcessStartInfo(Cli, ["build", Path.Combine(Root, "samples", sample, sample + ".csproj")]) { RedirectStandardOutput = true, RedirectStandardError = true };
            using var p = Process.Start(psi)!;
            var err = p.StandardError.ReadToEndAsync();
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            Assert.True(p.ExitCode == 0, output + err.Result);
            return Built[sample] = output.Split('\n').Single(l => l.StartsWith("wpfmac-dll: "))["wpfmac-dll: ".Length..].Trim();
        }
    }
}

/// <summary>The designer host as the plugin sees it: a child process speaking line-delimited JSON-RPC.</summary>
internal sealed class HostProcess : IDisposable
{
    private readonly Process _p;
    private int _id;

    public HostProcess()
    {
        var psi = new ProcessStartInfo(Repo.HostExe) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        _p = Process.Start(psi)!;
        _p.ErrorDataReceived += (_, _) => { };
        _p.BeginErrorReadLine();
    }

    public bool HasExited => _p.HasExited;

    public JsonNode Call(string method, object? parameters = null)
    {
        var request = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = ++_id, ["method"] = method, ["params"] = JsonSerializer.SerializeToNode(parameters, JsonSerializerOptions.Web) };
        _p.StandardInput.WriteLine(request.ToJsonString());
        var read = _p.StandardOutput.ReadLineAsync();
        if (!read.Wait(TimeSpan.FromSeconds(60))) throw new TimeoutException(method);
        var response = JsonNode.Parse(read.Result ?? throw new EndOfStreamException("host exited"))!;
        Assert.Equal(_id, response["id"]!.GetValue<int>());
        Assert.True(response["error"] is null, response["error"]?.ToJsonString());
        return response["result"]!;
    }

    public JsonNode Open(string sample, string file, string? text = null, string method = "session/open", long version = 1) =>
        Call(method, Snapshot(sample, file, text, version));

    public static object Snapshot(string sample, string file, string? text = null, long version = 1)
    {
        var dir = Path.Combine(Repo.Root, "samples", sample);
        return new
        {
            version,
            primaryFileName = file,
            projectAssemblyPath = Repo.BuildSample(sample),
            files = new[]
            {
                new { fileName = file, kind = "Source", text = text ?? File.ReadAllText(Path.Combine(dir, file)) },
                new { fileName = "App.xaml", kind = "AppXaml", text = File.ReadAllText(Path.Combine(dir, "App.xaml")) },
            },
        };
    }

    public void Dispose()
    {
        try
        {
            if (!_p.HasExited)
            {
                _p.StandardInput.Close();
                if (!_p.WaitForExit(5000)) _p.Kill(entireProcessTree: true);
            }
        }
        finally { _p.Dispose(); }
    }
}

/// <summary>Decoder for the PNGs the host writes (8-bit RGBA, filter 0 only).</summary>
internal static class PngReader
{
    public static (int Width, int Height, byte[] Rgba) Read(byte[] png)
    {
        int width = 0, height = 0;
        using var idat = new MemoryStream();
        for (var i = 8; i < png.Length;)
        {
            var len = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(i));
            var type = System.Text.Encoding.ASCII.GetString(png, i + 4, 4);
            if (type == "IHDR")
            {
                width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(i + 8));
                height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(i + 12));
            }
            if (type == "IDAT") idat.Write(png, i + 8, len);
            i += 12 + len;
        }
        idat.Position = 0;
        using var z = new ZLibStream(idat, CompressionMode.Decompress);
        var raw = new MemoryStream();
        z.CopyTo(raw);
        var bytes = raw.ToArray();
        var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            Assert.Equal(0, bytes[y * (width * 4 + 1)]);
            Buffer.BlockCopy(bytes, y * (width * 4 + 1) + 1, rgba, y * width * 4, width * 4);
        }
        return (width, height, rgba);
    }
}
