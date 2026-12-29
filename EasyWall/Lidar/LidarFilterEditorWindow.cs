using System.Globalization;
using EasyWall.GameHost;
using System.Windows;
using System.Windows.Threading;
using Wpf = System.Windows.Controls;

namespace EasyWall.Lidar;

/// <summary>A konkrét szűrőtípus paraméterablaka. A caller független szerkesztési példányt ad át;
/// tanuláskor ez az aktuális láncszem, ezért a státuszváltás és a mintaszám élőben látható.
/// Save megtartja, Cancel eldobja ezt a példányt.</summary>
public sealed class LidarFilterEditorWindow : Window
{
    private readonly LidarConfiguredFilter _filter;
    private readonly Wpf.StackPanel _fields = new() { Margin = new Thickness(14) };
    private readonly Wpf.TextBlock _live = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DarkSlateGray, Margin = new Thickness(0, 8, 0, 8) };
    private readonly Wpf.TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Firebrick, Margin = new Thickness(0, 6, 0, 0) };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private Action _apply = () => { };
    private Action? _refreshExtra;
    private readonly Action<LidarCalibrationFilter>? _previewCalibration;

    public LidarFilterEditorWindow(LidarConfiguredFilter filter, Action<LidarCalibrationFilter>? previewCalibration = null)
    {
        _filter = filter;
        _previewCalibration = previewCalibration;
        Title = $"{filter.Name} – konfiguráció";
        Width = 560; Height = 650; MinWidth = 390; MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new Wpf.DockPanel { Margin = new Thickness(6) };
        var buttons = new Wpf.StackPanel { Orientation = Wpf.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(10) };
        var cancel = new Wpf.Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(15, 7, 15, 7), Margin = new Thickness(4) };
        var save = new Wpf.Button { Content = "Save", IsDefault = true, Padding = new Thickness(15, 7, 15, 7), Margin = new Thickness(4) };
        save.Click += (_, _) =>
        {
            if (TryApply()) DialogResult = true;
        };
        buttons.Children.Add(cancel); buttons.Children.Add(save);
        Wpf.DockPanel.SetDock(buttons, Wpf.Dock.Bottom); root.Children.Add(buttons);
        root.Children.Add(new Wpf.ScrollViewer { Content = _fields, VerticalScrollBarVisibility = Wpf.ScrollBarVisibility.Auto });
        Content = root;
        switch (filter)
        {
            case LidarQualityFilter q: BuildQuality(q); break;
            case LidarThresholdFilter t: BuildThreshold(t); break;
            case LidarGeometricThresholdFilter g: BuildGeometricThreshold(g); break;
            case LidarOrientationFilter o: BuildOrientation(o); break;
            case LidarConverterFilter c: BuildConverter(c); break;
            case LidarCutCountFilter k: BuildCutCount(k); break;
            case LidarWindowFilter w: BuildWindow(w); break;
            case LidarCalibrationFilter calibration: BuildCalibration(calibration); break;
            default: throw new NotSupportedException(filter.GetType().Name);
        }
        _fields.Children.Add(_live);
        _fields.Children.Add(_error);
        RefreshLive();
        _timer.Tick += (_, _) => RefreshLive();
        _timer.Start();
        Closed += (_, _) => _timer.Stop();
    }

    private void RefreshLive()
    {
        _live.Text = _filter.Summary();
        _refreshExtra?.Invoke();
    }

    /// <summary>A paraméterek ellenőrzése és alkalmazása a szűrő zárán belül.</summary>
    private bool TryApply()
    {
        try
        {
            _filter.Edit(() => { _apply(); _filter.Validate(); });
            _error.Text = ""; RefreshLive();
            return true;
        }
        catch (Exception ex) { _error.Text = ex.Message; return false; }
    }

    private void Label(string text)
    {
        _fields.Children.Add(new Wpf.TextBlock { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 3) });
    }
    private void Note(string text)
    {
        _fields.Children.Add(new Wpf.TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 5), Foreground = Brushes.DarkSlateGray });
    }
    private Wpf.TextBox Number(string label, double value)
    {
        Label(label);
        var box = new Wpf.TextBox { Text = value.ToString("0.########", CultureInfo.CurrentCulture), Padding = new Thickness(5) };
        _fields.Children.Add(box);
        return box;
    }
    private static double Read(Wpf.TextBox box, string name, double min = double.MinValue, double max = double.MaxValue)
    {
        if ((!double.TryParse(box.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out double value)
            && !double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            || !double.IsFinite(value) || value < min || value > max)
            throw new ArgumentException($"{name}: {min:G} és {max:G} közötti szám szükséges.");
        return value;
    }
    private static int Int(Wpf.TextBox box, string name, int min, int max)
    {
        double value = Read(box, name, min, max);
        if (value != Math.Truncate(value)) throw new ArgumentException($"{name}: egész szám szükséges.");
        return (int)value;
    }

    /// <summary>Közös számmező és két, egymással szinkronizált durva/finom csúszka.
    /// Például 12 m + 0 mm vagy 359° + 9 tizedfok; az elérhető maximumot nem lépi túl.</summary>
    private Wpf.TextBox Pair(string label, double value, int coarseMax, int fineMax, double coarseScale, double fineScale,
        string coarseLabel, string fineLabel, double max, bool angleButtons = false)
    {
        var box = Number(label, value);
        var coarse = new Wpf.Slider { Minimum = 0, Maximum = coarseMax, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(0, 4, 0, 0) };
        var fine = new Wpf.Slider { Minimum = 0, Maximum = fineMax, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(0, 4, 0, 0) };
        _fields.Children.Add(new Wpf.TextBlock { Text = coarseLabel }); _fields.Children.Add(coarse);
        _fields.Children.Add(new Wpf.TextBlock { Text = fineLabel }); _fields.Children.Add(fine);
        bool changing = false;
        void Sync(double v)
        {
            changing = true;
            double whole = Math.Floor(v / coarseScale + 1e-8);
            coarse.Value = whole;
            fine.Value = Math.Round((v - whole * coarseScale) / fineScale);
            box.Text = v.ToString("0.########", CultureInfo.CurrentCulture);
            changing = false;
        }
        void SlidersChanged()
        {
            if (changing) return;
            Sync(Math.Min(max, coarse.Value * coarseScale + fine.Value * fineScale));
        }
        coarse.ValueChanged += (_, _) => SlidersChanged();
        fine.ValueChanged += (_, _) => SlidersChanged();
        box.LostFocus += (_, _) =>
        {
            try { Sync(Read(box, label, 0, max)); } catch (ArgumentException) { }
        };
        Sync(value);
        if (angleButtons)
        {
            var buttons = new Wpf.WrapPanel();
            foreach (int angle in new[] { 0, 90, 180, 270 })
            {
                var button = new Wpf.Button { Content = $"{angle}°", Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(0, 3, 5, 0) };
                button.Click += (_, _) => Sync(angle);
                buttons.Children.Add(button);
            }
            _fields.Children.Add(buttons);
        }
        return box;
    }

    /// <summary>A státusz élőben vált; hibás paramétereknél az előző státusz marad.</summary>
    private Wpf.ComboBox Status<T>(T current, Action<T> setStatus) where T : struct, Enum
    {
        Label("Státusz");
        var combo = new Wpf.ComboBox { ItemsSource = Enum.GetValues<T>(), SelectedItem = current };
        _fields.Children.Add(combo);
        T previous = current;
        bool changing = false;
        combo.SelectionChanged += (_, _) =>
        {
            if (changing || combo.SelectedItem is not T selected) return;
            if (TryApply())
            {
                try { setStatus(selected); previous = selected; RefreshLive(); return; }
                catch (Exception ex) { _error.Text = ex.Message; }
            }
            changing = true; combo.SelectedItem = previous; changing = false;
        };
        return combo;
    }

    private void BuildQuality(LidarQualityFilter f)
    {
        Note("A két szélső érték is elfogadott. Az A1 minőségmezője 0–63.");
        var min = Number("Minimum Quality", f.Minimum);
        var max = Number("Maximum Quality", f.Maximum);
        _apply = () =>
        {
            int a = Int(min, "Minimum", 0, 63), b = Int(max, "Maximum", 0, 63);
            if (a > b) throw new ArgumentException("A minimum nem lehet nagyobb a maximumnál.");
            f.Minimum = a; f.Maximum = b;
        };
    }

    private void BuildGeometricThreshold(LidarGeometricThresholdFilter f)
    {
        Note("Geometriai háttér: valódi XY pontok és rövid összekötő szakaszok. Margin: a kontúrtól vett merőleges / legrövidebb távolság mm-ben. Minimum: külön LiDAR körüli holtsáv (0 = kikapcsolva).");
        var bounds=new Wpf.CheckBox {Content="Geometriai határ a szonáron",IsChecked=f.ShowSonarBounds};
        _fields.Children.Add(bounds);
        bounds.Checked+=(_,_)=>f.Edit(()=>f.ShowSonarBounds=true);
        bounds.Unchecked+=(_,_)=>f.Edit(()=>f.ShowSonarBounds=false);
        var margin=Number("Margin (mm)",f.Margin);
        var minimum=Number("Minimum (mm)",f.MinimumDistanceMm);
        _apply=()=>{f.Margin=Int(margin,"Margin",0,12000);f.MinimumDistanceMm=(float)Read(minimum,"Minimum",0,12000);};
        var status=Status(f.Status,f.SetStatus);
        var restart=new Wpf.Button{Content="Újratanulás – törlés + Collect",Padding=new Thickness(6),Margin=new Thickness(0,8,0,4)};
        restart.Click+=(_,_)=>{try { if(!TryApply()) return; f.RestartLearning();status.SelectedItem=LidarThresholdStatus.Collect;RefreshLive(); }
            catch(Exception ex){_error.Text=ex.Message;}};
        _fields.Children.Add(restart);
        Note("Fehér: mért pont. Narancs: összekötő szakasz. Sárga: belső margin. Cián: igazolt nyitott irány. Ismeretlen irányban nincs kitalált háttér.");
    }

    private void BuildThreshold(LidarThresholdFilter f)
    {
        Note("Collect: háttértanítás. LowerPercentile: a pozitív minták alsó 10%-os percentilise, ellenállóbb a fal távolságának ingadozásával szemben. Stable: megőrzi az adatokat, nem szűr. Active: határ mínusz Margin. Empty: törlés.");
        var showBounds=new Wpf.CheckBox { Content="Tárolt határgörbe a szonáron", IsChecked=f.ShowSonarBounds,
            Margin=new Thickness(0,5,0,5) };
        showBounds.Checked+=(_,_)=>f.Edit(()=>f.ShowSonarBounds=true);
        showBounds.Unchecked+=(_,_)=>f.Edit(()=>f.ShowSonarBounds=false);
        _fields.Children.Add(showBounds);
        Label("Tanulási mód (új tanításhoz)");
        var mode = new Wpf.ComboBox { ItemsSource = Enum.GetValues<LidarThresholdLearningMode>(), SelectedItem = f.LearningMode };
        _fields.Children.Add(mode);
        var coverage=new Wpf.CheckBox { Content="Megfigyelt lefedettség (nincs nagy rés interpoláció)", IsChecked=f.UseObservedCoverage, Margin=new Thickness(0,5,0,5) };
        _fields.Children.Add(coverage);
        Note("A lefedettségi mód újratanulással módosítható. Narancs: interpoláció; nyitott: ismételt 0 mm (nincs háttérvisszatérés); ismeretlen: nincs elegendő adat.");
        var margin = Number("Margin – háttér előtti eltérés (mm)", f.Margin);
        var minDistance = Number("Minimum – LiDAR-tól mért távolság (mm)", f.MinimumDistanceMm);
        Note("A nagyobb Margin több pontot szűr ki a háttér előtt. A Minimum a szenzor körüli holtsáv, nem a háttértől mért távolság.");
        _apply = () =>
        {
            var selected = (LidarThresholdLearningMode)mode.SelectedItem;
            if (selected != f.LearningMode && f.Status == LidarThresholdStatus.Collect)
                throw new ArgumentException("Tanulási módot gyűjtés előtt válts.");
            if ((coverage.IsChecked==true)!=f.UseObservedCoverage && f.Status!=LidarThresholdStatus.Empty)
                throw new ArgumentException("A lefedettségi mód váltásához használd az Újratanulás gombot.");
            int m=Int(margin, "Margin", 0, int.MaxValue);
            float min=(float)Read(minDistance, "Minimum távolság", 0, int.MaxValue);
            f.LearningMode = selected;
            f.UseObservedCoverage=coverage.IsChecked==true;
            f.Margin = m;
            f.MinimumDistanceMm = min;
        };
        var status = Status(f.Status, f.SetStatus);
        var restart = new Wpf.Button { Content="Újratanulás – törlés + Collect", Margin=new Thickness(0,8,0,4), Padding=new Thickness(6) };
        restart.Click += (_,_) =>
        {
            try
            {
                // A kiválasztott módot és paramétereket először ellenőrizzük, csak utána törlünk.
                var selected=(LidarThresholdLearningMode)mode.SelectedItem;
                int m=Int(margin,"Margin",0,int.MaxValue);
                float min=(float)Read(minDistance,"Minimum távolság",0,int.MaxValue);
                f.Edit(() => { f.SetStatus(LidarThresholdStatus.Empty); f.LearningMode=selected; f.UseObservedCoverage=coverage.IsChecked==true; f.Margin=m; f.MinimumDistanceMm=min; f.RestartLearning(); });
                status.SelectedItem=LidarThresholdStatus.Collect;
                _error.Text=""; RefreshLive();
            }
            catch(Exception ex) { _error.Text=ex.Message; }
        };
        _fields.Children.Add(restart);
        Note("Újratanulás után ne érj a mérési területhez! A szonár és a lista élőben frissül. Ha elegendő szög megtanult, válts Active-ra, majd Save.");
        Label("Egyedi háttértávolság módosítása (Stable / Active)");
        var angle=Number("Szög (0–359°)",0);
        var distance=Number("Háttér távolsága (mm)",0);
        var row=new Wpf.WrapPanel();
        void AddAction(string label,Action action)
        {
            var button=new Wpf.Button { Content=label, Margin=new Thickness(0,4,5,4), Padding=new Thickness(8,4,8,4) };
            button.Click += (_,_) => { try { action(); _error.Text=""; RefreshLive(); } catch(Exception ex) { _error.Text=ex.Message; } };
            row.Children.Add(button);
        }
        AddAction("Kiolvasás",() =>
        {
            int a=Int(angle,"Szög",0,359);
            distance.Text=f.GetDistances()[a]?.ToString("0",CultureInfo.CurrentCulture) ?? "";
        });
        AddAction("Beállítás",() =>
        {
            int a=Int(angle,"Szög",0,359), d=Int(distance,"Távolság",1,int.MaxValue);
            if(!TryApply()) throw new ArgumentException(_error.Text); f.SetReference(a,d);
        });
        AddAction("Törlés / pótlás",() => { int a=Int(angle,"Szög",0,359); if(!TryApply()) throw new ArgumentException(_error.Text); f.SetReference(a,null); });
        _fields.Children.Add(row);
        Label("Háttértávolságok (fok: mm; * = interpolált; nyitott vagy ? = ismeretlen)");
        var data = new Wpf.TextBox { IsReadOnly = true, Height = 160, VerticalScrollBarVisibility = Wpf.ScrollBarVisibility.Auto, TextWrapping = TextWrapping.Wrap, FontFamily = new System.Windows.Media.FontFamily("Consolas") };
        _fields.Children.Add(data);
        _refreshExtra = () =>
        {
            string text = "";
            f.Edit(() =>
            {
                var distances = f.GetLearningPreview();
                var open=f.GetOpenAnglesPreview();
                text = string.Join("  ", distances.Select((d, i) => $"{i:000}°:{(open[i]?"nyitott":d?.ToString("0") ?? "?")}{(f.Interpolated[i] ? "*" : "")}"));
            });
            if (data.Text != text) data.Text = text;
        };
    }

    private void BuildOrientation(LidarOrientationFilter f)
    {
        Note("A LiDAR bárhol felszerelhető a kép körül. Forgatás: a kép jobbra irányához igazít; az X/Y tükör a forgatott tengelyekre hat. A nyers poláris mérés nem változik.");
        var automatic=new Wpf.CheckBox { Content="Automatikus tájolás kerületbejárással", IsChecked=f.AutoFromCalibration, Margin=new Thickness(0,5,0,5) };
        _fields.Children.Add(automatic);
        var reverse=new Wpf.CheckBox { Content="Nyers szögirány megfordítása (régi beállítás)", IsChecked=f.ReverseAngle, Margin=new Thickness(0,5,0,5) };
        _fields.Children.Add(reverse);
        var mirrorX=new Wpf.CheckBox { Content="Vízszintes tükrözés (X)", IsChecked=f.MirrorX, Margin=new Thickness(0,5,0,5) };
        var mirrorY=new Wpf.CheckBox { Content="Függőleges tükrözés (Y)", IsChecked=f.MirrorY, Margin=new Thickness(0,5,0,5) };
        _fields.Children.Add(mirrorX); _fields.Children.Add(mirrorY);
        Label("0° iránya (tengelyirányú forgatás)");
        var angle=new Wpf.ComboBox { ItemsSource=new[]{"→  (0°)","↓  (90°)","←  (180°)","↑  (270°)"},
            SelectedIndex=(int)LidarOrientationFilter.CardinalAngle(f.AngleOffset)/90 };
        _fields.Children.Add(angle);
        var x=Number("X eltolás (mm, előjeles)",f.OffsetX);
        var y=Number("Y eltolás (mm, előjeles)",f.OffsetY);
        Note("A tájolás megváltoztatása után új háttértanítás és kalibráció szükséges. A mentett profilfájl nem törlődik.");
        _apply=()=>
        {
            double a=angle.SelectedIndex*90;
            int dx=Int(x,"X",-12000,12000), dy=Int(y,"Y",-12000,12000);
            f.AutoFromCalibration=automatic.IsChecked==true; f.ReverseAngle=reverse.IsChecked==true;
            f.MirrorX=mirrorX.IsChecked==true; f.MirrorY=mirrorY.IsChecked==true;
            f.AngleOffset=a; f.OffsetX=dx; f.OffsetY=dy;
        };
    }

    private void BuildConverter(LidarConverterFilter f)
    {
        Note("GetX1/GetX2/GetY1/GetY2: folyamatos mintavétel (referenciánként az utolsó 1000). Stable: a legnépesebb tolerance-intervallum átlagát rögzíti. Active: számít, de nem szűr. Empty: minden tanult adatot töröl.");
        var tolerance = Number("Tolerance (mm)", f.Tolerance);
        var x1 = Number("refX1", f.RefX1); var x2 = Number("refX2", f.RefX2);
        var y1 = Number("refY1", f.RefY1); var y2 = Number("refY2", f.RefY2);
        _apply = () =>
        {
            int t = Int(tolerance, "Tolerance", 1, int.MaxValue);
            double a = Read(x1, "refX1"), b = Read(x2, "refX2"), c = Read(y1, "refY1"), d = Read(y2, "refY2");
            f.Tolerance = t; f.RefX1 = a; f.RefX2 = b; f.RefY1 = c; f.RefY2 = d;
            if (f.Status == LidarConverterStatus.Stable) f.SetStatus(LidarConverterStatus.Stable);
        };
        Status(f.Status, f.SetStatus);
        Label("Tanulási adatok (beérkezett / tárolt / tanult mm)");
        var counts = new Wpf.TextBlock { TextWrapping = TextWrapping.Wrap, FontFamily = new System.Windows.Media.FontFamily("Consolas") };
        _fields.Children.Add(counts);
        _refreshExtra = () => f.Edit(() =>
        {
            string Row(string name, long count, int buffered, double? learned) => $"{name}: {count} / {buffered} / {learned?.ToString("F2") ?? "–"}";
            counts.Text = string.Join(Environment.NewLine, Row("X1", f.CountX1, f.SamplesX1.Count, f.LearnedX1),
                Row("X2", f.CountX2, f.SamplesX2.Count, f.LearnedX2), Row("Y1", f.CountY1, f.SamplesY1.Count, f.LearnedY1),
                Row("Y2", f.CountY2, f.SamplesY2.Count, f.LearnedY2));
        });
    }

    /// <summary>A már konvertált koordinátákat határoló ablak négy egész mm-es paramétere.
    /// A módosítás csak érvényes tartomány esetén kerül a szerkesztési példányba.</summary>
    private void BuildWindow(LidarWindowFilter f)
    {
        Note("Csak a megadott X és Y tartományon belüli ConvertedX/Y pontokat továbbítja. A határok is elfogadottak; a konvertált koordináta nem változik.");
        var minX = Number("X minimum (mm)", f.MinimumX);
        var maxX = Number("X maximum (mm)", f.MaximumX);
        var minY = Number("Y minimum (mm)", f.MinimumY);
        var maxY = Number("Y maximum (mm)", f.MaximumY);
        _apply = () =>
        {
            const int min = LidarWindowFilter.MinimumLimit, max = LidarWindowFilter.MaximumLimit;
            int x1 = Int(minX, "X minimum", min, max), x2 = Int(maxX, "X maximum", min, max);
            int y1 = Int(minY, "Y minimum", min, max), y2 = Int(maxY, "Y maximum", min, max);
            if (x1 > x2 || y1 > y2) throw new ArgumentException("A minimum egyik tengelyen sem lehet nagyobb a maximumnál.");
            f.MinimumX = x1; f.MaximumX = x2; f.MinimumY = y1; f.MaximumY = y2;
        };
    }

    private void BuildCalibration(LidarCalibrationFilter f)
    {
        Note("Az öt pontos varázsló ugyanazt a szűrőt tölti fel. A négy sarok projektív (szükség esetén affin) leképezést ad, a középpont az ellenőrzéshez kell. A szög és távolság nyers LiDAR-adat; a cél a vászon pixelkoordinátája.");
        var enabled = new Wpf.CheckBox { Content="Kalibráció aktív (játékkoordináta számítása)", IsChecked=f.Enabled, Margin=new Thickness(0,5,0,5) };
        _fields.Children.Add(enabled);
        var width=Number("Referencia szélesség (px)",f.ReferenceWidth);
        var height=Number("Referencia magasság (px)",f.ReferenceHeight);
        Note("Kijelző: "+(f.DisplayId ?? "nincs társítva")+" | Eltolás: "+f.ProjectionOffsetX+", "+f.ProjectionOffsetY);
        var rebind=new Wpf.CheckBox { Content="Társítás az aktuális vetítéshez (Save)", Margin=new Thickness(0,5,0,5) };
        _fields.Children.Add(rebind);
        Note("A fizikai pontok betanításához használható a főablak ötpontos varázslója; itt ugyanazok a mérések kézzel is módosíthatók.");
        Label("Öt referencia mérés");
        var table=new Wpf.Grid();
        foreach (var size in new[]{1.35,1.0,1.0,1.0,1.0})
            table.ColumnDefinitions.Add(new Wpf.ColumnDefinition { Width=new GridLength(size,GridUnitType.Star) });
        for (int i=0;i<6;i++) table.RowDefinitions.Add(new Wpf.RowDefinition { Height=GridLength.Auto });
        void Cell(UIElement element,int row,int col)
        { Wpf.Grid.SetRow(element,row); Wpf.Grid.SetColumn(element,col); table.Children.Add(element); }
        var headers=new[]{"Pont","Szög °","Táv mm","X px","Y px"};
        for (int j=0;j<5;j++) Cell(new Wpf.TextBlock { Text=headers[j], FontWeight=FontWeights.SemiBold, Margin=new Thickness(2) },0,j);
        var names=new[]{"Bal felső","Jobb felső","Jobb alsó","Bal alsó","Közép"};
        var old=f.Points;
        var boxes=new Wpf.TextBox[5,4];
        for (int i=0;i<5;i++)
        {
            Cell(new Wpf.TextBlock { Text=names[i], VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(2) },i+1,0);
            var point=old.Length==5 ? old[i] : new CalibrationMeasurement(i+1,
                f.ReferenceWidth*(i == 4 ? .5 : i is 0 or 3 ? .07 : .93),
                f.ReferenceHeight*(i == 4 ? .5 : i is 0 or 1 ? .07 : .93),0,0,0);
            double[] values=[point.Angle,point.Distance,point.ScreenX,point.ScreenY];
            for (int j=0;j<4;j++)
            {
                var box=new Wpf.TextBox { Text=values[j].ToString("0.########",CultureInfo.CurrentCulture), Padding=new Thickness(3), Margin=new Thickness(2) };
                boxes[i,j]=box; Cell(box,i+1,j+1);
            }
        }
        _fields.Children.Add(table);
        _apply=() =>
        {
            int w=Int(width,"Szélesség",1,100000), h=Int(height,"Magasság",1,100000);
            var points=new CalibrationMeasurement[5];
            for(int i=0;i<5;i++)
                points[i]=new CalibrationMeasurement(i+1,Read(boxes[i,2],names[i]+" X"),Read(boxes[i,3],names[i]+" Y"),
                    (float)Read(boxes[i,0],names[i]+" szög",0,360),(float)Read(boxes[i,1],names[i]+" távolság",0,1000000),
                    old.Length==5 ? old[i].Samples : 0);
            f.ReferenceWidth=w; f.ReferenceHeight=h; f.Points=points; f.Enabled=enabled.IsChecked==true;
            if (rebind.IsChecked==true) { f.DisplayId=null; f.DisplayOrientationDegrees=null; }
        };
        var check=new Wpf.Button { Content=_previewCalibration is null ? "Ellenőrzés / számítás" : "Ellenőrzés / élő szonár előnézet", Margin=new Thickness(0,8,0,4), Padding=new Thickness(6) };
        check.Click+=(_,_)=>
        {
            if (!TryApply()) return;
            try
            {
                _previewCalibration?.Invoke(f);
                _error.Text="";
            }
            catch (Exception ex) { _error.Text=ex.Message; }
        };
        _fields.Children.Add(check);
        var errors=new Wpf.TextBlock { TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,4,0,4) };
        _fields.Children.Add(errors);
        _refreshExtra=()=> errors.Text=f.MaxErrorPixels is double max && f.CenterErrorPixels is double center
            ? $"Leképezés: {f.Mode} · középhiba: {center:0.0} px · max. referenciahiba: {max:0.0} px"
            : "Még nincs érvényes leképezés.";
        Note("Az élő előnézet a szonáron a valódi szűrőlánc eredményét és az öt referenciahelyet mutatja. A játékbemenet szerkesztés alatt szünetel. Save megtartja az érvényes módosítást, Cancel az eredeti beállítást állítja vissza. A fájlba mentés a kezelő felső mentés gombjával történik.");
    }

    private void BuildCutCount(LidarCutCountFilter f)
    {
        Note("Legfeljebb 100 találati csoport. A megadott távolságon belül az utolsó elfogadott pont időpontjától számítja a tiltási időt; a továbbított koordináta nem változik.");
        var distance = Number("max_distance (mm)", f.MaxDistance);
        var time = Number("max_time_diff (másodperc)", f.MaxTimeDiff);
        _apply = () =>
        {
            int d = Int(distance, "Távolság", 0, int.MaxValue);
            double t = Read(time, "Idő", 0, double.MaxValue);
            f.MaxDistance = d; f.MaxTimeDiff = t;
        };
    }
}
