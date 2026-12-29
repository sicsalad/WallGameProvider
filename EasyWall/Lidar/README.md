# EasyWall – LiDAR modul

Az `EasyWall/Lidar` az EasyWall egyetlen LiDAR-kezelő modulja.
Minden osztály, interfész, enum és delegált a saját nevű fájlban található.
A publikus belépési pont a `LidarController`, szerződése az `ILidarController`.

## Diagnosztikai ablak

A főablak LiDAR kezelő gombja nyitja meg a modult. A bal oldalon a konfiguráció
választója, parancsok, COM-port lista és napló található. A középső oszlop három
egymástól függetlenül összecsukható szekciója:

- PointReceived: a nyers mérési lista (elöl a legújabb).
- FilteredPointReceived: a szűrőkön átjutott pontok, eredeti és converted X/Y értékeikkel.
- Filterek: az aktív láncszemek sorrendje. A + gombbal új példány adható hozzá,
  a fogaskerék megnyitja a paraméterablakot, a szemetes eltávolítja a láncból.
  A ☰ fejléc másik kártyára húzásával a sorrend változik; a többi példány tanult állapota megmarad.

A két lista egyenként az utolsó 1000 pontot tárolja. Mindhárom nyitott szekció
azonos magasságú; összecsukva csak a fejléce foglal helyet. A mérőszál és az UI
szétválasztott: a felület 100 ms-os ütemben kap pillanatképet, nem pontonként
Dispatcher-hívást.

A jobb oldali szonár függetlenül kapcsolható rétegei:

- a szonár feletti PointReceived (nyers) jelölőnégyzet a kék, eredeti fizikai pontokat mutatja;
- a Filterek kártyáin minden aktív szűrőpéldánynak saját, szabadon módosítható **Szín** gombja és **Pontok** jelölőnégyzete van. A szűrő utáni aktuális ConvertedX/Y pontokat látjuk, akkor is, ha egy későbbi szűrő elutasítja őket;
- alapból csak az utolsó szűrő pontjai látszanak. A jelölőnégyzet kézi értéke a példánnyal marad átrendezéskor; jobb gombbal visszaállítható az automatikus (utolsó) mód;
- minden Window szűrő **Határkeret** jelölőnégyzete külön kirajzolja a téglalapot a saját színével, az adott szűrő által vizsgált konvertált koordinátarendszerben. A későbbi transzformációk nem változtatják meg ezt a keretet.

A szín, rétegláthatóság és a Window határkerete a szűrő JSON-jában marad meg,
így a konfiguráló ablak Save/Cancel művelete, a sorrendváltás és a profil
mentése/visszatöltése is megőrzi ezeket. Régi profilnál automatikusan külön
színeket rendelünk a szűrőpéldányokhoz. Ezek a beállítások csak a rajzolást
érintik: nem kapcsolják ki a szűrőt és nem módosítják a játékbemenetet.

A köztes diagnosztikai eseménynek csak a nyitott kezelőben van feliratkozója.
A nyers fordulathatár alapján szűrőnként az aktuális és az előző, korlátos
fordulatot tároljuk; a UI csak a látható rétegeket másolja ki a rajzoláshoz.
A végső FilteredPointReceived lista és játéktovábbítás változatlan.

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

Az új faljáték-kalibráció **megfigyelt lefedettséggel** tanul. A háttér
nyers szögekhez kötött, az Orientáció nem változtatja meg a tárolt sugarakat.
A szonáron a mért határ a szűrő saját színével, a pótolt határ narancssárgával
látszik. A cián jel a 1500 mm-es rácskörön kizárólag nyitott irányt jelez,
nem mért távolságot. A hiányzó/ismeretlen tartományban nincs görbe.

- Collect: üres mérési sík. Minimum a legkisebb pozitív mintát, Median
  a mediánt, LowerPercentile az alsó 10%-os percentilist tanulja.
  A GameHost új kalibrációja a régi alapértelmezett Median módot
  LowerPercentile-ra váltja, hogy a statikus háttér ingadozása kevésbé
  okozzon hamis előtérpontot. A korábban választott Minimum megmarad.
- Megfigyelt lefedettség: legalább három 0 mm-es minta és nulla pozitív
  háttérminta esetén a rekesz **nyitott**. Legfeljebb két hiányzó rekesz
  pótolható két mért horgony között, ha nincs nyitott rekesz a résben
  és a sugarak nem mutatnak nagy mélységi ugrást (150 mm vagy 10%).
  Nagy, ténylegesen nem megfigyelt szögtartomány ismeretlen marad.
