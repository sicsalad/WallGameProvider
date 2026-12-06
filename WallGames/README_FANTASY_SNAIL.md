# Fantasy Snail — Unity 6.3

1. Open the `WallGames` Unity project.
2. Open `Assets/Scenes/SampleScene.unity`.
3. Use **WallGames > Fantasy Snail > Generate Prefab and Place in Scene**.
4. Save the scene with **Ctrl+S** and press **Play**.
5. Commit generated `Assets/Characters/FantasySnail/` assets, their `.meta` files, and the saved scene.

The Editor menu generates persistent Mesh assets, Materials, and `FantasySnail.prefab`. Runtime uses only `FantasySnail.cs` to animate the saved prefab. Regenerating replaces generated mesh/material/prefab assets; don't hand-edit those without making backups.

This is a procedural stylized character prototype, not a manually sculpted production character. Inspect the result in Unity and refine geometry/materials as needed. The external EasyWall/LiDAR input protocol is not connected yet.
