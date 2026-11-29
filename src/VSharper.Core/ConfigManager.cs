using static TexFac.Buffered.TextureFactory;
using static UnityEngine.GUILayout;
using System.Collections.Generic;
using BepInEx.Configuration;
using System.Collections;
using VSharper.Features;
using KKAPI.Utilities;
using System.Xml.Linq;
using UnityEngine;
using System.Linq;
using System;

namespace VSharper {
    public static class ConfigManager {
        private static GUISkin _skin;
        private static GUISkin Skin {
            get {
                if (_skin != null)
                    return _skin;
                
                _skin = ScriptableObject.CreateInstance<GUISkin>();

                _skin.box = new GUIStyle(GUI.skin.box);
                Texture2D boxBg = Create(32, 32)
                    .BackgroundColor(127, 127, 127, 64)
                    .Border(1, Color.black)
                    .BorderRadius(4, soft: 1)
                    .ToTexture2D();
                _skin.box.normal.background = boxBg;
                _skin.label = new GUIStyle(GUI.skin.label) {
                    alignment = TextAnchor.MiddleCenter,
                };
                _skin.toggle = new GUIStyle(GUI.skin.toggle) {
                    alignment = TextAnchor.MiddleRight,
                };
                
                return _skin;
            }
        }

        // Runtime config storage
        private static readonly Dictionary<string, VSharperConfig> configs = new Dictionary<string, VSharperConfig>();
        public static IEnumerable<string> ActiveRenames {
            get {
                foreach (var config in configs.Values)
                    if (config.RenameEnabled)
                        yield return config.Name;
                yield break;
            }
        }
        public static IEnumerable<string> ActiveMigrations {
            get {
                foreach (var config in configs.Values)
                    if (config.MigrationEnabled)
                        yield return config.Name;
                yield break;
            }
        }
        
        private static HashSet<string> _disabledRenames;
        private static HashSet<string> DisabledRenames {
            get {
                if (_disabledRenames != null)
                    return _disabledRenames;
                
                var set = new HashSet<string>();
                foreach (string config in VSharper.DisabledRenames.Value.Split(';'))
                    set.Add(config);
                _disabledRenames = set;
                return set;
            }
            set {
                VSharper.DisabledRenames.Value = string.Join(";", value.ToArray());
                _disabledRenames = null;
            }
        }
        
        private static HashSet<string> _disabledMigrations;
        private static HashSet<string> DisabledMigrations {
            get {
                if (_disabledMigrations != null)
                    return _disabledMigrations;
                
                var set = new HashSet<string>();
                foreach (string config in VSharper.DisabledMigrations.Value.Split(';'))
                    set.Add(config);
                _disabledMigrations = set;
                return set;
            }
            set {
                VSharper.DisabledMigrations.Value = string.Join(";", value.ToArray());
                _disabledMigrations = null;
            }
        }

        public static void ToggleRename(VSharperConfig config) {
            config.RenameEnabled = !config.RenameEnabled;

            var set = DisabledRenames;
            if (config.RenameEnabled)
                set.Remove(config.Name);
            else
                set.Add(config.Name);
            DisabledRenames = set;

            configs[config.Name] = config;
        }

        public static void ToggleMigration(VSharperConfig config) {
            config.MigrationEnabled = !config.MigrationEnabled;

            var set = DisabledMigrations;
            if (config.MigrationEnabled)
                set.Remove(config.Name);
            else
                set.Add(config.Name);
            DisabledMigrations = set;

            configs[config.Name] = config;
        }

        // Draw vars
        private static readonly GUILayoutOption wEx = ExpandWidth(true);
        private static readonly GUILayoutOption w70 = Width(70);
        private static readonly GUILayoutOption w200 = Width(200);
        private const int guiSelectorPadding = 15;
        private static VSharperConfig guiConfig;
        private static Dictionary<string, VSharperConfig>.Enumerator guiI;
        private static List<VSharperConfig>.Enumerator guiJ;
        private static readonly List<VSharperConfig> guiRenameToggles = new List<VSharperConfig>();
        private static readonly List<VSharperConfig> guiMigrationToggles = new List<VSharperConfig>();
        private static readonly GUIContent guiModuleNoOptsContent = new GUIContent("-", "No options configured");
        private static readonly GUIContent guiModuleConfigNameContent = new GUIContent(
            "Enabled Config Modules",
            "Choose whether Rename and Migration options should be turned on or off from available VSharperConfig-configured mods.");


