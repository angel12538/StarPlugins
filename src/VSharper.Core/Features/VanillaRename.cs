using static VSharper.Features.VanillaRename.Hooks;
using System.Collections.Generic;
using System.Xml.Linq;
using UnityEngine;
using HarmonyLib;
using System;

#pragma warning disable IDE0079
#pragma warning disable UNT0043
namespace VSharper.Features {
    public sealed class VanillaRename {
        /// <summary>
        /// Config - Shader - Rename rules
        /// </summary>
        internal static Dictionary<string, Dictionary<string, VanillaRename>> rules = 
            new Dictionary<string, Dictionary<string, VanillaRename>>();

        public enum PropertyType {
            Float,
            Color,
            Vector,
            Texture
        }

        public string shader;
        public Dictionary<PropertyType, Dictionary<int, int>> renames;

        public VanillaRename(XElement e) {
            if (e == null) throw new ArgumentNullException("Null element given in VanillaRename constructor!");

            shader = e.Attribute("Shader")?.Value;
            if (shader == null || shader == "")
                throw new ArgumentException("No Shader specified in VanillaRename node!");
            
            renames = new Dictionary<PropertyType, Dictionary<int, int>>();
            foreach (var r in e.Elements("Rename")) {
                string rawType = r.Attribute("Type")?.Value;
                if (rawType == null || rawType == "")
                    throw new ArgumentException($"No \"Type\" specified in Rename node for {shader}!");
                PropertyType type;
                try {
                    type = VSharper.EnumParser<PropertyType>(rawType);
                } catch {
                    throw new ArgumentException($"Invalid \"Type\" specified in Rename node for {shader}!");
                }

                string from_raw = r.Attribute("From")?.Value;
                if (from_raw == null || from_raw == "")
                    throw new ArgumentException($"No \"From\" specified in Rename node for {shader}!");
                int from = Shader.PropertyToID("_" + from_raw);
                
                string to_raw = r.Attribute("To")?.Value;
                if (to_raw == null || to_raw == "")
                    throw new ArgumentException($"No \"To\" specified in Rename node for {shader}!");
                int to = Shader.PropertyToID("_" + to_raw);
                
                if (renames.TryGetValue(type, out var tRs) && tRs.ContainsKey(from) && tRs[from] != to)
                    throw new ArgumentException($"Multiple renames specified from {from_raw} in VanillaRename for {shader}!");

                if (tRs != null)
                    tRs[from] = to;
                else
                    renames[type] = new Dictionary<int, int> { { from, to } };
            }
            if (renames.Count == 0)
                throw new ArgumentException($"No renames given in VanillaRename for {shader}!");
        }

        internal static void Patch(Harmony harmony) {
            harmony.PatchAll(typeof(Hooks));
            harmony.PatchAll(typeof(ChaControlPatchesTyped));
            harmony.PatchAll(typeof(ChaControlPatches));
            harmony.PatchAll(typeof(AsyncPatches));
        }

        internal static class Hooks {
            internal static int chaControlDepth = 0;

            [HarmonyPatch(typeof(CustomTextureCreate), "SetColor", typeof(string), typeof(Color))]
            [HarmonyPatch(typeof(CustomTextureCreate), "SetColor", typeof(int), typeof(Color))]
            [HarmonyPatch(typeof(CustomTextureCreate), "SetFloat", typeof(string), typeof(float))]
            [HarmonyPatch(typeof(CustomTextureCreate), "SetFloat", typeof(int), typeof(float))]
            [HarmonyPatch(typeof(CustomTextureCreate), "SetOffsetAndTilingDirect", typeof(string), typeof(float), typeof(float), typeof(float), typeof(float))]
            [HarmonyPatch(typeof(CustomTextureCreate), "SetOffsetAndTilingDirect", typeof(int), typeof(float), typeof(float), typeof(float), typeof(float))]
            [HarmonyPatch(typeof(CustomTextureCreate), "SetTexture", typeof(string), typeof(Texture))]
            [HarmonyPatch(typeof(CustomTextureCreate), "SetTexture", typeof(int), typeof(Texture))]
            [HarmonyPatch(typeof(CustomTextureCreate), "SetVector4", typeof(string), typeof(Vector4))]
            [HarmonyPatch(typeof(CustomTextureCreate), "SetVector4", typeof(int), typeof(Vector4))]
            [HarmonyPatch(typeof(ChaControl), "ChangeTexture", typeof(Material), typeof(ChaListDefine.CategoryNo), typeof(int), typeof(ChaListDefine.KeyType), typeof(ChaListDefine.KeyType), typeof(int), typeof(string))]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingEye", typeof(byte), typeof(bool), typeof(bool), typeof(bool))]
            internal static class ChaControlPatchesTyped {
                [HarmonyPrepare]
                private static void Prepare() {
                    ++chaControlDepth;
                }

