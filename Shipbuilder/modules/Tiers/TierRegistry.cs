using Shipbuilder.Common;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Tiers {

    internal static class TierRegistry {
        // Also the prefab and localization suffix of every tiered piece, so renaming one breaks saved ships.
        internal static readonly string[] Keys = {
            "Meadows", "BlackForest", "Swamp", "Mountain", "Plains", "Mistlands", "Ashlands", "DeepNorth",
        };

        internal static YamlConfigFile<ShipTierSettings> File;

        private static List<ShipTier> current = Ordered(BuiltIn());

        internal static IReadOnlyList<ShipTier> All => current;

        internal static ShipTier Get(int level) => current[Mathf.Clamp(level, 0, current.Count - 1)];

        internal static ShipTier Get(string key) => current.FirstOrDefault(tier => tier.Key == key);

        // Raised after the server's file (or a local edit) replaces the tiers: recipes and the shapes of
        // ships still on a slipway follow it; launched ships keep the shapes saved in their blueprint.
        internal static event System.Action Changed;

        internal static void Register() {
            File = YamlConfigManager.Register(new YamlConfigFile<ShipTierSettings>("ShipTiers.yaml") {
                Header = Header,
                Defaults = BuiltIn,
                Apply = parsed => {
                    current = Ordered(parsed);
                    Changed?.Invoke();
                },
                Validate = Validate,
                NeedsPrefabs = true,
            });
            Jotunn.Managers.PrefabManager.OnPrefabsRegistered += YamlConfigManager.RevalidatePrefabDependent;
        }

        // A tier missing from the file keeps its built-in values rather than leaving a hole in the ladder.
        private static List<ShipTier> Ordered(ShipTierSettings settings) {
            ShipTierSettings builtIn = BuiltIn();
            List<ShipTier> tiers = new List<ShipTier>();
            for (int level = 0; level < Keys.Length; level++) {
                string key = Keys[level];
                ShipTier tier = settings?.Tiers != null && settings.Tiers.TryGetValue(key, out ShipTier fromFile) && fromFile != null
                    ? fromFile.Copy()
                    : builtIn.Tiers[key];
                tier.Profile ??= builtIn.Tiers[key].Profile;
                if (tier.BarrelWidth <= 0 || tier.BarrelHeight <= 0) {
                    tier.BarrelWidth = builtIn.Tiers[key].BarrelWidth;
                    tier.BarrelHeight = builtIn.Tiers[key].BarrelHeight;
                }
                if (tier.CrateWidth <= 0 || tier.CrateHeight <= 0) {
                    tier.CrateWidth = builtIn.Tiers[key].CrateWidth;
                    tier.CrateHeight = builtIn.Tiers[key].CrateHeight;
                }
                tier.MaxBarrels ??= builtIn.Tiers[key].MaxBarrels;
                tier.MaxCrates ??= builtIn.Tiers[key].MaxCrates;
                tier.Key = key;
                tier.Level = level;
                tiers.Add(tier);
            }
            return tiers;
        }

        internal static ValidationReport Validate(ShipTierSettings next, ShipTierSettings previous) {
            ValidationReport report = new ValidationReport();
            if (next.Tiers == null || next.Tiers.Count == 0) {
                return report.Error("it defines no tiers");
            }
            foreach (string key in next.Tiers.Keys.Where(key => Keys.Contains(key) == false)) {
                report.Warn($"'{key}' is not a tier and is ignored. The tiers are: {string.Join(", ", Keys)}.");
            }
            foreach (string key in Keys.Where(key => next.Tiers.ContainsKey(key) == false)) {
                report.Warn($"tier '{key}' is missing, so it keeps its built-in values.");
            }

            bool prefabsReady = ZNetScene.instance != null && ZNetScene.instance.m_namedPrefabs.Count > 0;
            foreach (KeyValuePair<string, ShipTier> entry in next.Tiers.Where(entry => Keys.Contains(entry.Key))) {
                ShipTier tier = entry.Value;
                string name = entry.Key;
                if (tier == null) {
                    report.Error($"tier '{name}' has no settings under it");
                    continue;
                }
                if (tier.SegmentLength <= 0f) { report.Error($"tier '{name}' needs a SegmentLength above 0"); }
                if (tier.MaxLength < tier.SegmentLength) { report.Error($"tier '{name}' has a MaxLength shorter than its SegmentLength"); }
                if (tier.MaxBeam <= 0f) { report.Error($"tier '{name}' needs a MaxBeam above 0"); }
                if (tier.HealthFactor <= 0f) { report.Error($"tier '{name}' needs a HealthFactor above 0"); }
                if (tier.SailPower < 0f) { report.Error($"tier '{name}' has a negative SailPower"); }
                if (tier.BarrelWidth < 0 || tier.BarrelWidth > 8) { report.Error($"tier '{name}' has a BarrelWidth outside 1 - 8"); }
                if (tier.BarrelHeight < 0 || tier.BarrelHeight > 8) { report.Error($"tier '{name}' has a BarrelHeight outside 1 - 8"); }
                if (tier.CrateWidth < 0 || tier.CrateWidth > 8) { report.Error($"tier '{name}' has a CrateWidth outside 1 - 8"); }
                if (tier.CrateHeight < 0 || tier.CrateHeight > 8) { report.Error($"tier '{name}' has a CrateHeight outside 1 - 8"); }
                if (tier.MaxBarrels < 0 || tier.MaxBarrels > 20) { report.Error($"tier '{name}' has a MaxBarrels outside 0 - 20"); }
                if (tier.MaxCrates < 0 || tier.MaxCrates > 20) { report.Error($"tier '{name}' has a MaxCrates outside 0 - 20"); }
                foreach (string color in new[] { tier.WoodColor, tier.MetalColor, tier.SailColor }) {
                    if (ColorUtility.TryParseHtmlString(color ?? "", out _) == false) {
                        report.Warn($"tier '{name}' has colour '{color}', which is not #RRGGBB. Its built-in colour is used.");
                    }
                }
                HullProfile profile = tier.Profile;
                if (profile != null) {
                    if (profile.Depth <= 0f) { report.Error($"tier '{name}' needs a Profile Depth above 0"); }
                    if (profile.Deadrise < 0f || profile.Deadrise > 60f) { report.Error($"tier '{name}' has a Profile Deadrise outside 0 - 60"); }
                    if (profile.Bilge < 0f || profile.Bilge > 1f) { report.Error($"tier '{name}' has a Profile Bilge outside 0 - 1"); }
                    if (profile.Flare < -10f || profile.Flare > 45f) { report.Error($"tier '{name}' has a Profile Flare outside -10 - 45"); }
                    if (profile.SheerRise < 0f || profile.SheerRise > 8f) { report.Error($"tier '{name}' has a Profile SheerRise outside 0 - 8"); }
                    if (profile.StrakeHeight <= 0f || profile.StrakeHeight > 2f) { report.Error($"tier '{name}' has a Profile StrakeHeight outside 0 - 2"); }
                }
                if (prefabsReady) {
                    foreach (string item in new[] { tier.Wood, tier.Reinforcement, tier.SailCloth }) {
                        if (string.IsNullOrEmpty(item) || ZNetScene.instance.GetPrefab(item) == null) {
                            report.Warn($"tier '{name}' names item '{item}', which does not exist. Pieces that need it cannot be built.");
                        }
                    }
                }
            }
            return report;
        }

        internal static Color ParseColor(string hex, Color fallback) {
            return ColorUtility.TryParseHtmlString(hex ?? "", out Color color) ? color : fallback;
        }

        internal static ShipTierSettings BuiltIn() {
            return new ShipTierSettings() {
                Tiers = new Dictionary<string, ShipTier>() {
                    { "Meadows", new ShipTier() {
                        Wood = "Wood", Reinforcement = "Resin", SailCloth = "LeatherScraps",
                        SegmentLength = 0.5f, MaxLength = 8f, MaxBeam = 3f, HealthFactor = 1f, SailPower = 1f, BarrelWidth = 4, BarrelHeight = 2, CrateWidth = 5, CrateHeight = 2, MaxBarrels = 2, MaxCrates = 1,
                        WoodColor = "#B08850", MetalColor = "#C98A2E", SailColor = "#8A6A4A",
                        Profile = new HullProfile() { Depth = 1f, Deadrise = 0f, Bilge = 0.1f, Flare = 5f, SheerRise = 0.4f, StrakeHeight = 0.3f } } },
                    { "BlackForest", new ShipTier() {
                        Wood = "FineWood", Reinforcement = "BronzeNails", SailCloth = "DeerHide",
                        SegmentLength = 1f, MaxLength = 12f, MaxBeam = 4f, HealthFactor = 1.1f, SailPower = 1.2f, BarrelWidth = 5, BarrelHeight = 2, CrateWidth = 6, CrateHeight = 2, MaxBarrels = 2, MaxCrates = 1,
                        WoodColor = "#946842", MetalColor = "#B08D57", SailColor = "#C2A27A",
                        Profile = new HullProfile() { Depth = 1.3f, Deadrise = 10f, Bilge = 0.5f, Flare = 10f, SheerRise = 1f, StrakeHeight = 0.4f } } },
                    { "Swamp", new ShipTier() {
                        Wood = "ElderBark", Reinforcement = "IronNails", SailCloth = "TrollHide",
                        SegmentLength = 2f, MaxLength = 18f, MaxBeam = 5f, HealthFactor = 1.25f, SailPower = 1.45f, BarrelWidth = 5, BarrelHeight = 3, CrateWidth = 6, CrateHeight = 3, MaxBarrels = 2, MaxCrates = 1,
                        WoodColor = "#5E4A36", MetalColor = "#6B6E70", SailColor = "#5D7A86",
                        Profile = new HullProfile() { Depth = 1.7f, Deadrise = 15f, Bilge = 0.6f, Flare = 12f, SheerRise = 1.5f, StrakeHeight = 0.5f } } },
                    { "Mountain", new ShipTier() {
                        Wood = "RoundLog", Reinforcement = "Silver", SailCloth = "JuteRed",
                        SegmentLength = 3f, MaxLength = 22f, MaxBeam = 6f, HealthFactor = 1.45f, SailPower = 1.7f, BarrelWidth = 6, BarrelHeight = 3, CrateWidth = 7, CrateHeight = 3, MaxBarrels = 2, MaxCrates = 1,
                        WoodColor = "#B08A66", MetalColor = "#C9D1D8", SailColor = "#A3322B",
                        Profile = new HullProfile() { Depth = 2.1f, Deadrise = 18f, Bilge = 0.65f, Flare = 14f, SheerRise = 2f, StrakeHeight = 0.5f } } },
                    { "Plains", new ShipTier() {
                        Wood = "FineWood", Reinforcement = "BlackMetal", SailCloth = "LinenThread",
                        SegmentLength = 4f, MaxLength = 26f, MaxBeam = 7f, HealthFactor = 1.7f, SailPower = 2f, BarrelWidth = 6, BarrelHeight = 4, CrateWidth = 7, CrateHeight = 4, MaxBarrels = 2, MaxCrates = 1,
                        WoodColor = "#4A382C", MetalColor = "#2B2E31", SailColor = "#E6DCC3",
                        Profile = new HullProfile() { Depth = 2.5f, Deadrise = 20f, Bilge = 0.7f, Flare = 15f, SheerRise = 2.7f, StrakeHeight = 0.6f } } },
                    { "Mistlands", new ShipTier() {
                        Wood = "YggdrasilWood", Reinforcement = "Eitr", SailCloth = "JuteBlue",
                        SegmentLength = 6f, MaxLength = 30f, MaxBeam = 8f, HealthFactor = 2f, SailPower = 2.35f, BarrelWidth = 7, BarrelHeight = 4, CrateWidth = 8, CrateHeight = 4, MaxBarrels = 2, MaxCrates = 1,
                        WoodColor = "#AE8444", MetalColor = "#FFFFFF", SailColor = "#2F4F8F",
                        Profile = new HullProfile() { Depth = 3f, Deadrise = 22f, Bilge = 0.75f, Flare = 16f, SheerRise = 3.5f, StrakeHeight = 0.7f } } },
                    { "Ashlands", new ShipTier() {
                        Wood = "Blackwood", Reinforcement = "FlametalNew", SailCloth = "AskHide",
                        SegmentLength = 8f, MaxLength = 34f, MaxBeam = 9f, HealthFactor = 2.3f, SailPower = 2.7f, AshlandsReady = true, BarrelWidth = 8, BarrelHeight = 4, CrateWidth = 8, CrateHeight = 5, MaxBarrels = 2, MaxCrates = 1,
                        WoodColor = "#3A2724", MetalColor = "#FFFFFF", SailColor = "#6E3B2C",
                        Profile = new HullProfile() { Depth = 3.7f, Deadrise = 25f, Bilge = 0.8f, Flare = 18f, SheerRise = 4.5f, StrakeHeight = 0.8f } } },
                    { "DeepNorth", new ShipTier() {
                        Wood = "Frostwood", Reinforcement = "Gold", SailCloth = "SealHide",
                        SegmentLength = 10f, MaxLength = 40f, MaxBeam = 10f, HealthFactor = 2.6f, SailPower = 3.1f, AshlandsReady = true, BarrelWidth = 8, BarrelHeight = 5, CrateWidth = 8, CrateHeight = 6, MaxBarrels = 2, MaxCrates = 1,
                        WoodColor = "#8D6F52", MetalColor = "#FFFFFF", SailColor = "#8F9BA3",
                        Profile = new HullProfile() { Depth = 4.6f, Deadrise = 28f, Bilge = 0.85f, Flare = 20f, SheerRise = 6f, StrakeHeight = 0.8f } } },
                },
            };
        }

        private const string Header = @"#################################################
# Shipbuilder - ship tiers
#
# One entry per biome tier, from Meadows up to DeepNorth. The tier names are fixed: an unknown name
# is ignored, and a missing tier keeps its built-in values. Ships already afloat keep the stats they
# were launched with; a change here reaches them the next time they are hauled out and relaunched.
#
#   Wood           item   Main material of the tier's pieces (prefab name, eg FineWood).
#   Reinforcement  item   Fittings: nails, bars or Eitr (eg BronzeNails).
#   SailCloth      item   What the tier's sails are made of (eg DeerHide).
#   SegmentLength  metres Length of the tier's keel, hull, deck and rail pieces.
#   MaxLength      metres Longest ship whose lowest-tier keel segment is this tier.
#   MaxBeam        metres Widest such ship.
#   HealthFactor   number Multiplies the health each of the tier's pieces adds to the ship.
#   SailPower      number Multiplies the push of the tier's sails.
#   AshlandsReady  bool   A hull made only of this tier or better takes no damage from Ashlands water.
#   BarrelWidth    slots  Width of the tier's cargo barrel inventory, 1 - 8.
#   BarrelHeight   slots  Rows of the tier's cargo barrel inventory, 1 - 8.
#   CrateWidth     slots  Width of the tier's cargo crate inventory, 1 - 8.
#   CrateHeight    slots  Rows of the tier's cargo crate inventory, 1 - 8. Barrels and crates already built
#                         change size the next time they load; a ship's hold keeps the size it was launched with.
#   MaxBarrels     count  Most cargo barrels, of any tier, a ship whose lowest-tier keel segment is this tier
#                         may carry, 0 - 20.
#   MaxCrates      count  Most cargo crates such a ship may carry, 0 - 20.
#   WoodColor      #RRGGBB Tint of the tier's wood.
#   MetalColor     #RRGGBB Tint of the tier's fittings. Eitr, flametal and bloodgold fittings are drawn in their
#                         own colours, which white leaves as they are.
#   SailColor      #RRGGBB Tint of the tier's sails.
#   Profile               Cross-section of the tier's ribs, bow and stern:
#     Depth        metres Keel to gunwale at the middle of the ship. The deck and how deep the ship floats
#                         follow from it: the deeper the hull, the more of it sits under water.
#     Deadrise     degrees How steeply the bottom rises from the keel (0 is a flat bottom), 0 - 60.
#     Bilge        0 - 1  How round the turn from bottom to side is (0 is a hard corner).
#     Flare        degrees How far the sides lean outward, -10 - 45.
#     SheerRise    metres How much higher the top of the bow is than the gunwale amidships, 0 - 8. The
#                         stern rises a little less.
#     StrakeHeight metres How much the tier's upper strake raises the side, above 0 and up to 2. A ship
#                         with strakes also has a higher deck and floats deeper.
#
# An unknown field is skipped with a warning naming its line. A number out of range rejects the
# whole file: the values that last loaded cleanly stay in use until it is fixed.
#################################################";
    }
}
