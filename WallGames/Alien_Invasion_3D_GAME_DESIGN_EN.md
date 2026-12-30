# Alien Invasion 3D — Aliens Among Us
**WallGames / Unity 6.3 / URP · Design v1 · playable vertical slice, then production**

## 0. COPY THIS PROMPT INTO UNITY AI FIRST

> Work inside the existing **WallGames** Unity project, not a new project. Read the rest of `Alien_Invasion_3D_GAME_DESIGN_EN.md` before editing. Create an actual, playable, visually polished **Alien Invasion 3D** game. Use approximately **600 Unity AI credits as the total planning ceiling**, not a target to exhaust. If you cannot see credit usage, do not claim you know it: work in the priority order below, reuse assets, and stop after the minimum playable slice if the remaining budget is uncertain.
>
> **Your main job is Unity-native art and presentation.** Spend most of the effort on ONE attractive, original, colorful 3D amusement-park plaza, a stable projector-friendly camera, lit materials, reusable rigged/animated human and alien prefabs, readable disguise/reveal transformations, a large 3–5-hit alien, animated alien mischief, particle effects and original short sound effects. Make these real, editable scene/prefab/Animator/particle/audio assets saved in the project; do not substitute UI sprites, simple placeholder capsules, or a code-only mockup. Prefer a small number of good reusable assets over many mediocre variants. Use existing compatible licensed assets when available; create original assets otherwise. Avoid copyrighted characters, music and unlicensed downloads.
>
> Create a separate scene `Assets/Scenes/Games/AlienInvasion3D/AlienInvasion3D.unity` with Setup → Playing ↔ Paused → Results panels. Add a game tile to the existing game selection and register the scene in the build scene list. Setup, HUD and results should follow the **existing BalloonPop3D** visual and interaction pattern, with team selection, active player list, mode, time, difficulty, target size, click-test toggle, Start, Back, Pause and Results. Full-screen native resolution on the selected display using the existing `WallDisplayController`; do not change desktop resolution. Provide an original tile image, large projection-friendly controls and a celebratory results presentation.
>
> Make a complete short playable round: people stroll through the plaza; some are aliens in disguise; a visible warning precedes a reveal; revealed aliens can be hit and vanish in a playful capture/teleport VFX, civilians give a penalty without injury; a large alien visibly loses health with each hit; at least one alien mischief action has a telegraphed deadline and penalty if not stopped. Provide single-player, simultaneous cooperative and simultaneous color-assigned competitive modes (see rules below). Use a simple timer, spawn/movement, scoring and results loop. Set up colliders, render layers, waypoints, animation transitions and audio clips in the Inspector.
>
> Integrate the **existing** `WallHitBridge.GameplayHit` event (already screen pixels), mouse/touch via the current Input System and one camera raycast handler. Reuse its UI routing, persistent Named Pipe, existing team storage/palette and results system; do not write a second server or rewrite shared components. Register the new scene in the existing display controller's game list. Ensure HUD decoration and markers do not intercept hits, and menus do. Escape returns to MainMenu, Space pauses, F1/F2/F3 match BalloonPop3D. No hardcoded 1920×1080 coordinate conversion.
>
> Keep gameplay scripts small, separated, inspector-configurable and replaceable. The external C# developer will refine fairness, balancing, pooling, persistence, localization, extra modes/levels, automated tests and advanced integration later. Do not spend AI credits on a generic framework, new team editor, calibration, a new input protocol, a full build, many levels, extensive test generation, or broad refactoring. Do not alter BalloonPop gameplay. End with a short Unity Play Mode smoke check (one round, one reveal, civilian penalty, multi-hit boss, pause/back and menu routing) and save all changed scene/prefab assets and .meta files. Report the asset paths, remaining placeholders or missing bindings, what actually works, and what remains; do not describe untested behavior as verified.

