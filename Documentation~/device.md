<img src="images/area-device.svg" alt="Device and haptics" width="100%">

# Device and haptics

Typed haptic feedback, the native share sheet, feature gates, and an input server for scripted device tests.

Files: `Engine/Utility/Haptics.cs`, `Engine/Plugins/iOS/GameLibEngineHaptics.mm`, `Engine/Social`,
`Engine/Utility/FeatureGates.cs`, `Engine/Utility/DeviceUtil.cs`, `Engine/DeviceInput`.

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

## Device input server

`DeviceInputServer` lets a script drive a running build: a small HTTP server on the device's loopback that
puts taps and swipes into the Input System. It works the same on a phone, with the port forwarded over USB,
and on a desktop, so a test pass needs no host-side touch tooling. It needs the Input System package.

It is off unless the launch asks for it, and it compiles only in the Editor, in development builds and with
the `DEVICE_INPUT_SERVER` define. Do not set that define for a store build.

| Platform | Ask for it with |
|---|---|
| iOS, desktop | environment variable `DEVICE_INPUT_SERVER=1` (port 11010), or the port |
| Android | string intent extra `DEVICE_INPUT_SERVER`, same values |

```
DEVICE_INPUT_SERVER=1 ./MyGame.app/Contents/MacOS/MyGame
curl 'http://127.0.0.1:11010/tap?x=0.5&y=0.9'
```

| Path | Does |
|---|---|
| `/info` | Render size, and the soft keyboard's state and area |
| `/tap?x&y[&ms]` | One touch, held for `ms` (default 60) |
| `/swipe?x1&y1&x2&y2[&ms]` | A press, a move per frame along the line, and a lift at `ms` (default 300) |

While the server runs, the game keeps running when its window loses focus, so a script can work behind other
windows. If another program already holds the port, the log says so once and the server keeps trying. Pass a free port
instead of `1`.

Coordinates are 0 to 1 from the top-left. Replies are JSON, `{"ok":true}` or `{"ok":false,"error":"..."}`,
and arrive when the action is over.

Only scripts are answered. A web page open on the same machine can reach the loopback as well, so a request with an
`Origin`, a `Referer`, a `Sec-Fetch-Site` other than `none`, or a `Host` that is not `127.0.0.1`, `localhost` or `[::1]`
(any port) gets an error and does nothing. `curl`, Python and an address typed into a browser work as they are. A gesture
takes at most 30 s, a request has 5 s to arrive, and at most 16 are open at once.

A game can answer paths of its own, for example to set up a scene before the taps:

```csharp
using Engine.DeviceInput;

if (DeviceInputServer.Running)
    DeviceInputServer.Handle("/cmd", query => MyDebugCommands.Run(query["run"]));  // main thread, returns JSON
```