                [HarmonyFinalizer]
                private static void Finalizer() {
                    --chaControlDepth;
                }
            }

#if KKS
            [HarmonyPatch(typeof(CustomTextureControl), "ChangeClothesBraNoAsync")]
            [HarmonyPatch(typeof(CustomTextureControl), "ChangeClothesTopNoAsync")]
            [HarmonyPatch(typeof(CustomTextureControl), "ChangeClothesTopPartsNoAsync")]
#endif
            [HarmonyPatch(typeof(CustomTextureControl), "SetNewCreateTexture")]
            [HarmonyPatch(typeof(ChaControl), "ChangeAccessoryColor")]
            [HarmonyPatch(typeof(ChaControl), "ChangeAlphaMask")]
            [HarmonyPatch(typeof(ChaControl), "ChangeCustomClothes")]
            [HarmonyPatch(typeof(ChaControl), "ChangeCustomEmblem")]
            [HarmonyPatch(typeof(ChaControl), "ChangeEyesPtn")]
            [HarmonyPatch(typeof(ChaControl), "ChangeGagEyesMaterial")]
            [HarmonyPatch(typeof(ChaControl), "ChangeHohoAkaRate")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingAreolaSize")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingBodyDetail")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingBodyDetailPower")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingCheekGlossPower")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingEyebrow")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingEyebrowColor")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingEyeHiDown")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingEyeHiDownColor")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingEyeHiUp")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingEyeHiUpColor")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingEyelineColor")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingEyelineDown")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingEyelineUp")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingEyeShadow")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingEyeShadowColor")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingEyeTilt")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingFaceDetail")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingFaceDetailPower")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingHairAcsColor")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingHairColor")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingHairGlossMask")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingHairOutlineColor")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingLip")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingLipColor")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingLipGlossPower")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingNailGlossPower")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingNip")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingNipColor")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingNipGlossPower")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingNose")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingSkinGlossPower")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingUnderhair")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingUnderhairColor")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSettingWhiteOfEye")]
            [HarmonyPatch(typeof(ChaControl), "ChangeSimpleBodyColor")]
            [HarmonyPatch(typeof(ChaControl), "CreateBodyTexture")]
            [HarmonyPatch(typeof(ChaControl), "CreateFaceTexture")]
            [HarmonyPatch(typeof(ChaControl), "HideEyeHighlight")]
            [HarmonyPatch(typeof(ChaControl), "InitBaseCustomTextureClothes")]
            [HarmonyPatch(typeof(ChaControl), "UpdateClothesSiru")]
            [HarmonyPatch(typeof(ChaControl), "UpdateEyelineShadowColor")]
            [HarmonyPatch(typeof(ChaControl), "UpdateSiru")]
            [HarmonyPatch(typeof(ChaControl), "VisibleAddBodyLine")]
            internal static class ChaControlPatches {
                [HarmonyPrepare]
                private static void Prepare() {
                    ++chaControlDepth;
                }

                [HarmonyFinalizer]
                private static void Finalizer() {
                    --chaControlDepth;
                }
            }

            [HarmonyPatch(typeof(ChaControl), "ChangeClothesTopAsync", MethodType.Enumerator)]
            [HarmonyPatch(typeof(ChaControl), "ChangeClothesTopPartsAsync", MethodType.Enumerator)]
#if KKS
            [HarmonyPatch(typeof(ChaControl), "ChangeClothesBraAsync", MethodType.Enumerator)]
            [HarmonyPatch(typeof(ChaControl), "ChangeClothesGlovesAsync", MethodType.Enumerator)]
#endif
            internal static class AsyncPatches {
                [HarmonyPrefix]
                private static void Prefix() {
                    ++chaControlDepth;
                }

                [HarmonyPostfix]
                private static void Postfix() {
                    --chaControlDepth;
                }
            }

            [HarmonyPrefix]
            [HarmonyPatch(typeof(Material), "SetFloat", typeof(int), typeof(float))]
            private static void MaterialBeforeSetFloat(Material __instance, ref int nameID) {
                if (chaControlDepth == 0) return;
                ReplaceSetTarget(__instance, PropertyType.Float, ref nameID);
            }

            [HarmonyPrefix]
            [HarmonyPatch(typeof(Material), "SetColor", typeof(int), typeof(Color))]
            private static void MaterialBeforeSetColor(Material __instance, ref int nameID) {
                if (chaControlDepth == 0) return;
                ReplaceSetTarget(__instance, PropertyType.Color, ref nameID);
            }

            [HarmonyPrefix]
            [HarmonyPatch(typeof(Material), "SetTexture", typeof(int), typeof(Texture))]
            [HarmonyPatch(typeof(Material), "SetTextureOffset", typeof(int), typeof(Vector2))]
            [HarmonyPatch(typeof(Material), "SetTextureScale", typeof(int), typeof(Vector2))]
            private static void MaterialBeforeSetTexture(Material __instance, ref int nameID) {
                if (chaControlDepth == 0) return;
                ReplaceSetTarget(__instance, PropertyType.Texture, ref nameID);
            }

            [HarmonyPrefix]
            [HarmonyPatch(typeof(Material), "SetVector", typeof(int), typeof(Vector4))]
            private static void MaterialBeforeSetVector(Material __instance, ref int nameID) {
                if (chaControlDepth == 0) return;
                ReplaceSetTarget(__instance, PropertyType.Vector, ref nameID);
            }

            private static void ReplaceSetTarget(Material mat, PropertyType type, ref int targetID) {
                foreach (var config in ConfigManager.ActiveRenames)
                    if (rules.TryGetValue(config, out var renameConfig))
                        if (renameConfig.TryGetValue(mat.shader.name, out var vanillaRename))
                            if (vanillaRename.renames.TryGetValue(type, out var renames))
                                if (renames.TryGetValue(targetID, out var newTarget)) {
                                    targetID = newTarget;
                                    break;
                                }
            }
        }
    }
}
