# EasyWall – univerzális játékmegjelenítő fejlesztési terv

> **Aktuális LiDAR-architektúra (2026-12-28):** a kizárólagos hardverkezelő az `EasyWall/Lidar/LidarController`, a főablak és a diagnosztika közös eszközkapcsolatot használ. A korábbi RPLIDAR implementációt és a régi vezérlőablakot a felhasználó kérésére töröltük. Az ötpontos GameHost-profilok továbbra is betölthetők. A Windows-build és az automatizált tesztek elérhetők a GitHub Actionsben; a fizikai próba még szükséges. A lentebbi, korábbi dátumokhoz tartozó bejegyzések történeti állapotot rögzítenek. A jelenlegi dokumentáció: [LiDAR README](Lidar/README.md).
- [x] Kalibrációs célpontok: vetítőn képernyő-pixel koordináták és élő LiDAR szög/távolság, piros → kék (érintés) → zöld (elengedés).
- [x] Három ponttól ideiglenes képernyőkoordináta-becslés, inverz transzformáció a szonár céljelölőihez.
- [x] Vezérlőablakban teljes 360° LiDAR szonárkép, élő mérési pontokkal, aktuális érintéssel és rögzített célokkal.
- [ ] Windows build és fizikai RPLIDAR kalibrációs teszt; a szonár területének célzott részét külön kiemelő nézet továbbfejlesztése.

> Állapot: **IMPLEMENTÁCIÓ ELINDÍTVA – részleges, fordítás és hardverteszt még szükséges**  
> Verzió: 2.6 · 2026-12-02  
> Repository: `sicsalad/WallGameProvider` · branch: `main`  
> A felhasználó 2026-12-02-án kifejezetten engedélyezte a megvalósítást. A terv mellett a ténylegesen elkészült és a hiányzó részeket is nyomon követjük.

---

