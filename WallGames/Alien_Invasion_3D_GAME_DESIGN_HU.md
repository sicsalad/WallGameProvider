# Alien Invasion 3D – Idegenek köztünk
**WallGames / Unity 6.3 / URP · 1. játékterv · először játszható, látványos alapverzió**

## 0. EZT A PROMPTOT ADD BE ELŐSZÖR A UNITY AI-NAK

> A meglévő **WallGames** Unity-projektben dolgozz, ne hozz létre új projektet. Módosítás előtt olvasd el ennek az `Alien_Invasion_3D_GAME_DESIGN_HU.md` fájlnak a többi részét is (az angol megfelelője az `Alien_Invasion_3D_GAME_DESIGN_EN.md`). Készíts valóban játszható, vizuálisan igényes **Alien Invasion 3D** játékot. A teljes munkára kb. **600 Unity AI kredit** a tervezési felső keret, nem kötelező elkölteni. Ha nem látod a fogyasztást, ne állítsd, hogy tudod: a lenti prioritások szerint dolgozz, használj újra elemeket, és bizonytalan keret esetén a minimálisan játszható változatnál állj meg.
>
> **A fő feladatod a Unityben elkészíthető grafika és megjelenítés.** A legtöbb erőforrást EGY szép, eredeti, színes 3D vidámparki térre, stabil vetítőbarát kamerára, megvilágított anyagokra, újrahasználható riggelt/animált emberi és idegen prefabokra, jól felismerhető álca–átváltozásra, nagy 3–5 találatos idegenre, animált huncutságokra, részecskeeffektekre és eredeti rövid hangeffektekre fordítsd. Valódi, szerkeszthető, a projektbe mentett scene/prefab/Animator/Particle System/audio asseteket készíts; ne helyettesítsd ezeket UI-sprite-okkal, egyszerű helykitöltő kapszulákkal vagy csak kódból álló demóval. Kevés, jó minőségű újrahasználható asset legyen, ne sok közepes. Használj meglévő kompatibilis, jogtisztán rendelkezésre álló asseteket, illetve készíts eredetieket. Kerüld a szerzői jogvédett karakterek, zene, nem engedélyezett letöltések használatát.
>
> Hozz létre egy külön `Assets/Scenes/Games/AlienInvasion3D/AlienInvasion3D.unity` jelenetet Setup → Playing ↔ Paused → Results panelekkel. Adj játékcsempét a meglévő játékválasztóhoz és regisztráld a scene-t a build scene listában. A setup, HUD és eredményképernyő a meglévő **BalloonPop3D** látványát és használati módját kövesse: csapatválasztás, aktív játékosok, üzemmód, időtartam, nehézség, célpontméret, kattintásteszt, Indítás, Vissza, Szünet és Eredmény. Teljes képernyő a kiválasztott kijelző natív felbontásán, a meglévő `WallDisplayController`-rel, az asztali felbontás módosítása nélkül. Készíts eredeti csempeképet, messziről jól látható nagy gombokat és ünnepélyes eredménymegjelenítést.
>
> Legyen egy végigjátszható rövid menet: emberek sétálnak a téren; néhányan álcázott idegenek; látható figyelmeztetés után átalakulnak; a lelepleződött idegenek találatra játékos elfogás/teleport VFX-szel tűnnek el, a civil eltalálása sérülés nélkül pontlevonást okoz; egy nagy idegen több találatra reagál, látható életerővel; legalább egy idegen huncutságnak van előre jelzett határideje, és büntetése, ha nem állítjuk meg. Legyen egyjátékos, egyidejű kooperatív és egyidejű színtulajdonos szerinti verseny mód (lásd a szabályokat). Egyszerű időzítő, spawn/mozgás, pontozás és eredmény legyen. A collidereket, rétegeket, útvonalakat, animációs átmeneteket és hangokat Inspectorban állítsd be.
>
> Használd a meglévő **`WallHitBridge.GameplayHit`** eseményt (már képernyőpixel), a jelenlegi Input System egér/érintését és egy közös kameraraycast kezelőt. Használd újra az UI routingot, tartós Named Pipe-ot, közös csapattárolást/színpalettát és eredménykezelést; ne írj második pipe szervert és ne írd át a közös infrastruktúrát. Vedd fel a scene-t a közös kijelzővezérlő játéklistájába. A dekoratív HUD és X jelölők ne blokkolják a találatokat, a valódi gombok igen. Escape: főmenü, Space: szünet, F1/F2/F3 úgy működjön, mint a BalloonPop3D-ben. Ne használj rögzített 1920×1080-as inputtranszformációt.
>
> A gameplay kód legyen rövid, elkülönített, Inspectorból paraméterezhető és később cserélhető. A külső C# fejlesztő tovább finomítja az egyensúlyt, poolingot, tartós mentést, lokalizációt, további módokat/pályákat, automatizált teszteket és integrációt. Ne költs kreditet általános keretrendszerre, új csapatkezelőre, kalibrálásra, új inputprotokollra, teljes buildre, sok pályára, részletes tesztgenerálásra vagy nagy refaktorálásra. A BalloonPop működését ne változtasd meg. A végén egy rövid Unity Play Mode alapellenőrzést végezz (egy menet, átalakulás, civil büntetés, többtalálatos boss, pause/back és menü input), mentsd a scene/prefab asseteket és .meta fájlokat. Sorold fel az assetek útvonalát, a maradt helykitöltőket vagy hiányzó bekötéseket, hogy mi működik ténylegesen és mi nem; nem tesztelt működést ne jelents ellenőrzöttnek.

