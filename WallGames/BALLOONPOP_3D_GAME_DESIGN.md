# Lufipukkasztó – funkcionális specifikáció és Unity 3D játékterv

**Projekt:** WallGames / BalloonPop  
**Cél:** az eredeti `EasyWall/MiniGames/BalloonPop/index.html` játék **teljes felhasználói funkcionalitásának** megőrzése és továbbfejlesztése valódi, látványos, nagy teljesítményű Unity 3D játékká.  
**Referencia:** az eredeti webes játék forráskódja; **nem** a korábban elkészült, egyszerűsített Unity BalloonPop prototípus.  
**Elv:** a játékszabályok és a felhasználói működés maradnak; a webes Canvas/DOM megvalósítását **nem** kell lemásolni.

## 1. Játékélmény és látványvilág

A játék egy barátságos, élénk, meseszerű, **háromdimenziós kertben** játszódik. Szép gyep, virágágyások, bokrok, fák, kerítés, távoli dombok és kellemes égbolt alkotják a környezetet. A világ kapjon térbeli mélységet, természetes világítást, finom árnyékokat, színátmeneteket, szélmozgást és visszafogott atmoszférikus effekteket. A látvány legyen tiszta, vidám és projektoron is jól olvasható; ne legyen túlzsúfolt.

A lufik **valódi 3D objektumok**: különböző méretűek, enyhén eltérő alakúak, fényesek, lekerekítettek, megfelelő anyaggal és megvilágítással. Folyamatosan **felfelé szállnak**, közben lassan **forognak a térben**, imbolyognak, enyhén oldalra sodródnak és **a szélben lengedeznek**. A felhajtóerő határozottan domináljon: a szél ne fordítsa meg a haladásukat. A lufikon vagy hozzájuk rögzítve lehetnek aranyos kis figurák, díszek, állatkák; ezek is együtt mozognak és finoman lengenek. A luficsomó és a zsinór fizikailag hihetően reagáljon a mozgásra. A forgás során a lufi **ne veszítse el a játékoshoz rendelt, jól felismerhető színét**.

A háttérben a webes játék hangulatát megtartva megjelenhetnek mozgó felhők, madarak, sas, sárkány, esetleg hőlégballon vagy papírsárkány. Ezek térbeli, rétegzett, diszkrét háttérelemek; nem akadályozhatják a lufik megcélzását. A játék kamerája stabil, projektorbarát perspektívát mutat; a lufik különböző mélységi síkokon emelkednek, de **minden található lufi ténylegesen elérhető marad a vetített képernyőn**.

**Megjelenítési elv:** Unity MeshRenderer/SkinnedMeshRenderer, Animator, Shader Graph/anyagok, Particle System vagy VFX Graph, szükség szerint GPU instancing és objektumpool. A játéktér nem Unity UI Image-elemekből áll; a Canvas csak a HUD-hoz és menükhöz kell.

## 2. Belépés, főmenü és csapatok

A WallGames főmenüből a játék kiválasztása után nyíljon meg a **Lufipukkasztó saját beállítómenüje**. A menü vizuálisan illeszkedjen a WallGames szép neon stílusához, a háttérben pedig látszódhat a 3D kert élő előnézete. A menü elemei jól olvashatóak, egérrel, érintéssel és az EasyWall falbemenetével is használhatóak.

### 2.1 Csapat és játékosforrás

