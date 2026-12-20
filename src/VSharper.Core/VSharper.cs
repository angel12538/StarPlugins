using KK_Plugins.MaterialEditor;
using BepInEx.Configuration;
using System.Collections;
using VSharper.Features;
using BepInEx.Bootstrap;
using KKAPI.Utilities;
using VSharper.Tests;
using UnityEngine;
using System.Linq;
using BepInEx;
using System;

[assembly: System.Reflection.AssemblyFileVersion(VSharper.VSharper.Version)]

namespace VSharper {
    [BepInDependency(KKAPI.KoikatuAPI.GUID)]
    [BepInDependency(MaterialEditorPlugin.PluginGUID, MaterialEditorPlugin.PluginVersion)]
    [BepInDependency(MassShaderEditor.Koikatu.MassShaderEditor.GUID, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(ShaderFixer.ShaderFixer.GUID, ShaderFixer.ShaderFixer.Version)]
    [BepInProcess(KKAPI.KoikatuAPI.StudioProcessName)]
    [BepInProcess(KKAPI.KoikatuAPI.GameProcessName)]
#if KK
    [BepInProcess(KKAPI.KoikatuAPI.GameProcessNameSteam)]
#endif
    [BepInPlugin(GUID, "VSharper", Version)]
    /// <info>
    /// Plugin structure thanks to Keelhauled
    /// </info>
    public class VSharper : BaseUnityPlugin {
        public const string GUID = "starstorm.vsharper";
        public const string Version = "1.1.0." + BuildNumber.Version;

        public static VSharper Instance { get; private set; }

        public static ConfigEntry<string> DisabledMigrations { get; private set; }
        public static ConfigEntry<string> DisabledRenames { get; private set; }
        public static ConfigEntry<bool> IsDebug { get; private set; }
        public static ConfigEntry<bool> SelfTest { get; private set; }
        
        // V#-specific settings
        public static ConfigEntry<bool> AutoALPHA { get; private set; }
        public static ConfigEntry<bool> AutoFRONT { get; private set; }

        // Features
        internal static ConfigEntry<string> ActiveConfName { get; set; }
        public static ConfigEntry<KeyboardShortcut> SwapHotkey { get; private set; }
        public static ConfigEntry<TexEncodeType> EncodeType { get; private set; }
        public static ConfigEntry<int> EncodeQuality { get; private set; }

        private void Awake() {
            if (Chainloader.PluginInfos.Keys.Any(x => x.ToLower().Contains("cetol"))) {
                Logger.LogMessage("VSharper is incompatible with Cetol's stolen/vibecoded plugins.");
                Logger.LogError("VSharper is incompatible with Cetol's stolen/vibecoded plugins.");
                return;
            }

            Instance = this;

            // Config enable / disable switches
            DisabledRenames = Config.Bind("Module Selection", "Disabled Preset Renames", "",
                new ConfigDescription("Configs which have had their Renames turned off.",
                    null, new ConfigurationManagerAttributes { Browsable = false }));
            DisabledMigrations = Config.Bind("Module Selection", "Disabled Preset Migrations", "",
                new ConfigDescription("Configs which have had their Migrations turned off.",
                    null, new ConfigurationManagerAttributes {
                        CustomDrawer = ConfigManager.DrawModuleSelector,
                        HideDefaultButton = true,
                        HideSettingName = true
                    }));

            // V#-specific
            AutoALPHA = Config.Bind("V# automation", "Automate ALPHA", true, 
                new ConfigDescription("Automatically change some shader features when toggling on/off the ALPHA keyword."));
            AutoFRONT = Config.Bind("V# automation", "Automate FRONT", true, 
                new ConfigDescription("Automatically change some shader features when toggling on/off the FRONT keyword. (Hair shader only)"));

            // Features
            EncodeType = Config.Bind("Migration", "Texture Encode Type", TexEncodeType.Webp, 
                new ConfigDescription("Which format the automatically generated textures during migration should be encoded to!", 
                    null, new ConfigurationManagerAttributes { Order = 5 }));
            EncodeQuality = Config.Bind("Migration", "Texture Encode Quality", 95, 
                new ConfigDescription("The export quality of automatically generated textures, if applicable. Greatly affects card size.", 
                    new AcceptableValueRange<int>(0, 100), 
                    new ConfigurationManagerAttributes { Order = 0 }));
            // < ActiveConfName handled in ConfigManager.LoadManifests (Order 5) >
            SwapHotkey = Config.Bind("Shader Swapping", "Swap Hotkey", new KeyboardShortcut(KeyCode.P, KeyCode.LeftControl),
                new ConfigDescription("Press this key to swap shader on the current chara in Maker, or the selected objects/characters in Studio.",
                    null, new ConfigurationManagerAttributes { Order = 0 }));

            // Advanced / internal
            IsDebug = Config.Bind("Advanced", "Debug", false,
                new ConfigDescription("Log debug messages",
                    null, new ConfigurationManagerAttributes { IsAdvanced = true }));
            SelfTest = Config.Bind("Advanced", "Run Tests", false,
                new ConfigDescription("Run migration self-tests on startup",
                    null, new ConfigurationManagerAttributes { IsAdvanced = true }));

            Log.SetLogSource(Logger);
            Log.SetDebugConfig(IsDebug);

            HookPatch.Init();
            Log.Debug($"Plugin {GUID} is loaded!");

            if (SelfTest.Value) {
                StartCoroutine(TestLater());
            }

            StartCoroutine(ConfigManager.LoadManifests());

            if (Chainloader.PluginInfos.TryGetValue(MaterialEditorPlugin.PluginGUID, out var meInfo)) {
                if (meInfo.Metadata.Version <= new Version(4, 0, 4)) {
                    string msg = "WARNING! ME is outdated and Keyword properties will fail to copy between outfits!";
                    Log.Warning(msg);
                    Log.Message("[VSharper] " + msg);
                }
            }

            static IEnumerator TestLater() {
                for (int i = 0; i < 30; i++)
                    yield return null;
                MigrationTest.Test();
            }
        }

        private void Update() {
            if (SwapHotkey.Value.IsDown()) {
                if (Swap.ActiveSwap != null) {
                    if (KKAPI.Maker.MakerAPI.InsideAndLoaded) {
                        Swap.SwapChara(KKAPI.Maker.MakerAPI.GetCharacterControl(), Swap.ActiveSwap);
                    } else if (KKAPI.Studio.StudioAPI.InsideStudio) {
                        Swap.SwapSelected(Swap.ActiveSwap);
                    }
                } else {
                    Log.Message("[VSharper] Please select a Swap config in the VSharper settings!");
                }
            }
        }

        internal static T EnumParser<T>(string val) {
            return (T)Enum.Parse(typeof(T), val.Replace(" ", ""), true);
        }

        public enum TexEncodeType {
            Png,
            Webp
        }
    }
}
