# Hyrax Defender (Unity)

Arcade rail shooter by **Studio Awawas**: the camera rides a rail through the
habitat, and you protect the rock hyraxes by tagging predators and falling rocks
with flash-pellets. Never shoot the hyraxes.

This is the Unity port of the Godot project
([Hyrax-Defender](https://github.com/Andresac90/Hyrax-Defender)). The gameplay,
numbers and structure are the same; the GDScript files were rewritten in C#.

## Open the project

1. Install **Unity 6000.6.0f1** from Unity Hub, with *Windows Build Support (Mono)*
   and *Mac Build Support (Mono)*.
2. Unity Hub → **Add** → **Add project from disk** → pick this folder.
3. The first open takes a few minutes while Unity rebuilds the `Library/` folder.
4. Open `Assets/Scenes/MainMenu.unity` and press **Play**.

## Controls

| Action | Input |
|---|---|
| Shoot flash-pellet | Left click |
| Reload | Right click / Space / R |
| Pause | Esc |

## Project layout

| Folder | What's in it | Godot equivalent |
|---|---|---|
| `Assets/Scenes` | `MainMenu`, `Level` | `scenes/menus`, `scenes/game` |
| `Assets/Prefabs/Actors` | Hyrax, Eagle, Leopard, Lion, Tiger, Elephant, Hippo, Snake, FallingRock | `scenes/actors/*.tscn` |
| `Assets/Prefabs/UI` | HUD (score, combo, lives, ammo, pause and results panels) | `scenes/ui/hud.tscn` |
| `Assets/Data/Stages` | Canyon, Scrubland, Rocky Outcrop (`StageData` assets) | `data/stages/*.tres` |
| `Assets/Scripts/Core` | `GameState`, `HighScores`, `GameInput`, `Ease` | `scripts/autoload` |
| `Assets/Scripts/Actors` | `Shootable`, `Hyrax`, `Predator`, `FallingRock` | `scripts/actors` |
| `Assets/Scripts/Game` | `Level`, `RailPath` | `scripts/game` |
| `Assets/Scripts/UI` | `GameHUD`, `Crosshair`, `MainMenu` | `scripts/ui` |
| `Assets/Models/Animals` | `.glb` models (imported with glTFast) | `assets/animal` |
| `Assets/Audio` | `gunshot.mp3` | `assets/audio` |

How the pieces talk to each other:

- **GameState** is created automatically before the first scene loads and survives
  scene changes (like a Godot autoload). It owns score, combo, lives and ammo, and
  raises C# events (`ScoreChanged`, `RunEnded`, ...) that the HUD listens to.
- **Level** moves the camera along the **RailPath** (yellow line in the Scene view),
  spawns encounters and raycasts each shot against the **Targets** layer.
- Every hittable actor derives from **Shootable** and has a trigger collider on the
  Targets layer.
- High scores are saved as JSON in `Application.persistentDataPath`.

To add a stage: **Assets → Create → Hyrax Defender → Stage Data**, then drag the new
asset into the `Stages` list on the **MainMenu** object in `MainMenu.unity`.

## Build

**Tools → Hyrax Defender → Build Windows + macOS** writes the games to `Builds/`
(ignored by git). You can also use **File → Build Profiles**.

When you zip a build for submission, leave out any folder ending in
`_BackUpThisFolder_ButDontShipItWithYourGame`.
