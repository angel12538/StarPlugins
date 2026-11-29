using static KK_Plugins.MaterialEditor.MaterialEditorCharaController;
using System.Collections.Generic;
using KK_Plugins.MaterialEditor;
using VSharper.Features;
using BepInEx.Bootstrap;
using MaterialEditorAPI;
using UnityEngine;
using HarmonyLib;

namespace VSharper {
    public static class HookPatch {
        internal static void Init() {
            Hooks.SetupHooks();
        }

        public static class Hooks {
            internal static bool inUI = false;
            private static Harmony harmony = null;

            internal static void SetupHooks() {
                harmony = Harmony.CreateAndPatchAll(typeof(Hooks));
                ConditionalHooks.SetupHooks();

                VanillaRename.Patch(harmony);
                Migration.Patch(harmony);
            }

            #region In-UI checks
            [HarmonyPrefix]
            [HarmonyPatch(typeof(Migration.Hooks), "ApplyCharaMigrationValues")]
            [HarmonyPatch(typeof(Migration.Hooks), "ApplySceneMigrationValues")]
            [HarmonyPatch(typeof(MEMaker), "SetMaterialKeywordProperty")]
            [HarmonyPatch(typeof(MEStudio), "SetMaterialKeywordProperty")]
            private static void MaterialEditorUIBeforeSetMaterialKeywordProperty() {
                inUI = true;
            }

            [HarmonyPostfix]
            [HarmonyPatch(typeof(Migration.Hooks), "ApplyCharaMigrationValues")]
            [HarmonyPatch(typeof(Migration.Hooks), "ApplySceneMigrationValues")]
            [HarmonyPatch(typeof(MEMaker), "SetMaterialKeywordProperty")]
            [HarmonyPatch(typeof(MEStudio), "SetMaterialKeywordProperty")]
            private static void MaterialEditorUIAfterSetMaterialKeywordProperty() {
                inUI = false;
            }

            [HarmonyPrefix]
            [HarmonyPatch(typeof(MEMaker), "RemoveMaterialKeywordProperty")]
            [HarmonyPatch(typeof(MEStudio), "RemoveMaterialKeywordProperty")]
            private static void MaterialEditorUIBeforeRemoveMaterialKeywordProperty() {
                inUI = true;
            }

            [HarmonyPostfix]
            [HarmonyPatch(typeof(MEMaker), "RemoveMaterialKeywordProperty")]
            [HarmonyPatch(typeof(MEStudio), "RemoveMaterialKeywordProperty")]
            private static void MaterialEditorUIAfterRemoveMaterialKeywordProperty() {
                inUI = false;
            }
            #endregion

            #region ALPHA/FRONT Automation
            // No-ALPHA/ALPHA render queues for each shader that supports render queue automation (Eye/EyeW do not)
            private static readonly Dictionary<string, KeyValuePair<int, int>> rqVals = new Dictionary<string, KeyValuePair<int, int>> {
                { "Starstorm/V#/Clothes", new KeyValuePair<int, int>(2450, 3040) },
                { "Starstorm/V#/Hair", new KeyValuePair<int, int>(2000, 2475) },
                { "Starstorm/V#/Item", new KeyValuePair<int, int>(2450, 3040) },
                { "Starstorm/V#/Skin", new KeyValuePair<int, int>(2350, 2475) }
            };
            // No-ALPHA/ALPHA property/valueOff/valueOn pairings for each shader
            private static readonly Dictionary<string, KeyValuePair<float, float>> floatVals = new Dictionary<string, KeyValuePair<float, float>> {
                { "OutlineOn", new KeyValuePair<float, float>(1, 0) },
                { "AlphaCutoff", new KeyValuePair<float, float>(0.5f, 0.1f) },
                { "AlphaZWrite", new KeyValuePair<float, float>(1, 0) },
                { "CullOption", new KeyValuePair<float, float>(0, 2) }
            };