## Implementáció állapota – ellenőrzőlista (folyamatosan frissítendő)
- [x] Teniszlabdás ütésüzemmód: egyetlen szűrt LiDAR-eltérés közvetlenül, 100 ms-os UI időzítőre várakozás nélkül kezdeményez kattintást; webes játékban azonnali down+up, rövid 180 ms / 140 px térbeli ismétlésgátlással.
- [x] A korábbi hosszan nyomva tartásra és több mérésre épülő játékérintés-feldolgozás helyett eseményvezérelt labdatalálat-továbbítás.
- [ ] Valós teniszlabdás hardverteszt: gyors ütések érzékelési aránya, duplázás, téves találatok és végponttól végpontig késleltetés mérése.
- [x] LiDAR-játékérintés: a már szűrt előtér-eltérésből egyetlen érvényes szkennelési találat is elindíthatja a kattintást (korábbi 3 minta helyett); felengedési időablak 250 ms.
- [x] LiDAR érintés-továbbítás diagnosztika: játékba küldött X/Y, kalibrációs hiba, vetítési területen kívüli és letterbox/Fit által kizárt találatok, hiányzó játék külön státuszban.
- [ ] Hardveres teszt: fals pozitív kattintások aránya egyetlen mintás felismeréssel, LiDAR→WebView2 kattintás megjelenése a BalloonPop X-jelölőjén.
- [x] Mentett LiDAR-kalibráció képernyőkoordinátáinak átméretezése az aktuális vetítési felbontásra azonos képarány mellett (pl. 3840×2160 → 1920×1080); eredeti mérési pontok és LiDAR szög/távolság változatlan.
- [x] Aktív kalibráció megőrzése és leképezésének frissítése vetítési felbontás változtatásakor; eltérő képaránynál érintés tiltása.
- [x] Kijelzőlista online bejegyzései a tényleges aktuális fizikai felbontást írják ki a korábban mentett helyett.
- [x] Teljesítményjavítás: webes előnézet PNG-rögzítésének ritkítása 350 ms-ról 1200 ms-ra, lufis játék HUD DOM-frissítése csak értékváltozáskor, háttérszínátmenet újrahasznosítása.
- [ ] Valós Windows/WebView2/LiDAR teljesítménymérés és 4K→1080p kijelzőváltás regressziós teszt.
- [x] A négy LiDAR érzékelési határ külön sorban, teljes rendelkezésre álló szélességű csúszkán állítható; nincs 100 mm-es kényszerített léptetés, billentyűvel 1 mm-es, PageUp/PageDown-nal 10 mm-es finomhangolás.
- [x] A felső kis LiDAR radar külön, alapból összecsukott panelbe került; az alsó nagy kalibrációs szonár változatlanul elérhető.
- [ ] Windows/WPF fordítás és élő UI-ellenőrzés a csúszkák billentyűkezelésével.
- [x] Kalibráció mentésekor a manuális LiDAR érzékelési keret mind a négy előjeles határát (bal/jobb/fent/lent) is tároljuk, betöltéskor a csúszkák és az érzékelő szűrő értékei visszaállnak; régi mentéseknél ±6000 mm alapérték.
- [x] Kapcsolható DPI-korrekció a vetített kalibrációs célpontoknál: BE = WPF DPI-korrigált, KI = fizikai pixeles diagnosztikai pozicionálás; az üzemmód kalibrációs profilonként mentve és betöltve.
- [ ] Valós többmonitoros Windows teszt a DPI BE/KI kalibrációs pontok helyével és LiDAR-találatokkal, különösen 150%-os célkijelzőn.
- [x] LiDAR játék-kattintás automatikus bekapcsolása működő szkennelés és kiszámítható, betöltött vagy frissen elfogadott kalibráció esetén; hibás transzformációnál kikapcsolva marad.
- [x] Ismételt „LiDAR BE” nem törli a már aktív kalibrációt; kalibrálás alatt és leállított LiDAR-nál érintés továbbra is tiltott.
- [ ] Windows/LiDAR hardverteszt az automatikus bekapcsolási sorrendekre.
- [x] Kalibrációs célablak a kiválasztott kijelzőn lekérdezi a tényleges Windows/WPF DPI-méretezést (GetDpiForWindow és VisualTreeHelper.GetDpi), kijelzi százalékban; fizikai pixel vs DIP leképezésnél nem alkalmaz dupla szorzást.
- [ ] Valós többmonitoros teszt eltérő 100%/150% méretezéssel és érintési pontosság ellenőrzése.
- [x] Sonar-keret négy oldala -6000 és +6000 mm között állítható előjeles LiDAR X/Y koordinátaként; kis és nagy szonáron megjelenik.
- [x] Ötpontos kalibráció mentése és elfogadása 50 px feletti középhiba vagy számíthatatlan transzformáció esetén is; figyelmeztetés, használhatatlan transzformációnál játék-érintés tiltva.
- [ ] Windows build és valós hardverteszt az előjeles határokra, valamint hibás kalibráció mentésére/betöltésére.
- [x] Kalibrációs pont mintaszáma 1–50 között állítható (alapérték 5); sárga kész állapot és végleges elfogadás azonos, utolsó találat körüli 10%-os szűrést használ.
- [x] Nagy kalibrációs szonáron is látszik a négy állítható határ narancssárga kerete; 1–8× szonárnagyítás csúszkával.
- [ ] Hardveres ellenőrzés: kevés mintás pontfelvétel, sárga állapot, elengedés utáni Rendben, nagyított kontúr és keret.
- [x] Kalibráció: azonnali kék visszajelzés az érzékelt jelre, sárga állapot 30 göngyölt minta után; csak elengedés és külön „Rendben – pont rögzítése” gomb véglegesít.
- [x] Kalibrációs minták: az utolsó elfogadott érintéshez viszonyított 10%-os térbeli eltérésvizsgálat; megszakítás után megmarad a gyűjtött mintaszám.
- [x] LiDAR-panel: legfrissebb 40 találat időbélyeggel, szög/távolság és kalibráció esetén becsült X/Y; 1–20% állítható találati küszöb.
- [x] LiDAR-panel: bal/jobb/fent/lent állítható téglalapkorlát, narancssárga keret a szonáron; tényleges határ minden szögben min(tanult SonarMax, keret sugárirányú metszése).
- [ ] Fizikai teszt és Windows build: pontátmenetek, szünetek közötti mintagyűjtés, szonárkeret iránya és találatok helyessége.
- [ ] A küszöb és a kézi téglalapkorlát mentése és visszatöltése a kalibrációs profilba.
- [x] SonarMax: minden szögben a mért vagy körkörösen interpolált határérték az alap; találat csak a határnál legalább 5%-kal közelebbi mérés, külön 25 mm-es feltétel nélkül.
- [ ] SonarMax százalékos küszöb UI-beállítása és tartós mentése (pl. 1%, 5%, 10%), hardveres zajvizsgálat.
- [x] A GameHost háttere az új LiDAR-vezérlőn csak új tanulás vagy kiválasztott mentés betöltése után aktív.
- [x] Mini- és kalibrációs szonár stabil 6000 mm induló skálával, tanulás után a háttérkontúrhoz rögzített skálával; nincs képkockánkénti nagyításugrás.
- [x] SonarMax zajos felső maximum/percentilis helyett stabil mediános háttérbecslés; célpont csak legalább 700 ms és 30 mintás tartós érintés után rögzíthető.
- [ ] Valódi hardverteszt: üres fal mellett piros fantomjelzés, a fehér háttérkontúr torzulása, eltérő távolságok és érzékenységi küszöb finomhangolása.
- [x] Kalibrációs fantomérintések elleni védelem: minden célpont előtt külön „Pont mérésének indítása” szükséges; pontváltáskor nincs automatikus mintagyűjtés.
- [x] SonarMax zajszűrés: szögenkénti robusztus felső percentilis a kiugró távolságok ellen; előtér-érzékeléshez legalább 2% ÉS 25 mm eltérés.
- [ ] Fizikai teszt: üres fal mellett nulla kalibrációs pontrögzítés, háttérkontúr stabilitása, valódi ujjérintés detektálása és 5 pontos hiba.
- [x] SonarMax új kalibráció: tiszta háttérreferencia, szögenként maximális mért távolság, 360°-os körkörös lineáris hiánypótlás.
- [x] Valódi mért szögek külön számlálása, minimum 30 mérési szög ellenőrzése az interpolációtól függetlenül.
- [x] Új kalibrációhoz 2%-os előtér-eltérésküszöb; fehér SonarMax-körvonal és rövid életű piros eltéréspont a szonáron.
- [x] Dátumozott kalibrációs JSON-mentések és legördülő választó a LiDAR/kijelző pároshoz.
- [ ] Windows build, hardveres próba, határgörbe minőségellenőrzése és több mentés közötti váltás.
- [x] Új háttértanulás kizárólag friss mérésből: korábbi referencia törlése, szögenkénti medián (nem egyetlen minimum), minimum három mérés/szög, élő tanulási körvonal.
- [x] EasyWall LiDAR-panel: állandó kompakt szonárnézet, fehér háttérkontúr, zöld szkennelési pontok, 1,5 s-ig látható piros érzékelési pont.
- [x] EasyWall LiDAR-panel: élő állapot, referencia eredete, tanult szögek száma, eltérési küszöb, utolsó szög/távolság/eltérés és kalibrált képernyő-X/Y.
- [x] Kalibrációs pont rögzítéséhez minimum nyolc elfogadott mérési minta szükséges.
- [ ] Valódi LiDAR/WPF teszt: háttértanulás 360°-os lefedettsége, küszöbérzékenység, öt pontos középhiba és lufikattintások.
- [ ] További kalibrációs minőségellenőrzés: pontonkénti szórás, megbízhatóság és sarokpontok finomhangolása.
- [x] Régi LiDAR-ablak WPF Closing-crash javítása: az aszinkron felszabadítás után új Dispatcher-ciklusban történik a végleges bezárás.
- [x] Régi LiDAR-radar: „EasyWall kalibrációs pontok” jelölőnégyzet, a játékablak rögzített és élő LiDAR-érintéseinek megjelenítésével.
- [x] Régi radar diagnosztika: szkennelési állapot, élő mérési pontok száma, tanult pontok száma és térképkapcsoló figyelmeztetése.
- [x] Kalibráció: az előző rögzített pontok 120 mm-es körzetében érkező minták elutasítása és 350 ms-os pontváltási várakozás.
- [ ] A két LiDAR-ablak jelenleg külön soros vezérlőt hoz létre; egységes, megosztott élő LiDAR-adatforrás szükséges, hogy egy COM-portot ne nyissanak meg kétszer.
- [ ] Valódi Windows/LiDAR hardverteszt: ablakváltás, pontváltás, 360°-os körvonal, vetített pontok.
- [x] **ÚJ:** négy minijáték részletes külön terve: `EasyWall/MINIGAMES_DEVELOPMENT_PLAN.md`.
- [x] **ÚJ:** első játszható Lufipukkasztó HTML5 prototípus, EasyWall indítógomb, build-kimenetbe másolt játékfájl.
- [ ] **TESZTELENDŐ:** Lufipukkasztó projektoros és LiDAR-integráció, Windows build; többjátékos teljes időszakra egzakt színegyenlőség és végleges grafika.
- [x] **ÚJ:** kompakt „Kijelző” választó és frissítés egy sorban a mellette lévő összecsukható LiDAR panellel; a részletes kijelzőadatok nem foglalnak helyet.
- [x] **ÚJ:** LiDAR és a C rész négy funkciócsoportja WPF Expander panelként jelenik meg; mind az öt panel induláskor összecsukott, külön-külön nyitható/zárható; az előnézet külön marad.
- [ ] **TESZTELENDŐ:** WPF fordítás, Expander panelek méretezése és gördítése különböző felbontásokon és DPI-beállításokon.
- [x] **JAVÍTVA:** CS0103 `d` hiányzó deklarációja a `DisplayCombo_SelectionChanged` eseménykezelőben; üres kijelzőválasztás kezelése.
- [x] **ÚJ:** A – Kijelzők egyszerűsítve: kijelzőválasztó, frissítés és automatikusan felismert fizikai adatok; kézi név/X/Y/szélesség/magasság, mentés és törlés eltávolítva a felületről és a hozzájuk tartozó eseménykezelőkből.
- [x] **ÚJ:** C – Játék és megjelenítés négy vizuálisan elkülönített, számozott funkciócsoportban: webes játék; futó Windows-program és bemenetdiagnosztika; vetítési geometria; képernyőmentés/videó. Vezérlők részletes ToolTip súgóval; a teljes felső vezérlőterület görgethető, az előnézet külön területen marad.
- [ ] **TESZTELENDŐ:** új XAML elrendezés Windows 11-en, 100–200% DPI mellett, kis ablakméretnél; tényleges fordítás és interaktív teszt.
- [x] **ÚJ:** az EasyWall közvetlenül a GameHostWindow (Játékmegjelenítő) ablakot indítja, a korábbi LauncherWindow indítóképernyő nélkül.
- [x] A főablak „LiDAR kezelő” gombja nyitja a közös vezérlő diagnosztikai ablakát; egyszerre egy ilyen ablak nyílik, ismételt kattintáskor fókuszba kerül.
- [ ] **TESZTELENDŐ:** a két ablak külön LiDAR-kapcsolatot kezel; ugyanazt a COM portot egyszerre nem használhatják. Később közös vezérlőpéldány szükséges a párhuzamos működéshez.
- [x] **ÚJ:** az EXE kiválasztása/indítása, Unity jelölő és EXE bezárása eltávolítva a Game Host felületéről; külső program csak futó ablakhoz csatlakozással, webjáték URL-betöltéssel indul; az EXE indítási API is eltávolítva.
- [x] **ÚJ:** tesztkattintás a csatlakoztatott ablak közepére, külön státuszban HWND/PID/egérmód/lenyomás-felengedés elküldésének visszajelzése; háttérkattintásnál child HWND célzás támogatása.
- [ ] **TESZTELENDŐ:** a célalkalmazás ténylegesen reagál-e a tesztkattintásra; a Windows-egér módban elmozduló kurzor önmagában nem igazolja a kattintás fogadását; Unity/Raw Input esetén külön inputintegráció kellhet.
- [x] **ÚJ:** két választható külső játék-egérmód: háttérkattintás (alapértelmezett, `PostMessage`/`WM_MOUSE*`, rendszerkurzor-mozgatás nélkül) és Windows-egér (fókusz + valódi rendszerkurzor); azonnali váltás, mentés, down/move/up és biztonságos felengedés.
- [ ] **TESZTELENDŐ:** háttérkattintás Windows 11 WPF/WinForms/Unity játékokkal; Raw Input/DirectInput, emelt jogosultság és exkluzív teljes képernyő nem garantált.
- [x] **ÚJ:** kézi PNG képernyőmentés a kiválasztott kijelző vetítési téglalapjáról; mentés az alkalmazás `Captures` almappájába, mappa megnyitása.
- [x] **ÚJ:** videó indítása/leállítása ugyanerről a kijelzőterületről, MP4 (FFmpeg `gdigrab`, `libx264`, 20 FPS); `ffmpeg.exe` PATH-ban szükséges; hangrögzítés nincs.
- [ ] **FOLYAMATBAN:** csatlakoztatott külső játék GPU-alapú Windows Graphics Capture képkockáinak átvétele és külön kivetítése; jelenleg `PrintWindow`/GDI előnézet, nincs garantált GPU-képrögzítés.
- [ ] **TESZTELENDŐ:** PNG és MP4 Windows 11-en, többmonitoros és negatív képernyő-koordináták, FFmpeg elérhetőség, videó helyes lezárása.
- [x] **ÚJ:** futó, látható Windows alkalmazásablakok listázása (folyamatnév, PID, ablakcím), kézi kiválasztás és csatlakozás meglévő HWND-hez; leválasztás a külső folyamat bezárása nélkül.
- [x] **ÚJ:** csatlakoztatott külső játék ablakának helyét és méretét az EasyWall nem változtatja meg automatikusan; ugyanaz a kattintás/előnézet útvonal használható.
- [ ] **TESZTELENDŐ:** csatlakozás Windows 11-en ablakos és borderless játékhoz, DPI és fókuszviselkedés, GPU képrögzítés; exkluzív fullscreen és emelt jogosultságú folyamatok nem garantáltak.
- [x] **ÚJ:** „Teljes kijelzőméret” jelölőnégyzet a vetítési szélesség/magasság mellett; a kiválasztott kijelző fizikai felbontásának kijelzése, automatikus méretkövetés és X/Y eltolás nullázása, beállítás megőrzése.