- Active: mért vagy röviden interpolált háttérnél a pozitív
  távolság legyen kisebb, mint a háttér mínusz Margin; a LiDAR-tól
  mért Minimum távolságot is el kell érnie. Nyitott irányban a pozitív
  új mérés továbbjut, ismeretlen irányban nem. A 0 mm nem találat.
- Stable: megőrzi a tanult adatokat és nem szűr. Empty: minden törlődik.
  A Setup lista külön jelöli a közvetlen, pótolt (*), nyitott és
  ismeretlen (?) rekeszeket. A lefedettségi mód újratanulással változtatható.
- Régi profilok betöltéskor megtartják a teljes körinterpolációs módjukat.
  Az Új kalibrálás új hátteret tanul a megfigyelt lefedettségi móddal.

A Margin (alapból 44 mm) a háttértől számított levonás, a Minimum
(alapból 15 mm) a LiDAR körüli holtsáv. Ha távolról nem jelenik meg
a pont, először a nyers PointReceived réteget ellenőrizd. Ha ott sincs,
a geometria, felület, távolság vagy hardveres mérési lehetőség vizsgálandó.
Quality szűrő használatakor a 0 minőségű, 0 mm-es minták már a
Threshold előtt kieshetnek, ezért a nyitott irány tanításához célszerű
a Quality-t kikapcsolni az első próba során.

### Orientáció

A bemenő **converted** (x,y) párra először a szögirány megfordítása (y → −y),
majd forgatás, végül eltolás kerül. A forgatás képlete:
x' = x cos(a) − y sin(a) + OffsetX, y' = x sin(a) + y cos(a) + OffsetY.
A Setup ablakban 0°, 90°, 180° vagy 270° választható, az X és Y tükrözés és az előjeles
eltolás külön állítható. A korábbi fájlok tetszőleges szöge olvasható marad. Az eredeti X/Y érintetlen.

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

## Játékhost-integráció (új közös vezérlő)

A játékmegjelenítő főablak egyetlen `LidarController` példányt birtokol.
A LiDAR kezelő gomb ugyanarra a vezérlőre nyit szonárt; ha a
játékhost aktív, az ablakban megfigyelhető a nyers és szűrt pontfolyam, de
a parancs- és profilszerkesztés zárolt. A diagnosztika bezárása nem állítja
le a játékhost LiDAR-ját. A LiDAR KI gomb a host munkamenetét lezárja,
felszabadítja a portot, és visszaadja a diagnosztikai szűrőláncot.
A főablak bezárásakor a közös vezérlő is felszabadul.

A `GameHostLidarSource` a közös vezérlő játékhost-adaptere. Az alap fizikai
lánc Quality → Threshold → Orientation → Window, de minden láncszem
szerkeszthető, törölhető, átrendezhető, menthető. A varázsló az öt pont
elfogadásakor a **Kalibráció** szűrőt telepíti vagy frissíti. Régebbi
profil megnyitásakor az öt pontból automatikusan készül ilyen láncszem;
újabb profilból a szándékosan törölt szűrő nem kerül vissza.

A **Converter** tengelyenkénti lineáris átszámítást ad fizikai
ConvertedX/Y koordinátákon. A **Kalibráció** a nyers poláris mérésből
homográfiát (szükség esetén affin leképezést) számít a négy sarokkal,
az ötödik ponttal ellenőrzi a hibát. A tényleges kimenet a
`LidarPoint.ScreenX/ScreenY` referencia-pixelpár; a ConvertedX/Y
milliméteres marad. A játékhost ebből a pixelpárból dolgozik, csak
azonos képarányú felbontásváltást skáláz. Az utolsó aktív Kalibráció
szűrő a mérvadó. Érvényes, az aktuális kijelzőhöz és vetítési
eltoláshoz tartozó kalibráció nélkül nincs játék-kattintás.

A Kalibráció (5 pont) a Filterek legördülő listában érhető el. A kártya Setup gombjával az öt nyers szög/távolság és
az öt pixelcél, a referenciafelbontás, valamint a bekapcsolás
szerkeszthető. Az Ellenőrzés / élő szonár előnézet az érvényes szerkesztési másolatot ideiglenesen a tényleges láncba teszi, ezért az öt referenciahely és a következő mérés eredménye ellenőrizhető. A játékbemenet szerkesztés alatt szünetel. Hibás módosítás nem cseréli le az utolsó érvényes előnézetet; Cancel visszaállítja az eredeti szűrőt. Save után a következő mérés már az új leképezést kapja, az eredeti pontláthatóság megmarad.
Az aktív kalibráció külön mentésével a fájl is frissül. A Pontok
kapcsoló külön aránytartó pixelvásznat nyit a fizikai szonár mellett.

