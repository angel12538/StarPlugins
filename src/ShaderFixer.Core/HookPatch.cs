using static MaterialEditorAPI.MaterialAPI;
using System.Collections.Generic;
using System.Collections;
using MaterialEditorAPI;
using System.Linq;
using UnityEngine;
using HarmonyLib;

namespace ShaderFixer {
    public static class HookPatch {
        internal static void Init() {
            HookPatch.Hooks.SetupHooks();
        }

        internal static void Deactivate() {
            HookPatch.Hooks.UnregisterHooks();
        }

        public static string NameFormatted(this Material go) => go == null ? "" : go.name.Replace("(Instance)", "").Replace(" Instance", "").Trim();

        private static class Hooks {
            private static Harmony _harmony;
            private static bool isCoroutine = false;
            private static int fixCount = 0;
            private static Texture2D flatNormal = null;
            private static Dictionary<string, Texture2D> samplerTexes;

            // Setup Harmony and patch methods
            public static void SetupHooks() {
                _harmony = Harmony.CreateAndPatchAll(typeof(HookPatch.Hooks), null);

                // Setup flat normal texture once
                flatNormal = new Texture2D(1, 1, TextureFormat.RGBAFloat, false);
                flatNormal.SetPixel(0, 0, new Color(1f, 0.5f, 0.5f, 0.5f));
                flatNormal.Apply();

                // Setup samplerstate defaults
                samplerTexes = new Dictionary<string, Texture2D>();
                for (int filter = 0; filter < 3; filter++) {
                    for (int wrap = 0; wrap < 2; wrap++) {
                        Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                        tex.SetPixel(0, 0, Color.clear);
                        string key = "";

                        switch (filter) {
                            case 0:
                                key += "_point";
                                tex.filterMode = FilterMode.Point;
                                break;
                            case 1:
                                key += "_bilinear";
                                tex.filterMode = FilterMode.Bilinear;
                                break;
                            case 2:
                                key += "_trilinear";
                                tex.filterMode = FilterMode.Trilinear;
                                break;
                        }

                        switch (wrap) {
                            case 0:
                                key += "_clamp";
                                tex.wrapMode = TextureWrapMode.Clamp;
                                break;
                            case 1:
                                key += "_repeat";
                                tex.wrapMode = TextureWrapMode.Repeat;
                                break;
                        }

                        tex.Apply();
                        samplerTexes[key] = tex;
                    }
                }
            }

            // Disable Harmony patches of this plugin
            public static void UnregisterHooks() {
                _harmony.UnpatchSelf();
            }

            // Trigger for Studio AND Maker, all ME Shader swaps coalesce into this function
            [HarmonyPostfix]
            [HarmonyPatch(typeof(MaterialAPI), "SetShader")]
            private static void MaterialAPIAfterSetShader(GameObject gameObject, string materialName, string shaderName) {
                // No-op on empty shader name
                if (shaderName == null) return;

                // Construct list of normalised filters from current filter settings
                List<string> filters = ShaderFixer.Filter.Value.Split(',').Select(f => f.ToLower().Trim()).ToList();

                // Check the shader name against the list of filters
                bool found = false;
                foreach (string filter in filters) {
                    if (filter.Length == 0) continue;
                    if (filter[0] == '-') {
                        if (shaderName.ToLower().Contains(filter.Replace("-", "").Trim())) 
                            break;
                    } else {
                        if (shaderName.ToLower().Contains(filter)) {
                            found = true;
                            break;
                        }
                    }
                }

                // Construct list of property names to check for
                List<string> props = ShaderFixer.Properties.Value.Split(',').Select(p => p.Trim().TrimStart('_')).ToList();

                // Set texture on matching properties
                foreach (var rend in GetRendererList(gameObject)) {
                    foreach (var mat in GetMaterials(gameObject, rend).Where((m) => m.NameFormatted() == materialName)) {
                        if (found) {
                            foreach (var prop in props) {
                                if (mat.HasProperty("_" + prop)) {
                                    Texture currentTex = mat.GetTexture("_" + prop);
                                    if (currentTex == null) {
                                        if (!isCoroutine && ShaderFixer.Instance != null) ShaderFixer.Instance.StartCoroutine(LogCoroutine());
                                        fixCount++;
                                        mat.SetTexture("_" + prop, flatNormal);
                                    }
                                }
                            }
                        }

                        foreach (var kvp in samplerTexes) {
                            if (mat.HasProperty(kvp.Key)) {
                                mat.SetTexture(kvp.Key, kvp.Value);
                            }
                        }
                    }
                }
            }

            private static IEnumerator LogCoroutine() {
                isCoroutine = true;
                Log.Info("Found matching shader and property, fixing...");
                int frames = 0;
                while (frames < 30) {
                    yield return KKAPI.Utilities.CoroutineUtils.WaitForEndOfFrame;
                    frames++;
                }
                Log.Info($"Default normal maps fixed: {fixCount}");
                fixCount = 0;
                isCoroutine = false;
            }
        }
    }
}
