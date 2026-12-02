# EasyWall – Windows 11 / kétmonitoros ellenőrzés

Az itt szereplő ellenőrzések **még nem futottak le**. A kód commitolása nem bizonyítja a hardveres működést.

## 1. Fordítás és automatizált geometria

A repository gyökeréből:

```powershell
git pull origin main
dotnet build .\EasyWall\EasyWall.csproj -c Release
dotnet run --project .\EasyWall.GeometryTests\EasyWall.GeometryTests.csproj -c Release
```

Alternatíva: GitHub Actions → **EasyWall Windows build and geometry validation** → Run workflow (manuális).

## 2. Kijelzőprofilok

1. Windows Kijelzőbeállítások: **Kiterjesztés** (ne duplikálás).
2. EasyWall → Game Host → Frissítés. Ellenőrizd a fizikai felbontást, DPI-t, forgatást, elsődleges státuszt.
3. Nevezd át a második kijelző profilját; mentsd, indítsd újra az EasyWallt, ellenőrizd a név megmaradását.
4. Állítsd át a Windows kijelzők sorrendjét (balra helyezés → negatív X). Ellenőrizd a fizikai koordinátákat.
5. Húzd ki és dugd vissza a második kijelzőt; a profil ne vesszen el. Azonos típusú két monitor esetén a hardverazonosítás nem garantált.

## 3. Webes játék

1. Válassz aktív második kijelzőt.
2. Játék 1280×720, vetítés például 1024×768, eltolás 0/0.
3. Jelöld be **Célkijelzőn megjelenítés**, majd Web URL → Betöltés.
4. A játék **egyetlen** példánya fusson a második kijelzőn. Az EasyWall WPF előnézet ugyanerről készül.
5. Próbáld ki Fit, Fill, Stretch módokat a **Vetítés alkalmazása** gombbal.
6. Kattints a WPF előnézet közepére és széleire. Fit esetén a fekete sávok nem továbbítanak kattintást.
7. Módosítsd a vetítési X/Y eltolást, próbáld az ablakot másik kijelzőre helyezni.
8. Vetítés közben válaszd le a célkijelzőt: a vetítésnek biztonságosan le kell állnia.

## 4. Unity/Windows EXE

1. Válassz egy ablakos módban futtatható EXE-t (Unity esetén Unity jelölő).
2. Ellenőrizd az elhelyezést, a WPF-előnézetet és az előnézetből a kattintást.
3. A **Vetítés alkalmazása** gombbal változtasd a méretet és eltolást.
4. EXE bezárása: a játékablak bezárási kérést kap; nem szabad erőszakkal leállítani.
5. **Korlát:** idegen játék saját ablakkezelése, teljes képernyős DirectX módja és belső tartalomskálázása felülírhatja az EasyWall beállításait.

## 5. DPI és LiDAR

1. Teszteld 100%, majd 125% vagy 150% Windows skálázással, különösen két eltérő DPI-jű kijelzőn.
2. Indítsd újra a programot skálázásváltás után.
3. Indíts LiDAR-kalibrációt: az öt pont a vetítési téglalapban jelenjen meg.
4. Kapcsold be a LiDAR-játék-kattintást, ellenőrizd a célpontokat; az elengedés utáni 450 ms késleltetés még fejlesztendő.

## Ismert, nem lezárt korlátok

- Az EXE előnézet egyszerű, takarásérzékeny GDI-másolat; a webes előnézet PNG-képkockás.
- A natív, harmadik féltől származó EXE tartalma nem kényszeríthető minden esetben Fit/Fill/Stretch módra.
- A PnP-azonosító nem helyettesíti minden monitor esetén az egyedi EDID sorozatszámot.
- A projektor tényleges FPS-e a játék és a GPU képességeitől függ.
