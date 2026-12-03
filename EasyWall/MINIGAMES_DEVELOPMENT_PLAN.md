# EasyWall – négy minijáték fejlesztési terve

> 2026-12-03 · 1.2 · célfelbontás 1280×800 (16:10), tényleges Windows-kijelzőmérethez igazítva
> Forrás: `EasyWall/MiniGames/`; beépített HTML5/Canvas/WebView2; Windows 11 / .NET 10 WPF

## Implementáció állapota – ellenőrzőlista
- [x] BalloonPop tesztüzemmód: alapból bekapcsolt jelölőnégyzet; minden pointerdown eseménynél, találattól függetlenül, 1,7 másodpercig látható sárga X a kattintás tényleges megjelenítési helyén.
- [x] A GameHost „Célkijelzőn megjelenítés” opciója alapértelmezésben bekapcsolt a webes minijátékokhoz.
- [ ] Windows/WebView2 és LiDAR hardverteszt a vetített lufijáték X-jelölőire (találat, mellékattintás, 150% DPI).
- [x] BalloonPop pixelpontos találat: kattintás visszatranszformálása a kirajzolt, forgatott sprite aktuális animációs képkockájába; kizárólag alfa > 0 számít, nincs geometriai fallback.
- [x] WPF beépített és vetített WebView2: MiniGames mappa virtual-host leképezése azonos eredetű https://easywall-games.local/ címre az alfa-maszk olvashatóságához.
- [ ] Windows futtatási teszt: a WebView2 virtual-host sprite-ok valóban betöltődnek-e és az alfa kiolvasható-e, áttetsző szélek és átfedések helyes működése.
- [x] Kritikus javítás: a WebView2 file:// eredet miatt nem olvasható WebP alfa-maszk nem tiltja le az összes találatot; olvasható maszk esetén pixelpontos vizsgálat, egyébként szűkített geometriai fallback.
- [ ] Windows/WebView2 ellenőrzés: az alfa-maszk valóban olvasható-e, és a sprite átlátszó része átengedi-e a találatot az alatta lévő lufira.
- [x] BalloonPop találatvizsgálat: a ténylegesen megjelenített WebP animációs képkocka alfa-csatornája alapján, a forgatást, méretet és eltolást figyelembe véve; átlátszó pixel nem találat (küszöb 48/255). Képenként cache-elt maszk, tartalék ellipszis ha a sprite nem töltődik be.
- [ ] WebView2 és LiDAR teszt: átlátszó szélek, nagyítás 50–500%, elforgatott sprite, több átfedő lufi és sprite-képkockaváltás.
- [x] Csapatonként közös névsor: WPF „Csapattagok szerkesztése” ablak, egyedi nevek és színindexek, `Teams/<csapat>/Team.json` (maximum 100 fő).
- [x] Játékonként és csapatonként külön JSON beállítás: `Teams/<csapat>/Settings/<játék>.json`; WebView2 kétirányú konfigurációüzenetek, automatikus mentés és következő indításkor visszatöltés.
- [x] BalloonPop: lufiméret 50–500%, megjegyzett lufialak/robbanás és részvételi pipák; a nem kijelölt csapattagok nem játszanak, a névsor megmarad.
- [x] FruitSlice, WhackAMole és BubblePop: WPF csapatnévsor és részvételi jelölők megjelenítése; jelenleg egy játékos pontozását támogatják körönként, több kiválasztásnál figyelmeztetnek.
- [ ] Windows build, WebView2 vetített/nem vetített konfigurációüzenetek, csapatváltás, mentés/visszatöltés és 20 játékos gyakorlati tesztje.
- [x] Lufipukkasztó beállítások: lufiméret (75–170%), magassági arány (65–115%), robbanási részecskék mérete/intenzitása (25–140%); alapértékek: 120%, 90%, 65%.
- [x] Játékosok dinamikus hozzáadása és törlése (legfeljebb 100), 100 színválasztási lehetőség, görgethető teljes dobogó és részletes 1–N helyezés; egy közös többjátékos kör, színenként azonos számú tervezett lufi.
- [x] Szebb, külön átlátszó SVG-felhő, madár, sas és sárkány; mozgásuk lebegéssel/szárnycsapás-jellegű torzítással animált. Új, 2560×1600 pixeles háttér-WebP betöltése, tartalék színátmenettel.
- [ ] Az új `EasyWall_Balloon_Background_v1.zip` háttérkép telepítése a repóba; bináris kép még nincs GitHubon. SVG karakterek részletes képkockánkénti szárnymozgása későbbi finomítás.
- [ ] 20 játékos, színek, pontozás, többféle kijelző és beállítások WebView2/Windows tesztje; a tervezett egyenlő számú lufi nem garantál azonos ténylegesen elérhető mennyiséget a kör végén.
- [x] Sprite Pack v2 elkészítve a négy játékhoz: 91 egyedi RGBA PNG/WebP sprite, 41 darab nyolcképkockás WebP animációs sorozat, négy háttérkép, JSON manifest. A bináris állományok külön telepítő ZIP-ben érhetők el, GitHubra még nem kerültek fel.
- [x] BalloonPop: rajzolt Canvas lufik, állatarcok és repülő karakterek WebP sprite-okkal helyettesíthetők; nyolcképkockás animáció, fallback a régi Canvas rajzolásra.
- [x] FruitSlice, WhackAMole és BubblePop: működő első HTML5 Canvas prototípus, sprite-betöltés és nyolcképkockás animáció, időzítő, kattintás/gesztus, pontszám és WebView2 eredményküldés.
- [ ] A v2 telepítő ZIP bináris fájljainak bemásolása `EasyWall/MiniGames/<játék>/Assets` alá és Git commit/push; az új HTML5 játékok e nélkül csak egyszerű tartalék alakzatokat rajzolnak.
- [ ] Sprite-kivágások széleinek kézi retusálása, új pózokkal való valódi karakteranimációk, játékegyensúly és LiDAR/WPF hardvertesztek; a prototípusok még nem végleges játékok.
- [x] Lufipukkasztó: közös, egykörös, egyidejű többjátékos verseny; az eltalált szín tulajdonosának nő a pontja, a legkevesebb pont nyer. A LiDAR nem azonosítja külön a lövő játékost.
- [x] Kooperatív Lufipukkasztó mód: közös pontgyűjtés és sokszínű lufik, egyetlen körben.
- [x] A 16:10 játéktéren kívül maradó madár-, felhő- és sárkányrajzolási maradványok javítása: teljes fizikai vászon törlése és Canvas clipping.
- [ ] A rajzolt madarak/sárkányok és lufiarcok későbbi cseréje részletgazdag, egységes stílusú átlátszó PNG/WebP/SVG sprite-okra; grafikai assetek még nem készültek.
- [ ] Windows WebView2 és projektoros próba: egyidejű több érintés, kooperatív pontozás, képszéli maradványok és eredménynapló ellenőrzése.
- [x] Csapatonként külön eseménynapló és média almappák: `%LOCALAPPDATA%\\EasyWall\\MiniGames\\Teams\\<csapat>\\Results.md`, `Screenshots/`, `Videos/`.
- [x] Aktív csapat létrehozása/kiválasztása a játékkezelőből, beállítás megőrzése újraindításkor.
- [x] Képernyőkép és videó csapatmappába mentése; időponttal és játékcímkével automatikusan naplózott relatív Markdown kép-/videólinkek; PDF-export előkészített, de nem implementált.
- [ ] Windows build, csapatváltás, ffmpeg felvétel, Markdown hivatkozások, naplószerkesztő párhuzamos használatának tesztje; a korábbi globális Results.md automatikus migrálása nincs implementálva.
- [x] Minijátékok választása egyetlen legördülő listából, mellette Indítás / Leállítás; a játékok a `MiniGames/*/index.html` könyvtárakból automatikusan felfedezhetők.
- [x] Eredménynapló Markdown fájlba: dátum/idő, játék, csapat, játékosok, pontok és helyezések; WebView2-ből automatikus eredményküldés a Lufipukkasztó végén.
- [x] Eredménynapló szerkeszthető WPF ablaka mentéssel és újratöltéssel; fájl: `%LOCALAPPDATA%\\EasyWall\\MiniGames\\Results.md`.
- [ ] Windows build, WebView2 üzenetküldés (vetített és nem vetített mód), naplóírás és naplószerkesztés gyakorlati tesztje; a többi játék későbbi eredményküldése.
- [x] Többjátékos Lufipukkasztó pontozása módosítva: az eltalált lufi színének tulajdonosa kap pozitív pontot (bombalufi láncreakciójában is); az alacsonyabb pontszám jobb, az eredmény 1–3. helyezett dobogóval jelenik meg (4. játékos részletes eredménysorban).
- [ ] Többjátékos pontozás, pontegyenlőség és dobogó ellenőrzése futó WebView2-ben; az egyjátékos pontozás változatlan.
- [x] Lufipukkasztó látványfrissítés: egyszemélyes módban vegyes színek; rövidebb, kevésbé feltűnő lufizsinórok; finoman forgó lufik, mosolygó/kacsintó állatfigurák; mozgó felhők, madarak, sas és sárkány; ritka bombalufik 240 px sugarú láncreakcióval és a kipukkasztott normál lufik pontozásával.
- [ ] A bombalufi és animált dekorációk tényleges WebView2/Windows renderelésének ellenőrzése, játékegyensúly tesztje; a grafika jelenleg programozott Canvas, nem végleges AI-sprite.
- [x] Négy játék funkcionális specifikációja, közös technikai és grafikai terv.
- [x] Lufipukkasztó első játszható HTML5/Canvas prototípusa: 1–4 játékos, név/szín, 1/2/5/10 perc, eltérő méret/sebesség/pontérték, pontlevonás saját színre, felváltott körök, összesített eredmény.
- [x] Lufipukkasztó indítógomb az EasyWall webes játék szekciójában; HTML másolása build-kimenetbe, WebView2 és meglévő vetítési/előnézeti útvonal használata.
- [ ] Windows build, WebView2 file:// betöltés, LiDAR pointer down teszt, 16:10 projektor és DPI teszt.
- [ ] Többjátékos pontozási és spawn-egyenlőségi automatizált tesztek, szünet/folytatás és eredmény UI teszt.
- [ ] Lufipukkasztó végleges grafika: külön exportált transzparens lufik, hátterek, animált pukkanás, hangok és finomított HUD.
- [ ] Közös MiniGameCatalog: manifest (game.json), ikonok, telepített játékok listája, biztonságos lokális betöltés.
- [ ] Gyümölcsszeletelő implementáció és LiDAR folyamatos húzás (down/move/up) hardverteszt.
- [ ] Vakondvadászat implementáció, animációk és nehézségi szintek.
- [ ] Buborékvadászat implementáció, víz alatti mozgás és akadályfigurák.
- [ ] ZIP export/import, verzióellenőrzés és játékcsomag validálás.

