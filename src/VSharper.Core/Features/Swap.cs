using static KK_Plugins.MaterialEditor.MaterialEditorCharaController;
using static MaterialEditorAPI.MaterialAPI;
using System.Collections.Generic;
using KK_Plugins.MaterialEditor;
using System.Xml.Linq;
using KKAPI.Studio;
using System.Linq;
using UnityEngine;
using System;
using Studio;

namespace VSharper.Features {
    public sealed class Swap {
        internal static readonly Dictionary<string, Swap> swapConfigs = new Dictionary<string, Swap>();
        public static Swap ActiveSwap {
            get {
                if (swapConfigs.TryGetValue(VSharper.ActiveConfName?.Value, out Swap activeSwap)) {
                    return activeSwap;
                }
                return null;
            }
        }
        private static bool isSwappingSelected = false;
        
        public string Name { get; set; }
        /// <summary>
        /// From -> Rules
        /// </summary>
        public Dictionary<string, List<SwapRule>> Rules { get; set; } = new Dictionary<string, List<SwapRule>>();
        public bool PreserveRQ { get; set; } = true;

        public Swap(XElement root) {
            if (root == null) throw new ArgumentNullException("Null element given in Swap constructor!");

            Name = root.Attribute("Name")?.Value;
            if (Name == null || Name == "")
                throw new ArgumentException($"No \"Name\" specified in Swap node!");
            if (Name == "None")
                throw new ArgumentException("Cannot name Swap node as 'None'!");
            string rawPreseve = root.Attribute("PreserveRQ")?.Value;
            if (rawPreseve != null && bool.TryParse(rawPreseve.ToLower(), out bool res))
                PreserveRQ = res;

            string from, to, exR, exM, incR, incM;
            var propertyElements = root.Elements("Rule");
            if (propertyElements != null) {
                foreach (var rule in propertyElements) { 
                    from = rule.Attribute("From")?.Value;
                    if (from == null || from == "")
                        throw new ArgumentException($"No \"From\" specified in Swap Rule node!");
                    to = rule.Attribute("To")?.Value;
                    if (to == null || to == "")
                        throw new ArgumentException($"No \"To\" specified in Swap Rule node!");
                    
                    exR = rule.Attribute("ExludeRenderers")?.Value;
                    exR = exR == "" ? null : exR;
                    exM = rule.Attribute("ExludeMaterials")?.Value;
                    exM = exM == "" ? null : exM;
                    incR = rule.Attribute("IncludeRenderers")?.Value;
                    incR = incR == "" ? null : incR;
                    incM = rule.Attribute("IncludeMaterials")?.Value;
                    incM = incM == "" ? null : incM;

                    if (!Rules.ContainsKey(from))
                        Rules[from] = new List<SwapRule>();
                    Rules[from].Add(new SwapRule(from, to, exR, exM, incR, incM));
                }
            }

            if (Rules.Count == 0)
                throw new ArgumentException($"No Rule nodes given in Swap configuration '{Name}'!");
        }

        public static void SwapChara(ChaControl chaCtrl, Swap swap) {
            var ctrl = chaCtrl.GetController();
            int? rq;
            int limit;
            GameObject go;
            string replacement;
            
            foreach (ObjectType type in Enum.GetValues(typeof(ObjectType))) {
                limit = 1;
                if (type == ObjectType.Hair) limit = chaCtrl.objHair.Length;
                if (type == ObjectType.Clothing) limit = chaCtrl.objClothes.Length;
                if (type == ObjectType.Accessory) limit = chaCtrl.objAccessory.Length;

                for (int i = 0; i < limit; i++) {
                    go = GetChaGO(ctrl, type, i);

                    foreach (var rend in GetRendererList(go))
                        foreach (var mat in GetMaterials(go, rend)) {
                            replacement = GetSwap(rend, mat, swap);
                            if (replacement != null) {
                                HookPatch.Hooks.inUI = true;
                                rq = ctrl.GetMaterialShaderRenderQueue(i, type, mat, go);
                                ctrl.SetMaterialShader(i, type, mat, replacement, go);
                                if (swap.PreserveRQ && rq.HasValue)
                                    ctrl.SetMaterialShaderRenderQueue(i, type, mat, rq.Value, go);
                                HookPatch.Hooks.inUI = false;
                            }
                        }
                }
            }

            if (StudioAPI.InsideStudio) {
                if (MEStudio.Visible)
                    MEStudio.Instance.RefreshUI();
            } else {
                if (MEMaker.Visible)
                    MEMaker.Instance.RefreshUI();
            }
        }

