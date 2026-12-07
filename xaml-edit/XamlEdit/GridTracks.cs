namespace XamlEdit;

public enum TrackKind { Row, Column }

/// <summary>Row and column definitions of a Grid as text operations.</summary>
public static class GridTracks
{
    public static string BlockName(XamlElement grid, TrackKind k) => $"{grid.Name}.{k}Definitions";
    public static string DefinitionName(TrackKind k) => k == TrackKind.Row ? "RowDefinition" : "ColumnDefinition";
    public static string SizeAttribute(TrackKind k) => k == TrackKind.Row ? "Height" : "Width";
    public static string IndexAttribute(TrackKind k) => k == TrackKind.Row ? "Grid.Row" : "Grid.Column";
    public static string SpanAttribute(TrackKind k) => k == TrackKind.Row ? "Grid.RowSpan" : "Grid.ColumnSpan";

    public static XamlElement? Block(XamlElement grid, TrackKind k) => grid.Children.FirstOrDefault(c => c.Name == BlockName(grid, k));

    public static List<XamlElement> Definitions(XamlElement grid, TrackKind k) =>
        Block(grid, k)?.Children.Where(c => c.Name.EndsWith(DefinitionName(k))).ToList() ?? [];

    private static string Definition(TrackKind k, string size) => $"<{DefinitionName(k)} {SizeAttribute(k)}=\"{XamlEditor.Escape(size, '"')}\"/>";

    /// <summary>Writes a new definitions block (for a Grid that has only its implicit single track).</summary>
    public static string CreateBlock(XamlDocument doc, XamlElement grid, TrackKind k, IReadOnlyList<string> sizes)
    {
        var unit = Structure.IndentUnit(doc);
        var nl = Structure.NewLine(doc.Text);
        var block = $"<{BlockName(grid, k)}>" + string.Concat(sizes.Select(s => nl + unit + Definition(k, s))) + nl + $"</{BlockName(grid, k)}>";
        // rows before columns, as Visual Studio writes them
        if (k == TrackKind.Column && Block(grid, TrackKind.Row) is { } rows)
            return doc.Text.Insert(rows.End, nl + Structure.IndentOf(doc, rows) + Structure_Reindent(block, Structure.IndentOf(doc, rows), nl));
        return Structure.InsertFirst(doc, grid, block);
    }

    // same re-indentation as Structure uses for inserted blocks
    private static string Structure_Reindent(string block, string indent, string nl) =>
        string.Join(nl, block.Split('\n').Select((l, i) => i == 0 ? l : indent + l));

    public static string InsertDefinition(XamlDocument doc, XamlElement grid, TrackKind k, int index, string size)
    {
        var block = Block(grid, k) ?? throw new XamlEditException($"The Grid has no {BlockName(grid, k)}.");
        return Structure.InsertChild(doc, block, index, Definition(k, size));
    }

    public static string SetSize(XamlDocument doc, XamlElement grid, TrackKind k, int index, string size) =>
        XamlEditor.Apply(doc.Text, XamlEditor.SetAttribute(doc, Definitions(grid, k)[index], SizeAttribute(k), size));

    /// <summary>Removes one definition; removing the last one removes the whole block.</summary>
    public static string RemoveDefinition(XamlDocument doc, XamlElement grid, TrackKind k, int index)
    {
        var defs = Definitions(grid, k);
        return Structure.Remove(doc, defs.Count == 1 ? Block(grid, k)! : defs[index]);
    }

    public static int IndexOf(XamlElement child, TrackKind k) =>
        int.TryParse(child.Attribute(IndexAttribute(k))?.RawValue, out var i) ? i : 0;

    public static int SpanOf(XamlElement child, TrackKind k) =>
        int.TryParse(child.Attribute(SpanAttribute(k))?.RawValue, out var i) && i > 0 ? i : 1;
}
