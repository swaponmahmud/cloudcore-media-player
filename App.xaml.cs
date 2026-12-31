using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CloudCoreMediaPlayer;

public partial class App : Application
{
    internal bool TestHost { get; init; }
    private PlayerInstance? _instance;
    public static bool IsVerification { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (TestHost) return;
        IsVerification = e.Args is ["--verify-about" or "--verify-home", _];
        if (e.Args is ["--install-media-classes" or "--restore-media-classes"])
        {
            Shutdown(MediaClassInstaller.Run(e.Args[0] == "--install-media-classes"));
            return;
        }
        if (e.Args is ["--choose-defaults"])
        {
            bool opened = FileAssociations.OpenDefaults();
            if (!opened)
                MessageBox.Show("Windows could not open Default apps. Go to Settings > Apps > Default apps, then select Cloud Core Media Player for Music player and Video player.",
                    "Cloud Core Media Player", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown(opened ? 0 : 1);
            return;
        }
        if (!IsVerification)
        {
            OpenPlayer(e.Args);
            return;
        }
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        bool about = e.Args[0] == "--verify-about";
        Window window = about ? new AboutWindow() : new MainWindow();
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -5000;
        window.Top = -5000;
        window.ShowInTaskbar = false;
        window.ShowActivated = false;
        window.Show();
        Dispatcher.InvokeAsync(() =>
        {
            int result = 0;
            try
            {
                window.UpdateLayout();
                if (window is AboutWindow info)
                {
                    var label = info.PublisherLabel;
                    if (!label.IsVisible || label.Text != "Publisher: CloudCoreSoft" ||
                        label.ActualWidth < 100 || label.ActualHeight < 12 ||
                        FileVersionInfo.GetVersionInfo(Environment.ProcessPath!).CompanyName != "CloudCoreSoft")
                        throw new InvalidOperationException("Publisher validation failed.");
                    var version = typeof(AboutWindow).Assembly.GetName().Version!.ToString(3);
                    if (!info.VersionLabel.IsVisible || info.VersionLabel.Text != $"Version {version}" ||
                        info.VersionLabel.Parent is not System.Windows.Controls.Panel header ||
                        header.Children.OfType<System.Windows.Controls.TextBlock>().Count() != 3 ||
                        header.Children.Count != 3)
                        throw new InvalidOperationException("About must show only the product, publisher and version in its header.");
                    if (!info.UpdateButton.IsVisible || (string)info.UpdateButton.Content != "Check for updates" ||
                        info.UpdateButton.ActualWidth < 120 || info.ReleaseLink.NavigateUri.AbsoluteUri != GitHubUpdates.Releases)
                        throw new InvalidOperationException("About update controls are missing.");
                }
                var view = (FrameworkElement)window.Content;
                var target = new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth), (int)Math.Ceiling(view.ActualHeight),
                    96, 96, PixelFormats.Pbgra32);
                target.Render(view);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(target));
                using var file = File.Create(e.Args[1]);
                png.Save(file);
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); result = 1; }
            finally { window.Close(); Shutdown(result); }
        }, DispatcherPriority.ApplicationIdle);
    }

    private void OpenPlayer(string[] args)
    {
        bool chooseSkin = args is ["--skins"];
        var launch = new PlayerLaunch(chooseSkin ? [] : args, Environment.CurrentDirectory, chooseSkin);
        // The integration test uses a separate session with a silent engine,
        // no persistent profile, and an offscreen HWND.
        bool testing = Guid.TryParseExact(Environment.GetEnvironmentVariable("CC_PLAYER_TEST_SESSION"), "N", out var session);
        try
        {
            _instance = new PlayerInstance(testing ? session : null);
            if (!_instance.StartOrForward(launch, !testing))
            {
                Shutdown(0);
                return;
            }
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
        {
            if (!testing)
                MessageBox.Show("CC Player could not receive the request. Check the existing player and try again.",
                    "Cloud Core Media Player", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(2);
            return;
        }
        var player = new MainWindow(testing);
        if (testing)
        {
            player.WindowStartupLocation = WindowStartupLocation.Manual;
            player.Left = player.Top = -5000;
            player.ShowInTaskbar = player.ShowActivated = false;
        }
        void FirstLoad(object sender, RoutedEventArgs e)
        {
            player.Loaded -= FirstLoad;
            if (!player.IsVisible) return;
            player.OpenLaunch(launch, initial: true);
            _instance.Listen(Dispatcher, request => player.OpenLaunch(request));
        }
        player.Loaded += FirstLoad;
        player.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instance?.Dispose();
        base.OnExit(e);
    }
}
