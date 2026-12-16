# Balloon Pop – Functional Specification and Unity 3D Game Design

**Project:** WallGames / BalloonPop  
**Goal:** preserve **all user-facing functionality** of the original `EasyWall/MiniGames/BalloonPop/index.html` game while rebuilding it as a beautiful, performant, genuinely three-dimensional Unity game.  
**Reference:** the original web game's source code, **not** the incomplete Unity BalloonPop prototype.  
**Principle:** preserve the gameplay rules and user experience; **do not** copy the browser Canvas/DOM implementation.

## 1. Gameplay Experience and Visual Direction

The game takes place in a friendly, colorful, storybook-style **3D garden**. The environment includes attractive grass, flowerbeds, bushes, trees, a fence, distant hills, and a pleasant sky. Add real depth, natural lighting, subtle shadows, gradients, gentle wind movement, and restrained atmospheric effects. Keep the scene cheerful, clean, and easy to read on a projector, rather than overcrowded.

Balloons must be **real 3D objects** with varied sizes and slightly different shapes, rounded glossy surfaces, appropriate materials, and believable lighting. They continuously **rise upward**, slowly **rotate in three dimensions**, sway, bob, drift sideways, and **flutter in the breeze**. Buoyancy must clearly dominate: the wind should not reverse their upward movement. Balloons may carry or display cute characters, decorations, or little animals; those attachments should move and sway with the balloons. Knots and strings should respond believably to motion. Rotation must **never make the player's assigned balloon color unrecognizable**.

The background may preserve the web game's atmosphere with drifting clouds, birds, an eagle, a dragon, and optionally a hot-air balloon or kite. These should be layered 3D background elements that **do not interfere with targeting balloons**. Use a stable, projector-friendly camera with balloons rising at different depths while ensuring **every hittable balloon remains reachable on the projected screen**.

**Implementation direction:** Unity MeshRenderer/SkinnedMeshRenderer, Animator, Shader Graph/materials, Particle System or VFX Graph, GPU instancing and object pooling where appropriate. The playfield must not consist of Unity UI Images; reserve Canvas for the HUD and menus.

## 2. Entry Point, Main Menu, and Teams

Selecting Balloon Pop from the WallGames main menu opens the game's **own setup screen**. The UI should match WallGames' attractive neon design; a live preview of the 3D garden may appear behind it. Controls must be readable and usable with a mouse, touch, and EasyWall wall input.

### 2.1 Team and Player Data Source

- The game must **primarily use the active team selected in the central WallGames application**.
- A team has a name; display it in the setup menu and results.
- Team members come from the **central WallGames team manager**. Do **not** maintain a separate, contradictory roster inside Balloon Pop.
- Display every team member and allow each to be marked as **participating or not participating in this round**. Show total team size and active participant count separately.
- The web game supports **up to 100 players**. The Unity version must support that many as well, using a searchable/scrollable list, **not merely the first five players**.
- In the web version, centrally managed player names and colors are locked while participation remains selectable. Preserve this distinction: permanent changes to names, colors, and team membership belong in the central team editor.
- **When no central team is selected**, provide a standalone local-play mode with an optional team name, add/remove player controls, editable names and colors, and two default players. This preserves the web game's standalone workflow.
- Persist game preferences and the selected participants for each team and restore them when the game is opened again.

### 2.2 Player Colors and Participation

- Each active competitive player has **one unique balloon color**. That color identifies the player in the game, HUD, and results.
- The web game uses a **100-entry palette**. Its first 12 named colors are **Red, Blue, Green, Yellow, Purple, Orange, Cyan, Pink, Burgundy, Light Blue, Lime, and Gold**; further entries are labeled `Color 13`, etc.
- In competitive mode, active players **must not share a color**. Before starting, show a clear validation message if there are no active players or if colors are duplicated.
- Unity 3D materials must represent the assigned color faithfully; colors beyond the first 12 must not silently collapse to one base color.
- Cooperative play may use assorted colors; points are shared.

## 3. Setup Menu – Complete Original Functionality