**Javasolt relatív kreditmegosztás (tervezési irány, nem a Unity tényleges árazása):** 32% környezet/kamera/anyagok (~192 kredit), 30% karakter/rig/animáció (~180), 18% VFX/SFX (~108), 12% scene/UI összeállítás (~72), 8% minimális kód és alappróba (~48). Ha a generálás drágább, előbb csökkentsd a variánsokat és dekorációt, mint a játszhatóságot. A már használható asseteket ne készítsd el újra és újra. A Unity AI-tól nem kérünk külső buildet, CI-t vagy Git push-t.

## 1. Játékkoncepció

Eredeti, vidám sci-fi kaland interaktív projektoros falra: egy forgalmas 3D vidámparkba alakváltó idegenek szivárognak be. A játékosok puha labdával a falra dobnak vagy megérintik azt, hogy elkapják a lelepleződött idegeneket és megvédjék a látogatókat. Meseszerű, családbarát akció, nem horror, nincsenek valósághű fegyverek, erőszakos jelenetek. Az emberek nem sérülnek és nem halnak meg a képernyőn: a téves találat egy vicces meglepődést vált ki. Az elfogott idegen színes fénnyel teleportál el. A karakterek alakja több méterről is azonnal felismerhető legyen.

Elsőként egyetlen teljes helyszín: **Csillagfény Vidámpark (Starlight Funfair)**. Később lehet kisvárosi főtér, űrkikötő, varázserdő, éjszakai vidámpark; ezeket az első körben nem kell elkészíteni. Minden grafika eredeti vagy a projektben jogszerűen rendelkezésre álló anyag legyen.

## 2. Első játszható alapverzió: a Unity AI prioritásai

| Prioritás | Elkészítendő | Minimálisan elvárt |
|---|---|---|
| P0 | Valódi 3D pálya | Egy igényes tér, bódék, óriáskerék/körhinta sziluettje, ösvények, növények, égbolt és mozgó háttér; kész világítás és kamera |
| P0 | Karakter prefabok | Egy riggelt emberi alapmodell legalább 3 felismerhető ruha/haj/anyagvariánssal; 2 jól elkülöníthető kis idegen; 1 nagy boss; helyes pivot, collider és animált mozgás |
| P0 | Animációk | Ember idle/séta/meglepődés, idegen álca → átalakulás → huncutság → találat → elfogás, boss találati és eltűnési animációk; újrahasználható klip/controller; nincs T-pose |
| P0 | Effektek és hang | Átalakulás csillogás, előjelzés, találati felvillanás, teleport részecskék, civil ártalmatlan reakció, boss pajzs/HP, határidő siker/kudarc, ünneplés; rövid eredeti hangok, ha belefér vidámparki ambience-loop |
| P0 | Játszható menet és UI | Játékcsempe, mentett scene, setup, alap 2 perces menet, bekötött vezérlők, eredmény és visszalépés; meglévő rendszerek használata |
| P1 | Finomítás | Néhány további anyag/karaktervariáns, másodlagos háttérmozgás, szép ikon/csempe, AudioMixer, rövid útmutató, ha belefér |
| Később | Külső fejlesztő | További pályák, körönkénti verseny, kiegyensúlyozott randomizálás, lokalizáció, részletes automatizált tesztek, jobb adapterek, végleges optimalizáció |

