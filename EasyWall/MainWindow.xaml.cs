using System.Windows;
using EasyWall.RPLIDAR;

namespace EasyWall;

public partial class MainWindow : Window
{
    private readonly IRplidarDeviceDiscovery _discovery = new WindowsRplidarDeviceDiscovery();

    public MainWindow() => InitializeComponent();

    private async void ScanButton_Click(object sender, RoutedEventArgs e)
    {
        ScanButton.IsEnabled = false;
        StatusText.Text = "USB-soros eszközök keresése...";
        DevicesListBox.ItemsSource = null;
        try
        {
            var devices = await _discovery.DiscoverAsync();
            DevicesListBox.ItemsSource = devices;
            StatusText.Text = devices.Count == 0
                ? "Nem található COM-portos eszköz. Ellenőrizd az USB-kábelt és a drivert."
                : $"{devices.Count} COM-portos eszköz található. A LiDAR azonosításához később protokollteszt kell.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "A keresés sikertelen.";
            MessageBox.Show(this, ex.Message, "RPLIDAR keresési hiba",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            ScanButton.IsEnabled = true;
        }
    }
}
