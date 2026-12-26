# RPLIDAR – betanítás, kalibrálás és találatfeldolgozás

Ez a dokumentum az EasyWall jelenlegi RPLIDAR-vezérlését ismerteti a SLAMTEC RPLIDAR A1/A1M8 standard szkennelési protokolljával. A betanítás célja, hogy a rögzített környezet mérései ne váljanak játék-találatokká, a vetített felület előtt megjelenő ujj vagy labda helye pedig a vászon megfelelő koordinátájára kerüljön.

## 1. Mit kell betanítani?

A programban három külön fogalmat kell megkülönböztetni.

| Fogalom | Feladat | Megvalósítás |
| --- | --- | --- |
| Háttértávolságok tanítása (SonarMax) | Megtanulja az üres környezet távolságát 360 egyfokos irányban. Ebből dönthető el, hogy egy új mérés a háttér előtt van-e. | [RplidarLearning.cs](RplidarLearning.cs) |
| Kézi XY-referenciapont-tanítás | A különálló RPLIDAR vezérlőablakban kézzel megadott, tetszőleges egységű X/Y koordinátákra képez le. Legalább 3 pont kell hozzá. | [RplidarCoordinateCalibration.cs](RplidarCoordinateCalibration.cs), [MainWindow.xaml.cs](../MainWindow.xaml.cs) |
| Ötpontos vetítési kalibráció | A játékablakhoz tartozó vászon pixelkoordinátáit tanulja meg. Négy szélső pontból számítja a leképezést, az ötödik középső ponttal ellenőrzi a pontosságot. | [CalibrationSession.cs](../GameHost/CalibrationSession.cs), [ProjectionCalibration.cs](../GameHost/ProjectionCalibration.cs), [GameHostWindow.xaml.cs](../GameHostWindow.xaml.cs) |

A faljáték használatakor az első és a harmadik együtt szükséges. A kézi XY-tanítás a különálló vezérlő diagnosztikai lehetősége, nem előfeltétele az ötpontos játék-kalibrációnak.

## 2. A játék betanítása – lépésről lépésre

### 2.1. Előkészületek és csatlakozás

1. A LiDAR-t stabilan rögzítsük úgy, hogy a forgó mérési síkja a vetített fal/vászon előtt haladjon, és az ujj vagy az odadobott labda áthaladjon ezen a síkon. Ha a szenzor csak a fal síkjától távolabb látja az ujjat vagy labdát, a mért pont eltérhet a tényleges falérintéstől.
2. Kapcsoljuk be a kivetítőt, válasszuk ki a célkijelzőt, és állítsuk be a vetítés szélességét, magasságát és eltolását. A beállítások a végleges játékhelyzetet tükrözzék.
3. Az EasyWall játékablak LiDAR részében kattintsunk az **Eszközök keresése** gombra. A felderítés a COM-portos eszközök közül név, illetve ismert USB-azonosító alapján keresi a jelölteket, és a GET_INFO paranccsal igazolja a LiDAR válaszát.
4. Válasszuk ki az eszközt, majd a **LiDAR BE** gombot. A program megnyitja a soros kapcsolatot, ellenőrzi az eszköz egészségi állapotát, elindítja a motort és a szkennelést. A Normal mód az alapértelmezett; Force mód is választható. Express mód nincs megvalósítva.
5. Egyszerre csak egy vezérlőablak használja a fizikai COM-portot. A különálló RPLIDAR vezérlőben ne nyissunk második kapcsolatot, amíg a játékablak szkennel.

A LiDAR vezérlő sorozatszám alapján azonosítja az eszközt, tehát a COM-port száma változhat az újracsatlakozások között.

### 2.2. Első szakasz – az üres környezet megtanulása

1. Nyomjuk meg a **Kalibrálás** gombot. A játék-kattintás letiltódik, és az új kalibráció idejére törlődik az aktív vetítési leképezés.
2. A program megnyitja a kalibrációs vetítőablakot, és elindítja a 10 másodperces háttértanítást.
3. A visszaszámlálás alatt ne nyúljunk a falhoz, ne álljunk a mérési síkba, és ne dobjunk labdát. A fix környezetet szeretnénk megtanulni, nem az előtérben mozgó tárgyakat.
4. A tanítás automatikusan befejeződik. A GameHost legalább 30 valóban mért szögrekeszt vár el (interpoláció előtt); ennél kevesebb esetén hibát jelez. Siker esetén a tanult körvonal megjeleníthető, és a keret beállítható.

