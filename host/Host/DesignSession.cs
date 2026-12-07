using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xaml;
using System.Xml;
using WpfMac.Snap;

namespace Host;

/// <summary>One open document: loads its XAML with LibreWPF, renders it headlessly and reports the element tree.</summary>
public sealed class DesignSession
{
    private const double DefaultWidth = 800, DefaultHeight = 450;
    private readonly XamlSchemaContext _schema = System.Windows.Markup.XamlReader.GetWpfSchemaContext();
    private Assembly? _project;
    private string? _projectPath;
    private DateTime _projectStamp;
    private string? _appXaml;
    private long _generation;
    private RenderFrame? _lastGood;
    private ElementNode? _lastTree;
    private Dictionary<string, UIElement> _elements = [];
    private XamlEdit.XamlDocument? _lastSource;

    // what the designer operations work on: the last successfully rendered document
    internal XamlEdit.XamlDocument? Source => _lastSource;
    internal ElementNode? Tree => _lastTree;
    internal IReadOnlyDictionary<string, UIElement> Elements => _elements;
    internal Assembly? Project => _project;

    public void Reset()
    {
        _lastGood = null;
        _lastTree = null;
    }

    public async Task<SessionState> UpdateAsync(DocumentSnapshot snapshot)
    {
        var diagnostics = new List<Diagnostic>();
        if (snapshot.ProjectAssemblyPath is { } asmPath && !LoadProject(asmPath, diagnostics))
            return new SessionState(snapshot.Version, _generation, Stale(), _lastTree, [.. diagnostics], RestartRequired: true);

        var appXaml = snapshot.Files.FirstOrDefault(f => f.Kind == "AppXaml")?.Text;
        if (appXaml != _appXaml)
        {
            _appXaml = appXaml;
            ApplyAppResources(appXaml, diagnostics);
        }

        var primary = snapshot.Files.First(f => f.FileName == snapshot.PrimaryFileName);
        XamlPreprocessor.Result pre;
        try
        {
            pre = new XamlPreprocessor(_schema, _project?.GetName().Name).Process(primary.Text);
        }
        catch (XmlException e)
        {
            // positions are exact: the preprocessor reads the user's text unchanged
            diagnostics.Add(new Diagnostic("Error", Clean(e.Message), e.LineNumber, e.LinePosition));
            return new SessionState(snapshot.Version, _generation, Stale(), _lastTree, [.. diagnostics]);
        }
        diagnostics.AddRange(pre.Diagnostics);
        if (diagnostics.Any(d => d.Severity == "Error"))
            return new SessionState(snapshot.Version, _generation, Stale(), _lastTree, [.. diagnostics]);

        object root;
        try
        {
            root = Load(pre.Text, BaseUri(snapshot.PrimaryFileName));
        }
        catch (Exception e)
        {
            diagnostics.Add(ToDiagnostic(e, pre));
            return new SessionState(snapshot.Version, _generation, Stale(), _lastTree, [.. diagnostics]);
        }

        if (root is not FrameworkElement element)
        {
            diagnostics.Add(new Diagnostic("Info", $"Nothing to show: the root is a {root.GetType().Name}, not a visual element."));
            return new SessionState(snapshot.Version, ++_generation, null, null, [.. diagnostics]);
        }

        try
        {
            var sw = Stopwatch.StartNew();
            var surface = Layout(element, snapshot, pre, out var width, out var height);
            // let bindings and other dispatcher work settle before taking the frame
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            surface.UpdateLayout();
            var rgba = Renderer.RenderRgba(surface, (uint)width, (uint)height);
            using var png = new MemoryStream();
            Png.Write(png, rgba, width, height);
            _lastGood = new RenderFrame(width, height, "png", Convert.ToBase64String(png.ToArray()), Math.Round(sw.Elapsed.TotalMilliseconds, 1), false);
            var source = TryParse(primary.Text);
            var byNode = new Dictionary<ElementNode, UIElement>(ReferenceEqualityComparer.Instance);
            _lastTree = BuildTree(element, surface, pre, byNode, source, out var elements);
            _elements = elements;
            _lastSource = source;
            return new SessionState(snapshot.Version, ++_generation, _lastGood, _lastTree, [.. diagnostics]);
        }
        catch (Exception e)
        {
            diagnostics.Add(new Diagnostic("Error", "Rendering failed: " + Innermost(e).Message));
            return new SessionState(snapshot.Version, _generation, Stale(), _lastTree, [.. diagnostics]);
        }
    }

    private RenderFrame? Stale() => _lastGood is null ? null : _lastGood with { Stale = true };

