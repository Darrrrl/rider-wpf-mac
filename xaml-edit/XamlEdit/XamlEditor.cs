using System.Text;

namespace XamlEdit;

/// <summary>A replacement of [Offset, Offset + Length) by Text, in UTF-16 offsets of the original document.</summary>
public readonly record struct TextEdit(int Offset, int Length, string Text);

/// <summary>
/// Format-preserving XAML edits (CLAUDE.md rule 9): every operation returns the smallest text edit, so untouched lines,
/// comments, whitespace and attribute order stay byte-identical.
/// </summary>
public static class XamlEditor
{
    public static string Apply(string text, params IEnumerable<TextEdit> edits)
    {
        var sb = new StringBuilder(text);
        foreach (var e in edits.OrderByDescending(e => e.Offset)) sb.Remove(e.Offset, e.Length).Insert(e.Offset, e.Text);
        return sb.ToString();
    }

    /// <summary>Sets an attribute to a XAML attribute value (e.g. "Red", "{Binding Name}"); escaping is done here.</summary>
    public static TextEdit SetAttribute(XamlDocument doc, XamlElement element, string name, string value)
    {
        if (element.Attribute(name) is { } existing)
            return new TextEdit(existing.ValueStart, existing.ValueEnd - existing.ValueStart, Escape(value, existing.Quote));

        var attribute = $"{name}=\"{Escape(value, '"')}\"";
        var last = element.Attributes.LastOrDefault();
        var anchor = last?.End ?? element.NameStart + element.Name.Length;
        // one attribute per line: continue that layout with the same indentation
        if (last is not null && doc.Position(last.Start).Line != element.Line)
        {
            var lineStart = doc.LineStart(last.Start);
            var indent = doc.Text[lineStart..last.Start];
            if (indent.All(char.IsWhiteSpace))
                return new TextEdit(anchor, 0, NewLine(doc.Text) + indent + attribute);
        }
        return new TextEdit(anchor, 0, " " + attribute);
    }

    /// <summary>Removes an attribute with the whitespace that belongs to it; null if it is not set.</summary>
    public static TextEdit? RemoveAttribute(XamlDocument doc, XamlElement element, string name)
    {
        if (element.Attribute(name) is not { } a) return null;
        var text = doc.Text;
        var lineStart = doc.LineStart(a.Start);
        var afterEnd = a.End;
        while (afterEnd < text.Length && text[afterEnd] is ' ' or '\t') afterEnd++;
        var aloneOnLine = text.AsSpan(lineStart, a.Start - lineStart).IsWhiteSpace() && afterEnd < text.Length && text[afterEnd] is '\r' or '\n';
        if (aloneOnLine)
        {
            var lineEnd = text.IndexOf('\n', afterEnd) + 1;
            return new TextEdit(lineStart, lineEnd - lineStart, "");
        }
        var start = a.Start;
        while (start > 0 && text[start - 1] is ' ' or '\t' or '\r' or '\n') start--;
        // keep a line break before the tag end if the attribute was followed by one
        return new TextEdit(start, a.End - start, "");
    }

    public static string Escape(string value, char quote)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var c in value)
            sb.Append(c switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '"' when quote == '"' => "&quot;",
                '\'' when quote == '\'' => "&apos;",
                '\n' => "&#10;",
                '\r' => "&#13;",
                '\t' => "&#9;",
                _ => c.ToString(),
            });
        return sb.ToString();
    }

    public static string Unescape(string raw) => System.Net.WebUtility.HtmlDecode(raw);

    private static string NewLine(string text) => text.Contains("\r\n") ? "\r\n" : "\n";
}