Az üres környezet ismert távolsága a háttérreferencia. Ha például adott szögnél a háttér 2000 mm, akkor az üres térben ismét 2000 mm körüli mérés nem lesz előtér-találat, ha a beállított eltérési küszöb 40 mm.

#### Hogyan számolja a referenciát a program?

- A vezérlő a standard csomagból kiolvassa a szöget és a távolságot. A szögirány korrekciója és az eltolás után az eredményt a 0–360 fokos fél-nyílt tartományba normalizálja: 360 fok már 0 fok.
- A `Begin()` minden régi referenciát és mintát töröl. A tanításhoz 360 mintalista tartozik, fokonként egy.
- A pozitív, véges távolságot a szög lefelé kerekített egész részéhez tartozó rekeszbe teszi. A program egy rekeszbe legfeljebb 256 távolságmintát gyűjt.
- A `Finish()` a legalább 3 mintával rendelkező rekesz mintáit rendezi, és a középső (páros elemszámnál a felső középső) értéket választja. Például 1990, 2000, 2010 mm mérésekből 2000 mm lesz a referencia. Egy átmeneti szélsőséges visszaverődést így kisebb valószínűséggel tanul be.
- A `MeasuredAngleCount` a valóban mért rekeszek száma, még a hiányok kitöltése előtt.
- Legalább két ismert rekesz esetén a `FillCircularGaps()` a mért irányok között lineárisan interpolál. A 359° és 0° közötti átmenetet is kezeli. Kevés valós mérésből keletkezhet 360 kitöltött rekesz, ezért a feltöltött rekeszek száma önmagában nem minőségmutató.
- A `LearnedAngleCount` a kész, mért és interpolált rekeszek összesített száma. A `GetLearningPreview()` még tanítás közben is visszaadja a meglévő minták mediánját.
- A betanítás során a szűrő nem küld ki `DeviationDetected` eseményt; a normál pontesemények továbbra is rendelkezésre állnak.

### 2.3. Tájolás és érzékelési keret

A háttértanítás befejezésekor a program a tanult körvonal előjeles milliméteres X/Y értékeiből automatikusan felvesz egy kezdeti téglalapot. Ezt ellenőrizni és pontosítani kell.

- **Elforgatás:** 0°, 90°, 180° vagy 270°.
- **Vízszintes / függőleges tükrözés:** az elforgatás után az X, illetve Y előjelének megfordítása.
- **Bal, Jobb, Fent, Lent:** a fizikai érzékelési téglalap szélei milliméterben, a LiDAR középpontjához képest. Negatív érték is megadható, a keret el is tolható a LiDAR origójától.
- **Minimum:** a LiDAR-hoz túl közel mért pontokat kizáró távolsághatár (alapérték 150 mm).
- **Eltérés:** a háttérreferenciához képest ennyivel közelebb kell lennie az objektumnak (alapérték 40 mm).

A tájolás módosítása ebben a szakaszban újra meghatározza a kezdeti fizikai keretet, ezért a kézi határértékeket a végleges tájolás kiválasztása után célszerű beállítani. A négy határ nem képernyőpixel, hanem milliméter. A szenzorhoz képesti origó nem feltétlenül esik egybe a vászon bal felső sarkával.

A határok és távolságok a csúszkák vagy a számmezők segítségével szerkeszthetők. A számmezőt Enterrel vagy fókuszváltással lehet érvényesíteni.

Ha kész, nyomjuk meg a **Tájolás és határok kész – Ponttanítás indítása** gombot.

### 2.4. Második szakasz – az öt vetített pont

A vetítőablak egyenként megjeleníti a következő célpontokat, a vetítési szélességhez és magassághoz viszonyítva:

| Sorszám | Pont | X | Y |
| --- | --- | ---: | ---: |
| 1 | Bal felső | 7% | 7% |
| 2 | Jobb felső | 93% | 7% |
| 3 | Jobb alsó | 93% | 93% |
| 4 | Bal alsó | 7% | 93% |
| 5 | Közép | 50% | 50% |

