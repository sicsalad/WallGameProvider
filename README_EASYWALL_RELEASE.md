# EasyWall – kézi GitHub Release

A külön kiadási workflow kizárólag kifejezett kérésre fut. Az aktuális, GitHubra feltöltött `main` ágat fordítja Windows x64 környezetben, .NET 10 SDK-val. Nem építi a Unity WallGames projektet, a telepítőt vagy a tesztprojekteket. Az EasyWall saját beépített minijátékai a WPF alkalmazás részei, ezért megmaradnak.

## Állandó letöltés

- [EasyWall release](https://github.com/sicsalad/WallGameProvider/releases/tag/easywall-latest)
- [EasyWall-win-x64.zip](https://github.com/sicsalad/WallGameProvider/releases/download/easywall-latest/EasyWall-win-x64.zip)
- [GitHub Actions – EasyWall Release](https://github.com/sicsalad/WallGameProvider/actions/workflows/easywall-release.yml)

A csomag teljes, önálló .NET 10 Windows x64 publish kimenet. Bontsd ki egy üres mappába, majd indítsd az EasyWall.exe-t. A LiDAR USB/COM illesztőprogram és a WebView2 Runtime szükség esetén külön telepítendő. Nincs Unity-játék vagy installer a csomagban.

## Release indítása

- GitHub Actions → **EasyWall Release (manual request)** → Run workflow → main.
- Ha ChatGPT/Codex kap kifejezett release-kérést: módosítsa a `.github/easywall-release-request.txt` fájlt a main ágon egy új, egyedi kérésazonosítóval (pl. dátum és idő). Ez szándékosan indítja a workflow-t, akkor is, ha a kliens nem támogatja a workflow_dispatch API-t. A normál fejlesztési commitok nem indítják ezt a kiadási folyamatot.
- A build sikerességét és a release asset meglétét ellenőrizni kell a késznek jelentés előtt.

A `easywall-latest` tag és a `EasyWall-win-x64.zip` fájlnév állandó. A sikeresen elkészült kiadás a célzott release-en frissül, a kiadás címe és a ZIP-ben lévő BUILD-INFO.txt a buildszámot és a forrás commitot tartalmazza. A build hibája esetén az előző csomaghoz nem nyúlunk. Más release-eket nem törlünk és nem módosítunk.
