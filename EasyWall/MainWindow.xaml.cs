using System.Windows;
using System.Windows.Controls;
using EasyWall.RPLIDAR;

namespace EasyWall;

public partial class MainWindow : Window
{
    private readonly IRplidarDeviceDiscovery _discovery = new WindowsRplidarDeviceDiscovery();

    public MainWindow() => InitializeComponent();

    private async void ScanButton_Click(object sender, RoutedEventArgs e)
    {
        ScanButton.IsEnabled = false;
        StatusText.Text = "USB-soros eszközök és RPLIDAR keresése...";
        DevicesListBox.ItemsSource = null;
        try
        {
            var devices = await _discovery.DiscoverAsync();
            DevicesListBox.ItemsSource = devices;
            StatusText.Text = devices.Count == 0
                ? "Nem található COM-portos eszköz. Ellenőrizd az USB-kábelt és a drivert."
                : $"{devices.Count} COM-portos eszköz; {devices.Count(d => d.Info is not null)} igazolt RPLIDAR. Kattintás: adatok másolása.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "A keresés sikertelen.";
            MessageBox.Show(this, ex.Message, "RPLIDAR keresési hiba",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { ScanButton.IsEnabled = true; }
    }

    private void DevicesListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DevicesListBox.SelectedItem is not RplidarDevice device) return;
        try
        {
            Clipboard.SetText(device.Details);
            StatusText.Text = $"{device.PortName} adatai a vágólapra másolva.";
        }
        catch (System.Runtime.InteropServices.ExternalException ex)
        {
            StatusText.Text = $"Nem sikerült a vágólapra másolni: {ex.Message}";
        }
        finally { DevicesListBox.SelectedIndex = -1; }
    }
}