Azért nem a pontos széleken vannak a célok, hogy könnyebb legyen őket stabilan megérinteni.

Mindegyik pontnál:

1. Kattintsunk a **Pont mérésének indítása** gombra.
2. Érintsük meg pontosan a piros vetített célpont helyét, és tartsuk stabilan az ujjunkat a LiDAR mérési síkjában. A mérés 450 ms kezdeti várakozással indul, ezért ne vegyük el túl korán az ujjat.
3. Várjuk meg a **KÉSZ** visszajelzést és a szükséges mintaszámot. Alapértelmezésben 5 minta kell; a felületen ez 1–50 között állítható. Csak a háttérszűrőn átjutott eltérések használhatók.
4. Vegyük el az ujjunkat, majd legalább 350 ms találatmentes idő elteltével nyomjuk meg a **Rendben – pont rögzítése** gombot. A minta nem rögzül automatikusan az ujj elengedésekor.
5. Ismételjük meg a következő célponttal.

A `CalibrationSession` a mért pontokat először LiDAR X/Y milliméterekké alakítja. A korábban elfogadott pontokhoz 120 mm-nél közelebbi méréseket figyelmen kívül hagyja. A minták az utolsó elfogadott mérés körüli, legalább 30 mm-es vagy a LiDAR-tól mért távolság 10%-ának megfelelő körbe kell essenek. Rögzítéskor a megfelelő minták X és Y mediánjából számít vissza szöget és távolságot, és ezt összepárosítja a célpont ismert képernyőpixel-koordinátájával.

Ha rossz pontot rögzítettünk, az **Előző pont újramérése** gombbal vissza lehet lépni. Az **Újrakezdés** a háttértanítást is újraindítja.

### 2.5. Ellenőrzés és mentés

A harmadik ponttól már számítható egy ideiglenes affin leképezés; a negyedik pont után a program projektív (homográfiás) modellt épít fel az első négy pontból. Az ötödik ponttal ellenőrzi a középponti eltérést pixelben. A középső pont nem ötödik illesztési egyenlet, hanem független ellenőrzőmérés.

Az 50 pixelnél nagyobb középponti hiba pontossági figyelmeztetést eredményez. Érdemes ilyenkor újramérni a hibás pontokat, nem pedig automatikusan elfogadni a figyelmeztetést. Az **Elfogadás és mentés** öt rögzített pont után menti a méréseket akkor is, ha a geometria pontatlan vagy nem invertálható. Érvényes, kiszámítható modell esetén a játék-kattintás automatikusan bekapcsol; nem kiszámítható modellnél nem működik.

## 3. Mentett kalibráció használata a következő indításkor

1. Ne mozdítsuk el a LiDAR-t, vetítőt vagy vásznat a mentéshez képest.
2. Válasszuk az elmentett kalibrációhoz tartozó célkijelzőt és ellenőrizzük a vetítés aktuális helyét, méretét és eltolását.
3. **Eszközök keresése**, eszközválasztás, majd **LiDAR BE**.
4. Kattintsunk a **Mentések frissítése** gombra, válasszuk ki a listából a megfelelő kalibrációt, majd kattintsunk a **Kalibráció betöltése** gombra.
5. A program rögtön felépíti az aktív vetítési modellt, alkalmazza a mentett érzékelési határokat, távolságküszöböket, tájolást és a háttérreferenciát (ha a mentésben 360 elemű tömb van). Érvényes modell és futó szkennelés esetén automatikusan bekapcsolja a LiDAR játék-kattintást.
6. Nyissuk meg a tesztképernyőt, és ellenőrizzük a vászon több pontját, ne csak az öt referenciahelyet.

A vetítési profil eszközsorozatszámhoz és kijelzőazonosítóhoz kötött. Ha csak a felbontás változik, de a fizikai vetítés azonos marad és a képarány egyezik (megengedett eltérés 0,5%), a program a mentett célpontok pixelkoordinátáit átskálázza. Más képarány, vetítési helyzet, szenzor- vagy vászonpozíció esetén új kalibráció szükséges.

