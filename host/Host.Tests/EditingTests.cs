using System.Text.Json.Nodes;

namespace Host.Tests;

/// <summary>M5 host side: properties of a selected element and attribute edits computed by xaml-edit.</summary>
public sealed class EditingTests
{
    private static IEnumerable<JsonNode> All(JsonNode n) => [n, .. n["children"]!.AsArray().SelectMany(c => All(c!))];

    private static JsonNode Node(JsonNode state, string type) => All(state["tree"]!).First(n => n["type"]!.GetValue<string>() == type);

    private static Dictionary<string, JsonNode> Props(HostProcess host, JsonNode node) =>
        host.Call("design/properties", new { id = node["id"]!.GetValue<string>() }).AsArray().ToDictionary(p => p!["name"]!.GetValue<string>(), p => p!);

    [Fact]
    public void PropertiesShowXamlTextAndEffectiveValues()
    {
        using var host = new HostProcess();
        var props = Props(host, Node(host.Open("Layouts", "MainWindow.xaml"), "TextBox"));

        Assert.Equal("1", props["Grid.Column"]["xamlValue"]!.GetValue<string>());
        Assert.Equal("Ada Lovelace", props["Text"]["xamlValue"]!.GetValue<string>());
        Assert.Null(props["Width"]["xamlValue"]);
        Assert.Equal("Auto", props["Width"]["value"]!.GetValue<string>());
        Assert.Equal("Layout", props["Width"]["category"]!.GetValue<string>());
        Assert.Contains("Stretch", props["HorizontalAlignment"]["choices"]!.AsArray().Select(c => c!.GetValue<string>()));
        Assert.False(props.ContainsKey("DockPanel.Dock")); // the TextBox sits in a Grid
        Assert.False(props.ContainsKey("Fill"));
    }

    [Fact]
    public void BindingsAreShownAsText()
    {
        using var host = new HostProcess();
        var state = host.Open("Mvvm", "MainWindow.xaml");
        var greeting = All(state["tree"]!).Where(n => n["type"]!.GetValue<string>() == "TextBlock").First();
        var text = Props(host, greeting)["Text"];
        Assert.Equal("{Binding Greeting}", text["xamlValue"]!.GetValue<string>());
        Assert.Equal("Hello, World!", text["value"]!.GetValue<string>());
    }

    [Fact]
    public void TreeNodesCarryTheirSourceRange()
    {
        using var host = new HostProcess();
        var state = host.Open("Layouts", "MainWindow.xaml");
        var grid = Node(state, "Grid");
        Assert.Equal((14, 10), (grid["line"]!.GetValue<int>(), grid["column"]!.GetValue<int>()));
        Assert.Equal(26, grid["endLine"]!.GetValue<int>()); // </Grid>
        var box = Node(state, "TextBox");
        Assert.Equal(box["line"]!.GetValue<int>(), box["endLine"]!.GetValue<int>());
    }

    [Fact]
    public void SetAttributeChangesOnlyThatTagAndRendersTheResult()
    {
        using var host = new HostProcess();
        var text = File.ReadAllText(Path.Combine(Repo.Root, "samples", "Layouts", "MainWindow.xaml"));
        var box = Node(host.Open("Layouts", "MainWindow.xaml"), "TextBox");
        var (line, column) = (box["line"]!.GetValue<int>(), box["column"]!.GetValue<int>());

        var edits = host.Call("edit/set-attribute", new { text, line, column, name = "Width", value = "200" })["edits"]!.AsArray();
        var edit = Assert.Single(edits)!;
        var changed = text.Remove(edit["offset"]!.GetValue<int>(), edit["length"]!.GetValue<int>()).Insert(edit["offset"]!.GetValue<int>(), edit["text"]!.GetValue<string>());

        var before = text.Split('\n');
        var after = changed.Split('\n');
        Assert.Equal(before.Length, after.Length);
        Assert.Equal([line - 1], Enumerable.Range(0, before.Length).Where(i => before[i] != after[i]));
        Assert.Equal("            <TextBox Grid.Row=\"0\" Grid.Column=\"1\" Text=\"Ada Lovelace\" Width=\"200\" />", after[line - 1].TrimEnd('\r'));

        var state = host.Open("Layouts", "MainWindow.xaml", changed, "session/update", 2);
        Assert.Equal(200, Node(state, "TextBox")["width"]!.GetValue<double>());

        var removal = host.Call("edit/set-attribute", new { text = changed, line, column, name = "Width", value = (string?)null })["edits"]!.AsArray().Single()!;
        Assert.Equal(text, changed.Remove(removal["offset"]!.GetValue<int>(), removal["length"]!.GetValue<int>()));
    }
}
