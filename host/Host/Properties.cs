using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using XamlEdit;

namespace Host;

/// <summary>The curated property list of the Properties panel (layout, appearance, text, common), per live element.</summary>
public static class Properties
{
    private static readonly (string Category, string[] Names)[] Catalog =
    [
        ("Common", ["Name", "Style", "IsEnabled", "ToolTip", "DataContext"]),
        ("Layout", ["Width", "Height", "MinWidth", "MinHeight", "MaxWidth", "MaxHeight", "Margin", "Padding",
                    "HorizontalAlignment", "VerticalAlignment", "HorizontalContentAlignment", "VerticalContentAlignment", "Orientation",
                    "Grid.Row", "Grid.Column", "Grid.RowSpan", "Grid.ColumnSpan", "DockPanel.Dock", "Canvas.Left", "Canvas.Top"]),
        ("Appearance", ["Background", "Foreground", "BorderBrush", "BorderThickness", "Fill", "Stroke", "Opacity", "Visibility"]),
        ("Text", ["Text", "Content", "Header", "Title", "FontFamily", "FontSize", "FontWeight", "FontStyle", "TextWrapping", "TextAlignment"]),
        ("Data", ["ItemsSource", "SelectedItem", "Command", "IsChecked"]),
    ];

    private static readonly Dictionary<string, Type> AttachedOwners = new()
    {
        ["Grid"] = typeof(Grid), ["DockPanel"] = typeof(DockPanel), ["Canvas"] = typeof(Canvas),
    };

    public static List<PropertyItem> For(UIElement element, XamlElement? source)
    {
        var parent = VisualTreeHelper.GetParent(element) as UIElement;
        var logicalParent = (element as FrameworkElement)?.Parent;
        var items = new List<PropertyItem>();
        foreach (var (category, names) in Catalog)
        foreach (var name in names)
        {
            var dp = Resolve(name, element, logicalParent ?? parent);
            if (dp is null) continue;
            var xaml = name == "Name"
                ? (source?.Attribute("x:Name") ?? source?.Attribute("Name"))?.RawValue
                : source?.Attribute(name)?.RawValue;
            var value = element.GetValue(dp);
            var type = dp.PropertyType;
            var choices = type.IsEnum ? Enum.GetNames(type) : type == typeof(bool) || type == typeof(bool?) ? ["True", "False"] : null;
            items.Add(new PropertyItem(name, category, xaml is null ? null : XamlEditor.Unescape(xaml), Format(value, dp), Kind(type), choices));
        }
        return items;
    }

    /// <summary>Attached layout properties only appear inside the panel they belong to.</summary>
    private static DependencyProperty? Resolve(string name, UIElement element, DependencyObject? parent)
    {
        var dot = name.IndexOf('.');
        if (dot > 0)
        {
            var owner = AttachedOwners[name[..dot]];
            if (parent is null || !owner.IsInstanceOfType(parent)) return null;
            return DependencyPropertyDescriptor.FromName(name[(dot + 1)..], owner, element.GetType(), true)?.DependencyProperty;
        }
        if (name == "Name") return FrameworkElement.NameProperty is var n && element is FrameworkElement ? n : null;
        return DependencyPropertyDescriptor.FromName(name, element.GetType(), element.GetType())?.DependencyProperty;
    }

    private static string? Format(object? value, DependencyProperty dp) => value switch
    {
        null => null,
        double d when double.IsNaN(d) => "Auto",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ when TypeDescriptor.GetConverter(dp.PropertyType) is { } c && c.CanConvertTo(typeof(string)) =>
            SafeConvert(c, value) ?? value.ToString(),
        _ => value.ToString(),
    };

    private static string? SafeConvert(TypeConverter c, object value)
    {
        try { return c.ConvertToInvariantString(value); } catch { return null; }
    }

    private static string Kind(Type t) =>
        t.IsEnum ? "Enum" :
        t == typeof(bool) || t == typeof(bool?) ? "Boolean" :
        t == typeof(double) || t == typeof(int) ? "Number" :
        typeof(Brush).IsAssignableFrom(t) ? "Brush" :
        t == typeof(Thickness) ? "Thickness" :
        t == typeof(string) || t == typeof(object) ? "Text" : "Other";
}
