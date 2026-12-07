namespace XamlEdit;

public sealed class XamlEditException(string message) : Exception(message);

/// <summary>An attribute exactly as written: offsets are into the document text (UTF-16), End is after the closing quote.</summary>
public sealed record XamlAttribute(string Name, string RawValue, int Start, int End, int ValueStart, int ValueEnd, char Quote);

/// <summary>An element with the exact spans of its start tag, content and end tag.</summary>
public sealed class XamlElement
{
    public required string Name { get; init; }
    /// <summary>Offset of '&lt;'.</summary>
    public int Start { get; init; }
    public int NameStart => Start + 1;
    /// <summary>Offset after the start tag's '&gt;'.</summary>
    public int StartTagEnd { get; internal set; }
    public bool IsEmpty { get; internal set; }
    /// <summary>Offset after the element (after the end tag, or after "/&gt;").</summary>
    public int End { get; internal set; }
    /// <summary>Offset of the end tag's '&lt;' (equals End for empty elements).</summary>
    public int EndTagStart { get; internal set; }
    public int Line { get; init; }
    /// <summary>1-based column of the element name, as XmlReader and the designer host report it.</summary>
    public int Column { get; init; }
    public List<XamlAttribute> Attributes { get; } = [];
    public List<XamlElement> Children { get; } = [];
    public XamlElement? Parent { get; init; }

    public XamlAttribute? Attribute(string name) => Attributes.FirstOrDefault(a => a.Name == name);

    public IEnumerable<XamlElement> DescendantsAndSelf() => Children.SelectMany(c => c.DescendantsAndSelf()).Prepend(this);
}

/// <summary>Scans XAML text into elements with exact source spans; never normalizes anything.</summary>
public sealed class XamlDocument
{
    public string Text { get; }
    public XamlElement Root { get; }
    private readonly int[] _lineStarts;

    private XamlDocument(string text, XamlElement root, int[] lineStarts)
    {
        Text = text;
        Root = root;
        _lineStarts = lineStarts;
    }

    public (int Line, int Column) Position(int offset)
    {
        var i = Array.BinarySearch(_lineStarts, offset);
        if (i < 0) i = ~i - 1;
        return (i + 1, offset - _lineStarts[i] + 1);
    }

    public int Offset(int line, int column) => _lineStarts[line - 1] + column - 1;

    public int LineStart(int offset) => _lineStarts[Position(offset).Line - 1];

    /// <summary>The element whose name starts at (line, column), as reported by the designer host.</summary>
    public XamlElement FindElement(int line, int column) =>
        Root.DescendantsAndSelf().FirstOrDefault(e => e.Line == line && e.Column == column)
        ?? throw new XamlEditException($"No element starts at {line}:{column}.");

    public static XamlDocument Parse(string text)
    {
        var lineStarts = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++) if (text[i] == '\n') lineStarts.Add(i + 1);
        var starts = lineStarts.ToArray();
        (int, int) Pos(int offset)
        {
            var i = Array.BinarySearch(starts, offset);
            if (i < 0) i = ~i - 1;
            return (i + 1, offset - starts[i] + 1);
        }

        XamlElement? root = null;
        var stack = new Stack<XamlElement>();
        var p = 0;
        while (p < text.Length)
        {
            var lt = text.IndexOf('<', p);
            if (lt < 0) break;
            if (Match(text, lt, "<!--")) { p = Expect(text, lt, "-->"); continue; }
            if (Match(text, lt, "<![CDATA[")) { p = Expect(text, lt, "]]>"); continue; }
            if (Match(text, lt, "<?") || Match(text, lt, "<!")) { p = Expect(text, lt, ">"); continue; }
            if (Match(text, lt, "</"))
            {
                var nameEnd = NameEnd(text, lt + 2);
                var name = text[(lt + 2)..nameEnd];
                var gt = Expect(text, nameEnd, ">");
                if (stack.Count == 0 || stack.Peek().Name != name)
                    throw new XamlEditException($"Unexpected </{name}> at {Pos(lt)}.");
                var closed = stack.Pop();
                closed.EndTagStart = lt;
                closed.End = gt;
                p = gt;
                continue;
            }

            var nameStart = lt + 1;
            var end = NameEnd(text, nameStart);
            if (end == nameStart) throw new XamlEditException($"Expected an element name at {Pos(lt)}.");
            var (line, col) = Pos(nameStart);
            var element = new XamlElement { Name = text[nameStart..end], Start = lt, Line = line, Column = col, Parent = stack.Count > 0 ? stack.Peek() : null };
            var i = end;
            while (true)
            {
                while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
                if (i >= text.Length) throw new XamlEditException($"Unclosed start tag <{element.Name}> at {Pos(lt)}.");
                if (text[i] == '>') { element.StartTagEnd = i + 1; break; }
                if (Match(text, i, "/>")) { element.StartTagEnd = i + 2; element.IsEmpty = true; break; }
                var attrStart = i;
                var attrNameEnd = NameEnd(text, i);
                if (attrNameEnd == i) throw new XamlEditException($"Unexpected '{text[i]}' in <{element.Name}> at {Pos(i)}.");
                var j = attrNameEnd;
                while (j < text.Length && char.IsWhiteSpace(text[j])) j++;
                if (j >= text.Length || text[j] != '=') throw new XamlEditException($"Expected '=' after {text[attrStart..attrNameEnd]} at {Pos(j)}.");
                j++;
                while (j < text.Length && char.IsWhiteSpace(text[j])) j++;
                if (j >= text.Length || text[j] is not ('"' or '\'')) throw new XamlEditException($"Expected a quoted value at {Pos(j)}.");
                var quote = text[j];
                var close = text.IndexOf(quote, j + 1);
                if (close < 0) throw new XamlEditException($"Unclosed attribute value at {Pos(j)}.");
                element.Attributes.Add(new XamlAttribute(text[attrStart..attrNameEnd], text[(j + 1)..close], attrStart, close + 1, j + 1, close, quote));
                i = close + 1;
            }
            if (element.IsEmpty) element.End = element.EndTagStart = element.StartTagEnd;
            if (stack.Count > 0) stack.Peek().Children.Add(element);
            else if (root is null) root = element;
            else throw new XamlEditException($"A second root element <{element.Name}> at {Pos(lt)}.");
            if (!element.IsEmpty) stack.Push(element);
            p = element.StartTagEnd;
        }
        if (stack.Count > 0) throw new XamlEditException($"<{stack.Peek().Name}> is not closed.");
        return new XamlDocument(text, root ?? throw new XamlEditException("No root element."), starts);
    }

    private static bool Match(string text, int i, string s) => string.CompareOrdinal(text, i, s, 0, s.Length) == 0;

    private static int Expect(string text, int from, string s)
    {
        var i = text.IndexOf(s, from, StringComparison.Ordinal);
        if (i < 0) throw new XamlEditException($"Missing '{s}'.");
        return i + s.Length;
    }

    private static int NameEnd(string text, int i)
    {
        while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] is ':' or '.' or '_' or '-')) i++;
        return i;
    }
}
