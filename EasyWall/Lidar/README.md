# EasyWall – új LiDAR modul

A `EasyWall/Lidar` önálló modul, a korábbi RPLIDAR implementációtól elválasztva.
Minden osztály, interfész, enum és delegált a saját nevű fájlban található.
A publikus belépési pont a `LidarController`, szerződése az `ILidarController`.

## Diagnosztikai ablak

A főablak új LiDAR kezelő gombja nyitja meg a modult. A bal oldalon a konfiguráció
választója, parancsok, COM-port lista és napló található. A középső oszlop három
egymástól függetlenül összecsukható szekciója:

- PointReceived: a nyers mérési lista (elöl a legújabb).
- FilteredPointReceived: a szűrőkön átjutott pontok, eredeti és converted X/Y értékeikkel.
- Filterek: az aktív láncszemek sorrendje. A + gombbal új példány adható hozzá,
  a fogaskerék megnyitja a paraméterablakot, a szemetes eltávolítja a láncból.
  A ☰ fejléc másik kártyára húzásával a sorrend változik; a többi példány tanult állapota megmarad.

A két lista egyenként az utolsó 20 000 pontot tárolja. Mindhárom nyitott szekció
azonos magasságú; összecsukva csak a fejléce foglal helyet. A mérőszál és az UI
szétválasztott: a felület 100 ms-os ütemben kap pillanatképet, nem pontonként
Dispatcher-hívást.

A jobb oldali szonár függetlenül kapcsolható rétegei:

- kék: nyers pontok;
- narancssárga: a láncon átjutott pontok eredeti X/Y-ja;
- zöld: ugyanazoknak a pontoknak a végleges ConvertedX/Y-ja.

A fehér kereszt a **fizikai LiDAR (0,0)** helye, nem a konvertált origó.
A két eltolás mm-ben a teljes rajzot mozgatja, a zoom azonos léptéket használ X és Y
irányban. A vásznon túlnyúló pontokat a téglalap alakú viewport vágja le; sem
a pontokat, sem a koordinátákat nem torzítja, nincs kör alakú vágás. A nézet
alaphelyzet gombja a zoomot 1×-re és mindkét eltolást nullára állítja.

## Parancsok és hardver

```csharp
await using var lidar = new LidarController();
var result = await lidar.Command(LidarCommand.QuickSetup);
if (!result.Success) Console.WriteLine(result.Message);
```

- ListPorts: válaszoló LiDAR-ok felderítése.
- Connect: PortName és opcionális SerialNumber ellenőrzése.
- Disconnect: scan, motor és port leállítása/felszabadítása.
- GetInfo / GetState: eszköz- és állapot-pillanatkép.
- StartMotor / StopMotor: forgómotor vezérlése; előbb StopScan szükséges.
- StartScan / StartForceScan / StopScan: normál vagy force mérés.
- StartDataCollection / StopDataCollection / GetCollectedData: külön nyers gyűjtés
  (max. 100 000 pont, a mérési események ettől függetlenek).
- QuickSetup: csak egyértelműen azonosítható eszköznél csatlakozik, motor és Normal scan indul.

A `Command` argumentumai `IReadOnlyDictionary<LidarCommandArgument,string>` típusúak.
Az opcionális aszinkron callback a parancs befejezésekor, a parancszár felengedése után
fut. A cancellation token a parancsot szakítja meg, nem a sikeresen elindult folyamatos scant.

## Konfiguráció mentése és betöltése

A konfiguráció választó szerkeszthető. Mentett névre kattintva a profil azonnal
betöltődik és az eszköz elindul a konfiguráció szerint. A mentés ikon a **jelenlegi**
szűrősorrendet, paramétereket, megtanult adatokat, kiválasztott/csatlakozott LiDAR-t
(port, sorozatszám, eszközadatok), a scan módját, gyűjtési és szonár-beállításokat
rögzíti. Új név beírásával új profil készül, a korábbi név érintetlen marad.
Azonos név esetén a meglévő profil frissül. Az alapértelmezett profil motor- és
scan-indítási beállítása BE; a ScanMode a legutóbbi Normal/Force mód.
A `StartMotor`, `StartScan`, `StartDataCollection` mezők a JSON-ban külön állíthatók.