| Setting | Allowed values | Meaning |
|---|---|---|
| Game mode | **Competitive** / **Cooperative** | Competitive: fewest points wins. Cooperative: shared score. |
| Duration | **1, 2, 5, or 10 minutes** | Length of one round. |
| Balloon size | **50–500%**, steps of 5%; default **120%** | Overall balloon size multiplier; consistent 3D scaling. |
| Balloon shape | **65–115%**, steps of 5%; default **90%** | Balloon elongation/proportions; modify the 3D mesh, not a 2D image. |
| Burst size | **25–140%**, steps of 5%; default **65%** | Size/intensity of the pop particle effect. **Do not silently change the bomb's blast radius.** |
| Click test mode | Off / On; **On** by default in the web game | Show an **X exactly at each click/touch location for 1.7 seconds**, regardless of whether a balloon was hit. |
| Team name | Optional | Show the active team name when centrally managed. |
| Player roster | Up to 100 | Name, participation, unique color, total/active counts. |

Slider percentages must **update immediately** as the user drags them. Preferably reflect balloon size, shape, and effect changes in the 3D preview as well. Group settings clearly, support scrolling, and prevent UI elements from extending beyond the screen.

## 4. Gameplay and Balloon Spawning – Exact Original Rules

### 4.1 Spawning Balloons

- The original base spawn rate is **2.4 balloons per second**.
- In competitive mode with `N > 1` active players, use:  
  `spawnRate = ceil(durationSeconds * 2.4 / N) * N / durationSeconds`.  
  This makes the total number of color cycles an integer, ensuring **the same number of balloons is spawned for every participating player's color** during a full round.
- In competitive mode, balloon ownership cycles deterministically: `players[spawnIndex % N].color`. Colors are **not assigned randomly**.
- In cooperative mode and single-player mode, balloon colors are randomly selected from the original **12 base colors**.
- The original code uses a deterministic pseudorandom seed, `0x5EED1234`, at the beginning of each round. Preserve a **reproducible, testable** spawn sequence in Unity. Use separate random streams where visual randomness might otherwise compromise fair gameplay distribution.
- Balloons spawn **just below the visible playfield**, rise into view, and leave **through the top**. In the original 1280×800 logical space, the initial X range is `85..1195` and initial Y is `H+70`; convert these to camera/world coordinates in Unity.
- Original rise speed is **65–90 logical units/second** for regular balloons and **110–135** for fast balloons. In Unity, preserve the perceived **on-screen** rise speed, compensating for 3D depth where necessary.
- **35%** of balloons are small and **38%** are fast. Both traits may occur on the same balloon.
- Original radii: normal **43–60**, small **25–36**, bomb **42**, multiplied by the size setting.
- Balloons sway sideways; the web game uses about **±9 logical units** of horizontal oscillation. The Unity wind and natural sway can look more expressive but **must not make targeting erratic or unfair**.
- Each balloon has its own initial phase and rotation. In Unity, use slow actual 3D rotation, bobbing, and string/decorative movement.

### 4.2 Bomb Balloons

- **The first seven spawned balloons cannot be bombs**. After that, each balloon has a **7.5% chance** of being a bomb.
- Bombs must have a distinctive 3D model/material and clear marking (such as ✹); they must not be confused with player-colored balloons.
- When hit, a bomb **pops** and pops all nearby **non-bomb** balloons.
- The original blast radius is **240 logical units** measured between balloon centers. Preserve an equivalent **screen-space/gameplay** radius in Unity; 3D depth must not make the blast effect arbitrarily unfair.
- The bomb **does not score points by itself**. Every ordinary balloon popped by the blast receives its normal point value and is credited to its color owner.
- Bombs **do not chain-react through other bombs**; the original game excludes nearby bombs from the affected set.
- Use attractive effects: colored particles, balloon fragments, a quick flash, a short sound, and optionally a subtle camera response. Effects must not block further hits.

### 4.3 Balloon and Character Variants

The web game contains eight base-colored balloon sprites, several animal characters (**cat, dog, bunny, panda, chick, lion, unicorn**), and a special bomb. Approximately **42%** of balloons are assigned a mascot. In the original implementation, mascot selection uses a three-value random variable and an additional phase-dependent mapping, so the listed characters are not necessarily displayed with equal frequency.

**3D enhancement:** make characters recognizable separate 3D models or 3D decorations attached to their balloons. They may have simple animations and should gently rotate and sway with the wind. Characters are **not separate scoring targets**: a hit on an attached character counts as a hit on its balloon.

## 5. Input and Hit Detection

