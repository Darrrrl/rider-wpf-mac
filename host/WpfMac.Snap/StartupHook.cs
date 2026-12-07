using System.IO;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using WpfMac.Snap;

/// <summary>
/// DOTNET_STARTUP_HOOKS entry point. Active only when WPFMAC_SNAP=&lt;png path&gt; is set: after the first window has
/// rendered, writes the PNG plus &lt;png&gt;.json (startup ms, working set) and, with WPFMAC_SNAP_EXIT=1, exits.
/// On failure it writes &lt;png&gt;.error.txt and exits with code 3.
/// </summary>
internal static class StartupHook
{
    private static int _done;

    public static void Initialize()
    {
        var png = Environment.GetEnvironmentVariable("WPFMAC_SNAP");
        if (string.IsNullOrEmpty(png)) return;
        var exit = Environment.GetEnvironmentVariable("WPFMAC_SNAP_EXIT") == "1";
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) =>
        {
            var window = (Window)sender;
            window.ContentRendered += (_, _) =>
            {
                if (Interlocked.Exchange(ref _done, 1) == 1) return;
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => Snap(window, png, exit));
            };
        }));
    }

    private static void Snap(Window window, string png, bool exit)
    {
        var code = 0;
        try
        {
            var startupMs = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;
            // Window.ActualHeight includes the title bar; the root visual is the client area that actually renders.
            var client = System.Windows.Media.VisualTreeHelper.GetChildrenCount(window) > 0
                ? (UIElement)System.Windows.Media.VisualTreeHelper.GetChild(window, 0) : window;
            var w = (uint)Math.Ceiling(client.RenderSize.Width);
            var h = (uint)Math.Ceiling(client.RenderSize.Height);
            var rgba = Renderer.RenderRgba(window, w, h);
            using (var f = File.Create(png)) Png.Write(f, rgba, (int)w, (int)h);
            var p = Process.GetCurrentProcess();
            File.WriteAllText(png + ".json", JsonSerializer.Serialize(new
            {
                window.Title,
                Width = w,
                Height = h,
                StartupMs = Math.Round(startupMs),
                WorkingSetMb = Math.Round(p.WorkingSet64 / 1048576.0, 1),
                PrivateMb = Math.Round(p.PrivateMemorySize64 / 1048576.0, 1),
                DistinctColors = Enumerable.Range(0, rgba.Length / 4).Select(i => BitConverter.ToInt32(rgba, i * 4)).Distinct().Count(),
                ManagedMb = Math.Round(GC.GetTotalMemory(false) / 1048576.0, 1),
            }));
        }
        catch (Exception e)
        {
            File.WriteAllText(png + ".error.txt", e.ToString());
            code = 3;
        }
        if (!exit) return;
        Application.Current?.Shutdown(code);
        Environment.Exit(code); // shortcut: some preview builds keep native loops alive after Shutdown
    }
}
