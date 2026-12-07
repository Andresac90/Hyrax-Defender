# Hyrax Defender – Unity project

The Unity views of Hyrax Defender. Gameplay lives in the shared C# core (`../core`),
which this project loads as the local package `com.awawas.hyraxdefender.core`
(see `Packages/manifest.json`). See the repository [README](../README.md) for how the
core, the Godot project and this project fit together.

- Open with Unity 6000.6.0f1 (Unity Hub → Add → this folder), then
  `Assets/Scenes/MainMenu.unity` → Play.
- `Assets/Scripts/Game/Level.cs` draws a core `Run`; `UI/GameHUD.cs` and `UI/MainMenu.cs`
  show its state; `Actors/*` copy each core actor onto its prefab.
- Build: **Tools → Hyrax Defender → Build Windows + macOS** (to `Builds/`, ignored by git).