Balloon Pop is primarily a **projected interactive-wall game**. Mouse, touch, and EasyWall LiDAR-originated `hit` events must enter the **same hit-processing system**.

- The displayed click position and the actual hit location must **match pixel-accurately**. No spatial offset or perceptible input delay is acceptable.
- Use Unity `Camera.ScreenPointToRay` with suitable 3D colliders/raycasting. Hits must match the **visible balloon mesh**, not an oversized invisible UI rectangle.
- Use a single consistent coordinate conversion for the camera, Canvas Scaler, display resolution, projector, and letterbox/pillarbox regions. LiDAR normalized `0..1` coordinates must pass through the same display transformation as mouse input.
- One hit can target **only the nearest visible balloon**; a bomb then separately processes nearby balloons.
- Balloons are continuously moving; test their position **at the time of input**, not at a stale UI position from several frames earlier.
- In test mode, display a yellow **X exactly where the input occurred**, fading out after **1.7 seconds**. The marker must never intercept input.
- Wall-originated input must work in menus as well as gameplay; a hit on a menu button must not pop a balloon.
- **Space** pauses/resumes during gameplay. When paused, the clock, spawning, and movement all stop, with a clear pause indication.
- **Escape** exits gameplay to the **WallGames main menu**, not to a browser page. Interrupted-round result handling must be explicit; by default, an abandoned round **does not count as a completed result**.
- Also provide a clearly visible **Pause/Resume** button in the in-game HUD.

## 6. Scoring and Game Modes

### 6.1 Point Values

For every popped ordinary balloon, the original game calculates:

`points = (small ? 3 : 1) + (fast ? 2 : 0)`

| Balloon type | Points |
|---|---:|
| Normal size, not fast | **1** |
| Fast, normal size | **3** |
| Small, not fast | **3** |
| Small and fast | **5** |
| Bomb itself | **0** |

Also track the **number of popped ordinary balloons** (`hits`) separately from the point total.

### 6.2 Competitive – Fewest Points Wins

- **All active players play simultaneously** against the same wall.
- Each player's balloons appear in their assigned color.
- When a balloon pops, **the owner of that balloon's color receives the points**, regardless of **who threw or touched the wall**.
- This is fundamental: a single LiDAR wall hit cannot identify which person made it. **Do not credit the person who clicked**.
- Balloons popped by bombs are credited to their respective color owners in exactly the same way.
- **The player with the fewest points wins**. Neither the HUD nor the results may incorrectly claim that the most hits wins.
- Equal point totals are ties and must be indicated in the ranking and podium.

### 6.3 Cooperative Mode

- Participants pop assorted colored balloons toward a **shared objective**.
- Points and hits accumulate into a **team-wide total**, not a particular player's personal score.
- Results show the shared team achievement.

### 6.4 Single-Player Mode

- With one active player, the web game treats results differently: show their accumulated score, without applying the multiplayer "fewest points wins" comparison.
- The Unity game should display a clear **single-player score summary**.

## 7. HUD and Pause State

Display a readable HUD above the 3D environment with:

- Team name, when available.
- In competitive mode, **every active player's name, assigned color, and live score**, with a compact/scrollable layout for large teams.
- In cooperative/single-player mode, **shared points and number of popped balloons**.
- Remaining time in **minutes:seconds**.
- A **Pause/Resume** button and obvious paused-state indicator.
- Optional subtle score popups and hit feedback that do not obscure subsequent targets.

## 8. Round End, Results, and Podium

When the selected duration expires, the round ends automatically. Stop the timer, spawning, and hit processing, then display an attractive results screen.

- **Competitive:** rank players by **ascending points**. Fewest points ranks first.
- **Cooperative:** show a shared team result.
- **Single player:** show personal points and hit count.
- **Podium:** 1st place **gold**, 2nd **silver**, 3rd **bronze**. For two players, use a 2–1 arrangement; for three, 2–1–3. Display all additional players in the ranking.
- Show **name, player color, points, and placement** on the podium. Include a scrollable list of other participants.
- If scores are tied, **explicitly announce the tie**. Placement handling must be consistent. The original web code sequentially numbers tied players, but the 3D version should preferably show **shared placements** (an intentional UX improvement).
- The podium may be a **3D garden stage**, with celebratory lights, confetti, and a short, tasteful animation.
- **New Game** returns to the setup menu, preserving settings and selected participants.
- **Main Menu** returns to the WallGames main menu.
- Completed results should be passed to the central WallGames results system: game name, team name, player names, points, and placements. The web version sends a `game-result` message to its EasyWall host; Unity must replace this with a **native shared results interface**. If that interface does not yet exist, it is an integration task to implement.