**Suggested relative allocation (planning guide, not Unity's actual prices):** 32% environment/camera/materials (~192 credits), 30% characters/rig/animation (~180), 18% VFX/SFX (~108), 12% scene/UI assembly (~72), 8% minimal wiring/smoke check (~48). If generation is more expensive, reduce variants and decoration before reducing the end-to-end loop. Do not repeatedly regenerate already usable assets. No request for external build/CI or git push from Unity AI.

## 1. Game vision

An original, cheerful sci-fi adventure for an interactive projected wall: a busy 3D amusement park is infiltrated by shape-shifting aliens. Players throw soft balls at the wall or touch it to capture revealed aliens and protect the visitors. Comic, family-friendly action, not horror, realistic weapons or violence. Humans are never injured or killed on screen; a mistaken hit creates a funny startled reaction. Aliens who are caught teleport away in colorful light. The silhouettes should read instantly from several metres away.

One complete location first: **Starlight Funfair**. Later locations may be a small town square, spaceport, enchanted forest and night-time fair; do not build these in the initial pass. All artwork is original or authorized existing project material.

## 2. First vertical slice: Unity AI priorities

| Priority | Deliverable | Minimum usable scope |
|---|---|---|
| P0 | Real 3D stage | One polished plaza, booths, ferris wheel/carousel silhouette, paths, vegetation, distant sky and animated scenery; lighting and camera ready |
| P0 | Character prefabs | One rigged human base with at least 3 recognizable clothing/hair/material variants; 2 unmistakable small alien archetypes; 1 distinct large boss; all have correct pivots, colliders and visible movement |
| P0 | Animation | Human idle/walk/startle, alien disguise → reveal → attack/mischief → hit → capture, boss hit reactions and defeat; reusable clips/controllers; no T-pose |
| P0 | Effects and audio | Reveal shimmer, warning pulse, hit flash, teleport particles, non-violent civilian feedback, boss shield/health feedback, deadline success/failure, victory celebration; short matching original SFX, ambient fair loop if practical |
| P0 | Playable loop & UI | Game tile, saved scene, setup, 2-minute default round, no placeholder bindings, clear end/result and return to menu; use existing systems |
| P1 | Polish | A few more materials/variants, secondary environmental motion, icon/thumbnail polish, coherent AudioMixer levels, a short tutorial overlay if time permits |
| Later | Developer | Advanced levels, turn-based competition, balanced randomization, localization, extensive automated tests, improved adapters, production optimization, additional art only if necessary |

**Credit checkpoint:** after stage + one working human/alien pair, confirm the image and transformation look good; then boss and VFX; then wire the existing UI/input. Do not create a second theme, broad reusable engine, or bespoke software infrastructure while the core assets are unfinished. If only a minimum slice fits, finish it and identify unfinished P1 items.

## 3. Visual direction and 3D scene

- Art style: rounded, colorful stylized 3D, expressive faces, saturated turquoise/magenta/lime accents against warm pastel scenery; cheerful daytime, clear foreground/background value separation. Avoid realistic firearms, blood, dark horror, excessive bloom and rapid full-screen flashes.
- Camera: stable front-facing slightly elevated perspective or orthographic-style framing; show the width and depth of the plaza, not a top-down tiny crowd. No automatic pan, shake or zoom that changes aiming. Render the whole game viewport. At the edges use screen-relative bounds and safe spawn/despawn areas to prevent clipped targets.
- Characters move through simple authored waypoint paths in both directions, occasionally towards/away from camera, with believable locomotion. Limit overlap: use 2–3 depth lanes, reasonable spacing and depth sorting/occlusion. Foreground characters should not constantly hide others. Background environment, VFX and decorations must not block target raycasts.
- **Target sizes on screen**: typical visitor/alien height 9–15% of viewport height; boss 18–28%; minimum about 8% at default size (roughly 86 px on 1080p). Size slider scales the visible rendered model **and** target collider together. Keep targets recognizable even at a distance; avoid tiny faces as required hit targets.
- Environment: authored GameObjects, URP materials, simple LOD/instancing, balanced light and shadows. Decorative rides can move gently in the background. Bright readable stage, avoid noisy background behind targets.
- Original game-selection tile: a bold friendly alien peeking from a human disguise, park behind, clear title; no copied game branding.
- Save materials, textures, models, prefabs, animation clips/controllers, VFX and SFX as editable Unity project assets. Use low/moderate-poly models, shared texture atlases/material variants, and reusable skeleton/animation when practical. Keep actual asset references in the scene. Do not depend on AI tool execution at runtime.

### 3.1 Character roles and behavior

| Role | Look and movement | Behavior and hit response |
|---|---|---|
| Civilian | Friendly people of varied appearance, clothes, hats; strolling/idle | Never dangerous; mistaken hit: brief surprise, comic effect, no injury, penalty, cooldown |
| Disguised alien | Looks like the same human variants; no permanent giveaway | Brief flicker, odd expression or antenna glow warns; then visibly reveals as an alien |
| Trickster | Small round cyan/green alien, big eyes, antennae, bouncy motion | Visible for a limited time; one valid hit captures; can cast a playful energy bubble to trap a visitor |
| Sprinter | Purple/orange alien, clearly different silhouette, quick but targetable | One valid hit captures; can tamper with a park light/sign, has faster reveal/escape |
| Big boss | Much larger friendly monster silhouette, glowing armor/shield, distinct spawn cue | Starts revealed, 3/4/5 hits on Easy/Normal/Hard; flashes, shield segment or health pips update per valid hit; final hit causes celebratory teleport |

Humans and their disguised alien variants should share rigs if possible. Prefer an actual crossfade/dissolve plus quick transformation pose and sound. Swapping child meshes/prefabs with a short VFX is acceptable when full morphing is not feasible. **The reveal state and the collider state must change together**. Use explicit Animator parameters/triggers (e.g. Speed, Revealed, Hit, Mischief, Captured); gameplay determines state, animation displays it. The capture visual must immediately disable the scoring collider.

### 3.2 Alien actions (mischief)
A revealed alien may get a clearly visible warning ring, countdown and effect before completing a harmless fantasy action. Examples: temporarily place a visitor inside a floating bubble; switch off neon booth lights; briefly turn a visitor into a comical alien costume. Show the threat in the world (not a modal window). A hit before its deadline cancels the action; failure applies **one** penalty and plays an effect. No injuries, gore or negative portrayal of real human groups. MVP needs one implemented action and one authored action-effect variant; other actions are extension points.

### 3.3 Effects & sound
- Spawn/reveal: short shimmering dissolve and recognizable electronic chirp.
- Valid hit: crisp localized particle burst, point popup and short original confirmation sound. Boss: distinct shield ping and final larger teleport.
- Civilian: comic exclamation bubble and harmless reaction, distinct soft negative cue.
- Mischief warning/deadline: visual countdown and anticipatory sound, distinct success/failure.
- Results: tasteful fireworks/confetti, celebratory original sound cue; persistent music/ambient audio respects pause, scene changes and volume.
- Use only original/generated sound effects or authorized project assets. Prefer short reusable clips, adjustable per-channel SFX/ambient volume. Music optional; no copying commercial tracks, recognizable hooks or protected assets. Every gameplay cue also has a visible cue. Avoid audio spam; use an audio pool or a bounded voice count. Do not add a competing global AudioListener or persistent sound manager.

## 4. Setup menu, controls and full screen

**Reference actual existing scenes/scripts:** BalloonPop3D's setup, HUD, results and the WallGames launcher. Visually use the same hierarchy and neon navy/cyan accent, editable uGUI controls, with a live park/alien preview behind or beside settings. No need to exact-copy the art; all text legible at projector distance. Preserve central team selection, roster membership/colors and settings folder. Design for 16:9 and other ratios, not a fixed canvas with clipped buttons.

| Setting | Values/default | Purpose |
|---|---|---|
| Team / players | Active central team; select/deselect participants; 1–100 roster entries | Same roster as BalloonPop3D; large teams scroll/search; no separate central roster |
| Mode | Solo / Cooperative / Competitive; default Cooperative when multiple players | See §5. Solo requires one selected player (or local anonymous player). |
| Round duration | 1 / 2 / 3 / 5 / 10 min; default 2 | Shared timed round |
| Difficulty | Easy / Normal / Hard; default Normal | Density, movement, reveal times, boss health |
| Character size | 75–175%, default 120%, 5% step | Rendered size and hit collider; live preview if practical |
| Effects | 50–150%, default 100% | Visual effect intensity/size, not hitboxes or score |
| Click test | On/Off, default On | X exactly where any gameplay hit lands, 1.7 s, including misses; no raycast |
| Sound / ambience | 0–100%, default 75/50 | Independent audio channels |
| Level | Starlight Funfair only in MVP | Later expansion supported; no dummy selectable locations |

Start button validates players and color uniqueness in competitive mode; Back returns to main menu. On same screen: team name, total/active counts, roster, settings, preview; separate results view. Preserve selected participants and settings on next entry via own per-game settings when implemented; local demo defaults if no managed team, not writing fake team files.

In-game HUD: timer mm:ss, score, caught/penalty count, boss health when active, player colors/names in competition, Pause/Resume and Main Menu. Non-interactive labels/panels must allow world hits through. Reuse **F1** controls visibility, **F2** score list visibility, **F3** whole HUD toggle. Space pause/resume; Escape back to MainMenu (no application exit). Pause freezes logical clock, movement, spawn, attack deadlines, animations/particles/audio; no hit scoring during menus/pause/results; discard pending hits on transitions. Results: restart/setup, Main Menu; completed results submitted once, interrupted round not a result.

Full-screen on selected display, including setup and results. The existing `WallDisplayController` currently recognizes BalloonPop3D and HitTest as game scenes: extend its game-name predicate to AlienInvasion3D, only. Use its native resolution handling/full-screen window; no exclusive video mode or desktop resolution changes. Keep the camera viewport full; use responsive anchors and Canvas Scaler for UI, not logic coordinates.

## 5. Rules and game modes (proposed initial values; editable, not final balance)

**Common:** during the round, people enter from the screen edges, walk through, then exit. A randomly selected subset are disguised aliens. Typically 8–12 characters simultaneously in Normal. Show a short 0.7–1.2 s warning before revealing; reveal for approximately 3–5 s, then hide/escape if not captured. At first 10 s allow a gentle introduction, then ramp up. The time limit ends the round. Hits only on visible, currently targetable characters; misses do not score.

| Event | Score | Notes |
|---|---:|---|
| Revealed Trickster captured | +10 | One valid hit |
| Revealed Sprinter captured | +15 | One valid hit |
| Large alien captured | +30 | Score once on last hit; earlier impacts only reduce health |
| Civilian hit | -5 | Startled response, 0.6 s reaction cooldown; nobody hurt |
| Disguised alien hit before reveal | -1 | Unsafe guess, short reaction, no capture; encourages observing cues |
| Mischief succeeds | -5 | Once per completed action; interrupt with capture |
| Miss / background / UI | 0 | Marker when enabled, no gameplay impact |

A single hit must affect at most the nearest visible eligible character; a brief per-actor hit debounce (e.g. 120 ms) prevents one clustered wall impact from instantly defeating the boss. Civilians also get their reaction cooldown. A capture disables collider immediately and cannot score twice. Boss hit feedback shows pips; 3/4/5 hits based on difficulty. Distinct impact events later can reduce boss health normally. Allow negative scores (no hidden clamping). Use generic capture terminology, not killing.

### Modes
1. **Solo:** one player, personal score; highest possible total.
2. **Cooperative:** all selected players play simultaneously, one shared score; characters have no ownership colors. Team outcome displays total, captured aliens and mistakes.
3. **Competitive (simultaneous color-assigned):** every spawned character including civilians has an unambiguous owner color ring/badge; distribute roles/opportunities fairly among active colors, count points and penalties to the target's assigned color, not the person who made the throw. Highest score wins; ties share placement. Show the rule on setup ("Aim for your own color; hits are credited to the target color"). Do not use alien body color as ownership alone. **The existing Named Pipe carries coordinates only, not player identity**, so intentional interference cannot be reliably detected; do not pretend otherwise. If more colors participate than simultaneous targets, rotate fairly across spawn waves. Alternative strictly fair individual play (equal timed turns, one active player) is a later developer task, not part of this AI pass.

### Difficulty and progression (initial)
| | Easy | Normal | Hard |
|---|---:|---:|---:|
| Maximum simultaneous people/aliens | 8 | 12 | 16 |
| Disguised alien share (approx.) | 35% | 30% | 25% |
| Revealed duration (s) | 5 | 4 | 3 |
| Movement speed multiplier | 0.8 | 1 | 1.25 |
| Boss HP | 3 | 4 | 5 |
| Mischief deadline (s) | 5 | 4 | 3 |

At ~40% elapsed introduce first boss if there is none; one boss at a time, optionally repeat later in long rounds. Keep the boss large, do not make difficulty depend on tiny targets. Shared score remains a clear live integer. A seeded balanced sequence, fair opportunities including special roles/mischief per color, and robust statistics are developer refinement; MVP use round-robin owners and role scheduling, avoid claiming perfectly balanced random competition until checked.

## 6. Input and integration contract — reuse the actual project

These are existing source files in WallGames (verified against the repository; inspect your current checkout before editing):
- `Assets/Scripts/Core/Input/WallHitBridge.cs` (namespace `WallGames.Core.Input`): application-wide listener for `EasyWall.Unity.Hits.v1`, one UTF-8 normalized `x;y\n` message, x/y in [0,1], origin top-left. `DisplayPoint` performs normalized-to-screen conversion and Y inversion. Scene-local `WallHitBridge.GameplayHit` receives **Unity screen pixels, not normalized values**. It routes UI first on the main thread. Subscribe/unsubscribe scene consumer on enable/disable, call `DiscardPendingHits()` on navigation/round boundaries. No new pipe listener, no extra Y inversion or manual monitor offset. Do not modify the existing bridge protocol.
- `Assets/Scripts/Games/BalloonPop3D/BalloonPop3DGame.cs` is the integration template: mouse/touch via new Input System; `RouteUI(point,false)` for local gameplay clicks, `GameplayHit` for pipe. One `ProcessHit(Vector2 screenPoint)` validates state and viewport, draws exact diagnostic marker, uses `Camera.ScreenPointToRay` and an appropriate physics layer mask with actual character colliders, chooses only nearest target. Never double-count events from touch-generated mouse input. UI dispatch happens once. Decorative HUD graphics, effects and markers have `raycastTarget=false`. Play-mode input works without LiDAR; test pipe with EasyWall later.
- `Assets/Scripts/Launcher/LauncherScreen.cs` binds scene-authored buttons named `go:<sceneName>`. Add an authored game tile named `go:AlienInvasion3D` on GameSelection (or reuse a spare slot), route from MainMenu via existing game selection; register `Assets/Scenes/Games/AlienInvasion3D/AlienInvasion3D.unity` in build scene list. Do not regenerate existing launcher scenes.
- `Assets/Scripts/Core/WallDisplayController.cs`: add `AlienInvasion3D` to `IsGame`; preserve native display/window handling and pipe transition safeguards.
- `Assets/Scripts/Games/BalloonPop3D/BalloonRules.cs` contains `BalloonTeamAdapter` and `BalloonPalette` (indices 0–99). Use shared `WallGames.Core.SharedTeamLocation.Resolve()` for central team root, `InitializeActiveTeam()`, and `WallGames.ActiveTeam`. Read `<root>/<team>/Team.json` Members(Name, Color). Use palette; never use BalloonTeamAdapter.Save to store Alien settings: it writes BalloonPop.json. Dedicated `<root>/<team>/Settings/AlienInvasion3D.json` (in local fallback use distinct keys). If integration is not straightforward, leave a small, explicit adapter seam; no duplicated global storage frameworks.
- `Assets/Scripts/Core/Results/WallGamesResults.cs`: existing `WallGamesResults.Submit(WallGameResult)`. Set gameName="Alien Invasion 3D", teamName, durationSeconds, mode, points, hits, and each player's name/color/points/hits/placement. In this game hits = captured aliens (documented); score in competition descending, shared ties. Single/cooperative keep shared and per-player data unambiguous (do not duplicate shared score into every participant). Additional statistics can be added later without breaking existing format.
- `Assets/Scripts/Core/Audio/SceneMusic.cs` optional existing scene music component if authorized audio is used; use scene-local audio and pause behavior. No new persistent service.

## 7. Maintainable Unity handover

Use a dedicated folder hierarchy, following existing organization:
- `Assets/Scenes/Games/AlienInvasion3D/AlienInvasion3D.unity`
- `Assets/Scripts/Games/AlienInvasion3D/` (game-specific, namespace `WallGames.Games.AlienInvasion3D`)
- `Assets/Art/AlienInvasion3D/`, `Assets/Audio/AlienInvasion3D/` (or clearly isolated existing art/character directories). Keep all .meta files. Suggested subfolders Models, Materials, Textures, Animations, Prefabs, VFX, UI; actual paths reported at handover.

Small roles, no over-engineering:
- `AlienInvasion3DGame`: Setup/Playing/Paused/Results, time, minimal spawning and hit entry; inspector refs to camera, bridge, actor prefabs, spawn paths, UI/effects.
- `AlienActor` / data: role, disguise/reveal, owner, HP, movement and hit eligibility; visual Animator parameters, colliders and hit/capture event.
- `AlienRoundSettings`: serializable mode/time/difficulty/size/effect options and rule values (ScriptableObject or serialized fields). Do not bury tuning constants in animations or giant scripts.
- `AlienInvasion3DUI`: bind controls, roster/score/result views. Actual authored UI scene/prefab and inspector references, not an opaque one-off runtime generator.
- `AlienEffects`: short VFX/audio requests; prefab references for reveal/hit/mischief/teleport.
- `AlienTeamAdapter`: tiny adapter if needed; developer can replace persistence without modifying the art or scene.

Use Inspector-friendly prefabs, serialized references, simple events/callbacks. No third-party paid packages added without approval, no upgrade/downgrade URP or Unity, no changes to other game's assets or settings beyond necessary launcher/build scene/display additions. If scene generation helpers are necessary, make them idempotent and explicit; saved scenes must play independently of editor-only scripts. Basic bounded actors and reusable effects from day one; pooling refinements later. Target 60 FPS on a modest integrated-GPU laptop at 1080p as a design goal, not a measured promise; moderate triangles/texture sizes, limited real-time lights, no per-frame Instantiate/Destroy or LINQ/GC in movement loops.

## 8. Acceptance and handover checklist

**Unity AI minimum:** saved Unity scene and tile, correct build registration/full-screen classification, no new compile errors; one complete 60–120 s round works in Play Mode without LiDAR. Demonstrate visually distinct walking 3D humans, believable warning/reveal, moving aliens, boss HP/hits/capture, civilian penalty without harm, one mischief deadline, working VFX/SFX, setup values, HUD/result and pause/back. Check mouse hit and UI button; bridge scene subscription is wired. If EasyWall is not connected, report real Named Pipe/hardware as untested, not passing. Report missing art, placeholder assets and broken/unimplemented UI bindings honestly.

**External developer next (do not spend Unity AI credits here):** inspect generated scene/prefabs/assets, harden pointer mapping (including 4:3 and secondary native display, real EasyWall test), score fairness/debounce and deterministic schedule, settings JSON + active team integration, full tests and profiling, optimize pool/GC, complete localization EN/HU, optional equal-turn mode, expanded enemy behaviors/maps, results validation and deployment. Keep asset paths, event contracts and Inspector references stable so code can be replaced without recreating art.

Handover in text: new/changed asset paths and .meta files, scene root hierarchy, prefab/Animator parameters and colliders, UI event bindings, audio clips, which modes/options work, actual smoke-check results, incomplete items and credit consumption if visible. Save project; **do not build or initiate GitHub Actions**. The C# developer handles later repository integration/validation.

## 9. Design provenance
Original game concept from the December 19, 2026 discussion: disguised aliens in a crowd, transformation, ball-sized wall targets, larger aliens need multiple hits, rewards for enemies and penalties for civilians or alien damage, colorful 3D game next to BalloonPop3D. Concrete values, funfair name, three ownership rules, warning timing and priority/credit estimates above are suggested implementation defaults, not previously fixed or independently verified.
