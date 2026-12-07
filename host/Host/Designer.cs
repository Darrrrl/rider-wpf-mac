using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using XamlEdit;

namespace Host;

public sealed record ToolboxItem(string Name, string Category, string Xaml, string? ClrNamespace);

public sealed record DesignEdit(TextEditDto[] Edits, int SelectLine = 0, int SelectColumn = 0);

/// <summary>
/// Designer gestures (drop, move, resize, delete, paste, grid tracks, default event) turned into XAML text edits, using the
/// live layout of the last render. Every operation returns one minimal edit against the rendered text.
/// </summary>
public sealed class Designer(DesignSession session)
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // Visual Studio's toolbox defaults
    private static readonly ToolboxItem[] Standard =
    [
        new("Button", "Common", "<Button Content=\"Button\"/>", null),
        new("TextBlock", "Common", "<TextBlock Text=\"TextBlock\"/>", null),
        new("TextBox", "Common", "<TextBox Text=\"TextBox\" Width=\"120\"/>", null),
        new("Label", "Common", "<Label Content=\"Label\"/>", null),
        new("CheckBox", "Common", "<CheckBox Content=\"CheckBox\"/>", null),
        new("RadioButton", "Common", "<RadioButton Content=\"RadioButton\"/>", null),
        new("ComboBox", "Common", "<ComboBox Width=\"120\"/>", null),
        new("ListBox", "Common", "<ListBox Width=\"120\" Height=\"100\"/>", null),
        new("Slider", "Common", "<Slider Width=\"120\"/>", null),
        new("ProgressBar", "Common", "<ProgressBar Width=\"100\" Height=\"10\"/>", null),
        new("Image", "Common", "<Image Width=\"100\" Height=\"100\"/>", null),
        new("DataGrid", "Common", "<DataGrid Width=\"200\" Height=\"100\"/>", null),
        new("TabControl", "Common", "<TabControl Width=\"200\" Height=\"100\"/>", null),
        new("Rectangle", "Shapes", "<Rectangle Fill=\"#FFF4F4F5\" Stroke=\"Black\" Width=\"100\" Height=\"100\"/>", null),
        new("Ellipse", "Shapes", "<Ellipse Fill=\"#FFF4F4F5\" Stroke=\"Black\" Width=\"100\" Height=\"100\"/>", null),
        new("Border", "Containers", "<Border BorderBrush=\"Black\" BorderThickness=\"1\" Width=\"100\" Height=\"100\"/>", null),
        new("Grid", "Containers", "<Grid Width=\"100\" Height=\"100\"/>", null),
        new("StackPanel", "Containers", "<StackPanel Width=\"100\" Height=\"100\"/>", null),
        new("Canvas", "Containers", "<Canvas Width=\"100\" Height=\"100\"/>", null),
        new("DockPanel", "Containers", "<DockPanel Width=\"100\" Height=\"100\"/>", null),
        new("WrapPanel", "Containers", "<WrapPanel Width=\"100\" Height=\"100\"/>", null),
    ];

    /// <summary>Standard controls plus the project's own public UIElements with a public parameterless constructor.</summary>
    public List<ToolboxItem> Toolbox()
    {
        var items = Standard.ToList();
        if (session.Project is { } asm)
        {
            Type[] types;
            try { types = asm.GetExportedTypes(); } catch (ReflectionTypeLoadException e) { types = [.. e.Types.Where(t => t is not null)!]; }
            items.AddRange(types
                .Where(t => typeof(UIElement).IsAssignableFrom(t) && !t.IsAbstract && !typeof(Window).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) is not null)
                .OrderBy(t => t.Name)
                .Select(t => new ToolboxItem(t.Name, "Project", $"<local:{t.Name}/>", t.Namespace)));
        }
        return items;
    }

    // ---------------------------------------------------------------- drop

    public DesignEdit AddElement(string text, double x, double y, string name)
    {
        var (doc, tree) = Current(text);
        var item = Toolbox().FirstOrDefault(i => i.Name == name) ?? throw new ArgumentException($"Unknown toolbox item '{name}'.");
        var (node, live) = Chain(tree, x, y).FirstOrDefault(c => Accepts(c.Element)) ;
        if (node is null) throw new InvalidOperationException("Nothing here can contain a new element.");

        var xaml = item.Xaml;
        if (item.ClrNamespace is { } ns)
        {
            var prefix = PrefixFor(doc, ns, out var declaration);
            xaml = xaml.Replace("<local:", $"<{prefix}:");
            if (declaration is not null)
            {
                text = XamlEditor.Apply(text, XamlEditor.SetAttribute(doc, doc.Root, declaration.Value.Name, declaration.Value.Value));
                doc = XamlDocument.Parse(text);
            }
        }
        var parent = doc.Root.DescendantsAndSelf().First(e => e.Line == node.Line && e.Column == node.Column);
        var (index, placement) = Placement(live, node, x, y);
        var element = placement.Aggregate(xaml, (s, a) => s.Replace("/>", $" {a.Name}=\"{a.Value}\"/>"));
        var after = Structure.InsertChild(doc, parent, index, element);
        return Result(session.Source!.Text, after, Structure.PathOf(parent), index);
    }

    private static bool Accepts(UIElement e) => e switch
    {
        Panel => true,
        ContentControl c => c.Content is null,
        Decorator d => d.Child is null,
        _ => false,
    };

    /// <summary>Where a dropped element goes in its container, and the attributes that put it at the drop point.</summary>
    private (int Index, List<(string Name, string Value)> Attributes) Placement(UIElement container, ElementNode node, double x, double y)
    {
        var px = x - node.X;
        var py = y - node.Y;
        var count = node.Children.Length;
        switch (container)
        {
            case Grid grid:
                var (col, colStart) = Track(Sizes(grid, TrackKind.Column), px);
                var (row, rowStart) = Track(Sizes(grid, TrackKind.Row), py);
                var attrs = new List<(string, string)>();
                if (col > 0) attrs.Add(("Grid.Column", I(col)));
                if (row > 0) attrs.Add(("Grid.Row", I(row)));
                attrs.Add(("HorizontalAlignment", "Left"));
                attrs.Add(("Margin", $"{N(px - colStart)},{N(py - rowStart)},0,0"));
                attrs.Add(("VerticalAlignment", "Top"));
                return (count, attrs);
            case Canvas:
                return (count, [("Canvas.Left", N(px)), ("Canvas.Top", N(py))]);
            case StackPanel stack:
                return (InsertIndex(node, stack.Orientation, x, y), []);
            case DockPanel dock:
                return (dock.LastChildFill && count > 0 ? count - 1 : count, []);
            default:
                return (count, []);
        }
    }

    private static int InsertIndex(ElementNode parent, Orientation o, double x, double y, string? exceptId = null) =>
        parent.Children.Where(c => c.Id != exceptId).Count(c => o == Orientation.Vertical ? c.Y + c.Height / 2 < y : c.X + c.Width / 2 < x);

    // ---------------------------------------------------------------- move / resize

    public DesignEdit Move(string text, string[] ids, double dx, double dy)
    {
        var (doc, tree) = Current(text);
        if (ids.Length == 1 && Parent(tree, ids[0]) is { } p && session.Elements[p.Id] is StackPanel stack)
        {
            // in a StackPanel a move is a reorder
            var node = Find(tree, ids[0]);
            var index = InsertIndex(p, stack.Orientation, node.X + node.Width / 2 + dx, node.Y + node.Height / 2 + dy, node.Id);
            var source = Source(doc, node);
            var after = Structure.Move(doc, source, Source(doc, p), index);
            return Result(doc.Text, after, Structure.PathOf(Source(doc, p)), index);
        }
        return Bounds(doc, tree, ids, n => new Rect(n.X + dx, n.Y + dy, n.Width, n.Height), resized: false);
    }

    public DesignEdit Resize(string text, string id, double left, double top, double right, double bottom)
    {
        var (doc, tree) = Current(text);
        return Bounds(doc, tree, [id], n => new Rect(n.X + left, n.Y + top, Math.Max(1, n.Width - left + right), Math.Max(1, n.Height - top + bottom)), resized: true);
    }

    /// <summary>Writes the attributes that put each element at its new rectangle, following its parent panel's rules.</summary>
    private DesignEdit Bounds(XamlDocument doc, ElementNode tree, string[] ids, Func<ElementNode, Rect> target, bool resized)
    {
        var text = doc.Text;
        // later elements first, so earlier positions stay valid
        foreach (var node in ids.Select(i => Find(tree, i)).OrderByDescending(n => (n.Line, n.Column)))
        {
            var d = XamlDocument.Parse(text);
            var e = d.FindElement(node.Line, node.Column);
            var r = target(node);
            var parent = Parent(tree, node.Id);
            var live = session.Elements[node.Id] as FrameworkElement;
            var set = new List<(string, string?)>();
            if (parent is null)
            {
                if (resized) set.AddRange([("Width", N(r.Width)), ("Height", N(r.Height))]);
            }
            else if (session.Elements[parent.Id] is Grid grid)
            {
                var (col, colStart) = Track(Sizes(grid, TrackKind.Column), r.X - parent.X);
                var (row, rowStart) = Track(Sizes(grid, TrackKind.Row), r.Y - parent.Y);
                set.Add(("Grid.Column", col == 0 ? null : I(col)));
                set.Add(("Grid.Row", row == 0 ? null : I(row)));
                set.Add(("HorizontalAlignment", "Left"));
                set.Add(("VerticalAlignment", "Top"));
                set.Add(("Margin", $"{N(r.X - parent.X - colStart)},{N(r.Y - parent.Y - rowStart)},0,0"));
                // a stretched element would lose its size when aligned Left/Top
                if (resized || live?.HorizontalAlignment == HorizontalAlignment.Stretch && e.Attribute("Width") is null) set.Add(("Width", N(r.Width)));
                if (resized || live?.VerticalAlignment == VerticalAlignment.Stretch && e.Attribute("Height") is null) set.Add(("Height", N(r.Height)));
            }
            else if (session.Elements[parent.Id] is Canvas)
            {
                set.Add(("Canvas.Left", N(r.X - parent.X)));
                set.Add(("Canvas.Top", N(r.Y - parent.Y)));
                if (resized) set.AddRange([("Width", N(r.Width)), ("Height", N(r.Height))]);
            }
            else
            {
                var m = live?.Margin ?? default;
                var ml = m.Left + r.X - node.X;
                var mt = m.Top + r.Y - node.Y;
                if (ml != m.Left || mt != m.Top) set.Add(("Margin", $"{N(ml)},{N(mt)},{N(m.Right)},{N(m.Bottom)}"));
                if (resized) set.AddRange([("Width", N(r.Width)), ("Height", N(r.Height))]);
            }
            text = SetAll(text, d, e, set);
        }
        return Result(doc.Text, text);
    }

    // ---------------------------------------------------------------- delete / copy / paste

    public DesignEdit Delete(string text, string[] ids)
    {
        var (doc, tree) = Current(text);
        var nodes = ids.Select(i => Find(tree, i)).ToList();
        // a selected element inside another selected one goes with its parent
        nodes = nodes.Where(n => !nodes.Any(o => o != n && n.Id.StartsWith(o.Id + ","))).OrderByDescending(n => (n.Line, n.Column)).ToList();
        if (nodes.Any(n => n.Id == "0")) throw new InvalidOperationException("The root element cannot be deleted.");
        foreach (var n in nodes)
        {
            var d = XamlDocument.Parse(text);
            text = Structure.Remove(d, d.FindElement(n.Line, n.Column));
        }
        return Result(doc.Text, text);
    }

    public string Copy(string text, string[] ids)
    {
        var (doc, tree) = Current(text);
        return string.Join("\n", ids.Select(i => Find(tree, i)).OrderBy(n => (n.Line, n.Column)).Select(n => Structure.ElementText(doc, Source(doc, n))));
    }

    /// <summary>Pastes into the target if it can hold children, otherwise after it in its parent.</summary>
    public DesignEdit Paste(string text, string targetId, string xaml)
    {
        var (doc, tree) = Current(text);
        var target = Find(tree, targetId);
        var (container, index) = Accepts(session.Elements[target.Id]) || Parent(tree, target.Id) is null
            ? (target, int.MaxValue)
            : (Parent(tree, target.Id)!, Array.IndexOf(Parent(tree, target.Id)!.Children, target) + 1);
        var parentPath = Structure.PathOf(Source(doc, container));
        // split several pasted elements: wrap them so the scanner sees one root
        var wrapper = XamlDocument.Parse("<_>" + xaml + "</_>");
        var parts = wrapper.Root.Children.Select(c => Structure.ElementText(wrapper, c)).ToList();
        foreach (var part in parts)
        {
            var d = XamlDocument.Parse(text);
            var parent = Structure.At(d, parentPath);
            var i = Math.Min(index, Structure.ContentChildren(parent).Count);
            text = Structure.InsertChild(d, parent, i, part);
            index = i + 1;
        }
        return Result(doc.Text, text, parentPath, index - 1);
    }

    // ---------------------------------------------------------------- grid rows / columns

    /// <summary>Splits the row (or column) under <paramref name="offset"/> (pixels from the grid's top or left) in two.</summary>
    public DesignEdit GridSplit(string text, string gridId, TrackKind kind, double offset)
    {
        var (doc, tree) = Current(text);
        var gridNode = Find(tree, gridId);
        var grid = session.Elements[gridId] as Grid ?? throw new ArgumentException("Not a Grid.");
        var sizes = Sizes(grid, kind);
        var (k, start) = Track(sizes, offset);
        var a = offset - start;
        var b = sizes[k] - a;
        if (a < 2 || b < 2) throw new InvalidOperationException("Too close to an existing grid line.");

        var source = Source(doc, gridNode);
        var path = Structure.PathOf(source);
        var defs = GridTracks.Definitions(source, kind);
        // children of the grid, read before the text changes: (content index, track, span, start offset, end offset)
        var children = Children(doc, gridNode, kind);

        string after;
        if (defs.Count == 0)
            after = GridTracks.CreateBlock(doc, source, kind, [N(a) + "*", N(b) + "*"]);
        else
        {
            var def = (kind == TrackKind.Row ? (DefinitionBase)grid.RowDefinitions[k] : grid.ColumnDefinitions[k]);
            var length = kind == TrackKind.Row ? ((RowDefinition)def).Height : ((ColumnDefinition)def).Width;
            var (first, second) = length.IsStar
                ? (Star(length.Value * a / sizes[k]), Star(length.Value * b / sizes[k]))
                : (N(a), N(b));
            after = GridTracks.SetSize(doc, source, kind, k, first);
            var d = XamlDocument.Parse(after);
            after = GridTracks.InsertDefinition(d, Structure.At(d, path), kind, k + 1, second);
        }
        foreach (var c in children.OrderByDescending(c => c.Index))
        {
            var newIndex = c.Track > k || c.Track == k && c.Start >= offset ? c.Track + 1 : c.Track;
            var newSpan = c.Track <= k && c.Track + c.Span - 1 >= k && !(c.Track == k && c.Start >= offset) && c.End > offset ? c.Span + 1 : c.Span;
            var d = XamlDocument.Parse(after);
            var e = Structure.ContentChildren(Structure.At(d, path))[c.Index];
            var set = new List<(string, string?)>
            {
                (GridTracks.IndexAttribute(kind), newIndex == 0 ? null : I(newIndex)),
                (GridTracks.SpanAttribute(kind), newSpan == 1 ? null : I(newSpan)),
            };
            // an element moved into the new track keeps its place on screen
            if (newIndex != c.Track && c.Live is { } fe && Aligned(fe, kind))
            {
                var m = fe.Margin;
                set.Add(("Margin", kind == TrackKind.Row ? $"{N(m.Left)},{N(m.Top - a)},{N(m.Right)},{N(m.Bottom)}" : $"{N(m.Left - a)},{N(m.Top)},{N(m.Right)},{N(m.Bottom)}"));
            }
            after = SetAll(after, d, e, set, onlyChanges: true);
        }
        return Result(doc.Text, after);
    }

    public DesignEdit GridDelete(string text, string gridId, TrackKind kind, int k)
    {
        var (doc, tree) = Current(text);
        var gridNode = Find(tree, gridId);
        var source = Source(doc, gridNode);
        var path = Structure.PathOf(source);
        if (k < 0 || k >= GridTracks.Definitions(source, kind).Count) throw new ArgumentException($"No {kind} {k}.");
        var children = Children(doc, gridNode, kind);
        var after = GridTracks.RemoveDefinition(doc, source, kind, k);
        foreach (var c in children.OrderByDescending(c => c.Index))
        {
            var newIndex = c.Track > k ? c.Track - 1 : c.Track == k ? Math.Max(0, k - 1) : c.Track;
            var newSpan = c.Track <= k && c.Track + c.Span - 1 >= k && c.Span > 1 ? c.Span - 1 : c.Span;
            var d = XamlDocument.Parse(after);
            var e = Structure.ContentChildren(Structure.At(d, path))[c.Index];
            after = SetAll(after, d, e, [(GridTracks.IndexAttribute(kind), newIndex == 0 ? null : I(newIndex)), (GridTracks.SpanAttribute(kind), newSpan == 1 ? null : I(newSpan))], onlyChanges: true);
        }
        return Result(doc.Text, after);
    }

    private sealed record GridChild(int Index, int Track, int Span, double Start, double End, FrameworkElement? Live);

    private List<GridChild> Children(XamlDocument doc, ElementNode gridNode, TrackKind kind)
    {
        var source = Source(doc, gridNode);
        return Structure.ContentChildren(source).Select((c, i) =>
        {
            var node = gridNode.Children.FirstOrDefault(n => n.Line == c.Line && n.Column == c.Column);
            var (start, end) = node is null ? (0.0, 0.0) : kind == TrackKind.Row ? (node.Y - gridNode.Y, node.Y - gridNode.Y + node.Height) : (node.X - gridNode.X, node.X - gridNode.X + node.Width);
            return new GridChild(i, GridTracks.IndexOf(c, kind), GridTracks.SpanOf(c, kind), start, end, node is null ? null : session.Elements[node.Id] as FrameworkElement);
        }).ToList();
    }

    private static bool Aligned(FrameworkElement fe, TrackKind kind) =>
        kind == TrackKind.Row ? fe.VerticalAlignment == VerticalAlignment.Top : fe.HorizontalAlignment == HorizontalAlignment.Left;

    // ---------------------------------------------------------------- default event

    // what Visual Studio's designer hooks on double-click; most WPF types carry no [DefaultEvent]
    private static readonly (Type Type, string Event)[] DefaultEvents =
    [
        (typeof(System.Windows.Controls.Primitives.ToggleButton), "Checked"),
        (typeof(System.Windows.Controls.Primitives.ButtonBase), "Click"),
        (typeof(MenuItem), "Click"),
        (typeof(System.Windows.Controls.Primitives.TextBoxBase), "TextChanged"),
        (typeof(PasswordBox), "PasswordChanged"),
        (typeof(System.Windows.Controls.Primitives.Selector), "SelectionChanged"),
        (typeof(System.Windows.Controls.Primitives.RangeBase), "ValueChanged"),
        (typeof(DatePicker), "SelectedDateChanged"),
        (typeof(Image), "ImageFailed"),
    ];

    public sealed record EventResult(TextEditDto[] Edits, TextEditDto? CodeBehindEdit, int CaretOffset, string Handler);

    /// <summary>Hooks the element's default event (Click, TextChanged, SelectionChanged, ...) to a new or existing handler.</summary>
    public EventResult DefaultEvent(string text, string id, string codeBehind)
    {
        var (doc, tree) = Current(text);
        var node = Find(tree, id);
        var e = Source(doc, node);
        var type = session.Elements[id].GetType();
        var eventName = DefaultEvents.FirstOrDefault(d => d.Type.IsAssignableFrom(type)).Event
                        ?? type.GetCustomAttribute<System.ComponentModel.DefaultEventAttribute>(true)?.Name ?? "Loaded";
        var info = type.GetEvent(eventName) ?? throw new InvalidOperationException($"{type.Name} has no event {eventName}.");
        var className = doc.Root.Attribute("x:Class")?.RawValue.Split('.').Last() ?? throw new InvalidOperationException("The XAML has no x:Class, so it has no code-behind.");

        if (e.Attribute(eventName) is { } existing)
        {
            var at = System.Text.RegularExpressions.Regex.Match(codeBehind, $@"\b{System.Text.RegularExpressions.Regex.Escape(existing.RawValue)}\s*\(");
            return new EventResult([], null, at.Success ? at.Index : 0, existing.RawValue);
        }
        var baseName = $"{(e.Attribute("x:Name") ?? e.Attribute("Name"))?.RawValue ?? type.Name}_{eventName}";
        var handler = baseName;
        for (var n = 1; CodeBehind.HasMethod(codeBehind, handler); n++) handler = $"{baseName}_{n}";
        var args = info.EventHandlerType!.GetMethod("Invoke")!.GetParameters()[1].ParameterType;
        var cs = CodeBehind.AddHandler(codeBehind, className, handler, args.Namespace!, args.Name);
        var xamlEdit = XamlEditor.SetAttribute(doc, e, eventName, handler);
        var csEdit = Structure.Diff(codeBehind, cs.Text);
        return new EventResult([Dto(xamlEdit)], Dto(csEdit), cs.CaretOffset, handler);
    }

    // ---------------------------------------------------------------- helpers

    private (XamlDocument Doc, ElementNode Tree) Current(string text)
    {
        var doc = session.Source ?? throw new InvalidOperationException("Nothing is rendered yet.");
        if (doc.Text != text) throw new InvalidOperationException("The document changed since the last render; wait for the preview to update.");
        return (doc, session.Tree!);
    }

    private IEnumerable<(ElementNode Node, UIElement Element)> Chain(ElementNode tree, double x, double y)
    {
        var chain = new List<ElementNode>();
        for (var n = tree; n is not null;)
        {
            chain.Add(n);
            n = n.Children.LastOrDefault(c => x >= c.X && y >= c.Y && x < c.X + c.Width && y < c.Y + c.Height);
        }
        return Enumerable.Reverse(chain).Select(n => (n, session.Elements[n.Id]));
    }

    private static ElementNode Find(ElementNode n, string id) => FindOrNull(n, id) ?? throw new ArgumentException($"No element '{id}'.");
    private static ElementNode? FindOrNull(ElementNode n, string id) => n.Id == id ? n : n.Children.Select(c => FindOrNull(c, id)).FirstOrDefault(x => x is not null);
    private static ElementNode? Parent(ElementNode root, string id) => id.LastIndexOf(',') is var i and > 0 ? FindOrNull(root, id[..i]) : null;
    private static XamlElement Source(XamlDocument doc, ElementNode n) => doc.FindElement(n.Line, n.Column);

    private static double[] Sizes(Grid grid, TrackKind kind)
    {
        var defs = kind == TrackKind.Row ? grid.RowDefinitions.Select(d => d.ActualHeight) : grid.ColumnDefinitions.Select(d => d.ActualWidth);
        var sizes = defs.ToArray();
        return sizes.Length > 0 ? sizes : [kind == TrackKind.Row ? grid.ActualHeight : grid.ActualWidth];
    }

    /// <summary>The track containing <paramref name="offset"/> (clamped) and where that track starts.</summary>
    private static (int Index, double Start) Track(double[] sizes, double offset)
    {
        double start = 0;
        for (var i = 0; i < sizes.Length; i++)
        {
            if (offset < start + sizes[i] || i == sizes.Length - 1) return (i, start);
            start += sizes[i];
        }
        return (0, 0);
    }

    private static string SetAll(string text, XamlDocument d, XamlElement e, IEnumerable<(string Name, string? Value)> attributes, bool onlyChanges = false)
    {
        var path = Structure.PathOf(e);
        foreach (var (name, value) in attributes)
        {
            var doc = XamlDocument.Parse(text);
            var el = Structure.At(doc, path);
            var current = el.Attribute(name)?.RawValue;
            if (value == current || onlyChanges && value is null && current is null) continue;
            var edit = value is null ? XamlEditor.RemoveAttribute(doc, el, name) : XamlEditor.SetAttribute(doc, el, name, value);
            if (edit is { } x) text = XamlEditor.Apply(text, x);
        }
        return text;
    }

    /// <summary>One minimal edit; optionally the position of the element at parentPath/contentIndex to select afterwards.</summary>
    private static DesignEdit Result(string before, string after, int[]? parentPath = null, int contentIndex = -1)
    {
        var (line, col) = (0, 0);
        if (parentPath is not null && contentIndex >= 0)
        {
            var d = XamlDocument.Parse(after);
            var kids = Structure.ContentChildren(Structure.At(d, parentPath));
            if (contentIndex < kids.Count) (line, col) = (kids[contentIndex].Line, kids[contentIndex].Column);
        }
        return new DesignEdit(before == after ? [] : [Dto(Structure.Diff(before, after))], line, col);
    }

    private static TextEditDto Dto(TextEdit e) => new(e.Offset, e.Length, e.Text);

    private static string PrefixFor(XamlDocument doc, string clrNamespace, out (string Name, string Value)? declaration)
    {
        declaration = null;
        foreach (var a in doc.Root.Attributes.Where(a => a.Name.StartsWith("xmlns:")))
            if (a.RawValue == $"clr-namespace:{clrNamespace}" || a.RawValue.StartsWith($"clr-namespace:{clrNamespace};"))
                return a.Name["xmlns:".Length..];
        var prefix = "local";
        for (var n = 1; doc.Root.Attribute("xmlns:" + prefix) is not null; n++) prefix = "local" + n;
        declaration = ("xmlns:" + prefix, "clr-namespace:" + clrNamespace);
        return prefix;
    }

    private static string N(double v) => Math.Round(v).ToString(Inv);
    private static string I(int v) => v.ToString(Inv);
    private static string Star(double weight) => Math.Round(weight, 2).ToString(Inv) is var s && s == "1" ? "*" : s + "*";
}
