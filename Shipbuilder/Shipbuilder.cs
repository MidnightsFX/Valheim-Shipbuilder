using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Jotunn.Entities;
using Jotunn.Managers;
using Jotunn.Utils;
using Shipbuilder.Common;
using Shipbuilder.modules.Blueprints;
using Shipbuilder.modules.Parts;
using Shipbuilder.modules.Ships;
using System.Reflection;
using UnityEngine;

namespace Shipbuilder {
    [BepInPlugin(PluginGUID, PluginName, PluginVersion)]
    [BepInDependency(Jotunn.Main.ModGuid)]
    // Ship pieces, launched ships and their blueprints are mod prefabs, and launch and haul-out run on the
    // server, so every machine needs the same version.
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.Minor)]
    internal class Shipbuilder : BaseUnityPlugin {
        public const string PluginGUID = "MidnightsFX.Shipbuilder";
        public const string PluginName = "Shipbuilder";
        public const string PluginVersion = "0.3.0";

        internal static ManualLogSource Log;
        internal ValConfig cfg;
        // Set in Awake, not here: a static initialiser can run before BepInEx has registered this plugin, and Jotunn
        // then attributes the whole mod - its RPC names included - to Jotunn itself for the rest of the session.
        public static CustomLocalization Localization;
        // Null until ShipbuilderUnity has built the bundle into Assets/.
        public static AssetBundle EmbeddedResourceBundle;

        public void Awake() {
            Log = this.Logger;
            cfg = new ValConfig(Config);
            Localization = LocalizationManager.Instance.GetLocalization();

            if (typeof(Shipbuilder).Assembly.GetManifestResourceInfo("Shipbuilder.Assets.shipbuilder") != null) {
                EmbeddedResourceBundle = AssetUtils.LoadAssetBundleFromResources("Shipbuilder.Assets.shipbuilder", typeof(Shipbuilder).Assembly);
            }
            LocalizationLoader.AddLocalizations();

            // Registered here rather than from a Terminal hook so the commands also exist on a dedicated server.
            TerminalManager.Init();
            YamlConfigManager.Init();

            PartPrefabs.Register();
            ShipPrefab.Register();
            BlueprintStore.Register();
            BlueprintClient.Register();

            Harmony.CreateAndPatchAll(Assembly.GetExecutingAssembly(), PluginGUID);

            ValConfig.Save();
            ValConfig.EnableDeferredSave();
        }

        public void OnDestroy() {
            ValConfig.SavePending();
        }
    }
}
