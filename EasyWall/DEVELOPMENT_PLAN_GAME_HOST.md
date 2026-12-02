# EasyWall – univerzális játékmegjelenítő fejlesztési terv

> Állapot: **TERVEZET – egyeztetés alatt, implementáció NEM engedélyezett**  
> Verzió: 0.2 · 2026-12-02  
> Repository: `sicsalad/WallGameProvider` · branch: `main`  
> Ezt a dokumentumot minden új követelmény után módosítjuk. Programkódot csak a felhasználó külön, egyértelmű „valósítsd meg” utasítására írunk.

## 1. Cél és alapelvek

Az EasyWall külső, nem saját fejlesztésű játékokat is futtathasson: (1) Unity/Windows EXE, (2) webes játék vagy böngésző. Egyetlen futó játék képe jelenjen meg az EasyWall WPF-ablakába **ágyazott előnézetben**, opcionálisan egy kiválasztott másik kijelzőn (monitor vagy projektor) is. Az előnézetre kattintás és az RPLIDAR által érzékelt falérintés ugyanannak a játéknak ugyanarra a pontjára hasson.

A Windows kiterjesztett asztalát használjuk. A második kijelző lehet közönséges monitor; a projektor csatlakoztatása nem előfeltétel. Az EasyWall előnézete a fő panel része, **nem külön felugró ablak**. A külső program valódi ablaka lehet külön ablak a célkijelzőn; WPF-be történő natív beágyazása nem követelmény, mert sok Unity/DirectX alkalmazásnál megbízhatatlan. A játékablak méretét és kliensfelületét lehetőség szerint rögzítjük, de idegen program esetén teljes garancia nincs.

## 2. Ablakszerkezet és navigáció

- **Új főablak / kezdőképernyő** az alkalmazás indulásakor, két navigációs lehetőséggel:
  1. **RPLIDAR – régi felület**: a meglévő MainWindow funkciói megmaradnak, önálló ablakban megnyithatók.
  2. **Játékmegjelenítő – új felület**: új, önálló WPF-ablak.
- Az új ablakban felülről lefelé: **(A) kijelzőbeállítások keskeny sávja; (B) LiDAR-beállítások; (C) játékforrás és megjelenítés vezérlősávja; (D) nagy, átméretezhető, beágyazott játék-előnézet**.
- A meglévő RPLIDAR-kódot lehetőleg közös szolgáltatásként újrahasznosítjuk; két ablak ne nyisson egyidejű, ütköző kapcsolatot ugyanarra az eszközre.
- A főablakból mindkét funkció elérhető; bezárási/ablak-élettartam szabályok részletezendők.

## 3. A – Kijelzők sávja

### 3.1 Felderítés és lista
- Induláskor és frissítésre a Windows által **jelenleg csatlakoztatott** kijelzők automatikus felismerése.
- Egy **szerkeszthető ComboBox** mutassa a jelenlegi kijelzőket **és** a korábban elmentett, jelenleg nem csatlakozó kijelzőprofilokat.
- Egy elem kiválasztásakor az adatai alatta szerkeszthető mezőkben jelenjenek meg.
- Alapmezők: **név**, **asztali X**, **asztali Y**, **szélesség**, **magasság** (pixel). Az X/Y a Windows virtuális asztalának bal felső koordinátája; negatív is lehet.
- Javasolt további, automatikusan felismert metaadatok: eszközazonosító / monitorazonosító (ha elérhető), elsődleges kijelző jelzője, online/offline állapot, DPI/skálázás, forgatás, felbontás és munkaterület. Ezek közül a megbízhatóan felismert hardverazonosítót tároljuk, a változó Windows-koordinátákat induláskor újraellenőrizzük.
- A felismert **tényleges** adatok és a felhasználó által **felülírt / mentett** adatok külön kezelendők. Egy mentett profil nem jelent fizikailag létező kijelzőt.