**Kredit-ellenőrzési pont:** a helyszín és egy működő ember–idegen páros után ellenőrizd a látványt és az átváltozást; ezután a boss és effektek, majd a meglévő UI/input bekötése következzen. Ne készíts második témát vagy saját általános keretrendszert, amíg az alap assetek hiányoznak. Ha csak a minimális változatra elég a keret, azt fejezd be és jelezd a hiányzó P1 elemeket.

## 3. Látvány és 3D játéktér

- Stílus: lekerekített, színes stilizált 3D, kifejező arcok, türkiz/magenta/lime akcentusok meleg pasztell háttéren. Világos nappali hangulat, jól elkülönülő előtér és háttér. Kerüljük a véres, horrorisztikus megjelenést, túlzó bloomot, gyors, teljes képernyős villogást.
- Kamera: stabil szemből, enyhén megemelt perspektíva vagy közel ortografikus nézet, a tér szélessége és mélysége is érzékelhető. Ne apró figurákat lássunk felülnézetből. Ne legyen automatikus kamerapan, zoom vagy célzást megzavaró rázás. Teljes viewport, a széleken képernyőarányos belépési/kilépési határok.
- Séta: 2–3 mélységi sávban, Unityben szerkeszthető waypointokon két irányba, alkalmanként közeledve/távolodva. Legyen hihető járás, megfelelő távolság, kevés takarás; az elöl járók ne takarják folyamatosan a mögöttük lévőket. Környezet/VFX ne fogjon el célponttalálatot.
- **Képernyőn érzékelhető méret:** normál figurák a képmagasság 9–15%-a, boss 18–28%; alapméreten a minimum kb. 8% (1080p-n ~86 pixel). A méretcsúszka a látható modellt és a collidert együtt skálázza. Ne apró arcot kelljen megcélozni.
- Környezet: szerkesztett 3D GameObjectek, URP anyagok, egyszerű LOD/instancing, kiegyensúlyozott világítás/árnyék. A háttérben finoman mozoghatnak a játékok és díszek. A célpontok mögött ne legyen túlságosan zajos háttér.
- Eredeti játékválasztó csempe: barátságos, emberi álcából kikukucskáló idegen, mögötte a vidámpark; tiszta cím, más játékok arculatának másolása nélkül.
- A modellek, textúrák, anyagok, prefabok, animációs klipek/controllerek, VFX és SFX szerkeszthető, elmentett Unity assetek legyenek. Alacsony/közepes poligonszám, közös textúraatlaszok, anyagvariánsok, ahol lehet közös csontváz/animáció. A scene-ben a tényleges assetreferenciák legyenek beállítva. Futásidőben ne kelljen AI eszközt futtatni.

### 3.1 Karakterek és viselkedés

| Típus | Látvány és mozgás | Viselkedés, találat |
|---|---|---|
| Civil | Barátságos, változatos megjelenésű emberek, ruhák, sapkák; séta/idle | Ártalmatlan; téves találatkor vicces meglepődés, sérülés nélkül, pontlevonás és rövid cooldown |
| Álcázott idegen | Ugyanolyan emberi variánsok, nincs állandó árulkodó jel | Rövid villódzás, furcsa arckifejezés vagy csápfény jelzi az átalakulást |
| Tréfamester | Kis kerek zöld/türkiz idegen nagy szemekkel, csápokkal, pattogó mozgással | Korlátozott ideig látható, egy érvényes találat elkapja; energiabuborékba zárhat egy látogatót |
| Fürge idegen | Lila/narancs, külön sziluett, gyors, még jól célozható | Egy érvényes találat elkapja; vidámparki lámpát vagy táblát zavarhat meg; gyorsabb átváltozás/menekülés |
| Nagy idegen / boss | Jóval nagyobb barátságos szörnyalak, világító páncél/pajzs, saját megjelenési jelzés | Rögtön látható igazi alakban, könnyű/normál/nehéz módban 3/4/5 találat; minden találatnál felvillan, HP-pontok/pajzsszegmensek fogynak; a végén ünnepi teleport |