## Közös architektúra
- Minden játék önálló HTML5 Canvas alkalmazás, képek/hangok/JS fájlok a saját könyvtárában; első prototípus egyetlen `index.html`.
- Belső logikai vászon: 1280×800, 16:10; egységes, torzításmentes letterbox/Fit skálázás; a játék az aktuális WebView2/monitor mérethez igazodik.
- Az EasyWall a játékot egy WebView2 példányban futtatja: vetítés esetén a projektoros példány az elsődleges, a WPF előnézet ugyanannak a játéknak a képe, nem második szimuláció.
- Input: Pointer Events; rövid érintés = pointerdown, húzás = down/move/up; a LiDAR jelenlegi pointer-szállítását Windows hardveren validálni kell.
- Később `game.json`: id, cím, verzió, entry, 1280×800, borítókép, játékoslétszám, input-képességek; kizárólag helyi csomagok ellenőrzött betöltése.
- Közös HUD: start/szünet/folytatás/vége, pont, idő, eredmény; időzítés `requestAnimationFrame` + monotonic clock, háttérbe kerülés és szünet kezelése.
- Grafikák: stíluslap (színek, kontúrok, árnyékok), AI-val generált eredeti, egységes transzparens PNG/WebP sprite-ok; programozott részecskeeffektek; saját/megfelelő licencű hangok.
- Kimenet: projektor és WPF előnézet; játékok később ZIP-ként hordozhatók. WebView2 lokális tartalomhoz biztonságos virtuális host mapping előnyösebb a hosszú távú `file://` megoldásnál.