**Fontos:** a mentés a vetítés méretét tartalmazza, a vetítés aktuális eltolása azonban külön játékablak-beállítás; a szögirány és szögeltolás vezérlőbeállítások, nem az ötpontos profil mezői. A betöltés ezeket nem állítja vissza külön a vetítési profilból. Régi profilban a háttértömb hiányozhat; ilyen esetben ellenőrizni kell, hogy ténylegesen van-e megfelelő referencia. A mentett kalibráció nem helyettesíti a fizikai elrendezés ellenőrzését.

## 4. Hogyan jut el egy mérés a tényleges vászonkoordinátáig?

### 4.1. Adatfolyam

```text
RPLIDAR: szög, távolság, minőség, fordulatjel
             |
             v
RplidarController.ReadScanLoop()
  -> szögirány, szögeltolás, normalizálás
  -> pont- és fordulatpufferek
             |
             v
RplidarLearning.Process()
  -> tanítás: mintagyűjtés, nincs eltérésesemény
  -> egyébként: háttér + geometriai és távolságszűrés
             |
             v
DeviationDetected (elfogadott előtér-eltérés)
             |
             +--> kézi XY affinnal: opcionális X/Y eseményadat
             |
             +--> GameHost: ötpontos modell -> vászonpixel (X,Y)
                    -> valódi találatnapló és tesztképernyő
                    -> engedélyezett játékérintés / kattintás
```

A `PointReceived` ettől függetlenül minden dekódolt pontot jelez. A háttérszűrt `DeviationDetected` nem jelent önmagában érvényes játék-találatot: ehhez az aktív vetítési modell és a játék további feltételei is szükségesek.

### 4.2. Fizikai határértékek és előtérszűrés

A LiDAR polárkoordinátát mér: szög (`a`) és távolság (`r`, milliméter). A vezérlő ezt a szűréshez derékszögű koordinátákra alakítja:

```text
u = r * cos(a)
v = r * sin(a)
```

A trigonometriához a szöget fokból radiánba váltja. Az eredményre a program a beállított forgatást, majd a tükrözéseket alkalmazza. A négy érzékelési határhoz már ezeket az orientált fizikai X/Y értékeket hasonlítja. A szemközti határoknál minimumot és maximumot képez, a határon lévő pontot is elfogadja.

A szűrés sorrendje a `RplidarLearning.Process()` metódusban:

1. Nem pozitív vagy nem véges távolság: elutasítás.
2. Aktív tanítás: mintagyűjtés, nincs találat.
3. Nincs pozitív referencia az adott szögrekeszben: elutasítás.
4. A mért pont a tájolt fizikai téglalapon kívül van: elutasítás.
5. Ha a LiDAR origója a téglalapon belül van, a mérési sugár téglalapból kilépési távolsága tovább szigoríthatja a hátteret. Az effektív referencia a tanult távolság és a kilépési távolság közül a kisebb. Ha az origó kívül van a kereten, csak a téglalap-tagságot és az eredeti tanult távolságot használja.
6. A mért távolság kisebb a minimumnál: elutasítás.
7. Ha az effektív referencia mínusz mért távolság kisebb a milliméteres eltérési küszöbnél: elutasítás.
8. Egyébként eltérésesemény.

Példa: 2000 mm háttér, 150 mm minimum, 40 mm eltérési küszöb és megfelelő fizikai keret esetén:

| Mért távolság | Eredmény |
| ---: | --- |
| 1990 mm | Nem találat, 10 mm eltérés. |
| 1960 mm | Találat, pontosan 40 mm közeledés. |
| 1800 mm | Találat, 200 mm közeledés. |
| 2100 mm | Nem találat, a háttérnél távolabb van. |
| 100 mm | Nem találat, a minimumtávolság alatt van. |

A táblázat feltételezi, hogy a fizikai keret nem csökkenti tovább a 2000 mm referenciát. A példában a 1800 mm-es találat előjeles különbsége −200 mm, a százalékos különbsége −10%.

**Jelenlegi implementációs sajátosság:** a `DeviationThresholdPercent` / `ThresholdPercent` értéket a rendszer tárolja, de a `Process()` elfogadási feltétele az abszolút milliméteres eltérés, nem a százalék. A százalékos különbséget eseményadatként kiszámolja. A csomag minőségjelzőjét is dekódolja, de a jelenlegi háttérszűrő nem szűr vele. Ha az eltérési küszöböt 0 mm-re állítjuk, az effektív háttérrel azonos távolság is átjuthat.