Az emberi és álcázott változatok lehetőleg közös riget használjanak. Előny a valódi crossfade/dissolve, rövid átalakulási póz és hang; ha a mesh morph túl költséges, rövid VFX-szel kísért gyermekmesh/prefab-váltás elfogadható. **Az átalakulási állapot és a collider állapota együtt változzon.** Legyenek jól értelmezhető Animator paraméterek/triggerek (pl. Speed, Revealed, Hit, Mischief, Captured). A gameplay határozza meg az állapotot, az animáció megjeleníti azt. Elfogáskor azonnal tiltani kell a pontozható collidert.

### 3.2 Az idegenek akciói (huncutságok)
A lelepleződött idegen jól látható figyelmeztető gyűrűvel, visszaszámlálással és effekttel előre jelezhet egy ártalmatlan fantasy akciót: például lebegő buborékba zár egy látogatót, ideiglenesen lekapcsolja egy bódé neonfényeit, vagy vicces idegenjelmezbe változtat egy látogatót. A jelzés a játéktérben legyen, ne modális ablakban. Határidő előtt elfogva az idegent az akció megszakad; kudarc esetén **egyetlen** pontlevonás és effekt történik. Nincs sérülés, vér vagy valódi embercsoportok negatív bemutatása. Az alapverzióban egy működő akció és egy további elkészített akcióeffekt-variáns szükséges; a többi bővítési pont.

### 3.3 Effektek és hangok
- Megjelenés/átalakulás: rövid csillogó dissolve és felismerhető elektronikus csippanás.
- Érvényes találat: pontos, helyi részecskeeffekt, pontfelirat és rövid eredeti visszajelző hang. Boss: külön pajzshang és nagyobb végső teleport.
- Civil: vicces felkiáltó buborék, ártalmatlan meglepetés, eltérő lágy hibajelzés.
- Huncutság: látható visszaszámlálás és előrejelző hang, külön visszajelzés sikerre/kudarcra.
- Eredmény: ízléses tűzijáték/konfetti és rövid eredeti ünnepi hang; az ambience/zene igazodjon a szünethez, scene-váltáshoz és hangerőhöz.
- Kizárólag eredeti/generált hangeffektek vagy jogszerűen elérhető projektassetek; rövid, újrahasználható klipek, külön SFX/ambience hangerő. Zene opcionális; ne másolj ismert zeneszámot, felismerhető zenei részletet vagy védett assetet. Minden fontos hangjelzésnek legyen vizuális megfelelője. Korlátozott számú hanglejátszás; ne legyen hangzuhatag. Ne hozz létre második globális AudioListenert vagy tartós hangvezérlőt.

## 4. Setup, kezelőszervek, teljes képernyő

**Referencia a tényleges meglévő scene és szkriptek:** BalloonPop3D setup, HUD, eredmény és WallGames launcher. Ugyanahhoz a sötétkék/neon cián felülethez illeszkedjen, szerkeszthető uGUI vezérlőkkel, mögötte/mellette élő 3D vidámparki/idegen előnézettel. Ne kelljen az eredeti grafikát pontosan másolni; olvasható legyen messziről. A közös csapatválasztás, névsor/színek és settings mappa maradjon meg. 16:9 és más képarány is működjön, ne vágódjanak le gombok.

| Beállítás | Értékek / alapérték | Jelentés |
|---|---|---|
| Csapat / játékosok | Aktív központi csapat, résztvevők ki/be; 1–100 névsorelem | Ugyanaz a csapat, mint a lufis játékban, görgetés/keresés, nincs külön központi névsor |
| Játékmód | Egyjátékos / Kooperatív / Verseny; több főnél alap Kooperatív | Lásd 5. fejezet. Egyjátékoshoz egy kijelölt játékos vagy helyi névtelen játékos. |
| Időtartam | 1 / 2 / 3 / 5 / 10 perc; alap 2 | Közös időzített menet |
| Nehézség | Könnyű / Normál / Nehéz; alap Normál | Sűrűség, sebesség, láthatósági idő, boss HP |
| Karakterméret | 75–175%, alap 120%, 5%-os lépések | Modell és collider, ha lehet élő előnézet |
| Effektek | 50–150%, alap 100% | Effekt mérete/intenzitása, nem a találati terület vagy a pont |
| Kattintásteszt | Ki/Be, alap Be | Pontos X minden gameplay találat helyén 1,7 mp-ig, melléfogásnál is, inputblokkolás nélkül |
| Hang / ambience | 0–100%, alap 75/50 | Külön hangerő |
| Pálya | Csillagfény Vidámpark, az alapverzióban egyetlen pálya | Bővíthető, ne legyen nem működő választható pálya |

