# EasyWall – grafikai csomag v2 – telepítés

A ZIP tartalma a Git-repo gyökeréből nézve készült. Másold az `EasyWall` mappát a `WallGameProvider` repó gyökerébe, és engedélyezd az egyesítést. A fájlok a `EasyWall/MiniGames/<játék>/Assets` alá kerülnek.

PowerShell, a repo gyökerében:

```powershell
Expand-Archive .\EasyWall_GameAssets_Install.zip -DestinationPath . -Force
git add EasyWall/MiniGames
git commit -m "assets: install EasyWall sprite pack v2"
git push origin main
dotnet build .\EasyWall\EasyWall.csproj
```

A játékok HTML-kódját a GitHub `main` branchén frissítettük. Az image assetek bináris fájlok, ezért a GitHub szöveges connectorával nem kerültek fel automatikusan; a fenti telepítés szükséges. A fájlok egyedi RGBA PNG és WebP képek, illetve 8-képkockás WebP animációs sorozatok. A képkockák forgatás/finom alakváltoztatás alapú mozgások, nem külön rajzolt pózok. Az eredeti atlaszból automatikusan leválasztott átlátszóság egyes széleknél még kézi utómunkát igényelhet.
