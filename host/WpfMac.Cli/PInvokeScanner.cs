using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;

namespace WpfMac.Cli;

/// <summary>
/// Finds P/Invokes in a built assembly that cannot work on macOS. LibreWPF copies a Win32 shim (one Mach-O library
/// under names such as user32.dll, kernel32.dll) into the output folder; a P/Invoke is fine if it targets a non-Windows
/// library, or a shimmed library that exports the entry point.
/// </summary>
public static class PInvokeScanner
{
    private static readonly HashSet<string> WindowsDlls = new(StringComparer.OrdinalIgnoreCase)
    {
        "kernel32", "user32", "gdi32", "advapi32", "shell32", "ole32", "oleaut32", "comctl32", "comdlg32", "dwmapi",
        "uxtheme", "winmm", "ntdll", "shlwapi", "version", "wininet", "winhttp", "ws2_32", "setupapi", "crypt32", "imm32",
        "msimg32", "winspool.drv", "gdiplus", "d3d9", "d3d11", "d3d12", "dxgi", "d2d1", "dwrite", "opengl32", "mpr",
        "netapi32", "psapi", "secur32", "userenv", "wtsapi32", "iphlpapi", "rpcrt4", "hid", "powrprof", "kernelbase",
    };

    public sealed record Finding(string Method, string Library, string EntryPoint, string Problem);

    public static List<Finding> Scan(string assemblyPath)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(assemblyPath))!;
        using var pe = new PEReader(File.OpenRead(assemblyPath));
        var md = pe.GetMetadataReader();
        var findings = new List<Finding>();
        var shims = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var h in md.MethodDefinitions)
            {
                var m = md.GetMethodDefinition(h);
                var import = m.GetImport();
                if (import.Module.IsNil) continue;
                var lib = md.GetString(md.GetModuleReference(import.Module).Name);
                var entry = import.Name.IsNil ? md.GetString(m.Name) : md.GetString(import.Name);
                var type = md.GetTypeDefinition(m.GetDeclaringType());
                var method = $"{md.GetString(type.Namespace)}.{md.GetString(type.Name)}.{md.GetString(m.Name)}".TrimStart('.');
                var problem = Check(dir, lib, entry, shims);
                if (problem is not null) findings.Add(new Finding(method, lib, entry, problem));
            }
        }
        finally
        {
            foreach (var handle in shims.Values) if (handle != IntPtr.Zero) NativeLibrary.Free(handle);
        }
        return findings;
    }

    private static string? Check(string dir, string lib, string entry, Dictionary<string, IntPtr> shims)
    {
        var name = Path.GetExtension(lib).Equals(".dll", StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(lib) : lib;
        var shimPath = Path.Combine(dir, name.Contains('.') ? name : name + ".dll");
        if (!shims.TryGetValue(shimPath, out var handle))
            shims[shimPath] = handle = File.Exists(shimPath) && NativeLibrary.TryLoad(shimPath, out var h) ? h : IntPtr.Zero;
        if (handle != IntPtr.Zero)
            return NativeLibrary.TryGetExport(handle, entry, out _) || NativeLibrary.TryGetExport(handle, entry + "W", out _)
                ? null
                : $"{lib} is only partly emulated by LibreWPF and has no '{entry}'; the call throws EntryPointNotFoundException on macOS.";
        if (WindowsDlls.Contains(name))
            return $"{lib} is a Windows system library and does not exist on macOS; the call throws DllNotFoundException.";
        return null;
    }
}
