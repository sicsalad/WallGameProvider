# EasyWall és WallGames – telepítés, használat

## Telepítő készítése a fejlesztő gépen

1. A repó `main` ágán legyenek a legújabb források.
2. Unityban készíts Windows x64 Player buildet a `WallGames\Release` könyvtárba (`WallGames.exe`, `WallGames_Data`, `UnityPlayer.dll` és az összes többi fájl). A teljes képernyős, natív kijelzőkezelés, a javított Named Pipe, a Tesztképernyő és a közös csapatmappa miatt a korábbi buildet frissíteni kell.
3. A fejlesztő gépen .NET 10 SDK és internet szükséges az első csomagoláskor; a Microsoft futtatókörnyezetek helyi cache-ből újra felhasználhatók. A `Install\CP210x_Universal_Windows_Driver.zip` fájl legyen a repóban.
4. A repó gyökeréből futtasd: `powershell -NoProfile -File .\install.ps1`. A kész egyfájlos telepítő: `Install\EasyWall.exe`. A célgépen nincs szükség .NET SDK-ra vagy Unity Editorra.
5. A script a `%LOCALAPPDATA%\EasyWall` mappából veszi át a csapatokat, kalibrációkat, LiDAR-konfigurációkat, display beállításokat és a mentett webcímeket. Másik adatmappa esetén: `.\install.ps1 -SettingsSource "C:\EasyGames\Data"`. A csomag személyes adatokat és URL-eket is tartalmazhat; kezeld bizalmasan.

## Telepítés a célgépen

- Futtasd a telepítő EXE-t, válaszd a telepítési mappát (alapértelmezés: `C:\EasyGames`).
- Zárd be a futó EasyWall/WallGames programokat frissítés előtt. A meglévő Data fájlok nem íródnak felül.
- A telepítő felajánlja a Microsoft Visual C++ és WebView2 offline futtatókörnyezet telepítését. Ha később szükséges, a Prerequisites mappából futtasd őket.
- A Drivers mappában az `Install-USB-Driver.cmd` fájlon jobb kattintás → Futtatás rendszergazdaként. A CP210x driver manuálisan az Eszközkezelőben is telepíthető a kibontott almappából. Csatlakoztasd az USB-adaptert és ellenőrizd a COM port megjelenését.
- Az EasyWall asztali ikonnal indítható. A főképernyő `?` gombja részletes magyar súgó. Kijelző és LiDAR kiválasztása, kalibráció, Tesztképernyő, majd WallGames indítása. A Unity Kijelző gombjával válthatsz monitort, a kijelző és a tényleges játékfelbontás látható; a futó játék mindig keret nélküli, natív teljes képernyőn jelenik meg. A Unity Tesztképernyő 30 másodpercig X-szel jelzi a találatokat.
- A telepített csapatok és settings a `Data` mappában vannak. Másik helyszínen ellenőrizd a kalibrációt. A videórögzítéshez szükséges FFmpeg opcionális; ha saját, terjeszthető ffmpeg.exe fájlt helyezel az Install mappába, azt is csomagolja a script.

A telepítő és a telepített EasyWall.exe azonos nevű, de különböző program. A telepítőt ne másold a célmappába EasyWall.exe néven.