- A játék **elsődlegesen a WallGames alkalmazásban kiválasztott aktív csapatot** használja.
- A csapat névvel rendelkezik; a név megjelenik a menüben és az eredményen.
- A csapat tagjai a központi WallGames csapatkezelőből érkeznek. A játék **nem hozhat létre ettől független, eltérő csapatnévsort**.
- A csapathoz tartozó összes játékos legyen megtekinthető, és egyenként állítható legyen, hogy **részt vesz-e az adott menetben**. A csapat összlétszáma és az aktív résztvevők száma külön látszódjon.
- A webes játék **legfeljebb 100 játékost** támogat; az új játékban is legyen lehetőség ennyi tag kezelésére, kereshető/görgethető listával, nem csupán az első öt játékossal.
- A webes változatban a központilag kezelt névsor esetén a nevek/színek zároltak, de a részvétel állítható; ezt a viselkedést érdemes megtartani. A név, szín és csapattagság tartós módosítása a központi csapatszerkesztőben történjen.
- **Ha nincs kiválasztott központi csapat**, legyen önálló, helyi játék mód: opcionális csapatnév, játékos hozzáadása/törlése, név és szín szerkesztése. Alapértelmezésben két játékos. Ez a webes játék önálló használatát őrzi meg.
- A játék beállításai és az adott csapat kiválasztott résztvevői tartósan menthetők és a következő megnyitáskor visszaállnak.

### 2.2 Színek és résztvevők

- Minden aktív versenyzőhöz **egy egyedi lufiszín** tartozik; a szín azonosítja a játékost a játékban, a HUD-on és az eredményhirdetésen.
- A webes játék 100 elemű színpalettával dolgozik. Az első 12 elnevezett szín: **piros, kék, zöld, sárga, lila, narancs, türkiz, rózsaszín, bordó, világoskék, lime, arany**; további árnyalatok `Szín 13` stb. néven.
- Versenyben az aktív játékosok **nem használhatják ugyanazt a színt**. Az indítás előtt legyen érthető hibaüzenet, ha nincs aktív játékos vagy ismétlődő szín van.
- A lufik 3D anyagszínei pontosan kövessék a hozzárendelést; 12 fölött se jelenjen meg tévesen mindig ugyanaz az alapszín.
- Kooperatív módban a színek lehetnek változatosak; a pontszám közös.

## 3. Beállítómenü – a webes játék teljes funkcionalitása

| Beállítás | Lehetséges érték | Jelentés |
|---|---|---|
| Játékmód | **Verseny** / **Kooperatív** | Verseny: a legkevesebb pont nyer. Kooperatív: közös pontgyűjtés. |
| Időtartam | **1, 2, 5 vagy 10 perc** | A teljes menet időtartama. |
| Lufiméret | **50–500%**, 5%-os lépések; alap **120%** | A lufik méretének skálája; 3D-ben egységes, vizuálisan konzisztens méretezés. |
| Lufi alakja | **65–115%**, 5%-os lépések; alap **90%** | A lufi megnyúltsága/arányai; a 3D mesh arányait módosítsa, ne csak a képet. |
| Robbanás mérete | **25–140%**, 5%-os lépések; alap **65%** | A kipukkanási részecskeeffekt mérete/intenzitása. **Nem** a bomba hatótávolságának rejtett változtatása. |
| Kattintásteszt | Ki / Be; a weben alapból **Be** | Minden kattintás/érintés pontos helyén **X jel 1,7 másodpercig**, találattól függetlenül. |
| Csapatnév | Opcionális | Központi csapat esetén az aktív csapat neve. |
| Játékoslista | Maximum 100 fő | Név, részvétel, egyedi szín, összes/aktív létszám. |

A csúszkák mellett az aktuális **százalék mindig azonnal változzon**, és a 3D előnézeten is látható legyen a méret/forma/effekt hatása. A menü legyen átlátható, szépen csoportosított, jól görgethető; ne lógjon le semmi a képernyőről.

## 4. Játékmenet és lufikeletkezés – pontos eredeti szabályok

### 4.1 A lufik megjelenése

- A webes alaptempó **2,4 lufi/másodperc**.
- Versenyben, ha `N > 1` aktív játékos van, a spawn gyakorisága:  
  `spawnRate = ceil(durationSeconds * 2.4 / N) * N / durationSeconds`.  
  Ez azt biztosítja, hogy egy teljes menetre a játékosszín-ciklusok száma egész legyen, tehát **minden résztvevő színéből ugyanannyi lufi keletkezzen**.
