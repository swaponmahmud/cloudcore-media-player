using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Navigation;

namespace CloudCoreMediaPlayer;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        var assembly = typeof(AboutWindow).Assembly;
        ProductLabel.Text = assembly.GetCustomAttribute<AssemblyProductAttribute>()!.Product;
        Title = $"About {ProductLabel.Text}";
        PublisherLabel.Text = $"Publisher: {assembly.GetCustomAttribute<AssemblyCompanyAttribute>()!.Company}";
        VersionLabel.Text = $"Version {assembly.GetName().Version!.ToString(3)}";
        var website = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "Website").Value!;
        WebsiteLink.NavigateUri = new Uri(website, UriKind.Absolute);
        WebsiteLabel.Text = website;

        Shortcuts.ItemsSource = new KeyValuePair<string, string>[]
        {
            new("Space", "Play / pause"), new("Ctrl+O", "Open files"),
            new("←  →", "Seek"),          new("Ctrl+U", "Open stream"),
            new("↑  ↓", "Volume"),        new("Ctrl+L", "Playlist"),
            new("F", "Full screen"),      new("Ctrl+T", "Subtitles")
        };
    }

    private void OpenWebsite(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        if (e.Uri.Scheme != Uri.UriSchemeHttps) return;
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, $"Could not open the browser. Visit {e.Uri.AbsoluteUri}",
                Title, MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void CloseDialog(object sender, RoutedEventArgs e) => Close();
}
