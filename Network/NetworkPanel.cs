using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CloudCoreMediaPlayer;

internal sealed class NetworkPanel : Window
{
    private readonly StackPanel _content = new() { Margin = new Thickness(24, 18, 24, 22) };
    internal NetworkPanel(Window owner, string title, string description)
    {
        Title = "CC Player   ·   " + title;
        Owner = owner;
        Style = (Style)FindResource("BaseWindow");
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = 520;
        MinWidth = 360;
        SizeToContent = SizeToContent.Height;
        MaxHeight = Math.Max(380, SystemParameters.WorkArea.Height - 70);
        Content = new ScrollViewer { Content = _content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var heading = Note(title);
        heading.FontWeight = FontWeights.SemiBold;
        heading.FontSize = 21;
        heading.Foreground = (Brush)FindResource("Ink");
        Note(description);
    }

    internal TextBlock Note(string text = "")
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 7),
            Foreground = (Brush)FindResource("Muted") };
        _content.Children.Add(block);
        return block;
    }

    internal T Field<T>(string label, T element) where T : Control
    {
        if (label != "") Note(label).Foreground = (Brush)FindResource("Ink");
        element.Padding = new Thickness(6);
        element.MinHeight = 32;
        element.Margin = new Thickness(0, 0, 0, 7);
        System.Windows.Automation.AutomationProperties.SetName(element, label);
        _content.Children.Add(element);
        return element;
    }

    internal WrapPanel Actions()
    {
        var panel = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
        _content.Children.Add(panel);
        return panel;
    }

    internal static Button Command(Panel row, string text, Action? click = null, bool primary = false)
    {
        var button = new Button { Content = text, Margin = new Thickness(0, 0, 7, 7),
            Style = (Style)Application.Current.FindResource(primary ? "Action" : "Secondary") };
        if (click != null) button.Click += (_, _) => click();
        row.Children.Add(button);
        return button;
    }
}