Indítás előtt ellenőrizzük a résztvevőket és versenyben az egyedi színeket; Vissza: főmenü. Egy képernyőn csapatnév, teljes/aktív létszám, névsor, beállítások, előnézet; külön eredménynézet. A beállítások és a kiválasztás a játék saját mentésében álljanak vissza, amikor a mentési adapter elkészül. Központi csapat nélkül helyi demó alapértékek, ne generáljunk hamis csapatfájlokat.

Játék HUD: idő perc:másodperc, pont, elfogások és hibák száma, boss HP ha aktív, versenyben játékosnevek/színek, Pause/Resume és Főmenü. A nem interaktív feliratokon/paneleken menjenek át a 3D találatok. **F1** kezelőgombok elrejtése, **F2** pontlista elrejtése, **F3** teljes HUD elrejtése a BalloonPop3D mintájára. Space: szünet/folytatás; Escape: MainMenu, nem programkilépés. Szünetben a logikai idő, mozgás, spawn, akcióhatáridők, animációk/részecskék/hangok megállnak; setupban, szünetben és eredménynél nincs pontozás; állapotváltáskor a régi függő találatokat el kell dobni. Eredmény: új játék/setup és főmenü; teljesített eredmény egyszer kerül mentésre, félbehagyott menet nem.

Teljes képernyő a választott kijelzőn, setup és eredmény közben is. A meglévő `WallDisplayController` jelenleg BalloonPop3D és HitTest jeleneteket ismer fel játékként: csak egészítsük ki a játékpredikátumot az AlienInvasion3D névvel. A natív felbontásos FullScreenWindow működést és kijelzőkezelést használjuk; se exkluzív videómód, se asztali felbontásmódosítás. Teljes kameraviewport, reszponzív anchorok és Canvas Scaler a felülethez, nem a játékkoordináták számolásához.

## 5. Szabályok és üzemmódok (javasolt kezdőértékek, később hangolhatók)

**Közös működés:** a menetben a kép széléről érkeznek és a téren átsétálnak az emberek, majd távoznak. Egy részük álcázott idegen. Normál módban tipikusan egyszerre 8–12 karakter. Rövid, 0,7–1,2 mp-es előjelzés után a lelepleződés kb. 3–5 mp-ig tart, utána a még el nem kapott idegen visszaálcázza magát vagy távozik. Az első 10 mp bevezető szakasz, utána fokozatos nehezedés. Az idő lejártakor vége. Csak látható, éppen megcélozható karakter található el; a melléfogás nem ad pontot.

| Esemény | Pont | Megjegyzés |
|---|---:|---|
| Lelepleződött Tréfamester elkapása | +10 | Egy érvényes találat |
| Lelepleződött Fürge idegen elkapása | +15 | Egy érvényes találat |
| Nagy idegen elkapása | +30 | Csak egyszer, az utolsó találatnál; a többi csak HP-t csökkent |
| Civil eltalálása | -5 | Meglepődés, 0,6 mp reakció-cooldown; nincs sérülés |
| Álcázott idegen eltalálása leleplezés előtt | -1 | Bizonytalan tipp, rövid reakció, nem történik elfogás; érdemes megvárni a jelet |
| Huncutság sikeres végrehajtása | -5 | Egyszer akciónként; elfogással megszakítható |
| Melléfogás / háttér / UI | 0 | Ha engedélyezett, X marker; nincs játékmeneti hatás |