    private bool LoadProject(string path, List<Diagnostic> diagnostics)
    {
        path = Path.GetFullPath(path);
        if (!File.Exists(path))
        {
            diagnostics.Add(new Diagnostic("Warning", $"Project output not found ({path}); build the project to see its own controls."));
            return true;
        }
        var stamp = File.GetLastWriteTimeUtc(path);
        if (_project is not null)
        {
            if (path == _projectPath && stamp == _projectStamp) return true;
            // a loaded assembly cannot be unloaded from WPF's caches: the client starts a fresh host
            diagnostics.Add(new Diagnostic("Info", "The project was rebuilt; the designer host restarts to load it."));
            return false;
        }
        var dir = Path.GetDirectoryName(path)!;
        AssemblyLoadContext.Default.Resolving += (ctx, name) =>
            File.Exists(Path.Combine(dir, name.Name + ".dll")) ? ctx.LoadFromAssemblyPath(Path.Combine(dir, name.Name + ".dll")) : null;
        _project = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
        _projectPath = path;
        _projectStamp = stamp;
        return true;
    }

    private Uri? BaseUri(string fileName) =>
        _project is null ? null : new Uri($"pack://application:,,,/{_project.GetName().Name};component/{fileName.Replace('\\', '/')}");

    private object Load(string xaml, Uri? baseUri)
    {
        var settings = new XamlXmlReaderSettings { LocalAssembly = _project, ProvideLineInfo = true, BaseUri = baseUri };
        using var xml = XmlReader.Create(new StringReader(xaml));
        using var reader = new XamlXmlReader(xml, _schema, settings);
        return System.Windows.Markup.XamlReader.Load(reader);
    }