A Threshold kártyáján a **Határgörbe (tárolt)** külön kapcsolható, a Setup ablakban is. A szín, Pontok és Határgörbe kapcsolók mérés/hardverparancs közben is használhatók, a tárolt görbe friss pont nélkül is megmarad. Folytonos
vonallal a 360°-os tárolt távolságok, Collect alatt a tanulás előnézete,
Active állapotban szaggatva a margin-nal csökkentett határ és a
minimumtávolság köre látszik. A kapcsoló és a görbe színe a profilban
menthető, és a pontok kapcsolójától független.

### Betanítás és betöltés

1. Keresés, LiDAR BE. Már csatlakozott azonos eszköz esetén a meglévő
   portot használjuk; másik eszközt előbb le kell kapcsolni.
2. Kalibrálás: 10 másodperces háttértanulás, a fal előtt ne legyen
   mozgó tárgy. Új kalibrációnál a GameHost megfigyelt lefedettséget használ.
3. Legfeljebb 256 pozitív mintát tárol fokonként. A host legalább 30
   közvetlenül megfigyelt (mért vagy nyitott) szöget igényel. A diagnosztikai
   Threshold szerkesztőjében újratanulás előtt választható a módszer.
4. Állítsd be a tájolást és a fizikai téglalapot; az öt pontot a meglévő
   varázslóban mérd meg. Mentéskor az eddigi profilformátum megmarad,
   kiegészül a teljes host `LidarConfigJson` mezővel és a vetítés
   eltolásával. A régi 360 elemű háttérprofilok importálhatók, egész
   milliméterre kerekítve. A fájlhely és a sorozatszám/kijelző társítás
   nem változik. A korábbi pontossági figyelmeztetés továbbra is
   enged felhasználói elfogadást, ha a homográfia számítható.
5. Betöltéskor ugyanazon eszköz/kijelző profilja és minden hozzá tartozó
   fizikai határ visszaáll. Az új profil a scan módját és a vetítés
   eltolását is megőrzi. Azonos képaránynál megmarad a korábbi
   koordinátaátméretezés; eltérő aránynál nincs játékérintés.
6. A tényleges találatlistába csak aktív háttérrel, érvényes ötpontos
   leképezéssel és a milliméteres, valamint a vetített pixelhatárokon
   belül kerülnek pontok. A tesztablak ugyanazokat a koordinátákat
   használja, a gomb második megnyomásával bezárható.

### Teljesítmény és kommunikáció

- A pontszögek trigonometriai függvénypárja együtt számolható; az
  orientáció állandó szöge és a Converter két skálaegyütthatója cache-elt.
- Az eseményfeliratkozók tömbje csak változáskor készül újra;
  a soros timeout ellenőrzés nem hoz létre mérésenként Stopwatche-ot.
- A CutCount 100 bejegyzésének legközelebbi és legrégebbi elemét egy
  bejárásban keressük. A szonár változatlanul minden pillanatnyi
  fordulatpontot rajzol; a guruló diagnosztikai listák a legutóbbi
  1000 pontot tartják, a teljes számláló tovább nő.
- A host tesztelőzmény legutóbbi 200 pontját rajzoljuk, 100 ms-os
  kötegekben. A fő mini-szonár pontfelhője DrawingContext-alapú, nem
  1200 külön WPF Ellipse vezérlő. A játékbemenet külön, azonnali
  dispatcher-kötegen érkezik; 256 várakozó pont, 250 ms maximális
  várakozási kor. Túlterheléskor a legrégebbi, még nem kezelt pontot
  elengedjük, hogy ne várakozzon másodpercekig a valós találat.
- A Named Pipe protokoll változatlan: `EasyWall.Unity.Hits.v1`,
  normalizált `x;y` sor. Egy aszinkron küldő egyszerre, legfeljebb
  16 várakozó küldés, rövid timeout; a játéktól független manuális
  kattintás, Windows egérháttér és web/built-in input útvonal megmarad.
  A háttérben várakozó automatikus pipe találat egy új kalibráció vagy
  kikapcsolt érintés után már nem küldhető el.

### Automatikus ellenőrzés és hardveres próba

```powershell
dotnet build EasyWall/EasyWall.csproj -c Release
dotnet run --project EasyWall.GeometryTests/EasyWall.GeometryTests.csproj -c Release
dotnet run --project EasyWall.LidarTests/EasyWall.LidarTests.csproj -c Release
```

A LiDAR tesztben a fake transport ellenőrzi a közös portot, a szűrőket,
a mediános profil folytatását és visszatöltését; 100 000 pont hat aktív
szűrővel fut át a pipeline-on. Az időmérés és az allokáció diagnosztikai
érték, nem hardveres A1 mintavételi sebességmérés. A Windows build a
main ágra érkező EasyWall-változásra is elindul a meglévő Actions
workflow-ban (ha a repó Actions futtatása engedélyezett).

