using System;

using UnityEngine;

namespace Engine.Utility {

    public enum HapticKind {
        Selection,  // UI ticks
        Light,      // small pickups, bounces
        Medium,     // starts, notable events
        Heavy,      // collisions, being hit, death, getting fragged
        Success,    // big wins: level clear, new best, award
        Warning,
        Failure     // game over
    }

    // Typed haptic feedback. Safe to call from anywhere on any platform; it is a no-op where
    // haptics are unavailable. Bursts are rate limited so they cannot become a continuous buzz.
    public static class Haptics {

        public const string EnabledKey = "haptics_enabled";

        // Swap in tests to record calls. The default plays on the platform implementation.
        public static Action<HapticKind> Backend = PlatformHaptics.Play;

        // Injectable clock in seconds, independent of Time.timeScale.
        public static Func<float> Clock = DefaultClock;

        private static bool enabledLoaded;
        private static bool enabled = true;

        private static bool hasLast;
        private static float lastTime;
        private static HapticKind lastKind;

        public static bool Enabled {
            get {
                if (!enabledLoaded) {
                    enabled = PlayerPrefs.GetInt(EnabledKey, 1) != 0;
                    enabledLoaded = true;
                }
                return enabled;
            }
            set {
                enabled = value;
                enabledLoaded = true;
                PlayerPrefs.SetInt(EnabledKey, value ? 1 : 0);
            }
        }

