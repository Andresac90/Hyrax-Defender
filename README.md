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
- **Random rewards** arc across the view every 7-11 s (shoot to collect): golden pod
  (+1 life and a reload; +500 at full lives) 35%, marula (+750) 25%, water gourd
  (6 s of bottomless pellets) 25%, and the whistle 15%, a power-up stored in the
  inventory (max 2) that sends every hyrax to safety when you press E / gamepad Y.
- **Results** add a letter **RANK** (S/A/B/C/D) from saves, accuracy and lives left.

## Two players, three levels

- **Local co-op:** player 1 aims with the mouse (click shoots; right click, Space or R
  reloads); player 2 uses the arrow keys or a gamepad stick (Enter / A / RT shoots,
  Right Shift / X reloads). Each has 8 pellets; score and lives are shared. Options
  switches between one and two players. Playing solo, a controller alone works for
  player 1 (stick aims, A / RT shoots, X reloads, Start pauses), and menus follow the d-pad.
- **Levels:** Easy (Canyon), Medium (Scrubland) and Hard (Rocky Outcrop), each its own
  Unity scene. Clearing a level unlocks the next; unlocks and options are saved.
- **Scenes (Unity):** MainMenu, Instructions, Options, Level_Easy, Level_Medium,
  Level_Hard and GameOver.

## NPC AI

All in `core/Runtime/AI.cs` and `Actors.cs`; press **F1** in a level to see it drawn.

- **Hyraxes** run a finite state machine (Emerging, Foraging, Alarmed, Safe, Caught,
  Spooked) and hear predators and each other's alarm calls (`HearingSensor`).
- **Predators** run a behaviour tree: Evade (a near-miss sensor and a dodge roll),
  Give up, Rush, Chase (a vision cone) and Search. Ground predators walk an **A\*** path
  around the boulders with a `PathFollower`.
- **Eagle flocks** steer with boids (separation, alignment, cohesion, seek).
- **PCG and randomness:** encounters, boulders, scenery and rewards come from seeded,
  weighted rolls, so a level plays the same way every run.

## Repository layout

| Folder | What's in it |
|---|---|
| `core/Runtime` | The game itself, plain C# with no engine code: rules, timers, rail, stages, encounters, hyrax/predator/rock behaviour and animation, shot hit tests, scoring, high scores, HUD text, engine handoff. |
| `godot/` | Godot 4.7 **.NET** project: scenes, models and thin C# views (`scripts/`) that draw the core and pass input back. |
| `unity/` | Unity 6000.6.0f1 project: scenes, prefabs and thin C# views (`Assets/Scripts`). The core comes in as the local package `com.awawas.hyraxdefender.core`. |
| `tests/Core.Tests` | .NET checks for the core, plus a replay digest per stage. |
| `tools/` | Python asset generators (numpy, scipy, scikit-image, ffmpeg): `make_hyrax_model.py` (the sculpted hyrax `.glb` for both engines), `make_audio.py` (SFX and music), `make_hyrax_calls.py` (hyrax calls cut from the real recordings in `tools/source_audio/`). |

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

## Look and sound

- **Art style:** a shared toon look. There's a soft two-tone light with cool blue-grey shadows, a rim light and dark outlines, and low-poly rocks with flat facets. The hyrax model has vertex colours.
  - Godot: `godot/assets/shaders/toon.gdshader` and `outline.gdshader`.
  - Unity: `unity/Assets/Resources/Shaders/Toon.shader`.
  - Each engine applies the look through its own `Toon.cs`.
- **Lighting** comes from each stage's light fields in `core/Runtime/Stages.cs`, using each engine's strengths:
  - Godot: SSAO, SSIL, glow, ACES and fog.
  - Unity URP: soft 4-cascade shadows, SSAO, bloom, ACES, colour grading and vignette (`StageLook.cs`).
- **The hyrax** is a flat-shaded low-poly character in the same style as the rocks and bushes, built from rock hyrax photos. It has a round loaf body with a darker back and a buff chest, and a wedge-shaped head with a small dark nose. It has lens eyes with pale crescents above them, small rounded ears with pale rims, two fangs, whiskers on the sides of the muzzle, a tawny hair tuft over the back gland, and stubby legs with rubbery toed paws. `tools/make_hyrax_model.py` wraps lat-long spheres (poles at nose and tail, like an artist's base mesh) onto signed-distance shapes and colours each facet. Each hyrax is a pup, an adult or a big old chonk.
- **The refuge:** rock hyraxes don't dig. They live in cracks between rocks and dart back in when a sentry calls the alarm, so each one pops out of a crevice between low-poly boulders and ducks back in when it's saved.
- **Its personality animation** is in the core, so both engines move it the same way: squash and stretch, sleepy half-lidded eyes, head tilts, ear flicks, big yawns that bare the fangs, and tongue bleps.
- **Scenery** (grass, flower patches, berry bushes, puffy clouds) is built as meshes by `core/Runtime/Decor.cs`, with its own random stream; each engine only uploads them.
- **Art checks without a screen:** run either build with `--snap out.png <seconds>` and it saves a frame and quits.
- **Sounds and particles** are core events (`Run.SoundPlayed`, `Run.EffectSpawned`), so both engines play the same cues.
  - The core simulates the particles (`Particles.cs`); each engine only draws them.
- **Audio files** are WAVs in `godot/assets/audio/game/` and `unity/Assets/Resources/Audio/`.
  - To regenerate: `python3 tools/make_audio.py`, then `python3 tools/make_hyrax_calls.py`.
  - Copy the WAVs to Unity.
  - Run `godot --headless --import --path godot`, or Godot keeps playing its old cached copies.
- **Hyrax call credits:**
  - Lee Koren, rock hyrax at Ein Gedi (CC BY).
  - mamushkin on Freesound (CC0).
  - The "awawa" meme clip in `tools/source_audio/awawa/`, used for this student/portfolio project only.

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