            [HarmonyPostfix]
            [HarmonyPatch(typeof(MaterialEditorCharaController), "SetMaterialKeywordProperty")]
            [HarmonyPatch(typeof(MaterialEditorCharaController), "RemoveMaterialKeywordProperty")]
            private static void MaterialEditorCharaControllerAfterChangeMaterialKeywordProperty(MaterialEditorCharaController __instance, int slot, ObjectType objectType, Material material, string propertyName, GameObject go, bool setProperty = true) {
                if (!inUI) return;
                bool migrating = Migration.Hooks.migrating;
                if (!migrating && !VSharper.AutoALPHA.Value && !VSharper.AutoFRONT.Value) return;
                if (propertyName != "ALPHA" && propertyName != "FRONT") return;
                if (!rqVals.TryGetValue(material.shader.name, out var rqs)) return;
                
                bool alphaNow;
                if (setProperty) alphaNow = material.IsKeywordEnabled("_ALPHA");
                else alphaNow = __instance.GetMaterialKeywordPropertyValue(slot, objectType, material, "ALPHA", go) ?? false;

                bool frontNow;
                if (setProperty) frontNow = material.IsKeywordEnabled("_FRONT");
                else frontNow = __instance.GetMaterialKeywordPropertyValue(slot, objectType, material, "FRONT", go) ?? false;
                
                if ((migrating || VSharper.AutoFRONT.Value) && material.shader.name == "Starstorm/V#/Hair")
                    SetRQ(((migrating || VSharper.AutoALPHA.Value) && alphaNow) || frontNow, rqs.Key, rqs.Value);
                else
                    SetRQ(alphaNow, rqs.Key, rqs.Value);
                
                if ((migrating || VSharper.AutoALPHA.Value) && propertyName == "ALPHA")
                    foreach (var kvp in floatVals)
                        SetFloat(alphaNow, kvp.Key, kvp.Value.Key, kvp.Value.Value);
                
                if (!migrating)
                    if (KKAPI.Studio.StudioAPI.InsideStudio)
                        MEStudio.Instance.RefreshUI();
                    else
                        MEMaker.Instance.RefreshUI();

                void SetRQ(bool isKwSet, int rqOff, int rqOn) {
                    var rqProp = __instance.GetMaterialShaderRenderQueue(slot, objectType, material, go);
                    var rqOrig = __instance.GetMaterialShaderRenderQueueOriginal(slot, objectType, material, go);
                    var rqNow = rqProp ?? rqOrig ?? rqOn;
                    if (rqNow == rqOn || rqNow == rqOff)
                        __instance.SetMaterialShaderRenderQueue(slot, objectType, material, isKwSet ? rqOn : rqOff, go, setProperty);
                }

                void SetFloat(bool isKwSet, string prop, float off, float on) {
                    var valProp = __instance.GetMaterialFloatPropertyValue(slot, objectType, material, prop, go);
                    var valOrig = __instance.GetMaterialFloatPropertyValueOriginal(slot, objectType, material, prop, go);
                    var valNow = valProp ?? valOrig ?? on;
                    if (Mathf.Abs(valNow - on) <= 1E-05 || Mathf.Abs(valNow - off) <= 1E-05)
                        __instance.SetMaterialFloatProperty(slot, objectType, material, prop, isKwSet ? on : off, go, setProperty);
                }
            }

