# Új LiDAR kezelő (EasyWall.Lidar)

Az új modul önálló, nem hivatkozik az EasyWall.RPLIDAR névtérre, és nem cseréli le a GameHost meglévő kalibrációját vagy játékbemenetét. A soros implementáció az A1/A1M8 standard Normal/Force protokolljára készült. A fizikai USB-soros portot egyszerre csak egy kezelő használhatja.

## Használati felület

A fő EasyWall játékablak tetején az **Új LiDAR kezelő** gomb nyitja meg a külön diagnosztikai ablakot.

- Balra parancsok, COM-port-választó és alul időbélyeges parancsnapló.
- Középen a PointReceived nyers mintái (legújabb elöl), szög, távolság, Quality és NewRevolution.
- Jobbra a terület 60 része a 100-ból: szonár valós polárkoordinátákkal. A zoom 0,5–8×; 1× esetén a külső kör 6000 mm. A PointReceived (nyers) és a FilteredPointReceived (szűrt X/Y) jelölőnégyzet egymástól függetlenül kapcsolja a két réteget. A zöld nyers és a narancssárga szűrt pontok akár egyszerre is megjeleníthetők. A kapcsolók a hardvert, a mérési listát és a szűrők futását nem állítják le. Alapesetben a nyers réteg látható, a szűrt réteget külön lehet bekapcsolni.
- A lista a legutóbbi 20 000 mintát tartja meg, az összes beérkezett mérést külön számolja. A szonár mindkét rétegnél az aktuális és az előző nyers fordulatot mutatja, akkor is helyesen, ha a szűrő a fordulathatár pontját is elutasítja. A lista törlése nem törli a vezérlő külön adatgyűjtési pufferét.
- A bezárás bevárja a vezérlő portjának felszabadítását.

## Publikus API

`ILidarController` / `LidarController`: `Info` (`ILidarInfo?`), `State` (`ILidarState`), `PointReceived`, `PointFilters`, `FilteredPointReceived`, `Command()` és az aszinkron felszabadítás. A `LidarInfo` és `LidarState` immutábilis pillanatképek, nem közvetlenül szerkesztendő vezérlőobjektumok.

A `LidarController` a rövid publikus felület. Az absztrakt `LidarControllerBase` tartalmazza a teljes belső működést: a fizikai kommunikációt, a parancsok sorosítását, a szkennelést, az állapotkezelést, a mintagyűjtést és a port felszabadítását. A publikus metódusok a védett alaposztálybeli műveletekre delegálnak; a zárolások és az állapotmezők privátak maradnak.

```csharp
using EasyWall.Lidar;

await using ILidarController lidar = new LidarController();

lidar.PointReceived += (_, e) =>
{
    // Háttérszál: itt gyors feldolgozás történjen, ne közvetlen UI-frissítés.
    var point = e.Point; // AngleDegrees, DistanceMillimeters, Quality, NewRevolution, Timestamp
};

var result = await lidar.Command(LidarCommand.QuickSetup);
if (!result.Success)
{
    Console.WriteLine(result.Message);
    return;
}

await lidar.Command(LidarCommand.GetInfo, onCompleted: result =>
{
    Console.WriteLine(result.Info?.SerialNumber);
    Console.WriteLine(result.Info?.Health);
    return Task.CompletedTask;
});
```

A `Command` argumentumai enum-kulcsú, string-értékű kulcs/érték párok. A callback a `LidarCommandResult` típusos eredményét kapja. Sikernél, hibánál vagy megszakításnál egyszer hívódik meg, a vezérlési zároláson kívül; a callback saját kivétele a hívóhoz jut. A callback és a pontesemény nem garantáltan az UI-szálon fut. Ponteseményből ne várjunk szinkron módon vezérlési parancsra (különösen STOP-ra, mert a leállítás bevárja az olvasót).

```csharp
var result = await lidar.Command(LidarCommand.Connect,
    new Dictionary<LidarCommandArgument, string>
    {
        [LidarCommandArgument.PortName] = "COM3",
        // Opcionális: [LidarCommandArgument.SerialNumber] = "..."
    },
    onCompleted: result =>
    {
        Console.WriteLine($"{result.Success}: {result.Message}");
        return Task.CompletedTask;
    },
    cancellationToken: cancellationToken);
```

## X/Y koordinátás szűrőlánc

A `PointReceived` nyers esemény változatlan. Minden nyers mérés publikálása után ugyanazon a mérőszálon a `LidarPointFilterPipeline` is feldolgozza a pontot; akkor is fut, ha a nyers eseményre senki nem iratkozott fel.

A `LidarPointXYEventArgs` a `LidarPointEventArgs` leszármazottja. Az eredeti `Point` (szög, távolság, Quality, NewRevolution, időbélyeg) változatlanul elérhető, mellette `double X` és `double Y` található. Az origó a LiDAR középpontja, a koordináták milliméterben vannak: X = r × cos(szög), Y = r × sin(szög); a szöget radiánra váltjuk. Ezek nem ötponthoz tartozó kalibrált vászonpixelek.

```csharp
ILidarController lidar = new LidarController();

// Szűrés hozzáadási sorrendben. Igaz: továbbengedjük, hamis: kiesik.
LidarPointFilter minimumDistance = p => p.Point.DistanceMillimeters >= 150;
LidarPointFilter quality = p => p.Point.Quality >= 15;
LidarPointFilter area = p => p.X >= -2000 && p.X <= 2000
                            && p.Y >= -1000 && p.Y <= 3000;

lidar.PointFilters.AddFilter(minimumDistance);
lidar.PointFilters.AddFilter(quality);
lidar.PointFilters.AddFilter(area);

lidar.FilteredPointReceived += (_, e) =>
{
    Console.WriteLine($"X={e.X:F1} mm, Y={e.Y:F1} mm");
};

// Ugyanazt a delegáltat lehet eltávolítani.
lidar.PointFilters.RemoveFilter(quality);
```