### 4.3. Leképezés a vetített vászonra

A vetítési modellhez az eredeti korrigált szögből és milliméteres távolságból számított kartéziánus koordináták kerülnek. A képernyő forgatását/tükrözését az illesztési együtthatók már tartalmazzák, ezért a fizikai kerethez használt forgatást és tükrözést nem szabad még egyszer rájuk alkalmazni.

Négy referencia esetén a homográfia képlete:

```text
X = (a*u + b*v + c) / (g*u + h*v + 1)
Y = (d*u + e*v + f) / (g*u + h*v + 1)
```

A nyolc együtthatót a négy mért LiDAR-hely és a négy ismert célpixel közötti egyenletekből határozza meg a `ProjectionCalibration.TryCreate()`. Ha a nevező közel nulla vagy nem véges eredmény születik, a `Transform()` nem ad koordinátát. Három pont esetén affin modell működik, g és h nélkül.

A kalibráció **nem csak az öt kijelölt pontra enged találatot** és nem a legközelebbi referenciahelyre igazít. Minden új, elfogadott mérés saját szögéből és távolságából önálló, folytonos vászonkoordinátát számít. A vászon bal felső sarka (0,0), a jobb alsó geometriai határ (szélesség,magasság). A játékba továbbított koordináta 0-tól a maximális pixelméretig (a felső határ kizárva) használható.

Például egy 1920 × 1080 méretű vásznon az (X=960, Y=270) hely a vízszintes középvonal és a magasság negyedének megfelelő pont, függetlenül attól, hogy az öt referenciapont közül egyik sincs ott.

### 4.4. Valódi találatok, előnézet és tesztképernyő

- A LiDAR mérési lista diagnosztikai eltéréseket is mutathat. Ezeket nem szabad összekeverni a vászonra vetített találatokkal.
- A `RecordActualLidarHit()` csak aktív, kiszámítható mentett vetítési modell, futó szkennelés, befejezett betanítás és megfelelő fizikai határok esetén naplóz. Újra ellenőrzi az orientált fizikai X/Y határokat, majd a modellből számítja a vetítési koordinátát.
- A **Tesztképernyő megnyitása** gomb a kijelölt vetítőn a kalibrált vetítési méretnek megfelelő külön ablakot nyit. Újabb megnyomásra bezárja. A játékablak bezárásakor a tesztablak is bezáródik.
- A tesztablak a fizikai pixeleket a tényleges ablakmérethez arányosan rajzolja: vízszintesen X / vetítési szélesség, függőlegesen Y / vetítési magasság. A piros pontok így a mért helyre kerülnek, nem az öt kalibrációs célra.
- A **Találatok törlése** gomb törli a találatlistát, az előnézetet és a tesztablak pontjait, nullázza a sorszámot. Egy ujj vagy labda több szkennelési mintát is eredményezhet, ezért a diagnosztikai találatszám nem feltétlenül egyezik a játékkattintások számával.

**Határértékek két külön rendszerben:** a fizikai téglalap milliméterben szűr. Az érvényes homográfia ettől még adhat olyan koordinátát, amely a vetített vászon pixelhatárain kívül van. A jelenlegi kódban egy ilyen fizikailag belső eltérés bekerülhet a `Valódi találatok` listájába, a kis előnézet narancssárgával jelezheti a szélén; a nagy tesztablak nem rajzol ki vásznon kívüli koordinátát, és a játék-kattintás sem továbbítja. Ez a különbség megmagyarázhatja, ha a lista számlálója nagyobb a ténylegesen látható piros pontok számánál.

## 5. A külön RPLIDAR vezérlőablak kézi tanítása

Ez a folyamat a diagnosztikai affin kalibrációhoz tartozik, nem kell hozzá az ötpontos GameHost kalibrálás.