        public static void SwapItem(SceneController ctrl, OCIItem oci, Swap swap) {
            int? rq;
            string replacement;
            GameObject go = oci.objectItem;
            foreach (var rend in GetRendererList(go))
                foreach (var mat in GetMaterials(go, rend)) {
                    replacement = GetSwap(rend, mat, swap);
                    if (replacement != null) {
                        HookPatch.Hooks.inUI = true;
                        rq = ctrl.GetMaterialShaderRenderQueue(oci.GetSceneId(), mat);
                        ctrl.SetMaterialShader(oci.GetSceneId(), mat, replacement);
                        if (swap.PreserveRQ && rq.HasValue)
                            ctrl.SetMaterialShaderRenderQueue(oci.GetSceneId(), mat, rq.Value);
                        HookPatch.Hooks.inUI = false;
                    }
                }

            if (!isSwappingSelected && MEStudio.Visible)
                MEStudio.Instance.RefreshUI();
        }

        public static void SwapSelected(Swap swap) {
            try {
                isSwappingSelected = true;
                
                if (!StudioAPI.InsideStudio)
                    throw new InvalidOperationException("Cannot shader-swap items outside of Studio!");
                SceneController ctrl = MEStudio.GetSceneController();
                foreach (var oci in StudioAPI.GetSelectedObjects()) {
                    if (oci is OCIItem item) {
                        SwapItem(ctrl, item, swap);
                    } else if (oci is OCIChar chara) {
                        SwapChara(chara.charInfo, swap);
                    }
                }

                if (MEStudio.Visible)
                    MEStudio.Instance.RefreshUI();
            } finally { 
                isSwappingSelected = false;
            }
        }

        private static string GetSwap(Renderer rend, Material mat, Swap swap) {
            if (swap.Rules.TryGetValue(mat.shader.NameFormatted(), out var rules)) {
                foreach (var r in rules) {
                    string rendName = rend.NameFormatted();
                    string matName = mat.NameFormatted();

                    if (r.OnlyRenderers == null || r.OnlyRenderers.Any(x => rendName.Contains(x)))
                        if (r.ExcludeRenderers == null || r.ExcludeRenderers.All(x => !rendName.Contains(x)))
                            if (r.OnlyMaterials == null || r.OnlyMaterials.Any(x => matName.Contains(x)))
                                if (r.ExcludeMaterials == null || r.ExcludeMaterials.All(x => !matName.Contains(x)))
                                    return r.To;
                }
            }
            return null;
        }

        private static GameObject GetChaGO(MaterialEditorCharaController ctrl, ObjectType type, int slot) {
            var chaCtrl = ctrl.ChaControl;

            return type switch {
                ObjectType.Character => ctrl.gameObject,
                ObjectType.Hair => chaCtrl.objHair[slot],
                ObjectType.Clothing => chaCtrl.objClothes[slot],
                ObjectType.Accessory => KKAPI.Maker.AccessoriesApi.GetAccessoryObject(chaCtrl, slot),
                _ => null,
            };
        }

        public struct SwapRule {
            public string From { get; set; }
            public string To { get; set; }
            public string[] ExcludeRenderers { get; set; }
            public string[] ExcludeMaterials { get; set; }
            public string[] OnlyRenderers { get; set; }
            public string[] OnlyMaterials { get; set; }

            public SwapRule(string from, string to, string excludeRenderers = null, string excludeMaterials = null, string onlyRenderers = null, string onlyMaterials = null) {
                From = from;
                To = to;
                ExcludeRenderers = excludeRenderers?.Split(',').Select(x => x.Trim()).ToArray();
                ExcludeMaterials = excludeMaterials?.Split(',').Select(x => x.Trim()).ToArray();
                OnlyRenderers = onlyRenderers?.Split(',').Select(x => x.Trim()).ToArray();
                OnlyMaterials = onlyMaterials?.Split(',').Select(x => x.Trim()).ToArray();
            }
        }
    }
}