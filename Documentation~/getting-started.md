# Getting started

## Requirements

- **Unity 6** (built and tested on 6000.x). Older parts still compile on earlier versions, but the
  newer modules use UI Toolkit, the Input System and URP.
- **Input System package** (`com.unity.inputsystem`) is optional. `Engine/InputCompat` uses it when it
  is installed and otherwise forwards to the legacy `Input` class.
- **For `Engine/AgnosticHost` only:** the engine-agnostic core (the `Agnostic.*` assemblies). It is not
  published yet, so leave that folder out of a project that does not have it.
- **Optional:** URP (camera stack setup), Adaptive Performance (thermal tiers). Both are detected by
  version defines, so you do not need to set anything.

## Install

Add the lib as a git submodule anywhere under `Assets/`:

```
git submodule add https://github.com/drawcode/game-lib-engine.git Assets/Code/Libs/game-lib-engine
```

A plain copy works too. The root `game-lib-engine.1asmdef` is disabled on purpose (Unity ignores
that extension), so the code compiles into your project's own assembly next to your game code. These
parts keep their own assembly definitions:

| Assembly | Folder | Notes |
|---|---|---|
| `Engine.MiniJSON` | `Engine/Utility/MiniJSON` | |
| `Engine.UI.Bitty.Core` | `Engine/UI/Bitty/Core` | No engine references, so it runs in plain .NET |
| `Engine.InputCompat` | `Engine/InputCompat` | Uses the Input System when installed |
| `Engine.Crypto` | `Engine/Crypto` | Only with `USE_ENGINE_CRYPTO` |
| `Engine.AgnosticHost.*` | `Engine/AgnosticHost/*` | Gamepads and thermal; on when their packages exist |
| `Engine.AppVariants.Editor`, `game-lib-engine-editor*` | `Engine/Editor` | Editor only |

To use [game-lib-games](https://github.com/drawcode/game-lib-games) as well, add it next to this lib
and set `USE_GAME_LIB_GAMES`.

## Scripting defines

Set these in **Project Settings > Player > Scripting Define Symbols**. None are needed to compile the
core. Each one turns on an integration.

| Define | Turns on |
|---|---|
| `USE_GAME_LIB_GAMES` | Hooks into game-lib-games (profile, audio and vibrate settings, UI events) |
| `USE_UI_TOOLKIT` | The UI Toolkit view path in `UIPlatform` |
| `USE_UI_NGUI_2_7`, `USE_UI_NGUI_3` | Legacy NGUI paths (NGUI not included) |
| `USE_ENGINE_CRYPTO` | The `Engine.Crypto` assembly and the AES path in `CryptoUtil` |
| `USE_AGNOSTIC_VEHICLE` | Vehicle world and tuning in `Engine/AgnosticHost` |
| `NETWORK_USE_UNITY` | The older networking layer in `Engine/Networking` |
| `GAME_NO_LOCATION` | Strips location input, so iOS builds ask for no location permission |
| `ZIP_USE_IONIC`, `ZIP_USE_SHARPZIPLIB` | Another compression backend for `Compress` (the default is `System.IO.Compression`) |

These are set for you by assembly version defines: `INPUTCOMPAT_INPUT_SYSTEM`,
`AGNOSTIC_INPUT_SYSTEM` and `AGNOSTIC_ADAPTIVE_PERFORMANCE`.

[`DEFINES.md`](../DEFINES.md) is the long list of switches shared across the sibling libs (data
domains, feature modes, store and service integrations). Most of them are read by game-lib-games or by
game code, not by this lib.

## Tests

The tests are NUnit EditMode tests in `Tests/Editor`, compiled into your project's Editor assembly.
Open **Window > General > Test Runner**, pick **EditMode** and run all. From the command line:

```
Unity -batchmode -projectPath <your project> -runTests -testPlatform EditMode -testResults results.xml
```

Tests that need UI Toolkit run only with `USE_UI_TOOLKIT`.

## Namespaces

Code lives under `Engine.*` (`Engine.Events`, `Engine.Utility`, `Engine.UI`, `Engine.Animation`,
`Engine.Data.Json`, `Engine.Game.*`, `Engine.AgnosticHost`). A few older helpers are in the global
namespace (`FeatureGates`, `Platforms`, `Compress`, `JobManager`, the A* types), so watch for name
clashes with your own code.
