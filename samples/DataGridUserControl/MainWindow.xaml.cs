namespace DataGridUserControl;

public record Person(string Name, int Age, bool Active);

public partial class MainWindow : System.Windows.Window
{
    public MainWindow()
    {
        InitializeComponent();
        People.ItemsSource = new[]
        {
            new Person("Ada", 36, true),
            new Person("Grace", 85, false),
            new Person("Linus", 54, true),
        };
    }
}
