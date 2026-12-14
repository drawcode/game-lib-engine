using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Engine.Editor.AppVariants {

    // One store app built out of a project that holds several (the retro set, the arches apps, the pets).
    public sealed class AppVariant {
        public string Id;            // stable key: the stamp, build folders, bundle id suffix. Never the store name.
        public string ProductName;   // what the home screen and the store show
        public string BundleId;      // iOS bundle id and Android application id
        public string IconPath;      // optional Texture2D asset path; the default icon while it builds
        public string[] Scenes;      // scenes in build order
        public string[] Defines;     // optional build-only scripting defines (never saved to the project)
    }

    public enum AppBuildTarget { iOS, Android, AndroidApk, WebGL, WebGPU, macOS }

    // Stamps a variant into the project, builds it, and puts every touched setting back, so the project file
    // never keeps whichever app built last (retro's BuildGames lesson) and a batch exit cannot drop the restore
    // (arches: settings are saved explicitly). Web builds pick their graphics APIs per target the way Dusk Synth
    // does: WebGL = GLES3 only, WebGPU = WebGPU with GLES3 fallback.
    //
    // Runtime side: Engine.Utility.AppVariantInfo.Id reads the stamp.
    public static class AppVariantBuild {

        public const string StampPath = "Assets/Resources/app_variant.txt";

        // Hosts hook signing, store keys, per-app splash and so on here; it runs after the stamp, before BuildPlayer.
        public static Action<AppVariant, AppBuildTarget> BeforeBuild;
        // Web template ("PROJECT:<name>"), or null for Unity's default.
        public static string WebTemplate;

        // Make `v` the app the Editor plays (and the one the next build gets), without building.
        public static void Stamp(AppVariant v) {
            Directory.CreateDirectory(Path.GetDirectoryName(StampPath));
            File.WriteAllText(StampPath, v.Id + "\n");
            AssetDatabase.ImportAsset(StampPath, ImportAssetOptions.ForceUpdate);
            PlayerSettings.productName = v.ProductName;
            foreach (NamedBuildTarget t in new[] { NamedBuildTarget.iOS, NamedBuildTarget.Android, NamedBuildTarget.Standalone, NamedBuildTarget.WebGL }) {
                PlayerSettings.SetApplicationIdentifier(t, v.BundleId);
            }
            Texture2D icon = string.IsNullOrEmpty(v.IconPath) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(v.IconPath);
            if (icon != null) {
                PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            }
            AssetDatabase.SaveAssets();
        }

        public static string StampedId() {
            return File.Exists(StampPath) ? File.ReadAllText(StampPath).Trim() : "";
        }

        public static string OutputPath(AppVariant v, AppBuildTarget t, string root = "Builds") {
            switch (t) {
                case AppBuildTarget.Android: return Path.Combine(root, "Android", v.Id, v.Id + ".aab");
                case AppBuildTarget.AndroidApk: return Path.Combine(root, "Android", v.Id, v.Id + ".apk");
                case AppBuildTarget.macOS: return Path.Combine(root, "macOS", v.Id, v.ProductName + ".app");
                default: return Path.Combine(root, t.ToString(), v.Id);
            }
        }

        public static BuildTarget UnityTarget(AppBuildTarget t) {
            switch (t) {
                case AppBuildTarget.iOS: return BuildTarget.iOS;
                case AppBuildTarget.Android:
                case AppBuildTarget.AndroidApk: return BuildTarget.Android;
                case AppBuildTarget.macOS: return BuildTarget.StandaloneOSX;
                default: return BuildTarget.WebGL;
            }
        }

        public static BuildReport Build(AppVariant v, AppBuildTarget t, string path = null, BuildOptions options = BuildOptions.None) {
            BuildTarget target = UnityTarget(t);
            // Switch first: URP strips per-target resources when a build starts on another target (Dusk Synth trap).
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(target), target);

            string prevStamp = File.Exists(StampPath) ? File.ReadAllText(StampPath) : null;
            string prevName = PlayerSettings.productName;
            var prevIds = new Dictionary<NamedBuildTarget, string>();
            foreach (NamedBuildTarget n in new[] { NamedBuildTarget.iOS, NamedBuildTarget.Android, NamedBuildTarget.Standalone, NamedBuildTarget.WebGL }) {
                prevIds[n] = PlayerSettings.GetApplicationIdentifier(n);
            }
            Texture2D[] prevIcons = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
            bool prevBundle = EditorUserBuildSettings.buildAppBundle;
            bool prevDefaultWebApis = PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.WebGL);
            GraphicsDeviceType[] prevWebApis = PlayerSettings.GetGraphicsAPIs(BuildTarget.WebGL);
            string prevTemplate = PlayerSettings.WebGL.template;

            path = path ?? OutputPath(v, t);
            BuildReport report;
            try {
                Stamp(v);
                if (target == BuildTarget.Android) {
                    EditorUserBuildSettings.buildAppBundle = t == AppBuildTarget.Android;
                }
                if (target == BuildTarget.WebGL) {
                    PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
                    PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, t == AppBuildTarget.WebGPU
                        ? new[] { GraphicsDeviceType.WebGPU, GraphicsDeviceType.OpenGLES3 }
                        : new[] { GraphicsDeviceType.OpenGLES3 });
                    PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
                    PlayerSettings.WebGL.decompressionFallback = true;
                    // Content-hashed names: a host can cache Build/ forever and never mix two builds' files.
                    PlayerSettings.WebGL.nameFilesAsHashes = true;
                    PlayerSettings.WebGL.threadsSupport = false;
                    if (!string.IsNullOrEmpty(WebTemplate)) {
                        PlayerSettings.WebGL.template = WebTemplate;
                    }
                }
                BeforeBuild?.Invoke(v, t);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                    scenes = v.Scenes,
                    target = target,
                    locationPathName = path,
                    options = options,
                    extraScriptingDefines = v.Defines,
                });
            }
            finally {
                if (prevStamp == null) {
                    AssetDatabase.DeleteAsset(StampPath);
                }
                else {
                    File.WriteAllText(StampPath, prevStamp);
                    AssetDatabase.ImportAsset(StampPath, ImportAssetOptions.ForceUpdate);
                }
                PlayerSettings.productName = prevName;
                foreach (KeyValuePair<NamedBuildTarget, string> kv in prevIds) {
                    PlayerSettings.SetApplicationIdentifier(kv.Key, kv.Value);
                }
                PlayerSettings.SetIcons(NamedBuildTarget.Unknown, prevIcons, IconKind.Any);
                EditorUserBuildSettings.buildAppBundle = prevBundle;
                PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, prevDefaultWebApis);
                PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, prevWebApis);
                PlayerSettings.WebGL.template = prevTemplate;
                AssetDatabase.SaveAssets();
            }
            Debug.Log("app variant: " + v.Id + " " + t + " " + report.summary.result + ", "
                + report.summary.totalSize / (1024 * 1024) + " MB, " + report.summary.totalErrors + " errors -> " + path);
            return report;
        }

        // `-name value` from the command line, or null.
        public static string Arg(string name) {
            string[] a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) {
                if (a[i] == name) {
                    return a[i + 1];
                }
            }
            return null;
        }

        public static AppBuildTarget ParseTarget(string s) {
            switch ((s ?? "").ToLowerInvariant()) {
                case "ios": return AppBuildTarget.iOS;
                case "android": case "aab": return AppBuildTarget.Android;
                case "apk": return AppBuildTarget.AndroidApk;
                case "webgl": return AppBuildTarget.WebGL;
                case "webgpu": case "web": return AppBuildTarget.WebGPU;
                case "macos": case "mac": return AppBuildTarget.macOS;
                default: throw new ArgumentException("unknown build target '" + s + "' (ios, android, apk, webgl, webgpu, macos)");
            }
        }

        // Batch entry for a host's own Cli(): build, and exit 1 on failure so scripts see it.
        public static void BuildAndExit(AppVariant v, AppBuildTarget t) {
            BuildReport r = Build(v, t);
            if (Application.isBatchMode) {
                EditorApplication.Exit(r.summary.result == BuildResult.Succeeded ? 0 : 1);
            }
        }
    }
}
