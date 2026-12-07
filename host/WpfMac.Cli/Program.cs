using System.Diagnostics;
using System.Text.Json;

namespace WpfMac.Cli;

/// <summary>
/// wpfmac generate|build|run &lt;project.csproj&gt; [-c Configuration] [--snap out.png] [--exit-after-snap]
/// build prints "wpfmac-output: &lt;path to the app host&gt;" as its last line.
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length < 2 || args[0] is not ("generate" or "build" or "run"))
        {
            Console.Error.WriteLine("usage: wpfmac generate|build|run <project.csproj> [-c Debug] [--snap out.png] [--exit-after-snap]");
            return 2;
        }
        try
        {
            var config = Option(args, "-c") ?? "Debug";
            if (args[0] == "generate")
            {
                var r = ProjectSwitcher.Generate(args[1]);
                r.Warnings.ToList().ForEach(w => Console.Error.WriteLine("warning: " + w));
                Console.WriteLine(r.ProjectPath);
                return 0;
            }
            var app = Build(args[1], config);
            if (app is null) return 1;
            Console.WriteLine("wpfmac-output: " + app);
            if (args[0] == "build") return 0;

            var psi = new ProcessStartInfo(app) { WorkingDirectory = Path.GetDirectoryName(app)! };
            var snap = Option(args, "--snap");
            if (snap is not null)
            {
                psi.Environment["DOTNET_STARTUP_HOOKS"] = SnapHookPath();
                psi.Environment["WPFMAC_SNAP"] = Path.GetFullPath(snap);
                if (args.Contains("--exit-after-snap")) psi.Environment["WPFMAC_SNAP_EXIT"] = "1";
            }
            using var p = Process.Start(psi)!;
            p.WaitForExit();
            return p.ExitCode;
        }
        catch (WpfMacException e)
        {
            Console.Error.WriteLine("error: " + e.Message);
            return 1;
        }
    }

    /// <summary>Generates the LibreWPF project, builds it and returns the app host path, or null if the build failed.</summary>
    public static string? Build(string csproj, string config)
    {
        // The run configuration and the designer may build the same project at once; they share the generated file.
        using var _ = LockProject(csproj);
        var gen = ProjectSwitcher.Generate(csproj);
        try
        {
            gen.Warnings.ToList().ForEach(w => Console.Error.WriteLine("warning: " + w));
            if (Dotnet("build", gen.ProjectPath, "-c", config, "-nologo").ExitCode != 0) return null;
            var props = Dotnet("msbuild", gen.ProjectPath, $"-p:Configuration={config}", "-getProperty:RunCommand", "-getProperty:TargetPath", true);
            var json = JsonDocument.Parse(props.Output).RootElement.GetProperty("Properties");
            var run = json.GetProperty("RunCommand").GetString();
            var dll = json.GetProperty("TargetPath").GetString()!;
            foreach (var f in PInvokeScanner.Scan(dll))
                Console.Error.WriteLine($"warning WPFMAC001: {f.Method}: P/Invoke {f.Library}!{f.EntryPoint}: {f.Problem} Guard it with OperatingSystem.IsWindows().");
            Console.WriteLine("wpfmac-dll: " + dll);
            return File.Exists(run) ? run : dll;
        }
        finally
        {
            ProjectSwitcher.Cleanup(gen.GeneratedFiles);
        }
    }

    /// <summary>Exclusive lock (flock via FileShare.None) on obj/librewpf/wpfmac.lock of the project, waiting up to 10 minutes.</summary>
    private static FileStream LockProject(string csproj)
    {
        var dir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(csproj))!, "obj", "librewpf");
        Directory.CreateDirectory(dir);
        var deadline = DateTime.UtcNow.AddMinutes(10);
        var announced = false;
        while (true)
        {
            try
            {
                return new FileStream(Path.Combine(dir, "wpfmac.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (DateTime.UtcNow < deadline)
            {
                if (!announced) Console.Error.WriteLine("wpfmac: waiting for another build of this project to finish");
                announced = true;
                Thread.Sleep(200);
            }
        }
    }

    /// <summary>The startup hook ships next to this assembly (see WpfMac.Cli.csproj).</summary>
    public static string SnapHookPath() => Path.Combine(AppContext.BaseDirectory, "WpfMac.Snap.dll");

    private static (int ExitCode, string Output) Dotnet(params object[] args)
    {
        var capture = args.LastOrDefault() is true;
        var psi = new ProcessStartInfo("dotnet") { RedirectStandardOutput = capture };
        foreach (var a in args.OfType<string>()) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var output = capture ? p.StandardOutput.ReadToEnd() : "";
        p.WaitForExit();
        return (p.ExitCode, output);
    }

    private static string? Option(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