### 3.2 Szerkesztés és perzisztencia
- Kiválasztott kijelző neve és konfigurációs mezői átírhatók; validáció: pozitív méretek, érvényes koordináták, egyedi profilazonosító.
- **„Összes mentése”** gomb; kijelzőnként **törlés ikon**. Törlés után a mentett profil megszűnik, de egy továbbra is csatlakoztatott kijelző automatikus felismerése miatt újra megjelenhet a felderített listában. Ezt a felületen egyértelműen jelezni kell.
- A beállítások automatikusan megmaradnak következő indításra; **mentés gomb + tartós tárolás** (pl. JSON a `%LOCALAPPDATA%\EasyWall\` alatt). A nem mentett szerkesztések és az automatikus mentés pontos szabálya még eldöntendő.
- A felső sáv csak a célkijelzők konfigurációját kezeli; attól, hogy kijelzőt választunk, **nem kötelező** azonnal képet megjeleníteni rajta.

## 4. B – LiDAR sáv

- Kompakt, 1–3 eszközt kezelő ComboBox vagy rövid ListBox; jellemzően egy RPLIDAR A1M8.
- Kiválasztáskor alapadatok: modell, sorozatszám, COM-port, firmware/hardververzió, kapcsolat állapota; a meglévő eszközfelismerést és sorozatszám szerinti azonosítást használjuk.
- **LiDAR bekapcsolás:** ha nincs kapcsolat, eszközök felderítése → csatlakozás → **health lekérdezése** → motor indítása → kiválasztott szkennelés indítása. Ha már van kapcsolat, nem csatlakozik feleslegesen újra, csak a szükséges lépéseket végzi el.
- **LiDAR kikapcsolás:** szkennelés leállítása, motor leállítása. A soros kapcsolat bontása külön döntés; a felhasználói leírás szerint nem feltétlenül szükséges minden kikapcsoláskor.
- Szkennelési mód kiválasztása: **Normal / Force**; nem támogatott mód (pl. Express, ha az A1M8 nem támogatja) ne legyen választható.
- **Health ikon / tooltip:** legutóbbi health állapot és lekérdezési idő, valamint élő státusz: kapcsolat / motor / szkennelés / hiba. A health lekérdezés nem azonos a folyamatos működési státusszal.
- **„Kalibrálás” mód gomb:** belépés/kilépés; **a kalibrálás pontos lépéseit később adja meg a felhasználó**. Kalibrálás után normál érintésérzékelés és kattintástovábbítás.
- A régi felület tanult távolságprofiljai és referencia-pontjai megőrzendők; új kalibrációs eljárás később pontosítandó.

## 5. C – Játékforrás és megjelenítés vezérlősávja

- Forrástípus: **Web URL** vagy **külső program / Unity EXE**. Az első tervezési körben az URL megadása és megjegyzése elsődleges; az EXE indítását a terv tartalmazza, részletei később pontosíthatók.
- **Szerkeszthető URL mező**, előző URL-ek megjegyzése és visszaválasztása; érvényes cím betöltésekor a webes játék az előnézetben jelenjen meg. Hibás/nem elérhető URL esetén látható hiba.
- **Célkijelző kiválasztása** a fenti mentett/felderített kijelzők közül. Nem elérhető kijelzőre ne próbáljunk képet áthelyezni; jelezzük és ajánljunk aktív monitort.
- **„Tükrözés / megjelenítés a célkijelzőn”** kapcsoló: BE = ugyanaz a futó játék megjelenik a célmonitoron/projektoron is; KI = csak a WPF-előnézet marad, amennyiben a választott megjelenítési technológia ezt támogatja.
- **Játék mérete**: állítható cél-játékfelbontás / kliensfelület (pl. 1280×800), és ettől függetlenül az **EasyWall előnézet mérete** (panelen belül, aránytartó átméretezéssel). Az eltérő képarányból eredő üres szegélyeket figyelembe kell venni.
- Külső Unity/EXE: lehetőség szerint ablakos indítás, áthelyezés a célkijelzőre, kliensfelület méretének szabályozása és változásának figyelése; **nem garantálható**, hogy tetszőleges idegen program minden ablakméretet elfogad vagy nem vált teljes képernyőre.
- Web: elsődleges jelölt a **WebView2**. A két helyen ugyanazt a futó webalkalmazást kell látni; két független WebView2-példány önmagában **nem** biztosít közös állapotot. Az egyetlen példány megjelenítésének/másolásának konkrét technikáját prototípussal kell igazolni.

### 5.1 Játék képmérete, képarány és vetítés – elfogadott követelmény

- **Három különálló méret** kezelése: (1) játék natív/logikai felbontása, pl. 1920×1080; (2) célkijelzőn belüli **vetített játék-téglalap** X/Y pozíciója és szélessége/magassága pixelben; (3) EasyWall paneljében látható **előnézet** szélessége/magassága. Ezek nem azonosak, és egymástól függetlenül módosíthatók.
- **Szerkeszthető játék-szélesség és -magasság** mezők; **képarány megtartása** kapcsoló. A webes játék saját reszponzív tördelését vagy Unity WebGL canvas-méretezését a böngésző szabályai befolyásolják: a megadott méret a renderelési terület/célméret, nem garantált, hogy az idegen játék saját belső képarányát tiszteletben tartja.
- **Vetített kép szélessége és magassága** pixelben, opcionálisan X/Y pozíciója a célkijelzőn; ha a képarányzár aktív, az egyik dimenzió változtatásakor a másikat arányosan számítjuk. Alapértelmezett pozíció: középre igazítás.
- **Előnézet mérete** a WPF-panelen belül állítható (pl. átméretezhető splitter vagy méretmezők), **külön felugró játékablak nélkül**. Az előnézet saját megjelenítési módja a vetítéstől függetlenül állítható.
- **Három megjelenítési mód, külön-külön választható az előnézetre és a célkijelzőre**:
  1. **Aránytartó (Fit)** – a teljes játék látszik, torzítás és levágás nélkül; a fennmaradó sávok feketék / konfigurálható háttérszínűek. **Alapértelmezés**.
  2. **Kitöltés (Fill)** – a játék képaránya megmarad, de a teljes terület kitöltéséhez a túlnyúló képrészeket levágjuk; a levágott részek nem kattinthatók.
  3. **Nyújtás (Stretch)** – a teljes célterület kitöltése az eredeti képarány megőrzése nélkül; látható torzítás lehetséges, ezt a UI jelezze.
- **Méretarány százalékos állítása** Fit módban (pl. 40–100%, a teljes elférő játékhoz képest); a játék kisebb, középre igazított téglalapban jelenik meg.
- **Külön mentendő** a kiválasztott játék/URL, a játékfelbontás, a képarányzár, a vetített téglalap mérete/pozíciója, a vetítési Fit/Fill/Stretch mód, az előnézet mérete és az előnézeti Fit/Fill/Stretch mód. Indításkor visszatöltés; később eldönthető, hogy globális vagy játékonkénti profilok.
- **Koordináta-kezelés**: a WPF-előnézet és a LiDAR érintése mindig a ténylegesen látható játéktartalomhoz igazodjon. Fit módban a fekete sáv nem aktív; Fill módban a kivágási eltolást, Stretch módban a két tengely eltérő skáláját figyelembe kell venni. A megjelenítési módok és méretek módosításakor a transzformáció automatikusan frissül.
- **Fizikai méret**: a vetítés cm-ben/m-ben megadott szélessége/magassága opcionális, később eldöntendő kalibrációs mező; nem helyettesíti a projektor optikai méretállítását. A projektor teljes natív felbontása és a benne kirajzolt játék-téglalap külön fogalom.

## 6. D – Beágyazott játék-előnézet

- Az új ablak fennmaradó, legnagyobb területe; a panellel együtt átméretezhető, **nem külön ablak**.
- Ugyanannak a játéknak a folyamatos képe látszik, amelyet opcionálisan a célkijelző is mutat.
- Előnézeti egérkattintás, később szükség esetén egérlenyomás/-felengedés, húzás és görgetés továbbítása a játékhoz.
- Külső ablak élőképének rögzítése: elsődleges jelölt `Windows.Graphics.Capture` (alkalmazás- és OS-korlátok, capture consent/keret vizsgálandó). A játékablak ne legyen minimalizálva, ha az a renderelést megszakítja.
- A megjelenítés késleltetését, fókuszváltást, DPI-t és input-kompatibilitást külön teszteljük.

## 7. Egységes koordinátarendszer és kalibráció

Három bemenet/koordinátarendszer:
1. **WPF-előnézet**: kattintás a ténylegesen kirajzolt játék-téglalapon belül; WPF DIP → képpont/DPI helyes kezelés.
2. **LiDAR**: szög/távolság → kalibrált fal XY → vetítési sík.
3. **Játék kliensfelülete**: az eredeti alkalmazás pixelkoordinátái, függetlenül a projektor fizikai méretétől.

Közös normalizált koordináták: `u,v ∈ [0,1]`; játékpont: `x=u*clientWidth`, `y=v*clientHeight`. Az előnézet **letterbox/pillarbox** szegélyeit ki kell vonni. A LiDAR vetített képhez tartozó kalibrációja **négy sarokból számolt homográfiával** történhet a már meglévő LiDAR→fal XY transzformáció után. A kalibráció konkrét UX-ét később egyeztetjük. A célkijelző mérete, a játék felbontása és a vetítés fizikai mérete egymástól függetlenek. Áthelyezéskor/átméretezéskor a koordináta-leképezést frissíteni kell.

Az input az **egyetlen futó játékpéldányhoz** jut: előnézeti egér és LiDAR ugyanazon InputManageren keresztül. Külső EXE-nél a `SendInput` fókuszváltást okozhat, és nem minden alkalmazás fogad szimulált bemenetet; a háttérben, fókuszváltás nélkül történő kattintás **nem általánosan garantálható**. WebView2 esetén saját inputút vizsgálandó.

## 8. Tervezett komponensek (nem végleges)

- `LauncherWindow`: kezdőképernyő, régi/új ablak megnyitása.
- `GameHostWindow`: új négy szekciós felület.
- `DisplayDiscoveryService`, `DisplayProfileStore`: Windows-kijelzők és mentett profilok.
- `LidarSessionService`: meglévő RPLIDAR-controller újrahasznosítása, health és életciklus.
- `GameSourceManager`: webes és EXE-forrás kiválasztása/indítása.
- `GameWindowManager`: külső HWND és célkijelző, kliensméret.
- `GameCaptureService`, `GamePreviewControl`: élőkép és előnézet.
- `GameInputManager`, `CoordinateMapper`: egér/LiDAR események egységesítése.
- `ProjectionCalibration`: LiDAR-fal és vetített játékfelület közötti transzformáció.

## 9. Javasolt megvalósítási sorrend – csak későbbi jóváhagyás után

1. Új kezdőablak és üres GameHostWindow, meglévő funkciók megtartásával.
2. Kijelzőfelismerés, profilok szerkesztése/mentése/törlése, aktív célkijelző.
3. Web URL / WebView2 és panelbe ágyazott előnézet; második kijelzőn megjelenítés prototípusa.
4. Előnézeti egérkoordináták és játékinput továbbítása; fókusz- és DPI-tesztek.
5. Külső Unity/EXE ablakos indítás, kijelzőre helyezés, élő képrögzítés, méretkezelés.
6. LiDAR-sáv: discovery, health, motor, Normal/Force, állapotok.
7. LiDAR kalibráció (későbbi részletes specifikáció alapján), falérintés → játékinput.
8. Mentés/visszatöltés, hibakezelés, többmonitoros és projektoros integrációs tesztek.

## 10. Elfogadási feltételek (tervezet)

- Két kiterjesztett Windows-monitorral, projektor nélkül használható.
- A főablakból a régi LiDAR-felület és az új játékmegjelenítő is megnyitható.
- Kijelzőprofilok fennmaradnak újraindítás után; a felismert és mentett offline kijelzők megkülönböztethetők.
- A kiválasztott webes játék látható az EasyWall paneljében; tükrözés bekapcsolásakor ugyanaz a játék a célkijelzőn is.
- Az előnézet különböző mérete mellett azonos játékon belüli pontra kattintunk.
- LiDAR ki/be kapcsolás helyes scan/motor-életciklussal, health információval.
- A később specifikált kalibráció után a falérintés a megfelelő játékpontra kattint.
- A meglévő RPLIDAR felület és profilok nem vesznek el.
- Az előnézet és a vetítés külön Fit/Fill/Stretch módot támogat; Fit módban nem torzul a kép, Fill módban a kivágás, Stretch módban a nem egyforma tengelyskálázás helyes kattintási koordinátákat eredményez.
- A játékfelbontás, a vetített téglalap és az előnézet mérete egymástól függetlenül állítható, és a beállítások menthetők.

## 11. Nyitott kérdések / későbbi döntések

- **Kalibráció menete**: a felhasználó később részletezi.
- Mentett kijelzőprofilok és automatikusan felismert monitorok egyeztetési/azonosítási szabálya.
- „Összes mentése” mellett az automatikus mentés pontos pillanata.
- Webes egyetlen példány megjelenítése előnézetben és célkijelzőn: megvalósíthatósági prototípus szükséges.
- Külső EXE játék bezárásának, fókuszának, méretének és újraindításának szabályai.
- A Fit/Fill/Stretch módok elfogadottak; a célkijelző teljes képernyős módja, a fizikai cm-es méretmegadás és a beállítások globális vagy játékonkénti tárolása még pontosítandó.
- LiDAR bekapcsolásakor sikertelen health esetén indítható-e a motor (alapértelmezés: hiba esetén ne induljon).
- Több LiDAR egyidejű használata (jelenleg csak eszközválasztás szükséges).
- Egérhúzás, jobb kattintás, billentyűzet, több egyidejű érintés: későbbi igény.
- Windows képrögzítési és inputkorlátok Unity/DirectX/exkluzív fullscreen esetén.

## 12. Változásnapló

- **0.2 – 2026-12-02**: Játék/előnézet/vetítés független méretei, képarányzár, külön Fit/Fill/Stretch módok, méretarány és kattintás-leképezés részletes terve. Kizárólag dokumentáció.

- **0.1 – 2026-12-02**: Első fejlesztési terv a felhasználó szóbeli specifikációjából. Kizárólag Markdown dokumentáció; **programkód nem módosul**.