A szűrők saját osztályként is megvalósíthatók:

```csharp
public sealed class MinimumDistanceFilter(float minimumMm) : ILidarPointFilter
{
    public bool Accept(LidarPointXYEventArgs point)
        => point.Point.DistanceMillimeters >= minimumMm;
}

// Felhasználás:
var filter = new MinimumDistanceFilter(150);
lidar.PointFilters.AddFilter(filter);
lidar.PointFilters.RemoveFilter(filter);
```

A lánc mindig a regisztrálás sorrendjében halad. Ha az első szűrő hamisat ad, a második és harmadik már nem fut le az adott pontra. Csak az összes szűrőn átjutott pont vált ki `FilteredPointReceived` eseményt. Szűrő nélkül minden nyers pont átjut, így az érvénytelen nulla távolságú csomag is; a szonár nem rajzolja ki a nulla távolságú pontokat. A példában szereplő határértékek nem alapértelmezett beállítások, csak használati minták.

A `PointFilters.Filters` az aktuális szűrők sorrendtartó, csak olvasható pillanatképe; `ClearFilters()` minden szűrőt eltávolít. Azonos szűrő ismételt hozzáadása nem duplikálja a láncot. A hozzáadás és eltávolítás a következő ponthoz készített szűrőpillanatképet érinti, a korábban elfogadott pontokat nem szűri visszamenőleg. Ha egy szűrő kivételt dob, az adott pont kiesik, a `FilterErrorCount` és `LastFilterError` jelzi a hibát; a nyers mérés és a későbbi pontok feldolgozása folytatódik.

A nyers adatgyűjtési puffer nem változik, és szűrőtől függetlenül megőrzi a nyers mérési mintákat. A két esemény és a szűrők a mérőszálon futnak, ezért szűrőben vagy eseménykezelőben nem szabad blokkolni a szkennelést. A szűrt esemény a vezérlő és a `PointFilters` property eseményén keresztül is elérhető (ugyanaz az esemény, nem két külön adatfolyam).

Minden interfész, enum, record, delegate és C# osztály külön, a típus nevének megfelelő fájlban található a Lidar mappában.

## Parancsok

| Parancs | Argumentum | Eredmény/feladat |
| --- | --- | --- |
| ListPorts | – | Ports: igazolt, válaszoló LiDAR-ok; a már saját kezelésben lévő eszközt nem nyitja meg még egyszer |
| Connect | PortName vagy SerialNumber (az utóbbi ellenőrizhető a PortName mellett is) | Info és State, nyitott kapcsolat |
| Disconnect | – | Scan, motor és port leállítása, puffer megőrzése |
| GetInfo | – | Nyitott, nem szkennelő porton friss health; szkennelés közben vagy bontás után az utolsó ismert adatok |
| GetState | – | A kapcsolat, logikai üzemmód, motor, scan és gyűjtés állapotképe |
| StartMotor / StopMotor | – | Motor vezérlése; StopMotor előtt Scan KI |
| StartScan | ScanMode = Normal vagy Force (opcionális, alapérték Normal) | Szkennelés és élő pontesemény |
| StartForceScan | – | Force szkennelés |
| StopScan | – | Scan és aktív gyűjtés leállítása, motor és port megmarad |
| StartDataCollection | – | Futó scan mellett új külön gyűjtési munkamenet (ismételt BE nem törli az aktív gyűjtést) |
| StopDataCollection | – | Points: befagyasztott nyers minták érkezési sorrendben |
| GetCollectedData | – | Points: a gyűjtés másolata, aktív gyűjtés alatt is |
| QuickSetup | opcionális PortName, SerialNumber | Keresés, csatlakozás, motor BE, Normal scan BE; egyértelmű eszköz esetén automatikus, több találat esetén választást kér |

A gyűjtés a legutóbbi 100 000 pontot tárolja memóriában, a legrégebbiek eldobásakor a State számlálója nő. Fájlba exportálás, tanulás és kalibrálás még nincs implementálva. Az OperatingMode Idle vagy Normal; Learning és Calibration későbbi bővítésre fenntartott értékek. A nyers PointReceived nem találat- vagy háttérszűrt esemény: a nulla távolságú csomag is érkezik, de a szonáron azt nem rajzoljuk ki.

A CancellationToken a konkrét parancsra vonatkozik. A sikeresen elindult scan saját megszakítási forrással fut, a StopScan állítja le. Sikertelen vagy megszakított scan-indításkor a vezérlő STOP parancsot próbál küldeni; ha ez sem lehetséges, hibás állapotba vált és bontja a portot. A friss QuickSetup sikertelenségekor a saját megnyitott kapcsolatot visszabontja.

## Ellenőrzés

Hardver nélküli tesztprojekt a csomagdekóderhez, parancsokhoz, callbackhez, gyűjtéshez, scan megszakításához, QuickSetup-hoz, X/Y számításhoz és a sorrendtartó szűrőlánchoz:

```powershell
dotnet run --project EasyWall.LidarTests/EasyWall.LidarTests.csproj -c Release
dotnet build EasyWall/EasyWall.csproj -c Release
```

A fizikai kommunikáció ellenőrzéséhez valódi eszköz kell. A régi RPLIDAR kezelőből előbb bontsd a kapcsolatot, majd az új ablakban próbáld ki a QuickSetup funkciót.