A **[x]** azt jelenti, hogy a forráskód elkészült és GitHubra került; **nem** jelenti azt, hogy a Windows build, hardveres működés vagy teljes végponttól végpontig teszt sikerült. A **[ ]** még nincs kész.

### Ablakok és kijelzők
- [x] Új indítóablak, régi LiDAR-ablak és új Game Host megnyitása.
- [x] A Game Host négy szekciójának alap WPF felülete.
- [x] Aktív kijelzők felismerése, korábban mentett offline profilok listája és JSON mentése.
- [x] **ÚJ:** felismert fizikai X/Y/felbontás/munkaterület/elsődleges státusz elkülönítése a felhasználó által szerkeszthető X/Y/méret/név mezőktől; a fizikai adatok minden felismeréskor frissülnek, a szerkesztett adatok megmaradnak.
- [x] **ÚJ:** monitoronkénti effektív DPI lekérdezése (GetDpiForMonitor), Windows-kijelzőforgatás lekérdezése, a fizikai adatok kijelzése a felületen.
- [x] **ÚJ:** PnP monitorinterfész-azonosító lekérdezése (EnumDisplayDevices) és egyértelmű hardveregyezés esetén mentett profil újrakapcsolása Windows DISPLAY-szám változásakor.
- [x] **ÚJ:** PerMonitorV2 DPI-awareness manifest; a vetített ablakok fizikai pixelkoordinátás Win32 SetWindowPos pozicionálása, negatív X/Y támogatással.
- [x] **ÚJ:** kijelzőbeállítás-változás figyelése SystemEvents eseménnyel és 3 másodperces biztonsági felderítéssel; vetítés áthelyezése, levált kijelzőn vetítés leállítása és kalibráció érvénytelenítése.
- [x] **ÚJ:** EDID gyártó-/termékkód-/modell-/sorozatszám kiolvasása a monitor PnP registry példányából; EDID-alapú profil-újrakapcsolás, egyedi sorozatszám hiányában PnP instance fallback.
- [ ] **Hardverfüggő:** azonos típusú, EDID sorozatszám nélküli monitorok egyedi megkülönböztetése nem garantálható; Windows DPI/monitorcsere hardverteszt.
- [x] **ÚJ:** webes játék **egyetlen** WebView2 példánya a kiválasztott kijelzőre kerül, a WPF-vezérlőben képernyőkép alapú, kattintható előnézet látható; ugyanannak a játéknak a futó állapota.
- [x] **ÚJ:** közös fizikai vetítési téglalap (szélesség/magasság, X/Y eltolás) és kijelzőn belüli geometriai ellenőrzés; futó webes és EXE ablak áthelyezése.
- [x] **ÚJ:** webes vetítés Fit/Fill/Stretch tartalomelhelyezése; WPF-előnézet Fit/Fill/Stretch képaránya és kattintáskoordinátái; kalibrációs célablak ugyanabban a fizikai téglalapban.
- [x] **ÚJ:** natív EXE képrögzítésnél PrintWindow(PW_CLIENTONLY) próba, majd GDI képernyőmásolat fallback; a Windows által támogatott ablakok egy részénél takarás mellett is működhet.
- [ ] **Még nincs kész:** tetszőleges idegen EXE belső tartalmának garantált Fit/Fill/Stretch/crop vezérlése és Windows.Graphics.Capture/Direct3D GPU-s képrögzítés; teljes Windows/hardverteszt.

**2026-12-02, kijelzők és ablakok kör:** a két eredetileg hiányzó feladat első használható megvalósítása elkészült: elkülönített, mentett/fizikai kijelzőadatok és monitor-DPI/orientáció; egyetlen futó webes játék a célkijelzőn, a Game Hostban képernyőkép alapú kattintható előnézettel. **Korlátok:** a webes vetítés a következő URL-betöltéssel indul; a vetítés megszüntetésekor a webes játék újratöltendő. A képrögzítés PNG, ~3 kép/mp és nem alacsony késleltetésű GPU-stream. A fizikai ablak téglalapja Win32 pixelkoordinátával állítható, de a teljes DPI-awareness, EDID-azonosítás és Windows/hardveres teszt még hiányzik. A kijelző szerkeszthető X/Y/név/méret profilmezői nem írják át a tényleges Windows monitorgeometriát.

**2026-12-02, ablakok és kijelzők lezárási implementáció (v1.3):** `ProjectionGeometry` kezeli a közös pixel-téglalapot és a Fit/Fill/Stretch leképezést; `app.manifest` PerMonitorV2 DPI-t kér; a webes vetítőablak újrapozicionálható és tartalma méretezhető; a natív EXE a fizikai kijelzőn újrapozicionálható. A kijelzők újrafelderítése monitorcsere esetén a PnP-interfészazonosító alapján próbál profilt visszakeresni, és nem mozgatja fölöslegesen az ablakokat változatlan elrendezésnél. Kijelző leválasztásakor a vetítés leáll, a kalibráció újrakezdendő. Új `EasyWall.GeometryTests` konzolos regressziós ellenőrzések és kézzel indítható Windows GitHub Actions workflow készültek. **A [x] itt csak commitolt kódot jelent; a Windows build, a tényleges DPI-/hotplug-próba és a külső EXE-ek tartalomskálázásának teljes körű megoldása továbbra is nyitott.**

**2026-12-02, EDID és natív képrögzítés (v1.4):** új `MonitorEdidReader` olvassa és validálja a 128 bájtos EDID alapblokkot; gyártó, termékkód, modell és sorozatszám alapján azonosítja a kijelzőt. A sorozatszám nélküli kijelzőkhöz PnP példányazonosítót használ, ami nem minden körülmény között stabil. Az EXE előnézet a PrintWindow képrögzítést is megpróbálja, de **ez nem egyenértékű a GPU-s Windows.Graphics.Capture megoldással**. A natív idegen játék saját renderelését és skálázását az EasyWall nem tudja általánosan felülírni. A felhasználó által elvégzendő Windows- és hardverteszt továbbra is nyitott.