- A lufik tulajdonosa versenyben sorban váltakozik: `players[spawnIndex % N].color`. Ez **nem** véletlenszerű színkiosztás.
- Kooperatív módban és egyetlen játékosnál a lufiszín véletlenszerűen választott a webes logika szerinti 12 alapszín közül.
- A webes logika determinisztikus pszeudovéletlen magot használ (`0x5EED1234`) minden menet kezdetén. Unityben is legyen **reprodukálható, tesztelhető** spawn-sorozat, külön véletlenfolyamokkal, ha a látvány véletlenszerűsége zavarná a játékszabályok egyenlőségét.
- A lufik a látható játéktér **alsó részén kívül** születnek, onnan szállnak be és **felfelé távoznak**. Az eredeti 1280×800-as logikai térben az X indulási tartomány `85..1195`, az induló Y `H+70`; a Unity-verzió ezeket kamera-/világkoordinátákra fordítsa.
- A webes alap emelkedési sebesség `65..90` logikai egység/másodperc, a gyors lufiké `110..135`. Unityben ezt **képernyőn érzékelhető sebességként** őrizzük meg, a 3D mélység függvényében korrigálva.
- A lufik **35%-a kicsi**, **38%-a gyors**; a két tulajdonság egyidejűleg is előfordulhat.
- A lufiméret eredetileg: normál sugár `43..60`, kicsi `25..36`, bombalufi `42`, mindez a beállított méretszorzóval.
- A lufik oldalirányban imbolyognak; a weben az X-ingás körülbelül `±9` logikai egység. A 3D változatban a finom szél és a természetes lengés ezt látványosabbá teheti, **de ne tegye kiszámíthatatlanná vagy nehezen eltalálhatóvá** a lufikat.
- A webes lufiknak egyedi kezdő fázisa és forgása van; a Unityben ezt valódi, lassú 3D elfordulás, bobbing, zsinór- és díszmozgás helyettesítse.

### 4.2 Bombalufik

- **Az első hét lufi nem bomba**; utána az egyes lufik **7,5% valószínűséggel** bombák.
- A bomba saját, jól megkülönböztethető 3D modell/anyag és jelzés (például ✹) legyen; ne legyen összetéveszthető a játékosszínű lufikkal.
- Találatkor a bomba **kipukkan**, és minden, a közelében lévő **nem bomba** lufit is kipukkaszt.
- A webes robbanási lánc sugara **240 logikai egység** a lufik középpontjai között. Unityben ennek megfelelő **képernyőn érzékelt / játékmeneti** sugarat kell használni; a 3D mélység ne tegye önkényesen igazságtalanná a hatást.
- A bomba **önmagában nem ad pontot**. A bombával eltalált normál lufik viszont mind megkapják a szokásos pontértéküket és a megfelelő tulajdonoshoz kerülnek.
- A bomba **nem indít más bombákon keresztül láncreakciót** (az eredeti játék nem pukkasztja a szomszédos bombákat).
- A robbanás legyen látványos: színes részecskék, lufidarabok, gyors fényfelvillanás, rövid hang, esetleg enyhe kamerahatás; az effektek nem blokkolhatják a további találatokat.

### 4.3 Lufik és figurák változatai

A webes játék 8 alapszínű lufisprite-ot, több állatfigurát (macska, kutya, nyuszi, panda, csibe, oroszlán, unikornis) és bombát használ. A lufik egy részén (`42%` eséllyel) figura jelenik meg; a figura kiválasztása az eredeti kódban egy háromelemű változóból és egy további fázisfüggő választásból áll, így nem minden felsorolt figura azonos gyakorisággal látható.

**3D továbbfejlesztés:** a figurák legyenek külön, jól felismerhető 3D modellek vagy a lufihoz rögzített 3D dekorációk; kaphatnak egyszerű animációt. A figurák a lufihoz kapcsolódva, a szélben enyhén elfordulva/lengve mozogjanak. A figurák **nem külön pontozható célpontok**: a találat a hozzájuk tartozó lufit pukkasztja.

## 5. Bemenet és találatérzékelés

