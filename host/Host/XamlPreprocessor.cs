using System.IO;
using System.Text;
using System.Xml;
using System.Xaml;
using System.Xaml.Schema;

namespace Host;

/// <summary>
/// Turns the XAML text of a page into loose XAML the designer can load, without moving any line:
/// x:Class and event handler attributes are overwritten with spaces, unknown types become a same-height placeholder,
/// and every UI element gets an x:Uid so a live object maps back to its line and column.
/// </summary>
public sealed class XamlPreprocessor(XamlSchemaContext schema, string? projectAssemblyName)
{
    public const string XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";
    public const string PresentationNs = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private const string BlendNs = "http://schemas.microsoft.com/expression/blend/2008";
    private const string UidPrefix = "__wm";
    private static readonly HashSet<string> CodeOnlyDirectives = ["Class", "ClassModifier", "Subclass", "FieldModifier"];

    public sealed record Position(int Line, int Column);

    public sealed class Result
    {
        public string Text { get; set; } = "";
        public Dictionary<string, Position> Uids { get; } = [];
        public List<Diagnostic> Diagnostics { get; } = [];
        public double? DesignWidth { get; set; }
        public double? DesignHeight { get; set; }
        /// <summary>Per line: (column in processed text, inserted length), to map parser errors back to the source.</summary>
        public Dictionary<int, List<(int Column, int Length)>> Inserts { get; } = [];

        public int OriginalColumn(int line, int column) =>
            Inserts.TryGetValue(line, out var list) ? column - list.Where(i => i.Column < column).Sum(i => i.Length) : column;
    }

    private abstract record Edit(int Offset);
    private sealed record Insert(int Offset, string Text) : Edit(Offset);
    private sealed record Replace(int Offset, int Length, string Text) : Edit(Offset);

    public Result Process(string text)
    {
        var lineStarts = LineStarts(text);
        int Offset(int line, int col) => lineStarts[line - 1] + col - 1;
        var edits = new List<Edit>();
        var result = new Result { Text = text };
        var uidCount = 0;
        var unknownDepth = -1; // > -1 while inside an element that is being replaced
        var unknownStart = 0;
        string? placeholder = null;

        using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        var info = (IXmlLineInfo)reader;
        var first = true;
        while (reader.Read())
        {
            if (unknownDepth >= 0)
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == unknownDepth)
                {
                    var end = text.IndexOf('>', Offset(info.LineNumber, info.LinePosition)) + 1;
                    edits.Add(new Replace(unknownStart, end - unknownStart, placeholder! + new string('\n', CountLines(text, unknownStart, end))));
                    unknownDepth = -1;
                }
                continue;
            }
            if (reader.NodeType != XmlNodeType.Element) continue;

            var nameOffset = Offset(info.LineNumber, info.LinePosition);
            var isRoot = first;
            first = false;
            if (isRoot) Insert(nameOffset + reader.Name.Length, $" xmlns:__wmx=\"{XamlNs}\"");
            if (reader.LocalName.Contains('.') || reader.NamespaceURI == XamlNs) continue; // property element or x: directive

            var type = Resolve(reader.NamespaceURI, reader.LocalName);
            if (type is null || type.IsUnknown)
            {
                var start = nameOffset - 1;
                result.Diagnostics.Add(new Diagnostic(isRoot ? "Error" : "Warning",
                    $"Unknown type '{reader.Name}'. If it is defined in this project, build the project; otherwise check the xmlns.",
                    info.LineNumber, info.LinePosition));
                var placeholderUid = UidPrefix + uidCount++;
                result.Uids[placeholderUid] = new Position(info.LineNumber, info.LinePosition);
                placeholder = Placeholder(reader, placeholderUid);
                if (reader.IsEmptyElement)
                {
                    var end = EndOfStartTag(text, nameOffset + reader.Name.Length);
                    edits.Add(new Replace(start, end - start, placeholder + new string('\n', CountLines(text, start, end))));
                }
                else
                {
                    // replaced as a whole when the matching end tag is reached
                    unknownDepth = reader.Depth;
                    unknownStart = start;
                }
                continue;
            }