Egy találat legfeljebb az előtte lévő, látható, megcélozható karaktert érinti; rövid karakterenkénti debounce (pl. 120 ms) megakadályozza, hogy összeérő mérési pontok egyetlen labdadobással azonnal legyőzzék a bosst. Civilnél a reakció-cooldown is érvényes. Elfogáskor azonnal tiltott collider, nincs dupla pontozás. Boss: 3/4/5 találat nehézségtől függően, HP-pontok láthatók. Külön későbbi dobások rendesen fogyasztják a HP-t. Lehet negatív pontszám, nincs rejtett nullára korlátozás. Elkapás/teleport, nem megölés.

### Játékmódok
1. **Egyjátékos:** egy résztvevő személyes pontszáma; cél a lehető legtöbb pont.
2. **Kooperatív:** a kijelölt játékosok egyszerre játszanak, közös pontszám; a célpontoknak nincs játékoshoz rendelt színük. Eredmény: összpont, elfogott idegenek és hibák.
3. **Verseny (egyidejű, színtulajdonos-alapú):** minden karakter, a civil is, egyértelmű tulajdonosszín-gyűrűt/jelvényt kap; a szerepeket és lehetőségeket igazságosan osztjuk el az aktív színek között, és a találat pontja/büntetése a célpont színtulajdonosához kerül, nem a dobó személyhez. A legtöbb pont nyer; azonos pont közös helyezés. A setup kiírja: „Célozd a saját színedet; a pont a célpont színéhez kerül.” Az idegen testszíne önmagában nem játékosszín. **A meglévő Named Pipe csak koordinátát küld, nem játékosazonosítót**; az egymásnak történő szándékos zavarás nem azonosítható, ne állítsuk az ellenkezőjét. Ha több játékos van, mint egyszerre célpont, egymást váltó spawn-hullámokban legyenek sorra kerülő színek. Az egyenlő hosszúságú körönkénti, egy aktív játékossal történő szigorúbb verseny későbbi fejlesztési feladat, nem az első Unity AI kör része.

### Nehézség és fokozódás (kezdeti ajánlás)

| | Könnyű | Normál | Nehéz |
|---|---:|---:|---:|
| Maximum egyidejű ember/idegen | 8 | 12 | 16 |
| Álcázott idegenek aránya (kb.) | 35% | 30% | 25% |
| Látható idegen idő (mp) | 5 | 4 | 3 |
| Mozgássebesség szorzó | 0,8 | 1 | 1,25 |
| Boss HP | 3 | 4 | 5 |
| Huncutság határideje (mp) | 5 | 4 | 3 |

A menet kb. 40%-ánál jelenjen meg az első boss, ha még nincs aktív; egyszerre csak egy boss; hosszú menetben opcionálisan később újra. Maradjon nagy, a nehézség ne apró célpontokon múljon. Pontszám egész számként látható. Seedelt, kiegyensúlyozott szerepsorrend, színspecifikus egyenlő lehetőségek (speciális idegenek/huncutságok is), részletes statisztika külső fejlesztői finomítás. Az alapváltozatban körbejáró színkiosztás és szerepütemezés; ne állítsuk a véletlen versenyről, hogy tökéletesen igazságos, amíg nincs ellenőrizve.

## 6. Integrációs szerződés – a létező projekt használata

