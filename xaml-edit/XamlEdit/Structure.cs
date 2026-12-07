using System.Text;

namespace XamlEdit;

/// <summary>
/// Structural edits (insert, remove, move elements) that keep the document's own indentation and line endings.
/// Each returns the new text; <see cref="Diff"/> turns a before/after pair into one minimal edit.
/// </summary>
public static class Structure
{
    /// <summary>The smallest single edit that turns <paramref name="before"/> into <paramref name="after"/>.</summary>
    public static TextEdit Diff(string before, string after)
    {
        var prefix = 0;
        var max = Math.Min(before.Length, after.Length);
        while (prefix < max && before[prefix] == after[prefix]) prefix++;
        var suffix = 0;
        while (suffix < max - prefix && before[^(suffix + 1)] == after[^(suffix + 1)]) suffix++;
        return new TextEdit(prefix, before.Length - prefix - suffix, after[prefix..^suffix]);
    }

    /// <summary>Content children: child elements that are not property elements like &lt;Grid.RowDefinitions&gt;.</summary>
    public static List<XamlElement> ContentChildren(XamlElement e) => e.Children.Where(c => !IsPropertyElement(c)).ToList();

    public static bool IsPropertyElement(XamlElement e) => e.Name.Contains('.');

    /// <summary>Path of child indexes (all child elements) from the root; stable under attribute edits.</summary>
    public static int[] PathOf(XamlElement e)
    {
        var path = new List<int>();
        for (var x = e; x.Parent is { } p; x = p) path.Insert(0, p.Children.IndexOf(x));
        return [.. path];
    }

    public static XamlElement At(XamlDocument doc, int[] path) =>
        path.Aggregate(doc.Root, (e, i) => i < e.Children.Count ? e.Children[i] : throw new XamlEditException("Element path no longer exists."));

    public static string IndentOf(XamlDocument doc, XamlElement e) => doc.Text[doc.LineStart(e.Start)..e.Start] is var s && s.All(c => c is ' ' or '\t') ? s : "";

    /// <summary>The document's indentation step: tab if lines start with tabs, else the smallest parent→child step (default 4).</summary>
    public static string IndentUnit(XamlDocument doc)
    {
        if (doc.Text.Contains("\n\t")) return "\t";
        var steps = doc.Root.DescendantsAndSelf().Where(e => e.Parent is not null)
            .Select(e => IndentOf(doc, e).Length - IndentOf(doc, e.Parent!).Length).Where(d => d > 0).ToList();
        return new string(' ', steps.Count > 0 ? steps.Min() : 4);
    }

    public static string NewLine(string text) => text.Contains("\r\n") ? "\r\n" : "\n";

    /// <summary>Inserts XAML (one element, possibly several lines) as content child number <paramref name="index"/>.</summary>
    public static string InsertChild(XamlDocument doc, XamlElement parent, int index, string xaml)
    {
        var text = doc.Text;
        var nl = NewLine(text);
        var parentIndent = IndentOf(doc, parent);
        var children = ContentChildren(parent);
        index = Math.Clamp(index, 0, children.Count);
        var childIndent = children.Count > 0 ? IndentOf(doc, children[Math.Min(index, children.Count - 1)]) : parentIndent + IndentUnit(doc);
        var block = Reindent(xaml, childIndent, nl);

        if (parent.IsEmpty)
        {
            // <Grid/> → <Grid>\n  child\n</Grid>
            var close = text.LastIndexOf("/>", parent.StartTagEnd, StringComparison.Ordinal);
            var start = close;
            while (start > 0 && text[start - 1] is ' ' or '\t') start--;
            return text[..start] + ">" + nl + childIndent + block + nl + parentIndent + "</" + parent.Name + ">" + text[parent.StartTagEnd..];
        }
        if (index < children.Count)
            return text.Insert(children[index].Start, block + nl + childIndent);
        var after = children.Count > 0 ? children[^1].End : parent.Children.Count > 0 ? parent.Children[^1].End : -1;
        if (after >= 0)
            return text.Insert(after, nl + childIndent + block);
        // <Grid></Grid>: put the child on its own line
        var between = text[parent.StartTagEnd..parent.EndTagStart];
        if (between.Trim().Length == 0)
            return text[..parent.StartTagEnd] + nl + childIndent + block + nl + parentIndent + text[parent.EndTagStart..];
        // only comments or text inside: a new line before the end tag, if the end tag has its own line
        var endLine = doc.LineStart(parent.EndTagStart);
        if (endLine > parent.StartTagEnd && text[endLine..parent.EndTagStart].All(c => c is ' ' or '\t'))
            return text.Insert(endLine, childIndent + block + nl);
        return text.Insert(parent.EndTagStart, block);
    }