            var elementLine = info.LineNumber;
            var elementCol = info.LinePosition;
            var elementName = reader.Name;
            string? existingUid = null;
            var tag = typeof(System.Windows.UIElement).IsAssignableFrom(type.UnderlyingType);
            if (reader.MoveToFirstAttribute())
            {
                do
                {
                    if (reader.NamespaceURI == "http://www.w3.org/2000/xmlns/") continue;
                    var attrOffset = Offset(info.LineNumber, info.LinePosition);
                    if (reader.NamespaceURI == XamlNs && reader.LocalName == "Uid") existingUid = reader.Value;
                    else if (reader.NamespaceURI == XamlNs && CodeOnlyDirectives.Contains(reader.LocalName)) Blank(attrOffset);
                    else if (isRoot && reader.NamespaceURI == BlendNs && double.TryParse(reader.Value, System.Globalization.CultureInfo.InvariantCulture, out var size))
                    {
                        if (reader.LocalName == "DesignWidth") result.DesignWidth = size;
                        if (reader.LocalName == "DesignHeight") result.DesignHeight = size;
                    }
                    else if (IsEvent(type, reader)) Blank(attrOffset);
                } while (reader.MoveToNextAttribute());
                reader.MoveToElement();
            }
            if (!tag) continue;
            var uid = existingUid ?? UidPrefix + uidCount++;
            result.Uids[uid] = new Position(elementLine, elementCol);
            if (existingUid is null) Insert(Offset(elementLine, elementCol) + elementName.Length, $" __wmx:Uid=\"{uid}\"");
        }

        var sb = new StringBuilder(text);
        foreach (var e in edits.OrderByDescending(e => e.Offset))
            switch (e)
            {
                case Insert i: sb.Insert(i.Offset, i.Text); break;
                case Replace r: sb.Remove(r.Offset, r.Length).Insert(r.Offset, r.Text); break;
            }
        result.Text = sb.ToString();
        foreach (var i in edits.OfType<Insert>())
        {
            var line = Array.BinarySearch(lineStarts, i.Offset);
            if (line < 0) line = ~line - 1;
            var list = result.Inserts.TryGetValue(line + 1, out var l) ? l : result.Inserts[line + 1] = [];
            // the column in the processed text: earlier inserts on the same line push it right
            list.Add((i.Offset - lineStarts[line] + 1 + list.Where(x => x.Column <= i.Offset - lineStarts[line] + 1).Sum(x => x.Length), i.Text.Length));
        }
        return result;

        void Insert(int offset, string s) => edits.Add(new Insert(offset, s));

        void Blank(int attrOffset)
        {
            var end = AttributeEnd(text, attrOffset);
            var blank = new string(text.AsSpan(attrOffset, end - attrOffset).ToArray().Select(c => c is '\n' or '\r' ? c : ' ').ToArray());
            edits.Add(new Replace(attrOffset, end - attrOffset, blank));
        }
    }

    private XamlType? Resolve(string ns, string localName)
    {
        if (ns.StartsWith("clr-namespace:", StringComparison.Ordinal) && !ns.Contains(";assembly=") && projectAssemblyName is not null)
            ns += ";assembly=" + projectAssemblyName;
        try { return schema.GetXamlType(new XamlTypeName(ns, localName)); }
        catch (Exception) { return null; }
    }

    private bool IsEvent(XamlType type, XmlReader reader)
    {
        var name = reader.LocalName;
        var dot = name.IndexOf('.');
        if (dot < 0) return reader.NamespaceURI.Length == 0 && type.GetMember(name)?.IsEvent == true;
        var owner = Resolve(reader.NamespaceURI.Length == 0 ? reader.LookupNamespace("") ?? "" : reader.NamespaceURI, name[..dot]);
        return owner?.GetAttachableMember(name[(dot + 1)..])?.IsEvent == true;
    }

    /// <summary>A visible stand-in that keeps the element's layout attributes (Grid.Row, Margin, Width, ...).</summary>
    private static string Placeholder(XmlReader reader, string uid)
    {
        var keep = new StringBuilder();
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                var n = reader.LocalName;
                if (reader.Prefix.Length == 0 && (n.Contains('.') || n is "Margin" or "Width" or "Height" or "HorizontalAlignment" or "VerticalAlignment"))
                    keep.Append($" {n}=\"{System.Security.SecurityElement.Escape(reader.Value)}\"");
            } while (reader.MoveToNextAttribute());
            reader.MoveToElement();
        }
        var label = System.Security.SecurityElement.Escape("Unknown type: " + reader.Name);
        return $"<Border xmlns=\"{PresentationNs}\" __wmx:Uid=\"{uid}\"{keep} MinHeight=\"20\" MinWidth=\"40\" Background=\"#FFF2F2\" BorderBrush=\"#D33\" BorderThickness=\"1\">" +
               $"<TextBlock Text=\"{label}\" Foreground=\"#B00\" Margin=\"4,2\" TextWrapping=\"Wrap\" /></Border>";
    }

    private static int CountLines(string text, int start, int end) => text.AsSpan(start, end - start).Count('\n');

    private static int EndOfStartTag(string text, int i)
    {
        char quote = '\0';
        for (; i < text.Length; i++)
        {
            var c = text[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; }
            else if (c is '"' or '\'') quote = c;
            else if (c == '>') return i + 1;
        }
        return text.Length;
    }

    private static int AttributeEnd(string text, int i)
    {
        var q = text.IndexOfAny(['"', '\''], i);
        return text.IndexOf(text[q], q + 1) + 1;
    }

    private static int[] LineStarts(string text)
    {
        var starts = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++) if (text[i] == '\n') starts.Add(i + 1);
        return [.. starts];
    }
}
