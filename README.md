# Hyrax Defender

Arcade rail shooter by **Studio Awawas**: the camera rides a rail through a zoo
habitat, and you protect the rock hyraxes by tagging predators and falling rocks
with flash-pellets. Never shoot the hyraxes.

The same game runs in **two engines, Godot and Unity**, on **one shared C# game core**.
Like a remaster's "classic graphics" button, you can switch engines **live, in the middle
of a run** (**Tab**, or the button in the bottom-left corner): the other engine takes over
the same window in about a tenth of a second and carries on from the same moment, with
the same score and the same animals in the same places, only drawn by a different renderer.

## Scoring and arcade features

Built around what makes light-gun rail shooters fun: constant pressure with
choreographed peaks, skill that shows up in the score, and rewards worth aiming for.

- **Combo multiplier:** every tag or save adds to the combo (x2 at 5, up to x8); a miss,
  a spooked hyrax or a catch breaks it. Reaching x3 and above gets a banner.
- **Skill bonuses** stack on a tag's base points, before the multiplier:
  **QUICK** (tagged within 1.2 s of appearing, +50%), **BULLSEYE** (near the centre of
  the target, +50%), **CLOSE CALL** (a lunge or rock stopped late, +100%) and
  **DOUBLE** (two tags within 0.6 s, +100%).
- **Set pieces:** a **STAMPEDE!** wave at a third and two thirds of each stage
  (3, then 4 hyraxes at once, each with a threat), and a **FINAL STRETCH!** push in the
  last 20 seconds.
- **Golden acacia pods** arc across the view every 16-24 s: shoot one for **+1 life**
  (or +500 x multiplier when lives are full) and an instant reload.
- **Results** add a letter **RANK** (S/A/B/C/D) from saves, accuracy and lives left.

## Repository layout

| Folder | What's in it |
|---|---|
| `core/Runtime` | The game itself, plain C# with no engine code: rules, timers, rail, stages, encounters, hyrax/predator/rock behaviour and animation, shot hit tests, scoring, high scores, HUD text, engine handoff. |
| `godot/` | Godot 4.7 **.NET** project: scenes, models and thin C# views (`scripts/`) that draw the core and pass input back. |
| `unity/` | Unity 6000.6.0f1 project: scenes, prefabs and thin C# views (`Assets/Scripts`). The core comes in as the local package `com.awawas.hyraxdefender.core`. |
| `tests/Core.Tests` | .NET checks for the core, plus a replay digest per stage. |

Change gameplay **only in `core/`**: both engines pick it up. Change looks, sounds and
effects in each engine's views.

## How the shared core works

- The core runs in fixed 1/60 s steps with its own random generator (PCG32), so a stage
  plays out identically in any engine at any frame rate.
- Views call `Run.Update(deltaTime)` each frame, forward `Run.Fire(ray)` and
  `Run.Reload()`, and copy `Run.RenderCamera`, each actor's position/facing/animation
  values and `Run.Props` onto their scene. Events (`ScoreKeeper`, `FeedbackRaised`,
  `ActorSpawned`/`ActorRemoved`) drive the HUD, popups and models.
- Core space is Unity's axes (x right, y up, z forward). The Godot view flips z.
- **Live engine switch** (`core/Runtime/EngineLink.cs`): both builds run at once. The one
  on screen is *active*; the other starts hidden in *standby* (throttled to 15 fps and
  muted). On Tab the active build freezes and writes its run record (every input with
  the step it happened on) for the standby, which replays it to the same moment in a few
  milliseconds (`Run.Resume`), takes the same window size and position, and answers; the
  active build then brings it to the front, hides itself and becomes the standby. A
  standby quits by itself when the active build closes. `NativeWindow.cs` does the
  window part (user32 on Windows, AppKit on macOS).
- The link talks through small files in `%APPDATA%\HyraxDefender` (Windows) or
  `~/Library/Application Support/HyraxDefender` (macOS), next to the shared high scores.
  `log_Godot.txt` / `log_Unity.txt` there record each switch, for debugging.
- Testing shortcuts: start a build with `--stage canyon` (or `scrubland`, `rocky_outcrop`)
  to skip the menu, and add `--autoplay` to let the replay bot play (it never touches
  the high scores).

## Controls

| Action | Input |
|---|---|
| Shoot flash-pellet | Left click |
| Reload | Right click / Space / R |
| Pause | Esc |
| Switch engine (Godot ↔ Unity) | Tab, or the bottom-left button |

## Open and run

- **Core tests:** `dotnet run --project tests/Core.Tests` (.NET 10 SDK).
- **Godot:** install **Godot 4.7.2 .NET** (the .NET build, not the standard one) and the
  .NET 8+ SDK, then open `godot/project.godot`.
- **Unity:** Unity Hub → Add → `unity/` folder, with Unity 6000.6.0f1. Open
  `Assets/Scenes/MainMenu.unity` and press Play.

## Builds

The engine switch needs both builds side by side:

```
HyraxDefender/
  Godot/   HyraxDefender.exe + data_HyraxDefender_windows_x86_64/   (macOS: HyraxDefender.app)
  Unity/   HyraxDefender.exe + HyraxDefender_Data/ + ...             (macOS: HyraxDefender.app)
```

- Godot: Project → Export (presets *Windows Desktop* and *macOS*). On macOS, re-sign the
  exported app afterwards (`codesign --force --deep --sign - HyraxDefender.app`), or it
  won't launch.
- Unity: **Tools → Hyrax Defender → Build Windows + macOS** (writes to `unity/Builds/`).

Start either one: it opens the other hidden in the background, and Tab swaps between them.
