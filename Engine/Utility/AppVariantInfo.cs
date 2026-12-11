using UnityEngine;

namespace Engine.Utility {

    // Which app of a multi-app project is running. The editor build stamps the id into
    // Resources/app_variant.txt (Engine.Editor.AppVariants.AppVariantBuild); the project keeps the
    // Editor's preview app there between builds.
    public static class AppVariantInfo {

        public const string Resource = "app_variant";

        private static string id;

        // The stamped id, or `fallback` when the project has none.
        public static string Id(string fallback = "") {
            if (id == null) {
                TextAsset t = Resources.Load<TextAsset>(Resource);
                id = t != null ? t.text.Trim() : "";
            }
            return id.Length > 0 ? id : fallback;
        }

        // Tests and editor tools only.
        public static void Override(string value) {
            id = value;
        }
    }
}