A játék elsődlegesen **projektoros, interaktív faljáték**: egér, érintés és EasyWall LiDAR-eredetű `hit` esemény ugyanabba a találatfeldolgozó rendszerbe fusson.

- A megjelenített kattintási pont és a tényleges találat **pixelpontosan egyezzen**: sem elcsúszás, sem késleltetett vagy „máshová eső” találat nem elfogadható.
- Unityben `Camera.ScreenPointToRay` és a megfelelő 3D collider/raycast segítségével kell célpontot választani; a találat a **látható lufimeshhez** igazodjon, ne a körülötte lévő nagy, láthatatlan UI-téglalaphoz.
- A kamera, Canvas Scaler, kijelzőfelbontás, projektor és letterbox/pillarbox területek kezelése legyen egységes. A LiDAR normalizált `0..1` koordinátái ugyanazon a kijelzőtranszformáción haladjanak át, mint az egérkattintások.
- Egyetlen találat **egyetlen legelső látható lufit** találhat el; a bombahatás ezután külön dolgozza fel a szomszédokat.
- A játékban a lufik folyamatosan mozognak: a fizikai kattintás időpontjában aktuális pozíciójuk számít. Ne legyen több képkockás UI- vagy inputkésés.
- A tesztüzemmód sárga **X jele pontosan a bemenet helyén** jelenjen meg, és **1,7 mp** alatt tűnjön el. A tesztjelölés ne fogjon el inputot.
- A játéktér és a menük fogadják a falról érkező eseményeket is; menügombokra irányuló találat ne pukkasszon lufit.
- A **szóköz** játék közben szüneteltet és folytat. Szünetben az idő, spawn és mozgás is megáll, a szünet állapota jól látható.
- Az **Escape** játék közben visszalép a **WallGames főmenüjébe**, nem webes böngészőoldalra. A játék lezárása és a félbehagyott eredmény mentésének szabálya legyen egyértelmű; alapértelmezésben a megszakított menet **nem teljesített eredmény**.
- Játék közben a HUD-on legyen jól látható **Szünet/Folytatás** gomb is.

## 6. Pontozás és játékmódok

### 6.1 Pontérték

A webes játék minden kipukkasztott normál lufi pontértékét így számolja:

`pont = (kicsi ? 3 : 1) + (gyors ? 2 : 0)`

| Lufitípus | Pont |
|---|---:|
| Normál, nem gyors | **1** |
| Gyors, normál méretű | **3** |
| Kicsi, nem gyors | **3** |
| Kicsi és gyors | **5** |
| Bombalufi önmagában | **0** |

A pontok mellett a **kipukkasztott normál lufik darabszámát** (`hits`) is tárolni kell.

### 6.2 Verseny – a legkevesebb pont nyer

- **Minden aktív játékos egyszerre játszik** a falon.
- A játékosok lufijai a hozzájuk rendelt színben jelennek meg.
- Ha egy adott színű lufi kipukkan, **annak a színnek a tulajdonosa kapja a pontot**, függetlenül attól, **ki dobta meg vagy érintette meg**.
- Ez fontos: a LiDAR egyetlen falérintésből nem tudja megállapítani, melyik személy lőtt. **Nem** a kattintó személy pontja nő.
- A bomba által kipukkasztott lufik pontjai ugyanígy a saját színük tulajdonosához kerülnek.
- **A legkevesebb pontot szerző játékos nyer.** A HUD és a végeredmény ne írja félrevezetően azt, hogy a legtöbb találat nyer.
- Az azonos pontszámok pontegyenlőséget jelentenek; a dobogón és az eredménylistán ezt külön jelezni kell.

### 6.3 Kooperatív mód

- A résztvevők **közös célért** pukkasztják a sokszínű lufikat.
- A pontok és a találatok egy **közös eredménybe** gyűlnek, nem egy kiválasztott játékos személyes eredményeként jelennek meg.
- Az eredményhirdetés közös csapateredményt mutat.

### 6.4 Egyetlen aktív játékos