## 1. Lufipukkasztó
### Módok és beállítások
- Egyjátékos: minden szín célpont; pukkanás = pozitív pont.
- Többjátékos: 2–4 játékos; név, egyedi szín, azonos 1/2/5/10 perces köridő; kezdőképernyőn minden játékos színének megmutatása.
- Többjátékos módban bármely kipukkasztott normál lufi értékét a lufi tulajdonosának pontszámához adjuk (a bombalufi által kipukkasztottakét is). Az nyer, akinek a legkevesebb pontja van. Egyjátékos módban minden találat pozitív pont.
- A LiDAR jelenleg nem azonosítja az érintő személyt. **Első verzió: felváltva játszott körök**; mindenki ugyanazzal a determinisztikus, szín szerint kiegyensúlyozott lufiszekvenciával játszik. Egyidejű többjátékos mód csak további játékosazonosítással vagy elkülönített zónákkal.
- Lufik: kicsi/nagy és lassú/gyors. Pontérték: nagy lassú 1; nagy gyors 3; kicsi lassú 3; kicsi gyors 5. Többjátékos módban ugyanennyi pont jár a célpont tulajdonosának, tehát a kevesebb pont a jobb.
- Színkiosztás: a teljes spawn-ciklusokban minden játékos színéből azonos mennyiség. A végső töredékciklusnál legfeljebb 1 darab eltérés lehetséges; végleges verzióban időkerethez előre generált teljes ciklusokkal biztosítandó a pontos egyenlőség.
- Eredmény: összpontszám, ellenfél-lufik találatai, saját lufik hibái, rangsor; döntetlen kezelése.
### Fejlesztési szakaszok
1. [x] Játszható Canvas prototípus, egyszerű vektorgrafika és pukkanási részecskék.
2. [ ] Logikai motor és determinisztikus tesztek; időalapú spawn helyett előre ütemezett, pontosan egyenlő lufimennyiségek.
3. [ ] AI sprite-ok, pukkanási spritesheet, hang, pontfeliratok és bevezető színkártyák.
4. [ ] Projektoros LiDAR teszt, nehézségi fokozatok, eredménymentés.

