namespace XamlEdit.Tests;

public class XamlDocumentTests
{
    private const string Text = """
        <Window x:Class="A.B"
                Title="T">
            <!-- <Fake attr="x"/> -->
            <StackPanel Margin='4'>
                <TextBlock Text="a &amp; b"/>
                <Button><![CDATA[ <not/> ]]></Button>
            </StackPanel>
        </Window>
        """;

    [Fact]
    public void FindsElementsWithExactSpans()
    {
        var doc = XamlDocument.Parse(Text);
        Assert.Equal("Window", doc.Root.Name);
        Assert.Equal(["Window", "StackPanel", "TextBlock", "Button"], doc.Root.DescendantsAndSelf().Select(e => e.Name));

        var panel = doc.Root.Children.Single();
        Assert.Equal((4, 6), (panel.Line, panel.Column));
        Assert.Equal("<StackPanel Margin='4'>", Text[panel.Start..panel.StartTagEnd]);
        Assert.EndsWith("</StackPanel>", Text[panel.Start..panel.End]);
        var margin = panel.Attribute("Margin")!;
        Assert.Equal(('\'', "4"), (margin.Quote, margin.RawValue));

        var tb = panel.Children[0];
        Assert.True(tb.IsEmpty);
        Assert.Equal("<TextBlock Text=\"a &amp; b\"/>", Text[tb.Start..tb.End]);
        Assert.Equal("a & b", XamlEditor.Unescape(tb.Attribute("Text")!.RawValue));
        Assert.Same(tb, doc.FindElement(5, 10));
    }

    [Theory]
    [InlineData("<A><B></A>")]
    [InlineData("<A x=\"1></A>")]
    [InlineData("<A></A><B/>")]
    [InlineData("<A x></A>")]
    public void RejectsMalformedXaml(string text) => Assert.Throws<XamlEditException>(() => XamlDocument.Parse(text));
}
