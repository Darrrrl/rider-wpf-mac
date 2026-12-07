using System.Runtime.InteropServices;

namespace WpfMac.Cli.Tests;

public sealed partial class PInvokeScannerTests : IDisposable
{
    // Never called; they only exist in this assembly's metadata for the scanner to find.
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out long point);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int MessageBoxW(IntPtr hwnd, string text, string caption, uint type);
    [DllImport("advapi32.dll", EntryPoint = "RegOpenKeyExW")] private static extern int OpenKey(IntPtr key, string sub, int opts, int sam, out IntPtr result);
    [DllImport("libc")] private static extern int getpid();

    private readonly string _dir = Directory.CreateTempSubdirectory("wpfmac-scan-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string CopyOfThisAssembly()
    {
        var path = Path.Combine(_dir, "Scanned.dll");
        File.Copy(typeof(PInvokeScannerTests).Assembly.Location, path);
        return path;
    }

    [Fact]
    public void WithoutShimEveryWindowsLibraryIsReported()
    {
        var findings = PInvokeScanner.Scan(CopyOfThisAssembly());
        Assert.Equal(["GetCursorPos", "MessageBoxW", "RegOpenKeyExW"], findings.Select(f => f.EntryPoint).Order());
        Assert.All(findings, f => Assert.Contains("DllNotFoundException", f.Problem));
        Assert.Contains(findings, f => f.Method.EndsWith("PInvokeScannerTests.OpenKey"));
    }

    [Fact]
    public void LibreWpfShimCoversItsExportsOnly()
    {
        // The shim LibreWPF copies into every app's output.
        var (code, output) = Cli.Run("build", Path.Combine(Repo.Root, "samples", "Hello", "Hello.csproj"));
        Assert.True(code == 0, output);
        var dll = output.Split('\n').Single(l => l.StartsWith("wpfmac-dll: "))["wpfmac-dll: ".Length..].Trim();
        File.Copy(Path.Combine(Path.GetDirectoryName(dll)!, "user32.dll"), Path.Combine(_dir, "user32.dll"));

        var findings = PInvokeScanner.Scan(CopyOfThisAssembly());

        Assert.Equal(["MessageBoxW", "RegOpenKeyExW"], findings.Select(f => f.EntryPoint).Order());
        Assert.Contains("EntryPointNotFoundException", findings.Single(f => f.EntryPoint == "MessageBoxW").Problem);
    }
}
