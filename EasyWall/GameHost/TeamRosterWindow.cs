using System.Windows;
using System.Windows.Controls;

using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;
using TextBox = System.Windows.Controls.TextBox;
using ComboBox = System.Windows.Controls.ComboBox;

namespace EasyWall.GameHost;

public sealed class TeamRosterWindow : Window
{
    private readonly StackPanel _rows = new() { Margin = new Thickness(6) };
    private readonly TextBlock _status = new() { Margin = new Thickness(6), TextWrapping = TextWrapping.Wrap };
    public TeamRosterWindow()
    {
        Title = "Csapattagok szerkesztése – " + MiniGameResultLog.TeamName;
        Width = 580; Height = 620; MinWidth = 440; MinHeight = 350;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new DockPanel { Margin = new Thickness(14) };
        Content = root;
        var header = new StackPanel();
        DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        header.Children.Add(new TextBlock { Text = "Csapat: " + MiniGameResultLog.TeamName, FontSize = 21, FontWeight = FontWeights.Bold });
        header.Children.Add(new TextBlock { Text = "A csapat teljes névsora. A játékban külön pipálhatod ki az éppen részt vevőket.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 12) });
        var footer = new StackPanel();
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        footer.Children.Add(_status);
        var buttons = new WrapPanel();
        footer.Children.Add(buttons);
        var add = new Button { Content = "+ Csapattag hozzáadása", Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(4) };
        add.Click += (_, _) => AddRow("Játékos " + (_rows.Children.Count + 1), _rows.Children.Count);
        buttons.Children.Add(add);
        var save = new Button { Content = "Mentés", Padding = new Thickness(20, 8, 20, 8), Margin = new Thickness(4) };
        save.Click += (_, _) => SaveRoster();
        buttons.Children.Add(save);
        var close = new Button { Content = "Bezárás", Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(4) };
        close.Click += (_, _) => Close();
        buttons.Children.Add(close);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _rows };
        root.Children.Add(scroll);
        foreach (var member in TeamGameProfiles.LoadRoster().Members) AddRow(member.Name, member.Color);
    }
    private void AddRow(string name, int color)
    {
        if (_rows.Children.Count >= 100) { _status.Text = "Legfeljebb 100 csapattag lehet."; return; }
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
        var input = new TextBox { Text = name, Width = 260, MaxLength = 60, Margin = new Thickness(0, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center };
        var colorBox = new ComboBox { Width = 120, Margin = new Thickness(0, 0, 8, 0) };
        for (var i = 0; i < 100; i++) colorBox.Items.Add("Szín " + (i + 1));
        colorBox.SelectedIndex = Math.Clamp(color, 0, 99);
        var remove = new Button { Content = "Törlés", Padding = new Thickness(8, 5, 8, 5) };
        remove.Click += (_, _) => _rows.Children.Remove(row);
        row.Children.Add(input); row.Children.Add(colorBox); row.Children.Add(remove);
        _rows.Children.Add(row);
    }
    private void SaveRoster()
    {
        try
        {
            var roster = new TeamRoster();
            foreach (StackPanel row in _rows.Children)
                roster.Members.Add(new TeamMember { Name = ((TextBox)row.Children[0]).Text.Trim(), Color = ((ComboBox)row.Children[1]).SelectedIndex });
            TeamGameProfiles.SaveRoster(roster);
            _status.Text = "Elmentve: " + TeamGameProfiles.RosterPath;
        }
        catch (Exception ex) { _status.Text = "Mentési hiba: " + ex.Message; }
    }
}
