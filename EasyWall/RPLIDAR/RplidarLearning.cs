using System.IO;
using System.Text.Json;

namespace EasyWall.RPLIDAR;

/// <summary>
/// Egy elfogadott előtér-eltérés adatai. A távolságok és különbségek milliméterben, a szög fokban értendők; az opcionális XY-t a vezérlő számolja.
/// </summary>
/// <param name="angleDegrees">A korrigált mérési szög fokban.</param>
/// <param name="distanceMillimeters">A mért előtér-távolság milliméterben.</param>
/// <param name="referenceDistanceMillimeters">A szűréshez felhasznált effektív referenciatávolság milliméterben.</param>
/// <param name="differenceMillimeters">Az aktuális távolság és referencia előjeles különbsége.</param>
/// <param name="differencePercent">Az előjeles különbség százalékban a referencia viszonylatában.</param>
public sealed class RplidarDeviationEventArgs(
    float angleDegrees, float distanceMillimeters, float referenceDistanceMillimeters,
    float differenceMillimeters, float differencePercent) : EventArgs
{
    /// <summary>
    /// A mérés korrigált, LiDAR-középponthoz viszonyított szöge fokban.
    /// </summary>
    public float AngleDegrees { get; } = angleDegrees;
    /// <summary>
    /// Az előtérben érzékelt objektum mért távolsága a LiDAR-tól.
    /// </summary>
    public float DistanceMillimeters { get; } = distanceMillimeters;
    /// <summary>
    /// Az adott szöghöz felhasznált háttértávolság, a téglalap sugár menti kilépési pontjával szükség esetén korlátozva.
    /// </summary>
    public float ReferenceDistanceMillimeters { get; } = referenceDistanceMillimeters;
    /// <summary>
    /// Az aktuális távolság mínusz a referencia; a referencia előtt lévő objektum esetén negatív.
    /// </summary>
    public float DifferenceMillimeters { get; } = differenceMillimeters;
    /// <summary>
    /// Az előjeles különbség a referenciatávolsághoz viszonyítva, százalékban.
    /// </summary>
    public float DifferencePercent { get; } = differencePercent;
    /// <summary>
    /// A választható kézi affin XY-kalibrációval számolt X koordináta a felhasználó egységében; ennek hiányában null.
    /// </summary>
    public double? X { get; init; }
    /// <summary>
    /// A választható kézi affin XY-kalibrációval számolt Y koordináta a felhasználó egységében; ennek hiányában null.
    /// </summary>
    public double? Y { get; init; }
}

/// <summary>
/// A sorozatszámhoz, szögirányhoz és szögeltoláshoz kötött, 360 darab milliméteres, esetleg null referenciaértéket tartalmazó JSON-adatmodell.
/// </summary>
/// <param name="SerialNumber">A fizikai eszköz sorozatszáma.</param>
/// <param name="AngleDirection">A szög irányának szorzója (+1 vagy -1).</param>
/// <param name="AngleOffsetDegrees">A szögkorrekció fokban.</param>
/// <param name="DistancesMillimeters">360 darab szögenkénti háttértávolság; null jelzi a hiányzó értéket.</param>
public sealed record RplidarLearnedProfile(
    string SerialNumber, int AngleDirection, float AngleOffsetDegrees,
    float?[] DistancesMillimeters);

