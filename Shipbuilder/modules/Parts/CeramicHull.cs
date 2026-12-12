using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Slipways;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Parts {

    // Ceramic plates laid over a ship's planking in the Drakkar's scales, on any tier: a player uses plates on a
    // ship on the slipway and every hull, upper strake, bow and stern piece not yet plated takes them. Plated
    // planking is heavier and stronger, and a ship plated all over does not burn in Ashlands water. Plating is a
    // mark in each piece's look rather than a piece of its own, so blueprints, haul-out and other players carry
    // it as they carry a sail's look.
    internal static class CeramicHull {
        internal const string Item = "CeramicPlate";
        internal const int Flag = 1 << 16;
        internal const float HealthFactor = 1.75f;
        internal const float WeightFactor = 1.5f;

        internal static bool Takes(PartRole role) => role == PartRole.Hull || role == PartRole.Strake || role == PartRole.Bow || role == PartRole.Stern;

        internal static bool On(PartDef def, int look) => Takes(def.Role) && (look & Flag) != 0;

        internal static bool On(PartRecord p) => On(p.Def, p.Look);

        internal static int Plates(PartDef def) {
            TierShape s = def.Shape;
            float metres;
            switch (def.Role) {
                case PartRole.Hull: metres = s.SegmentLength; break;
                case PartRole.Strake: metres = 0.5f * s.SegmentLength; break;
                case PartRole.Bow: metres = s.BowLength; break;
                case PartRole.Stern: metres = s.SternLength; break;
                default: return 0;
            }
            return Mathf.Max(1, Mathf.CeilToInt(metres - 0.001f));
        }

        internal static int Needed(IEnumerable<PartRecord> parts) => parts.Where(p => Takes(p.Def.Role) && On(p) == false).Sum(p => Plates(p.Def));

        internal static bool IsPlate(ItemDrop.ItemData item) => item?.m_dropPrefab != null && item.m_dropPrefab.name == Item;

        internal static string PlateName => ObjectDB.instance?.GetItemPrefab(Item)?.GetComponent<ItemDrop>()?.m_itemData.m_shared.m_name;

        // Says the hull is plated, or offers the plates to a player who has found them.
        internal static string HoverText(ShipModel model) {
            if (model.Parts.Any(p => Takes(p.Def.Role)) == false) {
                return "";
            }
            int need = Needed(model.Parts);
            if (need == 0) {
                return "\n$sb_stat_ceramic";
            }
            string plate = PlateName;
            return plate != null && Player.m_localPlayer != null && Player.m_localPlayer.IsMaterialKnown(plate)
                ? $"\n[<color=yellow><b>1-8</b></color>] $sb_ceramic_plate ({need} {plate})"
                : "";
        }

        // Always handled, so the game does not add its own "cannot use" message to ours.
        internal static bool Plate(Slipway slipway, Humanoid user) {
            if (user != Player.m_localPlayer || PrivateArea.CheckAccess(slipway.transform.position) == false) {
                return true;
            }
            List<ShipPart> bare = slipway.Parts.Where(p => Takes(p.Def.Role) && On(p.Def, p.Look) == false).ToList();
            if (bare.Count == 0) {
                user.Message(MessageHud.MessageType.Center, slipway.Parts.Any(p => Takes(p.Def.Role)) ? "$sb_msg_ceramic_done" : "$sb_msg_ceramic_nohull");
                return true;
            }
            string plate = PlateName;
            int need = bare.Sum(p => Plates(p.Def));
            Inventory inventory = user.GetInventory();
            if (inventory.CountItems(plate) < need) {
                user.Message(MessageHud.MessageType.Center, Localization.instance.Localize("$sb_msg_ceramic_needs", need.ToString(), plate));
                return true;
            }
            inventory.RemoveItem(plate, need);
            foreach (ShipPart part in bare) {
                part.SetLook(part.Look | Flag);
            }
            user.Message(MessageHud.MessageType.Center, "$sb_msg_ceramic_plated");
            return true;
        }
    }
}
