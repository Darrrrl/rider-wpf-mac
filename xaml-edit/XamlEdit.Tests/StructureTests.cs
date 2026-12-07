namespace XamlEdit.Tests;

public class StructureTests
{
    private static XamlElement E(XamlDocument d, string name) => d.Root.DescendantsAndSelf().First(e => e.Name == name);

    [Fact]
    public void InsertsWithTheSiblingsIndentation()
    {
        const string text = "<StackPanel>\n    <A/>\n    <B/>\n</StackPanel>";
        var d = XamlDocument.Parse(text);
        Assert.Equal("<StackPanel>\n    <X/>\n    <A/>\n    <B/>\n</StackPanel>", Structure.InsertChild(d, d.Root, 0, "<X/>"));
        Assert.Equal("<StackPanel>\n    <A/>\n    <X/>\n    <B/>\n</StackPanel>", Structure.InsertChild(d, d.Root, 1, "<X/>"));
        Assert.Equal("<StackPanel>\n    <A/>\n    <B/>\n    <X/>\n</StackPanel>", Structure.InsertChild(d, d.Root, 2, "<X/>"));
    }

    [Fact]
    public void ExpandsSelfClosingAndEmptyParents()
    {
        var d = XamlDocument.Parse("<Window>\n  <Grid />\n</Window>");
        Assert.Equal("<Window>\n  <Grid>\n    <X/>\n  </Grid>\n</Window>", Structure.InsertChild(d, E(d, "Grid"), 0, "<X/>"));
        d = XamlDocument.Parse("<Window>\n\t<Grid></Grid>\n</Window>");
        Assert.Equal("<Window>\n\t<Grid>\n\t\t<X/>\n\t</Grid>\n</Window>", Structure.InsertChild(d, E(d, "Grid"), 0, "<X/>"));
    }

    [Fact]
    public void InsertsOnItsOwnLineAfterComments()
    {
        var d = XamlDocument.Parse("<Grid>\n    <!-- keep -->\n</Grid>");
        Assert.Equal("<Grid>\n    <!-- keep -->\n    <X/>\n</Grid>", Structure.InsertChild(d, d.Root, 0, "<X/>"));
    }

    [Fact]
    public void ContentGoesAfterPropertyElements()
    {
        var d = XamlDocument.Parse("<Grid>\n  <Grid.RowDefinitions>\n    <RowDefinition/>\n  </Grid.RowDefinitions>\n</Grid>");
        Assert.Equal("<Grid>\n  <Grid.RowDefinitions>\n    <RowDefinition/>\n  </Grid.RowDefinitions>\n  <X/>\n</Grid>", Structure.InsertChild(d, d.Root, 0, "<X/>"));
    }

    [Fact]
    public void ReindentsMultiLinePastesKeepingTheirRelativeIndentation()
    {
        var d = XamlDocument.Parse("<Grid>\n        <A/>\n</Grid>");
        Assert.Equal("<Grid>\n        <A/>\n        <Border>\n          <B/>\n        </Border>\n</Grid>",
            Structure.InsertChild(d, d.Root, 1, "<Border>\n  <B/>\n</Border>"));
    }

    [Fact]
    public void RemovesWholeLinesOrJustTheElement()
    {
        var d = XamlDocument.Parse("<S>\n    <A/>\n    <B>\n        <C/>\n    </B>\n</S>");
        Assert.Equal("<S>\n    <A/>\n</S>", Structure.Remove(d, E(d, "B")));
        d = XamlDocument.Parse("<S><A/><B/></S>");
        Assert.Equal("<S><A/></S>", Structure.Remove(d, E(d, "B")));
    }

    [Fact]
    public void MovesWithinAndBetweenParents()
    {
        const string text = "<W>\n  <S>\n    <A/>\n    <B/>\n    <C/>\n  </S>\n  <T/>\n</W>";
        var d = XamlDocument.Parse(text);
        Assert.Equal("<W>\n  <S>\n    <C/>\n    <A/>\n    <B/>\n  </S>\n  <T/>\n</W>", Structure.Move(d, E(d, "C"), E(d, "S"), 0));
        Assert.Equal("<W>\n  <S>\n    <B/>\n    <C/>\n    <A/>\n  </S>\n  <T/>\n</W>", Structure.Move(d, E(d, "A"), E(d, "S"), 2));
        Assert.Equal("<W>\n  <S>\n    <A/>\n    <C/>\n  </S>\n  <T>\n    <B/>\n  </T>\n</W>", Structure.Move(d, E(d, "B"), E(d, "T"), 0));
        Assert.Throws<XamlEditException>(() => Structure.Move(d, E(d, "S"), E(d, "A"), 0));
    }

    [Fact]
    public void CopiedTextIsDedented()
    {
        var d = XamlDocument.Parse("<S>\n    <B>\n        <C/>\n    </B>\n</S>");
        Assert.Equal("<B>\n    <C/>\n</B>", Structure.ElementText(d, E(d, "B")));
    }

    [Fact]
    public void DiffIsTheSmallestSingleEdit()
    {
        Assert.Equal(new TextEdit(4, 1, "XY"), Structure.Diff("abcdefg", "abcdXYfg"));
        Assert.Equal(new TextEdit(3, 0, ""), Structure.Diff("abc", "abc"));
    }
}