/// <summary>Az üres környezet 360 darab, egyfokos távolságrekeszét tanítja, a hiányzó irányokat körkörös interpolációval tölti ki, és szűri az élő méréseket.</summary>
public sealed class RplidarLearning
{
    /// <summary>
    /// A háttérszálas mintagyűjtés, referencia, számlálók és beállítások szinkronizálási zárolása.
    /// </summary>
    private readonly object _sync = new();
    /// <summary>
    /// Fokonként külön mintalista (360 rekesz); tanításkor rekeszenként legfeljebb 256 távolságot gyűjtünk.
    /// </summary>
    private readonly List<float>[] _learningSamples = Enumerable.Range(0, 360).Select(_ => new List<float>(128)).ToArray();
    /// <summary>
    /// A kész tanult háttértávolságok 360 elemű tömbje; null, ha az adott fokhoz nincs mért vagy interpolált referencia.
    /// </summary>
    private readonly float?[] _reference = new float?[360];
    /// <summary>
    /// Igaz, amikor háttérmintákat gyűjtünk; ilyenkor nem keletkezik eltérésesemény.
    /// </summary>
    private bool _learning;
    /// <summary>
    /// Az utoljára befejezett tanítás során legalább három mintával rendelkező szögrekeszek száma, még interpoláció előtt.
    /// </summary>
    private int _measuredAngleCount;
    /// <summary>
    /// Megőrzött százalékos küszöbérték (alapérték 5); a jelenlegi Process találati feltételében nem szerepel.
    /// </summary>
    private float _thresholdPercent = 5f;
    /// <summary>
    /// A legkisebb megengedett mért távolság (alapérték 150 mm), és a háttérhez képest minimális közeledés (alapérték 40 mm).
    /// </summary>
    private float _minimumDistanceMm = 150f, _deviationThresholdMm = 40f;
    /// <summary>
    /// Az ennél közelebbi mérések kiszűrésére szolgáló határ; 0 és 1000 mm közötti véges érték.
    /// </summary>
    public float MinimumDistanceMm { get { lock (_sync) return _minimumDistanceMm; } set { if (!float.IsFinite(value) || value < 0 || value > 1000) throw new ArgumentOutOfRangeException(nameof(value)); lock (_sync) _minimumDistanceMm = value; } }
    /// <summary>
    /// A háttérreferenciához képest megkövetelt minimális távolságcsökkenés; 0 és 1000 mm közötti véges érték.
    /// </summary>
    public float DeviationThresholdMm { get { lock (_sync) return _deviationThresholdMm; } set { if (!float.IsFinite(value) || value < 0 || value > 1000) throw new ArgumentOutOfRangeException(nameof(value)); lock (_sync) _deviationThresholdMm = value; } }
    /// <summary>
    /// A téglalapos ellenőrzés során a LiDAR XY koordinátákon alkalmazott elforgatás fokban.
    /// </summary>
    private int _rotationDegrees;
    /// <summary>
    /// A forgatás után alkalmazandó két tengelyenkénti tükrözési kapcsoló (X és Y).
    /// </summary>
    private bool _mirrorX, _mirrorY;
    /// <summary>
    /// Az érzékelési keret koordinátarendszerét állítja be; először 0/90/180/270 fokos forgatás történik, majd opcionális X/Y előjelváltás.
    /// </summary>
    public void SetOrientation(int rotationDegrees, bool mirrorX, bool mirrorY)
    {
        if (rotationDegrees is not (0 or 90 or 180 or 270)) throw new ArgumentOutOfRangeException(nameof(rotationDegrees));
        lock (_sync) { _rotationDegrees = rotationDegrees; _mirrorX = mirrorX; _mirrorY = mirrorY; }
    }
    /// <summary>
    /// A négy előjeles, milliméterben megadott érzékelési határ a szenzor origójához képest; az alapértékek ±6000 mm-es tartományt alkotnak.
    /// </summary>
    private float _leftLimit = -6000, _rightLimit = 6000, _topLimit = 6000, _bottomLimit = -6000;
    /// <summary>
    /// A téglalap négy határát állítja be −10000 és +10000 mm között. A Process minimum/maximum szerint rendezi a szemközti értékeket, így a doboz eltolható.
    /// </summary>
    public void SetBoxLimits(float left, float right, float top, float bottom)
    {
        if (new[] { left, right, top, bottom }.Any(v => !float.IsFinite(v) || v < -10000 || v > 10000))
            throw new ArgumentOutOfRangeException(nameof(left));
        lock (_sync) { _leftLimit = left; _rightLimit = right; _topLimit = top; _bottomLimit = bottom; }
    }

    /// <summary>
    /// Zárolva lekéri, hogy folyik-e háttérbetanítás.
    /// </summary>
    public bool IsLearning { get { lock (_sync) return _learning; } }
    /// <summary>
    /// Az előző tanítás során közvetlenül mért rekeszek száma, az interpolált rekeszek nélkül.
    /// </summary>
    public int MeasuredAngleCount { get { lock (_sync) return _measuredAngleCount; } }
    /// <summary>
    /// A kész referencia nem üres rekeszeinek száma, az interpoláltakkal együtt.
    /// </summary>
    public int LearnedAngleCount { get { lock (_sync) return _reference.Count(v => v.HasValue); } }
    /// <summary>
    /// Tárolt százalékos beállítás (0 felett, legfeljebb 100); a szűrő jelenleg az abszolút milliméteres küszöböt használja.
    /// </summary>
    public float ThresholdPercent
    {
        get { lock (_sync) return _thresholdPercent; }
        set
        {
            if (!float.IsFinite(value) || value <= 0 || value > 100)
                throw new ArgumentOutOfRangeException(nameof(value), "Threshold must be > 0 and <= 100 percent.");
            lock (_sync) _thresholdPercent = value;
        }
    }

