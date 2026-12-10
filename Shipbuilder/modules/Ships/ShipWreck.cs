using HarmonyLib;
using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Ships {

    // A launched ship gives back what it was built from: everything when it is taken apart with the hammer, a
    // share when it is wrecked. The Karve's loot crate collects it, so even a big ship leaves a few floating
    // crates rather than hundreds of loose items.
    internal static class ShipWreck {
        // WearNTear.Destroy has no hit for a hammer removal, but neither does some other damage, so a removal is
        // recognised by the call it comes through instead.
        private static WearNTear removing;

        internal static List<(string item, int amount)> Materials(ShipModel model, float share) {
            Dictionary<string, int> totals = new Dictionary<string, int>();
            foreach (PartRecord part in model.Parts) {
                foreach ((string item, int amount) in PartPrefabs.Recipe(part.Def)) {
                    totals.TryGetValue(item, out int sum);
                    totals[item] = sum + amount;
                }
            }
            return totals
                .Select(t => (t.Key, Mathf.FloorToInt(t.Value * share + 0.0001f)))
                .Where(t => t.Item2 > 0)
                .OrderBy(t => t.Key)
                .ToList();
        }

        [HarmonyPatch(typeof(WearNTear), "RPC_Remove")]
        private static class RemovePatch {
            private static void Prefix(WearNTear __instance) => removing = __instance;

            private static void Finalizer() => removing = null;
        }

        [HarmonyPatch(typeof(WearNTear), "Destroy")]
        private static class DestroyPatch {
            private static void Prefix(WearNTear __instance, bool blockDrop) {
                BakedShip ship = __instance.GetComponent<BakedShip>();
                Piece piece = __instance.GetComponent<Piece>();
                if (ship == null || piece == null || blockDrop) {
                    return;
                }
                if (ship.Model == null) {
                    Logger.LogWarning("A ship was destroyed before its blueprint reached this machine, so it gives nothing back.");
                    piece.m_resources = new Piece.Requirement[0];
                    return;
                }
                bool removed = removing == __instance;
                List<(string item, int amount)> materials = Materials(ship.Model, removed ? 1f : ValConfig.WreckRefundShare.Value);
                piece.m_resources = materials
                    .Select(m => new Piece.Requirement { m_resItem = ObjectDB.instance.GetItemPrefab(m.item)?.GetComponent<ItemDrop>(), m_amount = m.amount, m_recover = true })
                    .Where(r => r.m_resItem != null)
                    .ToArray();
                Logger.LogInfo($"{(removed ? "Took apart" : "Wrecked")} a ship of {ship.Model.Parts.Count} pieces: {string.Join(", ", materials.Select(m => $"{m.amount} {m.item}"))}.");
            }
        }
    }
}