    /// <summary>App.xaml's Application.Resources become Application.Current.Resources, as at runtime.</summary>
    private void ApplyAppResources(string? appXaml, List<Diagnostic> diagnostics)
    {
        var app = Application.Current!;
        app.Resources = new ResourceDictionary();
        if (appXaml is null) return;
        try
        {
            var doc = new XmlDocument { PreserveWhitespace = true };
            doc.LoadXml(appXaml);
            var root = doc.DocumentElement!;
            var resources = root.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.LocalName == root.LocalName + ".Resources");
            if (resources is null) return;
            var xmlns = string.Concat(root.Attributes.Cast<XmlAttribute>().Where(a => a.Prefix == "xmlns" || a.Name == "xmlns")
                .Select(a => $" {a.Name}=\"{System.Security.SecurityElement.Escape(a.Value)}\""));
            var children = resources.ChildNodes.OfType<XmlElement>().ToList();
            var body = children is [{ LocalName: "ResourceDictionary" } only]
                ? $"<ResourceDictionary.MergedDictionaries>{only.OuterXml}</ResourceDictionary.MergedDictionaries>"
                : resources.InnerXml;
            app.Resources = (ResourceDictionary)Load($"<ResourceDictionary{xmlns}>{body}</ResourceDictionary>", BaseUri("App.xaml"));
        }
        catch (Exception e)
        {
            diagnostics.Add(new Diagnostic("Warning", "App.xaml resources could not be loaded: " + Innermost(e).Message));
        }
    }

    /// <summary>
    /// Lays out the root at design size. A Window is never shown (no native window): its template root, the client area,
    /// is measured and rendered instead.
    /// </summary>
    private static UIElement Layout(FrameworkElement root, DocumentSnapshot snapshot, XamlPreprocessor.Result pre, out int width, out int height)
    {
        UIElement surface = root;
        if (root is Window window)
        {
            window.ApplyTemplate();
            surface = (UIElement)VisualTreeHelper.GetChild(window, 0);
        }
        double w = snapshot.DesignWidth ?? Explicit(root.Width) ?? pre.DesignWidth ?? double.NaN;
        double h = snapshot.DesignHeight ?? Explicit(root.Height) ?? pre.DesignHeight ?? double.NaN;
        if (double.IsNaN(w) || double.IsNaN(h))
        {
            // size to content, like a UserControl without design size in Visual Studio
            surface.Measure(new Size(double.IsNaN(w) ? double.PositiveInfinity : w, double.IsNaN(h) ? double.PositiveInfinity : h));
            if (double.IsNaN(w)) w = surface.DesiredSize.Width > 0 ? surface.DesiredSize.Width : DefaultWidth;
            if (double.IsNaN(h)) h = surface.DesiredSize.Height > 0 ? surface.DesiredSize.Height : DefaultHeight;
        }
        width = Math.Max(1, (int)Math.Ceiling(w));
        height = Math.Max(1, (int)Math.Ceiling(h));
        surface.Measure(new Size(width, height));
        surface.Arrange(new Rect(0, 0, width, height));
        surface.UpdateLayout();
        return surface;
    }

    private static double? Explicit(double v) => double.IsNaN(v) ? null : v;

    /// <summary>Properties of an element of the last rendered tree, with their XAML text from the last source.</summary>
    public List<PropertyItem> PropertiesOf(string id)
    {
        if (!_elements.TryGetValue(id, out var element)) throw new ArgumentException($"No element '{id}' in the current tree.");
        var node = Find(_lastTree!, id)!;
        XamlEdit.XamlElement? source = null;
        try { source = _lastSource?.FindElement(node.Line, node.Column); } catch (XamlEdit.XamlEditException) { }
        return Properties.For(element, source);
    }

    private static ElementNode? Find(ElementNode n, string id) => n.Id == id ? n : n.Children.Select(c => Find(c, id)).FirstOrDefault(x => x is not null);

    private static XamlEdit.XamlDocument? TryParse(string text)
    {
        try { return XamlEdit.XamlDocument.Parse(text); } catch (XamlEdit.XamlEditException) { return null; }
    }

    /// <summary>The root node (for a Window: the window itself, covering the client area) and the tagged elements below it.</summary>
    private ElementNode BuildTree(FrameworkElement root, UIElement surface, XamlPreprocessor.Result pre,
        Dictionary<ElementNode, UIElement> byNode, XamlEdit.XamlDocument? source, out Dictionary<string, UIElement> elements)
    {
        _byNode = byNode;
        var children = Collect(surface, surface, pre, "0");
        var node = Node(root, surface, pre, "0", children)
                   ?? new ElementNode("0", null, root.GetType().Name, 1, 1, 0, 0, R(surface.RenderSize.Width), R(surface.RenderSize.Height), children);
        byNode.TryAdd(node, root);
        var map = new Dictionary<string, UIElement>();
        var result = Renumber(node, "0", byNode, map, source);
        elements = map;
        _byNode = null;
        return result;
    }

    /// <summary>Id = child-index path from the root ("0,2,1"), as in DDP; stable within one generation. Adds end positions.</summary>
    private static ElementNode Renumber(ElementNode n, string id, Dictionary<ElementNode, UIElement> byNode, Dictionary<string, UIElement> map, XamlEdit.XamlDocument? source)
    {
        if (byNode.TryGetValue(n, out var e)) map[id] = e;
        var (endLine, endColumn) = (0, 0);
        if (source is not null)
        {
            try { (endLine, endColumn) = source.Position(source.FindElement(n.Line, n.Column).End); } catch (XamlEdit.XamlEditException) { }
        }
        return n with { Id = id, EndLine = endLine, EndColumn = endColumn, Children = [.. n.Children.Select((c, i) => Renumber(c, $"{id},{i}", byNode, map, source))] };
    }

    [ThreadStatic] private static Dictionary<ElementNode, UIElement>? _byNode;

    /// <summary>Tagged elements below <paramref name="visual"/>; untagged visuals (template parts) are passed through.</summary>
    private static ElementNode[] Collect(DependencyObject visual, UIElement surface, XamlPreprocessor.Result pre, string path)
    {
        var result = new List<ElementNode>();
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(visual); i++)
        {
            var child = VisualTreeHelper.GetChild(visual, i);
            var childPath = $"{path},{result.Count}";
            var grandChildren = Collect(child, surface, pre, childPath);
            var node = child is UIElement ui ? Node(ui, surface, pre, childPath, grandChildren) : null;
            if (node is not null) result.Add(node);
            else result.AddRange(grandChildren);
        }
        return [.. result];
    }

    private static ElementNode? Node(UIElement e, UIElement surface, XamlPreprocessor.Result pre, string id, ElementNode[] children)
    {
        if (!pre.Uids.TryGetValue(e.Uid, out var pos)) return null;
        var bounds = e == surface || e is Window || !surface.IsAncestorOf(e)
            ? new Rect(surface.RenderSize)
            : e.TransformToAncestor(surface).TransformBounds(new Rect(e.RenderSize));
        var node = new ElementNode(id, (e as FrameworkElement)?.Name is { Length: > 0 } n ? n : null, e.GetType().Name, pos.Line, pos.Column,
            R(bounds.X), R(bounds.Y), R(bounds.Width), R(bounds.Height), children);
        _byNode?.TryAdd(node, e);
        return node;
    }

    private static double R(double v) => Math.Round(v, 2);

    private static Diagnostic ToDiagnostic(Exception e, XamlPreprocessor.Result pre)
    {
        var (line, col) = e switch
        {
            XamlException x => (x.LineNumber, x.LinePosition),
            System.Windows.Markup.XamlParseException x => (x.LineNumber, x.LinePosition),
            XmlException x => (x.LineNumber, x.LinePosition),
            _ => (0, 0),
        };
        var message = new StringBuilder(Clean(e.Message));
        for (var inner = e.InnerException; inner is not null; inner = inner.InnerException)
            if (!message.ToString().Contains(Clean(inner.Message))) message.Append(" → ").Append(Clean(inner.Message));
        return new Diagnostic("Error", message.ToString(), line, line > 0 ? pre.OriginalColumn(line, col) : 0);
    }

    // parser messages repeat the (processed) position; the diagnostic carries the original one
    private static string Clean(string m) => System.Text.RegularExpressions.Regex.Replace(m, @"\s*(Line number|Zeile|Line) '?\d+'?.*$", "").Trim();

    private static Exception Innermost(Exception e) => e.InnerException is null ? e : Innermost(e.InnerException);
}