        public static void DrawModuleSelector(ConfigEntryBase _) {
            BeginHorizontal();
            {
                Label(guiModuleConfigNameContent, w200);
                Space(20);
                BeginVertical(Skin.box);
                {
                    BeginHorizontal();
                    {
                        Label("Config Name", Skin.label, wEx);
                        Label("Renames", Skin.label, w70);
                        Label("Migrations", Skin.label, w70);
                    }
                    EndHorizontal();

                    using (guiI = configs.GetEnumerator()) {
                        while (guiI.MoveNext()) {
                            guiConfig = guiI.Current.Value;

                            BeginHorizontal();
                            {
                                Label(guiConfig.Name, Skin.label, wEx);
                                BeginHorizontal(w70);
                                {
                                    if (guiConfig.RenameCount > 0) {
                                        Space(guiSelectorPadding);
                                        if (guiConfig.RenameEnabled !=
                                                Toggle(guiConfig.RenameEnabled, guiConfig.RenameCount.ToString(),
                                                    Skin.toggle, wEx))
                                            guiRenameToggles.Add(guiConfig);
                                        Space(guiSelectorPadding);
                                    } else {
                                        Label(guiModuleNoOptsContent, Skin.label, wEx);
                                    }
                                }
                                EndHorizontal();
                                BeginHorizontal(w70);
                                {
                                    if (guiConfig.MigrationCount > 0) {
                                        Space(guiSelectorPadding);
                                        if (guiConfig.MigrationEnabled !=
                                                Toggle(guiConfig.MigrationEnabled, guiConfig.MigrationCount.ToString(),
                                                    Skin.toggle, wEx))
                                            guiMigrationToggles.Add(guiConfig);
                                        Space(guiSelectorPadding);
                                    } else {
                                        Label(guiModuleNoOptsContent, Skin.label, wEx);
                                    }
                                }
                                EndHorizontal();
                            }
                            EndHorizontal();
                            Space(-3);
                        }
                    }
                    Space(3);

                    using (guiJ = guiRenameToggles.GetEnumerator()) {
                        while (guiJ.MoveNext()) 
                            ToggleRename(guiJ.Current);
                        guiRenameToggles.Clear();
                    }

                    using (guiJ = guiMigrationToggles.GetEnumerator()) {
                        while (guiJ.MoveNext())
                            ToggleMigration(guiJ.Current);
                        guiMigrationToggles.Clear();
                    }
                }
                EndVertical();
            }
            EndHorizontal();
        }

        public static IEnumerator LoadManifests() {
            yield return new WaitUntil(() => AssetBundleManager.ManifestBundlePack.Count != 0);

            var loadedManifests = Sideloader.Sideloader.Manifests;
            foreach (var manifest in loadedManifests.Values) {
                var configElements = manifest.ManifestDocument?.Root?.Elements("VSharperConfig");
                if (configElements != null && configElements.Count() > 0)
                    Log.Debug($"Loading {configElements.Count()} VSharperConfig(s) from {manifest.GUID}...");
                foreach (var configElement in configElements) {
                    try {
                        LoadXML(configElement);
                    } catch (Exception e) {
                        Log.Error(new Exception($"Error while loading VSharperConfig in {manifest.GUID}: " + e));
                    }
                }
            }

            var swapNames = new List<string> { "None" };
            swapNames.AddRange(Swap.swapConfigs.Keys);
            VSharper.ActiveConfName = VSharper.Instance.Config.Bind("Shader Swapping", "Active Swap Ruleset", "None",
                new ConfigDescription("The list of rules to use for swapping shaders.",
                    new AcceptableValueList<string>(swapNames.ToArray()),
                    new ConfigurationManagerAttributes { Order = 5 }));
        }

