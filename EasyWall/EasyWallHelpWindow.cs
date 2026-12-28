using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace EasyWall;

public sealed class EasyWallHelpWindow : Window
{
    public EasyWallHelpWindow()
    {
        Title = "EasyWall – Telepítési és használati súgó";
        Width = 830; Height = 730; MinWidth = 540; MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Themes/EasyWallDark.xaml", UriKind.Absolute) });
        SetResourceReference(BackgroundProperty, "EasyWall.Background");
        SetResourceReference(ForegroundProperty, "EasyWall.Text");
        var root = new DockPanel { Margin = new Thickness(18) };
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        Button AddButton(string label, Action click)
        {
            var button = new Button { Content = label, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(4) };
            button.SetResourceReference(StyleProperty, "EasyWall.Button");
            button.Click += (_, _) => click();
            buttons.Children.Add(button);
            return button;
        }
        AddButton("USB illesztőprogram mappája", () => OpenFolder(Path.Combine(AppContext.BaseDirectory, "Drivers")));
        AddButton("Adatok mappája", () => OpenFolder(EasyWallPaths.DataRoot));
        AddButton("Bezárás", Close);
        root.Children.Add(buttons);
        var body = new StackPanel();
        root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        void Section(string title, string description)
        {
            body.Children.Add(new TextBlock { Text = title, FontSize = 19, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 5) });
            body.Children.Add(new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 21 });
        }
        Section("1. Telepítés", "Indítsd az EasyWall.exe telepítőt. Az alapértelmezett telepítési mappa C:\\EasyGames, de választhatsz másik írható mappát is. A telepítő elhelyezi az EasyWall és a WallGames programot, a beépített minijátékokat, a csapatokat, a beállításokat, a mentett URL-eket, valamint az illesztőprogramot. Az asztali EasyWall ikonról indítható a program. A telepítő felajánlja a Microsoft WebView2 és Visual C++ futtatókörnyezet telepítését. Programfrissítés előtt zárd be mindkét játékprogramot.");
        Section("2. LiDAR USB illesztőprogram (CP210x)", "Csatlakoztasd a LiDAR USB-adapterét. Az USB illesztőprogram mappájában kattints jobb gombbal az Install-USB-Driver.cmd fájlra, és válaszd a Futtatás rendszergazdaként lehetőséget. Engedélyezd a Windows jóváhagyását. Alternatív megoldás: az Eszközkezelőben keresd az ismeretlen USB/Silicon Labs CP210x eszközt, válaszd az Illesztőprogram frissítése → Illesztőprogramok keresése a számítógépen lehetőséget, majd add meg a Drivers\\CP210x_Universal_Windows_Driver mappát, almappák keresésével. Sikeres telepítés után a Portok (COM és LPT) alatt meg kell jelennie a CP210x USB to UART Bridge eszköznek és a COM portnak. Ha szükséges, húzd ki és csatlakoztasd újra az USB-t.");
        Section("3. Kivetítő és LiDAR beállítása", "Csatlakoztasd a kivetítőt és állítsd a Windows kijelzőmódját Kiterjesztésre (Win+P). Az EasyWall tetején válaszd ki a kivetítő kijelzőjét és a LiDAR-t. Ha nincs eszköz, ellenőrizd a COM portot, majd nyomd meg az Újraindítás gombot. A LiDAR kezelőben ellenőrizheted a mérést, a szűrőket és a szonárt. Válassz mentett kalibrációt vagy végezd el a kalibrálást a kijelölt célpontokkal. A Tesztképernyőn ellenőrizd a találatok helyét. Csak helyes kalibrációval és engedélyezett játék-kattintásokkal továbbít a rendszer LiDAR-találatokat.");
        Section("4. WallGames (Unity) játékok", "Nyomd meg a WallGames indítása gombot a LiDAR sor alatt, vagy válaszd a WallGames játéktípust és az Indítás gombot. Az EasyWall megkeresi/elindítja a mellékelt játékablakot, csatlakozik hozzá, és automatikusan Named Pipe (Unity) kommunikációra áll. A WallGames saját natív, keret nélküli teljes képernyőjén jelenik meg, nem külön tükrözött ablakban. A Unity főmenüjében a Kijelző gombbal válthatsz monitort; a kijelző és a játék aktuális felbontása külön látható. Másik monitorra váltáskor ellenőrizd a hozzá tartozó kalibrációt. A Tesztképernyő az utolsó 30 másodperc találatait X-szel mutatja. Az EasyWall előnézetéről is tesztelheted a találatokat. A Unity főmenüjében válaszd a csapatot és a játékot. A Leállítás az EasyWall által indított játékot szabályosan bezárásra kéri; a külön indított játékot csak leválasztja.");
        Section("5. Egyéb játékok", "Webes: válassz vagy írj be HTTP/HTTPS címet, majd Indítás. Minijáték: válassz a beépített listából. Alkalmazás: válaszd ki a már futó ablakot, majd Kapcsolódás. A kommunikáció módja szükség esetén menet közben is átváltható. A megjelenítés és vetítési geometria beállításait az EasyWallban módosíthatod.");
        Section("6. Csapatok és beállítások", "Telepített változatban a Data mappa tartalmazza a csapatokat (MiniGames\\Teams), az EasyWall beállításait és URL-előzményeit (game-host.json), a kijelzőket és a LiDAR-konfigurációkat. A WallGames ugyanazt a csapatmappát használja. A Data mappáról készíts biztonsági másolatot. Frissítéskor a telepítő nem írja felül a meglévő adatfájlokat. A telepítő tartalmazhatja a csapatok személyes adatait és URL-előzményeket, ezért csak arra jogosult személynek add át.");
        Section("7. Hibaelhárítás", "Ha nem indul el a WallGames, ellenőrizd, hogy a WallGames mappában megtalálható-e a WallGames.exe, UnityPlayer.dll és a WallGames_Data könyvtár. Webes játékhoz szükséges a WebView2, Unityhez a Visual C++ futtatókörnyezet; ezek a Prerequisites mappából is telepíthetők. Ha rossz helyre érkeznek a találatok, ellenőrizd a kijelzőt, a kalibrációt és a vetítési méreteket. Másik fizikai helyszínen mindig ellenőrizd vagy készíts új kalibrációt.");
        Content = root;
        Themes.DarkWindowCaption.Attach(this);
    }

    private static void OpenFolder(string path)
    {
        try
        {
            if (!Directory.Exists(path)) { System.Windows.MessageBox.Show("A mappa még nem létezik:\n" + path, "EasyWall"); return; }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) { System.Windows.MessageBox.Show(ex.Message, "EasyWall"); }
    }
}
