<img src="images/area-motion.svg" alt="Tweens and easing" width="100%">

# Tweens and easing

Tweens go through one interface, `ITweenBackend`, and one backend is live at a time. The default is a
built-in easing backend with no third-party dependency, and you can swap in your own.

Folders: `Engine/Animation`, `Engine/Animation/Tween`, `Engine/Utility/TweenUtil.cs`.

## Key types

| Type | What it does |
|---|---|
| `ITweenBackend` | `Move`, `Scale`, `Rotate`, `Fade`, `ColorTo`, `Value`, `Cancel`, `IsTweening` |
| `EasingTweenBackend` | The default backend, driven by the easing curves |
| `TweenUtil` | `TweenUtil.backend` and `TweenUtil.SetBackend(...)`, plus older helper calls |
| `TweenMeta` | Time, delay, ease and loop for one tween |
| `TransformTweenTarget` | Wraps a `GameObject` as a tween target |
| `TweenPresets`, `TweenPreset` | Named timings (`panel-show`, `panel-hide`, `dialog-show`, `dialog-hide`, `fade-in` and more) |
| `AnimationEasing` | The easing equations (`cubicEaseOut`, `quartEaseIn`, `sineEaseOut` and the rest) |

## Example

```csharp
using Engine.Animation;
using Engine.Utility;

ITweenBackend tw = TweenUtil.backend;
var target = new TransformTweenTarget(panel);
var meta = new TweenMeta { _time = .3f, _easeType = TweenEaseType.cubicEaseOut };

tw.Cancel(target);
tw.Move(target, new Vector3(0, 100, 0), meta);

TweenPreset show = TweenPresets.Get("panel-show");
```

## Notes

- Presets are seeded from design tokens (see [UI backends](ui.md)), so a game can retune every panel
  transition from its `tokens.json`.
- `TweenBackendTests` covers the default backend.
