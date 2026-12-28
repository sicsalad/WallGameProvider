using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Wpf = System.Windows.Controls;

internal static class ThemeSmokeTests
{
    /// <summary>A tényleges témát a Windows WPF motorjával töltjük be, nem csak XML-ként.
    /// A tesztnek nincs szüksége LiDAR-ra, játékra vagy megjelenített ablakra.</summary>
    internal static void Run()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { CheckTheme(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
        Console.WriteLine("OK EasyWall dark WPF templates, editable ComboBox and vector standby artwork");
    }

    private static ResourceDictionary Load(string file)
    {
        using var stream = System.IO.File.OpenRead(System.IO.Path.Combine(AppContext.BaseDirectory, "Themes", file));
        return (ResourceDictionary)XamlReader.Load(stream);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Theme: " + message);
    }

    private static void CheckTheme()
    {
        var theme = Load("EasyWallDark.xaml");
        var art = Load("EasyWallArtwork.xaml");
        var root = new Wpf.StackPanel { Width = 480 };
        root.Resources.MergedDictionaries.Add(theme);
        root.Resources.MergedDictionaries.Add(art);

        var button = new Wpf.Button { Content = "Indítás", Style = (Style)theme["EasyWall.PrimaryButton"] };
        var editable = new Wpf.ComboBox { IsEditable = true, Text = "https://example.test", Style = (Style)theme["EasyWall.ComboBox"] };
        var list = new Wpf.ComboBox { Style = (Style)theme["EasyWall.ComboBox"] };
        list.Items.Add("Minijáték");
        list.Items.Add("Webes");
        list.SelectedIndex = 0;
        var input = new Wpf.TextBox { Text = "100", Style = (Style)theme["EasyWall.TextBox"] };
        var check = new Wpf.CheckBox { Content = "Megjelenítés", IsChecked = true };
        var radio = new Wpf.RadioButton { Content = "Normál", IsChecked = true };
        var group = new Wpf.GroupBox { Header = "Játék-előnézet", Content = new Wpf.Image
        {
            Source = (DrawingImage)art["EasyWall.StandbyArtwork"], Width = 400, Height = 176
        }};
        foreach (var control in new UIElement[] { button, editable, list, input, check, radio, group })
            root.Children.Add(control);
        root.Measure(new System.Windows.Size(480, 360));
        root.Arrange(new Rect(0, 0, 480, 360));
        root.UpdateLayout();
        foreach (var control in new Wpf.Control[] { button, editable, list, input, check, radio, group })
            control.ApplyTemplate();

        Check(button.Background is SolidColorBrush brush && brush.Color == System.Windows.Media.Color.FromRgb(0x35, 0xCB, 0xD0), "primary colors");
        Check(editable.Template.FindName("PART_EditableTextBox", editable) is Wpf.TextBox editor
            && editor.Visibility == Visibility.Visible && editor.Text == editable.Text, "editable ComboBox text");
        editable.Text = "Új csapat";
        Check(((Wpf.TextBox)editable.Template.FindName("PART_EditableTextBox", editable)).Text == "Új csapat", "editable control update");
        Check(editable.Template.FindName("PART_Popup", editable) is Wpf.Primitives.Popup
            && list.Template.FindName("PART_Popup", list) is Wpf.Primitives.Popup, "dropdown popup part");
        Check(list.SelectedIndex == 0 && list.SelectedItem is "Minijáték", "non-editable dropdown selection");
        Check(input.Template.FindName("PART_ContentHost", input) is Wpf.ScrollViewer, "TextBox content host");
        Check(check.Template.FindName("Check", check) is System.Windows.Shapes.Path { Visibility: Visibility.Visible }, "checked indicator");
        Check(radio.Template.FindName("Dot", radio) is System.Windows.Shapes.Ellipse { Visibility: Visibility.Visible }, "radio indicator");
        Check(group.Content is Wpf.Image { Source: DrawingImage image } && image.Width > 0 && image.Height > 0, "vector image bounds");

        // A WPF renderelő ténylegesen végigjárja a vezérlősablonokat és a vektor-geometriákat.
        var bitmap = new RenderTargetBitmap(480, 360, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        Check(bitmap.PixelWidth == 480 && bitmap.PixelHeight == 360, "offscreen render");
    }
}
