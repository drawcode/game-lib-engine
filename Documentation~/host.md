<img src="images/area-host.svg" alt="Host and app variants" width="100%">

# Host and app variants

Two separate tools for running and shipping games.

## Unity host

`Engine/AgnosticHost` runs engine-agnostic game code inside Unity. Shared game logic is written against
small host interfaces (clock, world, input, animation, audio, storage, assets, physics, display,
platform, log), and `UnityHost` implements them with Unity.

| Type | What it does |
|---|---|
| `UnityHost`, `UnityHostDriver` | The `IHost` implementation and the `MonoBehaviour` that drives it each frame |
| `UnityWorld`, `UnityInput`, `UnityFrame` | World objects, input and frame timing |
| `AgnosticStorage`, `UnityAudioStorage` | Saves and audio settings through the host |
| `UnityPerfTiers` | Maps a quality tier onto URP and `QualitySettings` (SSAO renderer, LOD bias, shadow distance, render scale) |
| `InputSystemPadSource` | Gamepads through the Input System (its own assembly, on when the package exists) |
| `AdaptivePerformanceThermal` | Thermal state from Adaptive Performance (its own assembly, on when the package exists) |
| `UnityVehicleWorld` | Vehicle physics glue, with `USE_AGNOSTIC_VEHICLE` |

> This folder needs the engine-agnostic core (the `Agnostic.*` assemblies), which is not published yet.
> In a project without it, leave `Engine/AgnosticHost` out.

## App variants

`Engine/Editor/AppVariants` builds several apps (different names, bundle ids, icons, scenes and
defines) from one Unity project. Each build stamps its variant into the project, builds, and then
puts every setting it touched back, so the project never keeps whichever app built last.

```csharp
using Engine.Editor.AppVariants;

var v = new AppVariant {
    Id = "demo",
    ProductName = "Demo",
    BundleId = "com.example.demo",
    Scenes = new[] { "Assets/Scenes/Main.unity" },
    Defines = new[] { "DEMO_BUILD" },   // build-only, never saved to the project
};
AppVariantBuild.Build(v, AppBuildTarget.Android);
```

- Targets: `iOS`, `Android` (AAB), `AndroidApk`, `WebGL`, `WebGPU`, `macOS`.
- `BuildAndExit(v, target)` is for batch mode (`-executeMethod`). `OutputPath`, `Arg` and `ParseTarget`
  help when you write your own entry point.
- At runtime, `AppVariantInfo.Id()` returns the stamped variant id, so shared code can tell which app
  it is running in.
