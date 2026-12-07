namespace Host;

// Wire contract between the plugin and this host: JSON-RPC 2.0, one message per line, camelCase JSON.
// Shapes and method names follow OpenDevelop's Designer Out-of-Process Protocol (DDP, doc/technotes/designer-common.md)
// so the two stay easy to bridge. Methods: initialize, session/open, session/update, ping, shutdown.

public sealed record DocumentFile(string FileName, string Kind, string Text); // Kind: "Source" | "AppXaml"

public sealed record DocumentSnapshot(
    long Version,
    string PrimaryFileName,
    DocumentFile[] Files,
    string? ProjectAssemblyPath = null,
    double? DesignWidth = null,
    double? DesignHeight = null);

public sealed record RenderFrame(int Width, int Height, string Format, string Data, double RenderMs, bool Stale);

/// <summary>Line/Column: the element name in the source (1-based); EndLine/EndColumn: just after the element.</summary>
public sealed record ElementNode(
    string Id, string? Name, string Type, int Line, int Column,
    double X, double Y, double Width, double Height, ElementNode[] Children, int EndLine = 0, int EndColumn = 0);

/// <summary>A property for the Properties panel. XamlValue: the attribute as written (bindings stay text), null if not set.</summary>
public sealed record PropertyItem(string Name, string Category, string? XamlValue, string? Value, string Kind, string[]? Choices);

public sealed record TextEditDto(int Offset, int Length, string Text);

public sealed record Diagnostic(string Severity, string Message, int Line = 0, int Column = 0); // Error | Warning | Info

public sealed record SessionState(
    long Version, long Generation, RenderFrame? Render, ElementNode? Tree, Diagnostic[] Diagnostics, bool RestartRequired = false);

public sealed record HostHandshake(int ProtocolVersion, string Runtime, int ProcessId);
