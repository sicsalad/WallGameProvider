# EasyWall Team Storage Format — Unity Integration Reference

## Purpose

This document describes the existing EasyWall team directory layout and the JSON files that Unity games should use when integrating with team data. It is a **format and integration reference**, not an implementation change.

## Teams root directory

Example on the current Windows installation:

```text
C:\Users\simon.DESKTOP-IIFJT4G\AppData\Local\EasyWall\MiniGames\Teams\
```

Each team is represented by a **subdirectory named after the team**. For example, the team `Weisshorn` has this structure:

```text
Teams/
└── Weisshorn/
    ├── Team.json
    └── Settings/
        └── BalloonPop.json
```

The example absolute paths are machine/user-specific. A Unity integration should use the configured EasyWall teams root rather than assume that this exact Windows username and computer name are present on every machine.

## Team members: Team.json

Example location:

```text
C:\Users\simon.DESKTOP-IIFJT4G\AppData\Local\EasyWall\MiniGames\Teams\Weisshorn\Team.json
```

Example file content:

```json
{
  "Members": [
    {
      "Name": "Pisti",
      "Color": 0
    },
    {
      "Name": "Roland",
      "Color": 1
    },
    {
      "Name": "Laci",
      "Color": 2
    },
    {
      "Name": "Sanyi",
      "Color": 3
    },
    {
      "Name": "Tam\u00E1s",
      "Color": 4
    }
  ]
}
```

### Field meanings

- `Members`: array of players belonging to the team.
- `Name`: the player's name.
- `Color`: the player's assigned color index (the example uses values 0–4).

JSON Unicode escape sequences are valid: `Tam\u00E1s` represents `Tamás`.

## Per-team, per-game settings

Each team has a `Settings` directory. Each game stores its own configuration in a separate JSON file.

Example for the Balloon Pop game:

```text
C:\Users\simon.DESKTOP-IIFJT4G\AppData\Local\EasyWall\MiniGames\Teams\Weisshorn\Settings\BalloonPop.json
```

Example file content:

```json
{
  "BalloonSize": 345,
  "BalloonShape": 85,
  "BurstSize": 90,
  "SelectedPlayers": [
    "Pisti",
    "Roland",
    "Sanyi"
  ]
}
```

### Field meanings

- `BalloonSize`: the saved balloon-size setting.
- `BalloonShape`: the saved balloon-shape setting.
- `BurstSize`: the saved burst-effect size setting.
- `SelectedPlayers`: player names selected for this game, referring to entries in `Team.json`.

The values above are examples. Their exact UI limits and conversion rules should be taken from the corresponding game's implementation rather than inferred from the JSON example.

## Recommended Unity integration behavior

1. Read the configured teams root directory.
2. Enumerate its team subdirectories.
3. For the selected team, read `<TeamName>/Team.json` and populate the team roster.
4. Read `<TeamName>/Settings/<GameName>.json` to restore settings for that game, when the file exists.
5. Match `SelectedPlayers` against the `Name` values in `Team.json`.
6. When saving, preserve the expected JSON field names and store game settings in the selected team's `Settings` directory.
7. Handle missing directories, missing settings files, and invalid JSON without crashing. Do not silently overwrite an existing valid team definition.
8. Keep the **game setup screen** as the destination when leaving gameplay; the main menu is reached from the setup screen.

### Important compatibility note

The example uses `BalloonPop.json` as the settings filename. The currently retained Unity game is **Balloon Pop 3D**. Its integration must explicitly decide whether to reuse the existing `BalloonPop.json` file for compatibility or use a separate game-specific filename; do not assume both formats are interchangeable without mapping their settings.

## Scope

This document specifies the requested storage convention for Unity developers. It does not create, migrate, or modify any team data files, and does not change the game's runtime behavior.
