namespace XamlEdit.Tests;

public class XamlEditorTests
{
    private static string Set(string text, int line, int col, string name, string value)
    {
        var doc = XamlDocument.Parse(text);
        return XamlEditor.Apply(text, XamlEditor.SetAttribute(doc, doc.FindElement(line, col), name, value));
    }

    private static string Remove(string text, int line, int col, string name)
    {
        var doc = XamlDocument.Parse(text);
        return XamlEditor.Apply(text, XamlEditor.RemoveAttribute(doc, doc.FindElement(line, col), name)!.Value);
    }

    [Fact]
    public void ChangesOnlyTheValueAndKeepsItsQuotes()
    {
        Assert.Equal("<Grid><Button Width='20'  Height=\"5\"/></Grid>", Set("<Grid><Button Width='10'  Height=\"5\"/></Grid>", 1, 8, "Width", "20"));
    }

    [Fact]
    public void AddsAfterTheLastAttributeOnTheSameLine()
    {
        Assert.Equal("<Button Content=\"Hi\" Width=\"10\"/>", Set("<Button Content=\"Hi\"/>", 1, 2, "Width", "10"));
        Assert.Equal("<Button Width=\"10\" />", Set("<Button />", 1, 2, "Width", "10"));
        Assert.Equal("<Button Width=\"10\">x</Button>", Set("<Button>x</Button>", 1, 2, "Width", "10"));
    }

    [Fact]
    public void AddsOnItsOwnLineWhenAttributesAreOnePerLine()
    {
        const string text = "<Window x:Class=\"A\"\n        Title=\"T\">\n</Window>";
        Assert.Equal("<Window x:Class=\"A\"\n        Title=\"T\"\n        Width=\"300\">\n</Window>", Set(text, 1, 2, "Width", "300"));
        const string crlf = "<Window A=\"1\"\r\n        B=\"2\">\r\n</Window>";
        Assert.Equal("<Window A=\"1\"\r\n        B=\"2\"\r\n        C=\"3\">\r\n</Window>", Set(crlf, 1, 2, "C", "3"));
    }

    [Fact]
    public void EscapesForTheQuoteInUse()
    {
        Assert.Equal("<T Text=\"a &amp; &quot;b&quot; &lt;c\"/>", Set("<T/>", 1, 2, "Text", "a & \"b\" <c"));
        Assert.Equal("<T Text='it&apos;s \"x\"'/>", Set("<T Text='old'/>", 1, 2, "Text", "it's \"x\""));
        Assert.Equal("<T Text=\"{Binding Name, StringFormat={}{0:N2}}\"/>", Set("<T/>", 1, 2, "Text", "{Binding Name, StringFormat={}{0:N2}}"));
    }

    [Fact]
    public void RemovesInlineAttributeWithItsSpace()
    {
        Assert.Equal("<Button Height=\"5\"/>", Remove("<Button Width=\"10\" Height=\"5\"/>", 1, 2, "Width"));
        Assert.Equal("<Button Width=\"10\"/>", Remove("<Button Width=\"10\" Height=\"5\"/>", 1, 2, "Height"));
    }

    [Fact]
    public void RemovesAttributeLineWhenAloneOnIt()
    {
        const string text = "<Window\n    A=\"1\"\n    B=\"2\"\n    C=\"3\">\n</Window>";
        Assert.Equal("<Window\n    A=\"1\"\n    C=\"3\">\n</Window>", Remove(text, 1, 2, "B"));
        Assert.Equal("<Window\n    A=\"1\"\n    B=\"2\">\n</Window>", Remove(text, 1, 2, "C")); // tag end stays
    }

    [Fact]
    public void RemovingAMissingAttributeIsNoEdit()
    {
        var doc = XamlDocument.Parse("<A/>");
        Assert.Null(XamlEditor.RemoveAttribute(doc, doc.Root, "B"));
    }
}
