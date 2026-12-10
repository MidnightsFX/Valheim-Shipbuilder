using BepInEx;
using Shipbuilder.modules.Tiers;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using ValheimAutoTest;

namespace ShipbuilderAutoTest {
    // Shipbuilder's in-game checks; the .csproj says how to run them. Use this project's own character and world
    // (-Character sbtest -World SBAutoTest): later steps leave slipways and ships behind.
    [BepInPlugin("shipbuilder.autotest", "Shipbuilder tests", "0.1.0")]
    [BepInDependency(AutoTest.Guid)]
    [BepInDependency(Shipbuilder.Shipbuilder.PluginGUID)]
    public class Plugin : BaseUnityPlugin {
        private static readonly float[] SegmentLengths = { 0.5f, 1f, 2f, 3f, 4f, 6f, 8f, 10f };

        private void Awake() {
            AutoTest.AddWorldStep("protect", Protect);
            if (TextureDump.Enabled) {
                AutoTest.AddWorldStep("texture dump", TextureDump.Run);
                return;
            }
            if (AnatomySteps.Enabled) {
                AutoTest.AddWorldStep("boat anatomy", AnatomySteps.Run);
                return;
            }
            if (CarvingSteps.Enabled) {
                AutoTest.AddWorldStep("carvings", CarvingSteps.Run);
                return;
            }
            if (StudySteps.Enabled) {
                AutoTest.AddWorldStep("vanilla boats", StudySteps.Run);
                return;
            }
            if (MpSteps.Enabled) {
                AutoTest.AddWorldStep("mp build", MpSteps.Build);
                AutoTest.AddWorldStep("mp launch", MpSteps.Launch);
                AutoTest.AddWorldStep("mp sail", MpSteps.Sail);
                AutoTest.AddWorldStep("mp hand over", MpSteps.HandOver);
                AutoTest.AddWorldStep("mp cargo", MpSteps.Cargo);
                AutoTest.AddWorldStep("mp haul out", MpSteps.HaulOut);
                AutoTest.AddWorldStep("mp wreck", MpSteps.Wreck);
                return;
            }
            AutoTest.AddWorldStep("ship tiers", Tiers);
            AutoTest.AddWorldStep("ship geometry", ShipSteps.Geometry);
            AutoTest.AddWorldStep("tier ships", TierSteps.TierShips);
            AutoTest.AddWorldStep("slipway", ShipSteps.PlaceSlipway);
            AutoTest.AddWorldStep("build", ShipSteps.Build);
            AutoTest.AddWorldStep("placement", ShipSteps.Placement);
            AutoTest.AddWorldStep("launch", ShipSteps.Launch);
            AutoTest.AddWorldStep("cargo", ShipSteps.Cargo);
            AutoTest.AddWorldStep("sail", ShipSteps.Sail);
            AutoTest.AddWorldStep("haul out", ShipSteps.HaulOut);
            AutoTest.AddWorldStep("wreck", TierSteps.Wreck);
            AutoTest.AddWorldStep("great slipway", TierSteps.GreatSlipway);
            AutoTest.AddWorldStep("take apart", TierSteps.TakeApart);
        }

        // The test character has no food and the steps swim near the slipway, where greylings roam; a death would
        // drop the hammer and the ship's helm mid-step.
        // God mode lives on the character, so a player killed before this step comes back without it; greydwarves
        // at the spawn stones can then kill a waiting client again and again.
        private static IEnumerator Protect() {
            float until = Time.time + 60f;
            while ((Player.m_localPlayer == null || Player.m_localPlayer.IsDead()) && Time.time < until) {
                yield return new WaitForSeconds(0.5f);
            }
            AutoTest.RunCommand("killenemies");
            AutoTest.RunCommand("god");
            AutoTest.RunCommand("ghost");
            yield return new WaitForSeconds(0.5f);
        }

        private static IEnumerator Tiers() {
            if (TierRegistry.All.Count != SegmentLengths.Length) {
                AutoTest.Fail($"expected {SegmentLengths.Length} tiers, found {TierRegistry.All.Count}");
                yield break;
            }
            for (int level = 0; level < SegmentLengths.Length; level++) {
                ShipTier tier = TierRegistry.Get(level);
                if (tier.Key != TierRegistry.Keys[level] || tier.Level != level) {
                    AutoTest.Fail($"tier {level} is '{tier.Key}' at level {tier.Level}");
                }
                if (Mathf.Approximately(tier.SegmentLength, SegmentLengths[level]) == false) {
                    AutoTest.Fail($"tier {tier.Key} has segments of {tier.SegmentLength}m, expected {SegmentLengths[level]}m");
                }
                foreach (string item in new[] { tier.Wood, tier.Reinforcement, tier.SailCloth }) {
                    if (ZNetScene.instance.GetPrefab(item)?.GetComponent<ItemDrop>() == null) {
                        AutoTest.Fail($"tier {tier.Key} names '{item}', which is not an item in this game");
                    }
                }
                if (level > 0 && tier.MaxLength <= TierRegistry.Get(level - 1).MaxLength) {
                    AutoTest.Fail($"tier {tier.Key} allows no longer a ship than the tier below it");
                }
            }

            string file = Path.Combine(Paths.ConfigPath, Shipbuilder.Shipbuilder.PluginName, "ShipTiers.yaml");
            if (File.Exists(file) == false) {
                AutoTest.Fail($"{file} was not written");
            } else if (File.ReadAllText(file).Contains("SegmentLength: 10") == false) {
                AutoTest.Fail("ShipTiers.yaml does not hold the Deep North segment length");
            }

            AutoTest.RunCommand("sb-tiers");
            yield return new WaitForSecondsRealtime(1f);
            if (AutoTest.FindLog(@"7 Deep North: Frostwood / Gold / SealHide").Count == 0) {
                AutoTest.Fail("sb-tiers did not list the Deep North tier by its name");
            }
            if (AutoTest.FindLog(@"names item '").Any()) {
                AutoTest.Fail("ShipTiers.yaml validation reported a missing item");
            }
            AutoTest.Shot("world");
        }
    }
}