## 9. Unity-Specific Architecture

Recommended responsibilities:

1. **BalloonPopSettings / TeamAdapter** – central WallGames team data, participants, colors, settings, persistence.
2. **BalloonPopGameController** – state machine: Menu → Playing ↔ Paused → Results; Escape → MainMenu.
3. **BalloonSpawnSystem** – deterministic colors, speeds, sizes, bombs, cadence, fair color distribution.
4. **Balloon3D / BalloonMotion** – meshes, materials, wind, buoyancy, 3D rotation, strings, mascots, animation.
5. **BalloonInputRouter** – mouse/touch/normalized LiDAR input, accurate camera raycasts, low-latency hits.
6. **BalloonScoring** – exact original scoring, bomb effects, color ownership, ranking.
7. **BalloonEffects** – pooled bursts, particles, sounds, feedback.
8. **GardenEnvironment** – attractive optimized 3D garden, animated scenery, lighting, camera.
9. **BalloonMenuUI / BalloonHudUI / BalloonResultsUI** – three independently editable, responsive Unity interfaces.
10. **WallGamesResultAdapter** – native results handoff to the central application.

The existing 2D Canvas prototype **is not the target architecture**. Use 3D objects for gameplay and editable Unity UI for menus/HUD. Do not instantiate new GameObjects or UI particles every frame; use object pooling. Update HUD labels only when values change. Consider URP, LOD, instancing, appropriate collider layers, and profiling.

## 10. Quality, Performance, and Automated Tests

**Required behavior:** a click must hit **exactly where the user aims**, with immediate feedback. Animation must be smooth, without balloon or burst-related stutters.

Automated test coverage should include:

- Loading a complete central team roster; handling **1, 2, 5, 12, and 100** active players.
- Toggling participants, enforcing unique colors, and rejecting a start with duplicate colors.
- Immediate settings feedback and restoration of saved preferences.
- Spawn cadence and **equal balloon counts per competitive player**.
- Approximately **35% small**, **38% fast**, and **7.5% bombs** in long deterministic samples; no bombs among the first seven balloons.
- Correct **1/3/3/5** scoring, bomb-neighbor scoring, and zero points for the bomb itself.
- Mouse, touch, and LiDAR input at the **same screen point selecting the same 3D target**.
- Multiple resolutions/aspect ratios; projector and secondary display.
- Pausing freezes time and balloons; Space resumes; Escape returns to the main menu.
- Correct final ranking, podium, ties, and results persistence.
- Stress tests with many simultaneous balloons, bombs, and particles over long rounds; measure CPU, GPU, memory, and GC allocations using the Unity Profiler.
- Actual Unity Play Mode, camera, Input System, and 3D raycast verification. **Successful C# compilation alone is not sufficient.**

## 11. Acceptance Criteria

The game is complete only when:

1. Every **user-facing feature** documented here from the original web game is available.
2. Players and colors are consistent with central WallGames team management.
3. Balloons rise in a **real 3D garden**, rotating and swaying naturally in the wind.
4. Mascots, strings, bombs, pops, and the results presentation are attractive and visually coherent.
5. Hit detection is **fast and accurate** for mouse and EasyWall input alike.
6. Space, Escape, pause, timer, and navigation work reliably.
7. Scoring, fair color spawning, bombs, and podium match the original gameplay rules.
8. Unity Edit/Play Mode tests and real projected-wall verification pass.

---

### Sources and Intentional Changes

- **Functional baseline:** `EasyWall/MiniGames/BalloonPop/index.html` in the WallGameProvider repository.
- **New requirements:** genuine 3D garden, 3D balloons and mascots, natural wind and sway, 3D effects, native Unity raycasting, Space to pause/resume, Escape to the WallGames main menu, and modern UI.
- **Important nuance:** the original web source contains a `turn` variable and a button labeled “Next Player,” but its actual start/result flow plays **one shared, simultaneous round**, not separate sequential turns for each player. The Unity implementation must preserve **simultaneous multiplayer gameplay**.
