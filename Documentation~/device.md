<img src="images/area-device.svg" alt="Device and haptics" width="100%">

# Device and haptics

Typed haptic feedback, the native share sheet, and feature gates.

Files: `Engine/Utility/Haptics.cs`, `Engine/Plugins/iOS/GameLibEngineHaptics.mm`, `Engine/Social`,
`Engine/Utility/FeatureGates.cs`, `Engine/Utility/DeviceUtil.cs`.

## Haptics

`Haptics` plays typed feedback on iOS and Android and does nothing elsewhere.

```csharp
using Engine.Utility;

Haptics.Play(HapticKind.Heavy);
Haptics.Enabled = false;      // saved in PlayerPrefs "haptics_enabled", on by default
bool ok = Haptics.Supported;  // true on iOS and Android devices only
```

| Kind | Use it for |
|---|---|
| `Selection` | UI ticks |
| `Light` | Small pickups, bounces |
| `Medium` | Starts and notable events |
| `Heavy` | Collisions, being hit, death |
| `Success` | Big wins (level clear, new best, award) |
| `Warning` | Caution moments |
| `Failure` | Game over |

- Calls are rate limited per kind (Light and Selection 50 ms, Medium 80 ms, the others 120 ms), and a
  weaker kind right after a stronger one is dropped.
- With `USE_GAME_LIB_GAMES`, the profile's vibrate setting is honoured too. `DeviceUtil.Vibrate()` plays
  Heavy.
- **iOS** uses `GameLibEngineHaptics.mm` (UIKit feedback generators). **Android** uses the system
  `Vibrator` through `AndroidJavaObject`, with no Java plugin: predefined effects on API 29+, one-shot
  and waveform on 26 to 28, and plain `vibrate(ms)` below that.
- **Android permission.** Unity adds `android.permission.VIBRATE` only when `Handheld.Vibrate` is
  referenced in compiled code. The Android path in `Haptics.cs` references it (as the pre-26 and heavy
  fallback), so you do not need to edit the manifest. Do not strip that reference.
- **Tests.** `HapticsTests` swaps `Haptics.Backend` and `Haptics.Clock`. Call `Haptics.Reset()` to put
  the defaults back.

## Native share

`NativeShare.Share(NativeShareRequest)` opens the platform share sheet. `NativeShare.CaptureScreen`
grabs a screenshot to attach. On iOS a post-process step (`NativeSharePostProcess`) adds what the Xcode
project needs. `NativeShare.provider` can be replaced in tests.

## Feature gates

Named on/off switches for features that ship dark or get turned on piece by piece.

```csharp
// Resources/feature_gates.json
// { "gates": [ { "key": "new-hud", "on": true } ] }

FeatureGates.Load("feature_gates");
if (FeatureGates.IsOn("new-hud")) { /* ... */ }  // false unless the file or Set() says otherwise
FeatureGates.Set("new-hud", false);               // a runtime override wins over the file
```

Until a game calls `Load`, nothing is managed and `IsOn` returns the caller's default, so adding a gate
never changes existing behaviour. Reads are a dictionary lookup, so they are fine to call every frame.