- Egy aktív játékos esetén a webes játék külön kezeli az eredményt: a megszerzett pontok összegét mutatja, és a rendezés nem többfős, legkevesebb pontot kereső verseny.
- Unityben is egyértelmű, **egyszemélyes pontgyűjtő** eredményképernyő legyen.

## 7. HUD és szünet

A játék közben a 3D világ fölött külön, olvasható HUD jelenjen meg:

- Csapatnév (ha van).
- Versenyben **minden aktív játékos neve, saját színe és aktuális pontszáma**, akár sok résztvevőnél is használható, görgethető/tömörített elrendezéssel.
- Kooperatív/egyszemélyes módban **közös pontszám és kipukkasztott lufik száma**.
- Hátralévő idő **perc:másodperc** formában.
- **Szünet / Folytatás** gomb, és egyértelmű szünetjelzés.
- Opcionálisan diszkrét pontfelugrás és találati visszajelzés, amely nem takarja a következő célpontokat.

## 8. Menet vége, eredményhirdetés, dobogó

A beállított idő lejártakor a menet automatikusan véget ér. Az időzítő, a lufikeletkezés és a találatkezelés leáll; megjelenik a látványos eredményképernyő.

- **Verseny:** a játékosok **növekvő pontszám** szerint rendezve. A legkevesebb pont az első.
- **Kooperatív:** közös csapateredmény.
- **Egy játékos:** saját pontszám és találatszám.
- **Dobogó:** 1. hely **arany**, 2. **ezüst**, 3. **bronz**. Két játékosnál 2–1 elrendezés, háromnál 2–1–3; több játékosnál a további helyezettek is jelenjenek meg.
- A dobogón **név, játékosszín, pontszám, helyezés** látszódjon. A többi játékos görgethető rangsorban szerepeljen.
- Pontegyenlőségnél a felület **külön szöveggel jelezze az egyenlőséget**. A megjelenített helyezéseket következetesen kell kezelni; az eredeti webes kód sorrendben számozza az azonos pontú játékosokat, de a 3D változatban célszerű közös helyezést megjeleníteni (ez tudatos UX-továbbfejlesztés).
- A dobogó maga is lehet **3D kertbeli színpad**, ünnepi fényekkel, konfettivel, rövid, nem tolakodó animációval.
- **Új játék** gomb visszavisz a beállítómenübe; a beállítások és a résztvevők kiválasztása maradjon meg.
- **Főmenü** gomb visszavisz a WallGames főmenüjébe.
- A teljesített eredmény a WallGames központi eredménykezelőjébe kerül: játék neve, csapat neve, játékosok neve, pontszáma és helyezése. A webes változat `game-result` üzenetet küld a befogadó EasyWall alkalmazásnak; Unityben ezt **natív, közös eredménymentési interfésszel** kell helyettesíteni. Ha ilyen még nincs, külön megvalósítandó integráció.

## 9. Unity-specifikus architektúra

Ajánlott, elkülönített részek:

1. **BalloonPopSettings / TeamAdapter** – központi WallGames csapatadatok, résztvevők, színek, beállítások, mentés/betöltés.
2. **BalloonPopGameController** – állapotgép: Menu → Playing ↔ Paused → Results; Escape → MainMenu.
3. **BalloonSpawnSystem** – determinisztikus lufikiosztás, sebesség, méret, bomba, ritmus, tisztességes színarány.
4. **Balloon3D / BalloonMotion** – mesh, anyag, szél, felhajtóerő, térbeli forgás, zsinór, figura és animáció.
5. **BalloonInputRouter** – egér/érintés/LiDAR normalizált bemenet, pontos kameraraycast, késleltetés nélküli találat.
6. **BalloonScoring** – pontos webes pontozás, bombahatás, tulajdonos szerinti pontadás, rangsor.
7. **BalloonEffects** – poolozott robbanások, részecskék, hangok, visszajelzések.
8. **GardenEnvironment** – szép, optimalizált 3D kert, mozgó dekoráció, fények és kamera.
9. **BalloonMenuUI / BalloonHudUI / BalloonResultsUI** – három önálló, szerkeszthető, reszponzív Unity felület.
10. **WallGamesResultAdapter** – natív eredményátadás a központi rendszernek.

