using Shipbuilder.modules.Blueprints;
using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Parts;
using Shipbuilder.modules.Ships;
using Shipbuilder.modules.Slipways;
using Shipbuilder.modules.Tiers;
using Shipbuilder.modules.Transactions;
using System.Collections.Generic;
using Splatform;
using System.Linq;
using UnityEngine;

#pragma warning disable IDE0130
namespace Shipbuilder {
#pragma warning restore IDE0130

    internal static partial class TerminalManager {
        private static void RegisterShipCommands() {
            _ = new ModCommand($"{CommandPrefix}-test-build",
                "[tier] Builds the largest ship of a tier (default Meadows) that fits the nearest empty slipway.",
                TestBuild, "ships", input => TierRegistry.Keys.ToList(), isCheat: true);
            _ = new ModCommand($"{CommandPrefix}-stats",
                "Shows the size, health, load and launch problems of the ship on the nearest slipway.",
                Stats, "ships");
            _ = new ModCommand($"{CommandPrefix}-launch",
                "Launches the ship on the nearest slipway, as holding the use key on it does.",
                args => WithSlipway(args, ShipTransactions.RequestLaunch), "ships", isCheat: true);
            _ = new ModCommand($"{CommandPrefix}-haulout",
                "Hauls the nearest launched ship back onto the nearest slipway.",
                args => WithSlipway(args, ShipTransactions.RequestHaulOut), "ships", isCheat: true);
            _ = new ModCommand($"{CommandPrefix}-ships",
                "Lists the launched ships and stored blueprints in the world.",
                ListShips, "ships", serverAuthoritative: true);
        }

        private static Slipway Nearest() {
            Vector3 at = Player.m_localPlayer.transform.position;
            return Slipway.Instances.OrderBy(s => Vector3.Distance(s.transform.position, at)).FirstOrDefault(s => Vector3.Distance(s.transform.position, at) < 40f);
        }

        private static void WithSlipway(ModCommandArgs args, System.Action<Slipway> action) {
            Slipway slipway = Player.m_localPlayer == null ? null : Nearest();
            if (slipway == null) {
                args.Output.Error("No slipway within 40 m.");
                return;
            }
            action(slipway);
            args.Output.Info("Request sent.");
        }

        private static void TestBuild(ModCommandArgs args) {
            Slipway slipway = Player.m_localPlayer == null ? null : Nearest();
            if (slipway == null) {
                args.Output.Error("No slipway within 40 m.");
                return;
            }
            if (slipway.Parts.Count > 0) {
                args.Output.Error("The nearest slipway already has pieces on it.");
                return;
            }
            string tier = args.Length > 0 ? TierRegistry.Keys.FirstOrDefault(k => string.Equals(k, args.Args[0], System.StringComparison.OrdinalIgnoreCase)) : TierRegistry.Keys[0];
            if (tier == null) {
                args.Output.Error($"Unknown tier '{args.Args[0]}'. The tiers are: {string.Join(", ", TierRegistry.Keys)}.");
                return;
            }
            List<(PartDef def, float x, float z)> plan = ReferenceShip.Plan(System.Array.IndexOf(TierRegistry.Keys, tier), slipway.Length);

            long creator = Player.m_localPlayer.GetPlayerID();
            foreach ((PartDef def, float x, float z) in plan) {
                GameObject original = ZNetScene.instance.GetPrefab(def.PrefabHash);
                if (original == null) {
                    args.Output.Error($"Missing prefab {def.PrefabName}.");
                    return;
                }
                GameObject placed = Object.Instantiate(original, slipway.Anchor(z, x), slipway.transform.rotation);
                placed.GetComponent<Piece>().SetCreator(creator, PlatformManager.DistributionPlatform.LocalUser.PlatformUserID);
            }
            args.Output.Info($"Built a {tier} ship of {plan.Count} pieces on the slipway.");
        }

        private static void Stats(ModCommandArgs args) {
            Slipway slipway = Player.m_localPlayer == null ? null : Nearest();
            if (slipway == null) {
                args.Output.Error("No slipway within 40 m.");
                return;
            }
            ShipModel model = slipway.Current;
            ShipStats s = slipway.Stats;
            args.Output.Info($"sb-stats pieces={s.Parts} length={s.Length:0.00} beam={s.Beam:0.00} limit={s.LimitLength:0.#}x{s.LimitBeam:0.#} "
                + $"health={s.MaxHealth:0} weight={s.Weight:0} capacity={s.Capacity:0} draft={s.Draft:0.000} sail={s.SailArea:0.0} hold={s.HoldSlots} canlaunch={s.CanLaunch}");
            args.Output.Info($"sb-stats parthash={PartListHash(model):x16}");
            foreach (string problem in s.Problems) {
                args.Output.Detail($"    {Localization.instance.Localize(problem)}");
            }
        }

        // A hash of which pieces stand where on a slipway, so tests on different machines can compare builds.
        private static long PartListHash(ShipModel model) {
            ZPackage pkg = new ZPackage();
            foreach (PartRecord p in model.Parts.OrderBy(p => p.Def.PrefabHash).ThenBy(p => p.Z).ThenBy(p => p.X)) {
                pkg.Write(p.Def.PrefabHash);
                pkg.Write(Mathf.RoundToInt(p.X * 1000f));
                pkg.Write(Mathf.RoundToInt(p.Z * 1000f));
            }
            return XxHash64.Hash(pkg.GetArray());
        }

        private static void ListShips(ModCommandArgs args) {
            List<ZDO> ships = new List<ZDO>();
            int i = 0;
            while (ZDOMan.instance.GetAllZDOsWithPrefabIterative(ShipPrefab.PrefabName, ships, ref i) == false) { }
            List<ZDO> blueprints = new List<ZDO>();
            i = 0;
            while (ZDOMan.instance.GetAllZDOsWithPrefabIterative(BlueprintStore.PrefabName, blueprints, ref i) == false) { }
            args.Output.Info($"sb-ships ships={ships.Count} blueprints={blueprints.Count}");
            foreach (ZDO ship in ships) {
                float max = ship.GetFloat($"{nameof(WearNTear)}.{nameof(WearNTear.m_health)}", 0f);
                args.Output.Detail($"    ship {ship.m_uid} at {ship.GetPosition():F1} blueprint {ship.GetLong(ShipHeader.BlueprintKey):x16} health {ship.GetFloat(ZDOVars.s_health, max):0}/{max:0} owner {ship.GetOwner()}");
            }
        }
    }
}