Valós A1M8 + vetítő ellenőrzési lista: QuickSetup és host átvétel egyetlen
porton, normál/Force scan, régi kalibráció betöltése, új 10 mp + 5 pontos
kalibrálás, új profil visszatöltése, határon kívüli és belüli találat,
tesztablak nyitás/zárás, Unity Named Pipe, Windows egér, webes és
beépített kattintás/húzás, programbezárás után a port felszabadulása.
A korábbi vezérlőmodul, annak ablaka és az elavult, már nem használt
érintésdetektor teljes forrása törölve lett. Az EasyWall kizárólag a
`LidarController`-t használja; későbbi hibák javítása ebben történik.
Az ötpontos GameHost-kalibrációk és a LiDAR konfigurációk fájlformátuma
változatlanul támogatott. A régi önálló diagnosztika helyi mentéseit
nem töröljük a felhasználó gépéről, de a régi profilformátumnak nincs
külön aktív betöltője. A fizikai hardveres próba továbbra is szükséges.


## Fizikai elhelyezés, orientáció és több kijelző

Az **Új kalibrálás** alapértelmezésben grafikus elhelyezést kér.
A LiDAR a vetített képen kívül bárhová húzható, a sarkoktól átlósan is.
A sárga 0° nyíl végpontját húzva vagy a négy iránygombbal válaszd ki
a valódi 0° irányt. A lila nyíl a 90° irányát jelenti; szükség esetén
fordítsd meg a forgásirányt. A rajzon lévő pozíció csak közelítő és a
profilban tárolódik, milliméteres eltolás nem készül belőle: a LiDAR
fizikai origója (0,0) marad.

1. Válaszd ki a tényleges projektort, indítsd az új kalibrációt.
2. A grafikus elhelyezés után a varázsló az egyszerű láncot állítja össze:
   opcionális Quality → Orientáció → Threshold → opcionális Window → Kalibráció.
   Az első új kézi kalibrációnál a Quality és Window alapból ki van véve.
   A régi Converter/CutCount és további példányok nem kerülnek az új láncba;
   megszakításkor az eredeti lánc és a tanult adatok visszaállnak.
3. Ne érj a falhoz a 10 másodperces háttértanulás és a 2 másodperces
   üres háttérellenőrzés alatt. A háttér nyers poláris szögekhez kötött.
4. Mérd be az öt jelzett célpontot. A négy sarok alapján számított modell
   az ötödik, középső ponttal ellenőrizhető. A maximális megengedett hiba
   1280×800 felbontásnál 30 pixel, más felbontásnál az átlóval arányos.
   Hibás tájolás, elfajult modell vagy nagy hiba esetén nincs mentés.
5. A végső ellenőrzéshez engedd el a falat; legalább 2 mp friss,
   képen belüli találat nélküli szkennelés szükséges. Ha ismét pont érkezik,
   az elfogadás visszatiltódik.
6. Az opcionális Window a végleges kalibrált vászon inverz sarkainak
   befoglaló téglalapját kapja 50 mm ráhagyással. A Kalibráció szűrő
   a Window hiányában is kizárja a vásznon kívüli találatokat.

Ellenőrizd a szonáron a képkörvonal és az opcionális Window egymáshoz
viszonyított helyét, illetve a tesztképernyőn a valódi találatokat.
A Windows virtuális asztal előjeles monitorpozícióját csak a végső
egér/ablak-leképezés használja. A Named Pipe továbbra is normalizált
játékkoordinátát kap. Másik fizikai kijelző, elfordítás vagy eltérő
képarány esetén ellenőrizd és szükség esetén kalibráld újra.

A LiDAR csak a saját mérési síkjában lát: döntött, a faltól elszakadt
mérési sík vagy kitakart sarok esetén fizikai korrekció szükséges.

### Opcionális vezetett kerületbejárás

Az **Automatikus tájolás kerületbejárással (opcionális)** jelölőnégyzet
alapból ki van kapcsolva. Bejelölve a varázsló megtartja a korábbi,
kilenc jelzett ponttal végzett kerületbejárást és az újabb háttértanulást.
Az automatikus tájolás a legközelebbi 0/90/180/270° irányt választja,
nem tetszőleges szöget. A hozzávetőleges Window-határokat a végleges
ötpontos kalibráció után a teljes vászon inverz sarkai váltják fel.
A kerületbejárás aktív Thresholdot igényel. A végső pontossági és
üres háttérellenőrzés ebben az üzemmódban is kötelező.
