using System.Windows;

namespace EasyWall;

public partial class LauncherWindow : Window
{
    public LauncherWindow() => InitializeComponent();
    private void OpenLidar_Click(object sender, RoutedEventArgs e) => new Lidar.LidarWindow { Owner = this }.Show();
    private void OpenGame_Click(object sender, RoutedEventArgs e) => new GameHostWindow { Owner = this }.Show();
}