    /// <summary>
    /// Új betanítást indít, minden korábbi mintát és referenciaértéket töröl, majd gyűjtési módba vált.
    /// </summary>
    public void Begin()
    {
        lock (_sync)
        {
            foreach (var samples in _learningSamples) samples.Clear();
            Array.Clear(_reference); // Az új tanítás ne keverje a régi háttérreferenciát a mostani mérésekkel.
            _measuredAngleCount = 0;
            _learning = true;
        }
    }

    /// <summary>
    /// Lezárja az aktív tanítást. Legalább három mintánál rendezés után a középső (páros elemszámnál felső középső) értéket választja, megszámolja a ténylegesen mért rekeszeket, majd körkörösen interpolálja a hiányokat.
    /// </summary>
    public void Finish()
    {
        lock (_sync)
        {
            if (!_learning) return;
            _learning = false;
            Array.Clear(_reference);
            for (var i = 0; i < 360; i++)
            {
                var samples = _learningSamples[i];
                if (samples.Count < 3) continue;
                samples.Sort();
                // A középső érték csökkenti a rövid ideig jelentkező közeli és távoli visszaverődések hatását.
                // A maximum vagy 90. percentilis üres térben is hamis előtér-találatokat okozhatna.
                _reference[i] = samples[samples.Count / 2];
                samples.Clear();
            }
            _measuredAngleCount = _reference.Count(v => v.HasValue);
            FillCircularGaps(_reference);
        }
    }

    /// <summary>A hiányzó rekeszeket a két szomszédos mért irány közötti lineáris interpolációval tölti ki, a 359°–0° átmenetet is kezelve. Kettőnél kevesebb ismert rekesznél nem becsül.</summary>
    private static void FillCircularGaps(float?[] values)
    {
        var known = Enumerable.Range(0, 360).Where(i => values[i] is > 0).ToArray();
        if (known.Length < 2) return;
        for (var k = 0; k < known.Length; k++)
        {
            var start = known[k];
            var end = known[(k + 1) % known.Length];
            var span = (end - start + 360) % 360;
            if (span == 0) continue;
            var a = values[start]!.Value;
            var b = values[end]!.Value;
            for (var step = 1; step < span; step++)
                values[(start + step) % 360] = a + (b - a) * step / span;
        }
    }

    /// <summary>
    /// Alaphelyzetbe állítja a tanítást, a mintákat és a referencia tömböt; fájlt nem töröl.
    /// </summary>
    public void Clear()
    {
        lock (_sync)
        {
            _learning = false;
            foreach (var samples in _learningSamples) samples.Clear();
            Array.Clear(_reference);
            _measuredAngleCount = 0;
        }
    }

    /// <summary>
    /// Mérésenként fut. Tanításkor eltárolja a pozitív, véges távolságot a szögrekeszben; egyébként ellenőrzi a referenciát, az orientált téglalapot, a minimális távolságot és az abszolút közeledési küszöböt. Csak az elfogadott eltéréshez ad vissza eseményadatot.
    /// </summary>
    public RplidarDeviationEventArgs? Process(RplidarPoint point)
    {
        if (!float.IsFinite(point.DistanceMillimeters) || point.DistanceMillimeters <= 0) return null;
        // Az egyfokos rekesz indexe a szög lefelé kerekített egész része; körbeforduláskor normalizáljuk.
        var index = (int)MathF.Floor(point.AngleDegrees) % 360;
        if (index < 0) index += 360;
        lock (_sync)
        {
            if (_learning)
            {
                var samples = _learningSamples[index];
                if (samples.Count < 256) samples.Add(point.DistanceMillimeters);
                return null;
            }
            if (_reference[index] is not { } baseline || baseline <= 0) return null;
            // Polárisból előjeles derékszögű koordináták, majd forgatás és tükrözés; a keret nem feltétlenül középpontos.
            var radians = point.AngleDegrees * Math.PI / 180d;
            var px = point.DistanceMillimeters * Math.Cos(radians);
            var py = point.DistanceMillimeters * Math.Sin(radians);
            for (int k = 0; k < _rotationDegrees / 90; k++) (px, py) = (-py, px);
            if (_mirrorX) px = -px;
            if (_mirrorY) py = -py;
            var minX = Math.Min(_leftLimit, _rightLimit);
            var maxX = Math.Max(_leftLimit, _rightLimit);
            var minY = Math.Min(_topLimit, _bottomLimit);
            var maxY = Math.Max(_topLimit, _bottomLimit);
            if (px < minX || px > maxX || py < minY || py > maxY) return null;
            // A tanult körvonal és az érzékelési téglalap külön korlát.
            // Ha az origó a dobozban van, a mérési sugár kilépési távolsága tovább szigoríthatja a referenciát.
            if (minX <= 0 && maxX >= 0 && minY <= 0 && maxY >= 0)
            {
                var cosine = px / point.DistanceMillimeters; var sine = py / point.DistanceMillimeters;
                var exit = double.PositiveInfinity;
                if (cosine > 1e-6) exit = Math.Min(exit, maxX / cosine);
                if (cosine < -1e-6) exit = Math.Min(exit, minX / cosine);
                if (sine > 1e-6) exit = Math.Min(exit, maxY / sine);
                if (sine < -1e-6) exit = Math.Min(exit, minY / sine);
                baseline = (float)Math.Min(baseline, exit);
            }
            var difference = point.DistanceMillimeters - baseline;
            var percent = difference / baseline * 100f;
            // Találat csak a minimumtávolságon kívül, a hatásos háttérnél legalább a beállított milliméteres küszöbbel közelebb lehet.
            // A százalékot itt csak kiszámítjuk a diagnosztikai eseményhez, nem használjuk elfogadási feltételként.
            if (point.DistanceMillimeters < _minimumDistanceMm || baseline - point.DistanceMillimeters < _deviationThresholdMm) return null;
            return new RplidarDeviationEventArgs(point.AngleDegrees, point.DistanceMillimeters,
                baseline, difference, percent);
        }
    }