        // True on iOS/Android devices, false in the Editor, desktop and WebGL.
        public static bool Supported {
            get {
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        public static void Play(HapticKind kind) {
            if (!Enabled) {
                return;
            }

#if USE_GAME_LIB_GAMES
            if (!GameProfiles.Current.GetControlVibrate()) {
                return;
            }
#endif

            float now = Clock();
            if (hasLast) {
                float elapsed = now - lastTime;
                // Clock went backwards (reset): treat as a fresh window.
                if (elapsed >= 0f) {
                    // The last pulse's interval is the window. Inside it an equal or weaker event
                    // is dropped; a stronger one breaks through (a hit right after a tick still
                    // lands). Ranks are finite, so a burst stays bounded.
                    if (elapsed < MinInterval(lastKind) && Rank(kind) <= Rank(lastKind)) {
                        return;
                    }
                }
            }

            hasLast = true;
            lastTime = now;
            lastKind = kind;

            Action<HapticKind> backend = Backend;
            if (backend != null) {
                backend(kind);
            }
        }

        // Restores defaults and forgets rate limit history and the cached Enabled value.
        public static void Reset() {
            Backend = PlatformHaptics.Play;
            Clock = DefaultClock;
            enabledLoaded = false;
            enabled = true;
            hasLast = false;
        }

        public static float MinInterval(HapticKind kind) {
            switch (kind) {
                case HapticKind.Selection:
                case HapticKind.Light:
                    return 0.05f;
                case HapticKind.Medium:
                    return 0.08f;
                default:
                    return 0.12f;
            }
        }

        public static int Rank(HapticKind kind) {
            switch (kind) {
                case HapticKind.Selection: return 0;
                case HapticKind.Light: return 1;
                case HapticKind.Medium: return 2;
                case HapticKind.Warning: return 3;
                case HapticKind.Heavy: return 4;
                default: return 5; // Success, Failure
            }
        }

        // Maps a haptics record key ("haptic.light") or bare word ("light") to a kind.
        // Unknown or empty -> Medium.
        public static HapticKind ParsePattern(string pattern) {
            if (string.IsNullOrEmpty(pattern)) {
                return HapticKind.Medium;
            }
            string key = pattern.Trim().ToLowerInvariant();
            if (key.StartsWith("haptic.", StringComparison.Ordinal)) {
                key = key.Substring("haptic.".Length);
            }
            switch (key) {
                case "selection": return HapticKind.Selection;
                case "light": return HapticKind.Light;
                case "medium": return HapticKind.Medium;
                case "heavy": return HapticKind.Heavy;
                case "success": return HapticKind.Success;
                case "warning": return HapticKind.Warning;
                case "failure": return HapticKind.Failure;
                default: return HapticKind.Medium;
            }
        }

        private static float DefaultClock() {
            return Time.realtimeSinceStartup;
        }
    }

    // Platform implementation behind the default Haptics.Backend.
    internal static class PlatformHaptics {

#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern int GameLibEngineHapticsSupported();

        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern void GameLibEngineHapticsSelection();

        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern void GameLibEngineHapticsImpact(int style);

        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern void GameLibEngineHapticsNotification(int type);

        private static bool iosChecked;
        private static bool iosNative;

        public static void Play(HapticKind kind) {
            if (!iosChecked) {
                iosChecked = true;
                try {
                    iosNative = GameLibEngineHapticsSupported() != 0;
                }
                catch (Exception) {
                    iosNative = false;
                }
            }

            if (!iosNative) {
                if (kind == HapticKind.Heavy || kind == HapticKind.Failure) {
                    Handheld.Vibrate();
                }
                return;
            }

            try {
                switch (kind) {
                    case HapticKind.Selection: GameLibEngineHapticsSelection(); break;
                    case HapticKind.Light: GameLibEngineHapticsImpact(0); break;
                    case HapticKind.Medium: GameLibEngineHapticsImpact(1); break;
                    case HapticKind.Heavy: GameLibEngineHapticsImpact(2); break;
                    case HapticKind.Success: GameLibEngineHapticsNotification(0); break;
                    case HapticKind.Warning: GameLibEngineHapticsNotification(1); break;
                    case HapticKind.Failure: GameLibEngineHapticsNotification(2); break;
                }
            }
            catch (Exception) {
                iosNative = false;
            }
        }

#elif UNITY_ANDROID && !UNITY_EDITOR
        private const int EffectClick = 0;
        private const int EffectDoubleClick = 1;
        private const int EffectTick = 2;
        private const int EffectHeavyClick = 5;

        private static bool androidReady;
        private static bool androidFailed;
        private static int sdk;
        private static AndroidJavaObject vibrator;
        private static AndroidJavaClass effectClass;

        private static void AndroidInit() {
            androidReady = true;
            try {
                using (AndroidJavaClass version = new AndroidJavaClass("android.os.Build$VERSION"))
                using (AndroidJavaClass player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity")) {
                    sdk = version.GetStatic<int>("SDK_INT");
                    if (sdk >= 31) {
                        using (AndroidJavaObject manager = activity.Call<AndroidJavaObject>("getSystemService", "vibrator_manager")) {
                            vibrator = manager.Call<AndroidJavaObject>("getDefaultVibrator");
                        }
                    }
                    else {
                        vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                    }
                }
                if (vibrator == null || !vibrator.Call<bool>("hasVibrator")) {
                    androidFailed = true;
                    return;
                }
                if (sdk >= 26) {
                    effectClass = new AndroidJavaClass("android.os.VibrationEffect");
                }
            }
            catch (Exception) {
                androidFailed = true;
            }
        }

        public static void Play(HapticKind kind) {
            if (!androidReady) {
                AndroidInit();
            }
            if (androidFailed) {
                return;
            }

            try {
                if (sdk >= 29) {
                    int id;
                    switch (kind) {
                        case HapticKind.Selection:
                        case HapticKind.Light:
                            id = EffectTick;
                            break;
                        case HapticKind.Medium:
                            id = EffectClick;
                            break;
                        case HapticKind.Heavy:
                            id = EffectHeavyClick;
                            break;
                        default:
                            id = EffectDoubleClick;
                            break;
                    }
                    using (AndroidJavaObject effect = effectClass.CallStatic<AndroidJavaObject>("createPredefined", id)) {
                        vibrator.Call("vibrate", effect);
                    }
                }
                else if (sdk >= 26) {
                    using (AndroidJavaObject effect = CreateLegacyEffect(kind)) {
                        vibrator.Call("vibrate", effect);
                    }
                }
                else {
                    // Referencing Handheld.Vibrate in compiled code is what makes Unity add
                    // android.permission.VIBRATE to the manifest. The Vibrator service calls
                    // above need that permission, so this reference must stay in the Android path.
                    if (kind == HapticKind.Heavy || kind == HapticKind.Failure) {
                        Handheld.Vibrate();
                    }
                    else {
                        vibrator.Call("vibrate", (long)LegacyMillis(kind));
                    }
                }
            }
            catch (Exception) {
                androidFailed = true;
            }
        }

        private static int LegacyMillis(HapticKind kind) {
            switch (kind) {
                case HapticKind.Selection:
                case HapticKind.Light:
                    return 10;
                case HapticKind.Medium:
                    return 20;
                default:
                    return 40;
            }
        }

        // API 26-28: createOneShot(ms, amplitude) or a two pulse waveform.
        private static AndroidJavaObject CreateLegacyEffect(HapticKind kind) {
            switch (kind) {
                case HapticKind.Selection:
                case HapticKind.Light:
                    return effectClass.CallStatic<AndroidJavaObject>("createOneShot", 10L, 60);
                case HapticKind.Medium:
                    return effectClass.CallStatic<AndroidJavaObject>("createOneShot", 20L, 140);
                case HapticKind.Heavy:
                    return effectClass.CallStatic<AndroidJavaObject>("createOneShot", 40L, 255);
                case HapticKind.Failure:
                    return effectClass.CallStatic<AndroidJavaObject>("createWaveform",
                        new long[] { 0, 40, 60, 40 }, new int[] { 0, 255, 0, 255 }, -1);
                default: // Success, Warning
                    return effectClass.CallStatic<AndroidJavaObject>("createWaveform",
                        new long[] { 0, 15, 50, 25 }, new int[] { 0, 140, 0, 200 }, -1);
            }
        }

#else
        public static void Play(HapticKind kind) {
            // Editor, desktop and WebGL: nothing to play.
        }
#endif
    }
}