## 2. Gyümölcsszeletelő (egyjátékos)
- Gyümölcsök alulról repülnek íves pályán, gravitációval; pontok méret és mozgás alapján.
- Érintés/húzás nyomvonala látható fénycsík; szakasz–kör metszéssel detektáljuk a szeletelést, nem csak kattintással.
- Szeletelt gyümölcs két fél-sprite-ra esik szét, cseppek és részecskék; kombók, kihagyások, opcionális akadályok.
- LiDAR szükséglet: stabil down/move/up, folyamatos koordináták és legalább ~30 Hz hasznos mozgás; ha nem megbízható, a szeletelés alternatívája rövid összekötött mintákból épül.
- [ ] Játékmenet [ ] húzásérzékelés [ ] animáció [ ] projektorteszt.

## 3. Vakondvadászat
- Több lyukból véletlenszerűen előbújó vakondok; megérintéskor kalapács/csillag animáció és pont.
- Fokozatosan rövidülő előbújási idő; eltérő pontértékű figurák, hibás célpontokért mínuszpont opcionálisan.
- Spritesheet: felbukkanás, pislogás, találat, visszabújás; rövid hang és részecskeeffekt.
- [ ] Játékmenet [ ] animáció [ ] pontozás [ ] projektorteszt.

## 4. Buborékvadászat
- Víz alatti háttér, különböző méretű és sebességű buborékok, enyhén oldalirányban sodródó mozgással.
- Pukkanás, buborékláncok és kombók; úszkáló halak, medúzák és más karakterek akadályként vagy bónuszként.
- Méret/sebesség szerinti pontérték, látványos víz alatti fények és animált részecskék.
- [ ] Játékmenet [ ] karakterek [ ] animáció [ ] projektorteszt.

## Elfogadási kritériumok
- 1280×800-as 16:10 natív vetítés; eltérő ablakméret mellett nem torzul a játéktér.
- Egérrel és LiDAR-ral egyaránt játszható; a WPF előnézet ugyanazt a játékmenetet vezérli.
- Minden játéknál világos szabályok, újraindítás, szünet, pontozás, idő lejártakor eredmény.
- Nincsenek külső, kötelező internetes játékfüggőségek; a grafikai/hanglicencek dokumentáltak.
- Windows build és valódi projektoros teszt nélkül a játék csak prototípusnak tekinthető.
