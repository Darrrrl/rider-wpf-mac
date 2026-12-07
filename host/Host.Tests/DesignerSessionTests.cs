namespace Host.Tests;

/// <summary>M6 check: scripted designer sessions produce exactly the expected XAML.</summary>
public sealed class DesignerSessionTests
{
    private static string Window(string body) => $"""
        <Window x:Class="Hello.MainWindow"
                xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                Title="Designer" Width="400" Height="300">
        {body}
        </Window>
        """;

    private static void Step(string expected, string actual) => Assert.Equal(expected.ReplaceLineEndings("\n"), actual);

    [Fact]
    public void GridSession()
    {
        using var s = new DesignerScript("Hello", Window("""
                <Grid>
                    <!-- keep me -->
                </Grid>
            """));

        s.Do("design/add-element", new { x = 50, y = 40, name = "Button" });
        s.Do("design/add-element", new { x = 200, y = 180, name = "Rectangle" });
        Step(Window("""
                <Grid>
                    <!-- keep me -->
                    <Button Content="Button" HorizontalAlignment="Left" Margin="50,40,0,0" VerticalAlignment="Top"/>
                    <Rectangle Fill="#FFF4F4F5" Stroke="Black" Width="100" Height="100" HorizontalAlignment="Left" Margin="200,180,0,0" VerticalAlignment="Top"/>
                </Grid>
            """), s.Text);

        s.Do("design/move", new { ids = new[] { s.Id("Button") }, dx = 15, dy = 10 });
        s.Do("design/resize", new { id = s.Id("Rectangle"), left = 0, top = 0, right = 20, bottom = 10 });
        Step(Window("""
                <Grid>
                    <!-- keep me -->
                    <Button Content="Button" HorizontalAlignment="Left" Margin="65,50,0,0" VerticalAlignment="Top"/>
                    <Rectangle Fill="#FFF4F4F5" Stroke="Black" Width="120" Height="110" HorizontalAlignment="Left" Margin="200,180,0,0" VerticalAlignment="Top"/>
                </Grid>
            """), s.Text);

        // split the implicit row at y=150: the Rectangle (top 180) moves into the new row and keeps its place
        s.Do("design/grid-split", new { id = s.Id("Grid"), kind = "row", offset = 150 });
        // split at x=100: the Button (65..~110) straddles the line and spans both columns
        s.Do("design/grid-split", new { id = s.Id("Grid"), kind = "column", offset = 100 });
        const string split = """
                <Grid>
                    <!-- keep me -->
                    <Grid.RowDefinitions>
                        <RowDefinition Height="150*"/>
                        <RowDefinition Height="150*"/>
                    </Grid.RowDefinitions>
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="100*"/>
                        <ColumnDefinition Width="300*"/>
                    </Grid.ColumnDefinitions>
                    <Button Content="Button" HorizontalAlignment="Left" Margin="65,50,0,0" VerticalAlignment="Top" Grid.ColumnSpan="2"/>
                    <Rectangle Fill="#FFF4F4F5" Stroke="Black" Width="120" Height="110" HorizontalAlignment="Left" Margin="100,30,0,0" VerticalAlignment="Top" Grid.Row="1" Grid.Column="1"/>
                </Grid>
            """;
        Step(Window(split), s.Text);

        s.Do("design/grid-delete", new { id = s.Id("Grid"), kind = "row", index = 0 });
        var afterDelete = Window("""
                <Grid>
                    <!-- keep me -->
                    <Grid.RowDefinitions>
                        <RowDefinition Height="150*"/>
                    </Grid.RowDefinitions>
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="100*"/>
                        <ColumnDefinition Width="300*"/>
                    </Grid.ColumnDefinitions>
                    <Button Content="Button" HorizontalAlignment="Left" Margin="65,50,0,0" VerticalAlignment="Top" Grid.ColumnSpan="2"/>
                    <Rectangle Fill="#FFF4F4F5" Stroke="Black" Width="120" Height="110" HorizontalAlignment="Left" Margin="100,30,0,0" VerticalAlignment="Top" Grid.Column="1"/>
                </Grid>
            """);
        Step(afterDelete, s.Text);

        // copy + paste appends a duplicate; deleting it restores the text byte for byte
        var copied = s.Copy(s.Id("Button"));
        Assert.Equal("<Button Content=\"Button\" HorizontalAlignment=\"Left\" Margin=\"65,50,0,0\" VerticalAlignment=\"Top\" Grid.ColumnSpan=\"2\"/>", copied);
        s.Do("design/paste", new { targetId = s.Id("Grid"), xaml = copied });
        Assert.Equal(2, DesignerScript.All(s.Tree).Count(n => n["type"]!.GetValue<string>() == "Button"));
        s.Do("design/delete", new { ids = new[] { s.Id("Button", 1) } });
        Step(afterDelete, s.Text);
    }

