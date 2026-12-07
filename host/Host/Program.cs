using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Threading;

namespace Host;

/// <summary>
/// Designer host process. JSON-RPC 2.0 over stdin/stdout, one message per line; diagnostics and anything user code prints
/// go to stderr. Requests run one at a time on the WPF dispatcher thread.
/// </summary>
public static class Program
{
    public const int ProtocolVersion = 1;
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [STAThread]
    public static int Main(string[] args)
    {
        var stdout = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true, NewLine = "\n" };
        Console.SetOut(Console.Error); // user controls that print must not corrupt the protocol stream
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var session = new DesignSession();
        var designer = new Designer(session);
        var writeLock = new object();

        void Send(JsonObject message)
        {
            lock (writeLock) stdout.WriteLine(message.ToJsonString(Json));
        }

        var reader = new Thread(() =>
        {
            while (Console.In.ReadLine() is { } line)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                app.Dispatcher.InvokeAsync(async () => Send(await HandleAsync(line, session, designer, app)));
            }
            app.Dispatcher.InvokeAsync(() => app.Shutdown());
        }) { IsBackground = true, Name = "stdin" };
        reader.Start();
        app.Run();
        return 0;
    }

    private static async Task<JsonObject> HandleAsync(string line, DesignSession session, Designer designer, Application app)
    {
        JsonNode? id = null;
        try
        {
            var request = JsonNode.Parse(line)!.AsObject();
            id = request["id"]?.DeepClone();
            var p = request["params"];
            object? result = request["method"]?.GetValue<string>() switch
            {
                "initialize" => new HostHandshake(ProtocolVersion, "LibreWPF " + typeof(System.Windows.Media.ProGPU.ProGpuWpfCompositionTarget).Assembly.GetName().Version, Environment.ProcessId),
                "ping" => "pong",
                "session/open" => await Open(session, p),
                "session/update" => await session.UpdateAsync(p.Deserialize<DocumentSnapshot>(Json)!),
                "design/properties" => session.PropertiesOf(p!["id"]!.GetValue<string>()),
                "edit/set-attribute" => SetAttribute(p!),
                "design/toolbox" => designer.Toolbox(),
                "design/add-element" => designer.AddElement(S(p, "text"), D(p, "x"), D(p, "y"), S(p, "name")),
                "design/move" => designer.Move(S(p, "text"), Ids(p), D(p, "dx"), D(p, "dy")),
                "design/resize" => designer.Resize(S(p, "text"), S(p, "id"), D(p, "left"), D(p, "top"), D(p, "right"), D(p, "bottom")),
                "design/delete" => designer.Delete(S(p, "text"), Ids(p)),
                "design/copy" => designer.Copy(S(p, "text"), Ids(p)),
                "design/paste" => designer.Paste(S(p, "text"), S(p, "targetId"), S(p, "xaml")),
                "design/grid-split" => designer.GridSplit(S(p, "text"), S(p, "id"), Kind(p), D(p, "offset")),
                "design/grid-delete" => designer.GridDelete(S(p, "text"), S(p, "id"), Kind(p), p!["index"]!.GetValue<int>()),
                "design/default-event" => designer.DefaultEvent(S(p, "text"), S(p, "id"), S(p, "codeBehind")),
                "shutdown" => Shutdown(app),
                var m => throw new MethodNotFound(m),
            };
            return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = JsonSerializer.SerializeToNode(result, Json) };
        }
        catch (Exception e)
        {
            var code = e is MethodNotFound ? -32601 : e is JsonException ? -32700 : -32603;
            return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = e.Message } };
        }
    }

    private static string S(JsonNode? p, string k) => p![k]!.GetValue<string>();
    private static double D(JsonNode? p, string k) => p![k]!.GetValue<double>();
    private static string[] Ids(JsonNode? p) => [.. p!["ids"]!.AsArray().Select(i => i!.GetValue<string>())];
    private static XamlEdit.TrackKind Kind(JsonNode? p) => S(p, "kind") == "column" ? XamlEdit.TrackKind.Column : XamlEdit.TrackKind.Row;

    /// <summary>Minimal text edits for setting (value) or removing (null) an attribute of the element at line/column.</summary>
    private static object SetAttribute(JsonNode p)
    {
        var text = p["text"]!.GetValue<string>();
        var doc = XamlEdit.XamlDocument.Parse(text);
        var element = doc.FindElement(p["line"]!.GetValue<int>(), p["column"]!.GetValue<int>());
        var name = p["name"]!.GetValue<string>();
        if (name == "Name" && element.Attribute("x:Name") is not null) name = "x:Name";
        var value = p["value"]?.GetValue<string>();
        var edit = value is null ? XamlEdit.XamlEditor.RemoveAttribute(doc, element, name) : XamlEdit.XamlEditor.SetAttribute(doc, element, name, value);
        return new { edits = edit is { } e ? new[] { new TextEditDto(e.Offset, e.Length, e.Text) } : [] };
    }

    private static Task<SessionState> Open(DesignSession session, JsonNode? p)
    {
        session.Reset();
        return session.UpdateAsync(p.Deserialize<DocumentSnapshot>(Json)!);
    }

    private static string Shutdown(Application app)
    {
        app.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => app.Shutdown());
        return "bye";
    }

    private sealed class MethodNotFound(string? method) : Exception($"Method not found: {method}");
}
