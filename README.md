<p align="center"><img src="Documentation~/images/hero.svg" alt="game-lib-engine: the base layer for Unity games" width="100%"></p>

<p align="center">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-fbc743?style=flat-square" alt="MIT license"></a>
  <img src="https://img.shields.io/badge/Unity-6-43e5fb?style=flat-square" alt="Unity 6">
  <img src="https://img.shields.io/badge/C%23-source-b18cff?style=flat-square" alt="C# source">
  <img src="https://img.shields.io/badge/iOS%20%C2%B7%20Android%20%C2%B7%20Web-62fb43?style=flat-square" alt="iOS, Android, Web">
</p>

**The plumbing a Unity game needs before the game code starts.** Events, data and profiles, UI
backends, tweens, haptics, pooling, cameras and build tooling, as plain C# source you drop into
`Assets/`.

- **Additive.** Most features stay off until a game calls them or sets a define, so adding the lib
  does not change how an existing project behaves.
- **Swappable seams.** UI, tweens and haptics sit behind small interfaces that you can replace, or
  fake in tests.
- **Taken from shipped games.** It was pulled out of mobile and web games over many years, and the
  newer modules have EditMode tests.

[game-lib-games](https://github.com/drawcode/game-lib-games) builds game systems on top of this
lib: vehicles, racing, actors, levels and progression.

Read the guides: **[Documentation~/](Documentation~/README.md)**

## What's inside

<a href="Documentation~/ui.md"><img src="Documentation~/images/area-ui.svg" alt="UI backends" width="100%"></a>
One API for labels, buttons and screens (`IUIBackend`). It runs on UI Toolkit or on a legacy
backend, and adds design tokens and a small JSON view format (Bitty) for building UI trees.

<a href="Documentation~/data.md"><img src="Documentation~/images/area-data.svg" alt="Data and profiles" width="100%"></a>
Data objects for game content, a player profile and state, localization, JSON (LitJSON and MiniJSON),
file saves and downloadable content.

<a href="Documentation~/events.md"><img src="Documentation~/images/area-events.svg" alt="Events and input" width="100%"></a>
A typed, string-keyed message bus (`Messenger<T>`), one input wrapper for both the legacy Input
Manager and the Input System, and touch and drag helpers.

<a href="Documentation~/motion.md"><img src="Documentation~/images/area-motion.svg" alt="Tweens and easing" width="100%"></a>
A tween backend interface with a built-in easing backend, Penner easing curves, and named presets
for panels and dialogs.

<a href="Documentation~/device.md"><img src="Documentation~/images/area-device.svg" alt="Device and haptics" width="100%"></a>
Typed haptics on iOS and Android, a native share sheet, and feature gates you can turn on and off
from a JSON file.

<a href="Documentation~/host.md"><img src="Documentation~/images/area-host.svg" alt="Host and app variants" width="100%"></a>
A Unity host for engine-agnostic game code (clock, world, input, audio, storage), plus Editor
tooling that builds several apps from one project.

<details>
<summary><b>Also in the box</b></summary>

| Folder | What it gives you |
|---|---|
| `Engine/Extensions` | Extension methods for `GameObject`, `Transform`, collections, strings, vectors and colors |
| `Engine/GameObject` | Small behaviours (billboards, tracking, timers) and object pools (`ObjectPoolManager`) |
| `Engine/Utility` | Static helpers: math, strings, files, device, coroutines, logging, compression |
| `Engine/Cameras` | Follow and spring cameras, a blob shadow, and URP camera-stack setup |
| `Engine/Audio` | An audio system with sets and clips, plus a sound manager |
| `Engine/Content` | Asset bundle, downloadable content and scene loading |
| `Engine/Graphics` | Screen scaling, quality settings, a JPEG encoder, vector line drawing |
| `Engine/Pathfinding` | An A* grid pathfinder |
| `Engine/Networking` | The older Unity networking wrapper, behind `NETWORK_USE_UNITY` |

The full folder map is in [Engine/README.md](Engine/README.md).

</details>

## Quick look

```csharp
using Engine.Events;
using Engine.Utility;

// A typed message bus: listen in OnEnable, stop in OnDisable.
Messenger<float>.AddListener("score-changed", OnScore);
Messenger<float>.Broadcast("score-changed", 10f);

// Haptics: a no-op where the device has none.
Haptics.Play(HapticKind.Heavy);

// Feature gates from Resources/feature_gates.json: {"gates":[{"key":"new-hud","on":true}]}
FeatureGates.Load("feature_gates");
if (FeatureGates.IsOn("new-hud")) { /* ... */ }
```

## Install

The lib is C# source. Add it to your project as a git submodule (or a copy) anywhere under `Assets/`:

```
git submodule add https://github.com/drawcode/game-lib-engine.git Assets/Code/Libs/game-lib-engine
```

- **Unity 6** (built and tested on 6000.x). The newer modules use UI Toolkit, the Input System and
  URP.
- The root assembly definition ships disabled (`game-lib-engine.1asmdef`), so the code compiles into
  your project's own assembly. A few self-contained parts (MiniJSON, Bitty core, InputCompat, Crypto
  and the Editor tools) have their own `.asmdef`.