### Játék és előnézet
- [x] WebView2 beágyazott URL-megjelenítés, URL-előzmények.
- [x] Játék-/vetítési méretek és Fit/Fill/Stretch opciók perzisztenciája.
- [x] **ÚJ:** webes vetítés Fit/Fill/Stretch és webes/natív előnézeti kattintások közös koordináta-transzformációja (tesztelendő).
- [ ] Tetszőleges idegen EXE tartalmának tényleges Fit/Fill/Stretch kényszerítése, több DPI-s monitorokon pixelpontos végponttól végpontig teszt.
- [x] **ÚJ:** Unity/Windows EXE kiválasztása és indítása, a főablak célkijelzőre helyezése Win32 SetWindowPos segítségével; Unity-indítási paraméterek opcionálisan.
- [x] **ÚJ:** Külső játék bezárásának kérése a Game Hostból; a program kilépésekor a külső játékot nem állítjuk le erőszakkal.
- [x] **ÚJ:** külső EXE **látható kliensfelületének** egyszerű, 5 kép/mp-es képernyőképes (GDI) előnézete a Game Hostba ágyazott WPF panelen.
- [x] **ÚJ:** előnézeti kattintás továbbítása a futó külső játékhoz, Fit fekete sávok kihagyásával, klienskoordinátákra vetítve; valódi egérkurzort mozgat és előtérbe hozza a játékot.
- [ ] **Éles használathoz szükséges:** Windows.Graphics.Capture/Direct3D alapú, takarás mellett is működő, gyors előnézet; minimalizált, védett vagy exkluzív teljes képernyős alkalmazások külön kezelése.
- [x] **ÚJ:** natív játék kilépésének figyelése, bezárási kérés utáni folyamatkövetés, élő áthelyezés; webes játék célkijelző-váltás és újraméretezés; hotplug reakció.
- [ ] Natív alkalmazások egyedi ablakkezelési eltérései, teljes DPI és többmonitoros Windows teszt.
- [x] **ÚJ:** külső EXE esetén egyetlen natív játékfolyamat látható a célkijelzőn és a WPF panelen (az utóbbi a látható képernyőterület pillanatképe).
- [x] **ÚJ:** webes játék közös állapotú vetítése egyetlen WebView2 ablakból, CapturePreviewAsync PNG előnézettel és DevTools-alapú egérkattintás-továbbítással.
- [ ] WebView2 előnézet gyorsítása, videó/animáció késleltetésének csökkentése; natív játékokhoz megbízható Windows.Graphics.Capture tükrözés (még nincs GPU-capture implementáció).
- [x] **ÚJ:** külső EXE-hez a WPF-előnézet bal kattintása és a LiDAR-kalibrációból származó egyszeri bal kattintás továbbításának első, teszteletlen változata.
- [x] **ÚJ:** WPF előnézeten lenyomás, mozgatás, elengedés és drag továbbítása natív EXE-nek és WebView2-nek; egérfogás elvesztésekor felengedés.
- [x] **ÚJ:** egyujjas LiDAR 3 minta utáni azonnali lenyomás, mozgás és 130 ms-os elengedés; a korábbi 450 ms utáni egyszeri kattintás helyett állapotkövető pointer-események (hardveresen finomítandó).
- [ ] Többujjas LiDAR, natív játékok speciális bemeneti módjai, teljes képernyős/protected játékok és DPI-pontos végponttól végpontig ellenőrzés.

**2026-12-02, előző fejlesztési kör:** a Game Host képes Windows EXE-t fájlválasztóból indítani és a kiválasztott online kijelzőre helyezni. A „Unity” jelölővel a Unity-specifikus ablakos indítási argumentumok külön kapcsolhatók. Ez **még nem** azonos a WPF-be ágyazott élő előnézettel vagy a kétkijelzős tükrözéssel. A külső program saját ablakkezelése felülírhatja a kért méretet vagy pozíciót. A kódot még nem teszteltük Windows builddel.

**2026-12-02, aktuális kör:** `ExternalGameHost.CaptureVisibleClient` 200 ms-onként a játék **látható** kliensfelületét másolja az új `ExternalPreviewPanel` WPF képébe; az előnézetre kattintás a tényleges játékablak klienskoordinátáira kerül. A megoldás szándékosan első, egyszerű változat: a játékablaknak láthatónak és nem takartnak kell lennie, az előnézet 5 FPS, és a globális egérmutató átugrik a játékra. Unity/DirectX esetén a működés **nem garantált**. A WebView2 tükrözése, LiDAR játék-kattintásai, megbízható GPU-s képrögzítés és a teljes Fit/Fill/Stretch továbbra is hiányzik. Windows build/hardverteszt még szükséges.

**2026-12-02, játék/előnézet bemenet (v1.5):** natív és webes előnézetre teljes down/move/up egérútvonal készült; a WebView2 DevTools egéresemények sorrendjét aszinkron zárolás védi. A LiDAR játékbemenet az első 3 mintából már lenyomást generál, 130 ms-os eltűnés után felenged; ezzel a gyors játékok bemeneti késleltetését célozzuk. A natív EXE kezdeti ablakpozicionálásánál a kért vetítési méretet használjuk. **Nem készült el** a Windows.Graphics.Capture/Direct3D GPU-s képrögzítés, a tetszőleges harmadik féltől származó EXE tartalmának kényszerített Fit/Fill/Stretch megjelenítése és a többujjas vezérlés. Windows fordítás és hardveres próba szükséges.

### LiDAR és kalibráció
- [x] Meglévő LiDAR-felderítés, health, motor és Normal/Force scan vezérlés felhasználása.
- [x] Tíz másodperces háttértanulás, öt célpont, folyamatos találatgyűjtés az ujj elvételéig (első változat).
- [x] Mérési pontok mediánja, a LiDAR- és elvárt képernyőkoordináták kijelzése.
- [x] **ÚJ:** három referencia-ponttól affin, négy saroktól projektív (homográfiás) leképezés számítása a `ProjectionCalibration` osztályban.
- [x] **ÚJ:** automatikus orientáció-/tükrözés-diagnosztika a transzformációból, külön dupla tükrözés nélkül.
- [x] **ÚJ:** mérés közbeni becsült képernyőkoordináták, leképezési mód kijelzése.
- [x] **ÚJ:** ötödik, középső pont független ellenőrzése pixelhibával; 50 px feletti hiba esetén az elfogadás tiltása (ideiglenes küszöb, hardverteszttel finomítandó).
- [x] Ötpontos mérési adatok JSON mentése.
- [x] **ÚJ:** LiDAR sorozatszám + kijelzőazonosító szerinti külön kalibrációs fájlok (SHA-256 kijelzőkulcs), korábbi egyfájlos profilok visszafelé kompatibilis olvasása; hibás JSON biztonságos elutasítása.
- [x] **ÚJ:** kalibráció indítása előtt online kijelző és vetítési téglalap validálása; sikertelen indulásnál tanulás/overlay takarítása; LiDAR játékpointer felengedése.
- [x] **ÚJ:** üres/elégtelen háttértanulás felismerése (minimum 30 tanult szög); kalibráció biztonságos megszakítása hiba esetén.
- [x] **ÚJ:** a LiDAR-egérgomb felengedése akkor is, ha az ujj a vetítési téglalapon kívül kerül; webes játék utolsó érvényes koordinátájának megőrzése.
- [x] **ÚJ:** vetítési méret megváltozásakor az aktív kalibráció érvénytelenítése; újramérés szükségességének jelzése.
- [x] **ÚJ:** MonitorEdid.cs CS0103 fordítási hiba javítása (System.IO import).
- [x] Az ötpontos kalibrációs pontgyűjtés a GameHost `CalibrationSession` és az új `GameHostLidarSource` előtérpont-eseményével működik; a korábbi vezérlő API-ja megszűnt.
- [x] **ÚJ:** előző kalibrációs pont törlése és újramérése külön gombbal; a korábbi elfogadott profil megmarad új kalibráció megszakításakor.
- [x] **ÚJ:** külön, egyérintéses LiDAR-játékesemény gyűjtő: 90 mm-es térbeli szűrés, 450 ms-es elengedésérzékelés, legalább három minta és medián.
- [ ] Többszereplős érintések, pontonkénti hibaüzenetek és release-debounce hardveres finomhangolása.
- [x] **ÚJ:** kalibrációs célpontok megjelenítése a kiválasztott online célkijelzőn külön, keret nélküli kalibrációs overlay-ben; a vezérlőablakkal azonos öt pont és 10 mp-es visszaszámlálás.
- [x] **ÚJ:** kalibrációs célpontok középre helyezése a beállított vetítési szélesség/magasság téglalapjában (a kijelzőn belül).
- [x] Kalibrációs ablak Win32 fizikai pixeles elhelyezése, külön X/Y eltolással; kijelzőn kívülre nyúló vetítési téglalap indítás előtti ellenőrzése.
- [ ] Különböző DPI-jű kijelzőkön való tényleges Windows hardverteszt, Fit/Fill/Stretch játéktartalom teljes végponttól végpontig ellenőrzése.
- [x] **ÚJ:** kalibrációs profil visszatöltése LiDAR sorozatszám + célkijelző alapján, ötpontos geometriai és középponti hibával történő validálással; az aktív leképezés betöltése a Game Hostba.
- [x] **ÚJ:** a betöltött/elfogadott kalibráció alapján LiDAR-érintés → homográfiás képernyőkoordináta → normált klienskoordináta → külső EXE bal kattintás (külön, alapból kikapcsolt jelölővel).
- [x] **ÚJ:** kalibráció mentésekor a 360 szögű tanult háttértávolságok és a vetítési méretek tárolása; profil betöltésekor a tanult háttér visszaállítása.
- [x] **ÚJ:** kalibrált LiDAR egyszeri bal kattintás továbbítása a célkijelzőn futó WebView2 példányba is (DevTools protokoll).
- [x] Egyujjas LiDAR-bemenetnél webes Fit/Fill/Stretch crop/letterbox leképezés, natív ablakméret szerinti koordináták (hardveresen tesztelendő).
- [ ] Megbízható többujjas érintés, natív játékok speciális bemeneti módjai és valós projektor pixeltranszformációs teszt.
- [ ] Radar nagyítás/kicsinyítés és a tanult görbe teljes megjelenítése.

