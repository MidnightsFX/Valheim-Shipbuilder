using Shipbuilder.modules.Parts;
using Shipbuilder.modules.Tiers;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // The sizes of what stands on a deck and the room it takes there. A barrel and a hitching post are round; a crate is
    // square and stands square to the ship.
    internal static class Stowage {
        internal static readonly Vector3[] Faces = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };

        internal static float BarrelRadius(int level) => 0.36f + 0.03f * level;

        internal static float BarrelHeight(int level) => 0.9f + 0.06f * level;

        internal static float CrateHalf(int level) => 0.45f + 0.04f * level;

        internal static float CrateHeight(int level) => 0.7f + 0.05f * level;

        // How many barrels, or crates, a ship may carry: set by the tier of its lowest-tier keel, like its size.
        internal static int Limit(ShipModel m, PartRole role) {
            if (role == PartRole.Hitch) {
                return Hitches.Limit(m);
            }
            ShipTier tier = TierRegistry.Get(m.LimitShape.Level);
            return (role == PartRole.Crate ? tier.MaxCrates : tier.MaxBarrels) ?? 0;
        }

        // How far the piece reaches from its centre across the deck.
        internal static float Reach(PartDef def) => def.Role == PartRole.Hitch ? Hitches.Radius : def.Role == PartRole.Crate ? CrateHalf(def.TierLevel) : BarrelRadius(def.TierLevel);

        // How far along the ship the deck must carry it either side of its centre. A barrel only needs the deck
        // under its middle, as it always has.
        private static float Along(PartDef def) => def.Role == PartRole.Crate ? CrateHalf(def.TierLevel) - 0.05f : 0f;

        internal static bool Covered(ShipModel m, PartDef def, float z) {
            float along = Along(def);
            return m.DeckCovers(z) && m.DeckCovers(z - along) && m.DeckCovers(z + along);
        }

        // The narrowest the deck is under the piece.
        internal static float HalfWidth(ShipModel m, PartDef def, float z) {
            float along = Along(def);
            return along > 0f ? Mathf.Min(m.FloorHalfWidth(z - along), m.FloorHalfWidth(z), m.FloorHalfWidth(z + along)) : m.FloorHalfWidth(z);
        }

        // The highest the deck is under the piece, so no corner sinks into it.
        internal static float Floor(ShipModel m, PartDef def, float z) {
            float along = Along(def);
            return along > 0f ? Mathf.Max(m.FloorAt(z - along), m.FloorAt(z), m.FloorAt(z + along)) : m.FloorAt(z);
        }

        // From the piece standing at `at` to `point` on the deck: how far outside its edge the point lies, or a
        // negative distance inside it.
        internal static float Gap(PartDef def, Vector2 at, Vector2 point) {
            float reach = Reach(def);
            Vector2 d = point - at;
            if (def.Role != PartRole.Crate) {
                return d.magnitude - reach;
            }
            Vector2 outside = new Vector2(Mathf.Max(Mathf.Abs(d.x) - reach, 0f), Mathf.Max(Mathf.Abs(d.y) - reach, 0f));
            return outside.sqrMagnitude > 0f ? outside.magnitude : Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y)) - reach;
        }

        internal static bool Clear(PartDef a, Vector2 at, PartDef b, Vector2 bt) {
            if (b.Role != PartRole.Crate) {
                return Gap(a, at, bt) >= Reach(b) - 0.01f;
            }
            if (a.Role != PartRole.Crate) {
                return Gap(b, bt, at) >= Reach(a) - 0.01f;
            }
            float both = Reach(a) + Reach(b) - 0.01f;
            return Mathf.Abs(at.x - bt.x) >= both || Mathf.Abs(at.y - bt.y) >= both;
        }
    }
}
