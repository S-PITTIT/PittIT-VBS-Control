using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using PittIT.VbsControl.Services;
using PittIT.VbsControl.ViewModels;

namespace PittIT.VbsControl;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow(AppSettings settings, string? watchMessage)
    {
        InitializeComponent();
        _vm = new MainViewModel(settings, watchMessage);
        DataContext = _vm;
        LoadLogo();
        Loaded += async (_, _) =>
        {
            Log.Info($"{AppInfo.ProductName} {AppInfo.VersionText} gestartet.");
            await _vm.RefreshAsync();
            await _vm.AutoUpdateCheckAsync();
        };
    }

    /// <summary>PittIT-Logo laden – fehlt es im Build, bleibt die Fläche leer.</summary>
    private void LoadLogo()
    {
        try
        {
            var img = new BitmapImage(new Uri("pack://application:,,,/Assets/pittit-logo.png"));
            LogoImage.Source = img;
            LogoInfo.Source = img;
        }
        catch
        {
            var ico = new BitmapImage(new Uri("pack://application:,,,/Assets/VbsControl.ico"));
            LogoImage.Source = ico;
            LogoInfo.Source = ico;
        }
    }

    private void LogBox_TextChanged(object sender, TextChangedEventArgs e) => ((TextBox)sender).ScrollToEnd();
}
