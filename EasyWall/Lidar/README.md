# Új LiDAR kezelő (EasyWall.Lidar)

Az új modul önálló, nem hivatkozik az EasyWall.RPLIDAR névtérre, és nem cseréli le a GameHost meglévő kalibrációját vagy játékbemenetét. A soros implementáció az A1/A1M8 standard Normal/Force protokolljára készült. A fizikai USB-soros portot egyszerre csak egy kezelő használhatja.

## Használati felület

A fő EasyWall játékablak tetején az **Új LiDAR kezelő** gomb nyitja meg a külön diagnosztikai ablakot.

- Balra parancsok, COM-port-választó és alul időbélyeges parancsnapló.
- Középen a PointReceived nyers mintái (legújabb elöl), szög, távolság, Quality és NewRevolution.
- Jobbra a terület 60 része a 100-ból: szonár valós polárkoordinátákkal. A zoom 0,5–8×; 1× esetén a külső kör 6000 mm. A PointReceived jelölőnégyzet csak a szonáron kapcsolja ki/be a nyers pontokat, nem a hardvert vagy a mérési listát.
- A lista a legutóbbi 20 000 mintát tartja meg, az összes beérkezett mérést külön számolja. A szonár az aktuális és az előző fordulatot mutatja. A lista törlése nem törli a vezérlő külön adatgyűjtési pufferét.
- A bezárás bevárja a vezérlő portjának felszabadítását.

## Publikus API

`ILidarController` / `LidarController`: `Info` (`ILidarInfo?`), `State` (`ILidarState`), `PointReceived`, `Command()` és az aszinkron felszabadítás. A `LidarInfo` és `LidarState` immutábilis pillanatképek, nem közvetlenül szerkesztendő vezérlőobjektumok.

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

Hardver nélküli tesztprojekt a csomagdekóderhez, parancsokhoz, callbackhez, gyűjtéshez, scan megszakításához és QuickSetup-hoz:

```powershell
dotnet run --project EasyWall.LidarTests/EasyWall.LidarTests.csproj -c Release
dotnet build EasyWall/EasyWall.csproj -c Release
```

A fizikai kommunikáció ellenőrzéséhez valódi eszköz kell. A régi RPLIDAR kezelőből előbb bontsd a kapcsolatot, majd az új ablakban próbáld ki a QuickSetup funkciót.
