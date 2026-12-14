<img src="images/area-ui.svg" alt="UI backends" width="100%">

# UI backends

Game code talks to one interface, `IUIBackend`, and a backend does the work. Two backends can be live
at the same time (for example legacy screens and UI Toolkit screens in one frame), and `UIPlatform`
sends each call to whichever backend owns the object.

Folders: `Engine/UI`, `Engine/UI/Backends`, `Engine/UI/Bitty`.

## Key types

| Type | What it does |
|---|---|
| `IUIBackend` | The contract: resolve a child by name, set labels, wire buttons, show and hide, and more |
| `UIPlatform` | Registers backends. `For(obj)` returns the backend that handles an object, and `viewBackend` is the one that builds new screens |
| `UIRef` | A handle to a native UI object (`GameObject` or `VisualElement`), so game code does not name either |
| `UIToolkitBackend`, `UIToolkitHost` | The UI Toolkit backend. One `PanelSettings` is shared, and each panel loads and unloads with its own `PanelRenderer` |
| `NGUIBackend` | The legacy backend, compiled only with `USE_UI_NGUI_2_7` or `USE_UI_NGUI_3` |
| `UITokens`, `UITokensLoader` | Design tokens (palette, sizes, fonts, motion) loaded from a `tokens.json`, with built-in defaults |
| `BittyParser`, `BittyNode`, `BittyToolkitBuilder` | Bitty: a small JSON view schema parsed into a node tree, which the builder turns into UI Toolkit elements |
| `UIRenderStage` | Renders a 3D object into a UI texture |

## Example

```csharp
using Engine.UI;

UIRef root = UIRef.Of(screenGameObject);
IUIBackend ui = UIPlatform.For(root);

UIRef score = ui.Resolve(root, "ScoreLabel");
ui.SetLabelValue(score, "42");
ui.SetButtonHandlerClick(ui.Resolve(root, "PlayButton"), () => StartRound());
ui.Show(root);
```

## Notes

- Only files in `Engine/UI/Backends` name `UnityEngine.UIElements`. The rest of the UI code stays
  backend-free, which keeps a third backend possible.
- `Engine.UI.Bitty.Core` has no engine references, so the parser runs in plain .NET and in tests.
  `Core/vectors~/` is a small .NET console project for checking it outside Unity.
- Token motion entries become `TweenPresets` (see [Tweens and easing](motion.md)), so changing a
  transition's timing is a data edit.
- `UIBackendTests`, `UITokensTests` and the `UIRenderStage*Tests` in `Tests/Editor` cover this area.
