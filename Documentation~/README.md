# game-lib-engine guides

Start with [Getting started](getting-started.md), then read the guide for the part you need.

| Guide | What it covers |
|---|---|
| [Getting started](getting-started.md) | Install, requirements, scripting defines, tests |
| [UI backends](ui.md) | `IUIBackend`, `UIPlatform`, `UIRef`, UI Toolkit, Bitty, design tokens |
| [Data and profiles](data.md) | Data objects, profile and state, localization, JSON, saves, content |
| [Events and input](events.md) | `Messenger<T>`, `InputCompat`, touch and drag |
| [Tweens and easing](motion.md) | `ITweenBackend`, `TweenUtil`, easing, presets |
| [Device and haptics](device.md) | `Haptics`, `NativeShare`, `FeatureGates` |
| [Host and app variants](host.md) | `UnityHost`, perf tiers, multi-app builds |

`images/` holds the banners used by these pages and the root README. Unity skips any folder whose
name ends in `~`, so nothing here is imported into your project.