Ezek létező WallGames fájlok (a repó alapján ellenőrizve; módosítás előtt nézd meg az aktuális checkoutot):
- `Assets/Scripts/Core/Input/WallHitBridge.cs` (namespace `WallGames.Core.Input`): alkalmazásszintű, tartós `EasyWall.Unity.Hits.v1` pipe fogadó, egy UTF-8 normalizált `x;y\n` üzenet, x/y [0,1], origó bal felső. A `DisplayPoint` alakítja képernyőpixellé és fordítja az Y-t. A scene helyi `WallHitBridge.GameplayHit` eseménye már **Unity képernyőpixel, nem normalizált érték**. A bridge főszálon, először az UI-ra irányít. Scene consumer fel-/leiratkozás enable/disable, `DiscardPendingHits()` navigáció/menetváltáskor. Nem új pipe szerver, nincs második Y-fordítás vagy saját monitoroffset. A protokoll változatlan.
- `Assets/Scripts/Games/BalloonPop3D/BalloonPop3DGame.cs` az input minta: egér/érintés az új Input Systemből; helyi gameplay előtt `RouteUI(point,false)`, pipe-nál `GameplayHit`. Egyetlen `ProcessHit(Vector2 screenPoint)` ellenőrzi az állapotot és viewportot, pontos X markert rajzol, `Camera.ScreenPointToRay` és megfelelő physics layer mask alapján a tényleges karakter colliderét találja meg, csak a legközelebbi célpontot. Érintésből szimulált egérinput ne adjon dupla pontot. UI esemény egyszer menjen. Dekoratív HUD elem, effekt, marker `raycastTarget=false`. LiDAR nélkül is játszható; a valós pipe próba később EasyWall-lal.
- `Assets/Scripts/Launcher/LauncherScreen.cs` a scene-ben elmentett `go:<sceneName>` nevű gombokat köti a scene-váltáshoz. A GameSelectionben legyen `go:AlienInvasion3D` nevű mentett csempe (használható meglévő üres hely), a MainMenu meglévő játékválasztójából elérhetően. Az `Assets/Scenes/Games/AlienInvasion3D/AlienInvasion3D.unity` scene kerüljön a build scene listába. Ne generáljuk újra a meglévő launcher scene-eket.
- `Assets/Scripts/Core/WallDisplayController.cs`: az `IsGame` listába az `AlienInvasion3D` név kerüljön, meglévő natív kijelző/ablakkezelés és inputvédelem megőrzésével.
- `Assets/Scripts/Games/BalloonPop3D/BalloonRules.cs`: `BalloonTeamAdapter`, `BalloonPalette` (0–99 index). Közös `WallGames.Core.SharedTeamLocation.Resolve()`, `InitializeActiveTeam()` és `WallGames.ActiveTeam`. A `<root>/<team>/Team.json` Members(Name, Color) mezőket olvassuk. Használjuk a palettát; a BalloonTeamAdapter.Save **nem használható az Alien mentéséhez**, mert BalloonPop.json-t ír. Saját `<root>/<team>/Settings/AlienInvasion3D.json` (helyi módban saját kulcsok). Ha az első AI passzban nem egyértelmű az integráció, elhatárolt adapterpont maradjon, ne új/dublírozott globális tároló.
- `Assets/Scripts/Core/Results/WallGamesResults.cs`: meglévő `WallGamesResults.Submit(WallGameResult)`. gameName="Alien Invasion 3D", teamName, durationSeconds, mode, points, hits, valamint játékos name/color/points/hits/placement. Itt hits = elfogott idegenek száma (dokumentálva). Versenysorrend csökkenő pont, holtverseny közös helyezés. Solo/kooperatív közös és személyes értékek egyértelműek (közös pontszámot ne másoljuk minden résztvevőhöz). További statisztika később, meglévő formátum megtörése nélkül.
- `Assets/Scripts/Core/Audio/SceneMusic.cs`: opcionális meglévő scene zenelejátszó, ha engedélyezett audio van; scene-helyi hang, szünet kezelése. Ne legyen új globális service.

## 7. Szerkeszthetőség és átadás a külső C# fejlesztőnek

Elkülönített mappaszerkezet a meglévő projekthez igazodva:
- `Assets/Scenes/Games/AlienInvasion3D/AlienInvasion3D.unity`
- `Assets/Scripts/Games/AlienInvasion3D/` (namespace `WallGames.Games.AlienInvasion3D`)
- `Assets/Art/AlienInvasion3D/`, `Assets/Audio/AlienInvasion3D/` (vagy egyértelműen elkülönített meglévő karakter/art könyvtárak). Minden .meta fájl maradjon az asset mellett. Javasolt almappák: Models, Materials, Textures, Animations, Prefabs, VFX, UI; átadáskor tényleges útvonalak.