1. Kapcsolódjunk a fizikai RPLIDAR-hoz, indítsuk el a motort és a Normal/Force szkennelést.
2. A **Tanulás és eltérésfigyelés** részben kapcsoljuk be a **Tanuló üzemmód** jelölőnégyzetet. Üres környezetben várjunk annyit, hogy elegendő szögrekeszben több minta legyen, majd kapcsoljuk ki. A háttérreferencia automatikusan elkészül és mentődik. Itt a tanítás időtartamát mi választjuk meg (a GameHost 10 másodpercével ellentétben).
3. Az **XY referenciapont-tanítás** résznél kattintsunk az **Új tanítás** gombra. A játékablaktól eltérően saját X/Y értékeket adhatunk meg (például cm vagy saját logikai egység).
4. Adjunk meg pontsorszámot, X és Y értéket. **Pont rögzítése (térképkattintás)** után a radarkör megfelelő helyére kattintva a program a kattintás helyéből szöget és milliméteres távolságot számol. A radarskálának ezért helyesnek kell lennie.
5. Vagy: tartsuk az ujjunkat a kívánt helyen, és válasszuk az **Érintés rögzítése (LiDAR)** gombot. Ehhez legfeljebb 2 másodperces friss előtér-eltérés szükséges.
6. Ugyanaz a sorszám újra felülírható, a **Pont törlése** gombbal eltávolítható a szerkesztett listából.
7. Legalább három, egymástól megfelelően távoli és nem kollineáris pont után kattintsunk a **Tanulás kész** gombra. Több jól elhelyezett pont ajánlott a stabil illesztéshez.
8. A vezérlő az összes kézi pontból legkisebb négyzetes affin modellt számít:

```text
X = a*u + b*v + c
Y = d*u + e*v + f
```

Az együtthatókat két 3×3-as normálegyenlet-rendszer megoldásával határozza meg a `RplidarCoordinateCalibration.Solve()` (Gauss–Jordan-elimináció, főelemkiválasztás). Később bármely elfogadott előtér-méréshez ennek alapján opcionális X/Y érték kerül a `RplidarDeviationEventArgs` eseménybe. A GameHost saját homográfiája ettől független.

A **Profil mentése** és **Profil betöltése** gombokkal névvel ellátott diagnosztikai beállításprofil hozható létre és tölthető vissza.

## 6. Mentési fájlok és kapcsolatuk

Minden fájl az aktuális Windows-felhasználó `%LOCALAPPDATA%\EasyWall` mappája alatt található.

| Hely (EasyWall mappán belül) | Tartalom |
| --- | --- |
| `RPLIDAR\baseline-<sorozatszám>.json` | 360 háttértávolság, eszközsorozatszám, szögirány, szögeltolás. Tanítás befejezésekor az adott eszközre mentődik. |
| `RPLIDAR\coordinates-<sorozatszám>.json` | A külön kézi XY-referenciapontok és azok szögbeállításai. |
| `RPLIDAR\Profiles\<profilnév>.json` | Névvel mentett vezérlőprofil: eszköz, szögirány, szögeltolás, százalékos küszöb, távolságtérkép, radarskála, scan mód, 360 háttérérték, kézi XY-pontok. |
| `GameHost\Calibrations\<sorozatszám>_<kijelzőkulcs>_<időpont>.json` | Az ötpontos vetítési profil: sorozatszám, kijelzőazonosító, UTC mentési idő, öt pont (pixel, szög, távolság és mintaszám), SonarMax, vetítési méret, négy fizikai határ, minimum- és eltérési küszöb mm-ben, forgatás, két tükrözés és kijelzőskálázás. |

A vezérlő a saját automatikus háttér- és XY-mentését csak azonos eszköz, szögirány és szögeltolás esetén állítja vissza. A GameHost friss munkamenetében a **LiDAR BE** törli az automatikusan visszatöltött háttérreferenciát, ha még nincs aktív GameHost-kalibráció. Így nem a külön diagnosztikai mentésből indulnak véletlenül a játék-találatok. Az ötpontos mentést a játékablak **Kalibráció betöltése** gombjával válasszuk ki.

A mentők átmeneti `.tmp` fájlba írnak, majd azzal cserélik le a végleges JSON-t. A memóriabeli `Clear()` műveletek nem törlik a korábbi fájlokat.

## 7. Hibakeresési ellenőrzőlista