    /// <summary>Inserts XAML as the very first child (before property and content elements), e.g. a RowDefinitions block.</summary>
    public static string InsertFirst(XamlDocument doc, XamlElement parent, string xaml)
    {
        if (parent.Children.Count == 0) return InsertChild(doc, parent, 0, xaml);
        var first = parent.Children[0];
        var indent = IndentOf(doc, first);
        return doc.Text.Insert(first.Start, Reindent(xaml, indent, NewLine(doc.Text)) + NewLine(doc.Text) + indent);
    }

    /// <summary>Removes an element; when it stands alone on its lines, those lines go too.</summary>
    public static string Remove(XamlDocument doc, XamlElement e)
    {
        var text = doc.Text;
        var lineStart = doc.LineStart(e.Start);
        var after = e.End;
        while (after < text.Length && text[after] is ' ' or '\t') after++;
        var alone = text[lineStart..e.Start].All(c => c is ' ' or '\t') && (after >= text.Length || text[after] is '\r' or '\n');
        if (!alone) return text.Remove(e.Start, e.End - e.Start);
        var lineEnd = after < text.Length ? text.IndexOf('\n', after) + 1 : text.Length;
        if (lineEnd == 0) lineEnd = text.Length;
        return text.Remove(lineStart, lineEnd - lineStart);
    }

    /// <summary>The element's text with its first line's indentation removed from every line (for copy/paste).</summary>
    public static string ElementText(XamlDocument doc, XamlElement e) => Reindent(doc.Text[e.Start..e.End], "", "\n", IndentOf(doc, e));

    /// <summary>Moves <paramref name="e"/> to content position <paramref name="index"/> of <paramref name="newParent"/> (index counted without e).</summary>
    public static string Move(XamlDocument doc, XamlElement e, XamlElement newParent, int index)
    {
        if (IsInside(newParent, e))
            throw new XamlEditException("An element cannot be moved into itself.");
        var xaml = ElementText(doc, e);
        var parentPath = PathOf(newParent);
        var removedPath = PathOf(e);
        var removed = XamlDocument.Parse(Remove(doc, e));
        // removing e shifts the indexes of its later siblings, which may be on the way to newParent
        if (removedPath.Length <= parentPath.Length && removedPath[..^1].SequenceEqual(parentPath[..(removedPath.Length - 1)]) && removedPath[^1] < parentPath[removedPath.Length - 1])
            parentPath[removedPath.Length - 1]--;
        return InsertChild(removed, At(removed, parentPath), index, xaml);
    }

    private static bool IsInside(XamlElement candidate, XamlElement ancestor)
    {
        for (var x = candidate; x is not null; x = x.Parent) if (x == ancestor) return true;
        return false;
    }

    /// <summary>Indents every line after the first with <paramref name="indent"/> plus its indentation relative to <paramref name="baseIndent"/>.</summary>
    private static string Reindent(string xaml, string indent, string nl, string? baseIndent = null)
    {
        var lines = xaml.Replace("\r\n", "\n").Split('\n');
        baseIndent ??= lines.Length > 1
            ? lines.Skip(1).Where(l => l.Trim().Length > 0).Select(l => l[..(l.Length - l.TrimStart().Length)]).DefaultIfEmpty("").MinBy(s => s.Length)!
            : "";
        var sb = new StringBuilder(lines[0].TrimStart());
        foreach (var line in lines.Skip(1))
            sb.Append(nl).Append(line.Trim().Length == 0 ? "" : indent + (line.StartsWith(baseIndent) ? line[baseIndent.Length..] : line.TrimStart()));
        return sb.ToString();
    }
}
