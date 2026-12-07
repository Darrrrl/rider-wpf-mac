using System.Windows;

namespace DataGridUserControl;

public partial class HeaderControl : System.Windows.Controls.UserControl
{
    public static readonly DependencyProperty CaptionProperty =
        DependencyProperty.Register(nameof(Caption), typeof(string), typeof(HeaderControl), new PropertyMetadata(""));

    public HeaderControl() => InitializeComponent();

    public string Caption
    {
        get => (string)GetValue(CaptionProperty);
        set => SetValue(CaptionProperty, value);
    }
}