| Tünet | Mit ellenőrizzünk? |
| --- | --- |
| Nem található szenzor | Energiaellátás, USB, COM-port illesztőprogram, nincs-e más alkalmazás által megnyitva ugyanaz a port. |
| Van szkennelés, de nincs találat | Van-e háttértanítás, elég-e a ténylegesen mért szögek száma; az ujj vagy labda metszi-e a mérési síkot, nem túl szűk-e a keret vagy túl magas az eltérés/minimum. |
| Üres térben is sok eltérés | Tiszta környezetben tanítsuk újra a hátteret; ellenőrizzük, hogy nincs-e mozgás, a referencia és a határok nem változtak-e meg, illetve a milliméteres küszöb nem túl alacsony-e. |
| A kalibrációs pontot nem fogadja el | Élesítettük-e a pont mérését, megvan-e a szükséges mintaszám, elvettük-e az ujjat, nem túl közel van-e egy korábbi referenciaponthoz. |
| A piros pont elcsúszik | A LiDAR, a vetítő és a vászon rögzítése, aktuális vetítési méret/eltolás, a helyes mentés betöltése, az öt pont pontossága. |
| Vannak nyers eltérések, de nincs valódi találat | Fut-e a szkennelés és ki van-e töltve egy érvényes ötpontos kalibráció, nem aktív-e a betanítás; valóban a beállított fizikai határokon belül van-e a pont. |
| A találatszám nagyobb, mint a látható pontok száma | Több minta kerülhet ugyanarra a helyre, illetve a jelenlegi találatnapló fizikailag belső, de vetítési határon kívülre leképezett pontot is tárolhat. A nagy tesztablak az ilyen pontot nem rajzolja ki. |
| Jól látható pont a tesztablakban, de a játék nem reagál | A LiDAR játék-kattintás legyen engedélyezve, a játék legyen aktív, a megfelelő (beépített, egér vagy Named Pipe) bemeneti mód legyen kiválasztva. |

## 8. Fejlesztői tájékozódás a mappában

| Fájl | Felelősség |
| --- | --- |
| [IRplidarController.cs](IRplidarController.cs) | A teljes vezérlési és mérési interfész: életciklus, események, tanítás, kézi XY-kalibráció, térkép. |
| [RplidarController.cs](RplidarController.cs) | Soros port, motor, szkennelés, A1 standard adatdekódolás, szögkorrekció, pufferek, események. |
| [RplidarLearning.cs](RplidarLearning.cs) | Háttérbetanítás, interpoláció, orientáció, fizikai keret és távolságszűrés, háttérprofil. |
| [RplidarCoordinateCalibration.cs](RplidarCoordinateCalibration.cs) | A kézi referenciapontok affin koordinátaleképezése, egyenletmegoldás, koordinátaprofil. |
| [RplidarSettingsProfile.cs](RplidarSettingsProfile.cs) | Névvel mentett diagnosztikai beállításprofilok. |
| [IRplidarDeviceDiscovery.cs](IRplidarDeviceDiscovery.cs), [WindowsRplidarDeviceDiscovery.cs](WindowsRplidarDeviceDiscovery.cs) | Eltérő platformra cserélhető felderítési szerződés és Windows WMI/COM implementáció. |
| [RplidarProtocol.cs](RplidarProtocol.cs) | Motor és scan parancs nélküli GET_INFO lekérdezés. |
| [RplidarDevice.cs](RplidarDevice.cs), [RplidarInfo.cs](RplidarInfo.cs) | Felismert eszköz, sorozatszám, firmware és diagnosztikai megjelenítés. |
| [RplidarMeasurements.cs](RplidarMeasurements.cs), [RplidarTypes.cs](RplidarTypes.cs) | Mérések, eseményargumentumok, szkennelési módok, kapcsolati és egészségi állapotok. |

A legfontosabb, mappán kívüli kódhelyek: a [GameHostWindow.xaml.cs](../GameHostWindow.xaml.cs) vezérli a két játék-kalibrációs szakaszt, betöltést és diagnosztikát; a [CalibrationSession.cs](../GameHost/CalibrationSession.cs) mintákat rögzít és ötpontos mentést ír; a [ProjectionCalibration.cs](../GameHost/ProjectionCalibration.cs) a pixel-leképezést számítja; a [LidarHitTestWindow.cs](../GameHost/LidarHitTestWindow.cs) a tesztvetítőablakot rajzolja.