- The Input System package is optional. `Engine/InputCompat` uses it when it is installed, and
  otherwise forwards to the legacy `Input` class.
- **`Engine/AgnosticHost` needs an engine-agnostic core** (the `Agnostic.*` assemblies), which is not
  published yet. Until it is, a project without that core has to leave that folder out.

[Getting started](Documentation~/getting-started.md) covers the scripting defines, the optional
packages and running the tests.

## Tests

`Tests/Editor` holds NUnit EditMode tests for haptics, localization, profile tracking, tweens, UI
backends and tokens. Run them from your project in **Window > General > Test Runner > EditMode**.
See [Tests/README.md](Tests/README.md).

<details>
<summary><b>Older code you will meet</b></summary>

This lib has been in use for a long time, and not every part is current.

- NGUI code paths (`USE_UI_NGUI_2_7`, `USE_UI_NGUI_3`) stay for older projects. NGUI is not included.
  New UI goes through UI Toolkit.
- `Engine/Networking` wraps Unity's old `NetworkView`/RPC networking and only compiles with
  `NETWORK_USE_UNITY`.
- `DEFINES.md` lists switches that also cover sibling libs. The defines this lib reads are listed in
  [Getting started](Documentation~/getting-started.md#scripting-defines).
- `package.json` predates the current code, and its Unity field is not the real minimum.

</details>

## Third-party code

These parts were written by others and keep their own headers and licenses: LitJSON (`Engine/Data/Json`),
MiniJSON (`Engine/Utility/MiniJSON`), the `Messenger` event system (`Engine/Events`), `ResourceChecker`
(`Engine/Editor`), the JPEG encoder port (`Engine/Graphics`), Unity's SimpleAnimation sample
(`Engine/Animation/SimpleAnimationComponent`) and Penner's easing equations (`Engine/Animation`).

## Made by

This lib and [game-lib-games](https://github.com/drawcode/game-lib-games) run in our studios' games.

<p>
  <a href="https://drawcode.com"><img src="Documentation~/images/brand/drawcode.svg" alt="drawcode: design and develop" height="64"></a>&nbsp;
  <a href="https://drawk.com"><img src="Documentation~/images/brand/drawk.svg" alt="drawk: product research and develop" height="64"></a>&nbsp;
  <a href="https://drawlabs.com"><img src="Documentation~/images/brand/drawlabs.svg" alt="drawlabs: game studio" height="64"></a>
</p>

[drawcode.com](https://drawcode.com) · [drawk.com](https://drawk.com) · [drawlabs.com](https://drawlabs.com)

## License

[MIT](LICENSE)