Kicsi, jól szétválasztott feladatkörök, túlzott infrastruktúra nélkül:
- `AlienInvasion3DGame`: Setup/Playing/Paused/Results, idő, minimális spawn és hit belépés; Inspector referenciák kamerára, bridge-re, actor prefabokra, útvonalakra, UI/effektekre.
- `AlienActor` / adat: szerep, álca/leplezés, tulajdonos, HP, mozgás, érvényes találat; vizuális Animator paraméterek, colliderek és hit/capture esemény.
- `AlienRoundSettings`: szerializálható mód/idő/nehézség/méret/effektek és szabályértékek (ScriptableObject vagy serialized fields). A hangolható konstansokat ne rejtsük animációba vagy óriási kódba.
- `AlienInvasion3DUI`: kontrollok, névsor/pontok/eredmény. Ténylegesen szerkesztett, scene/prefab UI Inspector referenciákkal, ne átláthatatlan futásidejű generátor.
- `AlienEffects`: rövid hang/VFX kérések; prefabok reveal/hit/mischief/teleport eseményekhez.
- `AlienTeamAdapter`: szükség esetén kicsi adapter; a fejlesztő a grafikát és scene-t érintetlenül hagyva cserélheti a mentési logikát.

Inspectorban szerkeszthető prefabok, szerializált hivatkozások, egyszerű események. Engedély nélkül ne telepíts fizetős külső csomagot, ne válts Unity/URP verziót, ne módosíts más játékot a szükséges launcher/build scene/display kiegészítésen túl. Ha kell scene-generáló helper, legyen explicit és ismételhető; a mentett scene editor-only kód nélkül fusson. Már az első körben korlátozott actorszám és újrahasználható effektek; pooling finomítása később. Tervezési cél 60 FPS szerény integrált GPU-s laptopon 1080p-ben (nem mért eredmény); mértékletes poligonszám/textúrák, kevés valós idejű fény, ne legyen képkockánként Instantiate/Destroy vagy LINQ/GC a mozgásciklusban.

## 8. Elfogadás és átadás ellenőrzőlista

**Minimum a Unity AI-tól:** mentett scene és csempe, helyes scene-regisztráció és fullscreen besorolás, új fordítási hiba nélkül; egy teljes 60–120 mp-es menet működik Play Mode-ban LiDAR nélkül. Láthatóan különböző sétáló 3D emberek, hihető előjelzés/átalakulás, mozgó idegenek, boss HP/találatok/elfogás, civil büntetés sérülés nélkül, egy huncutság időkorlátja, működő VFX/SFX, setup értékek, HUD/eredmény és pause/back. Egér találat és UI gomb próba; a bridge scene-es feliratkozása legyen bekötve. Ha EasyWall nincs csatlakoztatva, a valós Named Pipe/hardver próba legyen **nem ellenőrzött**, ne sikeresnek állítsuk. A hiányzó artot, helykitöltőket vagy nem működő UI bekötéseket őszintén sorold fel.

**Külső fejlesztő következő lépései (ne erre fogyjon a Unity AI kredit):** kész scene/prefab/asset áttekintése, inputtranszformáció és másodlagos natív kijelző/4:3 valós EasyWall-próba, pontozási igazságosság/debounce/determinisztikus sorrend, settings JSON + aktív csapat integráció, teljes tesztelés/profilozás, pool/GC optimalizálás, lokalizáció EN/HU, opcionális egyenlő körös verseny, további idegenakciók és pályák, eredmény/telepítés ellenőrzése. Az assetútvonalak, események és Inspector kapcsolatok maradjanak stabilak, hogy a kód cserélhető legyen a grafika újragenerálása nélkül.

Szöveges átadás: új/módosult assetútvonalak és .meta fájlok, scene root hierarchy, prefab/Animator paraméterek és colliderek, UI eseménybekötések, hangklipek, mely módok/opciók működnek, tényleges Play Mode alappróba eredménye, hiányzó elemek és fogyasztott kredit (ha látható). Mentsd a projektet; **ne buildelj és ne indíts GitHub Actions-t**. A külső C# fejlesztő végzi a későbbi repóintegrációt és ellenőrzést.

## 9. A terv alapja
Az eredeti 2026. december 19-i beszélgetés: álcázott idegenek emberek között, időnkénti átalakulás, labdával jól eltalálható falméretű célpontok, nagyobb idegen több találattal, idegenekért pluszpont, civilek és idegenek okozta kár esetén mínuszpont, színes 3D játék a BalloonPop3D mellett. A konkrét pontértékek, vidámparknév, három mód, előjelzési idők és kreditmegosztás itt javasolt kezdeti beállítások, nem korábban véglegesített vagy függetlenül ellenőrzött értékek.
