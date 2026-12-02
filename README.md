game-lib-engine
===============

Unity C# game lib scripts.

Haptics
-------

`Engine/Utility/Haptics.cs` plays typed haptic feedback on iOS and Android and is a no-op elsewhere.

    Haptics.Play(HapticKind.Heavy);
    Haptics.Enabled = false;   // persisted in PlayerPrefs "haptics_enabled", default on
    bool ok = Haptics.Supported; // true on iOS/Android devices only

Kinds:

- Selection: UI ticks.
- Light: small pickups, bounces.
- Medium: starts and notable events.
- Heavy: collisions, being hit, death, getting fragged.
- Success: big wins (level clear, new best, award).
- Warning: caution moments.
- Failure: game over.

Calls are rate limited per kind (Light/Selection 50 ms, Medium 80 ms, others 120 ms), and a weaker kind right after a stronger one is dropped. With `USE_GAME_LIB_GAMES` the profile vibrate setting is also honoured. `DeviceUtil.Vibrate()` plays Heavy, and `UnityHost.Vibrate("haptic.light")` maps the haptics record keys to kinds.

iOS uses `Engine/Plugins/iOS/GameLibEngineHaptics.mm` (UIKit feedback generators). Android uses the system Vibrator through AndroidJavaObject (no Java plugin): predefined effects on API 29+, one-shot/waveform on 26-28, plain `vibrate(ms)` below.

Android VIBRATE permission: Unity only adds `android.permission.VIBRATE` to the manifest when `Handheld.Vibrate` is referenced in compiled code. The Android path in `Haptics.cs` references it (pre-26 and heavy fallback), so no manual manifest edit is needed. Do not strip that reference.

Tests: `Tests/Editor/HapticsTests.cs` swaps `Haptics.Backend` and `Haptics.Clock`; call `Haptics.Reset()` to restore defaults.