A jelenlegi 2D Canvas-alapú prototípus **nem tekintendő végleges architektúrának**. A játéktér legyen 3D, a felületek pedig szerkeszthető Unity UI-elemek. Ne hozzunk létre minden képkockában új GameObjecteket vagy részecske-UI-kat; használjunk objektumpoolt. A HUD csak értékváltozáskor frissüljön. A 3D megjelenítés optimalizálásához URP, LOD, instancing, megfelelő collider-rétegek és profilozás javasolt.

## 10. Minőség, teljesítmény és automatizált tesztelés

**Elvárt működés:** a kattintás **ott** találjon, ahol a játékos céloz, azonnali visszajelzéssel. A megjelenítés legyen folyamatos, a lufik mozgása és a robbanás ne akadjon meg.

Automatizált tesztek szükségesek legalább az alábbiakra:

- A teljes csapatnévsor betöltése; 1, 2, 5, 12 és 100 aktív játékos kezelése.
- Résztvevők kapcsolása, egyedi színek, ütköző szín miatti indítási hiba.
- A beállítások változásának azonnali kijelzése és következő indításra való megőrzése.
- Lufikeletkezési ritmus és **azonos színmennyiség** minden versenyző számára.
- 35% kicsi, 38% gyors és 7,5% bomba hosszú determinisztikus mintában; az első hét lufi nem bomba.
- Pontozás 1/3/3/5, bombánál szomszédos normál lufik pontozása, bomba önmagában 0.
- Egér, érintés és LiDAR **ugyanazon képernyőpontból ugyanazt a 3D célpontot találja el**.
- Különböző felbontások és képarányok; projektor + második kijelző.
- Szünetben az idő és a lufik megállnak; szóköz folytat; Escape a főmenübe visz.
- A teljes menet végén helyes rendezés, dobogó, pontegyenlőség és eredménymentés.
- Stresszteszt sok egyidejű lufival, sok bombával, sok részecskével, hosszú menettel; Unity Profilerrel CPU/GPU/memória és GC-allocáció mérés.
- A valódi Unity Play Mode, kamera, Input System és 3D raycast ellenőrzése; **a sikeres C#-fordítás önmagában nem elegendő**.

## 11. Elfogadási kritériumok

A játék akkor kész, ha:

1. A webes játék összes itt dokumentált **felhasználói funkciója** elérhető.
2. A játékosok és színek a WallGames központi csapatkezelésével összhangban működnek.
3. A lufik ténylegesen **3D kertben**, felfelé, szélben lengve és térben forogva repülnek.
4. A figurák, zsinórok, bombák, kipukkanások és eredményhirdetés látványosak és egységesek.
5. A találatérzékelés **pontos és gyors**, egérrel és EasyWall-bemenettel egyaránt.
6. A szóköz, Escape, szünet, időzítő és visszalépés hibátlan.
7. A pontozás, a színek elosztása, a bomba és a dobogó az eredeti szabályok szerint működik.
8. A Unity Edit/Play Mode tesztek és a tényleges projektoros ellenőrzés sikeresek.

---

### Forrás és eltérések

- **Funkcionális alap:** `EasyWall/MiniGames/BalloonPop/index.html` a WallGameProvider repóban.
- **Tudatos új követelmény:** valódi 3D kert, 3D lufik és figurák, természetes szél/lengés, 3D effekt, natív Unity-raycast, szünet/folytatás szóközzel, Escape a WallGames főmenübe, korszerű UI.
- **Fontos:** az eredeti webes kód tartalmaz egy `turn` változót és „Következő játékos” feliratú gombot, de az indítás és az eredmény után a játék ténylegesen **egy közös, egyidejű menetet** játszik, nem játékosonként egymás után külön köröket. A Unity-verzió is az **egyidejű többjátékos** működést valósítsa meg.
