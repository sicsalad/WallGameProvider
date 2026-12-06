# Fantasy snail V3 — Blender-first visual review

Run from the repository root:

```powershell
git pull origin main
powershell -ExecutionPolicy Bypass -File .\WallGames\Tools\GenerateSnail.ps1
```

The Blender generator is `WallGames/Tools/generate_snail_v3.py`. It searches under `D:\Blender 5.3` and creates:

- `WallGames/Tools/FantasySnailPreview.png` — first inspect this picture.
- `WallGames/Assets/Characters/FantasySnail/Models/FantasySnail.blend` — editable Blender scene.
- `WallGames/Assets/Characters/FantasySnail/Models/FantasySnail.fbx` — exported Unity model.

**Do not run the Unity setup menu until the Blender preview has been reviewed and accepted.**

After approval, in Unity open `SampleScene` and choose **WallGames > Fantasy Snail > Setup Imported Blender Model**, then save the scene. The importer creates the persistent `FantasySnailBlender.prefab`. Commit the prefab, scene, FBX and all .meta files to Git; future Unity runs do not regenerate geometry.

This is a new procedural modeling approach, not a manually sculpted character. Preview and mesh still require visual testing and possible refinements. The old Unity-only generator is retained for comparison.