- ↻: újraolvassa a kiválasztott mentett profilt a lemezről; ha nincs ilyen nevű
  profil, az aktuális beállításokat alkalmazza újra. Bontja a korábbi kapcsolatot,
  megvárja a scan végét, kicseréli a filterláncot, azonosítja a megadott eszközt,
  és indítja a motort, scant, szükség esetén a nyers adatgyűjtést. Eltérő
  sorozatszámú eszközt nem indít el.
- ×: üres aktuális munkaprofil, bontott kapcsolat, törölt szűrők, tanult
  állapotok, mérési előzmények, alaphelyzetű szonár. **Nem törli a korábban mentett
  JSON fájlokat.**
- A legutoljára sikeresen mentett profil induláskor automatikusan
  visszatöltődik és csatlakozik, a Windows újraindítása után is.
- Ha nincs COM-port/eszköz megadva, a profil betöltése bontott állapotban marad.
  Hibás hardverindítás esetén a kapcsolatot takarítjuk, a hiba a naplóban látható.

Tárolási hely: `%LOCALAPPDATA%\EasyWall\Lidar\Configs\`. Minden profil külön
JSON-fájl, a fájlnév a profilnév hash-e (a felhasználói név a JSON Name mezője).
A `last-saved.txt` az utolsó mentés nevét rögzíti. Íráskor ideiglenes
fájl és csere védi a korábbi fájlt. A JSON a típusjelzővel együtt minden filter
konkrét típusát helyes sorrendben visszaállítja.

Programból:

```csharp
var store = new LidarConfigStore();
var config = new LidarConfig
{
    Name = "Fal 1",
    PortName = "COM3",
    ScanMode = LidarScanMode.Normal,
    Filters =
    [
        new LidarQualityFilter { Minimum = 10, Maximum = 63 },
        new LidarOrientationFilter { AngleOffset = 90, OffsetX = 1200 },
        new LidarCutCountFilter { MaxDistance = 100, MaxTimeDiff = 1 }
    ]
};
store.Save(config);
var loaded = store.Load("Fal 1");
var steps = await lidar.ApplyConfigAsync(loaded);
if (steps.Any(s => !s.Success)) Console.WriteLine("Indítási hiba.");
// Külön fájlba exportálás: config.ToJson(); importálás: LidarConfig.FromJson(json);
```

## Koordináták és események

Mindkét esemény argumentuma `LidarPointEventArgs`; nincs külön
LidarPointXYEventArgs. A `LidarPoint` értéktípus a szöget, távolságot, Quality-t,
NewRevolution-t és időbélyeget megőrzi. Az eredeti X, Y csak lekérdezéskor
számolódik: X = r cos(angle), Y = r sin(angle). Az origó a LiDAR, pozitív Y lefelé,
0° jobbra, 90° lefelé, 180° balra, 270° felfelé. A ConvertedX és ConvertedY
kezdetben az eredeti koordináta lusta lekérdezése; `WithConverted(x,y)` új
pontértéket készít, anélkül, hogy az eredeti mérés megváltozna.

```csharp
lidar.PointReceived += (_, e) => { /* minden nyers minta */ };
lidar.FilteredPointReceived += (_, e) =>
{
    var p = e.Point;
    Console.WriteLine($"{p.X:F1}, {p.Y:F1} → {p.ConvertedX:F1}, {p.ConvertedY:F1}");
};
LidarPointFilter valid = p => p.DistanceMillimeters > 0;
lidar.PointFilters.AddFilter(valid);
lidar.PointFilters.RemoveFilter(valid);
```

A szűrőlánc automatikusan, minden dekódolt pont után fut. A nyers esemény és
a nyers gyűjtési puffer nem változik. Minden szűrő a korábbi szűrő eredményét
kapja, az első elutasításnál megáll a lánc. Egyedi szűrőobjektum a
`ILidarPointFilter.Accept(ref LidarPoint point)` metódussal átalakíthatja
a ConvertedX/Y-t, vagy hamisat adhat. A `LidarPointFilter` egyszerű, csak olvasó
predikátum. A beépített, szerializálható szűrők `LidarConfiguredFilter`
leszármazottak; a tetszőleges futásidejű delegáltak nem menthetők JSON-ként.
A parancsszál és a mérőszál biztonságos sorrend-pillanatképet használ;
a szűrők változtatása a következő feldolgozandó pontot érinti. A hibás szűrő pontja
kiesik, a `FilterErrorCount` és `LastFilterError` jelzi a hibát. A szűrők és a
pontesemények a mérőszálon futnak, ne végezzenek blokkoló műveletet.

## Beépített szűrők és tanítás

### Quality

Minimum és Maximum egész Quality érték, 0–63 között (mindkét határ beleértve).
Csak az intervallumba eső értékeket továbbítja.

### Threshold – háttértanulás

1. A háttér legyen üres, zavaró kéz/labda nélkül. A minőségi szűrőt célszerű elé tenni.
2. Collect: a nyers szög egész fokos rekeszében (0–359; 360° = 0°) a legkisebb
   eddig látott távolságot tartja meg, egész mm-re lefelé kerekítve. Nulla
   távolságot nem tanul. Közben minden pontot továbbenged.
3. Stable: a 360 rekesz megmarad; nem tanul és nem szűr.
4. Adjuk meg a Margin értéket mm-ben, majd Active. Ekkor a hiányzó egészfokos
   rekeszeket automatikusan kitölti a két szomszédos mért sugárhossz szög
   szerinti lineáris interpolációjával, a 359°–0° átmenetnél is. Például
   358° = 1000 mm és 2° = 1200 mm esetén 359° = 1050 mm, 0° = 1100 mm,
   1° = 1150 mm. Az értékeket egész mm-re lefelé kerekíti. A mért
   referenciák változatlanok. Egyetlen mért szög esetén minden hiányzó rekesz
   ugyanazt az értéket kapja; mért háttér nélkül nem lehet Active-ra váltani.
   A popup *-gal jelöli a pótolt értékeket, amelyek az Interpolated jelzőkkel
   együtt a JSON-ban is megmaradnak. Új Collect esetén csak a valóban mért
   rekeszek maradnak meg, a becslések helyére új mérés érkezhet.
   Active csak akkor továbbít, ha distance < tanultDistance − Margin;
   egyenlőségnél elutasít. A határ nyers polaritásban van, nem converted térben.
   A régebbi, hiányos Active profilok rekeszei betöltéskor ugyanígy kitöltődnek.
5. Empty: minden tanult távolság nullra áll, nincs szűrés.
6. Save a popupban, majd a konfiguráció mentése, hogy a tanult háttér megmaradjon.

### Orientáció

A bemenő **converted** (x,y) párra először a szögirány megfordítása (y → −y),
majd forgatás, végül eltolás kerül. A forgatás képlete:
x' = x cos(a) − y sin(a) + OffsetX, y' = x sin(a) + y cos(a) + OffsetY.
A szög 0–360° között 0,1°-os lépésekben adható meg számmezővel, fok- és tizedfok
csúszkával, valamint 0/90/180/270 gombokkal. X és Y eltolás 0–12000 mm, számmező,
méter- és mm-csúszka. Az eredeti X/Y érintetlen.

### Converter – négy tengelyreferencia

A Converter a láncban **az előző szűrő ConvertedX/Y értékét** kapja. Célszerű az
Orientáció után helyezni. A négy referencia tanítása előtt a háttérszűrő legyen
aktív, hogy csak a célpont mérései érkezzenek.

1. Empty törli mind a négy mintatárolót, számlálót és tanult értéket.
2. GetX1: az X első fizikai referenciahelyén tartsuk a célt. Az X koordinátát
   gyűjti. GetX2: a másik X referenciahely. GetY1 és GetY2 hasonlóan a Y tengelyre.
3. Mindegyikhez az összes beérkezett érvényes minta száma és a legutolsó 1000 érték
   tárolódik. Az ismét kiválasztott Get állapot folytatja az adott gyűjtést;
   a többi referencia érintetlen.
4. Tolerance alapértéke 10 mm. Stable állapotba lépéskor a mintákat
   `[k*Tolerance, (k+1)*Tolerance)` rekeszekbe sorolja; a legtöbb mintát
   tartalmazó rekesz átlagát veszi, döntetlennél az alacsonyabb rekeszt.
   A popup mutatja mind a négy darabszámot, tárolt mintaszámot és tanult értéket.
5. Adjuk meg RefX1, RefX2, RefY1, RefY2 célértékeket (mm, vagy a felhasználó
   választott koordinátaegysége). Alapértékük 0/1000 mindkét tengelyen.
6. Active módban két független lineáris átszámítás történik:
   `ConvertedX = RefX1 + (x − LearnedX1) / (LearnedX2 − LearnedX1) * (RefX2 − RefX1)`,
   ugyanez Y-ra. Ez az eredeti és az előző konvertált koordinátát nem keveri;
   a két különböző megtanult végpontnak pontosan a megadott referencia felel meg.
   A tartományon kívüli koordinátát extrapolálja, nem vágja le. Az Active
   négy érvényes, tengelyenként eltérő tanult végpont nélkül nem választható.
   Minden üzemmódban továbbengedi a pontot; csak Active változtatja a converted értéket.
7. Save a popupban, majd profilmentés. A négy mintapuffer/érték/számláló a JSON-ban marad.

A Threshold és Converter popup a szerkesztési másolatot ideiglenesen a lánc
azonos helyére teszi, így a tanulás és a státusz élő. Cancel visszaállítja az
eredeti szűrőt és adatait; Save megtartja a szerkesztett példányt. A nézet
és a későbbi szűrők feldolgozása a próba alatt is az aktuális láncot követi.

### Window – téglalap alakú területszűrés

A Window az előző szűrő **ConvertedX/Y** koordinátái alapján szűr.
Az X és Y tengelyre egymástól független minimum és maximum adható meg,
mind a négy határ -12000 és +12000 mm között, egész milliméterben.
Alapérték mindkét tengelyen 100–8000 mm. Mindkét határérték beleszámít,
a kívül eső pont elnyelődik. A pont eredeti és konvertált koordinátái
változatlanok: a Window nem tolja el és nem skálázza a téglalapot.

A Filterek listában Window néven adható hozzá, a fogaskerék ablaka a négy
határértéket szerkeszti. A sorrend és beállítások a profil JSON-jába kerülnek.
Célszerű az Orientáció/Converter után, a CutCount elé tenni, ha a már
átalakított játékterületből kell kizárni a külső találatokat.

### CutCount – térbeli ismétlésszűrés

Alapérték: MaxDistance 100 mm, MaxTimeDiff 1 másodperc. Legfeljebb 100
térbeli csoportot tart nyilván. A ConvertedX/Y és az eltárolt csoportközéppont
euklideszi távolságát méri; a határon belüli legközelebbi csoportot választja.
Új csoportnál a pontot átengedi és megjegyzi a koordinátát és a mérés idejét.
Meglévő csoportnál az utolsó **elfogadott** mérés idejétől számolja a tiltást:
a határidő előtt elutasít, a határidő elérésekor továbbít és frissíti az időt.
A továbbított converted koordináta mindig az aktuális ponté, nem a csoport
középpontja. A 101. csoportnál a legrégebben elfogadott csoportot váltja le.
A cache csak a futó munkamenetben él, konfiguráció újratöltésekor üres; a
beállított távolság és idő viszont megmarad.

## Ellenőrzés

```powershell
dotnet build EasyWall/EasyWall.csproj -c Release
dotnet run --project EasyWall.LidarTests/EasyWall.LidarTests.csproj -c Release
```

A hardver nélküli tesztek a dekódolás, parancsok, scan leállítása, eseménysorrend,
szűrőlánc, X/Y és konverzió, Threshold, Converter, Window, CutCount, profil JSON,
utolsó mentett profil és a konfigurációs újracsatlakozás ellenőrzését végzik.
A tényleges COM-portos LiDAR-on és WPF ablakban külön érdemes kipróbálni a
mentést, tanítást és nézetmozgatást.
