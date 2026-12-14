# Engine

All runtime and Editor code of game-lib-engine. Each folder is a separate area, and most areas do not
depend on each other. The guides in [`Documentation~/`](../Documentation~/README.md) go deeper.

| Folder | What it holds | Guide |
|---|---|---|
| `AgnosticHost/` | Unity host for engine-agnostic game code, perf tiers, gamepads, thermal | [host](../Documentation~/host.md) |
| `Analytics/` | A legacy Google Analytics tracker | |
| `Animation/` | Easing, the tween backend, Animator helpers, Unity's SimpleAnimation sample | [motion](../Documentation~/motion.md) |
| `Audio/` | Audio system with sets and clips, and a sound manager | |
| `Cameras/` | Follow and spring cameras, blob shadow, URP camera stack setup | |
| `Content/` | Asset bundles, downloadable content, scene loading | [data](../Documentation~/data.md) |
| `Crypto/` | AES helper (own assembly, `USE_ENGINE_CRYPTO`) | |
| `Data/` | LitJSON and file persistence | [data](../Documentation~/data.md) |
| `Editor/` | App variants, capture and image compare, missing-script finders, resource checker | [host](../Documentation~/host.md) |
| `Effects/` | Particle cleanup | |
| `Events/` | `Messenger<T>` message bus, touch and drag handlers | [events](../Documentation~/events.md) |
| `Extensions/` | Extension methods for Unity and .NET types | |
| `Game/` | Data objects, profile, state, localization, content domains, controllers | [data](../Documentation~/data.md) |
| `GameObject/` | Small behaviours and object pools | |
| `Graphics/` | Screen scaling, quality settings, JPEG encoder, vector lines | |
| `GUI/` | FPS overlay | |
| `InputCompat/` | One input API for the legacy Input Manager and the Input System | [events](../Documentation~/events.md) |
| `Misc/` | A job scheduler | |
| `Networking/` | Older Unity networking wrapper (`NETWORK_USE_UNITY`) | |
| `Pathfinding/` | A* grid pathfinder | |
| `Platforms/` | Store and platform keys and URLs | |
| `Plugins/` | Native iOS haptics | [device](../Documentation~/device.md) |
| `Renderer/` | Texture animators, texture quality | |
| `RigidBody/` | Centre of mass helper | |
| `Social/` | Native share sheet | [device](../Documentation~/device.md) |
| `State/` | State and pool base classes | |
| `UI/` | UI backends, Bitty, tokens, UI helpers | [ui](../Documentation~/ui.md) |
| `Utility/` | Static helpers, haptics, feature gates, tween utilities, MiniJSON | [device](../Documentation~/device.md) |

The root files (`BaseEngine`, `BaseEngineObject`, `BaseEngineBehavior`, `EngineTypes`) hold the base
classes the other areas share.