**2026-12-02, LiDAR-kalibrációs kör:** elkészült az előző pont újramérése, a 360 elemű tanult háttér és a vetítési méret mentése/visszatöltése, az egyérintéses 450 ms-os elengedésdetektor, valamint az **alapból kikapcsolt** LiDAR → külső EXE bal kattintás. A célpontok a kijelző közepére igazított vetítési téglalapban jelennek meg. A szkennelő háttérszál nem olvas WPF vezérlőket. **A dedikált IRplidarController kalibrációs API, DPI-precizitás, Fit/Fill/Stretch és többujjas vezérlés még nincs kész.** A fordítás és hardverteszt szükséges.

**2026-12-02, LiDAR használhatósági kör (v1.6):** az öt célpontos kalibráció külön menthető minden LiDAR+kijelző párosra, a régi profil olvasható marad. A kalibráció csak érvényes online kijelzőre és teljesen kijelzőn belüli vetítési téglalapra indul; a háttértanulás hibája nem hagy aktív overlay-t. A pont rögzítésének elengedési küszöbe 350 ms. A kalibráció a GameHost meglévő eseménykezelőjével működik; a dedikált IRplidarController kalibrációs események és a többujjas hardveres működés továbbra is nyitott. **A tényleges Windows build és LiDAR A1M8 hardverteszt még nem történt meg.**

**2026-12-02, fordítási hiba és kalibráció finomítás (v1.7):** a felhasználó által jelzett `MonitorEdid.cs` / `IOException` CS0103 hibát javítottuk. A LiDAR háttértanulás legalább 30 szögadatot követel meg, különben nem indul hibás kalibráció. Az ujj eltűnésekor a lenyomott egérgomb a vetítési határokon kívül is felenged; a webes vezérlés az utolsó érvényes koordinátán enged fel. Vetítési méretváltásnál az aktív kalibráció érvénytelenné válik. **A tényleges Windows build és LiDAR hardverteszt továbbra is szükséges.**

### Minőség
- [x] A felhasználó által jelzett WPF/WinForms típusütközések és `Math.Hypot` fordítási hibák javítása.
- [x] **ÚJ:** Windows .NET 10 build és geometriai ellenőrzések kézzel indítható GitHub Actions workflow-ja, valamint önálló geometriai tesztprojekt (forráskód).
- [ ] Teljes Windows/.NET 10 build tényleges sikeres futtatása a legújabb változtatások után.
- [ ] LiDAR A1M8 hardverteszt, kétmonitoros/projektoros próba és automatizált koordinátatesztek.

**2026-12-02, előző kör:** a kalibráció 10 másodperces háttértanulása és az öt célpont a kiválasztott **online** kijelzőn is megjelenik (külön overlay, nem második játékpéldány). Új „Kalibráció betöltése” gomb: sorozatszám és kijelzőazonosító alapján visszatölti és ellenőrzi a mentett ötpontos profilt. **A kalibrációs overlay még nem DPI-pontos és nem kezeli a külön vetítési téglalapot; a valódi játék-kattintástovábbítás, a Unity EXE és a játék kétkijelzős tükrözése továbbra sincs kész.**

---

## 1. Cél és alapelvek

Az EasyWall külső, nem saját fejlesztésű játékokat is futtathasson: (1) Unity/Windows EXE, (2) webes játék vagy böngésző. Egyetlen futó játék képe jelenjen meg az EasyWall WPF-ablakába **ágyazott előnézetben**, opcionálisan egy kiválasztott másik kijelzőn (monitor vagy projektor) is. Az előnézetre kattintás és az RPLIDAR által érzékelt falérintés ugyanannak a játéknak ugyanarra a pontjára hasson.

A Windows kiterjesztett asztalát használjuk. A második kijelző lehet közönséges monitor; a projektor csatlakoztatása nem előfeltétel. Az EasyWall előnézete a fő panel része, **nem külön felugró ablak**. A külső program valódi ablaka lehet külön ablak a célkijelzőn; WPF-be történő natív beágyazása nem követelmény, mert sok Unity/DirectX alkalmazásnál megbízhatatlan. A játékablak méretét és kliensfelületét lehetőség szerint rögzítjük, de idegen program esetén teljes garancia nincs.

## 2. Ablakszerkezet és navigáció

- **Új főablak / kezdőképernyő** az alkalmazás indulásakor, két navigációs lehetőséggel:
  1. **LiDAR kezelő**: a diagnosztikai ablak a közös új vezérlőt használja.
  2. **Játékmegjelenítő – új felület**: új, önálló WPF-ablak.
- Az új ablakban felülről lefelé: **(A) kijelzőbeállítások keskeny sávja; (B) LiDAR-beállítások; (C) játékforrás és megjelenítés vezérlősávja; (D) nagy, átméretezhető, beágyazott játék-előnézet**.
- Az egyetlen `LidarController` szolgáltatást használjuk; két ablak nem nyit egyidejű, ütköző kapcsolatot ugyanarra az eszközre.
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
- **„Kalibrálás” mód gomb:** belépés/kilépés; **a részletes, ötpontos kalibrációs folyamatot a 7.1 fejezet írja le**. Kalibrálás után normál érintésérzékelés és kattintástovábbítás.
- A régi felület tanult távolságprofiljai és referencia-pontjai megőrzendők; az új eljárás a 7.1 fejezetben specifikált, néhány mérési részlet még pontosítandó.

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

### 7.1 Interaktív LiDAR-kalibráció – jóváhagyott felhasználói folyamat

A kalibráció a **Játékmegjelenítő új ablakának nagy előnézeti paneljében** jelenjen meg, és a kiválasztott aktív célkijelzőre/projektorra is kirajzolható legyen. A kalibráció idejére a játék helyett a kalibrációs felület látható; ugyanazok a pontok és állapotok jelenjenek meg a helyi előnézeten és a vetített képen, az adott kijelző saját skálázásával.

**1. Radar és környezettanulás**
- A korábbi LiDAR főablakban meglévő, radarszerű nézet újrafelhasználása: körben láthatók az aktuális mért távolságok, a tanult háttér/környezeti határ és az esetleges eltérések.
- A radar **nagyítható és kicsinyíthető** (Zoom +/−; opcionálisan egérgörgő), a mért adatok és a kalibrációs koordináták ettől nem változnak.
- **10 másodperces, képernyőn látható visszaszámlálás** 1–10 másodperces időjelzéssel. A radar ezalatt folyamatosan mutatja a beérkező méréseket és a tanulás előrehaladását.
- Az új Threshold szűrő a választott Minimum vagy Median móddal rögzíti az irányonkénti stabil háttérreferenciát; a játékhost alapértelmezése a medián. A megjelenített tanult görbe a visszaszámlálás végén **rögzül**; az élő mérés a későbbi érintésdetektáláshoz tovább működik.
- Tanulás közben a vetített terület előtt ne legyen kéz vagy mozgó akadály. Ha nincs elég érvényes mérés, hiba/újratanulás szükséges.

**2. Öt érintési referencia-pont, szigorú sorrendben**
1. **Bal felső** (a tényleges vetített játékfelületen belül, kis margóval).
2. **Jobb felső**.
3. **Jobb alsó**.
4. **Bal alsó**.
5. **Középső** ellenőrzőpont.