        public static void LoadXML(XElement root) {
            if (root == null) return;

            string config = root.Attribute("Name")?.Value
                ?? throw new ArgumentException("No Name specified in VSharperConfig node!");
            if (configs.ContainsKey(config))
                throw new ArgumentException($"Config '{config}' already exists!");
            Log.Debug($"Loading VSharperConfig '{config}'...");

            var renames = new List<VanillaRename>();
            var renamesElement = root.Element("VanillaRenames");
            if (renamesElement != null) {
                try {
                    var renameElements = renamesElement.Elements("VanillaRename");
                    Log.Debug($"Found VanillaRename config with {renameElements.Count()} Renames!");
                    foreach (var vRename in renameElements)
                        renames.Add(new VanillaRename(vRename));
                } catch (Exception e) {
                    throw new Exception($"Config {config}/VanillaRenames: " + e);
                }
            }

            var migrations = new List<Migration>();
            var migrationsElement = root.Element("Migrations");
            if (migrationsElement != null) {
                try {
                    Dictionary<string, Migration> templates = new Dictionary<string, Migration>();
                    Dictionary<string, Dictionary<string, Migration>> migrationImports =
                        new Dictionary<string, Dictionary<string, Migration>>();
                    var templateElements = migrationsElement.Elements("Template");
                    var migrationElements = migrationsElement.Elements("Migration");
                    Log.Debug($"Found Migration config with {migrationElements.Count()} " +
                        $"Migrations & {templateElements.Count()} Templates!");

                    foreach (var templateElement in templateElements) {
                        var template = new MigrationTemplate(templateElement, templates);

                        templates.Add(template.Name, template);
                    }

                    foreach (var migrationElement in migrationElements) {
                        var migration = new Migration(migrationElement, migrationImports, templates);

                        migrations.Add(migration);

                        if (!migrationImports.ContainsKey(migration.From))
                            migrationImports[migration.From] = new Dictionary<string, Migration>();
                        migrationImports[migration.From][migration.To] = migration;
                    }
                } catch (Exception e) {
                    throw new Exception($"Config {config}/Migrations: " + e);
                }
            }

            if (migrations.Count > 0 || renames.Count > 0) {
                Migration.migrations[config] = new Dictionary<string, Dictionary<string, Migration>>();
                foreach (var migration in migrations) {
                    if (!Migration.migrations[config].ContainsKey(migration.From))
                        Migration.migrations[config][migration.From] = new Dictionary<string, Migration>();
                    if (Migration.migrations[config][migration.From].ContainsKey(migration.To))
                        throw new ArgumentException($"Duplicated Migration from \"{migration.From}\" to \"{migration.To}\"!");
                    Migration.migrations[config][migration.From][migration.To] = migration;
                }

                VanillaRename.rules[config] = new Dictionary<string, VanillaRename>();
                foreach (var rename in renames)
                    VanillaRename.rules[config][rename.shader] = rename;

                configs.Add(config, new ConfigManager.VSharperConfig(config, renames.Count, migrations.Count));
            }

            var swapsElement = root.Element("Swaps");
            if (swapsElement != null) {
                try {
                    var swapElements = swapsElement.Elements("Swap");
                    Log.Debug($"Found Swap config with {swapElements.Count()} Swaps!");
                    foreach (var swapEl in swapElements) {
                        var swap = new Swap(swapEl);
                        if (Swap.swapConfigs.ContainsKey(swap.Name))
                            throw new ArgumentException($"Swap ruleset with name '{swap.Name}' defined multiple times!");
                        Swap.swapConfigs[swap.Name] = swap;
                    }
                } catch (Exception e) {
                    throw new Exception($"Config {config}/Swaps: " + e);
                }
            }
        }

        public struct VSharperConfig {
            public string Name;
            
            public int RenameCount { get; set; }
            public bool RenameEnabled { get; set; }
            public int MigrationCount { get; set; }
            public bool MigrationEnabled { get; set; }

            public VSharperConfig(string name) {
                Name = name;
                
                RenameCount = 0;
                RenameEnabled = !DisabledRenames.Contains(name);
                MigrationCount = 0;
                MigrationEnabled = !DisabledMigrations.Contains(name);
            }

            public VSharperConfig(string name, int renameCount, int migrationCount) {
                Name = name;

                RenameCount = renameCount;
                RenameEnabled = !DisabledRenames.Contains(name);
                MigrationCount = migrationCount;
                MigrationEnabled = !DisabledMigrations.Contains(name);
            }
        }
    }
}