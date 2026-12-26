namespace EasyWall.RPLIDAR;

/// <summary>A fizikai LiDAR vezérlési szerződése. Az objektum bontott kapcsolatnál is megmarad; élő adathoz nyitott COM-port és szkennelés kell.</summary>
public interface IRplidarController : IAsyncDisposable, IDisposable
{
    /// <summary>
    /// Minden dekódolt mérési pontról értesít, a szkennelő háttérszálon.
    /// </summary>
    event EventHandler<RplidarPointEventArgs>? PointReceived;
    /// <summary>
    /// A háttérreferenciához és a határokhoz képest elfogadott előtér-eltérést jelzi. Az XY csak külön koordinátakalibráció esetén áll rendelkezésre.
    /// </summary>
    event EventHandler<RplidarDeviationEventArgs>? DeviationDetected;
    /// <summary>
    /// Jelzi, hogy rendelkezésre áll-e a kézi referenciapontokból számolt affin koordinátaleképezés.
    /// </summary>
    bool HasCoordinateCalibration { get; }
    /// <summary>
    /// A kézi XY-kalibráció jelenlegi referenciapontjainak másolatát adja vissza.
    /// </summary>
    IReadOnlyList<RplidarCalibrationPoint> GetCalibrationPoints();
    /// <summary>
    /// Legalább három nem kollineáris pontból beállítja és elmenti az affin XY-leképezést.
    /// </summary>
    void SetCalibrationPoints(IEnumerable<RplidarCalibrationPoint> points);
    /// <summary>
    /// Az aktív affin leképezést és a pontokat törli a memóriából, a mentett fájlt nem.
    /// </summary>
    void ClearCalibrationPoints();
    /// <summary>
    /// Igaz, amíg az üres környezet távolságmintáinak gyűjtése folyamatban van.
    /// </summary>
    bool IsLearning { get; }
    /// <summary>
    /// A kitöltött, mért vagy interpolált referencia-szögrekeszek száma (0–360).
    /// </summary>
    int LearnedAngleCount { get; }
    /// <summary>
    /// Az aktuális betanítás során legalább három mintát tartalmazó szögrekeszek száma.
    /// </summary>
    int LearningAngleCount { get; }
    /// <summary>
    /// A befejezett betanításnál interpoláció előtt elegendő mintával rendelkező szögrekeszek száma; betöltéskor nem számítódik újra.
    /// </summary>
    int MeasuredAngleCount { get; }
    /// <summary>
    /// Az érzékelési kerethez használt koordináták 0/90/180/270 fokos forgatását és utólagos X/Y tükrözését állítja be.
    /// </summary>
    void SetOrientation(int rotationDegrees, bool mirrorX, bool mirrorY);
    /// <summary>
    /// A LiDAR-középponthoz viszonyított előjeles bal, jobb, felső és alsó határt milliméterben állítja be.
    /// </summary>
    void SetBoxLimits(float left, float right, float top, float bottom);
    /// <summary>
    /// A folyamatban lévő tanítás mintáinak szögenkénti mediánját adja vissza, üres rekeszben null értékkel.
    /// </summary>
    float?[] GetLearningPreview();
    /// <summary>
    /// A százalékos küszöb tárolt beállítása (0 felett, legfeljebb 100); a jelenlegi találatszűrés a milliméteres küszöböt vizsgálja.
    /// </summary>
    float DeviationThresholdPercent { get; set; }
    /// <summary>
    /// A szenzorhoz ennél közelebb eső pontok az eltérésfigyelésben nem számítanak találatnak.
    /// </summary>
    float MinimumDistanceMm { get; set; }
    /// <summary>
    /// A háttérhez képest legalább ekkora közeledés szükséges milliméterben a találathoz.
    /// </summary>
    float DeviationThresholdMm { get; set; }
    /// <summary>
    /// Új, tiszta háttértávolság-tanítást indít; a régi referencia törlődik.
    /// </summary>
    void StartLearning();
    /// <summary>
    /// Lezárja a mintagyűjtést, kiszámolja és elmenti a 360 fokos háttérreferenciát.
    /// </summary>
    void StopLearning();
    /// <summary>
    /// Megszünteti a tanítást és törli a memóriában tárolt háttérreferenciát.
    /// </summary>
    void ClearLearnedDistances();
    /// <summary>
    /// A 360 referenciarekesz másolatát adja vissza; a hiányzó érték null.
    /// </summary>
    float?[] GetLearnedDistances();
    /// <summary>
    /// Egy ellenőrzött 360 elemű tömbből állítja vissza a háttérreferenciát.
    /// </summary>
    void LoadLearnedDistances(float?[] distances);
    /// <summary>
    /// A teljes fordulatok távolságtérképének gyűjtését kapcsolja; a találatfeldolgozást nem kapcsolja ki.
    /// </summary>
    bool EnableDistanceMap { get; set; }
    /// <summary>
    /// A nyers mért szög előjelét állítja: +1 eredeti, -1 fordított irány.
    /// </summary>
    int AngleDirection { get; set; }
    /// <summary>
    /// A szögirány módosítása után hozzáadott korrekció fokban, 0–360 fokra normalizálva.
    /// </summary>
    float AngleOffsetDegrees { get; set; }
    /// <summary>
    /// A legutóbbi teljes fordulatból a megadott szöghöz tolerancián belül legközelebbi mérést keresi. Szög és tolerancia fokban.
    /// </summary>
    AngleMeasurement? GetDistanceAtAngle(float angleDegrees, float toleranceDegrees = 0.5f);
    /// <summary>
    /// A legutóbbi lezárt fordulat érvényes távolságméréseinek másolatát adja.
    /// </summary>
    IReadOnlyList<AngleMeasurement> GetLastCompleteRevolution();
    /// <summary>
    /// A fizikai eszköz GET_INFO válaszából azonosított állandó sorozatszáma.
    /// </summary>
    string SerialNumber { get; }
    /// <summary>
    /// A legutóbb felismert vagy megnyitott COM-port neve; újracsatlakozáskor változhat.
    /// </summary>
    string? PortName { get; }
    /// <summary>
    /// A szenzor utoljára lekért azonosító és firmware-adatai.
    /// </summary>
    RplidarInfo? Info { get; }
    /// <summary>
    /// Az utoljára lekért egészségi állapot, hibakód és lekérdezési idő.
    /// </summary>
    RplidarHealth? Health { get; }
    /// <summary>
    /// Az objektum aktuális kapcsolati és szkennelési állapota.
    /// </summary>
    RplidarConnectionState State { get; }
    /// <summary>
    /// A vezérlő nyilvántartása szerint be van-e kapcsolva a forgómotor.
    /// </summary>
    bool IsMotorRunning { get; }
    /// <summary>
    /// Sorozatszám alapján megkeresi az eszközt, megnyitja a soros portot és lekéri az állapotát.
    /// </summary>
    Task ConnectAsync(CancellationToken cancellationToken = default);
    /// <summary>
    /// A csatlakozott, nem szkennelő eszköz friss állapotát kéri le.
    /// </summary>
    Task<RplidarHealth> RefreshHealthAsync(CancellationToken cancellationToken = default);
    /// <summary>
    /// Bekapcsolja a forgómotort a csatlakozott adapter DTR vezérlőjelével.
    /// </summary>
    Task StartMotorAsync(CancellationToken cancellationToken = default);
    /// <summary>
    /// A szkennelés leállítása után kikapcsolja a motort.
    /// </summary>
    Task StopMotorAsync(CancellationToken cancellationToken = default);
    /// <summary>
    /// A forgó motor mellett elindítja a Normal vagy Force letapogatást és a háttérszálas adatolvasást.
    /// </summary>
    Task StartScanAsync(RplidarScanMode mode = RplidarScanMode.Normal, CancellationToken cancellationToken = default);
    /// <summary>
    /// Leállítja a háttérszálas adatolvasást és a szkennelést, a kapcsolat nyitva marad.
    /// </summary>
    Task StopScanAsync(CancellationToken cancellationToken = default);
    /// <summary>
    /// Az aktuális (még nem feltétlenül teljes) fordulat mérési pontjainak másolatát adja.
    /// </summary>
    IReadOnlyList<RplidarPoint> GetLatestPoints();
    /// <summary>
    /// Leállítja a szkennelést és a motort, majd bezárja a COM-portot; az objektum újra csatlakoztatható.
    /// </summary>
    Task DisconnectAsync(CancellationToken cancellationToken = default);
}
