# Hyrax Defender

Arcade rail shooter by **Studio Awawas**: the camera rides a rail through a zoo
habitat, and you protect the rock hyraxes by tagging predators and falling rocks
with flash-pellets. Never shoot the hyraxes.

The same game runs in **two engines, Godot and Unity**, on **one shared C# game core**.
You can switch engines in the middle of a run (**Tab**, or the button in the bottom-left
corner): the other engine's build opens and carries on from the same moment, with the
same score, the same animals in the same places, only drawn by a different renderer.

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
- **Engine switch:** every input is recorded with the step it happened on
  (`Run.Record`). Switching writes that record to a handoff file and launches the other
  build, which rebuilds the run by replaying it (`Run.Resume`) and continues live.
  High scores and handoffs live in `%APPDATA%\HyraxDefender` (Windows) or
  `~/Library/Application Support/HyraxDefender` (macOS), shared by both builds.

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

- Godot: Project → Export (presets *Windows Desktop* and *macOS*).
- Unity: **Tools → Hyrax Defender → Build Windows + macOS** (writes to `unity/Builds/`).

Start either one; each can hand the run to the other.