- Egyszerre **egy aktív piros célpont** jelenik meg ismert játék-/vetítési pixelkoordinátán. A GameHost átadja a LiDAR-vezérlőnek a célpont azonosítóját és **elvárt képernyőkoordinátáját**, majd aktiválja a célpont mérési módját.
- A LiDAR-vezérlőben a már meglévő **háttértanulás + tanult háttérhez képest közelebbi eltérés felismerése** szolgál az érintésdetektálás alapjául. Nem új, párhuzamos találatdetektálót építünk; a jelenlegi tanulási és eseménylogikát egészítjük ki.
- A mérési állapotok: **WaitingForTouch → Collecting → TouchReleased/Completed**, illetve Cancelled/Error. Az első érvényes új előtér-érintés elindítja a gyűjtést. A felhasználó tetszőleges ideig (akár egy percig) a célponton tarthatja az ujját; **nincs rögzített fordulatszám, mintaszám vagy mérési időkorlát**.
- A gyűjtés alatt az ugyanahhoz az érintéshez tartozó LiDAR-találatokból **folyamatosan frissített, robusztus átlagolt mérési pontot** számolunk (például XY-pontok átlagolása kiugró értékek szűrésével; a pontos algoritmus később tesztelendő). A felhalmozott mintaszám és minőség/stabilitás megjeleníthető, de önmagában nem fejezi be a mérést.
- A célpont mellett **élőben, egymás alatt** látható: **(1) az EasyWall által várt célképernyő-koordináta** pixelben; **(2) a LiDAR aktuális átlagolt koordinátája** (szög, távolság és/vagy LiDAR XY mm-ben); **(3) a LiDAR-mérésből aktuálisan számított képernyőkoordináta**, ha van már érvényes vagy ideiglenes transzformáció. Ha még nincs, egyértelműen „még nem számítható” felirat jelenjen meg, ne hamis pontosságú érték.
- **Az első pontnál még nincs ismert képernyő→LiDAR transzformáció:** a várt képernyőkoordináta ezért a vezérlőnek átadott célpont-metaadat, **nem használható önmagában fizikai LiDAR-találatok szűrésére**. Kezdetben a tanult háttérhez képest új, megfelelően elkülöníthető előtér-objektumot követjük; később, elegendő érvényes referenciapontból számolt ideiglenes leképezéssel szűkíthető a keresési tartomány. Több egyidejű előtér-objektum esetén bizonytalan találatot nem fogadunk el automatikusan.
- **Az ujj elvétele zárja le a mérést.** A találat megszűnését rövid, konfigurálható elengedési holtidő/debounce után tekintjük véglegesnek, hogy egyetlen kimaradt fordulat ne zárja le tévesen. Ekkor a vezérlő véglegesíti az átlagolt LiDAR-koordinátát, és **Completion eseményt** küld.
- A sikeresen lezárt pont **pirosról zöldre vált**, és a végleges mért koordináták a pont mellett maradnak. A következő piros pont csak az előző érintés tényleges megszűnése után aktiválódik. A program nem kér külön kattintást a rögzítéshez.
- Ha nem volt elegendő érvényes minta, a mérés megszakadt, vagy a pont túl bizonytalan, a rendszer figyelmeztet és az adott pont **újramérhető**; a hibás pont nem menthető automatikusan.

**2.1 LiDAR-vezérlő API és események – tervezett kiterjesztés**
- A `LidarController` szűrt pontjai és a `GameHostLidarSource` előtérpont-eseménye alapján működő **kalibrációs pontgyűjtési üzemmód**. A meglévő normál érintéses eseményeket ne törjük el; a két üzemmód eseményei és életciklusa legyenek elkülönítve.
- Tervezett API-szemantika (elnevezések nem véglegesek): `BeginCalibrationPoint(pointId, expectedScreenX, expectedScreenY)`, `CancelCalibrationPoint()`, `CalibrationPointProgress`, `CalibrationPointCompleted`, `CalibrationPointFailed`.
- A `Progress` esemény tartalmazza a célpontazonosítót, az elvárt képernyőkoordinátát, a gyűjtés állapotát, az aktuális átlagolt LiDAR-koordinátát, mintaszámot/minőségi mutatót és **opcionális** számított képernyőkoordinátát; a `Completed` a végleges mért pontot és a felhasznált minták összegzését. Az események WPF-szálra továbbítása a UI réteg feladata.
- A vezérlő feladata a LiDAR-találatok gyűjtése, háttérszűrése, követése, átlagolása és elengedés felismerése; a képernyőre rajzolás és a teljes ötpontos munkafolyamat a GameHost/CalibrationWizard feladata. A képernyő-koordinátára leképezést külön `ProjectionCalibration` szolgáltatás számolja; eredménye megjeleníthető a `Progress` mellett.
- A kalibrációs események és az aktív célpont **egyértelműen korrelálhatók**, hogy régi/késve érkező esemény ne rögzíthesse a következő pontot.

**3. Transzformáció és ellenőrzés**
- A négy sarok **ismert játék-/vetítési célkoordinátája** és a LiDAR által észlelt **négy különböző falpontja** alapján számoljuk a síkbeli projektív leképezést (**homográfia**), amennyiben a mérési geometria megfelelő. Ez eltér a korábbi hárompontos affin kalibrációtól; a meglévő LiDAR→fal XY transzformációval való kapcsolatot a megvalósításkor tisztázni kell.
- Az ötödik, középső ponttal **független ellenőrzést** végzünk: a mért LiDAR-pontból számolt játékpontot összevetjük az ismert középponttal, és **eltérést pixelben, opcionálisan százalékban** jelenítünk meg.
- Fontos korlát: az öt pont **csak a ténylegesen megérintett falpontok és a kijelzett célpontok párosítását** bizonyítja; nem garantálja a pontos kalibrációt, ha a LiDAR nem látja megbízhatóan a kéz érintését vagy a fal geometriája nem síkbeli.
- A Fit/Fill/Stretch módok, a vetített téglalap X/Y-ja és a játék mérete figyelembe veendő; a referencia-pontok a **ténylegesen látható aktív játékterületen** belül legyenek, nem a fekete sávon. Ha a vetítési geometria később módosul, a kalibráció érvényességét ellenőrizni kell.

**3.1 Fokozatos koordinátabecslés és automatikus tükrözésfelismerés**
- A LiDAR kalibrációs komponens minden újonnan lezárt referenciapont után újraszámolja a **legjobb jelenleg rendelkezésre álló** LiDAR→képernyő leképezést, és a `CalibrationPointProgress` adataival együtt elérhetővé teszi az aktuálisan becsült képernyőkoordinátát és a becslés állapotát.
- **1 pont:** csak egy referencia-eltolás ismert; teljes kétdimenziós képernyőkoordináta még nem becsülhető megbízhatóan. A UI ezt jelezze.
- **2 pont:** a két pont közötti irány, távolság és skála egy tengely mentén becsülhető; a teljes síkbeli leképezés és a tükrözés még **nem egyértelmű**, ezért a kijelzett képernyőpozíció csak feltételes közelítés, megfelelő jelöléssel.
- **3 nem kollineáris pont:** számolható teljes **affin transzformáció**; ennek lineáris részéből a koordinátarendszerek orientációja és az esetleges tükrözés (negatív determináns) automatikusan megállapítható, az alkalmazott koordinátakonvenciókhoz viszonyítva. Ekkortól már értelmes, de ideiglenes becsült képernyőkoordinátát mutatunk.
- **4 sarokpont:** kiszámoljuk a véglegesebb **projektív homográfiát**; a mért sarokpontok és az ismert képernyős célpontok párosítása automatikusan kezeli a fordított tengelyirányt/tükröződést is. A pontok sorrendjét és a leképezés érvényességét ellenőrizzük (degenerált vagy ellentmondásos geometria esetén hibajelzés).
- **5. középpont:** független ellenőrzőmérés a 4 sarok alapján számított transzformációhoz; az eltérés alapján a program jelezheti, ha az automatikus orientáció vagy a mérés hibás. A középpontot alapértelmezésben nem használjuk a négy sarokra illesztett modell elrejtett korrigálására.
- A **tükrözés automatikus**, nincs kötelező manuális „Tükrözés” kapcsoló a kalibrációs folyamatban. Az eredményben tárolható diagnosztikai adatként az orientáció/tükrözés állapota, de a kattintásokat mindig a számolt transzformáció alapján képezzük le, **nem alkalmazunk rá még egy külön, dupla tükrözést**.
- A LiDAR saját szögirány- és szögeltolás-beállításait külön kezeljük a **vetített képernyőhöz viszonyított** orientációtól: a kalibráció a ténylegesen mért pontpárok alapján határozza meg az összes szükséges képernyőirány-korrekciót. Nem írjuk felül automatikusan a hardverhez mentett szögbeállításokat.
- A WPF felület minden pontnál jelenítse meg, hogy a számított képernyőkoordináta **nem elérhető / becsült / affin / homográfiás / ellenőrzött** állapotú. A folyamat közben ezek frissülnek, miközben az elvárt célpont-koordináta változatlan.
- A mentett kalibráció tartalmazza a pontpárokat, a választott transzformációt és az orientációra vonatkozó diagnosztikai információt. Vetítési terület, képarány vagy a LiDAR helyének változásakor a kalibráció újraellenőrzendő.