    [Fact]
    public void StackPanelCanvasAndProjectControls()
    {
        using var s = new DesignerScript("DataGridUserControl", """
            <Window x:Class="DataGridUserControl.MainWindow"
                    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                    Title="Designer" Width="400" Height="300">
                <DockPanel>
                    <StackPanel DockPanel.Dock="Left" Width="150">
                        <TextBlock Text="One" />
                        <TextBlock Text="Two" />
                        <TextBlock Text="Three" />
                    </StackPanel>
                    <Canvas Background="White" />
                </DockPanel>
            </Window>
            """);

        // reorder: drag "Three" above "One"
        var three = s.Node("TextBlock", 2);
        s.Do("design/move", new { ids = new[] { three["id"]!.GetValue<string>() }, dx = 0, dy = -three["y"]!.GetValue<double>() - 1 });
        Assert.Equal(["Three", "One", "Two"], DesignerScript.All(s.Tree).Where(n => n["type"]!.GetValue<string>() == "TextBlock").Select(n => s.Text.Split('\n')[n["line"]!.GetValue<int>() - 1].Trim()[17..^4]));
        // a project control from the toolbox: needs an xmlns, goes between the first two items
        var toolbox = s.Call("design/toolbox", new { }).AsArray().Select(i => i!["name"]!.GetValue<string>()).ToList();
        Assert.Contains("HeaderControl", toolbox);
        Assert.Contains("Button", toolbox);
        var one = s.Node("TextBlock", 1);
        s.Do("design/add-element", new { x = 10, y = one["y"]!.GetValue<double>() + 1, name = "HeaderControl" });
        Assert.Equal((8, 14), s.LastSelection); // the plugin selects the new element
        // canvas: drop, move, resize from the left edge
        var canvas = s.Node("Canvas");
        s.Do("design/add-element", new { x = canvas["x"]!.GetValue<double>() + 30, y = 40, name = "Ellipse" });
        s.Do("design/move", new { ids = new[] { s.Id("Ellipse") }, dx = 5, dy = 5 });
        s.Do("design/resize", new { id = s.Id("Ellipse"), left = -10, top = 0, right = 0, bottom = 0 });

        // multi-select move of two canvas children
        s.Do("design/add-element", new { x = canvas["x"]!.GetValue<double>() + 150, y = 150, name = "Button" });
        s.Do("design/move", new { ids = new[] { s.Id("Ellipse"), s.Id("Button") }, dx = 10, dy = -10 });
        Step("""
            <Window x:Class="DataGridUserControl.MainWindow"
                    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                    Title="Designer" Width="400" Height="300" xmlns:local="clr-namespace:DataGridUserControl">
                <DockPanel>
                    <StackPanel DockPanel.Dock="Left" Width="150">
                        <TextBlock Text="Three" />
                        <local:HeaderControl/>
                        <TextBlock Text="One" />
                        <TextBlock Text="Two" />
                    </StackPanel>
                    <Canvas Background="White">
                        <Ellipse Fill="#FFF4F4F5" Stroke="Black" Width="110" Height="100" Canvas.Left="35" Canvas.Top="35"/>
                        <Button Content="Button" Canvas.Left="160" Canvas.Top="140"/>
                    </Canvas>
                </DockPanel>
            </Window>
            """, s.Text);
    }

    [Fact]
    public void DoubleClickCreatesTheDefaultEventHandler()
    {
        using var s = new DesignerScript("Hello", Window("""
                <StackPanel>
                    <Button x:Name="Save" Content="Save" />
                    <TextBox />
                </StackPanel>
            """));
        var codeBehind = File.ReadAllText(Path.Combine(Repo.Root, "samples", "Hello", "MainWindow.xaml.cs"));

        var r = s.Call("design/default-event", new { text = s.Text, id = s.Id("Button"), codeBehind });
        var xaml = DesignerScript.Apply(s.Text, r["edits"]!.AsArray());
        var cs = DesignerScript.Apply(codeBehind, new System.Text.Json.Nodes.JsonArray(r["codeBehindEdit"]!.DeepClone()));

        Assert.Equal("Save_Click", r["handler"]!.GetValue<string>());
        Assert.Equal(s.Text.Replace("Content=\"Save\" />", "Content=\"Save\" Click=\"Save_Click\" />"), xaml);
        Assert.Equal(codeBehind.Replace("""
                public MainWindow() => InitializeComponent();
            }
            """, """
                public MainWindow() => InitializeComponent();

                private void Save_Click(object sender, System.Windows.RoutedEventArgs e)
                {
                    
                }
            }
            """), cs);
        // the caret goes into the new method body
        var caret = r["caretOffset"]!.GetValue<int>();
        Assert.Equal("        ", cs[(cs.LastIndexOf('\n', caret - 1) + 1)..caret]);

        // second element: Visual Studio's default event, not Loaded
        var t = s.Call("design/default-event", new { text = s.Text, id = s.Id("TextBox"), codeBehind = cs });
        Assert.Equal("TextBox_TextChanged", t["handler"]!.GetValue<string>());
        Assert.Contains("private void TextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)",
            DesignerScript.Apply(cs, new System.Text.Json.Nodes.JsonArray(t["codeBehindEdit"]!.DeepClone())));

        // an existing handler is reused: no edits, caret on the method
        s.Edit(r["edits"]!.AsArray());
        Assert.Equal(xaml, s.Text);
        var again = s.Call("design/default-event", new { text = s.Text, id = s.Id("Button"), codeBehind = cs });
        Assert.Empty(again["edits"]!.AsArray());
        Assert.Equal(cs.IndexOf("Save_Click(", StringComparison.Ordinal), again["caretOffset"]!.GetValue<int>());
    }
}
