# Blender snail generation

From the repository root, run in PowerShell:

```powershell
git pull origin main
powershell -ExecutionPolicy Bypass -File .\WallGames\Tools\GenerateSnail.ps1
```

The script searches recursively for `blender.exe` under `D:\Blender 5.3` and exports the FBX to `WallGames/Assets/Characters/FantasySnail/Models/FantasySnail.fbx`.

In Unity open `Assets/Scenes/SampleScene.unity`, choose **WallGames > Fantasy Snail > Setup Imported Blender Model**, save with **Ctrl+S**, then press Play.

The FBX and `FantasySnailBlender.prefab` should be committed to Git together with the scene and their generated `.meta` files.

The previous Unity-generated snail menu is retained for comparison; use **Setup Imported Blender Model** for this pipeline.

This is a first Blender-generated stylized mesh iteration, not a verified final production sculpt. The pipeline has not been run or visually checked in the user's Blender/Unity installations. Report errors with the Blender console output or Unity Console.