**4. Jóváhagyás, újrakezdés, mentés**
- Az öt sikeres mérés után **összegző képernyő**: mind az öt zöld pont, ismert célkoordináták, mért LiDAR-koordináták, középponti eltérés és az esetleges figyelmeztetések.
- Két egyértelmű gomb: **„Kalibráció elfogadása és mentése”** / **„Kalibráció újrakezdése”**.
- Elfogadáskor a tanult háttér, az öt referenciapont, a számolt transzformáció, a kapcsolódó LiDAR sorozatszáma, a kijelző-/vetítési geometria és a releváns beállítások **tartósan mentődnek** (a GameHost ötpontos profilrendszerével és az új LiDAR-konfigurációval összehangolva).
- Újrakezdéskor a még nem jóváhagyott adatok elvetődnek, és a **radaros tanulás + visszaszámlálás** kezdetétől indul újra.
- Elfogadás után a kalibrációs felület helyére visszatér a játék, és a LiDAR-érintések az új transzformáció alapján a megfelelő játékpontokra kattintanak.
- A kalibrációt a felhasználó megszakíthatja; a korábban elfogadott kalibráció addig maradjon meg, amíg új jóváhagyott nem váltja fel.

**Később finomítandó technikai részletek:** a háttértanulás pontos távolságstatisztikája (min/max/robosztus), érintés megerősítésének küszöbei, a találati koordinátatartomány szövegezése, középponti eltérés elfogadható határa, illetve hogy a célpontokra vonatkozó kézi érintés a projektoron és a csak monitoros tesztüzemben hogyan történjen.

## 8. Tervezett komponensek (nem végleges)

- `LauncherWindow`: kezdőképernyő, LiDAR-diagnosztika és játékhost megnyitása.
- `GameHostWindow`: új négy szekciós felület.
- `DisplayDiscoveryService`, `DisplayProfileStore`: Windows-kijelzők és mentett profilok.
- `LidarController` és `GameHostLidarSource`: közös kapcsolat, health, szűrés és életciklus.
- `GameSourceManager`: webes és EXE-forrás kiválasztása/indítása.
- `GameWindowManager`: külső HWND és célkijelző, kliensméret.
- `GameCaptureService`, `GamePreviewControl`: élőkép és előnézet.
- `GameInputManager`, `CoordinateMapper`: egér/LiDAR események egységesítése.
- `ProjectionCalibration`: LiDAR-fal és vetített játékfelület közötti transzformáció.
- `CalibrationWizard` / `CalibrationOverlay`: radar, 10 mp-es tanulás, öt egymást követő célpont, visszajelzés és jóváhagyás.

## 9. Javasolt megvalósítási sorrend – csak későbbi jóváhagyás után

1. Új kezdőablak és üres GameHostWindow, meglévő funkciók megtartásával.
2. Kijelzőfelismerés, profilok szerkesztése/mentése/törlése, aktív célkijelző.
3. Web URL / WebView2 és panelbe ágyazott előnézet; második kijelzőn megjelenítés prototípusa.
4. Előnézeti egérkoordináták és játékinput továbbítása; fókusz- és DPI-tesztek.
5. Külső Unity/EXE ablakos indítás, kijelzőre helyezés, élő képrögzítés, méretkezelés.
6. LiDAR-sáv: discovery, health, motor, Normal/Force, állapotok.
7. LiDAR kalibráció a **7.1-ben rögzített ötpontos folyamat** alapján, falérintés → játékinput.
8. Mentés/visszatöltés, hibakezelés, többmonitoros és projektoros integrációs tesztek.

## 10. Elfogadási feltételek (tervezet)

- Két kiterjesztett Windows-monitorral, projektor nélkül használható.
- A játékmegjelenítő főablakból az egyetlen LiDAR-diagnosztika megnyitható.
- Kijelzőprofilok fennmaradnak újraindítás után; a felismert és mentett offline kijelzők megkülönböztethetők.
- A kiválasztott webes játék látható az EasyWall paneljében; tükrözés bekapcsolásakor ugyanaz a játék a célkijelzőn is.
- Az előnézet különböző mérete mellett azonos játékon belüli pontra kattintunk.
- LiDAR ki/be kapcsolás helyes scan/motor-életciklussal, health információval.
- A 7.1 szerinti kalibráció után a falérintés a megfelelő játékpontra kattint: zoomolható radar, 10 mp-es tanulás, négy sarok + középpont, piros/zöld pontok, mért koordináták, pontosságellenőrzés, elfogadás vagy teljes újrakezdés.
- Az ötpontos GameHost-kalibrációs profilok visszatölthetők; a régi önálló diagnosztikai felület megszűnt.
- Az előnézet és a vetítés külön Fit/Fill/Stretch módot támogat; Fit módban nem torzul a kép, Fill módban a kivágás, Stretch módban a nem egyforma tengelyskálázás helyes kattintási koordinátákat eredményez.
- A játékfelbontás, a vetített téglalap és az előnézet mérete egymástól függetlenül állítható, és a beállítások menthetők.

## 11. Nyitott kérdések / későbbi döntések

- **Kalibráció menete**: a 7.1 fejezetben rögzített; a zajszűrési küszöbök, koordinátatartományok megjelenítése és elfogadási pontosság még pontosítandó.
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

- **0.5 – 2026-12-02**: Fokozatos koordinátabecslés 1–5 pont alapján, automatikus tükrözés-/orientációfelismerés, affin→homográfia váltás, minőségi státusz és dupla tükrözés kizárása. Csak dokumentáció.

- **0.4 – 2026-12-02**: A kalibrációs célpont mérése idő- és mintaszámkorlát nélkül, ujjérintéstől elengedésig tart; folyamatos átlag és három koordinátasor, külön LiDAR kalibrációs üzemmód és progress/completion események. Csak dokumentáció.

- **0.3 – 2026-12-02**: Interaktív LiDAR-kalibráció: zoomolható radar, 10 másodperces háttértanulás, öt célpont, piros/zöld visszajelzés, mért koordináták, középponti ellenőrzés, jóváhagyás/újrakezdés és mentés. Csak dokumentáció.

- **0.2 – 2026-12-02**: Játék/előnézet/vetítés független méretei, képarányzár, külön Fit/Fill/Stretch módok, méretarány és kattintás-leképezés részletes terve. Kizárólag dokumentáció.

- **0.1 – 2026-12-02**: Első fejlesztési terv a felhasználó szóbeli specifikációjából. Kizárólag Markdown dokumentáció; **programkód nem módosul**.

## 13. Korábbi implementációs állapotnapló – 2026-12-02

A korábbi részletes állapotleírást az egységes, naprakész **Implementáció állapota – ellenőrzőlista** váltotta fel a dokumentum tetején. A még hátralévő feladatokat és az elkészült kódot ott vezetjük, hogy ne maradjon a dokumentumban ellentmondó, elavult lista.

## 2026-12-28 – A főablak négy vezérlősora

- **Kijelző és LiDAR:** a kijelző, a felismert LiDAR és az adott eszköz/kijelző páros mentett kalibrációja mindig elérhető. A részletek alapból zártak. Az indulás és az Újraindítás a sorozatszám alapján keresi vissza az eszközt (COM-port változhat); a kapcsolat bontása után visszatölti az utoljára kiválasztott profilt, elindítja a motort és a scan-t. Ha nincs tárolt eszköz és pontosan egyet talál, azt használja; több eszköznél választani kell. Érvényes ötpontos kalibráció mellett a ténylegesen beállított szűrőlánc találatait továbbítja; a szűrők tanulása közben nem küld játékbemenetet. Zöld = scan, piros = hiba, üres = nincs scan.
- **Alkalmazás vezérlése:** Webes (szerkeszthető URL, sikeres betöltések előzménye, dokumentumcím), Minijáték (telepített játékok), Alkalmazás (futó ablakok frissítése a lista megnyitásakor). Azonos gombpár, az aktív forrás típusától függő leállítás/leválasztás. A külső folyamat nem áll le leválasztáskor.
- **Vetítés:** alapból teljes fizikai kijelző. Egyedi méret és X/Y eltolás fizikai pixelben, az eddigi középponthoz viszonyítva; a teljes téglalapot megőrizzük, csak a kijelzőre eső rész látható. A natív ablakrégió a másik monitorra kilógó pixeleket levágja. A LiDAR-találatokat is ezen a látható metszeten belül továbbítjuk; részben látható kalibráció esetén az öt célpont a metszetbe kerül, de a teljes vászon koordinátáiban mentődik. A képernyőkép és felvétel a látható területet rögzíti. A külső ablakot nem mozgatjuk: ha kliensfelülete pontosan a kívánt téglalapot foglalja el, natív képe látszik, nem tükrözzük. Más esetben a vetítés az előnézet ütemében (kb. 5 kép/s) tükrözi, ha a Windows képrögzítése támogatja. A Megjelenítés kikapcsolása a tükröt szünteti meg, a kapcsolt alkalmazás eredeti ablaka változatlan marad. Egyes GPU-s vagy védett ablakok fekete képet adhatnak; egymást fedő forrás- és vetítőablaknál nem használunk visszacsatolást okozó desktop másolást. A vetítés nélkül indított webes játék megjelenítésének bekapcsolása betölti a célkijelzős példányt (az oldal állapota ekkor újraindulhat).
- **Csapat:** meglévő csapat kiválasztásakor azonnal aktív; új név esetén a szerkesztés hozza létre. A névsor, eredménynapló, fotó, egyetlen videó indító/leállító gomb és a mentések mappája a sorban található.
- A beállítások a korábbi `%LOCALAPPDATA%/EasyWall/game-host.json` fájlban maradnak; a kalibrációk korábbi JSON-jai olvashatók, a név opcionális. A korábbi egyedi vetítési profil nem alakul át automatikusan teljes képernyőssé. A tényleges projektoros, DPI-, COM-port- és játékpróbát Windows alatt, valós eszközön kell elvégezni.

