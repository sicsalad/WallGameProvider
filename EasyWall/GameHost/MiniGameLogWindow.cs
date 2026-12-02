using System.IO;
using System.Windows;
using System.Windows.Controls;
namespace EasyWall.GameHost;
public sealed class MiniGameLogWindow : Window
{
    private readonly System.Windows.Controls.TextBox _editor=new(){AcceptsReturn=true,AcceptsTab=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,TextWrapping=TextWrapping.NoWrap,
        FontFamily=new System.Windows.Media.FontFamily("Consolas"),FontSize=14};
    public MiniGameLogWindow()
    {
        Title="EasyWall – Eredménynapló (szerkeszthető)";Width=900;Height=680;MinWidth=500;MinHeight=350;
        var grid=new Grid();grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
        var toolbar=new StackPanel{Orientation=System.Windows.Controls.Orientation.Horizontal,Margin=new Thickness(8)};
        var save=new System.Windows.Controls.Button{Content="Mentés",Padding=new Thickness(16,6,16,6),Margin=new Thickness(0,0,8,0)};
        save.Click+=(_,_)=>{try{Directory.CreateDirectory(Path.GetDirectoryName(MiniGameResultLog.FilePath)!);
            File.WriteAllText(MiniGameResultLog.FilePath,_editor.Text);MessageBox.Show(this,"Napló mentve.","EasyWall");}
            catch(Exception ex){MessageBox.Show(this,ex.Message,"Mentési hiba");}};
        var reload=new System.Windows.Controls.Button{Content="Újratöltés",Padding=new Thickness(16,6,16,6)};
        reload.Click+=(_,_)=>LoadLog();
        toolbar.Children.Add(save);toolbar.Children.Add(reload);
        var path=new TextBlock{Text=MiniGameResultLog.FilePath,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0)};
        toolbar.Children.Add(path);grid.Children.Add(toolbar);
        Grid.SetRow(_editor,1);grid.Children.Add(_editor);Content=grid;LoadLog();
    }
    private void LoadLog()=>_editor.Text=File.Exists(MiniGameResultLog.FilePath)?
        File.ReadAllText(MiniGameResultLog.FilePath):"# EasyWall – Minijáték eredménynapló\n";
}
