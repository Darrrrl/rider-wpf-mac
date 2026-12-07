namespace XamlEdit.Tests;

public class GridAndCodeBehindTests
{
    [Fact]
    public void CreatesRowsFirstThenColumns()
    {
        var d = XamlDocument.Parse("<Grid>\n    <Button/>\n</Grid>");
        var rows = GridTracks.CreateBlock(d, d.Root, TrackKind.Row, ["83*", "140*"]);
        Assert.Equal("<Grid>\n    <Grid.RowDefinitions>\n        <RowDefinition Height=\"83*\"/>\n        <RowDefinition Height=\"140*\"/>\n    </Grid.RowDefinitions>\n    <Button/>\n</Grid>", rows);
        d = XamlDocument.Parse(rows);
        var both = GridTracks.CreateBlock(d, d.Root, TrackKind.Column, ["*", "2*"]);
        Assert.Equal("<Grid>\n    <Grid.RowDefinitions>\n        <RowDefinition Height=\"83*\"/>\n        <RowDefinition Height=\"140*\"/>\n    </Grid.RowDefinitions>\n    <Grid.ColumnDefinitions>\n        <ColumnDefinition Width=\"*\"/>\n        <ColumnDefinition Width=\"2*\"/>\n    </Grid.ColumnDefinitions>\n    <Button/>\n</Grid>", both);
    }

    [Fact]
    public void InsertsResizesAndRemovesDefinitions()
    {
        var d = XamlDocument.Parse("<Grid>\n  <Grid.RowDefinitions>\n    <RowDefinition Height=\"Auto\"/>\n    <RowDefinition/>\n  </Grid.RowDefinitions>\n</Grid>");
        Assert.Equal("<Grid>\n  <Grid.RowDefinitions>\n    <RowDefinition Height=\"Auto\"/>\n    <RowDefinition Height=\"40\"/>\n    <RowDefinition/>\n  </Grid.RowDefinitions>\n</Grid>",
            GridTracks.InsertDefinition(d, d.Root, TrackKind.Row, 1, "40"));
        Assert.Equal("<Grid>\n  <Grid.RowDefinitions>\n    <RowDefinition Height=\"Auto\"/>\n    <RowDefinition Height=\"2*\"/>\n  </Grid.RowDefinitions>\n</Grid>",
            GridTracks.SetSize(d, d.Root, TrackKind.Row, 1, "2*"));
        Assert.Equal("<Grid>\n  <Grid.RowDefinitions>\n    <RowDefinition/>\n  </Grid.RowDefinitions>\n</Grid>", GridTracks.RemoveDefinition(d, d.Root, TrackKind.Row, 0));
        var one = XamlDocument.Parse(GridTracks.RemoveDefinition(d, d.Root, TrackKind.Row, 0));
        Assert.Equal("<Grid>\n</Grid>", GridTracks.RemoveDefinition(one, one.Root, TrackKind.Row, 0));
    }

    private const string Cs = """
        using System.Windows;

        namespace Hello;

        public partial class MainWindow : Window
        {
            public MainWindow()
            {
                InitializeComponent(); // { not a brace
                var s = "}";
            }
        }
        """;

    [Fact]
    public void AddsAHandlerAtTheEndOfTheClass()
    {
        var r = CodeBehind.AddHandler(Cs, "MainWindow", "Button_Click", "System.Windows", "RoutedEventArgs");
        Assert.EndsWith("""
                    var s = "}";
                }

                private void Button_Click(object sender, RoutedEventArgs e)
                {
                    
                }
            }
            """, r.Text);
        Assert.Equal("        ", r.Text[(r.Text.LastIndexOf('\n', r.CaretOffset - 1) + 1)..r.CaretOffset]);
        Assert.True(CodeBehind.HasMethod(r.Text, "Button_Click"));
    }

    [Fact]
    public void QualifiesArgsWhoseNamespaceIsNotImported()
    {
        var r = CodeBehind.AddHandler(Cs, "MainWindow", "List_SelectionChanged", "System.Windows.Controls", "SelectionChangedEventArgs");
        Assert.Contains("private void List_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)", r.Text);
    }

    [Fact]
    public void EmptyClassGetsNoLeadingBlankLine()
    {
        var r = CodeBehind.AddHandler("namespace A\n{\n    class B\n    {\n    }\n}\n", "B", "X_Click", "System.Windows", "RoutedEventArgs");
        Assert.Equal("namespace A\n{\n    class B\n    {\n        private void X_Click(object sender, System.Windows.RoutedEventArgs e)\n        {\n            \n        }\n    }\n}\n", r.Text);
    }
}