## 2026-12-28 – LiDAR kezelősorok és automatikus ötpontos varázsló

- A játék-kattintás engedélyezése az első sorban van, alapértéke BE; a választás megmarad újraindításkor. A varázsló érvényteleníti a függőben lévő inputot, a játékbemenetet a mentésig vagy megszakításig blokkolja; a jelölőnégyzetet közben nem kapcsolgatja.
- A második sorban Normál/Force rádiógomb (futó scan váltása stop/start, a motor nem áll le), motor+scan BE/KI (az eszközkapcsolat megmarad), Tesztképernyő kapcsoló és LiDAR kezelő van. Az első sor Újraindítás gombja továbbra is teljes bontást, profilbetöltést és csatlakozást indít.
- A főablakban nincsenek fizikai határértékcsúszkák és találati listák. A közös LiDAR-kezelő mindig megnyitható. A teljes aktív lánc szabadon szerkeszthető, törölhető, bővíthető és átrendezhető; a kalibrációs varázsló ilyenkor szünetel. A kezelő külön Kalibráció mentése és Szűrők visszatöltése gombja a kiválasztott ötpontos fájl szűrőit kezeli a geometria módosítása nélkül.
- Új kalibráció: alap 20 jó minta, 100×100 mm mintaterület (külön szélesség, magasság). A 10 másodperces háttértanulás után automatikus az öt célpont; minden célpont előtt újabb 10 másodperc piros visszaszámlálás. A gyűjtés alatt kék a mintát kapó cél, sárga az elegendő minta, zöld a rögzített pont. A cél mellett a jó minták száma látszik. A sárga rövid visszajelzése után automatikus továbblépés. Rendben: 1 mintától manuális elfogadás. Újra: ugyanaz a lépés nulláról; Vissza: előző pont újramérése (az első pontról a háttérre, háttérről megszakítás). Esc/R/Backspace/Enter a kivetítőn is működik.
- A mintamátrix a nyers LiDAR X/Y minták térbeli indexe. Minden minta köré a megadott teljes szélességű/magasságú téglalapot tesszük; a benne található minták száma és koordinátaösszege frissül. A legtöbb mintát tartalmazó környezet átlagából számított poláris érték mentődik. A cella nem kerekíti a koordinátákat. Tartós zaj esetén 10 000 mintánál a legrégebbi 1000-et elhagyjuk. A célpont pixelkoordinátája a látható metszetre esik, a teljes vászon koordinátáiban.
- Az eredményoldal a mért pontokat, leképezési módot és középponti eltérést mutatja. A homográfia az első választás; ha nem számítható, az érvényes affin modellek közül az összes ponton legkisebb négyzetes hibájút választjuk. Nagy eltéréssel is elfogadható, de semmilyen érvényes leképezés hiányában az Elfogadás gomb tiltott. A mentés aktiválja a pontos profilt. A megszakítás (törlés/Vissza a háttérnél) a korábbi teljes fizikai szűrőkonfigurációt és aktív leképezést állítja vissza; nem törli a korábbi mentett profilokat.

## 2026-12-28 – EasyWall Dark grafikai téma

- A játékhost négy vezérlősora, az összecsukható részek és az eredeti vezérlőnevek/eseménykezelők megmaradnak. A téma nincs ráerőltetve a játékok saját webes vagy külső képére.
- A `Themes/EasyWallDark.xaml` közös WPF erőforrásszótár tartalmazza a sötét palettát, gomb-, legördülőlista-, szövegmező-, jelölőnégyzet-, rádiógomb- és keretsablonokat, valamint a vektoros ikonokat. A `Themes/EasyWallArtwork.xaml` tartalmazza a felbontásfüggetlen projektor/LiDAR márkagrafikát. Ezek a főablakban vannak betöltve, így a többi kezelőablak később külön is átállítható ugyanerre az arculatra.
- A készenléti kép csak akkor jelenik meg, amikor nincs aktív vagy betöltés alatt lévő játék, és nincs kalibrálás. A beágyazott WebView2 ilyenkor ténylegesen rejtett; működő játéknál a korábbi megjelenítési mód marad.
- Windows alatt a natív címsor DWM sötét megjelenítést kér, a rendszerablak kezelése és a natív Snap megmarad. Az egyes Windows-verziók eltérő címsorszínt használhatnak.


### Élő szűrőmódosítás és újratanítás

A LiDAR kezelő az összecsukott fő fejlécben is elérhető. A játékhost és a
kezelő egyetlen közös COM-kapcsolatot és szűrőláncot használ. A host nem
kényszeríti ki a korábbi négy szűrőt, nem alkalmaz még egy Window- vagy
Threshold-margin ellenőrzést. A szűrők pontos sorrendje, többszörös
példányai és az üres lánc is megmaradnak a JSON-ban. Az ötpontos
geometriai leképezés továbbra is a nyers poláris koordinátát használja.

* A Threshold szerkesztőjében az **Újratanulás – törlés + Collect** mind a
  360 régi, mért vagy interpolált értéket törli. Tanulás közben a mérés
  fut; ne legyen kéz vagy labda a mérősíkban. Medián módban legalább három
  minta kell egy fokhoz. Válts Active-ra, majd Save.
* Stable módban nincs szűrés és nincs gyűjtés. Empty törli a hátteret.
  Active módban a hiányzó irányok körkörösen interpolálódnak; a referencia
  fokonként kiolvasható, átírható vagy törölhető. Törölt horgony esetén a
  szomszédos horgonyokból új interpoláció készül.
* Az új játékhost alap Threshold-beállítása 15 mm minimum és 44 mm margin;
  a már mentett profil tényleges értékeit nem írjuk át. Például 2000 mm
  háttérnél a 1956 mm-nél közeli, legalább 15 mm-es pontok jutnak tovább.
* A szűrőszerkesztő Save alkalmazza a változást; Cancel az eredeti
  példányt állítja vissza. A külön **Kalibráció mentése** az aktív
  ötpontos profil meglévő fájljában frissíti a teljes szűrőláncot;
  **Szűrők visszatöltése** a lemezről olvas, a portot és a geometriai
  leképezést nem módosítja. Tanulás vagy folyamatban lévő ötpontos
  varázsló alatt az aktív fájl felülírása nem lehetséges.
* A varázsló Szünet gombja és a kezelő megnyitása megállítja a
  visszaszámlálást és a kalibrációs mintagyűjtést. Folytatáskor az aktuális
  célpont tíz másodperces visszaszámlálása újraindul, a korábban lezárt
  pontok maradnak. Szüneteltetett háttérlépésben a kézzel elkészített aktív
  Threshold használható, törölt Threshold esetén nincs háttértanulás.
* Jó minta: a teljes láncon átjutott fizikai mérés, amely a nyers XY
  koordináták legsűrűbb, alapból 100×100 mm-es téglalapjába tartozik.
  Minden mérés körül fél szélességgel és fél magassággal vizsgáljuk a
  szomszédokat, a legtöbb szomszédot tartalmazó csoport átlagát mentjük.
  Egy érintés több mintát adhat. A Quality, Threshold, Window és
  CutCount, illetve a tárgy távolsága vagy mozgása lassíthatja a gyűjtést.
* Szűrőszerkesztés, tanulás és kalibrálás alatt nincs játék-kattintás.
  A Threshold törlése vagy Stable/Empty állapot a háttérpontokat is
  átengedheti; ilyen kísérlethez kapcsold ki a játék-kattintás jelölőnégyzetet.
