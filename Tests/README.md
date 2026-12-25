# Tests

NUnit EditMode tests for the newer modules. There is no test assembly definition: the files sit in an
`Editor` folder, so they compile into your project's Editor assembly when the lib is under `Assets/`.

Run them in **Window > General > Test Runner > EditMode**, or in batch mode:

```
Unity -batchmode -projectPath <your project> -runTests -testPlatform EditMode -testResults results.xml
```

| File | Covers |
|---|---|
| `HapticsTests` | Kinds, ranks, rate limits, pattern parsing (with a fake backend and clock) |
| `DeviceInputServerTests` | The input server's launch value, request line, who is answered, bad input and a game's own paths (needs the Input System package) |
| `GameLocalizationTests` | Locale selection and lookups |
| `GameProfileTrackingTests` | Profile tracking |
| `GameObjectComponentLookupTests` | Component lookup helpers |
| `TweenBackendTests` | The default easing tween backend |
| `UIBackendTests` | `UIPlatform` dispatch and the backends (some need `USE_UI_TOOLKIT`) |
| `UITokensTests` | Design token loading and defaults |
| `UIRenderStageBindingTests`, `UIRenderStageLightTests` | UI render stage |

`ToolkitTestPanel` is a helper used by the UI Toolkit tests.