    /// <summary>
    /// A kész háttérreferencia független 360 elemű másolatát adja, így a hívó nem írhatja át a belső tömböt.
    /// </summary>
    public float?[] Snapshot() { lock (_sync) return (float?[])_reference.Clone(); }
    /// <summary>
    /// Szögenként a folyó tanítás pillanatnyi felső mediánját adja, akár egy-két mintából is; üres rekeszben null.
    /// </summary>
    public float?[] LearningPreview() { lock (_sync) return _learningSamples.Select(s => s.Count == 0 ? (float?)null : s.OrderBy(x => x).ElementAt(s.Count / 2)).ToArray(); }
    /// <summary>
    /// Megszámolja a mintagyűjtés alatt már legalább három méréssel rendelkező rekeszeket.
    /// </summary>
    public int LearningAngleCount { get { lock (_sync) return _learningSamples.Count(s => s.Count >= 3); } }

    /// <summary>
    /// Egy ellenőrzött, 360 elemű háttérreferenciát másol a memóriába, befejezi a mintagyűjtést. A mért rekeszek számlálóját nem számolja újra.
    /// </summary>
    public void Load(float?[] distances)
    {
        if (distances.Length != 360 || distances.Any(d => d.HasValue && (!float.IsFinite(d.Value) || d.Value <= 0)))
            throw new InvalidDataException("Invalid 360-degree reference profile.");
        lock (_sync)
        {
            _learning = false;
            foreach (var samples in _learningSamples) samples.Clear();
            Array.Copy(distances, _reference, 360);
        }
    }

    /// <summary>
    /// Előállítja a sorozatszám alapján az eszköz háttérprofiljának helyi alkalmazásadatok alatti JSON-fájlútvonalát.
    /// </summary>
    public static string ProfilePath(string serialNumber)
    {
        var safeSerial = string.Concat(serialNumber.Where(char.IsLetterOrDigit));
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EasyWall", "RPLIDAR", $"baseline-{safeSerial}.json");
    }

    /// <summary>
    /// A háttérprofilt ideiglenes fájlba írja, majd felülírja vele a végleges fájlt a részleges mentés kockázatának csökkentésére.
    /// </summary>
    public static void Save(string serialNumber, int direction, float offset, float?[] distances)
    {
        var path = ProfilePath(serialNumber);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new RplidarLearnedProfile(
            serialNumber, direction, offset, distances)));
        File.Move(temp, path, true);
    }

    /// <summary>
    /// Beolvassa a sorozatszámhoz tartozó háttérprofilt, ha létezik; a nem létező fájl null, olvasási vagy JSON-hiba kivételhez vezethet.
    /// </summary>
    public static RplidarLearnedProfile? TryLoad(string serialNumber)
    {
        var path = ProfilePath(serialNumber);
        return File.Exists(path) ? JsonSerializer.Deserialize<RplidarLearnedProfile>(File.ReadAllText(path)) : null;
    }
}
