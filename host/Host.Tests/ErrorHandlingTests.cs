using System.Text.Json.Nodes;

namespace Host.Tests;

/// <summary>M3: broken XAML, missing types and event handlers are handled without losing the surface.</summary>
public sealed class ErrorHandlingTests
{
    private static string Hello => File.ReadAllText(Path.Combine(Repo.Root, "samples", "Hello", "MainWindow.xaml"));

    private static JsonNode[] Diagnostics(JsonNode state, string severity) =>
        [.. state["diagnostics"]!.AsArray().Where(d => d!["severity"]!.GetValue<string>() == severity)!];

    private static IEnumerable<JsonNode> All(JsonNode n) => [n, .. n["children"]!.AsArray().SelectMany(c => All(c!))];

    [Fact]
    public void HandshakeReportsProtocolAndProcess()
    {
        using var host = new HostProcess();
        var hs = host.Call("initialize");
        Assert.Equal(1, hs["protocolVersion"]!.GetValue<int>());
        Assert.StartsWith("LibreWPF", hs["runtime"]!.GetValue<string>());
        Assert.True(hs["processId"]!.GetValue<int>() > 0);
    }

    [Fact]
    public void BrokenXamlKeepsTheLastGoodFrameAndReportsTheLine()
    {
        using var host = new HostProcess();
        var good = host.Open("Hello", "MainWindow.xaml");
        var broken = Hello.Replace("<TextBlock Text", "<TextBlock <Text"); // line 5

        var state = host.Open("Hello", "MainWindow.xaml", broken, "session/update", 2);

        var error = Assert.Single(Diagnostics(state, "Error"));
        Assert.Equal(5, error["line"]!.GetValue<int>());
        Assert.True(state["render"]!["stale"]!.GetValue<bool>());
        Assert.Equal(good["render"]!["data"]!.GetValue<string>(), state["render"]!["data"]!.GetValue<string>());
        Assert.Equal(2, state["version"]!.GetValue<long>());
        Assert.Equal("pong", host.Call("ping").GetValue<string>());

        var fixedAgain = host.Open("Hello", "MainWindow.xaml", Hello, "session/update", 3);
        Assert.False(fixedAgain["render"]!["stale"]!.GetValue<bool>());
        Assert.Empty(Diagnostics(fixedAgain, "Error"));
    }

    [Fact]
    public void UnknownTypeBecomesAPlaceholderAtItsLine()
    {
        using var host = new HostProcess();
        var text = Hello.Replace(
            "    <TextBlock Text=\"Hello, WPF on Mac\"",
            "    <StackPanel xmlns:local=\"clr-namespace:Hello\">\n        <local:DoesNotExist Width=\"120\">\n            <Button />\n        </local:DoesNotExist>\n        <TextBlock Text=\"Hello, WPF on Mac\"")
            .Replace("VerticalAlignment=\"Center\" />", "VerticalAlignment=\"Center\" />\n    </StackPanel>");

        var state = host.Open("Hello", "MainWindow.xaml", text);

        var warning = Assert.Single(Diagnostics(state, "Warning"));
        Assert.Equal(6, warning["line"]!.GetValue<int>());
        Assert.Contains("local:DoesNotExist", warning["message"]!.GetValue<string>());
        Assert.False(state["render"]!["stale"]!.GetValue<bool>());
        var nodes = All(state["tree"]!).ToList();
        // the element after the placeholder keeps its original line
        Assert.Contains(nodes, n => n["type"]!.GetValue<string>() == "TextBlock" && n["line"]!.GetValue<int>() == 9);
        Assert.Contains(nodes, n => n["type"]!.GetValue<string>() == "Border" && n["width"]!.GetValue<double>() == 120);
    }

    [Fact]
    public void EventHandlersAreIgnored()
    {
        using var host = new HostProcess();
        var text = File.ReadAllText(Path.Combine(Repo.Root, "samples", "Mvvm", "MainWindow.xaml"))
            .Replace("<Button Content=\"Increment\"", "<Button Click=\"OnIncrement\" MouseEnter=\"OnEnter\" Content=\"Increment\"")
            .Replace("<StackPanel Margin=\"16\">", "<StackPanel Margin=\"16\" Button.Click=\"OnAnyClick\">");

        var state = host.Open("Mvvm", "MainWindow.xaml", text);

        Assert.Empty(Diagnostics(state, "Error"));
        Assert.Contains(All(state["tree"]!), n => n["type"]!.GetValue<string>() == "Button" && n["line"]!.GetValue<int>() == 13);
    }

    [Fact]
    public void MissingResourceIsAnErrorAtItsLine()
    {
        using var host = new HostProcess();
        var text = Hello.Replace("FontSize=\"24\"", "FontSize=\"24\" Foreground=\"{StaticResource NoSuchBrush}\"");
        var state = host.Open("Hello", "MainWindow.xaml", text);
        var error = Assert.Single(Diagnostics(state, "Error"));
        Assert.Equal(5, error["line"]!.GetValue<int>());
        Assert.Contains("NoSuchBrush", error["message"]!.GetValue<string>());
        Assert.Equal("pong", host.Call("ping").GetValue<string>());
    }

    [Fact]
    public void InvalidPropertyValueDoesNotKillTheHost()
    {
        using var host = new HostProcess();
        var state = host.Open("Hello", "MainWindow.xaml", Hello.Replace("FontSize=\"24\"", "FontSize=\"-3\""));
        Assert.Single(Diagnostics(state, "Error"));
        Assert.False(host.HasExited);
        Assert.Equal("pong", host.Call("ping").GetValue<string>());
    }

    [Fact]
    public void UserControlUsesItsDesignSize()
    {
        using var host = new HostProcess();
        var text = File.ReadAllText(Path.Combine(Repo.Root, "samples", "DataGridUserControl", "HeaderControl.xaml"))
            .Replace("x:Name=\"Root\">", "x:Name=\"Root\"\n             xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"\n             xmlns:d=\"http://schemas.microsoft.com/expression/blend/2008\"\n             mc:Ignorable=\"d\" d:DesignWidth=\"300\" d:DesignHeight=\"60\">");
        var render = host.Open("DataGridUserControl", "HeaderControl.xaml", text)["render"]!;
        Assert.Equal((300, 60), (render["width"]!.GetValue<int>(), render["height"]!.GetValue<int>()));
    }

    [Fact]
    public void RebuiltProjectAsksForARestart()
    {
        using var host = new HostProcess();
        host.Open("Hello", "MainWindow.xaml");
        var dll = Repo.BuildSample("Hello");
        File.SetLastWriteTimeUtc(dll, DateTime.UtcNow.AddSeconds(5));

        var state = host.Open("Hello", "MainWindow.xaml", method: "session/update", version: 2);

        Assert.True(state["restartRequired"]!.GetValue<bool>());
        Assert.True(state["render"]!["stale"]!.GetValue<bool>());
    }
}