            [HarmonyPostfix]
            [HarmonyPatch(typeof(SceneController), "SetMaterialKeywordProperty")]
            [HarmonyPatch(typeof(SceneController), "RemoveMaterialKeywordProperty")]
            private static void SceneControllerAfterChangeMaterialKeywordProperty(SceneController __instance, int id, Material material, string propertyName, bool setProperty = true) {
                if (!inUI) return;
                if (!VSharper.AutoALPHA.Value && !VSharper.AutoFRONT.Value) return;
                if (propertyName != "ALPHA" && propertyName != "FRONT") return;
                if (!rqVals.TryGetValue(material.shader.name, out var rqs)) return;

                bool alphaNow;
                if (setProperty) alphaNow = material.IsKeywordEnabled("_ALPHA");
                else alphaNow = __instance.GetMaterialKeywordPropertyValue(id, material, "ALPHA") ?? false;

                bool frontNow;
                if (setProperty) frontNow = material.IsKeywordEnabled("_FRONT");
                else frontNow = __instance.GetMaterialKeywordPropertyValue(id, material, "FRONT") ?? false;

                if (VSharper.AutoFRONT.Value && material.shader.name == "Starstorm/V#/Hair")
                    SetRQ((VSharper.AutoALPHA.Value && alphaNow) || frontNow, rqs.Key, rqs.Value);
                else
                    SetRQ(alphaNow, rqs.Key, rqs.Value);

                if (VSharper.AutoALPHA.Value && propertyName == "ALPHA")
                    foreach (var kvp in floatVals)
                        SetFloat(alphaNow, kvp.Key, kvp.Value.Key, kvp.Value.Value);

                if (!Migration.Hooks.migrating)
                    MEStudio.Instance.RefreshUI();

                void SetRQ(bool isKwSet, int rqOff, int rqOn) {
                    var rqProp = __instance.GetMaterialShaderRenderQueue(id, material);
                    var rqOrig = __instance.GetMaterialShaderRenderQueueOriginal(id, material);
                    var rqNow = rqProp ?? rqOrig ?? rqOn;
                    if (rqNow == rqOn || rqNow == rqOff)
                        __instance.SetMaterialShaderRenderQueue(id, material, isKwSet ? rqOn : rqOff, setProperty);
                }

                void SetFloat(bool isKwSet, string prop, float off, float on) {
                    var valProp = __instance.GetMaterialFloatPropertyValue(id, material, prop);
                    var valOrig = __instance.GetMaterialFloatPropertyValueOriginal(id, material, prop);
                    var valNow = valProp ?? valOrig ?? on;
                    if (Mathf.Abs(valNow - on) <= 1E-05 || Mathf.Abs(valNow - off) <= 1E-05)
                        __instance.SetMaterialFloatProperty(id, material, prop, isKwSet ? on : off, setProperty);
                }
            }
            #endregion

            #region Vanilla Fixes
            [HarmonyPrefix]
            [HarmonyPatch(typeof(MaterialAPI), "SetFloat")]
            private static bool MaterialAPIAfterSetFloat(GameObject gameObject, string materialName, string propertyName, float value, ref bool __result) {
                if (propertyName != "rotation" && propertyName != "IrisRotation")
                    return true;
                if (materialName != "cf_m_hitomi_00")
                    return true;

                __result = false;
                foreach (var rend in MaterialAPI.GetRendererList(gameObject))
                    foreach (var mat in MaterialAPI.GetMaterials(gameObject, rend)) {
                        if (mat.NameFormatted() != materialName)
                            continue;
                        if (!mat.HasProperty("_" + propertyName))
                            continue;
                        if (rend.NameFormatted() == "cf_Ohitomi_L02") {
                            mat.SetFloat("_" + propertyName, value);
                        } else {
                            mat.SetFloat("_" + propertyName, -value);
                        }
                        __result = true;
                    }
                return false;
            }
            #endregion

            private static class ConditionalHooks {
                public static void SetupHooks() {
                    if (harmony == null) return;
                    if (Chainloader.PluginInfos.ContainsKey("starstorm.massshadereditor")) {
                        harmony.PatchAll(typeof(MSEHooks));
                    }
                }

                private static class MSEHooks {
                    [HarmonyPrefix]
                    // [HarmonyPatch(typeof(MassShaderEditor.Koikatu.MassShaderEditor), "SetCharaProperties", typeof(MaterialEditorCharaController), typeof(OCIChar), typeof(int), typeof(ObjectType), typeof(float), typeof(Predicate<Material>), typeof(Predicate<Renderer>))]
                    [HarmonyPatch(typeof(MassShaderEditor.Koikatu.MassShaderEditor), "WindowFunction")]
                    private static void MSEBeforeWindowFunction() {
                        inUI = true;
                    }

                    [HarmonyPostfix]
                    // [HarmonyPatch(typeof(MassShaderEditor.Koikatu.MassShaderEditor), "SetCharaProperties", typeof(MaterialEditorCharaController), typeof(OCIChar), typeof(int), typeof(ObjectType), typeof(float), typeof(Predicate<Material>), typeof(Predicate<Renderer>))]
                    [HarmonyPatch(typeof(MassShaderEditor.Koikatu.MassShaderEditor), "WindowFunction")]
                    private static void MSEAfterWindowFunction() {
                        inUI = false;
                    }
                }
            }
        }
    }
}
