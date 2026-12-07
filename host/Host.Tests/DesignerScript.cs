using System.Text.Json.Nodes;

namespace Host.Tests;

/// <summary>
/// Drives the designer like the plugin does: render, run a gesture against the rendered text, apply the returned edits,
/// render again. Elements are addressed by type (and index) in the fresh tree after every step.
/// </summary>
internal sealed class DesignerScript : IDisposable
{
    private readonly HostProcess _host = new();
    private readonly string _sample;
    private long _version;

    public string Text { get; private set; }
    public JsonNode Tree { get; private set; } = null!;
    public (int Line, int Column) LastSelection { get; private set; }

    public DesignerScript(string sample, string text)
    {
        _sample = sample;
        Text = text;
        Render();
    }

    private void Render()
    {
        var state = _host.Open(_sample, "MainWindow.xaml", Text, ++_version == 1 ? "session/open" : "session/update", _version);
        var errors = state["diagnostics"]!.AsArray().Where(d => d!["severity"]!.GetValue<string>() == "Error").ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors) + "\n" + Text);
        Tree = state["tree"]!;
    }

    public static IEnumerable<JsonNode> All(JsonNode n) => [n, .. n["children"]!.AsArray().SelectMany(c => All(c!))];

    public JsonNode Node(string type, int index = 0) => All(Tree).Where(n => n["type"]!.GetValue<string>() == type).ElementAt(index);
    public string Id(string type, int index = 0) => Node(type, index)["id"]!.GetValue<string>();

    /// <summary>Runs a design/* gesture on the current text and renders the result.</summary>
    public JsonNode Do(string method, object args)
    {
        var p = System.Text.Json.JsonSerializer.SerializeToNode(args, System.Text.Json.JsonSerializerOptions.Web)!.AsObject();
        p["text"] = Text;
        var result = _host.Call(method, p);
        Text = Apply(Text, result["edits"]!.AsArray());
        LastSelection = (result["selectLine"]?.GetValue<int>() ?? 0, result["selectColumn"]?.GetValue<int>() ?? 0);
        Render();
        return result;
    }

    /// <summary>Applies edits the plugin would apply itself (e.g. from design/default-event) and renders.</summary>
    public void Edit(JsonArray edits)
    {
        Text = Apply(Text, edits);
        Render();
    }

    public string Copy(params string[] ids) => _host.Call("design/copy", new { text = Text, ids }).GetValue<string>();

    public JsonNode Call(string method, object args) => _host.Call(method, args);

    public static string Apply(string text, JsonArray edits) =>
        edits.Select(e => e!).OrderByDescending(e => e["offset"]!.GetValue<int>())
            .Aggregate(text, (t, e) => t.Remove(e["offset"]!.GetValue<int>(), e["length"]!.GetValue<int>()).Insert(e["offset"]!.GetValue<int>(), e["text"]!.GetValue<string>()));

    public void Dispose() => _host.Dispose();
}
